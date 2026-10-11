# R88 Particle Trail And Cannonbalrog Smoke Source Review

Independent read-only correctness review for the next R88 batch. This is a
source review, not a native acceptance, not a pixel-correctness proof and not a
green-light for batch freeze. No product or test file was edited, nothing was
built, launched or deployed, and no goal status was changed. Only this file was
written.

## Reviewed Scope

Read the current on-disk source of both lanes plus their integration points:

- Mine Flayer trail: `src/EtgMultiplayerMineFlayerTrailCapture.cs`,
  `...TrailHost.cs`, `...TrailSender.cs`, `...TrailTransport.cs`,
  `...TrailReplay.cs`, `...TrailWire.cs`, `...TrailSampler.cs`,
  `...TrailVisual.cs`, `...TrailResources.cs`, `...MineFlayerVisuals.cs`.
- Cannonbalrog smoke: `src/EtgMultiplayerCannonbalrogSmokeCapture.cs`,
  `...SmokeHost.cs`, `...SmokeSender.cs`, `...SmokeTransport.cs`,
  `...SmokeReplay.cs`, `...SmokeWire.cs`, `...SmokeCodec.cs`,
  `...SmokeSampler.cs`, `...SmokeResources.cs`, `...SmokeVisual.cs`.
- Integration: `src/EtgMultiplayerMod.cs` (1544-1549 tick chain, 1559 phase
  exit, 3918-3935 `ClearEnemies`), `src/EtgMultiplayerProjectiles.cs`
  (614-627 destruction retire, 1270-1274 `ClearProjectileState`),
  `src/EtgMultiplayerWorld.cs` (209-216 tombstone, 313/342/343 payload
  classification, 466/505 world envelope), `src/EtgMultiplayerWorkScheduler.cs`
  (`FrameWorkGovernor` ms clock contract, 505-521 estimate, 1002-1017 settle).
- Tests were read to scope coverage only; the R4 contract suites require
  Windows PowerShell 5.1 and a deployed candidate hash and were NOT run.

### Source hashes (SHA256, current working tree)

```
c6034ea2e2eed43acd7b3c0c30f73abebddc151123a9e30354366fe4eaa637cc  src/EtgMultiplayerMineFlayerTrailCapture.cs
67d7a1188907a5df1d5f7e339c2def98e7be48c60354ee62bcc4b64ce62718db  src/EtgMultiplayerMineFlayerTrailHost.cs
1bc9146000d270d381be933069be4acde0395a98982a72ff1b72a884b6f47ab3  src/EtgMultiplayerMineFlayerTrailReplay.cs
7c45460ea17f05e9483333075e5ad2f9a67d5dc3967c4a7b701ebcca3f38bfcb  src/EtgMultiplayerMineFlayerTrailResources.cs
cf73cb8f8bf9d2a52afb649721331282c29a9550f3f4e83bcbd26df7fb0873b8  src/EtgMultiplayerMineFlayerTrailSampler.cs
0c36fea3cfef64cf6e1c78c864c53f21e0deee6c43dab810a64186d173c08cfc  src/EtgMultiplayerMineFlayerTrailSender.cs
e0f46ef09f5d6a90f39ef65e72b696c98b6ad2fb690072bd00434d9e0f825685  src/EtgMultiplayerMineFlayerTrailTransport.cs
10dffa4bf65218c0b381ba2df6eb689de202acafd36c51f057602976440e10fe  src/EtgMultiplayerMineFlayerTrailVisual.cs
32fe1307c7bb8dfdeae596a11b732c13ba30e6f96fe3022d3b0cc3440b07584d  src/EtgMultiplayerMineFlayerTrailWire.cs
95e1996100761235516afd12c7933cfb7d02c3661f22f7ff29197759c8827410  src/EtgMultiplayerCannonbalrogSmokeCapture.cs
b79b8545d16d6812733a484cd2970a3e913fb085477dafec34c96da6b89db317  src/EtgMultiplayerCannonbalrogSmokeCodec.cs
2f9a51f388ef5e2ed30d1cc32e8f9914ef7fb2eb87bc94988c049645ad0e8dc3  src/EtgMultiplayerCannonbalrogSmokeHost.cs
3edf2fdf12e6727428e8ac9b2714ab2beea3dbe28d7bf58cc303dca7458545ba  src/EtgMultiplayerCannonbalrogSmokeReplay.cs
c067b6ced4ec656569a3ca2fad98b5375a817dda671435bb2e9bcd0cc98464ff  src/EtgMultiplayerCannonbalrogSmokeResources.cs
fb275929877009484ef2e8d106624573ba1b363d463a005a1576d25e37b3ae24  src/EtgMultiplayerCannonbalrogSmokeSampler.cs
42e7790e23a65ac553cf66a4a76d878302203ab41aea3ad71f75a81ca57c8a9d  src/EtgMultiplayerCannonbalrogSmokeSender.cs
85e7e17a9e3ec816bd23de4d121d1620e7fc6525d71d61c4d35944ede582b8a5  src/EtgMultiplayerCannonbalrogSmokeTransport.cs
e4f3586139be175144eaae7c565b6baff1eca2bded65aa02bb1fa818d513cccb  src/EtgMultiplayerCannonbalrogSmokeVisual.cs
dd49ec81a4d1f773decd1d20b9bd902563be15a42d77e1f4d1336f9def99db72  src/EtgMultiplayerCannonbalrogSmokeWire.cs
3d8c002a9bc60d22558b34d36afb8538eff17a53a8055174b443ff23cdc72f38  src/EtgMultiplayerMineFlayerVisuals.cs
```

