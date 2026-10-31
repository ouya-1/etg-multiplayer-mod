# #369 剩余子票收口（2026-10-31 第二轮 `native-369o`）：13 具 22 槽，勾 7 张、Spectre 判 FAIL

票面共同判据：#369 正文「客机子动画 clip 与主机一致，切换延迟 ≤ 30 帧或 500 ms、帧差 ≤ 2；根 0x10 不计」。

## 一、跑了什么

名单 `tests/fixtures/enemy-roster/roster-369-rest.tsv` —— #369 自己 `child-inventory-369.json` 里
`children` 非空、且上一轮没有覆盖的 13 个 GUID（#124 #132×3 #134 #137 #140 #141 #147 #161 #168
#208 #211；#159 GunNut_Chain 一并带上做回归）。两端同机、`-Floors 1 -Seconds 300`、停留 30 s：

```
native370g.py native-369o tests/fixtures/enemy-roster/roster-369-rest.tsv \
  ETGM_ENEMY_CHILD_TRACE=1,ETGM_ENEMY_CHILD_OBSERVE_FRAMES=2
```

候选 `main a8eea8d6` + 夹具改动；DLL `61196209…`；产品 `src/` 未改。回执
`build/goal-20261031/native-369o-execution.json`（exit=0，前后输入校验均 True）。

## 二、逐槽（22 槽：16 PAIRED / 4 PAIRED_PARTIAL / **2 FAIL**）

| 子票 | 具 | 槽路径 | 切换 | 延迟 max | 帧差 max | mismatch | missed | 判定 |
|---|---|---|---|---|---|---|---|---|
| #124 | BulletShotgunExecutionerMan | `vfx#0` | 8 | 78 ms | 2 | 0 | 0 | **PAIRED** |
| #132 | BulletmanTitan_Boss | `vfx#0`、`vfx#0/shadow#0` | 2 / 2 | 15 ms | 1 / 0 | 0 | 0 | **PAIRED** ×2 |
| #132 | BulletmanTitan | `vfx#0`、`vfx#0/vfx#0` | 3 / 3 | 0 | 1 | 0 | 0 | PAIRED_PARTIAL ×2 |
| #132 | BulletgalTitan_Boss | `vfx#0`、`vfx#0/shadow#0` | 2 / 2 | 16 ms | 1 | 0 | 0 | **PAIRED** ×2 |
| #134 | Candle_Bulletman | `vfx#0` | 2 | 0 | 2 | 0 | 0 | **PAIRED** |
| #137 | AngryBook_Tablet | `vfx#0` | 12 | 16 ms | 1 | 0 | 0 | PAIRED_PARTIAL |
| #140 | Bullat_Gargoyle | `vfx#0` | 10 | 16 ms | 2 | 0 | 0 | **PAIRED** |
| #141 | Bloodbulon | `shadow#0` | 3 | 15 ms | 1 | 0 | 0 | **PAIRED** |
| #147 | Chancebulon | `vfx#0` | 13 | 31 ms | 1 | 0 | 0 | PAIRED_PARTIAL |
| #159 | GunNut_Chain（回归） | `vfx#0`、`bullet limbs#0` ×2 具 | 2 | — | 0 | 0 | 0 | **PAIRED** ×4 |
| **#161** | **Spectre** | `Spectre Copy#0`、`Spectre Copy#1` | 9 / 9 | 16 ms | **12** | 0 | 0 | **FAIL** ×2 |
| #168 | PhaseSpider | `thorax#0`、`thorax#0/vfx#0` | 27 / 16 | 78 ms | 2 | 0 | 0 | **PAIRED** ×2 |
| #208 | Musketball_Man | `vfx#0` | 13 | 16 ms | 1 | 0 | 0 | **PAIRED** |
| #211 | MineFlayer_Claymore | `vfx ring#0` | 1 | — | 2 | 0 | 0 | **PAIRED** |

`tx→rx`：210 条，median 0 / p95 16 / **max 79 ms**，全部 ≤ 500 ms。

## 三、Spectre 的 FAIL 是什么

两个槽各 1811 次配对里 **1809 次帧差 ≤2**，越界的只有 2 次：
`clip=teleport_out`，主机 `frame=0`、客机 `frame=12`、同一毫秒（`652260953` / `652260968`）。

读数（两端原始 `obs` 行）：

```
HOST 652258500 teleport_out f12 sid=14
HOST 652260937 teleport_out f0  sid=50     ← 回绕到第 0 帧，停滞 156 ms
CLNT 652258500 teleport_out f12 sid=14
CLNT 652260984 teleport_out f0  sid=50     ← 客机在回绕后 47 ms 才跟上
```

`teleport_out` 的 `clipinfo` 是 `frames=13 wrap=Once`，所以第 12 帧不会自己回到 0 —— 主机那次
是**主体脚本自己把相位重置成 0**，客机在它之后 47 ms 才对上。在那一小段里客机比主机多走了 12 帧。

**判 FAIL 成立，不降判据**：票面要求「frame 差不超过 2」，1811 里 2 次不满足就是不满足。
这一条不写成「几乎通过」，也不写成「通道没覆盖」——通道到了（`delayMs` 最大 16 ms），
是相位重置的跟随慢了约 3 个观测间隔。#161 本轮**不勾**，理由写进 Issue。

## 四、勾选

**勾 7 张**：**#124、#134、#140、#141、#168、#208、#211** —— 它们名下的每一个槽都是 PAIRED。

**不勾 6 张**（原因都不是「没观测」）：

- **#132 Titan 三资源**：`BulletmanTitan` 的两个槽是 PAIRED_PARTIAL（另两个变体 4 槽 PAIRED）；
  票面主体是这三资源这一组，不靠其中两个变体勾。
- **#137 AngryBook_Tablet**、**#147 Chancebulon**：各自唯一的槽是 PAIRED_PARTIAL。
- **#161 Spectre**：FAIL（见第三节）。
- #150 / #156 / #164 / #167 / #176 / #188 本轮没覆盖或仍是 PAIRED_PARTIAL，见第五节。
- #159 GunNut_Chain 本轮只是回归，上一轮已勾。

## 五、这张票还剩下的

本轮之后 #369 的 23 张子票里仍是 open 的：#132（局部）、#137、#147、#148、#150、#153、#156、
#161、#164、#167、#176、#183（已勾但保留死亡段）、#186（已勾）、#188。它们卡在三种不同的原因上：

1. **PAIRED_PARTIAL**（#132 Titan、#137、#147、#150 黑、#156、#164、#167、#176、#188 小）——
   客机收到并播放了记录，但在自己的逐帧观测里没独立看到那一段。要么调高客机观测频率，
   要么接受它作为「残差」，这需要票面决定，不由我单方面改口径。
2. **无实现**（#148 及 #149）：`GunHandController` 的枪/手没有任何通道（见
   `issue370-death-stage-20261031.md` 第 5 节的 `ROSTER-ATTACH` 读数）。
3. **FAIL**（#161）：见第三节。

## 六、归档与清理

- 两端 `ROSTER-*` 与两端 `[enemy-child]` 归档到 `build/goal-20261031/issue369-native/`，
  逐文件 SHA256 在 `issue369o-archive.json`。
- 退役 `build/native-369o` 原目录（判定结果已落盘 `369o-child.json/.md`），
  清理前后占用见 `cleanup-369-round2.json`。

## 七、身份

源码 `main a8eea8d6` + 夹具改动；DLL `611962092A74DD15…`；名单 `roster-369-rest.tsv`；
分析器 `tools/enemy_child_analyze.py`（未改）。
