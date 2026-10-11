# Independent native two-end acceptance review

- Review date: 2026-10-10; input hash inventory captured at **20:01:55 +08:00**.
- Task: `task_b6e85e93579d`; dispatch: `ctx_7ae76196eebe`.
- Project root: `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`.
- Source references below are exact project-relative paths and 1-based lines unless an absolute path is given. JSON field names identify parsed evidence, not newly executed tests.
- Scope: independent **read-only analysis**. This report is the only project file created or changed by this worker.

## 1. Decision

**Native first-write isolation and full-goal native acceptance remain UNPROVEN. No currently implemented, evidenced, supported launcher path reviewed here satisfies all the stated constraints.**

This is **not missing general gameplay authorization**. The continuation and current guide explicitly authorize new isolated-copy two-end testing, subject to protection, freezing and rollback. The blocker is an unmet technical protection prerequisite: the current runner launches the original native executable under the current Windows identity, while its save/platform redirection is managed and cannot establish isolation before Unity's native storage initialization. Its restored unconditional gate correctly refuses both authorized and unauthorized live requests.

With the present launcher, unchanged native resource identity, the same native persistent namespace, and no permitted pre-native isolation mechanism, removing the gate would repeat an already observed risk rather than implement isolation. This is a constraint conflict for the **present implementation/environment**, not a claim that unchanged game binaries can never run safely on an independently provisioned native machine. A separate native test environment is a conditional engineering option, not an existing verified facility or permission to restart the stopped studies.

Two independent obligations also remain after storage is solved: the historical FullRun fixture contains currently forbidden health/shield preparation, and neither a two-floor run nor the legacy 83-row audit establishes the unchanged full-goal scope. Safe offline product and fixture work should continue; the storage blocker must not be used to defer known offline-fixable gaps.

## 2. Authority, method, and evidence classification

First read the parent `G:\SteamLibrary\steamapps\common\Enter the Gungeon\AGENTS.md` and the complete `local/sync-implementation-20261009-084000/goal-continuation-v43-20261010-162936.txt`. The controlling scope/protection/completion requirements are at the latter's **96–111, 130–134**. The current guide agrees at `docs/test-scripts-guide.md:49–55`; particularly, its historical 100-health/lowered-health/shield settings are not current authorization.

CodeGraph exploration preceded code understanding/searches; the index was neither rebuilt nor queried through SQLite. The guide, launcher, launch/save rules and small managed isolation sources were read in full; other sources were inspected in bounded relevant sections, and large JSON evidence was parsed to bounded fields. Shell work used the prescribed PowerShell 7 executable with `-NoProfile`. No game, probe, build, test suite, native experiment, old study, or nested worker was started; no ACL/profile/environment/registry/config/resource change, elevation, download or posthoc restoration was attempted. Historical logs were read, not reproduced. No disposable project scratch/caches were created, so no evidence or unrelated file was deleted.

| Evidence | What it establishes | What it does not establish |
| --- | --- | --- |
| `tests/ProbeAuthorizedLive.ps1:2–5`; `tests/ProbeRunRules.ps1:1–10` | **Current source:** authorized live requests also call the native-storage gate, which throws `NATIVE_STORAGE_ISOLATION_UNVERIFIED: native Analytics still uses the formal persistent directory; gameplay and startup probes remain blocked.` | A working isolation implementation or a successful live rerun in this review. |
| `build/real-play-20261010-190954-998/result.json:2–4, 9–12, 25–43` | **Existing recorded result:** `COMPILE_ONLY`, `launched=0`, roles A/B, combat true, FullRun false, two floors, `faultCheckCompleted=false`. | Native process startup, any loaded-module hash, gameplay, storage isolation, fault-audit success or full-goal coverage. `platformIsolationVersion=1` and `goalAuditRequired=true` are configuration fields, not such proof. |
| `build/real-play-20261008-065232-350/save-after-audit.json:3–7, 1692–1713` | **Historical counterexample:** changed 0, missing 4, added 4, metadataChanged 3; failures `FORMAL_SAVE_MISSING`, `SAVE_FILE_SET_CHANGED`, `FORMAL_SAVE_METADATA_CHANGED`. | Exact first-write timing/process attribution from this before/after file alone, or evidence that the present candidate has been run. |
| `docs/r89-native-postrun-20261008.md:3–46` | **Historical audit narrative:** terminal FAIL; formal-file hash equality coexisted with Analytics tree drift. Earlier native gameplay observations remain scoped to that frozen run. | Permission to continue that run, to close its FAIL, or to promote earlier visual/gameplay observations to the current candidate. |
| `build/real-play-20261008-065232-350/A/player.log:1` | **Historical engine version:** `2017.4.27f1 (0c4b856e4c6e)`. | Availability of an unverified command-line persistent-path override. |
| New read-only SHA256 comparisons in this review | Current/frozen copies of the launcher, native gate, authorization helper and both managed patcher sources match the recorded `source-hashes.json` values; both A/B on-disk product and fixture DLLs match the recorded current result hashes. | Runtime module identity or executed acceptance: this run launched zero game processes. |

