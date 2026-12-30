"""Derive an eligibility index from the matching local Kiln catalog and KFC data."""

import argparse
import collections
import json
import re
import sys
from pathlib import Path

HOSTILES = {"Fogger", "Scavenger", "Vukah", "WildBeast", "Skeleton", "Cyclops", "Drak", "Ancients"}
UNSAFE_FORM = re.compile(
    r"vorgothorgan|phasechange|prefight|illusion|killorgans|"
    r"weak.?spot|subenemy|dummy|cutscene|start_?cave|tutorial|"
    r"automatedtest|(?:^|_)test|_wip|deprecated|_target$",
    re.I,
)
AUTHORED_CONTEXT = re.compile(r"summon|quest|knowledgetrigger|bonepile|_tamed|_neutral|"
                              r"spawncalcified|afterdeath|spawntube|(?:boss)?add(?:_|$)|_old(?:_|$)|_sleep$", re.I)
SUMMON_ROLE = re.compile(r"_summon_|afterdeath|bossadd|heavyadd", re.I)
UNSAFE_SOURCE = re.compile(r"phase.?change|prefight|weak.?spot|cutscene|test|debug|dummy|training|start.?cave", re.I)
QUEST_OR_REINFORCEMENT = re.compile(r"knowledgetrigger|quest|bonepile|spawntube|_sleep", re.I)
DUNGEON = re.compile(r"dungeon|hollow.?hall|cryptkeeper", re.I)
ELITE = re.compile(r"elite|miniboss|midboss", re.I)
REQUIRED = {"Actor", "Enemy01BehaviorState", "EnemyScaling", "Level",
            "Health", "NetworkHealth", "NetworkLevel", "CombatFlags"}
CANDIDATE = {"Actor", "Animal", "AnimalSaved", "Enemy01BehaviorState", "ActiveNpcState",
             "NetworkEnemy", "EnemyScaling"}
EMPTY = "00000000-0000-0000-0000-000000000000"
# These verified child bodies require an incarnation-safe live owner at runtime.
OWNED_COMBATANTS = {
    "4d5bb54a-8303-41fd-916a-a3b9c7d6c7cf": "f13f864d-864f-4ae2-9521-ff9f2a922e58",
    "e744eb9b-6136-43a7-9687-f5085424abaa": "f13f864d-864f-4ae2-9521-ff9f2a922e58",
    "812221cc-77ee-4075-a990-1e20388fff26": "6291f50e-44c7-44de-9544-c135374dc9c1",
}
FRIENDLY = {"Player", "PlayerAlly", "AutomatedPlayer"}
PASSIVE = {"Wildlife", "FarmAnimal"}
# This unplaced legacy body shares the active Dune Armadillo's retaliation
# assets. The current authored armadillo is passive even when it retaliates.
AMBIGUOUS_WILDLIFE = {"Enemy_Wildbeast_SandDigger_OLD_hook"}


def authored_root(name):
    return (name.lower().startswith(("spawnpoint_", "spawnpoints_")) or name == "GroupSpawner") and not UNSAFE_SOURCE.search(name)


