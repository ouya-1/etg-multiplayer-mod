"""Verify complete shrine source executions, compiled faults and native metadata boundaries."""
import argparse
import copy
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

import test_player_shot_lease_review as base

PROJECT = base.PROJECT
SHRINES = "EtgMultiplayerShrines.cs"
RULES = "EtgMultiplayerShrineRules.cs"
TRANSACTIONS = "EtgMultiplayerShrineTransactions.cs"
ORIGINAL = (SHRINES, RULES, "EtgMultiplayerShrineMeta.cs")
PRODUCT = ORIGINAL + (TRANSACTIONS,)
SUPPORT = ("test_shrine_transactions.ps1", "ShrineTransactionTests.cs")
LIBRARIES = ("0Harmony.dll", "Mono.Cecil.dll", "MonoMod.RuntimeDetour.dll", "MonoMod.Utils.dll")
CHANGED = {SHRINES, RULES, "EtgMultiplayerProtocol.cs"}
CHECKS = 153
BASELINE_FAILURES = 116
RECOVERY_FAILURES = 47
DELIVERY_FAILURES = 31
CONTRACT_CHECKS = 26
CORE = PROJECT.parent / "BepInEx/core"


def read_run(directory, name, source, failure, has_transactions, *, result=None, manifest=None, lines=None):
    result = base.load(directory / "result.json") if result is None else result
    manifest = base.load(directory / "inputs.json") if manifest is None else manifest
    products = PRODUCT if has_transactions else ORIGINAL
    names = set(products + SUPPORT + LIBRARIES)
    base.require(len(manifest) == len(names)
                 and {Path(row["snapshot"]).name for row in manifest} == names, f"{name}: exact frozen input set")
    for row in manifest:
        path = Path(row["snapshot"])
        root = PROJECT / "tests" if path.name in SUPPORT else CORE if path.name in LIBRARIES else source
        base.require(path.parent == directory and Path(row["source"]) == root / path.name
                     and base.digest(path) == row["sha256"] == base.digest(root / path.name),
                     f"{name}: current and frozen input identity {path.name}")
    base.require(result["status"] == "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
                 and result["compileExit"] == 0 and result["testExit"] == int(failure)
                 and result["expectedFailure"] is failure and result["nativeUnityExecution"] is False
                 and result["harmonyExecution"] is True and result["codecRevision"] == 241
                 and result["projection"] == "none; complete product source files"
                 and Path(result["source"]) == source and Path(result["out"]) == directory,
                 f"{name}: status, execution and explicit substitute boundary")
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    executable = directory / "shrine-transactions.exe"
    compiled = products + ("ShrineTransactionTests.cs",)
    command = [str(compiler), "/nologo", "/utf8output", "/langversion:5", "/optimize-",
               f"/out:{executable}", f"/reference:{directory / '0Harmony.dll'}",
               *(str(directory / item) for item in compiled)]
    compiler_identity = {"path": str(compiler), "sha256": base.digest(compiler)}
    base.require(result["compileCommand"] == command and result["compiler"] == compiler_identity,
                 f"{name}: exact genuine compiler command and identity")
    base.require(result["compiledInputs"] == [base.identity(directory / item) for item in compiled]
                 and result["executable"] == base.identity(executable),
                 f"{name}: full compiled source and executable identities")
    if lines is None:
        lines = (directory / "test.log").read_text(encoding="utf-8-sig").splitlines()
    cases = [line for line in lines if line.startswith(("PASS ", "FAIL "))]
    failures = [line for line in cases if line.startswith("FAIL ")]
    case_names = [line[5:].split(" :: ", 1)[0] for line in cases]
    fixture = (directory / "ShrineTransactionTests.cs").read_text(encoding="utf-8-sig")
    declared = re.findall(r'^\s+Case\("([^"]+)", delegate', fixture, re.MULTILINE)
    base.require(len(cases) == result["checks"] == CHECKS and len(set(case_names)) == CHECKS
                 and case_names == declared, f"{name}: every unique declared case in order")
    summary = [line for line in lines if line.startswith("SHRINE-TRANSACTIONS ")]
    base.require(summary == result["summary"] == [
                     f"SHRINE-TRANSACTIONS checks={CHECKS} failures={len(failures)} harmony=actual native=fixture unity=0"]
                 and failures == result["failures"] and bool(failures) is failure,
                 f"{name}: exact summary and preserved counterexamples")
    return {
        "result": base.identity(directory / "result.json"), "manifest": base.identity(directory / "inputs.json"),
        "log": base.identity(directory / "test.log"), "compileLog": base.identity(directory / "compile.log"),
        "executable": result["executable"], "compiler": result["compiler"], "checks": len(cases),
        "caseNames": case_names, "failures": failures,
        "failureNames": [line[5:].split(" :: ", 1)[0] for line in failures],
        "inputs": {item: base.digest(directory / item) for item in names},
    }


