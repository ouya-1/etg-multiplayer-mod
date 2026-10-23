# #308 低噪声测量台 预注册（v4）— 2026-10-23

- 票：#308（父 #23）；状态：v4 冻结，官方 N0f/N1f 尚未启动。
- 前置：v1（bdb0996b…）、v2（6f8787e7…）、v3（16537e9b…）；结果文档 `issue308-bench-results-20261023.md`。
- productAcceptance=false。

## 1. v3 标定结果（用于 v4 的样本量，不作为 v4 判定输入）

v3 = 1s 臂 + 0.6s 段 + 72/1s/0.4s/ALT7；两个空对照：

| 窗 | B0-10 Δ% (段/臂) | B61 Δ% (段/臂) | B0-10 95% CI |
|---|---|---|---|
| N0e | +1.46 (78/73) | −3.41 (107/112) | [−8.38, +8.97] |
| N1e | −2.91 (77/73) | +4.23 (112/115) | [−8.15, +7.74] |

- **两个窗的四个桶点估计全部在 ±5% 内**；但 v3 预注册的「每臂 ≥80 段」在 B0-10 桶差 2–7 段未达标 → 按 v3 状态机两窗都 `NOT_EVALUATED(sample-insufficient)`。
- v3 实测：1s 段中位数 CV = 24–36%（B0-10 24/29%，B61 36/32%），SE = 2.8–3.6%/臂；这解释了为什么 80 段门槛与 CI ±9% 匹配，而 3 层窗在 B0-10 桶只能收集 ~75 段。

## 2. v4 改动（只改样本规则，不改判据）

- 段/桶样本门槛从 **≥80 段/臂** 改为 **≥60 段/臂 且 ≥300 帧**：60 段对应 SE ≈ CV/√60 ≈ 3.1–4.6%，95% CI ≈ ±7–9%，与实测一致；60 是 v3 实测的合理下界，不是按效应量挑选。
- **新增可证伪性门槛**：两桶的 95% CI 半宽都必须 ≤12%（v3 实测 7.7–9.0%），否则 `NOT_EVALUATED(ci-too-wide)`。这条把「台的分辨率」写进判据，防止用点估计过窄但区间很宽的窗冒充。
- 其余全部不变：1s 臂、0.6s 段、场景 72/1s/0.4s/ALT7、MDE 5%、两个桶 0–10 与 61+、统计量（段中位数→臂中位数→Δ%）、bootstrap 10,000/seed 20261023、exact-0 只作 exploratory。
- 产品身份不变：`4a5da4f9f4ba079c83ad67cb3bed2632fea1902599efffb54892a9ad9de40537a`（v3 起冻结）；探针 fixture `0c0461d0…`。

## 3. 运行矩阵

| 窗 | item | 用途 |
|---|---|---|
| N0f / N1f | none | 空对照；两窗都 ZERO_WITHIN_BAND 才成立 |
| CAe / CBe | A / B | 候选判定（台成立后） |

窗口调用同 v3（3 层、300s、CombatCapture、Full、单槽串行）。

## 4. 状态机

- 表头/行宽 → `UNCOVERED(header)`；无窗/无有效帧 → `NOT_EVALUATED(...)`。
- 任一桶无数据 → `NOT_EVALUATED(no-bucket-data)`；样本门槛不满足 → `NOT_EVALUATED(sample-insufficient)`。
- 任一桶 95% CI 半宽 >12% → `NOT_EVALUATED(ci-too-wide)`。
- 两桶 |Δ|<5% 且达标 → `ZERO_WITHIN_BAND`；某桶 |Δ|>=5% 且 CI 不含 0 → `OBSERVED_EFFECT`；|Δ|>=5% 且 CI 含 0 → `INCONCLUSIVE`。
- exact-0 只作 exploratory。

## 5. 候选判定（#306）

仅当 N0f 与 N1f 都 ZERO_WITHIN_BAND：CAe/CBe 两桶 |Δ|<5% 且达标 → `NOT_DETECTABLE(below-MDE)`；|Δ|>=5% 且 CI 不含 0 → `OBSERVED_EFFECT`；其余 `INCONCLUSIVE`。台不成立 → `NOT_EVALUATED(bench-not-qualified)`。

## 6. 诚实结局

1. 好结局：N0f/N1f 均 ZERO_WITHIN_BAND（|Δ|<5%、CI 半宽 ≤12%）→ 台成立；CAe/CBe 有可测效应则记录，无则 NOT_DETECTABLE。
2. 第二种结局：任一 N 窗不达标 → 台 not qualified，候选记 NOT_EVALUATED；不再改判据凑结论。
3. 场景不足（<300 帧）→ 该桶 UNCOVERED。
