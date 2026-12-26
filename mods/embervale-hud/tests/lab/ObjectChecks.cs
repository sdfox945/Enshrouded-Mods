using Kiln;
using Kiln.Testing;
using System.Numerics;

namespace EmbervaleHud;
public static class ObjectChecks
{
    private static void Expect(bool ok,string label)
    {
        if(!ok)throw new InvalidOperationException(label);
    }
    [KilnTest]
    public static void ObjectPolicy()
    {
        var cfg=Config.All.OfType<ModConfig<AdditionalAccess>>().Single();
        var page=new AccessWindow(cfg);
        Expect(PersonalAuthority.ObjectMask(cfg.Value)==0,"Default object permissions");
        try
        {
            page.Change("on-focuscrops");
            Expect(PersonalAuthority.ObjectMask(cfg.Value)==Demand.Bit(Slot.Crop),"Scoped crop permission");
        }
        finally{page.Change("off-focuscrops");}
        using var auth=new PersonalAuthority(cfg,_=>throw new Exception());
        var q=new FocusQuery(4,1,new EntityId(9903),Demand.Inspect);
        Expect(q.Valid&&auth.Inspect(new EntityId(1),q)==null,"Disabled access");
        Expect(!(q with {Hit=EntityId.None}).Valid&&!(q with {Hit=new EntityId(1)}).Valid&&
            !(q with {Mask=Demand.Bit(Slot.Storage)}).Valid&&!(q with {Mask=ulong.MaxValue}).Valid,"No player or storage query");
        WorldPosition origin=new(1,1,1);
        Expect(PersonalAuthority.Faces(origin,origin,Vector3.UnitZ,new(1,1,5)),"View target");
        Expect(!PersonalAuthority.Faces(origin,origin,Vector3.UnitZ,new(1,1,9)),"Out of range");
        Expect(!PersonalAuthority.Faces(origin,origin,Vector3.UnitX,new(1,1,5)),"Wrong direction");
        Expect(!PersonalAuthority.Faces(origin,origin,Vector3.UnitZ,new(1,1,0)),"Behind viewer");
        Expect(!PersonalAuthority.Faces(origin,origin,new(float.NaN,0,0),new(1,1,5)),"Invalid aim");
        var reply=new FocusReply(q.Session,q.Sequence,q.Hit,Slot.Crop,"Example",3,4);
        Expect(PlayerFeed.FocusMatches(reply,q.Hit,4,1,600,Demand.Inspect),"Fresh match");
        Expect(!PlayerFeed.FocusMatches(reply,q.Hit,4,2,0,Demand.Inspect)&&
            !PlayerFeed.FocusMatches(reply,new EntityId(9904),4,1,0,Demand.Inspect)&&
            !PlayerFeed.FocusMatches(reply,q.Hit,4,1,751,Demand.Inspect)&&
            !PlayerFeed.FocusMatches(reply,q.Hit,4,1,0,Demand.Bit(Slot.Survivor)),"Wrong viewer state");
        var data=new NetWriter();reply.Encode(data);
        var aligned=data.WrittenSpan.ToArray();
        Array.Resize(ref aligned,(aligned.Length+3)/4*4);
        var reader=new NetReader(aligned);
        Expect(FocusReply.Decode(ref reader)==reply&&reader.End,"Exact aligned focus value");
        InventorySlot Cell(int count)=>new(default,new ItemId(9402),count,EntityId.None,0,null,InventoryCategory.Generic,0,false,false,false,0);
        var chest=new InventoryContents(q.Hit,true,0,4,0,[],[Cell(100),Cell(0),Cell(3),Cell(0)]);
        var brief=PlayerFeed.StorageSummary(chest,"Forge",120);
        Expect(brief is {Label:"Forge",Value:"2 / 4 slots",Until:920},"Only aggregate counts");
        Expect(PlayerFeed.StorageSummary(chest with {SetupFlags=1},"private",0)==null,"No player inventories");
        Expect(PlayerFeed.StorageSummary(chest with {GenericSlots=30},"incomplete",0)==null,"No truncated inventory");
    }
}
