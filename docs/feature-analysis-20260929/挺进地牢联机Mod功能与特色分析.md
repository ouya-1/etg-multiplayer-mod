# 挺进地牢联机 Mod：功能与特色分析

> 初稿分析：2026-09-29；续作核对：2026-09-30（补入原生交互、同机双账号及 19:25 游戏转发首轮记录；进行中的复跑不计入结论）。对象为当前目录下 `multiplayer_mod` 的产品源码，而非游戏反编译代码或旧备份。
>
> **结论：这已不是单纯同步玩家位置的联机补丁，而是一套围绕四人合作重新组织世界状态、战利品、救援和局内流程的系统。** 主要玩法已有实现及多批本机四进程专项证据，但最新版本仍应定位为测试版，不能称为“异地四人完整通关已验收”。

![四个独立游戏进程中的老国王战斗](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/feature-analysis-20260929/images/01-four-player-combat.png>)

*图 1：项目 2026-09-26 宣传片留存的四端战斗画面，协议 75 历史素材。由自动化夹具布置角色、武器和共同机位，不是当前协议 80 的重新实测；拉远拍摄视角不代表产品默认镜头。*

## 一、先厘清当前版本

本次先使用 CodeGraph 定位，再读取发生索引漂移的当前源码，并对照近期发行说明、专项记录及实际截图。没有启动游戏、编译、部署或修改产品代码。

| 项目 | 分析时核对结果 |
| --- | --- |
| 当前源码插件版本 | **0.9.4**，`PluginVersion` |
| 当前源码协议 | **80**，`WireProtocol.Revision` |
| 主插件源码规模 | `src` 顶层 143 个 C# 文件，约 5.37 MiB；包括大量注释和内嵌图像，不等于有效逻辑代码量 |
| 运行基础 | BepInEx、Harmony、Unity 2017.4 旧运行时；构建使用游戏程序集及 C# 5 |
| 联机人数 | 主机 1 人 + 客户端最多 3 人 |
| Steam 默认后端 | Legacy P2P；SteamNetworkingSockets 为显式选择的实验后端 |
| 本次分析方式 | 源码分析 + 已有证据核对；没有新增实机测试 |

**重要：本目录内存在不同时间点的说明和产物。** 项目 README 仍以 v0.8.4 / 协议 14 为主要叙述，游戏根目录修复包说明是 v0.9.2 / 协议 79。分析期间源码又从 0.9.2 / 79 更新到 0.9.4 / 80，最终版本依据为当前常量和 9 月 29 日发行说明。[版本源码][S01]、[协议源码][S02]、[最新发行说明][D01]

2026-09-30 本次交付核对时读取的 SHA256（构建目录仍在更新，不是固定发行标识）：

```text
build/EtgMultiplayerMod.dll
CFE4FB240EDC0B9D2D557B3E2C9E532F365E1346F210D183E8DC51D1A87388E7

游戏已安装的 BepInEx/plugins/EtgMultiplayerMod.dll
0ED782E6A7FD6B8946FA6A0B341E2A5555A52FEDFBA8124EE1F7CA47CBCFFE05
```

两者不同，故“当前源码支持什么”“构建包包含什么”和“现在启动游戏运行什么”不能直接画等号。已安装 DLL 与 9 月 29 日发行说明中的指纹一致；9 月 30 日修复的隔离测试不等于这些修复已部署到正式插件。本报告重点是源码能力；旧版本测试只证明其当时覆盖的场景。

## 二、玩家能获得什么

下表的“已实现”指已定位到实现和接入路径，不代表所有角色、道具、网络环境都通过完整验收。

