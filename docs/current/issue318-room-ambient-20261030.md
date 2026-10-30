# #318 / room-customAmbient：客机 0xBB 屏幕记录从未应用（已修）

日期：2026-10-30（本机 UTC+8）
基线：`6e40b9ca5dc2046e9541a0e9d054ed9ce4b133ad`（骨屑那一项的收尾提交）

## 缺口

原生把 Dragun 濒死期的屏幕状态写在 `RenderSettings.ambientLight` 与 `Pixelator.fade` 上：

| 原生 | 行为 |
|---|---|
| `decompiled/DragunCracktonMap.cs:41-58` | `HandleAmbient`：逐帧把 `customAmbient` 与 `RenderSettings.ambientLight` 往 `0.92` 抬 |
| `decompiled/DragunCracktonMap.cs:110-127` | 金化那一支抬到 `(1, .78, .6)` |
| `decompiled/DraGunController.cs:421/439` | 濒死转换两次白闪 `Pixelator.FadeToColor` |

0xBB 车道早就这两样都装了（`DragunIntroWire.KindAmbient = 2` / `KindFade = 3`），主机确实在发
（本轮加的主机只读计数 `dragun-intro host screenFrames=324 maxParts=4`）。但客机侧**一帧都没应用过**：
加只读计数后读到 `dragun-intro apply ok=79 … threw=1 screenAmbient=0 screenFade=0`。

## 根因

`TryApplyDragunIntroFrame` 是**整帧全有或全无**：只要有一个部件解析失败就把整条流
`Closed = true` + `Dispose`，同帧的 `KindAmbient`/`KindFade` 一起丢。而失败的是精灵部件：

```
dragun-intro apply threw: Dragun material or layer ambiguous: collection=VFX_Enemy_Collection
  sprite=448 a=VFX_DraGun_IntroHandPoofRight@0/0/False b=VFX_DraGun_GlockFront_Muzzleflash@22/0/False
```

`DragunIntroResources.Resolve` 按「collection key + override-material 位」挑资源，并要求候选之间的
layer / SortingOrder / ignoresTiltworldDepth / 材质一致。`VFX_Enemy_Collection` 这一个集合里同时装着
layer 0 的手部 poof 与 layer 22 的枪口闪光 —— 因此**必然**歧义，而歧义处理是抛异常。

## 实现

**没有放宽失败语义**（那是另一次行为变更，见下"未做"），而是让客机知道该选哪一个：

* `src/EtgMultiplayerDragunIntroWire.cs`：记录里 +6 这 2 个保留位（旧版本要求全零）的第一个
  改为承载**源对象 Unity layer**；`0xFF` = 未携带（旧语义不变），只接受 `< 32`，+7 仍必须为 0。
  `Sampler` 填它（精灵与粒子都填）；`Assembler` 解回 `Part.Layer`。
* `src/EtgMultiplayerDragunIntroResources.cs`：`Resolve` 在原有候选上再按 `part.Layer` 过滤；
  携带了 layer 但一个都不匹配 → 新异常 `Dragun resource layer not declared`（不是静默回落到
  第一个候选）；没有携带 layer → 完全保持旧行为（既有测试与旧记录不受影响）。
* 协议 148 → 149（旧 148 端在 +6 处要求全零，必须升版本，不静默混跑）；`PluginVersion` = `0.149.0`。

## 离线

| 门 | 结果 |
|---|---|
| `test_dragun_intro_wire` | `PASS checks=4739` + 13 变异体（新增：layer 超范围被拒、+7 仍须为 0、layer 往返、缺省解回 `NoLayer`） |
| `test_dragun_intro_resources` | 7 变异体（新增 `layer-filter`）；新增四条判据：同集合同 spriteId 只差 layer 时**不带 layer 仍判歧义**、带 layer 0 选到 poof、带 layer 22 选到枪口闪光、带不存在的 layer 抛 `layer not declared` |
| `test_dragun_intro_sampler_visual` | 15 变异体（新增 `sampler-layer`）；新增 `LayerSelection`：帧里恰好一个部件带 layer 22，应用后两个特效各自落在自己的 layer 上 |
| `test_dragun_intro_transport` | 7 + 5 变异体 |
| `test_protocol_revision_sync` | `REVISION_SYNC_OK revision=149 checks=9` |
| `test_version_badge` | 42/42 |
| `test_enemy_death_drop_wire` / `test_boss_music_wire` / `test_boss_children_wire` | 80 / 28 / 668 |

