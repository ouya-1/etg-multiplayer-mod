# #1357 native-book 新测试独立静核

2026-11-21。只读静核、阅读已有执行证据，不重跑、不编译、不启动游戏、不修改仓库。唯一写入为本 TEMP 报告。未重读 #1358 产品或报告；不重复前轮产品审查。

## 结论

**有限接受已有离线交接结果和测试设计；没有发现需要阻断两行产品修复的缺陷。** 真正执行的原生源码方法 / Harmony 与行为桩分界明确，30 个胜利组合、重复调用、无书及他源锁都有断言。已有 all-suite 日志确为 **1703 项 / 0 失败**；真旧基线与 clear / pause / order 三负控均编译退出 0、指定业务失败退出 1。

**一项测试表述需收窄：`PersonalBookHandoffTests.cs:371` 的“prefix rejects local Past victory”断言有原生早退遮蔽，不能单独证明拒绝分支执行。** 该问题不否定 1703/0，也不构成已核产品的反例；见下文最小建议。不能将整套测试概括为“原生清理、完整授权和实机终局验收通过”。

## 检查点与规则

- 原树：`C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod`，只读核实仍为 `ecca6475`。
- 候选集成树：`C:/Users/admin/AppData/Local/Temp/etgm-level-flow-audit-20261121`。启动 HEAD 为 `44e21e96`；本核只读 #1357 的测试 `821331f5` 与 helper `75b84cb1`。三测试文件相对 `821331f5` 无后续差异；集成树的文档修改保留不动。
- 以下候选文件行号相对集成树。已读前 Mencius 报告 `C:/Users/admin/AppData/Local/Temp/level-flow-victory-handoff-review-20261121.md`，保留其失败/反证/实机边界，不改写旧报告。
- PowerShell 7.6.5，`shell=pwsh, login=false`；启动核实 cwd / Git 根 / HEAD / 差异，读取适用 AGENTS，src/tests 无更深 AGENTS。原树 CodeGraph 查询优先，陈旧索引以实际文件和程序集定义裁决，不重建 `.codegraph`。
- 本轮只读 #1357 票面及全部评论（0 条），读取时仍 0/3；不写 Issue、不 fetch、不提交、不部署。主代理负责最终票面及勾选；本静核不自行增加验收勾选。

## 原生方法与真实 Harmony

实际游戏 `EtG_Data/Managed/Assembly-CSharp.dll` 用 Mono.Cecil 读取元数据 / IL，没有加载执行游戏类型。核实：

| 目标 | 实际定义 / 夹具使用 |
| --- | --- |
| AmmonomiconController.OpenAmmonomicon | `void OpenAmmonomicon(bool, bool)`，候选测试 `:460` 显式指定两 bool overload |
| AmmonomiconController.OpenInternal | `void OpenInternal(bool, bool, EncounterTrackable)`，第三参数有默认值；测试 `:462` 的观察 prefix 与 isDeath/isVictory 参数相符 |
| GameManager.PauseRaw | `void PauseRaw(bool)`；测试 `:464` 观察 postfix，完整 PersonalBook partial 的安装器另挂真实 PersonalBookPauseRawPostfix |
| GameManager.DoGameOver / ClearPerLevelData | `void DoGameOver(string)` / `void ClearPerLevelData()`；前者原生源码提取，后者主体是清除两单例的旧桩，挂 PersonalPauseLevelPrefix |
| GameUIRoot.HidePauseMenu | `void HidePauseMenu()`；主体是旧 UI 桩，挂真实提取的 PersonalPauseHiddenPostfix，不是执行原生 HidePauseMenu 全文 |
| AmmonomiconController.HandleQueuedUnlocks_CR | `IEnumerator HandleQueuedUnlocks_CR(List<EncounterDatabaseEntry>)`；实际 `<HandleQueuedUnlocks_CR>c__Iterator1` 有 `$this` owner 字段，MoveNext 含 `Object.Instantiate(Object, Vector3, Quaternion)` |
| PersonalBook 反射依赖 | `m_isOpening`、`m_transitionIsQueued`、`m_ImpendingLeftPageManager`、`m_ImpendingRightPageManager` 和 ForceTerminateClosing / HandleCloseAmmonomicon 均在实际定义中存在 |