def classify(name, data, combat_arsenals, sources, is_child, controller, owned=False):
    faction = data.get("Faction", {}).get("faction")
    behavior = data.get("Enemy01BehaviorState", {})
    arsen = data.get("EnemyArsenalReference", {}).get("arsenal")
    boss = "Boss" in data or "BossHealthBar" in data
    has_combat = "Combat" in behavior.get("enabledFeatures", ()) and arsen in combat_arsenals
    native_level = data.get("Level", {}).get("dataStorage", [])
    if (faction in PASSIVE or {"Animal", "AnimalSaved", "IsTame"} & data.keys()
            or data.get("UnitTransformer", {}).get("mode") == "Wildlife"):
        return "Passive", "native wildlife or domestic animal identity"
    if faction in FRIENDLY or "ActiveNpcState" in data:
        return "Friendly", "player, allied or survivor identity"
    if controller or is_child and not sources:
        return "Noncombat", "catalogued controller or linked child"
    if "Enemy01BehaviorState" not in data:
        return "Noncombat", "no independent enemy AI"
    # HitOthers is a broad collision faction. Only authored, actively targeting
    # enemy bodies qualify through it, such as the wild ranged spitter plants.
    targeting_hazard = (faction == "HitOthers" and sources and has_combat
                        and {"Aggro", "SelectedTargets", "CombatTargetActor"} <= data.keys()
                        and behavior.get("aggroSetup", {}).get("viewRange", 0) > 0)
    if faction not in HOSTILES and not targeting_hazard:
        return ("Unresolved", "enemy AI without a recognized hostile faction") if has_combat else (
            "Noncombat", "no verified hostile combat role")
    if UNSAFE_FORM.search(name) or data.get("CombatFlags", {}).get("propagateHits"):
        return "Unsupported", "weak point, progression adapter, protected tutorial, or development actor"
    if not has_combat:
        return "Noncombat", "native Combat disabled or no executable attack arsenal"
    if not REQUIRED <= data.keys() or "DoNotSave" not in data or len(native_level) < 2 or not 0 < native_level[0] <= native_level[1]:
        return "Unsupported", "no verified independent transient health and level state"
    if boss and "Boss" not in data and not sources:
        return "Unresolved", "boss bar without a native Boss component or authored combat placement"
    if name in AMBIGUOUS_WILDLIFE and not owned and not sources:
        return "Unresolved", "legacy armadillo body has no verified naturally hostile placement"
    rank_name = re.split(r"_summon_", name, maxsplit=1, flags=re.I)[0] if owned else name
    rank = "Boss" if boss else "Elite" if ELITE.search(rank_name) else "Ordinary"
    return rank, "native independent hostile combatant"


def sequence_children(sequence):
    return {
        event["value"]["templateReference"]
        for part in sequence.get("subSequences", ())
        for event in part["events"]
        if event and event.get("$type") == "keen::actor::SpawnEntityEvent"
    } - {EMPTY}


