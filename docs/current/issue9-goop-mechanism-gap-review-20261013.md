# #9 Goop 机制缺口只读核对（DSH / I16，2026-10-13）

**性质**：只读核对 + 一条新增证据文档。**未改任何 src/tests/既有 doc/ledger，未运行测试，未生成 Temp，未删除任何文件。**
**不关闭 #9，不重做已实现入口，不给 E 的 WIP 重贴旧验收。**

- 基线：`HEAD = c8ca976117db6826c5468088f832014848a57fdb`（`git rev-parse HEAD`）。
- 方法：先 CodeGraph（`codegraph explore goop` → 26 符号；两个主文件因未提交改动被索引标记为 drifted，
  故全部结论改由**直接逐行读盘**得出），再按 capture→wire→apply/native restore→状态与恢复逐条落到 `路径:行`，
  最后核对现有测试**实际断言名**。**未执行任何 IL/Unity/native 方法体，未反编译，未启动游戏。**

## 1. 本轮读到的身份与并发漂移（工作区快照，非 HEAD 内容）

| 文件 | 字节 | 行 | git | SHA256 |
|---|---|---|---|---|
| `src/EtgMultiplayerGoop.cs` | 114,796 | 1924 | `M`（E 的 WIP） | `A22A1DB3B4B1AD9796042FF3DAC3A6D52076EAFC181797B44E9B8AEB4DA6C10B` |
| `src/EtgMultiplayerGoopBaseline.cs` | 108,721 | 1848 | `M`（E 的 WIP） | `5E97F7F36AE55448A62DE79DFCA62F77E1BAACC71830F4A03927413667426058` |
| `src/EtgMultiplayerGoopWire.cs` | 48,470 | 1054 | `M`（E 的 WIP） | `DA9EC7D6BD5E6F4A522DE12187D414861EEB239AA57EBC888464C6E1DC60A7FA` |
| `src/EtgMultiplayerGoopNativeAdapter.cs` | 41,122 | 710 | `clean`（=HEAD） | `FD2B674461C495E6B65A8FFC67025A6B2D5826EC0416D6BBBAEF657C3C4EEB03` |
| `tests/GoopOperationTests.cs` | 12,313 | 196 | `M`（E 的 WIP） | `1D28F1B51CFD083BCEB5652C9B86906208AB2CB7C67C3EE4D82807A621B35797` |
| `tests/GoopSourceCauseTests.cs` | 42,034 | 696 | `??` | `5EA4355E5F7DE305BEB6D96EADB995C4E11AE072F4020E91E36655993C49568E` |
| `tests/test_goop_source_cause.ps1` | 24,279 | 389 | `??` | `5EFF5254371C063FA33C60F56F010106A1571CD69DCACB8ADC934A8129651A85` |
| `tests/test_issue9_goop_suite_replay.ps1` | 11,435 | 174 | `??` | `DFDF3BD4CB1CB334A0805080B05FB19F9D219E88B2C1C352A1375A5DE5D03D47` |
| `tests/GoopEffectAuthorityTests.cs` | 8,255 | 160 | `clean` | `AA3A6D5986E510E95C0278BDB76B0F06CB5A9861A8D71F720D5AF829AA3788E4` |
| `tests/GoopDefinitionTests.cs` | 21,210 | 330 | `clean` | `7CD9F14C7314CCB75B0FA45D37C6FA46413FF72EDEE42AA06252B9924EEF1E29` |
| `tests/GoopOpFieldWidthTests.cs` | 4,684 | 87 | `clean` | `CFEF9996974CB6590FD6C8730EA024CBD08758287E9B8C4DCE2B7DEDDE062692` |
| `tests/GoopStepAuthorityTests.cs` | 13,406 | 226 | `clean` | `110D41D4B84625DADF760E9D746F6DCE597A1361BE4759B866E98656D6EB3D7E` |
| `tests/GoopStepNativeIlTests.cs` | 4,483 | 72 | `clean` | `4B67186865D5C8B7BF26557B084675A34DD173CB52C83A2F84C9549A1C0AC3E2` |
| `docs/current/issue9-dsh-goop-review-20261013.md`（E，只读引用） | 13,284 | 187 | `??` | `20937317023FF97F0F921AF320B69DA02BDFD653AE9E4F146495F3AD41B6BF5D` |

