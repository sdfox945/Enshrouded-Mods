using Kiln;
using Kiln.FakeUi;
using System.Diagnostics;
using System.Reflection;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;

static unsafe partial class Driver
{
    const string Id="embervale-hud", A="embervale-hud.dev.resources", C="embervale-hud.dev.character";
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
    static ulong clock=600;
    static UiDraw ui=UiEngine.DrawContext;
    static object editor=null!;
    static UiScreen screen=null!;
    static Action<UiDraw,HudArrangement,Vector2?,bool,bool> process=null!;
    static int width=1600,height=900;
    static float dpi=1;
    static void Tap(float x,float y){Frame(x,y,true);Frame();}
    static void Row(int row,float localX)=>Tap(1136+localX,169+42*row);
    static void Tab(int t)=>Tap(1192+84*t,97);
    static void Key(UiKey key){FakeUiTable.Pressed.Add(key);Frame();FakeUiTable.Pressed.Clear();Frame();}
    static void Esc(){UiEngine.Key(new UiNative.Key{Size=(uint)sizeof(UiNative.Key),Vk=0x1b,Down=1,Captured=1});Frame();}
    static void Value(string s)
    {
        Require((bool)Field("_dialog")!,"field active");
        editor.GetType().GetField("_value",Flags)!.SetValue(editor,s);
        Tap(925,Field("_field")!.ToString() is "X" or "Gap"?561:627);
        Require(!(bool)Field("_dialog")!,"accepted value "+s);
    }
    static void Pad(PadButtons b)
    {
        object?[] a=[ui,new PadState(0,true,b,default,default,0,0),new Vector2(100,100),false];
        Call("HandlePad",a);
    }
    static void MeasureFrames(string label,Action action)
    {
        for(int i=0;i<120;i++)action();
        var data=new double[900];
        long bytes=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<data.Length;i++)
        {
            long tick=Stopwatch.GetTimestamp();action();
            data[i]=Stopwatch.GetElapsedTime(tick).TotalMicroseconds;
        }
        long alloc=GC.GetAllocatedBytesForCurrentThread()-bytes;
        Array.Sort(data);
        Console.WriteLine($"TIME {label} median={data[450]:F2}us p95={data[854]:F2}us peak={data[^1]:F2}us alloc={alloc/900}B/op");
    }
    static List<object>? capture;
    static Raster? raster;
    static string outdir="";
    static void Require(bool ok,string label)
    {
        if(!ok)throw new Exception(label);
        Console.WriteLine("PASS "+label);
    }
    static object? Field(string n)=>editor.GetType().GetField(n,Flags)!.GetValue(editor);
    static void Call(string n,params object?[] args)=>editor.GetType().GetMethod(n,Flags)!.Invoke(editor,args);
    static HudPanelSnapshot Panel(string id,string owner=Id)=>Hud.Panels.Single(p=>p.ModId==owner&&p.Id==id);
    static void Plan()
    {
        ui.Frame=new UiNative.Frame{Number=++clock,Width=width,Height=height,DpiScale=dpi,Size=(uint)sizeof(UiNative.Frame)};
        HudPanels.Plan(new UiViewport(width,height,1),clock,false);
    }
    static void Draw(float x=-1,float y=-1,bool press=false,bool held=false)
    {
        Plan();
        process(ui,(HudArrangement)Field("_edit")!,new Vector2(x,y),press,held);
    }
    static void Click(float x,float y){Draw(x,y,true,true);if(screen.IsOpen)Draw();}
    static void Shot(string n)
    {
        capture=[];
        using var buffer=new Raster(width,height);
        raster=buffer;
        Draw();
        raster=null;
        buffer.Save(Path.Combine(outdir,n+".png"));
        File.WriteAllText(Path.Combine(outdir,n+".json"),JsonSerializer.Serialize(capture));
        Require(capture.Count>60,"editor draw trace "+n+" commands "+capture.Count);
        capture=null;
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static void Rect(uint layer,float x,float y,float right,float bottom,uint color,float round,float line)
    {rects++;raster?.Box(x,y,right,bottom,color,round,line);if(capture!=null)capture.Add(new{layer,x,y,right,bottom,color,round,line});}
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static void Text(uint layer,float x,float y,uint color,float size,float wrap,NativeStr text)
    {texts++;raster?.DrawText(text.ToString(),x,y,color,size);if(capture!=null)capture.Add(new{layer,x,y,color,size,text=text.ToString()});}
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static void Measure(NativeStr s,float size,float* w,float* h){*w=raster==null?s.Len*size*.48f:raster.Size(s.ToString(),size).Width;*h=size;}

    static float mx,my;
    static bool heldButton, covered;
    static delegate* unmanaged[Cdecl]<ulong, void*, void> menuClick;
    static ulong mainMenu,pauseMenu,nextMenu=400;
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static byte Pointer(UiNative.Pointer* p)
    {
        p->X=mx;p->Y=my;p->Flags=UiNative.PointerValid;p->Held=heldButton?1u:0u;return 1;
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static int ReadScreen(UiNative.Screen* state)
    {
        state->Available=1;
        state->UiState=(byte)(covered?GameUiState.Play:GameUiState.PreGame);
        state->HudScreen=(byte)HudScreen.InGame;
        return 0;
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static int Add(ulong nativeOwner,uint location,int order,NativeStr text,delegate* unmanaged[Cdecl]<ulong, void*,void> callback,void* user,ulong* handle)
    {
        *handle=++nextMenu;
        if(text.ToString()=="Embervale HUD Editor")
        {
            menuClick=callback;
            if(location==(uint)MenuLocation.MainMenu)mainMenu=*handle;else pauseMenu=*handle;
        }
        return 0;
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static byte Window(NativeStr title,byte* open,uint flags)=>title.ToString().StartsWith("Embervale HUD Editor")?(byte)1:(byte)0;
    static void Frame(float x=0,float y=0,bool held=false,string? save=null)
    {
        mx=x;my=y;heldButton=held;
        using var buffer=save==null?null:new Raster(width,height);
        raster=buffer;
        UiEngine.Frame(new UiNative.Frame{Size=(uint)sizeof(UiNative.Frame),Number=++clock,DeltaSeconds=1/60f,
            Width=width,Height=height,DpiScale=dpi,Capturing=(byte)(screen.IsOpen?1:0)});
        if(save!=null)buffer!.Save(Path.Combine(outdir,save+".png"));
        raster=null;
    }
    private delegate object Decoder(ref NetReader reader);
    private static void Transport(Assembly asm)
    {
        var decode=asm.GetType("EmbervaleHud.OwnReply")!.GetMethod("Decode",Flags)!.CreateDelegate<Decoder>();
        for(int effects=0;effects<4;effects++)
        {
            var w=new NetWriter();
            w.UInt32(12).UInt32(44).UInt64(1UL<<22).Byte(0).Byte((byte)effects);
            for(int i=0;i<effects;i++)w.Byte(22).UInt32(9).Int32(4).Int32(1);
            var bytes=w.WrittenSpan.ToArray();
            var exact=new NetReader(bytes);
            Require(decode(ref exact)!=null&&exact.End,"unframed effect payload "+effects);
            int pad=(4-bytes.Length%4)%4;
            var aligned=new NetReader(bytes.Concat(new byte[pad]).ToArray());
            Require(decode(ref aligned)!=null&&aligned.End,"game transport alignment "+pad);
            foreach(var tail in new[]{new byte[4],new byte[]{1},new byte[(pad+1)%4]})
            {
                if(tail.Length==0)continue;
                var bad=new NetReader(bytes.Concat(tail).ToArray());
                try{decode(ref bad);throw new Exception("Unbounded padding accepted");}catch(InvalidDataException){}
                Require(true,"malformed tail refused");
            }
        }
    }
    static void Main(string[] args)
    {
        outdir=args[0];
        var profile=Path.Combine(outdir,"profile");
        Directory.CreateDirectory(profile);
        Environment.SetEnvironmentVariable("KILN_ROOT",profile);
        FakeUiTable.Install();
        var fake=new FakeUiTable.Backend();
        Backend.Current=new HudReflectionBackend(fake,FakeHudTypes.Default);
        UiNative.ResetForTests();
        RenderNative.ResetForTests();
        KilnPaths.Config=profile;
        UiEngine.EnsureStarted();
        UiEngine.HudReady=true;
        HudLayouts.ResetForTests(); HudLayouts.Load();
        FakeUiTable.Table->Base.DrawRectIn=&Rect;
        FakeUiTable.Table->Base.DrawTextIn=&Text;
        FakeUiTable.Table->Base.Base.Base.TextSize=&Measure;

        FakeUiTable.Table->Base.Base.Base.MenuAdd=&Add;
        FakeUiTable.Table->Base.Base.Base.Begin=&Window;
        FakeUiTable.Table->Base.Base.Base.GetScreen=&ReadScreen;
        var drag=new UiNative.TableDrag{PointerFn=&Pointer};
        UiNative.DragOverride=&drag;
        var other=HostAccess.CreateContext(new ModInfo("enemy-weakness-hud","Enemy Weakness HUD fixture","1",profile),504,profile);
        var owner=HostAccess.CreateContext(new ModInfo(Id,"Embervale","1",profile),505,profile);
        HostAccess.Current=other;
        var foreign=Hud.Panel(A,new(){Title="Foreign panel",Width=77,Height=59});
        Plan();
        if(args[2]=="first")
        {
            using var third=Hud.BeginArrangement()!;
            Require(third.SetLayout(Panel(A,"enemy-weakness-hud"),new(HudAnchor.BottomRight,-88,-29,1.1f,true))&&third.Apply(),"foreign seed");
            HudLayouts.Flush();
        }
        var original=Panel(A,"enemy-weakness-hud").Layout;
        var asm=Assembly.LoadFrom(Path.GetFullPath(args[1]));

        if(args[2]=="transport"){Transport(asm);return;}
        if(args[2]=="data"){CheckData.Run(asm,profile,Path.Combine(outdir,"store"));return;}
        var type=asm.GetType("EmbervaleHud.PanelEditor",true)!;
        HostAccess.Current=owner;
        editor=Activator.CreateInstance(type,Flags,null,[profile,true],null)!;
        screen=(UiScreen)Field("_screen")!;
        process=type.GetMethod("Process",Flags)!.CreateDelegate<Action<UiDraw,HudArrangement,Vector2?,bool,bool>>(editor);
        Require(!screen.IsOpen && !Hud.IsArranging && Hud.Panels.Count==1 && !(bool)Field("_listening")!,"no disabled panels or draw subscription");
        string path=Path.Combine(profile,"layouts-v2.json");
        string mode=args[2];
        Require(mainMenu!=0 && pauseMenu!=0 && mainMenu!=pauseMenu,"menu registration");
        HostAccess.Current=owner;
        if(mode=="gallery"){Gallery(asm,Path.GetDirectoryName(args[1])!);}
        else if(mode=="presets")
        {
            Call("RegisterBindings");
            var key=KeyBindings.Find("embervale-hud.reveal")!;
            Require(key.KeyboardKey.IsNone&&key.PadKey.IsNone&&!key.Consume,"bindings start unassigned and passive");
            menuClick(mainMenu,null);Frame();
            string[] names=["Classic","Embervale","Minimalist","Adventurer","Combat","Multiplayer","Detailed"];
            for(int i=0;i<names.Length;i++)
            {
                Tab(3);Row(1+i/2,i%2==0?96:300);
                Frame(save:"preset-"+names[i]);
                Key(UiKey.F);Frame(save:"canvas-"+names[i]);Key(UiKey.F);
                Require(Field("_draft")!.ToString()!.Contains("Active = "+names[i]),"selected "+names[i]);
                var shown=Hud.Panels.Where(p=>p.ModId==Id&&!p.Layout.Hidden).ToArray();
                Require(shown.Length>=2,"eligible preset elements "+names[i]);
                foreach(var v in new(int w,int h)[]{(1280,720),(1024,768),(3440,1440),(5120,1440),(1600,900)})
                {
                    (width,height)=v;Frame();Frame();var rects=Hud.Panels.Where(p=>p.ModId==Id&&!p.Layout.Hidden).Select(s=>s.Rect).ToArray();
                    bool clean=true;
                    for(int j=0;j<rects.Length;j++)
                    {
                        var b=rects[j];clean&=b.Width>0&&b.X>=-.01&&b.Y>=-.01&&b.X+b.Width<=width+.01&&b.Y+b.Height<=height+.01;
                        for(int k=0;k<j;k++)
                        {
                            var a=rects[k];
                            if(a.X<b.X+b.Width&&b.X<a.X+a.Width&&a.Y<b.Y+b.Height&&b.Y<a.Y+a.Height)clean=false;
                        }
                    }
                    Require(clean,"no preset collisions "+names[i]+" "+v);
                }
            }
            Esc();Require(!File.Exists(path),"preset carousel cancelled");
        }
        else if(mode=="objects")
        {
            menuClick(mainMenu,null);Frame();
            Row(0,86);Value("Crop stage");Row(2,90);Row(2,280);Row(4,84);
            Require(!Panel("embervale-hud.crop").Layout.Hidden,"crop controls");
            Row(0,86);Value("Open storage");Row(2,90);Row(2,280);Row(6,70);
            Require(!Panel("embervale-hud.storage").Layout.Hidden,"storage selection");
            Row(0,86);Value("Harvest target");Row(2,90);Row(2,280);Row(5,70);Frame(save:"inspection");
            Tap(1440,841);HudLayouts.Flush();
            using var doc=JsonDocument.Parse(File.ReadAllBytes(path));
            var extras=doc.RootElement.GetProperty("Current").GetProperty("Extra");
            Require(!extras[36].GetProperty("Position").GetProperty("Hidden").GetBoolean()&&extras.GetArrayLength()>=43,"complete layout registry round trip");
            Require(!(bool)Field("_listening")!,"editing alone enables no scanner");
        }
        else if(mode=="combat")
        {
            menuClick(mainMenu,null);Frame();Row(0,117);Value("Nearby");Row(2,95);Row(2,300);Row(4,89);
            Require(!Panel("embervale-hud.nearby").Layout.Hidden,"authorized frame preview");
            Key(UiKey.PageDown);Frame(save:"nearby");
            Key(UiKey.PageUp);Tab(0);Row(0,117);Value("Hit feedback");Row(2,95);Row(2,300);Key(UiKey.PageDown);
            Frame(save:"hit-style");Tab(0);Row(0,117);Value("Boss");Row(2,95);Row(2,300);
            Frame(save:"boss");Tap(1470,841);HudLayouts.Flush();
            var d=JsonDocument.Parse(File.ReadAllBytes(path)).RootElement.GetProperty("Current");
            Require(!d.GetProperty("Extra")[31].GetProperty("Position").GetProperty("Hidden").GetBoolean(),"boss slot persists");
            Require(!(bool)Field("_listening")!,"no opt-in from editing combat");
        }
        else if(mode=="effects")
        {
            menuClick(mainMenu,null);Frame();
            Row(0,88);Value("Food effects");Row(2,64);Row(2,290);Row(4,64);
            Require(!Panel("embervale-hud.food").Layout.Hidden,"food enabled alone");
            Key(UiKey.PageDown);
            void Go(int domainRow,float x)=>Row(domainRow-(int)Field("_scroll")!,x);
            Go(19,211);Go(20,390);Go(22,210);Go(24,350);Go(25,350);
            Frame(save:"timers");
            Tap(1475,843);HudLayouts.Flush();
            using var doc=JsonDocument.Parse(File.ReadAllBytes(path));
            var settings=doc.RootElement.GetProperty("Current").GetProperty("Extra")[20].GetProperty("Timers");
            Require(settings.GetProperty("Seconds").GetInt32()==35&&settings.GetProperty("Timer").GetInt32()==1&&
                settings.GetProperty("Sort").GetInt32()==1&&settings.GetProperty("TimedOnly").GetBoolean()&&
                !settings.GetProperty("Levels").GetBoolean(),"timer settings persisted");
        }
        else if(mode=="player")
        {
            menuClick(mainMenu,null);Frame();
            Row(0,344);Row(2,70);Row(2,286);
            Require((int)Field("_selected")! == 2 && !Panel("embervale-hud.health").Layout.Hidden,"health slot discovered and shown");
            Key(UiKey.PageDown);
            void Go(int domainRow,float x)=>Row(domainRow-(int)Field("_scroll")!,x);
            // Simple mode, two unfiltered entries. Presentation follows the advanced help line.
            for(int i=0;i<8;i++)
            {
                Go(15+i/2,i%2==0?90:290);
                var draft=type.GetProperty("Design",Flags)!.GetValue(editor)!;
                var panel=draft.GetType().GetProperty("Item",Flags)!.GetValue(draft,[2])!;
                Require(Convert.ToInt32(panel.GetType().GetProperty("Mode",Flags)!.GetValue(panel))==i,"independent presentation "+i);
            }
            Go(18,90);Go(19,390);Frame(save:"live-options");
            Key(UiKey.PageDown);Row((int)Field("_slots")!-1,355);
            Tab(0);Row(0,120);Value("Backpack");
            Row(2,120);Row(2,290);Frame(save:"inventory");
            Require(!Panel("embervale-hud.pack").Layout.Hidden,"inventory searchable");
            Tap(1450,842);HudLayouts.Flush();
            using var doc=JsonDocument.Parse(File.ReadAllBytes(path));
            var d=doc.RootElement.GetProperty("Current");
            Require(d.GetProperty("Live").GetBoolean(),"persistent opt-in");
            Require(d.GetProperty("Extra")[0].GetProperty("Warning").GetInt32()==5,"warning persisted");
            Require(d.GetProperty("Extra")[0].GetProperty("Mode").GetInt32()==6,"vertical independent of theme");
            Require((bool)Field("_listening")!,"live startup flag enables render");
            Call("SetMaster",false);Require(Hud.Panels.Count==1,"master removes all live handles");
        }
        else if(mode=="player-restart")
        {
            var ft=asm.GetType("EmbervaleHud.PlayerFeed",true)!;
            var live=Activator.CreateInstance(ft,Flags,null,[null],null)!;
            Call("Attach",live);
            Require((bool)Field("_listening")! && (bool)ft.GetProperty("Enabled",Flags)!.GetValue(live)!,"on-start opt-in after fresh process");
            Require(!Panel("embervale-hud.health").Layout.Hidden&& !Panel("embervale-hud.pack").Layout.Hidden,"managed geometry restored");
            Call("SetMaster",false);Require(!(bool)ft.GetProperty("Enabled",Flags)!.GetValue(live)!,"provider demand detached");
        }
        else if(mode=="upgrade")
        {
            var legacy=Path.Combine(profile,"layouts-v1.json");
            var bytes=File.ReadAllBytes(legacy);
            menuClick(mainMenu,null);Frame();
            Require((bool)Field("_repair")!&&Panel(A).Layout.Anchor==HudAnchor.TopLeft,
                "stale Kiln geometry safely staged from v1");
            Esc();HudLayouts.Flush();
            Require(!File.Exists(path)&&File.ReadAllBytes(legacy).SequenceEqual(bytes),"abandoned v1 adoption leaves input unchanged");
            menuClick(mainMenu,null);Frame();Tab(3);
            Row(7,85);Value("Night Watch");
            Tab(1);Row(2,90);Key(UiKey.Tab);Row(0,250);Row(2,90);
            Tab(2);Row(8,201);Tab(0);Row(6,72);
            Tap(1450,843);HudLayouts.Flush();
            using var doc=JsonDocument.Parse(File.ReadAllBytes(path));
            var r=doc.RootElement;
            Require(r.GetProperty("Active").GetString()=="Night Watch"&&r.GetProperty("Saved").GetArrayLength()==2,"v1 library, renamed active item");
            var d=r.GetProperty("Current");
            Require(d.GetProperty("Theme").GetProperty("Name").GetString()=="Embervale"&&
                d.GetProperty("Character").GetProperty("Override").ValueKind==JsonValueKind.Null,"theme inheritance and preset identity");
            Require(d.GetProperty("Group").GetProperty("Align").GetInt32()==1&&d.GetProperty("Resources").GetProperty("Position").GetProperty("Anchor").GetInt32()==3,"middle and middle-left persisted");
            Require(File.ReadAllBytes(legacy).SequenceEqual(bytes),"v1 file preserved alongside v2");
        }
        else if(mode=="studio")
        {
            const string health="embervale-hud.health",stamina="embervale-hud.stamina";
            menuClick(mainMenu,null);Frame();Tab(2);Row(3,140);Row(7,340);Row(8,210);
            var start=Panel(A).Layout;
            Row(13,210);Require(Panel(A).Layout.Scale>start.Scale&&Panel(C).Layout.Scale>1,"pair scales together");
            Row(12,80);Value("Overview");
            Tab(0);Row(0,345);Row(2,270);Row(3,270);Row(2,60);
            Require(!Panel(health).Layout.Hidden&&!Panel(stamina).Layout.Hidden,"show extra slots independently");
            Tab(2);Row(3,160);Row(4,120);Key(UiKey.PageDown);
            int pickRow=Hud.Panels.Count-1+1-(int)Field("_scroll")!;
            while(pickRow>=14){int old=pickRow;Key(UiKey.PageDown);pickRow=Hud.Panels.Count-(int)Field("_scroll")!; Require(old!=pickRow,"picker scroll");}
            Row(pickRow,340);Value("Meters");
            Row(7,200);Row(8,336);Tab(0);Row(7,77);
            Require(Panel(health).Layout.Anchor==HudAnchor.BottomLeft&&Panel(stamina).Layout.Anchor==HudAnchor.BottomLeft&&Panel(A).Layout.Anchor==HudAnchor.Center,"two groups isolate anchor changes");
            Tab(2);Row(4,340);Require(Panel(stamina).Layout.Hidden&&Panel(health).Layout.Hidden&&!Panel(C).Layout.Hidden,"independent group visibility");
            Row(4,340);Row(5,342);var pos=Panel(stamina).Layout;Key(UiKey.Right);Require(Panel(stamina).Layout==pos,"multi-group lock");
            Row(5,342);Row(13,336);Frame(save:"two-groups");
            Row(12,320);Row(3,85);Tab(4);
            Key(UiKey.PageDown);Frame(save:"grid-controls");
            int slot=15-(int)Field("_scroll")!;
            Row(slot,325);Frame(save:"contrast");
            Require(Field("_prefs")!.ToString()!.Contains("GridAlpha = 100"),"high contrast grid preset");
            Row(slot+3,315);Require((bool)Field("_dialog")!,"grid color picker");Frame(save:"color-picker");Tap(830,522);Tap(930,604);
            Require(!(bool)Field("_dialog")!,"color selection commits");
            Tap(1524,758);Tap(1452,842);HudLayouts.Flush();
            using var doc=JsonDocument.Parse(File.ReadAllBytes(path));
            var d=doc.RootElement.GetProperty("Current");
            Require(d.GetProperty("Group").GetProperty("Name").GetString()=="Overview"&&
                d.GetProperty("More")[0].GetProperty("Name").GetString()=="Meters","two named groups saved");
            Require(d.GetProperty("More")[0].GetProperty("Override").GetProperty("Name").GetString()=="Embervale","group theme override saved");
            Require((bool)Field("_samples")!,"samples opted in before restart");
        }
        else if(mode=="studio-restart")
        {
            Require(!(bool)Field("_samples")!,"samples off after opt-in process exits");
            menuClick(mainMenu,null);Frame();
            Require(Panel("embervale-hud.stamina").Layout.Anchor==HudAnchor.BottomLeft && !Panel("embervale-hud.stamina").Layout.Hidden &&
                Panel(A).Layout.Anchor==HudAnchor.Center,"group coordinates survived a fresh host");
            Tab(2);Row(3,100);Esc();menuClick(mainMenu,null);Frame();
            Require(Field("_draft")!.ToString()!.Contains("Overview"),"cancel restores named group");
            Esc();
        }
        else if(mode=="legacy")
        {
            var file=Path.Combine(profile,"panel-opacity-v1.json");
            var before=File.ReadAllBytes(file);var shared=File.ReadAllBytes(Path.Combine(profile,"_hud-layout.json"));
            menuClick(mainMenu,null);Frame();
            Require(Panel(A).Layout==new HudPanelLayout(HudAnchor.TopLeft,218.4f,246,1.1f,false)&&Panel(C).Layout.Hidden,"legacy geometry and visibility");
            Row(8,391);Esc();HudLayouts.Flush();
            Require(!File.Exists(path)&&shared.SequenceEqual(File.ReadAllBytes(Path.Combine(profile,"_hud-layout.json"))),"cancel legacy adoption");
            menuClick(mainMenu,null);Frame();Tap(1455,843);HudLayouts.Flush();
            var converted=JsonDocument.Parse(File.ReadAllBytes(path)).RootElement.GetProperty("Current");
            Require(converted.GetProperty("Resources").GetProperty("Opacity").GetInt32()==90 &&
                converted.GetProperty("Character").GetProperty("Opacity").GetInt32()==100,"legacy opacity adopted");
            Require(before.SequenceEqual(File.ReadAllBytes(file))&&shared.SequenceEqual(File.ReadAllBytes(Path.Combine(profile,"_hud-layout.json"))),"legacy input bytes unmodified");
            Require(!(bool)Field("_listening")!,"legacy adoption preview disabled");
        }
        else if(mode=="bench")
        {
            MeasureFrames("closed",()=>Frame());
            menuClick(mainMenu,null);Frame();Frame();
            Require(screen.IsOpen,"redraw screen");
            MeasureFrames("editor+framework",()=>Frame());
            MeasureFrames("editor-process",()=>Draw());
            Esc();
            Require(!screen.IsOpen&&!(bool)Field("_listening")!&&Hud.Panels.Count==1,"disabled steady state");
        }
        else if(mode=="first")
        {
            MeasureFrames("closed",()=>Frame());
            menuClick(mainMenu,null);
            Frame(); Frame(save:"layout");
            Require(screen.IsOpen && UiEngine.CaptureWanted()==1,"fullscreen capture");
            var initial=Panel(A).Rect;
            var oldC=Panel(C).Layout;
            Frame(initial.X+10,initial.Y+10,true);
            Frame(12,40,true);Frame(12,40,true,"snap");Frame();
            Require(Panel(A).Rect.X==0 && Panel(C).Layout==oldC,"edge snap, peer independent");
            Esc();
            Require(!screen.IsOpen&&UiEngine.CaptureWanted()==0&&!Hud.IsArranging&&!File.Exists(path),"Escape cancels without save");
            menuClick(pauseMenu,null);Frame();
            Require(screen.IsOpen && Panel(A).Rect==initial,"pause and discard");
            Row(8,390);
            Require(Math.Abs(Panel(A).Layout.Scale-1.05f)<.0001,"scale via real UI callback");
            var before=Panel(A).Rect;
            Key(UiKey.Right);
            Require(Panel(A).Rect.X>before.X,"keyboard nudge");
            Tap(1190,796);
            Require(Panel(A).Rect==before,"undo nudge");
            Tap(1300,796);
            Require(Panel(A).Rect.X>before.X,"redo nudge");
            before=Panel(A).Rect;
            Frame(before.X+before.Width-2,before.Y+before.Height-2,true);
            Frame(before.X+before.Width+50,before.Y+before.Height+40,true);
            Frame();
            Require(Panel(A).Layout.Scale>1.1f,"resize handle");
            Tap(1190,796);
            Require(Panel(A).Layout.Scale<1.1f,"gesture undo");
            Row(2,380);before=Panel(A).Rect;Key(UiKey.Down);
            Require(Panel(A).Rect==before,"individual lock");Row(2,380);
            Row(11,364);Frame(before.X+20,before.Y+20,true);
            Frame(288,220,true);Frame(288,220,true,"grid");Frame();
            Require(Math.Abs(Panel(A).Rect.X-320f*900/1080)<.5,"fine grid at non-center line");
            Row(0,230);Value("Mana");Require((string)Field("_search")! == "Mana","search term");
            Row(0,230);Value("");
            Tap(1344,48);Row(8,314);Value("205");
            Require(Math.Abs(Panel(A).Rect.X-205f*900/1080)<1,"absolute position");
            Tap(1344,48);Row(3,295);
            Require(Panel(C).Layout.Hidden,"hidden placeholder");
            Key(UiKey.Tab);Row(12,110);Require(!Panel(C).Layout.Hidden&&Panel(C).Layout.Anchor==HudAnchor.Center,"recover selected");
            Key(UiKey.Tab);
            Tab(4);Row(1,220);
            capture=[];Frame();var game=JsonSerializer.Serialize(capture);capture=null;
            Require(!game.Contains("\"right\":1600,\"bottom\":900"),"Game omits full-screen canvas");
            capture=[];Frame();int clean=capture.Count;capture=null;
            Row(1,360);capture=[];Frame();Require(capture.Count>clean+30,"Game + grid adds line layer");capture=null;
            Row(1,55);Row(12,370);Row(13,370);Frame(save:"guidance");Row(12,370);Row(13,370);
            Tab(0);Pad(0);Pad(PadButtons.RB);Pad(0);Pad(PadButtons.X);Pad(0);
            Require(Field("_page")!.ToString()=="Theme"&&(int)Field("_selected")! ==1,"controller shoulder and X");
            Pad(PadButtons.Back);Pad(0);Require(!(bool)Field("_tools")!,"controller hide");
            Pad(PadButtons.Back);Frame(45,20);Key(UiKey.Tab);
            Tab(3);Row(1,300);Frame(save:"presets");
            Tab(0);Row(6,70); // align resources left, character at top left
            Tab(2);
            var preGroup=Panel(A).Rect;var otherBefore=Panel(C).Rect;
            Row(3,200);
            Console.WriteLine($"A {preGroup} -> {Panel(A).Rect} C {otherBefore} -> {Panel(C).Rect}");Require(preGroup==Panel(A).Rect&&otherBefore==Panel(C).Rect,"group in place");
            Key(UiKey.Right);
            Require(Panel(A).Rect.X>preGroup.X&&Panel(C).Rect.X>otherBefore.X,"linked nudge");
            Row(7,203);Row(8,202);Row(9,315);Value("36");
            Require(Math.Abs(Panel(C).Rect.X-Panel(A).Rect.X-Panel(A).Rect.Width-30)<.5f,"horizontal spacing");
            var pinned=Panel(A).Rect;
            Row(5,365);Key(UiKey.Right);
            Require(Panel(A).Rect==pinned,"group lock");Row(5,365);
            Row(4,365);Require(Panel(A).Layout.Hidden&&Panel(C).Layout.Hidden,"group hides both");Row(4,365);
            Frame(save:"group");
            preGroup=Panel(A).Rect;otherBefore=Panel(C).Rect;Row(3,200);
            Require(preGroup==Panel(A).Rect&&otherBefore==Panel(C).Rect,"ungroup in place");Tap(1190,795);
            Tab(1);Row(2,310);
            Tap(1344,48);Key(UiKey.PageDown);Frame();
            Require((int)Field("_scroll")!>0,"advanced scroll");
            Tab(1);Tap(1344,48);
            Key(UiKey.Tab);Row(0,300);Row(4,300);
            Row(9,390);Frame(save:"themes");
            Tap(1344,48);Key(UiKey.PageDown);Frame(save:"palette");
            Tab(3);Row(6,300);
            Tap(560,399);Tap(610,399);
            Require(((string)Field("_value")!).Length==2,"on-screen keypad");
            Value("Dawn Patrol");
            Row(7,215);Value("Copy");Row(7,78);Value("Night");
            Row(7,334);Tap(925,504);
            Row(10,181);Frame(save:"profiles");
            Row(8,311);Row(8,96);Row(2,216);
            Require(!((bool)Field("_filesMode")!)&&Field("_draft")!.ToString()!.Contains("Dawn Patrol 1"),"import as unique copy in draft");
            Tap(1190,796);
            Tab(0);
            Row(3,294);
            Tap(1520,759);Tap(1455,843);
            HudLayouts.Flush();
            Require(!screen.IsOpen&&File.Exists(path)&&!Hud.IsArranging,"Apply saves and closes");
            using var lib=JsonDocument.Parse(File.ReadAllBytes(path));
            var root=lib.RootElement;
            var design=root.GetProperty("Current");
            Require(root.GetProperty("Saved").GetArrayLength()==1&&root.GetProperty("Active").GetString()=="Dawn Patrol","create, duplicate, rename, delete, import, undo");
            Require(design.GetProperty("Theme").GetProperty("Name").GetString()=="Modern" &&
                design.GetProperty("Character").GetProperty("Override").GetProperty("Name").GetString()=="Minimalist" && design.GetProperty("Character").GetProperty("Override").GetProperty("TextSize").GetInt32()==99,"global and modified per-card theme retain origin");
            Require(design.GetProperty("Group").GetProperty("Gap").GetInt32()==36,"group persisted");
            Require((bool)Field("_listening")! && Panel(C).Layout.Hidden,"one live sample");
            covered=true; Frame();capture=[];Frame();
            Require(!JsonSerializer.Serialize(capture).Contains("SAMPLE"),"no editor example rendered in game");
            var feedType=asm.GetType("EmbervaleHud.PlayerFeed")!;
            var feed=Activator.CreateInstance(feedType,Flags,null,[null],null)!;
            type.GetField("_feed",Flags)!.SetValue(editor,feed);
            var readings=(Array)feedType.GetField("_rows",Flags)!.GetValue(feed)!;
            feedType.GetField("_render",Flags)!.SetValue(feed,1UL);
            var recordType=asm.GetType("EmbervaleHud.Readout")!;
            readings.SetValue(Activator.CreateInstance(recordType,Flags,null,["Health","733 / 963",.761f,false,long.MaxValue,false],null),2);
            feedType.GetField("_lastStep",Flags)!.SetValue(feed,Environment.TickCount64);
            feedType.GetField("_session",Flags)!.SetValue(feed,Client.ClientWorldSession);
            capture=[];Frame();
            var labels=JsonSerializer.Serialize(capture);capture=null;
            Require(labels.Contains("Health")&&labels.Contains("733 / 963")&&!labels.Contains("840 / 1,000")&&!labels.Contains("Character Information"),"live renderer uses only supplied reading in enabled slot");
            feedType.GetField("_lastStep",Flags)!.SetValue(feed,Environment.TickCount64-2000);
            capture=[];Frame();Require(!JsonSerializer.Serialize(capture).Contains("733 / 963"),"stale live frame hidden");capture=null;
            feedType.GetField("_lastStep",Flags)!.SetValue(feed,Environment.TickCount64);
            MeasureFrames("live-test-feed",()=>Frame());type.GetField("_feed",Flags)!.SetValue(editor,null);
            var persisted=File.ReadAllBytes(path);
            menuClick(pauseMenu,null);Frame();Row(2,295);Tap(1200,845);
            Require((bool)Field("_listening")!&&persisted.SequenceEqual(File.ReadAllBytes(path)),"last-visible Cancel, bytes preserved");
            Call("SetMaster",false);Require(!(bool)Field("_listening")! && Hud.Panels.Count==1,"master off releases");
            Call("SetMaster",true);Require((bool)Field("_listening")! && Hud.Panels.Count==3,"master on restores");
            menuClick(pauseMenu,null);Frame();Tap(1480,794);Tap(925,504);
            Require(!Panel(C).Layout.Hidden,"full reset draft");Call("WorldChanged");
            Require(!screen.IsOpen&&!Hud.IsArranging&&Panel(C).Layout.Hidden,"world change discards reset");
        }
        else if(mode=="restart")
        {
            Require(!(bool)Field("_samples")!,"session sample reset");
            menuClick(mainMenu,null);Frame();
            Require(Panel(C).Layout.Hidden&&Field("_prefs")!.ToString()!.Contains("Advanced = True"),"profile visibility and separate UI preferences restart");
            Require(Panel(A,"enemy-weakness-hud").Layout==new HudPanelLayout(HudAnchor.BottomRight,-88,-29,1.1f,true),"foreign persisted");
            MeasureFrames("editor+framework",()=>Frame());
            MeasureFrames("editor-process",()=>Draw());
            Tab(3);Row(9,223);Require(!Panel(C).Layout.Hidden,"previous preview");Esc();
            menuClick(mainMenu,null);Frame();Require(Panel(C).Layout.Hidden,"cancel restores active library");
            Tab(0);Row(3,295);
            foreach(var modeSize in new (int w,int h,float d)[]{(1280,720,1),(1920,1080,1.25f),(2560,1440,1.5f),(3440,1440,1.25f),(5120,1440,2),(3840,2160,2),(1024,768,1),(1600,900,1)})
            {
                (width,height,dpi)=modeSize;
                Frame();Frame();
                foreach(var rect in new[]{Panel(A).Rect,Panel(C).Rect,(UiRect)Field("_dock")!})
                    Require(rect.X>=-.1 && rect.Y>=-.1 && rect.X+rect.Width<=width+.1 && rect.Y+rect.Height<=height+.1,"resize "+modeSize);
                if(width==3440)Frame(save:"ultrawide");
            }
            Frame(1200,43,true);Frame(800,50,true);Frame();
            Require(((UiRect)Field("_dock")!).X<900,"title drag undocks");
            var dock=(UiRect)Field("_dock")!;
            Tap(dock.X+282,dock.Y+22);
            Require(((UiRect)Field("_dock")!).X<20,"dock left");
            Tap(380,47);Require(((UiRect)Field("_dock")!).Height<100,"collapse");
            covered=true;Frame();Require(!Hud.IsArranging && UiEngine.CaptureWanted()==0,"screen transition releases");
            menuClick(pauseMenu,null);Frame();
            Require(screen.IsOpen,"reopen");owner.Retire();
            Require(!Hud.IsArranging && Hud.Panels.Count==1 && UiEngine.CaptureWanted()==0,"owner retirement releases live draft");
        }
        else
        {
            menuClick(mainMenu,null);Frame();
            Require(Panel(A).Layout==Panel(A).Defaults && Panel(C).Layout==Panel(C).Defaults,"independent clean profile");
            Pad(0);Pad(PadButtons.B);Require(!screen.IsOpen,"controller cancel");
            menuClick(mainMenu,null);Frame();
            var first=Panel(A).Layout;
            Row(8,390);Require(Panel(A).Layout!=first,"change before undo");
            var onkey=type.GetMethod("OnKey",Flags)!;
            bool Shortcut(uint key,bool captured)=>(bool)onkey.Invoke(editor,[new KeyPress(key,0,KeyMods.Ctrl,true,false,false,captured)])!;
            Require(!Shortcut(0x5A,false)&&Shortcut(0x5A,true),"shortcut capture scope");Frame();
            Require(Panel(A).Layout==first,"Ctrl Z undo");
            Shortcut(0x59,true);Frame();Require(Panel(A).Layout!=first,"Ctrl Y redo");
            Tab(1);Tap(1344,48);Frame(1300,560);
            onkey.Invoke(editor,[new KeyPress(0x101,0,0,true,false,false,true)]);Frame(1300,560);
            Require((int)Field("_scroll")!>0,"captured wheel scroll");Esc();
        }
        ((IDisposable)editor).Dispose();
        if(mode=="gallery"&&uploads>0)ReleaseAtlas();
        HudLayouts.Flush();
        Require(!Hud.IsArranging&&!screen.IsOpen&&Hud.Panels.Count==1,"unload releases handles");
        Require(Panel(A,"enemy-weakness-hud").Layout==original,"foreign layout unchanged");
        foreign.Dispose();owner.Retire();other.Retire();
    }
}
