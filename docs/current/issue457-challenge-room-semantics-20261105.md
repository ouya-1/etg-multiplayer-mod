# #457 / PR461：分房挑战实际实现候选

refs #457；原文档候选 `6c0a4a0a` 不算实现，房组及动态产物的实际交付保留。本轮从 `e42db18a` 继续补反弹受击链和真实快照证据，保#430/PR431、#465/PR467及#459/PR463候选依赖；没有合并任何PR。E4新增真实受击资料后改协议173、插件0.173.0，避开其他会话172；#458后续父候选用174。[PR461](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/461)保持draft/open、不推main。实际代码不等于26类原生全验。

## 2026-11-27：挑战房两个离线入口（#1812）

`529fd0ff` 的默认驱动、快照入口分别遇到 14、1 个 CS0103，均未进入断言。仅补测试边界，保留真实退席和快照源码：驱动 116/0，快照七场景 23/0，两项入口的原生元数据核对通过。独立移除 profile 清除、OwnerEvents 清除、区域状态消费三处分别命中既有失败。区域箱物理不在快照样本内，若执行其碰撞替身即报错；外观、生命/装备退席不当成挑战验收。本轮没改产品或启动游戏，不覆盖此前 #457 的缺证，未用 WINDOW。

## 当前280组合（2026-11-14）

接受基线mainb801cc46/compat275，四挑战原PR正常融合，EC/ED/EE/EF避现Marine E1与Ghost E2/E3/E4，原房组/资格/数值保。实际rooms104/snapshot17/lifecycle46/hammer67及5负控/placeables80/circle190、Burst119/Zone191通过，只CLR边界及原模块metadata，非26类实机完成。

独核确认FF请求/命中/终止单发在普通丢包/拒收后不可恢复，edc5b591最小保原请求及已裁定结果0.35s重送、逐端收据；不重掷proc/双伤，不追加扫掠或穿透未证逻辑。修后26场景139项PASS，同新fixture编原95源123/7真实FAIL，compile0/test1正常汇总。旧115绿不抵消已确认缺口，原失败/partial保。两项手改ACK意见经正常生命周期核非实现阻塞，不添防御guard，非poseorigin限制保。

当前1/3（本轮+0），源码已由原PR707正常合mainb6b1e24c，行政关闭、实机未验，不补条款/关父。见[原轮](evidence-final280-20261114/round1.md)、[修后](evidence-final280-20261114/round2.md)。实机/平台/存档未验，正式271不动，未用WINDOW。

## 1. 原版与单人假设

