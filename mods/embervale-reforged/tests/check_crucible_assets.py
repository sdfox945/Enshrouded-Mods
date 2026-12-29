"""Check the package, the native bundle, original identities and exact source parity."""
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZipFile
import hashlib
import json
import struct
import sys
from xml.etree import ElementTree

mod = Path(__file__).resolve().parents[1]
version = sys.argv[2] if len(sys.argv) > 2 else ElementTree.parse(
    mod / "src/EmbervaleReforged.csproj").findtext("PropertyGroup/Version")
stem = f"embervale-reforged-{version}"
root = Path(sys.argv[1]).resolve()
src = mod / "src"
native = "kiln/native/ember-crucible-native"
baseline = json.loads((mod / "tests/legacy/stations.json").read_text("utf8"))
manifest_checks = dict(id="embervale-reforged", version=version, side="both", clients="mod",
    entryAssembly="EmbervaleReforged.dll", apiVersion="0.2.79", authors=["Kelaren"],
    incompatible={"loot-overhaul": "*"})


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def verify_names(names):
    assert len(names) == len(set(n.casefold() for n in names))
    for name in names:
        parts = name.split("/")
        assert name and not any(p in ("", ".", "..") for p in parts)
        assert not any(char in name for char in (":", "\\"))


def gltf(blob):
    magic, version, size, length, label = struct.unpack_from("<4sIII4s", blob)
    assert (magic, version, size, label) == (b"glTF", 2, len(blob), b"JSON")
    return json.loads(blob[20:20 + length])


for line in (root / (stem + "-SHA256SUMS.txt")).read_text().splitlines():
    expected, relative = line.split("  ", 1)
    verify_names([relative])
    assert digest(root / relative) == expected

