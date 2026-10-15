#!/usr/bin/env python3
"""Bounded, read-only resource-only test for Bashellisk SideWave (issue #33).

This script asserts *only* the authored asset facts behind projectile_id
PRJ-BOSS-BASHELLISK-SIDE-WAVE (issue 33). It loads exactly the three admitted
Unity assets, first confirms each input identity by byte length and SHA256, then
parses the Bashellisk prefab, its AIBulletBank entry "bigBullet" and the shared
10x10 enemy projectile it points at, and the single target attack behavior
"BashelliskSideWave1" (NickName "Snake Body Bullets").

Scope is deliberately narrow:

* read-only (-B); writes no assets, reports, __pycache__ or temp files
* no subprocesses, no game launch, no whole-game scan, no generic framework
* success prints a stdout JSON object with status PASS_RESOURCE_ONLY and marks
  native/performance as not_run with issueClosureEligible false
* on any identity or assertion failure it prints a diagnosable message to
  stderr and exits non-zero

A pass here means the resources match; it is NOT a native or performance pass.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

import UnityPy
from UnityPy.classes.PPtr import PPtr

PROJECTILE_ID = "PRJ-BOSS-BASHELLISK-SIDE-WAVE"
ISSUE_ID = 33

# Exact admitted input identities (relative to the game root).
RESOURCES = (
    {
        "role": "enemies_base_001",
        "rel": "EtG_Data/StreamingAssets/Assets/enemies_base_001",
        "bytes": 16520729,
        "sha256": "87f8752dd7cb5a667b4dde8a81ea03c305b53152d93146c66a1eae3cccd926a1",
    },
    {
        "role": "shared_auto_001",
        "rel": "EtG_Data/StreamingAssets/Assets/shared_auto_001",
        "bytes": 23204686,
        "sha256": "b1cd6447a5e9104448d38700abef91817bf875d95f8b94ae3adbdf1239c716fc",
    },
    {
        "role": "globalgamemanagers.assets",
        "rel": "EtG_Data/globalgamemanagers.assets",
        "bytes": 2645820,
        "sha256": "d781e9b557d82704fe13622d5bd7cbba2643cf3888fa7fd17cce2ba543cdbe45",
    },
)

# Admitted authored facts (positive assertions only).
BASHELLISK_ROOT_CAB = "CAB-42ab63df5f6567654c12f066d52a9200"
BASHELLISK_ROOT_PATH_ID = 5461524486048553201
ENEMY_GUID = "da797878d215453abba824ff902e21b4"
AI_BULLET_BANK_PATH_ID = 977881008513130560
BIG_BULLET_INDEX = 4
BIG_BULLET_NAME = "bigBullet"
BIG_BULLET_OBJECT = {"m_FileID": 1, "m_PathID": -4170410499684012560}

SHARED_CAB = "CAB-c08bb01b886a371577487435434d15c0"
PROJECTILE_GO_NAME = "10x10_enemy_projectile_dark"
PROJECTILE_GO_PATH_ID = -4170410499684012560
PROJECTILE_COMPONENT_PATH_ID = 6624948528199472297
PROJECTILE_BASE_DATA = {"damage": 0.5, "speed": 7.0, "range": 1000.0, "force": 10.0}
RIGIDBODY_PATH_ID = -338979612808674032
SPRITE_GO_PATH_ID = -4068117500407099140
SPRITE_TK2D_PATH_ID = -6670635290173769039
SPRITE_COLLECTION_PATH_ID = -8294214647586793494
SPRITE_COLLECTION_NAME = "EnemyProjectile_Collection"
SPRITE_ID = 433
SPRITE_DEF_NAME = "10x10_projectile_dark_001"
SPRITE_DEF_MATERIAL_ID = 4

TARGET_SCRIPT_TYPE_NAME = "BashelliskSideWave1"
TARGET_NICK_NAME = "Snake Body Bullets"
TARGET_BEHAVIOR_TYPE = "BashelliskShootBehavior"
TARGET_SEGMENT_ORDER = "Sequence"
TARGET_SEGMENT_PERCENTAGE = 1.0
TARGET_SEGMENT_DELAY_TOLERANCE = (0.04, 0.06)
TARGET_STOP_DURING = True
TARGET_WAIT_FOR_ALL_SEGMENTS_FREE = True


class ResourceCheckError(Exception):
    """Raised when an admitted input identity or authored fact does not match."""


def sha256_file(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1 << 20), b""):
            digest.update(chunk)
    return digest.hexdigest()


def default_game_root():
    """multiplayer_mod's parent directory, derived from this file's location."""
    return Path(__file__).resolve().parents[3]


def verify_identity(game_root):
    """Confirm every admitted input's exact path, byte length and SHA256 first."""
    evidence = []
    for resource in RESOURCES:
        path = (game_root / resource["rel"]).resolve()
        if not path.is_file():
            raise ResourceCheckError("Missing admitted resource: %s" % path)
        size = path.stat().st_size
        if size != resource["bytes"]:
            raise ResourceCheckError(
                "Byte length mismatch for %s: got %d, expected %d"
                % (path, size, resource["bytes"]))
        digest = sha256_file(path)
        if digest != resource["sha256"]:
            raise ResourceCheckError(
                "SHA256 mismatch for %s: got %s, expected %s"
                % (path, digest, resource["sha256"]))
        evidence.append({
            "role": resource["role"],
            "absPath": str(path),
            "bytes": size,
            "sha256": digest,
        })
    return evidence


