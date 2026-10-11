# Independent product review: presentation, readiness, clocks and budgets

**Review date:** 2026-10-10, local time +08:00.  
**Project root:** `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod` (all relative source paths below resolve under this exact root).  
**Task / Dispatch:** `task_7dcd8636bd90` / `ctx_21215fc97b6b`.  
**Method:** read-only source/contract review; this report is the only created file. **No test, build, game, native probe, Sandbox, deployment, deletion or nested worker was run.** Formal resources, decompiled sources, plugins, saves and configuration were not changed.

## 1. Executive result

The four groups are **not full-goal complete**: there are concrete player-projectile lifetime/namespace holes, a receive-budget starvation path, and an unbounded post-invocation floor-readiness wait, as well as explicit omissions in owned presentation and a native VFX producer with no identified presentation route. Current typed visual and ownership fences are real improvements, but neither callback authority nor representative regression totals establishes animation/VFX/item/synergy coverage. The next bounded implementation should fix the ordinary player-shot owner/floor lease through the actual builder → envelope → relay → apply → end path, preserve the failure witness, then address receive fairness and finite floor failure settlement; new visual families need their own typed capture/resource/termination contract rather than generic callback replay.

### Evidence labels

- **C — confirmed code fact:** directly read current code or parsed current input. A logical counterexample below is not a test execution.
- **L — reachable logical failure:** an input/lifecycle schedule permitted by current code reaches the stated bad branch; frequency and native manifestation were not measured.
- **G — implementation/coverage gap:** required family or gate is not established by the inspected product routes; enumerated native producer supplied where possible.
- **H — hypothesis:** needs an actual resource/native witness before it may be reported as a product failure.
- **Historical:** a claim in the published progress/matrix, not rerun or independently reproduced here.

### Scope and provenance

Read the complete parent `G:\SteamLibrary\steamapps\common\Enter the Gungeon\AGENTS.md`, `local/sync-implementation-20261009-084000/goal-continuation-v43-20261010-162936.txt`, its continuation/full-scope inputs, current progress, and matrix-v44. Parsed relevant original audit mechanisms, ten-fault plan, timing contract and inventory descriptors rather than dumping historical inventories. The requirement remains the **full set of independent player-visible mechanisms**, not representative examples or eight-group completion.

The observed progress is protocol **127**, `status=in-progress`, `denominatorFinal=false`, **terminal=0**, `total=644550` evidence observations and `confirmedIndependentVisibleMechanisms=null`. These are overlapping evidence/resource/source observations, **not 644550 independently classified mechanisms**. The full inventory descriptor reports 1,440,335 dependency edges; the original resource counts include 10,336 animation clips, 3,399 frame events and 11,554 VFX-pool observations. None is a coverage percentage.

At dispatch, coordinator context described its audio event-position barrier/native-safety/tool batch as uncheckpointed, with before **5 FAIL**, after **338 PASS / 7 mutants**, and subsequently reported a repeat audit PASS. Those are **coordinator-provided facts, not executions or native closure by this reviewer**, and do not change the gates below. The prior `pi-audio-pose-review-20261010-192100.md` audio/pose work is excluded; the clock section only records cross-channel contracts needed for these four groups.

**Final-input drift noticed before handoff:** the coordinator changed progress at 20:08:40 and `matrix-v45.json` appeared at 20:09:06, after the primary 20:03 hash observation. A bounded final parse at 20:10 confirmed protocol 127, in-progress, the same four group statuses, `denominatorFinal=false`, terminal 0, total 644550, and no newly closed items. This report retains the requested matrix-v44 review anchor and records the new progress/v45 identities separately below; it does **not** describe the batch as still uncheckpointed at handoff or infer checkpoint acceptance from file existence. The six rechecked findings-critical inputs (Mod, PlayerShots, Floors, World, Protocol, matrix-v44) were byte-unchanged; the v45 audit/test batch was not independently reviewed or rerun.

`codegraph explore` was used before source searches/reads. It flagged live `src/EtgMultiplayerMod.cs` and `src/EtgMultiplayerPlayerPresentation.cs` as changed on disk, missed newer typed visual/weapon routes, and often returned historical or unrelated slices. Targeted native class queries found symbols but returned unrelated Tween/PhantomDoor slices. Therefore this review explicitly fell back to bounded current-file reads and scoped `rg`; it did not rebuild the graph or query SQLite. No historical stopped study was resumed.

## 2. Ranked findings and bounded actions

### R1 — P1 / C+L: ordinary player shots are keyed by seat, not originating owner/floor lease

**Actual product chain.** `src/EtgMultiplayerPlayerShots.cs:274-331` captures a local player's ordinary sprite projectile; `src/EtgMultiplayerPlayerShots.cs:361-400` samples/serializes it; `src/EtgMultiplayerPlayerShots.cs:627-640` authenticates and relays a client's packet; `src/EtgMultiplayerPlayerShots.cs:503-580` applies it; `src/EtgMultiplayerPlayerShots.cs:642-682` handles replay/end latches; `src/EtgMultiplayerPlayerShots.cs:789-841` expires and clears presentation.

**Code evidence:**

1. `src/EtgMultiplayerPlayerShots.cs:163-166` defines `PlayerShotKey(int slot, uint id)` with `return ((ulong)(uint)slot << 32) | id;`. The object map and sticky end set have no originating binding/incarnation or floor in their keys (`src/EtgMultiplayerPlayerShots.cs:14-17,117-127`). The per-shot wire has ID/template/module/variant/kind/frame/pose, while its header carries slot/count/protocol/sequence, **not floor/origin lease** (`src/EtgMultiplayerPlayerShots.cs:377-400`).
2. `src/EtgMultiplayerProtocol.cs:518-543` puts ordinary shot frame/end types `0x77/0x78` in `RunScopedTypes`. `src/EtgMultiplayerWorld.cs:457-469` builds that envelope, and `src/EtgMultiplayerWorld.cs:587-591` exempts run-scoped envelopes from the floor check. This is not the newer inner-owner/floor contract implemented for companion/weapon lanes.
3. Client relay rewrites the seat and calls `SendWorldPacket` (`src/EtgMultiplayerPlayerShots.cs:627-640`), so recipients see the host's enclosing origin binding, not a preserved originating player lease. `HandlePlayerShots` checks seat, sequence, payload, immutable descriptor and end latch, but does not consume an inner originating binding or `currentEnvelopeBinding` (`src/EtgMultiplayerPlayerShots.cs:503-580`). Transport authentication is necessary but does not identify an old shooter behind a host relay.
4. Floor transition clears the shot maps through `src/EtgMultiplayerFloors.cs:191-197,313-323` → `src/EtgMultiplayerMod.cs:3958` → `src/EtgMultiplayerProjectiles.cs:1270-1275` → `src/EtgMultiplayerPlayerShots.cs:827-841`, removing the tombstone that might otherwise reject a delayed prior-floor frame. The wire envelope still admits that old run-scoped frame.
5. Explicit seat departure drops connection work and releases origin/seat (`src/EtgMultiplayerSession.cs:775-817,870-889,1036-1060`; `src/EtgMultiplayerIdentity.cs:130-148`), but these paths do not clear/re-key that seat's `teammateShots`/`endedTeammateShots`. New origin allocation therefore does not protect this lane. The recovery high-watermark path is not a general fix for a different participant obtaining the old seat.
6. `src/EtgMultiplayerPlayerShots.cs:513,557,566` uses `Time.unscaledTime` at **dequeue/apply**, not `SampleArrivalTime()`, to make a frame fresh. The 0.75-second visual TTL (`src/EtgMultiplayerPlayerShots.cs:789`) consequently does not bound time since capture/transport arrival.

