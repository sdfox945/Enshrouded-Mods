using System.Globalization;
using Kiln;

namespace FoodBuffDuration;

public sealed class FoodBuffDurationConfig
{
    [Comment("Multiplier relative to normal food buff duration. Applies to newly consumed food.")]
    [Range(0.5, 10, 0.25)]
    public double Multiplier { get; set; } = 4;

    [Comment("Keep normal food and drink buffs after respawn with their remaining time.")]
    public bool KeepFoodBuffsOnDeath { get; set; }

    [Comment("Multiplier for newly applied timed flask and buff scroll effects. 1 keeps the game's durations.")]
    [Range(0.5, 10, 0.25)]
    public double TimedConsumableDurationMultiplier { get; set; } = 1;
}

public sealed partial class FoodBuffDurationMod : Mod
{
    private const string SettingName = "foodBuffDurationFactor";
    private const string MultiplierKey = "multiplier";
    private const string KeepFoodBuffsOnDeathKey = "keepFoodBuffsOnDeath";
    private const string FoodRetentionRow = "keep-food-buffs-on-death";
    private const string SaveDeathSetting = "save-death-setting";
    private const string DespawnOnDeath = "despawnOnDeath";
    private const string FoodPoisonFlag = "isFoodPoison";
    private const uint HungryBuffId = 0x89cb0b34;

    private ModConfig<FoodBuffDurationConfig>? _config;
    private IDisposable? _settingsWindow;
    private readonly HashSet<uint> _foodRetentionLayers = [];
    private bool _foodRetentionFailed;
    private double _previousMultiplier;
    private double? _appliedMultiplier;

    public override void OnLoad()
    {
        _config = Config.Register<FoodBuffDurationConfig>(ConfigKind.Server);
        _config.Changed += OnConfigChanged;
        if (Content.Available)
            Content.OnReady(_ =>
            {
                ApplyFoodRetention();
                ApplyTimedConsumableMultiplier();
            });

        if (ServerUi.Available)
        {
            _settingsWindow = ServerUi.Register(new ServerWindow
            {
                Id = "settings",
                Title = "Food Buff Duration",
                Visible = CanEditSettings,
                Page = _ => new ServerPage([
                    new ServerFieldRow
                    {
                        Id = MultiplierKey,
                        Label = "Multiplier (0.5–10)",
                        Kind = ServerFieldKind.Text,
                        Value = _config.Value.Multiplier.ToString(CultureInfo.InvariantCulture),
                        MaxBytes = 24
                    },
                    new ServerTextRow { Id = "help", Text = "Applies to food consumed after saving." },
                    new ServerButtonRow { Id = "save", Label = "Save multiplier", Sends = [MultiplierKey] },
                    new ServerToggleRow
                    {
                        Id = FoodRetentionRow,
                        Label = "Keep food buffs on death",
                        Value = _config.Value.KeepFoodBuffsOnDeath
                    },
                    new ServerButtonRow { Id = SaveDeathSetting, Label = "Save death setting", Sends = [FoodRetentionRow] },
                    new ServerFieldRow
                    {
                        Id = TimedConsumableDurationRow,
                        Label = "Timed consumable duration multiplier (0.5–10)",
                        Kind = ServerFieldKind.Text,
                        Value = _config.Value.TimedConsumableDurationMultiplier.ToString(CultureInfo.InvariantCulture),
                        MaxBytes = 24
                    },
                    new ServerTextRow
                    {
                        Id = "consumable-help",
                        Text = "Applies to timed flasks and buff scrolls used after saving. 1× uses normal durations."
                    },
                    new ServerButtonRow
                    {
                        Id = SaveTimedConsumableDuration,
                        Label = "Save consumable multiplier",
                        Sends = [TimedConsumableDurationRow]
                    },
                ]),
                Submit = submit => ValueTask.FromResult(submit.Button switch
                {
                    SaveDeathSetting => SaveFoodRetention(submit.Viewer, submit.Toggle(FoodRetentionRow)),
                    SaveTimedConsumableDuration => SaveTimedConsumableMultiplier(submit.Viewer, submit.Text(TimedConsumableDurationRow)),
                    _ => SaveMultiplier(submit.Viewer, submit.Text(MultiplierKey))
                })
            });
        }

        if (!Settings.Available)
        {
            Log.Warn("Food buff duration could not be applied because Kiln's settings service is unavailable.");
            return;
        }

        if (Settings.Ready)
            ApplyMultiplier();
        else
            Context.Tick.Pre += ApplyWhenSettingsReady;
    }

    private void ApplyWhenSettingsReady(in TickInfo _)
    {
        // A locally hosted world can start before Kiln finds its live settings.
        if (!Settings.Ready)
            return;

        Context.Tick.Pre -= ApplyWhenSettingsReady;
        ApplyMultiplier();
    }

    private void OnConfigChanged(ConfigChangedEvent change)
    {
        if (change.Has(MultiplierKey))
            ApplyMultiplier();
        if (change.Has(KeepFoodBuffsOnDeathKey))
            ApplyFoodRetention();
        if (change.Has(TimedConsumableDurationKey))
            ApplyTimedConsumableMultiplier();
    }

