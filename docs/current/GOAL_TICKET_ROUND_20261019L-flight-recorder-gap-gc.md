# 轮次记录 2026-10-19 L：飞行记录仪修好之后——GAP 与 GC（#23 / #245）

候选 DLL：build/EtgMultiplayerMod.dll，构建时间 18:10:15，SHA256 = DF716B869097D8312D6C2D9B396FC871F134DBD6A01075D349A97980E20890ED，
源码基线 92c28d1 + 本轮补丁。运行目录 build/flowrun-20261019-1845-gap2（-Floors 2 -Seconds 180，WRAPPER-EXIT 0，
两个角色进程都已退出，remainingGamePids 为空，case-result 状态 NATIVE_OBSERVED_REVIEW_REQUIRED）。

## 1. 这一轮修掉的三处“记录仪自身错误”

上一轮没有 METHOD-PATCHES、没有 GAP 行、managedMs 恒为 0.0。原因不是“没有数据”，而是三处代码错误：

1. **空 key 异常**（src/EtgMultiplayerMethodTimers.cs）：哨兵 `allocTimedMethods.Add(null)` 追加在表尾，
   而登记循环从下标 1 开始，于是最后一个真实方法占据的是合法下标、表尾的 null 成了
   `allocTimedIndex[null]` 的 key，抛 `ArgumentNullException(key)`（日志里那句
   `PATCH-FAIL ex=ArgumentNullException msg=Argument cannot be null.` 后面跟着 `Parameter name: key`）。
   改为 `Insert(0, null)`，槽 0 重新成为“未登记”。
2. **清零早于读取**（src/EtgMultiplayerAllocRecorder.cs）：帧首先 `AllocResetMethodCounters/GapReset/HookReset`，
   再结算上一帧，于是 managedMs、hookMsTotal、GAP 三样读到的永远是空表/空环。改为先结算、末尾清零。
3. **GAP 名字表越界**（src/EtgMultiplayerGapHooks.cs）：相机回调成对埋点用 `markId + 10`（13/14/15），
   名字表只有 6 项，一旦真出 GAP 就会在 `GapSummary()` 里越界。名字表补到 16 项并加越界兜底。

另外给 `Application.onBeforeRender` 的自己探针加了 beforeRender-in/out 两个 mark，
GAP 链路现在是：update-end → beforeRender-in/out → preRender → preRender-out → postRender → postRender-out。

## 2. 已验证（本轮实测）

- `METHOD-PATCHES update=442 late=103 failed=2215`（failed 含“没有无参 Update/LateUpdate”“返回非 void”“泛型”等情况）。
- `HOOKS-LIST count=0/0/1/1`：引擎侧 `Application.onBeforeRender` 与 `Camera.onPreCull` 订阅者为 0，
  `onPreRender`/`onPostRender` 各 1 个且都是本插件自己的探针——所以“0 第三方订阅者”是真实结论，不是没接上。
- GAP 行开始出现，例（客户端，wallMs=477.5 的帧）：
  `GAP ms=463 from=update-end to=beforeRender-in`、`GAP ms=1 from=beforeRender-out to=preRender cam=Minimap`。
  也就是说 `late` 这一段的墙钟时间几乎全部落在“我们的 Update 结束 → Application.onBeforeRender”之间，
  而不是相机渲染回调里（相机三回调合计 0.1–4 ms）。
- 方法级 top（客户端同一帧）：`RealPlayProbe.LateUpdate 217.7 ms / PlayerController.Update 47.1 ms /
  dfGUIManager.LateUpdate 8.5 ms / dfInputManager.Update 1.2 ms`，其余都在 1 ms 以下。

## 3. 本轮最重要的两个发现

### 3.1 卡顿的主群体是托管 GC 停顿（不是渲染，不是脚本）

客户端 204.7 s / 12006 帧（其中游戏内 11882 帧）：

| 指标 | 客户端 | 主机 |
| --- | --- | --- |
| p50 / p90 / p99 / p99.9 | 12.5 / 29.3 / 138.5 / 473.9 ms | — |
| 触发完整回收的帧数 | 125 | 106 |
| 停顿中位数 / p90 / 最大 | 141 / 190 / 1242 ms | 123 / 136 / 1296 ms |
| 停顿合计占整轮墙钟 | 19.7 s = **9.6%** | 14.5 s = 6.7% |

- 122 帧做到 gen0/gen1/gen2 三个计数器同时 +1（Boehm 一次性全量回收），这些帧平均 159.7 ms，
  其余帧平均 15.2 ms——慢帧和 GC 帧几乎是一一对应。
- 停滞帧的“秒内小数部分”分布近似均匀（0.0–0.9 各 12–24 帧），**排除**了“每秒一次的文件/心跳 I/O 周期性卡顿”。
- 堆（`GC.GetTotalMemory(false)`＝Boehm 堆大小，不是分配字节）从 172 MB 涨到峰值 1218 MB，
  20 s 桶的 p99 随堆一起走高：0–20 s 堆 293 MB 时 p99 17.5 ms，160–200 s 堆约 1 GB 时 p99 242–293 ms。
  也就是说**停顿长度随堆大小增长**，压小常驻堆是唯一能直接缩短停顿的杠杆。

### 3.2 但最慢的 20 帧不是 GC，而是测试夹具自己的探针

记录仪按 wallMs 存的 top-20 帧里，`RealPlayProbe.LateUpdate` 稳定吃掉 206–370 ms，
而这些帧匹配到 frame-times.tsv 后 `gcDelta` 大多为 0。所以存在第二类停顿，落点是夹具探针本身
（`tests/RealPlayProbe.LateUpdate` 每帧跑 ~25 个观察器 + 每帧一行 TSV + 每秒一次心跳文件写入）。
结论：**纯夹具开销，不是产品缺陷**；但它污染了所有“late 里到底是谁”的判断，必须先拆开再谈产品优化。

## 4. 未验证 / 尚未回答

- 堆涨到 1 GB 是模组侧常驻对象造成的，还是游戏本身（含双实例夹具）的分配churn 造成的——没有分配回调、
  没有 heap profiler，本轮**不猜**。已知的是：模组自身 Update 窗口的堆增量只有 20–34 KB/帧。
- 探针那 200–370 ms 是探针代码自己写的（磁盘/序列化），还是它在替同一帧里别的东西背锅——需要把探针
  LateUpdate 分块计时才能定论。
- 真实对局（无探针）是否同样每 1.7 s 一次 150 ms 停顿——本轮夹具带双实例+记录仪，不能直接外推。

## 6. 增量：分配churn 速率（本轮同一份数据的再计算）

按 frame-times.tsv 的 `heapBytes`（Boehm 堆大小）逐帧求正向增量之和，得到“本轮累计分配量”的代理量：

