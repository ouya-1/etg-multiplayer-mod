# Independent product review — authority, recovery, transactions, goop

- Review date: 2026-10-10; source identity sampling: **20:05:19 +08:00**.
- Project root for every `src/`, `tests/`, `tools/`, `decompiled/`, and `local/` path below: **`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`**.
- Ownership: **authority-events, recovery-namespace, transaction-result, goop-authority**.
- Result: **four actionable, source-derived product findings; no product completion claim**. All counterexamples and proposed regressions below are **UNEXECUTED** in this review. Native failure frequency, game behavior, and native performance were not measured.
- Operations: read-only investigation using supported CodeGraph exploration before current-source inspection, bounded source reads, and structured PowerShell 7 summaries. **No product/test/tool edits, build, test, game/native launch, Sandbox, deployment, deletion, new worker, stopped-study resumption, or protected asset changes.** This report is the sole intentional workspace output.

## 1. Requirements and evidence boundary

Requirements anchor: `local/sync-implementation-20261009-084000/goal-continuation-v43-20261010-162936.txt`, especially **lines 96–104 and 130–134**, read in full, with the applicable parent `G:\SteamLibrary\steamapps\common\Enter the Gungeon\AGENTS.md` and the continuation's scope/ledger entries.

The goal remains **all player-visible mechanisms and effects**: enemies/Bosses, bullets/projectiles, items/synergies/passives, companions, NPC services, environment/terrain, rooms/floors, player presentation, audio and VFX. Synchronization is the default; per-item exclusions require reasons and user confirmation. Each item needs regression against its **actual product implementation**, known high-risk variants and exceptions, and applicability/disposition for **reorder, loss, conflicting duplicate, wrap, expiry, budget saturation, pool reuse, owner disappearance, floor change, recovery**. Host gameplay authority and explicitly bound/idempotent participant execution are required. Generic native callback/Animator/FSM replay, swallowed failure or forced progress as a substitute for correctness are prohibited.

At the **20:05 identity sample**, `tools/sync_implementation_progress.json` reports schema 4, **in-progress**, protocol **127**. `local/sync-implementation-20261009-084000/matrix-v44.json` reports `terminal=0`, `denominatorFinal=false`; its `total=644550` is an observation inventory number, **not an established independent semantic denominator**. The four groups still have representative/partial status, not full-goal closure. The other four groups — clock-and-budget, lease-aware-visual, floor-readiness, owned-presentation — remain in the full goal and coordinator ownership; this report does not silently exclude them or certify them.

The coordinator's current Position-versus-journal/native-Post transport fix and reported **338 actual checks / 7 mutants**, protocol 127 unchanged, are **supplied context, not executions by this reviewer**. They do not cover the findings below. Audio spatial review boundaries were read from `local/sync-implementation-20261009-084000/pi-audio-pose-review-20261010-192100.md`; its spatial/RTPC/lifecycle analysis is not duplicated here. In particular, storage ACK is not proof of native audio playback, and that audio limitation is not a new finding in this report.

## 2. Highest-priority findings

### F1 — P1: Partial inventory restoration is committed as successful recovery, including restored terminal operation receipts

**Facts / exact paths**

- `src/EtgMultiplayerRecoveryState.cs:284–330`: `MountRecoveryItem(...)` and `MountRecoveryGun(...)` catch native mount/state/deserialize failures, return a partially mounted object or null, and do not propagate a failed recovery result.
- `src/EtgMultiplayerRecoveryState.cs:332–341`: `DeserializeRecoveryItem(...)` catches `MidGameDeserialize` and keeps pre-deserialize state.
- `src/EtgMultiplayerRecoveryState.cs:405–440`: after destroying existing guns/passives/actives, the installation tolerates missing/partial entries, replaces the saved-count assertion with a log, and calls `RestoreFallbackGun` when all guns failed. It then continues applying resources/state and returns normally. The deliberate diagnostic is **`(keeping the partial inventory).`**
- `src/EtgMultiplayerRecoveryJournal.cs:244–255`: `RestoreClientJournal(...)` calls `ApplyRecoveryInventory`, then `RestoreNpcContributions`, `RestoreLocalNpcTrades`, and repopulates `completedPickupGrants` from the saved journal without an exact successful-inventory-commit result.
- `src/EtgMultiplayerNpcTradeStorage.cs:111–137`: `RestoreLocalNpcTrades(...)` validates receipt identities/assets and converts interrupted `Executing` payments to `Uncertain`; on the client it installs the decoded ledger. An already `Applied` claim is not evidence that its item actually survived the preceding partial inventory restore.
- `src/EtgMultiplayerReconnect.cs:338–343`: cross-floor preparation sets `clientRecoveryInventoryPrepared=true` after the same normal return.
- `src/EtgMultiplayerReconnect.cs:387–405`: ordinary recovery sets **`clientRecoveryApplied = true`** after `RestoreClientJournal`, then sends the kind-1 recovery handshake once world/life conditions are ready.
- `src/EtgMultiplayerHostContinuation.cs:284–300,317–339`: `RestoreCheckpointPlayer` uses the same restore routine; the host sets `hostContinuationPrepared=true`, advances to the destination, and ultimately clears `hostContinuationPending` after layout readiness. Thus this is not limited to a private helper with no caller-visible consequence.

