# #84 N1「专属灯光/震屏」：Meduzi 一件都没有（2026-11-05）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N1 行「专属灯光/震屏：适用性与绑定待核，不冒充通用灯光」。

这一格问两件事：入场阶段 Meduzi 有没有**专属**灯光/震屏，如果有，绑在什么上。
答案是**没有**，而且不是「没测到」，是「两条产生路径分别为空」，下面分四节说清。

## 一、灯光：`AdditionalBraveLight` 的两条产生路径，一条读数 0、一条不含 Meduzi

本作 Boss 的灯就是 `AdditionalBraveLight`（不是 `UnityEngine.Light`）。
它的注册点在 `decompiled/AdditionalBraveLight.cs:81`
（`Pixelator.Instance.AdditionalBraveLights.Add(this)`，在 `Initialize()` 里，
由 `Start()` 协程 `yield return null` 之后调用，`:57-61`）；
`:82-89` 才是 `FadeOnActorDeath → SpecifyActor.healthHaver.OnPreDeath` 的死亡淡出接线。
一个实例要出现，只有两条路：

1. **prefab 上就带着**。实测：主机侧 spawn 出来的 actor 上
   `GetComponentsInChildren<AdditionalBraveLight>(true)` 读数为 **0**
   （窗口 `native84cap3-20261104-083000` A 段 `actorLightCount=0`；
   另两窗 `native84camui3`、`native84bar2` 同为 0）。
   这是对 spawn 后的实例读的，能覆盖 prefab 自带的组件。
   （读点与 `Start()` 的先后不保证，所以「运行时加上的」不靠这条覆盖——
   那由下面第 2 条单独证。）

2. **运行时 `AddComponent`**。全工程只有三处：
   `decompiled/BulletKingDeathController.cs:69`（子弹王死亡灯）、
   `decompiled/DraGunController.cs:221`（枪龙聚光灯）、
   `decompiled/BulletPastRoomController.cs:384`（子弹过去房）。
   没有一处属于 Meduzi，也没有一处会被入场序列调到。

所以「入场期间会出现一盏 Meduzi 专属灯」没有任何生成路径。这不是靠「入场那几秒没采」
推的，是「两条路的读数分别为 0 与不存在」。

## 一之二、房间层级上的灯（同一件事的另一面）

真 2 层 `MeduziRoom01` 里，扫描根取 `waterHelper.transform.parent`，
每 30 帧一次 `GetComponentsInChildren<AdditionalBraveLight>(true)`：

```
native84warm1-20261105-060000   A roomLightFrames=117 roomMaxLights=0   B 113 / 0
native84env5-20261105-130000    A 119 / 0                                B 127 / 0
native84exit4-20261105-101000   A 114 / 0                                B 108 / 0
native84light-20261104-220000   A 106 / 0                                B 103 / 0
```

**两端的覆盖范围不一样，得说清**：helper 是按
`hierarchyParent.GetComponentsInChildren<MeduziWaterHelper>(true)`（深扫）找到的。

- A 端 `waterHelperReparented=True`，helper 直接挂在 `room.hierarchyParent` 下，
  所以扫描根**就是整棵房间层级**，这一端的「零」覆盖整个房间。
- B 端 `waterHelperReparented=False`，helper 挂在更深一层，扫描根只是它的子树，
  覆盖不到房间层级的其余分支。**B 的零只能证明 helper 子树内没有灯**，
  不能推广成「整个房间没有灯」。

所以这条的「整间房无灯」结论**只有 A 端支撑**。B 端那几个 0 是更窄范围内的读数，
列为参考，不并入结论。同一批窗口里 A 的 actor 层级也逐帧数过
（`lightFrames` 3163–3505，`maxLights=0`）。

## 二、震屏：三条可能来源都读成空

震屏只有 `MainCameraController.DoScreenShake/DoGunScreenShake` 一个出口
（`decompiled/CameraController.cs:740/:760`）。能由 Meduzi 自己触发的只有三条：