**Reachable counterexamples (not executed):**

- Capture a valid shot in floor N; hold its `0x77` packet outside the receiver; transition to N+1 in the same wire session/epoch, clearing shot state; deliver the old packet. Run scope bypasses floor rejection, the empty map accepts the old shot, and apply assigns a new local freshness time. The old-floor bullet can be recreated in the new world for up to another TTL. A held `0x78` can likewise affect a reused numeric key.
- Player A ends ID 1, leaving `(seat,1)` latched; A explicitly leaves; a fresh player B obtains that available seat and emits ID 1. B's valid first shot meets A's old end latch. This second counterexample requires seat reuse but **does not require packet reordering**. Delayed old-owner traffic gives additional cross-owner poisoning schedules.

**Actual-product test to add:** invoke current capture/builder and actual `WrapWorldPacket`/`HandleWorldPacket`/`RelayPlayerShotPacket`/`HandlePlayerShots`/end path with deterministic transport holding; assert draw-object identity, original owner binding, floor, replay/end sets and rejection counters, not merely a standalone key helper. Include a replacement participant, a same-participant reconnect and an unaffected third player. Current before-code must show old-floor acceptance or seat-latch collision; repair must reject without mutating the current owner's state.

**Bounded next action:** add a protocol-versioned inner originating owner lease and floor to **both** ordinary frame/end packets, authenticate it at host ingress and preserve it on relay; namespace object/end/replay state accordingly; retire only that lease on departure/floor/recovery. Use arrival/source-age semantics explicitly for display freshness, without weakening sequence/end rules. Do not clear all players' state when one seat changes or assume the host envelope is the shooter identity. Keep map/tombstone lifetime bounded without permitting an expired generation to resurrect.

### R2 — P1 / C+L: deferred receive work can starve fresh urgent traffic; reliable shot snapshots bypass shared send admission

**Receive evidence:** `src/EtgMultiplayerMod.cs:4587-4600` sets 200 datagrams/frame, 2 ms soft / 3 ms hard receive budgets and a bounded 1024-item / 2 MiB deferred queue. `src/EtgMultiplayerMod.cs:4866-4910` drains that queue **before** native receive using the same hard deadline and count allowance. The native loop starts at `src/EtgMultiplayerMod.cs:4912`; the exemption at `src/EtgMultiplayerMod.cs:5002` only matters **after** a fresh packet is received. Therefore making poses/end events budget-exempt does not reserve service for them when backlog drain spends the frame's hard budget first.

**Send evidence:** `src/EtgMultiplayerPlayerShots.cs:693-768` sends all eligible ordinary sprite-shot frames every `ProjectileSnapshotInterval` (0.05 seconds), chunked by 20 records; `src/EtgMultiplayerPlayerShots.cs:403-420` has no per-frame work/byte reservation and the wrapper does not propagate send acceptance into a retained retry contract. `src/EtgMultiplayerTransportPolicy.cs:264-267` maps `0x77` and `0x78` to reliable Event traffic; mesh state `0x79` is a different, unreliable State policy. `src/EtgMultiplayerMod.cs:6177-6254` applies explicit congestion backpressure to Bulk, while registered Event traffic reaches adapter send directly. The useful reserved shares and age-based fairness in `src/EtgMultiplayerWorkScheduler.cs:551-563,653-670,689-771` do not prove service for callers that do not use them, and do not reorder receive drain.

**Reachable counterexample (not executed):** prepopulate the deferred queue with admissible nonexempt work such as ordinary-shot frames; make each actual handler consume enough time that three or fewer exhaust the hard deadline; inject a fresh pose/end/control packet into the native receive queue. Each frame starts with deferred work and can exhaust the hard deadline before the fresh packet is read. A finite 1000-item backlog at three handlers/frame implies approximately 334 frames before emptying; **the handler cost and native latency were not measured**. This is a service-order counterexample, not a claim of infinite starvation from a finite queue.

For scale, the ordinary-shot record payload alone offers `52 * N / 0.05` bytes/second, i.e. 1.04 MB/s at N=1000 live shots, before headers, short-shot replay and host fan-out. This is an equation from the format/cadence, **not measured wire throughput**, nor proof that a particular gameplay scenario maintains N=1000. A receiver object cap is not sender/network admission.

**Actual-product test to add:** run the real `PumpReceive` and real send wrappers with a controlled clock/adapter, a populated deferred queue, rejected Steam staging packets, simultaneous bulk and Event sources, and urgent arrivals. Assert physical-dequeue counts, attempt counts, actual age, CPU hard-budget compliance, and a separately specified maximum fresh-service delay. Add arrival/capture/display-age observations so dequeue timestamps cannot hide waiting. Include both UDP fallback and Steam timestamp conversion rather than mixing their semantics.

**Bounded next action:** first enforce an explicit bounded fresh-service reservation or equivalent fair ingress schedule under the existing hard cap; retain count/byte/authorization guarantees. Separately put ordinary-shot state production under a bounded admission/coalescing contract with a reliable birth/end witness and recovery rules. **Do not blindly change all shot frames to unreliable**: a sub-tick shot may otherwise disappear, and Event lane ordering/loss behavior needs a preserved counterexample. No claim is made that native Steam lanes provide or fail to provide any particular fairness; that remains a native boundary.

### R3 — P1 / C+L: explicit floor readiness has no finite post-native-invocation failure settlement beyond the first lobby floor

**Working gates worth preserving:** `src/EtgMultiplayerFloors.cs:349-405` checks destination/mode, epoch/generation, current followed descriptor, actual native loading/generation/player/current-room/input readiness and nonzero layout before explicit recovery readiness. `src/EtgMultiplayerFloors.cs:430-512` gates first-floor lobby Begin and has a 120-second lobby timeout. `src/EtgMultiplayerBossRushFloors.cs:41-99` distinguishes ordinary/custom/Past cursor behavior and validated BossRush mode/flow/prefab. `src/EtgMultiplayerReconnect.cs:157-185` removes only the owned lobby/recovery input locks while probing native input, restoring them in `finally`; do not bypass foreign locks.

