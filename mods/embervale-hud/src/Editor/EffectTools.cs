using Kiln;

namespace EmbervaleHud;

internal sealed partial class PanelEditor
{
    private static readonly EffectSample[] ExamplesStatus=[
        new(Slot.Food,1,268,0),new(Slot.Food,2,18,0),new(Slot.Rested,3,1122,0),
        new(Slot.Benefits,4,174,2),new(Slot.Benefits,5,1,0),new(Slot.Penalties,6,12,1)
    ];
    private static readonly string[] ExamplesNames=["","Meal","Fruit","Rested","Fortified","On the Road","Poison"];
    private readonly (EffectOptions? Prefs,Readout[]? Rows)[] _preview=new (EffectOptions?,Readout[]?)[4];
    private Readout[] PreviewEffects(Slot slot,EffectOptions? prefs)
    {
        int n=(int)slot-(int)Slot.Food;
        prefs??=EffectOptions.Default;
        ref var entry=ref _preview[n];
        if(entry.Prefs!=prefs)
        {
            var rows=Effects.Rows(ExamplesStatus,slot,prefs,0,id=>ExamplesNames[id]);
            entry=(prefs,rows.Length==0?[new("No matching examples","—")]:Array.ConvertAll(rows,r=>r with {Until=long.MaxValue}));
        }
        return entry.Rows!;
    }
    private void SetTimers(EffectOptions options)
    {
        var c=Design[_selected];
        Change(Design.Set(_selected,c with {Timers=options}));
    }
    private void EffectControls(CardState card)
    {
        var id=(Slot)_selected;
        if(!Demand.Effects.Has(id)&&id!=Slot.Shroud)return;
        var t=card.Timers??EffectOptions.Default;
        Section("TIMERS","Clock / seconds / brief");
        int clock=Triple("01:25","85 s","1m 25s",(int)t.Timer);
        if(clock>=0)SetTimers(t with {Timer=(TimeStyle)clock});
        Number(Field.Expiring,"Warn at seconds",t.Seconds,0,600,5);
        if(id==Slot.Shroud)return;
        Section("EFFECTS","Order and filter");
        int sort=Triple("Time left","Name","Level",(int)t.Sort);
        if(sort>=0)SetTimers(t with {Sort=(EffectSort)sort});
        Number(Field.EffectRows,"Rows",t.Rows,1,5);
        if(Switch("Timed only",t.TimedOnly))SetTimers(t with {TimedOnly=!t.TimedOnly});
        if(Switch("Show verified levels",t.Levels))SetTimers(t with {Levels=!t.Levels});
        if(Row()&&Button(18,_y,396,t.Match.Length==0?"Filter effect names":t.Match))
            Ask(Field.Filter,"Filter names or clear to show all",t.Match);
        if(id==Slot.Food)
        {
            Section("ATTACHED ICONS","Visible panels detach");
            for(int k=1;k<=3;k++)
                if(Switch(Element.All[(int)Slot.Food+k].Title,t.Includes(k)))SetTimers(t with {Joined=t.Joined^(1<<(k-1))});
        }
        if(Switch("Grow vertically",t.Down))SetTimers(t with {Down=!t.Down});
        if(Switch("Show effect names",t.Labels))SetTimers(t with {Labels=!t.Labels});
        if(Row()&&Button(18,_y,396,"Icons before wrap • "+t.Columns))SetTimers(t with {Columns=t.Columns%5+1});
        if(Row()&&Button(18,_y,396,"Reset timer controls"))SetTimers(EffectOptions.Default);
    }
}
