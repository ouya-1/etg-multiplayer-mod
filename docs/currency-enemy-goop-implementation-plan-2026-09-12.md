# 联机 Mod 后续实现与补充审查方案：全队货币、敌人本体、地面粘液及同步可靠性

日期：2026-09-12

状态（2026-09-14 更新）：**G2 已推进到 R4 的权威地形闭环（协议 20）：原生 cell 读取/受控重建、live op 重放与缺口补齐、16×16 cell 基线传输均已实测；但“火在烧”残余计时仍有一个真实反例，G2 未关闭（见 docs/r4-delivery-2026-09-14.md §5）。** 历史状态：B0/H1/H2/C/E(第一步)/G1/G2-lite 已实施（协议 16→17、恢复格式 1→2）；F1–F8 修复与货币/Goop 主体已落地并通过纯逻辑反例与产品编译，尚未完成四开实机整轮验收。** 下方各节正文中"尚未实施/待实施"的原始表述指本方案刚成文时的状态，实施进度以本状态行和第 12 节为准。

## 12. 实施进度（2026-09-12 晚，本方案第一轮实施）

### 12.1 已交付的产品改动（全部编译通过；DLL SHA256 见第 12.4 节）

| 批次 | 实际交付 | 代码落点 |
| --- | --- | --- |
| B0 | F2/F5/F6 反例以真实产品源码固化为独立运行器（先证明旧逻辑 3 项全 FAIL，修复后同工具全 PASS）；证据 `build/plan-b0-counterexamples-20260912.log` 与修复后 `build/plan-b0-counterexamples.exe` | `tools/PlanB0Counterexamples.cs` |
| H1-F1 | 死 owner 子弹：owner 独立初始化（`Owner/Shooter` 仅活 owner 才赋值）、创建后先登记再初始化、初始化异常即销毁半创建对象（`projectileCreationFailures` 计数）、同 id 重建前先销毁旧对象 | `src/EtgMultiplayerProjectiles.cs` |
| H1-F6 | 模板键改为含全字段的值类型 + 完整相等比较；纯逻辑断言 key(1,400,1,0,0)≠key(2,3,1,0,0) 且两元组在字典中共存 | `src/EtgMultiplayerProjectileTemplateKey.cs`、`tests/TransactionCounterexamples.cs` |
| H1-F4 | 客户端普通币不再进入装备 escrow；`PersistClientRecovery` 失败时隔离非法条目（`recoveryInvalidEscrow` 计数）并恢复可见，重试一次保存；装备 escrow 的严格校验原样保留 | `src/EtgMultiplayerPickups.cs`、`src/EtgMultiplayerReconnect.cs` |
| H1-F8 | 延后数据报不再重复计入 `packetsIn`/`PerfReceiveBytes`；新增 `deferredDrainedPackets/Bytes` 单独口径 | `src/EtgMultiplayerMod.cs`（收包泵） |
| H2-F2 | 样本历史改为序号感知：旧序号拒绝、同源修订原位替换、同帧到达按源采样节拍（玩家 0.05s/敌人 0.1s）保留源间隔；不使用人为 epsilon | `src/EtgMultiplayerSampleHistory.cs`、两处调用点 |
| H2-F3 | 玩家位姿包扩展 4 字节单调序号（协议 17），接收端按连接做回绕安全水位，旧包/重复包在改位姿前拒绝（`stalePlayerStateRejects`）；心跳/身份/名单不触碰水位；自测探针同步更新 | `src/EtgMultiplayerMod.cs`、`src/EtgMultiplayerSession.cs`、`src/EtgMultiplayerIdentity.cs` |
| H2-F7 | PendingBlankReplay 增加 `connectionGeneration`：入队绑定、应用前复核、连接清理时随连接丢弃（`blankStaleGenerationRejects`）；保留公平调度/限额/ACK/silent 语义 | `src/EtgMultiplayerBlanks.cs`、`src/EtgMultiplayerSession.cs` |
| E-F5 | 墓碑权威改为精确账本 `TombstoneLedger`（65536 位/层 ≈ 8KiB）：每个下葬 id 精确记忆，600 秒过期只丢时间戳不丢事实；Bloom 仅留作淘汰诊断，不再决定出生；`nextEnemyId` 超 ushort 上限显式拒绝（禁止静默复用） | `src/EtgMultiplayerTombstoneLedger.cs`、`src/EtgMultiplayerWorld.cs`、`src/EtgMultiplayerMod.cs` |
| E-本体 | `ApplyEnemyBodyFrame`：按原生 frame 的 **collection+spriteId 成对**应用（对齐 tk2dSpriteAnimator.SetSprite），空 clip/空帧/越界/缺资源全部校验并限频诊断（`enemyBodyFrameInvalid`），异常不再静默吞掉；不调用会触发动画事件的 SetFrame/Play | `src/EtgMultiplayerMod.cs` |
| C | 全链路：`AIActor.HandleLootPinata` prefix/finalizer 源上下文（finalizer 原样重抛异常）；`SpawnDebris` postfix 统一观察（`currencySpawnDepth`∪`deathRewardDepth`）；`IsMetaCurrency` 排除局外币；主机一币一 `WorldCoin`（广播 MsgCoinSpawn），客户端触币→Claim（主机按权威位姿/楼层/倒地校验，`coinCollectRejects`）→ Grant（`grantId` 去重 + 代次 + 有界重发至 ACK）→ 四端钱包各 `+amount`（原生 `carriedConsumables.Currency`）；吸取飞行动画 0.3s（各端本地），只有领取者本地收款反馈；过期/坠落→Expired 终态（MsgCoinRemove），与 Collected 严格区分；客户端本地铸造（如翻桌重放）走 Announce/Adopt，10 秒未采纳回退本地原生；`ClearWorldCoins` 随楼层/会话清理 | `src/EtgMultiplayerCurrency.cs`（新）、`src/EtgMultiplayerWorldLoot.cs`、`src/EtgMultiplayerPickups.cs` |
| C-恢复 | 收益账本（`incomeGeneration`+`appliedEarned`）与钱包同份恢复日志原子保存（RecoveryFormat 1→2，旧格式显式拒绝）；检查点保存/恢复累计收益并在续局时**升级代次**拒绝回滚前授予（C-T7）；代次落后（新加入）自动追赶、超前（回滚后）拒绝；每 5 秒账本快照收敛丢失授予；`StartSession` 重置账本 | `src/EtgMultiplayerRecoveryJournal.cs`、`src/EtgMultiplayerRecoveryState.cs`、`src/EtgMultiplayerHostCheckpointState.cs`、`src/EtgMultiplayerHostContinuation.cs` |
| G1 | 主机低层原语捕获（AddGoopCircle/Ring/Line/Rect/RemoveGoopCircle postfix，Timed* 协程自然展开为低层原语，不重复计数）；同帧批量编码（≤14 原语/包，按定义分组）；客户端经**原生管理器 API** 重放（`applyingNetworkGoop` 防再发布），几何/玩法效果/寿命/变性全部由原生代码执行；源死亡不删除已铺地形（世界事件与源解耦） | `src/EtgMultiplayerGoop.cs`（新） |
| G2-lite | 每层有界日志（512 原语）+ 客户端每层请求（MsgGoopRequest）→ 主机按定义寿命过滤后分帧重发；客户端按序号水位去重（重放不续命）；楼层/会话清理 | 同上 |
| 夹具 | 新场景 `currency`：真实敌人生成（`AssignedCurrencyToDrop=10`）→ 原生击杀 → 四端断言总面值 10、唯一世界副本、B 端真实走位吸取后**四端钱包精确各 +10**、零拒绝；environment 货币阶段改写为 WorldCoin 语义（SpawnCurrency 保留为 C-T8 来源分类覆盖，注释已更正）；runner 与整轮驱动注册 `currency` 用例 | `tests/FourPlayerCurrencyScenario.cs`（新）、`tests/FourPlayerEnvironmentScenario.cs`、`tests/run_four_player.ps1`、`build/run_b10_round.ps1` |

### 12.2 F7 可达性结论（按方案要求的验证记录）

在当前产品入口下，**常规路径无法在 2.5 秒有效期内移除/替换连接**：唯一的按连接清理入口 `TickPeerMaintenance` 依赖 `PeerTimeout=8s`（`EtgMultiplayerSession.cs:12`），远大于 `BlankReplayExpiry=2.5s`（`EtgMultiplayerBlanks.cs:68`）；会话级清理（restart/leave/epoch 变化）由 TickDeferredBlanks 既有的 epoch/floor 复核覆盖。因此 F7 **未被定性为已发生的现场 bug**，本批按方案原话以"防御性隔离加固"交付（代次绑定+应用前复核+连接清理联动），若未来连接生命周期入口变快（如主动踢出），该加固即为正确性前提。

### 12.3 测试与验收状态（如实）

- **纯逻辑**：F2/F5/F6 反例（真实源码）修复前 3 FAIL → 修复后 3 PASS；反例套件并入 smoke。
- **runtime smoke（最终构建 `0DBECB82…`）：676/676 全绿**。
- **四开 `currency` 场景：FOUR-PLAYER-PASS**（`build/four-player/20260912-213318-141`）：真实敌人死亡奖励总面值 10、四端唯一世界副本、指定收集者（客户端 B）真实走位吸取后**四端钱包精确各 +10**、零拒绝。C-T1/C-T2/C-T3 精确断言实证通过。
- **四开 `environment` 场景：FOUR-PLAYER-PASS**（`20260912-233204-216`）。door 阶段失败根因=夹具问题：①未排除 BOSS 房（BossAssembly 按设计把主机拉回集合点，SEAL-WAIT 连续日志实证）；②blank-txn event2 基线在 barrier 后读取被抢先执行落入。均已修。
- **四开整轮（冻结 `0DBECB82…`，`build/b10-round-summary.txt`，manifest `round-manifest-20260913-002403.csv`）：18/21 通过**——正确性矩阵 13 项全过（含 host-resume 水位重置修复后）、负载三档全过、**outage-0.5s/outage-2s（遗留复测通过）**、gameplay-20min（遗留复测通过）、overload-5b。**未过**：`environment`（本轮启动挂起类失败，单跑同构建 PASS 待重跑）、`gameplay-weak-80ms`/`gameplay-bad-150ms`（客户端弱网大帧 553-1798ms，与既有"断网积压追赶无每帧预算"同类未决发现）、LOAD-LADDER 两项（overload=4.66x<5x、2x=1.21x<1.5x，梯子对实测敌人数敏感，旧构建同 fail）。
- **F8 修正后统计基线已重建**：rxPackets/rxBytes 只计物理收包（`deferredDrainedPackets/Bytes` 单独口径），弱网/20 分钟/B/2B 各档在冻结 `0DBECB82…` 上完成。
- **未做（明确留待下轮）**：E2 第二步（部件描述符/阶段一致性、按现场 GUID 采样）、G2 完整按块权威基线（现为 G2-lite 日志重放）、C-T4~C-T10 的专项四开注入、真实四机/公网、dist 重打。

### 12.4 构建

- **最终构建并已部署：`build/EtgMultiplayerMod.dll` == `BepInEx/plugins/EtgMultiplayerMod.dll` == `0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73`**；该哈希通过 smoke 676/676、四开 currency/environment 场景与整轮 18/21。**dist 未重打**（三处哈希不一致，等 3 项未过关闭后统一）。

本轮阅读了 [PROGRESS.md][progress]、[PROJECT_STATUS.md][status]、[主机卡顿与同步方案 v2][stutter-plan]，并对照当前插件源码、原版反编译代码、测试夹具和已有测试产物。补充审查中曾将两个纯 C# 源文件在 PowerShell 中编译到内存以检查样本历史和墓碑过滤器，并验证模板键碰撞；这不是产品插件构建或 Unity 实机测试。相关输入、结果及限制记录于第 10 节。

本次按要求整理、更新本文件，**没有修改产品代码、构建或部署产品插件、启动游戏，也没有把拟议修复标记为完成。** 第 11 节提供扩大范围后的实施提示词。

### 12.5 R1 测试基础接续（2026-09-13，产品冻结）

本批不是从零开发，12.1 的 B0/H1/H2/C/E1/G1/G2-lite 与 IP 四人功能全部保留。
产品源码/构建/部署不变，SHA256=`0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73`，protocol 17/recovery 2。
实现了参考源码驱动的九房 JSON/锚点、53 文件迁移表、exact flow 和隔离 fixture runner；尚未完成完整 case/oracle/故障与机制武器接入。

实测 exact-room probe `r1-20260913-151149-104` 四端各 21/21，setup teleport 与真实门步行各 1 次分账。
完整 groups `r1-20260913-151343-645` 四端各 8/9，设施生成失败/product NOT_RUN；
`r1-20260913-152042-398` 用户反馈加载挂起/鼠标限制后，仅结束已核验的本次测试进程，释放鼠标，没有重启游戏。
测试侧新增固定 launcher、显式启动门禁、cursor hook、进程 Job 归属回收、watchdog 与生成限次；
离线安全断言 8/8，fixture 编译通过，新的 Unity 安全效果未测。**未达 R1-INFRA-READY，不进入 R2，公共 DoD 未关闭。**

