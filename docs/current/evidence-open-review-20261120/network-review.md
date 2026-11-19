# 同步基础／弱网只读独立审查

2026-11-19 至 2026-11-20 跨日审查；范围仅 #860、#710、#248、#23、#17、#5、#7、#8、#9、#11、#12、#21。

启动核验：实际 cwd 为 `C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod`，PowerShell 7.6.5、`login=false`；父游戏目录没有 AGENTS.md。已读仓库规则、NEXT_GOAL、PROJECT_STATUS。HEAD、origin/main 与只读 `ls-remote` 均为 `b36e61bd0af10650146a6e18dc47d50c5f7a239a`，收尾核验仍一致。未 fetch，以免改变本次只读工作区的 Git 引用。

本组快照的 12 份 N.json/N.md 均已齐，515 条唯一评论，逐票下载数与 API comments 数一致；根据票面、评论历史和当前源码交叉审查。CodeGraph 先行定位，索引有 30 新增／102 修改／3 删除的待同步文件，因此结论均回到实际源码核对，未刷新索引。相关 PR 状态另经 Gitea GET 回读；开放 PR 列表第一页面为空。原有 codegraph.json、四个 tests 修改及四项未跟踪工作保留。

**结论：12 票均建议保留 open；#17/#21 继续暂缓。** 这不是要求补跑实机：现行“对应功能 PR 合入即可行政关票、实机未验”口径继续适用，但诊断／文档 PR 不等于功能修复，宽范围总表不能随子 PR 关闭。本轮不改票、不补勾、不提交，不运行游戏、编译或任何新旧测试；未用 WINDOW。本文件为唯一新增输出，#509/#491 不在本审查范围。

下表路径相对上述仓库；结果数字均是历史记录，不是本轮执行结果。

