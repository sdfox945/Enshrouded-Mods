using System.Reflection;
using System.Text.Json.Nodes;
using System.Security.Cryptography;

static class CheckData
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
    static object Call(object a,string method,params object[] args)=>a.GetType().GetMethod(method,Flags)!.Invoke(a,args)!;
    static object Get(object a,string name)=>a.GetType().GetProperty(name,Flags)!.GetValue(a)!;
    static void Assert(bool b,string name){if(!b)throw new Exception(name);Console.WriteLine("PASS "+name);}
    static void Reject(Action action,string label)
    {
        try{action();}
        catch(TargetInvocationException e) when(e.InnerException is InvalidDataException or System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {Console.WriteLine("PASS rejected "+label);return;}
        throw new Exception("Accepted invalid "+label);
    }
    public static void Run(Assembly asm,string source,string dir)
    {
        Directory.CreateDirectory(dir);
        var type=asm.GetType("EmbervaleHud.LayoutStore",true)!;
        object Store()=>Activator.CreateInstance(type,Flags,null,[dir],null)!;
        string path=Path.Combine(dir,"layouts-v2.json"),backup=path+".previous";
        File.Copy(Path.Combine(source,"layouts-v2.json"),path);
        File.Copy(Path.Combine(source,"layouts-v2.json.previous"),backup);
        var store=Store();
        var book=Call(store,"Load");
        var prior=Call(store,"Previous");
        var original=File.ReadAllBytes(path);
        var design=Get(book,"Current");
        string file=(string)Call(store,"Export","Round trip",design);
        var imported=Call(store,"Import",file);
        Assert(Get(imported,"Design").Equals(design),"share exact round trip");
        string exchange=Path.Combine(dir,"Exchange"),raw=File.ReadAllText(Path.Combine(exchange,file));
        var scaleField="\"Scale\": "+JsonNode.Parse(raw)!["Design"]!["Resources"]!["Position"]!["Scale"]!.ToJsonString();
        foreach(var (label,value) in new Dictionary<string,string>{
            ["future"]=raw.Replace("\"Version\": 2","\"Version\": 3"),
            ["key collision"]=raw.Replace("\"Version\": 2","\"Version\": 2,\"version\": 1"),
            ["duplicate"]=raw.Replace("\"Version\": 2","\"Version\": 2,\"Version\": 2"),
            ["embedded settings"]=raw.Replace("\"Anchor\": 3","\"Anchor\": 3,\"admin\":true"),
            ["foreign id"]=raw.Replace("\"Version\": 2","\"Version\": 2,\"ModId\":\"other\""),
            ["metadata"]=raw.Replace("\"Design\":","\"$type\":\"abc\",\"Design\":"),
            ["script"]=raw.Replace("\"Design\":","\"command\":\"ignored\",\"Design\":"),
            ["illegal anchor"]=raw.Replace("\"Anchor\": 3","\"Anchor\": 55"),
            ["unbounded gap"]=raw.Replace("\"Gap\": 36","\"Gap\": 99999"),
            ["null design"]=raw[..raw.IndexOf("\"Design\"")]+"\"Design\":null}",
            ["name"]=raw.Replace("Round trip","..\\u002Fbad"),
            ["range"]=raw.Replace(scaleField,"\"Scale\": 4"),
            ["number"]=raw.Replace(scaleField,"\"Scale\": 1e99"),
            ["color"]=raw.Replace("\"Back\": 463386","\"Back\": 16777216"),
            ["depth"]=new string('[',30)+"1"+new string(']',30),
            ["oversize"]=new string(' ',32769),
            ["broken"]="{",["empty"]=""
        })
        {
            File.WriteAllText(Path.Combine(exchange,"candidate.json"),value);
            Reject(()=>Call(store,"Import","candidate.json"),label);
        }
        Reject(()=>Call(store,"Import","../layouts-v2.json"),"traversal");
        Reject(()=>Call(store,"Import",path),"absolute");
        Reject(()=>Call(book,"Add","Dawn PATROL",design),"case collision");
        Reject(()=>Call(book,"Add","classic",design),"reserved preset");
        var full=book;
        for(int i=1;i<32;i++)full=Call(full,"Add","Slot "+i,design);
        Reject(()=>Call(full,"Add","Extra",design),"33rd profile");
        Assert(File.ReadAllBytes(path).SequenceEqual(original),"failed import preserves library");
        bool Commit(object target,object next,object last,Func<bool> send)=>(bool)Call(target,"Commit",next,last,send);
        Assert(!Commit(store,prior,book,()=>false)&&File.ReadAllBytes(path).SequenceEqual(original),"failed Kiln commit restores exact bytes");
        File.AppendAllText(path," ");
        bool called=false;
        Assert(!Commit(store,prior,book,()=>{called=true;return true;})&&!called&&File.ReadAllBytes(path).Length==original.Length+1,"refuse stale external change");
        File.WriteAllBytes(path,original);
        Assert(Commit(store,full,book,()=>true)&&File.ReadAllBytes(backup).SequenceEqual(original),"atomic success and previous bytes");
        var nextStore=Store();
        var next=Call(nextStore,"Load");
        Assert(((Array)Get(next,"Saved")).Length==32,"full library restart");
        Assert(Commit(nextStore,next,next,()=>true)&&File.ReadAllBytes(backup).SequenceEqual(original),"session-only change retains previous");
        foreach(var contents in new[]{"{",""})
        {
            File.WriteAllText(path,contents);
            var restore=Store();var recovered=Call(restore,"Load");
            Assert(Get(recovered,"Current").Equals(design)&&Commit(restore,recovered,recovered,()=>true)&&
                Directory.EnumerateFiles(dir,"*.damaged").Any(p=>File.ReadAllText(p)==contents),"corrupt document recovery and preservation");
        }
        const string unknown="{\"Version\":99}";
        File.WriteAllText(path,unknown);
        var newer=Store();
        Assert(Call(newer,"Load")==null&&!Commit(newer,book,prior,()=>true)&&File.ReadAllText(path)==unknown,"future library protected");
        File.WriteAllText(Path.Combine(dir,"editor-v1.json"),"{\"Zoom\":-42}");
        Assert((int)Get(Call(newer,"Preferences"),"Zoom")==100,"invalid tools fallback");
        Console.WriteLine("Recovered reference SHA-256 "+Convert.ToHexString(SHA256.HashData(original)));
    }
}
