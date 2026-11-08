# w69：飞船弹丸 0x77 通道实测双向已通（2026-11-08）

## 窗口

`build/ship-shot-w3`，候选 `build/EtgMultiplayerMod.dll`（21:49:28 重建，
含 `12c65d68` 的 `Projectile.Owner` postfix 与 `85c0ba0b` 的按原因去重诊断）。
夹具 `tests/fixtures/boss-presentation-ship-shot-room/`，`past-scene` 路线进 `fs_pilot`。

## 夹具做了什么

两端进 Past 后，反射调原生 private
`PlayerSpaceshipController.FireBullet(Transform, Vector2, string)`
（`decompiled/PlayerSpaceshipController.cs:104-112`），每 ~6 帧一发，共 30 秒。
不集结、不登船、不打 boss、不推进剧情。

选这个方法而不是自己 `CreateProjectileFromBank` + 赋 `Owner`：原生方法自己设
`Owner`/`Shooter`/`collidesWithPlayer`/碰撞例外，弹丸与真实开火同形。

## 四向读数

```
A  status=PASS hookMatched=1118 hookCalls=1118 sent=1944 recv=146 fireCalls=1118
B  status=PASS hookMatched=1070 hookCalls=1070 sent=1366 recv=354 fireCalls=1070
```

| 判据 | 值 | 结论 |
|---|---|---|
| B `playerShotFramesSent` | 1366 | 客机发出 |
| A `teammateShotsCreated` | 146 | 主机收到 ⇒ **客机→主机通** |
| A `playerShotFramesSent` | 1944 | 主机发出 |
| B `teammateShotsCreated` | 354 | 客机收到 ⇒ **主机→客机通** |

`hookMatched == fireCalls`（1118/1118、1070/1070）⇒ 每一发都被
`PlayerShipBulletOwnerSet` 认到，捕获点（`Projectile.Owner` postfix）没有漏。

两端 `primary=PlayerSpaceshipController`、`fireBullet=bound`、`error=-`。

**这两个计数不能直接比大小**：`playerShotFramesSent` 按帧记录累加，
`teammateShotsCreated` 按弹丸 id 只算一次创建。判据只看非零。

## 与修复前对照

w65（未含修复）：两端 `[shots-make]` 一条 slot=1 都没有，
但客机 boss 血量 5200→3988 持续下降 ⇒ 伤害生效、弹丸不同步。

根因：`PlayerSpaceshipController.FireBullet`（`decompiled:104-112`）直接
`bulletBank.CreateProjectileFromBank` 后显式 `component.Owner = this`，
**不走** `PlayerController.DoPostProcessProjectile` / `CustomPostProcessProjectile`，
而 0x77 捕获只挂在后两个回调上。

## 顺带定位：夹具在飞船形态下的量具失效（不是产品缺陷）

同窗口客机 `client wait` 读数：

```
boss=1 alive=1 hp=5200.0 held=0 forceFire=0 gun=49
playerPos=(57.1, 32.2) bossPos=(59.0, 46.5) roomCenter=(56.0, 56.0)
```

夹具的 `CombatTrigger` 走 `player.forceFire`，而
`PlayerSpaceshipController.Update` 的开火条件（`decompiled:320-330`）只读
`BraveInput...GetButtonDown(Shoot)`，**不看** `forceFire`，也不看
`m_shouldContinueFiring` 的普通枪路径。所以 `held=0 forceFire=0` 是夹具量具在
飞船形态下不适用，不能据此判产品。

（`held` 的读法见 `tests/RealPlayBossPresentationFixture.cs` 的 client wait 行；
本条只记录现象，不改夹具——完整 Past 夹具的判据不依赖它。）

## 边界

- 本夹具**不**验收 boss 表现、死亡演出、结局；那些仍归完整 Past 夹具。
- 只验「弹丸进了 0x77 且双向到达」，不验客机屏幕上弹丸的像素位置/材质。
- 没验真实按键路径（夹具反射调 `FireBullet`，绕过 `m_isFiring` 输入层）；
  真实按键下 `Update` 会走同一句 `FireBullet`，所以通道结论可迁移，
  但「按键→m_isFiring→FireBullet」这一段没有本轮读数。
