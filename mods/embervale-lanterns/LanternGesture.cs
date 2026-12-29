namespace EmbervaleLanterns;

internal sealed class LanternGesture
{
    internal const int HoldMilliseconds = 550;
    private long? _pressedAt;
    private bool _handled;

    public void Press(long now)
    {
        _pressedAt ??= now;
    }

    public GearAction? Held(long now)
    {
        if (_pressedAt is not { } start || _handled || now - start < HoldMilliseconds)
            return null;
        _handled = true;
        return GearAction.PlaceOrReclaim;
    }

    public GearAction? Release(long now)
    {
        var action = Held(now) ?? (_pressedAt.HasValue && !_handled ? GearAction.Toggle : null);
        Cancel();
        return action;
    }

    public void Cancel()
    {
        _pressedAt = null;
        _handled = false;
    }
}
