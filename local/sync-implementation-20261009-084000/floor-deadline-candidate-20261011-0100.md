# Floor Deadline Candidate: Offline Evidence, Not Published

Status: PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE. This does not close the
floor-readiness group, change the published V45 checkpoint, or establish native
Unity acceptance. All eight groups and the full semantic inventory remain open.

## Product Boundary

The candidate binds a client's floor wait to the exact descriptor, wire session,
host, seat, epoch and floor. Admission and the first native-load invocation each
have a bounded 180-second phase. Duplicate descriptors and native retries do not
renew a phase. Expiry latches failure before ordinary session teardown; a stale
wait cannot tear down a replacement owner/session. Recovery readiness cannot
bypass the same deadline. Native route, input ownership, layout, generation and
recovery gates remain required. No forced readiness or gameplay changes were
introduced by this evidence repair.

This task changed the test evidence chain, not the candidate product sources.
The current 281 product source files match the isolated build listed below.

## Repaired Evidence Contracts

- The original review failed because the runner used the actual `WINDIR`
  spelling (`C:\WINDOWS`) while the reviewer hardcoded `C:\Windows`. The reviewer
  now reproduces the runner's environment-derived compiler path. Complete
  ordered command equality remains mandatory. Compiler, each ordered compilation
  input, executable, invocation and frozen verifier identities are recorded and
  checked. Eight negative/positive compiler-contract tests passed.
- A second review exposed an invalid minimum of 70 extracted members: the actual
  pre-fix source has 68, and the candidate has 80. The minimum was replaced by an
  exact Roslyn source-member set contract, not a lower minimum. Required,
  optional-present, native-route and declaration members must all match; extra
  or duplicate members fail. The generated protocol literal must occur exactly
  once and equal the frozen product revision.
- Verbatim source bodies, owner/type, file, UTF-16 start/length, frozen input
  hashes, parser DLL identities and generated source identities remain checked.
  Both before/after cases pass the extraction contract. Nine deliberate missing,
  duplicate, altered-body and protocol-literal corruptions fail it.
- Before, after and all compiled mutants must share the compiler, exact ordered
  232-case list and all 14 frozen inputs except `EtgMultiplayerFloors.cs`.

Failed evidence was preserved unchanged:
`floor-deadline-review-20261011-0008` and
`floor-deadline-review-20261011-004540-891`.

## New Evidence

All paths below are relative to this implementation ledger unless prefixed by
`../../`, which resolves within `multiplayer_mod`.

| Evidence | Result |
| --- | --- |
| `floor-deadline-proof-before-20261011-004540-891/result.json` | compile 0; 232 cases; 44 failures; expected-failure wrapper passed |
| `floor-deadline-proof-after-20261011-004540-891/result.json` | compile 0; 232 cases; 0 failures |
| `floor-deadline-review-20261011-0056/result.json` | PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE; 12 compiled mutants detected |
| `floor-span-contract-20261011-0056/result.json` | PASS_VERIFIER_CONTRACT_NOT_PRODUCT_OR_NATIVE; 2 valid and 9 negative checks |
| `build-floor-deadline-20261011-004540-891/result.json` | all 281 current sources compiled against actual game/BepInEx APIs |
| `audit-tests-floor-deadline-final-20261011-0055` | 318 shared audit tests passed |
| `../../local/floor-readiness-scheduler-20261011-005500-727/result.json` | 27 scheduler checks passed |
| `../../local/floor-readiness-native-20261011-005500-821/result.json` | 281-source API build; 48 metadata checks; protectedChanges 0; native execution false |
| `../../build/bossrush-floors-20261011-005500-838/result.json` | 17 baseline/mutation runs passed |
| `../../build/floor-transition-trace-20261011-005501-115/result.json` | 20 baseline/mutation runs passed |

Compiled mutant names: `unbounded`, `strict-boundary`, `retry-renews`,
`recovery-bypass`, `wire`, `host`, `slot`, `no-disarm`, `no-latch`,
`no-lobby-return`, `no-admit`, `wrong-clock`.

SHA256 identities:

- Independent review result:
  `184C4C34961F0C5BD951A3C763FF1B48B23DD365F1E9E8ED33EA99E2050DFD7B`.
- Span-contract result:
  `95879C04E382C533068F86EA6D8B626F4A9934CC4A3CE9456D7491E96887F0B5`.
- Isolated product DLL (3,665,920 bytes):
  `35BF5C1C0626AA1D5212E35768730D7247ACF3E5A0A9F7E50588EE79B4E82C30`.
- Build result:
  `A4BA27489A05E82204DC000594A569F43B0197E914E7AD443E0DFBCB12FB59E3`.

## Current DLL Compile-Only Readiness

Command, from the project root:

```powershell
.\tests\run_real_play_probe.ps1 -ProductPath local\sync-implementation-20261009-084000\build-floor-deadline-20261011-004540-891\EtgMultiplayerMod.dll -PrimaryDisplay
```

`../../build/real-play-20261011-010008-473/result.json` reports
`COMPILE_ONLY`, `launched=0`, no failure, roles A/B, no allocated ports and no
permitted save changes. Its product hash is the isolated DLL above. Result SHA256:
`2B3F589AAAC2C93F719094003F877BC2D4551D2F84774A983352E2FB26F249AE`.

The run's `save-after-audit.json` has zero failures, changed, missing, added and
metadata-changed entries. `formal-files-after.json` reports all five protected
files unchanged. `process-finalization.json` has no processes or failures;
network cleanup has no links or failures. This compares the audited default
streams, metadata and topology; it is not write-history, ACL, alternate-stream,
registry or native first-write isolation proof. No game was launched.

The unconditional native Analytics first-write guard remains in place. Native
dual-end acceptance still requires demonstrated isolation before allocation or
launch; compile-only readiness cannot authorize bypassing that guard.

## Protection And Publication

`protection-floor-deadline-20261011-0054.json` checked 27,275 baseline paths:
59 editable changes and 104 violations. The violations are the existing 92
historical missing paths plus 12 unconfirmed formal BepInEx changes. The exact
12 changed path/before-hash/after-hash triples still match
`v46-protection-drift-20261010-210442-460/protection-check.json`; no new difference
was found. Neither the changes nor the baseline were restored, adopted or
waived. The two previously captured new logs remain preserved.

Published V45 identities remain unchanged:

- `matrix-v45.json`:
  `0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6`.
- `../../tools/sync_implementation_progress.json`:
  `33C88FC1382AE28F2AFEE022651F4AECDD6850940C65B2F085DCC25222B5E875`.

The standard cleanup entrypoint was run after the offline task and reported
`STORAGE_CLEANUP_COMPLETE`, with nothing eligible for deletion. Failed evidence,
source freezes, current candidates and their audit dependencies remain retained.

## Remaining Work

The full goal in `goal-continuation-v45-20261011-002804.txt` remains authoritative.
In particular, this result does not establish native load/menu behavior,
recovery transaction atomicity, complete resource ownership, or full semantic
inventory coverage. Continue actual producer/transport/consumer/cleanup work,
including PlayerShots owner/floor leases and send admission, shrine transactions,
recovery rollback, companion/hovering-gun coverage, authored audio and native
isolation. Publication still requires the user's exact formal-drift decision and
a new independent full integration/protection audit.
