using Kiln;
using Kiln.Testing;
namespace EmbervaleHud;

public static class PersonalChecks
{
    static void Check(bool ok,string label)
    {
        if(!ok)throw new InvalidOperationException(label);
    }
    [KilnTest]
    public static void PersonalPolicy()
    {
        var cfg=Config.All.OfType<ModConfig<AdditionalAccess>>().Single();
        Check(PersonalAuthority.Filter(ulong.MaxValue,cfg.Value)==0,"Fresh defaults must deny protected data");
        var page=new AccessWindow(cfg);
        Check(!ServerSettingsPage.MayEdit(EntityId.None),"No anonymous admin");
        Check(PersonalAuthority.Filter(ulong.MaxValue,new(){Equipment=true})==Demand.Gear,"Gear isolation");
        Check(PersonalAuthority.Filter(ulong.MaxValue,new(){Progression=true})==Demand.Bit(Slot.Points),"Progression isolation");
        Check(PersonalAuthority.Filter(ulong.MaxValue,new(){Receipts=true})==Demand.Bit(Slot.Receipts),"Receipt isolation");
        using var server=new PersonalAuthority(cfg,_=>throw new Exception("Unexpected receipt observer"));
        var req=new OwnRequest(4,2,Demand.Personal);
        Check(server.Read(EntityId.None,req)==null,"Anonymous request");
        Check(server.Read(new EntityId(99999),req)==null,"Nonplayer request");
        try
        {
            page.Change("on-personalequipment");
            Check(cfg.Value.Equipment&&!cfg.Value.Receipts&&!cfg.Value.Progression,"Only specified permission changed");
            page.Change("on-personalequipment");
            Check(cfg.Value.Equipment,"Idempotent desired state");
            page.Change("on-invented");
            Check(!cfg.Value.Receipts&&!cfg.Value.Progression,"Unknown action");
        }
        finally{page.Change("off-personalequipment");}
        Check(PersonalAuthority.Filter(ulong.MaxValue,cfg.Value)==0,"Restore all permissions");
        var writer=new NetWriter();
        req.Encode(writer);
        Check(writer.Length==16,"Only world, sequence and demand bits are client controlled");
        var reader=new NetReader(writer.WrittenSpan);
        Check(OwnRequest.Decode(ref reader)==req,"Own request round trip");
        foreach(var bad in new[]{req with {Fields=ulong.MaxValue},req with {Sequence=0},req with {Fields=Demand.Bit(Slot.Health)}})
        {
            var w=new NetWriter();bad.Encode(w);
            var read=new NetReader(w.WrittenSpan);
            try{OwnRequest.Decode(ref read);throw new Exception("Malformed request accepted");}catch(InvalidDataException){}
        }
        var reply=new OwnReply(4,2,Demand.Gear,[new(Slot.Held,93,44,70)]);
        writer=new();reply.Encode(writer);reader=new(writer.WrittenSpan);
        Check(OwnReply.Decode(ref reader).Rows.Single()==reply.Rows[0],"Bounded response");
        Check(PlayerFeed.Accept(reply,4,2,Demand.Gear,8),"Fresh reply");
        Check(!PlayerFeed.Accept(reply,4,2,0,8)&&!PlayerFeed.Accept(reply,5,2,Demand.Gear,8)
            &&!PlayerFeed.Accept(reply,4,3,Demand.Gear,8)&&!PlayerFeed.Accept(reply,4,2,Demand.Gear,1500),"Policy, world, order and deadline");
        var repeated=reply with {Rows=[reply.Rows[0],reply.Rows[0]]};
        writer=new();repeated.Encode(writer);reader=new(writer.WrittenSpan);
        try{OwnReply.Decode(ref reader);throw new Exception("Duplicate field accepted");}catch(InvalidDataException){}
    }
    [KilnTest]
    public static void PersonalValues()
    {
        InventorySlot Cell(uint id,int count,InventoryCategory category=InventoryCategory.Generic)=>
            new(default,new ItemId(id),count,EntityId.None,0,null,category,0,false,false,false,0);
        var cells=Enumerable.Range(0,55).Select(i=>i<46?Cell(901,1):Cell(0,0)).Append(Cell(902,2,InventoryCategory.Virtual)).ToArray();
        var bag=new InventoryContents(new EntityId(1),true,1,55,0,[],cells);
        var slots=InventoryReadings.Capacity(bag);
        Check(slots!=null&&slots.Value=="46 / 55   •   9 free","Expanded backpack capacity");
        Check(slots!.Warn(20)&&!slots.Warn(10),"Remaining capacity warnings");
        Check(InventoryReadings.Capacity(bag with {GenericSlots=95})==null&&InventoryReadings.Capacity(null)==null,"Incomplete and missing data");
        Check(InventoryReadings.Selection(default,bag,"Arrows")==null,"No selected item");
        Check(Readout.Meter("Stamina",0,450)!.Warn(15)&&!Readout.Meter("Stamina",100,450)!.Warn(15),"Current maximum used");
        Check(Readout.Meter("Mana",50,null)!.Fraction<0&&Readout.Meter("HP",null,100)==null,"No invented maxima");
        var reading=Readout.Meter("Health",60,100)!;
        Check(reading.Format(MeterText.Current)=="60"&&reading.Format(MeterText.Maximum)=="100"&&
            reading.Format(MeterText.Percent).Contains("60")&&reading.Format(MeterText.Both)=="60 / 100","Meter text choices");
        Check(Readout.Meter("Mana",10,null)!.Format(MeterText.Percent)=="—","Never infer percentage");
        foreach(var id in Enum.GetValues<Slot>())Check((int)id<Element.Count,"Unknown slot");
        Check(Demand.Expand(Demand.Bit(Slot.Health))==Demand.Bit(Slot.Health),"Local reads require no authority");
        Check((Demand.Expand(Demand.Bit(Slot.Resources))&Demand.Personal)==0,"Resources isolated");
        var d=Presets.All[0].Design;
        Check(!d.Live,"Classic default");
        foreach(var mode in Enum.GetValues<Presentation>())
            Check(d.Set(2,d[2] with {Mode=mode,Warning=15}).Valid(),"Style bounds");
        Check(!d.Set(2,d[2] with {Warning=101}).Valid()&&!d.Set(2,d[2] with {Mode=(Presentation)90}).Valid(),"Malformed settings");
    }
}