**Violated requirement**

Recovery must preserve the actual mechanism/item state and publish readiness only for installed state; failure may not be turned into success by swallowing exceptions, replacing required equipment with a starter gun, or weakening assertions. An immutable claimed/granted receipt must not be paired with an inventory missing the corresponding reward.

**Reachable source-derived counterexample — UNEXECUTED**

1. A valid client journal contains two saved guns and an applied/acknowledged NPC reward or completed pickup receipt for one gun.
2. Asset lookup and prevalidation succeed; the native `AddGunToInventory` for that gun returns null or throws, or native `MidGameDeserialize` throws after the object was mounted. These are explicitly handled branches in the product.
3. Existing inventory has already been destroyed. The routine retains the partial inventory (or grants a starter if empty) and returns normally.
4. The operation receipts are installed, the caller sets recovery-applied, and the handshake can complete. The reward is absent or has incorrect saved state, but its terminal receipt prevents legitimate re-delivery. A later normal snapshot can preserve that degraded state.

This is a concrete failure-control-flow defect, **not a claim that the selected native API was observed throwing in a live game**. Even with no NPC receipt, a missing saved gun followed by successful recovery is sufficient to reproduce the defect.

**Smallest honest actual-product regression**

Compile/invoke the real `ApplyRecoveryInventory` plus its real recovery caller, not a copied model. Inject failure only at the native mount/deserialize boundary after validation: (a) one gun rejected, (b) one passive/active pickup rejected, (c) post-mount deserialize throws with unchanged counts, (d) all guns rejected. Assert that no recovery-applied/prepared flag, kind-1 handshake, terminal grant/claim installation, or fresh durable success snapshot is published; the original exact snapshot remains retryable and gameplay stays blocked. Include a no-failure exact-state control and a repeated/reentrant retry control. Existing `tests/RecoveryRuntimeTests.cs:90–154,160–240` covers invalid assets before destruction, successful exact restoration, idempotent replacement and pre-load behavior; **that is not this post-destruction failure/caller-commit regression**.

**Fix direction**

Introduce an explicit failed/incomplete/exactly-installed outcome and gate all caller flags, receipt publication and handshakes on exact installation. Preserve the source snapshot and fail closed. Either stage/rollback safely or keep a resumable uncommitted recovery transaction; do **not** merely rethrow after destructive mutation and blindly re-run native pickup side effects. A fallback gun can only be an explicitly acknowledged degraded mode, not fulfillment of exact recovery.

### F2 — P1: Client journal captures current currency with an older durable income watermark; same-branch recovery can credit income twice

**Facts / exact paths**

- `src/EtgMultiplayerRecoveryState.cs:75–93`: `CaptureRecoveryInventory` reads current `player.carriedConsumables.Currency` (`result.currency = ...` at line 91).
- `src/EtgMultiplayerRecoveryJournal.cs:197–212`: `CaptureClientJournal` captures that live inventory, but stores **`wallet.DurableAppliedCommit` / `wallet.DurableAppliedEarned`**, not the watermark corresponding to the live currency just captured.
- `src/EtgMultiplayerCurrency.cs:1067–1134`: actual income application mutates live currency and requests persistence afterwards. `RequestIncomePersist` and `TickIncomePersist` are separate at `src/EtgMultiplayerCurrency.cs:1310–1357`.
- `src/EtgMultiplayerReconnect.cs:232–255`: `PersistClientRecovery` can encode/write this pair; its admission checks do not reject a dirty/in-flight/failed income wallet.
- `src/EtgMultiplayerMod.cs:1467,1477,1630`: the frame pumps receive, then ticks client recovery, and only later ticks currency; `src/EtgMultiplayerCurrency.cs:2330–2335` performs income persistence from that currency tick. A received credit and a due client snapshot therefore have a real ordering window, even without a persistent disk error.
- `src/EtgMultiplayerRecoveryJournal.cs:285–300`: restore adopts the journal's older income baseline after restoring the newer native wallet. `ReconcileIncomeJournal`, at `src/EtgMultiplayerCurrency.cs:1375–1402`, deliberately ignores an equal/ahead income file; it does not reconcile a current balance with the older snapshot watermark.
- `src/EtgMultiplayerCurrency.cs:1538–1592`: the no-recredit `incomeWalletRestored` branch is only used when the branch changed. A **same-branch** baseline uses `IncomeApplicator.Apply` and adds its delta to currency.

