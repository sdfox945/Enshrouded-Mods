using System.Reflection;
using System.Linq.Expressions;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Kiln;
using Kiln.FakeUi;
static unsafe partial class Driver
{
    static readonly List<object> costs=[];
    static long graphics,texts,rects;
    static void MeasureCost(string name,Action action,int count=2000)
    {
        long start=Stopwatch.GetTimestamp();action();
        double firstUs=Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        for(int i=0;i<180;i++)action();
        double[] samples=new double[count];
        GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
        long resident=GC.GetTotalMemory(false);
        long prev=GC.GetAllocatedBytesForCurrentThread();
        graphics=texts=rects=0;
        for(int i=0;i<count;i++){
            long stamp=Stopwatch.GetTimestamp();action();
            samples[i]=Stopwatch.GetElapsedTime(stamp).TotalMicroseconds;
        }
        long alloc=GC.GetAllocatedBytesForCurrentThread()-prev;
        long delta=GC.GetTotalMemory(true)-resident;
        Array.Sort(samples);
        costs.Add(new{name,count,firstUs,p50=samples[count/2],p95=samples[count*95/100],p99=samples[count*99/100],
            peak=samples[^1],bytes=alloc/(double)count,retained=delta,images=graphics/(double)count,text=texts/(double)count,boxes=rects/(double)count});
        Console.WriteLine($"BENCH {name} {samples[count/2]} us {alloc/(double)count} B/op");
    }
    static object Design()=>editor.GetType().GetProperty("Design",Flags)!.GetValue(editor)!;
    static Action RenderCards(params int[] ids)
    {
        var d=Design();var card=editor.GetType().GetMethod("Card",Flags)!;
        var actions=new List<Expression>();
        foreach(int id in ids)actions.Add(Expression.Call(Expression.Constant(editor),card,Expression.Constant(ui),
            Expression.Constant(d),Expression.Constant(id),Expression.Constant(true),Expression.Constant(false)));
        return Expression.Lambda<Action>(Expression.Block(actions)).Compile();
    }
    static void Profiles(Assembly asm,Array presets)
    {
        var storeType=asm.GetType("EmbervaleHud.LayoutStore")!;
        object NewStore(string folder)=>Activator.CreateInstance(storeType,Flags,null,[Path.GetFullPath(folder)],null)!;
        var testdir=Path.Combine(outdir,"roundtrip");Directory.CreateDirectory(testdir);
        var store=NewStore(testdir);
        foreach(var preset in presets)
        {
            var t=preset!.GetType();var name=t.GetProperty("Name")!.GetValue(preset)!;
            var d=t.GetProperty("Design")!.GetValue(preset);
            var f=storeType.GetMethod("Export",Flags)!.Invoke(store,[name,d]);
            var item=storeType.GetMethod("Import",Flags)!.Invoke(store,[f])!;
            Require(Equals(d,item.GetType().GetProperty("Design")!.GetValue(item)),"profile roundtrip "+name);
        }
        string old=Path.Combine(AppContext.BaseDirectory, "fixtures", "layouts-v1.json");
        string copy=Path.Combine(testdir,"layouts-v1.json");
        File.Copy(old,copy,true);
        var legacy=storeType.GetMethod("Load",Flags)!.Invoke(NewStore(testdir),null);
        Require(legacy!=null&&File.ReadAllBytes(copy).SequenceEqual(File.ReadAllBytes(old)),"v1 Embervale layout copy loaded unchanged");
        var b=legacy!.GetType().GetProperty("Current")!.GetValue(legacy)!;
        var present=JsonNode.Parse(File.ReadAllText(copy))!["Current"]!;
        var next=JsonSerializer.SerializeToNode(b)!;
        static bool Preserved(JsonNode? older,JsonNode? newer)
        {
            if(older is JsonObject o)return newer is JsonObject n&&o.All(kv=>n.ContainsKey(kv.Key)&&Preserved(kv.Value,n[kv.Key]));
            if(older is JsonArray a)return newer is JsonArray c&&c.Count==a.Count&&a.Select((it,i)=>Preserved(it,c[i])).All(v=>v);
            return JsonNode.DeepEquals(older,newer);
        }
        foreach (var field in new[] {"Resources", "Character", "Theme", "Group"})
            Require(Preserved(present[field],next[field]),"preserved v1 layout field "+field);
    }
    static void Timings(Array sets,bool candidate)
    {
        int fi=candidate?7:6;
        Arrange(sets,fi,1920,1080);
        MeasureCost("nameplate",RenderCards(0));
        MeasureCost("full",RenderCards(0,10,20,21,22,26,27,32,33,38,39,36),5000);
        MeasureCost("pickups",RenderCards(21));
        MeasureCost("inspection",RenderCards(38,39));
        Arrange(sets,5,1920,1080);MeasureCost("players",RenderCards(34,35,32,33));
        Arrange(sets,6,1920,1080);
        MeasureCost("matched-detailed",RenderCards(0,1,10,20,21,22,23,24,25,26,9,38,39),10000);
        MeasureCost("effects",RenderCards(22,23,24,25));
        MeasureCost("editor",()=>Draw());
        ThemeNative.ResetForTests();
        int id=0;
        MeasureCost("switch",()=>{Call("Use",sets.GetValue(id++%sets.Length)!);Frame();},500);
        Esc();
        MeasureCost("closed",()=>Frame());
        MeasureCost("open-and-cancel",()=>{menuClick(mainMenu,null);Frame();Esc();},200);
        File.WriteAllText(Path.Combine(outdir,"costs.json"),JsonSerializer.Serialize(costs));
    }
    static void Seed(Array presets)
    {
        (width,height)=(1600,900);
        menuClick(mainMenu,null);Frame();
        Call("Use",presets.GetValue(7)!);Frame();
        var json=JsonSerializer.SerializeToNode(Design())!;json["Live"]=true;
        var next=json.Deserialize(Design().GetType())!;
        Call("Change",next,true);Frame();Tap(1490,844);HudLayouts.Flush();
        Require(!screen.IsOpen&&(bool)Field("_listening")!,"private QA layout applied");
        Call("SetMaster",false);
    }
    static void Matrix(Array presets)
    {
        var choices=new(int w,int h)[]{(1280,720),(1920,1080),(2560,1440),(3440,1440),(3840,2160),(5120,1440)};
        int checkedPairs=0;var collisions=new List<string>();
        for(int n=0;n<choices.Length;n++)
        {
            var (w,h)=choices[n];
            for(int p=0;p<presets.Length;p++)
            {
                dpi=n%3==0?1f:n%3==1?1.25f:1.5f;
                Arrange(presets,p,w,h);
                var visible=Hud.Panels.Where(o=>o.ModId==Id&&!o.Layout.Hidden).ToArray();
                for(int j=0;j<visible.Length;j++)
                {
                    var r=visible[j].Rect;
                    if(r.X<-.1f||r.Y<-.1f||r.X+r.Width>w+.1f||r.Y+r.Height>h+.1f||r.Width<=0||r.Height<=0)throw new Exception("outside "+visible[j].Id);
                    for(int k=0;k<j;k++)
                    {
                        checkedPairs++;
                        var z=visible[k].Rect;
                        if(r.X<z.X+z.Width&&z.X<r.X+r.Width&&r.Y<z.Y+z.Height&&z.Y<r.Y+r.Height)
                            collisions.Add($"{p} {w} {visible[j].Id} {visible[k].Id}");
                    }
                }
                if(p==7)SaveCards("Scene-"+w+"x"+h,n%5,0,10,20,21,22);
            }
        }
        Console.WriteLine(string.Join("\n",collisions.Take(8)));
        Require(collisions.Count==0,"60 layout/viewport cases. Panel pairs checked "+checkedPairs);
        dpi=1;
    }
}
