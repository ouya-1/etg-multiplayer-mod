# R88 independent read-only review — beam & boss-body lanes

Scope: post-R87 changes in the MimicBeam lane, Meduzi muzzle flashes, Beholster
charge/muzzle, replica-body motion, and Bashellisk streamed death — sources,
wire codecs, `EtgMultiplayerMod.cs` integration callsites, and tests.

This is a read-only review. No product or test source was modified, no game was
launched, no build/deploy was performed, no images were produced, and no
assertion or goal was changed. Every finding below is grounded in the named
file and line of the code that is on disk today.

Date: 2026-10-08.

---

## 0. Reviewed revision (source hashes)

SHA-256 of the exact files read for this review. Paths are relative to
`multiplayer_mod/`. Line counts are for the same revision.

| File | sha256 | bytes | lines |
|---|---|---|---|
| `src/EtgMultiplayerMimicBeam.cs` | `151AC27FFF6D8B289C5F671384467D594B603BD8B8B8EFB0C41BA989955BAF8E` | 45076 | 890 |
| `src/EtgMultiplayerMimicBeamWire.cs` | `1B10604D8FD40958AA213D46D0C7A0707119B92FEFFF3934EB71600CB67C1DF6` | — | 533 |
| `src/EtgMultiplayerMeduziMuzzle.cs` | `C2777E9E7FFA48B162BDE4FD99E1D0D5BC46836293FF6D6253846B8DD44724CB` | 6473 | 115 |
| `src/EtgMultiplayerBeholsterCharge.cs` | `98E3EDF9FD19BF9344BF11E7816DB53E11E04C17790FFD117D1ECF83666AE501` | 18143 | 328 |
| `src/EtgMultiplayerBeholsterChargeWire.cs` | `C90F544428F6E86E7D3C9271D9F30017E56213B76898B8362DEA62D7140BC04D` | — | 118 |
| `src/EtgMultiplayerReplicaParts.cs` | `97C623B8950EB9149384D4BB40C55C2C69011C3779B13C1DDCA3741C45BE69E9` | 16051 | 318 |
| `src/EtgMultiplayerBossPartsWire.cs` | `398CCD6004DF23ADC582159B178B9EF08C4A799E87019BE1007E209587B3B2D0` | 1219 | 34 |
| `src/EtgMultiplayerBashelliskDeathTransport.cs` | `C30B1351B7C762C6C8FA46932CE1385BDB8B5E7B8C9C6241E52935EC9D005D58` | 7415 | 150 |
| `src/EtgMultiplayerBashelliskDeathWire.cs` | `5DE2CBF5F45A9545C058431F7192CA83FC2DE68345455CAA21E50BEDAE8D598A` | — | — |
| `src/EtgMultiplayerBashelliskDeathCapture.cs` | `33B03F0A1BD5FD0F20FCF7DBAD9E9481B206D73900D3EF220D71DE34B6208979` | — | — |
| `src/EtgMultiplayerMod.cs` | `97B399232101BA6641CF122F60193C054E6A4E4500A65F3D2F8960457BB18501` | — | — |

Frozen reference: `build/bossrush-batch-20261007-203110-180/src/` (R87 unified
batch source drop). Files whose 16-hex prefix differs from that frozen drop are
`MimicBeam.cs` (frozen `A551BAC272177695`), `MimicBeamWire.cs` (frozen
`7B916EF2F6B28413`), `BeholsterCharge.cs` (frozen `EE998DF3C0112855`),
`BeholsterChargeWire.cs` (frozen `8E196DE750BF3F61`), `ReplicaParts.cs` (frozen
`1A6DFCD07D89D0C2`), `BashelliskDeathTransport.cs` (frozen `D8C64CBFC64D4433`).
`MeduziMuzzle.cs` is absent from the frozen drop (net-new for R88).
`BossPartsWire.cs` is byte-identical to frozen. So every lane reviewed here is a
post-R87 delta and none of the findings below are inherited frozen behavior
except where explicitly noted.

---

## 1. Findings ordered by severity

Severity is judged against the R87 live evidence in
`docs/r87-client-stutter-20261007.md` and `docs/r87-boss-visual-batch-20261007.md`:
client combat stutter (p95 33–38 ms, over-50 ms frames incl. GC), Meduzi muzzle
flashes, Bashellisk body jitter + tail-first death explosions, Beholster laser.
Findings are reproducible by reading the listed lines; none was observed live
(no game run was performed for this review — see §3).

