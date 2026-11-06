# A：元进度与存档归属

更新：2026-11-06。A38继续，C45已裁；B44先行矩阵与#554候选见[B专题](content-ownership-b-20261106.md)，D未完成。主线`cb449b38`；本树只快进自有已审PR532父`e62f7a86`，不合并PR。A已同步候选与验收保留，本轮不重跑A旧窗口；#543/#547后续结果已从实时票面及自有专题核读，不从V47重做。

## 边界

- 原任务不游戏/Steam/任何进程启停，不操作或复制玩家存档，不执行真实Save/SetFlag/SetCharacterSpecificFlag/RegisterStatChange。普通CLR显式替身、只读Cecil允许，不执行游戏方法体。
- 主树tracked dirty或EtG运行只读/Issue；每段编辑/验证/提交/推送同次fresh核空闲，只编辑自有worktree。主树不切分支，不reset/rebase/覆盖他人工作，规则/README保持。
- 主树CodeGraph优先，独立树无索引；反编译/真实资源是事实源，wiki只索引。列表全分页，相关正文/全部唯一评论核；持久化统一**未验证，需实机并先备份存档**。
- 静态/替身/构建/IL不代正常Unity/Harmony/双端/存档；未用WINDOW，N/T不适用。只主题推送+draft PR，不main/合并/关票/Release或部署。

## 当前矩阵（38项）

