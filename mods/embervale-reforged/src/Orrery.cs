using System.Numerics;
using Kiln;
using Ecs = Kiln.Ecs;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace EmbervaleReforged;

public sealed partial class EmbervaleReforgedMod
{
    private static readonly Dictionary<Guid,int> StationTypes = Enumerable.Range(1,Crucibles.LastTier)
        .ToDictionary(Crucibles.PropId);
    private static readonly HashSet<uint> StationItems = Enumerable.Range(1,Crucibles.LastTier).Select(Crucibles.Icon).ToHashSet();
    private int _auditIndex;
    private static readonly Guid[] StationGuids = StationTypes.Keys.ToArray();
    private static readonly Guid[] Models =
    [
        new("ca2e4c75-2bb7-5be9-ac3f-9a4ea655aa37"), new("eb9fb02b-fdcb-551e-a3ad-2ddf95790d48"),
        new("82f54023-bba9-5c88-bbc3-8ba2c4f59d12"), new("ea5eeab4-36e1-5f14-81ef-971a3e175134"),
        new("ff0cdc0a-4238-52db-ab89-8f4c9b2ebf99"),
        new("183d3340-04b1-556a-b30b-d67196f5e55f"), // heart-1
        new("68bdf57d-ce1a-5e75-908b-e8a577d2e417"), // heart-2
        new("93ee9fef-e84e-5e8d-bb56-2920c7c1aef7"), // heart-3
        new("1cb69d67-6ac2-52a8-9ade-6e1c80767108"), // heart-4
        new("a15c4678-6a88-5d40-93c1-4fb6db2438da"), // heart-5
        new("2d3aa378-b67f-5b4e-b486-426f73e84830"), // heart-6
        new("beda424d-2c5e-5b92-b6df-632cefc1c799"), // heart-7
        new("cb8bfa34-e476-540c-978a-95b236f86dce"), // heart-8
        new("085644ab-b671-5f2a-91f4-ee0e797e9d49"), // heart-9
        new("4681b0f1-f8fb-58c1-8f3a-65158375c744"), // moon-8
        new("118828d2-74c4-582a-9e77-371a3bfb48a7"), // moon-9
        new("7747bb80-2e60-58c7-b67b-83371d174d63"), // Orrery_asc_heart
        new("afdd6d3b-58cf-529f-aa33-64d7aa3814cd"), // Orrery_asc_sol
        new("99a78a3a-5e24-5595-80f5-838915c57eb3"), // Orrery_asc_luna
        new("268fafb2-9b9a-5ba7-b324-a1c3d27344c7"), // Orrery_asc_dawn
        new("b684f262-35c7-50d6-a856-c8429b49e62d"), // Orrery_asc_blue
        new("7c166edd-2451-5da4-84c3-c658be78a2ba"), // Orrery_asc_teal
        new("17e652fe-a75d-5896-8779-4fd0adc16417"), // Orrery_asc_amber
        new("00e0c755-6825-59ca-8c60-6313839630c7"), // Orrery_asc_violet
        new("ed83cd3c-3429-5e2e-b505-b6b85b675536"), // Orrery_asc_drive
        new("650f6d17-0dbd-519f-8a8a-453abf828a66"), // Orrery_asc_pulse
    ];
    private sealed record Pose(uint Id, int Tier, int Slot, double X, double Y, double Z, float Heading, double Phase);
    private sealed record Atlas(Pose[] Actors);
    private sealed record OrreryGroup(int Tier, EntityRef Station, WorldPosition At, Quaternion Rotation, EntityRef[] Children, Pose[] Poses);
    private readonly Dictionary<EntityId, OrreryGroup> _orreries = [];
    private readonly Dictionary<EntityId, long> _pendingOrreries = [];
    private readonly List<EntityRef> _retiredOrreryParts = [];
    private Dictionary<EntityId, Pose> _poses = [];
    private NetChannel? _orreryChannel;
    private IDisposable? _entityWatch, _joinWatch, _leaveWatch;
    private ProgramWrap? _renderTransform, _teleportTransform;
    private Atlas _atlas = new([]);
    private string? _orreryWorld;
    private long _auditAt, _pollAt, _bindAt, _poseLogAt, _samples;
    private bool _clientMotion, _atlasDirty;

