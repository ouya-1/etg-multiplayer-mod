"""Conservative automatic triage, never a claim of end-to-end semantic coverage."""
import argparse
from collections import Counter, defaultdict
import json
from pathlib import Path

from audit import canonical, write_json
from graph import connect, rows

CATEGORIES = {
    "player_equipment": ("PlayerController", "PlayerItem", "PassiveItem", "Gun", "PickupObject", "CompanionController", "GameActorEffect"),
    "enemies_bosses": ("AIActor", "BehaviorBase", "BasicAttackBehavior", "BasicMovementBehavior", "BossIntroDoer"),
    "combat_effects": ("Projectile", "BeamController", "BasicBeamController", "Brave.BulletScript.Bullet",
                       "DeadlyDeadlyGoopManager", "GoopDefinition", "SpeculativeRigidbody", "ExplosionData"),
    "presentation": ("tk2dBaseSprite", "tk2dSpriteAnimator", "tk2dSpriteAnimation", "AIAnimator",
                      "UnityEngine.ParticleSystem", "UnityEngine.Material", "UnityEngine.Renderer", "dfControl"),
    "world_transactions": ("IPlayerInteractable", "DungeonPlaceableBehaviour", "ShopItemController", "TalkDoerLite",
                           "PlayMakerFSM", "HutongGames.PlayMaker.FsmStateAction"),
    "floors_routes": ("Dungeonator.Dungeon", "Dungeonator.RoomHandler", "DungeonFlow", "PrototypeDungeonRoom", "GameLevelDefinition"),
    "session_lifecycle": ("GameManager", "GameStatsManager", "SaveManager", "PlayerStats", "GameOptions"),
    "transport_timing": (),
}
LABEL_HINTS = {
    "player_equipment": ("Synergy", "Companion", "PlayerInput", "PlayerState", "Inventory", "ActiveItem", "PassiveItem"),
    "enemies_bosses": ("Boss", "Enemy", "Behavior", "Beholster", "Bashellisk", "DemonWall"),
    "combat_effects": ("Bullet", "Projectile", "Beam", "Explosion", "Goop", "Collision"),
    "presentation": ("Sprite", "Animator", "Animation", "VFX", "Particle", "Trail", "Material", "Shader", "Audio", "Music", "Ak", "df"),
    "world_transactions": ("Shop", "NPC", "Interact", "Chest", "Door", "Lock", "Table", "Breakable", "Reward", "Loot", "Talk", "Fsm"),
    "floors_routes": ("Dungeon", "Floor", "Room", "Secret", "Elevator", "Map", "Route", "Exit"),
    "session_lifecycle": ("Death", "Revive", "Respawn", "Recovery", "Reconnect", "Persist", "Save", "Stats", "Ending", "Session"),
    "transport_timing": ("Transport", "Queue", "Budget", "Packet", "Wire", "Envelope", "Clock", "Arrival", "Interpolation", "Timing"),
}
STAGES = ("native_trigger", "host_capture", "snapshot_or_event", "encode_channel", "fragment_queue_retry",
          "receive_route", "validate_assemble", "client_apply", "visible_result", "terminate_cleanup")
LIFECYCLE = ("spawn", "update", "terminate", "duplicate", "pool_lease", "detached_child", "reuse",
             "room_change", "floor_change", "owner_removed", "late_join", "disconnect", "reconnect")


def classify(name, ancestry=()):
    found = [category for category, bases in CATEGORIES.items() if any(base in ancestry or name == base for base in bases)]
    if found:
        return found, "metadata_ancestry"
    found = [category for category, hints in LABEL_HINTS.items() if any(h in name for h in hints)]
    return (found or ["unclassified"]), "label_triage_not_semantic_evidence"


