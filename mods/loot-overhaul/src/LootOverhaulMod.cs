using Kiln;

namespace LootOverhaul;

public sealed partial class LootOverhaulMod : Mod
{
    private const string ModId = "loot-overhaul";
    private const string PropBlockName = "ember-crucible";
    private const string PropTemplate = ModId + "." + PropBlockName + ".prop";
    private const string Blacksmith = "NPC_Workshop_Blacksmith01";
    private const uint BlacksmithWorkshop = 0x41bf48ce;
    // The registered ID derived by Kiln from this mod's stable ember-crucible block name.
    private const uint CrucibleRecipe = 0xfca8656a;
    private const string Copper = "Material_T2_Copper_Bar";
    private const string Bronze = "Material_T3_Bronze_Bar";
    private const string Iron = "Material_T4_Iron_Bar";
    private const string Crystal = "Material_T1_KryptCrystal";
    private const string Runes = "Material_T1_Token_WeaponUpgrade_Rune01";
    private const int LevelsPerFlameStrength = 5;
    private const int MaxRows = 160;
    private const int RangeMetres = 4;
    private static readonly RarityUpgradeRule UpgradeRule = new()
    {
        Durability = DurabilityRule.KeepRatio,
        Socket = SocketRule.Keep,
        Steps =
        {
            [ItemRarity.Rare] = new() { Cost = { [Copper] = 6 } },
            [ItemRarity.Epic] = new() { Cost = { [Bronze] = 8 } },
            [ItemRarity.Legendary] = new() { Cost = { [Iron] = 10, [Crystal] = 1 } },
        },
    };
    private static readonly HashSet<string> ReforgeSlotNames =
    [
        "MeleeWeapon", "MidRangeWeapon", "RangeWeapon", "Shield", "Armour_Ring",
        "Tool", "Glider", "HookShot",
    ];

    private readonly Dictionary<EntityId, Session> _sessions = [];
    private readonly HashSet<EntityId> _busy = [];
    private HashSet<byte>? _reforgeSlots;
    private NetChannel? _channel;

    public override void OnLoad()
    {
        RegisterLootSettings();
        RegisterLootSettingsWindow();

        if (!Network.Available)
        {
            Log.Warn("Ember Crucible networking is unavailable.");
            return;
        }

        _channel = Network.Channel(ModId + ":forge", "1", maxMessageBytes: 32 * 1024)
            .RegisterJson<ForgeRequest>(ReceiveForgeRequest, NetDirection.ToServer)
            .RegisterJson<ForgeView>((view, _) => ReceiveForgeView(view), NetDirection.ToClient);
        if (Client.Available && Client.IsClient && Ui.Available)
            RegisterForgeWindow();
    }

    public override void OnUnload()
    {
        StopBonusRewards();
        _lootSettingsWindow?.Dispose();
        _lootConfig.Changed -= LootSettingsChanged;
        _channel?.Dispose();
        _window?.Dispose();
        _sessions.Clear();
    }

    [Command("lootforge", Description = "How to use the Ember Crucible")]
    private string Help() => "Craft the Ember Crucible with Oswald Anders, place it in your base, and interact with it to open the Gear Bench.";

    [Command("lootforge status", Description = "Check the Crucible recipe and the native payment module", Permission = CommandPermission.Admin)]
    private string Status()
    {
        var gameName = Blocks.Find(PropBlockName, ModId)?.GameName;
        var recipe = Content.Available ? Content.Recipes.Get(CrucibleRecipe) : null;
        var smith = Knowledge.Available ? Knowledge.FindNpc(Blacksmith) : null;
        var description = recipe is null ? "pending" : $"0x{recipe.Id:x8} registered";
        var workshop = smith?.Workshop == BlacksmithWorkshop ? "Oswald workshop matched" : "Oswald workshop unavailable";
        return $"Crucible item {gameName ?? "pending"}, recipe {description}, {workshop}, native reforge {PaidReforge.Available}.";
    }