    private void StartOrrery()
    {
        if (!Network.Available || !Client.Available) return;
        _orreryChannel = Network.Channel(ModId + ":celestium", "3", required: false, maxMessageBytes: 1024 * 1024)
            .RegisterJson<Atlas>((atlas, _) => AcceptOrrery(atlas), NetDirection.ToClient);
        _orreryChannel.Ready += SendOrrery;
        Context.Tick.Pre += ReconcileOrreries;
        if (Gameplay.Available && Gameplay.EntityEventsAvailable && Client.IsDedicatedServer)
            RegisterOrreryEvents();
        if (!Client.IsClient || Client.IsDedicatedServer) return;
        _clientMotion = true;
        Client.Tick += BindOrrery;
        Network.Disconnected += ForgetOrrery;
    }

    private void SendOrrery(NetPeer peer)
    {
        if (!peer.IsServer) _orreryChannel?.SendTo(peer, _atlas);
    }

    private void ForgetOrrery(NetPeer peer) => ClearOrreryRender();

    private void ClearOrreryRender()
    {
        Volatile.Write(ref _poses, []);
        _renderTransform?.Dispose();
        _teleportTransform?.Dispose();
        _renderTransform = _teleportTransform = null;
        _bindAt = 0;
    }

    private void StopOrrery()
    {
        Context.Tick.Pre -= ReconcileOrreries;
        if (_clientMotion)
        {
            Client.Tick -= BindOrrery;
            Network.Disconnected -= ForgetOrrery;
        }
        ClearOrreryRender();
        ResetOrreryWorld();
        _joinWatch?.Dispose();
        _leaveWatch?.Dispose();
        _entityWatch?.Dispose();
        if (_orreryChannel is not null)
        {
            _orreryChannel.Ready -= SendOrrery;
            _orreryChannel.Dispose();
            _orreryChannel = null;
        }
    }

    private void ResetOrreryWorld()
    {
        foreach (var group in _orreries.Values) _retiredOrreryParts.AddRange(group.Children);
        ReapOrreryParts();
        _orreries.Clear();
        _pendingOrreries.Clear();
        _atlasDirty = true;
        _orreryWorld = null;
        _auditAt = 0;
        ClearOrreryRender();
        PublishOrrery();
    }

    private void OnCrucibleLoaded(EntityJoinLevelEvent change)
    {
        if (StationTypes.ContainsKey(change.Template.GetValueOrDefault()))
            QueueCrucible(change.Entity);
    }

    private void OnCrucibleUnloaded(EntityLeaveLevelEvent change)
    {
        if (!StationTypes.ContainsKey(change.Template.GetValueOrDefault()) && !_orreries.ContainsKey(change.Entity)) return;
        if (_orreries.Remove(change.Entity, out var group))
        {
            _retiredOrreryParts.AddRange(group.Children);
            _atlasDirty = true;
        }
        _pendingOrreries.Remove(change.Entity);
    }

    [Subscribe]
    private void OnCrucibleBuilt(BuildEvent change)
    {
        if (!change.IsPlacement || !StationItems.Contains(change.ItemId)) return;
        if (change.Target.IsNone) _auditAt = 0;
        else QueueCrucible(change.Target);
    }

    private void QueueCrucible(EntityId station) =>
        _pendingOrreries.TryAdd(station, Environment.TickCount64 + 50);

    private void RegisterOrreryEvents()
    {
        if (_entityWatch is not null) return;
        try
        {
            _entityWatch = Gameplay.WatchEntities(EntityCategories.Default | EntityCategories.Other);
            _joinWatch = Events.On<EntityJoinLevelEvent>(OnCrucibleLoaded);
            _leaveWatch = Events.On<EntityLeaveLevelEvent>(OnCrucibleUnloaded);
        }
        catch (KilnUnavailableException error)
        {
            Log.Warn($"Celestium lifecycle events unavailable. {error.Message}");
        }
    }

    private void ReapOrreryParts()
    {
        if (_retiredOrreryParts.Count == 0 || !Capabilities.Is("spawn.destroy")) return;
        for (int i = _retiredOrreryParts.Count - 1; i >= 0; i--)
        {
            var part = _retiredOrreryParts[i];
            if (!part.IsAlive || Spawn.DestroyIfAlive(part))
                _retiredOrreryParts.RemoveAt(i);
        }
    }