| ID / 子项 | 归属 / 进度 | 原生与当前合同 | 结论/剩余 |
|---|---|---|---|
| A01 全局flags | 个人 / 回写各自存档 | Stats22/450；HostCheckpoint301；#14 E14 | 既定：生成不复制m_flags |
| A02 角色flags | 个人 / 回写各自存档 | Stats480/499；Past replay；#108–114 | 既定：本人账号/角色 |
| A03 session统计 | 个人 / 回写各自存档 | Stats422/324/201；checkpoint275；#7 | 既定：原增量与恢复分开 |
| A04 成就提示 | 个人 / 回写各自存档 | Stats465/1081；#14 | 沿原生：合法writer触发原条件 |
| A05 Boss首杀 | 全队共享 / 回写各自存档 | AIActor2983；Bro24；Statues129；#504 | 已定待实现：2/4，22普通原旗候选52/0/IL17/full仅离线 |
| A06 Dragun个人条件 | 个人 / 回写各自存档 | AIActor2984–2996；#505 | 已定待实现：2/4，182新73/0/IL20/full仅离线；181旧保留，模式留B |
| A07 原生击杀累计 | 全队共享 / 回写各自存档 | AIActor3013；Stats431；#506 PR528 | 已定待实现：2/4，48/0替身/18/0只读IL/full仅离线 |
| A08 mod击杀结算 | 主机权威 / 仅会话内临时 | Combat1054/1123；#436 PR437 | 既定：信用/世界Boss数，不写永久累计 |
| A09 KillsThisRun | 个人 / 仅会话内临时 | Health741；DeathPage240/248 | 既定：旧本地双人页不代永久统计 |
| A10 倒地次数 | 个人 / 仅会话内临时 | Player4458；Lifecycle525；#413 | 既定：救起倒地不永久+1 |
| A11 普通最终死亡 | 个人 / 回写各自存档 | Player5096；#486 PR496 | 已定待实现：2/4，22/0/IL10/full仅离线 |
| A12 Frifle普通猎杀 | 个人 / 回写各自存档 | AIActor2974；Hunt108；#492 PR522 | 已定待实现：2/4，41/0/IL19/full |
| A13 石柱/领奖 | 个人 / 回写各自存档 | StatueDeath139；35114/3；#512/#10 | 已定待实现：2/4，PR525/84/0/IL29；领奖另验 |
| A14 铁匠四材料 | 个人 / 回写各自存档 | base_forge真实FSM；348/351/349/350；#10 | 沿原生：先取后写，四true→Spawn303→50120 |
| A15 机器人电视 | 个人 / 回写各自存档 | FSM Test409→Set51101→Take409；#10 | 沿原生：本人unlock，原非原子不改 |
| A16 Ox跨局层数 | 个人 / 回写各自存档 | Dungeon458；ArmQuest19/107；#10/#14 | 缺证/移交：本人5→0，不复制host层数 |
| A17 臂/气球持有 | 个人 / 仅会话内临时 | 415/416；PickupState35/50；#10/#13 | 缺证/同步移交：跨端对称消费未证 |
| A18 Tailor/Tinker | 个人 / 回写各自存档 | SherpaDetect47/Take53/75；Shortcuts | 沿原生：同一Sherpa，付款本人 |
| A19 霸权币余额 | 个人 / 回写各自存档 | Currency131；FourPlayerMeta22/114 | 既定：实际拾取者，不套coin共享 |
| A20 前厅meta库存 | 个人 / 回写各自存档 | MetaShop273/278；ShopItem630/649 | 沿原生：本人买者unlock |
| A21 偷窃解锁 | 个人 / 回写各自存档 | ShopItem604/607；#10/#442 | 既定：行动者，不以仇恨授全队 |
| A22 角色/续局费 | 个人 / 回写各自存档 | 9真实prefab；5/7；#494 PR514 | 已定待实现：2/4，继续免再费，新费/unlock保持 |
| A23 服装/枪皮肤 | 个人 / 回写各自存档 | 7具Costume25/112；AlternateGun70 | 沿原生：本人过去/皮肤位 |
| A24 Ledge任务 | 个人 / 回写各自存档 | shared_auto_002 28525/28540；#10 | 沿原生：本人领奖、Cultist7拒绝 |
| A25 Hector | 未裁 / 未裁 | 无绑定具名源/FSM | NO_SAMPLE：不猜Hegemony/Ledge或不存在 |
| A26 六角色Past | 个人 / 回写各自存档 | Pilot284/Marine251/Guide270/Convict332/Robot265/Bullet360 | 缺证：B参与者/场景未闭环，保原屏障 |
| A27 Cultist过去 | 个人 / 回写各自存档 | CoopPast96/123/124；Stats504本地P2 | 缺证：四网络席不是原P2 |
| A28 Infinilich | 个人 / 回写各自存档 | Infinilich230/264–281；#99/#12 | 缺证：白名单不证Clockhair/writer |
| A29 原槽续局 | 个人 / 回写各自存档 | SaveManager28/213/313；#480 PR482 | 已定待实现：2/4，173/43/0/IL21；持久化BLOCKED |
| A30 楼层继续/永久档 | 主机权威 / 仅会话内临时 | SaveButton；Manager1561/1574；checkpoint275 | 既定：楼层边界，不回滚永久flags |
| A31 EncounterCount | 未裁 / 未裁 | Stats1036/1048原GUID+1；AIActor3027 | 缺证：CatThrone/Ticket阈值冲突 |
| A32 永久清层次数 | 全队共享 / 回写各自存档 | Dungeon1410–1458；AIActor3187；#508 PR535 | 已定待实现：2/4，183/97替身/IL22/full仅离线，不重放后段副作用 |
| A33 到达层/开局次数 | 个人 / 回写各自存档 | Dungeon483/826–884；Generation30/531 | 沿原生：本人装配原writer，RAT两条件 |
| A34 Ruby重铸 | 个人 / 回写各自存档 | FSM Take440→Set51501→Give440；#10 | 沿原生：本人位/重给/拾取缓存分开 |
| A35 Master三账 | 生成事实全队共享 / 永久各自档、run仅会话内 | Room1376/1439/1486/1487；Pickup1087；#543/#547 | 部分：两票均2/4离线，生成记本人run/领取不双计；房级无伤来源consumer移交#6/#10/#14 |
| A36 Key专累计 | 全队共享 / 回写各自存档 | KeyBullet65/67；Key67/Chance-1；#515 PR542 | 已定待实现：2/4，184/107替身/IL27/full仅离线；Cheese原两writer各记 |
| A37 TIME_PLAYED | 个人 / 回写各自存档 | Player2040/2042；Stats123；#440 | 沿原生：本人unscaled，不复制host秒 |
| A38 COMPLETION_TIME | 未裁 / 未裁 | TrackedStats21，无producer/consumer绑定 | 缺证：不拿其它用时代入 |

分类：既定9、沿原生10、已定待实现10、部分1、缺证7、NO_SAMPLE1，共38；不是全成就/stat穷举或完成率。

## #504最小候选与真实资格

选择全队共享 / 回写各自存档 / 主机裁决后广播。只三处真实普通Boss奖旗输入：AIActor.HandleRewards动态FlagToSetOnDeath、BulletBroDeath.OnDeath最终无另一Bro、BossStatues.OnStatueDeath原NumLivingStatues=0。22限定原flag，主机已有true仍发本次资格，不复制旧档、不凭身体死亡/健康条/enum名字授旗。

