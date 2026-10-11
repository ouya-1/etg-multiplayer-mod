# NPC-09 Trace Report — 救援、Breach 服务与个人元进度

Date: 2026-10-06. Scope: Ox and Cadence, Goopton, Trorc, Old Red, Doug, Bowler rescue / Breach meta services.
Method: read GOAL.md item, grep `multiplayer_mod/src/*.cs` (209 .cs files) for rescue/Breach/Foyer/meta-shop/unlock/per-player permanent progress, cite every hit `file:line`, cross-reference `docs/`.

## A. Requirement text (source of truth)

| # | Claim | Citation |
|---|-------|----------|
| A1 | Range = Ox and Cadence, Goopton, Trorc, Old Red, Doug, Bowler 等救援／元商店；现有 Breach 切换不是完整 NPC 救援与解锁实现 | `GOAL.md:429` |
| A2 | Implementation must separate 世界救援状态、本机永久救援／商店阶段、霸权币扣款和实际解锁；补缺失的入口／状态通知与恢复；**不广播写入其它玩家存档** | `GOAL.md:430` |
| A3 | Acceptance = 各人初始解锁不同、多人救同一 NPC、重复购买、Breach 重载、断线／重连；永久变化用已备份授权测试存档验证 | `GOAL.md:431` |
| A4 | Item is still unchecked `[ ]` (no implementation shipped) | `GOAL.md:428` |

## B. Grep hits in src/ (rescue / Breach / Foyer / meta-shop / unlock / per-player permanent progress)

### B1. "rescue" — all hits are DOWNED-PLAYER REVIVE, not NPC rescue

| # | Claim | Citation |
|---|-------|----------|
| B1a | `RescueDuration=3f`, `RescueRadius=2.5f`, `RescuePulseTimeout=0.5f` — timed revive of a downed player, no NPC id | `src/EtgMultiplayerLifecycle.cs:21` |
| B1b | Life reasons `Progress/RescuerLost/Committed` — revive-channel telemetry | `src/EtgMultiplayerLifecycle.cs:42` |
| B1c | `RescueChannel` field — a revive channel | `src/EtgMultiplayerLifecycle.cs:76` |
| B1d | `AcceptRescuePulse` / `CancelRescueChannel` — downed-player revive handshake | `src/EtgMultiplayerLifecycle.cs:773` / `:807` |
| B1e | Checkpoint clears revive pipes: `rescueChannels.Clear();` | `src/EtgMultiplayerCheckpointTransfer.cs:260` |
| B1f | Checkpoint resets downed-player target: `localRescueTarget = -1;` | `src/EtgMultiplayerCheckpointTransfer.cs:292` |
| B1g | Self-description: "Cooperative downing, rescue, victory settlement and native restart hooks applied." | `src/EtgMultiplayerLifecycle.cs:140` |

No hit ties "rescue" to an NPC entity, an NPC world-state flag, or a permanent per-player NPC rescue stage.

### B2. NPC service entry hooks (local native service, not remote authority)

| # | Claim | Citation |
|---|-------|----------|
| B2a | Comment: "These are local native service entries, not a remote request or payment authority." | `src/EtgMultiplayerNpcInteraction.cs:31` |
| B2b | Guarded types = `ShopItemController, BasicInteractItemGiver, CrestDoorController, GunberMuncherController, WitchCauldronController` (shop/give-item/crest/muncher/cauldron — none of the NPC-09 Breach entities) | `src/EtgMultiplayerNpcInteraction.cs:34` |
| B2c | Giver writes the native per-flag unlock: `GameStatsManager.Instance.SetFlag(giver.flagToSetOnAcquisition, true);` | `src/EtgMultiplayerNpcInteraction.cs:190` |
| B2d | Admission restricted to local primary player: `player == GameManager.Instance.PrimaryPlayer` | `src/EtgMultiplayerNpcInteraction.cs:60` |
| B2e | Conversation admission patches `TalkDoerLite.Interact` / `TalkingPlayer` / `SendPlaymakerEvent` | `src/EtgMultiplayerNpcTalkAdmission.cs:25` |

