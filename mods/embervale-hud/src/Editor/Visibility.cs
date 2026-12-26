using Kiln;
using System.Numerics;

namespace EmbervaleHud;

internal enum ShowMode { Always, Context, Combat, Explore, Demand, Never }
internal readonly record struct PlayContext(bool? Fighting,bool Glide,bool Mining,bool Build,bool Rest,bool Fog,bool Swimming,bool Holding)
{
    internal static PlayContext From(PlayerSnapshot? s,bool reveal)
    {
        bool Has(PlayerStateId id)=>s?.Check(id)==true;
        return new(s?.Check(PlayerStateId.InCombat),Has(PlayerStateId.HangGliding),Has(PlayerStateId.Mining),
            Has(PlayerStateId.ClientUiIsInMultiToolBuildingMenu)||Has(PlayerStateId.ClientUiIsInBuildingDetailTranslationMode)||
            Has(PlayerStateId.ClientUiIsInBuildingDetailRotationMode)||Has(PlayerStateId.LocomotionBuildingFlying),
            Has(PlayerStateId.Sleeping)||Has(PlayerStateId.Sitting),Has(PlayerStateId.InFog),Has(PlayerStateId.UnderWater),reveal);
    }
    internal bool Permit(ShowMode mode,Slot id)=>mode switch
    {
        ShowMode.Never=>false,ShowMode.Demand=>Holding,ShowMode.Combat=>Fighting==true,
        ShowMode.Explore=>Fighting==false&&!Build&&!Rest,ShowMode.Always=>true,
        _=>id switch
        {
            Slot.Resources or Slot.Health or Slot.Stamina or Slot.Mana=>Fighting==true||Glide||Mining||Swimming||Fog||Holding,
            Slot.Shelter or Slot.Rested or Slot.Food=>Rest||Fighting==false||Holding,
            Slot.Target or Slot.Boss or Slot.Statistics or Slot.LastHit=>Fighting==true||Holding,
            Slot.Surface or Slot.Crop or Slot.Harvest or Slot.Survivor or Slot.Animal or Slot.Taming=>Fighting!=true&&!Build,
            Slot.Gliding=>Glide,Slot.Shroud=>Fog,
            Slot.Pack=>Mining||Build||Holding,
            Slot.Held or Slot.Ranged or Slot.Shield or Slot.Arrows or Slot.Spell=>Fighting==true||Mining||Build||Holding,
            Slot.Character or Slot.Experience or Slot.Points or Slot.Level or Slot.Regen=>Rest||Holding,
            _=>true
        }
    };
}
internal sealed partial class PlayerFeed
{
    // Static participation is computed only on commit. On-demand visibility uses a held binding.
    private ulong _eligible,_dynamic,_render,_heldOnly;
    internal Func<bool>? Held;
    internal ulong Rendering=>Volatile.Read(ref _render);
    internal bool Visible(int i)=>Volatile.Read(ref _render).Has((Slot)i);
    private void Prepare(Layout? layout)
    {
        _dynamic=0;_eligible=0;_heldOnly=0;
        if(layout!=null)
        {
            _eligible=Demand.Visible(layout);
            for(int i=0;i<Element.Count;i++)
                if(_eligible.Has((Slot)i)&&layout[i].Show!=ShowMode.Always)
                {
                    _dynamic|=1UL<<i;
                    if(layout[i].Show==ShowMode.Demand)_heldOnly|=1UL<<i;
                }
        }
        Volatile.Write(ref _render,0);
        ConfigureNumbers(null);
    }
    internal static ulong Filter(Layout view,ulong possible,ulong dynamicMask,PlayContext context)
    {
        while(dynamicMask!=0)
        {
            int i=BitOperations.TrailingZeroCount(dynamicMask);
            dynamicMask&=dynamicMask-1;
            if(!context.Permit(view[i].Show,(Slot)i))possible&=~(1UL<<i);
        }
        return possible;
    }
    private void Activate(ulong active,EntityId player,uint world)
    {
        if(active==_render)return;
        ulong previous=_render;
        ulong providers=Requested(active);
        ulong personal=providers&Demand.Personal;
        if(personal!=_requested)
        {
            if((_requested&~personal&(Demand.Bit(Slot.Receipts)|Demand.Combat))!=0)
                send(new(world,Next(),0),player);
            _requested=_pending=0;
            _reply=null;_receiving=false;
            _rowExpiry=_nextRequest=0;ClearExtended();ForgetCombat();Array.Clear(_wear);
            Put(Slot.Points,null);Put(Slot.Receipts,null);
        }
        if((providers&Demand.Inspect)==0)ChangeFocus(default);
        if(!active.Has(Slot.Progress))_lastXp=_lastLevel=null;
        ulong clear=Demand.Expand(previous)&~providers;
        while(clear!=0)
        {
            int i=BitOperations.TrailingZeroCount(clear);
            clear&=clear-1;
            Put((Slot)i,null);
            if(i>=(int)Slot.Health&&i<=(int)Slot.Mana)_vitalCache[i-(int)Slot.Health]=default;
        }
        _slow=0;
        Volatile.Write(ref _render,active);
        if(((previous^active)&Demand.Range(Slot.LastHit,Slot.Statistics))!=0)
            ConfigureNumbers(_view);
    }
}

