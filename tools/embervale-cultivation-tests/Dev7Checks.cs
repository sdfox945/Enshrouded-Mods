using EmbervaleCultivation;
using Kiln;

internal static class Dev7Checks
{
    internal static void Run(Action<bool, string> check, string? tracePath)
    {
        var beet = new GridSettings(8, 12, 6, 6);
        check(GroundActionPolicy.OnFoot(false,false,false) && !GroundActionPolicy.OnFoot(null,false,false) &&
            !GroundActionPolicy.OnFoot(true,false,false) && !GroundActionPolicy.OnFoot(false,true,false) &&
            !GroundActionPolicy.OnFoot(false,false,true), "Unknown mode, Spark, sitting and death cannot acquire an action hold.");
        check(GroundActionPolicy.PermitSample(true,true,true,true,false,100,250) &&
            !GroundActionPolicy.PermitSample(true,true,true,true,true,100,250) &&
            !GroundActionPolicy.PermitSample(true,true,true,true,null,100,250) &&
            !GroundActionPolicy.PermitSample(true,true,true,true,false,250,250),
            "Spark, missing authority and stale samples restore native input.");
        check(!GroundActionPolicy.PermitSample(false,true,true,true,false,100,250) &&
            !GroundActionPolicy.PermitSample(true,false,true,true,false,100,250) &&
            !GroundActionPolicy.PermitSample(true,true,false,true,false,100,250) &&
            !GroundActionPolicy.PermitSample(true,true,true,false,false,100,250),
            "Interruption and item, player or world replacement cannot inherit a hold.");
        check(beet.Valid && beet.Count == 96 && beet.Width == 16.5 && beet.Depth == 10.5, "Beet grid center span.");
        var wider = beet with { PlantSpacing = 7, RowSpacing = 7 };
        check(wider.Width == 19.25 && wider.Depth == 12.25, "Wider grid span.");
        check((beet with { RowSpacing = 7 }).Depth == 12.25, "Independent row spacing.");
        check((beet with { Rows = 1 }).Depth == 0 && (beet with { Columns = 1 }).Width == 0,
            "A single axis has zero center span.");
        check(new GridSettings(1, 1, 7, 6).Count == 1 && !new GridSettings(10, 10, 8, 8).Valid &&
            !new GridSettings(20, 20, 6, 6).Valid, "Existing capacity limits apply.");
        var rotated = GridLayout.At(new WorldPosition(10, 5, 7), beet, 1);
        check(rotated.Settings.Width == beet.Width && rotated.Settings.Depth == beet.Depth, "Pinned and rotated dimensions are local.");
        check(beet.WithMinimumClearance(2).Width == 22, "Auto spacing changes effective width.");
        var gate = new PlantingTargetRefresh();
        check(gate.Check(PlantingAim.Unknown, CursorRelation.Other, 100, 80, 100, false, true) == TargetReadiness.Ready,
            "Healthy grounded targeting does not wait for camera alignment.");
        check(gate.Check(PlantingAim.Occupied, CursorRelation.Other, 101, 80, 101, false, true) == TargetReadiness.Reapply &&
            gate.Check(PlantingAim.Occupied, CursorRelation.Other, 140, 120, 140, false, true) == TargetReadiness.Wait &&
            gate.Check(PlantingAim.Occupied, CursorRelation.Other, 190, 120, 190, false, true) == TargetReadiness.Defer,
            "Wrong-position occupied readings get one bounded refresh and no speculative placement.");
        check(gate.Check(PlantingAim.Occupied, CursorRelation.Other, 195, 120, 195, false, false) == TargetReadiness.Ready &&
            gate.Check(PlantingAim.Surface, CursorRelation.Requested, 196, 120, 196, false, true) == TargetReadiness.Ready,
            "Spark and fresh clear grounded observations keep their existing path.");
        if (tracePath is null)
            return;
        var evidence = File.ReadLines(tracePath).Where(line => line.Contains("Grid diagnostics [645]")).ToArray();
        check(evidence.Any(line => line.Contains("66 unique confirmations; stock=CountMismatch; net slot decrease=71")) &&
            evidence.Count(line => line.Contains("Queued input ")) == 96, "Batch 645 retained thirty unresolved spots without a retry.");
        check(!PlantingPace.CanRecover(SelectedStack.Reconcile(new(1,9206), new(1,9135),66), true),
            "Placement receipts cannot override the five-seedling discrepancy.");
    }
}
