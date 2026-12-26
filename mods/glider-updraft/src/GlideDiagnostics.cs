using Kiln;

namespace GliderUpdraft;

public sealed partial class GliderUpdraftMod
{
    private string DiagnoseGlide(Player player)
    {
        if (Client.IsRemote)
            return "Run this command on the world host or dedicated server.";

        var settings = _config.Value.Assists;
        var world = Client.IsDedicatedServer ? "dedicated server" : "local world host";
        var hostHook = Capabilities.Is("rules.glide_steer") ? "available" : "unavailable";
        var connection = DescribeGlideConnection(player.Entity);
        var requested = $"Requested steering {Format(settings.UpwardSteering)} ({Format(settings.ClimbAngle)}°)";
        var result = $"{player.Name} [{world}, {connection}] | {requested} | Server steering hook {hostHook}";
        if (Rules.Available)
        {
            var rules = Rules.Of(player.Entity);
            var steering = rules.GlideSteer is { } steer ? $"{Format(steer.MaxClimbAngle)}°" : "off";
            var boost = rules.GlideBoost is { } glideBoost ? $"{Format(glideBoost.MaxSpeed)} m/s cap" : "off";
            var denials = rules.Denied.Where(reason => reason.Contains("glid", StringComparison.OrdinalIgnoreCase));
            var denied = string.Join(", ", denials);
            result += $" | Kiln rule snapshot: steering {steering}, sink {Format(rules.GlideSink)}, " +
                $"unlimited stamina {Format(rules.UnlimitedGliding)}, boost {boost} | Gliding {Format(player.IsGliding)}";
            if (denied.Length > 0)
                result += $" | Gliding denials: {denied}";
        }
        else
        {
            result += " | Kiln player rules unavailable";
        }

        Log.Info($"Glide diagnostic (API {Mods.RuntimeApiVersion}): {result}");
        return result;
    }

    private static string DescribeGlideConnection(EntityId player)
    {
        if (Client.IsHosting && Client.LocalPlayer == player)
            return "host player, local prediction";
        if (!Network.Available)
            return "guest, Kiln networking unavailable";
        if (Network.PeerOf(player) is not { } peer)
            return "guest, no matched Kiln peer";

        var rulesChannel = peer.HasChannel("kiln:rules") ? "matched" : "missing or version mismatch";
        return $"guest, Kiln {peer.KilnVersion ?? "unknown"}, {peer.State}, rules channel {rulesChannel}";
    }
}
