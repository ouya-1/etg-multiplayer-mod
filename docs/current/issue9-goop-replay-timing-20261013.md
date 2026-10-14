# #9 Goop 重放计时与跨进程帧号：反证式复核 + 静态候选（DSH / I18，2026-10-13）

**性质**：只读 IL 取证 + 反证式复核 + 静态候选（测试与 runner 已交付但**未编译、未运行**）。
未改任何 Goop 产品/E 的候选/旧 runner/公共 current/ledger；未执行 Unity/Wwise/native 方法体；
未启动游戏；未生成 Temp 目录；未删除任何文件；未 commit/push。**不关闭 #9。**

- 基线：`HEAD = c8ca976117db6826c5468088f832014848a57fdb`。
- 复核立场：I17 的三条主张**不按"发现成立"带入**，逐条独立证明/撤回，任一条不成立即撤回并改写。
- 方法：CodeGraph 先行（`codegraph explore goop` / `"goop timer"`；索引对两个 WIP 文件报 drifted，
  故全部行号改由**直接读盘 + 只读 Cecil 扫 IL**得出）；Cecil 只读遍历 `Assembly-CSharp.dll`；
  对两个新文件只做**内存语法解析**（Roslyn `ParseText`，0 诊断，无编译产物、无执行）。

## 1. 身份（本轮交付与输入）

| 对象 | 字节 | SHA256 |
|---|---|---|
| `tests/GoopReplayTimingTests.cs`（新，26 项检查） | 45,936 | `A69789AEE9A82C70F2C7CA444604CCC7D5C2FF53DE1CFDAB08E2F5E0B811644B` |
| `tests/test_goop_replay_timing.ps1`（新，安全版 runner） | 18,573 | `701E8264B1970B210FA91F7C63BD3F9EF3C193DE5C373488F61388AB79A6B7DB` |
| `..\EtG_Data\Managed\Assembly-CSharp.dll` | 7,888,896 | `C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3` |
| `tools/sync_audit/bin/Debug/net8.0/Mono.Cecil.dll` | 356,864 | `769A59793D4B8885BBBFBC5AEE8F57A0D4E34D275C56C60C03994309B87F67E9` |
| `tools/extract_product_members.ps1` | 3,174 | `19B871C33448336EBBE1D05AE3DEE399A7214452DBA4ADC85EB9688520872A16` |
| `csc.exe`（`Framework64/v4.0.30319`） | 2,569,832 | `46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00` |
| `src/EtgMultiplayerGoop.cs`（E 的 WIP，`M`） | 114,796 | `A22A1DB3B4B1AD9796042FF3DAC3A6D52076EAFC181797B44E9B8AEB4DA6C10B` |
| `src/EtgMultiplayerGoopWire.cs`（E 的 WIP，`M`） | 48,470 | `DA9EC7D6BD5E6F4A522DE12187D414861EEB239AA57EBC888464C6E1DC60A7FA` |
| `src/EtgMultiplayerGoopNativeAdapter.cs`（HEAD） | 41,122 | `FD2B674461C495E6B65A8FFC67025A6B2D5826EC0416D6BBBAEF657C3C4EEB03` |
| `src/EtgMultiplayerGoopBaseline.cs`（E 的 WIP；J 的 StopWatch 改动未触碰） | 108,721 | `5E97F7F36AE55448A62DE79DFCA62F77E1BAACC71830F4A03927413667426058` |

## 2. 主张一：`frameGooped` 跨进程恢复 —— **证明（并且比 I17 更严）**

**签名（实测）**：`DeadlyDeadlyGoopManager::AddGoopedPosition(IntVector2 pos, Single radiusFraction,
Boolean suppressSplashes, Int32 sourceId, Int32 sourceFrameCount)`，413 条 IL。

**逐条原始偏移**：

