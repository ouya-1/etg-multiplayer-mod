# All-Task Review And Next Batch

Reviewed 2026-10-06 after the user's barrel acceptance and request to check every
GOAL item in the next batch. This is a source/evidence audit, not 83 native tests.

## Ledger

All 83 stable IDs remain in GOAL order. Original barrel feedback `LOG1003-04`
is closed on the user's personal test confirmation. The user subsequently
accepted `LOG1003-01`, `LOG1002-01` and `LOG1005-04` without retesting.
Current ledger: 13 closed, 70 open. Existing user acceptance is not downgraded merely because a broader
reconnect, multi-layout or lifecycle regression has not run.

The machine-readable [audit](../tests/goal-audit.json) has one row for every ID,
including closed items and stopped `SAFE-01`. Each row records implementation
classification, evidence paths, planned scenarios and the exact next check.
It names the reviewed candidate product hash; it does not claim that product was
the user's build or that source review is native execution.

| Review Classification | Count | Meaning |
| --- | ---: | --- |
| ACCEPTED | 13 | Closed in GOAL on matching historical evidence or user confirmation |
| IMPLEMENTED_REGRESSION_PENDING | 16 | Existing candidate implementation; prioritize original-symptom regression |
| PARTIAL | 39 | Some relevant implementation/evidence, remaining clauses explicit |
| EVIDENCE_GAP | 14 | Native resource/integration/end-to-end behavior not established |
| STOPPED | 1 | SAFE-01 research stopped, not a prerequisite for authorized tests |

The 16 remaining candidates are `LOG1004-04`, `LOG1005-01..03`,
`LOG1005-11..12`, `LOG1002-02`, `WORLD-02`, `WORLD-04..05`, `VIS-01..03`,
`VIS-07..08`, and `END-01`. These classifications do not certify that every broad
acceptance clause is implemented. A passing original-defect reproduction can
close that defect promptly while distinct expansions retain their own owners.

## Batch Coverage

| Scenario | Readiness | Required Coverage |
| --- | --- | --- |
| MAINLINE | Available | Five native floors, four rescue cases, shares, water, pedestals, actual egress and final statistics |
| ABBEY | Available | Natural barrel/fireplace, both paid locks, sewer, intact crest, altar, Old King and remaining mainline |
| ENVIRONMENT | Partial | Both actors/four table directions, rejected coin recovery, blank secret wall, pressure door, admission and assembly |
| HUD_INPUT | Partial | Product clock, both rescue viewpoints, remapped interaction, overlapping pickup, long names and resolutions |
| BOSS_VISUAL | Partial | Named encounter identity and synchronized intro/body/warning/bullet/hit/phase/death captures |
| GOOP | Needs fixture | Fossilized Gun oil/ignition/fire and legitimate player burning |
| NPC_SERVICES | Needs fixture | Every NPC service's actual payer/cost/FSM/result and interruption/recovery |
| SPECIAL_ROUTES | Needs fixture | Legal Rat/Lich/Past/Cryolift/Serpent prerequisites and unique controllers |
| RELIABILITY4 | Partial | Real four-player Unity traffic, four lanes, faults, recovery and reconciliation |
| PERF_ABBA | Partial | Current-build frozen ABBA, two floors, 32 valid strengthened actions per peer |
| DEFAULT_STABILITY | Available | Native/default D3D11 combat and stall evidence, not glcore/single substitution |
| DELIVERY | Partial | Per-ID evidence review, prompt closure, owned cleanup and save/formal-file audit |
| STOPPED | Stopped | No isolation research restart; ordinary backup/audit retained |

Available means an entry exists, not that the scenario passes. Partial and
Needs fixture rows must not be represented as executed by a Mainline/Abbey run.
No supported Boss Rush parameter exists; future implementation must update the
[test guide](test-scripts-guide.md).

The latest priority is to finish the current early-sharing correction, then
fix floor transitions, then use Boss Rush for boss synchronization.
The full program still requires both ordinary routes and the listed specialist
scenarios; the three newly accepted issues do not require another acceptance test.
Do not call an Abbey retry or the ten narrow FullRun checks a complete
83-item test. Preserve failures and label each not-yet-runnable scenario
uncovered. Native operations, PrimaryDisplay, no focus/global input, no forced
doors/ready/kill/teleport, original save backup and current rescue authorization
remain unchanged. Do not deploy the formal plugin or poll user-managed Pi.

## Freeze And Reports

`run_real_play_probe.ps1` now freezes `goal-audit.json` and `GoalAudit.ps1`
alongside GOAL and other inputs. The compact GOAL now links its detailed criteria
in `GOAL_HISTORY_2026-10-06_before_priority_cleanup.md`; that companion is also
frozen and hashed, without rewriting the original archive.
It validates all 83 IDs and closed status, and
for FullRun rejects a product hash different from the reviewed candidate.
After a product change, review affected rows and their evidence before updating
the audit identity; do not copy a new hash just to bypass the gate.