**Violated requirement**

A recoverable wallet snapshot and its applied-income identity must describe the same state. ACK durability must cover a replayable consistent state, not merely a successfully written 40-byte watermark. Loss/reorder/crash must not mint another copy of already applied income.

**Reachable source-derived counterexample — UNEXECUTED**

- Start with balance **100**, in-memory/durable cumulative income **20**, on branch B.
- Receive/apply income **+5**: balance **105**, in-memory cumulative **25**, durable cumulative still **20**.
- Before the income write, the actual client snapshot writes **balance 105 + cumulative 20**. A failed/backing-off income write widens this window but is not required.
- Restart/recover from that journal on **the same branch B**. The restored wallet has balance 105 and watermark 20.
- Install the authoritative baseline cumulative 25. The same-branch applicator sees a delta of 5 and produces **balance 110**. If the separate income journal reached 25 before the crash, the current reconciliation's equal/ahead early return still does not repair the inconsistent snapshot.

The packet can be entirely valid and arrive once; packet-level duplicate suppression does not cure this cross-file vintage mismatch.

**Smallest honest actual-product regression**

Extend the actual-product persistence fixture to include `CaptureClientJournal`, encode/decode, `RestoreClientJournal`, `ReconcileIncomeJournal`, and the actual baseline installer. Drive an actual income credit, capture before `TickIncomePersist`, instantiate a fresh plugin/wallet, restore, then install the same-branch baseline. Assert balance remains **105**, not 110, while ACK never exceeds a valid recoverable state. Repeat with lagging, ahead and missing income file, a spent portion of the credit, and income-write failure/backoff. Only disk, native inventory containers and send boundaries should be substituted. `tests/RecoveryIncomePersistenceTests.cs:30–115` exercises real installer/persist methods with failure/backoff/coalescing, but its fixture writes/inspects only the income journal and never performs this actual inventory-journal restart chain.

**Fix direction**

Persist balance/inventory and the **in-memory applied** income watermark from the same captured transaction (or refuse to snapshot until that pair is consistent). Keep the separate durable-ACK accounting honest; change reconciliation accordingly rather than globally promoting the old durable field. A versioned combined checkpoint or an explicitly linked snapshot generation is preferable to unrelated files that silently describe different vintages. Preserve spends as well as earnings. Do not repair by simply crediting or suppressing all baseline deltas.

### F3 — P1: Goop's client publication rejection is not a native mutation guard, and the local-player exception admits effects from client-only cells

**Facts / exact paths**

- `src/EtgMultiplayerGoop.cs:504–538`: native circle/ring/line/rectangle/remove and transform hooks are installed as **postfixes**. They observe a mutation after it occurred.
- `src/EtgMultiplayerGoop.cs:617–633`: `GoopPublishAllowed` rejects non-host publication, but its own comment explicitly says this does **not** suppress the native mutation; extras remain until a later snapshot sweep. `goopLocalAuthorRejects` counts rejected publication, not avoided native work.
- `src/EtgMultiplayerGoop.cs:558–594`: the `ProcessGameActor`/effect prefixes call `GoopEffectAllowed`; a client in a live floor is permitted when the actor is its own `GameManager.PrimaryPlayer`. No authoritative-cell/cause identity is tested.
- `decompiled/DeadlyDeadlyGoopManager.cs:798–881`: the admitted native `ProcessGameActor` path changes neighboring **cell lifetimes** for grounded players, invokes `InitialGoopEffect`, `DoTimelessGoopEffect`, poison progression, and `inventory.HandleAmmoDrain`. It is not just a victim-local health call.
- `decompiled/DeadlyDeadlyGoopManager.cs:914–922`: `InitialGoopEffect` applies a speed modifier. Native ignition/lifespan update paths also exist at `decompiled/DeadlyDeadlyGoopManager.cs:1193–1206,1318`; their complete client-authority treatment is not proven by the three effect guards.

**Violated requirement**

Host gameplay authority must cover native creation/transformation/end and resulting gameplay state, not just network publication. The pre-existing victim-local damage exception does not establish permission for arbitrary client-created cells or shared lifetime mutation. Harmless definitions and allowed local presentation need explicit per-definition/per-effect treatment, not a blanket primary-player bypass.

**Reachable source-derived counterexample — UNEXECUTED**