## 原生（授权：docs/current/NATIVE_TEST_AUTHORIZATION.md）

既有 Dragun wrapper，同一 fixture / seed / 观察窗，只换候选 DLL。**修前**用 `70a8a2d5` 之前的候选，
**修后**是 `fc3605cbe79b575d…`（`155438`）与 `155849` 两轮独立运行：

| | 修前 | 修后（两轮） |
|---|---|---|
| 客机 `dragun-intro apply` | `ok=79 … threw=1 screenAmbient=0 screenFade=0` | `ok=511/743 … threw=0 screenAmbient=120/353 screenFade=120/353` |
| 客机 `ambientMin → ambientMax` | `0.605968 → 0.605968` | `0.582185 → 0.916690`（另一轮 `0.582200 → 0.916672`） |
| 客机 `fadeMin` | `1.0` | `0.0` |
| 主机同轮 `ambientBefore → ambientAfter` | `0.5789 → 0.9200` | `0.5789 → 0.9200`（未变） |

客机现在跟着主机抬光、跟着主机白闪：`ambientMax 0.9167` 对主机 `0.9200`（差值是原生逐帧 lerp 的
`0.35 * INVARIANT_DELTA_TIME` 步进），`fadeMin 0.0` 与主机 `0.0` 一致。

## 验收边界（不勾选）

- 证明的是**两端同一条原生值流**：主机采样到的 `RenderSettings.ambientLight` / `Pixelator.fade`
  客机写进了同样的两个原生字段。**没有**做逐帧像素比对，也没有断言两端在任一瞬间完全相等
  （0xBB 是 `UnreliableNoDelay`，按设计会丢帧）。
- `customAmbient` 本身（`RuntimePrototypeRoomData.customAmbient`）仍由原型数据两端同值，
  本项补的是**运行时写入**（`DragunCracktonMap` 的两支 + `PlayerController.HandleCurrentRoomExtraData`
  的逐帧 lerp）。`MetalGearRatIntroDoer` 写 `Dungeon.OverrideAmbientColor` 那一支仍未覆盖。
- wrapper analyzer 仍有一项既有红：`intro/B particleMax>0`（#92 原有缺口，修前同红），
  故 `issueClosureEligible=False`。

## 未做（明确记录）

`TryApplyDragunIntroFrame` 的**失败语义**仍是整帧全有或全无。本轮只是把"必然歧义"变成"能选中"，
没有改"解析失败就丢整帧"。真要改（逐部件失败、屏幕记录永远应用）会动
`test_dragun_intro_transport` 围着转的既有契约，需要单独设计与单独取证，本票不做。

## 清理

| 范围 | 清理前 | 清理后 | 删除 |
|---|---|---|---|
| `build/goal-20261030/issue318/`（本段） | 174,857,266 B | 2,262,068 B | 172,595,198 B |
| `build/` 本轮生成的可再生测试产物 | — | — | 22,813,178 B（32 个目录） |
| **#318 累计**（三段） | — | 2,262,068 B | **1,250,270,174 B** |

保留（2,262,068 B）：修前基线 `150541`、修后 `155438` 与 `155849` 各自五项结果文件
（`result.json` + `music-audit.json` + 两端 `player.log` + `analysis/summary.json|.csv`）
与 `cleanup-20261030.json`。删除的是每轮整份 `BepInEx/` 拷贝、帧表/截图/`experience-*`
报告、以及被取代的轮次（含两次 `INVALID(runner-exception)`）。
`local/` 未改动，不涉及 `tools/prune_local.ps1`。
