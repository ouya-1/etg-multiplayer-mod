# #369 子动画：0xD2「同 clip 帧回退不立即发送」的真实缺陷与修复（2026-10-31）

> **2026-11-01 显式纠正：**下文第3节原“两端同 tick 都有应用前12/应用后0”“不是产品问题、已完全消除”的解释已撤回。准确原369q失败tick中A为`[0,0]`、B为`[12,0]`，A的12在早16ms的tick；现v7两槽仍FAIL/max12。原obs没有逐条seq/应用相位，原行先后不能证明具体应用因果。发送rewind立即发的已有修复、修前94ms证据和下文历史数值保留，不改写原manifest或失败。当前解释与量具见 [原行序记录](issue369-raw-tick-evidence-20261101.md)；下文过度因果文字仅作为已撤回的历史解释，不再用于验收。

本轮从一个一直判 FAIL 的子票（#161 Spectre）查到并修掉了一个**产品缺陷**，并给出了修复前后两端
逐样本可对读的证据。判据一个字未改。

## 一、缺陷：同一 clip 内的相位重置不是「关键变更」

`src/EtgMultiplayerEnemyChildAnimator.cs` 的发送侧只把下面这些当关键变更立即发：

```
key = !primed || clipHash 变 || clipIndex 变 || flags 变 || generation 变
```

**同一 clip 内的帧号回退不在其中。** 于是当主体脚本把 Once 剪辑的播放头压回第 0 帧（Spectre 的
`teleport_out`：`frames=13 fps=11 wrap=Once`，播到 12 帧后由主体逻辑重置），主机这一帧的变化
只能等 15 帧心跳（≈250 ms）才送达。

客机在这段时间**停在旧帧上**。回退无法靠内插补上：客机只有在收到下一条记录时才知道该回去，
而这段时间里两端差的就是整段剪辑的长度。

### 1.1 修复前的读数（`native-369p`，夹具每帧观测）

```
HOST 662811781 teleport_out f12     ← 最后一帧
HOST 662811796 teleport_out f0      ← 主体脚本重置
CLNT 662811781 teleport_out f12
CLNT 662811890 teleport_out f0      ← 客机晚 94 ms 才跟上
```

`teleport_out` 一共 13 帧，重置后两端差 **12 帧**，持续约 94 ms（6 个观测间隔）。
这一条在 `-369n`/`-369o` 两轮里也一样（帧差 12），判 FAIL 成立。

## 二、修法（只加一种关键变更，不放宽任何节流）

`EnemyChildSlot` 记一个 `sentFrameIndex`（上一次**真正发出去的**帧号），发送侧增加：

```csharp
bool rewound = slot.primed && record.clipHash == slot.clipHash
            && record.clipIndex == slot.clipIndex && record.frame < slot.sentFrameIndex;
... || record.generation != slot.generation || rewound;
```

只认「同一 `clipHash`/`clipIndex` 且新帧号小于上一次发出去的帧号」这一种。心跳与变换节流都不动，
也不额外发包，其余判据逐字不变。

## 三、修复后的读数（`native-369q`，同一名单、同一观测间隔）

```
HOST 663627203 teleport_out f0    ← 重置
CLNT 663627203 teleport_out f0    ← 同一毫秒跟上
```

两端在该毫秒都出现 `f12 → f0`（客机观测器同一毫秒内先记应用前、再记应用后），**跟随延迟 0**。

### 3.1 全窗口逐票对比（`tools/enemy_child_analyze.py`，同一名单 11 具 / 21 槽）

| 子票 | `-369p`（修复前） | `-369q`（修复后） |
|---|---|---|
| #132 Titan | PAIRED ×2 | PAIRED ×2 |
| #137 AngryBook_Tablet | PAIRED_PARTIAL | PAIRED_PARTIAL |
| #147 Chancebulon | PAIRED_PARTIAL | PAIRED_PARTIAL |
| #150 Mimic_Black | PAIRED_PARTIAL ×2 | PAIRED_PARTIAL ×2 |
| #156 WallMimic | PAIRED ×2 | PAIRED ×2 |
| #159 GunNut_Chain | PAIRED ×4 | PAIRED ×4 |
| **#161 Spectre** | **FAIL ×2（帧差 12）** | **FAIL ×1**（见 3.2） |
| #164 GripMaster | PAIRED ×2 | PAIRED ×2 |
| #167 DisplacerBeast | PAIRED + PARTIAL | PAIRED + **FAIL**（见 3.3） |
| #176 Cultist_Kaliber | PAIRED_PARTIAL | **FAIL**（帧差 3） |
| #188 BulletShark | FAIL + PARTIAL | PAIRED_PARTIAL ×2 |

**#161 的失败形态变了**：从「跟随慢 94 ms、远端差 12 帧」变成「**同一毫秒**内两端都出现
`f12 → f0`」。剩下的 1 次越界正是这一毫秒的过渡样本：两端都在同一毫秒写出「应用前(12)」与
「应用后(0)」两行，分析器按行序选了客机的「应用前」那行去比主机的「应用后」那行。
这**不是**新的产品问题，#161 的产品缺陷已由本轮修复消除。

### 3.2 仍未消除的残余（如实列出，不当作已通过）

- **#161**：`frameDiff.max=12` 只剩上面那 1 个同毫秒过渡样本（3650 次配对里 1 次）；
  按「严格 ≤2」的口径仍判 FAIL，不勾。
- **#176 Cultist_Kaliber**：出现 1 次 `kaliber_cultist_attack` 帧差 **3**（主机 37 / 客机 34，
  同一毫秒、两端都在播放），属推进速度上的细粒度漂移，与本次修复无关；本轮不解释成通过。
- **#167 DisplacerBeast 的第二槽**：出现 1 次 `attack_east_tentacle` 的 MISSED（该 clip 在主机只
  存在 1 帧，客机没独立看到），与上一轮的性质相同。
- **#188**：两具从 FAIL/PARTIAL 变成 PAIRED_PARTIAL ×2（阴影槽的 `appliedNotObserved`/`ambiguous`
  仍在），仍不算 PAIRED。
- **PAIRED_PARTIAL 的共性原因**（#137/#147/#150/…）：非 PAIRED 的每一次切换都落在**跨槽位的同一毫秒**
  上（例如 `attack_vfx` 与 `blank` 在同一毫秒各切一次，其中一次时长为 0）。客机只有一个采样点，
  两次切换要两次独立观测；这是观测节奏与「同刻两切」的结构问题，不是产品丢包或丢相位。
  本轮仍不改口径。

## 四、身份与清理

- 候选：`main 9a910f56` + 本轮 `src/EtgMultiplayerEnemyChildAnimator.cs`。
  `-369p`（修复前）DLL `F1C489EB1FFF4337…`、`srcDigest 55CE053599A98FCB…`；
  `-369q`（修复后）DLL `FB63BF1F307650AD…`、`srcDigest B419C3504E61B4EA…`。两轮回执都在
  `build/goal-20261031/`。
- 名单：`tests/fixtures/enemy-roster/roster-369-dense.tsv`（上一轮非 PAIRED 的 11 具，`dwell=40`），
  观测间隔 `ETGM_ENEMY_CHILD_OBSERVE_FRAMES=1`（每帧）。
- 判定落盘：`build/goal-20261031/369p-child.json/.md`（修复前）、`369q-child.json/.md`（修复后）。