The historical file-set drift is specifically under:

`C:\Users\17559\AppData\LocalLow\Dodge Roll\Enter the Gungeon\Unity\ad235566-efc1-443f-8222-928b1bca9f43\Analytics`

The old `ArchivedEvents\179141012800001.9706d3dd` directory plus `e`, `g`, `s` disappeared; `ArchivedEvents\179141486400001.3469fa2f` plus those three files appeared. Metadata changed for `ArchivedEvents`, `config` and `values`. Thus “changed file contents = 0” is not “formal state unchanged.” The gate's comment records an earlier verified Analytics counterexample (`real-play-20261002-112702-555`); this review did not rerun or newly trace either historical event.

## 3. Startup order and trust boundaries

### 3.1 Preparation and gate

1. `tests/run_real_play_probe.ps1:20–46` validates modes, refuses an already running EtG, resolves **the parent installation's `EtG.exe`**, and computes the audit root from `$env:USERPROFILE`. `-UserAuthorizedLive -IsolationOnly` is explicitly rejected at line 23. Neither a different working directory nor a copied BepInEx directory creates an OS storage namespace.
2. `tests/run_real_play_probe.ps1:89–93, 132–189, 203–294` loads helpers, takes the formal save snapshot/backup, copies and hashes inputs, compiles tools/patchers/fixture and prepares per-role runtime directories. **COMPILE_ONLY is not filesystem-side-effect-free:** it prepares outputs/backups and invokes compilers, as the guide states at `docs/test-scripts-guide.md:171–175`. This worker did not execute it.
3. `tests/run_real_play_probe.ps1:296–307` calls `Assert-ProbeLaunchMode` before UDP port preparation and before the native process launch. The current helper calls the native gate regardless of `UserAuthorizedLive`; a live request therefore cannot reach launch. The `live-authorization.json` block at lines 297–302 even describes `nativeIsolationVerified=false`; an authorization receipt would not be an isolation certificate.
4. If that guard were improperly bypassed, `tests/run_real_play_probe.ps1:329–379` would launch the original executable with a role working directory, `--doorstop-target` pointing at the copied managed preloader, and `-logFile` pointing at the role log. These arguments redirect specific managed/loading/logging behavior, not all native known-folder, registry, Analytics or Steam activity. A byte-identical copy of the executable/data by itself would retain the native company/product identity and does not answer the persistent-path problem either.

### 3.2 Native startup precedes the protection being claimed

`decompiled/SaveManager.cs:72–74` initializes `OldSavePath` from `Application.dataPath` and `SavePath` from `Application.persistentDataPath`; its fallback and directory creation are at `decompiled/SaveManager.cs:138–150`. The managed patcher targets only `Assembly-CSharp.dll` and the `SaveManager` static initializer (`tests/ProbeSaveIsolationPatcher.cs:11–12, 34–48`). It inserts **`Pop` then `Ldstr` before the field store**, replacing the value stored in `SavePath`/`OldSavePath` with the role paths.

Important limitation: the original expression producing the default value still executes before the inserted `Pop`. The patch neither changes Unity's native persistent-path state nor removes any possible native work while evaluating it. Its comment about being before native `Awake` must not be interpreted as running before native engine initialization. The patcher/preloader receipt proves a managed assembly patch was applied, not protection from the first native write.

