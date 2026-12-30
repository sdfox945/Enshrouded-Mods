using System.Numerics;

namespace Kiln;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class SubscribeAttribute : Attribute;
internal sealed class KilnUnavailableException(string service) : Exception(service);
internal readonly record struct TickInfo;
internal delegate void TestTickHandler(in TickInfo tick);
internal sealed class TickSource
{
    public event TestTickHandler? Pre;
    public void Step() => Pre?.Invoke(new TickInfo());
    public int Subscriptions => Pre?.GetInvocationList().Length ?? 0;
}
internal sealed class TestContext
{
    public TestScheduler Scheduler { get; }=new();
    public TickSource Tick { get; }=new();
}

internal enum NetDirection { ToClient, ToServer }
internal enum NetPeerState { Connecting, Ready, Closed }
internal sealed class NetPeer(bool server)
{
    public bool IsServer { get; }=server;
    public NetPeerState State { get; set; }=NetPeerState.Ready;
}
internal static class Network
{
    public static bool Available { get; set; }=true;
    public static NetPeer? Server { get; set; }
    public static event Action<NetPeer>? Disconnected;
    public static void Disconnect(NetPeer peer)
    {
        if (ReferenceEquals(Server,peer)) Server=null;
        peer.State=NetPeerState.Closed;
        Disconnected?.Invoke(peer);
    }
    public static int Subscriptions => Disconnected?.GetInvocationList().Length ?? 0;
    public static NetChannel Channel(string name,string version,bool required,int maxMessageBytes) => new();
}
internal sealed partial class NetChannel : IDisposable
{
    public event Action<NetPeer>? Ready;
    public int Sends { get; private set; }
    public NetChannel RegisterJson<T>(Action<T,NetContext> handler,NetDirection direction) => this;
    public bool SendTo<T>(NetPeer peer,T message) => SendToAll(message)>0;
    public int SendToAll<T>(T message)
    {
        Game.AssertTickThread();
        if (!Network.Available) throw new KilnUnavailableException("network");
        return ++Sends;
    }
    public void NotifyReady(NetPeer peer) => Ready?.Invoke(peer);
    public void Dispose() => Ready=null;
}

internal enum WorldKind { Client }
internal enum WrapState { Active, Refused }
internal sealed class WrapOptions
{
    public WorldKind World { get; init; }
}
internal readonly record struct WrapResult(bool Ok,string? Reason,ProgramWrap? Wrap);
internal delegate void EntityViewHandler(ref EntityView entity);
internal sealed class ProgramWrap : IDisposable
{
    public WrapState State => WrapState.Active;
    private Action<(string Reason,int Unused)>? _disabled;
    public event Action<(string Reason,int Unused)> Disabled
    {
        add => _disabled+=value;
        remove => _disabled-=value;
    }
    public ProgramWrap AfterEach(EntityViewHandler action)
    {
        Game.AssertTickThread();
        Systems.Callback=action;
        return this;
    }
    public void Dispose()
    {
        Game.AssertTickThread();
        Systems.Removals++;
        _disabled=null;
    }
}
internal static class Systems
{
    public static int Registrations { get; set; }
    public static int Removals { get; set; }
    public static bool WithholdTeleport { get; set; }
    public static EntityViewHandler? Callback { get; set; }
    public static WrapResult Wrap(string program,WrapOptions options)
    {
        Game.AssertTickThread();
        if (WithholdTeleport && program.EndsWith("_with_teleport")) return new(false,"fixture delay",null);
        Registrations++;
        return new(true,null,new());
    }
}
internal struct EntityView
{
    private static Ecs.RenderTransform _render;
    public EntityId Entity { get; init; }
    public bool Has(string name) => true;
    public ref T WriteUnmarked<T>(string name) => ref System.Runtime.CompilerServices.Unsafe.As<Ecs.RenderTransform,T>(ref _render);
    public Ecs.Rotation Rotation => _render.transform.orientation;
    public void SetPosition(long y) => _render.transform.position=new() { y=y };
}
internal static class Ecs
{
    internal struct RenderTransform
    {
        public const string Name="test.render";
        public Transform transform;
    }
    internal struct Transform
    {
        public Position position;
        public Rotation orientation;
    }
    internal struct Rotation { public float x,y,z,w; }
    internal struct Position
    {
        public long x,y,z;
    }
}

