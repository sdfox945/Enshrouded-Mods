using Kiln;

namespace EmbervaleHud;

// Immutable values. Neither network/config keys nor runtime handles are part of a share.
internal sealed record Skin(string Name, uint Back, uint Front, uint Accent, uint Health, uint Stamina,
    uint Mana, uint Text, int TextSize, int IconSize, int Background, int Foreground, int Border,
    int Radius, int Spacing, bool Contrast, UiFont Font)
{
    internal static readonly Skin[] Themes =
    [
        new("Embervale",0x211d22,0x473b32,0xe4ba7b,0xe68576,0x9ccb89,0x87bfea,0xfff0d6,100,100,93,100,1,8,12,false,UiFont.Game),
        new("Modern",0x0e1c28,0x203744,0x69e5ca,0xf6706c,0x7ddb96,0x6dafff,0xeaf4f4,100,100,97,100,1,12,12,false,UiFont.Default),
        new("Vanilla Inspired",0x162929,0x2f4949,0xe6d496,0xe36352,0x9bd35b,0x62b8df,0xf7f5db,103,110,89,100,2,5,11,false,UiFont.GameBold),
        new("Minimalist",0x07121a,0x1c303d,0xbcd5de,0xea857d,0x8bd1a3,0x88bdf6,0xffffff,94,80,48,100,0,2,6,false,UiFont.Default),
        new("Classic",0x131418,0x30291f,0xbba070,0xe3625d,0x97d387,0x79baf3,0xf5f1e7,100,96,92,100,1,6,10,false,UiFont.Default),
        new("Custom",0x131829,0x29314c,0xfbbd71,0xff9183,0x8ed9b9,0x9fafeb,0xf9f6ed,100,100,93,100,1,10,12,false,UiFont.Default),
        new("Embervale Minimal",0x161923,0x302920,0xe4bb79,0xe75854,0x42c37e,0x4aa4ed,0xfff8ed,95,85,54,100,0,2,7,false,UiFont.Game),
        new("Embervale RPG",0x26160c,0x63381c,0xffcf72,0xdf3026,0x31bd53,0x318efa,0xffedcb,108,108,96,100,2,6,10,false,UiFont.GameBold)
    ];
    // Match appearance by value even when a slider returns to its original setting.
    internal Skin Identify()
    {
        foreach (var theme in Themes)
            if (this == (theme with { Name = Name })) return theme;
        return this;
    }
    internal bool Modified
    {
        get
        {
            if (Name=="Custom") return false;
            foreach(var t in Themes) if(t==this)return false;
            return true;
        }
    }
    internal bool Valid() => Array.Exists(Themes, x => x.Name == Name) && (Back | Front | Accent | Health | Stamina | Mana | Text) <= 0xffffff
        && TextSize is >= 75 and <= 125 && IconSize is >= 60 and <= 150 && Background is >= 0 and <= 100
        && Foreground is >= 30 and <= 100 && Border is >= 0 and <= 4 && Radius is >= 0 and <= 18
        && Spacing is >= 4 and <= 20 && Font is UiFont.Default or UiFont.Game or UiFont.GameBold;
}
internal sealed record CardState(HudPanelLayout Position, int Opacity, bool Locked, Skin? Override, Presentation Mode=Presentation.Card, int Warning=0,EffectOptions? Timers=null,CombatOptions? Combat=null,ShowMode Show=ShowMode.Always,bool Pulse=false,MeterText Numbers=MeterText.Both,FrameStyle? Frame=null,GainStyle? Gains=null,PackStyle? Bag=null)
{
    internal bool Valid() => (Gains?.Valid()??true)&&(Bag?.Valid()??true)&&(Frame?.Valid()??true)&&Enum.IsDefined(Numbers)&&Enum.IsDefined(Show)&&(Combat?.Valid()??true)&&(Timers?.Valid()??true) && Enum.IsDefined(Mode) && Warning is >=0 and <=100 && Opacity is >= 20 and <= 100 && (Override?.Valid() ?? true)
        && Enum.IsDefined(Position.Anchor) && Position.Scale is >= .6f and <= 1.8f
        && Position.OffsetX is >= -8192 and <= 8192 && Position.OffsetY is >= -8192 and <= 8192;
}
internal enum Arrangement { Free, Horizontal, Vertical }
internal enum Alignment { Start, Middle, End }
// Index values are persistent membership bits. Append to this registry, never reorder.
internal sealed record Element(string Id,string Title,int Height,int Category,string Keywords)
{
    internal static readonly Element[] All=[
        new("embervale-hud.dev.resources","Player Resources",174,1,"health mana stamina vitals"),
        new("embervale-hud.dev.character","Character Information",184,2,"level experience skill points progress"),
        new("embervale-hud.health","Health",104,1,"life vitals"),
        new("embervale-hud.stamina","Stamina",104,1,"energy vitals"),
        new("embervale-hud.mana","Mana",104,1,"magic vitals"),
        new("embervale-hud.xp","Experience",104,2,"xp progress"),
        new("embervale-hud.level","Character level",104,2,"level progress character"),
        new("embervale-hud.points","Skill points",104,2,"character points skills"),
        new("embervale-hud.regen","Regeneration",104,1,"health mana stamina restore"),
        new("embervale-hud.progress","Progress alerts",104,2,"experience level notifications"),
        new("embervale-hud.held","Held item",104,3,"equipment durability item held weapon or tool"),
        new("embervale-hud.ranged","Ranged weapon",104,3,"equipment durability bow"),
        new("embervale-hud.shield","Equipped shield",104,3,"equipment durability"),
        new("embervale-hud.head","Head armor",104,3,"equipment durability helmet"),
        new("embervale-hud.coat","Chest armor",104,3,"equipment durability upper"),
        new("embervale-hud.arms","Arm armor",104,3,"equipment durability gloves"),
        new("embervale-hud.legs","Leg armor",104,3,"equipment durability pants"),
        new("embervale-hud.feet","Foot armor",104,3,"equipment durability boots"),
        new("embervale-hud.arrows","Selected arrows",104,3,"ammunition bow ammo"),
        new("embervale-hud.spell","Selected spell",104,3,"charge spell ammo"),
        new("embervale-hud.pack","Backpack",104,4,"inventory used slots capacity"),
        new("embervale-hud.received","Pickup history",298,4,"inventory loot notification pickup last receipt"),
        new("embervale-hud.food","Food effects",246,5,"buff duration occupancy meals"),
        new("embervale-hud.rested","Rested",104,5,"rest buff"),
        new("embervale-hud.buffs","Active buffs",246,5,"status benefits potion effects"),
        new("embervale-hud.debuffs","Debuffs",246,5,"status penalties terrain"),
        new("embervale-hud.shroud","Shroud timer",104,6,"survival fog"),
        new("embervale-hud.oxygen","Oxygen",104,6,"breath swimming"),
        new("embervale-hud.climate","Conditions",104,6,"cold temperature warmth wetness"),
        new("embervale-hud.flight","Gliding",104,6,"stamina glider"),
        new("embervale-hud.shelter","Shelter",104,6,"base comfort resting"),
        new("embervale-hud.environment","Water depth",104,6,"environment diving depth"),
        new("embervale-hud.target","Combat target",104,7,"creature enemy distance aggro status"),
        new("embervale-hud.boss","Boss health",104,7,"enemy elite fight"),
        new("embervale-hud.nearby","Nearby • non-hostile",260,8,"friendly player warning distance"),
        new("embervale-hud.opponents","Visible opponents",260,8,"pvp hostile player"),
        new("embervale-hud.hit","Hit feedback",104,7,"critical damage healing blocked text"),
        new("embervale-hud.totals","Combat statistics",104,7,"direct events health damage healing"),
        new("embervale-hud.storage","Open storage",104,9,"objects chest inventory name occupancy aim after opening last seen"),
        new("embervale-hud.station","Open production",104,9,"objects station crafting remaining progress aim after opening estimated"),
        new("embervale-hud.surface","Surface material",104,9,"objects resource deposit rock exposed mining voxel"),
        new("embervale-hud.crop","Crop stage",104,9,"objects growth planting harvest farming"),
        new("embervale-hud.animal","Farm animal",104,9,"objects pet animal status"),
        new("embervale-hud.survivor","Survivor",104,9,"objects npc survivor"),
        new("embervale-hud.harvest","Harvest target",104,9,"objects resource wood tree vein ore"),
        new("embervale-hud.taming","Taming steps",104,9,"objects wild animals taming")
    ];
    internal static int Count=>All.Length;
    internal static ulong AllMask=>(1UL<<Count)-1;
    internal static readonly CardState[] Defaults=All.Select((_,i)=>new CardState(
        i<2?new(HudAnchor.Center,-190,i==0?-125:115):new(HudAnchor.TopLeft,48+((i-2)/7%3)*435,90+(i-2)%7*120,1,true),
        100,false,null)).ToArray();
}
internal sealed record PanelGroup(bool Locked,bool Hidden,Arrangement Direction,Alignment Align,int Gap,bool Reverse,
    string Name="Group 1",ulong Members=3,Skin? Override=null)
{
    internal static readonly PanelGroup New = new(false,false,Arrangement.Free,Alignment.Start,18,false);
    internal bool Has(int i)=>(Members & (1UL<<i))!=0;
    internal int First=>System.Numerics.BitOperations.TrailingZeroCount(Members);
    internal int Count=>System.Numerics.BitOperations.PopCount(Members);
    internal bool Valid()=>Enum.IsDefined(Direction)&&Enum.IsDefined(Align)&& Gap is >=0 and <=240 &&
        Library.NameOK(Name)&&Count>=2&&(Members & ~Element.AllMask)==0&&(Override?.Valid()??true);
}

