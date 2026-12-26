using Kiln;
using System.Numerics;
using System.Text;

namespace EmbervaleHud;

internal sealed record FocusQuery(uint Session,uint Sequence,EntityId Hit,ulong Mask):INetMessage<FocusQuery>
{
    internal bool Valid=>Sequence!=0&&!Hit.IsNone&&!Hit.IsPlayer&&Mask!=0&&(Mask&~Demand.Inspect)==0;
    public void Encode(NetWriter w)=>w.UInt32(Session).UInt32(Sequence).Entity(Hit).UInt64(Mask);
    public static FocusQuery Decode(ref NetReader r)
    {
        var query=new FocusQuery(r.UInt32(),r.UInt32(),r.Entity(),r.UInt64());
        if(!r.End||!query.Valid)throw new InvalidDataException();
        return query;
    }
}
internal sealed record FocusReply(uint Session,uint Sequence,EntityId Hit,Slot Kind,string Label,int Detail,int Total):INetMessage<FocusReply>
{
    public void Encode(NetWriter w)=>w.UInt32(Session).UInt32(Sequence).Entity(Hit).Int32((int)Kind).Int32(Detail).Int32(Total).String(Label);
    public static FocusReply Decode(ref NetReader r)
    {
        uint session=r.UInt32(),sequence=r.UInt32();
        var hit=r.Entity();var kind=(Slot)r.Int32();
        int detail=r.Int32(),total=r.Int32();
        var value=new FocusReply(session,sequence,hit,kind,r.String(192),detail,total);
        int pad=(4-r.Position%4)%4;
        var tail=r.Rest();
        if(!tail.IsEmpty&&(tail.Length!=pad||tail.IndexOfAnyExcept((byte)0)>=0))throw new InvalidDataException();
        if(value.Kind is <Slot.Crop or >Slot.Taming || value.Sequence==0 || value.Hit.IsPlayer||value.Hit.IsNone||
            value.Label.Any(char.IsControl)||value.Detail<0||value.Total<0||(value.Kind is Slot.Crop or Slot.Taming)&&value.Detail>value.Total)
            throw new InvalidDataException();
        return value;
    }
}

internal sealed partial class PersonalAuthority
{
    internal static ulong ObjectMask(AdditionalAccess s)=>
        (s.Crops?Demand.Bit(Slot.Crop):0)|(s.Animals?Demand.Bit(Slot.Animal):0)|(s.Survivors?Demand.Bit(Slot.Survivor):0)|
        (s.Harvest?Demand.Bit(Slot.Harvest):0)|(s.Taming?Demand.Bit(Slot.Taming):0);
    internal Func<bool>? Wildlife;
    private static string Clean(string name)
    {
        // Keep the optional packet bounded even with multi-byte localized names.
        var b=new StringBuilder(48);int bytes=0;
        foreach(var rune in name.EnumerateRunes())
        {
            if(Rune.IsControl(rune))continue;
            if(b.Length>=48||bytes+rune.Utf8SequenceLength>77){b.Append('…');break;}
            b.Append(rune.ToString());bytes+=rune.Utf8SequenceLength;
        }
        return b.ToString();
    }
    internal static bool Faces(WorldPosition origin,WorldPosition camera,Vector3 direction,WorldPosition target)
    {
        if(!(origin.DistanceTo(target)<=6) || !(origin.DistanceTo(camera)<=12))return false;
        Vector3 ray=new((float)(target.X-camera.X),(float)(target.Y+.5-camera.Y),(float)(target.Z-camera.Z));
        if(direction.LengthSquared() is not (>=.99f and <=1.01f))return false;
        float forward=Vector3.Dot(ray,direction);
        return forward>0 && (ray-forward*direction).LengthSquared()<=1.44f;
    }

