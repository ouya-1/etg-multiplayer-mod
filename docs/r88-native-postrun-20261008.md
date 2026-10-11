# R88 Native Postrun

## Result And Coverage

`build/real-play-20261008-054821-285/result.json` is terminal FAIL:

```text
PROBE_FAILED A: FAIL combat progression incomplete; FAIL System.TimeoutException: Combat native room walk Exit_Room_Basic
```

The original runner exited 1. It was not restarted. Both peers recorded
GatlingGullRoom05, BulletBrosRoom01 and BulletKingRoom01 as completed on
world 1 in their `bossrush-bosses.tsv`. No floor transition or later boss
coverage is established. All seven priority repairs and the subsequent
Beholster, body-motion, muzzle, smoke, trail and laser reports remain open.
Preloaded actors, offline tests and packet counters do not cover those fights.
The full 83-task ledger remains 16 closed / 67 open.

## Identity And Cleanup

- Freeze: `build/bossrush-batch-20261008-054508-045`.
- Product: protocol 113,
  `4820511B1CFF8C6D13EB35F5C24124B866A9CADB5CF9B36E0EE1DBD1C9305D86`.
- Runtime fixture:
  `F74A8C46181F9AB88C3F174C38BEB0DDA9FD24E5AD02EF3490DF788AA95D2C14`.
  This is not the preceding COMPILE_ONLY fixture hash.
- `review/postrun-audit/identity-audit.json` checks all 1470 frozen source
  and snapshot pairs and 49 run inputs with zero drift. Both launch receipts
  and on-disk runtime DLLs match. Both loader logs name EtG Multiplayer 0.9.6
  and Isolated Real Play Probe 1.0.0. This is not an in-process module hash.
- Both test roles use the full-unlock SlotA input with SHA-256
  `828EA95C14B60367BB18EFF46BD532DA1DE260CE277034E1991F9C970D81E8D9`.
- `process-finalization.json` records all four GAME/CAPTURE processes
  disposed and no finalization failure. The two original game PIDs are gone.
- `formal-files-after.json` records all five formal files unchanged.
  No formal plugin deployment occurred.
- `save-after-audit.json` records changed 0, missing 4, added 4 and metadata
  changed 3. Preserve `FORMAL_SAVE_MISSING`, `SAVE_FILE_SET_CHANGED` and
  `FORMAL_SAVE_METADATA_CHANGED`. Unchanged formal files are not isolation.

## Visual Evidence Limits

The coordinator did not view images. The early OMP worker ended stopped/failed,
not as a successful review; the late worker completed. Both were released
according to authoritative worker state. Their initial shell-policy deviations
and raw reports are retained. The user-owned older terminal was not managed.

`review/postrun-audit/capture-audit.json` independently verifies all 637
source captures (A 354 / B 283), their receipts/request hashes and 26 unique
frames claimed viewed by the two workers. This verifies file identity, not
independent visual inspection by the coordinator. Fourteen pair records
represent twelve distinct pairs. One explicitly unpaired control is
2007.4093 ms apart; the last early pair is -174.0805 ms, not the zero
claimed in its prose. Other pair deltas are at most 2.5074 ms.

The early report's filename-based clock-drift inference, six-process count,
contradictory A/B impact description and uncertain attack-phase label are
not accepted. Downscaled sparse samples do not establish dense animation
continuity. The late report correctly marks floors 4-5 uncovered. These
reports do not overturn prior user failures.

`tools/audit_r88_postrun.ps1` verified each duplicate against its retained
original, absolute path containment and non-reparse ancestry before deletion.
`review/postrun-audit/duplicate-cleanup.json` records 637 duplicate PNGs
removed, 237101628 bytes reclaimed, 3597 retained files verified, and no
failure. All 637 source captures, worker inspection copies and metadata
remain. The one-run apply guard prevents repeating cleanup. Ordinary-source
retention remains pending a qualified temporal review; no source deletion
was authorized by this audit.

## Performance

`experience-20261008-055533-043/report.md` conservatively brackets combat
using adjacent fighting samples in the same room/floor, maximum gap 0.75 s.

| Peer | Windows / Frames | p95 / p99 ms | >50 ms | >100 ms |
| --- | --- | --- | --- | --- |
| A | 192 / 4257 | 34.00 / 92.38 | 96 | 24 |
| B | 195 / 5076 | 30.97 / 83.27 | 137 | 8 |

Of the >50 ms combat intervals, 91 on A and 130 on B coincide with GC0.
Correlation is not GC pause duration or causality. B application RTT
p50/p95/max is 12/269/269 ms; pending receive bytes peak at 16275 and the
cumulative receive-budget exhaustion count at 62. These are not loss rates.
Local UDP, glcore, room camera and enabled counters are diagnostic conditions,
not default-renderer or public-network acceptance. Zero strengthened actions
were recorded, so the required ABBA / two-floor / per-peer action gate is
not met. No measured performance improvement is claimed.

## Navigation Investigation

A initially obtained a complete 27-cell path to `(30.5, 136.5)` at 321.82 s.
At 322.73 s it observed BulletKingThrone with rounded bounds
`(27.9, 116.8)->(30.1, 120.1)`. The earlier wall observation was
`(31.0, 119.0)->(41.9, 119.9)`. Subsequent attempts were empty or incomplete,
and A oscillated south/east of the exit until the 75-second walk timeout.
B reached Exit_Room_Basic. Observed doors were unsealed, input was free
and enemies were absent; none was forcibly changed.

Terrain rows 121-123 have floor cells only at x 29-30 in the inspected
exit corridor. The narrow passage, coarse path grid and expanded observed
collider footprint are a hypothesis, not a confirmed cause. Existing logs
round bounds to one decimal, so they cannot establish exact pixel clearance.
`FullRunObstacleAllows` and `FullRunCellAllowed` retain their 0.1 margin,
asymmetric footprint and escape rules. No assertion or native collision
was weakened. The native pathfinder's MaxSteps is path depth, not expanded
node count; increasing it is not an evidence-based repair here.

Subsequent read-only asset inspection found the native throne accepts ordinary
gunfire and has 50 HP. A fixture-only observed-throne input candidate now passes
918 navigation checks / 329 mutants and real-assembly COMPILE_ONLY. This
does not establish the exact clearance cause or repair this terminal run.
See `docs/r88-throne-navigation-20261008.md` for native resource identity,
unchanged collision/timeout rules, failed-test history and verification.
A reviewed new freeze and the existing unified runner are still required.
Ordinary/hidden routes, NPCs, statistics, four-peer/real-network tests and every
other applicable goal remain in scope.
