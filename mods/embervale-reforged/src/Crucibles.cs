using Kiln;

namespace EmbervaleReforged;

internal static class Crucibles
{
    // Persisted resource identities are owned by Reforged under their original names.
    public const string ContentDomain = "loot-overhaul";
    public const int Iron = 5;
    public static string Key(int tier) => tier==Iron ? "ember-crucible" : $"ember-crucible-{tier}";
    public const int LastTier=11;
    public static string Domain(int tier) => tier==LastTier ? "embervale-reforged" : ContentDomain;
    public static Guid PropId(int tier) => BlockIds.Derive(Domain(tier),"template",Key(tier)+".prop");
    public static string Template(int tier) => $"{Domain(tier)}.{Key(tier)}.prop";
    public static readonly Dictionary<string,int> Levels = Enumerable.Range(1,LastTier)
        .ToDictionary(Template,tier=>tier,StringComparer.OrdinalIgnoreCase);
    public static uint Icon(int tier) => BlockIds.Fnv(BlockIds.Derive(Domain(tier),"item",Key(tier)));
    public static int Tier(string? template) => template==null ? 0 : Levels.GetValueOrDefault(template);
}

// A pending intent is deliberately not evidence that the payment committed. A verified debit
// can be applied once, including on a later visit after a failed placement.
internal sealed class StationOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int From { get; set; }
    public bool Paid { get; set; }
    public ulong Ticket { get; set; }
    public string Cost { get; set; } = "";

    public bool Ready(int current,int target) => Paid && From==current && current is >=1 and <Crucibles.LastTier && target==current+1;
    public bool Settle(int status,uint total,bool exact)
    {
        if (Paid) return false;
        if (status==0 && exact && total>0) { Paid=true; return true; }
        return false;
    }
}

// Server tick ownership spans the asynchronous inventory step and installation.
internal sealed class StationLocks
{
    private readonly HashSet<EntityId> _active=[];
    public bool TryEnter(EntityId station) => _active.Add(station);
    public void Exit(EntityId station) => _active.Remove(station);
    public bool Contains(EntityId station) => _active.Contains(station);
    public void Clear() => _active.Clear();
}
