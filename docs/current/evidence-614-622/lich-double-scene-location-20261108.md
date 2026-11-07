# #616 双 Lich 的入口定位：是 `tt_bullethell`，不是 `fs_bullet`（2026-11-08）

## 结论

#616 第 3 项要的「双体」，只在 **Gunslinger 的 Past** 出现，而那不是 `fs_bullet`：

```
decompiled/GameManager.cs:1643-1645
  case PlayableCharacters.Gunslinger:
      IsGunslingerPast = true;
      DelayedLoadCustomLevel(delay, "tt_bullethell");     ← 注意是 tt_bullethell

decompiled/ArkController.cs:429-433（另一入口，同结果）
      GameManager.IsGunslingerPast = true;
      ...LoadCustomLevel("tt_bullethell");
```

`DoubleLich` 的唯一赋值点：

```
decompiled/LichIntroDoer.cs:25
  DoubleLich = GameManager.IsGunslingerPast;
```

也就是说：`DoubleLich` ⇔ `IsGunslingerPast` ⇔ 场景 `tt_bullethell`。

## 为什么这条要单独记

我在本轮建 #622 的 `fs_bullet` 夹具时，一度以为 #616 的双体可以
「顺着 Bullet Past 往后延伸」复用——**不成立**：

- `fs_bullet` 是 **Bullet**（子弹人）的 Past（`GameManager.cs:1638-1640`），
  里面是 Agunim → Gunon（`BossFinalBullet_*`）。
- `tt_bullethell` 是 **Gunslinger** 的 Past，`LichIntroDoer.DoubleLich` 在这里才为真。

两者是不同的角色、不同的 Past、不同的场景。把 `fs_bullet` 的观测结果
拿去推 #616，是错的。

## 对 #616 第 3 项的意义

需要一个**新的** `tt_bullethell` 夹具（`routeKind` 不是 `past-scene`，
而是普通楼层路线 `elevator-direct` 或等价），且必须真的进入 Gunslinger 的 Past
（`IsGunslingerPast = true`）。现有四个 Past 夹具与 #622 的 `fs_bullet` 夹具
**都不覆盖**它。

本轮没有建这个夹具，也没有跑任何 `tt_bullethell` 窗口。
第 3 项因此**仍不勾**，且缺口比之前写得更大：不只是「没跑」，
而是「跑别的场景也验不到」。

## 边界

- 纯静态定位，未启动游戏。
- 未改产品源码、未改任何夹具。
- 未据此勾选任何子项。
