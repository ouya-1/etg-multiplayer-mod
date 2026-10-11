# v26: Complete Bounded Coin Snapshots

Status: in progress. This is a scoped recovery-path repair, not full currency,
eight-group or whole-game acceptance. The semantic denominator remains unresolved,
original evidence inventory terminal count remains zero, and four of nineteen
scoped closeout rows retain their historical offline evidence without promotion.

## Product Changes

The original builder silently truncated terminal rows at 64 and live rows at 256.
Even 32 live rows plus the 46-byte logical header exceeded the 1164-byte inner
payload budget. An incomplete snapshot could prune missing replicas and report
installation complete.

`BuildCoinBaseline` now emits all bounded ledger/world rows. New
`CoinBaselineWire` owns a cloned logical snapshot, SHA256 digest and a bounded
single receive assembly. `CoinBaselineTransfer` connects the actual builder,
run-envelope wrapper, `TrySendTo`, namespace/peer lifecycle and actual installer.
`SendIncomeBaseline`, `TickCurrency`, `ResetIncomeState`, dispatch and packet
validation use that path. Protocol explicitly changes from 122 to 123.

Wire: 64-byte header, 1024-byte chunks, at most 73774 logical bytes. Header carries
sequence, total size, offset, floor, revision frontier and digest; envelope binds
the run identity. Each wrapped full chunk is 1124 bytes, below 1200.
Up to three independent peer cursors send one chunk per 0.1-second tick.
Only Sent/BufferConsumed advances a cursor; these indicate local acceptance, not
delivery. Requests during a live pass do not restart its cursor. A client retry
after a finished pass obtains a new sequence.

Incomplete/conflicting input never installs a wallet or replica prefix.
Complete duplicates and obsolete sequences do not revoke Ready. Post-frontier
incremental spawns survive snapshot pruning; covered absent coins do not.
Existing terminal-winner and explicit survivor-below-cut exceptions remain.

## Executed Evidence

All paths below are relative to this same implementation run.

- Frozen original: `coin-snapshot-before-src-20261009-235901-520`.
- Final original: `recovery-coin-snapshot-before-v26-final-20261010-002600/result.json`,
  compile 0, test 1, 50 checks, 8 failures.
- Final candidate: `recovery-coin-snapshot-after-v26-final-20261010-002600/result.json`,
  compile 0, test 0, 80 checks, zero failures.
- Identity/mutation review: `coin-snapshot-review-v26-20261010-002900/result.json`.
  Raw logs, compiler, references, source hashes, response files, executable hashes,
  actual Roslyn UTF16 member spans, fixtures and current API source set verified.
  All 50 original case names match the candidate prefix; 30 transfer checks are
  current-only. The new wire helper is explicit common to both runs. This does
  not claim an old transfer path or same-protocol 80-case comparison.
- Nineteen compiled product mutations complete all 80 assertions and fail the
  required assertion. They cover truncation, envelope omission, frontier,
  cursor/throttle/lifecycle, pending cancellation/request, digest/conflict,
  old-snapshot replay, namespace clearing, clone and old protocol rejection.
- Earlier verifier `coin-snapshot-review-v26-20261010-002700/result.json` remains
  failed: deleting only the old-sequence guard terminates the process after
  `wire-newer-repairs-conflict`, with native exit -1073741819 on direct rerun.
  This is not relabelled an 80-assertion pass. The final replay mutation removes
  the guard and permits assembly allocation for older sequences, isolating the
  replay violation while all assertions execute.
- Initial compile failures and earlier 27/47/62-case runs remain on disk, including
  the fixture field-name failure at after-v26-20261010-002200. No failures deleted.
- API: `build-coin-snapshot-v26-20261010-002200/result.json`, all 275 current
  product files compiled against actual game assemblies, exit 0, no deployment.
- Audit tools: `audit-tests-coin-snapshot-v26-20261010-002200/result.json`,
  162 tests pass with ResourceWarning as error; F28 is source evidence only.
- Current controls: order51/admission55 (001600), terminal52/identity68 (002600),
  plugin114/income38/live-coins38 (002900), core30 (003000), all exit 0 under
  protocol123. Full paths are retained in progress and matrix evidence identities.

## Fault Boundaries

| Fault | Current executable scope and remaining obligation |
| --- | --- |
| Reorder | Reversed chunks, delayed old pass, actual newer Spawn and frontier prune. Grant/Adopt cross-channel semantics remain open. |
| Loss | Omit a middle chunk: no install; a new host pass repairs it. Actual SDK/network loss and retry timing remain native obligations. |
| Conflict duplicate | Same-sequence conflicting bytes poison assembly; newer sequence repairs; digest checked. |
| Wrap | Sender ulong exhaustion refuses wrap and new-run reset clears it. Revision exhaustion controls retained; no signed/wrapped sequence acceptance. |
| Expiry | Older sequence ignored; floor/epoch/wire/incarnation retired. Bounded pending assembly has no wall-clock expiry claim. |
| Saturation | Three-peer fairness, throttle, WouldBlock/Dropped/Failed/NotConnected/InvalidPacket cursor hold and BufferConsumed acceptance. Real transport queues unmeasured. |
| Pool reuse | Actual installer controls test destroyed/native-null replicas through fixtures. Unity pool reuse requires native observation. |
| Owner loss | Removed peer and replaced incarnation retire sender state. Real disconnect scheduling remains native. |
| Floor change | Sender floor retirement and receiver floor admission; generation-engine transitions remain independently gated. |
| Recovery | Ready suspension on partial input, prefix-free installation, retries and duplicate completion. Full provider/journal/save coupling remains open. |

The fixtures replace Unity allocation, transport acceptance, peer registry,
session initialization and disk journal I/O. They do not certify native engine
execution or delivered network packets. Protocol123 rejects old fragment revision;
end-to-end mixed-version connection UX still needs isolated native verification.

## Protection and Next Work

Formal plugins, game resources, assemblies, decompiled inputs, saves and config
were not deployed or edited. `protection-coin-snapshot-v26.json` retains its raw
exit; `protection-comparison-v26.json` must match the exact 92 user-confirmed
historical missing build paths against v19, with no new exemptions.

The valid nine-stage audit at `local/sync-audit-20261009-230155-697` is still only
the v22 freeze. F25-F28 and protocol123 require a new frozen full pipeline run.
No aggregate coverage count is manually promoted.

Next offline product work: production terminal-capacity relief and host refusal
handling, Grant authoritative revision, Adopt ordering and full baseline/cut
lifecycle. Audio transport/application, remaining groups and item-level mapping
are still required; this repair does not reduce the goal.

Authorized native probes must first establish a fresh isolation root and prove
non-overlap with stopped research, separate saves/options/config and platform
state, freeze candidate/dependencies and preserve a rollback manifest. Deploy
only there. Probe 0/32/257/1024 live coins, 65/4096 terminal rows, fragmented
join/recovery, delayed/duplicate/lost parts, stale run/floor and congested peers;
compare exact host/client IDs, wallet totals, visible copies and Ready transitions.
Measure real packet sizes/timing and mixed122/123 rejection. On failure roll back
only the new isolated candidate and retain logs/frames/hashes. No stopped
experiment or formal install may be started or changed. Native probes have not
been executed in v26 and are not reported as unauthorized.