| 功能领域 | 当前已有能力 | 状态与边界 |
| --- | --- | --- |
| 四人会话 | 槽位分配、角色身份、名字、名单、超时、离开、拒绝与重新加入 | 已实现；多人共享同一主机 |
| IP 联机 | UDP 直连、默认 7777 端口、命令行多开参数 | 已实现；公网主机仍需可达 |
| Steam 房间 | 公开/好友房、搜索、刷新、兼容筛选、房间号加入、邀请、房间详情 | 已实现；UI 测试数据不等于真实 Steam 房间查询结果 |
| 原生前厅 | 自由移动、交互换角、允许重复角色、入口集合后开局 | 本机完整菜单链有专项通过记录 |
| 独立探索 | 普通房间分头行动、远端房间激活及敌人模拟、各自镜头 | 已实现，不是共享屏幕或距离跟随模式 |
| 战斗同步 | 玩家/敌人位置动画、武器、普通弹幕、光束和部分特殊表现 | 已实现；复杂武器与脚本寿命仍有覆盖边界 |
| Boss 同步 | 集合入场、血条、入场镜头与表现、多部件、死亡与奖励 | 多模块已实现；不能推广为所有 Boss 全通过 |
| 个人战利品 | 世界/Boss 装备按槽位分配，客户端装备独立抽取 | 已实现，旧 README 的“尚未独立随机”已过时 |
| 主动分享 | 私人地面装备按 F 公开，主机仲裁领取 | 已实现；不是给每个人再复制一件 |
| 金币经济 | 一人收集，全队各自获得收入；个人钱包与消费 | 已实现；不是全队共同扣款的钱包 |
| 环境互动 | 翻桌、推桌、破坏物、开箱、陷阱、门锁及地面液体 | 多类已实现，不等于任意第三方机关全兼容 |
| 四人矿车 | 一车四人、唯一驾驶者、乘员及车位姿同步 | 已实现，驾驶者本端运行原生驾驶 |
| 地图与传送 | 队友地图表现、已访问房间的点选传送授权 | 已实现；仍受原生传送门禁限制 |
| 倒地与救援 | 倒地状态、长按交互救起、中断与恢复保护 | 已实现，不是单人死亡立即结束整局 |
| 保存与恢复 | 客户端恢复日志、主机楼层检查点、续局与重连屏障 | 已实现；不是任意时刻完整世界快照 |
| 战绩与重开 | 伤害/击杀/承伤/倒地/救援统计、团队结算、回前厅再开 | 入口循环有测试；真正最终 Boss 通关仍缺完整验收 |

## 三、最有辨识度的 Mod 特色

### 1. 真正分头探索，而不是把四个人绑在同一镜头

每个游戏进程只有一名真正的本地玩家，其余队友以网络表现副本呈现。因此可以各自移动、各自使用镜头，进入不同普通房间。

主机会根据队友位置解析他们所在的房间，将这些房间及相邻区域唤醒，并触发原生入房、战斗和清场逻辑，而不把主机本人搬到远端房间。这是独立探索能成立的关键，不只是“队友坐标看起来能分开”。[房间实现][S03]

自由探索与团队关卡进度分开处理：前厅入口、Boss 入场和楼层电梯有集合/确认门禁，避免一个人随意推进全队流程。电梯判断还考虑倒地、连接和恢复状态，不能简化成任何情况下都固定等四个人。

### 2. 个人随机装备 + 自愿分享

![个人掉落与主动共享机制](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/feature-analysis-20260929/images/07-personal-loot-flow.png>)

*图 2：依据当前源码绘制的机制图，不是游戏 UI 截图。*

`RollPersonalRewardState` 的实际规则比旧说明更丰富：

1. 主机槽位保留原生奖励结果；其他槽位从同类装备池独立选择。
2. 品质围绕原始档位浮动。非边界情况下，代码分支为约 25% 下调、60% 保持、15% 上调；到品质上下界时会合并到边界。
3. 候选不足时回退或允许重复，因此不能保证四个人一定拿到不同装备。
4. 抽取结果按奖励 token 和槽位缓存，重复发布不会在当前缓存路径中重新抽奖。
5. 消耗品和 Master Round 不按普通装备重抽；Master Round 满足发放条件时保留本体。
6. 已生成的奖励保留模板，用于后来登记的参与者补建个人份额。

