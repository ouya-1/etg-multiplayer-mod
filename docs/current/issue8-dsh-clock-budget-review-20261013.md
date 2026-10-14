# Gitea #8 时钟与跨帧预算：离线行为证据（worker J / DSH，2026-10-13）

任务：Gitea #8「时钟与预算」小组，dispatch `ctx_ffbf5b7b6bb0`，task `task_6744bf86c140`。
本轮只做**离线层**：普通 CLR + 元数据/私有构建，真实 `FrameWorkGovernor` 与其真实消费者调用链。
基线 HEAD/origin/main = `23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`。

## 1. 结论一句话

找到并修好一个**真实跨帧预算缺口**：每帧创建配额只在 `EndFrame` 重新武装，而 `Update()` 的帧没有
try/finally 兜底，任何逃出 `Tick*` 的异常都会让该帧到不了 `EndFrame`，于是**这一帧花掉的敌人生成/
弹幕生成配额被记到下一帧头上**（一次性故障＝下一帧整帧拒绝复制；连续故障＝此后一直拒绝并把每次
拒绝记成预算 deferral）。同时给出**源绑定时钟量子证据**：预算的唯一时钟是 float 的
`Time.realtimeSinceStartup * 1000.0`，其步长在 8 小时在线时长达到 1.953 ms、12 小时达到 3.906 ms，
已经与 2.0/4.0 ms 预算同量级——同样的 1.2 ms 帧，在 12 小时时 30 帧里有 22 帧被测成「本帧什么都没做」，
另有 8 帧被测成「几乎用光 4.0 ms 预算」并因此拒绝可靠积压的一包数据。时钟修复需要改共享
`src/EtgMultiplayerMod.cs` 等真实调用点，**本轮不做、不声称修好**。

## 2. 缺口一：跨帧创建配额（已修，红→绿）

### 2.1 真实产品链（只读证据）

- `src/EtgMultiplayerMod.cs:1433` `workGovernor.BeginFrame(profileFrameStart * 1000.0)`；
  `src/EtgMultiplayerMod.cs:1655` `workGovernor.EndFrame(Time.realtimeSinceStartup * 1000.0, dt * 1000.0)`。
  两者之间 1419-1657 共 11 组 `Enter/Exit`，**没有 try/finally、没有 return**（本轮 runner 的
  `frameUnfenced=true`、`frameFenceHits=[]` 就是这条静态检查）。
- 日志路径**故意不吞**写失败：报告用例本身断言「log failure is not swallowed」，即 `LogBoth` 抛错会
  一路穿出 `Update()`；任何 Tick* 抛错都会让该帧在 `EndFrame` 之前结束。
- 配额消费者：`src/EtgMultiplayerMod.cs:2263` `TryConsumeCreate(CreateClassEnemy)`（2264 起 `NoteCreateDeferred`
  重排原始到达时间）、`src/EtgMultiplayerProjectiles.cs:1014` `TryConsumeCreate(CreateClassProjectile)`。
  配额 `CreateQuota = {2, 8}`（敌人 2、弹幕 8），`createUsed[]` 原来**只在 `EndFrame` 清零**。

### 2.2 修复前行为（红基线，`norearm` 负控＝把 `BeginFrame` 里的重新武装删掉）

```
CREATE-ABORT   quota=2/8 spent=2/8 perFrame=0,2,2  projPerFrame=0,8,8  peak=2 deferred=38 deferredCount=38
CREATE-CONTINUOUS quota=2/8 perFrame=0,0,0,0 framesWithFullQuota=1/4 peak=0
```

- 一次性异常：第 1 帧被放弃后，**只有第 2 帧**整帧拿不到配额（`perFrame=0,2,2`），第 3 帧因为第 2 帧
  正常 `EndFrame` 又恢复。所以结论必须写成「一次异常＝下一帧少一整帧配额」，不能写成永久停滞。
- 连续异常（每帧都到不了 `EndFrame`）：第 2 帧起**每帧都是 0**，`peak` 也永远是 0——这才是「永久拒绝
  复制」的真实条件。
- 现有用例只走干净的 `EndFrame` 路径：`tests/R4GoopContractTests.cs:2457 R6CreateQuota` 注释写着
  「上一帧用量不会泄漏」，但它从没验证过「帧没走完」这一支。

### 2.3 最小修复（绿）

`src/EtgMultiplayerWorkScheduler.cs`（本任务独占文件），18 insertions / 5 deletions：

- 新增 `private void PublishCreatePeakAndRearm()`：先把 `createUsed[]` 发布进 `createPeakPerFrame[]`，
  再清零（幂等）。
- `BeginFrame` 末尾调用它；`EndFrame` 原来的内联发布+清零改为调用同一个方法。
- 语义：配额由**帧的开启**重新武装，被放弃帧的峰值证据也不会丢；正常帧行为完全不变（份额、配额、
  deferral 计数、峰值上限都不放宽）。

绿结果（`87be67d1` 轮，`checks=7 failures=0`，`PublishCreatePeakAndRearm` 后 `create-abort-rearm` 与
`create-abort-continuous` 都通过；正控 `create-quota-positive` 仍证明每帧恰好 2/8、60 次拒绝、
`CreateGranted=3*quota`、峰值有界，`create-outside-frame` 仍证明帧外拒绝）。

## 3. 缺口二：预算时钟的 float 量子（源绑定，未修）

### 3.1 机制

`Time.realtimeSinceStartup` 是 float 秒；全仓 ~40 个 governor 调用点都写成
`Time.realtimeSinceStartup * 1000.0`。一次采样的量子就是该量级的 ULP：

| 在线时长 | float ULP（ms） | 说明 |
| --- | --- | --- |
| 1 h | 0.244141 | 还远小于预算 |
| 8 h | 1.953125 | 已接近 `SoftBudgetMs=2.0` |
| 12 h | 3.906250 | 已接近 `BurstBudgetMs=4.0` |

帧工作 = 相邻采样之差；连续区间会望远镜相消，所以整帧误差上界是**每个区间一个量子**（本轮 11 个区间，
机制上界 11×step，`overStep=0` 全部成立，实测 `errStepsMax` 0.61~1.92）。但**误差本身已经和预算同量级**，
并且方向随机：同样的帧既可能被测成 0，也可能被测成一个量子。

### 3.2 实测（合成负载，30 帧/档，真实 work=1.2 ms、真实帧长 16.7 ms、尾包 0.05 ms/次）

```
CLOCK uptime=8     step=0.000954 unionMin=1.199722 unionMax=1.201630 remainingMin=2.798370 zeroUnion=0/30 zeroGrants=0/30 overStep=0
CLOCK uptime=3600  step=0.244141 unionMin=0.732422 unionMax=1.464844 remainingMin=2.535156 zeroUnion=0/30 zeroGrants=0/30 overStep=0 errStepsMax=1.92
CLOCK uptime=28800 step=1.953125 unionMin=0.000000 unionMax=1.953125 remainingMin=2.046875 zeroUnion=13/30 zeroGrants=0/30 overStep=0
CLOCK uptime=43200 step=3.906250 unionMin=0.000000 unionMax=3.906250 remainingMin=0.093750 zeroUnion=22/30 zeroGrants=8/30 overStep=0 errStepsMax=0.69
```

- 8 秒档（正控）：量子 0.000954 ms，30 帧的 union 全在 1.1997~1.2016 之间、尾包服务次数完全一致
  ——证明探针能看到稳定时钟，且不是「怎么测都乱」。
- 8 小时档：30 帧里 **13 帧整帧被测成 0.000 ms**（`RemainingMsAt` 回到 4.0，等于「本帧没干活」）。
- 12 小时档：**22 帧被测成 0**、另 8 帧被测成 3.906 ms（`RemainingMsAt` 只剩 0.09375 ms），
  于是这 8 帧**拒绝**那条已经等了 151 ms 的可靠积压 bulk 流的数据包（`zeroGrants=8/30`）。
  同一份确定性工作，玩家可见后果是「可靠积压的补发在本帧被拒」与「预算报表两个方向都撒谎」。

### 3.3 边界（必须写明）

- 帧**区间顺序**与相对源码跨度取自真实 `src/EtgMultiplayerMod.cs:1444-1651`（11 组 Enter/Exit，runner 失败即拒），
  但每个区间的耗时是**按源码跨度比例分配的合成负载**，不是实机实测耗时，也没有执行完整 `Update()`。
  它是「预算所依赖的时钟量子」的量化证据，**不是**实机时钟证据。
- 时钟修复需要把真实调用点（8 个文件，含共享 `src/EtgMultiplayerMod.cs`）换成精确单调钟，
  属共享 Mod 边界：**需要先报精确范围并获协调者同意**，本轮不动。也不因此关闭 #8。

## 4. 附带源绑定观察（静态阅读，非本轮行为证据）

- `SoftBudgetMs = 2.0` 除自身定义外**无任何引用**，实际门限只用 `BurstBudgetMs = 4.0`
  （`src/EtgMultiplayerProfiler.cs:682` 也只引用 Burst）。
- `streamCredit` 只被累加/递减/上报，**没有任何调度决策读它**（惰性机制）。
- 每 peer 暂停线 `PeerPendingPauseBytes = 131072`，而唯一活生产者 `BaselineTransferTracker` 的
  单传输暂存窗 `SubmitWindowBytes = 64 * 1024`，**低于暂停线**，故该 latch 在真实产品路径里到不了
  （真实背压在 transport 自己的 `PendingReliableBytes` latch）。
- 4 MiB bulk 窗口对真实消费者（每数据报一次 `TryBeginBulkTransfer`）永不生效。

## 5. 命令、身份与结果

runner：`tests/test_work_governor_clockbudget.ps1`（新，专属前缀），测试源码 `tests/WorkGovernorClockBudgetTests.cs`（新）。
一律 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`，
编译 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /utf8output /langversion:5`。

```
pwsh -NoProfile -File tests/test_work_governor_clockbudget.ps1
→ fixture local/work-governor-clockbudget-20261013-87be67d1
  baseline compile=0 run=0 checks=7 failures=0   outcome=PASS
  control norearm exit=1 failed=create-abort-rearm,create-abort-continuous
  control nopeak  exit=1 failed=create-abort-rearm,create-abort-continuous,create-quota-positive
  control noquota exit=1 failed=create-abort-rearm,create-abort-continuous,create-quota-positive
  wiring unfenced=True rearm=True consumers=1/1 outsideRefusal=3 enabledToggles=0
  cleanup scope 0B/0f -> 314084B/16f
```

源码/工具链身份（SHA256）：

