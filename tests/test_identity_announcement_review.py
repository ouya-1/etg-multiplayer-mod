"""Independent identity/roster product-path evidence; no native execution."""
import argparse
import os
from pathlib import Path
import shutil
import sys

import test_player_shot_lease_review as base

IDENTITY = "EtgMultiplayerIdentityAnnouncements.cs"
SESSION = "EtgMultiplayerSession.cs"
CHANGED = {SESSION, "EtgMultiplayerIdentity.cs", "EtgMultiplayerMod.cs", "EtgMultiplayerProtocol.cs"}
PRODUCT = base.SOURCES + (base.LEASE, IDENTITY)
CHECKS = 73
MUTANTS = (
    ("duplicate-sequence", IDENTITY, None,
     "unchecked((int)(candidate.sequence - previous.sequence)) > 0",
     "unchecked((int)(candidate.sequence - previous.sequence)) >= 0",
     "conflicting duplicate identity cannot change character"),
    ("sequence-wrap", IDENTITY, None,
     "unchecked((int)(candidate.sequence - previous.sequence)) > 0",
     "candidate.sequence > previous.sequence",
     "identity sequence wraps without accepting pre-wrap replay"),
    ("binding-order", IDENTITY, None, "if (candidate.binding < previous.binding) return false;", "",
     "unretired lower binding still cannot replace a newer incarnation"),
    ("retired-binding", IDENTITY, None,
     "if (candidate.binding <= retiredIdentityBindings[candidate.slot]) return false;", "",
     "current roster and sequence cannot revive a retired binding"),
    ("participant-binding", IDENTITY, None,
     "if (candidate.participant != previous.participant) return false;", "",
     "same binding cannot name a different participant"),
    ("context-wire", IDENTITY, None, "cursor == null || cursor.wire != wireSessionId", "cursor == null",
     "identity replacement cannot cross callback wire"),
    ("context-epoch", IDENTITY, None, "|| cursor.epoch != (sessionStarted ? sessionEpoch : 0u)", "",
     "identity replacement cannot cross callback epoch"),
    ("context-slot", IDENTITY, None, "|| cursor.localSlot != mySlot", "",
     "identity replacement cannot cross callback local-slot"),
    ("context-local-binding", IDENTITY, None, "|| cursor.localBinding != localOriginBinding", "",
     "identity replacement cannot cross callback local-binding"),
    ("context-host", IDENTITY, None, "!cursor.host.Equals(manualPeer) || cursor.localBinding != localOriginBinding",
     "cursor.localBinding != localOriginBinding", "identity replacement cannot cross callback host"),
    ("context-source", IDENTITY, None, "|| !object.ReferenceEquals(source, cursor.source)", "",
     "identity fanout stops on callback source-replacement"),
    ("source-content", IDENTITY, None, "&& source.contentVerified", "",
     "host rejects identity content before apply or relay"),
    ("source-recovery", IDENTITY, None, "&& !source.recoveryRequired", "",
     "host rejects identity recovery before apply or relay"),
    ("producer-binding", "EtgMultiplayerIdentity.cs", "BuildIdentityPacket",
     "binding = LocalOriginBinding();", "binding = IsClient ? 10u : LocalOriginBinding();",
     "client producer uses its granted local binding"),
    ("canonical-slot", IDENTITY, None, "int slot = IsClient ? packet[5] : source.assignedSlot;",
     "int slot = packet[5];", "host canonicalizes identity slot from accepted connection"),
    ("wire-admission", IDENTITY, None, "|| ReadParticipantId(packet, 28) != wireSessionId", "",
     "host rejects identity wire before apply or relay"),
    ("exact-length", IDENTITY, None, "packet.Length == IdentityAnnouncementSize",
     "packet.Length >= IdentityAnnouncementSize", "identity exact shape rejects long"),
    ("protocol", IDENTITY, None, "packet[7] == ProtocolRevision && ", "",
     "identity exact shape rejects revision"),
    ("roster-wire", SESSION, "ApplyRoster", "|| ReadParticipantId(packet, 24) != wireSessionId", "",
     "roster from another wire cannot retire a current owner"),
    ("roster-conflict", SESSION, "ApplyRoster",
     "|| (revision == lastRosterRevision && packet[6] != identityRosterMask)", "",
     "conflicting same-revision roster cannot retire an admitted identity"),
    ("roster-reentry", SESSION, "ApplyRoster",
     """if (!IsClient || wireSessionId != wire || !manualPeer.Equals(host)
                    || mySlot != localSlot || localOriginBinding != localBinding
                    || (sessionStarted ? sessionEpoch : 0u) != epoch
                    || !object.ReferenceEquals(identityRosterLease, lease)
                    || !peers.TryGetValue(host, out currentSource)
                    || !object.ReferenceEquals(currentSource, rosterSource)) return;""", "",
     "old roster cleanup cannot erase callback roster in same wire"),
    ("fanout-owner", IDENTITY, None, "if (!IdentityAnnouncementCurrent(cursor)) return;", "",
     "identity fanout stops on callback source"),
    ("fanout-recipient", IDENTITY, None, "|| !object.ReferenceEquals(current, recipient)", "",
     "identity fanout stops on callback recipient"),
    ("registered-cursor", IDENTITY, None,
     "&& object.ReferenceEquals(identityAnnouncements[cursor.slot], cursor)", "",
     "lobby reset callback cannot overwrite or relay an older identity"),
    ("retirement-entry", SESSION, "RemoveRemotePlayer", "RetireRemoteIdentity(slot, removed);", "",
     "current roster and sequence cannot revive a retired binding"),
    ("client-pose", SESSION, "ApplyEnvelopedRemotePose",
     "|| !RemoteIdentityAdmitted(slot, envelope.OriginBindingId, player)", "",
     "roster placeholder does not admit a pose before a new identity"),
    ("host-pose", SESSION, "ApplyEnvelopedRemotePose",
     "|| !RemoteIdentityAdmitted(connection.assignedSlot, connection.originBinding, remote)", "",
     "host heartbeat placeholder cannot admit a pose before identity"),
)


