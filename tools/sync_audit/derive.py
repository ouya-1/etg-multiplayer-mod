"""Expand authored behavior variants and database entries without executing them."""
from collections import Counter, defaultdict
import json
from pathlib import Path
import argparse

from audit import canonical, write_json
from graph import rows


def walk(value, path="$"):
    yield path, value
    if isinstance(value, dict):
        for key, child in sorted(value.items()):
            yield from walk(child, path + "." + key)
    elif isinstance(value, list):
        for index, child in enumerate(value):
            yield from walk(child, path + "[" + str(index) + "]")


def decode_behavior_state(tree):
    keys, values = tree.get("_serializedStateKeys", []), tree.get("_serializedStateValues", [])
    if len(keys) != len(values):
        raise ValueError("FullInspector key/value length mismatch")
    result = []
    for index, (key, value) in enumerate(zip(keys, values)):
        result.append((index, key, json.loads(value)))
    return result


def derive(out):
    resources = {r["id"]: r for r in rows(out / "resource-inventory.jsonl") if r["kind"] == "resource_object"}
    counts = Counter()
    streams = {name: (out / ("derived-" + name + ".jsonl")).open("w", encoding="utf-8", newline="\n")
               for name in ("inventory", "relations", "unresolved")}
    actor_guids = defaultdict(list)
    database_guids = []

    def emit(name, row):
        streams[name].write(canonical(row) + "\n")
        counts[name] += 1

    def relation(source, target, kind, evidence, confidence="resolved_authored_configuration"):
        emit("relations", {"from": source, "to": target, "kind": kind, "evidence": evidence, "confidence": confidence})

    def variant(owner, prop, kind, name, value, evidence):
        identity = owner + ":variant:" + prop
        emit("inventory", {"id": identity, "owner": owner, "kind": kind, "name": name, "value": value,
            "evidence": {**evidence, "property": prop}, "stateNature": "static_configuration_not_runtime_state",
            "processed": "parsed"})
        relation(owner, identity, "authored_variant", {**evidence, "property": prop})
        counts["kind:" + kind] += 1
        return identity

    try:
        for detail in rows(out / "resource-details.jsonl"):
            oid, tree, ev = detail["id"], detail["tree"], detail["evidence"]
            script = (resources[oid].get("script") or {}).get("class")
            if script == "AIActor":
                actor_guids[tree.get("EnemyGuid")].append(oid)
                variant(oid, "$.AIActorIdentity", "enemy_prefab", tree.get("ActorName"),
                    {k: tree.get(k) for k in ("EnemyGuid", "EnemyId", "IsNormalEnemy", "IsHarmlessEnemy", "ShadowObject",
                                              "CorpseObject", "CanDropCurrency", "CanDropItems", "MovementSpeed")}, ev)
            field = {"AIBulletBank": "Bullets", "EnemyDatabase": "Entries", "PickupObjectDatabase": "Objects",
                     "AdvancedSynergyDatabase": "synergies"}.get(script)
            if field:
                for index, value in enumerate(tree.get(field, [])):
                    identity = variant(oid, f"$.{field}[{index}]", "database_entry",
                        value.get("Name") or value.get("NameKey") or value.get("path") or str(index), value, ev)
                    if script == "EnemyDatabase":
                        database_guids.append((value.get("myGuid"), identity, {**ev, "property": f"$.Entries[{index}]"}))
            if "_serializedStateValues" in tree:
                try:
                    decoded = decode_behavior_state(tree)
                    for si, key, value in decoded:
                        base = f"$._serializedStateValues[{si}]:{key}"
                        variant(oid, base, "serialized_behavior_group", key, value, ev)
                        for location, child in walk(value):
                            if isinstance(child, dict) and "$type" in child:
                                identity = variant(oid, base + location[1:], "behavior_variant", child["$type"], child, ev)
                                relation(identity, "native-type-name:" + child["$type"], "configured_behavior_type",
                                         {**ev, "property": base + location[1:]}, "symbolic")
                            if isinstance(child, dict) and child.get("scriptTypeName"):
                                identity = variant(oid, base + location[1:] + ":script", "bullet_script_selector",
                                                   child["scriptTypeName"], child, ev)
                                relation(identity, "native-type-name:" + child["scriptTypeName"], "configured_bullet_script",
                                         {**ev, "property": base + location[1:]}, "symbolic")
                    if tree.get("_objectReferences"):
                        emit("unresolved", {"kind": "fullinspector_object_index_binding", "subject": oid,
                            "evidence": {**ev, "referenceCount": len(tree["_objectReferences"])},
                            "impact": "PPtr targets resolved, but integer-to-object conversion requires field-type-aware serializer interpretation; integers are not guessed as references."})
                except (ValueError, TypeError) as error:
                    emit("unresolved", {"kind": "embedded_behavior_json_failure", "subject": oid,
                        "evidence": {**ev, "error": str(error)}, "impact": "Authored behavior variants unavailable."})
            for location, value in walk(tree):
                if isinstance(value, dict) and value.get("scriptTypeName"):
                    identity = variant(oid, location, "bullet_script_selector", value["scriptTypeName"], value, ev)
                    relation(identity, "native-type-name:" + value["scriptTypeName"], "configured_bullet_script",
                             {**ev, "property": location}, "symbolic")
                if isinstance(value, dict) and "effects" in value and "type" in value and isinstance(value["effects"], list):
                    variant(oid, location, "vfx_pool", location, value, ev)
        for guid, identity, evidence in database_guids:
            candidates = actor_guids.get(guid, [])
            if candidates:
                for target in sorted(candidates):
                    relation(identity, target, "database_guid_matches_prefab", {**evidence, "guid": guid},
                             "resolved_authored_guid_not_runtime_load")
            else:
                emit("unresolved", {"kind": "enemy_database_prefab_unresolved", "subject": identity,
                    "evidence": {**evidence, "guid": guid}, "impact": "Database entry lacks an enumerated AIActor GUID match; dynamic load or unused content needs review."})
        write_json(out / "derived-statistics.json", dict(counts))
        print(canonical(dict(counts)), flush=True)
    finally:
        for stream in streams.values():
            stream.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True)
    derive(parser.parse_args().out)