候选筛选读取的是主机进程的物品数据库及解锁条件，**不能理解为每位客户端各按自己的存档解锁池独立抽取**。[个人掉落实现][S04]

私人掉落只有拥有者能看到和领取。拥有者走近后按 **F**，同一件物品转为全队可见；最终由主机决定领取结果，多人争抢不应重复入账。转移支持枪械、主动道具和被动装备，并保存可序列化的弹药、弹匣、冷却、次数等状态。复杂临时装备不因此获得无限制支持。[共享实现][S05]、[拾取状态][S06]

这套设计既保留每人构筑的空间，又允许主动把装备让给更需要的队友。

### 3. 收入共享，消费独立

网络金币的碰触被转成认领请求。主机确认后发布累计收入，每个参与者只应用尚未领取的差额；重复消息不应再加一次钱。

关键区别是：**共享的是收入，不是余额。** 谁在商店花钱，就扣谁的本地钱包；代码还观察客户端本地钱包变化，补写恢复日志，避免消费后断线恢复出旧余额。局外货币不计入这份局内收入账本。[金币实现][S07]、[累计收入算法][S08]

### 4. 原生前厅集结，有真实选角和出发流程

![原生前厅等待全员集合](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/feature-analysis-20260929/images/03-foyer-assembly.png>)

*图 3：2026-09-25 原生前厅专项截图，“等待全员集合 3/4”。仅去除画面外围黑边。*

当前路径是组队后进入原生前厅，在游戏场景中交互换角，再到入口集合。默认允许重复角色，主机解散、客户端退出放在 ESC 菜单中。

代码里仍有旧大厅面板、准备按钮和规则 UI 的保留实现，但不能据其文件存在就宣称这些都是当前前厅的活动界面；近期流程已停用旧悬浮大厅入口。[前厅实现][S09]、[近期菜单链证据][D02]

![联机房间浏览器](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/feature-analysis-20260929/images/02-room-browser.png>)

*图 4：同一批运行里的真实游戏 UI 截图。房间行是夹具注入的数据，用于检验列表、分页及长文本；不是实际在线房间列表，图中 p75 也是历史版本。*

### 5. 倒地可救，不以一人死亡结束全队

`Lifecycle` 实现了存活、倒地、救援提交及恢复等状态，而非直接复用单机 Game Over。

- 队友在约 **2.5 个世界单位**范围内，长按原生交互键约 **3 秒**救援。
- 主机检查距离、救援者状态、输入脉冲与受伤等条件，中断会取消进度。
- 普通角色救起时恢复到最多 1 心；零生命型角色采用护甲恢复分支，至少 2 甲。
- 复活调用原生约 2 秒无敌保护；还有短暂的恢复状态管理。
- 倒地后重连不会被当成免费复活，队伍团灭另走统一结算。

精确常量、恢复分支和交互读取均已定位到当前源码。[救援实现][S10]

### 6. 不只同步人物，也在同步“地牢本身”

这是项目代码投入最重的部分之一：

| 子系统 | 实际处理内容 |
| --- | --- |
| 地图布局 | 主机生成并序列化布局输出，客户端还原，不再仅依赖同一随机种子 |
| 环境物件 | 破坏物状态、桌子朝向/推动位置、宝箱打开和陷阱触发 |
| 门锁 | 默认启用，一人解锁后向全队同步 |
| Goop 地面液体 | 圆、线、区域生成与移除，以及点燃/转化、快照和恢复 |
| 宝箱传送器 | 主机统一决定跨层落点、外观与重放结果 |
| 矿车 | 容量四人，最早上车者驾驶；主机管理乘员顺序，驾驶者上报运动 |
| 多人掉落条件 | 汇总 Magnificence；诅咒相关判定使用队伍聚合值 |

这里的“同步”并非每个端都再运行完整玩法一次。例如陷阱状态跨端传播，但本地玩家受伤仍走本端规则；矿车也不是所有端同时拥有驾驶权。[环境][S11]、[Goop][S12]、[矿车][S13]、[宝箱传送器][S14]

