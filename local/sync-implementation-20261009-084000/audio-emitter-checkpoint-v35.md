# V35: Authored Audio Emitter Lifetime

Status: product regression, API compile, full audit and independent integration passed.
Full synchronization goal remains open. Protocol 125 is unchanged.

## Product Change

The prior capture bound a record to an enemy roster lease but only checked that
its custom emitter was non-null. The same emitter could be disabled, pooled,
reparented or have its tracking component replaced without revoking that record.
This is a prerequisite for reliable audio delivery, not an implementation of it.

`src/EtgMultiplayerAuthoredAudioCapture.cs` now freezes the exact emitter,
tracking component and lifetime token before the original native `PostEvent`.
It revalidates after the native call and when copying owner-bound observations.
`src/EtgMultiplayerAuthoredAudioEmitterLease.cs` revokes tokens on enable,
disable, destroy and parent changes. A disabled component cannot issue a valid
token for a new post. Instrumentation is limited to host roster-owned sources.
Attachment failure leaves a diagnostic, unmapped record while preserving the
original native call, return value and exception behavior.

Custom emitters are not silently replaced with enemy roots. The 256-record ring
remains bounded, lossy diagnostic retention, not a reliable outbox. A playing ID
is not treated as proof of a live playback instance.

## Executed Evidence

All paths below are relative to this ledger unless prefixed with `src/`,
`tests/` or `tools/` (project-relative).

- Frozen original: `audio-emitter-before-src-20261010-065240-238`.
- Same 108-case fixture before: `authored-audio-emitter-before-v35-expanded-20261010-065925-037/result.json`;
  compile/native-IL exits 0, test exit 1, 20 assertion failures.
- Same fixture after: `authored-audio-emitter-after-v35-expanded-20261010-065926-367/result.json`;
  compile/native-IL/test exits 0, zero failures.
- Independent provenance and 12 actual compiled mutants:
  `audio-emitter-review-v35-expanded-final/result.json`, passed.
- Genuine game API compile: `build-audio-emitter-v35/result.json`;
  277 current product sources, compile exit 0, not deployed.
- Audit unit tests: `audit-tests-audio-emitter-v35-final/result.json`;
  209 tests, exit 0. F37 is `emitter_lifetime_lease_only_transport_open`,
  with the `source_evidence` ceiling. Prior F19 roster recognition is retained.
- Full audit: `../sync-audit-20261010-070032-908`, all nine stages passed.
  Seven stages were forced and matched; resources/derive retained exact-key and
  output-hash matched repeat proof. All 16 final checks, 10 final output repeats
  and three artifact output repeats passed. Both raw-artifact passes recorded
  284038 records, 22 zips and zero errors.
- Independent integration: `audit-integration-v35-20261010-071531-281952/result.json`,
  passed. All 277 current/audited/API sources match. Prior finding states remain
  source evidence; F37 does not close audio items.
- Frozen pre-publication progress: `progress-before-v35-20261010-070032-908.json`.
  Progress bookkeeping is updated after finalization; the immutable audit is
  not rerun on that later bookkeeping state.
- Protection: `protection-audio-emitter-v35-final.json`, raw exit 1;
  all 27275 paths checked, exactly 92 previously confirmed historical deletions,
  zero new differences against the v34 final protection report.

The regression executes the complete product capture module and new component,
actual Harmony installation at three fixture boundaries, and the Roslyn-extracted
product enemy-enable hook. Unity lifecycle dispatch, roster storage, native caller
bodies and Wwise are explicit stand-ins. Three real game IL call sites were checked
as metadata only. Five native-behavior controls remain unchanged.

The initial 107-case mutant run exposed a surviving disabled-component mutation.
The added case posts again while the component is disabled. Matching before/after
runs and all mutants were rerun with 108 cases. The failed original evidence is
retained; it is not counted as passing.

## Ten Fault Classes

| Fault | Scoped evidence and remaining boundary |
| --- | --- |
| Reordering | Capture occurs before native reentrancy; return/copy validate the frozen token. Network ordering remains open. |
| Loss | Unavailable tracker cannot enter owner-bound copy. Ring overwrite remains explicit; reliable delivery is not implemented. |
| Conflicting duplicates | Same object and playing ID across a new lifetime cannot revive old records. Wire deduplication remains open. |
| Wraparound | Lifetime is object identity, not a wrapping integer. Existing sequence-exhaustion cases remain in the full fixture. |
| Expiry | Disabled/destroyed/replaced trackers revoke observations. Playback-duration/stop semantics remain open. |
| Budget saturation | Ring remains capped at 256; saturation cases and no instrumenting clients/unregistered sources are tested. |
| Pool reuse | Disable/enable of the same object revokes the prior lifetime; a new post obtains the new token. |
| Owner loss | Exact roster and emitter owners must both remain current; independent/shared emitter controls are exercised. |
| Floor change | Existing origin/floor/epoch reentrant controls remain in the fixture; no cross-floor replay is introduced. |
| Recovery | Clearing diagnostic retention releases references without replacing the valid tracker. Active playback recovery remains open. |

## Authorized Native Probe And Rollback

Not executed. Before launching, prove a new two-end environment is disjoint from
the stopped research and formal saves/config/plugins. Freeze candidate DLL,
all 277 source hashes, protocol, each isolated installed DLL and backup hashes.
Record independent save/config roots and a rollback point.

On the host, post from an exact roster-owned custom emitter, then disable/enable,
reparent, replace the tracker and destroy the emitter. Check one native post per
original event, unchanged native failures, revoked old observations and valid new
lifetimes. Check actual Unity callback behavior and no new local/remote gameplay
side effects. On the client, confirm capture adds no host instrumentation.
These checks alone cannot accept network audio because transport is still absent.
On any failure, stop only the new test instances, restore isolated candidate/config
backups and retain logs; never modify formal plugins, saves or stopped experiments.

## Remaining Full Scope

Reliable ordered audio transport, exact remote emitter mapping, playback instance
identity and recovery, client duplicate suppression, verified resource loop/stop
semantics, callback exclusions and per-item native acceptance remain open.
All eight groups and the full inventory remain in progress. Semantic denominator
is still undetermined; full-inventory terminal count remains zero. Historical
scoped closeouts are not full-game completion.
