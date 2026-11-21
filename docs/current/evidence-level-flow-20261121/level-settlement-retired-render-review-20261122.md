# 退役结算绘制最小删除只读核查（2026-11-22）

## 收口结论

**首批仅删除`src/EtgMultiplayerScoreboard.cs:3196`开始、至`:3387`结束的不可达旧GUI段，共192个源码行；保留`:3194`的DrawTeamSettlement(view)、`:3195`的return及`:3388`的方法闭合。** 这项不需重做UI、不需迁移现役数据/原生详情页、不需顺便删除helper。

这是源码可达性结论，不是测试或实机通过。不可达段不可能因直接调用或反射调用DrawSettlement而绕过同方法无条件return。现有文本抽取夹具也未找到将这段旧GUI作为可执行入口的消费者。

**前置style块不在本次“无副作用死段删除”范围：它仍实际执行，内部ResolveNativeSkin还初始化现役团队头像缓存。** 旧style自身已不供现役团队卡片文字使用，但须把产品活跃副作用与测试依赖分开，不能整块直接删。

## 基线与授权

- 收口基线：本地HEAD及origin/main均为`d1b724c02b915c73817a1fe04639b394214a2fe0`，PR1364、compat334；#1363行政关闭2/3沿用户信息，不改票面。
- 初核基线为`67be4a9e`；到当前main，Scoreboard、TeamSettlement、DeathSummary、DropInfoPanel及SettlementStyle专项未发生差异，已定向核对，不重做全UI。
- PowerShell7/NoProfile、login:false；CodeGraph先query/node。Scoreboard符号索引提示过期，行号/方法边界改以当前文本核实，不重建.codegraph。
- 未改产品、测试、仓库文档或Issue/PR，未提交/推送，未运行编译/测试/游戏。原树codegraph/tests及当前docs在途修改保留。唯一输出为此TEMP报告。

## 确定死段与保留入口

`DrawSettlement`当前流程为：

1. `Scoreboard.cs:3152`结算可见/阶段门，`:3153`原生deathSummaryPage存在时返回。
2. `:3157`旧style缩放、`:3158`首次样式/原生皮肤初始化。
3. `:3190`SettlementEnsureView，`:3191`取view，`:3192`settlementPanelRetired时返回。
4. `:3193`绘制计数、`:3194`DrawTeamSettlement(view)，**`:3195`无条件return**。
5. `:3196`之后的旧按键/背景/窗口/页签/表格/卡片/重开按钮均不可达，末个语句到`:3387`。

删除第5项不改变现役入口、早退顺序、GUI状态恢复、结算计数、主机返回按钮或任何账表。它也不把旧S/D/R/T/Q/E按键恢复为现役行为。

`src/EtgMultiplayerTeamSettlement.cs:36`是真正现役页面；`:88`画参与者卡，`:99`只有主机的返回前厅按钮，`:102`恢复GUI.color。首批不改此文件。

## 前置style：产品活跃与测试依赖分别判断

| 对象 | 当前产品事实 | 审核结论 |
|---|---|---|
| `Scoreboard.cs:3157`SettlementPanelScale调用 | DrawSettlement仍实际调用；缩放变化会清旧style及PickupNameStyle缓存 | 不随死段一起删；另有夹具反射依赖 |
| `:3158`四旧GUIStyle构造/字号/裁剪 | 初始化仍执行；当前TeamSettlement用UiTheme标签，不消费这四个style。唯一额外旧绘制消费者是无现役调用的DrawCustomDeathSettlement | 可另立极窄清理，但不是不可达代码；本次保留 |
| `:3160`ResolveNativeSkin | 仍执行；`:724`调用ResolveNativePortraits填nativePortraits/nativePortraitUvs | **不能直接连根删除**；现役DrawCardPortrait在`:606`消费原生头像缓存作为wiki资源缺失后的来源 |
| `:3177`settlementPanelTextWrapFree | 旧style初始化诊断；现役TeamSettlement不读 | 产品非必要，但SettlementStyle夹具明确断言；首批不删 |
| 四style字段`:875`、缩放helper`:2815`及PickupNameStyle`:2851` | 互相引用，保留前置块/旧孤立方法时仍须能编译 | 不顺手删字段/清空赋值/helper |

真实依赖链：`DrawSettlement → ResolveNativeSkin → ResolveNativePortraits → nativePortraits/UV缓存`，随后`DrawTeamSettlement → DrawSettlementPlayerCard → DrawCardPortrait`读取它。`DrawCardPortrait`还读`TryResolveBodyPortrait`以及fallback的`CardCellStyle`，因此CardCellStyle/头像缓存不是旧表格专属死资源。

