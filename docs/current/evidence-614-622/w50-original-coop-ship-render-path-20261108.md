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
R 通道在 222–255 之间变化、**G/B 恒为 0**、A 为 0/255。
→ 它是**调色板索引图**，不是「红色遮罩」。R 值就是查 `_PaletteTex` 的行号。

复现命令（只读，不改资源）：

```python
import UnityPy
env = UnityPy.load(r".../EtG_Data/StreamingAssets/Assets/shared_auto_002")
objs = {r.path_id: r for r in env.objects}
tt = objs[-7628048693425458847].read_typetree()   # Pilot_Ship_Collection
for i in (13, 81):
    d = tt["spriteDefinitions"][i]
    print(d["name"], d["uvs"])                     # 13=idle, 81=fire001
mat = objs[5403324177885876131].read()            # "lit cutout perp"
# _MainTex=690264421488318765(atlas0_pmap) / _PaletteTex=6162937126284121971(atlas0_palette)
```

按 `uvs` 把 `_MainTex` 的对应区域裁出来，得到的是红色圆点——
那只是**索引的形状**，不是最终外观。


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

- 我的 ghost 写入了 `atlas0_coop_palette`，但画面仍是红球（图 12/13/14）。
- 因此 `_PaletteTex` 不是唯一变量，或写入的材质实例不是渲染器实际使用的那一份。

## w50 原生对照读数（2026-11-08 17:56）

`ShipCompare` 在同一帧打印两边：

```
ghost : id=2,  mode=0, mat=atlas0 material,         matId=11658,
        main=atlas0, pal=-, shader=tk2d/CutoutVertexColorTintableTilted, en=1, sort=0
native: id=13, mode=1, mat=lit cutout perp (Instance), matId=-115820,
        main=atlas0_pmap, pal=atlas0_palette, shader=Brave/PlayerPalettized,
        ov=0/0/0/0, flat=0/0/0/0, perp=1, en=1, sort=0
```

读出来的三点：

1. **`native` 那一侧读到的就是正确渲染的飞船**：`id=13`
   （`ship_e_idle_001`）、`PlayerPalettized`、`main=atlas0_pmap`、
   `pal=atlas0_palette`、`mode=1`（`OVERRIDE_MATERIAL_SIMPLE`）。
   → **原版那架用的调色板是材质自带的 `atlas0_palette`，不是 `coop_palette`。**
2. `ghost` 侧读到 `id=2` / `atlas0 material` / `tk2d/CutoutVertexColorTintableTilted`，
   这不是机身——它是 `GetComponentInChildren<tk2dBaseSprite>(true)` 在
   `Destroy` 还没生效时命中的**金币**。
   → **这张对照表不能用来判定 ghost 机身**，取值方式要改；已改为按名字取
   `PlayerSprite`。
3. `native.mode=1` 说明 `usesOverrideMaterial` 在原版**确实是 true**，
   与 `PlayerController.cs:1387` 一致。

## 本轮已改但未验证

- `MakeGhost` 里补 `PlayerController.Start()` 的两步
  （`usesOverrideMaterial = true` + `_Perpendicular` 回写），顺序照原版。
- `ShipCompare` 取值改为 `PrefabBodyAnimator(go).GetComponent<tk2dBaseSprite>()`，
  并加 `visible=`（`renderer.isVisible`）。
- 新增 `SHIP-PATCH obj=<对象名> body=<对象名> id=<spriteId> mat=<材质名>`，
  用来直接回答「到底写到了哪个对象」。

## w51：根因确认——`_PaletteTex` 被 tk2d 冲掉

持续读数 `SHIP-ANIM`（每 5 秒一次，同一具 ghost）：

