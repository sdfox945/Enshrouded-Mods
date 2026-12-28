// SPDX-License-Identifier: MIT
#if EMBERVALE_KILN_PACKAGE
#pragma warning disable KILNX033 // Kiln's in-game settings sections, widgets and stepper.
using Kiln;

namespace EmbervaleMinimap;

internal sealed class MinimapAppearance : IDisposable
{
    private const int Colors = 4;
    private const int Dungeon = 5;
    private const int IconSizes = 6;
    private static readonly string[] Groups = ["Layout", "Markers", "Multiplayer", "Off-screen arrows", "Colors", "Dungeon", "Icon sizes"];
    private static readonly (string Path, string Label)[][] Fields =
    [
        [("shape", "Shape"), ("corner", "HUD position"), ("orientation", "Map orientation"),
         ("useKilnCanvas", "Use Kiln Canvas"),
         ("playerArrowFacing", "Player arrow facing"), ("followKilnHudScale", "Follow Kiln HUD scale"),
         ("size", "Minimap size"), ("radiusMetres", "Zoom radius"),
         ("discoveryRangePercent", "Discovery Range"),
         ("horizontalInset", "Horizontal inset"), ("verticalInset", "Vertical inset"),
         ("reserveQuestTrackerSpace", "Reserve quest tracker space"), ("showTime", "Show time"),
         ("showWeather", "Show weather"), ("textScalePercent", "Time and weather scale")],
        [("useVanillaIcons", "Use Vanilla Icons"), ("showMarkerLabels", "Always show labels"),
         ("showQuestObjectives", "Show quest objectives"), ("showLandmarks", "Show landmarks"),
         ("showAltars", "Show Flame Altars"), ("showSpires", "Show Ancient Spires"), ("showPings", "Show pings"),
         ("showCustomPins", "Show custom pins"), ("showNpcs", "Show NPCs"),
         ("showPets", "Show Pets"), ("showTameableAnimals", "Show Tameable Animals"),
         ("useSpeciesIcons", "Use Species Icons"),
         ("showSpeciesCat", "Show Cats"),
         ("showSpeciesDog", "Show Dogs"),
         ("showSpeciesGoat", "Show Goats"),
         ("showSpeciesBunny", "Show Bunnies"),
         ("showSpeciesCatdeer", "Show Fae Deer"),
         ("showSpeciesYak", "Show Yaks"),
         ("showSpeciesTurkey", "Show Redtails & Sailers"),
         ("showSpeciesCapybara", "Show Capybaras"),
         ("showSpeciesSandDigger", "Show Sand Diggers"),
         ("showSpeciesPanda", "Show Pandas"),
         ("showLore", "Show lore"),
         ("collectedLoreDimmingPercent", "Collected lore dimming"),
         ("showGoldChests", "Show gold chests"), ("showSilverChests", "Show silver chests"),
         ("showWoodenChests", "Show wooden chests"), ("worldLootChestRangeMetres", "Chest range"),
         ("lootedChestDimmingPercent", "Looted chest dimming"),
         ("showUpdrafts", "Show nearby updrafts"), ("showJumpPads", "Show nearby jump pads"),
         ("showGrapplePoints", "Show nearby grapple points"), ("showFossils", "Show fossils"),
         ("showPearlClams", "Show pearl clams"), ("showFishingSpots", "Show fishing spots"),
         ("showDragonBraziers", "Show Dragon Braziers"), ("showPuzzles", "Show puzzles"),
         ("showSecretDoors", "Show secret doors")],
        [("showPlayers", "Show other players"), ("showPlayerNames", "Show character names"),
         ("showPlayerDistance", "Show player distances"), ("showLocalWaypoint", "Show my waypoint"),
         ("showTeamWaypoints", "Show shared waypoints"), ("shareWaypoint", "Share my waypoint"),
         ("shareExploration", "Share exploration")],
        [("showOffMapArrows", "Show off-screen arrows"), ("showQuestOffMapArrows", "Quest arrows"),
         ("showPlayerOffMapArrows", "Player arrows"), ("showWaypointOffMapArrows", "Waypoint arrows")],
        [],
        [("dungeonChestProximity", "Show nearby chests on unexplored floors"),
         ("dungeonChestProximityMetres", "Chest proximity range"),
         ("dungeonExplorationMetres", "Exploration range"),
         ("dungeonZoomMetres", "Dungeon zoom radius"),
         ("hideTeammatesOutsideDungeon", "Show teammates in this dungeon only"),
         ("showDungeonBeacons", "Show discovered Return Beacons"),
         ("showBarrierRunes", "Show Barrier Runes"),
         ("showArtifacts", "Show Artifacts"),
         ("saveDungeonExploration", "Save dungeon exploration")],
        []
    ];

