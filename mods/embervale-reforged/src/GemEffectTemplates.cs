namespace EmbervaleReforged;

internal static partial class GemEffects
{
    // Tokens refer to native localization/statistic IDs verified against the ItemInfo data.
    private static string? Template(uint item) => item switch
    {
        63026718u => "Keep aiming at or blocking toward an enemy to mark it. Hits add {176006952} fire damage at one stack, scaled to {2490680837} at two and {3477297884} at three.",
        2157770933u => "Blocking a hit has a {4215279162} chance to give your next attack {2639998482} extra blunt damage and stronger knockback. Land it within a few seconds.",
        3928711197u => "A kill with a Sneak Attack or Merciless Attack has a {3117278103} chance to summon a level {1670435875} companion skull.",
        1786201577u => "Blunt damage kills have a {3117278103} chance to release homing bone shards that deal {1772124578} blunt damage. Up to four can spawn.",
        2729865674u => "Attacking a blocking enemy deals {3550824552} extra stamina damage and increases knockback.",
        697993352u => "Critical hits with cutting damage cause bleeding for {2609639373:t}, dealing {72796386} cutting damage per second.",
        1378756449u => "After sprinting briefly, attacks gain {1063450392} cutting damage for {164611558:t}. Dealing damage refreshes the effect.",
        1460033731u => "Nighttime kills have a {3117278103} chance to drop a Lunar Orb. Picking one up restores {3930573097} health and {2471974202} mana and grants a food buff for {164611558:t}.",
        100480458u => "Hit while Elixir is active to gain {1028242286} health, {2857006190} mana and {3627626609} stamina regeneration for {164611558:t}. Further hits refresh it. Regeneration pauses for {2609639373:t} when it ends.",
        2418233534u => "After using your weapon’s Special Ability, kills within {164611558:t} restore {2442553154} Focus.",
        1073007208u => "Hits apply up to five marks. When they expire or the target dies, they explode for {2585344374} base Shroud damage. More stacks increase damage and radius.",
        591982940u => "Attack while airborne to launch homing projectiles that deal {783911534} piercing damage.",
        1634845335u => "While Wet or Soaked, your hits make enemies Soaked for {2609639373:t}. Hitting a Soaked enemy has a {3216647939} chance to deal {1123228246} extra shock damage.",
        415736304u => "Backstabs poison the target for {3393431252:t}, dealing {516716530} poison damage per second.",
        960232612u => "Land from a glide to cause an explosion for {1150710914} fire damage and leave a burning trail. Attacks gain {3831074513} fire damage for {164611558:t}.",
        3203425312u => "Aim or block briefly for {3889960709} physical and {1963764541} magical armor at the cost of movement speed. An attack or incoming hit ends the buff with an ice burst for {3125797477} damage that slows enemies.",
        1426570448u => "Kills have a {3117278103} chance to summon a level {1783032156} allied Hollow Damned. Up to two can stay active, and they decay away from combat.",
        3663511234u => "Fire damage ignites the target for {2609639373:t}, dealing {2761991475} fire damage per second. The effect has a {1262017188:t} cooldown.",
        2686813646u => "Kills drop orbs that grant resistance to all damage for {164611558:t} when picked up.",
        4099513710u => "When less than {317193095:t} remains on your Shroud timer, kills drop orbs that restore {1125830499:t}.",
        2622336202u => "A nearby enemy is marked for {2609639373:t}. If it dies, its orb restores whichever of health, mana or stamina is most depleted.",
        844759039u => "Piercing hits puncture enemies for {2609639373:t}. Punctured enemies take {3229099151} extra piercing damage from any source.",
        173591857u => "Damage marks enemies for {2609639373:t}. When a marked enemy dies, breaking its soul phial restores {4085987468} health to nearby allies within 5 m and counts as a kill for other effects.",
        1066469057u => "Kills can drop health orbs. Picking one up increases the chance of more orbs and adds {1063450392} cutting damage for {164611558:t}.",
        2267960734u => "Kills have a {3117278103} chance to summon a level {1783032156} allied Hollow Reaper. One can stay active, and it decays away from combat.",
        2671415350u => "Kills have a {3117278103} chance to summon a level {382595869} allied Hollow Wretch. Up to four can stay active, and they decay away from combat.",
        4128996534u => "After evading, your next hit deals {1063450392} extra cutting damage and restores {555773910} stamina.",
        312775854u => "Hits remove the target’s Shroud damage resistance for {2609639373:t}.",
        3844758208u => "Hits mark enemies. Hitting a marked target chains lightning to other marked enemies for {4052684211} damage. Each target has a cooldown before it can trigger lightning again.",
        _=>null
    };
}
