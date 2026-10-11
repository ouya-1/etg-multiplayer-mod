# V36: Client Quarantined Source Audio

Status: product regression, API compile, independent mutation proof, full audit
and independent audit integration passed. Protocol 125 is unchanged.
The full synchronization goal is not complete.

## Product Change

Client `OnEnemyEnabled` marks locally generated native enemies with
`NativeEnemyQuarantine`. Their visuals are hidden but the retained
`tk2dSpriteAnimator` could still post authored sounds. The capture wrapper
previously called native Wwise for those hidden local sources.

`src/EtgMultiplayerAuthoredAudioCapture.cs` now rejects a post only when the
current plugin is a client and the source Component or an ancestor carries
`NativeEnemyQuarantine`. It returns invalid playing ID zero before the native
call. The original enclosing callback continues. Source ancestry, not an event
name or the emitter's hierarchy, determines suppression. The live query respects
reparenting, marker destruction and role changes without a stale cache.

The marker retains authority even when its component is disabled. There is no
session-start requirement because quarantine can exist before session start.
Host, offline, absent-plugin and unmarked sources preserve native behavior.
Unmarked replicas are not globally muted. This is not host audio transport,
remote playback recovery or complete client duplicate suppression.

## Executed Evidence

Paths below are ledger-relative unless explicitly prefixed with `src/`,
`tests/` or `tools/`.

- Frozen 277 sources: `audio-quarantine-before-src-20261010-072411-563`.
- Matching before:
  `authored-audio-quarantine-before-v36-matched-20261010-072920-384/result.json`;
  128 checks, 13 failures, compile/native-IL exits 0, test exit 1.
- Matching after:
  `authored-audio-quarantine-after-v36-matched-20261010-072920-752/result.json`;
  the same 128 checks, zero failures, all exits 0.
- Independent provenance and 11 actual compiled mutants:
  `audio-quarantine-review-v36-matched-final/result.json`, passed.
- Genuine game API compile: `build-audio-quarantine-v36/result.json`;
  all 277 current product sources, compile exit 0, not deployed.
- Audit tool suite: `audit-tests-audio-quarantine-v36/result.json`;
  213 tests, exit 0. New F38 state is
  `client_quarantine_source_suppression_only`, ceiling `source_evidence`.
- Full audit: `../sync-audit-20261010-073024-414`, all nine stages and 16
  validation checks passed. Seven forced stages matched; resources/derive retain
  exact-key/output-hash repeat proof. Ten final and three artifact outputs
  repeated. 284038 raw artifacts, 22 zips, zero collection errors; 22 scanner
  assertions and 213 tool tests passed.
- Independent integration:
  `audit-integration-v36-20261010-074618-084166/result.json`, passed. All 277
  current/audited/API source identities match; only Capture changed since v35.
  Prior finding states remain unchanged; F38 is source evidence only.
- Frozen progress: `progress-before-v36-20261010-073024-414.json`.
- Protection: `protection-audio-quarantine-v36-final.json`;
  raw exit 1, 27275 checked, 47 editable changes. Exactly the same 92 historical
  user-confirmed deleted paths as v35; zero new differences. No blanket waiver.

Audit counts are 378197 inventory observations, 1347989 relations, 86325 coverage
rows and 168224 unresolved observations. These are not a semantic mechanism
denominator. Progress publication follows the immutable audit and integration;
the pre-publication progress copy remains frozen separately.

The fixture executes the complete product capture module, actual Harmony
installation at three fixture call boundaries and the Roslyn-extracted product
enemy-enable hook. Unity ancestry and lifecycle, native caller bodies, quarantine
marker and Wwise are explicit stand-ins. The three real game IL sites are
metadata checks, not Unity execution. Five native-behavior controls remain.

The initial mutant proof exposed an inaccurate fixture inheritance declaration:
Transform did not derive from Component, unlike the real API. The emitter-source
mutation failed to compile, so it was not counted as detected. The fixture was
corrected, both matching runs repeated and all 11 compiled mutations completed
all 128 checks with their named counterexamples. Failed evidence is retained.

## Ten Fault Classes

| Fault | Scoped evidence and remaining boundary |
| --- | --- |
| Reordering | Every post checks the current role and source ancestry before Wwise. No network ordering is added. |
| Loss | Suppressed source intentionally produces no Wwise post and returns zero. Host-event delivery remains open. |
| Conflicting duplicates | Each quarantined invocation is suppressed at all three installed boundaries; wire deduplication is not claimed. |
| Wraparound | This gate has no sequence counter or new wire identity. Existing capture exhaustion controls remain. |
| Expiry | Destroying the quarantine marker restores normal posting on the next call; no cached authority remains. |
| Budget saturation | No additional queue or retention is introduced; the ancestor walk is per post. Capture saturation controls remain. |
| Pool reuse | Reparenting changes the next ancestry decision. Marker disabled state does not revoke quarantine authority. |
| Owner loss | Missing source/plugin and unmarked source exceptions preserve native behavior; deep marked ancestry is covered. |
| Floor change | No session-start gate or cached floor state is introduced. Existing capture namespace controls remain. |
| Recovery | Role changes are observed at call time; active host playback restoration remains unimplemented. |

## Authorized Native Probe And Rollback

Not executed. Before launch, prove a fresh two-end environment is disjoint from
the stopped research, formal installation, saves and config. Freeze all source
hashes, candidate DLL/protocol and each isolated installed DLL. Record separate
save/config roots and exact rollback backups.

On the client, locate locally generated enemies carrying NativeEnemyQuarantine.
Trigger each actual authored-audio boundary on root and child sources. Verify no
Wwise post for the hidden local source, playing ID zero, and intact enclosing
callbacks. Verify pre-session quarantine, marker disable/destruction and source
reparenting. On the host and unmarked client sources, verify unchanged native
posts and exceptions. Preserve companion/player and unmarked replica behavior.
These tests cannot accept missing host audio transport.

On any failure stop only the fresh test instances, restore isolated DLL/config
backups and retain raw logs. Do not modify formal plugins/saves or revive stopped
experiments.

## Remaining Full Scope

Reliable ordered host audio delivery, exact remote emitter identity, playback
instance and active-playback recovery, resource-proven loop/stop semantics,
callback exclusions and per-item native acceptance remain open. All eight groups
and the full inventory remain in progress. Semantic denominator remains
undetermined, full-inventory terminal count zero. No audio item is closed here.