共享 Magnificence 用于统一高品质掉落调控输入；Jammed 和 Lord of the Jammed 的相关概率/触发输入使用队伍诅咒均值。这些是具体的多人规则改造，不是笼统的“怪物血量乘四”。[Magnificence][S15]、[Jammed][S16]、[诅咒聚合][S17]

### 7. Boss、光束与随从有专门的表现同步

![客户端看到的弹药巨蛇身体](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/feature-analysis-20260929/images/04-boss-body.png>)

*图 5：2026-09-25 Ammoconda 专项的 B 客户端截图。属于增长后稳定姿态取证，不代表完整自然战斗已通关。*

Boss 不只有一个坐标包。代码还处理血量、入场阶段、相机位置/缩放、颜色、影子、附属精灵，以及 Ammoconda 身体部件的快照与命中代理。老国王、枪龙这类多部件演出需要单独处理。

玩家侧除了普通弹丸，还有光束/拖尾网格、武器外观、角色隐藏/隐身标志、死亡表现和同伴/环绕体副本。**纯表现副本通常不附加完整 AI 或伤害逻辑**，避免重复攻击、重复掉落或把别人的宠物错误地绑定到本机玩家。[Boss][S18]、[Boss 附属精灵][S19]、[部件][S20]、[同伴][S21]

另一个确实改变玩法的点是：有效联机会话中的玩家弹丸会设置 `SkipDistanceElapsedCheck`，跳过原生按飞行距离销毁的检查。墙体/命中和显式销毁仍保留；不能据此宣称所有脚本控制弹都“无限寿命”。七类原生射程专项有历史证据，脚本寿命、分裂及非主动断线组合仍有未验收项。[玩家弹幕][S22]、[专项范围][D02]

### 8. 为长局提供重连、检查点和团队战绩

恢复系统区分两种用途：

- **客户端重连**：使用稳定参与者身份和客户端日志，重新建立库存、生命及事务进度；主机仍在原局时可恢复。
- **主机续局**：使用全队一致的楼层边界检查点，恢复角色、库存、统计和生成上下文；不是恢复崩溃房间每颗子弹的精确现场。

会话、进程、楼层和恢复分支都有隔离标识。检查点收集会等待关键操作排空，传输分片带校验，写盘采用受校验的恢复文件。失败/不完整数据不能直接冒充恢复成功。[客户端恢复][S23]、[主机续局][S24]

![四人团队结算界面](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/feature-analysis-20260929/images/05-team-settlement.png>)

*图 6：2026-09-25 胜利入口专项。该测试直接调用原生胜利入口，所以数据为零；它证明结算界面和返回流程存在，不证明真正击杀最终 Boss。*

团队结算展示人物、伤害、承伤、击杀、倒地和救援，并提供保持队伍返回前厅的入口。伤害确认、统计聚合和最终结算不是纯 UI 文案，而有可靠消息、版本、冻结和确认流程。[结算界面][S25]、[结算协议与统计][S26]

## 四、代码架构：主机统筹，但不是所有东西都由主机计算

![混合权威架构与三种传输路径](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/feature-analysis-20260929/images/06-authority-architecture.png>)

*图 7：依据源码整理的结构示意。三种传输是可选路径，不代表一局同时用三套传输。*

| 层次 | 主要模块 | 职责 |
| --- | --- | --- |
| 插件与原生接入 | `Mod`、`Menu`、各模块 `Install...Hooks` | BepInEx 生命周期、Harmony 挂钩、逐帧驱动 |
| 传输 | `Transport`、`UdpTransport`、`SteamTransport`、`SteamSocketsTransport` | 用统一 peer/通道接口承载不同网络后端 |
| 协议与可靠性 | `Protocol`、`ReliableStream`、`TransportPolicy` | 包形状校验、作用域、重试、顺序与发送策略 |
| 世界与战斗 | `World`、`Combat`、`Projectiles`、`Rooms`、`Bosses` | 主机世界模拟、客户端复制、命中归属 |
| 物品与经济 | `Pickups`、`WorldLoot`、`Sharing`、`Currency`、`Income` | 个人份额、交接、收入与去重 |
| 生命周期 | `Lifecycle`、`Floors`、`Reconnect`、`HostContinuation` | 倒地、集合、换层、恢复、继续游戏 |
| 显示与工具 | `Hud`、`DropInfoPanel`、`Scoreboard`、`Profiler` | 队友信息、物品说明、结算、诊断 |
| native 桥 | `native/steamnet_bridge` | 新 Steam 接口与旧 Unity/C# 环境之间的桥接 |

