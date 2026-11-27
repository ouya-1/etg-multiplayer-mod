"""Verify the actual identity/shrine chain, exact projections and compiled faults."""
import argparse
import copy
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

import test_player_shot_lease_review as base
import test_shrine_transaction_review as shrine

PROJECT = base.PROJECT
CORE = PROJECT.parent / "BepInEx/core"
COMPLETE = ("EtgMultiplayerShrines.cs", "EtgMultiplayerShrineRules.cs", "EtgMultiplayerShrineMeta.cs",
            "EtgMultiplayerShrineTransactions.cs", "EtgMultiplayerIdentityAnnouncements.cs")
PROJECTED = ("EtgMultiplayerIdentity.cs", "EtgMultiplayerSession.cs", "EtgMultiplayerMod.cs")
PRODUCT = COMPLETE + PROJECTED
SUPPORT = ("test_shrine_identity.ps1", "ShrineTransactionTests.cs", "ShrineIdentityTests.cs")
LIBRARIES = shrine.LIBRARIES
SPAN_VERIFIER = PROJECT / "tests/verify_shrine_identity_spans.ps1"
GENERATED = "ShrineIdentityProductPaths.cs"
TRANSACTIONS = "EtgMultiplayerShrineTransactions.cs"
CHANGED = {"EtgMultiplayerShrines.cs", TRANSACTIONS}
CHECKS = 42
BASELINE_FAILURES = 39
BOUNDARY = "fixture Unity objects, native costs/effects/conversations, clock and transport; no outer envelope dispatch"


def read_run(directory, name, source, failure, *, result=None, manifest=None, lines=None):
    result = base.load(directory / "result.json") if result is None else result
    manifest = base.load(directory / "inputs.json") if manifest is None else manifest
    names = set(PRODUCT + SUPPORT + LIBRARIES)
    base.require(len(manifest) == len(names)
                 and {Path(row["snapshot"]).name for row in manifest} == names, name + ": exact input set")
    for row in manifest:
        path = Path(row["snapshot"])
        root = PROJECT / "tests" if path.name in SUPPORT else CORE if path.name in LIBRARIES else source
        base.require(path.parent == directory and Path(row["source"]) == root / path.name
                     and base.digest(path) == row["sha256"] == base.digest(root / path.name),
                     name + ": current and frozen input " + path.name)
    base.require(result["status"] == "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
                 and result["compileExit"] == 0 and result["testExit"] == int(failure)
                 and result["expectedFailure"] is failure and result["nativeUnityExecution"] is False
                 and result["harmonyExecution"] is True and result["identityExecution"] == "product"
                 and result["codecRevision"] == 241 and result["boundary"] == BOUNDARY
                 and Path(result["source"]) == source and Path(result["out"]) == directory,
                 name + ": execution status and explicit boundaries")
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    executable = directory / "shrine-identity.exe"
    compiled = [directory / item for item in COMPLETE + ("ShrineTransactionTests.cs", "ShrineIdentityTests.cs", GENERATED)]
    runner = (directory / "test_shrine_identity.ps1").read_text(encoding="utf-8-sig")
    if "EtgMultiplayerProjectileWire.cs" in runner:
        compiled.append(source / "EtgMultiplayerProjectileWire.cs")
    if "EnvelopeGuid.cs" in runner and "EnvelopeCodec.ReadGuid(" in (directory / GENERATED).read_text(encoding="utf-8-sig"):
        compiled.append(directory / "EnvelopeGuid.cs")
    command = [str(compiler), "/nologo", "/utf8output", "/langversion:5", "/optimize-",
               "/define:SHRINE_IDENTITY_PROBE", f"/out:{executable}",
               f"/reference:{directory / '0Harmony.dll'}", *(str(path) for path in compiled)]
    base.require(result["compiler"] == {"path": str(compiler), "sha256": base.digest(compiler)}
                 and result["compileCommand"] == command, name + ": exact compiler identity and command")
    # Check which files the compiler consumed, not file digests for newly projected dependencies.
    base.require([Path(row["path"]) for row in result["compiledInputs"]] == compiled
                 and result["executable"] == base.identity(executable),
                 name + ": complete compiled inputs and executable")
    if lines is None:
        lines = (directory / "test.log").read_text(encoding="utf-8-sig").splitlines()
    cases = [line for line in lines if line.startswith(("PASS ", "FAIL "))]
    failures = [line for line in cases if line.startswith("FAIL ")]
    case_names = [line[5:].split(" :: ", 1)[0] for line in cases]
    declared = re.findall(r'^\s+Case\("([^"]+)", delegate',
                          (directory / "ShrineIdentityTests.cs").read_text(encoding="utf-8-sig"), re.MULTILINE)
    base.require(len(cases) == result["checks"] == CHECKS and len(set(case_names)) == CHECKS
                 and case_names == declared, name + ": all unique declared cases in order")
    summary = [line for line in lines if line.startswith("SHRINE-IDENTITY ")]
    base.require(summary == result["summary"] == [
        f"SHRINE-IDENTITY checks={CHECKS} failures={len(failures)} identity=product harmony=actual native=fixture unity=0"]
                 and result["failures"] == failures and bool(failures) is failure,
                 name + ": exact summary and preserved counterexamples")
    return {
        "result": base.identity(directory / "result.json"), "manifest": base.identity(directory / "inputs.json"),
        "log": base.identity(directory / "test.log"), "compileLog": base.identity(directory / "compile.log"),
        "executable": result["executable"], "compiler": result["compiler"], "checks": len(cases),
        "caseNames": case_names, "failures": failures,
        "failureNames": [line[5:].split(" :: ", 1)[0] for line in failures],
        "inputs": {item: base.digest(directory / item) for item in names},
    }


