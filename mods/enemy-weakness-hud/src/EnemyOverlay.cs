using System.Globalization;
using System.Numerics;
using Kiln;

namespace EnemyWeaknessHud;

internal sealed record OverlayStyle(bool Weakness, bool Resistance, bool Immunity, bool Neutral, bool ColorCode,
    bool ColorByDamageType, bool UseGameDamageIcons,
    bool Health, bool EnemyLevel, bool ColorEnemyLevels, int EnemyLevelColorThreshold, bool SpawnerHealth, bool Stun, bool EmptyStun,
    bool OverheadNumbers, int Threshold, int Distance, int MaxOverhead, int PanelScale, int OverheadScale, int IconScale,
    CrosshairPanelPlacement PanelPosition, int PanelOffset, int OverheadX, int OverheadY, int Opacity,
    bool PanelHealth, HealthTextMode PanelHealthText, HealthTextMode OverheadHealthText, bool ShowTamingProgress,
    bool ShowMarksOverhead, bool ShowMarksInPanel, bool ShowFocusedLight, bool ShowCorruption, bool UseGameMarkIcons)
{
    internal static OverlayStyle From(ClientSettings s) => new(s.DamageReadings.ShowWeaknesses, s.DamageReadings.ShowResistances, s.DamageReadings.ShowImmunities,
        s.DamageReadings.ShowNeutralInCrosshair, s.DamageReadings.ColorCode, s.DamageReadings.ColorByDamageType,
        s.DamageReadings.UseGameDamageIcons, s.OverheadHud.ShowOverheadHealthBar, s.EnemyLevels.ShowEnemyLevel,
        s.EnemyLevels.ColorEnemyLevels, s.EnemyLevels.EnemyLevelColorThreshold,
        s.OverheadHud.ShowSpawnerHealth, s.OverheadHud.ShowStunGauge, s.OverheadHud.ShowEmptyStunGauge, s.DamageReadings.ShowOverheadMultipliers,
        s.DamageReadings.MinimumDifferencePercent, s.PositionAndRange.DisplayDistanceMeters, s.PositionAndRange.MaxOverheadEnemies, s.ScaleAndAppearance.CrosshairSizePercent,
        s.ScaleAndAppearance.OverheadSizePercent, s.ScaleAndAppearance.OverheadDamageIconScale, s.CrosshairPanel.CrosshairPanelPosition,
        s.CrosshairPanel.CrosshairOffsetPixels, s.PositionAndRange.OverheadHorizontalOffsetPixels,
        s.PositionAndRange.OverheadVerticalOffsetPixels, s.ScaleAndAppearance.OpacityPercent, s.CrosshairPanel.ShowPanelHealthBar,
        s.CrosshairPanel.PanelHealthText, s.OverheadHud.OverheadHealthText, s.Wildlife.ShowTamingProgress,
        s.EnemyMarks.ShowMarksOverhead, s.EnemyMarks.ShowMarksInPanel, s.EnemyMarks.ShowFocusedLight,
        s.EnemyMarks.ShowCorruption, s.EnemyMarks.UseGameMarkIcons);
}

internal enum Affinity { Weakness, Resistance, Immunity, Neutral }

internal sealed record DamageBadge(int Type, string Name, string Number, Affinity Affinity);

internal sealed record TamingReadout(TamingProgress Progress)
{
    internal string Count { get; } = string.Create(CultureInfo.InvariantCulture, $"{Progress.Completed} / {Progress.Required}");
    internal string PanelLabel { get; } = string.Create(CultureInfo.InvariantCulture, $"Taming {Progress.Completed} / {Progress.Required}");
    private string Phase => Progress.Status switch
    {
        TamingStatus.PursuingBait => "Approaching bait",
        TamingStatus.EatingBait => "Eating bait",
        TamingStatus.Tamed => "Tamed",
        _ => "Wild",
    };

    internal string Status => Progress.Alert switch
    {
        TamingAlert.Relaxed => $"{Phase} · Calm",
        TamingAlert.Alert => $"{Phase} · ? Alert",
        TamingAlert.Danger => $"{Phase} · ! Danger",
        _ => Phase,
    };

    internal string? AlertMark => Progress.Alert switch
    {
        TamingAlert.Alert => "?",
        TamingAlert.Danger => "!",
        _ => null,
    };

    internal int HeartCount => Math.Min(Progress.Required, 8);
    internal int FilledHearts => Progress.Completed * HeartCount / Progress.Required;
}

