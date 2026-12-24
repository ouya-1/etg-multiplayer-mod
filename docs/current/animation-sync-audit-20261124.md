# 敌人/武器/道具动画同步专项审查（2026-11-24）

2026-12-24 #3425：枪灯、说话枪、喷气背包、战旗、怒脸和纸箱复用黑洞的所属楼层判据，主机看连接 `loadedFloor`，客机看姿态 `floor`。纸箱错层退休保留水位。分离字段回归 R14A 743 项、枪灯 110 项，黑洞及锚点对照通过；说话枪和纸箱执行接收/清理逻辑，绘制用替身。燃烧粒子不再经过 `Min(params)`，W14-10 新旧各 390 检查、34 事件一致，非全局零分配证明。未准入 R18A 仅适配依赖。未用 WINDOW，未验实机。

扩选追查：R37A/R39B/R40B 与 K4 在未改主线通过，初版 PR 失败。三个射击夹具补齐 Peer 两种楼层字段后，满包与热循环分配用例通过。K4 退役计量服务整段历史源码比对，保留实际重置范围、隔离及负控；粒子阈值和分配由 W14-10 行为对照覆盖，八组负控均命中。不是整套扩选通过。

PR #3431 集成复验（`c6f223254`）：枪灯分离楼层输入与协议断言分开，基线、同层对照及分离字段观察一致。枪灯 110 项、R14A 743 项及上述四项初版回归均过。实跑 wire255/compat412；与在途 413 测试的文本试合不算 413 运行结果。

