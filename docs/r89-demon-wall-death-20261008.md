# R89 Wallmonger Death Candidate

R89 remains a native FAIL. Host observation, wire/replay, authored resources and
the pure view now have a connected client terminal/receiver lifecycle.
The host still does not send these frames. This is not native visual acceptance.
All 83 statuses remain unchanged.

## Failure And Authority Boundary

`build/real-play-20261008-065232-350/B/player.log:24024` records the
`DemonWallDeathController` death-show failure for
`f3b04a067a65492f8b279130323b41f0`, token `-719738`. The inner
`System.NullReferenceException: Object reference not set to an instance of an object`
is in `OnBossDeath`. The stack does not distinguish missing hitbox, dungeon data
or `ParentRoom`; no specific missing reference is established.

`decompiled/DemonWallDeathController.cs:27` is not a pure animation entry:
it changes occupied floor cells and the reward pedestal location. Its coroutine
plays the eye, body and oil phases, changes body height, completes native death,
toggles colliders, registers ghost exceptions and destroys AIActor, HealthHaver
and BehaviorSpeculator. The body GameObject intentionally survives. Supplying
missing references and rerunning this controller on the client would also run
those authority operations.

The generic invocation in `src/EtgMultiplayerBossDeath.cs` is unchanged for other
bosses. The new exact-Wall branch in `HandleEnemyRemove` bypasses it, including
visual-admission failures. Client replica collisions and renderers are disabled
before its GameObject is destroyed; no native controller is enabled and no
occupied cells, rewards, damage or native death-completion state is written.

## Resource Evidence

Read-only `tools/inspect_demon_wall_death_assets.py` produced
`build/demon-wall-assets-20261008-081826-000/assets.json`.
All four input bundle hashes still match. No images were viewed or assets edited.

The exact actor root is `2797814027040106278` in
`CAB-42ab63df5f6567654c12f066d52a9200`. Its six tk2d sprites share
`Boss_Demonwall_Collection`, path ID `-4951834699163247258`, and authored
material `384247557009499660`.

| Part | Authored Reference | Animation |
| --- | --- | --- |
| Body | Actor root sprite | `die`, 6 frames at 10 fps; `oil` event |
| Death eyes | `deathEyes`, GO `-8788345915695354114` | `die_eye`, 5 frames at 8 fps |
| Death oil | `deathOil`, GO `7732204386546915499` | `die_oil`, 12 frames at 8 fps |
| Eyes | Direct `eyes`, GO `7700941649989814081` | `eye_glow`, 2 frames at 6 fps |
| Mouth | Direct `mouth`, GO `-6199480941562906640` | `mouth_glow`, 2 frames at 6 fps |
| Spew | Direct `spew`, GO `7827500638303287512` | `oil_spew`, 12 frames at 8 fps |

The auxiliary eyes, mouth and spew are retained rather than assumed absent at
the death boundary. The spew also has a native SpriteAnimatorKiller. No particle
systems occur in this inspected tree. These asset facts do not prove runtime
renderer coverage, material equivalence or timing.

## Sampler And Verification

`src/EtgMultiplayerDemonWallDeathSampler.cs` resolves the exact GUID, root body,
serialized death references and direct auxiliary children. It requires one
shared collection, ordinary tk2d sprites, valid renderers/materials and no
unrepresented renderer; native outline sprites remain a separate concern.
It keeps sprite references independently of AIActor so component-only native
retirement does not end the body observation.

Each successful sample atomically publishes all six parts: current sprite ID,
process-local collection/material references, full world position and rotation,
transform and sprite scales, HDR color, flips, height, perpendicular flag,
layer/sorting and visibility. Inactive, destroyed-child and destroyed-root
states are distinct. Finite monotonic sample time and pose validation preserve
the preceding complete frame on rejection. Two frame buffers are reused.

`tests/test_demon_wall_death.ps1`:
`build/demon-wall-death-20261008-082701-830` passed 93 checks and 29 complete
compiled mutants, plus compilation against seven shipped game assemblies.
Every mutant exited normally with code 1, all 93 checks and its expected
failure. Independent audit found zero incomplete mutants and no drift in
three source/script snapshots or seven API inputs. Adjacent
`tests/test_boss_death_diagnostics.ps1` passed its existing 9 checks.

