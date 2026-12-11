using Kiln;

namespace VeinMining;

internal static class VeinControls
{
    public const string Channel = "vein-mining:controls";
    public const string Version = "1";
    public const string PreviewChannel = "vein-mining:preview";
    public const string PreviewVersion = "2";
    public const string GestureChannel = "vein-mining:gestures";
    public const int HoldLeaseMilliseconds = 1250;
    public const int TapMilliseconds = 250;

    public static string ModeName(MiningMode mode) => mode switch
    {
        MiningMode.Tunnel => "Tunnel",
        MiningMode.StairUp => "Stair Up",
        MiningMode.StairDown => "Stair Down",
        _ => "Vein",
    };
}

internal enum MiningMode : byte
{
    Vein,
    Tunnel,
    StairUp,
    StairDown,
}

internal readonly record struct HostedMiningSession(uint ClientWorld, uint ServerWorld, EntityId Player)
{
    public static HostedMiningSession Capture() =>
        new(Client.ClientWorldSession, Client.ServerWorldSession, Client.LocalPlayer);

    public bool IsCurrent => Client.IsHosting && !Player.IsNone && this == Capture();
}

internal sealed record HostedMiningView(HostedMiningSession Session, MiningModeState Modes, VeinPreviewState Preview);

internal enum MiningGestureAction : byte
{
    Query,
    Hold,
    Release,
    Tap,
    KeepToggleArmed,
    DisarmOnToolSwitch,
    CycleMode,
}

internal readonly record struct MiningGesture(MiningGestureAction Action, uint PressId, MiningMode Mode) : INetMessage<MiningGesture>
{
    public void Encode(NetWriter writer) => writer.Byte((byte)Action).UInt32(PressId).Byte((byte)Mode);
    public static MiningGesture Decode(ref NetReader reader) =>
        new((MiningGestureAction)reader.Byte(), reader.UInt32(), (MiningMode)reader.Byte());
}

internal readonly record struct MiningModeState(MiningMode Mode, byte EnabledModes) : INetMessage<MiningModeState>
{
    public bool Allows(MiningMode mode) =>
        (byte)mode <= (byte)MiningMode.StairDown && (EnabledModes & (1 << (byte)mode)) != 0;

    public MiningMode Cycle(MiningMode from, int direction)
    {
        int count = (int)MiningMode.StairDown + 1;
        int candidate = (int)from;
        for (int i = 0; i < count; i++)
        {
            candidate = (candidate + direction + count) % count;
            if (Allows((MiningMode)candidate))
                return (MiningMode)candidate;
        }
        return from;
    }

    public void Encode(NetWriter writer) => writer.Byte((byte)Mode).Byte(EnabledModes);
    public static MiningModeState Decode(ref NetReader reader) => new((MiningMode)reader.Byte(), reader.Byte());
}

internal readonly record struct VeinPreviewRequest : INetMessage<VeinPreviewRequest>
{
    public void Encode(NetWriter writer) { }

    public static VeinPreviewRequest Decode(ref NetReader reader) => default;
}

internal readonly record struct VeinPreviewState(bool Active, string OreName) : INetMessage<VeinPreviewState>
{
    public void Encode(NetWriter writer) => writer.Bool(Active).String(OreName);

    public static VeinPreviewState Decode(ref NetReader reader) => new(reader.Bool(), reader.String(160));
}

internal readonly record struct VeinToggleRequest : INetMessage<VeinToggleRequest>
{
    public void Encode(NetWriter writer) { }

    public static VeinToggleRequest Decode(ref NetReader reader) => default;
}

internal enum VeinToggleState : byte
{
    Unavailable,
    Off,
    On,
    ToolSwitched,
}

internal readonly record struct VeinToggleReply(VeinToggleState State) : INetMessage<VeinToggleReply>
{
    public string Message => State switch
    {
        VeinToggleState.On => "Vein mining on. Strike an ore deposit with a pickaxe.",
        VeinToggleState.Off => "Vein mining off.",
        VeinToggleState.ToolSwitched => "Vein mining off. You switched away from your mining tool.",
        _ => "The server's mining, aiming, or terrain services are unavailable.",
    };

    public void Encode(NetWriter writer) => writer.Byte((byte)State);

    public static VeinToggleReply Decode(ref NetReader reader) => new((VeinToggleState)reader.Byte());
}
