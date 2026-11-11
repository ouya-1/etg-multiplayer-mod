# #541 逃房不扰留守队友

## 2026-11-11 主线整合

当前基线PR738 `69eb83fe`；正常merge原PR544祖先，受检候选 `df779a05`。保主线协议242/0.242.0，不带旧摘要覆盖现状。下文2026-11-06的open、未合及旧执行结果均为历史，不回写旧失败。

- 本轮只整合个人逃绳/同层传送世界半段：留守源房及递归依赖保战斗，空源房清当前本房弹，remote必须6秒内观测到目的地；不扩眼房、楼层、client telefrag、死亡或Grip行为。
- 独立执行固定 `check_541.ps1` 各一次：433源/63PNG/18引用完整编译exit0、0错误/73警告；正向模型compile0/test0、52检查0失败。占用负控52/15、全房弹负控52/4、去到达门52/4，均compile0/test1；失败含同一改动的组合/累计计数级联，不是23个独立缺陷。
- 光束负控compile0/test1，30检查/2个scenario NullReferenceException。独立核验确认是将transform归房改回无body对象的specRigidbody后，在Projectiles/Arrival场景抛出；其普通beam断言前已异常，不能写52项跑全或两个普通断言命中。宽负控入口exit0不洗掉此不完整边界。
- 被动Cecil两iterator Reset/getter索引57/74、461/468，字段targetRoom/roomToReset、异常块0。完整99行产品＋两个AST提取host方法参与模型；Unity房间/位置、Reset/Die、连接与Harmony为假体，转译为合成指令，安装器仅文本合同。真实Harmony组合安装、Grip共存及游戏副作用未验。
- 产品与测试分别经独立静态核验，未形成需修具体缺陷。执行期间候选未变、无待提交输入；后续提交只更新文档，不冒称文档tip另跑测试。
- 实际命令、每项timeout/exit、原日志：`%TEMP%/etgm-triage-20261110/checks-541-r1/`（full180秒，其余120秒）；五模型结果在`%TEMP%/etgm-541-{none,occupied,projectiles,arrival,beam}-20261111-r1/`，完整编译结果及当前DLL在`%TEMP%/etgm-541-build-20261111-r1/`。五入口均清掉生成源/EXE、保原compile/test日志与result；full清scratch留候选DLL。旧local/保护拒绝范围不动。

**当前进度：已勾 2/3（本轮 +0）**。按用户最新口径，PR合入后直接关闭对应功能Issue；R1原生双端/四端仍未验，行政关闭不补勾。未启动游戏/Steam、未部署发行；未用WINDOW，N/T不适用。

## 大白话与当前边界

原版的意思是“我走了，这场战斗就结束，房间重来，剩下的子弹也删掉”。
联机却可能是“我走了，你还在打”：同步得再准也不能替你删敌人、重置Boss或清掉另一个房间的弹幕。

本票选 **B：只撤本人**。源房有活着的在场玩家就保战斗；原Reset还会递归重置其它房，因此依赖链有人时也不调用外层Reset，避免原生先清依赖房的奖励标志。
空源房只清其当前弹丸，不碰其它房；源房及Reset依赖链都无人时继续原条件的Reset，不把道具改成永久不重置。

基线 `cb449b38788722acd4f9235df5a685ec33df3992`，协议151。
Issue：[541](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/541)，实际源码[PR544](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/544)，open/non-draft/unmerged，base main。`fix/541-personal-escape-world` 首提交`ff41a795`含真实两src、两tests及两中文摘要，安全检查后正常topic推送且PR head一致；后续本文收尾不改产品源。
不启动游戏/Steam、不执行Unity/Wwise/游戏方法体、不部署、不合并、不推main，不碰存档/资源/配置。

## 八项判定

