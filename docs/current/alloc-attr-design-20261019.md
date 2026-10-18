# 按阶段归因托管分配（ALLOC-ATTR）设计（2026-10-19）

范围：只读设计。除本文件外未改任何文件；未跑游戏、未编译、未调用 Gitea 写接口。
落点：`src/EtgMultiplayerMod.cs:1423` 的 `Update` 及其 tick 序列。建议新增
`src/EtgMultiplayerAllocAttribution.cs`（partial class），不改 tick 顺序、节流、提前返回与协议。

## 0. 一句话结论

这个运行时**没有**"本线程已分配字节"计数器：`GC.GetAllocatedBytesForCurrentThread` 与
`AppDomain.Monitoring*` 在游戏自带的 mscorlib 里都不存在。唯一可用的每帧信号是
`GC.GetTotalMemory(false)`（Boehm 堆大小，**4KB 页粒度**，回收帧会变小），
所以仪器能给出的是**"归到该阶段的净堆增长"**，不是精确分配字节。用它做**份额**和 A/B 比较，
不要把它当 Profiler 的 "GC Alloc" 绝对值。

## 1. 运行时能力核实（证据来自游戏自带程序集，不是猜）

### 1.1 版本

| 项 | 值 | 证据 |
| --- | --- | --- |
| Unity | 2017.4.27 | `EtG/UnityPlayer.dll` FileVersion = `2017.4.27.805765` |
| mscorlib | 2.0.50727.1433 | `EtG/EtG_Data/Managed/mscorlib.dll` FileVersion；元数据版本串 `v2.0.50727` |
| 编译面 = 运行面 | 是 | `build_and_run.ps1:22-38` 直接引用 `EtG_Data/Managed/mscorlib.dll`、`UnityEngine.CoreModule.dll` 等；运行时不会出现编译期没有的 API |

### 1.2 `System.GC` 的全部方法（MethodDef 表，共 16 个）

`mscorlib.dll` 的 `System.GC` TypeDef 下只有这些（名字 + blob 签名，`0a`=long、`08`=int、`02`=bool）：

| 方法 | 签名 | 备注 |
| --- | --- | --- |
| `get_MaxGeneration()` | `00 00 08` | 非分代（父级已测 = 0） |
| `Collect()` / `Collect(int)` / `Collect(int, GCCollectionMode)` | — | 强制全堆回收 |
| `GetTotalMemory(bool)` | `00 01 0a 02` | **本设计唯一可用的量**，bool=false 不触发回收 |
| `CollectionCount(int)` | `00 01 08 08` | 回收次数；本跑 gc0==gc1==gc2 恒等（§2） |
| `GetGeneration(object)` / `GetGeneration(WeakReference)` | — | — |
| `KeepAlive` / `ReRegisterForFinalize` / `SuppressFinalize` / `WaitForPendingFinalizers` | — | — |
| `RecordPressure` / `AddMemoryPressure` / `RemoveMemoryPressure` | — | 与分配量无关 |

**不存在**：`GetAllocatedBytesForCurrentThread`。全程序集 MethodDef 名里含 `AllocatedBytes` 的 = **0 个**
（只命中 `ExternalException.get_IsAllocated`、`Thread.AllocateDataSlot` 等无关名字）。

**不存在**：`AppDomain.MonitoringIsEnabled` / `MonitoringTotalAllocatedMemorySize`。
`System.AppDomain` 下没有任何 `Monitoring*` 方法（.NET 4 的这组 API 在 Unity 的 Mono BCL 里没有实现）。

### 1.3 `UnityEngine.Profiling.Profiler`（UnityEngine.CoreModule.dll，33 个方法）

| 成员 | 签名（blob） | 能不能当逐阶段计数器 |
| --- | --- | --- |
| `GetMonoUsedSizeLong()` | `00 00 0a` | **待验证**：若每次调用都返回实时 used（=heap−free），就是比堆大小更好的累积量；若只按帧缓存则只能当帧级 |
| `GetMonoHeapSizeLong()` | `00 00 0a` | 堆大小，与 `GC.GetTotalMemory` 同族 |
| `get_usedHeapSizeLong()`（`Profiler.usedHeapSizeLong`） | `00 00 0a` | 同上 |
| `GetTotalAllocatedMemoryLong()` | `00 00 0a` | **否**：Unity 原生/图形分配，不是托管堆 |
| `get_enabled()` / `set_enabled(bool)` / `get_supported()` | — | 只影响 Profiler 自身采样 |