`SetFlag` here is the local one-shot giver receipt (e.g. Crest/tailor-style give-item), not a Breach NPC rescue/unlock broadcast.

### B3. Breach / Foyer handling (party door + character select only)

| # | Claim | Citation |
|---|-------|----------|
| B3a | Comment: "The native Breach owns movement, character selection and the entrance." — Breach is native-owned, no NPC rescue/unlock logic | `src/EtgMultiplayerFoyerLobby.cs:897` |
| B3b | Foyer code only does the admission/load transaction: "Keep the admission/load transaction, without mounting a second lobby UI." | `src/EtgMultiplayerFoyerLobby.cs:899` |
| B3c | Foyer files present and limited to party door / lobby / presentation: `src/EtgMultiplayerFoyerGate.cs`, `src/EtgMultiplayerFoyerLobby.cs`, `src/EtgMultiplayerFoyerPresentation.cs` | `src/EtgMultiplayerFoyerLobby.cs:1` |

### B4. Hegemony coin (HC) — explicitly NOT synced, stays native/local

| # | Claim | Citation |
|---|-------|----------|
| B4a | "Meta currency (Hegemony credits) never enters the team ledger." | `src/EtgMultiplayerCurrency.cs:469` |
| B4b | ObserveWorldCoin/logging skip meta coins: `!coin.IsMetaCurrency` | `src/EtgMultiplayerCurrency.cs:485` |
| B4c | Replication skip: `if (__instance.IsMetaCurrency) return true;` | `src/EtgMultiplayerCurrency.cs:596` |
| B4d | Commit skip: `if (!__instance.IsMetaCurrency) return;` | `src/EtgMultiplayerCurrency.cs:632` |
| B4e | Coin tagged meta: `coin.isMeta = coin.IsMetaCurrency;` | `src/EtgMultiplayerCurrency.cs:553` (also `:1709`) |
| B4f | Loot comment: "(Hegemony credits) is not run income and stays native." | `src/EtgMultiplayerWorldLoot.cs:529` |
| B4g | Adopt counter only counts meta coins, no charge/deduct logic: `if (coin != null && coin.IsMetaCurrency) metaCoinsAdopted++;` | `src/EtgMultiplayerWorldLoot.cs:656` |
| B4h | Meta panel only locked from input during convo, no HC charge: `PauseMenuController.ForceRevealMetaCurrencyPanel` | `src/EtgMultiplayerNpcConversationLocks.cs:249` |

⇒ There is **no** HC charge/deduct/broadcast path for NPC-09; HC is deliberately left native.

### B5. Unlock / permanent flag handling — only shrine meta flags, no Breach-NPC flags

| # | Claim | Citation |
|---|-------|----------|
| B5a | Only GungeonFlags used in src are the Beholster shrine bits, "逐位镜像进各端原生 `GungeonFlags.SHRINE_BEHOLSTER_GUN_0x`" | `src/EtgMultiplayerShrines.cs:747` variant → `:994-999` |
| B5b | Shrine meta flags: `case 1: return GungeonFlags.SHRINE_BEHOLSTER_GUN_01;` … `default: return GungeonFlags.SHRINE_BEHOLSTER_GUN_06;` | `src/EtgMultiplayerShrines.cs:994` / `:999` |
| B5c | Shrine flag mask documented; no NPC rescue/unlock flags | `src/EtgMultiplayerShrineMeta.cs:45` |
| B5d | Checkpoint stores generic flags: `public readonly HashSet<GungeonFlags> flags = new HashSet<GungeonFlags>();` | `src/EtgMultiplayerHostCheckpointState.cs:41` |
| B5e | Checkpoint only special-cases character-specific flags, not NPC rescue flags | `src/EtgMultiplayerHostCheckpointState.cs:106` / `:142` |

