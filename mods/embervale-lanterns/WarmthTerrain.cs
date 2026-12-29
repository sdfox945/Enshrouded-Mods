using Kiln;

namespace EmbervaleLanterns;

// A compact vertical profile of the buff boundary. Only complete profiles are
// published. Reuse the same instance between updates so gear snapshots stay stable.
internal sealed class AuraTerrain
{
    internal static int Samples(int radius) => Math.Clamp(radius*6,24,96);
    private readonly byte[] _heights;
    public int Radius { get; }

    internal AuraTerrain(int radius, byte[] heights)
    {
        if(heights.Length!=Samples(radius)) throw new ArgumentException("Incomplete warmth survey.");
        Radius = radius;
        _heights = heights;
    }

    public static byte EncodeHeight(double relativeY, int radius)
    {
        if (!double.IsFinite(relativeY) || Math.Abs(relativeY) > Math.Min(radius * .65, 2.5))
            return 0;
        return (byte)(128 + Math.Round(relativeY * 50));
    }

    private float Sample(int i) => _heights[i] == 0 ? 0 : (_heights[i]-128) * .02f;

    public float Height(float turn)
    {
        float index = (turn - MathF.Floor(turn)) * _heights.Length;
        int i = (int)index;
        float a = Sample(i % _heights.Length);
        float b = Sample((i+1) % _heights.Length);
        return a + (b-a) * (index-i);
    }

    public void Encode(NetWriter writer)
    {
        writer.Byte((byte)Radius);
        foreach (var level in _heights) writer.Byte(level);
    }

    public static AuraTerrain Decode(ref NetReader reader)
    {
        var radius = reader.Byte();
        if (radius is < 1 or > 20) throw new NetFormatException("Invalid warmth radius");
        var heights = new byte[Samples(radius)];
        for (int i=0; i<heights.Length; i++) heights[i]=reader.Byte();
        return new AuraTerrain(radius,heights);
    }
}

public sealed partial class EmbervaleLanternsMod
{
    private sealed class TerrainSurvey(WorldPosition center,int radius)
    {
        public readonly WorldPosition Center = center;
        public readonly int Radius = radius;
        public readonly byte[] Heights = new byte[AuraTerrain.Samples(radius)];
        public int Count;
        public AuraTerrain? Result;
    }

    private readonly Dictionary<EntityId,TerrainSurvey> _terrainProfiles = [];

    private static bool WarmthEnabled(LanternGameplay cfg,LampRules rules,uint features) =>
        cfg.Bonuses && cfg.Warmth && rules.Frost is >=1 and <=10 &&
        (features & (1u << (11+rules.Frost))) != 0;

    // Voxel queries require the server thread. Spread the work across display
    // updates and cache until the anchor or server radius changes.
    private AuraTerrain? TerrainFor(EntityId owner,LanternTier tier,WorldPosition center,bool lit,ref int budget)
    {
        if (!lit || _gameplay?.Value is not { } cfg || !Capabilities.Is("queries.ground")) return null;
        var rules=cfg.For(Array.IndexOf(Tiers,tier));
        if (!WarmthEnabled(cfg,rules,_serverFeatures)) return null;
        int radius=rules.Radius;
        if (!_terrainProfiles.TryGetValue(owner,out var survey) || survey.Center!=center || survey.Radius!=radius)
            _terrainProfiles[owner]=survey=new TerrainSurvey(center,radius);
        if (survey.Result!=null) return survey.Result;

        double span=Math.Min(2.5,radius*.65);
        while (budget>0 && survey.Count<survey.Heights.Length)
        {
            budget--;
            int i=survey.Count++;
            double angle=Math.Tau*i/survey.Heights.Length;
            var start=center with {X=center.X+radius*Math.Cos(angle),Y=center.Y+span,Z=center.Z+radius*Math.Sin(angle)};
            try
            {
                var result=Queries.GroundBelow(start,span*2+.05);
                if (result is {Ok:true, Hit:{Distance:>.01} hit})
                    survey.Heights[i]=AuraTerrain.EncodeHeight(hit.Position.Y-center.Y,radius);
            }
            catch (Exception e) when (e is InvalidOperationException or KilnUnavailableException or ArgumentException)
            {
                survey.Count=survey.Heights.Length;
            }
        }
        if (survey.Count==survey.Heights.Length)
            survey.Result=new AuraTerrain(radius,survey.Heights);
        return survey.Result;
    }
}
