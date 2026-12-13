using Kiln;

namespace FoodBuffDuration;

public sealed partial class FoodBuffDurationMod
{
    private const string TimedConsumableDurationKey = "timedConsumableDurationMultiplier";
    private const string TimedConsumableDurationRow = "timed-consumable-duration";
    private const string SaveTimedConsumableDuration = "save-consumable-duration";
    private const string BuffLifetime = "defaultLifeTime";
    private const uint ElixirBuff = 0xff24634f;
    private const uint ElixirCrazed = 0x514bb983;

    // The primary use sequences for these items defer to the buff's default lifetime.
    private static readonly uint[] TimedConsumableBuffs =
    [
        0xf7393647, // Shroud Survival Flask and Greater Shroud Survival Flask
        0x3cac43b2, // Flask of the Fell
        0xa716ed11, // Drak Soulward Flask
        0xd33eb1c0, // Diver's Endurance Flask
        ElixirBuff, // Mysterious Flask benefit
        ElixirCrazed, // Mysterious Flask drawback
        0xfa042af9, // Prayer of the Flame Scroll
        0xde2de3b3, // Sacred Vukah Scroll
    ];

    private readonly HashSet<uint> _timedConsumableLayers = [];
    private bool _timedConsumableDurationFailed;

    private ServerUiReply SaveTimedConsumableMultiplier(ServerUiViewer viewer, string? text)
    {
        if (!CanEditSettings(viewer))
            return ServerUiReply.Refuse("Only the world host or a server admin can edit this setting.");
        if (!TryParseMultiplier(text, out var multiplier))
            return ServerUiReply.Refuse("Enter a multiplier between 0.5 and 10, such as 1 or 2.5.");
        if (multiplier != 1 && !CanEditBuffData())
            return ServerUiReply.Refuse("Kiln's world buff data is unavailable.");
        if (!_config!.TrySet(TimedConsumableDurationKey, multiplier, out var reason))
            return ServerUiReply.Refuse(reason);

        return _timedConsumableDurationFailed
            ? ServerUiReply.Refuse("Saved to config, but consumable durations could not be applied. See the server log.")
            : ServerUiReply.Done(FormattableString.Invariant($"Saved {multiplier:G}× for newly used flasks and buff scrolls."));
    }

    private void ApplyTimedConsumableMultiplier()
    {
        if (_config is null || !CanEditBuffData())
            return;

        _timedConsumableDurationFailed = false;
        var multiplier = _config.Value.TimedConsumableDurationMultiplier;
        try
        {
            if (multiplier == 1)
            {
                if (_timedConsumableLayers.Count > 0)
                {
                    ClearTimedConsumableDurations();
                    Log.Info("Timed consumable durations restored to 1×.");
                }
                return;
            }

            var buffs = TimedConsumableBuffs.Select(id => Content.Buffs.Get(id)).OfType<GameDataEntry>().ToArray();
            if (buffs.Length == 0)
                throw new InvalidOperationException("No supported flask or scroll buffs were found.");
            if (buffs.Count(buff => buff.Id is ElixirBuff or ElixirCrazed) == 1)
                throw new InvalidOperationException("The Mysterious Flask's paired effects were not both found.");

            foreach (var buff in buffs)
            {
                var slot = buff.Get("slot").Name;
                var lifetime = buff.Original(BuffLifetime);
                if (slot != (buff.Id == ElixirCrazed ? "Debuff" : "Buff") ||
                    lifetime.Type != ContentValueType.Time || lifetime.AsDouble <= 0)
                    throw new InvalidOperationException($"{buff.Name} is no longer a supported timed consumable effect.");

                buff.Set(BuffLifetime, TimeSpan.FromSeconds(lifetime.AsDouble * multiplier));
                _timedConsumableLayers.Add(buff.Id);
            }

            Log.Info(FormattableString.Invariant($"Timed consumable duration set to {multiplier:G}× for {buffs.Length} buff types."));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or KeyNotFoundException or KilnUnavailableException)
        {
            _timedConsumableDurationFailed = true;
            Log.Warn($"Could not apply timed consumable durations: {error.Message}");
            ClearTimedConsumableDurations();
        }
    }

    private void ClearTimedConsumableDurations()
    {
        if (!Capabilities.Is("kiln.gamedata"))
            return;

        foreach (uint id in _timedConsumableLayers)
            Content.Buffs.Get(id)?.Reset(BuffLifetime);
        _timedConsumableLayers.Clear();
    }
}