A client native projectile/area-effect source invokes `AddGoopCircle` locally. The postfix refuses to publish but the native cells exist. Before the next authoritative sweep, the client's primary player contacts those cells; the actual prefix permits `ProcessGameActor`, which can apply slow/poison/ammo drain and change lifetimes even if the host has no such cells. A later visual/snapshot correction cannot undo already consumed ammo or a progressed effect. A related case is a grounded client primary player changing lifetimes of mirrored authoritative cells independently of the host.

This establishes the missing guard and reachable effect chain from current source; **it does not claim live native incidence, magnitude or a new measured cell count**. The historical count in the source comment was not re-executed or adopted as current measurement.

**Smallest honest actual-product regression**

First compile the real `InstallGoopHooks` and real guards with observable native boundary counters. For a live client, invoke native create/transform/remove boundaries and assert unauthorized originals do not run; verify host and explicitly authorized network installation controls. Drive the real local-player gate separately with an unauthenticated local-cell cause and assert it does not grant the entire native processor. Do not emulate a whole fake goop engine and call that native proof. A second, native isolated acceptance case must inspect actual cell lifetime, ammo and status after client-only creation and after a host-authoritative install.

`tests/GoopEffectAuthorityTests.cs:19–37,57–83,113–158` deliberately uses stubs: shape methods are no-ops and `ProcessGameActor` only increments `Contacts`. The test accurately proves whether the three selected effect entry originals are called; it **cannot** detect the native cell-lifetime/ammo branches or damage originating from retained client-only geometry. `tests/GoopDefinitionTests.cs` and `tests/GoopOperationTests.cs` cover separate definition/wire/order behavior, not this guard composition.

**Fix direction**

Guard native writes before execution, including relevant dynamic updates, with host/authorized-install scope. Split the approved victim-local application from cell evolution and other native gameplay effects; bind effects to installed authoritative goop/cause identity. Preserve safe presentation without allowing local gameplay authoring, and do not compensate by removing danger or disabling legitimate host effects.

### F4 — P1: Shrine authority is disabled by default, and even enabled client gates deliberately fail open when a request cannot be identified/sent

**Facts / exact paths**

- `src/EtgMultiplayerMod.cs:987–989`: `Config.Bind("Gameplay", "ShrineAuthority", false, ...)` initializes the product default **off**, then assigns `ShrineAuthorityEnabled` from it. This is a source default; **the user's formal config was not read or changed**.
- `src/EtgMultiplayerShrines.cs:186–189,262–280`: `ShrineAuthorityOn` requires the flag and a session. With it off the effect gate allows native execution. Even when on, a client whose `RequestShrineConsumption` returns false logs **`Shrine use request not sent (no transport); native effect allowed`** and returns true.
- `src/EtgMultiplayerShrines.cs:311–324`: `BlankShrinePrefix` has the same fail-open behavior for a failed host-roll request.
- `src/EtgMultiplayerShrines.cs:505–509,539–544`: requests return false for unavailable transport/manual peer **or an unresolved/nonpositive shrine ID**. Thus this is not solely an offline-session fallback.
- The enabled successful path does construct a transaction ID, queue pending state and send a world packet (`src/EtgMultiplayerShrines.cs:517–535,547–563`); bypassing that path means no host decision exists to justify running the original effect/roll.

**Violated requirement**

Default synchronization and host-authoritative reward/transaction/state progression. Transport loss and missing owner/service identity must withhold gameplay authority, not grant it. Gun-muncher/witch settlement tests do not establish correctness of shrine transactions.

**Reachable source-derived counterexample — UNEXECUTED**

In an active client session, invoke a host-authoritative shrine effect with `ShrineAuthorityEnabled=true` while transport is temporarily unavailable, or while the service cannot yet resolve a valid shrine ID. The prefix returns true and native reward/state work executes without reservation or host decision. For a Blank shrine the local RNG/state/world-object path is allowed instead of awaiting the host roll. Under the product's default config, the authority mechanism is skipped before those request checks at all.

**Smallest honest actual-product regression**

Execute actual `GateShrineEffect`/`BlankShrinePrefix` and actual request construction against native-effect/roll boundary counters. Cover enabled client with transport unavailable, missing manual peer, unresolved ID, and restored connection; default configuration admission; plus host and confirmed replay controls. Assert zero unauthorized original calls, no debit without a valid reservation, and exactly one effect after a matching host result. Add lost/conflicting result and floor/service reuse cases before calling the family closed. The current inspected `tests/*.cs` sources did not contain an executable test of `GateShrineEffect`, `BlankShrinePrefix`, `RequestShrineConsumption` or `ShrineUseLedger`; absence here is bounded to that inspected test set, not proof that no external historical probe exists.

