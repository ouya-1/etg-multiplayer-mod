# #1322 近战剑弧离线夹具来源

基线固定为 `1096cf83793d6df10c166e3690106857c580abe6`。Current 编译工作树完整 `EtgMultiplayerPlayerProjectileTargets.cs`，Baseline 用 `git show` 读取该真实提交的完整同文件；两者均检查对应 Mod 中的 installer 入口，运行同一份夹具、同一批外部原生方法，不删除 hook 制造负控。

静态调用链：`Gun.HandleSlash`（本地反编译 Gun.cs:2388）每帧调用 `HandleHeroSwordSlash`（2310），后者在2358调用 `DealDamageToEnemiesInArc`（2243）；Gun.Update 的换弹 blank 伤害也在1682调用它。因此本修复覆盖该 Gun 公共剑弧查询，未限制 IsHeroSword。角度原样保留 `Mathf.DeltaAngle(CurrentAngle, target) < arcAngle`，不加 Abs，不重放完整 slash。

RoomHandler.cs:3931 的 All 查询直接返回私有 `activeEnemies`；RoomClear 才复制过滤。3882 的 RegisterEnemy 显式加入列表。AIActor.cs:2201 的 ConfigureOnPlacement 才进行放置注册；其 Update 的 mimic 迁房路径也会注册。产品 Mod.cs:3010 裸 Instantiate 后标记 NetworkEnemyReplica，随后关闭 AIActor 等行为、填 enemyStates，未调用放置/注册；不是把 Scene 中所有 AIActor 自动枚举为 activeEnemies。原五个 projectile hook 均未覆盖 Gun。以上以主安装 CodeGraph 只读查询和当前隔离树源码交叉核对，不把主安装索引视为本树修改后的索引。

runner 通过 Roslyn 从外部 `decompiled` 原样抽取以下成员，仅写入 fresh TEMP：

- Gun 的完整 `DealDamageToEnemiesInArc`、`DealSwordDamageToEnemy`。
- RoomHandler 的 `activeEnemies` 字段、`ActiveEnemyType` 枚举及单参数 `GetActiveEnemies`，真实执行 All/RoomClear 列表机制。
- BraveMathCollege 的 `ClosestPointOnLineSegment`、`ClosestPointOnRectangle`、`Atan2Degrees`，保留真实 hitbox 几何算法。

夹具执行真实产品 installer，由真实 Harmony patch 抽取的 Gun 方法；行为用例只经 Gun.Strike 调用该方法，未改写方法内查询为测试 helper。IL 用例核唯一 query 的 `ldarg.0 / call`、标签/异常块转移及所有非 query 指令保留。人工标签/异常块只用于直接 transpiler 结构检查，不输入 Harmony 的执行安装。

Unity 对象真值、向量原语/DeltaAngle、房间格子/楼层数据、replica 标记、Gun owner/module 属性为 CLR 模型。PhysicsEngine 提供确定射线结果；HealthHaver/KnockbackDoer/impact/sticky 只记录真实 Gun 方法的调用参数。NativeEnemies 由用例显式准备，不运行 RegisterEnemy。五个旧 projectile 方法是空安装依赖，不代表其行为回归通过。nested case 在真实 Gun 调伤害时回调实际产品 projectile 查询，核两个列表互不清空，未执行真实 Homing 运动。未执行 Unity、原生游戏、完整 slash、网络伤害权威/传输或像素验收；未用 WINDOW。

固定预期：Current **19 PASS / 0 FAIL / 0 ERROR**；Baseline **15 PASS / 4 FAIL / 0 ERROR**。基线四条精确失败：

| case | 消息 |
|---|---|
| melee-il-query-stack | `Melee installer did not patch DealDamageToEnemiesInArc` |
| melee-local-unregistered-replica | `Local sword did not replace native targets with unregistered replicas` |
| melee-room-floor-replica-membership | `Melee did not select only current-floor room replicas` |
| melee-null-native-list | `Melee did not query replicas when native activeEnemies was null` |

其余用例两 control 均应通过，使用同一 actor 同时作 native/replica 输入来核原合同，避免以空列表假通过。覆盖严格距离/角度、原负角可命中、矩形接触点、遮挡与命中自身刚体、射线 mask/free、alreadyHit/首次 sticky、多刚体只伤一次、原生筛选/不新增 harmless 等过滤、damage/force 默认及覆盖、impact 参数、嵌套 projectile 查询、主机/外人/AI/离线/无插件回落及缺 owner/room 的早退。

由独立 executor 在 PS7 禁 profile 执行（每次自动选新的 TEMP 直属目录）：

```powershell
Set-Location -LiteralPath 'C:/Users/admin/AppData/Local/Temp/etgm-melee-targets-20261120'
$game = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon'
$parameters = @{
    NativeDirectory = "$game/multiplayer_mod/decompiled"
    CoreDirectory = "$game/BepInEx/core"
}
& ./tests/test_melee_targets_temp.ps1 @parameters -Control Current -Out (Join-Path $env:TEMP ('etgm-melee1322-current-' + [guid]::NewGuid().ToString('N')))
& ./tests/test_melee_targets_temp.ps1 @parameters -Control Baseline -Out (Join-Path $env:TEMP ('etgm-melee1322-baseline-' + [guid]::NewGuid().ToString('N')))
```

添加 `-CompileOnly` 只抽取/编译，不启动测试 exe，不计验收。runner 保留 compile/test 日志、spans.json（源路径与行号）和 result.json；只清理本次登记的生成源、exe、依赖副本。清理前核 TEMP 直属路径、祖先重解析点、所有权和活跃进程消费者，无递归删除、不触碰 local 或外部输入。编译错/异常/超时不算负控成功。全编与独立核验交主控。

实施者仅完成 Current/Baseline 的 CompileOnly，两者0编译错误，均 `COMPILED_ONLY_TEST_NOT_RUN`；存在旧 Harmony 的 CS1701 引用版本警告和安装依赖空字段的 CS0169。首次准备因 Atan2Degrees 多重载抽取失败，已限定 Vector2 重载后重新编译，旧准备失败记录保留；未执行行为正负控，未宣称19项通过。旧独立 projectile 夹具若编译整个产品文件，需要其模型提供新 Gun 安装依赖；本轮未修改或重跑那些现有测试。
