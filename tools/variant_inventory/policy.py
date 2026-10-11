"""Metadata policy: hints enumerate candidates, never establish gameplay coverage."""
from __future__ import annotations
import re

FILE = re.compile(r"^resource:([0-9A-Fa-f]{64}):file:(.+)$")
OBJECT = re.compile(r"^(resource:[0-9A-Fa-f]{64}:file:.+):object:(-?(?:0|[1-9][0-9]*))$")
BASE_OBJECT = re.compile(r"^(resource:[0-9A-Fa-f]{64}:file:.+?):object:(-?(?:0|[1-9][0-9]*))(?=:|$)")
RENDER_TYPES = frozenset(("Material", "Mesh", "MeshFilter", "MeshRenderer", "SkinnedMeshRenderer",
    "ParticleSystem", "ParticleSystemRenderer", "TrailRenderer", "LineRenderer", "Shader",
    "Texture2D", "Sprite", "Animator", "Animation", "AnimationClip"))
DETAIL_TYPES = frozenset(("MonoBehaviour", "Transform", "RectTransform", "GameObject", "Material",
    "Shader", "ParticleSystem", "ParticleSystemRenderer", "TrailRenderer", "LineRenderer",
    "MeshRenderer", "AudioSource", "Animator", "Animation", "MonoScript", "AssetBundle"))
STRUCTURAL_TYPES = frozenset(("GameObject", "Transform", "RectTransform", "MonoScript", "AssetBundle"))
DATABASE_FIELDS = {"AIBulletBank": "Bullets", "EnemyDatabase": "Entries",
                   "PickupObjectDatabase": "Objects", "AdvancedSynergyDatabase": "synergies",
                   "AssetBundle": "m_Container", "tk2dSpriteAnimation": "clips"}
ROOT_CLASSES = frozenset(("EnemyDatabase", "PickupObjectDatabase", "AdvancedSynergyDatabase", "AssetBundle"))
TYPED_KINDS = frozenset(("behavior_variant", "bullet_script_selector", "enemy_prefab", "animation_event"))
VALUE_STRUCT_KEYS = frozenset(("x", "y", "z", "w", "r", "g", "b", "a", "m_X", "m_Y", "m_Z", "m_W"))


def object_identity(value):
    match = OBJECT.fullmatch(value) if isinstance(value, str) else None
    if not match:
        return None
    return match.group(1), int(match.group(2))


def file_identity(value):
    if not isinstance(value, str) or ":object:" in value:
        return None
    match = FILE.fullmatch(value)
    return (match.group(1).lower(), match.group(2)) if match else None


def base_object(value):
    match = BASE_OBJECT.match(value) if isinstance(value, str) else None
    return match.group(1) + ":object:" + match.group(2) if match else None


def pptr(value):
    if not isinstance(value, dict) or not ({"m_FileID", "m_PathID"} & value.keys()):
        return None
    if (type(value.get("m_FileID")) is not int or type(value.get("m_PathID")) is not int
            or value["m_FileID"] < 0 or not -(2**63) <= value["m_PathID"] < 2**63):
        return "malformed"
    return value["m_FileID"], value["m_PathID"]


def domain(unity_type="", script="", kind=""):
    """Discovery tags ONLY, including unknown; no ancestry/name based acceptance."""
    text = (script or "").lower()
    if kind == "bullet_script_selector" or "projectile" in text or "bullet" in text:
        return "projectile_bullet_script"
    if "companion" in text or "orbital" in text:
        return "companion"
    if "synerg" in text or "passive" in text or "pickup" in text or text in ("gun", "playeritem"):
        return "item_passive_synergy"
    if text in ("aiactor", "behaviorspeculator", "enemydatabase") or "boss" in text or "enemy" in text:
        return "enemy_boss"
    if "npc" in text or "shop" in text or text in ("talkdoer", "talkdoerlite"):
        return "npc_service"
    if "player" in text or text in ("characterselectcontroller", "characterselectidlephase"):
        return "player_presentation"
    if any(token in text for token in ("room", "floor", "dungeon", "environment", "trap", "door", "goop", "chest")):
        return "room_floor_environment"
    if unity_type in RENDER_TYPES or any(token in text for token in ("vfx", "tk2d", "particle", "trail", "material")):
        return "material_mesh_trail_particle_vfx"
    if kind in ("animation_clip", "animation_event", "vfx_pool"):
        return "material_mesh_trail_particle_vfx"
    return "unclassified_resource"


def json_pointer(parent, key):
    return parent + "/" + str(key).replace("~", "~0").replace("/", "~1")


def legacy_field(parent, key):
    return parent + "." + str(key)


def record_kind(value, path, parent_is_list, script):
    if not isinstance(value, dict) or pptr(value) is not None:
        return None
    if isinstance(value.get("scriptTypeName"), str) and value["scriptTypeName"].strip():
        return "bullet_script_selector", "concrete_configured_variant"
    if isinstance(value.get("$type"), str) and value["$type"].strip():
        return "typed_behavior", "concrete_configured_variant"
    if "effects" in value and "type" in value and isinstance(value["effects"], list):
        return "vfx_pool", "concrete_configured_variant" if value["effects"] else "declared_configuration"
    if parent_is_list and value and not set(value).issubset(VALUE_STRUCT_KEYS):
        field = DATABASE_FIELDS.get(script)
        known = field is not None and path.startswith("$." + field + "[")
        return ("configured_database_record" if known else "configured_record",
                "concrete_configured_variant" if known else "declared_configuration")
    return None