| 对象 | SHA256 |
| --- | --- |
| `src/EtgMultiplayerWorkScheduler.cs` | `1ABC739CC8627FDB7ED6A1C41CF3094EF01BF4C34D113153F0621D00300DC2D4` |
| `src/EtgMultiplayerMod.cs`（只读引用） | `65A481E286492BD8CC935D4C4B175ECC9BD5474325ABF60E1801C6102CBF82BA` |
| `src/EtgMultiplayerProjectiles.cs`（只读引用） | `446B815092FF9A882D5937CA9390D0665929113D5E94314E894A24749628F6D1` |
| `tests/WorkGovernorClockBudgetTests.cs` | `4C9B473BC55C6A8B9D386E587AD21D4247BF191F53EC5A3D6ECD074FF7D68471` |
| `tests/test_work_governor_clockbudget.ps1` | `33DD3418C951CC9A23E6318312BC3CB37D27EAFEADC543BB18190BFC189EACED` |
| `tools/prune_local_outputs.ps1` | `C8F04B81E5F1244A2C7BC0E9F04340A44D654319A6659AF301B23F249BABE7A2` |
| `tools/prune_local.ps1` | `F9655569585771BC3302DF821D24583CAAD9C2224D6F0686CD83768D16BFC3C1` |
| `toolchain/csc`（4.8.9221.0） | `46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00` |
| 完成回执 `run-completed.json` | `11021EB56AC66ED984440C68A92B193FC16E38DFE7EA55482D1F75C1EE0F4864` |

编码：`src/EtgMultiplayerWorkScheduler.cs` 的既有 UTF-8 BOM 与 LF 行尾已保留/恢复（最终 diff 18+/5-，
不含整文件编码变化）；新文件 `.cs` 用 BOM+LF、`.ps1` 用无 BOM+LF，与各自邻居一致。

## 6. 事故记录：TEST_HANG / ABORTED（不计入负控）

`local/work-governor-clockbudget-20261013-9f26d47b` 轮里 `tests/WorkGovernorClockBudgetTests.cs:151` 还留着
一处无硬上界的 `while (TryConsumeCreate(CreateClassProjectile))`，`noquota` 负控正好删掉它依赖的拒绝，
`wgcb-noquota.exe`（PID 29368，父 23008，CPU 已 3703 s）无限循环。协调者从真实 OS 发现后，本人先自行
核验进程身份（子进程可执行路径在本夹具下且父进程＝跑本 runner 的 pwsh），再于同一 pwsh 内精确终止
子进程与 driver，两者均已 `GONE`。已修：该循环改为 32 次硬上界，runner 每个用例改
`Start-Process + WaitForExit(60s)` 超时，超时计为 problem 而非「变异体被杀」。外部终止**不**作为
`noquota` 负控证据（负控以 `87be67d1` 轮 `exit=1` 为准）。事故详情见该目录 `abort-hang.json`。

## 7. 清理与容量

- 每轮 scope 容量：本轮 `local/work-governor-clockbudget-20261013-87be67d1` 0B/0f → 314084B/16f。
  共享树 `local/` 1093201032B→1093515116B、`build/` 230235271B/3822f 未变，**属共享树上下文，不归因本任务**。
- schema 3 两段式清理（生成前回执 + 完成回执 + 逐文件用途审查 `PrepareManifest` + 精确 SHA
  `ApplyPlan ... -ConfirmQuiescent`，一计划一次）：
  - `b54b0006` 计划 `CE519891…0EA5FD`：删 13 文件 / 306904 B
  - `c5bf804a` 计划 `AB898B00…23F5D5F`：删 13 文件 / 308128 B
  - `87be67d1` 计划 `85D76425…4B4D45F`：删 13 文件 / 308108 B
  - 合计 39 文件 / 923140 B；证据 JSON、源码身份、回执与计划全部保留。
- 未清理残留（明确 BLOCKED，不补录、不绕策略）：
  - `local/work-governor-clockbudget-20261013-9f26d47b`（313857B/15f）：属主进程被外部终止，
    `run-completed.json` 从未生成，schema 3 拒绝跨进程补完成回执 → 保留 + `abort-hang.json`。
  - `local/work-governor-clockbudget-20261013-046452f2`（196612B/15f）：`PrepareManifest` 以
    `IDENTITY_MISMATCH` 拒绝（完成回执记录的产物身份与当前磁盘不一致），不强行删除。
  - `local/prune-*/` 下的准入/审查/计划/结果回执：工具回执，保留。

## 8. 真实覆盖边界（本轮**没有**覆盖）

- 未启动游戏、未加载 Unity 原生体、未部署、未覆盖 `build/EtgMultiplayerMod.dll` 或正式插件/存档配置；
  全部结论只来自普通 CLR 编译与运行。
- 未覆盖：默认 D3D11 后端实机、真实拓扑四端联机、弱网长局、冻结 ABBA 性能终验、与 #15 的实机组合。
- 时钟一节是合成负载量化，不是实机耗时；`SoftBudgetMs` 未生效、`streamCredit` 惰性、peer 暂停线不可达
  均为静态阅读结论，未做实机验证。
- 未验证：一次异常在实机日志路径上的真实触发频率（本轮只证明该路径存在且未设围栏）。

## 9. 声明

本文件只是 **Gitea #8 的一个离线小任务证据**：一个已修复并回归的跨帧配额缺口 + 一份源绑定时钟量子
量化 + 诚实的覆盖边界。**不关闭 #8，不关闭整体 Goal**，不代替实机/弱网/四端/ABBA 验收；时钟接线与
共享 Mod 改动需另报范围获批后单独实施。

## J2 增量：精确单调预算时钟接线 + 配额返工审查（2026-10-13）

### 1. 基线与身份
- 基线 HEAD `5acebfb8624139c151de01612154e43ca62c906c`（J1 已 settled；本轮不 commit / 不 push / 不 reset）。
- 写入范围：8 个共享文件仅做预算时钟接线（主审 m00513 逐项批准），其余为我独占的 `src/EtgMultiplayerWorkScheduler.cs`、`tests/WorkGovernor*.cs`、`tests/test_work_governor*.ps1` 与本文件。
- 本轮结束源码/测试/runner SHA256（可复核）：
  - `src/EtgMultiplayerWorkScheduler.cs` = `1ABC739CC8627FDB7ED6A1C41CF3094EF01BF4C34D113153F0621D00300DC2D4`
  - `src/EtgMultiplayerMod.cs` = `E2B54D89466621D26B7E319D9533B2AD5A875343B3E08058D35AD1EF1D1BECC2`
  - `src/EtgMultiplayerWorld.cs` = `011A77AC65888A60DDDDE264B53D31EC687504B8DF17530F5A8C03EF6EEF4F87`
  - `src/EtgMultiplayerProjectiles.cs` = `9511A016AAF557F0373EFA52D0D152CB4793AE2A1A7A547BF6981D643C9A1A9F`
  - `src/EtgMultiplayerGoopBaseline.cs` = `5E97F7F36AE55448A62DE79DFCA62F77E1BAACC71830F4A03927413667426058`
  - `src/EtgMultiplayerBlanks.cs` = `634EAD929B225050A29C863988CFE39D5FDDBA81057068D7853204766B8BB9B3`
  - `src/EtgMultiplayerCannonbalrogSmokeHost.cs` = `B357EDAF06DD639C05D165925143F71FC4BB922B18E3D627433DE484BECEB137`
  - `src/EtgMultiplayerMineFlayerTrailHost.cs` = `DDDFC563D0F8B56B76D2324DAC5C1BD4961D8842D51F9EF99CED9A6F8F04B5CF`
  - `src/EtgMultiplayerDemonWallDeathHost.cs` = `00F6FBDBF8B42AC897290EFACB7E2AAE97388CF9FC7F5432AB562C46B7765D0F`
  - `tests/WorkGovernorClockTests.cs` = `E97E57DEB626AE631774B60EBB94617CE38553F451A76E10F93B0A74E38DED35`
  - `tests/WorkGovernorClockBudgetTests.cs` = `262CC14083503B10F9FA36B1BFA0360AF1FB1CD9BEA3073F0F0045C59DE52C36`
  - `tests/test_work_governor_clocks.ps1` = `6B6D0975B414FC164D20D6B0B275C7EE33B140F4B28DC6A4711B9142C4F28891`
  - `tests/test_work_governor_clockbudget.ps1` = `B75EE369FD3D7513DB585F1AA2E39E0EBAB6D51CC5B3CF6D78E1C848698D70FD`
  - `tests/test_work_governor_reporting.ps1` = `21039A460D7C17DC9B406C236C7BB302DA655EEA2B708052C1219577E47E9F52`
- 工具链：`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` SHA256=`46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00`；pwsh `362A356CE7F0940EC74F73A8FC2C990A2CC24A38A11C90BBD8ECA947110AD139`。
- 逐文件 diff（新增/删除行）：
  - `1	1	src/EtgMultiplayerBlanks.cs`
  - `4	4	src/EtgMultiplayerCannonbalrogSmokeHost.cs`
  - `4	4	src/EtgMultiplayerDemonWallDeathHost.cs`
  - `5	5	src/EtgMultiplayerGoopBaseline.cs`
  - `4	4	src/EtgMultiplayerMineFlayerTrailHost.cs`
  - `29	26	src/EtgMultiplayerMod.cs`
  - `2	2	src/EtgMultiplayerProjectiles.cs`
  - `18	5	src/EtgMultiplayerWorkScheduler.cs`
  - `9	9	src/EtgMultiplayerWorld.cs`

### 2. 精确单调预算时钟（主交付）
- 缺口（J1 证据，合成 8h/12h）：预算时钟 `Time.realtimeSinceStartup` 是 float，毫秒域量子在 8h 为 1.953125ms、12h 为 3.90625ms，与 `SoftBudgetMs=2.0` / `BurstBudgetMs=4.0` 同量级；12h 时 30 个相同的 1.2ms 帧有 22 帧被测成 `union=0.000`（headroom 报满 4.000），8 帧尾部批量预留被拒（`remainingMin=0.093750`）。**这是合成负载，不是实机长跑。**
- 接线：8 文件 55 处采样点全部换到同一绝对单调时基 `System.Diagnostics.Stopwatch.GetTimestamp()` / `Stopwatch.Frequency`（毫秒形态 `<ticks>*1000.0/Frequency`，秒形态 `<ticks>/(double)Frequency`）。仓库既有同形先例：`src/EtgMultiplayerOutlines.cs:124-127`、`src/EtgMultiplayerPlayerPresentation.cs:128`。
- 选择理由：三台 BossHost 类看不到 Profiler 私有 `profileClock`，若混用“插件相对纪元”与“开机绝对纪元”，每个区间时长都会爆炸；因此统一为绝对形态。不新增时钟类型/字段/成员，不改 governor 签名、阈值、配额、调度顺序、玩法 dt、网络时间。
- 刻意未改：`src/EtgMultiplayerMod.cs:1430`（profileFrameStart）与 `:1656`（ProfileFrame 统计对）、`:4552`/`:5079`/`:5095`；`src/EtgMultiplayerGoopBaseline.cs:275`/`:450`/`:1348`/`:1522`/`:1570`（其它块截止时间/时长）。`src/EtgMultiplayerBaselineTransfer.cs` 保持只读：其 API 已接受 `double nowSeconds`，本轮只改真实调用者的同域输入（GoopBaseline 的 Expire/trackerNow/now）。
- 语法核验：8 个文件各自 `csc -nologo -t:library -langversion:5`，CS1xxx 语法错误 0（其余为缺 Unity 类型的语义噪声，离线不可判定）。

