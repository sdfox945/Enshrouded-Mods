using Kiln;
using System.Text;
namespace EmbervaleHud;

// Separate opt-in channel so v2 inspection and v4 self peers keep their exact codecs.
internal sealed record FrameQuery(uint World,uint Sequence,uint Fields):INetMessage<FrameQuery>
{
    internal bool Valid=>Sequence!=0&&Fields is >=1 and <=3;
    public void Encode(NetWriter w)=>w.UInt32(World).UInt32(Sequence).UInt32(Fields);
    public static FrameQuery Decode(ref NetReader r)
    {
        var q=new FrameQuery(r.UInt32(),r.UInt32(),r.UInt32());
        return r.End&&q.Valid?q:throw new InvalidDataException();
    }
}
internal sealed record FrameReply(uint World,uint Sequence,string Name,int XP,int Need,bool Cap):INetMessage<FrameReply>
{
    public void Encode(NetWriter w)=>w.UInt32(World).UInt32(Sequence).Int32(XP).Int32(Need).Int32(Cap?1:0).String(Name);
    public static FrameReply Decode(ref NetReader r)
    {
        var w=r.UInt32();var s=r.UInt32();int xp=r.Int32(),need=r.Int32(),cap=r.Int32();
        var label=r.String(256);
        int pad=(4-r.Position%4)%4;
        var tail=r.Rest();
        if(s==0||xp<0||need<0||cap is <0 or >1||!tail.IsEmpty&&(tail.Length!=pad||tail.IndexOfAnyExcept((byte)0)>=0)||
           label.Any(c=>char.IsControl(c)||c is >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069'))
            throw new InvalidDataException();
        return new(w,s,label,xp,need,cap!=0);
    }
}
internal sealed partial class PersonalAuthority
{
    internal FrameReply? Identify(EntityId player,FrameQuery q)
    {
        if(!q.Valid||player.IsNone||!player.IsPlayer||Lifecycle.Phase!=ServerPhase.Running)return null;
        if(!_people.TryGetValue(player,out var viewer))_people.Add(player,viewer=new());
        long now=Environment.TickCount64;
        if(now<viewer.NextIdentity)return null;
        viewer.NextIdentity=now+1200;
        string label="";int xp=0,need=0;bool cap=false;
        if(settings.Value.Frame)
        {
            try
            {
                if((q.Fields&1)!=0&&Capabilities.Is("players.character_name"))label=Players.CharacterName(player)??"";
                if((q.Fields&2)!=0&&Progression.Available&&Progression.Get(player) is {HasLevel:true} stats&&stats.Entity==player)
                {
                    cap=stats.LevelCap>0&&stats.Level>=stats.LevelCap;
                    if(stats.Experience<=int.MaxValue&&stats.ExperienceNeeded is >0 and <=int.MaxValue)
                    {xp=(int)stats.Experience;need=(int)stats.ExperienceNeeded;}
                }
            }
            catch(Exception ex) when(ex is KilnUnavailableException or InvalidOperationException){}
        }
        return new(q.World,q.Sequence,label,xp,need,cap);
    }
}
internal sealed partial class PlayerFeed
{
    internal Action<FrameQuery,EntityId>? AskFrame;
    private long _nextIdentity,_asked;
    private uint _identitySequence,_wantedIdentity;
    private volatile Readout? _name,_xp;
    internal volatile bool InCombat;
    internal Readout? Identity(long now)=>_name is {} n&&n.Until>now?n:null;
    internal void FrameResult(FrameReply response)
    {
        lock(_lock)
        {
            long now=Environment.TickCount64;
            if(!_shown||_view==null||_identitySequence==0||response.World!=_session||response.Sequence!=_identitySequence||now-_asked>1600)return;
            _identitySequence=0;
            _name=(_wantedIdentity&1)!=0&&!string.IsNullOrWhiteSpace(response.Name)?new("Name",response.Name,Until:now+5600):null;
            _xp=(_wantedIdentity&2)==0?null:response.Cap?new("Experience","MAX",1,Until:now+5600):
                response.Need>0?Readout.Meter("Experience",response.XP,response.Need)! with {Until=now+5600}:null;
            if(_name==null&&_xp==null)_nextIdentity=now+12000;
        }
    }
    private void ClearFrame()
    {
        _nextIdentity=_asked=0;_identitySequence=_wantedIdentity=0;_name=_xp=null;InCombat=false;
    }
    private void RequestIdentity(ulong active,ulong providers,long now)
    {
        uint flags=(active.Has(Slot.Resources)&&(_view!.Resources.Frame??FrameStyle.Default).Name?1u:0)|
            (providers.Has(Slot.Experience)?2u:0);
        if(flags!=_wantedIdentity){ClearFrame();_wantedIdentity=flags;}
        if(flags==0||now<_nextIdentity||AskFrame==null)return;
        _nextIdentity=now+3500;_asked=now;_identitySequence=Next();
        AskFrame(new(_session,_identitySequence,flags),_player);
    }
}
