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

## #1238 拟态双枪候选（compat319）

UnityPy 1.25.4 直读本机 StreamingAssets/Assets 和 EtG_Data 顶层 `.assets` 共 33 个文件。命中 `enemies_base_001` 的绿、银、木宝箱和墙拟态，每具两把 Magnum（38）。四具都是左手 `GunFlipMaster` 指向右手，右手没有 master。墙拟态右手在层级内排第一，三具宝箱为左手在前。两端按引用角色绑定左右槽。

`0x10` 在本分支中每条 24B。`+21` 的 bit7 选择双枪布局，`+18..19` 和 `+20..21` 分别编码左、右槽，小端。每槽 bit0–7 为实际挂枪父节点的角度除以 2（0–179），Magnum 原生每 10° 一档。bit8 表示原生 `HandleSpriteFlip` 已经设置过枪的局部位置，bit9/10 分别为前层 0.1 和后层 -0.2，均清零为初高 0.05。bit11–14 依次为节点激活、枪可见、手可见、最终 `FlipY`。左槽 bit15 保留。普通枪手沿用 318 的 `+18..21` 布局。两类记录均要求 `+22` 和 `+23` 为零，任一非零即拒收。组合版 FPS 字段从 `+24` 开始。

客机从快照恢复每把枪的旋转、翻转后的局部位置、深度和显隐，再按各自的真实挂点移动手。`tests/test_enemy_gun_pose.ps1` 覆盖同角、分角、两侧单独激活、从枪翻转、同一 90° 回差的两个结果，以及迟到副本首次收到已复位的枪。证据范围为资源直读、离线方法回归与私有编译。

## 验证与边界

完整私有构建 530 源、0 错、102 警告。CLR 切片执行原生瞄准、翻转、平枪初高和手跟随方法体，覆盖回差、锁平装填、单/双手、强制在上、乱序、pending、旧长度和保留位。8 个枪姿态变异均编译成功并触发断言失败。身体高度 30 项、presence 1331 项、拟态 #939 的 211 项与 #960 九个变异，以及爆炸/连锁闪电/即时效果相邻切片通过。独立复核待交接，实机与像素缺证，未用 WINDOW。
