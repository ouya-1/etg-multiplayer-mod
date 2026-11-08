# #619：客机巨型激光贴图错的根因是「纹理名不是身份」

日期：2026-11-08
方法：**直读 asset bundle（UnityPy）+ 反编译源码**，未跑原生窗口。

## 用户看到的

主机是两道连续的白黄渐变垂直光柱；客机同位置、同长度、同亮度，
但贴图是**重复的菱形图案**。

## 根因（资源侧实测）

全量扫描 `EtG_Data/StreamingAssets/Assets/` 下全部 11 个 bundle：

| 事实 | 数值 |
|---|---|
| 名为 `atlas0` 的 Texture2D | **303 张** |
| 其中容器路径以 `.../atlas0.png` 结尾的 | **126 张**（只差目录） |
| `tk2dSpriteCollectionData` 总数 | 304 |
| 其中 `spriteCollectionName` 唯一的 | **304 / 304** |
| 其中 `allowMultipleAtlases=true` 的 | **0** |
| 其中 `hasPlatformData=true` 的 | **0** |
| 其中 `needMaterialInstance=true` 的 | 1（`MinimapCollection`，走 `pngTextures` 分支） |
| 其中 `textures[]` 为空的 | 1（同上） |

光束用的 collection 是 `shared_auto_002` 里的
`Boss_Final_Pilot_Collection`（guid `df57d31071406814eb354543a5678302`，
pathID `-335172620996167473`），`needMaterialInstance=0`、
`pngTextures` 为空、`materialIdsValid=1`。

它的三个材质 `lit cutout perp` / `beam_emissive` / `unlit cutout`
的 `_MainTex` **全部指向同一张** `atlas0`（pathID `-4184673285323632524`），
容器路径 `assets/sprites/enemies/boss_final_pilot_collection data/atlas0.png`。

光束那个精灵是 `spriteId=62`，def 名 `big_beam_middle_001`，`materialId=1`；
UV 在 1024×1024 图集上是 x∈[0.0811, 0.1592]、y∈[0.6611, 0.7861]
的一小块。换一张图集，这块 UV 采到的是完全无关的像素——
这就是客机画成重复菱形的直接原因。

产品原本把 `material.mainTexture.name`（即 `"atlas0"`）当纹理身份发给客机。
**303 张纹理共用这个名字**，客机按名 `FindObjectsOfTypeAll<Texture>()` 捞到的
是任意一张：UV 相同、像素无关，于是同样的 50 单位瓦片阵列采到完全不同的内容，
画成重复菱形。

## 我上一轮错在哪

`57a75166` 的回退条件是 `texture == ""`，理由是「tk2d 的图集纹理在运行时
`LoadImage` 出来、不赋 name」。实测否定这个前提：

- 全项目只有 `MinimapCollection` 一个 collection 走 `pngTextures` 分支；
- 光束的 collection `needMaterialInstance=0`，`materialInsts[k]` 直接就是
  序列化的 `materials[k]`，其 `mainTexture` 是**有名字的** `atlas0`。

所以那个分支在线上从未进入。w39 读数印证：客机 `:t` 一直是 `atlas0`，
且 `PAST-SCENE texture unavailable` 计数为 0——它确实找到了某个 `atlas0`，
只是**不是主机用的那一张**。

## 修法

`ReadMaterial`：只要 renderer 挂着 tk2d 精灵，就用
`sprite.Collection.spriteCollectionName` 覆盖纹理身份（唯一，304/304）。
`ResolvePastSceneTexture`：按名找回同一个 collection，取它自己的
`materialInsts[0].mainTexture`（单图集，等价于 `textures[0]`）。

`inst` 是唯一会触发 `Init()` 的公开入口（`materialInsts` 是 `[NonSerialized]`），
本项目 `hasPlatformData` 全为 0，所以 `inst` 只返回 `this`；
`Init()` 末尾的 `tk2dEditorSpriteDataUnloader.Register` 是空方法。

## 边界

- 上文数值全部由 bundle 直读得出，可复核。
- 「客机会命中哪一张 `atlas0`」取决于 `FindObjectsOfTypeAll` 的返回顺序，
  未逐次采样；结论只依赖「303 张同名 ⇒ 名字不足以区分」，与顺序无关。
- 客机侧**是否已加载** `Boss_Final_Pilot_Collection` 未静态确证：
  `FindObjectsOfTypeAll` 只看已加载对象。客机 Past 场景里 boss 由
  `PilotPastController.TriggerBoss`（`decompiled/PilotPastController.cs:347-378`）
  带入，理论上会带进它的 collection；但这一条要靠原生窗口的
  `PAST-SCENE texture unavailable: Boss_Final_Pilot_Collection` 是否出现来判定。
- 该修复**尚未**做原生双端验证。
