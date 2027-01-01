using System.Text.RegularExpressions;
using EmbervaleCultivation;
using Kiln;

internal static class Dev4Checks
{
    internal static void Run(Action<bool, string> check, string? tracePath)
    {
        CheckReachIsolation(check);
        CheckHotbar(check);
        CheckTargetRefresh(check);
        CheckDeferredReach(check);
        CheckOccupancyRecovery(check);
        if (tracePath is not null)
            ReplayTrace(check, tracePath);
    }

    private static void CheckReachIsolation(Action<bool, string> check)
    {
        const string saffron = "T6_Seedling_Saffron";
        const string pine = "T5_Seedling_Pine";
        const string hammer = "Build_Hammer";
        check(PlantableItem.MatchesStockReachSeedling(saffron, saffron, ItemCategory.BuildTools, false),
            "A stock crop seedling matches both registries.");
        check(PlantableItem.MatchesStockReachSeedling(pine, "_" + pine, ItemCategory.BuildTools, false),
            "A tree seedling with the stock debug-name prefix is eligible.");
        check(!PlantableItem.MatchesStockReachSeedling(saffron, hammer, ItemCategory.BuildTools, false) &&
              !PlantableItem.MatchesStockReachSeedling(hammer, hammer, ItemCategory.BuildTools, false),
            "Reach selection excludes hammers even in the same item category.");
        check(!PlantableItem.MatchesStockReachSeedling(saffron, saffron, ItemCategory.Weapons, false) &&
              !PlantableItem.MatchesStockReachSeedling(null, saffron, ItemCategory.BuildTools, false),
            "A conflicting category or missing stock identity has no grant.");
        check(!PlantableItem.MatchesStockReachSeedling(saffron, saffron, ItemCategory.BuildTools, true) &&
              !PlantableItem.MatchesStockReachSeedling(saffron, pine, ItemCategory.BuildTools, false),
            "A clone or replaced definition has no grant from the selected stock id.");
    }

    private static void CheckHotbar(Action<bool, string> check)
    {
        var guard = new PlantingHotbarGuard();
        check(guard.Check(false, true, null, null, 0) == HotbarDecision.Keep, "Disabled hotbar protection never acquires.");
        check(guard.Check(true, false, null, null, 0) == HotbarDecision.Keep, "Idle preview and verification alone do not acquire.");
        check(guard.Check(true, true, null, null, 10) == HotbarDecision.Acquire, "A confirmed pass can acquire once.");
        check(guard.Check(true, true, null, null, 20) == HotbarDecision.Keep, "Refused acquisition is not retried each frame.");
        guard.ObserveOpenInput(350);
        check(guard.Check(true, false, true, null, 500) == HotbarDecision.Keep, "An open session stays active during verification.");
        check(guard.Check(true, true, false, null, 550) == HotbarDecision.Interrupt, "Loss of stock input ownership ends the protected operation.");
        check(guard.Check(true, true, true, null, 950) == HotbarDecision.Interrupt, "Sustained focus or gameplay input loss interrupts the operation.");
        check(guard.Check(false, true, true, null, 520) == HotbarDecision.Release,
            "Selection change, stop and disabling the setting all release a held session.");
        guard.ObserveOpenInput(1600);
        check(guard.Check(true, false, true, 400, 1600) == HotbarDecision.Suspend, "A sustained reach wait releases input.");
        check(guard.Check(true, false, null, 400, 1700) == HotbarDecision.Keep, "An idle paused plot stays unlocked.");
        check(guard.Check(true, true, null, null, 1800) == HotbarDecision.Acquire, "A fresh eligible pass can reacquire after moving.");
    }

    private static void CheckTargetRefresh(Action<bool, string> check)
    {
        var gate = new PlantingTargetRefresh();
        check(gate.Check(PlantingAim.Unknown, CursorRelation.Unavailable, 100, 100, 180, false) == TargetReadiness.Ready,
            "Free-look with no live ground reading keeps ordinary stock target timing.");
        check(gate.Check(PlantingAim.Occupied, CursorRelation.Requested, 190, 185, 190, false) == TargetReadiness.Reapply,
            "Requested-position occupancy receives one refresh.");
        check(gate.Check(PlantingAim.Occupied, CursorRelation.Requested, 210, 210, 211, false) == TargetReadiness.Ready &&
              gate.Reapplied && gate.SawOccupied, "Fresh occupancy can proceed once under native collision enforcement.");
        gate.Reset();
        check(gate.Check(PlantingAim.Occupied, CursorRelation.Previous, 201, 200, 220, false) == TargetReadiness.Reapply,
            "A previous-target reading requests a new cursor application.");
        check(gate.Check(PlantingAim.Occupied, CursorRelation.Previous, 230, 230, 240, false) == TargetReadiness.Wait &&
              gate.Check(PlantingAim.Unknown, CursorRelation.Previous, 305, 230, 305, false) == TargetReadiness.Defer,
            "A demonstrably previous cursor is deferred after a bounded wait.");
        gate.Reset();
        check(gate.Check(PlantingAim.Occupied, CursorRelation.Other, 310, 330, 340, false) == TargetReadiness.Reapply &&
              gate.Check(PlantingAim.Occupied, CursorRelation.Other, 310, 360, 380, false) == TargetReadiness.Wait &&
              gate.Check(PlantingAim.Unknown, CursorRelation.Other, 390, 360, 400, false) == TargetReadiness.Ready,
            "Stale occupancy cannot trigger dispatch, and a fresh clear observation can resume immediately.");
        gate.Reset();
        gate.Check(PlantingAim.Occupied, CursorRelation.Requested, 410, 400, 420, true);
        check(gate.Check(PlantingAim.Occupied, CursorRelation.Requested, 505, 440, 505, true) == TargetReadiness.Defer,
            "Persistent occupancy stops an extra recovery input.");
    }