These hashes fix the exact bytes reviewed. They are an input identity only:
identical input hashes do NOT establish that any captured or replayed geometry
is pixel-correct, that a native strip/particle system matched, or that a remote
client rendered anything. No image, frame or screenshot was inspected.

## Method Note: Native Gates Versus Source Bugs

Several guards are deliberate native-identity gates, not defects, and are
called out as such below so they are not "fixed" by relaxing a check. The
findings that follow are source-level correctness defects that survive the
native contracts: state that should be dropped is retained, or state that
should be re-eligible is marked spent. Each finding gives the exact current
file and line, the mechanism, and a concrete counterexample. None is proven to
have produced a live user-visible failure; none is closed.

## Findings

### T1 (lifecycle leak): a boundary-violation end leaves the trail capture in the dictionary

File/line: `src/EtgMultiplayerMineFlayerTrailCapture.cs:103-112` versus the
remove-branch at `:100-101`, re-admitted at `:119`, skipped at `:145`, capacity
gate at `:134`.

`SampleMineFlayerTrailCaptures` has two ways to end a capture in its first pass:

- If the projectile id vanished from `hostProjectiles`, it calls
  `EndMineFlayerTrailCapture(capture)` and then `mineFlayerTrailRemoved.Add(pair.Key)`
  (`:100-101`), and the id is removed from `mineFlayerTrailCaptures` at `:114`.
- In the `else if` boundary branch (`:103-112`) it calls
  `EndMineFlayerTrailCapture(capture)` for many conditions (floor change, dead
  replica, `capture.state`/`capture.projectile` reference mismatch, owner
  mismatch, template mismatch, owner-actor mismatch) but does NOT add the id to
  `mineFlayerTrailRemoved`.

Mechanism: `EndMineFlayerTrailCapture` (`:190-202`) sets `ended=true`, nulls
`sampler/state/projectile/actor` and, when `publish` is true, calls
`PublishMineFlayerTrailCapture`; it never removes the entry from
`mineFlayerTrailCaptures`. Because the id was not queued for removal, the entry
persists. In the same call's second loop, the id is still present in
`hostProjectiles`, so `TryGetValue` at `:119` returns the ended capture, and
`if (capture.ended) continue;` at `:145` skips sampling forever. The stale,
ended (boundary-violating) capture therefore keeps occupying a slot against the
`mineFlayerTrailCaptures.Count >= 256` gate at `:134`.