### F1 — HIGH: Bashellisk streamed death is silently dropped when the death records outlive the client's own terminal (`expiresAt` starts too early)

Files/lines:
- `src/EtgMultiplayerBashelliskDeathTransport.cs:43` — `HandleBashelliskDeath`
  sets `stream.expiresAt = Time.unscaledTime + 8f` on the **first** 0xB9 packet
  for the id.
- `src/EtgMultiplayerBashelliskDeathTransport.cs:65` — `TickBashelliskDeathStreams`
  closes+disposes the stream when `now >= expiresAt` (and also when `leave`).
- `src/EtgMultiplayerBashelliskDeathTransport.cs:128-129` — the view
  (`new BashelliskDeathVisual(...)`) is created **only** when
  `!stream.closed && now < stream.expiresAt`.
- Callsite `src/EtgMultiplayerMod.cs:3592` — the terminal is admitted only via
  `TryBeginBashelliskDeathView(id, st.actor)`, which runs after
  `BuryEnemyId(id)` (`:3581`) and the per-lane drops
  `DropReplicaBodyParts/DropEnemyLaser/DropMimicBeam/DropDaggerReticles/DropBeholsterCharge`
  (`:3582-3586`).

Mechanism. The host begins streaming 0xB9 records the moment the Bashellisk head
dies (`TickBashelliskDeathCaptures`, `EtgMultiplayerBashelliskDeathCapture.cs:169-182`,
20 Hz). The 8-second lifetime budget is anchored to that first record, not to the
client's own gameplay death of the same id. The on-screen terminal fires at
`EtgMultiplayerMod.cs:3592`, which the client reaches only after the id's death
has propagated through remote-state processing. If that propagation is slower
than 8 s (queued terminal behind a heavy frame, a room reload, or a re-observed
stream), `TickBashelliskDeathStreams:65` has already marked the stream closed and
nulled its frame/assembler before `TryBeginBashelliskDeathView` executes. The
admission path then sets `terminalReceived = true` and (because
`stream.closed == true`) skips creating the visual at `:128-129`, so
`TickBashelliskDeathStreams` immediately disposes an empty view: the head
explodes with no streamed explosion body.

Why this matters. This is the most plausible read-only explanation of the
reported "tail-first death explosions" / missing death-room explosion: the
death visuals are streamed but can arrive early enough to be past their 8 s
window by the time the client is ready to play them. It also interacts with
`leave` (`:62-64`): a room change or dungeon reload while the stream is open
closes it, so a re-entered room can never re-show the death.

Offline coverage gap. The transport tests deliver the terminal (the 0xB9
"Ended" + the gameplay death) in an order where the client is ready first, so
the expiry-only path (`now >= expiresAt` before terminal) is never exercised.
This is the single highest-value missing offline case. Native verification is
required because the timing depends on real frame pacing and real room
transitions.

### F2 — HIGH (stutter candidate): MimicBeam per-frame geometry is re-encoded and re-sent every 50 ms with no host-side cross-frame diff, allocating per frame

Files/lines:
- `src/EtgMultiplayerMimicBeam.cs:371-390` — `SendMimicBeamFrame` loops chunks,
  calls `MimicBeamWire.Encode(frame, ProtocolRevision, chunk)` per chunk, and
  broadcasts; failure of any chunk flags `mimicBeamRejected++`.
- `src/EtgMultiplayerMimicBeam.cs:248` + `269-343` — `BuildFrame` re-reads
  `mesh.vertices/uv/colors32/triangles` into fresh arrays every sample.
- `src/EtgMultiplayerMimicBeamWire.cs:210-262` — `EncodeFragment` allocates a
  fresh `byte[]` per chunk of exactly `1092` bytes (80 + 44*20 + 66*2).
- `src/EtgMultiplayerMimicBeam.cs:244-247` — the only cross-frame suppression is
  the signature guard (`sigVertexCount/layer/X/Y/Z == now`), which skips a
  re-send only when the mesh is byte-identical in those coarse fields and the
  last send was < `SampleInterval`; a beam that moves or re-tessellates defeats
  it every sample.

