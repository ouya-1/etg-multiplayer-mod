# w64 结论更正：客机本地玩家**是**飞船（2026-11-08）

## 原始错误结论

本文件原名 `w64-client-local-player-not-ship-20261108.md`，声称
「客机本地玩家在 Pilot Past 里不是飞船、仍是普通地面角色」。

**这个结论是错的。** 当时的依据是 `[shots-make]` 里没有 slot=1 的包，
以及客机日志里搜不到 `PlayerSpaceshipController` 字样。两条都是间接推断，
且第二条只是因为产品没打那行日志。

## 更正依据（w66 客机截图，决定性）

`build/native-619-w66/B/screenshots/combat.png` 同一画面里有两架蓝飞机：

- 上半部：P1 的 ghost，**有横向白光弹列**（客机看到的远端口）；
- 下半部：P2 自己的飞船，**没有任何弹丸**。

两架都是蓝色小飞机 ⇒ 客机本地玩家**就是** `PlayerCoopShip`/`PlayerRogueShip`，
飞形态没问题。缺的只是**弹丸同步**。

## 真正的原因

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

它**不走** `PlayerController.DoPostProcessProjectile` / `CustomPostProcessProjectile`，
而产品的 0x77 玩家射击通道只挂在那两个回调上
（`src/EtgMultiplayerPlayerShots.cs:183-187`）。所以飞船弹丸从未被同步。

w65 旁证：客机伤害是生效的（boss hp 5200→3988 连续下降、`forceRefire=1`），
两端 `[shots-make]` 一条 slot=1 的都没有。

## 修复

`12c65d68`：补一条 `Projectile.Owner` 的 postfix，设进去的 owner 是本端
`PlayerSpaceshipController` 时把这一发交给已有的 `CaptureLocalPlayerShot`，
与枪械共用同一套 0x77/0x78 记账。

## 教训

「日志里搜不到某类型名」不能证明该类型不存在——产品只对关心的东西打日志。
判形态要看**画面**或**该形态独有的量具**，不要靠类型名 grep。