| 角色 | 时长 | 正向堆增量合计 | 释放合计 | 速率 | 堆范围 |
| --- | --- | --- | --- | --- | --- |
| 客户端 | 204.7 s | 36.0 GB | 35.6 GB | **≈168 MB/s** | 172–1218 MB |
| 主机 | 217.2 s | 21.3 GB | 20.9 GB | ≈94 MB/s | 171–891 MB |

这解释了 0.6 次/秒的全量回收：以 ~170 MB/s 的分配速率，Boehm 很快就吃完余量。也能解释
单帧几十 MB 的堆跳变（500 ms 的帧 × 170 MB/s ≈ 85 MB，实测最大单帧 +82 MB）。

`FRAME-SPIKE` 行（夹具既有能力）给出了同一帧里模组自己的耗时：最慢的 14 帧 `pluginFrame` 只有
0.6–23.5 ms，而 `ms` 是 371–3998 ms、`gcAllocDelta` 是 +8…+82 MB 或 −66…−321 MB。
**即：模组每帧只花 1–24 ms，卡顿时间不在模组代码里，而在内存管理（堆扩张/全量回收）里。**

已排除/已做过的方向（避免重复）：
- 记录仪分桶显示模组自己 Update 窗口的堆增量只有 20–34 KB/帧 ⇒ 分配大头不在模组 Update。
- 复制弹丸早已走游戏自己的 `SpawnManager` 池（`src/EtgMultiplayerProjectiles.cs:1275`，Issue #25/g178），
  不是每颗子弹一次 `Instantiate`。
- `ETGM_REPLICA_VISUAL_ONLY=1` 在 2026-10-19 I 轮做过同窗口 60 s 公平 A/B：分配桶降了约 1/3，
  但客机 p99 反而更差（70.88 vs 62.02），已判定无效。

## 7. 清理执行

- 本轮删除 build/flowrun-20261019-* 中已被取代的 25 个目录（0717/0724/0726/0746/0945/1010/1230/1310/
  1510-clock/1525-jumpcap5/1540-jumpcap/1545-walkfix5/1555-doorpush5/1615-guard2/1630-guard2b/1645-guard5/
  1705-heapspike5/1710-recorder2b/1720-recorder2c/1730-recorder2/1740-subseg2/1750-subseg3/1800-mt2/1810-mt3/1830-gap1），
  合计 6429 MB；build 目录 25829 MB → 19399 MB。删除前逐个核对是 build 下普通目录、非重解析点、无游戏进程。
- 保留 build/flowrun-20261019-1845-gap2（184 MB）作为本轮唯一有效证据（METHOD-PATCHES 有效、GAP 有效）。

## 5. 清理（原始条目，见第 7 节的执行结果）

- 本轮新增 build/flowrun-20261019-1845-gap2（184 MB），作为本轮证据暂时保留；同批 20261019 的
  guard2 / guard2b / recorder2b / recorder2c / subseg2 / subseg3 / mt2 / mt3 / gap1 等已被后续轮次取代。

## 8. Boehm 没有可调参数（静态核对，不需要运行）

对游戏自带 `EtG_Data/Mono/EmbedRuntime/mono.dll`（2,633,160 B）做字符串核对：
`GC_FREE_SPACE_DIVISOR`、`GC_INITIAL_HEAP_SIZE`、`GC_MAXIMUM_HEAP_SIZE`、`GC_PRINT_STATS`、
`MONO_GC_PARAMS`、`GC_getenv`、`getenv` **全部不存在**（搜索返回 -1），只有 `GC_DONT_GC`
和 `MONO_THREADS_PER_CPU` 这类字符串。即这个 Boehm 构建不读取这些环境变量，
**运行期 GC 调参这条路不存在**——是核对过的不存在，不是没试过。

## 9. 模组自己的常驻集合：量级不够解释那 1 GB

新增 `src/EtgMultiplayerCacheCensus.cs`（`ETGM_CACHE_CENSUS=1` 时每 10 s 一行，
反射只取 Count，不枚举内容、不发枚举回调）。运行 build/flowrun-20261019-1935-census2（2 层，exit 0）：

- 静态集合 41 个、实例集合约 700 个；条目总数 14,105 → 87,673（主机）/ 63,970（客机）。
- 口径提醒：这一版把数组也按“元素个数”统计，于是 `hostGenAuthorityBytes=46511`（46 KB 字节缓冲）、
  `hostDungeonLayout=22064` 这些条目其实是字节数；新版已排除数组，只统计真正的集合。
- 真正的大项是定长环形缓冲（`runFrameRing=4096`、`tickSectionHistogram=3360`）和模组自己的
  小字节缓冲（≤46 KB）。按每条约 100 B 粗算，全部集合合计 ~9 MB 量级。
- ⇒ **1 GB 常驻不是模组簿记造成的**：它来自游戏/引擎对象（客机还额外为每颗敌方子弹建了一份复制对象）。

## 10. 本轮的结论边界

- 可归因的部分已经在模组之外：主群体是 Boehm 全量回收（约 0.6 次/s、140–190 ms、占 9.6% 墙钟），
  触发条件是 ~170 MB/s 的分配 churn；模组每帧只花 1–24 ms，自身簿记只有 ~9 MB 量级。
- 已排除且不要重做：GC 调参（无入口）、压堆（无入口）、`ETGM_REPLICA_VISUAL_ONLY`（I 轮公平 A/B 更差）、
  复制对象池化（早已走 SpawnManager 池）、减少弹丸/隐藏特效（用户明令禁止）。
- 未验证：无模组的基线（本仓库的记录仪只能随模组装载，取不到纯游戏本体的同一组指标）。

## 11. 三轮 A/B：复制对象不是停顿的驱动因素，但单轮 A/B 也分辨不了

同一份夹具、同一份候选、同一台机器，只改一个开关（每一轮 exit 0，客机数据）：

| 轮次 | 开关 | 时长 | 帧数 | p50 | p90 | p99 | 正向堆增量合计/s | GC 帧 | 停顿中位 | p90 | 停顿合计占墙钟 | 堆峰值 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1950-base | 全关 | 210.0 s | 12477 | 13.8 | 27.2 | 78.3 | 125.8 MB/s | 110 | 147.7 ms | 185.9 | 17.3 s（8.3%） | 1176 MB |
| 2005-visualonly | `ETGM_REPLICA_VISUAL_ONLY=1` | 242.8 s | 13797 | 12.8 | 32.9 | 124.7 | 165.2 MB/s | 176 | 147.1 ms | 182.7 | 27.1 s（11.1%） | 1009 MB |
| 2030-replicaoff | `ETGM_REPLICA_OFF=1`（**仅测量**，客机看不到敌方子弹） | 269.2 s | 15018 | 13.6 | 32.0 | 125.2 | 194.3 MB/s | 190 | 137.3 ms | 169.0 | 27.8 s（10.3%） | 1243 MB |

