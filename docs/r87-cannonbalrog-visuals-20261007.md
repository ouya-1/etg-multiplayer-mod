# Cannonbalrog Visual Candidates

## Protocol 113 Review

`build/cannonbalrog-smoke-20261008-051158-403` passed 610 checks, 254
complete compiled mutants, six callsite checks and real-API compilation.
All 27 source/snapshot pairs and eight API assemblies remained unchanged.
Positive fixtures now use the actual revision and explicitly reject the
previous revision; the sender mismatch test derives a different revision
instead of using a stale literal. No assertion or transport limit was relaxed.

The combined protocol-113 BuildOnly, preserved failed fixture attempts and
OMP review qualifications are in `docs/r88-protocol113-review-20261008.md`.
It includes the smoke diagnostics below but is not frozen, deployed or
native-tested. The three-peer high-entropy case still has zero complete
peers before expiry. Neither this compilation nor SDK acceptance resolves
native occupancy, smoke continuity, GPU appearance or performance.

## Native Evidence

The user observed missing Cannonbalrog eyes and entrance smoke during R87.
These remain native failures. Eye implementation tests do not cover smoke.

`build/powderskull-assets-20261007-224416-259/assets.json` and its source
manifest record read-only UnityPy inspection through
`tools/inspect_powderskull_visual_assets.py`. The exact actor GUID is
`5e0af7f7d9de4755a68d2fd3bbc15df4`, root path ID `-2378767490298003649`
in `CAB-42ab63df5f6567654c12f066d52a9200`.

The authored direct `left eye` and `right eye` sprites use
`Boss_Giant_Powderskull_Collection`, path ID `-2165198684594516859`,
with 170 definitions. Their persistent B6 map rejects missing, ambiguous,
nested, wrong-collection, root and outline candidates. Stable identities are
`$etgm-cannonbalrog/left-eye/` and `$etgm-cannonbalrog/right-eye/`;
native `ignoresTiltworldDepth` is preserved.

The exact AIAnimator pools are:

- `eyeflash`: `VFX_GiantPowderSkull_EyeFlash`, path ID
  `-6269371171006628`, orphaned after spawning.
- `shoot_vfx`: `VFX_GiantPowderSkull_EyeLoop`, path ID
  `3946996069110619991`, attached, authored height 0.05.

Both have one root plain sprite and no particles or child objects.
`AIAnimator.PlayVfx` requests native retained references and finalizes pose
before returning. The new read-only postfix samples those live instances;
the regular 20 Hz sample also catches effects spawned before enrollment.
It does not call PlayVfx, spawn native effects, or run client animation events.
`pound_vfx` is excluded.

## Implementation And Verification

`src/EtgMultiplayerCannonbalrogEyes.cs` resolves exact named pools and guards
host/session/readiness, actor identity, GUID, floor, death, companion,
tombstone and owner capacity. Actor replacement discards old references.
The existing pure-sprite charge channel now accepts
`CannonEyeFlash = 4` and `CannonEyeLoop = 5`, alongside Meduzi kind3.
The client resolves each exact resource, validates the complete frame
before drawing, and preserves world pose, frame, tint and native tilt.
Views remain independent of the frozen native actor hierarchy.

- `build/beholster-charge-20261007-225310-134`: 310 checks, 45 compiled
  mutants, 11 integration guards and shipped-game/Unity API compilation.
  Every mutant must exit1 normally, execute all 310 checks, and report its
  expected failing assertion. A previous Meduzi early-return fixture was
  corrected so a missing protocol kind cannot skip 34 later checks.
- `build/boss-statue-identity-20261007-225332-543`: 35 checks, 24 mutants
  and shipped-game/Unity API compilation for persistent child identity.
- `build/mine-flayer-countdown-20261007-223657-437`: 30 checks, 13 mutants,
  including Cannonbalrog eye tilt in the actual B6 sampling method.
- `build/boss-child-coverage-20261007-223657-628`: 14 checks, seven mutants.
- `build/enemy-laser-sights-20261007-225332-490`: 194 wire and 72 runtime
  checks, nine integration guards and 17 compiled mutants.