    [Subscribe]
    private void OnCraft(CraftEvent craft)
    {
        if (craft.RecipeId != CrucibleRecipe || IsOswald(craft.Station))
            return;

        craft.Cancel();
        if (craft.ByPlayer && Chat.Available)
            Chat.Tell(craft.Operator, "Only Oswald Anders can craft the Ember Crucible.");
    }

    private static bool IsOswald(EntityId entity)
    {
        if (!entity.IsNone && Knowledge.Available && Knowledge.FindNpc(Blacksmith) is { NpcId: not 0 } oswald &&
            Capabilities.Is("kiln.creatures") && Villagers.Of(entity) is { NpcId: not 0 } crafter)
            return crafter.NpcId == oswald.NpcId;
        return IsTemplate(entity, Blacksmith);
    }

    [Subscribe]
    private void OnInteract(InteractionResultEvent interaction)
    {
        if (!interaction.Accepted || _channel is null || !Players.Available ||
            Players.Find(interaction.Guest) is not { InGame: true } ||
            !AtForge(interaction.Guest, interaction.Host))
            return;

        Publish(interaction.Guest, interaction.Host, 0, "", true);
    }

    [Subscribe]
    private void OnPlayerLeft(PlayerLeftEvent change) => _sessions.Remove(change.Player.Entity);

    private static bool IsTemplate(EntityId entity, string name) =>
        !entity.IsNone && Spawn.Available && Spawn.Inspect(entity) is { } info &&
        string.Equals(info.TemplateName, name, StringComparison.OrdinalIgnoreCase);

    private static bool AtForge(EntityId player, EntityId station) =>
        IsTemplate(station, PropTemplate) && World.Available && World.Position(player) is { } playerPosition &&
        World.Position(station) is { } stationPosition && playerPosition.DistanceTo(stationPosition) <= RangeMetres;

    private void ReceiveForgeRequest(ForgeRequest request, NetContext context)
    {
        if (!context.Player.IsNone)
            _ = ExecuteRequest(context.Player, request);
    }

    private async Task ExecuteRequest(EntityId player, ForgeRequest request)
    {
        if (!_sessions.TryGetValue(player, out var session) || request.Token != session.Token)
            return;
        if (!AtForge(player, session.Station) || Environment.TickCount64 >= session.ExpiresAt)
        {
            _sessions.Remove(player);
            SendView(player, ForgeView.Closed("Use a placed Ember Crucible to reopen the Gear Bench."));
            return;
        }
        if (request.Row < 0 || request.Row >= session.Rows.Length ||
            request.Action is not (ForgeAction.Rarity or ForgeAction.Reforge) ||
            !_busy.Add(player))
            return;

        try
        {
            var row = session.Rows[request.Row];
            if (!Capabilities.Is("kiln.items") || !Items.GearReadAvailable || Items.Read(player) is not { Initialized: true } inventory ||
                !inventory.Slots.Any(slot => slot.ItemEntity == row.State.Item.Entity.Id &&
                    slot.Ref == row.State.Item && slot.MoveMark == row.MoveMark) ||
                Items.GearOf(row.State.Item) is not { } current ||
                current.Rarity != row.State.Rarity || current.Level != row.State.Level ||
                current.Unlocked != row.State.Unlocked)
            {
                Publish(player, session.Station, row.State.Item.Entity.Id.Value, "Your gear changed. Review the new quote.");
                return;
            }

            string reply;
            if (request.Action == ForgeAction.Rarity)
                reply = await UpgradeRarity(player, current);
            else
                reply = await Reforge(player, current, request.Target, inventory);

            if (_sessions.TryGetValue(player, out var active) && active.Token == session.Token)
                Publish(player, session.Station, current.Item.Entity.Id.Value, reply);
        }
        catch (Exception error)
        {
            Log.Warn($"Crucible request for {player} failed. {error.Message}");
            if (_sessions.TryGetValue(player, out var active) && active.Token == session.Token)
                Publish(player, session.Station, 0, "The forge could not finish this request. Check your gear and materials.");
        }
        finally
        {
            _busy.Remove(player);
        }
    }