internal sealed record EnemyDisplay(EnemyReading Reading, DamageBadge[] Badges, string? LevelLabel, string? HealthLabel)
{
    private const float MoveMilliseconds = 120;
    private WorldPosition? From { get; init; }
    private long MoveStarted { get; init; }
    internal TamingReadout? Taming { get; init; }
    internal EnemyMarks Marks { get; init; }

    internal bool ShowsStun(OverlayStyle style) => !Reading.IsPlayer && style.Stun && float.IsFinite(Reading.Stun) &&
        (style.EmptyStun || Reading.Stun > 0f);

    internal bool ShowsName => Reading.IsPlayer || Reading.WildlifeWithoutHealth;
    internal bool ShowsHealth(OverlayStyle style) => !Reading.WildlifeWithoutHealth &&
        (Reading.IsSpawner ? style.SpawnerHealth : style.Health);
    internal bool ShowsPanelHealth(OverlayStyle style) => !Reading.WildlifeWithoutHealth && (Reading.IsPlayer || style.PanelHealth);
    internal bool HasOverhead(OverlayStyle style) =>
        ShowsName || ShowsHealth(style) || ShowsStun(style) || Badges.Length != 0 || Taming is not null || Marks.Any;

    internal EnemyDisplay Follow(EnemyDisplay? previous, long now)
    {
        if (previous is null || previous.Reading.Head.DistanceTo(Reading.Head) > 5)
            return this;
        if (previous.Reading.Head == Reading.Head)
            return this with { From = previous.From, MoveStarted = previous.MoveStarted };
        return this with { From = previous.HeadAt(now), MoveStarted = now };
    }

    internal WorldPosition HeadAt(long now)
    {
        var to = Reading.Head;
        if (From is not { } from)
            return to;
        float t = Math.Clamp((now - MoveStarted) / MoveMilliseconds, 0, 1);
        return new(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t, from.Z + (to.Z - from.Z) * t);
    }

    internal static EnemyDisplay Make(EnemyReading reading, OverlayStyle style, bool detailed)
    {
        List<DamageBadge> badges = [];
        for (int type = 0; !reading.IsPlayer && type < reading.Factors.Length; type++)
        {
            float factor = reading.Factors[type];
            if (!float.IsFinite(factor))
                continue;
            Affinity affinity = Classify(factor, style.Threshold);
            bool show = affinity switch
            {
                Affinity.Weakness => style.Weakness,
                Affinity.Resistance => style.Resistance,
                Affinity.Immunity => style.Immunity,
                _ => detailed && style.Neutral,
            };
            if (show)
            {
                string precision = factor is > 0 and < 0.01f || Math.Abs(factor - 1f) is > 0 and < 0.01f
                    ? "0.####" : "0.##";
                badges.Add(new(type, DamageIcons.Names[type], "×" + factor.ToString(precision, CultureInfo.InvariantCulture), affinity));
            }
        }

        string? levelLabel = (detailed || style.Health || reading.IsPlayer) &&
            style.EnemyLevel && !reading.IsSpawner && reading.Level > 0
            ? reading.Level.ToString(CultureInfo.InvariantCulture) : null;
        var healthMode = detailed
            ? (style.PanelHealth || reading.IsPlayer ? style.PanelHealthText : HealthTextMode.Off)
            : (reading.IsSpawner ? style.SpawnerHealth : style.Health) ? style.OverheadHealthText : HealthTextMode.Off;
        return new(reading, badges.OrderBy(badge => badge.Affinity)
            .ThenBy(badge => badge.Affinity == Affinity.Weakness ? -reading.Factors[badge.Type] : reading.Factors[badge.Type])
            .ToArray(), levelLabel, FormatHealth(reading, healthMode))
        {
            Taming = style.ShowTamingProgress && reading.Taming is { IsValid: true } taming ? new(taming) : null,
            Marks = (detailed ? style.ShowMarksInPanel : style.ShowMarksOverhead)
                ? new(style.ShowFocusedLight ? reading.Marks.FocusedLight : (byte)0,
                    style.ShowCorruption ? reading.Marks.Corruption : (byte)0)
                : default,
        };
    }