| 偏移 | 真实指令与条件 |
|---|---|
| `IL_0000-000F` | `call GameManager::get_Instance` → `IsLoadingLevel` → `brtrue` → `ret`：加载门最先 |
| `IL_01A6-01BA` | `ldarg sourceFrameCount; ldc.i4.m1; beq IL_01B5` → 是 -1 就 `call Time::get_frameCount`，否则 `ldarg sourceFrameCount`；`IL_01BA stloc V_10` = **`frame`** |
| `IL_01DD-01EB` | `ldloc V_12; ldfld frameGooped; ldloc V_10; ble IL_01EC; ret` → **条件是 `frameGooped <= frame` 才继续**，严格大于则 `ret`（相等**不**拒绝） |
| `IL_01EC-01F8` | `ldfld eternal; brfalse IL_01F9; ret` → **第二条拒绝路径**：`eternal` 格子同样直接返回（与帧号无关） |
| `IL_01F9-0206` | `ldfld IsOnFire; brfalse IL_0208; ldc.i4.1; stloc V_9`（旧格子的燃烧态被取出，留给后续粒子判断） |
| `IL_0208-020B` | `RemoveGoopedPosition(pos)`：旧格子**被移除**，不是原地续期 |
| `IL_0210-0249` | `new GoopPositionData(pos, m_goopedCells, goopDefinition.GetLifespan(radiusFraction))`；`IL_022A-0240` 再次做同一哨兵转换后 `stfld frameGooped`；`IL_0247-0249` `stfld lastSourceID = sourceId` |
| 全模块 `frameGooped` | 只有 3 处：`AddGoopedPosition` 的 `ldfld`/`stfld` + `GoopPositionData::.ctor` 的 `stfld`；`LateUpdate`/`DoGoopEffect`/`DoTimelessGoopEffect`/`AssignVertexColors`/`IsPositionIn*` 都不读 |

**结论（比 I17 更强）**：通过守卫时不是"刷新寿命"，而是**整格重建**——旧 `GoopPositionData` 被丢弃，
新对象带着 `frameGooped = frame`、`lastSourceID = sourceId` 和构造函数默认状态出生。
所以接收端被守卫挡下的后果不止寿命：**该格的燃烧/冰冻/电击态也不会被主机的这次 add 重置**。

**产品实际传入的参数与客户端时间序列**（逐行）：

1. 快照捕获：`wire.frameGooped = cell.frameGooped`（`src/EtgMultiplayerGoopNativeAdapter.cs:275`），
   编码 `record.frameGooped = wire.frameGooped`（`src/EtgMultiplayerGoopBaseline.cs:1301`）
   → 传输的是**宿主进程**的帧号（`public uint frameGooped`，adapter:42）。
2. 快照安装：`GoopNativeRestoreBatch(pair.Key, pair.Value, records[pair.Key], true, 0, 0, keepSet)`
   （`GoopBaseline.cs:1488`）→ 到 adapter 的 7 参重载（`:385-406`）
   → `addPosition.Invoke(manager, new object[] { key, 1f, true, sourceId, sourceFrameCount })`
   **`sourceFrameCount = 0`**（不是 -1）→ 原生 `frame = 0`。
3. 随后产品**自己**把宿主帧号写回：`goopLens.frameGooped.SetValue(data, (int)record.frameGooped)`
   （`src/EtgMultiplayerGoopNativeAdapter.cs:343`）→ 该格从此带着宿主帧号。
4. 之后主机发来的**实时** add：`ApplyGoopOp` 传 `GoopWire.SourceFrameCountCurrent = -1`
   （`src/EtgMultiplayerGoop.cs:1162/1165`；常量 `src/EtgMultiplayerGoopWire.cs:62`）
   → 原生 `frame = Time.frameCount`（**客户端自己的**帧计数）→ 与恢复格上的宿主帧号比较。
5. 因此：**当宿主进程的帧计数领先于客户端时（后加入客户端的常态），主机的实时 add 在客户端被原生
   直接 `ret` 掉**；反向（客户端计数更大）才会继续。方向由"哪个进程先启动"决定，不是概率事件。
6. 唯一读该字段的产品代码是自己的 aging（`adapter:514/523`），它只处理"本帧创建"的格子
   （`:523` 要求 `frameGooped == Time.frameCount`），对恢复格无纠正作用；native 的寿命递减与帧号无关。

**可证伪性**：若 `AddGoopedPosition` 的守卫是 `bgt`（大于才继续）或比较的是别的字段，本主张即撤回；
候选里的 `native-addposition-shape-matches-the-model` 现在检查的正是 **`ldfld frameGooped` + `ble` + `ret` 三连**，
而不是只找一个 `ble` 词。

