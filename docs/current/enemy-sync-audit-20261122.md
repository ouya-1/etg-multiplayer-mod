# 敌人同步全量复审（2026-11-22）

## #1420 Devolver命中权威

基线 `e6f5ceb8`，修复PR #1421，compat338/wire255。已复核40张开放Issue、3个里程碑；本项无重复修复票。针对真实 `DevolverModifier.HandleHitEnemy` 回调，普通弹碰撞和BasicBeamController帧处理内先保留本次实际伤害请求，在原生概率与层级选择执行后把退化目标附入首次发送的0x20包；不重发同序号的升级包。0x28类型使用32B旧头及按顺序16B GUID目标，允许仅效果的零伤害请求。沿现有重试、去重与预算延期；主机先落真实伤害并记录ACK血量，再调用原生Transmogrify，致死跳过。无直接伤害及延迟伤害前的退化不补造伤害；主机原生入口保留，不给复制体设置ParentRoom。

补充核实：`HealthHaver.IsVulnerable` 的getter本身读取 `!spriteAnimator.QueryInvulnerabilityFrame()`，所以前轮“无敌帧OnHitEnemy可达”不足以证明可成功换体。该路径仍按原生资格判断，不能把设计疑点当新产品缺陷。

独立静核检出初稿统计错误：30血受6伤害后退化，原生Erasure清除剩余24血被追加到玩家及房间伤害，虽然ACK仍为6。已用真实变形健康对象和Erasure来源记录本次清理，保留死亡/击杀归属后跳过伤害累计；本端主机Devolver也使用同一语义。新旧体登记及奖励链已有消费者；直接SpawnVFX的poof未被现有具名VFX捕获，wizardred音频虽有hook但源对象在下一次投递前销毁会丢失租约，两者仍未修。

`tests/test_devolver.ps1` 的152项由实现者与主线程独立执行，均0失败。编译完整原生DevolverModifier/DevolverTier，以及原生Projectile伤害/延迟协程、Transmogrify/EraseFromExistence/IsVulnerable切片；真实Harmony和生产安装/收发/延期/ACK/Postfix/房间账参与执行。普通与beam多目标、原生概率/层级/拒绝、零伤害与延迟顺序、列表多目标及异常作用域均覆盖；即时、延期及主机本地路径均为伤害6、房间6、击杀记账1、Spawn调用1及奖励调用1，接收ACK为6/24。碰撞/beam遍历、Unity对象、调度、生命扣减及Spawn/奖励内容仍为边界桩，不能当真实生成、掉落或游戏验收。

九个变异均检出：缺安装95项29失败、缺transpiler95/26、提前发送120/44、漏延期152/16、致死前换体152/7、擦除后取ACK152/2、伪造零伤害调用152/4、缺finalizer152/3、清理伤害入账152/8。主线程另独立复现缺安装及清理入账两项。负控中的缺失结果使部分后续夹具步骤异常，按实际完成项记数，不冒充全部152项；runner均确认指定行为反例。首次夹具CS1738为旧C#5编译器不支持原生反编译命名参数语法，改Roslyn后通过，失败记录保留。

初稿及统计补修后完整555源/63PNG/18引用均编译0错误101警告，准入30/0、版本角标42/0。opcode入口首次因默认Roslyn目录缺失退出，改用现有PS7 parser参数后219/219可达、策略reasons=0；保留首次工具失败。独立静核接受统计补修，并以实际HarmonyX 2.9 IL及安装顺序核实现有Vitals接触记录与Devolver作用域在普通路径下互不覆盖。当前进度：已勾 3/3（本轮 +3），仅源码/离线判据；修复PR #1421，未实机。

相邻Punchout 25/0、Sword 31/0由实现者和主线程各执行一次；旧命中切片补齐非Devolver依赖，明确不代新功能覆盖，Sword原有长度遍历排除新的0x28–0x2B类型并交本票定向suite验证。其它定位发现旧夹具缺roll依赖、ReplicaRootPlayback、AIBeamShooter、Exploder.Explode及旧pending-spawn提取锚点失配；未当通过。LifeOrb/knife attribution补roll常量后未复跑，原失败保留。只读真实Assembly-CSharp IL另核实普通弹先伤害后OnHit、Beam三个回调、Devolver单一Transmogrify调用，以及换体Spawn→HandleRewards→Erase与原生IsVulnerable动画帧门；属于静态证据，不是游戏执行。

