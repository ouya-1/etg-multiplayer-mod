# #1358 独立产品 / 测试静核

## 结论与范围

- 结论：**产品与夹具设计有限静态接受；未发现 S1/S2 的合入阻断。** 下述按下态文案残差不影响客机早拦截、费用消除或原有确认/取消。
- 本核验不跑测试、不编译、不启动游戏、不调用 Harmony.Patch；仅阅读源码、Git 差异、CodeGraph 和 Mono.Cecil 程序集元数据，并作语法解析。没有离线/实机 PASS。
- 仅写本 TEMP 报告；未编辑任一仓库的产品、测试、文档或 Issue，未提交、部署、清理产物。Issue 更新与执行证据由主代理完成。
- 原树：`C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod`。
- Curie 隔离树：`C:/Users/admin/AppData/Local/Temp/etgm-level-result-restart-1358`。
- 启动时原树、隔离树 HEAD、本地 origin/main 和只读远端 main 查询均为 `ecca6475`。核验过程中 Curie 于报告收尾前提交四文件为 `b2cc7fd9`；最终核实隔离树干净，该提交父节点为 `ecca6475`、仅含这四文件。最后读取测试变更为 2026-11-21 22:54–22:55 +08:00；提交后产品 diff/文件修改时刻仍与已读候选相符，后续修改不在本结论内。
- 本文的“候选”文件行号相对上述隔离树；“原树”行号相对原树。基线为 compat332 / wire255，关联 #1358 的 S1/S2，R1 保持实机未验；未用 WINDOW。

## 启动与取证

- PowerShell 7.6.5，全部 shell 调用 `shell=pwsh, login=false`；启动核实 cwd、Git 根、两树 HEAD 和本地已有差异，未触碰他人改动。
- 已读仓库 AGENTS、NEXT_GOAL、PROJECT_STATUS、隔离树 AGENTS；游戏目录及更上层已检查的 AGENTS 不存在，src/tests/decompiled 未发现更深规则。没有伪称读取缺失的父规则。
- 先用原树 CodeGraph query/node 查原生结果页、暂停菜单、费用计算、协程和相邻死亡摘要；不重建/同步 `.codegraph`。个别索引符号定位陈旧，当前文件正文及实际程序集元数据为裁决依据。
- Gitea 只读取得 #1358 全正文、全部评论（0 条）、最新提交、开放 Issue 列表（41 条，单页读完）与里程碑。#1358 无里程碑，当前 0/3。当前摘要相对 origin/main 无差异。为保持只读，没有 fetch 改写 refs，另用 `git ls-remote` 核实远端 main。
- 实际原生参考为游戏 `EtG_Data/Managed/Assembly-CSharp.dll`；以 `Mono.Cecil.AssemblyDefinition.ReadAssembly` 阅读定义和 IL，没有加载/执行游戏类型。Harmony 元数据来自游戏 `BepInEx/core/0Harmony.dll`。

## Harmony 目标：名字、字段与 overload

以下定义在实际 Assembly-CSharp 元数据中均存在，所列名称在各自类型内没有同名 overload 歧义：

| 类型 | 实际签名 / 字段 | 候选挂钩位置 |
| --- | --- | --- |
| AmmonomiconDeathPageController | private void DoQuickRestart(dfControl, dfMouseEventArgs) | `src/EtgMultiplayerResultRestart.cs:12` |
| AmmonomiconDeathPageController | private void InitializeLeftPage() | `src/EtgMultiplayerResultRestart.cs:14` |
| AmmonomiconDeathPageController | dfButton quickRestartButton，实际为 public 字段 | `src/EtgMultiplayerResultRestart.cs:31` 的 `___quickRestartButton` 注入名字正确 |
| PauseMenuController | private void OnVisibilityChanged(dfControl, bool value) | `src/EtgMultiplayerResultRestart.cs:16`，postfix 参数 `value` 与原生一致 |
| PauseMenuController | private void DoQuickRestart(dfControl, dfMouseEventArgs)，public dfButton QuickRestartButton | `src/EtgMultiplayerMenu.cs:158`、`:231` |
| 两个菜单控制器 | private IEnumerator HandleQuickRestart() | `src/EtgMultiplayerResultRestart.cs:18` |
| AmmonomiconDeathPageController | public static QuickRestartOptions GetNumMetasToQuickRestart() | `src/EtgMultiplayerResultRestart.cs:56` |
| GameManager | void DelayedQuickRestart(float, QuickRestartOptions)、void QuickRestart(QuickRestartOptions)，options 有默认值 | 原有 lifecycle 两个 prefix 保留 |

