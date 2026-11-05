# A：元进度与存档归属

更新：2026-11-06。#494候选基线`d7cb3975`，主线核到`2150b17d`（#456量具，未触本票七路径）；从已交draft PR482/496继续A30项矩阵，不从V47重做。C45项已有draft PR472/479，B/D未完成。所有PR保持open/draft，不合并、关票、发行或部署。

## 边界与事实源

- 原任务禁止游戏/Steam启停、真实存档读写/复制/迁移/删除、真实Save/SetFlag/SetCharacterSpecificFlag/RegisterStatChange执行；普通CLR替身允许。本轮编译只读程序集引用，IL只读Cecil，未运行游戏程序集。
- 主树tracked dirty或EtG运行只读/Issue。01:09:11核空闲并fetch创建`../etgm-494-audit`；产品编辑和独立执行每段同次重核main clean/EtG0。01:35:33编辑前核见EtG运行而停写，仅补读源码/资源；01:41:46重新核空闲后更新本票文档。不以旧空闲继续，不reset/rebase/覆盖他人工作。
- 主树CodeGraph优先，独立树无索引直接读。相关Issue正文/全部唯一评论核count，全状态Issue/PR/里程碑列表已分页；wiki raw403用Jina，已读角色、Frifle、Save Button、Unlocks/Achievements、Shortcuts、Ledge，不混续作条目。
- 持久化统一**未验证，需实机并先备份存档**；未用WINDOW，N/T不适用。静态/替身/编译/IL不代正常实机或磁盘结果。

## A矩阵（30项）