- 候选 `tests/test_personal_book_handoff.ps1:82` 编入**完整实际 PersonalBook partial**，不是复制一个假 EndPersonalBook；`:74` / `:97` 提取实际 PersonalPause 交接成员和实际 OpenClientPastVictoryPage / CoopVictoryPagePrefix / RequestVictorySettlement，`:112` 使用源码 IsClient 与 PastSceneInput。
- `:114` 原生清单共 25 个方法，从原树 decompiled AST 提取。OpenAmmonomicon、OpenInternal、PauseRaw、书的开/关/翻页/解锁 IEnumerator、InstanceManager 开/关及 PageRenderer.Disable 均为源方法；`:128` 仅去命名参数标签以适配桩签名，不替换算法。
- `PersonalBookHandoffTests.cs:455` 调实际产品 InstallPersonalBookHooks；它用真正 Harmony patch PauseRaw 和解锁状态机 MoveNext。`:460` 的 CoopVictoryPagePrefix 用 Priority.First，与实际 Lifecycle 安装口径一致。观察 hooks 只记 trace/入口状态，不代替待验分支。
- `Prepare(:44)` 通过真实提取的 Open/Turn/Close/解锁协程进入各状态。queued / confirmed 的卡片确由该原生协程调用 Instantiate，经实际产品 transpiler 追踪，不是直接把卡片加入 personalBookCards。
- **不包含整套产品 patch 组合。** 本 fixture 没装 PastSceneOutcomePrefix、Outcome 接收 / ApplyPastSceneFrame 或 GameManager 原生输入 dispatcher 的完整 patch 集。实际 Open/PersonalBook Harmony 在重编夹具类型上执行，并非直接运行游戏程序集的这些类型。

## Clear 与模拟端点的准确边界

候选 `tests/PersonalBookVictoryStubs.cs:25` 的 ClearPastScene 是行为桩：仅记录 clear、对 acquired player 清 PastSceneInput、还原 saved PreventPausing、复位 active/applying/view/player。其 setter `:7` 写的是夹具 `m_preventUnpausing`。

这与本票顺序所需的原产品子效果一致：原树 `src/EtgMultiplayerPastScene.cs:1765` 的取得视图分支清 PastSceneInput 并恢复 PreventPausing；`:1828` / `:1829` 复位 active/applying/view/player。但**没有执行真实 ClearPastScene** 的视效、相机/zoom、纹理/渲染通道、资源销毁、Ark 多玩家与其它字典清理。因此“释放 Past 控制”只能写为**所模拟的输入/暂停恢复端点与调用顺序成立**，不能说演出资源/全玩家/相机清理通过。

- 脚本 `tests/test_personal_book_handoff.ps1:150` / `:153` 明示 Clear 行为桩、resources、wire receive、Unity frames、movement/ESC/pixels 未验；已有 result.json 同样保存该边界。不是隐藏的“真清理”证据。
- PageRenderer.Disable 和书 close tail 的原生**源码算法**执行；但 `PersonalBookNativeStubs.cs:221` 的 LoadPageUIAtPath / cache 创建、`:25` Object.Destroy、`:75` 调度、`:275` HidePauseMenu 仍是模拟端点。Disable 后 input/render/active 等断言证明对这些桩的操作，不证明真实资源析构/延迟销毁/像素。
- 旧调度每次显式 Step 只推进一个 MoveNext；Time.frameCount 固定、测试进入 helper 前将 INVARIANT_DELTA_TIME 设 0。所谓“同步/同次调用”只表示没有要求额外 fixture step，不能换算 Unity 同 tick / 帧差 / 时延结论。
- Portrait/icon / FreezeLocalRunControls / BeginSettlement / logging 为可观察桩。结果页类型 DEATH_LEFT / RIGHT 的选择由真实 OpenInternal 控制，但实际页面初始化内容、胜利照片、布局与画面没有执行。

## 覆盖可声称的内容

