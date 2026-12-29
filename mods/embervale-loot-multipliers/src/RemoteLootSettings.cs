using System.Reflection;
using System.Text.Json;
using Kiln;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    private enum SettingsOperation { Read, Apply, AnimalDiagnostics, FruitDiagnostics }

    private sealed record EditorChange(string Key, JsonElement Value);
    private sealed record SettingsRequest(long Id, Guid Token, SettingsOperation Operation, EditorChange[]? Changes = null);
    private sealed record SettingsResponse(long Id, EditorSnapshot? Snapshot, string? Notice,
        ServerTableRow? Diagnostics = null, bool Refused = false);
    private sealed record EditorSnapshot(Guid Token, LootServerSettings Saved, Dictionary<string, int[]> Inherited,
        Dictionary<int, int> ActiveMining, bool MiningRestart, ProducerCard[] Producers, bool DiagnosticsAvailable,
        bool Dedicated, string Version, string KilnVersion);
    private sealed record ProducerCard(ProductionKind Kind, Guid Id, string Label, long CycleTicks, ProducerItem[] Items);
    private sealed record ProducerItem(uint Id, string Name, int Amount, int Capacity);

    private sealed record AuthorityDraft(Guid Token, LootServerSettings Original, long LastUsed);
    private readonly Dictionary<EntityId, AuthorityDraft> _editorAuthorities = [];
    private readonly Dictionary<EntityId, (long Started, int Count)> _remoteRequests = [];
    private NetChannel? _settingsChannel;
    private SettingsResponse? _editorReply;
    private long _editorRequest;
    private long _editorSentAt;
    private int _editorSession;
    private static readonly string EditorVersion = typeof(EmbervaleLootMultipliersMod).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "";

    private void RegisterRemoteSettings()
    {
        if (_settingsChannel is not null || !Network.Available) return;
        _settingsChannel = Network.Channel(ModId + ":settings", "2", required: false, maxMessageBytes: 32768)
            .RegisterJson<SettingsRequest>(ReceiveSettingsRequest, NetDirection.ToServer)
            .RegisterJson<SettingsResponse>(ReceiveSettingsResponse, NetDirection.ToClient);
        Network.Disconnected += DisconnectedSettings;
    }

    private void DisconnectedSettings(NetPeer _) => InvalidateLocalLootPage();

    private void UnregisterRemoteSettings()
    {
        if (_settingsChannel is null) return;
        Network.Disconnected -= DisconnectedSettings;
        _settingsChannel.Dispose();
        _settingsChannel = null;
    }

    internal static bool AllowsRemoteSettings(bool authority, bool inGame, bool permission) =>
        authority && inGame && permission;

    internal static bool CanAcceptEditorReply(long expected, long received, bool inFlight) =>
        inFlight && expected == received;

    internal static (long Started, int Count) CountEditorRequests(long now, long started, int count) =>
        now - started >= 1000 || count == 0 ? (now, 1) : (started, Math.Min(count + 1, 9));

    private void ReceiveSettingsRequest(SettingsRequest request, NetContext context)
    {
        if (request is null || !OwnsWorldNow || _lootConfig is null || _settingsChannel is null || !Players.Available ||
            context.Sender.State != NetPeerState.Ready || context.Player.IsNone) return;
        var player = Players.Find(context.Player);
        if (player is not { InGame: true }) return;

        var viewer = new ServerUiViewer(player.Entity, player.Name, player.SteamId, 0, false);
        var last = _remoteRequests.GetValueOrDefault(player.Entity);
        var rate = CountEditorRequests(Environment.TickCount64, last.Started, last.Count);
        _remoteRequests[player.Entity] = rate;
        if (rate.Count == 9 && last.Count == 9 && rate.Started == last.Started) return;

        var reply = rate.Count > 8
            ? new SettingsResponse(request.Id, null, "Too many settings requests. Try again in a moment.", Refused: true)
            : AllowsRemoteSettings(true, player.InGame, CanEditLoot(viewer))
                ? HandleEditorRequest(player.Entity, request)
                : new SettingsResponse(request.Id, null, "You need permission to edit server settings.", Refused: true);
        _settingsChannel.SendTo(player.Entity, reply);
    }

    private SettingsResponse HandleEditorRequest(EntityId player, SettingsRequest request)
    {
        SettingsResponse Refuse(string message) => new(request.Id, null, message, Refused: true);
        long now = Environment.TickCount64;
        if (!Enum.IsDefined(request.Operation)) return Refuse("Unknown settings action.");
        if (request.Operation == SettingsOperation.Read)
        {
            PruneEditorAuthorities(now);
            if (!_editorAuthorities.ContainsKey(player) && _editorAuthorities.Count >= DraftLimit)
                return Refuse("Too many editors are open. Try again shortly.");
            return new(request.Id, CaptureEditorSnapshot(player, now), "Saved settings loaded.");
        }

        if (!_editorAuthorities.TryGetValue(player, out var draft) || draft.Token != request.Token ||
            now - draft.LastUsed >= DraftLifetime)
            return Refuse("This settings session expired. Refresh to load the host’s current settings.");
        _editorAuthorities[player] = draft with { LastUsed = now };

        if (request.Operation is SettingsOperation.AnimalDiagnostics or SettingsOperation.FruitDiagnostics)
        {
            var (table, notice) = ReadLiveProduction(request.Operation == SettingsOperation.AnimalDiagnostics ? "animals" : "fruit");
            return new(request.Id, null, notice, table);
        }

        if (!TryBuildEditorEdits(draft.Original, request.Changes, out var edits))
            return Refuse("The settings submission contains invalid fields.");
        if (ApplySettingsEdits(edits, out _) is { } failure)
        {
            const string conflict = " changed on the host.";
            int settingEnd = failure.IndexOf(conflict, StringComparison.Ordinal);
            if (settingEnd > 0) failure = FriendlySettingName(failure[..settingEnd]) + conflict + " Refresh and review the current value.";
            return Refuse(failure);
        }
        string saved = edits.Any(edit => IsMiningSetting(edit.Key))
            ? "Saved. Restart the game or dedicated server to apply mining changes." : "Settings saved.";
        return new(request.Id, CaptureEditorSnapshot(player, now), saved);
    }

    private static bool TryBuildEditorEdits(LootServerSettings original, EditorChange[]? changes, out List<LootSettingsFile.Edit> edits)
    {
        edits = [];
        if (changes is null || changes.Length == 0 || changes.Length > LootSettingsFile.Keys.Count()) return false;
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var change in changes)
        {
            if (change?.Key is not { Length: > 0 and <= 64 } key || !keys.Add(key) ||
                !LootSettingsFile.TryDecodeEdit(key, change.Value, out var value)) return false;
            var prior = LootSettingsFile.From(original, key)!;
            if (!LootSettingsFile.Same(prior, value)) edits.Add(new(key, prior, value!));
        }
        return edits.Count > 0;
    }

    private void PruneEditorAuthorities(long now)
    {
        foreach (var player in _editorAuthorities.Where(pair => now - pair.Value.LastUsed >= DraftLifetime)
                     .Select(pair => pair.Key).ToArray())
            _editorAuthorities.Remove(player);
    }

    private EditorSnapshot CaptureEditorSnapshot(EntityId player, long now)
    {
        RefreshLootSettings();
        RefreshActiveMiningRates();
        var token = Guid.NewGuid();
        var saved = _lootConfig.Value;
        _editorAuthorities[player] = new(token, saved, now);
        var startingOdds = new Dictionary<string, int[]>();
        foreach (var tier in AllTiers)
            if (LootOdds.Parse((int[])LootSettingsFile.From(saved, tier.Path)!) is null && ReadInheritedStartingOdds(tier) is { } weights)
                startingOdds[tier.Id] = weights;

        var producers = _productionPreviews.Select(row => new ProducerCard(row.Kind, row.Base.Template, row.Name,
            row.Base.Cycle.Ticks, row.Base.Items.Select(item => new ProducerItem(item.Item.Value, ProduceName(item), item.PerCycle, item.Max)).ToArray()))
            .ToArray();
        return new(token, LootSettingsFile.CopyForEditor(saved), startingOdds, new Dictionary<int, int>(_activeMiningRates), _miningChangedSinceStart,
            producers, Capabilities.Is("taming.produce"), Client.IsDedicatedServer, EditorVersion, Game.KilnVersion);
    }

    private void ReceiveSettingsResponse(SettingsResponse reply, NetContext _)
    {
        if (reply is null || OwnsWorldNow || !CanAcceptEditorReply(Volatile.Read(ref _editorRequest), reply.Id,
            Volatile.Read(ref _editorSentAt) != 0)) return;
        Interlocked.Exchange(ref _editorReply, reply);
    }

    private bool SendEditorRequest(EntityId player, SettingsOperation operation, Guid token, EditorChange[]? edits)
    {
        if (Interlocked.CompareExchange(ref _editorSentAt, Environment.TickCount64, 0) != 0) return false;
        var request = new SettingsRequest(Interlocked.Increment(ref _editorRequest), token, operation, edits);
        if (Client.IsHosting)
        {
            int session = Volatile.Read(ref _editorSession);
            Context.Scheduler.Post(() =>
            {
                if (session != Volatile.Read(ref _editorSession) || request.Id != Volatile.Read(ref _editorRequest) ||
                    _lootConfig is null || !Client.IsHosting || Client.LocalPlayer != player) return;
                Interlocked.Exchange(ref _editorReply, HandleEditorRequest(player, request));
            });
            return true;
        }

        if (_settingsChannel is { ReachesServer: true } channel && channel.SendToServer(request)) return true;
        Interlocked.Exchange(ref _editorSentAt, 0);
        return false;
    }

    private void InvalidateLocalLootPage()
    {
        Interlocked.Increment(ref _editorSession);
        Interlocked.Increment(ref _editorRequest);
        Interlocked.Exchange(ref _editorSentAt, 0);
        Interlocked.Exchange(ref _editorReply, null);
    }
}