def verify_spans(directory, out, name):
    output = out / (name + "-spans.json")
    receipt = base.shell(SPAN_VERIFIER, ["-Run", directory, "-Out", output], out / (name + "-spans.log"))
    spans = base.load(output)
    parser = [base.identity(PROJECT / "tools/sync_audit/bin/Debug/net8.0" / filename) for filename in
              ("Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll")]
    base.require(spans["status"] == "PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE"
                 and spans["contractVersion"] == 1 and spans["identityExecution"] == "product"
                 and spans["memberCount"] == len(spans["members"])
                 and spans["verifier"] == base.identity(SPAN_VERIFIER) and spans["parser"] == parser
                 and spans["manifest"] == base.identity(directory / "spans.json")
                 and spans["generated"] == base.identity(directory / GENERATED), name + ": exact projection")
    return {"result": base.identity(output), "receipt": receipt, "parser": parser,
            "memberCount": spans["memberCount"], "members": spans["members"]}


def verify_contract_checks(directory):
    result = base.load(directory / "result.json")
    manifest = base.load(directory / "inputs.json")
    lines = (directory / "test.log").read_text(encoding="utf-8-sig").splitlines()
    cases = (
        ("native-claim", lambda data, rows, log: data.update(nativeUnityExecution=True)),
        ("harmony-not-executed", lambda data, rows, log: data.update(harmonyExecution=False)),
        ("identity-not-product", lambda data, rows, log: data.update(identityExecution="fixture")),
        ("wrong-fixture-codec", lambda data, rows, log: data.update(codecRevision=130)),
        ("hidden-boundary", lambda data, rows, log: data.update(boundary="native")),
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
            read_run(directory, name, PROJECT / "src", False, result=data, manifest=rows, lines=log)
        except ValueError as error:
            rejected.append({"name": name, "rejection": str(error)})
        else:
            raise ValueError("Verifier accepted corrupted evidence: " + name)
    return rejected


def verify_span_corruptions(directory, out):
    original = base.load(directory / "spans.json")
    cases = (
        ("offset", lambda rows: rows["members"][0].update(start=rows["members"][0]["start"] + 1),
         "Source span manifest differs: 0 start"),
        ("length", lambda rows: rows["members"][0].update(length=rows["members"][0]["length"] + 1),
         "Source span manifest differs: 0 length"),
        ("omission", lambda rows: rows["members"].pop(), "Source span manifest member count differs."),
        ("duplicate", lambda rows: rows["members"].append(copy.deepcopy(rows["members"][0])),
         "Source span manifest member count differs."),
        ("parser", lambda rows: rows["parser"][0].update(sha256="0" * 64), "Source parser identity differs: 0"),
        ("generated", lambda rows: rows["generated"].update(sha256="0" * 64), "Generated source identity differs."),
    )
    rejected = []
    for name, mutate, expected in cases:
        data = copy.deepcopy(original)
        mutate(data)
        path = out / ("corrupt-span-" + name + ".json")
        output = out / ("rejected-span-" + name + ".json")
        log = out / ("corrupt-span-" + name + ".log")
        base.write_json(path, data)
        command = [str(base.PWSH), "-NoProfile", "-File", str(SPAN_VERIFIER), "-Run", str(directory),
                   "-Manifest", str(path), "-Out", str(output)]
        with log.open("wb") as stream:
            process = subprocess.run(command, cwd=PROJECT, stdout=stream, stderr=subprocess.STDOUT)
        base.require(process.returncode != 0 and not output.exists()
                     and expected in log.read_text(encoding="utf-8-sig"), "Span corruption rejected: " + name)
        rejected.append({"name": name, "manifest": base.identity(path), "command": command,
                         "exit": process.returncode, "log": base.identity(log), "expected": expected})
    return rejected


MUTANTS = (
    ("host-capture-physical", (("hostPeer = hostPeer, hostIdentity = hostIdentity,",
                               "hostPeer = hostPeer, hostIdentity = hostPeer,"),), "actual-client-request-admitted"),
    ("host-binding-physical", (("hostBinding = hostIdentity == null ? 0 : hostIdentity.originBinding,",
                               "hostBinding = hostPeer == null ? 0 : hostPeer.originBinding,"),),
     "actual-client-request-admitted"),
    ("host-admission-physical", (("!RemoteIdentityAdmitted(0, lease.hostBinding, current)",
                                 "!RemoteIdentityAdmitted(0, lease.hostBinding, lease.hostPeer)"),),
     "actual-client-request-admitted"),
    ("owner-admission-physical", (("!RemoteIdentityAdmitted(lease.ownerSlot, lease.ownerBinding, current)",
                                  "!RemoteIdentityAdmitted(lease.ownerSlot, lease.ownerBinding, owner)"),),
     "actual-host-request-reserved"),
    ("audience-capture-physical", (("!RemoteIdentityAdmitted(peer.assignedSlot, peer.originBinding, identity)",
                                   "!RemoteIdentityAdmitted(peer.assignedSlot, peer.originBinding, peer)"),),
     "actual-host-local-broadcast"),
    ("audience-admission-physical", (("&& RemoteIdentityAdmitted(target.slot, target.binding, current)",
                                     "&& RemoteIdentityAdmitted(target.slot, target.binding, target.peer)"),),
     "actual-host-local-broadcast"),
    ("envelope-physical-binding", (("currentEnvelopeBinding == lease.hostBinding",
                                   "currentEnvelopeBinding == lease.hostTransportBinding"),),
     "actual-unbound-physical-host-result"),
    ("envelope-zero-admitted", (("currentEnvelopeBinding == lease.hostBinding", "true"),),
     "actual-physical-zero-origin-cannot-grant"),
    ("client-identity-generation", (("|| current.connectionGeneration != lease.hostIdentityGeneration", ""),),
     "actual-client-identity-generation-retired"),
    ("client-identity-slot", (("|| !ReferenceEquals(current, lease.hostIdentity) || current.assignedSlot != 0",
                              "|| !ReferenceEquals(current, lease.hostIdentity)"),),
     "actual-client-identity-slot-retired"),
    ("client-identity-handle", (("|| !current.handle.Equals(lease.host) || current.originBinding != lease.hostBinding",
                                "|| current.originBinding != lease.hostBinding"),),
     "actual-client-identity-handle-retired"),
    ("owner-identity-generation", (("|| current.connectionGeneration != lease.ownerIdentityGeneration", ""),),
     "actual-owner-identity-generation-retired"),
    ("owner-identity-slot", (("|| !ReferenceEquals(current, lease.ownerIdentity) || current.assignedSlot != lease.ownerSlot",
                             "|| !ReferenceEquals(current, lease.ownerIdentity)"),),
     "actual-owner-identity-slot-retired"),
    ("owner-identity-handle", (("|| !current.handle.Equals(lease.ownerIdentityHandle)", ""),),
     "actual-owner-identity-handle-retired"),
    ("observer-identity-generation", (("&& current.connectionGeneration == target.identityGeneration", ""),),
     "actual-observer-identity-generation-retired"),
    ("observer-identity-slot", (("&& current.assignedSlot == target.slot && current.handle.Equals(target.identityHandle)",
                                "&& current.handle.Equals(target.identityHandle)"),),
     "actual-observer-identity-slot-retired"),
    ("observer-identity-handle", (("&& current.handle.Equals(target.identityHandle)", ""),),
     "actual-observer-identity-handle-retired"),
    ("host-connection-generation", (("|| current.connectionGeneration != lease.hostGeneration", ""),),
     "actual-client-host-generation-retired"),
    ("host-connection-binding", (("|| current.originBinding != lease.hostTransportBinding", ""),),
     "actual-client-host-binding-retired"),
    ("host-connection-participant", (("|| current.participantId != lease.hostTransportParticipant", ""),),
     "actual-client-host-participant-retired"),
    ("owner-connection-generation", (("|| owner.connectionGeneration != lease.ownerGeneration", ""),),
     "actual-owner-generation-retired"),
    ("paid-host-identity-generation", (("&& previous.hostIdentityGeneration == current.hostIdentityGeneration", ""),),
     "actual-paid-host-identity-generation-retired"),
    ("paid-host-connection-binding", (("&& previous.hostTransportBinding == current.hostTransportBinding", ""),),
     "actual-paid-host-binding-retired"),
    ("paid-host-connection-participant", (("&& previous.hostTransportParticipant == current.hostTransportParticipant", ""),),
     "actual-paid-host-participant-retired"),
    ("paid-host-identity-reassigned",
     (("&& previous.hostBinding == current.hostBinding", ""),
      ("&& ReferenceEquals(previous.hostIdentity, current.hostIdentity)", "")), "actual-paid-host-identity-retired"),
    ("owner-capture-physical", (("owner = owner, ownerIdentity = ownerIdentity,", "owner = owner, ownerIdentity = owner,"),),
     "actual-host-request-reserved"),
    ("audience-capture-alias", (("peer = peer, identity = identity, handle = pair.Key,",
                                "peer = peer, identity = peer, handle = pair.Key,"),),
     "actual-host-local-broadcast"),
    ("delivery-callback-receipt",
     (("if (!ShrineDeliveryTargetCurrent(target)) { target.retired = true; continue; }", ""),),
     "actual-delivery-callback-retires-observer-identity"),
)


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "after", "source-before", "lifecycle", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    before, after, source_before, lifecycle, build, out = (
        path.resolve() for path in (args.before, args.after, args.source_before, args.lifecycle, args.build, args.out))
    out.mkdir()
    dependencies = (Path(__file__).resolve(), Path(base.__file__).resolve(), Path(shrine.__file__).resolve(),
                    SPAN_VERIFIER, PROJECT / "tests/ShrineNativeContractTests.cs")
    for path in dependencies:
        shutil.copy2(path, out / path.name)
    result = {
        "status": "INCOMPLETE", "nativeUnityExecution": False, "harmonyExecution": True, "identityExecution": "product",
        "boundary": BOUNDARY, "mutations": [], "mutationFailures": [],
        "dependencies": [base.identity(path) for path in dependencies],
        "invocation": {"argv": sys.argv, "cwd": str(Path.cwd()), "windir": os.environ["WINDIR"],
                       "python": base.identity(Path(sys.executable)), "powershell": base.identity(base.PWSH),
                       "before": str(before), "after": str(after), "sourceBefore": str(source_before),
                       "lifecycle": str(lifecycle), "build": str(build), "out": str(out)},
    }
    try:
        previous = base.load(source_before.parent / "result.json")
        baseline = base.load(source_before / "inputs.json")
        names = [Path(row["snapshot"]["path"]).name for row in baseline]
        base.require(previous["status"] == "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
                     and previous["wholeBuild"]["sourceFreeze"] == base.identity(source_before / "inputs.json")
                     and len(names) == len(set(names)) == 285, "Reviewed complete protocol-130 baseline")
        for row in baseline:
            path = Path(row["snapshot"]["path"])
            base.require(path.parent == source_before and row["snapshot"] == base.identity(path)
                         and row["source"]["sha256"] == base.digest(path), "Baseline frozen source " + str(path))
        left = read_run(before, "before", source_before, True)
        right = read_run(after, "after", PROJECT / "src", False)
        result["before"], result["after"] = left, right
        base.require(left["caseNames"] == right["caseNames"] and left["compiler"] == right["compiler"]
                     and len(left["failures"]) == BASELINE_FAILURES and set(left["inputs"]) == set(right["inputs"])
                     and {item for item in left["inputs"] if left["inputs"][item] != right["inputs"][item]} == CHANGED,
                     "Matched before/after with only two changed product inputs")
        result["beforeSpans"] = verify_spans(before, out, "before")
        result["afterSpans"] = verify_spans(after, out, "after")
        result["verifierContract"] = verify_contract_checks(after)
        result["spanVerifierContract"] = verify_span_corruptions(after, out)
        result["lifecycleControl"] = shrine.read_run(lifecycle, "lifecycle", PROJECT / "src", False, True)
        for item in shrine.PRODUCT + ("ShrineTransactionTests.cs",) + LIBRARIES:
            base.require(result["lifecycleControl"]["inputs"][item] == right["inputs"][item],
                         "Same current lifecycle and actual identity input: " + item)
        result["wholeBuild"] = base.verify_whole_build(
            build, source_before, right, out, expected_count=285, baseline_count=285,
            added=None, changed=CHANGED, tested=PRODUCT)
        base.require(result["wholeBuild"]["compiler"]["sha256"] == right["compiler"]["sha256"]
                     == result["lifecycleControl"]["compiler"]["sha256"], "Same compiler across all product paths")
        result["nativeContract"] = shrine.verify_native_contract(out, result["wholeBuild"], right)
        for name, changes, counterexample in MUTANTS:
            try:
                source = out / ("source-" + name)
                source.mkdir()
                for item in PRODUCT:
                    shutil.copy2(after / item, source / item)
                # Match the two additional compiler inputs of the current identity runner.
                shutil.copy2(PROJECT / "src/EtgMultiplayerProjectileWire.cs", source)
                shutil.copy2(PROJECT / "src/EtgMultiplayerProtocol.cs", source)
                changed = [shrine.mutate_file(source / TRANSACTIONS, old, new) for old, new in changes]
                run = out / ("mutant-" + name)
                receipt = base.shell(PROJECT / "tests/test_shrine_identity.ps1",
                                     ["-Source", source, "-Out", run, "-ExpectFailure"], out / (name + ".log"))
                reviewed = read_run(run, name, source, True)
                base.require(reviewed["caseNames"] == right["caseNames"] and reviewed["compiler"] == right["compiler"]
                             and set(reviewed["inputs"]) == set(right["inputs"])
                             and {item for item in right["inputs"] if reviewed["inputs"][item] != right["inputs"][item]}
                             == {TRANSACTIONS} and counterexample in reviewed["failureNames"],
                             name + ": exact compiled fault and intended executable counterexample")
                spans = verify_spans(run, out, name)
                result["mutations"].append({"name": name, "changes": changed, "receipt": receipt,
                                            "source": base.identity(source / TRANSACTIONS),
                                            "spans": spans, "review": reviewed})
                print("SHRINE_IDENTITY MUTATION REJECTED " + name, flush=True)
            except Exception as error:
                result["mutationFailures"].append({"name": name, "failure": repr(error)})
                print("SHRINE_IDENTITY MUTATION UNVERIFIED " + name + ": " + str(error), flush=True)
        for path in dependencies:
            base.require(base.digest(path) == base.digest(out / path.name), "Frozen verifier dependency " + path.name)
        base.require(not result["mutationFailures"] and len(result["mutations"]) == len(MUTANTS),
                     "Incomplete mutation verification: " + ", ".join(row["name"] for row in result["mutationFailures"]))
        result["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
        print("SHRINE_IDENTITY_REVIEW " + str(out), flush=True)
    except Exception as error:
        result["failure"] = repr(error)
        raise
    finally:
        base.write_json(out / "result.json", result)


if __name__ == "__main__":
    main()