- 实际游戏两迭代器分别为 `AmmonomiconDeathPageController/<HandleQuickRestart>c__Iterator1.MoveNext()` 与 `PauseMenuController/<HandleQuickRestart>c__Iterator0.MoveNext()`。工厂均含对应构造器 `newobj`，不是仅 patch 空的协程工厂。
- 每个实际 MoveNext 内恰有一条静态 `GetNumMetasToQuickRestart()` 调用（结果页 IL_020e，暂停页 IL_00ce）；返回类型和替换方法一致。现有 transpiler 能命中真正的费用计算调用位置。
- 实际 Harmony 存在 `AccessTools.EnumeratorMoveNext(MethodBase)`；其 IL 从工厂构造器解析迭代器类型后取 MoveNext，匹配这两个原生工厂结构。尚未执行安装，不能据此宣称运行时 patch 已通过。
- `new CodeInstruction(instruction)` 的实际复制构造器保留 opcode、operand、labels 与 exception blocks；替换 operand 不丢失跳转/异常块信息。未新增自证断言或备用路径。
- 菜单安装器确实调用新安装器：候选 `src/EtgMultiplayerMenu.cs:160`。正常编译入口按 src 下全部 `.cs` 枚举，新增文件没有漏出编译清单的静态问题；完整编译未执行。

## 产品路径核验

1. **客机在原生副作用之前拒绝。** 候选 `src/EtgMultiplayerResultRestart.cs:23` 在 sessionStarted、非 coordinatedRestart 的客机返回 false；挂在 DoQuickRestart 的 prefix。原树 `decompiled/AmmonomiconDeathPageController.cs:638` 先删除中途存档，再启动 HandleQuickRestart；新 prefix 在二者之前。原树 `:719` 音效、`:720` 清缓存、`:723` 释放纹理、`:726` 关书、`:737` 页渲染器清理、`:753` 费用选择、`:767` 隐藏 UI、`:769` 淡出均不进入。
2. **点击、Space、手柄确认共用同一入口。** 原树结果页 `:282` Click 绑定 DoQuickRestart；`:583` Space / 非键鼠 WasSelectPressed 也调用 DoQuickRestart，没有绕开 prefix 的独立重开路径。Update 仍可按原生逻辑调整焦点，这不等于关书/扣费。
3. **主机普通确认与取消保留。** 候选暂停 prefix `src/EtgMultiplayerMenu.cs:231` 仅委托准备文案与权限，主机返回 true。原树 `decompiled/PauseMenuController.cs:201` 普通确认未改；取消在 `:239` 恢复菜单、`:240` Focus，无广播和重开。接受后仍走原生 HUD/角色处理并进入 DelayedQuickRestart。原生结果页本来没有普通 AreYouSure；本补丁保持该行为，不把新增确认当验收条件。
4. **主机返回集结前厅，不扣未兑现模式费用。** 候选 `src/EtgMultiplayerResultRestart.cs:46` 只在 sessionStarted 且非协调接力返回完整 default(QuickRestartOptions)，不是只把 NumMetas 清零却残留模式。两个 MoveNext 的 NumMetas > 0 分支因此均跳过；原树 `decompiled/GameUIRoot.cs:3010` / `:3011` 的实际费用清零、扣减回调不会注册/执行。BossRush、随机枪、挑战以及 Eevee/Gunslinger 费用均出自同一个替换调用。
5. **现有团队回厅与 relay 未改。** 原树 `src/EtgMultiplayerLifecycle.cs:358` / `src/EtgMultiplayerRestart.cs:38` 继续由主机广播并调用 EnterFoyerRestart；`:230` 临时 TargetQuickRestartLevel=0、coordinatedRestart=true、无参 QuickRestart 后恢复参数。接收排队、重传和 InvokeNativeCoopRestart 均没有候选修改，不能据本静核冒称真实接包/网络时机已验。
6. **单机、插件缺席与协调接力保留原生。** 候选准备函数 `:26` 放行，options 包装 `:51` 调回未 patch 的原生 GetNumMetasToQuickRestart；不存在递归或全局覆盖费率。coordinatedRestart=true 时不会抹掉传入/计算出的模式选项。
7. **标签不会显露 SUPER 按钮或劫持离会。** 新函数只写 QuickRestartButton.Text，无 Enable/IsVisible/Focus/Click 改写。原树结果页 `:285` 的 SUPERBOSSRUSH 隐藏、DoQuickRestart `:640` 的模式限制，以及暂停菜单 `decompiled/PauseMenuController.cs:62` 的禁用/导航均保留。mainMenuButton、DoMainMenu / Escape 和现有 PauseRoomExitPrefix 完全没有被本补丁修改。静态确认不等于离会实机回归通过。

### 非阻断的实际文案残差

- **键鼠主机按下结果页按钮时，关闭动画期间会短暂回到原生“快速重开”文案。** 候选 `src/EtgMultiplayerResultRestart.cs:27` 先写“返回集结前厅”，随后未改的原树 `decompiled/AmmonomiconDeathPageController.cs:715` / `:717` 写入 space_bar_down + `#DEATH_QUICKRESTART`。反例为主机、sessionStarted=true、非协调、键鼠，点击或 Space，原生首个 MoveNext 即覆写，随后开始关书。
- 此处不改变实际动作、不显露隐藏控件、不影响客机拒绝；当前初始化/点击前文案正确，未将整个关书动画期间文案一致性追加为 S1/S2 门槛。若后续处理按下态，只处理这一原生文案赋值，不需要额外权限 guard、强制可见或替换整段协程。

