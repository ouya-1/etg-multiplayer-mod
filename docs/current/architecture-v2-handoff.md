# #3158 测试治理接力（2026-12-19 19:10，准入收口完成 / 最终全量 `Full` 在跑）

## 目标与验收口径（最新用户决策）

- **纯迁移过程检查允许直接退役，只保留具有独立长期回归价值的测试。不设最低保留比例，不要求所有历史测试重新通过。**
- **不再全面深剥已正常通过的 `MIXED` 测试**：当前能跑通且有真实行为价值的 `MIXED` 暂时保留并准入；剩余历史布局断言留待 Architecture V2 修改对应模块时同步治理。
- 在收口条件真实满足后，允许按正常 PR 流程合并 `main`、核实同步、更新并关闭 `#3158`；**禁止本会话启动 Architecture V2 产品重构或改 `src/`**。

## 当前现场（`ecabb1c99` 已推送并过 `gitea_sync.py check`）

- **代码候选基线**：`ecabb1c99`（产品仍冻结于 `34fe8d50f`，`main=origin/main=547049867`）。
- **核心门禁与结构收口**：
  - `Core` **11/11** 全部独立过审并实跑通过（含 `Stage1.6`、`Stage6.16`、`input_index_self`、`opcode_reachability` 等式对称修复）。
  - `etg-test-lab/` 为唯一正式测试根，旧 `tests/` 已删；4 处旧 `tests/` 活消费者（`FakeBridgeExports.cs`、两处 `OfflineFixture.ps1`、`run_game_relay.py:288`）与 `build_managed_host.ps1` 10 条路径均已修复并过审（`4ea19344d`、`ecabb1c99`）。
  - 从 `34fe8d50f` 原字节恢复遗漏的 `etg-test-lab/support/steam-pair/SteamPairTests.cs` 与 `QueueStatsFreshnessTests.cs`（`ecabb1c99`）。
  - `run_offline.ps1:13` 已补 `Gameplay→World`（`23da02c6c`）与 `Presentation→World`（`12a166590`）；`N→G`/`S→G` 盲加膨胀 +61%，留待 V2 按精准映射维护。
  - 已正式退役 **`RETIRE` 4 项（不计 `PASS`）**：`H4`（`2623803fc`）、`H2`（`78cc5ea18`）、`w6_06`（`23da02c6c`）、`Q1`（`09512402f`，同时移除 `L2 :496–511` 供体适配）。`H3` 经 `w58` 裁定 `KEEP`（因 `packet_allocation` 缺 heartbeat 文件时跳过复用与脏尾清零）。
  - 清单净数 **691**（`bb9841a02` 追加 7 项、`09512402f` 删 `Q1` 增 `K3`）。全部 `752` 个 `offline/test_*.ps1` 严格闭合：`691`（清单）+ `5`（按名过滤）+ `56`（未登记，逐项归类零缺口）。
- **已独立建票的 6 项真实产品/ABI 缺陷（保留失败，不退役）**：
  - `#3159` `CacheCensus` 漏报三持有者；`#3160` Goop `Applied` 重发 240 B；`#3161` 空席位清理闭包 9.4 MB。
  - `#3162` `CorpsePresentation.cs:457` UI 可变权限核心逃逸（`test_session_state_sites.ps1`、`test_session_authority_acceptance.ps1`）。
  - `#3163` `GunSoulReset.cs:314` 暴露可变服务（注：`t3_p2_w7_02.ps1:79` 首错是只读 `Sequence`）。
  - `#3164` `SteamBridge.cs:97`（`65876ba60`）`steamUnexpectedPeers` 由 `public long` 字段改为只读属性，`15→14`（注：`test_track_j1_state.ps1:37` 先报 48≠51）。
- **最终冻结候选全量验证正在执行**：干净 detached 树 `C:\workbase\etg-wt-ag3158-final-cand`（`ecabb1c99`，`ETGM_TEST_TEMP_OUTPUT=1`，独占仓外 `TEMP=C:\workbase\etg-tmp-ag3158-final`）正在运行 `tools/build_and_verify.ps1 -GameRoot "C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon"` + 显式 `Core` + `Affected` 样本（`task-1496`）。

## 下一步

1. 收回 `task-1496` 实测结果（`BuildOnly`、`publicized`、`Harmony`、4 安装检查、17 `game-dll`、`Full` JSON、`Core`、`Affected`）。
2. 将 `Full` 全部非 `PASS` 项按 7 类分桶（Infra/投影/迁移断言/产品缺陷/外部输入/原生依赖/未解释新回归），若发现真实基础设施或新回归立即派 Dot 修复复验。
3. 更新 `architecture-v2-handoff.md`、`NEXT_GOAL.md`（≤4 KiB）、`PROJECT_STATUS.md`（≤8 KiB）覆盖全部 10 项交接内容，经 PR + 复核 + `gitea_sync.py check` 合入 `main`，核实本地与远端一致，更新并关闭 `#3158` 后立即停止。
