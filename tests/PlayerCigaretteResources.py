import argparse
import json
import sys
from pathlib import Path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--game", type=Path, required=True)
    parser.add_argument("--unitypy-path", type=Path, required=True)
    args = parser.parse_args()
    sys.path.insert(0, str(args.unitypy_path.resolve(strict=True)))
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    assets = args.game.resolve(strict=True) / "EtG_Data/StreamingAssets/Assets"
    environment = UnityPy.load(*(str(assets / name) for name in
                                 ("brave_resources_001", "shared_auto_001", "shared_auto_002")))
    database = next(reader for reader in environment.objects if reader.path_id == 6081573529375381590)

    def reference(reader, value):
        return PPtr(**value, assetsfile=reader.assets_file).deref()

    def components(reader):
        result = {}
        for entry in reader.read().m_Component:
            target = entry.component.deref()
            kind = target.type.name
            if kind == "MonoBehaviour":
                kind = target.read().m_Script.read().m_ClassName
            result[kind] = target
        return result

    item_reader = reference(database, database.read_typetree()["Objects"][203])
    item = item_reader.read_typetree()
    root = reference(item_reader, item["objectToSpawn"])
    root_components = components(root)
    cigarette = root_components["CigaretteItem"].read_typetree()
    smoke = reference(root_components["CigaretteItem"], cigarette["smokeSystem"])
    smoke_components = components(smoke)
    particle = smoke_components["ParticleSystem"].read_typetree()
    renderer = smoke_components["ParticleSystemRenderer"].read_typetree()
    killer = smoke_components["ParticleKiller"].read_typetree()
    sprite = root_components["tk2dSprite"].read_typetree()
    animator = root_components["tk2dSpriteAnimator"].read_typetree()
    library = reference(root_components["tk2dSpriteAnimator"], animator["library"]).read_typetree()
    clip = library["clips"][animator["defaultClipId"]]
    collection_reader = reference(root_components["tk2dSprite"], sprite["collection"])
    collection = collection_reader.read_typetree()
    definitions = [collection["spriteDefinitions"][frame["spriteId"]] for frame in clip["frames"]]
    texture_bindings = []
    for material_index in sorted({definition["materialId"] for definition in definitions}):
        root_material = reference(collection_reader, collection["materials"][material_index])
        texture_properties = root_material.read_typetree()["m_SavedProperties"]["m_TexEnvs"]
        texture_bindings.append({"materialIndex": material_index,
                                 "mainTexture": next(value for key, value in texture_properties if key == "_MainTex")})
    material_reader = reference(smoke_components["ParticleSystemRenderer"], renderer["m_Materials"][0])
    material = material_reader.read_typetree()
    shader = reference(material_reader, material["m_Shader"]).read_typetree()
    checks = {
        "actual203": item["PickupObjectId"] == 203 and bool(item["IsCigarettes"]),
        "actualRoot": root.read().m_Name == "Cigarette",
        "actualDetachedSmokeReference": smoke.read().m_Name == "CigSmokeTrail",
        "rootNoAuthoredDebris": "DebrisObject" not in root_components,
        "groundDoesNotDestroyRoot": not cigarette["DestroyOnGrounded"],
        "noAirOrSpark": not cigarette["inAirVFX"]["m_PathID"] and not cigarette["sparkVFX"]["m_PathID"],
        "independentSmoke": bool(killer["deparent"]) and bool(killer["parentPosition"]),
        "noFiveSecondRetirement": not killer["destroyAfterTimer"] and not killer["destroyAfterStartLifetime"],
        "nativeTailRetirement": bool(killer["destroyOnNoParticlesRemaining"]),
        "actualClip": clip["name"] == "cig_loosey_fling" and
                      [frame["spriteId"] for frame in clip["frames"]] == [496, 497, 494, 495],
        "actualShader": shader.get("m_ParsedForm", {}).get("m_Name") == "Sprites/Default",
        "noTextureAnimation": not particle["UVModule"]["enabled"],
        "scalarBillboardParticles": not particle["InitialModule"]["size3D"] and
                                    not particle["InitialModule"]["rotation3D"] and renderer["m_RenderMode"] == 0,
        "actualMaxParticles": particle["InitialModule"]["maxNumParticles"] == 1000,
        "rootFramesHaveNoCollider": all(definition["colliderType"] == 1 for definition in definitions),
        "rootHasNoMaterialOverride": sprite["OverrideMaterialMode"] == 0,
    }
    print(json.dumps({"readOnly": True, "nativeExecution": False, "unityPy": UnityPy.__version__,
                      "rootComponents": list(root_components), "smokeComponents": list(smoke_components),
                      "itemPathId": item_reader.path_id, "rootPathId": root.path_id,
                      "smokePathId": smoke.path_id, "particlePathId": smoke_components["ParticleSystem"].path_id,
                      "clip": clip["name"], "maxParticles": particle["InitialModule"]["maxNumParticles"],
                      "rootTextureBindings": texture_bindings,
                      "simulationSpace": particle.get("moveWithTransform"),
                      "rendererMode": renderer.get("m_RenderMode"),
                      "checks": checks}, ensure_ascii=False, indent=2))
    if not all(checks.values()):
        raise SystemExit("Cigarette resource binding failed.")


if __name__ == "__main__":
    main()
