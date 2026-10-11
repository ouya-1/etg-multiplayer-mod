# R88 Protocol 113 Review Qualifications

This is a source/integration review, not a completed freeze or native acceptance.
All 83 task statuses remain unchanged: 16 closed, 67 open. The failed R87 run
remains terminal; no game was launched or formal plugin deployed here.

## Accepted Fix And Regression

`src/EtgMultiplayerMineFlayerTrailSender.cs` previously assigned
`candidate.Used[peer] = candidate.Sequence` before rejecting a mismatched
revision. A subsequent pump with the correct revision could not start that
frame. The assignment now follows the revision check. The live caller uses
a session-constant revision, so this is a reproducible API defect, not a
proven cause of the user's native missing trail.

The actual sender/replay tests cover recovery with exact geometry, no repeated
delivery, and all three peer cursors. The new compiled mutant restores the
old assignment order. Protocol 113 adds the Mine trail 0xBC and smoke 0xBD
contracts and charge kinds 3/4/5 to the previous reviewed protocol 112.
Positive fixtures now use `WireProtocol.Revision`; previous-revision rejection
remains explicit, and the smoke sender's mismatched revision is computed from
the current revision instead of a literal 113.

- `build/mine-flayer-trails-20261008-051736-121`: 447 checks, 224 complete
  mutants, 11 callsite checks, real-API compilation. Independent audit:
  25 source/snapshot pairs and eight API assemblies unchanged.
- `build/cannonbalrog-smoke-20261008-051158-403`: 610 checks, 254 complete
  mutants, six callsite checks, real-API compilation. Independent audit:
  27 source/snapshot pairs and eight API assemblies unchanged.
- Every mutant exited normally with code 1, completed its full baseline
  check count, and reported assertion failures. No incomplete mutants.
- `tests/test_opcode_reachability.ps1 -SelfTest`: 167 declarations,
  145 reachable message values, 144 policy rows plus the outer envelope,
  zero unexplained policy changes; negative self-tests passed.

The initial protocol-113 runs are retained as failures, not overwritten:
`build/mine-flayer-trails-20261008-050909-260` and
`build/cannonbalrog-smoke-20261008-050909-375` used stale positive revision 112
in fixtures. `build/cannonbalrog-smoke-20261008-051031-522` then exposed the
literal-113 negative test. These were fixture repairs, not relaxed assertions.

## Particle Review

Raw report: `docs/r88-particle-trail-review-20261008.md`.

| Finding | Independent disposition |
| --- | --- |
| T1, ended capture retention | Not an established leak. The closed entry prevents the still-registered projectile identity from being re-enrolled after a boundary failure. `EndMineFlayerTrailCapture` releases native references; `RemoveHostProjectile` calls `RemoveMineFlayerTrailCapture`, and world clear removes the table. Tests cover no resurrection and capacity recovery after native removal. Capacity pressure from 256 still-registered closed identities remains a bounded risk, not permission to delete the ordering guard. |
| T2, revision consumes frame | Confirmed and repaired as described above. |
| S1, no-peer path unaccounted / end created only while queueing | Incorrect as stated. The actual Mod's enclosing `PhaseBusiness` includes peer collection, expiry, diagnostics and the early return, even without a nested `PhaseMesh`. The end frame is created by the capture lifecycle before sender queueing. No eligible peer means there is no send target; fixed capture expiry still applies when peers return. |
| S2, enemy zero accepted | Incorrect namespace comparison. Enemy IDs start at zero (`nextEnemyId`, `EntityIdAllocator`); projectile IDs use a separate nonzero uint namespace. Rejecting enemy zero would discard a valid owner. |

## Beam And Body Review

Raw report: `docs/r88-beam-body-review-20261008.md`.

