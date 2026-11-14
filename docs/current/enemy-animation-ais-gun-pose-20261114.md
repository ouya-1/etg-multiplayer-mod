# #963 普通 AIShooter 枪姿态缺口（2026-11-14，登记待办）

父审查 #928。基线 `667053d2`。本文件只记录源码事实与范围，**没有实现**。

## 原生事实

- `AIActor.Awake` 调 `aiShooter.Initialize()`（`decompiled/AIActor.cs:927`）；`Initialize` 用 `gunAttachPoint` 建枪并缓存 `attachPointCachedPosition` / `attachPointCachedFlippedPosition`（`decompiled/AIShooter.cs:581-582`）。
- `AIActor.Update` 每帧 `aiShooter.AimAtTarget()`（`decompiled/AIActor.cs:1245`）；`AimAtPoint` → `Gun.HandleAimRotation(point, limitAimSpeed:true, AimTimeScale)` → `HandleGunFlipping()`（`decompiled/AIShooter.cs:624-671`、`:756-798`）。
- `HandleAimRotation` 把角度量化后写 `m_attachTransform.localRotation`（`decompiled/Gun.cs:2093-2100`），并用 `prevGunAngleUnmodified` 做速度限幅。
- `HandleGunFlipping` 按 `|GunAngle|` 的 75/105 度回差切 `gunAttachPoint.localPosition` 与 `Gun.HandleSpriteFlip`，并写枪/手 `HeightOffGround`：非开火方向 -0.075 / 双手 0.875，手 0.05 / 0.15（`decompiled/AIShooter.cs:756-798`）。
- `GunHandController.Update` 另有一套：按 `m_body.aiAnimator.FacingDirection` 决定枪高 0.1 / -0.2，读 `GunFlipMaster` 或 `|m_gunAngle|` 切 `HandleSpriteFlip`（`decompiled/GunHandController.cs:211-240`）。

## 当前缺口

`0x10` 记录 20B/条只带位置、flags、clip/frame、影子 spriteId、height、sampleSeq（`src/EtgMultiplayerMod.cs:310`、`:4125-4189`）；`EnemySnapDefinedFlags` 的 bit3/4 只表达枪/手 renderer 是否在画（`:142-148`、`:4263-4264`）。客机副本冻结全部 `MonoBehaviour`（`:2990-3033` 的 `GetComponentsInChildren<MonoBehaviour>` 循环，`mb.enabled = false` 在 `:3033`），因此没有任何代码写 `m_attachTransform.localRotation`、`gunAttachPoint.localPosition`、`Gun.HandleSpriteFlip` 或那两档高度 —— 枪不转、不换镜像侧、不换前后层级、高度停在创建值。

注意：`#960` 补的拟态手 `LateUpdate` 合同正是这条线的下游；枪姿态不复制之前，那条每拍跟随没有可见输入。

## 拟议范围（未实现）

1. `0x10` 记录追加最小枪姿态：`gunAngle`（i16，量化精度按实测选）+ 两个翻转位，共 +4B/条；`MsgEnemySnap` 头与 gameplay wire byte255 不变，兼容版本按既有约定 +1。
2. 客机只重放表现；开火、伤害、目标解析仍留主机。
3. `GunHandController` 的枪高与 `GunFlipMaster` 同批核，能复用同一字段就复用。

不预先放大字段或加理论防护；字段宽度由实测精度决定。

## 边界

源码核对，无实现、无测试、无实机；未用 WINDOW，不声称像素或层级验收。合入前需独立静态核验与完整编译。
