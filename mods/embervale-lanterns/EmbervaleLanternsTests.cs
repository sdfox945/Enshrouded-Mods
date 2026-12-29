using System.Numerics;
using Kiln;
using Kiln.Testing;
using Ecs = Kiln.Ecs;
using Assert = Kiln.Testing.Assert;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    [KilnTest]
    public void LeftDockAnchorsThePanelOutsideTheGrid()
    {
        Assert.Equal<float?>(171, LeftDockX(467, 0, 2, 0));
        Assert.Equal<float?>(75, LeftDockX(667, 0, 4, 0));
        Assert.Equal<float?>(null, LeftDockX(467, 0, 4, 0));
        // Inventory begins at x=468. The measured compact panel is 182 px wide.
        var target = new Vector2(238, 207);
        Assert.Equal<float?>(238, LeftDockX(468, 0, 2, 182));
        Assert.False(DockAligned(target, new Vector2(355, 207)), "Correct overlap even on an open window.");
        Assert.True(DockAligned(target, new Vector2(238.5f, 206)));
        Assert.Equal<float?>(172, LeftDockX(468, 0, 2, 65));
        Assert.Equal<float?>(null, LeftDockX(468, 0, 2, 410));
    }

    [KilnTest]
    public void LanternPanelRequiresTheCurrentBackpackGrid()
    {
        var player = new EntityId(42);
        var backpack = new GameScreen(GameUiState.Play, HudScreen.Backpack, ScreenKind.Inventory, 0, null, 0, 80);
        var cell = new VisibleSlot(0, new EntityId(7), 0, default, 0, default, default, 0,
            new UiRect(100, 80, 48, 48), null, [], 1, null, null) { Holder = player };
        var grid = new VisibleSlotsSnapshot(1, 80, 0, player, backpack, new UiRect(0, 0, 1920, 1080), 1, 8,
            Enumerable.Range(0, 16).Select(i => cell with { SlotIndex = (byte)(i % 8),
                InventoryPage = new EntityId((uint)(7 + i / 8)),
                OuterUi = new UiRect(100 + 50 * (i % 8), 80 + 50 * (i / 8), 48, 48) }).ToArray());
        var equipment = grid with { Slots = grid.Slots.Select((slot, i) => slot with
            { OuterUi = new UiRect(100 + (i % 4) * 240, 80 + (i / 4) * 120, 70, 70) }).ToArray() };
        Assert.False(HasBackpackGrid(backpack, equipment, player), "Character equipment with a lingering Backpack tag.");
        Assert.False(HasBackpackGrid(backpack, grid with { Slots = grid.Slots.Take(8).ToArray() }, player));
        Assert.True(TryGrid(backpack, grid, player, out var start));
        Assert.True(TryGrid(backpack, grid with { Slots = [..grid.Slots, cell with { OuterUi = new UiRect(30, 360, 50, 50) }] },
            player, out var returned));
        Assert.True(returned.Near(start));
        Assert.False(start.Near(start with { Left = 330 }), "Recompute a dock from moving grid bounds.");

        Assert.True(HasBackpackGrid(backpack, grid, player), "An empty backpack still has visible cells.");
        Assert.False(HasBackpackGrid(backpack, grid with { Slots = [] }, player), "Tab switched with unchanged HUD.");
        Assert.False(HasBackpackGrid(backpack, grid with { Slots = [cell, cell] }, player), "A dragged cell is not a grid.");
        Assert.False(HasBackpackGrid(backpack, grid, new EntityId(9)));
        Assert.False(HasBackpackGrid(backpack with { Frame = 82 }, grid, player));
        Assert.False(HasBackpackGrid(backpack with { PopupOpen = true }, grid, player));
        Assert.False(HasBackpackGrid(backpack with { Kind = ScreenKind.Map }, grid, player));
        foreach (var hud in Enum.GetValues<HudScreen>().Where(hud => hud != HudScreen.Backpack))
        {
            var other = backpack with { Hud = hud };
            Assert.False(HasBackpackGrid(other, grid, player), $"Hide on {hud} even with the old grid.");
            Assert.False(HasBackpackGrid(backpack, grid with { Screen = other }, player));
        }
        Assert.True(HasBackpackGrid(backpack, grid, player), "Return to Backpack without closing the menu.");
    }

    [KilnTest]
    public void BeltMountUsesVisibleGearAndBoundsTrim()
    {
        var rangerVest = new ItemId(0x6EA48A82);
        var rangerTrousers = new ItemId(0x8D8D9FFC);
        var mageChest = new ItemId(0xD04AB4DB);
        var vanityGarb = new ItemId(0xFEA32E48);
        var unknown = new ItemId(uint.MaxValue);

        var look=Outfit.Visible(rangerVest,vanityGarb,rangerTrousers,default);
        Assert.Equal(look,Outfit.Visible(mageChest,vanityGarb,rangerTrousers,default));
        Assert.True(look.Known);
        Assert.False(Outfit.Visible(rangerVest,default,rangerTrousers,unknown).Known);
        Assert.Equal((short)-10,LanternMount.ClampTrim(int.MinValue));
        Assert.Equal((short)8,LanternMount.ClampTrim(int.MaxValue));
        Assert.True(look.Fit(5)!=look.Fit(6));
        var original = ModelOffset(0);
        var close = ModelOffset(-2);
        Assert.True(MathF.Abs(close.localOffset.y - original.localOffset.y - 0.02f) < 0.001f,
            "A slim outfit moves the mount inward in the pelvis basis.");
        Assert.True(MathF.Abs(close.localOffset.x - original.localOffset.x) < 0.001f &&
            MathF.Abs(close.localOffset.z - original.localOffset.z) < 0.001f,
            "Moving the mount inward preserves its height and depth.");
        Assert.True(Vector3.Distance(
            GlowOffset(Tiers[0], -2) - GlowOffset(Tiers[0], 0),
            new Vector3(close.localOffset.x - original.localOffset.x, close.localOffset.y - original.localOffset.y,
                close.localOffset.z - original.localOffset.z)) < 0.001f,
            "The light moves by the same amount as the mount.");
        var raised = ModelOffset(-2, 5);
        Assert.True(MathF.Abs(raised.localOffset.x - close.localOffset.x - 0.05f) < 0.001f &&
            MathF.Abs(raised.localOffset.y - close.localOffset.y) < 0.001f, "Height uses the vertical axis.");
    }

    [KilnTest]
    public void BeltMountOffsetsSurviveNetworkRoundTrip()
    {
        var preferences = GearPreferences.Normalize(-20, 24, LanternStartup.RememberLastState, true);
        Assert.Equal(new GearPreferences(-10, 10, LanternStartup.RememberLastState, true), preferences);
        var entry = new DisplayEntry(new EntityId(1), new EntityId(2), new EntityId(3), Tiers[0].Item, true, new HipPose(-12,8,-18,7), new LightTuning(LanternRange.Longer, 1.5f));
        var writer = new NetWriter();
        new GearDisplay([entry]).Encode(writer);
        var reader = new NetReader(writer.WrittenSpan);
        Assert.Equal(entry, GearDisplay.Decode(ref reader).Entries.Single());

        var requestWriter = new NetWriter();
        var request = new GearRequest(GearAction.Equip, preferences, SlotId.Of(new EntityId(42), 2), Tiers[0].Item);
        request.Encode(requestWriter);
        var requestReader = new NetReader(requestWriter.WrittenSpan);
        Assert.Equal(request, GearRequest.Decode(ref requestReader));
    }

    [KilnTest]
    public void LanternGestureOnlyFiresOneActionPerPress()
    {
        var gesture = new LanternGesture();
        gesture.Press(0);
        Assert.Equal<GearAction?>(null, gesture.Held(549));
        Assert.Equal<GearAction?>(GearAction.Toggle, gesture.Release(549));
        gesture.Press(1_000);
        gesture.Press(1_200);
        Assert.Equal<GearAction?>(GearAction.PlaceOrReclaim, gesture.Held(1_550));
        Assert.Equal<GearAction?>(null, gesture.Held(1_800));
        Assert.Equal<GearAction?>(null, gesture.Release(1_900));
        gesture.Press(2_000);
        Assert.Equal<GearAction?>(GearAction.PlaceOrReclaim, gesture.Release(2_550));
        gesture.Press(3_000);
        gesture.Cancel();
        Assert.Equal<GearAction?>(null, gesture.Release(3_100));
    }

    [KilnTest]
    public void PlacedDisplayAndActionSurviveNetworkRoundTrip()
    {
        var placed = new DisplayEntry(new EntityId(41), default, default, Tiers[2].Item, true, default, LightTuning.Default, new WorldPosition(3024.25, 903.125, 1548.25));
        var writer = new NetWriter();
        new GearDisplay([placed]).Encode(writer);
        var reader = new NetReader(writer.WrittenSpan);
        Assert.Equal(placed, GearDisplay.Decode(ref reader).Entries.Single());
        Assert.False(SameLight(placed, placed with { Ground = null }), "The light moves when the lantern returns to the belt.");

        var request = new GearRequest(GearAction.PlaceOrReclaim, default, default, default);
        writer = new NetWriter();
        request.Encode(writer);
        reader = new NetReader(writer.WrittenSpan);
        Assert.Equal(request, GearRequest.Decode(ref reader));
    }

    [KilnTest]
    public void SwitchingServerWorldsDropsOldLanternState()
    {
        var fixture = new EmbervaleLanternsMod();
        var player = new EntityId(41);
        fixture.UseServerWorld(1);
        fixture._models[player] = default;
        fixture._placed[player] = new PlacedLantern(default, default, Tiers[1].GroundTemplate(true));
        fixture._preferences[player] = default;
        fixture._lightStates[player] = new LanternLightState(true);
        fixture._lastBroadcast = [new DisplayEntry(player, default, default, Tiers[1].Item, true, default, LightTuning.Default)];
        fixture._nextModelAttemptAt = 10_000;

        fixture.UseServerWorld(1);
        Assert.True(fixture._models.ContainsKey(player) && fixture._placed.ContainsKey(player));

        fixture.UseServerWorld(2);
        Assert.Equal(0, fixture._models.Count);
        Assert.Equal(0, fixture._placed.Count);
        Assert.Equal(0, fixture._preferences.Count);
        Assert.Equal(0, fixture._lightStates.Count);
        Assert.Equal(0, fixture._lastBroadcast.Length);
        Assert.Equal(0L, fixture._nextModelAttemptAt);
    }

    [KilnTest]
    public void FlatSoleClearsRaisedSupportAndRejectsLedges()
    {
        var feet = new WorldPosition(10, 20, 30);
        foreach (var tier in Tiers)
        {
            var flat = SupportedGround(feet, tier, true, _ => 20);
            Assert.Equal<WorldPosition?>(feet with { Y = 20 + SoleClearance }, flat?.Base);
            Assert.Equal(flat?.Base, flat?.Anchor);
            var raised = SupportedGround(feet, tier, true, p => p.X > feet.X + .03 ? 20.032 : 20);
            Assert.Equal<WorldPosition?>(feet with { Y = 20.032 + SoleClearance }, raised?.Base);
            Assert.False(SupportedGround(feet, tier, true, p => p.X > feet.X ? 20.07 : 20).HasValue);
            Assert.False(SupportedGround(feet, tier, true, p => p.X > feet.X ? null : 20).HasValue);
        }
    }

    [KilnTest]
    public void OuterEdgesCorrectOnlyTheVisibleBase()
    {
        var feet = new WorldPosition(10, 20, 30);
        foreach (var tier in Tiers)
        {
            var reach = tier.GroundEdgeMm / 1000.0;
            foreach (var (x, z) in EdgeSamples)
            {
                bool AtEdge(WorldPosition p) => Math.Abs(p.X - feet.X - x * reach) < .0001 &&
                    Math.Abs(p.Z - feet.Z - z * reach) < .0001;
                int samples = 0;
                var surface = SupportedGround(feet, tier, true, p =>
                {
                    samples++;
                    return AtEdge(p) ? feet.Y + .035 : feet.Y;
                });
                Assert.Equal(9, samples);
                Assert.Equal<WorldPosition?>(feet with { Y = feet.Y + SoleClearance }, surface?.Anchor);
                Assert.Equal<WorldPosition?>(feet with { Y = feet.Y + .035 + SoleClearance }, surface?.Base);
                Assert.False(SupportedGround(feet, tier, true, p => AtEdge(p) ? null : 20).HasValue);
                Assert.False(SupportedGround(feet, tier, true, p => AtEdge(p) ? 19.9 : 20).HasValue);
            }
        }
    }

    [KilnTest]
    public void StandingOnRaisedTerrainKeepsLightsAndSigilsWithTheModel()
    {
        var feet = new WorldPosition(3024, 903.125, 1548);
        foreach (var tier in Tiers)
        {
            var fit = SupportedGround(feet, tier, true, _ => 903);
            Assert.True(fit.HasValue);
            var surface = fit.GetValueOrDefault();
            Assert.Equal(feet with { Y = 903 + SoleClearance }, surface.Anchor);
            Assert.Equal(feet with { Y = feet.Y + SoleClearance }, surface.Base);
            Assert.True(DistanceSquared(surface.Anchor with { X = feet.X + 3 }, surface.Anchor)==9);
            Assert.True(Math.Abs(GroundGlowPosition(surface.Base, tier).Y -
                GroundGlowPosition(surface.Anchor, tier).Y - .125) < .0001);
            Assert.True(Math.Abs(ArcaneMotion.SigilCenter(surface.Base).Y - surface.Base.Y - .014) < .0001);
            var entry = new DisplayEntry(new EntityId(41), default, default, tier.Item, true, default, LightTuning.Default, surface.Base);
            var writer = new NetWriter();
            new GearDisplay([entry]).Encode(writer);
            var reader = new NetReader(writer.WrittenSpan);
            var snapshot = GearDisplay.Decode(ref reader).Entries.Single();
            Assert.True(snapshot.Ground is { } seen && Math.Abs(seen.Y - surface.Base.Y) < .0001);
        }
    }

    [KilnTest]
    public void InvalidGroundAndUnsupportedFootingCannotRaiseTheLantern()
    {
        var feet = new WorldPosition(0, 20, 0);
        var tier = Tiers.Single(t => t.GlowName == "guardian-glow");
        var airborne = SupportedGround(feet, tier, false, _ => 19.85);
        Assert.Equal<WorldPosition?>(feet with { Y = 19.85 + SoleClearance }, airborne?.Base);
        Assert.False(SupportedGround(feet, tier, true, _ => 19.7).HasValue);
        Assert.False(SupportedGround(feet, tier, true, _ => double.NaN).HasValue);
        Assert.False(SupportedGround(feet, tier, true, p => p.Y).HasValue);
        Assert.False(SupportedGround(feet, tier, false, _ => 19).HasValue);
        Assert.False(SupportedGround(feet with { X = double.NaN }, tier, true, _ => 20).HasValue);
        Assert.False(SupportedGround(feet, tier, true, _ => null).HasValue);
    }

    private async Task WaitForSpawnWorld(TestContext test)
    {
        try
        {
            await test.Until(() => Spawn.WorldRunning && Capabilities.Is("spawn.world"),
                TimeSpan.FromSeconds(5), "the spawn service reports the world ready");
        }
        catch
        {
            var row = Capabilities.Get("spawn.world");
            Log.Warn($"Lantern spawn readiness failed. WorldRunning={Spawn.WorldRunning}, " +
                $"spawn.world={row.State}, reason={row.ReasonText}");
            throw;
        }
    }

    [KilnTest]
    public async Task PlacesAndReclaimsExistingTierModels(TestContext test)
    {
        // A server-only fixture checks the authoritative placement state and spawned entities.
        // It does not have a connected character save or a rendered client.
        var fixture = new EmbervaleLanternsMod();
        var owner = new EntityId(0xfffffff0);
        var otherOwner = new EntityId(0xfffffff1);
        var ground = new WorldPosition(0, 100, 0);
        Assert.True(Capabilities.Is("queries.ground"), "The pinned runtime supports ground queries.");
        await WaitForSpawnWorld(test);
        var groundMeshes = new HashSet<Guid>();
        foreach (var tier in Tiers)
        {
            try
            {
                foreach (var lit in new[] { false, true })
                {
                    var groundTemplate = Content.Templates.Get(tier.GroundTemplate(lit));
                    Assert.True(groundTemplate is not null, $"Ground template registered for {tier.Name}, lit={lit}.");
                    var groundMesh = groundTemplate!.Get("ModelResource.model").Guid;
                    var wornMesh = Content.Templates.Get(tier.Template(lit))!.Get("ModelResource.model").Guid;
                    Assert.True(groundMesh != Guid.Empty && groundMesh != wornMesh && groundMeshes.Add(groundMesh),
                        "Each placed variant uses its own ground-sized render model.");
                }
                var surface = new PlacementSurface(ground, .125);
                Assert.True(fixture.TryPlace(owner, tier, lit: false, surface), $"Place {tier.Name}.");
                Assert.False(fixture.TryPlace(owner, tier, lit: true, surface), "An owner can only place one lantern.");
                var original = fixture._placed[owner].Body;
                Assert.True(original.IsAlive);
                Assert.True(fixture.ForgetPlacement(otherOwner), "There is nothing to remove for a different owner.");
                Assert.True(fixture._placed.ContainsKey(owner), "The original owner's lantern is still placed.");
                await test.Ticks(2);
                Assert.False(World.TryRead(original.Id, Ecs.ServerSlotAttachment.Name, out Ecs.ServerSlotAttachment _));
                Assert.True(World.Position(original.Id) is { } at && Math.Abs(at.Y - surface.Base.Y - 0.2775) < 0.01,
                    "The placed bail sits 27.75 cm above the ground fixture.");
                Assert.True(Math.Abs(GroundGlowPosition(ground, tier).Y - ground.Y -
                    (0.185 - tier.ChamberBelowHook) * 1.5) < 0.0001,
                    "The glow follows the scaled chamber.");
                fixture.RefreshPlacedModel(owner, tier, lit: true, fixture._placed[owner]);
                var litBody = fixture._placed[owner].Body;
                var crystal = fixture._placed[owner].Crystal;
                Assert.Equal(tier == ArcaneTier, !crystal.IsNone);
                if (tier == ArcaneTier)
                {
                    Assert.True(crystal.IsAlive && crystal.Id != litBody.Id);
                    Assert.True(World.Position(crystal.Id) is { } center &&
                        Math.Abs(center.Y - surface.Base.Y - GroundModelHeight) < .01);
                }
                Assert.True(litBody.IsAlive && litBody != original, "Lighting replaces the ground model.");
                Assert.Equal(tier.GroundTemplate(true), fixture._placed[owner].Template);
                Assert.Equal(surface, fixture._placed[owner].Surface);
                Assert.True(World.Position(litBody.Id) is { } relit &&
                    Math.Abs(relit.Y - surface.Base.Y - GroundModelHeight) < .01);
                await test.Until(() => !original.IsAlive, TimeSpan.FromSeconds(3), "the old ground model is removed");
                Assert.Equal("Lantern recalled to your belt.", fixture.PlaceOrReclaim(owner, tier, true, ground with { X = 3000 }));
                Assert.False(fixture._placed.ContainsKey(owner));
                await test.Until(() => !litBody.IsAlive, TimeSpan.FromSeconds(3), "the reclaimed ground model is removed");
                if (!crystal.IsNone)
                    await test.Until(() => !crystal.IsAlive, TimeSpan.FromSeconds(3), "the crystal is reclaimed too");
            }
            finally
            {
                fixture.ForgetPlacement(owner);
            }
        }
    }

    [KilnTest]
    public void LanternStartupAndNightModePreserveManualIntent()
    {
        Assert.True(LanternLightState.Initial(LanternStartup.Lit, false));
        Assert.False(LanternLightState.Initial(LanternStartup.Extinguished, true));
        Assert.False(LanternLightState.Initial(LanternStartup.RememberLastState, false));
        Assert.True(LanternLightState.Initial(LanternStartup.RememberLastState, null));
        var state = new LanternLightState(false);
        Assert.False(state.IsLit(null));
        Assert.True(state.IsLit(true));
        state.SetManual(false, true);
        Assert.False(state.IsLit(true));
        Assert.False(state.IsLit(false));
        Assert.True(state.IsLit(true));
    }

    [KilnTest]
    public void RegistersTierItemsAndUpgradeChain()
    {
        Assert.True(_storage is { Slots: 1 } || _sheet is not null, "The server registered a lantern slot.");
        Assert.True(Capabilities.Is("kiln.content"), "The content service is available.");
        Assert.Equal(8, Tiers.Length);
        Assert.Equal(5, Tiers.Count(tier => tier.Rank == 4));
        Assert.Equal(8, Tiers.Select(tier => tier.Item).Distinct().Count());
        foreach (var tier in Tiers)
        {
            var item = Content.Items.Get(tier.GameName);
            Assert.True(item is not null, $"{tier.Name} loaded.");
            Assert.Equal(tier.Item.Value, item!.Id);
            Assert.Equal(1d, item.GetNumber("maxStackSize"), $"{tier.Name} stacks singly.");

            var recipe = Content.Recipes.Get(tier.Recipe);
            Assert.True(recipe is not null, $"{tier.Name} recipe registered.");
            Assert.Equal(CraftLocations[Array.IndexOf(Tiers,tier)].Recipe,recipe!.Id);
            Assert.Equal(new RecipeStack(tier.Item, 1), recipe!.Outputs.Single());
            var precursors = recipe.Inputs.Where(stack => TierOf(stack.Item) is not null).ToArray();
            if (tier.Rank == 1)
                Assert.Equal(0, precursors.Length);
            else
            {
                var previous = Tiers.Single(t => t.Rank == tier.Rank - 1);
                Assert.Equal(new RecipeStack(previous.Item, 1), precursors.Single(),
                    $"{tier.Name} consumes one {previous.Name}.");
            }
            Assert.True(recipe.Inputs.Any(stack => TierOf(stack.Item) is null && stack.Count > 0),
                $"{tier.Name} also requires crafting materials.");
        }
    }

    [KilnTest]
    public void ArcaneMotionStaysCosmeticAndReversesSmoothly()
    {
        var motion = new ArcaneMotion();
        var anchor = new WorldPosition(2, 4, 6);
        for (int i = 0; i < 600; i++)
        {
            var before = motion.Height;
            motion.Advance(1f / 60, true, true, true, true);
            Assert.True(Math.Abs(motion.Height - before) < .005f);
            if (i > 122)
                Assert.True(motion.Height is >= .2299f and <= .2701f);
        }
        var orbit = motion.Orbit(anchor, 0);
        Assert.True(Math.Abs(Math.Pow(orbit.X - 2, 2) + Math.Pow(orbit.Z - 6, 2) - .098 * .098) < .0001);
        for (int i = 0; i < 55; i++) motion.Advance(1f / 60, false, true, true, true);
        var half = motion.Height;
        motion.Advance(1f / 60, true, true, true, true);
        Assert.True(half is > .08f and < .2f && Math.Abs(half - motion.Height) < .005f);
        for (int i = 0; i < 125; i++) motion.Advance(1f / 60, false, true, true, true);
        Assert.Equal(0f, motion.Height);
        Assert.Equal(0f, motion.Fade);
        motion.Advance(.05f, true, false, true, true);
        Assert.True(motion.Spin != 0 && motion.Height == 0 && motion.Yaw == 0);
        motion.Advance(.05f, true, true, false, false);
        Assert.True(motion.Spin == 0 && motion.Bob == 0 && motion.Height == 0);
        Assert.False(ArcaneMotion.InRange(anchor, anchor with { Z = 24.01 }, 18, true));
        Assert.True(ArcaneMotion.InRange(anchor, anchor with { Z = 23.9 }, 18, true));
        Assert.False(ArcaneMotion.InRange(anchor, anchor with { Z = 23.9 }, 18, false));
    }

    [KilnTest]
    public void PlacedArcanePoseIsAbsoluteAndSurvivesCameraDropout()
    {
        const double unit = 4294967296.0;
        var anchor = new WorldPosition(3758.2, 835, 1429.9);
        var at = anchor with { Y = anchor.Y + GroundModelHeight };
        Assert.True(ArcaneMotion.VisibleToViewer(null, anchor, 18, false, true));
        Assert.False(ArcaneMotion.VisibleToViewer(null, anchor, 18, false, false));
        Assert.True(ArcaneMotion.VisibleToViewer(at, anchor, 18, false, false));
        Assert.False(ArcaneMotion.VisibleToViewer(at with { X = at.X + 20 }, anchor, 18, true, true));

        Ecs.RenderTransform body = default;
        body.transform.position.x = (long)((at.X + .03125) * unit);
        body.transform.position.y = (long)(at.Y * unit);
        body.transform.position.z = (long)(at.Z * unit);
        var crystal = body;
        var motion = new ArcaneMotion();
        for (int i = 0; i < 150; i++)
        {
            motion.Advance(1f / 60, true, true, true, true);
            Assert.True(PoseAtAnchor(ref body, anchor, motion, false));
            Assert.True(PoseAtAnchor(ref crystal, anchor, motion, true));
        }
        var raised = body.transform.position.y / unit;
        Assert.True(raised - at.Y is > .229 and < .271);
        Assert.True(Math.Abs(crystal.transform.position.y / unit - raised - motion.Bob) < .0001);
        Assert.True(Math.Abs(body.transform.orientation.y - crystal.transform.orientation.y) > .1);
        Assert.True(PoseAtAnchor(ref body, anchor, motion, false));
        Assert.Equal(raised, body.transform.position.y / unit);
        Assert.False(PoseAtAnchor(ref body, anchor with { X = anchor.X + 1 }, motion, false));
        Assert.Equal(raised, body.transform.position.y / unit);
        for (int i = 0; i < 125; i++)
            motion.Advance(1f / 60, false, true, true, true);
        Assert.True(PoseAtAnchor(ref body, anchor, motion, false));
        Assert.True(Math.Abs(body.transform.position.y / unit - at.Y) < .0001);
        Assert.Equal(9d,DistanceSquared(anchor with { X = anchor.X + 3 }, anchor));
    }

    [KilnTest]
    public void SigilTracksCageYawWithoutRollingOffTheFloor()
    {
        var motion = new ArcaneMotion();
        var ground = new WorldPosition(3758.9, 835, 1429.9);
        var center = ArcaneMotion.SigilCenter(ground);
        Assert.Equal(ground.X, center.X);
        Assert.Equal(ground.Z, center.Z);
        Assert.True(Math.Abs(center.Y - ground.Y - .014) < .00001);
        var reachedHalfTurn = false;
        for (int i = 0; i < 1380; i++)
        {
            motion.Advance(1f / 60, i < 1200, true, true, true);
            var rotation = motion.SigilRotation;
            var up = Vector3.Transform(Vector3.UnitY, rotation);
            var rim = Vector3.Transform(Vector3.UnitZ, rotation);
            Assert.True(Vector3.Distance(up, Vector3.UnitY) < .00001f);
            Assert.True(Math.Abs(rim.Y) < .00001f);
            Assert.True(Math.Abs(rim.X - MathF.Sin(motion.Yaw)) < .00001f);
            Assert.True(Math.Abs(rim.Z - MathF.Cos(motion.Yaw)) < .00001f);
            reachedHalfTurn |= rim.Z < -.99f;
        }
        Assert.True(reachedHalfTurn);
        Assert.Equal(0f, motion.Fade);
        motion.Advance(.05f, true, true, false, false);
        Assert.Equal(Quaternion.Identity, motion.SigilRotation);
    }

    [KilnTest]
    public void ArcanePoseFollowsNativeInterpolationWithoutChangingItsInputs()
    {
        var ground = new WorldPosition(3758.9, 835, 1429.9);
        double hook = ground.Y + GroundModelHeight;
        Ecs.RenderTransform rest = default;
        rest.transform.position.x = (long)(ground.X * RenderUnits);
        rest.transform.position.y = (long)Math.Round(hook * RenderUnits);
        rest.transform.position.z = (long)(ground.Z * RenderUnits);
        rest.transform.orientation.w = 1;
        rest.transform.scale.x = rest.transform.scale.y = rest.transform.scale.z = 1;
        rest.interpolationSource = rest.interpolationTarget = rest.transform;
        rest.interpolationSourceTick = 17;
        rest.interpolationNewestTick = 18;
        var motion = new ArcaneMotion();
        double previous = 0;
        for (int step = 0; step < 330; step++)
        {
            motion.Advance(1f / 60, step < 180, true, true, true);
            var body = NativeStep(step);
            var core = NativeStep(step);
            Assert.True(PoseAtAnchor(ref body, ground, motion, false));
            Assert.True(PoseAtAnchor(ref core, ground, motion, true));
            Verify(body, motion.Height, step);
            Verify(core, (double)motion.Height + motion.Bob, step);
            var seen = body.transform.position.y / RenderUnits - hook;
            Assert.True(Math.Abs(seen - previous) < .005, "A refreshed network target must not produce a visible jump.");
            previous = seen;
            if (step is >= 120 and < 180)
                Assert.True(seen is > .229 and < .271);
        }
        Assert.True(Math.Abs(previous) <= 1 / RenderUnits);

        Ecs.RenderTransform NativeStep(int step)
        {
            var sample = rest;
            // The 0.6.2 client saw a raised source, a floor target and
            // intermediate heights even when the animation was steady.
            if (step % 3 != 0)
                sample.interpolationSource.position.y += (long)(.236 * RenderUnits);
            if (step % 3 == 2)
                sample.interpolationTarget = sample.interpolationSource;
            sample.transform.position.y += (long)(((step % 3) switch { 1 => .129, 2 => .236, _ => 0 }) * RenderUnits);
            return sample;
        }

        void Verify(Ecs.RenderTransform sample, double lift, int step)
        {
            var native = NativeStep(step);
            Assert.True(Math.Abs(sample.transform.position.y / RenderUnits - hook - lift) <= 1 / RenderUnits);
            Assert.Equal(native.interpolationSource.position.y, sample.interpolationSource.position.y);
            Assert.Equal(native.interpolationTarget.position.y, sample.interpolationTarget.position.y);
            Assert.Equal(native.interpolationSource.orientation.y, sample.interpolationSource.orientation.y);
            Assert.Equal(native.interpolationTarget.orientation.w, sample.interpolationTarget.orientation.w);
            Assert.Equal(1f, sample.transform.scale.y);
            Assert.Equal(rest.transform.position.x, sample.transform.position.x);
            Assert.Equal(rest.transform.position.z, sample.transform.position.z);
            Assert.Equal(rest.interpolationSourceTick, sample.interpolationSourceTick);
            Assert.Equal(rest.interpolationNewestTick, sample.interpolationNewestTick);
        }
    }

    [KilnTest]
    public void SpecialtyLightsAndGroundAnchorsRoundTrip()
    {
        var config = new LanternLightingConfig
        {
            CampBrightness = 1.25, ShroudBrightness = 1.5, GuardianBrightness = 1.75,
            WayfarerBrightness = 2, ArcanistBrightness = 2.25, ArcanistRange = LanternRange.Longest,
        };
        var origin = new WorldPosition(3, 4, 5);
        var entries = Tiers.Select((tier, index) => new DisplayEntry(new EntityId((uint)index + 1),
            default, default, tier.Item, true, default, config.ForLantern(tier.GlowName), origin,
            tier == ArcaneTier ? new EntityId(902) : default)).ToArray();
        var writer = new NetWriter();
        new GearDisplay(entries).Encode(writer);
        var reader = new NetReader(writer.WrittenSpan);
        var decoded = GearDisplay.Decode(ref reader);
        Assert.True(decoded.Entries.SequenceEqual(entries));
        Assert.Equal(5, entries.Skip(3).Select(entry => entry.Light.Brightness).Distinct().Count());
        Assert.Equal(LanternRange.Longest, config.ForLantern("arcanist-glow").Range);
        Assert.Equal(LightTuning.Default, config.ForLantern("globe-glow"));
        var wayfarer = Tiers.Single(tier => tier.GlowName == "wayfarer-glow");
        Assert.True(Math.Abs(GroundGlowPosition(origin, wayfarer).Z - origin.Z - 0.0675) < .0001);
        var camp = Tiers.Single(tier => tier.GlowName == "camp-glow");
        Assert.False(SupportedGround(origin, camp, true, point => point.X > 3.05 ? null : 4).HasValue);
    }

    [KilnTest]
    public void SpecialtyAccentsUseBakedModelScaleAndLocalLensAxis()
    {
        var ground = new WorldPosition(73, 24, -552);
        var guardian = Tiers.Single(t => t.GlowName == "guardian-glow");
        var crest = SpecialtyPoint(GroundGlowPosition(ground, guardian), new Vector3(0, .047f, .049f));
        Assert.True(Math.Abs(crest.Y - ground.Y - .162) < .0001);
        Assert.True(Math.Abs(crest.Z - ground.Z - .0735) < .0001);
        for (var i = 0; i < 4; i++)
        {
            var normal = Vector3.Transform(Vector3.UnitY, CrestRotation(i));
            var down = Vector3.Transform(Vector3.UnitZ, CrestRotation(i));
            Assert.True(normal.Y > .43f && normal.Y < .45f && down.Y < -.89f);
            Assert.True(Vector3.Dot(normal, Vector3.Transform(Vector3.UnitY, CrestRotation(i + 2))) < -.6f);
        }
        var lens = GroundGlowPosition(ground, Tiers.Single(t => t.GlowName == "wayfarer-glow"));
        var shaft = SpecialtyPoint(lens, new Vector3(0, 0, .224f));
        Assert.True(Math.Abs(shaft.Z - lens.Z - .33 - .006) < .0001);
        Assert.Equal(lens.Y, shaft.Y);
        Assert.True(Vector3.Distance(Vector3.Transform(Vector3.UnitY, LensAxis), Vector3.UnitZ) < .0001f);
        Assert.Equal(ground, SpecialtyPoint(ground, Vector3.Zero));
    }

    [KilnTest]
    public void RegistersSeparateUnlitAndLitMeshes()
    {
        Assert.True(Capabilities.Is("kiln.content"), "The content service is available.");
        var meshes = new HashSet<Guid>();
        foreach (var tier in Tiers)
        {
            foreach (var lit in new[] { false, true })
            {
                var template = Content.Templates.Get(tier.Template(lit));
                Assert.True(template is not null, $"{tier.Name} has a template for lit={lit}.");
                var mesh = template!.Get("ModelResource.model").Guid;
                Assert.True(mesh != Guid.Empty && meshes.Add(mesh), $"{tier.Name} uses a distinct mesh for lit={lit}.");
            }
        }
    }

    [KilnTest]
    public async Task SpawnsTransientPelvisModel(TestContext test)
    {
        Assert.True(Capabilities.Is("kiln.content"), "The content service is available.");
        await WaitForSpawnWorld(test);
        Assert.True(Capabilities.Is("spawn.destroy"), "The server can remove test entities.");
        Assert.True(Capabilities.Is("kiln.world"), "The world service is available.");
        Assert.True(Spawn.SupportsComponents, "The server accepts typed spawn components.");
        var model = Content.Templates.Get(ModelName);
        Assert.True(model is not null, "The model template is loaded.");
        Assert.Equal(LanternMesh, model!.Get("ModelResource.model").Guid);
        var clipTemplate = Content.Templates.Get(ClipName);
        Assert.True(clipTemplate is not null, "The separate clip template is loaded.");
        Assert.Equal(ClipMesh, clipTemplate!.Get("ModelResource.model").Guid);

        var origin = new WorldPosition(0, 100, 0);
        var player = Spawn.TryEntity("1_Player", origin, options: new SpawnOptions { Flags = SpawnFlags.Transient });
        Assert.True(player.Ok, player.Reason);
        try
        {
            await test.Until(() => Items.Read(player.Entity.Id)?.Initialized == true, TimeSpan.FromSeconds(5),
                "the disposable character's inventory");
            foreach (var tier in Tiers)
            {
                var give = await Items.Give(player.Entity.Id, tier.Item);
                Assert.Equal(1, give.Done, give.Message);
                Assert.Equal(1, Items.Read(player.Entity.Id)?.Count(tier.Item) ?? 0,
                    $"The game inventory accepts {tier.Name}.");
                foreach (var template in new[] { tier.UnlitTemplate, tier.LitTemplate })
                {
                    var body = SpawnLanternPart(player.Entity.Id, origin, template);
                    Assert.True(body.Ok, body.Reason);
                    try
                    {
                        await test.Ticks(2);
                        Assert.True(World.TryRead(body.Entity.Id, Ecs.ServerSlotAttachment.Name,
                            out Ecs.ServerSlotAttachment attachment), $"{tier.Name} has a belt attachment.");
                        Assert.Equal(player.Entity.Id.Value, (uint)attachment.attachedToEntityId);
                        Assert.Equal(Ecs.AttachmentSlot.Pelvis, attachment.attachmentSlot);
                    }
                    finally
                    {
                        Assert.True(RemoveModel(body.Entity), $"Remove the {tier.Name} test model.");
                    }
                }
            }
            // The disposable entity is not a connected player. Keep its visuals
            // out of the live instance's periodic disconnected-player cleanup.
            var fixture = new EmbervaleLanternsMod();
            var lantern = SpawnLanternPart(player.Entity.Id, origin with { X = origin.X + 6 }, Tiers[0].UnlitTemplate);
            Assert.True(lantern.Ok, lantern.Reason);
            var clip = EntityRef.None;
            try
            {
                var clipSpawn = SpawnLanternPart(player.Entity.Id, origin with { X = origin.X + 6 }, ClipTemplate);
                Assert.True(clipSpawn.Ok, clipSpawn.Reason);
                clip = clipSpawn.Entity;
                await test.Ticks(3);
                Assert.True(World.TryRead(lantern.Entity.Id, Ecs.ServerSlotAttachment.Name,
                    out Ecs.ServerSlotAttachment link), "The server lantern has a native attachment.");
                Assert.Equal(player.Entity.Id.Value, (uint)link.attachedToEntityId);
                Assert.Equal(Ecs.AttachmentSlot.Pelvis, link.attachmentSlot);
                Assert.True(MathF.Abs(link.offset.localOffset.x - 0.09f) < 0.002f &&
                    MathF.Abs(link.offset.localOffset.y + 0.237f) < 0.002f &&
                    MathF.Abs(link.offset.localOffset.z + 0.05f) < 0.002f, "The clip is at the right side of the waist.");
                Assert.True(MathF.Abs(link.offset.orientationOffset.z + 0.5736f) < 0.001f &&
                    MathF.Abs(link.offset.orientationOffset.w - 0.8192f) < 0.001f, "The body tilts outward around its bail.");
                Assert.True(World.TryRead(clip.Id, Ecs.ServerSlotAttachment.Name, out Ecs.ServerSlotAttachment clipLink),
                    "The clip has its own attachment.");
                Assert.Equal(link.attachedToEntityId, clipLink.attachedToEntityId);
                Assert.Equal(link.attachmentSlot, clipLink.attachmentSlot);
                Assert.Equal(link.offset.localOffset.x, clipLink.offset.localOffset.x);
                Assert.Equal(link.offset.localOffset.y, clipLink.offset.localOffset.y);
                Assert.Equal(link.offset.localOffset.z, clipLink.offset.localOffset.z);
                Assert.True(MathF.Abs(clipLink.offset.orientationOffset.z + 0.7071f) < 0.001f &&
                    MathF.Abs(clipLink.offset.orientationOffset.w - 0.7071f) < 0.001f, "The clip stays upright at the belt.");
                await test.Until(() => World.Position(player.Entity.Id) is { } playerAt &&
                    World.Position(lantern.Entity.Id) is { } lampAt && Math.Abs(lampAt.X - playerAt.X) < 1 &&
                    World.Position(clip.Id) is { } clipAt && Math.Abs(clipAt.X - playerAt.X) < 1,
                    TimeSpan.FromSeconds(3), "both visuals move to the character");

                fixture._models[player.Entity.Id] = new LanternParts(lantern.Entity, clip, Tiers[0].UnlitTemplate);
                var lit = fixture.EnsureModels(player.Entity.Id, Tiers[0].LitTemplate);
                Assert.True(lit.Body.IsAlive && lit.Body != lantern.Entity, "Lighting up spawns the lit body.");
                Assert.Equal(clip, lit.Clip);
                Assert.True(lit.Hanger.IsAlive);
                await test.Until(() => !lantern.Entity.IsAlive, TimeSpan.FromSeconds(3), "the unlit body is removed");
                var off = fixture.EnsureModels(player.Entity.Id, Tiers[0].UnlitTemplate);
                Assert.True(off.Body.IsAlive && off.Body != lit.Body, "Extinguishing spawns the unlit body.");
                Assert.Equal(clip, off.Clip);
                await test.Until(() => !lit.Body.IsAlive, TimeSpan.FromSeconds(3), "the lit body is removed");
                var arcane = fixture.EnsureModels(player.Entity.Id, ArcaneTier.LitTemplate);
                Assert.True(arcane.Body.IsAlive && arcane.Crystal.IsAlive);
                Assert.Equal(clip, arcane.Clip);
                await test.Ticks(12);
                Assert.Equal(arcane, fixture.EnsureModels(player.Entity.Id, ArcaneTier.LitTemplate),
                    "An unchanged display must keep its existing entities.");
                Assert.True(World.TryRead(arcane.Crystal.Id, Ecs.ServerSlotAttachment.Name,
                    out Ecs.ServerSlotAttachment coreMount));
                Assert.Equal(player.Entity.Id.Value, (uint)coreMount.attachedToEntityId);
                var dim = fixture.EnsureModels(player.Entity.Id, ArcaneTier.UnlitTemplate);
                Assert.True(dim.Crystal.IsNone && dim.Body.IsAlive);
                Assert.Equal(clip, dim.Clip);
                Assert.Equal(lit.Hanger,dim.Hanger);
                await test.Until(() => !arcane.Body.IsAlive && !arcane.Crystal.IsAlive,
                    TimeSpan.FromSeconds(3), "both lit worn parts disappear on extinguish");
            }
            finally
            {
                var parts = fixture._models.Remove(player.Entity.Id, out var attached) ? attached : new LanternParts(lantern.Entity, clip);
                Assert.True(RemoveModels(parts), "Both transient visuals were removed.");
            }
        }
        finally
        {
            Assert.True(Spawn.DestroyIfAlive(player.Entity), "The disposable character was removed.");
        }
    }

    [KilnTest]
    public void SwayIsBoundedAndSettlesAtRest()
    {
        var innerRim = Vector3.Transform(new Vector3(-0.05f, -0.08f, 0),
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 20 * MathF.PI / 180));

        float Traverse(double metresPerSecond)
        {
            var swing = new LanternSway();
            var peak = 0f;
            for (var i = 0; i < 240; i++)
            {
                var now = i / 60d;
                var pose = swing.Advance(new WorldPosition(now * metresPerSecond, 0, 0), now);
                Assert.True(pose.Outward >= 0 && pose.Outward <= LanternSway.MaxOutward, "The outward stop holds.");
                Assert.True(Vector3.Transform(innerRim, pose.Rotation).X >= innerRim.X - 0.00001f,
                    "The inner rim never moves toward the robe past its resting clearance.");
                peak = Math.Max(peak, pose.Outward);
            }

            var resting = new WorldPosition(239 / 60d * metresPerSecond, 0, 0);
            SwayPose stopped = default;
            for (var i = 240; i < 360; i++)
                stopped = swing.Advance(resting, i / 60d);
            Assert.Equal(0f, stopped.Outward);
            Assert.Equal(0f, stopped.Forward);
            Assert.Equal(0f, swing.Advance(new WorldPosition(100, 0, 100), 7).Outward);
            return peak;
        }

        Assert.Equal(0f, Traverse(0));
        var walk = Traverse(1.7);
        Assert.True(walk > 0, "Walking produces a small sway.");
        Assert.True(Traverse(4.8) > walk, "Running produces a wider sway than walking.");
    }

    [KilnTest]
    public void ServerLightingPageCoversEveryLantern()
    {
        Assert.NotNull(_lightingWindow);
        var menu = new LightingWindow(_lighting!);
        var host = new ServerUiViewer(new EntityId(900), "Test host", 0, 0, true);
        var guest = host with { Hosted = false };
        Assert.True(menu.Window.Visible!(host));
        Assert.False(menu.Window.Visible!(guest));
        Assert.False(menu.Window.Visible!(host with { Player = EntityId.None }));
        Assert.False(menu.Submit(guest, "open-camp", _ => null).Ok);
        Assert.False(menu.Submit(host, "open-offset", _ => null).Ok);
        var overview = menu.Submit(host, "back", _ => null).Page!;
        var buttons = overview.Rows.OfType<ServerButtonRow>().ToArray();
        Assert.Equal(Tiers.Length, buttons.Length);
        foreach (var tier in Tiers)
        {
            var button = buttons.Single(row => row.Label.StartsWith(tier.Name, StringComparison.Ordinal));
            var page = menu.Submit(host, button.Id, _ => null).Page!;
            var radius = page.Rows.OfType<ServerChoiceRow>().Single();
            Assert.Equal(5, radius.Options.Count);
            Assert.Equal(5, radius.Options.Select(r => r.Value).Distinct().Count());
            Assert.True(radius.Options.All(r => r.Label.Contains(" m")));
            if (tier.GlowName == "camp-glow")
                Assert.True(radius.Options.Single(r => r.Value == "Standard").Label.Contains("12 m worn / 14 m placed"));
            Assert.Equal(_lighting!.Value.ForLantern(tier.GlowName).Range.ToString(), radius.Value);
            Assert.Equal("brightness", page.Rows.OfType<ServerFieldRow>().Single().Id);
            Assert.True(page.Rows.OfType<ServerButtonRow>().Single(row => row.Id.StartsWith("save-"))
                .Sends.SequenceEqual(new[] { "radius", "brightness" }));
            Assert.True(page.Rows.OfType<ServerButtonRow>().Single(row => row.Id.StartsWith("reset-")).Confirm != null);
        }
    }

    [KilnTest]
    public void ServerLightingChangesValidatePersistAndSync()
    {
        var config = _lighting!;
        var menu = new LightingWindow(config);
        var host = new ServerUiViewer(new EntityId(900), "Test host", 0, 0, true);
        var original = config.Value.CampBrightness;
        var range = config.Value.CampRange;
        var target = range == LanternRange.Longest ? LanternRange.Shortest : LanternRange.Longest;
        var originalSync = config.SyncedValuesJson();
        string ActionId(string prefix) => menu.Submit(host, "open-camp", _ => null).Page!
            .Rows.OfType<ServerButtonRow>().Single(row => row.Id.StartsWith(prefix, StringComparison.Ordinal)).Id;
        var save = ActionId("save-");
        var reset = ActionId("reset-");
        try
        {
            Assert.False(menu.Submit(host with { Hosted = false }, save, _ => "1").Ok);
            Assert.False(menu.Submit(host with { Hosted = false }, reset, _ => null).Ok);
            Assert.False(menu.Submit(host, save, id => id == "radius" ? "6" : "1").Ok);
            foreach (var invalid in new string?[] { null, "", "NaN", "Infinity", "0", "0.2", "1.23", "3.05" })
                Assert.False(menu.Submit(host, save, id => id == "radius" ? target.ToString() : invalid).Ok);
            Assert.Equal(originalSync, config.SyncedValuesJson());
            var reply = menu.Submit(host, save, id => id == "radius" ? target.ToString() : "1,25");
            Assert.True(reply.Ok, reply.Message);
            Assert.True(originalSync != config.SyncedValuesJson(), "Lighting save reported success but did not change synchronized values.");
            Assert.Equal(new LightTuning(target, 1.25f), config.Value.ForLantern("camp-glow"));
            Assert.False(menu.Submit(host, reset, _ => null).Ok, "An old form cannot overwrite a newer edit.");
            config.Reload();
            Assert.Equal(target, config.Value.CampRange);
            Assert.Equal(1.25, config.Value.CampBrightness);
            Assert.Equal(target.ToString(), menu.Submit(host, "open-camp", _ => null).Page!
                .Rows.OfType<ServerChoiceRow>().Single().Value);
            var resetReply = menu.Submit(host, ActionId("reset-"), _ => null);
            Assert.True(resetReply.Ok, "Lighting reset reply: " + resetReply.Message);
            Assert.Equal(LightTuning.Default, config.Value.ForLantern("camp-glow"));
        }
        finally
        {
            Assert.True(config.TrySet("campBrightness", original, out var error), error);
            Assert.True(config.TrySet("campRange", range, out error), error);
            Assert.Equal(originalSync, config.SyncedValuesJson());
        }
    }

    [KilnTest]
    public void DockNeedsSpaceForCellAndFooter()
    {
        Assert.True(FitsBelow(1080, 900, 1), "The compact cell fits in a clear lower gutter.");
        Assert.False(FitsBelow(1080, 985, 1), "The slot stays hidden when it would overlap the bottom of the screen.");
        Assert.False(FitsBelow(1440, 1255, 1.5f), "The reserve scales with the UI.");
    }
}