    private static readonly string[] ScaleGroups = ["General", "Players & pins", "Landmarks", "Loot & lore", "Traversal", "Dungeon", "Animals"];
    private static readonly (string Path, string Label)[][] ScaleFields =
    [
        [(nameof(MinimapSettings.MarkerScalePercent), "General marker scale"),
         (nameof(MinimapSettings.LabelScalePercent), "Label scale"),
         (nameof(MinimapSettings.OffMapArrowScalePercent), "Off-screen arrow scale")],
        [(nameof(MinimapSettings.LocalPlayerIconScalePercent), "My player arrow"),
         (nameof(MinimapSettings.TeamPlayerIconScalePercent), "Other players"),
         (nameof(MinimapSettings.LocalWaypointIconScalePercent), "My waypoint"),
         (nameof(MinimapSettings.TeamWaypointIconScalePercent), "Shared waypoints"),
         (nameof(MinimapSettings.CustomPinIconScalePercent), "Personal pins"),
         (nameof(MinimapSettings.PingIconScalePercent), "Pings"),
         (nameof(MinimapSettings.NpcIconScalePercent), "NPCs and survivors"),
         (nameof(MinimapSettings.MainQuestIconScalePercent), "Main quest objectives"),
         (nameof(MinimapSettings.SideQuestIconScalePercent), "Side quest objectives"),
         (nameof(MinimapSettings.OtherQuestIconScalePercent), "Other quest objectives")],
        [(nameof(MinimapSettings.AltarIconScalePercent), "Flame Altars"),
         (nameof(MinimapSettings.FlameShrineIconScalePercent), "Flame Shrines"),
         (nameof(MinimapSettings.SpireIconScalePercent), "Ancient Spires"),
         (nameof(MinimapSettings.VaultIconScalePercent), "Ancient Vaults"),
         (nameof(MinimapSettings.VillageIconScalePercent), "Villages"),
         (nameof(MinimapSettings.FarmIconScalePercent), "Farms"),
         (nameof(MinimapSettings.SurvivorCampIconScalePercent), "Survivor Camps"),
         (nameof(MinimapSettings.EnemyCampIconScalePercent), "Enemy Camps"),
         (nameof(MinimapSettings.CaveIconScalePercent), "Caves"),
         (nameof(MinimapSettings.MineIconScalePercent), "Mines"),
         (nameof(MinimapSettings.DungeonIconScalePercent), "Dungeon entrances"),
         (nameof(MinimapSettings.TombIconScalePercent), "Hidden Tombs"),
         (nameof(MinimapSettings.ShroudSiteIconScalePercent), "Shroud Roots and Elixir Wells"),
         (nameof(MinimapSettings.ShroudLairIconScalePercent), "Shroud Lairs"),
         (nameof(MinimapSettings.FastTravelIconScalePercent), "Fast travel points"),
         (nameof(MinimapSettings.ObeliskIconScalePercent), "Ancient Obelisks"),
         (nameof(MinimapSettings.NightSanctumIconScalePercent), "Night Sanctums"),
         (nameof(MinimapSettings.BalefireIconScalePercent), "Balefires"),
         (nameof(MinimapSettings.GemForgeIconScalePercent), "Gem Forges"),
         (nameof(MinimapSettings.WaterSourceIconScalePercent), "Water sources"),
         (nameof(MinimapSettings.GraveIconScalePercent), "Graves"),
         (nameof(MinimapSettings.LandmarkIconScalePercent), "Other landmarks")],
        [(nameof(MinimapSettings.LoreIconScalePercent), "Lore"),
         (nameof(MinimapSettings.ChestIconScalePercent), "All world chests"),
         (nameof(MinimapSettings.GoldChestIconScalePercent), "Gold chests"),
         (nameof(MinimapSettings.SilverChestIconScalePercent), "Silver chests"),
         (nameof(MinimapSettings.WoodenChestIconScalePercent), "Wooden chests"),
         (nameof(MinimapSettings.FossilIconScalePercent), "Fossils"),
         (nameof(MinimapSettings.PearlClamIconScalePercent), "Pearl clams"),
         (nameof(MinimapSettings.FishingSpotIconScalePercent), "Fishing spots")],
        [(nameof(MinimapSettings.UpdraftIconScalePercent), "Updrafts"),
         (nameof(MinimapSettings.JumpPadIconScalePercent), "Jump pads"),
         (nameof(MinimapSettings.GrappleIconScalePercent), "Grapple points"),
         (nameof(MinimapSettings.DragonBrazierIconScalePercent), "Dragon Braziers"),
         (nameof(MinimapSettings.PuzzleIconScalePercent), "Puzzles"),
         (nameof(MinimapSettings.SecretDoorIconScalePercent), "Secret doors")],
        [(nameof(MinimapSettings.BeaconIconScalePercent), "Return Beacons"),
         (nameof(MinimapSettings.BarrierRuneIconScalePercent), "Barrier Runes"),
         (nameof(MinimapSettings.ArtifactIconScalePercent), "Artifacts")],
        [(nameof(MinimapSettings.PetIconScalePercent), "Pets"),
         (nameof(MinimapSettings.TameableAnimalIconScalePercent), "Tameable Animals")]
    ];

