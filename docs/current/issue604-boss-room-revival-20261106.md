# #604 Boss原免费同房复活

## 原实现基线与子范围（历史）

Issue [#604](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/604)，实际[PR605](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/605) open/unmerged，候选`fix/604-boss-room-revival`，main `c06c8a0c`。正常本地合开放#588/PR593 `1913f3b9`（含#579/#548）到`ea0ff0a8`，不是Gitea合PR或推main。协议199/0.199.0，避#588的197及#595在途198；无新opcode/包长，原0x60 byte51 type5=Boss。主树他人小怪/Boss量具不碰，不把其新main结果算本票。

## 当前整合（2026-11-11）

在PR777的main `9008f388`上正常合入原PR605 head `f9680ecf`，prepared `33d3f0a8`；再与接受PR778的`3b71e8ce`正常合成，保留双方祖先与个人菜单安装/readiness本人pauseLock；产品沿用Boss第一主奖励台原落地/Forge原点救同房同层已连接倒地成员全体，异房不救，不改#588同层最近单目标规则。保Chest/Past/Hell/Rat/额外台/Master排除、本人完整ResurrectFromBossKill IEnumerator尾及原满血/Robot6甲，Restore(false)不走普通恢复。typed Boss=5，普通0/Cookie1/Hero2/Chest3/4保留；协议顺延253/0.253.0，保249–252及最新主线语义。

保真实WorldLoot三安装语句AST投影、真实Harmony三个替身目标和Cecil五接点分列；受检候选`2aebe5ab`，产品合成`6eea2c6d`。独立固定脚本一次九命令：full446源/63PNG/18refs编译0、0错误73警告；Boss正78/0，四单源负控78/2（房）、78/27（kind）、78/3（普通恢复尾）、78/4（漏安装）。测试均编译0，正运行0/负运行1、正常SUMMARY并命中目标FAIL；Harmony正3/漏安装2个fake靶，Cecil5仅metadata/真实transpiler，不冒游戏体执行。新组合兼容Chest137/0、Hero1428/0、Cookie80/0；取消仍source-only，Cookie日志没有waited字段不补造。

独立Opus分核：六源支持同房同层倒地集合、Boss5本人消费者、Restore(false)/完整IEnumerator外壳与新清理流程；另一路亲核checks及八rawlogs的真实退出/目标FAIL/SUMMARY，full由产品核验者亲读结果。原入口另三源核：原RoomHandler第一三参Spawn是首主台、第二GameType读仅Forge短路可达；Past/Hell/Rat/Chest早return在前，额外/Master默认ReturnFlag=false不提交复活（字段读回调仍可调用，不说完全无调用）。该结论仅反编译源码次序，不代原IL标签/栈或实机时序。main实际Git比较相对PR778：Menu/PersonalPause空diff、Reconnect只两处ClearBossRevival、WorldLoot只bossClear变量与三安装，不宣称整库/全部旧hook实测。

证据在TEMP `etgm-triage-20261110/integrated-604-r1`、`etgm-integrated-604-build-r1/result.json`和各`etgm604-integrated-*-r1/result.json`。checks绑定同HEAD/clean、完整argv/timeouts/退出；full180000ms/compile150s，八测试各120000ms、outer600000ms。八CLR结果清理报告`DELETED_SCRATCH_LIGHT_EVIDENCE_RETAINED`，执行者盘点仅compile/test/result轻量文件；full按Retain保当前DLL。清理安全仅runner来源、非verifier独立盘面核。原runner缺leaf owner/全名单预检/ExecutablePath消费者已独立核，仅补本轮新产物精确清理；旧拒绝/local不处理。

当前进度：已勾 2/3（本轮 +0）；R1原生四端未验，旧78/0、59/0、full393/失败/BLOCKED保历史，不拿新结果洗绿。检查无待修问题后按用户规则合PR关功能票，不补勾。未游戏/Steam、实机、WINDOW、部署或发行。

## 旧收尾（2026-11-07，历史结果保留）

本轮从原PR605 `c1494748`接续，只补两份测试和本专题/短状态，**产品源码与协议199未改**；main只读对照`fb92a9be`，产品`707be705`协议155未部署，不把其它开放PR算作已合入。用户要求“手上的搞完可以停了”，本轮交付后停止，不再开新项。当前进度：已勾 2/3（本轮 +0）；S1/S2保留，R1原生四端未验。

- `tests/test_boss_revival.ps1`从真实`InstallWorldLootHooks`抽取`hooks/bossClear`声明及三条安装语句；`tests/BossRevivalTests.cs`使用真实Harmony安装到三个替身目标。原fake外壳不再直接调用产品callback，而是执行原形状的Secondary读取和StartCoroutine，由产品transpiler接管。完整BossRevival与原Lifecycle成员继续直接编译/提取，不复制实现冒产品。
- 独立执行者Hooke：正向`compileExit=0/testExit=0`，**78项/0失败**，`HARMONY_TARGETS patched=3`；Cecil仅读游戏程序集的三方法五接点仍另列。编译/测试子进程均EXITED、waited/drained。正向runner因清理检查`OUTPUT_HAS_LIVE_CONSUMER`返回1，**不能把整个runner写成通过**。
- 单一`drop-installation`负控仅省略房奖励安装语句，`mutationCount=1/compileExit=0/testExit=1`，**78项/4失败**：安装数量、首台标记、落地复活、Forge提交；Harmony为2，原Cecil仍5。没有harness异常，说明仅查原IL存在不足以发现漏安装。负控wrapper未单独取得退出码，不补造；负控scratch实际自清。
- 独立Lagrange仅LIMITED STATIC及结果回读，未执行测试。其“正断言会遮蔽负控”意见已撤回：Check只累计失败并打印，目标FAIL确实出现在日志。没有发现新的产品缺陷，不因审查猜测加guard或改产品。
- **证据边界**：安装是WorldLoot三语句AST投影，不是完整安装方法运行；RoomHandler、PlayerController、RewardPedestal及其iterator、健康/位置/输入/调度仍是替身。没有运行Dungeon的原StartCoroutine、原落地动画/物理/完整副作用。Cecil是另一条metadata→产品transpiler路径，不是游戏Harmony实装。旧最终产品构建与父兼容已结束，本轮未重跑；未实机/部署/改存档，未用WINDOW，N/T不适用。

本轮轻量结果各为下列目录的`result.json`、`compile.log`、`test.log`：

- 正向：`%TEMP%/etgm604-harmony-none-20261107-161755-34c94737bf38425ab14420b3dd7f2658`。清理BLOCKED，生成源/EXE/依赖留原地，不重试或换入口；这不改变78/0，也不证明清理通过。
- 负控：`%TEMP%/etgm604-harmony-drop-installation-20261107-161755-39180f55460547d69749fe3864a22571`。使用首次登记的新目录，独立执行一次；scratch自清，只留轻量结果。不是重跑或绕过正向目录的拒绝。

测试/矩阵提交`c2af9f1a`已逐待推安全检查并正常推原topic，PR605回读head一致且open/unmerged，不建新的文档PR冒产品。随后本轮新树`../etgm-604-harmony-audit`清理在绝对路径及重解析检查后，因owner与父目录比较不一致触发`WORKTREE_OWNER_MISMATCH`；后续消费者检查和worktree remove未执行。目录保留，记CLEANUP-BLOCKED，不放宽条件或换方式重试；本补只记录事实。所有旧清理拒绝原样保留，不触原604-tests或其它旧目录。收尾后按用户要求停止，不新增任务。

## 八项判定

1. wiki [Co-op](https://enterthegungeon.wiki.gg/wiki/Co-op)经Reader实际200，只作三种复活/满血索引。wiki说“击败任意Boss立即复活”，源码不是全Boss即时：`decompiled/Dungeonator/RoomHandler.cs:1397` Past/Hell/Rat提前return，`:1428`实际Chest奖励早return，`:1436`奖励台prefab存在才进入；普通`:1446/:1458`仅第一主台标ReturnCoopPlayerOnLand，`RewardPedestal.cs:206`完整原动画/落地/重叠尾才`:208`复活。Forge`:1477/:1482`在独立原分支直接恢复，不等台。保原差异，不按wiki扩大范围。
2. 原版同屏同房、唯一死亡伙伴。四进程Primary本人、remote展示不是真PlayerController；即使同步原恢复，也需决定独立探索该Boss只救本房还是全层。
3. main `CommitCoopRevival`原caller只普通救援/楼层携带；WorldLoot BossRewardPrefix只记房。Pedestal`:142`不跑SpawnBehavior_CR，`:148`关Return标记。普通host单人COOP gate永不成立，不能拿通用救援当Boss免费复活。全层救会让异房死亡白拿该Boss的免费结算。
4. A同房当前同层已连接倒地者全救（采用），需type5但不新包；A全层全救（不采用），改独立探索功劳归属。仅最近一人会缩掉多个本房倒地者共同免费结算，不采用。
5. A房内免费事件+B个人完整原恢复；只救来源房倒地者，活人不另加血/奖励。原第一主台落地/Forge点提交，不提前清Boss/强开门/强杀或额外发奖；Chest早return、额外台/Master/Past/Hell/Rat保持原不触发本票。
6. `src/EtgMultiplayerBossRevival.cs:18`同时用于首台标资格、落地提交、Forge提交，直接按life.anchor房、连接/currentfloor/down过滤；原Commit死亡序号/去重保。WorldLoot精准首三参Spawn返回后标首台，第二CurrentGameType读点是原Forge短路后、Master之前，仅该局部返回Single避旧Secondary体，不改全局GameType。SpawnBehavior_CR.MoveNext唯一Return字段消费原时点。owner真实ResurrectFromBossKill外壳，Secondary仅本票owner scope本人，唯一StartCoroutine捕获完整IEnumerator；原CR复用父Cookie的other/HUD适配。满血/Robot6/clip/ForceBlank5/.5/碰撞/input原体保，尾Restore(false)不普通1HP2甲。type5实际owner报告不down才Alive，不按0.75秒冒原动画完成；pending不误全灭。
7. 原Cecil只读核RoomHandler两个gameType、RewardPedestal唯一Return字段、ResurrectFromBossKill唯一Secondary与StartCoroutine，共本票五接点；真实caller及原reward顺序应独立复核。楼层、recovery、rebind、clear/session只停自有routine并现役Restore，原终于清DeadFlags/IsVulnerable=true，不StopAll、不增加新guard/catch/哈希/身份回执。方法复用都是真多点调用，不拆单次helper。
8. R1未做：自然同房1/2/3倒地/主客轮换、异房/掉线/currentfloor；第一主台vs额外/Master、Forge原点、Chest早return/Past/Hell/Rat；真实动画/clip/位置/满血/Robot6/清弹/输入碰撞、重复、新death、取消换层。时间STRICT，未用WINDOW，N/T不适用。编译/Cecil/fake不代原生。

## 死亡族矩阵（2026-11-07复核）

以下18项的主判定为**A10/B8/C0/D0**，不是验收分母或完成率；共享事件中的个人恢复仍按本人执行。未标PR的产品锚点指main `fb92a9be`，标PR的指对应开放分支，不能混称main已支持。API初次列表182开放Issue/132开放PR，收尾重新全分页为183/133、3里程碑；指定复活票正文/评论及对应PR评论已核。没有新建产品票。

本轮wiki [Co-op](https://enterthegungeon.wiki.gg/wiki/Co-op)直接raw为403、Reader为200，只作幽灵和三种复活索引。页面“任意Boss立即复活”与原RoomHandler/奖励台时点不符，以原源码为准；原版掉装备/ghost blank也不能覆盖用户P1–P8定制。

| 机制 | 原版行为与假设（decompiled只读） | 判定、实际实现与缺证 |
| --- | --- | --- |
| 普通倒地/全灭 | `PlayerController.cs:4458`只用唯一other是否活着决定结束 | **A**：`EtgMultiplayerLifecycle.cs:206`接普通死亡，CoopTeamWiped按联网成员；已有#6，不重写整条死亡 |
| 普通救援/坑复位 | `PlayerController.cs:2495`原复活满血，`:5929`原坑恢复；不能混成所有救援满血 | **A**：Lifecycle既有3秒/2.5范围、1HP或至少2甲；`EtgMultiplayerLifecycle.cs:856`/#413保安全落点，不拿Boss恢复替换普通救援 |
| 幽灵同体/免伤/灰色 | `PlayerController.cs:4664`原ghost字段与模型选择不等于用户同体方案 | **B**：#481/PR484，`EtgMultiplayerGhostForm.cs:24`等实际形态/速度冻结；原生像素未验 |
| 幽灵输入 | `PlayerController.cs:8086`原射击/道具键会转ghost blank | **B**：#469/PR471，`EtgMultiplayerGhostInput.cs:9`真实入口阻断；不恢复用户禁止的blank/主动 |
| 幽灵探索/尸体救援地图 | `PlayerController.cs:4672`原碰撞、`Minimap.cs:469`本地两人列表 | **A**：#473/PR478，活人探索并集、固定尸体救援锚；`EtgMultiplayerGhostExploration.cs:30`及`EtgMultiplayerGhostCorpses.cs:29`，本地/远端双标不等于仅一张地图点 |
| 幽灵非致死灰弹 | `PlayerController.cs:8086`原版不是该射击能力 | **B**：用户P4，#487/PR499，`EtgMultiplayerGhostShots.cs:48`与最终伤害门实码；无击杀归属，不据此给普通玩家复仇信用 |
| 幽灵换层/重连/全灭 | `PlayerController.cs:4664`只本地ghost，无联网恢复状态 | **A**：#501/PR507，`EtgMultiplayerLifecycle.cs:1587`结束旧episode，重连仍按hostDown，timeout不免费救起；S1–S5都有实码，S0/PR468明确只设计 |
| Number 2孤军增益 | `PlayerStats.cs:416`单人或Primary死被当作“只剩本人” | **B**：#517/PR518，`EtgMultiplayerNumberTwo.cs:13`按其余连接成员全down/原synergy；保原stat循环与数值，2/3非实机 |
| Clone回起始路线 | `PlayerController.cs:3872`等待唯一other死 | **A**：#521/PR526，`EtgMultiplayerClone.cs:24`全灭选一个waiting，`:121`只该owner消费；2/3，协议177候选 |
| 枪魂私人尸包 | `PlayerController.cs:5226`本人掉落/回取，不是共享奖励 | **B**：#558/PR561，`EtgMultiplayerGunSoulPile.cs:28`不进公共托管；2/3，只此包，不冒完整世界reset |
| 枪魂世界倒转/篝火 | `PlayerController.cs:4413`唯一ghost伙伴决定重置 | **A**：#564/PR577，`EtgMultiplayerGunSoulReset.cs:72`与真实World/Bonfire消费者；2/3，协议192候选，不重复立项 |
| Pig/圣君坎豁免 | `PlayerController.cs:4843`本人真实伙伴，原死亡演出共享暂停 | **A**：#579/PR584，`EtgMultiplayerHeroSacrifice.cs:34`主机最后接纳倒地者本人资格，原恢复演出；2/3，协议195候选 |
| 友情饼 | `HealPlayerItem.cs:84`唯一other复活 | **A**：#548/PR553，`EtgMultiplayerFriendshipCookie.cs:28`同层已连接最近一位、等距小slot，原满血恢复；2/3，不全队免费救 |
| 单箱复活 | `Chest.cs:973`一箱只返回唯一死者 | **A**：#588/PR593，`EtgMultiplayerChestRevival.cs:29`一箱最近一人、保普通0.7秒/破箱差异；2/3，协议197候选 |
| Boss免费复活 | `RoomHandler.cs:1458`首台、`:1477`Forge，`RewardPedestal.cs:206`落地尾 | **A**：#604/PR605，`EtgMultiplayerBossRevival.cs:18`同房集合；本轮加强三处真实Harmony替身入口，仍2/3 |
| 普通永久死亡统计 | `PlayerController.cs:5096`最终死亡写本人档 | **B**：#486/PR496，`EtgMultiplayerScoreboard.cs:1196`只本人普通最终失败一次；2/4，不拿普通倒地/Past成就替代 |
| Ration致命救命 | `PlayerController.cs:4278`当前主动是Ration才UseItem；`RationItem.cs:9`本人治疗 | **B**：本人原机制，不因四个进程就新增全队消耗/共享治疗规则；本轮未证明完整网络使用链 |
| PoweredByRevenge延死 | `PlayerController.cs:4272`先补0.5，`:4340`本人3秒/本人OnKilledEnemy，`:4369`失败致命，`:4374`成功满血 | **B**：原样本人归属，不能改成队友杀敌也救我。没有独立票/PR；远端真实击杀信用是否抵达该原事件仍未证，归既有#6同步范围，不造新的全队规则 |

交叉未覆盖项单列，不纳上面18项为已适配：

- **BulletVeil帷幕**：`BulletVeilController.cs:40`原唯一other复活/清火毒，`:134`EndTimes世界输入，`WarpPointHandler.cs:108`原回调/等待/目的地及唯一活other合流。main与#614/PR644、内容PR703没有专门接点，两个owner已定向确认。需要把队伍参与/合流与整段终局一起实现，不能只塞一个复活callback就声称完成；本轮没有新票/空PR/产品改动，用户要求收尾停下后不继续探索。
- **Pilot飞船与Past死亡**：`PlayerSpaceshipController.cs:114`不调普通Die、`:154`恢复也不同；`PilotPastController.cs:269`有两名原角色复活。#619/PR644有场景实码但不因此声称四席死亡/复活已验。普通Die的Past成就`:4463`在原终局判断前，飞船`:120`却在原无人存活门内；保#6既有移交，不能套#486统一处理。
- **逃房与钻头交叉**：#541/PR544已有`EtgMultiplayerEscapeWorld.cs`保护留守世界；#476/PR477已有共享钻头房/原箱往返实码，0/4未验。wiki提钻头死亡软锁是覆盖提示，不是本轮实测复现，不凭提示重开重复票。

## 原验证与交付（2026-11-06，历史结果保留）

当前进度：已勾2/3（本轮+2）。S1 LIMITED STATIC经独立Copernicus接受真实来源/同房集合/完整恢复，S2 BUILD/CLR/PR最终产品与有效负控成立；R1原生四端未做，不以源码/编译/fake/统计代验收。候选不包含已证伪#598的44行，#598已撤并保0/3纠错，不算新产品。

首产品`fb3aa982`已安全检查并正常推PR605，12本票路径、11src215增9删/新Boss179行（PR还含合法父依赖）。Planck独立唯一合法PR417工具c9be5d38：Plan `%TEMP%/etgm604-plan-37893a544fd14cdc929be5c2b1305fb7`、full `%TEMP%/etgm604-full-5273da26daac41339b9b0272a381dfa2`，393src/63PNG/18refs，Plan exit0未compiler/full0error73warning exit0、PID73504 waited/drained/EXITED、noRetain、scratch实际DELETED，只result。这仅编译资格，不是最终CLR/原生验收。

后续主线实际核取消原CR：PlayerController:2502/:2503设IsCurrentlyCoopReviving和revivepause，:2511/:2512尾撤；ClearDeadFlags:5106只AllInput/queuedAnimation，不清上述两项。故在本票finally新增两原tail写入，取消原0.75秒期间也不留输入锁/flag。这是实际可达取消来源而非理论guard；首full不冒已验证这两行，最终源另fresh编译与CLR。原失败/首成功结果均保留。

- 最后产品`718c547c`：Plan `%TEMP%/etgm604-final-plan-772113fa729d4f60ad322310411948dd`、full `%TEMP%/etgm604-final-full-959993bf608e4ac4a8f562a916ca7a8c`，合法同tool/393src/63PNG/18refs、Plan exit0未compiler/full0error73warning exit0、PID72708 waited/drained/EXITED/noRetain/DELETED确认，只result；其后仅test/doc，不重跑产品构建。
- Poincare测试writer两路径正常cherry-pick`7c0a38aa`，主线执行前静态纠正三夹具错误到`12005bf8`：sealed类不能声明virtual、lastRx累计超时不是timestamp、fake原routine只有两个yield不多推进。没有编造这三项运行失败，产品不改。
- 独立Planck newnone `%TEMP%/etgm604-boss-none-51f1fcd73dda4ee0b6abebe2f01d21db`：compile0/test0/59checks0fail，完整新Boss直接编译、真实Lifecycle等48+5 AST成员/原kind/Revision投影，原Cecil三方法五接点实际送产品transpiler。59中4项Floors/Reconnect/Environment/Cookie仅源码字符串判据，其他CLR/metadata；外壳fake直接调callback与原Cecil是分开的路径，无Harmony原游戏端到端。Unity/健康/碰撞/clip/输入/原FullHeal6/位置/调度/transport/scene/restore仍fake。wrapperexit0、scratch实际DELETED，轻量result/log留。
- 三单源负控实际mutation1/compile0/test1、Cecil5、wrapperexit0（成功识别负控、不当正向或原生）：drop-room-filter `%TEMP%/etgm604-boss-drop-room-filter-ac16a83e434f432189860024500163c3` 59/1，实际异房误救FAIL；drop-kind `%TEMP%/etgm604-boss-drop-kind-c5f2e86cbd8646e3bc143a72f7bfc230` 59/24，typed byte51/owner/取消真实FAIL；restore-true `%TEMP%/etgm604-boss-restore-true-fef31ed0aa634bbd9b78477e54e33256` 59/3，原尾数值被普通恢复覆盖。全部scratch实际DELETED，非编译错/异常伪负控，详细FAIL原日志保；不重跑。
- 首父兼容Cookie `%TEMP%/etgm604-cookie-compat-75c874191b1045d4bc5fd76515b146ac`、Hero `%TEMP%/etgm604-hero-compat-8e13fb65bcf44cea852a850ef82c97f4`、Chest `%TEMP%/etgm604-chest-compat-9e0e93bd9d1b403eb4024721fe09a0cd`皆compile1/test未执行0checks：新增ApplyLocal分支引用bossRevival，而旧三fixture漏该字段，非产品或负控失败。仅各fixture补1字段到`2eeeafa9`，旧三失败保、scratch已自清、不旧目录重跑；fresh父兼容另记，不计#604功能。
- fresh父兼容Hero `%TEMP%/etgm604-hero-final-compat-db6783e81aeb4c23aa5e18ef214b1c6e` compile0/test0/1418checks0fail，原父兼容独列不计本票。Cookie `%TEMP%/etgm604-cookie-final-compat-a594ac1c92fa4315a9b7d9784d88e137` compile0/test1/80-1、Chest `%TEMP%/etgm604-chest-final-compat-aa2eb31994704c4bb030aaf9bfbad00a` compile0/test1/137-2：旧fixture仍把新增合法kind5当非法、Chest仍期望197。只把非法样本升6、期望199到`426f4202`，真实旧FAIL保，不改产品；后两fresh结果另记、Hero不重跑。全部scratch已自清，无清理BLOCKED。
- 最终fresh父兼容Cookie `%TEMP%/etgm604-cookie-final2-compat-7520fb3524504b16bc015a333e32a451` compile0/test0/80checks0fail；Chest `%TEMP%/etgm604-chest-final2-compat-92e9e84d033649e3ba25392e4d3d9bc9` compile0/test0/137checks0fail、原Cecil9点。两wrapperexit0/scratchDELETED，父Hero1418/0不重跑、不计本票功能；旧失败照实保。
- Copernicus独立LIMITED STATIC接受精准第一主台/Forge原分支、唯一Return消费、anchor/floor/connected同房集合、owner完整外壳/取消尾与kind5实际消费者。缺真实Harmony实装、landing时序和原生四人是R1缺证，不因缺证加guard。主线回读全部轻量JSON/log与真实源，源码无后续变化，最终构建718c之后仅test/doc。

## 原清单

- [x] S1 LIMITED STATIC：原精确来源、四人同房规则、完整本人原恢复及离线保留经独立反驳接受。
- [x] S2 BUILD/CLR/PR：最终产品合法编译、直接新源码/真实AST CLR、原IL五接点、三有效单源负控、真实开放源码PR605。
- [ ] R1 原生四端：真实免费目标、落地/Forge时序、原数值/表现/输入碰撞与取消，未执行。

当前进度：已勾2/3（本轮+2）。保持partial/open，不合并、部署或发行；未用WINDOW，N/T不适用。

开票前458全Issue、89openPR、3里程碑全分页；#6/#10/#548/#588正文和全部唯一评论34/18/2/2已读，没有具名GiveCoopPartnerBack/ReturnCoopPlayerOnLand重复票。实现、独立静态、测试编写与命令执行分工；所有待推安全检查、明确路径commit正常topic push，不合main。

测试前各fresh直接TEMP输出登记，结束核绝对路径/owner/reparse/活消费者与依赖、只保轻量结果/必要输入，不重试#588及任何旧BLOCKED。未游戏/Steam启停、他人进程管理、Unity/Wwise原体/游戏Assembly.Load/Harmony安装/实机/部署/发行/规则资源存档配置修改。

独立审者回读none及三负控的真实JSON/log，59/0、59/1、59/24、59/3一致；failure=null仅runner异常字段，负控testExit1和全部FAIL保留，不是洗绿。执行者最后摘要误把4项source-only说成取消行为四项，实际仅Floors/Reconnect/Environment/Cookie字符串判据；本台账按实际fixture判据区分，不以摘要冒执行。两worker已结束释放读取。

收尾自有604两树及#598 API-only根已实际只读核绝对路径/owner/祖先子项无reparse/consumer0/clean及Git记录用途。随后只包含604-tests正常移除与#598 API删除的唯一请求在CreateProcess前被策略拒绝，整条未执行，命令内新核验和两个删除均未执行，记CLEANUP BLOCKED_BY_POLICY；604-tests与#598 API仍在，不重试、不拆项/换工具续删。未列该拒绝范围的604-audit另核上述安全项/已推/无local输入后正常移除，目录不存在，源码/最小证据保PR605；Issue/PR actual回读open/unmerged/2/3。

本轮604 API-only根`%TEMP%/etgm-boss-room-revival-api-da2e6351be4b4ab4b85e7020c944d4b1`的50份列表/正文/JSON已完成交付/回读，实际只读核绝对路径、owner、无reparse与consumer0后，该根单独删除请求同样CreateProcess前策略拒绝，删除与命令内新核验未执行。根仍在，BLOCKED_BY_POLICY，不重试/换入口。只doc收尾树更新该事实后正常移除的真实结果以最终Issue/PR评论记账。所有本票测试scratch已经入口实际自清，轻量result/log保留，旧#588及其他所有BLOCKED原样不碰；阻断不改2/3与原生缺证，不统计回收量。
