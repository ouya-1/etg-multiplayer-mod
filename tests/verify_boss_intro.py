"""Checks rendered child observations, not merely boss phase or root animation."""
import argparse
import csv
import json
from pathlib import Path


def table(path):
    with Path(path).open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream, delimiter="\t"))


def verify(run):
    run = Path(run)
    errors = []
    report = {"status": "FAIL", "errors": errors, "roles": {}, "children": {}}
    rows = {}
    for role in "ABCD":
        frames = [r for r in table(run / role / "promo-frames.tsv") if r["beat"] == "boss-entry"]
        rows[role] = table(run / role / "promo-intro.tsv")
        gaps = [(int(b["utcTicks"]) - int(a["utcTicks"])) / 1e7 for a, b in zip(frames, frames[1:])]
        max_gap = max(gaps, default=0)
        read_ms = max((float(r["readMs"]) for r in frames), default=0)
        report["roles"][role] = {"frames": len(frames), "maxGapSeconds": max_gap, "maxReadMs": read_ms}
        if len(frames) < 60 or max_gap > 0.20 or read_ms > 200:
            errors.append(role + ": incomplete/stalled intro capture")
    paths = sorted({r["path"] for r in rows["A"] if int(r.get("childSequence", 0)) > 0})
    if not paths:
        errors.append("No host child-channel observations")
    for path in paths:
        host = [r for r in rows["A"] if r["path"] == path]
        wire = {r["childSequence"]: r for r in host if int(r.get("childSequence", 0)) > 0}
        active = [r for r in host if r["intro"] == "1" and r["visible"] == "1"]
        host_sprites = {r["sprite"] for r in active}
        item = {"hostVisibleSprites": sorted(host_sprites), "clients": {}}
        report["children"][path] = item
        for role in "BCD":
            samples = [r for r in rows[role] if r["path"] == path and int(r.get("childSequence", 0)) > 0]
            matches = 0
            bad = 0
            for sample in samples:
                if sample["childVisible"] != sample["visible"]:
                    bad += 1
                if sample["visible"] == "1" and sample["childSprite"] != sample["sprite"]:
                    bad += 1
                authority = wire.get(sample["childSequence"])
                if authority:
                    matches += 1
                    if (sample["childSprite"], sample["childVisible"]) != (
                            authority["childSprite"], authority["childVisible"]):
                        bad += 1
            seen = {r["sprite"] for r in samples if r["intro"] == "1" and r["visible"] == "1"}
            item["clients"][role] = {"samples": len(samples), "matchedPackets": matches,
                                     "mismatches": bad, "visibleSprites": sorted(seen)}
            if not samples or matches < 20 or bad:
                errors.append(role + ": child packet/render mismatch " + path)
            if host_sprites and not seen:
                errors.append(role + ": missing visible child " + path)
            if len(host_sprites) >= 3 and len(seen & host_sprites) < max(3, len(host_sprites) * 0.7):
                errors.append(role + ": frozen/incomplete child animation " + path)
    report["status"] = "FAIL" if errors else "PASS"
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--run", required=True)
    args = parser.parse_args()
    result = verify(args.run)
    output = json.dumps(result, indent=2)
    (Path(args.run) / "boss-intro-verdict.json").write_text(output + "\n", encoding="utf-8")
    print(output)
    raise SystemExit(result["status"] != "PASS")