读数要求（重要，防止下一轮再误读）：

- **“复制对象全关”没有让停顿变少**，反而三项都更高。这不能解释成“复制对象有害”——三轮的时长
  从 210 s 涨到 269 s，夹具推进的房间/战斗内容完全不同，单轮之间不可直接比大小。
- 换句话说：**单轮 A/B 在这套夹具上分辨不出这类差异**。今天四轮（含 1845-gap2）的正向堆增量
  在 126–194 MB/s 之间浮动，同一开关下也有 ±25% 的跨轮差异；这个指标只能当日志量级参考，
  不能当 A/B 判据。第 6 节里“≈168 MB/s”应读作“量级 1.3–1.9×10² MB/s”，不是精确值。
- **稳定的是停顿形状**：四轮全部落在“每 1.7–1.9 s 一次、中位 137–148 ms、p90 169–186 ms、
  合计占墙钟 8–11%”。这条结论对开关不敏感，是这一轮真正立得住的部分。
- 因此第 10 节里“卡顿主群体是 Boehm 全量回收”保留，“复制对象是驱动因素”这条**不成立**。

要做真正的 A/B，先得让夹具在同样时长内推进同样的房间序列（或按房间对齐统计），否则只会在噪声里打转。

## 12. 收回与更正（2026-10-19 外部复核后）

外部复核指出了四处口径错误，逐条更正，并补上复核建议的三项测量。

### 12.1 收回

- **“分配 168 MB/s”作废**。正向堆差分之和不是分配吞吐量，只能说“正向占用变化率”，且已实测同开关跨轮 126–194 MB/s，
  连量级都不能当判据。
- **三个 GC 计数器不是三份证据**。本机 `mono_gc_max_generation()` 返回 0，`CollectionCount(0/1/2)` 读同一个计数器，
  同时 +1 是同一个事件。以后只写“回收帧”，不再写“gen0/gen1/gen2 同时”。
- **137–148 ms 是“回收帧的帧时长”，不是测得的 GC 停顿**。它包含该帧正常的游戏工作和等待。
- **`GC.GetTotalMemory(false)` 是 used-size 估计**：`mono_gc_get_used_size()` = `GC_get_heap_size()` − `GC_get_free_bytes()`，
  而 free_bytes 只是下界，所以它含未回收垃圾、块内空闲与保守扫描误保留，既不是活跃集，也不是进程 RSS。

### 12.2 新增的三项测量（已实现并跑通）

1. **容量与占用同点采样**：`DllImport("mono", EntryPoint="mono_gc_get_heap_size")` 读容量，与 used 一起写进
   `ALLOC-SPIKE` 行的 `usedMB=` / `heapSizeMB=`，并在 `frame-times.tsv` 末尾追加第 11 列（容量）。
2. **CPU 与等待分离**：`GetThreadTimes(GetCurrentThread())` 取主线程 CPU 时间，和 wallMs 同一区间，写进 `cpuMs=`。
3. **GAP 带回收标记**：`GapMark` 同时记 `GC.CollectionCount(0)`，GAP 行新增 `gc=`（该间隙内发生的回收次数）。

另把夹具 `LateUpdate` 拆成 8 段（`ETGM_PROBE_CHUNKS=1`）：tsv+spike / focus / health / observers / modes / recorders / heartbeat / tail。

### 12.3 跑到的新数字（两轮，客机）

| 轮次 | 帧数 | p50 | 回收帧数 | 回收帧 p50 / p90 | >150 ms 帧 | 其中回收帧 | used 中位 | 容量中位 | 容量−占用 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 2045-cpu | 13517 | 12.9 ms | 149 | 141.7 / 180.9 ms | 63 | 49（78%） | 698 MB | 923 MB | 121 MB |
| 2120-chunk2 | 11477 | 13.5 ms | 173 | 152.4 / 225.8 ms | 158 | 92（58%） | 710 MB | 875 MB | 106 MB |

- 回收帧里 `usedMB` 中位 590 MB、容量中位 1147 MB ⇒ 回收时刻分配器手里约有 550 MB 余量。
- **单帧容量增长从未超过 50 MB**（两轮各只有 1 帧 >50 MB，帧时长 12 ms）⇒ 长帧不是“扩堆缺页”造成的。
- 最慢的十几帧 `cpuMs ≈ wallMs`（638.3/593.8、545.1/546.9、519.9/515.6、498.3/484.4）⇒ **CPU 忙，不是等待**；
  这些帧 `gc=` 为 0，即同帧内没有回收。

### 12.4 夹具那 200–260 ms 的来源已经定位（非 GC、非渲染）

分段计时把 `RealPlayProbe.LateUpdate` 里 197–263 ms 全部落在 `InstanceApplyFixtureHealth()`，
其余段（focus / observers / modes / heartbeat）都是 0.0–5.3 ms。原因在游戏侧：

```csharp
// tests/RealPlayProjectileInstance.cs:1475-1480
if (candidate.healthHaver.GetMaxHealth() != InstanceFixtureHealth)
    candidate.healthHaver.SetHealthMaximum(InstanceFixtureHealth);
if (candidate.healthHaver.GetCurrentHealth() < InstanceFixtureHealth)
    candidate.healthHaver.ForceSetCurrentHealth(InstanceFixtureHealth);
```

`SetHealthMaximum`/`ForceSetCurrentHealth` 都会触发 `OnHealthChanged`（decompiled/HealthHaver.cs:511-571、360-368），
而 `PlayerController` 在 `decompiled/PlayerController.cs:3572` 订阅了它（`base.healthHaver.OnHealthChanged += HealthChanged`），
即**每次写玩家血量都会重建心之容器 UI**，实测 197–263 ms。这条是夹具抬高血量带来的，不是产品每帧行为；
但它同时说明：产品里任何一次写玩家血量（`EtgMultiplayerRecoveryState.cs:457`、`EtgMultiplayerDeathSummary.cs:738/780`）
都要付这个量级的 UI 重建。

### 12.5 仍然没答完的

- **#23 原回执那次 671 ms 仍然没有归因**。它是 `gc0=0`；本轮两轮里最慢的帧同样 `gc=0`、`cpuMs≈wallMs`、
  容量不涨，而它们的时间落在夹具血量子段里。真实对局没有夹具血量子段，所以不能把这批帧替那次 671 ms 结案。
- **模组尚未被排除为内存压力源**：普查只数了集合条目数，没有证明保留对象图大小；窗口内回收、其他回调分配、
  间接保留都还没测。

## 13. 区间错位修复 + 心形控件实验（2026-10-19 复核第二轮）

