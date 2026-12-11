using System.Numerics;
using Kiln;
using Kiln.Testing;

namespace EnemyWeaknessHud;

public static class LabChecks
{
    [KilnTest]
    public static void LockMarkerUsesTheCombatTarget()
    {
        var targets = new Ecs.NetworkSelectedTargets { combatTargetSupportsHardLock = true };
        targets.targetIds[(int)Ecs.TargetType.Combat] = new Ecs.GameObjectId { value = 2048, type = Ecs.GameObjectType.Entity };
        targets.targetIds[(int)Ecs.TargetType.HardLockCandidate] = new Ecs.GameObjectId { value = 4096, type = Ecs.GameObjectType.Entity };
        Check(TargetLock.CombatTarget(in targets) == new EntityId(2048), "the candidate is not the chosen combat target");
        targets.combatTargetSupportsHardLock = false;
        Check(TargetLock.CombatTarget(in targets).IsNone, "a target without hard-lock support must not get a marker");
        targets.combatTargetSupportsHardLock = true;
        targets.targetIds[(int)Ecs.TargetType.Combat] = new Ecs.GameObjectId { value = 2048, type = Ecs.GameObjectType.SnappingBox };
        Check(TargetLock.CombatTarget(in targets).IsNone, "non-entity ids must not produce a target marker");
    }

    [KilnTest]
    public static void AffinityUsesZeroAndConfigurableThreshold()
    {
        Check(EnemyDisplay.Classify(0, 30) == Affinity.Immunity, "zero stays immune at any threshold");
        Check(EnemyDisplay.Classify(0.001f, 0) == Affinity.Resistance, "small positive values are resistance");
        Check(EnemyDisplay.Classify(1, 0) == Affinity.Neutral, "normal damage stays neutral");
        Check(EnemyDisplay.Classify(0.95f, 10) == Affinity.Neutral, "a small resistance can be hidden");
        Check(EnemyDisplay.Classify(1.1f, 10) == Affinity.Weakness, "the threshold itself appears");
        Check(EnemyDisplay.Classify(0.75f, 10) == Affinity.Resistance, "large resistance appears");
    }

    [KilnTest]
    public static void WireRoundTripPreservesTargetAndCombatState()
    {
        var aim = new EntityId(2048);
        var request = new InspectRequest(28, 3, aim, false, true);
        var requestWriter = new NetWriter();
        request.Encode(requestWriter);
        var requestReader = new NetReader(requestWriter.WrittenSpan);
        Check(InspectRequest.Decode(ref requestReader) == request && requestReader.End, "inspect request must round-trip");
        var paddedRequest = new byte[requestWriter.WrittenSpan.Length + 2];
        requestWriter.WrittenSpan.CopyTo(paddedRequest);
        var paddedRequestReader = new NetReader(paddedRequest);
        Check(InspectRequest.Decode(ref paddedRequestReader) == request, "padding is not an opt-in to crosshair levels");
        var extendedRequest = request with { Crosshair = true, IncludeCrosshairLevel = true };
        var extendedWriter = new NetWriter();
        extendedRequest.Encode(extendedWriter);
        extendedWriter.WrittenSpan.CopyTo(paddedRequest);
        paddedRequestReader = new NetReader(paddedRequest);
        Check(InspectRequest.Decode(ref paddedRequestReader) == extendedRequest, "the crosshair-level opt-in survives padding");

        var enemy = new EnemyReading(aim, "Vukah", new(12, 41, -2), 9, 0.5f, 0.75f, [1, 0, 1, 0, 0.5f, 2, 1, 1], Level: 24);
        var second = enemy with { Entity = new(4096), Level = 7 };
        var reply = new EnemySnapshot(28, 3, aim, true, null, [enemy, second], PlayerLevel: 15);
        var writer = new NetWriter();
        reply.Encode(writer);
        var reader = new NetReader(writer.WrittenSpan);
        var decoded = EnemySnapshot.Decode(ref reader);
        Check(decoded.Session == 28 && decoded.Sequence == 3 && decoded.InCombat && decoded.Crosshair is null &&
            decoded.Aim == aim && decoded.Overhead[0].Entity == aim && decoded.Overhead[0].Stun == 0.75f &&
            decoded.Overhead[0].Factors.SequenceEqual(enemy.Factors) && decoded.Overhead[0].Level == 24 &&
            decoded.Overhead[1].Entity == second.Entity && decoded.Overhead[1].Level == 7 && decoded.PlayerLevel == 15 && reader.End,
            "combat data and the full overhead reading must round-trip");

        var legacyWriter = new NetWriter();
        legacyWriter.UInt32(28).UInt32(3).Entity(aim).Bool(true).Bool(false).Byte(2);
        enemy.Encode(legacyWriter);
        second.Encode(legacyWriter);
        Check(writer.WrittenSpan[..legacyWriter.WrittenSpan.Length].SequenceEqual(legacyWriter.WrittenSpan),
            "the new snapshot must keep the original wire layout before the level data");
        var legacyReader = new NetReader(legacyWriter.WrittenSpan);
        var legacy = EnemySnapshot.Decode(ref legacyReader);
        Check(legacyReader.End && legacy.PlayerLevel == 0 && legacy.Overhead.Length == 2 &&
            legacy.Overhead.All(reading => reading.Level == 0),
            "older servers can still send snapshots without levels");
        var paddedLegacy = new byte[legacyWriter.WrittenSpan.Length + 3];
        legacyWriter.WrittenSpan.CopyTo(paddedLegacy);
        legacyReader = new NetReader(paddedLegacy);
        legacy = EnemySnapshot.Decode(ref legacyReader);
        Check(legacyReader.End && legacy.Overhead.All(reading => reading.Level == 0),
            "padding after a legacy snapshot does not count as level data");
    }

