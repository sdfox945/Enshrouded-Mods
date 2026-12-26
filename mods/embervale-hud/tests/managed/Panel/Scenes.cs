using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Reflection;
using Kiln;
using Kiln.FakeUi;
using Color=System.Drawing.Color;
internal sealed partial class Raster
{
    internal void Scene(int i)
    {
        Color[] colors = [Color.FromArgb(24, 36, 33), Color.FromArgb(110, 91, 66),
                          Color.FromArgb(28, 52, 52), Color.FromArgb(85, 72, 61), Color.FromArgb(87, 104, 108)];
        using var backdrop = new LinearGradientBrush(new Rectangle(0, 0, Image.Width, Image.Height),
            colors[i], Color.FromArgb(22, 19, 26), 52f);
        g.FillRectangle(backdrop, 0, 0, Image.Width, Image.Height);
    }
}
static unsafe partial class Driver
{
    static void Arrange(Array presets,int id,int w,int h)
    {
        ThemeNative.ResetForTests();
        (width,height)=(w,h);
        Call("Use",presets.GetValue(id)!);Frame();Frame();Plan();
        typeof(ThemeNative).GetField("_table",Flags)!.SetValue(null,new Lazy<nint>(()=>theme));
    }
    static void SaveCards(string label,int scene=2,params int[] indices)
    {
        var design=editor.GetType().GetProperty("Design",Flags)!.GetValue(editor)!;
        var hidden=design.GetType().GetMethod("Hidden",Flags)!;
        using var b=new Raster(width,height);
        b.Scene(scene);
        raster=b;capture=[];
        foreach(int i in indices.Length==0?Enumerable.Range(0,46):indices)
            if(!(bool)hidden.Invoke(design,[i])!)Call("Card",ui,design,i,true,false);
        b.Save(Path.Combine(outdir,label+".png"));
        File.WriteAllText(Path.Combine(outdir,label+".json"),JsonSerializer.Serialize(capture));
        raster=null;capture=null;
    }
    static void PlayerCases(Assembly asm,Array presets)
    {
        var ex=(Array)editor.GetType().GetField("Examples",Flags)!.GetValue(null)!;
        var org=(Array)ex.Clone();var row=asm.GetType("EmbervaleHud.Readout")!;
        void Set(int i,string name,string value)=>ex.SetValue(Activator.CreateInstance(row,Flags,null,[name,value,-1f,false,long.MaxValue,false],null),i);
        void Meter(int i,string name,int a,int b)=>ex.SetValue(row.GetMethod("Meter",Flags)!.Invoke(null,[name,a,b]),i);
        Set(6,"Level","11");Set(7,"Skill points","3");
        Meter(2,"Health",295,295);Meter(3,"Stamina",80,100);Meter(4,"Mana",100,100);Meter(5,"XP",449,1000);
        Arrange(presets,7,1920,1080);
        SaveCards("player",2,0,22);
        Shot("editor");
        var samples=(Array)editor.GetType().GetField("PickupSamples",Flags)!.GetValue(null)!;
        var saved=(Array)samples.Clone();
        for(int z=1;z<samples.Length;z++)samples.SetValue(Activator.CreateInstance(row,Flags,null,["","",-1f,false,0L,false],null),z);
        var effects=(Array)editor.GetType().GetField("ExamplesStatus",Flags)!.GetValue(null)!;
        var prior=(Array)effects.Clone();
        var cache=(Array)Field("_preview")!;
        foreach(int index in new[]{1,2,3,5})Array.Clear(effects,index,1);
        Array.Clear(cache);
        Arrange(presets,7,1672,940);
        var showcase=JsonSerializer.SerializeToNode(Design())!;
        showcase["Extra"]![20]!["Timers"]!["Joined"]=2;
        Call("Change",showcase.Deserialize(Design().GetType())!,true);
        SaveCards("Showcase",2,0,10,20,21,22);
        Array.Copy(saved,samples,saved.Length);Array.Copy(prior,effects,prior.Length);Array.Clear(cache);
        Arrange(presets,7,1920,1080);
        for(int j=0;j<3;j++)
        {
            var design=JsonNode.Parse(JsonSerializer.Serialize(Design()))!;
            var frame=design["Resources"]!["Frame"]!;
            frame["Mirror"]=j==0;frame["Emblem"]=j;frame["Reduced"]=true;
            design["Resources"]!["Position"]!["Scale"]=j==0?1.3f:j==1?.8f:1.0f;
            design["Resources"]!["Numbers"]=j+3;
            Call("Change",design.Deserialize(Design().GetType())!,true);
            ThemeNative.ResetForTests();Frame();Frame();Plan();
            typeof(ThemeNative).GetField("_table",Flags)!.SetValue(null,new Lazy<nint>(()=>theme));
            SaveCards("Style-"+j,j==0?4:0,0);
        }
        Arrange(presets,7,1920,1080);
        var custom=JsonSerializer.SerializeToNode(Design())!;
        int[] keys=[10,11,12,13,14,15,16,17,18,19,20,21,26,27,28,29,30,31,38,39,40,41,42,43,44,45];
        int tally=0;
        foreach(int key in keys)
        {
            var pos=custom["Extra"]![key-2]!["Position"]!;
            pos["Hidden"]=false;pos["Anchor"]=0;pos["Scale"]=1f;
            pos["OffsetX"]=44+465*(tally/7);
            pos["OffsetY"]=48+132*(tally%7);
            tally++;
        }
        // Preserve extra space for the tall pickup stack.
        custom["Extra"]![19]!["Position"]!["OffsetX"]=1442;
        custom["Extra"]![19]!["Position"]!["OffsetY"]=726;
        Call("Change",custom.Deserialize(Design().GetType())!,true);
        ThemeNative.ResetForTests();Frame();Frame();Plan();
        typeof(ThemeNative).GetField("_table",Flags)!.SetValue(null,new Lazy<nint>(()=>theme));
        SaveCards("Field-guide",2,keys);
        Arrange(presets,7,1920,1080);
        Set(7,"Skill points","0");Set(0,"Name","Lirael of the Far Northern Marches");
        Meter(2,"Health",29,295);Meter(3,"Stamina",23,100);Meter(4,"Mana",52,100);
        Arrange(presets,7,1280,720);SaveCards("critical",0,0,22);
        Meter(2,"Health",295,295);Meter(3,"Stamina",100,100);Meter(4,"Mana",100,100);
        Set(0,"Name","Kelaren");
        Arrange(presets,7,2560,1440);SaveCards("full",1,0,22);
        var type=asm.GetType("EmbervaleHud.PlayerFeed")!;
        var feed=Activator.CreateInstance(type,Flags,null,[null],null)!;
        void Supply(string key,object value)=>type.GetField(key,Flags)!.SetValue(feed,value);
        editor.GetType().GetField("_feed",Flags)!.SetValue(editor,feed);
        Supply("_shown",true);Supply("_session",Client.ClientWorldSession);
        Supply("_name",ex.GetValue(0)!);
        Supply("_render",1UL);var values=(Array)type.GetField("_rows",Flags)!.GetValue(feed)!;
        void Live(int hp)
        {
            Meter(2,"Health",hp,295);Array.Copy(ex,values,ex.Length);
            Supply("_lastStep",Environment.TickCount64);
            Call("Card",ui,editor.GetType().GetProperty("Design",Flags)!.GetValue(editor)!,0,false,false);
        }
        using(var art=new Raster(width,height))
        {
            art.Scene(3);
            Live(150);raster=art;capture=[]; Live(171);raster=null;
            Require(JsonSerializer.Serialize(capture).Contains("171 / 295")&&capture.Count>10,"gain renders current value");
            art.Save(Path.Combine(outdir,"regeneration.png"));capture=null;
        }
        editor.GetType().GetField("_feed",Flags)!.SetValue(editor,null);
        if(presets.Length>=10)
        {
            Set(7,"Skill points","3");Meter(2,"Health",295,295);Meter(3,"Stamina",80,100);
            foreach(var (id,label) in new[]{(7,"Embervale"),(8,"Minimal"),(9,"RPG"),(5,"Multiplayer"),(4,"Combat"),(6,"Detailed"),(3,"Adventurer")})
            {
                Arrange(presets,id,1920,1080);
                SaveCards(label,id%4);
            }
        }
        Array.Copy(org,ex,ex.Length);
    }
}