### 13.1 已修：GC/used 与 wallMs 的区间错位

复核指出的矛盾（同行 `gc0=0`、GAP 里 `gc=1`）原因确认：`gcDelta` 在 `EtgMultiplayerAllocAttribution.cs:244`
按“Update 结束→结束”计算，而 `wallMs`/`cpuMs` 是“帧首→帧首”。现在改为：

```csharp
// src/EtgMultiplayerAllocRecorder.cs（AllocRecorderFrameBegin）
long usedNow = AllocNow();
int gcNowBegin = GC.CollectionCount(0);
int gcDeltaFrame = allocRecPrevGcBegin >= 0 && gcNowBegin >= allocRecPrevGcBegin
    ? gcNowBegin - allocRecPrevGcBegin : -1;
long usedDeltaFrame = allocRecPrevUsed >= 0L ? usedNow - allocRecPrevUsed : -1L;
```

`ALLOC-SPIKE` 的 `gc0=` 与 `heapDelta=` 现在都来自这两个帧首差分，与 `wallMs`/`cpuMs` 同区间；
`ALLOC-ATTR` 的 10 s 窗口累计仍用 Update 末尾计数，但不再写进单帧记录。记录仪结构未重写。

### 13.2 已撤回：“回收时还有 550 MB 余量”

采样点是回收**之后**的状态，而且两个中位数相减不等于差值的中位数。按复核给的算法（相邻两端非 loading 的
171 个回收区间），前一次采样余量中位 20.2 MiB、回收后 336.9 MiB——接受这个数字，不再用 550 MB。

### 13.3 已修：frame-times.tsv 表头补齐第 11 列

```csharp
frameTiming.WriteLine("seconds\tdeltaMs\tframe\tloading\twallClock\tclockText\tgc0\tgc1\tgc2\theapBytes\theapSizeBytes");
```

### 13.4 夹具血量对照实验（本轮新增，直接回答“产品是否每次写血量都付 197–263 ms”）

新增 `ETGM_FIXTURE_HEALTH` 覆盖夹具常量（默认仍 1000），并在 `PROBE-CHUNK` 行加 `hearts=`（`GameUIRoot.heartControllers`
各玩家 `extantHearts` 总数）与 `maxHp=`。三个臂都跑 2 层夹具、`ETGM_PROBE_CHUNKS=1`、其余开关全关：

| 臂 | maxHp | 心形控件数 | health 子段（中位） | health 子段（最大） | >1 ms 的采样行 |
| --- | --- | --- | --- | --- | --- |
| hp=3 | 3 | 0 | **0.0 ms** | 0.0 ms | 0 / 2 |
| hp=20 | 20 | 20 | **0.0 ms** | 0.0 ms | 0 / 2 |
| hp=1000 | 1000 | 1000 | **256.7 ms** | 402.0 ms | 11 / 13 |

结论：

- 那段 200–400 ms **完全由心形控件数量决定**，与 `GameUIHeartController.UpdateHealth` 的
  `CeilToInt(maxHealth)` 补控件一致（decompiled/GameUIHeartController.cs:342-360）。
- **“产品每次写玩家血量也要付 197–263 ms”撤回**：真实最大血量（3、20）下这个子段是 0.0 ms。
  之前那句话把夹具的 1000 点血当成了产品行为，是错的。
- 因此本轮之前所有 `>150 ms 但 gc=0` 的帧，只要落在 health 子段，**都是夹具噪声**，不能算产品长帧。
- 仍未证明：1000 点血的心形控件对那 1 GB 占用贡献多少（控件是 UI 对象，数量 1000 不是 10^5 量级，预计不大，
  但没有测）。

### 13.5 保留图取证：接受复核结论，不造半成品堆分析器

明确区分三个量并承认边界：直接存储量（集合后备数组/字符串/缓冲）可以数；从模组可达的图只能部分接近；
模组独占保留量必须切断根引用做对照，通用反射遍历拿不到，也看不到完整原生根、栈根和保守误保留。
后续若做，按复核给的四步（单一可疑生命周期、弱引用取样、已知大存储去重计量、配对回收后占用趋势），
不把占用差值命名为“模组精确 retained size”。

## 14. 定位观察轮：20 点血下仍有哪些长帧（候选 c29c2f3，单轮，无对照臂）

运行 build/flowrun-20261019-2220-hp20obs，`ETGM_FIXTURE_HEALTH=20`、`ETGM_PROBE_CHUNKS=1`、其余开关全关、
`-Floors 2 -Seconds 180`，WRAPPER-EXIT 0，`remainingGamePids` 空。轻量证据留在
build/hp20obs-evidence/（293 KB：summary.json、long-frames.tsv、alloc-spike-client.txt、probe-chunks.txt），
重型运行目录已按规则删除。

### 14.1 按整帧 GC 差分分组（非加载期 17,738 帧）

| 组 | 帧数 | 其中 >150 ms | >150 ms 组内 p50 / p90 / max |
| --- | --- | --- | --- |
| 有回收（整帧内 gc 计数 +1） | 273 | **29** | 177.5 / 185.3 / 1186.1 ms |
| 无回收（整帧内 gc 计数为 0） | 17,465 | **3** | 375.8 / 503.6 / 503.6 ms |

全帧 p50/p90/p99/max = 7.8 / 18.8 / 115.6 / 1186.1 ms。**这是修复区间错位后的第一轮，
`ALLOC-SPIKE` 里 20 条游戏内慢帧的 `gc0` 字段全部为 1**，不再出现“行首 gc0=0、GAP 里 gc=1”的自相矛盾。

### 14.2 无回收组的全部 3 条（不是 top-20，全组只有 3 条）

| sec | ms | 整帧 gc 差分 | usedΔ | 容量Δ | used | 容量 | CPU / GAP / health 子段 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 9.46 | 503.6 | 0 | +53.9 MB | +0.0 MB | 252 MB | 347 MB | **未覆盖**（见下） |
| 8.75 | 375.8 | 0 | +7.8 MB | +0.0 MB | 197 MB | 347 MB | **未覆盖** |
| 8.96 | 207.3 | 0 | +0.6 MB | +0.0 MB | 198 MB | 347 MB | **未覆盖** |

三条都在开局 10 s 内（8.75–9.46 s）、容量恒为 347 MB、占用分别 +53.9/+7.8/+0.6 MB。
它们的 CPU/GAP 记不到，原因明确而非缺测：记录仪的“加载宽限”是 `IsLoadingLevel` 及其后 2 s
（`AllocRecorderLoadingNow`），这三帧落在这个窗口里，被归入加载桶，而加载桶只保留最慢 1 条
（`[ALLOC-SPIKE-LOADING] t=7.0 wallMs=2314.4 gc0=0`），因此没有单帧 CPU/GAP 行。
TSV 的 `loading` 列只有 `GameManager.IsLoadingLevel` 一个布尔，看不到 2 s 宽限，所以它们在 TSV 里显示为非加载。
**这三条属于开局/首层加载尾部，不是战斗期长帧。**

