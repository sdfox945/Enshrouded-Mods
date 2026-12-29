using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    private readonly record struct ShroudClaim(OrbView Orb, PlayerInputSession Collector,
        WorldPosition Feet, WorldPosition? Previous);

    private enum ShroudClaimResult { Refused, Awarded, RetireUnconfirmed }

    private bool TryPrepareShroudClaim(OrbView orb, EntityId player, WorldPosition feet,
        WorldPosition? previous, ref int rays)
    {
        PlayerInputSession session;
        try
        {
            if (PlayerStates.Read(player) is not { } state || state.Check(PlayerStateId.FogDangerous)!=true ||
                Attributes.Get(player,GameAttribute.ShroudTime) is not {Current:>0, Max:int max} timer ||
                timer.Current>=max || PlayerStates.InputSessionOf(player) is not { } live)
                return false;
            session=live;
        }
        catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException)
        {
            WarnField(ex);
            return false;
        }

        rays--;
        if (!ClearPath(feet with {Y=feet.Y+.5},orb.At)) return false;
        return _shroudClaims.TryAdd(orb.Owner,new ShroudClaim(orb,session,feet,previous));
    }

    private static ShroudClaimResult ShroudResult(ShroudTimeGain gain)
    {
        if (gain.Outcome==ShroudTimeOutcome.Indeterminate) return ShroudClaimResult.RetireUnconfirmed;
        if (gain.Outcome!=ShroudTimeOutcome.Applied) return ShroudClaimResult.Refused;
        return gain.AppliedSeconds is >0 and <=LanternGameplay.ShroudOrbSeconds &&
            gain.Before>0 && (long)gain.After-gain.Before==gain.AppliedSeconds && gain.After<=gain.Maximum
            ? ShroudClaimResult.Awarded : ShroudClaimResult.RetireUnconfirmed;
    }

    private static bool ShroudClaimCanRun(OrbView queued, OrbView? live, long now, long expires) =>
        queued.Kind==Restoration.ShroudTime && live==queued && now<expires;

    private void RetireShroudClaim(EntityId owner, OrbSource source)
    {
        if (!_orbSources.TryGetValue(owner,out var current) || !ReferenceEquals(current,source)) return;
        long now=Environment.TickCount64;
        source.Next=Math.Max(source.Next,now+LanternGameplay.ShroudOrbInterval*1000L);
        RecordGeneration(owner,source.Next,now);
    }

    private void CompleteShroudClaims(in TickInfo tick)
    {
        if (_shroudClaims.Count==0) return;
        var claims=_shroudClaims.Values.ToArray();
        _shroudClaims.Clear();
        if (!(Client.IsDedicatedServer || Client.IsHosting) || _serverSession!=Client.ServerWorldSession ||
            _gameplay?.Value is not { Bonuses:true, Orbs:true, ShroudOrbKind:Restoration.ShroudTime } config ||
            !Capabilities.Is("kiln.players") || !Capabilities.Is("combat.shroud_restore") ||
            !Attributes.ShroudTimeRestoreAvailable)
            return;

        bool retired=false;
        foreach (var claim in claims)
        {
            var orb=claim.Orb;
            var player=claim.Collector.Entity;
            if (!_orbSources.TryGetValue(orb.Owner,out var source) ||
                !ShroudClaimCanRun(orb,source.Orb,Environment.TickCount64,source.Expires) ||
                !CanCollect(config.SharedOrbs,orb.Owner,player) ||
                Players.Find(orb.Owner) is not { InGame:true } || IsDead(orb.Owner))
                continue;

            try
            {
                if (World.Position(player) is not { } feet || DistanceSquared(feet,claim.Feet)>16 ||
                    !Crosses(feet,claim.Previous,orb.At) || !ClearPath(feet with {Y=feet.Y+.5},orb.At))
                    continue;
            }
            catch (Exception ex)
            {
                WarnField(ex);
                continue;
            }

            // Reserve before calling Kiln, which may synchronously notify listeners.
            source.Orb=null;
            ShroudTimeGain gain;
            try
            {
                gain=Attributes.RestoreShroudTime(claim.Collector,LanternGameplay.ShroudOrbSeconds,ShroudTimeAreas.Dangerous);
            }
            catch (Exception ex)
            {
                retired=true;
                RetireShroudClaim(orb.Owner,source);
                Log.Warn($"Shroud Time orb {orb.Token} retired after restore raised an exception: {ex.Message}");
                continue;
            }

            switch (ShroudResult(gain))
            {
                case ShroudClaimResult.Refused:
                    if (_orbSources.TryGetValue(orb.Owner,out var current) && ReferenceEquals(current,source) && current.Orb is null)
                        current.Orb=orb;
                    break;
                case ShroudClaimResult.Awarded:
                    retired=true;
                    RetireShroudClaim(orb.Owner,source);
                    Pulse(orb.At,FieldCue.Collected,orb.Owner,orb.Kind,source.Tier);
                    Hint(player,$"Shroud Time +{gain.AppliedSeconds} s");
                    Log.Info($"Shroud Time pickup {orb.Token} player={player.Value} outcome=Applied before={gain.Before} after={gain.After} max={gain.Maximum} applied={gain.AppliedSeconds}s");
                    break;
                case ShroudClaimResult.RetireUnconfirmed:
                    retired=true;
                    RetireShroudClaim(orb.Owner,source);
                    Log.Warn($"Shroud Time orb {orb.Token} retired with unconfirmed gain ({gain.Outcome}).");
                    break;
            }
        }
        if (retired && _serverSession==Client.ServerWorldSession)
            PublishField(CurrentFeatures(config),false);
    }
}
