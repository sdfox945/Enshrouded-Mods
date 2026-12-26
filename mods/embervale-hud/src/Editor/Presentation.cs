using Kiln;
using System.Globalization;
namespace EmbervaleHud;

// Slot indices are also persistent membership bits. Never insert or reorder.
internal enum Slot
{
    Resources,Character,Health,Stamina,Mana,Experience,Level,Points,Regen,Progress,
    Held,Ranged,Shield,Head,Body,Arms,Legs,Feet,Arrows,Spell,Pack,Receipts,
    Food,Rested,Benefits,Penalties,Shroud,Breath,Climate,Gliding,Shelter,Environment,
    Target,Boss,Nearby,Opponents,LastHit,Statistics,
    Storage,Station,Surface,Crop,Animal,Survivor,Harvest,Taming
}
internal enum MeterText { Both,Current,Maximum,Percent,Combined,Hidden }
internal enum Presentation { Card,Compact,Floating,Numeric,Icon,Horizontal,Vertical,Adjacent }
internal sealed record Readout(string Label,string Value,float Fraction=-1, bool FullWarning=false, long Until=long.MaxValue,bool Alert=false)
{
    internal uint Item {get;init;}
    internal long Amount {get;init;}
    internal long Born {get;init;}
    internal string? Compact {get;init;}
    internal string? Rank {get;init;}
    internal string? Timer {get;init;}
    internal string? Free {get;init;}
    internal string? Percent {get;init;}
    internal Encounter? Encounter {get;init;}
    private string? CombinedText {get;init;}
    private string? CurrentText {get;init;}
    private string? MaxText {get;init;}
    private string? PercentText {get;init;}
    internal string Format(MeterText mode)=>mode switch
    {
        MeterText.Hidden=>"",MeterText.Combined=>CombinedText??Value,
        MeterText.Current=>CurrentText??Value,
        MeterText.Maximum=>MaxText??(CurrentText==null?Value:"—"),
        MeterText.Percent=>PercentText??(CurrentText==null?Value:"—"),
        _=>Value
    };
    internal static Readout? Meter(string label,int? current,int? max)
    {
        if(current is not >=0)return null;
        string value=current.Value.ToString("N0");
        if(max is not >0)return new(label,value){CurrentText=value};
        string bound=max.Value.ToString("N0");
        float ratio=Math.Clamp((float)current.Value/max.Value,0,1);
        return new(label,value+" / "+bound,ratio){CurrentText=value,MaxText=bound,PercentText=ratio.ToString("P0"),CombinedText=value+" / "+bound+"   "+ratio.ToString("P0")};
    }
    internal bool Warn(int percent)=>percent>0&&Fraction>=0&&
        (FullWarning?Fraction>=1-percent*.01f:Fraction<=percent*.01f);
}