```
SHIP-PATCH obj=PlayerSprite body=PlayerSprite id=81 mat=lit cutout perp
SHIP-ANIM idleLib=y lib=Pilot_Ship_Animation clip=idle_e frame=0 id=13
          obj=PlayerSprite mat=lit cutout perp (Instance) matId=-119188
          pal=atlas0_palette main=atlas0_pmap vis=0
SHIP-ANIM ... frame=1 ... matId=-119188 pal=-        main=atlas0_pmap vis=1
SHIP-ANIM ... frame=1 ... matId=-119188 pal=-        main=atlas0_pmap vis=1
```

三点：

1. **写入对象是对的**：`obj=PlayerSprite`、`body=PlayerSprite`、`id=81`。
2. **材质实例全程是同一份**：`matId=-119188` 没变过。
3. **`pal` 从 `atlas0_palette` 变成 `null`**，之后一直是 null。

原因在 `decompiled/tk2dBaseSprite.cs:508-514`：

`tk2dSpriteAnimator.SetFrameInternal` 在帧切换时会走到 `ForceUpdateMaterial`
（`:975-978`），把 `renderer.material` 重新赋成 collection 的 `materialInst`。
`Pilot_Ship_Collection.needMaterialInstance == 0`，所以
`materialInst == materials[0]`（共享材质），`OVERRIDE_MATERIAL_SIMPLE`
分支只同步 `mainTexture`——`_PaletteTex` 就丢了。

`atlas0_pmap` 是**索引图**（R 通道 = 调色板行号），没有 `_PaletteTex`
就只剩索引本身的红色 → 用户看到的那颗红球。

量化（w51 整窗，每 5 秒一次，共 71 次采样）：

| 读数 | 次数 |
|---|---|
| `pal=atlas0_palette` | **1** |
| `pal=-`（null） | **70** |

即稳定丢失，不是偶发。

## 修法

建 ghost 时把调色板引用存进 `shipPalettes[slot]`，由 `DriveGhostAnimation`
**每帧**重写到 `renderer.material` 上（与 `ApplyRemoteOverrideColor`
每帧重写颜色同理）。优先取材质自带的 `atlas0_palette`（w50 对照显示
渲染正确的那架用的就是它），没有才退回 prefab 的 `PaletteTex`。

提交 `438172c6`。**尚未跑原生验证**。

## w52：每帧重写**没有**修好

w52 用 `438172c6` 的 DLL 跑同一窗口，读数仍是：

```
SHIP-ANIM ... frame=0 ... matId=-119038 pal=atlas0_palette main=atlas0_pmap vis=0
SHIP-ANIM ... frame=1 ... matId=-119038 pal=-            main=atlas0_pmap vis=1
```

也就是说「每帧重写」这条路**无效**。最可能的解释：
`MakeGhost` 里 `shipMat.GetTexture("_PaletteTex")` 抓到的本身就是 null
（那时材质已被冲掉），`ship != null ? ship.PaletteTex` 又因为 `ship` 是
**prefab 上的组件**（`prefab.GetComponent<PlayerSpaceshipController>()`）
——prefab 的该字段读得到，但存进去后每帧 `SetTexture` 仍不见效。

下一窗（w53）加 `SHIP-PAL` 日志直接打印
`fromMat / fromPrefab / stored / prop`，先确定存进去的是什么，
再决定修法。**不再基于推测改代码**。

## w53–w54：改写到 `sharedMaterial`（待验证）

重读 `tk2dSprite.UpdateMaterial()`（`decompiled/tk2dSprite.cs:305-318`）：

```csharp
if (OverrideMaterialMode == OVERRIDE_MATERIAL_SIMPLE) {
    Material materialInst = collectionInst.spriteDefinitions[spriteId].materialInst;
    Material sharedMaterial = base.renderer.sharedMaterial;
    if (sharedMaterial != materialInst) {
        sharedMaterial.mainTexture = materialInst.mainTexture;   // 只碰 mainTexture
    }
    return;
}
```

tk2d 明确把 **`renderer.sharedMaterial`** 当作持久载体，
`renderer.material` 只是它复制出来的实例。所以改为写 `sharedMaterial`，
并把 `SHIP-ANIM` / `SHIP-POKE` 的读数也改读 `sharedMaterial`
（判据与写入目标必须同一个对象）。

