using Kiln;
using Kiln.Registry;

namespace Embervale.LootMultipliers;

#pragma warning disable KILNX031 // Uses Kiln's read-only views of the applied rarity weights.
public sealed partial class EmbervaleLootMultipliersMod
{
    private const int PendingBonusLimit = 100;
    private enum GearSpec { Neutral, Warrior, Mage, Ranger }

    private sealed record BonusGear(ItemId Item, int Rarities, int MinLevel, int MaxLevel, GearSpec Spec);
    private readonly record struct BonusPiece(ItemId Item, int Level, ItemRarity Rarity);
    private readonly record struct BonusRecipient(ulong Steam, Guid Character, EntityId Session, uint Handle)
    {
        public static BonusRecipient Of(Player player) => player.CharacterId != Guid.Empty
            ? new(player.SteamId, player.CharacterId, EntityId.None, 0)
            : new(player.SteamId, Guid.Empty, player.Entity, player.Handle);
    }

    private BonusGear[] _bonusPool = [];
    private bool _bonusCatalogPending;
    private readonly Dictionary<BonusRecipient, Queue<BonusPiece>> _pendingBonuses = [];
    private readonly HashSet<BonusRecipient> _deliveringBonuses = [];

    private void PollBonusCatalog()
    {
        if (!_bonusCatalogPending || !Capabilities.Is("kiln.content") ||
            !TryBeginBonusCatalogBuild(Content.Ready, Items.Status() is { Catalog: true }))
            return;

        var pool = new List<BonusGear>();
        foreach (var loot in Content.Loot)
        {
            if (loot.Get("shufflebagType").Name is not ("Weapon" or "Armor" or "Shield" or "Ring"))
                continue;
            var mask = loot.Get("useUiRarity").Bool
                ? 1 << (int)loot.Get("uiRarity").Integer : (int)loot.Get("rarities").Integer;
            if ((mask & 31) == 0 || Items.Get(new ItemId(loot.Id)) is not { IsGear: true, IsBlueprint: false } item ||
                item.LevelMin <= 0 || item.LevelMax < item.LevelMin)
                continue;

            var spec = loot.Get("classAlignmentType").Name switch
            {
                "Warrior" => GearSpec.Warrior,
                "Mage" => GearSpec.Mage,
                "Ranger" => GearSpec.Ranger,
                _ => loot.Get("weaponCategoryType").Name switch
                {
                    "Bow" or "Dagger" => GearSpec.Ranger,
                    "Staff" or "Wand" => GearSpec.Mage,
                    "OneHandMelee" or "TwoHandMelee" or "Greatsword" => GearSpec.Warrior,
                    _ => GearSpec.Neutral,
                },
            };
            pool.Add(new(item.Id, mask, item.LevelMin, item.LevelMax, spec));
        }
        _bonusPool = pool.ToArray();
        if (_bonusPool.Length == 0)
            Log.Warn("Personal bonus gear found no eligible gear after the loot and item catalogs were ready.");
        else
            Log.Info($"Personal bonus gear found {_bonusPool.Length} eligible items ({_bonusPool.GroupBy(item => item.Spec).Count()} gear groups).");
    }

    private bool TryBeginBonusCatalogBuild(bool contentReady, bool itemsReady)
    {
        // ContentReady only covers the content service. Kiln.Items builds its item catalog separately.
        if (!_bonusCatalogPending || !contentReady || !itemsReady)
            return false;
        _bonusCatalogPending = false;
        return true;
    }

    private void AwardBonus(Player player, BonusSource source, BonusRule rule)
    {
        if (_bonusPool.Length == 0 || !BonusSucceeded(rule, Random.Shared.Next(100)))
            return;
        var playerLevel = Progression.Available && player.Progression.Read() is { HasLevel: true } progress
            ? progress.Level : source.Level;
        var level = Math.Clamp(source.Level, 1, Math.Max(1, playerLevel));
        var rarityWeights = BonusRarityWeights(source);
        var spec = SkillWeights(player.Entity);
        var eligible = _bonusPool.Where(gear => gear.MinLevel <= level).ToArray();
        var bundle = RollBonusBundle(rule.Pieces, level, rarityWeights, spec, eligible, Random.Shared);
        if (bundle.Count == 0)
            return;

        var recipient = BonusRecipient.Of(player);
        if (!_pendingBonuses.TryGetValue(recipient, out var pending))
            _pendingBonuses.Add(recipient, pending = new());
        if (pending.Count + bundle.Count > PendingBonusLimit)
        {
            if (Chat.Available)
                Chat.Tell(player.Entity, "Your bonus gear queue is full. Make backpack space and use /lootbonus claim.");
            return;
        }
        foreach (var piece in bundle)
            pending.Enqueue(piece);
        _ = DeliverBonus(player, recipient);
    }

    private static bool BonusSucceeded(BonusRule rule, int roll) => rule.Active && roll < rule.Chance;

