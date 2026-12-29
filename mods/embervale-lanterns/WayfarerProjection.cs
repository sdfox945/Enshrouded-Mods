using Kiln;
using System.Numerics;

namespace EmbervaleLanterns;

internal enum BeamStop : byte { Unknown, Clear, Lens, Floor, Step, Ray, Shoulder, Ceiling, Query }

internal readonly record struct BeamProfile(float Middle,float MiddleY,float EndY,BeamStop Stop)
{
    internal bool Valid(float reach) => float.IsFinite(Middle) && Middle>=0 && Middle<=EmbervaleLanternsMod.Bridge &&
        (Middle==0 || Middle+1.5f<=reach) && float.IsFinite(MiddleY) && Math.Abs(MiddleY)<=6 &&
        float.IsFinite(EndY) && Math.Abs(EndY)<=6 && Enum.IsDefined(Stop);
}

public sealed partial class EmbervaleLanternsMod
{
    internal static ItemId WayfarerItem => Tiers[6].Item;
    internal const float WayfarerReach=12f;
    internal const float Bridge=4.5f;
    private const float LocalRise=.19f;

    // Offsets start at the actual lens. Both remote elevations are relative
    // to it, so stepped floors don't move the source into a stair riser.
    private static WorldPosition Along(WorldPosition lens,Vector3 forward,float distance,float rise) =>
        lens with { X=lens.X+forward.X*distance, Y=lens.Y+rise, Z=lens.Z+forward.Z*distance };

    private static (float Reach,BeamProfile Beam) Survey(WorldPosition lens,float yaw,
        Func<WorldPosition,WorldPosition,bool> clear, Func<WorldPosition,double?> floor)
    {
        var forward=Vector3.Transform(Vector3.UnitZ,Heading(yaw));
        var side=new Vector3(forward.Z,0,-forward.X);
        if(!clear(lens,lens with {Y=lens.Y+LocalRise+.06}))
            return (0,new(0,0,0,BeamStop.Lens));
        const int stations=(int)(WayfarerReach*2);
        Span<float> rises=stackalloc float[stations+1];
        double ground=lens.Y-.108;
        var stop=BeamStop.Clear;
        int last=0;

        bool Shoulders(WorldPosition target) =>
            clear(lens,Along(target,side,.18f,0)) && clear(lens,Along(target,side,-.18f,0));

        // Half-metre floor, headroom and direct centre checks throughout.
        // A shoulder ray spans the entire route, so only test it at 1.5 m
        // checkpoints and at any provisional endpoint between checkpoints.
        for(int station=1;station<=stations;station++)
        {
            float d=station*.5f;
            var axis=Along(lens,forward,d,0);
            if(floor(axis with { Y=ground+.65 }) is not double y || !double.IsFinite(y))
            { stop=BeamStop.Floor; break; }
            if(Math.Abs(y-ground)>.42 || Math.Abs(y-lens.Y)>4.5)
            { stop=BeamStop.Step; break; }
            float height=d<=3 ? .30f+.20f*d : d<=Bridge ? .90f+.10f*(d-3) : 1.05f+.04f*(d-Bridge);
            float rise=(float)(y-lens.Y)+height;
            var target=axis with {Y=lens.Y+rise};
            // Collinear overshoot checks the actual centre as well as the wall margin.
            if(!clear(lens,Along(target,forward,.17f,rise*.17f/d))) { stop=BeamStop.Ray; break; }
            if(!clear(axis with {Y=y+.08},target with {Y=target.Y+.20}))
            { stop=BeamStop.Ceiling; break; }
            if(station%3==0 && !Shoulders(target)) { stop=BeamStop.Shoulder; break; }
            ground=y;
            rises[station]=rise;
            last=station;
        }
        while(last>=2 && last%3!=0 && !Shoulders(Along(lens,forward,last*.5f,rises[last])))
        {
            stop=BeamStop.Shoulder;
            last--;
        }
        if(last<2) return (0,new(0,0,0,stop));
        // Keep the short-corridor bridge when the longer spacing won't fit.
        int mid=last>=12 ? (int)(Bridge*2) : last>=9 ? 6 : 0;
        return (last*.5f,new(mid*.5f,mid==0?0:rises[mid],rises[last],stop));
    }

    private (float Yaw,float Reach,BeamProfile Beam) AimAtPlacement(EntityId owner,WorldPosition ground,LanternTier tier)
    {
        float yaw=0;
        try
        {
            if(!World.Available || World.Transform(owner) is not { } actor ||
               !double.IsFinite(actor.YawDegrees)) return default;
            yaw=(float)((actor.YawDegrees%360+360)%360);
            if(Capabilities.Is("queries.voxel_ray") && Capabilities.Is("queries.ground"))
            {
                var lens=GroundGlowPosition(ground,tier,yaw);
                if(!ClearPath(lens with {X=ground.X,Z=ground.Z},lens))
                    return (yaw,0,new(0,0,0,BeamStop.Lens));
                var sample=Survey(lens,yaw,ClearPath,from=>
                    Queries.GroundBelow(from,1.2) is {Ok:true,Hit:{Distance:>.001} hit} ? hit.Position.Y : null);
                return (yaw,sample.Reach,sample.Beam);
            }
        }
        catch(Exception e) { WarnField(e); }
        return (yaw,0,new(0,0,0,BeamStop.Query));
    }
}
