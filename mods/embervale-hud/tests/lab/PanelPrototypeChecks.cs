using System.Diagnostics;
using System.Text.Json;
using Kiln;
using Kiln.Testing;

namespace EmbervaleHud;

public static class PanelPrototypeChecks
{
    [KilnTest]
    public static void PanelEdgesAndSessions()
    {
        var grid=new ToolPrefs(GridSnap:true,GridSize:32,Distance:6,Guides:false);
        Check(Board.Snap(322,408,1920,grid,0,0,out var gridLine)==320&&gridLine==320);
        Check(Board.Snap(328,408,1920,grid,0,0,out gridLine)==328&&gridLine==-1);
        foreach(var preset in Presets.All)
        {
            Check(preset.Design.Valid());
            foreach(float width in new float[]{1280,1920,2560,3440,5120})
            {
                var board=Board.Of(width,1080);
                var d=preset.Design;
                var linked=board.Link(d,0);
                Check(linked.Valid() && board.Box(1,linked.Character.Position)==board.Box(1,d.Character.Position));
                foreach(var a in Enum.GetValues<HudAnchor>())
                {
                    var moved=board.Anchor(linked,0,a);
                    Check(moved.Valid());
                    var row=board.Arrange(moved,PanelGroup.New with {Direction=Arrangement.Horizontal,Align=Alignment.End});
                    var bounds=board.Bounds(row,0);
                    Check(row.Valid()&&bounds.X>=0&&bounds.Y>=0&&bounds.X+bounds.Width<=board.Width+.01f);
                    Check(board.Link(row,0)==(row with {Group=null}));
                    var locked=row with {Group=row.Group! with {Locked=true}};
                    Check(board.Move(locked,0,120,12)==locked);
                }
            }
        }
        var wide=Board.Of(3440,1440);
        var one=PanelGroup.New with {Members=21,Name="Vitals"};
        var two=PanelGroup.New with {Members=42,Name="Progress"};
        var mixed=wide.Join(wide.Join(Presets.All[1].Design,null,one,0),null,two,1);
        Check(mixed.GroupCount==2&&mixed.Valid());
        Check(wide.Join(mixed,null,one with {Name="overlap"},0)==mixed);
        Check(!(mixed with {More=[two with {Name="VITALS"}]}).Valid());
        Check(!(mixed with {More=[two with {Members=43}]}).Valid());
        Check(!(mixed with {Group=one with {Members=ulong.MaxValue}}).Valid());
        var aligned=wide.Arrange(mixed,one with {Direction=Arrangement.Vertical,Align=Alignment.Middle});
        Check(aligned.For(4)?.Align==Alignment.Middle&&aligned.For(5)==two);
        var zoom=wide.ScaleGroup(aligned,aligned.For(2)!,1.1f);
        Check(zoom[2].Position.Scale>aligned[2].Position.Scale&&zoom[3]==aligned[3]);
        Check(zoom.Detach(1).For(2)?.Members==20);
        Check((Skin.Themes[0] with {Name="Custom"}).Identify()==Skin.Themes[0]);
        Check((Skin.Themes[0] with {Spacing=18}).Identify().Modified);
        Check(PanelDraft.Snap(-100, 180, 1920, 10, 0, 0, out var guide) == 0 && guide == 0);
        Check(PanelDraft.Snap(1738, 180, 1920, 10, 0, 0, out guide) == 1740 && guide == 1920);
        Check(PanelDraft.Snap(870, 180, 1920, 10, 0, 0, out guide) == 870 && guide == 960);
        Check(PanelDraft.Snap(445, 180, 1920, 10, 440, 320, out guide) == 440 && guide == 440);
        Check(PanelDraft.Snap(578, 180, 1920, 10, 440, 320, out guide) == 580 && guide == 760);
        Check(PanelDraft.Snap(346, 180, 1920, 10, 440, 320, out guide) == 346 && guide == -1);
        Check(PanelEditor.InvalidContext(1, 2, ScreenKind.InGame, ScreenKind.InGame));
        Check(PanelEditor.InvalidContext(1, 1, ScreenKind.PauseMenu, ScreenKind.Loading));
        Check(!PanelEditor.InvalidContext(1, 1, ScreenKind.PauseMenu, ScreenKind.PauseMenu));
        static void Check(bool ok)
        {
            if (!ok) throw new InvalidOperationException("Unexpected panel snap or session state.");
        }
    }

    // Dedicated fixture only. Measures the same mailbox method called by the solo Post handler.
    // No editor is active, no UI rendering occurs, and no elapsed time is treated as a frame time.
    [KilnTest]
    public static async Task HostMailboxTimings()
    {
        var config = Config.All.OfType<ModConfig<ServerSettings>>().Single();
        const string key = "targets.requireClearVoxelLineOfSight";
        bool original = config.Value.Targets.RequireVoxelVisibility;
        var server = new EnemyServer(config);
        var transport = new InspectionProvider(null);
        var position = new WorldPosition(3805.8,833,1433.8);
        var viewer = await Spawn.Entity("1_Player",position);
        var target = await Spawn.Entity("Enemy_Vukah_Melee",position with { X=position.X+5 });
        var records = new List<object>(72);
        await Task.Delay(300);
        try
        {
            for (uint i=1; i<=72; i++)
            {
                bool sight = (i-1)%4 < 2;
                if (sight != config.Value.Targets.RequireVoxelVisibility && !config.TrySet(key,sight,out var why))
                    throw new InvalidOperationException(why);
                bool aimed = i%2==1;
                var before = HudDiagnostics.ServerTicks;
                long state=HudDiagnostics.State,direct=HudDiagnostics.Direct,camera=HudDiagnostics.Camera,
                    tracking=HudDiagnostics.Tracking,level=HudDiagnostics.Level;
                int gc = GC.CollectionCount(0);
                transport.QueueLocal(viewer,new(1,i,aimed?target:EntityId.None,true,true,true,true,true));
                long start = Stopwatch.GetTimestamp();
                transport.Pump(server);
                double elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if (transport.Response is not { } response || response.Sequence != i || transport.Waiting)
                    throw new InvalidOperationException("Missing or stale mailbox response.");
                records.Add(new { i, aimed, sight, elapsed, hit=response.Crosshair != null,
                    stateUs=(HudDiagnostics.State-state)*1e6/Stopwatch.Frequency,
                    directUs=(HudDiagnostics.Direct-direct)*1e6/Stopwatch.Frequency,
                    cameraUs=(HudDiagnostics.Camera-camera)*1e6/Stopwatch.Frequency,
                    trackingUs=(HudDiagnostics.Tracking-tracking)*1e6/Stopwatch.Frequency,
                    levelUs=(HudDiagnostics.Level-level)*1e6/Stopwatch.Frequency,
                    readUs=(HudDiagnostics.ServerTicks-before)*1e6/Stopwatch.Frequency, gc=GC.CollectionCount(0)-gc });
                await Task.Delay(150);
            }
            File.WriteAllText(Path.Combine(Config.Directory,"hud-m2b-mailbox.lab.json"),JsonSerializer.Serialize(records));
        }
        finally
        {
            transport.Cancel();
            if (!config.TrySet(key,original,out var error)) throw new InvalidOperationException(error);
        }
    }
}