证据详见 [R1 Runner 安全记录](r1-runner-safety-2026-09-13.md)。
历史校正以追加方式保留：12.3/12.4 的单跑不能都归到最终 DLL，currency 归档是 `650B9139...`，
environment 是 `BAE345A6...` 且 Host 原始结果 146/146；冻结整轮 environment 失败是 event3 基线竞态。
676/676、18/21 不作为本次重跑。原正式 DLL/配置/存档以及所有失败 attempt 未覆盖。

### 12.6 R1 九房实测接续（2026-09-13 18:43）

12.5 的“完整九房未加载”已被新证据推进，但历史失败不改判。新 runs
`r1-20260913-183433-459` / `r1-20260913-183658-350` / `r1-20260913-183825-446`
在同一 fixture、seed 438270 下四端各 16/16，15 节点完整加载，实际格子与门连接 hash 一致。
`R1-M01 PASS` 的独立复核位于 `build/next-round/r1-repeatability-20260913-184251-104`。
这三次均 **infra PASS / product NOT_RUN**；无钱包/HP/ledger 回写，不是本方案产品回归重跑。

本次离线合同 171/171、安全合同 9/9；新增严格 schema/case 选择、run-scoped 故障控制器、真实 UDP
首 ACK/显式乱序及 0.5s/2s 断流合同。四端运行时目录独立，正式 DLL/配置/Slot 保持原 hash。
已有产品与协议完全不变；仅继续 R1 原生导航、机制 case、产品缺陷反例、清理/时间统计。
**仍不标 R1-INFRA-READY，公共 DoD 未关闭，不执行 R2。** 详细 attempt 和限制见 PROGRESS 顶部。

### 12.7 R1 测试基础交付（2026-09-13）

本方案 12.1 的产品成果和 IP 四人联机全部保留。R1 只改测试侧及文档，没有修改/编译产品，
52 源文件及 build/deployed 仍匹配冻结 `0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73`，
protocol 17/recovery 2。状态为 **R1-INFRA-READY；infra PASS / product FAIL；公共 DoD 未关闭**。

用户明确 R1 交付场地、写用例的规范和复用工具，不要求本批完成全部玩法测试。九房、53 文件机制映射、
case 合同、作者模板、统一登记、六阶段、原生 oracle、故障/复位及隔离执行已落地。
目录 36 项中 28 项保留 draft，不冒充已实现/已测；旧自然地牢、装备/复活/续局回归均保留。

最新三次九房四端每次各 18/18（含退出清理），同 seed/fixture/实际布局；
参考组四端产品各 73/73；10 故障档实开与原始交付关联复核通过；输入错误、正常开局不注入、
装载失败后 20 个资源全部释放、启动超时保护均有独立证据。本次离线 186/186、安全 9/9。
T03-02 三个客户端真实迟到弹体缺失仍 FAIL，清理后原生换层通过；
首 CoinClaim 丢失的 Host 拒绝检查 FAIL 也保留，四钱包净 +10/+7/+10/+10，不混淆两种结果。

同候选新旧货币测试均实跑四端 +10：旧 56.823s、新 56.313s，不据单次接近的时长宣称显著提速。
两次真实启动心跳超时、故意失败和早期工具失败没有改判或覆盖；未放宽安全阈值，没有改防火墙/正式配置/Slot。
完整证据、每端状态及缺测边界见 [R1 交付记录](r1-delivery-2026-09-13.md)，
复用入口见 [写用例规范](r1-test-authoring.md)。本次不进入 R2；后续提示词单独交付。
历史 676/676、18/21 不作为本次结果，完整产品 DoD/真实四机/公网/发布仍未关闭。

## 1. 结论与范围

### 1.1 三个问题的结论

| 问题 | 当前可以确认的结论 | 证据强度 |
| --- | --- | --- |
| 普通打怪只有主机获得金币 | **原生普通敌人死亡掉币绕过了当前观察钩子的有效范围。** 普通金币由 `AIActor.HandleLootPinata()` 直接调用 `SpawnManager.SpawnDebris()`，没有进入 `LootEngine.SpawnCurrency()`；当前 `currencySpawnDepth <= 0` 时直接忽略返回的金币 | 原版和 Mod 调用链均已确认；本轮未实机复现 |
| 四人应同步获得同额金币 | 当前做的是“每人一份私有地面拾取物，各自领取”，不是“一次世界拾取，四个钱包同额入账”。即使补齐漏接入口，也还没有完成这项要求 | 当前生成、领取、提交代码确认 |
| 浮空武器、看不见敌人但能碰撞受伤 | 敌人副本、可见位和碰撞链路已经存在，但身体恢复只覆盖单个 sprite；帧应用不带 `spriteCollection`，附属部件和身体也没有通用一致性/修复机制。**不能仅凭现象断言某一种敌人的 prefab 没加载** | 结构性缺口已确认；具体触发 GUID、状态和损坏部件仍需现场采样 |
| 史莱姆粘液只有主机可见 | 客户端冻结敌人行为，也冻结 `GoopDoer` 等产物生成组件；当前没有独立的 Goop 定义、生成、存续或恢复消息。破桶时本地重放铺水不等于敌人粘液已同步 | 缺少同步通路已确认；具体史莱姆使用的 Goop 类型待记录 |

**优先路线：先冻结可复核基线并补失败证据，优先修复会影响战斗、持久化、位姿和验收统计的底层缺陷，再推进三项功能闭环。** 货币必须走真正的原生掉落和吸取路径；敌人修复先采集本体证据；粘液按有玩法效果的地形状态同步，不当作普通装饰贴花。完整批次和依赖见第 7 节。

### 1.2 本方案采用的玩法解释

为保留原版拾取和吸取过程，本文采用以下默认规则：

1. 普通金币先掉在世界里；任意一名队友实际吸取/拾取后，四个独立钱包各增加该金币面值。
2. 一次实际掉落的普通金币合计 10，全部领取后，四人各 `+10`，不是四人平分 10，也不是只有领取者 `+10`。
3. **同步的是收入，不是钱包余额。** 商店继续各自购买、各自扣款。
4. 同房间所有人看见同一枚世界金币飞向实际领取者；每个收款端另有本地收款反馈。远处队友不必折返拾取自己的副本。
5. 黑色/绿色等外观不是货币分类依据，必须使用原版类型字段；`IsMetaCurrency` 的局外货币不并入普通金币账本。

“怪物一掉币就自动给全队入账、不需要任何人领取”是另一种规则。如果以后选择该规则，只改变授予触发点，不改变本方案的收益去重、恢复和独立消费设计。实施时不要把两种触发方式同时打开。

### 1.3 范围不只限于三个游玩问题

补充审查还发现了死亡 owner 子弹创建、同帧样本丢失、玩家位姿乱序、货币 escrow 污染恢复日志、敌人墓碑、子弹模板键、Blank 连接隔离以及接收统计重复计数八项问题，分别编号为 **F1–F8**，详见第 10 节。

这些发现的证据强度不同：F2、F5、F6 有已执行的纯逻辑验证；其余主要来自源代码调用链，F7 的实际触发还依赖特定连接切换时序。**不能把八项都写成已在四人游戏中复现，也不能把它们全部归因到“浮空武器”。** 后续继续审查相关链路，但不借此扩展为无关系统重写。

## 2. 当前到底实现了什么

### 2.1 已核对的基线

| 项目 | 本轮核验结果 |
| --- | --- |
| 插件显示版本 | `0.8.4`，见 [插件常量][mod-version] |
| 当前协议 | `ProtocolRevision = 16`，不是 v2 文档旧段落里的 14，见 [身份协议][identity] |
| 构建 DLL 与部署 DLL | 两者 SHA256 相同：`9FEF00E16080CBCBBF7BFE2B9A15211DAF34CE9819B5BA5FF83E28AC093D6E8C` |
| 源码与已有测试构建的关联 | 当前 48 个产品源码文件全部匹配 [20260912-053607 manifest][manifest] 中的 `product-source` SHA256 |
| 分发包内 DLL | [现有 ZIP][dist] 内为 `7F5FF2E78333C39CC5ABDE5606BDEC578D998E127AA680BFBF295B3F045FE746`，**与当前部署不同** |
| 已有 smoke 结果 | [日志][smoke] 记录 `658/658 passed; failures=0`；本轮只是读取，没有重跑 |

因此，后续实机排查首先核对四台机器的 DLL 哈希。只看到四端都是“0.8.4”，不能证明四端代码相同；也不能默认队友已经安装当前工作区的修复。

### 2.2 功能矩阵

“有实现”只表示存在产品链路，不等于所有敌人、武器、地形和公网情况都通过验收。

| 领域 | 当前实际具备的功能 | 主要代码与边界 |
| --- | --- | --- |
| 会话与身份 | UDP 主机加三个客户端、槽位分配、名单、角色身份、心跳、稳定参与者身份、协议检查 | [Session][session]、[Identity][identity]；不是 Steam 中继或专用服务器 |
| 开局与换层 | 前厅集合、同种子楼层、楼层描述符及就绪确认、出口/电梯集合约束 | [FoyerGate][foyer]、[Floors][floors]、[Exits][exits] |
| 玩家显示 | 远端角色位置、动画帧、翻转、锚点、名字和几 P 标签 | [Mod][mod-version]、[Names][names]；玩家位置包仍缺独立状态序号 |
| 分房间游玩 | 网络玩家占房、房间激活/封门、远端目标及视野辅助 | [Rooms][rooms]、[Targets][targets]、[EnemyViews][enemy-views] |
| 敌人同步 | 主机原生 AI；客户端按 ID/GUID 创建冻结副本；10Hz 位姿；每实体序号；缺失定义请求；删除和墓碑 | [出生与冻结][enemy-spawn]、[快照][enemy-snapshot]、[World][world]；不等于完整身体/部件状态复制 |
| 敌弹 | 主机原生弹幕；20Hz 状态；客户端真实 Projectile/刚体副本；本地受击与接触上报 | [Projectiles][projectiles]、[Vitals][vitals]；副本不是纯图片 |
| 队友开火 | 队友射击、部分激光与拖尾网格的无伤害视觉副本、本地抛壳 | [PlayerShots][player-shots]、[PlayerMeshes][player-meshes]；不等于所有原生发射副作用都跨端产生 |
| 战斗与统计 | 客户端命中请求、主机原生扣血及去重、实际伤害/击杀统计；玩家生命/护甲上报 | [Combat][combat]、[Vitals][vitals]；不能称为所有玩家受伤都由主机重算 |
| 特殊演出 | 已有 Boss 状态/血条/部分开场与死亡、火箭、Spectre 阶段/分身/手枪/阴影的专门处理 | [Bosses][bosses]、[BossAssembly][boss-assembly]、[RocketSync][rockets]、[Spectres][spectres]；不是所有特效的通用同步系统 |
| 环境交互 | 桌子生成/翻转/推动，破坏物状态及原生重放，环境请求事务和 ACK | [Environment][environment]；原生重放产生的本地水迹没有统一地形账本 |
| Blank | 源参数、事务、ACK/重试、去重、silent 语义、Table Tech 入口、效果与重放分离 | [Blanks][blanks]；现有实现仍须与完整发布门槛分开评价 |
| 掉落与装备 | 私有世界奖励、按身份独立装备抽取、F 公开共享、领取提交/ACK、装备状态恢复 | [WorldLoot][world-loot]、[Pickups][pickups]、[Sharing][sharing]、[PickupState][pickup-state] |
| 合作生命周期 | 倒地、救援、全队结算、主机重开 | [Lifecycle][lifecycle]、[Scoreboard][scoreboard]、[Restart][restart] |
| 恢复与续局 | 客户端恢复日志、装备/钱包保存、主机楼层检查点续局 | [RecoveryJournal][recovery-journal]、[HostContinuation][host-continuation]；不是任意时刻无损主机迁移 |
| 性能加固 | 接收预算、内部消息分类、有界缓存、环境索引、部分业务公平调度、分析统计、样本历史和网格重组 | [收包泵][receive-pump]、[Profiler][profiler]、[SampleHistory][history] |

### 2.3 文档需要纠正的地方