- `build/meduzi-crawl-20261007-224338-083`: 25 checks, six mutants.

These are offline tests, not native rendering or network acceptance.
The new accepted kinds require a protocol revision before the next reviewed
full build and freeze. Frozen R87 protocol112 does not contain these changes.
No product deployment, new native run or goal closure has occurred.

## Smoke Capture, Codec And Replay Candidate

`GiantPowderSkullIntroDoer.RunParticleSystems` varies emission and manually
simulates during the entrance, then clears/restores the native systems.
`PowderSkullParticleController.LateUpdate` rotates a child by facing octant
and adds actor movement times `VelocityFraction` to each live particle.
The class default is 0.7, but the authored main/trail values are
0.6000000238418579 and 0.20000000298023224, respectively. Room smoke has no
such controller. These values and the exact resource paths are recorded in
`build/powderskull-assets-20261007-224416-259/assets.json`.
Seed and elapsed time alone therefore cannot reproduce the host smoke.

The authored smoke, nested trail and room-smoke systems have respective
maximum particle counts 5000, 1000 and 5000. New
`src/EtgMultiplayerCannonbalrogSmokeResources.cs` resolves exactly those
three paths and controller references, rejects ambiguous/extra systems or
unrepresented components, and validates the supported world-space,
scalar-size/rotation, view-billboard representation. It does not instantiate
anything.

`src/EtgMultiplayerCannonbalrogSmokeSampler.cs` reads actual native world
particle positions, evaluated current size/color, rotation, lifetime and raw
uint seed, plus each system's full transform/visibility. It does not
reconstruct the controller movement, emit/simulate particles or change the
source. Two reusable complete snapshot sets publish only after all three
systems validate. Overflow, partial `GetParticles`, nonfinite values and
source loss reject the whole sample; hidden systems publish zero particles.
The borrowed snapshot lifetime is documented in the source.

`src/EtgMultiplayerCannonbalrogSmokeCodec.cs` now encodes the complete
three-system snapshot losslessly. Its internal `CSM1` body is not a network
packet or an admitted opcode. All float bits (including negative zero),
evaluated color and raw uint seeds are retained. The 16-byte container
declares codec, decoded length and stored length; a body has an 8-byte
owner/sequence/end prefix, three 40-byte system records and 36 bytes per
particle. Maximum body/container sizes are 396128/396144 bytes.
Deflate uses the shipped `CompressionMode` API, with raw fallback when
compression would not reduce size. No `CompressionLevel` API is assumed.

The decoder owns a bounded body buffer and two reusable complete frame
sets. It checks declared sizes before decompressing, rejects short/excess
output, and validates every system and particle before publishing. Bad
input leaves the previous published frame unchanged. This codec does not
provide authentication, sequence replay policy, freshness or reassembly;
the new wire/replay candidate below supplies the latter three, not authority.
Encoding still allocates the
compressed stream and returned blob; no native allocation or CPU gain is
claimed.

`tests/test_cannonbalrog_smoke.ps1` current evidence:
`build/cannonbalrog-smoke-20261008-034319-456` passed 589 checks and 239
compiled mutants, each completing the full baseline count, plus compilation
against shipped game/Unity assemblies. Coverage includes all 11000 particles
simultaneously, independent native controller displacements, current rather
than start size/color, zero and float-NaN-shaped raw seeds, double-buffer reuse,
atomic rejection, source preservation, actual sampler-to-codec roundtrip,
bit-exact randomized particles, raw fallback, malformed lengths/flags/floats,
truncation, excessive decompression and bounded decompression-bomb rejection.
The excess-output negatives begin with a valid decoded frame, so semantic
validation cannot mask a removed decompression-length guard.
Adjacent `build/beholster-charge-20261008-012932-465` passed 310 checks,
45 compiled mutants, 11 integration checks and real-API compilation.

