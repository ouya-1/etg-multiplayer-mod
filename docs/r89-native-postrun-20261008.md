# R89 Native Postrun

## Result And Scope

`build/real-play-20261008-065232-350/result.json` is terminal FAIL. The
original runner exited 1 and was not resumed or restarted. Both peers
recorded thirteen boss egresses across floors 1-4 and reached DraGunRoom01
on floor 5. Dragun completion remains UNCOVERED in `bossrush-bosses.tsv`;
reaching its death presentation is not successful end-to-end completion.
Full acceptance remains false and the ledger stays 83 tasks / 16 closed /
67 open. Ordinary routes, hidden floors, NPCs, statistics, performance,
real networks and every other applicable historical requirement remain.

The exact B failure at `B/realplay.log:41219` is:

```text
1248.23 FAIL combat progression incomplete; FAIL System.InvalidOperationException: Combat requires native damage enabled; downed=False recoveryOwner=False recoverySaved=False hostCheckpoint=False clientCheckpoint=False hostContinuation=False clientHostResume=False settlementPending=False settlementFinalized=True victoryRequested=False overridden=True
```

First-floor egress passed, but neither peer logged `THRONE-INPUT`; the new
observed-throne input branch was UNEXERCISED. Passage cannot be attributed
to that candidate.

## Identity And Isolation

- Freeze: `build/bossrush-batch-20261008-065127-523`.
- Protocol113 product:
  `4820511B1CFF8C6D13EB35F5C24124B866A9CADB5CF9B36E0EE1DBD1C9305D86`.
- Runtime fixture:
  `FA99B17BC9A55EDEC97CF2504154291FBA2781464B96109331E3086E3071C4D8`.
  The prior COMPILE_ONLY fixture was
  `51719A093BCB37BDDDDD5F58CB03A556A73C90F365031B23A9ACEC97FB672339`.
- `review/postrun-audit/identity-audit.json` verifies 1473 source/snapshot
  pairs, two frozen save inputs and 49 runtime inputs with zero drift,
  before this postrun documentation update. Both launch receipts and
  on-disk runtime DLL hashes match; both loader logs name product 0.9.6
  and probe 1.0.0. This is not an in-process module hash.
- Both roles received the full-unlock SlotA input
  `828EA95C14B60367BB18EFF46BD532DA1DE260CE277034E1991F9C970D81E8D9`.
- All four GAME/CAPTURE processes were disposed with zero finalization
  failures. Five formal files remain hash-identical; no deployment occurred.
- Save audit: changed 0, missing 4, added 4, metadata changed 3. Preserve
  `FORMAL_SAVE_MISSING`, `SAVE_FILE_SET_CHANGED` and
  `FORMAL_SAVE_METADATA_CHANGED` (Unity Analytics files).
  Formal-file equality does not establish isolation.

## Native Failures

- `B/player.log:11194`: `Bashellisk death draw failed:
  System.InvalidOperationException: Bashellisk sprite resource unavailable`,
  from `BashelliskDeathResources.Resolve` through `BashelliskDeathVisual.Apply`.
  Resource-kind, override-material and definition guards remain intact;
  the failing resource has not yet been identified.
- `B/player.log:24024`: `boss death show failed:
  guid=f3b04a067a65492f8b279130323b41f0 controller=DemonWallDeathController
  token=-719738`, with `TargetInvocationException` wrapping
  `NullReferenceException` in `DemonWallDeathController.OnBossDeath`.
  Successful room egress does not cancel this presentation failure.
- `B/player.log:32483` records final settlement
  `dee7a6d2b95f4eae9a7efd5d25a6cc61`, revision13755, freezeTick77796,
  commitCut1445, membership2, integrity1. `FreezeLocalRunControls` sets
  `PreventAllDamage` after finalization. The fixture's
  `FullRunRushVictoryOwnsInput` instead requires local `fullRunNativeVictory`;
  B has no native-result callback, whereas `A/realplay.log:39679` records
  `FULLRUN native result isDeath=True isVictory=True`. This exposes a
  fixture/input-ownership mismatch requiring a verified correction, not
  removal of the damage assertion or artificial victory. Per-role elapsed
  timestamps are not a shared wall clock.

## Visual Evidence And Retention

The coordinator viewed no images. The early OMP dispatch completed and
was released. The late dispatch ended its agent turn without a structured
settlement; it was stopped using that positive evidence, then released,
not recorded as a successful worker completion. The older user-owned
terminal was untouched. Raw reports and shell-policy deviations remain.

`review/postrun-audit/capture-audit.json` verifies all 2765 original PNGs
(A1394/B1371), receipt/request identities and hashes. Worker manifests
enumerate 52 unique claimed-viewed frames; early prose mentions additional
views not enumerated there. All 21 claimed tight pairs are within 250ms.
The two explicit unpaired controls differ by -1033.8083/-1971.6336ms.
Six metadata issues remain in the raw manifests: one mistyped full hash
and five hash prefixes. Early absolute deltas are not signed deltas.
Equal Windows UTC stamps alone do not invalidate original receipts.

Sparse samples do not prove continuous animation. Priest door ornaments
are not its intro body, red projectile trails are not statue eye trails,
and the Dragun approach corridor is not its intro. The late claim that A
stopped at frame050 is false: its original sequence continues through
frame134. The reported DoorMimic A-beam/B-no-beam pair remains a discrepancy,
not a PASS; a hidden native client renderer is not evidence of a displayed
replica. Prior user failures and unverified muzzle, trail, ring, column,
eye and smoke continuity requirements remain open.

`tools/audit_r89_postrun.ps1 -ApplyDuplicates` completed once:
2705 identical top-level copies removed, 988719112 bytes reclaimed,
14296 retained files hash-verified, no failure. All 2765 source captures,
requests, receipts and reports remain. Repeated request names explain
fewer top-level copies than source captures. Absolute path containment,
non-reparse ancestry and retained-source hashes were checked before each
deletion. Do not rerun apply. Ordinary-source reduction still needs a
qualified temporal review; this metadata audit authorizes no source deletion.

## Performance

`experience-20261008-071650-308/summary.json` schema8 brackets complete
frame intervals between adjacent fight samples in the same room/floor,
with maximum gap0.75s. This is a conservative subset, not all combat.

| Peer | Windows / Frames | p95 / p99 ms | >50ms | >100ms | >50ms with GC0 |
| --- | --- | --- | --- | --- | --- |
| A | 1065 / 18675 | 40.699 / 110.379 | 579 | 374 | 446 |
| B | 1070 / 22627 | 36.587 / 94.135 | 728 | 113 | 659 |

B application RTT p50/p95/max is 12/17/260ms, pending receive bytes peak
105332 and receive-budget exhaustion count250. These are not loss rates;
GC coincidence is not GC pause duration or causality. Zero strengthened
actions were recorded. Local UDP/glcore/room-camera/counters and unmatched
fight coverage cannot establish improvement, default-renderer acceptance,
the required ABBA/action gate or public-network performance.

No product or gameplay fixture was changed during this postrun audit.
Concentrate corrections and matching counterexamples before another
review/freeze/unified run; do not relaunch for one isolated change.
