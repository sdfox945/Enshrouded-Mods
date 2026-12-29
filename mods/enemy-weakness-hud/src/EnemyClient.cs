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
    private readonly UiImage?[] _gameDamageIcons = new UiImage?[EnemyReading.DamageTypes];
    private int _aimDotSize;
    // Aspect ratio times 32. Zero on the wire means the client did not request visible enemies.
    private int _viewportAspect = 57;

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
        Volatile.Write(ref _aimDotSize, settings.AimDot.ShowCrosshairDot && !local.IsNone ? settings.ScaleAndAppearance.CrosshairDotSize : 0);
        if (local.IsNone || (!settings.CrosshairPanel.ShowCrosshairPanel && !settings.OverheadHud.ShowOverheadStrip))
        {
            _targetLock.Reset();
            Volatile.Write(ref _view, null);
            return;
        }

        if (Client.IsHosting && readHost() is { } host)
            Take(host);

        long now = Environment.TickCount64;
        var locked = _targetLock.Read(local, now);
        if (locked.IsPlayer)
            locked = EntityId.None;
        var aim = !locked.IsNone ? locked : Crosshair.Available && Crosshair.TryGet(out var hit) && hit.IsHit
            ? hit.Entity : EntityId.None;
        var lockMarker = settings.OverheadHud.ShowTargetLockMarker ? locked : EntityId.None;
        bool fighting = PlayerStates.Available && PlayerStates.Check(local, PlayerStateId.InCombat) == true;
        if (now < _snapshotAt + SnapshotLifetime && _snapshot?.InCombat == true)
            fighting = true;

        var pinnedTarget = settings.CrosshairPanel.KeepPanelOnLockedTarget ? locked : EntityId.None;
        bool crosshair = ShowPanel(settings.CrosshairPanel, fighting, pinnedTarget);
        bool overhead = settings.OverheadHud.ShowOverheadStrip &&
            (fighting || settings.OverheadHud.ShowOverheadOutsideCombat || settings.OverheadHud.ShowVisibleEnemies ||
                !locked.IsNone || RangedAim.IsActive(local));
        bool aimChanged = aim != _lastAim;
        if (now >= _nextRequest || (aimChanged && now >= _nextRequest - settings.PositionAndRange.RefreshMilliseconds + 125))
        {
            var query = new InspectRequest(_session, ++_sequence, aim, crosshair, settings.OverheadHud.ShowOverheadStrip,
                IncludeCrosshairLevel: crosshair && settings.EnemyLevels.ShowEnemyLevel,
                IncludeHealthTotals:
                    (crosshair && settings.CrosshairPanel.PanelHealthText is HealthTextMode.CurrentAndMax or HealthTextMode.Both) ||
                    (settings.OverheadHud.ShowOverheadStrip && settings.OverheadHud.OverheadHealthText != HealthTextMode.Off),
                IncludePlayerReadings: true,
                IncludeTamingProgress: settings.Wildlife.ShowTamingProgress,
                IncludeTamingAlert: settings.Wildlife.ShowTamingProgress,
                VisibleEnemyAspect: settings.OverheadHud.ShowOverheadStrip && settings.OverheadHud.ShowVisibleEnemies
                    ? (byte)Volatile.Read(ref _viewportAspect) : (byte)0,
                IncludeMarks: (settings.EnemyMarks.ShowFocusedLight || settings.EnemyMarks.ShowCorruption) &&
                    ((crosshair && settings.EnemyMarks.ShowMarksInPanel) ||
                     (settings.OverheadHud.ShowOverheadStrip && settings.EnemyMarks.ShowMarksOverhead)));
            if (Client.IsHosting)
                inspectHost(query);
            else if (Network.Available && Network.Server?.HasChannel(EnemyWeaknessHudMod.ChannelName) == true)
                _ = channel?.SendToServer(query);
            else
                _snapshot = null;

            _lastAim = aim;
            _nextRequest = now + settings.PositionAndRange.RefreshMilliseconds;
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
            previousView.LockedTarget == lockMarker && previousView.PinnedTarget == pinnedTarget && previousView.Style == style)
            return;

        var panel = crosshair && SelectPanelTarget(current, aim, pinnedTarget, style.Distance) is { } selected
            ? EnemyDisplay.Make(selected, style, detailed: true) : null;

        var labels = settings.OverheadHud.ShowOverheadStrip
            ? current.Overhead.Where(enemy => (overhead || enemy.IsSpawner || enemy.IsPlayer ||
                    (style.ShowTamingProgress && enemy.Taming is not null)) && enemy.Distance <= style.Distance)
                .Select(enemy => EnemyDisplay.Make(enemy, style, detailed: false)
                    .Follow(previousView?.Overhead.FirstOrDefault(old => old.Reading.Entity == enemy.Entity), now))
                .Where(enemy => enemy.HasOverhead(style) || enemy.Reading.Entity == lockMarker)
                .Take(style.MaxOverhead).ToArray()
            : [];

        Volatile.Write(ref _view, new(current.Sequence, aim, crosshair, overhead, lockMarker, style, panel, labels, current.PlayerLevel,
            _snapshotAt + SnapshotLifetime, pinnedTarget));
    }

    internal static bool ShowPanel(ClientSettings.CrosshairPanelSettings settings, bool fighting, EntityId pinnedTarget) =>
        settings.ShowCrosshairPanel && (!settings.HideCrosshairInCombat || !fighting || !pinnedTarget.IsNone);

    internal static EnemyReading? SelectPanelTarget(EnemySnapshot snapshot, EntityId aim, EntityId pinnedTarget, int maxDistance) =>
        snapshot.Aim == aim && snapshot.Crosshair is { } target && (target.Health > 0 || target.WildlifeWithoutHealth) &&
        target.Distance <= maxDistance &&
        (pinnedTarget.IsNone || target.Entity == pinnedTarget) ? target : null;

    internal void Draw(RenderFrameEvent frame)
    {
        if (frame.Width > 0 && frame.Height > 0)
            Volatile.Write(ref _viewportAspect, (int)Math.Clamp(Math.Round(frame.Width / (double)frame.Height * 32), 16, 255));
        if (!frame.Camera.Valid || frame.MenuOpen || frame.Capturing || frame.Screen.Kind != ScreenKind.InGame)
            return;

        if (Volatile.Read(ref _view) is { } view && Environment.TickCount64 < view.Expires)
        {
            if (_symbols is null && _symbolBytes is not null && Ui.Available)
                _symbols = Ui.LoadImage(_symbolBytes);
            if (view.Style.UseGameDamageIcons)
                for (int type = 0; type < _gameDamageIcons.Length; type++)
                    _gameDamageIcons[type] = DamageIcons.GameImage(type);
            EnemyOverlay.Draw(frame, view, _symbols, view.Style.UseGameDamageIcons ? _gameDamageIcons : null);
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