## 测试夹具真实性与限制

- 候选 `tests/test_DelayedQuickRestart.ps1:71` 起通过 Roslyn AST 从实际产品文件与指定 DecompiledDirectory 逐成员提取；`:83` 核实真实菜单安装器确实调用新安装器，`:98` 提取完整新 hooks/options/transpiler，`:150` 安装真实提取的 hooks，不是手写权限/费用桩冒充实现。
- `:159` 的提取清单是九个原生方法：GameManager DelayedQuickRestart / DelayedQuickRestart_CR；Pause DoQuickRestart / HandleQuickRestart；结果页 Update / DoQuickRestart / HandleQuickRestart / GetNumMetasToQuickRestart；GameUIRoot CheckKeepModifiersQuickRestart。两个真实 IEnumerator 会编译成夹具自己的状态机，实际 Harmony 将 patch 这些 MoveNext；不是用假协程重新实现要验的费用分支。
- 候选 `tests/DelayedQuickRestartTests.cs:89` / `:102` 的客机 click / Space / 手柄场景经真实提取入口与 Update；`:68` 检查关书、淡出、存档、纹理、HUD、费用等假依赖计数不动。主机暂停确认/取消、结果页原生退出、九种费用正例、单机保留/拒绝与协调场景均有实际场景断言（`:164`、`:198`、`:235`、`:364`）。
- 扣费不是 `CheckKeepModifiersQuickRestart` 假实现：提取真实原生方法及其闭包，Yes/No 触发真实提取回调，只是 stats 存储和 UI 控件为桩。支付保留模式正反例检查 NumMetas/模式、假余额与写入次数。
- 标签初始化与显示事件仍是桩：候选 `tests/DelayedQuickRestartTests.cs:543` 的 OnVisibilityChanged、`:565` 的 InitializeLeftPage。其断言仅证明 postfix 安装与标签替换，**不能**代替真实 native 初始化、glyph/字体、布局、SUPER 隐藏或导航验收。SUPER 场景 `:146` 只证明真实 DoQuickRestart 模式禁令，不证明真实初始化的隐藏动作。
- 候选 `tests/DelayedQuickRestartTests.cs:577` 的 DoMainMenu 明确抛 NotSupportedException，没有离会用例。QuickRestart 主体、网络发送、协程调度、关书/UI/纹理/音效/存档和 teardown 依赖均是桩；真实 QuickRestart 的加载/副作用、实际支付持久化、接包与双端时机仍未验。恢复退休 RetireFoyerRecovery 也是 no-op，不能改变 #1072 的历史边界。
- 脚本 `:202` / `:205` 明示 nativeUnityExecution=false、gameAssemblyLoaded=false 及 fake engine/UI/coroutine 边界，没有用统计或桩把实机结果记为成功。
- 最新负控包括移除 delayed / pause / result hook、允许 loading、各自去 options transpiler、去 label hooks 与全局压制原生 options。候选脚本 `:177` 映射明确业务断言，`:234` 要求 testExit=1、命中对应 FAIL 且无 INFRA；候选 C# `:269` 将异常归为 INFRA / exit=2，编译/挂钩异常不能当预期业务拒绝。这里只静核设计，负控一个也未执行。

## 已做检查与交付边界

- 候选新产品文件与 C# 测试文件 Roslyn 语法解析 0 错；PowerShell 脚本 AST 语法解析 0 错；`git diff --check` 未报空白错误。以上均非编译、非测试。
- 原树已有 unrelated 修改保留；未做整库暂存、fetch、push、发布或部署；没有本轮生成的运行副本需要清理。本 TEMP 报告是独立审查证据，保留供主代理读取。
- **当前进度交接：#1358 读取时票面已勾 0/3（本轮静核 +0）。** 本报告支持主代理记录 S1 的独立源码核验；S1 是否勾选及 S2 的完整编译/离线正反例/相邻回归证据，由本轮负责执行与票面的主代理综合决定，不能仅凭本报告补勾。R1 保持未验，旧失败/缺证不改写。
- 合入前若四文件继续改变，应对实际后续差异复核；本结论不覆盖 Curie 后续编辑，也不把未提交候选或静态核验自动视为产品验收。

建议主代理短结论（不超过 300 字）：

> 完成结果页重开独立产品与夹具静核，实际程序集的方法、字段和协程目标吻合。客机 click/Space/手柄在关书和扣费前拒绝；主机回厅不收未兑现模式费用，暂停确认取消及单机/协调路径保留。未发现阻断；键鼠按下态有短暂原生文案残差。仅静核，编译与测试未执行，实机未验、未用WINDOW；下一步汇总独立执行证据与实际候选差异。
