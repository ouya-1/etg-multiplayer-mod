# #17 已完成主机反射结果的客户端副本

日期：2026-10-12。关联 [#17](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17)、
[#6](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/6)、
[#4](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/4)。
开始范围已登记于 [评论 205](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17#issuecomment-205)。
源码基线、构建 HEAD 均为 `d2ee0c1a4778b9f6ee04846bffb599c9a5104846`。
输入、结果哈希和逐轮清理见[同名 JSON](issue17-reflection-replicas-20261012.json)。

## 本轮实现

- 增加不可变结果副本与独立 `Snapshot=7` 消息。97 字节头携带租约、持有者、世界序号水位、
  状态哈希及 190/206 字节观测；原六类消息的 140 字节头不变。
  Snapshot 只有 authority -> peer 路由，没有 Request、Invocation 或 Grant，不授予模拟权。
- 主机最外层已知父调用者完成后采样并刷新世界缓存，再提交结果。
  仅当前、稳定、已执行、无待结束父 scope、可编码的结果允许发布。
  每 peer 每 Tick 最多发布四个新版本；窗口满不标已发，通道重建重新发布，退休世界 id 清理版本表。
- 客户端业务 Tick 使用真实 Peek/Consume，每次最多消费八条 Snapshot；物理接收仍只认证存储并 ACK。
  未知世界元数据留在有界 inbox，已有 pending 元数据可先挂结果；非 Snapshot 队头不被丢弃。
  remove tombstone 可消费并丢弃结果，不复活弹丸，不增加无界缓存或超时丢失策略。
- 同一命名空间内拒绝旧租约，同版必须持有者、水位、哈希和字节全等。
  结果水位排除之前的 0x30；已有更新世界样本则保留运动、伤害和外观，不倒退。
  保留观测没有携带的世界 flip 位。主机刷新缓存避免旧值被装入新序号包。
- Agunim 标量仅对远端双表精确绑定、未隔离对象临时停模恢复，finally 再核对对象/刚体/角色/隔离。
  保留原 enabled 与 remote Update 闸门，不修改 Owner/Shooter、不恢复敌碰撞或委托图。
  不兼容配置计为恢复拒绝，不逐帧重复写入，也不伪称完整恢复。
- 两个旧回归 runner 直接绑定原输入前后 SHA256，取消整套源码复制；新增 typed 字段依赖明确编译。
  旧 authority 夹具只断言没有结果副本，旧 Source 条件编译兼容，不代替新副本业务测试。

## 失败与验证

原生钩子夹具执行 13 个完整产品源、28 个原文世界成员，共 28 项输入。
它运行 CLR Harmony、真实消息编解码/投递以及世界 Broadcast/Handle/Tick/Apply/Remove 等成员；
Unity、游戏 ReflectBullet/父方法体、资源发现/实例化和物理发送是显式替身。
回环 UDP 仅投递夹具真实执行，不是 Steam 或游戏进程网络。

| 执行 | 检查 / 失败 | 结论 |
| --- | --- | --- |
| 初始 native r1/r2 | 176 / 0 | 当时模型误给客户端主机楼层计数，不能充当最终客户端证明 |
| transport r1 | 58 / 1 | `FAIL transport-game-envelope-Snapshot: Business message enqueue failed.` |
| transport r2 | 58 / 0 | 只修夹具主机发送方向，不放宽产品路由；另有 7 项 AST 接线 |
| delivery r1 | 78 / 0 | 全部七类消息、截断/畸形/租约/路由、92 个真实回环 UDP 数据报 |
| client-floor before | 176 / 13 | 先收紧角色字段模型，再复现产品错误 |
| client-floor after | 176 / 0 | 产品检查改为 `myFloor`，同夹具通过，原 157 控制及 19 副本检查保留 |
| player-shots / identity | 61 / 0、80 / 0 | 真实提取产品路径的离线兼容回归 |
| authority r1/r2 | 16 / 10 | 旧客户端主动反射反例依旧失败 |
| retirement r1/r2 | 182 / 4 | 精确保留退休提案四个反例 |
| BuildOnly r1/r2 | 编译退出 0 | 299 源码、63 PNG、17 引用，只构建、不部署 |

楼层问题来自真实角色字段：`BeginHostFloor` 写 `hostFloorCounter`，
客户端 `AcceptFloorDescriptor` 写 `myFloor`，传输 scope 本来使用角色对应字段。
新结果消费者却误用 `hostFloorCounter`；初始夹具也错误给客户端设置该值，掩盖了错误。
修正夹具为 `myFloor=主机楼层、hostFloorCounter=0` 后得到 13 个真实副本路径失败，
再只修消费者的楼层字段。前后输入、失败文本和初始绿色均保留，不改写历史。

19 项副本检查包括完成结果与旧/新世界包顺序、父后处理/异常、不重执行、
同一发送通道填满 16 窗口后由真实 ACK 释放再发布、独立 peer/重连重发、
未知元数据/pending、remove、重复/冲突/旧租约、错误绑定/楼层、uint 序号回绕、
flip 位、Agunim 标量、配置不匹配、禁用对象及更换对象后的恢复。
`-ExpectFailure` 的 wrapper 退出 0 只表示预期失败得到复现；实际测试退出仍为 1。
本轮没有编译变异，不把检查数量或绿灯当完成率。

## 身份与边界

- 最终产品：299 C#，7,623,833 字节，独立核对 135,908 物理行。
  构建原回执的 `sourceLines=129443` 为 `Measure-Object -Line` 的排除空行口径，原回执不改写。
- 最终构建 382 项输入前后哈希及实际响应输入集合一致。
  当前候选 SHA256：`20D9153C14DC2977F99048F6B3789B21435478A15943210AAFB7525DEC80AF03`。
  r1 候选 `5A7B970BEE25D0C3C0D1F2428D453731AF6886B69E286B89FC38B42DEA9BE779`
  被正常共享构建替换，没有复制为另一套快照。
- 正式 DLL 仍为 3,739,648 字节、
  `28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4`。
  没有部署、启动游戏、沿用 V47 授权或新增原生接受检查点。
- 结果副本只描述主机已经完成的反射，不能给首次未反射对象发初始租约。
  原六种客户端请求/释放/授权/执行结果业务尚未接入；
  190/206 字节观测仍不是原生完整组件图，存储 ACK 不是执行。
- 旧 16/10 与退休四反例保持开放。客户端原生请求、首次租约取得、旧端停止、
  唯一授权、必要状态、同步父调用者、Agunim 正反连续、音效/VFX/伤害/统计/碰撞、
  真实四端故障与默认后端终验都没有被本轮替代。未验证新旧插件混跑。

## 逐轮清理

每轮后先核对绝对路径位于工作区 local、祖先和子项无重解析点、无活跃进程或输入依赖，
再仅用 PowerShell `Remove-Item -LiteralPath` 删除明确的 EXE/提取源。
下表目录均位于 `local/`，没有删除正式插件、游戏资源、存档、配置或 `.codegraph`。

| 目录 | 清理前 -> 后字节 | 状态 |
| --- | --- | --- |
| issue17-reflection-replicas-native-20261012-r1 | 248862 -> 248862 | BLOCKED |
| issue17-reflection-replicas-delivery-20261012-r1 | 111439 -> 111439 | BLOCKED |
| issue17-reflection-replicas-transport-20261012-r1 | 155463 -> 155463 | BLOCKED |
| issue17-reflection-replicas-native-20261012-r2 | 248862 -> 31096 | 删除 2 文件 |
| issue17-reflection-replicas-transport-20261012-r2 | 155159 -> 17536 | 删除 2 文件 |
| issue17-reflection-replicas-authority-20261012-r1 | 87572 -> 13275 | 删除 2 文件 |
| issue17-reflection-replicas-player-shots-20261012-r1 | 212335 -> 58129 | 删除 2 文件 |
| issue17-reflection-replicas-retirement-20261012-r1 | 250184 -> 32418 | 删除 2 文件 |
| issue17-reflection-replicas-identity-20261012-r1 | 298854 -> 78796 | 删除 2 文件 |
| issue17-reflection-replicas-authority-20261012-r2 | 87572 -> 87572 | BLOCKED |
| issue17-reflection-replicas-client-floor-20261012-before | 251071 -> 251071 | BLOCKED |
| issue17-reflection-replicas-client-floor-20261012-after | 248898 -> 31132 | 删除 2 文件 |
| issue17-reflection-replicas-retirement-20261012-r2 | 250184 -> 32418 | 删除 2 文件 |

合计 2,606,455 -> 1,149,207 字节，已删 16 文件 / 1,457,248 字节。
五个范围的删除调用在执行前被拒：`rejected: blocked by policy`；
9 个可再生 EXE/提取源共 749,852 字节仍残留，未改方法、重试或绕过旧 BLOCKED。
其余 399,355 字节为 inputs/spans/result/test.log、传输 wiring 及玩家编译警告的必要身份和结果。

两个 `local/issue17-reflection-replicas-build-20261012-r1`、
`local/issue17-reflection-replicas-build-20261012-r2` 各只保留 111,136 字节输入/结果/构建日志。
加当前共享候选 3,815,424 字节和响应 44,558 字节，共 4,082,254 字节。
这与上述 CLR 测试范围分开计量，共享 build 只计一次，不累计旧候选；
没有额外源副本或缓存，报告自身不计入测试目录占用。
