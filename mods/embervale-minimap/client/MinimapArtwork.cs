// SPDX-License-Identifier: MIT
using Kiln;
using System.Numerics;

namespace EmbervaleMinimap;

// Original Flame Altar HUD artwork.
internal sealed class MinimapArtwork : IDisposable
{
    private readonly UiImage? _round, _square, _north, _symbols, _quest, _survivor, _roundPlate, _squarePlate;
    private readonly UiImage? _featureSymbols;
    private readonly UiImage? _animalSymbols;
    private readonly Dictionary<int, byte[]> _markerMasks = [];
    private readonly Dictionary<int, UiImage> _tintedMarkers = [];
    private readonly UiImage? _loreScroll, _goldChest, _silverChest, _woodenChest;
    private Task<VanillaMapIcons.Atlas?>? _vanillaLoad;
    private (UiImage Image, IReadOnlyDictionary<string, VanillaMapIcons.Tile> Tiles, int Height, long ReadyFrame)? _vanilla;
    private long _nextVanillaLoad;

    public MinimapArtwork(Func<string, Stream> open)
    {
        _round = Load(open, "frame-round.rgba", 384, 384);
        _square = Load(open, "frame-square.rgba", 384, 384);
        _north = Load(open, "north-badge.rgba", 64, 64);
        // Feature tiles are stacked in MapFeature order, starting with Updraft.
        _featureSymbols = Load(open, "feature-atlas.rgba", 64, 64 * MapFeatures.Count);
        _animalSymbols = Load(open, "animal-species.rgba", 64, 64 * (int)AnimalSpecies.Panda);
        if (Read(open, "art/marker-atlas.rgba", 64 * 64 * 30 * 4) is { } symbols)
        {
            _symbols = Ui.LoadImage(PngImage.Encode(symbols, 64, 64 * 30));
            AddMarkerMask(14, symbols.AsSpan(14 * 64 * 64 * 4, 64 * 64 * 4).ToArray());
            AddMarkerMask(15, symbols.AsSpan(15 * 64 * 64 * 4, 64 * 64 * 4).ToArray());
        }
        if (Read(open, "art/quest-objective.rgba", 64 * 64 * 4) is { } quest)
        {
            _quest = Ui.LoadImage(PngImage.Encode(quest, 64, 64));
            AddMarkerMask(MapAnnotations.QuestSprite, quest);
        }
        _survivor = Load(open, "npc-survivor.rgba", 64, 64);
        _loreScroll = Load(open, "lore-scroll.rgba", 64, 64);
        _goldChest = Load(open, "chest-gold.rgba", 64, 64);
        _silverChest = Load(open, "chest-silver.rgba", 64, 64);
        _woodenChest = Load(open, "chest-wood.rgba", 64, 64);
        _roundPlate = Load(open, "plate-round.rgba", 384, 52);
        _squarePlate = Load(open, "plate-square.rgba", 384, 52);
    }

    private void AddMarkerMask(int sprite, byte[] pixels)
    {
        // Keep the dark outline and highlights while replacing the original hue.
        for (int i = 0; i < pixels.Length; i += 4)
            pixels[i] = pixels[i + 1] = pixels[i + 2] = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
        _markerMasks.Add(sprite, pixels);
        if (Ui.LoadImage(PngImage.Encode(pixels, 64, 64)) is { } image) _tintedMarkers.Add(sprite, image);
    }

    private static readonly Color ArrowOutline = new(23, 18, 14);
    private const float TipOffset = 0.3f, OutlineLength = 0.7f, Inset = 0.08f, FillLength = 0.53f;

