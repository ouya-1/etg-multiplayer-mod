# 调色板索引图判据：执行回执与**被推翻的一条**（2026-11-08 22:44 / 23:0x 更正）

## 这份文件记录什么

`w50-original-coop-ship-render-path-20261108.md` 里「`atlas0_pmap` 是调色板索引图」
这条结论此前只有作者自述的脚本输出，独立静态核验判 `UNVERIFIABLE`。
本文件是独立执行记录 —— **以及第一版判据被推翻的记录**。

## 第一版判据（已推翻，保留作教训）

第一版跑了 `tools/inspect_pilot_ship_palette.py`，`EXIT=0`，五条判据全部 ok。
我把「五条全 ok」写成了结论依据。**这是错的**，独立核验读脚本源码后指出两处：

| 判据 | 实现 | 问题 |
|---|---|---|
| `R&15 within palette rows` | `all(0 <= (r & 15) < (palette.height or 16))` | **恒真**：`r` 是 byte，`r & 15` 必在 0..15，height 又是 16。永不可能失败，零证据量 |
| `R>>4 hits only populated palette columns` | `all(c in columns for c in used_columns)` | **子集**检验，不是相等；对「R 全在 222..255」的纯红美术图同样成立，无区分力 |

于是「222..255 = 34 个连续值 = 2+16+16，与三列非空格数完全重合」这个吻合
**是我手工算出来的，脚本没有验证过**。它隐含着「列 13 的那两个非空格恰好落在 row 14、15」这个前提，
而脚本从未测过这个前提。

## 第二版判据（逐槽核对），结果是 **FAIL**

改法：不再用列计数，改为读调色板的**逐格 alpha**，然后核对
「图引用到的 `(列,行)` 每一格是否真的有颜色」以及「被引用的槽位是否覆盖调色板全部非空格」。

```
python -I tools/inspect_pilot_ship_palette.py --json build/palette-receipt2.json
EXIT=1

PASS  mainTex G channel all zero
PASS  mainTex B channel all zero
PASS  mainTex R varies
FAIL  every referenced slot is non-empty in palette
FAIL  referenced slots cover all palette non-empty cells
```

实际数据：

```
usedSlots        = [[13,14], [13,15], [14,0..15], [15,0..15]]   ← 34 个
paletteNonEmpty  = [[13,0], [13,1], [14,0..15], [15,0..15]]     ← 34 个
```

**列 13 的非空格在 row 0 和 row 1；图引用的却是 row 14 和 row 15 ——那两个格子是空的。**

「34 = 2+16+16」只是**数字上的巧合**，不是槽位对应。

### 第三版：排除「透明 texel 落在空槽」这个良性解释后，仍然 FAIL

独立核验提出一个我没想到的分支：`distinctA=[0,255]` 说明图里有全透明 texel，
若 R=222、223 那两格恰是 alpha=0，它们永远不会以可见颜色被采样，
那么指向空槽是**良性**的，`x=R>>4,y=R&15` 在可见像素上仍成立。

这个可以测，已加 `distinctRVisible`（只取 alpha>0 的像素）并重跑：

```
python -I tools/inspect_pilot_ship_palette.py --json build/palette-receipt3.json
EXIT=1

PASS  mainTex G channel all zero
PASS  mainTex B channel all zero
PASS  mainTex R varies
FAIL  every VISIBLE referenced slot is non-empty in palette
FAIL  visible referenced slots cover all palette non-empty cells
FAIL  all referenced slots (incl. transparent) are non-empty

visiblePixelCount   = 31484
distinctRVisible    = [222..255]（34 个，含 222 和 223）
distinctRTransparent= [222,223,225,...,254]（23 个）
usedSlotsVisible    = [[13,14],[13,15],[14,0..15],[15,0..15]]（仍是 34 个）
```

**`222` 和 `223` 出现在 alpha>0 的可见像素里**，所以那两格空槽是真实失配，
不是透明像素造成的良性情况。这个分支被否证，FAIL 维持。

## 现在能说什么

| 命题 | 判定 |
|---|---|
| `_MainTex=atlas0_pmap` 与 `_PaletteTex=atlas0_palette` **同时绑定在同一份材质上** | **成立**（回执 JSON 的 `m_TexEnvs` 直读：`atlas0_pmap` 256×512、`atlas0_palette` 16×16） |
| `atlas0_pmap` 是索引图（G/B 恒 0、A 只有 0/255、R 落在高位连续区间） | **成立**（材质双绑定 + 通道读数） |
| `x=R>>4, y=R&15` 且每个被引用槽位都非空 | **未验证 / 有 2 个反例未解释**（列 13 的 row 14/15 是空的，且 222/223 出现在可见像素上） |
| 「五条判据共同证明」 | **被推翻**（判据 3 恒真、判据 2 无区分力） |

索引图这个大方向成立（材质同时挂 `_MainTex` + 16×16 `_PaletteTex`、G/B 恒 0、A 只有 0/255）；
但**索引到槽位的具体解码式没有对上，有 2/34 的反例**，这一层未解。

## 另一处必须更正：共享材质不是「只有 mainTexture」

第一版结论段写「collection 的共享材质只有 mainTexture，`ForceUpdateMaterial()` 换帧时
把 `renderer.material` 重赋给它，`_PaletteTex` 随之消失」——**这是错的**。

回执 JSON 里 `paletteTexture` 完整存在（`atlas0_palette` 16×16），
而脚本只在 `name == "_PaletteTex"` 分支才填 `palette_tex_pid`
（`tools/inspect_pilot_ship_palette.py:135-136`）。所以**共享材质本来就带 `_PaletteTex`**。

`needMaterialInstance == 0` 只说明「不需要按 spriteDefinition 逐条建材质实例」，
**推不出**「只有 mainTexture」。

正确的因果：被换回的材质仍带 `atlas0_palette`（**默认**调色板），
丢的是 `PlayerSpaceshipController.Start()` 写进去的 **coop 调色板**（`atlas0_coop_palette`），
同时 shader 变成不认 `_PaletteTex` 的那份。所以用户看到的红球直接来自 **shader 被换**，
不是「贴图槽缺席」。这与 `w50` 里 `SHIP-POKE` 的观测（`shader=Brave/PlayerPalettized` →
`shader=Brave/PlayerShader`、`hasPalProp=1 → 0`）一致，也解释了修法为什么是
「每帧校验 shader + 写调色板」。

## 仍未验 / 边界

- **bundle 路径**：回执里是 `.claude/worktrees/EtG_Data/StreamingAssets/Assets/shared_auto_002`，
  不是游戏安装目录下的 `EtG_Data`。脚本逐级上溯时在 `.claude/worktrees/` 层撞到并停住。
  这是真游戏资源的 junction 还是遗留副本**未核**；若是副本，读数对「游戏实际资源」的效力要打折。
- **UV 矩形内没有像素读数**：回执只给了 `ship_e_idle_001` 的 UV 矩形（≈x 92–118、y 2–26 px），
  没有该矩形内的像素，所以「切开是红圆点只是索引形状」这条仍是 `UNVERIFIABLE`。
- 本回执只证资源层，**不证**客机画面已经是异色小飞机；那是原生双端判据。
- 离线执行不等于原生验收。
