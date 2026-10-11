"""Local audit graph, unrelated to the repository's CodeGraph index."""
from __future__ import annotations

import argparse
from collections import Counter, defaultdict, deque
import json
from pathlib import Path
import sqlite3

from audit import canonical, stable_id, write_json


def rows(path):
    with Path(path).open(encoding="utf-8") as stream:
        for line in stream:
            yield json.loads(line)


def unique_target(index, key):
    candidates = sorted(set(index.get(key, [])))
    return candidates[0] if len(candidates) == 1 else None


def reachable(adjacency, start, max_depth=8):
    seen, todo = {start}, deque([(start, 0)])
    while todo:
        node, depth = todo.popleft()
        if depth >= max_depth:
            continue
        for child in sorted(adjacency.get(node, [])):
            if child not in seen:
                seen.add(child)
                todo.append((child, depth + 1))
    return seen


def merge_node(existing, row):
    if existing is None:
        return row
    if existing.get("kind") != row.get("kind") or existing.get("name") != row.get("name"):
        raise ValueError("Conflicting stable identity: " + row["id"])
    origins = existing.get("origins", [])
    for candidate in (existing.get("evidence"), row.get("evidence")):
        if candidate and candidate not in origins:
            origins.append(candidate)
    if row.get("path"):
        origins.append({"path": row["path"], "sha256": row.get("sha256")})
    if origins:
        existing["origins"] = sorted({canonical(x): x for x in origins}.values(), key=canonical)
    return existing


def connect(out):
    db = sqlite3.connect(out / "audit.sqlite")
    db.execute("PRAGMA journal_mode=MEMORY")
    db.execute("PRAGMA synchronous=OFF")
    return db