### 14.3 有回收组：CPU 主导（20/20）

20 条存档慢帧的 `cpuMs / wallMs`：最小 0.88、中位 0.97、最大 1.08，**20/20 都 ≥ 0.85**；
同期 `usedMB` 357–372 MB、`heapSizeMB` 恒为 491.4 MB（回收前后容量不变，说明这批回收没有缩容）。
有回收帧的 `usedΔ` 典型为 −100 ~ −115 MB（一次回收放掉约 1/4 占用）。

### 14.4 health 子段：20 点血下未见明显耗时

| t | hearts | maxHp | health 子段 |
| --- | --- | --- | --- |
| 37.55 / 53.17 / 110.68 / 153.20 | 20 | 20 | **0.0 ms**（四次采样全部） |
| 4.53（开局，玩家未生成） | -1 | -1 | 22.6 ms |

按“0.0 ms = 现有采样与显示精度下未见明显耗时，不是绝对零成本”的措辞记录。
这些行同时说明：1000 点血那 250–400 ms 是心形控件数量造成的，20 点血下不出现。

### 14.5 本轮能说与不能说的

- 能说：修复区间错位后，本轮 32 条 >150 ms 帧里 **29 条发生在整帧内含一次回收**，CPU 占满
  （cpu/wall ≥ 0.88，20/20），容量不变而占用下降约 100 MB；剩余 **3 条无回收长帧全部在开局 10 s 内**。
- 不能说：这不构成“性能改善”（单轮观察、无对照臂）；也**不给原来那次 671 ms 结案**——
  那次是 `gc0=0` 的回执，本轮无回收长帧只有开局三条，与它不同场景。
- 未覆盖：开局三条的 CPU/GAP（受加载桶只存 1 条所限）；1000 个心形控件对占用的贡献。

## 15. 记录仪修复：未入选帧不再构造诊断摘要（候选 B，待独立跑测）

### 15.1 改了什么

**决策与文本分离**。`AllocRecorderFrameBegin` 先用数值定“这一帧要不要留、留到哪”，只有确定进入某个保留位置
才生成 `topMethods`/`cameraSummary`/`gapSummary`/`hookSummary`/`managedMs`，以及只为输出而读的
`allocRenderCamera.name`（Unity 的 `name` getter 会分配字符串，之前每帧执行）。

```csharp
AllocRecorderPlan.Decision keep = AllocRecorderPlan.Decide(
    loading, rec.wallMs, rec.heapDelta,
    allocRecCount, AllocRecorderSlots, lightestWall, lightestSlot,
    allocRecLoadSet, allocRecLoad.wallMs,
    allocRecMaxHeapSet, allocRecMaxHeap.heapDelta);
if (loading) allocRecLoading++;
else if (keep.Qualifies) allocRecGameplay++;

if (keep.NeedsSnapshot)                 // 同一帧命中多个理由只生成一次
{
    allocCameraSummaryFrameId = camFrameId;
    rec.cameraName = ...; rec.managedMs = ...; rec.topMethods = ...;
    rec.cameraSummary = ...; rec.gapSummary = ...; rec.hookSummary = ...;
    if (keep.KeepTop)     { /* 写 Top20 槽 */ }
    if (keep.KeepLoading) { allocRecLoad = rec; allocRecLoadSet = true; }
    if (keep.KeepHeapMax) { allocRecMaxHeap = rec; allocRecMaxHeapSet = true; }
}
```

判定逻辑抽到 `src/EtgMultiplayerAllocRecorderPlan.cs`（不引用 UnityEngine），三种保留理由独立：
加载桶最慢一条、游戏内 Top20、最大正向占用变化（**进不了 Top20 也照样刷新**）。
阈值与替换比较保持原样：`wallMs >= 100` 或 `heapDelta >= 8 MiB`；Top20 满后替换“最轻那一条”所在槽，
数组保持到达顺序，不排序。

**清零与边界对所有帧照常执行**（未入选帧也执行 `AllocResetMethodCounters/GapReset/HookReset`、推进
`allocRecPrev*` 与相机帧号）。`GapSummary()` 会消费槽位，但 `GapReset()` 无论是否调用摘要都会清槽，
所以跳过一次 `GapSummary()` 不会把间隙累积到下一帧。

**相机数据按帧隔离**：`CameraTiming` 加 `frameId`，回调时写当前帧号；摘要只接受与待结算帧同号的条目，
缺端点写 ` n/a `，不再用上一帧时间补齐（`AllocRecorderPlan.CameraEndpoints`）。

### 15.2 离线验证（无 Unity、无游戏进程、不新增正式探针）

`tests/AllocRecorderPlanTests.cs` + `tests/run_alloc_recorder_plan_tests.ps1`：

```
CHECKS 34 failures 0
ALLOC-RECORDER-PLAN-TESTS exit=0
```

覆盖：普通未入选帧不构造摘要且计数不变；阈值边界（99.9/100.0、8 MiB−1/8 MiB）；Top20 未满→满后替换→
不达标不替换；**进不了 Top20 但刷新 HEAPMAX 的 105.5 ms 帧**；加载帧只更新加载最大值且不混入游戏桶；
同帧命中多个理由只生成一份摘要；未入选帧之后回看已存记录不被覆盖；相机跨帧缺席/缺端点/未打戳条目均不输出。

首轮跑出 4 个失败，复核后确认是**测试预期写错**（以为替换会排序、以为未满时新帧会覆盖 0 号槽），
按原语义改正测试，代码未为迁就测试而改。

### 15.3 两臂身份（已冻结，交独立跑测方）

| 臂 | 源码 | DLL | SHA256 |
| --- | --- | --- | --- |
| A（修改前记录仪） | 784a8b7 的两个计时文件（无 Plan 模块） | build/A-recorder-before/EtgMultiplayerMod.dll | EB57AC7A19CE5C9046825FE13A5A165A2DA8D837DB6B2AC4D2693DF46CEC559D（4,004,352 B） |
| B（仅含上述修正） | 1cb7f7d 的两个计时文件 + Plan 模块 | build/B-recorder-after/EtgMultiplayerMod.dll | E4BB6FE5202003EDBD228A3FC2D277BF18856F942523E1C5724B32DEC051A456（4,006,400 B） |

身份账本 build/recorder-ab-arms.json（含 baseCommit、两臂源码出处、编译器命令行、字节数）；
核对入口 `tests/verify_recorder_ab_arms.ps1`（只读，跑测方每对运行前执行）：