    internal static string? FormatHealth(EnemyReading reading, HealthTextMode mode)
    {
        if (mode == HealthTextMode.Off || !float.IsFinite(reading.Health) || (reading.IsSpawner && reading.MaxHealth <= 0))
            return null;
        string percent = Math.Clamp(reading.Health * 100f, 0f, 100f).ToString("0", CultureInfo.InvariantCulture) + "%";
        if (mode == HealthTextMode.Percent)
            return percent;
        if (reading.MaxHealth <= 0)
            return mode == HealthTextMode.Both ? percent : null;
        string totals = string.Create(CultureInfo.InvariantCulture, $"{reading.CurrentHealth:N0} / {reading.MaxHealth:N0}");
        return mode == HealthTextMode.Both ? $"{totals} ({percent})" : totals;
    }

    internal static Affinity Classify(float factor, int threshold)
    {
        if (factor == 0)
            return Affinity.Immunity;
        if (factor == 1 || MathF.Abs(factor - 1f) + 0.000001f < threshold / 100f)
            return Affinity.Neutral;
        return factor > 1f ? Affinity.Weakness : Affinity.Resistance;
    }
}

internal sealed record OverlayView(uint Sequence, EntityId Aim, bool CrosshairVisible, bool OverheadVisible,
    EntityId LockedTarget, OverlayStyle Style, EnemyDisplay? Panel, EnemyDisplay[] Overhead, int PlayerLevel, long Expires,
    EntityId PinnedTarget);

internal static class EnemyOverlay
{
    private static readonly Color Text = new(245, 241, 231);
    private static readonly Color Muted = new(196, 191, 176);
    private static readonly Color HealthFill = new(227, 98, 93);
    private static readonly Color TamingHeart = new(248, 148, 173);
    private static readonly Color EmptyHeart = new(129, 119, 128);
    private const float HeartSpacing = 11;
    private const float TamingAlertWidth = 13;
    private const float MarkCellWidth = 42;
    private static readonly Color FocusedLightColor = new(255, 219, 135);
    private static readonly Color CorruptionColor = new(209, 159, 246);
    private static readonly string[] FocusedLightCounts = ["", "1/3", "2/3", "3/3"];
    private static readonly string[] CorruptionCounts = ["", "1/5", "2/5", "3/5", "4/5", "5/5"];

    internal static void Draw(RenderFrameEvent frame, OverlayView view, UiImage? symbols, UiImage?[]? gameIcons)
    {
        if (frame.Width < 24 || frame.Height < 24)
            return;

        float viewportScale = ViewportScale(frame.Width, frame.Height);
        (UiImage? Light, UiImage? Corruption) markIcons = default;
        if (view.Style.UseGameMarkIcons)
        {
            if (view.Panel?.Marks.FocusedLight > 0 || Array.Exists(view.Overhead, target => target.Marks.FocusedLight > 0))
                markIcons.Light = EnemyMarks.GameImage(corruption: false);
            if (view.Panel?.Marks.Corruption > 0 || Array.Exists(view.Overhead, target => target.Marks.Corruption > 0))
                markIcons.Corruption = EnemyMarks.GameImage(corruption: true);
        }
        Span<PanelBounds> drawn = stackalloc PanelBounds[EnemySnapshot.MaxTargets];
        int count = 0;
        foreach (var enemy in view.Overhead)
        {
            if (DrawOverhead(frame, view.Style, enemy, drawn[..count], viewportScale, symbols, gameIcons, markIcons, view.PlayerLevel,
                !enemy.Reading.IsPlayer && enemy.Reading.Entity == view.LockedTarget) is { } bounds)
                drawn[count++] = bounds;
        }
        if (view.Panel is { } panel)
            DrawPanel(frame, view.Style, panel, viewportScale, symbols, gameIcons, markIcons, view.PlayerLevel);
    }

    internal static float ViewportScale(float width, float height) => MathF.Min(width / 1920, height / 1080);

