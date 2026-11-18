# #963 普通 AIShooter 枪姿态（2026-11-18，工作树候选）

父审查 #928。缺口登记于 `667053d2`，当前候选基线 `f35a0571`，插件 0.318.0、compat318、wire255。

## 原生事实

- `AIActor.Awake` 调 `aiShooter.Initialize()`（`decompiled/AIActor.cs:927`）；`Initialize` 用 `gunAttachPoint` 建枪并缓存 `attachPointCachedPosition` / `attachPointCachedFlippedPosition`（`decompiled/AIShooter.cs:581-582`）。
- `AIActor.Update` 每帧 `aiShooter.AimAtTarget()`（`decompiled/AIActor.cs:1245`）；`AimAtPoint` → `Gun.HandleAimRotation(point, limitAimSpeed:true, AimTimeScale)` → `HandleGunFlipping()`（`decompiled/AIShooter.cs:624-671`、`:756-798`）。
- `HandleAimRotation` 把角度量化后写 `m_attachTransform.localRotation`（`decompiled/Gun.cs:2093-2100`），并用 `prevGunAngleUnmodified` 做速度限幅。
- `HandleGunFlipping` 在 `|GunAngle|>105` 或 `<75` 时切挂点侧并传入翻转布尔值，回差区保留上次结果。非 `ForceGunOnTop` 且角度在闭区间 `[25,155]` 时枪高 -0.075、所有手高 0.05；其余角度或强制在上时双手枪高 0.875、其他枪高 -0.075，所有手高 0.15。`forceFlat` 跳过两处枪高写入，取 `Gun.Initialize` 写的 0.25。普通手没有玩家 owner，播放器专用的额外手高没有进入这条路径（`decompiled/AIShooter.cs:756`、`decompiled/Gun.cs:1272`、`decompiled/PlayerHandController.cs:65`）。
- `GunHandController.Update` 另有一套：按 `m_body.aiAnimator.FacingDirection` 决定枪高 0.1 / -0.2，读 `GunFlipMaster` 或 `|m_gunAngle|` 切 `HandleSpriteFlip`（`decompiled/GunHandController.cs:211-240`）。

## 当前候选

`0x10` 每条 24B，满包 48 条共 1160B。+0 至 +17 保留身体数据与序号，+18 为实际挂枪父节点可见角（i16，1/16°），+20 的五位依次为存在、最近一次原生翻转入参、挂点侧、实际 `FlipY`、手高档，+21 为枪高档（0 保留副本原值，1/2/3 对应 -0.075/0.875/0.25），+22 至 +23 保留。读取时保留位计入 `snapUndefinedFlagCount` 并拒收该条。新长度经既有入口验证，live 和 pending 共用同一逐实体序号。

翻转捕获取自 `Gun.HandleSpriteFlip(bool)` 入参。`forceFlat` 可同时呈现 `FlipY=false` 与镜像枪局部偏移。挂点位置读 `AIShooter.Initialize` 的两处缓存，手高从作者写成同档的手列表取样。每把枪首次解析时读取缓存，销毁时释放。副本只在可见角变化或换枪时重建枪旋转，手每拍在真实挂点量化跟随、更新显隐和深度。

## 拟态后续

拟态每个 `GunHandController` 自建枪，`Start` 写初高 0.05，`Update` 按该控制器的遮挡规则写 0.1/-0.2，并读取各自的 `GunFlipMaster` 或回差。这条路径的枪角、层级与翻转需要逐枪配对。现有副本按本端子节点收集组件，缺跨端资源槽位对应证据。留待核各资源的枪数、槽位身份、主从关系后再定 6B 的双枪编码。原 #939 显隐、#960 手跟随继续适用。

## 验证与边界

完整私有构建 530 源、0 错、102 警告。CLR 切片执行原生瞄准、翻转、平枪初高和手跟随方法体，覆盖回差、锁平装填、单/双手、强制在上、乱序、pending、旧长度和保留位。8 个枪姿态变异均编译成功并触发断言失败。身体高度 30 项、presence 1331 项、拟态 #939 的 211 项与 #960 九个变异，以及爆炸/连锁闪电/即时效果相邻切片通过。独立复核待交接，实机与像素缺证，未用 WINDOW。
