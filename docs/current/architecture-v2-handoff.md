# Architecture V2 正式收口与交接（2026-12-20）

**结论：Architecture V2 已达到具有实际维护价值的自然收口状态，停止机械 Wave 4 拆分。** 两位独立 Dot 终评（`v2_closeout_eval_a.md`、`v2_closeout_eval_b.md`）一致裁决 `CONDITIONAL_GO`，所附全部最终离线门禁均已在全新独立验证树 `C:\workbase\etg-wt-verify-v2-final`（`01686bb18f3f5a6da72f694a4ca10d77909b8a2d`）上实跑通过（**0 FAIL / 0 NEW_BLOCKED**）。仅离线验证，未启动游戏/Steam/Unity/Wwise，未部署，未用 WINDOW。

## 1. 基线与集成范围

- 此前已合入 `main`：
  - `#3158`（PR #3166，`etg-test-lab/` 唯一正式测试根，旧 `tests/` 移除，4/4 关闭）
  - `#3159`（PR #3168，缓存诊断 3 实例服务 + 生命球字典，关闭）
  - `#3169`（PR #3170，5 条玩家包校验直达 Networking，关闭）
  - Wave 1（PR #3172 -> `09f9cf2ca`）：`#3160`、`#3161`、`#3162` 关闭
  - Wave 2（PR #3173 -> `d8d872e5d`）：`#3163`、`#3164`、`#3167` 关闭；`#3060`/`#3083`/`#3090` 窄化保留 OPEN；`0xC5` `FoyerShortcutWire` 集中；`M7` 瘦身；`Stage5.9-12` 修复；准入 `692 -> 696`
- 本轮收口分支 `integrate/v2-wave3`（代码候选 **`01686bb18`**，基于 `d8d872e5d`，12 笔提交、64 路径、21 个产品 `.cs`）：
  1. `0f6311c2f` D14：大厅保座三条发布路径统一为 `PublishLobbyHoldChange`（保持 +2 修订与顺序）
  2. `dc82c9b73` D17（`#3082` 窄段）：环境终态回执槽与身份判定收归 `EnvironmentState`
  3. `f0fc5a313` D18：中途入席伤害信用写入收归 `ActiveEffectFeedback.PrepareActiveEffectsForNewMidRunSeat`
  4. `2499db4c1` D27：Pit Sweep 硬币选择/复核/发放收归 `CurrencyClaims.SweepFloorCoins`
  5. `98dcb433e` `#3165`：补齐托管存档槽完整执行夹具依赖（仅 2 个夹具文件，未改产品存档）
  6. `9f2924578` D26（`#3082` 窄段）：`0xAE` 生成分片头统一收归 `GenerationAuthorityWire`
  7. `fa54eb91c` D25：主动道具两张退役窗表私有化收归 `ActiveEffectsState`
  8. `c6ffd35cf` `M2`：移除未合入 SHA 依赖，内联 3 处 D17 精确字面量反演 + AST 顺序校验
  9. `2ceb6ec27` `R26A`：共享投影同步 `D18` + `D25` 真实所有权接口
  10. `ccd8f614f` `#3171`（`e22b`）：`R7`/`R15A`/`Trap` 预编译 DLL + 干净子 `pwsh`；`R7` 抽出 `MeasureFrozenR7`（`NoInlining | AggressiveOptimization`）
  11. `f2372e53f` `#3171`（`e21c`）：`Forge`/`W6-01` 预编译 DLL + 干净子 `pwsh` + Win32 句柄身份校验
  12. `01686bb18` `D10`：暂借缓冲所有权收归 `Networking/PacketInput`（`BorrowCopy`），移除 `PacketInputAccess`/`CompletePacketScratch`（3 `.cs` + 14 `.ps1`）

## 2. 最终独立验证结果（`01686bb18`，`tag=3f915859`）

日志目录：`C:\workbase\etg-refactor-plan-v10\v2-final\`；验证树：`C:\workbase\etg-wt-verify-v2-final`。

| 门禁 | 退出码 | 结果摘要 |
|---|---:|---|
| `BuildOnly` / publicized | 0 | 5.5s，产物与 `product-compile.rsp` 同树同 SHA |
| `Harmony` DLL 契约 | 0 | 3.6s |
| 安装程序集 4 项 | 全 0 | `packet_range_2096` / `sewer_perf_latency_fix` / `boss_intro_native_il` / `boss_assembly_behavior` |
| `Cecil ABI` | 0（独立脚本复核） | `steamUnexpectedPeers`: `public instance mutable Int64`；`GunSoul.Service=0`、`GunSoulResetHost.ResetView=1`；`oldPacketInputAccess=0`、`oldCompletePacketScratch=0`、`PacketInput.BorrowCopy=1 (internal)` |
| `game-dll`（17 行） | 2（无 FAIL） | **13 PASS / 0 FAIL / 4 BLOCKED**（较 RC109 `12/1/4` 修复 `#3165`；余 4 项为外部输入/原生 wrapper 边界） |
| `#3165` 三模式 | 全 0 | `FramingOnly` 6/6；`CompileOnly` publicized 元数据一致；`Full` `SAVE_SLOT checks=54 failures=0` |
| `Core`（11 项） | 0 | **11/11 PASS**（含 `Stage1.6`、`Stage6.16`、`simple_packet_range`、`opcode_reachability`） |
| `Full`（759 IDs） | 1（仅未准入） | **707 PASS / 0 FAIL / 0 TIMEOUT / 0 MISSING / 52 BLOCKED / 0 NOT_RUN_FAILFAST**（`v2-final-full-3f915859.json`） |
| `W14-03 -TicketOnly` | 0 | `B01 25/25`，`999` 对照，`59 C5`，`8192/0 B` |
| `#3171` 24 轮串行复验 | 全绿 | `Forge` 24/24、`W6-01` 24/24、`R15A` 24/24、`Trap -CompareBaseline` 24/24、`R7` 24/24（修前 22/24 精确 `49200 B`） |

