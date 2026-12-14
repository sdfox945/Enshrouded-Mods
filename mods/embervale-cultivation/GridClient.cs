using System.Numerics;
using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private const int MaxBusyWaitMs = 1500;
    private const int SurveyIntervalMs = 200;
    private const int PreviewRefreshMs = 2000;
    private const int PlantingSettleMs = 900;
    private const uint GridKey = 'G';
    private const uint RotateKey = 'R';
    private const uint LeftButton = 0x01;
    private const uint Backspace = 0x08;
    private const uint WheelUp = 0x100;
    private const uint WheelDown = 0x101;

    private sealed record Plot(uint Session, ItemId Item, byte Material, GridLayout Layout, Quaternion Rotation);
    private sealed record PendingSurvey(uint Id, Plot Plot, Preview Preview, SurveyMode Mode, long Deadline);
    private sealed record Preview(Plot Plot, WorldPosition[] Positions, SurveyCell[]? Cells, string Result = "",
        GridLayout? DisplayLayout = null, int? Seedlings = null, int Ready = 0, string? StackStatus = null);

    private sealed record Overlay(GridSettings Settings, Preview? Preview, string Status, string? StackStatus);
    private sealed class PlacementBatch(uint id, Preview preview, PlacementTarget[] targets, int interval, bool tracksPlacements)
    {
        internal readonly uint Id = id;
        internal readonly Preview Preview = preview;
        internal readonly PlacementTarget[] OriginalTargets = targets;
        internal readonly long StartedAt = Environment.TickCount64;
        internal PlacementTarget[] Pass = targets;
        internal readonly int RequestedInterval = interval;
        internal readonly PlantingPace Pace = new(interval);
        internal readonly bool TracksPlacements = tracksPlacements;
        internal int Interval => Retrying ? GridPlacement.RetryInterval(Pace.Interval) : Pace.Interval;
        internal int SentInPass;
        internal int SentTotal;
        internal long LastDispatch;
        internal long NextSubmit;
        internal long CheckAfter;
        internal long BusyUntil;
        internal bool Stopping;
        internal bool Retrying;
        internal BuildingInputRequest? Request;

        internal void Retry(PlacementTarget[] empty)
        {
            Pass = empty;
            SentInPass = 0;
            CheckAfter = 0;
            Retrying = true;
        }
    }

    private readonly GamePlantingCursor _gameCursor = new();
    private KilnTask? _cursorTask;
    private uint _cursorTaskSession;
    private GamePlantingCursor.ClientSample? _hostedCursor;
    private PreviewSpacing? _previewSpacing;
    private Preview? _preview;
    private PendingSurvey? _pending;
    private PlacementBatch? _batch;
    private volatile Overlay? _overlay;
    private volatile bool _controlsActive;
    private volatile bool _gridKeyHeld;
    private KeyListener? _keys;
    private KeyListener? _wheel;
    private IDisposable? _drawSubscription;
    private uint _surveyId;
    private uint _clientSession;
    private long _nextSurvey;
    private long _nextPreviewRefresh;
    private string? _surveyMessage;
    private int _quarterTurns;

    private void LoadClient()
    {
        if (!Ui.Available)
        {
            Log.Warn("Embervale Cultivation needs Kiln's client UI.");
            return;
        }

        RegisterSettings();
        _keys = KeyInput.Listen(OnGridKey, KeyListenFlags.Own | KeyListenFlags.Pointer);
        _wheel = KeyInput.Listen(OnGridWheel, KeyListenFlags.Mouse);
        if (!_keys.Ok || !_keys.Pointer || !_wheel.Ok || !_wheel.Mouse)
            Log.Warn($"Embervale Cultivation controls are unavailable. {_keys.Reason} {_wheel.Reason}");
        _drawSubscription = Events.On<RenderFrameEvent>(DrawPreview);
        Client.Tick += OnClientTick;
    }

    private void UnloadClient()
    {
        Client.Tick -= OnClientTick;
        _cursorTask?.Cancel();
        _controlsActive = false;
        _keys?.Dispose();
        _wheel?.Dispose();
        _drawSubscription?.Dispose();
        _presetActions?.Dispose();
        ClearPreview();
    }

    private static bool InPlay() => Client.InGame && !Ui.MenuOpen && Ui.Screens.Available &&
        Ui.Screens.Current.Kind == ScreenKind.InGame;

    private bool OnGridKey(KeyPress press)
    {
        if (press.Owned)
        {
            if (press.VirtualKey == GridKey && !press.Down)
            {
                _gridKeyHeld = false;
                Client.Post(() => FlushWheelSettings(force: true));
            }
            return false;
        }

        if (!_controlsActive || !press.Down || press.Repeat || press.Captured || press.TextInput ||
            (press.Mods & ~KeyMods.Shift) != KeyMods.None)
            return false;

        if (press.VirtualKey == GridKey)
        {
            _gridKeyHeld = true;
            return true;
        }

        if (!_gridKeyHeld)
            return false;

        switch (press.VirtualKey)
        {
            case LeftButton:
                var displayed = _overlay?.Preview;
                Client.Post(() => ConfirmGrid(displayed));
                return true;
            case RotateKey:
                Client.Post(RotateGrid);
                return true;
            case Backspace:
                Client.Post(CancelGrid);
                return true;
            default:
                return false;
        }
    }

    private bool OnGridWheel(KeyPress press)
    {
        if (!_controlsActive || !_gridKeyHeld || !press.Down || press.Captured || press.TextInput ||
            (press.Mods & ~KeyMods.Shift) != KeyMods.None || press.VirtualKey is not (WheelUp or WheelDown))
            return false;

        bool rows = (press.Mods & KeyMods.Shift) != 0;
        int delta = press.VirtualKey == WheelUp ? 1 : -1;
        Client.Post(() => ResizeGrid(rows, delta));
        return true;
    }

    private void ResizeGrid(bool rows, int delta)
    {
        if (!InPlay() || !_controlsActive || _batch is not null || _pending is { Mode: SurveyMode.Confirm })
            return;

        var settings = CurrentSettings();
        var resized = settings.Resize(rows, delta);
        if (settings != resized)
            QueueWheelSettings(resized);
    }

    private void RotateGrid()
    {
        if (InPlay() && _controlsActive && _batch is null && _pending is not { Mode: SurveyMode.Confirm })
            _quarterTurns = (_quarterTurns + 1) % 4;
    }

    private void ConfirmGrid(Preview? displayed)
    {
        if (!InPlay() || !_controlsActive || _batch is not null || _pending is { Mode: SurveyMode.Confirm })
            return;

        if (_pending is not null)
        {
            Hud.Toast("Wait for the ground check before planting.");
            return;
        }

        if (displayed?.Cells is not { } cells || !ReferenceEquals(displayed, _preview) ||
            displayed.Plot.Layout.Settings != CurrentSettings() || ReadSelectedPlant(out _) != displayed.Plot.Item)
        {
            Hud.Toast(_surveyMessage ?? "Wait for the ground check before planting.");
            return;
        }

        if (!cells.Any(cell => cell.State == CellState.MatchingGround))
        {
            Hud.Toast(displayed.Result);
            return;
        }

        // The player confirms the layout they saw. Moving the camera after the click cannot retarget it.
        RequestSurvey(displayed, SurveyMode.Confirm);
    }

    private void CancelGrid()
    {
        if (_batch is null && _pending is not { Mode: SurveyMode.Confirm })
            return;

        ClearPreview();
        Hud.Toast("Grid planting stopped.");
    }

    private void ClearPreview()
    {
        _batch?.Request?.Cancel();
        _batch = null;
        _preview = null;
        _pending = null;
        _overlay = null;
        _surveyMessage = null;
    }

    private ItemId ReadSelectedPlant(out GamePlantingCursor.Transform? cursor)
    {
        cursor = null;
        var session = Client.ClientWorldSession;
        var player = Client.LocalPlayer;
        GamePlantingCursor.ClientSample? sample = null;
        if (Game.IsTickThread)
            sample = _gameCursor.Capture(session, player, GameInput.HeldItem ?? default);
        else if (Capabilities.Is("tasks.pool"))
        {
            StartHostedCursorTask(session);
            if (_hostedCursor is { } current && current.IsCurrent(session, player, Environment.TickCount64))
                sample = current;
            else if (_cursorTask?.State is KilnTaskState.Queued or KilnTaskState.Running)
                return default;
        }

        if (sample is { } reading)
        {
            cursor = reading.Cursor;
            return reading.Item;
        }
        return GameInput.HeldItem is { } held && PlantableItem.IsSeedling(held) ? held : default;
    }

    private void StartHostedCursorTask(uint session)
    {
        if (_cursorTaskSession == session && _cursorTask is not null)
            return;

        _cursorTask?.Cancel();
        _cursorTask = null;
        _hostedCursor = null;
        _cursorTaskSession = session;
        try
        {
            // Hosting's Client.Tick is on the main thread, outside the tick scope WorldConcurrent requires.
            _cursorTask = Context.Tasks.Run("Read hosted planting cursor", async context =>
            {
                while (true)
                {
                    await context.ToTick(WorldKind.Client);
                    if (Client.ClientWorldSession != session)
                        return;
                    if (InPlay() && Client.HasLocalPlayer)
                        _hostedCursor = _gameCursor.Capture(session, Client.LocalPlayer, GameInput.HeldItem ?? default);

                    await context.NextGateWindow(WorldKind.Client);
                }
            }, new KilnTaskOptions(LongRunning: true));
        }
        catch (KilnTaskQueueFullException)
        {
            // Retry on the next client tick without losing the preview callback.
        }
    }

    private void OnClientTick(in TickInfo _)
    {
        FlushWheelSettings();
        uint session = Client.ClientWorldSession;
        if (session != _clientSession)
        {
            ClearPreview();
            _cursorTask?.Cancel();
            _cursorTask = null;
            _hostedCursor = null;
            _clientSession = session;
            _previewSpacing = null;
            _quarterTurns = 0;
            _nextSurvey = 0;
        }

        if (!InPlay() || !Client.HasLocalPlayer)
        {
            _controlsActive = false;
            _gridKeyHeld = false;
            ClearPreview();
            return;
        }

        var item = ReadSelectedPlant(out var cursor);
        _controlsActive = !item.IsNone && _keys is { Ok: true, Pointer: true } && _wheel is { Ok: true, Mouse: true };
        if (_batch is { } batch)
        {
            AdvanceBatch(batch, item);
            return;
        }

        if (item.IsNone)
        {
            _gridKeyHeld = false;
            ClearPreview();
            return;
        }

        if (_preview is { } current && current.Plot.Item != item)
            ClearPreview();

        var settings = CurrentSettings();
        if (!settings.Valid)
        {
            _preview = null;
            ShowOverlay(settings, $"Reduce the grid to {GridSettings.MaxCells} spots or fewer.");
            return;
        }

        var now = Environment.TickCount64;
        if (_pending is { } waiting && now >= waiting.Deadline)
        {
            _pending = null;
            _nextSurvey = now + 1000;
            _surveyMessage = "The soil check timed out.";
        }

        if (_pending is { Mode: SurveyMode.Confirm })
        {
            ShowOverlay(settings, "Checking the confirmed grid…");
            return;
        }

        if (AimAtGround(session, item, cursor, settings) is not { } target)
        {
            if (_preview is not null)
                ClearPreview();
            ShowOverlay(settings, "Aim at soil.");
            return;
        }

        var display = PreviewSpacing.ForAim(_previewSpacing, item, target.Layout);
        if (_preview is not { } shown || !SameSpot(shown.Plot, target) ||
            (shown.Cells is null && shown.DisplayLayout?.Settings != display?.Settings))
        {
            _preview = new Preview(target, display?.Positions() ?? [], null, DisplayLayout: display);
            _surveyMessage = null;
        }

        if (_pending is null && now >= _nextSurvey && (_preview.Cells is null || now >= _nextPreviewRefresh))
            RequestSurvey(_preview, SurveyMode.Preview);

        ShowOverlay(settings, _surveyMessage ?? (_preview.DisplayLayout is null ? "Checking spacing…" :
            _preview.Cells is null ? "Checking soil…" : _preview.Result), _preview.StackStatus);
    }

    private Plot? AimAtGround(uint session, ItemId item, GamePlantingCursor.Transform? cursor, GridSettings settings)
    {
        WorldPosition anchor;
        byte material;
        Quaternion rotation;
        if (cursor is { Material: > 0 } resolved)
        {
            anchor = resolved.Position;
            material = resolved.Material;
            rotation = resolved.Rotation;
        }
        else if (Crosshair.Available && Crosshair.TryGet(out var hit) && hit.IsFresh &&
                 hit.Position is { } aimed && hit.Normal is { Y: >= 0.7f } && hit.VoxelMaterial is > 0)
        {
            anchor = cursor?.Position ?? aimed;
            material = hit.VoxelMaterial.Value;
            rotation = cursor?.Rotation ?? Quaternion.Identity;
        }
        else
            return null;

        var layout = GridLayout.At(anchor, settings, _quarterTurns);
        return new Plot(session, item, material, layout, rotation);
    }

    private static bool SameSpot(Plot shown, Plot target) =>
        shown.Session == target.Session && shown.Item == target.Item && shown.Material == target.Material &&
        shown.Layout.Settings == target.Layout.Settings && shown.Layout.Heading == target.Layout.Heading &&
        shown.Layout.Anchor.DistanceTo(target.Layout.Anchor) < 0.125;

    private void RequestSurvey(Preview preview, SurveyMode mode)
    {
        var plot = preview.Plot;
        var layout = mode == SurveyMode.CheckBatch && preview.DisplayLayout is { } surveyed ? surveyed : plot.Layout;
        var request = new SurveyRequest(++_surveyId, plot.Item.Value, plot.Material, layout, mode);
        var now = Environment.TickCount64;
        _nextSurvey = now + SurveyIntervalMs;
        _pending = new PendingSurvey(request.Id, plot, preview, mode, now + 7000);
        _surveyMessage = null;

        if (Client.IsHosting)
        {
            var player = Client.LocalPlayer;
            Context.Scheduler.Post(() =>
            {
                if (Client.ClientWorldSession == plot.Session)
                    StartSurvey(player, request, reply => Client.Post(() => AcceptSurvey(reply)),
                        mode == SurveyMode.Confirm ? feedback => Client.Post(() => AcceptPlacementFeedback(feedback)) : null);
            });
        }
        else if (!Network.Available || _channel is not { ReachesServer: true } channel || !channel.SendToServer(request))
        {
            _pending = null;
            _nextSurvey = now + 1000;
            _surveyMessage = "Update Embervale Cultivation on both the client and server.";
        }
    }

    private void OnSurveyReply(SurveyReply reply, NetContext context)
    {
        if (Client.IsRemote && context.Sender.IsServer)
            AcceptSurvey(reply);
    }

    private void OnPlacementFeedback(PlacementFeedback feedback, NetContext context)
    {
        if (Client.IsRemote && context.Sender.IsServer)
            Client.Post(() => AcceptPlacementFeedback(feedback));
    }

    private void AcceptPlacementFeedback(PlacementFeedback feedback)
    {
        if (_batch is { Retrying: false, TracksPlacements: true } batch && batch.Id == feedback.BatchId &&
            batch.Preview.Plot.Session == Client.ClientWorldSession)
            batch.Pace.Observe(feedback);
    }

    private void AcceptSurvey(SurveyReply reply)
    {
        if (_pending is not { } pending || reply.Id != pending.Id)
            return;

        _pending = null;
        if (pending.Mode == SurveyMode.CheckBatch)
        {
            if (_batch is { } batch)
                CheckBatchResult(batch, reply);
            return;
        }
        if (pending.Plot.Session != Client.ClientWorldSession || !InPlay() || ReadSelectedPlant(out _) != pending.Plot.Item)
            return;

        var requested = pending.Plot.Layout.Settings;
        var actual = requested with { PlantSpacing = reply.PlantSpacing, RowSpacing = reply.RowSpacing };
        bool valid = reply.Status == SurveyStatus.Ready && reply.Cells.Length == requested.Count && actual.Valid &&
            actual.PlantSpacing >= requested.PlantSpacing && actual.RowSpacing >= requested.RowSpacing &&
            reply.Cells.All(cell => double.IsFinite(cell.Height) && Enum.IsDefined(cell.State));

        // Spacing describes the item and minimums. Soil readings only describe the surveyed plot.
        if (valid && requested.AutoSpacing)
            _previewSpacing = new PreviewSpacing(pending.Plot.Item, requested, actual);

        if (!ReferenceEquals(pending.Preview, _preview) || requested != CurrentSettings())
            return;

        if (!valid)
        {
            _surveyMessage = reply.Status switch
            {
                SurveyStatus.Invalid => "Aim at a closer patch of soil.",
                SurveyStatus.Busy => "Waiting for the server’s soil check…",
                SurveyStatus.SeedlingChanged => "Waiting for the server to see the selected seedling…",
                SurveyStatus.ModConflict => "Disable the other planting mod on the host or server.",
                _ => "The server’s soil check is unavailable."
            };
            _preview = pending.Preview with { Cells = null };
            _nextSurvey = Environment.TickCount64 + 500;
            if (pending.Mode == SurveyMode.Confirm)
                Hud.Toast(_surveyMessage);
            return;
        }

        var layout = pending.Plot.Layout with { Settings = actual };
        var positions = layout.Positions();
        var summary = DescribeSoil(reply.Cells);
        int ready = reply.Cells.Count(cell => cell.State == CellState.MatchingGround);
        if (!reply.CropsChecked)
            summary += "  ·  crop detection unavailable";
        if (reply.EstimatedSpacing)
            summary += "  ·  estimated spacing";
        _nextPreviewRefresh = Environment.TickCount64 + PreviewRefreshMs;
        if (pending.Mode == SurveyMode.Preview && pending.Preview.DisplayLayout == layout &&
            pending.Preview.Cells is { } oldCells && oldCells.AsSpan().SequenceEqual(reply.Cells) &&
            pending.Preview.Result == summary && pending.Preview.Seedlings == reply.Seedlings)
            return;

        string stackStatus = reply.Seedlings is int count
            ? $"{Math.Min(ready, count)} of {ready} ready spots plantable  ·  {count} selected"
            : "Selected seedling count unavailable";
        _preview = pending.Preview with { DisplayLayout = layout, Positions = positions, Cells = reply.Cells, Result = summary,
            Seedlings = reply.Seedlings, Ready = ready, StackStatus = stackStatus };
        if (pending.Mode != SurveyMode.Confirm)
            return;

        if (pending.Preview.DisplayLayout != layout || pending.Preview.Cells is not { } previous || !previous.AsSpan().SequenceEqual(reply.Cells))
        {
            Hud.Toast("The ground check changed. Review the grid and click again.");
            return;
        }

        var targets = GridPlacement.Targets(positions, reply.Cells, layout.Anchor, reply.Seedlings);
        if (targets.Length != 0)
            _batch = new PlacementBatch(reply.Id, _preview, targets, _preferences!.Value.PlantingIntervalMs, reply.TracksPlacements);
        else if (reply.Seedlings == 0)
            Hud.Toast("The selected stack is empty.");
    }

    private void AdvanceBatch(PlacementBatch batch, ItemId selected)
    {
        var plot = batch.Preview.Plot;
        var now = Environment.TickCount64;
        if (_pending is { Mode: SurveyMode.CheckBatch } verification)
        {
            batch.Stopping |= selected != plot.Item;
            if (now >= verification.Deadline)
                FinishBatch(batch);
            return;
        }

        if (batch.Request is { } inflight)
        {
            var state = inflight.State;
            if (state is BuildingInputState.Queued or BuildingInputState.Pressed)
            {
                if (selected == plot.Item)
                    return;
                inflight.Cancel();
            }
            batch.Request = null;
            if (state == BuildingInputState.Dispatched)
            {
                if (!batch.Retrying && batch.TracksPlacements)
                    batch.Pace.RecordDispatch(batch.Pass[batch.SentInPass].Index, now);
                batch.SentInPass++;
                batch.SentTotal++;
                batch.LastDispatch = now;
                batch.NextSubmit = now + batch.Interval;
            }
            else
                batch.Stopping = true;
        }

        batch.Stopping |= selected != plot.Item;
        if (batch.Stopping || batch.SentInPass == batch.Pass.Length)
        {
            if (batch.SentTotal == 0)
            {
                Hud.Toast("Planting stopped before sending a placement.");
                ClearPreview();
                return;
            }

            if (batch.CheckAfter == 0)
                batch.CheckAfter = now + PlantingSettleMs;
            ShowOverlay(plot.Layout.Settings, "Checking planted spots…");
            if (now >= batch.CheckAfter)
            {
                RequestSurvey(batch.Preview, SurveyMode.CheckBatch);
                if (_pending is null)
                    FinishBatch(batch);
            }
            return;
        }
        if (!batch.Retrying && batch.TracksPlacements && batch.Pace.Adjust(now))
            batch.NextSubmit = Math.Max(batch.NextSubmit, batch.LastDispatch + batch.Interval);
        if (now < batch.NextSubmit)
            return;
        if (!BuildingInput.Available)
        {
            ClearPreview();
            Hud.Toast("Planting input is unavailable on this game or Kiln build.");
            return;
        }

        var result = BuildingInput.Place(batch.Pass[batch.SentInPass].Position, plot.Rotation, expectedSession: plot.Session);
        if (!result.Ok || result.Request is not { } request)
        {
            if (result.Refusal == BuildingInputRefusal.Busy)
            {
                if (batch.BusyUntil == 0)
                    batch.BusyUntil = now + MaxBusyWaitMs;
                if (now < batch.BusyUntil)
                {
                    batch.NextSubmit = now + batch.Interval;
                    ShowOverlay(plot.Layout.Settings, "Waiting for planting input…");
                    return;
                }
            }

            Hud.Toast($"Planting stopped. {result.Reason}");
            batch.Stopping = true;
            return;
        }

        batch.Request = request;
        batch.BusyUntil = 0;
        var action = batch.Retrying ? "Filling empty spots" : "Planting";
        ShowOverlay(plot.Layout.Settings, $"{action} {batch.SentInPass}/{batch.Pass.Length}  ·  {batch.Interval} ms  ·  G + Backspace to stop");
    }

    private void CheckBatchResult(PlacementBatch batch, SurveyReply result)
    {
        if (result is not { Status: SurveyStatus.Ready, CropsChecked: true } ||
            result.Cells.Length != batch.Preview.Positions.Length)
        {
            FinishBatch(batch);
            return;
        }

        var plot = batch.Preview.Plot;
        if (!batch.Retrying && !batch.Stopping && batch.SentInPass == batch.Pass.Length &&
            Client.ClientWorldSession == plot.Session && InPlay() && ReadSelectedPlant(out _) == plot.Item)
        {
            var empty = GridPlacement.EmptyTargets(batch.Pass, result.Cells)
                .Where(target => !batch.Pace.IsProtected(target.Index))
                .Take(result.Seedlings ?? batch.Pass.Length)
                .ToArray();
            if (empty.Length > 0)
            {
                batch.Retry(empty);
                return;
            }
        }

        int filled = batch.OriginalTargets.Count(target => result.Cells[target.Index].State == CellState.Occupied);
        int outOfReach = result.Cells.Count(cell => cell.State == CellState.OutsideSurvey);
        var message = $"Crops found at {filled} of {batch.OriginalTargets.Length} batch spots.";
        if (batch.OriginalTargets.Length < batch.Preview.Ready)
            message += $" The selected stack limited this batch to {batch.OriginalTargets.Length} of {batch.Preview.Ready} ready spots.";
        if (filled < batch.OriginalTargets.Length && result.Seedlings == 0)
            message += " The selected stack is empty.";
        else if (outOfReach > 0)
            message += $" {outOfReach} grid spots were out of reach. Move closer to plant them.";
        else if (filled < batch.OriginalTargets.Length)
            message += " Check reach, space and your seedling stack before another pass.";
        FinishBatch(batch, message);
    }

    private void FinishBatch(PlacementBatch batch, string? message = null)
    {
        message ??= $"Sent {batch.SentTotal} placement requests. Crop verification was unavailable.";
        Log.Info($"{message} Placement requests: {batch.SentTotal}. Requested delay: {batch.RequestedInterval} ms. " +
            $"First pass ended at {batch.Pace.Interval} ms. " +
            (batch.Retrying ? $"Retry delay: {batch.Interval} ms." : "No retry.") +
            $" Elapsed from confirmation to result: {Environment.TickCount64 - batch.StartedAt} ms.");
        Hud.Toast(message);
        ClearPreview();
    }

    private void ShowOverlay(GridSettings settings, string status, string? stackStatus = null)
    {
        var current = _overlay;
        if (current?.Settings == settings && ReferenceEquals(current.Preview, _preview) && current.Status == status &&
            current.StackStatus == stackStatus)
            return;
        _overlay = new Overlay(settings, _preview, status, stackStatus);
    }
}
