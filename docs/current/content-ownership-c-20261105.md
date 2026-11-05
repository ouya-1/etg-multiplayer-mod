# C：内容归属审计与魔眼共享供品候选

refs #464、#470。日期：2026-11-05。仅C（NPC/商店）；A元进度、B模式、D房间秘密未完成。完整45行矩阵、wiki及原版逐项证据在[#464](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/464)，不复制第二套长表。

魔眼产品候选`14e34f75`已通过每提交安全检查、正常推主题分支并核tip，开放draft [PR479](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/479)。本记录后续修改只补交付/来源，不改变该产品或169验证输入；Issue静态2/4（本轮+0），N1/N2未勾。

## 当前裁定

- 魔眼#464：全队共享供品、回写各自存档，原生入口支持，主机裁决后广播。主机个人旧六位初始化共享配方；合法checkpoint沿自身mask；客机旧档不并入/覆盖。新成功供品记在场账号，未完成时保各自旧位加实际新位。六枪仅给最后交互者，完成时在场账号的同名六位全清（包括旧位），其他进度不动。离线账号不追改，晚加入快照不写个人flags。**未验证，需实机并先备份存档**。
- 老者#470：网络合作沿原生拒赠，不全局改GameType；单人仍原生赠物。另分支`be1eab69`、draft [PR472](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/472)，2/3；本分支不携带该实现。其NPC96项及编译不代替正常房间放置、真实FSM/Harmony/UI。
- 醉汉实际FSM会写个人CREST已读旗标，前轮“不记录”已纠正；不复制别人的剧情已读。普通买偷/付款/神龛预约仍#10，Bello开枪#442、提示#375，不重复建票。
- 45行分类为既定24、沿原生14、缺证4、本轮已定2、原版字面不适用1，不是功能完成率。普通Boss房“三选一装备”并不存在；鼠捷径商人的免费枪沿#10，不造入口。

## 魔眼原生边界与实现

原生事实源只读：`decompiled/BeholsterShrineController.cs:133` NeedsGun；`:175` SetFlagForID后即刷新显示；`:204` DoShrineEffect；`:232`恰六种时`:234`给交互者六枪并启动原生协程，`:259`仅未满才毁当前枪。`:263`协程即时音效，0.5秒后首清、随后五次0.2秒逐位清零。`GameStatsManager.cs:22/:450`说明六位可持久化，但SetFlag本身不是即时磁盘Save。

- `src/EtgMultiplayerShrines.cs:240`只替换Beholster NeedsGun、DoShrineEffect和UpdateSpriteVisibility内六位读取；获准执行用共享mask加本次位，完成实例独立视觉mask随原生协程清位，不瞬间熄灭。不复制发枪/毁枪算法，不压空再重开交互者原生协程。
- `src/EtgMultiplayerShrines.cs:1111`先装合法checkpoint，否则主机一次从真实m_flags初始化，不新增全局GetFlag/SetFlag钩子。只读Recipe不写个人进度；真正非执行者由原事务结果镜像一次，自己已原生写入则不重写/重开。
- `src/EtgMultiplayerShrineRules.cs:263`的0x97由22扩31字节，附mask/revision/completedRevision；完成commit清共享mask并保完成版本。Recipe走现有RetainShrineDelivery和每tick4次发送预算。`ShrineMeta`磁盘格式不改。
- `src/EtgMultiplayerShrineTransactions.cs:902`沿原观众和去重区分Granted、自己已执行、repeat与晚加入。真实失败保已发生副作用，不伪造回滚。完成后迟到普通供品不能复活个人位。
- 候选从`ee907c3e`独立worktree实现；原168已编译，但新PR478占168，21:37确认主树干净/无EtG后改为**169**。与151、PR478不兼容，不能混跑；不向main推送或合并。

独立静态复核接受S2，并撤回“checkpoint旧包可复活”初判：真实0x97外层已有epoch/wire/floor验证，continuation提高epoch；恢复context在加载前安装，同epoch裸包重置不是生产可达路径。不为此添加generation guard，不改变存档结构。

## 验证记录

只在同次确认主树tracked干净、无EtG时编辑/验证。主树21:01–21:33期间他人夹具在办/双端游戏交替出现，本轮转只读及Issue；此前完成的合法离线结果不改写。

