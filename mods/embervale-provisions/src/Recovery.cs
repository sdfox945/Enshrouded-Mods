using System.Text.Json;
using Kiln;

namespace EmbervaleProvisions;

public sealed partial class EmbervaleProvisionsMod
{
    private const string LegacyId = "embervale-provisions-m1";
    private const string JournalKey = "migration-plan-v1";
    private sealed record LegacySource(PlayerStorage Storage, ExtraEquipmentSlot Equipment, string Book);
    private readonly Dictionary<Guid, (CharacterKey Owner, LegacySource? Source)> _imports = [];

    private void ReceiveBook(ImcMessage message)
    {
        if (message.Sender == LegacyId &&
            message.Payload is ValueTuple<Guid, CharacterKey, PlayerStorage, ExtraEquipmentSlot, string> data &&
            _imports.TryGetValue(data.Item1, out var pending) && pending.Owner == data.Item2 &&
            data.Item3.FullKey == LegacyId + ":reserve" && data.Item4.FullId == LegacyId + ":provisions-bag")
            _imports[data.Item1] = (pending.Owner, new(data.Item3, data.Item4, data.Item5));
    }

    private static bool Safe(PlayerStorageStatus status) =>
        status is { Restored: true, Paired: true, Parked: 0, Quarantined: 0 };

    private static LegacyStack[]? ReadPlan(EntityId actor, PlayerStorage storage)
    {
        if (!Safe(storage.Status(actor)) || storage.Slots != ReserveSlots ||
            storage.Read(actor) is not { Initialized: true } contents) return null;
        var result = new List<LegacyStack>();
        for (int i = 0; i < ReserveSlots; i++)
        {
            var id = ReserveAccess.At(contents, i);
            var cell = SlotIn(contents, id);
            if (cell is null) return null;
            if (cell.IsEmpty) continue;
            if (!IsProvision(cell) || cell.IsGear || cell.IsBroken) return null;
            result.Add(new(i, cell.Item.Value, cell.Count));
        }
        return result.ToArray();
    }

    private async Task<string> ImportLegacy(EntityId actor, CharacterKey owner, int epoch)
    {
        if (!Mods.IsLoaded(LegacyId) || !Items.CheckedMovesAvailable || _reserve is null || _equipment is null ||
            !Capabilities.Is("kiln.saves")) return "Recovery requires the M1 recovery reader and paired storage.";
        if (CharacterData.Contains(owner, "meals-v1"))
            return Book(owner)?.Imported == true ? "Already imported. Check the reserve and remove the reader." :
                "Existing meal data found. Restore the pre-import copy before retrying.";
        Guid request = Guid.NewGuid();
        _imports.Add(request, (owner, null));
        try
        {
            if (!Mods.Send(LegacyId, "read-book", (request, owner))) return "The M1 reader is unavailable.";
            for (int i = 0; i < 60 && _imports.TryGetValue(request, out var waiting) && waiting.Source is null; i++)
                await Context.Scheduler.NextTick();
            if (!Owns(actor, owner, epoch) || !_imports.TryGetValue(request, out var reply) || reply.Source is not { } legacy)
                return "M1 data unavailable. Check the matching character and reader.";
            MealBook? original = JsonSerializer.Deserialize<MealBook>(legacy.Book);
            if (original is null || !original.Valid() || original.Imported ||
                original.Favorites.Concat(original.Loadouts.Values.SelectMany(items => items)).Concat(original.LastComplete)
                    .Any(id => !Catalog.ContainsKey(id)) ||
                !Safe(legacy.Equipment.Status(actor)) || !Safe(_equipment.Status(actor)))
                return "Unrecognized M1 data or equipment is still pairing. Recovery paused.";
            if (legacy.Equipment.Equipped(actor) is not null)
                return "Unequip the M1 bag into the backpack before importing.";
            if (_equipment.Equipped(actor) is not null)
                return "Unequip the new bag before importing.";
            var old = legacy.Storage;
            var source = ReadPlan(actor, old);
            var target = ReadPlan(actor, _reserve);
            if (source is null || target is null)
                return "Check both reserves for parked, unpaired or unsupported items.";
            string identity = owner.ToString();
            if (!CharacterData.TryGet<RecoveryPlan>(owner, JournalKey, out var plan))
            {
                if (target.Length != 0 || CharacterData.Contains(owner, JournalKey))
                    return "Destination occupied or recovery record unreadable. Import stopped.";
                plan = new RecoveryPlan(identity, source);
                CharacterData.Set(owner, JournalKey, plan);
            }

            foreach (var entry in source)
            {
                if (!Owns(actor, owner, epoch) || !Safe(legacy.Equipment.Status(actor)) || !Safe(_equipment.Status(actor)) ||
                    legacy.Equipment.Equipped(actor) is not null || _equipment.Equipped(actor) is not null ||
                    ReadPlan(actor, old) is not { } left ||
                    ReadPlan(actor, _reserve) is not { } right || !plan.Matches(identity, left, right))
                    return "Recovery paused. The character or one of the reserves changed.";
                var from = old.EntityOf(actor);
                var to = _reserve.EntityOf(actor);
                var cell = Live(from, old.Slot(actor, entry.Index));
                var spot = Live(to, _reserve.Slot(actor, entry.Index));
                if (cell is null || cell.Item.Value != entry.Item || cell.Count != entry.Count ||
                    spot is not { IsEmpty: true } || !IsProvision(cell)) return "Recovery paused. Slot changed.";
                var moved = await Items.MoveChecked(from, cell, to, entry.Count, spot);
                if (!moved.Succeeded || !Owns(actor, owner, epoch))
                    return "Recovery paused. Check both inventories before resuming.";
            }
            if (!Owns(actor, owner, epoch) || ReadPlan(actor, old) is not { Length: 0 } ||
                ReadPlan(actor, _reserve) is not { } final || !plan.Matches(identity, [], final) ||
                CharacterData.Contains(owner, "meals-v1"))
                return "Recovery needs reconciliation. Keep the original backup.";
            original.Imported = true;
            Save(owner, original);
            return $"Recovered {final.Length} stacks and meal preferences. Verify after rejoining, then remove the reader.";
        }
        catch (JsonException)
        {
            return "Unreadable M1 preferences. Keep the original backup.";
        }
        finally { _imports.Remove(request); }
    }
}