`tests/RealPlayProbe.cs:39–78` runs managed platform verification, save fallback and evidence recording in plugin `Awake`. `tests/ProbeIsolationEvidence.cs:7–18` correctly describes its fallback as redirecting **subsequent** access only. Its `Record` method at `tests/ProbeIsolationEvidence.cs:20–43` checks BepInEx/plugin/config/SaveManager paths and marker files; it does not instrument or confine Unity's native storage. Waiting for the main menu (`tests/RealPlayProbe.cs:551–569`) is later still. “Startup only” is therefore not a safe way to discover whether startup writes to protected state.

No inspected supported input establishes a pre-Unity known-folder redirection boundary. In particular, environment-variable substitution is not evidence that Windows token/HKCU/known-folder resolution or native cached paths changed. It could instead misdirect the runner's `$env:USERPROFILE`-derived audit root while native Unity continues using the real profile. Do not invent a player flag or replace a native guarantee with a managed path receipt.

### 3.3 Steam is a separate native and cross-process boundary

`tests/ProbePlatformPolicy.cs:6–23` selects public static methods on only `Steamworks.SteamUserStats` and `Steamworks.SteamRemoteStorage`, leaving the listed read/request methods allowed. `tests/ProbePlatformIsolationPatcher.cs:11, 36–66` replaces 39 methods in `Assembly-CSharp-firstpass.dll` with counted failure/invalid-return stubs. `tests/ProbePlatformIsolation.cs:12–34, 37–68` verifies replacement IL before its negative-control invocations. This is useful managed API containment, **not native/client-wide Steam isolation**.

`decompiled/SteamManager.cs:26–71` still calls `SteamAPI.RestartAppIfNecessary((AppId_t)311690u)` and `SteamAPI.Init()`. `decompiled/SteamManager.cs:73–104` installs the Steam warning hook, shuts down and runs callbacks. These calls are outside the two guarded policy types. The source permits an external Steam relaunch; it does not prove one occurred in either named run. A relaunch could lose controlled arguments/ownership, and a pre-existing local Steam client can have cache/config/cloud side effects outside the audited Unity save tree. Blocking 39 managed write wrappers cannot certify absence of those effects or all other native API callers.

Any eventual native plan must explicitly address the legitimate retail Steam identity/entitlement, initialization/relaunch behavior, client-side storage and remote account/cloud state. Disabling networking, rewriting AppID or suppressing initialization without a reviewed plan is not an equivalent retail/native-network acceptance path. Local UDP evidence is not public-network or Steam-transport evidence.

## 4. Existing-path feasibility matrix

| Candidate | Assessment under unchanged constraints |
| --- | --- |
| `-LaunchGame -UserAuthorizedLive` | Authorized in purpose, but correctly blocked by the present native gate. A boolean is not first-write enforcement. |
| `-IsolationOnly`, main-menu wait, later plugin/Harmony redirection | Same unsafe native prefix if launched; authorized+IsolationOnly is also rejected. Do not restart an isolation study to obtain evidence. |
| `-ProductPath`, per-role BepInEx paths, `HostSaveDirectory`/`ClientSaveDirectory`, fresh-save choices | Useful candidate/input separation only. They do not rebind native Unity/Steam/profile state before startup. |
| `-logFile`, working-directory changes, guessed environment/known-folder overrides | One log or path convention is not comprehensive confinement. No supported verified redirection path was identified; spoofing environment values can also falsify the audit target. |
| Existing metadata candidate preparation | `tests/prepare_native_storage_candidate.py:29–70, 75–80, 99–118` changes `PlayerSettings.companyName` in `globalgamemanagers` and the company line in `app.info`. Even though original files are preserved, candidate native resource bytes change, violating the requested **unchanged-resource** condition. Its own report fields at lines 115–118 say native execution/isolation false. Read as historical source only; not run or resumed. |
| AppContainer, ACL experiments, Sandbox, registry/profile rewrites, a new injected native-storage shim | No permitted existing solution. The first three study families are stopped/forbidden; rebranding them as a new probe does not authorize them. A new shim would be unsupported new native-interception research with pre-loader/callback/child-process/Steam coverage problems, not a safe code-only fix. No such implementation or experiment is recommended under this dispatch. |
| Independently provisioned **native physical test host(s)** with byte-identical resources and no access to protected production state | Technically plausible without Sandbox or game-resource edits, but **not demonstrated or provisioned by this repository review**. Requires a concrete host/profile/storage/Steam boundary and approval for any new provisioning outside the existing isolated-copy authority. A new local account alone on the shared production installation is not automatically sufficient. This is a conditional choice, not permission to create accounts, alter ACLs/registry or reuse an old study. |

