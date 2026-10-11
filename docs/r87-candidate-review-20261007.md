# R87 Candidate Review

Candidate protocol112 SHA256:
`10E82FDE8740BB7A3AD5FAB260C4679A2F90CABDBA3116D332FE16DC53820253`.
This is incremental source review and permission to compile the fixture and
test this candidate, not native acceptance or completion of the 83 tasks.

## Reviewed Scope

Compared every one of the 1346 R86 frozen manifest entries against the current
tree: none missing, 42 changed at the initial comparison. Enumerated 62 added
source/test/tool/document files, including 14 new product sources.
`build/r87-integrated-build-20261007-202343-755/review-source-delta.json`
records the hashes before this review-document/audit-header update.
Read changed product integration diffs and the new implementations; unchanged
inputs retain prior review. Worker reports are historical, not approval.

- B9: actual native prefab/instance binding, stable sprite/particle identity,
  detached-child lifetime, visible flags, raw uint seed, paused authoritative
  particle age/full orientation, native killer removal and clipped scorch.
- B6 children: MineFlayer countdown, High Priest authored head/amulet and
  BossDoorMimic children. Root bodies retain their separate frame channel.
- Columns: exact native host transition, visual-only flakes/chunks, collision
  and passable-cell replay, ordering and persistent bounded late-object retry.
  Corrected a real namespace collision: column kind12, existing kinds8..11
  unchanged. Tests now use the actual reserved constants, not fictitious ones.
- Statue variant1: bounded complete world-point snapshots, exact authored
  child/material lookup, fresh LineRenderers, zero-history child identity,
  first-chunk material table, cross-chunk consistency, capacity and expiry.
- Mimic 0xBA: actual host mesh geometry, world-baked positions and normals,
  canonical chunks, consistent headers, decoded-memory budget, view reuse and
  cleanup. Client views never instantiate the damaging beam prefab.
- Dragun 0xBB: native OtherVFX live instances and actual ThirdEye references,
  continuously updated frames, particle pose/seed/age, stale-frame recovery,
  terminal/actor/world closure and authoritative-coordinate room admission.
- Mod/World/Policy: install, tick, terminal cleanup, reset, authority rejection,
  dispatch, shape validation, world scope and audited state lanes.
- Fixture movement: inaccessible in-range aim targets retain legal strafing;
  native input, damage, survival and victory assertions are unchanged.

## Offline Evidence

All paths below are beneath `build/`. These are actual-source stand-in tests,
real-engine API compilation, or static integration checks, not Unity execution.

| Evidence Directory | Result |
| --- | --- |
| bashellisk-death-wire-20261007-192234-652 | 5608 checks, 16 mutants |
| bashellisk-death-visual-20261007-192626-847 | 54 checks, 17 mutants, real API compile |
| bashellisk-death-resources-20261007-192653-183 | 29 checks, 4 mutants |
| mine-flayer-countdown-20261007-181248-013 | 26 checks, 11 mutants |
| boss-children-retirement-20261007-174813-014 | 59 lifetime/446 retirement checks, 10 mutants |
| boss-statue-identity-20261007-191719-840 | 21 checks, 13 mutants |
| boss-child-coverage-20261007-191719-878 | 12 checks, 6 mutants |
| column-20261007-201947-543-None | 136 checks; separate 44/44 mutation sweep |
| mimic-beam-20261007-201947-608 | 306 wire/90 runtime checks, mutation suite, real API compile, 8 integration gates |
| statue-trail-wire-20261007-201230-139 | 56 checks |
| statue-trail-runtime-20261007-201403-970 | 69 checks, 12 mutants, real API compile |
| dragun-intro-wire-20261007-194638-150 | 4727 checks, 13 mutants |
| dragun-intro-sampler-visual-20261007-194835-303 | 27 checks, 14 mutants, real API compile |
| dragun-intro-transport-20261007-202113-258 | 47 checks, 12 mutants, 9 integration gates |
| dragun-intro-resources-20261007-194947-296 | 16 checks, 6 mutants |
| fullrun-navigation-20261007-181119-195 | 878 checks, mutation sweep |
| pressure-door-wire-20261007-202226-694 | 1834 checks |
| pressure-door-state-None-20261007-202226-729 | 193 checks |
| dragun-bridge-20261007-202113-554 | 34 checks, 1 mutant |

Opcode reachability and its mutation self-tests passed: 143 reachable values,
142 classified messages plus the world envelope, no classification failures.
Three worker scratch-compile scripts had misleading failure handling; they now
require complete compiler success. Canonical focused tests above supersede
those scratch probes. Worker inbox-inspection helpers are not test gates.

## Build And Audit

`build/r87-integrated-build-20261007-202343-755` contains the full BuildOnly
log, source-input hashes, formal five-file hashes, and the read-only complete
formal-save-tree before/after audit. Build returned `BUILD-OK NOT-DEPLOYED`.
No source drift, formal file change or save audit failure was found.
No game was launched. Empty path projections in the original result serialize
as `[null]`; the underlying before/after manifests and zero-length comparisons
are the evidence, not that projection. This is not OS isolation proof.

## Native Gates Still Open

Full fixture compile-only passed at `build/real-play-20261007-202803-206`,
fixture `4C5150F0385651385F5471FAD30012C5B7ECB1DC95AF877903EE633B65278A47`.
Inspected original result, process finalization, formal files, save audit,
experience and coverage: zero launches/processes/failures, formal five files
unchanged, save changed/missing/added/metadata all zero, no runtime samples,
coverage UNCOVERED. Both explicit save inputs match the full-unlock
`828EA95C14B60367BB18EFF46BD532DA1DE260CE277034E1991F9C970D81E8D9`.
`build/bossrush-probe-20261007-202913-113` passed 153 checks/29 mutants.
The goal audit passed128 checks, all83 IDs and16 closures intact.

No R87 gameplay has run. Exact GPU appearance, material behavior, pooled VFX
timing and world transitions must still be observed. In particular, native
TrailRenderer versus LineRenderer gradient/width/temporal behavior is not
proven equivalent by matching world points. High Priest/Door Lord initial body
animation and Dragun eye identity require coherent paired intro sequences,
not presence-only evidence. B9 body disappearance needs the complete death
sequence. Missing renderers/resources are failures, never accepted omissions.

R86 remains a failed run, including its survival and formal-save audit labels.
Its 50 retained images include all 21 missing-receipt images; cleanup did not
repair evidence defects. All image inspection remains delegated to OMP.
No task status changes, no reopening user-accepted water/loading work, and no
resumption of SAFE-01. Ordinary gameplay, hidden routes/Old King, NPC services,
special enemies, stats, performance and real-network scope all remain required.