**Fix direction**

Make required authority the default product path (or retain an explicitly user-approved per-item exclusion, not an unreviewed opt-in). On request/identity failure, block/defer or cancel **before irreversible debit/effect**, retaining a bounded retriable interaction. Do not blindly return false after an earlier native cost has already been consumed; move reservation early enough to keep the transaction coherent. A transport problem is never new permission to run a local reward/RNG action.

## 3. Traced product paths and remaining group coverage

The findings above are the narrowest actionable defects, not a replacement semantic inventory. No family was promoted to complete from representative tests.

| Group | Current product entry → wire → apply/recovery trace | Available actual-product evidence and its boundary | Remaining behaviors / mapping gaps |
|---|---|---|---|
| **authority-events** | Native resource/animator subscriber → host capture → explicit event/state channel → controlled client presentation. `src/EtgMultiplayerMod.cs:3896–3941` copies an enemy body sprite with `SetSprite`, rather than running generic frame callbacks. Shrine gameplay entries are separate and exposed by F4. Audio capture/journal/playback is separately reviewed, not re-certified here. | `tests/AuthorityEventTests.cs:60–124` calls real body-frame application, checks no native animator replay on authored/mixed frames, duplicate frames, missing resource/owner, pooled actor replacement, lookup exception. This is useful exclusion/presentation evidence, not proof that every authored gameplay/audio/VFX callback has a correct explicit network substitute. Matrix status: `partial-regression`. | Item-level exact resource/subscriber/action coverage outside the three verified intro resources; BulletScript/FSM and payment/reward exceptions; explicit audio/VFX/start/stop alternatives without generic replay; F4 default and transport-loss bypass. Local-independent audio remains a per-item decision, not a blanket exemption. |
| **recovery-namespace** | `src/EtgMultiplayerMod.cs:2806–2850` establishes/ticks the readiness barrier and registers handshake, income and live-coins providers. Wire session/incarnation binding originates in `src/EtgMultiplayerIdentity.cs:65–119`; saved journal identity is checked at `src/EtgMultiplayerRecoveryJournal.cs:244–247`. Those checks precede native inventory restore and operation receipt install, then the recovery handshake. | `tests/RecoveryPluginTests.cs`, `tests/RecoveryCoinNamespaceTests.cs`, the individual coin order/identity/expiry/capacity/admission/cut/materialization suites, and `tests/RecoveryIncomePersistenceTests.cs` exercise real managed paths with explicit boundaries. `tests/RecoveryRuntimeTests.cs` is a native fixture source, not a native run in this review. Matrix status: `implemented-representative-regression`. | F1 exact native install versus Ready/receipt publication; F2 combined snapshot vintage versus ACK. Per-item provider mapping beyond the registered handshake/income/live-coins set; native owners, pending claims, goop/audio and other mechanism dependencies cannot inherit readiness merely because these three providers agree. Exhaustive reconnect/new-process/rollback identity mapping is open. |
| **transaction-result** | `src/EtgMultiplayerNpcTradeAdmission.cs:88–156,194–248` binds/adopts reservation and authorized native debit. `src/EtgMultiplayerNpcTradeNetwork.cs:233–256,261–354` commits immutable result/claim and handles request/reply. `src/EtgMultiplayerNpcTradeDelivery.cs:276–323` prepares and persists claim state around actual grant. `src/EtgMultiplayerNpcTradeStorage.cs:78–137,219–264` captures/restores receipts and persists local/host transactions; client persistence delegates to the real client journal. | `tests/NpcTradeAdapterTests.cs`, `tests/NpcTransactionResultRegressions.cs:60–234`, `tests/NpcTransactionServiceIdentityTests.cs` provide representative execution of product admission/network/maintenance/storage paths. Result regressions cover lost result reply after service disappearance, immutable replay, mixed-vintage host refusal, conflicting/reordered replies, unknown native attempts, recovered applied receipt without duplicate reward. Native FSM/payment/grant boundaries remain boundaries. Matrix status: `implemented-representative-regression`. | Do not replace the existing uncertain-payment/claim guard with retries that can double debit/grant. F1 can restore terminal receipts over incomplete native inventory; F4 exposes a separate service family. Every other NPC/service/FSM, personal reward versus world drop, and side effects occurring before the authorized adapter need exact inventory mapping. No new standalone defect in the examined gun-muncher/witch immutable-result comparison is asserted here. |
| **goop-authority** | Definition/fingerprint/table → native create/transform postfix capture → op journal and ID → `GoopWire` framing/ordered replay → `ApplyGoop`/native install → snapshot cut/recovery → effect guard. `src/EtgMultiplayerGoop.cs:635–668` journals on capture, not just flush; `src/EtgMultiplayerGoop.cs:1066–1070` applies native shapes for received ops. | `tests/GoopDefinitionTests.cs`, `tests/GoopOperationTests.cs`, `tests/GoopEffectAuthorityTests.cs`, existing sender/snapshot tests cover definition identity, ordered op/cut/bounds and selected managed guard decisions. The effect fixture explicitly does not emulate native behavior. Matrix status: `partial-implementation`. | F3 native writes and local-primary exception. Definition-specific harmful/harmless/status-only/runtime/cyclic/same-name cases must each connect to native create/end/effects. Missing catalog, expiration, transform coverage, snapshot reconstruction with native dynamics, and current protocol incompatibility/native boundary acceptance stay open. |

