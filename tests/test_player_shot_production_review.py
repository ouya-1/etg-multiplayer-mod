"""Verify bounded shot production, exact integration projections and compiled faults."""
import argparse
import copy
import os
from pathlib import Path
import re
import shutil
import sys

import test_player_shot_lease_review as base

PROJECT = base.PROJECT
SHOTS = "EtgMultiplayerPlayerShots.cs"
PRODUCTION = "EtgMultiplayerPlayerShotProduction.cs"
ORIGINAL = (SHOTS, base.LEASE, "EtgMultiplayerProtocol.cs",
            "EtgMultiplayerReliableStream.cs", "EtgMultiplayerTransportPolicy.cs")
PRODUCT = ORIGINAL + (PRODUCTION,)
SUPPORT = ("test_player_shot_production.ps1", "PlayerShotProductionTests.cs")
LIBRARIES = ("0Harmony.dll", "Mono.Cecil.dll", "MonoMod.RuntimeDetour.dll", "MonoMod.Utils.dll")
CORE = PROJECT.parent / "BepInEx/core"
CHECKS = 74
BASELINE_FAILURES = 57
BOUNDARY = "fixture native objects, resource database, identity registry, transport admission, clock and network DTO"


def verify_inputs(directory, manifest, source, products, support, libraries=()):
    names = set(products + support + libraries)
    base.require(len(manifest) == len(names)
                 and {Path(row["snapshot"]).name for row in manifest} == names,
                 "Exact frozen input set")
    for row in manifest:
        path = Path(row["snapshot"])
        root = PROJECT / "tests" if path.name in support else CORE if path.name in libraries else source
        base.require(path.parent == directory and Path(row["source"]) == root / path.name
                     and base.digest(path) == row["sha256"] == base.digest(root / path.name),
                     "Current and frozen input identity " + path.name)
    return {name: base.digest(directory / name) for name in names}