同一程序的 `Profiler` 里也**没有**任何 "allocated bytes since…" 计数器。

### 1.4 结论

| 需求 | 可用 API | 结论 |
| --- | --- | --- |
| 本帧真实分配字节 | 无 | 不存在；只能估算 |
| 堆净增长（含 GC 前后） | `GC.GetTotalMemory(false)` | 4KB 页粒度、不触发回收、不分配（harness 注释 `RealPlayProbe.cs:240-241`、`:1880-1881`） |
| 回收次数 | `GC.CollectionCount(0)` | 用来标记"这一帧数据不可按段解释" |
| used 口径（可能更接近分配） | `Profiler.GetMonoUsedSizeLong()` | **未验证**；先做 1 个窗口的对比再决定是否升级为主口径 |

## 2. `GC.GetTotalMemory(false)` 的实测语义（来自既有跑，非本次重测）

取证文件：`build/gcpace-run2-20261019-0128/native/experience-20261019-012803-201/`
（`A-frame-gc.csv` 主机 16,700 帧、`B-frame-gc.csv` 客机 14,851 帧；列 `heapBytes/heapDelta/gc0..2`。
该目录在 build/ 下，可能被清理，结论已写进本文件）。

| 观测 | 结果 | 说明 |
| --- | --- | --- |
| 堆值是否页对齐 | A 16700/16700、B 14851/14851 全部是 4096 的整数倍 | 是 Boehm 的**堆大小**，不是字节累加器 |
| 是否分代 | B 14851/14851 帧 gc0==gc1==gc2 | 非分代；任意一次回收都是全堆 |
| 负增量出现在哪 | A：141 个回收帧里 135 个为负，非回收帧只有 1 帧为负；B：149 个回收帧里 147 个为负，非回收帧 0 | 负增量≈回收；所以**回收帧必须单独标记** |
| 正增量速率（Σmax(0,Δ)/时长） | A 86.2MB/s、B 142.3MB/s（全跑）；战斗窗 A 90.5、B 133.0 | 与父级"175.8MB/s / 98MB/s"同量级但口径不同 |
| 堆范围 | B 113.6MB → 1028.8MB | 与"存活堆 450~520MB、峰值 746MB"的摆动一致（`src/EtgMultiplayerMod.cs:1687` 记录 480↔746MB） |
| 每帧正增量 | p50 84–108KB、p90 3.5–5.2MB、max 70–83MB | 单帧噪声极大，**只能按窗口累加看** |

口径提醒：父级给的两个数（175.8MB/s、2.5~3.0MB/帧）只有在 ~60fps 的分母下自洽
（175.8/60≈2.93MB）。本设计所有输出都同时带 `window` 与 `frames`，A/B 只比同口径；
不拿本次算出的 133–142MB/s 去否定或重算父级数字。

## 3. 归因设计

### 3.1 现成的三段切分骨架（全部已在 `Update` 里）

| 骨架 | 位置 | 数量 | 用途 |
| --- | --- | --- | --- |
| `ProfileMark(phase)` | 调用点 `src/EtgMultiplayerMod.cs:1451,1474,1508,1523,1590,1597,1601,1644,1652,1675`；实现 `src/EtgMultiplayerProfiler.cs:982-995` | 10 段 | **主切分**：覆盖整个 Update，11 段含帧首/帧尾 |
| `TickSectionBegin/End`（35 个 slot） | `src/EtgMultiplayerTickSections.cs:146-166`；slot 定义 `:46-83` | 35 | **细分**：只覆盖 session/tail 两条链，按组取样 |
| `ProfileCombatMark(part)` | `src/EtgMultiplayerCombatProfile.cs:23-45`；调用点 1526/1530/1534/1543/1548/1552/1556/1579/1588 | 9 部 | 可选档：把 combat 段再拆 9 份 |

