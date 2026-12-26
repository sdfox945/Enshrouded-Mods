using Kiln;

namespace EmbervaleHud;

// This channel has no target, container or world coordinates. Only the sender's own data is addressable.
public sealed class AdditionalAccess
{
    [ConfigKey("personalFrame"),Comment("Return only the sender’s custom character name and experience to that same player.")]
    public bool Frame {get;set;}
    [ConfigKey("personalEquipment"),Comment("Allow a player to request their own equipped durability.")]
    public bool Equipment {get;set;}
    [ConfigKey("personalProgression"),Comment("Return the requesting character's own available skill points.")]
    public bool Progression {get;set;}
    [ConfigKey("personalReceipts"),Comment("Send only the requesting player’s own recent item gains during a short HUD subscription.")]
    public bool Receipts {get;set;}
    [ConfigKey("personalEffects"),Comment("Send only the requesting player's active self effects and remaining times.")]
    public bool Effects {get;set;}
    [ConfigKey("combatPanels"),Comment("Target and boss panels for enemies already visible in Classic.")]
    public bool Combat {get;set;}
    [ConfigKey("combatEffects"),Comment("One active effect on an eligible visible enemy. Requires target or boss access.")]
    public bool TargetEffects {get;set;}
    [ConfigKey("nearbyFrames"),Comment("Non-hostile frames require existing nearby health access and visibility.")]
    public bool Nearby {get;set;}
    [ConfigKey("nearbyEffects"),Comment("Allow a representative effect in authorized nearby frames.")]
    public bool NearbyEffects {get;set;}
    [ConfigKey("opponentFrames"),Comment("Opponents only while authorized, hostile and in Classic. PvP permission required.")]
    public bool Opponents {get;set;}
    [ConfigKey("focusCrops"),Comment("Growth stage at an aimed planted crop within an authorized base.")] public bool Crops {get;set;}
    [ConfigKey("focusAnimals"),Comment("State of an aimed farm animal or pet within an authorized base.")] public bool Animals {get;set;}
    [ConfigKey("focusSurvivors"),Comment("Name of an aimed unlocked survivor in an authorized base.")] public bool Survivors {get;set;}
    [ConfigKey("focusHarvest"),Comment("Read only the focused harvest target type, never the quantity.")] public bool Harvest {get;set;}
    [ConfigKey("focusTaming"),Comment("Read only the visible wild animal's confirmed taming steps. Requires Classic wildlife and crosshair access.")] public bool Taming {get;set;}
}
internal sealed class AccessWindow(ModConfig<AdditionalAccess> settings)
{
    private static readonly (string Key,string Label)[] Fields=[
        ("personalEquipment","Own equipment durability"),("personalProgression","Own skill points"),
        ("personalReceipts","Own received items"),("personalEffects","Own status and food timers"),
        ("combatPanels","Visible target and boss"),("combatEffects","Enemy status effect"),
        ("nearbyFrames","Nearby non-hostile frames"),("nearbyEffects","Nearby status effect"),
        ("opponentFrames","Visible PvP opponents"),
        ("focusCrops","Aimed crop stages"),("focusAnimals","Aimed animal status"),("focusSurvivors","Aimed survivors"),("focusHarvest","Aimed harvestables"),("focusTaming","Aimed taming steps"),("personalFrame","Own character name and XP")
    ];
    internal ServerWindow Window=>new()
    {
        Id="embervale-hud-access",Title="Embervale HUD • Additional access",
        Visible=viewer=>ServerSettingsPage.MayEdit(viewer.Player),
        Page=_=>Page(),
        Submit=request=>ValueTask.FromResult(ServerSettingsPage.MayEdit(request.Viewer.Player)?
            Change(request.Button):ServerUiReply.Refuse("Server administrators only."))
    };
    private ServerPage Page()
    {
        List<ServerRow> rows=[new ServerTextRow{Id="access-info",Text="Optional. These readings are sent only to the requesting player."}];
        foreach(var (key,label) in Fields)
        {
            bool enabled=settings.Get(key) is true;
            rows.Add(new ServerButtonRow{Id=(enabled?"off-":"on-")+key.ToLowerInvariant(),Label=label+(enabled?" • On (turn off)":" • Off (turn on)")});
            rows.Add(new ServerTextRow{Id="help-"+key.ToLowerInvariant(),Text=settings.Entries.First(e=>e.Path==key).Comment??"",Style=ServerTextStyle.Muted});
        }
        return new(rows);
    }
    internal ServerUiReply Change(string id)
    {
        foreach(var (key,label) in Fields)
        {
            string suffix=key.ToLowerInvariant();
            if(id!="on-"+suffix&&id!="off-"+suffix)continue;
            bool enable=id=="on-"+suffix;
            return settings.TrySet(key,enable,out var error)?ServerUiReply.Done(label+(enable?" enabled":" disabled")):ServerUiReply.Refuse(error);
        }
        return ServerUiReply.Refuse("Unknown option.");
    }
}
internal sealed record OwnRequest(uint Session,uint Sequence,ulong Fields):INetMessage<OwnRequest>
{
    public void Encode(NetWriter w)=>w.UInt32(Session).UInt32(Sequence).UInt64(Fields);
    public static OwnRequest Decode(ref NetReader r)
    {
        var request=new OwnRequest(r.UInt32(),r.UInt32(),r.UInt64());
        if(!r.End||!request.Valid)throw new InvalidDataException("Invalid HUD demand.");
        return request;
    }
    internal bool Valid=>Sequence!=0 && (Fields&~Demand.Personal)==0;
}
internal readonly record struct OwnRow(Slot Field,uint Item,int Current,int Maximum);
internal sealed record OwnReply(uint Session,uint Sequence,ulong Allowed,OwnRow[] Rows,EffectSample[]? Effects=null):INetMessage<OwnReply>
{
    internal const int Limit=12;
    public void Encode(NetWriter w)
    {
        w.UInt32(Session).UInt32(Sequence).UInt64(Allowed).Byte((byte)Rows.Length);
        foreach(var row in Rows)w.Byte((byte)row.Field).UInt32(row.Item).Int32(row.Current).Int32(row.Maximum);
        w.Byte((byte)(Effects?.Length??0));if(Effects!=null)foreach(var effect in Effects)effect.Encode(w);
    }
    public static OwnReply Decode(ref NetReader r)
    {
        uint session=r.UInt32(),seq=r.UInt32();
        ulong allowed=r.UInt64(),seen=0;
        int n=r.Byte();
        if(n>Limit||seq==0||(allowed&~Demand.Personal)!=0)throw new InvalidDataException("Invalid self response.");
        var rows=new OwnRow[n];
        for(int i=0;i<n;i++)
        {
            var id=(Slot)r.Byte();
            if((int)id>=Element.Count||!allowed.Has(id)||seen.Has(id))throw new InvalidDataException("Unexpected field.");
            seen|=Demand.Bit(id);
            rows[i]=new(id,r.UInt32(),r.Int32(),r.Int32());
        }
        int amount=r.Byte();
        if(amount>40)throw new InvalidDataException("Too many effects.");
        var effects=new EffectSample[amount];
        for(int i=0;i<amount;i++)effects[i]=EffectSample.Decode(ref r,allowed);
        // Kiln game transport aligns the payload to 32 bits. A local codec may be unpadded.
        int expected=(4-r.Position%4)%4;
        var padding=r.Rest();
        if(!padding.IsEmpty&&(padding.Length!=expected||padding.IndexOfAnyExcept((byte)0)>=0))
            throw new InvalidDataException("Unexpected trailing self data.");
        return new(session,seq,allowed,rows,effects);
    }
}