## 3. 主张二：火焰时长是每进程随机抽取 —— **证明（但"两端必然分叉"仍留一个 UNKNOWN）**

**执行路径条件（`LateUpdate`，1025 条 IL）**：

| 偏移 | 条件 |
|---|---|
| `IL_0644-064B` | `IsOnFire` 为假 → 跳过整个计时块 |
| `IL_0650-0673` | `remainingFireTimer -= dt`、`totalOnFireTime += dt` |
| `IL_0678-068A` | `totalOnFireTime >= goopDefinition.igniteSpreadTime` 才进入蔓延块 |
| `IL_0697-06DE` | 遍历 `neighborGoopData`：邻居非空且未燃烧且 `Random.value < 0.2`（`IL_06BA-06C4`）→ **`call IgniteCell`（IL_06D9）**；否则 `totalOnFireTime = 0` |
| `IL_0705-0711` | `m_fireSystem != null`（`Object::op_Inequality`） |
| `IL_0716-071D` | `IsOnFire` |
| `IL_0722-072E` | `remainingFireTimer <= 0`（`bgt.un` 为正则跳过） |
| `IL_0733-073C` | `(cell.x % 2) == 0`（`rem 2` + `brtrue`）——**门只看 x**，不是 x+y |
| `IL_07A1-07B0` | `V_19 = Random.Range(1f, 1.5f)` |
| `IL_07B2-07C1` | `V_20 = Random.Range(0.75f, 1f)`（同一次刷新**抽两个数**） |
| `IL_07C3-07CF` | `HasPlayedFireOutro` 为真直接跳到赋值 |
| `IL_0A2E-0A38` | `remainingFireTimer = V_19 - 0.125f` |

**"宿主与客户端是否都会执行同分支"**：
`m_fireSystem` 是游戏自己装配的实例字段，产品源码里**没有任何** `m_fireSystem` 引用
（全 `src/*.cs` grep 为空），所以它是否为空既不是产品决定、也无法从元数据静态读出。
**结论分两半**：条件本身（四个 gate + 两个随机抽取 + `-0.125`）**已证明**；
"某个具体客户端 manager 的 `m_fireSystem` 一定非空、因而一定走到抽取"是**执行期事实 → UNKNOWN**。
候选把这个开关显式建模（`HasFireSystem`，默认 true 并在注释里声明这是运行时事实），
新增检查 `fire-refill-requires-a-live-fire-system` 证明该门一旦为假就**完全不会刷新**（另一种分叉）。

**对照**：`IgniteCell` 不写 `remainingFireTimer`（全模块写者表：该字段只被 `LateUpdate` 写），
`FreezeCell` 写 `remainingFreezeTimer = freezeLifespan`，`ElectrifyCell` 写
`remainingElectrifiedTime = electrifiedTime` 并在跃迁时写 `remainingElecTimer = 0` —— 后两者的时长
来自共享定义，两端数值一致，差异只在**起算时刻**；火焰则是每进程各抽各的。

**可证伪性**：若火焰时长来自 `goopDefinition` 或被传输，则撤回；候选用
`fire-refill-draws-two-ranges-and-subtracts-0.125` 与 `fire-duration-is-a-local-random-draw-current`
分别钉住"两个抽取 + 减 0.125"和"两端取值不同"。

## 4. 主张三：行变换的双重捕获 —— **证明（含 Harmony 装配层与原生可达性）**

**装配层（真实 patch 调用点，`src/EtgMultiplayerGoop.cs`）**：

- `:531` `transformCircles = { "IgniteGoopCircle", "FreezeGoopCircle", "ElectrifyGoopCircle" }`，
  `:532` `transformLines = { "IgniteGoopLine", "FreezeGoopLine", "ElectrifyGoopLine" }`；
- `:534-541` 对圆：`AccessTools.Method(typeof(DeadlyDeadlyGoopManager), name, new[]{ typeof(Vector2), typeof(float) })`
  → `harmony.Patch(method, postfix: new HarmonyMethod(GetType().GetMethod("GoopTransformPostfix")))`；
