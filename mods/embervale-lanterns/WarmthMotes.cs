using Kiln;
using System.Numerics;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    internal readonly record struct Mote(Vector3 Point,float Size,float Gain);

    internal const int GlobalMotes=48;
    private const int MaxMotes=40;
    internal static int MoteBudget(int tier,bool high,int overlaps,int visible,DomeDensity density=DomeDensity.Percent100)
    {
        int percent=density switch {
            DomeDensity.Off=>0,DomeDensity.Percent50=>50,DomeDensity.Percent75=>75,
            DomeDensity.Percent150=>150,DomeDensity.Percent200=>200,_=>100
        };
        int slots=tier<3 ? high?10:3 : high?20:6;
        return Math.Min(GlobalMotes/Math.Max(1,visible),((slots*percent+50)/100)/Math.Max(1,overlaps));
    }

    // Height is uniform in surface area on a sphere. Interleave the bands so
    // even sparse views retain high points, then jitter within each band.
    private static float Noise(uint key)
    {
        unchecked
        {
            key^=key>>16;
            key*=0x7feb352d;
            key^=key>>15;
            key*=0x846ca68b;
            return (key^(key>>16))*(1f/4294967296f);
        }
    }

    internal static Mote SampleMote(int tier,int i,float radius,AuraTerrain? terrain,float progress,
        double seconds,float terrainBlend=1,float yaw=0)
    {
        uint id=(uint)(i+1);
        float seed=Noise(id*73);
        double phase=seconds*(.115+.092*seed+(tier==1?.046:0))+i*.371+(i==0?0:Noise(id)*.16);
        double cycle=Math.Floor(phase);
        float life=(float)(phase-cycle);
        uint k=unchecked((uint)cycle*1013+id*439);
        float random=Noise(k);
        float angle=Noise(k+1)*MathF.Tau;
        float wave=life*MathF.PI;
        // A short dark interval around rollover hides emitter relocation.
        float fade=MathF.Sin(Math.Clamp((life-.046f)/.908f,0,1)*MathF.PI);
        float turn=(float)((i*.61803398875+cycle*.381966+.19*random)%1);
        float size=.82f+.54f*Noise(id*17);
        float gain=.80f+.26f*Noise(k+4);
        if(Noise(k+3)>.91f) gain*=1+.54f*fade*fade;
        float drift=MathF.Sin(angle+wave*1.34f);
        float movement=.043f*drift;
        if(tier!=6) turn+=.013f*MathF.Cos(angle+wave);
        switch(tier)
        {
            case 0:
                gain*=.62f*Math.Max(0,MathF.Sin((float)(seconds%(10*Math.PI))*1.8f+i));
                break;
            case 1: movement=.23f*(life-.5f); break;
            case 2: movement*=.54f; break;
            case 3:
                movement=.20f*(life-.5f)+.018f*drift;
                gain*=.87f+.13f*MathF.Sin((float)(seconds%Math.Tau)*2+turn*MathF.Tau);
                break;
            case 4: turn+=.032f*MathF.Sin(angle+wave*2); movement=.07f*drift+.09f*(life-.5f); size*=1.16f; break;
            case 5: turn+=(i%2==0?1:-1)*life*.075f; gain*=.93f+.16f*MathF.Cos(angle+wave*3); break;
            case 6:
                // Heading(0) is +Z, while turn zero is +X.
                float delta=.25f-yaw/360-turn;
                delta-=MathF.Floor(delta+.5f);
                turn+=delta*.42f*(life-.5f)+.005f*drift;
                break;
            case 7: turn+=(i%2==0?1:-1)*life*(.15f+seed*.08f); movement=.057f*drift; break;
        }
        int band=(i%10) switch { 1 or 4 or 8=>1, 2 or 6=>2, _=>0 };
        float home=(band+.06f+.88f*Noise(k+2))/3;
        float h=home+movement*Math.Min(1,7*Math.Min(home,1-home));
        float floor=(terrain?.Height(turn)??0)*progress*terrainBlend;
        float y=floor+(radius-floor)*h;
        float width=MathF.Sqrt(Math.Max(0,radius*radius-y*y));
        float a=turn*MathF.Tau;
        // Oscillate around a shallow inset, never outside the gameplay radius.
        float inset=Math.Min(.03f,.08f/Math.Max(radius,.01f))*(.5f+.5f*MathF.Sin(angle+wave*2.3f));
        var point=new Vector3(width*MathF.Cos(a),y,width*MathF.Sin(a))*(1-inset);
        return new(point,size,gain*fade*fade);
    }

    internal static float CameraGain(float distance)
    {
        float t=Math.Clamp((distance-.75f)/1.1f,0,1);
        return t*t*(3-2*t);
    }

    private sealed class WarmthMotes : IDisposable
    {
        private readonly LanternFx _fx;
        public WarmthMotes(LanternFx? fx=null) => _fx=fx??LanternFx.Live;
        private readonly VfxHandle[] _slots=new VfxHandle[MaxMotes];
        private readonly long[] _retry=new long[MaxMotes];
        private static readonly VfxId Id=VfxId.Named(ModId,"warmth-mote");
        private bool _failed;
        private void Stop(int i)
        {
            var handle=_slots[i];
            _slots[i]=default;
            _retry[i]=0;
            if(!handle.IsNone) _fx.Stop(handle);
        }
        private int _used;
        public void Dispose() => Limit(0);
        public void Limit(int limit)
        {
            while(_used>limit) Stop(--_used);
        }
        public void Update(EmbervaleLanternsMod mod,WarmthView view,int budget,float radius,float progress,float gain,long now,Vector3? camera=null)
        {
            if(_failed) return;
            try
            {
                if(budget==0 || !_fx.CanMove) { Dispose(); return; }
                Limit(budget);
                _used=budget;
                for(int i=0;i<budget;i++)
                {
                    var m=SampleMote(view.Tier,i,radius,view.Terrain,progress,now*.001+view.Phase,view.TerrainBlend,view.Yaw);
                    var p=view.Center;
                    var pos=p with {X=p.X+m.Point.X,Y=p.Y+m.Point.Y,Z=p.Z+m.Point.Z};
                    var h=_slots[i];
                    float energy=m.Gain*gain;
                    if(camera is { } eye)
                    {
                        float near=CameraGain(Vector3.Distance(eye,m.Point));
                        if(near<=0) { Stop(i); continue; }
                        energy*=near;
                    }
                    if(h.IsNone || !_fx.Playing(h))
                    {
                        if(now<_retry[i]) continue;
                        _retry[i]=now+1800;
                        var color=view.Tier==7 && i%2==1 ? new Color(119,158,255) : WarmthGeometry.Palette(view.Tier);
                        var args=new VfxParams().Set("color",color)
                            .Set("brightness",energy).Set("size",m.Size);
                        h=_fx.Create(Id,pos,args);
                        if(h.IsRemote) { _fx.Stop(h); continue; }
                        _slots[i]=h;
                    }
                    else if(!_fx.Move(h,pos,energy)) Stop(i);
                }
            }
            catch(Exception e)
            {
                _failed=true;
                Dispose();
                mod.Log.Warn($"Warmth motes unavailable: {e.Message}");
            }
        }
    }
}
