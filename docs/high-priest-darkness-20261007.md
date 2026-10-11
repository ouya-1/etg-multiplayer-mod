# High Priest Darkness: Native Counterexample

Status: wire, native read-only sampling, publication, receive storage and client
visual application implemented as a candidate. Native verification pending;
not accepted.

## Integrated Offline Check

`build/room-lighting-integration-20261007-133701-102`: 15 checks compile the
actual observer, iterator, sender/receiver and visual files together. Native
stand-in iterator writes flow through sampling, packet publication, client
receipt and renderer fields, including forward plateau and reverse terminal.
Supersession, interruption, reset and local native ownership are exercised.
The Harmony postfix is called directly: no real patch, Unity coroutine runner,
network transport or GPU execution is claimed. This supplements, not replaces,
the native acceptance still required.

## Client Application Candidate

`EtgMultiplayerRoomLightingVisual.cs` applies the eight sampled floats and two
light/dark flags only for the local player's current room and a fresh stream.
It saves prior values, restores only equal still-owned values on lease expiry,
departure/loading/session loss, and never restores global ambient or a shared
Pixelator into a different dungeon. A recovered terminal retains the native
final values instead of reverting to the pre-effect defaults. An unowned
terminal is ignored. Replacement room/player/dungeon/Pixelator ends ownership.
An observed local value change yields ownership and suppresses that effect
until its terminal; a native client lighting coroutine explicitly takes
ownership until reverse completion or interruption. Client AI remains disabled.

`build/room-lighting-visual-20261007-133318-936`: 32 checks executing the actual
visual file with engine stand-ins. No GPU or native coroutine-hook execution.
`build/room-lighting-transport-20261007-133216-894`: 15 checks/seven mutants pass;
visual calls are stubbed in that transport-specific suite.
BuildOnly passed, NOT-DEPLOYED; latest candidate
`7C31C567B9F1937BD226D3CA48119B647942637919820853408654AEB84A0829`.
The earlier candidate hashes and not-yet-applied statements below are history.
Remaining gates include integrated native hook/cleanup behavior, default-frame
writers and other lighting owners, loss/reconnect during fades, and paired
High Priest onset/plateau/recovery images. No fresh freeze or live run yet.

## Current Transport Candidate

Protocol 110 admits B8 through the existing floor envelope, client-only
dispatch and full wire validator. It uses the audited State/UnreliableNoDelay
lane and the small time-critical payload path. No client attack code is enabled.
`TickRoomLighting` publishes the latest observed frame at most 10Hz, with a
fresh sequence for each steady-state repair; it cannot publish without a host
session or during loading. Terminal recovered values are also repeated.
`HandleRoomLighting` rejects rooms absent from the actual current dungeon and
keeps at most 128 room streams; `ClearNetworkRooms` clears those streams.
Neither method writes client lighting yet.

`build/room-lighting-transport-20261007-132535-281`: 15 checks executing extracted
publication/receive/reset methods, seven compiled mutants rejected, five
source-wiring checks. This uses stand-in world broadcast/engine objects, not
native networking or envelope attack injection.
`build/room-lighting-wire-20261007-132402-245`: 92 checks/eight mutants on protocol110.
BuildOnly passed, NOT-DEPLOYED; current candidate:
`7DFA533525F0B45EB5C3302AECA8915DCAD9F58D373C5D9C0184C4BC8CE26D17`.
Earlier candidate hashes/protocol109 statements below are historical stages.
The older reviewed-product audit still blocks a fresh live launch until review.
Adjacent room admission suite passed on protocol110 at
`build/room-admission-20261007-132600-324` (289 baseline checks and full
mutation/wiring suite); its exact revision gate now checks110.
User feedback and R84 remain open. This is not the separate missing light-shaft
claim in the image review.

## Recorded State

Source run: `build/real-play-20261007-122349-051`.
Read only each role's `BepInEx/LogOutput.log`, selecting `[room-pres]` records
whose room is exactly `HighPriestRoom01`. No images were viewed by coordinator.

| Role | Samples | dark | ambient | playerLight enabled/radius/intensity | pointLightMult |
| --- | ---: | ---: | ---: | --- | ---: |
| A | 7 | 0 | 1.00 | 1/4.5/3.8 | 1.00 |
| A | 1 | 1 | 0.73 | 1/2.2/1.3 | 0.70 |
| A | 4 | 1 | 0.10 | 1/7.3/4.3 | 0.00 |
| A | 22 | 0 | 1.00 | 0/0.0/0.0 | 1.00 |
| B | 34 | 0 | 1.00 | 1/4.5/3.8 | 1.00 |

A's first dark record is line 7314; a plateau record is line 7369.
These are whole-room trace populations, not frame-matched latency measurements.
They prove sampled native state differs and client light restoration is also
absent; they do not establish exact onset latency or complete GPU output.

## Source Mechanism