// Resources, Character and the first optional group retain the dev.4 JSON shape.
// Extra slots and group arrays are copy-on-write. No untrusted panel ID enters a Kiln operation.
internal sealed record Layout(CardState Resources,CardState Character,Skin Theme,PanelGroup? Group,
    CardState[]? Extra=null,PanelGroup[]? More=null,bool Live=false)
{
    internal CardState this[int i]=>i switch {0=>Resources,1=>Character,_=>Extra!=null && i-2<Extra.Length?Extra[i-2]:Element.Defaults[i]};
    internal Layout Set(int i,CardState value)
    {
        if(this[i]==value)return this;
        if(i==0)return this with {Resources=value};
        if(i==1)return this with {Character=value};
        var items=Element.Defaults[2..];
        Extra?.CopyTo(items,0);
        items[i-2]=value;
        return this with {Extra=items};
    }
    internal Layout At(int i,HudPanelLayout p)=>Set(i,this[i] with {Position=p});
    internal int GroupCount=>Group==null?0:1+(More?.Length??0);
    internal PanelGroup Get(int n)=>n==0?Group!:More![n-1];
    internal PanelGroup? For(int i)
    {
        for(int n=0;n<GroupCount;n++)if(Get(n).Has(i))return Get(n);
        return null;
    }
    internal Layout Replace(PanelGroup? before,PanelGroup? after)
    {
        var groups=new List<PanelGroup>();
        for(int n=0;n<GroupCount;n++)
        {
            var g=Get(n);
            if(g!=before)groups.Add(g);
            else if(after!=null)groups.Add(after);
        }
        if(before==null&&after!=null)groups.Add(after);
        return this with {Group=groups.FirstOrDefault(),More=groups.Count>1?groups.Skip(1).ToArray():null};
    }
    internal Layout Detach(ulong mask)
    {
        var d=this;
        for(int n=0;n<GroupCount;n++)
        {
            var g=Get(n);
            if((g.Members&mask)==0)continue;
            var rest=g with {Members=g.Members&~mask};
            d=d.Replace(g,rest.Count>=2?rest:null);
        }
        return d;
    }
    internal bool Locked(int i)
    {
        if(this[i].Locked)return true;
        if(For(i) is not {} g)return false;
        if(g.Locked)return true;
        for(int n=0;n<Element.Count;n++)if(g.Has(n)&&this[n].Locked)return true;
        return false;
    }
    internal bool Hidden(int i)=>For(i)?.Hidden==true || this[i].Position.Hidden||this[i].Show==ShowMode.Never;
    internal Skin Appearance(int i)=>this[i].Override??For(i)?.Override??Theme;
    internal bool Valid()
    {
        if(Theme?.Valid()!=true||Extra?.Length>Element.Count-2||More!=null&&Group==null)return false;
        for(int i=0;i<Element.Count;i++)if(this[i]?.Valid()!=true)return false;
        ulong taken=0;
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for(int n=0;n<GroupCount;n++)
        {
            var g=Get(n);
            if(g==null||!g.Valid()||!names.Add(g.Name)||(taken&g.Members)!=0)return false;
            taken|=g.Members;
            for(int i=0;i<Element.Count;i++)if(g.Has(i)&&this[i].Position.Anchor!=this[g.First].Position.Anchor)return false;
        }
        return true;
    }
    public bool Equals(Layout? other)
    {
        if(ReferenceEquals(other,this))return true;
        if(other==null||Live!=other.Live||GroupCount!=other.GroupCount||Theme!=other.Theme)return false;
        for(int i=0;i<Element.Count;i++)if(this[i]!=other[i])return false;
        for(int i=0;i<GroupCount;i++)if(Get(i)!=other.Get(i))return false;
        return true;
    }
    public override int GetHashCode()=>HashCode.Combine(Theme,Resources,Character,Group);
}
internal sealed record LayoutProfile(string Name, Layout Design);
internal sealed record Library(int Version, Layout Current, string? Active, LayoutProfile[] Saved)
{
    internal const int MaxProfiles = 32;
    internal int Find(string name) => Array.FindIndex(Saved, p => string.Equals(name, p.Name, StringComparison.OrdinalIgnoreCase));
    internal static bool NameOK(string? name) => name is { Length: > 0 and <= 32 } && name.Trim() == name &&
        name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.') && name.Any(char.IsLetterOrDigit);
    internal bool Valid()
    {
        if (Version != 2 || Current?.Valid() != true || Saved == null || Saved.Length > MaxProfiles) return false;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in Saved)
            if (item == null || !NameOK(item.Name) || Presets.BuiltIn(item.Name) || !names.Add(item.Name) ||
                item.Design?.Valid() != true) return false;
        return Active == null || Saved.Any(x => x.Name == Active && x.Design == Current) || Presets.All.Any(x => x.Name == Active && x.Design == Current);
    }
    internal Library Edit(Layout design)
    {
        if (design == Current) return this;
        int i = Active == null ? -1 : Find(Active);
        if (i < 0) return this with { Current = design, Active = null };
        var copy = (LayoutProfile[])Saved.Clone();
        copy[i] = copy[i] with { Design = design };
        return this with { Current = design, Saved = copy };
    }
    internal Library Select(LayoutProfile p) => this with { Active = p.Name, Current = p.Design };
    internal Library Add(string name, Layout design)
    {
        if (Saved.Length >= MaxProfiles || !NameOK(name) || Presets.BuiltIn(name) || Find(name) >= 0)
            throw new InvalidDataException("Use a unique name or free a profile slot.");
        return this with { Current = design, Active = name, Saved = [.. Saved, new(name, design)] };
    }
    internal Library Rename(int index, string name)
    {
        if (index < 0 || index >= Saved.Length || !NameOK(name) || Presets.BuiltIn(name) || (Find(name) >= 0 && Find(name) != index))
            throw new InvalidDataException("Choose a unique profile name.");
        var copy = (LayoutProfile[])Saved.Clone();
        copy[index] = copy[index] with { Name = name };
        return this with { Saved = copy, Active = Active == Saved[index].Name ? name : Active };
    }
    internal Library Delete(int i)
    {
        if (i < 0 || i >= Saved.Length) throw new InvalidDataException("Select a custom profile.");
        return this with { Saved = [.. Saved[..i], .. Saved[(i + 1)..]], Active = Active == Saved[i].Name ? null : Active };
    }
}
internal static class Presets
{
    internal static CardState Card(HudAnchor a,float x,float y,float s=1,bool hidden=false)=>
        new(new(a,x,y,s,hidden),100,false,null);
    private static LayoutProfile Make(string title,int skin,params (Slot id,HudAnchor at,float x,float y,float size,Presentation mode,ShowMode show,int warn)[] parts)
    {
        var d=new Layout(Card(HudAnchor.Center,-190,-125,1,true),Card(HudAnchor.Center,-190,115,1,true),Skin.Themes[skin],null);
        foreach(var p in parts)
            d=d.Set((int)p.id,Card(p.at,p.x,p.y,p.size) with {Mode=p.mode,Show=p.show,Warning=p.warn});
        if(title.Contains(" • ",StringComparison.Ordinal))
            d=d.Set((int)Slot.Food,d[(int)Slot.Food] with {Timers=new(Joined:7)});
        return new(title,d);
    }
    private const HudAnchor TL=HudAnchor.TopLeft,BL=HudAnchor.BottomLeft,BR=HudAnchor.BottomRight,
        TC=HudAnchor.TopCenter,BC=HudAnchor.BottomCenter,MR=HudAnchor.MiddleRight,ML=HudAnchor.MiddleLeft;
    private const Presentation Compact=Presentation.Compact,Numeric=Presentation.Numeric,Bar=Presentation.Horizontal,
        Floating=Presentation.Floating,Icon=Presentation.Icon,CardStyle=Presentation.Card;
    private const ShowMode Always=ShowMode.Always,Context=ShowMode.Context,Hold=ShowMode.Demand,Explore=ShowMode.Explore,Fight=ShowMode.Combat;
    internal static readonly LayoutProfile[] All=[
        new("Classic",new(Card(HudAnchor.Center,-190,-125),Card(HudAnchor.Center,-190,115),Skin.Themes[4],null)),
        Make("Embervale",0,(Slot.Resources,BL,40,-118,.75f,Compact,Always,20),
            (Slot.Character,TL,40,160,.75f,Compact,Always,0)),
        Make("Minimalist",3,(Slot.Health,BL,42,-156,.82f,Numeric,Context,20),
            (Slot.Stamina,BL,42,-63,.82f,Floating,Context,15),
            (Slot.Mana,BR,-42,-100,.82f,Numeric,Fight,15),
            (Slot.Experience,TL,42,165,.75f,Compact,Hold,0)),
        Make("Adventurer",2,(Slot.Resources,BL,35,-98,.92f,Compact,Always,20),
            (Slot.Gliding,BR,-35,-100,.86f,Bar,Context,18),
            (Slot.Shroud,TC,0,120,.88f,Bar,Context,0),
            (Slot.Breath,TC,0,230,.88f,Bar,Always,18),
            (Slot.Climate,MR,-36,0,.83f,Compact,Always,0),
            (Slot.Shelter,ML,36,-35,.8f,Compact,Always,0),
            (Slot.Pack,TL,36,170,.82f,Compact,Explore,15),
            (Slot.Crop,ML,36,70,.82f,Compact,Explore,0),
            (Slot.Surface,ML,36,175,.82f,Compact,Explore,0)),
        Make("Combat",1,(Slot.Resources,BL,36,-95,1,Bar,Always,25),
            (Slot.Boss,TC,0,123,1,Bar,Always,0),(Slot.Target,ML,36,-27,.9f,CardStyle,Always,0),
            (Slot.LastHit,MR,-36,-22,.88f,Compact,Always,0),(Slot.Statistics,BR,-36,-103,.88f,Compact,Always,0),
            (Slot.Arrows,BR,-36,-211,.82f,Icon,Fight,0),(Slot.Penalties,TL,36,155,.83f,Compact,Always,0)),
        Make("Multiplayer",1,(Slot.Nearby,TL,35,155,.92f,CardStyle,Always,25),
            (Slot.Opponents,ML,35,25,.87f,CardStyle,Always,0),
            (Slot.Resources,BL,35,-99,.86f,Compact,Always,20),
            (Slot.Target,MR,-30,100,.85f,Compact,Always,0),
            (Slot.Boss,TC,0,130,.85f,Bar,Always,0)),
        Make("Detailed",0,(Slot.Resources,TL,32,12,.86f,CardStyle,Always,25),
            (Slot.Character,TL,32,550,.86f,CardStyle,Always,0),
            (Slot.Food,TL,32,176,.83f,Compact,Always,0),
            (Slot.Rested,TL,32,727,.83f,Compact,Always,0),
            (Slot.Held,BL,32,-120,.83f,Bar,Always,18),
            (Slot.Benefits,MR,-32,-103,.73f,Compact,Always,0),
            (Slot.Penalties,MR,-32,94,.73f,Compact,Always,0),
            (Slot.Pack,BR,-32,-24,.85f,Compact,Always,15),
            (Slot.Receipts,BR,-32,-124,.75f,Compact,Always,0),
            (Slot.Shroud,TC,0,125,.85f,Bar,Context,0),
            (Slot.Progress,TC,0,229,.75f,Floating,Always,0),
            (Slot.Station,BC,0,-167,.82f,CardStyle,Always,0),
            (Slot.Storage,BC,0,-267,.82f,CardStyle,Always,0)),
        Signature("Embervale • HUD",0,1.1f),Signature("Embervale • Minimal",6,.94f),Signature("Embervale • RPG",7,1.15f)
    ];
    private static LayoutProfile Signature(string title,int theme,float scale)
    {
        var preset=Make(title,theme,
            (Slot.Resources,TL,16,8,scale,CardStyle,Always,20),
            (Slot.Food,TL,42,12+scale*174,.90f,Icon,Always,0),
            (Slot.Held,BL,27,-36,.98f,Compact,Always,18),
            (Slot.Pack,BR,-20,-29,1,Compact,Always,15),
            (Slot.Receipts,BR,-20,-144,.97f,Compact,Always,0),
            (Slot.Shroud,TC,0,108,.82f,Bar,Context,0),
            (Slot.Boss,TC,0,205,1.08f,theme==6?Compact:Bar,Always,0),
            (Slot.Target,TC,0,330,.90f,theme==6?Compact:Bar,Always,0),
            (Slot.Station,BC,0,-300,.84f,Compact,Always,0),
            (Slot.Storage,BC,0,-207,.84f,Compact,Always,0),
            (Slot.Breath,MR,-19,-80,.87f,Bar,Always,18),
            (Slot.LastHit,MR,-19,16,.85f,Floating,Fight,0));
        var view=preset.Design;
        view=view.Set(0,view[0] with {Frame=new(XpText:theme==7,Thickness:theme==6?21:27)});
        if(theme==7)view=view.Set((int)Slot.Pack,view[(int)Slot.Pack] with {Bag=new(Meter:true)});
        return preset with {Design=view};
    }
    internal static bool BuiltIn(string name)=>Array.Exists(All,x=>name.Equals(x.Name,StringComparison.OrdinalIgnoreCase));
}
internal enum Backdrop { Grid, Game, GameGrid }
internal enum DockSide2B { Floating, Left, Right }
internal sealed record ToolPrefs(int Version = 1, Backdrop Background = Backdrop.Grid, bool Advanced = false,
    int GridAlpha = 72, int GridSize = 40, int Distance = 10, bool Guides = true, bool GridSnap = false, int Nudge = 1,
    int Zoom = 100, DockSide2B Dock = DockSide2B.Right, float X = .94f, float Y = .5f, bool Collapsed = false,
    bool Hints = true, bool SafeArea = true, bool MapGuide = false, bool NativeGuide = false,
    uint Fine=0xa0c7cf,uint Major=0xe8f5ef,uint Center=0xfac574,uint Snap=0x5dffdd,int Weight=1,bool Outline=true)
{
    internal bool Valid() => Version == 1 && (Fine|Major|Center|Snap)<=0xffffff && Weight is >=1 and <=5 && Enum.IsDefined(Background) && Enum.IsDefined(Dock) &&
        X is >= 0 and <= 1 && Y is >= 0 and <= 1 && Zoom is >= 75 and <= 140 &&
        GridAlpha is >= 0 and <= 100 && GridSize is >= 8 and <= 160 && Distance is >= 1 and <= 40 && Nudge is >= 1 and <= 100;
}
internal sealed record EditState(Library Book, bool Samples);
internal sealed record Share(int Version, string Name, Layout Design);
