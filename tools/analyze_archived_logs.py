"""Read-only index of archived ETGM logs; window summaries are NOT per-frame samples."""
import argparse
import collections
import json
import re
from pathlib import Path

STAMP = re.compile(r"^(\d\d:\d\d:\d\d\.\d{3}) (.*)")
NUM = re.compile(r"\b([A-Za-z][A-Za-z0-9]*)=(-?\d+(?:\.\d+)?)")
KEEP = re.compile(r"^(FRAME-STATS|PROFILE|PERF\b|BURST-PLUGIN|STALL-|LINK\b|R3-|BOSS-|FLOOR-|RUN-|GEN-|COIN-|TABLE-|NPC-|SHRINE-|INTERACT|SEED|Steam |EtG Multiplayer|Session |Shared run|Map |Native floor|Floor )")
ERROR = re.compile(r"Exception|\bERROR\b|\bFAIL(?:ED)?\b|\bfailed\b|\bfailure\b|\btimeout\b", re.I)


def scan(path, root, target):
    initial = path.stat()
    sizes, counts = collections.Counter(), collections.Counter()
    error_types = collections.Counter()
    examples = {}
    rows, errors = [], []
    first = last = None
    total = 0
    timestamped = 0
    scene = "unknown"
    link = "unknown"
    number = 0
    with path.open("rb") as stream:
        for number, raw in enumerate(stream, 1):
            total += len(raw)
            line = raw.decode("utf-8-sig", errors="replace").rstrip("\r\n")
            match = STAMP.match(line)
            stamp, body = match.groups() if match else (None, line)
            if stamp:
                first = first or stamp
                last = stamp
                timestamped += 1
            category = body.split(maxsplit=1)[0] if body else "<blank>"
            if not stamp:
                category = "<continuation>"
            counts[category] += 1
            sizes[category] += len(raw)
            examples.setdefault(category, {"line": number, "time": stamp, "text": body[:650]})
            if body.startswith("[diag]"):
                m = re.search(r"\bscene=([^,]+)", body)
                if m:
                    scene = m[1]
                m = re.search(r"\blink=([^,]+)", body)
                if m:
                    link = m[1]
            if KEEP.match(body) or (stamp and ERROR.search(body) and not body.startswith("[diag]")):
                rows.append({"line": number, "time": stamp, "category": category,
                             "sceneAtLastDiag": scene, "linkAtLastDiag": link, "text": body,
                             "values": {k: float(v) for k, v in NUM.findall(body)}})
            if ERROR.search(body) and not body.startswith("[diag]"):
                # This is a search hit, not an assertion of runtime failure; includes hook descriptions.
                key = re.sub(r"\b\d+(?:\.\d+)?\b", "#", body)[:180]
                error_types[key] += 1
                if error_types[key] <= 2:
                    errors.append({"line": number, "time": stamp, "text": body[:1600]})
    final = path.stat()
    if (initial.st_size, initial.st_mtime_ns) != (final.st_size, final.st_mtime_ns) or total != initial.st_size:
        raise RuntimeError(f"Archive changed while scanning: {path}")
    relative = path.relative_to(root)
    entry_directory = target / "entries" / relative
    entry_directory.mkdir(parents=True, exist_ok=True)
    rows_file = entry_directory / "rows.json"
    errors_file = entry_directory / "errors.json"
    rows_file.write_text(json.dumps(rows, ensure_ascii=False, indent=2), encoding="utf-8")
    errors_file.write_text(json.dumps(errors, ensure_ascii=False, indent=2), encoding="utf-8")
    assert sum(counts.values()) == number and sum(sizes.values()) == total
    return {"path": str(relative), "bytes": total, "lines": number,
            "rowsFile": rows_file.relative_to(target).as_posix(),
            "errorsFile": errors_file.relative_to(target).as_posix(),
            "timestampedLines": timestamped, "first": first, "last": last,
            "categories": [{"name": k, "bytes": sizes[k], "lines": counts[k], "example": examples[k]}
                           for k in sorted(sizes, key=sizes.get, reverse=True)],
            "errorSearchCounts": error_types.most_common(25), "selectedRows": len(rows)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=False)
    files = sorted(path for path in args.root.rglob("*.log") if path.is_file())
    if not files:
        raise RuntimeError("No .log inputs")
    results = [scan(p, args.root, args.output) for p in files]
    report = {"root": str(args.root.resolve()), "files": results,
              "totalBytes": sum(r["bytes"] for r in results), "totalLines": sum(r["lines"] for r in results),
              "limits": ["HH:mm:ss only; archive directory date is not a per-event date",
                         "FRAME-STATS is an overlapping rolling window, not independent frame samples",
                         "PROFILE is conditionally emitted; absent reports are not missing zero-cost frames",
                         "scene/link are only latest diag observations; no exact combat/intro phase inference",
                         "Error keyword hits require manual classification; no inferred packet loss from lost=-"]}
    (args.output / "inventory.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    short = ["# Archive inventory (MiB = bytes / 1048576)", ""]
    for r in results:
        short.append(f"{r['path']}: {r['bytes']/1048576:.2f} MiB, {r['lines']} lines, {r['first']} .. {r['last']}")
        short += [f"  {x['name']}: {x['lines']} lines, {x['bytes']/1048576:.2f} MiB ({100*x['bytes']/r['bytes']:.2f}%)"
                  for x in r["categories"][:8]]
    short.append(f"TOTAL {len(results)} files, {report['totalBytes']} bytes, {report['totalLines']} lines")
    (args.output / "inventory.txt").write_text("\n".join(short) + "\n", encoding="utf-8")
    print(args.output)


if __name__ == "__main__":
    main()
