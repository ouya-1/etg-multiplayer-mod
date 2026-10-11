"""Bind terminal recovery evidence to exact compiled sources and named counterexamples."""
import argparse
import copy
from pathlib import Path
import re
import shutil

import test_player_shot_lease_review as base
import test_recovery_commit_review as recovery
import test_recovery_handshake_review as nonce

PROJECT = base.PROJECT
RECONNECT = "EtgMultiplayerReconnect.cs"
CONTINUATION = "EtgMultiplayerHostContinuation.cs"
LIFECYCLE = "EtgMultiplayerLifecycle.cs"
COMMIT = "EtgMultiplayerRecoveryCommit.cs"
COMPLETION = "EtgMultiplayerRecoveryCompletion.cs"
PRODUCT = (RECONNECT, CONTINUATION, LIFECYCLE, COMMIT, "EtgMultiplayerVitals.cs",
           "EtgMultiplayerProtocol.cs", "EtgMultiplayerMeterWire.cs", "EtgMultiplayerReliableStream.cs",
           "EtgMultiplayerMod.cs", "EtgMultiplayerIdentity.cs")
SUPPORT = ("RecoveryCompletionTests.cs", "test_recovery_completion.ps1")
GENERATED = "CompletionProductMembers.cs"
VERIFIER = PROJECT / "tests/verify_recovery_completion_spans.ps1"
DOWN = ("health armor set:etgm-down roll-stop gun-stop gun-render hand-render damage-protection "
        "velocity collisions immobile color clip-lookup animation-play clear:etgm-reconnect").split()
REVIVE = ("health armor vulnerability damage-protection clear:etgm-down clear:etgm-results gun-render "
          "hand-render collisions velocity body-reinitialize immobile color animation-stop input-state "
          "invulnerability clear:etgm-reconnect").split()
RETIREMENTS = (
    "ticket nonce checkpoint checkpoint-id checkpoint-epoch checkpoint-layout checkpoint-transfer checkpoint-prepared "
    "instance player player-destroyed health health-destroyed inventory consumables manager dungeon data descriptor "
    "loading wire run epoch binding floor transport-generation identity-generation identity-binding admission "
    "journal receipt preparation preparation-flag recovery-owner recovery-damage coop-owner coop-id coop-damage "
    "coop-collisions coop-color downed phase recovery-start send-timer debug god-mode god-member suppress-animation "
    "settlement-pending settlement-final hit drop rescue shot mesh completed-epoch host-completed-epoch vitals-owner "
    "life-owner native-health native-armor native-maximum native-damage native-deaths native-force-zero"
).split()
OBJECTS = ("specRigidbody CurrentGun CurrentSecondaryGun knockbackDoer sprite spriteAnimator primaryHand secondaryHand").split()
VITALS = ("sequence flags health maximum armor damageTaken armorLost deaths hitboxOffset hitboxSize "
          "equipText curse statusBits lastPacket").split()
LIFE = ("identity deaths revivedDeaths reviveFloor downed rescuer progress phase reason profile lifeRevision "
        "anchor committedPublished episodeStart episodeTicks recoveryStart").split()
CASES = ["completion-client-empty-run-id-journal", "completion-client-empty-run-id-checkpoint"]
CASES += ["completion-current-" + mode + "-" + route
         for mode in ("alive", "down", "revive", "robot", "already-alive", "armor-only")
         for route in ("journal", "checkpoint")]
CASES += ["completion-" + case for case in (
    "staged-until-native-end", "reentry", "frozen-packet", "future-journal-receipt", "absent-core")]
CASES += ["completion-reject-" + case for case in ("malformed-core", "wrong-core-slot", "drop-zero", "drop-negative")]
CASES += ["completion-sequence-wrap-" + case for case in ("newer", "absent")]
CASES += ["completion-fault-" + mode + "-" + point + "-" + when
          for mode, points in (("down", DOWN), ("revive", REVIVE)) for point in points for when in ("before", "after")]