internal readonly record struct WorldPosition(double X,double Y,double Z);
internal readonly record struct PlacedProp(EntityId Entity,Guid Template,uint ItemId,WorldPosition Position,Quaternion Rotation);
internal readonly record struct EntityJoinLevelEvent(EntityId Entity,Guid? Template);
internal readonly record struct EntityLeaveLevelEvent(EntityId Entity,Guid? Template);
internal readonly record struct BuildEvent(bool IsPlacement,uint ItemId,EntityId Target);
[Flags]
internal enum EntityCategories { Default=1, Other=2 }
internal static class World
{
    public static bool Available { get; set; }=true;
}
internal static class Saves
{
    public static bool WorldDataReady { get; set; }=true;
    public static string WorldId { get; set; }="fixture";
}
internal static class Build
{
    public static bool Available => World.Available;
    public static Dictionary<EntityId,PlacedProp> Props { get; }=[];
    public static PlacedProp? Prop(EntityId id) => Props.TryGetValue(id,out var prop) ? prop : null;
}
internal static class Capabilities
{
    public static bool Is(string name) => name switch
    {
        "identity.entities" => Spawn.IdentityAvailable,
        "spawn.destroy" or "spawn.world" => Spawn.Available,
        _ => true
    };
}
internal readonly record struct EntityRef(EntityId Id,uint Serial)
{
    public static EntityRef Of(EntityId id) => new(id,Client.ServerWorldSession);
    public bool IsAlive
    {
        get
        {
            Game.AssertTickThread();
            Spawn.IdentityReads++;
            if (!Spawn.IdentityAvailable) throw new KilnUnavailableException("identity.entities");
            if (Serial!=Client.ServerWorldSession) throw new InvalidOperationException("Cross-world entity reference.");
            return Build.Props.ContainsKey(Id) || Spawn.Children.Contains(this);
        }
    }
}
internal enum SpawnFlags { Transient }
internal sealed class SpawnOptions
{
    public string? Tag { get; init; }
    public SpawnFlags Flags { get; init; }
}
internal static class Spawn
{
    public static bool Available { get; set; }=true;
    public static bool IdentityAvailable { get; set; }=true;
    public static int IdentityReads { get; set; }
    public static int Destroys { get; set; }
    public static uint Next { get; set; }=1000;
    public static HashSet<EntityRef> Children { get; }=[];
    public static IEnumerable<EntityId> Find(Guid template,int max) =>
        Build.Props.Values.Where(prop=>prop.Template==template).Select(prop=>prop.Entity);
    public static (bool Ok,EntityRef Entity,string? Reason) TryEntity(Guid template,WorldPosition at,float degrees,SpawnOptions options)
    {
        Game.AssertTickThread();
        if (!Available) throw new KilnUnavailableException("spawn.world");
        if (options.Flags!=SpawnFlags.Transient) throw new InvalidOperationException("Visual should be transient.");
        var child=EntityRef.Of(new(Next++));
        Children.Add(child);
        return (true,child,null);
    }
    public static bool DestroyIfAlive(EntityRef entity)
    {
        if (!entity.IsAlive) return false;
        Destroys++;
        return Children.Remove(entity);
    }
}
internal static class Gameplay
{
    public static bool Available => true;
    public static bool EntityEventsAvailable => true;
    public static IDisposable WatchEntities(EntityCategories _) => Events.On<BuildEvent>(_=>{});
}
internal static class Events
{
    public static int Active { get; private set; }
    public static bool FailNextDispose { get; set; }
    public static IDisposable On<T>(Action<T> _) { Active++; return new Subscription(); }
    private sealed class Subscription : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) throw new InvalidOperationException("Subscription disposed twice.");
            _disposed=true;
            Active--;
            if (!FailNextDispose) return;
            FailNextDispose=false;
            throw new KilnUnavailableException("fixture retired service");
        }
    }
}