    private static async Task<string> UpgradeRarity(EntityId player, GearState gear)
    {
        if (!Capabilities.Is("items.gear.upgrade"))
            return "Paid rarity upgrades are unavailable.";
        var result = await Items.UpgradeRarity(player, gear.Item, UpgradeRule);
        return result.Ok
            ? $"Upgraded to {result.To}. Unlock the new enhancement at a workbench."
            : $"Upgrade refused. {result.Reason}";
    }

    private async Task<string> Reforge(EntityId player, GearState gear, int target, InventoryContents inventory)
    {
        var cap = ReforgeCap(player, gear, out var reason);
        if (cap <= gear.Level || target <= gear.Level || target > cap)
            return reason.Length > 0 ? reason : "Choose a higher level within the current limits.";

        var levels = target - gear.Level;
        var iron = Items.Lookup(Iron)?.Id ?? ItemId.None;
        var runes = Items.Lookup(Runes)?.Id ?? ItemId.None;
        if (iron.IsNone || runes.IsNone)
            return "The reforge materials could not be resolved on this server.";
        if (inventory.Count(iron) < levels || inventory.Count(runes) < 4 * levels)
            return "You need more Iron Bars or Runes.";
        if (!PaidReforge.TryStart(player, gear, target, iron, runes, out var ticket))
            return "The reforge could not start. Review the selected item and try again.";

        var expiresAt = Environment.TickCount64 + 15_000;
        while (Environment.TickCount64 < expiresAt)
        {
            if (PaidReforge.TryRead(ticket) is { } receipt)
            {
                if (receipt.Status == 0 && receipt.Before < receipt.After && receipt.After == target && receipt.Paid == 5 * levels)
                    return $"Reforged to level {target}.";
                if (receipt.Paid != 0)
                {
                    Log.Warn($"Reforge {ticket} for {player} debited {receipt.Paid} items with status {receipt.Status}, level {receipt.Before} to {receipt.After}.");
                    return "The forge reported a payment without a confirmed result. Check your gear and contact the server admin.";
                }
                return receipt.Status == 9 ? "You need more Iron Bars or Runes." : "The forge refused this level change.";
            }
            await Context.Scheduler.NextTick();
        }
        return "The forge did not report the outcome. Check your gear and materials.";
    }

    private int ReforgeCap(EntityId player, GearState item, out string reason)
    {
        var info = Items.Get(item.Type);
        if (_reforgeSlots is null && GameTypes.Find("keen::EquipmentSlotType") is { } slots)
            _reforgeSlots = slots.EnumValues.Where(entry => ReforgeSlotNames.Contains(entry.Name) && entry.Value is >= 0 and <= byte.MaxValue)
                .Select(entry => (byte)entry.Value).ToHashSet();
        if (info is null || _reforgeSlots?.Contains(info.EquipSlot) != true ||
            info.Name.StartsWith("Armor_", StringComparison.OrdinalIgnoreCase) ||
            info.Name.StartsWith("Armour_", StringComparison.OrdinalIgnoreCase))
        {
            reason = "This item type cannot be reforged. Armor can still be upgraded in rarity.";
            return item.Level;
        }
        if (!PaidReforge.Available || !Capabilities.Is("items.gear.upgrade"))
        {
            reason = "The native reforge module is unavailable.";
            return item.Level;
        }
        if (item.TypeLevelMax <= item.TypeLevelMin)
        {
            reason = "This item has a fixed level.";
            return item.Level;
        }
        if (!Progression.Available || Progression.Get(player) is not { Level: >= 1 } progress ||
            WorldProgress.FlameLevel is not { } flame || flame < 1)
        {
            reason = "Character level or Flame Strength is unavailable.";
            return item.Level;
        }

        var characterLevel = progress.Level;
        var cap = Math.Min(255, Math.Min(characterLevel, Math.Min(flame * LevelsPerFlameStrength, item.TypeLevelMax + item.Unlocked)));
        reason = cap <= item.Level ? "This item has reached its current reforge limit." : "";
        return cap;
    }

