# #1363 最终产品独立静核

日期：2026-11-22（Asia/Shanghai）。实际报告路径：`C:\Users\admin\AppData\Local\Temp\level-rush-1363-product-review-20261122.md`。

## 最终判断

**限定接受；未发现确证产品阻断。不以已推送或 PR 已开放作为接受依据。本独核不阻断 PR #1364 按现有流程合入。**

接受对象为 Faraday 工作树 `C:\Users\admin\AppData\Local\Temp\etgm-rush-ordinary-flow-1363` 的最终提交 `8fdb8c341ddd3f3ea24dc813476734b1c730a5d9`，基线 `6c814c9e`。已核其工作树干净；实际最终 diff 只有四个产品文件与四个测试/交接文件。另已实读集成提交 `5f518fd6`，对下面四个产品文件做 Git diff 无差异，产品判断亦适用于该集成变更。不将其它集成提交、版号更新或整棵 main 自动纳入本报告接受范围。

产品写集：

- `src/BossRushRoutes.cs`
- `src/EtgMultiplayerBossRushFloors.cs`
- `src/EtgMultiplayerFloors.cs`
- `src/EtgMultiplayerCheckpointTransfer.cs`

本次独核只读上述最终差异、必要调用方、真实 `decompiled/GameManager.cs`、Clone/原型入口及实际程序集 IL；没有编辑产品、测试、票面、PR 或仓库文档，没有执行测试、编译、游戏或安装 Harmony。PowerShell 7、`login:false`；先尝试 CodeGraph query，工作树未初始化，未建立/更新索引，改用源码与 IL 直接核对。职责是产品反驳，不重复全套 fixture 审查、不追加验收项。

## 根因与最终改动

旧描述符的 `bossRushMode=0` 同时承载普通 loader 和 NORMAL/SHORTCUT；普通 loader 若由仍处 BOSSRUSH/SUPERBOSSRUSH 的原生入口调用，客机跟随时会丢掉主机模式。反过来把所有非零模式都按专用 Rush loader 加载，则会把普通 Next/custom 改写为另一条原生路线。

最终产品复用描述符 byte27，将“原生模式”和“本次 loader 路径”区分：0 保普通 NORMAL/SHORTCUT，2/3 保专用 Rush/Super，4/5 表示普通 loader + 原生 BOSSRUSH/SUPERBOSSRUSH。没有增加包布局或全场视觉/FSM 路径，也没有把主机原生模式归一 NORMAL。

## 逐链核对

