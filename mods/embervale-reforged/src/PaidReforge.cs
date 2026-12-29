using System.Runtime.InteropServices;
using Kiln;

namespace EmbervaleReforged;

internal static class PaidReforge
{
    private const string Dll = "ember-crucible-native.dll";

    // Probe the versioned export before invoking anything. The old, single-payer bridge is incompatible.
    public static bool Available
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return false;
            nint module = GetModuleHandle(Dll);
            return module != 0 && NativeLibrary.TryGetExport(module, "ember_crucible_v3_ready", out _) &&
                Ready() == Marshal.SizeOf<Order>();
        }
    }

    public static bool EnhancementAvailable => Available &&
        NativeLibrary.TryGetExport(GetModuleHandle(Dll), "ember_crucible_v4_enhance", out _);

    [StructLayout(LayoutKind.Sequential)]
    private struct Order
    {
        public uint Size, Player, Entity, Stamp, Item, Level, Slots, Unlocked;
        public uint Target, CostCount, PayerCount;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public uint[] Payers;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public uint[] Ids;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public uint[] Amounts;
    }

    public static bool TryStart(EntityId player, GearState gear, int target, ForgeCost[] price,
        uint[] payers, out ulong ticket)
    {
        ticket = 0;
        if (!Available || payers.Length is < 1 or > 8 || price.Length is < 1 or > 8) return false;
        var order = new Order
        {
            Size = (uint)Marshal.SizeOf<Order>(), Player = player.Value, Entity = gear.Item.Entity.Id.Value,
            // kiln.items uses the low 32 bits of the stamped inventory reference.
            Stamp = unchecked((uint)gear.Item.Entity.Serial), Item = gear.Type.Value,
            Level = (uint)gear.Level, Slots = (uint)gear.Enhancements, Unlocked = (uint)gear.Unlocked,
            Target = target<0 ? uint.MaxValue : (uint)target, CostCount=(uint)price.Length,
            PayerCount = (uint)payers.Length, Payers = new uint[8], Ids=new uint[8], Amounts=new uint[8]
        };
        for(int i=0;i<price.Length;i++)
        {
            order.Ids[i]=price[i].Item;
            order.Amounts[i]=(uint)price[i].Needed;
        }
        payers.CopyTo(order.Payers, 0);
        return Submit(in order, out ticket) == 0;
    }

    public static Receipt? TryRead(ulong ticket) =>
        Poll(ticket, out var status, out var before, out var after, out var paid, out var exact,
            out var slots, out var unlocked) == 1 ? new(status,before,after,paid,exact,slots,unlocked) : null;

    internal sealed record Receipt(int Status, uint Before, uint After, uint Paid, uint Exact, uint Slots, uint Unlocked);

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string name);

    [DllImport(Dll, EntryPoint = "ember_crucible_v3_ready", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Ready();

    [DllImport(Dll, EntryPoint = "ember_crucible_v3_submit", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Submit(in Order order, out ulong ticket);

    [DllImport(Dll, EntryPoint = "ember_crucible_v3_poll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Poll(ulong ticket, out int status, out uint before, out uint after,
        out uint paid, out uint exact, out uint slots, out uint unlocked);
}
