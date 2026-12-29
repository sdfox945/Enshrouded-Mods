using System.Text.Json;
using System.Text.Json.Nodes;

namespace EmbervaleLanterns;

// File sort places controls before gameplay and lighting, and tools last.
// The old files remain valid 0.9.0 rollback sources. No saved outfit is rewritten.
internal static class PlayerSettingsImport
{
    internal static readonly string[] DensityNames=["Off","Half","ThreeQuarters","Balanced","Extra","Double"];
    internal static readonly string[] PercentLabels=["Off","50%","75%","100%","150%","200%"];

    private static JsonObject Source(string path)
    {
        if(!File.Exists(path)) return new();
        var obj=JsonNode.Parse(File.ReadAllText(path),documentOptions:new JsonDocumentOptions
            {CommentHandling=JsonCommentHandling.Skip,AllowTrailingCommas=true}) as JsonObject;
        if(obj==null) throw new InvalidDataException("Expected a JSON object in "+Path.GetFileName(path));
        return obj;
    }

    private static void Publish(string path,JsonObject obj)
    {
        if(File.Exists(path)) return;
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(tmp,obj.ToJsonString(new JsonSerializerOptions {WriteIndented=true}));
        File.Move(tmp,path);
    }

    internal static void CopyLegacy(string folder)
    {
        string PathFor(string part) => Path.Combine(folder,"embervale-lanterns-"+part+"client.json");
        if(File.Exists(PathFor("controls-")) && File.Exists(PathFor("tools-"))) return;
        string[] files=[PathFor(""),PathFor("arcanist-"),PathFor("warmth-")];
        if(!files.Any(File.Exists)) return;
        var position=Source(files[0]);
        var effects=Source(files[1]);
        var warmth=Source(files[2]);
        var personal=new JsonObject();
        var advanced=new JsonObject();
        void Move(JsonObject source,string key,JsonObject target,string dest)
        {
            if(source.Remove(key,out var value)) target[dest]=value;
        }
        foreach(var key in new[]{"startMode","autoAtNight","leaveDeployed"})
            Move(position,key,personal,key);
        foreach(var (oldName,newName) in new[]{("hiddenTorso","torsoAppearance"),("hiddenLegs","legAppearance")})
            if(position.Remove(oldName,out var flag))
                position[newName]=flag?.GetValue<bool>()==true?"Hidden":"Automatic";
        Move(warmth,"wayfarerDiagnostics",advanced,"wayfarerDiagnostics");
        Move(warmth,"domeOpacity",warmth,"domeOpacityPercent");
        Move(warmth,"visibilityDistance",warmth,"visibilityDistanceMetres");
        if(warmth["particleDensity"] is JsonValue density && density.TryGetValue<string>(out var old)
           && Enum.TryParse<DomeDensity>(old,true,out var value) && Enum.IsDefined(value))
            warmth["particleDensity"]=DensityNames[(int)value];
        foreach(var file in files)
            if(File.Exists(file) && !File.Exists(file+".pre-091.bak")) File.Copy(file,file+".pre-091.bak");
        Publish(PathFor("tools-"),new JsonObject{["advancedDiagnostics"]=advanced});
        Publish(PathFor("controls-"),new JsonObject {
            ["lanternPosition"]=position,["personalPreferences"]=personal,
            ["warmthDomeAndParticles"]=warmth,["lanternVisualEffects"]=effects
        });
    }
}