本轮编译、准入、角标及相邻测试均已清理其生成源码/exe/DLL，只留结果。旧失败/清理BLOCKED保留，未实机、未用WINDOW、N/T不适用，未部署发行。其它变形来源、独立poof与音频同步继续审查，本票不代全量。

## #1413 出生队列的定义顺序

接续基线 `d4171d65`，compat337/wire255。已重新读取40张开放Issue、全部开放PR（0张）、3个里程碑及#1390正文/全部评论。沿Wiki `SpawnEnemyOnDeath.HandleSpawn` 到原生延迟物理、主机初始/最终定义、客机建体边界继续检查。

`HandleEnemySpawn` 原来只给已创建复制体做位置序号比较，未就绪或每帧两具建体额度耗尽时则直接覆盖 `pendingEnemySpawns[id]`。IP适配器不保证顺序；较新落点先到而旧出生定义后到，可把新定义覆盖。旧包在下一帧额度恢复后到达时还会直接建体，删除更新的pending。pending pose偶尔能纠正它，但不是建体前置条件；主体隐藏也不能纠正先到死亡的原生特效位置。

候选仅在入口从incoming/pending选择较新序号的整份定义，随后继续原就绪、额度与建体流程，保留最早排队时间。序号回绕沿用现有比较；已有序号的pending不会被无序号重试抹掉，纯旧格式继续原行为。不新增消息、协议字段、重排队列或防御框架。

`tests/test_enemy_spawn_position.ps1` 新增实际 `HandleEnemySpawn` 资源解析前路径；Unity建体替换为记录包、位置和最早arrival。覆盖两个创建限制、限制解除时旧包到达、重复/回绕、新旧格式、墓碑和额度。主线程及独立执行基线 `-SourceRevision d4171d65` 均为54项12失败（exit1预期负控），候选54/0（exit0）。夹具开发中的重名变量和缺Vector3.zero编译失败先修后执行，不当行为负控。完整553源、63PNG、18引用编译0错误101警告；独立反驳确认IP和每帧预算下可达，静核接受。相邻高度46/0、存在性1331/0及26变异通过（入口exit0；变异程序exit1预期）。

当前进度：已勾 2/2（本轮 +2），PR #1414已合、功能票关闭。未实机、未用WINDOW、未部署发行；N/T不适用。出生测试内存编译；高度、存在性和私有产品编译自动清除生成物，仅留TEMP日志/结果：`etgm-pending-spawn-20261123-product`、`etgm-pending-spawn-height-114688aec9da485fbb25f330c65cf5c6`、`etgm-pending-spawn-presence-6fa025c55fc447648f9e7d591633951c`。旧失败和清理BLOCKED保留。#1390票面此前总数3/3但勾选实际2/3，已依据PR1411最终编译补回第3项，明确本轮+1；旧失败不改。

## #1415 增援编码临时分配

基线 `9ae96b65`。#884已复用集合，本项只处理 `ReinforcementVfxWire.Encode` 的每字段 `GetBytes` 和记录临时float数组。原每包有7个头字段数组、每记录15个临时数组。复用既有小端writer直接写独立返回包，uint64拆为低/高32位；签名/布局/保留位/读取器均保持。空快照承担终态补发与音频水位，发送频率、空包、ToArray及音画语义全部保留。

同x64 CLR预热后4096次，基线空/单/17条满批分配为1,146,880 / 3,506,176 / 41,254,912B，候选229,376 / 491,520 / 4,685,824B，分别等于独立返回包。旧基线294项wire语义通过、3项成本失败；候选294项+24项字段/分配检查通过，独立执行复现相同读数。其后补齐total字段和10个浮点负零位模式检查，主线程最终294+34项全部通过（不追认为独立执行过新版）。完整553源0错101警告；独立静核接受字段偏移、uint64高位、带符号房间及浮点位语义。

验证入口 `tests/test_reinforcement_wire_allocations.ps1`，基线带 `-SourceRevision 9ae96b65 -ExpectAllocationFailure`。基线runner exit0/内部程序exit1为预期负控，候选均exit0。旧wire/集合runner仅补writer编译依赖；旧集合入口锁定已不存在的特定PowerShell路径，未绕过执行。额外运行旧 `test_spawn_reticle_audit.py`：16项12过4失败，原因是旧音频字段/调用串、插件号等于wire byte及旧22B定义锚点；不改变无关旧检查或其失败。

