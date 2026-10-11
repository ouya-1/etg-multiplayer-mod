# Full-scope Pi review consolidation after V45

Date: 2026-10-10. Project: `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`.
All relative paths in this note resolve under this ledger unless prefixed `src/`.

The complete objective remains `goal-continuation-v43-20261010-162936.txt`, including its original scope inputs. This note adds review evidence and implementation priorities; it does not replace, reduce, or complete that objective. All eight groups remain open, the independent semantic denominator remains unknown, and terminal independent items remain zero.

## Accepted review tasks

All four requested additional Pi tasks finished successfully and their worker terminals were released after accepted settlement. Their reports are source reviews, not test or native executions.

| Task / final Dispatch | Report | Outcome and remaining boundary |
|---|---|---|
| `task_375cd2ca236c` / `ctx_752e3b50ef8b` | `pi-full-inventory-review-20261010-1940.md` | Full requirements/coverage review delivered. Observation inventory is not a semantic denominator; item/resource joins and per-item regressions remain open. |
| `task_072196305140` / `ctx_10d258837493` | `pi-authority-recovery-review-20261010-1940.md` | Four source-derived authority/recovery/transaction/goop defects delivered. Proposed failure schedules remain unexecuted. |
| `task_7dcd8636bd90` / `ctx_21215fc97b6b` | `pi-presentation-readiness-review-20261010-1940.md` | Three source-derived lifetime/fairness/readiness defects and two concrete producer coverage gaps delivered, with explicit unproven hypotheses. |
| `task_b6e85e93579d` / `ctx_7ae76196eebe` | `pi-native-acceptance-review-20261010-1940.md` | Native acceptance/safety review delivered. Known first-native-write isolation remains unresolved; authorization already exists, but does not waive formal immutability. |

Startup history: the initial inventory Dispatch `ctx_f7c196ff6477` positively failed readiness and was released before retrying the same Task. Two other starts failed before creating Tasks; their original request IDs were replayed sequentially. No quiet worker was replaced or blindly resubmitted. All four final Dispatches executed task-specific reads. Intermittent token-rate backoff was not treated as exhausted budget; no provider or budget-pool switch occurred.

`pi-full-review-validation-20261010-201551-919/result.json` independently verifies all four accepted/released Task/Dispatch pairs and archived terminal state, plus 164 report-table identity rows: 160 current matches and four historical progress matches against the exact retained V44 progress freeze. The concurrent V45 progress update is explicit, not an exemption for other drift. This validation does not certify the semantic correctness of every review finding. Original reports, including their timestamps and historical hashes, are unchanged.

## Implementation queue

The following are open work, not passed regressions. The full reports contain exact line references, ten-fault applicability, boundaries, and proposed actual-product tests.