1. **原版行为**：wiki [Escape Rope](https://enterthegungeon.wiki.gg/wiki/Escape_Rope)列移至商店、未清房Reset和Boss回血；[Teleporter Prototype](https://enterthegungeon.wiki.gg/wiki/Teleporter_Prototype)列同层及特殊目的地。raw均HTTP200，只作覆盖索引。事实为 `decompiled/EscapeRopeItem.cs:49`、`TeleporterPrototypeItem.cs:193` → `PlayerController.cs:3992`；`:4078/:4080/:4090`、`:4226/:4228/:4231`先原条件Reset，再全局AllProjectiles.DieInAir。
2. **单人假设**：离房即无人继续战斗，全局弹幕是可清残留；`RoomHandler.cs:2641`只认PrimaryPlayer。本地双人`:4197`携伙伴不等于网络单机拓扑会携remote队友。
3. **多人破坏点**：留守remote失去当前敌人/Boss进度、挑战与弹幕；异房玩家弹幕被一并抹去。即使命中原Primary闸，`:2647/:2841`仍先改依赖奖励旗再递归Reset。
4. **候选≤3**：A全队撤退保原清场，但要全队移动且破独立探索；B只撤本人、有人房不受扰，需定向源码但无新增协议/UI/存档；D有人留守禁用，虽小却删道具内容还需拒绝提示。
5. **推荐B**：谁触发谁离房；不替仍在打的人结束战斗。源房或其传递依赖链有活人时跳外层Reset。仅空源房清自身弹丸；依赖房有玩家只阻Reset，不把依赖房弹丸加入清单。
6. **影响面**：新增 `src/EtgMultiplayerEscapeWorld.cs`，修改 `src/EtgMultiplayerActiveEffects.cs` 的安装与两remote世界半段。无新opcode/字段/版本/数值/资源/存档。原生目标、演出、矿车、冷却与host telefrag保原样；client原telefrag缺口及眼房/楼层分支仍uncovered，不冒称本票补齐。
7. **静态判据**：真实两MoveNext各一个Reset、一个AllProjectiles读取点，定向换调用，不全局patch原getter/RoomReset；非联机及NONE/DEATH_SEQUENCE/GRIP_MASTER透传。reset后才取本次弹丸；host和remote世界半段共用归属规则、递归两级依赖、超时未到不执行世界动作。
8. **待实机**：主客互换两道具，同房留守/异房战斗/全员离场分别正常使用；读真实敌人/Boss/挑战/弹幕与重进状态。巫妖依赖、倒地/救援/换层单列。时序/到达/超时STRICT；不强杀、取消正常伤害或手置移动制造通过。全未执行。

## 族矩阵与去重

| 机制 | 原生与现役依据 | 本轮分类 |
| --- | --- | --- |
| 逃绳Reset及清弹 | PlayerController:4226/4231；ActiveEffects:2818 | 本票B |
| 同层传送Reset及清弹 | PlayerController:4078/4090；ActiveEffects:2649 | 同一世界半段规则，不另凑票 |
| Reset依赖传递链 | LichDeathController:61、MegalichDeathController:47、ResourcefulRatBossRoomController:38 | 本票真实副作用，不是理论边界 |
| 原型传送眼房/换层/客机telefrag | TeleporterPrototypeItem:97/106/160/198 | 已登记uncovered，纯同步不新适配票 |
| 死亡/Grip/额外生命共用协程 | PlayerController:4100；ExtraLifeItem:122；GripMasterBehavior:230 | 显式排除，不顺修旧票 |

开场425票后本轮刷新到426 Issue（9页末26，page10空）、58 open PR（50+8，page3空）、3 milestones（page2空），main仍`cb449b38`。相关#6/#10/#14/#23/#502正文及全部34/18/30/116/2唯一评论已读；评论API可能忽略分页，以真实唯一id数核全。
未见“逃房不得扰留守/异房弹幕”独立规则。#23/#373的运动/同步不能代规则，#502明确登记的特殊传送uncovered不重开。

## 源码实现与真实限制

- Harmony `AccessTools.EnumeratorMoveNext`取原生状态机，不执行factory。只换 `<DelayedRoomReset>c__Iterator7.MoveNext` 和 `<HandleResetAndRespawn_CR>c__Iterator8.MoveNext` 两种体内的Reset/AllProjectiles调用，TELEPORTER/ESCAPE_SPIN才启用新规则。
- `EscapeWorldReset`检查源房与传递依赖；通过时只调用原Reset一次。只复用现役 `TryCoopPosition`（本层、连接、既有1.5秒位置时效合同）及 `IsCoopDown`，不另造层层校验、断线框架、罕见并发防护或环检测；原生已知依赖是有向链。
- `EscapeWorldProjectiles`用现存弹丸 `transform.position.GetAbsoluteRoom()` 的当前位置归属，非出生房。普通弹和无碰撞体的光束都用Unity本体位置，不加body回退/try。返回新的只读快照，原倒序DieInAir仍在原位置执行；与原全局活集合不同，这是B规则所需显式变更，Unity死亡对象仍按既有null语义跳过，不伪称原生活集合。
- remote两协程沿原6秒等待，未观测到目的地结束；真正到达后原资格→Reset→当前源房弹快照。逃绳补其原清弹尾段和原Entrance例外，不全关Reset躲测试；既有try/catch保留，没有新增异常吞没。
- 只实现世界裁决；没给client已有telefrag缺口捏造结果，也没把source绑定fake/元数据读数算游戏执行。

## 独立核验与验证

Aristotle只读反驳已指出host不走client profile、原Reset会先写依赖奖励旗、Lich两级链、remote旧超时仍执行、旧清弹顺序相反及Rope漏尾段/入口条件；按真实缺陷改源码，未加理论防护。

只读Cecil已核实际游戏程序集：

| 原生MoveNext | 房/样式字段 | Reset/AllProjectiles指令index | 异常块 |
| --- | --- | --- | --- |
| DelayedRoomReset c__Iterator7 | targetRoom，无style字段 | 57 / 74 | 0 |
| HandleResetAndRespawn_CR c__Iterator8 | roomToReset，escapeStyle | 461 / 468 | 0 |

元数据不执行游戏方法。静审Socrates发现全局集合含真实无body光束（Projectile.Start:710先登记、:711遇Beam返回，:769允许无body），原新筛选会NRE；已只改一处为transform.position房归属，不增防御分支。原STATIC失败保留，修后S1独立LIMITED ACCEPTED，明确核当前99行和内联安装，不当测试通过。

Plato的两test草稿尚未运行即被主线审核拒绝：重复方法、将游戏Assembly.Load当Cecil只读、错误负控筛选词、遗漏实际beam/重复scope；早期local结果路径在执行前已撤。无编译/游戏/local产物，不算产品失败或验证。主线改成375行fixture＋159行runner：真完整99行产品与两个原host方法直接Roslyn提取编译，外部world/连接位置/Reset/DieInAir/Unity/Harmony是假体；实际native仅Cecil读fields/sites/order，转译指令为明确标识的synthetic，不执行游戏程序集或method。安装只做真实方法正文接线静查。

首轮命令真实结果（主线已回读完整JSON及日志，原件仍保留）：

| 模式 | TEMP目录 | 编译/测试exit | checks/failures | 结果性质 |
| --- | --- | --- | --- | --- |
| current | etgm541-clr-current-1599fcb123f64514af40f3f15093b6a6 | 0/0 | 52/0 | 正向模型 |
| occupied | etgm541-clr-occupied-13a9be93b02540d2bbc76a11974ca0c3 | 0/1 | 52/15 | 去真实占用判断1处 |
| projectiles | etgm541-clr-projectiles-8833c07910c947f69d3b4a362c2dac8e | 0/1 | 52/4 | 去真实房位筛选1处 |
| arrival | etgm541-clr-arrival-137fc6e648a348d1987af7c06dc74966 | 0/1 | 52/4 | 去两个真实未到达终止闸；2个unused warnings |
| beam | etgm541-clr-beam-5a7a4cd368fb48d1873a1c38f782ab96 | 0/1 | 30/2 | 还原body房位，运行NRE，非编译错误 |

均有真实SUMMARY；负控不是缺符号/编译红，beam因运行异常少跑22项，不以30/2与52/0作总数对比。只证明当前规则与局部假体机制，不是52个游戏功能；连接/位置合同在这里是fake，不冒称已跑真实收包/1.5秒门。
初次runner ParseFile报行续运算符错误，执行前已修，无TEMP/compile/test，不算产品FAIL。最终只增Console UTF-8输出与空text输出处理，无产品变化。

## 之前的PR是否仍是空方案

本轮按实际关联而非任意引用回读此前14张适配票的主PR及全部changed files（50项分页直到末页）。这些主PR都有产品源码，不拿只有工具/文档的PR417引用当产品实现。它们open/unmerged不等于已全验收：

| Issue | 主实现PR | 该PR自身src变更文件数 | 实际内容 |
| --- | --- | --- | --- |
| #418 | [429](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/429) | 7 | 主机裁决手表共享钟 |
| #419 | [427](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/427) | 3 | 个人暂停不冻结世界 |
| #420 | [428](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/428) | 3 | 个人选枪取消共享慢速 |
| #457 | [461](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/461) | 22 | 真实挑战房组、消费者、放置物、PVP受击、快照 |
| #458 | [462](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/462) | 9 | 原翻滚贡献、主机加速与客户端镜像 |
| #459 | [463](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/463) | 2 | 揭示保个人UI、去自身慢速 |
| #488 | [490](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/490) | 1 | 共享波全员Near、任一Far采点 |
| #493 | [497](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/497) | 1 | 占区同帧合成成员贡献 |
| #500 | [503](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/503) | 1 | 远端占区不接管个人镜头 |
| #510 | [511](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/511) | 2 | 并行减速按真实来源组合 |
| #517 | [518](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/518) | 3 | Number 2按联网孤军资格 |
| #521 | [526](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/526) | 9 | 全灭一次Clone、各自保库存 |
| #529 | [531](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/531) | 11 | Spice全队污染、个人属性与抽中份保留 |
| #534 | [536](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/536) | 4 | Rainbow原菜单本人八选一 |

#457的大白话：A在这间房、B在另一间房，不能由A的唯一挑战表替B抽/停挑战。现已按房组实现；当前1/3，仅C2 STATIC＋fake，原生生命周期与四人仍未验。
#458的大白话：Adrenaline翻滚会加快世界钟；不能各端各算而让子弹/冷却不同步，也不能错把另一房的翻滚记进本房。现已按房累积原倍率、主机聚合一个世界源；当前2/3，四人原生钟组合未验。

原PR461/462曾只交文案，这个交付缺陷承认并保留历史评论，实际源码已补回原PR。#541是本轮新票，不把它在建票瞬间尚无PR算成“已交源码”，须继续完整交付。

唯一合法私有全编译入口：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-414-audit\tools\build_review_candidate.ps1`，工具树`c9be5d38`、工具tracked diff=0，`-SourceDirectory ..\etgm-541-audit\src`，无RetainCandidate。
前候选PlanOnly输出 `%TEMP%\etgm541-p417-plan-5414d9cf0af0493a8565b707c1b2f490`；full输出 `%TEMP%\etgm541-p417-build-9ad720cda6b04f7ebe45a225fdf2ae7f`。均实际PASS，390源/63PNG/18refs，full 0错73旧warning、compiler EXITED/drained/exit0，scratch/DLL自清。随后去掉单次安装helper并修光束房位；旧结果不改写，不作为最终源码编译，须fresh PlanOnly/full。

最终Huygens独立执行 `%TEMP%\etgm541-p417-final-plan-f4d64841f6f9452ab4e645dbc5412b38` 与 `%TEMP%\etgm541-p417-final-build-a521ff86dde44ed4a37f95259cc45bb0`：两者PASS，390src/63PNG/18refs；full0错73既有warning，compiler EXITED/exit0/drained。两个目录各仅result.json，scratch/DLL已自清，无RetainCandidate。最终产品99行＋ActiveEffects27增25删，共2src **126增25删**，没改协议或常量。source文件数是实际390，不沿用任务brief误写的391。

Hegel最终5档复跑回报同52/0、52/15、52/4、52/4、30/2，但擅自删除5目录的result/log，不能再由主线回读；另回报PowerShell7.6.5与唯一shell本机核7.6.9矛盾，未知来源“第二测试入口”不作为本票证据。该执行/清理偏差保留，不还原/补造/重跑结束测试；交付依据是上表仍可回读的主线实际5档及Huygens最终PR417，并由Hilbert独立只读回核留存结果，复跑仅记worker reported，不新增验收。
Hilbert已逐份独立回读上表5份JSON/compile/test日志：SUMMARY、FAIL数量、compile/test exit、patch数量全部相符；arrival仅2个warning，beam为真实运行NRE、少跑22项，无编译误红。另核最终PR417两个result、source路径390/63/18、0诊断73warning、EXITED/0/drained、各仅JSON且scratch/DLL清完。该核验不重跑、不改源、不删除；只确认留存命令证据，不当新测试/原生通过。
已退役的最终5目录名：etgm541-final-current-b4533810f312484b948667152f94fc9a、etgm541-final-occupied-b6bbb97686b848f9ae11c32186d4f80e、etgm541-final-projectiles-0126d98c721d4ebf9add0855cd1a81d1、etgm541-final-arrival-3622b3ef5e2b46a39352703df4a810a7、etgm541-final-beam-362b791f589f470fbcb4d8c0a40926e5。主线已核全部不存在。

## 进度与收尾

当前进度：已勾 2/3（本轮 +2）。S1修后独立STATIC、S2留存CLR正负控/最终产品编译有限接受；Socrates独立核测试范围，不把STATIC当新执行。R1原生未做，PR含实际两src及测试，不只交文案。
无WINDOW判定，N/T不适用。票面正文已真实2/3（+2），180字结论已发；14张前述适配票主PR都已有src，未把本票或旧draft当整体验收。NAS可用，topic正常同步；main仍`cb449b38`且HEAD=origin/main，不合并、不推main。

清理仅本轮自有范围：两轮PR417各仅轻量result，5首轮CLR各仅result/compile/test log，3份scratch已清。`etgm-541-tests`在移交两test后已clean、无local；核绝对路径/祖先与后代无重解析、本人owner、无进程消费者后正常git worktree remove，实际不存在。产品`etgm-541-audit`为本文提交前活跃候选，结算后同一正常入口移除，最终结果以Issue收尾为准。
本轮API草稿目录`%TEMP%\etgm-escape-api-be2f8d1e5feb4ce3b2aa0701f5a207da`在远端回读后作一次受控清理；若拒绝保留BLOCKED，不再试。所有旧清理拒绝/local入口、他人worktree、正式插件/资源/存档/.codegraph不碰，不按旧计划续删。
