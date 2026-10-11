# Reliable Equipment and Cooperative Lifecycle

This continues the original four-player goal. The older route-vote proposal
is superseded: normal room movement stays free, native elevators require
all living connected players, and there is no timer or majority fallback.

## Verified Baseline

- Resume backup: `build/backup_0.6.30_resume_20260907-031437/`.
- Fixed the fixture to drop the inventory clone returned indirectly by
  native Gun.Pickup, not its destroyed ground prototype.
- Suppress network drop observation while constructing network replicas.
- Engine smoke: 186/186.
- Four-process pickup handoff: A 27/27, B 26/26, C/D 24/24.
- Evidence: `build/four-player/20260907-035229-259/`.

## Equipment Contract

1. A stable participant identity owns a run slot. A timed-out participant
   can reattach with a new UDP endpoint; another identity must not inherit
   that participant's cumulative stats or unfinished item transactions.
2. A drop removes the actual native inventory item. Keep a non-interactable
   local escrow until the host receipt arrives. Retry the same operation,
   never create a new operation for a retry.
3. The host keeps one authoritative entity per drop operation. Periodically
   replay live ground definitions, recover missed spawns, and defer replica
   construction until the native dungeon is ready.
4. The first valid claim produces an immutable outcome containing the full
   item state and winning identity. Retry outcomes until acknowledged. Keep
   tombstones and completed grants throughout the run so reordering, late
   spawns, floor transitions and lost confirmations cannot duplicate items.
5. Use bounded primitive serialization only: pickup id, native ammo/clip,
   active cooldowns/uses, pickup flags and the native MidGameSerialize
   primitive list. Never deserialize CLR type names or binary object graphs.
6. Intercept concrete equipment Pickup overrides before subclass effects.
   Native inventory acquisition and native restrictions remain authoritative
   locally after the host grants a claim. Never acknowledge a grant merely
   because a visual replica was removed.

## Lifecycle Contract

- Preserve OnPreDeath extra-life processing. Intercept actual player death
  after it has failed to save the player, before native single-player pause
  and Game Over. Retain native inventory for cooperative rescue.
- Host validates living nearby rescuers and a continuous hold; interrupt on
  separation, damage, death or disconnect. Apply each revival once.
- Team wipe freezes authoritative statistics, publishes the same results
  to every participant and supports a coordinated fresh run.
- Results show damage dealt, kills, damage taken, downings and rescues.

## Verification

- Protocol bounds, malformed/non-finite data, duplicate/out-of-order events.
- Native gun/passive/active inventory, ammo/cooldown preservation.
- Four players, two simultaneous claimants, deliberate first-message loss.
- Delayed commits across a real floor transition, reconnect identity checks.
- Four-process downing/rescue/wipe, final table comparison and new-run reset.
- Existing vitals and native-elevator regression with direct UDP and the
  80 +/-20 ms one-way / 3 percent loss proxy.
- Isolated saves, restored configuration, matching deployed hashes, and no
  temporary test plugin or owned test process left behind.

Full completion still needs continuous combat, representative bosses and
world interactions, not just the controlled scenarios above. Real external
network testing cannot be claimed from local fault-proxy evidence.
