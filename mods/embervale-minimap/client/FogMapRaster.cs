// SPDX-License-Identifier: MIT
using System.Diagnostics;
using System.Numerics;

namespace EmbervaleMinimap;

internal readonly record struct MapPose(Vector2 Center, float Heading, long Timestamp)
{
    public Vector2 CenterAt(MapPose previous, long frameTime)
    {
        long step = Timestamp - previous.Timestamp;
        if (step <= 0 || step > Stopwatch.Frequency / 10 || Vector2.DistanceSquared(Center, previous.Center) > 625)
            return Center;
        // A frame spans the previous two simulation poses with one step of latency.
        float progress = Math.Clamp((frameTime - Timestamp) / (float)step, 0, 1);
        return Vector2.Lerp(previous.Center, Center, progress);
    }
}

internal readonly record struct MapView(MinimapShape Shape, float Radius, float Heading)
{
    private static readonly Vector2[] Square = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)];
    private static readonly Vector2[] Circle = Enumerable.Range(0, 96).Select(i =>
    {
        var (sin, cos) = MathF.SinCos(i * MathF.Tau / 96);
        return new Vector2(cos, sin);
    }).ToArray();

    public ReadOnlySpan<Vector2> Outline => Shape == MinimapShape.Round ? Circle : Square;

    public (float X, float Y) Project(float east, float north)
    {
        var (sin, cos) = MathF.SinCos(Heading);
        return ((east * cos - north * sin) / Radius, (-east * sin - north * cos) / Radius);
    }

    public float ArrowRotation(float worldHeading) => MathF.IEEERemainder(worldHeading - Heading, MathF.Tau);

    public float PlayerArrowRotation(ArrowFacing facing, float characterHeading, float cameraHeading) =>
        ArrowRotation(facing == ArrowFacing.Camera && float.IsFinite(cameraHeading) ? cameraHeading : characterHeading);

    public Vector2 CoveredCenter(Vector2 wanted, Vector2 origin)
    {
        var (sin, cos) = MathF.SinCos(Heading);
        float extent = Shape == MinimapShape.Round ? 1 : MathF.Abs(sin) + MathF.Abs(cos);
        float margin = Radius * ((FogMapRaster.SourceSide - 1f) / FogMapRaster.TextureSide - extent);
        return origin + Vector2.Clamp(wanted - origin, new(-margin), new(margin));
    }

    public void ProjectTerrain(Vector2 center, float halfSide, Span<Vector2> points, Span<Vector2> samples,
        Vector2 worldOffset = default)
    {
        var (sin, cos) = MathF.SinCos(Heading);
        float uvScale = FogMapRaster.TextureSide / (2f * FogMapRaster.SourceSide);
        var sourceCenter = new Vector2(0.5f) + new Vector2(worldOffset.X, -worldOffset.Y) * (uvScale / Radius);
        var outline = Outline;
        for (int i = 0; i < outline.Length; i++)
        {
            var p = outline[i];
            points[i] = center + p * halfSide;
            samples[i] = sourceCenter + new Vector2(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos) * uvScale;
        }
    }

    public static float CharacterHeading(Quaternion orientation)
    {
        float length = orientation.LengthSquared();
        if (!float.IsFinite(length) || MathF.Abs(length - 1) > 0.01f) return float.NaN;
        var forward = Vector3.Transform(Vector3.UnitZ, Quaternion.Normalize(orientation));
        return forward.X * forward.X + forward.Z * forward.Z > 0.000001f
            ? MathF.Atan2(forward.X, forward.Z) : float.NaN;
    }
}

// Kiln returns a cropped copy in north-to-south rows. Coordinates here are full-atlas texel indices.
internal sealed record FogWindow(int Column, int Row, int Width, int Height, byte[] Texels)
{
    private Kiln.MapFogMask? Native { get; init; }
    public ReadOnlySpan<byte> Pixels => Native is { } mask ? mask.Texels : Texels;

    public static FogWindow FromMask(Kiln.MapFogMask mask) =>
        new(mask.Column, mask.Row, mask.Width, mask.Height, []) { Native = mask };

    public byte At(int column, int row)
    {
        int x = column - Column, y = row - Row;
        return (uint)x < (uint)Width && (uint)y < (uint)Height ? Pixels[y * Width + x] : (byte)0;
    }
}