    private static readonly string[] ColorNames = ["Main quests", "Side quests", "My waypoint", "Shared waypoints"];
    private static readonly string[] ColorPaths = ["mainQuestColor", "sideQuestColor", "localWaypointColor", "teamWaypointColor"];

    private readonly ModContext _context;
    private readonly MinimapPreferences _preferences;
    private readonly MinimapArtwork _art;
    private readonly Func<string> _dungeonStatus;
    private readonly UiKit _kit = new();
    private readonly IDisposable _page;
    private int _group, _colorChoice, _loadedColor = -1;
    private int _scaleGroup;
    private float _hue, _saturation, _value;
    private UiImage? _preview;
    private (int Sprite, Color Color, float Scale) _previewKey;
    private string _characterName = "";
    private bool _editingName;
    private string? _error;
    private float _discoveryRangePreview;
    private bool _editingDiscoveryRange;
    private float _dungeonExplorationPreview;
    private bool _editingDungeonExploration;
    private KeyValuePair<string, object>[] _undo = [];
    private bool _confirmReset;
    private int _reloadColor;

    public MinimapAppearance(ModContext context, MinimapPreferences preferences, MinimapArtwork art, Func<string> dungeonStatus)
    {
        _context = context;
        _preferences = preferences;
        _art = art;
        _dungeonStatus = dungeonStatus;
        _page = Ui.AddConfigPage(context.Info.Id, Draw);
    }

