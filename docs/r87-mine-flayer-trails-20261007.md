# Mine Flayer Trail Candidate

The user's R87 report of missing projectile trails remains open. This is
separate from the claymore actor's red countdown ring.

## Current Replay Conflict Candidate

The coordinator's batch review found that a pending sequence ignored
contradictory headers and duplicate-slice payloads, then accepted later
fragments. A mixed frame could therefore publish and receive a new display
timestamp. This is an independently reproduced replay defect, not proof that
R90's eight invalid-vertex incidents or the user's missing trails had this
cause. The interrupted Pi review did not deliver this fix.

`MineFlayerTrailReplay.Receive` now releases the conflicting pending frame
while retaining its consumed sequence. Replaying that entire sequence cannot
reopen it. The last complete frame and its original receipt time are untouched;
only a strictly newer valid sequence may recover. Invalid packets and foreign
owner/template identities still reject without poisoning the admitted flight.

For already-seen chunks, `MineFlayerTrailWire.MatchesSlice` compares every
position, UV and color component against the owned decoded slice, including
signed-zero bits. Comparison writes neither the mesh nor the packet and
retains no packet copies. Identical duplicates change no count or deadline.
The wire layout, sender, float precision, 0.25-second assembly deadline,
0.35-second display deadline, 4096 identities, 256 pending frames and 4 MiB
budget are unchanged.

Evidence:

- `build/mine-flayer-trails-20261008-180403-452`: old product source, 649
  checks / 105 failures. Retained as the regression reproduction.
- `build/mine-flayer-trails-20261008-180502-912`: first fix, 649 checks /
  238 complete compiled mutants.
- `build/mine-flayer-trails-20261008-180810-705`: final 721 checks /
  247 complete compiled mutants, 11 callsite checks and shipped-API compile.
  Independent audit found zero drift in 27 source/snapshot pairs, eight API
  assemblies and all mutation logs. Every mutant exits 1, completes all 721
  checks and records its intended assertion failure without `UNEXPECTED`.
  The runner now also enforces final API hash equality itself.
- `build/mine-flayer-countdown-20261008-180810-646`: adjacent countdown
  30 checks / 13 detected mutants.

New cases cover seven metadata/shape conflicts, 27 changed components at
first/middle/last vertices, signed zero, repeated complete retries, previous
frame freshness, newer recovery and owned ingress. Direct read-only slice
checks cover 0/4/30/32/64/2048 vertices including final short chunks. Four
actual transport/replay/view scenarios verify no additional mesh upload,
unchanged old-view expiry and successful newer-frame recovery. Engine,
transport and clock stand-ins are not Unity, GPU or native-network execution.
The native trail adapter hash is
`FF88AF25C8C152F0629F9195BADBE7052266674CE11279419FF83DF57B82843D`.

Current SHA256:

| Input | Hash |
| --- | --- |
| `src/EtgMultiplayerMineFlayerTrailReplay.cs` | `1760A48D5C3C997CE1CF7C2C413DC05C1DA1637C1FCF2BA74EFD0BCAF4194B08` |
| `src/EtgMultiplayerMineFlayerTrailWire.cs` | `68B1DC953D7B802BCDC2FD848224746ABA0BFD64BD52ED0FD745A48391A7B461` |
| `tests/MineFlayerTrailWireTests.cs` | `F1198F413F9C4C71AD513A332B6C65C4D4A6DAB601ABCF24E867E6124E932E1D` |
| `tests/MineFlayerTrailTransportTests.cs` | `055BF656A6FE91EFC5615C1D6C7B06F5579FD1D2FC3B34F7D4C0BCC8333A9A57` |
| `tests/test_mine_flayer_trails.ps1` | `C7B8242FD802A5FC6D4F0797E91E0EE4A726C486691681B0F5B57B65E220CFBA` |

Full `build_and_run.ps1 -BuildOnly` passed with `BUILD-OK NOT-DEPLOYED`.
Unfrozen candidate DLL:
`4C07DBEDC8E842A11B024B485967D7F0C2D61035BFF5B99ED162173E60D93A94`.
Formal plugin remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
Protocol 114 and the R90 reviewed hash remain unchanged. This is not a new
batch review, freeze or run authorization. No game or Pi worker was started.
Native visuals, ordinary/hidden play, NPCs, statistics, endings, performance,
real networks and the 67-packet / 75872-inner-byte throughput concern remain
open. Earlier checkpoints below are historical.

