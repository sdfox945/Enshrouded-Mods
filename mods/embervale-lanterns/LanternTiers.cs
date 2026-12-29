using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    private sealed record LanternTier(
        int Rank, string Name, string GameName, ItemId Item, string Recipe,
        Guid UnlitTemplate, Guid LitTemplate, string GlowName, Guid GroundUnlitTemplate, Guid GroundLitTemplate,
        float ChamberBelowHook, int GroundEdgeMm, float ChamberForward = 0, double SupportOffset = 0.025)
    {
        public Guid Template(bool lit) => lit ? LitTemplate : UnlitTemplate;
        public Guid GroundTemplate(bool lit) => lit ? GroundLitTemplate : GroundUnlitTemplate;
        public VfxId Glow => VfxId.Named(ModId, GlowName);
    }

    // Kiln requires a distinct item icon for the empty cell. It is outside the eight-tier filter.
    private static readonly ItemId EmptyLanternIcon = ItemId.FromGuidBytes(
        Guid.Parse("77f6edda-cfdb-57b2-92d8-c08666783fa8").ToByteArray());

    private static readonly LanternTier[] Tiers =
    [
        new(1, "Scrap Belt Lantern", "EmbervaleLanterns_TravelLantern",
            ItemId.FromGuidBytes(Guid.Parse("92f74e50-0a83-5944-8b34-691ac6689df0").ToByteArray()),
            "EmbervaleLanterns_TravelLantern_Recipe", Guid.Parse("b6f25197-d02d-5d58-854f-424053a871a1"),
            Guid.Parse("d44426b1-0a51-52de-87db-f15ee30661c6"), "scrap-glow",
            Guid.Parse("05e8d062-b728-5586-a7cd-4bba2e1f0db0"), Guid.Parse("f41757a3-19e0-592f-a9c9-8a9aa10f112a"), 0.140f, GroundEdgeMm: 75),
        new(2, "Copper Storm Lantern", "EmbervaleLanterns_CopperStormLantern",
            ItemId.FromGuidBytes(Guid.Parse("53b1d318-86ac-5adc-8d31-56d361ff078a").ToByteArray()),
            "EmbervaleLanterns_CopperStormLantern_Recipe", Guid.Parse("3067dfbc-d617-5666-a0a1-27c6e337ee7c"),
            Guid.Parse("09a40b26-5fc2-5e5e-bff4-1212bdb0209f"), "copper-glow",
            Guid.Parse("08558996-8b5e-5852-b65c-c70ae7c8eb96"), Guid.Parse("8e444577-6000-5e2f-b63b-b96198e8fdd8"), 0.125f, GroundEdgeMm: 55),
        new(3, "Frosted Globe Lantern", "EmbervaleLanterns_FrostedGlobeLantern",
            ItemId.FromGuidBytes(Guid.Parse("621f31fb-e8d3-5425-86d0-fc7b3489571f").ToByteArray()),
            "EmbervaleLanterns_FrostedGlobeLantern_Recipe", Guid.Parse("caa3b937-52f7-5d45-a29a-a142295d6373"),
            Guid.Parse("c85ced41-5758-59eb-b620-383840e67bca"), "globe-glow",
            Guid.Parse("b555fb6e-4c00-567c-a090-a94cafe12a84"), Guid.Parse("ffe6d730-2022-513b-938e-407d12b3a9a5"), 0.124f, GroundEdgeMm: 53),
        new(4, "Camp Lantern", "EmbervaleLanterns_CampLantern",
            ItemId.FromGuidBytes(Guid.Parse("23903b4d-c2f3-536e-99e2-51d3aa3b2889").ToByteArray()),
            "EmbervaleLanterns_CampLantern_Recipe", Guid.Parse("5201cf24-8ce9-59dc-ac52-1a13a264894b"),
            Guid.Parse("1d39ff9a-311d-5a61-8f91-1b5b35fbc0b2"), "camp-glow",
            Guid.Parse("7b455e2e-8a33-5f7c-82c8-9e614e3ef050"), Guid.Parse("60171e8a-bdd2-5d5e-b1dd-007b761dc936"), 0.135f, GroundEdgeMm: 72, SupportOffset: 0.039),
        new(4, "Shroud Lantern", "EmbervaleLanterns_ShroudLantern",
            ItemId.FromGuidBytes(Guid.Parse("46be0b1c-5d13-5f68-82fe-8aed05d57a70").ToByteArray()),
            "EmbervaleLanterns_ShroudLantern_Recipe", Guid.Parse("8895381c-e905-56fd-b19c-f44499eb2e60"),
            Guid.Parse("ee3d18eb-cd0f-5e09-bde8-6381e9ff2368"), "shroud-glow",
            Guid.Parse("148c350d-9de4-5871-bc6f-1f69c9969140"), Guid.Parse("cef23f0d-d2a9-5809-969a-acde6aba1e33"), 0.108f, GroundEdgeMm: 66),
        new(4, "Guardian Lantern", "EmbervaleLanterns_GuardianLantern",
            ItemId.FromGuidBytes(Guid.Parse("370858cd-da3f-5e33-9873-58501000e8b2").ToByteArray()),
            "EmbervaleLanterns_GuardianLantern_Recipe", Guid.Parse("0340f458-afca-59f2-ac5e-57c9eada0c26"),
            Guid.Parse("a22dc2e9-d825-50ea-b305-4e75a8cfac8e"), "guardian-glow",
            Guid.Parse("9dc762cf-29e5-5900-abe2-45fafbd5ec5e"), Guid.Parse("c8bddfc5-9a2d-5553-8248-7b7aac354c74"), 0.124f, GroundEdgeMm: 75, SupportOffset: 0.029),
        new(4, "Wayfarer's Lantern", "EmbervaleLanterns_WayfarerLantern",
            ItemId.FromGuidBytes(Guid.Parse("4e869211-1d61-5b83-bcb0-fc20e2bdda21").ToByteArray()),
            "EmbervaleLanterns_WayfarerLantern_Recipe", Guid.Parse("190c9262-d092-57fc-bc7e-439acf186040"),
            Guid.Parse("0b58487e-38f0-501d-be88-6359dc6a87b9"), "wayfarer-glow",
            Guid.Parse("836b5933-561e-5980-b2e1-bf7d68cd4d51"), Guid.Parse("964aff94-12fd-53dd-9502-310776c86e74"), 0.113f, GroundEdgeMm: 47, ChamberForward: 0.045f, SupportOffset: 0.021),
        new(4, "Arcanist's Lantern", "EmbervaleLanterns_ArcanistLantern",
            ItemId.FromGuidBytes(Guid.Parse("eafd5316-5bd1-5c4d-a3b1-58741ef77446").ToByteArray()),
            "EmbervaleLanterns_ArcanistLantern_Recipe", Guid.Parse("49a82fc4-cf84-5f74-a825-7bcf26767bb6"),
            Guid.Parse("2db9fd30-4a26-5215-b392-6107541f7853"), "arcanist-glow",
            Guid.Parse("f004f738-2e8a-52c9-ab18-9261bf40b856"), Guid.Parse("db15c14b-bfb0-5702-8d6f-cc57319d2805"), 0.111f, GroundEdgeMm: 71),
    ];

    private static readonly LanternTier ArcaneTier = Tiers.Single(t => t.GlowName == "arcanist-glow");
    internal static ItemId ArcanistItem => ArcaneTier.Item;
    private static readonly Guid BeltCage = new("c3de524c-483a-5d68-8746-64aa0f3294ca");
    private static readonly Guid BeltCore = new("4f538907-5267-5829-8986-7be50d4d489d");
    private static readonly Guid GroundCage = new("6a374cbd-7129-56e6-a557-6f6bea2a48b0");
    private static readonly Guid GroundCore = new("fc7b77cd-39bd-59f0-8e3e-1e90a5a2af12");

    private static LanternTier? TierOf(ItemId item) => Array.Find(Tiers, tier => tier.Item == item);
}