1. **“敌人掉币走 SpawnCurrency”不符合普通死亡奖励的真实路径。** 对应旧结论和测试都需要更正，不能继续沿用。
2. **“四端各自领取测试通过”不证明全队同步收入。** 当前测试调用 `SpawnCurrency(5)`，随后把每个玩家 `WarpToPoint` 到自己的金币，且只断言钱包 `> before`，没有断言四端都精确 `+5`，也没有测试正常吸取。见 [当前货币夹具][currency-test]。
3. v2 顶部“B 批尚未实施”已落后于源码。当前已有敌人序号、三样本历史、部分队列/墓碑加固和网格重组；但源端模拟采样时间、跨机时钟映射、玩家位置序号和完整调度方案仍不能算完成。
4. “Goop 的敌人伤害都走客户端命中请求”不准确。客户端只将特定玩家来源字符串转成敌人命中请求；原生 Goop 使用 `#GOOP` 伤害来源，不在该白名单内。见 [伤害过滤][enemy-damage]、[原版 Goop 效果][native-goop-effects]。
5. 最新整轮汇总实际有 **21 个用例，15 通过、6 失败**；复跑后其中 3 个失败转为通过，按逐项最佳结果是 **18/21**，不是 18/20，更不是同一冻结构建下整轮全绿。汇总还有负载比例 `LOAD-LADDER FAIL/SKIP`，复跑摘要没有证明这些门槛已重新通过。见 [整轮汇总][round]、[复跑汇总][rerun]。
6. `outage-2s`、`gameplay-bad-150ms`、`gameplay-20min` 仍有未通过记录。不能把客户端大停顿直接定性为“非 Mod”：当前 [PumpReceive][receive-pump] **已经有预算**，下一步应查业务队列、资源创建、Socket 内积压和归因覆盖，不能照抄旧结论“客户端完全没预算”。

## 3. 货币：先补漏接，再实现全队收益

### 3.1 已确认的漏接调用链

普通敌人死亡的路径是：

```text
AIActor.HandleRewards()
  -> HandleLootPinata()
  -> GetCurrencyToDrop(原版最终掉落金额)
  -> SpawnManager.SpawnDebris(coinPrefab, ...)
  -> GetOrAddComponent<DebrisObject>()
  -> DebrisObject.Trigger(...)
```

依据：[HandleRewards][native-rewards]、[普通金币组装与实际创建][native-loot-coins]。

当前 Mod 的有效观察条件是：

```text
LootEngine.SpawnCurrency / SpawnCurrencyManual
  -> currencySpawnDepth++
  -> SpawnDebris postfix
     -> if (currencySpawnDepth <= 0) return
     -> ObserveCurrencyNow()
```

依据：[货币钩子与深度判断][currency-hooks]。

普通死亡奖励没有经过上面的 `LootEngine` 入口，因此钩子虽然安装成功，仍忽略了正常打怪产生的金币。金币没有注册为网络拾取物，主机继续按原版领取；客户端没有对应生成消息。**这是比 HUD 更直接、证据更充分的首要问题。**

Boss 的普通金币也有直接进入 `SpawnDebris` 的路径；同一方法里的 `SpawnCurrency(..., isMetaCurrency: true)` 是局外货币，不能把它误认为普通金币已经覆盖。

原版 `CurrencyPickup.Pickup()` 确实给 `GameManager.Instance.PrimaryPlayer` 加钱，但四个游戏进程各有自己的 PrimaryPlayer。不能仅凭这个字段把问题归为“原版写死网络主机”，也不能遍历本机 `AllPlayers` 就以为已经给三个网络队友发了钱。

### 3.2 还存在的相关缺口

| 缺口 | 代码依据 | 影响 |
| --- | --- | --- |
| 领取结果只有一个 winner | [RegisterPersonalWorldLoot][personal-loot]、[CommitHostPickup][pickup-commit]、[FinishClientPickupOutcome][pickup-finish] | 没有一次世界领取向四个钱包分别授予收益的语义 |
| 主机隐藏其他人的私有金币副本 | [TrackPickup][pickup-track] 对非本机 owner 执行 `SetActive(false)` | 主机持有的副本不能跟随客户端吸取运动 |
| 客户端领取距离按主机副本位置判断 | [ClaimIsInReach][pickup-reach]，距离平方必须 `<= 9` | 若客户端金币通过吸取移离出生点，玩家碰到本地金币也可能被拒绝；主机本地领取没有同一远端校验 |
| 生成包周期性位置对齐可能与吸取竞争 | [HandlePickupSpawn/AlignSharedPickup][pickup-create]、[TickSharedPickups][pickup-tick] | 原生 mover 与网络对齐可能同时驱动物体；需要记录确认实际 prefab 的 `PickupMover` 和 `debris.Static` 状态 |
| 客户端生成普通币的“请求主机铸币”链路实际不通 | [ObserveCurrencyNow][currency-observe] 发送 `kind=4`、bit0 为 0；[日志校验][recovery-journal] 只允许 `kind<=3 && bit0!=0` 的 escrow；[主机 Drop 校验][pickup-drop] 也要求 bit0 | 启用恢复日志时可能先在发送前失败；即使绕过日志，主机仍不接纳这种世界币请求 |
| 观察时机早于原生初始化完成 | [LootEngine 原版][native-spawn-currency] 和 [AIActor 原版][native-loot-coins] 都在 `SpawnDebris` 返回后才加/配置 Debris | 不能在 postfix 中假定落地、`PreventPickup`、寿命、运动参数已经齐全 |
| 未区分普通币与局外币 | 当前 [CurrencyDebrisPostfix][currency-hooks] 没有 `IsMetaCurrency` 过滤 | 后续全队钱包改造必须显式排除，不能把局外收益写入本局钱包 |

距离问题是**代码可构造的失败路径**，但不是本轮已经实机确认的第二个根因。正常打怪入口漏接应先修，吸取问题通过新增夹具单独验证。

### 3.3 C1：准确观察所有本轮支持的货币来源

推荐保留“捕获实际创建对象”的方式，不回到按坐标扫描或按请求金额猜掉落的方案：

1. 在原有 `LootEngine.SpawnCurrency/SpawnCurrencyManual` 之外，给 `AIActor.HandleLootPinata(int)` 增加源上下文。
2. 源上下文至少记录来源类别、网络敌人 ID 或本地源事件 ID、楼层、是否主机权威生成。用可重入栈或深度加上下文，异常退出也必须清理；Harmony finalizer 不得吞掉原版异常。
3. `SpawnDebris` postfix 只捕获返回值上的实际 `CurrencyPickup`。过滤网络重建、自身视觉重放、客户端敌人死亡重放以及 `IsMetaCurrency`。
4. 先登记对象和来源，在原生调用结束或受预算控制的帧末读取完整 Debris/拾取限制信息。不能等到 `CurrencyPickup.Start` 才阻止它提前走原版入账。
5. 金额取实际金币的 `currencyValue`，不要在外层 `SpawnCurrency` 和内层 `SpawnDebris` 各记一次。原版 Bank Bag、敌人金币倍率和面值拆分只执行一遍。
6. 出生时立即打网络标记/临时领取保护，完成网络登记后才允许网络领取，防止“登记前主机原版先捡到”。
7. `GetInstanceID()` 只能用于本进程临时去重；跨端实体使用主机分配的单调 `coinId`，并带会话和楼层隔离。

第一批必须覆盖：普通敌人、Boss 普通金币、原版 `SpawnCurrency`、手动限时金币。卖装备、翻桌掉钱、道具/协同收益需列出来源规则，不能只靠“都是 CurrencyPickup”就反复扩大发钱。

### 3.4 C2：普通金币脱离“装备私有副本”链路

新增专门的网络金币记录，保持现有装备/血包/弹药/钥匙领取规则不变：

```text
WorldCoin:
  runEpoch, floor, coinId, sourceEvent
  amount, visualAssetKey, position, motionSequence
  phase = Airborne | Grounded | Attracting | Collected | Expired
  collectorParticipantId
  pickupRestrictions, optionalExpiry
```

- 每枚原生世界金币只有一个逻辑 ID；每个进程最多一个世界显示副本。主机不再为四个 owner 各造一枚隐藏币。
- 主机仍决定掉落结果、合法领取者和终态。客户端只能提出对已有 `coinId` 的吸取/领取请求，不能自报金额让主机创建任意收益。
- 主机取四个有效参与者的网络位置选择吸取目标，不能只调用原版“最近本地玩家”而永远只选主机。
- 网络币只允许一个运动控制者。推荐用小型网络目标适配器复用原版 Pathfinder、刚体和 `PickupMover` 的加速参数；客户端副本不再自主寻路后又被旧出生位置拉回。
- 立即发布吸取开始/目标切换，移动状态可按低频批量快照同步；本地逐帧平滑。首次保留原版房间清空、落地和禁止领取条件，不凭空引入全图瞬吸。
- 主机校验当前权威金币位置、当前领取者位置/房间/楼层、倒地状态和位置新鲜度。进入 `Attracting` 后必须校验这一状态的当前位置，不能退回出生点。
- `Collected` 和 `Expired` 是不同终态：限时消失、掉坑或销毁不能自动当作全队已领取。

### 3.5 C3：全队收入账本，而非同步主机余额

不要直接把当前 `PickupOutcome.winner` 改成“所有人”，也不要收到金币后在四端各跑一次世界奖励分配。建议：

```text
CurrencyGrant:
  incomeGeneration, grantId, sourceCoinId, amount
  collectorParticipantId, sourcePosition
  recipients[] = { participantId, cumulativeEarned }

LocalWalletReceipt:
  incomeGeneration, appliedCumulativeEarned
```

主机处理一次合法领取：

1. 对 `coinId` 判重并锁定终态；确定本次收益的参与者集合。
2. 每名接收者的 `cumulativeEarned` 增加面值 N；生成一个不可变授予结果。
3. 主机本地也走同一收益应用函数；不能先让原版 `CurrencyPickup.Pickup()` 加钱，再套一层团队授予。
4. 可靠发送结果/累计收益快照，直到接收者确认已应用。重复领取请求只返回同一结果。

接收端应用：

```text
delta = authoritativeCumulativeEarned - appliedCumulativeEarned
if delta > 0:
    local Currency += delta
    appliedCumulativeEarned = authoritativeCumulativeEarned
```

上述比较先验证 `incomeGeneration` 和参与者身份。负差值属于旧消息或需要完整恢复的代次变化，不直接扣回玩家消费后的余额。

使用累计已授予收益，可以在丢包/乱序时收敛，而不要求每一枚金币的增量包都按顺序到达。`grantId` 另外用于视觉去重和诊断。金额检查溢出并与现有恢复文件允许的钱包范围一致。

确认账本也必须有界：连接存活时重试未确认的最新累计收益；断线成员保存身份和累计总量，不继续逐枚币无限重发。较旧授予可以在已有累计快照覆盖后压缩，视觉事件只保留短历史。当前楼层的金币终态仍须精确记住，不能因压缩收益消息而让同一 `coinId` 再次被领取；跨层后地面领取请求由楼层屏障拒绝，收入继续由本局水位恢复。

例子：

| 时刻 | A | B | C | D |
| --- | --- | --- | --- | --- |
| 初始余额 | 20 | 3 | 7 | 0 |
| 同一次世界领取 10 | 30 | 13 | 17 | 10 |
| B 自己消费 6 | 30 | 7 | 17 | 10 |
| 旧领取消息重发 100 次 | 30 | 7 | 17 | 10 |
| 再共同领取 2 | 32 | 9 | 19 | 12 |

### 3.6 身份、倒地和恢复规则

- 默认接收者为本局已登记的队伍成员，包括暂时倒地的队友；倒地不丢收益，复活不再额外补发一次。
- 暂时断线但保留本局身份的成员保留累计收益；同一身份重连按水位补齐。新身份中途加入不追溯此前收入，槽位复用不能继承上一人的钱。
- 地面金币按楼层清理；已经成立的收益按本局保存。玩家换层时未收到的上一层收益不能被当成旧世界状态丢弃。
- 在 [ClientRecoveryJournal][recovery-journal] 中，钱包与 `appliedCumulativeEarned` 必须放进同一次原子快照；现有 [WriteRecoveryFile][recovery-write] 可复用。
- 同步扩展主机检查点和客户端恢复传输。主机从旧检查点续局时，钱包、收益总量和水位一起回到同一检查点，并更换/验证 `incomeGeneration`，拒绝回滚前的旧授予包。
- 当前 `RecoveryFormat=1` 需要明确版本升级或显式迁移。不能为兼容新币而简单放宽所有旧装备 escrow 校验。
- 收到消息后先应用并生成一致的内存快照；持久化成功才发“已持久化”确认。写盘失败保持内存去重和待确认状态，不能再次加钱。
- 避免每枚 1 元币同步写整份背包。允许短窗口合并同帧/同批收入持久化，区分已应用与已持久化，并报告保存延迟。

### 3.7 吸取动画与 HUD

原版有两种不同表现，不能混为一谈：

- [PickupMover][native-pickup-mover]：地面物品加速移动/寻路至目标。
- [CurrencyPickup.Pickup][native-currency-pickup]：收款音效、头顶 `BloopItemAboveHead`，以及实际加钱和销毁。

网络实现应保留前者的可见过程，并把后者的视觉与加钱拆开：

