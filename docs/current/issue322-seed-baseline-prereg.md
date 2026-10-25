# #322 Boss 夹具 seed/route 基线统一修复（PREREG）

## 范围

本票独立于 #86，不复用 #86 的 patch/plan/戳。只做四件事：

1. 用 `ProbeBossRoutePlan` 的检测能力为 Beholster / BulletKing / HighPriest / Dragun 枚举专属 seed；
2. 基线表每行四字段：`floor:seed:saveMode -> room.name`，并附 `dungeonSha` 与来源路径；
3. Beholster 用 `namePattern` 前缀 + `bossGuidSeen` + `bossPlacedCount` 双判据；
4. `check-fixture-conformance.ps1` 增“不同 boss 夹具 seed 必须唯一”的断言和复制同 seed 负控。

## 扫描入口

`tests/run_generation_probe.ps1`：

- 新增 `-Pairs '<floor>:<seed>,<floor>:<seed>'`，probe 侧读 `-etgm-gen-pairs` 后**按对循环**；旧 `-Seed`/`-Floor` 笛卡尔积行为不回归。
- 非法对 fail-closed：`2-3`、`2:`、`2:3,2:3` 均抛 `INVALID(pairs:entry|range|duplicate)`，不静默跳过。
- `-SaveMode` **只作收据标签，不切存档**；fresh 必须显式 `-FreshSave`，unlocked 不带 `-FreshSave`。
- 三个布尔 `-LaunchGame -UserAuthorizedLive -SaveProtectionWaived` 与两个目录全部显式才放行；缺一 fail-closed；`ProbeRunRules.ps1` 未改。
- 收据：`seed-room.tsv` 每行 `seed/floor/room/dungeonSha/saveMode`，并附 `generation.tsv` 路径；`save.real=` / `save.isolatedCopy=`。

离线自证日志：`build/seed-offline-selfcheck.log`（四态：reject/reject/reject/pass）。

## 扫描矩阵

窗口 A（fresh，8 run）：`1:892756900`、`1:892748981`、`1:892780657`、`2:3`、`2:10`、`4:10`、`5:861003981`、`5:892748981`。

窗口 B（unlocked，5 run）：`1:892756900`、`2:892748981`、`2:3`、`4:10`、`5:892748981`。

Beholster 目标楼层按已观测 `_AG&D_04` 的生成扫描先按 floor 2 记录，收据注明“假设 floor 2，待真实窗确认”；HighPriest 必须 floor 4。停止条件：目标 boss 首次命中后同 boss 候选不再跑；真实存档 6 件 sha256 任一变化立即 `STOP + BLOCKED(save-risk)`。

## 基线表

`tests/ProbeBossRoutePlan.ps1` 的 `$script:BossSeedRoomBaselines` 每行带 `room/dungeonSha/saveMode/source`。已录入证据：

初版草表已被下方 GO-SEED-1b 八行表取代，不再作为基线：BK 两候选两源结论相反（详见「显式放行与未命中」），Beholster 2:3/2:10 只 pending-scan；草表的 BK/Beholster 行不得用于任何 expectedRoom/seed 赋值。

`seed 必须按 boss 唯一，禁止复制。` seed 0/缺省且 pin 的夹具不进入唯一性集合。

## Beholster 判据

`fixture.json`：

```json
"expectedRoom": {
  "namePattern": "BeholsterRoom",
  "allowed": ["BeholsterRoom_AG&D_02", "BeholsterRoom_AG&D_04"]
}
```

收据同时留 `room.name` 与 `bossGuidSeen`；身份判据为 `bossGuidSeen == 4b992de5b4274168a8878ef9bf7ea36b` 且 `bossPlacedCount=1`。负控：换 bossGuid ⇒ `INVALID(fixture:boss-guid-mismatch)`；换 namePattern ⇒ `INVALID(fixture:seed-baseline-diverged)`。

## 送签身份

初版矩阵 commit `cf2723be`（base `bae75cc8`）已签；本收口批 rebase 到 `ce23d738`，patch 三字段与 PREREG 三字段由交付报文重新给出，不复用 `565eab75`。最终基线/Beholster/gate 改动仍以 #322 增量签，不混 #86。

## GO-SEED-1b 实测（2026-10-25）

| floor:seed:saveMode | room | dungeonSha | source |
|---|---|---|---|
| 1:892756900:fresh | GatlingGullRoom02 | 14EE4E60 | build/generation-probe-20261025-090606-810-3a02ed/seed-room.tsv |
| 1:892756900:unlocked | GatlingGullRoom05 | F0596608 | build/generation-probe-20261025-090711-467-2ae506/seed-room.tsv |
| 2:892748981:unlocked | MeduziRoom01 | 27659FC7 | build/generation-probe-20261025-090711-467-2ae506/seed-room.tsv |
| 4:10:fresh | HighPriestRoom01 | 6BFBF703 | build/generation-probe-20261025-090606-810-3a02ed/seed-room.tsv |
| 4:10:unlocked | HighPriestRoom01 | 9C8F5B5E | build/generation-probe-20261025-090711-467-2ae506/seed-room.tsv |
| 5:861003981:fresh | DraGunRoom01 | 848BD13E | build/generation-probe-20261025-090606-810-3a02ed/seed-room.tsv |
| 5:892748981:fresh | FusebombRoom01 | 313D769E | build/generation-probe-20261025-090606-810-3a02ed/seed-room.tsv |
| 5:892748981:unlocked | DraGunRoom01 | 2EF2BB14 | build/generation-probe-20261025-090711-467-2ae506/seed-room.tsv |