    private static PanelBounds? DrawOverhead(RenderFrameEvent frame, OverlayStyle style, EnemyDisplay display,
        ReadOnlySpan<PanelBounds> drawn, float viewportScale, UiImage? symbols, UiImage?[]? gameIcons,
        (UiImage? Light, UiImage? Corruption) markIcons, int playerLevel, bool locked)
    {
        if (!frame.World.ToScreen(display.HeadAt(Environment.TickCount64), out var point))
            return null;

        float cellWidth = style.OverheadNumbers ? 62 : 23;
        bool showStun = display.ShowsStun(style);
        bool showHealth = display.ShowsHealth(style);
        var draw = frame.Draw;
        float barWidthPoints = showHealth || showStun ? 72 : 0;
        if (display.HealthLabel is { } healthText)
            barWidthPoints = Math.Max(barWidthPoints, draw.MeasureText(healthText, 11).Width + 15);
        float lockWidthPoints = locked ? 20 : 0;
        float levelWidthPoints = display.LevelLabel is { } level ? draw.MeasureText(level, 12).Width + 12 : 0;
        float nameWidthPoints = display.ShowsName ? draw.MeasureText(display.Reading.Name, 12).Width + 12 : 0;
        float tamingWidthPoints = display.Taming is { } taming
            ? taming.HeartCount * HeartSpacing + draw.MeasureText(taming.Count, 11).Width + 14 +
                (taming.AlertMark is null ? 0 : TamingAlertWidth) : 0;
        float bars = lockWidthPoints + levelWidthPoints + barWidthPoints;
        float cells = display.Badges.Length * cellWidth + display.Marks.Count * MarkCellWidth;
        if (bars + cells + nameWidthPoints + tamingWidthPoints == 0)
            return null;

        float scale = viewportScale * style.OverheadScale / 100f;
        float iconScale = viewportScale * style.IconScale / 100f;
        float outerScale = Math.Max(bars + nameWidthPoints + tamingWidthPoints > 0 ? scale : 0, cells > 0 ? iconScale : 0);
        float totalWidth = Math.Max(bars * scale + cells * iconScale, Math.Max(nameWidthPoints, tamingWidthPoints) * scale);
        float fit = Math.Min(1f, frame.Width / (totalWidth + 12 * outerScale));
        scale *= fit;
        iconScale *= fit;
        float margin = 6 * outerScale * fit;
        float halfHeight = Math.Max(bars > 0 ? (display.HealthLabel is null ? 10 : 12) * scale : 0,
            cells > 0 ? 10 * iconScale : 0);
        float nameHeight = nameWidthPoints > 0 ? 18 * scale : 0;
        float tamingHeight = tamingWidthPoints > 0 ? 18 * scale : 0;
        float x = point.X + style.OverheadX * viewportScale;
        float y = point.Y - style.OverheadY * viewportScale;
        if (x < margin || x > frame.Width - margin || y < halfHeight + nameHeight + 2 * outerScale * fit ||
            y > frame.Height - halfHeight - tamingHeight - 2 * outerScale * fit)
            return null;

        float width = cellWidth * iconScale;
        float barWidth = barWidthPoints * scale;
        float groupWidth = totalWidth * fit;
        float rowsOffset = (groupWidth - bars * scale - cells * iconScale) / 2;
        float lockWidth = lockWidthPoints * scale;
        float levelWidth = levelWidthPoints * scale;
        float anchor = levelWidth + barWidth / 2;
        float start = Math.Clamp(x - anchor - lockWidth - rowsOffset, margin, Math.Max(margin, frame.Width - margin - groupWidth));
        var bounds = new PanelBounds(start, y - halfHeight - nameHeight, start + groupWidth, y + halfHeight + tamingHeight);
        foreach (var prior in drawn)
        {
            if (bounds.Intersects(prior))
                return null;
        }
        if (nameHeight > 0)
        {
            float center = start + groupWidth / 2;
            float nameHalfWidth = nameWidthPoints * scale / 2;
            float bottom = y - halfHeight - 2 * scale;
            draw.FillRect(center - nameHalfWidth, bottom - 16 * scale, center + nameHalfWidth, bottom, Back(style), 3 * scale);
            draw.Text(center, bottom - 8 * scale, display.Reading.Name, Text, 12 * scale, TextAlign.Center, middle: true);
        }
        if (display.Taming is { } progress)
            DrawTamingHearts(draw, start + (groupWidth - tamingWidthPoints * scale) / 2, y + halfHeight + 10 * scale,
                tamingWidthPoints * scale, scale, progress, style);
        start += rowsOffset;
        if (locked)
        {
            draw.FillRect(start, y - 8 * scale, start + 16 * scale, y + 8 * scale, Back(style), 3 * scale);
            DrawLockMarker(draw, start + 8 * scale, y, scale);
        }

        float levelStart = start + lockWidth;
        if (display.LevelLabel is { } label)
        {
            draw.FillRect(levelStart, y - 8 * scale, levelStart + levelWidth - 4 * scale, y + 8 * scale, Back(style), 3 * scale);
            var color = LevelColor(display.Reading.Level, playerLevel, style);
            draw.Text(levelStart + (levelWidth - 4 * scale) / 2, y, label, color, 12 * scale, TextAlign.Center, middle: true);
        }

        float barStart = levelStart + levelWidth;
        if (showHealth)
            DrawHealthMeter(draw, barStart, showStun ? y - 3 * scale : y, barWidth - 5 * scale, scale,
                display, style);
        if (showStun)
            DrawMeter(draw, barStart, showHealth ? y + (display.HealthLabel is null ? 5 : 8) * scale : y,
                barWidth - 5 * scale, 5 * scale, scale,
                display.Reading.Stun, new Color(244, 230, 177), style);

        float left = barStart + barWidth;
        foreach (var badge in display.Badges)
        {
            draw.FillRect(left, y - 9 * iconScale, left + width - 2 * iconScale, y + 9 * iconScale, Back(style), 3 * iconScale);
            var color = BadgeColor(style, badge.Type, badge.Affinity);
            DrawType(draw, badge.Type, left + 7 * iconScale, y, iconScale, color, symbols, gameIcons?[badge.Type]);
            DrawAffinity(draw, badge.Affinity, left + 16 * iconScale, y, iconScale, color);
            if (style.OverheadNumbers)
                draw.Text(left + 23 * iconScale, y, badge.Number, color, 11 * iconScale, middle: true);
            left += width;
        }
        if (display.Marks.FocusedLight > 0)
        {
            DrawOverheadMark(markIcons.Light, corruption: false, display.Marks.FocusedLight, left);
            left += MarkCellWidth * iconScale;
        }
        if (display.Marks.Corruption > 0)
            DrawOverheadMark(markIcons.Corruption, corruption: true, display.Marks.Corruption, left);
        return bounds;

        void DrawOverheadMark(UiImage? icon, bool corruption, byte stacks, float position)
        {
            draw.FillRect(position, y - 9 * iconScale, position + (MarkCellWidth - 2) * iconScale, y + 9 * iconScale,
                Back(style), 3 * iconScale);
            DrawMarkIcon(draw, icon, corruption, position + 9 * iconScale, y, iconScale);
            var color = corruption ? CorruptionColor : FocusedLightColor;
            var label = corruption ? CorruptionCounts[stacks] : FocusedLightCounts[stacks];
            draw.Text(position + 19 * iconScale, y, label, color, 11 * iconScale, middle: true);
        }
    }