提交 `1117cc34`。

## 索引图身份成立，但「槽位映射对上」被推翻

`atlas0_pmap` **是索引图**这一层成立：它与 `atlas0_palette`（16×16）**同时绑定在同一份材质**上
（回执 JSON 的 `m_TexEnvs` 直读），`distinctG=[0]`、`distinctB=[0]`、`distinctA=[0,255]`，
R 落在 222..255 的高位连续区间。

**但原文那句「`x = R>>4, y = R&15`，索引映射已对上」在 2026-11-08 晚被推翻。**
第一版判据里：

- `R&15 within palette rows` 是**恒真**的（`r` 是 byte，`r & 15` 必在 0..15，height 又是 16）；
- `R>>4 hits only populated palette columns` 是**子集**检验，对纯红美术图同样成立。

改用逐格 alpha 重测（`build/palette-receipt2.json`，`EXIT=1`）：

```
usedSlots       = [[13,14], [13,15], [14,0..15], [15,0..15]]
paletteNonEmpty = [[13,0],  [13,1],  [14,0..15], [15,0..15]]
```

列 13 的非空格在 row **0、1**，图引用的却是 row **14、15**——那两格是空的。
所以「34 个 R 值 = 2+16+16」只是数字巧合，**索引到槽位的具体映射没有对上**，这一层仍属未解。

红球这个现象本身仍成立（G/B 恒 0 + 材质上同时挂着索引图与 16×16 调色板），
但成因要按下一节更正后的说法理解。

> **更正（2026-11-08 晚，独立核验指出，已复核）**：原文写「原始观测读数不变」是不准确的——
> 观测（`SHIP-POKE` 的 shader 变化）没变，但**由它推出的槽位对应结论被推翻**。
> 详见 `palette-index-receipt-20261108.md`。

## 边界

- w52 证明「每帧重写 `renderer.material`」**无效**，已如实保留，不当作成功。
- w53 因另一个会话的 #695 窗口占用游戏进程，未能启动。
- `sharedMaterial` 这条修法**尚未跑原生验证**；在拿到
  `SHIP-POKE readback=` 之前不算成立。

## w56：真正根因——shader 被换掉了

`SHIP-POKE` 加上 `shader=` / `hasPalProp=` / `hasMainProp=` 后，同一具 ghost 的三次采样：

```
1) pal=atlas0_palette wrote=1 readback=atlas0_palette
   smId=-119056 shader=Brave/PlayerPalettized hasPalProp=1 hasMainProp=1
2) pal=atlas0_palette wrote=0 readback=-
   smId=-119056 shader=Brave/PlayerShader       hasPalProp=0 hasMainProp=1
3) 同上
```

- 材质实例自始至终同一份（`smId` 不变）；
- `_MainTex` 属性一直在（`hasMainProp=1`）；
- **`_PaletteTex` 属性消失**（`hasPalProp=0`），同时 **shader 变成了 `Brave/PlayerShader`**。

来源**不是** `decompiled/PlayerController.cs:1408-1411`。那段代码如下：

```csharp
if ((GameManager.Instance.CurrentLevelOverrideState != GameManager.LevelOverrideState.FOYER
     || characterIdentity == PlayableCharacters.Eevee)
    && base.sprite && base.sprite.renderer
    && !(this is PlayerSpaceshipController))       // ← 飞船靠这个条件豁免
{
    base.sprite.renderer.material.shader = ShaderCache.Acquire(LocalShaderName);
}
```

**本条归因已于 2026-11-08 晚更正。** 原文把它当成 shader 翻转的来源，自相矛盾：
ghost 上的 `PlayerController` 已被整个 `Destroy`（`src/EtgMultiplayerMod.cs:5594-5600`），
这个方法不会在 ghost 上执行；而且这条判据本身带 `!(this is PlayerSpaceshipController)`，
就算是飞船也不会走它。观测（shader 从 `Brave/PlayerPalettized` 变成 `Brave/PlayerShader`）
是真的，**归因是错的**。