    internal FocusReply? Inspect(EntityId player,FocusQuery q)
    {
        if(!player.IsPlayer||!q.Valid||Lifecycle.Phase!=ServerPhase.Running)return null;
        ulong mask=q.Mask&ObjectMask(settings.Value);
        if(mask==0)return null;
        if(!_people.TryGetValue(player,out var viewer))_people.Add(player,viewer=new());
        long now=System.Environment.TickCount64;
        if(now<viewer.NextFocus)return null;
        viewer.NextFocus=now+350;
        try
        {
            if(!Capabilities.Is("queries.doors")||!Capabilities.Is("players.aim")||!Capabilities.Is("kiln.world")||!Capabilities.Is("queries.line_of_sight")||
               !Bases.MayBuildAvailable||!BaseMembers.Available||!Players.Available||Players.Find(player) is not { State:PlayerState.InGame } actor||
               PlayerStates.AimOf(player) is not {} aim||
               !actor.PermissionsKnown||!World.TryGetPosition(player,out var origin)||!World.TryGetPosition(q.Hit,out var target)||
               !Faces(origin,aim.Origin,aim.Direction,target))return null;
            // Keep MayBuild, the role check and membership check conjunctive. Stations references Kiln.Blocks.
            var baseInfo=Bases.At(target);
            if(baseInfo==null)
            {
                mask&=Demand.Bit(Slot.Harvest)|Demand.Bit(Slot.Taming);
                if(mask==0 || !actor.Can(PlayerPermissions.EditWorld))return null;
            }
            else if(!actor.Can(PlayerPermissions.EditBase)||!Bases.MayBuild(actor,baseInfo).Allowed||
               BaseMembers.Of(baseInfo) is {} members&&!members.Has(actor.SteamId))return null;
            if(Queries.LineOfSightBetween(aim.Origin,target with {Y=target.Y+.5},LineOfSight.Doors) is not {Ok:true,Visible:true}||
               Queries.VoxelLineOfSight(player,q.Hit,new VoxelSightOptions{SeeDoors=true,FromOffset=new(0,1.55,0),ToOffset=new(0,.5,0)}) is not {Ok:true,Visible:true})
                return null;
            if(mask.Has(Slot.Harvest)&&Capabilities.Is(Harvesting.Capability)&&Harvesting.TargetOf(q.Hit) is {Ok:true,Planted:false} resource)
                return new(q.Session,q.Sequence,q.Hit,Slot.Harvest,Clean(resource.DisplayName),(int)resource.Resource,0);
            if(mask.Has(Slot.Taming)&&Wildlife?.Invoke()==true&&NativeTaming.Available&&
                NativeTaming.Read(q.Hit) is {Tameable:true,Required:>0} tame&&
                tame.Phase is NativeTamingPhase.Wild or NativeTamingPhase.PursuingBait or NativeTamingPhase.EatingBait&&
                tame.Progress>=0&&tame.Progress<=tame.Required)
                return new(q.Session,q.Sequence,q.Hit,Slot.Taming,"Taming steps",tame.Progress,tame.Required);
            if(mask.Has(Slot.Crop)&&Capabilities.Is(Crops.Capability)&&Crops.Of(q.Hit) is {Ok:true,IsPlanted:true} plant)
            {
                bool known=plant.StageIndex>=0&&plant.StageIndex<plant.StageCount;
                bool ready=known&&plant.IsLastStage&&Capabilities.Is(Harvesting.Capability)&&
                    Harvesting.TargetOf(q.Hit) is {Ok:true,Planted:true};
                return new(q.Session,q.Sequence,q.Hit,Slot.Crop,Clean(plant.DisplayName)+(ready?" • Harvestable":""),known?plant.StageIndex+1:0,known?plant.StageCount:0);
            }
            if(mask.Has(Slot.Animal)&&Animals.CanRead&&Animals.Find(q.Hit) is {} animal)
                return new(q.Session,q.Sequence,q.Hit,Slot.Animal,Clean(animal.DisplayName),
                    (animal.Hungry?1:0)|(animal.Baby?2:0)|(animal.IsPet?4:0),0);
            if(mask.Has(Slot.Survivor)&&Capabilities.Is(Survivors.ReadCapability)&&Survivors.Of(q.Hit) is {Unlocked:true} npc)
                return new(q.Session,q.Sequence,q.Hit,Slot.Survivor,Clean(npc.DisplayName),0,0);
        }
        catch(Exception ex) when(ex is KilnUnavailableException or InvalidOperationException or KeyNotFoundException){}
        return null;
    }
}