Two synthetic Framework-runtime full-capacity examples produced 38866
(highly repetitive) and 379311 (randomized) encoded bytes, versus 396144 raw.
The latter saves only about 4.2%; compression is not a bandwidth solution by
itself. At 20 Hz it would require 7586220 bytes/second before envelope or
fragment overhead. The current 1164-byte inner-payload limit cannot carry
either blob directly. Native particle distributions, CPU/allocation cost,
live fragmentation cost and loss recovery remain acceptance gates for
the integrated live sender. Do not infer native bandwidth or visual
continuity from these synthetic compression numbers.

`src/EtgMultiplayerCannonbalrogSmokeVisual.cs` now implements the standalone
pure-particle view. It validates all three authored resources before any
cloning, instantiates beneath an inactive owned parent, removes the cloned
native controllers before activation, and removes the separately represented
trail subtree from the main clone. Exactly three particle systems remain.
Source resources, controller references and native particle arrays are not
modified. Material, layer, sorting and texture-sheet configuration stay
authored; no manual replacement UV curve is introduced.

The view disables emission, motion and size/color/rotation evaluation modules,
then replaces each complete particle set using the host's already evaluated
state. It preserves world position, full system pose, lifetime, rotation,
color and raw seed, including zero. A reusable 5000-particle upload array serves
all systems; no Play or Simulate call advances a client clock. Whole-frame
validation precedes writes. Wrong owner, zero/old/duplicate sequence and
post-end resurrection are rejected; sequence wrap, hide/resume, empty/shrinking
sets, disposal and failed construction/upload cleanup have actual-source tests.
The tests now include sampler -> codec -> visual, simultaneous full capacity,
source preservation, controller removal before activation, and no duplicate
trail. All 239 compiled mutants complete the full 589-check baseline.

`src/EtgMultiplayerCannonbalrogSmokeCapture.cs` now connects the read-only
sampler to one host-owned `WaitForEndOfFrame` coroutine, started from the
existing Update presentation path and cleared with enemies/world teardown.
The timing choice follows the native intro coroutine's manual simulation
and both particle-controller LateUpdates. Sampling is limited to once per
0.05 seconds and waits until frame end before its first read. This is an
implemented timing candidate; the engine fixture manually advances the
iterator and cannot prove native Unity scheduler ordering.

Only the current host session/floor, exact Cannonbalrog GUID and live,
non-companion, non-tombstoned authoritative actor are admitted. The observer
retains at most 32 owner slots including closed slots. Actor replacement,
world change, death, removal, session loss or invalid resource/sample ends
once and releases the sampler and actor references. Error logging is capped
at eight messages per world. Hidden systems remain empty snapshots, not
terminal captures. Clear invalidates the generation before stopping the
owned coroutine; an old continuation/finally cannot sample into, or erase
the handle of, a new world. Existing closed IDs cannot restart until clear.

The capture frame and its three snapshot references are reused. No encoding
or network send is connected, and the frame is borrowed only until the next
successful sample or termination. The tests exercise actual capture source,
frame-end deferral, cadence and invalid clocks, all admission/invalidation
conditions, floor changes with same-ID reenrollment, fake-null source loss,
bounded closed slots/errors, buffer reuse, sequence wrap, codec roundtrip
and stale coroutine continuations. Two source-integration checks cover the
Update/clear call sites; shipped-assembly compilation covers the actual
coroutine API. The final result has zero incomplete mutants and zero drift
across all 24 source/script snapshots and eight referenced API assemblies.

The first capture-suite attempt,
`build/cannonbalrog-smoke-20261007-233440-036`, had a passing 294-check
baseline but stopped at the `capture-end-once` mutation. Its unchanged-frame
assertion did not detect retry attempts that threw after references had
already been released. The assertion now also requires no new capture errors,
so that unnecessary resampling is caught. This failed attempt remains
preserved and is not counted as a passing suite.

The first view-suite attempt, `build/cannonbalrog-smoke-20261007-232152-228`,
did not complete: the new engine fixture marked an object destroyed before
using its fake-null comparison to decide whether to unlink children. This
skipped unlinking and looped. Only the path-verified owned baseline process
was stopped. Fixture cleanup now uses CLR reference-null checks; that failed
artifact remains and is not counted as passing.

