# B：特殊模式与隐藏内容

更新：2026-11-06。refs #570、#566、#559、#554、#504、#505、#534、#121、#332。本轮只B28 Turbo两旗，A38/C45候选与缺证、D尚未完成保留。12:11:14 fresh主树tracked0/EtG0从origin/main `7f56862d`新建`fix/570-personal-turbo-completion`，12:11:16再fresh0/0正常cherry-pick自有已审十一前置，保最新main、不改父主题。当前main/origin/main同他人`646808fe`，本票基线不冒该新产品验收。[draft PR574](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/574)实际open/unmerged/base main，十一累计路径含前置；本票三源4增3删/八路径另记，不合并/推main。

## 结论与范围

- 完整44行先行矩阵与四组归属词在[#554](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/554)正文。每行先核存在性再裁归属，六Past与Cultist到达/完成分列；矩阵不是功能完成率。
- 保现有BossRush目的地、Rainbow个人八选一、Challenge房组与Clone候选，不因旧115失败禁整个模式。现役END_TIMES Ark降级团队胜利，不能把可描述fs场景当正常过去已进入；不造新禁用UI。
- 本票仅`BOSSKILLED_DRAGUN_TURBO_MODE=10503`、`TONIC_TURBO_MODE_COMPLETE=57003`，两项均**全队共享 / 回写各自存档 / 支持 / 对象不适用**。只分享本次真正原授旗，不复制旧toggle/历史、不按客机mode/角色/存活重判，不改倍率。
- B07#559/PR563、B23#566/PR569、B28#570/PR574各2/4，仅S1/S2有限STATIC/离线/draft。#534/PR536个人菜单、#504/PR530普通22旗、#505/PR532三角色、#554/PR557 Rainbow父不重跑。B08六旗门10210写源缺证，B27个人Blessing55515与Gun Game300006分开；原44分类不倒改为通过数。

## #570当前候选与边界

- 原`AIActor.cs:2968/2970/2983/2984/3002/3004/3005`真奖励仅bound10500/19001且Turbo时10503→57003。原`GameManager.cs:455/459/461`读本机GSM.isTurboMode，不证全mode同步。wiki Turbo Mode raw403/Reader200，原免费Tonic入口实物FSM1704034995991902809的ToggleTurboMode=true，其它modefalse；不执行该方法。
- 真CrisisStone EncounterTrackable id-1979530789884255966单prereq type4/10503/true，原10503→成就63已独立只读核。57003没有直接原成就case；fixture achievements只是通用SetFlag副作用替身，不冒每旗有平台成就。
- 12:11:17同次fresh0/0三产品源4增3删：有限集合只+两旗与191/0.191.0，原source/hook/transpiler/consumer、20B E9/12B EA、固定观众/ACK、三角色与父模式位保持。无新if/guard/helper/trycatch/engine/存档结构。
- 12:13:06/12:14:04各fresh0/0三tests首稿；完整父239+49，实际CLR12:26:31 `PASS_OFFLINE_NOT_NATIVE`、compile/test0、**288/0**；真实Cecil12:26:40 compile/test0、**44/0**。FakeActor原门/两枪龙三写、本人不同toggle/旧旗、重复/换层/ACK/晚加入/offline/五负控均替身；IL只ReadAssembly原模块/唯一191候选。独立首稿父回归/计数/+4/+6索引核过，不加理论guard、不重跑旧父。
- 四新根`etgm-570-p191-20261106-1216-{plan,full,tests,il}-r1`，Plan12:23:41/full12:25:06/CLR12:26:31/IL12:26:40各fresh主树tracked0/EtG0首次结束；Plan tool0/ok/390源63PNG18引用/ran=false仅输入AST，full tool/compiler0、73224自然EXITED/drained、0诊断73旧警告，唯一191TEMP候选未部署。只绝对PR417现役工具/本票src；主树Rat/Meters在办及EtG忙曾只读，未改他人文件。S2有限离线/draft已交，N1/N2未验；未用WINDOW。
- 主线程12:27:20回读原JSON/log，源/测试不改。12:26:56核四新根绝对TEMP/全部祖先与子项reparse0/本人owner/消费者0；Plan/full scratch入口自清，tests/il明确文件清理请求启动前被策略整体拒绝、实际未删，不换法。保唯一191候选/轻证及拒绝残留，不碰旧TEMP/local/正式资源，不统计身份/hash/回收量。
- 12:29:05八路径暂存、12:29:08本票提交`a261125a`、12:29:11主题push各fresh主树0/EtG0；index、十一前置及本票commit逐个安全检查通过，远端topic一致。PR574回读open/draft/unmerged/base main与十一累计路径；#570正文2/4（本轮+1）及189字评论已回读。无本票UNSYNCED，不代推main/合并/关票/Release；12:30:16仅收口现有两文档，不新增验收。
- B27补事实：55515只有原BestActivePlayer.CharacterUsesRandomGuns门，当前11bundle直接字段/prereq/packedFSM未找到消费者，不作完整不存在证明；Gunther实物Mask_Gun的前置是300006，原Dungeon.FloorCleared1504/1506按本地各玩家Blessing调平台成就→PlatformInterface73/335/340写300006。不能把同步55515冒Gunther/成就已修，也不能复制主机个人Blessing给全队。

## #566已交候选与边界（不重跑）

- wiki Challenge Mode直连403/Reader200：挑战通关开Double/Chaos，30失败也是Chaos另一入口。原`Dungeonator/Dungeon.cs:1410/1412/1461/1463/1464/1465/1467`仅普通override/Forge/ACTIVE时56515→56530，Mega再56525；`AIActor.cs:3187/3200/3207/3212`合格最后Boss才调用，不是每房/descriptor。ForceStop只清modifier、OnDestroy才清ACTIVE，原条件不改。
- UnityPy1.25.4仅内存核真实ChaosBullets EncounterTrackable id7147796108926445025单prerequisite type4/56530/requireFlag1。原56515 SetFlag→HandleFlagAchievements1282/1283同名挑战成就；不冒直接foreach调用次数/平台或逐字节等价。独立补核该原数据后S1有限STATIC接受；S2真实离线/draft已交，2/4，N1/N2真实消费/落盘仍未验。
- 11:29:47同次fresh0/0三产品源5增3删：集合只+三旗、原FloorCleared就近两行安装已有transpiler、候选190/0.190.0。20B E9/12B EA、原host写后固定观众/本人消费/ACK不改，无Start/GSM全writer钩子/source/helper/guard。原统计/Beetle等后段不重放。
- 11:41:06/11:42:29各fresh0/0写三tests，完整父188回归+51。实际CLR11:48:06→07 `PASS_OFFLINE_NOT_NATIVE`、compile/test/outer0、**239/0**；原Cecil11:48:14 compile/test/outer0、**39/0**，仅读原模块/唯一190候选。显式FakeFloor普通/Mega门/顺序、三本人历史/不同本地mode、重复/换层/ACK/晚加入、4负控/offline/未patch30attempt只为替身；真实Unity/source资格/运输/成就/落盘未验。
- 四新根为`etgm-566-p190-20261106-1144-{plan,full,tests,il}-r1`，首次Plan11:45:19→46:36 outer0/ok/390源63PNG18引用/ran=false；full11:46:42 compiler54376自然EXITED/0/drained、0错误73旧警告，唯一190TEMP候选保留未部署。只绝对PR417现役工具、本票src；Plan/full scratch自清，不重跑#559或已结束阶段。
- 静态332/41及item+5三意见已独立按真正括号/指令索引撤回：新CLR51、新IL7在foreach闭158后，item126/021C的+4字段130/022C、+5ldc2/+6bne正确。不改正确产品/测试/guard。消息到达前CLR/IL已结束，早先未见新根/尚未执行说法已纠正，未再启动“首次”或重跑。主线程11:50:35回读原证据，S2有限离线/draft已交，N1/N2未验；未用WINDOW。
- 执行器原fresh门为Plan11:45:19.245/full11:46:42.277/CLR11:48:06.586/IL11:48:14.039，各main tracked0/EtG0；独立只读原JSON/log239/39零失败与唯一190候选已认可。11:50:51核四根绝对TEMP/全部祖先与子项reparse0/本人owner/消费者0；11:51:03无本轮helper。Plan/full scratch自清，tests/il明确文件清理一次请求被执行策略整体拒绝、实际未删，不换法。保候选/轻证及拒绝残留，不碰旧TEMP/local/正式资源。独立核验额外计算身份hash偏差不用于断言/验收/报告，已要求停止，不新增身份回执。
- 11:52:28八路径暂存、11:53:04本票提交`843bc860`、11:53:07主题push各fresh主树0/EtG0；index、九前置与本票commit逐个安全检查通过，topic远端一致。PR569实际回读open/draft/unmerged/base main及十一累计路径；#566正文2/4（本轮+1）与192字评论回读。无本票UNSYNCED，不代推main/合并/关票/Release；11:54:19仅收口两当前文档，不新增验收。
- B08资源补证：shared_auto_002真实电梯六条含superbossrush/30021；shared_auto_001 Sherpa FSM原30021false→六旗10190/10220/10210/10400/19000/19700全true→30021true。但10210未找到当前C#/11bundle正常writer，BlocknerMiniboss实为10601；不当完整不可达证明、不改原门/开模式/新票。Infinilich终点两旗+10存在，client generic反射可达，不能沿普通枪龙不跑iterator说法。

## #559既有候选与原事实（不重跑）

- wiki [Boss Rush](https://enterthegungeon.wiki.gg/wiki/Boss_Rush?action=raw)和[Bracket Key](https://enterthegungeon.wiki.gg/wiki/Bracket_Key?action=raw)直连403、Reader正文200；原`DraGunDeathController.cs:163/166/167/175`与`AdvancedDraGunDeathController.cs:187/190/191/199`真正MoveNext仅mode2时按30022→19700→胜利调用，mode3 Super不授本票。
- 只读原IL门分别`06C4→bne.un077E`、`0E82→bne.un0F3C`，不是更早UI beq。UnityPy1.25.4仅内存读取真实BracketKey资源id439：FLAG类型4、saveFlag30022/requireFlag1；Damage150/cooldown325/PreventsReinforcements1与wiki一致。19700附加消费者未冒称。
- 10:43:01/03 fresh主树tracked0/EtG0新建WT并只ff自有父；10:44:44同次fresh0/0写三个产品路径4增3删，只集合追加两旗及plugin0.189.0/协议189。原两MoveNext安装、同栈transpiler、20B E9/12B EA、固定观众、本人消费/ACK和父角色条件不改，无新source/helper/guard。
- 10:46:12同次fresh0/0写三tests；10:56:15同次fresh0/0把未执行runner190改188。计划CLR188=父112+本票76，真实Cecil计划32=父27+两mode门/两顺序/client不重判5，均不是通过。独立计数169/Rainbow污染两误报已按原次序撤回，不加理论guard、不改正确主体。
- 四新独占TEMP根为`etgm-559-p189-20261106-1048-{plan,full,tests,il}-r1`。Plan10:57:12/full10:58:35、CLR11:03:50/IL11:04:12各fresh主树tracked0/EtG0首次有效执行。Plan外层0、ok/390源63PNG18引用/ran=false仅输入AST；full外层及compiler0、EXITED/drained、0错误73既有警告，唯一189候选保TEMP未部署。CLR原JSON `PASS_OFFLINE_NOT_NATIVE`/compile-test0、**188/0**；Cecil原JSON/test.log/csc-checker0、**32/0**，仅ReadAssembly原模块与唯一候选。独立只读认可原日志，不重跑Plan/full/#554。
- CLR10:59:59门EtG2在创建前停止；IL一次误选bash在进入PowerShell/根创建/工具启动前失败，随后正确绝对pwsh7按原参数只有效执行一次，不隐去shell失败或冒已结束IL重跑。主线程11:05回读原结果，独立只读核日志188/32零失败。S1/S2仅STATIC/离线/draft 2/4，N1/N2未验；此前Meters/EtG忙只读保留。交付前437Issue/70开放PR/3里程碑已分页至末，#558/561与#560/562属其它会话。原生/持久化**未验证，需实机并先备份存档**；未用WINDOW。
- 11:04:29独立核四根绝对路径/祖先与子项reparse0、owner本人、消费者0。Plan/full scratch入口自清；tests/il手工清理请求执行前被策略整体拒绝，实际未删，不换法。保唯一189候选/轻证，旧TEMP/local保护不续删；历史tracked local旧ApprovePlanSha256门BLOCKED，不worktree remove绕过。11:09:14再次fresh0/0更新这两处文档，不改测试后产品源。
- 11:10:07八路径明确暂存、11:10:22提交`6f747938`、11:10:36只推主题，各同次fresh主树tracked0/EtG0，index与待推commit安全检查通过。PR563实际回读open/draft/unmerged、base PR557主题及八路径；#559正文2/4（本轮+1）与180字结论评论已更新回读。主题远端一致，无本票UNSYNCED，不推main/合并/关票/Release。11:11:47再次fresh0/0仅收口两现有文档，不新增产品验收。

## #554已交付原事实

wiki [Rainbow Mode](https://enterthegungeon.wiki.gg/wiki/Rainbow_Mode?action=raw)直连403，[Reader正文](https://r.jina.ai/https://enterthegungeon.wiki.gg/wiki/Rainbow_Mode?action=raw)实读200描述击败High Dragun后Bowler奖杯，只作覆盖索引。

- `decompiled/DraGunDeathController.cs:78`与`decompiled/AdvancedDraGunDeathController.cs:39`是`OnDeathExplosionsCR`工厂；真正完整MoveNext末尾分别`:177`/`:201`原`IsRainbowRun`后`:179`/`:203`写57503。
- `decompiled/GameStatsManager.cs:96`排除Past/Foyer/教程，`:450`在本机旗标集合写入并触发原成就；单进程本地合作共一档不是远端账号共享。
- 客机死亡显示由表现通道管，不从普通枪龙身体死亡推57503；主机旧true仍保本次合法在场观众，不复制旧`m_flags`。

## #554已交付父候选

10:06:41.860同次fresh主树tracked0/EtG0后写三个产品路径，7增3删：

- `src/EtgMultiplayerBossFlagProgress.cs:26`有限集合只加57503；wrapper先原SetFlag正常返回，再原E9/EA固定事件时观众、去重与重发。本人消费只同名位，不改父三角色条件或原host写。
- `src/EtgMultiplayerMod.cs:1466`就近给两个真实`OnDeathExplosionsCR`的EnumeratorMoveNext装现有同栈transpiler。只替SetFlag call operand；其它同方法原写因集合未纳不发布，不patch整个GSM。
- `src/EtgMultiplayerProtocol.cs:599`候选188、plugin0.188.0避已用187；20B E9/12B EA、run/Event可靠、原保存结构及算法不变。父22/三角色能力保留，不合并别的主题。

10:08:53.219同次fresh0/0后写完整父CLR夹具与显式正常/高级假iterator、真实Cecil静读检查；10:10:20.248fresh0/0修未执行计划数字为112。尚无执行通过，不把计划数当验收。

## #554既有验证与移交

- #554 S1独立STATIC与S2离线/实际PR交付已收，仍2/4；两原MoveNext各五SetFlag只有57503入该票新增集合，不产生额外普通22旗source。枪龙先走`TryRetainStreamedBossTerminal`/`streamedDeath`视图，客机不调用完整iterator；E9消费才记本人位。#554 N1/N2保持未勾，不代真实双端/持久化。
- 只读先行矩阵含实际Challenge PR461 mode握手/房组，不说全无同步。Rainbow/Turbo续局context字段和生成覆盖仅各自窗，不证全局会话状态；纯同步移交#6/#7/#10/#14。
- Guide/Convict replay在同步MoveNext禁止三writer，Gunon直接拒ending，两者分开；Paradox内部Eevee身份与临时纹理不混，恢复纹理仍缺；Rat特殊item/奖励key/727掉落分开，保交互者付款。
- BossRush首层先后误报已独立撤回：FloorDestinationAvailable不读CurrentGameMode，加载后NativeFloorDestinationMatches才查模式，不改正确产品。原专用计分producer/入口解锁FSM未绑定，保缺证，不猜不存在。
- S2分支偏移误报已用原IL片段独立撤回：普通get_IsRainbowRun@0783后brfalse@0788，高级@0F41后@0F46，数组索引差1，+2是writer get_Instance。保正确predicate+1，未改断言/重跑；执行者IL短暂暂停解除，不当产品/测试失败。首次busy四输出未创建与后来真实执行分记。

## #554既有离线结果（不重跑）

四个事前独占TEMP根均为`etgm-554-p188-20261106-1012-{plan,full,tests,il}-r1`，不是旧父182重跑：

- PlanOnly于10:19:28同次fresh0/0首次启动，原`result.json`为ok=true，390源/63PNG/18引用、ran=false；仅输入与AST资格。实际PR417工具c9be5d38，SourceDirectory本票src，无旧hash/local入口。外层命令中断后工具自然退出/drained，父进程退出码不可得，不补记outerexit0、不重跑。
- full原结果ok=true，0错误/73既有警告；compiler于10:21:56.192启动后自然EXITED、exit0/drained=true，唯一188候选保留TEMP未部署。工具scratch已清，候选不是正式插件。
- CLR于10:23:20同次fresh0/0首次执行，原`tests-r1/result.json`为`PASS_OFFLINE_NOT_NATIVE`，compile/test exit0、**112/0**、自然退出无残留。完整产品BossFlagProgress/Protocol/Policy/ReliableStream与真实工具Harmony只patch显式actor/Bro/Statues及两个假iterator；39本票检查覆盖原终点前后、非Rainbow、主机旧true、本人历史/角色不重算、重复/换层、换绑定/晚加入/ACK和原离线路径。原Unity/source资格/transport/clock/player与成就均替身。
- 只读真实Cecil于10:23:29同次fresh0/0首次执行，`il-r1/test.log`为**27/0**、csc/checker exit0自然退出；包含两原factory→MoveNext、原条件跳转和57503 writer、候选两装配接点/有限集合与父分发/reset。真实模块仅ReadAssembly，不执行writer或Harmony patch游戏；本根实际只有test.log/空compile.log，无result.json，不补造。

主线程10:24:15/51分别回读原结果与日志，不冒独立再跑。三产品源未变，旧两静态误报撤回、不改正确断言、不追加guard。真实Unity/Harmony、正常双端/四端、前厅奖杯/退出/恢复/落盘均未验证，需实机并先备份存档。未用WINDOW。

## #554既有安全交付

10:25:58明确九路径暂存、10:27:00补最终专题暂存、10:27:02提交、10:27:15只推主题各同次fresh主树0/EtG0，index与待推commit安全检查通过。产品/三测试/三当前文档commit`4429d834`已正常同步，远端主题tip一致；PR557回读open/draft/unmerged、base PR532主题与九实际路径。两摘要/专题链接收口另作安全纯文档提交，不推main，不以PR开放当原生通过。该交付时主树HEAD/origin/main为`cb449b38`、tracked clean，无UNSYNCED；不替代本轮现场main领先事实。

## 边界与清理

每段编辑、验证、暂存、提交、推送都同次fresh核主树tracked0/EtG0，busy只读与Issue。不启停游戏/Steam/他人进程，不部署，不操作或复制存档，不执行真实Save/SetFlag/SetCharacterSpecificFlag/RegisterStatChange；**未验证，需实机并先备份存档**。PR仅open draft，不推main、不合并/关票/Release。未用WINDOW，N/T及采样间隔不适用。

四新根10:24:08独立只读核绝对路径/祖先与子项reparse0、owner本人、活跃消费者0；10:28:41终核本轮helper/exec均已自然退出。Plan/full scratch已由入口自清，保唯一188候选与最小结果。CLR/IL EXE、Harmony/Cecil工具副本删除请求被执行策略拒绝、未删，不换法重试；它们非功能输入但保BLOCKED。旧TEMP保护拒绝不换法；自有checkout materialize历史tracked local，现役prune仍旧ApprovePlanSha256门BLOCKED，不worktree remove绕过。不统计回收量/hash回执，不碰正式插件、资源、存档配置或.codegraph。