| 场景 | 位置 | 有效结论及限制 |
| --- | --- | --- |
| new / pending / finalized × 10 phase | `PersonalBookHandoffTests.cs:239` | 30 组合，phase 为 opening/menu/open/turn-next/turn-previous/queued-turn/bookmarks/queued/confirmed/closing；已有日志 30 条均 clear,pause,open。pending/finalized 是手工种的布尔表状态，非实际收到的冻结表或统计内容 |
| 书 / 菜单 / 暂停交接 | `:275`、`:281`、`:285` | 开结果类型页、个人菜单结束、真实 PauseRaw 算法在 OpenInternal 前产生 paused/prevent/time multiplier；Clear 是上述桩 |
| native owner 与冻结流程 | `:299` | 保留 pending/finalized 状态，不启动 BeginSettlement/Freeze/capture；不能据这些计数声称冻结表实际接收及内容正确 |
| 他源锁 / owner 更换 | `:247`、`:289`、`:293` | 旧 personal owner 锁退回，另一个 player 的 replacement-owner 保留，CoopResultsInput 清除，0.25 的他源 multiplier 保留；锁存储为 HashSet，不验真实移动输入优先级 |
| 旧协程 / 缓存 / 解锁 | `:307` | 停旧任务、保留 cache 引用、关桩渲染、清 queued turn；只销毁注册卡片、不改他对象、不新增确认，并保持 confirmed/queued 引用与顺序 |
| duplicate | `:331` | 第二次直接 helper 调用不 clear/pause/open、不换结果页/协程，不重写日志；随后 5 个 fixture step 不被旧翻页夺回。不是网络重复包/去重协议验收 |
| 非客机 / 无会话 native | `:350`、`:376` | host/offline/lobby 直调 helper无变化；直接 native Open 在 host/offline/peer 的实际 prefix 分支按源码表现。未安装完整生产者和消息判据 |
| peer helper 无 session | `:386` | 实际 IsClient=HasManualPeer，直接私有 helper 调用可进入；这是可达性/既有 predicate 的测试，**不是正常产品授权或无会话有效 Outcome** |
| 无个人菜单 / saved pause | `:394` | 普通书无 personal 状态，savedPause=false/true 均完成模拟 Clear → native PauseRaw → Open；不额外要求罕见 guard |
| already requested | `:406` | helper 入口在旧 victorySettlementRequested=true 时不执行 clear/pause/open；只验此入口早退 |
| 无书 new/pending/finalized | `:415` | ForceInstance 桩注入 null，仅 helper null 分支。new 注册 custom request、capture/freeze、两次 raw pause；已有 pending/finalized 保持 requested=false，不重新建表。只 new 的 duplicate 被断言；不能扩大成 pending/finalized null 场景的重复调用幂等 |
| 旧个人书回归 | `:467` | Suite=all 执行旧 animation、death/level、边界套件，再执行新 victory；1703 是两套累计，不是 1703 个独立原生产品场景 |

无书边界尤其不能说“真实 ForceInstance 返回空验证通过”：原树 `decompiled/AmmonomiconController.cs:131` 的 ForceInstance 会 FindObjectOfType 或实例化并返回控制器，候选旧桩 `PersonalBookNativeStubs.cs:189` 只返回 Instance。脚本已注明这一差别。

## 一项实际测试证明缺口（非产品阻断）

**位置：候选 `tests/PersonalBookHandoffTests.cs:365` 至 `:371`。** 先 Prepare("opening")，因此旧书已 `m_isOpen=true` / `m_isOpening=true`；再直接 OpenAmmonomicon(true,true)，断言 OpenInternal 次数=0、requested=false、nativeOwner=false，命名为“real Harmony prefix rejects local Past victory”。

**反例（静态，无修改/无执行）：** 若这一处缺失 CoopVictoryPagePrefix 拦截，原生 OpenAmmonomicon 的 `decompiled/AmmonomiconController.cs:319` 仍因旧书已开而不进入 OpenInternal，且没人注册 RequestVictorySettlement；这几个字段仍符合 `:369` 的断言。因而该断言不能区分“prefix 拒绝”与“原生 occupied-book 早退”。完整 suite 的 host direct native 场景仍可检测全局缺失 prefix，但不能补足这个局部拒绝分支证明。