**Failure evidence:**

- Once native load is invoked, `clientLoadingFloor` is stored (`src/EtgMultiplayerFloors.cs:774-792`). If `NativeFloorReady(clientLoadingFloor)` remains false, `src/EtgMultiplayerFloors.cs:643-660` merely logs every five seconds and returns. There is no post-invocation attempt deadline, bounded retry, failure state or leave/foyer settlement in this branch.
- The generation-authority wait before invocation is finite, but it is a different phase (`src/EtgMultiplayerFloors.cs:724-772`). The first-floor lobby timeout is not a later-floor deadline. The old follow-load fallback is bypassed when an explicit descriptor exists (`src/EtgMultiplayerMod.cs:2991-2992`).
- `src/EtgMultiplayerLayoutBarrier.cs:317-352` closes **diagnostic logging** after 180 seconds; it does not cancel `clientLoadingFloor`, fail recovery, settle peer readiness or restart. It must not be counted as the missing product timeout.
- `src/EtgMultiplayerMod.cs:2836-2872` cannot satisfy the handshake provider while `clientLoadingFloor != null`/explicit readiness false. `src/EtgMultiplayerRecoveryReadiness.cs:306-351` stays CatchingUp when a domain is not ready; the stage machine is not itself a timed native-load abort.

**Reachable counterexample (not executed):** on generation >=2, accept a valid ordinary/custom/Past/BossRush descriptor, invoke the native load successfully, keep the connection alive, but let the native coroutine never finish, leave an old-room pointer, or retain an unrelated native input lock. `NativeFloorReady` remains false. The client repeats the five-second log without ever issuing Ready or reaching a bounded failed/recovering outcome. A duplicate same-generation descriptor does not reset this into a successful route. This is a liveness failure under an explicitly required fault, not evidence that every ordinary load fails.

**Actual-product test to add:** drive the real descriptor handler → `TickExplicitFloor` → `TickLobbyLoadBarrier` → recovery provider through generation >=2 with scripted native completion evidence and a fake monotonic clock. Separately withhold native-loading completion, room membership, required input, nonzero layout, and a generation-authority snapshot. Show the current post-invoke hang; after repair require either the exact current readiness conjunction or an explicit bounded error/return-to-foyer/recovery outcome, never timer-based success. Repeat for ordinary, custom, Past, BossRush, late join and already-standing resume; do not infer all routes from one fake scene.

**Bounded next action:** introduce a descriptor-namespace/attempt-bound native-load deadline and explicit terminal failure/recovery policy after invocation; invalidate it on new floor/epoch/owner/world and release only owned locks. Record a finite readiness evidence record (descriptor, native world/dungeon identity, scene/index/mode, player/current-room membership, owned-lock probe, layout identity, observation time), not a success bit synthesized from a timeout. Foreign locks or missing evidence must fail closed.

### R4 — P1 coverage / C+G: item/synergy-owned objects are intentionally outside the companion/weapon presentation census

**Confirmed producers and admission holes:**

- `src/EtgMultiplayerCompanions.cs:286-338` enumerates `player.orbitals` as `PlayerOrbital`, explicitly skips `HoveringGunController` (`src/EtgMultiplayerCompanions.cs:302-309`), requires `SourceItem` plus a positive item identity and exact item/orbital association (`src/EtgMultiplayerCompanions.cs:311-319`), and separately enumerates actor companions. It does not enumerate the `PlayerOrbitalFollower` trail-orbital family through that path.
- Native `decompiled/OrbitalSynergyProcessor.cs:37-47` instantiates `OrbitalPrefab` **or** `OrbitalFollowerPrefab` and initializes the owner without assigning `SourceItem`; `decompiled/OrbitalSynergyProcessor.cs:61-69` rebuilds on floor load, and `decompiled/OrbitalSynergyProcessor.cs:83-103` activates it from a Gun/PassiveItem owner and synergy condition. Thus its ordinary orbital fails the inspected `SourceItem` admission and its follower is outside the enumerated collection.
- Native `decompiled/OnActiveItemUsedSynergyProcessor.cs:41-69,80-121` responds to the actual active-item/synergy condition, instantiates `Global Prefabs/HoveringGun` and calls `Initialize(currentGun,lastOwner)`. `decompiled/HoveringGunController.cs:77-112` builds the separate visible gun/shoot point, may insert itself into `owner.orbitals`, and registers firing/dodge callbacks. The presentation lane explicitly skips that type. `src/EtgMultiplayerWeapons.cs:731-789` describes the held `CurrentGun`, not every additional hovering gun instance.

**Counterexample/witness to obtain:** equip a real catalog entry with `OrbitalSynergyProcessor` and activate its required synergy; observe owner-bound `SourceItem == null` orbital or follower creation, then inspect the actual companion census/wire and remote objects. The native producer/admission mismatch is confirmed; the precise serialized item IDs and an in-game visibility witness were **not independently enumerated or run** here. Similarly trigger the active-item hovering-gun producer. These are concrete required-family gaps, not a claim that every synergy or every active item is absent.

**Actual-product test to add:** invoke the native-producing component/registered capture seam for a retained catalog witness, then actual companion/owned-object enumeration, builder, admission, apply and disposal. Assert separate identities for held gun and each spawned gun/orbital/follower, native ownership versus display-only ownership, replacement/pool generation, source removal, floor reconstruction and recovery. Count native gameplay callbacks independently and require zero client-authoritative duplication.

**Bounded next action:** classify one exact source identity family first (for example `OrbitalSynergyProcessor` regular orbital versus follower) and give its actual spawned instance a typed owner/floor lease and capture contract. Do not fill this by treating all owner children as companions, fabricating a `SourceItem`, or replaying native callbacks on the receiver. Keep hovering guns, item summons, active effects, passive overlays, synergy transformations, beams and ordinary projectile visuals as separate census rows until joined to their real source/resource/termination rules.

### R5 — P1 coverage / C+G: disabling callback authority does not supply all VFX; a Phantom Agunim attack has no identified charge-loop/end route

**Concrete native producer:** `decompiled/PhantomAgunimNonReflect1.cs:70-109` waits, calls `aiAnimator.PlayVfx("hover_charge_loop")` at line 75, fires repeated bullet rings, then stops the loop and plays `"hover_charge_end"` at lines 96-97; forced termination stops the loop at line 106. This is a separate visible lifecycle from a body frame or the resulting projectile sprites.

**Current product boundaries:**