1. 同房间四端显示权威金币的掉落、吸取路径和消失，不能收到提交后突然“从出生点闪没”。
2. 每个本地接收者获得一次短收款反馈；远处队友可以使用本地角色附近的小型收款表现/HUD 动效，不让实体穿越未加载房间飞行。
3. 视觉对象使用原版金币 sprite/收款资源，但没有 `CurrencyPickup` 领取逻辑或伤害碰撞。不能为了播动画再次调用会加钱的 `Pickup()`。
4. 收益提交不等待动画完成，动画异常/被裁剪不能丢钱；迟到补账不集中补播几百个动画。
5. 对 `grantId` 做视觉去重，池化显示对象。初始动画时长可取 0.2–0.4 秒，属于待调参数，不是已测结论。
6. HUD 继续显示各自钱包；给现有 [ConsumablesHud][consumables-hud] 增加联机会话作用域、图标/尺寸恢复和父 HUD 隐藏状态回归。

## 4. 敌人本体：区分真实隐身与显示损坏

### 4.1 当前处理已经做到哪里

- [HandleEnemySpawn][enemy-spawn] 确实加载 prefab 并创建 `AIActor`，然后禁用除 sprite 外的大部分行为和动画播放。
- [ApplyEnemyVisibility][enemy-visibility] 已经显式恢复身体 sprite 的 `enabled` 和 `renderer.enabled`。**不能再把“缺少恢复 renderer 开关”当作所有浮空枪的完整原因。**
- [ConfigureEnemyHitCollider][enemy-collider] 恢复 `SpeculativeRigidbody`，后续每帧按 `hittable` 设置碰撞。
- 原版 [AIActor.OnCollision][native-enemy-contact] 中有实际接触伤害。组件的 Update 被禁用不等于已注册的碰撞回调、刚体或其原生副作用全部失效。
- [EnemyVisualRuntimeTests][enemy-visual-test] 明确测试了“可见位为 0、碰撞位为 1”的状态；现有设计有意将两者分开，不能不分情况地改成 `CollideWithOthers = visible`。

### 4.2 已确认缺口与待验证原因

| 路径 | 当前实现 | 后续处理 |
| --- | --- | --- |
| 身体动画帧 | [TickEnemyGhosts][enemy-tick] 从 clip frame 取 `spriteId`，仅赋给当前身体 sprite | 使用该 frame 的 **`spriteCollection + spriteId`**；检查空 clip/空 frame/越界。原版也是成对设置，见 [tk2dAnimator][native-animator] |
| 整个身体层级 | 只恢复 `actor.sprite`，没有验证其父级激活、实际 sprite 选择、材质/alpha、mesh | 加真实 body resolver 和结构审计；不能拿枪的 renderer 可见来充当本体已出现 |
| 部件关系 | 通用快照只含一个 visible 位、clip/frame 和翻转 | 身体、枪、手、阴影及专门分身按各自语义记录；避免躯干隐藏而无意保留枪 |
| prefab 初始化 | [原版 OnEnable][native-enemy-enable] 可隐藏整棵渲染树；客户端不跑完整唤醒流程 | 在不重启 AI/动画事件的前提下恢复必要显示状态；不调用会重新启用所有 animator 的通用 `ToggleRenderers(true)` |
| 活着但显示损坏 | 出生处理遇到同 ID 且 actor 非空就返回；缺失恢复主要处理 actor 缺失 | 支持“逻辑实体存在但 visual 不完整”的有界局部修复/定义重取 |
| 本地原生敌人与网络副本 | 客户端本地生成对象先隐藏/冻结，原生 Spawn 后续仍可能更改结构 | 现场区分来源；检查迟创建子物体及对象池再激活，不只检查带 `EtgmEnemy_` 名字的副本 |
| 专门阶段 | Spectre/Boss 另有阶段驱动，和普通快照不是一份原子状态 | 核对同一敌人的身体状态、部件状态和阶段版本，防止两个系统轮流覆盖 |

这里没有足够证据确定用户遇到的是“跨 collection 动画”“身体子节点未激活”“阶段交错”还是“本地残留对象”。这些应保留为待复现候选，而不是写成已经定位的唯一原因。

### 4.3 E1：先补能识别现场的诊断

用现有 debug 开关增加限频审计，不在每帧全场扫描：

```text
epoch/floor, enemyId, guid, origin, sampleSeq, phaseRevision
actorPresent, lastPacketAge, authoritativeVisible, authoritativeHittable
bodyPath, activeSelf/activeInHierarchy, sprite.enabled, renderer.enabled
collectionKey, spriteId, clipKey/frame, frameCollectionKey
material/shader, colorAlpha, meshVertexCount, rendererBounds
gun/hand/shadow visible mask
contactDamage: victimParticipantId, enemyId, damage, bodyReady
```

- `origin` 显式区分主机原生敌人、客户端本地生成对象、网络副本、死亡演出和独立武器掉落。
- 触发条件：主机声明可见但本地 body 不完整；身体缺失但枪可见；目标角色受到该对象接触伤害。
- 出错时保存最近数个样本和一组截图/TSV；普通摘要按周期汇总，异常同 GUID 限频。
- `Renderer.isVisible` 受本机相机影响，只用于本机屏幕诊断，不能用来同步“游戏语义上的隐身”。
- 先在普通持枪敌人、原生隐身/瞬移敌人、Boss 部件和用户复现 GUID 上采样；没有复现 GUID 时保留小型覆盖矩阵，不对所有敌人猜测性地改隐藏规则。

### 4.4 E2：实现完整且无副作用的视觉应用

第一步做不依赖新协议的修复：

1. 提取 `ApplyEnemyBodyFrame`，按原生 frame 的 collection/id 应用，清晰校验资源和索引，缓存 body/animator 解析结果。
2. 不用默认触发事件的 `SetFrame(frame)` 重新播放原生行为；客户端只应用视觉，不能再次发射弹幕、掉币或铺粘液。
3. 有效位姿与有效身体帧准备好后，再统一提交位置、显示和碰撞状态，避免半更新。
4. 异常不再空 `catch` 后长期留在损坏状态；记录失败原因，进入有界修复。

第二步按复现需要扩展敌人视觉描述符：

```text
EnemyVisualDefinition:
  enemyId, visualRevision, guid
  body binding, animation library identity
  stable collection keys, supported part bindings

EnemyVisualState:
  enemyId, sampleSeq, visualRevision
  body frame/collection, body local transform
  body/gun/hand/shadow visibility
  supported appearance state, phaseRevision
```

- 资源引用必须是可跨进程解析的稳定 key，不能发送 Unity instance ID。
- 同 GUID 不保证运行时外观始终相同；换装、变形或库切换时升级 `visualRevision`。普通快照引用已确认描述符。
- 同一实体只有一套最终视觉提交点。Spectre/Boss 专门逻辑提供部件状态，不能在最后又被普通身体刷新覆盖。
- 重建必须保留网络 ID、最新位姿、生命逻辑和终态；旧视觉卸载前关闭其接触回调/刚体，避免同时存在两个伤害实体。
- 修复次数、冷却和等待队列有上限；定义重发不能在每帧反复 Instantiate。

### 4.5 不可见伤害的临时保护

应区分两个状态：

```text
authoritativeVisible == false
    -> 原版状态，按明确的原生阶段/部件规则处理

authoritativeVisible == true && localBodyReady == false
    -> 网络/资源显示故障，不能当作合法隐身
```

对第二种状态：

- 优先保持上一份完整身体显示，或使用已验证的同敌人可见帧作为短暂回退，同时请求修复。
- 如果没有任何可用身体，局部暂停这个损坏副本对本地玩家的**接触伤害**，并记录降级；不要用全局无敌，不要把所有敌人的受弹命中刚体都禁用。
- 这个保护会影响异常期间的玩法，是显式故障处理，不能宣传为纯视觉且零行为变化；正常验收中触发次数必须为 0。
- 已死亡、已收到终态或不属于当前楼层的实体绝不因为视觉修复而复活。

### 4.6 墓碑也需顺带收口

[World][world] 现在会把容量淘汰的 ID 放入 Bloom filter，但时间超过 600 秒的墓碑仍直接移除。若增加视觉重取/重建，不能因此重新接纳迟到旧出生。

当前敌人在线格式是 `ushort` ID：每层用精确位图保存终态只需 65536 bit，即约 8 KiB，适合替代可能误判的 Bloom 终态记忆。若采用此方案，必须同时规定每层 ID 耗尽时的处理，不能让 `nextEnemyId` 转成 ushort 后静默复用。该项作为敌人生命周期加固独立验收。

## 5. 粘液：同步来源、存续和玩法范围

### 5.1 为什么现有环境同步没有解决它

原版 [GoopDoer][native-goop-doer] 会按移动/时间、动画事件、死亡、碰撞、落地等条件调用 Goop 管理器；也有 [SpawnGoopBehavior][native-spawn-goop]、[SpewGoopBehavior][native-spew-goop] 和弹丸 Goop 组件。

当前客户端：

1. 敌人 `AIActor`、行为树、`GoopDoer`、动画事件等被禁用。
2. 敌弹副本也禁用了多数原生附属 MonoBehaviour，见 [CreateRemoteProjectile][projectile-create]。
3. 没有把主机产生的 Goop 操作/有效区域作为网络状态发送。

因此客户端没有粘液，是这个副本架构下的自然缺口。重新启用整个敌人 AI 或所有 GoopDoer 不是修复：它会按本机时间、插值轨迹和死亡回调重新生成另一份地形，还可能重复产生其他副作用。

### 5.2 先确认用户所见粘液的原生定义

第一份诊断应包含：

- 敌人 GUID、来源组件/事件、GoopDefinition 稳定标识。
- 纹理、颜色、半径、位置来源、是否持续刷新、生成频率。
- `usesLifespan/lifespan/fadePeriod`、减速、毒、火、电、冰等开关。
- 是否通过 `GoopDoer` 生成，还是独立 attack/弹丸/死亡事件。

**不能先假定这种史莱姆粘液一定有毒，也不能先假定它只是装饰。**

另一个重要语义：[TimedAddGoopCircle 的 duration][native-timed-goop] 是圆环展开的生成时间，**不是粘液存在多久**。实际存续由 [GoopDefinition][native-goop-definition] 的 lifespan、刷新、燃烧和其他规则决定。

### 5.3 G1：主机产物事件通道

先支持复现史莱姆及其相关 Goop 类型，建立来源明确的事件：

```text
GoopDefinitionRef:
  stableAssetKey, contentFingerprint, sourceDescriptor

GoopStamp:
  epoch, floor, sourceId, stampSequence
  definitionKey
  operation = Circle | Ring | Line | Clear | Transform
  geometry, nativeSourceSequence, sampleSimTick
```

实现要求：

1. 捕获主机实际执行的生成结果，不依据客户端敌人当前位置估算一条粘液轨迹。
2. 选定一个观察层。若记录 `TimedAddGoopCircle` 高层事件，就不能再把它每帧生成的 `AddGoopRing` 当作独立重复出生；若记录实际低层圆/环，就只重放这些原语。
3. 推荐首批捕获实际圆/环等几何原语，便于保留主机离散展开形状；按源事件给异步协程保留来源，不能指望普通 prefix/postfix 的深度跨 `yield` 生效。
4. 同一效果可能经移动、死亡、弹丸或环境回调触发，但只有主机发布；客户端重放使用明确 guard，不能再次上传或再铺第二份。
5. 同帧记录批量编码；静止源不要无意义重复发送相同几何，但合法刷新寿命不能被当作重复丢掉。
6. 刚出生、死亡爆浆、源敌人删除和 Goop 存续分开。源敌人死亡不立即抹掉它此前留下的有效地形。
7. 资产首先从已知 prefab/组件解析并缓存；死亡后仍可解析，不依赖重新请求一个不存在的活敌人。
8. 不认识的定义明确告警和请求定义，不能静默用另一种毒/火效果替代。

G1 能证明“主机的史莱姆产物会在客户端出现”，但**仅有事件广播不满足可发布的弱网恢复**。过期事件重放会续命，丢 Clear 会残留，重连会漏历史，因此还要做 G2。

### 5.4 G2：有效地形基线与纠偏

推荐以主机当前有效 Goop 格状态作为最终依据，原语事件只做及时更新：

- 原生 `GOOP_GRID_SIZE = 0.25`。复用这个网格，不自创另一套危险范围。
- 按房间和小块组织状态，例如每块 `8×8` 个 Goop 格，即 `2×2` 世界单位；该尺寸是初始编码选择，需测包长和维护成本。
- 每格至少可表达：空/存在、定义 key、剩余寿命/冻结/导电时间、燃烧/冻结/导电标志，以及影响延续的必要原生状态。
- 每块带独立版本；不能拿“一包/一个全局最后序号”覆盖其他块。
- 入房、重连、检测到缺口时发送完整有效块基线；包括空块终态，否则旧粘液无法清掉。
- 收到较新块状态后，旧原语不能再覆盖它。基线分片重组完整后才发布，基线期间较新的事件缓冲或按版本合并。
- 校正是**设置现有状态**，不是再调用一次 `TimedAddGoopCircle`。否则每次重发都会从头展开并刷新生命周期。
- 建一个窄的原生适配层：优先复用原生 Add/Remove、mesh dirty 和房间注册逻辑，必要的私有成员访问集中管理。只修改确实变化的格，不反复删除/重建整片 Goop。
- 同定义未变化时保留原生 actor containment/毒计量等连续状态，避免一次快照变成“重新进入粘液”。

