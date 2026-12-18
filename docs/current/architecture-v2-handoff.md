# 架构 V2 接手断点（2026-12-19，#3158）

## 当前工作区

- 主仓 `main` / `origin/main` 接手基线 `34fe8d50f`。主工作区有本次规则和交接文档，注意未提交内容；旧工作树的 `AGENTS.md` 不含全部新规则。原会话暂停。只用 PowerShell 7 `-NoProfile`，不启动游戏、不部署、不改网关或 `~/.codex`。
- 继续原树 `C:\workbase\etg-wt-test-migration`，分支 `refactor/unify-test-lab`。先查 `git status -sb -uall`、`git diff --cached --stat`、`git diff HEAD -- src`。接手时 `tests/` 的 1,611 个删除已暂存，实验室 1,284 个新增未跟踪，构建、工具等 30 个修改未暂存。**不要只提交当前索引、不要整库暂存、重置或删除工作树。** 旧输入从基线 Git 树读取，不能依赖另一份工作树通过测试。
- `C:\workbase\etg-refactor-plan-v10\audit_v2` 和同级 `test_migration_logs` 有分类及前人抽测记录，非验收。不要直接重跑旧派发脚本。W23–25 旧候选 `582792cfd` 仅存档，不整批合入；#3109 已单独合入。

## #3158 下一步（以现场和票面为准）

1. 核对保留项和消费者。前人报告有缺失的 GC pacer 契约、四窗手动采集等；核对 `audit_v2/class_d_resolved.json`、未交付的探针与四域引用修复。实机入口只静核。不能把旧失败、缺夹具、漏测变成 PASS。
2. 核查 `etg-test-lab/run_offline.ps1`：接手时按内容哈希准入且仅见少量注册，不能直接把 Full 当可执行全集。改用明确的离线用例选择，不执行未知脚本、原生或部署入口。检查外部在用调度器是否调用统一入口。
3. 在迁移树指定独立输出，重验 `pwsh -NoProfile -File etg-test-lab/run_offline.ps1 -Suite Core`，再核 Affected、Full 和与基线的差异。`build_and_run.ps1 -BuildOnly -BuildGameRoot <游戏安装目录>` 后对该候选 DLL 运行 `tools/check_harmony_contracts.ps1`，显式传游戏 Managed 与 BepInEx core；另核 Stage1.6/6.16。只报实测，分开记录原有失败、阻塞和新回归。
4. 覆盖及消费者核实前不合入。审阅显式路径、核安全检查及同步状态；接力时更新本页当前断点和 #3158，不新开并行迁移。

## 产品队列（迁移后，单独验证）

核实 #3048/#3054 票面和源码；#3081/#3083 共同处理 CacheCensus，保留标签、去重、双实例和嵌套 ACK 归还。再试点 V2：先复核无静态写方的端口 setter（不等于无反射消费者），清理跨域寄存；优先将 `PacketEntry`、常量、纯格式校验从插件回调链归还 Networking。保留 Whole/Slice/Shape、原 Harmony 入口、借用缓冲与时序。按试点真实收益决定 World/Session/UI/Goop，不重写产品，不按数量派单。
