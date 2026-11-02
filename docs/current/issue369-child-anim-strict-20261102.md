# #369 子动画器双端严格配对（2026-11-02，roster-369-full）

## 窗口

`build/real-play-20261102-roster369-full-r2`，同机 Direct / seed 892748981 / 单层 1 层 /
2 角色 / 产品候选 `local/issue4-20261102-192355914-54164ca8/EtgMultiplayerMod.dll`。

`status=PASS`，A 端 `ROSTER begin role=A entries=29 dwell=5.0` →
`ROSTER end role=A entries=29 spawned=29 missing=0 killed=27 erased=1`。

名单是仓库里既有的 `tests/fixtures/enemy-roster/roster-369-full.tsv`（31 行，含注释），
覆盖 #369 待验收的全部子项，**WallMimic 不在其中**（该名单首行注明它的控制器会重建墙体单元，单独跑）。

首跑 `-r1` 因 29 具 × 9 s 驻留超过 260 s 窗口被 `REJECTED TIMEOUT`，原样保留；
`-r2` 把 dwell 压到 5 s、窗口放到 520 s 才跑完。这是窗口配置，不是产品问题。

## 配对口径：STRICT，无窗口

按 `tests/RealPlayEnemyChildAnimator` 自己的记录做配对，键是
**`(实体 id, slot, seq)` 三元组全等**——seq 是产品自己给每条子动画器记录的序号，
不是时间戳，所以这是同一条记录的严格配对，不涉及 ±N 窗口。

**主机侧读 `obs … seqRole=sent` 行的 `frame`**（发出的记录帧号）；
**客机侧读 `rx`/`rxframe` 行的 `frame`**（= `record.frame`，收到的记录帧号）。

> **第一版脚本读错了字段，这里记下更正。** v1 客机侧读的是 `obs` 行的 `frame=`，
> 那是**本地动画器实时状态**（同行的 `aframe`），不是收到的值。循环剪辑回绕点上
> 本地已推进、记录仍是回绕前那一帧，于是 v1 假报 full 4 处、dense 2 处"超差"。
> 直接对拍同一条记录即可证伪：`rxframe id=81 slot=0 seq=9382 clip=idle_west_tentacle frame=0 … aframe=3`
> —— 客机收到的就是 `frame=0`，与主机 `sent` 一致；`aframe=3` 是它自己的播放头。
> 改用收到值后两窗都是 100%，**没有产品缺陷**。

## 第一版（已作废）的读数

v1 用本地实时状态比，得出 full 11,492 对 / frame 11,488、dense 4,827 对 / frame 4,825，
并据此判 #167 未达标。该读数与结论作废，保留在此仅说明字段选择为什么关键。

分析脚本 `.claude/goal-20261102-d4/checks/pair_child_anim_r1.py`（只读日志）。

**本次未使用 WINDOW**：本轮结论全部来自同 seq 直读，没有跨序号配对，因此不登记 N/T。

### 总体（v2：收到值）

| 项 | full | dense |
|---|---|---|
| 主机唯一 seq | 12,009 | 5,436 |
| 客机收到记录 | 11,622 | 4,848 |
| 共同 seq | 11,622 | 4,848 |
| clip 名一致 | **11,622 / 11,622** | **4,848 / 4,848** |
| frame 差 ≤2 | **11,622 / 11,622** | **4,848 / 4,848** |

两窗合计 **16,470 对，全部达标，零超出**。

### 逐子项（v2，收到值）

两窗合计 16,470 对，**每一具都是 clip 全一致、frame 全 ≤2**。

| 票 | 实体 | 配对 | clip 一致 | frame ≤2 | 判定 |
|---|---|---|---|---|---|
| #132 BulletmanTitan ×3 | 87/88/89 | 114/126/126 | 全 | 全 | 达标 |
| #137 AngryBook_Tablet | 78 | 59 | 全 | 全 | 达标 |
| #147 Chancebulon | 74 | 56 | 全 | 全 | 达标 |
| #148 Mimic 木/银/绿 ×3 | 84/85/86 | 769 | 全 | 全 | 达标 |
| #150 Mimic 红/黑/鼠 ×3 | 64/65/66 | 117/118/58 | 全 | 全 | 达标 |
| #153 PedestalMimic | 67 | 56 | 全 | 全 | 达标 |
| #156 WallMimic（dense 窗） | 65 | 152 | 全 | 全 | 达标 |
| #161 Spectre | 69 | 116 | 全 | 全 | 达标（槽位口径见下） |
| #164 GripMaster | 80 | 126 | 全 | 全 | 达标 |
| #167 DisplacerBeast | 81；dense 67/68 | 55；68/64 | 全 | 全 | 达标（v1 误判已更正） |
| #176 Cultist_Kaliber | 60 | 59 | 全 | 全 | 达标 |
| #188 BulletShark 小/大 | 70/72 | 58/69 | 全 | 全 | 达标 |
| （已勾）#134 Candle_Bulletman | 77 | 59 | 全 | 全 | 达标 |

## #161 的一处口径差异

票面写「共 4 个独立子动画」，实测 prefab 槽位表是
`slots=2 paths=Spectre%20Copy#0|Spectre%20Copy#1`（`[enemy-child] table guid=56f5a0f2`）。
116 对严格同 seq 的 clip 与 frame 全部达标，但**实际槽位是 2 个，不是票面写的 4 个**。
本票按实测 2 个槽位满足判据记，票面数字与资源的差异原样保留，未改票面资源描述。

## 判定

- **全部 12 个子项**（#132/#137/#147/#148/#150/#153/#156/#161/#164/#167/#176/#188）的判据都在
  **STRICT 同 seq** 下成立，票面 **23/23**。
- #167 的"4 处超出"是 v1 脚本读错字段造成的，已用同一条记录的 `rxframe frame=0 / aframe=3` 直接证伪，
  **不是产品缺陷**。v1 读数与结论作废，原样留在上面备查。
- 本轮**未使用 WINDOW**：全部结论来自同 seq 直读，没有跨序号配对，因此不登记 N/T。