### 三项关键实现取舍

**第一，保留原版规则，替换多人条件与状态来源。** 比如敌人伤害仍调用原生 HealthHaver；原生前厅继续负责角色交互；传送继续检查原生门禁。模块不是把整套游戏重写一遍。

**第二，不以“可靠传输”代替业务正确性。** 金币用累计收入差额、物品用操作/实体身份、敌人用出生与终态记录，另外用序号拒绝重复和迟到数据。否则即使底层可靠，也可能重复发钱、重复掉落或复活旧实体。

**第三，主动控制旧引擎中的工作量。** `FrameWorkGovernor`、分帧创建、按 peer 调度和积压统计，说明项目在处理对象创建和主线程耗时。它们是优化机制，不是“任何设备都不卡”的证据。[调度器][S27]

实现大量采用同一个 `EtgMultiplayerPlugin` 的 partial 文件，共享状态与生命周期。优点是便于接入原生对象，代价是跨模块耦合较高；修改退出、换层、身份复用时尤其需要组合回归。

## 五、地图权威与 Steam 迁移的真实进展

### 地图：已从“同种子”进化到“主机输出还原”

早期只同步种子仍可能因为存档标志、生成条件、房间原型或随机调用顺序不同而产生分歧。当前 `UseHostDungeonLayout` / `CaptureDungeonLayout` 钩住布局生成结果，客户端等待权威快照并按主机布局还原；另有生成期读取值快照、原型检查和环境标识冻结。[布局实现][S28]、[生成快照][S29]

这比“让每台机器用相同种子自行生成”更进一步，但不等于把全部资源、第三方房间及任意模组内容一并传给客户端。

![五层回归中 Forge 的四端画面](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/feature-analysis-20260929/images/08-forge-four-view.png>)

*图 8：`real-play-20260927-202958-352` 的四端第五层截图拼图。各端机位和加载时刻不同；布局/拓扑一致性的依据是该轮检查数据，不是要求四张图片像素相同。*

协议 79 对应的最终回归记录覆盖主线第一至第五层、不同角色和不同存档进度；布局、格子拓扑、生成时物件、加载后静态物件及 Forge 初始化通过。没有覆盖隐藏楼层、角色过去、第三方房间和连续完整战斗通关。[地图修复与证据][D03]

### Steam：已有两种后端，新后端仍属实验

当前源码支持：

- Legacy P2P：当前默认，使用旧 `ISteamNetworking` 数据 API。
- SteamNetworkingSockets：通过 `-etgm-steam-backend sockets` 或 `sns` 显式选择。
- 新后端使用插件自己的 native 桥，要求模块、架构、导出和构建戳匹配；失败明确报错，不静默降级。
- 按消息性质划分传输 lane，处理连接 token、关闭归属、背压、大快照分片及应用回执。

近期记录已不再是“完全没有双账号验证”：**确有本机 + NAS 上的 Windows 虚拟机、两个真实 Steam 账号的 managed 宿主测试**。9 月 29 日记录包含单轮、3 轮重连和 5 轮稳定性测试；这些运行早于 S4 修复与协议 80 重建，只能作为当时传输层的证据。[发行范围][D01]

