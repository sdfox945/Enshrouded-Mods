using Kiln;

namespace EmbervaleHud;

internal sealed record CombatOptions(int Persistence=850,int Rows=4,bool Distance=true,bool Level=true,bool State=true,
    bool Effect=true,bool Recolor=false,bool HideDamage=false,bool HideHealing=false,bool Factors=true,bool Reverse=false,int Sort=0,bool Replace=false)
{
    internal static readonly CombatOptions Default=new();
    internal bool Valid()=>Sort is >=0 and <=2&&Persistence is >=100 and <=850&&Rows is >=1 and <=5;
}
internal sealed partial class PlayerFeed
{
    private IDisposable? _numbers;
    private long _lastHit,_damage,_healing;
    private int _hits,_critical;
    private void ConfigureNumbers(Layout? design)
    {
        _numbers?.Dispose();_numbers=null;
        ClearTotals();
        if(design==null||!Visible((int)Slot.LastHit)&&!Visible((int)Slot.Statistics))return;
        if(Ui.DamageNumbers.Available)
        {
            try{_numbers=Ui.DamageNumbers.Subscribe(Hit);}
            catch(KilnUnavailableException){}
        }
    }
    private void ClearTotals()
    {
        _lastHit=_damage=_healing=0;
        _hits=_critical=0;
    }
    internal static string Outcome(bool healing,bool critical,bool blocked,bool parry,bool resisted,bool immune,bool ineffective)
    {
        string kind=immune?"Immune":parry?"Parried":blocked?"Blocked":resisted?"Resisted":
            ineffective?"Ineffective":healing?"Healing":"Damage";
        return critical?"Critical • "+kind:kind;
    }
    private void Hit(DamageNumberEvent evt)
    {
        lock(_lock)
        {
            if(_view==null||!_shown||_player.IsNone||_session!=Client.ClientWorldSession||evt.IsResourceChange)return;
            bool outgoing=evt.Attacker==_player;
            if(!outgoing&&evt.Target!=_player)return;
            long now=Environment.TickCount64;
            if(Visible((int)Slot.LastHit))
            {
                var c=_view[(int)Slot.LastHit];
                var style=_view.Appearance((int)Slot.LastHit);
                var mode=c.Combat??CombatOptions.Default;
                var outcome=Outcome(evt.IsHealing,evt.IsCritical,evt.IsBlocked,evt.IsParried,evt.IsResisted,evt.IsImmune,evt.IsIneffective);
                Put(Slot.LastHit,new(outcome,(outgoing?"Dealt ":"Taken ")+evt.Amount.ToString("N0"),Until:now+2500));
                if(evt.IsHealing?mode.HideHealing:mode.HideDamage)
                {
                    evt.Hide=true;
                    if(Ui.DamageNumbers.LabelsAvailable)evt.HideLabels=true;
                }
                else if(mode.Recolor)
                {
                    uint color=evt.IsCritical?style.Accent:evt.IsHealing?style.Stamina:style.Health;
                    evt.Color=new Color((byte)(color>>16),(byte)(color>>8),(byte)color,(byte)(255*c.Opacity*style.Foreground/10000));
                }
            }
            if(!outgoing||!Visible((int)Slot.Statistics))return;
            if(now-_lastHit>10000)ClearTotals();
            _lastHit=now;
            if(evt.HealthChange<0)_damage-=(long)evt.HealthChange;
            if(evt.HealthChange>0)_healing+=evt.HealthChange;
            _hits++;
            if(evt.IsCritical)_critical++;
            Put(Slot.Statistics,new($"{_hits} events • {_critical} crit",$"{_damage:N0} dmg   {_healing:N0} heal",Until:now+10000));
        }
    }
}
internal sealed partial class PanelEditor
{
    private static readonly DamageBadge[] DemoBadges=[new(4,"Fire","×1.5",Affinity.Weakness),new(5,"Ice","×0.5",Affinity.Resistance),new(3,"Poison","×0",Affinity.Immunity)];
    private static readonly Readout[][] CombatExamples=[
        [new Readout("Ash Stalker","450 / 800   14 m",.5625f){Encounter=new("Ash Stalker","13",new(255,208,125),.36f,DemoBadges,true,"On you",14)}],
        [new Readout("Warden of the Hollow","6,000 / 8,000",.75f){Encounter=new("Warden of the Hollow","18",new(255,181,91),.56f,DemoBadges,false,"Boss",28)}],
        [new Readout("Ryn","330 / 600   9 m",.55f){Encounter=new("Ryn","23",new(176,248,217),0,[],false,"Non-hostile",9)},
         new Readout("Mira","500 / 500   18 m",1){Encounter=new("Mira","25",new(176,248,217),0,[],false,"Non-hostile",18)}],
        [new Readout("Arlen","130 / 470   12 m",.277f){Encounter=new("Arlen","17",new(255,208,125),0,[],false,"Opponent",12)}]
    ];
    private void SetFight(CombatOptions options)=>Change(Design.Set(_selected,Design[_selected] with {Combat=options}));
    private void BattleControls(CardState card)
    {
        var id=(Slot)_selected;
        var o=card.Combat??CombatOptions.Default;
        if(id==Slot.LastHit)
        {
            Section("NATIVE NUMBERS","Only your direct events");
            if(Switch("Use palette colors",o.Recolor))SetFight(o with {Recolor=!o.Recolor});
            if(Switch("Hide game damage number",o.HideDamage))SetFight(o with {HideDamage=!o.HideDamage});
            if(Switch("Hide game healing number",o.HideHealing))SetFight(o with {HideHealing=!o.HideHealing});
            Section("PALETTE","HP / STA / Accent");
        }
        if(!Demand.Combat.Has(id))return;
        Section("AUTHORIZED TARGETS","Classic visibility applies");
        if(Switch("Distance",o.Distance))SetFight(o with {Distance=!o.Distance});
        if(Switch("Level",o.Level))SetFight(o with {Level=!o.Level});
        if(id!=Slot.Opponents)
        {
            if(Switch("State indicator",o.State))SetFight(o with {State=!o.State});
            if(Switch("Reported effect",o.Effect))SetFight(o with {Effect=!o.Effect});
        }
        if(id is Slot.Nearby or Slot.Opponents)Number(Field.FightRows,"Frame count",o.Rows,1,5);
        if(id==Slot.Nearby)Number(Field.Warn,"Health warning",card.Warning,0,100,5,true);
        Number(Field.Lifetime,"Expiry (ms)",o.Persistence,100,850,50);
        if(id is Slot.Target or Slot.Boss)
        {
            if(Switch("Numerical affinities",o.Factors))SetFight(o with {Factors=!o.Factors});
            if(Switch(id==Slot.Boss?"Replace native boss bar":"Replace focused enemy bar",o.Replace))SetFight(o with {Replace=!o.Replace});
        }
        else
        {
            if(Switch("Stack upwards",o.Reverse))SetFight(o with {Reverse=!o.Reverse});
            int sort=Triple("As sent","Distance","Low HP",o.Sort);
            if(sort>=0)SetFight(o with {Sort=sort});
        }
    }
}