**最小建议（后续测试需要时再改）：** 用空闲关闭书（例如 Prepare("menu")），保留 active Past / client / 非 applying 状态，再断言没有 OpenInternal 和 settlement 注册；或将目前这一条的结论收窄为“活动 Past 下原有开书调用没有进入结果”。不需要产品新 guard，不重启本轮已结束执行，也不要把现有日志改写成新证据。

## 已有执行证据只读核对

均位于 `C:/Users/admin/AppData/Local/Temp` 下独占目录。本轮读取 result.json / test.log / compile.log 与保存的 PersonalBookNativeSource.cs，未执行其中 EXE：

| 输出目录 | suite / control | 已有退出码与实际日志 |
| --- | --- | --- |
| etgm1357-book-all-r1 | all / none | compile=0、test=0，1703 PASS、0 FAIL、0 INFRA；30 VICTORY_OBSERVATION，全部 trace=clear,pause,open |
| etgm1357-book-baseline-r1 | victory / baseline-client-victory | compile=0、test=1，仅 FAIL opens result book and closes personal menu client/opening/new |
| etgm1357-book-clear-r1 | victory / missing-client-clear | compile=0、test=1，仅 FAIL releases Past control client/opening/new |
| etgm1357-book-pause-r1 | victory / missing-client-pause | compile=0、test=1，仅 FAIL opens result book and closes personal menu client/opening/new |
| etgm1357-book-order-r1 | victory / client-pause-before-clear | compile=0、test=1，仅 FAIL retains native pause prohibition client/opening/new |
| etgm1357-book-raw-r1 | legacy / missing-raw-handoff | compile=0、test=1，命中 legacy handoff immediately retires personal state host/menu/death |
| etgm1357-book-opening-r1 | legacy / opening-stays | compile=0、test=1，命中 legacy same DoGameOver call enters native death pages host/opening/death |

- 真旧基线 result 的 sourceDirectory 指向原仓 src；保存的投影 helper 没有 Clear/Pause 两行，脚本该 control 不对 source 作文本变异。原仓当前仍 ecca6475，符合用户指定的真旧 baseline，不是把新源码手写退回当旧原件。
- 三负控的保存投影分别删 Clear、删 Pause、交换为 Pause→Clear，未改变真实 Open/Pause 方法，业务失败与原因吻合。order 仅证明 savedPause=false 下**模拟归还 prevent 标志**会覆盖刚设的暂停禁止；不声称真实 Clear 的相机/资源清理负控通过。
- 脚本 `:170`–`:175` 要求 control exit=1 且唯一精确 FAIL；C# `:475` 把非业务异常归 INFRA / exit=2。编译错误 / Harmony 异常不被当作业务负控成功。各 compile.log 仅见旧桩字段未使用警告，没有编译失败冒充负控。
- 本轮另作三测试文件语法解析，C# / PowerShell AST 0 错；`git diff --check` 无错误。以上是静态检查，不是重新运行测试或完整产品编译。

## 可以交接的准确结论

> #1357 native-book 离线套件已由执行方完成 all-suite 1703/0；独立静核确认测试使用实际产品 PersonalBook、实际胜利 helper / prefix 与提取的原生 Open/Pause/书协程，真旧基线及清理调用/暂停调用/顺序负控命中业务失败。覆盖种子结算状态×10书相位、重复 helper、无书分支及他源锁。Clear 的视效/相机/资源清理、真实 ForceInstance 无书、网络授权/接包、Unity帧序、移动/ESC和像素未验；局部拒绝断言受原生 occupied-book 早退遮蔽，不能单独作为拒绝分支证明。无会话私有 helper 可调用不代表正常产品授权。

本报告不重核/修改两行产品、不执行或改写旧测试，不自行补勾；#1357 票面、相邻 Outcome/结算/完整编译由主代理汇总。R1 保持实机未验，未用 WINDOW；无需倒填 N/T。已有专用输出保留供执行方审查/清理，本核不删除它们。
