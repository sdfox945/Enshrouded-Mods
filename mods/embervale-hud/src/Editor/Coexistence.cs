using Kiln;
namespace EmbervaleHud;
internal sealed partial class PanelEditor
{
    private void InventoryControls(CardState c)
    {
        var id=(Slot)_selected;
        if(id==Slot.Receipts)
        {
            var g=c.Gains??GainStyle.Default;
            void SetG(GainStyle v)=>Change(Design.Set(_selected,c with {Gains=v}));
            Section("PICKUPS","Repeated items add up");
            if(Row()){
            if(Button(18,_y,195,"Duration • "+g.Seconds+" s"))SetG(g with {Seconds=g.Seconds==12?2:g.Seconds+1});
            if(Button(219,_y,195,"Visible • "+g.Limit))SetG(g with {Limit=g.Limit%5+1});
            }
            if(Switch("Stack upwards",g.Up))SetG(g with {Up=!g.Up});
            if(Switch("World pickups only",g.OnlyWorld))SetG(g with {OnlyWorld=!g.OnlyWorld});
            if(Switch("Inventory total",g.Totals))SetG(g with {Totals=!g.Totals});
            if(Switch("Fade notifications",g.Motion))SetG(g with {Motion=!g.Motion});
        }
        var b=c.Bag??PackStyle.Default;
        void SetB(PackStyle v)=>Change(Design.Set(_selected,c with {Bag=v}));
        if(id==Slot.Pack)
        {
            Section("CAPACITY","Complete cells only");
            int pick=Triple("Used / max","Free","Percent",b.Format);
            if(pick>=0)SetB(b with {Format=pick});
            if(Switch("Extended details",b.Format==3))SetB(b with {Format=b.Format==3?0:3});
            if(Switch("Capacity meter",b.Meter))SetB(b with {Meter=!b.Meter});
            if(Switch("Only near full",b.NearOnly))SetB(b with {NearOnly=!b.NearOnly});
        }
        if(Demand.Gear.Has(id)&&Switch("Item name",b.Name))SetB(b with {Name=!b.Name});
        if(id is Slot.Breath or Slot.Shroud or Slot.Food)
        {
            var f=c.Frame??FrameStyle.Default;
            bool curr=id==Slot.Shroud?f.NativeFog:id==Slot.Breath?f.NativeAir:f.NativeBuffs;
            Section("GAME HUD","Only during replacement");
            if(Switch(id==Slot.Food?"Replace native effects":"Replace game meter",curr))
            {
                var value=id==Slot.Shroud?f with {NativeFog=!curr}:id==Slot.Breath?f with {NativeAir=!curr}:f with {NativeBuffs=!curr};
                Change(Design.Set(_selected,c with {Frame=value}));
            }
        }
    }

    private IDisposable? _fog,_air,_boss,_vitals,_effectsHidden;
    private EntityId _enemy;
    private volatile uint _customPanel;
    internal bool ReplacesPanel(uint sequence)=>sequence!=0&&sequence==_customPanel&&_listening;
    private static void Replace(ref IDisposable? token,GameHudPart part,bool on)
    {
        if(!on){token?.Dispose();token=null;return;}
        if(token!=null)return;
        try{if(Ui.GameHud.PartsAvailable)token=Ui.GameHud.Hide(part);}
        catch(KilnUnavailableException){}
    }
    private void HideTarget(EntityId target)
    {
        if(_enemy==target)return;
        try
        {
            if(!Ui.EnemyBars.Available){_enemy=default;return;}
            if(!_enemy.IsNone)Ui.EnemyBars.Show(_enemy);
            _enemy=default;
            if(!target.IsNone&&!target.IsPlayer){Ui.EnemyBars.Hide(target);_enemy=target;}
        }
        catch(KilnUnavailableException){_enemy=default;}
    }
    private void RestoreNative()
    {
        _customPanel=0;HideTarget(default);if(_eligibleItems)_icons.Reset();
        Replace(ref _fog,GameHudPart.Shroud,false);
        Replace(ref _air,GameHudPart.Oxygen,false);
        Replace(ref _boss,GameHudPart.Boss,false);
        Replace(ref _effectsHidden,GameHudPart.Buffs,false);
        Replace(ref _vitals,GameHudPart.Vitals,false);
    }
    private static UiRect? Notice(UiDraw ui,GameHudPart part)
    {
        return Ui.GameHud.PartsAvailable&&Ui.GameHud.TryGetPart(part,out var element)&&
            element is {Drawn:true,IsHidden:false,ScreenRect:{} box}&&box.Width>0&&box.Height>0&&
            box.Width<=ui.Width*.7f&&box.Height<=ui.Height*.65f?box:null;
    }
    private void Coexist(Layout view,ulong drawn,long now)
    {
        if(_feed==null){RestoreNative();return;}
        bool Live(Slot id)=>drawn.Has(id)&&_feed.Get(id,now) is {Fraction:>=0};
        var style=view.Resources.Frame;
        bool effects=drawn.Has(Slot.Food)&&view[(int)Slot.Food].Timers is {Joined:7,TimedOnly:false,Match:""} opt&&
            view.Hidden((int)Slot.Rested)&&view.Hidden((int)Slot.Benefits)&&view.Hidden((int)Slot.Penalties)&&
            _feed.EffectsComplete(now,opt.Rows);
        bool replaceEffects=effects&&view[(int)Slot.Food].Frame?.NativeBuffs==true;
        bool vitals=style is {NativeVitals:true,HideMana:false,HideFull:false} && (style.Bits&7)==7&&drawn.Has(Slot.Resources)&&
            view.Hidden(2)&&view.Hidden(3)&&view.Hidden(4)&&_feed.Get(Slot.Health,now) is {Fraction:>=0}&&
            _feed.Get(Slot.Stamina,now) is {Fraction:>=0}&&_feed.Get(Slot.Mana,now) is {Fraction:>=0};
        // Some builds nest native effects in Vitals. Require an authorized replacement for both.
        Replace(ref _vitals,GameHudPart.Vitals,vitals&&replaceEffects);
        Replace(ref _effectsHidden,GameHudPart.Buffs,replaceEffects);
        Replace(ref _fog,GameHudPart.Shroud,view[(int)Slot.Shroud].Frame?.NativeFog==true&&Live(Slot.Shroud));
        Replace(ref _air,GameHudPart.Oxygen,view[(int)Slot.Breath].Frame?.NativeAir==true&&Live(Slot.Breath));
        Replace(ref _boss,GameHudPart.Boss,view[(int)Slot.Boss].Combat?.Replace==true&&drawn.Has(Slot.Boss)&&
            _feed.CombatRows(Slot.Boss,now) is [{Until:var expiry}]&&expiry>now);
        if(drawn.Has(Slot.Target)&&_feed.CombatRows(Slot.Target,now) is [{Until:var until}]&&until>now&&
           _feed.Classic?.Invoke() is {Panel:{} target} classic&&!target.Reading.IsPlayer)
        {
            _customPanel=classic.Sequence;
            HideTarget(view[(int)Slot.Target].Combat?.Replace==true?target.Reading.Entity:default);
        }
        else {_customPanel=0;HideTarget(default);}
    }
}