### 3. 红绿与正负控（命令 + 结果）
- 固定解释器：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -File <runner>`。
- `tests/test_work_governor_clocks.ps1`（新合同：真实调用点必须用精确时基，不再要求产品保留 float 缺口）：`Work governor clocks: 18 checks, 0 failures.` + `WORK_GOVERNOR_CLOCKS_PASS`，exit 0；3 个源码变异（float 回填→FLOAT、漏 ×1000→UNKNOWN、跨域秒→SEC）全部被拒；旧 float 基线作为历史红例同样被拒。逐文件合同行：Mod preciseMs=26/26 floatRefs=5、World 9/9、Projectiles 2/2、GoopBaseline 2/2+3/3 floatRefs=5、Blanks 1/1、三台 Host 各 4/4。
- `tests/test_work_governor_clockbudget.ps1`：基线 `checks=8 failures=0`，exit 0；三个可失败控制各 exit=1 且失败集合符合预期（norearm→create-abort-rearm+create-abort-continuous；nopeak→再加 create-quota-positive；noquota→create-quota-positive+两个 abort 用例）。旧精度行与新精度行同时输出：`CLOCK uptime=43200 step=3.906250 zeroUnion=22 zeroGrants=8/30 remainingMin=0.093750`（历史缺陷已证明）与 `CLOCK-PRECISE uptime=43200 measuredMs=1.200000 invisible=0/30 overStep=0 exact=true`（接线后干净）。
- `tests/test_work_governor_reporting.ps1`：`GOVERNOR-REPORT PASS 43 checks / 14 mutants / 4 wiring`，exit 0（其唯一变异锚点已从旧 float EndFrame 行更新为精确形态）。
- 本轮修好的 runner 缺陷（主审第六项）：隐藏窗口 + 双流捕获；超时按基础设施失败处理且**不**算 mutant 被杀；身份覆盖 runner / prune recorder / prune 工具 / csc / 生成输入 / 编译输入；`cleanup.json`、完成回执、`result.json` 各自独立收尾，任一失败仍非 0；容量只统计本轮作用域。J1 遗留的 `pwsh-24`/PID 29368 终止按 TEST_HANG 记录，不计为负控通过。

### 4. 配额返工（J1 缺陷的回归）
- `BeginFrame` 现在也发布当帧创建峰值并重新武装配额（`PublishCreatePeakAndRearm()`，与 `EndFrame` 同一实现）；因此未被 `EndFrame` 关闭的帧不再把已花配额转嫁给下一帧。
- 覆盖用例：单次异常只损失下一帧整份配额；连续异常逐帧拒绝且每次拒绝计一次 deferral；正常 2/8 配额精确；帧外拒绝；峰值有界。三个可失败控制（norearm/nopeak/noquota）证明这些断言真的能失败。

### 5. 真实覆盖边界与降级
- 合成边界：区间**顺序**取自产品 `Update()` 的真实 11 组 Enter/Exit，区间**时长**按源码跨度比例分配；这不是实机计时，也没有执行完整 `Update()`。日志故障/顺序扫描只是静态边界。
- 降级：J1 第 4 节中“唯一 producer 所以暂停线永不到”等跨消费者结论降为静态线索，未经完整跨消费者证明，不作为产品删除建议。
- 未覆盖（仍开放）：真实四端拓扑、弱网长局、冻结 ABBA 对比、默认 D3D11、实机长跑；离线耗时不能冒充它们。

### 6. 本轮清理与容量
- 两个 fixture 走 `tools/prune_local.ps1` schema 3 两段式（逐文件用途审查 → `-PrepareManifest` → 精确 `-ApprovePlanSha256` + `-ConfirmQuiescent`，一个计划一次）：
  - `local/work-governor-clockbudget-20261013-54cb5a20`：plan SHA256 `2DF421E354AFA9F07E8001EE8F7C71191C4DA5458BA42EA43751070A52FC43B9`，删除 13 个可再生文件 / 311343 B；作用域 19 文件 341102 B → 6 文件 29759 B。
  - `local/work-governor-clockbudget-20261013-b7d264e0`：plan SHA256 `6FC0013D9EF5E2AEDDFE072461ED212E680937C22142922010D1889434A7DCE9`，删除 13 个可再生文件 / 311339 B；作用域 19 文件 340882 B → 6 文件 29543 B。
- 每个作用域只保留 6 个证据文件：run-start / run-completed / ledger / cleanup / result / frame-source。
- 旧 BLOCKED fixture `9f26d47b`、`046452f2` 未补录、未重试、未改名（各仍 15 文件）。共享 `local/`、`build/` 全树容量刻意不测，不归因到本轮。

### 7. 声明
本轮只交付 #8 的离线时钟/预算小任务层证据：精确单调预算时钟接线 + 配额跨帧返工 + 三套 runner 红绿与正负控。**不关闭 #8，不关闭整体 Goal**；实机四端/弱网/ABBA/D3D11 终验仍开放，需主审独立复核。


## J3 增量：独立复跑前的测试驱动收尾（2026-10-13）

### 1. 范围与冻结
- 本轮只改测试驱动与证据：`tests/run_work_governor_review.ps1`（新窄入口）、`tests/test_work_governor_clocks.ps1`、`tests/test_work_governor_reporting.ps1`、`tests/test_work_governor_clockbudget.ps1` 与本文件。8 个共享产品文件与 `src/EtgMultiplayerWorkScheduler.cs` 冻结，不改表达式样式、不改验收阈值与变异语义。
- 主审已读 8 文件 diff：`Stopwatch.GetTimestamp()/Frequency` 绝对单调源在这些预算 ms 与 tracker 秒调用中一致；`ProfileFrame` 原 float 首尾保留，未造成一头换钟。可保留该实现，但按实说明：**这不是原建议的 `profileClock.ElapsedTicks/ProfileSeconds` 调用，也不代表全部性能计量或原生长局已修**。B 仍持有 Mod 两个诊断接线，最终组合源身份需协调。
- 本轮脚本身份（SHA256）：
  - `tests/run_work_governor_review.ps1` = `C9D2D809288233F5FBCC20E58E3659A04CB000741610CA31EDA0A38A3469A103`
  - `tests/test_work_governor_clocks.ps1` = `F2AD5DA08BAD4329BEB7241956F69CE7F76DE7B45C8D8B50DA1454470CF76DEB`
  - `tests/test_work_governor_reporting.ps1` = `4CFAF3F535F7E7B2683C6D93641C7AA0FFA27F64B8DAB44B9BB4756937C0C524`
  - `tests/test_work_governor_clockbudget.ps1` = `63A5315A65335A70674B66D0594C047038132AD23D36C9641F9A50A220202DF4`
  - `src/EtgMultiplayerWorkScheduler.cs` = `1ABC739CC8627FDB7ED6A1C41CF3094EF01BF4C34D113153F0621D00300DC2D4`

### 2. 三套正式命令（可直接运行，默认仍写 build/ 与 local/）
```powershell
& C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -File tests\test_work_governor_clocks.ps1
& C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -File tests\test_work_governor_reporting.ps1
& C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -File tests\test_work_governor_clockbudget.ps1
```
- 本轮以 `-OutputRoot <本轮 Temp>` 复跑（clocks/reporting 新增可选参数，clockbudget 另加 `-NoOutputReceipts` 表示 Temp 夹具不需要 prune 回执；默认行为不变）：clocks `exit=0` `WORK_GOVERNOR_CLOCKS_PASS`；reporting `exit=0` `GOVERNOR-REPORT PASS 43 checks / 14 mutants / 4 wiring`；clockbudget `exit=0` `outcome: PASS`（含 `clock-precise-uptime-invariant`）。
- 新增窄入口（GUID Temp 封装三套 runner）：`& ... -File tests\run_work_governor_review.ps1`（可加 `-Mode early-failure|compile-error|timeout|cleanup-blocked`）。正常模式本轮结果：`status=PASS cleanup=CLEANED`，三个子进程真实 PID/启动时间/退出码 0、`resultWritten=True`，`rootCleaned=True residue=0`，exit 0。

### 3. 修好的驱动缺陷（主审列出的独立复跑阻断）
- `test_work_governor_clocks.ps1`：生成/快照/变异/csc 全部进 `try/finally`；错误路径也写出 `result.json`（finally，CreateNew）与 `cleanup.json`，任一步失败仍非 0；csc 与每个输入都有 before+after 哈希围栏（漂移即 FAIL）；输入枚举改为失败关闭——缺项记入 `missingInputs` 并抛错，不再用 `Test-Path` 静默跳过；新增 `-OutputRoot`/`-SourceRoot`（默认 `build/` 与 `src/`，安全）。
- `test_work_governor_reporting.ps1`：同样补 `try/finally`、csc before+after 围栏、结果 CreateNew 与独立 `cleanup.json`；新增 `-OutputRoot`。
- `test_work_governor_clockbudget.ps1`：已审 schema 3 历史保留；新增 `-OutputRoot`/`-NoOutputReceipts`：Temp 模式下自建全新绝对根（存在即拒绝），`local/` 归属守卫与 prune 回执只在回执模式生效，残留身份在仓库外就地记录 path/bytes/sha256。

### 4. 负控（关键失败路径都能真的失败，且记录准确）
| 模式 | exit | status | 控制判定 | 关键证据 |
| --- | --- | --- | --- | --- |
| normal | 0 | PASS | — | 3 子进程 exit=0、resultWritten=True、cleanup CLEANED |
| early-failure | 2 | EARLY_FAILURE | CONTROL_HELD | 注入缺失 runner，生成任何子进程前失败关闭，children=0，cleanup CLEANED |
| compile-error | 0 | CONTROL_HELD_COMPILE_ERROR | CONTROL_HELD | clocks 子进程 exit=1 且仍写出 result.json（finally 生效） |
| timeout | 3 | INFRA_TIMEOUT | CONTROL_HELD | pid=33400 waitMs=5030 timedOut=True killVerified=True；被终止的运行不算判定 |
| cleanup-blocked | 4 | CLEANUP_BLOCKED | CONTROL_HELD | ownProcesses=1、residue=3 文件、根保留未删（真残留已记录） |
- 子进程执行统一有界（默认 300000ms，超时=infra 失败并核验击杀）；结果与清理记录一律 `FileMode.CreateNew` + 刷盘，绝不覆盖既有证据。

### 5. 清理与容量（仅本轮归属）
- Temp 夹具：本轮三套正式命令共 97 文件 / 4533560 B，归属与无重解析核验后整体删除（`cleaned=True`）。
- `cleanup-blocked` 负控残留：`etgm-wg-review-893bebe5…` 3 文件 + 1 个引用该根的活后代（60s 自退），按 BLOCKED 记录，未删、未改名。
- `local/` 只留轻量结果：`work-governor-review-*` 8 目录 / 24 文件 / 110627 B（含本轮 2 次早期 FAIL 与 4 个负控记录，均为真实历史）。旧 `9f26d47b`、`046452f2` BLOCKED fixture 与旧 Temp 探针 `etgm-wg-probe-821897ff…` 未动、未补录。

### 6. 边界声明
- 静态 canonical token 计数只是源合同；8h/12h 是离线模型，不是整插件 `Update()` 的实际性能，也不是冻结 ABBA 或实机长跑。
- 本轮不 commit / 不 push、不改公共 current/台账、不部署游戏、**不关闭 #8 与整体 Goal**；源码与脚本已冻结待主审独立复跑。


## J4 增量：复跑入口按主审五条的返工（2026-10-13，未完成项如实列出）
- 本轮只改 `tests/run_work_governor_review.ps1`（SHA256 `E22B78285C9B5D1AAFE702FECDC982DE454D921BA157AAAEE3378D36B3C513B8`）与本文件；产品 8 文件 + `src/EtgMultiplayerWorkScheduler.cs` 冻结未动，未扫删任何旧 local/Temp/build。
- **已完成**：① `Invoke-Child` 改为 Start 成功即登记到 `$script:childRecords`，双流有界排空（最多 10s，绝不再无界等 `$outTask.Result`），记录真实 PID/启动时间/终态（EXITED/KILLED/UNKNOWN）/退出码/击杀核验/排空结果，helper 抛错也不丢已启动身份；② `catch` 不再只在 UNKNOWN 时改 ERROR——任何异常都是真 FAIL；③ 结果/清理写入失败进入 `$script:writeFailures`，最终 `WRITE_FAILED` 且 exit=5，不再只打印；④ 每个子 runner 按自己的结果合同验收（`Test-ChildContract`：clocks status/checks>=18/contractErrors/mutants，reporting passed/checks>=43/mutants>=14/wiring，clockbudget outcome/checks>=8/problems/controls），0 字节或假 PASS 不接受，编译错不许当成变异成功；⑤ 清理门禁加入已启动子进程的终态与排空检查（排空未确认即 BLOCKED），保留祖先与归属核验。
- **正常模式实测**：`exit=0 status=PASS cleanup=CLEANED`，clocks pid=27220 / reporting pid=15536 / clockbudget pid=8696 全部 `exit=0 resultWritten=True`，`fenceProblems=0`。
- **未完成（诚实列出，勿当成已修）**：① 后围栏仍在 try 内而非 finally，`pwsh` 程序身份只加了变量未实际采集 before/after；② 删除前未做子树重解析点核验，`scopeBeforeDeletion` 未实测（`scopeAtCreation` 仍≈0）；③ `cleanup-blocked` 模式仍可能无条件判 CONTROL_HELD，未断言“确有本轮活后代且清理确实拒绝”，也未做只按记录 PID 的后代终止；④ 未新增 `-Mode selftest` 一条命令自检；⑤ `result.json` 的 `children` 字段出现嵌套，控制台每子进程的 REVIEW-CHILD 行与真实退出码仍准确。
- 未部署 / 未跑原生 / 无 ABBA；**不关闭 #8 与整体 Goal**，上述未完成项需下一轮返工。


### J4 追加（同日，第二段返工后实测）
- `tests/run_work_governor_review.ps1` 最终 SHA256 `A6193D6E08A30A01C48D915E7EDCAEF2CB913F1E15DC5552710D80BD2D4CD0D0`。
- 已完成主审五条中的：① 子进程 Start 即登记 + 双流有界排空 + 终态/退出码/击杀核验入清理门禁；② 任何异常真 FAIL、后围栏移入 finally（含 csc 与 pwsh 程序身份 before/after，漂移即 FAIL）；③ 结果/清理写入失败 = WRITE_FAILED + exit 5；④ 删除前子树重解析点核验 + 实测 `scopeBeforeDeletion`（实测值 5 文件/3804B）；⑤ 每子 runner 按自身结果合同验收（clocks/reporting/clockbudget 的成功指示、检查数、变异、接线、problems 全部解析）。
- 一条命令自检入口：`pwsh -NoProfile -File tests/run_work_governor_review.ps1 -Mode selftest`，实测 `status=SELFTEST_PASS cleanup=CLEANED exit=0`，五个模式退出码 0/2/0/3/4 全部匹配；正常模式 `status=PASS cleanup=CLEANED exit=0`，clocks/reporting/clockbudget 三子进程 exit=0。
- 已知残留（诚实列出）：`Invoke-Child` 返回对象上 `finalState`/`drainComplete`/`pid` 等标量字段为空（登记在 `$script:childRecords` 的记录本身正常，清理门禁读的是登记记录，故门禁有效）；`cleanup-blocked` 负控的“确有活后代”断言与后代终止、以及 payload 的 `children` 嵌套问题仍待下一轮修。
- 未部署 / 未跑原生 / 无 ABBA；不关闭 #8 与整体 Goal。


### J4 最终（同日第三段：主审五条全部落地并实测）
- 入口 `tests/run_work_governor_review.ps1` SHA256 `5F9EE63B9DA630D4125A4A9CBBC0ED590D3859A2A9D9C8B4CFEC143C5B831EEB`（32504 B）。
- ① Start 即登记到 `$script:childRecords`，双流有界排空(10s 上限)，终态/退出码/击杀核验/排空全部落记录并进入清理门禁，helper 抛错不丢身份；② 任何异常真 FAIL，后围栏在 finally 且含 csc+pwsh 程序身份 before/after；③ 写入失败 = WRITE_FAILED + exit 5，子 runner 按各自结果合同解析（clockbudget 用 baseline.checks/baseline.failures，clocks 用 status/checks/contractErrors/mutants，reporting 用 passed/checks/mutants/wiring），编译错不算变异成功；④ 删除前子树重解析点核验 + 实测 scopeBeforeDeletion；⑤ cleanup-blocked 负控断言确有本轮活后代（pid 可观察）且清理确实拒绝，收尾只终止登记 PID 且核验命令行归属，不留无界孤儿。
- 实测矩阵（入口自身退出码）：normal=0 PASS/CLEANED；selftest=0 SELFTEST_PASS，五模式 0/2/0/3/4 全匹配且 state=EXITED、drain=True；cleanup-blocked=4 且 `descendant pid=30088` 记录在案并已终止；timeout=3 killVerified=True（终止不算 verdict）；early-failure=2 未生成任何子进程；compile-error=0 且子 runner 非 0 仍写出结果。
- 未删除任何旧 local/Temp/build 产物；只清本轮 Temp 根与自建补丁脚本；未部署/未跑原生/无 ABBA；#8 与整体 Goal 不关闭。


### J5 增量：真实清理门禁 + 结果映射（2026-10-13）
- 入口 `tests/run_work_governor_review.ps1` SHA256 `773FF6BCAC369A61494ADD6889C8E4EAC0A300C00B5A90A9369F6EC0B81AAAD9`。
- 真实缺陷（主审 AST 探针）：`finally` 里子进程门禁确实写入 `blockReasons`（未知终态/未排空/未核实击杀），但正常分支的 `if` 链只有 `cleanup-blocked` 与"存活进程"两支检查，**没有 `blockReasons` 分支**，于是仍走删除并报 CLEANED。已最小修：在该链上补 `elseif ($blockReasons.Count -ne 0) { BLOCKED }`，任何模式（含 normal）的未知终态/未排空/未核实击杀一律拒绝清理；路径/命令行无匹配不再能覆盖登记身份（门禁读 `$script:childRecords` 登记记录）。
- 结果映射：payload.children 改为逐条导出 name/pid/startedUtc/exitCode/waitMs/timedOut/killVerified/resultWritten/**finalState/drainComplete/resultPath/contractKeys/contractProblems**（stdout/stderr 尾），新增 `descendants`/`descendantTermination`/`injectedChildFault`/`injectedChildFaultRejected`；`scopeAfterDeletion` 真正从 `cleanup.scopeAfter` 赋值；`cleanup` 对象初始化 `childRecords/descendants/descendantTermination/controlVerdict`。写入/后围栏/清理失败仍全部非 0，`CONTROL_HELD_COMPILE_ERROR` 仅表示驱动错误路径自检，不代表产品编译通过。
- 新增 normal 分支三个驱动故障负控 `-InjectChildFault unknown-state|undrained|unkilled`（篡改登记记录，标注为驱动故障非产品判定）与真实"已退出+已排空"可清正控。实测：normal exit=0 PASS/CLEANED（scopeBeforeDeletion 有实测值、scopeAfterDeletion=0）；三个负控 exit=4 CLEANUP_BLOCKED 且 `injectedChildFaultRejected=true`；selftest exit=0 SELFTEST_PASS 覆盖 8 个模式（退出码 0/2/0/3/4/4/4/4）。
- 三套子 runner 仍由 normal 与 selftest 复跑通过；未扫删/终止任何旧残留（旧 wgcb-noquota TEST_HANG 与全部旧失败保留）；本轮控制残留 Temp 根已在核验归属/无活进程后清理；未部署/未跑原生/无 ABBA，不关闭 #8 与整体 Goal。


### J6 增量：结果写入一致性 + 写入失败负控 + selftest 清理合同（2026-10-13）
- 入口 `tests/run_work_governor_review.ps1` SHA256 `1C0B6DB6BF28DC944FCD44172854548CABEFBA108E2959A19945B7389EF7E45D`（37087 B）。
- 真实缺陷（主审 AST 内存反例 0B）：`$finalStatus = $status` 到两次 `Write-NewJson` 之间，若只 cleanup.json 写失败而 result.json 写成功，返回码 WRITE_FAILED 但**落盘 payload.status 仍是 PASS**。已修：写 cleanup.json 后立刻把已知写入错误折进 `$finalStatus/$finalError`，并在写 result.json **之前**把它们写入 `payload.status/payload.error/payload.writeFailures`；result.json 自身写失败时保留外部错误与 exit 5，不强行覆盖、无无界 fallback。
- 新增真实写入失败负控 `-InjectWriteFailure cleanup|result`（在目标路径放同名目录，CreateNew 必然失败，原文件哨兵不被覆盖）。实测：`-Mode normal -InjectWriteFailure cleanup` → exit=5，落盘 result.json `status=WRITE_FAILED writeFailures=1`（回读与出口一致）；`-InjectWriteFailure result` → exit=5、result.json 路径不是普通文件、外部错误保留；`-Mode normal` → exit=0 status=PASS writeFailures=0。
- selftest 清理合同（明确区分两笔账）：`unknown-state/undrained/unkilled` 是**注入的驱动记录负控**，真实终态保留（三个 child 实际都 EXITED+drain=True）；门禁拒绝记为 `cleanupStatus=BLOCKED` + `gateRefused=true` + 拒绝时刻真实 residue；随后**仅当**登记 child 全部真实 EXITED 且排空、且根路径/祖先/子树核验通过时，控制框架才回收**本轮自己创建的控制根**并记 `driverReclaimed=true`；真实未知子进程仍保持 BLOCKED 不回收。不为让 selftest 零残留放宽门禁，未扫/删任何旧项（9f26d47b、046452f2 等保持原样），不伪称第一次被拒已清。
- 实测：selftest exit=0 SELFTEST_PASS 覆盖 8 模式（0/2/0/3/4/4/4/4，全部 state=EXITED/drain=True）；三套子 runner 同跑通过。本轮控制残留 Temp 根已按“绝对路径+无重解析+无自身活进程”核验后回收。未部署/未跑原生/无 ABBA/未改阈值玩法/未 commit push/未改 #8 台账或 current，不关闭 #8 与整体 Goal。


### J6 更正（同日，实测发现并修复回收条件）
- 入口最终 SHA256 `FD89AE40F009D3F18798225050470DBEE68A2274C885E2EFD012A1DF0514FEE2`。
- 首版 J6 的 driverReclaimed 条件用了被篡改的**记录**（finalState/drainComplete）当退出证明，注入负控下永远为 False，回收实际未发生——与初版文字不符，特此更正。现改为**独立证明**：登记 child 的 PID 在 OS 中确实不存在（`Get-Process -Id`）+ 排空标志 + 控制后代 PID 也不存在 + 根路径/祖先/子树核验通过，才回收本轮自建控制根；`cleanup-blocked` 与三个注入负控同样适用。
- 两笔账仍然分开记：门禁拒绝 = `cleanupStatus=BLOCKED` + `gateRefused=true` + 拒绝时刻真实 residue；控制框架回收 = `driverReclaimed=true`（独立 PID 证明）。真实未知子进程存在时 PID 检查失败 → 保持 BLOCKED 不回收。旧项（9f26d47b、046452f2 等）未扫未删。


### J7 窄驱动返工（自回收支路与主删除支路同门禁）
- 入口最终 SHA256 `371CD499547694DD1CB470702FD87F2B01F5F1CC4876EF1B303FD58EC354518D`，字节 39884；normal exit=0，write-failure cleanup/result exit=5/5。
- 自回收支路原先只比 root 字符串、子树 reparse（且 SilentlyContinue）与 PID 不存在，没有重新核验 root 与到盘根祖先；现与主删除支路**共用同一个窄守卫** `Test-RoundRootGuard`（绝对路径 + 精确 leaf + 全祖先 reparse + 全子树 reparse，失败即 throw），主删除支路的等价检查改为调用它。
- 自回收只对**合成记录故障**（unknown-state / unkilled）与 cleanup-blocked 生效：必须持有篡改前快照（preTamperOk = 真实 EXITED + 已排空）+ 登记 child 与后代 PID 在 OS 中确实不存在 + 守卫通过。undrained 不因 PID 消失算已排空，保持 BLOCKED；真实未知/活后代同样不回收。
- 门禁拒绝证据与最终清理分账：`gateRefusal{status,error,scopeBeforeDeletion,residue,reclaimEvidence}` 保留拒绝时刻事实，`finalCleanup{rootExists,driverReclaimed,gateRefused,residue,scope}` 是回收后**实测**值（不再残留仍在却报 0）。
- cleanup-blocked 的有意后代终止增加创建身份核验（CIM PID + 进程创建时间不早于 root 创建时间 + 命令行归属本 root），有界等待并复核消失，不做进程名或广域命令行匹配。
- `return ,$problems` 的 unary-comma 曾让 `@(...)` 永远看到 1 个元素，守卫干净时也报问题（首轮 J7 因此 normal/selftest 变 CLEANUP_BLOCKED）；改为直接返回列表后恢复。
- 三套子 runner 与 9clock 产品未改；旧 9f26d47b / 046452f2 与所有旧 Temp/local/build 未扫未删未改名。

### J7d 记录属性写入与最终身份
- 入口最终 SHA256 `0B07F2886231E45BB1C5E2765E393B12E0F8B9EFEC6FDD1527F9CF41146FEA39`，字节 40191；normal exit=0，selftest exit=0，write-failure cleanup/result exit=5/5。
- 子记录是 PSCustomObject，直接赋新属性 `preTamperOk` 会抛 "property cannot be found"（被外层 catch 记成 FAIL exit=1）：改为存在则赋值、否则 Add-Member；自回收读取时对无该属性的记录按真实 EXITED+排空回退判定。
- 自回收仅对合成记录故障与 cleanup-blocked 生效，且仍要求独立 PID 消失 + 篡改前快照 + 共用窄守卫；undrained 与真实未知/活后代保持 BLOCKED。
- 本轮 Temp 残留实测：清理前 13 根/752 文件/34,919,884 B → 清理后 0/0/0（逐根守卫 + 无活进程引用 + LiteralPath 删除）。旧 9f26d47b / 046452f2 与所有旧 Temp/local/build 未扫未删未改名。

### J8 两个入口的 reparse 拒绝控与不删控（本轮补齐 J7 缺项）
- 入口 SHA256 `84A0D532991DC6DAD126253B3CC4A82D3BFC25E99255D390E46F002AE6665003`，字节 42179。
- 新增隐藏参数 `-InjectRootReparse none|subtree|root`（仅本驱动使用，不改变正常路径）：subtree 在全新 root 内建 junction，root 直接把 root 换成 junction（目标都是本轮自己的 Temp 目标目录）。
- 实测：`-Mode normal -InjectRootReparse subtree` 与 `-InjectRootReparse root` 都被主删除支路的共用窄守卫拒绝（cleanup=BLOCKED、exit=4、error 含 ROOT_GUARD/reparse），junction 与目标目录未被删；`-InjectChildFault unknown-state -InjectRootReparse subtree` 让**自回收支路**同样被守卫拒绝（driverReclaimed=false，reclaimEvidence 含 reparse），两个入口同一道闸。
- 不删控：`-InjectChildFault undrained` 保持 gateRefused=false / driverReclaimed=false / finalResidue>0，未被当作"已排空"回收；真实未知状态同样不回收。
- selftest 每行新增 `residue=<finalResidue>/<finalFiles>` 聚合，不再只比 8 个 exit；写入失败两控仍 exit=5 且 cleanup=CLEANED、哨兵未覆盖。
- 本轮所有控制根与 reparse 目标均在独立核验（无活进程引用 + 逐项 LiteralPath，链接只删链接）后回收；旧 9f26d47b / 046452f2 与所有旧 Temp/local/build 未扫未删未改名。

### J8b 聚合与 reparse 目标回收
- 入口 SHA256 `67767036B66B91AA9F010ACF2BE04D9C57E722C3A3031B6D4DD459307E493573`，字节 41706（行内 residue 读取在该时点拿不到 resultPath，实测为 n/a，已回退到已验证行；子根聚合改由控制框架在 selftest 结束后扫描 fixture 内各子 result.json 完成）。
- selftest 子根聚合条数 8：child=normal/unknown-state status=CLEANUP_BLOCKED cleanup=BLOCKED finalResidue=0 finalFiles=0 driverReclaimed=True ;; child=normal/undrained status=CLEANUP_BLOCKED cleanup=BLOCKED finalResidue=100 finalFiles=100 driverReclaimed=False ;; child=early-failure/none status=EARLY_FAILURE cleanup=CLEANED finalResidue=0 finalFiles=0 driverReclaimed=False ;; child=compile-error/none status=CONTROL_HELD_COMPILE_ERROR cleanup=CLEANED finalResidue=0 finalFiles=0 driverReclaimed=False ;; child=timeout/none status=INFRA_TIMEOUT cleanup=CLEANED finalResidue=0 finalFiles=0 driverReclaimed=False ;; child=normal/unkilled status=CLEANUP_BLOCKED cleanup=BLOCKED finalResidue=0 finalFiles=0 driverReclaimed=True ;; child=cleanup-blocked/none status=CLEANUP_BLOCKED cleanup=BLOCKED finalResidue=0 finalFiles=0 driverReclaimed=True ;; child=normal/none status=PASS cleanup=CLEANED finalResidue=0 finalFiles=0 driverReclaimed=False
- `-InjectRootReparse root` 会把 root 变成 junction，子 runner 的输出落在本轮自己的 Temp 目标目录：实测目标目录 103 文件/4600889 B，独立核验（非链接、无活进程引用、无内嵌 reparse）后回收，回收后存在=False；Temp 下 etgm-wg-review-* 根 = 1。
- 旧 9f26d47b / 046452f2 与所有旧 Temp/local/build 未扫未删未改名；未 commit/push、未改公共 current 台账、未原生/game/部署。

### J9 重解析控制范围返工（注入只限本轮 Temp fixture，目标本轮独占）
- 入口 SHA256 `44D90BB350D3A64332EC58A2442E13A4E24B96E1327CA0851986A50A14D5816A`，字节 45066；主审命令：`pwsh -NoProfile -File tests\run_work_governor_review.ps1 -Mode normal`、`-Mode selftest`、`-Mode normal -InjectWriteFailure cleanup|result`、`-Mode normal -InjectRootReparse subtree|root`、`-Mode normal -InjectChildFault unknown-state -InjectRootReparse root|subtree`、`-Mode normal -InjectChildFault undrained`。
- `Assert-FreshRoot` 已纯化回通用"新建根"（只做绝对路径/不存在/祖先 reparse 检查 + 建目录），不再含任何注入；注入移入专用 `New-ReparseControl`，只在 Temp fixture 调用一次，`local` 结果根保持普通目录、绝不删除或 link（payload 新增 `resultRootIsLink`/`resultRootFiles` 每轮自证）。
- 目标改为本轮新 GUID `etgm-wg-reparse-<32hex>`：先登记创建意图（path/mode/registeredUtc 入 `controlTargets`），再验证名字、不存在、到卷根祖先无 reparse，才创建；**不复用已存在路径**，固定旧目标 `%TEMP%\etgm-wg-reparse-target` 全程只测量、不写不删。
- 两个删除入口都加 root/ancestor/子树拒绝控（main：`-InjectRootReparse root|subtree`；self-reclaim：`-InjectChildFault unknown-state -InjectRootReparse root|subtree`），实测均 exit=4 CLEANUP_BLOCKED 且 cleanupError 含守卫证据、自回收 driverReclaimed=false。
- 控制框架只对自己**已证实无消费者**的新 GUID 目标回收：非链接、无活进程引用、无内嵌 reparse 才删，并记录每目标 before/after 文件数与字节（`controlReclaim`）；未知活进程一律 KEPT。
- 本轮实测：
roots 6->0，newTargets 4->0，Temp 文件 40998/6194195760B -> 40398/6166971330B
；旧 9f26d47b / 046452f2 与固定 etgm-wg-reparse-target 未删未改名。
- 固定旧目标的来源与既往改写影响**无证据可查**，记 UNKNOWN，不声称无影响；未 commit/push、未改共享 current 台账、未跑游戏/未部署。

### J9 重解析控制范围返工（注入只限本轮 Temp fixture，目标本轮独占）
- 入口 SHA256 `939753D9C8F63ACF287CB213A04D9601B22402AB8F5A705EB372FD836578DDE9`，字节 45575；主审命令：`pwsh -NoProfile -File tests\run_work_governor_review.ps1 -Mode normal`、`-Mode selftest`、`-Mode normal -InjectWriteFailure cleanup|result`、`-Mode normal -InjectRootReparse subtree|root`、`-Mode normal -InjectChildFault unknown-state -InjectRootReparse root|subtree`、`-Mode normal -InjectChildFault undrained`。
- `Assert-FreshRoot` 已纯化回通用"新建根"（只做绝对路径/不存在/祖先 reparse 检查 + 建目录），不再含任何注入；注入移入专用 `New-ReparseControl`，只在 Temp fixture 调用一次，`local` 结果根保持普通目录、绝不删除或 link（payload 新增 `resultRootIsLink`/`resultRootFiles` 每轮自证）。
- 目标改为本轮新 GUID `etgm-wg-reparse-<32hex>`：先登记创建意图（path/mode/registeredUtc 入 `controlTargets`），再验证名字、不存在、到卷根祖先无 reparse，才创建；**不复用已存在路径**，固定旧目标 `%TEMP%\etgm-wg-reparse-target` 全程只测量、不写不删。
- 两个删除入口都加 root/ancestor/子树拒绝控（main：`-InjectRootReparse root|subtree`；self-reclaim：`-InjectChildFault unknown-state -InjectRootReparse root|subtree`），实测均 exit=4 CLEANUP_BLOCKED 且 cleanupError 含守卫证据、自回收 driverReclaimed=false。
- 控制框架只对自己**已证实无消费者**的新 GUID 目标回收：非链接、无活进程引用、无内嵌 reparse 才删，并记录每目标 before/after 文件数与字节（`controlReclaim`）；未知活进程一律 KEPT。
- 本轮实测：
roots 6->0，newTargets 0->0，Temp 文件 44329/6054494169B -> 44097/6036942383B
；旧 9f26d47b / 046452f2 与固定 etgm-wg-reparse-target 未删未改名。
- 固定旧目标的来源与既往改写影响**无证据可查**，记 UNKNOWN，不声称无影响；未 commit/push、未改共享 current 台账、未跑游戏/未部署。

### J9 重解析控制范围返工（注入只限本轮 Temp fixture，目标本轮独占）
- 入口 SHA256 `1EDF1AE16B74B221EEFAF58185FA5EF3E8DB770E5E383DD4BED6D135DA993B4E`，字节 45712；主审命令：`pwsh -NoProfile -File tests\run_work_governor_review.ps1 -Mode normal`、`-Mode selftest`、`-Mode normal -InjectWriteFailure cleanup|result`、`-Mode normal -InjectRootReparse subtree|root`、`-Mode normal -InjectChildFault unknown-state -InjectRootReparse root|subtree`、`-Mode normal -InjectChildFault undrained`。
- `Assert-FreshRoot` 已纯化回通用"新建根"（只做绝对路径/不存在/祖先 reparse 检查 + 建目录），不再含任何注入；注入移入专用 `New-ReparseControl`，只在 Temp fixture 调用一次，`local` 结果根保持普通目录、绝不删除或 link（payload 新增 `resultRootIsLink`/`resultRootFiles` 每轮自证）。
- 目标改为本轮新 GUID `etgm-wg-reparse-<32hex>`：先登记创建意图（path/mode/registeredUtc 入 `controlTargets`），再验证名字、不存在、到卷根祖先无 reparse，才创建；**不复用已存在路径**，固定旧目标 `%TEMP%\etgm-wg-reparse-target` 全程只测量、不写不删。
- 两个删除入口都加 root/ancestor/子树拒绝控（main：`-InjectRootReparse root|subtree`；self-reclaim：`-InjectChildFault unknown-state -InjectRootReparse root|subtree`），实测均 exit=4 CLEANUP_BLOCKED 且 cleanupError 含守卫证据、自回收 driverReclaimed=false。
- 控制框架只对自己**已证实无消费者**的新 GUID 目标回收：非链接、无活进程引用、无内嵌 reparse 才删，并记录每目标 before/after 文件数与字节（`controlReclaim`）；未知活进程一律 KEPT。
- 本轮实测：
roots 6->0，newTargets 0->0，Temp 文件 46642/6062774207B -> 46246/6044670034B
；旧 9f26d47b / 046452f2 与固定 etgm-wg-reparse-target 未删未改名。
- 固定旧目标的来源与既往改写影响**无证据可查**，记 UNKNOWN，不声称无影响；未 commit/push、未改共享 current 台账、未跑游戏/未部署。

### J10 第三个回收入口并入统一门禁（target 回收不再旁路）
- 入口 SHA256 `097EFAB9A362F2E3EECB1A72365436D036BAC7456DE99F5D3B9045F31C9B1832`，字节 49576。
- 新增共用 `Test-TargetReclaimGuard(Target,Root,Intent)`：本轮登记归属 + 精确绝对 Temp 边界 + 到卷根**全祖先** reparse + 子树 reparse（`-ErrorAction Stop`，枚举失败记原因并 KEEP，绝不当空）+ 所有登记 child 的**真实** EXITED+排空（合成记录故障须有篡改前证明）+ 后代 PID 不存在且终止已核 + **root 别名与 target 双路径**活消费扫描（枚举失败同样 KEEP）。
- 之前 controlTargets 回收只查 isLink/自身进程/内嵌 reparse，会绕过前两个入口的门禁；现在三个入口同一守卫，且没有新增第四套框架。
- 新增隐藏负控 `-InjectTargetConsumer none|target|alias`：起一个真实存活子进程并在命令行里引用 target 或 root 别名；实测两例 target 均 **KEPT**（note 含 live consumer via target / root alias），`fullyClean=false` 且带 finalNote，不再声称全清；真实正控（无消费者）仍 RECLAIMED。
- 每目标 before/after 文件数与字节：测不出记 `UNKNOWN`，不默认 0；`targetsKept`/`fullyClean` 明确区分主门拒删与最终实物回收。
- 本轮不清扫任何旧根；旧固定 etgm-wg-reparse-target、9f26d47b、046452f2 与所有旧 local/Temp/build 未删未改名未补录；J8 正常/8 模式记录保留，未倒填合成 PID。

### J11 第三入口门禁与活消费负控（最终身份）
- 入口 SHA256 `2F6C70E36CB7CCA90B8C6200C73BE7BE19C87F0C6A89FFE6C41B9CF457BC0402`，字节 49899。
- `Test-TargetReclaimGuard` 统一门禁已接入 controlTargets 回收；每目标回收独立 try/catch，守卫自身异常一律 KEPT 并留 note，单个目标出错不再中断整批。
- payload 顶层导出 `targetsKept`/`fullyClean`/`finalNote`/`controlReclaimError`，主门拒删与最终实物回收分别可见；测不出字节记 UNKNOWN。
- 活消费负控 `-InjectTargetConsumer target|alias` 起真实存活子进程引用 target 或 root 别名：实测均 KEPT 且 fullyClean=false；安全正控（无消费者）RECLAIMED；睡进程按 PID+命令行引用核验后有界终止。
- 本轮不清扫旧根；旧固定目标与 9f26d47b/046452f2 未删未改名未补录；J8 正常/8 模式记录保留。

### J12 统一门禁实测与最终身份
- 入口 SHA256 `A6EA0E45B0E54B195ABB4515CE55DD7FDA97B512696FC21FD98D2B02613F9C5C`，字节 49908。
- 统一门禁 `Test-TargetReclaimGuard` 覆盖：本轮登记归属（显式 foreach，避开 `@($script:controlTargets)` 在该环境下的 "Argument types do not match"）、精确绝对 Temp 边界、到卷根全祖先 reparse、子树 reparse（Stop，失败即 KEEP）、登记 child 真实 EXITED+排空（合成故障须篡改前证明）、后代 PID 消失且终止已核、**root 别名与 target 双路径**活消费扫描。
- 实测：无消费者时 target RECLAIMED；`-InjectTargetConsumer target|alias`（真实存活子进程 300s，命令行引用 target 或 root 别名）target 均 **KEPT** 且 note 含 live consumer、`fullyClean=false`；睡进程按 PID+命令行核验后有界终止。
- 每目标独立 try/catch：守卫自身异常一律 KEPT 并留 note，不中断整批；测不出字节记 UNKNOWN；payload 顶层导出 targetsKept/fullyClean/finalNote/controlReclaimError。
- 本轮不清扫旧根；旧固定目标与 9f26d47b/046452f2 未删未改名未补录；J8 正常/8 模式记录保留。

### J12 统一门禁实测与最终身份
- 入口 SHA256 `45417325D97E6057F393A49A54E47B47A3CE17D17AEC849FF38DB52CA7A153C9`，字节 49896。
- 统一门禁 `Test-TargetReclaimGuard` 覆盖：本轮登记归属（显式 foreach，避开 `@($script:controlTargets)` 在该环境下的 "Argument types do not match"）、精确绝对 Temp 边界、到卷根全祖先 reparse、子树 reparse（Stop，失败即 KEEP）、登记 child 真实 EXITED+排空（合成故障须篡改前证明）、后代 PID 消失且终止已核、**root 别名与 target 双路径**活消费扫描。
- 实测：无消费者时 target RECLAIMED；`-InjectTargetConsumer target|alias`（真实存活子进程 300s，命令行引用 target 或 root 别名）target 均 **KEPT** 且 note 含 live consumer、`fullyClean=false`；睡进程按 PID+命令行核验后有界终止。
- 每目标独立 try/catch：守卫自身异常一律 KEPT 并留 note，不中断整批；测不出字节记 UNKNOWN；payload 顶层导出 targetsKept/fullyClean/finalNote/controlReclaimError。
- 本轮不清扫旧根；旧固定目标与 9f26d47b/046452f2 未删未改名未补录；J8 正常/8 模式记录保留。

### J13 活消费负控修正与统一门禁实测
- 入口 SHA256 `87CFF2EDF20444872C774F1073E730ABA660ED6B6BC169937D7841E81A56EACC`，字节 50009。
- 上轮活消费负控没立住的原因：睡进程命令行写成 `-Command "Start-Sleep -Seconds 300" <ref>`，ref 被当成第二条命令导致进程立即退出。现改为把 ref 放进命令注释（`Start-Sleep -Seconds 300 # <ref>`），进程真存活且命令行确实引用 target 或 root 别名。
- 统一门禁 `Test-TargetReclaimGuard`：本轮登记归属 + 精确绝对 Temp 边界 + 全祖先/子树 reparse（Stop，失败即 KEEP）+ 登记 child 真实 EXITED+排空（合成记录故障须篡改前证明）+ 后代 PID 消失且终止已核 + root 别名与 target 双路径活消费扫描；守卫异常一律 KEPT 并留 note，测不出字节记 UNKNOWN。
- 实测：无消费者时新 GUID target RECLAIMED（含 `4,537,631 B -> 0 B` 实账）；`-InjectTargetConsumer target|alias` 两例 target 均 **KEPT**、note 含 `live consumer via target/root alias`、`targetsKept=1`、`fullyClean=false`；睡进程按 PID+命令行引用+创建时间三重核验后有界终止。
- 尚未单独构造 target 自身祖先 reparse 的注入控（root 别名案例已覆盖祖先分支的读取路径），留待主审决定是否补；本轮不清扫旧根，旧固定目标与 9f26d47b/046452f2 未删未改名未补录，J8 正常/8 模式记录保留、未倒填合成 PID。