## Bounded Wire And Reassembly Candidate

`src/EtgMultiplayerCannonbalrogSmokeWire.cs` prepares one immutable encoded
frame, then exposes individual datagrams to the standalone budgeted sender.
The candidate `0xBD` is registered with world dispatch and replaceable State
transport policy. Its 56-byte header carries owner, nonzero sequence, end flag, canonical
length/chunk metadata and a SHA-256 digest of the complete codec blob.
Each fragment carries at most 1108 body bytes within the existing 1164-byte
inner-payload limit. The maximum raw frame needs 358 fragments and 416192
inner bytes. The digest detects corruption or mixed bodies; it is not sender
authentication, and host/session/floor admission remains required.

`src/EtgMultiplayerCannonbalrogSmokeReplay.cs` validates framing before
allocation, supports out-of-order fragments, and publishes only a complete,
digest-checked, semantically validated body with matching owner/sequence/end.
Published particle arrays are owned independently of the codec's reusable
decode buffers. At most 32 owners, including closed owners, and eight pending
frames are tracked. The 8 MiB buffer budget charges the fixed decoder storage,
pending encoded blobs and published decoded arrays; worst decoded storage is
reserved before publication allocation. This is explicit buffer accounting,
not a measurement of the entire CLR/native heap. A capacity test retained 18
maximum decoded frames at 8326368 charged bytes and rejected further frames.

Incomplete frames expire after a fixed 0.25 seconds; visible frames expire
after 0.35 seconds from complete reception. Duplicate/old/expired sequences
cannot renew freshness or restart assembly. New incomplete or invalid frames
leave the prior publication intact until its own deadline. Sequence wrap,
monotonic clocks, retirement before reception, terminal cleanup and Clear are
covered. Valid terminal frames bypass occupied pending slots without creating
another pending allocation; compressed and raw terminal bodies are supported.

The suite includes all 358 raw fragments, reverse order, corrupt digest/body,
cross-header identities, conflicting metadata, lost/duplicate/superseded
fragments, before-allocation limits, decoder-buffer independence and actual
sampler -> wire -> replay -> view. All 232 mutants exit normally with code 1,
the full 583 checks, and their targeted failure; none emit an unexpected
exception. Six source-integration guards cover capture/sender/receiver Update and
clear, dispatch, shape validation, world classification and transport policy;
these are not actual socket or authority-admission execution. Independent input and result audits found zero
drift and zero incomplete mutants.

Earlier attempts are retained rather than counted as complete: the first
wire fixture used the wrong visual constructor; the next baseline exposed
an overly strict minimum length for compressed terminal bodies, now corrected.
`build/cannonbalrog-smoke-20261008-012827-986` stopped at the monotonic-clock
mutant because preceding invalid-clock input masked the targeted assertion
through duplicate sequence rejection. Each clock case now has independent
state. `build/cannonbalrog-smoke-20261008-013057-431` stopped at a mutant using
`Vector3.zero`, absent from the engine stand-in; it now uses the equivalent
default constructor. No product assertion was relaxed.

## Client World Receiver Candidate

`src/EtgMultiplayerCannonbalrogSmokeTransport.cs` connects complete snapshots
to the pure-particle view. The existing world envelope validates authority,
session and floor before dispatch; its source was reviewed, but the new
engine fixture does not execute a real authenticated network connection.
The first valid fragment binds the current dungeon reference and floor,
before reassembly. At most 32 identities, including closed identities, are
retained. Late enemy descriptors and templates can arrive before a fresh
complete frame expires. Display requires the authoritative `EnemyState.net`
position to resolve to the player's current room, not the replica's unreliable
`ParentRoom`. The first eligible display attempt binds the exact actor and room.

Temporary staleness or readiness loss disposes the view without erasing
sequence history; only a newer complete frame can renew stale visuals.
End, tombstone, actor replacement/removal, wrong GUID/floor, room exit,
world replacement or loading permanently closes that identity until clear.
Close releases actor, room, dungeon and view references. Session/role loss
clears all state. Invalid or backwards clocks do not mutate the receiver.
Errors close the affected stream and log at most eight times per world.
No native controller, client combat AI, damage or reward code is enabled.