def read_incremental_run(directory, name, expected_failures, after):
    source = Path(base.load(directory / "result.json")["source"]).resolve()
    review = base.load(source.parent / "result.json")
    manifest = base.load(source / "inputs.json")
    current = {path.name: path for path in (PROJECT / "src").glob("*.cs")}
    names = [Path(row["snapshot"]["path"]).name for row in manifest]
    base.require(review["status"] == "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
                 and review["wholeBuild"]["sourceFreeze"] == base.identity(source / "inputs.json")
                 and len(names) == len(set(names)) == 284 and set(names) == set(current),
                 name + ": reviewed exact complete source freeze")
    changed = set()
    for row in manifest:
        path = Path(row["snapshot"]["path"])
        base.require(path.parent == source and row["snapshot"] == base.identity(path)
                     and row["source"]["sha256"] == base.digest(path), name + ": frozen source " + str(path))
        if base.digest(path) != base.digest(current[path.name]):
            changed.add(path.name)
    before = read_run(directory, name, source, True, True)
    base.require(before["caseNames"] == after["caseNames"] and before["compiler"] == after["compiler"]
                 and len(before["failures"]) == expected_failures
                 and set(before["inputs"]) == set(after["inputs"])
                 and {item for item in after["inputs"] if before["inputs"][item] != after["inputs"][item]}
                 == changed == {SHRINES, TRANSACTIONS}, name + ": exact matched counterexamples and full source changes")
    return before, base.identity(source / "inputs.json"), base.identity(source.parent / "result.json")