    [KilnTest]
    public static void TransportPaddingPreservesLevelsAndEmptyReplies()
    {
        var aim = new EntityId(2048);
        var enemy = new EnemyReading(aim, "Vukah", new(12, 41, -2), 9, 0.5f, 0.75f, [1, 0, 1, 0, 0.5f, 2, 1, 1], Level: 24);
        var empty = new EnemySnapshot(28, 3, aim, false, null, []);
        EnemySnapshot[] replies =
        [
            empty,
            empty with { Crosshair = enemy with { Level = 0 } },
            empty with { Overhead = [enemy], PlayerLevel = 15 },
            empty with { Crosshair = enemy, PlayerLevel = 15 },
            empty with { Crosshair = enemy, Overhead = [enemy with { Entity = new(4096), Level = 7 }], PlayerLevel = 15 },
        ];
        foreach (var reply in replies)
        {
            var writer = new NetWriter();
            reply.Encode(writer);
            for (int padding = 0; padding <= 3; padding++)
            {
                var padded = new byte[writer.WrittenSpan.Length + padding];
                writer.WrittenSpan.CopyTo(padded);
                var reader = new NetReader(padded);
                var decoded = EnemySnapshot.Decode(ref reader);
                Check(reader.End && decoded.PlayerLevel == reply.PlayerLevel &&
                    decoded.Crosshair?.Level == reply.Crosshair?.Level &&
                    decoded.Overhead.Select(reading => reading.Level).SequenceEqual(reply.Overhead.Select(reading => reading.Level)),
                    $"snapshot data must survive {padding} bytes of transport padding");
            }
        }
    }

    [KilnTest]
    public static void NeutralEnemiesAndEmptyStunFollowHudSettings()
    {
        var neutral = new EnemyReading(new(2048), "Enemy", new(), 40, 1f, 0f, [1, 1, 1, 1, 1, 1, 1, 1]);
        var style = OverlayStyle.From(new ClientSettings());
        var display = EnemyDisplay.Make(neutral, style, detailed: false);
        Check(display.HasOverhead(style) && !display.ShowsStun(style), "neutral enemies still show health and hide an empty gauge");
        var stunOnly = style with { Health = false, EmptyStun = true };
        Check(display.HasOverhead(stunOnly) && display.ShowsStun(stunOnly), "empty stun can display without the health bar");
        Check(!display.HasOverhead(stunOnly with { Stun = false }), "disabled indicators hide an otherwise empty HUD");
        Check(!EnemyDisplay.Make(neutral with { Stun = float.NaN }, style, detailed: false).ShowsStun(stunOnly),
            "missing enemy stamina must never appear as an empty or full gauge");
        var leveled = neutral with { Level = 24 };
        Check(EnemyDisplay.Make(leveled, style, detailed: false).LevelLabel == "24", "the overhead level is numeric");
        Check(EnemyDisplay.Make(leveled, style with { Health = false }, detailed: true).LevelLabel == "24",
            "the crosshair panel shows the numeric level even without overhead health bars");
        Check(EnemyDisplay.Make(leveled, style with { EnemyLevel = false }, detailed: true).LevelLabel is null &&
            EnemyDisplay.Make(leveled, style with { EnemyLevel = false }, detailed: false).LevelLabel is null &&
            EnemyDisplay.Make(leveled, style with { Health = false }, detailed: false).LevelLabel is null &&
            EnemyDisplay.Make(leveled with { IsSpawner = true }, style, detailed: false).LevelLabel is null &&
            display.LevelLabel is null,
            "levels are hidden when disabled, on spawners, when missing, and overhead without health bars");
        Check(EnemyOverlay.ViewportScale(1920, 1080) == 1f && EnemyOverlay.ViewportScale(3840, 2160) == 2f,
            "overlay scale is based on viewport dimensions");
    }