| 票 | 当前已有实现 | 真实缺口／关闭判断 | 相关 PR、提交与可复核证据 |
|---|---|---|---|
| **#860** | 删除等待较早缺口；新建地面可越洞实时应用；已应用 opId 判重；真实 Handle/Apply/Mark 交错诊断已合入。 | **根因已知，尚无可直接签收的窄修；保持 open、0/3。** Add3 已生效后，旧 replay Add1/Remove2 会删除新地面；随后 Add3 被判重。三 kind 的历史诊断共 48 检查／3 失败，默认 110/0 仅覆盖先 repair 后 Add3。 | **PR894 已合，仅 tests/docs**；PR861 是 #848 的较窄删除顺序修复。`src/EtgMultiplayerGoop.cs:1609`、`:1655`、`:1883`；`tests/GoopInterleavedRemoveTests.cs:34`；`docs/current/weaknet-goop-interleaved-diagnostic-20261113.md` 与 `evidence-goop860-current-20261113/staged-r1/result.json`。方案限制见下文。 |
| **#710** | 收入累计账本、coin namespace、按楼层／会话绑定的分片 baseline、重请求、准备及安装门均已有。 | **根因未定，不能关。** r30 的 commit27／51 停摆是真实旧失败，但换层不直接推进 coinNamespace；prepare 不要求 commit 连续；旧 floor delivery 退休后可以新建。55 币不能归因为 4096 终态容量，pending expiry 也不充分解释客机完整 baseline 拒装。当前仍缺请求→分片→prepare→ready→安装的关联证据。 | **PR1157 已合，仅文档**，没有本票功能修复 PR。`src/EtgMultiplayerCoinBaselineTransfer.cs:74`、`:123`；`src/EtgMultiplayerCurrency.cs:471`、`:1588`、`:1693`；`src/EtgMultiplayerIncome.cs:795`；`tests/RecoveryCoinSnapshotTests.cs:39`。旧入口哈希门仍按票面保留 BLOCKED/NOTRUN。 |
| **#248** | 0x30 已有源出生组、22 条分包、seal、隐藏 prepare／commit、缺片截止及降级；不能继续称“出生组完全未实现”。 | **保持 open。明确有限缺口：完整收齐后仍 ContinuePrepare 的分支没有截止。** 另有每帧最多提交 128 成员的主动拆帧：300 成员会 128/128/44 呈现，不能宣称任意完整组首显同帧。旧性能只 `limit not pass`，部分乱序／模板／伤害碰撞仍缺证。 | 产品初始提交 `0af1ae21`；后续 #266 修复在 main。收齐截止候选 `5e6bef4b` 被 `7ed18a01` 回滚；`0d288c0` 只合 analyzer。票面所述 `6c6224b` 本地对象不可解析，不当当前候选。`src/EtgMultiplayerBirthGroupPolicy.cs:550`、`:580`；`src/EtgMultiplayerProjectiles.cs:2930`；`tests/BirthGroupPolicyTests.cs:232` 的 B11 明确预期拆帧。 |
| **#23** | 玩家／世界弹通道排他、源时刻映射、轨迹采样、出生组和展示时钟已存在；后续修复了非模型弹迟到拒收与角色播放游标回退。 | **宽范围症状票保持 open。** 不能由有限匀速／非模型反例通过推导全部弹型、阵列、密集负载和长局已收口；#248 的完整组边界仍在。旧部分长帧来自 1000 血自动回满夹具，不能当当前产品回归或要求恢复该夹具。 | **PR842（#829）、PR850（#841）已合**，两者范围不同，后者不是任意弹轨迹无回拉证明。`src/EtgMultiplayerProjectileMotion.cs:207`；`src/EtgMultiplayerPlayout.cs:82`；`docs/current/weaknet-shot-delay-20261112.md`、`weaknet-playout-monotonic-20261112.md`；票评 7068/7184 保留性能混杂及夹具修正。 |
| **#17** | 当前已不止旧票面所述 LeaseQuery／Snapshot：有客户端 ForwardRequest、Grant 消费、Applied／最终结果、调用者续接、原生状态恢复与退休处理。 | **暂缓，保持 open。** 现有协议／调用链不是全部父调用者、Agunim 正反连续、Owner/Shooter、碰撞伤害与原生四端闭环终验。保留旧失败；不按正文旧“尚未接入”重复实现，也不恢复反射研究。 | `fce6d74c` 是查询历史增量；后有 `d2abd550` 单 prefix 回归修复。**PR1053 已合** #1048 的等待及晚 Applied 退休窄修，不关闭 #17。`src/EtgMultiplayerProjectileReflectionNative.cs:243`、`:925`、`:1354`、`:1628`、`:1748`；`tests/ReflectionPauseRetirementTests.cs:246`；票评 1016/1025。 |
| **#5** | Owner setter／SetOwnerSafe 前缀退休旧玩家展示；世界登记排除重复玩家捕获；旧 terminal 背压重试；世界通道也排除已由 localPlayerShots 认领的对象。 | **保持 open。** 普通通道实现已合，无依据重套旧补丁。原生池复用、所有权多次转移、跨通道原子交接、恢复／迟到组合仍无整票闭合依据；#17 暂缓不妨碍审普通通道，但其完整反射语义未被本票离线证明。 | 已合直接提交 `682b05e`、`3283bae`；后续相关 **PR1053** 仅窄修。`src/EtgMultiplayerPlayerShots.cs:185`、`:230`；`src/EtgMultiplayerProjectiles.cs:900`；`tests/PlayerShotWorldChannelTests.cs:43`。历史 121/0 是显式世界登记／CLR 边界，非真实联合生产者验收。 |
| **#7** | 会话／世界／binding／恢复尝试身份、旧代拒收、恢复完成与原生一次提交、客户端 journal、主机楼层 checkpoint 均存在，后续枪魂／鼠迷宫恢复继续增量。 | **恢复总表保持 open。** 主机恢复仍是楼层边界；不能扩成任意房间崩溃恢复。B41 移交的临时 Paradox：恢复只写 flags，src 未见 portalEeveeTex 恢复，新的玩家实例纹理消费者仍是明确需补证的字段缺口。B21 的“每次同 mode 恢复必多计一次”不成立：原生 setter 对相同 mode 直接返回。 | `00565326` 是回执续期窄修；**PR1133、PR1271 已合**各自恢复增量。`src/EtgMultiplayerRecoveryCompletion.cs:360`；`src/EtgMultiplayerRecoveryState.cs:144`、`:460`；`decompiled/PlayerController.cs:627`、`ParadoxPortalController.cs:39`、`ChallengeManager.cs:47`。当前已有房 manager Start 钩子，旧“main 无 hook”也不能沿用；原 PR461 本身 closed/unmerged。 |
| **#8** | FrameWorkGovernor 全帧累计预算、创建／收发预算、可靠积压、PlayoutClock、断流保留，以及 Legacy 按消息 Delivery 映射均已有。 | **性能总表保持 open。** 0x10 敌人根姿态仍以接收时刻插值；弹丸 SourceOffsetEstimator 仍在前 8 个有效包后固定偏移，长局漂移不能自动跟随。它们是现有能力边界，不等于已经复现当前性能故障；默认后端、真实负载、四端与 ABBA 全组证据不齐。 | **PR387、PR839、PR850 已合**。旧“Legacy 事件全不可靠”已过时。`src/EtgMultiplayerWorkScheduler.cs:29`；`src/EtgMultiplayerSteamTransport.cs:467`；`src/EtgMultiplayerProjectileMotion.cs:233`；`src/EtgMultiplayerMod.cs:4299`、`:4630`。不建议无现役帧证据就池化或改全局时钟。 |
| **#9** | Goop 定义、四类创建、形状变换、单格捕获／回放、来源 token、寿命校正、分片 baseline、安装／尾补及 repair 已实现；历史水桶等接受保留。 | **Goop 总表保持 open。** #860 是实际源码反例；火冰电时长、来源／接触伤害／多 manager／世界清理的整组闭合仍不能由已有通道替代。kind13 的旧 TargetInvocationException 记录无栈，不当当前已定根因。#254/#255 行政并票不是两个子项验收通过。 | **PR861、PR873、PR889 已合**有限修复，**PR894 只诊断**。`src/EtgMultiplayerGoop.cs:1609`、`:1843`；`src/EtgMultiplayerGoopNativeAdapter.cs:641`；`decompiled/DeadlyDeadlyGoopManager.cs:271`、`:1834`、`:1888`；`tests/GoopInterleavedRemoveTests.cs`。PR873 的 whole-floor reset 等旧缺证保留。 |
| **#11** | 玩家射击租约、owner/binding/floor 身份、墓碑／terminal、各种副本到期清理已有；后续稳定 mesh 有 250ms 刷新，子动画迟到缓存也已修。 | **展示租约总表保持 open。** 不应再称 #5 尚未合入；也不能用 #5 或稳定 mesh 的窄 PR 代替所有弹体、光束、拖尾、池复用及跨恢复迟到生命周期。原生 Projectile.OnDestruction 与池归还不是统一 TTL 合同。 | **PR836、PR864 已合**各自窄修。`src/EtgMultiplayerPlayerShotLease.cs:49`；`tests/PlayerMeshLeaseTests.cs:330`、`:398`；`decompiled/Projectile.cs:1485`；`docs/current/weaknet-beam-lease-20261112.md`。历史 owner 80/0、生产 121/0 不扩成整组通过。 |
| **#12** | 原生 readiness、首层席位冻结／布局校验、门禁／换层屏障已有；当前 Ark 由合法主机走原生资格与选路，特殊路线、接力及图鉴交接后续已补。 | **换层／就绪总表保持 open。** 旧“END_TIMES 一概胜利”已修，不能再列待实现。合法进入、断流、重连、重启、丢包的完整组合及跨接力恢复边界仍未整体闭合。followLoadTimer 一值两用是已登记设计债，没有新反例不借题重构。 | **PR388、PR1023、PR1057、PR1271 已合**；`c8ca9761` 是首层席位离线串联历史。`src/EtgMultiplayerFloors.cs:396`、`:1018`、`:1743`；`tests/FloorReadinessProductRegression.cs:408`；`decompiled/ArkController.cs:418`；`docs/current/multiplayer-flow-audit-20261115.md` 保留跨接力及旧 FAIL。 |
| **#21** | 物理房间处理／可见性钩子、诊断接线已有；诊断当前由 ETGM_ROOM_DIAG 开关默认关闭。 | **暂缓，保持 open。** 黑屏症状保留；票面直接归因五类占用钩子的说法已被后续反驳。最新线索是主机根 z 冻结而 xy 可移动，怀疑 Update 中途异常；具体抛点无栈，不能为此改可见性、强置 CURRENT 或撤防护。 | 未找到本票根因修复 PR。`src/EtgMultiplayerRooms.cs:335`、`:369`；`src/EtgMultiplayerRoomPresentation.cs:69`；`decompiled/PlayerController.cs:1834`、`:1848`、`:8748`；`decompiled/Dungeonator/RoomHandler.cs:906`；票评 4834/4932/10320。已有本机三层对照未复现，不等于用户故障已修。 |