| 分支 | 最终源码与原版依据 | 独核结果 |
| --- | --- | --- |
| 普通 Next/custom 的主机生产者 | `Floors:527` DescribeNativeDestination 按实际 native cursor、InjectedLevelName、主线/custom 定义生成目的地；:563 写 4/5。`Mod:2425` LoadNextLevelHook → :8742 OnBeforeLoadNextLevel → Describe/BeginHostFloor；custom 入口为 `Floors:497`。原版 GameManager:1943 普通 Next 不因 Rush 模式自动换成 InstantLoadBossRushFloor | 主机仍走原请求入口；只补捕获实际模式，不改主机普通加载行为。 |
| 原型真实触发 | 原版 `TeleporterPrototypeItem.cs:97` 非 Forge/Hell 的 next-floor 分支在 :103 调 DelayedLoadNextLevel；秘密层分支 :168/:174 调 DelayedLoadCustomLevel。实际 Assembly-CSharp IL：DoEffect `IL_00a7` 是普通 DelayedLoadNextLevel；`IL_032a`/`IL_036c` 是 custom；没有把此入口改为 DelayedLoadBossrushFloor | 普通 loader 在 Rush 模式下不是凭空假设；保留原生生产者真实调用。概率、资源和实机触发未执行，不以静态可达性冒充完整道具实测。 |
| 4/5 客机跟随 | `BossRushFloors:81` adapter：:88/:89 恢复原生 BOSSRUSH/SUPERBOSSRUSH，:91/:92 恢复 Shortcut 状态，:93 为 4/5 安装主机 cursor，:94 仍调 LoadCustomLevel。`Floors:1669` 等原准备门之后，:1726 才调用 adapter | 已分开 loader 与 GameMode；普通 custom 定义不会被强制替换成 Rush flow；custom/Past 不再只保客机旧 cursor。 |
| 0 普通/Shortcut | `BossRushRoutes:27` 普通 loader 集合扩大为 0/4/5，但 `BossRushFloors:66` 保原 0 模式比较；adapter 对 0 不新增内部 cursor setter；`Floors:296` ValidShortcutRoute 仍只允许 0 带 Shortcut | 旧普通、Shortcut、first-shortcut 规则保留；4/5 不继承 Shortcut。教程的 index=0 判据仍在，不新增政策。 |
| 2/3 专用 Rush/Super | `BossRushFloors:17` BossRushFlowPrefix 按真 flow/prefab/scene 写 2/3；:98/:106 adapter 仍调用 LoadCustomFlowForDebug。`BossRushRoutes:39` 原 TryResolve 的主线/八层 Super 表不变。原版 GameManager:1838 InstantLoadBossRushFloor 逐条使用同名 flow/prefab/scene；实际 IL 再核这些调用与字符串 | 专用路线不被 4/5 的普通分支吞掉；仍保精确 flow、forceUseIfAvailable、mode 与 cursor 比较。 |
| 资源与 descriptor 入口 | `BossRushRoutes:22/:32` 认可 4/5 并保普通 cursor 范围；`BossRushFloors:42` 对普通主线要求 index=i+1、教程=0，其他 custom 保主机 cursor；`Floors:828` 写 byte27、:855 读，:868 入口仍校验目的地/Past/Shortcut | 新模式进入既有接收验证链，无包布局变化，不靠跳过入口验证修复。 |
| native ready | `BossRushFloors:69` 对 4/5 精确比较实际原生2/3；`Floors:998` 非 Past 仍要求 cursor 相等，普通 Past 保既有 cursor 例外；:1020 NativeFloorReady 仍要求 native scene、生成结束、有效房间、非 falling 与输入就绪。:1511 主机清 loading、:1533 客机等 native ready；:1584 仍过显式恢复/布局门才发 ready；:1745 主机接 ready 仍核身份、epoch/generation、layout、主机本地 ready | 不伪造 ready，不以收到 descriptor/相同 scene/仅 GameMode 相同替代完整既有就绪门。这里核的是源码门控，非真实生成/ready 往返实测。 |
| checkpoint barrier 完成/失败 | `CheckpointTransfer:437` CompleteCheckpointBarrier 不变捕获/取消路径；:449 保 cloneSlot 清理，:455 撤 barrier，:457 开 bypass；改 :460 仅 2/3 走专用 adapter，0/4/5 按 barrier.next 走原 LoadNextLevel 或原 LoadCustomLevel；:465 finally 撤 bypass | 普通 Next 的语义不再被非零模式错误改成 custom。成功、未捕获、捕获失败均复用既有原生入口；异常不遗留 bypass。 |
| Injected Next/flow | 原版 GameManager:1945 在普通 Next 先消费 InjectedLevelName 并 :1948 清空；实际 IL `IL_0017` 调 custom、`IL_0022` 清注入名；:2168 async routine 使用 InjectedFlowPath 后清空。checkpoint 完成对普通路线保原 Next；`HostCheckpointState:314` 捕获 injectedFlow，`HostContinuation:455` 恢复 | 未将普通 checkpoint Next 改写为 adapter，保注入目的地的原生消费/清除。普通描述符没有新增任意 flow 字段，也不宣称已同步所有可能 debug 注入的视觉/资源。 |
| checkpoint 保存/恢复 | `HostCheckpointState:403` 共享新 ValidDestination；:423/:424 写 cursor/mode，:495/:496 读；:312 另捕获真实 native GameMode。`HostContinuation:449` 恢复 native context，:520/:523 主机安装 cursor 并用 adapter；:595/:599 接收端精确比较 mode/cursor，:637 客机 native load 前恢复 context；:541 仍等 native ready 与后续真实布局判据 | 4/5 能沿原持久化与续局加载链传递；不需要改 checkpoint 布局或弱化同 scene 错 mode/cursor 的比较。 |
| Clone | `Clone:55` 原 transpiler 改写原生 setter/两种 delayed loader；:83 CloneDelayedNextLevel 对 Super 沿已有 :88 专用分派，普通分支 :93 用实际普通目的地起 checkpoint；:98 专用 Clone 保 2/3。原版 PlayerController:3922 setter、:3923 BOSSRUSH 分派；真实 `<HandleCloneEffect>c__Iterator6.MoveNext` IL_014d setter、IL_016c Rush delayed、IL_0180 普通 delayed | #1363 未改 Clone 原生路线。普通 Rush 原型路线不是 Clone 全路线的替代；既有 Super 适配保留。仍由主机定路线，客机 Clone 不独立加载；不新增强行过关逻辑。 |
| Past/Ark | `Floors:289` 将合法 Ark reset 的 ordinary 条件由0扩为0/4/5；`Floors:1005` 普通 Past 的最终 cursor 例外对应扩大；其余 pastMode/reset 组合判据保留；`CheckpointTransfer:233` 正常 Past 入口原不发 checkpoint 的规则未改变 | 普通 loader + Rush 模式不因 mode 非零被拒合法 Past/Ark；不放开2/3专用flow继承普通 reset，也不改 Past 剧情或个人进度裁定。 |

