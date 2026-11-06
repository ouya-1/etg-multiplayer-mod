# #95 N4 客机机甲死亡演出：白名单补齐 + 专用重放（2026-11-06）

关联 [#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 一、票面缺口的原文

#95 的 N4 一格写着「机甲专用死亡不在手动 D 白名单」。本轮核实它确实是产品缺口，
补上并跑通。

## 二、根因

`decompiled/MetalGearRatDeathController.cs:19-20`：

```csharp
public void Start()
{
    base.healthHaver.ManualDeathHandling = true;
    base.healthHaver.OnPreDeath += OnBossDeath;
    base.healthHaver.OverrideKillCamTime = 3.5f;
}
```

与 #94 的 `ResourcefulRatDeathController` 完全同形（`ManualDeathHandling = true` + 订阅
`OnPreDeath`），但 `HasManualDeathShow` 的白名单里没有它。缺这一条时：

- 主机的移除包不带 `DeathFlagsBoss`；
- 客机的 `ReplayBossDeathShow` 根本不触发（`src/EtgMultiplayerMod.cs:4198`）；
- 客机看到的是机甲**凭空消失**，没有死亡演出。

## 三、为什么不能用通用反射入口

原生 `OnBossDeath`（`:34-40`）只有三件安全的事：

```csharp
base.aiAnimator.PlayUntilCancelled("death");
base.aiAnimator.PlayVfx("death");
GameManager.Instance.StartCoroutine(OnDeathExplosionsCR());
```

但紧随其后的 `OnDeathCR`（`:60-126`）全是权威写：

| 行 | 内容 |
|---|---|
| `:66` | 对每个 `AllPlayers` 调 `SetInputOverride("metal gear death")` |
| `:69` | `Pixelator.Instance.FadeToColor(0.75f, Color.white)` |
| `:71-72` | `GameUIRoot.Instance.HideCoreUI` + `ToggleLowerPanels` |
| `:75` | `introDoer.ModifyCamera(value: false)` |
| `:106` | `room.TransformToDestroyedRoom()` |
| `:107`/`:110` | `WarpToPoint` 传送全部玩家 |
| `:113-115` | `Instantiate(PunchoutMinigamePrefab)` + `punchoutController.Init()` |
| `:120`/`:122` | `ClearInputOverride` + 反向淡出 |

客机不跑这些。所以走**专用重放**，与 Meduzi/鼠王/Convict 同一条路径。

## 四、改动（产品 1 文件）

1. `HasManualDeathShow` 白名单加 `GetComponent("MetalGearRatDeathController")`。
2. `ReplayBossDeathShow` 里加 `MetalGearRatDeathController` 分支 → `ReplayMechDeathShowRoutine`。
3. `PlayRatBurrowClip` 改名 `PlayRetiringBossClip`（第二次使用，原名叫「鼠王」已经不准）。
4. 新增 `ReplayMechDeathShowRoutine`（约 45 行）：

```csharp
started = PlayRetiringBossClip(actor, "death");
yield return null;                       // CurrentClip 要等播放头推一帧
clipLength = actor.aiAnimator.CurrentClipLength;
float holdUntil = Time.unscaledTime + Mathf.Clamp(clipLength, 0f, BossShowDeadlineSeconds);
while (...) yield return null;
RetireBossBody(actor, token, RetiringVisualReason.ClipDone);
```

`PlayVfx("death")` **不在客机重复造**：机甲不在 `EnemyVfxExcluded` 排除表里，
具名 VFX 由既有 0xD1 通道带过来。

## 五、窗口 `rat95-death7-20261106`

```
候选 build/EtgMultiplayerMod.dll（BUILD-OK NOT-DEPLOYED）
-Cases mech-transition -Seconds 200 -Observation Motion
两个真实 EtG.exe
RAT-ANALYSIS verdict=PASS failures=0
A passed=True status=NATIVE_OBSERVED_REVIEW_REQUIRED
```

客机读数：

```
mechReplicaId    = 1
mechDeathClips   = death          mechDeathFrame = 2618
mechPartFirst    = -#214#0>-#168#0
mechPartLast     = death_tailgun#127#0>death_radome#325#0
mechPartChanged  = True
mechMirrorSteps  = 214>168 150>141 212>163 162>148 447>429 468>430
                   459>433 456>452 467>451 448>471 465>435 121>121 ...
```

产品日志：

```
mech client death show: token=-56606 deathStarted=1 clipLen=0.40 shows=1
mech client death show complete: token=-56606 death=1 clipLen=0.40 shows=1
```

**两个部件也各自播到了死亡剪辑**：`death_tailgun` / `death_radome` ——
这对应原生 `DestroyPartCR`（`:64`/`:81`）的 `destroy_tailgun`/`destroy_radome`
在客机镜像件上的表现。

## 六、六次窗口里修掉的四处**我自己的**缺陷

| 窗口 | 表象 | 真因 |
|---|---|---|
| `rat95-death-20261106` | `deathClips=[]` | 读 `bossChildrenRetirements`，但那张表只由 `RetainBossChildrenForDeath` 填，要求 `HasStreamedBossDeath`（Dragun 族专用）；机甲走的是 `DeathFlagsBoss` 路径，不在表里 |
| `rat95-death5` | probe 只在前 40 帧 | 诊断上限按**帧**计，40 条在 24 秒用光，死亡段（46 秒）打不到。改成按剪辑名变化记 |
| `rat95-death4` | exit 2、无读数 | 第 25 秒 `FRAME-SPIKE ms=1226.5`（单帧 72 MB 分配），系统内存压力崩窗，**不是产品** |
| `rat95-death-..death6` | 判据在 14 秒定格 | 客机 case 分支只等 14 秒，而死亡重放发生在 42 秒。改成「读到 death 且已退休就 break，45 秒兜底」 |

产品源码侧只有一处是缺陷（白名单缺项），其余四处都是我写错的量具。

## 七、边界

- 只覆盖同机双进程；Steam/异地四端仍属 #15。
- 客机仍无机甲房接管（`zoomMax=1.0`、不跑 `WarpToPoint`/`TransformToDestroyedRoom`/
  Punchout），`UNCOVERED(product-gap:rat-mech-room-transition)` 照旧。
- 客机死亡演出只到「播完 `death` 剪辑再退休」，原生 `OnDeathCR` 的 2s+3s+0.75s
  相机/UI 编排不在此端伪造。

## 八、#95 整体仍 0/4

| 子项 | 状态 |
|---|---|
| N1 入场（主机） | 成立（`darkSeen`、`ambientIntensity 1→0.1`、`ambientSettled=1`） |
| N1 客机侧 | 不可归因（单房间夹具，`UNOBSERVED(fixture:client-dark-same-room)`） |
| N2 附属对象 | 成立（0xAD 镜像，12 个变化点） |
| N3 转阶段（主机） | 成立（Punchout 六对象、`IntroState`、1.6 缩放） |
| N4 死亡演出 | **本轮成立**（`death` 剪辑 + 两具部件死亡剪辑 + 播完退休） |
| 客机跨房接管 | 仍缺（`product-gap:rat-mech-room-transition`） |

客机侧仍缺跨房接管与 Punchout 通道，所以整票 0/4 不变。
