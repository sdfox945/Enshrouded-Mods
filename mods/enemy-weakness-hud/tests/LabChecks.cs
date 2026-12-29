using System.Numerics;
using System.Text.Json.Nodes;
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
    public static void HealthTotalsAreOptInAndStayWithTheRightTarget()
    {
        var aim = new EntityId(2048);
        var panel = new EnemyReading(aim, "Panel", default, 9, 0.5f, 0, [1, 1, 1, 1, 1, 1, 1, 1],
            Level: 20, CurrentHealth: 500, MaxHealth: 1000);
        var overhead = panel with { Entity = new(4096), Level = 10, CurrentHealth = 200, MaxHealth = 400 };
        var request = new InspectRequest(28, 3, aim, true, true, IncludeHealthTotals: true);
        var requestWriter = new NetWriter();
        request.Encode(requestWriter);
        var requestReader = new NetReader(requestWriter.WrittenSpan);
        Check(InspectRequest.Decode(ref requestReader) == request, "request flags must round-trip independently");

        foreach (var reply in new[]
        {
            new EnemySnapshot(28, 3, aim, true, panel, [overhead], PlayerLevel: 18),
            new EnemySnapshot(28, 3, aim, true, panel, [], PlayerLevel: 18, IncludeHealthTotals: true),
            new EnemySnapshot(28, 3, aim, true, null, [overhead], PlayerLevel: 18, IncludeHealthTotals: true),
            new EnemySnapshot(28, 3, aim, true, panel, [overhead], PlayerLevel: 18, IncludeHealthTotals: true),
        })
        {
            var writer = new NetWriter();
            reply.Encode(writer);
            for (int padding = 0; padding <= 3; padding++)
            {
                var payload = new byte[writer.WrittenSpan.Length + padding];
                writer.WrittenSpan.CopyTo(payload);
                var reader = new NetReader(payload);
                var decoded = EnemySnapshot.Decode(ref reader);
                Check(reader.End && decoded.PlayerLevel == 18 && decoded.IncludeHealthTotals == reply.IncludeHealthTotals &&
                    decoded.Crosshair?.Level == reply.Crosshair?.Level && decoded.Overhead.Length == reply.Overhead.Length,
                    "adding health must preserve target and level data");
                if (decoded.Crosshair is { } selected)
                    Check(selected.CurrentHealth == (reply.IncludeHealthTotals ? 500 : 0) &&
                        selected.MaxHealth == (reply.IncludeHealthTotals ? 1000 : 0), "panel totals must be negotiated");
                if (decoded.Overhead is [var label])
                    Check(label.CurrentHealth == (reply.IncludeHealthTotals ? 200 : 0) &&
                        label.MaxHealth == (reply.IncludeHealthTotals ? 400 : 0), "overhead totals must be negotiated");
            }
        }
    }

    [KilnTest]
    public static void RequestFlagsAreIndependentAndOptIn()
    {
        var viewer = new EntityId(1);
        for (int flags = 0; flags < 128; flags++)
        {
            var request = new InspectRequest(1, 2, viewer, true, true,
                IncludeCrosshairLevel: (flags & 1) != 0, IncludeHealthTotals: (flags & 2) != 0,
                IncludePlayerReadings: (flags & 4) != 0, IncludeTamingProgress: (flags & 8) != 0,
                IncludeTamingAlert: (flags & 16) != 0, VisibleEnemyAspect: (flags & 32) != 0 ? (byte)76 : (byte)0,
                IncludeMarks: (flags & 64) != 0);
            var writer = new NetWriter();
            request.Encode(writer);
            for (int padding = 0; padding <= 3; padding++)
            {
                var payload = new byte[writer.WrittenSpan.Length + padding];
                writer.WrittenSpan.CopyTo(payload);
                var reader = new NetReader(payload);
                Check(InspectRequest.Decode(ref reader) == request, "request flags must stay independent even with transport padding");
            }
        }

        var defaults = new ServerSettings().Targets;
        Check(!defaults.ShowPvpOpponents && !defaults.ShowPlayerHealthOverhead &&
            !new InspectRequest(1, 2, viewer, true, true).IncludePlayerReadings &&
            !new InspectRequest(1, 2, viewer, true, true).IncludeTamingProgress &&
            !new InspectRequest(1, 2, viewer, true, true).IncludeTamingAlert &&
            new InspectRequest(1, 2, viewer, true, true).VisibleEnemyAspect == 0,
            "player display settings start off and an old client cannot opt in to new readings");
    }

    [KilnTest]
    public static void EnemyMarkTiersUseBuffIdsAndClearWithTheSnapshot()
    {
        EnemyMarks marks = default;
        Check(!marks.Include(0xf4e182ad).Include(0xffffffff).Any, "setup and unrelated buffs should not show");
        Check(marks.Include(0xc92d180e).FocusedLight == 1 && marks.Include(0xc0c267ae).FocusedLight == 2 &&
            marks.Include(0x3d9b0271).FocusedLight == 3, "all Focused Light tiers use distinct buff IDs");
        uint[] corruptionIds = [0x26bfda91, 0xc0a941f0, 0xfcfb5ec6, 0x32734118, 0x504d285e];
        for (int tier = 0; tier < corruptionIds.Length; tier++)
            Check(marks.Include(corruptionIds[tier]).Corruption == tier + 1, "all Corruption tiers map to stack counts");
        marks = marks.Include(0x3d9b0271).Include(0xc92d180e).Include(0x504d285e).Include(0x26bfda91);
        Check(marks == new EnemyMarks(3, 5), "a transition with both tier IDs should show the higher tier");

        var first = new EnemyReading(new EntityId(2048), "Marked", new(0, 0, 0), 10, .5f, .2f, new float[8],
            Level: 6, CurrentHealth: 40, MaxHealth: 80) { Marks = marks };
        var second = first with { Entity = new EntityId(4096), Marks = new(0, 2), Level = 3 };
        var snapshot = new EnemySnapshot(1, 2, first.Entity, false, first, [second], 5, true);
        var writer = new NetWriter();
        snapshot.Encode(writer);
        for (int padding = 0; padding <= 3; padding++)
        {
            var bytes = new byte[writer.WrittenSpan.Length + padding];
            writer.WrittenSpan.CopyTo(bytes);
            var reader = new NetReader(bytes);
            var decoded = EnemySnapshot.Decode(ref reader);
            Check(decoded.Crosshair is { CurrentHealth: 40, Level: 6 } panel && panel.Marks == new EnemyMarks(3, 5) &&
                decoded.Overhead[0].Marks == new EnemyMarks(0, 2) && decoded.Overhead[0].Level == 3,
                "mark stacks, levels and health totals must stay with their targets");
        }
        writer = new NetWriter();
        (snapshot with { IncludeHealthTotals = false }).Encode(writer);
        var withoutTotals = new NetReader(writer.WrittenSpan);
        var marksOnly = EnemySnapshot.Decode(ref withoutTotals);
        Check(!marksOnly.IncludeHealthTotals && marksOnly.Crosshair is { CurrentHealth: 0, MaxHealth: 0 } decodedPanel &&
            decodedPanel.Marks == marks, "requesting stacks does not request exact health totals");

        var settings = new ClientSettings();
        settings.EnemyMarks.ShowMarksInPanel = false;
        settings.EnemyMarks.ShowFocusedLight = false;
        var style = OverlayStyle.From(settings);
        Check(!EnemyDisplay.Make(first, style, detailed: true).Marks.Any &&
            EnemyDisplay.Make(first, style, detailed: false).Marks == new EnemyMarks(0, 5),
            "panel and per-effect switches apply independently");
        Check(!EnemyDisplay.Make(first with { Marks = default }, style, detailed: false).Marks.Any,
            "an unmarked snapshot clears the previous readout");
    }

    [KilnTest]
    public static void DamagePaletteAndIconStyleAreIndependent()
    {
        var settings = new ClientSettings();
        var defaults = OverlayStyle.From(settings);
        Check(!settings.OverheadHud.ShowVisibleEnemies && defaults.UseGameDamageIcons && !defaults.ColorByDamageType,
            "game icons are the default and both other features are opt-in");
        Check(EnemyOverlay.BadgeColor(defaults, 4, Affinity.Weakness).Equals(EnemyOverlay.BadgeColor(defaults, 5, Affinity.Weakness)),
            "the effect palette uses the same color for every weakness");
        var byType = defaults with { ColorByDamageType = true };
        Check(EnemyOverlay.BadgeColor(byType, 4, Affinity.Weakness).Equals(EnemyOverlay.BadgeColor(byType, 4, Affinity.Immunity)) &&
            !EnemyOverlay.BadgeColor(byType, 4, Affinity.Weakness).Equals(EnemyOverlay.BadgeColor(byType, 5, Affinity.Weakness)),
            "the damage palette tracks type independently of the effect");
        Check(EnemyOverlay.BadgeColor(byType, 4, Affinity.Weakness).Equals(
            EnemyOverlay.BadgeColor(byType with { UseGameDamageIcons = false }, 4, Affinity.Weakness)),
            "selecting the original icons does not change color mode");
        Check(DamageIcons.GamePath(1) == "icons.damageTypes.piercing.icon" &&
            DamageIcons.GamePath(7) == "icons.damageTypes.shock.icon", "game paths map to the HUD's damage type order");
    }

    [KilnTest]
    public static async Task VisibleEnemiesFillTheCapWithoutAiming()
    {
        const float quarterTurn = MathF.PI / 2;
        var origin = new WorldPosition(3805.8, 970, 1433.8);
        var player = await Spawn.Entity("1_Player", origin);
        var near = await Spawn.Entity("Enemy_Vukah_Melee", origin with { X = origin.X + 5, Z = origin.Z + 2 });
        var far = await Spawn.Entity("Enemy_Vukah_Melee", origin with { X = origin.X + 12 });
        var behind = await Spawn.Entity("Enemy_Vukah_Melee", origin with { X = origin.X - 5 });
        var wildlife = await Spawn.Entity("Animal_Wildlife_Dog_01_bright_AG2", origin with { X = origin.X + 3 });
        var underground = origin with { Y = 833 };
        var observer = await Spawn.Entity("1_Player", underground);
        var hidden = await Spawn.Entity("Enemy_Vukah_Melee", underground with { X = underground.X + 5 });
        await Task.Delay(250);
        var aim = new PlayerAim(origin with { Y = origin.Y + 1.5 }, Vector3.UnitX,
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, quarterTurn), 3, 1, PlayerStateOrigin.Server);
        Check(RangedAim.WithinView(aim, origin with { X = origin.X + 6, Z = origin.Z + 7 }, 2.4) &&
            !RangedAim.WithinView(aim, origin with { X = origin.X + 6, Z = origin.Z + 7 }, 1.3),
            "camera culling accounts for the selected viewport aspect");

        var server = new EnemyServer(Config.All.OfType<ModConfig<ServerSettings>>().Single());
        var settings = new ServerSettings();
        settings.Targets.AllowPassiveWildlifeInspection = true;
        settings.Limits.MaxOverheadEnemies = 1;
        List<EnemyReading> overhead = [];
        server.AddVisibleEnemies(player, origin, aim, 2.4, [far, wildlife, behind, near], settings, overhead);
        Check(overhead.Count == 1 && overhead[0].Entity == near, "the nearest visible enemy fills the first slot");
        settings.Limits.MaxOverheadEnemies = 2;
        server.AddVisibleEnemies(player, origin, aim, 2.4, [near, far], settings, overhead);
        Check(overhead.Count == 2 && overhead[1].Entity == far, "a second visible enemy fills the cap without duplicates");

        overhead.Clear();
        var buriedView = aim with { Origin = underground with { Y = 834.5 } };
        var sight = Queries.VoxelLineOfSight(observer, hidden, new VoxelSightOptions
        {
            FromOffset = new WorldPosition(0, 1.55, 0),
            ToOffset = new WorldPosition(0, 1.14, 0),
        });
        server.AddVisibleEnemies(observer, underground, buriedView, 2.4, [hidden], settings, overhead);
        Check(!sight.Visible && overhead.Count == 0, $"visible mode respects voxel occlusion ({sight})");
        settings.Targets.RequireVoxelVisibility = false;
        server.AddVisibleEnemies(observer, underground, buriedView, 2.4, [hidden], settings, overhead);
        Check(overhead.Count == 1 && overhead[0].Entity == hidden,
            "terrain protection was the reason the otherwise eligible target was hidden");
    }

    [KilnTest]
    public static void TamingProgressStaysWithTheAimedAnimal()
    {
        var animal = new EnemyReading(new(2048), "Goat", default, 6, 0.75f, float.NaN,
            [1, 1, 1, 1, 1, 1, 1, 1], CurrentHealth: 75, MaxHealth: 100, IsPassiveWildlife: true);
        var other = animal with { Entity = new(4096), CurrentHealth = 25 };
        var settings = new ClientSettings();
        Check(!settings.Wildlife.ShowTamingProgress, "taming is disabled by default");
        var disabled = OverlayStyle.From(settings) with { Health = false, Stun = false };
        settings.Wildlife.ShowTamingProgress = true;
        var enabled = OverlayStyle.From(settings) with { Health = false, Stun = false };

        foreach (var progress in new TamingProgress[] { new(0, 3, TamingStatus.Wild),
            new(0, 3, TamingStatus.Wild) { Alert = TamingAlert.Relaxed },
            new(2, 3, TamingStatus.EatingBait) { Alert = TamingAlert.Alert },
            new(1, 3, TamingStatus.Wild) { Alert = TamingAlert.Danger },
            new(3, 3, TamingStatus.Tamed) })
        {
            var aimed = animal with { Taming = progress };
            var writer = new NetWriter();
            new EnemySnapshot(1, 2, animal.Entity, false, aimed, [aimed, other], IncludeHealthTotals: true).Encode(writer);
            for (int padding = 0; padding <= 3; padding++)
            {
                var payload = new byte[writer.WrittenSpan.Length + padding];
                writer.WrittenSpan.CopyTo(payload);
                var reader = new NetReader(payload);
                var reply = EnemySnapshot.Decode(ref reader);
                Check(reader.End && reply.Crosshair?.Taming == progress && reply.Overhead[0].Taming == progress &&
                    reply.Overhead[1] is { Taming: null, CurrentHealth: 25 }, "only the aimed animal carries taming data");
                var panel = EnemyDisplay.Make(reply.Crosshair!, enabled, detailed: true);
                var overhead = EnemyDisplay.Make(reply.Overhead[0], enabled, detailed: false);
                Check(overhead.HasOverhead(enabled) && overhead.Taming?.FilledHearts == progress.Completed &&
                    overhead.Taming.HeartCount == 3 && panel.Taming == overhead.Taming,
                    "both displays use the same reading, and the overhead can show taming on its own");
                Check(EnemyDisplay.Make(reply.Crosshair!, disabled, detailed: true).Taming is null &&
                    !EnemyDisplay.Make(reply.Overhead[0], disabled, detailed: false).HasOverhead(disabled),
                    "turning off taming removes both readouts even with a cached sample");
            }
        }
    }

    [KilnTest]
    public static void CameraFallbackCanPickTheSideOfASmallAnimal()
    {
        var feet = new WorldPosition(0, 0, 2.5);
        var camera = new PlayerAim(new(0, 2.6, 0), Vector3.Normalize(new(0.55f, -2.35f, 2.5f)),
            Quaternion.Identity, 3, 1, PlayerStateOrigin.Server);
        Check(double.IsPositiveInfinity(RangedAim.Score(camera, feet)),
            "the ordinary fallback misses the low side of this target");
        Check(double.IsFinite(RangedAim.ScoreTameableBody(camera, feet, out double height)) && height is >= 0.15 and <= 0.7,
            "the lower body matches and supplies a visibility endpoint on the animal");
        Check(double.IsPositiveInfinity(RangedAim.ScoreTameableBody(camera with { Direction = -camera.Direction }, feet, out _)),
            "the low fallback excludes an animal behind the camera");
        Check(double.IsPositiveInfinity(RangedAim.ScoreTameableBody(camera, feet with { X = 3 }, out _)),
            "an animal well off the aim ray remains outside the fallback");
        var fromAbove = camera with { Direction = -Vector3.UnitY, Origin = new(0.2, 3, 2.5) };
        Check(double.IsFinite(RangedAim.ScoreTameableBody(fromAbove, feet, out _)),
            "looking straight down at a nearby animal works without a horizontal ray component");
    }

    [KilnTest]
    public static void WildlifeAlertUsesTheReflectedGameState()
    {
        (string Name, long Value)[] states = [("Low_Relaxed", 0), ("Medium_Alert", 1), ("High_Danger", 2)];
        Check(EnemyServer.DecodeTamingAlert(0, states) == TamingAlert.Relaxed &&
            EnemyServer.DecodeTamingAlert(1, states) == TamingAlert.Alert &&
            EnemyServer.DecodeTamingAlert(2, states) == TamingAlert.Danger, "native wildlife warning levels must match the game");
        Check(EnemyServer.DecodeTamingAlert(3, states) == TamingAlert.Unavailable &&
            EnemyServer.DecodeTamingAlert(0, []) == TamingAlert.Unavailable &&
            EnemyServer.DecodeTamingAlert(8, [("High_Danger", 8)]) == TamingAlert.Danger,
            "unknown levels stay hidden and reflected names take precedence over numeric values");
        var calm = new TamingReadout(new TamingProgress(0, 3, TamingStatus.PursuingBait) { Alert = TamingAlert.Relaxed });
        var alert = new TamingReadout(calm.Progress with { Alert = TamingAlert.Alert });
        var danger = new TamingReadout(calm.Progress with { Alert = TamingAlert.Danger });
        Check(calm.AlertMark is null && calm.Status == "Approaching bait · Calm" &&
            alert.AlertMark == "?" && alert.Status == "Approaching bait · ? Alert" &&
            danger.AlertMark == "!" && danger.Status == "Approaching bait · ! Danger",
            "the two displays preserve the phase and render distinct alert warnings");
    }

    [KilnTest]
    public static void PvpReadingsReuseHealthAndLevelWithoutCreatureIndicators()
    {
        var opponent = new EnemyReading(new(2), "Opponent", new(0, 1.9, 10), 10, 0.75f, 0.5f,
            [2, 1, 0, 1, 0.5f, 1, 2, 1], Level: 24, CurrentHealth: 75, MaxHealth: 100);
        var writer = new NetWriter();
        new EnemySnapshot(1, 2, opponent.Entity, true, opponent, [opponent], PlayerLevel: 18, IncludeHealthTotals: true).Encode(writer);
        var reader = new NetReader(writer.WrittenSpan);
        var reply = EnemySnapshot.Decode(ref reader);
        var style = OverlayStyle.From(new ClientSettings()) with
        {
            Neutral = true, PanelHealthText = HealthTextMode.CurrentAndMax, OverheadHealthText = HealthTextMode.Percent,
        };
        var panel = EnemyDisplay.Make(reply.Crosshair!, style, detailed: true);
        var overhead = EnemyDisplay.Make(reply.Overhead.Single(), style, detailed: false);
        Check(reader.End && panel.Reading.IsPlayer && overhead.Reading.IsPlayer &&
            panel.Reading.Name == "Opponent" && overhead.Reading.Name == "Opponent" &&
            panel.LevelLabel == "24" && overhead.LevelLabel == "24",
            "the existing response format preserves the opponent's identity, name, and level in both displays");
        Check(panel.ShowsPanelHealth(style) && panel.HealthLabel == "75 / 100" &&
            overhead.HasOverhead(style) && overhead.HealthLabel == "75%",
            "PvP panels have a health bar and each display uses its own health text mode");
        Check(panel.Badges.Length == 0 && overhead.Badges.Length == 0 && !overhead.ShowsStun(style),
            "player targets never draw creature damage or stun indicators");
        var friendly = new EnemySnapshot(1, 3, EntityId.None, false, null, [opponent], IncludeHealthTotals: true);
        writer = new NetWriter();
        friendly.Encode(writer);
        reader = new NetReader(writer.WrittenSpan);
        var nearby = EnemySnapshot.Decode(ref reader);
        Check(!nearby.InCombat && nearby.Crosshair is null && nearby.Overhead.Single() is { IsPlayer: true, MaxHealth: 100 },
            "nearby player health can travel overhead on its own outside combat");
    }

    [KilnTest]
    public static void GroupedSettingsKeepValuesAndPreferNewKeys()
    {
        const string legacy = """
            {
                // Values written before settings were grouped.
                "crosshairPanelPosition": "BottomLeft",
                "crosshairSizePercent": 160,
                "overheadSizePercent": 150,
                "crosshairDotSize": 2,
                "enemyLevelColorThreshold": 7,
                "showOverheadStrip": false,
                "overheadHud": {"showOverheadHud": true},
                "other": {"preserve": "me"},
            }
            """;
        var grouped = SettingsUpgrade.GroupLegacySettings<ClientSettings>(legacy);
        var root = JsonNode.Parse(grouped!)!.AsObject();
        Check(root["crosshairPanel"]!["panelPosition"]!.GetValue<string>() == "BottomLeft", "panel position migrates");
        var scales = root["scaleAndAppearance"]!;
        Check(scales["crosshairPanelScale"]!.GetValue<int>() == 160 &&
            scales["aimDotDiameter"]!.GetValue<int>() == 2 &&
            scales["overheadBarGroupScale"]!.GetValue<int>() == 150 &&
            scales["overheadDamageIconScale"]!.GetValue<int>() == 150, "all scales migrate and the icon scale starts at the old scale");
        Check(root["enemyLevels"]!["enemyLevelColorThreshold"]!.GetValue<int>() == 7, "level threshold migrates");
        Check(root["overheadHud"]!["showOverheadHud"]!.GetValue<bool>(), "existing grouped values take precedence");
        Check(root["other"]!["preserve"]!.GetValue<string>() == "me" &&
            SettingsUpgrade.GroupLegacySettings<ClientSettings>(grouped!) is null, "unknown settings survive and migration is idempotent");
        var server = JsonNode.Parse(SettingsUpgrade.GroupLegacySettings<ServerSettings>(
            """{"includeWildlife":false,"maxDistanceMeters":52,"allowCrosshairPanel":false}""")!)!;
        Check(!server["targets"]!["includeHostileWildlife"]!.GetValue<bool>() &&
            server["limits"]!["maximumHudDistance"]!.GetValue<int>() == 52 &&
            !server["access"]!["allowCrosshairPanel"]!.GetValue<bool>(), "server settings migrate independently");
        var defaults = new ClientSettings().CrosshairPanel;
        Check(!defaults.KeepPanelOnLockedTarget && !defaults.ShowPanelHealthBar, "new panel options default off");
    }

    [KilnTest]
    public static void LockedPanelStaysOnItsTargetAndHealthTextUsesAvailableReadings()
    {
        var aim = new EntityId(2048);
        var other = new EntityId(4096);
        var settings = new ClientSettings();
        Check(!EnemyClient.ShowPanel(settings.CrosshairPanel, true, EntityId.None) &&
            EnemyClient.ShowPanel(settings.CrosshairPanel, true, aim), "a pin bypasses hide during combat");
        settings.CrosshairPanel.ShowCrosshairPanel = false;
        Check(!EnemyClient.ShowPanel(settings.CrosshairPanel, false, aim), "the main panel switch overrides a pin");
        var enemy = new EnemyReading(aim, "Locked", default, 10, 0.73f, 0, [1, 1, 1, 1, 1, 1, 1, 1],
            CurrentHealth: 730, MaxHealth: 1000);
        var reply = new EnemySnapshot(1, 2, aim, true, enemy, []);
        Check(EnemyClient.SelectPanelTarget(reply, aim, aim, 20) == enemy &&
            EnemyClient.SelectPanelTarget(reply with { Crosshair = enemy with { Entity = other } }, aim, aim, 20) is null &&
            EnemyClient.SelectPanelTarget(reply, aim, aim, 5) is null &&
            EnemyClient.SelectPanelTarget(reply with { Crosshair = enemy with { Health = 0 } }, aim, aim, 20) is null,
            "only a living, in-range matching reading can fill the pinned panel");
        Check(EnemyDisplay.FormatHealth(enemy, HealthTextMode.Percent) == "73%" &&
            EnemyDisplay.FormatHealth(enemy, HealthTextMode.CurrentAndMax) == "730 / 1,000" &&
            EnemyDisplay.FormatHealth(enemy, HealthTextMode.Both) == "730 / 1,000 (73%)" &&
            EnemyDisplay.FormatHealth(enemy, HealthTextMode.Off) is null, "health mode formatting");
        Check(EnemyDisplay.FormatHealth(enemy with { MaxHealth = 0 }, HealthTextMode.Both) == "73%" &&
            EnemyDisplay.FormatHealth(enemy with { MaxHealth = 0 }, HealthTextMode.CurrentAndMax) is null &&
            EnemyDisplay.FormatHealth(enemy with { MaxHealth = 0, IsSpawner = true }, HealthTextMode.Percent) is null,
            "health text must not invent totals or a spawner percentage");

        settings.OverheadHud.OverheadHealthText = HealthTextMode.Percent;
        settings.CrosshairPanel.ShowPanelHealthBar = true;
        settings.CrosshairPanel.PanelHealthText = HealthTextMode.CurrentAndMax;
        var style = OverlayStyle.From(settings);
        Check(EnemyDisplay.Make(enemy, style, detailed: false).HealthLabel == "73%" &&
            EnemyDisplay.Make(enemy, style, detailed: true).HealthLabel == "730 / 1,000",
            "both displays use their own health text preference");
    }

    [KilnTest]
    public static void PassiveWildlifeEligibilityIsIndependentOfNeutralRows()
    {
        Check(EnemyServer.ClassifyTarget(Faction.Wildlife, CreatureKind.Animal, false, true, false) == EnemyServer.HudTargetKind.Excluded &&
            EnemyServer.ClassifyTarget(Faction.Wildlife, CreatureKind.Animal, false, true, true) == EnemyServer.HudTargetKind.PassiveWildlife,
            "passive wildlife needs its own permission");
        Check(EnemyServer.ClassifyTarget(Faction.FarmAnimal, CreatureKind.Animal, false, true, true) == EnemyServer.HudTargetKind.Excluded &&
            EnemyServer.ClassifyTarget(Faction.PlayerAlly, CreatureKind.Animal, false, true, true) == EnemyServer.HudTargetKind.Excluded,
            "the passive toggle does not include farm animals or allies");
        Check(EnemyServer.ClassifyTarget(Faction.WildBeast, CreatureKind.Enemy, true, false, true) == EnemyServer.HudTargetKind.Excluded &&
            EnemyServer.ClassifyTarget(Faction.WildBeast, CreatureKind.Enemy, true, true, false) == EnemyServer.HudTargetKind.Enemy,
            "passive inspection does not override hostile wildlife policy");
        var wildlife = new EnemyReading(new(2048), "Wildlife", default, 5, 0.75f, float.NaN, [1, 1, 1, 1, 1, 1, 1, 1],
            CurrentHealth: 75, MaxHealth: 100, IsPassiveWildlife: true);
        var reply = new EnemySnapshot(1, 2, wildlife.Entity, false, wildlife, [wildlife], IncludeHealthTotals: true);
        var writer = new NetWriter();
        reply.Encode(writer);
        var reader = new NetReader(writer.WrittenSpan);
        var decoded = EnemySnapshot.Decode(ref reader);
        var style = OverlayStyle.From(new ClientSettings()) with
        {
            Neutral = true, PanelHealth = true, PanelHealthText = HealthTextMode.CurrentAndMax,
            OverheadHealthText = HealthTextMode.Percent,
        };
        var panel = EnemyDisplay.Make(decoded.Crosshair!, style, detailed: true);
        var overhead = EnemyDisplay.Make(decoded.Overhead.Single(), style, detailed: false);
        Check(panel.HealthLabel == "75 / 100" && overhead.HasOverhead(style) && overhead.HealthLabel == "75%",
            "both displays can show health for the same passive target");
        Check(panel.Badges.Length == 8 && overhead.Badges.Length == 0 &&
            EnemyDisplay.Make(wildlife, style with { Neutral = false }, detailed: true).Badges.Length == 0,
            "neutral rows are a display preference for an eligible target");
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
            var configured = OverlayStyle.From(new ClientSettings { EnemyLevels = new() { EnemyLevelColorThreshold = threshold } });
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
    public static void WildlifeWithoutHealthSurvivesTheNetwork()
    {
        var dog = new EnemyReading(new(2048), "Dog", default, 5, float.NaN, float.NaN,
            Enumerable.Repeat(float.NaN, EnemyReading.DamageTypes).ToArray(), IsPassiveWildlife: true)
        {
            Taming = new TamingProgress(1, 3, TamingStatus.EatingBait) { Alert = TamingAlert.Alert },
        };
        var writer = new NetWriter();
        new EnemySnapshot(1, 2, dog.Entity, false, dog, [dog]).Encode(writer);
        var reader = new NetReader(writer.WrittenSpan);
        var reply = EnemySnapshot.Decode(ref reader);
        var selected = EnemyClient.SelectPanelTarget(reply, dog.Entity, EntityId.None, 10);
        Check(selected is { WildlifeWithoutHealth: true } && selected.Taming == dog.Taming,
            "a live tameable animal without a health pool can still be inspected");
        var style = OverlayStyle.From(new ClientSettings()) with { PanelHealth = true, ShowTamingProgress = true };
        var panel = EnemyDisplay.Make(selected!, style, detailed: true);
        var overhead = EnemyDisplay.Make(reply.Overhead.Single(), style, detailed: false);
        Check(!panel.ShowsPanelHealth(style) && !overhead.ShowsHealth(style) && overhead.ShowsName &&
            overhead.HasOverhead(style) && overhead.Taming?.FilledHearts == 1 && panel.Taming?.AlertMark == "?",
            "both displays retain taming details without drawing an invented health bar");
        Check(EnemyClient.SelectPanelTarget(reply, dog.Entity, EntityId.None, 4) is null &&
            EnemyClient.SelectPanelTarget(reply with { Crosshair = dog with { Health = 0 } }, dog.Entity, EntityId.None, 10) is null,
            "range and actual zero health still exclude the target");
    }

    [KilnTest]
    public static async Task WildPetsCanBeInspectedWithoutCombat()
    {
        var config = Config.All.OfType<ModConfig<ServerSettings>>().Single();
        const string key = "targets.allowPassiveWildlifeInspection";
        bool prior = config.Value.Targets.AllowPassiveWildlifeInspection;
        try
        {
            Check(config.TrySet(key, true, out var error), error);
            await CheckWildPets(config);
        }
        finally
        {
            Check(config.TrySet(key, prior, out var error), error);
        }
    }

    private static async Task CheckWildPets(ModConfig<ServerSettings> config)
    {
        var server = new EnemyServer(config);
        var origin = new WorldPosition(3805.8, 970, 1433.8);
        var player = await Spawn.Entity("1_Player", origin);
        var settings = new ServerSettings();
        settings.Targets.AllowPassiveWildlifeInspection = true;
        var buried = origin with { Y = 833 };
        var hidden = await Spawn.Entity("Animal_Wildlife_Dog_02_dotted_AG2", buried with { X = buried.X + 5 });
        var observer = await Spawn.Entity("1_Player", buried);
        await Task.Delay(250);
        var blockedAim = new PlayerAim(buried with { Y = buried.Y + 0.35 }, Vector3.UnitX,
            Quaternion.Identity, 3, 1, PlayerStateOrigin.Server);
        Check(Queries.VoxelLineOfSight(observer, hidden) is { Ok: true, Visible: false } &&
            server.ReadCameraTarget(observer, buried, blockedAim, [hidden], settings) is null,
            "buried wildlife must be hidden by voxel visibility");
        uint sequence = 0;
        (string Template, string Name)[] pets =
        [
            ("Animal_Wildlife_Dog_01_bright_AG2", "Ruffles"),
            ("Animal_Wildlife_Dog_02_dotted_AG2", "Pompom Jr."),
            ("Animal_Wildlife_Dog_03_dark_AG2", "Ikko"),
            ("Animal_Wildlife_Cat_01_black_AG2", "Captain Whiskers"),
            ("Animal_Wildlife_Cat_02_striped_AG2", "Tyger"),
            ("Animal_Wildlife_Cat_03_bright_AG2", "Sapphire"),
        ];
        foreach (var (template, expectedName) in pets)
        {
            var animal = await Spawn.Entity(template, origin with { X = origin.X + 5 });
            await Task.Delay(250);
            var feet = World.Position(animal)!.Value;
            Check(Queries.VoxelLineOfSight(player, animal) is { Ok: true, Visible: true } sight,
                $"expected a clear line of sight to {template} at {feet}");
            var aim = new PlayerAim(feet with { X = feet.X - 5, Y = feet.Y + 0.35 }, Vector3.UnitX,
                Quaternion.Identity, 3, 1, PlayerStateOrigin.Server);
            var candidates = Creatures.Near(origin, 100);
            Check(candidates.Contains(animal), $"{template} must be discoverable");
            Check(server.ReadCameraTarget(player, origin, aim, [animal], settings)?.Entity == animal,
                $"{template} must pass the camera and voxel checks");
            settings.Targets.AllowPassiveWildlifeInspection = false;
            Check(server.ReadCameraTarget(player, origin, aim, [animal], settings) is null, "respect passive wildlife permission");
            settings.Targets.AllowPassiveWildlifeInspection = true;
            var request = new InspectRequest(1, ++sequence, animal, true, true, IncludeTamingProgress: true, IncludeTamingAlert: true);
            Check(server.TryRequest(player, request, out var snapshot) && snapshot.Crosshair?.Entity == animal &&
                snapshot.Crosshair.Name == expectedName &&
                snapshot.Crosshair.Taming is { IsValid: true } && snapshot.Overhead.Any(row => row.Entity == animal &&
                    row.Name == expectedName && row.Taming == snapshot.Crosshair.Taming),
                $"{template} expected {expectedName} on both displays, got {snapshot?.Crosshair?.Name}");
        }
    }

    [KilnTest]
    public static async Task DestructibleSpawnerGetsAHealthOnlyReading()
    {
        var config = Config.All.OfType<ModConfig<ServerSettings>>().Single();
        const string visibility = "targets.requireClearVoxelLineOfSight";
        const string spawners = "targets.includeDestructibleSpawners";
        bool beforeVisibility = config.Value.Targets.RequireVoxelVisibility;
        bool beforeSpawners = config.Value.Targets.IncludeDestructibleSpawners;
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
        const string visibility = "targets.requireClearVoxelLineOfSight";
        const string overhead = "access.allowOverheadHud";
        const string range = "limits.maximumHudDistance";
        var beforeVisibility = config.Value.Targets.RequireVoxelVisibility;
        var beforeOverhead = config.Value.Access.AllowOverheadStrip;
        var beforeRange = config.Value.Limits.MaxDistanceMeters;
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
