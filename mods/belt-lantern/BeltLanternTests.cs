using System.Numerics;
using Kiln;
using Kiln.Testing;
using Ecs = Kiln.Ecs;
using Assert = Kiln.Testing.Assert;

namespace BeltLantern;

public sealed partial class BeltLanternMod
{
    [KilnTest]
    public void RegistersTierItemsAndUpgradeChain()
    {
        Assert.True(_storage is { Slots: 1 }, "The server registered one storage cell.");
        Assert.True(Capabilities.Is("kiln.content"), "The content service is available.");
        ItemId previous = default;
        foreach (var tier in Tiers)
        {
            var item = Content.Items.Get(tier.GameName);
            Assert.True(item is not null, $"{tier.Name} loaded.");
            Assert.Equal(tier.Item.Value, item!.Id);
            Assert.Equal(1d, item.GetNumber("maxStackSize"), $"{tier.Name} stacks singly.");

            var recipe = Content.Recipes.Get(tier.Recipe);
            Assert.True(recipe is not null, $"{tier.Name} recipe registered.");
            Assert.Equal(new RecipeStack(tier.Item, 1), recipe!.Outputs.Single());
            if (!previous.IsNone)
                Assert.Equal(1, recipe.Inputs.Where(stack => stack.Item == previous).Sum(stack => stack.Count),
                    $"{tier.Name} requires exactly one previous-tier lantern.");
            Assert.True(recipe.Inputs.Any(stack => TierOf(stack.Item) is null && stack.Count > 0),
                $"{tier.Name} also requires crafting materials.");
            previous = tier.Item;
        }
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
        Assert.True(Capabilities.Is("spawn.world"), "The server spawn world runs.");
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
            }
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
                Assert.True(MathF.Abs(link.offset.orientationOffset.z + 0.7071f) < 0.001f &&
                    MathF.Abs(link.offset.orientationOffset.w - 0.7071f) < 0.001f, "The clip's attachment cancels the pelvis roll at rest.");
                Assert.True(World.TryRead(clip.Id, Ecs.ServerSlotAttachment.Name, out Ecs.ServerSlotAttachment clipLink),
                    "The clip has its own attachment.");
                Assert.Equal(link.attachedToEntityId, clipLink.attachedToEntityId);
                Assert.Equal(link.attachmentSlot, clipLink.attachmentSlot);
                Assert.Equal(link.offset.localOffset.x, clipLink.offset.localOffset.x);
                Assert.Equal(link.offset.localOffset.y, clipLink.offset.localOffset.y);
                Assert.Equal(link.offset.localOffset.z, clipLink.offset.localOffset.z);
                await test.Until(() => World.Position(player.Entity.Id) is { } playerAt &&
                    World.Position(lantern.Entity.Id) is { } lampAt && Math.Abs(lampAt.X - playerAt.X) < 1 &&
                    World.Position(clip.Id) is { } clipAt && Math.Abs(clipAt.X - playerAt.X) < 1,
                    TimeSpan.FromSeconds(3), "both visuals move to the character");

                _models[player.Entity.Id] = new LanternParts(lantern.Entity, clip, Tiers[0].UnlitTemplate);
                var lit = EnsureModels(player.Entity.Id, Tiers[0].LitTemplate);
                Assert.True(lit.Body.IsAlive && lit.Body != lantern.Entity, "Lighting up spawns the lit body.");
                Assert.Equal(clip, lit.Clip);
                await test.Until(() => !lantern.Entity.IsAlive, TimeSpan.FromSeconds(3), "the unlit body is removed");
                var off = EnsureModels(player.Entity.Id, Tiers[0].UnlitTemplate);
                Assert.True(off.Body.IsAlive && off.Body != lit.Body, "Extinguishing spawns the unlit body.");
                Assert.Equal(clip, off.Clip);
                await test.Until(() => !lit.Body.IsAlive, TimeSpan.FromSeconds(3), "the lit body is removed");
            }
            finally
            {
                var parts = _models.Remove(player.Entity.Id, out var attached) ? attached : new LanternParts(lantern.Entity, clip);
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
    public void DockNeedsSpaceForCellAndFooter()
    {
        Assert.True(FitsBelow(1080, 900, 1), "The compact cell fits in a clear lower gutter.");
        Assert.False(FitsBelow(1080, 985, 1), "The slot stays hidden when it would overlap the bottom of the screen.");
        Assert.False(FitsBelow(1440, 1255, 1.5f), "The reserve scales with the UI.");
    }
}