真正的来源是 `decompiled/tk2dBaseSprite.cs:509-515` 的 `ForceUpdateMaterial()`：

```csharp
public void ForceUpdateMaterial()
{
    if (!(base.renderer == null) && !(collectionInst == null)
        && base.renderer.sharedMaterial != collectionInst.spriteDefinitions[spriteId].materialInst)
    {
        base.renderer.material = collectionInst.spriteDefinitions[spriteId].materialInst;
    }
}
```

换帧时它把 `renderer.material` 重赋成 **collection 的共享材质**；
`Pilot_Ship_Collection.needMaterialInstance == 0`，那份材质只有 `mainTexture`，
没有 `_PaletteTex`，shader 也就是它自带的 `Brave/PlayerShader`。
`atlas0_pmap` 于是按普通贴图渲染——画出来正是那颗红球。

这与 `src/EtgMultiplayerMod.cs:5840-5855` 早已写下的机制一致，
也是修法选「每帧校验 shader 并写 `sharedMaterial`」而不是「改 `PlayerController`」的原因。

原版飞船之所以不受影响，是因为它自带的 `PlayerSpaceshipController.Start()`
（`decompiled/PlayerSpaceshipController.cs:33-37`）在 `PaletteTex != null` 时
先 `usesOverrideMaterial = true` 再写 `_PaletteTex`，走的是另一条材质实例路径。

这解释了此前所有"写了没效果"：写入本身是成功的（`hasPalProp=1 / wrote=1`），
是**下一帧被 tk2d 换掉了材质**。

**但「新材质上没有那个属性」这句话要收回。** 共享材质（`Pilot_Ship_Collection`
的 `needMaterialInstance == 0` 那份）**本来就带 `_PaletteTex`**，值是 `atlas0_palette`
（默认调色板）——`tools/inspect_pilot_ship_palette.py` 的 `m_TexEnvs` 直读可以证明，
回执 JSON 里 `paletteTexture` 完整存在。丢的是
`PlayerSpaceshipController.Start()` 写进去的 **coop 调色板**（`atlas0_coop_palette`）。

所以用户看到的红球，直接原因是 **shader 被换成不认 `_PaletteTex` 的那份**
（`Brave/PlayerPalettized` → `Brave/PlayerShader`，`hasPalProp=1 → 0`），
不是「贴图槽不存在」。这也正是修法选「每帧校验 shader + 写调色板」的原因。
`needMaterialInstance == 0` 只说明不需要按 spriteDefinition 逐条建实例，
**推不出**「只有 mainTexture」。

> 更正记录（2026-11-08 晚，独立静态核验指出）：本文早先把翻转归因于
> `PlayerController.cs:1408-1411`，那与「ghost 已删除 PlayerController」自相矛盾，
> 且该分支自带 `!(this is PlayerSpaceshipController)`。现存结论以
> `tk2dBaseSprite.ForceUpdateMaterial()` 为准。原始观测读数不变。

## 修法（`be818bce`）

- `MakeGhost` 存住 prefab 材质的 shader 引用；
- `DriveGhostAnimation` 每帧校验 `sm.shader != 存住的`，不等就拉回，
  然后才写 `_PaletteTex`。
- 同 commit 按用户要求加了「各角色的飞机错开生成」：首帧落位时
  按槽位给扇区偏移（`90°-60°*slot`，半径 2.5/1.5），
  只在 `lastPos` 为零时生效，之后仍跟随远端真实位置。

**尚未跑原生验证**。

## w57：读数确认修复生效

同一具 ghost、同一窗口，修复前后的对照：