def verify_contract_checks(directory):
    result = base.load(directory / "result.json")
    manifest = base.load(directory / "inputs.json")
    lines = (directory / "test.log").read_text(encoding="utf-8-sig").splitlines()
    cases = (
        ("native-claim", lambda data, rows, log: data.update(nativeUnityExecution=True)),
        ("harmony-not-executed", lambda data, rows, log: data.update(harmonyExecution=False)),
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


def mutate_file(path, old, new):
    original = path.read_bytes()
    candidates = [(old.encode("utf-8"), new.encode("utf-8"))]
    if "\n" in old:
        candidates.append((old.replace("\n", "\r\n").encode("utf-8"),
                           new.replace("\n", "\r\n").encode("utf-8")))
    matches = [(left, right) for left, right in candidates if original.count(left) == 1]
    base.require(len(matches) == 1, f"Unique byte-preserving mutant anchor: {path.name}: {old}")
    left, right = matches[0]
    offset = original.index(left)
    path.write_bytes(original.replace(left, right, 1))
    return {"old": old, "new": new, "byteOffset": offset, "oldBytes": len(left), "newBytes": len(right)}


MUTANTS = (
    ("use-magic", RULES,
     "BitConverter.ToUInt32(data, 0) != WireMagic || data[4] != MsgUse", "data[4] != MsgUse", "shape-magic"),
    ("use-positive-id", RULES,
     "BitConverter.ToInt32(data, UseShrineIdOffset) <= 0", "BitConverter.ToInt32(data, UseShrineIdOffset) == 0",
     "shape-positive-id"),
    ("state-host-sender", RULES, "if (data[5] != 0) return false;", "if (data[5] > 3) return false;",
     "state-host-sender"),
    ("state-zero-transaction", RULES,
     "txn == 0 || BitConverter.ToUInt32(data, StateBindingOffset) == 0",
     "BitConverter.ToUInt32(data, StateBindingOffset) == 0", "state-zero-transaction"),
    ("owner-key", RULES, "this.slot = slot;", "this.slot = 0;", "ledger-owner-key-independent"),
    ("binding-key", RULES, "this.binding = binding;", "this.binding = 0;", "ledger-binding-key-independent"),
    ("premature-consumption", RULES, "decision.verdict = ShrineVerdict.Reserved;",
     "NoteUse(request.shrineId); decision.verdict = ShrineVerdict.Reserved;", "reservation-before-commit"),
    ("verdict-eviction", RULES, "if (verdicts.Count >= MaxVerdicts ||",
     "if (verdicts.Count >= MaxVerdicts) verdicts.Clear();\n            if (verdicts.Count >= MaxVerdicts ||",
     "ledger-capacity-no-eviction"),
    ("already-donated", RULES,
     "&& (request.donationSlot == 0 || (beholsterDonationMask & (1 << (request.donationSlot - 1))) == 0)",
     "", "ledger-donation-already-committed"),
    ("completion-conflict", RULES,
     "request.outcome == prior.outcome && request.cellX == prior.cellX && request.cellY == prior.cellY",
     "true", "ledger-completion-once"),
    ("owner-generation", TRANSACTIONS, "|| owner.connectionGeneration != lease.ownerGeneration", "",
     "queued-generation-changed"),
    ("owner-handle", TRANSACTIONS, "!owner.handle.Equals(lease.ownerHandle)", "false",
     "queued-owner-handle-changed"),
    ("owner-slot", TRANSACTIONS, "owner.assignedSlot != lease.ownerSlot || ", "", "queued-owner-slot-changed"),
    ("local-player", TRANSACTIONS,
     "|| !ReferenceEquals(lease.localPlayer, GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null)",
     "", "client-player-replaced"),
    ("local-participant", TRANSACTIONS, "|| lease.localParticipant != participantId", "",
     "client-participant-replaced"),
    ("host-binding", TRANSACTIONS, "current.originBinding != lease.hostBinding || ", "",
     "client-host-binding-retires-deferred"),
    ("queue-copy", SHRINES, "pending.packet = (byte[])packet.Clone();", "pending.packet = packet;",
     "queued-packet-is-frozen"),
    ("queue-deadline", SHRINES,
     "Time.unscaledTime - pending.receivedAt >= ShrineRequestTotalTimeout",
     "Time.unscaledTime - pending.receivedAt > ShrineRequestTotalTimeout", "queued-deadline-is-exclusive"),
    ("queue-rewind", SHRINES, "|| Time.unscaledTime < pending.receivedAt", "", "queued-clock-rewind"),
    ("pose-age", SHRINES, "age < 0 || age > ShrinePoseMaxAge", "age < 0", "host-stale-pose"),
    ("actual-shrine-range", SHRINES,
     "request.inRange = shrine != null && ShrineRequesterInRange(pending.slot, shrine.transform.position);",
     "request.inRange = shrine != null && ShrineRequesterInRange(pending.slot, new Vector2(fields.x, fields.y));",
     "host-range-uses-shrine"),
    ("wire-sender", SHRINES, "fields.senderSlot != connection.assignedSlot ||",
     "(fields.senderSlot != connection.assignedSlot && fields.senderSlot != 0) ||", "host-zero-slot-spoof"),
    ("wire-origin", SHRINES, "fields.requesterBinding != currentEnvelopeBinding\n                || ",
     "", "host-envelope-binding"),
    ("blank-route", SHRINES, "(hostRoll != (advanced != null && advanced.IsBlankShrine))", "false",
     "blank-without-host-roll-rejected"),
    ("duplicate-native", SHRINES,
     """if (decision.verdict == ShrineVerdict.Reserved && kind == ShrineUseKind.Consumption
                && !decision.duplicate && (hostRoll || rule.hostExecutes))""",
     """if ((decision.verdict == ShrineVerdict.Reserved || decision.verdict == ShrineVerdict.Granted)
                && kind == ShrineUseKind.Consumption && (hostRoll || rule.hostExecutes))""",
     "challenge-duplicate-native-once"),
    ("deferred-budget", SHRINES,
     """int budget = HostShrineUsesPerFrame;
                List<PendingShrineInteraction> snapshot""",
     """int budget = int.MaxValue;
                List<PendingShrineInteraction> snapshot""", "client-deferred-native-budget"),
    ("shared-send-budget", SHRINES, "int sendBudget = 4;", "int sendBudget = int.MaxValue;",
     "client-expiry-send-budget"),
    ("native-failure-success", TRANSACTIONS,
     """LogBoth("Shrine native execution quarantined: " + error.Message);
                return false;""",
     """LogBoth("Shrine native execution quarantined: " + error.Message);
                return true;""", "deferred-failure-is-not-success"),
    ("postfix-lost-outcome", SHRINES,
     """public static void ShrineEffectPostfix(object __state)
        {""",
     """public static void ShrineEffectPostfix(object __state)
        {
            if (Instance != null) Instance.capturedShrineOutcome = ShrineOutcome.None;""",
     "deferred-world-capture-survives-postfix"),
    ("iterator-bookkeeping", SHRINES,
     "__result = new ShrineConversationIterator(plugin, __instance, __result);", "return;",
     "advanced-conversation-held-until-effect"),
    ("exact-replay-target", TRANSACTIONS, "if (!accepted.targetBound)", "if (accepted.shrine == null)",
     "queued-state-exact-instance"),
    ("completed-state-receipt-evicted", SHRINES,
     "if (entry.done) { NoteShrineReplayDone(entry); return true; }",
     """if (entry.done && !spawn) entry.done = entry.attempted = accepted.stateAttempted = accepted.stateDone = false;
                if (entry.done) { NoteShrineReplayDone(entry); return true; }""",
     "host-duplicate-native-state-once"),
    ("post-gate-state", SHRINES,
     """if (gateFailed || shrine == null || ShrineIdOf(shrine) != pending.shrineId
                    || !ShrineHeldStateCurrent(pending)""",
     """if (gateFailed || shrine == null || ShrineIdOf(shrine) != pending.shrineId""",
     "deferred-gate-callback-changes-held-state"),
    ("publish-reentry", TRANSACTIONS,
     """capturingShrineOutcome = false;
            try
            {
                ShrineAuthorityTransaction transaction""",
     """EndShrineNative(invocation);
            try
            {
                ShrineAuthorityTransaction transaction""", "host-publish-native-reentry"),
    ("retired-outcome-receipts", TRANSACTIONS,
     "// Admission loss retires work, not the record of native writes already attempted on this floor.",
     """replayedShrineOutcomes.Clear();
            foreach (ShrineAcceptedState receipt in retainedShrineReplayStates) receipt.outcomeReplay = null;""",
     "recovery-completed-outcome-once"),
    ("retired-state-receipts", TRANSACTIONS,
     "// Admission loss retires work, not the record of native writes already attempted on this floor.",
     "acceptedShrineStates.Clear(); retainedShrineReplayStates.Clear(); appliedSpentShrineStates.Clear();",
     "recovery-native-state-once"),
    ("retired-authority-records", TRANSACTIONS,
     "// Admission loss retires work, not the record of native writes already attempted on this floor.",
     "shrineTransactions.Clear(); shrineDeliveries.Clear(); shrineDeliveryOrder.Clear();",
     "host-transport-replays-committed-outcome"),
    ("retired-payment-records", TRANSACTIONS,
     "retiredShrineSettlements[pending.txn] = pending;", "", "roundtrip-paid-after-recovery"),
    ("retired-payment-capacity", SHRINES,
     "pendingShrineUses.Count + retiredShrineSettlements.Count >= PendingLocalShrineCapacity",
     "pendingShrineUses.Count >= PendingLocalShrineCapacity", "recovery-retired-payment-capacity"),
    ("settlement-local-binding", TRANSACTIONS,
     "previous.localBinding == current.localBinding && ", "", "recovery-new-binding-cannot-settle-old-payment"),
    ("settlement-local-player", TRANSACTIONS,
     "&& ReferenceEquals(previous.localPlayer, current.localPlayer)", "",
     "recovery-new-player-cannot-settle-old-payment"),
    ("settlement-host-generation", TRANSACTIONS,
     "previous.hostGeneration == current.hostGeneration && ", "", "recovery-new-host-cannot-settle-old-payment"),
    ("authority-renewal-generation", TRANSACTIONS,
     "previous.ownerGeneration == current.ownerGeneration && ", "", "host-renewal-owner-generation-fence"),
    ("authority-renewal-owner", TRANSACTIONS,
     "ReferenceEquals(previous.owner, current.owner) && ", "", "host-renewal-exact-owner-fence"),
    ("settlement-reuses-native-entry", SHRINES,
     "PendingShrineInteraction copy = (PendingShrineInteraction)MemberwiseClone();",
     "PendingShrineInteraction copy = this;", "recovery-clones-settlement-not-native-work"),
    ("retired-native-payment-success", TRANSACTIONS,
     "if (pending.effectStarted && !pending.effectDone) pending.failed = true;", "",
     "recovery-native-callback-no-retry"),
    ("host-retired-native-unsealed", SHRINES,
     "if (exists && transaction.nativeAttempted && transaction.failed)", "if (false)",
     "host-native-retirement-quarantined"),
    ("old-floor-keeps-receipts", TRANSACTIONS,
     "if (newRun || clearLedger)", "if (newRun)", "recovery-new-floor-can-reuse-receipt-key"),
    ("old-floor-keeps-payments", TRANSACTIONS,
     "retiredShrineSettlements.Clear();", "", "recovery-floor-change-clears-settlements"),
    ("retired-host-commit-rejected", SHRINES,
     "if (hostEffect && pending.settlementOnly && pending.cancelled && !pending.failed)", "if (false)",
     "roundtrip-host-commit-before-client-retirement"),
    ("delivery-retirement-loses-outbox", TRANSACTIONS,
     "// Admission loss retires work, not the record of native writes already attempted on this floor.",
     "shrineDeliveries.Clear(); shrineDeliveryOrder.Clear();", "delivery-host-admission-without-requester"),
    ("delivery-generation", TRANSACTIONS, "&& target.peer.connectionGeneration == target.generation ", "",
     "delivery-target-generation-fence"),
    ("delivery-handle", TRANSACTIONS, "&& target.handle.Equals(target.peer.handle)", "",
     "delivery-target-handle-fence"),
    ("delivery-exact-peer", TRANSACTIONS,
     "&& peers.TryGetValue(target.handle, out current) && ReferenceEquals(current, target.peer)", "",
     "delivery-target-exact-peer-fence"),
    ("delivery-slot", TRANSACTIONS, "target.peer.assignedSlot == target.slot && ", "",
     "delivery-target-slot-fence"),
    ("delivery-participant", TRANSACTIONS, "&& target.peer.participantId == target.participant", "",
     "delivery-target-participant-fence"),
    ("delivery-follows-current-binding", TRANSACTIONS,
     """&& target.peer.assignedSlot == target.slot && target.peer.originBinding == target.binding
                && target.peer.connectionGeneration == target.generation && target.peer.participantId == target.participant
                && peers.TryGetValue(target.handle, out current) && ReferenceEquals(current, target.peer)
                && RemoteIdentityAdmitted(target.slot, target.binding, target.peer);""",
     """&& target.peer.assignedSlot == target.slot
                && target.peer.connectionGeneration == target.generation && target.peer.participantId == target.participant
                && peers.TryGetValue(target.handle, out current) && ReferenceEquals(current, target.peer)
                && RemoteIdentityAdmitted(target.slot, target.peer.originBinding, target.peer);""",
     "delivery-target-binding-fence"),
    ("delivery-sdk-sent-is-receipt", TRANSACTIONS,
     "target.due = now + ShrineStateRepeatSeconds;", "target.due = float.PositiveInfinity;",
     "observer-sdk-sent-is-not-receipt"),
    ("delivery-wouldblock-discard", TRANSACTIONS, "if (result != SendResult.Sent) continue;",
     "if (result != SendResult.Sent) { target.retired = true; continue; }", "observer-all-wouldblock-recovers"),
    ("delivery-relay-before-state-sent", TRANSACTIONS, "if (result != SendResult.Sent) continue;",
     "if (result != SendResult.Sent) { target.stateSent = true; continue; }",
     "observer-state-wouldblock-orders-relay"),
    ("delivery-clock-rewind", TRANSACTIONS, "if (now < candidate.lastAttempt) candidate.due = now;", "",
     "delivery-clock-rewind"),
    ("delivery-send-budget", TRANSACTIONS, "private const int ShrineDeliverySendsPerTick = 4;",
     "private const int ShrineDeliverySendsPerTick = 8;", "delivery-retry-send-budget"),
    ("delivery-separate-reply-budget", TRANSACTIONS, "shrineDeliveryBudget--;", "",
     "delivery-combined-host-send-budget"),
    ("delivery-reentrant-budget", TRANSACTIONS, "if (shrineDeliveryActive || IsClient || !hosting || !TransportReady)",
     "if (IsClient || !hosting || !TransportReady)", "delivery-callback-does-not-expand-send-budget"),
    ("delivery-recaptures-audience", TRANSACTIONS,
     "if (!ShrineDeliveryCurrent(delivery)) continue;",
     "if (!ShrineDeliveryCurrent(delivery)) continue;\n                    delivery.targets = CaptureShrineAudience();",
     "delivery-original-audience-only"),
    ("committed-local-outcome-dropped", TRANSACTIONS,
     """if (transaction.outcome != ShrineOutcome.None)
                EnqueueShrineReplay(key, decision.stateFlags, true, transaction.cell, transaction.outcome, lease);""",
     """if (false)
                EnqueueShrineReplay(key, decision.stateFlags, true, transaction.cell, transaction.outcome, lease);""",
     "delivery-native-send-exception-isolated"),
    ("replay-queue-drops-unrecorded-work", SHRINES,
     "entry = new ShrineReplayEntry();",
     "if (pendingShrineReplays.Count >= ShrineReplayCapacity) return false;\n            entry = new ShrineReplayEntry();",
     "replay-capacity-retains-committed-work"),
    ("replay-committed-deadline", SHRINES,
     """budget--;
                    if (!ShrineLeaseCurrent(entry.lease)) continue;""",
     """budget--;
                    if (!ShrineLeaseCurrent(entry.lease) || Time.unscaledTime - entry.queuedAt >= ShrineRequestTotalTimeout) continue;""",
     "replay-committed-age-does-not-erase-payment"),
    ("replay-receipt-capacity", SHRINES,
     "private const int ShrineOutcomeDedupeCapacity = ShrineUseLedger.MaxVerdicts;",
     "private const int ShrineOutcomeDedupeCapacity = 256;", "replay-receipt-capacity-matches-ledger"),
    ("replay-conflicting-cell-overwrites-first", SHRINES,
     "if (entry.outcome != outcome || entry.cell.x != cell.x || entry.cell.y != cell.y) return false;",
     "entry.outcome = outcome; entry.cell = cell;", "replay-overflow-conflicting-cell-fenced"),
    ("replay-no-admission-renewal", TRANSACTIONS,
     "ShrineReplayEntry copy = entry.CopyForReplay(renewed);",
     "return entry;\n            ShrineReplayEntry copy = entry.CopyForReplay(renewed);",
     "replay-recovery-without-wire-resend"),
    ("replay-renews-captured-entry", SHRINES,
     "ShrineReplayEntry copy = (ShrineReplayEntry)MemberwiseClone();", "ShrineReplayEntry copy = this;",
     "replay-renewal-clones-unattempted-entry"),
    ("replay-reentrant-native-budget", SHRINES,
     "if (shrineReplayActive || shrineNativeInvocation != null) return;",
     "if (shrineNativeInvocation != null) return;", "replay-callback-cannot-expand-native-budget"),
    ("replay-permanent-missing-dependency-slot", SHRINES,
     "// Missing dependencies rejoin through the bounded round-robin refill, not a permanent queue slot.",
     "else QueueShrineReplay(entry);", "replay-backlog-missing-dependency-fairness"),
    ("repeat-consumes-transaction-capacity", SHRINES,
     "int count = repeat ? repeatedShrineStates.Count : acceptedShrineStates.Count;",
     "int count = repeatedShrineStates.Count + acceptedShrineStates.Count;",
     "replay-repeat-capacity-separate"),
    ("repeat-forgets-native-receipt", TRANSACTIONS,
     """ShrineAcceptedState previous;
                if (appliedSpentShrineStates.TryGetValue""",
     """appliedSpentShrineStates.Clear();
                ShrineAcceptedState previous;
                if (appliedSpentShrineStates.TryGetValue""", "replay-repeat-no-double-native-write"),
    ("repeat-inherits-replacement-target", TRANSACTIONS,
     "!ReferenceEquals(previous.shrine, accepted.shrine)", "false", "replay-repeat-replacement-not-applied"),
    ("repeat-inherits-conflicting-donation", TRANSACTIONS,
     "|| ShrineRules.StateDonationSlotOf(previous.flags) != ShrineRules.StateDonationSlotOf(accepted.flags)",
     "", "replay-repeat-donation-conflict-not-applied"),
)


def execute(command, log, expected=0):
    with log.open("wb") as stream:
        process = subprocess.run(list(map(str, command)), cwd=PROJECT, stdout=stream, stderr=subprocess.STDOUT)
    base.require(process.returncode == expected, f"Command failed ({process.returncode}): {log}")
    return {"command": list(map(str, command)), "exit": process.returncode, "log": base.identity(log)}


def verify_native_contract(out, build, after):
    compiler = Path(after["compiler"]["path"])
    source = PROJECT / "tests/ShrineNativeContractTests.cs"
    frozen = out / source.name
    library = CORE / "Mono.Cecil.dll"
    frozen_library = out / library.name
    shutil.copy2(library, frozen_library)
    base.require(base.digest(frozen) == base.digest(source) and base.digest(frozen_library) == base.digest(library),
                 "Native contract frozen inputs")
    game = PROJECT.parent / "EtG_Data/Managed/Assembly-CSharp.dll"
    artifact = Path(build["artifact"]["path"])
    before = [base.identity(path) for path in (compiler, game, artifact, source, library)]
    exe = out / "shrine-native-contract.exe"
    compilation = execute([compiler, "/nologo", "/utf8output", "/langversion:5", "/optimize-",
                           f"/out:{exe}", f"/reference:{frozen_library}", frozen],
                          out / "native-contract-compile.log")
    il = out / "native-contract-il.txt"
    execution = execute([exe, game, artifact, il], out / "native-contract.log")
    lines = (out / "native-contract.log").read_text(encoding="utf-8-sig").splitlines()
    cases = [line for line in lines if line.startswith(("PASS ", "FAIL "))]
    summary = [line for line in lines if line.startswith("SHRINE-NATIVE-CONTRACT ")]
    base.require(len(cases) == len(set(cases)) == CONTRACT_CHECKS and all(line.startswith("PASS ") for line in cases)
                 and summary == [f"SHRINE-NATIVE-CONTRACT checks={CONTRACT_CHECKS} failures=0 nativeUnityExecution=False"],
                 "Native metadata/IL contract checks, not Unity execution")
    base.require(before == [base.identity(Path(row["path"])) for row in before], "Native contract unchanged inputs")
    return {"compile": compilation, "execution": execution, "inputs": before, "executable": base.identity(exe),
            "cecilSnapshot": base.identity(frozen_library), "il": base.identity(il), "checks": CONTRACT_CHECKS,
            "caseNames": [line[5:] for line in cases], "nativeUnityExecution": False}


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "after", "source-before", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--recovery-before", type=Path, required=True)
    parser.add_argument("--delivery-before", type=Path, required=True)
    args = parser.parse_args()
    before, after, source_before, build, out = (path.resolve() for path in
        (args.before, args.after, args.source_before, args.build, args.out))
    out.mkdir()
    dependencies = (Path(__file__).resolve(), Path(base.__file__).resolve(),
                    PROJECT / "tests/ShrineNativeContractTests.cs")
    for path in dependencies:
        shutil.copy2(path, out / path.name)
    result = {
        "status": "INCOMPLETE", "nativeUnityExecution": False, "harmonyExecution": True,
        "boundary": "Real Harmony executes complete product shrine sources against controlled native/transport substitutes; "
                    "genuine Unity/game APIs are compile and metadata/IL evidence only.",
        "mutations": [], "mutationFailures": [], "dependencies": [base.identity(path) for path in dependencies],
        "invocation": {"argv": sys.argv, "cwd": str(Path.cwd()), "windir": os.environ["WINDIR"],
                       "python": base.identity(Path(sys.executable)), "powershell": base.identity(base.PWSH),
                       "before": str(before), "after": str(after), "sourceBefore": str(source_before),
                       "recoveryBefore": str(args.recovery_before.resolve()),
                       "deliveryBefore": str(args.delivery_before.resolve()),
                       "build": str(build), "out": str(out)},
    }
    try:
        previous = base.load(source_before.parent / "result.json")
        base.require(previous["status"] == "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
                     and previous["wholeBuild"]["sourceFreeze"] == base.identity(source_before / "inputs.json"),
                     "Reviewed complete protocol-129 baseline source freeze")
        baseline = base.load(source_before / "inputs.json")
        base.require(len(baseline) == 283, "Baseline complete source count")
        for row in baseline:
            path = Path(row["snapshot"]["path"])
            base.require(path.parent == source_before and row["snapshot"] == base.identity(path)
                         and row["source"]["sha256"] == base.digest(path), "Baseline frozen source " + str(path))
        left = read_run(before, "before", source_before, True, False)
        right = read_run(after, "after", PROJECT / "src", False, True)
        result["before"], result["after"] = left, right
        base.require(left["caseNames"] == right["caseNames"] and left["compiler"] == right["compiler"]
                     and len(left["failures"]) == BASELINE_FAILURES, "Exact matched baseline counterexamples and compiler")
        base.require(set(right["inputs"]) == set(left["inputs"]) | {TRANSACTIONS}
                     and {name for name in left["inputs"] if left["inputs"][name] != right["inputs"][name]}
                     == {SHRINES, RULES}, "Exact product changes with identical fixture, runner and Harmony libraries")
        result["recoveryBefore"], result["recoverySourceFreeze"], result["recoverySourceReview"] = read_incremental_run(
            args.recovery_before.resolve(), "recovery-before", RECOVERY_FAILURES, right)
        result["deliveryBefore"], result["deliverySourceFreeze"], result["deliverySourceReview"] = read_incremental_run(
            args.delivery_before.resolve(), "delivery-before", DELIVERY_FAILURES, right)
        result["verifierContract"] = verify_contract_checks(after)
        result["wholeBuild"] = base.verify_whole_build(
            build, source_before, right, out, expected_count=284, baseline_count=283,
            added=TRANSACTIONS, changed=CHANGED, tested=PRODUCT)
        base.require(result["wholeBuild"]["compiler"]["sha256"] == right["compiler"]["sha256"],
                     "Product fixture and genuine whole build compiler binary")
        result["nativeContract"] = verify_native_contract(out, result["wholeBuild"], right)
        for name, filename, old, new, counterexample in MUTANTS:
            try:
                source = out / ("source-" + name)
                source.mkdir()
                for item in PRODUCT:
                    shutil.copy2(after / item, source / item)
                change = mutate_file(source / filename, old, new)
                run = out / ("mutant-" + name)
                receipt = base.shell(PROJECT / "tests/test_shrine_transactions.ps1",
                                     ["-Source", source, "-Out", run, "-ExpectFailure"], out / (name + ".log"))
                reviewed = read_run(run, name, source, True, True)
                base.require(reviewed["caseNames"] == right["caseNames"] and reviewed["compiler"] == right["compiler"],
                             f"{name}: same cases and compiler")
                base.require(set(reviewed["inputs"]) == set(right["inputs"])
                             and {item for item in right["inputs"] if reviewed["inputs"][item] != right["inputs"][item]}
                             == {filename}, f"{name}: isolated source mutation")
                base.require(counterexample in reviewed["failureNames"], f"{name}: intended executable counterexample")
                result["mutations"].append({"name": name, "change": change, "source": base.identity(source / filename),
                                            "receipt": receipt, "review": reviewed})
                print("SHRINE MUTATION REJECTED " + name, flush=True)
            except Exception as error:
                result["mutationFailures"].append({"name": name, "failure": repr(error)})
                print("SHRINE MUTATION UNVERIFIED " + name + ": " + str(error), flush=True)
        for path in dependencies:
            base.require(base.digest(path) == base.digest(out / path.name), "Frozen verifier dependency " + path.name)
        base.require(not result["mutationFailures"] and len(result["mutations"]) == len(MUTANTS),
                     "Incomplete mutation verification: " + ", ".join(row["name"] for row in result["mutationFailures"]))
        result["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
        print("SHRINE_TRANSACTION_REVIEW " + str(out), flush=True)
    except Exception as error:
        result["failure"] = repr(error)
        raise
    finally:
        base.write_json(out / "result.json", result)


if __name__ == "__main__":
    main()
