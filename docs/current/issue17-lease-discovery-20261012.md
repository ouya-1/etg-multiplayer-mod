# #17 首次租约非执行查询与暂停交接

日期：2026-10-12。关联 [#17](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17)、
[#6](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/6)、
[#4](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/4)。
范围评论为 [211](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17#issuecomment-211)。
修改及只构建基线为 `49de81ddef4535472861c419a10dd52811a9b2bb`。
本轮 6 个产品文件、7 个测试文件，另保存本证据、当前状态、接续入口和实现台账。
提交身份以本文件所在提交和 Issue 结果评论为准，不把构建基线写成最新远端。
用户要求保存后暂停并在新会话沿用完整 Goal；不是完成整个 Issue 或整体目标。

## 实现与验收边界

- 认证 0xC1 投递内新增独立 `LeaseQuery=8` / `LeaseReply=9`，状态为
  Query/Available/Busy/Unavailable。查询及负回复 16 字节，可用回复 99 字节；
  旧事务和 Snapshot 格式不变。查询不含执行请求、grant 或反射参数。
- 客户端主动取得普通远端弹丸的初始租约，关联连接、流、世界记录、原生对象和 nonce。
  移除、池化、换流、身份变化及查询超时拒绝旧查询；nonce 耗尽不绕回。
  每 0.05 秒最多 4 项，pending 上限 16，超时 2 秒，负回复退避 0.25 秒。
  轮转调度覆盖 40 个均不可用对象，不让前缀持续占据机会。
- 主机复用 `EnsureHostProjectileReflection(Projectile p)` 初始化 Version1 元数据。
  查询不 Capture 新弹丸、不退休旧对象、不执行反射、不停模，不授予任何执行权。
- 缺世界元数据的已提交 Snapshot 按 id 暂存，每 peer 最多 16 项；保留最新无冲突版本，
  元数据到达后应用。满额继续 inbox 背压，不丢结果、不把暂存当作应用完成。
- Request/Release/Grant 等客户端原生业务仍未接入。不能用本地先副作用后申请、
  同步 RTT 阻塞、只异步重放 ReflectBullet 或 0x77 视觉通道替代完整权威闭环。

## 已执行验证

以下路径均位于仓库 `local/`，表中数字为检查数 / 失败数，不是完成率。
输入和结果 SHA256、逐轮容量见[同名 JSON](issue17-lease-discovery-20261012.json)。

| 输出目录 | 结果 | 证据边界 |
| --- | --- | --- |
| `issue17-lease-discovery-native-20261012-05` | 215 / 0 | 17 完整产品文件、33 输入；真实 CLR Harmony、认证握手/投递、查询及副本业务 |
| `issue17-lease-discovery-delivery-20261012-01` | 89 / 0 | 100 个真实回环 UDP 数据报；不是游戏或 Steam |
| `issue17-lease-discovery-transport-20261012-02` | 63 / 0 | 7 项 AST 接线；本套件的查询业务回调仍为替身 |
| `issue17-lease-discovery-player-20261012-01` | 121 / 0 | p131，summary 与 runner 计数一致；玩家生产 CLR 夹具 |
| `issue17-lease-discovery-authority-20261012-01` | 16 / 10 | 旧客户端反射仍被世界样本回写，实际 testExit=1 |
| `issue17-lease-discovery-retirement-20261012-01` | 221 / 4 | 精确复现旧退休提案四项反例，实际 testExit=1 |

后二者 ExpectFailure 包装退出 0 仅表示预期失败复现，不能记 PASS。
Unity、原生 ReflectBullet/父方法体、资源实例化、实体身份及物理/世界封包边界
均有显式替身；不是原生池化、真实网络竞争、Steam 或原生四端终验。
没有新增独立工作者审查成果：本轮工作者启动失败后已回收，用户接管旧终端未操作。

失败演变原样保留：

1. native01 为 206/1：
   `FAIL lease-discovery-native-pool-reuse-invalidates-query: Pooled replica retained its old lease query.`
   补入池化租约退休后 native02 为 206/0。
2. native03 为 208/2：40 个对象只查询 12 个；
   `FAIL lease-discovery-unavailable-prefix-does-not-starve-later-objects: Unavailable objects starved later lease queries: queried=12, total=40.`
   另有
   `FAIL lease-discovery-missing-world-snapshot-does-not-block-reply: Missing world metadata blocked the following correlated lease reply.`
   随后补入轮转和有界暂存。
3. native04 为 215/3：无效时钟夹具错误要求已被准入拒绝的业务回复仍被消费。
   修正为拒准入、不缓存、保留 pending，恢复有效时钟后可处理；native05 为 215/0。
   旧失败回执和报错仍保留，不把该轮写成产品出现了已缓存的非有限时钟租约。
4. transport01 与 transport02 均为 63/0；后者绑定最终变更。没有重写前轮输入身份。

## 只构建身份

`local/issue17-lease-discovery-build-20261012-01` 中 BuildOnly 退出 0。
300 C#、7,646,215 字节、136,310 物理行、63 PNG、17 引用、383 输入；
输入前后 SHA256 和实际响应输入集合一致。未部署、未启动游戏。

| 产物 | 字节 | SHA256 |
| --- | --- | --- |
| 正式 `BepInEx/plugins/EtgMultiplayerMod.dll` | 3,739,648 | `28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4` |
| 未部署 `build/EtgMultiplayerMod.dll` | 3,822,080 | `F1C13DB3263F9D4336FA20BA2C3552F9ED430AA1D30274CA8A14CF2A7F917EF4` |
| `build/product-compile.rsp` | 44,684 | `523E1611827C6EAD0DD53D25A075B1548E1C5853C7ED46DE6C63B5E6F6B38CC6` |

正式 DLL 与 V47 一致，没有新原生接受检查点，不复用已结束的部署授权。
构建记录 102,074 字节，加当前共享候选/响应共 3,968,838 字节；共享 build 只计一次，
不累计被本轮正常构建替换的旧候选，不保存整套构建输入副本。

## 逐轮清理

清理范围限下表 `local/` 测试目录的可再生产物。删除前核对绝对路径、重解析点、
活跃进程和实际依赖，不涉及游戏资源、正式插件、存档、配置或 `.codegraph`。
受阻命令的原文为 `rejected: blocked by policy`，没有换方式或重复删除。

| 测试目录后缀 | 清理前字节 | 清理后字节 | 状态 |
| --- | ---: | ---: | --- |
| `native-20261012-01` | 294027 | 294027 | BLOCKED |
| `native-20261012-02` | 294312 | 34705 | 已清理可再生产物 |
| `native-20261012-03` | 297628 | 35461 | 已清理可再生产物 |
| `native-20261012-04` | 305213 | 35878 | 已清理可再生产物 |
| `native-20261012-05` | 304629 | 304629 | BLOCKED |
| `delivery-20261012-01` | 118646 | 9590 | 已清理可再生产物 |
| `transport-20261012-01` | 160031 | 17800 | 已清理可再生产物 |
| `transport-20261012-02` | 160543 | 17800 | 已清理可再生产物 |
| `authority-20261012-01` | 101649 | 101649 | BLOCKED |
| `retirement-20261012-01` | 305951 | 305951 | BLOCKED |
| `player-20261012-01` | 1345670 | 1345670 | BLOCKED |

完整目录名前缀为 `issue17-lease-discovery-`。11 范围共
3,688,299 -> 2,503,160 字节，已删除 1,185,139 字节。
5 个 BLOCKED 范围的 23 个复制源码/脚本/依赖程序集/EXE 共 2,213,166 字节，
只因策略拒绝而残留，不是必要输入。其余 289,994 字节为输入/提取身份、
失败演变和最终轻量记录，用于接续与核对。没有声称受阻残留已清理。
player 目录只读复核为 19 文件，无重解析点或匹配活跃进程；其中 15 个可再生文件
1,327,603 字节仍在，4 份必要记录 18,067 字节。其余受阻范围也已只读核验无进程依赖。

## 接续范围

新会话先实时读取 Gitea 开放 Issue、评论、里程碑、提交/发行及 origin/main 当前文档，
核对本地工作与源码身份后继续，不从旧快照重复已完成的主机、投递、传输、标量、
隔离、完成结果副本或本轮首次租约查询。总 Goal 的全部玩家可见机制与效果范围不缩减。
客户端主动请求、旧端停止、唯一授权、必要完整状态、同步父调用者、
被动/主动盾、枪格挡、刀盾、Blank、Agunim 正向/反向/连续反射，以及
Owner/Shooter、伤害碰撞统计、VFX、音效、Boss 反应与原生四端终验均仍开放。
本轮没有把查询的可用回复当作执行权，也没有关闭 #17、#6、#4 或整体目标。
