# w27 缺失的三个 shader 的归属

## 读到的名字

```
PAST-SHADER-MISSING count=3
names=Standard | tk2d/LitCutoutVertexColor | Particles/Alpha Blended Premultiply
```

## 反编译源码里找不到它们

```
grep -rn "tk2d/LitCutoutVertexColor" decompiled/*.cs   → 无
grep -rn "Alpha Blended Premultiply" decompiled/*.cs   → 无
grep -rn '"Standard"'                decompiled/*.cs   → 无
```

**说明这三个材质不是由代码 `new Material(Shader.Find(...))` 指定的**，
而是随 prefab / 场景资源一起打包进 bundle 的，`shader` 名写在资源的
serialized 数据里。

## 为什么客机取不到

`Shader.Find(name)` 只能返回**已经被加载进内存**的 shader。
一个 shader 只有在「当前场景里有材质引用它」或「被代码显式加载」时才会被加载。

主机在它的 Past 场景里天然引用了这三个（场景资源自带），所以
`material.shader.name` 读得出名字；
客机在同一时刻的场景里没有引用它们的对象，`Shader.Find` 就返回 null。

**产品把「主机拿得到的 shader 名」直接当成了「客机也拿得到」。**

## 这三个分别可能是什么

按名字推断（**未验证**）：

| shader | 常见用途 |
|---|---|
| `tk2d/LitCutoutVertexColor` | tk2d 精灵的受光裁切变体 |
| `Particles/Alpha Blended Premultiply` | Unity 内置的标准粒子 |
| `Standard` | Unity 内置标准材质 |

`views=18` 那次重建里同时缺这三个，说明那批 view 至少包含一个粒子系统
（`Particles/Alpha Blended Premultiply`）和若干 tk2d 精灵。

## 这留下什么

客机对这些 view **没有材质**，因此：

- 它们可能完全不可见，或
- 以默认/粉色材质显示

**w27 的 combat 截图里客机画面整体正常**（巨舰、弹幕、飞船都在），
说明这 3 个槽位不是画面主体。但具体是哪几个 view、缺了以后画面上少什么，
**没有读数**。

## 想要根治需要什么

不是继续留空槽，而是让客机在取不到时**回退到已加载的等价 shader**：

- `tk2d/LitCutoutVertexColor` → 客机已加载的其他 `tk2d/*` 变体
- `Particles/Alpha Blended Premultiply` → 已加载的其他 `Particles/*`
- `Standard` → Unity 里通常总有 `Sprites/Default` 或其他基础层

但**先要有读数确认这 3 个槽位在画面上对应什么**，否则换 shader 可能让画面
更糟。本轮不动。