Precise choice if no such already permitted environment can be evidenced: retain the technical blocker and continue offline work. Ask only about the **specific environment/protection boundary that would need to change**, not for redundant general live-test permission. If all such alternatives remain forbidden, native execution with the current implementation cannot honestly meet first-write immutability; the full goal remains incomplete.

## 5. Other acceptance-critical findings

### 5.1 Strict native gameplay fixture is not interchangeable with historical FullRun

`tests/RealPlayProbe.cs:711–715` calls `PrepareFullRunPlayer()` on floor 1 of native combat; `tests/RealPlayFullRun.cs:2169–2181` guards it by FullRunMode, adds **97 health**, recalculates stats and heals to **100**. These are not merely unused helper declarations. Co-op preparation also lowers health (`tests/RealPlayFullRunCoop.cs:82–94`), restores 100 health (`tests/RealPlayFullRunCoop.cs:96–112`) and enables `PreventAllDamage` (`tests/RealPlayFullRunCoop.cs:115–126`), with calls at **283, 358, 416** in that same file.

These paths conflict with the current no-health/no-damage-cheat requirement, even when launch arguments include `-etgm-godmode false`. They cannot be excused by historical comments saying user-authorized preparation. A strict full-goal fixture must omit them through a reviewed reachable-path design, not weaken the damage assertions or silently mark those cases PASS. The current two-floor `Combat` compile-only candidate avoids proving anything about FullRun and is not itself a full-goal substitute. No mode is approved solely by its name.

### 5.2 Rollback means stop owned execution and preserve evidence, not repair history

The runner registers a returned game process before reading creation-time metadata (`tests/run_real_play_probe.ps1:368–379`). `tests/ProbeRunRules.ps1:294–334` checks PID + exact creation time + executable and holds the current process handle before killing. `tests/ProbeRunRules.ps1:338–408` independently finalizes game/capture owners, audits and mutex disposal even when another step fails. This is a sound fail-closed ownership design to retain.

Limitations remain explicit: unknown identity must not be killed; disposal is not proof of exit; these per-process operations are not containment of Steam or arbitrary descendants. `tests/run_real_play_probe.ps1:510–529` flags a running EtG during the save audit and compares formal files, but does not undo native writes. Any residual owned/unowned process or unverifiable stop must remain an error, not a reason for a broad kill of the user's Steam/game processes.

The formal save audit covers default-stream hashes, length, timestamps, attributes and topology, and expressly excludes write history, ACLs, alternate streams, registry and OS isolation (`tests/ProbeRunRules.ps1:244–291`). The formal-file list covers five paths (`tests/run_real_play_probe.ps1:144–146`), not every game resource or every Steam/config location. Keep these audits, but never present them as comprehensive first-write prevention. Backups support recovery planning; restoring a modified production tree afterward would not satisfy immutability or erase a failure.

### 5.3 Candidate freeze is useful but not a complete execution identity

`tests/run_real_play_probe.ps1:156–189, 251–263` freezes one product DLL for references/deployment and checks both product/fixture deployment hashes. This review independently confirmed those on-disk matches. Preserve that design rather than copying over the installed plugin.

For a later rigorous run, also bind the game/native/managed dependency identities, copied BepInEx core, compiled isolation patcher, actual compiler/reference inputs, per-role config/save inputs, arguments, analyzer and **current full-scope** descriptor. Reuse authoritative retained resource manifests instead of making another multi-gigabyte duplicate.

There is a conditional source-identity race to harden: helpers are initially sourced from current files at `tests/run_real_play_probe.ps1:89–92`, while their bytes are frozen later at lines 163–178; some helpers are then sourced from frozen inputs, but the native/authorization rules are not reloaded there. A concurrent file change could make frozen text differ from already loaded definitions. No such drift was observed here. Freeze/execute consistently, or assert the loaded source identity before proceeding. Keep code and manifest changes under the existing single-writer coordination.

The FullRun reviewed-product check at `tests/run_real_play_probe.ps1:190–202` concerns the legacy 83-row goal audit and only runs for FullRun. It is useful but cannot stand in for the current full-scope inventory/matrix, and a matching hash alone cannot validate a new native isolation mechanism.

