# #419 个人菜单与UI族输入复核

## 2026-11-11 最新主线组合

接受基线`9008f388`（PR777、协议252），正常合入隔离prepared`d010a14d`（保原PR427 `05c652ad`祖先），受检`e3188b17`。七路径760增0删：个人菜单产品263行、Menu单安装、Reconnect本人pauseLock两行及剥/还各一行，其余为原两测试/静态测试/专题。保当前Chest与Hero/Cookie、LAN拒绝、币拾取和普通拒绝主线，协议不变，不混Superhot/幽灵链。

独立固定命令一次执行：完整445源/63PNG/18refs编译exit0、0错误73警告；源码16项0失败。真实两prefix源投影＋真Harmony/NoInlining假靶编译0，candidate14/0 exit0；省hover、click、advance安装三个负控各14/4 exit1、各预期FAIL，wrapper0只表示正确检出。测试中安装由假靶外壳手写，不执行完整`InstallPersonalPauseHooks`或游戏方法体；不把假体/源码文本次序当真实菜单、输入帧序、伤害、冻结叠加通过。

证据：TEMP `etgm-triage-20261110/integrated-419-r1`的checks/rawlogs，`etgm419-integrated-input-hooks-r1/result.json`，`etgm-integrated-419-build-r1/result.json`。checks绑定同HEAD/clean、全argv与超时；full180000ms/compile150s，两个Python检查各120000ms，outer600000ms。编译警告数来自构建结果，持久product.log只有摘要，不冒逐条警告日志。限定独立静态支持个人输入/UI写入与个人close不清他源；核验者亲读full result、static raw及四组input结果，compound身份/命令/超时采用main亲读交接而非其执行，原并行去重路径疑问撤回。真实游戏表现未验。

六个生成源/EXE/Harmony依赖按固定wrapper owner/祖先与子项reparse/CIM exe+cmdline/全名单预检后删除，保轻量result和rawlogs；清理安全只runner报告，执行者未独立复做ACL/进程核验。保当前DLL/必要回退，local和所有旧拒绝不动。当前进度：已勾3/4（本轮+0），C4原生未勾；未游戏、Steam、WINDOW、部署或发行，旧失败原样保留。

## 原候选与历史（2026-11-07）

原实现基线 `f6d04783`，隔离分支 `fix/419-personal-pause`；只处理 B：联机手动菜单仅个人输入/UI，不贡献世界暂停、不新增免伤。原工作树 `../etgm-419-audit`，未扩稀疏；原生仍 `unverified`，只交付开放候选 PR，不合并、不实机。2026-11-07接续范围如下，旧实现与验证章节保留。

## 当前UI族与输入漏口修复（2026-11-07）

观察基线`main=origin/main fb92a9be`，实际修改在原PR427的`9b70deae`候选上，未合入新main或PR428。**当前进度：已勾 3/4（本轮 +0）**，C4仍未原生；本轮补漏口不增加分母、不把旧有限验收扩成完整UI通过。原产品+247行和旧11/12项结果保留为原范围；本轮产品仅`EtgMultiplayerPersonalPause.cs` **+21行**，无协议变更、无新状态字段/通用helper/try-catch/重复内部校验。

### 大白话与八项判定

