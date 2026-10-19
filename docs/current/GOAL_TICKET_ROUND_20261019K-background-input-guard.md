# 20261019K 背景输入守卫 / Boss 入场快速解锁 / 行走卡死兜底

范围：#23（实机体验与卡顿）、#245（夹具行走卡死）。产品只改输入表现与 Boss 入场解锁时机，
不改网络、伤害、坐标权威；夹具改动只影响测试走位。

## 1. 背景输入守卫（新增，已验证-人工）

根因：插件在 `Awake()` 设了 `Application.runInBackground = true`（联机必需，切出去的窗口要
继续模拟与联网）。Update 继续跑，ETG 就把**全局鼠标**当输入源：

- 瞄准：`PlayerController.DetermineAimPointInWorld()` 直接读 `Input.mousePosition`
  （`decompiled/PlayerController.cs:6697`）；
- 镜头：`CameraController.GetCoreOffset(..., allowAimOffset)` 用鼠标位置做偏移
  （`decompiled/CameraController.cs:401`）；
- 切枪：滚轮绑定 `GunUpAction/GunDownAction`（`decompiled/GungeonActions.cs:519-520`），
  Windows 默认“悬停时滚动非活动窗口”，光标停在窗口上即可触发。

修复（`src/EtgMultiplayerBackgroundInputGuard.cs`，未聚焦时）：

| 钩子 | 未聚焦行为 |
| --- | --- |
| `BraveInput.IsKeyboardAndMouse(bool)` | 返回 false（瞄准回退手柄零向量、滚轮切枪被忽略） |
| `PlayerController.DetermineAimPointInWorld()` | 直接返回上一次 `unadjustedAimPoint`，不按鼠标重算 |
| `CameraController.GetCoreOffset(...)` | `allowAimOffset = false` |

焦点变化写一行 `BACKGROUND-INPUT-GUARD active/inactive focused=0/1`；`ETGM_BACKGROUND_INPUT_GUARD=0` 可关。

证据：

- `build/flowrun-20261019-1630-guard2b/native/B/BepInEx/LogOutput.log`：
  `BACKGROUND-INPUT-GUARD installed=3/3 enabled=True`、`inactive focused=1`、`active focused=0`；
- 用户实机确认：“现在滚轮和画面不会被我鼠标影响了”（**已验证-人工**）；
- 自动化核验（守卫生效期间滚轮切枪计数为 0）**未验证**：该轮两侧 `gun=338` 全程未变，但夹具
  本身会强制武器，不能单独作为守卫证据。

## 2. Boss 入场后客机多冻结约 3 s（已改，未验证）

证据（`build/flowrun-20261019-1555-doorpush5
ative`）：

- 主机 A `BOSS-GULL intro end` utc `2026-10-19T07:50:41.735`；
- 客机 B 同一房间 `BOSS-GULL intro end` utc `2026-10-19T07:50:44.751`，差值 **3.02 s**；
- 3.0 s 正好等于 `TickBossSync` 关闸分支里的 `BossGateClosedRescueSeconds` 连续关闭阈值。

修复：`src/EtgMultiplayerBosses.cs` 的 `TickBossSync`——当主机帧仍然新鲜（`<=3 s`）且已不带 bit0
（主机入场结束）时，**立即** `EndClientBossIntro()`，不再等满 3 s 救援窗口。保留原有 3 s 救援
路径处理“主机真的停发”的死锁。

验证状态：**未验证**。下一次进 boss 房时对比 A/B 的 `BOSS-GULL intro end` utc 差值应降到广播周期
（<=0.2 s）量级。

## 3. 夹具行走卡死 #245（已改，2 层已验证；5 层进行中）

证据（三次五层运行都在同一处失败）：

- `COMBAT-WALK-FAILED reason=room-deadline room=Hollow_Wizards_First_Rule_001 target=Connector_SpookyCatacomb_002`；
- 停点 `(168.5, 112.1)`：北面 `tile(168,111)`、西面 `tile(167,112)` 都是碰撞体；
  原生路线却一直返回 `next=(168.5,111.5)`（墙格），台阶 16 向探针也出不去，耗满 75 s 房间截止。

本次四处改动（`tests/RealPlayCombat.cs`）：

