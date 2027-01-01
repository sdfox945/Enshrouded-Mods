using EmbervaleCultivation;
using Kiln;

int checks = 0;
void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
    checks++;
}

const uint batchId = 53;
var scope = new PlantingScope(batchId, 42, 123);
Require(scope.IsCurrent(42, 123) && !scope.IsCurrent(42, 124) && !scope.IsCurrent(43, 123),
    "An equipment or world change invalidates the operation.");
Require(scope.Accepts(new PlacementFeedback(batchId, 1, PlacementOutcome.Placed), 42) &&
    !scope.Accepts(new PlacementFeedback(batchId + 1, 1, PlacementOutcome.Placed), 42) &&
    !scope.Accepts(new PlacementFeedback(batchId, 1, PlacementOutcome.Placed), 43),
    "An earlier batch or world cannot confirm a new request.");

var ordered = new PlantingPace();
Require(!ordered.Observe(new PlacementFeedback(batchId, 1, PlacementOutcome.Placed), 0),
    "Unsubmitted spots cannot be completed by feedback.");
ordered.RecordSubmission(1);
ordered.RecordDispatch(1, 16, 180, tracksPlacements: true);
Require(ordered.NextSubmitAt == 196 && !ordered.IsConfirmed(1),
    "A dispatch sets the cadence while the spot stays unresolved.");
ordered.CloseReceiptWindows(220);
Require(ordered.NextSubmitAt == 196 && ordered.ExpiredReceipts == 0,
    "A silent request cannot delay the next input until its receipt deadline.");
ordered.RecordSubmission(2);
Require(ordered.Observe(new PlacementFeedback(batchId, 2, PlacementOutcome.Placed), 220),
    "Authoritative feedback can arrive before the client observes dispatch.");
ordered.RecordDispatch(2, 228, 180, tracksPlacements: true);
ordered.CloseReceiptWindows(266);
Require(ordered.ExpiredReceipts == 1 && ordered.IsConfirmed(2) && ordered.NextSubmitAt == 408,
    "Early and absent receipts leave the cadence unchanged.");
Require(ordered.Observe(new PlacementFeedback(batchId, 1, PlacementOutcome.Placed), 299) &&
    ordered.LateReceipts == 1 && ordered.ExpiredReceipts == 1 &&
    ordered.NextSubmitAt == 408 && ordered.IsConfirmed(1) && !ordered.CanSubmit(1, retry: true),
    "An out-of-order late confirmation prevents a duplicate retry.");
Require(!ordered.Observe(new PlacementFeedback(batchId, 1, PlacementOutcome.Refused), 314) && ordered.IsConfirmed(1),
    "Later refusals cannot revoke a confirmed planting.");
ordered.SuppressPreviouslyPlaced(8);
Require(!ordered.CanSubmit(8, retry: false) && !ordered.IsConfirmed(8),
    "A late result from an earlier pinned pass skips its target without charging the current pass for it.");
ordered.RecordSubmission(4);
Require(!ordered.CanSubmit(4, retry: false) && !ordered.WasDispatched(4) && !ordered.IsConfirmed(4),
    "A cancelled native request is neither a dispatch nor a confirmed planting.");
Require(!GridPlacement.EmptyTargets([new(4, default)], [new(), new(), new(), new(), new(0, CellState.MatchingGround)], ordered).Any(),
    "A native request cancelled before dispatch is excluded from the automatic recovery pass.");

var origin = new WorldPosition(10, 100, 10);
var layout = GridLayout.At(origin, new GridSettings(8, 12, 7, 7), 0);
var positions = layout.Positions();
var ready = positions.Select(point => new SurveyCell(point.Y, CellState.MatchingGround)).ToArray();
var goals = GridPlacement.Targets(positions, ready, origin, null);
Require(goals.Length == 96 && GridPlacement.Targets(positions, ready, origin, 22).Length == 22 &&
    GridPlacement.Targets(positions, ready, origin, 0).Length == 0, "The initial plan respects the selected stack.");

var validationRetry = new VerificationRetry();
Require(!validationRetry.TryDefer(SurveyStatus.Invalid, 100) && validationRetry.TryDefer(SurveyStatus.Busy, 100) &&
    validationRetry.NotBefore == 350 && !validationRetry.TryDefer(SurveyStatus.Busy, 400),
    "One busy response reschedules verification only once without scheduling planting inputs.");
validationRetry.Reset();
Require(validationRetry.NotBefore == 0 && validationRetry.TryDefer(SurveyStatus.Busy, 500),
    "A separate pass gets its own bounded verification deferral.");