def direct_combat_summons(candidates, normal_hosts, arsenal_rows, sequence, projectile_outputs):
    # Only explicit SpawnEntityEvent template edges in a stock attack sequence
    # establish a new owner relationship. Other GUID references are not edges.
    attack_sequences = {
        row["guid"]: {attack["description"].get("actionSequence", EMPTY) for attack in row["attacks"]} - {EMPTY}
        for row in arsenal_rows
    }
    spawned = {}
    owners = collections.defaultdict(set)
    for owner in normal_hosts:
        data = candidates[owner][1]
        faction = data.get("Faction", {}).get("faction")
        arsenal = data.get("EnemyArsenalReference", {}).get("arsenal")
        # After-death actor sequences are still native hostile ownership.
        death = data.get("Enemy01BehaviorState", {}).get("deathSetup", {})
        death_sequences = {v for k, v in death.items() if "sequence" in k.lower() and isinstance(v, str)} - {EMPTY}
        for attack in attack_sequences.get(arsenal, set()) | death_sequences:
            if attack not in spawned:
                direct = sequence_children(sequence(attack))
                spawned[attack] = direct | set().union(*(projectile_outputs.get(child, set()) for child in direct))
            for child in spawned[attack]:
                if child == owner or child not in candidates:
                    continue
                _, child_data = candidates[child]
                if child_data.get("Faction", {}).get("faction") == faction:
                    owners[child].add(owner)
    return owners


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", type=Path, required=True)
    parser.add_argument("--catalog", type=Path, required=True)
    parser.add_argument("--kiln-kfc-tools", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--audit", type=Path, help="Optional private JSON audit with outcomes and reasons.")
    args = parser.parse_args()

    sys.path.insert(0, str(args.kiln_kfc_tools))
    from kfc.archive import Kfc, ResourceKey
    from kfc.blob import Decoder
    from kfc.refl import TypeDb, extract

    catalog = json.loads(args.catalog.read_text(encoding="utf-8-sig"))
    game = catalog["game"]
    if game["svn"] != "1326332":
        parser.error("Review the eligibility rules against the new game data before regenerating.")
    types = TypeDb(extract(args.game / "enshrouded.exe"))
    if game["exeSha256"].lower() != types.dump["exe_sha256"].lower():
        parser.error("The Launcher catalog and client executable must have the same digest.")
    archive = Kfc.unpatched(args.game) or Kfc(args.game)
    if archive.version.rstrip("\0") != game["kfcVersion"]:
        parser.error("The Launcher catalog must match the local KFC revision.")
    decoder = Decoder(types, max_array=1 << 20)
    resource_type = types.get("keen::ecs::TemplateResource")["hash"]
    arsenal_type = types.get("keen::enemy::EnemyArsenalRegistryResource")["hash"]
    arsenal_key, = archive.resources_of_type(arsenal_type)
    arsenal_rows = decoder.decode(arsenal_type, archive.read(arsenal_key))["arsenals"]
    combat_arsenals = {
        row["guid"] for row in arsenal_rows
        if any(attack["description"].get("actionSequence", EMPTY) != EMPTY for attack in row["attacks"])
    }

    def components(row):
        key = ResourceKey(row["guid"], resource_type, 0)
        if not archive.has(key):
            return None
        value = decoder.decode(resource_type, archive.read(key))
        return {p["$type"].rsplit("::", 1)[-1]: p["value"] for p in value["components"] if p and p.get("$type")}

    candidates = {}
    child_parents = collections.defaultdict(set)
    direct_spawns = collections.defaultdict(dict)
    triggered = collections.defaultdict(dict)
    projectile_outputs = {}
    formations = {}
    sequence_type = types.get("keen::actor::ActorSequenceResource")["hash"]

    def sequence(guid):
        key = ResourceKey(guid, sequence_type, 0)
        return decoder.decode(sequence_type, archive.read(key)) if archive.has(key) else {}

    for row in catalog["sections"]["templates"]:
        tags = set(row.get("components", ()))
        if not tags.intersection(CANDIDATE | {"SubEntities", "RandomSpawner", "SimpleTrapActor", "ImpactConfiguration"}):
            continue
        data = components(row)
        if data is None:
            continue
        guid = row["guid"]
        trap = data.get("SimpleTrapActor")
        if trap and "Enemy01BehaviorState" not in data and trap.get("triggerOnHit"):
            action = trap.get("onTriggerEnter", {}).get("sequence", EMPTY)
            for child in sequence_children(sequence(action)):
                triggered[child][guid] = row["name"]
        # A native spawn-only impact accepts one template parameter. Follow
        # this known program only, never arbitrary projectile template refs.
        if "Projectile" in data and data.get("Impact", {}).get("program") == "24198a96-eb6b-4f69-a2e7-94c02d6842f4":
            simple = data.get("ImpactConfiguration", {}).get("configValues", {}).get("simple", ())
            refs = {item["value"].get("value") for item in simple if item
                    and item.get("$type") == "keen::impact::TemplateImpactConfig"
                    and item.get("value", {}).get("configGuid") == "6f531c86-b497-4dd6-b8c0-19ae368ee786"}
            projectile_outputs[guid] = {ref for ref in refs if isinstance(ref, str) and ref != EMPTY}
        if "RandomSpawner" in data:
            spawner = data["RandomSpawner"]
            children = {
                child for entry in spawner["spawnEntries"] for child in entry["entityTemplates"] if child != EMPTY
            }
            if authored_root(row["name"]) and "DoNotSave" in data:
                for child in children:
                    direct_spawns[child][guid] = row["name"]
                if spawner["spawnAsUnitGroup"] and children:
                    formations[guid] = children
        for part in data.get("SubEntities", {}).get("subEntities", ()):
            child_parents[part.get("templateRef")].add(guid)
        if tags.intersection(CANDIDATE):
            candidates[guid] = (row["name"], data)

    # Native guard-parent child objects are formation context only. They are
    # never independent targets. Authored unit spawners are qualified below.
    controllers = {
        child for child, parents in child_parents.items()
        if child in candidates and candidates[child][0].lower().endswith("_guard_parent")
        and candidates[child][1].get("Faction", {}).get("faction") in HOSTILES
        and "DoNotSave" in candidates[child][1]
        and any(parent in candidates and candidates[parent][1].get("Faction", {}).get("faction") in HOSTILES
                for parent in parents)
    }

    normal_hosts = {
        guid for guid, (name, data) in candidates.items()
        if classify(name, data, combat_arsenals, direct_spawns[guid] | triggered[guid], guid in child_parents, guid in controllers)[0]
        in {"Ordinary", "Elite", "Boss"}
    }
    owners = direct_combat_summons(candidates, normal_hosts, arsenal_rows, sequence, projectile_outputs)
    for child, owner in OWNED_COMBATANTS.items():
        if owner not in normal_hosts:
            parser.error(f"Recheck the verified native owner {owner} for {child}.")
        owners[child].add(owner)

    counts = collections.Counter()
    excluded = collections.Counter()
    enemies = {}
    other = []
    audit = []
    for guid, (name, data) in candidates.items():
        faction = data.get("Faction", {}).get("faction")
        sources = direct_spawns[guid] | triggered[guid]
        dungeon = bool(DUNGEON.search(name) or sources and all(DUNGEON.search(source) for source in sources.values()))
        outcome, reason = classify(name, data, combat_arsenals, sources,
                                   guid in child_parents, guid in controllers, guid in owners)
        audit.append(dict(id=guid, name=name, faction=faction, outcome=outcome, reason=reason, dungeon=dungeon,
                          enemyAi="Enemy01BehaviorState" in data, authoredSources=sorted(sources.values()),
                          triggerSources=sorted(triggered[guid].values()),
                          hostileOwners=sorted(candidates[owner][0] for owner in owners.get(guid, ()))))
        if outcome in {"Ordinary", "Elite", "Boss"}:
            counts[(faction, outcome, dungeon)] += 1
            enemies[guid] = f"{guid}\t{faction}\t{outcome}\t{int(dungeon)}\t{int('EnemyPhases' in data)}"
        else:
            excluded[(outcome, reason)] += 1
            other.append(f"X\t{guid}\t{outcome}\t{reason}")

    controllers.update(guid for guid, children in formations.items() if children <= enemies.keys())
    relationships = [f"G\t{guid}" for guid in controllers]
    relationships.extend(f"O\t{child}\t{owner}" for child, sources in owners.items() if child in enemies
                         for owner in sources if owner in normal_hosts)
    relationships.extend(f"H\t{child}" for child in enemies if SUMMON_ROLE.search(candidates[child][0]) and
                         not direct_spawns[child] and not triggered[child])
    relationships.extend(f"T\t{source}\t{child}" for child in enemies for source in triggered[child])
    relationships.extend(f"L\t{source}\t{child}" for child in enemies for source in child_parents[child])
    for child in enemies:
        special_child = AUTHORED_CONTEXT.search(candidates[child][0])
        for guid, name in direct_spawns[child].items():
            # S pairs retain the existing explicit review of lore and
            # reinforcement contexts. P pairs prove provenance only.
            kind = "S" if special_child and QUEST_OR_REINFORCEMENT.search(name) else "P"
            relationships.append(f"{kind}\t{guid}\t{child}\t{int(bool(DUNGEON.search(name)))}")

    args.output.write_text(
        f"# Hotfix #9 KFC data {game['svn']}. GUID, native faction, rank, dungeon, phase component.\n"
        + "# G: guard controller. O: hostile owner. P: stock spawn pair. S: reviewed encounter pair. X: exclusion.\n"
        + "\n".join(sorted(enemies.values()) + sorted(relationships) + sorted(other)) + "\n",
        encoding="utf-8", newline="\n")
    if args.audit:
        args.audit.write_text(json.dumps(sorted(audit, key=lambda entry: entry["name"]), indent=2) + "\n", encoding="utf-8")
    ai_count = sum(entry["enemyAi"] for entry in audit)
    print(f"{len(candidates)} candidate definitions inspected ({ai_count} enemy AI), {len(enemies)} indexed.")
    for key, count in sorted(counts.items()):
        print(*key, count)
    for key, count in sorted(excluded.items()):
        print("Excluded", count, *key)


if __name__ == "__main__":
    main()
