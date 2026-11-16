# #1115 相机范围选敌离线夹具

关联 #1115 / PR1116 / 父 #373。实现基点 `1c90b0c1`，工作树 `C:/Users/admin/AppData/Local/Temp/etgm-player-homing-20261115`；启动时 cwd/root 正确、status clean。真正负控固定为 `00e8b51a`。产品由 Maxwell 实现并已独立源审接受；本轮只新增本说明、`InstantAreaTargetsFixture.cs` 与 `test_instant_area_targets_temp.ps1`。后续由 lead 接入独立集成树 `etgm-instant-area-integration-20261115`（用户告知当前 `66dcdd89`）；这里不合并、不 reset/rebase、不改产品，也不修改或执行冻结的 Chain、共享 Homing、Bore、Spawn 输入。

交付状态：**仅实现，未编译、未测试、未调用 API，未新增验收勾选**。Issue 正文与验收由 lead 管理。本轮先查询现有 CodeGraph，定位到外部 `InstantlyDamageAllProjectile.Move/ProcessEnemy`、`RoomHandler.ApplyActionToNearbyEnemies`、`Projectile.ModifiedDamage` 和 `BeforeEnemyDamage`；目标新增 helper 不在旧索引中，随后按产品文件读取。游戏安装父目录的 `AGENTS.md` 在本机未找到；已遵守用户给定 PS7 / `login:false`、CodeGraph 优先及工作者启动核验规则。爆炸夹具只在相邻 `etgm-player-explosion-integration-20261115` 树只读参考。

## 连接与来源

runner 只从当前树或 `git show 00e8b51a:src/...` 读取产品。两种 control 使用同一夹具；不修改基线参数列表、不补新 installer/helper、不移植候选产品到基线。基线已有爆炸参数，直接抽取它原来的 `NetworkDamagePrefix`、`BeforeEnemyDamage`、`QueueEnemyHit` 以及原文件中的 `EnemyHitNativePlayerExplosion` 常量；该 prefix 自己传 `false`。这一处理也支持未来集成树保留的爆炸能力。

| 输入 | 实际执行内容 | 明确边界 |
|---|---|---|
| `src/EtgMultiplayerPlayerProjectileTargets.cs` | 整文件；直接调用真实 `InstallPlayerProjectileTargetHooks`，Harmony 给原生 Move 安装真实 transpiler | Homing/Bore/Spawn/Chain 的非本票方法只是安装占位，不执行它们的玩法 |
| 外部 `decompiled/InstantlyDamageAllProjectile.cs` | 整类和字段原样抽到 TEMP，完整 Move、ProcessEnemy、slow/VFX 方法均保留 | CLR 调用 Move；未加载游戏 prefab、Unity 生命周期或其他弹丸碰撞分支 |
| 外部 `Projectile.cs` | 原样抽取 `m_owner`、`Owner`、`OwnerName`、`ModifiedDamage` | `baseData.damage` 是测试输入 7.25，枪 ID 不冒充资源加载；`CheckBlackPhantomness` 是空模型 |
| 外部 `Dungeonator/RoomHandler.cs` | 原样抽取完整 `ApplyActionToNearbyEnemies` | 房间登记和矩形地图是明确的数据模型 |
| 外部 `Vector3Extensions.cs` | 原样抽取 Vector2/Vector3 的 `GetAbsoluteRoom` | 格坐标转换/向量运算为 CLR 数学模型 |
| `src/EtgMultiplayerEnemyReplicaLifecycle.cs` | 原样抽取实际 marker 与 `IsNetworkEnemyReplica` | Unity 组件与 transform 父链用 CLR 模型 |
| `src/EtgMultiplayerCombat.cs` | 实际 prefix 经 Harmony 拦截模型 `HealthHaver.ApplyDamage`，继续真实 `BeforeEnemyDamage/TryFindEnemy/QueueEnemyHit`、真实 pending 数据与 32 字节 payload | 不抽完整 combat installer/postfix；player/ghost/cart/环境归属为非本票模型；不直接从测试调用 Before/Queue |
| 包外壳/发送 | 实际 Queue 写包与 pending，SendTo 只记录参数 | WrapWorldPacket 返回原 payload；不声称 wire 外壳、ACK、主机接收或 transport |

所有 native 正文只在 runner 本次新建 TEMP 目录生成，不提交 Git。`spans.json` 只保来源路径、成员名与行号。没有新增哈希、身份回执或被测选敌算法副本。

## 固定用例与预期