The fixture models Unity destroyed-object equality; the first baseline exposed
an error in its recursive GameObject destruction, which was corrected without
changing product behavior. Later failed mutation attempts exposed redundant
resource guards and clock-case contamination after accepting infinity. The
body-reference case now isolates that guard, the duplicate-child mutation
removes both relevant guards, and invalid-clock cases use independent samplers.
No partial or abnormal mutation run counts as passing.

## Remaining Work

The sampler is now called by the host capture described below. Its local
resource references are not network identities. The codec/replay, authored
material resolver and view now have a world-registered client receiver and
retained-corpse lifecycle. The live host sender/material mapping and measured
loss recovery remain to be implemented and verified.
Native capture timing, renderer coverage and rendered equivalence are unverified.

## Host Capture Continuation

`src/EtgMultiplayerDemonWallDeathCapture.cs` observes the exact
`DemonWallDeathController.OnBossDeath` entry with a void Harmony prefix.
The finalizer returns the original native exception unchanged. Neither calls
the native death method nor writes gameplay state. Host role, readiness,
session, floor, exact GUID, non-companion ownership, ushort ID and authoritative
EnemyState reference are checked before enrollment. Failed and closed identities
remain reserved within the 32-owner world bound; errors are logged at most eight
times per scope.

One coroutine waits for `WaitForEndOfFrame` and samples at 0.05-second intervals,
using finite monotonic time and nonzero wrapping sequence numbers. It retains
the corpse after native AIActor, controller and EnemyState removal, with no
artificial lifetime cutoff. A different live AIActor closes the old capture even
when it reuses the same GameObject. Root destruction or sample failure ends once
and releases root, actor identity and sampler references. Dungeon, floor, epoch,
session, loading and role changes clear the scope. A replaced coroutine cannot
sample into or clear a newer generation. Idle invalid-role ticks allocate no new
generation; a destroyed idle dungeon still releases its managed reference.

The actual plugin installs the hook, ticks the capture and clears it with the
existing enemy/world teardown. No wire or client view has been connected to this
capture.

`build/demon-wall-death-20261008-084524-142` passed 158 checks / 68 complete
compiled mutants, three source callsite checks and compilation against eight
shipped game/Harmony assemblies. Independent audit verified all 68 normal
exit-code-1 mutations completed all 158 checks with their expected failure,
seven source/script snapshot pairs and eight API hashes had no drift.
Adjacent Bashellisk capture passed 16 checks; death diagnostics passed nine.

The first 158-check mutation run at
`build/demon-wall-death-20261008-084330-443` failed because the old coroutine's
cadence guard masked the removed post-yield generation check. The fixture now
advances that coroutine to an eligible sampling time and asserts that it cannot
publish into the new generation. No product guard or assertion was weakened.
The initial 156-check / 29-mutant run predates the actor-identity correction and
capture mutations.

These fixtures manually advance a modeled coroutine and invoke hook methods;
they do not run Unity's scheduler, real Harmony interception, the native death
coroutine, networking or rendered animation. Source callsite checks and real-API
compilation do not substitute for those runtime gates.

## Wire And Replay Continuation

`src/EtgMultiplayerDemonWallDeathWire.cs` defines opcode `0xBE`, initially
unregistered at this wire-only stage; the later client continuation registers it.
A complete six-part frame
is one 568-byte payload: 16-byte header plus six 92-byte records. Root termination
uses 16 bytes. It fits the existing world-envelope inner-payload limit without
fragment assembly. Enemy IDs retain ushort range including zero; nonzero uint
sequence numbers wrap. The exact collection and part order are implied by this
lane, while each present part carries a nonzero opaque material key.

`Capture` copies a borrowed sampler frame through a supplied material-key
resolver; unknown keys reject, and process-local material/collection references
are never serialized. At this wire-only stage the authored resolver was absent;
the following continuation implements it separately.
Nonzero keys alone are not proof of a valid native material. Fixed part order,
hidden versus absent state, full sprite/sorting identities, position/quaternion,
both scales, HDR color, height, flips and perpendicular state are preserved.
All floats retain their bits, including signed zero and subnormal values.
No position, color or geometry quantization was introduced.

