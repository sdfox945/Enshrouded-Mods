using Kiln;
using Kiln.Testing;
using System.Numerics;
using Assert=Kiln.Testing.Assert;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    [KilnTest]
    public void WayfarerPartialProjection()
    {
        var lens=new WorldPosition(0,.108,0);
        var corridor=Survey(lens,0,(_,p)=>p.Z<5.9,_=>0);
        Assert.Equal(5.5f,corridor.Reach);
        Assert.Equal(3f,corridor.Beam.Middle);
        Assert.Equal(BeamStop.Ray,corridor.Beam.Stop);
        var door=Survey(lens,0,(_,p)=>p.Z<2.3,_=>0);
        Assert.Equal(2f,door.Reach);
        Assert.Equal(0f,door.Beam.Middle);
        var corner=Survey(lens,0,(_,p)=>p.Z<4 || p.X<.12,_=>0);
        Assert.Equal(3.5f,corner.Reach);
        Assert.Equal(BeamStop.Shoulder,corner.Beam.Stop);
        var ceiling=Survey(lens,0,(_,p)=>p.Y<1.12,_=>0);
        Assert.Equal(3f,ceiling.Reach);
        Assert.Equal(BeamStop.Ceiling,ceiling.Beam.Stop);
        var pit=Survey(lens,0,(_,_)=>true,p=>p.Z>3?null:0);
        Assert.Equal(3f,pit.Reach);
        var step=Survey(lens,0,(_,_)=>true,p=>p.Z>=2?.7:0);
        Assert.Equal(1.5f,step.Reach);
        Assert.Equal(BeamStop.Step,step.Beam.Stop);
        var stairs=Survey(lens,0,(_,_)=>true,p=>Math.Floor(p.Z)*.12);
        Assert.Equal(WayfarerReach,stairs.Reach);
        Assert.True(Math.Abs(stairs.Beam.EndY+.108-2.79)<.001);
        Assert.False(new BeamProfile(3,float.NaN,1,BeamStop.Clear).Valid(7));
        Assert.False(new BeamProfile(3,1,1,BeamStop.Clear).Valid(3));
        Assert.False(new WarmthVisualSettings().WayfarerDiagnostics);
    }

    [KilnTest]
    public void AuraResolutionAndFade()
    {
        var buffer=new WorldFace[WarmthGeometry.Capacity];
        for(int r=1;r<=20;r++)
        {
            var map=new byte[AuraTerrain.Samples(r)];
            for(int i=0;i<map.Length;i++) map[i]=AuraTerrain.EncodeHeight(.4*Math.Sin(i*Math.Tau/map.Length),r);
            var terrain=new AuraTerrain(r,map);
            var writer=new NetWriter();
            terrain.Encode(writer);
            var reader=new NetReader(writer.WrittenSpan);
            var received=AuraTerrain.Decode(ref reader);
            Assert.Equal(r,received.Radius);
            Assert.Equal(terrain.Height(.25f),received.Height(.25f));
            foreach(bool high in new[]{true,false})
            {
                int segments=WarmthGeometry.Segments(r,high);
                Assert.True(r*(1-Math.Cos(Math.PI/segments))<.002,$"rim tolerance radius={r}, segments={segments}");
                foreach(var eye in new[]{new Vector3(0,2*r,0),new Vector3(r*1.02f,.01f,0),new Vector3(-2*r,2,0),Vector3.Zero})
                {
                    int n=WarmthGeometry.Shell(buffer,5,r,received,1,eye,.1f,high,2);
                    if(eye==Vector3.Zero) Assert.Equal(0,n);
                    n+=WarmthGeometry.Trim(buffer.AsSpan(n),5,r,received,1,1,2,true,0,high);
                    Assert.True(n<=buffer.Length && n>=segments*5,$"face count {n} for {segments} segments");
                    for(int i=0;i<n;i++)
                        if(!float.IsFinite(buffer[i].Corner.LengthSquared()) || buffer[i].Color.A==0)
                            throw new Exception("Invalid warmth geometry");
                }
            }
            for(int tier=0;tier<8;tier++)
            for(int i=0;i<10;i++)
            for(int frame=0;frame<40;frame++)
            {
                var mote=SampleMote(tier,i,r,terrain,1,frame*.2);
                if(!(mote.Gain is >=0 and <=1.9f && mote.Size>0 && mote.Point.Length()<=r+.001))
                    throw new Exception($"Mote outside dome tier={tier} r={r} i={i} t={frame} pos={mote.Point} gain={mote.Gain}");
            }
        }
        Assert.Equal(0f,SampleMote(5,0,6,null,1,0).Gain);
        Assert.True(MoteBudget(0,true,1,1)<MoteBudget(5,true,1,1));
        Assert.True(MoteBudget(6,false,1,1)<MoteBudget(6,true,1,1));
    }

    private sealed class SimulatedFx : LanternFx
    {
        internal readonly HashSet<uint> Active=[];
        internal uint Started;
        internal bool Reject;
        internal int Stale;
        public override bool CanMove=>true;
        public override bool Playing(VfxHandle h)=>Active.Contains(h.Value);
        public override void Stop(VfxHandle h)
        {
            if(!Active.Remove(h.Value)) Stale++;
        }
        public override VfxHandle Create(VfxId effect,WorldPosition at,VfxParams args)
        {
            if(Reject) return default;
            Active.Add(++Started);
            return new VfxHandle(Started);
        }
        public override bool Move(VfxHandle h,WorldPosition at,float gain)=>Playing(h);
    }

    [KilnTest]
    public void VisualHandleChurn()
    {
        var fx=new SimulatedFx();
        var mod=new EmbervaleLanternsMod();
        var views=new DisplayEntry[12];
        var light=new LanternLightState(false);
        var motes=new WarmthMotes(fx);
        var dome=new WarmthView(new(0,0,0),6);
        var survey=Survey(new(0,.108,0),0,(_,_)=>true,_=>0);
        for(int i=0;i<views.Length;i++)
            views[i]=new DisplayEntry(new((uint)(i+1)),default,default,WayfarerItem,true,default,
                LightTuning.Normalize((LanternRange)(i%5),.25*(i+1)),new(i,0,0),Yaw:30*i,Reach:survey.Reach,Beam:survey.Beam);
        // Late join, relight, unchanged snapshots, one lost owner, all gone.
        var wire=new NetWriter();
        new GearDisplay(views).Encode(wire);
        var reader=new NetReader(wire.WrittenSpan);
        views=GearDisplay.Decode(ref reader).Entries;
        for(int step=0;step<100;step++)
        {
            Assert.True(light.IsLit(true));
            mod.UpdateLights(views,fx);
            Assert.Equal(36,fx.Active.Count);
            var started=fx.Started;
            mod.UpdateLights(views,fx);
            Assert.Equal(started,fx.Started);
            long now=5000L*step+2000;
            motes.Update(mod,dome,10,5,1,1,now);
            motes.Update(mod,dome,10,5,1,1,now+50);
            Assert.Equal(46,fx.Active.Count);
            motes.Update(mod,dome,MoteBudget(6,false,2,2),5,1,.5f,now+100);
            Assert.Equal(39,fx.Active.Count);
            motes.Dispose();
            mod.UpdateLights(views[1..],fx);
            Assert.Equal(33,fx.Active.Count);
            Assert.False(light.IsLit(false));
            mod.UpdateLights(views.Select(e=>e with {Lit=false}).ToArray(),fx);
            mod.UpdateLights([],fx);
            Assert.Equal(0,fx.Active.Count);
        }
        mod._eye=new Eye(new(0,0,60),1);
        mod.UpdateLights(views,fx);
        Assert.Equal(0,fx.Active.Count);
        mod._eye=new Eye(new(0,0,0),2);
        mod.UpdateLights(views,fx);
        Assert.Equal(36,fx.Active.Count);
        mod._eye=new Eye(new(0,0,60),3);
        mod.UpdateLights(views,fx);
        Assert.Equal(0,fx.Active.Count);
        mod._eye=null;
        fx.Reject=true;
        mod.UpdateLights(views,fx);
        mod.UpdateLights([],fx);
        Assert.Equal(0,fx.Active.Count);
        Assert.Equal(0,fx.Stale);
    }

    [KilnTest]
    public void HemisphereAndDensity()
    {
        Assert.Equal(DomeDensity.Percent100,new WarmthVisualSettings().ParticleDensity);
        Assert.Equal(0f,CameraGain(.74f));
        Assert.Equal(1f,CameraGain(2));
        Assert.True(CameraGain(1)<CameraGain(1.5f));
        int[] counts=[0,10,15,20,30,40];
        foreach(var density in Enum.GetValues<DomeDensity>())
        {
            Assert.Equal(counts[(int)density],MoteBudget(6,true,1,1,density));
            for(int visible=1;visible<=32;visible++)
            {
                int solo=MoteBudget(6,true,1,visible,density);
                Assert.True(solo*visible<=GlobalMotes && solo<=MaxMotes);
                Assert.True(MoteBudget(6,true,visible,visible,density)<=solo);
                Assert.True(MoteBudget(6,false,1,visible,density)<=solo);
            }
        }
        for(int tier=0;tier<8;tier++)
        {
            int[] bands=new int[3];
            float peak=0;
            int slots=MoteBudget(tier,true,1,1);
            for(int frame=0;frame<120;frame++)
            for(int i=0;i<slots;i++)
            {
                var m=SampleMote(tier,i,6,null,1,frame*.25,1,90);
                if(m.Point.Length()<5.91f || m.Point.Length()>6.001f || !float.IsFinite(m.Gain))
                    throw new Exception("Drift exceeded surface envelope");
                peak=Math.Max(peak,m.Point.Y);
                bands[Math.Min(2,(int)(m.Point.Y/2))]++;
            }
            Assert.True(peak>5.5f && bands[0]>bands[1] && bands[1]>bands[2] && bands[2]>slots*12);
        }
    }

    [KilnTest]
    public void LiveDensityTransitions()
    {
        var fx=new SimulatedFx();
        var mod=new EmbervaleLanternsMod();
        var views=Enumerable.Range(0,6).Select(i=>new WarmthView(new(i,0,0),6)).ToArray();
        var emitters=views.Select(_=>new WarmthMotes(fx)).ToArray();
        for(int step=0;step<120;step++)
        {
            int n=step%6+1;
            foreach(var emitter in emitters) emitter.Limit(GlobalMotes/n);
            for(int i=n;i<emitters.Length;i++) emitters[i].Dispose();
            foreach(var density in Enum.GetValues<DomeDensity>())
            {
                int slots=MoteBudget(6,true,1,n,density);
                for(int i=0;i<n;i++)
                    emitters[i].Update(mod,views[i],slots,5,1,1,step*10000L+100);
                Assert.Equal(n*slots,fx.Active.Count);
            }
        }
        foreach(var emitter in emitters) emitter.Dispose();
        emitters[0].Update(mod,views[0],40,.5f,1,1,10000000,Vector3.Zero);
        Assert.Equal(0,fx.Active.Count);
        Assert.Equal(0,fx.Stale);
    }

    [KilnTest]
    public void ExtendedProjectionEnvelope()
    {
        var lens=new WorldPosition(0,.108,0);
        int queries=0;
        var full=Survey(lens,0,(_,_)=>{ queries++; return true; },_=>{ queries++; return 0; });
        Assert.Equal(12f,full.Reach);
        Assert.Equal(4.5f,full.Beam.Middle);
        Assert.True(queries<=90);
        Assert.True(Math.Abs(full.Beam.MiddleY+.108-1.05)<.001);
        for(int i=0;i<120;i++)
        {
            double wall=.21+i*.1;
            var trace=Survey(lens,0,(_,p)=>p.Z<wall,_=>0);
            Assert.True(trace.Reach<wall && trace.Beam.Valid(trace.Reach));
            if(wall>1.7) Assert.True(trace.Reach>wall-.71);
        }
        var slope=Survey(lens,0,(_,_)=>true,p=>-.12*p.Z);
        Assert.Equal(12f,slope.Reach);
        Assert.True(Math.Abs(slope.Beam.EndY+.108+.09)<.001);
        var overhang=Survey(lens,0,(a,p)=>!(a.Z>9 && p.Y>1.36),_=>0);
        Assert.Equal(9f,overhang.Reach);
        Assert.Equal(BeamStop.Ceiling,overhang.Beam.Stop);
        var tight=Survey(lens,0,(_,p)=>!(p.Z>10 && p.X>.10),_=>0);
        Assert.Equal(10f,tight.Reach);
        Assert.Equal(BeamStop.Shoulder,tight.Beam.Stop);
        Assert.False(new BeamProfile(5,1,1,BeamStop.Clear).Valid(12));
    }
}