Mechanism. R87 lists the beam allocation path as an unshipped stutter
candidate. As currently written, the host still (a) reads four managed arrays out
of the Unity mesh each sample, (b) allocates a 1092-byte packet per chunk, and
(c) writes every chunk over the wire at up to 20 Hz per tracked beam, with the
redundant-cease throttle (`:221`) only governing the *cease* path, not the
visible path. `TickMimicBeams:588-615` iterates every tracked beam at
`SampleInterval` (0.05 s). With `MaxTracked = 512` the worst case is 512 beams ×
20 Hz × (1–24 chunks) × 1092 B, which is the same class of burst the R87 doc
attributes to remaining over-50 ms frames and GC pressure (over-50 ms frames
`537/569`, GC-counter frames `513/497`).

Counterexample to the "already throttled" reading. The visible-path guard
(`:244-247`) requires *all four* signature fields to match, so a beam that
jitters its origin by one float unit per frame re-encodes 1092 B × chunks × 20 Hz
despite visually moving by a sub-pixel. The doc's proposed "direct slice decode
vs full-frame temp" and "buffer reuse" mitigations are not present in this
revision (there is no pooled packet buffer; `EncodeFragment` news the array).

### F3 — MEDIUM: MimicBeam complete-frame replay is accepted with `tombstoned = false`, unlike every sibling lane

Files/lines:
- `src/EtgMultiplayerMimicBeam.cs:406` — `HandleMimicBeam` rejects the fragment
  early when `IsEnemyTombstoned(enemyId)`.
- `src/EtgMultiplayerMimicBeam.cs:477` — on reassembly completion,
  `mimicBeamReplay.Accept(complete, Time.unscaledTime, false)` passes a
  **hard-coded `false`** for the tombstone argument.

Sibling lanes pass the live tombstone test, not a constant:
`EtgMultiplayerDaggerReticles.cs:186`,
`EtgMultiplayerStatueEye.cs:157`,
`EtgMultiplayerEnemyLaserSights.cs:163`, and
`EtgMultiplayerBeholsterCharge.cs:151` all pass `IsEnemyTombstoned(frame.Enemy)`.

Mechanism/counterexample. The early reject at `:406` catches a single fragment
whose id is already tombstoned, but tombstoning can happen *between* fragment
reception and completion: `Accept` (`MimicBeamWire.cs:486-531`) uses its
tombstone argument only to gate the replay entry, so a beam whose owner is
tombstoned mid-reassembly is still admitted to the replay set (or a
`RejectThrough` empty entry, see F5). The consequence is a short-lived stale
beam draw (`TickMimicBeams:633` still re-checks `IsEnemyTombstoned(pair.Key)`
before `CanDraw`, `:634`, so the *draw* is protected — but the replay slot is
not, so it can occupy one of the 512 tracked entries until the 10-second/2-second
cleanup). Net effect is small but the inconsistency is real and is the kind of
divergence that later breaks the shared replay invariant.

### F4 — MEDIUM: Beholster charge same-sequence frames are a blind re-enable with no per-part revalidation

Files/lines:
- `src/EtgMultiplayerBeholsterCharge.cs:207-212` — when
  `view.sequence == frame.Sequence`, every sprite is re-enabled
  (`sprite.renderer.enabled = true`) and the method returns `true`, with **no**
  validation of collection/definition/collider and no refresh of
  position/rotation/scale/color/flip/perp.

Mechanism/counterexample. The per-part validation and refresh only run when the
sequence *changes* (`:213-226`, `:227-259`). Any client-side event that destroys
or disables a charge sprite between two frames of the same sequence (object
pooling, a room-cull, an unrelated `DestroyChargeSprite`) is silently undone by
the blind re-enable: the sprite reappears at its last-written transform, which
now disagrees with the host pose because the host has continued to move the
muzzle/eye. For the Meduzi muzzle (F6) and the Cannonbalrog eye this is the
mechanism the R87 doc describes as "rotating-shot muzzle flashes" / eye
artifacts. The same-sequence fast path is a throughput optimization that
assumes nothing else in the client can perturb the view between frames; that
assumption is not enforced.

### F5 — MEDIUM: MimicBeam `RejectThrough` leaves `Frame == null` entries that downstream code iterates

Files/lines:
- `src/EtgMultiplayerMimicBeamWire.cs:520-527` — `Replay.RejectThrough` writes an
  entry whose only valid field is `Sequence`; `Frame` is left `null`.
- `src/EtgMultiplayerMimicBeam.cs:484-491` — `ExpireMimicBeamPending` calls
  `RejectThrough` for a timed-out reassembly.
