# 挺进地牢多人联机 Mod v0.388.3 发布说明（大白话流畅度专版）

- **发布日期**：2026-12-02
- **产品版本 / 标签**：`0.388.3` / `v0.388.3`（提交 `fc6b6903`）
- **兼容代 / 内包版本**：兼容代 **`388`** · 玩法内包 wire byte **`255`** · 原生桥 **ABI 5 (`buildId=2026112704`)**
- **Gitea Release**：[`v0.388.3`（Release 29）](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.388.3)
- **安装整包**：[EtG-Multiplayer-v0.388.3-full-20261202.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.3/EtG-Multiplayer-v0.388.3-full-20261202.zip)（Asset 69，3,577,689 B）
- **插件升级包**：[EtG-Multiplayer-v0.388.3.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.3/EtG-Multiplayer-v0.388.3.zip)（Asset 68，2,981,915 B）
- **上一发行版**：[v0.388.2](RELEASE-v0.388.2.md)

---

## 这一版用大白话讲清楚：做了哪 4 大块流畅度升级？

本版覆盖自 `v0.388.2`（`6796f54e`）以来合入的 **5 个性能优化与减卡 PR**（`#2093` 对应 `#2091`，`#2094` 对应 `#2092`，`#2098` 对应 `#2095`，`#2100` 对应 `#2096`，`#2102` 对应 `#2097`）：

### 1. 满屏弹幕全面减卡：敌弹海、激光、残影、爆炸音效全都不堵了（PR #2093 / #2094）
- **敌弹海自动降频省流 + 热路径零分配**：密集敌弹海不再固定高频率发位置纠偏包，密度升高时自动降频（200 曲线弹 2 秒压测记录与带宽从 `309.4 → 154.7 kbps` 降 **50%**），并把热路径、对象池刚体恢复和列表改为零堆分配，继续泛化我方分段直线拐点接力。
- **残影上限 + 特效音效合并池化 + 激光网格复用**：限制子弹残影并发上限；全屏爆炸/销毁时的 `0x67` 音效风暴（`60 → 10` 包，减 **83%**）与 `0x3D` 爆炸特效风暴（`40 → 6` 包，减 **85%**）同格合并限流；爆炸声源与敌人表现体改走对象池复用；激光网格渲染直接复用顶点/法线/索引缓冲。

### 2. 砍掉主线程“隔一秒抖一下 + 隔几十秒冻半天”的隐形元凶（Batch 1 · PR #2098）
- **不再每帧重算全层地图哈希**：`LogFloorFingerprint()` 先做早退判断再算哈希，稳态直接降到 **0 B**（36,000 帧离线压测 `137,963,264 B → 0 B`，耗时 `460.16 → 8.29 ms`）。
- **不再每 2.5 秒全堆扫描一次隐藏层机关**：`HiddenFloorSceneCache` 改为按层扫描 + 按需补充，**主机 `tail` 平均帧耗时暴降 89%**（`0.657 → 0.074 ms/帧`），`TickBossFlawlessTracking` 改为零分配 `GetActiveEnemies(RoomClear, ref scratch)`。
- **消除静态碰撞重算、心跳误清就绪状态与同步刷盘风暴**：静止队友代理不再每帧 `Reinitialize()`，且 `0x0C` 瞬时未就绪不再把 `loadedFloor` 清零（2,048 次门重放全场景扫描 `6,144 → 0 次`）；`fileLog` 取消逐行同步 `AutoFlush` 并合并稳定窗口日志（50,000 行写盘刷新 `50,001 → 50 次`，5 场真实历史日志估算少写 **85.43%** 字节）。

### 3. 堵上收发包内存漏洞，关掉没人拿道具时的空转广播（Batch 2 · PR #2100）
- **收包池分级分桶 + 世界包原位零拷贝校验**：解决旧池超过 64 种包长后永久失效的问题（30 万次收包压测 `186,955,808 B → 0 B`，吞吐 `14.05 → 17.31 M 次/s`），世界信封校验及借用扩展至同步消费型 handler。
- **Steam 鉴权加缓存防卡主线程**：`SteamInboundStillAuthorized()` 改缓存 + 连接态约束，12 万包鉴权查询 `3,600 → 51 次`。
- **无人持有停发空转包**：全队未持有超热表（`0xFE` `14,400 → 120`）、血围巾（`0xDB` `3,846 → 120`）、反射能力（`0xC1` `600 → 0`）或无增援特效（`7,200 → 60`）时大幅压降空闲包量。

