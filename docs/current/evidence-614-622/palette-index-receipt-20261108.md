# 调色板索引图判据：独立执行回执（2026-11-08 22:44）

## 为什么有这份文件

`w50-original-coop-ship-render-path-20261108.md` 里「`atlas0_pmap` 是调色板索引图」
这条结论，此前只有作者自述的脚本输出（`local/_shipatlas/`，未入库），
独立静态核验据此判为 `UNVERIFIABLE`：推理站得住，但**没有可复核的执行记录**。
核验方给出的升级条件正是：独立跑一次该脚本并给出 exit code + 原始 stdout。

本文件就是那次执行。

## 命令与退出码

```
cd multiplayer_mod/.claude/worktrees/boss641-main-sync-20261107b
python -I tools/inspect_pilot_ship_palette.py --json build/palette-receipt.json
EXIT=0
```

原始输出：`build/palette-receipt.log`（含一条 Pillow `getdata` 弃用警告，不影响判据）。
结构化回执：`build/palette-receipt.json`。

## 五条判据（全部 ok=True）

```json
"checks": [
  {"name": "mainTex G channel all zero",                    "ok": true},
  {"name": "mainTex B channel all zero",                    "ok": true},
  {"name": "mainTex R varies",                              "ok": true},
  {"name": "R>>4 hits only populated palette columns",       "ok": true},
  {"name": "R&15 within palette rows",                       "ok": true}
]
```

## 关键读数

| 项 | 值 |
|---|---|
| 资源包 | `EtG_Data/StreamingAssets/Assets/shared_auto_002` |
| collection | `Pilot_Ship_Collection`（pathId `-7628048693425458847`） |
| `needMaterialInstance` | **0** |
| `_MainTex` | `atlas0_pmap`，256×512，`distinctG=[0]`、`distinctB=[0]`、`distinctA=[0,255]` |
| `distinctR` | 34 个值（222..255 连续） |
| `_PaletteTex` | `atlas0_palette`，16×16 |
| 调色板非空列 | `{13:2, 14:16, 15:16}` |
| `usedColumns` vs `paletteColumns` | `[13,14,15]` == `[13,14,15]` |

`R>>4` 只落在 `{13,14,15}` 这三列，而这三列正是调色板**仅有的**有数据的列；
`R&15` 落在行范围内。222..255 恰好 34 个连续值 = 2+16+16，与三列的非空格数完全重合。
纯红美术图不可能凑巧把 R 分布到调色板仅有的 34 个非空槽上。

## 结论

**`atlas0_pmap` 是 256 色调色板索引图，`x = R>>4, y = R&15`。**
`needMaterialInstance == 0` 同时印证了 `w50` 里那条机制：
collection 的共享材质只有 `mainTexture`，`tk2dBaseSprite.ForceUpdateMaterial()`
（`decompiled/tk2dBaseSprite.cs:509-515`）换帧时把 `renderer.material` 重赋给它，
`_PaletteTex` 随之消失，索引图按普通贴图渲染 ⇒ 用户看到的那颗红球。

## 边界

- 本回执只证明**资源本身**是索引图 + 调色板配套。
- 它**不**证明客机屏幕上已经是异色小飞机；那是原生双端窗口的判据，另记。
- 静态/离线执行不等于原生验收。
