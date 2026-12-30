namespace EmbervaleReforged;

internal enum GemStepRead { Ready, Pending, MovementChanged, LevelChanged }

internal static class GemUpgradeReadback
{
    internal const int MaxPendingReads=8;

    // Kiln's read_marked uses this reserved value while an inventory commit is
    // in flight. Wait for the original stable mark. A new stable mark is not
    // proof of movement by our upgrade and must never be adopted automatically.
    internal static GemStepRead Check(ulong quotedMark,ulong currentMark,int shownLevel,int? liveLevel,int paidLevel,bool afterReceipt)
    {
        if (quotedMark==ulong.MaxValue) return GemStepRead.MovementChanged;
        if (currentMark==ulong.MaxValue) return GemStepRead.Pending;
        if (currentMark!=quotedMark) return GemStepRead.MovementChanged;
        int level=liveLevel ?? shownLevel;
        if (level==paidLevel) return GemStepRead.Ready;
        return afterReceipt && level==paidLevel-1 ? GemStepRead.Pending : GemStepRead.LevelChanged;
    }
}
