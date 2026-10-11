# Steam 肉鸽联机：低延迟实践、《以撒的结合》与《挺进地牢》4 人 Mod

> 覆盖 Steam 新网络 API（ISteamNetworkingSockets / SDR）、动作肉鸽架构及案例讨论，以及《挺进地牢》4 人联机 mod 的候选思路。附完整参考链接。
>
> **2026-10-01 复核说明：** 本文不是已验证的产品规格。52 个外链已重新抓取，46 个请求成功、6 个报错；网页外壳和视频页面不等于正文或视频已经核实。API 事实、案例作者自述、社区经验与本文推断必须分开。尤其第 10 节关于以撒“只传输入、30Hz、绝无 rollback、关门一秒用于消化抖动”的内部实现归因，当前来源不足以证实。不要据此重写 EtG 同步或默认玩法。详见[本次辩证复核](参考资料辩证复核_2026-10-01.md)。
>
> **2026-10-02 实现复核：** 已修正中继/权威混淆、固定延迟承诺及强制同房/传送建议。第 14 节的掉落、数值、相机等仍属未采纳的玩法提案，不授权改动当前默认玩法。当前源码对应与未通过的验证门见[实现对照](参考资料与当前实现对照_2026-10-02.md)；本次没有重新抓取全部外链。

---

## 目录