def build(out):
    db = connect(out)
    # This database contains only derived audit data and is rebuilt transactionally.
    db.executescript("""
        DROP TABLE IF EXISTS nodes;
        DROP TABLE IF EXISTS edges;
        DROP TABLE IF EXISTS issues;
        DROP TABLE IF EXISTS details;
        CREATE TABLE nodes(id TEXT PRIMARY KEY, kind TEXT, name TEXT, data TEXT);
        CREATE TABLE edges(id TEXT PRIMARY KEY, src TEXT, dst TEXT, kind TEXT, data TEXT);
        CREATE TABLE issues(id TEXT PRIMARY KEY, kind TEXT, subject TEXT, data TEXT);
        CREATE TABLE details(id TEXT PRIMARY KEY, data TEXT);
    """)
    symbols, bridges, types_by_name, types = defaultdict(list), defaultdict(list), defaultdict(list), {}
    counts = Counter()
    forwarders = []

    def node(row):
        current = db.execute("SELECT data FROM nodes WHERE id=?", (row["id"],)).fetchone()
        if current:
            counts["deduplicatedNodes"] += 1
            row = merge_node(json.loads(current[0]), row)
        db.execute("INSERT OR REPLACE INTO nodes VALUES(?,?,?,?)",
                   (row["id"], row["kind"], row.get("name"), canonical(row)))

    def issue(row):
        row["id"] = stable_id(row)
        db.execute("INSERT OR IGNORE INTO issues VALUES(?,?,?,?)",
                   (row["id"], row["kind"], row.get("subject"), canonical(row)))

    def edge(row):
        row["id"] = stable_id(row)
        db.execute("INSERT OR IGNORE INTO edges VALUES(?,?,?,?,?)",
                   (row["id"], row["from"], row["to"], row["kind"], canonical(row)))

    for path in (out / "code-inventory.jsonl", out / "resource-inventory.jsonl", out / "derived-inventory.jsonl"):
        for row in rows(path):
            node(row)
            if "symbol" in row:
                symbols["symbol:" + row["symbol"]].append(row["id"])
            if row.get("bridge"):
                bridges[row["bridge"]].append(row["id"])
            if row["kind"].startswith("source_") and row["kind"] != "source_constant_use":
                symbols["source-symbol:CurrentProductSource::" + row["name"]].append(row["id"])
            if row["kind"] == "type":
                types[row["id"]] = row
                if row["assembly"] in ("Assembly-CSharp", "Assembly-CSharp-firstpass", "Assembly-UnityScript", "PlayMaker"):
                    types_by_name[row["name"]].append(row["id"])
            if row["kind"] == "type_forwarder" and row.get("isForwarder"):
                forwarders.append(row)
            if row["kind"] == "field":
                owner = types[row["owner"]]
                symbols["field-symbol:" + owner["assembly"] + "::" + row["name"]].append(row["id"])
        db.commit()
        print(canonical({"indexed": path.name, "nodes": db.execute("SELECT COUNT(*) FROM nodes").fetchone()[0]}), flush=True)
    for name, targets in types_by_name.items():
        symbols["native-type-name:" + name] = targets
    for _ in range(len(forwarders) + 1):
        changed = False
        for row in forwarders:
            target = unique_target(symbols, "symbol:" + row["target"])
            if target and target not in symbols["symbol:" + row["alias"]]:
                symbols["symbol:" + row["alias"]].append(target)
                changed = True
        if not changed:
            break
    for path in (out / "code-relations.jsonl", out / "resource-relations.jsonl", out / "derived-relations.jsonl"):
        for row in rows(path):
            target = unique_target(symbols, row["to"])
            ev = row.get("evidence", {})
            if not target and ev.get("bridge"):
                target = unique_target(bridges, ev["bridge"])
            if target:
                row["declaredTarget"] = row["to"]
                row["to"] = target
                row["confidence"] = "resolved_declared_binding"
            elif row["to"].startswith(("symbol:", "source-symbol:", "field-symbol:", "native-type-name:")):
                issue({"kind": "unresolved_symbolic_endpoint", "subject": row["from"],
                       "evidence": {"target": row["to"], "site": ev},
                       "impact": "Declared symbol cannot be uniquely mapped into this input version; not a semantic link."})
            edge(row)
        db.commit()
        print(canonical({"indexed": path.name, "edges": db.execute("SELECT COUNT(*) FROM edges").fetchone()[0]}), flush=True)
    for path in (out / "code-unresolved.jsonl", out / "resource-unresolved.jsonl", out / "derived-unresolved.jsonl"):
        for row in rows(path):
            issue(row)
    for row in rows(out / "resource-inventory.jsonl"):
        script = row.get("script")
        if not script or script.get("status") != "resolved":
            continue
        name = ".".join(x for x in (script.get("namespace"), script.get("class")) if x)
        key = "symbol:" + script["assembly"].removesuffix(".dll") + "::" + name
        target = unique_target(symbols, key)
        if target:
            edge({"from": row["id"], "to": target, "kind": "component_type", "confidence": "resolved_declared_binding",
                  "evidence": {"script": script, "resource": row["evidence"]}})
        else:
            issue({"kind": "unknown_component_class", "subject": row["id"],
                "evidence": {"script": script, "resource": row["evidence"]},
                "impact": "Serialized component parsed, but no unique matching managed type."})
    for row in rows(out / "resource-details.jsonl"):
        db.execute("INSERT INTO details VALUES(?,?)", (row["id"], canonical(row)))
    db.executescript("""
        CREATE INDEX edges_from ON edges(src);
        CREATE INDEX edges_to ON edges(dst);
        CREATE INDEX edges_kind ON edges(kind);
        CREATE INDEX nodes_kind ON nodes(kind);
        CREATE INDEX nodes_name ON nodes(name);
    """)
    db.commit()
    for table, filename in (("nodes", "inventory"), ("edges", "relations"), ("issues", "unresolved")):
        with (out / ("base-" + filename + ".jsonl")).open("w", encoding="utf-8", newline="\n") as stream:
            for (data,) in db.execute("SELECT data FROM " + table + " ORDER BY id"):
                stream.write(data + "\n")
        counts[table] = db.execute("SELECT COUNT(*) FROM " + table).fetchone()[0]
    counts["issuesByKind"] = dict(db.execute("SELECT kind,COUNT(*) FROM issues GROUP BY kind ORDER BY kind"))
    counts["nodesByKind"] = dict(db.execute("SELECT kind,COUNT(*) FROM nodes GROUP BY kind ORDER BY kind"))
    write_json(out / "graph-statistics.json", dict(counts))
    db.close()
    print(canonical(dict(counts)), flush=True)


def query(out, text, direction, limit):
    db = connect(out)
    found = db.execute("SELECT id,data FROM nodes WHERE id=? OR name LIKE ? ORDER BY id LIMIT ?",
                       (text, "%" + text + "%", limit)).fetchall()
    for identity, data in found:
        row = json.loads(data)
        if direction == "detail":
            result = db.execute("SELECT data FROM details WHERE id=?", (identity,)).fetchone()
            print(result[0] if result else canonical({"id": identity, "detail": "none"}))
            continue
        print(canonical(row))
        field = "src" if direction == "out" else "dst"
        for (relation,) in db.execute("SELECT data FROM edges WHERE " + field + "=? ORDER BY id LIMIT ?", (identity, limit)):
            print(relation)
    db.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("build", "query"))
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--text", default="")
    parser.add_argument("--direction", choices=("in", "out", "detail"), default="out")
    parser.add_argument("--limit", type=int, default=10)
    args = parser.parse_args()
    if args.command == "build":
        build(args.out.resolve())
    else:
        query(args.out.resolve(), args.text, args.direction, args.limit)