| Finding | Independent disposition |
| --- | --- |
| F1, Bashellisk expiry/terminal order | An eight-second terminal delay can outlive the visual lease, but no native evidence establishes that delay as the R87 cause. Existing tests already cover early frames before terminal, terminal before frames, end before terminal, expiry and room/world cleanup, contrary to the report's general missing-ordering claim. The exact early-frame/over-eight-second terminal combination is not a new passing test here. Do not resurrect expired visual state to disguise delayed authority. Native terminal timing and tail-first continuity remain open; R87's observed missing authoritative-room admission was repaired separately. |
| F2, beam allocations/pacing | Host mesh getters, frame allocation and fragmented sends remain a genuine performance risk requiring measurement. The report's missing client-buffer/direct-decode claim is false: `UploadMimicBeamMesh` reuses upload buffers and `ReadInto` decodes directly to pending storage. The pre-getter throttle can be bypassed by changed origin, topology or layer; no universal 20 Hz cost bound or native FPS gain is claimed. |
| F3, `Accept(..., false)` tombstone | The actual synchronous handler rejects tombstones on every fragment before assembly; drawing rechecks current tombstones. There is no yielded continuation between this check and acceptance that supports the report's proposed race. Existing tests exercise suppression of stored and incoming frames. |
| F4, same-sequence charge re-enable | An externally destroyed or modified view is a possible robustness case, not a proven native cause. These are privately owned fresh sprites, not native pooled VFX. New authoritative poses use a new sequence; missing sprites are recreated on that path. The same-sequence fast path does not infer new host motion. No forced external-view-destruction experiment was performed. |
| F5, null-frame watermark | Intentionally retained bounded ordering state, not unbounded residue. `RejectThrough` prevents expired fragments from recreating that sequence; `MaxTracked` is 512. The two-second path disposes views, not this watermark. `DropMimicBeam` and world reset retire it. Removing empty entries without retaining ordering would reintroduce replay. Many incomplete distinct owners can still consume the bounded capacity. |
| F6, Meduzi samples before adjustment | Incorrect. The SpawnVFX postfix retains the runtime roots; the edge sample runs in the outer `VFXPool.SpawnAtLocalPosition` finalizer after synchronous `VFXComplex` pose/attachment/height adjustment. The comment explains why this finalizer is used instead of sampling in the SpawnVFX postfix. Native scheduler/visual acceptance is still required. |
| F7, raw scale/height proves residual jitter | Not proven. Immediate authored scale, including negative flips, and height were deliberately retained; the filter applies only to head-relative offset and shortest angle. Interpolating flips through zero would introduce a new visual defect. Native residual jitter remains open without attributing it to an unobserved scale change. |
| F8, nested null guard never true | Logically incorrect: inside `if (view == null)` the repeated condition is true. The destroy call also removes an old dictionary entry whose mesh was missing before creating its replacement. No unrelated cleanup refactor was made. |
| F9, Cannonbalrog lacks owner gating | Incorrect as a defect claim. `TrackCannonbalrogEyeOwner` checks exact GUID, `EnemyState.actor` reference, floor, tombstone, host authority and actor lifecycle. Eye pools are Cannonbalrog `eyeflash` / `shoot_vfx`, not Beholster charge pools. |

The beam packet arithmetic in the raw report also uses the wrong 80-byte
header. The actual maximum fragment is `104 + 44*20 + 66*2 = 1116` bytes,
within 1164. A 1024-vertex frame has 24 chunks, with 12 vertices in the last
chunk. This correction is not a bandwidth or rendering acceptance.

Both OMP tasks in run `run_38452d3be8c1` reached accepted settlement and were
released. Their initial bash use violated the supplied PS7 instruction;
the coordinator sent correction messages. Do not describe their process as
fully compliant. Raw reports are preserved; neither worker nor coordinator
viewed images for these source-review tasks. The user-owned Statue terminal
was not managed.

## Full Build And Remaining Gates

`build/r88-protocol113-build-20261008-052246-551` ran the existing
`build_and_run.ps1 -BuildOnly` with verified PS7 and no profile:

- Exit 0; 262 source hashes unchanged; five formal file hashes unchanged.
- Formal save-tree audit reported no failures.
- Protocol 113 product:
  `4820511B1CFF8C6D13EB35F5C24124B866A9CADB5CF9B36E0EE1DBD1C9305D86`.
- The output DLL is retained in the evidence directory. No deployment,
  freeze, native launch or `goal-audit.json` reviewed-hash promotion occurred.

Unchanged files are not OS/storage isolation proof. Offline engine stand-ins,
real-API compilation, SDK send acceptance, complete receive/application and
live renderers are not pixel or native-performance evidence.

The smoke high-entropy three-peer case still needs 342 fragments per peer
but accepts only 384 total before all flights expire, with zero complete
peers. Maximum trail frames still use 67 packets and 75872 inner bytes.
Neither the revision fix nor this review solves those limits. Actual smoke
occupancy, loss behavior, continuity, controller-free UV rendering, native
frame pacing, and the full normal/hidden/NPC/network/performance goals remain
open. The next freeze must not be described as acceptance of these failures.