**#860 的可修性与最小边界**

确定的因果链是：合法 host 顺序 Add1→Remove2→Add3；client 收 Remove2 时等洞，随后 Add3 越洞进原生；replay1 消洞后 replay2 的“仅等更早缺口”条件满足，原生按坐标删掉 Add3。prefix/cut 虽到 3，但地面已经不存在，opId 判重又阻止 duplicate3 重建。`RemoveGoopCircle` 只认圆内坐标，`RemoveGoopedPosition` 不认 host opId；`ForceClearGoopsInCell` 会换算世界格并遍历所有 manager。因此这是已有真实离线失败对应的顺序缺陷，不是为了理论并发添加防御。

可以围绕这条因果链修，但**当前还没有只改一处便可接受的候选**。整项跳过旧删除会违反部分重叠情形：旧地面 {A,B}、新地面 {A} 应保 A 清 B。按 frameGooped 代替 host opId 也不成立，它是原生本地帧。

优先评估复用真实 baseline：只记录成功进入原生创建路径的最高 creation opId；落后的删除不执行、不标记已应用，转入 snapshot-required；最终以真实安装清旧余部并保留新区域。不能拿通用 appliedMax 代成功创建水位，过期 marker 也会被 Mark。该方向仍有明确阻断：`EtgMultiplayerGoop.cs:3032` 达到 wait cap 后清 Requested、保留 Required；`:3040` 随后只 pending-return，若没收到 Begin，`EtgMultiplayerGoopBaseline.cs:2131` 的 assembly watchdog 不处理 Idle，不能自行重臂。PR889 只改 Begin 接纳前缀，未解决此处。