    private static void DrawTamingHearts(RenderDraw draw, float x, float y, float width, float scale,
        TamingReadout taming, OverlayStyle style)
    {
        draw.FillRect(x, y - 7 * scale, x + width, y + 7 * scale, Back(style), 3 * scale);
        int filled = taming.FilledHearts;
        float center = x + 10 * scale;
        for (int i = 0; i < taming.HeartCount; i++)
        {
            var color = i < filled ? TamingHeart : EmptyHeart;
            draw.FillCircle(center - 2 * scale, y - scale, 2.5f * scale, color, 12);
            draw.FillCircle(center + 2 * scale, y - scale, 2.5f * scale, color, 12);
            draw.FillTriangle(new(center - 4.3f * scale, y), new(center + 4.3f * scale, y),
                new(center, y + 4.5f * scale), color);
            center += HeartSpacing * scale;
        }
        float countRight = x + width - 5 * scale;
        if (taming.AlertMark is { } mark)
        {
            draw.Text(countRight, y, mark, AlertColor(taming.Progress.Alert), 12 * scale, TextAlign.Right, middle: true);
            countRight -= TamingAlertWidth * scale;
        }
        draw.Text(countRight, y, taming.Count, Text, 11 * scale, TextAlign.Right, middle: true);
    }

    private static void DrawLockMarker(RenderDraw draw, float x, float y, float s)
    {
        draw.Circle(x, y, 4 * s, Text, s, 16);
        draw.Line(x - 6 * s, y, x - 2.5f * s, y, Text, s);
        draw.Line(x + 2.5f * s, y, x + 6 * s, y, Text, s);
        draw.Line(x, y - 6 * s, x, y - 2.5f * s, Text, s);
        draw.Line(x, y + 2.5f * s, x, y + 6 * s, Text, s);
    }

    private static void DrawMeter(RenderDraw draw, float x, float y, float width, float height, float scale,
        float fraction, Color fill, OverlayStyle style)
    {
        draw.FillRect(x, y - height / 2, x + width, y + height / 2, Back(style), 2 * scale);
        if (fraction > 0f)
            draw.FillRect(x + scale, y - height / 2 + scale, x + scale + (width - 2 * scale) * fraction,
                y + height / 2 - scale, fill, scale);
    }