**9 月 30 日已有更新桥源码后的真实双账号补测**：`pair-live-20260930-0235` 为 PASS，协议 80、3 轮连接循环，覆盖可靠四 lane、bulk 校验、应用回执、迟到回执拒绝与清理。结果文件明确记录 `productVerified=false`、双方 `route=unknown`。[双账号原始结果][D05]

上述 NAS 虚拟机运行使用 **AppID 480 的独立测试宿主**，不是游戏内四人合作，也不是同一物理 Windows PC 内的双账号实验。不能把它们当作当前产品 DLL 的完整实机结论；公网 NAT/SDR 路由、弱网、四人玩法及游戏内原生 Sockets 换层仍未验收。[迁移进度][D04]

**同日后续已有同机双账号证据，但仍需区分测试层级：**

- Windows Sandbox 的 `sandbox-live-20260930-c5` 为 PASS，`samePhysicalPc=true`，5 轮连接循环，`productVerified=false`。它补上同一物理 PC 的独立 480 传输验证，不等于四人游戏验收。[同机双账号结果][D07]
- 19:13 的 `relay-20260930-191315-878167` 为 PASS，验证双账号 helper 隧道中的双向数据报及暂停负对照；当轮发送的是测试数据，还未运行游戏。它是测试工具，不是新的产品联机入口。[隧道基线结果][D08]
- 接入两份真实 EtG 的首轮 `real-play-20260930-192528-022` 为 **FAIL**，原因字段为 `FAULT_CHECK_FAILED`。记录中原生 R2 检查、Steam 链路暂停/恢复与数据转发已有局部证据，但故障检查器异常使整轮不成立，不能改写为 PASS。检查器已修复、复跑另记，本报告不预判其结果。[游戏首轮结果][D09]

helper 路径使用本机 UDP 入口、文件 IPC 和独立 Steam 480 连接转发，不等于产品原生 Sockets 工厂、311690 大厅/邀请或 Unreliable 通道已经验证。

### 9 月 30 日补充：同伴与环境交互的定向修复

最新记录补足了初稿之后的一些原生验证，而不是新增了一套玩法：

- 同伴表现副本的原生组件清理、动画、丢包后重建及换层清理已有真实 UDP 游戏进程测试；另修复原生同伴出生时尚未赋主人、被误登记进敌人通道的问题。
- Minor/Major 破坏物的终态丢失恢复、重复回执及请求队列清理已有原生定向测试，不只是离线桩测试。
- `real-play-20260930-082501-160` 结果为 **PASS，四进程、两层、不同角色**。记录显示四端均观测到 Major 连续两次受伤和陷阱连续两次触发；B 发起动作，C/D 验证中继后的应用，不能写成四人同时发起请求。[四端原始结果][D06]
- 同批准入离线回归记录为 58 项、0 不匹配；它与原生运行属于不同层级，不应混算。

这批依然是 **UDP 本机定向实验**。陷阱对象由原生 prefab 在测试房间实例化，未覆盖陷阱伤害、全部派生陷阱或完整通关；测试修复也没有部署到正式插件。详细过程、失败前例和限制见[迁移记录][D04]。

## 六、默认关闭、停用与不能夸大的能力

| 项目 | 当前状态 | 正确理解 |
| --- | --- | --- |
| 神龛权威 | `Gameplay.ShrineAuthority=false` | 有实现但默认关闭，关闭时保留各端原生行为 |
| 生命储存权威 | `Gameplay.HeartStorageAuthority=false` | 有实现但默认关闭，不能宣称默认已经有四人生命池 |
| 门锁同步 | `Gameplay.DoorLockSync=true` | 默认启用 |
| 宝箱传送器权威 | `Gameplay.ChestCarryAuthority=true` | 默认启用 |
| 房间扩容 | 安装调用注释；执行函数直接返回 | 当前不生效，不能作为现有特色宣传 |
| Debug 无敌 | `Debug.Enabled=false`；GodMode 仅 Debug 生效 | 不能只看到 GodMode 的配置默认值就判断默认无敌 |
| 特殊空响弹效果 | 能力层只实现一部分 | 额外伤害/推力已处理；眩晕在该层只记录，反射/火毒及自定义回调不构成全面支持 |
| 随从/环绕体 | 远端为表现重建 | 不是完整远端 AI/碰撞/挡弹复制；未识别类型会跳过 |
| 主机续局 | 楼层边界检查点 | 不是任意时刻原地恢复，也不是主机迁移 |
| 胜利结算 | 胜利入口到再开局有测试 | 不等于真正最终 Boss 通关已验收 |

