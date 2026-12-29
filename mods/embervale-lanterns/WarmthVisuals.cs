using System.Numerics;
using Kiln;

namespace EmbervaleLanterns;

public enum DomeDensity { Off, Percent50, Percent75, Percent100, Percent150, Percent200 }

public enum DensityChoice { Off, Half, ThreeQuarters, Balanced, Extra, Double }

public sealed class WarmthVisualSettings
{
    [Comment("Display the Warmth Aura around lit, deployed lanterns that can grant you frost resistance. Visual only.")]
    public bool WarmthDome { get; set; } = true;
    [ConfigIgnore] public bool WayfarerDiagnostics { get; set; } // legacy import only
    [ConfigKey("domeOpacityPercent")]
    [Range(0,100,1), Comment("Outer shell opacity (%). The shell fades as the camera enters.")]
    public int DomeOpacity { get; set; } = 10;
    [Comment("Trace the edge of the frost-resistance area near the ground.")]
    public bool GroundPerimeter { get; set; } = true;
    [Comment("Show subtle lantern-specific accents. Lower effects quality reduces their density.")]
    public bool ParticleEffects { get; set; } = true;
    [ConfigKey("particleDensity"), Comment("Off, 50%, 75%, 100% (Balanced), 150% or 200%. Quality and overlap limits apply.")]
    public DensityChoice Density { get; set; } = DensityChoice.Balanced;
    [ConfigIgnore]
    public DomeDensity ParticleDensity { get=>(DomeDensity)Density; set=>Density=(DensityChoice)value; }
    [Comment("Expand the aura on deployment and collapse it on recall.")]
    public bool DeploymentAnimation { get; set; } = true;
    [Comment("Show shared warmth from other players' lanterns.")]
    public bool OtherPlayersDomes { get; set; } = true;
    [ConfigKey("visibilityDistanceMetres")]
    [Range(5,80,1), Comment("Maximum camera distance to a warmth source, in metres.")]
    public int VisibilityDistance { get; set; } = 40;
}

public sealed partial class EmbervaleLanternsMod
{
    private WarmthVisualSettings? WarmthOptions => _appearance?.Value.WarmthDomeAndParticles;
    // Reuse a scratch buffer across batches. Kiln copies the span when submitted.
    private WorldFace[]? _warmthFaces;
    private readonly Dictionary<EntityId,WarmthView> _warmthViews=[];
    private readonly List<EntityId> _expiredViews=[];
    private long _warmthRetry;
    private bool _warmthWarning;

    private sealed class WarmthView(WorldPosition center,int tier) : IDisposable
    {
        public readonly WorldPosition Center=center;
        public readonly int Tier=tier;
        public AuraTerrain? Terrain;
        public WorldFaceBatch? Batch;
        public readonly WarmthMotes Motes=new();
        public double Phase;
        public float Progress, Alpha, Yaw, TerrainBlend;
        public int Radius;
        public bool Closing, Dark;
        public long LastFrame, LastUpdate;

        public void Dispose()
        {
            Motes.Dispose();
            Batch?.Dispose();
            Batch=null;
        }

        public bool Advance(long now,bool animate)
        {
            float dt=LastUpdate==0 ? 0 : Math.Clamp((now-LastUpdate)/1000f,0,.15f);
            LastUpdate=now;
            TerrainBlend=Terrain==null ? 0 : Math.Min(1,TerrainBlend+dt*3);
            if (Closing)
            {
                Progress=animate ? Math.Max(0,Progress-dt*2) : 0;
                Alpha=Math.Min(Alpha,Progress*3);
            }
            else if (Dark) Alpha=Math.Max(0,Alpha-dt*3);
            else
            {
                Progress=animate ? Math.Min(1,Progress+dt) : 1;
                Alpha=animate ? Math.Min(1,Alpha+dt*5) : 1;
            }
            return !(Closing || Dark) || (Alpha>0 && Progress>0);
        }
    }

