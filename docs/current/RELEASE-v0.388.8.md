# 挺进地牢四人联机 Mod v0.388.8 说明（大白话版）

**发布时间**：2026-12-03
**版本兼容**：产品版本 `0.388.8` · 兼容代 `388` · 玩法内包 wire byte `255` · 原生网络桥接 **ABI 5 (`buildId=2026120301`)**（与 `v0.388.5` / `v0.388.6` / `v0.388.7` 相同）
**包含范围**：**PR #2121**（Batch E `#2120`）、**PR #2122**（Batch F `#2119`）、增量 `_Rooms` 隐藏房锁索引与 Abbey 下水道修复（`d13d689d`）、第 6 层客户端移动平台清理修复（`30d1f1d8`）、Batch G 6 层探针增强（`2ca264f3`），Tag `v0.388.8`（`f85b2a5f644d8f3ef560643ebe3ad54e56892405`）。

---

## 用大白话讲：这一版帮大家解决了什么？

1. **Batch E（#2120 / PR #2121）—— 矿洞油灯、收包帧预算与 Goop 重放收敛**：
   - 把“水光束灭火还是喷油”和“实体弹触发”彻底分开：水光束照矿洞油灯只熄灯不喷油、不点油、不发火花；火光束持续照射已亮油灯不再反复刷请求；实体子弹的原有引燃/喷油行为保持不变。
   - 把远端敌怪副本生成/冷却、Boss 灯光、死亡与爆炸等重活挪出收包热点并做分帧控制；补齐冷预制体刚生成就被移除时的清敌见证与同房多波清敌；Goop 重放队列设上限 512 并在安装基线时裁剪已覆盖操作，迟到包与同帧补齐缺口不会误消尾部重试。
2. **隐藏房 `_Rooms` 锁索引修复 & Abbey 下水道实机通（`d13d689d`）**：
   - 以前隐藏房入口或增量 `_Rooms` 场景里的 `InteractableLock` 可能没进索引，导致双端解锁不同步甚至 `DOOR: unresolved=1`。修好后同机双开 `FullRun Abbey` 实测 Oubliette 下水道两把门锁双向 0 `unresolved=1` 开启，并清完全部 23 房与 Blobulord（0 异常）。
3. **第 6 层（Bullet Hell）切层客户端 `NullReferenceException` 实机拦截与根治（`30d1f1d8`）**：
   - 我们把双开自动推图测试第一次一口气从第 1 层推进到第 6 层（`Forge -> EndTimes_Chamber -> Bullet Hell`），结果在客户端（`B`）抓到了一个真 Bug：当客户端玩家还站在 `EndTimes_Chamber` 的浮岛平台（`MovingPlatform`）上而主机进入黑洞切进第 6 层时，Unity 卸载旧场景不会回调 `OnExitTrigger`，客户端 `PlayerController.SupportingPlatforms`（及随从）还留着已销毁平台的引用，进 Floor 6 加载期间在 `GameActor.HandlePitChecks()` 连续抛出 5 次 `NullReferenceException`。
   - 现在我们在 [EtgMultiplayerFloors.cs](../../src/EtgMultiplayerFloors.cs) 挂接了 `MovingPlatform.OnDestroy` 前缀与 `ClearStalePlayerSupportingPlatforms`（同时覆盖随从并解绑 `DeregisterCarriedRigidbody`），并在 `FollowHostFloor` 与 [EtgMultiplayerMod.cs](../../src/EtgMultiplayerMod.cs) 的 `OnAfterLoadNextLevel()`（提前到 `if (!gm.IsFoyer)` 判断之前）全量清零残留移动平台引用。
4. **Batch F & Batch G（PR #2122 / `2ca264f3`）—— 底座收据回归与 1–6 层全程实机通关**：
   - 补强 `FullRun` 底座与协作收据回归，并在 `FloorProgression` 增加 `EndTimes_Chamber` 浮岛自动跨坑翻滚（优化包围盒邻近剪枝与低帧率阻尼）及 `HellDragZoneController` 进入 `tt_bullethell` 全链路。

---

## 实机与验证摘要

