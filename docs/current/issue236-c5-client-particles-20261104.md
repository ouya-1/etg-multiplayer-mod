# #236 C5：客机侧的「粒子」维度此前根本没有读数（2026-11-04）

关联 [#236](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/236) C5
「附属对象/粒子/灯光：各自有客机侧读数」。

## 先把 C5 的三小项对清楚

| 小项 | 客机侧读数 | 状态 |
|---|---|---|
| 附属对象 | `clientThroneSeen`（王座）已有，且已进入 `BossIntroOldKingValidateDeath` 的断言 | 已有 |
| 灯光 | `clientLightCopySeen`（复制的死亡灯光）已有，同一断言 | 已有 |
| **粒子** | **无** —— 客机侧一条行都没有 | **缺** |

所以 C5 真正没成立的是「粒子」这一项，前两项早已在（只是分散在 N1/N4 的 cell 与死亡断言里）。

## 缺口根因

Old King 的**入场没有粒子**：`decompiled/BulletKingIntroDoer.cs` 的 `StartIntro` 只把侍卫
（`BulletKingToadieController`）的 animator 登记进列表，`GenericIntroDoer` 也不发粒子。
粒子只在**死亡演出**——`decompiled/BulletKingDeathController.cs:43-53`：

```csharp
GameObject vfxPrefab = BraveUtility.RandomElement(explosionVfx);
GameObject vfxObj = SpawnManager.SpawnVFX(vfxPrefab, pos, Quaternion.identity);
...
GameObject spawnedExplosion = SpawnManager.SpawnVFX(bigExplosionVfx, collider.UnitCenter, ...);
```

夹具两端都挂了 `SpawnManager.SpawnVFX` 的 postfix，客机本来**会**记到。但记录器有守卫：

```csharp
if (p.bossIntroOldKingDeath == null) return;
```

而 `bossIntroOldKingDeath` **只在 `role == "A"` 分支赋值**
（`tests/RealPlayBossPresentationOldKing.cs` 的主机 spawn 段）。客机没有这一步，
字段恒为 null ⇒ hook 每次早退 ⇒ 客机侧 `authoredExplosionsSeen` / `bigExplosionsSeen`
恒为 0，`deathSpawns` 表恒空。

**实测印证**：旧夹具窗口的 `B/realplay.log` 里 `OLDKING` 行共 477 条，
其中没有任何一条死亡生成记录。

## 修法

不能直接让客机写 `bossIntroOldKingDeath` —— 那个字段还守着
`BossIntroOldKingBeforeOnBossDeath`（`ReferenceEquals(p.bossIntroOldKingDeath, __instance)`），
在客机上置它会让**主机专用的**死亡入口判据在客机上也变真。实测中间版确实污染了：
客机 `onBossDeathSeen=true`，而客机并不跑那条原生入口。

因此新增独立字段 `bossIntroOldKingClientDeath` 与
`BossIntroOldKingShowController()`（按 role 取自己的那份控制器），只用于 VFX 识别；
生成表上限也按客机自己那具控制器的 `explosionCount` 定，与主机同一口径。

顺带把记录器里重复计算的两处 `authoredExplosion` / `authoredBig` 改用已算出的
`countedAuthored` / `countedBig`（同一函数内重复三遍同一比较）。

## 判据

```csharp
BossIntroOldKingCheck(bossIntroOldKingAuthoredExplosionsSeen == bossIntroOldKingAuthoredExplosions
    && bossIntroOldKingBigExplosionsSeen == 1, ...);
```

与主机同口径：客机自己那具控制器的 `explosionCount` 逐个对上、大爆炸恰好 1 次。
不成立时给 `BossIntroOldKingUnobserved("objectExists", "the client's authored death-show
particles", ...)` 出口，写明两轴实测数，不静默跳过。

第一版写的是 `> 0 && > 0`，被独立核验指出会放行「15 个里只出 1 个」——客机此时
**已经能读到** `bossIntroOldKingAuthoredExplosions`（15），没有理由不逐数对上。已收紧。

## 实测

窗口 `native236v2-20261104-023601`（候选 `local/issue4-20261104-023516648-1478f5f1`，
DLL SHA256 `f227dc83…ec79`，`status=PASS`，两个真实 `EtG.exe`）：

```
客机  OLDKING-CHECK True the client's death show spawned its own explosionCount
                      explosions and one big one (15 of 15, big=1)
客机  deathSpawnsDropped=0
客机  0 条 OLDKING-CHECK False，0 条 OLDKING-UNOBSERVED
主机  OLDKING-CHECK True the show spawned its own explosionCount explosions
                      from its own prefab list (15 of 15)
```

两端的 `15` 来自同一 prefab 上 `BulletKingDeathController.explosionCount` 这个序列化字段，
不是各自独立数出来的巧合。

中间版窗口（字段共用 `bossIntroOldKingDeath`，已删除）读数相同 `15/1`，但它同时把
客机 `onBossDeathSeen` 污染成 `true`；最终版窗口该值为 `false`，说明拆分字段确实
把主机专用判据隔离住了。

## 边界

- 这一格证明的是「客机**自己的死亡演出控制器**发出了与主机同类的 VFX」，
  不是「客机屏幕上像素级一致」。
- Old King 入场没有粒子，所以「粒子」这维的证据只能来自死亡段；这是原生事实，不是取舍。