def script_name(reader):
    """Resolve a MonoBehaviour's class name without touching unrelated types."""
    if reader.type.name != "MonoBehaviour":
        return reader.type.name
    pointer = reader.read().m_Script
    return pointer.read().m_ClassName if pointer.path_id else "MissingScript"


def require(condition, message):
    if not condition:
        raise ResourceCheckError(message)


class Slice(object):
    """A minimal objects-only view over a filtered slice of an environment."""

    def __init__(self, objects):
        self.objects = objects


def parse_bashellisk(enemies):
    """Parse the Bashellisk prefab root plus its AIBulletBank bigBullet entry."""
    root = None
    for reader in enemies.objects:
        if (reader.type.name == "GameObject"
                and reader.path_id == BASHELLISK_ROOT_PATH_ID
                and reader.assets_file.name == BASHELLISK_ROOT_CAB):
            root = reader
            break
    require(root is not None, "Bashellisk root GameObject not found")
    go = root.read()
    require(go.m_Name == "Bashellisk", "Bashellisk root name is %r" % (go.m_Name,))

    components = {}
    for entry in go.m_Component:
        component = entry.component.deref()
        components.setdefault(script_name(component), []).append(component)

    # The boss root carries Transform/SpeculativeRigidbody/AIActor plus the
    # AIBulletBank and BehaviorSpeculator. The authored Projectile component
    # lives on the shared projectile body parsed in parse_shared_projectile.
    for kind in ("Transform", "SpeculativeRigidbody", "AIActor", "AIBulletBank",
                 "BehaviorSpeculator"):
        require(kind in components,
                "Bashellisk root is missing the %s component" % kind)

    actor = components["AIActor"][0]
    enemyGuid = actor.read_typetree()["EnemyGuid"]
    require(enemyGuid == ENEMY_GUID,
            "Bashellisk EnemyGuid is %r, expected %r" % (enemyGuid, ENEMY_GUID))

    bank = None
    for component in components["AIBulletBank"]:
        if component.path_id == AI_BULLET_BANK_PATH_ID:
            bank = component
    require(bank is not None, "AIBulletBank %d not found" % AI_BULLET_BANK_PATH_ID)
    bankTree = bank.read_typetree()
    require(bankTree["useDefaultBulletIfMissing"] == 1,
            "AIBulletBank useDefaultBulletIfMissing is not 1")
    bullets = bankTree["Bullets"]
    require(len(bullets) == 6,
            "AIBulletBank entry count is %d, expected 6" % len(bullets))
    bigBullet = bullets[BIG_BULLET_INDEX]
    require(bigBullet["Name"] == BIG_BULLET_NAME,
            "Bullets[%d] Name is %r" % (BIG_BULLET_INDEX, bigBullet["Name"]))
    require(bigBullet["BulletObject"] == BIG_BULLET_OBJECT,
            "Bullets[%d] BulletObject is %r" % (BIG_BULLET_INDEX, bigBullet["BulletObject"]))
    target = PPtr(**bigBullet["BulletObject"], assetsfile=bank.assets_file).deref()
    require(target.assets_file.name == SHARED_CAB
            and target.path_id == PROJECTILE_GO_PATH_ID
            and target.type.name == "GameObject"
            and target.read().m_Name == PROJECTILE_GO_NAME,
            "bigBullet PPtr does not resolve to the admitted shared projectile")
    # Main-review correction: the entry's OverrideProjectile flag is 0, so the
    # saved damage/speed/range are NOT applied as an actual override.
    require(bigBullet["OverrideProjectile"] == 0,
            "Bullets[%d] OverrideProjectile is %r, expected 0"
            % (BIG_BULLET_INDEX, bigBullet["OverrideProjectile"]))
    require(bigBullet["ProjectileData"]["speed"] == 9.0,
            "bigBullet saved ProjectileData.speed is not 9.0")

    bankSummary = {
        "pathId": bank.path_id,
        "useDefaultBulletIfMissing": bankTree["useDefaultBulletIfMissing"],
        "entryCount": len(bullets),
        "bigBulletIndex": BIG_BULLET_INDEX,
        "bigBulletName": bigBullet["Name"],
        "bigBulletObject": bigBullet["BulletObject"],
        "resolvedBulletObject": {
            "cab": target.assets_file.name,
            "pathId": target.path_id,
            "name": target.read().m_Name,
        },
        "bigBulletOverrideProjectile": bigBullet["OverrideProjectile"],
        "bigBulletSavedOverride": {
            "damage": bigBullet["ProjectileData"]["damage"],
            "speed": bigBullet["ProjectileData"]["speed"],
            "range": bigBullet["ProjectileData"]["range"],
            "appliedAsOverride": False,
        },
    }
    return {
        "root": {"cab": root.assets_file.name, "pathId": root.path_id, "name": go.m_Name},
        "rootComponents": sorted(components),
        "enemyGuid": enemyGuid,
        "aiBulletBank": bankSummary,
        "behaviorSpeculatorPathId": components["BehaviorSpeculator"][0].path_id,
        "_behaviorSpeculator": components["BehaviorSpeculator"][0],
    }


