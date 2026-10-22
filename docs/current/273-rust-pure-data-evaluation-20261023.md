# #273 Rust 纯数据热点局部迁移评估（docs-only）

- 票：Gitea #273（open；label 证据与范围）；lane 273-a1；本文只是评估，**不是迁移批准**。
- 身份：lane base `8675b60`；交付时 main=`d73a3d5`（#235 两条 tests-only，`git diff 8675b60..d73a3d5 -- src` 为空）；部署件 `C1DDC5B2…`/4,337,152B（v0.138.3）；wire Rev=138；src epoch=1。
- 边界：零 native/零构建/零 src-tests；只依据当前源码与既有冻结证据，不新测、不重跑 #288/#289；Rust 工具链仅记录事实（§1）。

## 0. 结论摘要

| 候选 | 结论 | 一句话依据（每条都带「证据不足」字段） |
|---|---|---|
| ① 网络包编解码 | 暂不值得 | 无帧时热点证据；包量小（records 37.6/s、recv≈248 条/s）；协议积压/重发已被 #288 排除（`build/lane-288-a1/attribution-288-a1.md:120`），编解码自身未测；每包分配受插件净堆占比约束。证据不足：无编解码核函数成本测量。 |
| ② 快照差分 | 暂不值得 | 无独立差分模块，现有为弹 20Hz 全量 chunk 与整快照基线；新增差分=改协议/权威，票面禁止。证据不足：不存在可测的差分计算。 |
| ③ 批量数据处理 | 暂不值得 | 已有 scratch 复用+帧预算批处理；主体是 Unity/native 调用与反射读，不可纯数据化。证据不足：无纯数据子步耗时拆分。 |
| ④ 弹幕批量历史采样 | 收益不足 | 固定 8 样本/3 slot、零逐帧分配、O(n×8) 标量；批量 FFI 复制/调用成本未测；无可迁移的 GC 收益。证据不足：无该环节独立墙钟测量。 |
| ⑤ 纯数值计算 | 收益不足 | 微秒级标量算术、无独立模块；不得用核函数推算全游戏收益。证据不足：无核函数基准。 |

## 1. 输入与身份

- lane base=main 历史点 `8675b60`；交付时 main=`d73a3d5`（#235 tests-only；src 三件 EtgMultiplayerProtocol.cs / EtgMultiplayerProjectiles.cs / EtgMultiplayerProjectileMotion.cs SHA 未变，src 全目录 diff 为空）；部署件 `C1DDC5B2…`/4,337,152B（v0.138.3）；wire Rev=138；src epoch=1。
- 既有证据身份：#288 attribution `6b827f44…`（29,299B）、LOG-COUNTERS `bf64eaaf…`（14,222B）；#289 `f8a77536…`；HANDOFF `933f3d76…`；其余见 CITATIONS §0。
- Rust 工具链（只读事实）：rustc/cargo 1.95.0；host `x86_64-pc-windows-msvc`；rustup target 含该 target；vswhere 可定位 VS2022 BuildTools；仓库 `.rs`/`Cargo.toml`=0；`native/` 含 C++ Steam bridge 与 storage_boundary probe/_sdk_probe 等（非本票对象）；当前无可加载 Rust 模块。**不是迁移批准**。
- 未来若做原生库（只作约束，不是设计）：x64 MSVC `cdylib`、静态 CRT `/MT`、`extern "C"`/无修饰导出、panic 不跨 FFI、分配器不跨边界、缓冲 pin/复制明确；加载器复用受信根 `BepInEx/plugins/etgm_native`、path+root 校验、`.build.txt` stamp、PE x64 自检、导出/ABI-DTO 校验（`build_bridge.ps1:10,15-16`、`EtgMultiplayerSteamBridge.cs:187-198,212-216`、`EtgMultiplayerSteamSocketsNative.cs:1205-1239`、`RELEASING.md:46`）。本 lane 不构建、不证明可加载。

