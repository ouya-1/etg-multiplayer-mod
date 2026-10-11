"""Negative tests of the source projection verifier, not product or native evidence."""
import argparse
from pathlib import Path
import shutil

import test_player_shot_lease_review as review

PARSED_SOURCES = (
    "EtgMultiplayerPlayerShots.cs", "EtgMultiplayerProjectiles.cs", "EtgMultiplayerWorld.cs",
    "EtgMultiplayerMod.cs", "EtgMultiplayerIdentity.cs", "EtgMultiplayerSession.cs",
    "EtgMultiplayerCombat.cs", "EtgMultiplayerBlanks.cs",
)


def clone(after, target):
    target.mkdir()
    for filename in PARSED_SOURCES + ("PlayerShotProductPaths.cs",):
        shutil.copy2(after / filename, target / filename)
    manifest = review.load(after / "spans.json")
    for row in manifest["members"]:
        row["source"] = review.identity(target / Path(row["source"]["path"]).name)
    manifest["generated"] = review.identity(target / "PlayerShotProductPaths.cs")
    return manifest


def alter_generated(target, manifest, mode):
    path = target / "PlayerShotProductPaths.cs"
    text = path.read_text(encoding="utf-8-sig", newline="")
    encoded = text.encode("utf-16-le")
    member = {"missing-host-admission": "host-admission-5", "missing-full-dispatch": "HandlePacket",
              "missing-identity-label": "MsgIdentity", "missing-roster-label": "MsgRoster",
              "missing-heartbeat-label": "MsgHeartbeat", "missing-shape-preamble": "shape-preamble"}.get(
                  mode, "HandlePlayerShots")
    rows = [row for row in manifest["members"] if row["member"] == member]
    if mode.endswith("-label"):
        rows = [row for row in rows if row["kind"] == "shape-label"]
    review.require(len(rows) == 1, "Tamper source member must be unique")
    row = rows[0]
    start, length = row["generatedStart"], row["length"]
    fragment = encoded[start * 2:(start + length) * 2]
    if mode.startswith("missing-"):
        encoded = encoded[:start * 2] + encoded[(start + length) * 2:]
        manifest["members"].remove(row)
        for other in manifest["members"]:
            if other["generatedStart"] > start:
                other["generatedStart"] -= length
    elif mode == "duplicate-member":
        encoded = encoded[:start * 2] + fragment + encoded[start * 2:]
    elif mode == "modified-body":
        fragment_text = fragment.decode("utf-16-le")
        old = "return PlayerShotOwnerCurrent(lease);"
        review.require(fragment_text.count(old) == 1, "Tamper return anchor must be unique")
        replacement = "return true;".ljust(len(old))
        changed = fragment_text.replace(old, replacement).encode("utf-16-le")
        encoded = encoded[:start * 2] + changed + encoded[(start + length) * 2:]
    elif mode == "unlisted-code":
        extra = "private static bool Unlisted() { return true; }\n".encode("utf-16-le")
        encoded = encoded[:start * 2] + extra + encoded[start * 2:]
    else:
        raise ValueError("Unknown generated tamper mode: " + mode)
    path.write_text(encoded.decode("utf-16-le"), encoding="utf-8", newline="")
    manifest["generated"] = review.identity(path)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--before", type=Path, required=True)
    parser.add_argument("--after", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--identity-probe", action="store_true")
    args = parser.parse_args()
    before, after, out = (path.resolve() for path in (args.before, args.after, args.out))
    out.mkdir()
    dependencies = (Path(__file__), Path(review.__file__), review.SPAN_VERIFIER)
    for path in dependencies:
        shutil.copy2(path, out / path.name)
    result = {"status": "INCOMPLETE", "productExecution": False, "nativeUnityExecution": False,
              "checks": [], "before": str(before), "after": str(after),
              "identityProbe": args.identity_probe,
              "dependencies": [review.identity(path) for path in dependencies]}
    variant = ["-IdentityProbe"] if args.identity_probe else []
    try:
        for label, run in (("before", before), ("after", after)):
            output = out / (label + ".json")
            receipt = review.shell(review.SPAN_VERIFIER, ["-Run", run, "-Out", output] + variant,
                                   out / (label + ".log"))
            proof = review.load(output)
            review.require(proof["status"] == "PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE"
                           and proof["memberCount"] == len(proof["members"])
                           and proof["contractVersion"] == (2 if args.identity_probe else 1)
                           and proof["identityProbe"] is args.identity_probe, label + ": complete contract")
            result["checks"].append({"name": label + "-valid", "receipt": receipt,
                                     "result": review.identity(output)})
        cases = (
            ("missing-member", "Generated code differs from complete source projection."),
            ("missing-host-admission", "Generated code differs from complete source projection."),
            ("duplicate-member", "Generated code differs from complete source projection."),
            ("modified-body", "Generated code differs from complete source projection."),
            ("unlisted-code", "Generated code differs from complete source projection."),
            ("wrong-source", "Source span identity differs:"),
            ("wrong-offset", "Source span manifest differs:"),
            ("wrong-order", "Source span manifest differs:"),
            ("wrong-parser", "Source parser identity differs:"),
            ("wrong-generated-hash", "Generated source identity differs."),
        )
        if args.identity_probe:
            cases += tuple((name, "Generated code differs from complete source projection.") for name in (
                "missing-full-dispatch", "missing-identity-label", "missing-roster-label",
                "missing-heartbeat-label", "missing-shape-preamble"))
        for name, message in cases:
            target = out / name
            manifest = clone(after, target)
            if name.startswith("missing-") or name in ("duplicate-member", "modified-body", "unlisted-code"):
                alter_generated(target, manifest, name)
            elif name == "wrong-source":
                manifest["members"][0]["source"] = review.identity(target / "EtgMultiplayerWorld.cs")
            elif name == "wrong-offset":
                manifest["members"][0]["start"] += 1
            elif name == "wrong-order":
                manifest["members"][0], manifest["members"][1] = manifest["members"][1], manifest["members"][0]
            elif name == "wrong-parser":
                manifest["parser"][0]["sha256"] = "0" * 64
            elif name == "wrong-generated-hash":
                manifest["generated"]["sha256"] = "0" * 64
            review.write_json(target / "spans.json", manifest)
            review.write_json(target / "tamper-inputs.json",
                              [review.identity(path) for path in sorted(target.iterdir()) if path.is_file()])
            output = out / (name + ".json")
            log = out / (name + ".log")
            receipt = review.shell(review.SPAN_VERIFIER, ["-Run", target, "-Out", output] + variant,
                                   log, expected=1)
            review.require(message in log.read_text(encoding="utf-8-sig") and not output.exists(),
                           name + ": intended verifier rejection without a result")
            result["checks"].append({"name": name, "receipt": receipt,
                                     "inputs": review.identity(target / "tamper-inputs.json")})
            print("SPAN TAMPER REJECTED " + name, flush=True)
        for path in dependencies:
            review.require(review.digest(path) == review.digest(out / path.name), "Frozen verifier contract dependency")
        result["status"] = "PASS_VERIFIER_CONTRACT_NOT_PRODUCT_OR_NATIVE"
        print("PLAYER_SHOT_SPAN_CONTRACT " + str(out), flush=True)
    except Exception as error:
        result["failure"] = repr(error)
        raise
    finally:
        review.write_json(out / "result.json", result)


if __name__ == "__main__":
    main()