`analyze_fullrun_coverage.ps1` reports frozen ledger, planning implementation
review and actual narrow-check evidence separately. Planning status is
`MATCHED`, `STALE`, `INVALID`, or legacy `UNAVAILABLE`; none creates a task PASS.
Malformed/missing required audit or hash/closure mismatch fails the report.
Historical batches lacking this optional audit remain readable without
backfilling current implementation claims or changing their frozen files.

Offline verification:

```powershell
.\tests\test_goal_audit.ps1
.\tests\test_fullrun_coverage.ps1 -Mutations
```

## Review Corrections

The two supervised review deliveries were accepted and their exact terminals
released. Their reports are inputs, not acceptance authority:

- `LOG1002-07` explicitly requires a working health-for-money transaction; the
  completed NPC research matrix cannot close it.
- `SAFE-01` does not block authorized native Save Button or other gameplay
  testing. Preserve the backup/change audit and acknowledge isolation unproven.
- Missing a dedicated hook or NPC-named module alone does not prove a defect.
  Shared native or generic channels require an actual end-to-end check.
- Stub/IL tests, command suggestions and worker-reported counts are not native
  execution. Extra worker artifacts were preserved; no unrelated files reverted.

No new native game test or additional original-defect closure is claimed by
this audit itself.

## Verification And Candidate Identity

The final offline audit check passed 108 assertions, including 83-row order,
all referenced evidence files, closed-status alignment and 26 rejected invalid
inputs. Coverage integration passed 97 assertions and six existing targeted
mutants. Added cases exercise missing/tampered/duplicate/closure-drift/stale/
legacy audits, and ensure no planning row becomes native PASS.

At final verification, the shared build DLL had changed at 10:50:02 without a
source change. It was not overwritten or silently attributed to an actor.
All 210 source/build inputs matched the previous freeze, with zero new source
files. Both DLLs have 3,345,920 bytes and exactly 49 different bytes:

- Previous frozen SHA256:
  `B3C8AEFDA5B4D17159DCD0849D13F55DF687E5B3A9622E1DAD260323F722D210`
- Current candidate SHA256:
  `C9AA9DCB7B76BD99A137517EC3832D8954947B2A2A0CFFB3386B57C36E14D2A1`
- PE timestamp field at offset 136; MVID at 2579980; ASCII MVID at 1600192.
- Cecil confirmed the ASCII value is the GUID in the compiler-generated
  `<PrivateImplementationDetails>{GUID}` type name. Old MVID:
  `3d5c0559-63fc-4e75-a65b-9fc2dfe02d9d`; new:
  `52bbd6a7-3aef-47f6-88bc-e598bb7f96d3`.
- With only those metadata fields zeroed in memory, both SHA256 values are
  `CA6446FD82FEEA3E04BAA15DA52DF226D9C3A9DA56F63E5B6A9F8745736E9094`.

An initial comparison omitting the generated type GUID correctly failed;
the remaining bytes were inspected rather than ignored. The on-disk DLLs were
not normalized or changed. The audit now names the actual current candidate
after this bounded equivalence review, not a new runtime validation.
Formal plugin SHA256 remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

The updated runner completed native-reference compilation in
`build/real-play-20261006-110332-124/`: `COMPILE_ONLY`, launched 0, Mainline,
seed 892748981, two roles, five floors, `WaterFixture`, primary display,
bounded/source/single/glcore/room/window. Probe SHA256:
`0B253E9F2A134668C182A390E425E8EC9B2C215818B4D5D211D78E008CD919A0`.
All 43 frozen input hashes were verified and all five modified PowerShell
scripts parsed successfully. Coverage correctly reports audit `MATCHED`,
overall `UNCOVERED` and `fullAcceptancePassed=false`. This is a compile
snapshot, not a launched next batch or proof of default-D3D11 stability.
Existing compiler warnings were retained. No formal plugin was deployed.

## Priority Cleanup Verification

The 2026-10-06 cleanup preserves all 83 ordered task IDs, with 13 closed and
70 open (including the stopped safety item). The three newly accepted items
are LOG1003-01, LOG1002-01 and LOG1005-04; user acceptance requires no retest.
The original detailed criteria remain in
`GOAL_HISTORY_2026-10-06_before_priority_cleanup.md`, SHA256
`3FE4E9B4B9523339A3B9F93632B0994CE500FEDA9654C578559E59F3F23019E7`.
The runner freezes both the current ledger and that criteria snapshot.

`test_goal_audit.ps1` passed 115 assertions. Coverage integration in
`build/fullrun-coverage-test-20261006-130639-561/` passed 104 assertions and
six mutants, with `nativeUnityExecution=false`. Tests reject false closure,
false reopening and missing, unlisted or changed criteria snapshots, while
preserving legacy runs whose ledger did not reference the snapshot.
Four modified PowerShell files parsed successfully. These checks validate
the evidence machinery, not native gameplay or full acceptance.

## Floor Transition Candidate Delta Review

