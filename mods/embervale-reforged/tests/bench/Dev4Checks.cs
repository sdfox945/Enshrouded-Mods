using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using EmbervaleReforged;
using Kiln;

internal static class Dev4Checks
{
    private static void Check(bool pass,string message)
    {
        if (!pass) throw new Exception(message);
    }

    private static readonly (uint Item,int Level,string[] Values)[] References=[
        (844759039,9,["7","3.4s"]),
        (2157770933,15,["38%","+38"]),
        (415736304,13,["7","7.9s"]),
        (2671415350,34,["44%","35"]),
        (2729865674,16,["44"]),
        (3844758208,18,["15"]),
        (3928711197,10,["11","40%"]),
        (100480458,23,["60","41","27","3s","10s"]),
        (1786201577,15,["38%","26","50%"]),
        (4099513710,13,["29.7s","2:46 min"]),
        (173591857,25,["1:02 min","130"]),
        (1073007208,23,["22"]),
        (63026718,21,["450%","100%","42","225%"])
    ];

    private static GemReadout? Readout(uint item)
    {
        if (!GemStatistics.Stock.TryGetValue(item,out var stock)) return null;
        // Exercise the same resolver as a client whose gem definition is still loading.
        return GemDescriptionResolver.Resolve(item,new(false,Guid.Empty,false),"%k",
            stock.Rows,Enum.Parse<ItemRarity>(stock.Rarity),CultureInfo.InvariantCulture).Readout;
    }