### Ten-fault applicability map — remaining closure, not a new PASS matrix

**P** = representative product test source/evidence exists, but no per-item family closure is established here. **O** = no sufficient closure established in this review (including unreviewed paths). **B** = a finding above directly breaks the required behavior. These marks never imply an execution in this review. None of the ten faults is declared globally inapplicable.

| Fault | authority-events | recovery-namespace | transaction-result | goop-authority |
|---|---|---|---|---|
| Reorder | P for state/audio subsets; O for all authored callbacks/services | P for coin/provider paths; **B/F2** for capture/write vintage | P for payment/result/reply; O for all services | P for op order/cut; O for native effect ordering |
| Loss | P for selected explicit channels; **B/F4** failed request grants local authority | P for transport/retry; **B/F2** crash/write window | P for lost result/claim reply; **B/F4** shrine request failure | P for journal/replay subsets; **B/F3** effects before correction |
| Conflicting duplicate | P for selected stream/body cases; O per resource | P for namespace/coin identities; O complete snapshot+receipt identity | P for immutable tickets/results; O non-adapted services | P for operation/definition identity; O native mutation composition |
| Wrap | O for per-resource/event/service counters | P for selected coin counters; O complete process/epoch/provider restart | O complete service transaction/receipt domains | P for managed op-width/order cases; O full native lifecycle |
| Expiry | O per authored event/service terminal | P coin/terminal expiry; O all domain terminals | O all service leases/reservations and delayed native completion | P op expiry/cut; O native cells/effects after expiry |
| Budget saturation | P selected bounded audio/state work; O every callback family | P coin/provider capacity; **B/F1** must not become partial success on native failure | O aggregate service ledger/retry/native-boundary pressure | P op/cell limits; **B/F3** unblocked native work outside publication |
| Pool reuse | P body animator cache; O all callback ownership and shrine IDs | P identity subsets; O full native restore owner/component reuse | P service identity subset; O all native FSM services | O complete manager/cell/actor/runtime-definition reuse |
| Owner disappearance | P missing actor subset; O pending authored effects; **B/F4** missing service identity | P cancellation subsets; O partial native install/receipt consumers | P lost service after committed result; O all in-flight service effects | O disappearance while local effects/lifetimes remain active |
| Floor change | P some envelopes/audio scope; O every event/service | P namespace/preload subsets; **B/F1** prepared marker on incomplete inventory | P scoped identity subset; O unadapted service results/costs | P snapshot/op scope subset; O full native transform/end cleanup |
| Recovery | P selected channels only; audio native baseline remains separate/open | **B/F1/F2**; representative managed Ready is insufficient | P applied/uncertain receipt recovery; **B/F1** receipt versus missing reward, O all other services | P journal/snapshot subset; **B/F3** native authoring/effect consistency |

Identity/epoch observations: current wire session and origin-binding mechanisms provide real protection and were not dismissed. The `sessionEpoch` integer alone is not the only namespace, so a hypothetical integer repeat is **not reported as a confirmed stale-packet exploit**. Missing closure is the cross-product proof for old wire session, same participant/new process or incarnation, same service/object ID reused on another floor, branch rollback and restored durable receipts. It must invoke real admission and real native apply callers; comparing a serialized key alone is insufficient. Generic full-goal coverage and final frozen-protocol reruns remain outstanding even where individual representative checks exist.

## 4. Recommended coordinator ordering and explicit limits

1. **F1 first:** add an actual failing post-destruction/native-boundary restore case and fix caller-visible commit semantics before any recovery/native acceptance can claim exact restoration.
2. **F2 next (or independently):** reproduce the current-wallet/old-watermark snapshot with actual capture/restore methods. This is a small managed regression with high economic impact and does not require a live game to expose the mismatch.
3. **F3:** close native goop authoring and split the local-player allowance; preserve host danger and approved local victim behavior. Do not infer success from postfix rejection counters or mocked `Contacts` alone.
4. **F4:** remove the default/failure-based authority bypass using coherent pre-debit reservation and bounded retry, then extend coverage beyond gun muncher/witch.