总计 **18 个 case**。候选固定预期 `cases=18 failures=0 errors=0`、进程 exit 0；基线固定预期 `cases=18 failures=10 errors=0`、进程 exit 1。runner 的基线成功状态是 `EXPECTED_PRODUCT_REGRESSION`，不是产品通过；编译失败、异常、安装错误、缺 case、额外失败或错误断言均不能充当负控。

| case | 固定覆盖 | 基线预期 |
|---|---|---|
| installer-move | 真实 installer 在 Move 上留下 transpiler | FAIL：instant Move installer hook missing |
| camera481-normal / megaflash618-normal | 两个普通 replica 通过完整 Move/ProcessEnemy 送两包；481/618 pending gunId；不扣客户端模型血量 | 各 FAIL：normal replicas did not reach actual hit packets |
| floor-room-replica | 当前 floor、位置所属 room、实际 replica marker；排除旧层、另一房、非 replica、越界、destroyed/null；玩家房与 actor.ParentRoom 故意不同 | FAIL：current floor room replica membership was not selected |
| native-normal-gone-health | 五个 actor 都进入原 action，原 ProcessEnemy 排除非 normal、gone、空/已销毁 health | FAIL：native normal gone health filter lost its eligible target |
| native-no-extra-filters | harmless、IgnoreForRoomClear、非 worth、dead/invulnerable、visible/hittable=false 不添加原生不存在的筛选 | FAIL：non-native target filters suppressed the native damage request |
| strict-radius-distance | 原 Move 的 100 半径：5、99.5 命中，100、100.5 排除；action 收到实距 5/99.5 | FAIL：strict 100 radius did not select exactly inside targets |
| damage-source-multiplier | 原 OwnerName=primaryplayer、ModifiedDamage=7.25；实际 Before 对 boss ×3，实际包为 7.25/21.75，flags/category/collider/direction/types/seq/pending 固定字段 | FAIL：normal and boss damage did not reach actual hit packets |
| selection-refresh | 同一 plugin 两次 Move 改房/旧目标改层，第二次只访问新房 target | FAIL：first Move did not select its current room |
| adapter-radius-contract | 补充直接调用实际 adapter 的 radius=0/-1，client 与 native fallback 都保持中心严格排除、负半径全选和实距 0/200 | FAIL：nearby action adapter missing |
| host/offline/foreign/nonplayer/missing-plugin-fallback | 完整 Move 使用原 activeEnemies；host/offline/无 plugin 进入模型伤害；offline 还单独保留 IsClient=true、sessionStarted=false；inactive/foreign/nonplayer 由原伤害权威拒绝发包 | 各 PASS |
| native-null-active-list | 原 native null activeEnemies 安全返回，完整 Move 正常结束 | PASS |
| native-query-unpatched | 无关房间 action 仍取 native list，不存在全局查询 hook | PASS |
| owner-source-controls | 原 Owner setter 与 ProcessEnemy 保 primaryplayer/secondaryplayer/敌人名字/null-owner 的 projectile 来源 | PASS |

481 对应 0.25 秒 Camera，618 仅 1.5 秒强档 MegaFlash；依据现有专题资源调查，不重新声称扫描或 prefab 实例化。本夹具手设已知分支选项与任意可区分伤害值。618 的 ProcessEnemy 只记录 slow 协程调度，**不执行 slow 迭代、不声称慢速同步或恢复**。闪光/VFX/冻结/随机、Unity 对象销毁、血量副作用、其他弹丸 bounce 都是模型边界。没有实机、视觉、transport、完整玩法结论，未用 WINDOW。

## 独立执行与清理

实现者不执行下面命令。独立执行者在包含产品和本三文件的树中，以 PS7 `-NoProfile` 分别使用两个尚不存在的 TEMP 直接子目录：

```powershell
pwsh -NoProfile -File tests/test_instant_area_targets_temp.ps1 -Control Current -Out "$env:TEMP/etgm-instant1115-current-r1"
pwsh -NoProfile -File tests/test_instant_area_targets_temp.ps1 -Control Baseline -Out "$env:TEMP/etgm-instant1115-baseline-r1"
```

默认依赖本机外部 decompiled 与 BepInEx/core，只读；其他路径可用 `NativeRoot/CoreDirectory/ParserDirectory` 指定。Roslyn 编译到 .NET Framework CLR，fixture 子进程隐藏窗口，最多 60 秒，仅管理本次自建进程。runner 最终核绝对路径、祖先/重解析点、目录及文件所有权和活跃消费者，逐个删除本轮登记的 generated 源码、exe、依赖 DLL 副本，留下 `compile.log`、`test.log`、`test.stderr.log`、`spans.json`、`result.json`；前置失败尚未产生的日志不补造。清理阻断即失败并保留用途/原因，不碰 `local/`、正式插件、游戏资源或旧输入。
