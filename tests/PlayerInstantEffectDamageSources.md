# #1142 瞬时范围伤害离线夹具

本交付仅为夹具作者自查，不是独立验收。固定真基线为 `0bdd6c6c54ba72d61cd3c6f6ed50ccf86514ad95`；Current 自查产品为 `1edea2edcf32446b091cf3cda5b820d1c49a8082`。主控负责最终组合执行、独立审查、Issue/PR 与合入。未调用 API、未推送、未启动游戏、未部署；未用 WINDOW。

## 隔离与运行

在 PowerShell 7、禁 profile 环境，从指定基线创建 detached worktree `C:/Users/admin/AppData/Local/Temp/etgm-1142-fixture-20261116`，启动时核验 pwd、Git root、HEAD、status 均符合且干净。经主控通知仅快进到产品提交 `1edea2ed`。写范围仅本文件与 `PlayerInstantEffectDamageFixture.cs`、`test_player_instant_effect_damage_temp.ps1`，没有修改共享桩、旧 runner、产品或主工作树。游戏目录及其祖先未找到父 `AGENTS.md`，遵守已提供的 PowerShell 7/禁 profile、启动核验和 CodeGraph 优先规则。CodeGraph 只读查询定位到原生 `InstantProjectileEffectModifier.Start`，后续以实际文件与程序集为准。

从本仓库运行，每次使用新建的 TEMP 直接子目录：

```powershell
pwsh -NoProfile -File tests/test_player_instant_effect_damage_temp.ps1 -Control Current -Out "$env:TEMP/etgm-1142-current-$([guid]::NewGuid().ToString('N'))"
pwsh -NoProfile -File tests/test_player_instant_effect_damage_temp.ps1 -Control Baseline -Out "$env:TEMP/etgm-1142-baseline-$([guid]::NewGuid().ToString('N'))"
```

runner 固定 Baseline revision，产品均经 `git show` 读取，不复制候选常量、helper 或补丁进去。缺少 instant installer 时仅跳过安装并产生显式目标失败。编译错误、缺 case、异常、超时或失败断言文本不匹配都不是有效负控。两组使用相同模型与 native 抽取。

## 实际输入与证据边界

默认游戏目录为 `C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon`。输入只读，反编译源码、游戏程序集和依赖副本不入 Git。

| 输入 | 实际使用 | 边界 |
|---|---|---|
| `multiplayer_mod/decompiled/InstantProjectileEffectModifier.cs` | Roslyn 按 Span 逐字抽完整类，包括字段、默认 radius10、完整 Start 与内联 lambda | 不手写 Start、选敌或伤害替身 |
| `decompiled/Dungeonator/RoomHandler.cs` | 逐字抽 `ApplyActionToNearbyEnemies`，用于原生回退/对照 | `activeEnemies` 是显式 CLR 模型列表 |
| `decompiled/Projectile.cs` | 逐字抽 `ModifiedDamage` 属性，读取 `baseData.damage` | baseData 是模型；不模拟 stats 算法 |
| `EtG_Data/Managed/Assembly-CSharp.dll` | Cecil 只读 Start→iterator、MoveNext 的 ldftn/范围调用、回调伤害调用、HealthHaver 可选默认参数 | 不加载/执行游戏程序集，不转换游戏 IL 来假称原生执行 |
| `src/EtgMultiplayerPlayerInstantEffectDamage.cs` | Roslyn 逐字抽完整产品类，运行真实 installer/transpiler/两个 adapter | 没有夹具版 installer 或适配算法 |
| `src/EtgMultiplayerPlayerProjectileTargets.cs` | 实际缓存字段、`PlayerProjectileNearbyEnemyAction`、`PlayerProjectileRoomTargets` | dungeon cell 映射是显式模型 |
| `src/EtgMultiplayerEnemyReplicaLifecycle.cs` | 实际 `IsNetworkEnemyReplica` 与 marker 类 | 包含祖先 marker 判定 |
| `src/EtgMultiplayerCombat.cs` | 实际 BeforeEnemyDamage、QueueEnemyHit、HandleEnemyHit、DrainDeferredHostHits、BuildHitAck、HandleEnemyHitAck 与完整依赖成员 | 不手写主机准入、延后重查、ACK 或去重算法 |
| `src/EtgMultiplayerMod.cs` | 实际 EnemyState/EnemySample、packet builder、ACK 分支；记录 installer 调用位置 | 模型 wrapper 原样返回内部包，未验证信封、传输或连接准入 |
| 爆炸/链电/LifeOrb 产品文件 | 各自实际常量及 damage adapter，爆炸实际 source 类型/有效性方法；进入同一真实 Combat | 仅旗位、Boss 数值、准入、source、延后重查回归，不代各族完整 native 生命周期或 LifeOrb 存魂验收 |
| `tests/PlayerExplosionDamageStubs.cs` | 只读复用，TEMP 内将必要类声明改 partial、移除旧 ModifiedDamage 字段和 DieInAir sink | 共享文件未改；真实 ModifiedDamage 属性与可观测死亡 sink 分别接入 |

