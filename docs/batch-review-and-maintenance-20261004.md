# Batch review and build maintenance, 2026-10-04

## OMP evidence review

All three read-only dispatches in `run_79b98cfb7914` delivered artifacts,
were verified against their manifests, and were released. Task completion is
not product acceptance. The original reports are retained unchanged.

- Elevator: `build/review-20261004-batch/elevator/REPORT.md` and
  `MANIFEST.md` (14 output identities verified). H20900/C21044 received the
  same 24-room layout but the client remained loading until the host quit.
  Missing stage markers only bound the investigation; they do not prove the
  exact stalled coroutine. Codec field-count differences include reconstructed
  native fields and are not a proven cause. The suggested 30-second loading
  flag reset/retry/foyer fallback is not accepted: it does not demonstrate
  native coroutine termination or a successful floor transition.
- Performance: `build/review-20261004-batch/performance/REPORT.md`,
  SHA256 `2A51DE744D8116C0863F6CBB2079435B79E98B9056015B7042C0C735A428BADF`,
  29,390 bytes; 17 output and four input identities verified. Raw window,
  frame, packet and phase measurements are useful. The claim that 88% of
  time is outside the mod compares different sampling windows and is not
  accepted. BURST output is rate-limited to one second and cannot establish
  one-second work periodicity. Low handler cost or log byte volume does not
  exclude native rendering, physics, allocations or log-construction cost.
  The 21:59:50 interval includes the second Old King battle, not only
  postcombat. Keep the two cathedral epochs separate using their full layout
  hashes from `user-log-20261004-3-old-king-triage.md`.
- Environment: accepted source-map facts and rejected causal/implementation
  claims are recorded in `environment-replay-ordering-20261004.md`.

For orientation, first Old King client rolling-frame averages rose from
6.50 to 8.61 ms and p95 from 11.18 to 13.94 ms. In the 21:45:22 window,
projectile work was 50.849 ms across 1,151 frames, approximately 0.044 ms per
frame, not a 50 ms frame. Later client world work reached 1,891/1,912 ms
across 735/751 frames, versus host 143-167 ms across 1,625-1,642 frames.
These are measured differences to investigate, not isolated causal shares.
GC, GPU time and native collision/rendering attribution remain unmeasured.

Current `PerfCpu` also gates CPU/GC sampling behind continuous reporting,
while stall classification previously consumed the default zero regardless.
Thus old `cpu=0.0ms` output does not prove that a process was descheduled.
Correcting this instrumentation does not close LOG1004-05.

## Maintenance

Scope: only known runtime-copy paths in `multiplayer_mod/build`, batches
dated before 2026-10-01. No recursive deletion, no directory deletion.
Default `tools/prune_build_runtime.ps1` mode only generates a plan.
Apply rechecks absolute ancestry, reparse points, running build executables,
file lengths and SHA256 against the retained game dependency before removal.

- Isolation fixture: `build/runtime-prune-test-20261004-232324-890/result.json`,
  PASS, 26 checks. Covers dry-run behavior, cutoff, preserved evidence/saves/
  inputs/plugins, changed source/target, duplicate paths, path escape and
  junction rejection. No game launch.
- Plan, inspected before deletion:
  `build/runtime-prune-20261004-232341-984/plan.json`.
  67 old batches inspected; 2,808 candidates, 275,101,164 logical bytes.
  All candidates were BepInEx core DLL/XML copies with matching source hashes,
  18 dependencies across 156 runtime directories; no mismatches skipped.
- Apply receipt:
  `build/runtime-prune-20261004-232341-984/result-20261004-232425-481.json`.
  COMPLETE; exactly 2,808 files removed, 275,101,164 logical bytes.
  Observed volume free-space increase: 279,347,200 bytes. This is a volume
  measurement, not an exact physical allocation calculation: concurrent
  writes, allocation rounding and hard links can affect the delta.
- Post-apply verification: zero candidate paths remained; all 18 retained
  sources still matched the recorded SHA256.

Logs, screenshots, saves and backups, plugins/patchers, source snapshots,
receipts, current builds, caches and other fixtures were not candidates and
were not removed. No uncertain temporary artifact was deleted merely because
its batch was old. This maintenance does not close any gameplay requirement.
