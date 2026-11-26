# #44 瞬时单目标视觉

`EtgMultiplayerInstantSingleVisual.cs` 在 `InstantDamageOneEnemyProjectile.Move` 中记录实际执行的 FadeToColor、StickyFriction、TimedFreezeFrame 调用，以及三个独立 `SpawnManager.SpawnVFX` 重载创建的目标 prefab 实例。Move finalizer 在 `PlayEffectOnActor` 与 `DieInAir` 完成后读取每个实例的最终 Transform 和 sprite placement。单个 `0x36` Event 携带来源槽、序号、Gun ID、已执行调用参数、每个 VFX 实例姿态；最大体 1092 字节。客机只播放视觉，不选敌、不伤害、不改变主机原生调用。

来源枪地址由运行实例的 `DamagedEnemyVFX` 与数据库中可触发 CriticalReplacement 的实际组件引用匹配，不使用 `PossibleSourceGun`。收包时在消费端解析 Gun、启用的 critical binding、组件与 VFX；错误地址不执行且不占用序号。当前资源中 gun 537 是启用 binding，gun 761 指向同一 replacement 但不允许暴击。

## 离线夹具

在 Windows PowerShell 7 下运行，传入从安装资源重新生成的 JSON：

```powershell
pwsh -NoLogo -NoProfile -NonInteractive -File tests/test_instant_single_visual.ps1 -ResourceFile <fresh-resource.json>
pwsh -NoLogo -NoProfile -NonInteractive -File tests/test_instant_single_visual.ps1 -Mutation TrustPossibleGun -ResourceFile <fresh-resource.json>
```

runner 从安装的 `Assembly-CSharp.dll` 使用 Mono.Cecil 读取 Move/ProcessEnemy 的实际调用签名与三个不同 SpawnVFX 重载；CLR 编译本地反编译 Move/ProcessEnemy、PlayEffectOnActor 及三份 SpawnVFX 源方法，安装 Harmony 并执行当前两个产品文件。夹具覆盖正副枪映射、critical 地址解析拒绝、每个重载产生的实例与最终位置、无目标白闪/粘滞/死亡视觉、重复序号、binding 变更、host relay 与多项有效负控。运行产物只写 TEMP 独立目录。

**验证边界：** CLR/Unity/Room/Player/Actor、damage endpoint、Pixelator/Friction endpoint、`DieInAir` 中实际位置变化、对象池 `Spawn`、运输与 peer/envelope admission 均为夹具替身；Cecil 是对安装程序集的静态元数据读取，不执行该程序集。没有启动游戏、Unity、Steam 或 Wwise，不验证像素、SDK 可靠性或实机时序；不是端到端或实机验收。