不需要在 `Update` 里新增任何 tick 调用点：11 段 + 7 组全部挂在已有函数内部。

### 3.2 11 个 phase 段（取样点 = 前后差值）

| 段 id | 起点 → 终点 | 覆盖内容 |
| --- | --- | --- |
| 0 `pre` | Update 首行 → `ProfileMark("window")` | 4 个 NPC tick、HasInstance 闸、governor.BeginFrame、ProfileBegin、EnforceWindowArrangement |
| 1 `window` | window → net | 按键、TickGodMode、SteamSocketsFlow、PumpReceive |
| 2 `session` | net → session | 14 个 session tick（slot 0-13）+ 劣化层 LogBoth |
| 3 `ghosts` | session → ghosts | TickGhosts、Companions、EnemySync/Status、Magnificence、Jammed、LotJ、CorpseSync |
| 4 `combat` | ghosts → combat | TickCombat + HUD + 弹幕/玩家弹/网格/火箭/Boss 表现/预警（1525-1588） |
| 5 `vitals` | combat → vitals | Vitals、Viewport、CoopLifecycle、RemoteTargets |
| 6 `rooms` | vitals → rooms | NetworkRooms、RoomVisibilityDiagnostic |
| 7 `world` | rooms → world | BossAssemblies、RoomPresentation、Environment、Shrines…SpectrePhase（1602-1643） |
| 8 `ui` | world → ui | tail slot 14-18 |
| 9 `tail` | ui → tail | tail slot 19-34 |
| 10 `post` | tail → Update 末尾 | governor.EndFrame、ProfileFrame（本仪器输出）、TickLog |

### 3.3 35 个 tick 分成 7 组（组边界只取**无条件执行**的 slot）

| 组 | slots | 名字 | 组结束 slot（必定执行） |
| --- | --- | --- | --- |
| 0 | 0-3 | `sess.entry` | 3 `TickRecoveryBarrier` |
| 1 | 4-6 | `sess.sync` | 6 `TickHostCheckpoints` |
| 2 | 7-10 | `sess.net` | 10 `TickSteamBridge` |
| 3 | 11-13 | `sess.lobby` | 13 `TickFoyerGate` |
| 4 | 14-18 | `tail.ui` | 18 `TickNativeKeyRebind` |
| 5 | 19-29 | `tail.world` | 29 `TickPickupSharingInput` |
| 6 | 30-34 | `tail.misc` | 34 `ProcessTransportRecovery` |

为什么不用 slot 7（`TickNetworkEmulation`）当边界：它在 `if (udpTransport != null)` 里
（`src/EtgMultiplayerMod.cs:1493-1498`），没有 UDP 时整段不执行，边界会消失、时间会串到下一组。

### 3.4 取样成本

| 项 | 次数/帧 | 说明 |
| --- | --- | --- |
| `GC.GetTotalMemory(false)` | **19** | 1 帧首 + 10 phase 边界 + 1 帧尾 + 7 组边界 |
| `GC.CollectionCount(0)` | **1** | 帧首读，用于帧级回收标记 |
| 数组写 | ≈ 60 次 long 加/写 | 预分配数组 |
| 字符串 | **0** | 只在 10s 窗口出报告时构造 |

成本未知项：一次 `GC.GetTotalMemory` 的 ns 级开销**未实测**（harness 只说"不分配、不触发回收"）。
因此设计里带自检：会话首个窗口用 `Stopwatch` 连调 1024 次，报
`ALLOC-ATTR selftest calls=1024 allocBytes=0 nsPerCall=…`。
若 `nsPerCall×19 > 50µs/帧`，降级为"每 4 帧完整采一次"（速率仍无偏，份额仍可比），或只保留 12 次 phase 取样。

### 3.5 记录路径零分配规则（逐条）

1. 固定数组 + `const int` 索引；**不用** `Dictionary`、`foreach`、LINQ、闭包、lambda。
2. 不拼字符串、不 `ToString()`、不装箱（`StringBuilder.Append(long)` 只在报告时用）。
3. `LogBoth` 只在 10s 窗口调；每行一个 `StringBuilder.ToString()`（不可避免，计入行预算）。
4. 探针函数只返回 `long`；不传 `ref/out` 对象、不构造元组。
5. 配置开关（`Debug/AllocAttribution`，默认 **false**）：关闭时每个 hook 只做一次 bool 判断。
6. `IsClient`、`Time.unscaledTime` 等既有属性可用，不新增。