- `src/EtgMultiplayerMimicBeam.cs:625-637` — `TickMimicBeams` client loop
  iterates every replay entry and dereferences `pair.Value.Frame` via `CanDraw`.

Mechanism. A rejected-through entry carries `Frame == null`. `CanDraw`
(`MimicBeamWire.cs:477-484`) defensively checks `frame != null`, so the draw
path is safe, but the entry still consumes one of the 512 `MaxTracked` slots and
is only cleaned by the 2-second idle path (`EtgMultiplayerMimicBeam.cs:638-641`).
Under repeated expiry (e.g. a fractional-loss link) these empty entries can
accumulate up to `MaxTracked`, at which point `CanAcceptSequence`
(`MimicBeamWire.cs:486-531`) rejects new sequences for *other* ids once the
per-id count also saturates. This is a capacity/ordering hazard rather than a
crash, and it is exactly the kind of thing the R87 doc's "expire old assembly
before accepting a fragment" change was meant to bound; the empty-entry residue
was not bounded.

### F6 — MEDIUM: Meduzi muzzle edge sample captures the pre-adjustment transform

Files/lines:
- `src/EtgMultiplayerMeduziMuzzle.cs:99-113` — `MeduziMuzzlePoolFinalizer`
  invokes `SampleBeholsterCharge(current.id, current.owner, true)` (the edge
  sample) with the file's own comment stating that `SpawnVFX` returns **before**
  `VFXComplex` adjusts rotation/attachment/height.
- `src/EtgMultiplayerBeholsterCharge.cs:105` — the interval gate
  `!edge && now - owner.sentAt < SampleInterval` means the edge sample bypasses
  the throttle and ships the pre-adjustment pose.
- `src/EtgMultiplayerBeholsterCharge.cs:139-144` — the corrected pose is only
  captured by the owner's next periodic `SampleBeholsterCharge(edge=false)`
  tick (20 Hz).

Mechanism. The very first frame of a Meduzi muzzle flash is transmitted with the
sprite's transform *before* `VFXComplex` rotates/attaches/sethights it, so the
client draws the flash at the muzzle's unrotated origin for one 50 ms window
before the 20 Hz correction lands. For a rotating-shot enemy this reads as a
one-frame wrong-angle muzzle flash. The fix direction (sample from the adjusted
sprite on the next tick, or re-sample at the end of the finalizer after the
adjustment is applied) is not present in this revision; only the delayed
correction exists.

### F7 — LOW: Replica-body motion filter smooths position/angle but applies scale and height raw

Files/lines:
- `src/EtgMultiplayerReplicaParts.cs:249-274` — `ApplyReplicaBodyPose` snaps or
  lerps only `offset` (position) and `angle` (rotation) with
  `blend = 1 - Exp(-16*elapsed)` (`:199`).
- `src/EtgMultiplayerReplicaParts.cs:270-273` — `localScale = scale` and
  `HeightOffGround = height` are assigned unconditionally every tick.

Mechanism. The R87 doc's "16/s exponential-response filter" is applied to
position and angle only. The host samples body-part scale and height at 20 Hz
(`EtgMultiplayerBosses.cs:305-311`, `bossPartsSendTimer = 0.05f`) and the client
applies each raw sample immediately, so any host-side scale/height change
(asymmetric squash/stretch, or a height-step) reproduces on the client at the
full 20 Hz step size with none of the smoothing that de-jitters offset/angle.
This is the residual jitter the doc's smoothing was meant to remove; it is
strictly *less* severe than the offset/angle case (which is smoothed) but it is
the correct explanation for "Bashellisk body jitter" persisting on the
scale/height axis.

### F8 — LOW: MimicBeam `DrawMimicBeam` line 726 dead self-call

Files/lines:
- `src/EtgMultiplayerMimicBeam.cs:724-729` — inside the `if (view == null)`
  block, line `726` is `if (view == null) DestroyMimicBeamView(id);`.

Mechanism. At that point `view` is already `null` (the enclosing branch just
established it), so the condition is never true and the destroy is dead code.
No behavioral effect; listed so the next batch does not mistake it for a live
guard. It is harmless but it is the kind of duplicated guard that hides the real
recreate logic (`:727-729`).

### F9 — LOW (informational): Cannonbalrog eye sources are not gated on the muzzle owner