- 实际enemies资源32个SetsFlag绑定：21普通actor绑定（Gull含Summon共10100），排6Past/2教程/2NONE/Infinilich；Bro直接10010、Statues10160纳集合。Rat第一阶段NONE、机甲实际10220，producer就是AIActor动态绑定，缺controller hardcode不构成NO_SAMPLE，不降22或添Rat分支。
- 原source调用通过定向transpiler同栈`SetSharedBossFlag`，先原SetFlag再true/22/network-host发布。不全局GSM观察、不捕获Activation或参数化FSM任意写、不GetFlag抑制，不新guard/engine。原SetFlag的m_flags、成就与10500本端Beastmode options消费者保持，B模式/平台仍未验，不用原consumer冒充世界模式成立。
- 五产品源：新BossFlagProgress与Mod/World/Protocol/Policy；协议180/plugin0.180.0，E9事件20B(eventId/binding/原flag)、EA ACK12B、run/Event ReliableNoNagle。事件时连接观众、原binding ACK/0.35s重发、一次本人原SetFlag(true)，换绑定/晚加入不补历史，same run换层保applied，新wire/epoch清delivery。ACK只确认消费尝试，不代存档。
- 05:36:13同次main0/EtG0创建独立树；间歇busy只读，05:42短空闲后的写前门已重开，不沿旧数操作。05:48:41.989空闲写五源；独立静态三source/22/接线已有限接受。首句无真实反例的ACK失败猜测已按实际上下行反驳并撤回，不改正确代码/加guard。
- 05:55:44同次空闲写三测试；真实工具Harmony仅patchCLR FakeActor奖励/FakeBro/FakeStatues与显式GSM旗/成就替身，完整BossFlagProgress/Protocol/Policy/ReliableStream参与，不引用或执行游戏模块。05:57:45空闲把未执行runner写52，NumLivingStatues断言按真实自动属性get/set，不误猜field。
- 独立新r1各段fresh main0/EtG0：05:58:20 CLR实际52/0、csc/test exit0，52本票source/接收/22旗/排除集合/原Bro与Statues模型/ACK等，不代真实资格；05:58:26 PlanOnly exit0（390源63PNG18引用）仅输入；05:59:42 full exit0、0错误73既有警告，compiler自然EXITED/drained，唯一TEMP候选保留未部署。
- 06:01:00首次只读Cecil r1 actual17/0、csc/checker exit0：原SetFlag/Beastmode、动态actor flag、Bro10010/Statues10160、候选原写先于发布/22集合/三source/本人消费/dispatch/reset/180接线已核，不执行游戏方法体，不复制游戏模块。独立静态与命令执行分责，不以通过数或原consumer代原生。

新四独占TEMP事前限定`etgm-504-p180-20261106-0557-tests-r1`、`plan-r1`、`compile-r1`、`il-r1`，旧窗口不重跑。S2仅按原票离线条件勾，2/4（本轮+1），N1/N2未勾；十路径安全主题提交并开放draft PR530。静态误含Check声明的53/18计数猜测已按实际52调用/15调用+循环2与真实52/17输出撤回，不改正确runner或重跑。真实Unity/Harmony/普通双端/退出/恢复/平台/落盘未验证，需实机并先备份存档。未用WINDOW，N/T不适用。

## 已交候选与剩余

#492 PR522/2/4、产品0ab868cd/tipce33b14d普通资格→本人Contains/Force，41/0/IL19/full；四真实雕像空GUID仅实证排除。旧r1缺ReliableTransactionReceiver编译失败与PlanOnly参数冲突保留，r2不重跑。#512 PR525/2/4、产品d467e3d1/tip45cc5e31，base #492主题，真Kali→本人35114/3、84/0/IL29/full，不混领奖36014/5币。

#506 PR528/2/4、产品890085ff/tip1d161b2d，真实GSM IncrementStat返回后观察、AddStats历史不纳；48/0/IL18/full，E7/E8独立179，不混猎杀。#494 PR514/2/4、tip0a4d180b本人继续免再5/7，21/0/IL14/full；包装缺compile.log返回1保留，host成功快照覆盖临时fee，不称所有恢复永久双扣。#480 PR482/2/4保43/0/IL21/full原槽、#486 PR496/2/4保22/0/IL10/full本人終局；全部native/持久化未验。

#508/PR535、#515/PR542均2/4已同步，183的97/22与184的107/27离线证据保留。#543/PR546和#547/PR550均2/4，185的125/33、186的136/39及full仅离线；原1486永久+1/1487 run++按生成分享，领取仅诊断不再双计。房级无伤consumer/恢复先后仍缺证，不新guard。Key真实67/Chance-1、Springheel>14，Cheese两writer各记，不按actor压一次。铁匠/TV/Ledge/Ox/Ruby继续#10；B44六Past/Clockhair参与者与临时Paradox纹理缺证，保已有屏障，不授全队六Past。Hector/CatThrone/Ticket/COMPLETION_TIME缺证不猜。

## #505当前子候选

选择个人 / 回写各自存档；复用权威原枪龙奖旗资格，不把主机限定角色结论授全队。原AIActor2984–2996在10500/19001后读本机PrimaryPlayer.characterIdentity，Robot/Bullet/Eevee分别10501/10502/10504；不要求本人存活，不新角色/数量/资格。

