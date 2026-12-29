using System.Numerics;
using System.Text.Json;
using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    private static readonly string[] Sections=[
        "Lantern position & outfit adjustments","Personal preferences","Warmth dome & particles",
        "Lantern visual effects","Gameplay - server controlled","Lighting - server controlled","Advanced diagnostics"];
    private static readonly string[] Modes=["Automatic detection","Treat as visible","Treat as hidden"];
    private static readonly string[] StartOptions=["Lit","Extinguished","Remember last state"];
    private static readonly string[] QualityOptions=["Off","Low","High"];
    private static readonly string[] LampNames=Tiers.Select(t=>t.Name).ToArray();
    private KeyBinding? _positionKey;
    private int _page, _selectedLamp;
    private PlayerSettings? _panelSettings;
    private DiagnosticOptions? _panelDiagnostics;
    private FitSurface? _editorSurface;
    private Adjustment _lastTune;
    private HipPose _editPose;
    private long _snapshotUntil;

    private void OpenControls(int page)
    {
        if(_appearance==null || _diagnosticConfig==null) return;
        _lanternGesture.Cancel();
        _page=page;
        _draft=null;
        _editorSurface=null;
        Volatile.Write(ref _preview,null);
        _panelSettings=JsonSerializer.Deserialize<PlayerSettings>(JsonSerializer.Serialize(_appearance.Value));
        var flags=_diagnosticConfig.Value.AdvancedDiagnostics;
        _panelDiagnostics=new(){FittingDiagnostics=flags.FittingDiagnostics,WayfarerDiagnostics=flags.WayfarerDiagnostics};
        _fitWindow?.Show();
    }

    private void ApplyControls(PlayerSettings draft,DiagnosticOptions flags)
    {
        int page=_page;
        Context.Scheduler.Post(()=>
        {
            if(_appearance==null || _diagnosticConfig==null) return;
            if(page==6)
            {
                _diagnosticConfig.Value.AdvancedDiagnostics=flags;
                _diagnosticConfig.Save();
            }
            else
            {
                var cfg=_appearance.Value;
                if(page==0) cfg.LanternPosition=draft.LanternPosition;
                if(page==1) cfg.PersonalPreferences=draft.PersonalPreferences;
                if(page==2) cfg.WarmthDomeAndParticles=draft.WarmthDomeAndParticles;
                if(page==3) cfg.LanternVisualEffects=draft.LanternVisualEffects;
                _appearance.Save();
            }
            var error=page==6?_diagnosticConfig.LastWriteError:_appearance.LastWriteError;
            if(!string.IsNullOrEmpty(error)) Client.Post(()=>Hud.Toast("Lantern preference could not be saved."));
        });
        CancelFit();
    }

    private void DrawControls(UiDraw ui)
    {
        if(_panelSettings is not { } cfg || _panelDiagnostics is not { } diagnostics) return;
        int page=_page;
        if(_draft!=null && _draft.Card!=_currentOutfit) { CancelFit(); return; }
        if(ui.Combo("Section",ref page,Sections) && page!=_page)
        {
            OpenControls(page);
            return;
        }
        if(page==0 && _draft!=null) { DrawFit(ui); return; }

        bool Toggle(string label,bool value) { ui.Checkbox(label,ref value); return value; }
        int Number(string label,int value,int min,int max) { ui.Slider(label,ref value,min,max); return value; }
        int Choice(string label,int index,string[] options)
        {
            ui.Combo(label,ref index,options);
            return Math.Clamp(index,0,options.Length-1);
        }
        switch(page)
        {
            case 0:
                var a=cfg.LanternPosition;
                ui.TextWrapped(FitStatus());
                if(MemoryEnabled && _currentOutfit!=null)
                {
                    if(ui.Button("Adjust worn outfit")) { OpenFit(); return; }
                }
                else ui.TextWrapped("Wear a lantern and enable automatic fitting and outfit memory to edit one look.");
                a.AutomaticFitting=Toggle("Automatic fitting",a.AutomaticFitting);
                a.RememberOutfits=Toggle("Remember outfits",a.RememberOutfits);
                a.TorsoAppearance=(GarmentMode)Choice("Torso appearance",(int)a.TorsoAppearance,Modes);
                a.LegAppearance=(GarmentMode)Choice("Leg appearance",(int)a.LegAppearance,Modes);
                ui.TextWrapped("Fitting only. This does not change your armor visibility. Overrides affect every outfit.");
                a.BeltOffsetCm=Number("Default outward (cm)",a.BeltOffsetCm,-10,8);
                a.BeltHeightCm=Number("Default height (cm)",a.BeltHeightCm,-10,10);
                a.ForwardCm=Number("Default forward (cm)",a.ForwardCm,-8,8);
                a.RotationDegrees=Number("Default roll (degrees)",a.RotationDegrees,-15,15);
                break;
            case 1:
                var personal=cfg.PersonalPreferences;
                personal.StartMode=(LanternStartup)Choice("Start mode",(int)personal.StartMode,StartOptions);
                personal.AutoAtNight=Toggle("Auto at night",personal.AutoAtNight);
                personal.LeaveDeployed=Toggle("Leave deployed",personal.LeaveDeployed);
                ui.TextWrapped("Leave deployed opts out of automatic distance recall.");
                break;
            case 2:
                var w=cfg.WarmthDomeAndParticles;
                w.WarmthDome=Toggle("Warmth dome",w.WarmthDome);
                w.DomeOpacity=Number("Opacity (%)",w.DomeOpacity,0,100);
                w.GroundPerimeter=Toggle("Ground perimeter",w.GroundPerimeter);
                w.ParticleEffects=Toggle("Particle effects",w.ParticleEffects);
                w.Density=(DensityChoice)Choice("Particle density",(int)w.Density,PlayerSettingsImport.PercentLabels);
                w.DeploymentAnimation=Toggle("Deployment animation",w.DeploymentAnimation);
                w.OtherPlayersDomes=Toggle("Other players' domes",w.OtherPlayersDomes);
                w.VisibilityDistance=Number("Visibility (m)",w.VisibilityDistance,5,80);
                ui.TextWrapped("These visual preferences leave frost resistance unchanged.");
                break;
            case 3:
                var v=cfg.LanternVisualEffects;
                v.Quality=(ArcaneQuality)Choice("Quality",(int)v.Quality,QualityOptions);
                v.Animate=Toggle("Animate",v.Animate);
                v.Levitate=Toggle("Arcanist levitation",v.Levitate);
                v.GroundSigil=Toggle("Ground sigil",v.GroundSigil);
                v.IntensityPercent=Number("Intensity (%)",v.IntensityPercent,0,100);
                v.DistanceMetres=Number("Distance (m)",v.DistanceMetres,5,40);
                break;
            case 4:
            case 5:
                _selectedLamp=Choice("Lantern",_selectedLamp,LampNames);
                ui.TextWrapped("Server controlled. Hosts and administrators can edit these values in Kiln > Server.");
                if(page==4 && _gameplay!=null)
                    ui.TextWrapped(DescribeRules(_selectedLamp,_gameplay.Value,
                        Volatile.Read(ref _clientField).ForPlayer(Client.LocalPlayer)));
                if(page==5 && _lighting!=null)
                    ui.TextWrapped(LightingWindow.Detail(_selectedLamp,_lighting.Value.ForLantern(Tiers[_selectedLamp].GlowName)));
                if(ui.Button("Close")) CancelFit();
                return;
            case 6:
                diagnostics.FittingDiagnostics=Toggle("Fitting diagnostics",diagnostics.FittingDiagnostics);
                diagnostics.WayfarerDiagnostics=Toggle("Wayfarer diagnostics",diagnostics.WayfarerDiagnostics);
                if(diagnostics.FittingDiagnostics && _diagnosticConfig?.Value.AdvancedDiagnostics.FittingDiagnostics==true)
                {
                    if(ui.Button("Capture fit")) CaptureFit();
                    if(Environment.TickCount64<_snapshotUntil && _snapshot!=null) DrawSnapshot(ui,_snapshot);
                }
                else ui.TextWrapped("Apply to enable Capture fit. Snapshots are manual and contain no player identifiers.");
                break;
        }
        ui.TextDisabled("Apply before switching sections.");
        if(ui.Button("Apply")) { ApplyControls(cfg,diagnostics); return; }
        ui.SameLine();
        if(ui.Button("Cancel")) CancelFit();
    }

    private sealed record Snapshot(HipPose Pose,int Lamp,string Description);
    private Snapshot? _snapshot;

    private void CaptureFit()
    {
        if(_currentOutfit is not { } c || _diagnosticConfig?.Value.AdvancedDiagnostics.FittingDiagnostics!=true) return;
        int lamp=TierIndex(new ItemId(c.Lamp));
        if(lamp<0) return;
        var prefs=LocalPreferences;
        var saved=MemoryEnabled?_book.Read(c):null;
        var tune=saved??prefs.DefaultAdjustment;
        var result=new FitSurface(c.Gear,c.Profile).Solve(lamp,tune);
        var pose=prefs.Manual?tune.On(default):result.Pose;
        var hook=(BeltAnchor+pose.Translation)*1000;
        var pin=(BeltAnchor+pose.Button)*1000;
        string Equipment(uint id)=>id==0?"bare":Items.DisplayName(new ItemId(id))??"custom or unknown item";
        var settings=_appearance!.Value.LanternPosition;
        var estimate=prefs.Manual || result.Cost<0 || !c.Known ? "Clearance unavailable" :
            $"Clip {result.ClipGap} mm, housing {result.HousingGap} mm";
        string text=$"{Tiers[lamp].Name} · {FitStatus()} · {c.Profile}. "+
            $"Torso {Equipment(c.Gear.Chest)} ({settings.TorsoAppearance}, vanity={(c.Sources&1)!=0}, layer={(c.Sources&4)!=0}). "+
            $"Legs {Equipment(c.Gear.Legs)} ({settings.LegAppearance}, vanity={(c.Sources&2)!=0}, layer={(c.Sources&8)!=0}). "+
            $"Estimated pelvis mm: button {pin:F0}, hook {hook:F0}. {estimate}. "+
            $"Trim cm {tune.Out}/{tune.Up}/{tune.Forward}, roll {tune.Roll} degrees, saved={saved.HasValue}. "+
            $"Tilt {20+pose.Roll} degrees, links {pose.LinkDegrees}/{pose.UpperDegrees}, sway limit {pose.Swing}%.";
        Log.Info("Fitting snapshot (estimates only): "+text);
        _snapshot=new(pose,lamp,text);
        _snapshotUntil=Environment.TickCount64+12000;
    }

    private static void DrawSnapshot(UiDraw ui,Snapshot data)
    {
        ui.TextWrapped(data.Description);
        ui.TextDisabled("Side projection · button / hinge / eye / chamber");
        var origin=ui.Cursor;
        var pose=data.Pose;
        var hook=pose.Translation;
        var center=hook+Vector3.Transform(new Vector3(0,-Tiers[data.Lamp].ChamberBelowHook,0),pose.Tilt*WornTilt);
        void Mark(Vector3 p,Color tint)
        {
            var x=origin.ScreenX+135+(p.X-hook.X)*550;
            var y=origin.ScreenY+55-(p.Y-hook.Y)*550;
            ui.DrawRect(x-4,y-4,x+4,y+4,tint,3);
        }
        Mark(pose.Button,new(126,232,255)); Mark(pose.Elbow,new(183,197,210));
        Mark(hook,new(255,224,142)); Mark(center,new(255,159,74));
        ui.Space(300,145);
    }
}