    public static void Run(WorkshopQuote quote,ForgeView artisan,ForgeGear carrier,ForgeView basic,string? output)
    {
        Dev5Checks.Run(output);
        var labels=new List<string>();
        foreach (var (item,level,expected) in References)
        {
            var data=Readout(item)!;
            var actual=data.Values(item,level,0,.15f).Current;
            Check(actual.Select(r=>r.Text).SequenceEqual(expected),$"native stat mismatch {item}: {string.Join(", ",actual.Select(r=>r.Text))}");
            labels.Add($"{item} L{level}: "+string.Join(" | ",actual.Select(r=>$"{r.Text} {r.Label}")));
        }
        Check(References.Sum(r=>r.Values.Length)==29,"29 reference lines");
        Check(GemStatistics.Stock.Count==29 && GemStatistics.Stock.Values.Sum(g=>g.Rows.Length)==75,"all stock gems and stats");
        foreach (var gem in GemStatistics.Stock.Values)
        {
            var details=Readout(gem.Item)!;
            foreach (int level in new[]{1,9,21,50,105})
            {
                var (current,after)=details.Values(gem.Item,level,level+3,.15f);
                Check(current.Length==gem.Rows.Length && after.Length==current.Length && current.All(r=>r.Label.Length>0),"stock stat coverage");
                Check(current.Zip(after).All(p=>p.First.Id==p.Second.Id),"same config rows at next level");
            }
        }
        var puncture=GemStatistics.Stock[844759039];
        var json=JsonSerializer.SerializeToNode(new {value=puncture.Rows.Select(r=>new {
            locaId=r.Id,value=r.Raw,valueFormat=r.Format,scaleData=new {scaleFactor=r.Factor,function=r.Scaling,
                sourceEntityType=r.Source,scalingInputValue=r.Input},isSigned=r.Signed,isScaled=r.Scaled})});
        var parsed=GemStatistics.ReadRows(json,_=>null,puncture);
        Check(parsed.Length==2 && GemStatistics.Resolve(puncture.Item,parsed,9,.15f,CultureInfo.InvariantCulture)[1].Text=="3.4s","live row shape");
        Check(GemStatistics.Clean("<b>Hit now</b>")=="Hit now" &&
            GemStatistics.Clean("Hits for ... damage.")==null && GemStatistics.Clean("Damage %k") == null &&
            GemStatistics.Clean("Duration … seconds.")==null && GemStatistics.Clean("Trigger chance 50%%")=="Trigger chance 50%","complete text only");
        Check(GemStatistics.Resolve(puncture.Item,parsed,9,null,CultureInfo.InvariantCulture).Length==0 &&
            GemStatistics.Resolve(puncture.Item,parsed.Select(x=>x with {Scaling="Unknown"}),9,.15f,CultureInfo.InvariantCulture).Length==0,
            "no invented statistics for missing balance or unsupported scaling");
        Check(GemStatistics.Resolve(puncture.Item,parsed,9,.15f,CultureInfo.GetCultureInfo("de-DE"))[1].Text=="3,4s","localized precision");
        if (output!=null) File.WriteAllLines(Path.Combine(output,"verified-gem-statistics.txt"),labels);
        Console.WriteLine("PASS 13 reference gems, 29 expected lines, and 75 stat lines across 29 stock definitions.");

        var native=artisan with { Visit=Guid.NewGuid(),GemCreep=.15f };
        var test=new BenchState();
        test.Accept(native);
        test.Activate(new(BenchCommand.Enhance),1,100);
        test.Preferences(PurchasePreferences.Default.With(ForgeAction.Enhance,false));
        var request=test.Activate(new(BenchCommand.Review),1,101);
        Check(request is {Action:ForgeAction.Enhance} && test.Waiting && test.ProcessingLabel=="Enhancing…","processing latch");
        Check(test.Activate(new(BenchCommand.Review),1,102)==null && test.Activate(new(BenchCommand.Confirm),1,103)==null,"no duplicate activation");
        test.BeginRefresh(new(Guid.NewGuid(),native.Token));
        Check(!test.Refreshing,"stale progress is ignored");
        test.BeginRefresh(new(native.Visit,native.Token));
        Check(test.Refreshing && test.ProcessingLabel=="Refreshing…" && test.Activate(new(BenchCommand.Review),1,110)==null,"settled receipt awaits fresh quote");
        var refreshed=native with {Token=Guid.NewGuid(),Previous=native.Token,Open=false,Refresh=true};
        Check(test.Accept(refreshed) && test.Waiting,"routine refresh cannot release purchase");
        var reply=refreshed with {Token=Guid.NewGuid(),Previous=refreshed.Token,Refresh=false,Success=ForgeAction.Enhance};
        Check(test.Accept(reply) && !test.Waiting && !test.Refreshing &&
            test.Activate(new(BenchCommand.Review),1,111)!=null,"new press accepted without a timer once ready");
        Check(test.TimedOut(22_000),"timeout offers a read-only result check");
        var review=new BenchState();
        var currentView=basic with {Visit=Guid.NewGuid(),Token=Guid.NewGuid()};
        review.Accept(currentView);
        review.Activate(new(BenchCommand.Review),1,300);
        var snapshot=currentView with {Token=Guid.NewGuid(),Previous=currentView.Token,Open=false,Refresh=true,
            Gear=[currentView.Gear[0] with {Durability=7,Costs=currentView.Gear[0].Costs.Select(c=>c with {Held=c.Held+1}).ToArray()}]};
        Check(review.Reviewing && review.Accept(snapshot) && review.Reviewing,"durability and available inventory do not invalidate reviewed price");
        Check(review.Activate(new(BenchCommand.Confirm),1,301)?.Token==snapshot.Token,"intentional immediate confirmation survives refresh");
        var old=carrier;
        Check(PurchaseReadback.Matches(old,ForgeAction.Enhance,old.Unlocked+1,old with {
            Unlocked=old.Unlocked+1, Level=old.Level+1,Durability=20}) &&
            !PurchaseReadback.Matches(old,ForgeAction.Enhance,old.Unlocked+1,old),"fresh progress required while durability remains independent");
        Check(ForgeRules.SamePrice([quote.Rune with {Needed=20}], [quote.Rune with {Needed=20,Held=999}]) &&
            !ForgeRules.SamePrice([quote.Rune with {Needed=20}], [quote.Rune with {Needed=21}]),"fresh wallet amounts may change; price terms may not");

        var gemData=new[]{(844759039u,9,"Gem of Puncturing"),(100480458u,23,"Gem of Battle Mania"),
            (63026718u,21,"Gem of Focused Light"),(4099513710u,13,"Gem of Hopeful Embers"),
            (1378756449u,17,"Gem of Swiftness"),(2157770933u,15,"Gem of Retaliation"),(2671415350u,34,"Gem of Lesser Necromancy")};
        var entries=gemData.Select((it,i)=>new GemEntry(new((uint)(771+i),17,it.Item1),it.Item3,it.Item2,
            Readout(it.Item1)!.Rarity??ItemRarity.Common,i is 1 or 5,i+1)).ToArray();
        var wealthy=quote with {Progress=GemProgression.Create(new(),8,8,7,7),
            Gems=entries,Essences=quote.Essences.Select(c=>c with {Held=2500,Stored=1800}).ToArray()};
        foreach (var op in new[]{ForgeAction.Socket,ForgeAction.Extract,ForgeAction.Improve,ForgeAction.Recycle})
        {
            var nav=new BenchState();
            var selection=op==ForgeAction.Socket ? carrier : carrier with {Gem=entries[0].Key.Type,
                GemName=entries[0].Name,GemLevel=9,GemLimit=105};
            nav.Accept(artisan with {Visit=Guid.NewGuid(),Workshop=wealthy,Gear=[selection,.. entries.Select(e=>e.Display())]});
            nav.Activate(new(BenchCommand.Gems),1,105);
            nav.Activate(new(BenchCommand.GemMode,(int)op),1,106);
            nav.Inspect(1);
            Check(nav.Breakdown && nav.DismissSecondary() && !nav.Breakdown && !nav.DismissSecondary(),"Back dismisses detail once for "+op);
        }

        int layouts=0;
        foreach (var (width,height) in new[]{(1280,720),(1920,1080),(2560,1440),(3440,1440),(3840,2160)})
        foreach (int scale in Enumerable.Range(0,16).Select(n=>75+5*n))
        foreach (var scene in new[]{"insert-puncturing","extract-battle-mania","recycle-hopeful-embers","upgrade-focused-light",
            "upgrade-comparison","tooltip","processing","refreshing","above-cap","fallback","by-region","swiftness","retaliation","retaliation-tooltip","lesser-necromancy"})
        {
            var state=new BenchState();
            var drawing=new BenchDrawing();
            var recorder=new Recorder();
            var op=scene switch {
                "insert-puncturing" or "tooltip" or "fallback"=>ForgeAction.Socket,
                "retaliation" or "retaliation-tooltip"=>ForgeAction.Recycle,
                "extract-battle-mania" or "above-cap"=>ForgeAction.Extract,
                "recycle-hopeful-embers"=>ForgeAction.Recycle,
                _=>ForgeAction.Improve
            };
            var chosen=entries[scene switch {"extract-battle-mania"=>1,"upgrade-focused-light"=>2,"recycle-hopeful-embers" or "above-cap"=>3,"swiftness"=>4,"retaliation" or "retaliation-tooltip"=>5,"lesser-necromancy"=>6,_=>0}];
            var selected=op==ForgeAction.Socket?carrier:carrier with { Gem=chosen.Key.Type,GemName=chosen.Name,
                GemLevel=scene=="above-cap" ? 48 : chosen.Level,GemLimit=105 };
            var preview=wealthy;
            GemReadout? Inspect(uint item) => scene=="fallback" ? GemDescriptionResolver.Resolve(item,
                new(true,Guid.NewGuid(),true),"Unfilled %k",GemStatistics.Stock[item].Rows,Readout(item)!.Rarity,
                CultureInfo.InvariantCulture).Readout : Readout(item);
            var session=artisan with {Visit=Guid.NewGuid(),Token=Guid.NewGuid(),Workshop=preview,
                Progress=artisan.Progress! with {Tier=8},Flame=8,Character=49,GemCreep=.15f,
                Gear=[selected,..entries.Select(g=>g.Display())]};
            state.Accept(session);
            state.Activate(new(BenchCommand.Gems),1,100);
            state.Activate(new(BenchCommand.GemMode,(int)op),1,101);
            if (scene is "upgrade-comparison" or "by-region" or "processing" or "refreshing") state.Activate(new(BenchCommand.More),6,102);
            if (scene=="by-region") state.Inspect(1);
            if (scene=="swiftness")
                state.Activate(new(BenchCommand.Item,5),1,104);
            if (scene is "retaliation" or "retaliation-tooltip")
                state.Activate(new(BenchCommand.Item,6),1,104);
            if (scene is "processing" or "refreshing")
            {
                state.Preferences(PurchasePreferences.Default.With(ForgeAction.Improve,false));
                Check(state.Activate(new(BenchCommand.Review),1,103)!=null,"busy preview starts a fixture order");
                if (scene=="refreshing") state.BeginRefresh(new(session.Visit,session.Token));
            }
            var port=BenchPort.Fit(width,height,scale);
            drawing.Draw(recorder,port,state,-1,-1,false,false,110,gemDetails:Inspect);
            if (scene=="tooltip")
            {
                // Hover over the selected socket candidate label in the right panel.
                recorder.Commands.Clear();
                drawing.Draw(recorder,port,state,port.Width*2/3+130,370,false,false,110,gemDetails:Inspect);
            }
            if (scene=="retaliation-tooltip")
            {
                var card=drawing.Controls.Single(c=>c.Control==new BenchControl(BenchCommand.Item,6)).Box;
                recorder.Commands.Clear();
                drawing.Draw(recorder,port,state,card.X+5,card.Y+5,false,false,110,gemDetails:Inspect);
                Check(recorder.Commands.Count(c=>c[0].Equals("text") && ((string)c[2]).Contains("38% chance"))==2,
                    "Magic Chest Retaliation has identical description in tooltip and panel");
            }
            foreach (var command in recorder.Commands)
            {
                var b=port.Project((BenchBox)command[1]);
                if (command[0].Equals("text"))
                    Check(b.X>=0 && b.Y>=0 && b.Right<=width && b.Bottom<=height && b.H>0,"gem panel text bounds");
            }
            if (scene is "processing" or "refreshing") Check(!drawing.Controls.Any(x=>x.Control.Command==BenchCommand.Review),"pending disables purchase");
            if (output!=null && width==1920 && scale is 75 or 100 or 150)
                File.WriteAllText(Path.Combine(output,$"dev5-{scene}-{width}x{height}-{scale}.json"),
                    JsonSerializer.Serialize(new {width,height,scale,port,calls=recorder.Commands}));
            layouts++;
        }
        Console.WriteLine($"PASS {layouts} dev.4 gem layouts, back navigation, processing and refresh, and authoritative readback.");
    }
}
