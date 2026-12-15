using System.Globalization;
using Kiln;

namespace FoodBuffDuration;

public sealed partial class FoodBuffDurationMod
{
    private const string BuffDismissalKey = "allowBuffDismissal";
    private const string BuffDismissalRow = "allow-buff-dismissal";
    private const string SaveBuffDismissalSetting = "save-buff-dismissal";
    private const string DismissPrefix = "dismiss-";
    private const string RefreshBuffs = "refresh-buffs";
    private const string BuffListCapability = "abilities.buff_list";
    private const uint StarvingBuffId = 0x6ad7cfc4;
    private IDisposable? _buffsWindow;
    private readonly HashSet<EntityId> _pendingDismissals = [];

    private void RegisterBuffsWindow()
    {
        _buffsWindow = ServerUi.Register(new ServerWindow
        {
            Id = "buffs",
            Title = "Buffs",
            Visible = CanViewBuffs,
            Page = BuildBuffsPage,
            Submit = submit => DismissBuff(submit.Viewer, submit.Button)
        });
    }

    private ServerUiReply SaveBuffDismissal(ServerUiViewer viewer, bool? enabled)
    {
        if (!CanEditSettings(viewer))
            return ServerUiReply.Refuse("Only the world host or a server admin can edit this setting.");
        if (enabled is not bool allow)
            return ServerUiReply.Refuse("Choose whether to allow buff dismissal.");
        if (!_config!.TrySet(BuffDismissalKey, allow, out var reason))
            return ServerUiReply.Refuse(reason);

        return ServerUiReply.Done(allow
            ? "Buff dismissal enabled. Open Buffs from the pause menu or the Server tab."
            : "Buff dismissal disabled.");
    }

    private bool CanViewBuffs(ServerUiViewer viewer) => CanDismissBuffs(viewer.Player);

    private bool CanDismissBuffs(EntityId player) =>
        _serverWorld && !player.IsNone && _config?.Value.AllowBuffDismissal == true;

    private static bool BuffRemovalReady() => CanEditBuffData() && Capabilities.Is("abilities.buffs");

    private static ServerPage BuildBuffsPage(ServerUiViewer viewer)
    {
        if (!Capabilities.Is(BuffListCapability) || !BuffRemovalReady())
            return new ServerPage([new ServerTextRow { Id = "status", Text = "Buff dismissal is unavailable in this world." }]);

        return BuildBuffList(DismissibleBuffs(Abilities.BuffsOf(viewer.Player)));
    }

    private static EntityBuff[] DismissibleBuffs(IReadOnlyList<EntityBuff> active) => active
        .Where(IsDismissibleBuff)
        .GroupBy(buff => buff.Id)
        .Where(group => group.Count() == 1)
        .Select(group => group.First())
        .ToArray();

    private static bool IsDismissibleBuff(EntityBuff buff)
    {
        if (buff.Id == 0 || buff.Remaining is { Ticks: <= 0 })
            return false;
        if (buff.Slot == "Buff")
            return buff.Id != ElixirCrazed && TimedConsumableBuffs.Contains(buff.Id);

        return buff.Slot == "Food" && buff.Id != StarvingBuffId && Capabilities.Is("kiln.gamedata") &&
            Content.Buffs.Get(buff.Id) is { } definition && IsNormalFoodBuff(definition);
    }

    private static ServerPage BuildBuffList(IReadOnlyList<EntityBuff> buffs)
    {
        var rows = new List<ServerRow> { new ServerTextRow
        {
            Id = "status",
            Text = buffs.Count == 0 ? "You have no buffs you can dismiss." : "Choose one buff to end it early."
        } };
        foreach (var buff in buffs)
        {
            var name = BuffLabel(buff);
            rows.Add(new ServerButtonRow
            {
                Id = $"{DismissPrefix}{buff.Id:x8}",
                Label = buff.Remaining is TimeSpan time ? $"{name} · {FormatBuffTime(time)}" : name,
                Confirm = $"Dismiss {name}? Its remaining time will be lost."
            });
        }
        rows.Add(new ServerButtonRow { Id = RefreshBuffs, Label = "Refresh buffs" });
        return new ServerPage(rows);
    }

    private static string BuffLabel(EntityBuff buff)
    {
        var name = buff.Id == ElixirBuff ? "Mysterious Flask" : buff.DisplayName;
        if (name.Length <= 40)
            return name;

        int length = char.IsHighSurrogate(name[38]) ? 38 : 39;
        return name[..length] + "…";
    }

    private static string FormatBuffTime(TimeSpan time) => time.TotalHours >= 1
        ? FormattableString.Invariant($"{(long)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}")
        : FormattableString.Invariant($"{time.Minutes}:{time.Seconds:00}");

    private ValueTask<ServerUiReply> DismissBuff(ServerUiViewer viewer, string button)
    {
        if (!CanViewBuffs(viewer))
            return ValueTask.FromResult(ServerUiReply.Refuse("Buff dismissal is disabled or you are outside a world."));
        if (button == RefreshBuffs)
            return ValueTask.FromResult(ServerUiReply.Done());
        if (button.Length != DismissPrefix.Length + 8 || !button.StartsWith(DismissPrefix, StringComparison.Ordinal) ||
            !uint.TryParse(button.AsSpan(DismissPrefix.Length), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint id))
            return ValueTask.FromResult(ServerUiReply.Refuse("Choose a buff to dismiss."));

        return DismissBuff(viewer.Player, id);
    }

    private async ValueTask<ServerUiReply> DismissBuff(EntityId player, uint id)
    {
        if (!CanDismissBuffs(player) || !Capabilities.Is(BuffListCapability) || !BuffRemovalReady())
            return ServerUiReply.Refuse("Buff dismissal is unavailable in this world.");
        if (!_pendingDismissals.Add(player))
            return ServerUiReply.Refuse("A buff dismissal is already in progress.");

        try
        {
            // Use the connection's player and recheck eligibility before acting on a displayed buff.
            var buff = DismissibleBuffs(Abilities.BuffsOf(player)).FirstOrDefault(active => active.Id == id);
            if (buff is null)
                return ServerUiReply.Refuse("That buff is no longer available to dismiss.");

            var result = await Abilities.RemoveBuff(player, buff.Id);
            if (!result.Ok)
                return ServerUiReply.Refuse("The game could not dismiss that buff. Check the refreshed list.");

            // The game's removal can answer before its slot is cleared. Let the world step before redrawing.
            await Context.Scheduler.NextTick();
            Log.Info($"Dismissed buff {buff.Id:x8} ({BuffLabel(buff)}) at the player's request.");
            return ServerUiReply.Done($"Dismissed {BuffLabel(buff)}.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or KilnUnavailableException)
        {
            Log.Warn($"Could not dismiss buff {id:x8}: {error.Message}");
            return ServerUiReply.Refuse("The game could not dismiss that buff. Check the refreshed list.");
        }
        finally
        {
            _pendingDismissals.Remove(player);
        }
    }
}
