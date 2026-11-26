# 黑洞表现离线夹具

从仓库根目录使用 PowerShell 7、`-NoProfile` 运行。`-SourceDirectory` 指向待测产品源码，`-ResourceFile` 必须显式传入本轮新生成的资源 JSON。提取器只读游戏资源包；通过 Unity `PPtr` 解析数据库对象，并核对生成对象根上的组件绑定。

重新提取资源快照：

```powershell
$resource = Join-Path $env:TEMP ('blackhole-resources-' + [guid]::NewGuid().ToString('N') + '.json')
python -B tests/BlackHoleResources.py --game 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' --unitypy-path 'C:/path/to/UnityPy' --output $resource
```

提取器读取 `EtG_Data/StreamingAssets/Assets/brave_resources_001`、`shared_auto_001`、`shared_auto_002`，并按 path ID `6081573529375381590` 找到实际 `PickupObjectDatabase`。它核对枪 169 的实际充能模块 projectile 绑定、道具 155 的实际 `objectToSpawn` 根绑定、两者的 `BlackHoleDoer` 组件及资源序列化的材质参数。输出文件采用独占新建；请提供此前不存在的路径。不重新提取 bundle、只校验已提供快照时，可运行 `python -B tests/BlackHoleResources.py <snapshot.json>`。

使用相同的候选源码与本轮快照，执行正控；九个 `-Mutation` 变体逐个替换单个真实产品分支，预期在对应行为检查处失败，并以 `negative-control-rejected` 返回：

```powershell
$source = 'C:/path/to/product/src'
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource -Mutation PrefabStrength
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource -Mutation NoEnd
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource -Mutation FrozenCenter
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource -Mutation ForgetOnPoseFloor
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource -Mutation NoHostCore
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource -Mutation ClientReplicaMutation
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource -Mutation WrongPhysicsCenter
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource -Mutation WrongNovaDamageFlag
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource -Mutation NoScopeMapClear
```

资源快照中的物理字段（半径、实际缓存半径平方、两个引力、伤害半径/DPS、摧毁弹与 Outer Limits）随夹具资源输入逐项进入原版 `BlackHoleDoer.Start`/属性；不是另写一份测试常数。生产候选的四个黑洞源码文件、真实 wire 编解码、协议 Magic 与 Harmony 挂钩在 CLR 内编译执行。夹具通过语法节点从本地 `decompiled/BlackHoleDoer.cs` 提取实际原版 `Start`、`LateUpdate` 的 intro/core/outro、`GetFrameAccelerationForRigidbody`、`AdjustRigidbodyVelocity`、`AdjustDebrisVelocity`、`OuterLimitsProcessEnemy` 和 `OnDestroy` 方法体，未复制一套引力算法。实际 Core 遍历由源玩家执行；接收节点的禁用 helper 也调用刚安装 Harmony transpiler 后的原版体。本轮共 **439 checks / 0 failures**。

Core 子项覆盖原生 Intro→Core 转场、实际执行步/退出边缘、缓存半径平方、DPS×delta、普通敌人/未交战/boss 的原版分流、引力向量、半径外弹、最小 projectile 速度、BulletScript 移除、黑洞吞弹、碎片拉动/吞噬与 pickup 排除。另检查 host 来源伤害归属与恢复、异常 finalizer、嵌套 scope、帧间重复执行与新序号字段更新、接收端只影响本地玩家弹/不修改网络敌怪和远程弹、Outro/End/租期阻止后续物理、peer/binding/floor/session/recovery/loading 及已销毁 helper 全清理。原生方法内本来存在的 `HasBeenEngaged` 判断保持不变；Nova 不以其过滤规则造假。

Planet/Nova 子项实际调用每个禁用 helper 的原版调整方法，测试多个远端 owner 的累计 consumed 计数、28 字节 0x2F 子型回报、slot/binding 归属、重复/心跳重报去重、源 owner 汇总本地与多 peer 数量、恰好一次的 Nova、普通 16 字节源 End 与 helper 终止。客户端 owner 的原版 Nova 调用改走产品 `BeforeEnemyDamage` 的 `0x38` 请求入口；这里验证请求参数与不重复本地直接伤害，真实 host `HandleEnemyHit` / `DrainDeferredHostHits` 接收过滤另由三个独立用例覆盖，**不计入 439 项**：

```powershell
$hostDamageOut = Join-Path $env:TEMP ('blackhole-nova-host-' + [guid]::NewGuid().ToString('N'))
pwsh -NoProfile -File tests/test_player_instant_effect_damage_temp.ps1 -BlackHoleNova -Out $hostDamageOut
```

九个产品变异（`PrefabStrength`、`NoEnd`、`FrozenCenter`、`ForgetOnPoseFloor`、`NoHostCore`、`ClientReplicaMutation`、`WrongPhysicsCenter`、`WrongNovaDamageFlag`、`NoScopeMapClear`）均产生各自行为断言失败；负控失败不是正控失败，也不是产品功能验收。

明确替身边界：CLR Unity/PhysicsEngine/list、Vector 运算与 room 查询模型；伤害只在 `HealthHaver.ApplyDamage` 替身累计金额/归属，`BeforeEnemyDamage`、传输端点、VFX/SFX、材质/Pixelator/相机与 animator 均非真实游戏实现。该测试不运行 Unity/Steam/Wwise，不接真实网络、不验证画面像素或真实帧时序，不测试完整插件构建，**不得据此声称实机/双端验收**。额外观察状态、End 与玩法结果均为离线夹具观察；没有 gameplay replay，也未使用 `WINDOW` 配对。每次运行由 `tests/steam-evidence/OfflineFixture.ps1` 创建独立 TEMP 输出，scratch 已清理，保留的为该 runner 的编译/测试日志和 JSON 摘要。