## 6. Smallest safe next implementation and verification plan

These are **recommendations for a separately scoped follow-up**, not commands executed or authorization expanded by this report.

### A. Work that can proceed without launching native code

1. **Retain the unconditional native gate.** Make the distinction among `launchAuthorized`, `nativeIsolationVerified`, `launched`, `gameplayObserved` and `fullGoalAccepted` explicit in future receipts; never permit a self-asserted flag/file to open it. If changing the launcher, move the live-request fail-fast decision before backup/compiler/runtime preparation while preserving deliberate no-launch preparation. The current placement is before ports/processes, not before all preparation side effects.
2. **Implement a strict acceptance fixture path** with ordinary native health, damage, AI, physics, route/readiness and legitimate input. Separate historical enhanced FullRun helpers so strict acceptance cannot reach the 97/100-health, downing/shield, teleport/forced-ready/boss-kill or hazard-removal paths. Retain real failure assertions. Do not alter formal saves/config/plugins or native/decompiled resources; do not claim one two-floor scenario covers all routes/mechanisms.
3. **Complete freeze/provenance binding** described in section 5.3 and tie the run plan to the current full-scope matrix, exact item identities and fault applicability. A new isolation environment, if ever approved, needs an independently reviewed implementation/receipt bound to its exact environment and binary identities, not a generic `--allow` bypass.
4. **Small offline verification set after those changes:**
   - Extend `tests/test_probe_authorized_live.ps1:21–35` and `tests/test_probe_safety.ps1` for authorized and unauthorized live refusal, no-launch behavior, contradictory flags, and call-order sentinels ensuring no native/port/preparation operation is reached after rejection. Keep these tests free of real game startup.
   - Exercise actual rewritten managed IL for SaveManager and all 39 guarded Steam methods, including mutation rejection and ownership-marker failures; report this as managed-only coverage, not native isolation.
   - Use the fake-owner/audit-failure model in `tests/test_probe_finalization.ps1:16–129`: missing/changed identity, wait/dispose exceptions, later-owner cleanup, independent audits and mutex release. Add native-relaunch/unknown-descendant cases to the **plan's refusal logic**, not a test that spawns Steam against protected state.
   - Retain the fixture-tree checks in `tests/test_probe_save_tree.ps1:28–115` for same bytes with metadata changes, added/missing directories, topology changes and malformed baselines. These tests cannot prove absence of transient writes; do not strengthen their claims.
   - Add actual reachable-path checks for the strict fixture and freeze drift; string absence alone is not adequate for full product behavior. Preserve matching pre-fix failure/post-fix success identities. No test listed here was executed by this worker.

### B. Resolve the real environment boundary without reviving old studies

The smallest decision artifact needed before any new native attempt is a short, explicit environment contract: exact host(s), OS identity, native known-folder/HKCU targets, protected root inventory, writable test roots, unchanged game/resource identities, legitimate Steam/test-account boundary, relaunch/child-process policy, evidence collector timing and owned-process rollback. State which existing authorization covers it and exactly what additional provisioning permission, if any, is required.

If a genuinely independent native environment is already available, verify that protected production roots/accounts are not reachable there and that normal native startup writes only to disposable test-owned state. If it is not available, request the specific permitted provisioning choice. **Do not bootstrap proof by launching once on the current protected profile, temporarily changing its environment/registry/ACL, then restoring it.** Do not rerun the metadata/AppContainer/ACL/native-storage studies. No experiment on the current protected environment is justified by this review.

### C. Evidence required after that boundary is concretely accepted

