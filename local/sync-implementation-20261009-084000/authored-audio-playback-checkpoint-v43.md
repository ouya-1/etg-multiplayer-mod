# V43 Bounded Authored Audio Playback

Status: verified offline, implementation still in progress. All eight groups
remain open. The semantic denominator is unknown and terminal count is zero.
The nineteen historical closeouts, including four verified-offline subitems,
are not promoted.

## Product Changes

- Delivery bounds the sender sequence span to64 and retains64 full retired
  packet identities. Immutable peek and exact stream/head retirement preserve
  retry identity after consumption.
- Transport invokes the client playback tick and scoped cleanup. Instance and
  delivery-lease fences prevent reentrant cleanup from acting on replacement
  state; scope/stream are rechecked after cleanup before sending storage ACK.
- The new playback implementation independently registers at most128 emitter
  objects and attempts at most32 posts per tick. It positions received events,
  retires before an indeterminate native Post, and retries targeted
  StopAll/Unregister/Destroy cleanup. It never replays arbitrary callbacks.
- Protocol126 remains unchanged. Two existing product sources changed and one
  playback source was added, for281 genuine-API compilation inputs.

## Evidence

Paths below are relative to this ledger unless marked project-relative.

- `authored-audio-playback-review-v43-final/result.json`:303 matched checks,
  34 original failures,4 intermediate scope failures and0 final failures;
  23 actually compiled product mutants detected.
- `build-authored-audio-playback-scope-v43/result.json`: original281-source
  game-API build. Its historical build runner predates the cleanup entrypoint.
- `build-authored-audio-playback-rebind-v43-20261010-1646/result.json`: fresh
  current-runner281-source build; exact sources, references, compiler and
  switches match the historical build except the output destination.
- `authored-audio-world-route-rebind-v43-20261010-1646/result.json`:42 checks
  pass against that fresh complete DLL.
- `audit-tests-authored-audio-playback-v43/result.json`:262 tool tests pass.
  Recovery controls under `authored-audio-playback-v43-controls`: core30,
  plugin114, coin grant51 and coin snapshot80.
- Project-relative `local/sync-audit-20261010-154341-851`: nine stages, seven
  repeated stage executions, ten equal final outputs and three equal artifact
  outputs. Resources/derive reuse has exact key and raw-output checks.
  Inventory378561, relations1348728, coverage86325, unresolved168400 are
  observations, not a semantic mechanism denominator.
- `audit-integration-v43-20261010-160551-859773/result.json`: original FAIL
  retained. The historical build runner hash differed from the current audited
  cleanup-enabled runner. No product-source mismatch was excused.
- `audit-integration-v43-20261010-162304-220470/result.json`: independent PASS.
  Exact historical runner bytes were reconstructed and SHA256/size matched;
  they were not executed or restored over the current runner. The fresh build
  and route check separately bind the current audited runner. Original raw
  failures, verifier and evidence remain unchanged.
- `protection-authored-audio-playback-v43-final.json`:27275 checked,50 editable
  paths and the exact92 historical deletions. Final publication protection
  and checkpoint validation are recorded separately after matrix creation.

F47 records `bounded_playback_native_acceptance_open` with a `source_evidence`
ceiling. All prior findings and their scoped states remain preserved. Frozen
audit inputs were verified before updating progress. Never refinalize this
audit after publication.

## Limits And Next Work

Managed tests execute actual product code with Unity/Wwise and transport
fixtures. Four native IL callsite bindings and listener Start binding are
metadata evidence. Full-DLL framing/envelope checks do not execute native
Unity, sockets or instance dispatch. Storage ACK is not audible playback.
Retire-before-Post prevents uncertain replay, not loss.

Moving positions, owner/emitter termination, offset/orientation/RTPC semantics,
per-resource one-shot/loop/stop behavior and live-playing/reconnect/overflow
baselines remain open. Continue from product counterexamples and real native
semantics, then update item-level fault applicability and incremental audit.
All eight groups and the full inventory still require completion.

No game, deployment or Sandbox was launched. Native acceptance must follow
`docs/test-scripts-guide.md`, using the unified entry and a separately verified
new environment, not the stopped study. Keep formal plugins/saves/config and
native resources unchanged. Checkpoint invokes the verified storage cleanup
entrypoint; latest four audits and protected exceptions remain retained.
