using EmbervaleCultivation;
using Kiln;

internal static class Dev6Checks
{
    internal static void Run(Action<bool, string> require, string? trace)
    {
        var startup = new ReachInitialization();
        require(startup.NextAt == 0, "A persisted or reloaded enabled setting can start immediately.");
        startup.Throttle(50);
        require(startup.NextAt == 1050, "Unavailable prerequisites throttle checks without consuming the scan window.");
        require(startup.Retry(20_000, complete: false) && startup.NextAt == 21_000,
            "An available but empty or incomplete catalog schedules another scan.");
        require(startup.Retry(21_000, complete: true) && startup.Retry(23_000, complete: true) &&
            !startup.Retry(24_000, complete: true), "A usable catalog gets a bounded settling window.");
        startup.Reset();
        require(startup.Retry(0, complete: false) && !startup.Retry(30_000, complete: false),
            "Persistent unavailability ends the scan cycle without a frame-by-frame retry.");
        startup.Reset();
        require(startup.NextAt == 0 && startup.Retry(120_000, complete: true),
            "A new world, registry generation or confirmed stock selection can re-arm discovery.");

        var wait = new GridVerificationWait(100);
        var far = new PlacementOrigin(new WorldPosition(80, 10, 0), UsesSpark: true);
        var near = new PlacementOrigin(new WorldPosition(4, 10, 0), UsesSpark: true);
        require(!wait.TryProbe(1599, near, default) && !wait.TryProbe(2000, far, default),
            "Verification is throttled and never surveys while the authoritative origin is far away.");
        require(wait.TryProbe(2000, near, default) && !wait.TryProbe(3450, near, default),
            "Returning within range schedules one authoritative probe promptly.");
        require(!wait.Expired(30099) && wait.Expired(30100) && !wait.TryProbe(30100, near, default),
            "The automatic verification window ends after 30 seconds.");
        require(wait.ShouldPin(30100, true) && wait.ShouldPin(5000, false) && !wait.ShouldPin(5000, true),
            "A late reply or changed selection switches to passive review before a retry can begin.");
        require(GridVerificationWait.MayWait(SurveyStatus.OutsideRange, true, true, StockCheck.MissingRead) &&
            GridVerificationWait.MayWait(SurveyStatus.Unavailable, false, true, StockCheck.Unavailable) &&
            GridVerificationWait.MayWait(SurveyStatus.Invalid, true, true, StockCheck.MissingRead) &&
            !GridVerificationWait.MayWait(SurveyStatus.Invalid, false, true, StockCheck.MissingRead),
            "Unavailable observations are deferred while invalid requests require actual distance evidence.");
        require(!GridVerificationWait.MayWait(SurveyStatus.Ready, false, true, StockCheck.CountMismatch) &&
            !GridVerificationWait.MayWait(SurveyStatus.OutsideRange, true, true, StockCheck.SlotChanged),
            "A changed stack cannot trigger automatic recovery.");

        var layout = GridLayout.At(default, new GridSettings(1, 3, 7, 7), 0);
        var targets = layout.Positions().Select((point, index) => new PlacementTarget(index, point)).ToArray();
        var continuation = new GridContinuation(layout);
        var clear = new SurveyCell(0, CellState.MatchingGround, new SurfaceSlope(0, 0));
        SurveyCell[] fresh = [clear, clear, clear];
        continuation.Confirm(targets[0]);
        continuation.Hold(targets[1]);
        continuation.Hold(targets[2]);
        require(continuation.KeepConfirmed(fresh).Select(cell => cell.State).SequenceEqual(
            new[] { CellState.Occupied, CellState.Unverified, CellState.Unverified }),
            "A passive pinned grid keeps known plants and unverified attempts at their original coordinates.");
        continuation.ReleaseVerifiedHold(targets[1], clear with { Height = 0.4 });
        continuation.ReleaseVerifiedHold(targets[2], clear with { State = CellState.Unavailable });
        require(continuation.HasUnverified && continuation.KeepConfirmed(fresh)[1].State == CellState.Unverified,
            "Changed heights and unavailable terrain cannot clear held placements.");
        continuation.ReleaseVerifiedHold(targets[1], clear);
        continuation.ReleaseVerifiedHold(targets[0], clear);
        continuation.Confirm(targets[2]);
        require(!continuation.HasUnverified && continuation.KeepConfirmed(fresh).Select(cell => cell.State).SequenceEqual(
            new[] { CellState.Occupied, CellState.MatchingGround, CellState.Occupied }),
            "Fresh ground can clear an eligible hold and late confirmations remain ineligible.");
        var pace = new PlantingPace();
        pace.RecordSubmission(0);
        pace.RecordDispatch(0, 0, 180, true);
        pace.Observe(new PlacementFeedback(551, 0, PlacementOutcome.Placed), 2100);
        pace.RecordSubmission(1);
        pace.RecordDispatch(1, 200, 180, true);
        require(GridPlacement.EmptyTargets(targets, fresh, pace).Select(target => target.Index).SequenceEqual(new[] { 1 }) &&
            SelectedStack.Reconcile(new SelectedStack(1, 101), new SelectedStack(1, 100), pace.ConfirmedCount) == StockCheck.Reconciled &&
            SelectedStack.Reconcile(new SelectedStack(1, 101), new SelectedStack(1, 99), pace.ConfirmedCount) == StockCheck.CountMismatch,
            "Delayed recovery retries only a fresh empty dispatched spot after exact stack reconciliation.");

        if (trace is null)
            return;
        var evidence = File.ReadLines(trace).Where(line => line.Contains("Grid diagnostics [551]", StringComparison.Ordinal)).ToArray();
        require(evidence.Any(line => line.Contains("native distance check disabled", StringComparison.Ordinal)) &&
            evidence.Any(line => line.Contains("Invalid; cells=0", StringComparison.Ordinal)) &&
            evidence.Any(line => line.Contains("93 unique confirmations; stock=MissingRead", StringComparison.Ordinal)),
            "Batch 551 demonstrates a native reach waiver, 93 confirmations and unavailable final verification.");
    }
}
