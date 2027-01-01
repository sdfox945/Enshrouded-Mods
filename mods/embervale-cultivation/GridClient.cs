using System.Numerics;
using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private const int MaxBusyWaitMs = 1500;
    private const int SurveyIntervalMs = 200;
    private const int PreviewRefreshMs = 2000;
    private const uint GridKey = 'G';
    private const uint RotateKey = 'R';
    private const uint LeftButton = 0x01;
    private const uint Backspace = 0x08;
    private const uint WheelUp = 0x100;
    private const uint WheelDown = 0x101;

    private sealed record Plot(uint Session, ItemId Item, byte Material, GridLayout Layout, Quaternion Rotation);
    private sealed record PendingSurvey(uint Id, Plot Plot, Preview Preview, SurveyMode Mode, long Deadline,
        PlantingDiagnostics? Diagnostics);
    private sealed record Preview(Plot Plot, WorldPosition[] Positions, SurveyCell[]? Cells, string Result = "",
        GridLayout? DisplayLayout = null, int? Seedlings = null, int Ready = 0, string? StackStatus = null,
        SurveyReach? Reach = null);

    private sealed record PinnedGrid(Plot Plot, GridContinuation Continuation, uint BatchId, PlacementTarget[] Attempted,
        PlacementBatch? Review);
    private sealed record Overlay(GridSettings Settings, Preview? Preview, string Status, string? StackStatus,
        PlantingPanelStatus Presentation, PlantingPanel Panel);
    private sealed class PlacementBatch(uint id, Preview preview, PlacementTarget[] targets, PlacementTarget[] beyondReach, int eligible,
        int interval, bool tracksPlacements, SelectedStack? startingStock, SurveyReach? reach, PlantingDiagnostics? diagnostics)
    {
        internal readonly PlantingScope Scope = new(id, preview.Plot.Session, preview.Plot.Item.Value);
        internal uint Id => Scope.BatchId;
        internal readonly Preview Preview = preview;
        internal readonly PlacementTarget[] OriginalTargets = [.. targets, .. beyondReach];
        internal readonly int InitiallyBeyondReach = beyondReach.Length;
        internal readonly long StartedAt = Environment.TickCount64;
        internal PlacementTarget[] Pass = targets;
        internal readonly int RequestedInterval = interval;
        internal readonly PlantingPace Pace = new();
        internal readonly VerificationRetry SurveyRetry = new();
        internal readonly PlantingAimGate AimGate = new();
        internal readonly List<PlacementTarget> PendingReach = [.. beyondReach];
        internal readonly List<PlacementTarget> PendingTargetRefresh = [];
        internal readonly PlantingTargetRefresh TargetRefresh = new();
        internal PlacementTarget[]? AwaitingRecoveryReach;
        internal readonly HashSet<int> ReachAdmissions = [];
        internal int AdmissionPasses;
        internal int RecoveryPasses;
        internal int ReachRechecks;
        internal bool TargetingRechecked;
        internal bool UsedOccupancyRecovery;
        internal bool OccupancyRecovery;
        internal SurveyReach? Reach = reach;
        internal long ReachAt = Environment.TickCount64;
        internal long NextOriginAt;
        internal PlacementTarget? CursorTarget;
        internal WorldPosition? PreviousCursorTarget;
        internal ulong AppliedBefore;
        internal long? CursorAppliedAt;
        internal long CursorDeadline;
        internal bool CursorFallback;
        internal bool YieldToPinned;
        internal long PausedAt;
        internal long PausedMs;
        internal string? PauseReason;
        internal WorldPosition? LastTarget;
        internal Vector3? LastAim;
        internal bool SawPlacement;
        internal int SentWithoutPlacement;
        internal readonly bool TracksPlacements = tracksPlacements;
        internal readonly SelectedStack? StartingStock = startingStock;
        internal readonly PlantingDiagnostics? Diagnostics = diagnostics;
        internal readonly int Eligible = eligible;
        internal int Interval => Retrying ? GridPlacement.RetryInterval(RequestedInterval) : RequestedInterval;
        internal int NextInPass;
        internal ToolInputSession? Hotbar;
        internal IDisposable? GroundActions;
        internal long GroundLeaseUntil;
        internal long GroundSampleAt;
        internal long GroundInputAt;
        internal bool GroundHoldUnavailable;
        internal long? DodgeSince;
        internal IDisposable? HotbarInput;
        internal PlantingHotbarGuard HotbarGuard = new();
        internal int RetryRequests;
        internal int SentTotal;
        internal long LastDispatch;
        internal long BusyUntil;
        internal bool Stopping;
        internal bool SelectionInterrupted;
        internal bool PreserveOnStop;
        internal GridVerificationWait? VerificationWait;
        internal bool WaitedForVerification;
        internal long VerificationWaitMs;
        internal long VerificationResumedAt;
        internal bool Retrying;
        internal PlantingAim QueuedAim;
        internal bool QueuedOccupancy;
        internal BuildingInputRequest? Request;
        internal (int Index, long Since)? UnsettledInput;

        internal bool CanSubmit(int index) => OccupancyRecovery
            ? Pace.CanTryOccupancyRecovery(index) : Pace.CanSubmit(index, Retrying);

        internal void BeginPass(PlacementTarget[] pass, bool retry, bool occupancyRecovery = false)
        {
            Pass = pass;
            NextInPass = 0;
            SurveyRetry.Reset();
            Retrying = retry;
            OccupancyRecovery = occupancyRecovery;
            if (retry && !occupancyRecovery)
                RecoveryPasses++;
        }
    }

    private readonly GamePlantingCursor _gameCursor = new();
    private KilnTask? _cursorTask;
    private uint _cursorTaskSession;
    private GamePlantingCursor.ClientSample? _hostedCursor;
    private PreviewSpacing? _previewSpacing;
    private Preview? _preview;
    private PinnedGrid? _pinnedGrid;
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
    private EntityId _clientPlayer;
    private volatile bool _pinUnlockAvailable;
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

        if ((!_controlsActive && (!_pinUnlockAvailable || press.VirtualKey is not (GridKey or Backspace))) ||
            !press.Down || press.Repeat || press.Captured || press.TextInput || !InPlay())
            return false;

        // Never pass manual placement through a target override. The next click uses the native cursor.
        if (!_gridKeyHeld && press.VirtualKey == LeftButton && _plantingCursor is not null)
        {
            Client.Post(CancelGrid);
            return true;
        }

        if ((press.Mods & ~KeyMods.Shift) != KeyMods.None)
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
            (press.Mods & ~KeyMods.Shift) != KeyMods.None || press.VirtualKey is not (WheelUp or WheelDown) || !InPlay())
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
        {
            ReleasePinForLayoutChange();
            QueueWheelSettings(resized);
        }
    }

    private void RotateGrid()
    {
        if (InPlay() && _controlsActive && _batch is null && _pending is not { Mode: SurveyMode.Confirm })
        {
            ReleasePinForLayoutChange();
            _quarterTurns = (_quarterTurns + 1) % 4;
        }
    }

    private void ReleasePinForLayoutChange()
    {
        if (_pinnedGrid is not null)
            ClearPreview("Grid layout changed.");
    }

    private void ConfirmGrid(Preview? displayed)
    {
        if (!InPlay() || !_controlsActive || _batch is not null || _pending is { Mode: SurveyMode.Confirm })
            return;

        if (displayed?.Cells is not { } cells)
        {
            TraceGridClick(_surveyMessage ?? "Waiting for the first ground check.");
            if (_surveyMessage is { } message)
                Hud.Toast(message);
            return;
        }

        if (_preview is not { } current || displayed.Plot != current.Plot ||
            displayed.Plot.Session != Client.ClientWorldSession ||
            displayed.Plot.Layout.Settings != CurrentSettings() || ReadSelectedPlant(out _) != displayed.Plot.Item)
        {
            TraceGridClick("The aim, layout, selected item or world changed before confirmation.");
            return;
        }

        if (!cells.Any(cell => cell.State == CellState.MatchingGround) && _pinnedGrid?.Review is null)
        {
            TraceGridClick($"No ready spots. {displayed.Result}");
            Hud.Toast(displayed.Result);
            return;
        }

        // The player confirms the layout they saw. Moving the camera after the click cannot retarget it.
        // The confirm request supersedes a refresh of the same player's preview.
        _preview = displayed;
        RequestSurvey(displayed, SurveyMode.Confirm);
    }

    private void CancelGrid()
    {
        bool isPlanting = _batch is not null || _pending is { Mode: SurveyMode.Confirm };
        if (!isPlanting && _pinnedGrid is null)
            return;

        ClearPreview("Cancelled by the player.");
        _nextSurvey = 0;
        Hud.Toast(isPlanting ? "Grid planting stopped." : "Planting grid unlocked.");
    }

    private void ClearPreview(string? reason = null, bool keepPinned = false)
    {
        ReleaseGroundActions(_batch, reason ?? "grid closed");
        ReleaseHotbar(_batch, reason ?? "grid closed");
        _batch?.Request?.Cancel();
        ReleasePlantingCursor(_batch);
        FlushDiagnostics(_batch?.Diagnostics ?? _pending?.Diagnostics, reason ?? "Grid closed.");
        _batch = null;
        _preview = null;
        if (!keepPinned)
            _pinnedGrid = null;
        _pinUnlockAvailable = _pinnedGrid is not null;
        _pending = null;
        _overlay = null;
        _surveyMessage = null;
    }

    private ItemId ReadSelectedPlant(out GamePlantingCursor.Transform? cursor) => ReadSelectedPlant(out cursor, out _, out _);

    private ItemId ReadSelectedPlant(out GamePlantingCursor.Transform? cursor, out PlantingAim aim, out long sampledAt)
    {
        cursor = null;
        aim = PlantingAim.Unknown;
        sampledAt = 0;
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
            aim = reading.Aim;
            sampledAt = reading.Timestamp;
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
        var player = Client.HasLocalPlayer ? Client.LocalPlayer : default;
        if (session != _clientSession || !player.IsNone && !_clientPlayer.IsNone && player != _clientPlayer)
        {
            ClearPreview("Client world changed.");
            _cursorTask?.Cancel();
            _cursorTask = null;
            _hostedCursor = null;
            _clientSession = session;
            _clientPlayer = default;
            _previewSpacing = null;
            _quarterTurns = 0;
            _nextSurvey = 0;
        }
        if (!player.IsNone)
            _clientPlayer = player;

        if (!Client.InGame)
        {
            _controlsActive = false;
            _gridKeyHeld = false;
            ClearPreview("Client left the world.");
            _clientPlayer = default;
            return;
        }
        if (!InPlay() || player.IsNone)
        {
            _controlsActive = false;
            _gridKeyHeld = false;
            InterruptForMenu();
            return;
        }

        var item = ReadSelectedPlant(out var cursor, out var aim, out var sampledAt);
        _controlsActive = !item.IsNone && _keys is { Ok: true, Pointer: true } && _wheel is { Ok: true, Mouse: true };
        if (_batch is { } batch)
        {
            try
            {
                AdvanceBatch(batch, item, cursor, aim, sampledAt);
            }
            catch (KilnUnavailableException)
            {
                ClearPreview("Kiln planting capability became unavailable.");
                Hud.Toast("A Kiln planting capability became unavailable. Planting stopped.");
            }
            catch
            {
                ClearPreview("Unexpected planting error.");
                throw;
            }
            return;
        }

        var settings = CurrentSettings();
        if (_pinnedGrid is { } retained && retained.Plot.Layout.Settings != settings)
            ClearPreview("Pinned grid layout changed.");
        _pinUnlockAvailable = _pinnedGrid is not null;
        if (_pinnedGrid is { } hidden && hidden.Plot.Item != item)
        {
            ClearPreview("Pinned grid waiting for its original seedling.", keepPinned: true);
            return;
        }
        if (item.IsNone)
        {
            _gridKeyHeld = false;
            ClearPreview("No seedling selected.");
            return;
        }

        if (_preview is { } current && current.Plot.Item != item)
            ClearPreview("Selected seedling changed.");

        if (!settings.Valid)
        {
            _preview = null;
            ShowOverlay(settings, $"Reduce the grid to {GridSettings.MaxCells} spots or fewer.");
            return;
        }

        var now = Environment.TickCount64;
        if (_pending is { } waiting && now >= waiting.Deadline)
        {
            FlushDiagnostics(waiting.Diagnostics, $"{waiting.Mode} survey {waiting.Id} timed out.");
            _pending = null;
            _nextSurvey = now + 1000;
            _surveyMessage = "The soil check timed out.";
        }

        if (_pending is { Mode: SurveyMode.Confirm })
        {
            ShowOverlay(settings, "Checking the confirmed grid…");
            return;
        }

        if ((_pinnedGrid?.Plot ?? AimAtGround(session, item, cursor, settings)) is not { } target)
        {
            if (_preview is not null)
                ClearPreview();
            ShowOverlay(settings, "Aim at soil.");
            return;
        }

        var display = _pinnedGrid?.Continuation.Layout ?? PreviewSpacing.ForAim(_previewSpacing, item, target.Layout);
        if (_preview is not { } shown || !SameSpot(shown.Plot, target) ||
            (shown.Cells is null && shown.DisplayLayout?.Settings != display?.Settings))
        {
            _preview = new Preview(target, display?.Positions() ?? [], null, DisplayLayout: display);
            _surveyMessage = null;
        }

        if (_pending is null && now >= _nextSurvey && (_preview.Cells is null || now >= _nextPreviewRefresh))
            RequestSurvey(_preview, SurveyMode.Preview);

        string status = _surveyMessage ?? (_preview.DisplayLayout is null ? "Checking spacing…" :
            _preview.Cells is null ? "Checking soil…" : _preview.Result);
        ShowOverlay(settings, _pinnedGrid is null ? status : $"Grid pinned  ·  {status}", _preview.StackStatus);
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
        var diagnostics = mode switch
        {
            SurveyMode.Confirm when DiagnosticsEnabled => new PlantingDiagnostics(request.Id, layout.Settings.Columns, now),
            SurveyMode.CheckBatch => _batch?.Diagnostics,
            _ => null
        };
        if (mode == SurveyMode.Confirm && diagnostics is not null)
        {
            var shown = preview.DisplayLayout ?? layout;
            diagnostics.Record(FormattableString.Invariant(
                $"Item=0x{request.Item:x8}; {shown.Settings.Rows}x{shown.Settings.Columns} at {shown.Settings.PlantSpacing * GridSettings.SpacingUnit:0.##}x{shown.Settings.RowSpacing * GridSettings.SpacingUnit:0.##} m; soil={plot.Material}; heading={layout.Heading:0.##}; pinned={_pinnedGrid is not null}; hosting={Client.IsHosting}; preview refresh={_pending?.Mode == SurveyMode.Preview}; {preview.Result}; selected={preview.Seedlings?.ToString() ?? "unknown"}."));
        }
        diagnostics?.Record($"Requesting {mode} survey {request.Id}.");
        _nextSurvey = now + SurveyIntervalMs;
        _pending = new PendingSurvey(request.Id, plot, preview, mode, now + 7000, diagnostics);
        _surveyMessage = null;

        if (Client.IsHosting)
        {
            if (mode != SurveyMode.Preview)
                request = request with { IncludeSlopes = true, TraceReach = diagnostics is not null };
            var player = Client.LocalPlayer;
            Context.Scheduler.Post(() =>
            {
                if (Client.ClientWorldSession == plot.Session)
                    StartSurvey(player, request, reply => Client.Post(() => AcceptSurvey(reply)),
                        mode == SurveyMode.Confirm ? feedback => Client.Post(() => AcceptPlacementFeedback(feedback)) : null,
                        reportReach: true, reportStock: true);
            });
        }
        else
        {
            var channel = Network.Available && _placementChannel is { ReachesServer: true } tracked
                ? tracked : diagnostics is not null && Network.Available &&
                    _reachChannel is { ReachesServer: true } diagnosticsChannel ? diagnosticsChannel : _channel;
            if (channel is not null && channel == _placementChannel && diagnostics is not null)
                request = request with { TraceReach = true };
            if (mode != SurveyMode.Preview && channel is not null && channel == _placementChannel &&
                channel.MaxMessageBytes >= SurveyReply.MaximumSlopedReplyBytes &&
                _originChannel is { ReachesServer: true })
                request = request with { IncludeSlopes = true };
            if (!Network.Available || channel is not { ReachesServer: true } || !channel.SendToServer(request))
            {
                diagnostics?.Record($"{mode} survey {request.Id} could not reach the server.");
                if (mode == SurveyMode.Confirm)
                    FlushDiagnostics(diagnostics);
                _pending = null;
                _nextSurvey = now + 1000;
                _surveyMessage = "Update Embervale Cultivation on both the client and server.";
            }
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
        if (!IsPlacementWorld(_clientSession))
            return;
        if (_batch is { TracksPlacements: true } batch && batch.Scope.Accepts(feedback, Client.ClientWorldSession))
        {
            int lateBefore = batch.Pace.LateReceipts;
            if (batch.Pace.Observe(feedback, Environment.TickCount64))
            {
                if (feedback.Outcome == PlacementOutcome.Placed)
                {
                    batch.SawPlacement = true;
                    batch.SentWithoutPlacement = 0;
                }
                if (batch.Diagnostics is { } trace)
                    trace.Record($"Server feedback {trace.Spot(feedback.Index)}: {feedback.Outcome}; " +
                        $"late={lateBefore != batch.Pace.LateReceipts}; submissions={batch.Pace.Submissions(feedback.Index)}.");
            }
            return;
        }

        if (feedback.Outcome != PlacementOutcome.Placed || _pinnedGrid is not { } pinned ||
            pinned.BatchId != feedback.BatchId || pinned.Plot.Session != Client.ClientWorldSession)
            return;

        foreach (var target in pinned.Attempted)
        {
            if (target.Index != feedback.Index)
                continue;
            pinned.Continuation.Confirm(target);
            pinned.Review?.Pace.Observe(feedback, Environment.TickCount64);
            if (_batch is { } followup && followup.Preview.Plot == pinned.Plot)
                followup.Pace.SuppressPreviouslyPlaced(target.Index);
            _nextPreviewRefresh = 0;
            return;
        }
    }

    private void AcceptSurvey(SurveyReply reply)
    {
        if (_pending is not { } pending || reply.Id != pending.Id)
            return;

        _pending = null;
        var diagnostics = pending.Diagnostics;
        diagnostics?.Record($"{pending.Mode} survey {reply.Id}: {reply.Status}; cells={reply.Cells.Length}; crop check={reply.CropsChecked}; placement feedback={reply.TracksPlacements}; selected={reply.Seedlings?.ToString() ?? "unknown"}.");
        if (diagnostics is not null && reply.Status == SurveyStatus.Ready)
        {
            TraceSurveyReach(diagnostics, reply.Reach);
            if (reply.ItemDistanceCheckDisabled)
                diagnostics.Record("Server item data reports its native distance check disabled. The world survey still has a finite limit.");
        }
        if (pending.Mode == SurveyMode.CheckBatch)
        {
            if (!InPlay() || Client.LocalPlayer.IsNone)
                InterruptForMenu();
            else if (_batch is { } batch && IsPlacementWorld(batch.Preview.Plot.Session))
                CheckBatchResult(batch, reply);
            return;
        }
        if (pending.Plot.Session != Client.ClientWorldSession || !InPlay() || ReadSelectedPlant(out _) != pending.Plot.Item)
        {
            FlushDiagnostics(diagnostics, "Confirmation expired because the world, screen or selected item changed.");
            return;
        }

        var requested = pending.Plot.Layout.Settings;
        var actual = requested with { PlantSpacing = reply.PlantSpacing, RowSpacing = reply.RowSpacing };
        bool valid = reply.Status == SurveyStatus.Ready && reply.Cells.Length == requested.Count && actual.Valid &&
            actual.PlantSpacing >= requested.PlantSpacing && actual.RowSpacing >= requested.RowSpacing &&
            ValidSurveyCells(reply.Cells);

        // Spacing describes the item and minimums. Soil readings only describe the surveyed plot.
        if (valid && requested.AutoSpacing)
            _previewSpacing = new PreviewSpacing(pending.Plot.Item, requested, actual);

        if (!ReferenceEquals(pending.Preview, _preview) || requested != CurrentSettings())
        {
            FlushDiagnostics(diagnostics, "Confirmation expired because the shown grid changed.");
            return;
        }

        if (!valid)
        {
            _surveyMessage = reply.Status switch
            {
                SurveyStatus.Invalid => _pinnedGrid is null ? "Aim at a closer patch of soil." : "Move closer to the pinned grid.",
                SurveyStatus.Busy => "Waiting for the server’s soil check…",
                SurveyStatus.SeedlingChanged => "Waiting for the server to see the selected seedling…",
                SurveyStatus.ModConflict => "Disable the other planting mod on the host or server.",
                _ => "The server’s soil check is unavailable."
            };
            _preview = pending.Preview with { Cells = null };
            _nextSurvey = Environment.TickCount64 + 500;
            if (pending.Mode == SurveyMode.Confirm)
            {
                FlushDiagnostics(diagnostics, "Confirmation survey was unusable.");
                Log.Info($"Grid confirmation did not complete (survey: {reply.Status}).");
                Hud.Toast(_surveyMessage);
            }
            return;
        }

        var layout = pending.Plot.Layout with { Settings = actual };
        if (_pinnedGrid is { } pinned && pinned.Plot == pending.Plot && pinned.Continuation.Layout != layout)
        {
            ClearPreview("Pinned grid spacing changed.");
            FlushDiagnostics(diagnostics, "Pinned grid spacing changed.");
            Hud.Toast("Spacing changed. Aim again to preview the new grid.");
            return;
        }

        bool reviewing = pending.Mode == SurveyMode.Confirm && _pinnedGrid is { Review: not null } reviewPin &&
            reviewPin.Plot == pending.Plot;
        if (reviewing)
            ReconcilePinnedGrid(_pinnedGrid!, reply);
        var cells = _pinnedGrid is { } kept && kept.Plot == pending.Plot
            ? kept.Continuation.KeepConfirmed(reply.Cells) : reply.Cells;
        var refreshed = SurveyedPreview(pending.Preview, layout, reply with { Cells = cells });
        _nextPreviewRefresh = Environment.TickCount64 + PreviewRefreshMs;
        if (pending.Mode == SurveyMode.Preview && pending.Preview.DisplayLayout == layout &&
            pending.Preview.Cells is { } oldCells && oldCells.AsSpan().SequenceEqual(cells) &&
            pending.Preview.Result == refreshed.Result && pending.Preview.Seedlings == reply.Seedlings)
            return;

        _preview = refreshed;
        if (pending.Mode != SurveyMode.Confirm)
            return;
        if (reviewing)
        {
            FlushDiagnostics(diagnostics, "Pinned grid reviewed without sending planting inputs.");
            Hud.Toast(_pinnedGrid!.Review is null
                ? "Pinned spots checked. Use G + Left Click to fill verified gaps."
                : "Some pinned spots still need verification. Check your original seedling stack and try again.");
            return;
        }

        if (pending.Preview.DisplayLayout != layout || pending.Preview.Cells is not { } previous)
        {
            FlushDiagnostics(diagnostics, "Confirmed spacing differed from the shown grid.");
            Hud.Toast("Grid spacing changed. Review the updated grid and click again.");
            return;
        }

        var confirmed = GridPlacement.ConfirmedTargets(refreshed.Positions, previous, cells, layout.Anchor);
        var targets = GridPlacement.Serpentine(confirmed.Take(reply.Seedlings ?? confirmed.Length), layout.Settings.Columns);
        PlacementTarget[] beyondReach = reply.CropsChecked && reply.Stock is { Count: > 0 } stock
            ? GridPlacement.SurveyedBeyondReach(refreshed.Positions, cells)
                .Where(target => previous[target.Index].State is CellState.OutsideSurvey or CellState.MatchingGround &&
                    Math.Abs(previous[target.Index].Height - target.Position.Y) <= 0.125)
                .OrderBy(target => target.Position.DistanceTo(layout.Anchor))
                .Take(Math.Max(0, stock.Count - targets.Length)).ToArray()
            : [];
        if (diagnostics is not null)
        {
            TraceConfirmationChanges(diagnostics, previous, reply.Cells);
            TraceOutOfReach(diagnostics, refreshed.Positions, reply);
            diagnostics.Record($"Batch plan: {confirmed.Length} confirmed ready, {targets.Length} planned now, " +
                $"{beyondReach.Length} original spots retained for a fresh reach check; {refreshed.Result}.");
        }
        if (targets.Length != 0)
            _batch = new PlacementBatch(reply.Id, _preview, targets, beyondReach, confirmed.Length + beyondReach.Length,
                _preferences!.Value.PlantingIntervalMs, reply.TracksPlacements, reply.Stock, reply.Reach, diagnostics);
        else
        {
            FlushDiagnostics(diagnostics, "There were no eligible placements to send.");
            if (reply.Seedlings == 0)
                Hud.Toast("The selected stack is empty.");
            else if (refreshed.Ready > 0)
                Hud.Toast("Review the updated ready spots and click again.");
            else
                Hud.Toast("No spots in this grid are ready to plant.");
        }
    }

    private static bool ValidSurveyCells(SurveyCell[] cells) =>
        cells.All(cell => double.IsFinite(cell.Height) && Enum.IsDefined(cell.State));

    private static Preview SurveyedPreview(Preview previous, GridLayout layout, SurveyReply reply)
    {
        string summary = DescribeSoil(reply.Cells);
        var positions = previous.DisplayLayout == layout ? previous.Positions : layout.Positions();
        if (reply.Reach is { EstimatedReach: double estimate } reach)
        {
            int edge = 0;
            for (int index = 0; index < reply.Cells.Length; index++)
            {
                var cell = reply.Cells[index];
                if (cell.State == CellState.MatchingGround &&
                    reach.Origin.NearEstimatedReach(positions[index] with { Y = cell.Height }, estimate))
                    edge++;
            }
            if (edge > 0)
                summary += $"  ·  {edge} near reach limit";
        }
        if (!reply.CropsChecked)
            summary += "  ·  crop detection unavailable";
        if (reply.EstimatedSpacing)
            summary += "  ·  estimated spacing";
        int ready = reply.Cells.Count(cell => cell.State == CellState.MatchingGround);
        string stackStatus = reply.Seedlings is int count
            ? $"{Math.Min(ready, count)} of {ready} ready spots plantable  ·  {count} selected"
            : "Selected seedling count unavailable";
        return previous with { DisplayLayout = layout, Positions = positions,
            Cells = reply.Cells, Result = summary, Seedlings = reply.Seedlings, Ready = ready, StackStatus = stackStatus,
            Reach = reply.Reach };
    }

    private void AdvanceBatch(PlacementBatch batch, ItemId selected, GamePlantingCursor.Transform? cursor, PlantingAim aim, long sampledAt)
    {
        var plot = batch.Preview.Plot;
        var diagnostics = batch.Diagnostics;
        var now = Environment.TickCount64;
        bool sameSelection = batch.Scope.IsCurrent(Client.ClientWorldSession, selected.Value);
        if (batch.VerificationWait is not null)
        {
            AdvanceVerificationWait(batch, now, sameSelection);
            return;
        }
        if (!sameSelection && !batch.Stopping)
        {
            diagnostics?.Record("Selected seedling changed or was depleted during planting.");
            batch.SelectionInterrupted = true;
        }
        if (!batch.Stopping && !batch.YieldToPinned &&
            PlantingAimGate.Stalled(now, Math.Max(batch.StartedAt, batch.VerificationResumedAt), batch.LastDispatch))
        {
            diagnostics?.Record("No placement input was dispatched for 20 seconds. Preserving the grid for manual recovery.");
            batch.YieldToPinned = true;
        }
        UpdateGroundActions(batch, now, sameSelection);
        if (!MaintainHotbar(batch, now, sameSelection))
        {
            ReleaseGroundActions(batch, "gameplay input interrupted");
            batch.Stopping = true;
            batch.Request?.Cancel();
        }
        if (_pending is { Mode: SurveyMode.CheckBatch } verification)
        {
            batch.Stopping |= !sameSelection;
            if (now >= verification.Deadline)
            {
                diagnostics?.Record($"Verification survey {verification.Id} timed out.");
                CheckBatchResult(batch, new SurveyReply(verification.Id, SurveyStatus.Unavailable, []));
            }
            return;
        }

        if (batch.Request is { } inflight)
        {
            var state = inflight.State;
            int index = batch.Pass[batch.NextInPass].Index;
            if (state == BuildingInputState.Queued && batch.Pace.SkipPlacement(index) && inflight.Cancel())
            {
                if (diagnostics is not null)
                    diagnostics.Record($"Cancelled queued placement for {diagnostics.Spot(index)} after server feedback.");
                batch.Request = null;
                batch.NextInPass++;
                return;
            }
            if (state is BuildingInputState.Queued or BuildingInputState.Pressed)
            {
                if (sameSelection && !batch.Stopping && !batch.YieldToPinned)
                    return;
                bool cancelled = inflight.Cancel();
                state = inflight.State;
                if (!cancelled && state is BuildingInputState.Queued or BuildingInputState.Pressed)
                    batch.UnsettledInput = (index, now);
            }
            if (diagnostics is not null)
            {
                string status = batch.UnsettledInput is not null ? "Could not settle input on exit" : state.ToString();
                diagnostics.Record($"Input {inflight.Id} at {diagnostics.Spot(batch.Pass[batch.NextInPass].Index)}: {status}.");
            }
            batch.Request = null;
            if (state == BuildingInputState.Dispatched)
            {
                if (batch.Retrying && batch.Pace.IsConfirmed(index) && diagnostics is not null)
                    diagnostics.Record($"Retry for {diagnostics.Spot(index)} had already dispatched before the late confirmation could cancel it.");
                batch.Pace.RecordDispatch(index, now, batch.Interval, batch.TracksPlacements);
                if (!batch.Pace.IsConfirmed(index))
                    batch.SentWithoutPlacement++;
                if (batch.Retrying)
                {
                    batch.RetryRequests++;
                    if (!batch.OccupancyRecovery && batch.QueuedOccupancy)
                        batch.Pace.RecordRetryOccupancy(index);
                }
                diagnostics?.RecordAttempt(index, batch.QueuedAim, batch.Retrying, now);
                batch.NextInPass++;
                batch.SentTotal++;
                batch.LastDispatch = now;
            }
            else if (!batch.YieldToPinned)
                batch.Stopping = true;
        }

        if (!batch.Stopping && !sameSelection)
        {
            batch.Stopping = true;
        }
        if (!batch.Stopping && !batch.YieldToPinned)
            RequestActiveOrigin(batch, now);

        if (!batch.Stopping && !batch.YieldToPinned && batch.AwaitingRecoveryReach is { } waiting)
        {
            var currentOrigin = FreshOrigin(batch, now);
            if (currentOrigin is not null && waiting.Any(target => !OutsideActiveReach(target, currentOrigin)))
            {
                batch.AwaitingRecoveryReach = null;
                batch.ReachRechecks++;
                ResumeBatch(batch, now);
                diagnostics?.Record("Movement brought recovery targets back into estimated reach. Rechecking the original positions.");
                RequestSurvey(batch.Preview, SurveyMode.CheckBatch);
                if (_pending is null)
                    CheckBatchResult(batch, new SurveyReply(batch.Id, SurveyStatus.Unavailable, []));
                return;
            }
            if (!PauseBatch(batch, now, $"Move closer to reach {waiting.Length} recovery spots.", RecoveryReachWaitMs))
                return;
            batch.AwaitingRecoveryReach = null;
            batch.YieldToPinned = true;
        }

        // These cells stay in the operation. Recheck reach and late confirmations before submitting.
        while (!batch.Stopping && !batch.YieldToPinned && batch.NextInPass < batch.Pass.Length)
        {
            var next = batch.Pass[batch.NextInPass];
            if (batch.CanSubmit(next.Index))
            {
                if (!OutsideActiveReach(next, FreshOrigin(batch, now)))
                    break;
                if (!batch.Retrying)
                    batch.PendingReach.Add(next);
                if (diagnostics is not null)
                    diagnostics.Record($"Deferred {diagnostics.Spot(next.Index)} before dispatch: outside current reach estimate.");
            }
            batch.NextInPass++;
        }
        if (batch.Stopping || batch.YieldToPinned || batch.NextInPass == batch.Pass.Length)
        {
            ReleaseGroundActions(batch, "verifying or ending pass");
            if (batch.Stopping || batch.YieldToPinned)
                ReleaseHotbar(batch, "planting ended");
            ReleasePlantingCursor(batch);
            ResumeBatch(batch, now);
            if (batch.SentTotal == 0 && batch.Stopping)
            {
                Hud.Toast(batch.SelectionInterrupted
                    ? "Planting stopped because the selected seedling changed or ran out."
                    : "Planting stopped before sending a placement.");
                ClearPreview("Batch ended before any placement was sent.");
                return;
            }

            ShowOverlay(plot.Layout.Settings, "Checking planted spots…  ·  G + Backspace to stop");
            bool unsettled = batch.OriginalTargets.Any(target => batch.Pace.WasDispatched(target.Index) &&
                batch.Pace.Outcome(target.Index) == PlacementOutcome.Unknown && !batch.Pace.IsConfirmed(target.Index));
            long lastInput = Math.Max(batch.LastDispatch, batch.UnsettledInput?.Since ?? 0);
            if (now >= batch.SurveyRetry.NotBefore &&
                ((!unsettled && batch.UnsettledInput is null) || now - lastInput >= PlantingPace.UnresolvedSettleMs))
            {
                RequestSurvey(batch.Preview, SurveyMode.CheckBatch);
                if (_pending is null)
                    CheckBatchResult(batch, new SurveyReply(batch.Id, SurveyStatus.Unavailable, []));
            }
            return;
        }
        if (!BuildingInput.Available)
        {
            ClearPreview("Kiln building input became unavailable.");
            Hud.Toast("Planting input is unavailable on this game or Kiln build.");
            return;
        }

        var target = batch.Pass[batch.NextInPass];
        if ((batch.DodgeSince.HasValue || now >= batch.Pace.NextSubmitAt) && WaitForGroundAction(batch, now))
            return;
        if (!PreparePlantingTarget(batch, target, now, cursor, ReadLiveAim(aim), sampledAt) || now < batch.Pace.NextSubmitAt)
            return;

        var result = BuildingInput.Place(target.Position, plot.Rotation, expectedSession: plot.Session);
        if (!result.Ok || result.Request is not { } request)
        {
            if (result.Refusal == BuildingInputRefusal.Busy)
            {
                if (batch.BusyUntil == 0)
                {
                    if (diagnostics is not null)
                        diagnostics.Record($"Input busy at {diagnostics.Spot(target.Index)}: {result.Reason}");
                    batch.BusyUntil = now + MaxBusyWaitMs;
                }
                if (now < batch.BusyUntil)
                {
                    batch.Pace.Defer(now, batch.Interval);
                    ShowOverlay(plot.Layout.Settings, "Waiting for planting input…");
                    return;
                }
            }

            if (diagnostics is not null)
                diagnostics.Record($"Input refused at {diagnostics.Spot(target.Index)}: {result.Refusal}; {result.Reason}");
            Hud.Toast($"Planting stopped. {result.Reason}");
            batch.Stopping = true;
            return;
        }

        if (diagnostics is not null)
        {
            var point = target.Position;
            diagnostics.Record(FormattableString.Invariant(
                $"Queued input {request.Id} at {diagnostics.Spot(target.Index)} ({point.X:0.###}, {point.Y:0.###}, {point.Z:0.###}); retry={batch.Retrying}; interval={batch.Interval} ms."));
            TraceTargetContext(diagnostics, batch, target, cursor, aim, FreshOrigin(batch, now), sampledAt);
        }
        batch.LastTarget = target.Position;
        batch.QueuedAim = aim;
        batch.QueuedOccupancy = _plantingCursor is { Active: true } && batch.TargetRefresh.SawOccupied;
        batch.Request = request;
        batch.Pace.RecordSubmission(target.Index);
        batch.BusyUntil = 0;
        var action = batch.Retrying ? "Filling empty spots" : "Planting";
        ShowOverlay(plot.Layout.Settings, $"{action}  ·  {batch.Pace.ConfirmedCount}/{batch.OriginalTargets.Length} planted  ·  G + Backspace to stop");
    }

    private void CheckBatchResult(PlacementBatch batch, SurveyReply result)
    {
        var plot = batch.Preview.Plot;
        var now = Environment.TickCount64;
        if (batch.VerificationWait is { } wait)
        {
            bool sameSelection = IsPlacementWorld(plot.Session) && InPlay() && ReadSelectedPlant(out _) == plot.Item;
            if (wait.ShouldPin(now, sameSelection))
                PinVerificationWait(batch, now, sameSelection);
        }
        if (!batch.Stopping && !batch.YieldToPinned && batch.VerificationWait is null && batch.SurveyRetry.TryDefer(result.Status, now))
        {
            batch.Diagnostics?.Record("Verification was busy. Retrying the survey once.");
            return;
        }
        batch.Pace.CloseReceiptWindows(now);
        var layout = batch.Preview.DisplayLayout!.Value;
        bool usable = result.Status == SurveyStatus.Ready &&
            result.PlantSpacing == layout.Settings.PlantSpacing && result.RowSpacing == layout.Settings.RowSpacing &&
            result.Cells.Length == batch.Preview.Positions.Length && ValidSurveyCells(result.Cells);
        var status = result.Status;
        if (!usable)
        {
            batch.Diagnostics?.Record("Verification survey was unusable. Keeping previously established placements.");
            result = new SurveyReply(result.Id, result.Status, batch.Preview.Cells!);
        }

        if (result.CropsChecked)
        {
            // Harvesting or a later crop snapshot must never erase a positive observation.
            batch.Pace.ObserveCrops(batch.OriginalTargets, result.Cells);
            if (batch.Diagnostics is { } trace)
                TraceVerifiedSpots(trace, batch, result);
        }

        int filled = batch.OriginalTargets.Count(target => batch.Pace.IsConfirmed(target.Index));
        var stockCheck = SelectedStack.Reconcile(batch.StartingStock, result.Stock, filled);
        int? debit = batch.StartingStock is { } initial && result.Stock is { } current && initial.Slot == current.Slot
            ? initial.Count - current.Count : null;
        bool receivedFeedback = batch.TracksPlacements &&
            batch.OriginalTargets.Any(target => batch.Pace.Outcome(target.Index) != PlacementOutcome.Unknown);
        bool needsVerification = batch.OriginalTargets.Any(target => !batch.Pace.SkipPlacement(target.Index)) &&
            (!usable || !result.CropsChecked || stockCheck == StockCheck.MissingRead ||
                batch.OriginalTargets.Any(target => !batch.Pace.SkipPlacement(target.Index) &&
                    result.Cells[target.Index].State == CellState.Unavailable));
        bool outsideSurvey = FreshOrigin(batch, now) is { } reading && !reading.Origin.WithinGridSurvey(layout.Anchor);
        if (!batch.Stopping && !batch.YieldToPinned && needsVerification &&
            IsPlacementWorld(plot.Session) && InPlay() && ReadSelectedPlant(out _) == plot.Item &&
            GridVerificationWait.MayWait(status, outsideSurvey, needsVerification, stockCheck) &&
            (!batch.WaitedForVerification || batch.VerificationWait is { } deferred && !deferred.Expired(now)))
        {
            BeginVerificationWait(batch, now, status, filled);
            return;
        }
        EndVerificationWait(batch, now, usable ? "fresh verification returned" : "verification ended without a usable survey");
        bool safeToRetry = result.CropsChecked && (batch.WaitedForVerification || batch.PreserveOnStop
            ? stockCheck == StockCheck.Reconciled : PlantingPace.CanRecover(stockCheck, receivedFeedback));
        if (batch.Diagnostics is { } diagnostics)
            diagnostics.RecordImportant($"Recovery check: {filled} unique confirmations; stock={stockCheck}; net slot decrease={debit?.ToString() ?? "unknown"}; crops checked={result.CropsChecked}.");

        if (!batch.Stopping && !batch.YieldToPinned &&
            batch.NextInPass == batch.Pass.Length && safeToRetry &&
            Client.ClientWorldSession == plot.Session && InPlay() && ReadSelectedPlant(out _) == plot.Item)
        {
            var pending = batch.PendingReach;
            if (batch.AdmissionPasses < 2 && pending.Count + batch.PendingTargetRefresh.Count > 0)
            {
                var admitted = GridPlacement.AdmitReachTargets(pending.Concat(batch.PendingTargetRefresh), result.Cells,
                    batch.Pace, result.CropsChecked, stockCheck, result.Seedlings);
                if (admitted.Length > 0)
                {
                    int reseated = 0;
                    foreach (var target in admitted)
                    {
                        if (pending.RemoveAll(original => original.Index == target.Index) > 0)
                            batch.ReachAdmissions.Add(target.Index);
                        else
                            reseated++;
                        if (batch.Diagnostics is { } trace)
                            trace.Record($"Admitted original {trace.Spot(target.Index)} after a fresh ground, crop and stock check.");
                    }
                    if (reseated > 0)
                    {
                        batch.TargetingRechecked = true;
                        batch.PendingTargetRefresh.Clear();
                    }
                    batch.AdmissionPasses++;
                    batch.BeginPass(GridPlacement.Serpentine(admitted, layout.Settings.Columns), retry: false);
                    batch.Diagnostics?.Record($"Admitted {admitted.Length - reseated} locations from current reach and {reseated} after target refresh.");
                    return;
                }
            }

            PlacementTarget[] unresolved = [];
            if (batch.RecoveryPasses < 2)
            {
                unresolved = batch.OriginalTargets.Where(target => batch.Pace.WasDispatched(target.Index) &&
                    batch.Pace.CanSubmit(target.Index, retry: true)).ToArray();
                var empty = GridPlacement.EmptyTargets(unresolved, result.Cells, batch.Pace)
                    .Take(result.Seedlings ?? unresolved.Length).ToArray();
                if (empty.Length > 0)
                {
                    batch.BeginPass(GridPlacement.Serpentine(empty, layout.Settings.Columns), retry: true);
                    batch.Diagnostics?.Record($"Scheduled one retry for {empty.Length} dispatched spots still empty on fresh soil checks at {batch.Interval} ms.");
                    return;
                }
            }

            if (!batch.UsedOccupancyRecovery && !batch.CursorFallback)
            {
                var empty = GridPlacement.OccupancyRecoveryTargets(batch.OriginalTargets, result.Cells, batch.Pace,
                    result.CropsChecked, stockCheck, result.Seedlings);
                if (empty.Length > 0)
                {
                    batch.UsedOccupancyRecovery = true;
                    batch.BeginPass(GridPlacement.Serpentine(empty, layout.Settings.Columns), retry: true, occupancyRecovery: true);
                    batch.Diagnostics?.Record($"Scheduled one bounded occupancy recovery for {empty.Length} empty spots with reconciled stock.");
                    return;
                }
            }

            if (batch.ReachRechecks < 2 && result.Seedlings != 0 && result.Reach is { EstimatedReach: not null } currentReach)
            {
                var waitable = batch.AdmissionPasses < 2 && stockCheck == StockCheck.Reconciled
                    ? unresolved.Concat(pending.Where(target => batch.Pace.CanSubmit(target.Index, retry: false))) : unresolved;
                var outside = waitable.Where(target => result.Cells[target.Index].State == CellState.OutsideSurvey).ToArray();
                if (outside.Length > 0)
                {
                    batch.Reach = currentReach;
                    batch.ReachAt = now;
                    batch.AwaitingRecoveryReach = outside;
                    batch.Diagnostics?.Record($"Waiting to recheck {outside.Length} original locations currently outside estimated reach.");
                    return;
                }
            }
        }

        int? surveyed = result.CropsChecked
            ? batch.OriginalTargets.Count(target => result.Cells[target.Index].State == CellState.Occupied) : null;
        var continuation = _pinnedGrid is { } pinned && pinned.Plot == plot && pinned.Continuation.Layout == layout
            ? pinned.Continuation : new GridContinuation(layout);
        var checkedCells = GridPlacement.MarkConfirmed(result.Cells, batch.OriginalTargets, batch.Pace);
        continuation.Remember(checkedCells, batch.OriginalTargets);
        foreach (var target in batch.OriginalTargets)
        {
            bool uncertain = batch.UnsettledInput?.Index == target.Index || (!safeToRetry && batch.Pace.WasDispatched(target.Index));
            if (uncertain && !batch.Pace.SkipPlacement(target.Index))
                continuation.Hold(target);
        }

        checkedCells = continuation.KeepConfirmed(checkedCells);
        bool canKeep = IsPlacementWorld(plot.Session) && (!batch.Stopping || batch.PreserveOnStop);
        bool canShow = canKeep && InPlay() && ReadSelectedPlant(out _) == plot.Item;
        bool keepGrid = canKeep && GridContinuation.HasOpenSpots(checkedCells);
        int outOfReach = checkedCells.Count(cell => cell.State == CellState.OutsideSurvey);
        int ready = checkedCells.Count(cell => cell.State == CellState.MatchingGround);
        int held = checkedCells.Count(cell => cell.State == CellState.Unverified);
        var message = $"Planting confirmed at {filled} of {batch.OriginalTargets.Length} batch spots.";
        if (stockCheck == StockCheck.CountMismatch)
            message += " The seedling count could not be matched to the grid. Unverified spots are held for review.";
        if (batch.SelectionInterrupted && filled < batch.OriginalTargets.Length)
            message += " Planting stopped because the selected seedling changed or ran out.";
        if (batch.OriginalTargets.Length < batch.Eligible)
            message += $" The selected stack limited this batch to {batch.OriginalTargets.Length} of {batch.Eligible} ready spots.";
        if (keepGrid && result.Seedlings == 0)
            message += " The selected stack is empty.";
        else if (keepGrid && held > 0)
            message += $" Grid pinned. {held} spots need verification before planting again.";
        else if (keepGrid && outOfReach > 0)
            message += $" Grid pinned. Move closer to the {outOfReach} spots beyond the reach estimate, then use G + Left Click.";
        else if (keepGrid && ready > 0)
            message += $" Grid pinned. Use G + Left Click to retry the {ready} open spots.";
        else if (filled < batch.OriginalTargets.Length)
            message += " Check reach, space and your seedling stack before another pass.";
        var unfilled = batch.OriginalTargets.Where(target => !batch.Pace.IsConfirmed(target.Index)).ToArray();
        if (unfilled.Length > 0)
            Log.Info($"Unfilled batch spots (row, plant): {string.Join(", ", unfilled.Take(8).Select(target =>
                $"({target.Index / layout.Settings.Columns + 1}, {target.Index % layout.Settings.Columns + 1}) " +
                $"{result.Cells[target.Index].State}/{batch.Pace.Outcome(target.Index)}"))}.");

        FinishBatch(batch, message, surveyed, debit, stockCheck);
        _pinnedGrid = keepGrid ? new PinnedGrid(plot, continuation, batch.Id,
            batch.OriginalTargets.Where(target => batch.Pace.WasDispatched(target.Index) ||
                batch.UnsettledInput?.Index == target.Index).ToArray(), held > 0 ? batch : null) : null;
        _pinUnlockAvailable = _pinnedGrid is not null;
        if (canShow)
        {
            _preview = SurveyedPreview(batch.Preview, layout, result with { Cells = checkedCells });
            _nextPreviewRefresh = keepGrid ? 0 : Environment.TickCount64 + PreviewRefreshMs;
        }
    }

    private void FinishBatch(PlacementBatch batch, string? message = null, int? surveyed = null,
        int? debit = null, StockCheck stockCheck = StockCheck.Unavailable)
    {
        int placed = batch.OriginalTargets.Count(target => batch.Pace.Outcome(target.Index) == PlacementOutcome.Placed);
        int refused = batch.OriginalTargets.Count(target => batch.Pace.Outcome(target.Index) == PlacementOutcome.Refused);
        int protectedSpots = batch.OriginalTargets.Count(target => batch.Pace.Outcome(target.Index) == PlacementOutcome.Protected);
        int confirmed = batch.OriginalTargets.Count(target => batch.Pace.IsConfirmed(target.Index));
        int confirmedOnFirstInput = batch.OriginalTargets.Count(target =>
            batch.Pace.IsConfirmed(target.Index) && batch.Pace.Submissions(target.Index) == 1);
        int unresolved = batch.OriginalTargets.Count(target => batch.Pace.WasDispatched(target.Index) && !batch.Pace.SkipPlacement(target.Index));
        message ??= $"Planting confirmed at {confirmed} of {batch.OriginalTargets.Length} batch spots. Crop survey was unavailable.";
        Log.Info($"{message} Placement requests: {batch.SentTotal}. Requested delay: {batch.RequestedInterval} ms. " +
            (batch.RetryRequests > 0 ? $"Retry requests: {batch.RetryRequests} dispatched at {GridPlacement.RetryInterval(batch.RequestedInterval)} ms." : "No retry.") +
            $" Unique confirmed: {confirmed}; {placed} by server event; {confirmed - placed} by crop observation only." +
            $" Confirmed on first input: {confirmedOnFirstInput}. Initial reach exclusions kept: {batch.InitiallyBeyondReach}; reached during batch: {batch.ReachAdmissions.Count}." +
            $" Outcomes: {refused} refused, {protectedSpots} protected, {unresolved} sent and unresolved." +
            $" Crops present at final survey: {surveyed?.ToString() ?? "unavailable"}." +
            $" Selected stack net decrease: {debit?.ToString() ?? "unknown"} ({stockCheck})." +
            $" Receipt windows expired: {batch.Pace.ExpiredReceipts}; late receipts: {batch.Pace.LateReceipts}." +
            $" Intentional pause time: {batch.PausedMs} ms. Delayed verification: {batch.VerificationWaitMs} ms." +
            $" Elapsed from confirmation to result: {Environment.TickCount64 - batch.StartedAt} ms.");
        ReleaseHotbar(batch, "batch finished");
        batch.Diagnostics?.SummarizeAttempts(batch.Pace);
        if (InPlay())
            Hud.Toast(message);
        ClearPreview("Batch finished.", keepPinned: !batch.Stopping);
    }

    private void ShowOverlay(GridSettings settings, string status, string? stackStatus = null)
    {
        var current = _overlay;
        var presentation = ReadPanelStatus(settings);
        if (current?.Settings == settings && ReferenceEquals(current.Preview, _preview) && current.Status == status &&
            current.StackStatus == stackStatus && current.Presentation == presentation)
            return;
        _overlay = new Overlay(settings, _preview, status, stackStatus, presentation,
            DescribePanel(presentation, _preview, status, stackStatus, current));
    }
}