    private static void DrawHealthMeter(RenderDraw draw, float x, float y, float width, float scale,
        EnemyDisplay display, OverlayStyle style)
    {
        DrawMeter(draw, x, y, width, (display.HealthLabel is null ? 8 : 15) * scale, scale,
            display.Reading.Health, HealthFill, style);
        if (display.HealthLabel is { } label)
            draw.Text(x + width / 2, y, label, Text, 11 * scale, TextAlign.Center, middle: true);
    }

    private static void DrawPanel(RenderFrameEvent frame, OverlayStyle style, EnemyDisplay display, float viewportScale,
        UiImage? symbols, UiImage?[]? gameIcons, (UiImage? Light, UiImage? Corruption) markIcons, int playerLevel)
    {
        float scale = viewportScale * style.PanelScale / 100f;
        var draw = frame.Draw;
        float headerWidth = draw.MeasureText(display.Reading.Name, 16 * scale).Width + 22 * scale;
        if (display.LevelLabel is { } level)
            headerWidth += draw.MeasureText(level, 16 * scale).Width + 10 * scale;
        if (display.HealthLabel is { } health)
            headerWidth = Math.Max(headerWidth, draw.MeasureText(health, 11 * scale).Width + 32 * scale);
        var taming = display.Taming;
        var tamingStatus = taming?.Status;
        if (taming is not null)
            headerWidth = Math.Max(headerWidth, draw.MeasureText(taming.PanelLabel, 13 * scale).Width +
                draw.MeasureText(tamingStatus!, 13 * scale).Width + 32 * scale);
        float width = Math.Max(196 * scale, headerWidth);
        bool panelHealth = display.ShowsPanelHealth(style);
        int damageRows = display.Reading.IsPlayer ? 0 : Math.Max(1, display.Badges.Length);
        float height = (36 + (damageRows + display.Marks.Count) * 19 + (panelHealth ? 19 : 0) + (taming is null ? 0 : 19)) * scale;
        float fit = Math.Min(1f, Math.Min((frame.Width - 12) / width, (frame.Height - 12) / height));
        scale *= fit;
        width *= fit;
        height *= fit;

        var (x, y) = PlacePanel(style.PanelPosition, frame.Width, frame.Height, width, height,
            style.PanelOffset * viewportScale);
        draw.FillRect(x, y, x + width, y + height, Back(style), 6 * scale);
        draw.Rect(x, y, x + width, y + height, new Color(178, 154, 109, 160), scale, 6 * scale);
        draw.Text(x + 11 * scale, y + 8 * scale, display.Reading.Name, Text, 16 * scale);
        if (display.LevelLabel is { } label)
        {
            var color = LevelColor(display.Reading.Level, playerLevel, style);
            draw.Text(x + width - 11 * scale, y + 8 * scale, label, color, 16 * scale, TextAlign.Right);
        }
        draw.Line(x + 9 * scale, y + 29 * scale, x + width - 9 * scale, y + 29 * scale, new Color(167, 145, 106, 105));
        y += 41 * scale;
        if (panelHealth)
        {
            DrawHealthMeter(draw, x + 11 * scale, y, width - 22 * scale, scale, display, style);
            y += 19 * scale;
        }
        if (taming is not null)
        {
            draw.Text(x + 11 * scale, y, taming.PanelLabel, TamingHeart, 13 * scale, middle: true);
            draw.Text(x + width - 11 * scale, y, tamingStatus!, AlertColor(taming.Progress.Alert),
                13 * scale, TextAlign.Right, middle: true);
            y += 19 * scale;
        }
        if (display.Reading.IsPlayer)
            return;
        if (display.Marks.FocusedLight > 0)
            DrawPanelMark(markIcons.Light, corruption: false, display.Marks.FocusedLight);
        if (display.Marks.Corruption > 0)
            DrawPanelMark(markIcons.Corruption, corruption: true, display.Marks.Corruption);
        if (display.Badges.Length == 0)
            draw.Text(x + 11 * scale, y, display.Reading.Factors.Any(float.IsFinite) ? "No matching defenses" : "Damage modifiers unavailable",
                Muted, 13 * scale, middle: true);
        foreach (var badge in display.Badges)
        {
            var color = BadgeColor(style, badge.Type, badge.Affinity);
            DrawType(draw, badge.Type, x + 15 * scale, y, scale, color, symbols, gameIcons?[badge.Type]);
            DrawAffinity(draw, badge.Affinity, x + 29 * scale, y, scale, color);
            draw.Text(x + 39 * scale, y, badge.Name, Text, 14 * scale, middle: true);
            draw.Text(x + width - 11 * scale, y, badge.Number, color, 14 * scale, TextAlign.Right, middle: true);
            y += 19 * scale;
        }

        void DrawPanelMark(UiImage? icon, bool corruption, byte stacks)
        {
            DrawMarkIcon(draw, icon, corruption, x + 16 * scale, y, scale);
            draw.Text(x + 29 * scale, y, corruption ? "Corruption" : "Focused Light", Text, 14 * scale, middle: true);
            var stacksText = corruption ? CorruptionCounts[stacks] : FocusedLightCounts[stacks];
            draw.Text(x + width - 11 * scale, y, stacksText, corruption ? CorruptionColor : FocusedLightColor,
                14 * scale, TextAlign.Right, middle: true);
            y += 19 * scale;
        }
    }

