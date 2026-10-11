"""Bind post-inventory recovery evidence to product sources and compiled faults."""
import argparse
import copy
from pathlib import Path
import re
import shutil
import subprocess
import sys

import test_player_shot_lease_review as base

PROJECT = base.PROJECT
COMMIT = "EtgMultiplayerRecoveryCommit.cs"
PRODUCT = (
    "EtgMultiplayerProtocol.cs", "EtgMultiplayerRecoveryReadiness.cs",
    "EtgMultiplayerReliableStream.cs", "EtgMultiplayerIncome.cs", "EtgMultiplayerCurrency.cs",
    "EtgMultiplayerMod.cs", "EtgMultiplayerRecoveryJournal.cs", "EtgMultiplayerRecoveryState.cs",
    "EtgMultiplayerCoinBaselineTransfer.cs", "EtgMultiplayerReconnect.cs",
    "EtgMultiplayerNpcHostJournal.cs", "EtgMultiplayerHostContinuation.cs",
)
SUPPORT = (
    "RecoveryPluginTests.cs", "RecoveryIncomePersistenceTests.cs", "RecoveryJournalIncomeTests.cs",
    "RecoveryCommitFixture.cs", "test_recovery_journal_income.ps1", "RecoveryInventoryFailureTests.cs",
)
POST = "RecoveryPostInventoryTests.cs"
GENERATED = "JournalProductMembers.cs"
SPAN_VERIFIER = PROJECT / "tests/verify_recovery_journal_spans.ps1"
COMPILER = Path(r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe")
CHANGED = {
    "EtgMultiplayerCurrency.cs", "EtgMultiplayerReconnect.cs", "EtgMultiplayerRecoveryJournal.cs",
    "EtgMultiplayerNpcContributions.cs", "EtgMultiplayerNpcTradeStorage.cs",
}
TESTED_CHANGED = CHANGED & set(PRODUCT)
CHECKS = 90
BOUNDARY = ("projected product journal/inventory/tick; fixture Unity/native, NPC, host admission, "
            "vitals and drop codecs; no terminal handshake execution")


def mutant_layout(out, index):
    base.require(index >= 0, "Mutation index must be nonnegative")
    label = f"m{index:02d}"
    source = out / (label + "s")
    prefix = "recovery-journal-income-" + label + "-"
    run = out / (prefix + "20000101-000000-000")
    inputs = PRODUCT + SUPPORT + (
        POST, COMMIT, GENERATED, GENERATED + ".identity.json", "extract_product_members.ps1")
    paths = [source / item for item in PRODUCT + (COMMIT,)]
    paths += [run / "inputs" / item for item in inputs]
    paths += [run / item for item in ("RecoveryJournalIncomeTests.exe", "compile.log", "run.log", "result.json")]
    paths += [out / (label + suffix) for suffix in (".log", "-spans.json", "-spans.log")]
    lengths = [(len(str(path.resolve()).encode("utf-16-le")) // 2, path) for path in paths]
    longest, path = max(lengths, key=lambda row: row[0])
    base.require(longest < 260, "Legacy Windows path limit exceeded: " + str(path))
    return {"label": label, "source": source, "runPrefix": prefix, "longestPathUnits": longest}


def read_run(directory, name, source, failure, has_commit, *, post=True, host=False, cases=None,
             result=None, lines=None, revision=130):
    result = base.load(directory / "result.json") if result is None else result
    inputs = directory / "inputs"
    base.require(not (post and host) and (not host or cases), name + ": distinct declared fixture mode")
    support = SUPPORT + ((POST,) if post else ()) + (("RecoveryHostContinuationTests.cs",) if host else ())
    names = set(PRODUCT + support + ((COMMIT,) if has_commit else ()))
    rows = result["inputs"]
    base.require(len(rows) == len(names) and {Path(row["path"]).name for row in rows} == names,
                 name + ": exact frozen input set")
    for row in rows:
        item = Path(row["path"]).name
        original = (PROJECT / "tests" if item in support else source) / item
        base.require(Path(row["path"]) == original and Path(row["frozen"]) == inputs / item
                     and base.digest(original) == row["sha256"] == base.digest(inputs / item),
                     name + ": current and frozen input " + item)
    base.require(result["status"] == ("FAIL" if failure else "PASS")
                 and result["compileExit"] == 0 and result["testExit"] == int(failure)
                 and result["nativeExecution"] is False and result["harmonyExecution"] is False
                 and result["identityExecution"] == "fixture" and result["boundary"] == BOUNDARY
                 and result["equipmentFixture"] is True and result["postInventoryFixture"] is post
                 and result.get("hostContinuationFixture", False) is host
                 and result["recoveryCommitFixture"] is has_commit,
                 name + ": actual execution status and explicit boundaries")
    compiled = PRODUCT[:4] + SUPPORT[:4] + (GENERATED,) + ((COMMIT,) if has_commit else ())
    compiled += ("RecoveryInventoryFailureTests.cs",) + ((POST,) if post else ())
    compiled += ("RecoveryHostContinuationTests.cs",) if host else ()
    defines = "RECOVERY_EQUIPMENT" + (";RECOVERY_POST_INVENTORY" if post else
                                     ";RECOVERY_HOST_CONTINUATION" if host else "")
    entry = "RecoveryPostInventoryTests" if post else (
        "RecoveryHostContinuationTests" if host else "RecoveryInventoryFailureTests")
    executable = directory / "RecoveryJournalIncomeTests.exe"
    arguments = (["-define:RECOVERY_COMMIT"] if has_commit else []) + [
        "-nologo", "-utf8output", "-codepage:65001", "-langversion:5", "-target:exe",
        "-define:" + defines, "-main:EtgMultiplayer." + entry, "-out:" + str(executable),
        *(str(inputs / item) for item in compiled),
    ]
    base.require(result["compiler"] == str(COMPILER) and result["compilerSha256"] == base.digest(COMPILER)
                 and result["arguments"] == arguments, name + ": exact compiler identity and command")
    outputs = {directory / item for item in (
        "compile.log", "run.log", "inputs/" + GENERATED, "inputs/" + GENERATED + ".identity.json",
        executable.name)}
    base.require(len(result["outputHashes"]) == len(outputs)
                 and {Path(row["path"]) for row in result["outputHashes"]} == outputs,
                 name + ": complete output identity set")
    for row in result["outputHashes"]:
        path = Path(row["path"])
        base.require(base.digest(path) == row["sha256"] and path.stat().st_size == row["size"],
                     name + ": output identity " + path.name)
    extractor = PROJECT / "tools/extract_product_members.ps1"
    base.require(result["extractor"] == {
        "path": str(extractor), "frozen": str(inputs / extractor.name), "sha256": base.digest(extractor)}
        and base.digest(inputs / extractor.name) == base.digest(extractor), name + ": extractor identity")
    extraction = base.load(inputs / (GENERATED + ".identity.json"))
    methods = {}
    for row in extraction["members"]:
        methods.setdefault(Path(row["source"]).name, []).append(row["member"])
    base.require(result["productMethods"] == methods, name + ": declared source projection contract")
    revisions = re.findall(r"public const byte Revision = (\d+);",
                           (inputs / PRODUCT[0]).read_text(encoding="utf-8-sig"))
    base.require(revisions == [str(revision)], name + ": explicit product protocol")
    if lines is None:
        lines = (directory / "run.log").read_text(encoding="utf-8-sig").splitlines()
    declared_cases = cases
    actual_cases = [line for line in lines if line.startswith(("PASS ", "FAIL "))]
    failures = [line for line in actual_cases if line.startswith("FAIL ")]
    case_names = [line[5:].split(" :: ", 1)[0] for line in actual_cases]
    count = len(declared_cases) if host else CHECKS if post else 479
    base.require(len(actual_cases) == len(set(case_names)) == count and bool(failures) is failure,
                 name + ": complete unique cases and counterexamples")
    if post:
        declared = re.findall(r'^\s+PostCase\("([^"]+)",',
                              (inputs / POST).read_text(encoding="utf-8-sig"), re.MULTILINE)
        base.require(case_names == declared and result["postInventoryCases"] == count
                     and result["equipmentCases"] == 0, name + ": exact ordered declared post-inventory cases")
        summary = [line for line in lines if line.startswith("RECOVERY-POST-INVENTORY ")]
        expected = (f"RECOVERY-POST-INVENTORY checks={count} failures={len(failures)} "
                    "native=fixture unity=0 npc=boundary dropWire=fixture")
    elif host:
        base.require(case_names == list(declared_cases) and result["equipmentCases"] == 0
                     and result["postInventoryCases"] == 0, name + ": exact ordered host continuation cases")
        summary = [line for line in lines if line.startswith("CHECKS ")]
        expected = f"CHECKS {count} FAILURES {len(failures)}"
    else:
        base.require(result["equipmentCases"] == count and result["postInventoryCases"] == 0,
                     name + ": equipment control case count")
        summary = [line for line in lines if line.startswith("CHECKS ")]
        expected = f"CHECKS {count} FAILURES {len(failures)}"
    base.require(summary == [expected], name + ": exact complete summary")
    return {
        "result": base.identity(directory / "result.json"), "log": base.identity(directory / "run.log"),
        "compileLog": base.identity(directory / "compile.log"), "executable": base.identity(executable),
        "compiler": {"path": str(COMPILER), "sha256": base.digest(COMPILER)}, "arguments": arguments,
        "compiledInputs": [base.identity(inputs / item) for item in compiled], "checks": count,
        "caseNames": case_names, "failures": failures,
        "failureNames": [line[5:].split(" :: ", 1)[0] for line in failures],
        "inputs": {item: base.digest(inputs / item) for item in names},
    }


def verify_spans(directory, out, name, *, include_commit_lease=False):
    output = out / (name + "-spans.json")
    arguments = ["-Run", directory, "-Out", output]
    if include_commit_lease:
        arguments.append("-IncludeCommitLease")
    receipt = base.shell(SPAN_VERIFIER, arguments, out / (name + "-spans.log"))
    spans = base.load(output)
    parser = [base.identity(PROJECT / "tools/sync_audit/bin/Debug/net8.0" / item) for item in
              ("Microsoft.CodeAnalysis.CSharp.dll", "Microsoft.CodeAnalysis.dll")]
    base.require(spans["status"] == "PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE"
                 and spans["contractVersion"] == 1
                 and spans["memberCount"] == len(spans["members"]) == (75 if include_commit_lease else 73)
                 and spans["projectionMemberCount"] == 73
                 and spans["commitLeaseIncluded"] is include_commit_lease
                 and spans["verifier"] == base.identity(SPAN_VERIFIER) and spans["parser"] == parser
                 and spans["manifest"] == base.identity(directory / "inputs" / (GENERATED + ".identity.json"))
                 and spans["generated"] == base.identity(directory / "inputs" / GENERATED),
                 name + ": complete exact source projection")
    return {"result": base.identity(output), "receipt": receipt, "parser": parser,
            "memberCount": spans["memberCount"], "members": spans["members"]}


def verify_contract_checks(directory):
    original = base.load(directory / "result.json")
    original_lines = (directory / "run.log").read_text(encoding="utf-8-sig").splitlines()
    changes = (
        ("native-claim", lambda data, log: data.update(nativeExecution=True)),
        ("harmony-claim", lambda data, log: data.update(harmonyExecution=True)),
        ("identity-claim", lambda data, log: data.update(identityExecution="product")),
        ("hidden-boundary", lambda data, log: data.update(boundary="native")),
        ("failure-wrapper", lambda data, log: data.update(status="FAIL", testExit=1)),
        ("compiler-hash", lambda data, log: data.update(compilerSha256="0" * 64)),
        ("compiler-command-extra", lambda data, log: data["arguments"].append("-unsafe")),
        ("compiler-input-omission", lambda data, log: data["arguments"].pop()),
        ("manifest-omission", lambda data, log: data["inputs"].pop()),
        ("manifest-duplicate", lambda data, log: data["inputs"].append(copy.deepcopy(data["inputs"][0]))),
        ("manifest-source", lambda data, log: data["inputs"][0].update(path=str(PROJECT / "wrong.cs"))),
        ("manifest-frozen", lambda data, log: data["inputs"][0].update(frozen=str(PROJECT / "wrong.cs"))),
        ("output-hash", lambda data, log: data["outputHashes"][0].update(sha256="0" * 64)),
        ("output-omission", lambda data, log: data["outputHashes"].pop()),
        ("extractor-hash", lambda data, log: data["extractor"].update(sha256="0" * 64)),
        ("product-member-omission", lambda data, log: data["productMethods"]["EtgMultiplayerReconnect.cs"].pop()),
        ("case-omission", lambda data, log: log.pop(0)),
        ("case-duplicate", lambda data, log: log.append(log[0])),
        ("summary-duplicate", lambda data, log: log.append(log[-1])),
        ("wrong-check-count", lambda data, log: data.update(postInventoryCases=1)),
        ("missing-commit-variant", lambda data, log: data.update(recoveryCommitFixture=False)),
    )
    rejected = []
    for name, change in changes:
        data, lines = copy.deepcopy(original), list(original_lines)
        change(data, lines)
        try:
            read_run(directory, name, PROJECT / "src", False, True, result=data, lines=lines)
        except ValueError as error:
            rejected.append({"name": name, "rejection": str(error)})
        else:
            raise ValueError("Verifier accepted corrupted evidence: " + name)
    return rejected


def verify_span_corruptions(directory, out):
    original = base.load(directory / "inputs" / (GENERATED + ".identity.json"))
    changes = (
        ("offset", lambda data: data["members"][0].update(start=data["members"][0]["start"] + 1),
         "Source span manifest differs: 0 start"),
        ("length", lambda data: data["members"][0].update(length=data["members"][0]["length"] + 1),
         "Source span manifest differs: 0 length"),
        ("omission", lambda data: data["members"].pop(), "Source span manifest member count differs."),
        ("duplicate", lambda data: data["members"].append(copy.deepcopy(data["members"][0])),
         "Source span manifest member count differs."),
        ("parser", lambda data: data["parser"][0].update(sha256="0" * 64), "Source parser identity differs: 0"),
        ("generated", lambda data: data["output"].update(sha256="0" * 64), "Generated source identity differs."),
    )
    rejected = []
    for name, change, expected in changes:
        data = copy.deepcopy(original)
        change(data)
        manifest = out / ("corrupt-span-" + name + ".json")
        output = out / ("rejected-span-" + name + ".json")
        log = out / ("corrupt-span-" + name + ".log")
        base.write_json(manifest, data)
        receipt = base.shell(SPAN_VERIFIER, ["-Run", directory, "-Manifest", manifest, "-Out", output],
                             log, expected=1)
        base.require(not output.exists() and expected in log.read_text(encoding="utf-8-sig"),
                     "Intended span corruption rejected: " + name)
        rejected.append({"name": name, "manifest": base.identity(manifest), "receipt": receipt,
                         "expected": expected})
    return rejected


def verify_native_contract(out, whole):
    directory = out / "native-contract"
    directory.mkdir()
    game = PROJECT.parent / "EtG_Data/Managed/Assembly-CSharp.dll"
    playmaker = PROJECT.parent / "EtG_Data/Managed/PlayMaker.dll"
    cecil = PROJECT.parent / "BepInEx/core/Mono.Cecil.dll"
    test = PROJECT / "tests/NpcInteractionNativeIlTests.cs"
    product = Path(whole["artifact"]["path"])
    originals = [game, playmaker, cecil, test, product, PROJECT / "src/EtgMultiplayerProtocol.cs"]
    identities = [base.identity(path) for path in originals]
    shutil.copy2(test, directory / test.name)
    shutil.copy2(cecil, directory / cecil.name)
    executable = directory / "NpcInteractionNativeIlTests.exe"
    command = [str(COMPILER), "-nologo", "-utf8output", "-langversion:5",
               "-r:" + str(directory / cecil.name), "-out:" + str(executable), str(directory / test.name)]
    with (directory / "compile.log").open("wb") as stream:
        compiled = subprocess.run(command, cwd=PROJECT, stdout=stream, stderr=subprocess.STDOUT, timeout=60)
    base.require(compiled.returncode == 0, "Native IL fixture compiled against exact Cecil input")
    test_command = [str(executable), str(game), str(product), str(playmaker), "130"]
    with (directory / "test.log").open("wb") as stream:
        tested = subprocess.run(test_command, cwd=PROJECT, stdout=stream, stderr=subprocess.STDOUT, timeout=120)
    lines = (directory / "test.log").read_text(encoding="utf-8-sig").splitlines()
    cases = [line for line in lines if line.startswith(("PASS ", "FAIL "))]
    summary = [line for line in lines if line.startswith("NPC-NATIVE-IL ")]
    base.require(tested.returncode == 0 and len(cases) > 100 and not any(line.startswith("FAIL ") for line in cases)
                 and summary == [f"NPC-NATIVE-IL checks={len(cases)} failures=0 nativeUnityExecution=false"],
                 "Complete real API/IL checks, not native execution")
    base.require(identities == [base.identity(path) for path in originals], "Native IL input identities retained")
    return {
        "nativeUnityExecution": False, "harmonyExecution": False, "checks": len(cases), "inputs": identities,
        "compiler": base.identity(COMPILER), "compileCommand": command, "compileExit": compiled.returncode,
        "testCommand": test_command, "testExit": tested.returncode, "executable": base.identity(executable),
        "compileLog": base.identity(directory / "compile.log"), "testLog": base.identity(directory / "test.log"),
        "frozenTest": base.identity(directory / test.name), "frozenCecil": base.identity(directory / cecil.name),
    }


def mutate_file(path, old, new):
    raw = path.read_bytes()
    bom = b"\xef\xbb\xbf" if raw.startswith(b"\xef\xbb\xbf") else b""
    text = raw[len(bom):].decode("utf-8")
    if "\r\n" in text:
        old, new = old.replace("\n", "\r\n"), new.replace("\n", "\r\n")
    base.require(text.count(old) == 1, path.name + ": mutation anchor is not unique: " + repr(old))
    path.write_bytes(bom + text.replace(old, new).encode("utf-8"))
    return {"old": old, "new": new}


MUTANTS = [
    ("attempt-capacity", (("ClientJournalRestoreCapacity = 8;", "ClientJournalRestoreCapacity = 9;"),),
     "post-attempt-capacity-bounds-native-work"),
    ("reentry", (("RequireRecovery(!clientJournalRestoreActive,", "RequireRecovery(true,"),),
     "post-reentry-cannot-remount"),
    ("attempt-before-native", (("clientJournalRestores.Add(player, restore);", ""),),
     "post-state-failure-quarantined"),
    ("prepared-inventory", (("if (!clientRecoveryInventoryPrepared) ApplyRecoveryInventory", "ApplyRecoveryInventory"),),
     "post-prepared-inventory-not-remounted"),
    ("stage-cleanup", (("CleanupClientRecoveryStage(restore);", ""),),
     "post-failed-stage-cleans-owned-objects"),
    ("publication-fence", (("RequireRecoveryManagedInputs(restore);\n                InstallNpcContributionRecords",
                            "InstallNpcContributionRecords"),), "post-staged-root-replaced-on-warp"),
    ("frozen-journal", (("return RecoveryBytesSame(restore.bytes, EncodeClientJournal(restore.journal));",
                         "return true;"),), "post-journal-content-retired"),
    ("physical-host-object", (("|| !ReferenceEquals(current, restore.transport)", ""),),
     "post-host-connection-object"),
    ("physical-host-generation", (("|| current.connectionGeneration != restore.transportGeneration", ""),),
     "post-host-connection-generation"),
    ("physical-host-binding", (("|| current.originBinding != restore.transportBinding", ""),),
     "post-host-connection-binding"),
    ("physical-host-participant", (("|| current.participantId != restore.transportParticipant", ""),),
     "post-host-connection-participant"),
    ("physical-host-handle", (("|| !current.handle.Equals(restore.connection) || current.assignedSlot != 0\n"
                               "                || current.connectionGeneration != restore.transportGeneration",
                               "|| current.assignedSlot != 0\n"
                               "                || current.connectionGeneration != restore.transportGeneration"),),
     "post-host-connection-handle"),
    ("physical-host-slot", (("|| !current.handle.Equals(restore.connection) || current.assignedSlot != 0\n"
                             "                || current.connectionGeneration != restore.transportGeneration",
                             "|| !current.handle.Equals(restore.connection)\n"
                             "                || current.connectionGeneration != restore.transportGeneration"),),
     "post-host-connection-slot"),
    ("host-identity-object", (("|| !ReferenceEquals(current, restore.identity)", ""),),
     "post-host-identity-object"),
    ("host-identity-generation", (("|| current.connectionGeneration != restore.identityGeneration", ""),),
     "post-host-identity-generation"),
    ("host-identity-binding", (
        ("|| current.originBinding != restore.identityBinding", ""),
        ("!RemoteIdentityAdmitted(0, restore.identityBinding, current)",
         "!RemoteIdentityAdmitted(0, current.originBinding, current)")), "post-host-identity-binding"),
    ("host-identity-handle", (("|| !current.handle.Equals(restore.connection) || current.assignedSlot != 0\n"
                               "                || current.originBinding != restore.identityBinding",
                               "|| current.assignedSlot != 0\n"
                               "                || current.originBinding != restore.identityBinding"),),
     "post-host-identity-handle"),
    ("wallet-callback", (("&& RecoveryWalletSame(restore.wallet, restore.walletBefore)", ""),),
     "post-wallet-callback-preserved"),
    ("npc-generation", (("npcHostJournalGeneration == restore.npcGeneration", "true"),),
     "post-npc-generation-callback-preserved"),
    ("trade-generation", (("npcTradeGeneration == restore.tradeGeneration", "true"),),
     "post-trade-generation-callback-preserved"),
    ("grants-callback", (("completedPickupGrants.SetEquals(restore.oldGrants)", "true"),),
     "post-grants-callback-preserved"),
    ("vitals-owner", (("ReferenceEquals(localVitals, restore.vitalsOwner)", "true"),),
     "post-vitals-owner-callback-preserved"),
    ("staged-escrow-fence", (("RecoveryEscrowSame(restore.drops[pair.Key], pair.Value)", "true"),),
     "post-staged-drop-destroyed-on-warp"),
    ("escrow-native-state", (("RecoveryBytesSame(EncodePickupState(drop.state), before.stateBytes)", "true"),),
     "post-escrow-state-callback-preserved"),
    ("old-escrow-state", (("state != null && RecoveryBytesSame(EncodePickupState(old.state), EncodePickupState(state))",
                           "state != null"),), "post-existing-state-conflict-before-native"),
    ("old-escrow-hidden", (("&& !old.escrow.debris.gameObject.activeSelf", ""),),
     "post-existing-active-conflict-before-native"),
]
for label, old, expected in (
    ("player", "|| !ReferenceEquals(GameManager.Instance.PrimaryPlayer, restore.player)", "post-player-retired"),
    ("inventory", "|| !ReferenceEquals(restore.player.inventory, restore.inventory)", "post-inventory-retired"),
    ("consumables", "|| !ReferenceEquals(restore.player.carriedConsumables, restore.consumables)",
     "post-consumables-retired"),
    ("health", "|| !ReferenceEquals(restore.player.healthHaver, restore.health)", "post-health-retired"),
    ("descriptor", "|| !ReferenceEquals(currentFloorDescriptor, restore.descriptor)", "post-floor-descriptor-retired"),
    ("loading", "|| !ReferenceEquals(clientLoadingFloor, restore.loading)", "post-loading-callback-retired"),
    ("followed-floor", "|| lastFollowedFloor != restore.followedFloor", "post-followed-floor-callback-retired"),
    ("host-resume", "|| clientHostResumeRequired != restore.hostResume", "post-host-resume-callback-retired"),
    ("recovery-phase", "|| clientRecoveryRequired != restore.recoveryRequired", "post-recovery-phase-retired-during-native"),
    ("pending-journal", "|| !ReferenceEquals(pendingClientJournal, restore.pending)", "post-journal-object-retired"),
    ("wire", "|| wireSessionId != restore.wire", "post-wire-retired"),
    ("run", "|| runId != restore.run", "post-run-retired"),
    ("host", "|| ParticipantForSlot(0) != restore.host", "post-host-retired"),
    ("epoch", "|| sessionEpoch != restore.epoch", "post-epoch-retired"),
    ("binding", "|| localOriginBinding != restore.binding", "post-binding-retired"),
    ("slot", "|| mySlot != restore.slot", "post-slot-retired"),
    ("floor", "|| myFloor != restore.floor", "post-floor-retired"),
    ("native-data", "|| !ReferenceEquals(GameManager.Instance.Dungeon.data, restore.data)",
     "post-dungeon-data-retired-during-native"),
):
    changes = ((old, ""),)
    if label == "host":
        # Both predicates bind the same original host identity.
        changes += (("|| current.participantId != restore.host", ""),)
    MUTANTS.append(("lease-" + label, changes, expected))
for label, old, expected in (
    ("drop-counter", "nextDropId == restore.nextDrop", "post-drop-counter-callback-preserved"),
    ("hit-counter", "nextHitSequence == restore.hitSequence", "post-hit-counter-callback-preserved"),
    ("income-installed", "incomeBaselineInstalled == restore.incomeInstalled", "post-income-installed-callback-preserved"),
    ("income-restored", "incomeWalletRestored == restore.incomeRestored", "post-income-restored-callback-preserved"),
    ("income-id", "incomeBaselineId == restore.incomeId", "post-income-baseline-callback-preserved"),
    ("income-branch", "incomeBranchAuthority == restore.incomeBranch", "post-income-branch-callback-preserved"),
    ("escrow-rejected", "drop.rejected == before.rejected", "post-escrow-rejection-callback-preserved"),
    ("escrow-durable", "drop.durable == before.durable", "post-escrow-durability-callback-preserved"),
    ("escrow-pickup", "ReferenceEquals(drop.escrow.pickup, before.pickup)", "post-escrow-pickup-callback-preserved"),
    ("escrow-debris", "ReferenceEquals(drop.escrow.debris, before.debris)", "post-escrow-debris-callback-preserved"),
    ("escrow-floor", "drop.escrow.floor == before.floor", "post-escrow-floor-callback-preserved"),
    ("escrow-retract", "drop.retractNetId == before.retractNetId", "post-escrow-retraction-callback-preserved"),
    ("escrow-active", "before.root.activeSelf == before.active", "post-escrow-activation-callback-preserved"),
    ("vitals-health", "left.health.Equals(right.health)", "post-vitals-health-callback-preserved"),
    ("vitals-damage", "left.damageTaken.Equals(right.damageTaken)", "post-vitals-damage-callback-preserved"),
    ("vitals-hitbox", "left.hitboxOffset.Equals(right.hitboxOffset)", "post-vitals-hitbox-callback-preserved"),
    ("vitals-equipment", "left.equipText == right.equipText", "post-vitals-equipment-callback-preserved"),
    ("vitals-meters", "left.statusBits == right.statusBits", "post-vitals-meters-callback-preserved"),
    ("vitals-clock", "left.lastPacket.Equals(right.lastPacket)", "post-vitals-clock-callback-preserved"),
):
    MUTANTS.append((label, ((old, "true"),), expected))


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "after", "source-before", "equipment", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    before, after, source_before, equipment, build, out = (
        path.resolve() for path in (args.before, args.after, args.source_before, args.equipment, args.build, args.out))
    layouts = [mutant_layout(out, index) for index in range(len(MUTANTS))]
    out.mkdir()
    dependencies = (Path(__file__).resolve(), Path(base.__file__).resolve(), SPAN_VERIFIER,
                    PROJECT / "tests/NpcInteractionNativeIlTests.cs")
    for path in dependencies:
        shutil.copy2(path, out / path.name)
    result = {
        "status": "INCOMPLETE", "nativeUnityExecution": False, "harmonyExecution": False,
        "identityExecution": "fixture", "boundary": BOUNDARY, "mutations": [], "mutationFailures": [],
        "pathContract": {"limitExclusive": 260,
                         "longestPathUnits": max(layout["longestPathUnits"] for layout in layouts)},
        "dependencies": [base.identity(path) for path in dependencies],
        "invocation": {"argv": sys.argv, "cwd": str(Path.cwd()), "python": base.identity(Path(sys.executable)),
                       "powershell": base.identity(base.PWSH), "before": str(before), "after": str(after),
                       "sourceBefore": str(source_before), "equipment": str(equipment), "build": str(build)},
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
        left = read_run(before, "before", source_before, True, False)
        right = read_run(after, "after", PROJECT / "src", False, True)
        result["before"], result["after"] = left, right
        base.require(left["caseNames"] == right["caseNames"] and left["compiler"] == right["compiler"]
                     and len(left["failures"]) == 87 and set(right["inputs"]) == set(left["inputs"]) | {COMMIT}
                     and {item for item in left["inputs"] if left["inputs"][item] != right["inputs"][item]}
                     == TESTED_CHANGED, "Matched before/after with exact product input changes")
        result["beforeSpans"] = verify_spans(before, out, "before")
        result["afterSpans"] = verify_spans(after, out, "after")
        result["verifierContract"] = verify_contract_checks(after)
        result["spanVerifierContract"] = verify_span_corruptions(after, out)
        result["equipmentControl"] = read_run(equipment, "equipment", PROJECT / "src", False, True, post=False)
        for item, digest in result["equipmentControl"]["inputs"].items():
            base.require(right["inputs"][item] == digest, "Identical equipment control input: " + item)
        result["equipmentSpans"] = verify_spans(equipment, out, "equipment")
        result["wholeBuild"] = base.verify_whole_build(
            build, source_before, right, out, expected_count=286, baseline_count=285,
            added=COMMIT, changed=CHANGED, tested=PRODUCT + (COMMIT,))
        base.require(result["wholeBuild"]["compiler"]["sha256"] == right["compiler"]["sha256"]
                     == result["equipmentControl"]["compiler"]["sha256"], "Same compiler across product paths")
        result["nativeContract"] = verify_native_contract(out, result["wholeBuild"])
        base.require(len(MUTANTS) == len({row[0] for row in MUTANTS}), "Unique named compiled mutations")
        for (name, changes, counterexample), layout in zip(MUTANTS, layouts):
            try:
                label, source = layout["label"], layout["source"]
                source.mkdir()
                for item in PRODUCT + (COMMIT,):
                    shutil.copy2(after / "inputs" / item, source / item)
                changed = [mutate_file(source / COMMIT, old, new) for old, new in changes]
                receipt = base.shell(
                    PROJECT / "tests/test_recovery_journal_income.ps1",
                    ["-SourceDirectory", source, "-OutputRoot", out, "-Label", label, "-PostInventory"],
                    out / (label + ".log"), expected=1)
                runs = list(out.glob(layout["runPrefix"] + "*"))
                base.require(len(runs) == 1, name + ": one original mutant execution")
                reviewed = read_run(runs[0], name, source, True, True)
                base.require(reviewed["caseNames"] == right["caseNames"] and reviewed["compiler"] == right["compiler"]
                             and set(reviewed["inputs"]) == set(right["inputs"])
                             and {item for item in right["inputs"] if reviewed["inputs"][item] != right["inputs"][item]}
                             == {COMMIT} and counterexample in reviewed["failureNames"],
                             name + ": exact compiled fault and intended executable counterexample")
                spans = verify_spans(runs[0], out, label)
                result["mutations"].append({"name": name, "label": label, "changes": changed, "receipt": receipt,
                                            "counterexample": counterexample, "source": base.identity(source / COMMIT),
                                            "spans": spans, "review": reviewed})
                print("RECOVERY_COMMIT MUTATION REJECTED " + name, flush=True)
            except Exception as error:
                result["mutationFailures"].append({"name": name, "label": layout["label"], "failure": repr(error)})
                print("RECOVERY_COMMIT MUTATION UNVERIFIED " + name + ": " + str(error), flush=True)
        for path in dependencies:
            base.require(base.digest(path) == base.digest(out / path.name), "Frozen verifier dependency " + path.name)
        base.require(not result["mutationFailures"] and len(result["mutations"]) == len(MUTANTS),
                     "Incomplete mutation verification: " + ", ".join(row["name"] for row in result["mutationFailures"]))
        result["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
        print("RECOVERY_COMMIT_REVIEW " + str(out), flush=True)
    except Exception as error:
        result["failure"] = repr(error)
        raise
    finally:
        base.write_json(out / "result.json", result)


if __name__ == "__main__":
    main()