    private void Publish(EntityId player, EntityId station, uint selectedItem, string status, bool open = false)
    {
        if (!AtForge(player, station))
        {
            _sessions.Remove(player);
            SendView(player, ForgeView.Closed("You moved away from the Ember Crucible."));
            return;
        }
        if (!Capabilities.Is("kiln.items") || !Items.GearReadAvailable || Items.Read(player) is not { Initialized: true } inventory)
        {
            _sessions.Remove(player);
            SendView(player, ForgeView.Closed("The forge could not read your inventory."));
            return;
        }

        var rows = new List<GearRow>();
        foreach (var slot in inventory.Slots)
        {
            if (slot.IsEmpty || !slot.IsGear ||
                slot.Category is not (InventoryCategory.Generic or InventoryCategory.Equipment) ||
                Items.GearOf(slot.Ref) is not { } state)
                continue;

            var reforgeCap = ReforgeCap(player, state, out var reason);
            UpgradeRule.Steps.TryGetValue((ItemRarity)((int)state.Rarity + 1), out var step);
            var canRaise = state.Rarity < state.MaxRarity && step is not null;
            ForgeCost[] rarityCosts = canRaise
                ? step!.Cost.Select(payment => Cost(inventory, payment.Key, payment.Value)).ToArray()
                : [];
            rows.Add(new GearRow(state, slot.MoveMark,
                new ForgeGear(state.Item.Entity.Id.Value, Fit(slot.DisplayName), state.Rarity, state.Level, state.Unlocked,
                    canRaise, rarityCosts, reforgeCap, reason)));
            if (rows.Count >= MaxRows)
                break;
        }

        var token = Guid.NewGuid();
        _sessions[player] = new Session(token, station, rows.ToArray(), Environment.TickCount64 + 120_000);
        var picked = rows.FindIndex(row => row.State.Item.Entity.Id.Value == selectedItem);
        SendView(player, new ForgeView(token, Math.Max(0, picked), open, status,
            Progression.Available ? Progression.Get(player)?.Level ?? 0 : 0, WorldProgress.FlameLevel ?? 0,
            Hold(inventory, Iron), Hold(inventory, Runes), rows.Select(row => row.View).ToArray()));
    }

    private void SendView(EntityId player, ForgeView view)
    {
        if (Client.Available && Client.IsClient && Client.IsHosting && Client.LocalPlayer == player)
            ReceiveForgeView(view);
        else if (_channel?.SendTo(player, view) != true && Chat.Available)
            Chat.Tell(player, "The Ember Crucible requires the Loot Overhaul client mod.");
    }

    private static ForgeCost Cost(InventoryContents inventory, string name, int need)
    {
        var item = Items.Lookup(name);
        return item is null
            ? new ForgeCost(name, need, 0)
            : new ForgeCost(item.DisplayName ?? item.Name, need, inventory.Count(item.Id));
    }

    private static int Hold(InventoryContents inventory, string name) =>
        Items.Lookup(name) is { } item ? inventory.Count(item.Id) : 0;

    private static string Fit(string text) => text.Length <= 72 ? text : text[..69] + "...";

    private sealed record Session(Guid Token, EntityId Station, GearRow[] Rows, long ExpiresAt);
    private sealed record GearRow(GearState State, ulong MoveMark, ForgeGear View);
}

internal enum ForgeAction { Rarity = 1, Reforge }
internal sealed record ForgeRequest(Guid Token, int Row, ForgeAction Action, int Target);
internal sealed record ForgeCost(string Name, int Needed, int Held);
internal sealed record ForgeGear(uint Entity, string Name, ItemRarity Rarity, int Level, int Unlocked,
    bool CanUpgrade, ForgeCost[] Costs, int LevelCap, string ReforgeReason);
internal sealed record ForgeView(Guid Token, int Selected, bool Open, string Status, int Character, int Flame,
    int Iron, int Runes, ForgeGear[] Gear)
{
    public static ForgeView Closed(string status) => new(Guid.Empty, 0, false, status, 0, 0, 0, 0, []);
}
