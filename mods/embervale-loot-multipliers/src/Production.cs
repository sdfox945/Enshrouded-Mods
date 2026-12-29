using Kiln;

namespace Embervale.LootMultipliers;

internal enum ProductionKind { FarmAnimal, FruitTree }

internal readonly record struct ProductionFactors(int Yield, int Capacity, int Speed)
{
    public bool IsIdentity => this == new ProductionFactors(1, 1, 1);
    public int Count(int original, int factor) => (int)Math.Min((long)original * factor, int.MaxValue);
    public TimeSpan Interval(TimeSpan original) => TimeSpan.FromTicks(Math.Max(1, original.Ticks / Speed));
    public (int? Yield, int? Max) Adjust(ProduceItem original) =>
        (Yield == 1 || original.PerCycle == 0 ? null : Count(original.PerCycle, Yield),
         Capacity == 1 || original.Max == 0 ? null : Count(original.Max, Capacity));

    // The native refill waits if the entire batch cannot fit. A second item can block a multi-item refill.
    public static long Hourly(int yield, int capacity, TimeSpan interval) => yield <= 0 || interval <= TimeSpan.Zero ? 0
        : yield * Math.Min(TimeSpan.TicksPerHour / interval.Ticks, capacity == 0 ? long.MaxValue / yield : capacity / yield);
}

internal static class ProductionTemplates
{
    internal const string Animal = "animal";
    internal const string Fruit = "fruitTree";
    internal static string[] Keys(string prefix) =>
        [prefix + "ProduceMultiplier", prefix + "StorageMultiplier", prefix + "ProductionSpeedMultiplier"];

    // Build 1326332 catalog: farm templates have IsTame and InteractionLootRefill. The fruit entries are the
    // separate PlayerPlanted_Refill stages, not the wild harvest templates or their planting/growth roots.
    internal static readonly (Guid Id, string Name, ProductionKind Kind)[] Known =
    [
        (new("39128716-8fed-4286-938f-bd2c557e4f4d"), "Farm goat", ProductionKind.FarmAnimal),
        (new("b05263e4-92b9-45ed-b1c5-84023210803e"), "Frizzy goat", ProductionKind.FarmAnimal),
        (new("03f8de4b-5707-4f7c-85b2-708537dce397"), "Fae deer", ProductionKind.FarmAnimal),
        (new("18442037-bc55-42a4-b517-8623f725d750"), "Turkey", ProductionKind.FarmAnimal),
        (new("00f7db58-0fc4-4d66-80ce-63c06dfc2bc8"), "Desert bird", ProductionKind.FarmAnimal),
        (new("34adc097-bb28-415c-9c20-d20782528667"), "Yak", ProductionKind.FarmAnimal),
        (new("28208b50-9d66-440a-86cd-5afe77498ad2"), "Capybara", ProductionKind.FarmAnimal),
        (new("80b1dcc5-2314-48d8-af1e-16c6d8453a49"), "Sanddigger", ProductionKind.FarmAnimal),
        (new("133919d1-e838-4fbc-b2dc-6d3dafefd21f"), "Date palm", ProductionKind.FruitTree),
        (new("7105ee61-f16b-46e1-a315-dbacc971ca18"), "Banana plant", ProductionKind.FruitTree),
        (new("320835c4-62a8-4fbf-8f8e-76d733596e35"), "Coconut palm", ProductionKind.FruitTree),
        (new("d23ecd82-83a9-4d01-a6a4-14adbc1e1315"), "Coffee tree", ProductionKind.FruitTree),
        (new("f47fa06b-7320-443f-9c54-0917aafc9387"), "Hazelnut tree", ProductionKind.FruitTree),
    ];
}

internal sealed class ProductionLayers
{
    private sealed record Layer(ProductionFactors Factors, ProduceTemplate Original, ProduceTemplate? Expected);
    private readonly Dictionary<Guid, Layer> _active = [];

    private static bool Matches(ProduceTemplate left, ProduceTemplate right) =>
        Math.Abs((left.Cycle - right.Cycle).TotalSeconds) <= Math.Max(0.000001, right.Cycle.TotalSeconds * 0.000001) &&
        left.Items.Select(item => (item.Item, item.PerCycle, item.Max)).SequenceEqual(
            right.Items.Select(item => (item.Item, item.PerCycle, item.Max)));

