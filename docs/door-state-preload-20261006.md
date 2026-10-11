# Door State Preload And Replay

## Finding And Scope

The pre-fix `HandleDoorLockState` cached an accepted revision before resolving
the native object. Resolution had no scene-readiness guard. A missing object
lost application permanently because equal-revision retransmits were rejected.
Door IDs encode class, lock mode, room origin and position, not floor identity;
the door caches and pending work also lacked a world-clear connection.

`build/door-state-replay-20261006-151837-582/` extracts the actual old handler
and fails with `FAIL: preload does not resolve or mutate old scene`.
This is a controlled scene/object counterexample, not proof that a historical
Unity loading stall or the round-61 sewer failure had this exact cause.

## Candidate

- Admission retains the existing wire and wrap-aware revision rules. A decoded,
  owned pending record carries epoch/floor and the newest revision per door.
  The 64-entry cap is checked before consuming a new door's revision; replacing
  an already queued door remains possible at capacity.
- Native resolution/application waits for structural readiness: matching
  descriptor epoch/floor/scene, no generation/loading, completed client follow,
  and a player body/room belonging to the current dungeon. It does not require
  ready player input: downed or dialogue-locked players must not stop a loaded
  host servicing other players' doors.
- Unresolved or failed application retries at 0.35 seconds. The queued drain
  visits at most two records per tick and rotates them fairly. Immediate
  application on packet admission remains; this is not a global per-frame cap.
- An accepted pending state suppresses the corresponding request timeout
  fallback. Original requester/key checks and native unlock/break/relock calls
  remain. A consumed request cannot charge again after an application exception.
- `ClearEnvironmentState` now clears door revisions, object references,
  client/host work and snapshot state. Epoch/floor checks additionally discard
  stale replay records. Cumulative diagnostics remain cumulative.

No global packet gate, forced door, forced readiness or native input write was
added. Resolver and host tick readiness are guarded as well as client replay.

## Verification

`build/door-state-replay-20261006-152346-928/` passes 59 checks and 18 mutants.
The tests execute extracted production admission, structural guard, queue,
key debit and request tick against controlled native/transport objects. They
cover preload, missing objects, latest/wrapped revisions, payment, exception
retry, stale identity, world clear, capacity, bounded drain and payload ownership.
Static wiring checks cover the native resolver and environment clear call.
The first wrap test incorrectly used revision zero, which the existing wire
rejects; it was corrected to 255-to-1 without changing the protocol.

Adjacent checks:

| Evidence directory under `build/` | Result |
| --- | --- |
| `native-lock-interact-20261006-152058-801/` | 31 checks, 9 mutants |
| `pressure-native-il-20261006-152550-677/` | 49 native IL checks |
| `crest-state-native-il-20261006-152550-779/` | 25 native IL checks |
| `fireplace-native-il-20261006-152550-799/` | 20 native IL checks |
| `kickable-native-il-20261006-152550-890/` | 22 native IL checks |
| `environment-terminal-replay-20261006-152643-299/` | 41 checks |
| `environment-break-completion-4c9c87d710f74a6b8945a85a28596bf5/` | 10 checks |

All are offline evidence, not Unity execution. Native-reference BuildOnly
succeeded, without deployment, producing
`D4553611AC7230A3F7ED752446494C3A2E55A12110EE4E9B720A9C2BBF127575`.
The formal plugin remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

The 211 product source/build inputs in
`build/floor-network-batch-20261006-141339-251/source-manifest.json` were
verified against their snapshots. Only Lifecycle (the preceding durable
revival fix), DoorLock and the one-line Environment clear connection differ.
No new product source, compiler argument or embedded resource changed;
all 63 resource hashes match. The complete DoorLock and Environment diffs
were reviewed before updating the machine audit identity.

## Pending Native Acceptance

Post-fix rounds 65/66 launched but stopped before the target lock and revival
regressions at the old fireplace/barrel fixture. Round 67 subsequently passed
ordinary five-world loading and weak-network revival without either detour.
Native lock acceptance still needs actual Abbey lock application on both
peers, payment and passage/loading; Mainline does not cover those actions.
The user separately accepted the non-reproduced loading feedback after
diagnostic enrichment; this is not proof that the door repair fixed its
historical root cause. Broad networking requirements remain open.

The existing unified runner compiled this candidate in
`build/real-play-20261006-153035-584/` with Mainline/Weak80 and the original
save/seed: COMPILE_ONLY, no launched games, full coverage UNCOVERED.
Ledger validation passes 119 checks; coverage reporting passes 104 checks and
6 mutants in `build/fullrun-coverage-test-20261006-152947-056/`.
That historical batch contained Mainline-Weak80, Mainline-Direct and
Abbey-Direct. Its remaining water scenarios are retired, not resumed.
The replacement freeze listed Mainline-Weak80 and Mainline-Direct without
either water detour. Weak80 completed as round 67. Direct was not launched:
the user's subsequent acceptance removed the need for another loading-only
reproduction run. Abbey remains a separate open route with native
prerequisites; its lock acceptance is not claimed by Mainline.
See [round-67 and loading acceptance](floor-loading-closure-20261006.md).