开关依据：[入口配置][S30]。停用依据：[房间容量][S31]。空响弹边界：[能力解析][S32]。

此外，当前工程记录仍明确保留 **Goop 接收/安装队列缺少相应硬上界** 等未收敛项。已有发送信用和分帧预算，不能据此推导所有接收路径内存使用都有界。[迁移记录][D04]

## 七、现有证据能证明到哪一步

| 证据 | 可支持的结论 | 不能推出 |
| --- | --- | --- |
| 9 月 25 日菜单链，4151 项 | 当时本机四端 IP 建房/加入、原生换角、集合、退出/解散流程 | Steam 公网发现和所有网络条件正常 |
| Ammoconda 两轮各 313 项 | 当时身体部件与四人命中/伤害归属、ACK 重复处理 | 所有 Boss、自然吃球增长、完整战斗全覆盖 |
| 原生射程专项 605 项、清理专项 549 项 | 已选武器超距显示、命中及换层/主动退出清理 | 任意脚本寿命、分裂弹和非主动掉线均正确 |
| 协议 79 五层真实进程回归 | 指定主线楼层的地图/拓扑/静态物件和 Forge 初始化 | 连续战斗通关或协议 80 全功能回归 |
| 协议 80 发行前 21 步离线电池 | 对应源码的传输/恢复/清理等契约通过 | 游戏内 Sockets 四端联机已通过 |
| 9 月 29 日 AppID 480 双账号宿主 | 早于 S4 的传输层、桥、重连和 bulk 回执链在真实 Steam 环境可运行 | 后续产品构建自动继承旧测试结论 |
| 9 月 30 日 AppID 480 双账号宿主 | 更新桥后的协议 80 可靠四 lane、三轮连接循环与应用回执链通过 | 游戏玩法、Unreliable、公网 SDR 和四人体验已验证 |
| 9 月 30 日四真实游戏进程、两层 UDP 定向回归 | 同伴隔离、环境终态恢复、连续有效伤害与原生陷阱重复触发的指定路径 | 四账号 Steam、所有陷阱伤害、四人并发交互或完整通关 |
| 9 月 30 日同机 Sandbox、5 轮独立 480 测试 | 同物理 PC 双账号可靠传输及回执门控通过 | 完整游戏产品验收；结果仍为 `productVerified=false` |
| 9 月 30 日 helper 隧道基线与首轮真实游戏 | 测试数据隧道 PASS；真实游戏有局部证据但整轮 FAIL | 原生 Sockets 游戏入口、Steam 大厅或整轮游戏测试通过 |

上表数量来自已有归档，本次没有重新运行这些测试，也不把不同时间、构建和测试级别的计数相加成一个“总通过率”。

**总体判断：适合描述为“功能覆盖广、具备多项本地专项验证的四人联机测试版”。** 产品层最突出的价值是独立探索、个人构筑与分享、团队救援，以及对原生复杂地牢机制的多人适配；主要剩余风险集中在跨模块生命周期、特殊表现、网络环境与完整游戏流程。

## 八、源码与资料索引

以下链接指向本机真实文件及分析时入口行号。源码仍可能继续更新，方法名比行号更稳定。

