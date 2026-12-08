using System.Runtime.InteropServices;
using Kiln;

namespace LootOverhaul;

internal static class PaidReforge
{
    private const string Dll = "ember-crucible-native.dll";

    public static bool Available => OperatingSystem.IsWindows() && GetModuleHandle(Dll) != 0 && Ready() != 0;

    public static bool TryStart(EntityId player, GearState gear, int target, ItemId iron, ItemId runes, out ulong ticket)
    {
        ticket = 0;
        return Available && Submit(player.Value, gear.Item.Entity.Id.Value, gear.Type.Value, (uint)gear.Level,
            (uint)target, iron.Value, runes.Value, out ticket) == 0;
    }

    public static Receipt? TryRead(ulong ticket) =>
        Poll(ticket, out var status, out var before, out var after, out var paid) == 1
            ? new Receipt(status, before, after, paid)
            : null;

    internal sealed record Receipt(int Status, uint Before, uint After, uint Paid);

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string name);

    [DllImport(Dll, EntryPoint = "ember_crucible_v1_ready", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Ready();

    [DllImport(Dll, EntryPoint = "ember_crucible_v1_reforge", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Submit(uint player, uint entity, uint item, uint expectedLevel, uint target,
        uint iron, uint runes, out ulong ticket);

    [DllImport(Dll, EntryPoint = "ember_crucible_v1_poll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Poll(ulong ticket, out int status, out uint before, out uint after, out uint paid);
}
