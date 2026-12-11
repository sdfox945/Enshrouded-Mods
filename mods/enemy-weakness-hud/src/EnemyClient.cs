using Kiln;

namespace EnemyWeaknessHud;

internal sealed class EnemyClient(ModConfig<ClientSettings> config, NetChannel? channel, ModFiles files, KilnTasks tasks,
    Action<InspectRequest> inspectHost, Func<EnemySnapshot?> readHost) : IDisposable
{
    private const int SnapshotLifetime = 850;
    private const string SymbolsPath = "assets/combat-symbols.png";
    private readonly byte[]? _symbolBytes = files.Exists(SymbolsPath) ? files.ReadAllBytes(SymbolsPath) : null;
    private readonly TargetLock _targetLock = new(tasks);
    private uint _session;
    private uint _sequence;
    private long _nextRequest;
    private long _snapshotAt;
    private EntityId _lastAim;
    private EnemySnapshot? _snapshot;
    private OverlayView? _view;
    private UiImage? _symbols;
    private int _aimDotSize;

    internal void OnReply(EnemySnapshot snapshot, NetPeer sender)
    {
        if (Network.Available && Client.IsRemote && ReferenceEquals(Network.Server, sender))
            Take(snapshot);
    }

    private void Take(EnemySnapshot snapshot)
    {
        if (snapshot.Session != _session || (_snapshot is { } previous && snapshot.Sequence <= previous.Sequence))
            return;
        _snapshot = snapshot;
        _snapshotAt = Environment.TickCount64;
    }

    internal void OnTick(in TickInfo tick)
    {
        if (_session != Client.ClientWorldSession)
        {
            _targetLock.Reset();
            _session = Client.ClientWorldSession;
            _snapshot = null;
            _nextRequest = 0;
            _lastAim = default;
        }

        var settings = config.Value;
        var local = Client.LocalPlayer;
        Volatile.Write(ref _aimDotSize, settings.ShowCrosshairDot && !local.IsNone ? settings.CrosshairDotSize : 0);
        if (local.IsNone || (!settings.ShowCrosshairPanel && !settings.ShowOverheadStrip))
        {
            _targetLock.Reset();
            Volatile.Write(ref _view, null);
            return;
        }

        if (Client.IsHosting && readHost() is { } host)
            Take(host);

        long now = Environment.TickCount64;
        var locked = _targetLock.Read(local, now);
        var aim = !locked.IsNone ? locked : Crosshair.Available && Crosshair.TryGet(out var hit) && hit.IsHit
            ? hit.Entity : EntityId.None;
        var lockMarker = settings.ShowTargetLockMarker ? locked : EntityId.None;
        bool fighting = PlayerStates.Available && PlayerStates.Check(local, PlayerStateId.InCombat) == true;
        if (now < _snapshotAt + SnapshotLifetime && _snapshot?.InCombat == true)
            fighting = true;

        bool crosshair = settings.ShowCrosshairPanel && (!settings.HideCrosshairInCombat || !fighting);
        bool overhead = settings.ShowOverheadStrip &&
            (fighting || settings.ShowOverheadOutsideCombat || !locked.IsNone || RangedAim.IsActive(local));
        bool aimChanged = aim != _lastAim;
        if (now >= _nextRequest || (aimChanged && now >= _nextRequest - settings.RefreshMilliseconds + 125))
        {
            var query = new InspectRequest(_session, ++_sequence, aim, crosshair, settings.ShowOverheadStrip,
                IncludeCrosshairLevel: crosshair && settings.ShowEnemyLevel);
            if (Client.IsHosting)
                inspectHost(query);
            else if (Network.Available && Network.Server?.HasChannel(EnemyWeaknessHudMod.ChannelName) == true)
                _ = channel?.SendToServer(query);
            else
                _snapshot = null;

            _lastAim = aim;
            _nextRequest = now + settings.RefreshMilliseconds;
        }

        if (_snapshot is not { } current || now >= _snapshotAt + SnapshotLifetime)
        {
            Volatile.Write(ref _view, null);
            return;
        }

        var style = OverlayStyle.From(settings);
        var previousView = Volatile.Read(ref _view);
        // Rebuild only when the sample, the current target, combat visibility or settings changed.
        if (previousView is not null && previousView.Sequence == current.Sequence && previousView.Aim == aim &&
            previousView.CrosshairVisible == crosshair && previousView.OverheadVisible == overhead &&
            previousView.LockedTarget == lockMarker && previousView.Style == style)
            return;

        var panel = crosshair && current.Aim == aim &&
            current.Crosshair is { } selected && selected.Distance <= style.Distance
            ? EnemyDisplay.Make(selected, style, detailed: true) : null;

        var labels = settings.ShowOverheadStrip
            ? current.Overhead.Where(enemy => (overhead || enemy.IsSpawner) && enemy.Distance <= style.Distance)
                .Select(enemy => EnemyDisplay.Make(enemy, style, detailed: false)
                    .Follow(previousView?.Overhead.FirstOrDefault(old => old.Reading.Entity == enemy.Entity), now))
                .Where(enemy => enemy.HasOverhead(style) || enemy.Reading.Entity == lockMarker)
                .Take(style.MaxOverhead).ToArray()
            : [];

        Volatile.Write(ref _view, new(current.Sequence, aim, crosshair, overhead, lockMarker, style, panel, labels, current.PlayerLevel,
            _snapshotAt + SnapshotLifetime));
    }

    internal void Draw(RenderFrameEvent frame)
    {
        if (!frame.Camera.Valid || frame.MenuOpen || frame.Capturing || frame.Screen.Kind != ScreenKind.InGame)
            return;

        if (Volatile.Read(ref _view) is { } view && Environment.TickCount64 < view.Expires)
        {
            if (_symbols is null && _symbolBytes is not null && Ui.Available)
                _symbols = Ui.LoadImage(_symbolBytes);
            EnemyOverlay.Draw(frame, view, _symbols);
        }

        int dotSize = Volatile.Read(ref _aimDotSize);
        if (dotSize > 0 && frame.Width > 0 && frame.Height > 0)
        {
            float scale = EnemyOverlay.ViewportScale(frame.Width, frame.Height);
            float radius = MathF.Max(0.75f, dotSize * scale / 2);
            float x = frame.Width / 2, y = frame.Height / 2;
            frame.Draw.FillCircle(x, y, radius + MathF.Max(0.75f, scale), new Color(16, 17, 20, 235));
            frame.Draw.FillCircle(x, y, radius, new Color(248, 246, 240));
        }
    }

    public void Dispose()
    {
        _targetLock.Reset();
        _symbols?.Dispose();
    }
}
