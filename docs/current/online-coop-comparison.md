# 两款《挺进地牢》联机 Mod 怎么选，哪些机制值得借鉴 · #3421

**结论：两者最大的分歧是“远端队友究竟是什么”，不是谁的版本号更大。** ouya 把远端队友拆成位置、表现、命中申请、物品效果和资源归属等不同信息；Hero 让游戏在本机也操纵一个远端角色，尽可能沿用原版合作逻辑。前者更容易做分房战斗、个人奖励和复杂副作用，代价是必须持续维护很多专用路径。后者让原版逻辑替作者做更多事，入门和续局体验突出，代价是各机重跑的游戏逻辑不一定得出相同结果。

## 读法与基线

截至 2026-12-23。以下以公开 GitHub 主分支固定提交为准，不拿开发分支、旧下载或本地独有功能参赛。

| 简称 | 公开版本与源码 | 核对要点 |
|---|---|---|
| A · ouya-1 | [etg-multiplayer-mod v0.412.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.412.0)（12-23），[公开 main `7ec15e425`][A] | 标签 `af566ac70` 到该 main 的 `src`、`native` 无变化，后续补说明和公开实验室。产品源码与本仓 `8f58a3ec9` 同树；玩法 wire 255，兼容代 412。 |
| B · Hero88go | [GungeonOnlineCoOpMod v1.2.24](https://github.com/Hero88go/GungeonOnlineCoOpMod/releases/tag/v1.2.24)（12-12），[公开 main `ceaf71c`][B] | 标签与 main 一致，插件声明 1.2.24，握手协议 4。仓库简介、徽章、早期段落、FAQ 口径不一，以配置、菜单、分席及实际使用点为准。 |

这是**源码与公开证据评估**，不是运行排行榜。下文的常量是配置或代码分支，不是帧率、成功率或实际带宽。风险是可用场景验证的推断，不是已复现故障。两边没有同硬件、同局面、同网络的可比实测。本轮未构建、启动游戏、跑产品测试、部署或使用 WINDOW；未评价第三方整包的运行安全性。交叉核了公开版本、源码调用点与语法统计；独立复核代理因限流未完成，不算独立验收。补充的本仓问题记录与公开源码分开标识。

**定位约定**：A 路径相对 `src/`，文件名省略 `EtgMultiplayer` 前缀和 `.cs`，`业务/` 指 `Gameplay/ItemsAndOther/`，`战斗/` 指 `Gameplay/Combat/`；B 路径相对 `src/GungeonOnline/`，省略 `.cs`。数字为固定版本起始行。蓝色链接直达关键源码。

## 先按实际玩法选

| 你们怎么打 | 首选试用 | 决定性差异与代价 |
|---|---|---|
| 两名好友一起推图，想保留原版共用商店、共同分钱和开战拉人 | B 的 Classic | 远端是真正跑原版动作的角色，默认共享钱和钥匙；仍需核对客机命中、主动道具和门锁。 |
| 3–4 人各自开路、同时处理不同房间，想减少抢装备 | A | 普通房为多房激活设计，个人战利品、独立商店抽取、分槽归属更深入。Boss、换层、特殊场景仍有团队约束。 |
| 5–8 人聚会 | 只有 B 提供现成入口 | 能配到八人，不能保证八人全程可靠。要接受 HUD、难度、旧双人逻辑和上行压力的实验风险。 |
| 一局分几晚，房主可能崩溃，希望尽量保住当前层 | B | 有层内进度和三手动槽；不是战斗帧存档。A 的同局断线回席不能等同房主进程重启后的恢复。 |
| 多家商店、不同操作系统、不会转发端口 | 先试 B | 有公网端点发现、协助打洞、Steam 回退及跨系统版本匹配；不保证所有 NAT、商店与加载器组合。 |
| Windows Steam 公开房、Steam Sockets、LAN 与 Steam 共存 | A | 有房间目录、原生桥和按连接分流；要维护桥及兼容代。B 也有混合收包，不是只能二选一。 |
| 两边都装大量其他 Mod | 不预选胜者 | 先查实际组合。B 改 IL 的位置少；A 对外部物品身份、影枪和恢复有更细的协议。两种优势不能互相替代。 |

## 1. 权威模型与输入：一枪打出去，究竟是谁说了算？

| 事件 | A：分域复制 | B：玩家输入重放 + 世界复制 |
|---|---|---|
| 自己走位、瞄准、翻滚 | 本机真玩家先动；按序列和源时间发送姿态，队友侧更新影子、枪和表现。部分影子也有 `PlayerController`，但不等于让完整的远端玩家自由驱动本地世界。 | 每台机器把自己映射为原生 0 号，其他槽创建 `PlayerController` 和虚拟输入设备。轮询前供给远端帧，轮询后立即采本地。 |
| 客机射中敌人 | 射手本地接触可产生带敌人 ID、伤害等信息的请求；主机查身份、目标、楼层、序号与适用状态，预算不足可排队，落原生伤害并答复实际结果。**不是主机按输入重新验算整条弹道。** | 房主机器上远端角色开出的那一发决定伤敌。客机的敌人副本拒绝本地伤害，自己射中的画面可先闪白，再抑制重复闪光。**闪白不等于主机已扣血。** |
| 敌弹打到自己 | 本机观察真实掉血、掉甲和接触，再上报生命与接触信息。 | 拥有者判自己的受击，其他机不让远端角色重复挨本机碰撞，主机接收伤害报告并对齐生命。 |
| 门、敌人 AI、重要交互 | 房主处理共享结果；本地物品、钱包、镜头并非要求逐字段一致。 | 常规层主机决定敌人和共享世界；玩家位置、受击、空响弹、过去关存在明确例外。 |

**举例**：高延迟时，射手刚好打中横移的敌人。A 倾向保留射手看到的那次接触，但主机收到时目标可能已死、变形或换层；需要去重、拒绝与反馈。B 可以立刻给射手手感，但主机的远端角色稍晚开枪，随机散射、瞄准或目标位置不同就可能打空。前者更依赖命中请求的可信程度，后者更依赖输入重放的一致性。两者都是混合权威，不是整局回滚、确定性锁步或零延迟，也都不应当作面向不可信玩家的严格服务器裁决。

B 不是简单“只传按键”。每包带最近最多 8 帧、位置、时刻、移动代次、状态和瞄准，按序去重，到期合并，迟到时估算当前位置。`InputSync:71` 的默认抖动系数是 **0**，自动模式公式在未覆盖参数时落到 **4 ms 下限**，不能按旧说明理解为默认根据抖动大幅加缓冲。`PlayerSync.Place` 用拥有者位置安放副本，房主强制位移有独立代次；房主位置快照主要做误差统计和静默副本兜底，不是每帧把玩家拉回。A 的 `SendRateHz=60` 是状态调度默认值，不是把整局化为 60 Hz 输入锁步。

证据：A [主机命中处理][Ahit]、`战斗/Combat:1319,1413,1955,2195`、`Session/ModNetworkHeartbeat:677,792`、`Presentation/ShadowPlayer:485,1829,2229`、`业务/Coop/Vitals:282,506`。B [输入帧][Binput]、[位置放置][Bplace]、`Input/InputPump:20`、`Game/PlayerSlots:46,103`、`Replication/WorldSync:190`、`HitFlash:35`、`VitalsSync:80,131,343`。

## 2. 弹幕、光束、拖尾与地面效果

| 路径 | A | B |
|---|---|---|
| 敌弹出生与运动 | 模板/描述、来源时间、出生、纠偏、结束和副本生命周期分开。对普通弹，按活跃数量 ≤60、61–140、>140 设置最小纠偏间隔 32.9、50、66 ms；另看速度、角度、外观和预测误差。特定可反射弹另有更积极分支。 | 对能打玩家、非玩家拥有的普通弹，主机发模板键、位置、速度、拥有者和 ID；客机去掉子弹脚本、加速度曲线等，以速度推进。主机每帧比较直线预测，偏差达到 0.15 世界单位发纠偏。光束、天降火箭等另走表现路径。 |
| 平滑和碰撞 | 8 点位置历史，常规展示延迟目标 55 ms，有限外推与纠偏限幅。还有独立绘制平滑，弹体偏移专门限制到 0.125 单位。 | 收到纠偏立即更新位置、刚体和速度，绘制层缓和跳变，通用小跳阈值 1.5 单位。模板找不到时会尝试已知其他模板，可能形状不符；没有可用模板则放弃该副本。 |
| 队友枪弹 | 既有影枪表现，也有射手捕获真实弹种、发弹/结束批次、主机转发、归属与回收；特殊束末端有绑定，反射有申请和交接。不能用一种消息数量当总发数。 | 普通射击更多依靠各端重跑角色、枪和输入。直观、通用，但射速、蓄力、随机弹种、同伴触发若不同，不能靠敌弹纠偏还原所有友弹。 |
| Goop、激光和特效 | 地面操作、分块基线、修复水位、分帧安装，区分特效和共享结果；对长局、迟入与地面叠加更有针对性。 | `LookSync` 已覆盖敌方激光开关/方向、火箭、石化、地面增删、点燃、冰冻、导电和部分子部件。不是“只同步坐标”，但不能从这些操作推导出任意时刻整张地面都相同。 |

**哪种更好？** 长直线弹对 B 很友好，一次出生后很少需要改速度；急转、回旋、密集曲线会频繁偏离，B 的生、改、灭都走可靠有序事件，弱网时旧纠偏可能排在新事件前。A 更能分别控制精度和预算，但延迟展示、积压、对象池复用、切房和射手换绑都会形成新的误差来源。两边都有渲染平滑，不能靠视频看起来顺滑判碰撞正确。55 ms、0.15 和 0.125 分别是时间目标、发包误差阈值与绘制偏移限制，**不是同一个指标**。

证据：A [密度策略][Acorr]、[副本采样][Arep]、`战斗/ProjectileNativeCapture:786`、`ProjectileMotion:7,521`、`ProjectileReplicaLifecycle:1045`、`PlayerShots:1327,1769`、`业务/Weapons/PlayerShotProduction:19,1481`、`业务/Runtime/DrawSmoothing:18`、`Presentation/BeamImpact:55`、`业务/Goop/GoopBaseline:123,2709`。B [敌弹预测和纠偏][Bproj]、`Replication/ProjectileSync:55,150,221,274,335`、`LookSync:40,173`、`DrawSmoothing:17,24`。

## 3. 世界生成：传最终布局，还是传生成条件？

- **A 传结果。** 在受接管的 `GenerateDungeonLayoutDeferred` 路径，房主记录布局，连同生成上下文分片发送；客机从 `DL:1` 解码房间、出口等引用并跳过本地布局生成。缺必要布局时拒绝在本地猜一张。减少不同存档、随机消费顺序和生成分支带来的几何差异，代价是序列化、传输、等待和新增字段适配。布局编码有 700,000 字节上限，不是每层固定发送这么多。地面物品、敌人、动态房间仍须另行同步。
- **B 传条件再核对。** 每层按种子和层号重新播种，`GenContext` 还同步生成所读的进度、诅咒、协同和流程修饰等信息；故障宝箱等特殊流会传 `InjectedFlowPath`。各机运行自己的生成器，完工后 `LayoutPart` 取房间数和布局指纹比较，后者含房间位置、尺寸和名称。日志虽还列敌人、箱子、掉落，**不是全部参与布局准入**。不匹配时客机离开回前厅，而不是热修成主机地图。

若额外 Mod 在客机多消费一次随机数，A 有机会继续使用主机几何，但不理解的新房间组件照样可能坏；B 更少绑定布局内部结构，但生成分歧会直接中止客机本次进入。不能断言 A 所有地图都稳，也不能把 B 说成只发一颗种子。

证据：A [生成器替换][Alayout]、`业务/Traversal/GenerationAuthority:205,327,398`；B [布局检查][Blayout]、`Game/RunSync:304,343,790`、`Game/GenContext:50,153,281`。

## 4. 敌人、Boss 与难度

常规地牢两边都把敌方 AI 的主要决定放在主机。更值得问的是：如何让没有决策权的副本看起来、碰起来像同一只怪？

- **A 按用途拆。** 选择应发布的敌人时看视口、醒着的房间和可见性；加载或归属未明时偏向发送。位置、绝对血量与上限、状态和受击闪光、子动画、枪姿、形态与死亡表现分路处理。血量约 0.1 s 采样，1 s 周期快照；能纠正已绑定对象的读数，不能凭血量凭空造出缺失对象。对于多部件 Boss、变身、死亡后仍要演出的对象更有发挥空间，代价是跨通道顺序、迟到和清理更难。
- **B 以精简副本为中心。** 可靠事件管理出生、死亡、伤害、封门等；把副本 AI、射手、重复掉落等关掉。变更快照包含位置、速度、动画片段、标志、枪角、单字节血量比例等，静止对象约半秒刷新，位置外推上限 100 ms。`LookSync` 补充特殊部件。通用敌人的路径短，但主动画片段一致不能证明所有子节点、材质、碰撞盒或脚本阶段一致。
- **难度不是原版数值的简单平移。** A 普通预设启用按人数缩放，对适用敌人 2/3/4 人血量因子为 1.15/1.35/1.50，Boss DPS 上限因子为 1.35/1.70/2.00；另有困难、地狱和自定义规则，涉及精英、黑化、攻击间隔、救援与奖励。B 默认合作敌血系数为 1.25/1.50/1.75，4 人及以上用同一项，可调。这些是不同原版计算路径上的参数，不代表最终击杀耗时，更不能说八人难度已平衡。

证据：A `战斗/EnemyScope:67`、[血量复制][Ahp]、`战斗/EnemyStatus:504,733`、`Presentation/EnemyChildPose:34,195`、`战斗/BossDeathView`、[难度规则][Adiff]、`Session/DifficultyScaling:493`。B [敌人快照][Bworld]、`Replication/WorldSync:993,1047`、`Session/NetConfig:15,46`、`Game/PlayerSlots:165`。

## 5. 主动道具与空响弹：按钮、持有、效果是三件事

**A** 为受管道具定义效果类别，例如复活、钻机、轰击、液体、范围控制、房间目标。客机请求携带道具、序号、类别及必要位置；主机记录结果、重发未确认答复。相同请求重发不能重复执行；`Deferred` 表示尚未受理，`Indeterminate` 表示无法确证，不能当明确拒绝任意退款或重放。持续护盾、奶酪等还有结束请求。空响弹另带作用范围、发起人、重试与确认。适合需要一方拍板的全队效果，但每个新机制都得确认是否能复用已有路径，**并非所有主动都走这一套**。

**B** 的 `UseItem`、切换、丢弃通过虚拟输入给原生游戏，库存同步会对齐主动、被动的物品 ID。这样普通本地增益有机会无需专用协议就生效，但持有相同 ID 并不说明冷却、次数、二段引爆、选中目标或召唤物生命周期相同。空响弹是有价值的反例：B 已从单纯按键重放改成以实际消耗为准，由拥有者可靠通告，别端在对应角色上执行，避免按键合并造成漏清弹。不要把这个改进外推成所有主动都有相同结果确认。

**鉴别场景**：客机按下二段 C4 后立刻掉线，观察谁扣次数、哪一层爆炸、重连后会不会再炸；换成自回血、护盾结束、钻机生成房间各测一次。只看背包图标或激活特效都不够。

证据：A [受管效果][Aactive]、`业务/Items/ActiveEffectAuthority:153,417,434`、`Networking/ActiveEffectProtocol:727`、`业务/Weapons/Blanks:986,1057,1084`；B `Input/InputFrame:16`、`Input/NetBindings:24`、`Replication/InventorySync:70,150`、[空响弹例外][Bblank]。

## 6. 一致性校验与修复

**B 有直接、易懂的漂移报警器。** 常规地牢有就绪客机时，主机约每秒发一次摘要。它不是每秒对整张地图计算一个哈希，也不是每次不同立刻重置。

| 实际比较 | 能抓到什么 | 容易漏掉或需要排除什么 |
|---|---|---|
| 存活敌人 ID 排序后的数量和 FNV 值、封锁房间列表 | 多怪、少怪、门封错 | 同 ID 的生命、状态、坐标、动画和弹幕不在这个敌人摘要里。 |
| 开启箱子的个数 | 两端开启总数不同 | A 箱开 B 箱关与 A 箱关 B 箱开，计数仍相同。地上东西和货架并非逐件比。 |
| 每槽血、甲、钱、钥匙、空响弹、排序后的装备 ID、粗位置 | 长时间玩家状态或装备集合分歧 | 不算精确弹药、主动冷却、装备顺序；有待确认受伤、幽灵、矿车、跌落等排除或容差。位置阈值含 RTT 项。 |

连续两次检查有问题才请求修复，不要求两次为同一差异；间断有宽限，请求有 3 s 节流，过去关不走这条路径。主机重发世界、存活集合、物品、商店，促使背包与生命重发。**触发检测的集合与重发覆盖的集合不同**。例如新客机就绪时 `WorldSync:755` 有 `ProjectileSync.SendAllTo`，而 `Checksum.HostResync` 调用的 `WorldSync.ResendWorld:597` 重送翻桌、活怪和封房，并非每次纠偏都重建全部在飞弹。补发后还要看差异是否消失，不能把重发次数记成修复次数。

**A 主要按业务纠偏。** 生成布局、房间状态、敌人生命、死亡终态、个人拾取、收入提交、地面基线和恢复就绪各自有判据。相同的 1 Hz 心跳不是 B 的状态摘要。优点是不把按视野筛选的敌人、个人掉落、独立货架和影子角色误判成漂移；不足是跨域缺少一个像 B 那样容易解释的“这一局为什么不一致”的统一视图，某域漏修不一定被别域发现。

**最值得借鉴的是诊断闭环，不是整图重发。** 例如只对同一楼层、同一参与者、同一已完成版本的收入确认与本地已应用进度做比较，区分尚在途、未就绪、已拒绝、已落账但未持久化。再决定是否调用已有补基线流程，而不是把全员钱包改成同一个数。

证据：B [摘要和条件][Bcheck]、`Replication/Checksum:40,59,139,182,229,239`、`WorldSync:597`；A `Session/ModNetworkHeartbeat:811,829`、`战斗/ModEnemyLifecycle:1330,1388`、`业务/Economy/Income:240`、`业务/Goop/GoopReplayApply:71`，本仓另见 [#3417 分域审查](network-il-roi.md)。

## 7. 玩家离线、热加入和房主崩溃

| 故障 | A | B |
|---|---|---|
| 客机掉线，房主仍在 | 已开局按参与者保留座位，默认继续，可选暂停等指定队友。恢复握手、楼层、相关基线和就绪状态分开。 | `AwayGuard` 默认暂停等人，房主可选继续。按 `PlayerId` 记住原槽，槽空时优先复用，否则找空位。`FreeSlot` 看在线连接，不能等同 A 的整局身份保座。 |
| 从没参加过本局的新朋友 | 在允许的正常场景检查空位和战斗；战斗或 Boss 房可先以零死亡幽灵等待，清房后恢复，另有按楼层补给。过去、方舟、拳赛、转层和结算等场景有限制。 | 也有中途加入：`PeerJoined` 不只处理旧人，在局内发送 `SendRejoin`，换层中延后；同层回来主动请求重同步。不能据此推定与 A 有同样的观战、补偿和特殊场景政策。 |
| 房主进程结束，重开游戏 | 以有效**楼层边界**检查点恢复。过层有安静条件和屏障，保存玩家、库存、上下文等；继续时有身份和代次处理，特定过去关跳过。不能承诺回到刚打掉半管血的 Boss。 | 每层开始后、约每分钟、击败 Boss、队友掉线等时机保存，另有三手动槽和给客机的备份副本。依种子重建楼层，回填已探索/清空房、箱子、物品、剩余商店、角色位置等。Boss 已败且层号小于 5 时有推进下一层分支。 |

**B 的层内恢复是真优势，但有边界。** `RunBackup.Capture` 从本机主角取一组钱和钥匙，玩家快照另外存枪弹、道具、血甲和空响弹。`RestoreHost` 也只看到这组钱钥匙回填，故关闭共享钱包后各人的独立余额是否能无损恢复值得专测。它也没有把每颗飞行弹、所有协程、每个敌人的半程状态完整序列化。客机拿到文件不等于房主实时迁移。两边都不宜宣传“永不丢档”。

证据：A [保座][Aseat]、[热加入][Ajoin]、`Session/RecoveryReadiness:178`、`Session/CheckpointTransfer:217,331,503`、`World/Floors:761`、`业务/Coop/HostContinuation:253,292,369,941`。B [掉线处理][Baway]、`Net/NetNode:210,236`、`Session/OnlineMenu:309,318`、[存档][Bsave]、`Session/RunBackup:225,347,384,412`、[层内进度][Bfloor]。

## 8. 网络传输、穿透与跨平台

| 维度 | A | B |
|---|---|---|
| IP 直连 | 默认 UDP 7777；适合同一 LAN、虚拟局域网、已有公网映射。不需要 Steam 房间服务。 | 默认 UDP 47624，支持直输端点。用 STUN 发现外部端点，编码成邀请码，默认尝试 UPnP 映射。 |
| 外网会合 | Steam 提供另一条联网路径。没有把手输公网 IP 当自动打洞。 | `Knock` 经外部 HTTP 服务交换连通信息，协助双方发探测包；还有手工回复码，条件满足时转 Steam。邀请码是地址的编码，不是独立的访问密码。 |
| Steam | 默认 SteamNetworkingSockets，支持好友房、公开房；旧 P2P 是显式兼容选项，限好友房。Hybrid 主机按连接来源组合 UDP/Steam。 | `SteamNetworking.SendP2PPacket` 走不可靠包，自行处理可靠性；大厅按好友房创建。可组合 UDP 和 Steam socket；不是只有 A 能同时接两种传输。 |
| 可靠性 | 分业务区分状态快照、版本、确认、重发、基线；接收端有预算与优先级。状态细，但每种消息都要想清楚丢失、过期和恢复。 | `Connection` 抽象统一数据报、序号、确认位图、可靠有序流、分片和自适应重传。通用层容易独立测试；不同可靠业务共用顺序，缺片或积压可能互相拖延。 |
| 玩家间直达 | 常规队友射弹等经主机中转，集中做归属和过滤。 | `PeerLanes` 额外直发客机输入，同时保留房主转发，先到的序号生效。可能少一跳，但增加流量和端点暴露；**世界裁决没有去中心化**。 |
| 超时 | 普通同伴 8 s、加载路径 30 s、Steam Sockets 建连另有 20 s 和停顿处理。 | `NetNode` 已连接静默默认 20 s，本机长停顿有补偿；连接尝试、自动再试、等待掉线队友不是同一个计时器。 |

**跨商店、跨系统、跨网络是三件事。** B 明示 Steam/GOG/Epic，可经 UDP；1.2.24 的 `SameGame` 接受文件标识相同或非空游戏版本号相同，仍检查协议和 Mod 版本。确实移除了 Mac、Linux、Windows 同版本异构文件的一个握手障碍。Windows 安装器、原生 Mac/Linux 加载器、Proton 和 Steam 好友邀请并不是同一验证矩阵。A 的 UDP 不以 Steam 房间为前提，但官方主要路径有 Windows x64 原生 Steam 桥；不能据此说非 Steam 必然不行，也不能承诺三平台原生互通。两边都没有证明游戏主机版与 PC 跨端联机。

**公网可用性**：B 减少用户手工配置，比只做短码更完整。但 STUN 能取得地址不等于双方必然可达，`Knock` 是会合服务而非转发游戏包的通用中继。严格 NAT、运营商限制、外部服务不可用仍会影响结果。希望少向外部暴露地址的玩家还应知道：直接连接、第三方会合、局内报告发送是三种不同的数据流。A 的局域网模式更直接，Steam 转发也不等于非 Steam 的通用中继。

证据：A [混合传输][Anet]、`Networking/SteamBridge:238,667`、`Networking/UdpTransport:18`、`Session/Session:176`、`native/steamnet_bridge/src/etgm_steam_api_loader.h:23`、[A 安装与联网][Aread]。B [开房与打洞][Bnet]、[会合服务][Bknock]、`Net/Stun:88`、[链路实现][Bconn]、[握手][Bhand]、`Session/SteamTransport:82,159`、`Session/PeerLanes:84,133`、`Session/NetConfig:44,49`。

## 9. 多人槽位与 N 人扩展

**A 的四人是跨业务契约。** `MaxPeers=3` 加房主，身份保座、房间与战斗掩码、血量储存、拳赛、难度人数上限和检查点都能找到对应限制。好处是能针对四槽明确处理复活、迟入、奖励与旧槽替换。代价是扩到五人以上需要先区分槽号、人数、席位身份和消息字段，不是把常量改成 7；还要检查 UI、分包与带宽、历史存档和版本准入。

**B 的八人有真实接线。** `SetCount` 在 2–8 循环，默认 2，主机用该值建网和选空位。`IdForSlot` 将本地席位与主机的游戏编号互换，`CreateRemote` 创建控制器；`Game/NPlayers` 改角色序列、存活轮询、复活箱、房间存在性、属性、HUD 和集合。配置注释称 2–4 支持、5–8 实验；README 的多人段落将 3–8 均列实验。保守理解为**双人是主要体验，三四人确有实现但应验证，五到八人明确实验**。不能反过来按旧段落判它只能双人。

数量上限不代表扩展质量。B 仍要给只认识 `SecondaryPlayer` 的原版代码挑一个替身，不保证每件道具和每个第三方脚本都遍历所有队友。A 的影子减少部分重跑副作用，原版找另一玩家的地方却常常要自己补适配。若每个客机都向其余客机直送一份输入，理想全连通时 4 人有 6 条有向客机路径，8 人有 42 条，**只算额外直送路径**；实际能否连通、带宽占比和每条负担要测。

证据：A [协议上限][Amax]、`Networking/HeartStorageWire:71`、`Networking/MinigameAuthorityWire:156`、`Session/DifficultyRules:208`、`Session/HostCheckpointState:465`；B [菜单真实上限][Bslots]、[创建远端角色][Bplayers]、`Session/NetConfig:45`、`Net/NetNode:236`、`Game/NPlayers/PlayerListPatches:27`、`DeathRevivePatches:65`、`StatsPatches:70`、`HudPatches:94`、[README 多人段落][Bread]。

## 10. 独立镜头、分房与演出隔离

- **A 的优势是普通房可以分别推进。** 房主合并本机与远端所在房，维护占用、唤醒和邻房集合，分席补入房事件、触发区、清场和房门状态。部分目标选择按同房、生存和隐身筛选。一个人在商店，另一个人在远处开战，不应因主机看不到房间而停模拟。代价是异房 AI、魅惑、空响弹、机关、音效和镜头都要辨认所属房间。Boss 门有集合、落点、确认与开场流程，电梯需要集合；不是任意房间、任意时间都能各走各的。
- **B 把战斗约束做成房主玩法选择。** Classic 默认按原版思路拉人，普通房门给队友走入的宽限默认 6 s、可调 0–30 s；Explore 不做同样的自动拉人。两个公开模式仍启用 `SecondFightLock`，普通战斗封房时限制其他符合条件的未清场房。它会跳过已有玩家的房间、Boss 和部分特殊门，所以不是数学上绝无两战；也不能把源码留有 `style != 2` 写成菜单已有第三种自由开战。`CombatDoorEntry` 另处理队友进入已封普通战斗房。
- **演出各有分工。** B 使用独立跟随、镜头边界豁免、远端对话的 UI/镜头抑制和回答同步，能保留本地合作的仪式感。A 有个人暂停、图鉴、按房表现、镜头缩放占用与归还、Boss 静默触发及死亡镜头等专用路径。单独镜头不等于可以独立推进时间：暂停菜单、子弹时间、Boss 演出和断线冻结必须分别检验。

证据：A [占房与唤醒][Arooms]、`World/Rooms:618,676,1116`、`业务/Enemies/BossRoomTargeting:26`、`战斗/BossAssembly:889,1036`、`World/Exits:421`、`World/RoomPresentation:181`、`业务/UI/PersonalPause:24`；B [第二战斗限制][Block]、`Game/DoorGrace:38`、`Game/CombatDoorEntry:16`、`Session/OnlineMenu:774`、`Camera/IndependentCamera:16`、`Game/PresentationGate:40`、`Game/ConversationSync:175`、`Game/PauseScope:27`。

## 11. 掉落、背包、商店与经济

| 情景 | A | B |
|---|---|---|
| 捡到一枚普通钱 | 房主发布累计收入和提交序号，各自钱包只加尚未应用的增量；花钱后余额可以不同。钱包掉出的个人返还另走归属，不再重复发全队收入。 | 默认沿用共享弹壳与钥匙，可关 `SharedMoney` 改成独立钱包。主机同步钱包与生命；两种玩法都要测恢复。 |
| 开箱、捡枪 | 支持个人奖励抽取、归属、共享物、申领距离和已领状态；有晚入补发。**不是每件物品都复制 N 份。** | 由主机维护共享地面对象。客机发交互申请，主机对可用对象执行拾取/开箱，再通知角色和世界。更接近原版稀缺分配。 |
| 开锁 | **普通钥匙是共享的。** 当前策略恒启用、初始团队 1 把；普通钥匙和铁钥匙纳入，鼠钥匙、牢笼钥匙排除。开箱、神龛、商店等有预留与结算。旧公开合作说明的“各自独立钥匙”不能代替源码。 | 默认随共享钱包，关闭共享时拆分。交互仍由房主决定，不因各有钱袋而生成个人货架。 |
| 两人都想买同一格 | 商店初始化按席位、身份、位置等扰动随机状态，再恢复随机源；有个人库存/店铺恢复，也有 Bello 对开枪等反应的共享传播。货架不同可能是设计。 | 主机复制货架、价格和售出信息，买或偷发请求，把交互交回主机的 `ShopItemController.Interact`。共享货架更易理解，也更需要处理抢购顺序。 |
| 装备变化 | 拾取事务、持有状态、主动效果、远端表现、重连时恢复装备分工处理；能区分一次性授予与长期持有，排错跨度大。 | 约每 0.25 s 检查主机各槽装备，有变化发列表；枪含弹药，主被动按 ID 校正。对**自己的弹药**有容差，不是每次都覆写；同 ID 多实例、叠层或自定义内部状态需要另外验证。 |

两者改变的首先是**资源分配规则**。A 减少“掉一把好枪该给谁”的争执，也会改变成长速度、购买力和救援价值；B 更像一起管理一支队伍的资源。同样清掉十个房间，背包和余额不应跨 Mod 对齐。比较公平性要分别核对各自承诺的规则：该拿的人拿到、只扣一次、不该发的不发、断线后仍守恒。

证据：A [累计收入][Aincome]、`业务/Economy/CurrencyClaims:687,704,920`、[共享钥匙][Akeys]、`业务/Loot/SharedKeys:120,456`、[个人掉落][Aloot]、`业务/Loot/Pickups:1061`、[商店抽取][Ashop]、`业务/Economy/BelloReaction:281,356`。B [钱包][Bmoney]、`Replication/PickupSync:116,416,457`、`ShopSync:77,156`、[库存对齐][Bbag]。

## 12. 特殊关卡与长局边缘

| 场景 | 对照与玩家影响 |
|---|---|
| 角色过去关 | A 有方舟前装备快照、持枪人队列、轮流进入下一过去关，以及教徒决斗和飞行员专项。B 在过去关让每台机器运行本地关卡，把脚本的主角映射给被选中的拥有者，按拥有者的 Boss 死亡推进结局；普通世界、弹幕与周期摘要不照常运行。B 减少替换剧情对象的风险，代价是中间战斗不一定同态。 |
| 资源鼠拳赛 | 两者都不是全队抢一个拳手。A 汇总各槽结果，团队钥匙取最佳记录并封顶，同钥匙数优先胜场，按规则合并奖池，不是每人钥匙简单相加。B 客机也能打自己的拳赛，但钥匙和掉落取房主一场，规则简单，队友打得更好未必改变奖品。 |
| 矿车、异常楼层、特殊房 | A 有按房间的矿车席位协调、钻机房、纹章、Boss Rush 等专项。B 有乘车者报告和车体同步、故障宝箱特殊流与重进、彩虹箱和合作复活等路径。存在专项不等于全流程通过；需核交互后退场、跨层和断线，而不只核“进得去”。 |
| 死亡与局外进度 | B 为 N 人改写存活判断、开复活箱和 Boss 复活，另有 `StatSync`。A 对复活、幽灵、克隆、枪魂、顺序过去关、终局结算分开处理。是否正确发成就、是否改写了不该动的个人进度，要用隔离存档核验，不能从显示了结算画面推知。 |

证据：A [排队过去关][Apast]、`业务/Coop/SequentialPasts:292,338,703`、`业务/Coop/CoopPastDuel:280`、[拳赛汇总][Arat]、`业务/Quest/MinigameAuthority:593`、`World/MineCartSeats.cs:52`（无前缀）、`业务/Traversal/DrillRooms`、`战斗/BossRushFloors:37`；B [过去关][Bpast]、[鼠拳][Brat]、`Replication/PropSync:317,512`、`Game/RunSync:304`、`Replication/StatSync:66`、`Game/NPlayers/DeathRevivePatches:35,90,130`。

## 13. 性能优化：谁更快取决于负载

| 瓶颈 | A 的应对与代价 | B 的应对与代价 |
|---|---|---|
| 房主主线程 | 视口/房间筛选、弹体密度分档、命中分连接轮转、对象池与分帧处理。代价是房间联合范围可能很大，许多专项钩子仍在热路径，推迟处理可能变成回帧。 | 复用原生合作逻辑，副本状态紧凑。主机需要运行每名远端角色、筛查敌人和在飞敌弹；客机也跑远端角色及其枪械。人数与道具叠加时可能放大原版开销。 |
| 网络与排队 | 收包主循环默认上限 200 数据报，软/硬时间判断 2/3 ms，有例外和慢帧 UDP 追赶；延后队列设 1,024 包及 2 MiB 上限。判断在包间，不能保证一个回调没超时。 | 每连接默认一次刷新最多 8 个、每个最多 1,200 字节的数据报。世界快照配置默认 120 Hz，受实际帧率与变更筛选约束，最多 48 个敌人一包。可靠重传、输入冗余和客机直送需合计。 |
| 内存和突发 | 运动历史是固定字段，弹体副本状态复用，地面分块处理；仍有大基线、缓存、Unity 资源和诊断代价。很多预算不是免费的，还要追踪是否丢了终态。 | `ProjectileSync` 追踪时新建死亡列表并对事件 `ToArray`，`WorldSync` 建快照批次，摘要和背包检查会分配列表、字符串。能定位潜在 GC 热点，但不能由静态 `new` 数量声称已测出卡顿。 |

**不能用 A 的玩家状态 60 Hz 对比 B 的敌人快照 120 Hz，更不能用 B 自述约 0.2 ms 对比 A 的整帧耗时。** 一个是不同流的上限，一个可能没算原生角色、物理、绘制、GC 或积压。直线弹、曲线弹、光束和分房应分别测。低成本配置先看高分位帧时间和反馈延迟，不看单端平均 FPS。

证据：A [接收预算][Apump]、`战斗/Combat:737,2029`、`战斗/ProjectileReplicaLifecycle:18`、`业务/Goop/GoopBaseline:123`、`Diagnostics/Profiler:323`。B `Session/NetConfig:103`、`Net/Connection:23,169`、`Replication/WorldSync:392,478`、`ProjectileSync:238`、`Checksum:59`、`InventorySync:48`。

## 14. 代码体量、重构与精简空间

固定两个公开提交，用 Git 跟踪的 `src/**/*.cs` 做同口径统计。物理行含注释、空行，CRLF、单独 CR 或 LF 各作一个换行，末行不多算空行。A 不含 `native`、两边都不含仓外 SDK、打包工具和独立测试树；B 的 `Dev/` 在插件源码内，另列剔除值。Roslyn 按默认预处理符号计 `MethodDeclarationSyntax`，不含构造器、属性访问器和局部函数。`.Patch(...)` 只计成员调用语法点；Transpiler 核对命名参数及非空第四位置参数。**不是**实际安装的目标数、执行次数、覆盖率或性能倍率。

| 静态指标 | A | B |
|---|---:|---:|
| C# 文件 / 物理行 | 980 / 383,542 | 97 / 21,751 |
| B 扣除 `Dev/` 后 | — | 79 / 18,183 |
| 文件中位行数 / 超 1,000 行文件 | 196.5 / 96 | 141 / 3 |
| 方法声明 / 跨度超 100 行的方法 | 20,183 / 226 | 1,178 / 9 |
| `.Patch` 调用点 | 1,582 | 179（其中 `Dev/` 12） |
| 显式 Transpiler 注册点 | 261（260 具名 + 1 位置参数） | 5 |

A 托管源码约 **17.6 倍**，不能推出“有 94% 可以删”。仅 A 的 Gameplay、World 就分别有 198,856 和 62,485 行，大量代码实现 B 不追求的规则和证据。反过来，**并非全部差距都有业务价值**：A 有 355 段 `EtgMultiplayerPlugin` 类声明，直接声明方法 9,712 个，约占全部方法 48%。物理拆文件没有隔开私有状态。`Session/DifficultyScaling:74` 之后还包含恢复物品与检查点上下文，`World/RoomAdmission:317,460` 也接检查点交接。一个续局需求不应要求维护者先熟悉难度和房间入场模块的内部细节。

**A 可精简的顺序**：先定位一项经常要改的业务，看谁持有状态、谁能提交结果、谁负责重置。以恢复为例，优先让库存记录的编码、解码、落地和失败回退由恢复模块维护，原生接入留原位；不为纯转发再造门面。再看 `GoopBaseline` 的收片、切基线和重放是否有重复状态。`PlayerMeshes` 4,275 行和 `UiSkin` 4,231 行虽大，若改动只在本模块且没有重复所有权，不因排名先拆。保留独立协议、表现与原生副作用边界；不能把专用确认一律换成“对方收到了这个包”。用下次真实改动要跨几个无关模块、谁能写同一份状态、旧负控能否照常发现重复授予来衡量收益，没有足够证据给出可删除行数百分比。

**B 也不是没有债务**：`WorldSync` 1,090 行同时处理房间、出生、死亡、快照与移动，`OnlineMenu` 1,019 行，`RunSync` 832 行。网络层容易读，运行时仍通过多个全局 `Instance`、静态标志、原生 `Primary/SecondaryPlayer` 和副作用范围协作。若继续增长，优先隔开角色编号映射、世界对象生命周期和存档数据；不必把每种原版道具都拆成单独网络处理类。

## 15. 第三方 Mod 兼容与 Harmony 侵入面

**要区分三类兼容：能同时加载、两端认出同一物品、联网行为正确。** 其中任一项都不替另一项背书。

1. **补丁竞争。** A 总挂点、IL 改写的绝对暴露面明显大，涉及协程、局部变量、私有成员和分支顺序。一个语法点可扫描多个重载，也可因条件根本不装。B 只有五处显式改写，分别在商店、镜头幽灵处理、暂停相关的 `PlayerController.Update/LateUpdate`；仍有 Prefix 跳过原生行为、反射依赖和全局玩家列表改动。若另一 Mod 也依赖同一段原生流程，少写 IL 不等于不会冲突。
2. **内容身份。** A 有注册键、独特图鉴标识发现、外部本地 ID 与线上 ID 映射、影枪许可及 Hello 阶段内容与布局匹配，另有自定义宝箱、地面、层和视觉路径。不兼容可能在开局前被拒，降低错配代价但提高内容接入成本。这里的物品布局标记不是地牢几何。B 交换已加载插件的名称与版本列表，差异主要是警告；地牢几何不兼容另退回。`InventorySync` 传数值物品 ID；即便同名同版本，也要核对实际注册顺序、配置和额外状态。
3. **业务副作用。** B 让原版角色重跑动作，纯玩家局部扩展可能更自然，涉及随机数、生成全局对象和跨房间脚本时要检查重复。A 隔离影子与真实角色，可按效果白名单处理，但自定义弹幕、依赖原生双人语义的道具可能必须专门适配。B README 提到的 ExpandTheGungeon 组合只代表作者报告的特定搭配。A 也不能用已注册适配器数量换算兼容率。

本仓补充：[#3417 既有核对](network-il-roi.md) 中 Stage1.6 接线比较有缺 7、多 8 的阻塞，不能拿此前 Core 通过覆盖。#3418–3420 正在区分接线基线与实际第三方目标，例如 `MagazineRack.Update`、`Chest.SpewContentsOntoGround`。**同目标不是已证冲突，门禁失败也不等于上述玩家必然崩溃。** 尚需双方安装顺序、实际 IL、分支标签和原生一次性效果的对照。

证据：A [内容判断][Agate]、[线上映射][Amap]、`业务/Loot/CompatPickups:17,31`、`业务/Runtime/CompatDiscovery:20`、`战斗/ProjectileReflectionCallers:208`。B `Game/RunSync:743,758`、`Game/PauseScope:22`、`Camera/IndependentCamera:29`、`Replication/ShopSync:42`、`Plugin:56`。

## 16. 自动化、诊断与发布工程

| 任务 | A | B |
|---|---|---|
| 离线回归 | [统一入口][Alab] 有 Core、Affected、Full；Core 列出 11 个入口，含 Harmony 接线、编译源发现、协议、分配、作用范围等。另有 DLL 契约、跨域夹具、探针和比较器。优势是问题可定位，成本是测试投影、历史夹具与版本容易漂移。 | [NetTests 项目][Btest] 在 .NET 9 直接编译生产的 Wire、Connection、Sockets、NetNode，不带 Unity；测可靠性、握手、满房、四人、超时、停顿和断网。对基础传输很划算，但不覆盖全部 `Session`、在线服务或游戏业务。 |
| 游戏场景 | [实验室台账][Aledger] 有双向武器、主被动、敌人与 Boss、地面、商店、桌面/无头差异等。能看到未完成和失败记录。 | `Dev/` 有 `ReleaseRegression`、`ScenarioRunner`、Boss、过去关、彩虹和鼠拳等驱动；不能因独立测试目录小就说无场景测试。前置条件、可复跑性和已公开的结果集与 A 不同。 |
| 玩家排错 | 分段帧耗、收包积压、弹体出生/结束、预算、协议与恢复信息丰富，利于工程排障；玩家要把问题讲清楚的门槛较高。 | `Reports.Scrub` 对常见地址、邀请码、用户路径、Steam ID 进行过滤，可保存或主动发送；有重同步日志和卡住自救。脱敏是有限规则，不保证报告无个人信息；自救也不证明原问题修复。 |
| 交付 | 当前 Release 为插件、整包、Thunderstore 三包，桥和兼容代要匹配；面向已有环境与新装，更新错配需要管控。 | 当前 Release 有 Windows 安装器、r2modman ZIP、更新 DLL 和 JSON；游戏内提示、主动确认更新，管理器安装采取不同策略。易用性好，也要维护更新服务、版本和下载失败处理。 |

**公开证据怎么读**：A 的 2026-12-21 **compat410** 同机 UDP 记录是 379 把中 374 把双向实发并结束，这 374 把的局部判定为 291 GREEN、34 RED、49 YELLOW；另外 5 把不满足同一口径。主动道具台账列 71 项、54 项可执行、17 项隔离，后续累计 29 项 GREEN。不能把它们换算成 v0.412.0 成功率，亦不能把缺证全部算作产品失败。墙王死亡后场景根仍在的历史 RED 不等于战斗对象仍然活动。B 的 [#14 客机掉落、交互与矿车反馈](https://github.com/Hero88go/GungeonOnlineCoOpMod/issues/14)、[#15 子弹时间](https://github.com/Hero88go/GungeonOnlineCoOpMod/issues/15)、[#16 进房即退出后封门](https://github.com/Hero88go/GungeonOnlineCoOpMod/issues/16) 均指向 1.2.24，是复验线索，不是独立复现或发生率。两边公开问题跟踪方式不同，不能按 GitHub 开放票数给稳定性排名。

证据：A `tools/HarmonyContractChecker.cs:8`、`tools/release_packages.ps1:13`、`etg-test-lab/COVERAGE_LEDGER.md:3,65,294`；B [网络场景][Bcases]、`Dev/ReleaseRegression:38`、`Session/Reports:17,112`、`Session/UpdateCheck:24`、`tools/package.py:46`。两边公开主分支均未见 `.github/workflows/` 下已跟踪的工作流；不排除另有本地或私有流水线。

## 给 A 的取舍与最小验证

与 #3242 的真实需求驱动原则一致。以下是建议，不新设功能票验收，不把静评当产品改进。

| 优先级 | 最小改动与兑现的价值 | 验什么、何时停止 |
|---|---|---|
| P0 先核现有失败 | 核清 Harmony 接线差异；用具体目标重载和真实冲突决定是否收窄补丁。不按 261 处批量替换。 | 双安装顺序、标签和异常块、原生只执行一次、联机归属及负控。无业务等价证明不换挂点。 |
| P1 玩家可读的诊断 | 学 B 的问题摘要和本地报告。优先复用收包积压、掉线阶段、楼层、命中、地面或收入已有状态；只读导出、预览、脱敏，不默认上传。 | 制造一例已知旧包、一例不同个人货架、一例真正缺失的已提交收入。前两者不误报，后者能定位卡在何阶段。若不能区分在途与漂移，不启用自动修复。 |
| P1 手感与长帧 | 参考 B 的本地接触提示和确认去重，先查已有闪白、影枪和绘制平滑，不再叠一层滤镜。只在有可定位延迟的一类武器上试。 | 比较输入到本地反馈、主机实扣、确认返回、假命中和双闪；不改生命、伤害、掉落。若改善只来自移动碰撞或把拒绝显示成成功，停止。 |
| P1 测试与减负 | 学 B 直接运行生产网络组件的方式，用现有实验室复用真实逻辑和弱网注入。只在真实业务改动时收回跨域状态与重复规则。 | 断线后乱序、延迟确认、旧槽换人、清层后迟到、存盘失败。若只搬文件、增加委托或使负控失效则不拆。 |
| P2 开房与续局 | 先做可复制端点、失败阶段、可恢复层及时间提示。若大量用户确实卡在公网直连，再考虑可选会合。若确有中断损失，再试普通层清场后的增量保存。 | 分开记录所有尝试、直连、Steam 回退及失败。层内恢复需测买完重启、开箱后重启、钱包、掉落、版本变化。遇重复授予或特殊层语义不清即保留楼层检查点。 |
| 不建议直接移植 | 不改成全部远端真玩家重跑、不全图摘要不符即重发、不用更长统一超时掩盖卡顿、不把默认 UPnP 和外部服务当零成本、不只改常量开八人。 | 除非明确改变产品目标，并具备各自的兼容、规模、网络或状态迁移证据。 |

**如果只够做一次公平对照**：先把 CPU、分辨率、帧率上限、游戏版本、其他 Mod、人数和房主位置固定。双人和四人分别跑共同场景，互换主客；从低延迟到有抖动丢包分组，记录实际 RTT 和丢包。分房与八人另列，不强行让另一边执行未承诺的玩法。优先看：

1. 直线枪、随机多弹种、追踪弹、激光、反射和持续地面：按射手区分真实发弹、可见、落伤、消失，分别计漏弹、重复、位置误差与反馈延迟。
2. 入房立刻退出、两人异房、一人对话另一人交战、Boss 演出和电梯：检查锁门、拉人、输入、相机、时间比例的作用范围与归还。
3. 同时争物、花最后一把钥匙、独立钱包、商店交易、二段主动后断线：看恢复后实际库存、余额与原生副作用，不以画面消失判领取成功。
4. 客机短断、主机进程重启、换层中断分开测；记录恢复位置、损失进度、额外收益、卡住时长，绝不合并成一个“重连成功”。
5. 每端分别报帧时间 P50/P95/P99、超过 33/50 ms 帧数、GC 分配与停顿、上下行、重传与最旧排队包年龄。时序用同序列/同刻，不凭平均 FPS 或一张截图评胜负。

**最终取舍**：A 应保留多房、明确归属与专用恢复，把下一笔工程投入给可解释的失败、可复现的性能和更窄的补丁；B 最值得保留的是原生合作复用、低门槛开房、层内恢复和紧凑网络测试。两套方案如果互换底层，最先丢掉的恰恰是各自最有价值的玩法。

[A]: https://github.com/ouya-1/etg-multiplayer-mod/tree/7ec15e42544a554624715f0b3b5f1cfafd60aab4
[B]: https://github.com/Hero88go/GungeonOnlineCoOpMod/tree/ceaf71c0c6820391dbfc640b029a0e9f137670e6
[Ahit]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Gameplay/Combat/EtgMultiplayerCombat.cs#L1819
[Binput]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Replication/InputSync.cs#L144
[Bplace]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Replication/PlayerSync.cs#L121
[Acorr]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Gameplay/Combat/EtgMultiplayerProjectileCorrectionRules.cs#L5
[Arep]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Gameplay/Combat/EtgMultiplayerProjectileReplicaLifecycle.cs#L225
[Bproj]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Replication/ProjectileSync.cs#L238
[Alayout]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/World/EtgMultiplayerDungeonLayout.cs#L43
[Blayout]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Game/RunSync.cs#L701
[Ahp]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Gameplay/Combat/EtgMultiplayerEnemyHealth.cs#L40
[Adiff]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Session/EtgMultiplayerDifficultyRules.cs#L228
[Bworld]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Replication/WorldSync.cs#L478
[Aactive]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffectAuthority.cs#L40
[Bblank]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Replication/BlankSync.cs#L24
[Bcheck]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Replication/Checksum.cs#L96
[Aseat]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Session/EtgMultiplayerIdentity.cs#L727
[Ajoin]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Session/EtgMultiplayerMidRunJoin.cs#L35
[Baway]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Game/AwayGuard.cs#L28
[Bsave]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Session/RunBackup.cs#L101
[Bfloor]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Session/FloorProgress.cs#L118
[Anet]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Networking/EtgMultiplayerHybridTransport.cs#L18
[Aread]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/README.md#L68
[Bnet]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Session/NetSession.cs#L232
[Bknock]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Session/Knock.cs#L54
[Bconn]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Net/Connection.cs#L23
[Bhand]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Net/NetNode.cs#L14
[Amax]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Networking/EtgMultiplayerProtocol.cs#L733
[Bslots]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Session/OnlineMenu.cs#L791
[Bplayers]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Game/PlayerSlots.cs#L103
[Bread]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/README.md#L116
[Arooms]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/World/EtgMultiplayerRooms.cs#L575
[Block]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Game/SecondFightLock.cs#L19
[Aincome]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Gameplay/ItemsAndOther/Economy/EtgMultiplayerIncome.cs#L240
[Akeys]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerSharedKeysCore.cs#L8
[Aloot]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/World/EtgMultiplayerWorldLoot.cs#L1491
[Ashop]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/World/EtgMultiplayerNpcShopRecovery.cs#L300
[Bmoney]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Replication/VitalsSync.cs#L514
[Bbag]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Replication/InventorySync.cs#L108
[Apast]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerSequentialPasts.cs#L635
[Arat]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Gameplay/ItemsAndOther/Quest/EtgMultiplayerParallelPunchoutState.cs#L275
[Bpast]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Game/PastMode.cs#L10
[Brat]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/src/GungeonOnline/Game/RatPunchout.cs#L91
[Apump]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Networking/EtgMultiplayerModReceivePump.cs#L54
[Agate]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Session/EtgMultiplayerIdentity.cs#L476
[Amap]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/src/Networking/EtgMultiplayerCompatWireMap.cs#L36
[Alab]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/etg-test-lab/run_offline.ps1#L14
[Aledger]: https://github.com/ouya-1/etg-multiplayer-mod/blob/7ec15e42544a554624715f0b3b5f1cfafd60aab4/etg-test-lab/COVERAGE_LEDGER.md#L3
[Btest]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/tests/NetTests/NetTests.csproj#L8
[Bcases]: https://github.com/Hero88go/GungeonOnlineCoOpMod/blob/ceaf71c0c6820391dbfc640b029a0e9f137670e6/tests/NetTests/Program.cs#L39