    private static List<BonusPiece> RollBonusBundle(int count, int level, double[] rarityWeights, double[] spec,
        BonusGear[] eligible, Random random)
    {
        var bundle = new List<BonusPiece>(count);
        var used = new HashSet<ItemId>();
        var weights = rarityWeights.Select((weight, rarity) => eligible.Any(item => Allows(item, rarity)) ? weight : 0).ToArray();
        if (!weights.Any(weight => weight > 0))
            return bundle;

        for (var i = 0; i < count; i++)
        {
            var rarity = PickWeighted(weights, random.NextDouble());
            var candidates = eligible.Where(item => Allows(item, rarity)).ToArray();
            var closest = candidates.Max(item => Math.Min(item.MaxLevel, level));
            var nearby = candidates.Where(item => item.MaxLevel >= closest - 5).ToArray();
            var fresh = nearby.Where(item => !used.Contains(item.Item)).ToArray();
            var choices = fresh.Length > 0 ? fresh : nearby;
            var gear = choices[PickWeighted(choices.Select(item => spec[(int)item.Spec]).ToArray(), random.NextDouble())];
            bundle.Add(new(gear.Item, Math.Min(level, gear.MaxLevel), (ItemRarity)rarity));
            used.Add(gear.Item);
        }
        return bundle;

        static bool Allows(BonusGear item, int rarity) => (item.Rarities & (1 << rarity)) != 0;
    }

    private static int PickWeighted(double[] weights, double roll)
    {
        var remaining = weights.Sum() * roll;
        for (var i = 0; i < weights.Length; i++)
        {
            remaining -= weights[i];
            if (remaining < 0)
                return i;
        }
        return Array.FindLastIndex(weights, weight => weight > 0);
    }

    private static double[] SkillWeights(EntityId player)
    {
        var points = new double[4];
        if (Progression.Available)
            foreach (var node in Progression.UnlockedNodes(player))
                if (Progression.FindNode(node.Id) is { ClassAlignment: >= 0 and < 3 } definition)
                    points[definition.ClassAlignment + 1] += Math.Max(0, node.Cost) * (double)node.Level;

        var total = points.Sum();
        return total > 0 ? points.Select(point => 1 + 3 * point / total).ToArray() : [1, 1, 1, 1];
    }

    private double[] BonusRarityWeights(BonusSource source)
    {
        if (_lootPlan.Settings.Enabled && LootOdds.Parse(SavedOdds(source.Tier)) is { } custom)
            return custom.Values.Select(value => (double)value).ToArray();

        if (!Capabilities.Is("kiln.registry.view"))
            return new double[5];

        var world = RegistryViews.EntryOf("lootRules", RegistryId.Game("loot"));
        var table = RegistryViews.EntryOf("randomLoot", RegistryId.Game("labels_" + source.Label));
        return RarityInputs.Select(rarity =>
        {
            var weight = world?.Get<double?>($"rarityWeights.{rarity}") ?? 0;
            var value = table?.Get<double?>($"rarity.{rarity}.weight") ?? 0;
            return table?.Get<string>($"rarity.{rarity}.mode") switch
            {
                "set" => value,
                "add" => weight + value,
                "multiply" => weight * value,
                _ => weight,
            };
        }).ToArray();
    }

    [Command("lootbonus claim", Description = "Claim personal bonus gear waiting for backpack space")]
    private async Task<string> ClaimBonus(CommandContext command)
    {
        if (!command.Source.IsPlayer || !Players.Available || Players.Find(command.Source.Player) is not { InGame: true } player)
            return "Use this command on your player character.";
        return await DeliverBonus(player, BonusRecipient.Of(player), announce: false);
    }

    private async Task<string> DeliverBonus(Player player, BonusRecipient recipient, bool announce = true)
    {
        if (!_pendingBonuses.TryGetValue(recipient, out var pending) || pending.Count == 0)
            return "You have no personal bonus gear waiting.";
        if (!_deliveringBonuses.Add(recipient))
            return "Your bonus gear is already being delivered.";

        var received = 0;
        try
        {
            while (pending.TryPeek(out var piece) && Items.Available &&
                Players.Find(player.Entity) is { InGame: true } current && current.Handle == player.Handle && BonusRecipient.Of(current) == recipient)
            {
                ItemsResult result;
                try { result = await Items.Give(player.Entity, piece.Item, 1, new Gear(piece.Level, piece.Rarity), GiveOptions.AllOrNothing); }
                catch (Exception error)
                {
                    // An uncertain inventory result must never be automatically repeated.
                    pending.Dequeue();
                    Log.Warn($"A personal bonus grant ended without a result and was removed from the retry queue. {error.Message}");
                    return "The server could not confirm a personal bonus grant. Check your backpack before claiming again.";
                }
                if (!_pendingBonuses.TryGetValue(recipient, out var activeQueue) || !ReferenceEquals(activeQueue, pending))
                    return "The world changed during the bonus gear delivery.";
                if (result.Done == 0)
                {
                    if (result.Status != ItemsStatus.NoRoom)
                        Log.Warn($"Personal bonus gear is waiting for delivery. {result.Reason}");
                    break;
                }
                pending.Dequeue();
                received++;
            }
            if (pending.Count == 0)
                _pendingBonuses.Remove(recipient);

            var message = pending.Count == 0 ? $"Personal bonus gear received: {received}."
                : $"Personal bonus gear received: {received}. {pending.Count} waiting. Make backpack space and use /lootbonus claim.";
            if (announce && Chat.Available && Players.Find(player.Entity) is { InGame: true } active && BonusRecipient.Of(active) == recipient)
                Chat.Tell(player.Entity, message);
            return message;
        }
        finally
        {
            _deliveringBonuses.Remove(recipient);
        }
    }
}
#pragma warning restore KILNX031