The receiver-stage tests covered partial/reverse frames, duplicates, single
upload, stale/newer replay, delayed descriptors/templates, pre-allocation
admission, world/actor/room changes, early end, clocks, capacity, failures and
owned-clone cleanup. That stage's 38 added receiver mutants all finished normally
with the complete 534-check count at
`build/cannonbalrog-smoke-20261008-022124-983`. The preceding attempt at
`build/cannonbalrog-smoke-20261008-021921-254` stopped because its
`client-tick-life` mutant caused a fixture null dereference. The mutant was
narrowed to preserve the null guard while still bypassing the intended
loading/lifetime cleanup; no product assertion was relaxed.

Adjacent `build/mine-flayer-trails-20261008-021921-304` passed 345 checks,
151 complete mutants and 11 source-integration guards with real-API
compilation. `tests/test_opcode_reachability.ps1 -SelfTest` passed with
167 declarations, 145 reachable values and 144 classified non-envelope
rows. Its explicit audited Event-to-State delta now includes `0xBD`.

The host sender is now connected as described below, but the high-entropy
bandwidth failure remains unresolved. No full build, protocol bump, freeze,
deployment, native scheduler/UV verification or visual acceptance occurred.

## Standalone Sender Candidate

`src/EtgMultiplayerCannonbalrogSmokeSender.cs` adds a single-threaded sender
state machine using the real `PeerHandle` and `SendResult` contracts.
Originally standalone, it is now called by the host integration below.
One owned encoded blob is shared across up to
three peers; each peer keeps its own pinned frame and fragment cursor while
new samples replace only the latest waiting frame. Only `Sent` advances that
cursor. `WouldBlock` and `NotConnected` retain the same datagram and stop
attempts for that peer until the next pump. Other results abort the flight.
No adapter receipt is treated as remote delivery.

The queue retains at most 32 owner identities and has an 8 MiB charged-buffer
budget covering codec storage, conservative metadata, unique retained blobs
and cached datagrams. This does not bound DeflateStream scratch allocation
or the entire managed/native heap. Each pump accepts an inner-byte budget and
attempts at most 32 datagrams, including failed attempts. World-envelope
overhead and CPU/work-governor admission remain the caller's responsibility.
Frames expire 0.20 seconds after capture when supplied with a capture timestamp,
or after enqueue through the original two-argument API, never after a retry.
Peer removal releases its pending packet and frame; new incarnations start
at fragment zero. Terminal frames preempt pinned frames and close that
identity until Clear. Invalid/backward clocks, sequence wrap, exceptions,
revision changes and callback reentrancy are covered.

Actual-source tests cover old-frame ownership while sampler data changes,
backpressure without a busy loop, fairness, memory saturation, pinned/latest
accounting, cached-packet release, and delivery to the existing reassembler.
An intentionally lost fragment still produces adapter acceptance but no
publication; a subsequent complete frame recovers. This is synthetic loss
coverage, not real UDP/Steam delivery evidence.

A high-entropy 11000-particle fixture needs 342 fragments per peer. At
simulated 60 Hz with three peers and a shared 32-datagram pump limit, only
384 datagrams are accepted before all three flights expire; zero peers
complete. This explicit capacity failure is preserved in the baseline log.
The sender does not solve bandwidth sufficiency or native continuity.
The connected candidate retains this failure and does not claim that its
budget can deliver full-capacity smoke.

The standalone-sender stage added 33 mutants to the previous 128, with all 161
completing all 443 checks and failing their named assertion. The current
receiver-integrated suite above supersedes that count. Independent
result/source/API audits found zero incomplete mutants and zero drift.
Adjacent eye/charge evidence is
`build/beholster-charge-20261008-015943-717`: 310 checks, 45 mutants and
shipped-assembly compilation.