def parse_shared_projectile(shared):
    """Parse the shared 10x10 enemy projectile that bigBullet points at."""
    goReader = None
    for reader in shared.objects:
        if reader.type.name == "GameObject" and reader.path_id == PROJECTILE_GO_PATH_ID:
            goReader = reader
            break
    require(goReader is not None, "shared 10x10 projectile GameObject not found")
    require(goReader.assets_file.name == SHARED_CAB,
            "shared projectile CAB is %r" % goReader.assets_file.name)
    go = goReader.read()
    require(go.m_Name == PROJECTILE_GO_NAME,
            "shared projectile name is %r" % (go.m_Name,))

    components = {}
    for entry in go.m_Component:
        component = entry.component.deref()
        components[script_name(component)] = component
    require("Projectile" in components, "shared projectile has no Projectile component")
    require("SpeculativeRigidbody" in components,
            "shared projectile has no SpeculativeRigidbody component")
    require("Transform" in components, "shared projectile has no Transform component")
    require("tk2dSpriteAnimator" not in components,
            "shared projectile unexpectedly has a tk2dSpriteAnimator")

    projectile = components["Projectile"]
    require(projectile.path_id == PROJECTILE_COMPONENT_PATH_ID,
            "Projectile component pathId is %d" % projectile.path_id)
    tree = projectile.read_typetree()
    base = tree["baseData"]
    for key, value in PROJECTILE_BASE_DATA.items():
        require(base[key] == value,
                "Projectile baseData.%s is %r, expected %r" % (key, base[key], value))
    require(tree["collidesWithPlayer"] == 1, "collidesWithPlayer is not 1")
    require(tree["collidesWithEnemies"] == 0, "collidesWithEnemies is not 0")
    require(tree["collidesWithProjectiles"] == 0, "collidesWithProjectiles is not 0")
    require(tree["damageTypes"] == 0, "damageTypes is not 0")
    require((tree.get("spawnEnemyGuidOnDeath") or "") == "",
            "spawnEnemyGuidOnDeath is not empty")
    require(base["onDestroyBulletScript"]["scriptTypeName"] == "",
            "onDestroyBulletScript.scriptTypeName is not empty")
    for switch in ("AppliesPoison", "AppliesSpeedModifier", "AppliesCharm",
                   "AppliesFreeze", "AppliesFire", "AppliesStun", "AppliesBleed",
                   "AppliesCheese"):
        require(tree[switch] == 0, "%s is not 0" % switch)

    rb = components["SpeculativeRigidbody"]
    require(rb.path_id == RIGIDBODY_PATH_ID, "Rigidbody pathId is %d" % rb.path_id)
    rbTree = rb.read_typetree()
    require(rbTree["CollideWithTileMap"] == 1, "CollideWithTileMap is not 1")
    require(rbTree["CollideWithOthers"] == 1, "CollideWithOthers is not 1")
    colliders = rbTree["PixelColliders"]
    require(len(colliders) == 1, "PixelCollider count is %d" % len(colliders))
    collider = colliders[0]
    require(collider["CollisionLayer"] == 4, "collider CollisionLayer is not 4")
    require(collider["ColliderGenerationMode"] == 2,
            "collider ColliderGenerationMode is not 2")
    require(collider["SpecifyBagelFrame"] == SPRITE_DEF_NAME,
            "collider SpecifyBagelFrame is %r" % (collider["SpecifyBagelFrame"],))
    require(collider["Sprite"] == {"m_FileID": 0, "m_PathID": SPRITE_TK2D_PATH_ID},
            "collider Sprite pointer is %r" % (collider["Sprite"],))

    # The single sprite child GameObject (no animator).
    childPointers = components["Transform"].read().m_Children
    require(len(childPointers) == 1, "projectile Transform child count is not 1")
    childGo = childPointers[0].read().m_GameObject.deref()
    require(childGo.path_id == SPRITE_GO_PATH_ID,
            "sprite child GameObject pathId is %d" % childGo.path_id)
    childComponents = {}
    for entry in childGo.read().m_Component:
        childComponents[script_name(entry.component.deref())] = entry.component.deref()
    require(set(childComponents) == {"Transform", "MeshFilter", "MeshRenderer",
                                     "tk2dSprite"},
            "sprite child components are %r" % sorted(childComponents))

    sprite = childComponents["tk2dSprite"]
    require(sprite.path_id == SPRITE_TK2D_PATH_ID, "tk2dSprite pathId mismatch")
    spriteTree = sprite.read_typetree()
    require(spriteTree["_spriteId"] == SPRITE_ID,
            "tk2dSprite _spriteId is %r" % spriteTree["_spriteId"])
    collection = PPtr(**spriteTree["collection"], assetsfile=sprite.assets_file).deref()
    require(collection.path_id == SPRITE_COLLECTION_PATH_ID,
            "sprite collection pathId is %d" % collection.path_id)
    collectionTree = collection.read_typetree()
    require(collectionTree["spriteCollectionName"] == SPRITE_COLLECTION_NAME,
            "sprite collection name is %r" % collectionTree["spriteCollectionName"])
    definition = collectionTree["spriteDefinitions"][SPRITE_ID]
    require(definition["name"] == SPRITE_DEF_NAME,
            "spriteDefinitions[%d].name is %r" % (SPRITE_ID, definition["name"]))
    require(definition["materialId"] == SPRITE_DEF_MATERIAL_ID,
            "spriteDefinitions[%d].materialId is %r"
            % (SPRITE_ID, definition["materialId"]))

    return {
        "gameObject": {"cab": goReader.assets_file.name, "pathId": goReader.path_id,
                       "name": go.m_Name},
        "components": sorted(components),
        "baseData": {k: base[k] for k in PROJECTILE_BASE_DATA},
        "collidesWithPlayer": tree["collidesWithPlayer"],
        "collidesWithEnemies": tree["collidesWithEnemies"],
        "collidesWithProjectiles": tree["collidesWithProjectiles"],
        "damageTypes": tree["damageTypes"],
        "rigidbody": {"pathId": rb.path_id,
                      "CollideWithTileMap": rbTree["CollideWithTileMap"],
                      "CollideWithOthers": rbTree["CollideWithOthers"]},
        "pixelCollider": {"CollisionLayer": collider["CollisionLayer"],
                          "ColliderGenerationMode": collider["ColliderGenerationMode"],
                          "SpecifyBagelFrame": collider["SpecifyBagelFrame"],
                          "Sprite": collider["Sprite"]},
        "spriteChild": {"pathId": childGo.path_id,
                        "components": sorted(childComponents)},
        "tk2dSprite": {"pathId": sprite.path_id, "_spriteId": spriteTree["_spriteId"]},
        "spriteCollection": {"pathId": collection.path_id,
                             "name": collectionTree["spriteCollectionName"],
                             "definitionName": definition["name"],
                             "definitionMaterialId": definition["materialId"]},
    }