    private OrreryGroup? CreateOrrery(PlacedProp prop, int tier)
    {
        var parent = EntityRef.Of(prop.Entity);
        var parts = CelestiumMotion.ForTier(tier);
        if (!parent.IsAlive) return null;
        var children = new List<EntityRef>(parts.Length);
        var poses = new List<Pose>(parts.Length);
        double phase = (prop.Position.X * 1.123 + prop.Position.Z * .618) % 13;
        var front = Vector3.Transform(Vector3.UnitZ, prop.Rotation);
        float heading = MathF.Atan2(front.X, front.Z);
        for (int i = 0; i < parts.Length; i++)
        {
            var design = parts[i];
            var offset = Vector3.Transform(new Vector3(design.X, design.Height, 0), prop.Rotation);
            var anchor = new WorldPosition(prop.Position.X + offset.X, prop.Position.Y + offset.Y, prop.Position.Z + offset.Z);
            var result = Spawn.TryEntity(Models[design.Mesh], anchor, heading * 180 / MathF.PI,
                new SpawnOptions { Tag = ModId + ":celestium", Flags = SpawnFlags.Transient });
            if (!result.Ok)
            {
                _retiredOrreryParts.AddRange(children);
                Log.Warn($"Celestium visual part {i} could not spawn. {result.Reason}");
                return null;
            }
            children.Add(result.Entity);
            poses.Add(new(result.Entity.Id.Value, tier, i, anchor.X, anchor.Y, anchor.Z, heading, phase));
        }
        return new(tier, parent, prop.Position, prop.Rotation, [..children], [..poses]);
    }

    private void ReconcileOrreries(in TickInfo tick)
    {
        if (!Client.IsDedicatedServer && !Client.IsHosting) return;
        long now = Environment.TickCount64;
        if (now < _pollAt) return;
        _pollAt = now + 500;
        if (!Capabilities.Is("kiln.saves") || !Saves.WorldDataReady || Saves.WorldId is not { Length: > 0 } world ||
            !Build.Available || !Capabilities.Is("spawn.world") || !Capabilities.Is("spawn.destroy")) return;

        if (_orreryWorld != world)
        {
            if (_orreryWorld is not null) ResetOrreryWorld();
            _orreryWorld = world;
            _auditAt = 0;
        }

        // Entity events and build notifications cover ordinary changes. The staggered
        // audit finds already-loaded stations after hot load, and recovers a missed notice.
        if (now >= _auditAt && Capabilities.Is("spawn.entities"))
        {
            _auditAt = now + 1000;
            if (Gameplay.Available && Gameplay.EntityEventsAvailable) RegisterOrreryEvents();
            var template=StationGuids[_auditIndex];
            _auditIndex=(_auditIndex+1)%StationGuids.Length;
            foreach (var id in Spawn.Find(template, max: 4096))
                if (!_orreries.ContainsKey(id)) _pendingOrreries.TryAdd(id, now);
        }

        if (_orreries.Count > 0)
        foreach (var (id, group) in _orreries.ToArray())
        {
            var placed = group.Station.IsAlive ? Build.Prop(id) : null;
            if (placed is { } prop && StationTypes.GetValueOrDefault(prop.Template) == group.Tier &&
                prop.Position == group.At && prop.Rotation == group.Rotation &&
                group.Children.All(child => child.IsAlive)) continue;
            _orreries.Remove(id);
            _retiredOrreryParts.AddRange(group.Children);
            if (placed is { } moved && StationTypes.ContainsKey(moved.Template)) _pendingOrreries[id] = now + 3000;
            _atlasDirty = true;
        }

        ReapOrreryParts();
        if (_retiredOrreryParts.Count == 0 && _pendingOrreries.Count > 0)
        foreach (var (id, due) in _pendingOrreries.ToArray())
        {
            if (now < due) continue;
            _pendingOrreries.Remove(id);
            if (_orreries.ContainsKey(id) || Build.Prop(id) is not { } prop ||
                !StationTypes.TryGetValue(prop.Template,out int tier) || prop.ItemId != Crucibles.Icon(tier)) continue;
            if (CreateOrrery(prop,tier) is { } group)
            {
                _orreries.Add(id, group);
                _atlasDirty = true;
            }
            else
            {
                _pendingOrreries[id] = now + 5000;
                break;
            }
        }
        PublishOrrery();
        // In a hosted session Kiln authorizes registration on the host tick, even for a client-world wrap.
        if (_clientMotion && Client.IsHosting) TryBindOrrery(now);
    }

