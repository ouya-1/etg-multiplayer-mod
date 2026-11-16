# SpawnProjModifier 随机选敌夹具（#1090）

产品提交 `960cc664e482f984c60f969f1f029a29688e1ce5`，整合为 `3b221266`；真实负控固定 `2fe41037`。独立r1已执行当前16/0、真基线精确6失败/10通过，compile0/各3warnings、test0/1、runner0；实际输入f62ddbe5。相邻Homing10/0与Bore16/0、产品/夹具独核完成，日志及生成物清理见证据台账。最终集成303、未实机/未用WINDOW，无N/T。

## 实际执行范围

`test_player_projectile_targets_temp.ps1 -Suite Spawn` 在独占新TEMP目录抽取外部原生源码，使用当前工作树或真实基线的完整 `EtgMultiplayerPlayerProjectileTargets.cs`，由真实产品installer调用Harmony。执行链为：

`InstallPlayerProjectileTargetHooks → Harmony.Patch(Update) → 原生Update初始化p/m_srb并累计elapsed → 改写GetRandomActiveEnemy(false) → 实际产品候选helper → 原生Update空/重复break及角度计算 → 原生SpawnProjectile → CLR SpawnManager池模型 → 原生Owner/Shooter赋值`。

2026-11-15 #1112 相邻夹具维护基于正常合入 `00e8b51a` 的产品：共享空 `ChainBulletsModifier.DoChain` 与 `Vector2.GetAbsoluteRoom` 仅满足新增安装依赖，不验证Chain行为。runner为Spawn定义 `PLAYER_PROJECTILE_TARGETS_SPAWN`，沿用本套已有 `SpeculativeRigidbody.UnitCenter`，排除共享简化刚体以免重复类。原16项行为断言、抽取及真基线预期保持；本轮仅编辑，未编译、未测试、未调用API，旧结果不改写，未用WINDOW。

2026-11-15 #1115 必要相邻维护：clean 树正常合入 `origin/main c7903dc5` 后，共享模型只补空 `InstantlyDamageAllProjectile.Move` 和调用即抛出的 `RoomHandler.ApplyActionToNearbyEnemies` 安装依赖。`fc1b4fda` 的条件定义、已有 `Vector2.magnitude`、Spawn16断言与真基线保持；不改变TEMP原生替换，范围选敌另由独立 #1115 夹具覆盖。本轮未编译、未测试、未调用API，旧结果不改写，未用WINDOW。

原生源仅抽取到TEMP，不入库、不改写方法体：

- `SpawnProjModifier.cs`：全部字段和枚举、完整 `SpawnPos` 属性、完整 `Update`、完整 `SpawnProjectile`。未抽取碰撞分支及其三个handler。保留字段原始初始化值和属性标记；fixture显式设置已确认198的flight/complex/aimed=true、2秒、每次1发输入。
- `Dungeonator/RoomHandler.cs`：真实 `GetRandomActiveEnemy(bool)` 以及 `activeEnemies/s_tempActiveEnemies` 两字段。fixture将两房间的模型注册列表分别绑定到抽取的 `activeEnemies`；fallback执行原生查询，未在fixture复写其筛选循环。
- 完整外部 `HomingModifier.cs` 仍供原installer安装；共享Bore空方法只满足安装依赖。Spawn套不执行Homing/Bore行为case。

`Update`查询用的是它自己先 `GetComponent<Projectile>()` 初始化的私有 `p`；`m_projectile`只在后续 `SpawnProjectile` 中初始化。第2项明确以两个字段都为null开始，由实际Harmony后的Update驱动；错误改用 `m_projectile` 不能靠预置字段掩盖。IL用例核唯一query、p初始化先于query、`ldarg.0/ldfld p/call`，并核非query指令保持。额外标签和异常块仅用于直接transpiler的结构断言，不把人工异常块输入Harmony执行，不声称原生Update存在该异常块。

## 模型边界

Unity对象真假及销毁、GetComponent、房间/楼层/复制体标记、时间、向量、Random.Range、资源输入、SpawnManager实例化、sprite/动画/音频/碰撞注册均为CLR模型。随机模型记录调用次数和上界，并按预设整数返回，验证候选数和单次抽签；不验证随机分布，也不要求复制体字典顺序与原生注册顺序跨端相同。原生随机fallback同样使用这一随机模型。

SpawnManager创建普通子Projectile并记录prefab、位置和角度；Owner/Shooter/SpawnedFromOtherPlayerProjectile由抽取的真实SpawnProjectile写入。模型不负责代写这些被断言字段。完整SpawnProjectile虽参与编译，未触发的Helix/Robotech、后处理、外观继承、数据继承、音频/物理副作用不算已验证。没有实际Unity池、prefab资源materialization、网络或像素证据。

