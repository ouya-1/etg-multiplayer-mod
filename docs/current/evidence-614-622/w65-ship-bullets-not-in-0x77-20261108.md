# w65：飞船弹丸通道修复前的对照读数（2026-11-08）

## 窗口

`build/native-619-w65`，手动停止（跑到战斗期中段，读数已足够判定）。
该窗用的是**未含**飞船弹丸捕获的候选（`PlayerShotCreated` 只挂在
`PlayerController.DoPostProcessProjectile` / `CustomPostProcessProjectile`）。

## 读数

客机 B 端 `client wait` 连续三条：

```
boss=1 alive=1 hp=4408.0 roomCleared=0 deathChain=0 gun=49 held=1 forceFire=1 dist=6.9
boss=1 alive=1 hp=4184.0 roomCleared=0 deathChain=0 gun=49 held=1 forceFire=1 dist=5.2
boss=1 alive=1 hp=3988.0 roomCleared=0 deathChain=0 gun=49 held=1 forceFire=1 dist=6.6
```

- boss 血量 5200 → 3988 **持续下降** ⇒ 客机的伤害是真的打到 boss 上的；
- `held=1 forceFire=1` ⇒ 客机的开火输入是生效的；
- 但两端 `[shots-make]` 一条都没有 ⇒ **弹丸从未进入 0x77 玩家射击通道**。

## 结论（与代码一致）

`PlayerSpaceshipController.FireBullet`（`decompiled/PlayerSpaceshipController.cs:104-111`）：

```csharp
private void FireBullet(Transform shootPoint, Vector2 dirVec, string bulletType)
{
    GameObject gameObject = base.bulletBank.CreateProjectileFromBank(...);
    Projectile component = gameObject.GetComponent<Projectile>();
    component.Owner = this;
    ...
}
```

它不走 `DoPostProcessProjectile`，而产品的 0x77 捕获只挂在那个回调上
（`src/EtgMultiplayerPlayerShots.cs:183-187`）。所以飞船弹丸从来没被同步过。

这与用户 2026-11-08 的「客机飞机无法攻击」一致：客机在数值上打得到 boss，
但主机屏幕上、以及客机自己屏幕上的队友视角里，都没有那几发弹丸。

## 修复

`EtgMultiplayerPlayerShots.InstallPlayerShotHooks` 补一条
`Projectile.Owner` 的 **postfix**：设进去的 owner 是本端
`PlayerSpaceshipController` 时，把这一发交给已有的 `CaptureLocalPlayerShot`。
与枪械共用同一套 0x77/0x78 记账，没有第二条通道。

验证窗口：w66（`build/native-619-w66`）。
