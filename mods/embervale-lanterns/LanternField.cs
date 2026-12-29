using Kiln;

namespace EmbervaleLanterns;

internal enum FieldCue : byte { Recall, Generated, Collected }
internal readonly record struct OrbView(EntityId Owner, uint Token, Restoration Kind, WorldPosition At);

internal readonly record struct PausedView(EntityId Player,uint Mask);
internal sealed record FieldDisplay(uint Features, OrbView[] Orbs, PausedView[]? Paused=null) : INetMessage<FieldDisplay>
{
    public static readonly FieldDisplay Empty = new(0, []);
    public uint ForPlayer(EntityId id) => Features & ~(Paused==null ? 0u : Array.Find(Paused,p=>p.Player==id).Mask);
    public void Encode(NetWriter w)
    {
        w.UInt32(Features).UInt16(checked((ushort)Orbs.Length));
        foreach (var o in Orbs) w.Entity(o.Owner).UInt32(o.Token).Byte((byte)o.Kind).Position(o.At);
        w.UInt16(checked((ushort)(Paused?.Length??0)));
        if (Paused!=null) foreach(var p in Paused) w.Entity(p.Player).UInt32(p.Mask);
    }

    public static FieldDisplay Decode(ref NetReader r)
    {
        uint mask=r.UInt32();
        int n=r.UInt16();
        if (n>256) throw new NetFormatException("Too many lantern orbs");
        var orbs=new OrbView[n];
        for(int i=0;i<n;i++)
        {
            var o=new OrbView(r.Entity(), r.UInt32(), (Restoration)r.Byte(), r.Position3());
            if (o.Owner.IsNone || !Enum.IsDefined(o.Kind) || o.Kind==Restoration.None ||
                !double.IsFinite(o.At.X) || !double.IsFinite(o.At.Y) || !double.IsFinite(o.At.Z))
                throw new NetFormatException("Invalid orb");
            orbs[i]=o;
        }
        int count=r.UInt16();
        if(count>256) throw new NetFormatException("Too many modifier exceptions");
        var paused=new PausedView[count];
        for(int i=0;i<count;i++) paused[i]=new PausedView(r.Entity(),r.UInt32());
        return new(mask,orbs,paused);
    }
}
internal readonly record struct FieldFlash(FieldCue Cue, byte Tier, WorldPosition At, Restoration Kind) : INetMessage<FieldFlash>
{
    public void Encode(NetWriter w) => w.Byte((byte)Cue).Byte(Tier).Position(At).Byte((byte)Kind);
    public static FieldFlash Decode(ref NetReader r)
    {
        var f=new FieldFlash((FieldCue)r.Byte(),r.Byte(),r.Position3(),(Restoration)r.Byte());
        if (!Enum.IsDefined(f.Cue) || f.Tier>7 || !Enum.IsDefined(f.Kind)) throw new NetFormatException("Invalid lantern effect");
        return f;
    }
}

internal readonly record struct LanternHint(string Text) : INetMessage<LanternHint>
{
    public void Encode(NetWriter w) => w.String(Text);
    public static LanternHint Decode(ref NetReader r) => new(r.String(256));
}

public sealed record OrbCooldown(long UntilUnix);

public sealed partial class EmbervaleLanternsMod
{
    private sealed class OrbSource(int tier, LampRules rules, long next)
    {
        public readonly int Tier=tier;
        public readonly LampRules Rules=rules;
        public long Next=next, Expires;
        public bool InGrace;
        public bool Redeployed;
        public OrbView? Orb;
    }

    private readonly Dictionary<EntityId,OrbSource> _orbSources=[];
    private readonly Dictionary<EntityId,ShroudClaim> _shroudClaims=[];
    private readonly HashSet<Restoration> _failedResources=[];
    private readonly HashSet<EntityId> _missingWarmth=[];
    private const uint AllWarmth = WarmRegistration | (1023u << 12);
    private static readonly Restoration[] OrbTypes=[Restoration.Vitality,Restoration.Endurance,Restoration.Arcane];
    private readonly Dictionary<EntityId, WorldPosition> _positions=[];
    private readonly Dictionary<EntityId, WorldPosition> _previousPositions=[];
    private readonly Dictionary<EntityId,long> _cooldowns=[];
    private uint _orbToken;
    private int _terrainCursor;
    private FieldDisplay _lastField=FieldDisplay.Empty, _clientField=FieldDisplay.Empty;
    private bool NativeClient => (Volatile.Read(ref _clientField).Features & NativeSlot)!=0;
    private bool _fieldWarning, _queryWarning;