internal sealed partial class PlayerFeed
{
    internal Action<FocusQuery,EntityId>? RequestFocus;
    private EntityId _focus;
    private byte _lastCell;
    private int _tenths;
    private string? _lastMaterial;
    private uint _focusSequence;
    private long _focusSent,_focusNext;
    private HudScreen _openKind;
    private EntityId _open;
    private Observation? _observed;
    private long _nextRecall;
    // The local user actually viewed this single object through a native screen.
    // Never query closed inventories. Forget on identity, distance, death or session changes.
    internal sealed record Observation(EntityId Entity,EntityId Viewer,uint Session,Slot Kind,Readout Last,
        long Seen,long End=0,double Duration=0)
    {
        internal Readout? Recall(long now)
        {
            if(now<Seen||now-Seen>90000)return null;
            if(End==0)return Last with {Value="Seen • "+Last.Value,Until=now+300};
            if(now>=End)return new(Last.Label,"Check station",Until:now+300);
            double seconds=(End-now)/1000d;
            return new(Last.Label,"Est. "+EffectOptions.Default.Format((long)Math.Ceiling(seconds)),
                Duration>0?(float)Math.Clamp(1-seconds/Duration,0,1):-1,Until:now+300);
        }
    }
    private void RecallStep(ulong mask,long now)
    {
        if(_observed is not {} o || now<_nextRecall)return;
        _nextRecall=now+160;
        if(_player!=o.Viewer||_session!=o.Session||now-o.Seen>90000)
        { _observed=null;return; }
        if(!mask.Has(o.Kind)||!ClientItems.ReadsAvailable||ClientItems.Position(_player) is not {} origin||
           ClientItems.Position(o.Entity) is not {} pos||!(origin.DistanceTo(pos)<=6))
        { _observed=null;Put(o.Kind,null);return; }
        Put(o.Kind,Crosshair.Available&&Crosshair.TryGet(out var h)&&h.IsFresh&&h.IsHit&&
            h.ClientSession==_session&&h.Distance is >=0 and <=6&&h.Entity==o.Entity ? o.Recall(now):null);
    }
    private long _nextOpen;

    internal static bool FocusMatches(FocusReply reply,EntityId focus,uint session,uint sequence,long age,ulong mask)=>
        reply.Hit==focus&&!focus.IsNone&&!focus.IsPlayer&&reply.Session==session&&reply.Sequence==sequence&&
        age is >=0 and <=750 && reply.Kind is >=Slot.Crop and <=Slot.Taming&&mask.Has(reply.Kind);
    internal void FocusResult(FocusReply reply)
    {
        lock(_lock)
        {
            long now=System.Environment.TickCount64;
            if(!_shown||_view==null||!FocusMatches(reply,_focus,_session,_focusSequence,now-_focusSent,Demand.Visible(_view)))return;
            string detail=reply.Kind switch
            {
                Slot.Crop when reply.Total==0=>"Growing • stage unknown",
                Slot.Crop when reply.Detail==reply.Total=>$"Final stage {reply.Detail}/{reply.Total}",
                Slot.Crop=>$"Stage {reply.Detail}/{reply.Total}",
                Slot.Animal=>((reply.Detail&4)!=0?"Pet":(reply.Detail&2)!=0?"Young":"Farm animal")+((reply.Detail&1)!=0?" • Hungry":""),
                Slot.Taming=>$"{reply.Detail} / {reply.Total}",
                Slot.Harvest=>(HarvestResource)reply.Detail switch {HarvestResource.Wood=>"Wood • Harvestable",HarvestResource.Stone=>"Stone • Harvestable",_=>"Harvestable"},
                _=>"Survivor"
            };
            Put(reply.Kind,new(reply.Label,detail,Until:_focusSent+850));
        }
    }
    private void ChangeFocus(EntityId target)
    {
        if(_focus==target)return;
        _focus=target;_focusSequence=0;
        Put(Slot.Crop,null);Put(Slot.Animal,null);Put(Slot.Survivor,null);Put(Slot.Harvest,null);Put(Slot.Taming,null);
    }
    private void InspectStep(ulong mask,long now)
    {
        if((mask&(Demand.Inspect|Demand.Bit(Slot.Surface)))==0)return;
        if(!Crosshair.Available||!Crosshair.TryGet(out var hit)||!hit.IsFresh||!hit.IsHit||
            hit.ClientSession!=_session||hit.Distance is not (>=0 and <=6))
        {
            ChangeFocus(default);_lastMaterial=null;Put(Slot.Surface,null);return;
        }
        var target=hit.Entity;
        ChangeFocus(target.IsPlayer?default:target);
        if(mask.Has(Slot.Surface))
        {
            var material=target.IsNone&&hit.VoxelMaterial is byte cell&&cell>0?Content.TryGetVoxelMaterials()?.Get(cell):null;
            if(material==null){_lastMaterial=null;Put(Slot.Surface,null);}
            else
            {
                int tenths=(int)Math.Round(hit.Distance.Value*10);
                if(_lastCell!=material.CellId||tenths!=_tenths||_lastMaterial!=material.DisplayName||_rows[(int)Slot.Surface]==null)
                {
                    _lastCell=(byte)material.CellId;_tenths=tenths;_lastMaterial=material.DisplayName;
                    Put(Slot.Surface,new(_lastMaterial,$"Surface • {hit.Distance:0.0} m"));
                }
            }
        }
        if(_focus.IsNone||(mask&Demand.Inspect)==0||now<_focusNext)return;
        _focusSent=now;_focusNext=now+650;_focusSequence=Next();
        RequestFocus?.Invoke(new(_session,_focusSequence,_focus,mask&Demand.Inspect),_player);
    }