## R90 Collapsed Bootstrap Candidate (12:54 Checkpoint)

R90 remains a native failure: host log lines 4988-5009 report eight
`Mine Flayer trail vertex invalid` incidents without identifying the field.
This subsequent candidate addresses a reproduced native-code edge case; it
does not establish that every R90 incident had that cause.

`decompiled/CustomTrailRenderer.cs` starts or re-enables a strip with two
coincident points created at the same time. Its age denominator is zero,
so UV.x becomes NaN while all four vertices coincide and both triangles
have zero area. The existing sampler rejected this frame, after which the
capture closed permanently even when later native movement produced a valid
strip.

The sampler now publishes an empty, nonterminal frame only for the exact
four-vertex collapsed shape: finite coincident local/world positions,
all UV.x NaN, alternating UV.y 0/1, valid colors and the unchanged native
index pattern. It does not modify the source, send NaNs, reduce valid
geometry, enable client simulation or accept other invalid fields.
The same capture identity resumes on later valid geometry. A finite
collapsed strip is not reclassified. Other vertex failures now log index,
count, world/color finiteness and both UV components, within the existing
eight-error bound.

`build/mine-flayer-trails-20261008-125427-222` passed 472 checks,
232 complete compiled mutants, 11 callsite guards and shipped-API
compilation. Independent audit found zero drift across 27 source/snapshot
pairs and eight API assemblies, and zero incomplete mutants. The adapter
hash also matches the recorded result. Each mutant exits1 normally and
finishes all 472 checks with the intended assertion failure.

The fixture compiles the entire decompiled `CustomTrailRenderer`, replacing
four ref-local assignments and one expression property with C#5 syntax and
adapting four mesh-array assignments to the test engine's lists. Native
update arithmetic is unchanged; the source and generated adapter hashes
are recorded. Engine math, meshes and scheduling remain stand-ins, not
Unity execution or GPU proof. Coverage includes creation, reuse, subsequent
movement, unchanged source mesh, old-view clearing, cold-start empty frames
through the actual sender/replay and subsequent pure-view recovery.
Near misses independently reject displaced x/y/z, differing count,
infinite/mixed UV.x, wrong UV.y, invalid colors, topology and transform.

The first run at `build/mine-flayer-trails-20261008-124909-226`
passed 467/232. The next 472-check baseline at
`build/mine-flayer-trails-20261008-125331-120` failed its display assertion
because the new test had not called the client Update tick after reception.
The test now executes that existing tick; no product admission or assertion
was weakened. Adjacent countdown tests passed 30 checks/13 mutants at
`build/mine-flayer-countdown-20261008-125427-282`.

No new product build, revision, freeze, deployment or game run followed
this change. Protocol114 R90 is the last tested identity, not the identity
of this changed source. R90 invalid-field attribution, native visual
continuity, bandwidth, performance and ordinary-play acceptance remain
open. The review/build/run statements below describe earlier stages.

## Protocol 113 Review

`build/mine-flayer-trails-20261008-051736-121` passed 447 checks, 224
complete compiled mutants, 11 callsite checks and real-API compilation.
All 25 source/snapshot pairs and eight API assemblies remained unchanged.
The sender now rejects a mismatched revision before consuming any peer's
unstarted sequence. Tests verify exact-frame recovery, no repeated delivery
and all three peer cursors; a mutant restores the old ordering.
Previous-revision rejection remains explicit. This latent API fix does not
establish the cause of the user's native missing trail.

The combined protocol-113 BuildOnly is recorded in
`docs/r88-protocol113-review-20261008.md`, along with independent qualifications
of both OMP reviews and failed fixture revisions. It is not a new freeze,
deployment, runtime identity or visual/performance acceptance. The full-size
67-packet / 75872-inner-byte trail remains an open throughput concern.

## Native Evidence

Read-only `tools/inspect_mine_flayer_trail_assets.py` output and input hashes:
`build/mine-flayer-trail-assets-20261007-235303-637`.
UnityPy resolves references through the assets' owning files, not global
path-ID or name guesses. No image inspection or Unity execution occurred.

- Mine Flayer GUID: `8b0dd96e2fe74ec7bebc1bc689c0008a`; root path ID
  `1345610877572430295`, `CAB-42ab63df5f6567654c12f066d52a9200`.
