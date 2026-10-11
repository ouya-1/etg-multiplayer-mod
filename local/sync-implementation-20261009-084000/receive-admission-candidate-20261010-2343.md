# Receive Admission Offline Candidate

Status: `PASS_OFFLINE_CANDIDATE_NOT_ACCEPTED`.
Published checkpoint remains V45, protocol 127. No V46 matrix was published.
Semantic denominator is unknown; terminal items remain zero.

## Product Change

Relative to `receive-admission-before-src-20261010-231207-450`, only
`src/EtgMultiplayerMod.cs` changed among the 281 C# sources.
`PumpReceive()` reserves a deferred queue slot and enough bytes for the
transport's entire `MaxDatagramBytes` before consuming another native packet.
Under capacity pressure it drains deferred work first. This prevents normal
capacity pressure from consuming and then discarding a reliable packet.

Cross-frame lane rotation, ordinary FIFO, control priority, authorization,
arrival timestamps and shared 200-attempt/3ms budgets remain covered.
Overflow detection still handles adapter-contract violations or reentrant
queue changes. Capacity pressure can delay unknown critical traffic; this
is not a native latency guarantee.

## Verified Evidence

All paths below are relative to this implementation ledger unless prefixed
with `src/`, `tests/` or `tools/`, which are relative to the project.

- `build-receive-admission-20261010-2314/result.json`: real API compilation
  passed for all 281 sources.
- `receive-fairness-admission-proof-before-20261010-232956-571/result.json`
  and `receive-fairness-admission-proof-after-20261010-232956-603/result.json`:
  51 matched actual-pump checks, 11 failures before and zero after.
- `receive-fairness-adapter-proof-before-20261010-232956-633/result.json`
  and `receive-fairness-adapter-proof-after-20261010-232956-865/result.json`:
  eight matched actual managed SteamSockets adapter checks, five failures
  before and zero after. The bridge and dispatch sink are fixtures; no
  native Steam, socket or Unity execution occurred.
- `receive-admission-review-final-20261010-2331/result.json`: exact frozen
  inputs, compiler sets, Roslyn UTF-16 spans and source identities verified;
  seven compiled pump mutants plus one managed-adapter mutant detected.
- `audit-tests-receive-admission-initial/result.json`: 304 audit-tool tests
  passed, including seven F53 source-recognition tests. This is not a
  completed incremental audit.
- `recovery-receive-admission-controls/result.json`,
  `recovery-plugin-receive-admission-controls/result.json`,
  `recovery-coin-grant-receive-admission-controls/result.json` and
  `recovery-coin-snapshot-receive-admission-controls/result.json`: 30, 114,
  51 and 80 shared control checks passed respectively.
- `receive-admission-validation-20261010-234156-490373/result.json`:
  50 aggregate evidence checks passed. The executed validator is frozen
  beside the result; its entrypoint is `verify-receive-admission-candidate.py`.

The initial failed mutation verification
`receive-admission-review-20261010-2328` remains retained. Historical oversized
byte-backlog fixtures and fixture-bound execution are not native acceptance.

## Protection And Acceptance

`protection-receive-admission-final.json` checked 27275 paths and failed with
104 violations. The aggregate validator compared every violation's path,
before hash and after hash against
`protection-recovery-journal-v46-runtime-drift.json`: exactly unchanged.
The 92 historical deletions and 12 unaccepted formal runtime changes remain
unaccepted. Frozen formal snapshots and failed audit evidence from
`v46-protection-drift-20261010-210442-460/result.json` also remain unchanged.

The cumulative product change set relative to V45 is still exactly
`src/EtgMultiplayerMod.cs`, `src/EtgMultiplayerGoop.cs`,
`src/EtgMultiplayerRecoveryJournal.cs`, `src/EtgMultiplayerRecoveryState.cs`,
`src/EtgMultiplayerReconnect.cs` and `src/EtgMultiplayerRestart.cs`.
V45 matrix SHA256 remains
`0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6`.

All eight synchronization groups, per-item actual-product fault regressions,
incremental audit and isolated two-end native acceptance remain open.
The known Unity Analytics first-write contamination blocks native launch.
No formal resources were overwritten and no protection exceptions were added.

## Pi And Cleanup

The additional Pi review attempt returned a final 402 budget exhaustion
before any review tools ran. Its Dispatch was stopped and released.
See `pi-full-review-attempt-20261010-2336.md`; no Pi review findings exist
for this attempt. Do not allocate again before the next permitted refresh,
2026-10-11 10:00 Asia/Shanghai, and then verify availability.

The standard cleanup entrypoint completed with exit 0 and
`STORAGE_CLEANUP_COMPLETE`: all three invoked cleaners reported
`NOTHING_TO_REMOVE`, zero files. Raw failures, source freezes, audit evidence
and reconstruction dependencies were retained.
