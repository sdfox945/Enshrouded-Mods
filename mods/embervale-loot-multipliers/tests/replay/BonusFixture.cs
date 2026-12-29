using System.Collections;
using System.Reflection;
using Kiln;
using Kiln.TestKit;

internal static class BonusFixture
{
    public static void Run(KilnHarness kiln, string folder, string configPath, string modId)
    {
        File.WriteAllText(configPath, """
            {
              "tierOdds":{"goldChests":[100,0,0,0,0],"bosses":[100,0,0,0,0]},
              "bonusRewards":{"enabled":true,"goldChests":[100,1],"bosses":[100,2]}
            }
            """);
        const string chestTemplate = "lootchest_random_gold";
        const string enemyTemplate = "Enemy_Fixture_Boss";
        kiln.Items.PlayerInventories = 1;
        var sword = kiln.Items.AddItem("FixtureBonusSword", 1, gear: true, levelMin: 1, levelMax: 20);
        var filler = kiln.Items.AddItem("FixtureFiller", 1);
        kiln.Spawned.AddTemplate(chestTemplate, TemplateKind.Prop);
        kiln.Spawned.AddTemplate(enemyTemplate);
        var loaded = kiln.LoadFolder(folder);
        kiln.Step(3);
        Require(loaded.IsLoaded, "bonus package loads");
        var opener = kiln.Players.Join("Opener", steamId: 101, rights: PlayerPermissions.KickBan,
            isAdmin: true, position: new WorldPosition(1, 0, 0));
        var helper = kiln.Players.Join("Helper", steamId: 102, position: new WorldPosition(2, 0, 0));
        var distant = kiln.Players.Join("Distant", steamId: 103, position: new WorldPosition(100, 0, 0));
        kiln.Step(2);

        var instance = loaded.Instance;
        var type = instance.GetType();
        const BindingFlags instanceFlags = BindingFlags.NonPublic | BindingFlags.Instance;
        Type Nested(string name) => type.GetNestedType(name, BindingFlags.NonPublic)!;
        var gearPool = Array.CreateInstance(Nested("BonusGear"), 1);
        gearPool.SetValue(Activator.CreateInstance(Nested("BonusGear"), sword, 1, 1, 20,
            Enum.Parse(Nested("GearSpec"), "Neutral")), 0);
        var recipientType = Nested("BonusRecipient");
        object Recipient(Player player) => recipientType.GetMethod("Of")!.Invoke(null, [player])!;

        kiln.As(loaded, () =>
        {
            type.GetField("_bonusPool", instanceFlags)!.SetValue(instance, gearPool);
            type.GetField("_bonusCatalogPending", instanceFlags)!.SetValue(instance, false);
            var permission = modId + ".settings.edit";
            Permissions.Register(permission, PermissionLevel.Admin, "Fixture edit permission");
            var canEdit = type.GetMethod("CanEditLoot", BindingFlags.Static | BindingFlags.NonPublic)!;
            bool Allowed(FakePlayer viewer, bool hosted = false) => (bool)canEdit.Invoke(null,
                [new ServerUiViewer(viewer.Entity, "Viewer", 0, 0, hosted)])!;
            Require(Allowed(opener) && !Allowed(helper) && Allowed(helper, hosted: true),
                "permission allows the administrator and local host, and denies an ordinary guest");

            var chest = Spawn.TryEntity(chestTemplate, new WorldPosition(0, 0, 0)).Entity.Id;
            var who = Players.Find(opener.Entity)!;
            var reward = type.GetMethod("RewardChestOpener", instanceFlags)!;
            reward.Invoke(instance, [chest, who.Entity, who.Handle, Recipient(who), 4f]);
            reward.Invoke(instance, [chest, who.Entity, who.Handle, Recipient(who), 4f]);
        });
        kiln.Step(4);
        Require(opener.Inventory.Count(sword) == 1 && helper.Inventory.Count(sword) == 0,
            "the same fresh chest observation awards only the opener, once");

        // TestKit has no game creature catalog. Seed the result of contributor collection and exercise real damage,
        // death, inventory and chat-command handling against the loaded package.
        Require(helper.Inventory.Put(filler, 8) == 8, "fill the helper's inventory");
        var enemy = kiln.As(loaded, () =>
        {
            var victim = Spawn.TryEntity(enemyTemplate, new WorldPosition(0, 0, 0)).Entity.Id;
            var bossTier = type.GetField("BossTier", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            var source = Activator.CreateInstance(Nested("BonusSource"), bossTier, "cb2b797a", 5)!;
            var contributorsType = typeof(Dictionary<,>).MakeGenericType(recipientType, typeof((EntityId, long)));
            var contributors = (IDictionary)Activator.CreateInstance(contributorsType)!;
            foreach (var player in new[] { opener, helper, distant })
            {
                var current = Players.Find(player.Entity)!;
                contributors.Add(Recipient(current), (current.Entity, Environment.TickCount64));
            }
            var encounter = Activator.CreateInstance(Nested("BonusEncounter"), source, contributors)!;
            var active = (IDictionary)type.GetField("_bonusEncounters", instanceFlags)!.GetValue(instance)!;
            active.Add(EntityRef.Of(victim), encounter);
            return victim;
        });
        kiln.Combat.SetHealth(enemy, 10, 10);
        kiln.Combat.Hit(enemy, 10, opener.Entity);
        kiln.Step(7);
        Require(opener.Inventory.Count(sword) == 3 && helper.Inventory.Count(sword) == 0 && distant.Inventory.Count(sword) == 0,
            "the near killer receives a two-piece bundle; full and distant inventories receive no pieces yet");
        helper.Inventory.Clear();
        kiln.RunCommand(helper, "lootbonus claim");
        kiln.Step(7);
        kiln.RunCommand(helper, "lootbonus claim");
        kiln.Step(7);
        Require(helper.Inventory.Count(sword) == 2 && opener.Inventory.Count(sword) == 3 && distant.Inventory.Count(sword) == 0,
            "the near helper retrieves only their queued bundle, exactly once");
        Console.WriteLine("PASS server editor permissions and individual bonus gear, chest dedupe, contribution distance and overflow claim");

        void Require(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label + "\n" + kiln.DumpLogs());
        }
    }
}