| ID / 子项 | 归属 / 进度 | 原生与当前合同 | 结论/剩余 |
|---|---|---|---|
| A01 全局flags | 个人 / 回写各自存档 | GameStatsManager22/450；HostCheckpointState301；#14 E14 | 既定：生成上下文不复制m_flags |
| A02 角色flags | 个人 / 回写各自存档 | GameStatsManager480/499；Past replay；#108–114 | 既定：账号/角色保真，不授所有Past |
| A03 session统计 | 个人 / 回写各自存档 | GameStatsManager422/324/201；checkpoint275；#7 | 既定：原增量与恢复不混 |
| A04 成就提示 | 个人 / 回写各自存档 | GameStatsManager465/1081；#14 | 沿原生：合法writer触发原条件 |
| A05 Boss首杀 | 全队共享 / 回写各自存档 | AIActor2970/2976/2983/3019；ReplicaLifecycle28/37 | 已定待实现：主机真实资格/实际绑定广播，Past/教程/模板及直接writer另分 |
| A06 Dragun个人条件 | 个人 / 回写各自存档 | AIActor2984–3006 | 已定待实现：Robot/Bullet/Eevee本人，Blessing/Turbo留B |
| A07 原生击杀累计 | 全队共享 / 回写各自存档 | AIActor3013；Combat1054仅mod账 | 已定待实现：资格后原1，与ProcessKill前点分开 |
| A08 mod击杀结算 | 主机权威 / 仅会话内临时 | Combat1054/1123；#436 PR437 | 既定：致命信用/世界Boss总数，不写个人永久累计 |
| A09 KillsThisRun | 个人 / 仅会话内临时 | HealthHaver741；DeathPage240/248；Lifecycle439 | 既定：旧双人页不代永久ENEMIES_KILLED |
| A10 倒地次数 | 个人 / 仅会话内临时 | PlayerController4460；Lifecycle525；#413 | 既定：救起倒地不永久+1 |
| A11 普通最终死亡 | 个人 / 回写各自存档 | PlayerController5096；#486 PR496 | 已定待实现：2/4、15行、22/0与IL10/0/full通过，普通终局主机裁决本人一次；原生/持久化未验 |
| A12 Frifle普通猎杀 | 个人 / 回写各自存档 | AIActor2970/2974；MonsterHuntProgress108；#492 | 已定待实现：1/4仅裁定；资格GUID由主机广播，各自任务/原数一次消费，不退休actor猜资格 |
| A13 石柱/领奖 | 个人 / 回写各自存档 | StatueDeath135/139最终Kali；Hunt84/59；TriggerNextMonsterHunt26/29 | 缺证：整组一次，领奖个人/5枚币实际拾取，不提前授全员 |
| A14 铁匠四材料 | 个人 / 回写各自存档 | BlacksmithDetect48；TakePickup34/70；#10 | 沿原生：交材料者推进，FSM未实机 |
| A15 机器人电视 | 个人 / 回写各自存档 | Detect72；角色flag51101 | 沿原生：交付账号，不以准入代可选验收 |
| A16 Ox跨局层数 | 个人 / 回写各自存档 | RobotArmQuest19/107；Dumbwaiter89/92 | 缺证：保5→0/Forge前置，部件归属未闭环 |
| A17 臂/气球持有 | 个人 / 仅会话内临时 | RobotArmItem74；Balloons75；Quest83 | 缺证：远端非完整PlayerController，不代销毁 |
| A18 Tailor/Tinker | 个人 / 回写各自存档 | SherpaDetect47/Take53/75；Shortcuts | 沿原生：同一内部Elevator Sherpa，付款个人，世界进入留B/D |
| A19 霸权币余额 | 个人 / 回写各自存档 | CurrencyPickup131；FourPlayerMeta22/114；#14 | 既定：只实际拾取者，不套普通coin共享 |
| A20 前厅meta库存 | 个人 / 回写各自存档 | MetaShop273/278；ShopItem630/649；#10 | 沿原生：买者本人unlock |
| A21 偷窃解锁 | 个人 / 回写各自存档 | ShopItem604/607；#10/#442 | 既定：行动者，不以仇恨广播授全队 |
| A22 角色可选/续局费 | 个人 / 回写各自存档 | 9个实际prefab，Bullet5005/Robot51101/Eevee130001/Gunslinger52000；#494 | 已定待实现：本票候选只本人继续免再次收费，正常门/5或7保持，Cultist入口留适配 |
| A23 服装/枪皮肤 | 个人 / 回写各自存档 | 7具CharacterCostumeSwapper25/112；AlternateGunShrine70 | 沿原生：本人KILLED_PAST/ALTERNATE_COSTUME；PS special恒false，FoyerCostume无实例不作绑定 |
| A24 Ledge等任务 | 个人 / 回写各自存档 | Helmet26/49–57；实际FSM28501/28505/28515/28525/28540 | 缺证收窄：首次救出+三次踢盔后再救，领奖解锁个人；完整生成/交付未闭环 |
| A25 Hector | 未裁 / 未裁 | 无已绑定具名源/FSM或可靠对象 | NO_SAMPLE：不猜Hegemony/宣称原不存在 |
| A26 六角色Past | 个人 / 回写各自存档 | Pilot284/Marine251/Guide270/Convict332/Robot265/BulletPast360 | 缺证：场景与参与者须B闭环，replay屏障保留 |
| A27 Cultist过去 | 个人 / 回写各自存档 | CoopPast96/123/124；Stats504本地P2 | 缺证：四网络席不是原P2，不因缺P2授全员 |
| A28 Infinilich终态 | 个人 / 回写各自存档 | Infinilich230/264–266/281；#99/#12 | 缺证：角色/模式/10meta分开，不统挡/统授 |
| A29 本人原槽续局 | 个人 / 回写各自存档 | SaveManager28/213/313；#480 PR482 | 已定待实现：2/4、协议173、hostA/clientB合法；结构/持久化BLOCKED |
| A30 楼层继续/永久档 | 主机权威 / 仅会话内临时 | SaveButton；GameManager1561/1574；checkpoint275/284 | 既定：主机裁决楼层边界，不回滚永久flags，不任意房间恢复 |

A分类：既定9、沿原生6、已定待实现7、缺证7、NO_SAMPLE1，合计30。A22由缺证转具名候选，分类不代功能验收。普通世界事件主机裁决后广播；无模式/对象的项不强塞B支持承诺。

## #494最小候选

采用甲：个人 / 回写各自存档 / 支持本人已保存角色继续，不重新按新选角收费。乙再次要求5/7余额让合法旧角色无法继续，不采用。原个人unlock与5/7数值不改，不向另一账号/槽授角色或进度；#480槽修复不混产品。

