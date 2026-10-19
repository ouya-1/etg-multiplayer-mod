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
