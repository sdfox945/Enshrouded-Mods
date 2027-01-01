using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private bool IsPlacementWorld(uint session) => Client.InGame && Client.ClientWorldSession == session && !_clientPlayer.IsNone &&
        (Client.LocalPlayer.IsNone || Client.LocalPlayer == _clientPlayer);

    private void BeginVerificationWait(PlacementBatch batch, long now, SurveyStatus status, int filled)
    {
        if (batch.VerificationWait is not null)
            return;
        batch.VerificationWait = new GridVerificationWait(now);
        batch.WaitedForVerification = true;
        batch.AwaitingRecoveryReach = null;
        ResumeBatch(batch, now);
        ReleaseHotbar(batch, "waiting for verification");
        ReleaseGroundActions(batch, "waiting for verification");
        ReleasePlantingCursor(batch);
        batch.Diagnostics?.RecordImportant($"Delayed verification ({status}): {filled} confirmed, " +
            $"{batch.OriginalTargets.Length - filled} unresolved. Cursor and hotbar released.");
        Hud.Toast($"{filled} of {batch.OriginalTargets.Length} planted. Return closer to verify the remaining spots.");
    }

    private static void EndVerificationWait(PlacementBatch batch, long now, string reason)
    {
        if (batch.VerificationWait is not { } wait)
            return;
        batch.VerificationWait = null;
        var elapsed = now - wait.StartedAt;
        batch.VerificationWaitMs += elapsed;
        batch.VerificationResumedAt = now;
        batch.HotbarGuard = new PlantingHotbarGuard();
        batch.Diagnostics?.RecordImportant($"Delayed verification ended after {elapsed} ms: {reason}.");
    }

    private void AdvanceVerificationWait(PlacementBatch batch, long now, bool sameSelection)
    {
        var wait = batch.VerificationWait!;
        var plot = batch.Preview.Plot;
        if (wait.ShouldPin(now, sameSelection))
        {
            _pending = null;
            PinVerificationWait(batch, now, sameSelection);
            CheckBatchResult(batch, new SurveyReply(batch.Id, SurveyStatus.Unavailable, []));
            return;
        }

        RequestActiveOrigin(batch, now);
        ShowOverlay(plot.Layout.Settings, $"{batch.Pace.ConfirmedCount}/{batch.OriginalTargets.Length} planted",
            "Return closer to verify  ·  G + Backspace to stop");
        if (_pending is { } pending)
        {
            if (now < pending.Deadline)
                return;
            _pending = null;
            batch.Diagnostics?.Record($"Delayed survey {pending.Id} timed out.");
        }
        if (wait.TryProbe(now, FreshOrigin(batch, now)?.Origin, batch.Preview.DisplayLayout!.Value.Anchor))
            RequestSurvey(batch.Preview, SurveyMode.CheckBatch);
    }

    private static void PinVerificationWait(PlacementBatch batch, long now, bool sameSelection)
    {
        batch.PreserveOnStop = true;
        batch.YieldToPinned = true;
        batch.SelectionInterrupted = !sameSelection;
        EndVerificationWait(batch, now, sameSelection ? "timed out; grid left pinned" : "item changed; grid left pinned");
    }

    private void InterruptForMenu()
    {
        if (_batch is not { } batch || !IsPlacementWorld(batch.Preview.Plot.Session))
        {
            if (_batch is not null || _pending is not null || _preview is not null || _overlay is not null)
                ClearPreview("Client left active play.", keepPinned: IsPlacementWorld(_clientSession));
            return;
        }

        var now = Environment.TickCount64;
        bool wasWaiting = batch.VerificationWait is not null;
        EndVerificationWait(batch, now, "menu opened; grid left pinned");
        batch.PreserveOnStop = true;
        batch.YieldToPinned = true;
        _pending = null;
        ReleaseHotbar(batch, "menu opened");
        ReleaseGroundActions(batch, "menu opened");
        ReleasePlantingCursor(batch);
        if (batch.Request is { } request)
        {
            int index = batch.Pass[batch.NextInPass].Index;
            var previous = request.State;
            bool cancelled = request.Cancel();
            var state = request.State;
            if (state == BuildingInputState.Dispatched)
            {
                batch.Pace.RecordDispatch(index, now, batch.Interval, batch.TracksPlacements);
                batch.Diagnostics?.RecordAttempt(index, batch.QueuedAim, batch.Retrying, now);
                batch.SentTotal++;
                if (batch.Retrying)
                    batch.RetryRequests++;
            }
            else if (previous == BuildingInputState.Pressed || (!cancelled && state is BuildingInputState.Queued or BuildingInputState.Pressed))
                batch.UnsettledInput = (index, now);
            batch.Request = null;
        }
        batch.Diagnostics?.RecordImportant("Active planting stopped for the menu. Further planting requires explicit confirmation.");
        if (batch.SentTotal > 0 || batch.UnsettledInput is not null || wasWaiting || batch.Pace.ConfirmedCount > 0)
            CheckBatchResult(batch, new SurveyReply(batch.Id, SurveyStatus.Unavailable, []));
        else
            ClearPreview("Menu opened before planting dispatched.", keepPinned: true);
    }

    private void ReconcilePinnedGrid(PinnedGrid pinned, SurveyReply reply)
    {
        var review = pinned.Review!;
        if (!reply.CropsChecked)
            return;

        review.Pace.ObserveCrops(review.OriginalTargets, reply.Cells);
        var stock = SelectedStack.Reconcile(review.StartingStock, reply.Stock, review.Pace.ConfirmedCount);
        foreach (var target in review.OriginalTargets)
        {
            if (review.Pace.IsConfirmed(target.Index))
                pinned.Continuation.Confirm(target);
            else if (stock == StockCheck.Reconciled && !review.Pace.SkipPlacement(target.Index))
                pinned.Continuation.ReleaseVerifiedHold(target, reply.Cells[target.Index]);
        }
        pinned.Continuation.Remember(reply.Cells, review.OriginalTargets);
        if (!pinned.Continuation.HasUnverified)
            _pinnedGrid = pinned with { Review = null };
        if (DiagnosticsEnabled)
            Log.Info($"Pinned grid verification: {review.Pace.ConfirmedCount} confirmed, stock={stock}, " +
                $"unverified spots remain={pinned.Continuation.HasUnverified}.");
    }
}