This finding is out of the strict beam/body scope but was reached from the same
`BeholsterCharge` lane and is included for the next unified batch:
`src/EtgMultiplayerBeholsterCharge.cs:118-122` discovers the
`chargeUpVfx`/`chargeDownVfx` eyes through the same `DiscoverChargeSources`
walk, and `EtgMultiplayerCannonbalrogEyes.cs:36` independently tests
`IsEnemyTombstoned(id)` but not the muzzle owner identity. The R87 doc lists
Cannonbalrog eyes/intro smoke as an open live failure; this note only flags
where the shared code path is, not a new defect.

---

## 2. Byte-budget / bandwidth cross-checks (non-critical, for the batch)

These are arithmetic checks that confirm the wire codecs' explicit bounds; none
is a defect.

- MimicBeam fragment = `80 + 44*20 + 66*2 = 1092` B ≤ `WireProtocol.MaxInnerPayload`
  (1164 B). `SendMimicBeamFrame` (`EtgMultiplayerMimicBeam.cs:379`) skips any
  packet `> MaxInnerPayload`, but at max geometry (`MaxVertices = 1024`,
  `ChunkVertices = 44`) the last chunk is `80 + (1024 - 22*44)*20 + ...`, still
  ≤ 1092, so the skip is defensive only. Cease is exactly `HeaderSize = 104` B.