- 原fee链：Foyer562→577 BeginNewSession→592 PlayerCharacterChanged→flag217/226/230。CanBeSelected45–55在callback之前先按5/7拒绝；原midgame MainMenu237→GameManager1660直接Instantiate，MidGameSave114恢复stats，不重收费。
- 三恢复入口由Reconnect的client selector和HostContinuation的共用selector承接；后者用于host与client-host resume。主机成功前RestoreCheckpointNativeStats279/280替换session/saved可抹临时fee，普通client journal无该覆盖；不能称所有路径永久双扣，已证问题为余额门挡继续与普通client费用未被证明消除。
- 产品2源13增/5删（其中2行退役误导注释）：`Reconnect.cs:501/:507`恢复查找保path/非alt/Prerequisites、不要求新余额；`:537/:540`共用StartRecoveryCharacterSelection临时保存/清两个fee marker、原零delay选择、立即还原。`HostContinuation.cs:413/:425`走同一边界。两处复用，不新增一次性无意义helper。
- scope不使用长期recovery/hostSelecting latch，不新增plugin bool、callback Harmony补丁、全RegisterStatChange fence、guard/fallback/try-catch或存储字段。原OnSelectedCharacter零delay在首yield599前完成fee callback，临时两flag不改角色身份/外观、本人prerequisite或原新选角。
- `tests/test_recovery_character_cost.ps1`提取实际两个selector、RecoveredCharacterFlag与共享函数；Native建人/coroutine/fee/session/UI为替身。`RecoveryCharacterCostTests.cs`21具名控制实际执行低余额恢复、未解锁/非alt/错误path、主client与共用host selector、重复/等待/当前player/noop、标记还原、其它角色不变、正常5/7收费负控。client-host caller只静态引用，不称真实恢复生命周期已执行。
- r1实际21/0、csc/test exit0，`%TEMP%/etgm-494-p151-20261106-0115-tests-r1/result.json`。PlanOnly/full均exit0，389源/63PNG/18引用，full0错误/73既有警告；0115-compile-r1/DLL是当前唯一本票审查候选。独立命令执行已收，不重跑旧480/486/C结果，不以替身当原生持久化。
- `RecoveryCharacterCostNativeIlTests.cs`只读真实Foyer iterator/header/callback及候选IL，实际14/0、csc/checker exit0（0118-il-r1/run.log）。包装随后读不存在的compile.log返回1：csc无诊断故未建该文件，不是csc/checker失败；保留这一边界，不补造日志/回执或重跑。
- 独立静态接受S2：原selection首段不读fee marker，其它同步订阅读角色身份，9个实际flag path独立；临时标记只覆盖首yield599前的原fee callback，正常新选角不经本函数。票面2/4（本轮+1），S1/S2仅静态/替身/编译/IL；N1/N2不执行。三真实恢复生命周期、正常UI及低余额落盘均**未验证，需实机并先备份存档**。

## 其它A结果与剩余

#480产品`400aad9a`/文档tip`8c063aba`，draft PR482、2/4，43/0与只读IL21/0/最终编译保留；host11/client12、income10/NPC2、协议173不可和151混跑，结构BLOCKED。#486产品`8a6d5f71`/文档tip`9ef18613`，draft PR496、2/4，22/0、IL10/0/full0，普通终局本人一次；旧补正拒收失败/Pig/Clone/Past缺证保留。未重跑或改写历史。

#492为1/4，仅普通ProcessKill资格及个人任务裁定；专用eventId+GUID、事件时在线观众、逐peerACK/重发，不新建meta domain/engine，Death/Blank空洞fallback不代永久进度。ProcessKill在累计writer之前，不称完整奖励成功；原变形actor2944可有资格、新actor2929排除，普通erase视实际到达不按名字猜。未实现/测试/PR。

## 交付与清理

#494独立验证与静态已收、正文2/4已回读；本轮只交七个明确路径，安全检查后主题提交/推送并建draft，再补PR链接与≤300字结论。不推main、不合并/关票/Release；完整A–D目标仍未完成，C证据不挪为A通过。

测试事前固定独占TEMP：0115-tests-r1/plan-r1/compile-r1及0118-il-r1；结果/run.log与唯一当前审查DLL必要保留。01:19及01:38只读盘点四根绝对路径、祖先/子项reparse0、本用户owner、consumer0；投影/测试EXE/Cecil副本可退役但此前TEMP删除保护拒绝不改法重试，local现役ApprovePlanSha256仍BLOCKED，不用worktree remove绕过，不记回收字节/hash。
