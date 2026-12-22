// SPDX-License-Identifier: MIT
using System.Runtime.InteropServices;
using System.Text;

namespace EmbervaleMinimap;

internal static unsafe partial class ClientDetails
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static delegate* unmanaged[Cdecl]<byte*, uint, uint> _name;
    private static delegate* unmanaged[Cdecl]<uint> _weather;
    private static delegate* unmanaged[Cdecl]<LoreProgressKey*, byte*, uint, int> _lore;

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandle(string name);

    private static void Bind()
    {
        if (!OperatingSystem.IsWindows()) return;
        // Kiln loads the companion before the managed mod. This lookup never loads a DLL.
        var module = GetModuleHandle("EmbervaleMinimap.ClientSupport.dll");
        if (module == 0) return;
        if (NativeLibrary.TryGetExport(module, "minimap_character_name", out var name))
            _name = (delegate* unmanaged[Cdecl]<byte*, uint, uint>)name;
        if (NativeLibrary.TryGetExport(module, "minimap_weather", out var weather))
            _weather = (delegate* unmanaged[Cdecl]<uint>)weather;
        if (NativeLibrary.TryGetExport(module, "minimap_lore_progress", out var lore))
            _lore = (delegate* unmanaged[Cdecl]<LoreProgressKey*, byte*, uint, int>)lore;
    }

    public static string? CharacterName()
    {
        if (_name == null) Bind();
        if (_name == null) return null;
        byte* buffer = stackalloc byte[256];
        uint length = _name(buffer, 256);
        if (length is 0 or >= 256) return null;
        try
        {
            var value = Utf8.GetString(buffer, (int)length);
            return string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl) ? null : value;
        }
        catch (DecoderFallbackException) { return null; }
    }

    public static uint Weather()
    {
        if (_weather == null) Bind();
        return _weather != null ? _weather() : 0;
    }

    public static bool CollectedLore(LoreProgressKey[] keys, HashSet<LoreProgressKey> collected)
    {
        collected.Clear();
        if (keys.Length is 0 or > 640) return false;
        if (_lore == null) Bind();
        if (_lore == null) return false;
        Span<byte> flags = stackalloc byte[keys.Length];
        fixed (LoreProgressKey* request = keys)
        fixed (byte* result = flags)
            if (_lore(request, result, (uint)keys.Length) == 0) return false;
        for (int i = 0; i < flags.Length; i++)
            if (flags[i] == 1) collected.Add(keys[i]);
        return true;
    }

    public static byte[]? ReadMapTiles(string tiles, bool heights = false)
    {
        if (!OperatingSystem.IsWindows()) return null;
        nint module = GetModuleHandle("EmbervaleMinimap.ClientSupport.dll");
        string export = heights ? "minimap_read_detail_heights" : "minimap_read_game_terrain";
        if (module == 0 || !NativeLibrary.TryGetExport(module, export, out var address)) return null;
        var decode = (delegate* unmanaged[Cdecl]<char*, byte*, nuint, int>)address;
        var pixels = new byte[FogMapRaster.AtlasBytes];
        fixed (char* path = tiles)
        fixed (byte* dst = pixels)
            return decode(path, dst, (nuint)pixels.Length) != 0 ? pixels : null;
    }

    public static bool ReadMapIcon(string file, Span<byte> rgba)
    {
        if (!OperatingSystem.IsWindows()) return false;
        nint module = GetModuleHandle("EmbervaleMinimap.ClientSupport.dll");
        if (module == 0 || !NativeLibrary.TryGetExport(module, "minimap_read_map_icon", out var address)) return false;
        var decode = (delegate* unmanaged[Cdecl]<char*, byte*, nuint, int>)address;
        fixed (char* path = file)
        fixed (byte* dst = rgba)
            return decode(path, dst, (nuint)rgba.Length) != 0;
    }
}
