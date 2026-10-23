# HANDOFF-20261023-ADMIN-RESTART

> 生成：atlas-c（2026-10-23 13:4x）｜用途：**用户将以管理员身份重启 DSH** 前的交接底稿｜
> `productAcceptance=false`：本文件**不含产品通过结论**，只记录状态、身份、判词与待办。
> 台账：`docs/current/LANE-LEDGER-20261023.md`（唯一写者 atlas-c，§19.1–§19.27）。

## 0. 一句话状态

基线 **`origin/main = 8c547ba`**；部署 **`54EB31AA…/4,356,608 B`**；#23 判 **`INCONCLUSIVE(visibility-ab)`**；#304（P2）已合入 **`2aa4ed0`** 且已 push；外部归因 **`BLOCKED(no-tooling-privilege)`**；下一步 = 管理员会话跑 **UAC wpr** + #302 phase-trace（tests-only，待 momus 定稿后实现）。

## 1. 仓库与基线

- `origin/main` = **`8c547ba`**（`docs: 台账 §19.27（etl 删除复核 + 残留清理结果 + UAC 脚本 + 302 方案）`）；本地 `HEAD = origin/main = 8c547ba`，无领先/落后。
- 工作树：除本交接文件外无未提交改动（app 级未跟踪文档 `docs/current/GOAL_TICKET_ROUND_20261018M/N-*.md` 为历史遗留，非本次任务）。
- 纪律：**git ref 唯一写者 = `sisyphus`**；单文件单提交、提交前 `git diff` 存档；**已 push 禁 amend / reset / rebase**。

## 2. 最终部署身份（唯一，勿与备份混淆）

| 角色 | SHA256 | 字节 | 备注 |
|---|---|---:|---|
| **部署插件（唯一部署身份）** | `54EB31AA07A9F13DE8548F760EB3030B7102EDA30B3FD6792D80451566930341` | **4,356,608** | epoch3 / Rev139 / 含 W1 |
| 备份 epoch2 | `E013B76D…` | 4,356,096 | **不是**部署身份 |
| 本批 dev 构建（非部署） | `C529849B…` | 4,362,240 | `build/lane-304/compile-only/EtgMultiplayerMod-P2.dll` |

## 3. #23 判词：`INCONCLUSIVE(visibility-ab)`

- **主判词**：`INCONCLUSIVE(visibility-ab)`（预注册；**不判** `RENDERING_SIGNIFICANT`，**也不判** `NO_VISIBILITY_EFFECT`）。
- **并列描述性事实**：`OBSERVED(onset-ab: pooled Δp95=+0.067%; per-pair +11.047%/+1.185%/−11.298%; >50ms 46 ON vs 72 OFF)`。
- **结论句（写死）**：没有证据支持客机复制弹幕的渲染是长帧原因；本实验只否定这一子项，不覆盖原生物理/音频/引擎作业系统或其它渲染项。
- **限制与凭证**：`UNCOVERED(a-side-segments-absent)`（A 侧 host 无 remote id，设计如此）；offline log `362E7F31…/909 B` 关闭 `deviation(offline-no-receipt)`；`7997a0cc` 作废（`CORRECTION(bundle-7997a0cc-computed-on-21CC219A)`）；minos `merge_ok 77BFF60D…`；commit `eeaf4ff`、tree `618f808b…`。
- 票面评论：#23 **6961**（收口长评）、**6966**（判词，远侧成员所写，已收）。

## 4. #304（P2）已合入并 push

- 提交：**`2aa4ed0`**（7 路径、`refs #304`），**已 push**；`main = origin/main`。
- 签章：**`737FC213…/114,403 B`**（旧 `a891dd94…` **superseded**）。
- 终审：instr-b **`56EB9C64…/2,306 B/21 L`**（`build/lane-303/REVIEW-hephaestus-instr-b-20261023-1322-r5.md`）；审计 **`1E614FBF…/4,126 B/41 L`**（GO）。
- 离线等价性：receipt **`A5E9AA2B…/1,905 B`** —— baseline **rows=27 / diffs=0 / checks=15 / PASS**；**mutant diffs=10**（负控有效）；**rules 33 checks / 0 fail**（含 **B1-a OFF 失败 / ON 成功仍 blocked** 负控）；`productScanException.ok=true`。
- 固定表：**`31E7F8AE…/1,169 B`**（`p2-sprite-equivalence.tsv`，按 projectile 配对、含 BeamController/trail、**0 差异**）。
- **P2 A/B 待排**（归因之后；判据 `|Δp95|≤2% ⇒ NO_DIFFERENCE`、`≥5%` 且 `≥2/3` 同向才算收益）。