Packet validation checks exact lengths/counts, reserved bits, canonical absent
records, identity fields and every finite float before decoding allocations.
`src/EtgMultiplayerDemonWallDeathReplay.cs` bounds identities to 32 per clear,
rejects duplicates/older/half-range sequences before decoded allocation, and
publishes only complete frames. A 0.35-second stale frame releases its data but
keeps ordering; a newer frame may resume. Duplicates cannot renew freshness.
Visual end or explicit owner retirement closes until clear. Actor death itself
is deliberately not a replay retirement, because the native corpse persists.
The future caller must authenticate world/source and bind owner lifecycle.

`build/demon-wall-death-20261008-090001-364` passed 241 checks / 118 complete
compiled mutants, three existing capture callsite checks and eight-assembly
API compilation. Independent audit verified 12 source/script snapshot pairs
and eight API hashes without drift, and all 118 normal exit-code-1 mutations
completed all 241 checks with failures. The runner also requires each targeted
failure and rejects unexpected exceptions. The earlier 237-check / 68-mutant
run predates the 50 new wire/replay mutations and expanded capture-copy cases.
Adjacent Bashellisk capture passed 16 checks; death diagnostics passed nine.

These tests include actual sampler-to-wire copying, exact per-field byte offsets,
all truncations, all 108 floating-point fields with NaN and both infinities,
loss/stale/newer recovery, sequence wrap, capacity, end/early retirement, invalid
clocks and packet-buffer ownership. They do not prove native scheduling,
rendering, actual network delivery, authored material equivalence or client
corpse ownership. The existing generic client native-death call is unchanged.

