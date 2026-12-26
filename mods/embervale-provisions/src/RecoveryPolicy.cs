namespace EmbervaleProvisions;

// Only plain M1 stacks are eligible. Kiln transfers the actual stack, never a reconstruction.
public sealed record LegacyStack(int Index, uint Item, int Count);
public sealed record RecoveryPlan(string Owner, LegacyStack[] Cells)
{
    internal bool Matches(string owner, LegacyStack[] source, LegacyStack[] destination)
    {
        if (Owner != owner || Cells is null || Cells.Length > 24 ||
            source.Length + destination.Length != Cells.Length) return false;
        var combined = source.Concat(destination).OrderBy(x => x.Index).ToArray();
        return combined.All(x => x.Index is >= 0 and < 24 && x.Item != 0 && x.Count > 0) &&
            combined.Select(c => c.Index).Distinct().Count() == Cells.Length &&
            combined.SequenceEqual(Cells);
    }
}