    private void Draw(UiDraw ui)
    {
        var kit = _kit.Begin(ui);
        // Keep left-bearing glyphs inside Kiln's settings scroll region.
        float left = ui.Cursor.ScreenX + kit.U(10);
        DrawTabs(ui, kit, left, Groups, "section", ref _group);
        if (_group != 0) _editingDiscoveryRange = false;
        if (_group != Dungeon) _editingDungeonExploration = false;
        kit.At(left, ui.Cursor.ScreenY);
        DrawActions(ui);
        if ((Volatile.Read(ref _error) ?? _preferences.Error) is { Length: > 0 } error)
        {
            kit.At(left, ui.Cursor.ScreenY);
            ui.TextWrapped(error);
        }
        ui.Separator();
        var settings = _preferences.Value;
        if (_group == Colors)
        {
            DrawColors(ui, kit, left, settings);
            return;
        }
        _loadedColor = -1;
        if (_group == IconSizes)
        {
            DrawTabs(ui, kit, left, ScaleGroups, "icon-scale-group", ref _scaleGroup);
            foreach (var (path, label) in ScaleFields[_scaleGroup])
            {
                kit.At(left, ui.Cursor.ScreenY);
                var entry = MinimapPreferences.Fields[path];
                DrawStepper(kit, entry, label, (int)entry.Property.GetValue(settings)!);
            }
            _editingName = false;
            return;
        }

        foreach (var (path, label) in Fields[_group])
        {
            if (path.StartsWith("showSpecies", StringComparison.Ordinal) && !settings.ShowPets && !settings.ShowTameableAnimals)
                continue;
            kit.At(left, ui.Cursor.ScreenY);
            var entry = MinimapPreferences.Fields[path];
            switch (entry.Property.GetValue(settings))
            {
                case bool enabled:
                    bool disabled = _group == 3 && path != "showOffMapArrows" && !settings.ShowOffMapArrows;
                    if (ui.Toggle(label, ref enabled, new UiWidgetOptions { Disabled = disabled })) Save(path, enabled);
                    if (path == "useKilnCanvas" && enabled && !settings.UseKilnCanvasForOverworld)
                        ui.TextWrapped("Kiln Canvas applies to north-up overworld maps.");
                    break;
                case int number:
                    if (path == "discoveryRangePercent") DrawDiscoveryRange(ui, kit, left, entry, label, number);
                    else if (path == "dungeonExplorationMetres")
                        DrawDungeonExploration(ui, entry, label, number);
                    else DrawStepper(kit, entry, label, number);
                    break;
                case Enum choice:
                    int index = Array.IndexOf(Enum.GetNames(choice.GetType()), choice.ToString());
                    if (ui.Dropdown(label, ref index, EnumLabels[path]) && (uint)index < EnumLabels[path].Length)
                        Save(path, Enum.GetValues(choice.GetType()).GetValue(index)!);
                    break;
            }
        }
        if (_group == Dungeon)
        {
            kit.At(left, ui.Cursor.ScreenY);
            ui.TextWrapped("Dungeon settings currently apply in the Hollow Halls. Proximity uses 3D distance, including height.");
            kit.At(left, ui.Cursor.ScreenY);
            ui.TextWrapped(_dungeonStatus());
        }
        if (_group != 2) { _editingName = false; return; }
        kit.At(left, ui.Cursor.ScreenY);
        ui.TextWrapped("Shared discoveries are permanent for this character and carry into other worlds. Dedicated servers need the updated relay.");
        if (!_editingName) _characterName = settings.CharacterName;
        kit.At(left, ui.Cursor.ScreenY);
        ui.TextBox("Character name fallback", ref _characterName, "Use the game's character name", maxBytes: 128);
        var widget = ui.LastWidget;
        _editingName = widget.Active;
        if (widget.Submitted) Save("characterName", _characterName.Trim());
    }

    private void DrawDungeonExploration(UiDraw ui, MinimapPreferences.Field entry, string label, int saved)
    {
        if (!_editingDungeonExploration) _dungeonExplorationPreview = saved;
        var range = entry.Range!;
        ui.ValueSlider(label, ref _dungeonExplorationPreview, (float)range.Min, (float)range.Max, 1, "%.0f m");
        var state = ui.LastWidget;
        _editingDungeonExploration = state.Active || state.GestureBegin;
        if (state.Committed && !state.Cancelled && (int)_dungeonExplorationPreview != saved)
            Save(entry.Path, (int)_dungeonExplorationPreview);
    }

