> **本文结论已被证伪。** 见 `past-background-not-nebula-correction-20261108.md`：
> `BecomeActive()` 在全代码库只有两个调用点（`BulletVeilController` 与
> `InfinilichIntroDoer`），`PilotPastController` / `BossFinalRogueDeathController`
> 里一处都没有。**Pilot Past 根本不碰 `EndTimesNebulaController`**，
> 主机看到的深紫星空是 `fs_pilot` 场景自带的美术，不是运行时星云。

# 客机 Past 背景差异的成因：星云背景系统不在 PastScene 通道内

## 现象

w27 双端 combat 截图：

| | 主机 A | 客机 B |
|---|---|---|
| 背景 | 深紫星空 + 星云 | 浅白雾状 |

巨舰、弹幕、飞船、血条、UI 两端都在。**只有背景不同。**

## 星云背景不是普通几何

`decompiled/EndTimesNebulaController.cs`：

```csharp
public Camera NebulaCamera;          // 专用相机
public SlicedVolume NebulaClouds;    // 体积云（切片渲染）
public Transform BGQuad;
private RenderTexture m_partiallyActiveRenderTarget;

public void BecomePartiallyActive()
{
    m_partiallyActiveRenderTarget = RenderTexture.GetTemporary(...);
    NebulaCamera.enabled = true;
    NebulaCamera.targetTexture = m_partiallyActiveRenderTarget;
    m_portalMaterial = BraveResources.Load("Shaders/DarkPortalMaterial", ".mat") as Material;
    Shader.SetGlobalTexture("_EndTimesVortex", m_partiallyActiveRenderTarget);
    ...
}
```

它是**一台独立相机渲染到 RenderTexture，再把这张纹理通过全局 shader 变量喂给天空盒/传送门材质**。
`SlicedVolume` 是体积云切片，每帧重新生成。

## PastScene 通道承载不了它

`PastSceneWire` 的帧类型是 `View / Player / Mesh / Particles / End / Dialogue /
Clockhair / Label / Credits / Camera / Tunnel / World / PitTiles / Warp / FloorBreak`。

- `Mesh` / `Particles` —— 发的是 renderer 的顶点/材质快照。
- `World` —— 只发一个 bool（`:230` 的 `PastSceneWorldPostfix`），
  客机收到后调 `nebula.BecomeActive()` / `BecomeInactive()`（`:846-853`）。

**`World` 帧只传「激活/不激活」，不传那台相机的 RenderTexture、不传体积云的切片状态。**
客机调 `BecomeActive()` 时，用的是**客机自己场景里的** `EndTimesNebulaController`
（`FindObjectOfType`），而客机场景里的这个控制器可能是：
- 根本不存在（返回 null，静默跳过），或
- 存在但没被正确初始化

## 这解释了长白雾

客机的浅白雾背景不是「错误的星空」，而是**根本没有星云时 Pixelator 的默认背景色/雾效**。

## 与已修两个缺陷的关系

**无关。** 那两个是 NRE（view 销毁后复用、shader 取不到），修好之后画面主体出来了；
星云背景是**另一条从没被实现过的通路**。

## 要修需要什么

1. 先确认客机在 Past 场景里有没有 `EndTimesNebulaController`
   （`FindObjectOfType` 返回 null 吗？当前代码对 null 静默跳过，没有读数）。
2. 如果有，它是否被 `BecomeActive()` 过、`NebulaCamera` 是否 enable。
3. 星云的视觉内容（RenderTexture）几乎不可能逐帧同步——更现实的做法是
   让客机本地生成自己的星云（同一套 SlicedVolume 参数），而不是传输纹理。

**这三步都需要新的读数，本轮不做。**

## 弹幕颜色差异

同理未查。客机弹幕是红色、主机是白/橙。可能是一方没应用材质的 `_Color`，
也可能是两条不同的弹幕通道。**没有读数，不做结论。**