No full product build, protocol revision change, reviewed-hash promotion, freeze,
deployment or game launch was performed. Formal plugin hash remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`;
unchanged formal files are not isolation proof. R89's 13 room egresses do not
close this presentation failure. The full ordinary/hidden/NPC/performance/
network objective and all other Boss feedback remain open.

## Material And Pure View Continuation

The extended read-only asset inspection is
`build/demon-wall-material-assets-20261008-091213-748/assets.json`.
Its collection has 62 definitions and two serialized material slots:
`384247557009499660` and `8529522876334259058`, with `needMaterialInstance=0`.
All definitions use Physics3D, with None or Box collider metadata. Native
`tk2dBaseSprite` only creates a new collider for a Physics2D definition; Box
metadata alone is not a newly created physics component.

`src/EtgMultiplayerDemonWallDeathResources.cs` admits the exact six-node
template and derives keys from serialized slot order, not process-local IDs or
material names. Only exact authored or initialized instance references map to a
key. Foreign collections, unknown material clones, ambiguous tables, unsafe
definitions and subsequent table/reference drift reject. These retained asset
references can outlive the native AIActor component. Runtime override materials
outside that table are not assumed equivalent.

`src/EtgMultiplayerDemonWallDeathVisual.cs` resolves all six records before
allocating or changing the view. It creates fresh tk2dSprite objects and owned
material copies, without native controllers, animators or physics components.
Complex material override prevents SetSprite from substituting a shared material.
It applies both scales, quaternion, HDR color, flips, height, layer/sorting and
visibility. World Z is restored exactly after the native depth helper because
adding and subtracting height can lose float precision. No client animation,
death completion, collision or reward logic is run.

Unchanged material keys reuse owned materials; hidden parts retain objects,
absent parts destroy them. End, disposal and upload/resource exceptions release
owned objects and materials. Component-only sprite destruction also releases its
retained GameObject before replacement; missing renderers terminate cleanly.
Invalid or old frames cannot replace a valid view, and disposed views cannot
resume.

`build/demon-wall-death-20261008-092237-417` passed 333 checks / 155 complete
compiled mutants, three existing capture callsite checks and compilation against
eight shipped assemblies. Independent audit verified 15 source/script snapshot
pairs and eight API hashes without drift; all 155 mutations exited normally
with code 1, all 333 checks and failures. The runner additionally requires each
targeted failure and no unexpected exception. Adjacent death diagnostics passed
nine checks.

The first view compile failed on a C#5 lambda/local-name collision. The
333-check run at `build/demon-wall-death-20261008-091903-406` exposed a fixture
that reused a deliberately unsupported instance material and then crashed in
later display checks; those fixtures are now independent. The subsequent
`build/demon-wall-death-20261008-092051-370` rejected an ineffective precision
mutant that accidentally retained the exact-Z restoration. The final mutant
explicitly restores lossy add/subtract arithmetic and fails the exact-pose
assertion. These earlier attempts are not complete mutation passes.

Actual sampler/resolver/wire/view code runs in the fixture, but Unity GPU
rendering, shader equivalence, scheduler timing and native retained-corpse
lifecycle remain unverified. At that standalone-view stage opcode 0xBE,
client ownership and generic native-death replacement were still unconnected.
The continuation below adds those client paths. No full build, protocol bump,
freeze, deployment or native run was performed in that continuation.

## Client Terminal And Receiver

`src/EtgMultiplayerDemonWallDeathTransport.cs` binds a 32-owner scope to the
Dungeon reference, floor, epoch and wire session. The existing world envelope
checks source/session/floor before dispatch. Opcode 0xBE is registered as
audited State / UnreliableNoDelay, with shape validation and update/clear calls.
This source-path review is not an actual network authorization test.

Only a gameplay terminal authorizes display. Earlier frames can wait without
hiding or retiring an alive replica. `TryRetainDemonWallDeath` resolves the room
from authoritative EnemyState coordinates, not the replica's ParentRoom, and
binds the exact actor identity. It consumes the exact Wall even when scope,
room, capacity or resource admission fails, preventing a fallback to native
occupancy/reward/death logic. Other bosses and host-side terminals are untouched.
The existing removal path discards Wall child replicas and bypasses the generic
death coroutine and generic corpse watchdog.

The old replica's rigidbody velocity, collision flags and enabled state are
cleared synchronously, renderers are disabled, then its GameObject is destroyed.
The view consists only of the separately owned sprites/materials described
above. It survives removal of the gameplay actor/EnemyState and has no arbitrary
corpse-duration cutoff. Every displayed state must still have a fresh complete
frame. Duplicates do not renew the 0.35-second lease; stale/readiness loss disposes
the view while retaining ordering and terminal provenance. A newer frame can
resume. Late descriptors or resource templates can be used while a frame is
fresh. End, room exit, live actor replacement and world/session changes release
ownership; a closed identity cannot resume before clear. Upload/resource errors
close the stream and log at most eight times per scope.

`build/demon-wall-death-20261008-094530-063` passed 399 checks / 193 complete
compiled mutants, nine source integration checks and eight-assembly API
compilation. Independent audit verified all 19 source/script snapshot pairs
and eight API hashes without drift, and every mutant completed all 399 checks
with normal exit code 1 and failures. The runner also requires the targeted
failure and rejects unexpected exceptions. The earlier 394-check / 155-mutant
run passed before the additional edge cases and 38 receiver mutations.

Tests execute the actual receiver, terminal helper, replay and view with engine
stand-ins, including both message orders, no pre-terminal display, late inputs,
same-frame collision disposal, missing/invalid scope and room, actor replacement,
stale/newer recovery, invalid clocks, capacity, errors and cleanup.
The full `HandleEnemyRemove` call chain is source-checked, not executed by this
fixture. Real API compilation does not execute Unity destruction, networking,
native scheduling or GPU rendering.

Adjacent boss-child retirement passed 446 checks and its 10 mutation gates;
presentation lifetime passed 59 checks and death diagnostics passed nine.
Opcode reachability/self-tests passed with 146 reachable values and 145 audited
policy rows; the envelope is the only unclassified value.
No full build, protocol bump, reviewed-hash promotion, freeze, deployment or
native run followed that client-only stage. Its host-send gap is addressed by
the candidate below, not by the earlier client tests. R89's failure and all
broader goal requirements remain open.

## Host Send And Work Budget

`src/EtgMultiplayerDemonWallDeathHost.cs` now connects the existing native
capture to `TrySendWorldPacketToPeer`. It uses the actual frame work governor,
with separate Bulk reservations and measured settlement for encoding and each
send. Times are in milliseconds; an enclosing Mesh phase also records the
whole operation. This accounting does not preempt an expensive operation or
prove a native CPU bound.

The capture resolves its fixed material slots at death entry, while the actor's
authored references still exist. After frame-end sampling, the Update driver
owns one complete 568-byte packet per capture (16 bytes for end), with independent
receipt sequences for up to three assigned, non-timed-out peers. Only an actual
`Sent` result advances a peer; `WouldBlock` and `NotConnected` retain the packet.
`Sent` is an SDK receipt, not delivery or rendered-pixel proof. New complete
states can replace an unsent old packet without partial-frame mixing.

The original sample time controls a 0.20-second send deadline. Encoding and
retries do not renew it. A terminal uses its actual termination time, releases
the sampler/material resolver, and can replace an unsent live packet. The
driver runs once per governor frame, attempts at most 32 datagrams, and rotates
across the bounded 32 captures and three peers. Dungeon, floor, epoch and wire
session changes clear capture and send state together. Errors log at most eight
times per scope. The native corpse continues to be sampled independently of
AIActor removal; no artificial corpse-duration limit is introduced.

`build/demon-wall-death-20261008-100806-729` passed 461 checks / 220 complete
compiled mutants, nine source integration checks and eight-assembly API
compilation. Independent audit verified all 23 source/script snapshot pairs and
eight API inputs without drift; every mutant exited normally with code 1,
all 461 checks and failures. The runner additionally requires its targeted
failure and rejects unexpected exceptions.

New cases exercise actual capture, material resolution, host driver, wire,
receiver and pure view, using a substituted world-send adapter and the actual
work governor. They cover receipts/backpressure, peer replacement, original
deadlines, terminal timing, scope invalidation, once-per-frame work, measured
budget deferral, 96 peer/owner destinations, bounded errors and cleanup.
Adjacent work-governor clock tests passed 215 checks and death diagnostics
passed nine.

Earlier attempts are not complete passes: the first hard-limit fixture wrongly
disabled the governor, whose disabled reservation API rejects work; the next
mutation run exposed a null dereference in the new fixture after a deliberate
native-removal mutation. Guards now allow all assertions to finish. The
`100521-234` run rejected the final clear mutation because its expected label
was wrong, despite the cleanup assertion failing. The label was corrected;
the normal-exit, full-check-count and failure requirements were retained.

No full product build, protocol bump, reviewed-hash promotion, freeze,
deployment or native run followed that initial host stage. The real world envelope,
Harmony interception, Unity scheduler, native destruction, GPU/shader
equivalence and delivery under real network conditions still need matching
acceptance evidence. Offline host-to-view coverage does not close R89.

## Cached Send Priority

The initial host driver could starve sends by encoding the latest sample before
serving an already owned packet. A matched counterexample uses 12 fresh samples
at 0.06-second intervals, a 0.00006-second clock-read cost and the actual work
governor. The unmodified driver failed
`host sustained captures cannot starve queued sends` in
`build/demon-wall-death-20261008-102041-337` (462 checks, one failure).
This is an offline scheduling counterexample, not attribution of native stutter.

The driver now serves cached packets before encoding newer samples. Each owned
packet retains its original sample time; a new borrowed sample cannot renew the
cached packet's 0.20-second deadline. A receipt consumes the encoded sequence,
not the newer capture sequence. Per-peer attempt tracking prevents a second
attempt of the same packet within that update. A terminal still cancels an
unsent live packet. The existing 32-attempt limit, three-peer bound, once-per-frame
guard, work reservations and native sample fidelity are unchanged.

`build/demon-wall-death-20261008-102213-825` passed 467 checks / 226 complete
compiled mutants, nine source integration checks and eight-assembly API
compilation. All 23 source/script snapshot pairs and eight API inputs matched;
every mutant exited normally with code 1, all 467 checks and the required
failure. Restoring encode-first order fails three assertions including the
continuous-sampling counterexample. Separate mutations reject cached deadline
renewal and receipts incorrectly consuming newer samples. Adjacent
`build/work-governor-clocks-20261008-102403-560` passed 215 checks.

Full BuildOnly `build/r89-integrated-build-20261008-102445-445` exited 0:
270 source inputs matched, five formal files were unchanged and the save audit
reported no failures. Product SHA256:
`F218F46C51695EEBD747305ED19DFD902F2F2E13F69B36B83D2EE8A26D5C32F6`,
protocol 113. This supersedes the earlier integration-only build
`build/r89-integrated-build-20261008-101652-091`, not the reviewed/frozen R89
identity. No reviewed-hash promotion, protocol bump, freeze, deployment or
native run occurred. Unchanged formal files are not proof of isolation.
Native scheduling, full removal-chain execution, visuals and network acceptance
remain open.

## R90 Runtime Shadow Candidate

R90 host `build/real-play-20261008-110002-970/A/BepInEx/LogOutput.log:6505`
reported `DemonWall renderer not represented` during sampler construction.
The message did not identify the renderer. R90 remains a native failure;
the following discovery does not retrospectively identify its only cause.

Read-only asset inspection in
`build/demon-wall-shadow-assets-20261008-131009-519/assets.json`
(UnityPy 1.25.4) resolves `HasShadow=1` and `ShadowPrefab` to
`DemonWallShadow`, path ID `-7478316414881148360` in
`CAB-42ab63df5f6567654c12f066d52a9200`. Its sole renderer belongs to an
ordinary tk2d sprite, without children. Its `Shadow_Collection` has sprite 0,
`demonwall_shadow_001`, and two material slots. Definition 0 uses slot 0.
Native `GameActor.GenerateDefaultBlobShadow` instantiates that prefab under
the actor and assigns `ShadowObject`; it introduces a runtime renderer absent
from the six-part authored actor tree.

The sampler now admits this exact live `ShadowObject` as part 6, separately
from the six body/effect sprites. It rejects the prefab itself as a live
instance, a wrong parent, collection, sprite, structure or outline. A database
template can have no live shadow. Sampling retains the actual sprite reference
through actor-component retirement and distinguishes hidden from destroyed.
No native shadow prefab is instantiated by the client.

The material resolver gives this part stable key 3 using the exact authored
or runtime slot-0 material reference. The client resolves it from its own
template and creates an owned pure sprite/material, preserving host world
pose, scale, color, visibility and sorting. Foreign materials, part/key
confusion and resource drift remain failures. The wire has seven 92-byte
records plus its 16-byte header: 660 bytes, still one inner packet. The previous
six-record format is incompatible; this working-tree candidate requires a new
protocol revision and review before the next freeze. Protocol114/R90 binaries
and receipts do not validate this candidate.

Unknown renderers still fail enrollment. Error-only diagnostics now record
bounded root/renderer IDs, type, hierarchy, components, visibility and shared
material identity, without accessing the allocating material property.
The outline exception requires that the outline sprite actually owns the
renderer, so an unrelated renderer on the same object is not silently omitted.

No full product build, protocol bump, reviewed-hash promotion, freeze,
deployment or game run has followed these changes. Native generation order,
actual runtime material references, corpse/shadow lifetime, GPU appearance and
paired visual continuity remain unverified.

### Shadow Verification

`build/demon-wall-death-20261008-132948-943` passed 521 checks, 252 complete
compiled mutants, nine source callsite guards and real game/Harmony API
compilation. Independent result and hash inspection found zero incomplete
mutants and no drift in 23 original/snapshot pairs or eight API assemblies.
Every mutant exited normally with code 1 and all 521 checks; the runner also
requires the targeted failure. Native Unity execution and product build remain
false.

The actual host capture/governor/sender adapter feeds a separate client with
an independent template. Cases exercise visible, hidden, absent and ended
shadow states, terminal-before-display gating, seven owned views with the
shadow's own collection, sorting ID `-66451081`, full pose/color, and complete
cleanup. Additional cases distinguish authored and instanced material aliases,
reject part/key confusion and wrong live references, preserve unknown-renderer
rejection, and constrain diagnostics to bounded read-only data.

The earlier diagnostic-only run `build/demon-wall-death-20261008-130731-086`
passed 482/235 but predates the shadow path. Initial shadow tests exposed old
six-part fixture assumptions; these were changed to assert six present body
parts plus the explicitly absent shadow, with separate seven-present cases.
`build/demon-wall-death-20261008-132313-119` had a green baseline but an
incomplete mutation run because a new fixture call threw on the intentionally
invalid material. The fixture now records that failure and completes the other
assertions. `build/demon-wall-death-20261008-132649-984` then stopped at an
absent mutation-match string, corrected to the actual part-aware resolver call.
Neither intermediate run is counted as complete mutation verification.

Adjacent work-governor clocks passed 215 checks in
`build/work-governor-clocks-20261008-132411-630`; the existing boss-death
diagnostic suite passed nine checks. These remain offline checks, not evidence
that the R90 rejected renderer was this shadow or that native visuals now match.