    private static bool Usable(ProduceTemplate? template) => template is { Items.Count: > 0 } && template.Cycle > TimeSpan.Zero;

    public ProduceTemplate? Prepare(Guid template, bool refresh, Func<Guid, ProduceTemplate?> read, Func<Guid, bool> reset)
    {
        var effective = read(template);
        if (!Usable(effective)) return null;
        if (!_active.TryGetValue(template, out var current)) return effective;
        if (!refresh && current.Expected is { } expected && Matches(effective!, expected)) return current.Original;

        // False can mean no layer or that its resource is not present. Never rebase on an ambiguous layer.
        bool removed = reset(template);
        var original = read(template);
        if (!removed && (original is null || !Matches(original, current.Original)))
            throw new InvalidOperationException("Could not verify withdrawal of ELM's previous production edits.");
        _active.Remove(template);
        return Usable(original) ? original : null;
    }

    public ProduceTemplate? Update(Guid template, ProductionFactors factors, Func<Guid, ProduceTemplate?> read,
        Func<Guid, bool> reset, Action<ProduceTemplate, ProductionFactors> write)
    {
        var original = Prepare(template, _active.TryGetValue(template, out var current) && current.Factors != factors, read, reset);
        if (original is null || factors.IsIdentity || _active.ContainsKey(template)) return original;
        var expected = original with
        {
            Cycle = factors.Interval(original.Cycle),
            Items = original.Items.Select(item =>
            {
                var (yield, capacity) = factors.Adjust(item);
                return item with { PerCycle = yield ?? item.PerCycle, Max = capacity ?? item.Max };
            }).ToArray()
        };
        if (Matches(original, expected)) return original;

        _active.Add(template, new(factors, original, null));
        try
        {
            write(original, factors);
            _active[template] = new(factors, original, expected);
        }
        catch
        {
            if (reset(template)) _active.Remove(template);
            throw;
        }
        return original;
    }

    public void Clear(Func<Guid, bool> reset)
    {
        Exception? failure = null;
        foreach (var template in _active.Keys.ToArray())
        {
            try
            {
                if (reset(template)) _active.Remove(template);
            }
            catch (Exception error) when (EmbervaleLootMultipliersMod.IsProductionFailure(error))
            {
                failure ??= error;
            }
        }
        if (failure is not null) throw new InvalidOperationException("Some previous template edits could not be withdrawn.", failure);
    }
}

public sealed partial class EmbervaleLootMultipliersMod
{
    private sealed record ProductionPreview(ProductionKind Kind, string Name, ProduceTemplate Base);
    private readonly ProductionLayers _productionLayers = new();
    private volatile ProductionPreview[] _productionPreviews = [];
    private readonly Dictionary<ProductionKind, ProductionFactors> _knownGoodProduction = [];
    private readonly Dictionary<ProductionKind, string> _productionNotices = [];
    private readonly Dictionary<ProductionKind, (string Message, long At)> _productionLogs = [];
    private long _nextProductionSurvey;
    private (ProductionFactors Animals, ProductionFactors Fruit) _surveyFactors;
    private bool _refreshProductionLayers = true;

