# #617 w3 预登记（写下时未跑）

2026-11-10，关联 [#617](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/617)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

本页在**跑窗口之前**写死本轮要判的子项、读数来源与判据，跑完不改。

## 一、w2 留下的三条缺证与它们的成因

| # | w2 缺证 | w3 怎么补 |
|---|---|---|
| ① | 入场段的 `FlagDoorVisible`/`FlagEyeValid` 没采到 | 夹具量具改为**按位累积** `flagsMask`，并把 `eyeValid`/`eyeClip>=0` 分开计数（w2 的 `maxFlags` 是数值取大，判不了位） |
| ② | `KindBlockerSealed(3)` 未到达，不知是漏发还是同帧被覆盖 | 主机侧新增 `DOORLORD-TX publishKindMask`，只在该项目发布点累加 |
| ③ | 没有 `intro-start`/`intro-end` 两端真门像素对照 | 夹具 `SampleDoorLordPresentation` 已挂在 `intro-start`/`intro-end` 相位采样点，w3 取这两张截图 |

## 二、本轮判据（跑之前写死）

### ① Eye Fire 子项（票面第 3 项内）

- **判据 A**：客机 `DOORLORD-VERDICT` 的 `eyeValid > 0` **且** `eyeClipSeen >= 0`。
  含义：客机确实收到过带 `FlagEyeValid(4)` 的帧，并且该帧携带合法 clip id。
- **判据 B**：客机 `flagsMask` 按位含 `FlagDoorVisible(2)`。
  含义：入场段确实有帧报告门 seal renderer 可见。
- 两条都要成立才把 Eye Fire 子项记作「已证」。只成立一条 = 缺证。
- **不看** `maxFlags`（w2 已证它非按位累积，不可用于判位）。

### ② KindBlockerSealed

- 读主机 `DOORLORD-TX publishKindMask`。
- 若 `publishKindMask` 含 bit 3 而客机 `kindMask` 不含 ⇒ 判定为**同帧覆盖导致的采样丢失**，
  不判产品缺口。
- 若主机 `publishKindMask` 也不含 bit 3 ⇒ 判定主机确实没发，作为**产品缺口**记录
  （是否缺陷另说，需看原生是否本就只在 EndIntro 里 Seal 一次）。

### ③ 门像素对照

- 取 `intro-start.png` 与 `intro-end.png` 两端各一张，逐像素比较**房间区域**。
- 本项**时间不敏感**（门是否被替换、seal 显隐是稳定属性），允许窗口配对。
- 预登记 `N=2, T=100 ms`：入场段两端采样间隔实测为 A≈20 ms / B≈61 ms（m24 同源夹具），
  `T=100 ms` 覆盖 B 侧 1.6 个采样间隔，`N=2` 覆盖同帧差。
- 判据：房间区域 `≤10` 级差比例 ≥ 95% **且** `>64` 级差比例 ≤ 2%。
  未达即记缺证，不改判据。

## 三、窗口与边界

- 窗口目录 `build/native-617-w3-20261110`，`Seconds=900`、`TimeoutSeconds=1500`。
- 候选 DLL 由 `tools/build_review_candidate.ps1 -Target Product -RetainCandidate`
  在**当前 HEAD**（本预登记提交后）编译，逐字节核对后再跑。
- 单机双进程、100 血夹具、电梯直达第 2 层；**不是**异地四人、不是正常难度。
- 若窗口没跑起来或 `problem` 非 `-`，本页判据作废，另开一轮预登记。

## 四、不做的事

- 不改判据、不补造读数、不把 w2 的 FAIL/缺证改写成 PASS。
- 不因本窗结果修改产品行为（除非出现可复现的真实缺陷，那另开一票或在本票记录后单改）。