建议先做一个小型引擎内验证：创建 1 个原生 Goop 管理器，设置/更新/移除一块权威格状态，核对渲染、`IsPositionInGoop()`、玩家效果和寿命。此验证不过，不扩大到全图。

### 5.5 玩法权威边界

| 内容 | 执行端 | 防止的问题 |
| --- | --- | --- |
| 敌人/世界来源 Goop 的生成、刷新、清除和变性 | 主机 | 四端各算一份不同地形 |
| Goop 对敌人的伤害与状态效果 | 主机原生世界 | 三个客户端重复报环境伤害，叠加成多倍伤害 |
| Goop 对本地真实玩家的减速、毒计量、火/电伤害 | 本地原生 PlayerController，基于同步到的有效区域；实际生命变化沿用 vitals | 主机再给同一玩家结算一次伤害 |
| 远端玩家显示代理、客户端敌人显示副本 | 不执行第二份玩法效果 | 代理扣血、假减速、本地 charm/召唤等副作用 |
| 飞溅粒子、纹理扰动 | 本地视觉 | 为无玩法意义的粒子付出高频网络成本 |

原版 [GameActor.HandleGoopChecks][native-goop-checks] 和 [ProcessGameActor][native-goop-effects] 可继续作为玩家效果入口；不另造一套扣血时钟。

特别注意：

- 玩家武器、翻桌/道具、桶等可能改变同一片地形。如果允许这些类型参与，本地“点燃/导电/冻结”要成为来源可校验、可去重的主机操作，不能只在开枪者本机生效。
- 现有环境重放会本地铺水。对已接管的网络 Goop 来源，要抑制这部分重复铺设，但保留桶的碎片/音效。不能同时使用“本地破桶铺水”和“主机 Goop 重放”各生一份。
- 客户端对权威格的自主变性和原生扩散需受适配层约束，最终以主机格状态为准；不要简单禁用整个 GoopManager，把渲染和本地玩家效果一并关掉。
- `#GOOP` 不在现有玩家命中来源白名单里。不要用“把所有 Goop 伤害都改写成 primaryplayer”来补链路。
- 对尚未支持的 Goop 类型/交互列明范围；若复现史莱姆定义本身支持某项玩法效果，该项不能作为“后续再说”的理由被静默删除。

### 5.6 时间、清理与容量

- Goop 的模拟寿命使用模拟时间，重试/过期保护使用单调墙钟，暂停和慢动作分别测试。
- 消息需要源端模拟 tick/剩余状态以及本地真正接收时刻。两台机器的 `Time.unscaledTime` 不能直接相减；增加最小的楼层时钟映射/时钟不确定性记录。
- 未收到完整基线前，不凭一份很旧的事件从头生成危险地形；恢复按当前仍有效区域执行。
- 出生事件、块更新、删除终态分别去重；楼层切换、退出、重新开局、检查点恢复清理对应缓存。
- 正常场景和双倍峰值下必须容纳所有有效危险格。不能为了内存上限随机丢一半毒池并称为视觉优化。
- 一次旧房间补同步分帧执行，限制每帧生成/更新格数和耗时；源定义预热、资源缓存和批量 mesh 更新优先于提高网络频率。

## 6. 协议、性能和共用约束

### 6.1 新消息接入检查表

本方案新增金币/敌人视觉/Goop 消息时，以下入口必须一起更新：

1. [IsCompletePacket][packet-validator]：精确长度、版本、计数、有限数值、资源索引、非法 flags。
2. [IsWorldPayload / IsRunPayload][world-types]：金币地面状态、敌人、Goop 是楼层级；已提交金币收入及确认是本局级。
3. [HandleClientWorldPacket][world-dispatch] 和客户端世界分发：限制消息方向，身份取已分配连接。
4. 原始接收队列、延后业务队列的准入、去重与应用前 `epoch/floor/connectionGeneration` 复核。
5. 清理/断线/恢复入口：不能遗漏未应用队列、资产等待、视觉对象和 ACK 重发。
6. 性能分类：新增处理耗时必须计入接收后实际业务路径，不能只量收包解析。
7. 测试编码器、测试 DLL 编译列表、场景枚举、runner 汇总和产物 manifest。

有线格式变化就升级协议并四端重建会话。建议货币、敌人视觉扩展和 Goop 各形成独立候选版本；具体 revision 在实施时分配，不让不同格式共用 16，也不让“相同 0.8.4 文本”替代协议校验。

### 6.2 保留 v2 的约束，但不照搬过时结论

- 本轮不改成锁步/回滚，不新建后台网络线程，不降低现有玩家/敌人/敌弹目标频率来掩盖问题。
- 新金币每帧动画、敌人身体应用和 Goop mesh 更新在主线程；纯数据编码可以分离，Unity 对象操作不能移到任意线程。
- 可靠收益/删除不能像位置快照那样合并丢弃；同一实体较新的自包含位置/块状态可以替代旧状态。
- 实时 UDP payload 以约 1200B 为目标，**包含 12B 世界信封**。当前敌人 74 条的计算是 `8 + 74×16 = 1192B`，加信封实际 1204B，后续重算不能继续漏算。
- 不在接收钩子中同步扫描全场 prefab、实例化大量金币、重建整个房间粘液或连续写整份恢复日志。
- 不能把更长插值、延长存活、放大拾取半径、无限重发作为主修复。
- 当前活敌历史使用本地应用时刻加入样本，见 [快照应用][enemy-snapshot]；“已有三个样本”不等于 v2 的源端采样时序已经实现。

## 7. 建议实施顺序

下表的 B0/H1/H2 是交付批次，不是缺陷严重性；第 10 节的 P1/P2 才是审查优先级。每批先保留失败证据，再实施和验证，不以最后拼凑各次最佳结果代替整轮验收。

| 批次 | 交付内容 | 完成条件 |
| --- | --- | --- |
| B0：基线和失败证据 | 四端哈希、源码 manifest、已有失败清单；C/E/G 真实来源夹具；F1–F8 的最小失败用例或条件性风险证据 | 明确已复现、仅源码确认及待故障注入的区别；保存旧结果；不以调用内部授予函数代替玩法 |
| H1：高风险路径和统计 | F1 死亡 owner 子弹初始化及失败清理；同模块处理 F6 模板键；F4 隔离非法货币 escrow；F8 物理收包计数修正 | 迟到子弹不访问失效 owner，不留下未登记对象；一次金币观察失败不阻断后续合法持久化；每次 Socket 收包只计一次 |
| H2：时序和连接隔离 | F2 样本时间语义与 F3 玩家位姿序号一起收口；为 F7 构造有效窗口内的连接替换测试并补代次校验 | 同帧最新状态能进入渲染，旧位姿不回滚；旧连接排队事件不能写入新连接账本；涉及有线变化时升级协议 |
| C：货币闭环 | 原生漏接入口、网络金币状态、全队收益账本、吸取表现、消费隔离和恢复 | 一次正常击杀掉 10，四端精确各 `+10`；重复/重连/消费均不改错 |
| E：敌人本体和终态 | 先做 collection/frame 和错误恢复，再按现场补部件描述符/阶段一致性；落实 F5 精确终态记忆与 ID 耗尽规则 | 主机可见的活敌在队友屏内有真实 body；无正常流程中的显示故障降级/不可见接触伤害；旧敌人不复活、新敌人不被误屏蔽 |
| G1：Goop 生成 | 复现史莱姆定义与真实生成原语复制，客户端原生显示和效果入口 | 出生、移动拖迹、死亡铺地、源死亡后存续均有跨端证据 |
| G2：Goop 恢复 | 有效格基线、过期/删除、变性归属、重连与切层 | 弱网后几何和玩法范围收敛；没有重放续命/重复伤害 |
| R：整体验收 | 三项联动、F1–F8 回归、旧回归、性能残留和分发一致性 | 同一冻结构建完整通过；重测受 F8 影响的统计基线；四端插件和分发包一致；未测/失败不能算通过 |

E 的诊断和异常接触保护可以提前小范围落地，因为不可见伤害直接影响可玩性；不要因此把未定位的敌人问题简单处理成永久无碰撞。F4 的前置修复只负责隔离失败和恢复合法状态，不宣称已经交付完整的团队货币系统；F5 随 E 验收，F6 随 F1 验收，避免同一路径重复改造。

### 7.1 文件落点

沿用当前 partial 插件结构，不另造网络框架。建议新增文件：

| 拟新增位置 | 职责 |
| --- | --- |
| `G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerCurrency.cs` | 金币实体、团队收益、水位、领取状态及视觉调度 |
| `G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEnemyVisuals.cs` | body/部件解析、无副作用帧应用、局部重建和诊断 |
| `G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoop.cs` | Goop 来源、消息、块状态、原生适配层和清理 |
| `G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerCurrencyScenario.cs` | 真击杀、自动吸取、全队精确收益和消费隔离 |
| `G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerEnemyVisualScenario.cs` | 身体/武器/阶段及接触伤害回归 |
| `G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerGoopScenario.cs` | 真实产物、格状态、危险范围、恢复与过期 |

现有文件的必要修改范围：

- [WorldLoot][world-loot]：补原生奖励源上下文，将普通金币从私有装备复制规则分流。
- [Pickups][pickups] / [PickupState][pickup-state]：保持非金币规则；清晰处理旧路径，避免两个钩子同时领取。
- [Mod][mod-version] / [World][world] / [Identity][identity]：更新消息校验、分发、预算分类、tick、协议和生命周期。
- [RecoveryJournal][recovery-journal] / [RecoveryState][recovery-state] / [HostCheckpointState][host-checkpoint] / [HostContinuation][host-continuation]：钱与收益水位同代次保存/恢复。
- [Reconnect][client-persist] / [Pickups][pickup-drop-send]：F4 的事务准入、失败回滚和持久化隔离，保留装备 escrow 的严格校验。
- [SampleHistory][sample-add] / [Session][player-position-apply] / [Mod][enemy-history-add]：F2/F3 的序号、源采样时序、同帧合并和渲染历史。
- [Blanks][blank-pending] / [Session][connection-discard]：F7 的连接代次、待执行队列清理和应用前复核；不重写 Blank 效果。
- [World][enemy-tombstone-expiry] / [TombstoneFilter][tombstone-filter]：F5 的精确终态查询及楼层/ID 生命周期。
- [Spectres][spectres] / [Bosses][bosses]：仅在新视觉提交点需要时接入部件状态，不重写原生阶段逻辑。
- [Projectiles][projectile-create]：F1/F6 的 owner 独立初始化、失败清理及完整模板键；后续接入 Goop 产物重放去重和源归属，不改变已有伤害模型。
- [Environment][environment]：已有原生重放与新 Goop 状态的产物去重。
- [Mod 收包泵][receive-pump] / [Profiler][receive-counter] / [测试 runner][runner]：F8 统计口径、新指标、故障注入、场景路由和结果判定。

## 8. 验收方案

### 8.1 货币矩阵

| 编号 | 场景 | 必须满足 |
| --- | --- | --- |
| C-T1 | 原生普通敌人实际被击杀，设置可掉币、无额外概率/倍率、最终总面值为 10 | 观察到 `HandleLootPinata` 来源；实际金币总面值 10；四端最终各 `+10` |
| C-T2 | 分别由 A/B/C/D 单独领取，其他三人不去碰地面金币 | 每轮四个钱包同额增加；实际领取只提交一次 |
| C-T3 | 金币出生点与领取者相距大于 3，清房后正常吸取 | 金币可见连续移动；不要求玩家 Warp 到出生点；无旧位置拒绝或周期拉回 |
| C-T4 | 四人同时接近同一金币；请求/提交/ACK 重发 100 次 | 一份世界收益、每人恰好一次、视觉不重复 |
| C-T5 | 一人花钱后旧收益包到达；新旧授予乱序 | 旧包不补回消费；新收入只补差额 |
| C-T6 | 玩家倒地、换层、断线重连、进程重启 | 钱包和收益水位一致；已成立收益不丢不重；新身份不继承旧身份 |
| C-T7 | 主机从旧检查点恢复，随后收到回滚前的授予/日志 | 明确按检查点回滚，不把未来收入重新灌入 |
| C-T8 | 局外货币、手动限时币、Bank Bag、道具/售卖来源 | 分类正确；原版倍率只算一次；到期不当领取；来源规则有断言 |
| C-T9 | 元货币 0/正数前厅进入地牢、返回前厅、暂停/地图/结算 | 钱包数字、图标、尺寸和显示时机正确，不破坏父 HUD 隐藏 |
| C-T10 | 临时磁盘写失败、领取后 ACK 丢失 | 内存不重发钱；恢复确认不冒充成功；恢复后能收敛 |

