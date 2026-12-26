using Kiln;
namespace EmbervaleHud;

// One client-side collector for only the active slots. No dependency on inspection.
internal sealed partial class PlayerFeed(Action<OwnRequest,EntityId> send)
{
    private readonly Readout?[] _rows=new Readout?[Element.Count];
    private PlayerAttributeSheet? _sheet;
    private readonly (int? Current,int? Maximum)[] _vitalCache=new (int?,int?)[3];
    private bool _equipmentKnown;
    private uint _session,_sequence;
    private bool _dead;
    private EntityId _player;
    private long _fast,_slow,_nextRequest,_sentAt,_lastStep,_rowExpiry;
    private int? _lastLevel,_lastXp;
    private ulong _requested,_pending;
    private readonly uint[] _equipped=new uint[Element.Count];
    private readonly OwnRow?[] _wear=new OwnRow?[Element.Count];
    private OwnReply? _reply;
    private readonly object _lock=new();
    private volatile bool _shown;
    private Layout? _view;
    private bool _receiving;
    internal bool Enabled=>_view!=null;
    internal void Set(Layout? layout)
    {
        lock(_lock)
        {
            if(ReferenceEquals(_view,layout))return;
            Clear(true);
            if(_view!=null&&layout==null)Client.Tick-=Step;
            if(_view==null&&layout!=null)Client.Tick+=Step;
            _view=layout;
            Prepare(layout);
        }
    }
    internal void Show(bool visible)=>_shown=visible;
    internal void Reset(){lock(_lock)Clear(false);}
    internal void Receive(OwnReply response)
    {
        lock(_lock)
        {
            if(_view==null||!_shown||!_receiving||!Accept(response,_session,_sequence,_pending,Environment.TickCount64-_sentAt))return;
            _reply=response;
            _receiving=false;
        }
    }
    internal static bool Accept(OwnReply r,uint generation,uint sequence,ulong wanted,long age)=>
        age is >=0 and <=1400 && r.Session==generation && r.Sequence==sequence&&(r.Allowed&~wanted)==0;
    private void Clear(bool withdraw,bool returning=false)
    {
        if(!returning)ResetGains();
        ClearFrame();
        if(!returning)_observed=null;
        _nextRecall=0;
        if(withdraw&&(_requested&(Demand.Bit(Slot.Receipts)|Demand.Combat))!=0&&!_player.IsNone&&Client.ClientWorldSession==_session&&Client.LocalPlayer==_player)
            send(new(_session,Next(),0),_player);
        _open=default;_nextOpen=0;_focusNext=0;_focus=default;
        Volatile.Write(ref _render,0);
        ConfigureNumbers(null);
        ForgetCombat();ClearTotals();
        _dead=false;
        _player=EntityId.None;
        _receiving=false;_requested=_pending=0;
        _fast=_slow=_nextRequest=_sentAt=_lastStep=_rowExpiry=0;
        _lastLevel=_lastXp=null;
        _reply=null;_sheet=null;
        Array.Clear(_vitalCache);Array.Clear(_rows);Array.Clear(_equipped);Array.Clear(_wear);
        ClearExtended();
    }
    partial void ClearExtended();
    partial void Extend(ulong mask,EntityId self,PlayerSnapshot? snapshot,long now,bool slow);
    private uint Next(){if(++_sequence==0)_sequence++;return _sequence;}