## 5. 外部归因：`BLOCKED(no-tooling-privilege)`

- 合并记：`UNCOVERED(renderdoc-injection-capture-failed)` + `BLOCKED(wpr-no-admin)` ⇒ **`BLOCKED(no-tooling-privilege)`**。
- 结论：**不能判定**帧耗时是否由 **GPU 提交 / 同步**主导；不再尝试 qrenderdoc 交互。
- RenderDoc v1.46 已装：`C:/Program Files/RenderDoc/renderdoccmd.exe` = 578,704 B；冒烟 `.rdc` **`778E7A6B…/24,792,603 B/frame 8048`** —— **仅工具可用性证明，不产正式证据**。
- 无效 etl（**909,115,392 B**）已删；`wpr.etl.NGENPDB` 残留（**62,336,000 B / 17 文件**）经 `takeown`+`attrib`+删除**已清**（父目录现 5,414 B）。

## 6. UAC 路线（管理员会话后执行）

- 脚本：`build/lane-302/elevated-wpr-capture.ps1` = **`92B0061F…/9,280 B`**（**未 RunAs**；DryRun + wrapper `-?` 自检 exit=0；selfElevate=False）。
- 命令原文：
  ```
  Start-Process -FilePath (Get-Process -Id $PID).Path -Verb RunAs -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File','<repo>\build\lane-302\elevated-wpr-capture.ps1','-RunId','<RunId>'
  ```
- 四条修正：路径引号 / try-finally `wpr -stop` / cancel 兜底 / `Test-Path` 自检。
- 采集口径（Lead 定）：RenderDoc + wpr **同窗并行**、**单槽独占一个游戏实例**；`-Floors 1 -Seconds 90 -CombatCapture -ProbeProfile Full -ProjectileSeconds 90 -TimeoutSeconds 420`；**0.5 s 截图** + arms `/mt /t330`；**F12 ≥8 帧、含 ≥1 帧在 >100ms 长帧附近**；**1 次维护 + 1 次重试**；未命中记 `UNCOVERED(no-long-frame-in-window)`。

## 7. #302 phase-trace 方案（tests-only，待 momus 定稿后实现）

- 方案：`build/lane-302/PLAN-302-PHASE-TRACE.md` = **`9CB849B9…/16,789 B/153 行`**（`build/lane-302`、`build/lane-stutter`、`build/lane-304` 三处副本**同 SHA**）。
- 内容：tests-only `tests/RealPlayFramePhase.cs`；**默认关**；**10 阶段 + GC 检测点**；**7×GetTimestamp/帧 ≈1.4–2.0 µs**；`phase-trace.tsv` **23 列** + `summary.json`/`summary.md`；**compute vs waiting-suspected 判据**；**sleepy 对齐**。
- momus 审计：`MOMUS-REVIEW-PLAN-302-PHASE-TRACE.md` = `15CF81EE…/2,895 B`；`MOMUS-REVIEW-302-RULING-2.md` = **`903CA836…/1,919 B`**。
- 两条裁决：轻量计时**默认关** + **分段输出**；**不改协议**、**不评性能收益**（只作归因观察）。

## 8. 排期

| 项 | 状态 |
|---|---|
| P2 A/B（#304） | **待排**（归因之后） |
| 外部归因（UAC wpr + RenderDoc） | 管理员会话后执行（§6） |
| #302 phase-trace | 待 momus 定稿 → 实现 |
| #248 补窗 | **未排** |
| #291 | 等 P1 落地后写票面 |
| #23 | 判词已收口，**不再追评** |

## 9. 纪律

- git ref **唯一写者 = `sisyphus`**；单文件单提交；提交前 `git diff` 存档；已 push 禁 `amend`/`reset`/`rebase`；`build/` **不入 Git**（以 SHA 记台账）。
- 台账**唯一写者 = `atlas-c`**（§19.6–§19.27）；其他成员需记录内容发 atlas-c 代写。
- **`productAcceptance=false`**：所有结论不得写成「产品通过 / 已验收」。