def read_run(directory, name, source, failure, production, *, result=None, manifest=None, lines=None):
    result = base.load(directory / "result.json") if result is None else result
    manifest = base.load(directory / "inputs.json") if manifest is None else manifest
    products = PRODUCT if production else ORIGINAL
    inputs = verify_inputs(directory, manifest, source, products, SUPPORT, LIBRARIES)
    base.require(result["status"] == "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
                 and result["compileExit"] == 0 and result["testExit"] == int(failure)
                 and result["expectedFailure"] is failure and result["nativeUnityExecution"] is False
                 and result["harmonyExecution"] is False and result["codecRevision"] == 241
                 and result["projection"] == "none; complete product source files"
                 and result["boundary"] == BOUNDARY
                 and Path(result["source"]) == source and Path(result["out"]) == directory,
                 name + ": explicit execution and substitute boundary")
    protocol = (directory / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")
    base.require(re.findall(r"public const byte Revision = (\d+);", protocol) == ["130"],
                 name + ": explicit unchanged product wire revision")
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    executable = directory / "player-shot-production.exe"
    compiled = products + ("PlayerShotProductionTests.cs",)
    command = [str(compiler), "/nologo", "/utf8output", "/langversion:5", "/optimize-",
               f"/out:{executable}", f"/reference:{directory / '0Harmony.dll'}",
               *(str(directory / item) for item in compiled)]
    compiler_identity = {"path": str(compiler), "sha256": base.digest(compiler)}
    base.require(result["compileCommand"] == command and result["compiler"] == compiler_identity,
                 name + ": exact compiler command and binary")
    base.require(result["compiledInputs"] == [base.identity(directory / item) for item in compiled]
                 and result["executable"] == base.identity(executable),
                 name + ": complete compiled inputs and executable")
    if lines is None:
        lines = (directory / "test.log").read_text(encoding="utf-8-sig").splitlines()
    cases = [line for line in lines if line.startswith(("PASS ", "FAIL "))]
    failures = [line for line in cases if line.startswith("FAIL ")]
    names = [line[5:].split(" :: ", 1)[0] for line in cases]
    fixture = (directory / "PlayerShotProductionTests.cs").read_text(encoding="utf-8-sig")
    declared = re.findall(r'^\s+Case\("([^"]+)", delegate', fixture, re.MULTILINE)
    base.require(len(cases) == result["checks"] == CHECKS and len(set(names)) == CHECKS
                 and names == declared, name + ": exact ordered declared cases")
    summary = [line for line in lines if line.startswith("PLAYER-SHOT-PRODUCTION ")]
    base.require(summary == result["summary"] == [
                     f"PLAYER-SHOT-PRODUCTION checks={CHECKS} failures={len(failures)} native=fixture harmony=0 unity=0"]
                 and failures == result["failures"] and bool(failures) is failure,
                 name + ": exact summary and preserved counterexamples")
    return {
        "result": base.identity(directory / "result.json"), "manifest": base.identity(directory / "inputs.json"),
        "log": base.identity(directory / "test.log"), "compileLog": base.identity(directory / "compile.log"),
        "compiler": compiler_identity, "executable": result["executable"], "inputs": inputs,
        "checks": CHECKS, "caseNames": names, "failures": failures,
        "failureNames": [line[5:].split(" :: ", 1)[0] for line in failures],
    }


def verify_contract_checks(directory):
    result = base.load(directory / "result.json")
    manifest = base.load(directory / "inputs.json")
    lines = (directory / "test.log").read_text(encoding="utf-8-sig").splitlines()
    cases = (
        ("native-claim", lambda data, rows, log: data.update(nativeUnityExecution=True)),
        ("harmony-claim", lambda data, rows, log: data.update(harmonyExecution=True)),
        ("boundary-erased", lambda data, rows, log: data.update(boundary="native")),
        ("wrong-fixture-codec", lambda data, rows, log: data.update(codecRevision=130)),
        ("failure-wrapper-masquerade", lambda data, rows, log: data.update(expectedFailure=True)),
        ("compiler-input-omission", lambda data, rows, log: data["compiledInputs"].pop()),
        ("compiler-command-extra", lambda data, rows, log: data["compileCommand"].append("/unsafe")),
        ("executable-hash", lambda data, rows, log: data["executable"].update(sha256="0" * 64)),
        ("manifest-omission", lambda data, rows, log: rows.pop()),
        ("manifest-duplicate", lambda data, rows, log: rows.append(copy.deepcopy(rows[0]))),
        ("manifest-source", lambda data, rows, log: rows[0].update(source=str(PROJECT / "wrong.cs"))),
        ("case-omission", lambda data, rows, log: log.pop(0)),
        ("case-duplicate", lambda data, rows, log: log.append(log[0])),
        ("summary-duplicate", lambda data, rows, log: log.append(log[-1])),
        ("wrong-check-count", lambda data, rows, log: data.update(checks=1)),
    )
    rejected = []
    for name, mutate in cases:
        data, rows, log = copy.deepcopy(result), copy.deepcopy(manifest), list(lines)
        mutate(data, rows, log)
        try:
            read_run(directory, name, PROJECT / "src", False, True, result=data, manifest=rows, lines=log)
        except ValueError as error:
            rejected.append({"name": name, "rejection": str(error)})
        else:
            raise ValueError("Verifier accepted corrupted evidence: " + name)
    return rejected


def read_control(directory, out, name, identity_probe):
    source = PROJECT / "src"
    result = base.load(directory / "result.json")
    products = base.SOURCES + (base.LEASE, PRODUCTION)
    support = base.SUPPORT
    if identity_probe:
        products += ("EtgMultiplayerIdentityAnnouncements.cs",)
        support += ("IdentityAnnouncementTests.cs",)
    inputs = verify_inputs(directory, base.load(directory / "inputs.json"), source, products, support)
    base.require(result["status"] == "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
                 and result["compileExit"] == result["testExit"] == 0
                 and result["expectedFailure"] is False and result["hasLease"] is True
                 and result["hasProduction"] is True and result["hasIdentity"] is True
                 and result["identityProbe"] is identity_probe and result["nativeUnityExecution"] is False
                 and result["harmonyExecution"] is False
                 and Path(result["source"]) == source and Path(result["out"]) == directory,
                 name + ": exact integration variant and boundary")
    compiled = ["PlayerShotProductPaths.cs", "EtgMultiplayerProtocol.cs",
                "EtgMultiplayerReliableStream.cs", "PlayerShotLeaseTests.cs", base.LEASE, PRODUCTION]
    defines = ["PLAYER_SHOT_LEASE", "PLAYER_SHOT_PRODUCTION"]
    if identity_probe:
        compiled += ["IdentityAnnouncementTests.cs", "EtgMultiplayerIdentityAnnouncements.cs"]
        defines += ["IDENTITY_ANNOUNCEMENT_PROBE", "IDENTITY_ANNOUNCEMENT_WIRE"]
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    executable = directory / "PlayerShotLeaseTests.exe"
    command = [str(compiler), "/nologo", "/utf8output", "/langversion:5", f"/out:{executable}",
               *(str(directory / item) for item in compiled), "/define:" + ";".join(defines)]
    compiler_identity = {"path": str(compiler), "sha256": base.digest(compiler)}
    base.require(result["compileCommand"] == command and result["compiler"] == compiler_identity
                 and result["compiledInputs"] == [base.identity(directory / item) for item in compiled]
                 and result["executable"] == base.identity(executable), name + ": exact compilation identities")
    lines = (directory / "test.log").read_text(encoding="utf-8-sig").splitlines()
    cases = [line for line in lines if line.startswith(("PASS ", "FAIL "))]
    checks = 80 if identity_probe else 61
    prefix = "IDENTITY-ANNOUNCEMENT" if identity_probe else "PLAYER-SHOT-LEASE"
    base.require(len(cases) == result["checks"] == checks and len(set(cases)) == checks
                 and all(line.startswith("PASS ") for line in cases) and result["failures"] == []
                 and [line for line in lines if line.startswith(prefix + " ")] == result["summary"]
                 == [f"{prefix} checks={checks} failures=0"], name + ": complete passing integration cases")
    if identity_probe:
        base.require("PASS production uses distinct physical and admitted host objects" in cases
                     and "PASS actual identity admission reaches the bounded producer scheduler" in cases
                     and "PASS identity-admitted production crosses the actual envelope and host dispatch" in cases,
                     name + ": actual identity through production and outer dispatch")
    span_path = out / (name + "-spans.json")
    span_args = ["-Run", directory, "-Out", span_path] + (["-IdentityProbe"] if identity_probe else [])
    receipt = base.shell(base.SPAN_VERIFIER, span_args, out / (name + "-spans.log"))
    spans = base.load(span_path)
    parser = [PROJECT / "tools/sync_audit/bin/Debug/net8.0" / filename for filename in
              ("Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll")]
    base.require(spans["status"] == "PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE"
                 and spans["contractVersion"] == (2 if identity_probe else 1)
                 and spans["identityProbe"] is identity_probe
                 and spans["memberCount"] == len(spans["members"])
                 and spans["verifier"] == base.identity(base.SPAN_VERIFIER)
                 and spans["manifest"] == base.identity(directory / "spans.json")
                 and spans["generated"] == base.identity(directory / "PlayerShotProductPaths.cs")
                 and spans["parser"] == [base.identity(path) for path in parser],
                 name + ": exact independently reconstructed source projection")
    return {"result": base.identity(directory / "result.json"), "manifest": base.identity(directory / "inputs.json"),
            "log": base.identity(directory / "test.log"), "compileLog": base.identity(directory / "compile.log"),
            "compiler": compiler_identity, "executable": result["executable"], "inputs": inputs,
            "checks": checks, "caseNames": [line[5:] for line in cases], "spans": base.identity(span_path),
            "memberCount": spans["memberCount"], "spanReceipt": receipt, "parser": spans["parser"]}


def mutate_file(path, changes):
    original = path.read_bytes()
    modified = original
    evidence = []
    for old, new in changes:
        candidates = [(old.encode("utf-8"), new.encode("utf-8"))]
        if "\n" in old:
            candidates.append((old.replace("\n", "\r\n").encode("utf-8"),
                               new.replace("\n", "\r\n").encode("utf-8")))
        matches = [(left, right) for left, right in candidates if modified.count(left) == 1]
        base.require(len(matches) == 1, f"Unique byte-preserving mutation anchor: {path.name}: {old}")
        left, right = matches[0]
        evidence.append({"old": old, "new": new, "byteOffset": modified.index(left),
                         "oldBytes": len(left), "newBytes": len(right)})
        modified = modified.replace(left, right, 1)
    base.require(modified != original, "Mutation must change source bytes")
    path.write_bytes(modified)
    return evidence


MUTANTS = (
    ("datagram-budget", PRODUCTION, (("PlayerShotSendBudget = 12;", "PlayerShotSendBudget = 24;"),),
     "host-fanout-counts-datagrams"),
    ("capture-budget", PRODUCTION, (("PlayerShotCaptureBudget = 128;", "PlayerShotCaptureBudget = 256;"),),
     "capture-native-admission-budget"),
    ("local-capacity", PRODUCTION, (("PlayerShotLocalCapacity = 1024;", "PlayerShotLocalCapacity = 4096;"),),
     "live-admission-capacity"),
    ("queued-deadline", PRODUCTION, (("PlayerShotQueuedPoseLifetime = 0.75f;", "PlayerShotQueuedPoseLifetime = 1f;"),),
     "relay-queued-age-exclusive"),
    ("terminal-unsent-expiry", PRODUCTION,
     (("if (!target.retired && (!target.endSent || now - target.firstEndAt < PlayerShotEndRepeatWindow))",
       "if (!target.retired && now - entry.replayUntil < PlayerShotEndRepeatWindow)"),),
     "blocked-terminal-survives-one-second"),
    ("terminal-repeat-renewal", PRODUCTION,
     (("if (!targets[i].endSent) targets[i].firstEndAt = now;", "targets[i].firstEndAt = now;"),),
     "duplicate-relay-end-does-not-renew-window"),
    ("clear-reuses-ids", PRODUCTION,
     (("playerShotProductionContext = null;\n            // ID exhaustion", "playerShotProductionContext = null;\n            nextPlayerShotId = 0;\n            // ID exhaustion"),),
     "id-exhaustion-survives-state-clear"),
    ("player-change-reuses-ids", PRODUCTION,
     (("if (playerShotIdNamespace != null && !SamePlayerShotIdNamespace(playerShotIdNamespace, context))",
       "if (playerShotIdNamespace != null)"),), "same-binding-player-change-does-not-reuse-id"),
    ("floor-keeps-exhaustion", PRODUCTION, (("&& a.floor == b.floor && a.slot == b.slot && a.binding == b.binding;",
                                           "&& a.slot == b.slot && a.binding == b.binding;"),),
     "id-new-floor-new-namespace"),
    ("binding-keeps-exhaustion", PRODUCTION, (("&& a.floor == b.floor && a.slot == b.slot && a.binding == b.binding;",
                                             "&& a.floor == b.floor && a.slot == b.slot;"),),
     "new-binding-allows-new-id-namespace"),
    ("id-remapped-at-exhaustion", SHOTS,
     (("shot.frame.id = ++nextPlayerShotId;", "shot.frame.id = nextPlayerShotId == uint.MaxValue - 1 ? 1u : ++nextPlayerShotId;"),),
     "id-exhaustion-does-not-wrap"),
    ("local-participant", PRODUCTION, (("|| context.binding != LocalOriginBinding() || context.participant != participantId",
                                        "|| context.binding != LocalOriginBinding()"),),
     "local-participant-retirement"),
    ("local-player", PRODUCTION,
     (("|| !ReferenceEquals(context.player, GameManager.Instance.PrimaryPlayer)", "|| false"),),
     "callback-player-replacement"),
    ("transport-admission", PRODUCTION, (("context.slot <= MaxPeers && TransportReady", "context.slot <= MaxPeers"),),
     "capture-client-transport-admission"),
    ("local-recovery", PRODUCTION, (("&& !ClientRecoveryBlocked && context.hostHandle.Equals(manualPeer)",
                                    "&& context.hostHandle.Equals(manualPeer)"),),
     "local-capture-recovery-barrier"),
    ("physical-identity-conflation", PRODUCTION, (("host = host, hostIdentity = identity", "host = identity, hostIdentity = identity"),),
     "client-separated-host-identity"),
    ("host-identity-admission", PRODUCTION,
     (("&& RemoteIdentityAdmitted(0, context.hostBinding, identity)", ""),
      ("&& RemoteIdentityAdmitted(0, target.identityBinding, identity)", "")),
     "client-host-identity-not-admitted"),
    ("host-physical-generation", PRODUCTION,
     (("&& host.connectionGeneration == context.hostGeneration", ""),
      ("&& target.peer.connectionGeneration == target.generation", "")),
     "client-separated-host-physical-generation"),
    ("host-physical-participant", PRODUCTION,
     (("&& host.participantId == context.hostTransportParticipant", ""),
      ("&& target.peer.participantId == target.participant", "")),
     "client-separated-host-physical-participant"),
    ("host-identity-object", PRODUCTION,
     (("ReferenceEquals(identity, context.hostIdentity)", "true"),
      ("ReferenceEquals(identity, target.identity)", "true")),
     "client-separated-host-identity-object"),
    ("target-generation", PRODUCTION, (("&& target.peer.connectionGeneration == target.generation", ""),),
     "target-generation-fence"),
    ("target-binding", PRODUCTION, (("&& target.peer.originBinding == target.binding", ""),),
     "target-binding-fence"),
    ("target-handle", PRODUCTION,
     (("target.peer.handle.Equals(target.handle) && target.peer.assignedSlot == target.slot",
       "target.peer.assignedSlot == target.slot"),), "target-handle-fence"),
    ("target-participant", PRODUCTION, (("&& target.peer.participantId == target.participant", ""),),
     "target-participant-fence"),
    ("target-slot", PRODUCTION,
     (("target.peer.handle.Equals(target.handle) && target.peer.assignedSlot == target.slot",
       "target.peer.handle.Equals(target.handle)"),
      ("&& ReferenceEquals(FindPeerBySlot(target.slot), target.peer)", "")),
     "target-slot-fence"),
    ("target-exact-peer", PRODUCTION,
     (("&& ReferenceEquals(peer, target.peer)", ""),
      ("&& ReferenceEquals(FindPeerBySlot(target.slot), target.peer)", "")),
     "target-exact-peer-fence"),
    ("target-recovery", PRODUCTION,
     (("|| target.peer.recoveryRequired || target.peer.transportRecoveryPending) return false;",
       ") return false;"),), "target-recovery-pauses-not-drops"),
    ("receive-callback-origin", SHOTS,
     (("|| !PlayerShotTargetIdentityCurrent(sourceIdentity)\n                || !playerShotOwners.TryGetValue",
       "|| !PlayerShotTargetIdentityCurrent(CapturePlayerShotTarget(peer))\n                || !playerShotOwners.TryGetValue"),),
     "relay-callback-owner-generation-fence"),
    ("relay-envelope-origin", PRODUCTION,
     (("first.owner.epoch, first.owner.session, first.owner.binding);",
       "first.owner.epoch, first.owner.session, LocalOriginBinding());"),), "relay-origin-preserved"),
    ("relay-queue-time", PRODUCTION,
     (("float observedAt = ending ? Time.unscaledTime : remote.frame.lastPacket;",
       "float observedAt = Time.unscaledTime;"),), "expired-relay-cannot-requeue-old-receive-time"),
    ("queued-clock-rewind", PRODUCTION,
     (("now < entry.observedAt || now - entry.observedAt >= PlayerShotQueuedPoseLifetime",
       "now - entry.observedAt >= PlayerShotQueuedPoseLifetime"),), "relay-queued-clock-rewind"),
    ("duplicate-refreshes-age", PRODUCTION,
     (("unchecked((int)(sequence - BitConverter.ToUInt32(entry.header, 8))) <= 0",
       "unchecked((int)(sequence - BitConverter.ToUInt32(entry.header, 8))) < 0"),
      ("entry.observedAt = observedAt;", "entry.observedAt = Time.unscaledTime;")),
     "duplicate-relay-cannot-refresh-queue-age"),
    ("relay-serial-not-wrapping", PRODUCTION,
     (("unchecked((int)(sequence - BitConverter.ToUInt32(entry.header, 8))) <= 0",
       "sequence <= BitConverter.ToUInt32(entry.header, 8)"),), "relay-sequence-wrap-preserved"),
    ("duplicate-terminal-reopens", PRODUCTION,
     (("if (ending && (newEnds == null || !newEnds.Contains(id))) continue;", ""),),
     "duplicate-relay-end-does-not-renew-window"),
    ("local-frame-admission", SHOTS, (("if (!PlayerShotLocalFrameValid(shot))", "if (false)"),),
     "local-invalid-frame-does-not-poison-batch"),
    ("live-frame-admission", PRODUCTION, (("valid = PlayerShotLocalFrameValid(entry.local);", "valid = true;"),),
     "live-invalid-frame-emits-only-terminal"),
    ("capture-exception-reservation", SHOTS,
     (("""if (localPlayerShots.TryGetValue(projectile, out shot)
                    && playerShotProduction.TryGetValue(PlayerShotKey(context.slot, shot.frame.id), out entry))
                    RemovePlayerShotProduction(entry);""", ""),), "watch-failure-releases-production-reservation"),
    ("retired-order-leak", PRODUCTION, (("playerShotProductionOrder.Remove(entry.node);", ""),),
     "retired-order-storage-is-bounded"),
    ("same-clock-refill", PRODUCTION,
     (("now - playerShotProductionTickAt < ProjectileSnapshotInterval", "now - playerShotProductionTickAt < 0f"),),
     "same-clock-does-not-refill-send-budget"),
    ("batch-prefix-starvation", PRODUCTION, (("int firstIndex = window.IndexOf(first);", "int firstIndex = 0;"),),
     "host-fanout-fairness-under-load"),
    ("stale-local-pose", PRODUCTION, (("ReadLocalPlayerShot(entry.local);", ""),),
     "latest-pose-replaces-blocked-pose"),
    ("sdk-failure-is-success", PRODUCTION, (("if (result != SendResult.Sent)", "if (false)"),),
     "failed-send-not-counted"),
    ("expired-birth-replayed", PRODUCTION,
     (("entry.replayUntil = Time.unscaledTime + PlayerShotReplayWindow;",
       "entry.replayUntil = Time.unscaledTime + 10f;"),), "terminal-after-expired-birth-does-not-resurrect"),
    ("nonfinite-clock", PRODUCTION, (("context == null || !IsFinite(Time.unscaledTime)", "context == null"),),
     "invalid-clock-does-not-admit-native-work"),
)


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "after", "source-before", "build", "lease", "identity", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    before, after, source_before, build, lease, identity, out = (
        path.resolve() for path in (args.before, args.after, args.source_before,
                                   args.build, args.lease, args.identity, args.out))
    out.mkdir()
    dependencies = (Path(__file__).resolve(), Path(base.__file__).resolve(), base.SPAN_VERIFIER)
    for path in dependencies:
        shutil.copy2(path, out / path.name)
    result = {
        "status": "INCOMPLETE", "nativeUnityExecution": False, "harmonyExecution": False,
        "boundary": "Complete production sources and exact identity/envelope/dispatch projections execute with explicit native, SDK and clock substitutes.",
        "dependencies": [base.identity(path) for path in dependencies], "mutations": [], "mutationFailures": [],
        "invocation": {"argv": sys.argv, "cwd": str(Path.cwd()), "windir": os.environ["WINDIR"],
                       "python": base.identity(Path(sys.executable)), "powershell": base.identity(base.PWSH),
                       "before": str(before), "after": str(after), "sourceBefore": str(source_before),
                       "build": str(build), "lease": str(lease), "identity": str(identity), "out": str(out)},
    }
    try:
        previous = base.load(source_before.parent / "result.json")
        baseline = base.load(source_before / "inputs.json")
        names = [Path(row["snapshot"]["path"]).name for row in baseline]
        base.require(previous["status"] == "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
                     and previous["wholeBuild"]["sourceFreeze"] == base.identity(source_before / "inputs.json")
                     and len(names) == len(set(names)) == 284, "Reviewed complete protocol-130 baseline")
        for row in baseline:
            path = Path(row["snapshot"]["path"])
            base.require(path.parent == source_before and row["snapshot"] == base.identity(path)
                         and row["source"]["sha256"] == base.digest(path), "Baseline source " + str(path))
        left = read_run(before, "before", source_before, True, False)
        right = read_run(after, "after", PROJECT / "src", False, True)
        result["before"], result["after"] = left, right
        base.require(left["caseNames"] == right["caseNames"] and left["compiler"] == right["compiler"]
                     and len(left["failures"]) == BASELINE_FAILURES, "Matched baseline cases and counterexamples")
        base.require(set(right["inputs"]) == set(left["inputs"]) | {PRODUCTION}
                     and {name for name in left["inputs"] if left["inputs"][name] != right["inputs"][name]}
                     == {SHOTS}, "Only producer changes; identical complete fixture, runner, protocol and libraries")
        result["verifierContract"] = verify_contract_checks(after)
        result["leaseControl"] = read_control(lease, out, "lease", False)
        result["identityControl"] = read_control(identity, out, "identity", True)
        result["wholeBuild"] = base.verify_whole_build(
            build, source_before, right, out, expected_count=285, baseline_count=284,
            added=PRODUCTION, changed={SHOTS}, tested=PRODUCT)
        base.require(result["wholeBuild"]["compiler"]["sha256"] == right["compiler"]["sha256"]
                     == result["leaseControl"]["compiler"]["sha256"] == result["identityControl"]["compiler"]["sha256"],
                     "Same genuine compiler binary across full build and all product-path controls")
        for name, filename, changes, counterexample in MUTANTS:
            try:
                source = out / ("source-" + name)
                source.mkdir()
                for item in PRODUCT:
                    shutil.copy2(after / item, source / item)
                changed = mutate_file(source / filename, changes)
                run = out / ("mutant-" + name)
                receipt = base.shell(PROJECT / "tests/test_player_shot_production.ps1",
                                     ["-Source", source, "-Out", run, "-ExpectFailure"], out / (name + ".log"))
                reviewed = read_run(run, name, source, True, True)
                base.require(reviewed["caseNames"] == right["caseNames"] and reviewed["compiler"] == right["compiler"]
                             and set(reviewed["inputs"]) == set(right["inputs"])
                             and {item for item in right["inputs"] if reviewed["inputs"][item] != right["inputs"][item]}
                             == {filename}, name + ": exact compiled fault isolation")
                base.require(counterexample in reviewed["failureNames"], name + ": intended executable counterexample")
                result["mutations"].append({"name": name, "changes": changed, "source": base.identity(source / filename),
                                            "receipt": receipt, "review": reviewed})
                print("PLAYER_SHOT_PRODUCTION MUTATION REJECTED " + name, flush=True)
            except Exception as error:
                result["mutationFailures"].append({"name": name, "failure": repr(error)})
                print("PLAYER_SHOT_PRODUCTION MUTATION UNVERIFIED " + name + ": " + str(error), flush=True)
        for path in dependencies:
            base.require(base.digest(path) == base.digest(out / path.name), "Frozen verifier dependency " + path.name)
        base.require(not result["mutationFailures"] and len(result["mutations"]) == len(MUTANTS),
                     "Incomplete mutation verification: " + ", ".join(row["name"] for row in result["mutationFailures"]))
        result["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
        print("PLAYER_SHOT_PRODUCTION_REVIEW " + str(out), flush=True)
    except Exception as error:
        result["failure"] = repr(error)
        raise
    finally:
        base.write_json(out / "result.json", result)


if __name__ == "__main__":
    main()