Earlier sender attempts remain recorded, not counted as passes. The first
baseline (`build/cannonbalrog-smoke-20261008-015007-250`) used an insufficient
fixed 40-send fixture loop; it now derives the actual two-frame fragment
count. Subsequent mutation gates exposed an incorrect expected failure
label for reference counting, a peer-replacement case whose old cursor was
still zero, and missing independent cached-packet removal coverage. The
last failed gate (`build/cannonbalrog-smoke-20261008-015755-247`) caught the
infinity-clock mutation but its localized infinity label did not match the
runner; case labels are now numeric and locale independent. No assertion
or product guard was weakened.

## Host Work-Budget Integration Candidate

`src/EtgMultiplayerCannonbalrogSmokeHost.cs` connects the existing host observer
and sender to `TrySendWorldPacketToPeer`, using its actual per-peer receipt.
Each Update queues a fresh, owned encoding before the next frame-end sample
can reuse borrowed arrays. Captures retain their original sample timestamp;
delayed encoding cannot renew the 0.20-second deadline. Successful queueing
records the sequence once. At most one pump runs per governor frame.
Assigned slots 1 through 3 with unexpired peer state are eligible.

The integration binds dungeon reference, host floor, epoch and wire-session
identity. Scope changes clear both captures and sender before any new envelope
can wrap old data. Invalid host/session/loading state clears bound state.
Encoding and each datagram separately reserve and settle work through the
actual `FrameWorkGovernor`; denied work is deferred. Time inputs use
milliseconds, matching the governor. An enclosing mesh phase measures the
whole operation, including exceptions. These admission and measurement paths
do not preempt an expensive individual encode or prove bounded native CPU time.

Actual-source tests execute capture -> sender -> synthetic adapter -> receiver
-> pure view, with the real governor and shipped transport contracts. They
cover receipts, backpressure, expired captures, invalid queue retry, peer
eligibility, same-open-frame pump suppression, scope changes, cleanup,
budget deferral/resumption, open outer-phase cost and exception settlement.
The adapter is a fixture, not an authenticated socket or native scheduler.
The earlier 583-check/232-mutant run also passed all six integration guards and
shipped-assembly compilation. Independent audits verified 27 source/snapshot
pairs and eight API assemblies with zero drift and zero incomplete mutants.
Adjacent `build/mine-flayer-trails-20261008-024244-188` passed 345 checks,
151 complete mutants, 11 integration guards and real-API compilation.

Failed attempts remain evidence, not passes. The 578-check baseline at
`build/cannonbalrog-smoke-20261008-023637-563` exposed seconds passed to the
millisecond governor; the product conversion was corrected. The next run
stopped at a clock mutant masked by the new captured-time guard, now mutated
together. `build/cannonbalrog-smoke-20261008-024142-481` exposed a fixture
expectation above the governor's 0.05 ms bulk-share cap; it now checks the exact
EWMA contract. `build/cannonbalrog-smoke-20261008-024243-733` exposed a
same-frame test that had already closed its frame; both calls now occur in
one open frame. No product assertion or workload cap was relaxed.

Encoding and publication still allocate;
neither native CPU/GC improvement nor bandwidth sufficiency is established.
At 20 Hz the maximum raw fragmented frame would require 8323840 inner bytes
per second, before world/transport overhead. This is a synthetic bound, not
an observed native particle workload or a bandwidth solution.
The fixture proves API writes and configuration preservation, not how the
native paused ParticleSystem renderer evaluates UVs after SetParticles.
Native capture timing verification, bandwidth sufficiency, actual network
authority/world lifecycle,
authored UV-over-lifetime evaluation and native
GPU equivalence remain open.
The 0xBD lane is registered. An integration-only full build is recorded below;
protocol bump, review/freeze and native acceptance are still outstanding.
The eye channel does not implement smoke.
Same-entity, near-time paired native sequences must still verify the full
entrance smoke and both persistent/transient eye effects.

## Send-Service Ordering

