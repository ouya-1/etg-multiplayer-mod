# #622 Bullet Past：结构性缺口——目标锁错了 boss

## 资源直读（只读，UnityPy）

`tools/inspect_agunim_health.py` 与 `tools/inspect_special_boss_damage.py`：

```
BossFinalBullet_Agunim  onlyAllowSpecialBossDamage=1  maximumHealth=3.0
BossFinalBullet_Gunon   onlyAllowSpecialBossDamage=0  maximumHealth=700.0
PhantomAgunim           onlyAllowSpecialBossDamage=0  maximumHealth=450.0
```

全库 11 个 bundle 里，`damageTypes` 含 `SpecialBossDamage(0x80)` 的 Projectile **只有一条**：

```
BossFinalBullet_Agunim_Projectile  damageTypes=128
```

—— 即 Agunim 自己发的弹丸。

## 原版机制

1. Agunim 满血 3 点，只吃 `0x80`。
2. 玩家把自己发射的弹丸**反射**回去（`decompiled/Projectile.cs:1928`
   的 `ReflectProjectiles` 分支只改方向、不改 `damageTypes`）。
3. 反射后的弹丸命中时 `ApplyDamage(..., coreDamageTypes, ...)`
   （`:2427` / `:2494`）原样传 `damageTypes`，**没有 owner 自伤豁免** ⇒ 能伤到 Agunim。
4. Agunim 死后 `AgunimDeathController.HandlePostDeathExplosionCR` 让玩家掉进 Gunon 房
   （`BulletPastRoomController.DoGunonPitfall`）。
5. Gunon 700 血、`special=0`，普通枪正常打。

## 夹具的结构性问题

`tests/fixtures/boss-presentation-bullet-past-room/fixture.json` 的
`bossGuid` 是 `2ccaa1b7ae10457396a1796decda9cf6` = **Agunim**。
`BossFixtureFindNearestBoss` 因此整个窗口只锁 Agunim，
而 Agunim 的 3 点血**必须靠反射弹丸**才掉 —— 夹具只做枪械射击。

结果就是 w20 的读数：

```
shots=80 hits=51 hp=3.0 maxHp=3.0 specialOnly=1
```

**这不是产品缺陷，是夹具的击杀手段与这个 boss 的原版击杀机制不匹配。**

## 三条可选路径（都未采用，本轮不勾）

1. **夹具实现反射**（用剑/主动道具反弹 Agunim 弹丸）。
   这是最忠实原版的路径，但要在夹具里复现一套完整的反弹交互，成本与风险都高。
2. **把 `bossGuid` 换成 Gunon**（700 血、普通伤害）。
   能过 `line4Kill`，但那样验的就不是本票写的 Agunim 段，
   且需要确认票面验收条款是否覆盖 Gunon 段。
3. **夹具直接施加 `SpecialBossDamage`**。
   这会让「击杀」不是玩家操作的结果，与夹具既有原则（不直调 `ApplyDamage`）冲突，
   等于制造一个假的通过。

**本轮一条都不采用。** 三条都需要先与票面验收条款对齐，
凭猜测改会写进一个不可信的 PASS。

## 已修好的部分（保留）

- `f4d0867a` 落点改为 boss 所在房：`line2Gather` 由 0 变 1，
  `READY Past native room membership after warp seconds=0.0`。
- `cf5eedb1` 补 `PostProcessProjectile` 订阅：`shots`/`hits` 从 0 变成 80/51，
  弹丸采样恢复正常。
- `maxHp` 诊断：区分出「血量太厚」与「伤害被丢弃」两种完全不同的失败。

## 边界

以上都是静态资源读数 + 窗口读数，不含任何像素/画面验收。
`line3IntroCardBar=0`、`line4Kill=0` 未成立，第 3 项不勾。