### 3.6 伪代码（C# 5，与仓库现有写法一致）

```csharp
private static long AllocProbe() { return System.GC.GetTotalMemory(false); }

private void AllocOpenFrame()            // Update 首行
{
    if (!allocAttrEnabled) return;
    long h = AllocProbe();
    allocFrameStart = h; allocPhaseMark = h; allocGroupMark = h;
    allocSegment = 0; allocGroupOpen = -1; allocFrameOpen = true;

    int gc0 = System.GC.CollectionCount(0);
    if (allocPrevStartValid && gc0 == allocPrevGc0)      // 整帧口径：两次 Update 首行之间
    {
        long d = h - allocPrevStart;
        if (d > 0) allocFrameBytes += d;
    }
    allocPrevStart = h; allocPrevGc0 = gc0; allocPrevStartValid = true;
}

private void AllocPhaseMark(int nextSegment)   // 在 ProfileMark 内调用
{
    if (!allocAttrEnabled || !allocFrameOpen) return;
    long h = AllocProbe();
    AllocGroupFlush(h);                        // 同一读数顺带关掉未关的组
    long d = h - allocPhaseMark; allocPhaseMark = h;
    AllocRecordSeg(allocSegment, d);
    allocSegment = nextSegment;
}

private void AllocGroupEnd(int group)          // 在 TickSectionEnd 末尾按 slot 调用
{
    if (!allocAttrEnabled || !allocFrameOpen) return;
    long h = AllocProbe();
    AllocRecordGrp(group, h - allocGroupMark);
    allocGroupMark = h;
}

private void AllocCloseFrame()                 // ProfileFrame 首行
{
    if (!allocAttrEnabled || !allocFrameOpen) return;
    long h = AllocProbe();
    AllocGroupFlush(h);
    AllocRecordSeg(allocSegment, h - allocPhaseMark);
    long upd = h - allocFrameStart;
    allocUpdateBytes += upd > 0 ? upd : 0;
    allocFrames++;
    allocFrameOpen = false;
}

private void AllocRecordSeg(int seg, long d)
{
    allocSegN[seg]++;
    if (d >= 0) { allocSegBytes[seg] += d; if (d > allocSegMax[seg]) allocSegMax[seg] = d; }
    else allocSegNeg[seg] += -d;               // 回收落在该段：单独计，不进 alloc
}
```

两条链各自维护自己的起点（`allocPhaseMark` 与 `allocGroupMark`），**不能共用**：
组边界若顺手推进了 phase 的起点，phase 段就会漏掉组内字节。一次读数同时服务两条链，但只推进各自的起点。

`Update` 在 `!GameManager.HasInstance` 提前返回（`src/EtgMultiplayerMod.cs:1430`）时不会走到帧尾：
下次 `AllocOpenFrame` 若发现 `allocFrameOpen==true`，把该帧计为 `unmeasured` 并重置，不把跨帧的堆变化算进任何段。

两个口径要分开报：

| 口径 | 定义 | 回答什么 |
| --- | --- | --- |
| `frameKBf` | 本次 Update 首行 − 上次 Update 首行（跳过中间有回收的帧） | 整帧（引擎+插件）的净堆增长，和 harness 的 `heapDelta` 同源 |
| `updKBf` | Update 首行 → Update 尾 | 只有插件 `Update` 自己的量；`segKBf` 是 11 段之和 |
| `gapKBf` | `updKBf − segKBf` | 分段是否漏账（应≈0） |

## 4. 输出格式与频率

### 4.1 行格式（每个 10s 窗口 1 行汇总 + 11 段 + 7 组）

