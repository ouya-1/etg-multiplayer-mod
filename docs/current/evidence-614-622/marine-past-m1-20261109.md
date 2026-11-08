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

## B 端：客机的场景对象读数全空（待查）

`clips=[]`、`portal=0`、`actorsMax=0`、`victoryTalk=0`，但
`freeze/credits/settlement` 都是 1——说明客机的**结局链**照常发生，
只是**场景对象**（传送门、实验室演员、胜利对白）没有在客机侧被采到。

两个可能：

1. 这些对象在客机侧确实不存在（由 `PastSceneWire` 的 Mesh 通道以复制品形式呈现，
   而不是同一批 `PastLabMarineController` 字段），夹具读错了对象。
2. 客机的 `PastLabMarineController` 存在但字段为空。

`MarineFindController()` 用的是 `FindObjectsOfType<PastLabMarineController>()`，
在客机上找不到时返回 null，整个 `controller != null` 分支被跳过。

**下一窗口要查**：客机上 `FindObjectsOfType<PastLabMarineController>()` 到底返回什么。

## 边界

以上是原生窗口读数，不含像素级验收。
Marine 第 3 项不勾——B 端场景对象读数缺失，且 m2 待跑。