internal static class FogMapRaster
{
    public const int AtlasSide = 1280;
    public const int TextureSide = 192;
    // Keep the original resolution inside the viewport and cache room for rotation and movement between uploads.
    public const int SourceSide = 352;
    public const int AtlasBytes = AtlasSide * AtlasSide * 4;
    public const float ViewMetres = 768;
    public const int TexelMetres = 8;
    public const int WorldMetres = AtlasSide * TexelMetres;

    public static bool Explored(FogWindow fog, float east, float north)
    {
        if (east < 0 || north < 0 || east >= WorldMetres || north >= WorldMetres) return false;
        int x = Math.Clamp((int)(east / TexelMetres), 0, AtlasSide - 1);
        int y = Math.Clamp((int)((WorldMetres - north) / TexelMetres), 0, AtlasSide - 1);
        return fog.At(x, y) >= 64;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static float Interpolate(float a, float b, float c, float d, float u, float v) =>
        Lerp(Lerp(a, b, u), Lerp(c, d, u), v);

    // Grid and atlas use the same north-up eight-metre sample centres.
    public static void Draw(Vector2 center, FogWindow fog, ReadOnlySpan<byte> terrain, Span<byte> pixels)
        => Draw(center, fog, terrain, pixels, new(MinimapShape.Round, ViewMetres / 2, 0));

    public static void Draw(Vector2 center, FogWindow fog, ReadOnlySpan<byte> terrain, Span<byte> pixels,
        MapView view) => Draw(center, fog, terrain, pixels, view, TextureSide);

    public static void DrawSource(Vector2 center, FogWindow fog, ReadOnlySpan<byte> terrain, Span<byte> pixels,
        float radius) => Draw(center, fog, terrain, pixels, new(MinimapShape.Square, radius * SourceSide / TextureSide, 0), SourceSide);

    private static void Draw(Vector2 center, FogWindow fog, ReadOnlySpan<byte> terrain, Span<byte> pixels,
        MapView view, int side)
    {
        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || terrain.Length != AtlasBytes ||
            pixels.Length != side * side * 4 || !float.IsFinite(view.Heading) ||
            !float.IsFinite(view.Radius) || view.Radius <= 0)
            throw new ArgumentException("Fog, terrain and output sizes must match the supported map layout.");

        float radius = side / 2f;
        float unitsPerPixel = view.Radius / radius;
        var (sin, cos) = MathF.SinCos(view.Heading);
        for (int row = 0; row < side; row++)
        {
            float dy = row + 0.5f - radius;
            for (int col = 0; col < side; col++)
            {
                float dx = col + 0.5f - radius;
                int index = 4 * (row * side + col);
                var pixel = pixels.Slice(index, 4);
                if (view.Shape == MinimapShape.Round && dx * dx + dy * dy >= radius * radius)
                {
                    pixel.Clear();
                    continue;
                }

                const byte dark = 22;
                pixel[0] = pixel[1] = pixel[2] = dark;
                pixel[3] = 255;
                float worldX = center.X + (dx * cos - dy * sin) * unitsPerPixel;
                float worldZ = center.Y - (dx * sin + dy * cos) * unitsPerPixel;
                if (worldX < 0 || worldX >= WorldMetres || worldZ < 0 || worldZ >= WorldMetres) continue;

                float fx = Math.Clamp(worldX / TexelMetres - 0.5f, 0, AtlasSide - 1);
                float fy = Math.Clamp((WorldMetres - worldZ) / TexelMetres - 0.5f, 0, AtlasSide - 1);
                int x0 = (int)fx, y0 = (int)fy;
                int x1 = Math.Min(x0 + 1, AtlasSide - 1), y1 = Math.Min(y0 + 1, AtlasSide - 1);
                float u = fx - x0, v = fy - y0;
                float coverage = Interpolate(fog.At(x0, y0), fog.At(x1, y0), fog.At(x0, y1), fog.At(x1, y1), u, v) / 255;
                if (coverage <= 0) continue;

                int a = 4 * (y0 * AtlasSide + x0), b = 4 * (y0 * AtlasSide + x1);
                int c = 4 * (y1 * AtlasSide + x0), d = 4 * (y1 * AtlasSide + x1);
                for (int channel = 0; channel < 3; channel++)
                {
                    float land = Interpolate(terrain[a + channel], terrain[b + channel], terrain[c + channel],
                        terrain[d + channel], u, v);
                    pixel[channel] = (byte)MathF.Round(Lerp(dark, land, coverage));
                }
            }
        }
    }
}