```
ALLOC-ATTR window=10.0s role=client frames=331 heap=498MB gc=7 frameKBf=2048.0 updKBf=612.3 segKBf=611.8 gapKBf=0.5 probeCalls=19 probeUs=2.0
ALLOC-ATTR   seg=pre n=331 KBf=2.1 share=0.3% maxKB=12 neg=0
ALLOC-ATTR   seg=window n=331 KBf=4.4 share=0.7% maxKB=16 neg=0
ALLOC-ATTR   seg=session n=331 KBf=33.2 share=5.4% maxKB=64 neg=0
ALLOC-ATTR   grp=sess.entry n=331 KBf=3.3 share=0.5% maxKB=12 neg=0
ALLOC-ATTR   grp=sess.sync n=331 KBf=11.1 share=1.8% maxKB=24 neg=0
...
ALLOC-ATTR selftest calls=1024 allocBytes=0 nsPerCall=72
```

规则：

| 规则 | 值 |
| --- | --- |
| 频度 | 与 `PROFILE`/`TICKS` 同一个 10s 窗口边界（`src/EtgMultiplayerProfiler.cs:1217-1226`） |
| 是否受 `>22ms` 门控 | **不受**；照抄 `ReportTickSections` 的不门控先例（`:1221-1225`） |
| 明细行上限 | 400 行（约 20 个窗口），之后只留每窗口 1 行汇总（照抄 `TickSectionDetailLineBudget`，`src/EtgMultiplayerTickSections.cs:135-137`） |
| 字段宽度 | 固定顺序、固定名字；不按阈值过滤，c=0 的段也打 |
| 负值 | `neg=` 单独计，不参与 `KBf/share` |
| `[diag]` 行 | **不改**。它已 4.6–5.1KB/行（实测 `diag line length: 4608..5089`），塞不下也不该塞；`ALLOC-ATTR` 单独成行 |

### 4.2 为什么用 `share` 而不是绝对值

单帧增量 p50 只有 84–108KB，4KB 页粒度意味着某一段单帧大概率是 0 或 4096。
**单帧段值不可解读**；10s 窗口（≈300 帧）累加后份额才稳定。

## 5. 验证（A/B 判据）

### 5.1 先做仪器自检（比跨跑比较强）

| 检查 | 方法 | 通过线 |
| --- | --- | --- |
| 自身零分配 | 首个窗口连调 1024 次探针，比较前后 `GC.GetTotalMemory` | `allocBytes=0`（非 0 即记录并判失败） |
| 单次成本 | 同一段 1024 次的 `Stopwatch` 差值 | `nsPerCall×19 ≤ 50µs/帧`；超出则降级采样 |
| 账目闭合 | `segKBf` 与 `updKBf` | `|gap| ≤ 0.5KB/帧`；带 `neg` 的窗口 gap≈neg 属正常 |

### 5.2 A/B 判据（同一脚本场景，仪器关 vs 开）

| 指标 | 来源 | 通过线 | 阈值怎么定 |
| --- | --- | --- | --- |
| 帧耗时 | `FRAME-STATS avgMs/p95Ms`（`src/EtgMultiplayerProfiler.cs:520-543`） | `|Δavg| ≤ max(0.10ms, 3×probeUs)`；`|Δp95| ≤ 0.30ms` | 0.10ms = 33ms 预算的 0.3%；再给 3 倍自检成本余量 |
| 插件耗时 | `PROFILE … plugin=…ms` 的窗口值 | `|Δ| ≤ 0.05ms` | 插件 p50 客机约 10ms，0.5% |
| 回收节拍 | `gc0/s`（`perfGc0Total`，`src/EtgMultiplayerProfiler.cs:349-351`） | `|Δ| ≤ 5%` | 仪器零分配 ⇒ 回收次数不应变；5% 给场景抖动 |
| 外部口径分配速率 | harness 的 `heapBytes` CSV（`RealPlayProbe.cs:244`）算 Σmax(0,Δ)/时长 | 中位数差 `≤10%`，且先跑 3 次"关"标定噪声 | 仪器自身 0 分配 ⇒ 差异只可能来自场景；若 3 次关跑 CV>30%，先修夹具再判 |

执行要求：

1. 先跑 3 次"仪器关"，得到该夹具的 run-to-run CV；阈值取 `max(10%, 2×CV)`。
2. 再跑 3 次"仪器开"，同角色、同楼层、同 boss、同脚本。
3. 只要自检 `allocBytes≠0` 或 `probeUs` 超线，直接判仪器无效，不进入归因结论。

