using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private static bool LocalOnFoot(EntityId player) => !player.IsNone && PlayerStates.Available &&
        GroundActionPolicy.OnFoot(PlayerStates.Check(player, PlayerStateId.LocomotionBuildingFlying),
            PlayerStates.Check(player, PlayerStateId.Sitting), PlayerStates.Check(player, PlayerStateId.Dead));

    private void UpdateGroundActions(PlacementBatch batch, long now, bool selected)
    {
        if (batch.GroundActions is not null && now - Volatile.Read(ref batch.GroundInputAt) >= 600)
        {
            ReleaseGroundActions(batch, "gameplay input interrupted");
            batch.Stopping = true;
            batch.Request?.Cancel();
            return;
        }
        bool active = selected && !batch.Stopping && !batch.YieldToPinned && batch.VerificationWait is null &&
            batch.AwaitingRecoveryReach is null && batch.NextInPass < batch.Pass.Length &&
            FreshOrigin(batch, now) is { Origin.UsesSpark: false } && _preferences!.Value.OnFootPlantingLock &&
            batch.PauseReason is null && GameInput.Available && LocalOnFoot(Client.LocalPlayer);
        if (!active)
        {
            ReleaseGroundActions(batch, "outside active grounded planting");
            return;
        }
        Volatile.Write(ref batch.GroundLeaseUntil, now + 150);
        if (batch.GroundActions is not null || batch.GroundHoldUnavailable)
            return;
        try
        {
            Volatile.Write(ref batch.GroundInputAt, now);
            // A sample-scoped release ends with this input sample. It never changes a binding or a slot.
            batch.GroundActions = GameInput.OnSample((ref GameInputSample sample) =>
            {
                long sampled = Environment.TickCount64;
                Volatile.Write(ref batch.GroundInputAt, sampled);
                if (!GroundActionPolicy.PermitSample(ReferenceEquals(_batch, batch) && !batch.Stopping && !batch.YieldToPinned,
                    sample.Player == _clientPlayer, Client.ClientWorldSession == batch.Scope.Session,
                    sample.HeldItem == batch.Preview.Plot.Item, FreshOrigin(batch, sampled)?.Origin.UsesSpark,
                    sampled, Volatile.Read(ref batch.GroundLeaseUntil)) || !LocalOnFoot(sample.Player))
                {
                    Volatile.Write(ref batch.GroundSampleAt, 0);
                    return;
                }
                sample.Release(GameAction.Dodge);
                sample.Release(GameAction.Jump);
                Volatile.Write(ref batch.GroundSampleAt, sampled);
            });
            batch.Diagnostics?.RecordImportant("On-foot jump/dodge protection acquired for this player's input samples.");
        }
        catch (Exception error) when (error is KilnUnavailableException or InvalidOperationException)
        {
            batch.GroundHoldUnavailable = true;
            batch.Diagnostics?.RecordImportant($"On-foot action protection unavailable: {error.Message}");
        }
    }

    private static void ReleaseGroundActions(PlacementBatch? batch, string reason)
    {
        if (batch is not { GroundActions: { } hold })
            return;
        Volatile.Write(ref batch.GroundLeaseUntil, 0);
        batch.GroundActions = null;
        try { hold.Dispose(); }
        catch (KilnUnavailableException) { /* The client input service revoked the observer. */ }
        finally
        {
            Volatile.Write(ref batch.GroundSampleAt, 0);
            batch.Diagnostics?.RecordImportant($"On-foot jump/dodge protection released: {reason}.");
        }
    }

    private bool WaitForGroundAction(PlacementBatch batch, long now)
    {
        bool dodging = FreshOrigin(batch, now) is { Origin.UsesSpark: false } &&
            LocalOnFoot(Client.LocalPlayer) && PlayerStates.Check(Client.LocalPlayer, PlayerStateId.Dodging) == true;
        if (!dodging)
        {
            if (batch.DodgeSince is not null)
            {
                batch.Diagnostics?.RecordImportant($"Dodge ended after {now - batch.DodgeSince.Value} ms. Preparing the pending target again.");
                batch.DodgeSince = null;
                ResumeBatch(batch, now);
            }
            return false;
        }
        if (batch.DodgeSince is null)
        {
            batch.DodgeSince = now;
            ReleasePlantingCursor(batch);
            batch.Diagnostics?.RecordImportant("Grounded dodge observed. Pending target retained without a placement input.");
        }
        if (now - batch.DodgeSince.Value >= 120 && PauseBatch(batch, now, "Waiting for character to finish dodging.", 3000))
            batch.YieldToPinned = true;
        return true;
    }
}
