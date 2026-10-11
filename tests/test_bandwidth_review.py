"""Bounded source review and zero-wire-change checks, not executable product acceptance."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools/sync_audit"))
from review import BANDWIDTH_SHAPES, bandwidth_state


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--before", required=True, type=Path)
    parser.add_argument("--current", required=True, type=Path)
    parser.add_argument("--out", required=True, type=Path)
    args = parser.parse_args()
    read = lambda root: {name: (root / name).read_text(encoding="utf-8-sig") for name in BANDWIDTH_SHAPES}
    old, current = read(args.before), read(args.current)
    assert bandwidth_state(old)["state"] == "original_aggregate_only"
    assert bandwidth_state(current)["state"] == "candidate_handled"
    assert bandwidth_state({})["state"] == "unrecognized"
    mutations = []
    for name, markers in BANDWIDTH_SHAPES.items():
        for marker in markers:
            changed = dict(current)
            changed[name] = changed[name].replace(marker, "/* removed */")
            assert bandwidth_state(changed)["state"] == "unrecognized", (name, marker)
            mutations.append({"file": name, "removed": marker, "state": "unrecognized"})
    protocol = "EtgMultiplayerProtocol.cs"
    assert (args.before / protocol).read_bytes() == (args.current / protocol).read_bytes(), "wire changed"
    policy = "EtgMultiplayerTransportPolicy.cs"
    pattern = r"Row\((0x[0-9A-F]+), (ChannelId\.\w+), (DeliveryKind\.\w+), (TransportPolicySource\.\w+)"
    before_rows, after_rows = re.findall(pattern, old[policy]), re.findall(pattern, current[policy])
    assert len(before_rows) == 145 and before_rows == after_rows, "lane, delivery or opcode policy changed"
    result = {"command": sys.argv, "before": bandwidth_state(old), "current": bandwidth_state(current),
              "mutations": mutations, "passed": True, "productExecution": False,
              "protocolByteIdentical": True, "policyRowsUnchanged": len(before_rows),
              "inputs": [{"path": str(path.resolve()),
                          "sha256": hashlib.sha256(path.read_bytes()).hexdigest().upper()}
                         for path in [root / name for root in (args.before, args.current)
                                      for name in list(BANDWIDTH_SHAPES) + [protocol]]
                         + [Path(__file__), Path(__file__).parents[1] / "tools/sync_audit/review.py"]]}
    with args.out.open("x", encoding="utf-8") as stream:
        json.dump(result, stream, indent=2)
    print(json.dumps({"passed": True, "mutations": len(mutations), "productExecution": False,
                      "protocolByteIdentical": True, "output": str(args.out)}))


if __name__ == "__main__":
    main()