CASES += ["completion-retire-boundary-" + mode + "-" + point
          for mode, points in (("down", DOWN), ("revive", REVIVE)) for point in points]
CASES += ["completion-retire-" + case for case in RETIREMENTS]
CASES += ["completion-retire-" + kind + "-" + member for member in OBJECTS for kind in ("native", "destroyed")]
CASES += ["completion-retire-vitals-" + member for member in VITALS]
CASES += ["completion-retire-life-" + member for member in LIFE]
CASES += ["completion-capacity-and-destroyed-owner", "completion-protection-saved", "completion-protection-god",
          "ordinary-down-and-revive", "ordinary-replacement-does-not-inherit-snapshot"]
SUMMARY = ("RECOVERY-COMPLETION checks={checks} failures={failures} native=fixture unity=0 "
           "journal=receipt-boundary lifecycle=product persistence=boundary")


def read_run(directory, source, has_completion, failure, *, cases=CASES, result=None, manifest=None, lines=None):
    result = base.load(directory / "result.json") if result is None else result
    manifest = base.load(directory / "inputs.json") if manifest is None else manifest
    inputs = directory / "inputs"
    product = PRODUCT + ((COMPLETION,) if has_completion else ())
    names = product + SUPPORT + ("extract_product_members.ps1",)
    base.require(len(manifest) == len(names)
                 and [Path(row["snapshot"]["path"]).name for row in manifest] == list(names),
                 "Exact frozen completion input set")
    for row, name in zip(manifest, names):
        root = PROJECT / "tests" if name in SUPPORT else (
            PROJECT / "tools" if name == "extract_product_members.ps1" else source)
        base.require(row["original"] == nonce.sized_identity(root / name)
                     and row["snapshot"] == nonce.sized_identity(inputs / name)
                     and row["original"]["sha256"] == row["snapshot"]["sha256"],
                     "Original and frozen completion identity: " + name)
    base.require(result["status"] == ("COUNTEREXAMPLES" if failure else "PASS_OFFLINE_NOT_NATIVE")
                 and result["compileExit"] == 0 and result["testExit"] == int(failure)
                 and result["hasCompletion"] is has_completion and result["nativeUnityExecution"] is False
                 and result["nativeExecution"] == "fixture" and result["admissionExecution"] == "fixture"
                 and result["journalExecution"] == "receipt-boundary"
                 and result["lifecycleExecution"] == "projected-product"
                 and result["persistenceExecution"] == "boundary", "Completion execution and explicit boundaries")
    compiled = (GENERATED, "EtgMultiplayerProtocol.cs", "EtgMultiplayerMeterWire.cs",
                "EtgMultiplayerReliableStream.cs", SUPPORT[0]) + ((COMPLETION,) if has_completion else ())
    executable = directory / "RecoveryCompletionTests.exe"
    command = [str(nonce.COMPILER), "/nologo", "/utf8output", "/langversion:5", "/out:" + str(executable)]
    command += [str(inputs / name) for name in compiled]
    if has_completion:
        command += ["/define:RECOVERY_COMPLETION"]
    base.require(result["compileCommand"] == command and result["compiler"] == nonce.sized_identity(nonce.COMPILER)
                 and result["compiledInputs"] == [nonce.sized_identity(inputs / name) for name in compiled],
                 "Exact completion compiler and compiled inputs")
    base.require(result["testCommand"] == [str(executable)]
                 and result["executable"] == nonce.sized_identity(executable)
                 and result["compileLog"] == nonce.sized_identity(directory / "compile.log")
                 and result["testLog"] == nonce.sized_identity(directory / "tests.log"),
                 "Exact completion execution outputs")
    protocol = (inputs / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")
    base.require(re.findall(r"public const byte Revision = (\d+);", protocol) == ["131"], "Exact wire revision")
    lines = (directory / "tests.log").read_text(encoding="utf-8-sig").splitlines() if lines is None else lines
    observed = [line.split(" ", 2)[:2] for line in lines if line.startswith(("PASS ", "FAIL "))]
    failures = [name for status, name in observed if status == "FAIL"]
    base.require(len(cases) == len(set(cases)) and [name for _, name in observed] == cases,
                 "Complete ordered terminal counterexample set")
    base.require(result["checks"] == len(cases) and result["failures"] == len(failures) and bool(failures) is failure
                 and [line for line in lines if line.startswith("RECOVERY-COMPLETION ")] == [
                     SUMMARY.format(checks=len(cases), failures=len(failures))], "Exact completion summary")
    return {"result": base.identity(directory / "result.json"), "manifest": base.identity(directory / "inputs.json"),
            "log": base.identity(directory / "tests.log"), "compiler": result["compiler"],
            "executable": result["executable"], "compiledInputs": result["compiledInputs"], "checks": len(cases),
            "failures": failures, "inputs": {name: base.digest(inputs / name) for name in names}}


def verify_spans(directory, out, label, has_completion):
    target = out / (label + "-spans.json")
    receipt = base.shell(VERIFIER, ["-Run", directory, "-Out", target], out / (label + "-spans.log"))
    spans = base.load(target)
    base.require(spans["status"] == "PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE" and spans["contractVersion"] == 1
                 and spans["projectionMemberCount"] == (45 if has_completion else 42)
                 and spans["memberCount"] == (59 if has_completion else 42)
                 and spans["memberCount"] == len(spans["members"])
                 and spans["verifier"] == base.identity(VERIFIER)
                 and spans["manifest"] == base.identity(directory / "inputs" / (GENERATED + ".identity.json"))
                 and spans["generated"] == base.identity(directory / "inputs" / GENERATED), "Exact terminal Roslyn spans")
    return {"result": base.identity(target), "receipt": receipt, "members": spans["members"]}


def evidence_counterexamples(directory, *, cases=CASES):
    original = base.load(directory / "result.json")
    original_manifest = base.load(directory / "inputs.json")
    original_lines = (directory / "tests.log").read_text(encoding="utf-8-sig").splitlines()
    mutations = [
        ("native", lambda data, rows, lines: data.update(nativeUnityExecution=True)),
        ("native-boundary", lambda data, rows, lines: data.update(nativeExecution="product")),
        ("admission-boundary", lambda data, rows, lines: data.update(admissionExecution="product")),
        ("journal-boundary", lambda data, rows, lines: data.update(journalExecution="product")),
        ("lifecycle-boundary", lambda data, rows, lines: data.update(lifecycleExecution="fixture")),
        ("persistence-boundary", lambda data, rows, lines: data.update(persistenceExecution="product")),
        ("status", lambda data, rows, lines: data.update(status="COUNTEREXAMPLES")),
        ("compiler", lambda data, rows, lines: data["compiler"].update(sha256="0" * 64)),
        ("compiler-argument", lambda data, rows, lines: data["compileCommand"].append("/unsafe")),
        ("compiled-input", lambda data, rows, lines: data["compiledInputs"].pop()),
        ("input-omission", lambda data, rows, lines: rows.pop()),
        ("input-duplicate", lambda data, rows, lines: rows.append(copy.deepcopy(rows[0]))),
        ("input-hash", lambda data, rows, lines: rows[0]["snapshot"].update(sha256="0" * 64)),
        ("input-path", lambda data, rows, lines: rows[0]["original"].update(path="C:\\wrong.cs")),
        ("output-hash", lambda data, rows, lines: data["executable"].update(sha256="0" * 64)),
        ("test-command", lambda data, rows, lines: data["testCommand"].append("--skip")),
        ("log-hash", lambda data, rows, lines: data["testLog"].update(sha256="0" * 64)),
        ("case-omission", lambda data, rows, lines: lines.pop(0)),
        ("case-duplicate", lambda data, rows, lines: lines.insert(0, lines[0])),
        ("summary-duplicate", lambda data, rows, lines: lines.append(lines[-1])),
        ("count", lambda data, rows, lines: data.update(checks=1)),
    ]
    rejected = []
    for name, mutate in mutations:
        data, rows, lines = copy.deepcopy(original), copy.deepcopy(original_manifest), list(original_lines)
        mutate(data, rows, lines)
        try:
            read_run(directory, PROJECT / "src", True, False, cases=cases, result=data, manifest=rows, lines=lines)
        except (ValueError, KeyError, OSError) as error:
            rejected.append({"name": name, "error": str(error)})
        else:
            raise ValueError("Completion evidence corruption accepted: " + name)
    return rejected


def span_counterexamples(directory, out):
    original = base.load(directory / "inputs" / (GENERATED + ".identity.json"))
    mutations = (
        ("member-omission", lambda data: data["members"].pop()),
        ("member-name", lambda data: data["members"][0].update(member="wrong")),
        ("member-start", lambda data: data["members"][0].update(start=0)),
        ("member-length", lambda data: data["members"][0].update(length=1)),
        ("member-line", lambda data: data["members"][0].update(firstLine=0)),
        ("member-hash", lambda data: data["members"][0].update(sha256="0" * 64)),
        ("extractor", lambda data: data["extractor"].update(sha256="0" * 64)),
        ("parser-duplicate", lambda data: data["parser"].append(copy.deepcopy(data["parser"][0]))),
    )
    rejected = []
    for index, (name, mutate) in enumerate(mutations):
        data = copy.deepcopy(original)
        mutate(data)
        manifest = out / ("s%02d.json" % index)
        target = out / ("s%02d-out.json" % index)
        base.write_json(manifest, data)
        receipt = base.shell(VERIFIER, ["-Run", directory, "-Out", target, "-Manifest", manifest],
                             out / ("s%02d.log" % index), expected=1)
        base.require(not target.exists(), "Corrupted spans must not produce accepted evidence")
        rejected.append({"name": name, "manifest": base.identity(manifest), "receipt": receipt})
    return rejected


def edit(member, old, new="", count=1, file=COMPLETION):
    return file, member, old, new, count


CAPTURE = "CaptureClientRecoveryCompletion"
CURRENT = "RequireClientRecoveryCompletion"
APPLY = "ApplyClientRecoveryCompletion"
PUBLISH = "PublishClientRecoveryCompletion"
COMPLETE = "CompleteClientRecoveryHandshake"
MUTANTS = [
    ("completion-reentry", "completion-reentry",
     [edit(COMPLETE, "clientRecoveryCompletionActive || ")]),
    ("send-reentry", "completion-reentry", [edit("SendClientRecoveryHandshake",
        "if (clientRecoveryCompletionActive) return;", file=RECONNECT)]),
    ("native-reservation", "completion-fault-down-health-before", [
        edit(COMPLETE, "clientRecoveryCompletions.Add(player, completion);"),
        edit(COMPLETE, "PublishClientRecoveryCompletion(completion);",
             "clientRecoveryCompletions.Add(player, completion); PublishClientRecoveryCompletion(completion);")]),
    ("quarantine-retention", "completion-fault-down-health-before", [edit(COMPLETE,
        "if (completion != null && completion.started && !completion.completed) completion.failed = true;",
        "if (completion != null) clientRecoveryCompletions.Remove(completion.player);")]),
    ("capacity", "completion-capacity-and-destroyed-owner",
     [edit("ClientRecoveryCompletionCapacity", "= 8;", "= 9;")]),
    ("destroyed-retirement", "completion-capacity-and-destroyed-owner",
     [edit(COMPLETE, "if (owner == null) retired.Add(owner);", "{ }")]),
    ("early-publication", "completion-staged-until-native-end", [edit(COMPLETE,
        "completion.started = true;", "completion.started = true; PublishClientRecoveryCompletion(completion);")]),
    ("future-journal", "completion-future-journal-receipt", [edit(PUBLISH,
        "if (completion.journalReceipt != null) clientJournalRestores.Remove(completion.player);")]),
    ("future-completion", "completion-future-journal-receipt",
     [edit(PUBLISH, "clientRecoveryCompletions.Remove(completion.player);")]),
    ("preparation-retirement", "completion-current-alive-journal",
     [edit(PUBLISH, "ClearClientInventoryPreparation();")]),
    ("vitals-alias", "completion-current-alive-journal", [edit(PUBLISH,
        "nextHitSequence = completion.nextHit;", "localVitals = completion.after; nextHitSequence = completion.nextHit;")]),
    ("malformed-core", "completion-reject-malformed-core",
     [edit(CAPTURE, "RequireRecovery(packet[i] == 0,", "RequireRecovery(true,")]),
    ("core-slot", "completion-reject-wrong-core-slot", [edit(CAPTURE,
        "RequireRecovery(packet[RecoveryHandshakeVitalsOffset] == mySlot,", "RequireRecovery(true,")]),
    ("drop-counter", "completion-reject-drop-zero", [edit(CAPTURE,
        "RequireRecovery(nextDrop > 0,", "RequireRecovery(true,")]),
    ("serial-merge", "completion-sequence-wrap-newer", [edit(CAPTURE,
        "unchecked((int)(authoritative.sequence - completion.after.sequence)) > 0",
        "authoritative.sequence > completion.after.sequence")]),
    ("serial-zero", "completion-sequence-wrap-absent",
     [edit(CAPTURE, "if (completion.after.sequence == 0) completion.after.sequence = 1;")]),
    ("armor-only", "completion-current-armor-only-journal", [edit("SetClientRecoveryArmor",
        "bool reviveForArmor = value > 0f && !completion.forceZero && completion.health.IsDead;",
        "bool reviveForArmor = false;")]),
    ("context-lease", "completion-retire-epoch",
     [edit(CURRENT, "&& ClientRecoveryHandshakeCurrent(completion.handshake)")]),
    ("nonce-lease", "completion-retire-nonce",
     [edit(CURRENT, "&& completion.handshake.nonce == completion.nonce")]),
    ("journal-receipt-lease", "completion-retire-receipt",
     [edit(CURRENT, "ReferenceEquals(receipt, completion.journalReceipt)", "true")]),
    ("native-validators", "completion-retire-boundary-down-set:etgm-down", [edit("ValidateCoopNative",
        "if (validate != null) validate();", "", file=LIFECYCLE)]),
    ("completion-validator", "completion-retire-boundary-revive-invulnerability", [edit(APPLY,
        "Action validate = delegate { RequireClientRecoveryCompletion(completion); };",
        "Action validate = delegate { };")]),
    ("native-aliveness", "completion-retire-destroyed-specRigidbody", [edit("RecoveryCompletionObjectCurrent",
        " && (ReferenceEquals(expected, null) || expected != null)")]),
    ("vitals-copy", "completion-retire-vitals-deaths",
     [edit(CAPTURE, "before = CopyRecoveryVitals(localVitals)", "before = localVitals")]),
    ("life-copy", "completion-retire-life-deaths",
     [edit(CAPTURE, "lifeBefore = CopyRecoveryLife(life)", "lifeBefore = life")]),
]
GUARDS = {
    "preparation": "ReferenceEquals(clientInventoryPreparation, completion.preparation)",
    "preparation-flag": "clientRecoveryInventoryPrepared == completion.prepared",
    "recovery-owner": "ReferenceEquals(recoveryProtectedPlayer, completion.recoveryOwner)",
    "recovery-damage": "recoverySavedPreventDamage == completion.recoveryDamage",
    "coop-owner": "ReferenceEquals(coopProtectedPlayer, completion.coopOwner)",
    "coop-id": "coopProtectedPlayerId == completion.coopOwnerId",
    "coop-damage": "coopSavedPreventDamage == completion.coopDamage",
    "coop-collisions": "coopSavedCollisions == completion.coopCollisions",
    "coop-color": "coopSavedColor.Equals(completion.coopColor)",
    "downed": "localDowned == completion.downed",
    "phase": "localLifePhase == completion.phase",
    "recovery-start": "localRecoveryStart.Equals(completion.recoveryStart)",
    "send-timer": "vitalsSendTimer.Equals(completion.sendTimer)",
    "debug": "DebugModeEnabled == completion.debug",
    "god-mode": "DebugGodModeSelected == completion.godMode",
    "god-member": "godModePlayers.Contains(player) == completion.godMember",
    "suppress-animation": "suppressWipeDeathAnimation == completion.suppressAnimation",
    "settlement-pending": "!settlementPending",
    "settlement-final": "!settlementFinalized",
    "hit": "nextHitSequence == completion.hit",
    "drop": "nextDropId == completion.drop",
    "rescue": "localRescueSequence == completion.rescue",
    "shot": "nextPlayerShotId == completion.shot",
    "mesh": "nextPlayerMeshId == completion.mesh",
    "completed-epoch": "clientRecoveryCompletedEpoch == completion.completedEpoch",
    "host-completed-epoch": "clientHostResumeCompletedEpoch == completion.hostCompletedEpoch",
    "vitals-owner": "ReferenceEquals(localVitals, completion.vitals)",
    "life-owner": "ReferenceEquals(life, completion.life)",
    "native-health": "completion.health.GetCurrentHealth().Equals(completion.nativeHealth)",
    "native-armor": "completion.health.Armor.Equals(completion.nativeArmor)",
    "native-maximum": "completion.health.GetMaxHealth().Equals(completion.nativeMaximum)",
    "native-damage": "completion.health.PreventAllDamage == completion.nativeDamage",
    "native-deaths": "player.DeathsThisRun == completion.deaths",
    "native-force-zero": "player.ForceZeroHealthState == completion.forceZero",
}
for name, expression in GUARDS.items():
    MUTANTS.append(("guard-" + name, "completion-retire-" + name, [edit(CURRENT, expression, "true")]))
for name, captured in zip(OBJECTS, ("body", "gun", "secondGun", "knockback", "sprite", "animator", "firstHand", "secondHand")):
    MUTANTS.append(("object-" + name, "completion-retire-native-" + name, [edit(CURRENT,
        "RecoveryCompletionObjectCurrent(player." + name + ", completion." + captured + ")", "true")]))
for member in VITALS:
    expression = ("left." + member + ".Equals(right." + member + ")" if member in (
        "health", "maximum", "armor", "damageTaken", "armorLost", "hitboxOffset", "hitboxSize", "lastPacket")
        else "left." + member + " == right." + member)
    MUTANTS.append(("vitals-" + member, "completion-retire-vitals-" + member,
                    [edit("RecoveryVitalsSame", expression, "true", file=COMMIT)]))
for member in LIFE:
    expression = ("left." + member + ".Equals(right." + member + ")" if member in (
        "progress", "anchor", "episodeStart", "episodeTicks", "recoveryStart")
        else "left." + member + " == right." + member)
    edits = [edit("RecoveryLifeSame", expression, "true")]
    if member == "identity":
        # Ordinary admission must remain valid while the completion's captured life identity is bypassed.
        edits.append(edit("RecoveryHandshakeOwnerReady", "life.identity != participantId", "false", file=RECONNECT))
    MUTANTS.append(("life-" + member, "completion-retire-life-" + member, edits))


def main():
    parser = argparse.ArgumentParser()
    for argument in ("before", "after", "source-before", "build", "equipment", "post", "nonce", "out"):
        parser.add_argument("--" + argument, type=lambda value: Path(value).resolve(), required=True)
    args = parser.parse_args()
    out = args.out
    longest = out / "tc-m99-20000101-000000-000/inputs/CompletionProductMembers.cs.identity.json"
    path_units = len(str(longest).encode("utf-16-le")) // 2
    base.require(path_units < 260, "Legacy Windows path limit exceeded")
    base.require(not out.exists(), "Refusing to overwrite completion review evidence")
    base.require(len(MUTANTS) == len({row[0] for row in MUTANTS}), "Unique named completion mutations")
    out.mkdir()
    tools = [Path(__file__).resolve(), VERIFIER, Path(base.__file__), Path(recovery.__file__), Path(nonce.__file__)]
    for path in tools:
        shutil.copy2(path, out / path.name)
    result = {"status": "INCOMPLETE", "nativeUnityExecution": False, "mutations": [], "mutationFailures": [],
              "tools": [base.identity(path) for path in tools], "pathContract": {"limitExclusive": 260, "units": path_units},
              "boundary": "projected completion, lifecycle and vitals; native/admission fixture; journal receipt/persistence boundary"}
    try:
        result["before"] = read_run(args.before, args.source_before, False, True)
        result["after"] = read_run(args.after, PROJECT / "src", True, False)
        base.require(result["before"]["failures"] == CASES[:-2], "Matched pre-change terminal counterexamples")
        before_spans = verify_spans(args.before, out, "before", False)
        after_spans = verify_spans(args.after, out, "after", True)
        result["sourceProjection"] = {"before": before_spans, "after": after_spans}
        result["evidenceCounterexamples"] = evidence_counterexamples(args.after)
        result["spanCounterexamples"] = span_counterexamples(args.after, out)
        result["equipment"] = recovery.read_run(args.equipment, "equipment", PROJECT / "src",
                                                False, True, post=False, revision=131)
        result["post"] = recovery.read_run(args.post, "post", PROJECT / "src", False, True, revision=131)
        result["nonce"] = nonce.read_run(args.nonce, PROJECT / "src", True, False)
        result["wholeBuild"] = base.verify_whole_build(
            args.build, args.source_before, result["after"], out, expected_count=287, baseline_count=286,
            added=COMPLETION, changed={RECONNECT, CONTINUATION, LIFECYCLE}, tested=PRODUCT + (COMPLETION,))
        for index, (name, expected, edits) in enumerate(MUTANTS):
            label = "m%02d" % index
            source = out / (label + "s")
            try:
                nonce.mutated_source(PROJECT / "src", source, after_spans["members"], edits, names=PRODUCT + (COMPLETION,))
                receipt = base.shell(PROJECT / "tests" / SUPPORT[1],
                                     ["-SourceDirectory", source, "-OutputRoot", out, "-Label", label],
                                     out / (label + ".log"), expected=1)
                runs = list(out.glob("tc-" + label + "-*"))
                base.require(len(runs) == 1, "One exact terminal mutation run")
                probe = read_run(runs[0], source, True, True)
                base.require(expected in probe["failures"], "Intended terminal mutation counterexample: " + expected)
                projection = verify_spans(runs[0], out, label, True)
                result["mutations"].append({"name": name, "label": label, "expected": expected,
                                            "edits": edits, "receipt": receipt, "proof": probe, "spans": projection})
                print("RECOVERY_COMPLETION MUTATION REJECTED " + name, flush=True)
            except Exception as error:
                result["mutationFailures"].append({"name": name, "label": label, "error": repr(error)})
                print("RECOVERY_COMPLETION MUTATION UNVERIFIED " + name + ": " + str(error), flush=True)
        base.require(not result["mutationFailures"], "Incomplete compiled terminal mutation verification")
        base.require(len(result["mutations"]) == len(MUTANTS), "All declared terminal mutants rejected")
        for path in tools:
            base.require(base.digest(path) == base.digest(out / path.name), "Terminal verifier changed during review")
        read_run(args.after, PROJECT / "src", True, False)
        result["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
    except Exception as error:
        result["error"] = repr(error)
        raise
    finally:
        base.write_json(out / "result.json", result)
    print("RECOVERY_COMPLETION_REVIEW PASS checks=237 mutants=%d nativeUnityExecution=false" % len(MUTANTS))


if __name__ == "__main__":
    main()
