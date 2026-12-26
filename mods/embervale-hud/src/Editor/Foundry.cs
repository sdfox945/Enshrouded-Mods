using Kiln;

namespace EmbervaleHud;

// The first 32 cells have six transparent border pixels. Bottom strips have their own gutters.
internal enum Motif
{
    Medal,Pack,Logs,Berries,Boot,Meal,Camp,Tonic,Blade,Shield,Arrows,Skull,Fiend,Sprout,Chest,Tear,
    Helm,Coat,Gloves,Legs,Wheat,Heal,Sun,Fog,Staff,Pick,Mill,Flour,Fox,Scout,Cook,Wing,
    Track,Texture,Rim,Crest,Shade,Badge,Tile,Harm,Good,Plank,Glow,Alert
}
#pragma warning disable KILNX033 // Official Kiln UI kit, isolated here. No direct engine or native calls.
internal sealed class Foundry : IDisposable
{
    internal const string Path="assets/embervale.png";
    private UiImage? _atlas;
    private long _retry;
    internal ModFiles? Files;
    private static readonly UiNineSliceOptions[] Regions=Enum.GetValues<Motif>().Select(Part).ToArray();
    private static readonly UiNineSliceOptions[] Reversed=Regions.Select(o=>new UiNineSliceOptions{Stretch=true,FlipX=true,Source=o.Source}).ToArray();
    private static readonly UiNineSliceOptions Whole=new(){Stretch=true};
    private static UiNineSliceOptions Part(Motif m)
    {
        int i=(int)m;
        (int x,int y,int w,int h)=m switch
        {
            Motif.Track=>(0,1024,1024,94),Motif.Texture=>(4,1126,1016,84),Motif.Rim=>(1,1216,1019,95),
            Motif.Crest=>(0,1312,1024,112),Motif.Shade=>(0,1424,1024,112),
            Motif.Plank=>(1024,1280,512,160),Motif.Glow=>(1536,1280,256,256),Motif.Alert=>(1792,1280,256,256),
            >=Motif.Badge and <=Motif.Good=>(1024+(i-(int)Motif.Badge)*256,1024,256,256),
            _=>(i%8*256,i/8*256,256,256)
        };
        return new(){Stretch=true,Source=((x+.5f)/2048,(y+.5f)/1536,(x+w-.5f)/2048,(y+h-.5f)/1536)};
    }
    internal UiImage? Loaded=>_atlas;
    internal static void Draw(RenderDraw draw,UiImage atlas,Motif id,float x,float y,float w,float h,Color tint)
    {
        if(w<=0||h<=0)return;
        var src=Regions[(int)id].Source;
        draw.ImagePart(atlas,x,y,x+w,y+h,src.U0,src.V0,src.U1,src.V1,tint);
    }
    internal UiImage? Resolve()
    {
        if(_atlas!=null)return _atlas;
        if(Files==null||Environment.TickCount64<_retry)return null;
        _retry=Environment.TickCount64+10000;
        try
        {
            if(Files.Exists(Path))Load(Files.ReadAllBytes(Path));
        }
        catch(IOException){ return null; }
        return _atlas;
    }
    internal void Load(byte[] png)
    {
        if(_atlas!=null)return;
        var image=Ui.LoadImage(png);
        if(image is {Width:2048,Height:1536})_atlas=image;
        else image?.Dispose();
    }
    internal static bool Stamp(UiDraw ui,UiImage? image,UiLayer layer,Motif m,UiRect r,Color tint,bool flip=false)
    {
        if(r.Width<=0||r.Height<=0||tint.A==0)return false;
        return image!=null&&ui.NineSliceImage(image,r.X,r.Y,r.X+r.Width,r.Y+r.Height,(flip?Reversed:Regions)[(int)m],tint,layer);
    }
    public void Dispose(){_atlas?.Dispose();_atlas=null;Files=null;}
}
#pragma warning restore KILNX033

internal sealed partial class PanelEditor
{
    private readonly Foundry _art=new();
    internal void Artwork(ModFiles files)=>_art.Files=files;
    private static Motif Symbol(Slot id)=>id switch
    {
        Slot.Health or Slot.Regen or Slot.LastHit=>Motif.Heal,Slot.Stamina=>Motif.Boot,Slot.Mana or Slot.Breath or Slot.Environment=>Motif.Tear,
        Slot.Held or Slot.Ranged or Slot.Opponents or Slot.Statistics=>Motif.Blade,Slot.Shield=>Motif.Shield,Slot.Arrows=>Motif.Arrows,
        Slot.Spell=>Motif.Staff,Slot.Head=>Motif.Helm,Slot.Body=>Motif.Coat,Slot.Arms=>Motif.Gloves,Slot.Legs=>Motif.Legs,Slot.Feet=>Motif.Boot,
        Slot.Pack=>Motif.Pack,Slot.Storage or Slot.Receipts=>Motif.Chest,Slot.Food=>Motif.Meal,Slot.Rested or Slot.Shelter=>Motif.Camp,
        Slot.Benefits=>Motif.Tonic,Slot.Penalties=>Motif.Skull,Slot.Shroud=>Motif.Fog,Slot.Gliding=>Motif.Wing,
        Slot.Target or Slot.Boss=>Motif.Fiend,Slot.Nearby or Slot.Survivor=>Motif.Scout,Slot.Station=>Motif.Mill,
        Slot.Crop=>Motif.Sprout,Slot.Surface=>Motif.Pick,Slot.Harvest=>Motif.Wheat,Slot.Animal or Slot.Taming=>Motif.Fox,
        _=>Motif.Sun
    };
}