The baseline was located in
`build/combined-live-goal-audit-20261006-111852-354/source-manifest.json`.
Its frozen product is the reviewed round-62 identity
`C9AA9DCB7B76BD99A137517EC3832D8954947B2A2A0CFFB3386B57C36E14D2A1`.
All 210 frozen source/build-script hashes were checked against that manifest.
Of their current counterparts, only `src/EtgMultiplayerFloors.cs` and
`src/EtgMultiplayerWorld.cs` changed. The only new product source is
`src/EtgMultiplayerFloorTransitionTrace.cs`. All 63 embedded sprite resources
still match both their frozen copies and manifest hashes. Comparing the two
compiler response files gives exactly one added source argument, the trace file.

The complete two-file diff and new file were reviewed:

- Floors adds observations at the existing descriptor, wait, invocation,
  readiness and reset decisions. Splitting continuation/recovery preparation
  preserves evaluation order and short-circuit returns. No timeout, native
  readiness condition, input, scene mutation or load call was changed.
- World adds six counters beside the existing epoch, wire, floor, source,
  pose-route and dispatch decisions; it neither admits nor queues extra traffic.
- Trace has fixed arrays, saturating counters, bounded record/type counts,
  terminal cleanup and contained detail/writer exceptions. It reads readiness
  but cannot establish an old-scene effect or receipt of a ready message.
- The five inputs frozen by
  `build/floor-transition-trace-20261006-134700-853/` still match current source.
  Its 28 assertions/13 mutants and the adjacent regressions documented in
  `floor-transition-window-20261006.md` remain offline evidence only.

After this review, `tests/goal-audit.json` names the actual candidate
`2B4410DBE8ED2F093884CF919820734CD953C4F9A93A674EC44CE9E630B69748`.
No task status or closure changed: 13 closed, 70 open. This is an incremental
implementation review, not a new all-83 native pass. Formal plugin identity
remains `83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
No native weak-network run had started at this review checkpoint.

## Durable Revival Receipt Delta Review

After the frozen Weak80 failure and Direct control, the baseline is
`build/floor-network-batch-20261006-141339-251/source-manifest.json`,
with product
`2B4410DBE8ED2F093884CF919820734CD953C4F9A93A674EC44CE9E630B69748`.
All 211 frozen product source/build input hashes matched that manifest.
The only current change is `src/EtgMultiplayerLifecycle.cs`; there are no
new product source files. The entire diff changes the receipt predicate,
its explanation and the successful revival diagnostic.

The predicate admits durable ReviveCommitted/Recovering/Alive receipts,
but requires non-downed authority, positive and equal local/authority death
ordinals, equal revived ordinal and the current role's floor counter.
Existing local downed/readiness/settlement/identity guards remain. Native
restoration, its failure retry, local recovery duration, rescue hold/radius,
health rules and packet revision rejection are unchanged.

The actual capture reproduces the original missed-restore condition;
the new regression fails on the old source, then passes 45 assertions and
12 mutants on the candidate. Adjacent snapshot ownership passes 12 checks.
See `weak-network-revival-20261006.md` for exact artifacts and native limits.
The native-reference candidate is
`F8B2399083C80E27BEDB8C9B3619127F2BFB0F93B4ADB60B2EBFF2B7444876DA`;
the machine audit now records that identity. This is not post-fix Unity proof.

LOG1005-08 is reopened because round 63 supplies a matching counterexample;
12 accepted / 17 regression-pending / 39 partial / 14 evidence gaps /
1 stopped retain all 83 stable IDs. The ledger check passed 117 assertions
at this checkpoint. Meduzi and the other user-accepted closures remain intact.

## Door Preload Delta Review

The same 211-input frozen baseline was verified again. Relative to it, only
Lifecycle (already reviewed), DoorLock and Environment differ. No product
source was added; the compiler response file is byte-identical and all 63
embedded resource source/snapshot hashes match. The complete DoorLock diff
adds guarded, bounded native state replay and world-scoped cleanup. The
Environment diff is only `ClearDoorLockState();` at the start of
`ClearEnvironmentState`.

The gate checks structural scene identity and generation/loading, not player
input readiness. Native operations, wire revisions and requester/key rules
are retained. The drain's two-record budget is not a claim that inline packet
application is globally capped. Test scope, the pre-fix red result, 59 checks/
18 mutants and adjacent native IL/environment checks are recorded in
[door-state-preload-20261006.md](door-state-preload-20261006.md).

After native-reference BuildOnly and this delta review, the machine audit
records product
`D4553611AC7230A3F7ED752446494C3A2E55A12110EE4E9B720A9C2BBF127575`.
DoorLock source SHA256:
`AE7D46194C7E9D4E5A39732BB5DECF2C50915DCB8FA557726078DC9314F64088`;
Environment:
`8AE6189A24FFBA32E05E07D5AED8B589FDA338E491F4E7BA52883BD86281D56C`.
This updates candidate identity and supporting evidence, not native acceptance.
All 83 IDs and statuses remain: 12 accepted, 17 regression-pending, 39 partial,
14 evidence gaps and 1 stopped. No post-fix native run or formal deployment.