// Use one native input and fixed outcome fixtures, but vary dispatch frame times and receipt latency.
long Simulate(PlantingPace pace, PlacementTarget[] pass, int interval, long now, bool recovery,
    Func<int, bool> accept, HashSet<int> worldCrops, string scheduler = "dev.2", bool delayedFeedback = true)
{
    int[] frameMs = [16, 17, 16, 22, 16, 31, 14];
    int frame = 0, adaptiveInterval = interval;
    var oldWindow = new List<(long Dispatch, bool Placed)>(8);
    var pending = new List<(long At, int Index)>();
    long dispatch = now;

    void DeliverThrough(long time)
    {
        foreach (var receipt in pending.Where(receipt => receipt.At <= time).OrderBy(receipt => receipt.At).ToArray())
        {
            pace.Observe(new PlacementFeedback(batchId, (byte)receipt.Index, PlacementOutcome.Placed), receipt.At);
            pending.Remove(receipt);
        }
    }

    foreach (var target in pass)
    {
        DeliverThrough(now);
        if (!pace.CanSubmit(target.Index, recovery))
            continue;
        bool placed = accept(target.Index);
        pace.RecordSubmission(target.Index);
        dispatch = now + frameMs[frame++ % frameMs.Length];
        pace.RecordDispatch(target.Index, dispatch, interval, tracksPlacements: true);
        long receiptAt = dispatch + (delayedFeedback && target.Index % 19 == 0 ? 312 : 16 + target.Index % 31);
        if (placed)
        {
            worldCrops.Add(target.Index);
            pending.Add((receiptAt, target.Index));
        }
        if (scheduler == "0.5.13" && !recovery)
        {
            if (oldWindow.Count < 8)
                oldWindow.Add((dispatch, placed));
            if (oldWindow.Count == 8 && dispatch >= oldWindow[^1].Dispatch + 750)
            {
                int misses = oldWindow.Count(attempt => !attempt.Placed);
                if (misses is >= 2 and < 8 && adaptiveInterval < 300)
                    adaptiveInterval = Math.Min(300, adaptiveInterval + 40);
                oldWindow.Clear();
            }
        }
        long next = scheduler switch
        {
            "0.5.13" => dispatch + adaptiveInterval,
            "dev.1" => Math.Max(now + interval, Math.Min(placed ? receiptAt : long.MaxValue, dispatch + 250)),
            _ => pace.NextSubmitAt
        };
        long nextTick = dispatch;
        while (nextTick < next)
            nextTick += frameMs[frame++ % frameMs.Length];
        now = nextTick;
    }
    DeliverThrough(dispatch + PlantingPace.UnresolvedSettleMs);
    pace.CloseReceiptWindows(dispatch + PlantingPace.UnresolvedSettleMs);
    return now;
}

var full = new PlantingPace();
var crops = new HashSet<int>();
long cleanTime = Simulate(full, goals, 160, 0, false, _ => true, crops, delayedFeedback: false);
Require(crops.Count == 96 && full.ExpiredReceipts == 0 && goals.All(t => full.Submissions(t.Index) == 1),
    "A responsive 96-spot operation completes with one request per spot.");

var partial = new PlantingPace();
crops.Clear();
var grounded = goals.Skip(1).ToArray();
var misses = grounded.Take(38).Select(target => target.Index).ToHashSet();
var persistent = grounded.Take(3).Select(target => target.Index).ToHashSet();
long partialTime = Simulate(partial, grounded, 180, 0, false, index => !misses.Contains(index), crops, delayedFeedback: false);
Require(crops.Count == 57 && partial.ExpiredReceipts == 38, "Grounded fixture reproduces the 57 of 95 first pass.");
var firstSurvey = ready.Select((cell, index) => crops.Contains(index) ? cell with { State = CellState.Occupied } : cell).ToArray();
partial.ObserveCrops(grounded, firstSurvey);
var recovery = GridPlacement.EmptyTargets(grounded, firstSurvey, partial);
Require(recovery.Length == 38, "Recovery selects only dispatched, still-empty, unresolved first-pass spots.");
var harvested = crops.Take(29).ToArray();
foreach (int index in harvested)
    crops.Remove(index);
partialTime = Simulate(partial, recovery, 300, partialTime + PlantingPace.UnresolvedSettleMs, true,
    index => !persistent.Contains(index), crops);