    internal static float ShellOpacity(float distance,float radius,int percent,int overlaps)
    {
        float edge=Math.Clamp((distance/radius-.90f)/.16f,0,1);
        return Math.Clamp(percent,0,100)*.01f*(.025f+.975f*edge*edge*(3-2*edge))/Math.Max(1,overlaps);
    }

    private static bool CanSeeWarmth(LanternGameplay rules,LampRules lamp,uint mask,
        WarmthVisualSettings visuals,bool own,double distanceSquared) =>
        visuals.WarmthDome && (own || (rules.SharedWarmth && visuals.OtherPlayersDomes)) &&
        WarmthEnabled(rules,lamp,mask) && distanceSquared<=visuals.VisibilityDistance*visuals.VisibilityDistance;

    private void ClearWarmthViews(bool stopMotes=true)
    {
        foreach(var view in _warmthViews.Values)
            {
                if(stopMotes) view.Dispose();
                else view.Batch?.Dispose(); // VFX ids already belong to another world.
            }
        _warmthViews.Clear();
        _expiredViews.Clear();
    }

    private static int TierIndex(ItemId id)
    {
        for(int i=0;i<Tiers.Length;i++) if(Tiers[i].Item==id) return i;
        return -1;
    }

    private void UpdateWarmthViews(DisplayEntry[] entries)
    {
        long now=Environment.TickCount64;
        if (now<_warmthRetry) return;
        if (_warmthViews.Count==0 && !Array.Exists(entries,static e=>e.Ground.HasValue && e.Lit)) return;
        try
        {
            if (WarmthOptions is not { WarmthDome:true } cfg || _gameplay?.Value is not { } rules ||
                !Ui.Available || !Render.FacesAvailable || Ui.MenuOpen ||
                Ui.Screens.Current.Kind!=ScreenKind.InGame || Client.LocalPlayer.IsNone)
            {
                ClearWarmthViews();
                return;
            }
            if (now>=_nextViewerSample || _eye==null) SampleViewer(now);
            if (_eye is not { } eye)
            {
                ClearWarmthViews();
                return;
            }
            var cameraPosition=Render.Camera is {Valid:true} live && live.Position!=default ? live.Position : eye.Position;
            var viewer=Client.LocalPlayer;
            uint mask=Volatile.Read(ref _clientField).ForPlayer(viewer);
            var quality=EffectsOptions?.Quality ?? ArcaneQuality.Low;
            _expiredViews.Clear();
            foreach(var view in _warmthViews.Values) view.Closing=true;
            foreach(var entry in entries)
            {
                int tier=TierIndex(entry.Item);
                _warmthViews.TryGetValue(entry.Player,out var view);
                if (view!=null && (view.Tier!=tier || (entry.Ground is { } next && next!=view.Center)))
                {
                    view.Dispose();
                    _warmthViews.Remove(entry.Player);
                    view=null;
                }
                if (tier<0 || entry.Ground is not { } anchor) continue;
                var lamp=rules.For(tier);
                if (!CanSeeWarmth(rules,lamp,mask,cfg,entry.Player==viewer,DistanceSquared(cameraPosition,anchor)))
                {
                    if (view!=null)
                    {
                        view.Dispose();
                        _warmthViews.Remove(entry.Player);
                    }
                    continue;
                }
                if (view==null)
                {
                    if (!entry.Lit || _warmthViews.Count>=32) continue;
                    _warmthViews.Add(entry.Player,view=new WarmthView(anchor,tier));
                }
                view.Radius=lamp.Radius;
                view.Yaw=entry.Yaw;
                view.Phase=(entry.Player.Value%97)*.31;
                if (entry.Lit) view.Terrain=entry.Terrain?.Radius==lamp.Radius ? entry.Terrain : null;
                view.Closing=false;
                view.Dark=!entry.Lit;
            }

            // Return surplus slots before newly visible views can claim their share.
            if(_warmthViews.Count>1)
                foreach(var visible in _warmthViews.Values)
                    visible.Motes.Limit(GlobalMotes/_warmthViews.Count);
            foreach(var (owner,view) in _warmthViews)
            {
                // A return to the belt animates. Missing owners and lost eligibility end immediately.
                if ((view.Closing && (!Array.Exists(entries,e=>e.Player==owner) ||
                    !CanSeeWarmth(rules,rules.For(view.Tier),mask,cfg,owner==viewer,DistanceSquared(cameraPosition,view.Center)))) ||
                    !view.Advance(now,cfg.DeploymentAnimation))
                {
                    _expiredViews.Add(owner);
                    continue;
                }
                bool moving=view.Progress<1 || view.Dark || view.Closing;
                if (now-view.LastFrame < (moving ? 32 : quality==ArcaneQuality.High ? 33 : 66)) continue;
                view.LastFrame=now;
                int overlaps=1;
                foreach(var other in _warmthViews.Values)
                {
                    if (other==view) continue;
                    int sum=view.Radius+other.Radius;
                    if (DistanceSquared(view.Center,other.Center)<sum*sum) overlaps++;
                }
                DrawWarmth(view,cfg,quality,overlaps,cameraPosition,now);
            }
            foreach(var owner in _expiredViews)
                if (_warmthViews.Remove(owner,out var stale)) stale.Dispose();
        }
        catch (Exception ex)
        {
            ClearWarmthViews();
            _warmthRetry=now+5000;
            if (!_warmthWarning) Log.Warn($"Warmth Aura visuals unavailable: {ex.Message}");
            _warmthWarning=true;
        }
    }