    private static void DrawMarkIcon(RenderDraw draw, UiImage? icon, bool corruption, float x, float y, float scale)
    {
        if (icon is { Width: > 0, Height: > 0 })
        {
            float ratio = 7 * scale / Math.Max(icon.Width, icon.Height);
            float halfWidth = icon.Width * ratio;
            float halfHeight = icon.Height * ratio;
            draw.Image(icon, x - halfWidth, y - halfHeight, x + halfWidth, y + halfHeight, new Color(255, 255, 255));
            return;
        }

        // Gold diamond with side rays for light, violet shards for corruption.
        Vector2 At(float dx, float dy) => new(x + dx * scale, y + dy * scale);
        if (corruption)
        {
            draw.FillTriangle(At(-5, 4), At(-1, -6), At(1, 1), CorruptionColor);
            draw.FillTriangle(At(0, 6), At(5, -3), At(6, 4), CorruptionColor);
            return;
        }
        draw.FillTriangle(At(0, -7), At(-4, 0), At(4, 0), FocusedLightColor);
        draw.FillTriangle(At(0, 7), At(-4, 0), At(4, 0), FocusedLightColor);
        draw.Line(At(-7, 0), At(-5, 0), FocusedLightColor, scale);
        draw.Line(At(5, 0), At(7, 0), FocusedLightColor, scale);
    }

    internal static (float X, float Y) PlacePanel(CrosshairPanelPlacement position, float viewportWidth, float viewportHeight,
        float width, float height, float gap)
    {
        float centerX = (viewportWidth - width) / 2;
        float centerY = (viewportHeight - height) / 2;
        var (x, y) = position switch
        {
            CrosshairPanelPlacement.AboveCrosshair => (centerX, viewportHeight / 2 - height - gap),
            CrosshairPanelPlacement.LeftOfCrosshair => (viewportWidth / 2 - width - gap, centerY),
            CrosshairPanelPlacement.RightOfCrosshair => (viewportWidth / 2 + gap, centerY),
            CrosshairPanelPlacement.TopLeft => (gap, gap),
            CrosshairPanelPlacement.TopRight => (viewportWidth - width - gap, gap),
            CrosshairPanelPlacement.BottomLeft => (gap, viewportHeight - height - gap),
            CrosshairPanelPlacement.BottomRight => (viewportWidth - width - gap, viewportHeight - height - gap),
            _ => (centerX, viewportHeight / 2 + gap),
        };

        return (Math.Clamp(x, 6, Math.Max(6, viewportWidth - width - 6)),
            Math.Clamp(y, 6, Math.Max(6, viewportHeight - height - 6)));
    }

    private static Color Back(OverlayStyle style) => new(19, 20, 24, (byte)(255 * style.Opacity / 100));

    private static Color AlertColor(TamingAlert alert) => alert switch
    {
        TamingAlert.Alert => new(255, 217, 120),
        TamingAlert.Danger => new(255, 133, 137),
        _ => Text,
    };

    internal static Color LevelColor(int enemyLevel, int playerLevel, OverlayStyle style)
    {
        if (!style.ColorEnemyLevels || playerLevel <= 0)
            return Text;

        int difference = enemyLevel - playerLevel;
        if (difference <= -style.EnemyLevelColorThreshold)
            return new(159, 229, 155);
        if (difference >= style.EnemyLevelColorThreshold)
            return new(244, 145, 148);
        return Text;
    }