def parse_target_behavior(speculator):
    """Assert only the BashelliskSideWave1 attack you were told to target."""
    tree = speculator.read_typetree()
    keys = tree.get("_serializedStateKeys") or []
    values = tree.get("_serializedStateValues") or []
    state = dict(zip(keys, values))
    require("AttackBehaviors" in state,
            "BehaviorSpeculator serialized state has no AttackBehaviors")
    groups = json.loads(state["AttackBehaviors"])
    require(isinstance(groups, list) and len(groups) == 1,
            "AttackBehaviors top-level group count is not 1")

    typeKey = chr(36) + "type"
    matches = []
    for group in groups:
        for behavior in group["AttackBehaviors"]:
            script = (behavior["Behavior"].get("BulletScript") or {}).get("scriptTypeName")
            if script == TARGET_SCRIPT_TYPE_NAME:
                matches.append(behavior)
    require(len(matches) == 1,
            "Expected exactly one %s behavior, found %d"
            % (TARGET_SCRIPT_TYPE_NAME, len(matches)))
    behavior = matches[0]
    entry = behavior["Behavior"]
    require(behavior["NickName"] == TARGET_NICK_NAME,
            "target NickName is %r" % (behavior["NickName"],))
    require(entry.get(typeKey) == TARGET_BEHAVIOR_TYPE,
            "target Behavior type is %r" % (entry.get(typeKey),))
    require(entry["segmentOrder"] == TARGET_SEGMENT_ORDER,
            "target segmentOrder is %r" % (entry["segmentOrder"],))
    require(entry["SegmentPercentage"] == TARGET_SEGMENT_PERCENTAGE,
            "target SegmentPercentage is %r" % (entry["SegmentPercentage"],))
    low, high = TARGET_SEGMENT_DELAY_TOLERANCE
    require(low <= entry["SegmentDelay"] <= high,
            "target SegmentDelay %r is outside [%r, %r]"
            % (entry["SegmentDelay"], low, high))
    require(entry["StopDuring"] == TARGET_STOP_DURING,
            "target StopDuring is %r" % (entry["StopDuring"],))
    require(entry["WaitForAllSegmentsFree"] == TARGET_WAIT_FOR_ALL_SEGMENTS_FREE,
            "target WaitForAllSegmentsFree is %r" % (entry["WaitForAllSegmentsFree"],))
    return {
        "scriptTypeName": TARGET_SCRIPT_TYPE_NAME,
        "nickName": behavior["NickName"],
        "behaviorType": entry.get(typeKey),
        "segmentOrder": entry["segmentOrder"],
        "segmentPercentage": entry["SegmentPercentage"],
        "segmentDelay": entry["SegmentDelay"],
        "stopDuring": entry["StopDuring"],
        "waitForAllSegmentsFree": entry["WaitForAllSegmentsFree"],
    }