### J10 主审发现：fullyClean 字段顺序缺陷（先算后测）与修复
- 主审复跑 normal exit=0 与 cleanup 写失败 exit=5 均符合合同、Temp 各 4537292→0、6 child EXITED/drained/子合同全过、源稳；但两份 result.json 的 `fullyClean` 都是 false（正常也 false）。源码缺陷：`$cleanup.fullyClean` 在 `$finalResidueCount` 实测赋值**之前**就用它计算，且条件里还绑了 `$cleanup.status -eq 'CLEANED'`，所以写失败时清理事实为真也被判 false。
- 修复：删除提前计算，改为在 root/target/residue 与测量错误**全部实测之后**一次算出——`fullyClean = (targetsKept==0 && finalResidueCount==0 && measureErrors.Count==0)`，不再依赖 status；`finalNote` 同样在实测后生成（正常输出 `cleanup fact true: residue=0 targetsKept=0 measured (status=...)`，留存/未知输出 `not fully clean: ... measureErrors=...`）。测不出 bytes 记 UNKNOWN 并计入 measureErrors，keep/未知一律 false。未新增第四套回收入口、未改任何安全门。
- 实测（有界最小控，不重跑整套 10 模式）：normal exit=0 status=PASS fullyClean=true；wf-cleanup exit=5 status=WRITE_FAILED 且 fullyClean=true（清理事实真）；keep-alias exit=4 fullyClean=false（live consumer 拒删仍在）。新源 SHA256 `241324846DA7CC88169CB68F38341A599CF952045F84E6DB88CF31B8F98B7EA2`，字节 50692。
- 主审两份回执原样保留未覆写：local/work-governor-review-67039b8b/result.json 12896B/906035B0… 与 local/work-governor-review-16980fbb/result.json 14036B/60137D67…（本轮只读校验）。local 容量 47089f/1321223186B -> 47105f/1322857049B，本轮新 GUID Temp 根已按绝对路径/无活进程/无内嵌 reparse 复核后回收，未扫任何旧根、旧固定 target、9f26d47b/046452f2 与旧 local/Temp/build。
- 未覆盖边界如实保留：target 自身祖先链 reparse 仍无单独注入控；未 commit/push、未部署/未跑游戏、未写 shared current/ledger；#8 与整体 Goal 不闭，主审独立复跑最后字节为准。