## 2. 方法与证据口径

- 方法：静态源码定位（lane base HEAD `8675b60`，src 与 `d73a3d5` 相同）+ 既有冻结证据复核；不新测、不跑 native/游戏/基准。
- 三分口径：**测量**（原始运行读数）/ **注释**（源码注释或文档转述）/ **估算**（本 lane 静态推算，给计算式）；每个数字的 path:line+原文+口径见 `build/lane-273-a1/hephaestus/CITATIONS.md` C01-C65。
- 既有测量沿用其冻结身份与 UNCOVERED 边界；不把 #288/#289 的结论改写成通过，也不把本 lane 的静态判断写成测量。

## 3. 候选逐项

### 3.1 网络包编解码 — 暂不值得（证据不足）
- E1 现状：`src/EtgMultiplayerProtocol.cs:886-965` 信封 TryRead/Write（纯字节）；`src/EtgMultiplayerProjectiles.cs:1291-1332` 48B 记录手写编码；`src/EtgMultiplayerProjectileWire.cs:14-32` 手写小端。
- E2 频率：弹快照 20Hz（`src/EtgMultiplayerProjectiles.cs:23,1064-1103`）；每包 ≤23 条、每 chunk 新 `byte[]`（`src/EtgMultiplayerProjectiles.cs:1294`）。
- E3 成本：10s 内含窗 records=376（37.6/s）、recv=2,480（≈248 条/s）、tx=443（`build/lane-288-a1/hephaestus/LOG-COUNTERS-288-a1.md:61-66`，计数；recv 非 ms）；plugin 1.06/0.89ms/帧、mod 分配 14–45KB/帧（`build/lane-288-a1/attribution-288-a1.md:118`）；协议积压/重发被排除（`build/lane-288-a1/attribution-288-a1.md:120`）。无编解码核函数成本测量。
- E4 可迁移性：可按批传缓冲；但 Rust 不能消除封送/复制，且不能改协议；跨语言按包调用会放大调用次数。
- 结论：无帧时热点证据，保持 C#。证据不足：编解码自身耗时未测。

### 3.2 快照差分 — 暂不值得（证据不足）
- E1 现状：无独立差分模块；现有为弹 20Hz 全量 chunk（`src/EtgMultiplayerProjectiles.cs:1064-1106,1291-1345,1346-1420`）与整快照基线（`src/EtgMultiplayerBaselineTransfer.cs:6-33,178-265`）；仅 per-entity seq 判新旧（`src/EtgMultiplayerProjectiles.cs:1423`）。
- E2 频率：每 0.05s 一轮；记录内无字段级差异/掩码（`src/EtgMultiplayerProjectiles.cs:1378-1423`）。
- E3 成本：差分计算不存在，无可测成本；仓库级 `grep -rniE 'delta|incremental' src/*.cs`=318 命中，C65 抽查命中为 dirty/账本/dt 类，无网络快照差分编码器。
- E4 可迁移性：新增差分=新 wire revision+双端兼容+权威语义，票面明确不因本票另造协议。
- 结论：暂不值得；证据不足：不存在可测的差分计算。

### 3.3 批量数据处理 — 暂不值得（证据不足）
- E1 现状：scratch List 复用（`src/EtgMultiplayerProjectiles.cs:1118-1128`）；goop 批 16 单元/批、3.0/4.5ms 预算（`src/EtgMultiplayerGoopBaseline.cs:207-210,2673-2723`）；goop op 每帧 ≤2 包×14 条（`src/EtgMultiplayerGoop.cs:44-49`、`src/EtgMultiplayerGoopWire.cs:96-97`）。
- E2 频率：每采样 tick 一次，O(live 弹丸)；无该层耗时读数。
- E3 成本：批处理主体是 Unity/native 读写（`src/EtgMultiplayerGoopNativeAdapter.cs:283-318,476`；`src/EtgMultiplayerProjectiles.cs:1237-1240,1274-1275`）；纯数据子步未拆。
- E4 可迁移性：可批量，但剩余成本在 native Unity 调用与反射读；Rust 只能覆盖读后计算。
- 结论：暂不值得；证据不足：无纯数据子步耗时拆分。