若以后专门清style，最小方向是保留该头像解析效果及调用时机、再移除四个无现役文字消费者的style构造，并同步改专项夹具。不能因通常命中wiki头像就删原生资源缺失路径，也不为清理追加理论备用路径。

## Helper与字段分类（非首批范围）

| 对象/行号 | 直接/反射/夹具证据 | 处置 |
|---|---|---|
| `SettlementPanelKeys :2252`、`SettlementMeasureCell :2238`、`settlementEnsureViewNextFrame :3392` | 当前调用只在不可达旧段；未找到其他直接调用、字符串反射或执行抽取消费者 | 旧段删除后可分别候选删除，首批先留，不扩范围 |
| `DrawSettlementCards :2999`、`DrawSettlementCard :2878`、`DrawCustomDeathSettlement :3085`、`ProbeScreen :3038` | 前两者仅被旧段/旧孤立绘制调用；DrawCustomDeathSettlement无当前调用。ProbeScreen仅旧卡片调用 | 无现役绘制链；但不是本方法的不可达语句，首批不顺带清整簇 |
| `DrawPickupIcon :2362`、`FitSettlementIcon :2346`、`PickupDisplayName :2326` | 当前DrawPickupIcon无调用；内部仍引用PickupNameStyle/皮肤底格 | 不等于其下方所有图标解析器均死；首批不清 |
| `NativeText :769`、`NativeTextWidth :858`、TryChrome/ResolveSettlementChrome | 未找到现役NativeText调用；chrome只连旧卡片；注释命中不算调用 | 可作后续局部候选，但不在最小旧段删改中 |
| `nativeTextGlyphProbe`、`cardTextProbe` | `src/EtgMultiplayerMod.cs:9330`诊断字符串直接读 | 不随着旧绘制helper一起删字段，避免跨Mod改动；也不伪造仍有实时像素测量 |
| `settlementCardsDrawn/settlementCardReport` | 现役TeamSettlement`:90`、`:103`仍写 | 必须保留 |
| Sort/Tab/Select及SettlementViewModel相关状态 | 数据构建使用；FourPlayerLifecycleScenario反射调用实际sort/tab/select方法 | **保留**，不能把旧键盘入口退休等同数据操作退休 |

检索范围覆盖当前src、tests、tools及对应文本抽取脚本；按完整标识符和字符串反射名称查找，区分注释/桩/真调用。没有对外部未收录插件作绝对“无人反射”的保证；无需为此保留确定不可达语句。

## 不可删的现役原生详情/图鉴依赖

1. **结算事实数据**：`Scoreboard.cs:1402`TickSettlement持续维护视图，`:1414`SettlementEnsureView，`:1417`PrepareSettlementItemIcons；BuildCardStats、cardItems、冻结账/协议/身份/确认/恢复均保。死段删除不改这些数据。
2. **原生结算书装备页**：`src/EtgMultiplayerDeathSummary.cs:602`AppendMissingTeammateEquipment读runStats.cardItems，`:626`AppendTeammatePickup，`:660`使用原生AddSpriteToPage/BoxArrangeItems/裁剪和按槽位可见性；不依赖旧表格GUIStyle。不能删其数据或页面绑定/切换方法。
3. **悬浮图鉴详情图标**：`src/EtgMultiplayerDropInfoPanel.cs:735`DropInfoIcon在`:745`直接调用Scoreboard.ResolveCollectionIcon，`:752`使用DestroySettlementTexture；这些虽放在Scoreboard、名字带Settlement，仍属现役消费者。
4. **共用图标渲染/资源所有权**：SettlementIcon、ResolveCollectionIcon、RenderNativeSettlementIcon、EnsureSettlementIconRenderer、NormalizeSettlementIconMaterial、fallback及清理保留。`tests/test_dropinfo_icon_identity.ps1:36`开始实际抽取该原生渲染机制及4个材质负控；#916已接受的局部材质修复不能因旧DrawPickupIcon无调用而删除。
5. **团队头像**：TeamSettlement`:156`直接调用DrawCardPortrait，`:161`读RowStatsOf。Wiki/原生/真实角色缓存及其fallback保持，不重做头像UI。

需准确区分：原生结算书装备页不经旧IMGUI DrawPickupIcon；悬浮图鉴详情页却确实共用其下层集合图标渲染。不能把二者都泛称“旧结算图标”再整体删。

## 夹具/历史accepted口径