- Replica simulation is intentionally disabled for all but a small visual-safe MonoBehaviour allowlist (`src/EtgMultiplayerMod.cs:2358-2376`). Body application calls `SetSprite`, not gameplay/native animation events (`src/EtgMultiplayerMod.cs:3896-3924`). Therefore the remote native attack script is not an implicit fallback.
- Generic boss-child replication is gated by a named/type whitelist (`src/EtgMultiplayerBossChildren.cs:59-70,388-403,499-506`), which does not admit this actor family; it is not whole-hierarchy coverage.
- Charge capture dispatch is typed: Beholster, Up/Down, Cannonbalrog eyes and Mimic intro paths (`src/EtgMultiplayerBeholsterCharge.cs:51-60,137-146,191-239`), with exact-resource muzzle/eye additions in `src/EtgMultiplayerMeduziMuzzle.cs:21-30,45-80` and `src/EtgMultiplayerCannonbalrogEyes.cs:11-30,69-87`. Scoped live-source searches found no PhantomAgunim/Agunim/hover_charge capture/apply family.

**Counterexample/witness to obtain:** resolve the live Phantom Agunim attack's nonempty serialized `hover_charge_loop`/`hover_charge_end` VFX resources and observe that attack on the host. The inspected client can receive body/projectile data without a route for the loop/start/end/forced-end VFX instance. **The missing producer route is source-grounded; actual resource selection, visibility and in-game reproduction remain unverified.** Do not describe a guessed asset appearance or assert native closure.

**Actual-product test to add:** preserve the exact actor/bank/AIAnimator VFX resource witness; trigger the actual attack capture seam, encode the actual typed instance, receive/apply, then normal stop and `OnForceEnded`. Assert loop lifetime, end instance, current owner/pool/world identity, material/transform/particle semantics and no native bullet/audio/gameplay callback replay. Test both normal completion and interruption before the first complete frame.

**Bounded next action:** add a typed presentation-only capture for this specific native VFX family after resource identity enumeration, including normal and forced termination and pooled replacement; reject ambiguous resources. This must not become an unrestricted `AIAnimator.PlayVfx` replay RPC. Native `decompiled/AIBulletBank.cs:319,390-392` also spawns nonempty muzzle pools during projectile creation: the Meduzi-specific capture is not evidence that all such banks are covered.

## 3. Four-group coverage and gate matrix

**Gate definitions:** D = final independent mechanism denominator/census; P = current actual capture/wire/apply/termination/recovery contract; F = ten-fault actual-product evidence tied to current input identities; N = finite authorized native boundary evidence. “Partial” records inspected implementation, **not a passed acceptance gate**. Source-only review cannot pass F or N.

| Group | Published v44 status (unchanged in final v45 check) | D | P — current source finding | F | N | Result |
|---|---|---|---|---|---|---|
| clock-and-budget | implemented-representative-regression | Open: per-channel clock/producer/queue map not final | Partial; enemy arrival/history correction present, R1 shot dequeue-age and R2 ingress/send fairness unresolved | Published representative regressions only; current full fault/fairness matrix open | Transport lane/latency/causality unmeasured | **OPEN / R1,R2** |
| lease-aware-visual | implemented-representative-regression | Open: all spawned/detached/material/mesh/particle/trail families not joined | Typed current families have substantial leases; R5 producer gap; full pool/owner/world coverage unproved | Family-specific published counts are not all-family evidence | Actual native resource/geometry/lifetime comparisons open | **OPEN / R5** |
| floor-readiness | implemented-coordinator-reviewed-offline | Open: route/prerequisite/unique-object evidence beyond shared gates | Explicit gate and BossRush routing present; R3 lacks finite post-invoke failure settlement | Representative offline routes/regressions, not every native route/fault | Finite native readiness evidence not produced by this review | **OPEN / R3** |
| owned-presentation | partial-regression | Open: item/synergy/projectile taxonomy unfinished | Stronger held-weapon/companion leases exist; ordinary shots violate namespace; R4 families omitted | Existing held-gun/companion checks do not cover ordinary shots/all owned families | Native visual/side-effect ownership not closed | **OPEN / R1,R4** |

The closeout-v44 rows for these groups retain clock remaining-1/2 OPEN, lease remaining-1/2/3 OPEN, floor remaining-2 OPEN, and owned remaining-2/3 OPEN; the verified-offline subrows do not override these obligations. Current progress still has zero terminal independent mechanisms.

### Full required-mechanism coverage/unknowns (not representative completion)