当前进度：已勾 2/2（本轮 +2），PR #1417已合、功能票关闭；仅codec分配证据，不代表Unity GC或Steam帧率。未实机、未用WINDOW、未部署发行，#513保7/9、#884保1/3及旧失败。所有本轮codec输出位于TEMP `etgm-reinforcement-wire-*`，入口已删除源码副本/exe，保留compile/test/result；构建仅留结果，旧清理BLOCKED不重试。

环境消费者审查：Meduzi正常房间的隔离actor仍由原生PlaceObjects挂在room层级，递归水面扫描足以覆盖，未当缺陷修；独立屋顶雪景见#1416。Devolver客机命中变形的权威缺口已独立确认，修复设计未定，见后续审查；不以Health/Status/Form存在当覆盖。

## #1416 屋顶雪景网络Boss绑定

实现基线 `9ae96b65`，整合基线 `8b150e9e`。原生 `HelicopterSnowController.OnEnable` 只查一次房间活动敌人；客机隔离的原生敌人和网络复制体均不在该表，`ProcessParticles` 因无boss而将涡旋范围置负。实际资源链 `Base_Nakatomi → FS4_Nakatomi_Flow → HelicopterRoom01` 的0号Helicopter与9号独立 `HelicopterBossPlaceable_Alt` 均必生；Snow System启用该组件，半径10、速度约0.05、250粒子/秒。此缺陷仅取消涡旋，普通降雪仍存在。

客户端OnEnable改为等待同楼层、同房、GUID `41ee1c8538e8474a82a74c4aff99c712` 的网络actor，绑定后退出等待；原生Start/Update/ProcessParticles继续执行。每次重启取消旧等待并清旧绑定，禁用、销毁、换层或退出client结束等待；原生死亡body仍保留涡旋到对象销毁。0.1秒实时等待每次新建，遵循本游戏Unity中构造时固定截止时间的语义；不恢复原生活动表、不传粒子、不改协议。主机保持原生入口。

`tests/test_helicopter_snow.ps1` 编译完整原生控制器、真实Harmony安装入口与生产绑定方法，Unity生命周期/调度/粒子为夹具。实现者与主线程各42/0；禁用安装反例均42项15失败。其余6个变异：错楼层8失败、错GUID7、错房间8、重复等待1、旧绑定1、复用等待1，均被指定断言检出。BossLight相邻入口两方24/0；placement实现者直接编译20/0。主线程整合554源、63PNG、18引用编译0错101警告。独立静核接受：带位置Instantiate在OnEnable前定位、跨字典移除不破坏枚举、同步完成可清登记、重启取消旧协程且死亡引用寿命成立。当前进度：已勾 2/2（本轮 +2），PR #1418已合，功能票已按源码口径关闭；交付仅限源码与离线判据。

开发失败保留：首轮执行异常缺汇总，查明Harmony桩参数名不符；修后41项7失败为销毁桩漏处理组件，修桩41/0；随后真实Unity IL揭示等待对象不可复用，改产品并增加负控后42/0。placement首次相对路径被旧csc误解析，三条CS1504，绝对路径重跑20/0；这些不是产品基线行为反例。

TEMP `etgm-helicopter-snow-*` 下雪景/相邻BossLight/产品编译已清生成源码、exe及DLL，只留日志结果；主线程产品结果 `etgm-helicopter-snow-product-9ba412ec179845dc8c7cd26ce79dd12c`。实现者placement输出 `etgm-helicopter-snow-placement-6e37b4cc505e4b8380b00e669c834c5c` 的exe因自动审批 `blocked by policy` 保留，未换方式重删。未实机、未用WINDOW，N/T不适用；无部署发行，#332仍8/33，旧失败和清理BLOCKED保留。

## 2026-11-23 当前整合

当前基线 `d112d2f4`（v0.336.0）。已读远端48张开放Issue清单、10张开放PR、3个里程碑，以及本批相关票正文和全部评论。API评论端点实际一次返回完整列表并忽略分页，按评论ID去重确认结束。Wiki网页返回404，但同仓库 `.wiki.git` 可读；取得 `33770063` 的联机实现地图、主题覆盖与本批函数页。地图1303主题不等于本项目已完成覆盖；游戏目录现有CodeGraph可用，再回读反编译具体实现。游戏父目录AGENTS当前不存在，继续遵守本仓库和会话提供的规则。

PR #1411已合入main（`b67f6b1b`），保留十个原PR提交；八张功能票按源码口径关闭，#23与#332仍开放，均已更新正文进度与结论评论。本轮+0，不改写旧验收或失败。Gitea不允许手动标记合并，原十PR在核实提交均为main祖先后关闭并注明经1411整合。源码compat337/wire255，未发行、未部署。