- `:542-549` 对行：`new[]{ typeof(Vector2), typeof(Vector2), typeof(float) }` → `GoopTransformLinePostfix`；
- 产品自己的注释（`:529-530`）写的是"只 patch 单数入口，复数 helper 不 patch，所以一次原生改动只记录一次"
  ——它防住了 `*Goops*`（复数），**但没防住单数行入口内部调用单数圆入口**。

**原生调用层（只读 IL 的调用图）**：

| 入口 | 签名 | 原生调用者（全模块） |
|---|---|---|
| `IgniteGoopCircle` | `(Vector2, Single)` | `IgniteGoopLine`、`IgniteGoopsCircle`、`ProcessProjectile`、`TorchController::OnEnterTrigger` |
| `IgniteGoopLine` | `(Vector2, Vector2, Single)` | `IgniteGoopsLine` ← **`BasicBeamController::HandleIgnitionAndFreezing`** |
| `FreezeGoopCircle` | `(Vector2, Single)` | `FreezeGoopLine`、`FreezeGoopsCircle`、`ProcessProjectile`、`GoopModifier::SpawnCollisionGoop`、`GoopModifier::Update` |
| `FreezeGoopLine` | `(Vector2, Vector2, Single)` | `FreezeGoopsLine` ← 同上 |
| `ElectrifyGoopCircle` | `(Vector2, Single)` | `ElectrifyGoopLine` |
| `ElectrifyGoopLine` | `(Vector2, Vector2, Single)` | `ElectrifyGoopsLine` ← 同上 |

**`IgniteGoopLine` 的真实循环**（IL）：`offset = 0; while (offset < Distance(p1,p2) + radius) {
IgniteGoopCircle(p1 + (p2-p1).normalized * offset, radius); offset += radius; }`（`IL_000E-003D`），
`FreezeGoopLine`/`ElectrifyGoopLine` 同形。

**因此可达且真实**：光束武器（`BasicBeamController::HandleIgnitionAndFreezing`）触发一次
"行"变换 → 原生跑 N 次**已被 patch 的**圆入口 + 1 次已被 patch 的行入口
→ 主机记录 **N 条圆 op + 1 条行 op**（N ≈ `ceil(distance/radius)+1`）。
接收端 `ApplyGoopOp`（`src/EtgMultiplayerGoop.cs:1173-1181`）执行行 op 时**又**跑 N 次圆入口，
再叠加那 N 条圆 op ⇒ 约 **2N+1** 次原生入口调用（`applyingNetworkGoop` 抑制的是**再发布**，不是原生执行）。

**撤回条件**：若 `IgniteGoopLine` 不调用圆入口、或行入口在原生侧不可达、或产品只 patch 圆入口，
本主张即撤回。候选新增的 `line-transform-records-one-op-per-inner-circle-current` 与
`line-step-count-follows-radius-current` 把"N 条圆 + 1 条行"钉成**当前事实**（修复后必须翻转）。

**副作用诚实说明**：对最终格子状态，ignite 是 `Min` 夹取、freeze/electrify 是重设时长，多半幂等；
但**原生蔓延**（`IL_06D9` 的 `IgniteCell`）不经过任何 patch，所以"主机点燃了邻居"这件事
在 op 流里**完全没有记录**（候选 C10 证明：蔓延确实点燃、op 批次数为 0）。
用户可见后果（粒子/音效/递归导电重复、op 流与修复开销放大）**本轮未证**，只作机制事实。

## 5. 三条主张的独立状态（不得合并计为"三项已验收缺口"）

| 主张 | 状态 | 边界 |
|---|---|---|
| 一 · `frameGooped` 跨进程恢复 | **证明**（IL + 产品参数 + 调用序） | "宿主帧计数实际领先"仍需真实两进程运行才升级为实测 |
| 二 · 火焰时长本地随机 | **证明**（条件 + 两个抽取 + `-0.125`） | `m_fireSystem` 是否非空 = 执行期 UNKNOWN |
| 三 · 行变换双重捕获 | **证明**（装配 + 调用图 + 可达链） | 用户可见后果未证；修复方向未定 |

## 6. 候选与 IL 的对应（模型不是镜像）

每个 stub 的注释都写出它复刻的偏移，且同一轮里用 Cecil **复核**这些形状：