    public static void DirectionArrow(RenderDraw draw, Vector2 center, Vector2 offset, float size, Color color)
    {
        float angle = MathF.Atan2(offset.Y, offset.X);
        var direction = Vector2.Normalize(offset);
        var tip = center + direction * (size * TipOffset);
        draw.Arrow(tip, angle, size * OutlineLength, ArrowOutline);
        draw.Arrow(tip - direction * (size * Inset), angle, size * FillLength, color);
    }

#if EMBERVALE_KILN_PACKAGE
    public UiImage? MarkerPreview(int sprite, Color color, float arrowScale)
    {
        const int width = 128, height = 64;
        var pixels = new byte[width * height * 4];
        if (_markerMasks.TryGetValue(sprite, out var mask))
        {
            for (int y = 0; y < height; y++)
            for (int x = 0; x < 64; x++)
            {
                int source = (y * 64 + x) * 4;
                int dest = (y * width + x) * 4;
                int value = mask[source];
                pixels[dest] = (byte)(value * color.R / 255);
                pixels[dest + 1] = (byte)(value * color.G / 255);
                pixels[dest + 2] = (byte)(value * color.B / 255);
                pixels[dest + 3] = mask[source + 3];
            }
        }

        float size = 36 * arrowScale;
        float tip = 96 + size * TipOffset;
        PaintArrow(tip, size * OutlineLength, ArrowOutline);
        PaintArrow(tip - size * Inset, size * FillLength, color);
        return Ui.LoadImage(PngImage.Encode(pixels, width, height));

        void PaintArrow(float tipX, float length, Color ink)
        {
            for (int y = 0; y < height; y++)
            for (int x = 64; x < width; x++)
            {
                float behindTip = tipX - (x + 0.5f);
                if (behindTip < 0 || behindTip > length || MathF.Abs(y + 0.5f - height / 2f) > behindTip / 2) continue;
                int i = (y * width + x) * 4;
                pixels[i] = ink.R;
                pixels[i + 1] = ink.G;
                pixels[i + 2] = ink.B;
                pixels[i + 3] = ink.A;
            }
        }
    }
#endif

    private static UiImage? Load(Func<string, Stream> open, string name, int width, int height)
    {
        var bytes = Read(open, $"art/{name}", width * height * 4);
        return bytes is null ? null : Ui.LoadImage(PngImage.Encode(bytes, width, height));
    }

