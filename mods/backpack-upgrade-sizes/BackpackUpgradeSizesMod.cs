using Kiln;

namespace BackpackUpgradeSizes;

public sealed class BackpackUpgradeSizesMod : Mod
{
    private const int SlotsPerRow = 8;
    private const int MaximumExtraSlots = 128;

    public override void OnBoot(BootContext boot)
    {
        var config = Config.Register<BackpackSettings>();
        if (config.LastError is { } error)
            throw new InvalidOperationException($"Could not read {config.FilePath}. {error}");
        if (config.Warnings.Count > 0)
            throw new InvalidOperationException($"Invalid backpack settings. {string.Join(" ", config.Warnings)}");

        var definitions = BootDefinitions.For(boot);
        foreach (var backpack in Backpacks)
        {
            var slots = backpack.ExtraSlots(config.Value);
            if (slots == backpack.DefaultSlots)
                continue;
            if (slots is < SlotsPerRow or > MaximumExtraSlots || slots % SlotsPerRow != 0)
                throw new InvalidOperationException($"{backpack.Key} must be a multiple of {SlotsPerRow} between {SlotsPerRow} and {MaximumExtraSlots}. Got {slots}.");

            var capacity = definitions.Define($"{backpack.Key}-capacity", new ResourcePatchBlock
            {
                Resource = backpack.Template,
                Type = "keen::ecs::TemplateResource",
                Set =
                {
                    ["InventorySetup.genericSlotCount"] = slots,
                    ["InventorySetup.availableSlotCount"] = slots,
                },
            });
            if (!capacity.Ok)
                throw new InvalidOperationException($"Could not set {backpack.Key} to {slots} slots. {capacity.Reason}");

            var tooltip = definitions.Define($"{backpack.Key}-tooltip", new ResourcePatchBlock
            {
                Resource = backpack.Item,
                Type = "keen::ItemInfo",
                Set = { ["uiValues[0].value"] = slots },
            });
            if (!tooltip.Ok)
                throw new InvalidOperationException($"Could not update the {backpack.Key} tooltip. {tooltip.Reason}");
        }
    }

    public override void OnLoad() => Config.Register<BackpackSettings>();

    // Item and template identities from Enshrouded game data build 1287369.
    internal static IReadOnlyList<Backpack> Backpacks { get; } =
    [
        new("tiny", "Backpack_T0", new("81b2170c-5121-4c7c-a30f-052b89d82f60"), new("ae366a4d-b88a-4f44-92a1-e6728c4d4b6c"), 8, s => s.Tiny),
        new("small", "Backpack_T1_NEW", new("91d7aa72-b645-4ba3-b1fd-05ce7563edc2"), new("dc8d8927-9ce8-43bf-984d-e03be936e49b"), 16, s => s.Small),
        new("medium", "Backpack_T2_NEW", new("485e5091-845b-4d32-9570-6ee059bfbe95"), new("bdabf857-e86a-4751-b8a1-df0546bbe01b"), 24, s => s.Medium),
        new("large", "Backpack_T3_NEW", new("e43e65ad-24d6-4f1e-8c76-0270ef5ab0c6"), new("5908cfeb-a4cb-4f8c-839c-58cd96676199"), 32, s => s.Large),
        new("legacy-small", "Backpack_T1", new("e81a932e-3380-4110-b5ea-71f6dc5ff798"), new("8cf22f13-f086-4079-a81e-3774e9f14df3"), 8, s => s.LegacySmall),
        new("legacy-medium", "Backpack_T2", new("62d76de4-92ed-45ac-a338-0133f9e7e252"), new("e1f09007-2ee0-4a5f-95d9-b1d80b4fd2a8"), 16, s => s.LegacyMedium),
        new("legacy-large", "Backpack_T3", new("2b903357-5dcd-4fcd-8fb2-39632e28de51"), new("3121c2a4-821b-4ade-a621-db92a7955f2e"), 24, s => s.LegacyLarge),
    ];

    internal sealed record Backpack(string Key, string Name, Guid Item, Guid Template, int DefaultSlots,
        Func<BackpackSettings, int> ExtraSlots);
}

public sealed class BackpackSettings
{
    [RequiresRestart] public int Tiny { get; set; } = 8;
    [RequiresRestart] public int Small { get; set; } = 16;
    [RequiresRestart] public int Medium { get; set; } = 24;
    [RequiresRestart] public int Large { get; set; } = 32;
    [RequiresRestart] public int LegacySmall { get; set; } = 8;
    [RequiresRestart] public int LegacyMedium { get; set; } = 16;
    [RequiresRestart] public int LegacyLarge { get; set; } = 24;
}