1. [总览：延迟是两层问题](#1-总览延迟是两层问题)
2. [Steam 新网络 API](#2-steam-新网络-api)
3. [Steam Datagram Relay（SDR）](#3-steam-datagram-relaysdr)
4. [肉鸽联机的主流架构](#4-肉鸽联机的主流架构)
5. [传输层优化](#5-传输层优化)
6. [玩法层 Netcode](#6-玩法层-netcode)
7. [匹配、主机与迁移](#7-匹配主机与迁移)
8. [常见坑](#8-常见坑)
9. [独立肉鸽落地顺序](#9-独立肉鸽落地顺序)
10. [案例：《以撒的结合》为什么联机手感好](#10-案例以撒的结合为什么联机手感好)
11. [以撒 vs 射击肉鸽对照](#11-以撒-vs-射击肉鸽对照)
12. [若要做「以撒式」联机，可直接抄的部分](#12-若要做以撒式联机可直接抄的部分)
13. [挺进地牢联机：为什么不能原样抄以撒](#13-挺进地牢联机为什么不能原样抄以撒)
14. [地牢 4 人：结构、规则、手感](#14-地牢-4-人结构规则手感)
15. [地牢开工顺序与 Harmony 钩子](#15-地牢开工顺序与-harmony-钩子)
16. [其它优秀联机弹幕 / 房间制肉鸽](#16-其它优秀联机弹幕--房间制肉鸽)
17. [参考链接（完整出处）](#17-参考链接完整出处)

---

## 1. 总览：延迟是两层问题

Steam 上能打的肉鸽联机，延迟几乎不靠「把 ping 打到 0」，而是两层一起做：

1. **传输层**：走新 API（`ISteamNetworkingSockets` + SDR），把连接质量做稳、把真实 RTT 压下去。
2. **玩法层**：用适合品类的同步模型（listen server + 预测/插值，或确定性锁步），让玩家感觉不到那 40–80ms。

老 API `ISteamNetworking` 已经 deprecated，应迁到新的 Steam Networking。

一句话对照：

- **射击 / 动作肉鸽**：Sockets/SDR、listen server、本地响应和远端平滑是可评估的组合，不保证连接或手感，也不是上述每款作品实现已经核实的结论。
- **房间制 2D 弹幕肉鸽**：确定性锁步可以节省状态带宽，但要求完整确定性并承担等待输入的成本；不能仅凭以撒日志断定它只传输入。
- **《挺进地牢》当前 Mod**：保持原生本地移动/开火/翻滚响应、可靠业务权威和房间准入；只在有实测与边界检查支持时优化调度及远端展示。子弹事件化是候选方案，不是“所有子弹都不得联网”的规则。

单纯追「直连、低 ping」反而经常更卡。

---

## 2. Steam 新网络 API

文档入口：<https://partner.steamgames.com/doc/features/multiplayer/networking>

### 2.1 接口分工

| 接口 | 干什么 | 肉鸽该怎么用 |
|---|---|---|
| **`ISteamNetworkingSockets`** | 面向连接，消息边界保留，可靠/不可靠都有 | **主通道**。战斗状态、输入、RPC |
| **`ISteamNetworkingMessages`** | 无连接、UDP 风格，按 SteamID 发 | 从旧 UDP 代码迁过来最省事 |
| **`ISteamNetworkingUtils`** | ping 估算、中继初始化、Nagle/超时配置 | 匹配选人、诊断延迟 |
| **Steam Datagram Relay（SDR）** | Valve 全球中继 + 骨干网 | P2P 自动走；专用服要单独接 |

开源协议栈（无 SDR）在 [GameNetworkingSockets](https://github.com/ValveSoftware/GameNetworkingSockets)。Steam 正式包链 Steamworks 版，同一套 API 就能吃到中继网络。

### 2.2 特性（相对老 P2P / 裸 UDP）

- 面向连接，但**消息导向**（不是 TCP 字节流），消息边界由 API 保留。
- 同时支持可靠 / 不可靠消息。
- 大消息自动分片重组，小消息自动拼包。
- 可靠性层基于 DCCP ack vector / QUIC 思路，比「简陋滑动窗口」更适合游戏。
- AES-GCM-256 逐包加密，Curve25519 密钥交换，身份与 VAC 进程绑定。
- 可走 Valve 中继，隐藏 IP，防 DDoS / 开盒。
- 也支持普通 UDP（IPv4/IPv6），方便本地测试。
- **Lanes**：同一连接上多条出站流，控制队头阻塞和带宽分配。

### 2.3 P2P 最小接入

Steam 上几乎零配置就能用 SDR：

```cpp
// 启动时立刻调，别等第一次联机再等 2–5 秒
SteamNetworkingUtils()->InitRelayNetworkAccess();
SteamNetworkingSockets()->InitAuthentication();

// Host
auto listen = SteamNetworkingSockets()->CreateListenSocketP2P(
    /*virtualPort*/ 0, 0, nullptr);

// Client
SteamNetworkingIdentity id;
id.SetSteamID(friendSteamID);
auto conn = SteamNetworkingSockets()->ConnectP2P(id, /*virtualPort*/ 0, 0, nullptr);
```

虚拟端口当「游戏端口」用：`0` = 游戏数据，`1` = 语音，互不抢。

相关 API：

- `CreateListenSocketP2P` / `ConnectP2P`
- `CreateListenSocketIP` / `ConnectByIPAddress`（直连 UDP，仅开发/局域网）
- `ConnectP2PCustomSignaling`（非 Steam 端或自建信令）
- `BeginAsyncRequestFakeIP`（给仍假设 IPv4 地址的旧代码用）

`ConnectP2P` 走平台默认 rendezvous（Steam 后端），流量经 SDR。正式联机不要用 `ConnectByIPAddress`。

### 2.4 专用服（Hosted Dedicated Server）

服务器放在 Valve 已知机房时：

- 服务端：`CreateHostedDedicatedServerListenSocket`
- 客户端：先缓存 ticket（`ReceivedRelayAuthTicket`），再 `ConnectToHostedDedicatedServer`
- 路由信息：`GetHostedDedicatedServerAddress` / `GetGameCoordinatorServerLogin`

环境变量（服务端）：

| 变量 | 作用 |
|---|---|
| `SDR_LISTEN_PORT` | 中继使用的 UDP 端口 |
| `SDR_IP` | 防火墙后必须指定的公网 IP |
| `SDR_POPID` | 数据中心代码（开发可空，变为 `dev`） |
| `SDR_PRIVATE_KEY` | PEM 私钥 |
| `SDR_CERT` | Valve 签过的证书 |
| `SDR_NETWORK_CONFIG` | 本地缓存的中继网络 JSON |

肉鸽一局 20–40 分钟、好友房为主时，**第一天不必上专用服**。排位、反作弊、持久世界、跨区域公平 ping 再考虑。

---

## 3. Steam Datagram Relay（SDR）

文档：<https://partner.steamgames.com/doc/features/multiplayer/steamdatagramrelay>

### 3.1 SDR 做什么

- 流量走 Valve 游戏骨干网和全球中继 POP。
- 所有流量认证、加密、限速；**不暴露玩家/服务器 IP**。
- 客户端对多个 POP 测 ping，选端到端最短路径，而不是 ISP 默认 BGP。
- NAT / 防火墙打洞失败时自动走中继，联机成功率远高于裸 UDP。
- 新 API 会在 **ICE 直连**和 **SDR 中继**之间按实时质量自动切换（`ThinkSelectTransport`）。

### 3.2 为什么中继经常比「直连」更快

公网没有真正的直连。ISP 路由经常绕路、跨网结算、对称 NAT 打洞失败。

Valve 抽样（约 1600 万条到机房的连接）：

- **43%** ping 变好
- **25%** 改善 ≥ 10ms
- **10%** 改善 ≥ 40ms

改善幅度因地区差异很大。跨运营商、校园网、CGNAT 上，中继经常赢。

注意：如果专用服**不在** SDR 已知机房附近，中继路径可能比默认 IP 路由更慢。最优方案是把服务器放进已知数据中心（Hosted Dedicated Server）。

### 3.3 玩家侧 Steam 设置

Steam → 设置 → 游戏中 → Steam 网络，决定是否分享 IP：

| 选项 | 行为 |
|---|---|
| **从不** | 永远中继。跨省 / 跨运营商常更稳 |
| **始终** | 双方都分享 IP 时尝试直连，否则中继 |
| **仅好友** | 只对好友列表分享 IP |
| **默认** | 除非预估 ping 过长，否则不分享 IP |

开发时不要假设「直连一定更好」。这就是《枪火重生》会加 **「仅 P2P」** 开关的原因：直连有时更快，中继有时更稳。

### 3.4 Ping 估算（匹配阶段不用真发包）

```cpp
SteamNetworkPingLocation_t local, remote;
SteamNetworkingUtils()->GetLocalPingLocation(local);
SteamNetworkingUtils()->CheckPingDataUpToDate(10.f);

// 好友把 ping location 字符串发到大厅
int rtt = SteamNetworkingUtils()->EstimatePingTimeBetweenTwoLocations(local, remote);
// 选 rtt 之和最小、且 CPU 够的人当 host
```

常用工具：

| API | 作用 |
|---|---|
| `InitRelayNetworkAccess` | 预热中继网络 |
| `GetRelayNetworkStatus` | 中继是否可用 |
| `GetLocalPingLocation` | 本机在中继网上的位置标记 |
| `EstimatePingTimeBetweenTwoLocations` | 两地经 SDR 的预估 RTT |
| `EstimatePingTimeFromLocalHost` | 更快的「从本机到对方」版本 |
| `ConvertPingLocationToString` / `ParsePingLocationString` | 大厅里交换 ping location |
| `GetPingToDataCenter` / `GetDirectPingToPOP` | 到某个 POP 的中继/直连 ping |
| `CheckPingDataUpToDate` | 数据是否过期，过期则刷新 |

启动时就把中继热起来。第一次碰 SDR 要拉网络配置、测 POP，冷启动 2–5 秒。放在主菜单，别放在「点击加入」那一刻。

---

## 4. 肉鸽联机的主流架构

### 4.1 权威模型与传输路径

| 模型 | 逻辑跑在哪 | 延迟 | 反作弊 | 适合 |
|---|---|---|---|---|
| **Listen Server** | 一名玩家的机器承担指定玩法权威 | 主机操作可免网络往返；客机取决于路径与模拟 | 主机仍可作弊，客机操作仍需校验 | 小规模合作、好友房 |
| **分布式模拟 / 锁步** | 多端按约定输入或状态推进 | 取决于输入等待、预测和恢复策略 | 取决于一致性校验及信任边界 | 具备相应确定性和恢复能力的游戏 |
| **专用权威服** | 独立服务器承担指定玩法权威 | 取决于部署位置、路径和负载，不必高于玩家主机 | 可减少对玩家主机的信任，仍需正确校验 | 排位、PvP、持久世界 |

**Relay 是传输路径，不是第三种玩法权威。** Listen server、分布式模拟和专用服都可能使用中继；直连也不必更快。须分别记录权威模型、连接拓扑和实际传输路径。

2–4 人合作肉鸽可考虑 **listen server**；具体作品的实现仍须逐项核实，不能仅凭“支持合作”反推网络架构：

```
Client ──SDR──► Host（权威模拟）
Client ──SDR──► Host
Client ──SDR──► Host
```

不是每人跟每人全互连。原因：

- 主机集中处理指定权威，但掉线恢复、物品事务和生成一致性仍需独立协议与验证。
- 星型只有 `n-1` 条主客连接；若每人的状态转发给其余所有人，载荷仍可能按 `n(n-1)` 增长。连接数不等于带宽复杂度。
- 主机本地操作可免网络往返，但仍有输入采样、原生模拟、调度和显示延迟；主机负载也可能使体验变差。

《以撒的结合》的社区日志显示帧同步相关行为，但不足以确认其完整权威模型；第 10 节按候选模型讨论，不将其当作已核实的例外。

《挺进地牢》4 人 mod 不要走以撒锁步，走 **星型 listen server**（第 13–14 节）。

### 4.2 什么时候才上专用服

- 排位 / 反作弊硬需求
- 持久世界、掉线还能续
- 跨区域匹配要公平 ping

肉鸽一局不长、好友房为主时，listen server + SDR 性价比最高。

---

## 5. 传输层优化

### 5.1 可靠 vs 不可靠，分类发

消息分类不当可能造成 **HOL blocking（队头阻塞）**，但是否是首要瓶颈需要实测。可替换的连续状态与不能丢失的离散操作，应按语义分别设计交付和过期策略。

| 数据 | 发送标志 | 原因 |
|---|---|---|
| 连续移动 / 瞄准状态 | 可评估 `UnreliableNoNagle` | 新值可替换旧值；按下/松开边沿另需冗余、确认或可靠交付 |
| 独立快照 / 位置 / 动画状态 | 可评估 `UnreliableNoNagle` | 需拒绝旧序号；差量快照还必须有已确认基线，不能把依赖的基线随意丢弃 |
| 可过期视觉效果 / 权威开火与技能操作 | 前者可用 `UnreliableNoDelay`，后者需有可靠语义的独立设计 | 不能把影响伤害或资源的操作因“握手未完成”而静默丢失 |
| 捡物品、开门、选 Buff、种子、商店 | `Reliable` 加业务确认、去重和版本校验 | 传输可靠不等于业务只结算一次；可接受的时延应实测而非统一指定 |
| 语音、统计、聊天 | 低优先级 lane | 不能挡战斗包 |

发送标志：

```text
k_nSteamNetworkingSend_Unreliable          = 0
k_nSteamNetworkingSend_NoNagle             = 1
k_nSteamNetworkingSend_UnreliableNoNagle   = Unreliable | NoNagle
k_nSteamNetworkingSend_NoDelay             = 4   // 仅不可靠
k_nSteamNetworkingSend_UnreliableNoDelay   = Unreliable | NoDelay | NoNagle // 5
k_nSteamNetworkingSend_Reliable            = 8
k_nSteamNetworkingSend_ReliableNoNagle     = Reliable | NoNagle
```

```cpp
// 示例：取消此消息的 Nagle 等待；不保证无拥塞等待或立即交付
SteamNetworkingSockets()->SendMessageToConnection(
    conn, snapshot, len,
    k_nSteamNetworkingSend_UnreliableNoNagle, nullptr);

// 或者先发一堆小包，tick 末尾 flush 一次
SteamNetworkingSockets()->FlushMessagesOnConnection(conn);
```

默认存在 Nagle 攒包时间。应先测量，再为有截止期的消息选择：

- 对确有即时发送需求的消息加 `NoNagle`，或在一批消息结尾 flush。
- 不建议不经测量就全局设 `NagleTime=0`；官方也提醒过度禁用会破坏小包合并。

从老 `ISteamNetworking` 迁过来时：原来的 `k_EP2PSendUnreliable` **不等于**新的 `Unreliable`，你大概想要的是 `UnreliableNoNagle`。

### 5.2 Lanes：别让大地图像挡输入

```cpp
int prio[]   = { 0, 1, 2 };     // 数字越小越优先
uint16 w[]   = { 1, 1, 1 };
SteamNetworkingSockets()->ConfigureConnectionLanes(conn, 3, prio, w);
// lane 0: 输入 / 快照
// lane 1: 可靠 RPC
// lane 2: 关卡 / 语音 / 回放
```

规则：

- 同一 lane 内的**可靠消息**保证顺序；不可靠消息仍可丢失或乱序。不同 lane 之间无顺序保证。
- 高优先级 lane 空了才处理低优先级。
- 同优先级用 weight 分带宽。
- 三条是文档中的经验建议，不是协议硬门槛。lane 有管理开销，超过八条成本更高，上限 255。当前 Mod 的四条业务 lane 不应仅为符合“三条”而合并。

### 5.3 包要小、要频、要对齐 tick

- 输入包：tick、按钮位图、瞄准方向，**几十字节**。
- 快照：可评估 AOI、量化与差量；AOI 离开/重入需完整生命周期，差量必须约定可用基线和恢复。
- 输入与快照频率应分别按实际响应、实体速度和带宽验证；60Hz 输入、20–30Hz 快照只能作为实验起点，不能保证所有四人动作游戏都足够。
- 小消息 API 可合并报文；应用批处理是否有益应按调用成本、等待时间和消息依赖实测，不以 1KB 作为通用禁令。

### 5.4 推荐数据面（listen server / 快照模型）

```text
每帧 (client):
  采输入 → 本地预测移动
  Send(UnreliableNoNagle): InputTick { seq, dt, buttons, aim }
  Recv 快照 → 插值远端，和解本地

每模拟 tick (host):
  Recv InputTick（按 seq 去重；连续状态短时缺失策略与离散操作重放规则分开）
  模拟世界
  对每个 client:
      裁剪 AOI
      Send(UnreliableNoNagle): Snapshot { tick, ackedInputSeq, entities[] }
      重要事件 Send(Reliable): Pickup, Door, Seed, Shop
  FlushMessagesOnConnection()
```

输入带 `seq`，快照带回 `ackedInputSeq`，客户端才知道预测从哪一帧重演。没有这个，和解会抖。

### 5.5 其他延迟相关配置

| 配置 | 建议 |
|---|---|
| `k_ESteamNetworkingConfig_NagleTime` | 单位微秒；先测量，只在确有时限的消息或批次上调整，不默认全局设 0 |
| `k_ESteamNetworkingConfig_SendBufferSize` | 默认 512KB；打满会 `LimitExceeded` |
| `k_ESteamNetworkingConfig_SendRateMin/Max` | 以所用 SDK 和运行时查询为准；本项目头文件记载默认 256K，不能写成默认无限制 |
| `k_ESteamNetworkingConfig_TimeoutInitial` | 首次连接超时 |
| `k_ESteamNetworkingConfig_TimeoutConnected` | 已连接后失联判断的毫秒阈值；依据可容忍中断和恢复设计，不等于一局时长 |
| `k_ESteamNetworkingConfig_SDRClient_SingleSocket` | 有 NAT 怪癖时可试：所有中继流量走同一本地端口 |
| `k_ESteamNetworkingConfig_SDRClient_MinPingsBeforePingAccurate` | ping 准确前最少探测次数 |

用 `GetConnectionRealTimeStatus` 看连接质量和 lane 队列；该结构并不直接提供“当前 POP”。多 lane 时应读各自的 `SteamNetConnectionRealTimeLaneStatus_t.m_usecQueueTime`，不能使用连接级队列时间替代。待发送字节、未确认可靠字节、RTT 和应用队列是不同指标，不能混称丢包或输入延迟。

---

## 6. 玩法层 Netcode

四人合作的 RTT 取决于位置、路径和负载，不能统一假定为 30–80ms。手感还取决于采样、主线程、队列、权威模型与呈现。

### 6.1 三种同步策略

| | 确定性锁步 | 快照插值 | 状态同步 |
|---|---|---|---|
| 网上传什么 | 只有输入 | 世界状态快照 | 输入 + 部分状态 |
| 带宽 | `O(玩家数)` | `O(世界大小)` | 介于两者之间 |
| 确定性 | **必须** | 不需要 | 不需要完美确定 |
| 手感 | 最慢的人拖所有人；有输入延迟 | 本地可立刻动；远端有插值缓冲 | 本地可模拟，丢包后靠状态纠正 |
| 作弊 | 对称，难管 | 服务器权威最强 | 看谁有权威 |
| 出错 | desync，整局可能废 | 橡皮筋、拉回 | 局部纠正 |
| 适合 | 2–4 人、房间制、seed 驱动、本地合作已存在 | 射击、开放关卡、非确定物理 | 需要外推又不想全量快照 |

格斗游戏常用的 **rollback** 是锁步的升级：本地先跑，远端输入晚到再倒带重演。手感接近单机，但要倒带整局状态，工程和 CPU 成本都高。

### 6.2 动作 / FPS 肉鸽（推荐）

```text
本地输入 ──立刻驱动本地角色──► 发给 Host
Host 权威模拟 ──快照──► 各客户端
远端角色：根据源样本、到达抖动和误差预算选择插值/有界外推
本地角色：若采用输入预测模型，另实现权威确认与和解
命中：按实际伤害权威决定是否需要延迟补偿
```

要点：

1. **本地响应不额外等待网络。** 仍须测量输入绑定采样至原生效果的延迟；动画先播不等于操作已经生效，也不证明硬件到光子零延迟。
2. **远端平滑按证据调参。** 固定缓冲或有界外推各有代价，不能从 20Hz 直接推出固定 100ms 延迟或“合作可接受”；应分别报告急停、转向、缺包、穿墙及残差。
3. **不因案例名称改换同步架构。** 锁步要求确定性和迟到输入策略，并非只适合低实体数；当前 EtG 不据此改为锁步或全量回滚。
4. **展示预测不授予事务权威。** 物品、商店、首领掉落和结算需要已约定的确认与幂等规则，不能因本地先播就确认获得资源。
5. **先定位等待所在层。** 主线程、GC、图形驱动、网络与应用队列都可能造成停顿；其他游戏的社区报告不能证明当前 EtG 的瓶颈。降低模拟 tick 会改变玩法，不能作为默认性能修补。

上述流程是条件性设计，不表示当前 EtG 已实现输入重演或命中回溯；当前职责与验收边界以实现对照和 GOAL.md 为准。

### 6.3 卡牌 / 回合 / 半即时肉鸽

Slay the Spire 式、商店选 Buff：

- 用 **可靠消息 + 状态机** 即可，不必预测。
- 操作锁在「当前行动者」，其他人只收结果。
- 延迟预算可以到 150–200ms，SDR 中继完全够。

### 6.4 平台动作、需要帧同步的

确定性 + rollback（GGPO 思路）：只发输入，本地先跑，晚到再回滚。带宽极低，但：

- 跨平台浮点确定性很痛；
- 实体/道具状态大时回滚成本高；
- 除非手感要和单机一模一样，否则动作肉鸽别一上来就上。

《以撒的结合》的 Input Delay 设置及社区日志与延迟缓冲设计相容，但本次证据不能排除混合状态修正或 rollback，见第 10 节。

---

## 7. 匹配、主机与迁移

匹配和主机选择，往往比协议更能降延迟。

1. **大厅先换 ping location**，估算两两 RTT，选「到其他人延迟之和最小」的人当 host。
2. **好友房默认延迟最低的人主机**，不要固定房主。4 人地牢还要看 **CPU**：弹幕模拟比 ping 更能拖垮手感。
3. **跨区匹配设硬阈值**：预估 >120ms 就提示或拆房。
4. **Host 迁移是独立能力**：选新主机不等于安全接管，必须处理任期/成员、可靠事务、重复结算和存档权限。没有完整恢复状态与故障验收时，宁可明确结束会话，不能用最近位置快照直接接管。
5. **给玩家连接质量 HUD**，并在跨运营商很差时提示换主机或强制中继。

即使采用锁步，网络拓扑、输入转发、缓冲和主机负载也可能影响各端响应，不能据模型名称断言谁做主机都一样。

---

## 8. 常见坑

- 用 TCP，或把所有东西标 Reliable → 一次丢包，整秒卡顿。
- 对时间敏感消息未明确批处理策略可能增加等待；并非固定多 5–20ms，也不应全局禁用 Nagle，须按消息类别实测。
- 第一次联机才 `InitRelayNetworkAccess` → 玩家以为「连不上」。
- 快照里塞全图实体、粒子、每个子弹的完整 struct → 后期带宽爆炸，表现成延迟。
- 客户端当权威发「我捡到了传说」 → 合作局被刷物品。
- 只显示 Steam 好友「在线」就 `ConnectP2P`，不看 `SteamRelayNetworkStatus_t` / `GetAuthenticationStatus`。
- 测试只在同 Wi-Fi。必须测：跨运营商、手机热点、对称 NAT、丢包 2%。
- 用 `ConnectByIPAddress` 当正式联机。那是开发/局域网；正式走 `ConnectP2P`，否则没有 SDR、没有身份、NAT 全靠自己。
- 锁步游戏允许每人不同 MOD / 不同解锁进度 → checksum 必炸。
- 锁步同一大厅里按 R 重开，旧局帧号还在缓冲区 → 新局输入被当重复丢掉 → desync。
- 地牢 4 人全互连 / 同步每颗子弹 → 发送缓冲打满，后期不可玩。
- 地牢把翻滚做成等 Host 确认 → 手感直接烂。
- 地牢 4 人仍用原版「两人同时贴门」→ 必有人卡在门外。

---

## 9. 独立肉鸽落地顺序

面向动作/射击、listen server 的默认路径：

1. 启动：`InitRelayNetworkAccess` + `InitAuthentication`。
2. 大厅：Steam lobby / 好友邀请，交换 SteamID + ping location。
3. 选 host，`CreateListenSocketP2P` / `ConnectP2P`。
4. 输入不可靠、状态快照不可靠、关键事件可靠。
5. 本地预测 + 插值 + 输入序号和解。
6. 后期再加 lanes、host migration、质量 HUD、可选 dedicated。

若品类更接近以撒（房间制、seed、本地合作已存在），按第 12 节走锁步，而不是硬套快照。

若是《挺进地牢》这种 Unity 弹幕 + 翻滚，按第 13–15 节走 Host 权威 + 事件同步，不要锁步。

先在 GameNetworkingSockets 开源版把 netcode 跑通；Steam 正式包再链 Steamworks 版即可接入 SDR。

---

## 10. 案例：《以撒的结合》为什么联机手感好

### 10.1 结论先讲

对《以撒的结合：忏悔+》（Repentance+），本次可支持的有限判断是：

**存在输入缓冲和状态一致性检查的公开迹象；完整同步模型尚未确认。**

Steam 不会把真实传播延迟消除。输入带帧号、状态校验和、desync 与 Input Delay 选项都不能单独证明“不传世界状态”“绝无回滚”或每台机器使用完全相同的权威模型。

线上合作由 Repentance 主程 `_Kilburn` 从早期 `--networktest` 做起，2024-11 随免费 DLC Repentance+ 正式进菜单（仍标 beta）。PC 后用 `EosCrossplay` 打通 Steam / Epic。传输是 P2P（好友房/公开房自建），不是每局开专用模拟服。

### 10.2 日志说明了什么

社区转述的日志线索包括（不是本次取得的可复核完整运行记录）：

- 输入按 **帧号** 投递：`Dropping input packet for frame we already have`
- 定期比 **游戏状态校验和**，对不上就直接判 desync

下面是纯锁步的示意，不是由这两条线索唯一推出的以撒实现：

```text
每人每帧只发自己的输入（方向、射击、使用、炸弹…）
所有人凑齐「第 N 帧的全员输入」才模拟第 N 帧
模拟完对 checksum
不一致 → DESYNC，局废
```

若确实只传固定大小的输入，带宽可较少依赖实体数，但仍有协议、重传和检查开销。以撒是否传实体修正、实际每秒字节量是多少，需要抓包或可信实现说明，不能写成“带宽几乎为 0”；快照也可通过筛选、差量及事件化控制开销。

社区“谁开房都卡”的体验无法证明主机没有优势，也不能唯一定位为锁步等待；需分离网络、主线程与本地采样。

### 10.3 为什么这套在以撒上特别合适

这些游戏属性可使确定性方案值得评估，但不自动满足锁步前提：

| 游戏本身的属性 | 对联机的意义 |
|---|---|
| 整局由 seed 驱动 | 还需随机调用顺序、资源、状态和模拟过程一致；seed 本身不保证确定性 |
| 模拟频率（以撒的具体频率尚未由本次来源确认） | 较低 Hz 只减少等待对应的帧数，不会减少网络等待的毫秒数；采样量化反而可能增加延迟 |
| 已经有本地 4 人同屏 | 可以复用部分玩法，但远端时钟、迟到输入、加入恢复和副作用隔离仍需实现 |
| 房间制，不是开放大地图 | 进门、切层是天然同步点 |
| 2D、实体虽多但逻辑封闭 | 仍需验证随机数、迭代顺序、浮点与所有副作用，维度不能证明确定性 |
| 好友合作可能更重视响应 | 仍需要结算、物品与存档权威，不能把低反作弊需求当作无需权威 |

不能用不同 Hz 的帧数直接比较手感。90ms 始终是 90ms，且 RTT 不是可以直接代入固定输入缓冲的单程时延。应比较相同起止事件的毫秒延迟和抖动。

### 10.4 用关卡结构藏延迟

来源提到进房门控，但本次未取得足够一手证据确认固定一秒及其因果。切房可以作为同步检查点；不能据此给 EtG 增加固定等待，也不能把超时后放行当作已同步。

等待下一层再准入是可评估的设计；中途加入必须恢复兼容的状态并完成确认。补道具属于具体玩法规则，不能由锁步模型推导，也不据此改动当前 Mod。

### 10.5 输入缓冲的条件性取舍

这是格斗游戏老办法：本地按键先放进缓冲，等远端输入到了，大家同一帧一起执行。

所以你按了不会立刻动，会晚几帧。代价是手感变肉，换来的是：

- 只有完整确定性、相同初态和相同输入序列成立，才能保证相同模拟帧的状态一致；这不保证各端当时显示的是同一帧，也不消除呈现差异
- 对称输入缓冲可以减小主客等待差异，但实际采样、调度与呈现仍须分别测量，不能保证完全公平或零延迟
- 丢包后等待多久取决于冗余、重传、抖动和缓冲，不存在“丢一两个包只多等一帧”的通用保证

1.9.7.9 之后，选项里加了 **Input Delay** 滑条：

| 调法 | 效果 |
|---|---|
| **调低** | 操作更跟手，但网络一抖，角色会瞬移/卡帧 |
| **调高** | 更肉，但更稳，不容易因为抖动停模拟 |
| 社区经验 | 局域网/同城尽量低；跨省常见 **2–3**，别直接拉到 0 |

“调低后更跟手但卡顿”与缓冲不足相容，也可能涉及预测、校正或帧时波动；不能直接认定缓冲小于 RTT。单程到达分布与 RTT、输入采样到画面延迟并不相同。

本次来源不能证明以撒“完全没有 rollback”，也不能量化其状态规模与格斗游戏的倍数差。可确认的设计约束是：完整回滚需要状态保存、恢复、确定性重演及副作用隔离。EtG 当前没有这套已验证基础，不能因为另一作品出现 desync 或 Input Delay 选项就推导其全部实现。

### 10.6 玩法层的优化，比 netcode 更「以撒」

锁步只能保证「一样」。真正好打，靠的是把冲突从规则里拿掉：

1. **金币 / 炸弹 / 钥匙全局一份**，血量和道具各算各的。不会四个人抢钥匙导致状态对不上。
2. **Boss 给每人掉一件**，中途加入按层数补装。少抢底座，少「谁先碰到」。
3. **复活机 + 清层复活**，死人变成旁观/幽灵，不必在战斗中途热加入一个完整角色。
4. **联机用解锁最少的那份存档。** 道具池、角色、标记必须所有人一致，否则 checksum 必炸。这不是客服文案，是确定性硬约束。
5. **强制关 MOD、关控制台、全员同一套 DLC。** 创意工坊一个 `Random()` 顺序不同，局就废。
6. **表情轮盘 + 短聊天。** 锁步局不能靠「你先捡我先走」的即时语音补偿所有信息，UI 得自己给信号。
7. **通关后 Deathmatch 小游戏、Sins 称号。** 把一局的合作收成可玩的结尾，而不是四人同时掉线。

少量玩家的纯输入模型通常带宽较低，但这里的 30Hz、只传输入及具体传输容量均不是本次对以撒的实测事实，不能用来确定当前 Mod 的设计。

### 10.7 他们还在补的坑（仍标 beta）

锁步的代价很诚实：

- 同一大厅里按 R 重开，旧局的帧号输入可能还在缓冲区，新局撞上相同帧号会被丢掉，然后 checksum 炸掉。正确做法是**散厅重建**。
- 一人抖动，四人一起停。
- desync 无法「拉回和解」，没有权威快照可以覆盖。
- 存档曾出现主机/客机写串的问题，联机前建议备份 `Documents\My Games\Binding of Isaac Repentance+`。
- wiki 仍警告：不稳定、输入延迟、desync 可能把存档搞乱。好友房、先备份，是目前最稳的玩法。

修复 desync 和增加 Input Delay 的补丁信息不能证明内部不会采用状态修正，更不能证明未来架构方向。上面的重开及存档问题也须按版本核实，不能由社区报告反推唯一根因。

### 10.8 为什么「感觉很好」

射击肉鸽追求的是「我自己立刻动」；以撒追求的是「我们四个人在打同一局游戏」。后者在合作弹幕里更重要。

当前资料不足以把主观“跟手”归因于某个频率或协议。应分别测本地输入到动作、远端位置跟随、帧时和可靠事务；低 Hz 不减少网络毫秒延迟，房间动画也不是同步已完成的证据。高实体数即使不增加传输量，仍可能增加模拟负载。

---

## 11. 以撒 vs 射击肉鸽对照

下表原为经验模型对照，不能当作这些作品的源码或抓包结论；纯输入和状态同步都可以采用混合设计。

| | 以撒 | 典型射击肉鸽（RoR2 / 枪火 / DRG） |
|---|---|---|
| 同步模型 | 每人跑完整模拟，只同步输入 | 主机跑模拟，同步位置/血量 |
| 延迟处理 | 全员加相同输入缓冲（delay-based） | 本地预测 + 远端插值 |
| 主机优势 | 几乎没有 | 主机手感明显更好 |
| 一人网络差 | **全员一起卡** | 主要卡那一个人 |
| 满屏子弹 | 几乎不占带宽 | 带宽和 CPU 暴涨 |
| 出错表现 | desync，整局结束 | 橡皮筋、拉回、不同步击杀 |
| 模拟频率 | 本次未确认 | 示例可分离输入、模拟与发送频率，需逐作品核实 |
| MOD | 必须关，否则确定性破裂 | 通常能开，但主机模组要一致 |
| 可评估条件 | 房间制、seed、本地合作基础，仍需证明确定性 | 实时动作、本地响应需求，仍需证明预测与校正边界 |
| 传输 | Steam/EOS P2P，包极小 | Steam Sockets + SDR，包随世界变大 |
| 专用服 | 基本不需要 | 后期可选，反作弊/跨区再上 |

当前地牢 Mod 应保留已验证的同步职责；事件化、远端平滑与房间检查点可分别评估，不能由上表直接推出弹丸或伤害权威改造。

---

## 12. 若要做「以撒式」联机，可直接抄的部分

前提：房间制或强 seed、2–4 人、本地合作模拟已经能跑、对「全员手感一致」的需求高于「本地 0 延迟」。

1. **不要把降低模拟频率当作降延迟。** 它可能减少 CPU/带宽，也可能增加采样延迟，必须按毫秒及动作结果对照测试。
2. **只同步输入 + seed + 校验和**，世界状态本地算。
3. **固定输入延迟**（可按 RTT 自适应，并给玩家滑条），不要一上来上 rollback。
4. **把关卡结构作为同步检查点**：以实际准备、确认与一致性门决定能否继续，不用“动画长度 ≥ RTT”替代协议完成。
5. **把竞争资源改成共享或人均一份**，减少「谁先碰」这类竞态。
6. **MOD / 随机源 / 解锁进度必须字节级一致**，否则别开线上。
7. **传输用 Steam Sockets 即可**，锁步包极小，SDR/直连差别不如确定性 bug 致命。
8. **同一大厅不要直接 R 重开**；新一局要清输入历史，或散厅重建。
9. **中途加入等到下一个安全检查点**（下一层、下一房间），并按进度补状态，不要在战斗中插入。
10. **给玩家 Input Delay 滑条 + 连接质量**，并写清楚：调低更跟手但更抖，调高更肉但更稳。

如果是 FPS / 开放关卡 / 非确定物理，不要抄以撒的锁步。回去走第 5–6 节的 listen server + 预测/插值。

对当前 EtG，检查点、会话隔离和恢复状态可借鉴；共享资源、输入缓冲、频率与权威变化都不能直接照搬。尤其第 1 项只是要求按毫秒验证，不是要求降低频率。

---

## 13. 挺进地牢联机：为什么不能原样抄以撒

地牢和以撒都是房间制弹幕，但 Unity 物理和翻滚会卡住锁步。

| 以撒能锁步的原因 | 挺进地牢的现实 |
|---|---|
| 引擎、seed、模拟频率需逐项核实 | Unity 与 `SpeculativeRigidbody` 的实际状态、随机调用和时间推进需要确定性验证，显示帧率不证明锁步可行 |
| 走路射击，3 帧延迟仍能躲弹 | **翻滚是核心**，3 帧延迟 = 滚进子弹里 |
| 子弹按固定逻辑飞 | 子弹「聪明」：知道玩家位置、其它弹、房间规则。玩家坐标差 1 像素，弹幕会分叉 |
| 官方改引擎、关 MOD | BepInEx / Harmony，改不了整棵 RNG 树 |
| 没时间减速 | 有子弹时间、各种 timescale |
| 已有本地 4 人同屏 | 原版合作写死 **2 人**（邪教徒、顶门、相机、`AllPlayers`） |

官方（Brent Sodman）说过 3 人以上太乱才没做。4 人必须自己补相机、穿人、掉落、角色槽。

**结论：抄以撒的「同一间房、同一局游戏」，不要抄「全员等输入再模拟」。**

地牢已经有本地双人合作底座：

- 同一房间、门会封、**两人顶门才开**
- 敌人血量 +40%
- 死人进箱子复活
- 两套 `PlayerController` 跑在同一份模拟里

复用本地 P2 或扩充 `PlayerController` 都是设计选项，不是 4 人的唯一实现。当前 Mod 使用远端展示代理与独立同步职责，不能为套用此文方案重建原生角色槽。

GungeonTogether（<https://github.com/llamerrr/GungeonTogether>）提供了另一实现参考，但未测其高实体负载，不能断言先受限于带宽。NTT 的确定性输入思路、Vampire Survivors 案例的简单 AI/宽容纠偏前提不同，均不构成 EtG 必须禁止弹丸联网的证据。

---

## 14. 地牢 4 人：结构、规则、手感

本节保留的是历史候选架构和玩法讨论，不是当前 Mod 的实现规格。当前已有远端展示代理、生成权威快照和可靠事务；本次性能优化不重建角色槽、不改变资源/伤害/存档权威，也不自动采纳下面的相机及多人平衡建议。

### 14.1 星型 listen server，不要 4 人全互连

```text
C1 ──┐
C2 ──┼──► Host 权威模拟（4 个 PlayerController）
C3 ──┘
```

星型可减少连接和协调数量；全互连的连接数为 `O(n²)`，但四人是否受限于带宽或 CPU 必须实测。不能据人数直接类比另一游戏的负载，也不能只凭显示 ping 选择主机。

```text
Host（权威，完整模拟敌人 / 弹幕 / 碰撞 / 掉落）
  P1 = 本地输入
  P2/P3/P4 = 网上来的 InputTick

Client
  发 InputTick（不可靠）
  本地立刻播自己的移动 / 翻滚 / 开枪（预测）
  收 RoomSnapshot / SpawnEvent
  远端玩家、敌人：插值
  自己被打、开门、捡东西：等 Host 确认
```

### 14.2 数据怎么切

| 数据 | 怎么同步 | 不要做什么 |
|---|---|---|
| 地牢布局 | seed/flow 可作为生成输入，实际布局、拓扑与环境仍要权威核对 | 不得假设同 seed 就相同；当前生成快照及布局门不能删除 |
| 玩家输入 | 60Hz，`UnreliableNoNagle`，带 seq | 不要先走本地再当权威 |
| 自己的翻滚 | 保持现有原生本地响应与判定 | 不能为隐藏展示延迟更改无敌帧或伤害权威 |
| 自己的子弹 | 事件化需要覆盖枪械状态、随机性、修正和命中去重 | 不能仅凭小包示意删除必要状态同步 |
| 敌人子弹 | 按现有同步和判定职责测量，再评估带宽/CPU | 不能将“只发弹幕开始、全部由 Host 判伤”直接当性能修补 |
| 敌人 | Host 权威；10–20Hz 位置+HP，受伤可靠事件 | 不要同步 AI 内部状态机每一帧 |
| 箱子/钥匙/商店 | 可靠 RPC，Host 说了算 | 不要两边都能捡 |
| 开门 | 保持当前集合、确认与布局准入 | 超时不能冒充准备完成；传送策略不是网络调度优化 |

包体意识：

```text
InputTick     60Hz  不可靠   每人 ~20B
FireEvent     可靠/不可靠    gun, pos, angle, seed
HitEvent      可靠           谁打了谁
RoomSnapshot  进门可靠 + 战斗中 10–15Hz 不可靠
```

上面只是载荷示意，未包含消息开销、可靠重传、实体修正或实际发送量。是否打满缓冲要看采样与账本，不能从四支枪直接推断。

### 14.3 原生入房、独立探索与首领集结

当前 EtG 目标保留存活者正常分头探索，不能为了减少同步负载禁止拆队、任意封门，或在等待超时后传送玩家。异屏联机也不要求共用相机。

- 邻房可见或预热不等于首次战斗激活；准入使用实际角色碰撞框，而不是 `nearestRoom` 或视野覆盖。
- 普通房间可由任一合格存活玩家正常进入；死亡、断线、姿态过期与换层需要分别处理，不能沿用旧占用。
- 首领集结是单独的准入状态，保留原生出场与门禁；超时不是强制触发、开门或传送的授权。
- 门槛抖动、分头探索、离房后另一人仍在房内及恢复后的准入都需要双端实机证据，源码规则或离线通过不能替代。

进门可靠快照可作为方案的一部分，但还需完整性、版本、确认和幂等门，且以撒“关门一秒的原因”未经证实。不能只因发送成功就认定双方准备好。

把中途加入限制到下一层可减少恢复状态的复杂度；战斗中加入并非必然失败，但需要完整快照、事务水位、角色生命周期和准入验证。

### 14.4 相机锁房间，不要跟人

社区 `staticcam` 是可选视角方案，不意味着异屏联机四人必须默认共用相机；应按可见范围、弹幕识别和玩家操作验证。

- 战斗中：相机对准房间，略拉远
- 走廊：包住所有存活玩家的包围盒，有最大拉远、有最小像素密度（学 30XX 的 zoom-out）
- 分屏、独立视角与锁房相机各有取舍，NTT 的 `/sepview` 本身就是反例，不能一概禁止
- 每人描边颜色 + Steam 名（以撒线上就是这么认人的）

### 14.5 掉落按以撒改

不开双掉落的 4 人局，体验会先死在第一个宝箱，不是死在延迟。

| 资源 | 4 人建议 |
|---|---|
| 钱 / 钥匙 / 空白弹 | **全局一份**（以撒模型） |
| 枪 / 被动 | 各人背包，谁交互谁拿 |
| Boss 掉落 | 每人一件可作为玩法提案；移动版来源没有证明所有首领枪械/道具都双份 |
| 主动道具 | 底座 1 个，或 Boss 房按人数生成 |
| 清房掉落 | 提高，但不要 ×4 敌人 |

备选：移动版的「背包分开 + 丢地交易」。共享钥匙更省「谁先碰」。

### 14.6 角色、碰撞、数值

- 四人各自选枪手，允许重复角色，别绑邪教徒
- **玩家之间穿人**（以撒就是叠在一起的）。4 个 hitbox 在窄门会卡死
- 友伤关
- 出生点在房间里呈小阵，别叠进墙
- 敌人数量别按人数加。血量大约 `1 + 0.25×(人数-1)`（2 人原版 +40%，4 人大约 +75% 就够）
- 敌人 AI 要显式选目标：最近 / 仇恨 / 随机。原版常盯「the player」，4 人会变成一个人被集火
- 倒地（DBNO）+ 队友拉起；清房/Boss 仍拉活；全灭才败北。原版箱子复活 + 邪教徒一次性心，4 人不够用

原生双人假设值得逐处检查，但“80%”没有统计依据；应按当前远端代理与原生角色的职责改动，不能全局把二改四。

### 14.7 手感：抄以撒的同一世界，留下地牢的立刻翻滚

本地原生响应与远端展示应分开测量；以撒的完整实现未核实，不作为当前改造依据：

**本地（必须跟手）**

- 移动、瞄准、翻滚、开枪动画：按下立刻播
- 保留原生翻滚无敌帧及既有伤害职责，不因远端观感另加无敌窗口
- 自己的子弹本地立刻出膛（FireEvent 同时发出去）

**远端（需独立验证）**

- 分别报告位置误差、残差、可见性和动作时序，不预设固定 50–80ms 缓冲。
- 敌人预警与危险判定必须保持可读、相符；“略晚”不能作为弹幕或首领阶段差异的验收标准。
- 动画、方向、急停与消失都需按同实体、时间轴和命名空间比较，局部截图相似不能证明一致。

不要为远端平滑给本地翻滚增加等待。NTT 的本地瞄准说明可以借鉴职责分离，但不证明 EtG 翻滚属于同一套实现，也不证明硬件到光子为零延迟。

像素碰撞不能因展示平滑而改变。`ackedInputSeq + 位置` 重演属于另一套输入权威设计，不是当前 Mod 已实现的能力，也不是本轮可直接加入的补丁。

禁用客机敌人 AI 或碰撞判定会改变游戏权威，不属于展示平滑修补；只有在相应状态与伤害协议完整设计并验证后才能讨论。

CupHeads 的哨兵具有比较对象、阈值与冷却前提；HP/位置相近也不能证明事务或存档一致。不能用盲目拉回替代当前一致性门。

---

## 15. 地牢开工顺序与 Harmony 钩子

以下是历史从零实现设想，不是当前 Mod 的待办。当前应先定位耗时/排队，再做有回退的局部改动与真实对照；不因本节创建四个原生角色、重写伤害、改变掉落或立即迁移主机。

### 15.1 建议顺序（能打 > 完美）

1. **Host 生成 4 个 `PlayerController`**，本地键鼠先能控 4 个（或 1 真 + 3 AI/回放）。验证相机锁房间、穿人、顶门传送。**没相机和同房纪律，先别接网络。**
2. Steam Sockets 星型：3 客户端只发 `InputTick`，Host 写进对应玩家。先在一个测试房走起来。启动就 `InitRelayNetworkAccess`。
3. 本地预测翻滚 + `ackedInputSeq` 和解。
4. 共享 seed 生成层；进门 Reliable 快照。
5. 敌人 Host 权威；子弹 FireEvent；Boss 按人数掉落；共享钥匙钱。
6. 描边、名字、倒地、下一层加入、mod 哈希校验、Host 迁移。

2 人联机是「把手柄插进原版」；4 人联机是「以撒式房间规则 + 地牢式预测」，原版合作只能当生成第二个玩家的参考实现，不能当架构。

### 15.2 Harmony 优先钩子

- 输入：`BraveInput` / `PlayerController` 每帧动作
- 生成：`Dungeon` / `DungeonFlow` 的 seed
- 开火：`Gun.Shoot` / `Projectile.PostProcess`
- 受伤：`HealthHaver.ApplyDamage`
- 房间：`RoomHandler` 封门、清房、开门
- 拾取：`PickupObject` / `IPlayerInteractable`
- 人数假设：`AllPlayers`、`PlayerID`、`IsPrimaryPlayer`、`coop`、`CameraController`、`GetPlayerClosestTo`

大厅交换：SteamID、ping location、mod 列表哈希、DLC 掩码、版本号。对不上拒绝开局。解锁进度用「双方都解锁的池」，或像移动版联机直接全解锁。

菜单不要暂停战斗（移动版已经这样）。表情/短聊天：弹幕里没法靠语音说「你先捡」。

---

## 16. 其它优秀联机弹幕 / 房间制肉鸽

按和《挺进地牢》4 人弹幕的接近程度排。以撒提供规则，核王座 Together 提供同品类 4 人实现。

### 16.1 Nuclear Throne Together（最该精读）

顶视角、满屏子弹、2–4 人、从本地合作改成线上——和地牢几乎同一题。作者 YellowAfterlife 后来进了 Vlambeer，并且亲自写过为什么只传输入、为什么瞄准不能加延迟。

关键结论：

- 作者选择确定性输入同步以控制高实体数开销；这是该实现的取舍，不证明所有弹幕游戏都无法传状态。
- 延迟分摊；**相机和瞄准不加延迟**。
- `/delay` 同时是输入延迟和抖动预算；一人卡则全员等。
- 舒适区约 100ms delay / 200ms ping。
- desync 掉线并写 dump（`/tracksync`）。
- Steam P2P 免端口；非 Steam 4 人连通性不稳。
- 线上默认可分视角（`/sepview`）。
- YAL 原话（2025-12 Steam 论坛）：**NTT 用 lockstep（基于输入延迟）。这对免费 mod 是常规，但对商业动作游戏不够好。rollback 或非确定性 netcode 要大改，还会伤现有 MOD。**

对地牢可借鉴，但需验证前提：

1. 避免无依据的逐帧全量状态，按实际载荷与确定性决定事件或状态同步。
2. 保持本地瞄准/相机响应；NTT 的论述不能直接证明 EtG 翻滚或硬件到光子的“0 延迟”。
3. 保留 desync 诊断，同时注意 `/tracksync` 自身可能降低帧率。
4. 用 Steam Sockets + SDR，别走裸 UDP。

不要抄：全员停等最慢的人。地牢翻滚是 60fps 帧精确，比 NT 更不该全员加 delay。

### 16.2 Vampire Survivors 官方 4 人线上

不是房间制，弹幕量却是 4 人合作里公开讲得最清楚的（coherence 案例）。

- 400 怪 / 4 人，每人模拟 100 只
- 案例使用 **敌人位置 1Hz 同步、本地 60Hz 预测**，前提是简单追踪 AI、宽容视觉误差；不能照搬 EtG 首领和弹幕
- 目标玩家变了才同步
- P2P + 云托管兜底；合作允许较大视觉误差
- DLC 必须全员拥有；升级 UI 按人数合并；死人观战
- 线上可自由走图，进 Boss 房会拉人

可抄：不要同步每颗弹/每只怪的逐帧位置；DLC/MOD 哈希不一致就拒连；UI 事件用有序可靠通道。  
不可抄：自由拆队；每人模拟一部分敌人（地牢房间 AI 会分叉）。

### 16.3 CupHeads（Unity 本地合作 → 线上，工程最像地牢 mod）

Cuphead 官方没有线上。这个 BepInEx/Harmony mod 把 P2 输入从网上喂进原版合作槽。

- Host 主导世界；客人当 Player Two，但默认 `LatencyFriendlyDamage=true` 是混合受伤职责，不是所有伤害都由 Host 结算
- 远端子弹只画拖尾**不算伤**（防双重结算）
- Boss 血量走游戏自己的受伤路径
- 进关等待客人加载、10s 超时放行是该项目策略，不能移植为 EtG 布局准入
- 哨兵约每 2s 检查、连续两次不符、纠偏后约 10s 冷却，比较对象是远端代理；不是任意状态都可拉回
- 按 ping 做抖动缓冲；版本不一致拒连
- 玩法仍是原版两个槽，但代码不要假设永远只有一个远端玩家

可借鉴分离表现与权威、加载确认、版本握手及有界诊断；不能直接复制其超时放行、伤害模型或哨兵纠偏。地牢四人不以四个原生 `PlayerController` 为必要条件。

### 16.4 挺进地牢移动版官方异屏联机

移动版已有双人异屏模式；当前引用是社区维基的玩法说明，不是官方网络实现文档，也不能直接外推四人规则。

- 来源描述分背包、部分掉落分开结算与丢地交易；其首领掉落段仍写“其余道具和武器由率先交互方获得”，不能概括为所有首领物品一人一份
- 血量 +40%（沿用主机版 2P）
- 来源描述联机默认全解锁；“避免图鉴分叉”是推测目的，不是已证实的技术因果
- 菜单不暂停战斗
- 聊天框

### 16.5 其它值得扫一眼

| 游戏 | 人数 / 类型 | 为什么看 |
|---|---|---|
| **30XX** | 2 人，洛克人式肉鸽 | 两人分开时**相机拉远包住所有人**，不分屏 |
| **Ravenswatch** | 4 人，等距动作肉鸽 | P2P 失败走劣质中继后丢包、高 ping、「打不到的怪」→ 该用 SDR |
| **Children of Morta** | 2 人 P2P | 从本地合作加线上的产品流程；存档在 Host，客人可拷贝 |
| **Hades II** | 本文未提供已核实的合作实现来源 | 不作为合作人数或 netcode 的技术证据 |
| **Inkbound** | 4 人 | 实时偏战术，服务器权威；「合作不拆队」有参考 |
| **Alien Swarm: Reactive Drop** | 4 人 | 大量弹/火，listen server；「Host 模拟、客机预测自己」 |
| **Serious Sam** | 4 人+ | 经典满屏敌人合作；证明弹幕合作可以不对每颗弹做比特同步 |

不太建议当主参考：Halls of Torment / Soulstone Survivors（幸存者模板，和房间制躲弹不是一回事）；Spelunky 2 / 格斗 rollback（工程对 Harmony mod 过重）。

### 16.6 你该抄谁的哪一层

| 层 | 抄谁 | 不要抄谁 |
|---|---|---|
| 房间纪律、掉落、进门拉人、下一层才加入、关 MOD | **以撒 4 人** | Vampire Survivors 的自由拆队 |
| 子弹不上网的理由、瞄准 0 延迟、delay 滑条、4 人 P2P 痛点、desync dump | **Nuclear Throne Together** | NTT 的「全员停等最慢的人」 |
| Unity/Harmony、喂进本地合作槽、远端弹只表现、进关等待、HP 哨兵 | **CupHeads** | 只做 2 槽就停 |
| 带宽：低频纠偏 + 本地预测；DLC 必须一致 | **Vampire Survivors / coherence** | 每人模拟一部分敌人 |
| 分背包、部分分开结算、联机全解锁 | **地牢移动版的社区玩法说明** | 不证明所有 Boss 物品双掉落，也不是四人或底层协议证据 |
| 相机包住所有人 | **30XX** | 分屏、跟一个角色 |
| 传输 | Steam Sockets + SDR | 老 `SendP2PPacket`、GungeonTogether 的全量子弹同步 |

一句话：以撒提供**四人同房的社会规则**；核王座 Together 提供**弹幕不能传状态**的证明和「瞄准不加延迟」；CupHeads 提供**Unity 模组怎么把网上手柄塞进本地合作**；吸血鬼幸存者提供**4 人弹幕的带宽上限**。地牢 4 人应该是这四者的杂交，而不是复刻其中任何一个的协议。

---

## 17. 参考链接（完整出处）

以撒官方没有公开 netcode 白皮书。下面这些是能还原「锁步 + 输入延迟 + checksum」的一手/二手材料，以及同品类联机弹幕出处。

### 17.1 Steam / 传输

- [Steam Networking](https://partner.steamgames.com/doc/features/multiplayer/networking)
- [ISteamNetworkingSockets](https://partner.steamgames.com/doc/api/ISteamNetworkingSockets)
- [ISteamNetworkingUtils](https://partner.steamgames.com/doc/api/ISteamNetworkingUtils)
- [steamnetworkingtypes](https://partner.steamgames.com/doc/api/steamnetworkingtypes)
- [Steam Datagram Relay](https://partner.steamgames.com/doc/features/multiplayer/steamdatagramrelay)
- [GameNetworkingSockets（开源）](https://github.com/ValveSoftware/GameNetworkingSockets)
- [Steamworks SDK v1.44 新网络 API 公告（含 SDR 改善 ping 的统计）](https://steamcommunity.com/groups/steamworks/announcements/detail/1791775741704351698)

### 17.2 Netcode 理论

- [Glenn Fiedler — Deterministic Lockstep](https://www.gafferongames.com/post/deterministic_lockstep/) — 只传输入；全员同一模拟
- [Glenn Fiedler — Snapshot Interpolation](https://gafferongames.com/post/snapshot_interpolation/)
- [Glenn Fiedler — State Synchronization](https://gafferongames.com/post/state_synchronization/)
- [mas-bandwidth — Choosing the right network model](https://mas-bandwidth.com/choosing-the-right-network-model-for-your-multiplayer-game)
- [GGPO Rollback SDK](https://www.ggpo.net/) — 以撒没走这条；地牢 60fps 翻滚若以后要「更跟手」才值得看
- [Ars Technica — Delay-based vs rollback](https://arstechnica.com/gaming/2019/10/explaining-how-fighting-games-use-delay-based-and-rollback-netcode/) — 以撒是 delay-based，不是 rollback

### 17.3 以撒：能证明同步模型的日志与社区拆解

这些是最硬的技术证据。

| 资料 | 链接 | 能看到什么 |
|---|---|---|
| Steam 指南：Online Co-op Desync | https://steamcommunity.com/sharedfiles/filedetails/?id=3793164737 | 帧号输入、`Dropping input packet for frame we already have`、checksum mismatch、RNG checksum 与全局状态 checksum 分开、同一大厅按 R 重开会撞帧号 |
| 同上（镜像） | https://steamsolo.com/guide/online-co-op-desync-cause-evidence-and-workaround-the-binding-of-isaac-rebirth/ | 同上，阅读更方便 |
| Steam 指南：Input Delay 滑条 | https://steamcommunity.com/sharedfiles/filedetails/?id=3575165792 | 官方加了手动 Input Delay；调到 0 更跟手但会瞬移；有人建议 3；「谁主机都一样卡」 |
| 镜像 | https://steamsolo.com/guide/input-lag-input-delay-fix-how-to-fix-control-delay-in-online-co-op-repentance-the-binding-of-isaac-rebirth/ | 同上 |
| 联机 MOD 如何避免 desync | https://github.com/Risonna/Isaac-Online-Mods-No-Desyncs | 社区兼容性说明；随机调用与状态分歧值得检查，但不足以证明完整锁步协议或没有状态修正 |

日志关键字（`Documents\My Games\Binding of Isaac Repentance+\online_logs\desyncs`）：

```text
Dropping input packet for frame we already have
Checksum mismatch
Desync detected
RNG Start Seed
Player 0 Global RNG
Processing pending joins
Received Join New Game message
```

### 17.4 以撒：官方补丁（行为，不是原理）

| 资料 | 链接 | 和联机相关的点 |
|---|---|---|
| Steam 新闻总页（搜 Input Delay / desync） | https://store.steampowered.com/news/app/250900 | 1.9.7.9 左右加入手动 Input Delay；大量具体道具 desync 修复 |
| 含 Input Delay 的那次补丁 | https://store.steampowered.com/news/app/250900?emclan=103582791436265228&emgid=511824140485787667 | `Added an in-game option to manually adjust input delay in online matches` |
| Repentance+ 1.9.7.6 #IsaacOnline | https://steamcommunity.com/ogg/250900/announcements/detail/4470480602670303858 | 大厅过滤、密码房、Wavy Cap 联机只作用于使用者（特效按玩家隔离） |
| Sinvicta 视频：INPUT DELAY HAS BEEN FIXED 1.9.7.9 | https://www.youtube.com/watch?v=rVW8MRpWqxs | 社区对滑条的理解 |
| PXTU：Input Delay 选项讲解 | https://www.youtube.com/watch?v=po5eOTnIq-c | 低延迟更跟手但更吃网络，高延迟更稳更肉 |

### 17.5 以撒：玩法规则（比协议更值得抄）

| 资料 | 链接 | 可抄的规则 |
|---|---|---|
| 灰机 Wiki：Online | https://isaac.huijiwiki.com/wiki/Online | 用解锁最少的存档；进门关门约 1 秒；中途加入等下一层；通关 Deathmatch |
| Fandom：Repentance Co-Op / Online beta | https://bindingofisaacrebirth.fandom.com/wiki/Repentance_Co-Op | 共享钱钥匙炸弹，血量和道具独立；成就/存档警告 |
| Fandom：Repentance+ | https://bindingofisaacrebirth.fandom.com/wiki/The_Binding_of_Isaac:_Repentance%2B | 仍标 beta；desync/存档风险；联机专用改动 |
| Wiki.gg：Online (open beta) | https://bindingofisaacrebirth.wiki.gg/wiki/Online_%28open_beta%29 | 同上英文 |
| Fextralife：Multiplayer | https://bindingofisaac.wiki.fextralife.com/Multiplayer | 4 人线上；表情轮盘；进度归主机/客人存档隔离的说法（和灰机「最少解锁」不完全一致，以灰机/官方补丁为准） |
| PCGamingWiki | https://www.pcgamingwiki.com/wiki/The_Binding_of_Isaac:_Rebirth | P2P / 自建房；无专用服 |
| Playnews：4 人联机与 Steam–Epic 跨平台 | https://www.playnews.gg/en/guides/the-binding-of-isaac-repentance-the-guide-to-4-player-online-co-op-and-steam-epic-crossplay | `OPTIONS.INI` 里 `EosCrossplay=0/2/3`；DLC 必须齐；禁止创意工坊 |
| 1.9.7.16 跨平台更新（17173） | https://news.17173.com/content/04112026/175052092.shtml | EOS 跨 Steam/Epic |
| Noisy Pixel 上线稿 | https://noisypixel.net/the-binding-of-isaac-rebirth-repentance-plus-update/ | Boss 每人掉一件；中途加入补装；复活机；关 MOD |

历史：联机最早是 Repentance 主程 `_Kilburn` 做的 `--networktest`，被 desync 卡住后才进官方菜单。英文二次整理：<https://en.namu.wiki/w/아이작의%20번제:%20리버스/Co-op>（搜 Online / Kilburn）。早期 Steam 启动参数 `--networktest` + 控制台 `netstart [SteamID]`，全员同一 MOD。正式版改成 Online 菜单并强制关 MOD。

### 17.6 Nuclear Throne Together

| 资料 | 链接 | 关键结论 |
|---|---|---|
| 发布博文（原理） | https://yal.cc/introducing-nuclear-throne-together/ | 弹幕没法传状态 → 锁步只传操作；相机和瞄准不加延迟；约 100ms delay / 200ms ping |
| FAQ：delay / desync / 4 人 | https://yal.cc/r/17/ntt/ | 一人卡则全员等；`/delay`；desync dump；Steam P2P；非 Steam 4 人连通性不稳；`/sepview` |
| itch 页面 | https://yellowafterlife.itch.io/nuclear-throne-together | 4 人；低延迟推荐 |
| IDNTG 介绍 | https://idntg.com/NTT | 版本必须一致；P2P，一人不稳全员遭罪 |
| YAL 在 Steam 论坛（2025-12） | https://steamcommunity.com/app/242680/discussions/0/689743223076176236/ | lockstep 对免费 mod 常规，对商业动作游戏不够好 |
| RPS 报道 | https://www.rockpapershotgun.com/nuclear-throne-online-co-op-mod | 没源码、反编译；Vlambeer 知情 |

### 17.7 Vampire Survivors / Cuphead / 地牢 / 其它

| 资料 | 链接 | 用途 |
|---|---|---|
| coherence：VS 线上案例 | https://coherence.io/blog/tradecraft/vampire-survivors-online-coop-case-study | 1Hz 纠偏、分布式模拟、4 人带宽 |
| PC Gamer 对 VS 线上的引用 | https://www.pcgamer.com/games/action/vampire-survivors-free-roaming-online-mode-is-available-to-play-in-beta-now-and-theres-an-official-boardgame-coming-too/ | 怪有本地物理，很难在网上并发 |
| CupHeads README | https://github.com/Germanized/CupHeads | Unity/Harmony、Host 权威、远端弹只表现 |
| CupHeads `MultiplayerSession.cs` | https://github.com/Germanized/CupHeads/blob/main/CupheadOnline/MultiplayerSession.cs | 不要假设永远只有一个远端玩家 |
| Cuphead Together WIP | https://gamebanana.com/wips/102689 | 中继只转发，不跑游戏 |
| 地牢移动版联机 | http://etg-xd.wikidot.com/online-mode | 社区玩法说明：分背包、部分分开结算、全解锁；非底层协议证据 |
| 地牢 PC 本地 2P | https://enterthegungeon.wiki.gg/wiki/Co-op | 顶门、箱子复活、+40% 血 |
| Reddit：staticcam 指南 | https://www.reddit.com/r/EnterTheGungeon/comments/slbqqu/fix_coop_guide | 2P 锁房间相机 |
| Coop_View | https://github.com/kleirof/Coop_View | 第二视角 |
| GungeonTogether | https://github.com/llamerrr/GungeonTogether | 可看架构，别抄「同步所有子弹」 |
| 30XX 评测（相机拉远） | https://www.gamespot.com/reviews/30xx-early-access-review/1900-6417644/ | zoom-out 包住所有人 |
| Ravenswatch 中继问题 | https://www.eprison.de/spiele/ravenswatch/steam-news/5382426458977633669/7898/2201.html | 劣质中继 → 打不到的怪 |
| Children of Morta 线上指南 PDF | https://www.11bitstudios.com/11bitfiles/Children_of_Morta_ONLINE_COOP_GUIDE.pdf | 本地合作加线上的产品流程 |

---

## 附：给实现用的速查

### A. 启动

```cpp
SteamNetworkingUtils()->InitRelayNetworkAccess();
SteamNetworkingSockets()->InitAuthentication();
```

### B. 发送标志怎么选

```text
实时输入 / 快照     → UnreliableNoNagle
过期就扔的不可靠   → UnreliableNoDelay
必须到达的事件     → Reliable
tick 末尾          → FlushMessagesOnConnection 或最后一条带 NoNagle
```

### C. 品类 → 模型

```text
2–4 人 FPS / 3D 动作肉鸽          → Listen server + 预测 + 插值
卡牌 / 回合 / 商店选择              → 可靠 RPC + 状态机
房间制 2D、已有本地合作、seed      → 评估确定性；不能只凭这些条件选择锁步
帧精确平台 / 格斗手感              → 有完整保存/恢复/重演基础时评估 GGPO
排位 / 反作弊 / 持久世界           → 专用权威服 + SDR HDS
挺进地牢 4 人（Unity 弹幕+翻滚）   → 保留现有权威与本地输入，按证据优化发送和展示
核王座 Together 式弹幕             → 作者描述锁步式模拟，瞄准/相机本地处理
```

### D. 以撒式锁步最小数据

```text
InputPacket {
  frame      u32
  playerId   u8
  buttons    u16     // 方向、射击、道具、炸弹、丢弃…
  analog?    optional
}

ChecksumPacket {
  frame      u32
  hash       u64     // 房间实体、RNG、资源的压缩校验
}

HelloPacket {
  seed       u32
  dlcMask    u32
  unlockHash u64     // 或直接约定「用解锁最少的存档」
  version    u32
}
```

同一 `frame` 的输入只能收一次。新一局必须清 input history，或换新大厅。

### E. 地牢 4 人最小数据

```text
HelloPacket {
  version      u32
  modHash      u64
  dlcMask      u32
  pingLocation string
}

InputTick {
  seq        u32
  playerId   u8
  buttons    u16      // 移动、翻滚、射击、互动、空白弹…
  aim        int16    // 角度，量化
}

FireEvent {
  seq        u32
  playerId   u8
  gunId      u16
  pos        vec2
  angle      int16
  seed       u32
}

HitEvent {
  srcId      u8
  dstId      u16      // 玩家或敌人 netId
  damage     u16
}

RoomSnapshot {
  tick           u32
  ackedInputSeq  u32[4]
  seed           u32
  roomId         u16
  entities[]     { netId, pos, hp, state }
}
```

Host 选「到其他人延迟之和最小、且 CPU 够」的人。进门发 Reliable 全量快照；战斗中 10–15Hz 不可靠增量。

---

*文档整理自 Steamworks 官方文档、GameNetworkingSockets、Glenn Fiedler 网络物理系列、《以撒的结合：忏悔+》社区日志/补丁、YellowAfterlife 的 Nuclear Throne Together 博文与 FAQ、coherence 的 Vampire Survivors 案例，以及 CupHeads / 地牢移动版联机资料。锁步实现细节以游戏日志与官方补丁为准；Nicalis 未公开完整 netcode 白皮书。*