- MimicBeam reassembly byte accounting (`EtgMultiplayerMimicBeam.cs:431`):
  `totalVertices*36 + totalIndices*2 + chunks + 128`. The `128` headroom plus
  per-frame `chunks` is conservative versus the wire's `totalVertices*20 +
  totalIndices*2 + 104`, so the `MaxPendingBytes = 4 MiB` cap is a client-memory
  guard, not a wire cap. With `MaxPendingFrames = 384` the two caps can both
  bind; the code checks frames only when `pending == null` (`:428`) and bytes
  every frame (`:455`), which is consistent.
- BeholsterCharge record = 44 B × `MaxSprites = 16` + `HeaderSize = 16` = 720 B
  ≤ `MaxInnerPayload`. `ValidFrame`
  (`EtgMultiplayerBeholsterChargeWire.cs`) rejects `len > 16 + 16*44`.
- BashelliskDeath record = 80 B; `PerPacket = 14` → `20 + 14*80 = 1140` B
  ≤ `MaxInnerPayload` (1164 B). The wire's `chunk`/`chunks`/`total` triple
  (`BashelliskDeathWire.cs`) makes each datagram self-describing, so a loss of
  any single record is detected by the exact-length and `count == min(14, ...)`
  checks. The R87 "three-peer 60 Hz high-entropy = 342 fragments/peer but only
  384 total accepted → zero complete peers" limit is a *manifest* bandwidth
  problem, not a codec bug, and is unchanged by this batch.
- BossParts record = 32 B × `MaxParts = 32` + `HeaderSize = 16` = 1040 B
  ≤ `MaxInnerPayload`. The per-record float check
  (`BossPartsWire.cs`, `n = 4..24 step 4`) validates offset/scale/height but
  **not** the RGBA bytes at `+28..+31`; that is safe because RGBA are bytes,
  but the next batch should not assume those four bytes are range-checked.

---

## 3. Native unverified gates (passing offline tests are NOT native proof)

The following are explicitly **not** proven by the offline suite. Each must be
exercised in a real host+client run before the batch is called fixed.

1. **F1 Bashellisk stream expiry vs terminal ordering (HIGH).** Needs a real
   scenario where the 0xB9 death records for an id are received > 8 s before the
   client's own gameplay terminal for that id (slow terminal, room reload, or a
   re-observed stream), verifying the client still shows the streamed death.
   Offline tests deliver the terminal first and therefore never reach
   `EtgMultiplayerBashelliskDeathTransport.cs:128-129` with `closed == true`.
2. **F2 MimicBeam host-side frame pacing under a live Door Lord / Beholster
   fight (HIGH).** Needs real per-frame timing (matching the R87 p95/p99/over-50ms
   instrumentation) with 1+ beams active to confirm whether the 1092 B × chunks
   × 20 Hz encode loop is a measurable contributor to client stutter and GC.
   Offline checks prove wire correctness, not frame cost.
3. **F4 Beholster same-sequence blind re-enable.** Needs a live client where a
   charge sprite is destroyed/disabled between two same-sequence frames to
   confirm the sprite reappears at a stale transform (the R87 "rotating-shot
   muzzle flashes"). Not reproducible offline because the offline harness does
   not externally destroy client sprites mid-sequence.
4. **F6 Meduzi muzzle pre-adjustment edge sample.** Needs a live rotating Meduzi
   shot to confirm the one-frame wrong-angle flash and that the 20 Hz correction
   visibly lands. The finalizer's timing relative to `VFXComplex` adjustment is
   engine-internal and cannot be proven by a unit test that constructs the VFX by
   hand.
5. **F7 Replica scale/height de-jitter.** Needs a live Bashellisk body with
   host-side scale/height motion to confirm the unfiltered 20 Hz step is visible
   as jitter distinct from the (smoothed) offset/angle. Offline tests exercise
   the filter math, not the perceived result.
6. **Beholster laser continuity (R87 open failure).** The beam lane read here
   covers the `LaserBeam` capture/send path (`EtgMultiplayerMimicBeam.cs:588-615`
   plus `GetBeholsterBeamTemplate:542-558`); whether the client's laser mesh is
   continuous through `StartFiringLaser`/`StopFiringLaser` edges in a real fight
   is not proven offline and is listed as an open live failure in the R87 batch
   doc.
7. **MimicBeam template resolution in the shipped bundle.** `GetMimicBeamTemplate`
   (`EtgMultiplayerMimicBeam.cs:503-525`) depends on
   `BraveResources.Load(MimicBeamTemplatePath)` and the
   `VFX_Enemy_Collection` path; the R87 mimic-beam doc marks this native stage
   UNVERIFIED. Ambiguous-collection handling (`:527-578`, `mimicBeamAmbiguous++`)
   also only manifests against the real authored collection set.
8. **Tombstone eviction interaction (`EtgMultiplayerWorld.cs:221-228`, 600 s).**
   The `MaxEnemyTombstones = 8192` / `EnemyTombstoneSeconds = 600` eviction is
   exercised only by long real sessions; a Bloom-filter false negative after
   eviction would re-admit a beam/charge/body for a dead id, and only a long
   native run can surface it.
9. **Combined batch stutter (R87 FAIL).** The unified batch's live acceptance
   criterion (client combat p95/p99 and over-50 ms frames vs the R87 baseline)
   can only be evaluated natively; no offline check substitutes for it.

---

## 4. Notes on evidence quality (from the R87 docs)

- The R87 OMP send review contains arithmetic/historical-unit errors, so its
  quantitative claims about the beam path must not be carried forward as fact;
  the numbers in §2 of this doc were re-derived from the on-disk codec constants.
- The R87 retention manifest's capture-time pairs are invalid and are not used
  here.
- Offline evidence builds referenced by the R87 docs
  (`mimic-beam-20261008-041119-587` = 315 wire / 141 runtime checks / 69 mutants;
  `beholster-charge-20261008-041008-105` = 310 / 45;
  `replica-body-motion-20261007-220822-668` = 512 checks / 15 mutants) exercise
  the codecs and the filter math; they do **not** exercise any of the nine
  native gates in §3.

## 5. Requested changes for the next unified batch (read-only recommendations)

1. Anchor the Bashellisk death-stream lifetime to the client's own terminal
   (or extend `expiresAt` and re-open a closed stream that is still within a
   retry window), so F1's expiry-before-terminal path cannot drop the visual.
2. Add a host-side cross-frame diff (or pooled encode buffer) to
   `SendMimicBeamFrame`/`EncodeFragment` so identical or sub-pixel-moving beams
   do not re-encode 1092 B × chunks × 20 Hz (F2).
3. Pass `IsEnemyTombstoned(...)` into `mimicBeamReplay.Accept`
   (`EtgMultiplayerMimicBeam.cs:477`) to match the sibling lanes (F3).
4. Revalidate parts on the same-sequence fast path in `DrawBeholsterCharge`
   (`EtgMultiplayerBeholsterCharge.cs:207-212`), or at minimum refresh transforms
   from the frame (F4).
5. Have `RejectThrough` retire/remove the empty entry rather than leaving a
   `Frame == null` slot counted against `MaxTracked` (F5).
6. Re-sample the Meduzi muzzle after `VFXComplex` adjustment (F6) and filter
   replica scale/height alongside offset/angle (F7).