    [KilnTest]
    public static void LevelColorComparesEnemyToViewer()
    {
        var style = OverlayStyle.From(new ClientSettings());
        var green = new Color(159, 229, 155);
        var neutral = new Color(245, 241, 231);
        var red = new Color(244, 145, 148);
        Check(style.EnemyLevelColorThreshold == 5, "the default level threshold must be five");
        const int playerLevel = 20;
        for (int threshold = 1; threshold <= 10; threshold++)
        {
            var configured = OverlayStyle.From(new ClientSettings { EnemyLevelColorThreshold = threshold });
            Check(EnemyOverlay.LevelColor(playerLevel - threshold, playerLevel, configured).Equals(green) &&
                EnemyOverlay.LevelColor(playerLevel + threshold, playerLevel, configured).Equals(red),
                $"both boundaries must be inclusive at threshold {threshold}");
            Check(EnemyOverlay.LevelColor(playerLevel - threshold + 1, playerLevel, configured).Equals(neutral) &&
                EnemyOverlay.LevelColor(playerLevel, playerLevel, configured).Equals(neutral) &&
                EnemyOverlay.LevelColor(playerLevel + threshold - 1, playerLevel, configured).Equals(neutral),
                $"levels inside threshold {threshold} must be off-white");
        }
        Check(EnemyOverlay.LevelColor(10, playerLevel, style).Equals(green) &&
            EnemyOverlay.LevelColor(30, playerLevel, style).Equals(red), "colors must extend beyond the boundaries");
        Check(EnemyOverlay.LevelColor(30, 0, style).Equals(neutral) &&
            EnemyOverlay.LevelColor(30, playerLevel, style with { ColorEnemyLevels = false }).Equals(neutral),
            "unknown player level or disabled coloring must leave the label neutral");
    }

    [KilnTest]
    public static async Task DestructibleSpawnerGetsAHealthOnlyReading()
    {
        var config = Config.All.OfType<ModConfig<ServerSettings>>().Single();
        const string visibility = "requireVoxelVisibility";
        const string spawners = "includeDestructibleSpawners";
        bool beforeVisibility = config.Value.RequireVoxelVisibility;
        bool beforeSpawners = config.Value.IncludeDestructibleSpawners;
        var origin = new WorldPosition(3805.8, 833.0, 1433.8);
        var player = await Spawn.Entity("1_Player", origin);
        var position = origin with { X = origin.X + 6 };
        const string template = "Spawnpoint_Trigger_Respawner_BonePile_Dungeon_Group_HollowHall_05";
        var spawner = await Spawn.Entity(template, position);
        try
        {
            Check(config.TrySet(visibility, false, out var error), error);
            Check(config.TrySet(spawners, true, out error), error);
            var server = new EnemyServer(config);
            await Task.Delay(150);
            Check(server.TryRequest(player, new(13, 1, spawner, true, true), out var result), "the spawner query must answer");
            Check(result.Crosshair is null && result.Overhead.SingleOrDefault() is { IsSpawner: true, Health: 1 } reading &&
                float.IsNaN(reading.Stun) && reading.Factors.All(float.IsNaN),
                $"the Hollow Halls spawner has an overhead health bar only (live {Combat.GetHealth(spawner)}, destructible {World.Has(spawner, "Destructible")}, random {World.Has(spawner, "RandomSpawner")}, trigger {World.Has(spawner, "TriggerSpawner")}, {Spawn.Inspect(spawner)})");

            var unrelated = await Spawn.Entity("LootPickup_RandomLoot_Spawner_empty", position with { X = position.X + 3 });
            await Task.Delay(150);
            Check(server.TryRequest(player, new(13, 2, unrelated, false, true), out result) && result.Overhead.Length == 0,
                "a loot spawner does not show a health bar");

            Check(config.TrySet(spawners, false, out error), error);
            await Task.Delay(150);
            Check(server.TryRequest(player, new(13, 3, spawner, false, true), out result) && result.Overhead.Length == 0,
                "the server can disable destructible spawners");
        }
        finally
        {
            _ = config.TrySet(visibility, beforeVisibility, out _);
            _ = config.TrySet(spawners, beforeSpawners, out _);
        }
    }

