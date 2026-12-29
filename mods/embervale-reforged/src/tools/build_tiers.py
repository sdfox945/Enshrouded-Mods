"""Regenerate the Tier I–IX meshes and materials with Python and NumPy."""
from crucible_surfaces import surface
import json
import make_crucible_model as mesh

root = mesh.ROOT
def build():
    material_path = root / "blocks/tiers.materials.json"
    materials = json.loads(material_path.read_text(encoding="utf8"))["materials"]
    for finish_index,(key,color,metal,rough) in enumerate([("stone","#474348",0,.92),("bronze","#bd8649",.72,.40),
        ("silver","#d5dfef",.85,.27),("bright","#586677",.80,.38),("burnished","#995837",.83,.35),
        ("gold","#eab456",.89,.30),("sky","#4694b8",.72,.26)]):
        rgb=tuple(int(color[i:i+2],16) for i in (1,3,5))
        materials["models_ember-crucible."+key]=surface(key,rgb,metal,rough,512,230+finish_index)
    for key,color,power in [("chalk","#dbc3a7",.072),("pewter","#e8dccc",.10),
                            ("redInlay","#ff9062",.12),("brassInlay","#ffbd66",.12),
                            ("moon","#b1dfff",.15),("goldInlay","#ffd377",.15)]:
        materials["models_ember-crucible."+key]=dict(kind="metal",tint=color,metallic=.76,roughness=.35,
            emissive=dict(color=color,strength=power,exposure=.75))
    materials["models_ember-crucible.obsidian"]=dict(kind="opaque",tint="#171326",roughness=.29)
    for key,color,power in [("ice","#48efd9",1.02),("deep","#224ac9",.67),("skyfire","#388cff",1.08),
                            ("star","#b4f5ff",1.22),("frost","#82c6ff",.94),
                            ("lagoon","#057d75",.65),("sun","#fff1ae",1.12)]:
        materials["models_ember-crucible."+key]=dict(kind="emissive",tint=color,roughness=.26,
            emissive=dict(color=color,strength=power,exposure=.75))

    material_path.write_text(json.dumps({"format": 1, "materials": materials}, indent=2) + "\n", encoding="utf8")

    import celestium
    celestium.mats.update(materials)
    celestium.build()
    from workshop import generate
    generate()
    from ascendant import build_ascendant
    build_ascendant()
    from regional_forges import build as build_profiles
    build_profiles()


if __name__ == "__main__":
    build()