def run(gameRoot):
    identity = verify_identity(gameRoot)
    paths = [str((gameRoot / resource["rel"]).resolve()) for resource in RESOURCES]
    environment = UnityPy.load(*paths)

    enemyObjects = [reader for reader in environment.objects
                    if reader.assets_file.name == BASHELLISK_ROOT_CAB]
    sharedObjects = [reader for reader in environment.objects
                     if reader.assets_file.name == SHARED_CAB]
    require(enemyObjects, "no objects from %s were loaded" % BASHELLISK_ROOT_CAB)
    require(sharedObjects, "no objects from %s were loaded" % SHARED_CAB)

    boss = parse_bashellisk(Slice(enemyObjects))
    behaviorSpeculator = boss.pop("_behaviorSpeculator")
    target = parse_target_behavior(behaviorSpeculator)
    projectile = parse_shared_projectile(Slice(sharedObjects))
    require({Path(path).resolve() for path in environment.files}
            == {Path(path).resolve() for path in paths},
            "UnityPy loaded a file outside the three admitted inputs")
    require(verify_identity(gameRoot) == identity,
            "admitted resource identity changed during parsing")

    return {
        "schema": 1,
        "projectileId": PROJECTILE_ID,
        "issueId": ISSUE_ID,
        "status": "PASS_RESOURCE_ONLY",
        "readOnly": True,
        "unityPy": UnityPy.__version__,
        "gameRoot": str(gameRoot.resolve()),
        "native": "not_run",
        "performance": "not_run",
        "issueClosureEligible": False,
        "inputIdentities": identity,
        "bashellisk": boss,
        "targetBehavior": target,
        "sharedProjectile": projectile,
        "assertions": {
            "resourcesChecked": len(identity),
            "bossRootChecked": True,
            "aiBulletBankChecked": True,
            "sharedProjectileChecked": True,
            "bulletObjectPointerResolved": True,
            "targetBehaviorChecked": True,
            "otherAttacksChecked": False,
            "inputIdentityUnchanged": True,
        },
        "notCovered": [
            "native runtime behavior (not_run)",
            "frame-time performance (not_run)",
            "the five sibling attack behaviors in the same AttackBehaviors array",
            "derived VFX / on-death effects beyond the admitted resource fields",
            "any resource outside the three admitted inputs",
        ],
    }


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--game-root",
        help="Valid game parent directory containing EtG_Data; default is the "
             "parent of this file's multiplayer_mod directory.")
    args = parser.parse_args(argv)

    gameRoot = Path(args.game_root) if args.game_root else default_game_root()
    try:
        result = run(gameRoot)
    except ResourceCheckError as error:
        print("RESOURCE_FAIL: %s" % error, file=sys.stderr)
        return 1
    except (OSError, KeyError, TypeError, ValueError) as error:
        print("RESOURCE_ERROR: %s: %s" % (type(error).__name__, error), file=sys.stderr)
        return 1
    print(json.dumps(result, indent=2, sort_keys=True))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