    private void DrawWarmth(WarmthView view,WarmthVisualSettings cfg,ArcaneQuality quality,
        int overlaps,WorldPosition eye,long now)
    {
        var center=view.Center;
        var camera=new Vector3((float)(eye.X-center.X),(float)(eye.Y-center.Y),(float)(eye.Z-center.Z));
        float distance=camera.Length();
        bool high=quality==ArcaneQuality.High && distance<24 && overlaps<=3;
        float scale=view.Progress*view.Progress*(3-2*view.Progress);
        float radius=scale*view.Radius;
        float surveyed=scale*view.TerrainBlend;
        if (radius<.02f) { view.Dispose(); return; }
        int density=distance<32 && cfg.ParticleEffects && quality!=ArcaneQuality.Off ? MoteBudget(view.Tier,high,overlaps,_warmthViews.Count,cfg.ParticleDensity) : 0;
        float rangeFade=Math.Clamp((cfg.VisibilityDistance-distance)/Math.Min(3f,cfg.VisibilityDistance*.15f),0,1);
        float opacity=rangeFade*ShellOpacity(distance,radius,cfg.DomeOpacity,overlaps)*view.Alpha;
        float time=(float)((now*.001)%(Math.PI*200));
        _warmthFaces ??= new WorldFace[WarmthGeometry.Capacity];
        int count=WarmthGeometry.Shell(_warmthFaces,view.Tier,radius,view.Terrain,surveyed,camera,opacity,high,time);
        int trim=WarmthGeometry.Trim(_warmthFaces.AsSpan(count),view.Tier,radius,view.Terrain,surveyed,
            rangeFade*view.Alpha/overlaps,time,cfg.GroundPerimeter,view.Yaw,high);
        count+=trim;
        view.Motes.Update(this,view,density,radius,scale,rangeFade*view.Alpha*
            Math.Clamp((32-distance)/4,0,1)/overlaps,now,camera);
        if (count==0) { view.Batch?.Dispose(); view.Batch=null; return; }
        var faces=_warmthFaces.AsSpan(0,count);
        if (view.Batch is not { State:WorldFaceBatchState.Live } batch)
        {
            view.Batch?.Dispose();
            view.Batch=Render.CreateFaces(faces,new WorldFaceOptions {
                Origin=center, Depth=WorldFaceDepth.TestedOrPlain, OccludedAlpha=0
            },"Embervale Lanterns · Warmth Aura");
            if (view.Batch.State!=WorldFaceBatchState.Live)
                throw new InvalidOperationException(view.Batch.Detail);
        }
        else if (batch.SetFaces(faces)!=WorldFaceBatchReason.None)
            throw new InvalidOperationException(batch.Detail);
    }
}