    private void DrawDiscoveryRange(UiDraw ui, UiKit kit, float left, MinimapPreferences.Field entry, string label, int saved)
    {
        if (!_editingDiscoveryRange) _discoveryRangePreview = saved;
        var range = entry.Range!;
        ui.ValueSlider(label, ref _discoveryRangePreview, (float)range.Min, (float)range.Max, (float)(range.Step ?? 1), "%.0f%%");
        var state = ui.LastWidget;
        _editingDiscoveryRange = state.Active || state.GestureBegin;
        if (state.Committed && !state.Cancelled && (int)_discoveryRangePreview != saved)
            Save(entry.Path, (int)_discoveryRangePreview);

        kit.At(left, ui.Cursor.ScreenY);
        ui.TextWrapped("Changes future exploration on both maps. Revealed areas stay saved.");
        if (Client.InGame && !MapFog.CanReveal)
        {
            kit.At(left, ui.Cursor.ScreenY);
            ui.TextWrapped("Discovery Range is unavailable on this game build or Kiln runtime.");
        }
    }

    private void DrawActions(UiDraw ui)
    {
        var compact = new UiWidgetOptions { Compact = true };
        if (_confirmReset)
        {
            if (ui.ActionButton("Keep settings", options: compact)) _confirmReset = false;
            ui.SameLine();
            if (ui.ActionButton("Confirm Embervale reset", UiButtonKind.Secondary, compact))
            {
                SaveChanges(MinimapPreferences.Fields.Values.Select(field =>
                    new KeyValuePair<string, object>(field.Path, field.Default)), refreshColor: true);
                _confirmReset = false;
            }
            return;
        }
        var undo = Volatile.Read(ref _undo);
        if (ui.ActionButton("Undo Embervale change", UiButtonKind.Secondary,
                new UiWidgetOptions { Compact = true, Disabled = undo.Length == 0 }))
            SaveChanges(undo, refreshColor: true, undoing: true);
        ui.SameLine();
        if (ui.ActionButton("Reset Embervale settings", UiButtonKind.Secondary, compact)) _confirmReset = true;
    }

    private static readonly Dictionary<string, string[]> EnumLabels = new()
    {
        ["shape"] = ["Round", "Square"],
        ["corner"] = ["Top right", "Top left", "Bottom right", "Bottom left"],
        ["orientation"] = ["North-up", "Camera-up"],
        ["playerArrowFacing"] = ["Character", "Camera"]
    };

    private static void DrawTabs(UiDraw ui, UiKit kit, float left, string[] labels, string id, ref int selected)
    {
        using var scope = ui.Id(id);
        kit.At(left, ui.Cursor.ScreenY);
        float available = kit.ContentArea.Width;
        float row = 0;
        for (int i = 0; i < labels.Length; i++)
        {
            float width = kit.Measure(labels[i], GameTextStyle.UiButton).Width + kit.U(38);
            float gap = kit.U(12);
            if (row > 0 && row + gap + width <= available)
            {
                ui.SameLine();
                row += gap;
            }
            else
            {
                kit.At(left, ui.Cursor.ScreenY);
                row = 0;
            }
            if (ui.ActionButton(labels[i], i == selected ? UiButtonKind.Primary : UiButtonKind.Secondary,
                new UiWidgetOptions { Compact = true, Selected = i == selected, Width = width / kit.Scale }))
                selected = i;
            row += width;
        }
    }

