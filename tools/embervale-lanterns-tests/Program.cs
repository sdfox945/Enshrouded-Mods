// Offline only. Run against the DLL extracted from KilnPack and a matching Kiln host and TestKit.
using System.Reflection;
using System.Text.Json;
using Kiln;
using Kiln.TestKit;
using EmbervaleLanterns;
using static System.Reflection.BindingFlags;
using static System.Globalization.CultureInfo;

DefaultThreadCurrentCulture=InvariantCulture;
var flags=Public|NonPublic|Instance;
var dir=Path.GetFullPath(args[0]);
bool restart=args[1]=="read";
if (!restart && Directory.Exists(dir)) throw new IOException("Use an unused fixture directory.");
Directory.CreateDirectory(dir);
using var kit=new KilnHarness();
var handle=kit.Load<Probe>(new ModManifest("embervale-lanterns"));
var admin=kit.Players.Join("Admin",101,rights:PlayerPermissions.KickBan,isAdmin:true,position:default(WorldPosition));
var guest=kit.Players.Join("Guest",102,position:default(WorldPosition));
kit.Step(3);
var player=kit.Run(()=>Players.Find(admin.Entity)!.Entity);
var visitor=kit.Run(()=>Players.Find(guest.Entity)!.Entity);
var validator=typeof(ServerPage).Assembly.GetType("Kiln.ServerUiPagePlan",true)!.GetMethod("Of",Public|Static)!;
static void Require(bool yes,string message){if(!yes)throw new Exception(message);}
int checks=0, pages=0, values=0, lights=0;
void Validate(ServerPage p){
    validator.Invoke(null,[p]);
    checks++;
}
ModConfig<T> ConfigFor<T>(string id,ConfigKind kind=ConfigKind.Server) where T:class,new(){
    var config=(ModConfig<T>)Activator.CreateInstance(typeof(ModConfig<T>),flags,null,[null,id,kind],null)!;
    typeof(ConfigFile).GetProperty("FilePath")!.SetValue(config,Path.Combine(dir,id+".json"));
    var load=typeof(ConfigFile).GetMethod("Load",flags)!;
    object?[] loadArgs=load.GetParameters().Length==3 ? [true,null,false] : [true,null];
    load.Invoke(config,loadArgs);
    return config;
}
// Independent local fixtures. No existing game configuration is read.
kit.As(handle,()=>{
    string Name(string id) => Path.Combine(dir,"embervale-lanterns-"+id+".json");
    if(!restart)
    {
        File.WriteAllText(Name("client"),JsonSerializer.Serialize(new { hiddenTorso=true, hiddenLegs=false, automaticFitting=true, beltHeightCm=-4, startMode="RememberLastState", autoAtNight=true, leaveDeployed=true }));
        File.WriteAllText(Name("arcanist-client"),JsonSerializer.Serialize(new { quality="High", levitate=false }));
        File.WriteAllText(Name("warmth-client"),JsonSerializer.Serialize(new {wayfarerDiagnostics=true,domeOpacity=10,particleDensity="Percent100",visibilityDistance=44}));
    }
    var import=typeof(PlayerSettings).Assembly.GetType("EmbervaleLanterns.PlayerSettingsImport")!.GetMethod("CopyLegacy",Static|NonPublic)!;
    import.Invoke(null,[dir]);
    var player=ConfigFor<PlayerSettings>("embervale-lanterns-controls-client",ConfigKind.Client);
    var tools=ConfigFor<DiagnosticSettings>("embervale-lanterns-tools-client",ConfigKind.Client);
    var root=player.Value;
    Require(root.LanternPosition.BeltHeightCm==-4 && root.LanternPosition.LegAppearance==GarmentMode.Automatic,"old trim and visible setting");
    Require(root.PersonalPreferences.LeaveDeployed && root.PersonalPreferences.AutoAtNight &&
        root.PersonalPreferences.StartMode==LanternStartup.RememberLastState,"personal settings");
    Require(root.WarmthDomeAndParticles.VisibilityDistance==44 && root.WarmthDomeAndParticles.DomeOpacity==10 &&
        !root.LanternVisualEffects.Levitate && tools.Value.AdvancedDiagnostics.WayfarerDiagnostics,"effects import");
    Require(!tools.Value.AdvancedDiagnostics.FittingDiagnostics,"diagnostics default");
    Require(player.Entries.Select(e=>e.Path.Split('.')[0]).Distinct().SequenceEqual(
        new[]{"lanternPosition","personalPreferences","warmthDomeAndParticles","lanternVisualEffects"}),"player controls order");
    foreach(var suffix in new[]{"client","arcanist-client","warmth-client"})
        Require(File.ReadAllText(Name(suffix))==File.ReadAllText(Name(suffix)+".pre-091.bak"),"original config changed");
    if(!restart)
    {
        Require(root.LanternPosition.TorsoAppearance==GarmentMode.Hidden,"explicit hide import");
        Require(root.WarmthDomeAndParticles.Density==DensityChoice.Balanced,"default 100%");
        root.LanternPosition=new LanternAppearanceConfig {TorsoAppearance=GarmentMode.Visible,BeltHeightCm=-4};
        root.WarmthDomeAndParticles.Density=DensityChoice.Double;
        player.Save();
    }
    Require(root.LanternPosition.TorsoAppearance==GarmentMode.Visible &&
        root.WarmthDomeAndParticles.Density==DensityChoice.Double,"quick controls persistence");
    Console.WriteLine("Player sections, visibility, backups, density and diagnostics verified.");
    foreach(var density in Enum.GetValues<DomeDensity>())
    {
        string id="warmth-"+density;
        var local=ConfigFor<WarmthVisualSettings>(id,ConfigKind.Client);
        if(!restart)
        {
            Require(local.Value.ParticleDensity==DomeDensity.Percent100,"New default");
            local.Set("particleDensity",((DensityChoice)density).ToString());
            local.Save();
        }
        Require(local.Value.ParticleDensity==density && local.Value.DomeOpacity==10 &&
                local.Value.ParticleEffects && !local.Value.WayfarerDiagnostics,"Local density persistence");
        Require(!local.SyncedValuesJson().Contains("particleDensity"),"Particle density must remain local");
    }
    Console.WriteLine($"Warmth client settings: {Enum.GetValues<DomeDensity>().Length} presets, restart={restart}");
});
void Exercise<T>(string name) where T:class,new(){
    var cfg=ConfigFor<T>(name);
    var peer=ConfigFor<T>("client-"+name);
    string expected=Path.Combine(dir,name+".expected");
    void Sync(){
        using var json=JsonDocument.Parse(cfg.SyncedValuesJson());
        typeof(ConfigFile).GetMethod("ApplyServerValues",flags)!.Invoke(peer,[json.RootElement,false,false]);
        Require(peer.SyncedValuesJson()==cfg.SyncedValuesJson(),"sync "+name);
    }
    if(restart){
        Require(File.ReadAllText(expected)==cfg.SyncedValuesJson(),"restart "+name);
        Sync();
        return;
    }
    var host=new ServerUiViewer(player,"Host",0,0,true);
    var remote=host with {Hosted=false};
    var denied=new ServerUiViewer(visitor,"Guest",0,0,false);
    bool game=name=="GameplayWindow";
    var type=typeof(EmbervaleLanternsMod).GetNestedType(name,NonPublic)!;
    var instance=Activator.CreateInstance(type,flags,null,game?[new EmbervaleLanternsMod(),cfg]:[cfg],null)!;
    var w=(ServerWindow)type.GetProperty("Window",flags)!.GetValue(instance)!;
    var method=type.GetMethod("Submit",flags)!;
    bool authorized=w.Visible!(remote);
    Console.WriteLine($"{name} TestKit host={w.Visible(host)} remoteAdmin={authorized} guest={w.Visible(denied)} chat={Capabilities.Is("kiln.chat")}");
    Require(authorized && w.Visible(host) && !w.Visible(denied),"roles");
    var editor=authorized?remote:host;
    ServerUiReply Click(string id,string value="",string radius="",bool accept=true){
        Func<string,string?> read=key=>key=="radius"?radius:value;
        ServerUiReply Submit(ServerUiViewer user)=>(ServerUiReply)method.Invoke(instance,[user,id,read])!;
        var before=cfg.SyncedValuesJson();
        Require(!Submit(denied).Ok && before==cfg.SyncedValuesJson(),"guest "+id);
        var result=Submit(editor);
        Require(result.Ok==accept && (accept||before==cfg.SyncedValuesJson()),id+" value="+value+" result="+result);
        if(result.Page!=null)Validate(result.Page);
        return result;
    }
    var root=w.Page(host);
    Validate(root); pages++;
    Click("invalid","",accept:false);
    var start=cfg.SyncedValuesJson();
    Require(root.Rows.OfType<ServerButtonRow>().Count()==(game ? 11:8),"missing section");
    foreach(var b in root.Rows.OfType<ServerButtonRow>()){
        var section=Click(b.Id).Page!;
        pages++;
        string Button(ServerPage p,string prefix)=>p.Rows.OfType<ServerButtonRow>().Single(x=>x.Id.StartsWith(prefix,StringComparison.Ordinal)).Id;
        if(!game){
            var radii=section.Rows.OfType<ServerChoiceRow>().Single().Options;
            Click("back");
            var stale=Button(section,"save-");
            Click(stale,"0.26",radii[0].Value,false);
            Click(stale,"1","invalid",false);
            for(int n=5;n<=60;n++){
                var choice=radii[n%radii.Count].Value;
                section=Click(Button(section,"save-"),(n/20d).ToString(InvariantCulture),choice).Page!;
                Require(section.Rows.OfType<ServerChoiceRow>().Single().Value==choice &&
                    double.Parse(section.Rows.OfType<ServerFieldRow>().Single().Value!,InvariantCulture)==n/20d,"lighting readback");
                if(n==5)Click(stale,"1",choice,false);
                Sync();
                lights++;
            }
            Sync();
            continue;
        }
        Click("home");
        foreach(var edit in section.Rows.OfType<ServerButtonRow>().Where(x=>x.Id.StartsWith("edit-"))){
            ServerPage Open()=>Click(edit.Id).Page!;
            var page=Open();
            pages++;
            var saved=cfg.SyncedValuesJson();
            var cancel=page.Rows.OfType<ServerButtonRow>().Single(x=>x.Label=="Cancel").Id;
            Require(cancel==b.Id,"cancel route");
            Click(cancel);
            Require(saved==cfg.SyncedValuesJson(),"cancel");
            var stale=Button(page,"apply-");
            Click(stale,"invalid",accept:false);
            IEnumerable<string> choices;
            if(page.Rows.OfType<ServerChoiceRow>().SingleOrDefault() is {} dropdown){
                choices=dropdown.Options.Select(o=>o.Value);
                Click(stale,"0",accept:false);
            }else{
                var options=(Array)type.GetField("Options",Static|NonPublic)!.GetValue(null)!;
                var o=options.Cast<object>().Single(x=>x.GetType().GetProperty("Edit")!.GetValue(x)!.Equals(edit.Id));
                int Number(string key)=>(int)o.GetType().GetProperty(key)!.GetValue(o)!;
                int first=Number("Min"),last=Number("Max"),step=Number("Step");
                choices=Enumerable.Range(0,1+(last-first)/step).Select(i=>(first+i*step).ToString());
                Click(stale,(last+1).ToString(),accept:false);
                Click(stale,(first-1).ToString(),accept:false);
                if(step>1)Click(stale,(first+1).ToString(),accept:false);
            }
            bool staleTest=false;
            foreach(var v in choices){
                var submit=Button(page,"apply-");
                Click(submit,v);
                page=Open();
                var actual=page.Rows.OfType<ServerChoiceRow>().SingleOrDefault()?.Value ??
                    page.Rows.OfType<ServerFieldRow>().Single().Value;
                Require(actual==v,edit.Id+" expected "+v+" read "+actual);
                if(!staleTest && Button(page,"apply-")!=stale){Click(stale,v,accept:false);staleTest=true;}
                Sync();
                values++;
            }
            Require(staleTest,"no change "+edit.Id);
            Sync();
        }
    }
    Require(start!=cfg.SyncedValuesJson() && string.IsNullOrEmpty(cfg.LastWriteError),"persistence");
    File.WriteAllText(expected,cfg.SyncedValuesJson());
}
kit.As(handle,()=>{Exercise<LanternGameplay>("GameplayWindow");Exercise<LanternLightingConfig>("LightingWindow");});
if(!restart)Require(pages==66 && lights==448 && values==2389,"coverage");
Console.WriteLine($"PASS restart={restart} pages={pages} Kiln validations={checks} gameplay values={values} lighting settings={lights}");
sealed class Probe:Mod {}