## 6. 风险与边界

| 风险 | 可能幅度 | 处置 |
| --- | --- | --- |
| 帧耗时污染 | 19 次 icall；若 100ns/次 ≈ 1.9µs（33ms 的 0.006%）；若 1µs/次 ≈ 19µs（0.06%） | 自检上报；超过 50µs 降级为每 4 帧采一次或只留 phase |
| 段归因偏差 | 4KB 页记到"刚好跨页"的那一段；单帧噪声 p50≈100KB、p90≈4MB | 只看 10s 窗口份额，不看单帧段值 |
| 回收帧污染 | 0.75 次/秒；回收那一帧的段值可能为负 | 负值单列 `neg`；汇总带 `gc=`；A/B 用同口径 |
| 语义偏差 | `GetTotalMemory` 是堆大小，复用 free list 的分配不可见 | 输出名用 heap growth；结论只写"份额/相对"，不写"精确字节" |
| 其它线程分配 | 引擎 worker 线程的托管分配会记到当时正在跑的段 | 计入 `gap`/`frameKBf` 残差；不据此定插件罪 |
| 自身日志 | 每窗口 20 行 + 2 个字符串 | 400 行硬预算；之后只留汇总行 |
| 与性能验收混跑 | 打开仪器会改变 p95 与 TICKS 的 residual | **分开跑**：归因跑开仪器；性能验收跑必须关（默认 false 就是为此） |

另外两条硬边界：

- **不要接回 `EtgMultiplayerGcPacer`**（`src/EtgMultiplayerGcPacer.cs:41-159`）。它已被判失败并在
  `src/EtgMultiplayerMod.cs:1680-1690` 注释停用；本仪器只读堆，不主动 `GC.Collect`。
- 仪器不能改变 `TickLog` 的 5s 节流（`src/EtgMultiplayerMod.cs:964,7010-7012`）；否则它测到的会是自己的日志分配。

## 7. 最小实施路径（5 步）

1. 新建 `src/EtgMultiplayerAllocAttribution.cs`：数组、`AllocProbe`、`AllocOpenFrame/AllocPhaseMark/AllocGroupEnd/AllocCloseFrame`、
   `ReportAllocAttribution`、`ResetAllocWindow`、自检；配置 `Debug/AllocAttribution` 默认 false（放在 `src/EtgMultiplayerMod.cs:984` 附近）。
2. `Update` 首行加 `AllocOpenFrame();`（1 行）；`ProfileFrame` 首行加 `AllocCloseFrame();`（1 行）。
3. 在 `ProfileMark` 内加 `AllocPhaseMark(next)`（10 个调用点的段号用重载 `ProfileMark(string,int)` 传入，避免字符串比较）；
   `TickSectionEnd` 末尾按 `allocGroupEndSlot = {3,6,10,13,18,29,34}` 关组（1 行判断）。
4. `src/EtgMultiplayerProfiler.cs:1225` 旁边加 `ReportAllocAttribution(window);`；`Reset()`（`:1329`）里加 `ResetAllocWindow();`。
5. 按 §5 跑 A/B；通过后：**开仪器跑 1 次**定位最大段，**关仪器跑性能验收**。若 `Profiler.GetMonoUsedSizeLong` 在自检里表现为逐调用变化，
   只改 `AllocProbe()` 一行即可换成更接近分配的 used 口径。

## 8. 未验证项（不写进结论）

| 项 | 状态 |
| --- | --- |
| `GC.GetTotalMemory(false)` 的单次 ns 成本 | 未实测；由 §5.1 自检给出 |
| `Profiler.GetMonoUsedSizeLong()` 是否逐调用更新 | 未验证；首个窗口对比 `updKBf` 与 `usedKBf` 再定 |
| Boehm 是否在回收时收缩堆 | 由 CSV 负增量间接支持，未读运行时源码 |
| `GetTotalMemory` 是否包含非主线程分配 | 推断是（堆是进程级），未单独验证 |
| 父级 175.8MB/s 的聚合口径 | 未复核；本设计不依赖该绝对值 |
