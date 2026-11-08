# w20：51 次命中打不掉 3 点血（2026-11-09）

## 窗口

`build/native-622-bullet-w20`，含 `cf5eedb1`（补 `PostProcessProjectile` 订阅）。
`status=FAIL`，`UNOBSERVED(stage-timeout:kill)`。

## 决定性读数

```
gun=狙击步枪 hp=3.0 maxHp=3.0 ammo=0 specialOnly=1 shots=80 hits=51 liveShots=0
```

| 量 | w19（无订阅） | w20（有订阅） |
|---|---|---|
| `shots` | 0 | **80** |
| `hits` | 0 | **51** |
| `hp` / `maxHp` | 3.0 / 3.0 | 3.0 / 3.0 |

**80 发命中 51 次，boss 血量一点没掉。**

## 这排除了什么

- **不是采样缺失**：`cf5eedb1` 之后 `shots`/`hits` 都非零。
- **不是没打中**：51 次 `OnHitEnemy` 回调，`body.aiActor != null`。
- **不是血量太厚**：`maxHp=3.0`。
- **不是瞄准/遮挡**：命中计数本身就是证据。

## 剩下的唯一解释

`specialOnly=1` ＝ `health.OnlyAllowSpecialBossDamage`。
原生 `decompiled/HealthHaver.cs:629`：

```csharp
if (OnlyAllowSpecialBossDamage && (damageTypes & CoreDamageTypes.SpecialBossDamage) != CoreDamageTypes.SpecialBossDamage)
{
    damage = 0f;
}
```

命中发生了、扣血被这条门置 0。这与「51 次命中、血量不动」完全吻合。

静态侧已核：`SpecialBossDamage`（`CoreDamageTypes.cs:14` = `0x80`）在整个
`decompiled/` 里**没有任何生产者**；`OnlyAllowSpecialBossDamage` 也只有
`HealthHaver.cs:128` 的声明、无赋值点 —— 两者都是 prefab 上的序列化配置。

## 对夹具的含义

`BossFixtureGunId = 49`（狙击步枪）的弹丸 `damageTypes` 不含 `0x80`，
所以**无论打多少发都不可能有伤害**。这不是重试或调预算能解决的问题。

要过 `line4Kill`，必须让伤害带上 `SpecialBossDamage`。可选路径（都需先核实原版）：

1. 原版 Bullet Past 里玩家用的就是一把带该位的武器 —— 找它的 prefab/ID。
2. Agunim 的 `OnlyAllowSpecialBossDamage` 在原版里由某段脚本在特定阶段关掉 ——
   但 `grep` 全 `decompiled/` 无赋值点，这条要先证伪。
3. 夹具改用 `HealthHaver.ApplyDamage` 的 `SpecialBossDamage` 路径模拟 ——
   这会让「击杀」不再是玩家真实开火的结果，与夹具既有原则冲突。

**本轮不采用任何一条**，因为三条都还没核实，凭猜测改会制造一个假的通过。

## 判定：本轮不勾

`line3IntroCardBar=0 line4Kill=0`，第 3 项未成立。
下一步的第一件事是核实上面三条路径哪条是原版真实行为，而不是继续重跑窗口。