| 来源 | 位置 | 实测 |
|---|---|---|
| 动画/VFX 名字派发 | `decompiled/AIAnimator.cs:957-965`，**在 `PlayVfx`（`:923`）体内**：名字命中 `OtherScreenShake` 才震 | 本具 `actorOtherScreenShake=0`（该列表为空）；两个 intro doer 的 `PlayVfx` 也是 0 次 |
| 受伤震屏 | `decompiled/HealthHaver.cs:796-798` 读 `shakesCameraOnDamage` | `actorShakesCameraOnDamage=False`，且 `actorShakesCameraKnown=True` |
| 入场 doer 自己硬写 | 见下 | `GenericIntroDoer.cs` / `MeduziIntroDoer.cs` 对 `DoScreenShake` 与 `PlayVfx` 均 0 |

`known=True` 这一位很关键：它说明 `healthHaver` 真的读到了，
所以 `False` 是「读到假」而不是「没读到」——两者在收据里长得一样，必须分开。

`actorOtherScreenShake` 这个读数要说准：夹具的取值是

```csharp
aiAnimator != null && aiAnimator.OtherScreenShake != null ? OtherScreenShake.Count : 0
```

也就是说 `0` 同时代表「**列表为空**」和「**列表为 null**」两种情况。
本格结论不受影响，因为这两种情况对「有没有可命中的震屏名」是等价的——
`PlayVfx` 里是 `for (j < OtherScreenShake.Count)` 逐个比名字，null 或空都进不了循环体。
（`aiAnimator` 本身非 null 有独立证据：`MeduziUnderwaterBehavior.ContinuousUpdate`
反复调 `m_aiAnimator.IsPlaying(disappearAnim)` 来推进状态机，而本窗
`Disappear→Gone→Reappear→None` 四态都跑到了；若 `m_aiAnimator` 为 null 那里会抛。）
写在这里是因为「0」在这类读数里天生有歧义，不该让下一个读的人再猜一次。

**这一格的活体读数只有主机侧。** 生产这三项的代码整段在
`if (role == "A")` 的 spawn 分支里（`tests/RealPlayBossPresentationGorgun.cs:1868` 起，
读数在 `:1952-1966`），客机根本不执行，所以收据里 B 端的
`actorLightCount=0` / `actorOtherScreenShake=0` / `actorShakesCameraOnDamage=False` /
`known=False` 是**未赋值的字段默认值，不是读数**，一条都不能当证据用。
（我上一版把这四个 0 当成「同一条 prefab 事实的第二份读数」，那是错的：
客机压根没读。已改。这一格的自证只能来自 A 端与静态两面。）

入场序列的代码面：`MeduziIntroDoer : SpecificIntroDoer`，自己只写了
`DoIntro()`（阴影 alpha 4 秒斜坡），基底 `GenericIntroDoer`（1056 行）驱动全流程。
两个文件对 `DoScreenShake` / `OtherScreenShake` / `shakesCameraOnDamage` **全 0 命中**。

## 三、有对照组，所以「零命中」不是检索失灵

同样的检索在别的 Boss 上是有命中的：

```
decompiled/BossStatuesIntroDoer.cs:218   DoScreenShake(floatScreenShake, null)
decompiled/BossStatuesIntroDoer.cs:257   DoScreenShake(slamScreenShake, null)
decompiled/BossFinalGuideIntroDoer.cs:91 DoScreenShake(1f, 8f, 0.25f, 0.125f, null)
decompiled/GatlingGullIntroDoer.cs:510   DoScreenShake(landingShakeSettings, null)
decompiled/GatlingGullIntroDoer.cs:535   DoScreenShake(featherShakeSettings, null)
```

也就是说：**别的 Boss 的 intro doer 会硬写震屏，Meduzi 的不写**。
这条对照存在的意义就是把「没有」和「没找到」分开。

12 个 `decompiled/Meduzi*.cs` 逐文件的 `AdditionalBraveLight` / `DoScreenShake` /
`OtherScreenShake` / `shakesCameraOnDamage` / `cameraShakeOnDamage` 计数全部为 0。

## 四、独立核验