| 读数 | w56（修前） | w57（修后） |
|---|---|---|
| `SHIP-POKE wrote=1` | 1 次 | **16 次** |
| `SHIP-POKE wrote=0` | 其余全部 | **0 次** |
| `shader=Brave/PlayerPalettized` | 首帧后变 `PlayerShader` | **全程** |
| `hasPalProp` | 1 → 0 | **恒为 1** |
| `SHIP-ANIM pal=` | `-` | **`atlas0_palette`** |

即：shader 不再被 `PlayerController.Start()` 那条路径换走，
调色板全程留在材质上。

**但画面是否已从红球变成异色小飞机，仍无视觉证据**——
夹具截图只覆盖楼层房，拍不到 Past 内。
按规则不把「读数对」当成「产品验收」，子项 3 保持 2/3。

## w58：用户现场确认红球已消失，但两架同色

用户截图（图 17，2026-11-08 18:59）：两架都是**正常飞船**（红球没了），
但**颜色相同**。用户要求「颜色要和左上角 1234P 颜色相同」。

原因：此前为了对齐 w50 对照里那架本机飞船，优先取了材质自带的
`atlas0_palette`（蓝白系），于是 ghost 与本地那架同色。
原版合作位用的是 `PlayerCoopShip.PaletteTex` = `atlas0_coop_palette`（粉紫系），
**两张调色板不同正是「异色」的来源**。

改法（`bce4a3d2`）：优先取 prefab 的 `PaletteTex`，没有才退回材质自带的。
同 commit 撤回了上一版加的首帧扇区偏移（它把 ghost 挪到不该在的位置）。

w58 读数（客机，同一具 ghost）：

```
SHIP-PAL  fromMat=atlas0_palette fromPrefab=atlas0_coop_palette
          stored=atlas0_coop_palette prop=1 shader=Brave/PlayerPalettized
SHIP-POKE pal=atlas0_coop_palette wrote=1 readback=atlas0_coop_palette
          smId=-119118 shader=Brave/PlayerPalettized hasPalProp=1
```

整窗统计：`coop=16  plain=0  wrote0=0` —— 全程使用异色调色板、零失败。

## 位置：读数一致，未发现同步缺陷

同一窗口两端读到的 ghost 坐标：

| 端 | 读数 |
|---|---|
| 客机看到主机 | `[s0 char=0 (56.0, 31.0, 31.5)` |
| 主机看到客机 | `[s1 char=0 (56.0, 31.0, 31.5)` |

两端一致。截图上看起来「不同步」更可能是**相机跟随对象不同**
（主机跟 P1、客机跟 P2），同一世界坐标落在屏幕不同位置，属正常行为。
用户若指的是别的现象（卡住不动/瞬移），需按其描述另行取证。

## 仍未做：与左上角 P1–P4 玩家色对应

`atlas0_pmap` 是索引图，`_PaletteTex` 是**整张颜色表**——
换表只能改变整艘船的色系，没法把某一架单独染成 P1 青色。
游戏里只有 5 张固定调色板（`atlas0_palette` / `_evil` / `_pinkngrey` /
`atlas0_coop_palette`，另加 shared_auto_001 的同名那份），
**没有按 P1–P4 分的版本**。

用户 2026-11-08 改为要求：「全部蓝色飞机，和角色一样在飞机机体周围显示一圈蓝色描边」。
这正好复用现有机制：`EnsureRemoteOutline` → `OutlineColorForSlot(slot)`
→ `SlotColor(slot)`，**与左上角队伍 HUD 是同一套颜色**
（`src/EtgMultiplayerOutlines.cs:66-75` 注释里写明 P1 绿 / P2 青 / P3 黄 / P4 粉）。
所以飞船回到材质自带的 `atlas0_palette`（蓝色系），区分交给描边。

## 开火动画：`FlagFireCaptured` 不适用飞船

用户反馈「客机的 boss，身体动画没有开火特效」。

