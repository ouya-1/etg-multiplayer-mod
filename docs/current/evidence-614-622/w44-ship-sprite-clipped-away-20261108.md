# 队友小飞机不可见：`PlayerSprite` 不在根下，被整棵裁掉

日期：2026-11-08
用户截图：双端各只有**一架**可见飞船（主机 H 16:43:00.618 / 客机 C 16:43:00.619）

## 现象

`Ghost online ... ship` 已经打出来了（w44/w45 都有），说明 prefab 选对了、
ghost 也建出来了，但画面上看不到。

## 根因

`MakeGhost` 建好 ghost 后要「只留身体」，做法是遍历**根的直接子对象**：

```csharp
for (int i = go.transform.childCount - 1; i >= 0; i--)
{
    Transform c = go.transform.GetChild(i);
    if (c.name == "PlayerSprite" || c.name == "shadow" || c.name == "Shadow") continue;
    UnityEngine.Object.Destroy(c.gameObject);      // 整棵子树
}
```

但 `PlayerCoopShip` 的层级（UnityPy 直读 `brave_resources_001`，
`PlayerCoopShip` GO pathID `-6740206447862095439`）是：

```
PlayerCoopShip                     (depth 0)
├── PlayerLight                    (depth 1)
├── GunAttachPoint                 (depth 1)
├── SecondaryHand                  (depth 1)
├── PlayerRotatePoint              (depth 1)
├── PrimaryHand                    (depth 1)
├── CoinSpot   localPos (0.40, 1.4, 1.5)   (depth 1)
│   └── PlayerSprite  localPos (-1.06, -1.19, 0.5)   (depth 2)  ← 唯一的可见 sprite
└── ...
```

**`PlayerSprite` 在 `CoinSpot` 下面，不在根的直接子对象里。**
`CoinSpot` 不叫 `PlayerSprite`，于是整个 `CoinSpot` 子树连同里面唯一的
`sprite` 一起被销毁。ghost 成了空壳——客机只剩本地那一架可见。

常规角色 prefab（如 `PlayerRogue`）的 `PlayerSprite` 是**直接挂根下**的，
所以这条裁剪逻辑对普通角色一直是正确的，只在飞船 prefab 上失效。

## 修法

1. 全层级找 `PlayerSprite`（`GetComponentsInChildren<Transform>`），
   先 `SetParent(go.transform, true)` 提到根下，
   `localPosition` 归位到常规角色的 `(0, 0, 0.5)`，走原来的裁剪逻辑。
2. 异色：`PlayerSpaceshipController.Start()` 里那句
   `renderer.material.SetTexture("_PaletteTex", PaletteTex)`
   （`decompiled/PlayerSpaceshipController.cs:33-36`）依赖的组件会被
   后面的「剔除非 tk2d 组件」删掉，`Start()` 永远不会跑——
   所以直接做同一个操作：`shipSprite.usesOverrideMaterial = true` +
   `SetTexture("_PaletteTex", prefab 上序列化的 PaletteTex)`。

已核 `PlayerSprite` 上挂的是 `tk2dSprite`（不是 `tk2dTiledSprite`），
`GetComponentInChildren<tk2dSprite>` 取得到。

## 边界

- 层级结构由 UnityPy 直读资源得出，可复核。
- 「sprite 被裁掉 ⇒ 画面上看不到」是对 Unity 行为的直接推断，
  与用户截图一致（双端各一架）。
- **修复尚未跑原生验证。**
