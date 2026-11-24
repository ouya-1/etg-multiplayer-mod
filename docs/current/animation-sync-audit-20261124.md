# 敌人/武器/道具动画同步专项审查（2026-11-24）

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

## 已登记未修（边界，不擅自加协议）

- **副枪不跟 playout 帧**（`EtgMultiplayerWeapons.cs:2017`）：主枪用 `peer.presGunAngle/presGunOffset` 与身体同拍，副枪恒取最新 footer 的 `sample.angle/offset`。开启播放缓冲时副枪比身体和主枪超前一个延迟。修它需要给副枪样本加 seq/时刻字段（协议改动），且 `#225` 明确要求副枪独立采样，是否肉眼可见需实机 → **不加字段，登记为已知边界**。
- **`TryGunVfxOverrideAddress` 每次开火重扫**（`EtgMultiplayerWeapons.cs:3352`）：`TryGunShotModule` 在第一个失败处 `break`，单次扫描是 O(实际模块数) 而非 256，但确实每次开火都重跑。可缓存，但该函数跨 `PickupObjectDatabase` 与合并枪表，缓存键与失效条件需要实机样例才敢定 → **本轮不动**。
- **Dragun bridge 失败重试的全场景扫描**（`EtgMultiplayerDragunBridge.cs:47`）：0.75s 节流、失败才重试，属低频；`FindObjectsOfType` 在场景未加载完时会持续到本层结束，但那是异常恢复路径 → **本轮不动**。
- **`SampleAuthorityWeaponRenderBits` 10Hz 全子树扫描**（`EtgMultiplayerEnemyVisuals.cs:710/757`）：宿主每 10Hz 对每个敌人做 `GetComponentsInChildren<GunHandController>(true)`，拟态一族再对每个 controller 扫 `PlayerHandController`。**不缓存**：拟态一族的枪/手由 `GunHandController.Start()` 现造（`decompiled/GunHandController.cs:164-211`），结果随时间变化，缓存必须精确复刻"造枪前必须报 false"的语义（`-370af` 实机证据），风险高于收益 → 登记为已知开销。
- **外推上限不一致**（`SourceSampleClock.ExtrapolationLimit = 0.120f` vs `PlayerShotModelExtrapolationLimit = 0.35f`）：后者是 #247 线性模型的明确设计（`:1201-1203` 注释），不是同一合同的两处笔误 → **不合并**。

## 验证

- 完整产品编译 **564 源，0 错误 50 警告**（每个提交各编译一次，与基线 50 相同）。
- 离线：`test_bulletking_presentation` 71 + 零 ID 重放 + 观察者自检 67 + 分析器 12 + 静态 35 全 PASS；`test_enemy_child_animation_pending` 14 用例 / 985 检查 0 失败；`test_meduzi_visual_pending` 117 检查 0 失败；`test_enemy_child_animator_wire` 111 检查通过；`test_enemy_child_playback` 30 检查通过；`test_twins_enrage` 100 检查 0 失败。
- 与本次改动**无关**的既有失败（已核实、保留）：`test_meduzi_crawl` 的 `nested-behaviors-skipped` 变异目标在 `origin/main` 同样不存在；`test_projectile_reflection_client_authority` 的编译失败用 `origin/main` 源码同样复现；`test_foyer_lobby` 的 34 项 `FAIL heartbeat *` 在改动被 `git stash` 后仍全部出现。

## 边界

纯源码/离线，**实机未验**，未部署、未发行。协议与线格式一个字节未改；采样率、阈值、量化均未改。
