# AUDIT — 产品热路径逐帧分配 Top 10（只读）

- 范围：src/ 内 Update/LateUpdate/Harmony 热路径、逐弹丸/逐实体、逐帧网络收发；未改代码、未跑测试、未碰 ref。
- 估算基准：64 位 Mono，class 头 ≈16B，数组 ≈24B + 元素；实际以分配归因窗为准。频率按 20 Hz 弹丸采样、10 Hz 玩家/敌人快照、10–30 Hz 状态采样估算。

| # | 分配点（file:line） | 代码片段 / 分配 | 频率 | 估计每次 | 可池化/复用 | 风险 / 改动量 |
|---:|---|---|---|---:|---|---|
| 1 | `src/EtgMultiplayerWorld.cs:627`（另 :477） | `byte[] inner = new byte[envelope.InnerLength]; Array.Copy(...)` 每个 world envelope 复制一次 inner；IsCompleteWorldEnvelope 对非快照再复制一次 | 每个收到的网络包（20–60/s/peer） | 0.5–1.2 KB | 改为 offset/ArraySegment 传给 handler，或环形接收缓冲；不必复制整包 | 中高：handler 签名多、生命周期要改；收益最大 |
| 2 | `src/EtgMultiplayerUdpTransport.cs:210-219`（Steam `SteamTransport.cs:409-418`） | `byte[] data = new byte[count]; ... new ReceivedPacket()` 每收一个 datagram 复制并新建包对象 | 每个收到的网络包 | 1.0–1.2 KB + ~80 B | 用固定 receive ring / 池化 ReceivedPacket；注意 deferred consumer 会保留包（:209 注释），不能无条件复用 | 高：所有权/延后消费；中改动 |
| 3 | `src/EtgMultiplayerProtocol.cs:956`（调用 `World.cs:486,500`） | `byte[] packet = new byte[EnvelopeSize + inner.Length]` 每个外发 world/pose 包再复制一次 envelope | 每个外发网络包（20–60/s） | 1.0–1.2 KB | 每发送批次复用同一 envelope 缓冲；发送是同步复制进内核，不能复用于 resend 队列 | 中：resend/death 描述符会保留 packet 引用，需分辨所有权 |
| 4 | `src/EtgMultiplayerPlayerMeshes.cs:269`（辅助 :267、:349） | `projectile.GetComponentsInChildren<tk2dBaseSprite>(true)` 每颗本地玩家弹丸返回新数组；:349 捕获时 `new Color32[]` | 0.05 s 扫描 × 每颗玩家弹丸（20×N/s） | 数组 24+8N（约 40–150 B） | 用 `GetComponentsInChildren(true, sharedList)`，或缓存每个 Projectile 的 sprite 列表 | 低：Unity 有 List 重载；行数少，优先做 |
| 5 | `src/EtgMultiplayerPlayerShots.cs:331,410-412,436` | 每发本地玩家弹：key 字符串拼接、`new PlayerShot()`、`new NetworkProjectile()`、`new List<PlayerShot>{shot}` | 每颗玩家弹丸（开火事件） | ~400–600 B | 池化 PlayerShot/NetworkProjectile；key 改用 ValueTuple/结构键或先查缓存再拼字符串 | 中：localPlayerShots 生命周期/owner lease；中改动 |
| 6 | `src/EtgMultiplayerProjectiles.cs:882,901` | `new NetworkProjectile()` 每颗 host 敌方弹丸；late capture 再 `new List<NetworkProjectile>{state}` | 每颗敌方弹丸生成/补捕获 | ~300 B + ~40 B | 池化 NetworkProjectile（含重置字段）；单条包用固定 1 元素 scratch 列表 | 中：state 在多个字典/销毁路径存活；需完整 reset |
| 7 | `src/EtgMultiplayerProjectiles.cs:1294` | `byte[] packet = new byte[16 + count * 48]` 每 20 Hz 快照分包 | 20 Hz × 每 23 颗一段 | ~1.1 KB/段 | 每个发送批次复用一块最大包缓冲；包在发送返回后即可复用（确认无队列保留） | 低-中：发送路径同步；改动小 |
| 8 | `src/EtgMultiplayerProjectiles.cs:957` | `byte[] packet = new byte[12]` 每颗弹丸移除 | 每颗弹丸消失（弹幕密集时数百/s） | ~40 B | 类级 12B scratch，写完立即 Broadcast | 低：单线程主循环；最小改动 |
| 9 | `src/EtgMultiplayerEnemyStatus.cs:227,234,274` | 每个状态变化 `new EnemyStatusSample`、`new byte[8+maxRecords*8]`、Send 里再 `new byte[exact]` 复制 | 10/30 Hz × 变化敌人 | sample ~32 B；packet ~1.2 KB + 复制 | 复用 packet 缓冲；sample 改 struct 或池化；Send 直接发定长包避免 exact 复制 | 低-中：发送队列是否保留需确认；中改动 |
| 10 | `src/EtgMultiplayerVitals.cs:158`、`src/EtgMultiplayerCombat.cs:443,495` | 每次玩家弹接触 `new ProjectileContactObservation`；每次敌人命中 `new DamageObservation` + `new byte[32]` | 每个接触/命中事件（弹幕密集时高） | ~50–100 B/事件 | Harmony __state 必须 object；可用 pooled observation + 显式 reset；32B hit 包用 scratch | 中：事件重入/状态恢复；中改动 |

## 结论与顺序
1. **先做 1/2/3**：网络每包复制是最大且最稳定的 GC 来源，不依赖弹幕密度；但所有权风险最高。
2. **再做 4/7/8**：改动小、频率高、风险低；尤其 4 的 GetComponentsInChildren 数组。
3. **最后 5/6/9/10**：单次字节大但涉及对象生命周期/池化，需逐项加 reset 与泄漏验证。

## 已排除/不计入
- `ProjectileMotionHistory` 为 struct 固定数组，无堆分配；`WireEnvelope` 也是 struct，`TryRead` 不新建堆对象。
- 源码无 LINQ `Select/Where/ToList`；`string.Format` 17 处均为诊断/异常文本，非逐帧热路径。
- `GetComponent`/反射多为安装期或事件路径；若后续分配归因显示 CPU 高，再单列缓存，不与 GC 分配混为一谈。
