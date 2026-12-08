using Kiln;

namespace BeltLantern;

public sealed partial class BeltLanternMod
{
    private sealed record LanternTier(
        int Rank, string Name, string GameName, ItemId Item, string Recipe,
        Guid UnlitTemplate, Guid LitTemplate, VfxId Glow)
    {
        public Guid Template(bool lit) => lit ? LitTemplate : UnlitTemplate;
    }

    private static readonly LanternTier[] Tiers =
    [
        new(1, "Scrap Belt Lantern", "BeltLantern_TravelLantern",
            ItemId.FromGuidBytes(Guid.Parse("934ef7ef-dd4e-4489-9da8-856625470919").ToByteArray()),
            "BeltLantern_TravelLantern_Recipe", Guid.Parse("8b52e364-9e72-4f4a-bf05-8586f002590a"),
            Guid.Parse("2c78fe45-6ea5-4bc8-a716-eefc7999b1e6"), VfxId.Named(ModId, "scrap-glow")),
        new(2, "Copper Storm Lantern", "BeltLantern_CopperStormLantern",
            ItemId.FromGuidBytes(Guid.Parse("4eec9401-80c7-4e9d-9616-64afe91933d5").ToByteArray()),
            "BeltLantern_CopperStormLantern_Recipe", Guid.Parse("dcb10173-025d-4dae-b6af-a911fe778b44"),
            Guid.Parse("54e1cd93-9d43-4d21-9472-1b193c7e1e43"), VfxId.Named(ModId, "copper-glow")),
        new(3, "Frosted Globe Lantern", "BeltLantern_FrostedGlobeLantern",
            ItemId.FromGuidBytes(Guid.Parse("99d8c219-5ce6-4d34-8ed1-15eafafc1f1f").ToByteArray()),
            "BeltLantern_FrostedGlobeLantern_Recipe", Guid.Parse("adfbabff-203e-4b0c-a589-08559fe004d8"),
            Guid.Parse("c0a67a9d-fe28-409a-8c2f-0db21c125751"), VfxId.Named(ModId, "globe-glow")),
    ];

    private static LanternTier? TierOf(ItemId item) => Array.Find(Tiers, tier => tier.Item == item);
}