    // Observe only the transfer or production screen the game already opened.
    // No item labels, quantities or contents leave this scope.
    internal void OpenPanel(GameScreen screen,Layout layout)
    {
        lock(_lock)
        {
            var kind=screen.Hud;
            var target=screen.Target;
            bool chest=kind==HudScreen.StorageChest&&!layout.Hidden((int)Slot.Storage);
            bool station=kind==HudScreen.FactoryCrafting&&!layout.Hidden((int)Slot.Station);
            if((!chest&&!station)||target.IsNone||target.IsPlayer||screen.PopupOpen)target=default;
            if(_open!=target||_openKind!=kind){_open=target;_openKind=kind;_nextOpen=0;
                if(!target.IsNone)_observed=null;}
        }
    }
    private void OpenStep(EntityId local,long now)
    {
        if(_open.IsNone||now<_nextOpen)return;
        _nextOpen=now+350;
        Readout? value=null;long end=0;double duration=0;
        try
        {
            if(_openKind==HudScreen.StorageChest&&ClientItems.ReadsAvailable&&
                ClientItems.Position(_open) is {} p&&ClientItems.Position(local) is {} origin&&origin.DistanceTo(p)<=6&&
                ClientItems.Read(_open) is {Initialized:true,IsPlayer:false,IsNpc:false} inventory && inventory.Entity==_open)
            {
                string name=ClientItems.ContainerName(_open)??"Storage";
                value=StorageSummary(inventory,name,now);
            }
            else if(_openKind==HudScreen.FactoryCrafting&&ClientStations.Available&&
                ClientStations.Open is {} station&&station.Station==_open&&ClientItems.Position(local) is {} here&&
                here.DistanceTo(station.Position)<=6)
            {
                string state=station.State switch
                {
                    StationState.MissingMaterials=>"Needs materials",
                    StationState.NoRecipe=>"No recipe selected",
                    StationState.MissingOutputSpace=>"Output full",
                    StationState.Paused=>"Paused",
                    StationState.Stopped=>"Stopped",
                    _=>"In progress"
                };
                if(station.IsRunning&&station.CraftRemaining is {} left)
                {
                    end=now+(long)Math.Clamp(left.TotalMilliseconds,0,86400000);
                    duration=station.CraftDuration?.TotalSeconds??0;
                }
                if(station.Outputs is {Count:>0})state="Output seen • "+state;
                if(station.CraftsLoaded>0)state+=" • "+station.CraftsLoaded+" loaded";
                // Selected recipe may differ from the running cycle.
                var name=station.RecipeName is {Length:>0} r?"Selected • "+r:station.DisplayName;
                value=new(name,state);
            }
        }
        catch(Exception ex) when(ex is KilnUnavailableException or InvalidOperationException){}
        _observed=value==null?null:new(_open,local,Client.ClientWorldSession,
            _openKind==HudScreen.StorageChest?Slot.Storage:Slot.Station,value,now,end,duration);
    }
    internal static Readout? StorageSummary(InventoryContents inventory,string label,long now)
    {
        if(inventory.IsPlayer||inventory.IsNpc||!inventory.Initialized)return null;
        int used=0,total=0;
        for(int i=0;i<inventory.Slots.Count;i++)
        {
            var slot=inventory.Slots[i];if(slot.Category!=InventoryCategory.Generic)continue;
            total++;if(!slot.IsEmpty)used++;
        }
        return total<=0||total<inventory.GenericSlots?null:
            new(string.IsNullOrWhiteSpace(label)?"Storage":label,$"{used} / {total} slots",(float)used/total,Until:now+800);
    }
}