### 双基线逐 ID 对照（`d54` SHA-256 校验脚本，exit 0）

- 相对 **`RC109`**（`696 PASS / 6 FAIL / 56 BLOCKED`）：`FIXED=6`、`UNBLOCKED_PASS=4`、`ADDED=1`（`test_gunsoul_reset_ownership.ps1`）、`STILL_PASS=696`、`STILL_BLOCKED=52`、**`NEW_FAIL=0`、`NEW_BLOCKED=0`、`REMOVED=0`、`STILL_FAIL=0`**。
- 相对 **`wave2b`**（`706 PASS / 1 FAIL / 52 BLOCKED`）：`FIXED=1`（`test_t3_p3_w20_04.ps1`）、`STILL_PASS=706`、`STILL_BLOCKED=52`、**`NEW_FAIL=0`、`NEW_BLOCKED=0`、`REMOVED=0`、`STILL_FAIL=0`**。

## 3. `#3171` 根因证据（保留历史失败）

1. 同进程 Roslyn `Add-Type` 污染（6-cell 矩阵）：纯 `new byte[1120]` 在源编译组 `A=23/24`、`F=24/24` 出现尖峰，预编译组 `E=0/240k` 与独立 EXE `C/D=0/720k`。
2. `R7` 精确 `49,200 B`（`d42_r7_49200_rca.md`，720 次新进程）：三条产品调用均为 `0 B`，第 `9,899` 次循环回边 `CORINFO_HELP_PATCHPOINT`（Tier-1 OSR）触发 `CastHelpers.s_table` 扩容（`6150 -> 12294` = `49,200 B`）；`DOTNET_OSR_HitLimit=5` 将扩容与峰值同步移至第 `4,899` 次。仅在离线夹具抽为 `MeasureFrozenR7`（`NoInlining | AggressiveOptimization`），内存注错 `byte[64]` 准确拦截 `88 B`。原 `R7` 两次历史失败与更早日志仍保留，不统一归因给所有历史峰。

## 4. 合理保留、已分类遗留与后续建议

- **合理保留**：`EnvironmentRequests.PacketEntry`、薄路由/控制命令、Harmony 安装入口、反射字段 ABI（含 `steamUnexpectedPeers`、`CacheCensus` 反射字段）、`GenerationAuthority.cs:2` 与 `PitSweep.cs:11` 为保 `Stage1.6` 词法上下文保留的 `using`。
- **工单分类**：
  - 已闭：`#3158`–`#3164`、`#3167`、`#3169`、`#3165`、`#3171`。
  - 窄化仍开：`#3060`、`#3082`（D17+D26）、`#3083`、`#3090`。
  - 保持不碰 / 不批量关闭：`#3054`（已有 `CheckpointTransferFlow`）、`#3081`（无拆分收益证据）、`#3132–#3157`（26 张按旧体量提取票）。
- **52 项未准入 `BLOCKED`**：`d56_52_blocked_inventory.md` 全量核对，52/52 均为 `Not reviewed for offline execution`（`exitCode=null`），分布 Gameplay 29 / Networking 12 / Session 9 / Presentation 1 / World 1，0 项被证实可整项删除。`ReplaceStop` 未准入（`e24` 试补丁已 DROP 并存档，留待独立修 108 条既存编译债）。`game-dll` 4 项 `BLOCKED`：`LifeOrb`、`#539`、`Cannonbalrog`、`Raiden`。
- **独立后续产品小债（`d40`，非本轮阻断）**：
  1. **P2**：`CurrencyClaims.SweepFloorCoins` 将 `void` 发放正常返回计入“已自动回收”，容量拒绝或既付去重未新增到账时可能误报；建议后续返回“新增支付/仅退役/拒绝”并补真实发放负控。
  2. **P3**：新席同次 hello 恰逢新尝试时，`ActiveEffectFeedback:82` 与 `Identity` 旧分支可能两次清空本席退休窗并重复记诊断（非双发伤害信用）；后续核实非重入后可收敛。
- **未验边界**：实机游戏、Unity/Mono、公网 Steam 多端、四人长局、正式部署、标准非管理员/跨卷/四进程动态矩阵均未验；本轮未用 WINDOW。

## 5. 现场与恢复

- 调度与原始证据根目录：`C:\workbase\etg-refactor-plan-v10\`（`v2-batch17\reports\`、`v2-3171-verify\`、`v2-wave3-pregate\`、`v2-d10-verify\`、`v2-final\`）。
- 若需复核本候选最终门禁，在干净验证树执行：`pwsh -NoProfile -NonInteractive -File C:\workbase\etg-refactor-plan-v10\v2-final\verify_final_candidate.ps1 -Worktree <path>`。
- 历史约 200 个工作树未盲目清理；`local/` 未手动修改；`.codegraph`、`~/.codex` 与旧会话日志均未触碰。
