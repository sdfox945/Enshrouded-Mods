using System.Numerics;
using Kiln;

namespace EmbervaleLanterns;

// All vertices are in metres relative to the server's adjusted ground anchor.
// A thin band of brighter, grazing faces reads as a rim without tinting the scene.
internal static class WarmthGeometry
{
    private static readonly Color[] Tints =
    [
        new(233,179,119), new(255,139,70), new(255,240,213), new(255,189,76),
        new(102,215,255), new(255,155,68), new(255,232,191), new(175,139,255)
    ];

    private static Color Tint(int tier,float opacity) =>
        Tints[tier] with { A=(byte)Math.Clamp(MathF.Round(opacity*255),0,255) };

    internal static Vector3 RimPoint(float turn,float radius,AuraTerrain? terrain,float progress)
    {
        float y=(terrain?.Height(turn) ?? 0)*progress;
        float horizontal=MathF.Sqrt(MathF.Max(0,radius*radius-y*y));
        float angle=MathF.Tau*turn;
        return new Vector3(MathF.Cos(angle)*horizontal,y,MathF.Sin(angle)*horizontal);
    }

    internal static Color Palette(int tier) => Tints[tier];
    // Upper bound at 20 m: 384 * (5 contour + 7 rim strips).
    internal const int Capacity = 384*12;
    internal static int Segments(float radius,bool high) =>
        Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(radius)*(high?10:7))*8,high?192:128,high?384:288);

    // Construct only the optical limb. Every tangent point P satisfies
    // dot(P,eye) = radius squared. No latitude tiles or polar seam.
    internal static int Shell(WorldFace[] faces,int tier,float radius,AuraTerrain? terrain,
        float progress,Vector3 camera,float opacity,bool high,float time=0)
    {
        float distance=camera.Length();
        if (opacity<=0 || radius<.02f || distance<=radius) return 0;
        var axis=camera/distance;
        var u=Vector3.Normalize(Vector3.Cross(axis,Math.Abs(axis.Y)>.98f?Vector3.UnitZ:Vector3.UnitY));
        var v=Vector3.Cross(axis,u);
        float ratio=radius/distance;
        var origin=axis*(radius*ratio);
        float circle=radius*MathF.Sqrt(1-ratio*ratio);
        float fade=Math.Clamp((distance-radius)/(.14f*radius),0,1);
        float width=Math.Min(circle*.14f,Math.Clamp(radius*.026f,.055f,.32f));
        int segments=Segments(radius,high), count=0;
        var previous=origin+circle*u;
        for(int i=1;i<=segments;i++)
        {
            float a=MathF.Tau*i/segments;
            var next=origin+circle*(u*MathF.Cos(a)+v*MathF.Sin(a));
            var middle=(previous+next)*.5f;
            var edge=next-previous;
            previous=next;
            float angle=MathF.Atan2(middle.Z,middle.X);
            float floor=(terrain?.Height(angle/MathF.Tau)??0)*progress;
            float foot=Math.Clamp((middle.Y-floor+width)/(2*width),0,1);
            float energy=.88f+.12f*MathF.Sin(middle.Y*2+3*angle-time*.83f);
            float gain=opacity*foot*energy*fade;
            if(gain<.002f) continue;
            var outward=(middle-origin)/circle;
            // Broad inward feather with a narrow, drifting crest.
            Band(faces,ref count,middle,edge,outward,width*1.7f,.12f*gain,tier,-.64f*width);
            Band(faces,ref count,middle,edge,outward,width,.22f*gain,tier,-.38f*width);
            Band(faces,ref count,middle,edge,outward,width*.52f,.34f*gain,tier,-.17f*width);
            if(high) Band(faces,ref count,middle,edge,outward,width*.24f,.44f*gain,tier,-.065f*width);
            Band(faces,ref count,middle,edge,outward,width*.085f,.68f*gain,tier);
        }
        return count;
    }

    private static void Band(Span<WorldFace> faces,ref int count,Vector3 middle,Vector3 edge,
        Vector3 across,float width,float opacity,int tier,float shift=0)
    {
        var tint=Tint(tier,opacity);
        if(tint.A!=0)
            faces[count++]=new WorldFace(middle-edge*.5f+across*(shift-width*.5f),edge,across*width,tint);
    }

    internal static int Trim(Span<WorldFace> faces,int tier,float radius,AuraTerrain? terrain,float progress,
        float alpha,float time,bool perimeter,float yaw,bool high)
    {
        if(!perimeter || alpha<=0 || radius<.02f) return 0;
        int segments=Segments(radius,high),count=0;
        float pulse=tier==5 ? .8f+.2f*MathF.Sin(time*2.1f) : 1;
        float width=Math.Min(.21f,radius*.12f);
        float clearance=Math.Min(1,radius/.35f);
        float heading=yaw*MathF.PI/180;
        var previous=RimPoint(0,radius,terrain,progress);
        for(int i=1;i<=segments;i++)
        {
            float t=i/(float)segments;
            float a=MathF.Tau*(i-.5f)/segments;
            var next=RimPoint(t,radius,terrain,progress);
            var radial=new Vector3(MathF.Cos(a),0,MathF.Sin(a));
            var edge=next-previous;
            var middle=(previous+next)*.5f+Vector3.UnitY*(.065f*clearance);
            previous=next;
            float flow=.76f+.14f*MathF.Sin(5*a-time*1.25f)+.1f*MathF.Sin(11*a+time*.74f);
            if(tier==6) flow*=1+.38f*MathF.Pow(Math.Max(0,MathF.Sin(a+heading)),6);
            float gain=alpha*pulse*flow;
            Band(faces,ref count,middle,edge,radial,width*1.65f,.036f*gain,tier);
            if(high) Band(faces,ref count,middle,edge,radial,width,.069f*gain,tier);
            Band(faces,ref count,middle,edge,radial,width*.51f,.115f*gain,tier);
            Band(faces,ref count,middle,edge,radial,width*.245f,.18f*gain,tier);
            Band(faces,ref count,middle,edge,radial,width*.09f,.31f*gain,tier);
            // Above the grass roots at grazing angles, with a fading upper lip.
            Band(faces,ref count,middle,edge,Vector3.UnitY,.10f*clearance,.09f*gain,tier,.026f*clearance);
            if(high) Band(faces,ref count,middle,edge,Vector3.UnitY,.20f*clearance,.042f*gain,tier,.074f*clearance);
        }
        return count;
    }
}
