# #620 Marine Past 原生窗口：m1–m4 与判据修正

窗口：`build/native-620-marine-m1` … `m4`（已清理运行副本，最小证据留在各窗 `realplay.log`）。

## A 端（主机）：Marine 的表现全部成立

m4 的 `MARINE-VERDICT`：

```
deathFrames=126 gone=1
clips=[belch_attack,blank,die,idle,teleport_in,teleport_out,weak_attack,weak_attack_charge]
portal=1 radiusMin=1.0 actorsMax=4 actorsHidden=1 victoryTalk=1
freeze=1 credits=1 settlement=1 timeScaleRestored=1
status=NATIVE_OBSERVED_REVIEW_REQUIRED
```

`die` 剪辑、传送门、四具实验室演员（`actorsMax=4` / `actorsHidden=1`）、胜利对白、
冻结帧、时间管 credits、结算——#620 子范围要的主机侧现象全部在原生里出现。

## `introCardBar=False`（m1）：不是缺陷，判据已修正

两端都是 `intro seen=1 card=0 bar=1`，与 pilot 在 w71 的读数同型。
根因在原生侧：`PastLabMarineController.Engage()`
（`decompiled/PastLabMarineController.cs:49-64`）在
`GenericIntroDoer.TriggerSequence(...)` 之后紧接着
`StartCoroutine(HandleDialogue("#PRIMERDYNE_MARINE_ENTRY_01"))`，
名片阶段被对白盖掉；prefab 上的 `SkipBossCard=0` 在这条路径上不起作用。

`0093008f` 把 Marine 移出「按 prefab 判名片」的名单（只留 `fs_bullet`，
那里 Agunim 的 `card=0` 确实由 `SkipBossCard=1` 造成）。m2 起双端 `fourLines` 全过。

## B 端（客机）：m1/m2 的 0 是**采样缺失**，m4 仍为 0 是**判据读错对象**

m1/m2 客机 `portal=0 actorsMax=0 victoryTalk=0`。m3 加了一次性
`MARINE-CONTROLLER` 探针，两端输出逐字相同：

```
A  found=1 name=EndingRoom_Soldier(Clone) active=1 portal=1 portalActive=0 actors=4 victoryTalk=1
B  found=1 name=EndingRoom_Soldier(Clone) active=1 portal=1 portalActive=0 actors=4 victoryTalk=1
```

`8fd4f87e` 把客机分支的 `role == "A" ? MarineFindController() : null` 去掉，
m4 客机 `actorsMax` 从 0 变成 4。但 `portal` / `victoryTalk` / `actorsHidden`
仍是 0：

```
B  MARINE-VERDICT deathFrames=0 gone=1 clips=[] portal=0 actorsMax=4 actorsHidden=0 victoryTalk=0
   freeze=1 credits=1 settlement=1 timeScaleRestored=1
   status=INCOMPLETE(marine-past-native-observation)
```

**这不是产品缺表现，是产品结构决定的客机分工。** 三条静态证据：

1. `RegisterPastSceneController`（`src/EtgMultiplayerPastScene.cs:276-284`）
   在客机上对控制器 `StopAllCoroutines()`，并把每个 `TalkDoerLite`
   `StopAllCoroutines(); enabled = false;`。
2. `PastSceneClientDirectorPrefix`（`:222-226`）只在 `pastSceneApplyingControl`
   为真时放行 `Update`/`OnBossKilled`；而 `pastSceneApplyingControl` 只在
   `ApplyPastSceneFrame` 的 `Warp`/`FloorBreak`/`Outcome`/`Rigidbody`/`Door`
   分支前后置真（`:1026` 起），**没有任何帧调用 `OnBossKilled`**。
3. `PastSceneFogUpdatePrefix`（`:228-232`）在客机挡掉 `DimensionFogController.Update()`，
   雾字段由 `ApplyPastSceneFrame` 的 `Fog` 分支按主机帧写入（`:1014-1025`）。

所以客机的本地 `TerrorPortal` / 四具演员 / `VictoryTalkDoer` 永远不会被激活，
`DimensionFogController` 也不自己推进。客机看到的一切由 PAST-SCENE 通道呈现——
这与 #619 Pilot 的结论相同（「客机的表现走 PAST-SCENE 通道，读 replica 只会恒得空」）。

## 判据修正：两端读各自真正的承载物

`0912899f`：

| 量 | 主机 | 客机 |
| --- | --- | --- |
| `portal` | `TerrorPortal.activeInHierarchy` | `pastSceneViews` 里 `/TerrorPortal/` 且 renderer 开着 |
| `actorsMax` / `actorsHidden` | 四具演员的 `activeInHierarchy` 计数 | 通道里四具具名演员的 renderer 可见性，按**演员**计（每具带一张阴影 sprite，数 renderer 会得 8） |
| `victoryTalk` | `VictoryTalkDoer.activeInHierarchy` | `pastSceneShownTexts` 里 boss 倒下后**首次出现**的文本 |
| `fogRadius` | `DimensionFogController.radius` | 同一字段（由 `Fog` 帧驱动） |

### 顺带删掉一个零证据量读数

`TerrorPortal.transform.localScale.x` 在 m1–m4 四窗恒为 `1.0`。
`HandlePortal()`（`decompiled/PastLabMarineController.cs:78-88`）只改材质
`_LocalTime` 并累加 `ela2`，**不动缩放**。原来那个「`radiusMin`」不携带任何信息，
已从心跳与 verdict 里删掉，改读真正的 `DimensionFogController.radius`。

### 为什么胜利对白要按「死亡之后首次出现」判（客机）

`PastLabMarineController.Engage()`（`:63`）的入场对白
`#PRIMERDYNE_MARINE_ENTRY_01` 也走同一条 `Dialogue` 通道（`PastSceneTextPrefix`），
所以「`pastSceneShownTexts` 非空」从入场起就恒真。只认 boss 倒下之后首次出现的文本，
才对应 `HandleBossKilled()`（`:288`）的胜利对白。

## 边界

- 以上是原生窗口读数，不含像素级验收。
- 夹具血量上限 100 是测试输入，不代表正常难度验收；死亡来自普通枪的弹丸碰撞。
- m4 客机 `deathFrames=0 clips=[]` 同样是分工造成的：客机副本由产品
  `TryRetainPastSceneTerminal` 整个停用（renderer 全关、刚体全停、`SetActive(false)`），
  改由通道推位置/可见性。客机侧的死亡判据是 `gone=1`（`BossFixtureRoomClearedState`）
  加通道 view，不是本地剪辑名。
- m5 待跑：验证新口径下双端能否同时给出 `NATIVE_OBSERVED_REVIEW_REQUIRED`。
