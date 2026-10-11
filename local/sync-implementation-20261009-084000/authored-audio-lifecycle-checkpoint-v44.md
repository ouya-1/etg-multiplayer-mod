# V44 Authored Audio Lifecycle

Status: bounded offline evidence with independent integration PASS. Publication
is established by `matrix-v44.json` and its independent checkpoint validation,
not by this note alone.
Overall goal remains in progress. All eight groups remain open, the independent
semantic denominator is unknown, and terminal items remain zero.

## Product Change

Only four of the 281 product sources changed from the verified V43 freeze:
`EtgMultiplayerAuthoredAudioDelivery.cs`, `EtgMultiplayerAuthoredAudioTransport.cs`,
`EtgMultiplayerAuthoredAudioPlayback.cs`, and `EtgMultiplayerProtocol.cs`.

Protocol 127 explicitly adds Position=3 and End=4 in the existing ordered,
immutable delivery stream. Protocol 126 is rejected, not silently interpreted.
The host tracks exact owner/emitter lease pairs separately per connection,
observes moving emitters without another PostEvent, and queues termination when
either lease expires. A shared custom emitter does not merge different owners.
Lifecycle scans precede journal admission so termination can release capacity
before the next new emitter. Per-peer bounds are 128 tracked emitters, 32 scans
per tick, 64 outstanding sequence span, and 8 sends per tick. Journal admission,
scope fences, and immutable retries remain in place.

The client moves only existing owned playback objects for Position. End retires
its exact stream/head identity, then uses targeted StopAll/Unregister/Destroy
cleanup, including retry on unregister failure. Position and End do not post
audio. Unknown lifecycle identities create no object and request baseline debt.
Sender/reentrant connection and floor changes cannot continue an obsolete send.

## Actual Product Evidence

All paths below are relative to this ledger unless stated otherwise.

- `audio-lifecycle-before-src-20261010-175411-408`: complete 281-source V43 freeze.
- `authored-audio-lifecycle-final-before-20261010-180530-143/result.json`:
  332 checks, 27 matched assertion failures, successful compilation/native IL check.
- `authored-audio-lifecycle-final-after-20261010-180530-201/result.json`:
  the same 332 checks, zero failures; 29 lifecycle cases plus 303 prior cases.
- `authored-audio-lifecycle-review-final-20261010-1825/result.json`: exact fixture,
  Roslyn UTF-16 hook/protocol extraction, full source identities, 18 compiled
  product mutants detected, 69 full-DLL framing/routes. Label 1825 is not a
  substitute for the actual file/result time.
- `build-authored-audio-lifecycle-20261010-1810/result.json`: 281-source real game
  API compile, exit 0. DLL SHA256:
  `EB89FC643415074F4F6612AB4071A419E8B2F615358A95CE207BB40BAFF2CEDB`.
- `authored-audio-lifecycle-route-final-20261010-1811/result.json`: 69 checks,
  static complete-DLL framing/envelope routes, not socket or instance dispatch.
- `audit-tests-authored-audio-lifecycle-v44/result.json`: 269 tool tests pass.
- `recovery-authored-audio-lifecycle-v44-controls/result.json`,
  `recovery-plugin-authored-audio-lifecycle-v44-controls/result.json`,
  `recovery-coin-grant-authored-audio-lifecycle-v44-controls/result.json`,
  `recovery-coin-snapshot-authored-audio-lifecycle-v44-controls/result.json`:
  respectively 30, 114, 51, and 80 controls pass.

Earlier failed fixture builds, intermediate runs, the first mutation-verifier
failure, and the initially stale protocol-126 route fixture are retained. They
are not substituted for the final matched product counterexamples.
The first independent integration attempt,
`audit-integration-v44-20261010-184530-922271/result.json`, also remains FAIL:
its verifier compared a route build descriptor without `size` against a helper
descriptor with `size` by whole-dictionary equality. The route's exact path,
SHA256 and 69 raw PASS cases were intact. That verifier was frozen beside its
failed result before changing the comparison to explicit resolved-path and
SHA256 checks (the existing descriptor and full-DLL byte checks remain).
The frozen script reconstructs that failed attempt's original script identity;
the failed manifest is not rewritten to point to the copy.

## Ten-Fault Applicability