    internal static Color BadgeColor(OverlayStyle style, int type, Affinity affinity) =>
        !style.ColorCode ? Text : style.ColorByDamageType ? DamageIcons.TypeColor(type) : affinity switch
    {
        Affinity.Weakness => new Color(159, 229, 155),
        Affinity.Resistance => new Color(251, 194, 115),
        Affinity.Immunity => new Color(244, 145, 148),
        _ => Muted,
    };

    private static void DrawAffinity(RenderDraw draw, Affinity affinity, float x, float y, float s, Color color)
    {
        switch (affinity)
        {
            case Affinity.Weakness:
                draw.FillTriangle(new(x - 3 * s, y + 2 * s), new(x, y - 3 * s), new(x + 3 * s, y + 2 * s), color);
                break;
            case Affinity.Resistance:
                draw.FillTriangle(new(x - 3 * s, y - 2 * s), new(x + 3 * s, y - 2 * s), new(x, y + 3 * s), color);
                break;
            case Affinity.Immunity:
                draw.Line(x - 2 * s, y - 2 * s, x + 2 * s, y + 2 * s, color, s);
                draw.Line(x - 2 * s, y + 2 * s, x + 2 * s, y - 2 * s, color, s);
                break;
            default:
                draw.Line(x - 2 * s, y, x + 2 * s, y, color, s);
                break;
        }
    }

    private static void DrawType(RenderDraw draw, int type, float x, float y, float s, Color color, UiImage? symbols, UiImage? gameIcon)
    {
        if (gameIcon is { Width: > 0, Height: > 0 })
        {
            float scale = 13 * s / Math.Max(gameIcon.Width, gameIcon.Height);
            float halfWidth = gameIcon.Width * scale / 2;
            float halfHeight = gameIcon.Height * scale / 2;
            draw.Image(gameIcon, x - halfWidth, y - halfHeight, x + halfWidth, y + halfHeight, color);
            return;
        }
        // The atlas holds the Poison, Fire, and Shroud silhouettes used in the legend.
        int cell = type switch { 3 => 0, 4 => 1, 6 => 2, _ => -1 };
        if (symbols is not null && cell >= 0)
        {
            float half = 6.5f * s;
            draw.ImagePart(symbols, x - half, y - half, x + half, y + half, cell / 3f, 0f, (cell + 1) / 3f, 1f, color);
            return;
        }

        Vector2 At(float dx, float dy) => new(x + dx * s, y + dy * s);
        void Line(float ax, float ay, float bx, float by) => draw.Line(At(ax, ay), At(bx, by), color, s);
        switch (type)
        {
            case 0: // blade
                draw.FillTriangle(At(-3, 3), At(2, -4), At(3, -1), color);
                Line(-4, 1, 0, 5);
                break;
            case 1: // arrow
                Line(-3, 3, 3, -3);
                Line(0, -3, 3, -3);
                Line(3, -3, 3, 0);
                break;
            case 2: // hammer
                draw.FillRect(x - 3 * s, y - 4 * s, x + 3 * s, y - s, color, s);
                Line(0, -1, 0, 4);
                break;
            case 3: // poison drop
                draw.Circle(x, y + s, 2.8f * s, color, s, 12);
                Line(-2, -1, 0, -4);
                Line(0, -4, 2, -1);
                break;
            case 4: // flame
                draw.FillTriangle(At(-3, 1), At(1, -5), At(3, 1), color);
                draw.FillCircle(x, y + s, 3 * s, color, 12);
                break;
            case 5: // snowflake
                Line(0, -4, 0, 4);
                Line(-3, -2, 3, 2);
                Line(-3, 2, 3, -2);
                break;
            case 6: // shroud wisps
                Line(-3, -2, 3, -2);
                Line(-4, 0, 2, 0);
                Line(-2, 2, 4, 2);
                break;
            default: // lightning
                Line(1, -4, -2, 0);
                Line(-2, 0, 2, 0);
                Line(2, 0, -1, 4);
                break;
        }
    }

    private readonly record struct PanelBounds(float Left, float Top, float Right, float Bottom)
    {
        internal bool Intersects(PanelBounds other) =>
            Left < other.Right && Right > other.Left && Top < other.Bottom && Bottom > other.Top;
    }
}
