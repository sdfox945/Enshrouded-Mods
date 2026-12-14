using System.Collections.Concurrent;
using Kiln;

namespace VeinMining;

internal enum MiningInputAction { None, Press, Release, Cancel, Pulse }

internal readonly record struct MiningInputChange(MiningInputAction Action, long Milliseconds);

internal readonly record struct MiningPhysicalInput(uint Code, int Controller)
{
    internal bool IsController => Controller >= 0;
}

internal sealed class MiningInputHolds
{
    private readonly HashSet<MiningPhysicalInput> _held = [];

    internal MiningInputAction Press(MiningPhysicalInput input) =>
        _held.Add(input) && _held.Count == 1 ? MiningInputAction.Press : MiningInputAction.None;

    internal MiningInputAction Release(MiningPhysicalInput input, bool canceled) =>
        _held.Remove(input) && _held.Count == 0
            ? canceled ? MiningInputAction.Cancel : MiningInputAction.Release
            : MiningInputAction.None;

    internal bool CancelControllers() => _held.RemoveWhere(input => input.IsController) > 0 && _held.Count == 0;

    internal bool Clear()
    {
        bool held = _held.Count > 0;
        _held.Clear();
        return held;
    }
}

internal sealed class MiningActivationInput : IDisposable
{
    private const int Play = 1, Controller = 2;
    private readonly KeyBinding _main;
    private readonly KeyBinding _alternate;
    private readonly KeyListener _buttons;
    private readonly KeyListener _wheel;
    private readonly ConcurrentQueue<InputEdge> _pending = new();
    private readonly MiningInputHolds _holds = new();
    private int _scope;
    private int _generation;

    internal MiningActivationInput(KeyBinding main, KeyBinding alternate)
    {
        _main = main;
        _alternate = alternate;
        // Keep the registered rows and their saved slots. The input listener supplies the actual device and release.
        main.Consume = alternate.Consume = false;
        _buttons = KeyInput.Listen(OnButton, KeyListenFlags.Own | KeyListenFlags.Mouse | KeyListenFlags.Pad);
        // Kiln's owning listener skips wheel notches because they have no release.
        _wheel = KeyInput.Listen(OnWheel, KeyListenFlags.Mouse);
    }

    internal bool SetScope(bool playing, bool controllerAllowed)
    {
        if (!playing)
            return Reset();

        Volatile.Write(ref _scope, Play | (controllerAllowed ? Controller : 0));
        return !controllerAllowed && _holds.CancelControllers();
    }

    internal bool Reset()
    {
        Volatile.Write(ref _scope, 0);
        Interlocked.Increment(ref _generation);
        _pending.Clear();
        return _holds.Clear();
    }

    public void Dispose()
    {
        Reset();
        _buttons.Dispose();
        _wheel.Dispose();
    }

    internal bool TryRead(out MiningInputChange change)
    {
        while (_pending.TryDequeue(out var edge))
        {
            if (edge.Generation != Volatile.Read(ref _generation))
                continue;

            var key = edge.Key;
            var input = new MiningPhysicalInput(key.Code, key.IsPad ? key.Controller : -1);
            MiningInputAction action;
            if (!key.Down)
                action = _holds.Release(input, key.Ended != KeyOwnEnd.None || key.Leaked);
            else if (IsAllowed(key, Volatile.Read(ref _scope)))
                action = IsWheel(key) ? MiningInputAction.Pulse : _holds.Press(input);
            else
                continue;

            if (action != MiningInputAction.None)
            {
                change = new(action, edge.Milliseconds);
                return true;
            }
        }
        change = default;
        return false;
    }

    private bool OnButton(KeyPress key)
    {
        int generation = Volatile.Read(ref _generation);
        if (key.Owned)
        {
            if (!key.Down)
                Enqueue(key, generation);
            return false;
        }
        if (!key.Down || key.Repeat || !IsAllowed(key, Volatile.Read(ref _scope)) || !Matches(key))
            return false;

        Enqueue(key, generation);
        return true;
    }

    private bool OnWheel(KeyPress key)
    {
        int generation = Volatile.Read(ref _generation);
        if (!IsWheel(key) || !key.Down || key.Repeat || !IsAllowed(key, Volatile.Read(ref _scope)) || !Matches(key))
            return false;

        Enqueue(key, generation);
        return true;
    }

    private bool Matches(KeyPress key) => Matches(_main, key) || Matches(_alternate, key);

    internal static bool Matches(KeyBinding binding, KeyPress key)
    {
        var slot = key.IsPad ? binding.PadKey : binding.KeyboardKey;
        return binding.Enabled && !slot.IsNone && slot == key.Chord;
    }

    private static bool IsAllowed(KeyPress key, int scope) => (scope & Play) != 0 && !key.Captured && !key.TextInput &&
        (!key.IsPad || (scope & Controller) != 0);

    // Kiln assigns these four virtual codes to the wheel directions in KeyChord.
    private static bool IsWheel(KeyPress key) => key.VirtualKey is >= 0x100 and <= 0x103;

    private void Enqueue(KeyPress key, int generation) => _pending.Enqueue(new(key, generation, Environment.TickCount64));

    private readonly record struct InputEdge(KeyPress Key, int Generation, long Milliseconds);
}