internal sealed partial class PersonalAuthority(ModConfig<AdditionalAccess> settings,Action<bool> monitor):IDisposable
{
    private sealed class Viewer
    {
        internal long NextIdentity,Next,Expires,CombatUntil,NextFocus;
        internal uint Session;
        internal ulong Combat;
        internal OwnRow? Last;
        internal readonly PendingGains Gains=new();
    }
    private readonly Dictionary<EntityId,Viewer> _people=[];
    private EventSubscription? _receipts;
    private long _review;
    private static readonly EquipmentSlot[] Wear=[
        EquipmentSlot.RangedWeapon,EquipmentSlot.Shield,EquipmentSlot.ArmourHead,EquipmentSlot.ArmourUpperBody,
        EquipmentSlot.ArmourArms,EquipmentSlot.ArmourLowerBody,EquipmentSlot.ArmourFeet
    ];
    internal static ulong Filter(ulong requested,AdditionalAccess access)=>requested&
        ((access.Combat?Demand.Range(Slot.Target,Slot.Boss):0)|(access.Nearby?Demand.Bit(Slot.Nearby):0)|
        (access.Opponents?Demand.Bit(Slot.Opponents):0)|(access.Effects?Demand.Effects:0)|(access.Equipment?Demand.Gear:0)|(access.Progression?Demand.Bit(Slot.Points):0)|(access.Receipts?Demand.Bit(Slot.Receipts):0));
    internal OwnReply? Read(EntityId player,OwnRequest query)
    {
        if(player.IsNone||!player.IsPlayer||!query.Valid||Lifecycle.Phase!=ServerPhase.Running)return null;
        long now=Environment.TickCount64;
        if(!_people.TryGetValue(player,out var viewer))
        {
            if(query.Fields==0)return null;
            _people.Add(player,viewer=new());
        }
        if(query.Fields==0){viewer.Combat=0;viewer.Expires=0;viewer.Last=null;Review(now);return null;}
        if(now<viewer.Next)return null;
        viewer.Next=now+500;
        ulong allowed=Filter(query.Fields,settings.Value);
        viewer.Session=query.Session;
        viewer.Combat=allowed&Demand.Combat;
        viewer.CombatUntil=now+1750;
        List<OwnRow> fields=[];
        if(allowed.Has(Slot.Points))
        {
            try
            {
                if(Progression.Available && Progression.Get(player) is {HasPoints:true,HasSkills:true} stats && stats.Entity==player)
                    fields.Add(new(Slot.Points,0,stats.SkillPoints,0));
            }
            catch(KilnUnavailableException){}
        }
        if((allowed&Demand.Gear)!=0&&Items.GearReadAvailable)
        {
            for(int i=(int)Slot.Held;i<=(int)Slot.Feet;i++)
            {
                var id=(Slot)i;
                if(!allowed.Has(id))continue;
                try
                {
                    var item=id==Slot.Held?Items.Held(player):Items.Equipped(player,Wear[i-(int)Slot.Ranged]);
                    if(!item.IsNone&&Items.GearOf(item) is {Durability:int left,DurabilityMax:int max} gear&&max>0&&left>=0)
                        fields.Add(new(id,gear.Type.Value,left,max));
                }
                catch(KilnUnavailableException){break;}
            }
        }
        if(allowed.Has(Slot.Receipts))
        {
            if(_receipts==null&&Capabilities.Is("items.received"))
            {
                _receipts=Events.On<ItemsReceivedEvent>(Receive);
                monitor(true);
            }
            if(now<viewer.Expires&&viewer.Last is {} item)fields.Add(item);
            viewer.Last=null;
            viewer.Expires=now+2200;
        }
        else {viewer.Expires=0;viewer.Last=null;Review(now);}
        return new(query.Session,query.Sequence,allowed,fields.ToArray(),EffectSample.Read(player,allowed));
    }
    private void Receive(ItemsReceivedEvent e)
    {
        if(!settings.Value.Receipts||!_people.TryGetValue(e.Player,out var viewer)||e.Count<=0)return;
        long now=Environment.TickCount64;
        if(viewer.Gains.Until>now)viewer.Gains.Push(new(e.Item.Value,e.Count,(int)e.Kind));
        if(viewer.Expires<=now)return;
        viewer.Last=new(Slot.Receipts,e.Item.Value,e.Count,(int)e.Kind);
    }
    internal void Monitor(in TickInfo tick)
    {
        long now=Environment.TickCount64;
        if(now<_review)return;
        _review=now+250;
        Review(now);
    }
    private void Review(long now)
    {
        if(_receipts==null)return;
        if(settings.Value.Receipts)
            foreach(var p in _people.Values)if(p.Expires>now||p.Gains.Until>now)return;
        foreach(var p in _people.Values){p.Gains.Clear();p.Last=null;}
        _receipts.Dispose();_receipts=null;
        monitor(false);
    }
    internal void Forget(EntityId id){_people.Remove(id);Review(Environment.TickCount64);}
    public void Dispose(){_people.Clear();Review(Environment.TickCount64);}
}
