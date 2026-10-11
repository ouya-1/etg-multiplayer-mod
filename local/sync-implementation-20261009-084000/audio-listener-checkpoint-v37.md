# V37: callback-tag audio listener boundary

## Scope and current state

The full all-player-visible synchronization goal remains in progress. This step
repairs a confirmed fourth native audio boundary, not audio transport or playback
recovery. Protocol 125 is unchanged; no audio item or complete group is closed.
The semantic mechanism denominator remains undetermined and full-inventory
terminal count remains zero.

The three prior hooked native methods do not contain the PostEvent called by
AudioAnimatorListener.HandleAnimationEvent. Its Start subscribes that handler
and invokes it for the initial clip frame. V37 adds the listener as site 4 in
the exact-method installation, transpiler recognition and observation admission.
The source is the listener, including its own aiActor and source ancestry for
quarantine, not the callback animator. The shared pre-native client quarantine
guard and pre/post/retained roster and emitter leases therefore cover this path.
Native tag matching, duplicate rows, Start subscription and other callbacks
remain native. No generic callback replay or Animator/FSM enabling is added.

## Executed evidence

All relative paths below are under this implementation ledger.

- Frozen 277 product sources: `audio-listener-before-src-20261010-075052-482`.
- Matched before: `authored-audio-listener-before-v37-matched-20261010-075436-929/result.json`,
  compile 0, test 1; 163 checks, 28 failures; all original 128 checks pass.
- Matched after: `authored-audio-listener-after-v37-matched-20261010-075557-298/result.json`,
  compile 0, test 0; same 163 checks, zero failures.
- Independent proof: `audio-listener-review-v37-final/result.json`;
  12 actual compiled product mutants, each completes all 163 checks and fails
  its named regression. Raw commands, input copies, logs, native references,
  compiler, Harmony dependencies and exact Roslyn EnemyEnableHook span are bound.
- Four actual native IL PostEvent sites plus Start's one delegate binding and
  one direct handler call pass metadata verification. Five native-service
  fixture controls pass. These are not native Unity or Wwise executions.
- Genuine game API build: `build-audio-listener-v37/result.json`;
  all 277 current product sources compile, no deployment or native launch.
- Audit tool regression: `audit-tests-audio-listener-v37/result.json`;
  217 tests pass. F39 recognizes the original missing listener and current
  fourth boundary, with a source-evidence ceiling.
- The first duplicate-fixture-member compiler failure remains at
  `authored-audio-listener-before-v37-20261010-075207-428`; it is not a product failure.

Full audit `../sync-audit-20261010-075932-717` completed with exit 0: all nine
stages, 217 tool tests, 22 scanner assertions and 16 final checks pass. Seven
stages were forced and matched; resources/derive retain exact-key/output-hash
matched prior repeat proof. Ten final outputs and three artifact outputs repeat.
Both collections report 284038 raw artifacts, 22 zips and zero errors.
Counts are 378205 inventory records, 1347991 relations, 86325 coverage rows and
168225 unresolved observations, not a semantic mechanism denominator.

Independent `audit-integration-v37-20261010-081431-256773/result.json` passes:
prior matrix identities, intended Capture-only delta, all 277 current/audited/API
sources, raw matched regressions, compiled mutants and prior source-only finding
states are verified. `protection-audio-listener-v37-final.json` retains raw exit 1:
27275 checked, 47 editable changes, exactly 92 historical user-confirmed deleted
paths and zero new differences. This is not a blanket protection exception.

The pre-publication progress remains frozen in
`progress-before-v37-20261010-075932-717.json`. Progress and matrix bookkeeping
are published only after the completed audit and independent verification;
the immutable audit finalizer must not be rerun against that updated bookkeeping.

## Ten-fault applicability

| Fault | Evidence and boundary |
| --- | --- |
| Reordering | Reentrant and retained lease changes reject obsolete ownership; no wire order exists in this capture-only path. |
| Loss | No outbox or receipt is claimed. Missing capture from unregistered/invalid owners remains explicitly unmapped. |
| Conflicting duplicate | Matching duplicate tag rows each retain their original native call; no guessed event-name deduplication. |
| Wrap | Existing sequence-exhaustion and playing-ID reuse controls remain; listener introduces no counter or wire namespace. |
| Expiry | Revoked retained source, roster and emitter leases are excluded. Actual playing-instance expiry remains open. |
| Budget saturation | Actual bounded ring saturation and clear are exercised; overwrites remain diagnostics, not reliable delivery. |
| Pool reuse | Listener enable and emitter lifetime changes invalidate old observations, including changes during the native call. |
| Owner disappearance | Destroyed/replaced/unregistered/companion or mismatched source owners are not eligible roster-bound observations. |
| Floor change | The shared current origin/floor checks and existing prior-site cases remain in the same executed suite; this does not prove native transition playback. |
| Recovery | Start initial frame and subscribed events are hooked; there is still no active-audio recovery protocol. |

## Isolated native probe and rollback, not executed

Before any native run, prove a new two-copy environment is disjoint from the
user-stopped research, formal plugins, saves and configuration. Record complete
copy paths, save/config redirection, candidate/source hashes, installed-copy
hashes and rollback inventory. Do not restart an old experiment or terminal.

Probe an asset proven to contain AudioAnimatorListener, matching tag rows and
its actual owner. Observe host initial Start and later callbacks; verify original
row multiplicity, source emitter and unrelated callbacks. On a client quarantined
native actor, require zero local PostEvent calls for root and child listeners,
including disabled markers and pre-session execution. Repeat pool reuse,
reparenting, owner removal and floor transition; verify no old lease is admitted.
Record native entry counts, return IDs, source/emitter identity and both-side logs.
Do not call missing remote sound successful: audio transmission is still absent.

On failure, stop only the newly created processes and restore only those isolated
copies to their recorded rollback hashes. Keep failure logs and manifests.
Formal installation, protected resources and original stopped scope remain untouched.

## Next work

Reliable ordered audio delivery, remote emitter identity, active playback
recovery, verified event loop/stop semantics and per-resource behavior remain
open, as do the other eight-group and full-inventory requirements. The listener
fix removes a capture/suppression hole; it is not a substitute for those paths.