Counterexample: host a live Mine Flayer `bounce` projectile whose capture is in
`mineFlayerTrailCaptures`. The owning enemy moves to the next floor (or the
`owner.actor` reference changes). At the next sample `capture.floor !=
hostFloorCounter` (or the actor reference mismatch) is true, so `:112` ends the
capture but does not remove it. The id is not in `mineFlayerTrailRemoved`, so
`mineFlayerTrailCaptures` still holds the ended capture. If 256 distinct
projectile ids each pass through this branch without the id ever leaving
`hostProjectiles`, `mineFlayerTrailCaptures.Count` reaches 256 and every new
live `bounce` projectile is rejected at `:134` ("Mine Flayer trail capture
capacity"), even though those captures are ended and reference nothing.

This is a source bug, not a native gate: the `:134` capacity check is
legitimate, but the dictionary is expected to release ended captures while the
projectile row still exists — the vanished-row branch at `:100-101` does
exactly that, so the two branches disagree. Coverage:
`tests/MineFlayerTrailCaptureTests.cs` exercises capacity recovery only through
the explicit removal path (`:275-278`); no test asserts that a
boundary-violation `EndMineFlayerTrailCapture` is dropped from
`mineFlayerTrailCaptures`.

### T2 (live sender): the round-robin marks a peer spent before the revision check, permanently swallowing that frame's new geometry

File/line: `src/EtgMultiplayerMineFlayerTrailSender.cs:184-187` (order of
`candidate.Used[peer] = candidate.Sequence;` before
`if (candidate.Latest.Revision != revision) continue;`), the pending predicate
at `:42-53` (`HasPending` requires `owner.Used[peer] != owner.Sequence`), and
the abandon-at-`capturedAt` expiry at `:114-115`.

In `Pump`, when a slot has no flight but a newer `Latest` is unwatched, the code
sets `candidate.Used[peer] = candidate.Sequence` and then, if
`candidate.Latest.Revision != revision`, `continue`s without creating a flight
(`:186-187`). The `Used` marker is a per-owner/per-peer "already handed to this
peer at this sequence" memo.

Mechanism: marking `Used[peer] = Sequence` while refusing to fly the blob means
`HasPending` (`:48-49`) no longer reports that owner/peer pair as pending, and a
later `Pump` at the *matching* revision will not re-enter the `flight == null`
branch for that peer (it is filtered out by the `Used[peer] != Sequence` test),
so the frame is never sent to that peer. The blob is not recoverable: the
sender stores only `Latest` (no per-sequence history), and
`ExpireCore` releases `Latest` once `now - Latest.Captured >= SendSeconds`
(`:114-115`), so the window is lost.

Contrast: the smoke sender assigns `Revision` to the flight object at creation
and only then records `candidate.Used[peer] = candidate.Sequence`
(`src/EtgMultiplayerCannonbalrogSmokeSender.cs:223-226`), i.e. it marks the peer
spent at the same moment it commits a flight. The trail sender's ordering is the
defect.

Counterexample: with `ProtocolRevision = R`, `Queue(frame@seq=5)` succeeds and
stores `Latest{Sequence=5, Revision=R}`. A `Pump(now, revision=R+1, ...)` runs
first (a session whose wire revision advanced by one): the loop reaches the
owner/peer, sets `Used[peer]=5`, sees `Latest.Revision (R) != R+1`, and
`continue`s. Now `Pump(now, revision=R, ...)` in the same or a following frame
finds `flight==null` but `Used[peer]==5==owner.Sequence`, so it selects nothing
and returns 0. `HasPending` also returns false for that pair. At
`now - Latest.Captured >= SendSeconds` the blob is released, and peer never
receives sequence 5.

Qualification (does not close the defect): `ProtocolRevision` is a single
session-constant byte, so a within-session revision flip is not the observed
live path — this is latent, not proven to fire in a real match. It is still a
correctness bug in the pump ordering, and the accompanying test
(`tests/MineFlayerTrailSenderTests.cs:121-128`) asserts only `Pump == 0`; it
never checks that a subsequent `Pump` at the original revision still delivers,
so the swallow is untested.

### S1 (actual governor / admission): the smoke host returns before entering the governor when there are no peers, unlike the trail host

File/line: `src/EtgMultiplayerCannonbalrogSmokeHost.cs:61`
(`if (cannonbalrogSmokePeers.Count == 0) return;`) sitting before
`workGovernor.Enter(FrameWorkGovernor.PhaseMesh, ...)` at `:62` and before the
capture queue loop at `:68+`. Compare
`src/EtgMultiplayerMineFlayerTrailHost.cs:80-89`, which instead keeps the
governor open and guards the inner work with
`if (mineFlayerTrailPeers.Count == 0) continue;` at `:87`.

Mechanism: the smoke host performs the peer-collection + `SetPeers` + `Expire`
and the de-dupe/`FrameId` book-update (`:46-60`) and then bails out before
`Enter`/`Exit`. Two consequences:

1. Actual governor accounting: when no eligible peer is present, the smoke
   sender's per-frame `PhaseMesh` interval is not recorded at all, so the
   frame's phase union/self time omits the work this path did (peer scan,
   `SetPeers`, `Expire`, diagnostics) and the two lanes' governor behavior is
   not equivalent for the same no-peer state.
2. Lifecycle/admission coupling: because the function returns before the
   two-pass queue loop, ended captures are never converted into an `Ended`
   frame while peers are absent. `ClearCannonbalrogSmokeSender`
   (`:163`, `:174`) resets `capture.queuedSequence = 0`, and the `Ended` frame
   is only produced by the `pass == 0` branch in the queue loop, so an ended
   capture that never got queued can later be re-queued as an ended frame on
   peer return; the trail lane's in-loop `continue` avoids dropping into the
   early-return path at all and never loses the governor interval.

Counterexample: start the host, then let `cannonbalrogSmokePeers` become empty
(all peers time out or slots go invalid) while a Cannonbalrog smoke capture is
live and then ends. Each tick reaches `:61` and returns, so the ended capture is
never queued and the `PhaseMesh` interval for those ticks is absent from the
governor's published phase numbers. Restore a peer and the still-live
`queuedSequence` state (never advanced to the ended sequence) allows the ended
frame to be emitted afterward — an ordering change the trail lane does not
exhibit.