**漂移声明**：上表 4 个 `M` 与 3 个 `??` 是 E 的**未提交**工作（含 sourceCause/suppressSplashes 增量），
不是 HEAD 内容、也**尚未被主审接受**；本文件对它们的引用只作为"当前工作区事实"，
不构成对这些改动的新验收。E 自报的清理越权与 `GoopWire` 截断恢复（#9 comment 299/300）不在本轮范围。

## 2. 已实现入口核对（**不重做、不宣称缺失**）

| 机制 | 产品符号 / 位置 | 关键逻辑 | 现有测试实际覆盖 |
|---|---|---|---|
| 五个原生原语 hook | `InstallGoopHooks` `src/EtgMultiplayerGoop.cs:513-525`（`AddGoopCircle/Ring/Line/Rect`、`RemoveGoopCircle` 的 postfix） | 只 patch **单数**入口，复数 helper 不 patch，保证一次原生改动只记一次 | `tests/GoopOperationTests.cs:106` `create-transform-end product chain` |
| 六个变换入口 | 同函数 `:531-549`（`Ignite/Freeze/Electrify` × `Circle/Line`，签名 `(Vector2,float)` / `(Vector2,Vector2,float)`） | 变换不进原语，故单列；`LogBoth("...0/5 primitives, N/6 transformations")` `:550` | 同上 `:105` `create-transform-end product chain`（Op 2 = `OpIgniteCircle`） |
| 捕获 → 记录 | `GoopRecord` `:696-745`，postfix 们 `:747-820` | 定义索引、`opId`、`tick`、`recordedAt`、`lifespanSeconds`、`sourceCause`、`suppressSplashes` 落 `goopBatch`+`goopJournal` | `GoopSourceCauseTests.cs:217-246`（capture-ring/circle/shapeless 计数与真实 cause） |
| 类型/定义表 | `TickGoopDefinitions` `:502-509`、`HandleGoopDefinitions` `:422`、`GoopDefinitionIndexFor/ByIndex` | 新定义进表即广播；指纹/容量/内容身份 | `GoopDefinitionTests.cs` 10 例（`same-name` `:255`、`missing` `:282`、`capacity` `:293`、`table-migration` `:295`、`null` `:320`…） |
| wire 编解码与修订门 | `src/EtgMultiplayerGoopWire.cs`（`OpKindMax :45`、记录布局注释 `:94`、`BadRevision`） | 记录 44 字节；cause 形式字节 `:43`（`CauseFormExact/SplashBit` `:50-58`） | `GoopOpFieldWidthTests.cs:72-83`（宽度/修订门）、`tests/R4GoopContractTests.cs:853-866`（cell 往返） |
| apply / 去重 / 缺口 / 修复 / 过期哨兵 | `ApplyGoopOp` `:1043-1213`、`IsGoopOpApplied` `:1226-1252` | `MissingRemainingTicks` 是**已结算**回答；applied 窗口 + 真前缀；饱和缺口要求快照 | `GoopOperationTests.cs:106-169`（`duplicate create after end…`、`lost create repaired…`、`gap scanning bounded…`、`expired terminal advances…`、`loading defers native mutation`…） |
| 接触伤害 / 步进门禁 | `GoopEffectAllowed` `:582-592`、`GoopEffectPrefix`/`GoopProcessActorPrefix` `:594-604`、`GoopPlayerStepTranspiler` `:613-655` | 客户端只保留**自己玩家**的 victim-local 路径；安装/回放/加载期一律不跑 | `GoopEffectAuthorityTests.cs:119-153`（3 入口 × 12 模式）、`GoopStepAuthorityTests.cs`（11 例）、`GoopStepNativeIlTests.cs`（7 check，读真实 DLL） |
| 基线快照 / 原生恢复 | `GoopNativeRestore` `src/EtgMultiplayerGoopNativeAdapter.cs:293-308`、批量 `:385-444`、权威清扫 `:409-433` | 只走原生 add 入口建占用，再按值写残余状态；**不调 ignite/freeze/electrify**（`:287-290`） | `tests/R4GoopContractTests.cs`、`tests/S3GoopSenderTests.cs`、`tests/S3BaselineWitnesses.cs` |
| 楼层代次 id 空间 | `ClearGoopState` `src/EtgMultiplayerGoop.cs:1479-1540`，注释 `:1508-1524` | **op-id 空间与 applied 集刻意跨楼层存活**，避免"新楼层 id 撞上一楼层 applied 集" | 见 §4-V1（**无覆盖**） |