### J10b 本轮收尾与残留如实记录
- 修复后入口 SHA256 `241324846DA7CC88169CB68F38341A599CF952045F84E6DB88CF31B8F98B7EA2`，字节 50692；主审两份回执只读校验未覆写（12896B/906035B0…、14036B/60137D67…）。
- 本轮三个新 GUID Temp 根全部回收：前两个由 runner 自身清理（gone），第三个（keep-alias）因我本轮驱动漏杀注入的 alias 睡进程而被判有活消费者保留；已按 PID+命令行引用核验后终止该睡进程（`Start-Sleep -Seconds 300 # <root>`），复核无 pwsh 引用后删除 1 个 junction 链接并回收该根（gone=true）。这是我的驱动缺陷，非产品/门禁缺陷。
- Temp 仍有 16 个前几轮（J9/J13）留下的新 GUID `etgm-wg-reparse-<32hex>` 控制目标：consumer 负控按设计 KEPT 的产物；按“本轮不清扫旧根”的指令未删除，未触碰固定 `etgm-wg-reparse-target`，可由主审决定是否做有界回收。
- 边界不变：target 自身祖先链 reparse 仍无单独注入控；未 commit/push、未部署/未跑游戏、未写 shared current/ledger；#8 与整体 Goal 不闭。

### J11 提交准备与边界精校（只写本文档；不改代码/runner、不跑测试、不生成/删除产物）

