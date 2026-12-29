using Kiln;

namespace EmbervaleReforged;

// Only server-side snapshots contain owner IDs. Only plain stacks can pay kiln.items gear_upgrade.
internal sealed record ForgeSource(uint Owner, ulong Serial, Dictionary<uint,int> Quantities)
{
    public int Count(uint item) => Quantities.GetValueOrDefault(item);
    public bool Same(ForgeSource other) => Owner == other.Owner && Serial == other.Serial &&
        Quantities.Count == other.Quantities.Count && Quantities.All(p => other.Count(p.Key) == p.Value);
}

internal sealed record ForgeStock(List<ForgeSource> Sources, string Notice, Guid Base)
{
    internal const int PayerLimit = 8;

    public static bool Access(bool known, bool permitted, bool sameBase, bool member) =>
        known && permitted && sameBase && member;

    public bool Same(ForgeStock other) => Base == other.Base && Notice == other.Notice &&
        Sources.Count == other.Sources.Count && Sources.Zip(other.Sources).All(p => p.First.Same(p.Second));

    public ForgeCost Cost(uint item, string name, int need)
    {
        int held = 0;
        foreach (var source in Sources) held = (int)Math.Min(int.MaxValue, (long)held + source.Count(item));
        return new(item, name, need, held, held - Sources[0].Count(item));
    }

    // Kiln draws every line from the same ordered payers. Never include a shared
    // forge in the pool for a fusion. The player is always the first contributor.
    public ForgeStock ForFusion() => new([Sources[0], .. Sources.Skip(1)
        .Where(s=>s.Count(CrucibleSettings.ForgeItem)==0)],Notice,Base);

    internal const int CostLimit = 8;

    public uint[] Plan(ForgeCost[] costs, int limit=PayerLimit)
    {
        if (costs.Length is <1 or >CostLimit || costs.Any(c=>!c.Enough || c.Needed<1 || c.Needed>100000) ||
            costs.Select(c=>c.Item).Distinct().Count()!=costs.Length) return [];
        var needed=costs.Select(c=>c.Needed).ToArray();
        var rows=Sources.Select(s=>costs.Select(c=>Math.Min(c.Needed,s.Count(c.Item))).ToArray()).ToArray();
        var chosen=new List<int>(limit);
        var left=(int[])needed.Clone();
        for(int i=0;i<rows.Length && chosen.Count<limit;i++)
        {
            if (!Contribute(rows[i],left)) continue;
            chosen.Add(i);
            if (left.All(q=>q==0)) return chosen.Select(n=>Sources[n].Owner).ToArray();
        }

        // Search only if native order fragmented the charge. For each cost, bound what
        // the best k remaining chests could pay. Redundant equivalent rows are skipped.
        var candidates=Enumerable.Range(0,rows.Length).Where(i=>rows[i].Any(v=>v>0))
            .OrderByDescending(i=>rows[i].Select((v,j)=>(double)v/needed[j]).Sum()).ToArray();
        int count=candidates.Length;
        var possible=new int[count+1,limit+1,costs.Length];
        for(int n=count-1;n>=0;n--)
        for(int slots=1;slots<=limit;slots++)
        for(int c=0;c<needed.Length;c++)
            possible[n,slots,c]=Math.Max(possible[n+1,slots,c],rows[candidates[n]][c]+possible[n+1,slots-1,c]);

        chosen.Clear();
        var failed=new HashSet<(int,int,string)>();
        bool Search(int at,int slots,int[] remaining)
        {
            if (remaining.All(q=>q==0)) return true;
            if (slots==0 || at>=count) return false;
            var key=(at,slots,string.Join(',',remaining));
            if (failed.Contains(key)) return false;
            for(int n=at;n<count;n++)
            {
                for(int j=0;j<remaining.Length;j++)
                    if (possible[n,slots,j]<remaining[j]) { failed.Add(key); return false; }
                int i=candidates[n];
                if(n>at && rows[i].AsSpan().SequenceEqual(rows[candidates[n-1]])) continue;
                var next=(int[])remaining.Clone();
                if(!Contribute(rows[i],next)) continue;
                chosen.Add(i);
                if(Search(n+1,slots-1,next)) return true;
                chosen.RemoveAt(chosen.Count-1);
            }
            failed.Add(key);
            return false;
        }
        if(!Search(0,limit,needed)) return [];
        chosen.Sort();
        return chosen.Where(i=>Contribute(rows[i],needed)).Select(i=>Sources[i].Owner).ToArray();
    }

    private static bool Contribute(int[] amounts,int[] remaining)
    {
        bool changed=false;
        for(int i=0;i<remaining.Length;i++)
        {
            int take=Math.Min(amounts[i],remaining[i]);
            changed|=take>0;
            remaining[i]-=take;
        }
        return changed;
    }
}
