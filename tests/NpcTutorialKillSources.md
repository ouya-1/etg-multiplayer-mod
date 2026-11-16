# Tutorial Knight enemyKilled relay fixture/runner design

Status: **offline fixture implemented**. The fixture, runner and product execution are implemented; see the runner's `result.json` for scoped checks. No result here is native Unity/PlayMaker or real-play acceptance evidence.

## Scope

The product under test is the `NpcTutorialWire`/`NpcTutorial` pair plus the existing host-only `HealthHaver.FinalizeDeath` postfix. The runner must compile and execute the actual product sources named below, not a copy of the relay logic:

- `src/EtgMultiplayerNpcTutorial.cs`
- `src/EtgMultiplayerNpcTutorialWire.cs`
- the existing `HealthHaverFinalizeDeathPostfix` body from `src/EtgMultiplayerMod.cs`
- the `NpcTutorialWire` rows in `src/EtgMultiplayerTransportPolicy.cs`, `src/EtgMultiplayerWorld.cs` and `IsCompletePacket`

The fixture must model only the minimum native surface needed to execute those exact members: `GameManager.InTutorial`, `HealthHaver.FinalizeDeath` with `aiActor`, `StaticReferenceManager.AllNpcs`, `TalkDoerLite.ParentRoom`, and a real `PlayMakerFSM`/`Fsm` object with the audited state names. The PlayMaker graph is a named model of `Tutorial Knight 003 pits`: start `Wait for Player to Enter`, `Begin Fight` led by `BecomeHostile` with GUID `fc809bd43a4d41738a62d7565456622c`, and the only `enemyKilled` edge from `Wait For Fight End` to `Success`. It must not claim to execute the Unity PlayMaker runtime.

## Cases

1. **Host-only finalization** — host enters tutorial, exact `NPC_Tutorial_Knight_007_boss` (or `(Clone)`) is bound in the room, a non-player `HealthHaver` in that room reaches `FinalizeDeath`. Assert exactly one `NpcTutorialWire` packet, correct room origin, nonzero sequence, floor scope, and no local `enemyKilled` replay on the host.
2. **Client-only apply** — client has the local tutorial NPC/FSM bound in `Wait For Fight End`; receive one host packet. Assert the actual FSM transitions `Wait For Fight End` → `Success` exactly once, with no enemy replica death or death-FX call.
3. **Duplicate/retry** — replay the same sequence, then a newer sequence after the client has already applied the first. Assert the same sequence is ignored, a stale duplicate cannot discard a higher pending, and the newer packet applies once only after the FSM is genuinely back in `Wait For Fight End` for a fresh attempt.
4. **Packet before local binding / late wait** — deliver the host packet before the client has a bound NPC, then bind the actual local `TalkDoerLite`/FSM. Assert the held event applies once at binding when the FSM is already in `Wait For Fight End`; if the FSM is still in `Begin Fight`, retain the packet and apply it once after the FSM actually reaches `Wait For Fight End`. The packet must not be discarded merely because it arrived early.
5. **Wrong identity/state negatives** — a different NPC name, a different FSM name, a different room origin, and an FSM in any other state must not transition. Player `FinalizeDeath` and non-tutorial deaths must emit nothing.
6. **Replica-death boundary** — client local replica death/FX must not emit a packet or re-run host finalization. Only the host-native postfix may originate the event.
7. **Normal room clear** — exercise ordinary `roomCleared`/`DeregisterEnemy` behavior without the tutorial packet. Assert the existing normal clear path is untouched; the new relay does not synthesize `enemyKilled` for ordinary room clear.
8. **Wire shape** — exact 20 bytes, magic, opcode `0x6D`, two reserved bytes zero, current revision, nonzero sequence; reject wrong length, revision, opcode, reserved bytes and zero sequence.
9. **Same-room unrelated death** — a non-player enemy in the tutorial room that is not the bound 007 `HostileObject` reaches `FinalizeDeath`. Assert no 0x6D packet; the actual `HostileObject` death still emits.
10. **Pending ordering** — an older pre-bind packet must not replace a newer held one; after a successful apply, a newer packet stays pending while the FSM is still terminal and applies exactly once after it re-enters `Wait For Fight End`. A stale duplicate must not clear that newer pending. The pending state is bounded to the newest legitimate sequence.

## Runner contract

- PowerShell 7 with `-NoProfile`; explicit `-GameDirectory`, `-DecompiledRoot`, `-SourceDirectory` and a dedicated new `%TEMP%` output directory named `etgm-npc-tutorial-kill-*`.
- Compile the actual product sources plus the named fixture with the repo's normal offline C# compiler path; assert `compileExit=0`, `failures=0`, `errors=0`, and nonzero checks.
- Run each case in-process with deterministic time/frame inputs. No game process, deployment, release, save mutation, hash gate or receipt framework.
- Record native Unity/PlayMaker, real transport/Steam/UDP, actual animation/dialogue/door chain and real tutorial run as explicit boundaries. A pass is scoped to the named state/apply path only.
- Cleanup must remove generated source copies, compiler inputs and binaries while retaining the runner's log/result files.
- `-IncludeMutations` runs nine behavioral negative controls: same-room host trigger, state gate, sequence dedup, room key, held-pending consumption, early-pending retention, non-session sequence consumption, stale-duplicate pending preservation and the applied/reentry path. The `pending-until-wait` and `pending-ordering` positive controls cover the early-packet/late-state and sequence-order paths; they do not claim native PlayMaker scheduling.
- Earlier ordering mutation drafts that removed a line of a multiline `if` were rejected by the fixture compilation gate rather than producing a behavioral red; they are not counted as valid negative controls. The current runner uses source-unique targets that compile and fail behaviorally.

## Evidence gaps this design does not close

The exact room origin used in a real `tt_tutorial` generation, the real `StaticReferenceManager.AllNpcs` lifetime/activation ordering, native `PlayMakerFSM.Started/Active` behavior after room activation, the listener/dialogue/door consequences of `Success`, and the actual two-end tutorial run remain unverified until an independent fixture and a later real play check.