1. Collect process/native I/O evidence **from before process creation**, with no event-loss ambiguity, for the actual fixed engine/native dependencies and identity. Show the first native Analytics/persistent/config activity, the later managed-preloader marker, resolved OS paths, Steam/relaunch behavior and all writes confined to allowed roots/accounts. A marker produced after startup or an unchanged endpoint snapshot is insufficient. The enforcement/absence-of-production-access boundary must already exist before this experiment.
2. First authorize a narrowly bounded fresh startup/shutdown verification in that **new** environment; this is not the prohibited old study or a gameplay PASS. Record owned process identity/exit, no unmanaged relaunch escape, formal protection checks and raw negative outcomes. A different or incomplete environment receipt must fail closed.
3. Only then perform the frozen, strict, ordinary-native two-end plan with approved per-role save inputs, required display/capture constraints, no global keyboard/mouse/focus takeover and no cheats. Keep bounded watchdogs, explicit failures and owned-only cleanup. Record both roles' actual loaded identities, ordered lifecycle/authority observations, paired visual/audio evidence and protection results.
4. Expand by exact item/family/fault/route/network applicability to the full matrix. A storage startup check, local UDP combat pass, representative mechanism, eight-group milestone, prior boss egress or compilation never becomes full acceptance. Keep unsupported/unexecuted cases open and retain raw counterexamples. Any protection discrepancy invalidates that run; do not restore and relabel it.

The minimal immediate deliverable is thus **offline strict-fixture/freeze/guard work plus a concrete environment decision**, not another live command. If the environment decision cannot preserve all current boundaries, report the precise conflict to the coordinator/user instead of weakening protection or inventing an implementation.

## 7. Unresolved full-scope obligations (timestamped snapshots, not a new completion audit)

At **20:01:55 +08:00**, `tools/sync_implementation_progress.json:3–5` reported **protocol 127, in-progress**. The V43 continuation is scope/authorization context, not a claim that protocol126 is still current; the coordinator also reported ongoing V45 verification without live launch. Parsed `remainingCommon` required denominator reconciliation, item-level actual-product regressions and ten-fault applicability, incremental audits, a new verified isolated-copy environment, frozen authorized two-end execution and a final item-by-item audit. The following paths/line positions and summaries refer to that initial hashed snapshot; the later concurrent update is recorded below.

| Group / status at initial snapshot | Still-open requirements from that snapshot | Initial snapshot object start |
| --- | --- | --- |
| authority-events / partial-regression | Native authored-audio spatial/RTPC/one-shot/loop/stop semantics; active-playing overflow/reconnect baseline; per-resource native acceptance; authored events beyond the three verified intro resources. | `tools/sync_implementation_progress.json:632` |
| recovery-namespace / implemented-representative-regression | Full-group completion audit, current frozen-version rerun and item-level provider mapping. | `tools/sync_implementation_progress.json:952` |
| clock-and-budget / implemented-representative-regression | Bounded-probe/fault-matrix consolidation and per-channel clock mapping across full inventory. | `tools/sync_implementation_progress.json:1914` |
| goop-authority / partial-implementation | Frozen-protocol/incompatible-revision matrix, full incremental rules and native boundary plan. | `tools/sync_implementation_progress.json:2023` |
| transaction-result / implemented-representative-regression | Frozen-version rerun and authority-audit synthesis. | `tools/sync_implementation_progress.json:2046` |
| lease-aware-visual / implemented-representative-regression | Full fault applicability, resource-by-resource detached/material/mesh/particle/trail exceptions and native visual comparisons. | `tools/sync_implementation_progress.json:2059` |
| floor-readiness / implemented-coordinator-reviewed-offline | Route-specific product expansion beyond the shared gate, refreshed audits after edits and authorized isolated two-end native probes. | `tools/sync_implementation_progress.json:2073` |
| owned-presentation / partial-regression | Independent item/synergy/projectile classification/regressions and matched all-tests/incremental audit. | `tools/sync_implementation_progress.json:2094` |

**Concurrent tracker update observed at 20:09:32 +08:00:** `tools/sync_implementation_progress.json` had changed to **191248 bytes**, SHA256 `33C88FC1382AE28F2AFEE022651F4AECDD6850940C65B2F085DCC25222B5E875`, last-write UTC `2026-10-10T12:08:40.5260721Z`. A bounded re-read found protocol/status/scope, `remainingCommon`, all eight group statuses and the other seven groups' remaining lists unchanged. The authority-events remaining text is now: “authored audio native command-space pose/RTPC/resource semantics, active-playing overflow/reconnect baseline and per-resource native acceptance; ordered lifecycle and pending-event Position barrier verified offline through V45”; item-level coverage outside the three verified intro resources remains open. This is a newly read tracker statement, not an independently rerun V45 regression or native result. Retain both timestamped hash observations; do not misrepresent the initial line positions/hash as the later file.