    private static bool CanEditSettings(ServerUiViewer viewer) => !viewer.Player.IsNone &&
        (viewer.Hosted || (Capabilities.Is("kiln.chat") && Commands.IsAdmin(CommandSource.ForPlayer(viewer.Player))));

    private ServerUiReply SaveMultiplier(ServerUiViewer viewer, string? text)
    {
        if (!CanEditSettings(viewer))
            return ServerUiReply.Refuse("Only the world host or a server admin can edit this setting.");

        if (!TryParseMultiplier(text, out var multiplier))
            return ServerUiReply.Refuse("Enter a multiplier between 0.5 and 10, such as 4 or 6.25.");

        return _config!.TrySet(MultiplierKey, multiplier, out var reason)
            ? ServerUiReply.Done(FormattableString.Invariant($"Saved {multiplier:G}×."))
            : ServerUiReply.Refuse(reason);
    }

    private static bool TryParseMultiplier(string? text, out double multiplier) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out multiplier) &&
        double.IsFinite(multiplier);

    private ServerUiReply SaveFoodRetention(ServerUiViewer viewer, bool? enabled)
    {
        if (!CanEditSettings(viewer))
            return ServerUiReply.Refuse("Only the world host or a server admin can edit this setting.");
        if (enabled is not bool keepFood)
            return ServerUiReply.Refuse("Choose whether to keep food buffs on death.");
        if (keepFood && !CanEditBuffData())
            return ServerUiReply.Refuse("Kiln's world buff data is unavailable.");
        if (!_config!.TrySet(KeepFoodBuffsOnDeathKey, keepFood, out var reason))
            return ServerUiReply.Refuse(reason);

        return _foodRetentionFailed
            ? ServerUiReply.Refuse("Saved to config, but the food buff change could not be applied. See the server log.")
            : ServerUiReply.Done(keepFood ? "Keep food buffs on death enabled." : "Keep food buffs on death disabled.");
    }

    private static bool CanEditBuffData() => Content.Available && Content.Ready && Capabilities.Is("kiln.gamedata");

    private static bool IsNormalFoodBuff(GameDataEntry buff) => buff.Id != HungryBuffId &&
        buff.Get("slot").Name == "Food" && buff.Get(FoodPoisonFlag) is { Type: ContentValueType.Bool, Bool: false };

    private void ApplyFoodRetention()
    {
        if (_config is null || !CanEditBuffData())
            return;

        _foodRetentionFailed = false;
        if (!_config.Value.KeepFoodBuffsOnDeath)
        {
            ClearFoodRetention();
            return;
        }

        try
        {
            var buffs = Content.Buffs.Where(IsNormalFoodBuff).ToArray();
            if (buffs.Length == 0)
                throw new InvalidOperationException("No normal food buff definitions were found.");

            int changed = 0;
            foreach (var buff in buffs)
            {
                var flag = buff.Get(DespawnOnDeath);
                if (flag.Type != ContentValueType.Bool)
                    throw new InvalidOperationException($"{buff.Name} has no food buff death flag.");
                if (!flag.Bool)
                    continue;

                buff.Set(DespawnOnDeath, false);
                _foodRetentionLayers.Add(buff.Id);
                changed++;
            }

            if (changed > 0)
                Log.Info($"Food buffs on death enabled for {changed} food and drink buff types.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or KeyNotFoundException or KilnUnavailableException)
        {
            _foodRetentionFailed = true;
            ClearFoodRetention();
            Log.Warn($"Could not enable food buff retention: {error.Message}");
        }
    }

    private void ClearFoodRetention()
    {
        if (!Capabilities.Is("kiln.gamedata"))
            return;

        foreach (uint id in _foodRetentionLayers)
            Content.Buffs.Get(id)?.Reset(DespawnOnDeath);
        _foodRetentionLayers.Clear();
    }

    private void ApplyMultiplier()
    {
        if (_config is null || !Settings.Ready)
            return;

        if (!Settings.Has(SettingName) || Settings.Get(SettingName) is not double current)
        {
            Log.Warn("This game build does not expose the world's food buff duration setting.");
            return;
        }

        var requested = _config.Value.Multiplier;
        if (current == requested)
            return;

        if (!Settings.TrySet(SettingName, requested, out var change, out var error, anyValue: true))
        {
            Log.Warn($"Could not set food buff duration: {error}");
            return;
        }

        if (change is not { Changed: true, After: double applied })
            return;

        if (_appliedMultiplier != current)
            _previousMultiplier = current;

        _appliedMultiplier = applied;
        Log.Info(FormattableString.Invariant($"Food buff duration set to {applied:G}× (previously {current:G}×)."));
    }

    public override void OnUnload()
    {
        _settingsWindow?.Dispose();
        Context.Tick.Pre -= ApplyWhenSettingsReady;
        if (_config is not null)
            _config.Changed -= OnConfigChanged;

        if (_appliedMultiplier is not double applied || !Settings.Ready || !Settings.Has(SettingName) ||
            Settings.Get(SettingName) is not double current || current != applied)
            return;

        if (Settings.TrySet(SettingName, _previousMultiplier, out _, out var error, anyValue: true))
            Log.Info(FormattableString.Invariant($"Food buff duration restored to {_previousMultiplier:G}×."));
        else
            Log.Warn($"Could not restore food buff duration: {error}");
    }
}
