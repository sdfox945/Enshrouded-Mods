using Kiln;
using Kiln.Testing;

namespace EmbervaleHud;
public static class CombatChecks
{
    private static void Check(bool ok,string name)
    {
        if(!ok)throw new InvalidOperationException(name);
    }
    [KilnTest]
    public static void CombatPolicy()
    {
        var cfg=Config.All.OfType<ModConfig<AdditionalAccess>>().Single();
        Check(PersonalAuthority.Filter(ulong.MaxValue,cfg.Value)==0,"Protected fields default off");
        Check(PersonalAuthority.Filter(Demand.Combat,new(){NearbyEffects=true,TargetEffects=true})==0,"Effects alone grant no visibility");
        for(int bits=0;bits<64;bits++)
        {
            bool On(int n)=>(bits&(1<<n))!=0;
            ulong mask=(On(4)?Demand.Bit(Slot.Nearby):0)|(On(5)?Demand.Bit(Slot.Opponents):0);
            var result=PersonalAuthority.Relationship(On(0),On(1),On(2),On(3),mask);
            Check((result==Relation.NonHostile)==(!On(0)&&!On(1)&&On(3)&&On(4)),"Non-hostile gate");
            Check((result==Relation.Opponent)==(On(0)&&On(2)&&On(5)),"Hostile gate");
        }
        var message=new Annotations(3,7,[new(new EntityId(9921),Relation.Boss,true,false,0)]);
        var w=new NetWriter();
        message.Encode(w);
        Check(w.Length%4==0,"Native transport alignment");
        var r=new NetReader(w.WrittenSpan);
        Check(Annotations.Decode(ref r).Tags.Single()==message.Tags.Single(),"Tag identity");
        foreach(var malformed in new[]{message with {Tags=[message.Tags[0],message.Tags[0]]},
            message with {Tags=[message.Tags[0] with {Kind=Relation.Opponent}]},message with {Sequence=0}})
        {
            w=new NetWriter();malformed.Encode(w);var bad=new NetReader(w.WrittenSpan);
            try{Annotations.Decode(ref bad);throw new Exception("Invalid combat annotations accepted");}catch(InvalidDataException){}
        }
        Check(PlayerFeed.Outcome(true,true,false,false,false,false,false)=="Critical • Healing","Healing identity");
        Check(PlayerFeed.Outcome(false,false,true,false,false,false,false)=="Blocked","Block identity");
        Check(PlayerFeed.Outcome(false,false,false,false,true,false,false)=="Resisted","Resistance identity");
        Check(PlayerFeed.Outcome(false,false,false,false,false,false,false)=="Damage","No inferred crit");
        Check(!new CombatOptions(Persistence:851).Valid()&&!new CombatOptions(Rows:6).Valid(),"Cannot extend tracking");
        PlayerFeed.VerifyCombat();
    }
}
internal sealed partial class PlayerFeed
{
    internal static void VerifyCombat()
    {
        long now=System.Environment.TickCount64;
        var view=Presets.All[0].Design;
        view=view.At((int)Slot.Boss,view[(int)Slot.Boss].Position with {Hidden=false});
        var boss=new EntityId(9921);
        var result=new EnemyReading(boss,"Test boss",default,25,.4f,0,new float[8],Level:14,CurrentHealth:4,MaxHealth:10);
        var style=OverlayStyle.From(new ClientSettings());
        var label=EnemyDisplay.Make(result,style,detailed:false);
        var overlay=new OverlayView(7,boss,false,true,default,style,null,[label],5,now+850,default);
        var feed=new PlayerFeed((_,_)=>throw new Exception("unexpected send")){_view=view,_shown=true,_requested=Demand.Combat,
            Classic=()=>overlay,_session=Client.ClientWorldSession};
        var report=new Annotations(feed._session,7,[new(boss,Relation.Boss,true,false,0)]);
        feed.ReceiveTags(report);
        feed.CombatStep(Demand.Bit(Slot.Boss),now);
        if(feed.CombatRows(Slot.Boss,now).Single().Label!="On you • Test boss  Lv 14")throw new Exception("Matching authorized row missing");
        overlay=overlay with {Sequence=8,Overhead=[]};
        if(feed.CombatRows(Slot.Boss,now).Length!=0)throw new Exception("Stale sequence");
        feed.ReceiveTags(report with {Sequence=8});
        feed.CombatStep(Demand.Bit(Slot.Boss),now);
        if(feed.CombatRows(Slot.Boss,now).Length!=0)throw new Exception("Removed target continued");
        overlay=overlay with {Sequence=9,Overhead=[label]};
        feed.ReceiveTags(report with {Session=feed._session+1,Sequence=9});
        feed.CombatStep(Demand.Bit(Slot.Boss),now);
        if(feed.CombatRows(Slot.Boss,now).Length!=0)throw new Exception("Wrong world");
        feed.Reset();
    }
}