Coverage: `tests/CannonbalrogSmokeHostTests.cs` asserts "host actual governor
reserves" only with peers present (`:45`, `:79`); there is no test for the
zero-peer early return.

### S2 (admission asymmetry): smoke `TryHeader` accepts `EnemyId == 0` while the trail wire rejects a zero projectile id

File/line: `src/EtgMultiplayerCannonbalrogSmokeWire.cs:74-91` (`TryHeader`
validates magic, message, revision, flags, `sequence == 0`, length and chunk
bounds, but never rejects `EnemyId == 0`; it decodes
`header.EnemyId = Get16(data, 12)` at `:88`), versus
`src/EtgMultiplayerMineFlayerTrailWire.cs:99-103`, where `TryHeader` rejects
`Get32(data, 12) == 0` (projectile id) and `Get32(data, 8) == 0` (sequence).

Mechanism: `EnemyId` is a `ushort` that comes from `(ushort)id`
(`src/EtgMultiplayerCannonbalrogSmokeCapture.cs`, the `EnemyId = (ushort)id`
frame build). Id `0` is a reserved "none" value in this codec family — the
trail lane treats id `0` as invalid at the wire. The smoke lane accepts it and
then `HandleCannonbalrogSmoke` keys the stream dictionary on it:
`cannonbalrogSmokeStreams.TryGetValue(header.EnemyId, out stream)` /
`cannonbalrogSmokeStreams.Add(header.EnemyId, stream)`
(`src/EtgMultiplayerCannonbalrogSmokeTransport.cs:46-50`), and
`CannonbalrogSmokeStreamAlive` (`:61-80`) tests tombstone/`enemyStates` for that
same id. So a peer can allocate a stream under the reserved id `0` and, once
present, `enemyStates`/tombstone lookups for id `0` decide its life.

Counterexample: a well-formed 0xBD datagram (correct magic, `Message`, revision,
`sequence != 0`, valid chunking) carrying `EnemyId = 0` passes
`TryHeader` and creates a `cannonbalrogSmokeStreams[0]` entry, bounded only by
`CannonbalrogSmokeReplay.MaxTracked` (`:48`, value 32). The equivalent 0xBC
trail datagram with a zero projectile id is rejected at the wire. Admission is
therefore asymmetric between the two lanes for the same reserved id.

Scope/qualification: this is a bounded admission difference, not a claim of
unbounded or exploitable growth: the stream dictionary is capped at
`MaxTracked` (32) and the replay at `MaxPending`/`MaxBytes`. The defect is that
the smoke wire does not enforce the id-`0` invariant that the trail wire does.
Coverage: `tests/CannonbalrogSmokeWireTests.cs:238` constructs an ended encode
with `EnemyId = 0` on the encode side but no test asserts the wire `TryHeader`
rejects a zero `EnemyId` on receive.

## Not Re-Adjudicated Here

- The known high-capacity three-peer smoke failure remains NOT passed. It is a
  real open failure in the documented high-entropy case; this source review
  neither converts it to an arithmetic impossibility/pass nor replaces concrete
  code review with capacity arithmetic. It is reported, not resolved.
- The prior `docs/r88-live-governor-review-20261008.md` ms-vs-seconds clock
  finding and its `SettleWork` refund qualification (F2) are unchanged. This
  review did not re-derive them and does not contradict them; T2/S1 touch
  different mechanisms (per-peer `Used` memo; zero-peer early return), not the
  clock-unit question.
- Native gates deliberately left as-is and not to be "fixed" by relaxing:
  `MineFlayerTrailResources.Resolve`/`ValidateNode` identity checks,
  `CannonbalrogSmokeResources`/`CannonbalrogSmokeSampler` particle-system
  capacity/space/pose contracts, and the `MineFlayerTrailReplay` /
  `CannonbalrogSmokeReplay` bounded-budget checks. These are contract
  enforcement, not defects.

## Verification And Limits

- Findings T1, T2, S1 and S2 are derived from the current source at the hashes
  above, with concrete counterexamples; they are source bugs or source
  asymmetries, not native gate failures.
- No pixel, UV, sorting, material or animation correctness is claimed by this
  review; input hashes prove identity only.
- Tests were inspected for coverage scope only. The R4 contract suites
  (`tests/test_mine_flayer_trails.ps1`, `tests/test_cannonbalrog_smoke.ps1`)
  require Windows PowerShell 5.1 and a deployed candidate hash and were not run
  or bypassed here.
- The unindexed new files were read directly instead of via CodeGraph; the
  review therefore reflects the current on-disk files, matching the hashes
  above. No build, game launch, deployment, image inspection or goal status
  change occurred.
