# User log triage: 20261004-2

Status: OPEN. Neither reported gameplay bug is fixed or live-verified.
Source logs are unchanged. A diagnostic-only product build has passed.
No deployment or replacement ZIP was made during this investigation.

## Reported failures

- Water barrel and fireplace differ across peers; the secret entrance is
  traversable on only one peer.
- Host takes the elevator to the next floor while the client remains loading.

## Matched loading failure

Log root: `G:\SteamLibrary\steamapps\common\Enter the Gungeon\真实联机日志输出\20261004-2`.
The directory contains multiple runs; do not combine all logs as one session.

- Host `etgm_logs（主机）\etgm_pid20900.log:4714`:
  21:14:36.328 World 2 destination=tt5 seed=41009994 nativeNext=3.
- Host line 4718: layout captured, 24 rooms, SHA
  `CC3583A3549BCEBABDB0284D0DDC2A355EF538C81BB420C00199342DB7032657`.
- Host line 4758: 21:14:43.456 Host world ready: 2 tt5.
- Client `etgm_logs(客机）\etgm_pid21044.log:6088`: 21:14:44.173
  GENAUTH-RECEIVE floor=2 bytes=45294; line 6089 applies 473 keys.
- Client line 6098: 21:14:45.306 layout replay, 24 rooms, same SHA.
- Client line 6101: departure elevator instantiated at (38.5, 23.5, 26.0).
- Subsequent client diagnostics show Connected, scene=loading, ready=0,
  continued incoming host snapshots, and unchanged local=(100.1,27.8).
  These observations narrow the failure past layout receipt/replay, but do
  not prove native loading completed or identify which readiness gate failed.
- Client line 6252 closes generation diagnostics at 21:16:04.667 with
  scene=?, seed=0 and layout=00000000 following session reset.

`src/EtgMultiplayerFloors.cs` checks native loading, scene, player body,
falling state, room membership and native input readiness. Need diagnostics
for the individual predicates and native generation/arrival coroutine state.
Do not bypass readiness or clear native input overrides based on a timer.
Matching layout hashes alone are not successful floor-load acceptance.

### Follow-up diagnostics

- `src/EtgMultiplayerFloors.cs` now logs FLOOR-NATIVE-WAIT every five
  unscaled seconds during the explicit client load. It includes elapsed
  time, epoch, generation-assembly state and each native readiness predicate,
  plus Dungeon.IsGenerating and timeScale. FLOOR-NATIVE-READY records the
  actual successful transition; neither readiness nor input locks were changed.
- `src/EtgMultiplayerMod.cs` subscribes/unsubscribes a main-thread Unity log
  callback with the file-log lifetime. While a client load is pending it
  writes at most 16 errors/asserts/exceptions and their native stacks directly
  to the peer log, without re-entering the Unity logger.
- `tests/test_floor_loading_diagnostics.ps1` executes the actual callback
  with stubbed dependencies: 12 checks passed (filtering, context/stack,
  cap, inactive states, write failure and no LogBoth recursion). These are
  offline callback checks, not runtime loading or five-second timing proof.
- `build_and_run.ps1 -BuildOnly`: BUILD-OK NOT-DEPLOYED, compiler warnings.
- Native GameManager.EndLoadNextLevelAsync_CR waits for Dungeon.IsGenerating
  before clearing IsLoadingLevel. Current user logs cannot distinguish a
  failed generation coroutine from later arrival/input readiness failure.
  Repeated blueprint prerequisite reads are a lead, not a proven cause.
- Live probes are blocked by `tests/ProbeRunRules.ps1`:
  `NATIVE_STORAGE_ISOLATION_UNVERIFIED: native Analytics still uses the formal persistent directory; gameplay and startup probes remain blocked.`
  The guard was not bypassed and no game was launched.

Next: identify the failed native predicate/coroutine with runtime evidence
once the startup storage boundary is resolved; implement and test barrel
motion, fireplace extinguish/interaction and durable secret-door collision
replication. Neither user-reported bug is closed by these diagnostics.

## Environment investigation

- Client line 3198 observes host entering Castle_Special_FireplaceRoom_04;
  line 4317 records Castle_Special_SewersEntrance_01.
- Searching current source found no FireplaceController or KickableObject
  integration. InstallEnvironmentHooks covers breakables, tables, traps,
  hanging objects and chests. This is evidence of a coverage gap, not proof
  that every aspect of these objects lacks indirect synchronization.
- Native `decompiled/FireplaceController.cs:126` OnFireExtinguished disables
  GrateRigidbody and FireObject. Start registers OnInteract with the matching
  FireplacePuzzle secret-room manager's OpenDoor (lines 33-40).
  Thus extinguishing, fireplace interaction and secret-door collision state
  must be checked independently; synchronizing breakage alone is insufficient.
- Need inspect native barrel kick/motion/goop behavior, host authority,
  client interaction requests, durable extinguished/open states and replay
  ordering. Verify both peers' actual collision traversal in a focused test.

## Previously finished offline audit

Transport policy audit now recognizes B5 EnemyExplosionWire.Message as the
specific audited redundant unreliable visual event and B6 StatueEyeWire.Message
as State. Runtime channels were not changed.
`tests/test_opcode_reachability.ps1 -SelfTest` passed: 138 reachable opcodes,
137 audited policy rows, 59 deltas, no policy reasons; negative mutations caught.
Enemy explosion tests: 27 checks passed. Statue eye wire tests: 13 passed.
These results do not validate either user-reported gameplay failure.