Read-only scope limits: this was not an exhaustive independent replay of the full observation inventory, every native FSM, all envelope ingress/Steam routing, every provider cancellation path, all goop transforms/dynamic definitions, or all actor/native lifecycle combinations. Unreviewed paths are **open**, not excluded or declared safe. No new native acceptance or before/after execution was performed, and no current-source PASS is inferred from historical audits, compile metadata, matrix status, result counts or coordinator-supplied results. Proposed regression steps are for a separately authorized implementation/testing phase.

## 5. Source / evidence identity list

SHA256 below records the actual files sampled at **2026-10-10T20:05:19 +08:00**. It is an identity list, not a source freeze or test result. Root-relative paths resolve under the project root declared at the top; `../AGENTS.md` resolves to the stated parent instruction file. Concurrent coordinator changes after sampling require rebinding/review, not treating these hashes as the new bytes. The audio boundary report is listed only for boundary provenance.

**Final identity recheck, 20:10 +08:00:** all 39 table entries were rehashed; the 38 non-progress entries still matched, including every listed product/test/native source. The concurrently updated `tools/sync_implementation_progress.json` had become **191248 bytes**, SHA256 **`33C88FC1382AE28F2AFEE022651F4AECDD6850940C65B2F085DCC25222B5E875`**, still schema 4 / in-progress / protocol 127. `local/sync-implementation-20261009-084000/matrix-v45.json` (462089 bytes) was now present; it was not independently validated in this read-only review. The v44/progress identities below intentionally retain the reviewed sample rather than silently claiming the newer publication was audited.

