
## 补充静态分析（2026-11-08 晚）：tk2d 不会覆盖这次写入

第 1 项的前提是「那次 `SetColor("_OverrideColor", …)` 真的落在最终渲染的材质上」。
本轮把 tk2d 侧可能覆盖它的路径查了一遍。

1. `FadeBodyCR`（`decompiled/AdvancedDraGunDeathController.cs:270-280`）写的是
   `m_roarDummy.sprite.renderer.material` —— Unity 的 per-renderer 克隆。

2. 唯一会**替换** `renderer.material` 的 tk2d 路径是
   `tk2dBaseSprite.ForceUpdateMaterial()`（`decompiled/tk2dBaseSprite.cs:507-513`），
   它把 `renderer.material` 重设为 `collectionInst.spriteDefinitions[spriteId].materialInst`。
   **但死亡序列里没有任何一处调用它**（`grep ForceUpdateMaterial decompiled/*.cs`
   的命中全在 Beam/Statue/UI/Gull 等其他类，不在 `AdvancedDraGunDeathController`）。

3. `SetSprite(string)`（`:404-416`）只改 `spriteId`，不碰材质；
   只有 `SetSprite(newCollection, id)`（`:418-433`，`Collection` 变了）才会调
   `UpdateMaterial()`，而 `:88` 那处是 `m_roarDummy.sprite.SetSprite("dragun_gold_death_body_001")`
   ——**同 collection 内换图，不触发**。

4. `tk2dSprite.UpdateMaterial()`（`decompiled/tk2dSprite.cs:292-317`）在
   `OverrideMaterialMode != 0` 时会改写 `renderer.sharedMaterial`；
   而 `AdvancedDraGunDeathController.cs:54` 显式设了
   `m_roarDummy.sprite.usesOverrideMaterial = false`
   （即 `tk2dBaseSprite.cs:130-152` 的 `OverrideMaterialMode = NONE`），
   **这条改写路径被关闭**。

**结论（仍是静态）**：这些路径都不会覆盖 `FadeBodyCR` 的写入，
所以「写入无效」不再是合理怀疑；第 1 项剩下的问题就只有
**alpha 0→1 的渐变是否真的产生可见像素差异**。

注意语义：`FadeBodyCR` 是 `Mathf.Lerp(0f, 1f, …)` —— **alpha 从 0 单调升到 1**，
是渐显而不是淡出，持续 `1.33f` 秒（`:131` 起）。票面原文说的「死亡末段」
与此一致（它在死亡序列末尾、`head.renderer.enabled = false` 之前）。

**这不改变第 1 项的勾选状态**：仍然需要真实双端窗口的像素读数。
本轮因 #695 的 EtG 进程占用，未启动原生窗口。