internal sealed partial class PanelEditor
{
    private KeyBinding? _reveal,_toggle;
    private bool _muted;
    private static bool InConflict(KeyBinding key)
    {
        foreach(var b in KeyBindings.All)
            if(!ReferenceEquals(key,b)&&b.Enabled&&
                (!key.KeyboardKey.IsNone&&key.KeyboardKey==b.KeyboardKey||!key.PadKey.IsNone&&key.PadKey==b.PadKey))
                return true;
        return false;
    }
    private volatile bool _revealAllowed;
    internal void RegisterBindings()
    {
        _reveal=KeyBindings.Register("embervale-hud.reveal","None",()=>
        {
            if(_reveal==null)return;
            _revealAllowed=!InConflict(_reveal);
            if(!_revealAllowed)Hud.Toast("Conflicting binding. Review Kiln Keys.");
        },"Hold to reveal on-demand panels","Embervale HUD");
        _reveal.OnRelease=()=>_revealAllowed=false;
        _reveal.Consume=false;
        if(_feed!=null)_feed.Held=()=>_revealAllowed&&_reveal?.IsDown==true;
        _toggle=KeyBindings.Register("embervale-hud.panels","None",()=>
        {
            if(_toggle==null||_screen.IsOpen||Ui.Screens.Current.Kind!=ScreenKind.InGame)return;
            if(InConflict(_toggle)){Hud.Toast("Conflicting binding. Review Kiln Keys.");return;}
            lock(_gate)
            {
                if(_disposed||!_master)return;
                _muted=!_muted;
                SyncPreview();
                Hud.Toast(_muted?"Extra HUD paused":"Extra HUD restored");
            }
        },"Pause or restore extra HUD panels","Embervale HUD");
        _toggle.Consume=false;
    }
    private void Visibility(Layout view,CardState c)
    {
        Section("VISIBILITY","While data is available");
        if(_selected is (int)Slot.Storage or (int)Slot.Station)
        {
            Section("AIM AFTER OPENING","Last seen • 6 m / 90 s");
            return;
        }
        int first=Triple("Always","Context","Combat",(int)c.Show);
        int more=Triple("Explore","Hold key","Never",(int)c.Show-3);
        if(first>=0||more>=0)
            Change(view.Set(_selected,c with {Show=(ShowMode)(first>=0?first:3+more)}));
        if(c.Show==ShowMode.Demand)Section("KILN KEYS","Hold to reveal");
        if(Switch("Pulse warning marker",c.Pulse))Change(view.Set(_selected,c with {Pulse=!c.Pulse}));
    }
}