The host now queues end frames first, services pending datagrams, then
encodes replacement snapshots. It still pumps at most once per governor frame.
`HasPending` distinguishes unsent latest sequences and active flights from
already delivered retained blobs, and excludes absent peers. This fixes
encode-first budget starvation without increasing limits or changing visuals.
Terminal frames cancel older particles before service.

The earlier 589-check/239-mutant run covers a stepped-clock sustained-load
regression with the actual governor: 12 frames at 0.06-second intervals, with
0.00006 seconds added per clock read. At least five small complete frames
arrive; restoring encode-first ordering fails the sustained-send assertion.
Seven new mutants cover this order, terminal preemption, one-pump behavior
and pending-work classification. All 239 exit1, finish all 589 checks and
report their expected failure; 27 input pairs and eight API assemblies have
zero drift. This synthetic timing model does not establish native CPU or
high-capacity throughput. The 342-fragment/peer three-peer case still expires
all three flights with zero complete peers.

`build/r87-integrated-build-20261008-034526-716` compiled all 262 source files
with these changes. Product SHA256 is
`56B6E72532D0CFF84DF29D97F5DE774D3C2AB5BA21CE4C1500F15B76635AB14C`,
protocol112, not reviewed/frozen. Source and five formal-file hashes had zero
drift; the formal save-tree audit had no failures. There was no deployment
or native launch. Unchanged formal files do not establish isolation.

## Sample And Delivery Diagnostics

The current candidate adds bounded diagnostics without changing sample
cadence, particle fidelity, wire format or work/datagram limits. Successful
captures retain per-owner sample counts and main/trail/room peak counts.
These are exported visible counts: the sampler represents hidden systems
with zero particles. They are not a census of all native internal particles.
No additional GetParticles call is made for logging.

Every ten seconds the host logs one aggregate and at most eight owners:
owned encoded frames/bytes and peak size/chunks, SDK-accepted packets/inner
bytes, wholly SDK-accepted flights, expired/aborted flights and retained
bytes. Adapter-completed flights are not acknowledgments from the receiver.
The client separately logs complete reassemblies (including terminal frames),
successful view applications, live views and errors. Duplicate fragments
cannot increment completion/application counts. Applied state and live
renderers do not establish visible pixels or native UV correctness.
Clear resets counters and diagnostic clocks; logging exceptions are contained.

`build/cannonbalrog-smoke-20261008-045322-356` passed 609 checks,
254 complete compiled mutants, six integration guards and real-API
compilation. Independent review verified all mutants exit1 normally with
609 checks and an expected failure, plus 27 source/snapshot pairs and eight
API hashes with zero drift. Fifteen added mutants cover metric accounting,
counter reset, sample independence, ten-second/eight-owner bounds, duplicate
handling and log failure containment. The dropped-fragment fixture explicitly
shows an adapter-completed flight without a complete receiver frame.
`build/work-governor-clocks-20261008-045824-613` also passed 203 checks.
These are offline results, not measured native workload or performance.

The authored capacities (5000/1000/5000) are not observed occupancy.
The asset report records main emission at 200/s with 2-3 second lifetime
and trail emission at 50/s with 0.75-2 second lifetime. Authored room emission
is disabled, but `decompiled/GiantPowderSkullMergoBehavior.cs`
`UpdateRoomParticles()` manually emits `RoundToInt(200f * m_deltaTime)`
in early fading and `RoundToInt(840f * m_deltaTime)` in later active states.
It enables the room renderer for firing and disables it at attack completion.
Thus disabled authored emission does not mean no room smoke, and static
rates/lifetimes do not prove a native upper bound. Native controller movement
also modifies individual particle positions, so seed/age-only replay is not
an equivalent substitute.

The full-capacity three-peer failure remains unchanged: 342 fragments per
peer, 384 total SDK acceptances, zero complete peers and three expired flights.
Native sampled peaks, encoded sizes and receiver completion must be measured
together before claiming throughput sufficiency. The integration BuildOnly
`368BA0B4E3B2CB30941B6F134A6852EB9AE9159321EEADC64F8648C8261AEC85`
predates these diagnostic changes. No new full build, protocol bump, freeze,
deployment, native run or acceptance is claimed.