- 基线 HEAD `eeb7292f131f347cdab773cde39c567a80b43726`；J 主入口 `tests/run_work_governor_review.ps1` = `241324846DA7CC88169CB68F38341A599CF952045F84E6DB88CF31B8F98B7EA2`（50692 B），主审已就该身份独立复跑。

#### 已独立（主审两轮回执，直接引用其结论）
- `normal`：exit=0 / PASS / `fullyClean=true`；`InjectWriteFailure cleanup`：exit=5 / WRITE_FAILED / `fullyClean=true` 且 writeFailures=1；两轮 6 个 child 均 EXITED/drained、子合同为空，18 个输入稳定，Temp 各 100 文件 4537292 B→0 B，且根经主审回查不存在。
- 回执身份：`local/work-governor-review-19ebf0f8/result.json` 12904 B / `B983CB48FEE224E9ADA6EA93A0A279592701B33FD68634791B9932B5573E4D25`；`local/work-governor-review-6469970d/result.json` 14044 B / `5BE4BEDB068EA5C3C5084D84D41C5CB4A8F0E1211565E172303B14E79FA5E572`。
- 历史原样保留、未覆盖：`local/work-governor-review-67039b8b/result.json` 12896 B / `906035B01D6E5B48228F6662AEA245622F925276EDEE3CDEAE8C3FC3F82FC882` 与 `local/work-governor-review-16980fbb/result.json` 14036 B / `60137D67818F2625A08D2AFF4C7E0796D23AA759ABD5CEB58701F7CCF4527F3A`（两者 `fullyClean=false` 为修复前历史，保留不改写）。

