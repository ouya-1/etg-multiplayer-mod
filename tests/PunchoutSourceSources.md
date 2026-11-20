# 拳套 ACK：命中来源与清星（#1327 / #1331）

## #1331 当前实现与交接

工作树 `C:/Users/admin/AppData/Local/Temp/etgm-melee-punch-reset-r2-20261120`，分支 `fix/melee-punch-reset-r2-20261120`，启动 HEAD `94188764b72726a9d4df7cff355286a4b2a16c35`，启动工作树干净。实际使用 PowerShell 7.6.5、禁 profile；游戏父 AGENTS 不存在，worktree 祖先未发现额外 AGENTS。沿用本会话先前从主仓 CodeGraph 定位后核实际源码、decompiled 与安装资源的审查结果，不更新索引。

写集只有 `src/EtgMultiplayerPunchoutStars.cs`、`tests/PunchoutSourceTests.cs`、`tests/test_punchout_source_temp.ps1` 和本说明；`PunchoutSourceStubs.cs`无需修改。Combat、Mod、主仓既有修改及剑 worker 的文件未改。按本轮用户指定范围不写 API、不推送、不运行游戏；票面、集成和独立最终执行由主控接续。

### 原生清星边界

安装器给真实 `PunchoutGunController.RemoveAllStars` 加 postfix。只遍历既有 pending，把同一 controller 实例的 `pending.punchoutController` 置 null；伤害请求、包、过期时间、其他 controller 和此后命中保留。没有新增代际字典、协议或伤害归属规则。

这一个边界覆盖原生受伤、OnDisable、OnDropped、OnDestroy 和满星发射消耗。`HandleWasDamaged` 的原生 `enabled` 门照旧决定是否调用清星，不另挂玩家伤害事件。`switch-before-hit`仍给原枪补星；`switch-before-ack`按本轮指令改为清掉旧 pending 的补星资格。后者是本次行为修正，不能沿用 #1327 的旧预期判本次失败；旧16项负控仍用不可变提交中的原夹具执行。

### 离线覆盖与负控

实际完整 controller、产品安装器/Harmony、Projectile.HandleDamage、Combat提交与ACK删除代码继续直接参与。健康、HUD、发送、碰撞驱动仍为CLR模型；受伤由模型派发真实 controller 已订阅的事件，禁用由模型显式调用真实 OnDisable，并不声称验证了 Unity 消息调度。主机致死结果仍是输入，不证明主机伤害与尸体转换。

当前25项：原16项（仅上述切枪后ACK预期更新），新增9项为多pending受伤清星/逆序及重复ACK、ACK先于受伤、受伤后在飞拳才命中、disabled受伤不清新pending、不同controller及翻滚请求保留、新击杀先ACK而旧ACK迟到、丢枪重新获得后旧ACK、真实满星prefire消耗、未满星prefire不清pending。请求保留与ACK正常退休均有行为断言。

| 模式 | 产品源码 | 夹具 | 调试结果 |
|---|---|---|---|
| `Current` | 当前worktree | 当前25项 | 25项、0失败、0错误 |
| `ResetBaseline` | 两个产品输入均来自 `git show 94188764:<path>` | 同一当前25项 | 精确6项行为失败、0错误 |
| `Baseline` | 两个产品输入均来自 `git show 1096cf83:<path>` | 从94188764读取原测试/桩，保留旧16项 | 原8项行为失败、0错误 |

ResetBaseline指定失败：`switch-before-ack`、`damage-before-ack`、`reset-one-controller`、`damage-new-hit-before-old-ack`、`drop-repickup-before-ack`、`consume-before-ack`。编译失败、运行异常、缺少/重复用例或其他失败集合不能算负控通过。

