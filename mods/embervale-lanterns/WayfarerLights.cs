using Kiln;
using System.Numerics;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    private readonly record struct LightPoint(WorldPosition Position,float Weight);

    private static int Projection(DisplayEntry entry,Span<LightPoint> points)
    {
        var lens=GroundGlowPosition(entry.Ground!.Value,Tiers[6],entry.Yaw);
        var forward=Vector3.Transform(Vector3.UnitZ,Heading(entry.Yaw));
        var beam=entry.Beam;
        float local=beam.Stop is BeamStop.Lens or BeamStop.Unknown or BeamStop.Query ? 0 : LocalRise;
        int count=0;
        points[count++]=new(Along(lens,forward,0,local),entry.Reach==0 ? 1 : .52f);
        if(beam.Middle>0)
            points[count++]=new(Along(lens,forward,beam.Middle,beam.MiddleY),beam.Middle>=Bridge ? 1.12f : .86f);
        if(entry.Reach>0)
            points[count++]=new(Along(lens,forward,entry.Reach,beam.EndY),
                entry.Reach<=7.5f ? .55f+1.45f*entry.Reach/7.5f : 2f+.1f*(entry.Reach-7.5f)/4.5f);
        return count;
    }

    // Each slot retries independently. A refused distal lamp cannot restart
    // the near lamp. No transform writes on stationary frames.
    private sealed class LightGroup(DisplayEntry entry,LanternFx fx)
    {
        public readonly DisplayEntry Entry=entry;
        private readonly VfxHandle[] _handles=new VfxHandle[3];
        private readonly long[] _retry=new long[3];
        public VfxHandle Handle => _handles[0];
        private int _reported=-1;

        public void Stop()
        {
            for(int i=0;i<_handles.Length;i++)
            {
                var h=_handles[i];
                _handles[i]=default;
                if(!h.IsNone) fx.Stop(h);
            }
        }

        public void Refresh(EmbervaleLanternsMod mod,bool diagnostics)
        {
            long now=Environment.TickCount64;
            var tier=Tiers[TierIndex(Entry.Item)];
            bool project=Entry.Ground.HasValue && Entry.Item==WayfarerItem;
            Span<LightPoint> points=stackalloc LightPoint[3];
            int count=project?Projection(Entry,points):1;
            if(!project && Entry.Ground is { } basePoint)
                points[0]=new(GroundGlowPosition(basePoint,tier,Entry.Yaw),1);
            int mask=0;
            for(int i=0;i<count;i++)
            {
                var h=_handles[i];
                if(!h.IsNone && fx.Playing(h)) { mask|=1<<i; continue; }
                if(now<_retry[i]) continue;
                _retry[i]=now+1600;
                var effect=Entry.Light.Effect(tier.Glow,tier.GlowName);
                if(tier.GlowName=="camp-glow" && !Entry.Ground.HasValue)
                    effect=Entry.Light.Effect(VfxId.Named(ModId,"camp-worn"),"camp-worn");
                var parameters=new VfxParams().Set("brightness",Entry.Light.Brightness*(project?points[i].Weight:1));
                _handles[i]=Entry.Ground.HasValue
                    ? fx.Create(effect,points[i].Position,parameters)
                    : Vfx.PlayOn(effect,Entry.Player,Slot.Pelvis,new Offset(GlowOffset(tier,Entry.Fit)),
                        parameters:parameters);
                if(!_handles[i].IsNone && fx.Playing(_handles[i])) mask|=1<<i;
            }
            if(!diagnostics) { _reported=-1; return; }
            if(!project || mask==_reported) return;
            _reported=mask;
            int radius=Entry.Light.Range switch
            {
                LanternRange.Shortest=>11,LanternRange.Shorter=>13,LanternRange.Longer=>17,LanternRange.Longest=>19,_=>15
            };
            float liveThrow=(mask & (1<<(count-1)))!=0 ? Entry.Reach : (mask&2)!=0 ? Entry.Beam.Middle : 0;
            mod.Log.Info($"Wayfarer activeThrow={liveThrow}m yaw={Entry.Yaw:F1} requested={WayfarerReach}m cleared={Entry.Reach}m stop={Entry.Beam.Stop} active={BitOperations.PopCount((uint)mask)}/{count} radius={radius}m setting={Entry.Light.Brightness:F2}x");
            for(int i=0;i<count;i++)
            {
                var p=points[i];
                mod.Log.Info($"Wayfarer source {i} forward={(i==0?0:i==count-1?Entry.Reach:Entry.Beam.Middle):F2}m heightFromAnchor={p.Position.Y-Entry.Ground!.Value.Y:F2}m radius={radius}m live={(mask&(1<<i))!=0} xyz=({p.Position.X:F2},{p.Position.Y:F2},{p.Position.Z:F2}) brightness={2.1f*Entry.Light.Brightness*p.Weight:F3}");
            }
        }
    }

    private readonly List<EntityId> _expiredLights=[];
    private void UpdateLights(DisplayEntry[] entries,LanternFx? simulator=null)
    {
        _expiredLights.Clear();
        var camera=_eye?.Position;
        // Cull only remote projection well beyond even the largest light radius.
        // Other tiers and every worn light follow existing visibility rules.
        bool InRange(DisplayEntry e,bool visible) =>
            e.Item!=WayfarerItem || e.Ground is not { } ground || camera is not { } eye ||
            DistanceSquared(ground,eye)<=(visible ? 48*48 : 45*45);
        foreach(var (owner,group) in _lights)
        {
            bool keep=false;
            foreach(var e in entries)
                if(e.Player==owner && e.Lit && InRange(e,true) && SameLight(group.Entry,e)) { keep=true; break; }
            if(!keep) _expiredLights.Add(owner);
        }
        foreach(var id in _expiredLights)
            if(_lights.Remove(id,out var old)) old.Stop();
        foreach(var e in entries)
        {
            if(!e.Lit || TierIndex(e.Item)<0) continue;
            if(!_lights.TryGetValue(e.Player,out var group))
            {
                if(!InRange(e,false)) continue;
                _lights.Add(e.Player,group=new LightGroup(e,simulator??LanternFx.Live));
            }
            group.Refresh(this,_diagnosticConfig?.Value.AdvancedDiagnostics.WayfarerDiagnostics==true);
        }
    }
}