    private static void CheckDeferredReach(Action<bool, string> check)
    {
        var layout = GridLayout.At(default, new GridSettings(8, 12, 7, 7), 0);
        var positions = layout.Positions();
        var ready = new SurveyCell(0, CellState.MatchingGround, new SurfaceSlope(0, 0));
        var cells = Enumerable.Repeat(ready, 96).ToArray();
        int[] beyond = [0, 1, 12, 24, 36, 48, 60, 72, 73, 84, 85];
        foreach (int index in beyond)
            cells[index] = ready with { State = CellState.OutsideSurvey };
        var pending = GridPlacement.SurveyedBeyondReach(positions, cells).ToArray();
        check(pending.Length == 11 && GridPlacement.Targets(positions, cells, default, null).Length == 85,
            "A surveyed 85-ready/11-outside plot retains all 96 original identities.");
        check(!GridPlacement.SurveyedBeyondReach([default], [new(0, CellState.OutsideSurvey)]).Any(),
            "The broad survey limit has no ground evidence and cannot be admitted automatically.");

        var pace = new PlantingPace();
        const uint batch = 612;
        foreach (var target in GridPlacement.Targets(positions, cells, default, null))
        {
            pace.RecordSubmission(target.Index);
            pace.RecordDispatch(target.Index, 0, 180, true);
            pace.Observe(new PlacementFeedback(batch, (byte)target.Index, PlacementOutcome.Placed), 20);
        }
        var fresh = Enumerable.Repeat(ready, 96).ToArray();
        PlacementTarget[] Admit(bool crops, StockCheck stock, int? count) =>
            GridPlacement.AdmitReachTargets(pending, fresh, pace, crops, stock, count);
        check(Admit(false, StockCheck.Reconciled, 11).Length == 0 &&
              Admit(true, StockCheck.Reconciled, null).Length == 0 &&
              Admit(true, StockCheck.CountMismatch, 11).Length == 0,
            "A movement admission needs an authoritative crop check and positive reconciled seedling availability.");
        check(GridPlacement.AdmitReachTargets(pending, cells, pace, true, StockCheck.Reconciled, 11).Length == 0,
            "Remaining still outside reach permits no automatic attempts.");
        check(Admit(true, StockCheck.Reconciled, 4).Length == 4, "An admission wave respects the remaining selected stack.");
        fresh[0] = ready with { State = CellState.Occupied };
        fresh[1] = ready with { Height = 0.126 };
        fresh[12] = ready with { Slope = null };
        check(Admit(true, StockCheck.Reconciled, 11).Length == 8,
            "Fresh occupancy, changed height and missing surface evidence exclude original targets.");
        foreach (int index in beyond)
            fresh[index] = ready;
        var recovered = Admit(true, StockCheck.Reconciled, 11);
        check(recovered.Select(target => target.Index).SequenceEqual(beyond) &&
              recovered.All(target => target.Position == positions[target.Index]) && pace.ConfirmedCount == 85,
            "Moving within range admits exactly the eleven untouched positions without discarding 85 receipts.");
        pace.SuppressPreviouslyPlaced(0);
        check(Admit(true, StockCheck.Reconciled, 11).All(target => target.Index != 0),
            "A late confirmation from the pinned grid excludes that coordinate from admission.");

        var packet = new SurveyReply(batch, SurveyStatus.Ready, cells, IncludeSlopes: true, ItemDistanceCheckDisabled: true);
        var writer = new NetWriter();
        packet.Encode(writer);
        var reader = new NetReader(writer.WrittenSpan);
        var decoded = SurveyReply.Decode(ref reader);
        check(decoded.ItemDistanceCheckDisabled && decoded.Cells[0] == cells[0] && reader.Remaining == 0,
            "The optional distance bit and beyond-reach ground evidence retain the existing packet format.");
    }

