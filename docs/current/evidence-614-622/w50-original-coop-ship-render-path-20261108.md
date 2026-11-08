# 原版双人小飞机到底怎么渲染（反编译事实）

日期：2026-11-08
用户提示：「原版不也有多人吗？你看看反编译源码呢？」
这一条是对的：`PlayerCoopShip` 是**原版自己**用来渲染合作玩家的预制体，
它的渲染路径就在 `decompiled/` 里，不需要我另造。

## 原版创建它的位置

`decompiled/Dungeonator/Dungeon.cs:1598-1602`

```csharp
if (GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.CHARACTER_PAST
    && GameManager.Instance.PrimaryPlayer.characterIdentity == PlayableCharacters.Pilot
    && !GameManager.IsCoopPast)
{
    original2 = BraveResources.Load("PlayerCoopShip") as GameObject;
}
GameObject gameObject3 = UnityEngine.Object.Instantiate(original2, Vector3.zero, Quaternion.identity);
```

注意：这是 `GameType.COOP_2_PLAYER` 分支（`:1589`）。**原版双人时，P2 就是一架小飞机。**

## 原版给它设置的每一处渲染状态

`decompiled/PlayerSpaceshipController.cs:30-42`

```csharp
public override void Start()
{
    base.Start();                                    // ← 先跑 PlayerController.Start()
    if (PaletteTex != null)
    {
        base.sprite.usesOverrideMaterial = true;
        base.sprite.renderer.material.SetTexture("_PaletteTex", PaletteTex);
    }
    ToggleHandRenderers(value: false, "ships don't have hands");
    base.sprite.IsPerpendicular = false;
    base.sprite.HeightOffGround = 3f;
    base.sprite.UpdateZDepth();
}
```

`decompiled/PlayerController.cs:1387-1410`（`base.Start()` 里，飞船也会跑到）

```csharp
base.sprite.usesOverrideMaterial = true;
base.sprite.renderer.material.SetFloat("_Perpendicular",
    base.sprite.renderer.material.GetFloat("_Perpendicular"));
// ... _PlayerGhostAdjustFactor ...
if (... && !(this is PlayerSpaceshipController))     // ← 飞船**跳过**换 shader
{
    base.sprite.renderer.material.shader = ShaderCache.Acquire(LocalShaderName);
}
```

两条结论：
1. 飞船**保持 prefab 自带的 `Brave/PlayerPalettized`**，原版不会换成 `Brave/PlayerShader`；
2. `usesOverrideMaterial = true` 是 `PlayerController.Start()` 就做的，不是飞船特有。

## 材质资源事实（UnityPy 直读 `shared_auto_002`）

`Pilot_Ship_Collection`（pid `-7628048693425458847`）：

| 项 | 值 |
|---|---|
| `needMaterialInstance` | **0**（`Init()` 里直接 `materialInsts[k] = materials[k]`，共享材质） |
| 材质 | `lit cutout perp`，pid `5403324177885876131` |
| shader | `Brave/PlayerPalettized`，pid `5370022099535565381` |
| `_MainTex` | `atlas0_pmap`（256×512）pid `690264421488318765` |
| `_PaletteTex` | `atlas0_palette`（16×16）pid `6162937126284121971` |
| `_Perpendicular` | 1.0 |
| `_Cutoff` | 0.5 |
| `_OverrideColor` | (1,1,1,0) |
| `_FlatColor` | (0,0,0,0) |

`atlas0_pmap` 的颜色统计（Python/PIL，57 种颜色）：
R 通道在 223–253 之间变化、**G/B 恒为 0**、A 为 0/255。
→ 它是**调色板索引图**，不是「红色遮罩」。R 值就是查 `_PaletteTex` 的行号。

帧 UV（`spriteDefinitions`）：

| 帧 | 名字 | u 范围 | v 范围 |
|---|---|---|---|
| 13 | `ship_e_idle_001` | 0.359–0.461 | 0.0039–0.0508 |
| 81 | `ship_e_fire_001` | 0.125–0.227 | 0.0586–0.1055 |

把这两块从 `atlas0_pmap` 里裁出来，形状是**红色圆点**
（`local/_shipatlas/crop_idle001.png`、`crop_fire001.png`）。
这正好是用户截图里那颗红球的轮廓——**形状是索引图的形状，
真正的外观要靠 `_PaletteTex` 映射**。

## 两张调色板不同

| 纹理 | pid | 来源 |
|---|---|---|
| `atlas0_palette` | `6162937126284121971` | **材质自带**的默认值 |
| `atlas0_coop_palette` | `-3738170588360122661` | `PlayerCoopShip.PaletteTex` 字段指向 |

两者逐像素**不相同**（PIL 比对 `False`）。

本机主玩家在 Pilot Past 里用的是另一个 prefab：

| prefab | `PaletteTex` |
|---|---|
| `PlayerRogueShip`（本机 P1，`MidGameSaveData.cs:96`） | **0 / 空** |
| `PlayerCoopShip`（原版 P2 合作位，`Dungeon.cs:1600`） | `atlas0_coop_palette` |

也就是说：**原版 P1 那架不改 `_PaletteTex`，用材质自带的 `atlas0_palette`；
原版 P2 那架才换成 `atlas0_coop_palette`（"异色"）。**

## 尚未确证

- 我的 ghost 写入了 `atlas0_coop_palette`，但画面仍是红球（图 12）。
- 因此 `_PaletteTex` 不是唯一变量，或写入的材质实例不是渲染器实际使用的那一份。
- 已加 `ShipCompare` 诊断（`src/EtgMultiplayerMod.cs`），
  把**本机真实飞船**（`PlayerSpaceshipController`）与 ghost 的
  `id / OverrideMaterialMode / 材质名 / _MainTex / _PaletteTex / shader /
  _OverrideColor / _FlatColor / _Perpendicular / enabled / sortingOrder`
  并排打印。**还没跑到**：另一个会话的 #695 窗口占着游戏进程。
