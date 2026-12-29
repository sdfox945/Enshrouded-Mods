using Kiln;
using Kiln.Testing;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    private string? _buffFault;
    private bool _buffRuntimeFault;
    private readonly Dictionary<EntityId, ulong> _buffNotified = [];
    private long _buffAlertAt;

    private static bool RegistrationReady(string state, string? error) =>
        error is null or "" && state is "registered" or "restored";

    private void BuffFault(string reason)
    {
        _buffRuntimeFault |= _paused.Count > 0;
        if (_buffFault is not null) return;
        _buffFault = reason;
        _buffNotified.Clear();
        Log.Warn("Embervale Lanterns administrator alert: " + reason +
            " Restart the server when convenient, then verify buff registration.");
    }

    private void ClearBuffFault()
    {
        if (_buffRuntimeFault && _paused.Count > 0) return;
        _buffRuntimeFault = false;
        _buffFault = null;
        _buffNotified.Clear();
    }

    private void ResetBuffAlerts()
    {
        _buffFault = null;
        _buffRuntimeFault = false;
        _buffNotified.Clear();
        _buffAlertAt = 0;
    }

    private static bool MayReceiveBuffAlert(bool host, bool admin, PlayerPermissions rights) =>
        host || admin || (rights & PlayerPermissions.KickBan) != 0;

    private void NotifyBuffFailure(long now)
    {
        if (now < _buffAlertAt) return;
        _buffAlertAt = now + 2000;
        if (_buffFault is null || _gameplay?.Value.RegisterModifiers != true) return;
        var eligible = new HashSet<EntityId>();
        foreach (var player in Players.All)
        {
            bool host = Client.IsHosting && player.Entity == Client.LocalPlayer;
            bool admin = player.IsAdminKnown && player.IsAdmin &&
                Capabilities.Is("players.admin_rights");
            if (!player.InGame || !MayReceiveBuffAlert(host, admin, player.Permissions)) continue;
            eligible.Add(player.Entity);
            if (_buffNotified.TryGetValue(player.Entity, out var joined) && joined == player.JoinedStep) continue;
            string text = BuffWarning(_buffRuntimeFault);
            if (host) Client.Post(() => Hud.Toast(text, seconds: 12));
            else if (_channel?.SendTo(player.Entity, new LanternHint(text)) != true) continue;
            _buffNotified[player.Entity] = player.JoinedStep;
        }
        foreach (var entity in _buffNotified.Keys.ToArray())
            if (!eligible.Contains(entity)) _buffNotified.Remove(entity);
    }

    // This message crosses the existing protocol-15 String(256) field.
    // Detailed native reasons remain in the server log and administration page.
    private static string BuffWarning(bool runtime) => runtime
        ? "Embervale Lanterns warning. A player's lantern bonus failed after recovery. Rejoin to retry. Check Gameplay in the Server menu and preserve the server log."
        : "Embervale Lanterns warning. Lantern bonus registration is incomplete. Affected passives or frost resistance are unavailable. Restart the server when convenient, then check Gameplay in the Server menu.";

    [KilnTest]
    public void BuffFailureDetectionAndRecipients()
    {
        if (!RegistrationReady("registered", null) || !RegistrationReady("restored", ""))
            throw new Exception("Registered definitions should be usable.");
        foreach (var state in new[] { "error", "waiting", "defined", "pending" })
            if (RegistrationReady(state, null)) throw new Exception("Unregistered definition accepted.");
        if (System.Text.Encoding.UTF8.GetByteCount(BuffWarning(false)) > 256 ||
            System.Text.Encoding.UTF8.GetByteCount(BuffWarning(true)) > 256)
            throw new Exception("Warning exceeds its network field.");
        if (RegistrationReady("registered", "out of reach"))
            throw new Exception("A reported error must prevent readiness.");
        if (MayReceiveBuffAlert(false, false, 0) ||
            !MayReceiveBuffAlert(true, false, 0) ||
            !MayReceiveBuffAlert(false, true, 0) ||
            !MayReceiveBuffAlert(false, false, PlayerPermissions.KickBan))
            throw new Exception("Administrator notification permissions changed.");
    }
}