The denominator remains the full player-visible goal: enemies/Bosses, projectiles, items/synergies/passives, companions, NPC services, environment/terrain, rooms/floors, player presentation and audio/VFX. The ten fault classes remain out-of-order, loss, conflicting duplicates, wraparound, expiry, budget saturation, pooled reuse, owner disappearance, floor transition and recovery, with reasons for every non-applicable case. Local-only/excluded items require explicit per-item reasons and user confirmation. Host gameplay authority and permission-bound/idempotent participant execution remain mandatory. No generic event replay, deterministic rewrite, whole-hierarchy replication or synchronized seed can replace implementation.

**This review closes none of those items and no historical FAIL. Native acceptance remains explicitly unproven; the full goal is unchanged and incomplete.**

## 8. Input SHA256 inventory

Hashes are newly computed read-only observations of the named files, not new test results. For large files, a whole-file hash does not imply every unrelated section was reviewed. The core guide/runner/rule/helper/patcher hashes also matched the earlier values captured during this review. Final read-only report checksum comparison matched **33 of the 34 input/binary rows**; only the actively maintained progress file had changed, as explicitly re-read and documented in section 7. The inventory retains its original **20:01:55** progress-file hash rather than silently replacing the evidence snapshot.

| Exact input path (relative to project root unless absolute) | Bytes | SHA256 |
| --- | ---: | --- |
| `G:\SteamLibrary\steamapps\common\Enter the Gungeon\AGENTS.md` | 6485 | `CEDEFC98F91149E95134DC1E3508507120F5D70779A770B94F8CAD0FF5EE41E4` |
| `local/sync-implementation-20261009-084000/goal-continuation-v43-20261010-162936.txt` | 17862 | `00F41A9F4F3CBD383E4B509A58F2A791E0921AA6C8C2DDD5957F311D8F227D5B` |
| `docs/test-scripts-guide.md` | 71822 | `EC287F7AA601F7457059B73BE4D30CC366FC95353C28E75CBA528AAA5A4C3155` |
| `docs/r89-native-postrun-20261008.md` | 6969 | `16B3CD4A9EC3FE787B8BBFDEF04716F0F534ABCEB948CB4BC8574944AD21B7E3` |
| `tests/run_real_play_probe.ps1` | 41146 | `8620541F4E801C947905929019C33EA5E64A42C80994F94A6EB4BCA952E0313F` |
| `tests/ProbeRunRules.ps1` | 21868 | `162A8BB8BD28B4FC5A0A0AD27DE17C17BD5C397569E2FAB9C7F77DDFB8B4867D` |
| `tests/ProbeAuthorizedLive.ps1` | 2269 | `547937A3564B64CCA9370D261292EEC9BF358551D8BF7976C9231AB565807A95` |
| `tests/ProbeSaveIsolationPatcher.cs` | 2499 | `9878052A1320A52071BBF909FE89058B311704758EDB9559AD946602A084F257` |
| `tests/ProbePlatformIsolationPatcher.cs` | 3646 | `6CB168A967E38A036121EB4FC34A32E9BCBCC393ECCC870D7AACE194ED3A6956` |
| `tests/ProbePlatformIsolation.cs` | 4090 | `110E16903436811A0C0CF96BFCD0F104185BB5269BF97C59E9577F48A31834AF` |
| `tests/ProbePlatformPolicy.cs` | 1050 | `365B31ED6FCAC5338D6589E782E4998E8DF01F23E55811757CF109F213B97C1E` |
| `tests/ProbeIsolationEvidence.cs` | 2385 | `2EDF0D9AF427A5C7C76F22DDEAB184C3B7F3B9E1FD8158682F1D916A15D92928` |
| `tests/RealPlayProbe.cs` | 64923 | `165928520E960A6AB2E7901D90642139E69DD6652F0D7F227E2B14C1C35253C8` |
| `tests/RealPlayCombat.cs` | 49312 | `09261F3FE7A5943F37AE7B86C159A1D75BE55018C714511839E3AE3CA5D553DC` |
| `tests/RealPlayFullRun.cs` | 247756 | `89E7DD28B17D21FD4B37C4309F6EDCF03E5B79B529399F373995BA5237C1936D` |
| `tests/RealPlayFullRunCoop.cs` | 44771 | `602E0474E3E5E40F8FCE3E2FF543243207BC6E312C5F839343B2AA0696964417` |
| `tests/test_probe_authorized_live.ps1` | 3947 | `616BD4B703A99CCD0B3D8E8DD2C46EBA0BD29628EC78AB3D5BDB5A37CDD711B8` |
| `tests/test_probe_safety.ps1` | 13687 | `42571E21FEA86987948A2952741F69C017BF3C7FAE0B57610FD9049DF86DB769` |
| `tests/test_probe_save_tree.ps1` | 12218 | `0657121BB565B69F652BDF07CB87F2EB2E9CCEC25D23A2510A047621AB63C4E4` |
| `tests/test_probe_finalization.ps1` | 13092 | `873F1FB8B57B52ECE5927722035FAAA407F7BEC3BF1EA4298822531B94F5B333` |
| `tests/prepare_native_storage_candidate.py` | 6004 | `90D25625B5B72157E68AB58EF05F855344F04E320488254F2046E87887D69FAC` |
| `decompiled/SaveManager.cs` | 18129 | `DC31F12A96431CA6780D4D703BB4613172EA4DA332D49A7C7CBEF3DF445B3000` |
| `decompiled/SteamManager.cs` | 2607 | `57C11624AC2040F9813A2E405FA6AD43B6A91FC0B2A4E8276153913C8A73AD2D` |
| `tools/sync_implementation_progress.json` | 182772 | `87EE8FAEEF362E88AB74DE7D9E7056FEFCEED88247D995060A98A136127BA6F2` |
| `build/real-play-20261008-065232-350/save-after-audit.json` | 72686 | `C97E8D661C073F7939DFE0935AA091BDF3961D2736CE4DF38B16733C13FFD4DB` |
| `build/real-play-20261008-065232-350/A/player.log` | 3821562 | `D5D75FC58F46A668DEE2CC41129DF59E15843CB94990F1E10E52B85F2FAC0D5C` |
| `build/real-play-20261010-190954-998/result.json` | 1624 | `6793463559D3D0EB96224107C20871DD2F2385320BB1C3513AF733268BB85F53` |
| `build/real-play-20261010-190954-998/source-hashes.json` | 4768 | `BBCB933588E720244C8943E4AF77497F2ADC8C3E4E0BBDC6D6DF0AE4B2378FB6` |