    private void DrawStepper(UiKit kit, MinimapPreferences.Field entry, string label, long value)
    {
        var area = kit.ContentArea;
        string unit = entry.Path.EndsWith("Percent", StringComparison.Ordinal) ? "%" :
            entry.Path.EndsWith("Metres", StringComparison.Ordinal) ? " m" : "";
        string text = $"{value}{unit}";
        var range = entry.Range!;
        var options = new UiStepperOptions { Compact = true, PlateWidth = 72, Step = (long)(range.Step ?? 1), Text = text };
        float width = kit.StepperWidth(text, options);
        float labelHeight = kit.U(42) * kit.TextGrow;
        kit.Text(area.X, area.Y + kit.U(8), label, GameTextStyle.UiControl);
        float labelWidth = kit.Measure(label, GameTextStyle.UiControl).Width + kit.U(16);
        bool wrap = area.Width < width + labelWidth;
        float x = wrap ? area.X : area.X + labelWidth;
        float y = wrap ? area.Y + labelHeight : area.Y;
        if (kit.Stepper(entry.Path, x, y, ref value, (long)range.Min, (long)range.Max, options))
            Save(entry.Path, (int)value);
        kit.At(area.X, y + MathF.Max(labelHeight, kit.LastStepper.Height) + kit.U(8));
        kit.Draw.Space(0, 0);
    }

    private void DrawColors(UiDraw ui, UiKit kit, float left, MinimapSettings settings)
    {
        DrawTabs(ui, kit, left, ColorNames, "color", ref _colorChoice);
        var path = ColorPaths[_colorChoice];
        var field = MinimapPreferences.Fields[path];
        var defaultColor = MinimapSettings.ParseColor((string)field.Default, Color.White);
        var saved = MinimapSettings.ParseColor(field.Property.GetValue(settings) as string, defaultColor);
        if (Interlocked.Exchange(ref _reloadColor, 0) != 0 || _loadedColor != _colorChoice)
        {
            _loadedColor = _colorChoice;
            SetColor(saved);
        }

        kit.At(left, ui.Cursor.ScreenY);
        var area = kit.ContentArea;
        float width = MathF.Min(kit.U(390), area.Width);
        float height = kit.U(124);
        var palette = new UiRect(area.X, area.Y, width, height);
        var hue = new UiRect(area.X, area.Y + height + kit.U(8), width, kit.U(24));
        PickColors(ui, kit, palette, hue);
        kit.At(left, hue.Y + hue.Height + kit.U(12));
        ui.ValueSlider("Hue", ref _hue, 0, 360, 1, "%.0f°");
        kit.At(left, ui.Cursor.ScreenY);
        ui.ValueSlider("Saturation", ref _saturation, 0, 100, 1, "%.0f%%");
        kit.At(left, ui.Cursor.ScreenY);
        ui.ValueSlider("Brightness", ref _value, 0, 100, 1, "%.0f%%");

        Color color = FromHsv(_hue, _saturation, _value);
        string hex = ToHex(color);
        int sprite = _colorChoice switch { 2 => 14, 3 => 15, _ => MapAnnotations.QuestSprite };
        var previewKey = (sprite, color, settings.OffMapArrowScale);
        if (_preview is null || _previewKey != previewKey)
        {
            _preview?.Dispose();
            _preview = _art.MarkerPreview(sprite, color, previewKey.Item3);
            _previewKey = previewKey;
        }
        kit.At(left, ui.Cursor.ScreenY);
        ui.Text($"Icon and off-screen arrow  {hex}");
        if (_preview is { } preview)
        {
            kit.At(left, ui.Cursor.ScreenY);
            ui.Image(preview, kit.U(144), kit.U(72));
        }
        kit.At(left, ui.Cursor.ScreenY);
        if (ui.ActionButton("Apply color", options: new UiWidgetOptions { Disabled = color == saved })) Save(path, hex);
        ui.SameLine();
        if (ui.ActionButton("Revert", UiButtonKind.Secondary)) SetColor(saved);
        ui.SameLine();
        if (ui.ActionButton("Default", UiButtonKind.Secondary))
            SetColor(defaultColor);
    }