```
OK armA EB57AC7A…559D bytes=4004352
OK armB E4BB6FE5…A456 bytes=4006400
RECORDER-AB-ARMS VERIFIED base=1cb7f7d4807394eeca664675aa668784bde7c8c3
```

**编译器非确定性说明**：`.NET Framework 4.0 csc` 每次编译写入新的 MVID，重建会产生不同字节。
因此身份口径是“已提交源码 + 冻结的 rsp + 账本里的 SHA256”；冻结后不再重建这两只 DLL，
若重跑核对出现 DRIFT，说明文件被动过而不是源码变了。

两臂由同一份 `build/product-compile.rsp` 派生（只替换上面两个文件、移除 Plan 模块、改 `-out`），
除记录仪外源码完全相同。

### 15.4 交给独立跑测的要求（实现方不自行验收）

固定弹幕专项用例、固定种子/波次/输入/特效；`ETGM_FIXTURE_HEALTH=20`、其余记录开关一致；
主机候选固定，只改客机 A/B；每次重启双端；三对匹配运行、交错 AB/BA/AB；按相同逻辑负载与测量阶段比较；
不因倒地重跑整局，负载或阶段未成立就记该轮无效并写明原因。每轮保留完整轻量 `frame-times.tsv`、摘要与身份文件。

### 15.5 边界

本轮只交付“未入选帧不构造诊断摘要”的实现与离线验证，**不宣称零分配、不宣称性能收益**；
旧 671 ms、148 s 的无回收 105.5 ms、1000 心形控件的占用贡献均不据此结案。#23 保持 open。

### 15.6 本轮清理

- 本轮改动没有产生新的重型运行目录（只编译、只跑离线测试）。
- 心形对照实验的重型目录 build/flowrun-20261019-2200-hp1000b（175 MB）已提取轻量件后删除：
  build/hp1000-evidence/probe-chunks.txt（2,162 B，含 `hearts=`/`maxHp=` 的 14 条采样）与
  build/hp1000-evidence/alloc-spike-summary.txt（189 B）。
- build 总量 19,400 MB → 19,225 MB。冻结的两臂 DLL 共 8 MB、本轮证据 build/hp20obs-evidence（293 KB）保留。

## 16. 固定弹幕专项跑测的一个夹具限制（跑测中发现，未修）

独立跑测方在 p1-A 轮发现：`-ProjectileCase` 模式下 `tests/RealPlayProbe.cs` 的逐帧写入被
`!ProjectileCaseMode` 条件挡住（该文件第 258 行附近的 `if (frameTiming != null && previousFrameTick != 0 && !ProjectileCaseMode)`），
因此 `native/<role>/frame-times.tsv` **只有表头、零数据行**。

后果（本轮交付的口径差异，如实记录）：

| 计划口径 | 该模式下是否可得 | 替代来源 |
| --- | --- | --- |
| 全帧 `deltaMs`、`gc0`、`loading` | 不可得（frame-times.tsv 为空） | `projectile-case-frames.tsv`：`frameMs`、`gc0` 列可得，**无 loading 列** |
| 全帧 `heapBytes`（used）、`heapSizeBytes`（容量） | 不可得（该表无这两列） | 产品日志 `[ALLOC-SPIKE]`/`-LOADING`/`-HEAPMAX` 行的 `usedMB=`/`heapSizeMB=`，**只覆盖 top-20 + 加载 1 条 + HEAPMAX 1 条，不是全帧序列** |

处理：不改夹具、不在跑测中途换口径（否则同一批 A/B 不可比），6 轮统一使用替代口径，
报告里把“规定口径不可得”与“替代口径”分列，缺的写未覆盖。
若后续要让固定弹幕专项也能出全帧 heap 口径，应作为**独立的小改动**一次改到位（给该模式的逐帧表补 used/heapSize 两列），
再对 A/B 双方统一重跑，而不是在本次三对运行中间改。

## 17. 独立跑测结果：记录仪修复在固定弹幕专项上的效果（主协调独立复算）

跑测方：独立子代理（只跑测，不改代码）。场景：BTtests/run_real_play_probe.ps1 -ProjectileCase enemy-ringBT，
BT-ProjectileCount 48 -ProjectileSeconds 60 -ProjectileFrameRate 60BT，BTETGM_FIXTURE_HEALTH=20BT、BTETGM_PROBE_CHUNKS=1BT，
两端 2 角色、同名 case、同一 waveMode（legacy，即未传该参数时的默认值）。
顺序 AB / BA / AB（p1-A, p1-B, p2-B, p2-A, p3-A, p3-B），每次全新启动双端，同一时间仅一个原生，启动前无 EtG、结束后无残留。
6 轮退出码全 0、result.json 全 PASS。两臂 SHA256 跑前跑后两次核对均为 RECORDER-AB-ARMS VERIFIED，未重建。

### 17.1 主协调按保留证据独立复算（不采信、只复算）

用每轮保留的 BTevidence/B-projectile-case-frames.tsvBT（`frameMs`、`gc0`、`phase` 三列）重算，结果与跑测方一致：

| 轮 | 臂 | 帧数 | p50 | p90 | p99 | max | >100 ms | >150 ms | 有回收帧 | >100∩回收 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| p1-A | A | 10110 | 6.100 | 6.733 | 14.086 | 115.28 | 23 | 0 | 25 | 23 |
| p1-B | B | 10364 | 6.062 | 6.697 | 13.823 | 113.21 | 12 | 0 | 12 | 12 |
| p2-A | A | 10299 | 5.979 | 6.591 | 14.517 | 126.78 | 21 | 0 | 26 | 21 |
| p2-B | B | 10457 | 6.011 | 6.648 | 13.839 | 111.53 | 11 | 0 | 12 | 11 |
| p3-A | A | 9995 | 6.159 | 6.790 | 14.217 | 116.54 | 25 | 0 | 25 | 25 |
| p3-B | B | 10513 | 5.975 | 6.601 | 14.087 | 115.00 | 11 | 0 | 12 | 11 |

三对差值（B−A）：>100 ms 帧 −11 / −10 / −14；有回收帧 −13 / −14 / −13；p99 −0.263 / −0.679 / −0.130。

### 17.2 站得住的结论

- **固定弹幕专项内，记录仪每帧构造摘要确实带来了可测的全量回收开销**：A 臂每 ~65 s 约 25–26 次回收，
  B 臂稳定 12 次（`gc0` 从 73 涨到 85，三轮完全相同）。三对同向，且 p2 顺序反转（B 先跑）仍同向，
  排除了“先跑的那一臂吃亏”的顺序偏差。
- **每个 >100 ms 帧都恰好是发生回收的那一帧**（A 23/23、21/21、25/25；B 12/12、11/11、11/11）。
  所以“回收帧”与“慢帧”在本场景是同一现象，不能当两份独立证据；修复减少的是**同一批**回收与其伴随的长帧。