若后续实施，应在现有修复状态机内连同这条重试停转一起处理，保留既有 1.5s 请求节流和安装互斥；不新建通用 ACK、永久墓碑或逐格因果框架。目前没有执行这套方案，不能承诺最终补偿成功。最小验证还需覆盖当前三 kind、部分重叠保 A 清 B、正常后续 Remove4、TTL／definition／manager、ForceClear 世界格多 manager，以及 Begin 未到和真实安装后的收敛。已有 48/3、110/0 均不改写；本次不启动任何验证。

**#248 有把握的有限修复点**

`BirthGroupLedger.DecideGroup` 在 `Received >= Total` 且未全部 settled 时直接返回 ContinuePrepare，绕过后面的 250ms 截止。静态最小输入：一个已 seal、成员已齐的组，只准备其中一部分，持续因原创建预算而无法准备其余成员；无论 now 超过截止多久，该分支都不降级，`TickBirthGroups` 会持续等待。不是本轮运行复现，且不声称预算饥饿必然发生于真实对局。

可只在这个已收齐分支补“自首次收齐起的有限准备期限”，到期复用现有 CommitPartial／释放未准备成员路径；旧 `5e6bef4b` 已提供两种收齐顺序与 now=0 的思路，但被回滚，必须重新核当前输入，不能整包重套或把旧 tests-only analyzer 合入当产品修复。每帧 128 提交与“完整组首显同帧”的冲突另列，不以放大预算、减少成员或删除碰撞条件顺带解决。

**不建议直接改产品的两处**

- #710：先用现有准备／安装分支做定向证据，区分未发、未收、未组齐、prepare 拒绝和 ready 拒绝。没有因果证据时去掉 floor／namespace／ready 门会破坏现有隔离；本轮没有运行旧哈希入口或自造替代 runner。
- #7：临时 Paradox 新实例的 flag／纹理缺口值得有限后续，但还需确认实际原生资源取得和恢复消费者；不为挑战次数再造 stat／unlock writer。原生同 mode setter 有提前返回，不能凭 ApplyRecoveryInventory 中一条赋值就断言每次必重复计数。

收尾：没有修改主仓任何文件或 Gitea 状态；没有补跑旧测试、进程操作、清理、部署或发布。静态确认、历史执行结果与尚未验证的修复方向分别保留。