    private static GameAttribute Resource(Restoration kind) => kind switch
    {
        Restoration.Vitality => GameAttribute.Health,
        Restoration.Endurance => GameAttribute.Stamina,
        Restoration.Arcane => GameAttribute.Mana,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static int RestoreAmount(int current,int max,int percent)
    {
        if (current<0 || current>=max || percent<=0) return 0;
        return (int)Math.Min(max-current,Math.Max(1L,((long)max*Math.Min(percent,100)+50)/100));
    }

    private bool Collect(EntityId player, OrbView orb, int percent)
    {
        var resource=Resource(orb.Kind);
        try
        {
            if (Attributes.Get(player,resource) is not { Max: int max } before) return false;
            int delta=RestoreAmount(before.Current,max,percent);
            if (delta==0) return false;
            // Synchronous on the authoritative tick. No yield between read, award and retirement.
            if (Attributes.TryAdd(player,resource,delta,out var after) && after.Current>before.Current)
                return true;
            return false;
        }
        catch(Exception ex)
        {
            if (_failedResources.Add(orb.Kind))
                Log.Warn($"{orb.Kind} orbs disabled for this world: {ex.Message}");
            return false;
        }
    }

    private bool NeedsOrb(EntityId player,Restoration kind)
    {
        if (_failedResources.Contains(kind)) return false;
        try
        {
            return Attributes.Get(player,Resource(kind)) is {Max:int max} bar && bar.Current<max &&
                   Attributes.Get(player,GameAttribute.Health) is { Current:>0 };
        }
        catch(Exception ex)
        {
            if (_failedResources.Add(kind)) Log.Warn($"{kind} reads unavailable: {ex.Message}");
            return false;
        }
    }

    private static bool ClearPath(WorldPosition from, WorldPosition to) =>
        DistanceSquared(from,to)<.000001 || Queries.RaycastVoxels(from,to) is { Ok:true, Hit:null };

    private static WorldPosition? OrbSite(WorldPosition ground, double angle)
    {
        var top=ground with { X=ground.X+Math.Cos(angle)*1.45, Y=ground.Y+.7, Z=ground.Z+Math.Sin(angle)*1.45 };
        if (Queries.GroundBelow(top,1.3) is not { Ok:true, Hit:{ Distance: > .01 } hit } ||
            Math.Abs(hit.Position.Y-ground.Y)>.4) return null;
        var center=hit.Position with { Y=hit.Position.Y+.5 };
        if (!ClearPath(ground with { Y=ground.Y+.5 },center) ||
            !ClearPath(center,center with { Y=center.Y+1.3 })) return null;
        return center;
    }

    // Check the swept horizontal path between adjacent samples so a sprint
    // cannot skip an orb. Never sweep through a teleport or between floors.
    internal static bool Crosses(WorldPosition feet,WorldPosition? previous,WorldPosition orb)
    {
        double dx=0,dz=0,dy=0;
        if (previous is { } start && DistanceSquared(start,feet)<=16)
        {
            dx=start.X-feet.X; dz=start.Z-feet.Z; dy=start.Y-feet.Y;
        }
        double x=orb.X-feet.X,z=orb.Z-feet.Z;
        double t=Math.Clamp((x*dx+z*dz)/Math.Max(1e-8,dx*dx+dz*dz),0,1);
        x-=t*dx; z-=t*dz;
        return x*x+z*z<=.72*.72 && Math.Abs(orb.Y-feet.Y-.5-t*dy)<=.72;
    }

    private readonly record struct WarmSource(int Points,int Tier,EntityId Owner);
    private static WarmSource SelectWarmth(WarmSource prior,WarmSource next,bool stack)
    {
        if (stack) return new(CombineHeat(prior.Points,next.Points,true),-1,default);
        // Prefer the same tier on ties regardless of iteration order. Multiple
        // copies of the same tier select the same status even across owners.
        if (next.Points!=prior.Points) return next.Points>prior.Points?next:prior;
        if (next.Tier!=prior.Tier) return next.Tier<prior.Tier?next:prior;
        return next.Owner.Value<prior.Owner.Value?next:prior;
    }

    private Guid WarmKey(WarmSource source)
    {
        if (source.Tier>=0 && Verified(NamedHeat+source.Tier,source.Points) is var named && named!=Guid.Empty)
            return named;
        return Verified(Heat,source.Points);
    }

    // Display entries are emitted only for living owners with trusted equipment.
    private static bool PassiveEligible(int tier,uint features) =>
        tier is >=3 and <=7 && (features & (1u<<tier))!=0;

    private static int CombineHeat(int prior,int amount,bool stack) =>
        stack ? Math.Min(10,prior+amount) : Math.Max(prior,amount);

    private static bool AutoReturn(LanternGameplay config, GearPreferences preferences,
        WorldPosition feet, WorldPosition anchor) => config.AutoRecall && !preferences.LeaveDeployed &&
        DistanceSquared(feet,anchor)>Math.Pow(Math.Clamp(config.RecallMetres,10,200),2);

    private void CheckRecall(EntityId player, PlacedLantern placed, GearPreferences preferences)
    {
        if (_gameplay is null || !_preferences.ContainsKey(player) ||
            World.Position(player) is not { } feet || !AutoReturn(_gameplay.Value,preferences,feet,placed.Surface.Anchor))
            return;
        Recall(player, distanceRecall: true);
        if (_gameplay.Value.RecallNotification)
            Hint(player,"Lantern automatically recalled to your belt.");
    }

    private void Hint(EntityId player,string text)
    {
        try
        {
            if (Client.IsHosting && player==Client.LocalPlayer) Client.Post(()=>Hud.Toast(text));
            else _channel?.SendTo(player,new LanternHint(text));
        }
        catch (Exception ex) { WarnField(ex); }
    }

    private void Pulse(WorldPosition position, FieldCue cue, EntityId owner, Restoration kind=Restoration.None, int tier=-1)
    {
        if (_channel is null) return;
        if (tier<0)
        {
            var prior=Array.Find(_lastBroadcast,e=>e.Player==owner);
            tier=Array.FindIndex(Tiers,t=>t.Item==prior.Item);
        }
        var flash=new FieldFlash(cue,(byte)Math.Clamp(tier,0,7),position,kind);
        try
        {
            if (Client.IsHosting) Client.Post(()=>ShowFlash(flash));
            _channel.SendNear(position,40,flash);
        }
        catch(Exception ex) { WarnField(ex); }
    }

    private static bool OrbEnabled(LanternGameplay cfg,LampRules rules,int tier,uint features) =>
        tier is >=3 and <=7 && cfg.Bonuses && cfg.Orbs && (features & ResourceBit(rules.Orb))!=0;

    private static bool OrbEligible(LanternGameplay cfg,LampRules rules,int tier,DisplayEntry entry,uint features) =>
        entry.Ground.HasValue && OrbEnabled(cfg,rules,tier,features);

    private void EndDeployment(EntityId owner, bool distanceRecall, long now)
    {
        if (!_orbSources.TryGetValue(owner, out var source)) return;
        if (!distanceRecall || !source.Orb.HasValue || now >= source.Expires)
        {
            _orbSources.Remove(owner);
            _shroudClaims.Remove(owner);
            return;
        }

        // Keep the same token and position. Crossing the boundary again cannot extend this grace.
        if (!source.InGrace) source.Expires = now + 30_000;
        source.InGrace = true;
        source.Redeployed = false;
    }

    private bool KeepGraceOrb(EntityId player, int tier, LampRules rules, long now, bool deployed)
    {
        if (!_orbSources.TryGetValue(player, out var source) || !source.InGrace ||
            source.Tier != tier || source.Rules.Orb != rules.Orb || !source.Orb.HasValue || now >= source.Expires)
            return false;

        if (deployed && !source.Redeployed)
        {
            source.Redeployed = true;
            source.Next = Math.Max(source.Next, now + rules.Interval * 1000L);
        }
        return true;
    }

    private void ResetField(bool unload=false)
    {
        EndStatuses(unload);
        _orbSources.Clear(); _positions.Clear(); _previousPositions.Clear();
        _shroudClaims.Clear();
        _missingWarmth.Clear();
        _cooldowns.Clear(); _lastField=FieldDisplay.Empty;
        _fieldWarning=_queryWarning=false;
    }

    // Every new eligible deployment waits a full interval, including reconnects
    // and restarts. Also honour a slower previous lamp's outstanding deadline.
    private static long GenerationDeadline(long now,int seconds,long previous,long savedWait) =>
        Math.Max(Math.Max(now+seconds*1000L,previous),now+Math.Clamp(savedWait,0,300000));

    private long FirstGeneration(EntityId owner,long now,int seconds)
    {
        var previous=_cooldowns.GetValueOrDefault(owner);
        long wait=0;
        try
        {
            if (Saves.Available && CharacterData.KeyOf(owner) is { IsNone:false } key &&
                CharacterData.TryGet<OrbCooldown>(key,"orb-next",out var record))
            {
                wait=record.UntilUnix-DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            }
        }
        catch(Exception ex) { WarnField(ex); }
        return GenerationDeadline(now,seconds,previous,wait);
    }

    private void RecordGeneration(EntityId owner,long next,long now)
    {
        _cooldowns[owner]=next;
        try
        {
            if (Saves.Available && CharacterData.KeyOf(owner) is { IsNone:false } key)
                CharacterData.Set(key,"orb-next",new OrbCooldown(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+next-now));
        }
        catch(Exception ex) { WarnField(ex); }
    }

    private void WarnField(Exception ex)
    {
        if (!_fieldWarning) Log.Warn($"Lantern gameplay degraded: {ex.Message}");
        _fieldWarning=true;
    }

    private void UpdateField(DisplayEntry[] entries,bool force, bool prepareShroudClaims)
    {
        if (_gameplay is null) return;
        long now=Environment.TickCount64;
        var config=_gameplay.Value;
        try { ProbeStatuses(now); }
        catch(Exception ex)
        {
            _buffService=false;
            _registered.Clear();
            _buffReason="Buff lookup unavailable";
            _probeAt=now+8000;
            WarnField(ex);
        }
        NotifyBuffFailure(now);
        var features=CurrentFeatures(config);
        bool hasSources=_orbSources.Count>0 || entries.Any(e=>e.Ground.HasValue);
        _positions.Clear();
        if (hasSources && config.Bonuses && (config.Orbs || config.Warmth))
            foreach (var p in Players.All)
                if (p.InGame && !IsDead(p.Entity) && World.Position(p.Entity) is { } feet)
                    _positions[p.Entity]=feet;

        TrackSessions();
        var heat=new Dictionary<EntityId,WarmSource>();
        var keep=new HashSet<EntityId>();
        var valid=new HashSet<EntityId>();
        foreach (var entry in entries)
        {
            int i=Array.FindIndex(Tiers,t=>t.Item==entry.Item);
            if (i<0) continue;
            var player=entry.Player;
            var rules=config.For(i);
            valid.Add(player);
            var passive=PassiveEligible(i,features) ? Verified(i,rules.Passive) : Guid.Empty;
            Reconcile(player,Math.Max(i,3),passive,now);
            bool deployed=entry.Ground.HasValue && _placed.ContainsKey(player);
            if (deployed && entry.Lit && WarmthEnabled(config,rules,features))
            {
                var anchor=entry.Ground!.Value;
                foreach(var (target,pos) in _positions)
                {
                    if ((!config.SharedWarmth && target!=player) ||
                        DistanceSquared(pos,anchor)>rules.Radius*rules.Radius) continue;
                    heat[target]=SelectWarmth(heat.GetValueOrDefault(target),new(rules.Frost,i,player),config.StackWarmth);
                }
            }
            if (OrbEnabled(config,rules,i,features) && KeepGraceOrb(player,i,rules,now,deployed))
            {
                keep.Add(player);
                continue;
            }
            if (!deployed || !OrbEligible(config,rules,i,entry,features)) continue;
            keep.Add(player);
            if (!_orbSources.TryGetValue(player,out var source) || source.Tier!=i || source.Rules!=rules)
                _orbSources[player]=new OrbSource(i,rules,FirstGeneration(player,now,rules.Interval));
            else if (source.InGrace)
            {
                source.Orb=null;
                source.InGrace=false;
                if (!source.Redeployed) source.Next=FirstGeneration(player,now,rules.Interval);
                source.Redeployed=false;
            }
        }
        foreach (var player in _orbSources.Keys.Where(p=>!keep.Contains(p)).ToArray())
        {
            _orbSources.Remove(player);
            _shroudClaims.Remove(player);
        }
        foreach (var pair in _grants.Keys.ToArray())
        {
            if (pair.Role==0 ? !heat.ContainsKey(pair.Player) : !valid.Contains(pair.Player))
            {
                if (Players.Find(pair.Player) is not { InGame:true }) _grants.Remove(pair);
                else Reconcile(pair.Player,pair.Role==0 ? Heat : 3,Guid.Empty,now);
            }
        }
        _missingWarmth.Clear();
        foreach (var (target,source) in heat)
        {
            var key = WarmKey(source);
            // A combined strength can be unavailable even when its individual
            // sources registered. Suppress the cue until this recipient can benefit.
            if (key == Guid.Empty) _missingWarmth.Add(target);
            Reconcile(target,Heat,key,now);
        }
        foreach (var key in _cooldowns.Where(kv=>kv.Value<=now).Select(kv=>kv.Key).ToArray()) _cooldowns.Remove(key);

        if (_orbSources.Count>0)
        {
            try { UpdateOrbs(now,config,prepareShroudClaims); }
            catch(Exception ex)
            {
                _orbSources.Clear();
                _shroudClaims.Clear();
                _queryWarning=true;
                WarnField(ex);
            }
        }
        _previousPositions.Clear();
        foreach(var pair in _positions) _previousPositions[pair.Key]=pair.Value;
        PublishField(CurrentFeatures(config),force);
    }

    private PausedView[] ModifierExceptions()
    {
        if (_paused.Count==0 && _missingWarmth.Count==0) return [];
        var flags=new Dictionary<EntityId,uint>();
        foreach (var player in _missingWarmth) flags[player]=AllWarmth;
        foreach (var (player,kind) in _paused)
            flags[player]=flags.GetValueOrDefault(player) | (kind==Heat ? AllWarmth : 1u<<kind);
        return flags.Select(p=>new PausedView(p.Key,p.Value)).ToArray();
    }

    private void PublishField(uint features, bool force)
    {
        _serverFeatures=features;
        var orbs=_orbSources.Values.Where(s=>s.Orb.HasValue && (features & ResourceBit(s.Rules.Orb))!=0)
            .Select(s=>s.Orb!.Value).ToArray();
        PausedView[] paused = ModifierExceptions();
        if (!force && _lastField.Features==features && _lastField.Orbs.AsSpan().SequenceEqual(orbs) &&
            _lastField.Paused.AsSpan().SequenceEqual(paused)) return;
        _lastField=new FieldDisplay(features,orbs,paused);
        if (Client.IsHosting) Volatile.Write(ref _clientField,_lastField);
        _channel?.SendToAll(_lastField);
    }

    private static bool CanCollect(bool shared,EntityId owner,EntityId player) => shared || player==owner;

    private void UpdateOrbs(long now,LanternGameplay cfg,bool prepareShroudClaims=false)
    {
        bool generated=false;
        int rays=8;
        foreach (var (owner,source) in _orbSources)
        {
            if (source.Orb is { } orb)
            {
                if (now>=source.Expires || _failedResources.Contains(orb.Kind))
                {
                    source.Orb=null;
                    continue;
                }
                if (orb.Kind==Restoration.ShroudTime && !prepareShroudClaims) continue;
                foreach(var (player,feet) in _positions)
                {
                    if (!CanCollect(cfg.SharedOrbs,owner,player)) continue;
                    WorldPosition? from=_previousPositions.TryGetValue(player,out var p)?p:null;
                    if (rays<=0 || !Crosses(feet,from,orb.At)) continue;
                    if (orb.Kind==Restoration.ShroudTime)
                    {
                        if (!TryPrepareShroudClaim(orb,player,feet,from,ref rays)) continue;
                        break;
                    }
                    if (!NeedsOrb(player,orb.Kind)) continue;
                    rays--;
                    if (!ClearPath(feet with {Y=feet.Y+.5},orb.At)) continue;
                    if (!Collect(player,orb,source.Rules.Percent)) continue;
                    source.Orb=null;
                    Pulse(orb.At,FieldCue.Collected,owner,orb.Kind,source.Tier);
                    Hint(player,$"{orb.Kind} orb collected.");
                    break;
                }
            }
            else if (!generated && !source.InGrace && now>=source.Next && _placed.TryGetValue(owner,out var placed))
            {
                generated=true; // one site attempt across the entire server per update
                var at=OrbSite(placed.Surface.Base, (++_terrainCursor%720)*2.39996322973);
                if (!at.HasValue) { source.Next=now+2500; continue; }
                source.Orb=new OrbView(owner,++_orbToken,source.Rules.Orb,at.Value);
                source.Next=now+source.Rules.Interval*1000L;
                source.Expires=now+cfg.OrbLifetime*1000L;
                RecordGeneration(owner,source.Next,now);
                Pulse(at.Value,FieldCue.Generated,owner,source.Rules.Orb,source.Tier);
            }
        }
    }
}