- 结论限定在**记录仪自身开销**：这只证明“旧记录仪每帧构造诊断字符串会额外触发回收”，
  **不等于产品整体性能改善**，也不外推到自然跑图或真实对局。

### 17.3 未分辨 / 不成立

- p50、p90、p99、max 三对方向不一致或幅度落在臂内波动内 → **未分辨**（p99 三对同向但 ≤0.68 ms）。
- used / heapSize 中位：heapSize 六轮全 459.5 MB 无差别；used 中位 −0.15 / +0.45 / +1.70 → **未分辨**。
  且这两列只覆盖产品日志的 top-20 慢帧 + 加载 1 条 + HEAPMAX 1 条，**不是全帧序列**。
- >150 ms 帧六轮全 0 → **本场景无样本**，不能据此说“长帧消失”。

### 17.4 该场景的口径缺口（如实记录，未修）

1. `frame-times.tsv` 在 ProjectileCase 模式按夹具设计不写数据行，只有 87 字节表头（见第 16 节）；
   本轮用的是替代口径 `projectile-case-frames.tsv`，**没有 loading 列**，加载/非加载无法区分，
   因此也没有“非加载期”这个筛选，六轮都是全行统计。
2. ~~六轮均没有 `ALLOC-SPIKE-SUMMARY` 行~~ **此条已更正，见第 18 节：12 份汇总全都在。**
3. 客机各有 1 条 `ALLOC-SPIKE ` 行缺 `usedMB` 字段，中位数按可得行计算。
4. 只有 3 对、1 个场景、未做显著性检验，因此**不追加轮数、不下总体性能结论**。

### 17.5 清理

每轮保留 `evidence/` 8 个文件（客机 frame-times.tsv 空表头也保留，另有客机 case 逐帧表、两端 case JSON、
ALLOC-SPIKE 抽取、PROBE-CHUNK 抽取、runner.log、退出码），6 轮共 54 个文件 5,880,961 B；
各行 `native/` 重型目录已逐个绝对路径删除，回收约 217.0 MB。

## 18. 更正：记录仪会话汇总是有的，而且给了第三个独立信号

第 17.4 节第 2 条写“六轮均没有 ALLOC-SPIKE-SUMMARY 行”，**这一条错了**。跑测方的结论里有这句，
我在复算时只看了 case 逐帧表，没有回头核对 evidence 里的 alloc-spike.txt。实际核对：**6 轮 12 份汇总全都在**，
每轮主机与客机各一条，reason=quit。已按实际数据重写，第 17.4 节第 2 条作废。

按轮读出的记录仪自身汇总（`gameplaySpikes` = 本轮的合格游戏内帧数：wallMs >= 100 或 heapDelta >= 8 MiB）：

| 轮 | 臂 | 客机 gameplaySpikes | 客机 stored | 主机 gameplaySpikes | 主机 stored |
| --- | --- | --- | --- | --- | --- |
| p1-A | A | 27 | 20（满） | 23 | 20（满） |
| p1-B | B | 15 | 15 | 13 | 13 |
| p2-A | A | 24 | 20（满） | 19 | 19 |
| p2-B | B | 14 | 14 | 7 | 7 |
| p3-A | A | 30 | 20（满） | 27 | 20（满） |
| p3-B | B | 14 | 14 | 14 | 14 |

三对同向：客机 A 24–30 对 B 14–15（约 1.7–2.1 倍），主机 A 19–27 对 B 7–14。
`stored` 也随之不同：A 客机三轮全部打满 20 条，B 从未打满（14–15 条），说明 B 连“存满名额”的机会都更少。

这一条与第 17 章的两个信号（case 逐帧表 >100 ms 帧数 A 21–25 / B 11–12；回收帧数 A 25–26 / B 12）方向一致，
且**来源独立**：前者是产品记录仪自己的会话汇总，后者是夹具的 case 逐帧表。三个信号互相印证，
可以确定差异不是单一口径的伪影。

仍然不变的边界：
- 这只是“记录仪每帧构造摘要的开销”被去掉后的效果，不等于产品整体性能改善；
- p50/p90/p99/max、used/heapSize 中位仍然**未分辨**；
- 只有 3 对、1 个场景（enemy-ring，48 发/60 s，legacy 波次模式），不做显著性检验、不追加轮数。
- `>150 ms` 帧六轮全 0，本场景无样本。

### 18.1 措辞与实验拓扑更正（复核 2026-10-19 第三轮）

- **不能叫“主机固定、仅改客机”**。runner 在 `tests/run_real_play_probe.ps1:630` 把**同一个** `$product`
  复制给所有角色（`Copy-Item -LiteralPath $product,$fixture -Destination "$bep\plugins"` 在每个 runtime 下各做一次），
  保留证据里也没有逐端装载哈希。所以这批 A/B 应表述为**双端记录仪候选对比**，
  不能归因成“只改了客机”——客机与主机同时换臂。
- **“三个独立信号”改为“两套记录口径交叉核对同向”**：慢帧与回收帧观察的是重叠事件（每个 >100 ms 帧都是回收帧），
  会话汇总的 `gameplaySpikes` 与 case 逐帧表也是同一轮运行的两种口径，`stored` 又由同一筛选规则决定。
  它们能互相印证“不是单一口径的伪影”，但**不是三份彼此独立的证据**。
- **“排除顺序偏差”改为“结果不符合简单的先跑者吃亏解释”**：p2 是 B 先跑仍同向，
  只能说明结果不是“先跑的那一臂更好”这种单因素顺序偏差，**不能排除所有顺序或环境影响**。

### 18.2 复核方补算：只取 phase2 区间仍同向

复核方用同一份证据，只选 `startPhase = endPhase = 2` 的区间（即用例窗，排除准备与收尾）：

| 配对 | 回收帧 A / B | >100 ms 帧 A / B |
| --- | --- | --- |
| p1 | 24 / 11 | 22 / 11 |
| p2 | 24 / 11 | 19 / 10 |
| p3 | 23 / 12 | 23 / 11 |

各组约 60 s，六轮实际都生成 19 波 × 48 = 912 发，客机记录 912 个唯一 ID（`uniqueWorldIds=912`）、
帧记录丢弃为 0。⇒ 差异不是准备/收尾阶段造成的。

### 18.3 收益性质更正：是“次数减少”，不是“每次减半”

回收相关帧的中位时长：A 103.3–105.5 ms，B 105.2–107.2 ms——**B 的单次并不更短，甚至略长**。
真正减少的是**次数**（A 25–26 次 / 约 65 s → B 12 次）。而且这仍是**帧时长**，不是纯 GC 停顿。