| Path | Bytes | SHA256 |
|---|---:|---|
| `../AGENTS.md` | 6485 | `CEDEFC98F91149E95134DC1E3508507120F5D70779A770B94F8CAD0FF5EE41E4` |
| `local/sync-implementation-20261009-084000/goal-continuation-v43-20261010-162936.txt` | 17862 | `00F41A9F4F3CBD383E4B509A58F2A791E0921AA6C8C2DDD5957F311D8F227D5B` |
| `tools/sync_implementation_progress.json` | 182772 | `87EE8FAEEF362E88AB74DE7D9E7056FEFCEED88247D995060A98A136127BA6F2` |
| `local/sync-implementation-20261009-084000/matrix-v44.json` | 437228 | `99DD04FAC8B9C2A054A4FE8815C3D4F3F246076555AFE3BFB28EE621B311C05E` |
| `local/sync-implementation-20261009-084000/pi-audio-pose-review-20261010-192100.md` | 40960 | `E9260AEB558F20DD9C1263A916F5195FD12E27CE452409F47EB2F46AB576F2F8` |
| `src/EtgMultiplayerRecoveryState.cs` | 33045 | `B4F9B992FBD0D0841932CCB62AB7E473A749CFBBFF2F6AE15A116A328D993E15` |
| `src/EtgMultiplayerRecoveryJournal.cs` | 19187 | `F472F186EF8F1AD2C7D96FADB4019374EA197D1584B07F060602060F4BBB01B2` |
| `src/EtgMultiplayerReconnect.cs` | 34658 | `8F88445042262B1989B5097DDED4673F69EBC92E6530A3839898792DD7906EB5` |
| `src/EtgMultiplayerHostContinuation.cs` | 34601 | `96CE7841DBEE4439CEA54B1BD804794DF2599D82594A9970BF64B30C2C32BFC5` |
| `src/EtgMultiplayerCurrency.cs` | 153982 | `4D55B9F91CFA4B6A21A0B4C8B038E0F3785841065B152660705950B09578301B` |
| `src/EtgMultiplayerMod.cs` | 444752 | `97BE22C5866ABCB7AF45A495D2AFC1E1EEAE3D7D6F883A3744694A7DEEA96F71` |
| `src/EtgMultiplayerIdentity.cs` | 27552 | `4D2C490BD2FBB3C29650DF6397CAC940DA46700546FBCF9DEFA43E3FCBAFF189` |
| `src/EtgMultiplayerRecoveryReadiness.cs` | 17800 | `B62A353D8AD601E14E667AA5A7BFE6825B0E668956662D8CF36F374812467CEE` |
| `src/EtgMultiplayerCoinNamespace.cs` | 7660 | `177B6408C00C33611B33ECAC5E1FB9633D089A67EF40A8F6EA8DF35186B04A09` |
| `src/EtgMultiplayerGoop.cs` | 107359 | `9565E34C3A9DBEF03EA2DFABC156D61F36A2E3CE16044EAE153D95ECCDDA8139` |
| `src/EtgMultiplayerGoopWire.cs` | 45597 | `C4F40DB90083FE9323571E81121CF6B07607AF8DA4CA54BFF71EAD1E77B408B8` |
| `src/EtgMultiplayerShrines.cs` | 76069 | `89C68FFF3D64C11A789A506701DE6E13AF4FE47B79344ACCBC807565D9924D52` |
| `src/EtgMultiplayerNpcTradeAdmission.cs` | 19446 | `A71284118A8397C874AA789CE479684946D44D762CB151B25995D4E490811A66` |
| `src/EtgMultiplayerNpcTradeNetwork.cs` | 22242 | `9CA2C13390981A750861500FF2375A55A1A6311D47E8756272DC72A929DDDA97` |
| `src/EtgMultiplayerNpcTradeDelivery.cs` | 29282 | `35230F2B9AD8483DBDE5E2D31BE02396C6FB9C1573E14FCA5785032E0E44B4E5` |
| `src/EtgMultiplayerNpcTradeStorage.cs` | 17931 | `233BDD66C6A2F9BF93C83865BF597527FCC1048C1617007DF8E996C7D5109FC7` |
| `src/NpcTradeLedger.cs` | 21315 | `32C54AC932AB225D7A7F18718070C9708F2885410A77A79B22D1B383D9896F6A` |
| `src/NpcTradeWire.cs` | 7574 | `E6B0F2E9B9F73FDFCC008D4817A0D10E98A6CCD34ABEB66C030886839B1DA088` |
| `src/EtgMultiplayerEnemyViews.cs` | 25809 | `BD2EE1E8BAC8A0DB80A97C321ECABBBDC99F423BD072D621727A4D97602950F3` |
| `decompiled/DeadlyDeadlyGoopManager.cs` | 80652 | `2E41C6FED5D9A6CAEF58EB4926AD260A2A8C73AC596C8C91931F6B2813A08A0B` |
| `decompiled/ShrineController.cs` | 6153 | `7A0C94067A93D071826FBFF8D30F97EB6E0ADB488487A8724C143F2CFFFBC563` |
| `decompiled/AdvancedShrineController.cs` | 18025 | `B87FC5DB6695A328A4DC0BFDCDB156A08743B690E536B199324F4B4AE4A4D72E` |
| `tests/AuthorityEventTests.cs` | 6469 | `EE4F89088A5603D3AB323331D4635F8073736A952D835BE18BC26ACD491FCDE7` |
| `tests/RecoveryIncomePersistenceTests.cs` | 8183 | `66803DEB0E6120B9258BC9808CDF662E32F3EA33ED17C865CD608125A6856962` |
| `tests/RecoveryRuntimeTests.cs` | 29366 | `5F8538410C0CE2F18D3E721D9B66948C8A38CCAD600639A72C471B238CEFB12E` |
| `tests/RecoveryPluginTests.cs` | 15711 | `C8CBF44E1C5011F506B464F809366779712289D87BE02FDB91671DE2358AFCDD` |
| `tests/RecoveryCoinNamespaceTests.cs` | 19536 | `DFA890E023D8338F33B554E7826F0D6B5BAB375032E5AE42507541D4C24100AA` |
| `tests/GoopEffectAuthorityTests.cs` | 8210 | `F140F39D05CFBA92CE88B1D289D66AB8F1D7B640A4603626717CB003580C0FE6` |
| `tests/GoopDefinitionTests.cs` | 21210 | `7CD9F14C7314CCB75B0FA45D37C6FA46413FF72EDEE42AA06252B9924EEF1E29` |
| `tests/GoopOperationTests.cs` | 11833 | `9093787A0813EBCDF6A4936677278D584D293208ECF3FEB38BFD66B1DD950888` |
| `tests/NpcTransactionResultRegressions.cs` | 19159 | `A43FF44BEAD94BBD8F08FBF1ADCAD4BB7EB907E9AD44D63B03408E50A1477041` |
| `tests/NpcTradeAdapterTests.cs` | 50012 | `FF4D48393FE55F2297CCE8F29518A01BDCE3F5E00703712DB125BC89B748DC46` |
| `tests/NpcTransactionServiceIdentityTests.cs` | 20809 | `C49DB4DC93C2B51E4C8C74ACAFAF50DD29D2D3E9472F230EE0ADB78337F5E405` |
| `tools/sync_implementation.ps1` | 37190 | `0CA4DE5B4E340CCAC570BD01DF0CA55D718C7B2AEEAD02726A7978A3C5C32E8D` |