def coverage(out):
    db = connect(out)
    native_types = {r["id"]: r for (text,) in db.execute("SELECT data FROM nodes WHERE kind='type'") if (r := json.loads(text))}
    type_names = {identity: row["name"] for identity, row in native_types.items()}
    parent_map = defaultdict(set)
    component_types = defaultdict(set)
    bound_accesses = defaultdict(list)
    native_owners = {identity: identity for identity in native_types}
    for (text,) in db.execute("SELECT data FROM nodes WHERE kind IN ('method','field')"):
        row = json.loads(text)
        native_owners[row["id"]] = row["owner"]
    for src, dst, kind, text in db.execute("SELECT src,dst,kind,data FROM edges"):
        if kind in ("inherits", "implements") and dst in native_types:
            parent_map[src].add(dst)
        if kind in ("component_type", "configured_behavior_type", "configured_bullet_script", "fsm_action_class") and dst in native_types:
            component_types[src].add(dst)
        if src.startswith("source:") and dst in native_owners:
            bound_accesses[native_owners[dst]].append(json.loads(text))

    def ancestry(identity):
        todo, seen = [identity], set()
        while todo:
            item = todo.pop()
            if item in seen:
                continue
            seen.add(item)
            todo.extend(parent_map[item])
        return seen

    candidates = {"behavior_variant", "bullet_script_selector", "enemy_prefab", "database_entry", "vfx_pool",
                  "animation_clip", "animation_event", "fsm_action", "fsm_state", "fsm_variable"}
    stats = defaultdict(Counter)
    dispositions = Counter()
    inventory_counts = Counter()
    with (out / "automatic-coverage.jsonl").open("w", encoding="utf-8", newline="\n") as stream, (
        out / "automatic-dispositions.jsonl").open("w", encoding="utf-8", newline="\n") as disp:
        for identity, kind, name, text in db.execute("SELECT id,kind,name,data FROM nodes ORDER BY id"):
            row = json.loads(text)
            inventory_counts[kind] += 1
            is_native = kind == "type" and row.get("assembly") in ("Assembly-CSharp", "Assembly-CSharp-firstpass", "Assembly-UnityScript")
            is_component = kind == "resource_object" and (row.get("script") or row.get("unityType") in
                ("MonoBehaviour", "ParticleSystem", "ParticleSystemRenderer", "TrailRenderer", "LineRenderer", "MeshRenderer", "Material", "AudioSource", "Animator", "Animation"))
            is_source_root = kind == "source_method" and any(x in (name or "") for x in
                ("Recovery", "Readiness", "SampleArrivalTime", "TickNetwork", "ProcessIncoming", "UpdateRemote", "HandlePacket", "Broadcast"))
            if not (is_native or is_component or kind in candidates or is_source_root):
                reason = ("metadata_dependency_or_implementation_member" if kind in ("method", "field", "type", "type_forwarder", "assembly")
                          else "supporting_configuration_or_source_index")
                dispositions[reason] += 1
                disp.write(canonical({"id": identity, "disposition": reason,
                    "reason": "Retained in inventory/relations; not an independent behavior coverage denominator.",
                    "processed": row.get("processed", "enumerated")}) + "\n")
                continue
            related_types = ({identity} if is_native else component_types[identity])
            if not related_types and row.get("owner"):
                related_types = component_types[row["owner"]]
            ancestors = set().union(*(ancestry(x) for x in related_types)) if related_types else set()
            anames = {type_names[x] for x in ancestors}
            label = name or (row.get("script") or {}).get("class") or row.get("unityType") or kind
            categories, category_evidence = classify(label, anames)
            if kind in ("animation_clip", "animation_event", "vfx_pool"):
                categories, category_evidence = ["presentation"], "structured_resource_kind"
            if kind.startswith("fsm_"):
                categories, category_evidence = ["world_transactions"], "structured_resource_kind"
            if kind in ("behavior_variant", "enemy_prefab"):
                categories, category_evidence = ["enemies_bosses"], "structured_resource_kind"
            if kind == "bullet_script_selector":
                categories, category_evidence = ["combat_effects"], "structured_resource_kind"
            generic_bases = {"System.Object", "System.ValueType", "System.Enum", "System.Attribute",
                             "UnityEngine.Object", "UnityEngine.Component", "UnityEngine.Behaviour",
                             "UnityEngine.MonoBehaviour", "BraveBehaviour"}
            specific_ancestors = {t for t in ancestors if type_names[t] not in generic_bases}
            accesses = sorted({x["id"]: x for t in specific_ancestors for x in bound_accesses[t]}.values(), key=lambda x: x["id"])
            # Access to a base class is an association, not proof that a derived variant is captured.
            associated = bool(accesses)
            status = "partially_linked" if associated else "unconfirmed"
            evidence = row.get("evidence", {})
            result = {
                "id": "coverage:" + identity, "subject": identity, "name": label, "categories": categories,
                "categoryBasis": category_evidence, "inputVersion": row.get("version") or evidence.get("version") or evidence.get("hash"),
                "resourceVariant": row.get("owner") or identity, "relatedTypes": sorted(related_types),
                "trigger": {"state": "configured_or_declared_not_proven_executed", "evidence": evidence},
                "state": {"nature": row.get("stateNature", "mixed_requires_field_review"),
                          "condition": "Prefab/serialized values are initial configuration, not live detached/pool state."},
                "authority": {"executionStrategy": "unknown", "requiredPolicy": "host_gameplay_client_presentation",
                              "risk": "Replay may duplicate damage, fees, rewards or state progression; inspect receiver guards before enabling."},
                "associationStatus": status, "verificationLevel": "source_evidence" if associated else "unverified",
                "boundModAccesses": [{"relation": x["id"], "source": x["from"], "target": x["to"], "kind": x["kind"]} for x in accesses[:24]],
                "boundModAccessCount": len(accesses), "accessListTruncated": len(accesses) > 24,
                "chain": {stage: {"status": "not_established", "reason": "No reviewed end-to-end chain for this variant."} for stage in STAGES},
                "lifecycle": {condition: "requires_owner_lease_and_cleanup_review" for condition in LIFECYCLE},
                "ownership": {"data": "unconfirmed", "resource": "unconfirmed", "cleanup": "unconfirmed"},
                "visibleResult": "Configured result is not proof of client rendering/state.",
                "sideEffects": "Use native state-write and event-dispatch edges to enumerate, then validate host-only effects.",
                "gaps": ["No complete chain established", "Runtime lifecycle and concrete dispatch not verified"],
                "counterexample": "Same base method or resource preload does not prove this behavior variant is synchronized.",
                "evidence": [evidence], "tests": [], "risk": "triage_required",
                "minimumValidation": {"scope": identity, "freeze": "current source/build/installed/protocol must match",
                    "probe": "Select this authored variant; count host trigger and side effects; trace capture/sequence/arrival/apply/terminal and lease.",
                    "metrics": ["missing_or_duplicate_event", "source_to_apply_delay", "owner_lease_mismatch", "residual_objects_after_terminal"],
                    "authorization": "offline_plan_only_do_not_launch_game"},
                "evidenceStrength": "exact_declared_access_only" if associated else "enumeration_only",
                "unresolved": {"querySubject": identity, "queryNativeTypes": sorted(related_types)},
            }
            stream.write(canonical(result) + "\n")
            dispositions["coverage_candidate"] += 1
            disp.write(canonical({"id": identity, "disposition": "coverage_candidate", "coverage": result["id"]}) + "\n")
            for category in categories:
                stats[category]["discovered"] += 1
                stats[category][status] += 1
                stats[category]["parsed" if row.get("processed") != "failed" else "failed"] += 1
    channel_defs = {}
    for (text,) in db.execute("SELECT data FROM nodes WHERE kind='source_field'"):
        row = json.loads(text)
        if row.get("constantType") == "byte" and row["name"].rsplit(".", 1)[-1].startswith("Msg"):
            channel_defs[row["name"]] = {**row, "uses": []}
    for (text,) in db.execute("SELECT data FROM nodes WHERE kind='source_constant_use'"):
        row = json.loads(text)
        if row["name"] in channel_defs:
            channel_defs[row["name"]]["uses"].append(row)
    channels = []
    for name, row in sorted(channel_defs.items()):
        routes = [x for x in row["uses"] if x["context"] in ("CaseSwitchLabel", "EqualsExpression", "NotEqualsExpression")]
        writes = [x for x in row["uses"] if x["context"] in ("SimpleAssignmentExpression", "Argument", "InvocationExpression", "EqualsValueClause")]
        channels.append({"id": row["id"], "name": name, "wireValue": row["constant"], "evidence": row["evidence"],
            "uses": row["uses"], "routeCandidates": routes, "encodeOrSendCandidates": writes,
            "associationStatus": "partially_linked" if routes and writes else "unconfirmed",
            "limitations": ["Constant use and switch case do not establish sender role, receive authorization, or native provenance.",
                           "Candidates require backwards native/resource tracing and lifecycle review."]})
    write_json(out / "channels.json", {"channels": channels, "count": len(channels)})
    write_json(out / "coverage-statistics.json", {"byCategory": {k: dict(v) for k, v in sorted(stats.items())},
        "inventoryByKind": dict(inventory_counts), "dispositions": dict(dispositions),
        "denominatorRules": ["Inventory nodes, objects, authored variants, code types and protocol constants are separate denominators.",
            "Categories overlap; their sum is not the unique candidate denominator.",
            "Automatic partially_linked means exact declared API access, not capture or end-to-end coverage.",
            "No row constitutes runtime acceptance. Manual reviews are required before audit completion."]})
    db.close()
    print(canonical({"candidates": dispositions["coverage_candidate"], "channels": len(channels),
                     "categories": {k: dict(v) for k, v in stats.items()}}), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, type=Path)
    coverage(parser.parse_args().out.resolve())
