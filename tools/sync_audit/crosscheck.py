"""Reverse channel traces and authored boss roots. No runtime coverage inference."""
import argparse
from collections import Counter, defaultdict, deque
import json
from pathlib import Path

from audit import canonical, write_json, write_rows
from graph import connect, rows


def bounded_paths(adjacency, starts, depth):
    paths = {start: [] for start in sorted(starts)}
    queue = deque((start, 0) for start in sorted(starts))
    while queue:
        item, distance = queue.popleft()
        if distance >= depth:
            continue
        for edge in sorted(adjacency.get(item, []), key=lambda e: e["id"]):
            target = edge["to"]
            if target not in paths:
                paths[target] = paths[item] + [edge["id"]]
                queue.append((target, distance + 1))
    return paths


def run(out):
    db = connect(out)
    nodes = {identity: json.loads(text) for identity, text in db.execute("SELECT id,data FROM nodes")}
    calls, accesses, owners, mounts, bindings = (defaultdict(list) for _ in range(5))
    parent = {}
    resource_backrefs = defaultdict(list)
    native_api = defaultdict(list)
    for (text,) in db.execute("SELECT data FROM edges ORDER BY id"):
        e = json.loads(text)
        a, b, kind = e["from"], e["to"], e["kind"]
        if kind in ("call", "construct", "subscription_handler") and a.startswith("source:") and b.startswith("source:"):
            calls[a].append(e)
        if a.startswith("source:") and b.startswith("assembly:"):
            accesses[a].append(e)
        if kind == "component_owner":
            owners[a].append(e)
        if kind == "component_mount":
            mounts[a].append(e)
        if kind in ("component_type", "configured_behavior_type", "configured_bullet_script", "fsm_action_class"):
            bindings[a].append(e)
            resource_backrefs[b].append(e)
        if kind == "transform_parent":
            parent[a] = b
        if kind == "database_guid_matches_prefab":
            native_api[a].append(e)
    definitions = {}
    nonchannels = []
    for row in nodes.values():
        if row["kind"] != "source_field" or row.get("constantType") != "byte":
            continue
        short = row["name"].rsplit(".", 1)[-1]
        if short.startswith("Msg") or short in ("Message", "MessageType"):
            definitions[row["name"]] = {**row, "uses": []}
        else:
            nonchannels.append({"id": row["id"], "name": row["name"], "value": row.get("constant"),
                "disposition": "non_channel_byte_constant_by_declared_name",
                "limitation": "May contain dynamic/embedded protocol tags; not promoted to a wire channel."})
    for row in nodes.values():
        if row["kind"] == "source_constant_use" and row["name"] in definitions:
            definitions[row["name"]]["uses"].append(row)
    channels = []
    for name, row in sorted(definitions.items()):
        uses = sorted(row["uses"], key=lambda r: r["id"])
        starts = {r["owner"] for r in uses if r.get("owner")}
        paths = bounded_paths(calls, starts, 5)
        native, resources = {}, {}
        for identity, path in sorted(paths.items()):
            for edge in accesses[identity]:
                target = nodes.get(edge["to"], {})
                owner = target.get("owner") or (target.get("id") if target.get("kind") == "type" else None)
                if not owner or nodes.get(owner, {}).get("assembly") not in (
                        "Assembly-CSharp", "Assembly-CSharp-firstpass", "Assembly-UnityScript", "PlayMaker"):
                    continue
                native[edge["id"]] = {"path": path + [edge["id"]], "target": edge["to"],
                    "declaredType": owner, "kind": edge["kind"], "site": edge["evidence"]}
                for binding in resource_backrefs[owner]:
                    resources[binding["from"]] = {"id": binding["from"], "binding": binding["id"],
                        "viaNativeType": owner, "association": "authored_type_only_not_runtime_variant"}
        routes = [r for r in uses if r.get("context") in ("CaseSwitchLabel", "EqualsExpression", "NotEqualsExpression")]
        channels.append({"id": row["id"], "name": name, "wireValue": row["constant"],
            "inputVersion": row["version"], "evidence": row["evidence"], "uses": uses,
            "routeCandidates": routes, "declaredReachableMethods": len(paths),
            "nativeAccesses": [native[k] for k in sorted(native)],
            "applicableResourceCandidates": [resources[k] for k in sorted(resources)],
            "associationStatus": "partially_linked" if native and routes else "unconfirmed",
            "verificationLevel": "source_evidence", "executionStrategy": "unknown_requires_role_review",
            "missingStages": ["concrete trigger", "role authorization", "queue fairness", "runtime dispatch",
                              "client visible result", "lease and cleanup", "late join and reconnect"],
            "traversal": {"depth": 5, "direction": "out_from_all_constant_uses", "declaredCallsOnly": True,
                          "branchSensitive": False, "dispatcherCrossTalkPossible": True},
            "minimumValidation": "Use direct constant sites to isolate sender and receiver branches, then trace one frozen resource variant; reject cross-branch reachability as proof."})
    write_json(out / "channels.json", {"channels": channels, "count": len(channels),
        "nonChannelByteConstants": nonchannels,
        "limitations": ["Wire values may alias by variant/envelope; count is declared channel constants, not unique protocols.",
                        "Dynamic numeric message construction remains unresolved, not name-inferred coverage."]})

    trees = {r["id"]: r for r in rows(out / "resource-details.jsonl")
             if (nodes.get(r["id"], {}).get("script") or {}).get("class") in
             ("HealthHaver", "AIActor", "EnemyDatabase", "GameManager")}
    health_bosses = {}
    for identity, detail in trees.items():
        script = (nodes[identity].get("script") or {}).get("class")
        tree = detail["tree"]
        # Native HealthHaver.IsBoss is defined by bossHealthBar != None.
        if script == "HealthHaver" and tree.get("bossHealthBar", 0) != 0:
            for edge in owners[identity]:
                health_bosses[edge["to"]] = {"component": identity, "bossHealthBar": tree.get("bossHealthBar"),
                                            "evidence": detail["evidence"], "ownerRelation": edge["id"]}
    entries = []
    for identity, row in sorted(nodes.items()):
        if row["kind"] != "database_entry" or not isinstance(row.get("value"), dict) or "myGuid" not in row["value"]:
            continue
        value = row["value"]
        matches = native_api[identity]
        is_boss_tab = bool(value.get("isInBossTab"))
        for match in matches or [None]:
            actor = match["to"] if match else None
            gameobjects = [e["to"] for e in owners[actor]] if actor else []
            health = [health_bosses[g] for g in gameobjects if g in health_bosses]
            components = sorted({e["to"] for g in gameobjects for e in mounts[g]})
            variants = sorted(r["id"] for r in nodes.values()
                              if r.get("owner") in components and r["kind"] in ("behavior_variant", "bullet_script_selector"))
            entries.append({"id": identity + ":boss-index:" + (actor or "unresolved"), "databaseEntry": identity,
                "guid": value.get("myGuid"), "path": value.get("path"), "databaseBossTab": is_boss_tab,
                "healthBossEvidence": health, "isBossCandidate": is_boss_tab or bool(health), "actor": actor,
                "gameObjects": gameobjects, "components": components, "behaviorVariants": variants,
                "evidence": [row["evidence"]] + ([match["evidence"]] if match else []),
                "state": "authored_root_linked" if actor else "prefab_unresolved",
                "limitations": ["Root-attached authored components only; detached/generated phases require dynamic edges.",
                                "Boss tab is taxonomy; HealthHaver bossHealthBar is independent behavioral evidence."]})
    database_actors = {r["actor"] for r in entries}
    for identity, detail in sorted(trees.items()):
        if (nodes[identity].get("script") or {}).get("class") != "AIActor" or identity in database_actors:
            continue
        gameobjects = [e["to"] for e in owners[identity]]
        health = [health_bosses[g] for g in gameobjects if g in health_bosses]
        entries.append({"id": identity + ":boss-index:undatabased", "actor": identity, "databaseEntry": None,
            "guid": detail["tree"].get("EnemyGuid"), "isBossCandidate": bool(health),
            "healthBossEvidence": health, "gameObjects": gameobjects,
            "state": "actor_not_in_database", "evidence": [detail["evidence"]],
            "behaviorVariants": [], "limitations": ["Database reachability not established."]})
    write_rows(out / "enemy-boss-index.jsonl", sorted(entries, key=lambda r: r["id"]))
    counts = Counter(r["state"] for r in entries)
    boss = [r for r in entries if r["isBossCandidate"]]
    write_json(out / "crosscheck-statistics.json", {"channelConstants": len(channels),
        "channelsWithNativeAccess": sum(bool(r["nativeAccesses"]) for r in channels),
        "nonChannelByteConstants": len(nonchannels), "enemyIndexEntries": len(entries),
        "enemyIndexStates": dict(counts), "bossRootVariants": len(boss),
        "bossAuthoredBehaviorVariants": len({v for r in boss for v in r["behaviorVariants"]}),
        "bossRootsWithoutBehaviorVariants": sum(not r["behaviorVariants"] for r in boss)})
    db.close()
    print(canonical({"channels": len(channels), "enemyEntries": len(entries), "bossRoots": len(boss)}), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True)
    run(parser.parse_args().out.resolve())