原版的开火表现是 `fire_<octant>` 这组 clip，由
`PlayerSpaceshipController.GetBaseAnimationName()`
（`decompiled/PlayerSpaceshipController.cs:164-195`）按 `m_isFiring` 切换；
ghost 没有该组件，而此前写死播 `idle_e`，所以**永远不开火**。

先试过用协议已有的 `FlagFireCaptured`（`src/EtgMultiplayerWeapons.cs:2935`）
作信号——**w60 实测 26 次采样全为 `firing=0`**。原因：飞船开火走
`PlayerSpaceshipController.FireProjectiles()` →
`bulletBank.CreateProjectileFromBank()`，不经过武器 muzzle pool，
那个位在飞船形态下不会置起。

改用 `presClip` 索引（`9f500c00`）：两端飞船库是同一个
`Pilot_Ship_Animation`（shared_auto_002 的 `8280630779479504734`），
主机发的索引在客机指的是同一条 clip，`idle_`/`fire_` 的切换自然同步。
w61 读数：`firing=1 lib=Pilot_Ship_Animation clip=fire_s frame=2 id=8`。

## 飞机飞到屏幕顶部：`PlayerRotatePoint` 被删掉了

用户图 22：「飞机还是飞到顶部去攻击了」。

w61 量到的偏移（主机端）：

| 读数 | 值 |
|---|---|
| `A local`（主机自己） | `(59.8, 53.3)` |
| `A sees B`（主机看到的客机 ghost） | `(50~54, 56~60)` |

y 差 3~7 个单位，在 960×540 窗口里就是几百像素——正是「飞到顶部」的距离。

根因：早前为「只保留机身」把 `PlayerSprite` 从 `PlayerRotatePoint`
提到根下，并写死 `localPosition = (0,0,0.5)`。
`PlayerCoopShip` 的原层级是

```
root
└── PlayerRotatePoint  localPos (1.06, 1.19, 0)
    └── PlayerSprite   localPos (-1.06, -1.19, 0.5)
```

两者相抵归零，而且 `PlayerRotatePoint` 还承载
`PlayerSpaceshipController.Update()` 写的朝向旋转
（`decompiled/PlayerSpaceshipController.cs:59`：
`sprite.transform.parent.rotation = Quaternion.Euler(0,0,-90+value)`）。
把 sprite 提走就把这层补偿一起丢了。

修法（`b454bb4d`）：**保持原层级**，只裁兄弟节点——
裁剪循环里保留 `body.parent`。

w62 验证（同一时刻三处读数）：

```
A local     = (55.5, 29.1)
A sees B    = (56.0, 31.0, 31.5)
B local     = (56.0, 31.0)
```

`A sees B` 与 `B local` **完全一致**，偏移消失。

### 更正：一次由「不同时刻读数」得出的假结论

上一条验证之后，我又拿「A 端日志末尾的 ghost 坐标」与「B 端日志末尾的
local 坐标」直接相减，得出「y 偏 3~9 个单位、修复没生效」——**这是错的**。
两段日志各自 5 秒采样、时刻互不对齐，而远端玩家正在移动。

按内容序列逐条对齐后（A 看到的 B 坐标 vs B 自己的坐标）：

| A sees B | B local |
|---|---|
| `(59.8, 53.4)` | `(59.8, 53.4)` |
| `(51.1, 27.9)` | `(51.1, 27.9)` |
| `(51.1, 27.9)` | `(51.1, 27.9)` |

完全相同。**位置一直是同步的**，第一次那个「偏差」也是同样的错——
拿不同时刻的值比较。这条教训已并入
`ab-screenshots-pair-by-time-not-index`（该规则适用于所有双端读数，
不只是截图）。

## 各角色飞机错开生成

用户提过「各个角色的飞机，应该错开生成」。早前加的首帧扇区偏移
（`90°-60°*slot`、半径 2.5/1.5）在 `lastPos == Vector3.zero` 时生效，
实测反而让飞机停在不该在的位置，已撤回。
位置补偿修正后 ghost 本来就落在正确位置，不需要额外偏移。