These are bounded lifecycle protocol cases, not per-resource family completion.
Actual test cases live in project `tests/AuthoredAudioLifecycleTests.cs`.

| Fault | Evidence and Remaining Boundary |
| --- | --- |
| Reordering | `lifecycle-reordered-pose-and-end-recover-in-sequence`; no out-of-order effect. |
| Loss | `lifecycle-lost-terminal-retries-identical-and-duplicate-does-not-stop-twice`; immutable retry and exact duplicate ACK. |
| Conflicting duplicate | `lifecycle-retired-terminal-conflict-not-acked`; full retired identity retained. |
| Wrap | `lifecycle-sequence-exhaustion-does-not-wrap-or-discard-terminal`; exhaustion holds work, never wraps. |
| Expiry | Seven terminal variants exercise owner, emitter, lease and identity invalidation; old terminal cannot revive playback. Event-specific playback duration remains open. |
| Budget | Fair 32 scans/8 sends, 128-emitter capacity with terminal before new event, and saturated sender holding terminal. Overflow playing-state baseline remains open. |
| Pool reuse | `lifecycle-pool-reuse-ends-old-before-new-event`; exact lease distinguishes incarnations. |
| Owner disappears | `lifecycle-terminal-owner-gone`; native stop and cleanup invoked by the product. |
| Floor changes | `lifecycle-floor-change-fences-old-terminal` and host-send scope fences. |
| Recovery | Position/native-cleanup retry, duplicate terminal, immutable retry after movement, connection replacement without old stream inheritance. Active-playing reconnect recovery remains open. |

## Audit and Native Boundaries

New audit: project `local/sync-audit-20261010-182559-409`.
Independent verifier: `verify-audit-v44.py`.
Accepted integration:
`audit-integration-v44-20261010-184728-875326/result.json`, 1348 checks PASS.
Nine stages passed twice (seven code-related stages forced); 10 final outputs
and three artifact outputs are exactly repeatable. Counts are 378605 inventory,
1348867 relations, 86325 coverage and 168426 unresolved, respectively +44,
+139, unchanged and +26 from V43. These are observations, not semantic items.
The published V43 progress was frozen as
`progress-before-v44-20261010-182559-409.json`; no progress edit is permitted
before independent integration PASS. F48 is source evidence only.

`protection-authored-audio-lifecycle-v44-final.json`: raw exit 1, 27275 checked,
53 editable differences, the same 92 historical user-confirmed deleted paths.
No new protected violation or blanket exception is allowed.

The live-test runner now accepts optional `-ProductPath` and never treats
`-UserAuthorizedLive` as permission to change formal saves. Its focused tests
passed. Project `build/real-play-20261010-181258-096/result.json` is COMPILE_ONLY,
launched=0, using the above candidate through `-Combat -PrimaryDisplay`.
No formal plugin deployment, game launch, or worker occurred in this stage.
Managed save redirection and Steam-write blocking do not isolate every
Unity-native storage path. Historical project
`build/real-play-20261008-065232-350/save-after-audit.json` reports
`FORMAL_SAVE_MISSING`, `SAVE_FILE_SET_CHANGED`, and
`FORMAL_SAVE_METADATA_CHANGED` inside the formal `Unity/.../Analytics` tree.
Current `tests/ProbeRunRules.ps1` retains the known native-startup-write gate,
but `tests/ProbeAuthorizedLive.ps1` bypasses it for authorized launches.
`Get-ProbeSaveAudit` is deliberately audit-only and does not restore files.
Thus the remaining protection issue is real, not a missing authorization:
the first-native-write boundary must be addressed before launching under the
current formal-files-unchanged constraint. New authorized dual-end acceptance
remains required; old stopped studies are not resumed.

## Still Open

- Native offset/orientation, RTPC, environmental/listener overrides, and exact
  resource-specific one-shot, loop and stop behavior.
- Active-playing, overflow and reconnect baselines; storage ACK is not audible
  playback or completed recovery. Retire-before-Post prevents uncertain replay,
  not loss.
- All inventory identities, independent semantic denominator and per-item
  product mappings/regressions across every one of the eight groups.
- Authorized new isolated two-end native acceptance, followed by the full
  requirement-by-requirement completion audit.
