using System.Globalization;
using Kiln;
using Kiln.Registry;

namespace GliderUpdraft;

[RegistryEntryPoints(RegistryEntryPoint.WorldLoad)]
public sealed partial class GliderUpdraftMod : Mod
{
    private const string UpdraftId = "game:movement_tool_hangglider_updraft_skill";
    private static readonly string[] GliderIds =
    [
        "game:tool_glider_t1", "game:tool_glider_t2", "game:tool_glider_t3", "game:tool_glider_t4_reward"
    ];

    private sealed record RegistrySettings(GliderSettings Common, GliderSettings[] Tiers, UpdraftSettings Updraft);

    private ModConfig<FlightSettings> _config = null!;
    private volatile RegistrySettings? _registrySettings;
    private RuleSet? _assists;
    private string? _registryError;
    private CommandInfo _glideCommand = null!;

    public override void OnLoad()
    {
        _config = Config.Register<FlightSettings>(ConfigKind.Server);
        _config.Changed += ConfigChanged;
        CaptureRegistrySettings();
        ApplyAssists();
        Context.Tick.Pre += GrantReadyBoosts;
        RegisterCommands();
        RegisterSettingsWindow();
        RegisterGliderZoom();
        // Kiln registers the WorldLoad entry point after OnLoad returns.
        Context.Scheduler.Post(QueueRegistryUpdate);
    }

    public override void OnUnload()
    {
        _config.Changed -= ConfigChanged;
        Context.Tick.Pre -= GrantReadyBoosts;
        UnregisterGliderZoom();
        _settingsWindow?.Dispose();
        ClearDelayedBoost();
        _assists?.Dispose();
    }

    [Subscribe]
    private void ServerStarted(ServerStartedEvent _) => ApplyAssists();

    private void ConfigChanged(ConfigChangedEvent change)
    {
        if (change.Changed.Any(IsAssist))
            ApplyAssists();

        if (change.Changed.Any(path => !IsAssist(path)))
        {
            CaptureRegistrySettings();
            QueueRegistryUpdate();
        }
    }

    private void CaptureRegistrySettings()
    {
        var settings = _config.Value;
        _registrySettings = new(settings.Glider with { },
            [settings.Tier1 with { }, settings.Tier2 with { }, settings.Tier3 with { }, settings.Tier4 with { }],
            settings.Updraft with { });
    }

    private void QueueRegistryUpdate()
    {
        if (!Registries.Available)
            _registryError = "Kiln's live registry is unavailable.";
        else
        {
            var result = Registries.Reauthor();
            _registryError = result.Ok ? null : result.Reason ?? "Kiln refused the registry update.";
        }

        if (_registryError is { } reason)
            Log.Warn(reason);
    }

    public override void OnRegistry(RegistryContext context)
    {
        if (Client.IsRemote || context.Phase != RegistryPhase.Alter || !Registries.Available ||
            _registrySettings is not { } settings)
            return;

        var stage = Registries.For(context);
        for (int i = 0; i < GliderIds.Length; i++)
        {
            foreach (var item in stage.Items.Select(GliderIds[i]))
                TuneGlider(item.Glider, settings.Common, settings.Tiers[i]);
        }

        foreach (var updraft in stage.Abilities.Select(UpdraftId))
            TuneUpdraft(updraft, stage.Entries("abilities")[updraft.Id], settings.Updraft);
    }

    private static void TuneGlider(ItemGlider glider, GliderSettings common, GliderSettings tier)
    {
        // Skip neutral settings so other mods can own fields this mod has not been asked to change.
        if (common.Acceleration * tier.Acceleration != 1) glider.Acceleration *= common.Acceleration * tier.Acceleration;
        if (common.ForwardDrag * tier.ForwardDrag != 1) glider.DragForward *= common.ForwardDrag * tier.ForwardDrag;
        if (common.SidewaysDrag * tier.SidewaysDrag != 1) glider.DragSideways *= common.SidewaysDrag * tier.SidewaysDrag;
        if (common.VerticalDrag * tier.VerticalDrag != 1) glider.DragVertical *= common.VerticalDrag * tier.VerticalDrag;
        if (common.TurnSpeed * tier.TurnSpeed != 1) glider.YawSpeed *= common.TurnSpeed * tier.TurnSpeed;
        if (common.PitchSpeed * tier.PitchSpeed != 1) glider.PitchSpeed *= common.PitchSpeed * tier.PitchSpeed;
        if (common.BankSpeed * tier.BankSpeed != 1) glider.RollSpeed *= common.BankSpeed * tier.BankSpeed;
    }

    private static void TuneUpdraft(AbilityEntry updraft, RegistryEntry entry, UpdraftSettings settings)
    {
        foreach (var impulse in updraft.Impulses)
        {
            if (settings.Lift != 1) impulse.Upright.Y *= settings.Lift;
            if (settings.Duration != 1) impulse.Duration *= settings.Duration;
        }

        if (settings.ManaCost != 1)
        {
            foreach (var cost in updraft.Costs)
            {
                if (entry.Get<int?>($"costs[{cost.Index}].mana") is { } mana)
                {
                    var amount = Math.Round(mana * settings.ManaCost, MidpointRounding.AwayFromZero);
                    cost.Mana = (int)Math.Clamp(amount, int.MinValue, int.MaxValue);
                }
            }
        }
    }