| Priority / report finding | Actual product boundary | Required next proof |
|---|---|---|
| Recovery F2 | `src/EtgMultiplayerRecoveryJournal.cs`: `CaptureClientJournal` / `RestoreClientJournal`; actual income installer/persistence | Execute credit -> snapshot -> encode/decode -> fresh restore -> same-branch baseline. Current balance 105 with old cumulative 20 must not become 110 when baseline 25 arrives. Cover spending and missing/lagging/ahead/failed income files; ACK must remain backed by recoverable state. |
| Recovery F1 | `src/EtgMultiplayerRecoveryState.cs`: `ApplyRecoveryInventory`, mount/deserialize; reconnect and host-continuation callers | Inject post-destruction native mount/state failures. No successful recovery/prepared flag, terminal claim publication, handshake or new durable success snapshot may follow partial installation. Preserve exact snapshot and bounded non-duplicating retry/rollback semantics. |
| Presentation R1 | `src/EtgMultiplayerPlayerShots.cs`, actual envelope and relay | Demonstrate old-floor admission and seat-reuse end-latch collision through builder -> envelope -> host relay -> apply/end. Add explicit owner/floor lease with protocol incompatibility if wire changes; preserve birth/end and third-player state. |
| Presentation R2 | `src/EtgMultiplayerMod.cs`: `PumpReceive`; ordinary-shot producer/send wrappers | Execute saturated deferred ingress with fresh urgent arrivals under a controlled clock. Specify and prove bounded fresh service under existing CPU/count/byte caps; separately bound reliable snapshot production without losing short-shot birth/end. |
| Presentation R3 | `src/EtgMultiplayerFloors.cs`: descriptor handler / `TickExplicitFloor` / readiness providers | Execute generation >=2 post-invocation noncompletion. Require finite explicit failure/recovery with exact attempt identity, never timer-generated Ready or foreign-lock removal. Cover ordinary/custom/Past/Rush and resume routes. |
| Authority F3 | `src/EtgMultiplayerGoop.cs`: native write hooks / local-player effect guard | Demonstrate that postfix publication rejection follows native mutation. Guard unauthorized native writes before execution and separate victim-local effects from shared cell evolution using authoritative cause identity. Native cell/ammo/status acceptance remains separate. |
| Authority F4 | `src/EtgMultiplayerShrines.cs`: authority/default/request/native debit boundaries | Execute default client admission, unavailable transport, missing peer/service ID, and confirmed result. Required host authority must not fail open; reservation must precede irreversible debit/effect. |
| Presentation R4 | `src/EtgMultiplayerCompanions.cs` / owned-object census | Enumerate exact catalog witnesses for synergy orbitals/followers and hovering guns currently outside admission. Implement typed instance/resource/ownership/termination routes without client gameplay callbacks. |
| Presentation R5 | Phantom Agunim `hover_charge_loop` / `hover_charge_end` native producer | Resolve actual serialized resources, capture actual instance/normal/forced termination, and implement scoped presentation-only delivery. Do not replace with unrestricted native VFX RPC. |
| Inventory review | Full inventory joins and existing closeout remainder identities | Establish independent mechanism identities and exact product/test/resource links across all eight groups. Reconcile the three unrepresented remaining strings using stable identities without rewriting historical closure evidence. |
| Audio continuation | Native command-space pose, RTPC/resource semantics, active-playing overflow/reconnect | Continue the earlier pose contract and bounded baseline work. Storage ACK, raw transform projection and local debt flags do not prove native playback or recovery. |
| Native review | First native persistent-directory/Steam boundary and finite isolated acceptance | Keep current launch block while native first-write isolation is unresolved. No Sandbox, stopped-study revival, formal writes, health/AI/physics changes or forced success. COMPILE_ONLY remains static evidence only. |

Start with the actual F2 snapshot-chain counterexample because it can independently expose an economic-state violation without Unity execution; F1 remains equally high severity and must be solved before exact recovery is claimed. This ordering does not exclude audio, any other group, or the all-item/native acceptance gates. Do not accept a helper-only test as proof of either real recovery chain.

## Coordinator progress during review

V45 was independently accepted while Pi reviewed the full scope:

- Product: pending journal/native-Post work cannot be overtaken by emitter Position updates; End remains available to release bounded capacity. Protocol remains 127.
- Matched actual-product evidence: 338 cases, five prior assertion failures, zero current failures; seven compiled mutants killed; 69 actual full-DLL framing routes; 281-source real API build.
- Audit: 276 tool tests and 30/114/51/80 recovery controls; repeated nine-stage pipeline, artifact and finalization comparisons; independent integration 1320 checks.
- Native launch policy: eight matched guard cases, two prior failures, zero current failures; 17 legacy checks/three guard mutants; independent 311 checks. Authorized launch cannot bypass known native first-write risk. No game was launched.
- Accepted integration: `audit-integration-v45-20261010-200616-690141/result.json`.
- Final checkpoint: `checkpoint-validation-v45-20261010-201456-122989/result.json`, PASS, 1239 checks.
- Matrix V45 SHA256: `0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6`.
- Progress SHA256: `33C88FC1382AE28F2AFEE022651F4AECDD6850940C65B2F085DCC25222B5E875`.

Do not refinalize frozen `local/sync-audit-20261010-194527-218` after the progress publication. Its observation counts 378606/1348870/86325/168428 do not establish item completion.

Checkpoint storage policy completed successfully: `cache-cleanup-20261010-200908-118` retired one reconstructable old audit cache (3883552768 bytes); `audit-duplicate-cleanup-20261010-201008-501` retained exact originals/restore maps for six duplicates (1.198 GiB released); `audit-history-retention-20261010-201031-865` verified reconstruction before removing 14 loose historical outputs (6.521 GiB net logical reduction). Current/previous/baseline/failed/pinned evidence and content chunks remain protected. Restore historical outputs into fresh scratch before path-dependent replay.

Final small-task cleanup: `cache-cleanup-v45-20261010-201925-435/result.json` PASS, 16 regenerable Python bytecode files / 384593 bytes removed after exact path, ancestry, live-process, evidence-dependency, file hash and exclusive-open checks. Regeneration sources and all nine selected evidence inputs remained byte-identical; the immutable plan and frozen cleanup script are retained.