C-T1 必须走原生击杀奖励；可以固定掉落参数保证可重复，但不允许用 `SpawnCurrency()` 或直接加钱包替代被测路径。旧 `environment` 测试保留为其原本的路径覆盖，并更正注释。

### 8.2 敌人本体矩阵

| 编号 | 场景 | 必须满足 |
| --- | --- | --- |
| E-T1 | 普通持枪敌人首次入房/唤醒 | 本体、枪、位置和碰撞共同就绪；AI 和动画事件仍禁用 |
| E-T2 | 身体动画跨 spriteCollection；空/无效 clip 注入 | 正常帧正确显示；错误可诊断、可修复，不长期只有枪 |
| E-T3 | Spectre/其他原生隐身、钻地、瞬移 | 尊重原生隐藏阶段；没有因为修复强行显形或永远禁碰撞 |
| E-T4 | 身体子节点失活、材质 alpha 异常、显示部件缺失 | 限频记录现场，局部恢复；不能只检查 renderer.enabled |
| E-T5 | 主机不在该房间，只有客户端进入；反复进出视野 | 本体保持可见，不以主机相机可见性决定远端显示 |
| E-T6 | 出生/位姿/阶段乱序，丢定义，再重取 | 不半更新；不重复生成枪/身体/碰撞实体 |
| E-T7 | 先删除后旧出生，超过原 600 秒，ID 边界 | 不复活、不误屏蔽新合法 ID；终态查询精确 |
| E-T8 | 站立接触、擦边、翻滚、黑化/特殊接触状态 | 逐受害者精确生命/护甲账；正常可见敌人仍能合法伤人 |
| E-T9 | 客户端本地原生敌人迟生成武器/对象池再激活 | 本地非权威对象不能残留可见枪或造成伤害 |

每次截图同时记录 body、gun 的屏内 bounds 和像素区域。**整个对象存在、枪可见、renderer.enabled 或测试截图非空，都不是“敌人身体已显示”的充分证据。**

### 8.3 Goop 矩阵

| 编号 | 场景 | 必须满足 |
| --- | --- | --- |
| G-T1 | 复现史莱姆原生移动拖迹、动画/死亡触发 | 四端解析同一定义；实际生成位置、范围和来源一致 |
| G-T2 | 停止生成后等待过期；重发旧事件 | 到期消失；旧事件不续命、不重新展开 |
| G-T3 | 跨房间、源敌人已死、客户端稍后进入 | 仍有效的历史区域能补齐，已过期的区域不补 |
| G-T4 | 重复/乱序、少一片基线、丢 Clear | 不发布残片；按块版本收敛；清空终态不被旧出生覆盖 |
| G-T5 | 玩家站在区域内/外/边界，飞行、翻滚和免疫装备 | 原生减速/毒/火/电及免疫正确；可见范围和玩法范围对应 |
| G-T6 | Goop 对一个敌人的持续伤害；四人都在房内 | 只有主机执行一次环境伤害，不变四倍 |
| G-T7 | 已支持的火/冰/电武器和水桶重放 | 变化由主机裁决，无本地第二份地形或重复伤害 |
| G-T8 | 0.5/2 秒断流、恢复、换层、检查点续局 | 有效基线恢复；无旧层残留/旧事件倒灌 |
| G-T9 | 暂停/慢动作/恢复 | 展开时间与地形寿命不混淆，不依靠墙钟误删/续命 |

验收分两层：原生网格/标志/玩家效果的结构断言，以及四端画面确认。纹理随机细节不必逐像素相同；在测试对齐的模拟状态上，危险格和边界判定必须一致，实时延迟误差需单独报告。

### 8.4 性能与发布

新增至少这些计数/分布：

```text
currencyObservedBySource / sourceMisses / collectRejectReason
currencyGrantDuplicates / cumulativeEarned / appliedEarned
currencyPendingAck / persistDelay / attractionCorrections

enemyBodyMissing / bodyFrameInvalid / visualRepairCount
enemyHiddenContactDamage / visualFallbackCount

goopStamps / activeCells / dirtyChunks / baselineBytes
goopReplayDuplicates / expiredReplayRejects / unknownDefinitions
goopApplyMs / goopQueueAge / geometryMismatch

projectileOwnerMissing / orphanProjectileObjects / templateLookupMisses
playerStateStaleRejects / sampleSameTickReplacements / sampleNewestGap
recoveryInvalidEscrow / pendingDropRollbacks / persistenceErrors
enemyTombstoneExactRejects / staleBlankGenerationRejects
socketRxPackets / socketRxBytes / deferredApplied / businessApplied
```

上述新增名称是拟议诊断项，不表示当前已有全部计数器。物理收包、原始队列出队和业务应用必须分别定义口径，不能继续相加后统称网络流量。

执行顺序：

1. 纯逻辑：收益去重/乱序/代次、身份变化、块版本、终态、编码边界和截断包；将 F2/F5/F6 的临时验证固化为回归，并覆盖第 10.10 节能脱离引擎验证的部分。
2. 单进程引擎：真实 prefab、body 帧/collection、原生 Goop 适配、金币运动和 HUD；F1 缺失 owner/半创建对象、F4 事务与日志的真实调用链。
3. 四进程专项：上面的 C/E/G 矩阵和 F-T1–F-T8；失败时保留 TSV、截图、数据包身份和哈希。F7 必须在合法重放有效期内进行连接替换故障注入。
4. 现有回归：`environment / pickups / vitals / spectre / boss / shots / meshes / lifecycle / reconnect / host-resume / exploration / pause-exit`。
5. 网络档：直连；单程 `80±20ms + 3%` 丢包并含重复/乱序；单程 `150±50ms + 10%` 丢包；0.5/2 秒断流。
6. 性能：先修 F8 并重建受影响的流量/负载基线，再测 20 分钟真实打关卡、实际峰值 B 和 2B；过载测缓存有界、错误可见和恢复。Goop 与金币负载也纳入 B，而非只看敌人数。
7. 最后真实四机、公网验证；同机四开不替代网络实测。

正常档沿用 v2 的接收路径 p95/p99、整体帧及同步质量门槛。新增业务的排队和耗时必须纳入，不能靠移动统计边界让数字变好。严重卡顿、误入账、不可见伤害、漏危险区域任何一个存在都不能判本轮通过。

现有可用入口：

```powershell
# 下列为后续实施完成后的命令，本轮没有执行。
& 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build_and_run.ps1' -BuildOnly
# 确认所有游戏和测试实例已关闭后部署；该脚本的 DeployOnly 目前也会先编译。
& 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build_and_run.ps1' -DeployOnly
# ⚠️ 2026-09-21 追注：该 runner 已废弃（只打印横幅 + exit 2），改用 build\compile-fixture-check.ps1（离线）
# 与 tests\run_four_player.ps1（真实四端）；判定见 multiplayer_mod/tests/runtime-smoke-status.md
# & 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\run_runtime_smoke.ps1'   # 历史命令
& 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\run_four_player.ps1' -Scenario environment
```

新增的 currency/enemy-visual/goop 场景目前还不存在，必须先更新 [runner 的 ValidateSet、编译列表与分发][runner]，不能提前把拟议命令写成已经能运行。构建和测试时遵守现有运行中不覆盖插件、正式存档隔离、测试产物归档约束。

发布时分别报告：

- 产品实现完成了哪些批次。
- 哪个精确 DLL 哈希通过了哪些测试，哪些仍失败。
- 是否完成同一冻结构建的整轮与负载比例检查。
- build、部署、分发包和四台机器是否一致。
- 真实四机/公网是否已测。

## 9. 最小的下一步

**下一批不应只修“客户端没有金币”，也不应直接大改所有系统。先交付 B0 的可复核失败证据和 H1 的小范围修复。**

1. 固定当前产品源码、DLL、协议和测试产物关联，保留第 2.3 节的既有失败，不能覆盖成“全部已修复”。
2. 固化 F2/F5/F6 已有纯逻辑反例；为 F1/F4/F8 补真实入口的最小测试，先确认失败，再分别修复、回归。F1 与 F6 同模块处理，F4 不等待完整 C 批才隔离错误状态。
3. 同时补“真实普通敌人击杀掉币”的失败用例和 `HandleLootPinata → SpawnDebris` 来源观察，继续采集浮空武器的敌人 GUID/身体状态及史莱姆 Goop 定义。
4. 按第 7 节推进 H2、C、E、G1、G2；F7 不能只用超过 8 秒的普通超时测试宣称复现，F5 不能仅凭过滤器压力结果宣称定位了浮空武器。

货币交付仍须完成全队收益、水位恢复和正常吸取，不能以“客户端终于出现一枚币”结束。每批交付同步更新实现状态和证据；未达到整体验收时明确剩余失败。

## 10. 补充审查发现 F1–F8

### 10.1 严重性、证据和状态

这里的 P1 表示优先修复的战斗/持久化/常见状态路径缺陷，P2 表示应纳入本轮的可靠性或验收缺陷。**所有条目当前均待修复或加固；没有一项已完成本方案要求的四端验收。**

| 编号 | 优先级 | 问题 | 当前证据 | 批次 |
| --- | --- | --- | --- | --- |
| F1 | P1 | 死亡 owner 的子弹回退仍解引用 owner | 源码失败路径确认，未实机复现 | H1 |
| F4 | P1 | 客户端普通币进入装备 escrow 后阻断恢复保存 | 源码数据与校验链确认，未实机复现 | H1，C 完成新语义 |
| F2 | P1 | 同帧较新位姿被渲染历史拒绝 | 实际纯 C# 源文件验证，未作四端动态测试 | H2 |
| F3 | P2 | 玩家位姿缺少状态序号，不能拒绝同层旧包 | 源码协议/应用路径确认，乱序注入待做 | H2 |
| F5 | P2 | 墓碑超时遗忘，Bloom 又可能误屏蔽新敌人 | 超时路径源码确认；实际过滤器纯逻辑测试出现 7 个误判 | E |
| F6 | P2 | 子弹模板折叠键把不同元组当成同一身份 | 确定性算术反例；反例对应资源组合未实机验证 | H1 |
| F7 | P2 | Blank 延后队列缺少连接代次隔离 | 结构缺口确认，运行风险依赖有效窗口内的连接替换 | H2 |
| F8 | P2 | 延后处理的数据报再次计入网络收包 | 两处计数调用及累加器源码确认；影响统计，不证明重复发送 | H1，R 重测 |

证据分类必须保持：源码确认并不等于现场触发；纯逻辑反例证明该规则有缺陷，不证明当前用户遇到的现象由它引起。临时执行结果尚未固化为自动测试，也没有产品构建/Unity/四机运行结果。

### 10.2 F1：死亡 owner 子弹回退仍访问失效 owner

**源码证据：** [CreateRemoteProjectile][projectile-create] 会在 `enemyStates` 中不存在 owner 或 `owner.actor == null` 时尝试缓存 prefab。缓存命中后已经执行 `SpawnManager.SpawnProjectile`，但随后 [Owner/Shooter 初始化][projectile-owner-init] 仍无条件访问 `owner.actor` 和 `owner.actor.specRigidbody`。这两句发生在副本写入 `remoteProjectiles` 之前。

**失败条件与影响：** 敌人死亡/移除后，其迟到弹丸需要通过缓存重建；或者 EnemyState 还在而 Unity actor 已销毁。回退虽然找到了模板，仍可能抛出空引用/失效对象异常；已创建对象可能未登记，造成漏弹或残留对象。不能把“模板能找到”当作死亡 owner 场景已经完成。

**修复方向：**

1. 把模板解析、来源身份、运行期 Owner/Shooter 依赖分开；没有活 actor 时使用经过原版行为核对的 owner 独立初始化策略。
2. 主机来源 ID、伤害、碰撞 flags 和网络删除仍然有效，不能改成纯图片、无害子弹或重新启用客户端 AI。
3. 对初始化失败、组件缺失或 `Start()` 异常统一清理半创建对象；复用项目的销毁/回池约束，避免对象存在但字典、回调或删除逻辑不认识它。
4. 缓存缺失时走有界等待/定义恢复，不无限实例化，也不擅自换成另一种子弹；与 F6 一起修正缓存身份。

**验收：** 先生成并缓存真实模板，再删除 owner，注入合法迟到子弹。断言无异常、同 ID 只有一个登记副本、表现与合法碰撞仍在、终态后对象消失；缓存缺失和初始化失败也必须无未登记残留。当前尚未执行这个引擎测试。

### 10.3 F2：同帧多个有效样本只留下较早位置

**源码证据：** [PositionSampleHistory.Add][sample-add] 对 `sampleTime <= newestTime` 直接返回；[玩家位姿应用][player-position-apply] 和 [敌人历史入队][enemy-history-add] 都传 `Time.unscaledTime`。同一 Unity 帧内该时间相同，多个按序到达的新位姿会争用同一时间戳。[渲染路径][history-render] 在历史至少两份时优先取历史，不再直接使用较新的 `netPos/net`。

