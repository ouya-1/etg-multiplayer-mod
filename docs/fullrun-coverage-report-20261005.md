# FullRun Coverage Report

Status: report integration verified offline. No game launched, no formal
plugin deployed, no gameplay defect closed.

## Existing Runner

`tests/run_real_play_probe.ps1 -FullRun` now freezes `GOAL.md` and
`analyze_fullrun_coverage.ps1` with the existing inputs. It records the compiled
probe DLL hash, verifies each staged probe copy, and retains that hash in launch
and final receipts.

After process cleanup, audits and the existing experience analysis, the frozen
analyzer writes `fullrun-coverage.json` and `fullrun-coverage.md`. Analysis errors
are retained separately and mark the outer receipt FAIL. This does not bypass
save backup, authorization, formal-file checks or process ownership checks.

The report preserves the frozen ledger's 76 task IDs, requirement text, source
lines and checkbox state. Its five narrow checks are:

- Outer result and each peer's recorded combat completion.
- Ordinary route stages for Mainline or Abbey.
- Boss egress, including Old King in the Abbey cathedral world.
- Barrel motion, extinguish, switch and same-floor secret passage.
- Natural pedestal display, interaction, claim and retained inventory.

Each check retains per-peer outcomes and evidence paths. Consumed files have
SHA256 hashes. Expected roles must be contiguous A/B through A/B/C/D.
Frozen inputs, declared launch arguments and staged binaries must agree before
a live check can report PASS. These declarations are not proof of which module
Unity actually loaded.

## Failure And Coverage Rules

- Compile-only runs cannot use planted PASS artifacts as runtime evidence.
- Missing evidence is UNCOVERED; explicit FAIL or PENDING takes precedence,
  including when a different peer or a later world is missing.
- Wrong worlds, Old King substitution, foreign reward owners, duplicate
  pedestal identities, absent counters and malformed evidence are rejected.
- Ordinary pedestal results do not establish NPC transactions or independent
  mastery qualification. A generic route failure does not diagnose a particular
  floor-loading or revival defect.
- None of the five validators covers a whole task's original recovery and
  adversarial criteria. Whole-task PASS is therefore not implemented;
  `fullAcceptancePassed` remains false. Related observed failures can mark
  tasks FAIL, while other tasks remain UNCOVERED.
- SAFE-01 is retained as stopped research, not a launch precondition.

This is a partial coverage report, not completed all-scenario orchestration or
the final acceptance report. Actual rendering, collision, grants, NPC workflows,
network recovery, dense projectile performance and ABBA evidence still require
their own complete validators and same-build native runs.

## Verification

`build/fullrun-coverage-test-20261005-053043-207`:
60 checks and 6 targeted mutations passed. Inputs and all PASS run artifacts in
this suite are synthetic; `nativeUnityExecution=false`.
The four frozen inputs matched their manifest and current files before this
documentation/GOAL update. The three code inputs remain unchanged.

The first file-symbolic-link fixture required Windows administrator permission.
It was replaced by a directory-junction refusal test without elevating
permissions. The failed fixture remains in the build evidence.

Adjacent regressions:

| Evidence Directory Under build/ | Result |
| --- | --- |
| fullrun-navigation-20261005-053436-490 | 445 checks, 135 mutations |
| probe-safety-20261005-053436-529 | 80 checks, 13 mutations; fixture only |
| authorized-live-test-20261005-053436-568 | Full-tree backup and explicit authorization PASS; no game |
| probe-experience-20261005-053436-761 | 146 checks, 16 mutations |

Real runner compile/staging verification:

| Evidence Directory Under build/ | Route | Result |
| --- | --- | --- |
| real-play-20261005-053043-415 | Abbey, 7 worlds | COMPILE_ONLY, launched=0 |
| real-play-20261005-053634-450 | Mainline, 5 worlds | COMPILE_ONLY, launched=0 |

Both generated reports correctly retain all 76 tasks and all five checks as
UNCOVERED. This verifies real directory/receipt integration, not gameplay.

## Identity

| Code Input | SHA256 |
| --- | --- |
| tests/analyze_fullrun_coverage.ps1 | BB78989D5EC9FB33CED12BE7B3BF60F7FDDC9B97007BA00A6591A2C1B7A91CD9 |
| tests/test_fullrun_coverage.ps1 | 76E401B89B99736B58A094FC7A8DB30C084B1BA8F580130E9B007F27A144FA30 |
| tests/run_real_play_probe.ps1 | 846A144304449EF4A27B5EE33AA52103978F4D25E82E641961A1A64D9ACA0414 |

The unchanged p100 product DLL is
`EC40DAACE0DE33BB911ED391CA0E06AACA34A8CEC96C0715A4E2D636EDE19B49`.
The formal installed DLL remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
Compile receipts retain their own probe hashes; they are not live loaded-module
receipts. No old run or failure was rewritten.
