# V2-BAND-284-B1：holdFrames run-to-run 分布重设（epoch1 6-run 冻结记录）

- 票：#284（open）；lane：minilead-284-b1（attempt b1）；共享任务：task-29（rev2，owner=本 lane）；sisyphus 2026-10-23 裁决：**选 A，冻结 6-run v2**，9-run 只作扩样候选。
- 记录（冻结候选）：`build/lane-284-b1/holdframes-baseline-20261023-v2.json` = **fb23795a9f22107314bb02698e48f658e9d8921eca1052a4427586852eaa7e2c / 30,923 B**。
- 新带：**A 侧 holdFrames = [347, 399]**（k=1.5；n=6 run / 48 值；epoch1）。
- 配套：`stats.json` = **8c2fc03c464f7badf1548407f5252522c2e7a249086f5d2c8571576fdacba737 / 14,294 B**；`plan.md` = **1f10e7e9…/10,700 B**（sisyphus 引用的冻结计划，本文件不改 plan）。
- epoch 口径：lane 基线 **epoch=3**（54EB31AA…/4,356,608 B、wire 139）；样本 **epoch=1（Rev138）**；**epoch3 带 = UNCOVERED(no-epoch3-samples)**；禁止跨 epoch 比较。
- 票面/ pin：**atlas 写 #284 票面；本 lane 不写票、不改 pin**；a0/a1 旧记录与 pin 原样保留，v2 为**附加记录**，不回写 #284 pin。
- 本 lane 全程：未 native、未构建产品、未改 src/tests/*.ps1、未 push/merge；产物仅 build/lane-284-b1/。

## 1. 范围

按 task-29/sisyphus ②：把 #284 的容差记录从「单批 3 run 池化」重设为「epoch1 三批 6 run 的 run-to-run 分布」，用**跑前冻结公式**派生新带；旧 a0/a1 记录保留为历史。离线完成，不跑 native。

## 2. 样本（6 run，epoch1）

| run | stratum | head | product SHA256 | 源（路径 / SHA256） | 收据（路径 / SHA256） | case 状态 | A 侧样本 | 8 值 |
|---|---|---|---|---|---|---|---|---|
| R1 | S1 a0/#68 | 6775fe9 | 9C2A8FB0…0EC39 | build/lane-68-a1/evidence-68-r1/A/projectile-instance.json / 923a3b82…2099f76 | build/lane-68-a1/evidence-68-r1/result.json / f01c9207…8ac2 | PASS | 149/149，kept=validated=8 | 370,384,382,382,380,386,373,376 |
| 281-r1 | S2 a0/#281 | f9cb10c | 42E0FB68…C3BF | build/lane-281-a1/evidence-281/summary-r1-r2.json#native-281-r1.a.holdFrames / f24e53f2…71979 | build/lane-281-a1/native-281-r1/case-result.json / ad724621…26b06 | FAIL_NATIVE（仅 B 侧 wrapper 门） | 149/149，kept=validated=8 | 369,372,380,375,381,380,382,382 |
| 281-r2 | S2 a0/#281 | f9cb10c | 6B46B2DF…339F | 同上 #native-281-r2.a.holdFrames / f24e53f2…71979 | build/lane-281-a1/native-281-r2/case-result.json / f5171dbd…34eef | FAIL_NATIVE（同上） | 149/149，kept=validated=8 | 363,378,383,388,381,376,380,376 |
| a1-r1 | S3 a1 | c2b77c2 | 078D72B8…C78C6DD | build/lane-284-a1/a1/runs/r1-20261023-015744-laser-hold-perf/A-projectile-instance.json / 6ad18440…e1168 | 同 run result.json / 9b47d500…3e2e1e | NATIVE_OBSERVED_REVIEW_REQUIRED（childExit=0） | kept=validated=8；externalMonitoring UNCOVERED(marker-not-found)=仅诊断 | 379,372,378,374,380,374,364,368 |
| a1-r2 | S3 a1 | c2b77c2 | 078D72B8…C78C6DD | …/r2-20261023-020140-…/A-projectile-instance.json / 9caf0f7e…27e5 | 同 run result.json / 1a1b7221…78b2 | NATIVE_OBSERVED_REVIEW_REQUIRED | kept=validated=8 | 372,384,378,374,380,380,369,362 |
| a1-r3 | S3 a1 | c2b77c2 | 078D72B8…C78C6DD | …/r3-20261023-020345-…/A-projectile-instance.json / 14c04851…294ec | 同 run result.json / cce37f03…5204a | NATIVE_OBSERVED_REVIEW_REQUIRED | kept=validated=8 | 373,380,384,380,374,373,358,362 |

- 旧记录（只读、不改，SHA 回执见 G4）：a0 `holdframes-baseline-20261022.json` = 0a2fe739…；a1 `holdframes-baseline-20261023.json` = cff67506…。

## 3. 对照表与分层（task-29 ①；不同项不静默合并）

**6 run 全一致的核心字段**（逐 run 收据原字段）：case=metalgearrat-laser-hold；measurement=Performance；groups=8；seconds=90；frameRate=60；instance json=1237DD77…；cameraView=room；graphicsBackend=native；graphicsThreading=default；clockSource=product；networkProfile=Direct；generationScheduler=bounded；roleCount=2；differentCharacters=true；floors=2；combat=false；fullRun=false；projectileInstanceArena=true；actors=1；perActorAttacks=0；projectileCount=8；projectileObservation=Performance；captureEnv 全 null（ETGM_* 无覆盖）。

**不同项与处置**：

| 字段 | S1（#68 R1） | S2（#281 r1/r2） | S3（a1 r1–r3） | 处置 |
|---|---|---|---|---|
| probeProfile / captureProfile | Performance / Performance | Full / Full | Full / Full | 分层 S1；采集侧，不进 holdFrames 计数路径 |
| teammateCapture | off | on（默认） | on | 同上 |
| frameTiming | true | false | false | 同上 |
| product/installed SHA | 9C2A8FB0… | 42E0FB68…/6B46B2DF… | 078D72B8… | 分层（epoch1 内不同构建） |
| 场景身份 | 旧 fixture 6F5F7C4D…/wrapper A3415DC4… | 同 S1 | 新 fixture ab88c2cf…/wrapper 8c7acbcd… | 分层；计数块逐字相同（§4） |
| 显示设备 | DISPLAY1 | 未记录（推断默认） | DISPLAY2 | 标注；窗口分配 |
| tests 身份 | runner 0EB80619…/probe 7D3CB65F… | 同 S1 | runner 5049dc4f…/probe 224cedea… | 记录；计数块不变 |

配置证据（file:line）：
- S1：`build/lane-68-a1/run-68-r1.ps1:33`/`:42` 显式 `-ProbeProfile Performance`；runner 0EB80619 `:82`（Performance⇒teammate off）、`:83`（Performance⇒frameTiming true）。
- S2：`build/lane-281-a1/run-281-r1.ps1:14` 只传 ProductPath/Measurement/Groups/Seconds；wrapper A3415DC4 参数块 5 项（`tests/test_metalgearrat_laser_native.ps1:7-13`），runner argv（`:55-64`）不含 -ProbeProfile/-TeammateCapture/-FrameTiming；runner 0EB80619 默认 `ProbeProfile=Full`（`:46`）、`TeammateCapture=default`（`:59`）⇒ on（`:82`）、frameTiming=false（`:83`）——**推导值**，记录标注 inference。
- S3：`build/lane-284-a1/a1/runs/r1-…/result.json` 直录 probeProfile=Full、captureProfile=Full、teammateCapture=on、frameTiming=false。

## 4. 场景身份与计数不变性（task-29 ②③）

- 当前 main b34549d 的 5 个场景身份文件（G6 逐项 PASS）：
  - tests/MetalGearRatLaserInstance.cs = ab88c2cf2a76f744ae2e812c176ee9a8c0939ddc3d3278d7aac89209cc8a9eaf
  - tests/test_metalgearrat_laser_native.ps1 = 8c7acbcd2dff25a3ca261a28079b4326eee66bd0e0afea33b157ddd1398544dd
  - tests/projectile-instances/metalgearrat-laser-hold.json = 1237dd778a34b3e0535b544eab0e5093196d8f7e6971cd0236fe64f42e9721e7
  - tests/run_real_play_probe.ps1 = 5049dc4f8026f1a1bce1fc7274686821d4d0902fbd09ee19ca5abf082268a2ba
  - tests/RealPlayProbe.cs = 224cedeaa881f2f03817858d6ef9122cd58bde23d3b7f0642f18dd6338dc90eb
- a0 旧身份：fixture 6F5F7C4D713627127032D0008575FA3F70C7D086C45BF41810AB0322F7D741F2（`git show a8134ef:tests/MetalGearRatLaserInstance.cs`）、wrapper A3415DC4589CC9B2E713C697B88EB7521486A4BE16497EBD33A91F1EC001009A、instance json 1237DD77…（同 6 run）。
- 计数点：`tests/MetalGearRatLaserInstance.cs:1097` `metalGearRatLaserHoldFrames++`；`:1113` `current.holdFrames++`（同一 `if (firing > 0)` 块）。
- 0 行 diff：`git diff a8134ef..HEAD -- tests/MetalGearRatLaserInstance.cs | grep -E '^[-+].*(holdFrames|metalGearRatLaserHold)'` = **0 行**；旧 `:1035-1060` 与当前 `:1093-1118` 的计数块 `diff -u` **为空**；块 SHA256 均为 **d95c36cd9e5d155be7d6fcefc8bbb1fc54f935e71ee80f1f40fd4847c7b7dc0c**（G5 回执）。
- 结论：旧三批（S1/S2）与新三批（S3）的 holdFrames 计数语义逐字相同；差异只是行号平移与 #282/#283 的 add-only 代码 —— 允许作为同 epoch1 的 run-to-run 分布。

## 5. 统计与新带（stats.json）

- pooled（n=48）：min **358**、Q1 **372.75**、median **378**、Q3 **380.25**、IQR **7.5**、max **388**、mean **376.0625**、sd **6.7836**。
- **新带 [347,399]**：`ceil(358−1.5×7.5)=347`、`floor(388+1.5×7.5)=399`；宽 52；k=1.5 不变（只扩样，不换公式）。
- 与历史对照：a0 [354,397] → Δlow=−7/Δhigh=+2（非超集）；a1 [345,397] → Δlow=+2/Δhigh=+2；两旧带原样保留。
- 诊断：run 级方差分量 msb=52.4875、msw=45.247、τ²=0.9051、σ²=45.247、ICC=0.0196；a0/a1 批均值 378.2917/373.8333（Δ4.4583 = 0.657 sd）；带边界距观测 min/max 各 **11 帧** ⇒ 均匀移位 ≤11 帧不可检、≥12 帧起单值越界（诊断外推，未实测）。
- 敏感性（只报告，不改主带）：排除 #281（case-FAIL）→[346,398]/n=32；排除 #68（配置不同）→[346,400]/n=40；排除 a1-r1（monitoring UNCOVERED）→[346,400]/n=40；仅 a1→[345,397]；仅 a0→[354,397]。

## 6. 验证

- **LOO（run 级，k=1.5）**：留出 R1→[346,400]、281-r1→[348,398]、281-r2→[346,398]、a1-r1→[346,400]、a1-r2→[346,400]、a1-r3→[350,400]；**6/6 留出 run 的 8 值全部在带内（0 越界）**。
- **跨批回放**：a0 派生 [354,397] 覆盖 a1 24/24；a1 派生 [345,397] 覆盖 a0 24/24（0 越界）。
- **误判率诊断（外推，非实测）**：pooled sd 6.78，带边界距均值 4.284σ/3.381σ ⇒ 正态近似每值 ≈3.7e-4、每 run 8 值 ≈0.3%（按 2 批均值差给出的批级 sd≈2.23、df=1 膨胀后 ≈1.1%）；in-sample bootstrap 构造性为 0，**不作为误判率证据**（记录该方法的无效性）。
- 判定表不变：8/8 在带内且 A 侧 src/tests diff=0 ⇒ PASS；带外+diff=0 ⇒ UNCOVERED(基线抖动，不得改带)；带外+diff≠0 ⇒ FAIL；<3 run / 非 8 值 / epoch 不匹配 ⇒ UNCOVERED(记录不可用)。

## 7. 已知可扩样样本（UNCOVERED(sample-expansion-next-round)，不并入 v2）

sisyphus 裁决 A：9-run 属扩样，不在本 attempt 冻结。以下 3 个**有效 epoch1 A 样本**（instances status=NATIVE_OBSERVED_REVIEW_REQUIRED、149/149、kept=validated=8、head 均为 #254 祖先）已写入 v2 记录的 `sample_expansion` 字段，仅作下一轮候选：

| run | head | product | 源 / SHA256 | A 状态 | case 状态 | 8 值 |
|---|---|---|---|---|---|---|
| 281b | 24a17902 | 08D69B90… | build/lane-281b-a1/native-281b/native/A/projectile-instance.json / cd9f40fd…7c72c | NATIVE_OBSERVED_REVIEW_REQUIRED（149/149） | FAIL_NATIVE（pre-#287 wrapper tile 假红） | 368,379,383,375,375,368,363,362 |
| 282v-r2 | c2f9f4cd | E0D3ABE6… | build/lane-282v-a1/native-282-r2/native/A/projectile-instance.json / 83036b61…ec67 | NATIVE_OBSERVED_REVIEW_REQUIRED（149/149） | FAIL_NATIVE（pre-#287 wrapper tile 假红） | 374,380,374,386,376,382,382,386 |
| 286-r4 | 3af48403 | 86D91948… | build/lane-286-a1/native-286-r4/native/A/projectile-instance.json / 921aba20…0598 | NATIVE_OBSERVED_REVIEW_REQUIRED（149/149） | NATIVE_OBSERVED_REVIEW_REQUIRED | 376,376,376,373,371,384,368,372 |

- **9-run 试探带（exploratory only，不冻结、不用于 C6）**：[346,400]，n=72，min358/max388/Q1 372/Q3 380.25/IQR 8.25/mean 375.8333/sd 6.7009。
- **明确排除**：282-r1（head 24a17902，product E0D3ABE6…，源 build/lane-282-a1/native-282-r1/native/A/projectile-instance.json / 2e0b4dd0…17dc4，8 值 370,371,367,364,364,362,364,370）——A instance status=**FAIL_NATIVE**、childExit=1（native runner exited 1），**不是有效 A 样本，不计入任何分布**。

## 8. 离线门回执（G0–G7）

| 门 | 结果 | 证据 / 说明 |
|---|---|---|
| G0a 源 SHA+值 | **PASS** | 6 run 源文件存在、SHA256 与记录一致、8 值与记录相等 |
| G0b 独立复算 | **PASS** | n=48/min358/max388/IQR7.5/mean376.0625/sd6.7836/band[347,399]，与 stats.json 逐字段一致 |
| G1 record-frozen | **PASS** | `Test-HoldFramesRecordFrozen` Ok=True、band=[347,399]、k=1.5、N=48 |
| G2 analyzer | **PASS** | 6/6 exit0/PASS/outside=[]（4 个 receipt 实例 + #281 两个由 summary 值重建的实例） |
| G3 负控 | **PASS** | 5/5 拒绝：带篡改（band.Low=347≠346）、2 run 样本门、k=1.0、epoch=3、身份哈希错 |
| G4 旧记录 | **PASS** | a0=0a2fe739…、a1=cff67506…（SHA 未变） |
| G5 计数块 | **PASS** | holdFramesDiffLines=0、blockEqual=true、块 SHA d95c36cd…（旧/新相同） |
| G6 身份/epoch | **PASS** | 5 文件==main b34549d；sample_epoch=1、baseline_epoch=3、policy=UNCOVERED(no-epoch3-samples) |
| G7a 既有 tolerance 回归 | **PASS** | worktree 内 `tests/test_holdframes_tolerance.ps1` exit0、14/14（回执 5b233cb3…） |
| G7b 既有 analyzer 回归 | **BLOCKED(pre-existing-src-drift)** | worktree 内 `tests/test_holdframes_band_analyzer.ps1` 3/5：C1/C2 红，因 main 相对 analyzer 默认 BaseCommit c2b77c2 的 src 已变 **7 文件**（EtgMultiplayerAllocA1Pilot/Goop/GoopNativeAdapter/GoopWire/PlayerShotLease/PlayerShots/Protocol）⇒ embedded sourceDiff=true。**非本 lane 引起；不修他人用例**；回执 e552f252… |

- 门回执目录：`build/lane-284-b1/gates/20261023-064652-342/result.json`（SHA256 **41981b067adfa629b44562519182c3adefbd9515158e41fcaa0c6f9013f5c99e**）；G7 回执：`build/lane-284-b1/gates/regression-20261023-064512/`。
- 复算脚本：`build/lane-284-b1/recompute.ps1`（只读 helper 与源收据，输出仅写 build/lane-284-b1/）。

## 9. UNCOVERED（如实保留）

- U1 epoch3 带：UNCOVERED(no-epoch3-samples)；本 lane 不 native，需未来 ≥3 epoch3 run 另开窗。
- U2 n=6 run，不能估计 95/95 容差或显著性。
- U3 检测力 ≤11 帧不可检（诊断外推，未实测）。
- U4 S1/S2 采集侧配置差异无本 lane A/B 证明（分层记录；不进计数路径）。
- U5 a1-r1 externalMonitoring UNCOVERED(marker-not-found)（仅诊断；A 样本 8/8 有效）。
- U6 U-X 未闭合：尚无独立 run 使用 v2 带。
- U7 #281 case 级 FAIL_NATIVE 为 B 侧复制门；A 侧样本有效性依赖 149/149 + kept=validated=8，非产品通过。
- U8 身份 a0→a1 只在计数块证明 0 行改动；fixture 其余为 #282/#283 的 add-only 代码。
- U9 **UNCOVERED(sample-expansion-next-round)**：3 个有效 epoch1 额外样本（281b/282v-r2/286-r4）未并入 v2；9-run 试探带 [346,400] 未冻结；下一轮处理需 sisyphus 另裁。

## 10. 交付物 SHA 表

| 交付 | 路径 | SHA256 / 大小 |
|---|---|---|
| v2 冻结记录 | build/lane-284-b1/holdframes-baseline-20261023-v2.json | fb23795a9f22107314bb02698e48f658e9d8921eca1052a4427586852eaa7e2c / 30,915 B |
| 统计 | build/lane-284-b1/stats.json | 8c2fc03c464f7badf1548407f5252522c2e7a249086f5d2c8571576fdacba737 / 14,293 B |
| 计划（冻结） | build/lane-284-b1/plan.md | 1f10e7e907a8761c9d10568f9bc2c5b688b7234c993007ad9b32eb010966ac15 / 15,296 B |
| 离线门结果 | build/lane-284-b1/gates/20261023-064652-342/result.json | 41981b067adfa629b44562519182c3adefbd9515158e41fcaa0c6f9013f5c99e |
| G7 回执 | build/lane-284-b1/gates/regression-20261023-064512/ | tolerance 5b233cb3…；analyzer e552f252…；NOTE.md |
| 复算脚本 | build/lane-284-b1/recompute.ps1 | 38b0a75f41b00157dc8b0cc838693318e476627d86c05a60e12dcdc325a3e937 / 14,325 B |
| 身份 | build/lane-284-b1/identity.json | f409fe69ff5f7ff850dbce3516c75318b58320be436850e2c460d7c610c9b0c8 / 4,941 B |
| 说明 | build/lane-284-b1/v2-BAND.md | 本文件（SHA 见 lane-state 回执）|

## 11. 边界

未 native、未构建、未改 src/tests 脚本、未写票面、未 push/merge；docs/current 未改（需 sisyphus 批准）；tests/fixtures 的落位待 GO 后由 sisyphus/hephaestus 处理（本 lane 只交 build 候选）。