**已执行的纯逻辑反例：** 用当前 `EtgMultiplayerSampleHistory.cs` 编译到内存，依次调用：

```text
Add(x=0, y=0, t=1.00)
Add(x=1, y=0, t=1.05)
Add(x=2, y=0, t=1.05)
TrySample(now=1.05)

实际结果：Count=2，positionX=1
较新输入：positionX=2
```

这是“最新网络状态已更新，渲染历史却仍保留上一状态”的确定性规则缺陷，可能加剧收包积压后同帧集中应用时的滞后和抖动；当前没有量化四人实机发生率。

**修复方向：** 与 F3 一起明确源端样本序号、采样 tick/时间及本地渲染时间映射。不同源采样时刻的包即使同帧应用，也不能丢失源时间间隔；同一源 tick 的较新修订可替换该 tick 样本，但必须先确认序号更新。不得仅把 `<=` 改成 `<`、无条件接纳旧样本或人为给每包时间加 epsilon，否则会制造零间隔或异常速度。

**验收：** 同一帧应用多个新序号后，渲染最新端点正确；旧序号和重复包不回滚；停顿后批量应用、暂停/慢动作和时钟映射重置无速度尖峰。纯逻辑反例应固化到测试，不能只保留这份文字结果。

### 10.4 F3：玩家位姿没有独立状态序号

**源码证据：** [ApplyRemotePlayerPacket][player-position-apply] 校验浮点后直接更新位置、速度、帧和历史，没有像敌人快照那样比较每实体状态序号。现有楼层字段不能解决**同一楼层内**的 UDP 乱序。

**失败条件与影响：** 同一个玩家的较新位置先到、较旧位置后到时，旧位置仍覆盖 `netPos`；收到得更晚不代表采样得更晚。F2 是“新包被历史丢掉”，F3 是“旧包被网络状态接受”，不能用同一个时间比较笼统代替二者。

**修复方向：** 给玩家状态增加单调样本序号，规范回绕比较和重置范围，来源绑定已分配参与者/连接，先拒绝旧包再改位姿。主机转发保留有效源序号与采样时序；心跳、名单和身份消息不能意外重置位姿水位。换层、重连、槽位复用需要与会话/楼层/连接代次一致清理。线上格式变化升级协议，四端同步。

**验收：** 注入 `seq=101` 后再到 `100/101`，位置、动画和历史都不回滚；再到 `102` 正常前进。覆盖回绕边界、换层和同槽位新身份，不以扩大插值延迟掩盖旧包覆盖。

### 10.5 F4：非法货币 escrow 会影响后续持久化操作

这项不只是第 3.2 节的“金币请求发不出去”，还会把失败状态留在共享持久化路径中。

**源码调用链：**

1. [ObserveCurrencyNow][currency-observe] 在客户端把普通币 `kind=4`、bit0 未设置的状态放进 `pendingDrops`，隐藏本地对象，然后调用 [SendPendingDrop][pickup-drop-send]。
2. `SendPendingDrop` 在发送前先调用 `PersistClientRecovery()`；[CaptureClientJournal][journal-capture] 会收集整个 `pendingDrops`。
3. [ValidateClientJournal][journal-escrow-validation] 只接受 `kind <= 3 && (flags & 1) != 0` 的装备 escrow，这枚普通币不满足。
4. [PersistClientRecovery][client-persist] 捕获校验异常并返回 false；这一路没有移除刚加入的无效 pending，也没有收到主机拒绝的机会，后续保存会继续碰到它。
5. [装备操作前置保存][pickup-persist-guard] 和 [拾取结果 ACK][pickup-persist-ack] 也依赖同一个持久化函数，因而可能被一枚不合法的金币 pending 连带影响。

**触发边界：** 需要客户端确实进入该生成分支，且恢复运行时启用并满足保存前置条件。未启用恢复时该校验不会阻止发送，但 [主机 Drop 校验][pickup-drop] 仍不接受这种普通世界币请求。这里确认的是持久化/相关操作失败路径，**不是所有客户端玩法必然卡死**。

**修复方向：**

- 普通金币按 C 批进入独立网络实体/收入账本，不挤进“玩家已持有装备”的 escrow 类型。
- 在隐藏对象、登记全局 pending 和发送前建立合法事务状态；准入/保存失败有明确回滚或可恢复待处理状态，不把非法条目一直留给后续整个日志编码。
- H1 先阻断这条污染路径并恢复合法操作；C 批再完成所有支持来源的币收益。不能以临时隔离替代全队收益需求。
- 保持合法装备的严格校验和原子保存，不简单放宽所有 `kind/flags` 限制；恢复格式升级、历史非法状态的处理需有显式策略。

**验收：** 启用恢复日志，让客户端真实金币来源进入观察链路，随后执行合法装备共享、拾取提交/ACK 和保存/重连；无非法 escrow 遗留、不丢装备、不重复加钱，合法保存能继续。再注入真实写盘失败，验证未将“内存已应用”伪装为“已持久化”。当前尚未执行该场景。

### 10.6 F5：敌人墓碑同时存在遗忘和误判风险

**源码证据：** [MaintainEnemyCaches][enemy-tombstone-expiry] 超过 600 秒直接删除墓碑，只有容量淘汰才把 ID 写进 Bloom；[IsEnemyTombstoned][world] 又把 Bloom 的 `MightContain` 当作已死亡的权威结论。

两种失败要分别验证：时间清理后可能重新接纳迟到的旧出生；过滤器误判则可能拒绝从未死亡的新 ID。后者不一定表现为浮空武器，也可能使整个敌人副本缺失。

**已执行的过滤器压力反例：** 将当前 [TombstoneBloomFilter][tombstone-filter] 编译到内存：

```text
filter = TombstoneBloomFilter.ForTombstones(8192)
插入：0..8191
查询未插入 ID：16384..65535，共 49152 个

MightContain 误报 true：7 个
18683, 27801, 45069, 46545, 58676, 58883, 61372
```

这只是过滤器的构造性压力验证，包含 ID 0 的输入不代表游戏可分配 ID 0；没有在四人游戏里累计这些击杀，也没有证明用户当前浮空武器由这些 ID 触发。

**修复方向：** 执行第 4.6 节的精确终态方案。当前有线 ID 为 `ushort`，每层完整终态位图约 8 KiB；楼层/会话切换清理，当前层终态不因 600 秒过去而遗忘。明确 ID 耗尽和禁止静默复用规则；若扩大 ID 空间，同步调整协议和有界精确存储。Bloom 可用于非权威预筛，但不能单独决定合法敌人永远不出生。

**验收：** 死亡后推进超过 600 秒再重放旧出生仍拒绝；容量压力下新合法 ID 全部不误拒；穷举当前有效 ID 空间、检查边界/清层/耗尽，不把“没有复活”作为唯一指标。

### 10.7 F6：模板哈希被当作唯一身份

**源码证据：** [TemplateCacheKey][template-cache-key] 将 `(owner, template, kind, module, variant)` 用多次 `×397 + 字段` 折叠成 `long`，`Dictionary<long, Projectile>` 直接将其视为相等身份，没有再比较原始字段。

**已验证的算术反例：**

| owner | template | kind | module | variant | 现有 key |
| --- | --- | --- | --- | --- | --- |
| 1 | 400 | 1 | 0 | 0 | 49869063690 |
| 2 | 3 | 1 | 0 | 0 | 49869063690 |

第一步就已有 `1×397+400 = 2×397+3 = 797`，后续字段相同，最终键必然相同。这个证明不依赖随机碰撞，**但尚未确认该反例对应的两个资源 ID/敌人组合会在实际关卡共同使用**。

**影响与修复：** 若合法运行组合发生相撞，缓存可能返回另一 owner/模板的 prefab，影响外观和刚体/行为初始化。使用包含全部字段的值类型键并实现完整相等比较，或采用现有运行时支持的等价元组方式；`GetHashCode` 仍可发生碰撞，但字典必须用字段相等性区分身份。保留现有容量边界和会话/楼层清理，与 F1 一起回归，不把哈希位数变大当作严格修复。

**验收：** 上述两组键在新容器中同时存在并各取回对应值；再用真实合法 prefab 测多敌人、多模板、多 module/variant、缓存淘汰和死亡 owner 重放。

### 10.8 F7：Blank 延后队列缺少连接代次复核

**源码证据：** [PendingBlankReplay][blank-pending] 保存 epoch、floor、slot、source，但不保存连接代次；[TickDeferredBlanks][blank-apply-check] 应用前只检查会话、楼层和过期。[DiscardConnectionWork][connection-discard] 清空连接账本，却没有按连接移除 Blank 排队项。[ExecuteHostBlank][blank-ledger-apply] 执行后再按 slot 找当前 peer 更新账本。

**条件性风险：** 如果同一会话/楼层内，旧请求仍在有效期时其连接被移除/替换，旧事件可能继续执行，并尝试更新同槽位新连接的 ledger。源 endpoint 不能取代稳定连接代次，槽位也不是连接身份。

**必须保留的时间边界：** [PeerTimeout][peer-timeout] 为 8 秒，[BlankReplayExpiry][blank-expiry] 为 2.5 秒。普通等待超时往往会让旧 Blank 先过期，**不能用一次常规 8 秒断线直接宣称已复现串账**。需要通过真实连接移除/替换入口，在该 2.5 秒有效窗口内故障注入并验证可达性；如果正常入口无法达到该时序，应如实记录为防御性隔离加固，而非已发生的现场 bug。

**修复方向：** 主机请求入队时绑定原连接身份和 generation，清理连接时同步清除其尚未执行项；执行原生效果和写 ledger 前再次核对同一连接。客户端中继则核对所属主机会话/连接代次，不能混用主机侧 requester 的语义。保留现有公平调度、限额、ACK/重试和 silent 行为。

**验收：** 暂缓合法请求的执行，在有效期内通过实际替换入口更换连接，再恢复队列。旧请求不产生效果、不写新 ledger、不向新参与者错发结果；新连接正常 Blank 仍恰好执行一次。另测正常超时/过期/换层路径，分别记录触发原因。

### 10.9 F8：延后数据报重复计入收包总量

**源码证据：** [Socket 收包][socket-receive-count] 已执行 `packetsIn++` 和 `PerfReceiveBytes(data.Length)`；数据报进入延后队列后，[下一帧出队][deferred-receive-count] 又执行同样计数。[PerfReceiveBytes][receive-counter] 同时增加 profile 包数与字节数。

**影响：** 若实际收到 N 个数据报，其中 D 个成功入队后再被处理，当前统计可能变成 `N+D`，字节数也多算这 D 个包。这里是本地统计重复，不是实际网络重发或吞吐翻倍的证据。受影响的是收包/带宽和依赖该口径的负载比较，不能因此无差别否定所有 CPU 帧耗时测量。

**修复方向：** 只在成功 Socket receive 时计物理包数/字节数；延后出队、业务应用、解析失败、过载丢弃分别记账。真实重复包再次到达 Socket 仍是一次真实接收，不能按业务去重结果倒扣网络字节。

**验收：** 启用 profiler，通过真实收包泵强制部分数据报越过软预算进入延后队列，再全部排空；对照发送/抓包或受控接收数量，验证物理接收精确为 N、字节数精确为实际接收总和，出队另计 D。覆盖无延后、跨帧延后、过载丢弃和真实重复包。重建受影响的 B/2B 流量基线，并保留旧产物与口径说明。

### 10.10 补充回归与关闭条件

以下测试名称是待落实的验收编号，不表示现有 runner 已支持。F2/F5/F6 的临时验证只证明旧逻辑的反例成立，仍需固化测试并对修复后代码运行。

| 编号 | 关联 | 最小验证与关键断言 | 当前状态 |
| --- | --- | --- | --- |
| F-T1 | F1 | 缓存真实模板后删除 owner；迟到弹丸无异常、无半创建残留，碰撞/删除仍正确 | 待引擎及联机验证 |
| F-T2 | F2 | 同帧多新样本、同 tick 较新修订、旧包；最新端点不丢，速度有界 | 旧源码反例已执行，待固化/修复后验证 |
| F-T3 | F3 | 位姿 `101→100→101→102`、回绕、换层和槽位复用；所有状态字段拒绝旧序号 | 待协议及故障注入 |
| F-T4 | F4 | 客户端币来源后继续合法装备事务、保存、ACK、重连及写盘失败 | 待真实调用链验证 |
| F-T5 | F5 | 超过 600 秒、容量压力、ID 穷举、清层和耗尽；无复活、无误拒 | 旧过滤器反例已执行，其余待验证 |
| F-T6 | F6 | 数学碰撞元组并存，再测实际多模板/淘汰/死亡 owner | 算术反例已验证，资源组合待验证 |
| F-T7 | F7 | 2.5 秒内通过真实入口更换连接；不执行旧请求、不写新 ledger；常规 8 秒超时另测 | 条件性风险，待可达性及故障注入 |
| F-T8 | F8 | N 次物理接收、D 次延后；物理计数为 N，延后为 D，业务口径独立 | 源码确认，待泵级受控测试 |

