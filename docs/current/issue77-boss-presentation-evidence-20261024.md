# #77 子弹王表现证据回执（2026-10-24）

- 状态：`native_status=not_run`，`performance_status=not_run`，`close_eligible=false`
- 基线：main 6d5293b（main-moved 后 rebase/ff）；本轮提交范围：tests-only（driver/record/wrapper/fixtures/analyzer/docs）；共享登记待 W-SHARED-3。
- 本文件在 prometheus 跑完 native 后由 lane 填写；未跑之前任何编译/离线通过都不算票面通过。

## 已执行的离线门

| 门 | 命令 | 结果 |
|---|---|---|
| 真实 runner compile-only | run_real_play_probe.ps1（无 -LaunchGame，-ProjectileInstance boss-presentation-bulletking） | PASS：RUN build/real-play-20261024-041657-191 → COMPILE-ONLY NOT-LAUNCHED，无 error CS |
| wrapper 离线契约 | test_boss_presentation_bulletking_native.ps1 -ValidateOnly | PASS（见 build/lane-77-a1/offline-gates-20261024.txt） |
| analyzer 离线契约 | analyze_boss_presentation_bulletking.py --offline | PASS |
| wrapper 负控 | record fixture_health 改 1000 | RED（拒绝 1000 血） |
| analyzer 负控 | 同上篡改 | RED（record.fixtureHealth=false） |
| analyzer receipts 正控 | 合成 A/B 收据（3 case × 1 repeat，items 全 equal，windowFrames>0） | PASS |
| analyzer receipts 负控 | 合成收据 windowFrames=0 | RED（window-empty 判失败） |

## a3 wrapper 修复与离线门（2026-10-24，base 7c4dfb3）

- 首窗失败原文：`INVALID(wrapper:param-binding:117)`；`Split-Path -LiteralPath $ProductPath -Parent` 在 PS7 抛 `Parameter set cannot be resolved`，1 秒零副作用。
- 修复：`Split-Path -Path $ProductPath -Parent`（现 :114）；`tests/` 全树 grep `Split-Path -LiteralPath ... -Parent` = 0 命中（修前全树仅此一处）。
- `-ValidateOnly` 的 exit 已后移到 `$argv` 组装与 `ProductPath→manifestPath` 解析之后；无 `-ProductPath` 时用 `build\validate-only\EtgMultiplayerMod.dll` 执行同一绑定并标 `productPathSource=validate-only-probe`。输出新增 `manifestPathResolved`、`authorizationFlags`、`wrapperSha256`。
- 三旗显式：`$authorizationFlags = @('-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived')` 字面量 token；native argv 用 `@($argv) + $authorizationFlags + ...` 并逐项断言；`-ValidateOnly` 输出该数组。
- 新增 `-CompileOnly`：不带 `-LaunchGame`、全新 `build/` 子目录；断言 `compileExit=0`、`RealPlayProbe.dll` 存在、`error CS`=0。

| a3 离线门 | 命令 | 结果 |
|---|---|---|
| ValidateOnly 正控（无参） | `... -ValidateOnly` | PASS：`manifestPathResolved=...\etgm-77-a3\build\validate-only\result.json`；`authorizationFlags` 三旗齐全；`wrapperSha256=BFB25A5F…` |
| ValidateOnly 正控（真实 DLL） | 同上 + `-ProductPath ...\multiplayer_mod\build\EtgMultiplayerMod.dll` | PASS：`productPathSource=argument`；`manifestPathResolved=...\multiplayer_mod\build\result.json` |
| ValidateOnly 负控 | 临时副本恢复旧 `Split-Path -LiteralPath ... -Parent` | RED：`Parameter set cannot be resolved...`（证明 exit 已过 :114；临时副本已删） |
| PS7 绑定对照 | old / new | old RED 同原文；new 返回 `C:\a` |
| tests 全树 grep | `Split-Path -LiteralPath ... -Parent` | 0 命中 |
| `-CompileOnly` | `... -CompileOnly -ProductPath ...\multiplayer_mod\build\EtgMultiplayerMod.dll -Out ...\etgm-77-a3\build\lane-77-a3\compile-20261024-0752` | PASS：`compileExit=0`、`error CS`=0、`COMPILE-ONLY NOT-LAUNCHED`=1、`RealPlayProbe.dll` 5,106,688 B SHA256 `35AFDCF6…`、EtG=0；轻量日志见 `build/lane-77-a3/compile-20261024-0752.log` |
| compile 并发说明 | 前 2 次 `REJECTED Another controlled probe is active.` | 全局 runner mutex 被其他 lane 占用（0.3s 拒绝、未编译、无游戏）；第 3 次在空槽通过，不计产品/夹具失败 |

