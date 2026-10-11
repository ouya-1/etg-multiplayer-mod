# R90 Native Diagnostic And Postrun Audit

## Result And Identity

`build/real-play-20261008-110002-970/result.json` is terminal `PASS`.
Both peers completed five Boss Rush floors, 14 boss rooms and four native
transitions, with final settlement recorded. `godMode=false`, fixture warps
and direct floor loads are zero. This is progression evidence, not acceptance
of the visual repairs or all 83 tasks. Do not restart this ended session.

- Freeze: `build/bossrush-batch-20261008-105416-258`, 1497 source entries
  and two full-unlock save inputs.
- Protocol114 product:
  `3440FA6A18481703143C103189FADCBDBF7472962556BBA513B1E94D771F2B92`.
- Actual run fixture:
  `C4B84E0D25CDCA8D83A87F8FBB3A300FEABB1B07804AE2EA5F62336A1EC4138D`.
  It is not the earlier COMPILE_ONLY fixture beginning `CF2A4A6C`.
- `runtime-identity-audit.json` verifies 49 inputs: 48 frozen matches and one
  generated Direct network plan, both runtime copies and launch receipts.
  These are on-disk receipts, not in-process module hashes.
- Postrun verification found all frozen snapshots unchanged. Before ledger
  edits, only the coverage analyzer and its regression test differed in the
  current source tree; the 270 product sources and built DLL were unchanged.

## Native Failures

Paths in this section are relative to the run above.

| Feedback | Authoritative evidence | Remaining work |
| --- | --- | --- |
| Bashellisk death | `B/BepInEx/LogOutput.log:3751`: `Bashellisk frame resource rejected`, enemy=1, sequence=3, index=0, parts=34, part=0, kind=0, collection=EBACB6DA, sprite=21, flags=25; five live matching-kind candidates, overrideMatch=0, definitionMatch=0 | Wire override flag differs from all authored candidates, which report override=0. Exact runtime material identity remains unknown; do not relax the resolver or claim the segmented animation fixed. |
| Mine Flayer projectile trail | `A/BepInEx/LogOutput.log:4988` and seven following incidents through line 5009: `Mine Flayer trail observation failed: System.InvalidOperationException: Mine Flayer trail vertex invalid` | Identify the invalid native vertex field and lifecycle; the observer did not provide a complete trail stream. Countdown reticles are separate. |
| Wallmonger death | `A/BepInEx/LogOutput.log:6505`: `DemonWall death observation failed: System.InvalidOperationException: DemonWall renderer not represented` | The host observer rejects an unrepresented renderer before a usable captured death sequence. Host collapse or cleared-room images cannot prove client replay. |

These failures supersede offline green tests and any earlier optimistic OMP
summary. No product guard or gameplay assertion was weakened in this postrun.

## Visual Qualifications

OMP performed image viewing; the coordinator checked paths, hashes, capture
receipts and source/log claims without viewing images. Original overclaims are
preserved in `review/early-visual-original.md` and
`review/late-visual-original.md`; corrected reports are adjacent.

- Corrected Beholster samples show a beam on both peers. Original pairs with
  approximately 1065/982 ms separation were retracted. Presence in corrected
  pairs does not prove continuous beam motion or the full attack.
- Bashellisk body presence does not prove jitter removal or tail-first death.
- Tank turret/body images do not establish a map-column destruction transition.
- Meduzi projectile spirals do not establish rotating muzzle flashes; Cannonbalrog
  entrance smoke and eye animation remain unverified.
- DoorMimic paired body/beam samples establish sampled presence only. B's
  rx=188, visible=11, cease=177 and views changing 1 to 0 do not prove continuity.
- Priest lit intro images do not prove the complete body/head animation.
  Head/amulet child mappings are not the whole root body. Darkness is separate.
- Statue projectile rings are not eye trails. Adjacent host-red/client-blue
  captures are not a matched combat-eye pair; exact trail parity remains open.
- Dragun title/body images do not prove entrance VFX or eye parity.
  OMP reports the final settlement on both A1348 and B1331, whose recorded
  capture time is `2026-10-08T03:21:06.5659416Z`.

## Coverage Reanalysis

The original `fullrun-coverage.json` remains `FAIL`: its frozen analyzer
incorrectly required a local native victory callback on B. Actual results have
host A `nativeVictory=true`, B `nativeVictory=false`, and both
`bossRushCoveragePassed=true` / `bossRushSettlementVictory=true`.

The existing fixture already requires host native victory and, on configured
clients, final reason-2 settlement with the correct world/room, live primary
player, no local downed state, no enemies and visible settlement. The analyzer
now matches that contract: every role still requires both completion flags;
`nativeVictory` must be Boolean on every peer and true on A.