| Issue / 原PR | 子范围 | 当前复核 |
|---|---|---|
| #1378 / #1379 | 合法ID 0终态弹丸模板 | 产品路径成立；补齐主线五参数移除方法和出生位置字段测试桩 |
| #1381 / #1383 | 血量编码临时数组 | 限定codec优化成立，非整链或实机性能证明 |
| #1382 / #1384 | 隔离敌人的房间登记 | 补齐BossLightHelper网络血量/死亡绑定，24/0，断线负控24项8失败 |
| #1385 / #1386 | 子弹王零号事件与死亡子件 | 独立核验未发现新增阻断 |
| #1390 / #1398 | 原生物理后的分裂落点 | 独立位置接收时刻修复旧快照预测回跳，36/0，旧候选36项6失败 |
| #1399 / #1400 | 同房全员传送距离 | 原生COOP同样要求所有玩家满足Min/Max；独核成立 |
| #1401 / #1402 | 目标集合复用 | 限定暂存分配优化成立，Unity销毁和实机收益未验 |
| #1404 / #1405 | 无Owner的AI shooter弹丸 | 空Owner回退及权限边界成立 |
| #23 / #1403 | hit-stop新弹时钟与续包 | 补修历史淘汰后的队友弹暂停爬行，34项修前1失败/修后0失败 |
| #332 / #1380 | 高级龙死亡震屏 | 四名仅属OtherScreenShake，原生末震约12.85秒、身体销毁约15.68秒，18游戏秒覆盖 |

最终完整编译553源、63PNG、18引用，0错误101警告；兼容准入30/0、版本角标42/0、opcode可达219/219，策略reasons=0。高度46/0、存在性1331/0及26变异、根时标123/0通过；修复前锚点缺失和负控profile失败保留。完整命令结果、独核及清理边界见[验证记录](evidence-enemy-integration-20261123/verification.md)。

未运行游戏、Unity或Steam，未使用WINDOW，N/T不适用。#332仍8/33，#23仍0/0，旧实机失败和清理BLOCKED保留。全项目仍有未审函数、特殊路线及四人/异地/正常流程证据缺口，不以此批PR代全量完成。

## 初审基线与覆盖

本轮基线为 `origin/main` `588749ec`（compat335/wire255）。整体目标继续 #6/#4；该台账追踪当前发现，不把已修几个边界当作全量完成。

Wiki 分类目录克隆于 `%TEMP%\etg-enemy-wiki-audit-20261122`，本地核到152个敌人分类记录；按其落地函数映射得到446个不同函数名。项目 CodeGraph 索引覆盖6,280个文件且 up-to-date；逐条分析仍需回到本仓库现行实现及 `decompiled/` 原版调用链核实。Wiki克隆未修改、未提交。分类映射不等于446个函数均已完成产品验收。

## 初审确定缺陷与候选（当前状态以上节为准）

- #1381 / PR1383：`0xC2`敌人血量记录曾按字段创建临时数组；窄修复与零分配夹具已推送，PR待合。应用兼容代不变；实机未验。
- #1382 / PR1384：客机隔离敌人仍被原生 `RegisterEnemy` 放入活动/瞄准/房间事件集合。前缀现跳过这些副作用并保留 `EverHadEnemies`；补足该历史语义后的PR head 为 `38860fcb`，20项离线检查、7个变异及完整编译通过，PR待合；实机封门/增援未验。
- #1385 / PR1386：合法敌人ID从0分配。`0xCE`侍从事件接收端误拒0；死亡接管在状态缺失时把ID伪作0，而子件恢复又拒绝 `id == 0`。修改只拒负ID，并把状态存在性与 `wireId` 分开传递。离线用例覆盖ID 0落杖/丢帽、方向、墓碑、去重、ID 0子件恢复退休与缺状态时保留0号条目；未实机。
- #1378 / PR1379仍是另一条已开终态模板修复：`0x15`合法 owner 0 可恢复；不与 #1385 合并或重复认领。

## 后续审查