- Bullet bank has `default`, `bounce`, and `mine`. The `bounce` entry uses
  `MineFlayer_FakeBounce_Projectile`, path ID `3718381012002116746`.
- The exact `Sprite/trail` object has path ID `-6479328648427436597`.
  Its `CustomTrailRenderer` is path ID `4549037578299212128`, also referenced
  by the projectile and its `ProjectileTrailRendererController`.
  The trail references the same projectile rigidbody. No Unity TrailRenderer
  or ParticleTrail is assigned.
- Authored desired length is 2.5. The custom trail starts with lifetime
  0.30000001192092896, five color stops and widths from
  0.6000000238418579 to 0.10000000149011612.
- Material `DistortionLauncherTrailMaterial`, path ID `4584669880974750213`,
  is in `CAB-a8f24eb0ea0aa32d916e54aecc3fb639`. Shader `BlendVertexColorTilted`,
  path ID `401182220330022231`, is in
  `CAB-c08bb01b886a371577487435434d15c0`. `_Perpendicular` is 1.

`decompiled/MineFlayerSoundWaves1.cs` uses `bounce` for its reflected waves
and calls the native trail controller's Stop method. The controller reduces
lifetime during graceful stop. `decompiled/CustomTrailRenderer.cs` creates
the actual mesh and material in Start, updates after rigidbody movement,
and builds a connected strip, two vertices per point. Each segment is
`[2i-2, 2i-1, 2i, 2i+1, 2i, 2i-1]`.
The native code computes age-dependent UVs, colors, widths and final points;
its mesh has no authored normal array. `emit=false` alone does not mean its
existing mesh is hidden.

The current player-mesh path is player-owned, requires a sprite collection,
and accepts independent quads. The Mimic/Beholster beam path uses ushort
enemy ownership and sprite materials. Neither directly represents this
uint-projectile-owned custom-material strip. The normal projectile replica
disables the native trail controller and updates the bullet body only.

## Standalone Implementation

- `src/EtgMultiplayerMineFlayerTrailResources.cs` resolves the exact actor
  bank entry, serialized projectile/controller/rigidbody references and
  direct child path. It rejects ambiguity, extra trails, unsupported trail
  components and mismatched material identity. Binding the template as a
  live source is rejected. Both pre-Start and completed native mesh setup
  are supported; nothing is instantiated or enabled by the resolver.
- `src/EtgMultiplayerMineFlayerTrailSampler.cs` reads the actual mesh into
  reusable lists, validates its complete topology and finite data, and
  publishes double-buffered snapshots only after all checks succeed.
  Vertices are transformed to their rendered world positions; float UVs
  and float colors are retained, including non-byte-aligned colors.
  Layer, sorting layer, sorting order and actual renderer/hierarchy
  visibility are captured. Empty/cleared meshes are supported.
  The 2048-vertex bound rejects excess before geometry getters; it does
  not truncate or simplify a trail. This bound still needs native coverage.
- `src/EtgMultiplayerMineFlayerTrailVisual.cs` creates only an owned
  GameObject, MeshFilter, MeshRenderer, mesh and copied authored material.
  It uploads complete world-space geometry and the validated strip topology
  without native projectile, trail, AI or collision components. Reused
  upload lists retain capacity as topology changes. Hide clears geometry;
  constructor/upload failure and disposal release owned resources only.

## Host Capture Lifecycle

`src/EtgMultiplayerMineFlayerTrailCapture.cs` now observes registered host
projectiles at frame end, after native rigidbody movement. One coroutine
reuses its yield object and samples at the existing 0.05-second projectile
interval. This is read-only host capture; completed samples now publish
through the world-scoped transport described below.
The manually stepped engine fixture does not prove native scheduler order.

Admission validates both projectile registries, nonzero uint identity
(including uint.MaxValue), exact Mine Flayer owner and bounce bank entry,
current floor, session, native projectile and rigidbody state. Owner zero
is valid. Resource resolution is shared per exact actor; samplers and
snapshot buffers are reused. The observer caps registered captures at 256
and owner resources at 32, rejects excess without truncating geometry, and
logs only the first eight observation errors per world. Capacity rejection
does not construct an exception on every sample.

Already-bound native bullets continue after the boss dies or disappears;
stopped emission likewise retains the native tail. New enrollment still
requires a live, non-companion, non-tombstoned owner. Projectile or registry
reference replacement, changed owner, floor, template, invalid source or
session ends the old capture once and releases borrowed state. A closed
identity cannot resume until removed/reset. Pool reuse with a new uint ID
can enroll independently. Clear invalidates old coroutine generations
before stopping them and releases capture/resource maps.