    private static byte[]? Read(Func<string, Stream> open, string path, int length)
    {
        try
        {
            using var stream = open(path);
            var bytes = new byte[length];
            stream.ReadExactly(bytes);
            return stream.ReadByte() == -1 ? bytes : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public void PrepareVanillaIcons(string modDirectory, long frame)
    {
        if (_vanilla is not null) return;
        if (_vanillaLoad is null)
        {
            if (Environment.TickCount64 >= _nextVanillaLoad)
                _vanillaLoad = Task.Run(() => VanillaMapIcons.Load(modDirectory));
            return;
        }
        if (!_vanillaLoad.IsCompleted) return;
        if (_vanillaLoad.IsCompletedSuccessfully && _vanillaLoad.Result is { } atlas &&
            Ui.LoadImage(atlas.Png) is { } image)
            _vanilla = (image, atlas.Tiles, atlas.Height, frame + 2);
        _vanillaLoad = null;
        _nextVanillaLoad = Environment.TickCount64 + 15_000;
    }

    public bool VanillaIcon(RenderDraw draw, string? icon, Vector2 center, float size, long frame,
        Color? tint = null, bool useColorMask = false, float angle = 0)
    {
        if (icon is null || _vanilla is not { } art || art.ReadyFrame > frame || !art.Tiles.TryGetValue(icon, out var tile))
            return false;
        int index = useColorMask ? tile.ColorMask : tile.Original;
        const int side = VanillaMapIcons.TileSide, columns = VanillaMapIcons.Columns, width = side * columns;
        int x = index % columns * side, y = index / columns * side;
        float u0 = (x + 0.5f) / width, u1 = (x + side - 0.5f) / width;
        float v0 = (y + 0.5f) / art.Height, v1 = (y + side - 0.5f) / art.Height;
        float half = size / 2;
        if (angle == 0)
            draw.ImagePart(art.Image, center.X - half, center.Y - half, center.X + half, center.Y + half,
                u0, v0, u1, v1, tint);
        else
        {
            var (sin, cos) = MathF.SinCos(angle);
            var right = new Vector2(cos, sin) * half;
            var down = new Vector2(-sin, cos) * half;
            draw.ImageQuad(art.Image, center - right - down, center + right - down, center + right + down,
                center - right + down, new(u0, v0), new(u1, v0), new(u1, v1), new(u0, v1), tint);
        }
        return true;
    }

    public bool OffMap(RenderDraw draw, int icon, float x, float y, float size, float angle) =>
        DrawArrow(draw, icon, x, y, size, angle);

    public bool PlayerArrow(RenderDraw draw, float x, float y, float size, float angle) =>
        DrawArrow(draw, 12, x, y, size, angle);

    private bool DrawArrow(RenderDraw draw, int sprite, float x, float y, float size, float angle)
    {
        if (_symbols is null) return false;
        var (sin, cos) = MathF.SinCos(angle);
        var center = new Vector2(x, y);
        var right = new Vector2(cos, sin) * (size / 2);
        var down = new Vector2(-sin, cos) * (size / 2);
        Span<Vector2> points = stackalloc Vector2[4]
            { center - right - down, center + right - down, center + right + down, center - right + down };
        float u0 = 0.5f / 64, u1 = 63.5f / 64;
        float v0 = (sprite * 64 + 0.5f) / 1920, v1 = ((sprite + 1) * 64 - 0.5f) / 1920;
        Span<Vector2> samples = stackalloc Vector2[4] { new(u0, v0), new(u1, v0), new(u1, v1), new(u0, v1) };
        draw.ImageQuad(_symbols, points[0], points[1], points[2], points[3], samples[0], samples[1], samples[2], samples[3]);
        return true;
    }

    public bool Frame(RenderDraw draw, MapLayout layout, MinimapShape shape)
    {
        var frame = shape == MinimapShape.Round ? _round : _square;
        if (frame is null) return false;
        draw.Image(frame, layout.Left, layout.Top, layout.Left + layout.Side, layout.Top + layout.Side);
        return true;
    }

    public bool North(RenderDraw draw, float x, float y, float size)
    {
        if (_north is null) return false;
        draw.ImageCentered(_north, x, y, size, size);
        return true;
    }

    public bool Symbol(RenderDraw draw, int sprite, float x, float y, float size, Color? tint = null,
        MapFeature feature = MapFeature.None)
    {
        if (sprite == MapAnnotations.SurvivorSprite && _survivor is not null)
        {
            draw.ImageCentered(_survivor, x, y, size, size);
            return true;
        }
        if (tint.HasValue && _tintedMarkers.TryGetValue(sprite, out var marker))
        {
            draw.ImageCentered(marker, x, y, size, size, tint);
            return true;
        }
        if (sprite == MapAnnotations.QuestSprite && _quest is { } quest)
        {
            draw.ImageCentered(quest, x, y, size, size, tint);
            return true;
        }
        var atlas = _symbols;
        int tiles = 30;
        int featureTile = (int)feature - 1;
        if (_featureSymbols is not null && (uint)featureTile < MapFeatures.Count)
        {
            atlas = _featureSymbols;
            tiles = MapFeatures.Count;
            sprite = featureTile;
        }
        if (atlas is null || (uint)sprite >= (uint)tiles) return false;
        float half = size / 2;
        float height = tiles * 64;
        draw.ImagePart(atlas, x - half, y - half, x + half, y + half,
            0, (sprite * 64 + 0.5f) / height, 1, ((sprite + 1) * 64 - 0.5f) / height, tint);
        return true;
    }

    public bool AnimalIcon(RenderDraw draw, Vector2 at, float size, Color tint, AnimalSpecies species)
    {
        int tile = (int)species - 1;
        const int count = (int)AnimalSpecies.Panda;
        if (_animalSymbols is null || (uint)tile >= count) return false;
        draw.FillCircle(at.X, at.Y, size * 0.47f, new Color(22, 27, 25));
        float half = size * 0.38f;
        draw.ImagePart(_animalSymbols, at.X - half, at.Y - half, at.X + half, at.Y + half,
            0, (tile * 64 + 0.5f) / (count * 64), 1, (tile * 64 + 63.5f) / (count * 64), tint);
        return true;
    }

    public bool LoreScroll(RenderDraw draw, Vector2 center, float size, byte opacity)
    {
        if (_loreScroll is null) return false;
        draw.ImageCentered(_loreScroll, center.X, center.Y, size, size, new Color(255, 255, 255, opacity));
        return true;
    }

    public bool LootChest(RenderDraw draw, ChestKind kind, Vector2 at, float size, byte brightness)
    {
        var sprite = kind switch
        {
            ChestKind.Gold => _goldChest,
            ChestKind.Silver => _silverChest,
            ChestKind.Wood => _woodenChest,
            _ => null
        };
        if (sprite is null) return false;
        // A neutral multiplier dims the existing colors while retaining the opaque outline.
        Color tint = new(brightness, brightness, brightness);
        draw.ImageCentered(sprite, at.X, at.Y, size, size, tint);
        return true;
    }

    public void Plate(RenderDraw draw, MapLayout box, MinimapShape shape, string label, uint weather, float textScale)
    {
        float top = box.Top + box.Side + 2 * box.Scale;
        float height = EnvironmentPlateLayout.PlateHeight(box.Side, textScale);
        var plate = shape == MinimapShape.Round ? _roundPlate : _squarePlate;
        if (plate is not null) draw.Image(plate, box.Left, top, box.Left + box.Side, top + height);
        else draw.FillRect(box.Left, top, box.Left + box.Side, top + height, new Color(25, 23, 21, 220), 4 * box.Scale);
        float center = box.Left + box.Side / 2;
        float y = top + height / 2;
        Color ink = new(250, 224, 168);
        float width = draw.MeasureText(label, EnvironmentPlateLayout.PreferredTextSize(box.Side, textScale)).Width;
        var content = EnvironmentPlateLayout.Fit(box.Side, width, weather != 0, textScale);
        if (weather != 0) WeatherGlyph(draw, center + content.WeatherOffset, y, content.WeatherRadius, weather, ink);
        draw.Text(center + content.TextOffset, y, label, ink, content.TextSize, TextAlign.Center, TextStyle.Shadow, middle: true);
    }

    private static void WeatherGlyph(RenderDraw draw, float x, float y, float size, uint weather, Color ink)
    {
        float stroke = MathF.Max(1, size / 5);
        void Line(float x0, float y0, float x1, float y1) =>
            draw.Line(x + x0 * size, y + y0 * size, x + x1 * size, y + y1 * size, ink, stroke);
        if (weather == 1)
        {
            draw.Circle(x, y, size * 0.49f, ink, stroke, 16);
            Line(-1, 0, -0.72f, 0); Line(1, 0, 0.72f, 0); Line(0, -1, 0, -0.72f); Line(0, 1, 0, 0.72f);
        }
        else if (weather >= 4)
        {
            Line(-0.8f, 0, 0.8f, 0); Line(-0.4f, -0.7f, 0.4f, 0.7f); Line(-0.4f, 0.7f, 0.4f, -0.7f);
        }
        else
        {
            Line(-0.85f, 0.25f, -0.65f, -0.2f); Line(-0.65f, -0.2f, -0.36f, -0.2f);
            Line(-0.36f, -0.2f, 0, -0.63f); Line(0, -0.63f, 0.47f, -0.63f);
            Line(0.47f, -0.63f, 0.83f, -0.14f); Line(0.83f, -0.14f, 0.83f, 0.25f);
            Line(0.83f, 0.25f, -0.85f, 0.25f);
            if (weather == 3) { Line(-0.35f, 0.55f, -0.5f, 0.9f); Line(0.28f, 0.55f, 0.13f, 0.9f); }
        }
    }

    public void Dispose()
    {
        _round?.Dispose();
        _square?.Dispose();
        _north?.Dispose();
        _symbols?.Dispose();
        _featureSymbols?.Dispose();
        _animalSymbols?.Dispose();
        _quest?.Dispose();
        foreach (var marker in _tintedMarkers.Values) marker.Dispose();
        _survivor?.Dispose();
        _loreScroll?.Dispose();
        _goldChest?.Dispose();
        _silverChest?.Dispose();
        _woodenChest?.Dispose();
        _roundPlate?.Dispose();
        _squarePlate?.Dispose();
        if (_vanilla is { } art) art.Image.Dispose();
    }
}