### 4. 过去场景 / 陷阱 / Boss 与长局多人音效减负（Batch 3 · PR #2102）
- **过去场景（`0xF5`）瘦身 97%**：静态场景帧合并与增量门控（4,320 → 2,160 包，体积 `22.58 MB → 0.68 MB`）。
- **陷阱未命中缓存告别 7 连全图搜索**：30,000 次未命中压测 `1,941.46 ms → 39.39 ms`，分配 `5.28 MB → 0 B`。
- **无 Boss 零空包 + `0xAD` 去重 + 音频 ACK 减负**：无 Boss 时不发空帧（4,000 → 0 空包）；`0xAD` 子部件去重压缩（`60,000 → 6,000` 包，`348.16 MB → 4.98 MB`）；音频重复 ACK 抑制（`24,576 → 6,144` 包）。

---

## 实测对比（同机同种子首层战斗双开 3,120 帧，`exceptions=0`）

| 指标（主机 / 客机） | 优化前基线 | Batch 1 | Batch 2 | Batch 3（当前） |
|---|---:|---:|---:|---:|
| `ALLOC-ATTR modKB/f` | 19.17 / 18.86 | 14.65 / 11.98 | 11.90 / 8.12 | **11.28 / 8.27** |
| `ALLOC-ATTR pre / mid`（KB/f） | 9.29·9.26 / 13.85·4.27 | 4.30·9.67 / 7.36·3.90 | 2.40·8.80 / 4.20·3.23 | **2.25·8.35 / 4.25·3.32** |
| `PROFILE tail`（ms/f） | 0.657 / 0.031 | 0.071 / 0.029 | 0.082 / 0.033 | **0.074** / 0.031 |
| `PROFILE session`（ms/f） | 0.315 / 0.210 | 0.136 / 0.141 | 0.150 / 0.154 | **0.144** / 0.144 |

---

## 安装与升级说明
- **联机版本要求**：兼容代 **`388`** · 玩法内包 wire byte **`255`** · 原生桥 **ABI 5 (`buildId=2026112704`)**。**请主机与所有客机一起升级到 `v0.388.3`**，不可与 `0.386` / `0.387` 或更早版本混连。
- **第一次安装（整包）**：退出游戏后下载 [EtG-Multiplayer-v0.388.3-full-20261202.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.3/EtG-Multiplayer-v0.388.3-full-20261202.zip)，解压到含 `EtG.exe` 的目录（会覆盖 `doorstop_config.ini`，自定义过请先备份）。
- **已有 BepInEx（升级包）**：退出游戏后下载 [EtG-Multiplayer-v0.388.3.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.3/EtG-Multiplayer-v0.388.3.zip)，将包里的 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 目录一起换到 `BepInEx/plugins/`（不要只换 DLL）。

## 本版校验记录
- `.\build_and_run.ps1 -BuildOnly`：`BUILD-OK NOT-DEPLOYED`（0 错误）
- `.\tests\test_playtest_20261201_regressions.ps1`：`checks=32 failures=0`
- `.\tests\test_bouncy_shot_perf_goop.ps1`：`checks=25 failures=0`
- `.\tests\test_bullet_hell_vfx_audio_pool.ps1`：`BULLET_HELL_VFX_AUDIO_POOL checks=10 failures=0`
- `.\tests\test_bullet_hell_audit_stress.ps1`：`BULLET_HELL_AUDIT_STRESS checks=12 failures=0`
- `.\tests\test_version_badge.ps1`：`VERSION-BADGE checks=42 failures=0`
- `.\tools\release_packages.ps1`：`Build` `checks=468`、本地 `Verify` `checks=460`、上传 Gitea 后下载回读 `Verify` `checks=460` 全部通过（未永久部署到游戏正式 `BepInEx/plugins/`）。