    private void ApplyAssists()
    {
        if (Client.IsRemote)
            return;

        var settings = _config.Value.Assists;
        if (!Rules.Available)
        {
            ClearDelayedBoost();
            if (WantsAssists(settings))
                Log.Warn("Kiln's player rules are unavailable. Flight assists were not applied.");
            return;
        }

        var boost = settings.SprintBoost ? new GlideBoostRule
        {
            Thrust = settings.BoostThrust,
            MaxSpeed = settings.BoostSpeed,
            Climb = settings.BoostClimb,
            Coast = settings.BoostCoast,
            Lift = settings.BoostLift
        } : null;
        ConfigureBoostDelay(boost, settings.BoostDelaySeconds);

        var rules = new PlayerRules
        {
            UnlimitedGliding = settings.UnlimitedGliding ? true : null,
            GlideSink = settings.Sink != 1 ? settings.Sink : null,
            GlideSteer = settings.UpwardSteering ? new GlideSteerRule { MaxClimbAngle = settings.ClimbAngle } : null,
            GlideBoost = settings.BoostDelaySeconds == 0 ? boost : null
        };
        if (rules is { UnlimitedGliding: null, GlideSink: null, GlideSteer: null, GlideBoost: null })
        {
            _assists?.Dispose();
            _assists = null;
        }
        else if (_assists is null)
            _assists = Rules.Apply(RuleScope.Everyone, rules, label: "Glider & Updraft Tweaks assists");
        else
            _assists.Update(rules);
    }

    private static bool WantsAssists(AssistSettings settings) =>
        settings.UnlimitedGliding || settings.Sink != 1 || settings.UpwardSteering || settings.SprintBoost;

    private static bool IsAssist(string path) => path.StartsWith("assists.", StringComparison.OrdinalIgnoreCase);

    private void RegisterCommands()
    {
        _glideCommand = Commands.Register(Commands.Literal("glide")
            .Executes(c => c.Reply(Status()))
            .Then(Commands.Literal("status").Executes(c => c.Reply(Status())))
            .Then(Commands.Literal("diagnose")
                .Then(Commands.Argument("player", Arg.Player())
                    .Executes(c => c.Reply(DiagnoseGlide(c.Get<Player>("player"))))))
            .Then(Commands.Literal("list")
                .Executes(c => c.Reply("Sections: glider, tier1, tier2, tier3, tier4, updraft, assists. Use /glide list <section>."))
                .Then(Commands.Argument("section", Arg.Choice("glider", "tier1", "tier2", "tier3", "tier4", "updraft", "assists"))
                    .Executes(c => c.Reply(List(c.Get<string>("section"))))))
            .Then(Commands.Literal("get")
                .Then(Commands.Argument("setting", SettingArgument()).Executes(c => c.Reply(Get(c.Get<string>("setting"))))))
            .Then(Commands.Literal("set")
                .Then(Commands.Argument("setting", SettingArgument())
                    .Then(Commands.Argument("value", Arg.Word())
                        .Executes(c => c.Reply(Set(c.Get<string>("setting"), c.Get<string>("value")))))))
            .Then(Commands.Literal("reset")
                .Then(Commands.Argument("setting", SettingArgument()).Executes(c => c.Reply(Reset(c.Get<string>("setting"))))))
            .Then(Commands.Literal("reapply").Executes(c => c.Reply(Reapply()))),
            CommandPermission.Admin, "Inspect and adjust the server's Glider & Updraft Tweaks settings. The editor is in Kiln > Server.").Info;
    }

    private ArgumentType SettingArgument() => Arg.Suggest((prefix, _) => _config.Entries
        .Select(entry => entry.Path)
        .Where(path => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        .ToArray());

    private string Status()
    {
        var changed = _config.Entries.Where(entry => !Equals(entry.Value, entry.Default))
            .Select(entry => $"{entry.Path}={Format(entry.Value)}").ToArray();
        return (changed.Length == 0 ? "All settings have their vanilla defaults." : string.Join(", ", changed))
            + (_registryError is { } error ? $" Registry update: {error}" : "")
            + (WantsAssists(_config.Value.Assists) && !Rules.Available ? " Kiln's flight rules are unavailable." : "");
    }

    private string List(string section) => string.Join(", ", _config.Entries
        .Where(entry => entry.Path.StartsWith(section + ".", StringComparison.OrdinalIgnoreCase))
        .Select(entry => $"{entry.Path}={Format(entry.Value)}"));

    private string Get(string path) => Find(path) is { } entry
        ? $"{entry.Path} = {Format(entry.Value)} (default {Format(entry.Default)})"
        : throw Unknown(path);

    private string Reset(string path) => Find(path) is { } entry ? Set(entry.Path, entry.Default) : throw Unknown(path);

    private string Set(string path, object? value)
    {
        if (Find(path) is not { } entry)
            throw Unknown(path);
        if (!_config.TrySet(entry.Path, value, out var error))
            throw new CommandException(error);

        var saved = $"{entry.Path} = {Format(_config.Get(entry.Path))}. Saved to the server config.";
        return IsAssist(entry.Path) || _registryError is null ? saved : $"{saved} {_registryError}";
    }

    private string Reapply()
    {
        CaptureRegistrySettings();
        ApplyAssists();
        QueueRegistryUpdate();
        return _registryError ?? "Registry update queued with the saved settings.";
    }

    private ConfigEntry? Find(string path) => _config.Entries
        .FirstOrDefault(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase));

    private static CommandException Unknown(string path) => new($"Unknown setting '{path}'. Use /glide list <section>.");

    private static string Format(object? value) => value is bool enabled
        ? (enabled ? "on" : "off")
        : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
}
