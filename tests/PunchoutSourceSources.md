# #1327 拳套命中来源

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