结论：**六个变换入口、`DoGoopEffect`/`DoTimelessGoopEffect`/`ProcessGameActor`、`GoopNativeRestore` 都已存在**，
不能因为某目录条目缺失就写成"实现缺失"。下面只列**有源绑定证据的未闭机制**与**仅缺验证项**。

## 3. 证据充分的未闭机制

### U1 实时"点燃/冰冻/电击"的**剩余计时**不随实时 op 传递，且被唯一的 aging 路径显式排除

- **机制事实（已证）**：
  - op 记录布局里没有任何状态计时字段：`src/EtgMultiplayerGoopWire.cs:94`（`opId(8) tick(4) remainingTicks(4) defIndex(2) cause(4)`）+ 形状量 `ax/ay/bx/by/cx`。
  - 接收端对变换 op 直接调原生入口、**不传时间**：`src/EtgMultiplayerGoop.cs:1173-1181`
    （`manager.IgniteGoopCircle(new Vector2(op.ax, op.ay), op.bx)` 等六条）。
  - 唯一的时间校正 `GoopAgeReplayedOp` `:1198-1213` 只做 `remainingLifespan`，并且
    `:1200` 要求 `definition.usesLifespan`、`:1201` `if (op.kind == OpRemoveCircle || op.kind > OpWire.OpRect) return;`
    —— 常量实测 `OpRect = 3`、六个变换 `OpIgniteCircle=5 / OpFreezeCircle=6 / OpElectrifyCircle=7 /
    OpIgniteLine=8 / OpFreezeLine=9 / OpElectrifyLine=10`（`src/EtgMultiplayerGoopWire.cs:30-45`），
    **六个变换 op 全部 `> OpRect`，被整条排除**；真正落值处 `GoopNativeAgeCells`
    `src/EtgMultiplayerGoopNativeAdapter.cs:525-534` 也只改 `remainingLifespan`。
  - 对照：**基线快照**确实带这些计时（`GoopWire` cell 记录 + `src/EtgMultiplayerGoopBaseline.cs:1296-1299`
    `remainingFireTimer/remainingElectrifiedTime/remainingFreezeTimer`；适配器读写在
    `src/EtgMultiplayerGoopNativeAdapter.cs:236-240 / 333-337`）。**同一份状态，快照路有、实时路没有。**
- **用户可见后果（机理清楚，未实测）**：接收端在**本地 apply 时刻**重新起算火焰/冰冻/电击计时，
  比主机晚（网络 + 分帧节流）；而客户端**自己玩家**的接触效果是本地跑的
  （`GoopEffectAllowed` `:590-591` 对 `mySlot>0` 的本地玩家返回 true），
  于是客户端可能按"主机那边已经熄灭"的火焰/电击继续吃伤害，客户端窗口的燃烧/带电时间也更长。
- **测试覆盖**：`GoopOperationTests.cs:177` `replay uses remaining lifetime instead of restarting` 只覆盖**寿命**；
  **没有任何断言覆盖状态计时**（grep `fireTimer/freezeTimer/electrifiedTime` 只出现在 cell 记录往返
  `R4GoopContractTests.cs:1089` 与 oracle 读字段，不在实时 op 路）。
- **最小可证伪实验（建议）**：复用 `tests/GoopOperationTests.cs` 的离线夹具形态——主机侧捕获一条
  `OpIgniteCircle`（t0），把主机格子的 `remainingFireTimer` 人为推进 T 秒，再在接收端 `Receive` 同一 op；
  断言接收格 `remainingFireTimer` 与主机的差值。预期：接收端 ≈ 满时长、主机 ≈ 满时长−T（证明不对称）；
  若两者相等则该结论被证伪。

### U2 主机侧**原生 per-cell 点火**（`IgniteCell`：蔓延/自燃/敌人攻击）不发布为 op，只计数

- **机制事实（已证）**：`IgniteCell(IntVector2)` 的 postfix `GoopIgniteCellPostfix`
  `src/EtgMultiplayerGoop.cs:662-668` **只自增计数器**（`goopNativeIgnitions` /
  `goopNativeIgnitionsDuringInstall`），**没有任何 `GoopRecord` 调用**；patch 处 `:572-579` 的注释也自述
  目的是"把重建格子重新起燃归因给原生规则"。设计说明在 `:657-661`："Every per-cell ignition is native
  dynamics (spread, self ignition, an enemy attack), which is why the rebuild's fidelity is measured in-frame
  instead of across them"。