var finalSurvey = ready.Select((cell, index) => crops.Contains(index) ? cell with { State = CellState.Occupied } : cell).ToArray();
partial.ObserveCrops(grounded, finalSurvey);
Require(grounded.Count(target => partial.IsConfirmed(target.Index)) == 92 && crops.Count == 63 &&
    harvested.All(index => partial.Submissions(index) == 1 && partial.IsConfirmed(index)),
    "Rapid growth and mid-batch harvesting leave 92 unique confirmations and 63 visible crops without replanting harvested spots.");
Require(persistent.All(index => partial.Submissions(index) == 2 && !partial.IsConfirmed(index)) &&
    GridPlacement.EmptyTargets(grounded, finalSurvey, partial).Length == 0,
    "A persistent miss gets at most one automatic retry.");

var cropOnly = new PlantingPace();
var target = goals[0];
cropOnly.RecordSubmission(target.Index);
cropOnly.RecordDispatch(target.Index, 10, 160, tracksPlacements: false);
var observed = (SurveyCell[])ready.Clone();
observed[target.Index] = observed[target.Index] with { State = CellState.Occupied };
cropOnly.ObserveCrops([target], observed);
cropOnly.ObserveCrops([target], ready);
Require(cropOnly.IsConfirmed(target.Index) && cropOnly.Outcome(target.Index) == PlacementOutcome.Unknown,
    "A correctly positioned crop observation is durable even without a receipt and after harvesting.");

var initial = new SelectedStack(4, 138);
Require(SelectedStack.Reconcile(initial, new SelectedStack(4, 46), 92) == StockCheck.Reconciled &&
    SelectedStack.Reconcile(initial, new SelectedStack(4, 45), 92) == StockCheck.CountMismatch &&
    SelectedStack.Reconcile(initial, new SelectedStack(5, 46), 92) == StockCheck.SlotChanged &&
    SelectedStack.Reconcile(initial, null, 92) == StockCheck.MissingRead,
    "Stock is compared only within a stable selected slot.");
Require(!PlantingPace.CanRecover(StockCheck.CountMismatch, true) && !PlantingPace.CanRecover(StockCheck.SlotChanged, true) &&
    !PlantingPace.CanRecover(StockCheck.MissingRead, true) && !PlantingPace.CanRecover(StockCheck.Unavailable, false) &&
    PlantingPace.CanRecover(StockCheck.Reconciled, false),
    "Conflicting or missing independent evidence holds a retry.");
var continuation = new GridContinuation(layout);
continuation.Remember(GridPlacement.MarkConfirmed(finalSurvey, grounded, partial), grounded);
continuation.Hold(goals[0]);
var pinned = continuation.KeepConfirmed(ready);
Require(pinned.Count(cell => cell.State == CellState.Occupied) == 92 &&
    pinned.Count(cell => cell.State == CellState.MatchingGround) == 3 &&
    pinned[goals[0].Index].State == CellState.Unverified,
    "Pinned surveys preserve successes and hold uncertain positions while carrying only three ready gaps.");
Require(new GridContinuation(layout).KeepConfirmed(ready).All(cell => cell.State == CellState.MatchingGround),
    "A genuinely new operation can intentionally replant this plot.");

var regular = new VoxelRayHit(origin, 1, 0, 0xff01);
var fertile = regular with { Voxel = 0xff4f };
var dirt = new SpringlandsDirt(1, 79);
Require(GridSoil.Classify(fertile, 1, dirt) == CellState.MatchingGround &&
    GridSoil.Classify(regular, 79, dirt) == CellState.MatchingGround &&
    GridSoil.Classify(fertile, 1) == CellState.DifferentGround, "Mixed tree dirt retains its exact pair.");
var body = new PlacementOrigin(origin);
var spark = new PlacementOrigin(origin with { Y = origin.Y + 10 }, UsesSpark: true);
var edge = origin with { X = origin.X + 15.75 };
Require(body.NearEstimatedReach(edge, 15.813) && !body.OutsidePlantingReach(edge, 15.813) &&
    spark.NearEstimatedReach(edge, spark.PreviewReach(15.813, 0x549801d8)) &&
    Math.Abs(spark.PreviewReach(15.813) - 20.813) < 0.0001 && body.PreviewReach(15.813) == 15.813,
    "Reach caution is distinct from the existing character boundary and Spark preview allowance.");