    private static bool IsProductionSetting(string path) =>
        path.StartsWith(ProductionTemplates.Animal, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(ProductionTemplates.Fruit, StringComparison.OrdinalIgnoreCase);

    internal static bool IsProductionFailure(Exception error) =>
        error is ArgumentException or InvalidOperationException or NotSupportedException or KilnUnavailableException;

    private static bool CanEditProduction => AnimalProduce.Available && Content.GameDataAvailable;
    private static ProductionKind AreaProductionKind(string area) => area == "animals" ? ProductionKind.FarmAnimal : ProductionKind.FruitTree;
    private IEnumerable<ProductionPreview> ProductionData(string area) => _productionPreviews.Where(row => row.Kind == AreaProductionKind(area));
    private string? ProductionNotice(string area) => _productionNotices.GetValueOrDefault(AreaProductionKind(area));
    private static string ProduceName(ProduceItem item) => string.IsNullOrEmpty(item.DisplayName) ? item.Item.ToString() : item.DisplayName;

    private static ProductionFactors ReadFactors(LootServerSettings settings, ProductionKind kind) => kind == ProductionKind.FarmAnimal
        ? new(settings.AnimalProduceMultiplier, settings.AnimalStorageMultiplier, settings.AnimalProductionSpeedMultiplier)
        : new(settings.FruitTreeProduceMultiplier, settings.FruitTreeStorageMultiplier, settings.FruitTreeProductionSpeedMultiplier);

    private static string? CapacityWarning(ProductionKind kind, IEnumerable<ProductionPreview> templates, ProductionFactors factors,
        Func<ProduceItem, string>? nameOf = null)
    {
        var issues = templates.SelectMany(template => template.Base.Items
            .Where(item => item.Max > 0 && factors.Count(item.PerCycle, factors.Yield) > factors.Count(item.Max, factors.Capacity))
            .Select(item => (template.Name, Item: (nameOf ?? ProduceName)(item), Batch: factors.Count(item.PerCycle, factors.Yield),
                Max: factors.Count(item.Max, factors.Capacity), Minimum: (factors.Count(item.PerCycle, factors.Yield) + (long)item.Max - 1) / item.Max)))
            .ToArray();
        if (issues.Length == 0) return null;
        var minimum = issues.Max(issue => issue.Minimum);
        var first = issues.First(issue => issue.Minimum == minimum);
        var category = kind == ProductionKind.FarmAnimal ? "Animal" : "Fruit tree";
        var remedy = minimum <= 10 ? $"Set {category} storage to at least {minimum}× or reduce yield." : $"Reduce {category.ToLowerInvariant()} yield. The required storage, {minimum}×, exceeds 10×.";
        var extra = issues.Length > 1 ? $" ({issues.Length} affected items)" : "";
        return $"{first.Name} cannot fit a full refill: {first.Batch} {first.Item}, capacity {first.Max}{extra}. {remedy}";
    }

    private string? ProductionWarnings(string area, ProductionFactors factors) =>
        CapacityWarning(AreaProductionKind(area), ProductionData(area), factors);

    private static long RequiredProductionStorage(IEnumerable<ProductionPreview> templates, ProductionFactors factors) =>
        templates.SelectMany(template => template.Base.Items)
            .Where(item => item.Max > 0 && factors.Count(item.PerCycle, factors.Yield) > factors.Count(item.Max, factors.Capacity))
            .Select(item => (factors.Count(item.PerCycle, factors.Yield) + (long)item.Max - 1) / item.Max)
            .DefaultIfEmpty().Max();

    private string? ValidateProductionEdits(LootServerSettings settings, IEnumerable<string> keys)
    {
        foreach (var kind in Enum.GetValues<ProductionKind>())
        {
            var prefix = kind == ProductionKind.FarmAnimal ? ProductionTemplates.Animal : ProductionTemplates.Fruit;
            if (!keys.Any(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) continue;
            var factors = ReadFactors(settings, kind);
            if (factors.IsIdentity) continue;
            var verified = _productionPreviews.Where(row => row.Kind == kind).ToArray();
            if (verified.Length == 0)
                return $"{(kind == ProductionKind.FarmAnimal ? "Animal" : "Fruit tree")} template data is unavailable. Use 1× or retry when templates are available.";
            if (CapacityWarning(kind, verified, factors) is { } warning) return warning;
        }
        return null;
    }

    private static ProductionFactors SelectEffective(ProductionKind kind, ProductionPreview[] verified, ProductionFactors requested,
        ProductionFactors previous)
    {
        var identity = new ProductionFactors(1, 1, 1);
        if (verified.Length == 0) return identity;
        if (CapacityWarning(kind, verified, requested) is null) return requested;
        return previous.Yield >= 1 && CapacityWarning(kind, verified, previous) is null ? previous : identity;
    }

    private void PollProduction(long now) => ReconcileProduction(now, CanEditProduction,
        AnimalProduce.Template, AnimalProduce.ResetTemplate, WriteProduction);

    private void ReconcileProduction(long now, bool available, Func<Guid, ProduceTemplate?> read,
        Func<Guid, bool> reset, Action<ProduceTemplate, ProductionFactors> write)
    {
        if (!available)
        {
            _nextProductionSurvey = 0;
            _refreshProductionLayers = true;
            _productionPreviews = [];
            _productionNotices.Clear();
            return;
        }

        var settings = _lootConfig.Value;
        var factors = (Animals: ReadFactors(settings, ProductionKind.FarmAnimal), Fruit: ReadFactors(settings, ProductionKind.FruitTree));
        if (now < _nextProductionSurvey && factors == _surveyFactors) return;
        _nextProductionSurvey = now + 45_000;
        var previews = new List<ProductionPreview>();
        foreach (var kind in Enum.GetValues<ProductionKind>())
        {
            var requested = kind == ProductionKind.FarmAnimal ? factors.Animals : factors.Fruit;
            var lastRequest = kind == ProductionKind.FarmAnimal ? _surveyFactors.Animals : _surveyFactors.Fruit;
            var refresh = _refreshProductionLayers || requested != lastRequest;
            var verified = new List<ProductionPreview>();
            string? failure = null;
            foreach (var template in ProductionTemplates.Known.Where(template => template.Kind == kind))
            {
                try
                {
                    var baseline = _productionLayers.Prepare(template.Id, refresh, read, reset);
                    if (baseline is not null) verified.Add(new(kind, template.Name, baseline));
                }
                catch (Exception error) when (IsProductionFailure(error))
                { failure ??= $"{template.Name}: {error.Message}"; }
            }

            var found = verified.ToArray();
            previews.AddRange(found);
            var effective = SelectEffective(kind, found, requested, _knownGoodProduction.GetValueOrDefault(kind));
            var warning = requested.IsIdentity ? null : CapacityWarning(kind, found, requested);
            // If another layer became visible while switching back to the fallback, recheck each fresh base before writing.
            foreach (var preview in found)
            {
                try
                {
                    _productionLayers.Update(preview.Base.Template, effective, read, reset,
                        (original, next) =>
                        {
                            if (CapacityWarning(kind, [preview with { Base = original }], next) is { } incompatible)
                                throw new InvalidOperationException(incompatible);
                            write(original, next);
                        });
                }
                catch (Exception error) when (IsProductionFailure(error))
                { failure ??= $"{preview.Name}: {error.Message}"; }
            }
            if (found.Length > 0 && failure is null) _knownGoodProduction[kind] = effective;
            var notice = failure is not null ? $"Production update deferred. {failure}" :
                warning is not null ? $"{warning} Saved values are kept. {(effective.IsIdentity ? "Using underlying production." : $"Using previous safe values ({effective.Yield}× yield, {effective.Capacity}× storage, {effective.Speed}× speed).")}" :
                found.Length == 0 && !requested.IsIdentity ? "Production template data is unavailable. Saved values are kept until the host can validate them." : null;
            RecordProductionNotice(kind, notice, now);
        }
        _productionPreviews = previews.ToArray();
        _surveyFactors = factors;
        _refreshProductionLayers = false;
    }

    private void RecordProductionNotice(ProductionKind kind, string? notice, long now)
    {
        if (notice is null)
        {
            _productionNotices.Remove(kind);
            return;
        }
        _productionNotices[kind] = notice;
        var previous = _productionLogs.GetValueOrDefault(kind);
        if (previous.Message != notice && (previous.Message is null || now - previous.At >= 60_000))
        {
            Log.Warn(notice);
            _productionLogs[kind] = (notice, now);
        }
    }

    private static void WriteProduction(ProduceTemplate baseline, ProductionFactors factors)
    {
        if (!Capabilities.Is("kiln.gamedata"))
            throw new InvalidOperationException("Kiln template editing became unavailable.");
        if (factors.Speed != 1)
            AnimalProduce.SetTemplateCycle(baseline.Template, factors.Interval(baseline.Cycle));
        for (var i = 0; i < baseline.Items.Count; i++)
        {
            var (yield, max) = factors.Adjust(baseline.Items[i]);
            if (yield is not null || max is not null)
                AnimalProduce.SetTemplateItem(baseline.Template, i, perCycle: yield, max: max);
        }
    }

    [Subscribe]
    private void ProductionWorldStopping(ServerStoppingEvent _) => StopProduction();

    private void StopProduction()
    {
        if (Content.GameDataAvailable)
        {
            try { _productionLayers.Clear(AnimalProduce.ResetTemplate); }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or KilnUnavailableException)
            { Log.Warn($"Production cleanup will fall back to Kiln's owner cleanup. {error.Message}"); }
        }
        _productionPreviews = [];
        _nextProductionSurvey = 0;
        _refreshProductionLayers = true;
        _knownGoodProduction.Clear();
        _productionNotices.Clear();
        _productionLogs.Clear();
    }
}
