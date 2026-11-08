# 客机 Past 背景缺失的确切根因：`Quad` 被客机关掉，而远端复制品没建出来

## 完整证据链（w30，`PAST-QUAD-DIAG`）

```
主机  PAST-QUAD-DIAG host=1 tracked=19          ← Quad 在主机发布名单里
客机  PAST-QUAD-DIAG local=1 disabled=1 tracked=17  ← 客机登记了 Quad 并把它关掉
主机  PAST-SCENE sources=21
客机  PAST-SCENE views=20                        ← 差 1，Quad 的复制品没建出来
```

**客机既看不到本地 Quad（被关），也没有远端复制品（差 1），背景为空。**
画面上剩下的浅白色是 Pixelator 的默认底色。

## `Quad` 是什么

bundle 直读 `finalscenario_pilot`（`tools/inspect_finalscenario_renderers.py`）：

```
Quad   layer=19  MeshRenderer  material=`starnest_test`
       shader=`Starnest_Replacement_Cheap`   localPos z=100
BG     layer=0   只有 Transform（容器）
Planet ×4         tk2dSprite
Asteroid System   ParticleSystem + AsteroidMaterial
```

`Quad` 就是星空背景板。

## 原生里它怎么动

`decompiled/PilotPastController.cs:20`：

```csharp
public Renderer Quad;
```

`:162-175`：

```csharp
public void Update()
{
    Material material = Quad.material;
    ...
    m_backgroundOffset += BackgroundScrollSpeed * BraveTime.DeltaTime;
    material.SetFloat(m_scrollPositionXId, m_backgroundOffset.x);
    material.SetFloat(m_scrollPositionYId, m_backgroundOffset.y);
}
```

**背景是靠 `PilotPastController.Update()` 每帧改材质的 `_PositionX`/`_PositionY` 来滚动的。**
`Update()` 不检查 renderer 是否 enabled——客机关掉 renderer 后它照样在算，只是不画。

## 为什么本地的才是对的

星空的滚动量 `m_backgroundOffset` 是**每端自己的时间积分**，
主机发过来的 `_PositionX` 是主机那一刻的值。客机若显示远端复制品，
反而会拿到一个与自己时间轴无关的偏移量。

**背景该由客机自己画。** 这和 boss 身体、弹幕那些「主机权威」的对象不同——
它是纯装饰、无交互、无状态同步需求。

## 为什么会被关掉

`EtgMultiplayerPastScene.cs:568`：

```csharp
foreach (Renderer source in localPastSceneSources.Values) if (source != null) source.enabled = false;
```

这条循环的设计意图是「本地原件让位给远端复制品」，对 boss 身体、beams 这些是对的做法。
但 `CollectPastSceneController` 的 `PilotPastController` 字段名单里**包含 `"Quad"`**（`:278`），
于是背景也被一起登记、一起关掉了。

## 修复方向

把 `Quad` 从客机的「本地关闭」名单里排除。它仍然可以继续被登记
（远端复制品照建不误，只是客机不需要它），但**本地那份必须保持可见**。

最小改法：`:568` 的循环里跳过 `Quad` 对应的那条。
但要先确认 `localPastSceneSources` 的 key 格式（`identity + "/" + BossChildPath(...)`），
才能稳准地识别。

**这个改动还没做**——需要先看清 key 的实际形状，且改完要跑窗口验像素。
