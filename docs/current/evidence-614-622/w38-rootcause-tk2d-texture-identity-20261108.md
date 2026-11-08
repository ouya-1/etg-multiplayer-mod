# 读源码后的结论：客机 beam 贴图错，根因是纹理身份用错了字段

## 用户的三次质疑都是对的

> 「你确定是这个材质？」
> 「明明有反编译源码，为什么你一定要通过测试去看？」

我一直在跑窗口、看截图、猜现象，而反编译源码就在手边。这是我的流程错误。

## 源码事实链

### 1. beam 的可见本体是 `tk2dTiledSprite`

`decompiled/BasicBeamController.cs:552`：

```csharp
m_beamSprite = base.gameObject.GetComponent<tk2dTiledSprite>();
m_beamSprite.renderer.sortingLayerName = "Player";
```

它的网格由 `SetTiledSpriteGeom` 按 `dimensions` 逐瓦片生成
（`:2305` 起），UV 取自 `tk2dSpriteDefinition2.uvs[...]`（`:2459-2460`）。

**UV 是图集内的归一化坐标。换一张图集，同样的 UV 就采到完全不同的内容。**

### 2. tk2d 的纹理是运行时 `LoadImage` 出来的，**没有名字**

`decompiled/tk2dSpriteCollectionData.cs:422-437`：

```csharp
textureInsts = new Texture2D[pngTextures.Length];
for (int j = 0; j < pngTextures.Length; j++)
{
    Texture2D texture2D = new Texture2D(4, 4, TextureFormat.ARGB32, textureMipMaps);
    texture2D.LoadImage(pngTextures[j].bytes);
    textureInsts[j] = texture2D;
    ...
}
for (int k = 0; k < materials.Length; k++)
{
    materialInsts[k] = UnityEngine.Object.Instantiate(materials[k]);
    if (flag) materialInsts[k].mainTexture = textureInsts[num];
}
```

**整个 `tk2dSpriteCollectionData.cs` 里没有一处 `textureInsts[...].name = ...`。**
这些纹理的名字是 Unity 默认值（空串或 `Texture2D`），**不是资源名。**

### 3. 产品却把这个名字当作纹理身份传给客机

`src/EtgMultiplayerPastSceneVisual.cs:36-43`：

```csharp
return new PastSceneWire.MaterialState {
    Shader = material.shader != null ? material.shader.name : "",
    Texture = material.mainTexture != null ? material.mainTexture.name : "",   // ← 这里是空串
    Keywords = material.shaderKeywords, Properties = properties.ToArray() };
```

客机 `ResolvePastSceneTexture(name)`（`src/EtgMultiplayerPastScene.cs:1046-1055`）
拿这个名字在全局 `Resources.FindObjectsOfTypeAll<Texture>()` 里找同名纹理。

**对 tk2d 材质来说：**
- 主机传过来的 `Texture` 是空串 → 客机 `state.Texture != ""` 为假 → **完全不动主纹理**
- 客机新建的 `Material(shader)` 主纹理是 **null**
- UV 照旧，采样 null 纹理 → 每个瓦片显示成无贴图的方块

**这就是客机光束画成一片方块、而主机是连续白光的完整原因。**

## 为什么 `_EmissivePower` 只是改变了颜色

发光强度影响的是亮度，不改变 UV 采样。修好它之后方块变得又亮又黄，
但**仍然是方块**。我上一轮只看颜色就说「修复成功」，是错的。

## 修复方向

纹理不能按名字传。可以按 **`tk2dSpriteCollectionData` 的身份**传：

- `spriteCollectionGUID`（`tk2dSpriteCollectionData.cs:71`）
- `spriteCollectionName`（`:73`）

客机按 GUID 找到同一个 collection 的 `materialInsts[spriteId]`，
直接把它作为材质模板用（或至少取出它的 `mainTexture`）。

但 `PastSceneVisual` 目前是**纯 mesh 重建**，不走 tk2d 的任何运行时。
要拿到 collection，需要主机在 `ReadMaterial` 时把
「这个 renderer 属于哪个 tk2d collection + 哪个 spriteId」一起发过去。

**这是产品结构改动，不是补一两个属性。** 需要先确认客机侧能否按 GUID
找到已加载的 `tk2dSpriteCollectionData`。

## 我这一轮的错误清单

1. 五次拿「某项读数一致」当「表现一致」
2. 明明有反编译源码，却优先跑原生窗口
3. 用户指出后仍在继续跑测试，没有立刻转向读源码

## 边界

- 上述链条由源码直接读出，**未做原生验证**。
- 「客机采样 null 纹理显示为方块」是对 Unity 行为的推断，
  与用户截图一致，但没有逐帧的材质状态读数佐证。