### 3.4 弹幕批量历史采样 — 收益不足（证据不足）
- E1 现状：`src/EtgMultiplayerProjectileMotion.cs:7-21` 固定 8 样本内联字段、零逐帧分配；`src/EtgMultiplayerSampleHistory.cs:16-39` 3 slot 固定数组；`src/EtgMultiplayerProjectileMotion.cs:303-335,389-470` 时钟/外推/回正（Unity-free，仅 `using System`）。
- E2 频率：每远端弹丸/队友弹每帧 `Advance→SampleTarget→ClampCorrection`（`src/EtgMultiplayerProjectiles.cs:1188-1276`；`src/EtgMultiplayerPlayerShots.cs:1074-1138`）；N 随场景波动（962 与 0 均为单次观测，C19/C20）。
- E3 成本：O(n×8) 标量、无分配；插件总 CPU 1.06/0.89ms/帧是上界（`build/lane-288-a1/attribution-288-a1.md:118`）；无可迁移的 GC 收益（固定数组）。
- E4 可迁移性：批量 FFI 需每帧复制 N×128B（8 样本×16B/样本；`src/EtgMultiplayerProjectileMotion.cs:14-19`）+ 调用；复制/调用成本未测，结果仍需 C# 写 transform/Velocity（`src/EtgMultiplayerProjectiles.cs:1237-1240,1274-1275`）。
- 结论：收益不足（插件总成本上界 1.4ms/帧，且远小于 venue 漂移）；证据不足：该环节无独立墙钟测量。**不得以 Rust 省 GC 作理由**。

### 3.5 纯数值计算 — 收益不足（证据不足）
- E1 现状：无独立模块，融合在 3.4（`src/EtgMultiplayerProjectileMotion.cs:31-39,93-134`；`src/EtgMultiplayerSampleHistory.cs:143-196`）；玩家/敌插值（`src/EtgMultiplayerMod.cs:3203-3224`）。
- E2 频率：与 3.4 同（逐弹每帧）；无独立调用面。
- E3 成本：微秒级标量算术、无分配；单列迁移无对象。
- E4 可迁移性：若 3.4 迁移则随之覆盖；单独迁移只增加边界与复制。
- 结论：收益不足；证据不足：无核函数基准。**不得用单核函数加速推算全游戏帧率**。

## 4. 收益上界（估算，非测量）

- 输入：plugin 自报 1.06/0.89ms/帧（base，10s 窗÷frames，`build/lane-288-a1/attribution-288-a1.md:118`）；帧均值 28.35ms（`build/lane-288-a1/attribution-288-a1.md:92`）与 E5 base 79.01ms（`docs/current/HANDOFF-20261022.md:94`）；mod 分配 14–45KB/帧（`build/lane-288-a1/attribution-288-a1.md:118`）。
- 计算式（估算）：插件自报最大值 1.40ms/帧对最小帧 28.35ms = `4.9%`（跨臂保守上界，非测量配对）；对 E5 79.01ms 帧 = `1.8%` 上界；纯数据只占插件一部分 ⇒ `saving ≤ s×1.4ms/帧`（s 未测量）。
- 分配上界：mod 分配 `14KB/7.125MiB=0.19%` 至 `45KB/7.125MiB=0.62%` 的每帧堆增量（`docs/current/HANDOFF-20261022.md:57`），即使归零也解释不了引擎侧台阶。
- 关键错位：#288 帧时增量 94.4% 在 postUpd 段（插件外，`build/lane-288-a1/attribution-288-a1.md:93`；venue 受限、E5 未复现、M1b 不作产品结论，见 `docs/current/HANDOFF-20261022.md:56,94,96-97`），Rust 纯数据迁移按定义覆盖不到；三批方向/幅度漂移 0.63×–2.45×，小于该量级的收益不可判定。
- 结论：没有候选满足「收益明确超过测量波动」；上界只是估算，不是本 lane 的测量结果。