| Required mechanism surface | Actual inspected route / current boundary | Coverage or missing gate |
|---|---|---|
| Clock domains: sample → send → transport arrival → queue → dequeue → apply/history → display | `src/EtgMultiplayerMod.cs:3443-3558,4642-4645,4829-4879`; per-lane map below | Enemy history uses arrival; shot lane uses dequeue; capture-clock visibility for many typed frames remains an explicit unknown. |
| Receive count, bytes, SDK attempts, malformed/stale ingress, fresh-service budget | `src/EtgMultiplayerMod.cs:4587-4600,4841-5130` | Accounting/caps and reauthorization exist; R2 exposes missing service-order bound. |
| Producer cadence, send byte/admission budget, Event/State/Bulk recovery/fairness | `src/EtgMultiplayerTransportPolicy.cs:264-267`; `src/EtgMultiplayerWorkScheduler.cs:551-771`; `src/EtgMultiplayerMod.cs:6177-6254` | Shared scheduler is not universal. Reliable ordinary snapshots require their own bounded contract and native lane gate. |
| Animation body frame, held gun/hand, shadow/silhouette, flips/height/color | `src/EtgMultiplayerEnemyVisuals.cs:367-411,541-611,658-731,808-864`; `src/EtgMultiplayerMod.cs:3896-3924` | Visual stack is distinct from native animator callbacks and attached VFX. Every clip/material/event variant is not classified. |
| Callback authority versus cosmetic event lifecycle | Replica freeze and direct sprite application above; `decompiled/PhantomAgunimNonReflect1.cs:70-109` | Deliberately no client simulation; missing VFX must be captured, not restored by enabling attack/event callbacks. R5. |
| VFXPool selection, nested capture, used/null slots, actual post-spawn transforms, pooled replacement | `src/EtgMultiplayerMeduziMuzzle.cs:45-129`; `src/EtgMultiplayerCannonbalrogEyes.cs:11-87`; typed charge routing | Exact owner/pool/pre/post capture and replacement exist in specific families; arbitrary pool modes/assets and all capture sources remain open. |
| Intro/death retained actor/owner leases, exact room/world/floor lifetime, terminal provenance | `src/EtgMultiplayerDragunIntroTransport.cs:43-145`; `src/EtgMultiplayerDemonWallDeathTransport.cs:28-94,152-216`; `src/EtgMultiplayerBashelliskDeathTransport.cs:33-118` | These typed lanes check current world/owner/terminal and dispose retained visuals; they do not cover every intro/death/room transition. |
| Particle state and autonomous modules, material ownership, whole-frame application | `src/EtgMultiplayerCannonbalrogSmokeTransport.cs:36-92,163-188`; `src/EtgMultiplayerCannonbalrogSmokeVisual.cs:18-140` | Typed smoke waits for atomic state, validates current actor/room, disables autonomous simulation, applies sampled particles and disposes. Native SetParticles equivalence remains open. |
| Trail history/geometry/UV/color/material, detachment and post-owner tail | `src/EtgMultiplayerMineFlayerTrailCapture.cs:50-107,190-218`; `src/EtgMultiplayerMineFlayerTrailResources.cs:12-70`; `src/EtgMultiplayerMineFlayerTrailTransport.cs:35-92,151-170`; `src/EtgMultiplayerMineFlayerTrailVisual.cs:19-85` | Specific bounce-projectile trail captures actual mesh after native update and leases exact projectile/state/owner; this does not establish every detached trail or material. No generic tail-loss bug is claimed. |
| Mesh beams, warning/reticle/charge and arbitrary child/resource families | Dedicated routes exist; current charge/generic-child whitelist inspected | Mimic/Beholster/Statue and historical representative counts are not full-family current verification here. Resource joins, transformed geometry, overlap, terminal and recovery remain per-family gates. |
| Floor descriptor, generation authority inputs, scene/index/epoch/floor, custom/Past/Rush destination | `src/EtgMultiplayerFloors.cs:191-405,615-795`; `src/EtgMultiplayerBossRushFloors.cs:41-99` | Explicit routes exist; hidden prerequisites and unique destination objects need concrete native/census witnesses, not scene-name equality alone. |
| Layout agreement, peer Ready, native readiness, late join/resume and failure settlement | `src/EtgMultiplayerLayoutBarrier.cs:62-145`; `src/EtgMultiplayerFloors.cs:430-512,643-697,797-825` | Layout mismatch can abort; already-standing resume avoids unnecessary reload. Missing post-invoke failure bound is R3; readiness evidence identity is not a full native proof. |
| Recovery baseline/domain publication and gameplay authority | `src/EtgMultiplayerMod.cs:2803-2872`; `src/EtgMultiplayerRecoveryReadiness.cs:275-351` | Current baseline namespace and explicit-floor gate corrected; registered providers are handshake, income and live-coins. A Ready stage is not proof every visual/item/life/world domain has installed. Other domains require their own demonstrated gates. |
| Held weapon definition/sample identity, body/owner/floor lease, construction cleanup and render suppression | `src/EtgMultiplayerWeapons.cs:492-615,658-789,791-1008`; `src/EtgMultiplayerPlayerPresentation.cs:126-278` | Origin/body/descriptor checks, draw-ready gating, sprite/resource rejection and cleanup are present. Held gun success is not an extra hovering gun or all item presentation. |
| Companion actor/orbital ownership, wire order, orphan grace, presentation-only construction | `src/EtgMultiplayerCompanions.cs:657-713,842-957,999-1071` | Inner owner/floor admission, exact peer cursor, deferred cleanup and disposal exist. Follower position approximations and animation semantics remain separate from callback suppression. |
| Active items, passives, synergy effects/transformations, summoned/extra guns, orbitals/followers | Native producers and current skip/admission in R4 | Required taxonomy/instance identity/lifecycle incomplete. MicroCucco and other summons are not declared universally absent without cross-checking their dedicated effect routes. |
| Ordinary sprite projectiles: birth, charge/module variants, short-lived replay, relay, end, owner/floor | `src/EtgMultiplayerPlayerShots.cs:173-215,274-420,503-682,693-841` | Descriptor resolution and atomic frame validation exist, but missing owner/floor lease and dequeue-based expiry are R1. |
| Beam/ribbon/mesh projectiles and special item/synergy projectile resources | Ordinary shot capture excludes beam; mesh lane is separate (`src/EtgMultiplayerPlayerMeshes.cs`) | No promotion from ordinary sprites to all beams/meshes. This review did not close mesh geometry/resource/termination or every item-generated projectile family. |

### Per-channel clock/domain map (not an audio/pose re-review)

| Channel/stage | Current observation | Boundary / fault obligation |
|---|---|---|
| Player pose | `src/EtgMultiplayerSession.cs:503-556` uses pose-gate `renderTime`; `src/EtgMultiplayerProtocol.cs:920-964` maps source ticks/render watermark | Preserve separate source/render-domain mapping; prior pose review owns correctness claims. Do not replace with a generic arrival-time fix. |
| Enemy pose | `src/EtgMultiplayerMod.cs:3446,3547,3558` uses `SampleArrivalTime()` for history and lastPacket; display samples history in `src/EtgMultiplayerMod.cs:3057-3067` | Original audit F08's history-now mismatch is repaired in current source; source capture tick/true wire latency is still not supplied by this lane. Preserve minimum spacing. |
| Enemy projectile / player mesh receive freshness | `src/EtgMultiplayerProjectiles.cs:846`; `src/EtgMultiplayerPlayerMeshes.cs:555` use `SampleArrivalTime()` | Records a receipt-age convention, not proof all geometry/interpolation/lifecycle contracts match. |
| Ordinary player shot | `src/EtgMultiplayerPlayerShots.cs:513,557,566` uses dequeue unscaled time; display blend/TTL in `src/EtgMultiplayerPlayerShots.cs:789-821` | R1/R2: queue wait is hidden by fresh apply time, and floor/owner lease absent. |
| Companion animation/orbit | `src/EtgMultiplayerCompanions.cs:764,1110-1176,1203-1258` uses local scaled/Unity time and clip extrapolation | Not an authority sample-clock replay; pause/slow-time/backlog and wrap-mode semantics need separate witnesses. |
| Steam versus UDP arrival | `src/EtgMultiplayerMod.cs:4829-4838` maps SDK timestamps into local stopwatch clock with finite checks; fallback is dequeue-now | UDP fallback cannot measure pre-dequeue/kernel wait; do not label it true transport arrival or compare raw clocks directly. |
| Typed smoke/trail/intro/death lifetimes | Scoped assemblers, local expiry/freshness in the transport files listed above | Need one declared sample/send/arrival/apply/display/terminal clock contract per family; local expiry alone is not finite transport latency evidence. |

## 4. Ten-fault actual-product test proposal — not run

Each row must start with a **real catalog/source witness and current product entrypoint**, retain the before failure, and assert visible state **and** independent gameplay authority. Unit models of a key/clock/helper are supporting evidence, not replacements for actual capture/builder/handler/relay/render/dispose execution. Use offline exact product seams where available; reserve native-resource/renderer/SDK assertions for a separately authorized finite native probe. Do not launch a game merely to fill this table.

