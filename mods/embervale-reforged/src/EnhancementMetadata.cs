using Kiln;

namespace EmbervaleReforged;

public sealed partial class EmbervaleReforgedMod
{
    private readonly Dictionary<string,(EnhancementPerkText Text,long Refresh)> _enhancementTexts=new(StringComparer.Ordinal);
    private readonly Dictionary<ItemId,string?[]> _enhancementRefs=[];

    private string?[]? AuthoredPerkRefs(ContentEntry entry)
    {
        var item=new ItemId(entry.Id);
        if (_enhancementRefs.TryGetValue(item,out var ready)) return ready;
        var refs=new string?[5];
        for (int i=0;i<refs.Length;i++)
        {
            var perk=entry.Get($"perkReferences[{i}]");
            if (perk.Type!=ContentValueType.Guid) return null;
            if (perk.Guid!=Guid.Empty) refs[i]=perk.Guid.ToString();
        }
        if (_enhancementRefs.Count<512) _enhancementRefs.Add(item,refs);
        return refs;
    }

    private (string[] Names,string?[] Refs,int Unlocked) ReadEnhancementTrack(GearState? gear)
    {
        if (gear==null) return ([],[],0);
        var names=new string[5];
        var refs=new string?[5];
        string?[]? authored=null;
        try
        {
            if (gear.HasEnhancementSlots && Content.Ready && Content.Items.Get(gear.Type) is { } entry)
                authored=AuthoredPerkRefs(entry);
        }
        catch (Exception error) when (PriceReadFailed(error) || error is NotSupportedException) { }
        int mask=0;
        foreach (var perk in gear.Perks)
        {
            if (perk.Index is <0 or >=5) continue;
            if (perk.Unlocked) mask|=1<<perk.Index;
            if (perk.Perk is not { } reference || string.Equals(reference.Value,"none",StringComparison.OrdinalIgnoreCase)) continue;
            if (perk.ValueSource is { } source)
            {
                // The original perk label is applicable, its stock number is not.
                names[perk.Index]=EnhancementText.Clean(reference.DisplayName)??EnhancementText.Clean(source.DisplayName)??"";
                continue;
            }
            string? key=!perk.IsOverridden ? authored?[perk.Index]??reference.Value : reference.Value;
            if (key is { Length:>0 and <=96 }) refs[perk.Index]=key;
            names[perk.Index]=EnhancementText.Clean(reference.DisplayName)??"";
        }
        return (names,refs,mask);
    }

    private EnhancementPerkText? ReadPerkText(string key,string? name)
    {
        long now=Environment.TickCount64;
        if (_enhancementTexts.TryGetValue(key,out var ready) && now<ready.Refresh) return ready.Text;
        try
        {
            if (!Content.Ready) return null;
            var entry=Guid.TryParse(key,out var perkGuid) ? Content.Perks.Get(perkGuid) : Content.Perks.Get(key);
            if (entry==null) return null;
            string? title=EnhancementText.Clean(entry.DisplayNameIn(null))??name;
            string? description=null;
            try
            {
                var tag=entry.Get("description");
                uint id=tag.Type switch
                {
                    ContentValueType.Guid when tag.Guid!=Guid.Empty => BlockIds.Fnv(tag.Guid),
                    ContentValueType.Int when tag.Integer is >0 and <=uint.MaxValue => (uint)tag.Integer,
                    _ => 0,
                };
                if (id!=0) description=Content.TextIn(id,null);
            }
            catch (Exception error) when (PriceReadFailed(error) || error is NotSupportedException) { }
            var values=entry.TooltipValues().Take(6).Select(value=>value.LocaId!=0 && value.Label==null
                ? value with {Label=Content.TextIn(value.LocaId,null)} : value).ToArray();
            var readout=EnhancementText.Perk(title,description,values);
            if (readout!=null && (_enhancementTexts.Count<512 || _enhancementTexts.ContainsKey(key)))
                _enhancementTexts[key]=(readout,values.Any(value=>value.LocaId!=0 && value.Label==null) ? now+3000 : long.MaxValue);
            return readout;
        }
        catch (Exception error) when (PriceReadFailed(error) || error is NotSupportedException) { return null; }
    }

    private Dictionary<string,EnhancementPerkText> EnhancementNotes(IEnumerable<GearRow> rows)
    {
        // Reuse each effective perk once per session payload. Missing metadata leaves the existing qualitative name.
        var notes=new Dictionary<string,EnhancementPerkText>(StringComparer.Ordinal);
        var checkedRefs=new HashSet<string>(StringComparer.Ordinal);
        int textBudget=15000;
        foreach (var row in rows)
        {
            if (row.View.PerkRefs is not { } refs) continue;
            for (int index=0;index<refs.Length;index++)
            {
                if (refs[index] is not { } key || !checkedRefs.Add(key)) continue;
                if (notes.Count>=96 || checkedRefs.Count>128) return notes;
                if (ReadPerkText(key,row.View.Perks?.ElementAtOrDefault(index)) is not { } note) continue;
                int size=key.Length+note.Summary.Length+(note.Detail?.Length??0);
                if (size>textBudget) continue;
                notes.Add(key,note);
                textBudget-=size;
            }
        }
        return notes;
    }
}
