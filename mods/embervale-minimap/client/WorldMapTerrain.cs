// SPDX-License-Identifier: MIT
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;

namespace EmbervaleMinimap;

internal static class WorldMapTerrain
{
    private const int Side = FogMapRaster.AtlasSide;
    private const float MetresPerBaseUnit = 4096f / ushort.MaxValue;
    private const float DetailMidpoint = 127.5f;
    private const float ContourInterval = 20;

    // The central World map screenshot samples near Longkeep are approximately (140,135,115).
    private static readonly (float Height, Vector3 Color)[] Palette =
    [
        (500, new(101, 120, 121)),
        (660, new(120, 128, 117)),
        (850, new(140, 135, 115)),
        (1080, new(151, 145, 124)),
        (1450, new(166, 160, 142)),
        (1850, new(185, 181, 166)),
        (2400, new(217, 217, 206))
    ];

    public static ushort[]? ReadBase(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            var heights = new ushort[Side * Side];
            gzip.ReadExactly(MemoryMarshal.AsBytes(heights.AsSpan()));
            return gzip.ReadByte() == -1 ? heights : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    public static byte[] Render(ReadOnlySpan<ushort> coarse, ReadOnlySpan<byte> detail)
    {
        if (coarse.Length != Side * Side || !detail.IsEmpty && detail.Length != FogMapRaster.AtlasBytes)
            throw new ArgumentException("Map height data does not match the terrain atlas.");

        var heights = new float[coarse.Length];
        // The texture's base nodes are spaced 8 m apart. The detail atlas averages each 8x8
        // block, centre (3.5, 3.5), with a one-sample north/south offset in the base lattice.
        const float u = 3.5f / 8, v = 4.5f / 8;
        for (int y = 0; y < Side; y++)
        {
            int row = y * Side, south = Math.Min(y + 1, Side - 1) * Side;
            for (int x = 0; x < Side; x++)
            {
                int east = Math.Min(x + 1, Side - 1), index = row + x;
                float northHeight = Lerp(coarse[index], coarse[row + east], u);
                float southHeight = Lerp(coarse[south + x], coarse[south + east], u);
                float offset = detail.IsEmpty ? 0 : detail[index * 4] - DetailMidpoint;
                heights[index] = Lerp(northHeight, southHeight, v) * MetresPerBaseUnit + offset;
            }
        }

        var result = new byte[FogMapRaster.AtlasBytes];
        for (int y = 0; y < Side; y++)
        {
            int row = y * Side, north = Math.Max(y - 1, 0) * Side, south = Math.Min(y + 1, Side - 1) * Side;
            for (int x = 0; x < Side; x++)
            {
                float height = heights[row + x];
                float dx = (heights[row + Math.Min(x + 1, Side - 1)] - heights[row + Math.Max(x - 1, 0)]) / 2;
                float dy = (heights[south + x] - heights[north + x]) / 2;
                float shade = Math.Clamp((dx + dy) * 0.45f, -9, 9);
                float slope = MathF.Abs(dx) + MathF.Abs(dy);
                float nearest = MathF.Abs(MathF.IEEERemainder(height, ContourInterval));
                float line = Math.Clamp(1 - nearest / Math.Clamp(slope * 0.62f, 0.25f, 6), 0, 1)
                    * Math.Clamp(slope / 4, 0, 1);
                var color = ColorAt(height) + new Vector3(shade - line * 20);
                int pixel = (row + x) * 4;
                result[pixel] = (byte)MathF.Round(color.X);
                result[pixel + 1] = (byte)MathF.Round(color.Y);
                result[pixel + 2] = (byte)MathF.Round(color.Z);
                result[pixel + 3] = 255;
            }
        }
        return result;
    }

    private static Vector3 ColorAt(float height)
    {
        for (int i = 1; i < Palette.Length; i++)
        {
            var (upper, high) = Palette[i];
            if (height >= upper) continue;
            var (lower, low) = Palette[i - 1];
            return Vector3.Lerp(low, high, Math.Clamp((height - lower) / (upper - lower), 0, 1));
        }
        return Palette[^1].Color;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