| Required fault | R1/R2: actual shot transport/pump oracle | R3: actual floor/recovery oracle | R4/R5 and typed visuals: actual capture/apply/termination oracle |
|---|---|---|---|
| **乱序 / reordering** | Deliver actual frame B, end B, then frame A across host relay; no resurrected key, old age retained; fresh urgent ingress meets defined service bound despite deferred FIFO pressure. | Reorder descriptor, native evidence and Ready; only current namespace may publish. | Reorder loop/start/frame/end and owner descriptor; no wrong generation draw, retained pending has finite bound. |
| **丢失 / loss** | Lose one frame and then an end; maintain short-shot birth witness and bounded disappearance/recovery, not indefinite reliable replay backlog. | Drop descriptor/authority/layout/Ready individually; retry within the correct phase or explicitly fail, never force Ready. | Drop first/last/chunk; incomplete frame must not partially draw, terminal/freshness/recovery closes abandoned effect. |
| **冲突重复 / conflicting duplicate** | Same owner/floor/id/sequence with different descriptor/geometry: no partial mutation or relay promotion; genuine identical duplicate idempotent. | Same descriptor/baseline identity with differing destination/layout cannot replace admitted evidence. | Same resource/generation/revision with different pool path/material/particle data rejects atomically; gameplay callback count unchanged. |
| **回绕 / wrap** | Exercise sequence and ID boundary using actual serializer, owner replacement and bounded tombstone lifecycle; test zero and half-range ambiguity policies. | Floor/epoch/attempt counters at boundary require defined rejection/reset, not stale descriptor success. | Overlapping pool generations and source-ID wrap cannot attach old frame/end to a fresh borrow. |
| **过期 / expiry** | Hold real packet across TTL before dequeue; apply must not refresh an already-expired observation; retained terminal must prevent later resurrection. | Native post-invoke deadline expires into failure/recovery with no fabricated readiness; old evidence observation cannot extend a new attempt. | Expire pending owner/resource mapping, loop freshness and detached tail separately; no late draw or leaked material/mesh after close. |
| **预算饱和 / budget saturation** | Fill deferred queue to its count/byte bound, mix Event/Bulk/pose and rejected SDK receives; preserve hard CPU limits and measurable fresh-service/send admission bounds. | Load progress/Ready retries under congestion must preserve failure deadline and priority; no “timer elapsed = loaded.” | Saturate chunks/capture caps; no half-frame draw, unbounded retained ownership, or end events silently starved. |
| **池化复用 / pool reuse** | Reuse the exact native projectile reference after despawn under a new generation/owner; late old frame/end cannot mutate it. | Reused PlayerController/Dungeon references cannot substitute for current attempt/world evidence; exact owned locks only. | Reuse exact VFX/mesh/particle object during nested capture and after exceptions; finalizer restores scope, previous borrower cannot reclaim the new effect. |
| **owner 消失 / owner disappears** | End then disconnect A; allocate B to A's seat and create ID 1; B visible, A retired, third player unchanged; verify host relay preserves original owner. | Remove peer/player while awaiting native/layout evidence; cancel exact attempt, no Ready or leaked input protection. | Drop item/gun/actor during spawn/apply and after detach; honor independently specified tail lifetime, retire owner-bound callbacks and view once. |
| **换层 / floor change** | Hold valid `0x77/0x78`, clear N and enter N+1, then deliver; no new-floor visual or tombstone mutation. | Test ordinary/custom/Past/Rush/hidden-route witnesses, duplicate/old descriptors and native failure on >=2; current layout/world only. | Hold old floor loop/trail/mesh chunks through world replacement; no old actor/resource lookup fallback or material survivor. |
| **恢复 / recovery** | Same-participant reconnect versus replacement participant; install only current baseline/owner floor, discard stale replay, preserve short-shot/end semantics after catch-up. | Exercise already-standing resume, true reload, late join and domain reentrancy; same baseline identity, finite missing-domain failure policy. | Restore only currently live owner-scoped effects; no double intro/end/animation/gameplay callback; show orphan/resource mapping recovery or explicit bounded absence. |

**Minimal first acceptance batch:** R1 ordinary sprite frame/end/host relay plus the existing companion/held-weapon nonregression witnesses; run all ten rows against these real functions and bind results to the amended source/protocol hash. Only after a demonstrated before failure and after pass should protocol/checkpoint closure be proposed. R2 must independently preserve the current physical receive/attempt accounting cases; R3 must independently demonstrate a generation>=2 timeout failure, not merely the original first-lobby gate. No “all mechanisms” claim may be made from this first batch.

## 5. Hypotheses and exclusions — do not promote into confirmed native bugs

1. **Companion clip semantics:** `src/EtgMultiplayerCompanions.cs:1203-1258` does not reproduce all native wrap semantics: LoopSection requires `loopStart`, and RandomFrame should stop on the chosen frame, while the inspected extrapolator can advance it. Compare `decompiled/tk2dSpriteAnimationClip.cs:7-25` and `decompiled/tk2dSpriteAnimator.cs:631-635,848-859`. The function mismatch is source-visible; an admitted companion resource using these modes was **not established**, so actual product reachability remains H. Confirm with a real clip resource, not a fabricated generic animator test.
2. **Readiness finite values/world cache:** `src/EtgMultiplayerFloors.cs:379-405` does not explicitly validate finite position/velocity or bind its success to a captured dungeon instance; `src/EtgMultiplayerLayoutBarrier.cs:62-77` caches nonzero layout by epoch/generation. A native NaN/stale-world readiness witness is not established. Treat as required finite-evidence tests, not observed false Ready. The independent live native-readiness gate is already present; do not revive the older cached-hash-only claim.
3. **Visual room departure and detached tails:** some typed receivers retire owner/room leases when observer eligibility ends. Re-entry/despawn-tail failure needs a legitimate native route and an exact lifecycle witness. In particular `decompiled/ProjectileTrailRendererController.cs:42-65` and `decompiled/Projectile.cs:2954-2956` clear the native trail on despawn and have a distinct graceful stop while alive; therefore “MineFlayer loses a native detached tail on every despawn” is **not** a supported finding.
4. **Lower-priority casing asymmetry:** `src/EtgMultiplayerPlayerShots.cs:582-590` excludes `slot <= 0` in `SpawnRemoteFireCasing`, although host is slot 0. This is a source asymmetry worth a host/client casing witness, not the selected primary batch and not proof all firing VFX are absent.
5. **Do not re-report repaired historical failures:** current enemy history uses arrival; recovery compares the current baseline instead of a default; explicit floor readiness gates lobby Begin; held-gun draw-ready state is reasserted through presentation. Historical before/after tests document those repairs, not whole-goal completion.
6. No causality assertion about current stutter/bandwidth/native rendering is made. No native event callback was enabled, and audio event-position/pose findings are not duplicated. SDK lane capability, particle/mesh equivalence, full resource identity joins and finite native two-peer behavior remain explicit open boundaries.

## 6. Exact observed input identities

**Hash method:** native PowerShell 7 `Get-FileHash -Algorithm SHA256`, no generated manifest/cache. Observation window **2026-10-10T20:03:40.9867141+08:00 – 2026-10-10T20:03:41.0587176+08:00**. These are identities of the actual live inputs used/cited, **not a frozen whole-repository build**, and not a claim that historical audit outputs replay against concurrent coordinator edits. Paths below are exact relative-to-root paths except explicitly absolute inputs; sizes are bytes. Original audit/census identities identify scope evidence only, not current source completeness.

