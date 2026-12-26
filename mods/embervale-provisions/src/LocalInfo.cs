using Kiln;
namespace EmbervaleProvisions;

internal sealed partial class ProvisionsScreen
{
    private sealed record LocalInfo(string? Name, string Benefits);
    private sealed record Cache(uint World, uint Language, Dictionary<uint, LocalInfo> Info);
    private Cache? _catalog;
    private View? _lookup;
    private uint _language;

    // Keep registry access on the game tick. Publish a complete immutable-by-convention
    // dictionary to the render callback, never a live registry handle or a texture.
    private void UpdateLabels(in TickInfo tick)
    {
        if (Volatile.Read(ref _lookup) == null) return;
        var view = Interlocked.Exchange(ref _lookup, null);
        if (view == null || !Client.InGame || !Capabilities.Is("kiln.gamedata")) return;
        uint world = Client.ClientWorldSession;
        uint language = Volatile.Read(ref _language);
        if (world == 0 || world != Volatile.Read(ref _world)) return;
        var cached = Volatile.Read(ref _catalog);
        var info = cached?.World == world && cached.Language == language ?
            new Dictionary<uint, LocalInfo>(cached.Info) : [];
        foreach (var item in view.Items)
        {
            if (info.ContainsKey(item.Id)) continue;
            try
            {
                var id = new ItemId(item.Id);
                var details = new List<string>();
                foreach (var row in Content.TooltipValues(id))
                {
                    if (row.IsScaled || row.Format == TooltipValueFormat.Unknown) continue;
                    if (row.Format == TooltipValueFormat.Duration && row.Value > 0 && row.Value <= 86400)
                        details.Add($"Base {TimeSpan.FromSeconds(row.Value):g}");
                    else if (!string.IsNullOrWhiteSpace(row.Label) && !string.IsNullOrEmpty(row.Display))
                        details.Add($"{row.Label} {row.Display}");
                }
                info[item.Id] = new(Items.DisplayName(id), string.Join("  ·  ", details));
            }
            catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or ArgumentException)
            { info[item.Id] = new(null, ""); }
        }
        Volatile.Write(ref _catalog, new(world, language, info));
    }
    private Cache? _used;
    private View Localize(View view)
    {
        var cache = Volatile.Read(ref _catalog);
        uint language = Ui.Screens.Current.LanguageId;
        Volatile.Write(ref _language, language);
        bool need = cache?.World != _world || cache.Language != language;
        _used = need ? null : cache;
        foreach (var item in view.Items) if (_used?.Info.ContainsKey(item.Id) != true) { need = true; break; }
        if (need) Volatile.Write(ref _lookup, view);
        if (_used == null) return view;
        string Name(uint id, string original) => _used.Info.GetValueOrDefault(id)?.Name is { Length: > 0 } s ? s : original;
        return view with
        {
            Items = view.Items.Select(i => i with { Name = Name(i.Id, i.Name), Benefits = _used.Info.GetValueOrDefault(i.Id)?.Benefits ?? "" }).ToArray(),
            Favorites = view.Favorites.Select(f => f with { Name = Name(f.Id, f.Name) }).ToArray()
        };
    }
}