`EtgMultiplayerMod` ticks the observer. `RemoveHostProjectile` releases its
capture before removing native registry entries, covering existing
destruction/pool-reuse paths; `ClearProjectileState` clears the observer.
The default native destruction path and pool cleanup clear the custom
trail. The projectile's DestroyMode is a runtime property, not an inspected
serialized value; native destruction-mode coverage remains required.

## Wire And Reassembly Candidate

`src/EtgMultiplayerMineFlayerTrailWire.cs` defines the integrated candidate
message 0xBC. Its 32-byte header carries full uint projectile/sequence,
ushort owner/template, canonical fragment metadata and renderer state.
Each 36-byte vertex contains exact little-endian float position, UV and
color. Connected-strip indices are implicit, not approximated as independent
quads. HDR colors, negative UVs, signed zero and subnormal float bits survive
the roundtrip. Each packet contains at most 31 vertices and fits the current
1164-byte inner payload limit. End and hidden frames are distinct.

At the supported 2048-vertex maximum, a frame takes 67 packets and 75872
inner bytes. At 20 Hz that would be 1517440 bytes/second for one projectile,
before outer headers and transport overhead. These are synthetic capacity
bounds, not measured native traffic or a bandwidth solution.

`src/EtgMultiplayerMineFlayerTrailReplay.cs` validates canonical headers,
lengths, identity and all float fields before allocating decoded buffers.
Fragments decode directly into pending arrays. It caps tracked identities
at 4096, simultaneous pending frames at 256, and pending plus published
geometry at 4 MiB. A new pending frame must also account for the old visible
frame. Only complete matching frames publish; incomplete frames never
overwrite visible geometry.

Pending expiry is fixed at 0.25 seconds and complete-frame freshness at
0.35 seconds. Duplicates do not renew either deadline. Expiry releases
geometry but retains sequence order; end and authoritative retirement close
the identity until world clear. Owner/template rebinding and invalid or
backwards clocks are rejected. A nearest-deadline cache avoids scanning every
tracked identity on every fragment before any expiry is due. This is source
behavior and offline verification, not measured native performance.

## Transport And Client Lifecycle

`src/EtgMultiplayerMineFlayerTrailTransport.cs` registers sampled captures
and end frames in a bounded pending table; it no longer encodes or broadcasts
inside the frame-end observer. `src/EtgMultiplayerMineFlayerTrailHost.cs`
drives the owned sender from Update using the actual frame work governor
and `TrySendWorldPacketToPeer` receipts. World clear releases captures
without publishing old ends in a new scope. `Sent` is SDK acceptance,
not remote delivery evidence.
Message 0xBC is registered in the world dispatcher and payload validator.
The audited policy row is State/UnreliableNoDelay; it is not exempted from
the existing bounded receive pump. The common host/session/floor envelope
gate precedes the client handler. The next batch still needs a protocol bump.

The client can retain a complete frame while its projectile or owner resource
descriptor arrives. It binds only the exact uint projectile, registry object,
live replica, owner and bounce template. Bound reference replacement or loss,
tombstones and end frames retire the visual. Surviving projectiles do not
require their boss to remain alive. Incomplete newer frames preserve the old
complete view; stale or unready views dispose owned rendering resources
without erasing bound identity or replay ordering. New complete frames can
resume after staleness, but terminal retirement cannot.

Client streams are bounded at 256 and replay errors at eight log messages per
world. Both projectile destruction paths retire known trail state, and world
clear releases views, replay buffers and cached resources. Unrelated
projectile removals do not insert into the 4096-entry trail ordering table;
the existing projectile tombstones already reject their late packets.
This was independently corrected and tested with 5000 unrelated removals.
Missing owner GUIDs wait for the descriptor rather than permanently closing
an otherwise valid early trail frame.

## Bounded Sender Candidate

`src/EtgMultiplayerMineFlayerTrailSender.cs` owns exact encoded geometry
instead of retaining the sampler's borrowed arrays. It tracks at most 4096
ordering identities, 256 active identities and three peers, with a 4 MiB
accounting limit covering owner metadata, newest encodings, older in-flight
encodings and the next encoding's temporary peak. Reference counts charge
shared per-peer blobs once. Expiry scans active identities, not all tombstones.
One pump attempts at most 32 datagrams within its caller-supplied byte budget.

