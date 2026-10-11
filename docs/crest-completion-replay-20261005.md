# Crest Door Completion Replay Candidate

This document records the initial candidate. The subsequent
[deferred inventory guard](crest-replay-inventory-20261005.md) restricts delayed
replay to item instances captured at first terminal admission; the original
test results and hashes below remain historical.

Status: offline candidate only. No game was launched and no formal plugin was
deployed. This is host-completion replication, not a completed cross-peer crest
offering transaction or proof of passage to the Abbey.

## Implemented Boundary

- Protocol p101 adds strict, state-only environment kind 11. The 40-byte record
  carries authored identity, position and a wrap-safe sequence. Existing world
  packet admission remains responsible for transport session/floor isolation.
- Native `Start` must exhaust before a door is bound. Bindings are scoped to the
  actual dungeon, bounded to 64, and retain native one-shot ownership across a
  network reset in the same dungeon.
- Native `Open` is observed, not replaced. Completion requires exhaustion plus
  the native open flag, visible crest and stopped sarcophagus. The early
  `m_isOpen` write alone is not completion. Duplicate observations cannot run
  native consumption twice for the same binding.
- Hosts periodically publish completed bindings at 0.75-second intervals.
  Clients retain missing-binding records and schedule the original native
  opening coroutine with eight bounded replay checks per tick.
- An unstarted replay from an old epoch, floor, reset or inactive session cannot
  consume a crest. Already-started movement in the same native world is allowed
  to finish, but cannot publish completion into a changed session. Faulted or
  cancelled openings are not reported as successful.
- The adapter does not directly set native positions, colliders, open flags,
  inventory or load state. Native `Open` itself still performs its normal
  inventory removal, camera shake, effects and four-second movement.

## Counterexample And Tests

The initial adapter could publish completion after the session epoch changed
during native movement. The pre-fix actual-source fixture failed with:

`FAIL: stale open cannot publish after epoch`

Evidence: `build/crest-state-20261005-060141-537/baseline/result.log`.
This is a newly implemented adapter defect, not a root-cause finding from the
user's historical loading or Old King logs.

- `build/crest-state-20261005-060601-778`: 70 checks and 16 exact-failure
  mutations. Full adapter/wire source executes against native boundary stubs.
  Environment integration is also checked by source contracts.
- `build/crest-state-native-il-20261005-061346-095`: 16 actual game/product DLL
  structural checks, including two removed-instruction mutations. These check
  native initialization, consumption/movement order and installed adapters, not
  full control flow, Harmony execution or Unity scheduling.
- Six source-test inputs and five IL-test inputs were verified against both
  frozen snapshots and current files.
- Adjacent regressions: environment replay 41 checks
  (`environment-terminal-replay-20261005-061151-510`), Dragun bridge 34 plus its
  mutation (`dragun-bridge-20261005-061151-597`), NPC interaction 79
  (`npc-interaction-batch-20261005-061151-697`), pressure wire 1,834
  (`pressure-door-wire-20261005-061346-174`) and pressure state 193
  (`pressure-door-state-None-20261005-061346-196`), all under `build/`.
- `build_and_run.ps1 -BuildOnly`: `BUILD-OK NOT-DEPLOYED`, existing warnings.
- Ordinary Abbey compile: `build/real-play-20261005-061346-367/result.json`,
  `COMPILE_ONLY`, `launched=0`, seven worlds. Its full-run report keeps all 76
  tasks UNCOVERED and `fullAcceptancePassed=false`.

## Identity

| Input | SHA256 |
| --- | --- |
| src/EtgMultiplayerCrestState.cs | F26E59A61B4D01E410379503EE2D74B288C6DED8A373C935108B675BBFB17D3D |
| src/EtgMultiplayerCrestWire.cs | E90B40628E93CE5C73FD20EB54D626572ED80CD6EDF3A270818456AE142893D9 |
| src/EtgMultiplayerEnvironment.cs | FB04F5F5AF7CE0427EA86DD5EE8A7C0021CBE80526E71A256348AFE92326D586 |
| src/EtgMultiplayerProtocol.cs | 16524B7015CDF10B2D2EE553FCDE6844B65CB0388CE5B5761B66C469F2C1E6FE |
| tests/CrestStateTests.cs | 6A89FA19777437CAEE6E31C574F2EB44B4B65CA30BD5F3C37B4FE9E280E05025 |
| tests/test_crest_state.ps1 | 50DBC5D730CF140037D212FFBAED76F6AF284C7F51E2EAB5BB74B87F314F1619 |
| build/EtgMultiplayerMod.dll | 3628650B78EAC74591D79484ABDD70B8811F4B7F77549903952C61612B72E89A |

The compile receipt retains formal installed DLL hash
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
p101 is not compatible with the preceding p100 or released p97 build.

## Remaining Acceptance

Client-initiated offerings still use the existing local conversation path.
Host approval, atomic cross-peer crest consumption, inventory changes during
delayed replay, disconnection recovery and failed-opening recovery are not
implemented or proven by this candidate. Replaying native `Open` removes a
local crest if one is present when replay starts; it is not a snapshot-based
inventory transaction.

Tests count stub native calls, not real inventory removal. Actual native
initialization, synchronized visuals, final collision geometry, crest survival
and consumption, all peers walking through the entrance, and the subsequent
native floor load still require the frozen ordinary-play batch. No GOAL task is
closed by these results.