- 修复后 wrapper：SHA256 `BFB25A5FA48DE9D794F956A8C88210CF50FCA2F0EFD885C0EBF510B83A6A6FBF` / 17,023 B / 272 行。
- 本 lane 未跑 native；Motion 窗由 prometheus 执行，`native_status=not_run` 与 `close_eligible=false` 不变。

## 产品缺口候选：boss 未登记 enemyStates（a3 只读复核，2026-10-24）

统一 token：`UNCOVERED(product-gap:boss-not-registered-in-enemy-states)`（供 #77/#88/#92 关联跟踪）。

**#77 结论：此缺口不成立** —— 产品已把 Bullet King 登记为 `enemyStates[0]`，本窗失败来自夹具把合法 wire id 0 当作“未登记”哨兵，不是产品注册缺失。

### 产品注册链（file:line）

- 表与状态：`src/EtgMultiplayerMod.cs:897` `Dictionary<int, EnemyState> enemyStates`；`EnemyState.actor` :689-691；写入口 :2260-2345，写入点 :2335-2343。
- 入口 hook：`src/EtgMultiplayerMod.cs:1081-1085`（Harmony prefix 挂 `AIActor.OnEnable`）→ `EnemyEnableHook` :2252-2258 → `OnEnemyEnabled` :2260。
- 判据顺序（全在 `OnEnemyEnabled`）：`spawningDummy` :2262；`SuperReaperController` :2270；`DeferCompanionAdmission` :2276 / `CompanionAdmission.ActorIsCompanion` :2277；`IsClient` 流放 :2282；`EnemyResourceIdentity(actor)` 为空 :2315-2316（`src/EtgMultiplayerEnemyResources.cs:33-41`，读 `actor.EnemyGuid`；雕像部件除外）；同层去重 :2317-2322；id 分配 :2335-2339。**此路径没有 `isBoss` / `HealthHaver` / spawn-event / 房间类型过滤**，boss 不会被类型判据排除。
- id 语义：`src/EtgMultiplayerEntityIds.cs:12-13` 明写 “enemy ids start at 0, so 0 is a live id, never a sentinel”；计数器初值 `src/EtgMultiplayerMod.cs:597`，清层归零 :4706，首只敌人 id=0。
- 缺省值对照：`EnemyIdForActor` 不存在返回 -1（`src/EtgMultiplayerMod.cs:2186-2192`）；`TombstoneLedger` 接受 0（`src/EtgMultiplayerTombstoneLedger.cs:19-31`）；核心 snap 解码注释 :3613-3621 明确 0 为 live。

### 本窗硬证据（id=0 就是 king，不是“未注册”）

- A `player.log:1528`：`boss children mapped id=0 guid=ffca09398635467da3b1f4a54bcfda80 count=1 valid=True`（产品自己的日志）。
- B `player.log:1097/1100/1436`：`dummy[0] tree guid=ffca…`、`replica silhouette id=0 guid=ffca…`、`replica visuals … last=id=0|guid=ffca…` ⇒ 客机已收到并建立 id 0 复制体。
- A `realplay.log:162`：`enemyStates=1 registeredId=0`；arena 无 AIActor（`tests/RealPlayProjectileInstanceArena.cs` 全文件 `AIActor|Spawn|Instantiate` = 0 命中），本窗唯一 AIActor 是 driver 生成的 king（`tests/RealPlayBossPresentationBulletKing.cs:1269-1270`），toadie 尚未 spawn；首只分配 = 0。`enemyStatus sent=1` 与之互证。
- 夹具缺陷：`tests/RealPlayBossPresentationBulletKing.cs:1198-1209` 的 `BossPresentationKingRegistered` 以 `id=0` 起始并 `return id != 0`，把合法 id 0 当“未登记”；A `native/A/projectile-instance.json` 的 `INVALID(registration-precondition)` 由该检查产生（非产品）。
- 正确判据（描述，不改代码）：应判断“字典中存在 `actor` 引用”；不存在用 -1 / 显式 bool，不占用合法 id 0（产品侧 `EnemyIdForActor` 已用 -1 的同一约定）。本票夹具缺陷登记：`UNCOVERED(fixture:registration-check-zero-id)`。