198普通Boo_Projectile的绑定及flight/complex/aimed输入沿用已完成的实际资源和双重源码审计；135仅缩短cooldown。`spawn-reduced-cooldown`输入0.5秒是代表性缩短参数，未执行synergy processor，不把该数值冒充135资源实读倍率。`spawn-disabled-flight-retains-timer`仅指真实 `spawnProjectilesInFlight=false`，不冒充Unity禁用MonoBehaviour的调度测试。

相邻Homing/Bore模型仅补Spawn安装所需类型/私有p/空Update、IsHarmlessEnemy和Random API；其GetRandomActiveEnemy默认抛出，若意外进入该安装依赖会显式失败。仅Spawn套在TEMP替换整个Spawn空类及room查询方法，避免重复字段/类型。共享类型改为partial，Spawn专用依赖只随Spawn套编译。旧Bore真a25负控仍只适配那个不执行的旧Homing直调签名；Spawn真2fe41037已是双参数transpiler，完全不适配或注入产品行为。旧Homing10/Bore16历史结果保持，不在本次重跑。

## 冻结判据（尚未执行）

候选预期 **16 PASS / 0 FAIL / 0 ERROR**；真 `2fe41037` 预期 **10 PASS / 6 FAIL / 0 ERROR**。以下六条失败消息由runner逐字匹配：

| 用例 | 真基线指定失败消息 |
|---|---|
| spawn-il-query-p-stack-preserved | `Spawn installer did not patch Update` |
| spawn-update-initializes-p-before-query | `Update did not spawn toward the local replica using initialized p` |
| spawn-random-filters-and-single-draw | `local random selection did not retain valid nonharmless candidates with one draw` |
| spawn-room-floor-replica-membership | `Spawn did not query replicas in the modifier room and current floor` |
| spawn-resource-cooldown-and-owner | `198 cooldown elapsed without a replica-directed child` |
| spawn-reduced-cooldown | `reduced cooldown did not retain replica targeting and native residual` |

这六项是一项安装结构和五项行为观察，不是六个独立机制。行为差异均由真基线缺Update hook、native房间无复制体产生；没有把编译失败或任意crash算反例。基线安装结构在查不到patch处即抛普通断言，不继续访问不存在的adapter。

其余10项为：连续重复目标立即break、不同目标序列可回到非相邻旧目标、空/全无效候选无抽签、host fallback、其他玩家fallback、非玩家/null owner fallback、无plugin/会话未启动fallback、flight关闭不累计、非aimed扇形发射、source transform发射。循环/计时对照在native和replica列表中提供同一目标，因此基线也实际执行SpawnProjectile，验证Owner及原控制流。筛选正向含null、已销毁、harmless和保留的IsGone/不值得射击/dead/不可伤/Unique/不可见不可命中候选，不扩Homing过滤；房间正向刻意分开modifier位置、Owner.CurrentRoom和Projectile.LastPosition。

runner要求固定16条完整用例名恰好各一次、完整summary、退出码和指定失败消息。编译失败、ERROR、缺/多用例、其他FAIL、异常退出均为执行失败，不能返回负控成功。

## 交给executor的入口

以下仅为执行输入，本次未运行。请在已整合此fixture和产品的树中，启动PS7 `pwsh -NoProfile` 会话后执行，每次使用未存在的TEMP直属目录：

```powershell
$game = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon'
$native = "$game/multiplayer_mod/decompiled"
$parameters = @{
    Suite = 'Spawn'
    NativeSource = "$native/HomingModifier.cs"
    NativeSpawnSource = "$native/SpawnProjModifier.cs"
    NativeRoomSource = "$native/Dungeonator/RoomHandler.cs"
    CoreDirectory = "$game/BepInEx/core"
}
& ./tests/test_player_projectile_targets_temp.ps1 @parameters -Control Current -Out "$env:TEMP/etgm-spawn1090-current-r1"
& ./tests/test_player_projectile_targets_temp.ps1 @parameters -Control Baseline -Out "$env:TEMP/etgm-spawn1090-baseline-r1"
```

`ParserDirectory`默认当前PS7目录，仅加载Roslyn做语法选段。Framework64 csc C#5显式引用System/System.Core及外部0Harmony；复制原有Cecil/RuntimeDetour/Utils依赖。正控test预期0、负控test预期1，runner满足各自判据及清理后均正常退出。`result.json`记录明确绝对 `outputDirectory`、control和源提交，`spans.json`记录外部选段路径及起始行。

生成源码/exe/依赖副本全部登记在既有ownedPaths，finally验证TEMP直属绝对路径、所有祖先非重解析点、目录与文件所有者、活跃进程消费者后逐文件删除。保留compile.log/test.log/result.json/spans.json；不递归删目录，不删外部源，不碰local、正式插件或别的worktree。本次未生成运行产物，无需执行清理，也未改写旧测试记录。