- `decompiled/HighPriestMergoBehavior.cs:107` calls
  `m_aiActor.ParentRoom.BecomeTerrifyingDarkRoom()` after teleport-out.
  Lines 128, 186 and 202 call `EndTerrifyingDarkRoom()` for normal completion,
  interruption and death.
- `decompiled/Dungeonator/RoomHandler.cs:704` and line 717 start the native
  presentation coroutine. Line 730 onward changes ambient intensity, player
  light enabled/color/intensity/radius and point-light multiplier.
- `src/EtgMultiplayerRooms.cs` publishes flags for seal, visibility, enemies
  and BossWall only; its parser rejects bits outside 15. Neither the room
  darkness state nor these lighting values are sent through this path.
- `src/EtgMultiplayerRoomDarkness.cs` only replays an explicit
  ON_ENEMIES_CLEARED / END_TERRIFYING_AND_DARK room event. R84 High Priest
  room-events contain SEAL_ROOM and UNSEAL_ROOM, not that event.
  This existing cleanup must remain intact.

## Implementation Boundaries

`src/EtgMultiplayerRoomLightingWire.cs` now defines a 52-byte snapshot carrying
room coordinates, sequence, active/dark/player-light flags and eight raw floats:
ambient, player-light radius/intensity, point-light multiplier and RGBA.
Proposed type B8 is not yet admitted by transport or dispatch; protocol remains
109 until integration. No packets are currently sent or applied by this code.

The one-room stream retains its sequence high-water mark after its two-second
lease expires or a terminal frame arrives. Duplicate packets cannot renew the
lease, reordered darkness cannot overwrite recovery, and a fresh higher-sequence
attack remains possible. Input/output buffers are copied. World/session identity
and caller cleanup are deliberately external and are not yet tested here.
Numeric bounds are defensive transport limits, not proof of every native
effect's complete range. The caller must detect/report rejected host samples.

`tests/test_room_lighting_wire.ps1` compiles the actual codec/stream with the
current protocol dependencies and runs boundary, mutation and state tests.
It does not exercise native sampling, visual ownership, floor envelopes or GPU
output. Existing room-clear darkness cleanup is untouched.
Latest evidence: `build/room-lighting-wire-20261007-130707-210`, 92 checks and
eight compiled mutants rejected.

## Native Sampling Candidate

`src/EtgMultiplayerRoomLighting.cs` installs a postfix on the native
`RoomHandler.HandleBecomeTerrifyingDarkRoom` iterator factory. Hosting sessions
wrap the returned iterator, sampling actual globals immediately after each
native step rather than recreating its easing curve or assuming fade duration.
A start coroutine's completion keeps Active set; the reverse coroutine clears
it only after the native terminal step. Client attack logic remains disabled.

`src/EtgMultiplayerLightingEnumerator.cs` forwards the original yield object,
steps exactly once per caller step, samples the terminal step and disposes once.
Native failures are reported and rethrown; observer/logger failures disable
observation without stopping the native iterator. Cancellation invalidates the
current sample. A per-invocation generation object and dungeon reference prevent
older coroutines or pre-reset samples from taking over the latest observation.
`ClearNetworkRooms` invalidates the generation and sample.

`build/lighting-enumerator-20261007-131313-700`: 16 checks, stand-in iterator
execution only. This does not execute the Harmony hook or prove Unity coroutine
ordering. The observer currently stores one latest global sample; it does not
send packets or write lighting. Host room association, periodic repair,
world ingress and client ownership still need implementation and tests.

BuildOnly passed against native references, NOT-DEPLOYED.
Candidate SHA256:
`1DE7D9DAB901C116E812F19AB96C0CE6770E2DC1C54797081F05AB0CE5C20F52`.
Formal plugin remains:
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
The goal audit's reviewed-product hash intentionally remains the prior reviewed
candidate until a full incremental review. Do not launch an old freeze with this DLL.

Adjacent room admission regression passed (289 baseline checks and its full
mutation/wiring suite): `build/room-admission-20261007-131650-028`.
Its stand-in gained only the unrelated observation-cleanup stub. The initial
run stopped at the obsolete exact protocol-104 assertion after its behavioral
checks; that assertion was updated to exact current protocol 109 and rerun.

Do not enable the client's attack behavior to obtain this effect: it also
fires authoritative bullet scripts. Do not equate a room flag with rendered
fade progress. Native methods accept duration, target intensity and light
intensity; other bosses call them too, so assuming defaults globally would
create another presentation mismatch.

The pending implementation must transmit authoritative presentation state,
scope application to the local participant's matching room/world, reject old
or reordered state, and repair loss. Global lighting needs explicit ownership:
entry mid-effect, interruption, death, room departure, floor change and session
cleanup must not overwrite an unrelated local effect or leak darkness.
Match tests to these cases before the next freeze; then inspect paired native
onset, plateau and recovery images through OMP. No visual task is closed here.