No file defines or broadcasts a Breach-NPC rescue/unlock/元商店 stage flag.

### B6. No dedicated NPC rescue / Breach meta-shop / per-player permanent-progress file, and no unlock-notification code

| # | Claim | Citation |
|---|-------|----------|
| B6a | `grep -i 'unlock|notification|notify|toast'` for NPC/meta/breach/rescue → zero NPC-unlock notification hits; only conversation-lock/meta-panel references | `src/EtgMultiplayerNpcConversationLocks.cs:249` |
| B6b | No `MetaShop`, `MetaShopController`, `NPCDatabase`, `NPCsInBreach`, `BreachNPC` symbols anywhere in src | (no hits; nearest named NPC file only `src/EtgMultiplayerLordOfTheJammed.cs:151`) |

## C. NO-CODE determination (per the four required facets)

| Facet | Status | Evidence |
|-------|--------|----------|
| **1. World rescue state** (shared world state that "this NPC has been rescued this run/session") | **NO CODE** — "rescue" only ever names downed-PLAYER revive | `src/EtgMultiplayerLifecycle.cs:21`, `:773`, `:807`; `src/EtgMultiplayerCheckpointTransfer.cs:260` |
| **2. Per-player permanent rescue / shop stage** (each guest's own Breach meta progress, not broadcast) | **NO CODE** — no per-player NPC-rescue/shop-stage state; the only per-player receipt is a per-giver one-shot item receipt | `src/EtgMultiplayerNpcInteraction.cs:19` (`NpcGiverReceipt`), `:34`; no Breach NPC file (B6b) |
| **3. Hegemony-coin charge** (the HC cost for Ox/Cadence, Doug, Goopton, Trorc unlocks) | **NO CODE (deliberately native)** — HC excluded from team ledger and left native | `src/EtgMultiplayerCurrency.cs:469`, `:596`, `:632`; `src/EtgMultiplayerWorldLoot.cs:529` |
| **4. Actual unlock notification** (telling the player an NPC/unlock state changed) | **NO CODE** — no unlock/NPC notification path; only the native giver's local `SetFlag` | `src/EtgMultiplayerNpcInteraction.cs:190`; grep B6a |
| Breach NPC rescue entry / state-sync entry point | **NO CODE** — Breach is native-owned; only party-door/character-select admissions exist | `src/EtgMultiplayerFoyerLobby.cs:897`, `:899` |

Net: NPC-09 has **no dedicated implementation**. Partial, generic NPC plumbing exists (`NpcInteraction` guarded service entries + `SetFlag` receipt; `TalkDoerLite` conversation admission), and the codebase *deliberately* leaves Breach and HC native/per-machine — i.e. the exact behaviors NPC-09 asks to distinguish and make recoverable are unaddressed.

## D. Docs evidence

### D1. `docs/NPC联机缺口与Wiki主复核_2026-10-03.md`

| # | Claim | Citation |
|---|-------|----------|
| D1a | NPC-09/10 summary: "救援／Breach 元服务和模式启动，个人永久进度与会话世界状态分开" | `docs/NPC联机缺口与Wiki主复核_2026-10-03.md:30` |
| D1b | Roster classifies Ox and Cadence as **L/Q**: "本地元商店、救援和解锁，不广播永久进度" | `docs/NPC联机缺口与Wiki主复核_2026-10-03.md:87` |
| D1c | Bowler **L/Q/W**: "模式启用和救援；EtG 与 XtG 的前置条件分开" | `docs/NPC联机缺口与Wiki主复核_2026-10-03.md:91` |
| D1d | Professor Goopton **L/Q**: "商店/元商店/救援路径分开" | `docs/NPC联机缺口与Wiki主复核_2026-10-03.md:101` |
| D1e | Trorc **L/Q**: "本地商店与元解锁" | `docs/NPC联机缺口与Wiki主复核_2026-10-03.md:102` |
| D1f | Old Red **L/Q**: "本地商店与元解锁" | `docs/NPC联机缺口与Wiki主复核_2026-10-03.md:103` |
| D1g | Doug **L/Q**: "本地元商店、补货和解锁" | `docs/NPC联机缺口与Wiki主复核_2026-10-03.md:107` |
| D1h | Doc flags D37 source report errors and defers to source/rulings; this doc is **read-only research, not implementation or live acceptance** | `docs/NPC联机缺口与Wiki主复核_2026-10-03.md:22` |

### D2. `docs/4p-sync-and-rulings-master-2026-09-19.md` (rulings D1/D2/D28/D29/D32/D33/D37)

| # | Claim | Citation |
|---|-------|----------|
| D2a | **D1** shops intentionally not synced (local RNG shelf, local currency deduction, local purchase); "不是 desync bug，后续不要当缺陷修复" | `docs/4p-sync-and-rulings-master-2026-09-19.md:217` |
| D2b | **D2** known shop boundaries accepted; isolation audited per path | `docs/4p-sync-and-rulings-master-2026-09-19.md:218` |
| D2c | **D28** per-player independent random equipment; host slot 0 native, slots 1-3 independent draws | `docs/4p-sync-and-rulings-master-2026-09-19.md:252` |
| D2d | **D29** cultist NPC gate removed — all NPC services open to everyone, Old Man restores give-item | `docs/4p-sync-and-rulings-master-2026-09-19.md:253` (restated `:2302`) |
| D2e | **D32** Hegemony coin per-machine independent (meta progress is save-level, each machine its own) | `docs/4p-sync-and-rulings-master-2026-09-19.md:256` (restated `:2306`) |
| D2f | **D33** unlocks/achievements/meta progress independent per machine, but shortcuts host-authorized in session | `docs/4p-sync-and-rulings-master-2026-09-19.md:257` (restated `:2307`) |
| D2g | **D37** shop local deduction kept; wallet state after deduction must enter a recoverable path so reconnect restores the correct balance | `docs/4p-sync-and-rulings-master-2026-09-19.md:261` (restated `:2311`) |
| D2h | Meta-save data list (unlock flags, HC, Frifle hunt, **Cell rescues**, shortcuts, shrine counters, Breach NPC positions, Sorceress/Daisuke/Tonic/Bowler toggles) | `docs/4p-sync-and-rulings-master-2026-09-19.md:2263` |
| D2i | HC unlock costs: Ox/Cadence 682 HC, Doug 852 HC (+all-buy Gilded Bullets), Goopton 146 HC, Trorc 124 HC | `docs/4p-sync-and-rulings-master-2026-09-19.md:2289` |
| D2j | §6.1 ruling index rows for D29/D32/D33/D37 (open-all NPC, HC independent, unlock independent + host-authorized shortcuts, shop local deduction) | `docs/4p-sync-and-rulings-master-2026-09-19.md:2302`–`:2311` |

## E. Summary

- **Requirement**: `GOAL.md:428`–`431` (unchecked) asks to separate 4 facets and add missing entry/state-notification/recovery, without broadcasting writes into other players' saves.
- **What exists**: generic guarded NPC service entry hooks (`src/EtgMultiplayerNpcInteraction.cs:31`,`:34`) + a local `SetFlag` receipt (`:190`); `TalkDoerLite` conversation admission (`src/EtgMultiplayerNpcTalkAdmission.cs:25`); native-owned Breach (`src/EtgMultiplayerFoyerLobby.cs:897`); HC and shop deliberately native/local (`src/EtgMultiplayerCurrency.cs:469`; `src/EtgMultiplayerWorldLoot.cs:529`).
- **What is missing (NO CODE)**: (1) world NPC-rescue state, (2) per-player permanent rescue/shop stage, (3) HC charge for NPC-09 unlocks, (4) actual unlock notification — plus any Breach NPC rescue entry point.
- All "rescue" identifiers in src refer to downed-**player** revive, not NPC rescue.
