namespace EmbervaleReforged;

internal static partial class GemEffects
{
    // English summaries of the build 1326332 gem behavior. Match both the
    // item and its program so a replacement cannot inherit the stock summary.
    public static string? Stock(uint item,Guid program) => item switch
    {
        63026718u when program==new Guid("04e5c47a-6e5f-47fd-9fc7-3da0bbe7b0f2")=>"Keep an enemy in your aim or block direction to mark it. Hits against the marked target deal extra fire damage. Continued targeting strengthens the mark up to three stacks.",
        100480458u when program==new Guid("a3bf7ff3-3edb-44aa-b66c-6c2ec3285bf8")=>"Hit while Elixir is active to gain health, mana and stamina regeneration. Further hits refresh the buff. Regeneration pauses briefly after the buff runs out.",
        173591857u when program==new Guid("e81a48da-5a9d-4b85-94c3-505f8d8e21a0")=>"Damage marks a target. If it dies, breaking its soul phial heals nearby allies within 5 m and counts as a kill for other effects.",
        312775854u when program==new Guid("6865cb46-7fa6-4871-a1fc-6af7d950df7c")=>"Hits temporarily remove the target’s Shroud damage resistance.",
        415736304u when program==new Guid("21c8734e-067e-4943-9f6f-8fed5505f254")=>"Backstabs poison the target, dealing poison damage over time.",
        591982940u when program==new Guid("33dbcd32-1c8c-413c-8747-34f42ee21d7a")=>"Attack while airborne to launch homing projectiles that deal piercing damage.",
        697993352u when program==new Guid("b199646f-31a1-495e-b3d1-d5fef2fcaab3")=>"Critical hits that deal cutting damage start a bleed. The target takes damage over time.",
        844759039u when program==new Guid("ec9a11bd-3813-4ca8-af2d-55132fd2af55")=>"Piercing hits puncture the target. While punctured, it takes extra piercing damage from any source.",
        960232612u when program==new Guid("5fcdf151-4a4a-4ab1-9c60-cc7f685cc3bd")=>"Land from a glide to cause a fire explosion and leave a burning trail. Your attacks briefly deal additional fire damage after landing.",
        1066469057u when program==new Guid("9a8149fe-8506-4061-bf40-f9d1798c4239")=>"Kills can drop health orbs. Picking one up temporarily boosts cutting damage and the chance of more health orbs.",
        1073007208u when program==new Guid("b6557bf7-051b-4be5-bed5-d6d43e9ed0e7")=>"Hits apply up to five marks. The target explodes on death or when the marks expire. More marks increase the explosion’s Shroud damage and radius.",
        1378756449u when program==new Guid("a268e37e-685d-4282-820f-10415312a2f5")=>"Sprinting briefly primes your attacks for bonus cutting damage. Dealing damage refreshes the effect.",
        1426570448u when program==new Guid("4694bf1e-feda-4064-9843-8880ac74e10f")=>"Kills can summon allied Hollow Damned. Up to two can remain active. They decay when away from combat.",
        1460033731u when program==new Guid("e9652fd8-2d7a-4ace-b913-eae47cf178b3")=>"Nighttime kills can drop Lunar Orbs. Collect one to recover health and mana and gain a temporary food buff for maximum health, mana, stamina and melee damage.",
        1634845335u when program==new Guid("a9ad7fcd-e2cc-43f7-9447-198a93ed4b56")=>"While Wet or Soaked, your hits make enemies Soaked. Hits against Soaked enemies can deal extra shock damage.",
        1786201577u when program==new Guid("c038864f-f8d6-4f71-b395-f0412f070ef7")=>"A kill with blunt damage can release up to four homing bone shards that also deal blunt damage.",
        2157770933u when program==new Guid("880dcc04-ab61-4122-8621-69331d6efd80")=>"Blocking a hit can prime your next attack for bonus blunt damage and stronger knockback. The follow-up must land within a short window.",
        2267960734u when program==new Guid("4694bf1e-feda-4064-9843-8880ac74e10f")=>"Kills can summon an allied Hollow Reaper. One can be active at a time, and it decays away from combat.",
        2418233534u when program==new Guid("555230ae-2532-4ed6-be23-51e9308f64b4")=>"Kills made shortly after using your weapon’s Special Ability restore Focus.",
        2622336202u when program==new Guid("b944bfeb-ba18-4c99-9d0d-79c7cabd1e08")=>"The gem marks a nearby enemy. If it dies, its orb replenishes whichever of health, mana or stamina is most depleted.",
        2671415350u when program==new Guid("4694bf1e-feda-4064-9843-8880ac74e10f")=>"Kills can summon allied Hollow Wretches. Up to four can remain active, and they decay away from combat.",
        2686813646u when program==new Guid("1f2c95a6-feaa-4ae2-8cb1-f8377913e5f6")=>"Kills drop an orb. Pick it up to gain temporary resistance to all damage.",
        2729865674u when program==new Guid("426fa6cd-5aec-43f4-993e-51198fc4d9a4")=>"Hit an enemy while it is blocking to deal extra stamina damage and increase knockback.",
        3203425312u when program==new Guid("5d4ad2e3-1eef-47fe-af7c-51a76abe7865")=>"Aim or block briefly to trade movement speed for physical and magical resistance. An attack or incoming hit ends the buff with an ice burst that slows enemies.",
        3663511234u when program==new Guid("a742438c-7493-4c2b-aaf6-12ead0a8c161")=>"Fire damage ignites the target for damage over time. After triggering, the effect has a cooldown.",
        3844758208u when program==new Guid("74549233-27d5-4f73-bcb3-5766cbb58209")=>"Hits mark enemies. Hitting a marked target sends lightning to other marked enemies. Each target has a cooldown before it can trigger lightning again.",
        3928711197u when program==new Guid("8611b73a-2b76-4745-bbbf-222f87cf0199")=>"A kill with a Sneak Attack or Merciless Attack can summon a companion skull.",
        4099513710u when program==new Guid("7118612b-f3aa-4b12-a057-866f33a14532")=>"With little Shroud time remaining, defeated enemies drop orbs that replenish your timer.",
        4128996534u when program==new Guid("914b5973-0858-4213-a622-4fec0a7b8d92")=>"After evading, your next hit deals extra cutting damage and restores stamina.",
        _=>null
    };
}
