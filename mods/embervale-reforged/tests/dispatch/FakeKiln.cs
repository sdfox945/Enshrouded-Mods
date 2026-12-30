namespace Kiln;

internal readonly record struct EntityId(int Value)
{
    public bool IsNone => Value==0;
}

internal readonly record struct NetContext(EntityId Player);

internal static class Game
{
    public static bool IsTickThread { get; set; }
    public static void AssertTickThread()
    {
        if (!IsTickThread) throw new InvalidOperationException("This must run on the tick thread; use Scheduler.Post.");
    }
}

internal static class Client
{
    public static readonly Queue<Action> Main=new();
    public static bool InGame { get; set; }
    public static bool IsHosting { get; set; }
    public static uint ClientWorldSession { get; set; }
    public static EntityId LocalPlayer { get; set; }
    public static void Post(Action action) => Main.Enqueue(action);
}

internal sealed class NetChannel
{
    public bool Accept { get; set; }=true;
    public int Sent { get; private set; }
    public bool SendToServer<T>(T request)
    {
        if (Game.IsTickThread) throw new InvalidOperationException("Client transport belongs on the client thread.");
        Sent++;
        return Accept;
    }
}

internal sealed class TestScheduler : SynchronizationContext
{
    private readonly Queue<Action> _tick=new();
    public int Pending => _tick.Count;
    public void Post(Action callback) => _tick.Enqueue(callback);
    public override void Post(SendOrPostCallback callback,object? state) => Post(() => callback(state));
    public Task NextTick()
    {
        var continuation=new TaskCompletionSource();
        Post(() => continuation.SetResult());
        return continuation.Task;
    }

    public void Tick(Action callback)
    {
        var previous=Current;
        Game.IsTickThread=true;
        SetSynchronizationContext(this);
        try { callback(); }
        finally
        {
            SetSynchronizationContext(previous);
            Game.IsTickThread=false;
        }
    }

    public void Drain()
    {
        while (_tick.TryDequeue(out var callback)) Tick(callback);
    }
}
