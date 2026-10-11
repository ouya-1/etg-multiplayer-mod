# V30 Host Coin Cut

Scope: host terminal-capacity reclamation, monotonic admission IDs and immutable
removal retries. This is not full recovery completion or native acceptance.
The receiver cut preparation from v29 remains a prerequisite.

## Product Change

- At the full 4096-record ledger, validate every grounded record against the
  current world's ID, revision, phase, floor and finite position. Refuse an
  incomplete proof or exhausted snapshot sequence.
- Freeze the complete baseline and its cut before reclaiming terminal records.
  Replace older queued snapshots for all connected peers, retaining each live
  grounded survivor. Local enqueue/send is never treated as remote receipt.
- Run reclamation before both native and announced coin admission, and before
  returning an already queued baseline. Advance coin/source IDs only after
  ledger admission; a zero exhausted coin ID never wraps to one.
- Freeze the removal packet for its original bounded retry lifetime. Compaction
  cannot change its revision to zero, and duplicate announcements do not extend
  its deadline. A retired record with no retry receipt cannot publish revision 0.

## Evidence

All paths below are relative to this ledger unless prefixed with `../`.

- Before: `coin-host-cut-before-src-20261010-032630-170` (275 sources).
- Matched execution: `recovery-coin-snapshot-host-cut-before-v30-final/result.json`
  and `recovery-coin-snapshot-host-cut-after-v30-final/result.json`. Same 35 case
  identities and fixtures; 21 failures before, zero after, both compile exits 0.
- Independent proof: `coin-host-cut-review-v30-final/result.json`. Fifteen actual
  compiled mutants are killed by named assertions. General Roslyn member spans
  and the exact top-level `TickCurrency` removal-retry statement are hash-bound;
  only its enclosing test method is synthetic.
- Genuine API compilation: `build-host-cut-v30-final/result.json`, 275 sources.
  Protocol 124 and wire layout are unchanged. No installed DLL is replaced.
- Twelve controls: snapshot80, adoption55, grant51, order51, terminal52,
  admission55, identity68, plugin114, income38, live38, core30, receiver capacity34.
  Raw per-action result/log/source/compiler identities are retained.
- `audit-tests-host-cut-v30-final/result.json`: 187 tests pass. F32 recognizes
  original and current code, rejects moved markers/order, and remains
  `source_evidence`. Full audit at `../sync-audit-20261010-033856-130` passes all
  16 final checks, nine stage repeat proofs, ten final output repeats and three
  artifact output repeats. Scanner fixtures pass22 assertions.
- Independent integration:
  `audit-integration-v30-20261010-035523-713705/result.json` PASS verifies the
  prior matrix's519 descriptors with only Currency/Transfer product drift,
  all275 current/audited/API identities, every indexed artifact, matched tests,
  compiled mutants,12 controls, unchanged prior finding states and new F32.
- Protection: `protection-host-cut-v30-final.json` retains raw exit1.
  27275 checked;92 exact user-confirmed historical deletions, zero new
  differences against `protection-checkpoint-v29-final.json`.
- Original progress preserved in `progress-before-v30-20261010-033856-130.json`.
  Progress publication occurs after audit finalization; it does not rewrite
  the frozen audit or claim its bookkeeping file is unchanged afterward.

## Ten Faults

1. Reorder: reverse chunk delivery and late precut spawn/removal; postcut spawn
   is the explicit valid exception.
2. Loss: omit the first chunk, prove no cut/Ready install, then complete it.
   Native transport loss and scheduling still require isolated acceptance.
3. Conflicting duplicate: host announcement decisions stay immutable across
   reclamation; duplicate remove uses the identical packet and original expiry.
   Existing identity and adoption controls retain conflicting-content checks.
4. Wrap: coin ID exhaustion refuses subsequent admission; no revision restart
   after compaction. Snapshot-sequence exhaustion refuses reclamation.
5. Expiry: exact retry deadline and no new revision-zero packet after retirement.
   Native world expiry and floor settlement refusal remain separate open gaps.
6. Saturation: 4096 entries with live survivors, all-terminal cases, native and
   announced allocation, invalid complete proof and peer backpressure.
7. Pooling: existing live native identity survives; native pooling/reuse is not
   simulated as real Unity acceptance and remains a probe requirement.
8. Owner disappearance: snapshot controls cover peer/incarnation invalidation;
   real disconnect cleanup remains an isolated probe requirement.
9. Floor: mismatched grounded floor cannot authorize reclamation; snapshot
   controls cover floor/epoch/wire supersession. Floor settlement remains open.
10. Recovery: complete host cut travels through actual wrapping/chunk receiver,
    wallet/baseline preparation and live installation; duplicate request keeps
    progress. Native provider readiness remains unverified.

## Native Probe And Rollback

Before any run, prove the new isolated roots and process handles do not overlap
the stopped research; freeze candidate DLL/source/test identities, record original
isolated DLL/config/save hashes and keep rollback copies. No production saves,
plugins, resources, assemblies or decompiled sources may be modified.

On two isolated endpoints, accumulate a full terminal ledger with at least one
grounded coin, induce bounded loss/reorder and one congested peer, then collect
and reconnect. Capture per-end cut/revision/world IDs, wallet watermarks, native
instance identity and screenshots. Pass requires no duplicate credit, no revived
retired coin, live-survivor continuity, progressing independent peer, and Ready
only after complete installation. Repeat across floor and peer incarnation.
Also verify the explicit postcut-spawn exception and unchanged retry expiry.
Any failure stops only the newly authorized test processes, restores the isolated
rollback copy, verifies hashes, and retains raw logs. None of this probe has run.

## Remaining

- Host native admission refusal currently leaves a native coin untracked and the
  unknown-coin pickup path can bypass synchronized credit. It must be fixed.
- Native expiry and `ClearWorldCoins` ignore terminal-transition refusal.
- Full currency-source authority/provider mapping, all eight group leftovers,
  exact semantic denominator and item-level native two-end acceptance remain.
- Full terminal count is still 0; semantic denominator is still unset. No group
  or whole-game completion follows from these tests.