每项关闭时记录：修复文件/符号、协议或恢复格式变化、测试输入、精确断言、实际结果、源码与 DLL 哈希，以及仍未覆盖的真实四机边界。若反证某项在当前产品入口不可达，保留反证和防御性处理说明，不静默删除问题，也不伪造通过记录。

## 11. 新的实施目标提示词

以下提示词用于**下一轮实际开发**；本次只更新文档，不执行提示词中的构建、部署和测试任务。

```text
继续开发挺进地牢四人联机 Mod，请分批实现、验证并更新文档，不只给建议。
工作区：G:\SteamLibrary\steamapps\common\Enter the Gungeon
项目：G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod

先阅读并核对当前源码：
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\PROGRESS.md
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\PROJECT_STATUS.md
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\host-stutter-sync-plan-v2.md
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\currency-enemy-goop-implementation-plan-2026-09-12.md
以实际代码、原版调用链和可复现证据为准；方案尚未实施，F1–F8 的证据强度不同，不能当作全部已实机复现。

目标：
1. 普通金币由任意队友实际吸取后，全队四个独立钱包各增加同额收入；保留可见吸取动画、独立消费、恰好一次入账和恢复，不混入局外货币。
2. 定位并修复只有枪、身体不可见却能接触伤人的敌人副本；核对 GUID、spriteCollection/帧、部件、阶段、可见性和生命周期，不破坏原生隐身。
3. 同步史莱姆及支持来源的 Goop，包含几何、效果、持续时间、变性、源死亡后存续、重连和换层；主机只计算一次敌人环境伤害。
4. 按文档追踪并修复/加固 F1–F8：
   F1 死亡 owner 的迟到子弹仍访问失效对象；F2 同帧新样本被历史拒绝；
   F3 玩家位姿缺少乱序保护；F4 货币 escrow 污染恢复日志并影响后续合法操作；
   F5 墓碑超时遗忘及 Bloom 误判；F6 不同模板元组共用折叠键；
   F7 Blank 队列缺连接代次隔离；F8 延后数据报重复计入物理收包。
5. 继续审查相关调用链、权威归属、去重、队列清理和恢复；新发现按严重性、证据、影响及测试记入方案，不扩大为无关重构。

按方案 B0→H1→H2→C→E→G1→G2→R 推进，允许有依据地调整依赖并记录原因。每批先补失败用例，再实现，再运行对应回归。
固化已有 F2/F5/F6 纯逻辑反例；F7 必须验证 2.5 秒有效期内连接替换的可达性，不能把常规 8 秒超时或结构风险写成实机复现。
货币必须测试真实 AIActor 死亡奖励与正常吸取，不以 SpawnCurrency、直接加余额或 Warp 到币上代替；一次实际掉落并领取 10，四端精确各 +10。
覆盖重复、乱序、断流、重连、槽位复用、倒地、消费、跨层、检查点回滚和写盘失败；补齐 C/E/G 与 F-T1–F-T8 的精确断言。
沿用现有 partial/Harmony/UDP 架构，保持改动集中；不回滚用户改动，不启用客户端 AI，不永久关闭伤害，不靠降同步频率、扩大插值或无限重试掩盖问题。
有线格式和恢复格式变化必须版本化，同时更新校验、分类、分发、清理、测试编码器及 runner；钱和收益水位原子持久化。
先核对四端源码/构建/部署哈希。仅在隔离正式存档的测试环境测试，确认游戏已退出再部署，不擅自结束用户游戏进程。
修正 F8 后重建受影响的流量基线，用同一冻结构建做专项、旧回归、弱网、20 分钟和 B/2B 验收；同机四开不等于真实四机/公网通过。
保留并复测 outage-2s、gameplay-bad-150ms、gameplay-20min 及 LOAD-LADDER 遗留失败；不得将逐项最佳结果拼成整轮全绿。
每批更新 PROGRESS.md、PROJECT_STATUS.md 和实施方案，列出已完成、未完成、测试证据与下一步。最终报告改动、精确 DLL 哈希、通过/失败/未测项和剩余风险，不虚报完成。
```

---

## 源码与证据索引

以下链接行号对应本轮核查的当前工作区；本方案没有修改这些源文件。

[progress]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/PROGRESS.md:1>
[status]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/PROJECT_STATUS.md:1>
[stutter-plan]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/host-stutter-sync-plan-v2.md:1>
[manifest]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/manifests/round-manifest-20260912-053607.csv:1>
[dist]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/dist/EtG联机Mod_v0.8.4.zip>
[smoke]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/smoke-latest.log:718>
[round]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/b10-round-summary.txt:1>
[rerun]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/rerun-summary.txt:1>
[mod-version]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:40>
[identity]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerIdentity.cs:15>
[session]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSession.cs:29>
[foyer]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerFoyerGate.cs:80>
[floors]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerFloors.cs:110>
[exits]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerExits.cs:135>
[names]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerNames.cs>
[rooms]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerRooms.cs:498>
[targets]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerTargets.cs>
[enemy-views]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEnemyViews.cs:69>
[enemy-spawn]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:902>
[enemy-visibility]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:979>
[enemy-snapshot]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1236>
[enemy-tick]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1449>
[world]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorld.cs:57>
[world-types]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorld.cs:157>
[world-dispatch]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorld.cs:254>
[projectiles]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProjectiles.cs>
[projectile-create]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProjectiles.cs:437>
[vitals]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerVitals.cs:100>
[player-shots]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPlayerShots.cs>
[player-meshes]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPlayerMeshes.cs>
[combat]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerCombat.cs:160>
[enemy-damage]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerCombat.cs:201>
[enemy-collider]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerCombat.cs:255>
[bosses]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBosses.cs>
[boss-assembly]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBossAssembly.cs>
[rockets]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerRocketSync.cs>
[spectres]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSpectres.cs:217>
[environment]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEnvironment.cs>
[blanks]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBlanks.cs:48>
[world-loot]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorldLoot.cs>
[currency-hooks]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorldLoot.cs:109>
[personal-loot]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorldLoot.cs:218>
[pickups]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickups.cs>
[currency-observe]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickups.cs:178>
[pickup-track]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickups.cs:298>
[pickup-reach]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickups.cs:394>
[pickup-commit]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickups.cs:433>
[pickup-create]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickups.cs:490>
[pickup-finish]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickups.cs:590>
[pickup-drop]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickups.cs:669>
[pickup-tick]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickups.cs:724>
[pickup-state]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickupState.cs:48>
[sharing]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSharing.cs:57>
[lifecycle]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerLifecycle.cs>
[scoreboard]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerScoreboard.cs>
[restart]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerRestart.cs>
[recovery-journal]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerRecoveryJournal.cs:19>
[recovery-state]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerRecoveryState.cs:13>
[recovery-write]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerRecoveryState.cs:352>
[host-checkpoint]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerHostCheckpointState.cs>
[host-continuation]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerHostContinuation.cs:132>
[consumables-hud]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerConsumablesHud.cs:27>
[profiler]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProfiler.cs>
[history]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSampleHistory.cs>
[receive-pump]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1930>
[packet-validator]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:2128>
[currency-test]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerEnvironmentScenario.cs:740>
[enemy-visual-test]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/EnemyVisualRuntimeTests.cs:10>
[runner]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/run_four_player.ps1:1>
[native-rewards]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/AIActor.cs:2968>
[native-loot-coins]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/AIActor.cs:2652>
[native-spawn-currency]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/LootEngine.cs:64>
[native-currency-pickup]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/CurrencyPickup.cs:126>
[native-pickup-mover]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/PickupMover.cs:85>
[native-enemy-enable]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/AIActor.cs:2052>
[native-enemy-contact]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/AIActor.cs:1710>
[native-animator]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/tk2dSpriteAnimator.cs:1128>
[native-goop-doer]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/GoopDoer.cs:94>
[native-spawn-goop]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/SpawnGoopBehavior.cs:14>
[native-spew-goop]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/SpewGoopBehavior.cs:74>
[native-goop-definition]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/GoopDefinition.cs:35>
[native-goop-effects]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/DeadlyDeadlyGoopManager.cs:798>
[native-timed-goop]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/DeadlyDeadlyGoopManager.cs:2071>
[native-goop-checks]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/GameActor.cs:742>
[projectile-owner-init]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProjectiles.cs:465>
[template-cache-key]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProjectiles.cs:401>
[sample-add]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSampleHistory.cs:33>
[player-position-apply]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSession.cs:203>
[enemy-history-add]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1387>
[history-render]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1167>
[pickup-drop-send]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickups.cs:261>
[journal-capture]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerRecoveryJournal.cs:184>
[journal-escrow-validation]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerRecoveryJournal.cs:67>
[client-persist]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerReconnect.cs:144>
[pickup-persist-guard]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickups.cs:132>
[pickup-persist-ack]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickups.cs:603>
[enemy-tombstone-expiry]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorld.cs:105>
[tombstone-filter]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerTombstoneFilter.cs:38>
[blank-pending]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBlanks.cs:124>
[blank-apply-check]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBlanks.cs:602>
[blank-ledger-apply]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBlanks.cs:660>
[connection-discard]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSession.cs:310>
[peer-timeout]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSession.cs:12>
[blank-expiry]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBlanks.cs:68>
[socket-receive-count]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1985>
[deferred-receive-count]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1950>
[receive-counter]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProfiler.cs:390>

---

## 后续轮次接续：R2（2026-09-13）

本节只追加接续信息，不修改第 12 节已交付的 B0/H1/H2/C/E1/G1/G2-lite 事实与其历史反例/通过数。

- R2 在同一仓库内把会话身份、时间与可靠事务统一：36B v18 身份信封（WireSessionId + OriginBindingId + 显式 scope）、
  pose 源 tick 与完整 `ResetRemotePoseState`、按 (WireSession, incarnation, floor, stream) 的可靠事务命名空间。
  `src/EtgMultiplayerProtocol.cs`、`src/EtgMultiplayerReliableStream.cs`、`src/EtgMultiplayerRecoveryReadiness.cs` 为新增；
  `EtgMultiplayerTransactionLedger` 未删除，环境/装备路径仍在使用，R3 起按域迁移。
- 与本方案直接相关的产品修复：`EtgMultiplayerRecoveryJournal` 中保存的 `MsgPickupDrop` 数据报校验原先写死协议 17 的
  字节字面量（16/20/36），协议 18 下 C 端会拒绝写入恢复日志（"Invalid pending recovery drop"）；
  已改为按 `WorldEnvelopeSize` 推导。该缺陷由 host-resume/reconnect 实开暴露，属于第 12 节 C 恢复路径的延续。
- Blank（第 12 节 G/C 相关）的跨层命名空间问题已在 R2 修复：换层同时切换发送计数器、ledger、in-flight 与排队项；
  host 中继为单一广播流并按 floor 分命名空间；因果队头缺失序号有界恢复。
- C-T4 至 C-T10、Goop 完整 cell 基线、E2 等仍按原分派留给 R3/R4/R8/R10。

---

## 后续轮次接续：R3（2026-09-14）

本节只追加接续信息，不修改第 12 节已交付的 C 批事实与其历史反例/通过数（四钱包 +10、C-T1/T2/T3 链、
断言读真实原生钱包等结论保持原样，未被改写）。

- R3 把货币从「每 grant 金额 + 有界 grantId 集合」换成**累计提交**：`src/EtgMultiplayerIncome.cs` 为新增纯逻辑层，
  `IncomeApplicator.Apply` 是 Grant、Ledger 快照与 Baseline 安装唯一的应用入口；
  旧字段 `teamCumulativeEarned`/`appliedEarned`/`incomeGeneration`/`appliedCoinGrantIds` 已从产品移除
  （离线接线守卫会因它们残留而失败）。
- 原 C-T4 至 C-T10 的归属：C-T4/C-T5/C-T6（escrow/恢复导入）仍在 R4/R12 编排里继续；
  C-T7（checkpoint 世代）改由 **branch** 表达：续局开新 branch 并携带 checkpoint 的 commit/cumulative 前进，
  旧 branch 的 commit 一律 `StaleBranch`；C-T8/C-T9/C-T10 的终态与 live 基线由 `CoinTerminalLedger` +
  `MsgCoinBaseline` 覆盖（先到先得、只可在有证明的 cut 后压缩）。
- 与恢复路径的接口变化：`RecoveryFormat` 2 → **3**（收入水位改为 branch/commit/cumulative 三元组），
  v2 及更旧文件被**显式拒绝**而不是静默混用；显式导入/升级尚未实现（见 R3 交付记录第 6 节）。
- R3 的逐项验收、6 个实开缺陷（income branch 命名空间、消息 id 冲突/完整性校验、ACK 顺序、
  空基线长度守卫、显示币不消失、fixture 长度解析）与证据索引见 [R3 交付记录](r3-closeout-2026-09-14.md)。
