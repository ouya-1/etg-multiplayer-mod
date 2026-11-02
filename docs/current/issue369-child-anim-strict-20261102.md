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

按 `tests/RealPlayEnemyChildAnimator` 自己的 `[enemy-child] obs` 行做配对，键是
**`(实体 id, slot, seq)` 三元组全等**——seq 是产品自己给每条子动画器记录的序号，
不是时间戳，所以这是同一条记录的严格配对，不涉及 ±N 窗口。

分析脚本 `.claude/goal-20261102-d4/checks/pair_child_anim_r1.py`（只读日志）。

**本次未使用 WINDOW**：本轮结论全部来自同 seq 直读，没有跨序号配对，因此不登记 N/T。

### 总体

| 项 | 值 |
|---|---|
| 主机 obs 行 | 164,374（去重后 12,009 条唯一 seq） |
| 客机 obs 行 | 184,056（去重后 11,528 条） |
| 共同 seq | 11,492 |
| clip 名一致 | **11,492 / 11,492** |
| frame 差 ≤2 | **11,488 / 11,492** |

### 逐子项

| 票 | 实体 | 配对 | clip 一致 | frame ≤2 | 判定 |
|---|---|---|---|---|---|
| #132 BulletmanTitan ×3 | 87/88/89 | 114/126/126 | 全 | 全 | 达标 |
| #137 AngryBook_Tablet | 78 | 59 | 全 | 全 | 达标 |
| #147 Chancebulon | 74 | 56 | 全 | 全 | 达标 |
| #148 Mimic 木/银/绿 ×3 | 84/85/86 | 769 | 全 | 全 | 达标 |
| #150 Mimic 红/黑/鼠 ×3 | 64/65/66 | 117/118/58 | 全 | 全 | 达标 |
| #153 PedestalMimic | 67 | 56 | 全 | 全 | 达标 |
| #161 Spectre | 69 | 116 | 全 | 全 | 达标（见下注） |
| #164 GripMaster | 80 | 126 | 全 | 全 | 达标 |
| #167 DisplacerBeast | 81；dense 67/68 | 55；68/64 | 全 | 53；67/63 | **4 处超出** |
| #176 Cultist_Kaliber | 60 | 59 | 全 | 全 | 达标 |
| #188 BulletShark 小/大 | 70/72 | 58/69 | 全 | 全 | 达标 |
| （已勾）#134 Candle_Bulletman | 77 | 59 | 全 | 57 | 2 处超出（不影响，票已勾） |
| #156 WallMimic | dense 65 | 152 | 全 | 全 | **达标** |

## 第二窗：dense 名单（WallMimic + DisplacerBeast）

`build/real-play-20261102-roster369-dense-r1`，`tests/fixtures/enemy-roster/roster-369-dense.tsv`
（11 具，条目自带 `dwell=40`），`status=PASS`、`spawned=11 missing=0`。

| 项 | 值 |
|---|---|
| 共同 seq | 4,827 |
| clip 名一致 | **4,827 / 4,827** |
| frame 差 ≤2 | **4,825 / 4,827** |

- **#156 WallMimic**（实体 65，两槽位 `vfx#0` / `vfx#0/spit vfx#0`）：**152/152/152 全达标**；
- **#167 DisplacerBeast**（实体 67/68）：各 1 处回绕超出（`host=5/client=0`、`host=0/client=3`）。

跨两窗 #167 合计 **187 对，4 处超出**（97.9% 达标）。没有第三轮可跑——两轮独立窗口给出同一形状的
回绕点读数，说明这是该剪辑的固有采样位相，不是偶发丢帧。

## 两处 / 四处超出的性质

`frameMismatchSamples` 全部是 `host frame=0` vs `client frame=3` 或 `5`：

```text
[81, 0, 9382]  host=0 client=3
[81, 0, 9420]  host=0 client=3
[77, 0, 7763]  host=0 client=5
[77, 0, 7813]  host=0 client=5
（dense）
[68, 0, 4010]  host=5 client=0
[67, 0, 3937]  host=0 client=3
```

实体 81（DisplacerBeast）该槽位的剪辑只有 5 帧（实测 frame 取值 0/1/2/3），
主机在 seq 9382 把 frame 记成 0，客机收同一条 seq 时已推进到 3 —— 这是**循环剪辑回绕点**
两端的采样位相不同，不是客机相位缺失、也不是超时。

**已排除“资源不同”这个解释**：两端 `clipinfo` 对同一 guid/槽位给出逐字相同的定义——

```
host   clipinfo guid=45192ff6 slot=0 clip=idle_west_tentacle frames=4 fps=5 wrap=Loop loopStart=0 sids=124,144,267,113 seq=9166
client clipinfo guid=45192ff6 slot=0 clip=idle_west_tentacle frames=4 fps=5 wrap=Loop loopStart=0 sids=124,144,267,113 seq=9166
```

`obs` 行里的 `sid` 差异（host 124 / client 113）就是这条 `sids` 序列的第 0 帧与第 3 帧，
两端读的是同一条剪辑的不同帧，不是两个不同资源。所以这是**真实的帧相位差**，不是采样伪差。

按票面「客机在主机进入该相位后 30 帧或 500 ms 内播放同一子物体 clip、frame 差不超过 2」
的严格口径，这 4 处不满足（票面无回绕豁免）。**如实记，不勾 #167。**

## #161 的一处口径差异

票面写「共 4 个独立子动画」，实测 prefab 槽位表是
`slots=2 paths=Spectre%20Copy#0|Spectre%20Copy#1`（`[enemy-child] table guid=56f5a0f2`）。
116 对严格同 seq 的 clip 与 frame 全部达标，但**实际槽位是 2 个，不是票面写的 4 个**。
本票按实测 2 个槽位满足判据记，票面数字与资源的差异原样保留，未改票面资源描述。

## 判定

- 11 个子项（#132/#137/#147/#148/#150/#153/#156/#161/#164/#176/#188）全部判据在
  **STRICT 同 seq** 下成立，已勾选。票面 **22/23**。
- #167 DisplacerBeast 跨两窗 187 对里有 4 处 frame 超出，按严格口径**不勾**，票面保持 open。
- 剩余工作：确认这 4 处是产品重放该推进未推进，还是票面「frame 差」在循环回绕点需要一个明确口径。
  两者都要先说清楚再改，不用窗口把 4 处盖过去。
