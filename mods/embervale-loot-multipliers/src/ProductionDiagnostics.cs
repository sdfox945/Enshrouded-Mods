using System.Globalization;
using Kiln;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    private const int ProductionReadbackLimit = 14;

    private (ServerTableRow? Table, string Notice) ReadLiveProduction(string area)
    {
        if (!Capabilities.Is("taming.produce")) return (null, "Live production data is unavailable on this host.");
        try
        {
            var kind = AreaProductionKind(area);
            var producers = AnimalProduce.All(kind == ProductionKind.FarmAnimal ? ProducerKinds.TamedAnimals : ProducerKinds.Other);
            var lines = LiveProductionRows(producers, kind);
            if (lines.Length == 0) return (null, "No loaded, supported producers were found for this category.");

            var displayed = lines.Take(ProductionReadbackLimit).ToArray();
            foreach (var line in displayed) Log.Info($"Production diagnostic | {string.Join(" | ", line)}");
            var table = new ServerTableRow
            {
                Id = "live-production", Columns = ["Producer", "Item", "Per refill", "Stored / capacity", "Interval", "Next refill"],
                Rows = displayed,
            };
            return (table, $"Live snapshot logged. Showing {displayed.Length} of {lines.Length} item rows. Refresh to read the current values.");
        }
        catch (Exception error) when (IsProductionFailure(error))
        {
            Log.Warn($"Live production diagnostic unavailable. {error.Message}");
            return (null, "Could not read live production. Check the host log or retry when the world is ready.");
        }
    }

    private static IReadOnlyList<string>[] LiveProductionRows(IEnumerable<ProduceState> producers, ProductionKind kind)
    {
        var names = ProductionTemplates.Known.Where(template => template.Kind == kind).ToDictionary(template => template.Id, template => template.Name);
        var rows = new List<IReadOnlyList<string>>();
        foreach (var producer in producers.OrderBy(producer => producer.Entity.Value))
        {
            if (!names.TryGetValue(producer.Template, out var name)) continue;
            var status = producer.Paused ? "Paused" : producer.Due ? "Due or waiting for room" : Duration(producer.TimeLeft);
            foreach (var item in producer.Items)
            {
                var stored = item.Stored?.ToString(CultureInfo.InvariantCulture) ?? "Unknown";
                var capacity = item.Max == 0 ? "Unlimited" : item.Max.ToString(CultureInfo.InvariantCulture);
                var interval = producer.Cycle > TimeSpan.Zero ? Duration(producer.Cycle) : "Unavailable";
                if (producer.OwnCycle) interval += " (own cycle)";
                rows.Add([$"{name} #{producer.Entity.Value}", ProduceName(item),
                    item.PerCycle.ToString(CultureInfo.InvariantCulture), $"{stored} / {capacity}", interval, status]);
            }
        }
        return rows.ToArray();
    }

    private static string Duration(TimeSpan time)
    {
        if (time.TotalSeconds < 60) return time.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture) + " sec";
        long rounded = (long)Math.Round(time.TotalSeconds);
        return rounded % 60 == 0 ? $"{rounded / 60} min" : $"{rounded / 60} min {rounded % 60} sec";
    }
}
