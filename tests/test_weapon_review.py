"""Source classifier regression, independent from executable product tests."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools/sync_audit"))
from review import WEAPON_SHAPES, weapon_states


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--before", required=True, type=Path)
    parser.add_argument("--current", required=True, type=Path)
    parser.add_argument("--out", required=True, type=Path)
    args = parser.parse_args()
    old = args.before.read_text(encoding="utf-8-sig")
    current = args.current.read_text(encoding="utf-8-sig")
    assert set(weapon_states(old)["states"].values()) == {"original_defect_shape"}
    assert set(weapon_states(current)["states"].values()) == {"candidate_handled"}
    mutations = []
    for name, rule in WEAPON_SHAPES.items():
        for marker in rule["new"]:
            assert marker in current
            changed = current.replace(marker, "/* removed */")
            assert weapon_states(changed)["states"][name] == "unrecognized", (name, marker)
            mutations.append({"rule": name, "removed": marker, "state": "unrecognized"})
    assert set(weapon_states("")["states"].values()) == {"unrecognized"}
    assert weapon_states(current)["verificationCeiling"] == "source_evidence"
    result = {"command": sys.argv, "before": weapon_states(old), "current": weapon_states(current),
              "mutations": mutations, "passed": True, "productExecution": False,
              "inputs": [{"path": str(path.resolve()),
                          "sha256": hashlib.sha256(path.read_bytes()).hexdigest().upper()}
                         for path in (args.before, args.current, Path(__file__),
                                      Path(__file__).parents[1] / "tools/sync_audit/review.py")]}
    with args.out.open("x", encoding="utf-8") as stream:
        json.dump(result, stream, indent=2)
    print(json.dumps({"passed": True, "rules": len(WEAPON_SHAPES),
                      "mutations": len(mutations), "productExecution": False, "output": str(args.out)}))


if __name__ == "__main__":
    main()
