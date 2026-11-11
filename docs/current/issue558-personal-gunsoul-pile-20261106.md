# #558 枪魂：本人尸包不进入公共F掉落

基线cb449b38 / 协议151，独立分支fix/558-personal-gunsoul-pile。[实际PR561](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/561)已open，初实现dfd775e0六路径、远端文件/head实核。Issue558当前2/3（本轮+2），产品两src仅41增0删：新GunSoulPile37行、Pickups接线4行。STATIC有限接受；源码绑定CLR46/0与合法完整编译成立，R1未原生。保持open、不合并、不推main、不实机/部署/发行。

## 2026-11-11 主线整合检查

基线PR741 `ede93740`，原PR561正常merge的独立候选`456df46b`，与#500/#517顺序整合为`0ab1c484`。当前协议244/0.244.0不改；下文旧PASS/依赖失败/清理拒绝保持历史原义。

独立候选完整编译434源、0错误/73警告；模型正例compile0/test0、46/0。三单源负控均实际compile0/test1，drop-gate 46/9、public-observation 46/10、scope-clear 46/19，完整终点且命中目标FAIL，不把wrapper0当变异产品通过。组合再编435源/63PNG/18引用、0错误/73警告并复验46/0；受检投影无Git差异，不称组合重跑负控或所有外部程序集逐字相同。独立静态确认原生源码唯一DropPassiveItem(PassiveItem)接点及私包scope；Harmony合成指令与伪掉落/grounded/Unity/transport模型不是真实安装或致死回收验收。

命令与原日志在`%TEMP%/etgm-triage-20261110/parallel-558-r1/`及`integrated-500-517-558-{build,models}-r1/`；模型内部结果`%TEMP%/etgm558-parallel-{none,drop-gate,public-observation,scope-clear}-r1/`和`etgm558-integrated-none-r1/`。模型生成输入/EXE/依赖副本与full scratch已清，保轻量结果/日志及当前组合DLL。旧拒绝范围不动。

**当前进度：已勾 2/3（本轮 +0）**。整合PR合入后按用户口径关闭#558/原PR561；R1及完整GunSoul/Bonfire Reset缺证不补成通过。未实机、部署、发行，未用WINDOW，N/T不适用。

## 八项判定

