# #620 Marine Past：首个原生窗口（m1）

窗口：`build/native-620-marine-m1`（已清理，最小证据在 `build/windows-evidence/m1/`）。

## 结果

```
runner PASS | failure ''

A  fourLines {room: True, gather: True, introCardBar: False, kill: True, all: False}
B  fourLines {room: True, gather: True, introCardBar: False, kill: True, all: False}

A  MARINE-VERDICT deathFrames=150 gone=1
   clips=[belch_attack,blank,die,idle,teleport_in,teleport_out,weak_attack,weak_attack_charge]
   portal=1 radiusMin=1.0 actorsMax=4 actorsHidden=1 victoryTalk=1
   freeze=1 credits=1 settlement=1 timeScaleRestored=1
   status NATIVE_OBSERVED_REVIEW_REQUIRED

B  MARINE-VERDICT deathFrames=0 gone=1 clips=[] portal=0 radiusMin=-1.0
   actorsMax=0 actorsHidden=0 victoryTalk=0
   freeze=1 credits=1 settlement=1 timeScaleRestored=1
   status INCOMPLETE(marine-past-native-observation)
```

夹具第一次跑起来并打到了 boss：`boss health zero frame=10915 fightSeconds=49.1`。

## A 端：Marine 的表现全部成立

`deathFrames=150`（含 `die` 剪辑）、`portal=1`、`actorsMax=4`、`actorsHidden=1`、
`victoryTalk=1`、`freeze/credits/settlement` 全 1——这正好覆盖 #620 子范围的
「传送门/雾半径/实验室演员和正常死亡结局」：

| 量 | 读数 | 对应原版位置 |
| --- | --- | --- |
| `portal` / `radiusMin` | `1` / `1.0` | `PastLabMarineController.Engage()` `:74`、`HandlePortal()` `:78-88` |
| `actorsMax` / `actorsHidden` | `4` / `1` | 四具实验室演员 `:7-13`，`HandleBossKilled()` `:270-273` 统一关闭 |
| `victoryTalk` | `1` | `:274` 激活、`:288` `Interact` |
| `deathFrames` / `clips` | `150` / 含 `die` | `BossFinalMarineDeathController:81 → OnBossKilled()` |
| `freeze` / `credits` / `settlement` | `1` / `1` / `1` | `:279-297` |

## `introCardBar=False`：不是缺陷，是 Past 场景的既有行为

两端都是 `intro seen=1 card=0 bar=1`。这与 **pilot 在 w71 的读数完全同型**
（`build/native-619-w71/A`：`intro seen=1 start=5410 end=5523 card=0 bar=1`，
`line3IntroCardBar=1`，靠历史豁免通过）。

根因在原生侧：`PastLabMarineController.Engage()`
（`decompiled/PastLabMarineController.cs:49-64`）在
`GenericIntroDoer.TriggerSequence(...)` 之后紧接着
`StartCoroutine(HandleDialogue("#PRIMERDYNE_MARINE_ENTRY_01"))`，
名片阶段被对白盖掉。所以 prefab 上的 `SkipBossCard=0` 在这条路径上不起作用。

**判据修正（`0093008f`）**：回到「只有 `fs_bullet` 按 prefab 判」，
Marine 与 pilot/robot/convict 一样走 `return BossFixtureIntroSeen` 的豁免。
`fs_bullet` 仍然按 prefab 判，因为 Agunim 的 `card=0` 确实由 `SkipBossCard=1` 造成
（w21 实测，且 `GenericIntroDoer.cs:357-370` 的 `Phase.BossCard` 整块包在
`if (!SkipBossCard)` 里）。

## B 端：客机的场景对象读数全空（m3 已定案）

`clips=[]`、`portal=0`、`actorsMax=0`、`victoryTalk=0`，但
`freeze/credits/settlement` 都是 1——说明客机的**结局链**照常发生，
只是**场景对象**（传送门、实验室演员、胜利对白）没有在客机侧被采到。

**m3 的诊断定案了这件事**（加了一次性 `MARINE-CONTROLLER` 探针）：

```
A  found=1 name=EndingRoom_Soldier(Clone) active=1 portal=1 portalActive=0 actors=4 victoryTalk=1
B  found=1 name=EndingRoom_Soldier(Clone) active=1 portal=1 portalActive=0 actors=4 victoryTalk=1
```

**客机上同一套控制器俱全，字段与主机完全一致。** 那 m1/m2 的 B 端读数为 0
纯粹是采样缺失：`MarineSampleEffects` 里写的是

```csharp
PastLabMarineController controller = role == "A" ? MarineFindController() : null;
```

把客机整段置空了。`8fd4f87e` 改成两端都用 `MarineFindController()`。

这条再次印证了本项目反复出现的一类错误：**把「客机没采」当成「客机没有」**。
判据读数为 0 时必须先分清是对象不存在、还是采样路径没走到。

## m2 结果

名片判据修正（`0093008f`）之后：

```
runner PASS | failure ''
A  fourLines {room: True, gather: True, introCardBar: True, kill: True, all: True}
   status NATIVE_OBSERVED_REVIEW_REQUIRED
B  fourLines {room: True, gather: True, introCardBar: True, kill: True, all: True}
   status INCOMPLETE(marine-past-native-observation)
```

## 边界

以上是原生窗口读数，不含像素级验收。
Marine 第 3 项不勾——B 端场景对象采样修复（`8fd4f87e`）待 m4 验证。