var aim = new PlantingAimGate();
aim.Observe(PlantingAim.UnsuitableMaterial, 0);
aim.Observe(PlantingAim.Surface, 180);
aim.Observe(PlantingAim.NoUsableGround, 200);
aim.Observe(PlantingAim.NoUsableGround, 519);
Require(aim.BlockedBy == PlantingAim.Unknown, "Short red or no-hit readings do not stall planting.");
aim.Observe(PlantingAim.NoUsableGround, 520);
Require(aim.BlockedBy == PlantingAim.NoUsableGround, "A sustained sky trace pauses further submissions.");
aim.Observe(PlantingAim.Occupied, 600);
aim.Observe(PlantingAim.Surface, 660);
aim.Observe(PlantingAim.Occupied, 720);
Require(aim.BlockedBy == PlantingAim.Unknown, "Flashing occupancy can recover without a continuously blue preview.");
aim.Observe(PlantingAim.UnsuitableMaterial, 800);
aim.Observe(PlantingAim.UnsuitableMaterial, 1120);
aim.Observe(PlantingAim.Unknown, 1200);
aim.Observe(PlantingAim.Unknown, 1700);
Require(aim.BlockedBy == PlantingAim.Unknown, "Loss of an observation does not hold the operation indefinitely.");
Require(!PlantingAimGate.Stalled(60_000, 0, 59_800) && !PlantingAimGate.Stalled(19_999, 0, 0) &&
    PlantingAimGate.Stalled(20_000, 0, 0),
    "The watchdog depends on dispatch progress, not overall batch duration.");

// The recorded 1316 and 1381 coordinates, translated to a local test origin.
var recordedPlot = GridLayout.At(default, new GridSettings(8, 12, 7, 7), 0);
var highSpark = new PlacementOrigin(new WorldPosition(0.221, 18.010, 1.151), UsesSpark: true);
var lowSpark = new PlacementOrigin(new WorldPosition(-0.107, 12.708, 0.491), UsesSpark: true);
var highLimit = highSpark.PreviewReach(15.8125, 0x549801d8);
var lowLimit = lowSpark.PreviewReach(15.8125, 0x549801d8);
var fixturePoints = recordedPlot.Positions();
int[] expectedSpots = [29, 30, 40, 41, 42, 43, 52, 53, 54, 55, 56, 64, 65, 66, 67, 77, 78, 79];
var actualSpots = fixturePoints.Select((at, index) => (at, index))
    .Where(targetPoint => !highSpark.OutsidePlantingReach(targetPoint.at, highLimit))
    .Select(targetPoint => targetPoint.index).ToArray();
Require(actualSpots.SequenceEqual(expectedSpots), "The high Spark model selects the exact 18 planted coordinates in batch 1316.");
Require(fixturePoints.All(at => !lowSpark.OutsidePlantingReach(at, lowLimit)),
    "Lowering the Spark on the same 96 coordinates makes the entire field reachable.");
Require(spark.PreviewReach(19, 0x549801d8) == 24 && highSpark.PreviewReach(15.8125, 0x978b7537) == 20.8125,
    "The measured cap applies only to the matching stock saffron profile.");

var rowOrder = GridPlacement.Serpentine(goals, layout.Settings.Columns);
Require(rowOrder.Select(targetPoint => targetPoint.Index).Order().SequenceEqual(goals.Select(targetPoint => targetPoint.Index).Order()) &&
    rowOrder.Zip(rowOrder.Skip(1), (a, b) => a.Position.DistanceTo(b.Position)).Max() <= 1.751,
    "Full row traversal preserves all coordinates and replaces cross-field jumps with adjacent moves.");
var partialOrder = GridPlacement.Serpentine(goals.Take(11), layout.Settings.Columns);
Require(partialOrder.Length == 11 && partialOrder.All(targetPoint => goals.Take(11).Contains(targetPoint)),
    "Traversal changes order without changing the selected-stack subset.");

var legacy = new SurveyReply(1, SurveyStatus.Ready, ready, Seedlings: 138);
var writer = new NetWriter();
legacy.Encode(writer);
Require(writer.WrittenSpan.Length == 13 + 9 * ready.Length, "Legacy channels retain the exact original reply size.");
var modern = legacy with { Reach = new SurveyReach(spark, 20.813), SelectedSlot = 4 };
writer = new NetWriter();
modern.Encode(writer);
var reader = new NetReader(writer.WrittenSpan);
var roundTrip = SurveyReply.Decode(ref reader);
Require(roundTrip.Stock == initial && modern.Reach == roundTrip.Reach && reader.Remaining == 0 &&
    roundTrip.Cells.SequenceEqual(ready), "Opt-in diagnostics and selected-slot evidence round-trip.");
var reachPacket = new GridOriginReply(2523, new SurveyReach(lowSpark, lowLimit));
var smallWriter = new NetWriter();
reachPacket.Encode(smallWriter);
var smallReader = new NetReader(smallWriter.WrittenSpan);
Require(GridOriginReply.Decode(ref smallReader) == reachPacket && smallReader.Remaining == 0 &&
    smallWriter.WrittenSpan.Length == 37, "Movement polling needs one compact authoritative origin sample per response.");