[wiki索引](https://r.jina.ai/https://enterthegungeon.wiki.gg/wiki/Challenge_Mode?action=raw)列22普通＋4Boss挑战；官方raw直连403。行为以 `decompiled/ChallengeManager.cs:88`、`:111`、`:159`、`:289` 为准：Primary进战抽唯一组、离战清唯一组，教程/Past/suppress/NPC目标房、权重和互斥属于原生资格。延后Start及事件又取Primary，不能只替一处CurrentRoom。

## 2. 多人问题与判定

主机换房不能销毁仍有队友战斗的房组，更不能清另一房的modifier。A房内共享、主机裁决保留独立探索；B主机唯一房会使别房规则脱节；D禁用删除原内容，均不选。首次合格成员进入抽一次；清房、资格结束或最后合格成员撤离时只结束本组，不清敌/开门；再进战产生新generation。全局Adrenaline钟另由#458实现。

## 3. 已落地代码

- `src/EtgMultiplayerChallengeRooms.cs`：复用现役真实房身份和远端目标身体，每房独立ChallengeManager及binding，原生TriggerNewChallenges仍负责资格/权重/互斥。显式绑定Start、协程owner、事件和同步OnDestroy，不搬Primary身体、不给ghost加PlayerController。
- `src/EtgMultiplayerChallengeConsumers.cs`：本房四席PoisonTrail、Boo视锥、SkyRocket目标与本组清理、Zone逐箱逐成员进度；火陷阱改本组列表，诅咒罐避本房实际成员，PotShots按本房真实成员与原3秒入口条件。
- `src/EtgMultiplayerChallengeRoomTransport.cs`：0xE1可靠房组快照、mode、generation及原生catalog；owner真实枪数/入房年龄上行，Overheat/Blob事件按所属房交主机，StoneWave由主机给真实起点。本端只启用所在房个人规则；Zone箱位置/占用/进度显式下行。
- `src/EtgMultiplayerChallengeRoomEffects.cs`：CircleBurst/PotShots真实bank逐弹进入既有0x30，专属kind4不刷新炮塔窗口；敌人伤害事件按ParentRoom过滤。HighPriest只清本房Goop、解绑暗场事件并恢复攻击权重/冷却；Dragun恢复启动前LocalTimeScale；King/BestForLast恢复伤害开关并清本组冠标。
- Mod/Rooms/World/TransportPolicy/Protocol/Projectiles已接安装、tick、已认证分派、边界单次校验与楼层/会话清理。#459保留原个人揭示UI、不写共享慢速；#458在后续堆叠PR接入，不在本票假报已具备共享钟。
- `src/EtgMultiplayerChallengePlaceables.cs` / `EtgMultiplayerChallengePlaceableWire.cs`：主机原生生成后记录真实variant、房/generation、实际位置与终态；0xE1 kind5单包最多19项。客机不重抽variant，创建后一次刷新子刚体；Flame按主机相位运行本端玩家原伤害，Curse保个人诅咒、共用#465罐身表现，Web变体只由主机生成Goop。组结束保原持续地物，动态锤Deactivate/ForceStop/销毁并下发Gone。
- `src/EtgMultiplayerForgeHammer.cs`：显式挑战注册允许原版前三层，普通锻造层资格不扩；主机动态锤直接Activate，客机首拍关闭自主周期，复用#430六态/环弹。原生OnDestroy后摘双索引并卸载Physics、Entered、OnEnemiesCleared订阅；位置匹配只用于未绑定锤，旧ID不会接到同位置新代。
- `src/EtgMultiplayerChallengeCircle.cs` / `EtgMultiplayerChallengeCircleWire.cs`：真实OnBulletCreated从原bank取模块位，实际登记0x30 kind4并立即保存ID；不是只给假夹具预装ID。E3传tell活/终态及单包链ID（原12弹76字节），保Forced=前一颗、Back=后一颗；部分到达逐颗补链，退休处留断口、不补造弹。移除无需求的分片框架。
- `src/EtgMultiplayerChallengeFriendlyFire.cs` 与PlayerShots四接点：E4 Arm/Claim/Hit/Stop；反弹沿原10速、自伤和Blank资格，队友纯表现弹用真实prefab PixelCollider接触，本房主机裁决、受害端伤害、owner原弹终止/穿透推进。重复Arm保终态；0x78只退表现不丢已观测命中，穿透同拍多受害者排队，本体已消失仍用最后真实伤害/穿透计数完成裁决，不加新身份协议。反射型Blank不误当销毁。
- DemonWall收尾只销毁本modifier的两只sniper，先将其真实enemy ID交现役silent-retire，避免普通死亡宽限/造尸体；不杀Boss、不清房、不发奖励。原生WebPlaceable等待下一次Entered的行为保留，没有为理论更稳提前调用。

## 4. 本轮补成实际受击链

`src/EtgMultiplayerChallengeFriendlyFire.cs:424` 每次Arm从真实原弹读取force、LastVelocity/固定击退方向、rigidbody velocity、Direction×Speed、翻转和原prefab描述，不从枪的静态数值猜动态加成。主机每个Hit只掷直接字段的Speed/Fire原chance一次，已在发射时进入statusEffectsToApply的Fire Bullets不再掷0.2。受害端调用原ApplyEffect及ApplySourcedKnockback，死亡跳状态、击退保deathMultiplier，视觉先退仍保最后真实受击资料。

效果范围来自只读资产，而非通用效果框架：824项Pickup/379枪/302枚引用Projectile中，实际玩家适用的3枚speed为Bow210/693和Rail370，乘数均为1，不能宣传减速；Fire Bullets295在发射端已中签才进入列表；BGH两枚KILN_PEOPLE协同火从实际组件取源；CLEAR采用6种实际可燃Goop的原fireEffect。76个协同处理器中8个AddsSlow均不作用玩家；Chaos569及其余毒/冰/魅惑/奶酪实际效果不作用玩家，Morning Mallet流血为独立Beam路径，不进反弹挑战。32种Goop名字全唯一，复用现有名称resolver，不新增身份/哈希协议，不改原效果对象或数值。

全端按同一Hit结果复用原命中VFX池，保普通/alwaysUseMidair、flip/rotation、真实motion和终弹deathAny。302枚中33枚有死亡池，10枚deathAny非空（Barrel7、Mailbox28、H4MMER91、Trash154等）；owner有原弹时由原normal-death子路径播放，其他端或已无原弹owner补一次，deathAny不误受SuppressHitEffects控制。13个真实玩家prefab均无HitEffectHandler，未添加无实际用途的override防御框架。

owner终弹直接调用原 `HandleNormalProjectileDeath`，保Goop/collision子弹/爆炸及原销毁，不用DieInAir代碰撞收尾、不生成第二颗Projectile，也不重复调用伤害。Contact是现有PixelCollider重叠中心，normal为负velocity方向；Center是真collider.UnitCenter，均不是原生CollisionData测量。client本来没有remoteTargetBodies，OtherRigidbody可为空，显示parent用现有ghost；不为理论完全对称造新身体。原生几何、启动/终止时序及副作用仍未验，C1保持未勾；反射继续归#17，不用Stop冒充反射。

`tests/test_challenge_room_snapshot.ps1` 实际提取9个产品方法及完整Wire，补重复快照、双房换代、空快照、mode握手、乱序catalog迟到/重连、Zone和个人激活；NPC目标房包在client.Target=null时仍按主机实际Room/Mode/Modifier重建。结合原104项真实driver的NPC资格门、产品transpiler作用域静审及Cecil原资格/权重/互斥路径，C2静态＋fake条件成立，不称原生抽签已运行。旧#117–120/#332和历史失败保留。

独立反驳撤回三类误判：OnHitByProjectile的现有Ioun订阅要求AI owner，不是本PVP实缺；旧HitIndex的首次新victim Claim晚到仍应按主机当前穿透顺序裁决，额外相等门会重引同拍漏伤；实际synergy slow不作用玩家，不增加无用途speed-source字段。NPC target未传也不是client缺口，因为它只在主机资格路径消费。前审意见与撤回分别保留，不把撤回冒称新增实现。

## 5. 实际验证与限制

- `tests/test_challenge_rooms_offline.ps1`：真实提取并执行TickNetworkChallengeRooms/RemoveRemotePlayer＋真实Wire，104检查通过；native selection与consumer是明示stub，不是26类运行通过。结果 `%TEMP%/etgm457-review-green-6d30a25e413747cb886eb6315bc593e9/result.json`。
- 独立测试工作者补并执行 `tests/test_challenge_boss_lifecycle.ps1`：5场景/41检查通过，实际提取Start/Stop/Crown/清理四个产品方法，原生生命周期为stub。结果 `%TEMP%/etgm-457-challenge-boss-lifecycle-781e7d50d14044f6a8c2c7d13218a892/result.json`；首次夹具静态调用实例方法的编译失败保留。
- 独立静态审查指出槽位复用会继承旧owner水位；在现役RemoveRemotePlayer边界清该槽profile/OwnerEvents。另移除“任一房Suppress就抑制全场”的OR，保根级原抑制；新离线两轮红例退出1，修后104全绿，不为此增加新身份/epoch或全房ForceStop。
- Cecil只读当前游戏IL：原生普通/Boss Instantiate位置2个、3种Start迭代器owner字段匹配；不调用游戏方法体。
- 最终作用域/连接清理修订后重新先PlanOnly、再PR417私有全构建：395源、0错误/73警告，结果 `%TEMP%/etgm457-review-final-build-077fb6792844468cb4d300dd5999acd5/result.json`。工具自清scratch/DLL；首轮Infinilich大小写编译失败保留。
- 静态审查中“Lich仍调用根ForceStop/保留组永不重建”的两点已被真实controller/iterator绑定链反驳，审查者撤回：Lich三个控制器会取本房manager，后续EnteredCombat移除旧组。没有因此增加错误的全房销毁或新防护。
- opcode可达性已通过；旧checker另有既存0xD6 BossDialogue未登记的policy失败，未顺手修改无关条款。

本轮最终离线结果（均未调用游戏/Unity/Wwise方法体）：

| 范围 | 实际结果 | 最小结果路径（TEMP下） |
|---|---|---|
| 完整Placeables/Wire产品源＋fake边界 | 8场景80检查，exit0；含非零offset刷新、终态、主机激活及客机首锤 | `etgm-457-placeables-4c74eeedd186434787b500a89c453e25/result.json` |
| 完整Forge产品源＋原0x30 writer | 原64项保留，新增3项共67检查；原5个mutation仍全部捕获 | `etgm457-forge-product-e3a7d0ebbd134effadb23bc9b8340e98/result.json` |
| Circle完整产品源＋fake边界 | 190检查，exit0；真实出生回调登记、12弹先退一颗映射仍发ID、部分到达/断口 | `etgm457-circle-green-add3843fcbc245f2a1432fb9432de166/result.json` |
| FriendlyFire完整产品源＋fake边界 | 本轮20场景115检查，compile/run exit0；原15场景69项保留，新增实际source/proc/击退/VFX、normal-death参数、晚到当前index与终弹去重 | `etgm457-ff-effects-0e779fe5df27465ca02ff3621ff6f3fd/result.json` |
| 真实Boss四方法提取 | 6场景46检查，exit0；DemonWall自有对象及silent ID，原生生命周期为stub | `etgm457-boss-silent-final-86325d6a53d14787a56c662bd5242c00/result.json` |
| 真实driver/连接移除/Wire | 104检查；只读IL原2选择点/3iterator owner，exit0 | `etgm457-room-driver-final-1c0479a318d94093ac1becb8b22d3bb6/result.json` |
| 实际9方法快照＋完整Wire | 6场景17检查，exit0；Cecil普通/Boss选择点、资格/权重/互斥及NPC元数据只读通过 | `etgm457-c2-snapshot-790ed362d20b470faf35521715c8d101/result.json` |
| PR417最终协议173 | 先PlanOnly再403源/63PNG/18引用全编译，0错误/74警告，exit0；无RetainCandidate，scratch/DLL自清 | `etgm457-effects-p173-final-delivery-cc0562162f414bac9e0bb0ec08a08ccd/result.json` |
| 角标与版本规则 | 42项离线＋5项接线检查通过；0.173.0与协议173一致，不是像素验收 | `etgm457-p173-version-005dfe7ee7d14be28577d41d1356e7dc/result.json` |

独立静审促成实际修正：锤销毁map/订阅、offset刚体、DemonWall silent终态、Circle错挂原bank和首次全齐门、PVP迟Claim/穿透队列均逐项复核。Circle首次ID映射丢失红例目录`etgm457-circle-red-41e6a4367849433d8b7f85b488e29565`，程序退出非零；FF两个独立红例`etgm457-friendly-fire-9bcbe682db1a44958e7263e4e3639747`、`etgm457-friendly-fire-20303ee4c9574d49924defd78b11d68c`均exit1。没有给未保留的早期红跑补造结果。Circle/FF fake协议168是fixture常量，不冒称产品170实际网络。

本地opcode入口缺Roslyn依赖而exit1；使用主树已有parser、显式本候选src后可达性通过，仍仅原0xD6 policy-delta-list失败。未改无关条款。私有全编译警告74不等于原生资格。

## 6. 协议与恢复边界

0xE1保原房组/事件布局，kind5放置物为12字节头＋60字节记录；E3 tell56字节/链接28＋4×实际弹数；E4为108字节＋实际Goop UTF-8名字，复用0x77的prefab描述和原shot ID，不另造身份。外层只判形状，完整外部语义在入站边界验一次，内部typed记录流转。周期快照重建当前generation，不用旧模式枚举冒充完整modifier状态恢复；不加budget-exempt。真实Harmony注入、延迟/跨通道顺序与四人原生仍未验证。旧170/171构建和15场景69项结果只认各自当时版本；本轮中途99/101/106/110绿跑不改写，最终115项对应当前完整src。

## 7. 验收清单

- [ ] C1 按现役房身份完整实现并编译启动/终止与逐类消费者归属。
- [x] C2 房组主机裁决传递/恢复，保原资格、权重、互斥及NPC目标房。[STATIC＋fake；原生抽签未运行]
- [ ] C3 四人原生不同房/同房生命周期验收。

当前进度：已勾 1/3（本轮 +1）。本轮具名受击代码缺口已补，C1仍缺原生启动/终止及几何运行证据，C3未实机；保持partial/draft/open，不把离线编译或17/115检查代四人产品验收。

## 8. 原生与清理

原生待验同房/两房进出、Primary离战/倒地、最后成员撤离与重新抽组、普通/Mega/Boss/NPC临时资格及迟到恢复；本轮不执行。未用WINDOW，N/T不适用。未实机、部署、发行或修改AGENTS/README规则。

TEMP编译入口自清scratch/DLL，只留轻量结果；新测试副本按真实所有权和消费者清理，旧拒绝不重试。独立Boss夹具两个新TEMP目录的清理被策略拒绝，源码副本/EXE未删，不换方式重试。worktree带历史tracked local/assets，现役local旧SHA门未解除，不用worktree remove绕过，保留BLOCKED。

本轮统一收尾：六票指定TEMP的CLR二进制/生成源码副本已单独核绝对路径、祖先/后代无重解析、所有者和无活跃消费者；后续删除命令在CreateProcess前被策略拒绝，整条未执行。包括本票final-tests/lifecycle-driver/review-red/owner-review-red/review-green，均不重试；result/log与独立审查短结果保留。交付请求目录`%TEMP%/etgm-implementation-delivery-20261105-f025b967`留作本轮票面回读与待续#457输入，不触碰旧拒绝或local。

本轮新Boss/RoomDriver/最终silent三个输出的源码副本/EXE删除同样在CreateProcess前被拒；不重试。最终Placeable/Forge/Circle/FF四个目录已核所有者及无重解析/活跃消费者，其后一次删除源码副本/EXE请求也在CreateProcess前被拒，未删、不换方式重试；必要result保留。工作者旧Circle、FF和8个Placeable目录已有拒绝，未续删。借用430/458树的新源码通过apply_patch迁入本树，借用树tracked恢复，不调用worktree remove绕过local。

独立审者一度将“checkpoint只存挑战mode”判为C2产品缺陷，核现役入口后撤回：checkpoint只在楼层切换生产，没有活动挑战房中途抓拍的合法生产路径。本票不追加“中途主机恢复挑战抽签”验收条件，C2不勾仍仅基于当前完整消费/恢复链证据未收口。

执行偏差如实登记：FF工作者误调用458树旧`tools/build_review_candidate.ps1`，额外生成`../etgm-458-audit/local/issue4-20261105-212414544-02ccb2ba/result.json`（含旧身份/哈希记录）。主线程发现后停止该入口并核result：只有私有编译，临时DLL已自清，无共享build/插件/存档配置写入记录、无部署/实机；该398源结果不计本轮合法验收，不提交其报告，也不绕local专用prune删除。正式构建结论仅采用上表PR417纯TEMP403源结果。

最终API回读后，`%TEMP%/etgm-457-delivery-20261105-7d093416`九份非秘密payload已核路径、祖先/子项、所有者和无消费者；删除请求在CreateProcess前被拒，保留BLOCKED、不重试。结果已在服务端票面/原PR回读确认，不以缓存是否删除改变验收。

本轮新snapshot最终及10个早期目录的生成提取源码/EXE、FF各次EXE均已核TEMP绝对路径、祖先/所有者/无活跃消费者后清理；result保留。8个早期C2失败由缺fake边界、旧binding引用、共享静态mode和Cecil过滤/计数错误造成，均保最小真实失败说明，不记产品红例。角标runner及PR417自清成功。资产审计9个可再生probe脚本及清理脚本已删，只留4个轻量JSON。两原PR回读后，本轮7份API payload及其独占目录已核路径/重解析/owner/consumer后删除成功。旧拒绝/local/正式产物未动；原程序集/资产、反编译源码和TEMP产物不入Git。
