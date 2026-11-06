# #564 枪魂：全灭唯一持有者与共享世界倒转

基线origin/main a3cf855f，过程中正常merge最新646808fe与开放#548/PR553、#558/PR561候选；不合并Gitea PR、不推main。[实际PR577](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/577)已open，初产品d80d86d4十五路径，PR相对main含两父依赖共25路径，远端files/head实核。父候选两项2/3不重计，本票协议192/0.192.0（初190被另会话#566占用、#570占191，已避开）。11个产品路径876增4删，三新文件378+341+109行。当前S1/S2有限STATIC/CLR/完整编译2/3，R1未实机，整体Goal仍active。

## 八项判定

1. 原版以`decompiled/ExtraLifeItem.cs:45/:73/:132`与`HealthHaver.cs:864/:872`为准。wiki [Gun Soul](https://enterthegungeon.wiki.gg/wiki/Gun_Soul)仅覆盖索引，前轮raw/fandom403，不造已读行为。原co-op `PlayerController.cs:4421/:4423/:4425`遇未ghost伙伴时先私人尸包/hollow/co-op死亡；既有hollow ghost只在`:4485/:4487`取得Continue复活。`:4444/:4446/:4455`原Continue先协程/FullHeal再DungeonReset，最后1血/Robot2甲，不是满血六甲。
2. 唯一伙伴、单时钟/暂停、单LastBonfire、唯一Primary房与本端visibility。四端没有一名唯一另一玩家；同一原Reset即使都调用，也会按各自Primary/visibility与随机/存档筛不同房/物。
3. 先死立即single回血/Reset拖活人；救全体扩大原单holder内容；只hostReset/client跳过留下NPC/门/placed物旧态。`Dungeonator/RoomHandler.cs:2641/:2647/:2653/:2657/:2697/:2711/:2717/:2726/:2841`证明原房筛、依赖奖励、事件、清敌、NPC、门与重新生成皆不可省。
4. 候选≤3：A全灭选一名holder保原1血2甲、一次世界倒转；A全灭救所有holder扩大原权利；B本人立即复活但不Reset删核心。采用第一项，不用D禁用省事。
5. 推荐A：全队真down后最低连接席位waiting一名持有者取得原Continue，其他人仍倒地等待正常救援，保本人原尸包与钱包；普通救起消waiting。明确这是四人新量词，原本地双持死亡在ghost动画窗存在顺序差异，不冒称原已有原子幂等。
6. 三新产品＋Lifecycle/Vitals/World/Rooms/Scoreboard/Mod/Protocol/Policy接线；F0计划/F1阶段回执/F2真实篝火上报，floor envelope与当前原身份门复用。无新存档/资产/哈希/registry框架、不删除旧保护。#548本人原恢复/HUD scope与#558私包直接保留；非联机原体透传。
7. STATIC：本端Trigger仅保原stop/meter/私人drop，原health死亡继续mod down保库存；host一名/成员/同层，阶段1准备→2实际房计划→3释放，各段重发/回执，不把SendRunPacket当可靠。原Dungeon IEnumerator完整转发，世界目标/实际Cell/房执行顺序/选择非AI产物由主机，guest不重掷，原NPC/门/occlusion/依赖尾保留；敌人现役spawn/snapshot。
8. 待原生：正常489/天然死亡、多持有者/多副本、普通救援、主客篝火顺序、独立探索/已奖Boss/依赖/NPC/门/实际生成、1血/Robot2甲/HUD/输入/fall/镜头与同层原包一次回收、包丢重传/退会换层。全部未执行，不强杀/开门/改库存造通过。

## 实际职责与边界

- 死亡只存本人的原pile，原489掉一同对象/本人币清零。保现役mod down库存，不调用原HandleCoopDeath的ResetToFactory销毁非持久装备来伪装忠实；这是兼容当前down规则的明确差异。所有原钱包/物品值不改。非holder不凭空得到GunSoul或甲，未选holder失物与等待保留。
- 最低connected waiting选择；TryBegin内部用现役IsCoopDown要求全灭。原RequestGameOver与Scoreboard.RosterAllDead两入口都走同一裁决，客机不抢结算。正常Restore取消waiting。选中remote标记消费先于phase3，防下一次全灭沿旧flags再触发。
- 个人直接用原ContinueDarkSoulResetCoop；仅该次原Dungeon.DarkSoulsReset外层启动抑制，真正世界原IEnumerator由本票运行。Continue中的CoopResurrectInternal(true,null)元数据证实零yield，两other stats与HUD沿#548定向本人；原teleporter/速度/临时击退无敌都保。后续原Dungeon设置真实CursedMaximum/Robot2；不套普通restore(true)的1HP尾。
- 时间敏感本轮未验；pause/fade由原native与阶段屏障保持。frame phase3才释放反向fade/暂停，native fall只选中者启动，NoInput→AllInput仍原HandleFallSpawn尾。该native fall不是新owned IEnumerator，退会/换层具体时序未验，不把CLR输入替身称原生。
- 房间主机按原资格加四人实际探索并集（Rooms记录真实可用远端/本人room）；新规则不让只客机探过的房因host OBSCURED漏reset。实际递归调用顺序含skip/reward记入typed steps，guest递归同次序消费，m_hasGivenReward与reset分字段，PreventStandardRoomReward仍原尾自己写。
- guest用applyingNetworkRoom窄scope允许原Unseal；不清guest权威敌人副本、跳过本端prototype/reinforcement/random/save条件，只重放host真正返回的非AI GenericIntro/tutorialTalk来源/variant/placement/字段/接口/trigger/path/hierarchy。原actor由当前spawn/snapshot，旧敌人reset走silent retired不当战死。host生成world广播先暂存至phase3，避免先到clone与guest清房互删。
- ExtraLife LastBonfire是单进程每层static，不是每holder原点。真实Update新生成房上报F2（重复按本slot序列），host以实际接纳顺序裁决一个world目标，selected/其它端都用同一host Cell；无篝火回Entrance。跨端现实同时先后不可测，按host顺序是明确新规则，不造“全球最后时刻”。
- F0内部边界校验一次到typed Frame/Step；原外层网关只分派不再重复length。结构/目标真实room及来源绑定只在接收边界。分片32条×32字节+28头=1052≤真实MaxInner1164。UDP没有可靠假设，阶段当前plan按0.15秒重发；ACK不是原生结果证明。当前窗口参与者/选择按同计划固定；重入/离线R1未验，不另造恢复引擎。

## 独立证据及真实失败

Pascal原生审计反驳“全holder满血”：原只单Continue、双持后死者OnPreDeath会FullHeal绕Die、最终cursed1/Robot2；本票采用全灭唯一holder新量词。早期STATIC栈/标签/dispatch/拓扑与reward混用意见被实际源码/IL反驳撤回，未据误报增加guard/第二字段。当前LIMITED STATIC ACCEPT，未发现新的已证实source阻断；不当native/full acceptance。

收尾审者再次误称“可选defer参数在原IL省略”导致栈错，主线只读Cecil实核四点052E/0578/058A/05B6均ldc0，原方法参数4/3加receiver正好adapter5/4，无须删参数或补第二次0。Pascal已撤回该阻断，当前LIMITED STATIC接受。新增四原metadata参数/前条ldc0断言，独立fresh结果496/0，不按C#反编译省写可选参数推断IL缺栈，不改产品；该结果仍非原生安装。

ArendtCecil只读ReadAssembly/Dispose：原RoomReset 658IL/0EH，0037 brfalse0087/003c首dependency；current Primary/OBSCURED/BOSS&&given才skip，非BOSS正常。02bc ldarg0/area→02c2 IsProceduralRoom字段，02e1 br080e；080e Pixelator.Instance→081f ProcessOcclusionChange返回Single/pop，后依赖递归仍在。原Dungeon状态机214IL/0EH；Continue39IL，Coop366IL真零yield分支，原Robot enum2/甲最终2。没有Assembly.Load或执行游戏方法。

主线测试完整三src直接csc＋十真实成员AST投影；native Continue/world/Room dispatch、CLR coroutine、Unity/physics/health/input与transport都是明示fake。四node复制datagram，真实drop begin/part、dup/reverse顺序；不是实际UDP/Steam。六合成IL加八原Cecil完整IL→opcode/label/命中MemberInfo映射→真实transpiler，未安装Harmony/Patch或执行原方法体；证明实际指令接点，非运行安装。

| 模式 | 自有TEMP直下目录 | compile/test | checks/failures |
| --- | --- | --- | --- |
| PlanOnly | etgm564-p417-plan-f4d8dc92b1e64d55ba957c6d52a1c7ae | 未编译 | 394src/63PNG/18refs |
| 初full | etgm564-p417-full-dc2cc7d41f22455cb1d0c480cf1d0b35 | 0/未运行 | 非final，73warning |
| full-r2失败 | etgm564-p417-r2-0d878f7c4ed6470fad044d0c9cd77d937 | 1/未运行 | RuntimePrototypeRoomData三CS0029 |
| full-r3 | etgm564-p417-r3-d794cb6a605c416eaf967b8cda8dd51a | 0/未运行 | 真类型修后73warning，非192final |
| 初none | etgm564-clr-none-0b32a9c9f3be4fa3bd7a419c1d94d386 | 0/1 | 470/1，remote waiting未消费真bug |
| none-r2 | etgm564-clr-r2-6092480048b04ae784629f7d81e54094 | 0/0 | 470/0，未192 |
| none-r3 | etgm564-clr-r3-8306a8bde123491fad008e558728a611 | 0/0 | 476/0，192＋六合成IL |
| select-last | etgm564-clr-select-d0af4dcbac5a4f41ba5c4d882ae8f0db | 0/1 | 476/1 |
| client-reroll | etgm564-clr-reroll-b5c12e20d2ce455196c9323cbe71b7e9 | 0/1 | 476/204 |
| release-armor | etgm564-clr-armor-9e510e38bff7475ea258cf7d2d0916b5 | 0/1 | 476/2 |
| final-前边界/metadata | etgm564-clr-final-5bca11404baa495f930e1b329d989627 | 0/0 | 484/0，八nativefall输入归属 |
| full对应 | etgm564-p417-final-c658c18e817149cbaea896988f8e7c5c | 0/未运行 | 394/0error/73warning |
| final2 | etgm564-clr-final2-11786dd57cbd46baa7dcaa187c02c4ae | 0/0 | 484/0，kind3边界缩到真实用处 |
| full对应 | etgm564-p417-final2-2ab59a598bf747c7a58e97a5c31e369e | 0/未运行 | 394/0error/73warning |
| metadata-final | etgm564-clr-metadata-8b1b6c49bf374b51a8b9bb9ec2cba5f7 | 0/0 | 492/0，八完整原Cecil接点 |
| 最终full | etgm564-p417-metadata-3f3ef296eb774b5ebf7f55778ef2a26b | 0/未运行 | 394/0error/73warning |
| 原callstack补证 | etgm564-clr-callstack-65ca6fe310eb41b1ade432d5d3a7cc41 | 0/0 | 496/0，四可选默认参数/receiver实核 |

唯一合法PR417入口来自etgm-414-audit工具c9be5d38/tracked clean，全部源指定本票src/freshTEMP、不RetainCandidate，child EXITED/waited/drained，scratch/DLL工具自清，仅result.json。r2三类型错误只改显式RuntimePrototypeRoomData后新fresh通过，旧失败不重跑/不改写。

初CLR470/1是真产品重复等待触发，未改fixtureassert：TryBegin全灭内部门与phase3remote flags消费修后470/0。三负控单source mutations各1、compile0/test1及预期FAIL；runner后来尝试换reroll针但该新针未运行，已恢复实际跑的原needle（returntrue→false），真实204失败不丢弃，不伪称新版另跑。exact FAIL门现保；编译失败绝不当负控。492与484的附加断言后，三负控仍是476范围，不转写新增断言已过。

所有CLR窗都有compile/test双流drain/wait与终态，cleanup均BLOCKED: OUTPUT_HAS_LIVE_CONSUMER；脚本exit1仅清理阻断，不能把test0改失败也不能称scratch已清。各保exe/ProductMembers/四依赖副本及轻量result/log，变异窗另有ProductMutation；不续删、不改consumer filter/换入口，未知consumer保持阻断。产品full自清与CLR阻断分列。没有游戏SteamUnityWwise/native/存档资源/正式插件方法执行，没有WINDOW，N/T不适用。

## 矩阵、交付与收尾

| 死亡族机制 | 原源/现役 | 本轮 |
| --- | --- | --- |
| 团队down/救援 | Lifecycle:206/#6/#413 | 不重做 |
| 友情饼单目标原满血 | HealPlayerItem:31/#548 PR553 | 父2/3不重计 |
| Clone全灭回层 | ExtraLife:109/#521 PR526 | 2/3不重跑 |
| 枪魂私人包 | PlayerController:5226/#558 PR561 | 父2/3不重计 |
| 枪魂全层倒转 | Dungeon:1652/Room:2639 | 本票A唯一holder |
| Pig/Junkan | PlayerController:4846/:5052 | 先分纯恢复同步，不凑票 |

开场437allIssue/70openPR/3milestone全分页；后刷新443allIssue（9页末43/10空）、76openPR（50+26/3空）与3milestone（2空）全读。#564正文/评论0、父#6/#7/#521/#558全唯一评论34/12/3/1核。main最新646808fe同步；#566190/#570191不碰，本票192。原本猜563被外部先占，API实际Issue564，没建563树/没按猜号改他票。

实际PR577保持open，明确源码/测试/短状态/专题15路径，每待推提交（含本地合依赖的提交）安全检查，正常topic push核head；不整库暂存或Gitea merge/main push。Issue2/3（本轮+2）与201字评论已实写/回读，未关闭。

API根`%TEMP%/etgm-gunsoul-reset-api-95748be9961c49a8be1f8ba528de2482`一次清理在CreateProcess前被策略拒绝，命令内路径/owner/祖先/consumer核验及删除均未执行；保持BLOCKED、不续删/拆项/换入口。四JSON无凭据、最后payload仍为收尾修订输入，不称已清；与CLR consumer阻断及完整编译自清分列。所有旧BLOCKED不续删，local/资产/资源/存档配置/.codegraph不触，不统计回收量。
