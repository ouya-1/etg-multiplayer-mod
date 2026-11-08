# w44：Pilot Past 里队友 ghost 已变成异色小飞机

日期：2026-11-08
候选：`1e006258` 之后的干净版（`PlayerCoopShip` 分支）
窗口：`build/native-619-w44`

## 用户报告

> 这个 boss，应该所有队友都变成异色的小飞机

## 原版行为（源码）

`decompiled/Dungeonator/Dungeon.cs:1590-1601`：

```csharp
if (GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.CHARACTER_PAST
    && GameManager.Instance.PrimaryPlayer.characterIdentity == PlayableCharacters.Pilot
    && !GameManager.IsCoopPast)
{
    original2 = BraveResources.Load("PlayerCoopShip") as GameObject;
}
```

条件是**主玩家是 Pilot**，不是「队友自己是 Pilot」——Pilot 的 Past 一到，
**所有合作玩家**都换成 `PlayerCoopShip`。

异色来自该 prefab 序列化的 `PlayerSpaceshipController.PaletteTex`，
指向 `assets/sprites/characters/pilot_ship_collection data/atlas0_coop_palette.png`；
`PlayerSpaceshipController.cs:33-36` 在 `Start()` 里
`renderer.material.SetTexture("_PaletteTex", PaletteTex)` 把它塞进材质。

（`PlayerRogueShip` 是主玩家自己的，`PaletteTex` 为 **null**——
所以「异色」是小飞机独有的，不是所有飞船都有。）

## 产品缺什么

`MakeGhost`（`src/EtgMultiplayerMod.cs:5408`）只按
`GetCharacterPathFromIdentity` 取常规角色 prefab，没有 Past 分支，
于是客机画的是队友**步行常规角色**。

## 改动

- `GhostWantsShip()`：`pastSceneActive` && 本机主玩家是 Pilot。
- `MakeGhost` 据此取 `PlayerCoopShip`。
- `ghostShips`（`HashSet<int>`）记录每个槽位当前是否飞船形态，并入重建判据：
  进/出 Past 时 `charIdentity` 不变，只有这一位能触发重建。

资源侧已核：`PlayerCoopShip` 层级里有 `PlayerSprite`（`spriteId=81`，
collection `Pilot_Ship_Collection`，88 个定义），所以 `MakeGhost` 现有的
「只保留 `PlayerSprite`/`shadow`」逻辑对飞船同样成立。

## 读数（w44）

```
客机 16:27:07.622  Ghost online for 0 (slot 0, character 0, ship)
主机 16:27:07.640  Ghost online for 1 (slot 1, character 0, ship)
```

两端**同一秒**（Δ=18ms）都触发了 `ship` 形态重建。

## 边界

- `ship` 只证明选了 `PlayerCoopShip` prefab 并建成 ghost，
  **不证明画面上的配色正确**——后者要截图。
- 本窗口未取到 Past 场景的截图（只有早期楼层 `room-view-f1-165-11.png`）。
- 异色是否与主机一致，未做像素对照。