    private void PickColors(UiDraw ui, UiKit kit, UiRect palette, UiRect hue)
    {
        bool dragging = ui.ButtonHeld();
        var hueHit = kit.Hit("##embervale-hue", hue.X, hue.Y, hue.X + hue.Width, hue.Y + hue.Height).Item;
        if (dragging && hueHit.Active && ui.Pointer is { } h)
            _hue = 360 * Math.Clamp((h.X - hue.X) / hue.Width, 0, 1);
        var fieldHit = kit.Hit("##embervale-palette", palette.X, palette.Y, palette.X + palette.Width, palette.Y + palette.Height).Item;
        if (dragging && fieldHit.Active && ui.Pointer is { } point)
        {
            _saturation = 100 * Math.Clamp((point.X - palette.X) / palette.Width, 0, 1);
            _value = 100 * (1 - Math.Clamp((point.Y - palette.Y) / palette.Height, 0, 1));
        }

        const int columns = 32, rows = 18;
        for (int x = 0; x < columns; x++)
        {
            float hx = hue.X + x * hue.Width / columns;
            kit.Rect(hx, hue.Y, hue.X + (x + 1) * hue.Width / columns, hue.Y + hue.Height, FromHsv(x * 360f / columns, 100, 100));
            for (int y = 0; y < rows; y++)
                kit.Rect(palette.X + x * palette.Width / columns, palette.Y + y * palette.Height / rows,
                    palette.X + (x + 1) * palette.Width / columns, palette.Y + (y + 1) * palette.Height / rows,
                    FromHsv(_hue, x * 100f / (columns - 1), (rows - 1 - y) * 100f / (rows - 1)));
        }
        float markX = palette.X + palette.Width * _saturation / 100;
        float markY = palette.Y + palette.Height * (1 - _value / 100);
        float markHeight = kit.U(4);
        kit.Rect(markX - markHeight, markY - markHeight, markX + markHeight, markY + markHeight, Color.Black, kit.U(3));
        kit.Rect(markX - markHeight, markY - markHeight, markX + markHeight, markY + markHeight, Color.White, kit.U(1));
        float hueX = hue.X + hue.Width * _hue / 360;
        kit.Rect(hueX - kit.U(2), hue.Y, hueX + kit.U(2), hue.Y + hue.Height, Color.White, kit.U(1));
    }

    private void SetColor(Color color)
    {
        float r = color.R / 255f, g = color.G / 255f, b = color.B / 255f;
        float max = MathF.Max(r, MathF.Max(g, b)), delta = max - MathF.Min(r, MathF.Min(g, b));
        float sector = delta <= 0 ? 0 : max == r ? (g - b) / delta : max == g ? 2 + (b - r) / delta : 4 + (r - g) / delta;
        _hue = (sector * 60 + 360) % 360;
        _saturation = max == 0 ? 0 : 100 * delta / max;
        _value = 100 * max;
    }

    private static Color FromHsv(float hue, float saturation, float value)
    {
        float h = hue % 360 / 60;
        float v = value / 100, c = v * saturation / 100;
        float x = c * (1 - MathF.Abs(h % 2 - 1)), m = v - c;
        var (r, g, b) = (int)h switch
        {
            0 => (c, x, 0f), 1 => (x, c, 0f), 2 => (0f, c, x),
            3 => (0f, x, c), 4 => (x, 0f, c), _ => (c, 0f, x)
        };
        static byte Channel(float amount) => (byte)Math.Clamp(MathF.Round(amount * 255), 0, 255);
        return new Color(Channel(r + m), Channel(g + m), Channel(b + m));
    }

    private static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private void Save(string path, object value) => SaveChanges([new(path, value)]);

    private void SaveChanges(IEnumerable<KeyValuePair<string, object>> edits, bool refreshColor = false, bool undoing = false)
    {
        _context.Scheduler.Post(() =>
        {
            if (!_preferences.TryApply(edits, out var undo, out var reason))
            {
                Volatile.Write(ref _error, reason);
                return;
            }
            if (undoing || undo.Length != 0) Volatile.Write(ref _undo, undoing ? [] : undo);
            if (refreshColor) Volatile.Write(ref _reloadColor, 1);
            Volatile.Write(ref _error, null);
        });
    }

    public void Dispose()
    {
        _page.Dispose();
        _preview?.Dispose();
    }
}
#endif