作者调试输出位于 TEMP：`etgm-punch1331-author-current-r1`、`etgm-punch1331-author-reset-baseline-r1`、`etgm-punch1331-author-legacy-baseline-r1`。三次入口均按绝对路径、祖先/重解析点、所有权及消费者核验后删除生成源码、EXE及DLL副本，只留日志、spans和result。完整产品另在 `etgm-punch1331-author-product-r1` 编译547源、0错误/100警告，构建入口已清候选与scratch，仅留最小结果。这些是作者调试及编译，**独立最终执行待完成**。

独立执行者在本worktree用PS7禁profile，输出使用以下尚未创建的独占TEMP目录：

```powershell
& ./tests/test_punchout_source_temp.ps1 -Out 'C:/Users/admin/AppData/Local/Temp/etgm-punch1331-executor-current-r1'
& ./tests/test_punchout_source_temp.ps1 -Out 'C:/Users/admin/AppData/Local/Temp/etgm-punch1331-executor-reset-baseline-r1' -Control ResetBaseline
& ./tests/test_punchout_source_temp.ps1 -Out 'C:/Users/admin/AppData/Local/Temp/etgm-punch1331-executor-legacy-baseline-r1' -Control Baseline
```

未使用WINDOW，N/T不适用。未部署、未发行，独立执行结果不得用本节作者调试结果代填。

### 尸体缺口的资源来源与后续修复边界

本会话只读实际安装目录 `C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/EtG_Data/StreamingAssets/Assets` 的 `brave_resources_001`、`shared_auto_001`、`shared_auto_002`，用既有 TEMP `unitypy_site13` 依赖及 `python -B` 内存脚本，未下载依赖或写资源。入口是 `assets/resourcesbundle/pickupobjectdatabase.asset` 的 `Objects[539]`，再由Gun根上的真实 `PunchoutGunController` 沿资源引用读取；这些是序列化资源证据，不是游戏执行。

| 资源关系 | 本轮实读 |
|---|---|
| 普通拳 `BaseProjectile` | `Boxing_Glove_Projectile`，pathId `178515048267628902`；damage12、speed100、range3.5、force40、DelayedDamageToExploders=0 |
| 满星拳 `OverrideProjectile` | `Boxing_Glove_Star_Projectile`，pathId `-43258070431954118`；蓄力0.5秒，damage200、speed100、range3.5、force400、DelayedDamageToExploders=0 |
| 满星弹modifier | 实际根组件 `KilledEnemiesBecomeProjectileModifier`，已核字段 `CompletelyBecomeProjectile=1`，BaseProjectile引用 `-5383366194276469586` |
| 转换产物 | `Placeholder_Projectile`，Projectile pathId `-5383366194276469586`；damage5.5、speed23、range1000、force9，collidesWithEnemies=1、collidesWithPlayer=1；子节点Sprite有真实tk2dSprite |

已核引用所在资源柜为 `CAB-a8f24eb0ea0aa32d916e54aecc3fb639`。该名字是资源原有地址，不是新身份校验或验收哈希。旧 `docs/current/gun-discovery-20261016-resources.json` 的539卡可交叉定位普通/满星组件，但不含完整modifier参数，不能替代以上安装资源读取。

1. **客机满星致死不转换**：`Combat.cs:414/657`只提交/落普通伤害，`Projectile.cs:2443/1861`因本地未致死给modifier false，`PunchoutStars.cs`只补原controller的星。需要从真实命中弹携带转换能力、资源参数、源弹LastVelocity，主机在本次实际致死结果上执行具名转换；同步处理即时与延后落地，先明确 `EraseFromExistence`、ExplodeOnDeath销毁和敌人死亡/退休顺序。不能仅在ACK端补调用全体OnHitEnemy，也不能按当前枪号或200伤害猜能力。
2. **主机尸体产物不进弹体同步**：`KilledEnemiesBecomeProjectileModifier.cs:35/39`直接Instantiate、复制敌人sprite并设旋转，没有赋Owner/Shooter；`Projectile.cs:45`的Owner初始为空。`PlayerShotProduction.cs:231`及`PlayerShots.cs:456`要求本地玩家Owner，`Projectiles.cs:904`要求AIActor Owner，均不收该产物。后续需在真实转换出生点登记主机产物，表达实际敌人sprite集合/帧及飞行、死亡终点；远端只表现，碰撞与伤害仍由权威执行。不能赋PlayerController Owner来硬接玩家通道，这会改变原生所有权、归属及碰撞相关语义；539普通charge描述也不足以表达任意敌人外观。

