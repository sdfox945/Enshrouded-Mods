using Kiln;

namespace EmbervaleProvisions;

// Runs on Kiln's window/controller threads. All commands still go through the UI frame.
internal sealed class InputOwner : IDisposable
{
    private readonly KeyListener _listener;
    private volatile bool _open;
    private int _lost;
    private int _controller;
    public int Controller => Volatile.Read(ref _controller);
    private int _wheel;
    public volatile bool Editing;
    public int TakeWheel() => Interlocked.Exchange(ref _wheel, 0);
    public bool Interrupted => Volatile.Read(ref _lost) != 0;
    public bool Available => _listener.Ok && _listener.Own;

    public InputOwner() => _listener = KeyInput.Listen(Keep, KeyListenFlags.Own | KeyListenFlags.Pad | KeyListenFlags.Mouse);

    private bool Keep(KeyPress key)
    {
        if (!_open) return false;
        if (key.Ended is KeyOwnEnd.Focus or KeyOwnEnd.World or KeyOwnEnd.Lost)
        {
            Interlocked.Exchange(ref _lost, 1);
            return false;
        }
        if (!key.Down || key.TextInput || Editing) return false;
        if (key.IsMouse && key.VirtualKey is 0x100 or 0x101)
        {
            Interlocked.Add(ref _wheel, key.VirtualKey == 0x100 ? 1 : -1);
            return true;
        }
        if (key.IsPad)
        {
            Volatile.Write(ref _controller, key.Controller);
            return true;
        }
        // Suppress Q/E, interaction, attack keys and the two hotbar rows. Kiln routes Escape itself.
        return key.VirtualKey is 0x51 or 0x45 or 0x46 or 0x20 or >= 0x30 and <= 0x39;
    }

    public void Enter()
    {
        Interlocked.Exchange(ref _lost, 0);
        _open = true;
    }

    public void Leave()
    {
        _open = false;
        Editing = false;
        TakeWheel();
        _listener.Disown();
    }

    public void Dispose()
    {
        Leave();
        _listener.Dispose();
    }
}
