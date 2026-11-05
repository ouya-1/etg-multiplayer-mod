# #457 / PR461：分房挑战实际实现候选

refs #457；原文档候选 `6c0a4a0a`，上轮实际源码交付 `22271f92`。本轮正常合入候选分支依赖#430/PR431及#465/PR467，保#459/PR463个人揭示；没有合并任何PR。当前协议170、插件0.170.0，避开其他会话PR478/479的168/169；[PR461](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/461)保持draft/open、不推main。旧空文档交付不是实现，当前已有真实代码，仍不冒称26类全部闭环。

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

## 4. 尚未闭环的实际实现

上一轮列出的动态生成物、挑战锤、反弹基础PVP、链电/tell已经有实际实现，不再写成待做计划。仍有具体实现边界：FriendlyFire受害端目前直接ApplyDamage，尚未完整接原Projectile.HandleDamage里的OnHitByProjectile、概率状态附加及命中击退/效果链；这是代码缺口，不是仅缺实机。反射类主动效果由既有#17跟踪，不用本次Stop假装实现反射。

房组快照/迟到路径已有代码，但现有104项driver夹具将selection/consumer列为stub，没有完整运行实际client snapshot重建与NPC模式切换链，不能用数字代C2完整恢复证据。因此C1/C2继续不勾；旧#117–120/#332边界及历史失败保留。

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
| FriendlyFire完整产品源＋fake边界 | 15场景69检查，compile/run exit0；含host原弹结束迟Claim、同拍两受害者、原弹结束后穿透推进、Blank反射排除 | `etgm457-friendly-fire-5541d1458aad4aeb987fed6d7f8452cb/result.json` |
| 真实Boss四方法提取 | 6场景46检查，exit0；DemonWall自有对象及silent ID，原生生命周期为stub | `etgm457-boss-silent-final-86325d6a53d14787a56c662bd5242c00/result.json` |
| 真实driver/连接移除/Wire | 104检查；只读IL原2选择点/3iterator owner，exit0 | `etgm457-room-driver-final-1c0479a318d94093ac1becb8b22d3bb6/result.json` |
| PR417最终协议170 | 先PlanOnly再403源/63PNG/18引用全编译，0错误/74警告，exit0；无RetainCandidate，scratch/DLL自清 | `etgm457-p170-final-build-78645bca09ce4d55a7a2cab77550d5e3/result.json` |

独立静审促成实际修正：锤销毁map/订阅、offset刚体、DemonWall silent终态、Circle错挂原bank和首次全齐门、PVP迟Claim/穿透队列均逐项复核。Circle首次ID映射丢失红例目录`etgm457-circle-red-41e6a4367849433d8b7f85b488e29565`，程序退出非零；FF两个独立红例`etgm457-friendly-fire-9bcbe682db1a44958e7263e4e3639747`、`etgm457-friendly-fire-20303ee4c9574d49924defd78b11d68c`均exit1。没有给未保留的早期红跑补造结果。Circle/FF fake协议168是fixture常量，不冒称产品170实际网络。

本地opcode入口缺Roslyn依赖而exit1；使用主树已有parser、显式本候选src后可达性通过，仍仅原0xD6 policy-delta-list失败。未改无关条款。私有全编译警告74不等于原生资格。

## 6. 协议与恢复边界

0xE1保原房组/事件布局，kind5放置物为12字节头＋60字节记录；E3 tell56字节/链接28＋4×实际弹数；E4固定32字节。外层只判形状，完整外部语义在入站边界验一次，内部typed记录流转。周期快照重建当前generation，不用旧模式枚举冒充完整modifier状态恢复；不加budget-exempt。真实Harmony注入、延迟/跨通道顺序与四人原生仍未验证。

## 7. 验收清单

- [ ] C1 按现役房身份完整实现并编译启动/终止与逐类消费者归属。
- [ ] C2 房组主机裁决传递/恢复，保原资格、权重、互斥及NPC目标房。
- [ ] C3 四人原生不同房/同房生命周期验收。

当前进度：已勾 0/3（本轮 +0）。原PR继续新增可审查产品代码；仍按完整条件保partial，不把基础PVP代所有附加效果，也不以未实机掩盖实现边界。

## 8. 原生与清理

原生待验同房/两房进出、Primary离战/倒地、最后成员撤离与重新抽组、普通/Mega/Boss/NPC临时资格及迟到恢复；本轮不执行。未用WINDOW，N/T不适用。未实机、部署、发行或修改AGENTS/README规则。

TEMP编译入口自清scratch/DLL，只留轻量结果；新测试副本按真实所有权和消费者清理，旧拒绝不重试。独立Boss夹具两个新TEMP目录的清理被策略拒绝，源码副本/EXE未删，不换方式重试。worktree带历史tracked local/assets，现役local旧SHA门未解除，不用worktree remove绕过，保留BLOCKED。

本轮统一收尾：六票指定TEMP的CLR二进制/生成源码副本已单独核绝对路径、祖先/后代无重解析、所有者和无活跃消费者；后续删除命令在CreateProcess前被策略拒绝，整条未执行。包括本票final-tests/lifecycle-driver/review-red/owner-review-red/review-green，均不重试；result/log与独立审查短结果保留。交付请求目录`%TEMP%/etgm-implementation-delivery-20261105-f025b967`留作本轮票面回读与待续#457输入，不触碰旧拒绝或local。

本轮新Boss/RoomDriver/最终silent三个输出的源码副本/EXE删除同样在CreateProcess前被拒；不重试。最终Placeable/Forge/Circle/FF四个目录已核所有者及无重解析/活跃消费者，其后一次删除源码副本/EXE请求也在CreateProcess前被拒，未删、不换方式重试；必要result保留。工作者旧Circle、FF和8个Placeable目录已有拒绝，未续删。借用430/458树的新源码通过apply_patch迁入本树，借用树tracked恢复，不调用worktree remove绕过local。

独立审者一度将“checkpoint只存挑战mode”判为C2产品缺陷，核现役入口后撤回：checkpoint只在楼层切换生产，没有活动挑战房中途抓拍的合法生产路径。本票不追加“中途主机恢复挑战抽签”验收条件，C2不勾仍仅基于当前完整消费/恢复链证据未收口。

执行偏差如实登记：FF工作者误调用458树旧`tools/build_review_candidate.ps1`，额外生成`../etgm-458-audit/local/issue4-20261105-212414544-02ccb2ba/result.json`（含旧身份/哈希记录）。主线程发现后停止该入口并核result：只有私有编译，临时DLL已自清，无共享build/插件/存档配置写入记录、无部署/实机；该398源结果不计本轮合法验收，不提交其报告，也不绕local专用prune删除。正式构建结论仅采用上表PR417纯TEMP403源结果。

最终API回读后，`%TEMP%/etgm-457-delivery-20261105-7d093416`九份非秘密payload已核路径、祖先/子项、所有者和无消费者；删除请求在CreateProcess前被拒，保留BLOCKED、不重试。结果已在服务端票面/原PR回读确认，不以缓存是否删除改变验收。