### Scope and published evidence

| Input | Bytes | SHA256 |
|---|---:|---|
| `..\AGENTS.md` | 6485 | `CEDEFC98F91149E95134DC1E3508507120F5D70779A770B94F8CAD0FF5EE41E4` |
| `local\sync-implementation-20261009-084000\goal-continuation-v43-20261010-162936.txt` | 17862 | `00F41A9F4F3CBD383E4B509A58F2A791E0921AA6C8C2DDD5957F311D8F227D5B` |
| `local\sync-implementation-20261009-084000\goal-continuation-20261009-220005-963.txt` | 22342 | `9BF73646E89C25A7D254826DB381171F5A2DE8E94D4A5D3F3C5DCB9A3E498CC4` |
| `C:\Users\17559\AppData\Roaming\orca\codex-runtime-home\home-bili\attachments\4e40f26d-83a5-42bc-8c30-3a8c3759124f\pasted-text-1.txt` | 7266 | `AE21A1526C57ACBF4A699F3A1FE14F67926634E3767B7418F888B02BEFA5E174` |
| `C:\Users\17559\AppData\Roaming\orca\codex-runtime-home\home-bili\attachments\0622db83-df83-4876-a711-373a86a20085\pasted-text-1.txt` | 8802 | `FA209EFD26ED2499D8B019BDD291E74B5D599B5B75C83FC278D69FBD2B09C099` |
| `tools\sync_implementation_progress.json` | 182772 | `87EE8FAEEF362E88AB74DE7D9E7056FEFCEED88247D995060A98A136127BA6F2` |
| `local\sync-implementation-20261009-084000\matrix-v44.json` | 437228 | `99DD04FAC8B9C2A054A4FE8815C3D4F3F246076555AFE3BFB28EE621B311C05E` |
| `local\sync-implementation-20261009-084000\eight-group-closeout-v44.json` | 14736 | `1030FE29A812B0E34A9429140440DC05BC5C1D8401DCE7B177D6465E8B652917` |
| `local\sync-implementation-20261009-084000\full-inventory-20261009-130743-091\index.json` | 484729 | `F149D04FEFA7A2A64F585C64DF7896936DA696E47EE5D3E9C8292D0B6297B68E` |
| `local\sync-audit-20261009-000500\summary.txt` | 11271 | `3C1D7877D6BC7C210E084A9783D3BFFDECC5A076B4A36418427B3809EBB7D9E5` |
| `local\sync-audit-20261009-000500\mechanisms.json` | 1333422 | `6A9CDC19409541B3444339E16B756BC34A8A77BEAD22FCAAC430DD5DD381183D` |
| `local\sync-audit-20261009-000500\test-plan.json` | 180612 | `1C4718EE7F9106B0EB380B08F341F187821F74AF1114BD3A3516F87723CCCC89` |
| `local\sync-audit-20261009-000500\timing-budget.json` | 92029 | `DB2598C9609F5BC1513D188FB97FA84912908EF27077027F7568E2AF7D657175` |
| `local\sync-audit-20261009-000500\findings.jsonl` | 22525 | `C5FCE10F430A1BBAFD2EB8722C2FB6AC5554366F0CE63D2E1F21265B0D53370B` |
| `local\sync-audit-20261009-000500\reviewed-coverage.jsonl` | 78619 | `B023B158289D73526125BB2CD3EBE9B29DE043B5D0A2C73F794C0CE2F69A7A68` |
| `local\sync-audit-20261009-000500\index.json` | 10961 | `8CD7A3F2CB900B27A373EBB34FA74BA7FD632D2E7E49FAFBC29E41913EE593C1` |
| `local\sync-audit-20261009-000500\audit-validation.json` | 118378 | `645E18706AA2C0AB3144B26FB2D416D4BD6E8E873EA588B287DFACB31A008B5D` |

### Final handoff drift observations (separate from primary input table)

The original progress bytes above were read and hashed at 20:03, before the coordinator publication; they are not overwritten here with a later identity. At **2026-10-10T20:10:17.7688375+08:00**, the updated progress was observed; at **2026-10-10T20:10:42.2235152+08:00**, the new matrix was hashed. Only bounded completion/group-status fields were reconciled; this is not replay/acceptance of the new audit.

| Input / observation | Bytes | SHA256 |
|---|---:|---|
| `tools\sync_implementation_progress.json` — final observation, modified `2026-10-10T12:08:40.5260721Z` | 191248 | `33C88FC1382AE28F2AFEE022651F4AECDD6850940C65B2F085DCC25222B5E875` |
| `local\sync-implementation-20261009-084000\matrix-v45.json` — final metadata/completion/status reconciliation only | 462089 | `0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6` |

### Current product sources