Each peer completes its started frame before moving to the newest frame.
Only `Sent` advances its cursor; `WouldBlock` and `NotConnected` retain the
same packet and stop that peer for the current pump. Terminal adapter failures
discard the flight, and callback exceptions propagate after cleanup.
The fixed 0.20-second deadline starts at capture time, not encoding time.
End frames cancel old geometry and close the identity until clear.
Peer reorder preserves progress; a replacement peer starts from chunk zero.
Revision mismatch, invalid clocks, duplicate/old sequences, callback
reentrancy and malformed encodings cannot silently advance the stream.

The live host integration binds dungeon reference, floor, session epoch
and wire-session identity before accepting samples. Invalid or changed scope
clears captures, pending references and sender state. The pending table has
256 slots; existing entries can update at capacity. Ended captures release
native references and remain pending after removal from the capture map.
Each successful sample/end records its original time. Encoding takes ownership
before the next frame-end sample, and neither deferred encoding nor peer
backpressure renews the 0.20-second deadline.

The sender pumps at most once per governor frame. Encoding and each datagram
reserve/settle actual Bulk work in milliseconds within the enclosing Mesh
phase. Missing budget retains pending work; eligible peers need assigned slots
1..3 and a recent receive age. Actual world-send results determine progress.
The governor cannot preempt an expensive encoding once admitted; these
checks do not prove a native CPU bound or fair service under all live loads.
The bounded queue is not a bandwidth solution: the full-capacity geometry
still costs 67 packets/75872 inner bytes. Exact appearance, loss continuity
and native CPU/FPS remain unverified.

## Verification

Current `build/mine-flayer-trails-20261008-034319-218`:
443 checks, 223 complete compiled mutants, 11 source callsite guards and
shipped-game/Unity API compilation. Independent audit verified normal exit1,
all 443 checks and at least one targeted failure for every mutant, zero drift
across 25 source/snapshot pairs and eight API assemblies.
The host tests compile the actual work governor and capture/publisher/sender
chain. They cover deferred end delivery after capture removal, one pump within
an open frame, genuine receipt backpressure, encode/send budget exhaustion,
open-phase millisecond accounting, bounded pending replacement, original sample
deadlines, peer eligibility, invalid clocks and world/session cleanup.
The send adapter and coroutine scheduler are fixture stand-ins, not native
envelope, network or scheduler execution.

Adjacent smoke `build/cannonbalrog-smoke-20261008-034319-456` passed
589 checks/239 complete mutants with zero drift across 27 source/snapshot
pairs and eight API assemblies. These supersede the prior 437/216 and
583/232 host-integration runs.

The integrated host now queues terminal frames first, services existing
datagrams, then encodes replacement geometry. A second pump is forbidden in
the same governor frame. `HasPending` considers eligible peers, in-flight
fragments and unsent latest sequences, not merely retained blob count.
This prevents repeated snapshot encoding from spending each frame's Bulk
budget before an already queued transfer can send. Ends still cancel old
geometry before service; finished sequences and absent peers do not trigger
unnecessary service passes.

The sustained fixture samples every 0.06 seconds for 12 frames and advances
its measured clock by 0.00006 seconds per clock read. Using the actual governor,
both chains complete at least five small frames; restoring encode-first
ordering fails the sustained-send assertion. Seven new compiled mutants also
cover terminal priority, duplicate pumps and pending-work classification.
The stepped clock and small payloads are a regression model, not native CPU,
high-capacity throughput, network or scheduler evidence. No payload precision,
deadline, work share or datagram limit was relaxed.

Earlier host-integration attempts are retained:
`build/mine-flayer-trails-20261008-031602-723` failed fixture compilation
because the counter is `WorkDeferredCount`, not `WorkDeferred`.
The 428-check baseline at `build/mine-flayer-trails-20261008-031704-880`
passed but `transport-publish-client` was masked by the new scope guard.
The four publisher mutants now remove both relevant guards, preserving the
authority assertions. At `build/mine-flayer-trails-20261008-032045-744`,
the 434-check baseline passed but a missing capture under the
`transport-capture-send` mutant caused a fixture dictionary lookup exception.
The setup helpers now tolerate that deliberately absent capture, allowing
all assertions to finish and report failures normally.
`build/mine-flayer-trails-20261008-032220-759` passed 434/214; the current
run adds pending-capacity and existing-entry replacement coverage.