基线 `origin/main = 79ef01b6`。范围：`src/` 中与动画/表现/武器/道具/弹丸相关的 **112 个文件 / 44,909 行**，10 路并行逐行审查 + 主控逐条复核 + Kimi K3.1 Pro 独立二审。跟踪票 [#1503](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1503)，修复 PR [#1504](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1504)。

## 审查方法

- 分块清单由 `TEMP/animsweep/slices/*` 生成：按文件行数贪心切 10 块，超长文件按 1100 行区间切分，每块约 4,490 行。
- 每个审查代理只读 `git show origin/main:src/<file>`，不 checkout、不改工作区。
- 判定分两类：**类型 A（防御性/健全性缺陷）**直接报；**类型 B（"客机没做 X"）**必须答完三问（替代路径 / 调用点 / 原生对照）。
- 主控对每条候选独立复现，**证伪的不开票**；只有能构造出触发路径的才进修复。

## 已修（7 项，均在 PR #1504）

| # | 位置 | 问题 | 性质 |
|---|---|---|---|
| 1 | `EtgMultiplayerMeduziVisuals.cs` `TickMeduziVisuals` | 每帧每具 Meduzi 调 `ToggleOutlineRenderers`，内部是 `GetComponentsInChildren<tk2dBaseSprite>(includeInactive:true)` + `IsOutlineSprite` 过滤（`decompiled/SpriteOutlineManager.cs:399-408`）⇒ 每帧一次数组分配 + 整棵身体子树遍历。原生只在状态迁移时调（`decompiled/MeduziUnderwaterBehavior.cs:231/386/397`）。改为按 (实体, sprite) 记住上次写入值，只在值变化时落笔 | 低效 |
| 2 | `EtgMultiplayerEnemyChildAnimation.cs` `StorePendingEnemyChildAnimation` | 0x1D 待重放表只有 6 秒 TTL，没有容量拒绝；同族 0xD2 是 `EnemyChildPendingMax = 256`、0xD3 是 128。复制体一直不出现时每个新 id 都能占一条。补 256 上限（只拦新 id）+ `pendingOverflow` 计数 | 不一致 / 无上限 |
| 3 | `EtgMultiplayerProjectileReflectionLeaseDiscovery.cs` `QueueProjectileReflectionLeaseQueries` | 每帧 `new List<KeyValuePair<...>>(peer.leaseQueries)` 与 `new List<NetworkProjectile>(remoteProjectiles.Values)`，空表也分配。同族 `EtgMultiplayerProjectileReflectionTransport.cs:202-206` 已为同样理由改成复用 | 低效 |
| 4 | `EtgMultiplayerProjectiles.cs` | `clientTrapAuthorityActives` 只自增、全仓无读取、不在会话清理复位列表 ⇒ 跨会话只涨不复位 | 已不需要 |
| 5 | `EtgMultiplayerProjectiles.LegacyTemplateKey` / `EtgMultiplayerRoomPresentation.DebugOcclusionApply|DebugOcclusionSample` | R5 资源键改造遗留 / 空实现，`git grep` 全仓只有定义行 | 已不需要 |
| 6 | `EtgMultiplayerLobbyPresentation.cs:527` | `LobbyQuietButton(networkBackButton)` 与上一帧已刷过的 `LobbyKindFor → Quiet` 分支重复写同一组值 | 已不需要 |
| 7 | `EtgMultiplayerBulletKingPresentation.cs` | `toadieEventsSent`（主机）/ `toadieEventsReplayed`（客机）按线上 enemy id 记「已发/已回放过哪些 kind」，而 `nextEnemyId` 换层/新局归零（`EtgMultiplayerMod.cs:5661`）后 id 复用 ⇒ 两层都有侍从的局里，下一层的落杖/掉帽被当成重复静默丢弃。补 `ResetBulletKingToadieState` | 坏掉（跨层状态残留） |
| 8 | `EtgMultiplayerBossActorVisuals.cs` `TickBossActorVisuals` | 宿主每帧遍历全部 `enemyStates`，每具都做 `GetComponent<BroController>()`，且发生在 `nextSendAt` 早退之前；绝大多数实体不是 Bro 一族。改为按 actor 引用缓存 | 低效 |
| 9 | `EtgMultiplayerDragunIntroVisual.cs` `Apply` | 每次收到一帧就新建两个长度 `MaxParts(255)` 的数组与一个 `HashSet`。改为按帧长增长一次复用、进入时整段重置 | 低效 |
| 10 | `EtgMultiplayerGunChildPresentation.cs` `TickRemoteGunChildPresentation` | 每绘制帧都 `GunTemplateFor`（`GetById` + `GetSprite`）加 `RemoteGunChildKindFor` 三次 `GetComponent`；模板来自静态数据库、种类不随帧变化。改为按 `gunId` 缓存 | 低效 |
| 11 | `EtgMultiplayerEnemyChildPose(.Wire).cs` 0xC6 | 原生 `AIAnimator` 按 `m_fpsScale` 把冻结/奶酪减速乘进 `spriteAnimator.ClipFps`（`decompiled/AIAnimator.cs:284-289`、`GameActorFreezeEffect.cs:196-204`、`GameActorCheeseEffect.cs:212-219`），而记录只有 clip/frame ⇒ 客机永远按 clip 自带 fps 播。把 @22..23 的"必须为 0"保留 u16 改为 `clipFps×1000`（0=未提供，最小非零刻度 0.001 fps 精确覆盖冻结速率，上限 65.535 fps），长度/偏移/opcode 不变 | 坏掉（冻结下动画速率不同步） |
| 12 | `EtgMultiplayerPickups.cs` 撤回遍历 | `RemovePendingRetract`（每条 0x53 移除广播）与 `TickPendingDropRetracts`（每帧）每次新建整表 List 拷贝 | 低效 |
| 13 | `EtgMultiplayerPickups.cs:1406` `pickupOutcomes` 重发 | 该表每局只增不减（判重 + ACK 记账），重发循环却每帧整表遍历，并逐条再扫 `peers` ⇒ 深局里拾取数直接变成每帧固定开销。改为游标轮转（每帧最多 64 条） | 低效 |

## 复核后判定为误报（未修）

| 候选 | 证伪依据 |
|---|---|
| 医生帐篷 `DisplaySlot` 两个选择器判据不一致 | 上游 `selected != null` 后下游同一判据成立，不会整段丢演出 |
| `ReplicaHand.restPosition` 无读取 | `EtgMultiplayerEnemyGunPose.cs:109` 在读 |
| `PrepareReplicaGunHands` 构建半途抛异常会越界 | `ApplyReplicaGunHandControllers` 遍历的是 `gunHandStacks`（只在成功路径赋值），与 `gunHands` 长度无关 |
| 客机 `clientReflectionPending` 随反射线性增长 | 确认后留下的 tracker 会被下一次请求原地替换（`ForwardClientReflectionRequest` 的 `reportTracker` 分支） |
| `EnemyChildAnimator.cs:734` 的 `clipFps <= 0.001f` 几乎恒假 | 那是主机侧**冻结速率**判定；根通道 `EtgMultiplayerMod.cs:5034` 同样写法，且 `test_enemy_child_animation_pending` 的 `freeze=100` 用例覆盖 |
| `BossActorVisuals.cs:243` 把秒乘 fps 写进 `clipTime` | `overheadClipTime` 在主机（`ClipTimeSeconds`）与本地（`+= DeltaTime`）都是**秒**，乘 `clip.fps` 换算成帧单位是对的 |
| 远程枪 `PhaseReload` 期间 fire 去重按 pose seq 会重复触发 | `PoseSeq` 只在 `Ingest` 推进（不是每帧）；`tests/GunVfxBatchTests.ReloadSameFlags` 断言两次同 flags 的 reload 批各只触发 1 次 |

## 我自己开错并撤回的票（#1505）

**#1505「Treadnaught 的 guy/hatch 子动画无通道」是误报，已撤回并关闭。**

我误把 **Cannonbalrog 的 GUID `5e0af7f7d9de4755a68d2fd3bbc15df4`** 当成 Treadnaught：

| Boss | 正确 GUID |
|---|---|
| Cannonbalrog (`GiantPowderskull`) | `5e0af7f7d9de4755a68d2fd3bbc15df4`（`EtgMultiplayerCannonbalrogEyes.cs:9`） |
| **Treadnaught (`TankTreader`)** | **`fa76c8cfdf1c4a88b55173666b4bc7fb`**（`docs/current/boss-asset-table-20261025.md:79`、`enemy-native-presence-inventory-20261019.md:141`） |

我引用的"0xAD 只同步两只眼睛"那段是 **Cannonbalrog 专用分支**。Treadnaught 实际走 `HasMirroredBossChildren` 里的 `TankTreaderController` 准入（`EtgMultiplayerBossChildren.cs:89`）+ 通用 `GetComponentsInChildren<tk2dBaseSprite>(true)`（`:257-258`），`hatch`/`guy` 已被 0xAD 完整镜像（含 `:503-505` 黑化材质、`:745-747` 描边、`:780` 受击闪光），既有实机日志记录 `boss children mapped id=0 guid=fa76c8... count=12 valid=True`。

**教训**：GUID 是 32 位十六进制串，肉眼不可辨。开票涉及具体 Boss 时必须先查 `docs/current/boss-asset-table-*.md` 或源码里已有的具名常量，不能凭"某段代码看起来像"推断。

本次由 Antigravity neon 在实现前三问自证时拦下。

## 已合入之后的新发现（slice1b 重写版，#1514）

- **客机每帧对灯光快照 Clone 52 字节**（`EtgMultiplayerRoomLightingWire.cs:82-90`）：`RoomLightingStream.TryGet` 每次调用都 `(byte[])frame.Clone()`，而它由 `TickRoomLighting()`（`EtgMultiplayerMod.cs:2112`，每帧）→ `TickRoomLightingVisual` 的客机分支调用。`RoomLightingWire.Size = 52`，60fps 下约 3.1 KB/s。`Accept` 时（`:78`）已经克隆过一次，`TickRoomLightingVisual` 拿到后只做只读解析。已开 #1514 派修。

## 已登记未修（边界，不擅自加协议）

- **副枪不跟 playout 帧**（`EtgMultiplayerWeapons.cs:2017`）：主枪用 `peer.presGunAngle/presGunOffset` 与身体同拍，副枪恒取最新 footer 的 `sample.angle/offset`。开启播放缓冲时副枪比身体和主枪超前一个延迟。修它需要给副枪样本加 seq/时刻字段（协议改动），且 `#225` 明确要求副枪独立采样，是否肉眼可见需实机 → **不加字段，登记为已知边界**。
- **`TryGunVfxOverrideAddress` 每次开火重扫**（`EtgMultiplayerWeapons.cs:3352`）：`TryGunShotModule` 在第一个失败处 `break`，单次扫描是 O(实际模块数) 而非 256，但确实每次开火都重跑。可缓存，但该函数跨 `PickupObjectDatabase` 与合并枪表，缓存键与失效条件需要实机样例才敢定 → **本轮不动**。
- **Dragun bridge 失败重试的全场景扫描**（`EtgMultiplayerDragunBridge.cs:47`）：0.75s 节流、失败才重试，属低频；`FindObjectsOfType` 在场景未加载完时会持续到本层结束，但那是异常恢复路径 → **本轮不动**。
- **`SampleAuthorityWeaponRenderBits` 10Hz 全子树扫描**（`EtgMultiplayerEnemyVisuals.cs:710/757`）：宿主每 10Hz 对每个敌人做 `GetComponentsInChildren<GunHandController>(true)`，拟态一族再对每个 controller 扫 `PlayerHandController`。**不缓存**：拟态一族的枪/手由 `GunHandController.Start()` 现造（`decompiled/GunHandController.cs:164-211`），结果随时间变化，缓存必须精确复刻"造枪前必须报 false"的语义（`-370af` 实机证据），风险高于收益 → 登记为已知开销。
- **Treadnaught 资源映射失败时关整个 actor 的粒子**（`EtgMultiplayerTreadnaughtPresentation.cs:545`）：报告为"会永久熄灭不在快照里的粒子"。**已核实为刻意设计**：`tests/TreadnaughtPresentationTests.cs:336-357` 明确断言"拒绝第一次资源映射必须中止 prefab 默认发射，不只是此前已登记的系统"，改动被夹具当场拦下，已回退。
- **`seenDropKeys` 满 512 后整表扫**（`EtgMultiplayerPickups.cs:1200-1227`）：表满才发生、有界 512，淘汰需要"最老的零值/正值"语义，改索引结构得不偿失 → 不改。
- **主机 0.75 秒一次的 `netPickupsById` 快照拷贝**（`EtgMultiplayerPickups.cs:1406/1471`）：约 1.3 次/秒、上限 512，不是热路径 → 不改。
- **`DescribeThrowPath` / `masteryTokensCounted` 等诊断字段**：仍有诊断价值且是产品日志的一部分，不是动画同步缺陷 → 不改。

## 验证

- 完整产品编译 **564 源，0 错误 50 警告**（每个提交各编译一次，与基线 50 相同）。
- 离线：`test_bulletking_presentation` 71 + 零 ID 重放 + 观察者自检 67 + 分析器 12 + 静态 35 全 PASS；`test_enemy_child_animation_pending` 14 用例 / 985 检查 0 失败；`test_meduzi_visual_pending` 117 检查 0 失败；`test_enemy_child_animator_wire` 111 检查通过；`test_enemy_child_playback` 30 检查通过；`test_twins_enrage` 100 检查 0 失败。
- 与本次改动**无关**的既有失败（已核实、保留）：`test_meduzi_crawl` 的 `nested-behaviors-skipped` 变异目标在 `origin/main` 同样不存在；`test_projectile_reflection_client_authority` 的编译失败用 `origin/main` 源码同样复现；`test_foyer_lobby` 的 34 项 `FAIL heartbeat *` 在改动被 `git stash` 后仍全部出现。

## 边界

纯源码/离线，**实机未验**，未部署、未发行。协议与线格式一个字节未改；采样率、阈值、量化均未改。