### Current on-disk frozen candidate comparisons

These six files were each hashed, not merely inferred from the result JSON:

| Exact path | Bytes | SHA256 |
| --- | ---: | --- |
| `build/real-play-20261010-190954-998/inputs/EtgMultiplayerMod.dll` | 3658752 | `EB89FC643415074F4F6612AB4071A419E8B2F615358A95CE207BB40BAFF2CEDB` |
| `build/real-play-20261010-190954-998/A/BepInEx/plugins/EtgMultiplayerMod.dll` | 3658752 | `EB89FC643415074F4F6612AB4071A419E8B2F615358A95CE207BB40BAFF2CEDB` |
| `build/real-play-20261010-190954-998/B/BepInEx/plugins/EtgMultiplayerMod.dll` | 3658752 | `EB89FC643415074F4F6612AB4071A419E8B2F615358A95CE207BB40BAFF2CEDB` |
| `build/real-play-20261010-190954-998/RealPlayProbe.dll` | 505856 | `6FC61CC91DCA42327126AEBCDB4D255392ACEA49A5F091B91A8E7440405D9068` |
| `build/real-play-20261010-190954-998/A/BepInEx/plugins/RealPlayProbe.dll` | 505856 | `6FC61CC91DCA42327126AEBCDB4D255392ACEA49A5F091B91A8E7440405D9068` |
| `build/real-play-20261010-190954-998/B/BepInEx/plugins/RealPlayProbe.dll` | 505856 | `6FC61CC91DCA42327126AEBCDB4D255392ACEA49A5F091B91A8E7440405D9068` |

The `build/real-play-20261010-190954-998/inputs/` copies of `run_real_play_probe.ps1`, `ProbeRunRules.ps1`, `ProbeAuthorizedLive.ps1`, `ProbeSaveIsolationPatcher.cs` and `ProbePlatformIsolationPatcher.cs` were also each hashed; each equals its corresponding current-source SHA256 in the input table and its recorded `source-hashes.json` entry. This is a bounded static identity check, not a new build, native launch or full-source audit.