| 输入 | 实际结果 | 证据边界 |
| --- | --- | --- |
| r1 | PlanOnly/full compile通过；事务159项7FAIL | Recipe直发破坏原预算/观众，两个旧case缺配方输入；旧失败保留 |
| r2 / r3 / r4 | 159/0、162/0、165/0 | 修发送预算/输入，补完成视觉、slot0、迟到供品/恢复及各自旧位 |
| 168独立PlanOnly/全编译 | exit0；389源/63PNG/18引用，0错误、73既有警告 | 开放工具PR417显式SourceDirectory，本树构建规则/资源无差异；不执行游戏 |
| 168独立事务 | 编译/测试exit0，165项0失败 | 实际Harmony，Unity/成本/协程/存档/transport均替身；夹具revision241，不冒称168 |
| 168独立Cecil | csc/checker exit0，31项0失败 | 只读真实程序集与候选DLL，核六位/六枪/未满毁枪、协程owner/yield、安装/dispatch与revision168 |
| 169独立最终重验 | PlanOnly、全编译exit0（389源/63PNG/18引用，73既有警告）；事务165/0；Cecil31/0，编译/执行exit0 | 以169重新生成独占输入/输出，不把168结果改称169；原生与持久化仍未验 |

168最小结果位于`%TEMP%`，目录分别为`etgm-464-final-20261105-205333-23528fa2b3d54695ac78ff9e8df70771-plan`、`etgm-464-final-20261105-205448-b64789c5edbd45d7b131f1e35429bdc2-compile`、`etgm-464-final-20261105-205604-68bb069c6f00462a938c4a9a42fbd629-tests`及`etgm-464-final-20261105-205630-fde09bc321414059a7feec36b0b05961-native-contract`。Cecil的compile.log未生成，只记录真实exit0，不虚构warning计数。原始IL和游戏程序集不入Git。

重验命令使用PowerShell7/no-profile：开放工具`..\etgm-414-audit\tools\build_review_candidate.ps1`先PlanOnly再RetainCandidate，两次均显式本树src、全新TEMP输出；`tests/test_shrine_transactions.ps1 -Out <独占目录>`；Cecil checker参数为真实游戏程序集、私有DLL、TEMP证据路径、期望revision169。旧identity/review哈希入口不运行。

最终169输出前缀`%TEMP%/etgm-464-p169-20261105-213936-f527b5b7`：`-plan`、`-compile`、`-tests`中各有result.json，`-cecil`有IL/exe，前缀目录留命令日志。唯一当前审查候选为`-compile/EtgMultiplayerMod.dll`；168与r1 DLL已过时但因清理阻断仍留。每项前和最终均核主树tracked=0、EtG=0；独立静态接受产品/文档边界，9个明确路径提交，不推main。

## 尚未验收与移交

#464静态S1/S2为2/4；N1/N2仍须后续授权窗口先备份各自存档，正常交互验证不同旧供品、实际枪/六枪归属、原生清零及退出重进个人档。当前未实机、未联机、未写/复制/迁移玩家存档、未部署，未用WINDOW，N/T不适用。候选和编译不是持久化验收。

- Winchester付款/临时枪用TalkingPlayer；ArtfulDodgerRoomController写当前进程成绩并生成世界箱，不把箱内容绑定付款者。Gunsling遍历本进程AllPlayers，Manservantes后续礼物用当前TalkingPlayer而非强绑原付款人。跨端参与、各账号成绩、唯一结果与实际领取仍#10 C-R5缺证；时钟/镜头交适配性，不新综合协议。
- Dice源码先立即累加，再判次数≥2且到过Forge；wiki“三次”不能由计数延迟解释。Sorceress另有解锁路径；冲突保附录，不改原生数值、不建新解锁票。
- HealthArmorSwap有完整个人消费者：`GameUIHeartController.cs:522`按associatedPlayer换心甲图；`HealthPickup.cs:102/:165/:194/:209`按实际玩家互换心/甲拾取收益，不是无效字段。此前两个shared_auto样本未读到启用实例，本轮只读UnityPy追加shared_base（79对象）、dungeon_scene（4106）、encounters_base（3）仍零匹配；不证明全游戏不存在，实际放置仍缺证，不新增Unknown防护或内容票。

## 清理

构建工具已清scratch。r1–r4测试exe/依赖删除在CreateProcess前被策略拒绝，未执行、不换方式重试；其他最终测试/IL输出及旧DLL仍留，记BLOCKED。之后只读核9个具名TEMP目录均在TEMP内、当前用户所有、祖先/后代无重解析、无消费者；不等于删除成功，不统计回收量。

169新生成的5个输出目录也完成同项只读检查，无重解析/消费者；只把当前DLL、result及命令日志视为必要输入/证据。测试exe、依赖副本与原始IL可再生，尚未删除，按既有策略拒绝保留BLOCKED，不以换目录重试删除。

两审计worktree带历史tracked local，唯一prune_local仍要求已取消的ApprovePlanSha256，回收BLOCKED；不用git worktree remove旁路或手删local。留必要源码/轻量结果及活跃候选，未完成清理不改变功能判定。