    [KilnTest]
    public static async Task ServerReadsLiveEnemyAndRespectsDisplayPolicy()
    {
        var config = Config.All.OfType<ModConfig<ServerSettings>>().Single();
        const string visibility = "requireVoxelVisibility";
        const string overhead = "allowOverheadStrip";
        const string range = "maxDistanceMeters";
        var beforeVisibility = config.Value.RequireVoxelVisibility;
        var beforeOverhead = config.Value.AllowOverheadStrip;
        var beforeRange = config.Value.MaxDistanceMeters;
        var origin = new WorldPosition(3805.8, 833.0, 1433.8);
        var player = await Spawn.Entity("1_Player", origin);
        var enemy = await Spawn.Entity("Enemy_Vukah_Melee", origin with { X = origin.X + 4 });
        var distant = await Spawn.Entity("Enemy_Vukah_Melee", origin with { X = origin.X + 80 });
        try
        {
            Check(config.TrySet(visibility, false, out var error), error);
            Check(config.TrySet(overhead, true, out error), error);
            Check(config.TrySet(range, 60, out error), error);
            var service = new EnemyServer(config);
            var creature = Creatures.Of(enemy);
            float magical = creature.Resistance[DamageKind.MagicalBase] * creature.Resistance[DamageKind.MagicalMultiplier] +
                creature.Resistance[DamageKind.MagicalAdder];
            Check(magical > 0, $"the live Vukah must have positive magical susceptibility ({magical})");
            creature.Resistance[DamageKind.Fire] = 0.5f;
            creature.Resistance[DamageKind.Ice] = 2f;
            creature.Resistance[DamageKind.Fog] = 0f;
            await Task.Delay(150);
            if (!Attributes.Available || Attributes.Get(enemy, GameAttribute.Stamina) is not { Max: int maximum } || maximum <= 0)
                throw new InvalidOperationException("The Vukah must have live stamina.");
            Check(Attributes.TrySet(enemy, GameAttribute.Stamina, maximum / 2, out _), "the lab can reduce Vukah stamina");
            Check(service.TryRequest(player, new(12, 1, enemy, true, true, IncludeCrosshairLevel: true), out var result),
                "first query must answer");
            var reading = result.Crosshair;
            Check(reading is not null && reading.Entity == enemy && result.Overhead.Single().Entity == enemy,
                "the same live enemy must be eligible for both displays");
            Check(creature.Inspect() is { Level: > 0 } live && result.Overhead.Single().Level == live.Level &&
                reading!.Level == live.Level, "both displays must use the creature's live level");
            Check(Math.Abs(reading!.Factors[4] - 0.5f * magical) < 0.0001 && reading.Factors[5] > 1 && reading.Factors[6] == 0,
                $"read live resistance, weakness and immunity ({string.Join(", ", reading.Factors)})");
            Check(reading.Stun is >= 0.5f and < 0.6f, $"a depleted stamina pool fills the stun gauge ({reading.Stun})");
            Check(!service.TryRequest(player, new(12, 2, enemy, true, true), out _), "excess requests must be limited");
            await Task.Delay(175);
            Check(service.TryRequest(player, new(12, 3, distant, true, true), out result) && result.Crosshair is null &&
                result.Overhead.All(reading => reading.Entity != distant), "a distant enemy must be ignored");
            Check(config.TrySet(range, 100, out error), error);
            Check(Capabilities.Is("kiln.world") && World.TryGetPosition(distant, out _), "the distant enemy has a position");
            var distantPosition = World.Position(distant)!.Value;
            var camera = new PlayerAim(new(origin.X, distantPosition.Y + 1, distantPosition.Z), Vector3.UnitX,
                Quaternion.Identity, 0, 1, PlayerStateOrigin.Server);
            var ranged = service.ReadCameraTarget(player, origin, camera, [distant], config.Value);
            Check(ranged is { Distance: > 75 and < 85 } && ranged.Entity == distant, "ranged aim finds an enemy near 80 m");
            Check(service.ReadCameraTarget(player, origin, camera with { Direction = -Vector3.UnitX }, [distant], config.Value) is null,
                "turning away drops the ranged aim match");
            Check(config.TrySet(overhead, false, out error), error);
            await Task.Delay(175);
            Check(service.TryRequest(player, new(12, 4, enemy, true, true), out result) && result.Crosshair is { Level: 0 } &&
                result.Overhead.Length == 0, "server can disable overhead while leaving the crosshair enabled");
        }
        finally
        {
            _ = config.TrySet(visibility, beforeVisibility, out _);
            _ = config.TrySet(overhead, beforeOverhead, out _);
            _ = config.TrySet(range, beforeRange, out _);
        }
    }

    private static void Check(bool condition, string? message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