这一格交给一个独立核验代理（`wf-verifier`，只读、无 shell）按「尽力反驳」跑了一遍，
结论 **confirmed**，三条腿逐条成立：

- 它自己重跑了 `AddComponent<AdditionalBraveLight>` 的全树检索，确认**恰好三处**、
  无第四处；28 处 `AdditionalBraveLight` 引用分布在 10 个文件，**没有一个 `Meduzi*.cs`**。
- 它指出 `AIAnimator.cs:957-965` 那段在 **`PlayVfx`（`:923`）体内**——比「遍历 OtherScreenShake」
  更强的一条：不光列表为空，两个 intro doer 连 `PlayVfx` 都不调（0 次）。
  这两条已并入正文。
- 它独立发现了我写法里的一处错：`actorShakesCameraKnown` 在客机收据里是 `false`，
  所以客机的 `false` 是默认值不是读数——与我自己复查到的缺陷同源，两处都已在正文改正。

它同时声明：只做了静态阅读，未执行任何东西，所以这**不是**一次测试通过。

## 结论

N1「专属灯光/震屏」对 Meduzi 判**不适用**：这具 boss 上没有专属灯光组件、
没有专属震屏来源、入场 doer 里也没有硬写的震屏。既然没有，就没有「绑定到哪」要核。

## 边界

- 判的是「Meduzi 自己没有专属灯光/震屏」。**不**判房间/门/电梯/弹丸那些**通用**来源——
  票面这一格的原话就是「不冒充通用灯光」，那些走 `R` 通道与各自专项。
- 灯光那条的活体采样落在**战斗与水下段**（`SampleCrawl` 的调用点），不是入场那几秒。
  入场期没有逐帧灯读数；结论靠的是**构造性**事实（两条产生路径一为 0、一不存在），
  不是靠「入场期测过」。这一点写在这里，免得下次被当成「入场已逐帧测过」。
- 震屏的三条来源里，两条是 prefab 事实（读一次即定），一条是静态代码面。
  没有逐帧读 `ScreenShakeVector`——因为列表为空时它恒为零，读了也不增加信息。
- 核验代理提出一条它没追的支线：两个 intro doer **调用的辅助方法**里是否间接触发震屏。
  我按同一问题查了一遍：
  - `MeduziIntroDoer` 的整个调用面只有 `DoIntro` / `EndIntro` / `StartCoroutine` /
    `StartIntro` / `Mathf.InverseLerp` / `Color.WithAlpha` / `GetComponent`，
    没有任何灯光或震屏 API；
  - `GenericIntroDoer`（1056 行）对 `PlayVfx` / `DoScreenShake` / `OtherScreenShake` /
    `AdditionalBraveLight` / `Pixelator` / `RegisterAdditionalRenderPass` **六个词全 0 命中**。

  还有一条更根本的兜底（**我第一版这里写错了，已改**）：我最初写「动画帧事件经
  `AIActor.HandleAnimationEvent` 调到 `aiAnimator.PlayVfx`」——**这是错的**：
  `HandleAnimationEvent`（`decompiled/AIActor.cs:2155-2197`）只处理 `animationAudioEvents`
  的 `PostEvent`、`eventOutline` 和 `finishedSpawning`，**根本不调 `PlayVfx`**。
  实际修正是：`PlayVfx` 的调用者是具体行为/控制器脚本
  （`AdvancedDraGunDeathController`、`DraGunController`、`DisplacedImageController` 等），
  而 **12 个 `Meduzi*.cs` 对 `PlayVfx` 零命中**，两个 intro doer 也零命中——
  也就是说这一具没有调用点。

  再退一步：**即便**有调用点，`PlayVfx` 里那段震屏派发也要求名字命中
  `OtherScreenShake` 列表里的某一项（`decompiled/AIAnimator.cs:957-963`
  逐个比 `namedScreenShake.name == name`），而这具 prefab 的该列表实测为空
  （`actorOtherScreenShake=0`），所以没有可命中的项。这条支线在本具上是闭合的。
- 夹具改动，产品源码一行未动。
