using System.Buffers.Binary;
using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private sealed record PlacementWatch(uint BatchId, uint Item, uint PlayerHandle, ulong JoinedStep,
        PlacementTarget[] Targets, long ExpiresAt, Action<PlacementFeedback> Send, bool Trace)
    {
        internal int UnmatchedLogged;
    }

    private readonly Dictionary<EntityId, PlacementWatch> _placementWatches = [];
    private IDisposable? _placementFeedbackSubscription;

    private bool EnsurePlacementFeedback()
    {
        if (_placementFeedbackSubscription is not null)
            return true;
        if (!Capabilities.Is("kiln.gameplay") ||
            !(Capabilities.Is("gameplay.build_hooks") || Capabilities.Is("gameplay.build")))
            return false;

        try
        {
            _placementFeedbackSubscription = Events.On<BuildEvent>(OnGridPlacement);
            return true;
        }
        catch (KilnUnavailableException)
        {
            // The hooks can still be coming online. Try again when a world confirms a grid.
            return false;
        }
    }

    private bool WatchPlacements(Survey survey)
    {
        if (survey.Feedback is not { } send || !EnsurePlacementFeedback() ||
            !Players.Available || Players.Find(survey.Player) is not { } player)
            return false;

        // Track only original grid coordinates with actual ground evidence, including those
        // checked just outside item reach. The client ledger still accepts feedback only after submission.
        var targets = GridPlacement.Targets(survey.Positions, survey.Cells, survey.Request.Layout.Anchor, seedlings: null)
            .Concat(GridPlacement.SurveyedBeyondReach(survey.Positions, survey.Cells)).ToArray();
        if (targets.Length == 0)
            return false;

        _placementWatches[survey.Player] = new PlacementWatch(survey.Request.Id, survey.Request.Item, player.Handle,
            player.JoinedStep, targets, Environment.TickCount64 + 120_000, send, survey.Request.TraceReach);
        return true;
    }

    private void OnGridPlacement(BuildEvent evt)
    {
        if (evt.Kind != BuildKind.PlaceProp || !_placementWatches.TryGetValue(evt.Player, out var watch) ||
            evt.ItemId != watch.Item)
            return;

        if (Environment.TickCount64 >= watch.ExpiresAt || !Players.Available ||
            Players.Find(evt.Player) is not { } player || player.Handle != watch.PlayerHandle || player.JoinedStep != watch.JoinedStep)
        {
            _placementWatches.Remove(evt.Player);
            return;
        }

        var outcome = evt.Outcome switch
        {
            BuildOutcome.Done => PlacementOutcome.Placed,
            BuildOutcome.DeniedByZone or BuildOutcome.DeniedByObject => PlacementOutcome.Protected,
            _ => PlacementOutcome.Refused
        };
        foreach (var target in watch.Targets)
        {
            if (!GridPlacement.MatchesPlacement(target.Position, evt.Position))
                continue;

            watch.Send(new PlacementFeedback(watch.BatchId, (byte)target.Index, outcome));
            return;
        }
        // An ordinary placement by this player can also occur during the observation window.
        // Never credit an unmatched event to a requested grid spot.
        if (watch.Trace && watch.UnmatchedLogged < 8)
        {
            watch.UnmatchedLogged++;
            var nearest = watch.Targets.MinBy(target => target.Position.DistanceTo(evt.Position));
            Log.Info(FormattableString.Invariant($"Grid diagnostics [{watch.BatchId}] unmatched native placement: item=0x{evt.ItemId:x8}, outcome={evt.Outcome}, observed=({evt.Position.X:0.###}, {evt.Position.Y:0.###}, {evt.Position.Z:0.###}), nearest grid index={nearest.Index}, distance={nearest.Position.DistanceTo(evt.Position):0.###} m."));
        }
    }

    private static SelectedStack? ReadSelectedStock(EntityId player, uint item)
    {
        if (!GameTypes.Available || !Capabilities.Is("kiln.world") || !Items.Available)
            return null;

        try
        {
            if (Capabilities.Is("kiln.rules") && Rules.Of(player).BuildCost != 1)
                return null;

            // Use the actual selected slot across the two action bars, not the total for this item in the backpack.
            var selection = Reflected.Component(player, "SlotSelection");
            if (selection is null || ReadSlotNumber(selection["actionbarSlotSelection.index"]) is not uint index || index >= 16 ||
                ReadSlotNumber(selection[$"actionbarEntityIds[{index >> 3}]"]) is not uint inventory || inventory == 0 ||
                Items.Read(player) is not { Initialized: true } contents)
                return null;

            var slotId = SlotId.Of(new EntityId(inventory), (int)(index & 7));
            ulong slotKey = ((ulong)inventory << 4) | index;
            foreach (var slot in contents.Slots)
            {
                if (slot.Slot == slotId)
                    return slot.IsEmpty ? new SelectedStack(slotKey, 0) : slot.Item.Value == item
                        ? new SelectedStack(slotKey, Math.Clamp(slot.Count, 0, ushort.MaxValue)) : null;
            }
        }
        catch (Exception failure) when (failure is ArgumentException or NotSupportedException or KilnUnavailableException)
        {
            // When a build cannot report the exact slot, leave the count unknown and use normal planting.
        }
        return null;
    }

    private static uint? ReadSlotNumber(object? value) => value switch
    {
        ulong number when number <= uint.MaxValue => (uint)number,
        long number when number is >= 0 and <= uint.MaxValue => (uint)number,
        ReflectedValue field when field.Bytes is { Length: 4 } bytes => BinaryPrimitives.ReadUInt32LittleEndian(bytes),
        ReflectedValue field when field.Bytes is { Length: 1 } bytes => bytes[0],
        _ => null
    };
}