| 阅读主题 | 关键入口 |
| --- | --- |
| 版本与协议 | [PluginVersion][S01]、[WireProtocol][S02] |
| 探索和前厅 | [ObserveNetworkRooms][S03]、[FoyerLobby][S09] |
| 个人奖励和共享 | [RollPersonalRewardState][S04]、[Sharing][S05]、[PickupState][S06] |
| 经济与生命 | [Currency][S07]、[Income][S08]、[Lifecycle][S10] |
| 机关与多人规则 | [Environment][S11]、[Goop][S12]、[MineCart][S13]、[ChestCarry][S14] |
| 掉落调控 | [Magnificence][S15]、[Jammed][S16]、[Vitals][S17] |
| Boss 与视觉 | [Bosses][S18]、[BossChildren][S19]、[ReplicaParts][S20]、[Companions][S21]、[PlayerShots][S22] |
| 恢复与结算 | [Reconnect][S23]、[HostContinuation][S24]、[TeamSettlement][S25]、[Scoreboard][S26] |
| 调度与地图 | [WorkScheduler][S27]、[DungeonLayout][S28]、[GenerationAuthority][S29] |
| 配置与限制 | [配置绑定][S30]、[RoomCapacity][S31]、[EffectProfiles][S32] |
| 当前发行 | [Sockets 发行说明][D01]、[迁移进度][D04] |
| 历史实机范围 | [9 月 25 日目标记录][D02]、[地图权威修复][D03] |
| 9 月 30 日补充证据 | [双账号传输结果][D05]、[四进程 UDP 结果][D06]、[详细过程与边界][D04] |
| 同机与游戏转发 | [Sandbox 五轮][D07]、[隧道基线][D08]、[真实游戏首轮 FAIL][D09] |

### 图片来源

本报告共 8 张配图：5 张项目留存截图、1 张四端截图拼图、2 张依据源码绘制的机制图。没有使用 AI 生成图冒充游戏截图。

截图裁切仅用于去除外围黑边，拼图保留各端差异；未修补人物、战斗内容或统计数据。游戏画面和商标属于原权利人。

- [图片来源与 SHA256 清单](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/feature-analysis-20260929/image-provenance.json>)
- [配图生成脚本](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/feature-analysis-20260929/build_figures.py>)
- [原宣传片素材说明](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/dist/promo/release-20260926/README.md>)

[S01]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:46>
[S02]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProtocol.cs:446>
[S03]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerRooms.cs:277>
[S04]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorldLoot.cs:42>
[S05]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSharing.cs:25>
[S06]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPickupState.cs>
[S07]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerCurrency.cs>
[S08]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerIncome.cs>
[S09]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerFoyerLobby.cs>
[S10]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerLifecycle.cs:534>
[S11]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEnvironment.cs>
[S12]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoop.cs>
[S13]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMineCart.cs>
[S14]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerChestCarry.cs>
[S15]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMagnificence.cs>
[S16]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerJammed.cs>
[S17]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerVitals.cs:546>
[S18]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBosses.cs>
[S19]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBossChildren.cs>
[S20]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerReplicaParts.cs>
[S21]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerCompanions.cs>
[S22]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPlayerShots.cs:129>
[S23]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerReconnect.cs>
[S24]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerHostContinuation.cs>
[S25]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerTeamSettlement.cs:22>
[S26]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerScoreboard.cs:890>
[S27]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorkScheduler.cs:27>
[S28]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerDungeonLayout.cs:41>
[S29]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGenerationAuthority.cs>
[S30]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:948>
[S31]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerRoomCapacity.cs:47>
[S32]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEffectProfiles.cs:7>
[D01]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/STEAMNET_SOCKETS_2026-09-29.md>
[D02]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/GOAL_PROGRESS_2026-09-25.md>
[D03]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/DUNGEON_AUTHORITY_FIX_2026-09-27.md>
[D04]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets迁移进度_2026-09-27.md>
[D05]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/pair-live-20260930-0235/pair-run.json>
[D06]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/real-play-20260930-082501-160/result.json>
[D07]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sandbox480-20260930-0915/runs/sandbox-live-20260930-c5/pair-run.json>
[D08]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sandbox480-20260930-0915/output/relay-20260930-191315-878167/relay-run.json>
[D09]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/real-play-20260930-192528-022/result.json>