`tests/test_fullrun_coverage.ps1 -Mutations` passed 104 checks and six mutations
in `build/fullrun-coverage-test-20261008-115627-298`. Cases reject missing
settlement on A/B/C/D, missing host callback and non-Boolean native observations.
These are synthetic receipts, not additional native execution.

The new optional `-OutputDirectory` refuses existing report files and records
the analyzer identity. Separate output at `review/coverage-reanalysis/` reports
Boss Rush progression `PASS` on both peers, overall `UNCOVERED`, and
`fullAcceptancePassed=false`. The raw frozen report is not overwritten.

## Experience And Audits

`experience-20261008-112111-722/report.md` uses conservative adjacent fighting
samples in the same room/floor, maximum gap 0.75 seconds, excluding loading and
cross-boundary frame intervals. It does not cover every combat frame.

| Peer | Combat frames | p95 / p99 ms | Frames >50 / >100 ms | >50 ms with GC0 |
| --- | ---: | ---: | ---: | ---: |
| A | 19054 | 39.25 / 99.51 | 619 / 183 | 494 |
| B | 18787 | 44.22 / 103.84 | 796 / 261 | 570 |

B's pending receive peak is 96790 bytes and cumulative receive-budget
exhaustion is 253; application RTT p50/p95/max is 13/49/177 ms.
GC overlap is not pause duration or causality. Zero strengthened actions were
recorded. This local Direct UDP, glcore, room-camera diagnostic is not matched
ABBA, default-renderer or real-network performance acceptance.

All four owned GAME/CAPTURE processes were disposed with no finalization
failures. Five formal files remain unchanged, including formal plugin
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
Formal save audit records changed=0, missing=4, added=8, metadataChanged=3,
including Unity Analytics entries. Preserve `FORMAL_SAVE_MISSING`,
`SAVE_FILE_SET_CHANGED`, and `FORMAL_SAVE_METADATA_CHANGED`.
Unchanged formal files do not establish isolation.

## Retention

The metadata audit verified 2679 original PNGs and their receipts (A1348/B1331).
One-shot cleanup records under `review/postrun-audit/` prove:

- `duplicate-cleanup.json`: 2619 identical top-level copies removed,
  946089373 bytes, with original images retained at that stage.
- `ordinary-cleanup.json`: 2241 ordinary images removed, 810764255 bytes.
  At that stage, all 438 retained images and all 5358 request/receipt files
  were reverified: 60 unique OMP selections plus 378 special captures.
- `special-cleanup.json`: 360 additional redundant special images removed,
  129475079 bytes. `special-cleanup-verification.json` independently confirms
  all removals, all 78 final originals and all 5358 metadata files, with zero
  mismatches. The final set preserves all 60 earlier selections, 11 special
  selections, six supplemental selections and one additional reported anomaly.

Deletion uses checked absolute in-run paths, non-reparse files, matching
hashes/lengths and terminal process gates. Do not rerun any one-shot cleanup.
Across the three stages, 5220 image files totaling 1886328707 bytes were
removed: 2619 duplicate copies and 2601 of the 2679 original captures.
Retained imagery and OMP selection are evidence, not blanket visual acceptance.

### Special Review Corrections

The initial special OMP report claimed 378 reviewed captures, but its primary
sheet inputs covered only 322. A separate, execution-verified OMP task reviewed
the 56 omitted combat-room captures. Its five primary sheets explicitly map
every omitted input once; both reports and their original claims are retained.
All special and supplemental worker dispatches reached accepted settlement and
were released. The coordinator did not view images.

`special-retention.json` also described A305/B294 as simultaneous despite their
actual timestamps `03:06:25.0346494Z` and `03:06:17.0573593Z`, a difference of
7.9772901 seconds. Both originals remain protected as disputed evidence, not
a synchronized visual comparison. The reported `ITEM_STRING_NOT_FOUND` in
`A/captures/000089-pedestal-f1-net3-before.png` was conservatively retained
despite the worker's deletion recommendation; its cause is not established.
Supplemental similarity claims are used only for retention, not feature parity.

The first cleanup preflight rejected 43 timestamp strings whose only difference
was omitted trailing zeroes. Exact UTC tick comparison found zero time changes,
and all SHA256 values matched. The final plan records both representations;
validation still rejects real 100-nanosecond differences and malformed UTC.
Six focused validation checks passed. Original OMP manifests were not rewritten.
The special worker disclosed helpers outside its assigned report directory;
those external files were not part of this cleanup and were left untouched.

All 83 tasks retain their statuses: 16 closed, 67 open, including stopped
SAFE-01. Ordinary and hidden routes, NPCs, special enemies, statistics, endings,
performance and real-network requirements remain in scope beyond Boss Rush.