Historical standalone sender `build/mine-flayer-trails-20261008-030728-193`:
390 checks, 183 complete compiled mutants, 11 source callsite guards and
shipped-game/Unity API compilation. All 183 mutations exit1 normally, run all
390 checks and report the targeted failure. Independent audit found zero
incomplete mutations and zero drift across 22 source/snapshot pairs.
The new sender tests compile the actual sender and transport result types.
They cover owned exact roundtrip, independent peer cursors, byte/datagram
limits, original capture deadline, memory/reference accounting, lifecycle,
sequence wrap, backpressure, fatal receipts and callback exceptions.
An accepted-send-with-dropped-fragment case intentionally leaves the replay
incomplete, then recovers from a newer independent complete frame.
This is an in-process adapter test, not real network acceptance.

The preceding `build/mine-flayer-trails-20261008-030510-514` passed
384 checks and the prior 151 mutations; the 390/183 run added sender-specific
mutations and additional lifecycle/accounting assertions.

Historical transport-stage verification:

`build/mine-flayer-trails-20261008-010633-420`:
345 checks, 151 complete compiled mutants, 11 source callsite guards
and shipped-game/Unity API compilation. Tests compile all seven actual product
files, with the real protocol dependency. Nineteen source/snapshot input
pairs include the runner and integration sources.