#### 仍未独立（不得扩称）
- target 自身祖先链 reparse 注入控、以及其它安全注入未独立全跑；真实 `Update` 长局、弱网、四端拓扑、冻结 ABBA、默认 D3D11 实机性能均未做。
- 已独立的只是**源绑定离线模型与接线证据**：clocks 18/0；reporting 43 checks / 14 mutants / 4 wiring；clockbudget 3 mutants 与长 float 数学模型。它们证明的是离线合同与接线，**不是**真实 Update、长局、ABBA 或四端性能。

#### 源身份（9 个 J 相关产品源，逐文件字节 + SHA256）

| 路径 | 字节 | SHA256 |
| --- | --- | --- |
| `src/EtgMultiplayerWorkScheduler.cs` | 57580 | `1ABC739CC8627FDB7ED6A1C41CF3094EF01BF4C34D113153F0621D00300DC2D4` |
| `src/EtgMultiplayerMod.cs` | 448488 | `E2B54D89466621D26B7E319D9533B2AD5A875343B3E08058D35AD1EF1D1BECC2` |
| `src/EtgMultiplayerWorld.cs` | 87714 | `011A77AC65888A60DDDDE264B53D31EC687504B8DF17530F5A8C03EF6EEF4F87` |
| `src/EtgMultiplayerProjectiles.cs` | 80291 | `9511A016AAF557F0373EFA52D0D152CB4793AE2A1A7A547BF6981D643C9A1A9F` |
| `src/EtgMultiplayerGoopBaseline.cs` | 108721 | `5E97F7F36AE55448A62DE79DFCA62F77E1BAACC71830F4A03927413667426058` |
| `src/EtgMultiplayerBlanks.cs` | 63685 | `634EAD929B225050A29C863988CFE39D5FDDBA81057068D7853204766B8BB9B3` |
| `src/EtgMultiplayerCannonbalrogSmokeHost.cs` | 9303 | `B357EDAF06DD639C05D165925143F71FC4BB922B18E3D627433DE484BECEB137` |
| `src/EtgMultiplayerMineFlayerTrailHost.cs` | 8159 | `DDDFC563D0F8B56B76D2324DAC5C1BD4961D8842D51F9EF99CED9A6F8F04B5CF` |
| `src/EtgMultiplayerDemonWallDeathHost.cs` | 8303 | `00F6FBDBF8B42AC897290EFACB7E2AAE97388CF9FC7F5432AB562C46B7765D0F` |

- 归属提醒：`src/EtgMultiplayerMod.cs` 同时含 **B（房间诊断）** 的接线，不能把整文件改动归于 J；整文件 sync 前须主审联合核对 B/J，且 B 代码本轮未被触碰。其余 8 个源为 J 的预算时钟/预约接线候选。

#### J 的测试/driver 依赖精确提交候选路径（逐文件字节 + SHA256）

| 路径 | 字节 | SHA256 |
| --- | --- | --- |
| `tests/run_work_governor_review.ps1` | 50692 | `241324846DA7CC88169CB68F38341A599CF952045F84E6DB88CF31B8F98B7EA2` |
| `tests/test_work_governor_clocks.ps1` | 14940 | `F2AD5DA08BAD4329BEB7241956F69CE7F76DE7B45C8D8B50DA1454470CF76DEB` |
| `tests/test_work_governor_reporting.ps1` | 12887 | `4CFAF3F535F7E7B2683C6D93641C7AA0FFA27F64B8DAB44B9BB4756937C0C524` |
| `tests/test_work_governor_clockbudget.ps1` | 38628 | `63A5315A65335A70674B66D0594C047038132AD23D36C9641F9A50A220202DF4` |
| `tests/WorkGovernorClockTests.cs` | 5727 | `E97E57DEB626AE631774B60EBB94617CE38553F451A76E10F93B0A74E38DED35` |
| `tests/WorkGovernorReportingTests.cs` | 15472 | `CA0BA6E074D95387FD6CBF07CF42D04BE47B39C6674ADA5DBCEDE386DDB2D784` |
| `tests/WorkGovernorClockBudgetTests.cs` | 22073 | `262CC14083503B10F9FA36B1BFA0360AF1FB1CD9BEA3073F0F0045C59DE52C36` |

- 引用但**非 J 所有**的共享依赖（列身份，不主张所有权、不改动）：
  | `tools/prune_local.ps1` | 12269 | `F9655569585771BC3302DF821D24583CAAD9C2224D6F0686CD83768D16BFC3C1` |
  | `tools/prune_local_outputs.ps1` | 6679 | `C8F04B81E5F1244A2C7BC0E9F04340A44D654319A6659AF301B23F249BABE7A2` |
  | `tests/R6LegacyBudgetReference.cs` | 4664 | `4690FDC4651709C13B799EC45F003C2D9A09CA7F3B90D04CC284D1D5729B9B80` |
- 本列表不含其它 worker 的任何文件（A 反射 / B 房间 / C 诊断工具 / D 矩阵 / E Goop / F NPC / G 同伴 / H 音频 / I 恢复模块、公共 `docs/current` 台账、其它 `tests/*`），也不猜任何测试计数。

#### 存储、清理与权限边界
- 本轮不生成测试产物、不做任何删除、不恢复旧产物；16 个旧 controlTargets、`9f26d47b`、`046452f2` 与旧固定 `etgm-wg-reparse-target` 保持原有来源/用途/UNKNOWN 记录，不以历史引用为永久保留理由，也不绕规则删除。
- 公共 `docs/current` 摘要与 ledger 当前由 H2 提交准备独占，本轮未获写权、未提前编辑；完成后交回主审决定串行更新。
- 未部署、未跑游戏、未执行 native；未 `commit`/`push`；#8 与完整 Goal 不关闭。

#### K2 窄修复（D2/D3，静态候选，尚未运行）

