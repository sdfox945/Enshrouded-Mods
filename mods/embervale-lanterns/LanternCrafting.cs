using Kiln;
using Kiln.Testing;
using Assert=Kiln.Testing.Assert;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    // Existing recipe identities in tier order. The native list handles unlocks.
    private static readonly (uint Workshop,uint Recipe)[] CraftLocations=
    [
        (0,NewContent.IdOf(new Guid("c580eeab-0494-588a-9688-efdeebc45ae3"))), // EmbervaleLanterns_TravelLantern_Recipe
        (0x4da88f73,NewContent.IdOf(new Guid("01c0119e-becd-519b-9fcb-b20093efc6cc"))), // EmbervaleLanterns_CopperStormLantern_Recipe
        (0xc86873f9,NewContent.IdOf(new Guid("84dadaf3-d9f9-51b5-9345-2eb98c32500a"))), // EmbervaleLanterns_FrostedGlobeLantern_Recipe
        (0xbddd74e6,NewContent.IdOf(new Guid("c7834f7b-c9e8-5d56-826a-31286740e74f"))), // EmbervaleLanterns_CampLantern_Recipe
        (0xc86873f9,NewContent.IdOf(new Guid("0a10b5f9-b47b-5278-8a26-151ce83118d4"))), // EmbervaleLanterns_ShroudLantern_Recipe
        (0x41bf48ce,NewContent.IdOf(new Guid("8fcd31c3-188d-50cc-877c-55d6f678586e"))), // EmbervaleLanterns_GuardianLantern_Recipe
        (0x841ad755,NewContent.IdOf(new Guid("05d5a7a0-189c-5c3f-bcb3-4d05bee00353"))), // EmbervaleLanterns_WayfarerLantern_Recipe
        (0xc86873f9,NewContent.IdOf(new Guid("21c6957c-6f5e-5e6b-bac8-7c85484f1024"))), // EmbervaleLanterns_ArcanistLantern_Recipe
    ];
    private readonly List<CraftingMenuAddition> _headings=[];

    private void RegisterCrafting()
    {
        if(_headings.Count!=0 || !Ui.Crafting.MenuAvailable) return;
        foreach(var group in CraftLocations.GroupBy(x=>x.Workshop))
        {
            // Tab 0: Essentials, or Supplies at the Alchemist, on 27410447.
            var heading=Ui.Crafting.AddSubcategory(group.Key,0,"Lanterns",group.Select(x=>x.Recipe));
            if(heading!=null) _headings.Add(heading);
            else Log.Warn($"Lanterns heading unavailable at {group.Key:x8}. Retaining default recipe placement.");
        }
    }

    [KilnTest]
    public void CraftingHeadings()
    {
        Assert.Equal(8,CraftLocations.Length);
        Assert.Equal(8,CraftLocations.Select(x=>x.Recipe).Distinct().Count());
        Assert.Equal(6,CraftLocations.Select(x=>x.Workshop).Distinct().Count());
        Assert.Equal(3,CraftLocations.Count(x=>x.Workshop==0xc86873f9));
    }
}
