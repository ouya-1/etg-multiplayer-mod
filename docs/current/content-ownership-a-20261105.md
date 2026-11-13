# A：元进度与存档归属

更新：2026-11-14。八内容原PR557/563/569/574/580/607/626/653候选575c4a79/wire255/compat275，十项实检及限定核完成，各2/4(+0)；含本人Blessing、GunGame及PreDeath平台Jammed/Day。此前普通Boss、本人角色和统计链接受不改。实机/平台/持久化未验、DayUNVERIFIABLE和旧失败保，未WINDOW/正式0.271.0不动。见[B专题](content-ownership-b-20261106.md#八内容候选当前融合2026-11-14)。

## 最终Past与本人槽组合（2026-11-14）

已接受基线b801cc46/compat275，十一Past/Super原PR与本人槽482正常祖先融合经原PR707合mainb6b1e24c/280。原writer/数值/固定叙事角色与本人session区别保；kind2..10避Day1，Robot/Bullet不补stat50。本人槽仍原A–D，Host/Client格式12，不迁移旧共享档、不复制存档；当前43/0和只读21/0只是codec/局部恢复fake与metadata，原结构BLOCKED、N1/N2未验。

各票2/4（本轮+0）；十一Past实际各None/原负控及只读IL按[分轮证据](evidence-final280-20261114/round1.md)与[补项](evidence-final280-20261114/round2.md)记录。原#671 IL28/1FAILED及新session-return1分开，168负控58早退不冒完整末尾；Gunslinger首编译失败后只补本套25×2和16真负控。旧失败/缺证不洗，已按授权行政关功能票、源码已合入实机未验，不关父、不发行部署或用WINDOW。

#492已接受记录（2026-11-13）：当轮accepted基线`6943a9be30d3d9fb647825c4a8477bc34ef98c64`，正常merge原[draft PR522](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/522) head `ce33b14d2e74b0be88e68fde9b1838048282dc62`、原merge-base `cb449b38788722acd4f9235df5a685ec33df3992`，保原产品commit `0ab868cd`祖先。当前进度：已勾2/4（本轮+0）；main非编辑者本轮实际full465/63/18/0diag100warn、CLR41/0、Cecil19/0、opcode227声明201值可达/policy200/0reasons、badge42/0+wiring5/0.268.0均通过，产品/夹具/原文限定分核完成。C候选7ee60667保原祖先，src/tests/tools与受检581dacb7空diff仅mainGit来源；应用后full/badge另通过，当前原文字段独立限定核完；已PR908合mainf71d23b0并关492/原522，正文state精确回读。N1/N2、真实Harmony、原生任务/通知/恢复与持久化未验，不做实机、部署、发行或WINDOW。

#494已接受记录（2026-11-13）：当轮accepted基线`16441cd343ff511be52cf2580937f0552a996796`（#887/900与#892/901全接受，wire255/compat267/0.267.0），正常merge原正式PR514 head `0a4d180b2cf826129b7271222f6fa5dd72463559`、原base `d7cb3975`；当前W新full464/63/18/0diag100warn、CLR21/0、Cecil14/0、badge42/5/267均通过，源码与原文分立限定核完；正常祖先整合候选 `0c79741d`，应用后full/badge另过。当前进度：已勾2/4（本轮+0），原S1/S2保留，N1/N2不勾；原21替身/14Cecil/389full仅历史，不代当前组合结果。未实机、存档、部署或WINDOW。

#486当前接受记录不变：原审计从`78e6e910`增量继续；#480原候选基线`d4c2765e`、#486原候选基线`c6ef1c20`及下文2026-11-06证据保留。从`e6908a7d`正常融合正式PR496 head `9ef18613`，受检W`0d108cf7`/应用C`86649f59`；wire255/compat266/0.266.0为该轮记录，已PR897合main`6292cce6`/关功能486及原496、正文state回读；实机未验。分类和建票数量不是功能完成率。

## 边界与事实源

- 主树tracked改动或EtG运行时只读审计/Issue，不编译、编辑或提交。00:12:30重新fetch并核两者空闲后建`../etgm-486-audit`；每大段编辑和执行前独立再核。主树在此期间继续推进，未reset/rebase/覆盖他人工作。
- 实时Issue/PR/里程碑逐页读完，相关正文/全部唯一评论核count。原生以只读decompiled及实际资源绑定为准；主树CodeGraph优先，独立worktree无索引直接读。wiki raw403改Jina正文，不混Enter/Exit。
- 未启动/结束游戏、Steam或他人进程；未部署、联机、写/读/复制/迁移玩家存档，未执行真实Save、SetFlag、SetCharacterSpecificFlag或RegisterStatChange。CLR替身允许，编译只读程序集引用。所有持久化均**未验证，需实机并先备份存档**。
- 沿用#14 E14个人永久档合同，不复制整个m_flags。#480专题的完整首轮矩阵/失败与证据保留在draft PR482，不改写历史结论；本页增量维护同名专题，不再造另一份根目录进度。未用WINDOW，N/T不适用。

## 矩阵（38项）

模式/世界对象无对应的记“—”；支持只指目标，不是实机已通过。原A01–A30保留，A31–A38承接原PR514具名盘点。

| ID / 内容 | 归属 / 进度 | 模式 / 对象 | 原生 / 当前源码 / 票 | 结论与剩余 |
|---|---|---|---|---|
| A01 全局flags | 个人 / 回写各自存档 | — / — | GameStatsManager:22/450；HostCheckpointState:301；#14 E14 | 既定：生成上下文不复制个人永久m_flags |
| A02 角色flags | 个人 / 回写各自存档 | — / — | GameStatsManager:480/499；Past replay；#14/#108–114 | 既定：角色、账号保真，不全队授同角色Past |
| A03 session统计 | 个人 / 回写各自存档 | — / — | GameStatsManager:422/324/201；HostCheckpointState:275；#7 | 既定：恢复统计不是一次原生增量事件 |
| A04 成就提示 | 个人 / 回写各自存档 | — / — | GameStatsManager:465/1081；#14 E14 | 沿原生：合法本地writer触发原判断，不直接全开平台成就 |
| A05 普通Boss首杀 | 全队共享 / 回写各自存档 | — / 主机裁决后广播 | AIActor:2983；BulletBroDeath:24；BossStatues:129；#504原PR530 | 2/4（+0）：22普通原旗融合compat272；当前full467/CLR52/IL17及接线已检，原首轮失败保；N1/N2、实机/平台/持久化未验，Past/教程/模板不混 |
| A06 Dragun个人条件 | 个人 / 回写各自存档 | — / 主机裁决后广播 | AIActor:2984–2997；#505原PR532 | 2/4(+0)：合格10500/19001后本人Robot/Bullet/Eevee三位消费，compat273；当前73/20/full与限定核完成，实机/持久化未验，Blessing/Turbo另票 |
| A07 原生击杀累计 | 全队共享 / 回写各自存档 | — / 主机裁决后广播 | AIActor:3013；Stats:431；#506原PR528 | 已原PR528合关2/4（+0）：当前48/18/full已检；原有效事件各账号调用原+1，death/remove不代资格；N1/N2/实机/内部写入/持久化未验，原d4/baeb仅历史 |
| A08 mod结算击杀 | 主机权威 / 仅会话内临时 | — / 主机裁决后广播 | Combat:1054/1123；#436 PR437 | 既定：致命信用与世界Boss总数，不写个人永久击杀 |
| A09 KillsThisRun | 个人 / 仅会话内临时 | — / — | HealthHaver:741；DeathPage:240/248；Lifecycle:439 | 既定：失活原双人页不代永久ENEMIES_KILLED，本局走mod结算 |
| A10 倒地次数 | 个人 / 仅会话内临时 | — / 主机裁决后广播 | PlayerController:4460；Lifecycle:525；#7/#413 | 既定：救起能继续的倒地不永久+1 |
| A11 普通最终死亡 | 个人 / 回写各自存档 | — / 主机裁决后广播 | PlayerController:5094/5096；Lifecycle:206/439；#486/897 | 已合关2/4（+0）：本人最终reason1一次；当前限定检查见下；Pig/Clone/Past与持久化未验 |
| A12 Frifle普通猎杀 | 个人 / 回写各自存档 | — / 主机裁决后广播 | MonsterHuntProgress:108；AIActor:2970/2974；#492 PR522 refs #10/#14 | 已PR908合关2/4（+0）：原S1/S2保留；实际资格给事件时观众，各自Contains→原Force；当前离线已检，原生/持久化未验 |
| A13 石柱猎杀/领奖 | 个人 / 回写各自存档 | — / 主机裁决后广播 | BossStatueDeathController:135/139；MonsterHuntProgress:84/59；TriggerNextMonsterHunt:26/29；#512 PR525 refs #10/#14 | 已原PR525合关2/4（+0）：原S1/S2保留；最终Kali整组资格给本人原任务一次，当前84/29/full已检；N1/N2/持久化未验，领奖36014/5币仍属原NPC交互 |
| A14 铁匠四材料 | 个人 / 回写各自存档 | — / — | BlacksmithDetectItem:48；TakeBlacksmithPickup:34/70；#10 | 沿原生：交材料者推进，完整FSM/奖励未验 |
| A15 机器人电视 | 个人 / 回写各自存档 | — / — | BlacksmithDetectItem:72；TakeBlacksmithPickup；角色flag51101 | 沿原生：交付账号解锁，准入不代交付/可选验收 |
| A16 Ox跨局层数 | 个人 / 回写各自存档 | — / 主机裁决后广播 | RobotArmQuestController:19/107；Dumbwaiter:89/92 | 缺证：保原5→0与Forge前置，动态部件归属未闭环 |
| A17 机械臂/气球持有 | 个人 / 仅会话内临时 | — / 主机裁决后广播 | RobotArmItem:74；BalloonsItem:75；QuestController:83 | 缺证/适配：远端不是完整PlayerController，不以副本代销毁 |
| A18 Tailor/Tinker捷径 | 个人 / 回写各自存档 | — / — | SherpaDetectItem:47；TakeSherpaPickup:53/75；Shortcuts | 沿原生：同一内部Elevator Sherpa，不拆另一裁缝；付款个人，世界进入留B/D |
| A19 霸权币余额 | 个人 / 回写各自存档 | — / 主机裁决后广播 | CurrencyPickup:131；FourPlayerMetaScenario:22/114；#14 | 既定：仅拾取者，不套普通硬币共享收入 |
| A20 前厅meta库存 | 个人 / 回写各自存档 | — / — | MetaShopController:273/278；ShopItemController:630/649；#10 | 沿原生：买者解锁本人库存，不复制公共地牢货位 |
| A21 偷窃解锁 | 个人 / 回写各自存档 | — / — | ShopItemController:604/607；#10/#442 | 既定：行动者记stat/flag，仇恨广播不授全队 |
| A22 角色可选/续局费 | 个人 / 回写各自存档 | — / — | 9个实际FoyerCharacterSelectFlag；Foyer:306；flag:31/47/51；#494 PR514 | 已PR903合关2/4（+0）：本人已保存角色继续免再收新费，正常个人门/5或7保持；真实三恢复/UI/持久化未验，N1/N2不勾 |
| A23 服装/起始枪皮肤 | 个人 / 回写各自存档 | — / — | 7具CharacterCostumeSwapper:25/112；AlternateGunShrine:70 | 沿原生：实际服装看本人角色KILLED_PAST；枪皮肤看KILLED_PAST_ALTERNATE_COSTUME；PS special恒false，不私自开启 |
| A24 Ledge等任务 | 个人 / 回写各自存档 | — / — | LedgeGoblinHelmet:26/49–57；实际FSM SetSaveFlag；#10/#14 | 缺证收窄：救出28501、三次28505/28515/28525、领奖28540已绑；完整个人交付/生成未闭环，Tailor已归A18 |
| A25 Hector | 未裁 / 未裁 | — / — | 无已绑定具名源/FSM或可靠wiki对象 | NO_SAMPLE：不猜Hegemony，不称原版不存在 |
| A26 六角色Past | 个人 / 回写各自存档 | — / 主机裁决后广播 | Pilot284/Marine251/Guide270/Convict332/Robot265/BulletPast360；#108–114 | 缺证：场景角色与完成参与者须B闭环，不删既有replay屏障 |
| A27 Cultist过去 | 个人 / 回写各自存档 | — / 主机裁决后广播 | CoopPastController:96/123/124；GameStatsManager:504 | 缺证：四网络席不是本地P2，不因缺P2授全员 |
| A28 Infinilich终态 | 个人 / 回写各自存档 | — / 主机裁决后广播 | InfinilichDeathController:230/264–266/281；#99/#12 | 缺证：角色/模式/10meta拆开，不统挡也不把演出重放当奖励权限 |
| A29 原生槽续局 | 个人 / 回写各自存档 | 支持本人原槽 / 主机裁决后广播 | SaveManager:28/213/313；#480 PR482 | 已定待实现：2/4，协议173候选，hostA/clientB合法；结构与持久化BLOCKED |
| A30 楼层继续/永久档 | 主机权威 / 仅会话内临时 | 支持楼层边界 / 主机裁决后广播 | SaveButton；GameManager:1561/1574；HostCheckpointState:275/284 | 既定：不任意房间回滚，不覆盖永久flags，不把生成只读覆盖当漏写 |
| A31 Boss EncounterCount | 未裁 / 未裁 | — / — | GameStatsManager1036/1048真实GUID原+1；AIActor3027在Rewards前 | 缺证：CatThrone实际>20/wiki10、Ticket>20/wiki20冲突保留；GullSummon无Trackable，不用身体数代此账 |
| A32 永久清层次数 | 全队共享 / 回写各自存档 | — / 主机裁决后广播 | Dungeon1410–1458原14tileset；AIActor3187–3212；#508 | 2/4(+0)当前组合已检：真实FloorCleared14stat原+1给在场本人，不复制历史、不重放整层副作用；14路线/持久化未验 |
| A33 到达层/开局次数 | 个人 / 回写各自存档 | — / — | Dungeon483/826/832/841/842/884；GenerationAuthority30/35/531 | 沿原生：各端装配仍原FloorReached；RAT先+1、仅NONE再+1，Castle attempts/runs分开，不新增广播双计 |
| A34 Ruby永久重铸 | 个人 / 回写各自存档 | — / — | base_forge Take440→Set51501→Give440；实际Passive/RequiredFlag51501；#10 | 沿原生：本人永久升级，Pickup缓存173/180与写位分开，不称立即刷新已有实例；真实重给未验 |
| A35 Master无伤记账 | 未裁 / 未裁 | — / — | RoomHandler1376房旗、1439资格、1486永久stat/1487 run；Pickups1087只run | #543/#547各2/4(+0)：原生成stat与本人run一次、领取不再run双计，当前组合136/39已检；房级远端无伤/实机/持久化未验 |
| A36 钥匙怪专门累计 | 全队共享 / 回写各自存档 | — / 主机裁决后广播 | KeyBulletMan65/67，实际Key67/Chance-1；PegasusBoots526原>14；#515 | 2/4(+0)当前组合已检：每次原writer+1各本人，Cheese原可两次不合并；真实来源/持久化未验 |
| A37 原生TIME_PLAYED | 个人 / 回写各自存档 | — / — | PlayerController2040/2042本地Primary、排暂停/加载/生成；Stats123；#440区分指标 | 沿原生：各账号原unscaled累计，不换成mod经过时间或广播host秒数；真实执行/落盘未验 |
| A38 COMPLETION_TIME | 未裁 / 未裁 | — / — | TrackedStats21枚举；实际decompiled全文仅枚举命中 | 缺证：producer/consumer尚未绑定，不能拿TIME_PLAYED或mod结算代入；不建猜票 |

原A01–A30分类为既定9、沿原生6、已定待实现6、缺证8、NO_SAMPLE1；新增八项不代验收或功能完成率。A22仅本票最小候选与原2/4，完整角色取得/Past等仍在各行。

## A05 / #504当前融合（2026-11-14）

- 最新main基线`1f4a27cff0a593746ea1a5cb1b4f71b88e378156`，隔离worktree正常`merge --no-ff --no-commit origin/fix/504-personal-boss-flags`，保原[PR530](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/530) head `6974367c80c3208d085c57299f49ddab5b8cdf06`及产品`fade8d80`祖先；不squash/rebase/reset。Issue旧本地候选`d6ed09ef`/`c9df2814`不在本仓库Git对象中，不采用其272已检说法。
- 原BossFlagProgress完整163行保持：只定向替换AIActor.HandleRewards、BulletBroDeathController.OnDeath、BossStatuesController.OnStatueDeath原SetFlag调用；先原SetFlag正常返回，再限定true/22普通旗/联网主机发布。主机已有true仍发当次资格；client只本人原SetFlag(true)，原成就/本端Beastmode消费者不改，不复制旧档、不用death/remove/猎杀/累计作资格，不新增guard。
- Mod/World/Protocol/TransportPolicy冲突取双方增量：保main全部既有hooks、Hunt/Statues/EnemyKill、小游戏/Superhot、ACK与reset，增BossFlag安装/tick/dispatch/形状门、world白名单和ACK。E9事件20B/EA ACK12B仍run/Event/ReliableNoNagle，事件时观众、binding/去重/0.35秒重发不变。仅CompatibilityRevision推进271→272、PluginVersion推进0.271.0→0.272.0，内包Revision仍byte255，原271注释与产品保留。
- 三BossFlag测试保原52 CLR/17只读Cecil具名控制；CLR旧字节负控179→254，版本期望wire255/compat272，Cecil另验Plugin0.272.0。runner保Source/必填Out与完整actual BossFlagProgress/Protocol/Policy/ReliableStream，增可选GameDirectory用于worktree读取真实游戏BepInEx/core，增/noconfig与System/System.Core显式引用，不添hash/身份门或清理框架。生成EXE及四工具依赖不自清，交执行会话按本轮来源清理；不碰旧拒清TEMP/local。
- 候选`2669750f`由main非编辑者实际检查：r1完整467源/63资源/18引用，编译0错误100警告摘要；CLR52/0、badge42/0+wiring5/0.272.0过。IL因主控漏System.Core引用编译CS0234，opcode因预定目录缺Roslyn未运行，整轮失败保留。r2仅补IL引用、opcode改用现机PowerShell7自带Roslyn：IL17/0，opcode231声明/205值可达、policy204/reasons0及内存自测过；仍93通道差异/1未分类，不冒全世界覆盖。五项无超时；不重跑r1成功项，不把r1改全绿。见[实际结果](evidence-bossflag504-20261114/result.json)。
- 原S1/S2及失败/缺证保留，当前进度：已勾2/4（本轮+0）；CLR仅真实Harmony patch CLR替身，IL仅只读metadata/局部结构，不执行游戏SetFlag/Save。独立源码/原始结果[限定核已完成](evidence-bossflag504-20261114/verification.md)，未发现可证实本票产品缺陷；静态不代执行。未实机、Steam、存档、部署、发行或WINDOW；检查后正常ff原主题、合原PR并行政关功能票，不补勾、不关父，Release/正式DLL0.271.0保持。

## A06 / #505当前融合（2026-11-14）

- 已接受main`b7bff2b7`正常融合原PR532`e62f7a86`，候选`0211c8a8`保原祖先。仅BossFlag去重内新增本人三角色消费，3产品/3tests共六路径；版本为compat273/plugin0.273.0，wire255及E9/EA不变，不回退父接线。原10500/19001门、Robot/Bullet/Eevee三位10501/10502/10504不改，不加alive门、不复制主机角色。
- 另一只执行代理五命令各一次，无超时、outer均0：full467源/63资源/18引用、0diag100warnings摘要；CLR73/0（原52+21）、IL20/0读本次freshDLL、opcode205可达/policy204/reasons0及自测，badge42/0+wiring5。独立源码与实际原文[限定核完成](evidence-dragun505-20261114/verification.md)，未发现可证实本票缺陷；[实际结果](evidence-dragun505-20261114/result.json)。
- 当前进度：已勾2/4（本轮+0）。原S1/S2、N1/N2空框、失败/缺证保持，CLR角色/奖励替身及只读IL不代真实Unity/Harmony/双端/倒地身份/平台/退出恢复/落盘。按用户授权合后直接关功能票，不补勾、不关父；未实机/Steam/存档/部署/发行/WINDOW，正式0.271.0不动。当前CLR/IL生成EXE和复制依赖已精确清，保freshDLL/Git轻证，旧local及保护拒绝不动。

## #508/#515/#543/#547统计祖先链（2026-11-14）

- 已接受main`c5c06682`正常融合原PR550`72eca0b1`及535/542/546实际祖先，候选`0dae3098`；非squash/重做，原ENEMIES/本轮Boss旗等接线保留。四产品/三tests七路径，wire255/compat274/plugin0.274.0，E7 16→20B尾stat，E8 12B不变。17项原stat有限集合，原GSM IncrementStat后source不改；Master事件再本人run++，原领取Count仅诊断不run写，原收据guard保。
- 另一只执行代理一次组合full467/63/18/0diag100warnings摘要、CLR136/0（原48+清层49+Key10+Master18+run11）、IL39/0（原18+4+5+6+6）读本次freshDLL、opcode205/policy204/reasons0与内存自检、badge42/0，全outer0无timeout；[实际结果](evidence-stats-20261114/result.json)。[限定独核](evidence-stats-20261114/verification.md)完成，raw badge只42/0，wiring5/274另为runner JSON/main来源，不冒独核raw输出。
- 各票当前进度：已勾2/4（本轮+0），保S1/S2、N1/N2空框与旧失败/缺证。真实14路线、Key/Cheese网络来源、Master房级远端伤害/恢复先后、平台/存档未验；不新guard或改原资格。检查后原PR550合入并将三实际祖先明确整合关闭，再按授权直接关四功能票，不补勾/关父。未实机/Steam/写档/部署/发行/WINDOW，正式0.271.0保持；当前CLR/IL EXE、四工具DLL、Count临时投影已核路径/owner/消费者精确清，保freshDLL和Git轻证，旧local/保护拒绝不动。

## #504原候选与真实资格（2026-11-06，历史）

选择全队共享 / 回写各自存档 / 主机裁决后广播。只三处真实普通Boss奖旗输入：AIActor.HandleRewards动态FlagToSetOnDeath、BulletBroDeath.OnDeath最终无另一Bro、BossStatues.OnStatueDeath原NumLivingStatues=0。22限定原flag，主机已有true仍发本次资格，不复制旧档、不凭身体死亡/健康条/enum名字授旗。

- 实际enemies资源32个SetsFlag绑定：21普通actor绑定（Gull含Summon共10100），排6Past/2教程/2NONE/Infinilich；Bro直接10010、Statues10160纳集合。Rat第一阶段NONE、机甲实际10220，producer就是AIActor动态绑定，缺controller hardcode不构成NO_SAMPLE，不降22或添Rat分支。
- 原source调用通过定向transpiler同栈`SetSharedBossFlag`，先原SetFlag再true/22/network-host发布。不全局GSM观察、不捕获Activation或参数化FSM任意写、不GetFlag抑制，不新guard/engine。原SetFlag的m_flags、成就与10500本端Beastmode options消费者保持，B模式/平台仍未验，不用原consumer冒充世界模式成立。
- 原五产品源：新BossFlagProgress与Mod/World/Protocol/Policy；当时协议180/plugin0.180.0，E9事件20B(eventId/binding/原flag)、EA ACK12B、run/Event ReliableNoNagle。事件时连接观众、原binding ACK/0.35s重发、一次本人原SetFlag(true)，换绑定/晚加入不补历史，same run换层保applied，新wire/epoch清delivery。ACK只确认消费尝试，不代存档。
- 05:36:13同次main0/EtG0创建独立树；间歇busy只读，05:42短空闲后的写前门已重开，不沿旧数操作。05:48:41.989空闲写五源；独立静态三source/22/接线已有限接受。首句无真实反例的ACK失败猜测已按实际上下行反驳并撤回，不改正确代码/加guard。
- 05:55:44同次空闲写三测试；真实工具Harmony仅patchCLR FakeActor奖励/FakeBro/FakeStatues与显式GSM旗/成就替身，完整BossFlagProgress/Protocol/Policy/ReliableStream参与，不引用或执行游戏模块。05:57:45空闲把未执行runner写52，NumLivingStatues断言按真实自动属性get/set，不误猜field。
- 独立原r1各段fresh main0/EtG0：05:58:20 CLR实际52/0、csc/test exit0，52本票source/接收/22旗/排除集合/原Bro与Statues模型/ACK等，不代真实资格；05:58:26 PlanOnly exit0（390源63PNG18引用）仅输入；05:59:42 full exit0、0错误73既有警告，compiler自然EXITED/drained，唯一TEMP候选保留未部署。
- 06:01:00首次只读Cecil r1 actual17/0、csc/checker exit0：原SetFlag/Beastmode、动态actor flag、Bro10010/Statues10160、候选原写先于发布/22集合/三source/本人消费/dispatch/reset/180接线已核，不执行游戏方法体，不复制游戏模块。独立静态与命令执行分责，不以通过数或原consumer代原生。

原四独占TEMP事前限定`etgm-504-p180-20261106-0557-tests-r1`、`plan-r1`、`compile-r1`、`il-r1`，旧窗口不重跑。S2仅按原票离线条件勾，2/4（当轮+1），N1/N2未勾；十路径安全主题提交并开放draft PR530。静态误含Check声明的53/18计数猜测已按实际52调用/15调用+循环2与真实52/17输出撤回，不改正确runner或重跑。真实Unity/Harmony/普通双端/退出/恢复/平台/落盘未验证，需实机并先备份存档。未用WINDOW，N/T不适用。

原十明确路径、产品`fade8d80`与原PR530提交/推送及草稿仅该历史轮；当时不main/合并/关票/Release的限制不覆盖现授权。原Plan/full scratch由现役工具清，保唯一私有候选与最小结果；原四根已核绝对路径/祖先/子项reparse0、同用户owner、消费者0。CLR EXE/Harmony四工具DLL/IL EXE/Cecil可退役残留，但旧TEMP保护拒绝不换法续删；历史tracked local已materialize，旧ApprovePlanSha256门BLOCKED，不remove绕过。本轮保candidate，不清旧local/正式插件/资源/存档配置/.codegraph，不统计回收量/hash，清理不改变判定。

## A13 / #512当前融合（2026-11-13）

- accepted基线`d4e6cbea96c9a5258540d360caeb1b689aca7276`，仅正常merge原[PR525](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/525) head `45cc5e31e68ad2059b1417652d154cfc7f4eff62`；原base `ce33b14d` / PR522已接受，不回退。八具名路径，保普通猎杀#492、续局#494、死亡#486、音频#906/#899/#898和地图#583及全部当前hooks/Update/Reset语义，主检出WIP/历史untracked不动。
- 真实`ProcessStatuesKill` postfix只观察联网主机资格；主机原方法不重计，client E5 kind1只调用本人原`ProcessStatuesKill`。原35114、数量3、上限、Complete/通知不改，不复制任务/flags/历史进度或重放死亡；领奖36014与5枚世界币仍归#10，不纳普通累计/清层/解锁。
- 两真实源共用原`PublishHuntProgress`：E5 `[6]` kind0保48B/原GUID，kind1为16B/eventId/recipientBinding/无GUID；E6 ACK仍12B，复制头后明确`[6]=0`。固定事件时在线连接观众、同run事件号、已有ACK/0.35s重发保留；不同/空/满host任务不挡资格，nonmatch/空client任务也消费ID，换任务不补旧事。同run换层保applied，换wire/epoch清delivery。兼容代270/Plugin0.270.0，内包wire byte255及当前run/policy合同保留；不新增opcode、engine、fallback或理论guard。
- 三tests保原PR525全部84 CLR与29 Cecil具名断言及普通猎杀原41/19能力；当前只维护CLR wire178→255及Cecil wire178→255/Plugin0.178.0→0.270.0期望。runner保已接受#492的-Source/-Out、完整actual Hunt/Protocol/Policy/ReliableStream和同树fixture、refs/noconfig、TEMP独占与生成EXE来源清理；整合原525的84计数/ordinary-statue边界，并就近允许`etgm-hunt512-*`输出族。未新增hash/身份门。
- **当前固定Git371fae17，main非editor实际full465/63/18/compiler0/0diag100warning摘要、CLR84/0、Cecil29/0与两30s终态child、opcode201可达/policy200/93delta/1未分类/reasons0及内存自检、badge42/0+wiring5/270，五outer0**。整合树快进同Git，src/tests/tools空diff与clean仅main实据，不重跑已终态检查。夹具/raw限定核已收，原产品复合scope交接不足未核保；新增分派/ordinary当前路径与hook常量窄核confirmed，静态不代执行，见[当前轻证](evidence-hunt512-current-20261113/current-r1/execution.md)。新EXE/依赖入口自清、字面归档重复logs按来源退役，当前DLL/回退地图/Git/轻证保。当前进度：已勾2/4（本轮+0），S1/S2保；N1/N2/真实Harmony/Kali组/双端任务/落盘恢复未验。已正常快进更新原PR525主题、retarget main并直接合入`b3f3b7be`、行政关闭#512；无新重复PR或强推，正文state精确回读。合后更旧冷捕获私有DLL退役，当前石柱/前地图回退保；不实机/部署/发行、不关父，未用WINDOW。
- 原2026-11-06候选`d467e3d1`/PR525、协议178/0.178.0以PR522主题为base，是历史记录。原r1 CLR84/0、csc/test exit0；PlanOnly/full390源/63PNG/18引用、full0错误/73警告；只读Cecil29/0、csc/checker exit0为当时S2依据、2/4（当轮+1），不冒当前组合结果。首次执行前游戏活动而四输出未建/未跑，随后fresh r1为旧过程；原任务完成/transport/clock/peer替身和真实Unity/Harmony/持久化未验边界保留。旧四TEMP根`etgm-512-p178-20261106-0448-tests-r1/plan-r1/compile-r1/il-r1`与保护拒清、tracked local/旧hash门BLOCKED仍属历史，不换法续删。本轮新输出/清理另记当前轻证，不借原轮结论；未实机/Save/部署或发行。

## #492当前融合（2026-11-13）

- 仅原十路径正常merge PR522，保#898 Playback、#494两个恢复selector免新fee、#887存心、#892灯光及S4/S5等当前全部已接受内容；主检出原WIP/历史untracked与其它worktree不动。产品限新HuntProgress及Mod/Protocol/World/TransportPolicy五路径。
- 原真实ProcessKill postfix只广播世界资格GUID，不以host个人任务过滤；client自己的ActiveQuest.ContainsEnemy→原ForceIncrementKillCount，原上限/Complete/通知仍归native。只排原实际四具雕像子体的empty GUID，不新增null/长度/格式理论guard；石柱#512、领奖#10、累计stat/其它奖旗不混。
- E5 48B含eventId、事件时recipient originBinding、32位ASCII原GUID；E6 ACK12B。观众固定事件时在线handle/binding，ACK/0.35秒重发；nonmatch/空任务也消费，换任务不补旧事。同run换层保applied，wire/epoch新session清delivery；ACK不是持久化证明。
- 当前实际声明/Run set/policy核E5/E6只由本票使用；新增兼容代268，Plugin0.268.0，内包Revision仍255，现有SingleSource CompatibilityRevision规则不改。不回旧176/267，不新增compat验收门/哈希门。
- runner保-Source src/default与必填-Out，直接编译完整actual Hunt/Protocol/Policy/ReliableStream及本worktree fixture，无切片/源改写；加/noconfig与System.dll/System.Core.dll引用。CLR原41Check及Cecil原19Check保留，只维护旧wire176→255、plugin0.176.0→0.268.0版本期望。
- 新Out仅fresh TEMP直系`etgm-hunt492-*`，运行前打印source/fixture/Out；保compile.log/test.log/result.json。finally核绝对目录/祖先owner与reparse、owned compiler/test终态及同EXE消费者，只删本轮HuntProgressTests.exe；不满足即BLOCKED，不强删、换方法或扩集合重试，不碰旧TEMP/local。无manifest/hash输入门，不新增清理框架。
- 当前CLR/Cecil/badge生成EXE与复制依赖已入口自清；main字面归档后核绝对根/owner/reparse/可取得消费者与证据依赖，两轮重复子日志已退役；合关后另核来源/owner/reparse/可取得消费者，staged重复猎杀与更旧续局费DLL退役，保current猎杀/rollback音频、result/raw/actual源与真实Parser。旧拒清范围和trackedlocal W不强删，见[清理](evidence-hunt492-current-20261113/current-r1/cleanup.md)。
- **当前执行**：main非编辑固定五plan各outer0：full465/63/18/0diag100warning（摘要非逐条），CLR41/0、Cecil19/0、opcode201可达/policy200/93delta/1未分类/0reasons及11parser/7policy/单dispatch内存变异自测，badge42/0+wiring5/0.268.0。C7ee60667应用后full/badge另过；CLR/Cecil/opcode仅src/tests/tools相同输入有限复用，不冒C重跑。产品12调用/6源、夹具10+补1Read/6源、原文8调用/3证据分立限定核完；两C#仅版本维护，原41/19保由原PR维护diff补证，初unverifiable保历史。fixture的null/<8/Magic前置是手写wrapper，Cecil字符串共现/指令序不代Harmony安装或全CFG；本轮无真实保存/通知。见[暂存](evidence-hunt492-current-20261113/staged-r1/execution.md)/[当前](evidence-hunt492-current-20261113/current-r1/execution.md)。当前进度：已勾2/4（本轮+0），N1/N2未勾；检查后按现行授权合关不实机，旧draft不得合不再作门。未用WINDOW。

## #492原候选与历史证据（2026-11-06）

- 原基线`cb449b38`、协议176/0.176.0，产品`0ab868cd`、PR522 head `ce33b14d`；原十路径主题交付2/4（当轮+1）。当时draft/open/不得合并、关票或推main是历史限制，不覆盖现授权。
- 原r1 CLR编译exit1/三条CS0246缺ReliableTransactionReceiver，测试未执行；PlanOnly首次参数冲突被拒无产物，随后正确PlanOnly exit0。原r2纳完整ReliableStream依赖与实际空雕像GUID负控，CLR41/0、compile/test exit0；native completion/transport/clock/peer owners是替身。
- 原PlanOnly/full r2 exit0，390源/63PNG/18引用，full0错误/73既有警告；独立静态与只读Cecil19/0、csc/checker exit0为原S2依据，真实native资格/Contains→Force及安装/分发/清理仅离线核对。未执行真正Harmony、游戏writer、通知、恢复或持久化；这些数字不代当前组合新检查。
- 原输出事前限定TEMP `etgm-492-p176-20261106-0145-*r1`与`0400-*r2`；收尾六根绝对路径/祖先、reparse0、本用户owner/consumer0为当时记录。旧失败轻量结果/审查候选按原保留边界；test EXE/Cecil副本此前TEMP删除保护拒绝、local现役ApprovePlanSha256门BLOCKED均保留，不改法重试、不用worktree remove旁路。本轮不清旧输出、不记回收量/hash。

## #506当前融合（2026-11-13）

- accepted基线`67e2b6c1882e39af0ab6bd992ffe04c99304f641`，隔离W从该HEAD正常`merge --no-commit --no-ff 10432b67ab2b46deecb557788d8c466bbf3108e4`；peer已停写本地交付，以`baeb2758`组合为父，保原[PR528](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/528) head `1d161b2df464e4661c23dc4b81209c667ca96c14`祖先，不squash/rebase/reset或整文件回退。只融合指定十路径，主检出三tracked WIP/历史untracked及C不动。
- 保accepted普通Hunt、石柱#512/compat270、地图#583/compat269、音频与全部当前hooks/Update/Reset及历史270注释；新增E7/E8保原独立opcode，Revision仍byte255，CompatibilityRevision=271，PluginVersion=0.271.0，不把271写入byte。
- 原EnemyKillProgress完整145行相对原PR528不改：RegisterStatChange唯一IncrementStat正常返回后observer；仅ENEMIES_KILLED/联网主机、client仅本人原+1，固定run/event观众binding、0.35秒retry、ACK及一次消费。原48/18具名断言不删，含旧名`candidate-protocol-is-179`；保peer版本期望255/271与runner HarmonyDirectory、noconfig、System/System.Core refs。不新增历史复制、actorGUID、全writer屏障、罕见guard或身份工程，普通与石柱Hunt不改。
- **当前固定Git9f40fa68，main非editor实际full466/63/18/0diag100warnings摘要、CLR48/0、只读IL18/0且指向这次fresh DLL、opcode203可达/policy202/93delta/1未分类/reasons0与内存自检、badge42/0+wiring5/271，五outer0**。源码当前接线、三tests维护及raw字段分立限定核confirmed；raw未读IL内部，ReadAssembly结构由tests核确认，不混其范围；静态不代执行或整体正确。C正常快进同Git，源/tests/tools无新差异为main来源，不重跑终态检查。新CLR/IL EXE/复制依赖及字面后重复logs已按来源清，当前DLL/回退石柱/地图/Git轻证保，[当前证据](evidence-kill506-current-20261113/current-r1/execution.md)。当前进度：已勾2/4（本轮+0），N1/N2/实机/内部写入/持久化未验。已normalff原主题/retarget main直接合PR528于`1f9047ad`、行政关506，正文state精确回读；不新重复PR、不强推、不补N、不关父。合后更旧地图DLL按来源退役，当前统计/石柱回退保；不实机/部署/发行，未用WINDOW。
- 下列原d4/baeb的48/18/full与限定核仅历史，不代表包含已接受原PR525的当前67组合已过；真实失败、缺证和旧清理BLOCKED原口径保留。

## #506独立d4/baeb融合历史（2026-11-13，非当前组合）

以下“本轮/当前”均指该历史轮，仅作来源与限制记录，不是本次67基线执行。

- 仅正常merge原[draft PR528](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/528) head `1d161b2df464e4661c23dc4b81209c667ca96c14`的两提交，原产品`890085ff`、实际merge-base `cb449b38788722acd4f9235df5a685ec33df3992`；accepted基线`d4e6cbea96c9a5258540d360caeb1b689aca7276`（compat269/wire255）。本候选compat271/0.271.0，wire255保持；不导入待合PR525/#512。保当前普通猎杀E5/E6、音频、地图、恢复及其它已接受行为，原主树WIP/历史untracked不动。
- 原新源145行不改：GSM.RegisterStatChange唯一GameStats.IncrementStat正常返回后观察stat，仅网络会话主机ENEMIES_KILLED；主机原+1不重复、AddStats不经源。client只本人原RegisterStatChange(ENEMIES_KILLED,1f)，不回传源事件；不搬Frifle/GUID/loot资格，也不加整个writer成功门。
- E7事件16B/eventId+recipientBinding、E8 ACK12B，事件时在线观众/原0.35秒重发/binding ACK/一次消费、run scope与Event/ReliableNoNagle不变。same run换层保applied，wire/epoch变及epoch0离会清delivery；晚加入不补历史，ACK不代持久化。
- 十原路径限Mod安装/Update/dispatch/长度门/reset、World ACK/白名单、Protocol run/compat、Policy及原三测试/本专题/短状态。完整actual新源+Protocol/Policy/ReliableStream及原显式CLR/Harmony替身，不切片；原48具名Check标签/断言保留，仅版本维护255/271及旧字节负控254。Cecil原18具名Check保留，版本期望255/271/0.271.0。runner只增显式HarmonyDirectory与/noconfig、System/System.Core引用；没有新增替身、guard/helper、hash/manifest或清理框架。
- 当前进度：已勾2/4（本轮+0）。编辑者未build/test/API/实机/部署/发行；主会话非实现者对冻结源码`baeb2758`实际执行：full466源/63PNG/18refs、0诊断100warnings；CLR48/0；只读IL18/0；opcode203值可达及内存自检、sourceCopies0/filesystemMutations0；badge42/0；whitespace/安全exit0。前后git clean、HEAD不变；后续仅两文档更新。原S1/S2、失败/BLOCKED与N1/N2未勾保留；未用WINDOW。
- 独立Opus在12调用/6源限定内核当前接线/原source和实际full/48CLR/18IL日志；最终confirmed限于原145行保持、writer后观察、事件时观众/原个人+1**调用**及投递协议/版本适配。不是客机原方法内部必写、完整奖励/平台或持久化成功。原父source对照初缺命令范围而unverifiable，主会话补实际diff路径说明后仅该阻断消除；opcode/badge/safety仅摘要审、票面历史未独立核，限制保留。不新增writer成功门或通用身份工程。
- 固定检查：AGENTS指定PS7全用`-NoProfile -NonInteractive`。full沿`etgm-integ-1110/tools/build_review_candidate.ps1 -SourceDirectory <W/src> -OutputDirectory <freshTEMP> -RetainCandidate -CompileTimeoutSeconds 150`，外层180秒；CLR沿`W/tests/test_enemy_kill_progress.ps1 -Source <W/src> -HarmonyDirectory <游戏/BepInEx/core> -Out <freshTEMP>`；IL沿外部`check-kill-il.ps1 -Candidate <W> -Product <该full retained.path> -Out <freshTEMP>`，仅读原Assembly-CSharp与本次候选。opcode沿原`test_opcode_reachability.ps1 -SourceDirectory <W/src> -ParserDirectory <main/tools/sync_audit/bin/Debug/net8.0> -SelfTest`，badge沿`test_version_badge.ps1 -Root <W> -Out <W/build/独占名>`，均120秒。原输入/命令/exit及raw在`%TEMP%/etgm-kill506-check-20261113-s71-r1/`与各build/clr/il根；不重跑旧轮。
- 本轮七个可再生CLR EXE/四依赖、IL EXE/Cecil已核绝对路径、含隐藏项祖先、owner与活跃进程后清理；保当前候选worktree/DLL及轻证供主会话最新组合。full scratch由现役入口自清，不碰旧TEMP/local拒绝。只交本地freeze候选，保原PR528 URL，由主合并会话融合最新main后正常ff原主题/merge；不新重复PR，不抢main或关票，不把未含525的本轮检查当后继组合。

## #506原候选与历史证据（2026-11-06）

选择全队共享 / 回写各自存档 / 主机裁决后广播。共享本次原增量，原3013主机+1保持，不重写主机，不复制旧累计；各客机仅本账号原`RegisterStatChange(ENEMIES_KILLED,1f)`，原session/成就/平台链保持，不授物品或任务。KillsThisRun、mod信用、EncounterCount、坑/吊灯/矿车、清层、普通/组猎杀、flags/领奖另票。

- 原AIActor2970已奖/新变形actor门→2974 ProcessKill→奖旗→3013原ENEMIES_KILLED/1f→3014 loot→3019已奖。原ForceDeath/EraseWithRewards/原actor变形若到此writer仍合格，不按GUID/actor类型加条件。
- 原Stats424无session可正常return，428值门后431才`m_sessionStats.IncrementStat`；GameStats91真正加值，但103/107 AddStats也内部调用，不能直接给GameStats挂仅enum的source。窄GSM transpiler在唯一真实IncrementStat正常返回后插stat观察，没走原写即没观察，历史AddStats不经GSM。不全Register屏障、不再造scope、理论guard/fallback或成功断言；事实只代表session counter已写，后续平台/奖励/落盘仍未验。
- 原协议179/plugin0.179.0、独立E7/E8与五产品源；05:11:57同次main0/EtG0建自有树，05:14:45写产品，05:16:53写测试，05:19:13只纠正未执行fixture四live事件计数与runner48。原独立产品静态主路径无已证root缺陷，不当执行通过。
- 原CLR r1使用完整产品/Protocol/Policy/ReliableStream、真实工具Harmony仅Patch显式GSM/GameStats/FakeEnemy替身，不引用或执行游戏程序集。实际48/0、csc/test exit0；原session/finite、Increment后观察/后续回调顺序、AddStats负控、本人不同旧累计原+1、dedup/audience/ACK按替身执行。FakeEnemy资格只是模型，真实资格另用Cecil，不当正常击杀/存档证据。
- 独立执行05:19:48 CLR、05:19:55 PlanOnly、05:21:10 full、05:22:28 IL各段fresh main0/EtG0。PlanOnly exit0、390源63PNG18引用仅输入资格；full exit0、0错误73既有警告，compiler自然EXITED/drained，唯一TEMP候选保留未部署。首次只读Cecil r1实际18/0、csc/checker exit0，原source/session门/AddStats/真实奖励链与候选observer/本人原+1/安装/分发/清理/179版本已核，不执行游戏方法体。这些原结果不代当前组合检查。
- 原事前四TEMP根`etgm-506-p179-20261106-0519-tests-r1`、`plan-r1`、`compile-r1`、`il-r1`，S2仅离线，原2/4（当轮+1），N1/N2未勾。05:30:20暂存、05:30:37提交、05:30:52推送均同次fresh main0/EtG0；产品`890085ff`只推主题，05:31:23开放draft PR528，两文档补链接为第二提交。原不main/合并/关票是当时限制，不覆盖当前授权；真实session、Unity/Harmony/平台、正常双端/退出/恢复/落盘均未验证，需实机并先备份存档；未用WINDOW。
- 原Plan/full scratch由PR417工具清，保唯一私有候选/最小结果；05:25:04四根绝对路径/祖先/子项reparse0、同用户owner、consumer0。CLR EXE/Harmony四DLL/IL EXE/Cecil副本可退役但旧TEMP保护拒绝不换法续删，历史tracked local materialize及ApprovePlanSha256门BLOCKED不绕过；不统计回收量/hash，不碰正式插件/资源/存档配置/.codegraph。旧失败与清理BLOCKED不改绿。

## #494当前融合（2026-11-13）

- 仅七路径正常merge原PR514，保原祖先及当前恢复准备、后继guard、#486统计和全部主线。产品只去两个恢复selector的CanBeSelected余额门，path/非alt/Prerequisites保留；两caller共用StartRecoveryCharacterSelection，临时清IsEevee/IsGunslinger，在实际零delay native调用首段后立即还原。普通新选角、原5/7、存档、协议与版本不改，不加退款、存储或理论guard。
- runner保Source/Out/RoslynDirectory参数：Source解析当前src或仓库根，fixture随实际Source取同树tests；原21 namedCheck不增删。编译参数加`/noconfig`及System.dll/System.Core.dll引用；新Out仅TEMP直系`etgm-resume494-*`、必须不存在，保显式Out语义。
- finally仅清本轮生成的RecoveryCharacterCostProduct.cs与RecoveryCharacterCostTests.exe；记录并复核root/祖先owner与reparse、叶owner与reparse，owned前台compiler/run返回后再清。raw compile.log/test.log/result.json字面归档后重复logs已限定退役；两个generated自清，不改实际源、不删old output，不外置全机metadata/hash/manifest框架。
- 旧Cecil两版本期望执行前经独立比較核确认过期，另单文件仅维护255/0.267.0；原14Check保。本轮实际sourceverifier支持当前值与14判据，未亲核相对原PR仅两期望差异，该差异只mainGit来源，不回退wire255/compat267。原21/14/389历史保，未重跑。
- 当前受检W538969d7/应用C0c79741d，source12调用/6源及raw另3证据限定核完：两真实selector/fee helper和原Foyer零delay首yield前Begin/回调得到静态支持；fixture自造MoveNext/fee/UI、Cecil指令位置非CFG，不当实际Unity/扣费/存档。main实际full464/63/18/diag0warn100、CLR21/0、Cecil14/0、badge42/5/267，应用后full/badge另过；全src/tests/tools对候选空diff只是main来源，新CLR/Cecil相同输入有限沿用不冒C重跑。精确命令/退出/字面原文见[暂存](evidence-resume494-current-20261113/staged-r1/execution.md)/[应用](evidence-resume494-current-20261113/staged-r1/application.md)/[当前](evidence-resume494-current-20261113/current-r1/result.json)。当前2/4（+0），三真实恢复/UI/永久余额/持久化及独立binding未验，已PR903合main5376beed并关494/原514，正文state回读；不补勾。接受后staged续局费和旧存心DLL已具名退役，保当前续局费/回退灯光；当前generated自清、字面归档后重复logs已退役，旧拒清输出与trackedlocal W不强删。


## #486当前融合（2026-11-13）

- 仅原六路径正常merge正式PR496，保原祖先与当前Scoreboard/Freeze/补正/结算/ghost/coin后继；产品仍是两处真正finalized后本人NUMBER_DEATHS+1、reason1/普通NONE/本人连接mask及记录身份限制，本会话once由ResetSettlement清。协议、Mod、版本及存储不改。
- 两旧期望独立8calls/4source核确认过期，仅改新版补正revision11/correction1/write1/deaths5/ACK3和真正非法reason4，原22Check不增删、不回退reason1..3/补正。runner按actualcodec/IsFinite及明确duration/bossUI边界维护SourceRoot/OutputRoot/显式引用与freshTEMP清理。actual r2 full464/63/18/compilerouter0/0diag100汇总warn、CLR22/0、Cecil10/0、badge42/0+wiring5/266；原r1只静态未跑，不造FAILED，旧389/22/10独立历史保。
- 源码12calls/6source及执行原文3Read/0source分立限定核完成，Git/input/apply/现场清理只main来源；C对受检W src/tests/tools空diff，应用后full/badge另0，CLR/Cecil只相同输入有限复用不冒C重跑。Cecil弱首finalized-store结构由源码true接线补足；wire255/compat266是源assert+actualPASS非raw直接读数，raw该读数仍unverifiable。
- 当前进度：已勾2/4（本轮+0），S1/S2保原静态/代码/构建，N1/N2、Pig/Clone/圣君坎/Past/飞船及真实存档未验。已按用户规则合关，不当持久化通过、不关父。本轮不做实机/Save/部署/发行/WINDOW；跨显式离会/进程永久去重不承诺。
- 当前生成源/exe/copiedCecil等现役入口具名自清、literal后重复日志退役，保必要输入/current/rollbackDLL/原文；旧local或清理拒绝不碰，原裁定/勾选/冻结失败与历史BLOCKED不洗绿。接受后具名退役stagedDeath及旧ReinforcementDLL，保currentDeath/rollbackCoin与Git最小证据，未强删trackedlocalW。

## #486原最小候选与历史证据（2026-11-06）

采用甲：个人 / 回写各自存档 / 普通最终失败由主机裁决、各实际接收端记本人1；乙只记主机留下客机永久账缺口，不采用。refs #7/#14；#413复活及#436/#438/#440显示/补正不重做。

- `EtgMultiplayerScoreboard.cs:101`增加本会话once状态；`:1037`冻结后与`:1187`接收后调用同一小函数；`:1196`只在reason1、NONE、本人连接位/冻结记录归属成立时原生NUMBER_DEATHS+1，`:1495`既有ResetSettlement清状态。产品15行，产品源无新文件/协议/存储格式、Save、全档复制或迁移；新增3测试与2文档路径。
- 两处实际最终化入口复用，不是单次helper。重复同版直接ACK、不再进入写入；Republish换settlementId但不清once。不把倒地数字乘入永久数，不遍历远端/离线槽代写。
- 正常same-run重连ResetCurrentClientForReconnect不调用ResetSettlement，仅静态证据；显式离会/原生保存退出也会Reset，不能据此承诺跨显式离会再入、跨进程严格一次。现主线拒已冻结不同revision的#438旧失败保留，候选不顺修；测试点名旧拒绝，而不是称补正已应用。
- `tests/test_settlement_death_stat.ps1`从实际源提取Freeze/Handle/Reset/Republish、once函数及统计codec；native session/世界/传输/检查点为替身。`SettlementDeathStatTests.cs`22个具名控制覆盖主客本人+1、非倒地数、重传/直接重复、主机补正、首收到新版、胜利、无结算、无连接位、别人的记录、新局reset、其它场景、既有非法记录/原因拒收。
- 独立执行r1实际22/0、compile/test exit0；`%TEMP%/etgm-486-p151-20261106-0020-tests-r1/result.json`。PlanOnly/full均exit0，389源/63PNG/18引用；full0错误/73既有警告，当前唯一审查DLL为`etgm-486-p151-20261106-0020-compile-r1/EtgMultiplayerMod.dll`。full前00:28重新核空闲，编译00:28:57开始。不重跑已结束480/C或旧失败。
- `SettlementDeathStatNativeIlTests.cs`只读Cecil实际10/0，csc/checker均exit0，无警告；只复制Cecil，不复制/执行游戏程序集。结果在`%TEMP%/etgm-486-p151-20261106-0031-il-r1`。首次命令Cecil路径错误exit6、未建输出，纠正路径后fresh门执行；未改写失败/重跑已结束checker。无输出的compile.log事后补空，不伪造编译文本。IL取首个finalized store，仅结构证据；独立源码审确认真正true之后两处调用，接受S2，票面2/4（本轮+1）。
- 正常本端退出静态链：Menu:249/295调用原LoadMainMenu；GameManager:1330/2883/2884先合并session并Save，ClearActiveGameData:2932结束session；:2649/2655正常EndSession(true)/Save，GameStatsManager:324合入本角色。独立核无mod拦截/提前丢弃，Guide/Convict writer屏障只在自己的Past replay MoveNext活跃，普通NONE结算不被拦。候选不新增Save；该链仅静态，不当真实磁盘落盘已验证。
- Pig/圣君坎在原生HandleDeath_CR救援，Clone/ExtraLife走其它链，飞船有Die override永久writer；不改/禁用它们，不以原生强杀制造通过。N1/N2均本会话不执行，**未验证，需实机并先备份存档**。

## 资格与绑定增量（只读）

- A12真实ProcessKill只有AIActor:2974调用，位于已奖励/新变形actor排除之后；ForceDeath及EraseWithRewards会到达，普通Erase是否到达依死亡剪辑/销毁路径，不能按名字断言全不计。Transmogrify原actor:2944仍HandleRewards，新actor:2929才IsTransmogrified，不能宽说“整个变形零计”。
- OnHandleRewards为可空delegate且在LootPinata之后，不是唯一资格入口。普通hunt可在客户端用自己的ActiveQuest.ContainsEnemy(guid)再原ForceIncrementKillCount；不需要退休actor，也不复制主机任务/完成flag。Complete在本人达到原数时写本地QuestFlag；领奖TriggerNextQuest另行，不直接提前授奖励/5币余额。
- A07 ENEMIES_KILLED在ProcessKill之后的3013，二者不同真实writer位置；继续核最小事件，不能让猎杀hook提前声称累计已写。现表现death/remove只有静音/Boss/streamed标记，没有奖励资格。需协议时先刷新开放候选revision，不占用已知174。
- UnityPy只读9个实际选角prefab与7具普通CharacterCostumeSwapper，原生条件/数量未改。FoyerCostumeController在已核八输入无实例，RequiredFlag不能代实际服装门；PS special存在但Start恒false，不是自动解锁承诺。原5/7meta写入只读未执行；网络表现位不授永久角色/皮肤。旧SelectNextLobbyCharacter只由休眠按钮调用，不能将其Eevee/Gunslinger排除说成现役限制。
- 独立源审发现Reconnect:539及HostContinuation:425再次运行Foyer.OnSelectedCharacter；原Foyer:577 BeginNewSession、:592 PlayerCharacterChanged最终到flag:226/230扣5/7。恢复之前CanBeSelected看余额，已保存角色低余额无法生成；主机/client-host成功后RestoreCheckpointNativeStats覆盖该临时session扣款，普通client journal无此覆盖。故不称所有路径永久双扣。原midgame continue:1660直接生成不收费；#494个人继续不收新费用，1/4仅裁定，无代码/PR为当时记录。
- A24实际资源补核：NPC_LedgeGoblin_Jailed/Set Rescued Flag=28501，Dungeon三Mark状态分别28505/28515/28525，前厅Reward=28540；SetSaveFlag:32按本人GameStatsManager写。Helmet踢落:49/53/57触发后续个人任务。wiki的四次包含首次救出与三次踢盔后再救，Exit小游戏不混Enter。完整放置/领奖网络归属仍缺证，不从绑定五个flag宣布完成。

## #494原最小候选与历史证据（2026-11-06）

采用甲：个人 / 回写各自存档 / 支持本人已保存角色继续，不重新按新选角收费。乙再次要求5/7余额让合法旧角色无法继续，不采用。原个人unlock与5/7数值不改，不向另一账号/槽授角色或进度；#480槽修复不混产品。

- 原fee链：Foyer562→577 BeginNewSession→592 PlayerCharacterChanged→flag217/226/230。CanBeSelected45–55在callback之前先按5/7拒绝；原midgame MainMenu237→GameManager1660直接Instantiate，MidGameSave114恢复stats，不重收费。
- 三恢复入口由Reconnect的client selector和HostContinuation的共用selector承接；后者用于host与client-host resume。主机成功前RestoreCheckpointNativeStats279/280替换session/saved可抹临时fee，普通client journal无该覆盖；不能称所有路径永久双扣，已证问题为余额门挡继续与普通client费用未被证明消除。
- 原产品2源13增/5删（其中2行退役误导注释）：恢复查找保path/非alt/Prerequisites、不要求新余额；共用StartRecoveryCharacterSelection临时保存/清两个fee marker、原零delay选择、立即还原。两处复用，不新增一次性无意义helper。
- scope不使用长期recovery/hostSelecting latch，不新增plugin bool、callback Harmony补丁、全RegisterStatChange fence、guard/fallback/try-catch或存储字段。原OnSelectedCharacter零delay在首yield599前完成fee callback，临时两flag不改角色身份/外观、本人prerequisite或原新选角。
- `tests/test_recovery_character_cost.ps1`提取实际两个selector、RecoveredCharacterFlag与共享函数；Native建人/coroutine/fee/session/UI为替身。`RecoveryCharacterCostTests.cs`21具名控制实际执行低余额恢复、未解锁/非alt/错误path、主client与共用host selector、重复/等待/当前player/noop、标记还原、其它角色不变、正常5/7收费负控。client-host caller只静态引用，不称真实恢复生命周期已执行。
- r1实际21/0、csc/test exit0，`%TEMP%/etgm-494-p151-20261106-0115-tests-r1/result.json`。PlanOnly/full均exit0，389源/63PNG/18引用，full0错误/73既有警告；0115-compile-r1/DLL为该轮唯一本票审查候选。独立命令执行已收，不重跑旧480/486/C结果，不以替身当原生持久化。
- `RecoveryCharacterCostNativeIlTests.cs`只读真实Foyer iterator/header/callback及候选IL，实际14/0、csc/checker exit0（0118-il-r1/run.log）。包装随后读不存在的compile.log返回1：csc无诊断故未建该文件，不是csc/checker失败；保留这一边界，不补造日志/回执或重跑。
- 原独立静态接受S2：selection首段不读fee marker，其它同步订阅读角色身份，9个实际flag path独立；临时标记只覆盖首yield599前的原fee callback，正常新选角不经本函数。票面2/4（本轮+0），S1/S2仅静态/替身/编译/IL；N1/N2不执行。三真实恢复生命周期、正常UI及低余额落盘均**未验证，需实机并先备份存档**。

## 原交付与保留（2026-11-06）

#480两提交及draft PR482已同步，43/0与21/0、最终编译/2/4边界保留；C PR472/479与2/3、2/4边界不混本票。#486候选`8a6d5f71`已安全检查六路径并推主题`fix/486-final-death-stat`，[draft PR496](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/496)保持open/unmerged，远端主题tip/PR head一致；2/4，S2仅独立静态/替身/IL/编译，不推main、不合并/关票/Release。#492/#494各1/4仅裁定，无代码/测试/PR，整体A–D目标仍未完成。这些是当时记录，#486当前合关见上。

00:35:41只读盘点本票四TEMP根：绝对路径、祖先/子项无重解析点，owner为本用户，无活跃消费者。轻量结果及唯一当前审查DLL保留，测试exe/投影源/IL依赖可再生。此前TEMP删除保护拒绝不换方法重试，local现役ApprovePlanSha256门仍BLOCKED，不用worktree remove绕过；只记清理范围/用途/阻断，不计字节/hash。主树他人游戏/进程/资源/正式插件不动。

#494原独立验证与静态已收、正文2/4（本轮+0）已回读；产品七路径提交`a14cd630`经安全检查正常推主题，draft PR514已回读open/未合并、七路径及tip一致，此前UNSYNCED已解除。原本文与短状态作为同主题文档更新，不重跑测试；不推main、不合并/关票/Release为当时范围，不覆盖2026-11-11现授权。完整A–D目标仍未完成，C证据不挪为A通过。

#494历史测试事前固定独占TEMP：0115-tests-r1/plan-r1/compile-r1及0118-il-r1；结果/run.log与该轮唯一审查DLL为原保留范围。01:19及01:38只读盘点四根绝对路径、祖先/子项reparse0、本用户owner、consumer0；投影/测试EXE/Cecil副本可退役但此前TEMP删除保护拒绝不改法重试，local现役ApprovePlanSha256仍BLOCKED，不用worktree remove绕过，不记回收字节/hash。旧清理拒绝与hashBLOCKED保留，本轮不触碰旧输出。
