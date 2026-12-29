using System.Reflection;
using Kiln;
using Kiln.Registry;

#pragma warning disable KILNX031 // TestKit records edits from experimental registry passes offline.
public sealed class RegistryFixture : Mod
{
    public Mod Source { get; set; } = null!;
    public object? Mining { get; set; }

    public override void OnRegistry(RegistryContext context)
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags shared = BindingFlags.Static | BindingFlags.NonPublic;
        var type = Source.GetType();
        if (context.EntryPoint == RegistryEntryPoint.GameStart && Mining is not null)
        {
            Registries.For(context).Alter(stage => type.GetMethod("ApplyMiningRates", shared)!.Invoke(null, [stage, Mining]));
            return;
        }
        if (type.GetMethod("AuthorLootTables", instance) is { } author)
        {
            author.Invoke(Source, [context]);
            return;
        }

        // The combined 0.7.1 entry point had no separate authoring routine.
        var plan = type.GetField("_lootPlan", instance)!.GetValue(Source)!;
        var settings = plan.GetType().GetProperty("Settings")!.GetValue(plan)!;
        var enemy = (int)settings.GetType().GetProperty("EnemyDropMultiplier")!.GetValue(settings)!;
        var wildlife = (int)settings.GetType().GetProperty("WildlifeDropMultiplier")!.GetValue(settings)!;
        if (!(bool)settings.GetType().GetProperty("Enabled")!.GetValue(settings)! && enemy == 1 && wildlife == 1)
            return;

        Registries.For(context).Alter(stage =>
        {
            if ((bool)settings.GetType().GetProperty("Enabled")!.GetValue(settings)!)
                type.GetMethod("ApplyLootWeights", instance)!.Invoke(Source, [stage, plan]);
            if (enemy > 1 || wildlife > 1)
                type.GetMethod("ApplyDropQuantities", shared)!.Invoke(null, [stage, enemy, wildlife]);
        });
    }
}
