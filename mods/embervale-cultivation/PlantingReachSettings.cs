using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private const string ReachRestrictionField = "equipment.restrictDistance";
    private const string UnrestrictedReachKey = "unrestrictedPlantingReach";
    private const string UnrestrictedReachToggle = "unrestricted-planting-reach";
    private const string SavePlantingReachButton = "save-planting-reach";

    private readonly Dictionary<uint, GameDataEntry> _reachEdits = [];
    private readonly ReachInitialization _reachInitialization = new();
    private readonly record struct ReachScan(int Candidates, int Already, int Modified, int Pending, int Unsupported, int Failed)
    {
        internal bool Complete => Candidates > 0 && Pending == 0;
    }
    private ReachScan? _lastReachScan;
    private string? _reachConfigPath;
    private bool _plantingReachPending;
    private string? _reachLifecycle;
    private string? _lastReachWait;
    private int _effectiveReachCount;
    private bool _selectionRearmedReach;
    private int _plantingReachRevision;
    private string _reachStatus = "Using normal seedling reach.";

    private void LoadPlantingReach(WorldConfig<CultivationWorldSettings> config)
    {
        config.Changed += OnPlantingReachChanged;
        QueuePlantingReach("config registration");
        Context.Tick.Pre += ApplyPendingPlantingReach;
        Events.On<ContentReadyEvent>(_ => QueuePlantingReach("content ready"));
        Events.On<ServerStartedEvent>(_ => QueuePlantingReach("server started"));
        Events.On<ServerStoppingEvent>(_ =>
        {
            ResetPlantingReach();
            _plantingReachPending = false;
        });
    }

    private void RecheckReachForStockSelection(uint itemId)
    {
        if (_selectionRearmedReach || _plantingReachPending || _lastReachScan is not { Complete: false } ||
            _worldSettings?.Value.UnrestrictedPlantingReach != true || !Items.Available)
            return;
        var id = new ItemId(itemId);
#pragma warning disable KILNX033 // A later positively identified stock seedling is evidence the item data has arrived.
        var stockName = GameItemCatalog.Get(id)?.DebugName;
#pragma warning restore KILNX033
        if (Items.Get(id) is { } live && PlantableItem.MatchesStockReachSeedling(stockName, live.Name, live.Category, isClone: false))
        {
            QueuePlantingReach("stock seedling available");
            _selectionRearmedReach = true;
        }
    }

    private void UnloadPlantingReach(WorldConfig<CultivationWorldSettings> config)
    {
        config.Changed -= OnPlantingReachChanged;
        Context.Tick.Pre -= ApplyPendingPlantingReach;
        // Kiln also removes the mod's data layers during unload, when a tick scope may no longer exist.
        if (Game.IsTickThread)
            ResetPlantingReach();
    }

    private void OnPlantingReachChanged(ConfigChangedEvent change)
    {
        if (change.Source == ConfigChangeSource.World || change.Has(UnrestrictedReachKey))
            QueuePlantingReach(change.Source == ConfigChangeSource.World ? "world config loaded" : "setting changed");
    }

    private void QueuePlantingReach(string reason)
    {
        _reachLifecycle = reason;
        _selectionRearmedReach = false;
        _lastReachScan = null;
        _lastReachWait = null;
        _reachInitialization.Reset();
        _plantingReachPending = true;
    }

    private ServerRow[] PlantingReachRows() =>
    [
        new ServerTextRow { Id = "planting-heading", Style = ServerTextStyle.Heading, Text = "Planting" },
        new ServerToggleRow
        {
            Id = UnrestrictedReachToggle,
            Label = "Unrestricted Planting Reach",
            Value = _worldSettings!.Value.UnrestrictedPlantingReach
        },
        new ServerTextRow
        {
            Id = "planting-reach-help",
            Text = "Removes the placement-distance check for verified stock seedlings. Native aiming limits and other placement rules still apply. " + _reachStatus
        },
        new ServerButtonRow { Id = SavePlantingReachButton, Label = "Save planting reach", Sends = [UnrestrictedReachToggle] }
    ];

    private ServerUiReply SavePlantingReach(ServerUiSubmit submit)
    {
        if (_worldSettings is not { FilePath.Length: > 0 } config || submit.Toggle(UnrestrictedReachToggle) is not bool enabled)
            return ServerUiReply.Refuse("The world's planting settings are unavailable.");

        if (!config.TrySet(UnrestrictedReachKey, enabled, out var error))
            return ServerUiReply.Refuse(error);

        QueuePlantingReach("host saved settings");
        return ServerUiReply.Done("Planting reach preference saved. Kiln applies and syncs item changes during play.");
    }

    private void ApplyPendingPlantingReach(in TickInfo _)
    {
        long now = Environment.TickCount64;
        if (!_plantingReachPending || now < _reachInitialization.NextAt || !HasGrowthAuthority() ||
            _worldSettings is not { FilePath.Length: > 0 } config)
            return;

        bool enabled = config.Value.UnrestrictedPlantingReach;
        if (!enabled || _reachConfigPath != config.FilePath)
            ResetPlantingReach();
        if (!enabled && _reachEdits.Count == 0)
        {
            _plantingReachPending = false;
            return;
        }
        if (!Content.GameDataAvailable || !Content.Available || !Content.Ready || !Items.Available)
        {
            _reachInitialization.Throttle(now);
            _reachStatus = enabled ? "Waiting for the world's stock item data." : "Waiting to restore seedling reach.";
            if (_lastReachWait != _reachStatus)
            {
                _lastReachWait = _reachStatus;
                Log.Info($"Planting reach initialization ({_reachLifecycle}, authority=true, enabled={enabled}): {_reachStatus}");
            }
            return;
        }

        if (!enabled)
            return;

        _reachConfigPath = config.FilePath;
        var scan = ScanPlantingReach();
        bool retry = _reachInitialization.Retry(now, scan.Complete);
        _plantingReachPending = retry;
        int effective = scan.Already + scan.Modified;
        if (scan.Modified > 0 || _effectiveReachCount != effective)
            RefreshPlantingReach();
        _effectiveReachCount = effective;
        _reachStatus = effective > 0
            ? $"Native distance check disabled for {effective} of {scan.Candidates} verified stock seedlings."
            : scan.Candidates == 0
                ? retry ? "Waiting to identify stock seedlings." : "Stock seedlings could not be verified. Reach is unchanged."
                : retry && scan.Pending > 0 ? "Waiting for stock seedling definitions." : "No verified seedling distance checks could be disabled.";
        if (_lastReachScan is not { } previous ||
            (scan with { Modified = 0, Already = effective }) != (previous with { Modified = 0, Already = previous.Already + previous.Modified }) ||
            (!retry && !scan.Complete))
        {
            Log.Info($"Planting reach initialization ({_reachLifecycle}, authority=true, enabled=true): {_reachStatus} " +
                $"Candidates={scan.Candidates}, already unrestricted={scan.Already}, modified={scan.Modified}, " +
                $"pending data={scan.Pending}, unsupported={scan.Unsupported}, failed writes={scan.Failed}.");
        }
        _lastReachScan = scan;
    }

    private ReachScan ScanPlantingReach()
    {
        int candidates = 0, already = 0, applied = 0, pending = 0, unsupported = 0, failed = 0;
        foreach (var item in Items.All)
        {
            if (item.Category != ItemCategory.BuildTools)
                continue;
#pragma warning disable KILNX033 // Use only positive identity matches from both the stock catalog and the live registry.
            string? catalogName = GameItemCatalog.Get(item.Id)?.DebugName;
#pragma warning restore KILNX033
            if (!PlantableItem.MatchesStockReachSeedling(catalogName, item.Name, item.Category, isClone: false))
            {
                if (catalogName is null && PlantableItem.IsStockPlant(item.Name))
                    pending++;
                continue;
            }

            candidates++;
            GameDataEntry? entry = null;
            bool written = false;
            bool attemptedWrite = false;
            try
            {
                entry = Content.ItemData.Get(item.Id.Value);
                if (entry is null)
                {
                    pending++;
                    continue;
                }
                if (entry.Guid != item.Guid || !PlantableItem.MatchesStockReachSeedling(catalogName, entry.Name, item.Category, entry.IsClone))
                {
                    unsupported++;
                    continue;
                }
                if (entry.Get(ReachRestrictionField) is not { Type: ContentValueType.Bool } restriction)
                {
                    unsupported++;
                    continue;
                }
                if (!restriction.Bool)
                {
                    already++;
                    continue;
                }
                if ((bool?)entry.GetJson(ReachRestrictionField)?["writable"] != true)
                {
                    unsupported++;
                    continue;
                }

                attemptedWrite = true;
                entry.Set(ReachRestrictionField, false);
                written = true;
                _reachEdits[entry.Id] = entry;
                if (entry.Get(ReachRestrictionField) is { Type: ContentValueType.Bool, Bool: false })
                {
                    applied++;
                    continue;
                }
            }
            catch (KilnUnavailableException) when (!attemptedWrite)
            {
                pending++;
                continue;
            }
            catch (Exception failure) when (failure is ArgumentException or KeyNotFoundException or InvalidOperationException or KilnUnavailableException)
            {
                // Treat unsupported fields separately from refused writes.
            }
            if (written && entry is not null)
            {
                entry.Reset(ReachRestrictionField);
                _reachEdits.Remove(entry.Id);
            }
            if (attemptedWrite)
                failed++;
            else
                unsupported++;
        }

        return new(candidates, already, applied, pending, unsupported, failed);
    }

    private void ResetPlantingReach()
    {
        if (_reachEdits.Count > 0 && Content.GameDataAvailable)
        {
            foreach (var entry in _reachEdits.Values)
                entry.Reset(ReachRestrictionField);
            _reachEdits.Clear();
            RefreshPlantingReach();
            Log.Info("Restored normal seedling reach by removing Cultivation's item data layers.");
        }
        _reachConfigPath = null;
        if (_effectiveReachCount > 0 && _reachEdits.Count == 0)
        {
            _effectiveReachCount = 0;
            RefreshPlantingReach();
        }
        _reachStatus = "Using normal seedling reach.";
    }

    private void RefreshPlantingReach()
    {
        _footprints.Clear();
        _plantingReachRevision++;
    }
}