    private void Step(in TickInfo tick)
    {
        lock(_lock)
        {
            if(_view==null)return;
            if(_eligible==_heldOnly&&!(Held?.Invoke()??false))
            {
                if(!_player.IsNone)Clear(true);
                return;
            }
            var player=Client.LocalPlayer;
            uint world=Client.ClientWorldSession;
            if(!_shown||player.IsNone)
            {
                bool track=_lootOpen&&!player.IsNone&&_eligible.Has(Slot.Receipts)&&_view[(int)Slot.Receipts].Show==ShowMode.Always&&SupportsGains?.Invoke()==true;
                if(!_player.IsNone)Clear(true,track);
                if(track)PollGains(player,world,Environment.TickCount64);
                else if(!_recipient.IsNone)ResetGains();
                if(!player.IsNone&&!_open.IsNone)OpenStep(player,Environment.TickCount64);
                return;
            }
            long now=Environment.TickCount64;
            if(_player!=player||world!=_session)
            {
                Clear(false,true);
                _player=player;_session=world;
            }
            if(now<_fast)return;
            _fast=now+80;
            _lastStep=now;
            var snapshot=PlayerStates.Available?PlayerStates.Read(player):null;
            if(PauseForDeath(snapshot?.Check(PlayerStateId.Dead),_dead))
            {
                if(!_dead)
                {
                    Clear(true);_dead=true;_player=player;_session=world;
                }
                _fast=now+250;
                return;
            }
            _dead=false;
            ulong active=_dynamic==0?_eligible:Filter(_view,_eligible,_dynamic,PlayContext.From(snapshot,Held?.Invoke()==true));
            if(active.Has(Slot.Receipts)&&SupportsGains?.Invoke()==true)PollGains(player,world,now);
            else if(!_recipient.IsNone)ResetGains();
            Activate(active,player,world);
            if(active==0){ClearFrame();return;}
            bool slow=now>=_slow;
            if(slow)_slow=now+550;
            ulong mask=Requested(active);
            RequestIdentity(active,mask,now);
            InCombat=snapshot?.Check(PlayerStateId.InCombat)==true;
            if(slow&&((mask&Demand.Progression)!=0||((mask&Demand.Vital)!=0&&snapshot?.Health==null)))
                _sheet=Attributes(player);
            if(mask.Has(Slot.Health))Vital(Slot.Health,snapshot?.Health,snapshot?.HealthMax,snapshot?.Health==null?_sheet?.Health:null,snapshot?.HealthMax==null?_sheet?.HealthMax:null);
            if(mask.Has(Slot.Stamina))Vital(Slot.Stamina,snapshot?.Stamina,snapshot?.StaminaMax,snapshot?.Stamina==null?_sheet?.Stamina:null,snapshot?.StaminaMax==null?_sheet?.StaminaMax:null);
            if(mask.Has(Slot.Mana))Vital(Slot.Mana,snapshot?.Mana,snapshot?.ManaMax,snapshot?.Mana==null?_sheet?.Mana:null,snapshot?.ManaMax==null?_sheet?.ManaMax:null);
            if(slow)
            {
                if((mask&Demand.Progression)!=0)Progress(mask,snapshot,now);
                if((mask&(Demand.Gear|Demand.Inventory))!=0)Inventory(mask);
            }
            if((mask&Demand.Personal)!=0)Request(mask&Demand.Personal,now);
            Extend(mask,player,snapshot,now,slow);
            CombatStep(mask,now);
            RecallStep(mask,now);
            InspectStep(mask,now);
        }
    }
    private ulong Requested(ulong active)
    {
        ulong mask=Demand.Expand(active);
        if(!_recipient.IsNone)mask&=~Demand.Bit(Slot.Receipts);
        if(active.Has(Slot.Resources)&&_view is {} v)
        {
            var frame=v.Resources.Frame??FrameStyle.Default;
            mask=mask&~Demand.Vital | active&Demand.Vital;
            for(int i=2;i<=7;i++)if(frame.Shows(i)&&v.Hidden(i)&&(i<5||v.Hidden(1)))mask|=1UL<<i;
        }
        if(active.Has(Slot.Food)&&_view?[(int)Slot.Food].Timers is {} prefs)
            for(int k=1;k<=3;k++)if(prefs.Includes(k)&&_view.Hidden((int)Slot.Food+k))mask|=Demand.Bit(Slot.Food+k);
        return mask;
    }
    internal static bool PauseForDeath(bool? dead,bool prior)=>dead??prior;
    private static PlayerAttributeSheet? Attributes(EntityId player)
    {
        try
        {
            if(Players.Available&&Players.Find(player) is {} p)
                return p.Attributes();
        }
        catch(Exception e) when(e is KilnUnavailableException or InvalidOperationException){}
        return null;
    }
    private static int? Whole(AttributeRow? row)=>row is {IsKnown:true,Value:>=0 and <=int.MaxValue} v ? (int)Math.Round(v.Value):null;
    private void Put(Slot id,Readout? value)
    {
        if(_rows[(int)id]!=value)Volatile.Write(ref _rows[(int)id],value);
    }
    private void Vital(Slot id,int? current,int? maximum,AttributeRow? cur,AttributeRow? max)
    {
        current??=Whole(cur);maximum??=Whole(max);
        ref var last=ref _vitalCache[(int)id-(int)Slot.Health];
        if(last==(current,maximum))return;
        last=(current,maximum);
        Put(id,Readout.Meter(Element.All[(int)id].Title,current,maximum));
    }
    private void Progress(ulong demand,PlayerSnapshot? snapshot,long now)
    {
        int? level=snapshot?.Level??Whole(_sheet?.Level);
        int? xp=Whole(_sheet?.Experience),required=Whole(_sheet?.ExperienceRequired);
        if(Client.IsHosting&&(xp==null||required==null))
        {
            try
            {
                if(Progression.Available&&Progression.Get(_player) is {HasLevel:true} p&&p.Entity==_player)
                {
                    level??=p.Level;
                    if(p.Experience<=int.MaxValue)xp??=(int)p.Experience;
                    if(p.ExperienceNeeded<=int.MaxValue)required??=(int)p.ExperienceNeeded;
                }
            }
            catch(KilnUnavailableException){}
        }
        if(demand.Has(Slot.Level))Put(Slot.Level,level>0?new("Level",level.Value.ToString()):null);
        if(demand.Has(Slot.Experience))Put(Slot.Experience,Readout.Meter("Experience",xp,required));
        if(demand.Has(Slot.Regen))
        {
            string Rates(AttributeRow? r)=>r is {IsKnown:true} a&&double.IsFinite(a.Value)?a.Value.ToString("0.##"):"–";
            Put(Slot.Regen,_sheet==null?null:new("HP / STA / MP per 5 s",$"{Rates(_sheet.HealthRegen)}   {Rates(_sheet.StaminaRegen)}   {Rates(_sheet.ManaRegen)}"));
        }
        if(demand.Has(Slot.Progress))
        {
            if(_lastLevel>0 && level>_lastLevel)Put(Slot.Progress,new("Level reached",level.ToString()!,Until:now+4200));
            else if(level!=null&&level==_lastLevel&&xp>_lastXp)
                Put(Slot.Progress,new("Experience change",$"+{xp-_lastXp:N0}",Until:now+3500));
            _lastLevel=level;_lastXp=xp;
        }
    }
    private void Inventory(ulong mask)
    {
        InventoryContents? contents=null;
        try
        {
            if((mask&Demand.Inventory)!=0&&ClientItems.ReadsAvailable)
            {
                var read=ClientItems.Read(_player);
                if(read?.Entity==_player)contents=read;
            }
        }
        catch(Exception e) when(e is KilnUnavailableException or InvalidOperationException){}
        if(mask.Has(Slot.Pack))Put(Slot.Pack,InventoryReadings.Capacity(contents));
        if((mask&(Demand.Gear|Demand.Bit(Slot.Arrows)|Demand.Bit(Slot.Spell)))==0)return;
        var set=PlayerStates.Available?PlayerStates.EquipmentOf(_player):null;
        _equipmentKnown=set!=null;
        if(mask.Has(Slot.Arrows))Put(Slot.Arrows,InventoryReadings.Selection(set?[PlayerEquipSlot.Arrow]??default,contents,"Arrows"));
        if(mask.Has(Slot.Spell))Put(Slot.Spell,InventoryReadings.Selection(set?[PlayerEquipSlot.Spell]??default,contents,"Spell"));
        for(int i=(int)Slot.Held;i<=(int)Slot.Feet;i++)
        {
            if(!mask.Has((Slot)i))continue;
            var item=set==null?default:i==(int)Slot.Held?set.Held:set[WearSlots[i-(int)Slot.Ranged]];
            _equipped[i]=item.Id;
            Wear(i);
        }
    }
    private static readonly PlayerEquipSlot[] WearSlots=[PlayerEquipSlot.RangedWeapon,PlayerEquipSlot.Shield,PlayerEquipSlot.ArmourHead,
        PlayerEquipSlot.ArmourUpperBody,PlayerEquipSlot.ArmourArms,PlayerEquipSlot.ArmourLowerBody,PlayerEquipSlot.ArmourFeet];
    private void Wear(int i)
    {
        uint id=_equipped[i];
        var label=Element.All[i].Title;
        if(_wear[i] is {} gear && gear.Item!=0 && (!_equipmentKnown||gear.Item==id))
            Put((Slot)i,Readout.Meter(new PlayerItem(gear.Item).DisplayName,gear.Current,gear.Maximum)! with {Item=gear.Item});
        else Put((Slot)i,id==0?null:new Readout(label,new PlayerItem(id).DisplayName){Item=id});
    }
    private void Request(ulong demand,long now)
    {
        if(_reply is {} result)
        {
            _reply=null;
            if(Accept(result,_session,_sequence,demand,now-_sentAt))
            {
                Array.Clear(_wear);
                Put(Slot.Points,null);
                if(!result.Allowed.Has(Slot.Receipts))Put(Slot.Receipts,null);
                foreach(var row in result.Rows)
                {
                    if(row.Field==Slot.Points)Put(row.Field,new Readout("Available skill points",row.Current.ToString()){Compact="+"+row.Current});
                    else if(row.Field==Slot.Receipts)
                    {
                        string kind=(ReceivedKind)row.Maximum switch{ReceivedKind.World=>"Picked up",ReceivedKind.Inventory=>"Transferred",ReceivedKind.Created=>"Received",_=>"Received"};
                        Put(row.Field,new(kind,$"{row.Current} × {new PlayerItem(row.Item).DisplayName}",Until:now+4000));
                    }
                    else if(Demand.Gear.Has(row.Field))_wear[(int)row.Field]=row;
                }
                if((demand&Demand.Effects)!=0)UpdateEffects(result,now);
                _rowExpiry=now+1850;
                if(result.Allowed==0)_nextRequest=now+10000;
                RefreshWear(demand);
            }
        }
        if(_rowExpiry>0&&now>=_rowExpiry)
        {
            _rowExpiry=0;
            Array.Clear(_wear);Put(Slot.Points,null);Put(Slot.Receipts,null);RefreshWear(demand);
        }
        if(now<_nextRequest||_receiving&&now-_sentAt<1550)return;
        _nextRequest=now+1000;
        _receiving=true;_pending=_requested=demand;_sentAt=now;
        send(new(_session,Next(),demand),_player);
    }
    private void RefreshWear(ulong demand)
    {
        for(int i=(int)Slot.Held;i<=(int)Slot.Feet;i++)if(demand.Has((Slot)i))Wear(i);
    }
    internal bool Fresh(long now)=>_shown&&now-Volatile.Read(ref _lastStep)<=1100&&_session==Client.ClientWorldSession;
    internal Readout? Get(Slot slot,long now)
    {
        if(!Fresh(now))return null;
        if(slot==Slot.Experience&&_xp is {} xp&&xp.Until>now)return xp;
        var r=Volatile.Read(ref _rows[(int)slot]);
        return r!=null&&now<r.Until?r:null;
    }
}
