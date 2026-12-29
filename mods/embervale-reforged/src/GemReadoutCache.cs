namespace EmbervaleReforged;

// Refresh definitions on the client step. Level and target changes use the same definition.
internal sealed class GemReadoutCache
{
    internal readonly record struct Ticket(uint Item,long Generation,long Sequence);
    private readonly record struct Entry(long Next,long Sequence,GemResolution? Value);
    private readonly object _gate=new();
    private readonly Dictionary<uint,Entry> _entries=[];
    private (uint World,string? Language) _context;
    private long _generation,_sequence;

    public (GemReadout? Value,Ticket? Refresh) Get(uint item,uint world,string? language,long now)
    {
        lock (_gate)
        {
            if (_context!=(world,language))
            {
                _context=(world,language);
                _entries.Clear();
                _generation++;
            }
            _entries.TryGetValue(item,out var entry);
            if (now<entry.Next) return (entry.Value?.Readout,null);
            if (_entries.Count>=96 && !_entries.ContainsKey(item)) _entries.Clear();
            long sequence=++_sequence;
            _entries[item]=new(now+1600,sequence,entry.Value);
            return (entry.Value?.Readout,new Ticket(item,_generation,sequence));
        }
    }

    public bool Complete(Ticket ticket,GemResolution resolution,long now)
    {
        lock (_gate)
        {
            if (ticket.Generation!=_generation || !_entries.TryGetValue(ticket.Item,out var entry) ||
                ticket.Sequence!=entry.Sequence) return false;
            bool changed=entry.Value==null || (entry.Value.Identity,entry.Value.Source,entry.Value.RejectedText)!=
                (resolution.Identity,resolution.Source,resolution.RejectedText);
            _entries[ticket.Item]=new(now+resolution.RetryMs,ticket.Sequence,resolution);
            return changed;
        }
    }
}
