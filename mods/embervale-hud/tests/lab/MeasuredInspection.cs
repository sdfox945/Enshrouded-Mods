using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Kiln;
using Kiln.Testing;
namespace EmbervaleHud;

public static class MeasuredInspection
{
    // Same fixture compiled alongside the two Lab builds. No changes to release source.
    [KilnTest]
    public static async Task TimedTargetReads()
    {
        var settings = Config.All.OfType<ModConfig<ServerSettings>>().Single();
        var server = new EnemyServer(settings);
        var origin = new WorldPosition(3805.8, 833.0, 1433.8);
        var player = await Spawn.Entity("1_Player", origin);
        var enemy = await Spawn.Entity("Enemy_Vukah_Melee", origin with { X = origin.X + 4 });
        var values = new ServerSettings();
        values.Targets.RequireVoxelVisibility = false;
        var candidates = new[] { enemy };
        var stats = new List<double>();
        int samples = 0;
        for (int i = 0; i < 36; i++)
        {
            await Task.Delay(55);
            var pos = World.Position(enemy) ?? throw new InvalidOperationException("Enemy despawned");
            var start = pos with { X = pos.X - 8, Y = pos.Y + 1 };
            var aim = new PlayerAim(start, Vector3.UnitX, Quaternion.Identity, 0, 1, PlayerStateOrigin.Server);
            long begin = Stopwatch.GetTimestamp();
            for (int j = 0; j < 6; j++)
                if (server.ReadCameraTarget(player, start, aim, candidates, values) is { } result && result.Entity == enemy)
                    samples++;
            double micros = Stopwatch.GetElapsedTime(begin).TotalMicroseconds / 6;
            if (i >= 4) stats.Add(micros);
        }
        if (samples != 216) throw new InvalidOperationException($"Target samples {samples}/216");
        File.WriteAllText(Path.Combine(Config.Directory, "hud-read-timings.lab.json"),
            JsonSerializer.Serialize(new { samples, microsecondsPerRead = stats }));
    }
}
