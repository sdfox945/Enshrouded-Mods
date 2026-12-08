using Kiln;
using static ChestStorageSizes.ChestStorageSizesMod;

namespace ChestStorageSizes;

public sealed class ChestStorageSizesMod : Mod
{
    private const string TemplateType = "keen::ecs::TemplateResource";
    internal const int SlotsPerPage = 8;
    internal const int MaximumSlots = 128;

    public override void OnBoot(BootContext boot)
    {
        var config = Config.Register<ChestStorageSettings>();
        if (config.LastError is { } error)
            throw new InvalidOperationException($"Could not read {config.FilePath}. {error}");
        if (config.Warnings.Count > 0)
            throw new InvalidOperationException($"Invalid chest storage settings. {string.Join(" ", config.Warnings)}");

        var settings = config.Value;
        var defaults = new ChestStorageSettings();
        var definitions = BootDefinitions.For(boot);

        foreach (var chest in Chests)
        {
            var slots = chest.Slots(settings);
            if (slots == chest.Slots(defaults))
                continue;

            if (slots is < SlotsPerPage or > MaximumSlots || slots % SlotsPerPage != 0)
                throw new InvalidOperationException($"{chest.Key} must be a multiple of {SlotsPerPage} between {SlotsPerPage} and {MaximumSlots}. Got {slots}.");

            // The chest template supplies the initial counts and its inventory setup overwrite.
            var result = definitions.Define(chest.Key.ToLowerInvariant(), new ResourcePatchBlock
            {
                Resource = chest.Resource,
                Type = TemplateType,
                Set =
                {
                    ["InventorySetup.genericSlotCount"] = slots,
                    ["InventorySetup.availableSlotCount"] = slots,
                    ["InventorySetupOverwrite.genericSlotCount"] = slots,
                },
            });
            if (!result.Ok)
                throw new InvalidOperationException($"Could not set {chest.Key} to {slots} slots. {result.Reason}");
        }
    }

    public override void OnLoad() => Config.Register<ChestStorageSettings>();

    // Template identities and counts were verified against Enshrouded game data 1287369.
    internal static IReadOnlyList<Chest> Chests { get; } =
    [
        new("tiny", new("669facd1-dc9a-41ab-8fa5-6b9f98c6a382"), s => s.Tiny),
        new("small", new("65baa890-022a-454b-9cb7-b92cb8c06cd4"), s => s.Small),
        new("wooden", new("d47db835-fe54-44fd-b5b3-d6c340673c41"), s => s.Wooden),
        new("medium", new("b0dd7d8a-1e69-4518-b52f-e94cfa769ebc"), s => s.Medium),
        new("large", new("bdebd6a9-9e59-4c65-b056-ad0070db97dc"), s => s.Large),
        new("silver", new("0c667e7e-0fbd-4cb9-b58d-c3a20df7eaec"), s => s.Silver),
        new("huge", new("fae7a62e-bc70-4d64-b55a-8d222c152f3a"), s => s.Huge),
        new("smallMagic", new("955ba32f-08ea-414d-bd98-ac75990aef04"), s => s.SmallMagic),
        new("mediumMagic", new("35258d2b-393e-4d04-9392-bd990be5ae61"), s => s.MediumMagic),
        new("largeMagic", new("439225f1-191d-415c-a335-013419b202e7"), s => s.LargeMagic),
        new("hugeMagic", new("bc9da485-1665-46fa-aa45-c40911719925"), s => s.HugeMagic),
        new("enormousMagic", new("bc834cbd-58f1-494a-97fb-0dc0248eb738"), s => s.EnormousMagic),
    ];

    internal sealed record Chest(string Key, Guid Resource, Func<ChestStorageSettings, int> Slots);
}

public sealed class ChestStorageSettings
{
    [RequiresRestart, Range(SlotsPerPage, MaximumSlots, SlotsPerPage)] public int Tiny { get; set; } = 16;
    [RequiresRestart, Range(SlotsPerPage, MaximumSlots, SlotsPerPage)] public int Small { get; set; } = 24;
    [RequiresRestart, Range(SlotsPerPage, MaximumSlots, SlotsPerPage)] public int Wooden { get; set; } = 24;
    [RequiresRestart, Range(SlotsPerPage, MaximumSlots, SlotsPerPage)] public int Medium { get; set; } = 32;
    [RequiresRestart, Range(SlotsPerPage, MaximumSlots, SlotsPerPage)] public int Large { get; set; } = 40;
    [RequiresRestart, Range(SlotsPerPage, MaximumSlots, SlotsPerPage)] public int Silver { get; set; } = 40;
    [RequiresRestart, Range(SlotsPerPage, MaximumSlots, SlotsPerPage)] public int Huge { get; set; } = 56;
    [RequiresRestart, Range(SlotsPerPage, MaximumSlots, SlotsPerPage)] public int SmallMagic { get; set; } = 24;
    [RequiresRestart, Range(SlotsPerPage, MaximumSlots, SlotsPerPage)] public int MediumMagic { get; set; } = 32;
    [RequiresRestart, Range(SlotsPerPage, MaximumSlots, SlotsPerPage)] public int LargeMagic { get; set; } = 40;
    [RequiresRestart, Range(SlotsPerPage, MaximumSlots, SlotsPerPage)] public int HugeMagic { get; set; } = 56;
    [RequiresRestart, Range(SlotsPerPage, MaximumSlots, SlotsPerPage)] public int EnormousMagic { get; set; } = 72;
}