- 客机投射物状态命中的上行缺口已由源码与实际资源独立确认：Gun223「寒45」普通弹伤害6、AppliesFreeze=1/概率1、FreezeAmount=30积累，命中100HP且无效果抗性的GunNut后，客机原生ApplyEffect只作用于副本，0x20未携效果；主机仅扣血、不增加冻结积累。副本AIActor被禁用又不推进EffectTick。0x8B及#434/#432/#537/#456均为下行表现，#456票面明确不含玩法命中传输。尚未实现/开独立Issue；下一步确定真实效果来源和参数编码，不能以七个位套模板替代原生配置。
- 冻结配置是内嵌普通C# class，ResourceCache不能按对象查询；既有弹丸kind/gunId/module/variant能还原基础prefab，但协同、被动及statusEffectsToApply会替换或改值。实际寒45/Condenser/Chaos的FreezeAmount分别30/33/150，排除固定模板。后续须捕获真正传入ApplyEffect的配置来源及effectIdentifier、AffectsEnemies、resistanceType、stackMode、FreezeAmount、UnfreezeDamagePercent等实际参数；crystals/vfx资源仍取真实来源，不发送Unity实例ID或新增manifest哈希。
- `DevolverModifier.HandleHitEnemy` 权威缺口已在 `967445bc` 独立定因：客机伤害被转发，随后OnHitEnemy仍正常执行、概率及层级可通过；但复制体裸Instantiate且未ConfigureOnPlacement，`AIActor.Transmogrify` 的parentRoom门使换体不发生。主机立即/延期伤害处理只调用ApplyDamage，没有该回调；队友弹只有表现也不会补跑。主机主动Transmogrify的旧#213验收不能证明客机请求已覆盖。当前#1420/PR1421实现及验证中，以上节为准。
- 该修复须保留实际modifier配置（枪、Devolver子弹及协同有不同安装/命中概率），并将每次目标命中与真实非致死结果关联；不能在OnHitEnemy阶段升级已经首次发送的同序号伤害包，否则ACK去重/延期队列会忽略新字段。不能给客机补ParentRoom而本地换体。还需处理原生无直接伤害但有回调的路径：动画无敌帧返回HEALTH、零伤害、爆炸怪延迟伤害，以及BasicBeamController的三个OnHitEnemy调用点。仅把变化绑定到一个现有damage pending不足以覆盖这些语义；无实机证据，不把待设计当完成。
- Boss音乐 `0xCF` 把 owner 0 用作全局语义，但敌人ID 0也合法；客机按 `owner != 0` 才查敌人。该身份歧义影响 emitter 选择；原生方法确实把参数对象交给 Wwise，但现有代码称Boss曲为2D，且 `MaxAttenuation=0` 不能证明空间/总线后果。没有听觉或绑定证据证明可见产品偏差，不新建修复Issue。玩家枪龙消失 #924 仍为独立UNVERIFIABLE问题，勿把它归因于此。
- `SpawnEnemyOnDeath` 初审仅发现先Spawn再移动的顺序疑点；后续#1390已对照原生延迟物理消费定位并实现，PR1411补齐跨通道预测时钟。限定源码/离线成立，仍无实机首帧呈现证据。
- 全源码敌人ID零值门扫描确认 #1385 两处误拒已修；`TryFindEnemyActor` 使用 `-1` 表示未找到，其余本次命中的正值条件多属环境/独立对象身份，不直接套用 ushort 敌人ID口径。继续逐Wiki入口检查消息生产、接收、状态及终态闭环。
- 继续按Wiki函数入口审计原生创建/配置、房间归属、根/子表现、状态变化、死亡、退休、重用与迟到包；逐一查重开放Issue/PR。静态证据只用于定因，不取代跨端或实机验收。

## #1385验证边界

候选源基于 `588749ec`。`tests/test_bulletking_presentation.ps1` 经真实 `HandleBulletKingToadieEvents` 与 `PrepareBulletKingNativeDeathShow` 离线切片，71项原有线检查、零ID事件夹具、67项观察器、12项分析器和35项源码接线检查通过；完整构建551源/63 PNG/18引用，0错误99警告。独立静态复核确认正常ID、零ID与缺状态边界；该复核不是动态/实机测试。

没有运行游戏、Unity/Wwise或WINDOW配对；N/T不适用。完整Bullet King侍从特效、王座死亡演出、跨端呈现及全敌人族覆盖仍未验。两处本轮TEMP结果位于 `C:\Users\admin\AppData\Local\Temp\etgm-bulletking-zero-test-8df553385476448e8524afd41758b24d` 与 `C:\Users\admin\AppData\Local\Temp\etgm-bulletking-zero-build-1d1533b2eb314dd5b652fed09a99e097`；清理命令被执行策略拒绝，记录CLEANUP_BLOCKED，未绕过。输出只含离线夹具exe或私有编译DLL/结果，作为本轮结果残留。