- **改动面**：只改 5 个测试 runner（`tests/test_cannonbalrog_smoke.ps1`、`tests/test_demon_wall_death.ps1`、`tests/test_mine_flayer_trails.ps1`、`tests/test_v04_producers.ps1`、`tests/test_s2_integration.ps1`），0 个新文件；**产品源 0 字节改动**（27 处 Stopwatch 实现原样保留，未在生产热路径加 `Func`/全局 API）；三个已通过的 WorkGovernor runner/driver 未改。
- **D3（夹具时钟域）**：在 runner 的输出目录副本 / 抽取文本上做最窄 clock-provider 替换——两条规范串分别换回 `Time.realtimeSinceStartup * 1000.0`（毫秒支）与 `Time.realtimeSinceStartup`（秒支），仓库源不改写。逐文件命中数断言（`EtgMultiplayerMod.cs` 26/0、`EtgMultiplayerWorld.cs` 9/0、host 4/0、`EtgMultiplayerProjectiles.cs` 2/0、`EtgMultiplayerGoopBaseline.cs` 2 毫秒 + 3 秒）+ 替换后 provider 文本增量断言 + BOM/CRLF 保持；runner 级总命中断言 39/39/41（三个 host runner）与 3/4（v04/s2）。**控制流与预算阈值不变**：替换后 7/8 个产品文件与 `HEAD` blob 逐字节相同（`git hash-object --no-filters` 对 `git rev-parse HEAD:<path>`），仅 `src/EtgMultiplayerMod.cs` 差 4 增 1 改（= B 侧两条接线 + HEAD 的 `profileFrameStart` 局部量写法，取值等价）。没有 Sleep、没有真实 uptime 参与。
- **D2（变异锚点）**：cannonbalrog 的 `host-reserve-units`/`host-settle-units`/`host-phase-units` 与 demonwall 的 `host-reserve-units`/`host-settle-units` 共 5 个锚点改指新规范串；变异源改读活产品源文本，快照仅作编译输入。静态空跑已证：5 个 target 在活源中存在，替换后变异体携带历史错误单位文本（`start = Time.realtimeSinceStartup;` 等），负控数量与断言未减。
- **输出**：三个 host runner 新增 `-OutputDirectory`（缺省路径与守卫不变，拒绝已存在目录，不删旧产物）；`test_v04_producers.ps1`/`test_s2_integration.ps1` 新增 `-IsolatedTempOutput`，仅允许系统 temp 根下的全新目录。运行产物只落全新 GUID temp，仓库只写最小 `local/` 回执。S3 未动（无证据表明其编译集含被改时钟文本）。
- **状态**：静态候选完成，**未运行任何 runner**；待主审批准后按交付消息的命令执行。

##### K2 返工（主审 6 条，静态完成，仍未运行）

- **GUID 独占 + 祖先链**：5 个 runner 统一用移植自本 driver 的 `Assert-K2FreshRoot`（绝对路径、叶子 `^etgm-k2-{cb|dw|mf|v04|s2}-[0-9a-f]{32}$`、系统 Temp 根内、不存在、逐级祖先无重解析点、创建后为空）；`build\...` 默认输出与 `New-Item -Force`、`-IsolatedTempOutput` 全部移除。
- **有界 child**：`Invoke-K2Child`（双流重定向 + `WaitForExit(timeout)` + `Kill($true)` + 击杀核验 + 有界排空）接管所有 `csc.exe` 与 fixture exe；`$LASTEXITCODE` 与裸 `&` 调用清零。`trap` 驱动的 `Invoke-K2Fence` 在失败路径也写 `k2-harness.json`（`status/failure/inputs/children/liveProcesses/drift/cleanup`）。
- **冻结与命中计数**：三个 host runner 冻结未变换原文供变异锚点，`Contains` 判定改为命中数 == 1；v04/s2 的 `Substring($root.Length+1)` 换成 `original`/`generated` 分类 + before/after 哈希；v04 BOM 已恢复（5 文件 BOM 与 HEAD 一致）。
- **失败路径证据（真实执行骨架，0 仓库产物、未编译）**：超时子进程 `timedOut=True killVerified=True drain=True KILLED` 且事后 `liveProcesses=0`；`exit 7` → `EXITED`；围栏绿 `drift=0`、红 `drift=1 status=FAIL`；`trap` 注入 `throw` → exit 1 且回执 `status=FAIL` 保留失败文本与 cleanup 前后字节。
- **本机 PS 7.6.6 坑（已修）**：`@(<泛型 List[object]>)` 抛 `Argument types do not match`，改用 `[object[]]`；建议进仓库规则。
- **新哈希**：`test_cannonbalrog_smoke.ps1` 57703/`F97F7252…`、`test_demon_wall_death.ps1` 60829/`2E6227A3…`、`test_mine_flayer_trails.ps1` 58677/`FB0FD05F…`、`test_v04_producers.ps1` 21496/`0F80193E…`、`test_s2_integration.ps1` 20798/`7C836813…`（完整值见 `docs/current/issue8-21-submission-audit-20261013.md` §11.1）。
- **第二轮返工（主审 4 条）已完成，SHA 以上失效**：`$exactOwnedRoot` 门禁（拒绝目录零写入）+ `CreateNew`/回读/编号回执（不覆盖先前结果）；child 记镜像哈希/pid/StartTime，`killVerified=false` → UNKNOWN，击杀结束的流不算 drained，存活判定区分「已消失」与「查询失败=UNKNOWN」，命令行匹配列表按 ExecutablePath 分 orphans/pathMatched；v04/s2 先冻结**全部**实际输入（抽取源、常量源、fixture、runner、每个编译源）再抽取/编译，工具链身份含 csc/csc.rsp/pwsh/框架引用，v04 生成头不再自称 verbatim；围栏三类检查各自独立、失败并入 `.problems`，正常结束只删本轮可再生 `*.exe` 并记 `removed/retained`，不安全条件显式 `BLOCKED`。探针证据与第二轮完整 SHA 见同文件 §11.2；**准确声明：0 个 C# 套件被编译/执行，但 K2 确实运行过 PS 探针并有 %TEMP% 产物**。


##### K2 第三轮（主审 AST 复核 4 缺陷修复，静态，无运行）

- v04/s2 的 `Get-K2IdentityEntry` 定义与 `$identity` 初始化在第二轮整块替换中丢失（调用 3/5 次、定义 0），已恢复并把定义/初始化排在首次冻结之前；s2 的 `-SourceRoot` 解析块一并恢复（非默认根必须 `-RegressionOnly`，`$identityRoot` 跟随 `$SourceRoot`）。
- 清理不再无条件执行：`$cleanupGate = (livenessConclusion -eq 'CLEAR') -and (unproven.Count -eq 0)`，门不通过时 `cleanup.status='BLOCKED'` 并记 reason；`Invoke-K2Cleanup` 复验 Root 及全部祖先无重解析点。
- `Invoke-K2Child` 先登记最小记录再读元数据（各自有界 try/catch）；存活判定按 `Get-K2ControllerChain` 身份排除已知控制器，其余引用根的消费者一律 unknown/orphan（失败）。
- 工具链逐项前后重新哈希并进 `problems`（缺项也失败）；容量改 `scopeBeforeCleanup`/`scopeAfterCleanup` 实际两采。
- 新 SHA：cannonbalrog 72456/`00400FDB…`、demonwall 75405/`50CD874D…`、mineflayer 73251/`54E23995…`、v04 37051/`87B7B546…`、s2 36541/`91AD7760…`；完整证据见 `issue8-21-submission-audit-20261013.md` §11.3。
##### K2 V04 -Smoke 单次运行（主审批准）与失败因果

- 固定 SHA `145DECFB…`、默认新 GUID Temp、退出 1、`V04 checks=42 failures=1 findings=2`；回执 `problems=0 liveness=CLEAR cleanupGate=True drift=0 toolchain=8 frozenCopies=17`，children 两路 EXITED+drained ⇒ 基础设施正常，失败是具名断言。
- 容量：清理前 `24 文件/1546561 B`，含回执后 `25 项/1586012 B`；本轮 `removed=0 retained=24` 属**失败轮保留待定位**，不得记为已清理。
- 因果：登记用毫秒域（`100.0 s → 100000 ms`）而 P03 控制查询传秒值 `110.0` ⇒ `-99890`；v04 编译集内 0 个残留 `Stopwatch.GetTimestamp()`（含生成物），故非漏替换。最小修复（唯一改动）在 `tests/V04ProducerTests.cs`：查询改用同毫秒域 `110.0 * 1000.0`，未改产品时钟、未删断言；未重跑。

##### K2 续作：闭包级内存诊断中的时钟替换复算与 V04 秒/毫秒域静态核实（2026-10-13，未运行）

- 以内存 Roslyn（0 文件、0 子进程、无 Emit）复现 5 个 runner 的真实编译闭包，并按 D2/D3 口径复算 clock-provider 替换命中：cannon 39（Mod 26 毫秒 + World 9 毫秒 + Host 4 毫秒）；demon 39（Mod 26 + World 9 + Host 4，公开 3 项 + 用例闭包 1 项）；mine 41（Mod 26 + World 9 + Projectiles 2 + Host 4）；v04 3（`TickGoopBaselineOutbox` ms=2/sec=1）；s2 4（`TickGoopBaselineOutbox` ms=2/sec=1 与 `OpenBaselineTransfers` ms=0/sec=1）。每处替换按「原文跨度先证 → 只替换 clock provider → 替换后 provider 文本增量核对」执行，闭包 `errors=0`，控制流与预算阈值未改。
- s2 的夹具时钟同步两处：`SendBoundaryFixture.cs` 补丁 1 处（ms+sec = 2）、`ProductMethods.cs` 1 处（= 2），合计 4 = runner 的 `$clockExpectedTotal`。
- **V04 秒/毫秒域静态核实（当前修订）**：`tests/V04ProducerTests.cs:202-211` 的 `V04Tick` 先 `Time.realtimeSinceStartup = (float)nowSeconds;`，再 `double nowMs = nowSeconds * 1000.0;`（`:205`），随后 `BeginFrame(nowMs)`（`:206`）与 `EndFrame(nowMs, 16.0)`（`:209`）——进入 governor 的已是同一毫秒域，不存在秒值直传毫秒入口。
- P03（`:330-388`）：`V04Tick(100.0)`（`:340`）使产品登记侧写入 100000 ms；两条控制共享同一毫秒查询点 `controlNowMs = (100.0 * 1000.0) + 500.0`（`:354`）：挂起控制 `StreamWaitMs(..., controlNowMs)`（`:355-356`）断言 `waitAfterSuspend == 0.0`（`:371`），健康控制 `StreamWaitMs(..., controlNowMs)`（`:383-384`）断言 `controlWait > 0.0`（`:388`）。被否决的两种写法记录在 `:344-353`：秒值 `110.0` → `110 - 100000 = -99890`；`110000` → 距时间戳 10000 ms，超出 `StreamStaleMs` 窗口。产品侧：`src/EtgMultiplayerWorkScheduler.cs:191` `StreamStaleMs = 2000.0`、`:579-582` `StreamLive`（`now - streamLastSeenMs <= StreamStaleMs`）、`:593-598` `StreamWaitMs`（未 live 返回 0，否则 `now - streamWaitSince`）。
- 结论：当前修订在同一毫秒域内自洽；`issue8-21-submission-audit-20261013.md` §11.7 记录的 P03 42/0 PASS（`governorWaitMs=500`、`governorWaitMsAfterSuspend=0`）是该同域修复的因果验证。本节不重开 §533-537 的历史记录：那里的 `110.0 * 1000.0` 单点写回已被共享 `controlNowMs` 的写法取代。