- 06:07:09同次main0/EtG0从origin/main建独立`etgm-505-audit`，06:07:12再核空闲仅ff自有PR530父6974367c；父仍draft/open未原生验收，child以`fix/504-personal-boss-flags`为base，不合并PR/重复算父验收。
- 06:07:48空闲写三产品源：既有BossFlagProgress接收dedup内先本人普通flag，再仅10500/19001就近按本人原三if写对应位，主机原条件不动；Mod181/plugin0.181.0、Protocol181。不新消息/opcode/helper/ledger/存档结构/guard，不传host角色，不加活人门。普通/组猎杀、累计、Blessing/Turbo/Beastmode/Past保持另票，原SetFlag本端consumer保持不代B模式验收。
- 同段三测试：完整181产品/Protocol/Policy/ReliableStream+真实工具Harmony只patchCLR显式actor/Bro/Statues/GSM/character替身，不引用或执行游戏模块。独立06:09:15 fresh main0/EtG0首次新r1实际73/0、csc/test0（父普通回归52+六普通/高级×身份组合各3+ordinary/nonDragun/rebind3），只证明按本人原条件/不新增alive门，不代实机倒地身份时序。
- 06:09:22 PlanOnly、06:10:38 full、06:11:57 IL各段fresh main0/EtG0。PlanOnly exit0/390源63PNG18引用；full exit0、0错误73既有警告、compiler自然EXITED/drained，唯一私有候选未部署。首次只读Cecil实际20/0、csc/checker0，本人Primary getter/identity field、10500/19001与三原位、无alive/other-player门均核；只读原模块/候选，不执行游戏writer。未执行前“19001仅cctor”静态猜测已按当前if和首次真实IL证伪，不改正确断言或重跑。
- 新r1事前独占TEMP `etgm-505-p181-20261106-0608-tests-r1/plan-r1/compile-r1/il-r1`，各独立目录，Plan/full沿PR417现役工具；旧父/其它票窗口不重跑，独立静态与命令执行分责。

S2仅按原票离线条件勾，2/4（本轮+1），N1/N2未勾；八明确路径待安全主题提交/child draft。真实Unity/Harmony/角色/加载/null身份时序/正常双端/退出/恢复/落盘未验证，需实机并先备份存档。未用WINDOW，N/T不适用。父180和其它旧窗口不重跑，不把子回归改写父原生结论。

首次181主题`73eab179`安全推送后开放PR532，实时列表发现并行PR531/#529 Spice也用181（此前为避让PR530改181/EB）；本票不改他人候选，自行改182/plugin0.182.0。181 r1通过保留为旧候选，不代182。06:15:51同次main0/EtG0只改版本/测试断言与当前摘要，三角色业务/E9形状不变。新r2事前独占TEMP `etgm-505-p182-20261106-0615-tests-r2/plan-r2/compile-r2/il-r2`，每段fresh门。

182新r2 CLR73/0/csc-test0、PlanOnly0与full0/390源63PNG18引用/0错误73既有警告、自然EXITED/drained已收；06:19:29 IL门EtG运行，未跑/未建输出，前三段不重跑。06:25:28.11独立fresh main0/EtG0后首次182 IL完成20/0、csc-checker0，只读当前原模块/182候选，不执行writer。最新182离线齐备，修正安全提交/主题同步已收，PR532保持draft/open；原生/持久化未验，旧结果不改写。

## 交付与清理

#504已交PR530/2/4，产品fade8d80/tip6974367c安全只推主题，旧52/17/full离线保留。#505八路径`73eab179`于06:13:40暂存、06:13:56提交、06:14:11推送各fresh main0/EtG0并安全检查；06:14:42开放child PR532。182六路径修正于06:31:12暂存/06:31:26提交`df834d5e`安全通过，push前busy的UNSYNCED保留；06:36:27 fresh空闲只推主题、远端tip一致并解除。PR532回读draft/open/未合并与八路径，base为PR530主题。两当前文档最终更新另作安全主题提交。不main/合并/关票/Release或部署，主树HEAD/origin/main仍cb449b38；总A–D未完成。

Plan/full scratch由现役工具清，保唯一私有候选与最小结果。06:03:29只读核新四根全部绝对路径/祖先/子项reparse0、同用户owner、活跃消费者0。CLR EXE/Harmony四工具DLL/IL EXE/Cecil可退役残留，但旧TEMP保护拒绝不换法续删；worktree历史tracked local已materialize，旧ApprovePlanSha256门BLOCKED，不remove绕过。不统计回收量/hash，不碰正式插件/资源/存档配置/.codegraph，清理不改变判定。

#505的181 r1四根06:13:40、182 r2四根06:26:41分别只读核全部绝对路径/祖先/子项reparse0、同用户owner、消费者0。保最新182唯一候选和最小结果；旧181候选/两轮CLR EXE与Harmony/Cecil副本可退役，但已有TEMP保护拒绝不換法續刪，worktree旧local哈希门不remove绕过。未新增hash/回收量记录，未触正式资源/存档配置；已结束窗口不重跑。