1. 台阶交还控制权需真实接近：距离缩短 >=2 或已在目标 <=3 内（`CombatWalkMayRelease`）；
2. 每房最多 3 次接管改成 **8 s 冷却**，仍由房间截止兜底；
3. 距连接门 <=3 个单位时直接朝门心推（`CombatWalkSteerOrDoor`），不再依赖只走可站立格的探针；
4. 连续 6 s 位置不动（>0.35 单位才算动）时，传送到本房间离中心最近的可站立格，限 2 次，
   写 `COMBAT-WALK-WARP room=... from=... to=... seconds=...`。

验证：`flowrun-20261019-1615-guard2`、`flowrun-20261019-1630-guard2b` 均 `PROGRESSION PASS floors=2`；
5 层回归 `flowrun-20261019-1645-guard5` **进行中**，结果另记。

## 4. 客机单次 671 ms 卡顿（未归因）

`flowrun-20261019-1630-guard2b`，客机 B 在 `16:14:23.974` 出现 671 ms 帧；同窗口主机 A 最大 127 ms。

```
103.94 FRAME-SPIKE ms=671.0 gc0=0 gc1=0 gc2=0 gcAllocDelta=46764032 heapMB=714.2
       pluginPeak=26.4 pluginFrame=20.98 phaseFrame=session:11.7,world:5.6,net:2.3,combat:0.5
```

结论边界：不是 GC（计数未增）、不是插件主因（插件 21 ms），单帧堆增长 46 MB，属 native 侧。
未归因。下一步用 `ETGM_ALLOC_HOOKS=1`（默认关）复现并归桶，再决定是资源加载还是内存压力。

## 5. 清理

本轮删除：`build/flowrun-20261019-1555-doorpush5`、`build/flowrun-20261019-1545-walkfix5`、
`build/flowrun-20261019-1525-jumpcap5`（三次同位置失败的中间轮，结论已提取到本文 §3）；
保留：`build/flowrun-20261019-1615-guard2`、`-1630-guard2b`（守卫与 2 层基线）、
`build/flowrun-20261019-1645-guard5`（5 层回归进行中）。

## 7. 分配飞行记录仪（2026-10-19 用户修订后实现）

用户修订：不要"快到了再开"，改成全程只记便宜计数，尖峰那一帧才出明细。

已实现（`src/EtgMultiplayerAllocAttribution.cs`）：

- **始终在跑**：本来每帧就有 4 个探针（帧首/session 后/tail 后/帧尾）+ LateUpdate/preRender/postRender，
  逐帧重置，不采栈、不加额外探针；
- **只在超阈值时输出**：帧时长（引擎 `Time.unscaledDeltaTime`，不是我们 Update 的窗口）>= 100 ms，
  或堆涨幅 >= 8 MB（`ETGM_ALLOC_FRAME_MB`），满足才写一行，上限 20 行/会话，`ETGM_ALLOC_SPIKE=0` 关闭；
- 行格式：`ALLOC-SPIKE role=… t=… ms=… updateMs=… alloc=… gc0=… buckets modKB=…,preKB=…,midKB=…,
  tailKB=…,otherKB=…,renderKB=…,preRenderKB=…,inRenderKB=…,postRenderKB=… hookMs=… hookCalls=… probes=late/pre/post`。

**没做到的，以及为什么**（不假装做了）：

1. **大块环（≥85 KB 记 类型+8 层栈）**：Unity 自带 Mono 2.0 没有分配回调/Profiler API，
   `ETGM_ALLOC_HOOKS` 只是给 `Projectile.Update` 和 `tk2dSpriteAnimator.LateUpdate` 两个具体方法
   加计时钩子，看不到任意一次大分配的**类型**或**栈**。所以行里标 `largeRing=unavailable types=unavailable`。
2. **主线程栈环（每 10 ms 采样）**：Mono 里不能跨线程读托管栈，`Thread.Suspend` 也拿不到它；
   `dotnet-trace/gcdump/counters` 依赖 CoreCLR 的 Diagnostics IPC，Unity Mono 上 attach 不上。
   可行替代是 OS 级采样：Windows Performance Recorder / xperf 按 PID 采 CPU 栈（原生帧可见，
   托管帧多半无符号），用来回答"主线程当时是不是卡在解压/资源加载/memcpy"。

口径再确认：`alloc=` 是 `GC.GetTotalMemory(false)` 的增量（Boehm 堆大小），
46 MB 也可能是一次段扩张或一个大对象，不等于 46 MB 小对象分配。
