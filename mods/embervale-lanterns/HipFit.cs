using Kiln;
using System.Numerics;

namespace EmbervaleLanterns;

// Millimetres from the original 237/90/-50 mm attachment. Roll is degrees
// relative to the approved neutral outward angle, before the existing sway.
internal readonly record struct HipPose(short X,short Y,short Z,short Roll,byte LinkDegrees=105,byte Swing=100,short UpperDegrees=24)
{
    public static HipPose Limit(int x,int y,int z,int angle) =>
        new((short)Math.Clamp(x,-120,200),(short)Math.Clamp(y,-120,130),
            (short)Math.Clamp(z,-120,120),(short)Math.Clamp(angle,-15,15));
    public Vector3 Translation => new(X*.001f,Y*.001f,Z*.001f);
    public Quaternion Tilt => Quaternion.CreateFromAxisAngle(Vector3.UnitZ,Roll*MathF.PI/180);
    public Quaternion LinkRotation => Quaternion.CreateFromAxisAngle(Vector3.UnitZ,-LinkDegrees*MathF.PI/180);
    public Quaternion UpperRotation => Quaternion.CreateFromAxisAngle(Vector3.UnitZ,-UpperDegrees*MathF.PI/180);
    public Vector3 Elbow => Translation+Vector3.Transform(new Vector3(-.048f,0,0),LinkRotation);
    public Vector3 Button => Elbow+Vector3.Transform(new Vector3(-.048f,0,0),UpperRotation);
    public void Write(NetWriter w) => w.Int16(X).Int16(Y).Int16(Z).Int16(Roll).Byte(LinkDegrees).Byte(Swing).Int16(UpperDegrees);
    public static HipPose Read(ref NetReader r) => new(
        (short)Math.Clamp((int)r.Int16(),-120,200),(short)Math.Clamp((int)r.Int16(),-120,130),
        (short)Math.Clamp((int)r.Int16(),-120,120),(short)Math.Clamp((int)r.Int16(),-15,25),
        (byte)Math.Min(175,(int)r.Byte()),(byte)Math.Min(100,(int)r.Byte()),
        (short)Math.Clamp((int)r.Int16(),-90,90));
}

internal readonly record struct Outfit(uint Chest,uint Legs)
{
    internal static Outfit Visible(ItemId chest,ItemId chestStyle,ItemId legs,ItemId legStyle) =>
        new((chestStyle.IsNone ? chest : chestStyle).Value,(legStyle.IsNone ? legs : legStyle).Value);

    internal bool Known => HipCatalog.Lookup.ContainsKey(Chest) && HipCatalog.Lookup.ContainsKey(Legs);
    internal HipPose Fit(int lamp) => new FitSurface(this,BodyFit.Combined).Solve(lamp,default).Pose;
}
