# 更正：Pilot Past 的星空背景**不是** EndTimesNebulaController

> 本文推翻 `past-background-nebula-not-in-channel-20261108.md` 的结论。
> 那份文档的推断建立在「主机看到的深紫星空 = `EndTimesNebulaController`」这个未验证前提上。

## 证伪

全 `decompiled/*.cs` 里 `BecomeActive()` 的调用点只有两处：

```
decompiled/BulletVeilController.cs:146      endTimesNebulaController.BecomeActive();
decompiled/InfinilichIntroDoer.cs:109       m_endTimesNebulaController.BecomeActive();
```

而：

```
grep "BecomeActive|EndTimesNebula|ModifyWorld" decompiled/PilotPastController.cs
grep "BecomeActive|EndTimesNebula|ModifyWorld" decompiled/BossFinalRogueDeathController.cs
→ 两个文件都没有任何命中
```

**Pilot Past 的原生流程完全不碰 `EndTimesNebulaController`。**

产品的 `PastSceneWorldPostfix` 也只挂在 `InfinilichIntroDoer.ModifyWorld` 上
（`src/EtgMultiplayerPastScene.cs:147-148`），那是 Lich 的入口，与 Pilot 无关。

## 资产层面的旁证

`tools/inspect_past_nebula_assets.py` 扫 `EtG_Data` 下的 36 个资源文件，只找到：

```json
{ "kind": "EndTimesNebulaController", "asset": "brave_resources_001",
  "gameObject": "EndTimes", "active": true }
{ "kind": "NebulaRegisterer", "asset": "base_forge",
  "gameObject": "VFX_BlacksmithFloorHole", "active": true }
```

它是全局资源 prefab，不是 `fs_pilot` 场景自带的；而 Pilot Past 里没有任何代码
会去激活它。

## 那主机的星空是什么

**是 `fs_pilot` 场景自带的美术**（背景层 sprite / 四边形 / 场景内的相机设置），
不是运行时生成的星云系统。

## 这意味着什么

客机缺背景的原因**不再是**「星云系统不在通道内」，而是下面几种之一，**都还没有读数**：

1. 客机场景里那块背景对象存在但被 `TryRetainPastSceneTerminal` 或
   `localPastSceneSources` 的 `renderer.enabled = false`（`EtgMultiplayerPastScene.cs:561`）
   关掉了；
2. 客机场景里那块背景对象根本不在（场景资源差异 / 加载路径不同）；
3. Pixelator 的 `AdditionalBGCamera` / 背景渲染层在客机侧被设成了别的值。

**注意第 1 条有一个具体的可疑点**：`TickPastScene` 里每帧执行

```csharp
foreach (Renderer source in localPastSceneSources.Values) if (source != null) source.enabled = false;
```

如果背景对象被登记进了 `localPastSceneSources`，它就会被持续隐藏。
但那是「主机也发这个对象」的登记表，需要读数确认背景对象在不在里面。

## 教训

上一轮我在没有确认「主机那块星空是谁画的」的情况下，就从
`EndTimesNebulaController` 的渲染方式推断出「通道承载不了」，并把它写进了证据文档。
**这和之前几次「先推断后验证」是同一个错误。**

这次靠 `grep BecomeActive` 的两个调用点直接证伪，代价很小——但前提是我在这次
真的去查了调用点。