## 19. 补齐相机端点跨帧清零 + 20 点血定位观察（新候选）

### 19.1 修复

复核指出的串用路径成立：旧 `ouchCamera` 只刷新 `frameId`，没清另外两个端点，于是“上帧三段齐全、
本帧只收到一个回调”时旧端点会被判为本帧有效。现在把“进入新帧先清零再写当前端点”抽成纯逻辑
`AllocRecorderPlan.CameraTouch(ref frameId, ref cullT, ref preT, ref postT, frameIdNow, phase, t)`，
`ouchCamera`（含新建条目）都走它：

```csharp
if (frameId != frameIdNow) { frameId = frameIdNow; cullT = 0f; preT = 0f; postT = 0f; }
if (phase == 0) cullT = t; else if (phase == 1) preT = t; else postT = t;
```

离线回归新增第 9 组，模拟**实际更新序列**（不再手工传零）：帧 7 三段齐全 → 帧 8 只收到 preRender
→ 断言 preCull/postRender 不可用、两个旧时间戳被清零；帧 8 再收到 postRender → 断言两个同帧时间戳并存。
`CHECKS 41 failures 0 / ALLOC-RECORDER-PLAN-TESTS exit=0`。这次不再重建旧冻结臂、不重跑那批 A/B。

实机侧可见证据（按 ` cullMs=` 逐条计数，可复核）：新候选客机 20 条 `[ALLOC-SPIKE]` 行共 **121 个相机条目**，
分布为 15 行各 5 条、3 行各 6 条、两个开局样本各 19 条与 9 条——条目集合随每帧实际回调变化，
不再是“所有见过的相机每帧都列一遍”。
（先前此处写的“20 行共 42 条、多为 2–3 条”是我用 `cam ([^ ]+) cullMs` 正则统计的错误结果：
相机名带空格（如 `Castle Light(Clone)`）时该正则截断漏计，按 ` cullMs=` 计数才得到 121。）

### 19.2 20 点血定位观察（自然两层夹具，单轮）

候选 build/EtgMultiplayerMod.dll SHA256 `1F7F8E4CE62BB9CCA7EFADE49C82FC0EE7345D45FC92BDD99099512231A1CDDB`；
`ETGM_FIXTURE_HEALTH=20`、`ETGM_PROBE_CHUNKS=1`、其余开关全关、`-Floors 2 -Seconds 180`，WRAPPER-EXIT 0。

| 指标 | 值 |
| --- | --- |
| 非加载期帧数 | 18,419 |
| p50 / p90 / p99 / max | 7.7 / 17.5 / 99.3 / 1268.1 ms |
| 整帧内有回收的帧 | 191 |
| >150 ms 帧 | **9** |
| 其中整帧内有回收（TSV 口径） | 6：1 条在开局 9.17 s / 1268.1 ms / `gcDelta=3`，其余 5 条 150.2–160.8 ms 且全部 `gcDelta=1` |
| 其中整帧内无回收（TSV 口径） | **3**，全部在开局 10.4 s 内（9.57 / 9.79 / 10.31 s） |

无回收的 3 条长帧（全组只有 3 条）：

| sec | ms | usedΔ | 容量Δ | used / 容量 |
| --- | --- | --- | --- | --- |
| 10.31 | 530.4 | +54 MB | +0 | 252 / 347 MB |
| 9.57 | 397.5 | +8 MB | +0 | 197 / 347 MB |
| 9.79 | 213.3 | +1 MB | +0 | 198 / 347 MB |

**两套采样必须分开写，不能按近似时间认作同一帧**：

| 口径 | 样本 | 数值 |
| --- | --- | --- |
| TSV 的 >150 ms 回收长帧 | 6 条 | 一条开局 9.17 s / 1268.1 ms / `gcDelta=3`；其余五条 150.2–160.8 ms，全部 `gcDelta=1` |
| 记录仪保留的 20 条 ALLOC-SPIKE | 18 条 `gc0=1` + 2 条 `gc0=0` | 18 条回收相关样本：`wallMs` 130.8–158.2、`cpuMs` 125.0–156.3、GAP 124–151 ms |

记录仪的 `cpuMs`/`GAP` **只能描述这 18 条记录仪样本**，不能套给 TSV 的 6 条（采样边界不同）。
TSV 五条回收长帧的 used 353–357 MB、容量 491 MB 恒定，**区间 used-size 估计下降 111.1–129.7 MiB**（这是两次采样之间的 used-size 估计差，不是精确回收量）。
新增的每帧 `gc0` 字段在这轮出现 0 与 1 两种取值（t=10.1 那条 wallMs=547.7、cpuMs=531.3、gc=0），
说明区间改正后行首字段不再与 GAP 自相矛盾。

夹具侧：`hearts=20` 共 **5 次**采样（87.41 / 123.41 / 153.43 / 192.40 / 208.18 s），
`health` 子段全部 0.0 ms（未见明显耗时）。
`observers` 区间出现 111.0 / 111.5 ms 耗时；**现有证据不能区分观察器自身执行成本与区间内停顿**
（该段只对整个区间做墙钟计时，未扣除区间内可能发生的 GC 或其他停顿）。据此既不删观察器，
也不宣布它与产品无关。

### 19.3 边界

- 单轮定位观察，没有对照臂，**不构成性能验收**，也不与之前任何一轮的 >150 ms 计数直接比大小
  （候选不同、地牢随机不同）。
- **复核边界（2026-10-19 第四轮）**：保留目录里没有全量 `frame-times.tsv`，复核方能独立复算的只有
  9 条长帧；`18,419 帧`、`191 个回收帧` 与全部全量分位数（p50/p90/p99/max）**均为跑测方报告值**，
  原始全表未保留，无法据此独立确认。不为补这个缺口重跑。
- 旧 671 ms 仍然**未归因**；本轮无回收长帧只有开局三条，与它不同场景，不能替它结案。
- 1000 心形控件对占用的贡献仍未测。
- 不为补齐本轮堆数据再跑六轮（按复核要求）。

### 19.4 清理

运行目录（183 MB）已提取 build/camfix-hp20-evidence/（31,804 B：summary.json、long-frames.tsv、
alloc-spike-client.txt 20 行、probe-chunks.txt 7 行）后删除；build 19,415 MB → 19,231 MB。

### 19.5 子任务收口

**记录仪修复已接受，HP20 单轮定位观察完成，总体性能未验收。**

- 旧六轮 A/B 不重跑；671 ms 保持未归因；1000 心形控件占用保持未测。三者都不升级成后续工作的前置条件。
- 本轮到此结束，接回既定弹幕专项主线；不再追加自然两层观察，也不逐个拆观察器计时。
- 后续需要跑测时，按既有要求保留完整轻量帧表与身份信息即可，不另开一轮补档。