- **用户可见后果（部分未证）**：主机侧由**原生规则**触发的点火不会作为 op 下发，客户端只能靠**自己的**
  原生动力学复现；两端触发条件不同源时（例如敌人攻击在客户端是代理/不跑同一路径）就会分叉。
  分叉是否会真的发生，本轮**没有证据**（见 §5-UNKNOWN），故只把"点火不发布"作为已证机制事实。
- **测试覆盖**：`GoopEffectAuthorityTests.cs:119-153` 覆盖的是**效果门禁**，不覆盖点火发布；
  **无任何测试断言 `IgniteCell` 之后是否产生 op**。
- **最小可证伪实验（建议）**：在离线夹具里走 patch 后的原生 `IgniteCell` 路径（现有 `GoopSourceCauseTests`
  已有真实 IL 只读检查模式），断言"未记录任何 op 且计数器 +1"；若产生了 op，则本结论被证伪。

### U3 客户端**本地原生动力学仍会改 goop**，只有"下一次快照清扫 + 帧内 aging"这一条**事后**纠正

- **机制事实（已证，含源码内实测数字）**：非主机发布被抑制但**本地改动照常发生**，
  `GoopPublishAllowed` `src/EtgMultiplayerGoop.cs:677-694` 注释明写：
  "that mutation still happened locally and nothing on this end will ever remove it except the next
  snapshot's sweep (measured: `ex25452` cells swept as extras on all three clients). `:glc` is the number
  that decides whether the clients have to stop mutating goop at all."；计数器 `goopLocalAuthorRejects`
  `:79 / :690`（报告里 `:glc` `:1599`）。
  适配器侧同源记录 `src/EtgMultiplayerGoopNativeAdapter.cs:492-499`：
  "measured as the receiver sweeping ~25k cells as 'extras' on the next snapshot (`na=…:blk54870:ex25452`,
  all three clients alike) **and as the four windows showing visibly different amounts of green**"；
  清扫与计数在 `:409-433`（`goopNativeBlockExtras` `:96 / :430`，报告 `:ex` `:706`）。
  事后纠正的界：`GoopNativeAgeCells` 只碰**本帧**创建的格子（`:523` `frameGooped == Time.frameCount`）。
- **未闭之处（诚实边界）**：已有的是**纠正**，不是**预防**；`glc` 是否真的需要把客户端改 goop 的行为
  整个停掉，源码注释自己把它写成待决问题。清扫的收敛界**无回归覆盖**（见 §4-V2）。
- **最小可证伪实验（建议）**：夹具里让客户端在**没有**网络 op 的情况下走一次原生 add，
  断言：①`goopLocalAuthorRejects` +1 且**不发布**；②该格子在**下一次权威快照**前一直存在；
  ③权威快照到达后被计入 `goopNativeBlockExtras` 并移除。三条任一不成立即证伪。

### U4 恢复路把**宿主进程帧号**写进本地 `frameGooped` 字段

- **机制事实（已证）**：快照写盘 `wire.frameGooped = cell.frameGooped`
  `src/EtgMultiplayerGoopNativeAdapter.cs:275` → 回灌 `record.frameGooped = wire.frameGooped`
  `src/EtgMultiplayerGoopBaseline.cs:1301` → 落字段 `goopLens.frameGooped.SetValue(data,(int)record.frameGooped)`
  `src/EtgMultiplayerGoopNativeAdapter.cs:343`。**对照**：作为**实参**的 `sourceFrameCount` 是刻意不跨进程的
  ——`src/EtgMultiplayerGoopWire.cs:60` 写明"frames are process-local, so a replay must let…"，
  实时路传哨兵 `SourceFrameCountCurrent = -1`（`src/EtgMultiplayerGoop.cs:1162 / 1165`）。
  字段的**唯一读者**是模组自己的 aging：`src/EtgMultiplayerGoopNativeAdapter.cs:514 / 523`
  （`int frame = Time.frameCount;` 与 `frameGooped == frame` 比较）；
  现有 IL 证据 `tests/GoopSourceCauseTests.cs:548` 亦记"`lastSourceID/frameGooped` are consumed nowhere but
  `AddGoopedPosition`"（即原生侧只写不读）。
