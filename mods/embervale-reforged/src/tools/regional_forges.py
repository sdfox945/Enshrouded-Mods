"""Generate small no-save transaction templates from the verified native forge donors."""
from ascendant import identity
from celestium import dump

# Only the ShroudForge data is copied. TestTransform has CurrentTransform,
# StaticTransform and DoNotSave on both game builds. There is no player verb.
REGIONS = [
    (10,'3560a454-d9cf-4e6e-9883-4d66f3d8935e'),
    (15,'c5fa23cf-4648-4d8d-a212-d2d7c1232836'),
    (20,'4a0f7185-4b00-4f55-9938-3af14ae30fe9'),
    (30,'a195e16f-58d6-48c5-a538-c2dd76ba3c0e'),
    (35,'e0fc98c6-4911-45a7-b6c4-178007dfafd9'),
    (40,'28bff4d9-85c3-4bf9-8113-3ac9ef4acaa2'),
    (45,'93a1a857-0e37-4469-bc8c-71c92f0f3983'),
    (50,'6cef7530-dce7-47d0-8928-2cac889901c7')]


def build():
    templates=[]
    for cap, donor in REGIONS:
        for discount in (0,10,20,25,30,40):
            name=f"Reforged_Gem_{cap}_{discount}"
            templates.append(dict(name=name,guid=identity("template",name),
                base="TestTransform",copyComponents={"ShroudForge":donor},
                fields={"ShroudForge.craftingCostModifier":(100-discount)/100}))
    dump("content/regional-forges.json",dict(format=1,templates=dict(add=templates)))


if __name__=='__main__':
    build()