def read_run(directory, out, name, failure, source, has_identity):
    result = base.read_run(directory, out, name, failure, source, True,
                           identity_probe=True, has_identity=has_identity, checks=CHECKS)
    spans = base.load(Path(result["spans"]["path"]))
    base.require(spans["identityProbe"] is True and spans["memberCount"] == (141 if has_identity else 140),
                 f"{name}: complete identity projection variant")
    return result


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "after", "source-before", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    before, after, source_before, build, out = (path.resolve() for path in
        (args.before, args.after, args.source_before, args.build, args.out))
    out.mkdir()
    dependencies = (Path(__file__).resolve(), Path(base.__file__).resolve(), base.SPAN_VERIFIER)
    for path in dependencies:
        shutil.copy2(path, out / path.name)
    result = {
        "status": "INCOMPLETE", "nativeUnityExecution": False, "harmonyExecution": False,
        "mutations": [], "dependencies": [base.identity(path) for path in dependencies],
        "invocation": {"argv": sys.argv, "cwd": str(Path.cwd()), "windir": os.environ["WINDIR"],
                       "python": base.identity(Path(sys.executable)), "powershell": base.identity(base.PWSH),
                       "before": str(before), "after": str(after), "sourceBefore": str(source_before),
                       "build": str(build), "out": str(out)},
    }
    try:
        previous = base.load(source_before.parent / "result.json")
        base.require(previous["status"] == "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
                     and previous["wholeBuild"]["sourceFreeze"] == base.identity(source_before / "inputs.json"),
                     "Previously reviewed complete baseline freeze")
        baseline = base.load(source_before / "inputs.json")
        base.require(len(baseline) == 282, "Baseline freeze source count")
        for row in baseline:
            path = Path(row["snapshot"]["path"])
            base.require(path.parent == source_before and row["snapshot"] == base.identity(path)
                         and row["source"]["sha256"] == base.digest(path), "Baseline frozen source " + str(path))
        left = read_run(before, out, "before", True, source_before, False)
        right = read_run(after, out, "after", False, base.PROJECT / "src", True)
        result["before"], result["after"] = left, right
        base.require(left["caseNames"] == right["caseNames"] and left["compiler"] == right["compiler"],
                     "Matched before/after case order and compiler")
        base.require(len(left["failures"]) == 54, "Exact baseline counterexample count")
        base.require(set(right["inputs"]) == set(left["inputs"]) | {IDENTITY}
                     and {name for name in left["inputs"] if left["inputs"][name] != right["inputs"][name]} == CHANGED,
                     "Exact source changes with identical fixture and runner")
        result["wholeBuild"] = base.verify_whole_build(
            build, source_before, right, out, expected_count=283, baseline_count=282,
            added=IDENTITY, changed=CHANGED, tested=PRODUCT)
        base.require(result["wholeBuild"]["compiler"]["sha256"] == right["compiler"]["sha256"],
                     "Product and whole build compiler binary")
        spans = base.load(after / "spans.json")
        for name, filename, member, old, new, counterexample in MUTANTS:
            source = out / ("source-" + name)
            source.mkdir()
            for item in PRODUCT:
                shutil.copy2(after / item, source / item)
            change = base.mutate(source / filename, member, old, new, spans)
            run = out / ("mutant-" + name)
            receipt = base.shell(base.PROJECT / "tests/test_player_shot_lease.ps1",
                                 ["-Source", source, "-Out", run, "-IdentityProbe", "-ExpectFailure"],
                                 out / (name + ".log"))
            reviewed = read_run(run, out, name, True, source, True)
            base.require(reviewed["caseNames"] == right["caseNames"] and reviewed["compiler"] == right["compiler"],
                         f"{name}: identical case order and compiler")
            base.require({item for item in right["inputs"] if reviewed["inputs"][item] != right["inputs"][item]}
                         == {filename}, f"{name}: exactly one changed source")
            base.require("FAIL " + counterexample in reviewed["failures"], f"{name}: intended product counterexample")
            result["mutations"].append({"name": name, "change": change, "source": base.identity(source / filename),
                                        "receipt": receipt, "review": reviewed})
            print("IDENTITY MUTATION REJECTED " + name, flush=True)
        for path in dependencies:
            base.require(base.digest(path) == base.digest(out / path.name), "Frozen verifier dependency " + path.name)
        result["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
        print("IDENTITY_ANNOUNCEMENT_REVIEW " + str(out), flush=True)
    except Exception as error:
        result["failure"] = repr(error)
        raise
    finally:
        base.write_json(out / "result.json", result)


if __name__ == "__main__":
    main()
