# 队友小飞机画成红球：clip 索引跨库映射

日期：2026-11-08
用户截图：Past 场景里队友 ghost 是一颗**红球**（H 16:55:47 / C 16:55:47）

## 现象

修完可见性（`PlayerSprite` 被裁）之后，队友 ghost 出现了，但画成一个红球，
而且位置偏离机体。

## 根因

`DriveGhostAnimation` 用**索引**复原远端玩家的动画：

```csharp
tk2dSpriteAnimationClip[] clips = anim.Library.clips;
anim.Play(clips[p.presClip], ...)          // p.presClip 是主机发来的索引
```

`presClip` 是**主机常规角色**的 clip 索引。但飞船形态的 ghost 挂的是另一套库：

- 常规角色库：`idle_*` / `dodgeroll_*` / `fire_*` 等，索引与主机一致；
- `PlayerCoopShip` 的 `PlayerSprite` 动画库 = `shared_auto_002` 的
  `8280630779479504734`，**32 个 clip**：
  `idle_e`, `fire_e`, `dodgeroll_left_e/w/s/n/se/sw/nw/ne`, `idle_s`, `idle_w`, ...
- 而 `PlayerSprite` 上序列化的 `spriteId` 是 **81 = `ship_e_fire_001`**
  （`Pilot_Ship_Collection`，88 个定义）。

索引指过去落在无关帧上，画出来就是那颗红球。

**位置偏移**同源：`ghost` 后面还会执行 `lp.x = p.presSprX`——把主机的
`sprite.localPosition.x` 抄过来。而飞船的 `PlayerSprite` 在 `CoinSpot` 下
（localX `-1.06`），与常规角色的 `(0, y, 0.5)` 不是一个坐标系，
抄过来就把飞船推偏了。

## 修法

`DriveGhostAnimation` 里对飞船形态单独走一条：

- 不按索引映射 clip，直接播自己库的 `idle_e`；
- 不应用 `presSprX`（层级不同，位置由 ghost 根节点的网络位姿决定）；
- 只保留 `presFlip`（朝向）与 `ApplyRemoteOverrideColor`。

## 边界

- 两个 clip 库的清单由 UnityPy 直读资源得出，可复核
  （`brave_resources_001` 的 `PlayerCoopShip`、`shared_auto_002` 的 `8280630779479504734`）。
- 红球 = 错帧，是对「索引跨库」的直接推断，与用户截图一致；
  **修复尚未跑原生验证**。