`HealthHaver.ApplyDamage` 是记录参数与健康差的 CLR 模型，由实际 NetworkDamagePrefix 打补丁；其结果只能证明产品参数与 ACK 健康差链，不能证明 Unity 原生伤害/无敌帧/死亡副作用。VFX、白闪、shake、radial、DieInAir 都是可观测边界，只核实际 Start 中调用次序与参数/归属；不声称渲染、radial 弹幕数量、Thunderstrike 或物理完成。radial sink 额外触发普通 damage，检验瞬时旗位没有泄漏到后续普通请求。

## Mono 与 Roslyn 编译形状

实际 Mono Assembly-CSharp：Start 构造 `InstantProjectileEffectModifier/<Start>c__Iterator0`；该类型有 modifier 类型实例字段 `$this`。MoveNext 的唯一 `(AIActor,float)` ldftn 指向同 iterator 的 `<>m__0`，回调内有唯一 HealthHaver.ApplyDamage，MoveNext 有唯一范围调用。runner 每次重新读取这些事实与实际 ApplyDamage 默认值（Normal、false、null、false），记录完整相关 IL 文字于 `result.json.nativeMono`。

与产品源码对照：installer 枚举真实 MoveNext 的 ldftn 选此回调，不依赖回调固定名字；transpiler 对非 modifier 声明类型按字段类型查 modifier，覆盖 Mono `$this`。这是只读结构核验，**不是 Mono 安装或运行通过**。

Roslyn 编译逐字 native Start 产生 `<>4__this` 和 outer modifier 上的 callback。夹具实际调用产品 installer，用 Harmony patch info 确认 MoveNext 与该 callback 各命中一次；检查当前 IL 的范围/伤害调用均被真实产品方法替换，再执行完整协程链。没有手造 Mono iterator、空 callback 或无效桩来冒充产品证据。

## 覆盖与真基线失败集

30 个具名 case 覆盖：一帧 yield 后改变 projectile 位置/房间；严格 radius10 边界、负半径与线性实距；错房、错层、非 replica、无效 cell、祖先 marker；原生 IsNormal/health 规则及 IsGone/engagement/collider 不额外过滤；本端、host、无插件、无 session、foreign/null/nonplayer owner；ModifiedDamage、组合 types/None、默认 flags、Boss 不重复乘；inline/deferred 正常准入、非 normal 拒绝、健康/楼层重查、source projectile、实际 ACK、pending 消除、零/致死健康差和请求/ACK 去重；普通0、爆炸4、链电8、LifeOrb16 回归。

主控提供的实际资源输入：390 弱档 damage26/speed200/range50；强档 charge1.5/ammo3/damage36/speed600/range100；types None0、radius10、whiteflash/shake/radial 均 true；Thunderstrike path5930325806287996448，min4/max6，整数4或5，AimFirstAtNearestEnemy=false。本夹具未重新核资源。`resource390-execution-time-modified-damage` 从36开始，在首次 yield 后写入已完成 stats 后的示例54，再通过真实 ModifiedDamage 属性验证执行时取54、types0与 Boss stats9不再次相乘；不把示例54当作实机 stats 测量。速度/range/charge/ammo及 radial 随机数量不属于本夹具执行证据。

固定基线的 **19 个精确预期失败**，case 名、异常类型与消息在 runner 的 `baselineAssertions` 中固定：installer；换房；本端 inline/deferred；radius10；负半径；实距 adapter；房层/marker；native normal/health/gone；Boss；执行时 ModifiedDamage；radial 不泄漏链；host flag32 inline/deferred 准入与 source；非 normal 拒绝；延后 normal 重查；dedup；零/致死 ACK。

其余 **11 个正常对照必须通过**：host native、offline native、foreign/null/nonplayer、session disabled、radial nonplayer guard、host dead/health/floor、延后 health/floor、普通旗位/Boss、爆炸4、链电8、LifeOrb16。基线通过项并不表示瞬时产品缺口已实现。

## 2026-11-16 作者自查

| 组 | 编译与行为 | 输出目录（TEMP 直接子目录） |
|---|---|---|
| Current / 产品1edea2ed | 编译成功；30 cases、0 failures、0 errors；`PASS_OFFLINE_SELF_CHECK_NOT_ACCEPTANCE` | `etgm-1142-current-44b42d3f1e2743e5baad0da06819aeaf` |
| 真基线0bdd6c6c | 编译成功；30 cases、精确19 failures、0 errors、11正常对照通过；`EXPECTED_PRODUCT_REGRESSION` | `etgm-1142-baseline-d2180e28bf95482a80f4ffae7648aa9f` |

首次自查暴露夹具 Begin 把同 case 前一次 VFX 记录误当作“yield 前执行”，两组各2个断言受影响。已改为比较本次 Begin 前后计数；旧失败日志保留，未改写。中间28项版本曾 Current28/0、基线17失败/11正常；新增执行时伤害和host source检查后才得到本表30项结果。

每次 Out 均新建并在创建当时记录目录及每个生成文件实际 owner，再于清理复核，没有将当前用户 SID 当初始 owner。本机实际输出 owner 为 Administrators `S-1-5-32-544`。登记生成来源，结束核绝对路径、祖先/重解析点、owner、活跃进程和生成输入消费者，删除本轮来源已登记的源码、exe、依赖 DLL 副本；无递归删除、无 local 操作。上述最终两组及前序自查均清理成功，仅保留 compile/test 日志、spans、来源登记和 result，供主控审阅。新执行须重新生成输入；清理不改变原失败结论。