- `AddGoopedPosition`：加载门 `IL_0000-000F`、哨兵 `IL_01A6-01BA`、守卫 `IL_01DD-01EB`（`ble` 继续 / `ret` 拒绝）、
  `eternal` 第二条拒绝 `IL_01EC-01F8`、**重建**语义 `IL_0208-0249`（`RemoveGoopedPosition` + 新对象 + 重盖章）。
- `LateUpdate` 火焰：四个 gate 偏移 + `x % 2` + 两个 `Random.Range` + `-0.125`；蔓延块 `IL_0678-06DE` 单独建模并计数。
- 转换入口：`IgniteCell`/`FreezeCell`/`ElectrifyCell` 的赋值与门按 `IL` 建模；行入口按真实循环调圆入口。
- `native-*` 检查：`native-addposition-shape-matches-the-model`（哨兵 + `ble`+`ret` + 盖章数）、
  `native-timer-writers-match-the-model`（四个字段的全模块写者）。

**命名口径**：所有描述"当前产品就是这样"的检查名带 `-current` 后缀，
**green 只说明"当前行为被准确描述"，不等于目标功能已完成**；修复后这些检查必须翻转（见 §7 清单）。

## 7. 运行计划（**待主审批准，本轮未执行**）

```powershell
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
# 绿（表征基线）：当前产品应 26/26 通过，且两个变异都必须被杀死
& $pwsh -NoProfile -File tests/test_goop_replay_timing.ps1 -Label i18-green
# 红（失败基线）：把当前产品当"已修复"来要求，应整体失败并保留证据
& $pwsh -NoProfile -File tests/test_goop_replay_timing.ps1 -Label i18-red -ExpectCurrentFailure
```

- runner 内部真实命令：`csc.exe -nologo -noconfig -utf8output -langversion:5 -optimize+ -out:<scratch>/<case>.exe
  -r:<scratch>/Mono.Cecil.dll -r:<WINDIR>/…/System.dll -r:<WINDIR>/…/System.Core.dll <tree>/{Protocol,Readiness,ReliableStream,GoopWire}.cs
  <scratch>/<case>.ProductMembers.cs <tree>/GoopReplayTimingTests.cs`，随后 `<case>.exe ..\EtG_Data\Managed\Assembly-CSharp.dll`。
- 主审应检查：`result.json` 的 `cases[].matched`、`fixtureChecks`（26 条 PASS 行）、
  `inputs` 与 `inputFence.stable=true`、`scratch.removed=true` 且 `residue=false`、
  `cases[].compile/run.pid` 与 `exitCode` 齐全、两个 `mut-*` 的 `runExit != 0`。
- 预期失败基线（`-ExpectCurrentFailure`）：`current` 的 `runExit != 0`，且 `-current` 后缀的检查出现在 FAIL 行里。

## 8. 仍未明确（本轮不下结论）

1. 宿主帧计数在真实对局中是否**总是**领先（需要一次真实两进程运行）。
2. 双重捕获的用户可见后果（需要验证递归导电/粒子是否非幂等）。
3. `m_fireSystem` 在每个客户端 manager 上是否非空（执行期事实）。
4. 快照投递时间是否有补偿：安装段只做 `QuantizeSeconds` 解码（`GoopBaseline.cs:1294-1299`）后直接写字段，
   未见按投递时长扣减；未做全链路时间戳追踪。
5. U2（主机原生 `IgniteCell` 不发布）本轮只补到**蔓延路径**这一处证据（`IL_06D9` + C10），其余点火路径仍 UNKNOWN。
6. 电火交互、敌人攻击点火、旧管理器回收：同 I16，UNKNOWN。

## 9. 本轮边界与清理

- 只改 2 个独占文件（本文件的证据正文见下），**未编译、未运行、未生成 Temp 目录、未删除任何文件**；
  未触碰 E 的 Goop 产品与旧 runner、未动 `local/` 既有物、未 commit/push、未关 #9。
- 清理容量 **0 B / 0 文件**（无临时物可清）；`%TEMP%` 无本轮新建目录。
- 读取只用：`codegraph explore`、`git rev-parse/status`、`Get-FileHash`、Gitea 只读 API、
  `src`/`tests` 逐行读、Cecil 只读 IL 扫描、Roslyn 内存语法解析（0 诊断，无产物）。
