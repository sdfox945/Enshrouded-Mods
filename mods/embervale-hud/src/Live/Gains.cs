using Kiln;
namespace EmbervaleHud;

internal sealed record GainRequest(uint Session,uint Sequence):INetMessage<GainRequest>
{
    public void Encode(NetWriter w)=>w.UInt32(Session).UInt32(Sequence);
    public static GainRequest Decode(ref NetReader r)
    {
        var q=new GainRequest(r.UInt32(),r.UInt32());
        return r.End&&q.Sequence!=0?q:throw new InvalidDataException();
    }
}
internal readonly record struct Gain(uint Item,int Amount,int Source);
internal sealed record GainBatch(uint Session,uint Sequence,bool Allowed,Gain[] Items):INetMessage<GainBatch>
{
    internal const int Limit=16;
    public void Encode(NetWriter w)
    {
        w.UInt32(Session).UInt32(Sequence).Int32(Allowed?Items.Length:-1);
        foreach(var x in Items)w.UInt32(x.Item).Int32(x.Amount).Int32(x.Source);
    }
    public static GainBatch Decode(ref NetReader r)
    {
        uint w=r.UInt32(),s=r.UInt32();int count=r.Int32();
        if(s==0||count is < -1 or >Limit)throw new InvalidDataException();
        var rows=count>0?new Gain[count]:Array.Empty<Gain>();
        for(int i=0;i<rows.Length;i++)
        {
            rows[i]=new(r.UInt32(),r.Int32(),r.Int32());
            if(rows[i].Item==0||rows[i].Amount<=0)throw new InvalidDataException();
            for(int j=0;j<i;j++)if(rows[i].Item==rows[j].Item&&rows[i].Source==rows[j].Source)
                throw new InvalidDataException();
        }
        if(!r.End)throw new InvalidDataException();
        return new(w,s,count>=0,rows);
    }
}
internal sealed class PendingGains
{
    private readonly List<Gain> _items=[];
    internal long Until,Next;
    internal uint Session;
    internal void Push(Gain item)
    {
        if(item.Amount<=0||item.Item==0)return;
        for(int i=0;i<_items.Count;i++)
            if(_items[i].Item==item.Item&&_items[i].Source==item.Source)
            {
                item=item with {Amount=(int)Math.Min(int.MaxValue,(long)item.Amount+_items[i].Amount)};
                _items.RemoveAt(i);break;
            }
        if(_items.Count==GainBatch.Limit)_items.RemoveAt(0);
        _items.Add(item);
    }
    internal void Clear(){Until=0;_items.Clear();}
    internal Gain[] Take()
    {
        var rows=_items.ToArray();_items.Clear();return rows;
    }
}
internal sealed partial class PersonalAuthority
{
    internal GainBatch? Poll(EntityId player,GainRequest q)
    {
        if(!player.IsPlayer||player.IsNone||q.Sequence==0||Lifecycle.Phase!=ServerPhase.Running)return null;
        if(!_people.TryGetValue(player,out var viewer))_people.Add(player,viewer=new());
        long now=Environment.TickCount64;
        var gains=viewer.Gains;
        if(now<gains.Next)return null;
        gains.Next=now+300;
        if(!settings.Value.Receipts||!Capabilities.Is("items.received"))
        {
            gains.Clear();Review(now);
            return new(q.Session,q.Sequence,false,[]);
        }
        if(_receipts==null){_receipts=Events.On<ItemsReceivedEvent>(Receive);monitor(true);}
        if(gains.Until<=now||gains.Session!=q.Session)gains.Clear();
        gains.Until=now+1900;gains.Session=q.Session;
        return new(q.Session,q.Sequence,true,gains.Take());
    }
}
internal sealed record GainStyle(int Seconds=5,int Limit=4,bool Up=true,bool OnlyWorld=false,bool Motion=true,bool Totals=false)
{
    internal static readonly GainStyle Default=new();
    internal bool Valid()=>Seconds is >=2 and <=12&&Limit is >=1 and <=5;
}
internal sealed class GainList
{
    private readonly List<Readout> _live=[];
    internal void Clear()=>_live.Clear();
    internal Readout[] Append(Gain[] items,GainStyle prefs,long now,Func<uint,string> display,Func<uint,long?>? total=null)
    {
        for(int i=_live.Count-1;i>=0;i--)if(_live[i].Until<=now)_live.RemoveAt(i);
        foreach(var item in items)
        {
            if(prefs.OnlyWorld&&item.Source!=(int)ReceivedKind.World)continue;
            long count=item.Amount;
            for(int i=0;i<_live.Count;i++)if(_live[i].Item==item.Item)
            {
                count+=_live[i].Amount;_live.RemoveAt(i);break;
            }
            string suffix=prefs.Totals&&total?.Invoke(item.Item) is {} number?$"  ({number:N0})":"";
            string label=display(item.Item),amount=$"+{count:N0}"+suffix;
            _live.Insert(0,new Readout(label,amount,Until:now+prefs.Seconds*1000)
                {Item=item.Item,Amount=count,Born=now,Compact=amount+" "+label});
            if(_live.Count>prefs.Limit)_live.RemoveAt(_live.Count-1);
        }
        return _live.ToArray();
    }
}
internal sealed partial class PlayerFeed
{
    internal Func<bool>? SupportsGains;
    internal Action<GainRequest,EntityId>? AskGains;
    private readonly GainList _gains=new();
    private volatile Readout[] _gainRows=[];
    private volatile bool _lootOpen;
    private uint _poll,_gainSession;
    private EntityId _recipient;
    private long _nextGain,_gainSent;
    internal void Loot(bool open)=>_lootOpen=open;
    internal Readout[] Gains(long now)=>_shown&&_gainSession==Client.ClientWorldSession&&
        _recipient==Client.LocalPlayer&&now-_gainSent<=2200?_gainRows:[];
    private void ResetGains()
    {
        _gains.Clear();_gainRows=[];_gainSession=_poll=0;_recipient=default;_nextGain=_gainSent=0;
    }
    private void PollGains(EntityId who,uint world,long now)
    {
        if(_recipient!=who||_gainSession!=world){ResetGains();_recipient=who;_gainSession=world;}
        if(now<_nextGain||who.IsNone||AskGains==null)return;
        _nextGain=now+550;_gainSent=now;_poll=Next();
        AskGains(new(world,_poll),who);
    }
    internal void GotGains(GainBatch r)
    {
        lock(_lock)
        {
            long now=Environment.TickCount64;
            if(_view==null||_poll==0||_poll!=r.Sequence||_gainSession!=r.Session||now-_gainSent>1400||
                !_eligible.Has(Slot.Receipts))return;
            _poll=0;
            if(!r.Allowed){_gainRows=[];_gains.Clear();_nextGain=now+10000;return;}
            if(r.Items.Length==0)return;
            var opts=_view[(int)Slot.Receipts].Gains??GainStyle.Default;
            _gainRows=_gains.Append(r.Items,opts,now,static id=>new PlayerItem(id).DisplayName,CountOwn);
        }
    }
    private long? CountOwn(uint item)
    {
        try
        {
            if(ClientItems.ReadsAvailable&&ClientItems.Read(_recipient) is {Initialized:true,IsPlayer:true} data&&data.Entity==_recipient)
            {
                long n=0;
                foreach(var row in data.Slots)if(!row.IsEmpty&&row.Item.Value==item&&row.Category==InventoryCategory.Generic)n+=row.Count;
                return n;
            }
        }
        catch(Exception e) when(e is KilnUnavailableException or InvalidOperationException){}
        return null;
    }
}
