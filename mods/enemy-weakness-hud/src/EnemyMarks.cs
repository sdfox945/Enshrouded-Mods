using Kiln;

namespace EnemyWeaknessHud;

internal readonly record struct EnemyMarks(byte FocusedLight, byte Corruption)
{
    internal const int FocusedLightMax = 3;
    internal const int CorruptionMax = 5;
    internal bool Any => FocusedLight != 0 || Corruption != 0;
    internal int Count => (FocusedLight != 0 ? 1 : 0) + (Corruption != 0 ? 1 : 0);
    internal int Packed => FocusedLight | (Corruption << 8);

    internal static EnemyMarks Decode(int packed)
    {
        if ((uint)packed > ushort.MaxValue)
            throw new FormatException("Invalid enemy mark data.");
        var marks = new EnemyMarks((byte)packed, (byte)(packed >> 8));
        if (marks.FocusedLight > FocusedLightMax || marks.Corruption > CorruptionMax)
            throw new FormatException("Invalid enemy mark stack count.");
        return marks;
    }

    // The native gem programs use different buff types for each tier.
    // Ignore the setup buffs and prefer the highest tier during a transition.
    internal EnemyMarks Include(uint id) => id switch
    {
        0xc92d180e => this with { FocusedLight = Math.Max(FocusedLight, (byte)1) },
        0xc0c267ae => this with { FocusedLight = Math.Max(FocusedLight, (byte)2) },
        0x3d9b0271 => this with { FocusedLight = FocusedLightMax },
        0x26bfda91 => this with { Corruption = Math.Max(Corruption, (byte)1) },
        0xc0a941f0 => this with { Corruption = Math.Max(Corruption, (byte)2) },
        0xfcfb5ec6 => this with { Corruption = Math.Max(Corruption, (byte)3) },
        0x32734118 => this with { Corruption = Math.Max(Corruption, (byte)4) },
        0x504d285e => this with { Corruption = CorruptionMax },
        _ => this,
    };

#pragma warning disable KILNX033 // Use the game's UI bundle when available and custom glyphs otherwise.
    internal static UiImage? GameImage(bool corruption) =>
        UiGameLook.Available
            ? UiGameLook.ArtAt(corruption ? "icons.statusEffects.gemCorruption" : "icons.statusEffects.gemFocusedLight")?.Image
            : null;
#pragma warning restore KILNX033
}
