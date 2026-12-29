using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    private sealed class OrbEmitter(OrbView orb)
    {
        public readonly OrbView Orb=orb;
        public VfxHandle Symbol, Motes;
        public long Retry;
        public int Strength;
        public void Stop()
        {
            if (Vfx.Available)
            {
                if (!Symbol.IsNone) Vfx.Stop(Symbol,immediate:true);
                if (!Motes.IsNone) Vfx.Stop(Motes,immediate:true);
            }
            Symbol=Motes=default;
        }
    }
    private readonly Dictionary<EntityId,OrbEmitter> _orbViews=[];
    private bool _orbViewFault;
    private static string Hue(Restoration r)=>r switch
    {
        Restoration.Vitality=>"vitality",Restoration.Arcane=>"arcane",
        Restoration.ShroudTime=>"shroud-time",_=>"endurance"
    };
    private void ClearOrbViews(bool stop)
    {
        if (stop && Client.InGame && _clientSession==Client.ClientWorldSession)
            foreach(var view in _orbViews.Values) view.Stop();
        _orbViews.Clear();
        _orbViewFault=false;
    }

    private void ShowFlash(FieldFlash f)
    {
        if (Client.InGame) SampleViewer(Environment.TickCount64);
        if (!Client.InGame || !Vfx.Available || EffectsOptions is null ||
            EffectsOptions is not { Quality:not ArcaneQuality.Off, Animate:true, IntensityPercent:>0 } c ||
            !ArcaneMotion.VisibleToViewer(_eye?.Position,f.At,c.DistanceMetres,false,false)) return;
        var name=f.Cue==FieldCue.Collected ? "take-"+Hue(f.Kind) : "return-"+Tiers[f.Tier].GlowName;
        var at=f.Cue==FieldCue.Recall?f.At with {Y=f.At.Y+.12}:f.At;
        try
        {
            Vfx.PlayAt(VfxId.Named(ModId,name),at,parameters:new VfxParams()
                .Set("brightness",c.IntensityPercent/100f).Set("count",c.Quality==ArcaneQuality.High?1:.5f));
        }
        catch (KilnUnavailableException) { }
    }

    private void UpdateOrbViews()
    {
        if (_orbViewFault || EffectsOptions is null || _clientStep%2!=0) return;
        var orbs=Volatile.Read(ref _clientField).Orbs;
        if (orbs.Length==0 && _orbViews.Count==0) return;
        try
        {
            long now=Environment.TickCount64;
            SampleViewer(now);
            var c=EffectsOptions;
            bool motion=c.Animate && c.Quality!=ArcaneQuality.Off;
            foreach(var pair in _orbViews.ToArray())
            {
                if (Array.IndexOf(orbs,pair.Value.Orb)>=0) continue;
                pair.Value.Stop();
                _orbViews.Remove(pair.Key);
            }
            if(!Vfx.Available) return;
            foreach(var orb in orbs)
            {
                _orbViews.TryGetValue(orb.Owner,out var fx);
                // Keep the gameplay glyph visible at collection range even on Off.
                if(!ArcaneMotion.VisibleToViewer(_eye?.Position,orb.At,Math.Max(10,c.DistanceMetres),fx!=null,true))
                {
                    if(fx!=null){fx.Stop();_orbViews.Remove(orb.Owner);}
                    continue;
                }
                if(fx==null) _orbViews[orb.Owner]=fx=new OrbEmitter(orb);
                int amount=motion ? Math.Clamp(c.IntensityPercent,0,100)*(c.Quality==ArcaneQuality.High?2:1) : 0;
                if(fx.Strength!=amount)
                {
                    if(!fx.Motes.IsNone) Vfx.Stop(fx.Motes,immediate:true);
                    fx.Motes=default;
                    fx.Retry=0;
                    fx.Strength=amount;
                }
                double bob=motion ? .036*Math.Sin(now*.0028+orb.Token) : 0;
                var pos=orb.At with {Y=orb.At.Y+bob};
                if(now>=fx.Retry)
                {
                    fx.Retry=now+1250;
                    if(fx.Symbol.IsNone || !Vfx.IsPlaying(fx.Symbol))
                        fx.Symbol=Vfx.PlayAt(VfxId.Named(ModId,"orb-"+Hue(orb.Kind)),pos,lifetime:Vfx.UntilStopped);
                    if(amount>0 && (fx.Motes.IsNone || !Vfx.IsPlaying(fx.Motes)))
                        fx.Motes=Vfx.PlayAt(VfxId.Named(ModId,"motes-"+Hue(orb.Kind)),pos,
                            parameters:new VfxParams().Set("count",amount/200f).Set("brightness",c.IntensityPercent/100f),
                            lifetime:Vfx.UntilStopped);
                }
                if(Vfx.MoveAvailable && motion)
                {
                    if(!fx.Symbol.IsNone) Vfx.Move(fx.Symbol,pos);
                    if(!fx.Motes.IsNone) Vfx.Move(fx.Motes,pos);
                }
            }
        }
        catch(Exception e) when(e is KilnUnavailableException or ArgumentException or InvalidOperationException)
        {
            ClearOrbViews(true); _orbViewFault=true;
            Log.Warn($"Orb visuals unavailable for this session: {e.Message}");
        }
    }
}
