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

## 同一窗口的其他读数

**boss 被打死了**：`336.92 boss health zero frame=36737 gunShots=222 fightSeconds=121.0`，
随后 `post-kill hold role=A seconds=420`。这是本轮第一次在原生双端里把
BossFinalRogue 真正打死（w43 卡在 hp=28 未死）。

**两端都进入 credits**（干净进程，早期 `credits=0`，所以不是 `IsTimeTubing`
残留）：

```
主机 350.98  PILOT-OBSERVE heartbeat ... credits=1
客机 340.75  PILOT-OBSERVE heartbeat ... credits=1
```

主机 boss 死于 336.92s，客机 340.75s 翻 credits（晚 3.8s），
主机自己 350.98s 才翻（晚 14s）。客机方向合理——被主机推进。

**`death=0` 是原版行为，不是缺陷**：BossFinalRogue 的动画库 28 个 clip 里
没有 `die`/`death`（见 `rogue-anim-library-has-no-die-clip-20261108.md`），
所以 `clips=[core_idle]` 全程不变是正常的。这条不能用 `PilotDeathClipFrames` 判。

**客机观察窗已正常**：`clips=[]` 74 次心跳，与主机 74 次对齐——
修好 `PilotBoss`/`PilotReplica` 等待条件后不再等满 420 秒。

**`Timefall_Collection` 本窗未触发**（`unavailable` 为空）：该 collection
只在结局暴雨真正出粒子时才解析，本窗观察窗结束时可能还没到那一步。
`641fe114` 已补加载路径，需下一窗验证。