New coverage exercises exact full-capacity float roundtrips, reverse
fragment order, every truncation, surplus bytes, reserved/invalid headers,
nonfinite data before allocation, actual sampler-to-wire-to-view rendering
data, duplicate/loss/expiry, sequence wrap and half-range rejection,
immutable identity, early retirement, partial cancellation, both retained
buffers, bounded capacity and deadline scheduling. Transport tests exercise
actual capture-to-send-to-receive-to-view behavior, authority guards,
descriptor delays, immutable replica identity, duplicate upload suppression,
stale/readiness recovery, immediate end/tombstone cleanup, silent clear,
capacity and bounded errors. Callsite checks cover shared integration source;
they do not execute the native envelope/network stack.
Each mutant must exit1 normally, finish all 345 checks and report its
targeted assertion. Exceptions are failures, not acceptable rejection
results in the malformed-packet helpers.
Independent result/input audit found zero incomplete mutants and zero drift
across all 19 original/snapshot pairs.
`test_opcode_reachability.ps1 -SelfTest` reports 144 reachable values,
143 audited/classified messages plus the envelope, and zero policy reasons;
removal and policy mutations are caught. Its pinned audit list now includes
the newly registered pure-visual 0xBC state message.
Adjacent `build/projectile-template-20261008-010933-695` passed 52 checks
and five mutants. The adjacent frame-end smoke observer suite
`build/cannonbalrog-smoke-20261008-011121-670` passed 300 checks, 83 complete
mutants and real-API compilation; its 12 source/snapshot pairs have zero
drift. These remain offline regressions. Prior adjacent
`build/mimic-beam-20261008-004756-619` passed 315 wire/108 runtime checks,
all 53 complete mutants, eight integration guards and real-API compilation.
The goal audit passed 128 checks with 83 tasks/16 closed unchanged. All
associated test processes completed. The formal plugin hash remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`;
unchanged formal files are not an isolation claim.

The initial transport compile in
`build/mine-flayer-trails-20261008-010122-891` failed because the fixture
referenced a nonexistent `Tracked` property; it now uses the actual `Count`.
The next attempt's Unity fake-null cleanup assertion was corrected to test
object identity. `build/mine-flayer-trails-20261008-010253-150` passed
339 checks and the earlier 118 mutants, but did not yet cover the new
transport mutations. The current 345/151 result supersedes that evidence
and the prior wire-only 291/118 result.

`build/mine-flayer-trails-20261008-004319-620` failed the complete mutation
gate for `replay-retire-closed`: the early-retirement test's template mismatch
masked the missing closed flag. The fixture now supplies matching owner and
template values, independently proving the retirement guard. No product
assertion was weakened. Earlier 282/75 and 286-check results are superseded.

Historical host-capture verification:

`build/mine-flayer-trails-20261008-002413-047`:
179 checks, 75 compiled mutants, three source callsite guards and
shipped-game/Unity API compilation. Tests compile all four actual product
files and exercise the real host observer with engine stand-ins.
Every mutant must exit1 normally, complete all 179 checks and report its
targeted assertion. Ten input files, including integration sources, the
real-API stub and runner, are snapshotted and checked for drift.

Added coverage includes frame-end/cadence guards, actual registry identity,
pool reuse, owner disappearance, separate old-floor rejection after the
owner disappears, replaced/destroyed Unity objects, nonzero sequence wrap,
resource sharing, capacity recovery, end-once, source failure and old
coroutine isolation. No native trail controller is enabled by these tests.

`build/mine-flayer-trails-20261008-002253-127` failed the complete mutation
gate for `capture-world`: the retained owner's floor check masked removal
of the capture's own floor check. The fixture now removes the owner before
sampling the new floor, preserving the live-bullet case. The product checks were
not weakened. Earlier host-capture 176/73 evidence is superseded.

Historical standalone verification:

`build/mine-flayer-trails-20261007-235303-418`:
77 checks, 34 compiled mutants, shipped-game/Unity API compilation.
Every mutant completes all 77 checks, exits1, and reports the targeted
assertion, without an unhandled-exception shortcut. Tests compile all three
actual product files, not copied implementations.

Coverage includes exact bank and reference rejection, pre-Start state,
full transform, UV/color precision, every vertex and index at capacity,
empty and stopped-emission states, hidden-parent no-read behavior,
malformed/oversized geometry, atomic failure, buffer reuse over 100 topology
changes, pure-component admission, material ownership, and cleanup.
Input snapshots and hashes include the test runner; no source drift.

Earlier 74-check mutation runs retained in
`build/mine-flayer-trails-20261007-234936-716`,
`build/mine-flayer-trails-20261007-235017-934`, and
`build/mine-flayer-trails-20261007-235049-815` failed the complete-count gate.
A mutation initially broke baseline enrollment; another polluted later
cases with stopped emission; shared-material destruction polluted subsequent
failure tests. Mutations and fixture isolation were corrected without
weakening product assertions. The subsequent 74/31 pass is superseded by
the 77/34 evidence above.

Adjacent countdown/B6 identity checks:
`build/mine-flayer-countdown-20261007-235348-251`, 30 checks/13 mutants.

Adjacent beam checks: `build/mimic-beam-20261008-000505-499`, 315 wire
and 108 runtime checks, 53 complete compiled mutants, eight integration
guards and shipped-game/Unity API compilation. The former mutation gate
incorrectly accepted abnormal exits; the fixture and complete-count gate
were corrected, with the original failure evidence retained in
`docs/r87-client-stutter-20261007.md`. This does not extend trail coverage.

Adjacent projectile-template checks:
`build/projectile-template-20261008-002501-696`, 52 checks/five mutants.
Adjacent native-corpse capture:
`build/native-corpse-capture-20261008-002253-300`, 106 checks/24 mutants.
These are separate offline regressions, not native projectile-lifetime proof.
The adjacent frame-end smoke observer suite also passed:
`build/cannonbalrog-smoke-20261008-002501-474`, 300 checks/83 complete
mutants and real-API compilation. Final trail audit found zero incomplete
mutants and zero drift across all ten original/snapshot input pairs.

## Remaining Work

The host observer, wire/reassembly, world transport, client driver and
budgeted sender are integrated candidates, not a native-accepted fix.
Review, protocol revision, a post-revision full build and freeze are still required
before unified native verification.
Acceptance must cover normal gameplay, native tail lifetime, late spawn,
destruction and reconnect semantics.
The client must not enable the original CustomTrailRenderer or reconstruct
its history from received bullet positions.

Native timing, material/tilt output, paired continuous trail appearance,
packet-loss behavior, resource limits and measured performance remain
unverified. Managed buffer reuse is not native allocation or FPS evidence.
`build/r87-integrated-build-20261008-034526-716` completed BuildOnly including
both integrated senders and the scheduling correction: protocol112 product
`56B6E72532D0CFF84DF29D97F5DE774D3C2AB5BA21CE4C1500F15B76635AB14C`,
262 source inputs, zero source/formal-file drift and zero save-audit failures.
This supersedes the integration-only build at 025753, which predated the Mine
sender. The current DLL is not a reviewed or frozen protocol identity.
Formal files unchanged is not isolation evidence.
No protocol revision, freeze, deployment, new game run or goal closure occurred.