var aimPacket = reachPacket with { Character = origin, CameraDirection = System.Numerics.Vector3.UnitZ };
var aimWriter = new NetWriter();
aimPacket.Encode(aimWriter);
var aimReader = new NetReader(aimWriter.WrittenSpan);
Require(GridOriginReply.Decode(ref aimReader) == aimPacket && aimReader.Remaining == 0,
    "Opt-in telemetry carries character position and authoritative input camera direction separately.");
var testSlope = SurfaceSlope.FromRise(0.10, -0.04);
var slopedCells = (SurveyCell[])ready.Clone();
slopedCells[0] = ready[0] with { Slope = testSlope };
var slopedReply = modern with { Cells = slopedCells, IncludeSlopes = true };
var slopedWriter = new NetWriter();
slopedReply.Encode(slopedWriter);
var slopedReader = new NetReader(slopedWriter.WrittenSpan);
var surfaces = SurveyReply.Decode(ref slopedReader);
Require(surfaces.Cells[0].Slope == testSlope && surfaces.Cells[1].Slope is null &&
    testSlope.Normal is { X: < 0, Y: > 0, Z: > 0 } && slopedReader.Remaining == 0 &&
    slopedWriter.WrittenSpan.Length == SurveyReply.MaximumSlopedReplyBytes,
    "Negotiated per-spot terrain slopes are bounded and avoid forcing an upward normal onto sloped ground.");
var slopeQuery = new SurveyRequest(23, 0x549801d8, 39, layout, SurveyMode.Confirm, IncludeSlopes: true);
var slopeQueryWriter = new NetWriter();
slopeQuery.Encode(slopeQueryWriter);
var slopeQueryReader = new NetReader(slopeQueryWriter.WrittenSpan);
Require(SurveyRequest.Decode(ref slopeQueryReader) == slopeQuery && slopeQueryReader.Remaining == 0,
    "Only a negotiated request opts in to slope data while preserving the survey footprint.");

int[] firstMissOrder =
[
    1, 8, 10, 12, 14, 15, 19, 21, 24, 26, 28, 31, 33, 36, 37, 40, 42, 44, 47, 49,
    51, 53, 55, 57, 60, 62, 65, 68, 70, 73, 75, 78, 80, 81, 83, 85, 88, 91, 92, 93
];
int[] persistentOrder = [15, 33, 80, 81, 88, 92, 93];
var observedMisses = firstMissOrder.Select(index => goals[index].Index).ToHashSet();
var observedPersistent = persistentOrder.Select(index => goals[index].Index).ToHashSet();
foreach (string scheduler in new[] { "0.5.13", "dev.1", "dev.2" })
{
    var model = new PlantingPace();
    var planted = new HashSet<int>();
    long firstTime = Simulate(model, goals, 180, 0, false, index => !observedMisses.Contains(index), planted, scheduler);
    var snapshot = ready.Select((cell, index) => planted.Contains(index) ? cell with { State = CellState.Occupied } : cell).ToArray();
    model.ObserveCrops(goals, snapshot);
    var retry = GridPlacement.EmptyTargets(goals, snapshot, model);
    Require(planted.Count == 56 && retry.Length == 40, $"{scheduler} uses the same first-pass outcome evidence.");
    long total = Simulate(model, retry, 300, firstTime + PlantingPace.UnresolvedSettleMs, true,
        index => !observedPersistent.Contains(index), planted, scheduler);
    Require(planted.Count == 89, $"{scheduler} uses the same final outcome fixture.");
    if (scheduler == "dev.2")
        Require(model.LateReceipts > 0 && model.ExpiredReceipts >= 47,
            "Late feedback remains usable alongside silent first-pass and recovery requests.");
    Console.WriteLine($"Trace replay {scheduler}: first send window {firstTime} ms, modeled total {total} ms, recovered 33 of 40.");
}

Require(cleanTime < 20_000, "The responsive simulation is under 20 seconds before world surveys.");
Dev4Checks.Run(Require, args.FirstOrDefault());
Dev6Checks.Run(Require, args.Skip(1).FirstOrDefault());
Dev7Checks.Run(Require, args.Skip(2).FirstOrDefault());
PanelChecks.Run(Require, args.Skip(3).FirstOrDefault());
Console.WriteLine($"Passed {checks} planting reliability checks. Simulated send windows: clean 96/96 {cleanTime} ms; 38-miss recovery {partialTime} ms. World surveys and native gameplay are outside this simulation.");
