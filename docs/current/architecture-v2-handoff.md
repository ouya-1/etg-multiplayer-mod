# Architecture V2 接力（2026-12-19 20:41）

## 现场与恢复

- `#3158` 4/4 已关，PR #3166 合入 `main` 为 `991756ece`，本地与远端已核一致。合并树与独立候选 `9285f22cb` 无差异，产品 `src/` 相对 `34fe8d50f` 未改。迁移树 `C:\workbase\etg-wt-test-migration` 分支 `refactor/unify-test-lab` 已同步，保留，不继续在该分支做产品。旧根已移除，`etg-test-lab/` 是唯一正式根。
- 用户已让 Codex 进入 V2。第一项 #3159，独立树 `C:\workbase\etg-wt-v2-3159`，从 `991756ece` 快进，先核下面命令，不覆盖工作树。产品及 O1 当前仅本树；未推送、未合入。当前摘要只记录恢复点，最终状态核 Git/Gitea。仅离线，未用 WINDOW，未启动游戏/Steam/Unity，未部署。
- `C:\workbase\etg-refactor-plan-v10\v2-3158\codex106` 是调度根。`results/`、`review/`、`finish/`、`audit/` 对应 106a–g、107a–c、108a–b、109a–c；全部返回并复核，Dot 在途 0。`C:\workbase\etg-wt-testgov-<id>` 的原差异为已审阅输入，最终以集成提交为准，勿重新派单、套补丁或强清。反重力 `6f550c95-b287-4119-a3e3-414fec410981` 已交接，旧 w70 只读调度中止，残留 RUNNING 不代表活跃。并发总量≤10，同批至少两项独立任务，单账号≤3。

```powershell
Set-Location C:\workbase\etg-wt-v2-3159
git fetch origin
git status --short --branch --untracked-files=all
git log -3 --oneline --decorate
git diff --stat origin/main
python -I -B -X utf8 tools/gitea_api.py GET repos/admin/etg-multiplayer-mod/issues/3159
pwsh -NoProfile -NonInteractive -File etg-test-lab/offline/Diagnostics/test_track_v8_o1_cache_census.ps1
```

## #3158 基线与边界

独立树 `C:\workbase\etg-wt-3158-rc109`，输出 `etg-test-lab/runs/offline/` 中 `build-verify-full-99ac255acd1c4d4281a70e692b43f058.json`、`rc109-core.json`、`rc109-affected.json`。调度根 `rc109/` 留 `verify.log`、`core.log`、`affected.log`、`exit.log`。独占临时目录 `C:\workbase\etg-tmp-3158-rc109`；门禁拒绝清理未证明子进程所有权的 scratch，保留阻断，不绕过。已清理本轮 NAS Job 可执行副本和临时编译日志，保留 `C:\workbase\etg-tmp-c106-main\nas-job-lifetime-rlvvtwu4\result.json`；未清历史拒绝项、其他会话或工作树。

| 验证 | 结果 |
| --- | --- |
| 本树 BuildOnly/publicized、Harmony、安装检查 | 构建通过；Harmony 错误、警告、未解动态补丁均 0（30 条既有审核例外）；安装 4/4 过 |
| Core / 历史必测 | 11/11（含 Stage1.6、Stage6.16）/ 12/12 过 |
| Affected（Profiler 样本） | 86 过、O1 失败，退出 1 |
| Full | 696 过、6 败、56 阻塞，超时/缺失/未跑均 0，退出 1。相对 `ecabb1c99` 全部 758 个 ID 一致，7 项修通、无新增失败 |
| game-dll | 12 过、1 败、4 阻塞，退出 1。完整存档夹具 #3165 有 45 条编译错误，元数据通过不代表执行；LifeOrb、#539 缺独立输入，Cannonbalrog、Raiden 受外部/原生边界限制 |
| 工具及其他 | Python 187 项过（`python -B -m unittest discover -s etg-test-lab/support/steam-evidence/offline-regressions`，依赖 Pillow）；本机假进程 NAS Job、Steam 房间策略固定 HEAD 及旧基线负控过。PolicyRelayChecks 需独立 relay 产物未执行；实机入口仅静核 |

- 6 败：O1 #3159、Goop Applied 重发分配 #3160、空槽清理分配 #3161、会话 UI 权限逃逸 #3162（两项）、R2 默认联测 #3167（收入门禁 130 及钱包重绑 13 负控过；R26A 广域投影仍缺 ActiveItemAnswer）。#3163 枪魂服务逃逸、#3164 Steam 字段 ABI 另列，不以旧结构断言当动态验证。
- 691 个已登记领域测试；5 个名称排除及 56 未准入见调度上级 `ag3158-w63/results-dots1/w63_d1_verify_unreg_matrix.md`，未准入仍报 BLOCKED。H4、H2、w6_06、Q1 退役不计通过，H3 留负控。正常通过的 MIXED 随业务实际变更处理，不全面深剥。不把旧失败改绿。中间树 `rc`、`rc108` 的 Bullat 投影回归已在最终树修复；`rc108` 的 N3 内 R15A 一次 6928 B，独立过、最终两条都过，原因未定。

## V2 首批

1. #3159 写集限定 `src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCacheCensus.cs` 与 `etg-test-lab/offline/Diagnostics/test_track_v8_o1_cache_census.ps1`。读三个服务的真实持有者及 `weaponsState.lifeOrb.remoteLifeOrbStates`，保留旧标签、顺序、引用去重、禁用路径、延迟创建和双实例隔离。`C:\workbase\etg-tmp-v2-3159` 下 `red.log`、`red-expanded.log` 复现遗漏及错标签，首版 `o1-01.log` 已过；复验须独立构建与 Harmony、Core、Affected，未通过前不报完成。
2. 再选 Networking 纯协议去反向依赖。Cecil 核 `PacketPlayer.TryValidate` 有 5 条 `IsComplete*` 经 Gameplay 的 `EtgMultiplayerActiveEffectFeedback.cs` 转回 `PacketValidationDispatcher`；先核反射及投影消费者。`PacketEntry` 仍寄存 World；保留 Whole/Slice/Shape、错误包归属、批量 ACK 归还、Harmony ABI、借用缓冲和分配门限，不以移除 partial 为目的。
3. #3048 已关但宝箱仍 partial；#3054 开放却已抽出 CheckpointTransferFlow；#3081/#3083 拟抽类型未见，不从旧票批量重启。仅 #3109 单独合入，不接回整批 W23–25。
