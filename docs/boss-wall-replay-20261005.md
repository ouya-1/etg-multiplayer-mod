# Boss Wall Replay And Combined Live Batch

Status: candidate, not gameplay acceptance. All GOAL tasks remain open.

## Native Boundary

`BulletKingWallOpenDoer.Start` subscribes its private `OnBossKill` handler to
the owning room's `OnEnemiesCleared`. Native completion disables colliders
4 and 5, plays the wall animation and clears decals. Client room unsealing
alone does not invoke this handler.

The candidate binds the actual delegate target/method and dungeon/room.
Protocol 102 adds room flag 8 only after all bound host handlers complete.
Clients require that flag, an unsealed empty room and native readiness;
they replay only the bound wall handler, with a finally-restored scope,
four-call tick budget and 0.75-second retry delay. Autonomous client
callbacks remain blocked. The whole room multicast is never replayed,
because it also owns rewards and progression. No direct collider writes
are added to the product. Same-dungeon resets retain completed walls;
old-dungeon bindings are discarded.

This identifies a missing synchronization path, not the proven root cause
of either historical Old King epoch. Native callback completion also does
not establish actual player passage.

## Offline Evidence

| Evidence under build/ | Result |
| --- | --- |
| boss-walls-20261005-091217-105 | 40 checks, 14 mutations rejected |
| boss-walls-native-il-20261005-090728-499 | 14 structural checks, including two removed-instruction mutations |
| room-admission-20261005-091433-211 | 276 checks, 50 mutations rejected |
| pressure-door-wire-20261005-090728-743 | 1,834 checks |
| pressure-door-state-None-20261005-091520-044 | 193 checks |
| environment-terminal-replay-20261005-091520-036 | 41 checks |
| boss-assembly-doors-20261005-091520-074 | 71 checks, 16 mutations rejected |

All are offline; nativeUnityExecution=false. Compilation and extracted
native logic are not Unity/physics or multiplayer gameplay evidence.
The no-world mutation originally survived because a separate room-membership
check rejected the fixture. Reusing that room in a different dungeon isolated
world identity, after which the mutation was rejected. Sequence zero and
invalid later packet records are also rejected without partial admission.

Product SHA256:
`F6ADB1AB912C358C3B4FFE4F92A1A119175BFD1DF4C163ADE27DCB678BD9D0F5`.
Formal installed DLL remains:
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

## Combined Live Plan

Use the existing two-peer `run_real_play_probe.ps1 -FullRun` entry, with
`-FullRunRoute Abbey -FloorCount 5 -LaunchGame -UserAuthorizedLive
-PrimaryDisplay -GenerationTrace -PerfCounters -TimeoutSeconds 1800`.
Keep seed 892748981, default D3D11/threading, room camera/native cutscenes,
source pose clock and Unity capture. No forced load/kill/door/warp.

This seven-world ordinary route targets fireplace/bucket and sewer entry,
natural crest/altar, Old King combat and actual egress, Item Pedestal
display/retention/claim, native elevators and generation waits, boss intro
and bars when present, enemy visuals when encountered, performance and the
native finale. Twins, Meduzi, Jammed and other named cases are not guaranteed
by this seed. Missing encounters stay UNCOVERED. Local UDP evidence cannot
close real Steam relay/four-lane acceptance.

Freeze all product sources/resources and the current DLL; the existing
runner separately freezes its inputs, GOAL, deployed DLLs and launch
configuration. Keep full formal-save backup/change audit and formal-file
hash protection. Latest user authorization permits evidence collection
without asking again; native storage isolation remains unverified.