## 10. 台账索引（§19.1–§19.27）与关键文件 SHA

| 节 | 摘要 |
|---|---|
| 19.1 | E4 稀疏判据入库（不新开窗） |
| 19.2 | canonical 更新与口径 |
| 19.3 | 两条离线调查（只读） |
| 19.4 | 票面回执 |
| 19.5 | 边界 |
| 19.6 | atlas-c：#291 更正/补充评论 |
| 19.7 | atlas-c：#23 hit-path 只读结论 + ρ 口径更正 |
| 19.8 | atlas-c：GC 轨两条评论（6947/6948） |
| 19.9 | atlas-c：#23 主线程等待原语只读扫描（6950） |
| 19.10 | atlas-c：#23 .sleepy 父帧归属（6951） |
| 19.11 | atlas-c：#23 边界收窄补充（6952） |
| 19.12 | atlas-c：#302 Phase 0 首窗 netMs（6953） |
| 19.13 | atlas-c：#23 300 s 父帧复核（6954） |
| 19.14 | atlas-c：#23 ONSCREEN A/B 收口（6961）+ 新票 #303 |
| 19.15 | atlas-c：票号收敛 #304 唯一实现票 / #303 duplicate |
| 19.16 | atlas-c：#304 贴标签 + P2 计划版本 |
| 19.17 | atlas-c：台账并发写入处置 + 归属清单 + 单写者纪律 |
| 19.18 | atlas-c：单写者裁定 + 计划/预注册锚点 |
| 19.19 | atlas-c：P2 errata 批锚点 + 记录器 env 口径 |
| 19.20 | atlas-c：#23 归因授权 Profiler/RenderDoc + 采集口径 + 边界 |
| 19.21 | atlas-c：errata 落地 + P2 修复编译 + momus（GO） |
| 19.22 | atlas-c：#23 归因探测结论（D3D11 OBSERVED / RenderDoc BLOCKED / Profiler UNCOVERED） |
| 19.23 | atlas-c：RenderDoc 误判更正 + 归因正式采集口径 + P2 线状态 |
| 19.24 | atlas-c：P2 终审 READY + 最终文件 SHA + 离线门 + minos 重签 |
| 19.25 | atlas-c：P2 入库/推送 + 归因阻塞收口 + 转 #302 in-mod 仪表化 |
| 19.26 | atlas-c：wpr 孤儿/不完整 etl + UAC 路线 |
| 19.27 | atlas-c：etl 弃用/删除复核 + 残留清理结果 + UAC 脚本 + 302 方案 |

### 关键文件 SHA 表（b./l. = build/lane-…）

| 文件 | SHA256 前缀 | 字节 | 行数 |
|---|---|---:|---:|
| `build/lane-stutter/PLAN-PERF-ALLOC-SCAN.md` | `B4260D5B` | 10,506 | 73 |
| `build/lane-stutter/PLAN-PERF-ERRATA-1.md` | `28EF9656` | 6,746 | 60 |
| `build/lane-304/PREREG-P2-AB.md` | `5EFB82AF` | 2,355 | 36 |
| `build/lane-stutter/tools/r4-arms-waitsleepy.ps1` | `7DE0A847` | 8,060 | 79 |
| `build/lane-304/tools/run_p2_ab.ps1` | `3C90A0FF` | 9,660 | 181 |
| `build/lane-302/PLAN-302-PHASE-TRACE.md` | `9CB849B9` | 16,789 | 153 |
| `build/lane-302/elevated-wpr-capture.ps1` | `92B0061F` | 9,280 | — |
| `build/lane-303/REVIEW-hephaestus-instr-b-20261023-1322-r5.md` | `56EB9C64` | 2,306 | 21 |
| `build/lane-304/p2-equiv-…/receipt.json` | `A5E9AA2B` | 1,905 | — |
| `build/lane-304/p2-sprite-equivalence.tsv` | `31E7F8AE` | 1,169 | — |
| `tests/RealPlayFramePhase.cs` | 待实现 | — | — |

---

<!-- handoff-admin-restart:20261023 -->
