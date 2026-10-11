# R90 Diagnostic Candidate Review

Postrun: the frozen candidate completed the five-floor R90 progression
diagnostic, with native visual failures and incomplete full-goal coverage.
See `docs/r90-native-postrun-20261008.md`. This review is preserved as the
pre-run decision; its offline gates do not override those runtime failures.

This is an incremental source review for a diagnostic freeze, not native
acceptance or formal deployment. All 83 audit rows were re-read. Their
statuses remain 16 closed and 67 open, including stopped SAFE-01.
GOAL.md and all applicable historical acceptance requirements retain authority.

## Identity And Review

- Protocol: 114, including the new 0xBE host-observed Wallmonger death lane.
- Product: `3440FA6A18481703143C103189FADCBDBF7472962556BBA513B1E94D771F2B92`.
- Build: `build/r90-protocol114-build-20261008-103641-073`.
- Baseline: `build/bossrush-batch-20261008-065127-523`.
- Initial comparison: 1473 baseline entries, 1456 unchanged, 17 changed,
  none missing; 40 additions including Python files omitted by the older
  freezer. These additions are not all new work in this batch.
- Product delta: eight new Wall modules and six changed files:
  Bashellisk resources/visual, Mod, Protocol, World and TransportPolicy.
  All 270 current product source hashes match the successful build.

The eight Wall modules were reviewed through capture, sampling, authored
resources, wire validation, replay, pure visual rendering, client lifecycle
and host sending. Native death observation retains the actual corpse after
the AIActor and EnemyState disappear. Material identity is resolved while
native references are still valid. Six authored sprites and two exact material
slots are used; unknown materials and unsafe sprite definitions fail closed.
Client replicas contain no native death controller, AI, damage or reward logic.

The complete HandleEnemyRemove method was source-reviewed. An exact Wall
terminal uses the dedicated path and cannot fall back to the native client
death controller even when visual admission fails. Existing world-envelope
source, session, epoch and floor validation precedes the new handler.
The client binds the authoritative net-position room and exact actor, requires
terminal provenance, expires stale display at 0.35 seconds and cleans up on
world/room changes. The full terminal method is not executed by the focused
partial-plugin fixture; source review is not native authentication evidence.

Host sending preserves cached packets before new encoding, their original
0.20-second deadline and encoded-sequence SDK receipts. Both passes share
32 attempts per update, at most three peers, one governor frame and actual
millisecond Bulk reservations/settlement. This fixes the matched continuous
capture starvation counterexample without raising limits. SDK Sent is not
delivery, and work measurement does not preempt an expensive operation.

Bashellisk changes add bounded failure diagnostics only. Resource admission
was not relaxed. The R89 resource failure still lacks a proven root cause;
runtime material override is a reproduced candidate, not an established
explanation of that native failure.

The fixture delta was reviewed against R89. Boss Rush victory requires native
host completion or the configured client's authoritative final reason-2 receipt,
plus the final world/route/room, living primary player, no local down, no live
enemies and existing loading guards. Visible final completion is still required.
The RealPlayCombat delta is comment-only; survival checks are unchanged.
See `docs/r89-victory-input-20261008.md`.

## Verification

| Evidence directory | Verified scope |
| --- | --- |
| `build/demon-wall-death-20261008-103329-746` | 471 checks, 226 complete mutants, nine source integration checks, real API compilation; 23 source/snapshot pairs and eight API inputs unchanged |
| `build/mine-flayer-trails-20261008-103438-560` | 447 checks, 224 complete mutants, 11 source integration checks, real API compilation; 25 pairs and eight API inputs unchanged |
| `build/cannonbalrog-smoke-20261008-103438-570` | 610 checks, 254 complete mutants, six source integration checks, real API compilation; 27 pairs and eight API inputs unchanged |
| `build/bashellisk-death-visual-20261008-104414-812` | Existing visual regression and real API compilation; 31 diagnostic checks and 15 targeted diagnostic mutants |

For the first three rows, independent result/input audits found every mutant
exited normally with code 1, completed the full baseline check count and
recorded assertion failures. No input drift was found. These fixtures do not
execute native Unity. Wall revision checks reject previous-revision frames and
ends, reverse-version delivery, and old packets before replay allocation.

The existing opcode self-test reports 168 declarations, 146 reachable values,
145 audited policy rows and only the envelope unclassified; targeted removal
and policy counterexamples were caught. The full BuildOnly exited 0, with
zero source drift, five formal files unchanged and no save-audit failures.
Unchanged formal files do not prove isolation.

The first current-product COMPILE_ONLY attempt,
`build/real-play-20261008-103846-427`, was correctly rejected:
`Goal audit product changed; review the 83-row audit before launching a new batch.`
No process was launched and no gate was bypassed. This review permits updating
only the audit's reviewed candidate binding and scope, then rerunning the
existing compile gate before freezing.

## Reviewed Compile Gate

`build/real-play-20261008-104650-950` subsequently passed the existing
COMPILE_ONLY gate with protocol114 product
`3440FA6A18481703143C103189FADCBDBF7472962556BBA513B1E94D771F2B92`
and fixture
`CF2A4A6C098674235C67021CFF6A83C003954F115311FF369261F0C24A94B5FE`.
All 49 frozen inputs matched their receipts. Launched process count was zero;
all five formal files remained unchanged, and save/process audit failures
were empty. This is not isolation or native execution evidence.

`build/bossrush-probe-20261008-104825-197` passed 162 probe checks and 29
legacy mutations. Its actual victory-source fixture passed 69 checks;
all 34 victory mutants exited normally with code 1, the full 69 checks and
the expected assertion failure. The earlier non-mutation run is not used
as mutation evidence.

## Remaining Acceptance

R89 remains a terminal native failure. Its Bashellisk resource error,
Wallmonger death exception and final completion failure are not closed by
this review. The throne firing fixture remains unexercised in that run.

The known three-peer high-entropy smoke case still needs 342 fragments per
peer, accepts 384 total before expiry and completes zero peer frames.
A maximum Mine trail frame still uses 67 packets and 75872 inner bytes.
No timeout, quality, capacity or assertion was reduced to hide either limit.

After compile verification, freeze with the existing batch script and use
`tests/run_real_play_probe.ps1` for the unified diagnostic. Both peers use
full-unlock test-save inputs. OMP must inspect images using actual capture
timestamps. Native continuity, GPU behavior, scheduler timing and combat
performance remain unverified. Ordinary play, hidden routes, NPCs, special
enemies, statistics, performance ABBA and real network acceptance remain
within the full goal, not replaced by Boss Rush.
