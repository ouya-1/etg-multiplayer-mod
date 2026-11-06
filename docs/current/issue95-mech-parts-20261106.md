# #95 N2 机甲臂/炮口：量具补齐 + 一处我自己读错的客机读数（2026-11-06）

关联 [#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。
普查依据 `docs/current/boss-applicability-survey-20261106.md` §三 #95 N2（原判「缺量具(K)」）。

**产品源码本轮一行未改**；改动只在
`tests/RealPlayBossPresentationRatCase.cs` 与 `tests/RealPlayBossPresentationRatChecks.cs`。

## 一、两具部件在原生里是什么

`decompiled/MetalGearRatController.cs:8-28` 的两个 `MetalGearPart`：

| 部件 | 序列化字段 | 自己的动画器 | prefab 首帧 spriteId |
|---|---|---|---|
| `Tailgun` | `PixelCollider=5` / `DeathPixelCollider=3` / `AttackName="Tailgun"` | `idle_tailgun` / `tailgun_fire` / `death_tailgun` 等 | **214** |
| `Radome` | `PixelCollider=6` / `DeathPixelCollider=4` / `AttackName="Missiles"` | `idle_radome` / `missile_in` / `death_radome` 等 | **168** |

两具各自挂 `BodyPartController`（受击闪白独立），Radome 是 TailGun 的子节点
（prefab 层级 `MetalGearRat/TailGun/Radome`）。它们不是根身精灵的一部分——根身的
`CurrentClip` 相同**不代表**部件在动，也不代表两端建的是同一对部件。

量具因此读的是「部件自己的 `AIAnimator.spriteAnimator.CurrentClip` + `sprite.spriteId`
+ `AutoAimTarget.enabled`」，两端各读各的，不读 prefab 原件
（#93 窗口 f/g 的教训：原件 animator 被产品冻在初始帧，读它是恒值假象）。

判据只有一条 `differ`：两具读数**曾经彼此不同** ⇒ 证明是两具独立部件，而不是同一具读两遍。
`changed`（读数变化过）只记录、不当判据——两具静止时 clip 本来就不变。

## 二、先修一处我自己读错的客机读数

上一轮（窗口 `rat-mech-native-b`）我把客机 `mechReplicaId=-1` 写进 #94/#95 正文，并说
「与 `product-gap:rat-mech-room-transition` 一致」。**那是我的空量具，不是产品没建副本。**

`RatDiscoverMech` 只在 `RatSpawnMech` 里调用，而 `RatSpawnMech` 是 A 端专用。B 端的
`ratMechGuid` 因此恒为 `"-"`，`RatObserveClient` 的 guid 匹配永远对不上；名字兜底也救不回来
——产品把副本改名成 `EtgmEnemy_<id>`，`metal gear` / `mech` 两个子串都不存在。

改成 B 端 setup 阶段也跑一次 `RatDiscoverMech`（纯只读 EnemyDatabase 查找）后，同一份夹具立刻读到：

```
B  mechReplicaId=1   row guid=4d164ba3f62648809a4a82c90fc22cae
```

**所以「客机没有机甲副本」这个说法从现在起作废**；仍然成立的只有「客机没有机甲房接管」
（`cameraZoomMax=1.0`、`clientBossIntro=True` 但无 0.66 镜头/锁房/输入覆盖）。

## 三、读数（窗口 `rat-mech-native-c`，analyzer `verdict=PASS`）

```
A  checks=7/7  caseFailed=0   status=NATIVE_OBSERVED_REVIEW_REQUIRED
   partFirst = -#214#1>-#168#1
   partLast  = blank#121#1>blank#121#1
   partSamples=678  partDiffer=True  partChanged=True
B  checks=3/3  caseFailed=0   status=NATIVE_OBSERVED_REVIEW_REQUIRED
   partFirst = -#214#0>-#168#0
   partLast  = -#214#0>-#168#0
   partSamples=843  partDiffer=True  partChanged=False
```

主机侧读得出来的东西：

- 首帧两具就用各自 prefab 的 spriteId（**214 / 168**）区分开；
- `MetalGearRatIntroDoer.Init()` 的三级 `PlayUntilCancelled("blank")`
  （`MetalGearRatIntroDoer.cs:55-57`）把它们一起推到 `blank`，两具 spriteId 合并成同一个 121
  —— 这正是 `partChanged=True` 这一次变化；
- 两具的 `AutoAimTarget` 始终 enabled。

客机侧：**同一对部件确实建出来了**（spriteId 214 / 168，与主机首帧逐个相同），但

- 两具从头到尾没有剪辑（843 个样本恒定 `-#214#0>-#168#0`）；
- 两具的 `AutoAimTarget` 都是 disabled。

## 四、客机为什么不动（代码读出，非本窗证明）

两条都在产品源码里，本轮只读不改：

1. `HasMirroredBossChildren`（`src/EtgMultiplayerBossChildren.cs:62-80`）的名单是
   BulletKing / 四个指定 GUID / DoorMimic / DraGunIntro / AdvancedDraGun / HighPriest /
   TankTreader / Statue，**不含 `4d164ba3…`** ⇒ 这两具不进 0xAD 子件镜像通道。
2. 副本创建时除少数豁免外**所有 MonoBehaviour 被关**
   （`src/EtgMultiplayerMod.cs` 的副本组件循环）⇒ 两具部件自己的 `AIAnimator` 不会跑。

这两条能解释「读数恒定」，但**不能**据此说产品「应该」镜像它们——那是产品改动，另计。

## 五、边界

- 只覆盖 N2 的 TailGun/Radome 两具；N1 入场的 `intro dummy` / `intro dummy lights` 没有单独读数。
- N3 转阶段（机甲→Punchout）不在本窗：`MetalGearRatDeathController.OnDeathCR` 的
  `Instantiate(PunchoutMinigamePrefab)`（`:113`）未触发，Punchout 场景对象的身份绑定仍属缺量具。
- `UNCOVERED(product-gap:rat-mech-room-transition)` 原样成立：客机仍无 0.66 镜头/锁房/输入覆盖。
- `fixture:staged-same-room`、`fixture:pitfall-physics` 两条夹具边界照旧。
- 只覆盖同机双进程；Steam/异地四端仍属 #15。

证据 `docs/current/evidence-95-mech-parts-20261106.json`。