`KilledEnemiesBecomeProjectileModifier.cs:47/53`的Pinball最大血量×2仅在另一分支，当前完整转换配置和有sprite的普通敌人不走它；无sprite正常目标可达性未证。尸体弹基础5.5也不能被Pinball公式替代。后续离线需检验真实modifier分支、Boss/非致死不转换、去重、延期落地、产物Owner语义、实际sprite描述及终止，原生死亡时序与物理仍须单独保留缺证。**本提交不实现这两条转换补丁。**

## #1327 原实施记录（本次未改写旧结果）

实现工作树：`C:/Users/admin/AppData/Local/Temp/etgm-melee-punch-20261120`，分支 `fix/melee-punch-20261120`，基线 `1096cf83793d6df10c166e3690106857c580abe6`。启动已核 PS7、禁 profile、cwd/root/branch/HEAD 与干净状态。CodeGraph 从主仓只读定位，后续核实际文件；未改索引。

只读读取 #1327 与 #231 正文、全部五条评论（4395、5508、6205、6208、6209，分页返回重复时按 ID 去重，与票面 comments=5 一致）。#231 已有客机增星/满星表现证据，其主机星链与 OWNER_CLIP/LifeOrb 未覆盖仍保留；本次不重做旧验收。#1327 只修非拳套伤害误增星以及源控制器被当前枪替代，不改原票状态或勾选。

## 产品路径

真实 `PunchoutGunController.Awake` 订阅 `Gun.PostProcessProjectile`；`HandleProjectileFired` 将该控制器的 `HandleEnemyHit` 订阅到实际弹丸的 `OnHitEnemy`。新增 transpiler 仅替换 `Projectile.HandleDamage` 内直接 `HealthHaver.ApplyDamage` 的调用边，传入当前弹丸，从现有订阅取控制器，在该次同步伤害调用期间供 `QueueEnemyHit` 捕获。finally 恢复原上下文。

`PendingEnemyHit.punchoutController` 保持原控制器实例；ACK 不再按提交或接收时的 CurrentGun 选择拳套。原生控制器继续决定三颗上限、覆盖动画、受伤/丢枪清星及无 owner 时不增星。原 `gunId` 元数据保留供已有相邻夹具检查，不再决定拳套增星；没有线协议变化。

Combat 修改限 `PendingEnemyHit` 字段与 `QueueEnemyHit` 捕获；没有改 `BeforeEnemyDamage` 或 `HandleEnemyHit`。满星 Pinball/敌人变弹丸副作用未修。`HandleDelayedDamage` 协程、其它武器派生伤害不在这次直接命中调用边覆盖范围；本票未声称所有致死回调已同步。

## 夹具来源与边界

`test_punchout_source_temp.ps1` 用 Roslyn 逐成员原文抽取，Current 读本工作树，Baseline 对所有选中的产品文件执行固定 `git show 1096cf83:<path>`，没有把候选字段/方法移入基线。

