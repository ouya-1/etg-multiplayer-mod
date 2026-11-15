@{
    Schema = 1
    PlanId = '20261017-v1'
    Baseline = '2aad627f60da2f1144b943f6fbcb7c2e9d75fd80'
    CommonBefore = @'
这是用户要求编制的**恢复明细方案，不是跑测结果**。用户把本批交接提示词交给现有逐票 agent 后，才按下述范围恢复；本次发布不删除旧失败、不改标签、不关票，也不表示已有工作者开始执行。

核对时 main/origin/main 为 `2aad627f60da2f1144b943f6fbcb7c2e9d75fd80`。该值只绑定本次盘点；执行前重新 fetch、读实时票面和在途任务，冻结新的源码/夹具/DLL 身份。#40–#48 的九份驱动核在兄弟目录 `etgm-batch-int` 的 `03298eba9a4ebe24996b8097f5a2f002ebe446a3`，并非都已在 main；#38/#39 旧驱动在本轮核过的 main、batch-int、merge-38-48 中均未找到。不得把旧候选路径直接当新验收身份。
'@
    CommonAfter = @'
### 共用执行约束
实现与独立跑测分开；原生同一时间一票，先结算现有在途任务，不重复派发。共享的 `RealPlayProbe.cs`、`RealPlayProjectileInstanceArena.cs`、`run_real_play_probe.ps1` 由一个集成者按本票 hunk 合并，不整文件覆盖他人工作。`$ProductPath` 指新冻结且源绑定的 DLL；每条命令的 `$Out` 都是不同的全新 build 子目录。文中“拟新增”不是已存在的命令。

正常伤害/碰撞/效果不削弱；允许夹具增血但注明数值和范围，不称正常难度验收。Motion 与低开销 Performance 分开；需性能时记录实际在场数、窗口、p50/p95/p99/max、>50ms 帧数、GC、丢样及未覆盖，沿用原票门槛，不临时增加关闭要求。原生零发、入口失败、采样不完整先说明夹具边界，不冒称产品通过或失败。

历史重试次数不清零。用户接纳交接后，卡住票仅在指定前置确实解除时允许一个新候选验证；同一缺口再现就挂起并继续下一票。已有一次退回的票保留“下一次仍失败即卡住”的限制；Motion 失败不继续跑 Performance。本增量通过不等于伞票整体通过。每轮写身份、命令及关键原始输出、进程终态、清理前后占用/残留用途；local 清理只走既有 prune 工具。明确路径提交，`refs #N`，核 HEAD 与 origin/main；每五票汇总，不恢复 #17，不调用 zcode/pi。
'@
    Plans = @(
        @{
            Number = 4
            ExpectedCommentId = 3149
            Title = '整体目标：恢复增量队列，不把全量关闭当开工前提'
            Body = @'
### 当前情况
评论 3149 把“全量目标尚不能关闭”扩大成了“子工作不能再推进”。#5–#15 已是机制分组，#23 是当前弹幕主线，且已有大量具名专项；缺的是明确下一项和证据归属，不是从零重建所有同步。

### 具体执行
1. 第一个增量固定为 `goal-increment-map-01`：在 #14 建“机制/实例 → 负责票 → 用例 ID → 当前入口 → 源码身份 → 证据等级 → 下一动作”表。先录本批29票、现有已接受专项和在途 #53–#56 的真实状态，不重新盘点全游戏后才开工。
2. 本票只维护执行顺序和汇总。正在做的票先正常结算；随后优先 #37、#23 的队友基线、#25、#33、#34，再推进 #40–#48。#30/#38/#39 先做各自来源前置，未满足时跳过，不占原生位。
3. #8/#11 随主线接收性能和生命周期证据；#5–#13 各按本批给出的一个小用例推进，不要求整组先闭合。#14 有新发现继续补条目，不能把初始表宣布为全游戏穷举。
4. 每完成五票，在本票和两份 current 入口汇总“本增量完成/原失败/仍缺什么/下五票”，不把确认状态的票数除以开放票数当产品完成率。

### 验证与结算
本增量不启动游戏。逐项检查已存在的 Issue、命令和证据链接能否回读；不得用“文件存在”提升证据等级。矩阵建好即可记录“本轮队列已建立，继续专项”，本票保持 open。整体关闭仍按原正文的全部可见同步及 #15 终验，不缩为29票、一个批次或一次 Release。

### 依赖与后续
边界只涉及 `docs/current/PROJECT_STATUS.md`、`NEXT_GOAL.md` 和 #14 的增量表；不修改产品。#14 的首批表可以与专项实现并行，不再成为所有票统一前置。
'@
        }
        @{
            Number = 5
            ExpectedCommentId = 3059
            Title = '所有权：先补玩家/世界通道排他的原生最小用例'
            Body = @'
### 当前情况
所有权退休和跨通道离线修复早已合入，正文有 121/0 等历史证据；“未合入候选”标签不能当作当前源码事实。评论 3059 是整组覆盖暂停，不是现行代码的独立失败。#17 的客户端反射边界仍暂缓。

### 具体执行
1. 首个增量 ID 固定为 `owner-channel-native-01`。先核现行 `src/EtgMultiplayerPlayerShots.cs`、`EtgMultiplayerProjectiles.cs` 中已有所有权退休/世界登记排他，以及相关 owner/lease 测试；不重复套旧补丁。
2. 给现有原生探针补一个窄入口（拟新增 `tests/test_owner_channel_native.ps1`），先用一发真实玩家弹和一发真实世界弹建立各自通道身份，再经原生 Owner/SetOwnerSafe 的合法主机路径观察一次所有者离开、结束及同对象重新捕获。不得直接改 ID 字典制造转移。
3. 记录对象实例、Owner/Shooter、玩家 ID/世界 ID、旧租约终止及新租约创建。正常生成/伤害/碰撞不改；不发起客户端反射请求，不展开 Agunim 连续反射。
4. 若源端一个弹体同时被两通道认领或旧副本未退休，才改命中的现有生产/退休路径；补对应离线反例后提交新候选。若只是观察器走错玩家通道，修夹具，不升级为协议重写。

### 验证与结算
拟新增入口参数为 `-ProductPath $ProductPath -Out $Out`，内含固定用例 ID 和双端原生流程；实现并离线核验后才可运行。通过需逐 ID 证明单一通道、旧展示停止、新捕获有新身份、实际正常伤害不重复。池复用若未触达明确未覆盖，不能凭静态对象假装原生池通过。

本次只接受 `owner-channel-native-01` 的结果，#5 保持 open；反射完整权威交接和多代故障仍分别归 #17/#7，不因此阻断 #23 其他弹幕。

### 依赖与后续
复用 #37 修正后的玩家身份观察方式，但不要求 #37 整票关闭。结果回填 #11/#14；只有直接证据表明当前主线被反射阻塞时才重新讨论 #17。
'@
        }
        @{
            Number = 6
            ExpectedCommentId = 3069
            Title = '权威事件：从一个真实主动道具结果闭环开始'
            Body = @'
### 当前情况
已有权威事件/ACK/原生适配，并非整套未实现。旧评论 390 的 `File.Open` 六参数重载错误属于测试 runner，不能把它当产品伤害失败，也不应恢复一整轮无关安全审计。

### 具体执行
1. 首个增量固定 `authority-active-heal-01`：沿 `tests/test_active_item_authority.ps1`、`ActiveItemAuthorityTests.cs` 与 `src/EtgMultiplayerActiveEffects.cs` 的现有治疗请求/结果路径，绑定一个当前真实、合法可用的治疗主动道具及所有者。
2. 先运行现有离线入口 `& .\tests\test_active_item_authority.ps1 -Label resume6`，若仍在文件打开处失败，只修该调用兼容性及错误结果写出，保留退出失败，不扩展测试平台。
3. 拟新增 `tests/test_active_item_native.ps1 -ProductPath $ProductPath -Out $Out`：双端正常受伤后由持有者实际使用该道具；记录请求 ID、授权端、治疗前后血量、消耗/冷却、结果接收和原生应用次数。
4. 同一用例只追加一次同 ID 重投递，验证不会再治疗/再消耗；再做一次非法所有者请求应被拒绝。先正常闭环，再这两项原票已有权限/去重分支，不拓展连续故障链。

### 验证与结算
正常请求只产生一次合法原生副作用；重复只返回同一结果，非法所有者无副作用；客户端收到结果不等于原生已应用，两项分开记录。来源找不到记资源前置缺失，不造一个治疗道具替身冒充原生。
这只完成一个事件用例，不关闭整个 authority-events。将其他机制逐条挂 #14；后续直接选下一个已存在实际缺口，不等整组列穷尽。

### 依赖与后续
只改主动道具路径和本用例夹具；不改所有事件协议、无关传输或 #17。结果向 #4/#14 回填，网络拓扑扩大归 #15。
'@
        }
        @{
            Number = 7
            ExpectedCommentId = 3079
            Title = '恢复：先验证一次真实客户端断开重连与旧代拒收'
            Body = @'
### 当前情况
恢复代次、断线回收、客户端恢复和主机楼层检查点已有实现；V47 的三层记录是历史有界证据，不是当前候选终验。评论 3079 不能作为本组所有小用例永不执行的理由。

### 具体执行
1. 首个增量 `recovery-client-generation-01` 只做同一楼层的客户端断开/重连：记录 instance/world/connection 代次、席位和实体租约，恢复后核血量/库存及可控制状态。
2. 复用 `tests/test_recovery_completion.ps1` 和 `tests/run_real_play_probe.ps1` 的 `-RecoveryCompletion` 路径。先核探针确实触发本用例，若缺断开/重入动作，仅补该探针分支，不重写恢复系统。
3. 用既有传输测试层保留一份断开前的数据包，重连后交给真实消费者一次，验证旧 connection/world 代次不会创建旧实体或覆盖新状态；不直接篡改产品内部字典。
4. 只有发现具体产品差异时，限定修改到 `EtgMultiplayerReconnect.cs` / `EtgMultiplayerRecoveryCompletion.cs` 及该差异对应消费者；主机任意崩溃房间恢复不在本增量。

### 验证与结算
离线现有命令：`& .\tests\test_recovery_completion.ps1 -OutputRoot .\build -Label resume7`，结果目录由脚本新建。
原生现有入口：`& .\tests\run_real_play_probe.ps1 -LaunchGame -UserAuthorizedLive -SaveProtectionWaived -RecoveryCompletion -RoleCount 2 -ProductPath $ProductPath -OutputDirectory $Out -GraphicsBackend native -GraphicsThreading default`。须先确认上述断开动作接线，不能仅凭开关名声称覆盖。
通过需真实断开/重连、当前身份恢复和旧代拒收各有观测。只完成本增量；分区/换层/主机楼层续局仍列未覆盖，#7 不整票关闭。

### 依赖与后续
不等 #14 全量清单，结果归 #14 的一个条目、#15 的同机双端一格。下一增量再取主机楼层检查点，不把它和客户端恢复强制合成一轮。
'@
        }
        @{
            Number = 8
            ExpectedCommentId = 3089
            Title = '时钟与预算：承接 #25 的真实压力，做默认后端有界比较'
            Body = @'
### 当前情况
FrameWorkGovernor、收发/创建预算、消息年龄及积压治理均已有实现；缺的是当前源码下真实负载、默认后端和网络拓扑证据。评论 3089 的整组暂停不应阻止一个固定压力用例。

### 具体执行
1. 首个增量 `clock-budget-ring-01` 直接承接 #25 的 `enemy-ring`，不另造一套弹幕压力。先解决该票采样截断，保留 512 弹/波、既有五波、15 秒观察负载和全部特效。
2. 对比当前接受的运动基线与本次有针对性修改的候选，冻结两份身份；同场地、同网络配置、默认 D3D11/默认线程跑 ABBA。A/B 在此表示比较候选，不和主/客机角色 A/B 混淆。未改产品时先取得一个基线，不为了凑 ABBA 重复相同身份。
3. 输出主/客机各自全帧表、实际弹数、创建/注册/收发时间、可靠积压及消息年龄。先查已有 #25 长帧附近的未计时 transport/观察器区段；只补缺的计时，不泛加分配探针或重写 governor。
4. 默认后端可重复后，才在既有 `Delay80` 或 `Weak80` 配置中选一个固定网络种子做后续格；长局/四端保留为下一增量，不绑在第一格上。

### 验证与结算
现有离线：`& .\tests\test_work_governor_clockbudget.ps1`，使用脚本默认新建且带生成回执的专属local子目录；不要把OutputRoot指向整个build根。它是 CLR 时钟预算测试，不是原生帧耗时。
原生使用 #25 的已核命令，或已接好的 `run_real_play_probe.ps1 -NetworkProfile <Direct|Delay80|Weak80>` 参数；不得向没有该参数的外层 wrapper 硬塞网络参数。
输出 p50/p95/p99/max、>50ms 帧、GC、实际负载和完整性；不把 single/glcore 成绩称默认性能，不降低弹数/效果换取改善。

### 依赖与后续
#25/#33 等专项可直接贡献本票证据，不必重新跑一套“整组验收”。仅据本格结算增量，#8 保持 open；#15 补网络拓扑，#23 追踪混合高特效压力。
'@
        }
        @{
            Number = 9
            ExpectedCommentId = 3099
            Title = 'Goop：固定油面点火、接触伤害和清除的小闭环'
            Body = @'
### 当前情况
Goop 基线、分片、补发和原生适配已有实现。类型/来源/点火/灭火/接触伤害/回收未构成整组接受；旧水桶接受不能被新计划抹掉。旧 runner 身份/安全失败只在本次确实阻塞所选入口时修正。

### 具体执行
1. 首个增量 `goop-oil-ignite-clear-01`：绑定真实油 GoopDefinition 及其合法来源；固定一个区域，依次原生生成、点火、角色一次接触、原生清除，记录定义/面积/来源所有者、每端状态、伤害次数和结束。
2. 复用 `tests/test_goop_source_cause.ps1`、`test_goop_step_authority.ps1`、`test_goop_replay_timing.ps1` 所覆盖的现有产品路径；只核本场景相关来源及去重，不重跑整份历史审计。
3. 拟新增 `tests/test_goop_lifecycle_native.ps1 -Case oil-ignite-clear -ProductPath $ProductPath -Out $Out`，接现有原生探针和真实生成/清除操作；不手写一张油面贴图代替原生 Goop。
4. 如果源端有真实状态而另一端缺外观/接触时机，沿已绑定 ID 的生产、传输、消费者定位第一个缺口再改；明确伤害只在合法权威端应用，不让展示端再算一次。

### 验证与结算
独立结果必须区分“生成/点火已同步”“实际接触伤害”“清除后不继续伤害”。0 接触样本不是伤害通过；只有离线回放的条目继续标离线。
本增量完成不关闭整个 Goop 组。电化水面、电火交互、其他类型及恢复/迟到分别挂 #14 的下一项；不把所有组合作为这次第一步的前置。

### 依赖与后续
来源绑定及原生入口由实现方补，独立方跑同一冻结身份。若需借用已存在测试夹具则最小扩展，禁止给正式资源改 Goop 配置或关闭正常伤害。
'@
        }
        @{
            Number = 10
            ExpectedCommentId = 3109
            Title = '事务：先做一次真实 NPC 付款、奖励与重复结果'
            Body = @'
### 当前情况
个人奖励/分享、货币、神龛/NPC 与幂等账本已有实现。评论 3109 缺的是本轮具体服务，不是所有 NPC 都无代码。共享收入、个人支出及已有装备抽取规则继续保留。

### 具体执行
1. 固定第一格 `npc-paid-reward-01`：从现有已接线 NPC 服务选一个“付款换取奖励”的普通分支，发布具体 NPC/服务模式/奖励配置和真实原生方法，不用 NPC 名称猜能力。
2. 历史 `test_npc_transaction_result_regressions.ps1 -Label resume10 -NoBaseline` 指令已退役；当前入口显式 `-SourceDirectory <候选src> -NoBaseline`，独占TEMP，详见 `docs/current/issue10-dsh-transaction-review-20261013.md` 的2026-11-15维护交接（#1052）。主线独立七场景86/0、交易36负控分6+15+15检出，最后两断言修改后定向正控350/0与178/0；首编译ERROR与两轮判据ERROR保留，不恢复旧基线目录，不据本指引重跑已结束套件。
3. 原拟新增 `tests/test_npc_paid_reward_native.ps1` 未落地，不是现役入口；本段真实付款、重复结果与原生交互仍属历史计划/未验边界。当前离线具名服务入口与范围见 `docs/current/npc-interaction-audit-20261115.md`，不据本旧计划自动启动实机。
4. 接着用同一服务的余额不足分支验证拒绝无副作用。若实际服务不存在或原生动作未进入，判夹具/资源未准备好，不把收到 ACK 当交易成功。

### 验证与结算
成功需付款和奖励恰好一次且归属正确；重复结果不二次执行，拒绝不扣费。产品窄改边界是 `NpcTradeLedger.cs`、`NpcTradeWire.cs` 和已有 `EtgMultiplayerNpcTrade*` 中被证据命中的路径，不能重写经济规则。
本增量只代表这一服务模式；其他 NPC 特殊分支、恢复与迟到保持列明，#10 不整票关闭。

### 依赖与后续
只要首个真实服务能绑定就可开工，不等 #14 全清。后续每个独立服务挂一个具名用例，采用现有子票则不再重复建票。
'@
        }
        @{
            Number = 11
            ExpectedCommentId = 3119
            Title = '展示租约：先验证结束后的旧状态不会复活副本'
            Body = @'
### 当前情况
本票正文仍称 #5 是“尚未合入候选”，但 #5 已有合入记录；不能照旧文字重做。玩家弹/光束/拖尾的生命周期要分别取证，#37 的映射问题不是全套租约产品失败。

### 具体执行
1. 第一格 `visual-lease-retire-01` 复用 `teammate-straight` 的真实玩家弹，先完成源端发射、客机显示和正常原生结束。
2. 在已有传输夹具中保存该租约最后一份有效状态，在终止后向真实消费者重送一次；观测旧副本不重新创建，下一次真实发射的新身份正常显示。不要改产品字典制造“已终止”。
3. 沿用 #37 的真实玩家 ID/0x77 通道观测，不能把玩家弹 worldId=0 算未绑定。若需新入口，拟新增 `tests/test_visual_lease_native.ps1 -ProductPath $ProductPath -Out $Out`，不重写共享运动驱动。
4. #46 的停光束、#48 的源弹结束后区域剩余寿命各自独立验收并回填本票，不能把“源弹消失”直接推广成所有关联表现应立即销毁。

### 验证与结算
旧租约终止、新租约独立、迟到包不复活各有真实对象/租约/时间证据。作为兼容检查可用现有 `tests/test_lease_visual_charge.ps1 -Output $Out`，但它只给现有充能视觉的 CLR 证据，不能替代玩家弹/光束原生。
第一格结束即可记本增量结论；池复用未实际发生就列未覆盖，不追加长链反射/恢复作为开工门槛。#11 继续 open。

### 依赖与后续
#5 可贡献通道转移证据，#37/#46/#48 可贡献各自生命周期；按实际数据合并，不重新测全组，也不把 #17 重新提为前置。
'@
        }
        @{
            Number = 12
            ExpectedCommentId = 3129
            Title = '换层：固定一次正常 readiness 屏障及真实出口'
            Body = @'
### 当前情况
前厅集合、门禁、换层屏障已有实现和离线核验；仍缺当前候选真实操作。`test_floor_readiness_native.ps1` 实际是原生 API 编译/IL 检查，名字带 native 不能当真起游戏证据。

### 具体执行
1. 第一格固定 `floor-ready-mainline-01`：同机双端、固定种子，走一次 Mainline 合法清房/出口，记录两端 floor/world/席位集合、就绪依据、屏障释放及下一层真实进入。
2. 先复用当前 `test_first_floor_seat_lifecycle.ps1` 和 `test_floor_readiness_product.ps1` 的有关离线回归；只修当前失败，不恢复旧全量门禁研究。
3. 用现有完整流程入口选择两层 Mainline；若当前已能在更短原生探针中完成同一正常出口，则复用短入口并把命令写明。不可强制 readiness、强开门、传送或把测试注入当接受。
4. 第一格确实完成后，下一增量再做一次就绪前断线/重连，归 #7/#12 共同记录；不把全套断流、重启、丢包组合绑在第一次正常换层上。

### 验证与结算
现有真游戏命令：`& .\tests\run_real_play_probe.ps1 -LaunchGame -UserAuthorizedLive -SaveProtectionWaived -FullRun -FullRunRoute Mainline -FloorCount 2 -RoleCount 2 -ProductPath $ProductPath -OutputDirectory $Out -GraphicsBackend native -GraphicsThreading default`。
要有真实合法动作与下一层可控制结果，不以编译、两端 floor 数字相等或日志有 READY 就通过。角色倒地不使此前已取得的弹幕观察失效，但本格未换层就是未覆盖，不靠重跑通关碰运气。

### 依赖与后续
只在弹幕主线之外的原生空档执行，优先 #23。结果写进 #15 的同机 Mainline 格；未覆盖路线不妨碍本格结算，但仍不关闭 #12。
'@
        }
        @{
            Number = 13
            ExpectedCommentId = 3139
            Title = '复合表现：先落实一个真实接线缺口，取消父子互等'
            Body = @'
### 当前情况
#122–#214 的93张小怪表现子票已有逐票关闭条件；其中37张记录了具体接线缺口，56张暂无独立待修、等父票点名覆盖。不能继续“父票等拆分、子票等父票”。同伴/orbital/Phantom、独立拥有者、音频和复合效果仍是本票范围。

### 具体执行
1. 第一项明确点名 #124“处刑霰弹子弹：独立子动画与挂点”，沿该票正文资源身份、已有接线缺口和关闭条件执行，不重新造另一张同范围票。未有在途所有者才领取。
2. 在 #14 表里把本项归入 `owned-presentation / child-animation`，挂源资源、生产者、远端消费者及本次独立命令。已有通道先补缺失接线/注册，不因类名未命中就宣布整个表现系统未实现。
3. 同一小怪真实出现、行动、退出时，记录子挂点身份、局部变换、独立动画 clip/frame 及退休；父体快照正确不能替代子物体可见。
4. 对56张“暂无独立待修”的票，安排到具名父场景的覆盖格；有对应原生观测后逐票核自己的条件，没观测继续未覆盖。不把这56张一键关掉，也不要求全部重写夹具。

### 验证与结算
#124 使用该票现有合同里的入口；不存在则该票实现方补一个独立选择的小用例并先离线核验。`tests/test_owned_presentation.ps1 -Label resume13` 只给已有同伴/拥有者 CLR 回归，不替代小怪子动画原生。
第一项通过就更新本票对应条目，#13 保持 open。之后轮到具名音效、粒子、同伴/orbital 等缺口，不追查没人要求的全链式特殊情况。

### 依赖与后续
不动在途 #53–#56 弹幕实现，也不把93张小怪子票全部变成 #23 的前置。本轮只改一项明确缺失的基础表现能力；完整拥有者清单持续归 #14。
'@
        }
        @{
            Number = 14
            ExpectedCommentId = 3150
            Title = '范围清单：先建立可用的增量表，不等待穷尽'
            Body = @'
### 当前情况
全游戏机制分母未知，不能算完成率；但已有 #5–#13 分组、弹幕专项、Boss及小怪子票。评论 3150 要求先拿到最终全量分解才推进，导致互相等待，需改为有版本的增量覆盖清单。

### 具体执行
1. 第一个交付固定 `coverage-increment-20261017`，在 `docs/current` 建一份结构化表。列：机制/实例ID、所属组、生产者、实际资源、负责Issue、独立用例/命令、来源提交、离线/原生/拓扑/性能证据、未覆盖、下一动作、在途所有者。
2. 第一批只导入已知具名范围：本批29票、#24/#26–#29/#31/#32/#35 等实时已接受专项、#49–#76 既有实例分批、#77–#121 表现票、#122–#214 小怪票；逐页读实时状态，不能把上述编号列表预设为都已通过。
3. 关联同一机制的多张票，而不是重复计数。例如 #34/#35 共享一个完整模式，ring/mouth 的资源及结果分别归票；#8/#23/#25 可引用同一次压力，但不能算三次独立实测。
4. 给当前真正开工项补到命令级即可，其余保留 `入口未实现/来源未绑定/待父场景覆盖`。不为填表先扫描全部游戏资产，不复活退役83项清单和大型审计库。

### 验证与结算
本增量验收为：已列条目没有悬空Issue；每条清楚“有实现/待实现/有何证据/下一动作”；标为已通过的证据链接和身份可回读。未知项允许存在但不能隐去。
表发布后立即放行具名小任务；本票继续 open，直到全量范围和原正文条件真正满足。表的行数不是全游戏分母，也不是性能/原生通过率。

### 依赖与后续
#4 汇总优先级，#13 点名待父覆盖的子票，#15 使用已有条目排终验。三者互相引用同一表，不各造一套竞争的实时状态。
'@
        }
        @{
            Number = 15
            ExpectedCommentId = 3151
            Title = '终验：先开可执行的拓扑格，外部条件单独阻塞'
            Body = @'
### 当前情况
需要当前源码的原生路线、真实四端、Steam和默认性能证据。已有同机四开、弱网和用户 Steam 反馈不能互换；Sockets App480 双账号桥也不能代替默认 LegacyP2P 异地四人完整游戏。

### 具体执行
1. 第一交付 `acceptance-matrix-01`：列“同机双端专项/同机四端/真实 Steam 双端/真实异地四端”四类拓扑，每格附候选、参与角色、实际传输后端、路线/用例、原生动作、性能、失败和缺外部条件。
2. 即刻将本批专项已验结果放进同机专项格；只提升其真实覆盖范围。下一可执行格选 #12 的正常两层 Mainline，再独立安排已有 #7 恢复流程，不先跑完所有路线才记一格。
3. 真实 Steam/异地格缺账号、机器或参与者时，列精确所缺条件和待参与角色，保留该格 BLOCKED，继续本机可执行格。不冒用用户其他会话/账号，也不伪装网络拓扑。
4. Abbey、BossRush、隐藏/特殊路线、NPC/结局与四端长局逐项承接 #14 的具名场景。性能使用默认 D3D11、固定输入；需要比较改动时冻结 ABBA，不用旧 protocol115 的失败冒充新复现。

### 验证与结算
本增量先验矩阵可回读和身份/拓扑归属正确，不要求再起游戏。真跑沿用已存在 `run_real_play_probe.ps1` 的路线、RoleCount、NetworkProfile 参数；每格单独命令和结果。
“矩阵建好”不是终验通过；整个 #15 的关闭仍要求原票覆盖。角色增血诊断不是正常难度完整通关，允许倒地也不能写成路线胜利。

### 依赖与后续
不等 #14 穷尽再开第一格，也不把四个异地参与者未到齐当作全部实现暂停理由。#23 当前只做问题/性能诊断，不能为了本票强迫反复自然闯关。
'@
        }
        @{
            Number = 23
            ExpectedCommentId = 3152
            Title = '弹幕主线：先取得真正队友样本，再闭合圆环与混合压力'
            Body = @'
### 当前情况
本票明确存在队友弹来回跳变、客机敌弹阵列错位的用户反馈和验收条件。评论 3152 的“没有固定用例/没有关闭条件”不能覆盖正文；已有 `teammate-straight` 和 `enemy-ring` 入口，当前最重要的是用它们补真正可比较的主客样本。

### 具体执行
1. 第一增量 `teammate-straight`：用真实玩家持枪发射，区分本地射手/远端队友/敌弹。复用 #37 已批准的玩家身份识别，不把玩家通道没有 worldId 当失败。
2. 在同一源时间轴按 ID 比较源端位置和客机展示；记录正常方向变化、迟到/乱序、真正回滚/瞬移，不能拿不同帧截图判断阵列。先从一个真实正例/失败例定位，不先调查所有反射边界。
3. 并行承接 #25 的完整圆环几何和 #33 的真实反向拐点，保留其各自票据、命令和结果；#34补好入口后可加入高级阵列样本。
4. 第一批专项稳定后，再增加一个具名混合用例 `mixed-projectile-01`（拟新增）：同一场地并存队友直线、enemy-ring和一种已绑定高级特效，固定各类实际数量/种子/时长，Motion与低开销Performance分开，不裁剪效果。

### 验证与结算
现有命令：`& .\tests\test_projectile_case.ps1 -Case teammate-straight -Mode Native -Count 48 -Seconds 15 -Measurement Motion -GraphicsThreading default -FixtureArena -ProductPath $ProductPath -Out $Out`。
对应低开销基线把 Measurement 改为 Performance，另用新输出目录；Motion 无真实队友样本时不跑性能来掩盖。原 wrapper 没有 `WaveCount` 参数。
以原票“无同步诱发回拉/周期瞬移、阵列同时间一致、伤害生命周期不退化”判专项；本票仍追踪混合密集/高级特效长帧，不能因一张组件票通过就关闭。

### 依赖与后续
按 #37 → 本队友用例 → #25 → #33 → #34 的主线推进；已有在途工作先结算。#17继续低优先级；发现局部边界开始无限细化时承认“我在钻牛角尖”，转去补尚未存在的基础能力。
'@
        }
        @{
            Number = 25
            ExpectedCommentId = 3153
            Title = '圆环：纠正误归伞票，修采样后独立验收'
            Body = @'
### 当前情况
正文已有固定 `enemy-ring`、独立原生/离线命令和四条关闭条件。评论 3153 将其归为无入口伞票，与正文不符；旧 Goal 的“不独立派一轮”排期需由用户交接提示词明确覆盖，不能仅凭本评论自行恢复。
最近有效压力证据之一为评论 1822 的 g192：512×5波、Motion15秒，主/客 p99约42.55/23.62ms，max约159.38/76.71ms，>50ms为6/2；有采样截断，仍 REVIEW_REQUIRED，不能当完整阵列或性能通过。

### 具体执行
1. 复查现有采样容量与五波结束：完整记录实际出生/接收/结束计数，区分主动抽样与真正丢样，不把截断窗口用“无异常”通过。只修当前采样缺口，不改圆环数量、间距或伤害。
2. 用已有几何离线用例验证同时间圆心/半径/相邻间距；原生按同一源时间、波号和弹ID配对，不用最近到达时间混比较不同波。
3. 同一新候选先 Motion，再 Performance，保留现有512/波与五波负载。实际波数来自 wrapper/场景，不传不存在的 `WaveCount`。单波 baseline可辅助定位但不能替代本次既定压力。
4. 若长帧仍在，只按已有分段证据定位创建/注册/收发/观察器最大项，修一个主因后才新候选比较；不反复原样跑压力、不把有GC的帧直接当GC停顿。

### 验证与结算
离线：`& .\tests\test_projectile_motion.ps1 -Case ring-spacing-independent-of-native-velocity -Out $Out`。
原生：`& .\tests\test_projectile_case.ps1 -Case enemy-ring -Mode Native -Count 512 -Seconds 15 -Measurement Motion -GraphicsThreading default -WaveMode legacy -FixtureArena -ProductPath $ProductPath -Out $Out`。
Motion满足后同命令改 Performance、换新Out。若接续时确认g192用的是另一合法WaveMode，冻结并沿用那一值，不能混模式比较。
仅按正文关闭本专项：真实双端发射/接收/运动/结束、同时间几何、负载与帧耗时、正常伤害/清理完整。无需等 #23 全部混合压力；#23/#8继续承接整体长帧。

### 依赖与后续
恢复本票不等于缩小 #23；不把#37的rowsDropped豁免推广到本票。通过后可独立关闭#25，后续新混合负载归#23。
'@
        }
        @{
            Number = 30
            ExpectedCommentId = 3918
            Title = 'HomingRing：先确认真实来源，禁止第四次盲跑'
            Body = @'
### 当前情况
两次正式尝试和评论3918补记的误第三次运行，都卡在真实 `BulletKingHomingRing1` selector，0弹/0轨迹/0性能。C#零引用不能证明资产没有配置；某个 null 格位的位置也不能证明“它本应是HomingRing”。

### 具体执行
1. 本次先做 `homing-ring-source-binding`，不占原生位：核实际 Bullet King prefab/变体、序列化 selector 的 scriptTypeName 和 bank 的 homingRing 资源引用。以 #31 已接受的真实原版根/真实bank来源作定向线索，不重扫全游戏、不拿 #31 的模式通过直接关闭本单弹票。
2. 给来源调查留下资产/对象路径、实际配置字段和可达调用；找到合法来源才修 `tests/RealPlayBulletKingInstance.cs` 的选择器定位。不能自写近似环、不把另一种攻击悄悄替换进来。
3. 如果只有库存原版类+真实bank、仍无当前配置来源，明确报告两者差别，请用户决定是否允许采用该调用来源；本方案不自动删来源准入。没有新证据不再重复旧native命令。
4. 前置解除后重新提交/冻结，运行一个新候选：真实24发SmokeBullet、黑弹属性、逐ID展开至半径2、旋转/追踪、原生碰撞/正常结束；自然提前碰撞须记录原因，不用强制活满600帧改原生语义。

### 验证与结算
现有源码入口：`& .\tests\test_projectile_instance.ps1 -ProjectileId PRJ-BOSS-BULLETKING-HOMING-RING -Out $Out`，仅源码证据。
原生入口恢复条件满足后才用 `tests/test_bulletking_homing_ring_native.ps1 -Instance bulletking-homing-ring -ProductPath $ProductPath -Out $Out`；按该脚本现行参数分开 Motion 和多组24发 Performance，命令在新冻结单中完整写出，不能给不支持的 wrapper 硬塞参数。
原票原生和压力全满足才关闭；来源仍缺则贴卡住并列“缺哪个实际配置/需决定哪个调用来源”，转下一票。旧三次记录不清零。

### 依赖与后续
只限定本票 source discovery/fixture，不改产品协议，不恢复 #17。来源分支解决后插回 #23 主线，不让它阻挡 #25/#33/#34。
'@
        }
        @{
            Number = 33
            ExpectedCommentId = 3919
            Title = 'SideWave：续接现有WIP，补同时间几何和独立压力'
            Body = @'
### 当前情况
评论3919已有真实2发、15秒Motion、双端ID对应及原版反向阶段；不是“实现通道仍不可用”。尚缺同权威时刻几何、实际伤害碰撞和Performance。冻结候选03298eba不含压力入口；main中现有相关WIP未完成冻结，不能直接算已交付。

### 具体执行
1. 先审阅并接管现有WIP：`RealPlayBashelliskPressure.cs`、`RealPlayProjectileInstance.cs` 的#33部分、`bashellisk-side-wave.json`，以及 geometry/pressure/options/wave_mutations 五个脚本；保留别人的混合hunk，不重写已解决的40×30场地。
2. 完成 `analyze_bashellisk_side_wave_geometry.ps1` 的同机时钟/同源时刻对照，先用保留的有效两发轨迹；旧输入已退役就记缺失，修好入口后只补必要新样本，不恢复整个旧目录。
3. 保留20帧等待、9→-2→9两轮真实反向、212 tick附近正常结束；对齐主客后才数额外回拉/瞬移，不能要求方向反转次数为零。
4. 把实际压力入口及原生/Performance分离完整纳入新提交。独立方先核参数/几何回归，再用同一冻结候选分别跑详细Motion和低开销Performance；不能向仅支持Motion的旧wrapper改标签冒充压力。

### 验证与结算
现有WIP离线命令：`& .\tests\test_bashellisk_side_wave_geometry.ps1 -Out $Out`；`& .\tests\test_bashellisk_side_wave_pressure_options.ps1`（此脚本没有Out参数，记录其实际输出）。
补完后压力命令：`& .\tests\test_bashellisk_side_wave_pressure.ps1 -Instance bashellisk-side-wave -WaveCount 256 -Seconds 45 -Measurement Motion -GraphicsThreading default -ProductPath $ProductPath -Out $Out`；通过后改Performance、另建Out。
实际波数、在场数和伤害/碰撞观察都写清。几何、原生和压力满足原票才关闭；只有childExit0或源端轨迹正确仍REVIEW_REQUIRED。

### 依赖与后续
本票可恢复的具体动作是“补完并冻结现有压力WIP”，不是再等旧外部终端。结果回填 #23/#8；#17不扩展。
'@
        }
        @{
            Number = 34
            ExpectedCommentId = 3946
            Title = 'Chancebulon ring：本会话先交付独立夹具，再交接原生验收'
            Body = @'
### 当前情况
评论3920指出 ring 独立原生入口不存在；#35 mouth 已有可复用的真实原版完整模式。用户随后要求“若需要新写测试夹具，你先写好一份”，本会话已在评论3946登记本票实现范围；实现/独立核验结果另见本票夹具交付回执。未跑原生，不提前关闭。

### 具体执行
1. 接手本会话交付的 `tests/test_chancebulon_ring_native.ps1`、`test_chancebulon_ring_options.ps1`、`projectile-instances/chancebulon-ring.json` 和 `RealPlayChancebulonInstance.cs` 的ring分支；核实际提交和编译/离线回执，不再重新写一份驱动。
2. 原版 `ChancebulonBouncingRing1` 每组完整20ring+1mouth，ring单独选择与出结果；真实bank、原版Top、碰撞/伤害/动画保持。保留#35原有mouth命令/口径。
3. 先1组Motion核18环点+2侧点、30帧展开、[-2.5,0]垂直起伏、三次压缩/恢复及额外内层等待，逐ring ID记录实际资源、两端可见、结束。
4. 接手时补齐回执中明确尚缺的同时间主客几何/实际碰撞观测；已有源端期望轨迹和两端ID对应不能自动升格为同时间阵列通过。不是因名字Bouncing就去测碰墙反弹。
5. Motion满足后16组Performance，仍每组21发，不删mouth减压；记录实际ring/mouth在场峰值、全帧性能和结束。

### 验证与结算
夹具交付后命令：
`& .\tests\test_chancebulon_ring_options.ps1 -Out $Out`
`& .\tests\test_chancebulon_ring_native.ps1 -Measurement Motion -Groups 1 -Seconds 20 -ProductPath $ProductPath -Out $Out`
`& .\tests\test_chancebulon_ring_native.ps1 -Measurement Performance -Groups 16 -Seconds 20 -ProductPath $ProductPath -Out $Out`
三条命令Out各不相同。原生与压力由后续独立方跑；本会话仅夹具实现/离线核验不当通过。原票条件全满足才单独关闭#34，#35不因共享代码重开或被代验。

### 依赖与后续
共享路由由集成者合入，不夹带main的#33 WIP。若共享变更影响mouth，只做必要编译/选项兼容回归，不恢复其整套已接受任务。
'@
        }
        @{
            Number = 37
            ExpectedCommentId = 3907
            Title = 'Boomerang：修玩家身份观测和wrapper，只重跑Motion'
            Body = @'
### 当前情况
评论3907：原版Glaive6发，A侧新口径全部通过；B侧用 `remoteProjectileIds` 查玩家复制弹导致唯一失败。已批准 endedAt/0x77口径和rowsDropped不阻断，只在本票生效。

### 具体执行
1. 只改 `tests/RealPlayBoomerangInstance.cs`、`test_boomerang_return_native.ps1` 及必要的本票离线验证。B从真实 `teammateShots`/玩家弹身份读数据，A核 `localPlayerShots` 与0x77，不转成敌弹世界身份。
2. 同步修证据字段和wrapper：当前还有把A/B身份转成uint worldId并要求非零的逻辑，仅换B字典不够。按产品真实玩家身份类型保留 shooter/shot/租约关联，不改产品网络协议。
3. ended保留6发OnDestruction均有非零endedAt；terminations空不单独失败。unbound只判缺玩家0x77/localPlayerShots标识或被hostProjectileIds抢认领，不按worldId==0逐帧加。
4. 原运动段、返还目标、队列/眩晕和真实双端观察不删；rowsDropped不阻断仅按本票批准规则，帧完整性等未批准项不得顺带取消。

### 验证与结算
修改后独立核验ID序列化/两端匹配再跑：
`& .\tests\test_boomerang_return_native.ps1 -Measurement Motion -Throws 6 -Seconds 20 -ProductPath $ProductPath -Out $Out`
按用户已批准的本票Motion口径判：真实两端身份、endedAt及保留的运动要求满足则据实通过；B证据缺失不能只拿A全绿关闭。Performance本轮不跑、明确未验，不能写成性能通过。
若这次仍失败，遵守既有第二轮上限挂起，给具体差异，不扩大为所有玩家弹协议重构。

### 依赖与后续
结果可为#23/#11提供玩家身份/生命周期证据。禁止换成AI BulletScript产线；不把本票rowsDropped业务豁免套给#41或其他票。
'@
        }
        @{
            Number = 38
            ExpectedCommentId = 3167
            Title = 'CerebralBore：先恢复交付，区分可协同与正在协同'
            Body = @'
### 当前情况
评论3167：发现gun362/Cerebral_Bore，但用“有TransformGunSynergyProcessor且SynergyGunId不同”判断synergySwap，随后准入拒绝，零发。这个字段只能提示需核当前状态，不能未经核对就断言没有普通来源。旧驱动当前未在已核三个工作树找到。

### 具体执行
1. 一次定向恢复原交付：根据原评论/提交核 `RealPlayCerebralBoreInstance.cs`、本票native/options脚本、JSON及必要路由。能核SHA/来源就只取本票文件；找不到记交付缺失，不从终端全文猜回源码或直接运行不存在的旧命令。
2. 在恢复的发现器或一个窄只读探针里，记录基础gunId、当前实际gunId、已激活synergy、变形前后配置及目标prefab，判断是否把“支持变形”错当“已换装”。普通原版来源证实后只修该分类逻辑，不删非协同准入。
3. 若确实只有协同载体，保持卡住并给出具体可选gun/config，请用户决定载体范围；本方案不批准换载体或合成一个普通prefab。
4. 有合法来源后固定移动普通敌人，完整观察追踪→附着钻孔→火花/伤害→一次爆炸/退休；客机依源端轨迹/目标，不自己重新选目标。

### 验证与结算
恢复且接线核验后，旧合同命令才可执行：
`& .\tests\test_cerebral_bore_attach_native.ps1 -Measurement Motion -Throws 4 -Seconds 25 -ProductPath $ProductPath -Out $Out`
Motion后用同入口Performance及其合法多实例负载，记录同时附着数、目标占用、火花/爆炸与帧分位。`boreTime=2`等以实发prefab配置为准，不把字段默认值当资产值。
没有合法来源就是未覆盖，不能把零发判同步失败；只有原票全程/压力通过才关。

### 依赖与后续
本票前置只做定向交付/资源验证，不阻塞其他组件。若交付确已丢失，可据本合同重新实现入口，但明确是新夹具、先核合法来源，不冒称恢复了旧冻结输入。
'@
        }
        @{
            Number = 39
            ExpectedCommentId = 3168
            Title = 'Helix：核真实成对生成路径，不改成单相验收'
            Body = @'
### 当前情况
评论3168只找到了gun230单相Helix，发现器以 `moduleMirror && !moduleInverted` 判paired，未找到配对，准入拒绝后零发。旧驱动当前不在已核main/batch-int/merge-38-48目录，旧路径不能直接重跑。

### 具体执行
1. 与#38各自恢复本票原交付：`RealPlayHelixInstance.cs`、`test_helix_inverted_phase_native.ps1`、options、JSON及路由，核来源/身份，不能把另一个候选的整份共享文件覆盖回来。
2. 定向核真实枪的runtime Volley、DefaultModule、镜像/反相字段，以及引擎实际生成Inverted twin的位置；区分原资产单模块、运行时加工后的多模块和真实两发。不能只看一项布尔字段就宣布全游戏无成对来源。
3. 如果引擎合法生成了正反相位对子，修发现器/配对观测，按同一次齐射关联两ID；不得人工复制弹体并翻Inverted标记伪造原版配对。
4. 若仍只能证实单相，列出缺哪种真实模块/载体，请用户决定是否改范围；本方案不接受降成单相。已找到时跑完整周期、基轴转向、横向幅度、相位/两弹间距和原生终止。

### 验证与结算
恢复后按旧参数合同：
`& .\tests\test_helix_inverted_phase_native.ps1 -Measurement Motion -Throws 4 -Seconds 25 -ProductPath $ProductPath -Out $Out`
真实成对Motion满足后，完整齐射Performance另目录执行，记录实际两相数量和帧分位。不用直线替身，不凭源码算法存在或单相源弹过周期关闭。
无pair继续卡住并转下一票；配对资源/实发样本不足不判产品同步失败。

### 依赖与后续
来源核验可与其他票实现错开进行，不占原生位反复找资源。只改本票驱动及必要路由；玩家身份观测沿用已确认的玩家通道。
'@
        }
        @{
            Number = 40
            ExpectedCommentId = 3853
            Title = 'InputGuided：修真实输入节拍、采样容量和结束观测'
            Body = @'
### 当前情况
首轮6次派发只登记2发；同一同步调用按下/松开、32条样本上限触顶后自判失败。ended未观测；评论3853已撤回“窗口等于寿命”这个旧归因，不能继续按它修产品。

### 具体执行
1. 续 `RealPlayInputGuidedInstance.cs`（以候选内实际文件名为准）与本票wrapper/options，先把源端开火拆成真实跨帧按下/保持/松开，保留合法冷却/弹夹流程。记录派发次数、枪射击函数进入、扣弹、实生数，不能靠派发计数称6发。
2. Motion按6发/20秒所需采样频率预分配容量或分段写出，避免固定32条截断；主动降采样与实际丢样分开计，不删除完整性判据或无限增长容器。
3. 接真实OnDestruction/生命周期终止，确保停火后有观察尾段；先核实真正寿命、射程和终止触达，不用臆测20秒不足作理由改产品射程。
4. 源端持续改变瞄向、另一端保持不同瞄向，比较初始直飞→制导的同ID路径和原生角度限制，验证只跟射手输入。

### 验证与结算
先本票options，再新候选：
`& .\tests\test_input_guided_owner_aim_native.ps1 -Measurement Motion -Throws 6 -Seconds 20 -ProductPath $ProductPath -Out $Out`
Motion通过后改 `-Measurement Performance -Throws 24 -Seconds 30`、新Out；按原票压力分支记录实际同时飞行数和射手数，若多射手分支仍未接就先补该分支并明确未覆盖，不以单射手直接代验。
发射不足/采样截断/结束没观测先记夹具未完整；真正源/客运动分歧才窄改产品。下一轮仍失败即挂起。

### 依赖与后续
保持原版InputGuided配置、不改为普通追踪弹；跨帧输入可参考#41既有实现，但不要复制其票级验收豁免。
'@
        }
        @{
            Number = 41
            ExpectedCommentId = 3909
            Title = 'Robotech：载体已能生成，修采样而不是再查零发'
            Body = @'
### 当前情况
评论3909：Yari id16已创建12发，gunEnteredFire=true、prefabNull=false、ammoDelta=-2；A11/1、B7/0，唯一已见失败为rowsDropped=723/stateDropped=1011。已不是“枪不能创建”，也无必要再跑Comm4nd0对照。

### 具体执行
1. 仅在 `tests/RealPlayRobotechInstance.cs` 及对应wrapper/options修Motion采样：按真实12发及状态切换频率配置有界容量/分段输出；状态转换不能被只保留首段的环形缓冲覆盖。
2. 三个计数分开：计划抽样、真正丢行、丢状态；保留原有完整性检查。#37的rowsDropped豁免不适用本票，不把stateDropped随手免除。
3. 保留已成功的跨帧脉冲、ClearCooldowns/ClearReloadData和Yari载体，不再将它们写成待证实根因。保留枪函数/prefab/弹夹证据，以防改动导致少射。
4. 重测实际直飞/锁定/反向弯曲、目标及同时间主客曲线。按已批准规则，PeakTrailBones>0不作关闭条件，sprite/material空不能在prefab真实且后续行为成立时单独否决。

### 验证与结算
`& .\tests\test_robotech_lock_countercurve_native.ps1 -Measurement Motion -Missiles 6 -Seconds 20 -ProductPath $ProductPath -Out $Out`
记录请求数与实际12发的区别，不人为改为6发。Motion完整后另跑 `-Measurement Performance -Missiles 32 -Seconds 30`，记录实际负载、搜索和尾迹开销。
现有产品侧正面证据保留，但原生采样修正和Performance未验前不直接关闭；下一轮失败按既有上限挂起。

### 依赖与后续
不换Comm4nd0、不另开同步票、不放宽伤害/锁定行为。结果回填#23/#8；其他票的同类采样问题按各票证据处理，不趁此全仓重构。
'@
        }
        @{
            Number = 42
            ExpectedCommentId = 3887
            Title = 'Tachyon：扩大测试净空，不降低原版远端出生要求'
            Body = @'
### 当前情况
评论3887：40×30场地、中心附近原点的双向净空约23.6，小于本票32，尚未发射。原样重跑不可能解决；不是已复现产品运动失败。

### 具体执行
1. 本方案选择改测试场地，不降低32的需求、不改原版射程/远端出生。由唯一集成者给 `RealPlayProjectileInstanceArena.cs` 增加按用例选择的布局，先用80×40、沿长轴布置作为候选；其他已验用例仍默认40×30。
2. 发射前真实射线/碰撞扫描核双向>=32及两端layout/room一致，边界/墙体仍真实；坐标来自实际生成场地，不靠放宽判据或忽略EnemyBulletBlocker。
3. `RealPlayTachyonInstance.cs` 只适配本场地坐标，观测枪口→原版远端出生的第一可见帧、SpawnVFX、反向飞行及离开原房间结束。初始化远端跳跃本来就是原版语义，不平滑出虚构跨房轨迹。
4. 更新本票options覆盖默认场地不变/本票更大布局/不足净空拒绝；共享改动用#43/#47的离线选择测试兼容核对，不一次起三张原生。

### 验证与结算
`& .\tests\test_tachyon_endpoint_reverse_native.ps1 -Measurement Motion -Throws 6 -Seconds 20 -ProductPath $ProductPath -Out $Out`
Motion通过后 `-Measurement Performance -Throws 24 -Seconds 30`、新Out。两次都固定新布局，记录首帧可见延迟、实际活弹、VFX及全帧分位。
若真实扫描仍不足先判场地未建立；发射之后才按原票出生/运动/结束判断产品。下一轮失败即挂起，不再改小需求凑绿。

### 依赖与后续
这项测试布局实现可被#43/#47选择复用，但各票独立参数、原生和结果；不修改正式关卡资源或其他票已接受场地。
'@
        }
        @{
            Number = 43
            ExpectedCommentId = 3890
            Title = 'Grenade：复用新净空场地，独立核高度与两次落地'
            Body = @'
### 当前情况
评论3890已更正：本票required=28.833，不是#42的32；现40×30场地同样不足，未进入弹跳采样。缺口是夹具几何，不是已证实榴弹同步失败。

### 具体执行
1. 采用#42的按票选择布局方案，只给本票启用足够净空的测试场地；保持本票28.833需求和默认其他场景不变。发射前核实际双向净空、主客layout/room。
2. 修改 `RealPlayGrenadeInstance.cs` 的场地适配和相关options，不改重力、初始高度/速度或碰撞；Source LastVelocity和真实刚体速度分开记录，不把两者硬判相等。
3. Motion完整记录至少两次原生落地反弹、高度/刚体位置、原生末态及主客对应。爆炸/引信是否有来自实际prefab附加组件，不因类名Grenade就自行补一个爆炸过程。
4. 只修真实观察到的高度/表现缺口；净空通过前不盲改产品运动代码。

### 验证与结算
`& .\tests\test_grenade_height_bounce_native.ps1 -Measurement Motion -Throws 6 -Seconds 20 -ProductPath $ProductPath -Out $Out`
Motion通过后 `-Measurement Performance -Throws 24 -Seconds 30`、另建Out，真实不同弹跳相位并存、效果不裁剪。
两次落地没触达记未覆盖，不用更长清关碰运气；只在所需观测窗口确实不足且原因有记录时调整新候选夹具。原生/压力原条件满足才关票。

### 依赖与后续
共享布局改动由一个集成者承担，#43自己仍有独立命令/结果。不能用#42布局选项通过代替本票弹跳通过。
'@
        }
        @{
            Number = 44
            ExpectedCommentId = 3871
            Title = '瞬时单目标：先修证据写出，再验证真实攻击事件'
            Body = @'
### 当前情况
评论3871：`RealPlayInstantSingleInstance.cs` 在同一ObjectRecord约1523/1538两次写oneFrameLife，finally里Dictionary.Add抛ArgumentException，导致本轮证据没有完整落盘；另有输入驱动缺口。不是已证明伤害/VFX产品失败。

### 具体执行
1. 删除同一记录中重复oneFrameLife键，只保留一个真实字段；加窄离线验证，分别用成功/失败状态序列化完整嵌套记录，原错误不被finally的新异常覆盖。
2. 核原生开火跨帧输入；补枪射击函数进入、实生/Move/DieInAir事件以及扣弹。单帧寿命不能靠下一帧活弹枚举作为唯一创建证据。
3. 两个真实敌人分别靠近源端和客端不同瞄点，检查只命中源端选择的一个；逐攻击事件记录目标ID、伤害/击退、瞬时/持续VFX以及退休，不强求瞬时攻击一定有多帧飞行。
4. 源端真实发生而远端缺表现时，沿既有伤害/表现通道定位具体缺口再窄改；不让客机自己重选目标/重算伤害。

### 验证与结算
文件边界为本票Instance、native/options、必要事件观测；先实际序列化离线验证，再：
`& .\tests\test_instant_single_target_native.ps1 -Measurement Motion -Shots 6 -Seconds 20 -ProductPath $ProductPath -Out $Out`
Motion通过后 `-Measurement Performance -Shots 24 -Seconds 30`、新Out，合法射速，负载按攻击事件数/目标/VFX计，不以0在场弹体说无压力。
缺真实事件或证据写出失败仍不能判产品；原票全条件满足才关闭。

### 依赖与后续
保持#45独立：同样瞬时寿命不表示单目标与房间目标集合共用一个通过结果。不得趁此改所有证据写入器。
'@
        }
        @{
            Number = 45
            ExpectedCommentId = 3904
            Title = '房间瞬时攻击：修实际蓄力释放，隔离可选VFX诊断'
            Body = @'
### 当前情况
评论3904：Camera gun481，charged配置，created=0；场地已通过。`RealPlayInstantRoomInstance.cs` 已有Dispatch/AdvanceInstantRoomPulse跨帧状态机，问题不是“完全没跨帧”。DamagedEnemyVFX为空与零创建同时出现，尚未证明因果。

### 具体执行
1. 保留Camera真实载体。沿已有 `DispatchInstantRoom` / `AdvanceInstantRoomPulse` 核按下/保持/释放、实际charge阈值和开火进入；目前只等少数帧的释放条件需与选定chargeProjectiles实际配置对齐。
2. 记录选中模块/变体、配置ChargeTime、实际蓄力与释放帧、枪函数是否进入、prefab是否为空、弹夹变化、Move/销毁事件，先解释created=0，不重复猜冷却或另写一套输入机。
3. 可选DamagedEnemyVFX为空如实记“该引用未配置/该分支未覆盖”，不能造特效、静默当VFX通过，亦不能把夹具自建VFX失败推导为枪不创建。真实必需效果仍按实际配置和原票要求验证。
4. 枪实际创建后固定三只合法敌人，核同房目标集合、每目标伤害次数、闪光/环境效果；配置启用慢速才核进入/保持/退出后LocalTimeScale恢复。

### 验证与结算
`& .\tests\test_instant_room_damage_native.ps1 -Measurement Motion -Shots 6 -Seconds 20 -ProductPath $ProductPath -Out $Out`
成功后 `-Measurement Performance -Shots 24 -Seconds 30`、新Out，以敌人数/攻击数/持续环境VFX为负载。
仍0创建时后续伤害/慢速/表现全部未覆盖，报告夹具/来源层失败；不再用#36的别票口径自动宣布本票产品失败。配置不含某个必需分支时明列缺样本，不擅改关闭条件。

### 依赖与后续
只改本票驱动/记录；不用#44单目标通过替代。正常伤害、充能和效果保持，#17不展开。
'@
        }
        @{
            Number = 46
            ExpectedCommentId = 3885
            Title = 'Raiden：先打通真实探针心跳，再看曲线与排空'
            Body = @'
### 当前情况
评论3885的两次STARTUP_NO_FRAME_HEARTBEAT都发生在探针启动阶段；游戏日志有帧而RAIDEN业务行是0。只能确认游戏已跑、探针尚未建立，不能归因为光束产品同步失败。

### 具体执行
1. 核本票候选实际包含的 `RealPlayRaidenBeamInstance.cs`、runner编译源表、Probe安装调用和Update观察调用；沿安装→首个Update心跳逐点保留原始日志，找第一个抛错/未接通位置。
2. 只修证实的启动/hook兼容问题，不能手写假心跳或放宽启动检查继续跑。若失败仍在首帧之前，停止，不加长秒数重复同一启动。
3. 同文件静态已见 `raidenSourcePeak` 只增不减却被用作==0排空判断；用窄离线正反例核后改为当前存活数与峰值分开。它尚未被本次原生触达，不写成旧启动失败根因。
4. 心跳建立后，三目标原生连续光束：核连接顺序、真实伤害、一个目标正常死亡后的路径更新、贝塞尔完整曲线/UV、停火后销毁与网格通道清除。

### 验证与结算
启动与当前/峰值离线核验后：
`& .\tests\test_raiden_multitarget_beam_native.ps1 -Measurement Motion -Beams 3 -Seconds 20 -ProductPath $ProductPath -Out $Out`
Motion完整后 `-Measurement Performance -Beams 12 -Seconds 30`、新Out，记录实际目标、骨点/顶点/分片数量和帧分位，不削减曲线细节。
没有RAIDEN实际样本仍未覆盖全部关闭条件；成功启动不是光束通过。下一候选仍失败即挂起。

### 依赖与后续
只改本票及确实缺的共享接线；Beam走已有网格通道，不误拿普通弹worldId当唯一存在证据。停火退休结果回填#11。
'@
        }
        @{
            Number = 47
            ExpectedCommentId = 3892
            Title = 'BlackHole：解决31单位净空后验证引力与后处理'
            Body = @'
### 当前情况
评论3892更正required=31，不是32；现40×30场地上界约23.6，未取得有效黑洞样本。根精灵、网格通道存在不能证明后处理/引力/吞弹已经同步。

### 具体执行
1. 采用#42的按用例选择场地，保持本票31需求及非协同原版基础黑洞配置；发射前真实扫描确认净空、两端房间/布局一致，不削短影响半径或关闭碰撞。
2. `RealPlayBlackHoleInstance.cs` 固定来弹、一只普通敌人和可追踪碎片，分别记Intro/Core/Outro、拉扯、中心吞弹、实际伤害、屏幕扭曲及退场注销render pass。
3. 被吸弹从BulletScript控制转自由运动时，以源端真实状态为准；不让展示端重复物理/伤害，也不把正确控制切换一概算网络瞬移。
4. 若效果仅源端存在，分清独立区域生产、后处理消费和生命周期的具体缺口后窄改，不能先用一颗放大根精灵代替。

### 验证与结算
`& .\tests\test_black_hole_base_field_native.ps1 -Measurement Motion -Fields 6 -Seconds 20 -ProductPath $ProductPath -Out $Out`
Motion后 `-Measurement Performance -Fields 12 -Seconds 30`、新Out；把来弹/刚体/碎片的固定数量写入场景和结果，按实际负载分档，不只报Fields参数。
缺引力、吞弹或扭曲的真实证据就列未覆盖，不因无异常日志直接关。原票原生/压力全满足才关票。

### 依赖与后续
只借#42布局实现，不借其验收结论；基础黑洞不自动扩展协同门户/行星吞噬，避免重开低优先级链式边界。
'@
        }
        @{
            Number = 48
            ExpectedCommentId = 3877
            Title = '尾迹区域：先锁实发蓄力变体，再核玩家通道和区域消费'
            Body = @'
### 当前情况
评论3877：A六发、42个区域已有delay/query/despawn链路，但实发charge变体与绑定不符；B没有源ID/区域，原因未定。已有蓄力选择辅助和跨帧脉冲，不应全重写。

### 具体执行
1. 在 `RealPlayTrailZoneInstance.cs` 沿现有charge选择，记录selectedChargeTime、nextChargeTime、实际蓄力、释放时刻、引擎实发prefab。修绑定/释放，使实际变体与所选原版模块一致；不能只改期望字符串迎合错发。
2. 对B先按真实玩家源ID/teammateShots核是否读错通道，再核区域的独立生成/消费。源ID读错修夹具；源ID存在而独立区域缺失才定位对应产品表现入口，不能混成一个“不同步”。
3. 固定目标在delay前及query时的位置，核每区域一次重叠查询/伤害及可选FireEffect；additionalDestroyTime后正常Despawn。不是每帧持续伤害，不让客机重演伤害。
4. 保留源弹退出后仍活跃区域的真实剩余寿命，独立观察区域结束；不把源弹一死就清所有区域当通过。

### 验证与结算
`& .\tests\test_trail_zone_delayed_hit_native.ps1 -Measurement Motion -Throws 6 -Seconds 20 -ProductPath $ProductPath -Out $Out`
Motion后 `-Measurement Performance -Throws 24 -Seconds 30`、新Out，固定真实SpawnPeriod，记录源弹数、区域创建/活跃峰值/退休、全帧性能。
源端42条链路是已有正面证据，但不代替B及正确变体；只有两端关联、真实伤害/效果、区域生命周期和压力原条件完整才关闭。

### 依赖与后续
只改本票既有驱动和证实缺失的区域消费，不拿TrailController网格尾迹当ProjectileTrailDamageZone实体；退休结果回填#11，压力回填#23/#8。
'@
        }
    )
}