- **全量编译与核心回归**：
  - `.\build_and_run.ps1 -BuildOnly`（打 tag 前基于 `0.388.8`）：0 错误（`BUILD-OK NOT-DEPLOYED`）。
  - 核心 18 套离线回归：**18/18 通过**；`test_version_badge.ps1`：**42/0 通过**。
  - Batch E（PR #2121）专项回归与 IL 验证：油灯 125/125（+12 负控）、刷怪与清敌 110/110、Boss 灯 31/31、死亡生命周期 156/156、爆炸 150/150、收包 729/729、Goop 热路径 88/88、尾部重试 70/70；Cecil 对照 23 个 Goop 方法无新增反射或装箱。Batch F：底座 119/119（+35 负控）、协作 486/486（+98 负控）。Phase 1：`test_batch1_2095_doors.ps1`（含 `VerifyAdditiveRoomsScene`）、`test_door_state_replay.ps1 -Mutations` 375/375（+33 负控）、`test_review7_door_snapshots.ps1` 375/375、`test_pending_lifetimes_2105.ps1` 49/0。
- **1–6 层 `Bullet Hell` 双开全流程实机（`build/real-play-floorprog6-g-r11`）**：
  - `native/result.json` 为 **`status: PASS`**，主/客机 `A` 与 `B` 均输出 `PROGRESSION PASS floors=6 departures=5` 与 `PASS real play`。
  - 第 1 至第 6 层（第 6 层为 `tt_bullethell`，指纹 `3EFF0330` / SHA `22B29756F406A2359B9016D5127F445E38A54856543205F167E019FB9030A964`）双端 `floorCounter=1..6` 与地图哈希全部一致，`hostReadyToClientReadyMs=8875`。
  - 4 份日志（主/客 `player.log`、`BepInEx/LogOutput.log`）**0 个 `NullReferenceException` / `[Error` 行**、**0 条 `DOOR: unresolved=1`**、Goop 检查点在 Floor 3（`2283/B587091A`）、Floor 4（`29/95DF6D36`）及 Floor 5/6（`0/00000000`）完全一致，无残留 `EtG.exe`。
  - 注：`tests/test_floor_progression_native.ps1` 第 381 行在 `r11` 后补齐允许第 5 层离层为 `bullet-hell`（已通过 AST 与 `r11` 10 条离层日志回放验证）。
- **双包与下载回读复验**：
  - `tools/release_packages.ps1` `Build` **468/468**、本地 `Verify` **460/460**、上传 Gitea 后下载回读 `Verify` **460/460** 全部通过。

---

## 未覆盖边界

- 公网跨机 Steam 联机长局、四人满编长局、独立第 5 层 Boss 死亡帧耗、矿洞油灯双端格子对照与重 Goop 房未在本版单独复测。
- Batch E 历史 Goop 饱和缺口 1 项、无因果挂钩模型 3 项及旧 `effects` 夹具编译问题保留现状。
- `FullRun Abbey` 在 `build/real-play-fullrun-abbey-doorfix-r4` 已通 Oubliette 全 23 房与 Blobulord，后因该局未生成 Old Crest 房停在 `CollectFullRunCrest`。

---

## 下载与升级注意（重要！）

- **第一次安装**：下载整包 [EtG-Multiplayer-v0.388.8-full-20261203.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.8/EtG-Multiplayer-v0.388.8-full-20261203.zip)，退出游戏解压至含 `EtG.exe` 的根目录。
- **已有 BepInEx 升级**：下载插件包 [EtG-Multiplayer-v0.388.8.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.8/EtG-Multiplayer-v0.388.8.zip)。若你正在从 **`v0.388.4` 或更早版本升级**，退出游戏后**务必同时替换 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 目录到 `BepInEx/plugins/`**（因为原生桥在 `v0.388.5` 已升至 `2026120301`，只换 DLL 会触发旧桥拦截）；从 `v0.388.5` / `v0.388.6` / `v0.388.7` 升级可同样覆盖更新。
- 兼容代同为 `388`，联机所有玩家仍请同步升级到 **`v0.388.8`**。
