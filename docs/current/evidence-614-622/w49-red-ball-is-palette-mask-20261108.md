# 红球根因：调色板写到了即将被删的金币上

日期：2026-11-08
用户截图（图 11）：Pilot Past 里队友 ghost 仍是一颗红球，与修复前无可见差异。

## 之前三版推断全部不成立

| 版本 | 推断 | 结果 |
|---|---|---|
| 图 7/8 | `PlayerSprite` 被裁掉 → 只看到一架 | 真问题，但不是红球的原因 |
| 图 9 | clip 索引跨库映射 → 播 `idle_e` | **无效**，红球不变 |
| 图 10 | 缺 `HeightOffGround=3f` → Z 深度被遮 | 真问题，但不是红球的原因 |

三版都没有针对「颜色」这一轴取证，都是在别的轴上猜。

## 红球的真实来源

`Player_Ship_Collection` 的材质是 `lit cutout perp`，shader **`Brave/PlayerPalettized`**
（UnityPy 直读 `shared_auto_002`，collection pid `-7628048693425458847`，
material pid `5403324177885876131`）。

它的两张贴图：

| 槽位 | 纹理 | 尺寸 | 内容 |
|---|---|---|---|
| `_MainTex` | `atlas0_pmap` | 256×512 | **整片红色圆点遮罩** |
| `_PaletteTex` | `atlas0_palette` | 16×16 | 颜色查找表 |

`PlayerPalettized` 按 `_MainTex` 的红色索引去 `_PaletteTex` 取真实颜色。
`_PaletteTex` 没被写进去时，画出来的就是那张**原始红色遮罩**——
正是用户截图里那颗红球。图已导出：`local/_shipatlas/atlas_690264421488318765.png`。

原版靠 `PlayerSpaceshipController.Start()` 写这一格
（`decompiled/PlayerSpaceshipController.cs:33-37`）：

```csharp
if (PaletteTex != null) {
    base.sprite.usesOverrideMaterial = true;
    base.sprite.renderer.material.SetTexture("_PaletteTex", PaletteTex);
}
```

ghost 把该组件剔除了，`Start()` 不会跑，所以必须在 `MakeGhost` 里补做——
上一版确实补了，但**写错了对象**。

## 写错对象：`GetComponentInChildren` 拿到的是金币

修复前的代码：

```csharp
tk2dSprite shipSprite = go.GetComponentInChildren<tk2dSprite>(true);
```

同一份日志（w48，客机 `etgm_pid5156.log:721`）打出的层级顺序：

```
Ghost tree [PlayerCoopShip]:
  S:CollectedCoin(ItemCollection)  S:PrimaryHand(SpaceRogue)  S:SecondaryHand(SpaceRogue)
  S:PlayerSprite(Pilot_Ship_Collection)
```

`CollectedCoin` **排在 `PlayerSprite` 前面**，`GetComponentInChildren` 返回第一个匹配，
于是拿到的是那枚金币。

而上面裁剪子对象的 `Object.Destroy` **要到帧末才生效**——调用返回时金币还活着，
所以它确实能被 `GetComponentInChildren` 找到，也确实接下了：

- `usesOverrideMaterial = true`
- `renderer.material.SetTexture("_PaletteTex", ...)`
- `IsPerpendicular=false` / `HeightOffGround=3f` / `UpdateZDepth()`

全部写在了一个下一帧就消失的道具上；机身什么都没得到，仍是未映射的红色遮罩。

同一份日志里 `shape=` 诊断之所以显示「一切正常」（`id=81`、`tex=Pilot_Ship_Collection`、
`en=1`、`lp=0,0,0.5`），是因为 `GhostShape` 用的是 `PrefabBodyAnimator(go)`——
它按**名字**找 `PlayerSprite`，拿到的对象是对的。判据和修复读了不同的对象，
所以日志全绿而画面全红。

## 修法

改用已经按名字解析好的 `body`（`PlayerSprite` 的 Transform）：

```csharp
tk2dSprite shipSprite = body != null ? body.GetComponent<tk2dSprite>() : null;
if (shipSprite == null) shipSprite = go.GetComponentInChildren<tk2dSprite>(true);
```

## 边界

- 图集/调色板/遮罩三张图已从 bundle 导出到 `local/_shipatlas/`，可复核。
- 层级顺序来自 w48 客机日志原文（`Ghost tree` 行），不是推断。
- **修复尚未跑原生窗口验证**：另一个会话的 #695 窗口一直占着游戏进程，
  按规则不停止他人进程。等它结束后跑 w49。