上述 IL 是用 Mono.Cecil 只读实际 `EtG_Data/Managed/Assembly-CSharp.dll`，未加载或执行游戏代码；未尝试 Harmony 联装。原生依据来自当前安装程序集与相邻反编译源码，产品判断不依赖 fixture 自己描述的路线。

## 独立执行证据与本报告职责

已只读 `C:\Users\admin\AppData\Local\Temp\etgm1363-rush-r1`：

- result.json 为 `PASS_OFFLINE_ONLY`、nativeUnityExecution=false，sourceDirectory 为集成主候选 `etgm-level-flow-audit-20261121\src`；Baseline compileExit=0/testExit=0。
- Baseline-run.log 为 `BOSSRUSH-FLOORS checks=300 failures=0 nativeUnityExecution=false`。
- 已逐项读29个负控 run.log，均 compileExit=0、testExit=1，恰有一条完整 `FAIL: <expectedFailure>` 精确匹配，包括 OrdinaryDescribe/Mode/Cursor/Ready、InjectedNext、checkpoint mode/cursor、RestoreMode、HostResumeLoader、CloneOrdinary 等。未把编译错误算业务命中。
- result cleanup 为 `SCRATCH_REMOVED_LOGS_RETAINED`。本独核只读取保留日志，未清理或恢复 scratch。

主代理最新确认完整551源编译0错误/100警告、compat30/0、协议9项以及 fixture 独核接受已完成。这些属于主代理/执行者证据，不声称由本产品独核执行或重新完整审阅。其结果不把本报告升级为原生游戏验收；本产品结论依据最终四文件差异和具体原生链，而非检查数量。

## 接受边界与阻断

- **确证阻断：无。** 不追加新的功能验收条件，不因尚未进行游戏实机而将本票产品静核挂起，也不因 PR #1364 已开放/已推而默认接受。
- 接受范围：普通 loader 下 Rush/Super 模式保留、现有0与2/3路线不混淆、descriptor/资源/ready规则相接、checkpoint 原 Next/custom 分派及保存恢复、既有 Clone/Past/Shortcut 边界。
- 本报告不证明实际 Unity 异步生成、真实资源与布局一致、输入/剧情/像素、网络丢包/时序、Steam 多端、所有任意 flow 注入、全流程或实机；这些是证据层级限制，不是本次发现的未知产品失败。
- 该 worker 未改协议/Mod/持久化版本号；主代理负责 compat334 的集成与既有发布流程。本报告没有擅自修改版号，也没有把版号或 PR 行政状态当功能验证。
- 未使用 WINDOW，无时序采样/配对结论。没有修改产品、测试或执行游戏；只用 apply_patch 写本 TEMP 报告。

最终交接：**#1363 / 8fdb8c34 产品独核限定接受，无新增产品阻断；同四文件内容的 5f518fd6 适用。PR #1364 仍未合入，是否合入由主代理按现有流程办理。**