| 输入 | 实际执行代码 | 替身边界 |
|---|---|---|
| `src/EtgMultiplayerPunchoutStars.cs` | 完整文件、真实安装器、transpiler、调用适配、ACK、ring | Harmony 在 CLR 模型方法安装；不启动 Unity |
| `src/EtgMultiplayerCombat.cs` | PendingEnemyHit、DamageObservation、NetworkDamagePrefix、BeforeEnemyDamage、TryFindEnemy、QueueEnemyHit、HandleEnemyHitAck 原文 | envelope/发送为 sink；宿主 ACK 数值由场景输入，不验证宿主伤害落地 |
| 外部 `decompiled/PunchoutGunController.cs` | 整类原文，包括 Awake、PostProcessProjectile 回调、增星、清星 | Gun.Emit 驱动已有事件，HUD 是内存列表 |
| 外部 `decompiled/Projectile.cs` | HandleDamageResult、HandleDamage、HandleDelayedDamage 原文 | Hit 模型代替物理碰撞驱动，调用实际 HandleDamage 后以其 fatal 调用原生订阅；不验证物理和全 OnRigidbodyCollision |
| `tests/PlayerExplosionDamageStubs.cs` | 只读复用 Unity Object/Component/容器/标量时钟及调度模型 | 未改共享文件，无游戏逻辑替身混充产品 |
| `PunchoutSourceStubs.cs` | 健康/HUD/枪事件/网络边界 | 非原生资源、Mono 运行时、像素或 Steam 证据 |

Setup 的 hook 就绪状态与 MethodInfo 来自实际安装器结果，未用常量伪造就绪。后续场景仅重建状态对象，不重复安装全局 Harmony。所有 C# 文件临时生成在指定 TEMP 子目录，不提交反编译源或程序集。

16 个用例：安装、真实订阅拳套致死、翻滚、其它枪飞行弹、仅手持539无订阅、非致死、0伤害、重复 ACK、发射后命中前切枪、ACK 前切枪、同 ID 不同实例在命中前/ACK 前替换、弹丸已销毁、丢枪、拳套命中后翻滚、三颗上限/覆盖蓄力/受伤清星。Baseline 预期精确八项行为失败（roll、other-inflight、unsubscribed-539、两种切枪、两种同ID换实例、roll-after-glove）；编译或运行异常不能算负控成功。

## 独立执行命令

在该工作树用 PS7 `-NoProfile`，输出必须是新的 TEMP 直接子目录：

```powershell
& ./tests/test_punchout_source_temp.ps1 -Out 'C:/Users/admin/AppData/Local/Temp/etgm-punch1327-executor-current-r1'
& ./tests/test_punchout_source_temp.ps1 -Out 'C:/Users/admin/AppData/Local/Temp/etgm-punch1327-executor-baseline-r1' -Control Baseline
```

加 `-CompileOnly` 只编译，不启动夹具。作者只执行编译排错，行为执行留给独立 executor。初次 Current 编译因模型 BehaviorSpeculator 缺 Unity bool 转换失败，随后改为继承 MonoBehaviour；失败回执保留。最终 Current r3 与 Baseline r2 均 COMPILED_NOT_RUN。对应目录 `etgm-punch1327-compile-current-r3`、`etgm-punch1327-compile-baseline-r2` 位于 TEMP，旧编译记录另保留，不覆盖失败。

完整产品编译命令（只读使用主仓工具，源指向此工作树）：

```powershell
& 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/tools/build_review_candidate.ps1' -SourceDirectory 'C:/Users/admin/AppData/Local/Temp/etgm-melee-punch-20261120/src' -OutputDirectory 'C:/Users/admin/AppData/Local/Temp/etgm-punch1327-product-executor-r1'
```

作者最终完整编译 `etgm-punch1327-product-compile-r2`：545 源、63 PNG、18 引用，0 错误/100 警告；不是测试通过。生成的源码/EXE/DLL 副本均按独占目录清理，保留 result、compile 日志和 spans，未碰 local/正式插件/资源/存档。

集成提示：旧 instant-area、chain-lightning、instant-effect、explosion、LifeOrb 五个 runner 抽取 Combat 成员但未引入拳套来源字段及类型；主控维护它们的隔离桩时需声明 `PunchoutGunController` 和 `punchoutDamageController`，或引入本票实际来源依赖。本工作者未越过 Punchout 测试写集改这些共享夹具，也未执行它们。WeaponPresentationTests 与 dual runner 未改。

API 仅 GET，无 push/发布/部署。独立执行、独立静核、PR 与票面更新由主控续接。未用 WINDOW，没有 N/T 采样。
