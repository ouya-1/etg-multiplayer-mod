"""Prepare #520 actual-source CLR inputs; never compile or execute game code."""

import argparse
import json
import re
import subprocess
from pathlib import Path


def member(text, marker):
    start = text.index(marker)
    opening = text.index("{", start)
    depth = 0
    for position in range(opening, len(text)):
        if text[position] == "{":
            depth += 1
        elif text[position] == "}":
            depth -= 1
            if depth == 0:
                return text[start:position + 1]
    raise ValueError("Unbalanced member: " + marker)


def source_text(root, name, revision):
    if revision:
        return subprocess.run(
            ["git", "-C", str(root), "show", revision + ":src/" + name],
            check=True, capture_output=True, encoding="utf-8",
        ).stdout
    return (root / "src" / name).read_text(encoding="utf-8-sig")


def prepare(root, template, output, revision, mutation):
    world = source_text(root, "EtgMultiplayerWorldLoot.cs", revision)
    stats = source_text(root, "EtgMultiplayerStats.cs", revision)
    session = source_text(root, "EtgMultiplayerSession.cs", revision)
    lifecycle = source_text(root, "EtgMultiplayerLifecycle.cs", revision)
    protocol = source_text(root, "EtgMultiplayerProtocol.cs", revision)
    mod = source_text(root, "EtgMultiplayerMod.cs", revision)
    wire = source_text(root, "EtgMultiplayerStatsWire.cs", revision)
    if mutation == "no-client-sum":
        line = "if (values != null) value += values[4];"
        if world.count(line) != 1:
            raise ValueError("Client sum mutation site is not unique")
        world = world.replace(line, "", 1)
    elif mutation == "no-seat-remove":
        line = "                statsTable.Remove(slot);"
        if session.count(line) != 1:
            raise ValueError("Seat removal mutation site is not unique")
        session = session.replace(line, "", 1)
    selected = [
        member(world, "public static bool ClientWorldRewardGuard()"),
        member(stats, "private byte[] BuildPlayerStatsPacket("),
        member(stats, "private void AcceptPlayerStats("),
        member(session, "private void ReleaseDepartedSeat("),
        member(lifecycle, "private bool CoopSlotConnected("),
    ]
    if "public static float RoomRewardCoolness(" in world:
        selected.extend([
            member(world, "public static float RoomRewardCoolness("),
            member(world, "public static IEnumerable<CodeInstruction> RoomRewardCoolnessTranspiler("),
        ])
    constants = {
        "__PROTOCOL_REVISION__": re.search(r"public const byte Revision = (\d+);", protocol).group(1),
        "__MAGIC__": re.search(r"private const uint Magic = ([^;]+);", mod).group(1),
        "__MAX_PEERS__": re.search(r"private const int MaxPeers = (\d+);", mod).group(1),
        "__PEER_TIMEOUT__": re.search(r"private const float PeerTimeout = ([^;]+);", session).group(1),
        "__PRODUCT_MEMBERS__": "\n\n".join(selected),
    }
    harness = template.read_text(encoding="utf-8-sig")
    for token, value in constants.items():
        if harness.count(token) != 1:
            raise ValueError("Template token must occur once: " + token)
        harness = harness.replace(token, value)
    if re.search(r"__[A-Z_]+__", harness):
        raise ValueError("Unresolved template token")
    output.mkdir()
    (output / "RoomRewardCoolnessClr.cs").write_text(harness, encoding="utf-8", newline="\n")
    (output / "EtgMultiplayerStatsWire.cs").write_text(wire, encoding="utf-8", newline="\n")
    return {"source": str(root), "revision": revision or "working-tree",
            "mutation": mutation or "none", "members": len(selected),
            "boundary": "actual selected members and complete stats wire; PlayerStats getter, GameManager, Peer/PeerHandle and session context are test doubles"}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, required=True)
    parser.add_argument("--template", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--before-revision", required=True)
    options = parser.parse_args()
    root = options.repo.resolve()
    output = options.out.resolve()
    if not output.is_dir() or any(output.iterdir()):
        raise ValueError("Output must be an existing empty private directory")
    cases = {}
    for label, revision, mutation in [
        ("candidate", None, None),
        ("baseline", options.before_revision, None),
        ("no-client-sum", None, "no-client-sum"),
        ("no-seat-remove", None, "no-seat-remove"),
    ]:
        cases[label] = prepare(root, options.template, output / label, revision, mutation)
    (output / "inputs.json").write_text(json.dumps(cases, indent=2) + "\n", encoding="utf-8")
    print("PREPARED actual-source candidate, baseline and two targeted mutations; no compiler invoked")


if __name__ == "__main__":
    main()