| Input | Bytes | SHA256 |
|---|---:|---|
| `src\EtgMultiplayerMod.cs` | 444752 | `97BE22C5866ABCB7AF45A495D2AFC1E1EEAE3D7D6F883A3744694A7DEEA96F71` |
| `src\EtgMultiplayerFloors.cs` | 46916 | `0BE266A64E81682E5EC3D44941F9EB3200111ADA0C632958345CD17572982A1F` |
| `src\EtgMultiplayerLayoutBarrier.cs` | 22025 | `B1F5FBAB66970390ABEAB584756991F4B9062C9A8BFAC3A492566C6FF5B527BF` |
| `src\EtgMultiplayerReconnect.cs` | 34658 | `8F88445042262B1989B5097DDED4673F69EBC92E6530A3839898792DD7906EB5` |
| `src\EtgMultiplayerRecoveryReadiness.cs` | 17800 | `B62A353D8AD601E14E667AA5A7BFE6825B0E668956662D8CF36F374812467CEE` |
| `src\EtgMultiplayerBossRushFloors.cs` | 5380 | `EFF6B95277C38F660E2B6702FFD9C3242C1800003BE009C3BA5B8CC7B453DDF2` |
| `src\EtgMultiplayerWorkScheduler.cs` | 56892 | `73BB39037CFC1CB93B07E3B8999CA15A4194181414655BD4F6EB6AD71230DCA3` |
| `src\EtgMultiplayerTransportPolicy.cs` | 36766 | `47D6E4C59CCBF1836DCE6840158157BE8CD8C12C3F82D4C1209EDE983F60C5AB` |
| `src\EtgMultiplayerWorld.cs` | 86964 | `8DBF1B8EF03B5399A05DEDF409E5293F4754CEEA08EB164657FBF8EEBF727C2C` |
| `src\EtgMultiplayerProtocol.cs` | 87330 | `C0E173E9BA1FB0209B6E30D4401E70AA8A0BBCA741F2B8F2BA6A1330C7959BDC` |
| `src\EtgMultiplayerSession.cs` | 56049 | `663A03CC959E644C42047E2FB76C03F7782A42EEEABAEB0DF0009BE9A05DAFF0` |
| `src\EtgMultiplayerIdentity.cs` | 27552 | `4D2C490BD2FBB3C29650DF6397CAC940DA46700546FBCF9DEFA43E3FCBAFF189` |
| `src\EtgMultiplayerPlayerShots.cs` | 53881 | `1CFC9EFF19B17C8074824ADFDEAB0F58EFCAACD698B8FF57A536604E4FBF5700` |
| `src\EtgMultiplayerPlayerMeshes.cs` | 55856 | `4627C4D5BFDB9EE4530A626EEB50A30091E80DA6F27E69455A7D5DD25F29E4D9` |
| `src\EtgMultiplayerProjectiles.cs` | 79032 | `111280EE44A0A9AC9BCCBDFF298F7CA6CCB11A20F4B548B97B547C7896726368` |
| `src\EtgMultiplayerCompanions.cs` | 76791 | `2610B0CCB3034741EB141FFE12E2D1904CE2580B26D678A4BAFBBE9F50FF62CD` |
| `src\EtgMultiplayerCompanionsWire.cs` | 19862 | `D5AC8BACDAB2B4DB524BDDCC88856FD4FCBC4AC6F58543A19A44CC11C815FE04` |
| `src\EtgMultiplayerWeapons.cs` | 65584 | `3834A7942018C03423A368CF98E727612167A834F62160B2797DBA5938899280` |
| `src\EtgMultiplayerPlayerPresentation.cs` | 21788 | `AE737ABEDEA4ED4FC10BA1600866BC99927AE8278DCAF8D5A162E0BC82CF46FD` |
| `src\EtgMultiplayerEnemyVisuals.cs` | 86539 | `BF459FF2E295F97D8D031A314C84481C2D8EB5F6990BE3145D744F2EE9DE54EF` |
| `src\EtgMultiplayerMeduziMuzzle.cs` | 7791 | `CEACAE2B45655E61550F99871D0485D914D8101EBC7D37543B3AECA8015D99D2` |
| `src\EtgMultiplayerCannonbalrogEyes.cs` | 4748 | `37A8FBDB6798339831DF4A510338F97843DCC9CE55F6D1D8D4E4AFEBCFA06DAB` |
| `src\EtgMultiplayerBeholsterCharge.cs` | 20203 | `0797CB1348B6C2E9A547FA0AA9491813CADB198B5EFFF671438CDCBD9C7867DF` |
| `src\EtgMultiplayerCannonbalrogSmokeTransport.cs` | 8897 | `85E7E17A9E3EC816BD23DE4D121D1620E7FC6525D71D61C4D35944EDE582B8A5` |
| `src\EtgMultiplayerCannonbalrogSmokeVisual.cs` | 7335 | `E4F3586139BE175144EAAE7C565B6BAFF1ECA2BDED65AA02BB1FA818D513CCCB` |
| `src\EtgMultiplayerMineFlayerTrailCapture.cs` | 10434 | `C6034EA2E2EED43ACD7B3C0C30F73ABEBDDC151123A9E30354366FE4EAA637CC` |
| `src\EtgMultiplayerMineFlayerTrailResources.cs` | 4644 | `7C45460EA17F05E9483333075E5AD2F9A67D5DC3967C4A7B701EBCCA3F38BFCB` |
| `src\EtgMultiplayerMineFlayerTrailTransport.cs` | 9143 | `E0F46EF09F5D6A90F39EF65E72B696C98B6AD2FB690072BD00434D9E0F825685` |
| `src\EtgMultiplayerMineFlayerTrailVisual.cs` | 3306 | `10DFFA4BF65218C0B381BA2DF6EB689DE202ACAFD36C51F057602976440E10FE` |
| `src\EtgMultiplayerBashelliskDeathTransport.cs` | 7646 | `964EA97B1A2F25582794DACC0E61A1E75E7A94331CD42EE661A7CA22744EB731` |
| `src\EtgMultiplayerDemonWallDeathTransport.cs` | 10536 | `E4A85A05F45CA017676B3F026781D09BEAE9164C0137E4760773A73F3B0B9C8C` |
| `src\EtgMultiplayerDragunIntroTransport.cs` | 8730 | `77FBA36072C61F8D801821E02DE4280DE79821C8D36D5FD232F2C9C9F7FDE2A0` |
| `src\EtgMultiplayerBossChildren.cs` | 35958 | `2098EC604A1DE8B9D483A19AE40E99E09E360F37FB2297C73E3628E12F266C81` |

### Read-only native-source witnesses

| Input | Bytes | SHA256 |
|---|---:|---|
| `decompiled\OrbitalSynergyProcessor.cs` | 2701 | `ECA0564C18ECD89DDD0521E739C19F35F63D2F5C5BE624F752494A896D01EA9D` |
| `decompiled\OnActiveItemUsedSynergyProcessor.cs` | 4018 | `A05A886D049638419E54572340B661FFD2809A3CE94E5D6BA8B5D0D9F9EB8A87` |
| `decompiled\HoveringGunController.cs` | 15126 | `EF5DAFAC6B97B0C087B293500AFB6797988BA200E3A9205C6381F4307F43AD7B` |
| `decompiled\PhantomAgunimNonReflect1.cs` | 2945 | `DAB49E188892C4B9B54D14551C4B90AC5DFCB5B8B8986EEB16565F2FDE8CFFAF` |
| `decompiled\tk2dSpriteAnimationClip.cs` | 1869 | `A66226577D3132272AE7C1388CAAA857589B4578F8148CC8933DC50B47C316CF` |
| `decompiled\tk2dSpriteAnimator.cs` | 30374 | `1014FDFA619CFB4C581E2C441F91FBC2D1F0E51B42A844CDE62B209C39027009` |
| `decompiled\AIBulletBank.cs` | 20306 | `710DF962AC730E9A2550C796A34260D0D884F9136049785395BD8294A8741547` |
| `decompiled\ProjectileTrailRendererController.cs` | 2449 | `015E97A106895627E5D84D4C4029CD2737C7CD891B7F29ADDB232ABA2B5D5C81` |
| `decompiled\Projectile.cs` | 97186 | `7205547FF81538142A368C139F5495D831C05BE26A82C29830828C6D6D6DED20` |

## 7. Handoff and storage boundary

Deliver this report only; no implementation or acceptance gate is advanced. Recommended order: **R1 ordinary-shot lease/expiry → R2 fresh ingress and bounded producer service → R3 finite native-load failure settlement**, with R4/R5 census/resource-witness work queued as distinct typed presentation batches. Retain all failure witnesses and exact amended source/protocol/result identities when those future batches are authorized; keep native closure, all-family census and callback authority independent.

No temporary artifact or regenerable cache was created by this worker, so there is no disposable workspace output to remove. This report is the required durable audit dependency, not cleanup material.