    private static void CheckOccupancyRecovery(Action<bool, string> check)
    {
        var pace = new PlantingPace();
        var positions = Enumerable.Range(0, 6).Select(index => new PlacementTarget(index, new(index, 0, 0))).ToArray();
        var empty = Enumerable.Repeat(new SurveyCell(0, CellState.MatchingGround, new SurfaceSlope(0, 0)), positions.Length).ToArray();
        foreach (var position in positions)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                pace.RecordSubmission(position.Index);
                pace.RecordDispatch(position.Index, 0, 180, true);
            }
        }
        pace.RecordRetryOccupancy(0);
        pace.RecordRetryOccupancy(1);
        check(GridPlacement.OccupancyRecoveryTargets(positions, empty, pace, true, StockCheck.Reconciled, 6).Length == 0,
            "Widespread misses cannot start a third wave of inputs.");
        pace.Observe(new PlacementFeedback(9, 1, PlacementOutcome.Protected), 20);
        pace.Observe(new PlacementFeedback(9, 5, PlacementOutcome.Placed), 20);
        check(GridPlacement.OccupancyRecoveryTargets(positions, empty, pace, true, StockCheck.Reconciled, 6)
                .Select(target => target.Index).SequenceEqual(new[] { 0 }),
            "Only a small, reconciled and still-empty occupancy miss can get one additional attempt.");
        check(GridPlacement.OccupancyRecoveryTargets(positions, empty, pace, true, StockCheck.SlotChanged, 6).Length == 0,
            "A changed stack blocks additional occupancy recovery.");
        pace.RecordSubmission(0);
        check(!pace.CanTryOccupancyRecovery(0), "A previous extra submission prevents another attempt.");
    }

    private sealed class RecordedAttempt(bool retry)
    {
        internal readonly bool Retry = retry;
        internal string? Aim;
        internal bool Placed;
    }

    private static void ReplayTrace(Action<bool, string> check, string path)
    {
        var lines = File.ReadLines(path).Where(line => line.Contains("Grid diagnostics [", StringComparison.Ordinal)).ToArray();
        string[] For(int batch) => lines.Where(line => line.Contains($"Grid diagnostics [{batch}] ", StringComparison.Ordinal)).ToArray();
        var attempts = new List<RecordedAttempt>();
        var spots = new Dictionary<(string Row, string Column), List<RecordedAttempt>>();
        foreach (string line in For(9))
        {
            var request = Regex.Match(line, @"Queued input \d+ at row (\d+), plant (\d+) .*retry=(True|False);");
            var context = Regex.Match(line, @"Target context row (\d+), plant (\d+): (\w+);");
            var receipt = Regex.Match(line, @"Server feedback row (\d+), plant (\d+): Placed; late=\w+; submissions=(\d+)");
            if (request.Success)
            {
                var key = (request.Groups[1].Value, request.Groups[2].Value);
                if (!spots.TryGetValue(key, out var history))
                    spots[key] = history = [];
                var attempt = new RecordedAttempt(request.Groups[3].Value == "True");
                attempts.Add(attempt);
                history.Add(attempt);
            }
            if (context.Success)
                spots[(context.Groups[1].Value, context.Groups[2].Value)][^1].Aim = context.Groups[3].Value;
            if (receipt.Success)
                spots[(receipt.Groups[1].Value, receipt.Groups[2].Value)][int.Parse(receipt.Groups[3].Value) - 1].Placed = true;
        }
        check(attempts.Count == 121 && attempts.Count(attempt => attempt.Placed) == 84 &&
              attempts.Count(attempt => !attempt.Retry && attempt.Placed) == 71,
            "Batch 9 replays 84 confirmations across 121 real attempts and 71 first-pass results.");
        check(attempts.Count(attempt => attempt.Aim == "Occupied") == 40 &&
              attempts.Count(attempt => attempt.Aim == "Occupied" && attempt.Placed) == 7 &&
              attempts.Count(attempt => attempt.Aim == "Unknown" && attempt.Placed) == 77,
            "Trace replay preserves both the occupancy correlation and the seven genuine occupied-state successes.");
        check(attempts.Skip(52).Take(44).Select((attempt, index) => attempt.Placed == (index % 2 == 1)).All(value => value) &&
              attempts.Skip(96).Select((attempt, index) => attempt.Placed == (index % 2 == 0)).All(value => value),
            "The recorded odd/even first-pass and retry alternation is reproducible.");
        check(For(280).Any(line => line.Contains("+21718 ms: Recovery check: 96 unique confirmations", StringComparison.Ordinal)) &&
              For(612).Any(line => line.Contains("85 confirmed ready, 85 planned; 85/96 ready", StringComparison.Ordinal)),
            "The no-retry free-look baseline and 85-target movement baseline match the preserved trace.");
        check(For(612).Count(line => line.Contains("Outside survey reach at", StringComparison.Ordinal)) == 11 &&
              For(619).Any(line => line.Contains("15 confirmed ready, 15 planned", StringComparison.Ordinal)) &&
              For(623).Any(line => line.Contains("2 confirmed ready, 2 planned", StringComparison.Ordinal)),
            "The historical pin recovered the original 15 gaps and ended with the last two.");
    }
}