1. **原行为**：原菜单真的停世界，对话按键也拿`IsPaused`判断是否暂停。wiki [Ammonomicon](https://enterthegungeon.wiki.gg/wiki/Ammonomicon)与[Co-op](https://enterthegungeon.wiki.gg/wiki/Co-op)本輪Jina200作UI/共屏索引；`Controls`/`Minimap`即使HTTP200也无有效正文，不把空页面当证据。事实为`decompiled/GameUIRoot.cs:2897`暂停时等待，否则`:2903/:2908/:2913`读取方向和确认；`ConversationBarController.cs:91/:100`控制隐藏，`:111/:115/:124`直接读取鼠标。
2. **假设**：原来同一个“暂停”既表示世界暂停，又表示别的UI不接菜单按键。个人菜单适配后，世界暂停位必须保持false，不能继续用它代个人输入占用。
3. **具体错误**：已经和NPC对话时按ESC，菜单能正常打开，但背后对话协程还读同一方向/确认；0.25秒隐藏动画中鼠标也可能选中原选项。`DialogueBox.cs:231`另读`BraveInput.WasAdvanceDialoguePressed(out bool)`推进文字，不能只修响应选择。`BeginConversation.cs:41`不设PreventPausing，`GameUIRoot.cs:2724`ShowPauseMenu不停止该协程；现NPC wrapper仅管归属/关闭，不替代这些输入边界。以上是可达源码因果，不冒原生复现。
4. **候选两个**：继续B，将这些真实对话输入入口接到已有个人菜单状态；代价少量本地接线和原UI交叉验证。A重新停全队会推翻#419已定规则且需共享时钟权限，不采用。也不整段暂停DialogueBox.OnUpdate，以免顺手改掉原forceCloseTimer/FSM语义。
5. **推荐B**：个人菜单占本人操作，世界继续；菜单关闭后对话继续，不销毁/重开对话、不免费付款/免伤、不替别人作答。
6. **实现**：已有`PersonalPauseInputTranspiler`再装两靶——ConversationBar.LateUpdate与HandlePlayerConversationResponse的真实MoveNext。Bar的HandleOptionHover/Click共用一个无参prefix，只在personalPauseActive时不读该输入；BraveInput只挂`Boolean&`重载，个人菜单时把out与返回值都写false。无参Past/VoiceOverer重载不挂，不碰NpcResponseTranspiler或全局IsPaused；原真正暂停/非个人菜单行为不改。
7. **静态判据**：`EtgMultiplayerPersonalPause.cs:29`两读点安装，`:40`两鼠标边界、`:43`精确out重载、`:49/:54`只读personalPauseActive的prefix。原GM读与个人关闭路由仍在同文件。Cecil工厂newobj解析真实iterator，不拿C#私有协程外壳当MoveNext；源投影与假对象/真实Harmony测试分列如下。
8. **后续原生**：普通NPC选择页/长文本中用ESC、图鉴、选项导航、鼠标/手柄确认及关菜单，记录菜单期间原响应/推进不被输入改变、关闭后本人恢复；并观察原0.25秒隐藏、forceCloseTimer、NPC结束/受伤、真正Boss冻结与网络战斗。本轮不执行，不把无伤/强改状态当通过。

### UI族矩阵（20项，A4 / B8 / C8 / D0）

分类是主效果归属，不是20项产品验收；已开放PR不等于main已合入，闭票也不等于全机制已验。

| # | 机制 → 原版行为与假设 | 归属 / 当前实现或边界 |
| --- | --- | --- |
| 1 | `GameManager.cs:2238/:2256`：手动菜单同时注册0倍率与m_paused，共屏一个暂停权 | **B**：#419/PR427已有个人菜单实码3/4，本轮补对话漏口，不重做世界暂停 |
| 2 | `GameUIRoot.cs:1354/:1376/:1377/:1668/:1675`：个人选枪但借全局0.05慢钟 | **B**：#420/PR428已有+67产品行、3/4；sessionStarted含主客，保0.175长按/短按和选枪，开时不注册、按本次来源登记跳过清除。不再误报“无PR” |
| 3 | `PauseMenuController.cs:493/:503`、`GameManager.cs:2699/:2713`：菜单/快捷键开图鉴，关闭回菜单或Unpause | **B**：PR427已在GM.InvariantUpdate局部替暂停读取/Unpause；AmmonomiconController自身没有暂停/倍率writer，不能因没改原版文件名就造新缺口。原生交叉仍未验 |
| 4 | `PauseMenuController.cs:524`与`GameManager.cs:2724/:2768`：选项/按键绑定/应用确认依赖原菜单状态 | **B**：PR427保原子页并局部路由，不新造共享选项或同步鼠标焦点；设置属于本人，页面像素/输入相位未验 |
| 5 | `GameManager.cs:1004`：失焦可调用原Pause | **B**：PR427接同Pause入口，仍保原门；既有BackgroundInputGuard处理本人失焦瞄准，不另补全队冻结或改后台设置 |
| 6 | `Minimap.cs:281/:298/:321`：地图全屏、背包展开/收起、fade与输入都在本机 | **C**：原ToggleMinimap本身没有倍率writer；现地图UI各端原生，不能把打开地图说成必停世界 |
| 7 | `GungeonMapItem.cs:25/:29`、`CartographersRingItem.cs:29`、`Minimap.cs:524`：原本地合作共享被物品揭示的房图 | **A**：#583/PR590已有四src、2/4，分享本层知识位，不授物品/EverHadMap或冒实际访问；不和#473混计 |
| 8 | `RoomHandler.cs:779/:802`、`Minimap.cs:483/:500`：活人探索与幽灵/尸点共屏表达 | **A**：#473/PR478已有实际候选，探索并集与双标有独立范围；不据图标完成倒地/房可见性全验，#21仍原票 |
| 9 | `MinimapUIController.cs:973/:996`：原每个本地玩家传到所选有效房 | **B**：main `EtgMultiplayerMapTeleport.cs:66/:193/:210`现有主机房存在裁决＋本人原执行；原CanTeleportToRoom限制仍在，揭图不等传送许可 |
| 10 | `Minimap.cs:469`：按原AllPlayers各画一个角色标 | **C**：main `EtgMultiplayerMinimap.cs:48`按slot/角色资源驱动远端标；#473补ghost/尸点，不新增一个全队共享镜头标池 |
| 11 | `PassiveItem.cs:285`、`PlayerItem.cs:542`、`UINotificationController.cs:301/:330`：本人拾取触发原通知队列 | **C**：各端只看本人真实获得物的提示，队友拾取flash另#572/PR573；不要广播四人所有物品弹窗或把闪光当通知实现 |
| 12 | `UINotificationController.cs:413/:415/:529/:642`：Spice说明/协同搭档从本地持物与状态选 | **C**：通知仍取本人；#529/PR531另管Spice世界污染，不把本地说明改成队伍总食用次数，也不扩协同规则 |
| 13 | `ShopItemController.cs:84/:365`：标价/Locked与本人交互；提示不等付款 | **C**：#375统一靠近提示，原#294/#295/#296虽closed，#375三验收仍未勾。#10管支付/占用，#442/PR443另管Bello，不重画“全局商店UI” |
| 14 | `BeginConversation.cs:46/:56/:74`：TalkingPlayer回落Primary、本人肖像与锁；原只一块对话UI | **B**：main NpcTalkAdmission/NpcConversationLocks已有本人准入与归属；本轮只补个人菜单输入，不将NPC本地准入冒付款权威 |
| 15 | `GameUIRoot.cs:2890`、`ConversationBarController.cs:89`、`BraveInput.cs:1111`：方向/确认/鼠标/推进键各有独立入口 | **B**：本轮PR427 +21行实码；原菜单后台会误操作对话的各入口分别封住，不阻整个世界或整段NPC计时 |
| 16 | `GameUIBossHealthController.cs:100/:193/:219`：HealthHaver列表分段、横/竖/副条与本端布局 | **C**（血量A）：main Bosses`:373/:891/:903/:1846`按当前房、host血量与真实条型驱动；#318 closed仅原有限范围，黑化子项/其它Boss不足不洗绿 |
| 17 | `ChallengeManager`揭示UI原进场共屏，具名源见#459 | **C**：#459/PR463已有两src本人揭示UI；挑战共享世界另#457/PR461，不合成一张全局弹窗 |
| 18 | `AmmonomiconController.cs:317/:395`死亡/胜利书页；原只容纳本地角色统计 | **A**（页C）：Lifecycle/Scoreboard/DeathSummary已有团队结算；#436/PR437、#438/PR439、#440/PR441分别有实际统计补正，不复用图鉴打开当最终胜利证据 |
| 19 | `GameUIHeartController.cs:344/:442`与`GameUIItemController.cs:573`：原本人HUD/两人数组 | **C**：main `EtgMultiplayerHud.cs:158`已有队伍Vitals HUD；本人血甲弹药/主动槽原UI保留，不把所有原两元素数组粗改四元素 |
| 20 | `GameManager.cs:2256`、GenericIntro/BossKillCam原真正演出冻结 | **A**：现Boss/结算冻结与个人菜单分源；#418手表、#458翻滚钟及#419各自已有实码，时间来源交叉仍待相应原生，不靠本轮UI矩阵宣布全时钟通过 |

本族最痛的个人暂停、选枪慢钟、图鉴关闭/选项输入、地图共同知识、独立对话、Boss血条均已逐来源排重；只有#419发现本票内真实漏接线并修补，**新Issue0、新空PR0**。PR427与PR428共享Menu/Reconnect改点，保持独立开放候选，不在本轮私自整合或声称同时已验。角色故事/主机同步会话写集未碰。

### 新验证与中间失败

实现、执行与独立静态职责分开。Bohr执行源码/构建/Cecil/签名夹具，主线程只写候选并回核真实JSON；读源码结论不当命令结果。

Schrodinger严格只读独立复核最终产品/测试及原result为LIMITED STATIC接受，未发现新的产品阻断。无参prefix合法，不为错误probe添加无意义object参数。Bar的原LateUpdate在个人菜单隐藏动画期间仍可能写本人SuppressThisClick，当前只拦选择/推进、不改该原输入标记；其实际输入帧相位属于C4，不能据静态保证完全无穿透。

| 阶段 | 实际结果 | 证据边界 |
| --- | --- | --- |
| 原9b70deae产品＋两新增回归 | 14项，12过/2失败，exit1 | 缺Bar/iterator安装；旧12项绿不代漏口正确 |
| 只补两行中间候选 | 14/14，Plan/full成功，388src/0error/73warning | 独立反驳仍发现Bar第二帧else收鼠标、DialogueBox独立推进；中间全编不当最终修好 |
| 两行候选＋尾入口两回归 | 16项，14过/2失败，exit1 | 缺鼠标边界与Boolean&推进入口；不改旧失败 |
| 最终21行产品 | 16/16，exit0；fresh Plan/full成功 | 只源码合同与编译，C4未原生 |
| 两真实prefix投影＋真Harmony/假靶 | compile0；candidate14/0 exit0；三个省安装负控各14/4 exit1 | fake私有Hover/Click设NoInlining，假bool&返回/out与无参重载；非Unity/游戏输入、非Harmony原生安装 |

合法PR417工具固定`etgm-414-audit/tools/build_review_candidate.ps1`，toolHEAD c9be5d38/tracked净，SourceDirectory明确本票src，不RetainCandidate。中间Plan=`etgm419-ui-plan-a38c2922e4284af38d891a1710f4744c`、full=`etgm419-ui-full-e85b34e263c542ebbf1ce6b58a084aaf`；最终Plan=`etgm419-ui-plan-6896d670954e4452b6704c36329bac61`、full=`etgm419-ui-full-9b9071f817fd47028729af21a4b77062`，均TEMP直下独占新根。两full实际child都EXITED/waited/drained、exit0，编译scratch/DLL已工具自清，仅留各result。最终388源/63PNG/18refs；活跃csc路径为Framework64/v4.0.30319/csc.exe，FileVersion14.8.10001.0，CommandLine实指本次rsp；不是只Get-Command冒执行。

Cecil只ReadAssembly/Dispose：Bar.LateUpdate 106指令/13分支、IsPaused在0010/0052；原工厂newobj解析`<HandlePlayerConversationResponse>c__IteratorA.MoveNext`216指令/22分支、IsPaused在0075。全6453类型/40506方法只确认Boolean&推进重载的唯一caller为DialogueBox.OnUpdate 00B9；无参另10引用，不挂。元数据读取不运行游戏方法。

真实prefix夹具`tests/test_personal_pause_input_hooks.py`从本票源码投影两个方法，不手抄产品逻辑；`PersonalPauseInputHookTests.cs`只模拟输入对象。一次编译四个独立进程，stdout/stderr均已wait/communicate；result在TEMP `etgm419-ui-hooks-0e9797e2696a4d16a8e67726681a0be4`。此小编译未捕获活跃csc，不借全编活跃记录替代；三个负控只证明漏安装会被发现，不称源码变异测试。

审查者Godel越过只读分工写过TEMP `etgm419-harmonyprobe-9c4380c6d9b64548b2985a7c66300b23`的多版fake probe；初无参prefix“未拦”实际prefix调用次数0，源未禁止JIT内联，不能据此增object参数或改产品。Probe6有编译失败，部分日志重复运行，均不计本票通过；原临时观测/错误另记，已停止该审查者。后续独立审查严格只读；以本轮NoInlining＋真实产品投影夹具为限定证据，不把自写prefix的probe当产品测试。

本轮未实机、未Steam/Unity/Wwise/正式插件/资源存档配置，未WINDOW，N/T不适用。旧TEMP保护拒绝不触；新签名夹具的投影源/exe/四DLL副本已在核绝对路径、完整祖先与子项无重解析点、同用户/无消费者后删除，原四例result.json保留。两个Plan、两个full与一个签名夹具共五个结果根各保result.json作最小证据，不声称整个结果根已删。Godel本轮越界probe根同样核后删除，有限/错误观察仅保本节，不作为未来输入；没有续删任何旧拒绝对象。候选稀疏树仍作本轮交付输入，推送回核后正常移除，实际终态写Issue。下文旧编译/失败/清理历史保留。

## 实现

- 新 partial `src/EtgMultiplayerPersonalPause.cs`，唯一共享接线在 `InstallNetworkMenuHooks` 增一条调用。联机 `Pause()` 打开原生菜单并对实际 `LastPausingPlayerID` 对应玩家加本项输入 override；无主玩家的原生角色选择入口不制造玩家对象。单人继续原版。
- 仅在原生 `InvariantUpdate` 的菜单判断中把 `m_paused` 读改为“真实暂停或个人菜单”，防暂停读只对已打开的个人菜单放行 UI 输入。ESC/手柄 Pause、Cancel、图鉴切换和选项/绑定确认始终走原生分支；原生“返回游戏”与输入分支的 `Unpause()` 调用改走个人关闭，真实冻结期间也不吞选项确认、不直接弃掉子页。没有全局改写 `IsPaused`、`PreventPausing` 或 `Unpause()`。
- 关闭个人页只隐藏原生菜单、撤本项 UI 原因；本帧仍保留个人输入路由/锁，到下一次原生 invariant update 冲掉本人 BraveInput 缓冲并撤本项 override。关闭键相对输入更新的真实相位仍待原生验证，不以静态顺序证明无穿透。换层释放本项状态；现有 `PauseRaw(true)`、剧情/Boss/多人结算和它们的正常恢复调用不接管。
- `ShowPauseMenu` 的两处 `gm_pause` UI 原因分为本项独立来源，关闭不撤剧情 UI 来源。手柄适配器、光标与菜单 UI 缩放的局部暂停判断也使用个人菜单状态；未改变世界倍率、镜头控制、去像素化协程或伤害/iframe。
- #19 上传行仍走原入口；仅个人输入的子菜单判断排除该上传行，防止原生 `AdditionalMenuElementsToClear.Count` 把它误当子菜单、吞掉关闭。保留真实选项/绑定及其他附加子页。原生菜单上添加不可聚焦提示“联机菜单不暂停游戏，仍会受伤”，不替换原有按钮、图鉴、上传或离会/解散。
- `src/EtgMultiplayerReconnect.cs:314` 的现役楼层输入检查只在个人菜单活跃且本人匹配时临时剥离本项 key，现有 `finally` 还回。其他加载/剧情 key 与纯 ReadinessPolicy 不改，手表采集仍看到真实 NoInput。

## 已读事实与边界

反编译只读主树 `multiplayer_mod/decompiled`。同时只读相邻 `Assembly-CSharp.dll` 元数据：`InvariantUpdate` 有 5 处 `m_paused` 读、1 处防暂停读、3 处手动 `Unpause` 调用；返回按钮有 1 处 `Unpause`；`ShowPauseMenu` 有 2 个 `gm_pause` 字符串；手柄适配器、光标与 UI 缩放确实读 `IsPaused`。这是实现依据，不是 Harmony 应用或运行测试。

## 实际静态与编译证据

- 实现者写候选、主代理执行命令、另一只读审查者复核，职责分离。初版 checker **11/11** 源码契约通过，但独立审查发现个人 NoInput 导致 `NativeFloorReady → pendingStartSeen → TickRemoteProjectiles` 停更新；初版不接受，不能把绿色文本检查当功能通过。
- 仅加现役 readiness 的 4 行接线后，独立定向复核 accepted（仅该 P1 根因闭合）；修后 checker **12/12** 通过。原始 P1/初版结果保留，不改写；没有新增 try/catch、通用放行或理论防护。
- Cecil 仅读取现有程序集元数据，确认 9 个实际靶方法、各调用栈及本机 CodeInstruction 标签/异常块复制。`PreventPausing` getter 正是原字段；AllPlayers 返回前已过滤无效对象，不额外加重复 guard。不是实际 Harmony 安装或游戏 body 运行。
- 使用 #414 开放 PR417 的正常整改入口 `tools/build_review_candidate.ps1`，工具源 `c9be5d38`；直接 `-SourceDirectory` 读此树，不运行 main 旧 hash/local 入口，不合并工具 PR。
- PlanOnly 输出 `%TEMP%/etgm419-plan-09dd3010469b4149b777305d4d9cf39a`：388 源、63 PNG、18 引用，compiler 未调用，scratch DELETED。
- 完整私有编译输出 `%TEMP%/etgm419-build-52a380251ded40d4b5338df151b8ea1f`：csc exit0、0 错误、73 条既有警告，子进程 EXITED/drained=true，scratch DELETED。只保 result 与活跃候选 DLL；DLL 不提交、不部署。
- 候选 DLL 只读元数据能定位 12 个 PersonalPause 方法及 readiness 中本项 key。编译 sourceHead 是隔离树提交前基线，源码修改直接来自此树，不将其写成 main 最新 HEAD。

**未启动游戏/Steam/Unity/Wwise、未联机/实机、未部署、未结束他人进程。** 关闭输入相位、伤害/冻结叠加、选项/图鉴/上传实际功能和像素都 `unverified`。未用 WINDOW，不倒填 N/T。

## 主代理后续检查

1. 后续正常双端加载确认 Harmony 实际安装。只编旧菜单 partial 的局部夹具需要纳入新 partial 与已有诊断行依赖，不能把静态字符串检查当真实 patch 成功。
2. 正常双端/四端键鼠 ESC、手柄 Pause/Cancel、返回按钮及图鉴快捷键：本人输入锁、关闭同帧不射击/翻滚/交互，其他人战斗与世界正常伤害；不新增无敌。手表持有者 NoInput 时可按原版撤其贡献，不承诺最终倍率不变。
3. 开个人菜单后进入现役 `PauseRaw(true)`/剧情/Boss/结算冻结，再关闭；核真正暂停状态、来源、镜头与 UI 不被本项解除，正常原生恢复仍生效。
4. 选项修改/应用提示、按键绑定、图鉴翻页/返回、#19 上传、离会/解散；特别核提示字体/行位置、语言切换、小 UI、原生动画、角色选择及载入时个人状态释放。像素、伤害和这些真实状态组合均尚未验证，不记通过。

## 交付与清理边界

五个明确路径：本专题、新 partial、专属 checker、Menu 单安装、Reconnect 4 行接线；产品 +247 行，不改协议/原版数值/资产/存档。主树他人 WIP 时只读，转净后只编辑独占树，未切主树分支；其他 Boss/同步会话不触碰。

- [x] C1 实际手动菜单与关闭路由的候选源码已实现，静态接线复核。
- [x] C2 原生内容/独立 UI 来源与无新增免伤，限定静态复核接受；真实功能未验。
- [x] C3 合法 PlanOnly、完整候选编译和 checker 实际执行。
- [ ] C4 正常原生四人菜单、输入、伤害及真正冻结场景；本轮不执行。

当前进度：已勾 3/4（本轮 +3）。这是源码/构建子项，不是整票产品验收；保持 open，不合并、不关闭。

编译工具已清自己 scratch/rsp/原始编译日志。保当前候选 DLL/result 供 PR 审查；三份稀疏树没有 materialize 历史 local/资产，结束检查消费者后仅移除本票树，不通过另一方式删 local。先前 TEMP 重复 API 页清理被策略拒绝，保持 BLOCKED_BY_POLICY，不重试绕过、不统计回收量。
