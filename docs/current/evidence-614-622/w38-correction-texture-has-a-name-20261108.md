# w38 结论更正：不是「纹理没有名字」

`w38-rootcause-tk2d-texture-identity-20261108.md` 的核心前提是错的，原文保留作历史。

原文称「tk2d 的图集纹理是运行时 `LoadImage` 出来的、没有名字，所以
`material.mainTexture.name` 是空串」。**直读 asset bundle 后证伪**：

- 全项目 304 个 `tk2dSpriteCollectionData` 里，只有 `MinimapCollection`
  一个 `needMaterialInstance=true` 且有 `pngTextures`；
- 光束用的 `Boss_Final_Pilot_Collection` 是 `needMaterialInstance=0`，
  `materialInsts[k]` 直接取序列化的 `materials[k]`，其 `mainTexture`
  是**有名字的** `atlas0`。

所以「名字为空 ⇒ 客机不设主纹理 ⇒ 画成无贴图方块」这条链不成立。
真实缺陷是**名字不唯一**：303 张纹理都叫 `atlas0`。
w39 读数已经显示客机 `:t` 一直是 `atlas0`、`texture unavailable` 为 0，
即它确实取到了纹理，只是取错了那一张。

正确结论见 `w40-texture-identity-atlas0-20261108.md`。
