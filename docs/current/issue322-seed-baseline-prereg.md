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

| floor:seed:saveMode | room | dungeonSha | source |
|---|---|---|---|
| 2:892748981:unlocked | MeduziRoom01 | 268572BE | build/lane-82-go82/native-82-20261025-073455/A/player.log:4010 |
| 1:892756900:fresh | GatlingGullRoom02 | 1A44D5A5695EAE3BAFB5FD7EBB7F5346917213B57D83FF21016E0E68D60197A2 | build/238-floors5-q1-20261020-0052/evidence/A-boss-egress.tsv |
| 1:892756900:unlocked | GatlingGullRoom05 | 1A44D5A5695EAE3BAFB5FD7EBB7F5346917213B57D83FF21016E0E68D60197A2 | build/lane-91-a1/native-pilot-gob3fh-descend-baseline/cycle-1/A-generated-objects1.tsv:479 |
| 1:892748981:fresh | BulletKingRoom01 | 1A44D5A5695EAE3BAFB5FD7EBB7F5346917213B57D83FF21016E0E68D60197A2 | build/lane-91-a1/native-pilot-gob3fc/cycle-1/A-generated-objects1.tsv:7 |
| 1:892780657:fresh | BulletKingRoom01 | 61EE20B3 | build/generation-probe-20261025-083118-934-fb16c1/seed-room.tsv |
| 5:892748981:unlocked | DraGunRoom01 | 3147206417543062B06CA43AD6602AED4B5F14D0BB32C46A93674FF9EC2B4546 | build/lane-245-b1/native/20261023-0832-245b1-fivefloor/native/A-generated-objects5.tsv:85 |
| 5:861003981:fresh | DraGunRoom01 | B039BE1C | build/generation-probe-20261025-083118-934-fb16c1/seed-room.tsv |
| 4:10:fresh | HighPriestRoom01 | 6BFBF703 | build/generation-probe-20261025-083840-986-53d0ec/runtime/generation.tsv |
| 2:3:fresh | BeholsterRoom_AG&D_04 | 52C6F13C | build/generation-probe-20261025-083840-986-53d0ec/runtime/generation.tsv |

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

当前 commit `cf2723be`（base `bae75cc8`），仅 `tests/run_generation_probe.ps1` + `tests/GenerationProbe.cs`；patch 三字段：`sha256=268ae2375e383a08d8190ec7a0edca0b6ae6980485f2de5832d979b40d90926a` / `20236 B` / `2 文件`；旧 `-Seed`/`-Floor` 编译不回归。最终基线/Beholster/gate 改动另以 #322 增量签，不混 #86。