    private void PublishOrrery()
    {
        if (!_atlasDirty || _orreryChannel is null) return;
        _atlasDirty = false;
        _atlas = new([.. _orreries.Values.SelectMany(group => group.Poses)]);
        if (Client.IsHosting && _clientMotion) AcceptOrrery(_atlas);
        int peers = _orreryChannel.SendToAll(_atlas);
        Log.Info($"Crucible stations={_orreries.Count} models={_atlas.Actors.Length} pendingCleanup={_retiredOrreryParts.Count} peers={peers}");
    }

    private void AcceptOrrery(Atlas atlas)
    {
        var next = new Dictionary<EntityId, Pose>(atlas.Actors.Length);
        foreach (var pose in atlas.Actors)
            if (pose.Tier is >=1 and <=Crucibles.LastTier && (uint)pose.Slot < CelestiumMotion.ForTier(pose.Tier).Length) next[new(pose.Id)] = pose;
        Volatile.Write(ref _poses, next);
        Log.Info($"Crucible mapped {next.Count} visual models");
    }

    private void BindOrrery(in TickInfo tick)
    {
        long now = Environment.TickCount64;
        if (Volatile.Read(ref _poses).Count == 0) return;
        if (now >= _poseLogAt)
        {
            _poseLogAt = now + 30000;
            Log.Debug($"Crucible transform updates={Interlocked.Exchange(ref _samples,0)} mapped={_poses.Count}");
        }
        if (!Client.IsHosting) TryBindOrrery(now);
    }

    private void TryBindOrrery(long now)
    {
        if (Volatile.Read(ref _poses).Count == 0) return;
        if (now < _bindAt || (_renderTransform is not null && _teleportTransform is not null)) return;
        _bindAt = now + 5000;
        if (!Capabilities.Is("systems.wraps") || !Capabilities.Is("systems.wraps.client")) return;
        _renderTransform ??= BindTransform("render_transform");
        _teleportTransform ??= BindTransform("render_transform_with_teleport");
    }

    private ProgramWrap? BindTransform(string program)
    {
        try
        {
            var result = Systems.Wrap(program, new WrapOptions { World = WorldKind.Client });
            if (!result.Ok || result.Wrap is null)
            {
                Log.Warn($"Celestium {program} is unavailable. {result.Reason}");
                return null;
            }
            result.Wrap.Disabled += e => Log.Warn($"Celestium {program} disabled. {e.Reason}");
            return result.Wrap.AfterEach(AnimateOrrery);
        }
        catch (KilnUnavailableException error)
        {
            Log.Warn($"Celestium {program} is unavailable. {error.Message}");
            return null;
        }
    }

    private void AnimateOrrery(ref EntityView entity)
    {
        if (!Volatile.Read(ref _poses).TryGetValue(entity.Entity, out var pose) ||
            !entity.Has(Ecs.RenderTransform.Name)) return;
        ref var render = ref entity.WriteUnmarked<Ecs.RenderTransform>(Ecs.RenderTransform.Name);
        const double Units = 4294967296d;
        var position = render.transform.position;
        var part=CelestiumMotion.ForTier(pose.Tier)[pose.Slot];
        bool satellite=part.Mesh is >=20 and <=23;
        double radius=satellite ? .58 : .048;
        if (Math.Abs(position.x / Units - pose.X) > radius || Math.Abs(position.y / Units - pose.Y) > .055 ||
            Math.Abs(position.z / Units - pose.Z) > radius) return;
        double time=Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency + pose.Phase;
        CelestiumMotion.At(part,time,pose.Heading,out var orientation,out var lift);
        if (satellite)
        {
            var offset=CelestiumMotion.Orbit(part,time,pose.Heading);
            render.transform.position.x=(long)Math.Round((pose.X+offset.X)*Units);
            render.transform.position.z=(long)Math.Round((pose.Z+offset.Z)*Units);
        }
        render.transform.position.y = (long)Math.Round((pose.Y + lift) * Units);
        render.transform.orientation = new() { x = orientation.X, y = orientation.Y, z = orientation.Z, w = orientation.W };
        Interlocked.Increment(ref _samples);
    }
}


