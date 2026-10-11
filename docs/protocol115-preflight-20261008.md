# Protocol 115 Preflight

## Status

2026-10-08, offline batch preflight only. Full goal remains 83 tasks,
16 closed and 67 open. This is not the complete incremental review,
a launch freeze, native acceptance or formal deployment.

`src/EtgMultiplayerProtocol.cs` now declares revision 115. The change
separates the new B9 optional material records, seven-part DemonWall
death frame and independently sized beam vertex/index buffers from
revision 114 peers. Their payload limits and rejection guards were not
relaxed. Protocol source SHA256:
`F804809785C0322E399CCBC5F646FBBBDF28E857639DE344031064CD8000D116`.

## Build Identity

Evidence: `build/protocol115-build-20261008-182844-864`.

- Existing `build_and_run.ps1 -BuildOnly` exited 0 with
  `BUILD-OK NOT-DEPLOYED`; its branch returns before deployment or launch.
- 271 product sources and 353 total compile inputs were hashed before
  and after compilation, with zero drift. Inputs include all source,
  17 referenced assemblies, embedded PNG resources and build/rules scripts.
- Product and evidence-copy SHA256:
  `81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.
  The earlier unrecorded-input compilation produced
  `5F555619D7501C1F919318320DE9125B5D5A23EFB76BC4CE07E15BC6C65E3793`;
  it is not the identity for this checkpoint.
- All five recorded formal files retained their hashes. Formal plugin:
  `83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
  This is a file comparison, not native-storage isolation proof.
- `product-source-delta.json` accounts for all 271 current product
  sources against R90: 252 unchanged, 18 changed, one added. The changed
  groups are Bashellisk capture/material replay, DemonWall shadow,
  beam capacity/conflicts, Mine trail capture/conflicts, report formatting
  and the protocol constant. Hash accounting is not source-review approval.
- `tests/goal-audit.json` still records R90 product
  `3440FA6A18481703143C103189FADCBDBF7472962556BBA513B1E94D771F2B92`.
  Its identity and all task statuses were left unchanged.

## Protocol Regression

All paths below are relative to `build/`. Every row used the actual
revision-115 protocol source. Engine stand-ins and real API compilation
do not execute Unity, Harmony, GPU rendering or multiplayer timing.

| Evidence Directory | Checks | Complete Mutants | Wiring | Source Pairs / APIs |
| --- | ---: | ---: | ---: | ---: |
| `mimic-beam-20261008-182337-791` | 419 wire + 219 runtime | 81 | 8 | 17 / 10 |
| `bashellisk-materials-20261008-182337-853` | 1021 | 130 | separate integration suite | 10 / 7 |
| `demon-wall-death-20261008-182337-778` | 521 | 252 | 9 | 23 / 8 |
| `mine-flayer-trails-20261008-182515-269` | 721 | 247 | 11 | 27 / 8 |
| `cannonbalrog-smoke-20261008-182515-463` | 610 | 254 | 6 | 27 / 8 |
| `beholster-charge-20261008-183048-537` | 310 | 45 | 11 | 16 / 10 |

`regression-audit-final.json` independently checks source/snapshot and
assembly hashes, mutant exit 1, complete applicable baseline counts and
nonzero failures. Mutant logs were also checked for one matching summary,
no `UNEXPECTED`, and exact expected failure/report text where retained
in result JSON. Each runner additionally enforces its expected failure.
No source or assembly drift was found.

The charge suite includes Beholster charge, Meduzi rotating-shot muzzle
and Cannonbalrog eye paths. Its runner now records API hashes before real
API compilation, verifies them and both source copies at completion, and
rejects unexpected exceptions. Assertions and product behavior were not
changed. Runner SHA256:
`04CDEAC71E79E814DFDCDC143D210600CA9C818A718F130AEFA3B673CCB929D5`.
The preliminary 18:25 charge result lacks an API manifest and predates
this runner change; the 18:30 result supersedes it for current evidence.
The preliminary audit JSON remains historical.

Adjacent `bashellisk-death-wire-20261008-182845-225` passed 5608 checks
and detected 16 mutants; all five input pairs match. This legacy runner
does not assert complete baseline counts for every mutant. It was
invoked independently with `pwsh -NoProfile -File` and exited 0.

Earlier wrapper invocations for the material, wall and legacy wire
suites incorrectly forwarded the final expected mutant's
`$LASTEXITCODE=1`. Their complete PASS reports and mutant logs are
preserved; these were wrapper statuses, not a newly discovered product
regression. Later commands use an independent script process and inspect
its exit status. No assertion or mutant exit expectation was weakened.

## Remaining Work

Finish the incremental source/task review and existing full probe compile
gate before changing the reviewed identity or freezing a launch. Continue
the interrupted Pi reviews only after local 19:00, using the recorded
retry relationships; no Pi worker was started for this preflight.

The next native diagnostic must use the existing
`tests/run_real_play_probe.ps1`, both full-unlock test saves, and the
required process, formal-file, save, capture, experience and coverage
audits. OMP reviews images; the coordinator does not view them.

User-reported laser disappearance/stutter, Bashellisk movement and
tail-first death, muzzle/eye/smoke/trail feedback, and R90 material,
trail and wall failures remain open. A decoded frame or a green offline
suite is not continuity evidence. The known synthetic smoke case still
requires 342 fragments per peer, admits 384 total and completes zero
frames across three peers; the maximum Mine trail remains 67 packets and
75872 inner bytes. These are capacity warnings, not native occupancy
measurements. No quality, deadline or capacity limit was raised.

Ordinary and hidden routes, NPCs, special enemies, statistics, endings,
same-freeze ABBA with at least two floors and 32 valid strengthened actions
per peer, default-renderer stability and real-network requirements remain
within the full goal. Boss Rush does not replace them.