1. 原版：wiki [Gun Soul](https://enterthegungeon.wiki.gg/wiki/Gun_Soul)仅覆盖索引，raw两次及fandom均403，未读内容不作事实。`decompiled/ExtraLifeItem.cs:106/:132` DARK_SOULS触发；`PlayerController.cs:5226/:5235/:5237/:5243/:5252`创建尸包、标本人IDX、存钱包并清本人钱包，仅可丢/非PersistsOnDeath/DARK_SOULS被动转包，末尾隐藏物品。不是丢全inventory。
2. 假设：原同进程TargetPlayerID区分本人；四端各自Primary/IDX不能把私人失物自然解释成主机公共装备。
3. 破坏：原DropPassiveItem postfix进入ObserveLocalDrop/pending/OnGrounded。host世界注册、client隐藏并托管重造，撞原包同对象引用；即使表现同步完美仍要决定死者失物能否转赠。
4. 候选≤3：A当普通F共享物会改TargetPlayerID与原物回收；B保本人原包/原钱包，普通F不动；D去掉掉落/回收会删原内容。
5. 推荐B：尸包是本人失物，不是分享操作。原`PileOfDarkSoulsPickup.cs:88/:90/:99/:106/:175/:177`保一次Pickup、本人钱包加回、同对象被动与本人Interact。其直接Pickup不重加TargetID门，正常交互仍按原Interact资格。
6. 影响：仅DropPile唯一DropPassiveItem调用点与两个既有公共drop入口，不动协议151/版本/数值/资产/钱包writer/Reset。普通F丢489和其它物仍走原共享规则；包视觉同步不属于本票完成声明。
7. STATIC：原callsite只换静态adapter并保IL标签/异常块/原返回；同步bool只包该native调用，必要try/finally清scope、不catch。private scope放行公共F的drop资格门、Observe早退；其它门保留。
8. 待原生：真489正常致死/回收一次、原物与本人余额、他人不得私包、主客互换及四端、正常F仍共享、异常/死亡恢复与换层后无遗留。完整GunSoul复活/Bonfire全层Reset规则尚未适配，不借本票勾它。

## 实物、真实阻断与独立STATIC

UnityPy1.25.4只读brave_resources_001/shared_auto_001/shared_auto_002：真489 pathID -7396386452259082153，ExtraLifeMode1、consumed0、DropDarkSoulsItems1、CursedMax1、BonfireSynergy1、PersistsOnDeath0、CanBeDropped1、+1Health、Excluded178、bonfire ref -5991598284731869961。311是Clone mode2，不猜ID，不执行对象或写资源。

Pascal反驳初两接线方案：EquipmentDropAllowedPrefix在Drop之前按localDowned拒绝，属于枪魂死亡真实状态，不是理论竞态。现只在既有入口判断后加private scope早退true，旧普通F/恢复保护不删。原PassiveItem.Drop→DropItemWithoutInstantiating→SpawnInternal当前同步栈没有第二DropPassiveItem，不增嵌套item registry。

私包不新登记pending/net/escrow/retired项；原回收沿既有ClientRecoveryBlocked/CheckpointLocalBlocked门，随后FilterEquipmentPickup查不到本包物即true，不新增绕恢复保护。原ExtraLifeItem.Pickup重订OnPreDeath不改。该unknown回收与钱包/本人IDX是STATIC事实，不是fixture模拟钱包来冒原生。

Pascal有限STATIC接受；早期把“完整37行新文件”误读为“完整Pickups”已撤回。新37行direct csc，真实Pickups/PickupState六成员AST投影；原drop/Grounded/recovery/Unity/trace都是fake，真正完整产品编译另由PR417证明，不要求把整Pickups造一套fake引擎。

Arendt只读Cecil：DropPileOfSouls void/0参/0异常块/115IL；唯一DropPassiveItem(PassiveItem)→DebrisObject在0x011C。TargetID/装币/清币在先，原drop后passiveItems.Add与enabled=false，最后ToggleItems(false)。只ReadAssembly/Dispose，不Assembly.Load或执行native。

## 验证与失败保留

合法工具始终`etgm-414-audit/tools/build_review_candidate.ps1`，工具HEAD c9be5d38、tracked clean；源指定本票src、fresh TEMP、不RetainCandidate。PlanOnly exit0，390src/63PNG/18refs，未调用csc。初full exit0/73warning但未加入prefix早退，不能代final；新final exit0/0error/73warning，child EXITED/waited/drained，scratch/DLL均自清，仅result.json。

| 模式 | TEMP目录 | compile/test | checks/failures |
| --- | --- | --- | --- |
| PlanOnly | etgm558-p417-plan-419ba0465dc540539dc64db4b8f1c4e9 | 未编译 | 输入计划 |
| 初full | etgm558-p417-full-c4e06322e3ad4789b31f4b31731bf4f5 | 0/未运行 | 非final |
| final full | etgm558-p417-final-7d4535ba28c941d5bced43a107870b82 | 0/未运行 | 完整产品编译 |
| 初none失败 | etgm558-clr-none-0f0b2e69313a47e8b1e73cd876eddb61 | 0/-532462766 | 无SUMMARY |
| none-r2 | etgm558-clr-none-r2-c13aa23b57db4d08917b2b80c3e7f216 | 0/0 | 46/0 |
| drop-gate | etgm558-clr-gate-5d93c59e7559458aba73d0926ea449f5 | 0/1 | 46/9 |
| public-observation | etgm558-clr-observe-b14c80430e604d9b9ddedb4e4cd6ba7a | 0/1 | 46/10 |
| scope-clear | etgm558-clr-scope-e1c3329746a44160b38a0b7c543dfe61 | 0/1 | 46/19 |

路径均为本用户%TEMP%直下。首CLR在真实Harmony.AccessTools初始化缺MonoMod.Utils，runner记CLR_SUMMARY_MISSING、checks0；不可写46通过。Cecil实际refs为Utils/RuntimeDetour/Cecil三依赖，仅补runner装载及清理副本，产品不变；新fresh重测成功，旧失败不改写/不重跑。

fixture207行、runner152行：完整新产品加六真实成员，2端×2落地状态、原返回/异常清scope/普通F/非会话、真实Harmony CodeInstruction copy/Calls与合成IL。46=循环36+例外3+失败恢复1+离线2+IL4。三负控各只改单源needle一次，实际test1/FAIL证明检出，runner0只表示抓到预期失败。没有执行Harmony.Patch/Unity/Wwise/游戏方法体；不等于原生IL hook、钱包/复活或网络验收。

Arendt独立执行，主线及Pascal均实读四JSON/test.log与final full，46/0、46/9、46/10、46/19相合；Pascal后一个汇总管道语法失败不算新验证，不影响此前已实读结果。每窗双流drain/wait/exit，scratch/EXE及四依赖副本已删，只保三轻量文件。PS parser0与diffcheck0不是行为验收。未用WINDOW，N/T不适用。

## 族矩阵、去重与交付边界

| 机制 | 原源/现役 | 归属 |
| --- | --- | --- |
| 团队倒地/救援 | PlayerController:4458/Lifecycle:206 | #6/#413不重做 |
| 友情饼单目标原满血 | HealPlayerItem:31/:86 | #548/PR553已交2/3 |
| Clone全灭回层保装备 | ExtraLifeItem:109 | #521/PR526已交2/3 |
| GunSoul私人失物 | PlayerController:5226/PilePickup:88/:175 | 本票B |
| GunSoul/Bonfire全层Reset | Dungeon:1652/:1694 | 尚未适配，不交空骨架 |
| Pig/Junkan牺牲 | PlayerController:4846/:5052 | 先分纯恢复同步，不凑票 |

初B“本人复活+单RunPacket要求host Reset、client跳Reset”已独立证伪：原协程混本人/世界，Room.Reset涉及NPC/doors/placed物/奖励；RunPacket仅scope封装，UDP非可靠/去重。不能删client Reset就称忠实适配。A等全灭也须逐owner恢复，不能全员直接满血。本票是A/B共同必要的私包前置，不缩Goal。

本轮最新main仍cb449b38，allIssue436（9页末36/10空）、openPR68（50+18/3空）、milestone3（2空）已全读，#559等其它会话在办不触。#558正文/评论0，相关#6/#7/#413/#521/#548正文与34/12/8/3/2唯一评论前轮已核。#457/PR461和#458/PR462现均真实src，1/3与2/3，不再称只有提案；#541/PR544亦真实现不重做。

本票仅自有audit工作树；明确六路径提交、每待推commit安全检查、正常topic push与PR head回读。Issue正文已更新2/3（本轮+2），167字结论评论已回读，未关闭。首次普通git add因稀疏定义未含新专题拒绝该路径，未提交/推送；实核部分index全为本票后使用同六明确路径add --sparse，正常提交，不清他人index。

API根`%TEMP%/etgm-gunsoul-api-65746921cdd94bd5b96c6e680ab33723`一次清理在CreateProcess前被策略拒绝，命令内绝对路径/owner/祖先/consumer检查也未执行。保持BLOCKED，不重试/拆项/换入口，不能称已清；四JSON无凭据，最后正文payload仍为本次收尾修订输入。测试scratch自清成功与本API阻断分列，不统计回收量。所有旧BLOCKED不续删，local/正式插件/游戏资源/存档配置/.codegraph不触，原始测试证据不进Git。
