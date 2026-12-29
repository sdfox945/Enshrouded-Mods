namespace EmbervaleLanterns;

internal enum BodyFit:byte { Combined, Base, Female }

internal readonly record struct FitResult(HipPose Pose,int HousingGap,int ClipGap,int SwingGap,int Cost);

// Centimetre stations in the pelvis frame. Build one private right-side
// distance field on wardrobe change, never on a render worker.
internal sealed class FitSurface
{
    private readonly byte[] _cells=new byte[HipCatalog.Plane];
    private static readonly int[] Back=[-40,-30,-50,-20,-10,0,10,-60,20,30,-70,40];
    private static readonly int[] Height=[90,80,100,70,110,120];
    private static readonly int[] Neighbors=[1,-1,44,-44];
    private static readonly int[] Drops=[70,60,80,50,40,30,20,10];
    private static readonly int[] Rolls=[0,5,10];
    private static readonly int[] Reach=Drops.Select(h=>(int)Math.Floor(Math.Sqrt(96*96-h*h))).ToArray();

    internal FitSurface(Outfit gear,BodyFit body)
    {
        Add(0,body);
        if(gear.Chest!=0) Add(gear.Chest,body);
        if(gear.Legs!=0) Add(gear.Legs,body);
    }

    private void Add(uint item,BodyFit body)
    {
        if(!HipCatalog.Lookup.TryGetValue(item,out int index))
        {
            // Unknown piece: bound only the hip band, keeping known protrusions.
            for(int i=0;i<_cells.Length;i++) _cells[i]=Math.Max(_cells[i],(byte)111);
            return;
        }
        int start=index*HipCatalog.Stride;
        for(int i=0;i<_cells.Length;i++)
        {
            byte x=HipCatalog.Data[start+i],y=HipCatalog.Data[start+HipCatalog.Plane+i];
            byte skin=body==BodyFit.Base?x:body==BodyFit.Female?y:Math.Max(x,y);
            _cells[i]=Math.Max(_cells[i],skin);
        }
    }

    private static int Cell(int y,int z) => (y+24)*44+23+z;
    private int Required(int index,int center)
    {
        int x=0;
        var mask=HipCatalog.Probes[index];
        for(int j=0;j<mask.Length;j+=3)
        {
            int slot=center+44*(mask[j]-64)+mask[j+1]-64;
            if((uint)slot<_cells.Length)
                x=Math.Max(x,2*_cells[slot]+64-mask[j+2]);
        }
        return x;
    }

    internal FitResult Solve(int lamp,Adjustment adjustment)
    {
        var tune=adjustment.Safe;
        int best=int.MaxValue,armX=0,armY=0;
        FitResult result=default;
        foreach(int h in Height)
        foreach(int back in Back)
        {
            int y=h+tune.Up*10,z=back+tune.Forward*10;
            // Wire Z is relative to -50 mm. Reject out-of-range candidates
            // before sampling so the preview, host and every viewer agree.
            if(z is < -170 or > 70) continue;
            int station=Cell(y/10,z/10);
            int deviation=Math.Abs(h-90)+Math.Abs(back+40)/2+Math.Max(0,-50-back)*2+Math.Max(0,back)*2;
            if(deviation>=best) continue;
            foreach(int roll in Rolls)
            {
                int tilt=roll+tune.Roll;
                int idx=lamp*20+2*((15+tilt+2)/5);
                int rest=Required(idx,station);
                int moving=Required(idx+1,station);
                int min=Math.Max(rest+3,Math.Min(moving+1,rest+6));
                int baseCost=deviation+roll*2+Math.Max(0,moving-rest-2);
                if(baseCost>=best) continue;
                for(int j=0;j<Drops.Length;j++)
                {
                    int clipY=y+Drops[j];
                    if(clipY>255) continue;
                    int cell=Cell((clipY+5)/10,z/10);
                    int skin=2*_cells[cell];
                    if(skin==0) continue;
                    // Avoid balancing the button on an abrupt buckle or hem edge.
                    int roughness=0;
                    foreach(int step in Neighbors)
                    {
                        int other=cell+step;
                        if((uint)other<_cells.Length && _cells[other]!=0)
                            roughness=Math.Max(roughness,Math.Abs(2*_cells[other]-skin));
                    }
                    // Place the 7 mm radius button 4 mm into the surface.
                    // Keep a minimum lateral offset to leave room for the eye.
                    int x=Math.Max(min,skin+6);
                    int excess=Math.Max(0,x-skin-3-Reach[j]);
                    int cost=baseCost+Math.Max(0,roughness-6)*2+excess*8+(x-rest-3)*2+Math.Abs(clipY-140)/3+
                        Math.Abs(Drops[j]-70)/3+Math.Max(0,x-220)/3+Math.Max(0,x-250)+Math.Max(0,x-260);
                    if(cost>=best) continue;
                    best=cost;
                    int actual=Math.Clamp(x+tune.Out*10,117,437);
                    int swing=Math.Clamp(100-Math.Max(0,moving-actual+2)*9,25,100);
                    armX=Math.Clamp(actual-skin-3,-Math.Min(14,Reach[j]),Reach[j]);
                    armY=Drops[j];
                    var pose=new HipPose((short)(actual-237),(short)(y-90),(short)(z+50),
                        (short)tilt,0,(byte)swing);
                    result=new(pose,actual-rest,actual-armX-7-skin,actual-moving,cost);
                }
            }
        }
        if(best==int.MaxValue)
            return new(tune.On(default),0,0,0,-1);
        // Closed-form two-link inverse kinematics. Both pieces are rigid.
        double axis=Math.Atan2(armY,armX);
        double bend=Math.Acos(Math.Clamp(Math.Sqrt(armX*armX+armY*armY)/96,0,1));
        int lower=(int)Math.Round((axis+bend)*180/Math.PI);
        int upper=(int)Math.Round((axis-bend)*180/Math.PI);
        return result with {Pose=result.Pose with {LinkDegrees=(byte)Math.Clamp(lower,0,175),
            UpperDegrees=(short)Math.Clamp(upper,-90,90)}};
    }
}