managed = root / (stem + ".kiln")
with ZipFile(managed) as package:
    names = package.namelist()
    verify_names(names)
    assert package.testzip() is None
    assert [n for n in names if n.endswith(".dll")] == ["EmbervaleReforged.dll"]
    assert not any("gallery-" in n or "orbit-paving" in n or n.lower().endswith((".py", ".cs", ".pdb")) or
                   "/cooked/" in n or "server-check" in n or "seed.json" in n or "loot-weights" in n for n in names)

    def get(path):
        return json.loads(package.read(path))

    manifest = get("kiln.mod.json")
    assert all(manifest.get(k) == v for k, v in manifest_checks.items()), manifest
    assert not any("embervale-loot-multipliers" in str(v) for v in manifest.values())
    assert package.read("LICENSE") == (mod.parents[1] / "LICENSE").read_bytes()
    defs = get("content/crucibles.json")
    templates = {a["name"]: a for a in defs["templates"]["add"]}
    items = {a["name"]: a for a in defs["items"]["add"]}
    assert len(templates) == 37 and len(items) == 11
    for original in baseline.values():
        old_template = original["templates"][0]
        old_item = original["items"][0]
        new_template = templates[old_template["name"]]
        new_item = items[old_item["name"]]
        assert new_template["guid"] == old_template["guid"]
        assert new_template["texts"] == old_template["texts"]
        assert new_item["guid"] == old_item["guid"]
        assert new_item["refs"]["equipment.placedEntity"] == old_template["guid"]
        for key, value in old_template["fields"].items():
            if key != "VfxComponentResource.vfx":
                assert new_template["fields"][key] == value, key
        for key, value in old_item["fields"].items():
            if value in ("True", "False"):
                value = value == "True"
            assert new_item["fields"][key] == value, key
    original_recipe = baseline["ember-crucible-1"]["recipes"][0]
    assert defs["recipes"]["add"] == [{k:v for k,v in original_recipe.items() if v is not None}]

    steps = get("assets/cook.json")["steps"]
    resources = [r for r in get("assets/assets.json")["entries"] if r["kind"] == "resource"]
    assert len(steps) == len({s["guid"] for s in steps}) == len(resources) == 48
    assert {s["guid"] for s in steps} == {r["guid"] for r in resources}
    for step in steps:
        path = step["name"] + ".glb"
        assert package.read(path) == (src / path).read_bytes()
        doc = gltf(package.read(path))
        assert set(step["materialMap"]) == {m["name"] for m in doc["materials"]}
        assert len(doc["materials"]) <= 12
    art = json.loads((mod/"tests/icon-sources.json").read_text())
    assert len(art)==11
    palettes={}
    for member in names:
        if member.endswith(".materials.json"):
            palettes.update(get(member)["materials"])
    import re
    moving=[t for t in templates.values() if t["name"].startswith("Orrery_")]
    declared=re.findall(r'new\("([0-9a-f-]{36})"\)',(src/"Orrery.cs").read_text())
    assert len(moving)==26 and set(declared)=={t["guid"] for t in moving}
    for t in moving:
        assert t["removeComponents"]==["SlotAttachment"] and t["base"]=="Visuals_Sword_03_noglow"
        assert t["fields"]["ModelResource.model"] in {s["guid"] for s in steps}
    for model in steps:
        for key in model["materialMap"].values():
            material=palettes[key]
            for texture in [material.get(f) for f in ("albedo","params","normal")]+[material.get("emissive",{}).get("map")]:
                if texture:
                    assert package.read(texture)==(src/texture).read_bytes()
    for t in range(1,12):
        name="ember-crucible" if t==5 else f"ember-crucible-{t}"
        still="celestium-still" if t==10 else f"still-{t}"
        model=next(s for s in steps if s["name"]=="models/"+still)
        station=items[("embervale-reforged." if t==11 else "loot-overhaul.")+name]
        assert station["refs"]["iconModel"]==station["refs"]["equipment.cursorModel"]==model["guid"]
        icon=package.read("assets/icons/"+name+".png")
        assert icon==(src/("assets/icons/"+name+".png")).read_bytes()
        assert struct.unpack_from(">II",icon,16)==(512,512) and icon[25]==6
        assert art[str(t)]["icon"]==hashlib.sha256(icon).hexdigest()
        assert art[str(t)]["model"]==digest(src/("models/"+still+".glb"))
        materials=sorted(n for n in names if n.endswith(".materials.json") or n.startswith("models/forge/"))
        if t!=11:
            materials=[n for n in materials if Path(n).name not in ("ascendant.materials.json","asc-bronze.png")]
        assert art[str(t)]["materials"]==hashlib.sha256(b"".join(package.read(n) for n in materials)).hexdigest()
        assert any(x.get("file")=="icons/"+name+".png" and x["guid"]==station["guid"]
                   for x in get("assets/assets.json")["entries"])
    import uuid
    def identity(kind,key):
        return str(uuid.uuid5(uuid.UUID("6f6d2a44-53c1-5c52-9d51-0a3c6e1f2b77"),f"embervale-reforged:{kind}:{key}"))
    item=items["embervale-reforged.ember-crucible-11"]
    prop=templates[item["name"]+".prop"]
    assert item["guid"]==identity("item","ember-crucible-11")
    assert prop["guid"]==item["refs"]["equipment.placedEntity"]==identity("template","ember-crucible-11.prop")
    assert prop["fields"]["VfxComponentResource.vfx"]==identity("vfx","ascendant-fire")
    assert prop["fields"]["ModelResource.model"]==next(s["guid"] for s in steps if s["name"]=="models/ember-crucible-11")
    assert prop["texts"]["*"]["verb"]=="Use Ember Crucible" and "XI" in item["displayName"]
    assert item["fields"]["equipment.placementAABBmax.y"]>=1.945
    authorities=get("content/regional-forges.json")["templates"]["add"]
    assert len({t["guid"] for t in authorities})==len(authorities)==48
    for t in authorities:
        assert t["base"]=="TestTransform" and set(t["copyComponents"])=={"ShroudForge"}
        assert t["guid"]==identity("template",t["name"])
        cap,discount=map(int,t["name"].split("_")[-2:])
        assert cap in (10,15,20,30,35,40,45,50) and discount in (0,10,20,25,30,40)
        assert t["fields"]=={"ShroudForge.craftingCostModifier":(100-discount)/100}
    assert get("blocks/ember-crucible.json").keys() == {"format", "vfx"}

with ZipFile(root / (stem + "-windows-x64.zip")) as bundle:
    names = bundle.namelist()
    verify_names(names)
    assert bundle.testzip() is None
    assert set(names) == {f"kiln/mods/{managed.name}", *(f"{native}/{name}" for name in
                       ("ember-crucible-native.dll", "native.json", "LICENSE"))}
    # Extract only verified members into an independently owned test directory and compare bytes.
    with TemporaryDirectory(prefix="verify-wrapper-", dir=root.parent) as stage:
        tmp = Path(stage)
        bundle.extractall(tmp)
        assert digest(tmp / "kiln/mods" / managed.name) == digest(managed)
        for path in (tmp / native).iterdir():
            assert digest(path) == digest(root / native / path.name)
        dll = tmp / native / "ember-crucible-native.dll"
        assert b"ember_crucible_v4_enhance" in dll.read_bytes()
        assert digest(dll) == digest(root / native / dll.name)
        n = json.loads((tmp / native / "native.json").read_text())
        assert n["id"] == "ember-crucible-native" and n["version"] == "0.4.0" and n["side"] == "both"
        assert n["dlls"] == [dll.name]
print(f"PASS manifest, 10 original item and template IDs, Blacksmith recipe, Ascendant, regional forge helpers, 48 model assets, extraction and native 0.4.0. SHA-256 {digest(managed)}")
