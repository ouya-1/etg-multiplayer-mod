# Cooperative Lifecycle and Shared Interactions

This continues the original four-player goal. Neither this plan nor the
v0.6.26 passing tests redefine completion as basic networking or combat.

## Verified Starting Point

- v0.6.26: 144 engine checks, plus two four-process runs covering native gun
  hits, enemy projectile health/armor hits, remote targeting and two floors.
- Direct run: `build/four-player/20260906-181216-988/`.
- Fault run: `build/four-player/20260906-181754-234/`, 80 +/-20ms one-way,
  3% random loss, 828 datagrams actually dropped.
- Host 106/106; each client 100/100. Builds/deployment have the same hash.
- Native local health is reported cumulatively and accepted by the host.
  The death bit does not stop the original single-player Game Over.
- No route vote, equipment handoff, team-wipe lifecycle or results UI exists.

## Implementation Order

### 1. Stable Identity and Complete Floor Control

- Add a stable participant token distinct from a transport endpoint and
  temporary slot. Test multiple local instances with explicit separate tokens.
- Preserve stats and accepted operation sequences when the same participant
  reconnects; never assign an old player's cumulative counters to a new person.
- Replace "call LoadNextLevel once" catch-up with a host floor descriptor:
  session generation, world generation, native destination and deterministic
  seed. Include custom/secret floors and idempotent transition completion.
- Inspect `GameManager.LoadCustomLevel`, `DelayedLoadCustomLevel`,
  `LoadNextLevel` and current seed hooks together. Native and network floor
  counters are different concepts when taking branches.
- Tests: restart endpoint, reconnect before/after two floor transitions,
  duplicated/late descriptors and an actual custom floor.

### 2. Cooperative Downing, Revival and Results

- Inspect `HealthHaver.Die` and `PlayerController.Die` before intercepting:
  native extra-life callbacks and special character rules must not be lost.
- A lethal hit must become one network downing, not a paused single-player
  death screen. Keep native inventory and make the downed participant visible.
- The host validates a nearby living rescuer, held interaction duration,
  movement/damage interruption and a single revival commit. Retries must not
  heal twice or award two revives.
- Replicate team wipe and freeze final authoritative stats. Display all
  participants' damage, kills, damage taken, downings and revives on every
  result screen. A debug HUD alone is not this result screen.
- Implement shared restart/reset using the floor/session descriptor above.
- Tests: each slot downed, remote-to-remote rescue, duplicate rescue, rescuer
  disconnects, all players down, result-table equality and a clean new run.

### 3. Authoritative World Objects and Equipment Sharing

- Use host-owned world IDs for breakables, tables, chests, pickups and shops.
  World creation and rewards cannot be independently authoritative on clients.
- Hook native inventory actions, not a separate debug-only handoff command:
  `PlayerController.ForceDropGun`, `DropPassiveItem`, `DropActiveItem`.
- Preserve native drop restrictions, actual ownership and inventory removal.
  A confirmed drop appears once, can be claimed once and cannot duplicate on
  concurrent pickup, retransmission, transition or reconnect.
- Preserve instance state. `Gun.MidGameSerialize/MidGameDeserialize` already
  cooperate with `IGunInheritable`; ammo/clip and native active-item cooldown
  data also need explicit inspection. Do not transfer only a pickup ID.
- Serialize allowed primitive state with a bounded tagged schema. Never
  deserialize arbitrary CLR types or use BinaryFormatter on network data.
- Use reliable, idempotent drop/claim/commit transactions tied to stable
  participant IDs. Persist the run's commit ledger across floor transitions.
- Tests must observe real native inventory counts, ground debris and ammo/
  cooldown state in all four processes, with two clients racing for one item.

### 4. Real Branch-Route Voting

- Discover actually eligible exits from host state. Relevant entry points
  include `ElevatorDepartureController.DoDeparture`, `UsesOverrideTargetFloor`,
  `OverrideTargetFloor`, `ExitController` and secret-floor game-manager paths.
- Intercept before a player is trapped in an irreversible departure animation.
  Clients request a vote; they never perform a local custom-floor transition.
- Publish the same unlocked alternatives, voters, deadline and ballots to all
  participants. Re-evaluate the voter set on a real disconnect.
- Define deterministic tie/timeout behavior and a single resolution revision.
  Only the resolved host destination may invoke the native transition once.
- Tests: actual unlocked normal/secret exits, unanimous/split vote, timeout,
  disconnect, duplicate resolution and equal destination/seed/layout on all
  four processes. Synthetic vote-state tests alone are insufficient.

### 5. Full Gameplay Acceptance

- Run four processes through actual moving/firing enemies and room seals,
  equipment handoff, branch vote, two transitions, downing/rescue and wipe.
- Verify final tables against actual health deltas and transfer inventories.
- Repeat with the existing fault proxy and add a real temporary blackout.
- Cover representative bosses, projectile movement changes, native non-bullet
  damage, remote stealth, shared blanks and special weapon/effect attribution.
- Review every original completion gate, including manual playable controls.
  Record unverified cases precisely and keep the overall goal active.

## Known Follow-Up Risks

- Cumulative vitals are scoped by session/floor but still keyed by slots.
  Stable reconnection identity must precede durable inventory/result ownership.
- Host projectile removals are one-shot plus replica expiry; simultaneous
  contacts at multiple players under latency need a defined single-contact
  authority/reconciliation policy before broad gameplay completion.
- The current remote aim proxy is intentionally not a PlayerController.
  Bullet banks are covered, but special scripts that directly ask for native
  players, stealth state, beam hits and room activation need further coverage.
- Current tests place enemies and invoke native attacks deliberately; they do
  not prove an uninterrupted four-player dungeon run.