- **用户可见后果（可证伪假设）**：若宿主的帧号恰好等于客户端**当前**帧号，同一帧内一条覆盖该格的
  实时 op 会让 `GoopNativeAgeCells` 把**恢复来的**格子当"本帧新建"并减去 `ageSeconds`
  （`:531-534`），使该格寿命短于主机 → 绿地在客户端提前消失。
- **测试覆盖**：`tests/R4GoopContractTests.cs:853 / 866 / 1026 / 1089` 只做**值往返相等**，
  不覆盖"本地帧号语义"或碰撞；**无碰撞测试**。
- **最小可证伪实验（建议）**：夹具里令本地 `Time.frameCount == N`，恢复一条 `frameGooped == N` 的格子，
  再跑一次覆盖它的实时创建 op，断言 `remainingLifespan` 是否被减；被减即碰撞后果成立，
  未被减则该假设被证伪（此时该字段只是"语义脏但无用户可见后果"）。

## 4. 仅缺验证（已实现 / 已设计，但**没有回归或实测**）

- **V1 楼层换代 id 空间碰撞**：`src/EtgMultiplayerGoop.cs:1508-1524` 的注释**自己写明**
  "This run's boss floor (`20260921-001147-758`) does *not* prove the collision fired: `applied` was still 1
  when the floor started" —— 设计（id 空间跨楼层存活）已在，**碰撞场景从未被观测**。
  最小实验：夹具把 applied 集塞入上一楼层 id 后走楼层重置路径，断言新楼层 id 不被误判为重复。
- **V2 权威清扫的收敛界**：`goopNativeBlockExtras`/`goopLocalAuthorRejects` 只有计数器与日志（`:ex`/`:glc`），
  **没有断言上界或收敛时间**的回归；U3 的 25k/4 窗口是运行观测，不是测试。
- **V3 `ClearGoopNativeCells` 死代码**：`src/EtgMultiplayerGoopNativeAdapter.cs:471-488` 有定义、
  **全仓 0 调用点**（grep 仅命中定义）。真正清空管理器的是权威批量的 extras 清扫（`:409-433`）。
  **这不算产品缺口**，只是维护项；列出来是为了防止后来者误以为"清空路径缺失"。

## 5. UNKNOWN（本轮无证据，不下结论）

- **电火交互**（电击与燃烧互相影响、导电扩散）在两端是否同源：本轮只看到 `Electrify*` 六个变换 op 与
  cell 标志 `GoopCellFlags.Electrified`（`src/EtgMultiplayerGoopWire.cs:1001`），**没有**看到跨端规则一致性证据。
- **敌人攻击驱动的点火**在客户端是否走同一触发路径（敌人是否代理）：未追，UNKNOWN。
- **房间/世界回收**：楼层重置块 `src/EtgMultiplayerGoop.cs:1479-1540` 清的是 batch/journal/dedup/定义表，
  **不清原生格子**；格子回收靠新楼层的新管理器与权威清扫。旧管理器是否可能被重新基线化，未追，UNKNOWN。

## 6. 本轮边界与清理

- 只新增本文件；**未运行任何测试**（不产生 `local/` 结果、不产生 Temp 根）、**未删除任何文件**、
  未改产品/测试/既有文档/ledger、未 commit/push、未执行 IL 或游戏。
- 读取只用到：`codegraph explore`（只读）、`git status/rev-parse`（只读）、`Get-FileHash`（只读）、
  Gitea 只读 API（`issues/9` 与 `issues/9/comments`）、`src`/`tests` 逐行读。
- 未复制整个审计库；本文件只保留结论、源绑定与最小实验建议。

## 7. 建议的下一步（按可证伪性排序，**不要求主审接受任何结论**）

1. U1 的离线红/绿（现状应为"接收端计时更长"；若修，需要 op 记录新增残余计时字段并动修订号）。
2. U4 的碰撞夹具（成本最低、结论二元）。
3. U2 的"点火不发布"断言（确认机制事实，附带决定是否要补 op）。
4. V1/V2 的回归（把已有计数器变成有界断言）。
5. U3 的 `glc` 决策：要么把客户端改 goop 变成预防，要么把"事后清扫"写成明确合同并给上界。
