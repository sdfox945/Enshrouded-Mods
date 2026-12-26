using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text.Json;
using Kiln;
using Kiln.FakeUi;
using Color=System.Drawing.Color;

internal sealed partial class Raster
{
    internal void Part(Bitmap bitmap,float x,float y,float w,float h,float u0,float v0,float u1,float v1,uint tint,bool reverse)
    {
        using var a=new ImageAttributes();
        var col=Ink(tint);
        a.SetColorMatrix(new ColorMatrix{Matrix00=col.R/255f,Matrix11=col.G/255f,Matrix22=col.B/255f,Matrix33=col.A/255f});
        var p=new PointF[]{new(reverse?x+w:x,y),new(reverse?x:x+w,y),new(reverse?x+w:x,y+h)};
        g.DrawImage(bitmap,p,new RectangleF(u0*bitmap.Width,v0*bitmap.Height,(u1-u0)*bitmap.Width,(v1-v0)*bitmap.Height),GraphicsUnit.Pixel,a);
    }
}
static unsafe partial class Driver
{
    static Bitmap? atlas;
    static int uploads,frees,sprites,bad;
    static nint theme;
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static ulong Load(ulong _,void* ptr,nuint len)
    {
        using var s=new UnmanagedMemoryStream((byte*)ptr,(long)len);
        using var b=new Bitmap(s);
        atlas=new Bitmap(b);uploads++;return 74;
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static byte Size(ulong image,uint* w,uint* h)
    {
        *w=(uint)atlas!.Width;*h=(uint)atlas.Height;return 1;
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static void Free(ulong image){if(image==74){atlas!.Dispose();atlas=null;frees++;}}
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static int Nine(ulong image,ThemeNative.NineSlice* o)
    {
        float x=o->X0,y=o->Y0,w=o->X1-x,h=o->Y1-y,u=o->U0,v=o->V0,u1=o->U1,v1=o->V1;
        uint tint=o->Tint;bool flip=(o->Flags&2)!=0;
        if(image!=74 || !(w>0&&h>0&&u>=0&&v>=0&&u<u1&&v<v1&&u1<=1&&v1<=1)){bad++;return 1;}
        sprites++;graphics++;
        raster?.Part(atlas!,x,y,w,h,u,v,u1,v1,tint,flip);
        if(capture!=null)capture.Add(new{x,y,w,h,u,v,u1,v1,tint,flip});
        return 0;
    }
    static void Attach(string dir)
    {
        var f=FakeUiTable.Table;
        f->Base.Base.Base.ImageLoad=&Load;f->Base.Base.Base.ImageFree=&Free;f->Base.Base.Base.ImageSize=&Size;
        theme=(nint)NativeMemory.AllocZeroed((nuint)sizeof(ThemeNative.Table));
        ((ThemeNative.Table*)theme)->DrawNineSlice=&Nine;
        typeof(ThemeNative).GetField("_table",Flags)!.SetValue(null,new Lazy<nint>(()=>theme));
        var art=Field("_art")!;
        var bytes=File.ReadAllBytes(Path.Combine(dir,"assets/embervale.png"));
        var upload=art.GetType().GetMethod("Load",Flags)!;
        var sw=Stopwatch.StartNew();upload.Invoke(art,[bytes]);
        Console.WriteLine($"PNG {bytes.Length} bytes, managed upload {sw.Elapsed.TotalMilliseconds:F3}ms");
        upload.Invoke(art,[bytes]);Require(uploads==1,"one upload despite repeated load");
    }
    static void ReleaseAtlas()
    {
        Require(uploads==1 && frees==1 && sprites>0 && bad==0,$"atlas uploads {uploads} frees {frees} sprites {sprites} invalid {bad}");
        ThemeNative.ResetForTests();NativeMemory.Free((void*)theme);
    }
    static void Gallery(Assembly asm,string dir)
    {

        menuClick(mainMenu,null);Frame();
        var presets=(Array)asm.GetType("EmbervaleHud.Presets")!.GetField("All",Flags)!.GetValue(null)!;
        Call("Use",presets.GetValue(6)!);Frame();Frame();
        bool candidate=presets.Length>=10;
        bool shortRun=Environment.GetEnvironmentVariable("EV_TIMING")=="1";
        if(!candidate){
            if(!shortRun){
               (width,height)=(1920,1080);Frame();Frame();Plan();
               SaveCards("dev13",2);
            }
            Timings(presets,false);return;
        }
        Attach(dir);
        if(Environment.GetEnvironmentVariable("EV_STORM")=="1"){Storm(asm,presets);return;}
        if(shortRun){Timings(presets,true);return;}
        Profiles(asm,presets);
        Shot("art");
        PlayerCases(asm,presets);
        Matrix(presets);
        Timings(presets,true);
        Seed(presets);
        ThemeNative.ResetForTests();
    }
}
