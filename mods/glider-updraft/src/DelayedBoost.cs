using System.Diagnostics;
using Kiln;

namespace GliderUpdraft;

public sealed partial class GliderUpdraftMod
{
    private sealed class Glide
    {
        public long StartedAt { get; } = Stopwatch.GetTimestamp();
        public RuleSet? Boost { get; set; }
    }

    private readonly Dictionary<EntityId, Glide> _glides = [];
    private TimeSpan _boostDelay;
    private PlayerRules? _delayedBoost;

    private void ConfigureBoostDelay(GlideBoostRule? boost, double seconds)
    {
        if (boost is null || seconds == 0)
        {
            ClearDelayedBoost();
            return;
        }

        var startTracking = _delayedBoost is null;
        _boostDelay = TimeSpan.FromSeconds(seconds);
        _delayedBoost = new PlayerRules { GlideBoost = boost };

        // Also give players already in the air a fresh delay when this mode is enabled or hot-reloaded.
        if (startTracking && Players.Available && PlayerStates.Available)
        {
            foreach (var player in Players.All)
                if (player.InGame && player.IsGliding)
                    _glides.TryAdd(player.Entity, new Glide());
        }

        foreach (var (entity, glide) in _glides)
            UpdateGlideBoost(entity, glide, _delayedBoost, Stopwatch.GetTimestamp());
    }

    [Subscribe]
    private void GlideChanged(PlayerGlideEvent change)
    {
        EndGlide(change.Player.Entity);
        if (change.Started && _delayedBoost is not null)
            _glides.Add(change.Player.Entity, new Glide());
    }

    [Subscribe]
    private void PlayerLeft(PlayerLeftEvent change) => EndGlide(change.Player.Entity);

    [Subscribe]
    private void ServerStopping(ServerStoppingEvent _) => ClearDelayedBoost();

    private void GrantReadyBoosts(in TickInfo _)
    {
        if (_delayedBoost is not { } rules || _glides.Count == 0)
            return;

        long now = Stopwatch.GetTimestamp();
        foreach (var (entity, glide) in _glides)
            if (glide.Boost is null)
                UpdateGlideBoost(entity, glide, rules, now);
    }

    private void UpdateGlideBoost(EntityId entity, Glide glide, PlayerRules rules, long now)
    {
        if (Stopwatch.GetElapsedTime(glide.StartedAt, now) < _boostDelay)
        {
            glide.Boost?.Dispose();
            glide.Boost = null;
            return;
        }

        if (glide.Boost is { } current)
        {
            if (current.Rules != rules)
                current.Update(rules);
        }
        else if (PlayerStates.Is(entity, PlayerStateId.HangGliding))
            glide.Boost = Rules.Apply(entity, rules, label: "Glider & Updraft Tweaks delayed boost");
    }

    private void EndGlide(EntityId entity)
    {
        if (_glides.Remove(entity, out var glide))
            glide.Boost?.Dispose();
    }

    private void ClearDelayedBoost()
    {
        _delayedBoost = null;
        foreach (var glide in _glides.Values)
            glide.Boost?.Dispose();
        _glides.Clear();
    }
}
