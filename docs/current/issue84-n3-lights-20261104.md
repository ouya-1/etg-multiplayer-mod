# #84 N3「灯光/屏幕」：一次被驳回的「不适用」判定（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N3 行「灯光/屏幕适用性与精确绑定待核」。

**状态：撤回。这一格仍然未确定。** 下面是完整经过，留着是为了别重犯。

## 我做了什么

在 `BossPresentationGorgunSampleCrawl` 里每帧数本具 boss 身上的
`AdditionalBraveLight`（本作真正的灯组件，不是 `UnityEngine.Light`——
这一点是对的，对照 `decompiled/BulletKingDeathController.cs:64-73`），
得到 `lightFrames=469 / maxLights=0`，据此把整格勾成「不适用」。

## 为什么这个结论不成立

独立核验（Opus）驳回，理由成立：

**`MeduziWaterHelper.Start()` 会把自己从 actor 下面移走。**

```csharp
:16  private void Start()
:17  {
:18      AIActor component = base.transform.parent.GetComponent<AIActor>();
:19      m_room = component.ParentRoom;
:20      base.transform.parent = m_room.hierarchyParent;   // ← 挂到房间层级
:21      ...
:22      ToggleToState(m_cachedReflectionsEnabled);
:23  }
```

也就是说：**一旦它跑过，它就不在 actor 层级里**。
而它恰恰就是这间房的水上外观开关：

```csharp
:43  Material sharedMaterial = m_quadInstance.GetComponent<MeshRenderer>().sharedMaterial;
:46      m_quadInstance.gameObject.SetLayerRecursively(LayerMask.NameToLayer("FG_Reflection"));
:47      sharedMaterial.shader = ShaderCache.Acquire("Brave/ReflectionOnly");
:48      floorWaterMaterial.SetColor("_LightCausticColor", new Color(0.5f, 0.5f, 0.5f));
:52      m_quadInstance.gameObject.SetLayerRecursively(LayerMask.NameToLayer("BG_Critical"));
:53      sharedMaterial.shader = ShaderCache.Acquire("Particles/Additive");
:54      floorWaterMaterial.SetColor("_LightCausticColor", new Color(1f, 1f, 1f));
```

所以「actor 上 0 盏 `AdditionalBraveLight`」是**场景结构决定的空读数**，
不是「这具 boss 转阶段没有灯」。

更糟的是：本夹具用的是 **ENTRANCE 房**，而原生 `Start()` 要求
`AIActor.ParentRoom.hierarchyParent`。那条路在这里本来就不起
（既有 UNCOVERED 条目已登记）。用一个结构上不会发生的通道去判「不适用」，
等于用缺席证明缺席。

## 撤回后的状态

- 票面 N3「灯光/屏幕」格撤销勾选（18/34 → 17/34），正文改写为「读数成立、判据不成立」。
- 夹具里那条 `lightFrames / maxLights` 读数**保留**（它是真的，只是不足以支撑结论），
  仍作为读数发布。
- 静态依据仍只有「12 个 Meduzi 行为文件对 Light/Shake/Fade/PostProcess 零命中」，
  按票面规矩静态不算验收。

## 顺带核清的一件事

`_MeduziReflectionsEnabled` 这个 shader 全局量，全仓只有两处写成 `0`
（`decompiled/GameManager.cs:2643`、`decompiled/PlayerController.cs:8703`），
**没有任何一处写 1**。所以它不是本格要验的「屏幕效果」，也不该拿它当
「已同步」或「未同步」的依据。

## 要真正关掉这一格还需要什么

同一窗口里同时采样房间级的：
`floorWaterMaterial._LightCausticColor`、倒影 quad 的存在与层/shader、
以及 room 上的 `Pixelator` 后处理状态。
这些都需要**真 boss 房**夹具（ENTRANCE 房没有 `hierarchyParent`），
不是在本夹具上加几行能补的。
