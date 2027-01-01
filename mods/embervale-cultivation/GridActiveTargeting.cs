using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private const int OriginPollMs = 650;
    private const int OriginFreshMs = 1750;
    private const int CursorApplyTimeoutMs = 550;
    private const int RecoveryReachWaitMs = 7500;
    private const int AimWaitMs = 10000;
    private static readonly Version AutomaticSoilCursorApi = new(0, 2, 58);
    private volatile BuildCursorSession? _plantingCursor;

    private void ReleasePlantingCursor(PlacementBatch? batch)
    {
        var cursor = _plantingCursor;
        _plantingCursor = null;
        try
        {
            cursor?.Dispose();
        }
        catch (KilnUnavailableException)
        {
            // The owning service was revoked. Its world-scoped session has no remaining client target.
        }
        if (batch is not null)
            batch.CursorTarget = null;
    }

    private bool PreparePlantingTarget(PlacementBatch batch, PlacementTarget target, long now,
        GamePlantingCursor.Transform? nativeCursor, PlantingAim live, long sampledAt)
    {
        if (target.Slope is null)
            ReleasePlantingCursor(batch);
        if (target.Slope.HasValue && !batch.CursorFallback && _plantingCursor is null)
        {
            // SetTarget samples soil automatically on stock dev.33+. Older stock runtimes keep the read-only fallback.
            if (Version.TryParse(Mods.RuntimeApiVersion, out var api) && api >= AutomaticSoilCursorApi &&
                BuildCursor.Available)
            {
                var session = BuildCursor.Begin(new BuildCursorOptions { DisplayName = "Embervale Cultivation planting grid" });
                if (session is { Ok: true, Active: true })
                {
                    _plantingCursor = session;
                    batch.Diagnostics?.Record("Stock building cursor lease acquired with automatic soil sampling.");
                }
                else
                {
                    batch.Diagnostics?.Record($"Stock building cursor lease refused: {session.Reason}");
                    session.Dispose();
                }
            }
            if (_plantingCursor is null)
            {
                batch.CursorFallback = true;
                batch.Diagnostics?.Record("Using live targeting readiness signals. Native outline color is unavailable.");
            }
        }

        if (target.Slope is { } surface && _plantingCursor is { Active: true } cursor)
        {
            if (batch.CursorTarget != target)
            {
                var before = cursor.Applied;
                if (cursor.SetTarget(target.Position, surface.Normal))
                {
                    batch.PreviousCursorTarget = batch.CursorTarget?.Position ?? batch.LastTarget;
                    batch.CursorTarget = target;
                    batch.TargetRefresh.Reset();
                    batch.AppliedBefore = before;
                    batch.CursorAppliedAt = null;
                    batch.CursorDeadline = now + CursorApplyTimeoutMs;
                    return false;
                }
            }
            else if (cursor.Applied > batch.AppliedBefore)
            {
                batch.CursorAppliedAt ??= now;
                if (now < batch.Pace.NextSubmitAt)
                    return false;
                var relation = RelateCursor(nativeCursor, target.Position, batch.PreviousCursorTarget);
                if (live == PlantingAim.UnsuitableMaterial && relation == CursorRelation.Requested)
                {
                    if (now - batch.CursorAppliedAt.Value < PlantingTargetRefresh.RefreshLimitMs)
                        return false;
                    return DeferUncertainTarget(batch, target, "native preview reported unsuitable material at the stock target");
                }

                // A live preview elsewhere does not describe the applied stock target.
                var readiness = batch.TargetRefresh.Check(live, relation, sampledAt, batch.CursorAppliedAt.Value, now,
                    batch.OccupancyRecovery, FreshOrigin(batch, now) is { Origin.UsesSpark: false });
                if (readiness == TargetReadiness.Reapply)
                {
                    var before = cursor.Applied;
                    if (!cursor.SetTarget(target.Position, surface.Normal))
                        return DeferUncertainTarget(batch, target, "stock cursor refused a refresh");
                    batch.AppliedBefore = before;
                    batch.CursorAppliedAt = null;
                    batch.CursorDeadline = now + PlantingTargetRefresh.RefreshLimitMs;
                    if (batch.Diagnostics is { } trace)
                        trace.Record($"Refreshed target at {trace.Spot(target.Index)}: {live}, cursor={relation}, applied={before}, sample age={now - sampledAt} ms.");
                    return false;
                }
                if (readiness == TargetReadiness.Wait)
                    return false;
                if (readiness == TargetReadiness.Defer)
                    return DeferUncertainTarget(batch, target, $"uncertain cursor after a refresh ({live}, {relation})");
                ResumeBatch(batch, now);
                return true;
            }
            else if (now < batch.CursorDeadline)
                return false;

            if (batch.TargetRefresh.Reapplied)
                return DeferUncertainTarget(batch, target, "refreshed cursor did not acknowledge a usable target");
            batch.Diagnostics?.Record("The stock cursor did not apply the requested target. Returning to live targeting.");
            ReleasePlantingCursor(batch);
            batch.CursorFallback = true;
        }
        else if (_plantingCursor is not null)
        {
            ReleasePlantingCursor(batch);
            batch.CursorFallback = true;
        }

        if (batch.OccupancyRecovery)
            return DeferUncertainTarget(batch, target, "additional recovery requires a stock cursor target");

        batch.AimGate.Observe(live, now);
        if (batch.AimGate.BlockedBy == PlantingAim.Unknown)
        {
            if (live == PlantingAim.Unknown && batch.SawPlacement && batch.SentWithoutPlacement >= 10)
            {
                batch.Diagnostics?.Record($"Planting readiness is unknown after {batch.SentWithoutPlacement} consecutive inputs without a placement result.");
                batch.YieldToPinned = true;
                return false;
            }
            ResumeBatch(batch, now);
            return true;
        }

        string prompt = batch.AimGate.BlockedBy == PlantingAim.UnsuitableMaterial
            ? "Aim at suitable planting soil." : "Aim at the ground to resume.";
        if (PauseBatch(batch, now, prompt, AimWaitMs))
            batch.YieldToPinned = true;
        return false;
    }

    private static CursorRelation RelateCursor(GamePlantingCursor.Transform? observed, WorldPosition requested,
        WorldPosition? previous)
    {
        if (observed is not { } reading)
            return CursorRelation.Unavailable;
        if (GridPlacement.MatchesPlacement(requested, reading.Position))
            return CursorRelation.Requested;
        return previous is { } old && GridPlacement.MatchesPlacement(old, reading.Position)
            ? CursorRelation.Previous : CursorRelation.Other;
    }

    private static bool DeferUncertainTarget(PlacementBatch batch, PlacementTarget target, string reason)
    {
        if (batch.Diagnostics is { } trace)
            trace.Record($"Deferred {trace.Spot(target.Index)} without another input: {reason}.");
        if (!batch.Retrying && !batch.TargetingRechecked)
            batch.PendingTargetRefresh.Add(target);
        batch.NextInPass++;
        return false;
    }

    private static PlantingAim ReadLiveAim(PlantingAim native)
    {
        if (native != PlantingAim.Unknown)
            return native;
        if (Crosshair.Available && Crosshair.TryGet(out var hit) && hit.IsFresh &&
            !hit.IsHit && hit.GameStatus is 21 or 31)
            return PlantingAim.NoUsableGround;
        return PlantingAim.Unknown;
    }

    private bool PauseBatch(PlacementBatch batch, long now, string prompt, int limit)
    {
        if (batch.PauseReason != prompt)
        {
            ResumeBatch(batch, now);
            batch.PauseReason = prompt;
            batch.PausedAt = now;
            batch.Diagnostics?.Record($"Paused: {prompt}");
        }
        int planted = batch.OriginalTargets.Count(target => batch.Pace.IsConfirmed(target.Index));
        ShowOverlay(batch.Preview.Plot.Layout.Settings, $"Planting paused  ·  {planted}/{batch.OriginalTargets.Length} planted", prompt + "  ·  G + Backspace to cancel");
        return now - batch.PausedAt >= limit;
    }

    private static void ResumeBatch(PlacementBatch batch, long now)
    {
        if (batch.PauseReason is null)
            return;
        long elapsed = now - batch.PausedAt;
        batch.PausedMs += elapsed;
        batch.Diagnostics?.Record($"Pause ended after {elapsed} ms.");
        batch.PauseReason = null;
    }

    private void RequestActiveOrigin(PlacementBatch batch, long now)
    {
        if (now < batch.NextOriginAt)
            return;
        batch.NextOriginAt = now + OriginPollMs;
        var request = new GridOriginRequest(batch.Id, batch.Preview.Plot.Item.Value, batch.Diagnostics is not null);
        if (Client.IsHosting)
        {
            var player = Client.LocalPlayer;
            uint session = batch.Preview.Plot.Session;
            Context.Scheduler.Post(() =>
            {
                if (Client.ClientWorldSession == session && ReadActiveReach(player, request) is { } reply)
                    Client.Post(() => AcceptActiveOrigin(reply));
            });
        }
        else if (Network.Available && _originChannel is { ReachesServer: true } channel)
            channel.SendToServer(request);
    }

    private void OnGridOriginReply(GridOriginReply reply, NetContext context)
    {
        if (Client.IsRemote && context.Sender.IsServer)
            Client.Post(() => AcceptActiveOrigin(reply));
    }

    private void AcceptActiveOrigin(GridOriginReply reply)
    {
        if (_batch is not { } batch || batch.Id != reply.Batch || batch.Preview.Plot.Session != Client.ClientWorldSession)
            return;
        var prior = batch.Reach;
        batch.Reach = reply.Reach;
        batch.ReachAt = Environment.TickCount64;
        if (batch.Diagnostics is { } trace && (prior is null ||
            prior.Value.Origin.UsesSpark != reply.Reach.Origin.UsesSpark ||
            prior.Value.Origin.Position.DistanceTo(reply.Reach.Origin.Position) >= 0.25 ||
            prior.Value.EstimatedReach != reply.Reach.EstimatedReach))
            TraceSurveyReach(trace, reply.Reach, "Active reach");

        if (batch.Diagnostics is not { } diagnostics)
            return;
        if (reply.CameraDirection is { } direction &&
            (batch.LastAim is not { } previous || System.Numerics.Vector3.Dot(previous, direction) < 0.965f))
        {
            batch.LastAim = direction;
            string body = reply.Character is { } character ? FormattableString.Invariant(
                $"({character.X:0.###}, {character.Y:0.###}, {character.Z:0.###})") : "unavailable";
            diagnostics.Record(FormattableString.Invariant(
                $"Server input camera direction=({direction.X:0.###}, {direction.Y:0.###}, {direction.Z:0.###}); character={body}."));
        }
    }

    private static SurveyReach? FreshOrigin(PlacementBatch batch, long now) =>
        now - batch.ReachAt <= OriginFreshMs ? batch.Reach : null;

    private static bool OutsideActiveReach(PlacementTarget target, SurveyReach? sample) =>
        sample is { EstimatedReach: double limit } reach && reach.Origin.OutsidePlantingReach(target.Position, limit);
}
