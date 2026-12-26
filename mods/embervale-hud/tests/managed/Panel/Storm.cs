using System.Reflection;
using System.Text.Json;
using Kiln;
internal static unsafe partial class Driver
{
    static void Storm(Assembly asm,Array sets)
    {
        Arrange(sets,7,1920,1080);
        var entry=(Array)Field("_preview")!;
        var fx=asm.GetType("EmbervaleHud.EffectOptions")!;
        var row=asm.GetType("EmbervaleHud.Readout")!;
        var current=Design();
        var card=current.GetType().GetProperty("Item",Flags)!.GetValue(current,[22])!;
        var pref=card.GetType().GetProperty("Timers")!.GetValue(card);
        var standard=fx.GetField("Default",Flags)!.GetValue(null);
        for(int j=0;j<4;j++){
            var rows=Array.CreateInstance(row,4);
            for(int i=0;i<4;i++)
                rows.SetValue(Activator.CreateInstance(row,Flags,null,["Tea","0:30",-.1f,false,long.MaxValue,false],null),i);
            entry.SetValue(Activator.CreateInstance(entry.GetType().GetElementType()!,j==0?pref:standard,rows),j);
        }
        var stress=RenderCards(22);
        long before=graphics;stress();Require(graphics-before==32,"sixteen visible effects, frame and icon each");
        MeasureCost("maximum-default-effects",stress,20000);
        var ty=asm.GetType("EmbervaleHud.PendingGains")!;
        var container=Activator.CreateInstance(ty,true)!;
        var gt=asm.GetType("EmbervaleHud.Gain")!;
        var receipts=Enumerable.Range(1,32).Select(i=>Activator.CreateInstance(gt,Flags,null,[(uint)(i%12+1),2,0],null)).ToArray();
        var push=ty.GetMethod("Push",Flags)!;var take=ty.GetMethod("Take",Flags)!;
        var a=receipts.Select(r=>new[]{r}).ToArray();
        void Collect(){foreach(var input in a)push.Invoke(container,input);if(((Array)take.Invoke(container,null)!).Length!=12)throw new Exception();}
        MeasureCost("32-receipts-12-items-reflection",Collect);
        var ft=asm.GetType("EmbervaleHud.PlayerFeed")!;
        var feed=Activator.CreateInstance(ft,Flags,null,[null],null)!;
        void SetField(string s,object? v)=>ft.GetField(s,Flags)!.SetValue(feed,v);
        SetField("_shown",true);SetField("_view",current);SetField("_session",52u);SetField("_wantedIdentity",3u);
        SetField("_asked",Environment.TickCount64);SetField("_identitySequence",19u);
        object Reply(uint w)=>Activator.CreateInstance(asm.GetType("EmbervaleHud.FrameReply")!,Flags,null,[w,19u,"My hero",900,1000,false],null)!;
        var result=ft.GetMethod("FrameResult",Flags)!;
        result.Invoke(feed,[Reply(51)]);Require(ft.GetField("_name",Flags)!.GetValue(feed)==null,"reject prior world name");
        result.Invoke(feed,[Reply(52)]);Require(ft.GetField("_name",Flags)!.GetValue(feed)!=null,"accept matching reply");
        ft.GetMethod("Reset",Flags)!.Invoke(feed,null);
        Require(ft.GetField("_name",Flags)!.GetValue(feed)==null&&ft.GetField("_xp",Flags)!.GetValue(feed)==null,"disconnect clears private frame");
        var samples=(Array)editor.GetType().GetField("Examples",Flags)!.GetValue(null)!;
        Array.Clear(samples,0,samples.Length);
        capture=[];RenderCards(0)();
        Require(capture.Count==0,"unknown character and resources emit no commands");capture=null;
        ThemeNative.ResetForTests();Esc();
        File.WriteAllText(Path.Combine(outdir,"costs.json"),JsonSerializer.Serialize(costs));
    }
}