**同 seed 同层随存档模式改变结果**：`5:892748981` fresh→FusebombRoom01，unlocked→DraGunRoom01 ⇒ 不带 saveMode 的基线行等于没用。

**Beholster**：GO-SEED-1b 的 `2:3`/`2:10` 两模式都出 `BeholsterRoom_AG&D_04`，但探针不产 `bossGuidSeen`/`bossPlacedCount` ⇒ 只记 `pending-scan`，不把房间名当身份；#82 的双判据要等 `GenerationProbe` 的 BOSSROOM 身份列自证后再收口。

## 方法学：reject 日志行号作为修订指纹

以后所有 reject 证据日志必须同时带**抛出行号**；行号能把日志钉到被签源码修订，单靠消息文本不够。`build/322-pairs-reject.log` 摘要 `sha256=5d9a0d816efcd063849220c4169255ca7f52b8223545bb07b5175d4865fc4008`，三条消息行如下：

- `INVALID(pairs:entry) '2-3'; expected floor:seed.`（`run_generation_probe.ps1:27`）
- `INVALID(pairs:duplicate) '2:3'.`（`:31`）
- `INVALID(pairs:entry) '2:'; expected floor:seed.`（`:27`）

收口批另产 `build/322-pairs-reject-exitcodes.log`（sha256 `c415e04ac9469d4c08e709e927fc9f8d014a9a2917fb2d1fce0f7fa0fe8969a7`），三个 case 均实测 `exitcode=1`；与上面的 `5d9a0d81…` 摘要并存，前者保留消息/行号，后者保留实测退出码。`build/` 属清理范围，不能只留磁盘。

## BOSSROOM 身份列

`GenerationProbe` 现在输出 `BOSSROOM <roomName> guid=<bossGuid> placed=<n>`；自证用 `-SelfTest` 注入已知 Beholster guid `4b992de5b4274168a8878ef9bf7ea36b`，并断言 `placed=1`。离线结构测试 `tests/test_generation_probe_bossroom_identity.ps1` 已过 8/8（含 `-SelfTestWrongGuid` 入口）；原生自证待 prometheus 在 GO 窗口运行。
### 基线可复算纪律

每一行必须同时有 `source` + `dungeonSha` + `saveMode`，缺一不得用于任何 `expectedRoom`/`seed` 赋值。GO-SEED-1b 两份来源 tsv：

- A `build/generation-probe-20261025-090606-810-3a02ed/seed-room.tsv`：sha256 `917f94b595753cc65e7afcca34b1e13822ff7cc63f832db68e52996eeacadfab`，9 行（1 表头 + 8 数据）
- B `build/generation-probe-20261025-090711-467-2ae506/seed-room.tsv`：sha256 `f71d10771e74e22b07a8304b9860bb9c4d5b75a73fa3ec7dbcbc13b3c1e03722`，6 行（1 表头 + 5 数据）

### 显式放行与未命中

- **ammoconda**：`seed=892748981 / floor=2 / unlocked` 基线是 `MeduziRoom01`，期望 `BashelliskRoom01`；靠 `pinBossRoom=true` 显式放行已知分叉，**不是证据支持 Bashellisk**，不得写成命中。
- **BulletKing**：两候选是**两源结论相反**，不是单纯 `missed`：A `build/322-seed-evidence/...fb16c1/seed-room.tsv:22` 给 `892780657/1/BulletKingRoom01/61EE20B3`，B `build/generation-probe-20261025-090606-810-3a02ed/seed-room.tsv` 给同 key `GatlingGullRoom02/3098D2B7`；`1:892748981:fresh` 旧 64 位行也与今日 `GatlingGullRoom02/DD7DC32F` 冲突。故不入基线表，`pinBossRoom=true` 只是显式放行；旧 64 位 sha 若再引用必须拆成 `dungeonSha64=`。**BK 收据必须打印 `seedBaseline=unknown`，不得省略**（pin 放行不等于基线命中）。
- **HighPriest**：`fixture.seed=10` 来自基线行 `4:10:fresh -> HighPriestRoom01 / 6BFBF703`（A 窗口）；`4:10:unlocked` 同房不同 sha `9C8F5B5E`（B 窗口）。`pinBossRoom=false`，用基线校验。

### 夹具 seed 核

| fixture | seed | 是否需改 | 依据 |
|---|---:|---|---|
| gull | 892756900 | 否 | `1:892756900:fresh/unlocked` 两行 |
| bulletking | 892780657 | 否（但只 missed/pin） | `1:892780657:fresh` 未命中，不入基线 |
| beholster | 3 | 否（pending） | `2:3` 仅 pending-scan，无 boss guid |
| dragun | 861003981 | 否 | `5:861003981:fresh -> DraGunRoom01 / 848BD13E` |
| highpriest | 10 | 是，已改 0→10 | `4:10:fresh -> HighPriestRoom01 / 6BFBF703`（A 窗口） |

### 本批不含（明确）

**本批不含 `FIXTURE_SEED_BASELINE_DECLARED` 与 `DRIVER_IDENTITY_SECONDS_MATCH_FIXTURE`，另交 #86 收口批。** `BOSS_FIXTURE_SEED_UNIQUE` 使 conformance 断言数 73→75，台账由 #86 同步。

### BOSSROOM 负控

`-SelfTestWrongGuid` 把注入 guid 改为全零但期望仍为 Beholster guid，必须输出 `CHECK False` 并 `FAIL`；只有 `-SelfTest` 的正确 guid 路径才可 PASS。当前只有静态 8/8（含负控）可核，原生 `-SelfTest`/`-SelfTestWrongGuid` 待 GO-89/92 窗口，不写“已验证”。