## 5. 票面 T1-T5 映射

| 票面项 | 本 lane 状态 | 说明 |
|---|---|---|
| T1 先冻结判据与身份 | **PARTIAL** | 只冻结评估输入身份（HEAD/部署件/源 SHA）；无 Rust 候选冻结，**不是候选冻结、不是通过**。 |
| T2 同输入正确性对照 | UNCOVERED / N-A | 无 Rust 实现，不写测试结果。 |
| T3 核函数与完整接口性能对照 | UNCOVERED / N-A | 不跑基准；若未来「值得验证」，须先补 T3。 |
| T4 真实游戏重复短窗 A/B | UNCOVERED / N-A | 本 lane 零 native；#288 只作背景且带原 UNCOVERED。 |
| T5 性能与兼容结果 | UNCOVERED / N-A | 不产生本 lane 性能数字；引用全部带原口径。 |

## 6. 决策与后续

- 决策：**保留 C#，不替换**。本票可按「评估已完成、决定不迁移」收口（由 sisyphus/atlas 决定；lane 不写票）。
- `替换门槛`：T1-T5 全通过 + 独立核验 + 批准；缺一项不得替换；不得用单核函数加速推算全游戏收益。
- `回退`：保留 C# 路径；未来原生库只做可选附加、可禁用/移除 native DLL；插件 DLL 保留回滚备份；不改协议/权威/时间语义；BepInEx 加载失败必须回退而非崩溃。
- `风险`：ABI/加载器/静态 CRT/panic 跨 FFI/缓冲所有权；venue 漂移（#288）；#23 native 单槽；测量噪声与跨语言封送成本。
- `T4 依赖`：本 lane 零 native；未来真实游戏 A/B 受 #23 单槽优先约束，不排队、不承诺。
- 如未来另立验证票：只允许建议「限定模块 + 批量接口 + T1-T5 前置」，不得写成已批准替换。

## 7. 负控与未覆盖

- NC1：未以「Rust 无 GC/原生更快」作理由；NC2：#288 94.4% 带 postUpd 段/venue 受限/E5 未复现/M1b 不作产品结论，且未反推「Rust 必然无收益」；NC3：候选 2 写「无独立差分模块」，附 318 命中分类；NC4：候选 4 写固定 8 样本/零逐帧分配；NC5：T1-T5 无「编译/离线/微基准通过⇒可替换」。
- NC6：数字均带 path:line+口径；NC7：身份头记 lane base+交付时 main；NC8：零构建/零 native（EtG=0/csc=0/ETGM_*=0）；NC9：只写本文件，不碰 README/PROJECT_STATUS/NEXT_GOAL/HANDOFF。
- 未覆盖：无候选级实机成本；跨语言 pin/复制/批大小无数据；②无实现且越界；#289 WPA/WPAExporter 缺失+非管理员+无 PDB；E6 未跑（需用户配合）；离线测试只断言分配、墙钟只打印；#293 复跑 main_args 0 行但归因 UNCOVERED(symbol-resolution)，57.08% 来自 #289 不同 run，不当根因/收益。

## 8. 清理与身份

- 零构建、零 cargo/csc、零游戏/native；证据仅文本：`build/lane-273-a1/hephaestus/{CITATIONS,SELF-CHECK}.md`、`build/lane-273-a1/receipts/doc-sha256.json`。
- 文档身份：本文件 SHA256/字节数/行数见 `build/lane-273-a1/receipts/doc-sha256.json`；lane base `8675b60`，交付时 main `d73a3d5`。
