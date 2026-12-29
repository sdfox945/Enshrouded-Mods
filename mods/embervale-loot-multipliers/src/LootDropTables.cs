namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    // Fixed inventory table IDs from death sequences and spawned corpse templates in game data 1317040.
    // Tables shared between enemies and wildlife, or reused by ordinary world containers, stay unclassified.
    private static readonly HashSet<string> WildlifeDropTables =
    [
        "game:drops_17417b7e", // Enemy_Wildlife_Goat
        "game:drops_1debc966", // Animal_Yak
        "game:drops_21e0b0cc", // Enemy_Wildlife_Bird_Turkey_FatBird
        "game:drops_2f758e41", // Enemy_Raven
        "game:drops_4367e18a", // Enemy_Rat
        "game:drops_47d20f4d", // Enemy_Wildlife_Flying
        "game:drops_51216083", // Enemy_Wildflife_Fish
        "game:drops_6ecf2ace", // Enemy_Wildlife_Wolf_Heavy
        "game:drops_70a65d18", // Enemy_Wildlife_Wolf
        "game:drops_8d16b45a", // Enemy_Crab
        "game:drops_9c4c7de8", // Enemy_Crab
        "game:drops_9d4022b4", // Enemy_Wildlife_Sabertooth
        "game:drops_ae489656", // Enemy_Wildlife_Sabertooth
        "game:drops_d298b5c0", // Enemy_Transformer_Yak
        "game:drops_dcc5b2e8", // Enemy_Crocodile
        "game:drops_e7502947", // Enemy_Raven
        "game:drops_edd05c82", // Enemy_Crocodile_Amphibious
        "game:drops_f2f24038", // Enemy_SandDigger
        "game:drops_f7621933", // Enemy_Wildlife_Wolf
        "game:drops_fb9937c4", // Enemy_Wildlife_Bunny
        "game:lootcontainer_enemy_corpse_capybara", // Enemy_Wildlife_Capybara
        "game:lootcontainer_enemy_corpse_goat", // Animal_Bunny
        "game:lootcontainer_enemy_corpse_sanddigger", // Enemy_SandDigger
        "game:lootcontainer_enemy_wildlife_bird_feather", // Animal_Bird_T4_Desert
        "game:lootcontainer_enemy_wildlife_catdeer_leather", // Enemy_Wildlife_CatDeer
    ];

    private static readonly HashSet<string> EnemyDropTables =
    [
        "game:drops_03269f6c", // Enemy_Heavy_Cyclops_Fog
        "game:drops_0a2838d1", // Enemy_Fog_TentacleSpawner
        "game:drops_0f1a429f", // Enemy_Heavy_Cyclops_Natural
        "game:drops_103a1b43", // Enemy_Scavenger_Desert_Heavy
        "game:drops_259bf1f5", // Enemy_Scavenger_Ranger
        "game:drops_2c5db4f9", // Enemy_Skeleton_Heavy
        "game:drops_2f5dadbe", // Enemy_AncientConstruct_Modular
        "game:drops_31db827d", // Enemy_Vukah_Shaman
        "game:drops_321d9b89", // Enemy_Bug_CritterQueen
        "game:drops_374b8e72", // Enemy_Vukah_Ranger
        "game:drops_42d872f6", // Enemy_Scavenger_Ranger
        "game:drops_4b303d75", // Enemy_Wildbeast_Spider_Huge
        "game:drops_4b5e5ca1", // Enemy_Scavenger_Melee01
        "game:drops_4cb74ccc", // Enemy_Fog_Monstrosity
        "game:drops_4d79cb0b", // Enemy_Scavenger_Melee_Bully
        "game:drops_5e41f975", // Enemy_Wildbeast_Scorpion
        "game:drops_5f28cb2e", // Enemy_Scavenger_Ranger
        "game:drops_653396b4", // Enemy_Midboss_Vukah_Biggfoot
        "game:drops_68e54628", // Enemy_Bug_CritterQueen
        "game:drops_6e57741d", // Enemy_Vukah_Shaman
        "game:drops_700d18b1", // Enemy_Fog_Predator
        "game:drops_734e52ab", // Enemy_Vukah_Shaman
        "game:drops_745d0c1e", // Enemy_AncientConstruct_Heavy
        "game:drops_7bbf13b6", // Enemy_Lizardpeople_Heavy
        "game:drops_81b1f64f", // Enemy_Wildbeast_Spider
        "game:drops_83a1262c", // Enemy_Scavenger_Ranger
        "game:drops_89081234", // Enemy_Boss_FogDragon
        "game:drops_8c093496", // Enemy_Boss_Skeleton_GiantLizard
        "game:drops_9453a728", // Enemy_Scavenger_Melee01
        "game:drops_98775303", // Enemy_Boss_Vorgoth_Phase2
        "game:drops_a1b847e6", // Enemy_Fogger_InfestedBoar
        "game:drops_a5c93c43", // Enemy_Wildbeast_Spider
        "game:drops_aa7e9284", // Enemy_Vukah_Melee_Elite
        "game:drops_b99e5616", // Enemy_Skeleton_Heavy_Hero
        "game:drops_bdbf8243", // Enemy_Wildlife_Plant_Fog_Spitter_Elite_Blossom
        "game:drops_c1ab0724", // Enemy_Vukah_Shaman
        "game:drops_d29c5e01", // Enemy_Vukah_Ranger
        "game:drops_df0d43d3", // Enemy_Wildbeast_Scorpion
        "game:drops_e081fb5b", // Enemy_Wildbeast_Stinger
        "game:drops_e0b81a12", // Enemy_Scavenger_Heavy_Support_Tyrant
        "game:drops_e2232427", // Enemy_Lizardpeople_Skink_Spear_Shield
        "game:drops_eb78e69f", // Enemy_Boss_GiantLizard
        "game:drops_ec65ec2f", // Enemy_AncientConstruct_SpiderCritter
        "game:drops_f2f83980", // Enemy_Scavenger_DeepForest_Heavy
        "game:drops_fa4f3d61", // Enemy_Scavenger_Ranger
        "game:lootcontainer_enemy_ancientconstruct_critter", // Enemy_Skeleton_Mage
        "game:lootcontainer_enemy_corpse_drak_elite_01", // Enemy_Lizardpeople_Elite_Melee
        "game:lootcontainer_enemy_corpse_drak_mage_01", // Enemy_Lizardpeople_Mage
        "game:lootcontainer_enemy_corpse_drak_melee_01", // Enemy_Lizardpeople_Melee_Spear
        "game:lootcontainer_enemy_corpse_drak_ranger_01", // Enemy_Lizardpeople_Ranger
        "game:lootcontainer_enemy_corpse_fogger_depleted", // Enemy_Fogger_Black_Knight
        "game:lootcontainer_enemy_corpse_scavenger_01_a", // Enemy_Scavenger_Melee01
        "game:lootcontainer_enemy_corpse_vukah", // Enemy_Vukah_Melee
        "game:lootcontainer_enemy_fog_tentacle_solo", // Enemy_Fog_Tentacle_Solo
        "game:lootcontainer_enemy_fogger_banshee", // Enemy_Fogger_Banshee
        "game:lootcontainer_enemy_fogger_banshee_elite", // Enemy_Fogger_Banshee_Elite
        "game:lootcontainer_enemy_fogger_berserker", // Enemy_Fogger_Heavy_Berserker
        "game:lootcontainer_enemy_fogger_depleted", // Enemy_Fogger_Depleted
        "game:lootcontainer_enemy_fogger_depleted_armored", // Enemy_Fogger_Depleted
        "game:lootcontainer_enemy_fogger_heavy", // Enemy_Fogger_Heavy
        "game:lootcontainer_enemy_fogger_heavy_unarmored", // Enemy_Fogger_Heavy
        "game:lootcontainer_enemy_fogger_heavymage", // Enemy_Fogger_Mage_xx
        "game:lootcontainer_enemy_fogger_mushroom_fog_large", // Enemy_Fogger_Mushroom_Big
        "game:lootcontainer_enemy_fogger_ranger", // Enemy_Fogger_Ranger
        "game:lootcontainer_enemy_fogger_ranger_armored", // Enemy_Fogger_Ranger
        "game:lootcontainer_enemy_fogger_soldier_armored", // Enemy_Fogger_Black_Knight
        "game:lootcontainer_enemy_fogger_soldier_armored_helmet", // Enemy_Fogger_Black_Knight
        "game:lootcontainer_enemy_fogger_soldier_blackknight", // Enemy_Fogger_Black_Knight
        "game:lootcontainer_enemy_fogger_soldier_clothed", // Enemy_Fogger_Black_Knight
        "game:lootcontainer_enemy_fogger_soldier_elite_shield", // Enemy_Fogger_Black_Knight
        "game:lootcontainer_enemy_fogger_sporehead", // Enemy_Fogger_SporeHead_Mage
        "game:lootcontainer_enemy_ranger_elite_sentinel", // Enemy_Fogger_Ranger
        "game:lootcontainer_enemy_scavenger_heavy", // Enemy_Scavenger_HeavyMage_Acid
        "game:lootcontainer_enemy_skeleton_elite", // Enemy_Skeleton_Elite_Melee
        "game:lootcontainer_enemy_skeleton_elite_dungeon", // Enemy_Skeleton_Elite_Melee
        "game:lootcontainer_enemy_skeleton_elite_necromancer", // Enemy_Skeleton_FlyingSkull_Necromancer
        "game:lootcontainer_enemy_skeleton_elite_necromancer_dungeon", // Enemy_Skeleton_FlyingSkull_Necromancer
        "game:lootcontainer_enemy_skeleton_hound", // Enemy_Skeleton_Hound
        "game:lootcontainer_enemy_skeleton_mage_dungeon", // Enemy_Skeleton_Mage
        "game:lootcontainer_enemy_skeleton_melee", // Enemy_Skeleton_Melee
        "game:lootcontainer_enemy_skeleton_melee_dungeon", // Enemy_Skeleton_Melee
        "game:lootcontainer_enemy_skeleton_weakling_deprecated", // Enemy_Skeleton_Weakling
        "game:lootcontainer_enemy_spitter_plant", // Enemy_Wildlife_Plant_Spitter
        "game:lootcontainer_enemy_spitter_plant_fog", // Enemy_Wildlife_Plant_Fog_Spitter
        "game:lootcontainer_enemy_wildbeast_jelly_m", // Enemy_Fogger_Jelly
        "game:lootcontainer_enemy_wildbeast_jelly_xl", // Enemy_Fogger_Jelly
        "game:lootcontainer_enemy_wildbeast_mushroom_small", // Enemy_Fogger_Mushroom_Small
        "game:lootcontainer_enemy_wildlife_vulture_fog", // Enemy_Wildlife_Flying_Fog_FadeOut
        "game:lootpickup_material_critter_parts_suicide", // Enemy_Bug_Critter_Suicide
        "game:lootpickup_material_fur_patch_batloot_1_3", // Enemy_Bat
        "game:lootpickup_material_skeleton_hound_bones_dungeon", // Enemy_Skeleton_Hound
        "game:lootpickup_material_skeleton_weakling_bones_dungeon", // Enemy_Skeleton_Weakling
    ];
}