internal sealed partial class PanelEditor
{
    private static readonly string[] Formats=["Card","Compact","Floating","Numeric","Icon","Horizontal","Vertical","Native edge"];
    private void PanelOptions(Layout layout,CardState state)
    {
        Section("PRESENTATION","Independent of style");
        for(int i=0;i<Formats.Length;i+=2)
        {
            if(!Row())continue;
            for(int j=i;j<i+2;j++)
            {
                bool canAnchor=_selected is >=(int)Slot.Health and <=(int)Slot.Mana&&layout.For(_selected)==null;
                if(Button(18+(j-i)*201,_y,195,Formats[j],(int)state.Mode==j,enabled:j!=(int)Presentation.Adjacent||canAnchor))
                    Change(layout.Set(_selected,state with {Mode=(Presentation)j}));
            }
        }
        if(state.Mode==Presentation.Adjacent)Section("NATIVE EDGE","Falls back to slot");
        if(_selected==(int)Slot.Pack||_selected is 0 or >=2 and <=4 || _selected is >=(int)Slot.Held and <=(int)Slot.Feet)
        {
            Number(Field.Warn,_selected==(int)Slot.Pack?"Warn if free below":"Warn if low",state.Warning,0,100,5,true);
            if(state.Warning==0)Section("WARNINGS","0 turns warnings off");
        }
        if(_selected<=5||_selected is >=(int)Slot.Held and <=(int)Slot.Feet||
           _selected is (int)Slot.Gliding or (int)Slot.Breath or (int)Slot.Climate)
        {
            Section("METER TEXT","When a reading supports it");
            for(int i=0;i<4;i+=2)
            {
                if(!Row())continue;
                if(Button(18,_y,195,i==0?"Current / max":"Maximum",(int)state.Numbers==i))
                    Change(layout.Set(_selected,state with {Numbers=(MeterText)i}));
                if(Button(219,_y,195,i==0?"Current":"Percent",(int)state.Numbers==i+1))
                    Change(layout.Set(_selected,state with {Numbers=(MeterText)(i+1)}));
            }
        }
        if(_selected<=5&&Row())
        {
            if(Button(18,_y,195,"Values + %",state.Numbers==MeterText.Combined))Change(layout.Set(_selected,state with {Numbers=MeterText.Combined}));
            if(Button(219,_y,195,"Hide numbers",state.Numbers==MeterText.Hidden))Change(layout.Set(_selected,state with {Numbers=MeterText.Hidden}));
        }
        if(_selected==0)FrameControls(layout,state);
        EffectControls(state);
        BattleControls(state);
        Visibility(layout,state);
        Section("CATEGORIES","Filter the list");
        int picked=Triple("Equipment","Inventory","All",_category switch{3=>0,4=>1,0=>2,_=>-1});
        if(picked>=0){_category=picked==2?0:picked+3;_search="";_scroll=0;}
        if(Row())
        {
            if(Button(18,_y,195,"Effects",_category==5)){_category=5;_search="";_scroll=0;}
            if(Button(219,_y,195,"Survival",_category==6)){_category=6;_search="";_scroll=0;}
        }
        if(Row())
        {
            if(Button(18,_y,195,"Combat",_category==7)){_category=7;_search="";_scroll=0;}
            if(Button(219,_y,195,"Players",_category==8)){_category=8;_search="";_scroll=0;}
        }
        if(Row()&&Button(18,_y,396,"Objects",_category==9)){_category=9;_search="";_scroll=0;}
        InventoryControls(state);
        if(Switch("Live HUD on startup",layout.Live))Change(layout with {Live=!layout.Live});

    }

    // Examples are confined to a captured editor screen. Game presentation never requests these rows.
    private static readonly Readout?[] Examples=[
        new("Character","Kelaren"),null,Readout.Meter("Health",840,1000),Readout.Meter("Stamina",168,240),
        Readout.Meter("Mana",95,150),Readout.Meter("Experience",3240,5000),new("Level","24"),
        new Readout("Available skill points","4"){Compact="+4"},new("HP / STA / MP per 5 s","8   12   4"),new("Experience change","+120"),
        new("Held item","Wood Logs"),Readout.Meter("Ranged weapon",145,160),Readout.Meter("Shield",23,110),
        Readout.Meter("Head armor",80,100),Readout.Meter("Chest armor",90,100),Readout.Meter("Arm armor",77,100),
        Readout.Meter("Leg armor",90,100),Readout.Meter("Foot armor",84,100),new("Selected arrows","36 held"),
        new("Selected spell","8 held"),new Readout("Backpack","21 / 168  •  147 free",.125f,true){Compact="21 / 168",Free="147 free",Percent="13%"},new("Picked up","2 × Example item"),
        null,null,null,null,new("In Shroud","1:32",.36f),Readout.Meter("Oxygen (s)",20,30),Readout.Meter("Wet • Heat",50,90),Readout.Meter("Gliding stamina",135,200),new("Sheltered","Comfort 16"),new("Water depth","2.4 m"),
        null,null,null,null,new("Critical • Damage","Dealt 214"),new("7 events • 2 crit","892 dmg   96 heal"),
        new("Example chest","Seen • 6 / 16 slots",.375f),new("Example station","Est. 02:15",.64f),new("Surface","2.9 m"),
        new("Crop","Stage 2/4"),new("Farm animal","Young • Hungry"),new("Example NPC","Survivor"),new("Example tree","Wood • Harvestable"),new("Taming steps","2 / 4")
    ];
    private static readonly Slot[] CharacterRows=[Slot.Level,Slot.Points,Slot.Experience];
}