- `tests/test_settlement_styles.ps1:15`抽取DrawSettlement，在`:16`用“已停用绘制”注释截断，只执行**前置style**；`:19`另抽SettlementPanelScale/PickupNameStyle。因此首批删return后旧段不改变其执行输入；若后续删前置块或改截断注释，必须同步退役/适配，不能称夹具证明现役Team UI布局。
- `tests/SettlementStyleTests.cs:36`断言首次初始化/同尺寸缓存/分辨率重建；`:43`断言裁剪，`:46`断言PickupNameStyle缩放。它量的是旧style机制，而不是当前团队主题像素效果。
- `tests/P527VisualHarness.cs:352`通过GetMethod("SettlementPanelScale", BindingFlags…)读取旧比例。该反射依赖需单列，不能说该helper完全无人使用；本次保留。
- `tests/FourPlayerLifecycleScenario.cs:5379`开始反射sort/tab/select；`:5444`明确旧自绘布局三项已停用，**数据层个人明细仍保留**。因此不能为清helper删整个view/房间/首领/网络事实。
- Git blame显示这套前置块及不可达旧段在导入基线`1f8d6c4a`已存在，不是PR1362/1364新引入。历史“保留布局参考、将来恢复”注释不构成当前必须运行/永久保存死代码的产品要求；Git历史可查。
- #365正文及3条完整评论（10064/10106/10314）确认黄铜暗紫TeamSettlement是已接受新UI；曾有两档结束/胜利截图，不支持把旧表格重新打开。保原历史证据，本轮不重新声称验收。
- #1134正文及2条评论（20086/20105）保持原生结果页ownership/权威Outcome边界和1/3缺证；本次死GUI删除不动这些语义。
- #916当前正文记录结算名下图标材质所有权候选已合、局部离线已核但八反馈仍0/8。这里仅用其界定共用renderer应保，不借其旧结果当本轮测试。

## 最小实施边界与最终状态

推荐后续实现仅一处hunk：移除Scoreboard`:3196`起192行旧GUI语句/注释，保现役调用后的return及方法大括号。**不修改前置style、helper、TeamSettlement、DeathSummary、DropInfo、Mod或协议；不恢复旧键位、不改变冻结账、排序能力或原生详情页。**

本轮已完成：当前死段边界、现役调用、前置初始化副作用、直接/反射/文本抽取依赖、相关accepted历史的限定STATIC核查。未完成/不在授权：真实删除后的编译/测试、实机GUI/像素、全UI退役或重设计。无产品/测试编辑，无新Issue，未用WINDOW。

## #1365候选最终diff独核

**结论：限定STATIC确认，无新增阻塞意见；候选符合本报告建议的一处确定死段删除。**

- 候选worktree：`C:/Users/admin/AppData/Local/Temp/etgm-level-flow-audit-20261121`；实读HEAD为`5c6a8a2e5ef69542ee958f38910b8bca12a34c8b`，其唯一父提交为`279ff0a545ffc91868f699b63091e80a87f172b6`，提交关联refs #1365。
- 相对该base的已提交diff只有`src/EtgMultiplayerScoreboard.cs`，0行新增、192行删除，单一hunk `@@ -3193,198 +3193,6 @@`。删除内容恰为旧`:3196`至`:3387`的无条件return之后GUI语句/注释；没有第二处产品改动、没有helper/字段删除、没有版本/协议变更。
- 当前候选`:3152`/`:3153`原入口早退、`:3157`缩放、`:3158`style初始化、`:3160`ResolveNativeSkin及其原生头像解析副作用均保留。四个style构造和裁剪设置未变。
- 当前候选`:3190`SettlementEnsureView、`:3191`取view、`:3192`退休门、`:3193`绘制计数、`:3194`DrawTeamSettlement(view)、`:3195`无条件return均保留；`:3196`紧接方法闭合。相邻helper仍独立位于`:3200`，没有跨方法删除或落入后续方法执行。
- ResolveNativePortraits、DrawCardPortrait、SettlementPanelScale、全部旧helper、共享renderer及其字段仍在；TeamSettlement、DeathSummary、DropInfo与测试没有本次提交差异。故前述原生结算书详情/队友装备、现役团队头像、悬浮图鉴renderer及style抽取依赖不受此单hunk损伤。
- 已只读回读#1365正文：S1/S2、0/2及PR1366在途范围与此候选一致；未代主线程勾选或更新票面。

该结果只证明最终源码diff及可达性/保留边界，不是编译或相邻回归通过。编译/相邻结算与终局回归由Locke独立执行；本独核不执行任何测试、编译、游戏，不继续全UI扫，不编辑候选树或仓库。