### 与 #88/#92 的关联（候选，不是本票裁定）

- 本票证明“0 是合法 id”且核心注册/复制路径接受 0；因此 #88 `deathShows=0`、#92 `replicaSeen=false` **不能**再用“boss 未注册”解释。
- 但产品内仍存在“0 当哨兵”的其它通道，若该实体恰是楼层首只敌人（id=0）会被静默丢弃：`src/EtgMultiplayerEnemyShardFx.cs:165` `… wireId == 0) return;`、`:213 if (wireId == 0) return;`；`src/EtgMultiplayerMineFlayerTrailCapture.cs:83` `return id != 0 && …`。这些是 #88/#92 应各自对照自己观测通道的候选检查点（本票不代裁）。
- `UNCOVERED(product-gap:boss-not-registered-in-enemy-states)`：**#77 撤回**；保留为 #88/#92 关联 token 时须注明 #77 已证伪。

## Native 结果（w2，2026-10-24）

- **结论：`INVALID(fixture:registration-check-zero-id)`** —— wrapper 修复与双端启动均成立；产品已把 Bullet King 登记为 `enemyStates[0]`，是夹具 `BossPresentationKingRegistered` 把合法 id 0 当“未登记”，不是产品注册缺口（详见上节）。
- 窗口：runId=`native-77-motion-w2-gob3dc`；A/B 双端启动；A 在 40.21s 写 `invalid:registration-precondition` 后收窗（jobSeconds=208）；`cases=[]`、wrapper receipts=0/3、`productVerdict=none`、`productAcceptance=false`。`probe 900s` 不适用本票：本票在 40.2s 判无效后收窗，没有 900s 观察段。
- 产品侧 id=0 证据：A `player.log:1528` `boss children mapped id=0 guid=ffca09398635467da3b1f4a54bcfda80 count=1 valid=True`；B `player.log:1097/1100/1436` `replica silhouette id=0 guid=ffca…` / `replica visuals … last=id=0|guid=ffca…` ⇒ 客机已建立 id 0 复制体；A `realplay.log:162` `enemyStates=1 registeredId=0` 是同一事实。
- 保留证据 SHA256：`bulletking-intro-events.tsv DD35448BB03F536C52340878C4F755B7B07F99A9AFFAE9AADC36DE8F4CE31D5C`；`frames 2628A02DF9AF20E36E58BD4C1377C30036C0DC427BCEAD0C89FAF1DD871AD24A`；`children 10B49F7523F44228B57BB363248CE1F33E00CE3CA99D14136CBC2E773D382F21`；`samples 1115724A85E420ABD9A8A0C07C735BA95065B6FA1818F5C6E7368D8DC06D718C`；`native/result.json BEE49D11738E061BE3A61490EC0B6A774160E4FDB02C712ABBB8B24398DA76B3`；`A/projectile-instance.json A830EB584F4AE8AB3B220D47C54F62C5DF9C5457DA04ED104957536D2CA61081`；`live-authorization 2B90F09B0ACD68B84A11305D32A63CC7DA565535EBEE84B460AD0288776FE226`；`process-finalization 1C28485C1836EB2315107F2A371CC3E698B121F8FA95FAFAE8C46D7809B6CAFA`。
- 未覆盖：`UNCOVERED(no-receipts)`、`UNCOVERED(cases:0-of-3)`、`UNCOVERED(performance-axis:not-run-this-batch)`、`UNCOVERED(symptom:destroy-time-reads/nan-health/deathFrame-vs-outro/clientFrames-vs-accepted)`、`UNCOVERED(fi-009:launchGame-and-userAuthorizedLive-keys-absent)`；另有非本票项 `product-gap:boss-intro-sprite-gull-gate`、`product-gap:toadie-child-presentation`。

## 清理

- 本 lane 的 build/real-play-* 编译产物在离线门后删除；保留轻量日志到 build/lane-77-a1/。
- 不清理 local/、不删除正式插件、不改票面。
