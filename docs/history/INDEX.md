# 历史进度与专题目录

本目录保留数周来的实现、验收、失败和研究记录。文件名日期和旧文中的“当前”不建立今天的权威性。
查最新状态先读 [当前项目状态](../current/PROJECT_STATUS.md)。
历史原件不统一改写，因此其中可能有旧版本号、旧待办或更早的关闭数量。

## 按阶段进入

| 阶段 | 入口 |
| --- | --- |
| 9 月早中旬：基础联机与大量玩法 | [旧 README](root-status/README.md)、[旧进度](root-status/PROGRESS.md)、[旧状态](root-status/PROJECT_STATUS.md) |
| 9 月 22 日：旧范围功能交付 | [功能清单](../feature-completion-2026-09-22.md) |
| 9 月 23-26 日：Boss、前厅、菜单与恢复 | [旧阶段总览](../GOAL_PROGRESS_2026-09-25.md) |
| 9 月 27-30 日：Steam 与真实反馈 | [功能分析](../feature-analysis-20260929/挺进地牢联机Mod功能与特色分析.md)、[Sockets](../STEAMNET_SOCKETS_2026-09-29.md) |
| 10 月 1-8 日：原生流程和 83 项审核 | [逐条需求快照](requirements-20261008.md)、[原 GOAL](root-status/GOAL.md) |
| 10 月 9-11 日：V1-V47 增量 | [实现台账](../../local/sync-implementation-20261009-084000/)、[V47](../../local/sync-implementation-20261009-084000/checkpoint-v47.md) |

## 归档与恢复

根目录旧版文档的原字节、路径和 SHA256 见 [归档清单](root-status/archive-manifest.json)。
旧文内部相对链接仍以原仓库根目录解释；路径依赖的历史重放须在新 scratch 恢复原件。
五份 GOAL_HISTORY 根目录副本仍是既有测试冻结输入，不删除或改写。
大型 build/local 原始数据仍保存在本机，Git 不是完整工作区备份。

## 全部历史文档

共 324 份历史/专题文本。分类是检索辅助，不代表验收状态。
完整哈希目录见 [catalog.json](catalog.json)。

### 大厅、界面与宣传资料

- [lobby-v1/公开房间大厅设计.md](../lobby-v1/%E5%85%AC%E5%BC%80%E6%88%BF%E9%97%B4%E5%A4%A7%E5%8E%85%E8%AE%BE%E8%AE%A1.md)：Steam 公开房间大厅设计
- [lobby-v1/联机大厅功能设计.md](../lobby-v1/%E8%81%94%E6%9C%BA%E5%A4%A7%E5%8E%85%E5%8A%9F%E8%83%BD%E8%AE%BE%E8%AE%A1.md)：挺进地牢多人 Mod：联机大厅功能设计
- [lobby-v1/review-tests/evidence/baseline-output.txt](../lobby-v1/review-tests/evidence/baseline-output.txt)：baseline-output
- [lobby-v1/review-tests/evidence/review-output.txt](../lobby-v1/review-tests/evidence/review-output.txt)：review-output

### 根目录旧进度原件

- [history/root-status/GOAL_HISTORY_2026-10-02.md](root-status/GOAL_HISTORY_2026-10-02.md)：联机 Mod 接续 Goal
- [history/root-status/GOAL_HISTORY_2026-10-03_1900.md](root-status/GOAL_HISTORY_2026-10-03_1900.md)：多人联机 Mod：目标与接续清单
- [history/root-status/GOAL_HISTORY_2026-10-04_before_cleanup.md](root-status/GOAL_HISTORY_2026-10-04_before_cleanup.md)：多人联机 Mod：目标与接续清单
- [history/root-status/GOAL_HISTORY_2026-10-05_before_handoff_cleanup.md](root-status/GOAL_HISTORY_2026-10-05_before_handoff_cleanup.md)：多人联机 Mod：目标与接续清单
- [history/root-status/GOAL_HISTORY_2026-10-06_before_priority_cleanup.md](root-status/GOAL_HISTORY_2026-10-06_before_priority_cleanup.md)：多人联机 Mod：目标与接续清单
- [history/root-status/GOAL.md](root-status/GOAL.md)：多人联机 Mod：目标与任务总账
- [history/root-status/PROGRESS.md](root-status/PROGRESS.md)：PROGRESS
- [history/root-status/PROJECT_STATUS.md](root-status/PROJECT_STATUS.md)：PROJECT_STATUS
- [history/root-status/README.md](root-status/README.md)：EtG Multiplayer Mod — 魔改工程文档

### 同步审计、候选与发布

- [4p-sync-and-rulings-master-2026-09-19.md](../4p-sync-and-rulings-master-2026-09-19.md)：挺进地牢 4 人联机 — 同步与裁定总文档
- [code-review-and-animation-sync-coverage-2026-09-19.md](../code-review-and-animation-sync-coverage-2026-09-19.md)：联机 Mod 代码复审 + 动画同步覆盖盘点（2026-09-19）
- [goal-audit-20261006.md](../goal-audit-20261006.md)：All-Task Review And Next Batch
- [protocol115-candidate-review-20261008.md](../protocol115-candidate-review-20261008.md)：Protocol 115 Diagnostic Candidate Review
- [protocol115-native-postrun-20261008.md](../protocol115-native-postrun-20261008.md)：Protocol 115 Native And Pi Follow-up
- [protocol115-preflight-20261008.md](../protocol115-preflight-20261008.md)：Protocol 115 Preflight
- [r84-candidate-review-20261007.md](../r84-candidate-review-20261007.md)：R84 Candidate Review
- [r85-candidate-review-20261007.md](../r85-candidate-review-20261007.md)：R85 Incremental Candidate Review
- [r86-candidate-review-20261007.md](../r86-candidate-review-20261007.md)：R86 Candidate Review
- [r87-candidate-review-20261007.md](../r87-candidate-review-20261007.md)：R87 Candidate Review
- [r88-candidate-review-20261008.md](../r88-candidate-review-20261008.md)：R88 Diagnostic Candidate Review
- [r88-protocol113-review-20261008.md](../r88-protocol113-review-20261008.md)：R88 Protocol 113 Review Qualifications
- [r90-candidate-review-20261008.md](../r90-candidate-review-20261008.md)：R90 Diagnostic Candidate Review
- [resume-development-after-audit.txt](../resume-development-after-audit.txt)：resume-development-after-audit
- [superpowers/plans/2026-09-06-enemy-sync-followup.md](../superpowers/plans/2026-09-06-enemy-sync-followup.md)：Enemy Sync Follow-up Implementation Plan
- [sync-coverage-audit-goal-20261008.txt](../sync-coverage-audit-goal-20261008.txt)：sync-coverage-audit-goal-20261008

### 网络与 Steam

- [真实Steam联机第二轮排查_2026-09-29.md](../%E7%9C%9F%E5%AE%9ESteam%E8%81%94%E6%9C%BA%E7%AC%AC%E4%BA%8C%E8%BD%AE%E6%8E%92%E6%9F%A5_2026-09-29.md)：2026-09-29 真实 Steam 联机第二轮排查
- [真实Steam联机日志分析与修复_2026-09-29.md](../%E7%9C%9F%E5%AE%9ESteam%E8%81%94%E6%9C%BA%E6%97%A5%E5%BF%97%E5%88%86%E6%9E%90%E4%B8%8E%E4%BF%AE%E5%A4%8D_2026-09-29.md)：2026-09-29 真实 Steam 联机日志分析与修复
- [lobby-v1/Steam联机代码审查.md](../lobby-v1/Steam%E8%81%94%E6%9C%BA%E4%BB%A3%E7%A0%81%E5%AE%A1%E6%9F%A5.md)：Steam 联机代码审查
- [NAS_Steam480迁移记录_2026-10-02.md](../NAS_Steam480%E8%BF%81%E7%A7%BB%E8%AE%B0%E5%BD%95_2026-10-02.md)：NAS Steam 480 端点迁移记录（2026-10-02）
- [r13-steam-capability-2026-09-19.md](../r13-steam-capability-2026-09-19.md)：R13.1 Steam API 能力表（2026-09-19 实测）
- [STEAM_REAL_PLAY_AUDIT_2026-09-26.md](../STEAM_REAL_PLAY_AUDIT_2026-09-26.md)：2026-09-26 真实 Steam 联机问题
- [steam-roguelike-multiplayer.md](../steam-roguelike-multiplayer.md)：Steam 肉鸽联机：低延迟实践、《以撒的结合》与《挺进地牢》4 人 Mod
- [steam-testing-single-device-2026-09-19.md](../steam-testing-single-device-2026-09-19.md)：Steam 联机的单设备测试方案（2026-09-19）
- [STEAMNET_SOCKETS_2026-09-29.md](../STEAMNET_SOCKETS_2026-09-29.md)：SteamNetworkingSockets 迁移测试包（2026-09-29）
- [SteamNetworking联机优化方案_2026-09-27.md](../SteamNetworking%E8%81%94%E6%9C%BA%E4%BC%98%E5%8C%96%E6%96%B9%E6%A1%88_2026-09-27.md)：挺进地牢联机 Mod：Steam Networking 优化方案
- [SteamNetworkingSockets代码修改细则_2026-09-28.md](../SteamNetworkingSockets%E4%BB%A3%E7%A0%81%E4%BF%AE%E6%94%B9%E7%BB%86%E5%88%99_2026-09-28.md)：SteamNetworkingSockets 代码修改细则
- [SteamNetworkingSockets第二轮复审与修改细则_2026-09-28.md](../SteamNetworkingSockets%E7%AC%AC%E4%BA%8C%E8%BD%AE%E5%A4%8D%E5%AE%A1%E4%B8%8E%E4%BF%AE%E6%94%B9%E7%BB%86%E5%88%99_2026-09-28.md)：SteamNetworkingSockets 第二轮复审与修改细则
- [SteamNetworkingSockets第二轮新会话接续提示词_2026-09-28.md](../SteamNetworkingSockets%E7%AC%AC%E4%BA%8C%E8%BD%AE%E6%96%B0%E4%BC%9A%E8%AF%9D%E6%8E%A5%E7%BB%AD%E6%8F%90%E7%A4%BA%E8%AF%8D_2026-09-28.md)：SteamNetworkingSockets 第二轮新会话接续提示词
- [SteamNetworkingSockets第三轮审查_2026-09-28.md](../SteamNetworkingSockets%E7%AC%AC%E4%B8%89%E8%BD%AE%E5%AE%A1%E6%9F%A5_2026-09-28.md)：SteamNetworkingSockets 第三轮审查
- [SteamNetworkingSockets第四轮快速修复记录_2026-09-29.md](../SteamNetworkingSockets%E7%AC%AC%E5%9B%9B%E8%BD%AE%E5%BF%AB%E9%80%9F%E4%BF%AE%E5%A4%8D%E8%AE%B0%E5%BD%95_2026-09-29.md)：第四轮快速修复记录
- [SteamNetworkingSockets第四轮启动提示词_2026-09-29.md](../SteamNetworkingSockets%E7%AC%AC%E5%9B%9B%E8%BD%AE%E5%90%AF%E5%8A%A8%E6%8F%90%E7%A4%BA%E8%AF%8D_2026-09-29.md)：第四轮实施启动提示词
- [SteamNetworkingSockets第四轮审查与后续计划_2026-09-29.md](../SteamNetworkingSockets%E7%AC%AC%E5%9B%9B%E8%BD%AE%E5%AE%A1%E6%9F%A5%E4%B8%8E%E5%90%8E%E7%BB%AD%E8%AE%A1%E5%88%92_2026-09-29.md)：SteamNetworkingSockets 第四轮审查与后续计划
- [SteamNetworkingSockets后续任务与验收清单_2026-09-28.md](../SteamNetworkingSockets%E5%90%8E%E7%BB%AD%E4%BB%BB%E5%8A%A1%E4%B8%8E%E9%AA%8C%E6%94%B6%E6%B8%85%E5%8D%95_2026-09-28.md)：SteamNetworkingSockets 后续任务与验收清单
- [SteamNetworkingSockets迁移策略审计_2026-09-28.md](../SteamNetworkingSockets%E8%BF%81%E7%A7%BB%E7%AD%96%E7%95%A5%E5%AE%A1%E8%AE%A1_2026-09-28.md)：SteamNetworkingSockets 迁移 · P3 opcode 策略审计表（2026-09-28）
- [SteamNetworkingSockets迁移进度_2026-09-27.md](../SteamNetworkingSockets%E8%BF%81%E7%A7%BB%E8%BF%9B%E5%BA%A6_2026-09-27.md)：SteamNetworkingSockets 迁移进度记录
- [SteamNetworkingSockets迁移审查建议_2026-09-28.md](../SteamNetworkingSockets%E8%BF%81%E7%A7%BB%E5%AE%A1%E6%9F%A5%E5%BB%BA%E8%AE%AE_2026-09-28.md)：SteamNetworkingSockets 迁移审查与下一步建议
- [SteamNetworkingSockets迁移实施方案_2026-09-27.md](../SteamNetworkingSockets%E8%BF%81%E7%A7%BB%E5%AE%9E%E6%96%BD%E6%96%B9%E6%A1%88_2026-09-27.md)：挺进地牢联机 Mod：SteamNetworkingSockets 迁移实施方案
- [SteamNetworkingSockets双账号managed测试准备_2026-09-28.md](../SteamNetworkingSockets%E5%8F%8C%E8%B4%A6%E5%8F%B7managed%E6%B5%8B%E8%AF%95%E5%87%86%E5%A4%87_2026-09-28.md)：SteamNetworkingSockets 双账号 managed 测试准备
- [SteamNetworkingSockets新会话接续提示词_2026-09-28.md](../SteamNetworkingSockets%E6%96%B0%E4%BC%9A%E8%AF%9D%E6%8E%A5%E7%BB%AD%E6%8F%90%E7%A4%BA%E8%AF%8D_2026-09-28.md)：SteamNetworkingSockets 新会话接续提示词
- [SteamNetworkingSockets虚拟机部署交接_2026-09-28.md](../SteamNetworkingSockets%E8%99%9A%E6%8B%9F%E6%9C%BA%E9%83%A8%E7%BD%B2%E4%BA%A4%E6%8E%A5_2026-09-28.md)：SteamNetworkingSockets 虚拟机部署进度与交接
- [SteamNetworkingSockets虚拟机双账号测试方案_2026-09-28.md](../SteamNetworkingSockets%E8%99%9A%E6%8B%9F%E6%9C%BA%E5%8F%8C%E8%B4%A6%E5%8F%B7%E6%B5%8B%E8%AF%95%E6%96%B9%E6%A1%88_2026-09-28.md)：SteamNetworkingSockets 虚拟机双账号测试方案
- [weak-network-revival-20261006.md](../weak-network-revival-20261006.md)：Weak-Network Revival Receipt

### 性能、时钟与预算

- [host-stutter-sync-plan-v2.md](../host-stutter-sync-plan-v2.md)：主机卡顿与敌人、弹幕同步修复方案 v2
- [probe-clock-handoff-20261005.md](../probe-clock-handoff-20261005.md)：普通时钟与测试时钟交接
- [r6-work-budget-2026-09-14.md](../r6-work-budget-2026-09-14.md)：R6-A：统一工作预算与正确度量（首个 R6 增量）
- [r87-client-stutter-20261007.md](../r87-client-stutter-20261007.md)：R87 Client Combat Stutter

### 原生流程、世界与故障回归

- [environment-replay-ordering-20261004.md](../environment-replay-ordering-20261004.md)：环境回放顺序修复与证据边界
- [fireplace-authority-20261005.md](../fireplace-authority-20261005.md)：壁炉权威状态候选：2026-10-05
- [floor-loading-closure-20261006.md](../floor-loading-closure-20261006.md)：Floor Loading Acceptance and Round 67
- [floor-transition-window-20261006.md](../floor-transition-window-20261006.md)：Floor Transition Preload Window
- [fullrun-coop-water-20261005.md](../fullrun-coop-water-20261005.md)：普通FullRun协作与固定水桶测试
- [fullrun-coverage-report-20261005.md](../fullrun-coverage-report-20261005.md)：FullRun Coverage Report
- [goal-handoff-20261005.md](../goal-handoff-20261005.md)：新会话Goal提示词
- [goal-handoff-20261006-r79.md](../goal-handoff-20261006-r79.md)：第79轮后跨会话接续
- [goal-handoff-20261006.md](../goal-handoff-20261006.md)：2026-10-06 新会话接续
- [goal-handoff-20261008-2240.md](../goal-handoff-20261008-2240.md)：Goal Handoff: 2026-10-08 22:40
- [native-batch-20261006.md](../native-batch-20261006.md)：10-06全量清单后的普通路线批次
- [normal-fullrun-abbey-20261005.md](../normal-fullrun-abbey-20261005.md)：Ordinary Abbey Route: Offline Verification
- [normal-fullrun-fireplace-20261005.md](../normal-fullrun-fireplace-20261005.md)：普通 FullRun 壁炉支线
- [pi-floor-loading-review-20261005.md](../pi-floor-loading-review-20261005.md)：客机加载调查：主代理复核
- [r6-p14-environment-index-2026-09-14.md](../r6-p14-environment-index-2026-09-14.md)：R6-P14 交付记录：环境索引查询缓存 + 对象移动的脏更新（2026-09-14）
- [r80-batch.md](../r80-batch.md)：R80 Candidate Review
- [r80-room-camera.md](../r80-room-camera.md)：R80 Room Camera Evidence
- [r81-batch-20261007.md](../r81-batch-20261007.md)：R81 candidate review
- [r82-batch-20261007.md](../r82-batch-20261007.md)：R82 identity and capture correction
- [r83-batch-20261007.md](../r83-batch-20261007.md)：R83 native diagnostic run
- [r84-batch-20261007.md](../r84-batch-20261007.md)：R84 Native Result
- [r85-batch-20261007.md](../r85-batch-20261007.md)：R85 Native Result

### 早期总览、需求与阶段进度

- [agent-execution-prompt-2026-09-19.md](../agent-execution-prompt-2026-09-19.md)：Agent 执行提示词 — 挺进地牢联机 Mod TODO 推进
- [agent-execution-prompt-2026-09-21.md](../agent-execution-prompt-2026-09-21.md)：Agent 执行提示词 — 挺进地牢联机 Mod 收尾推进（2026-09-21 版）
- [execution-todo-2026-09-19.md](../execution-todo-2026-09-19.md)：挺进地牢联机 Mod — 执行 TODO 清单
- [execution-todo-2026-09-19.pre-backfill-20260921.md](../execution-todo-2026-09-19.pre-backfill-20260921.md)：挺进地牢联机 Mod — 执行 TODO 清单
- [execution-todo-2026-09-19.pre-dedup-20260922-015423.md](../execution-todo-2026-09-19.pre-dedup-20260922-015423.md)：挺进地牢联机 Mod — 执行 TODO 清单
- [execution-todo-2026-09-19.pre-merge4-015521.md](../execution-todo-2026-09-19.pre-merge4-015521.md)：挺进地牢联机 Mod — 执行 TODO 清单
- [execution-todo-2026-09-19.pre-reorg-015602.md](../execution-todo-2026-09-19.pre-reorg-015602.md)：挺进地牢联机 Mod — 执行 TODO 清单
- [execution-todo-2026-09-19.RECOVERED.md](../execution-todo-2026-09-19.RECOVERED.md)：挺进地牢联机 Mod — 执行 TODO 清单
- [execution-todo-2026-09-19.RECOVERY-REPORT.md](../execution-todo-2026-09-19.RECOVERY-REPORT.md)：台账恢复报告 `execution-todo-2026-09-19.md`
- [execution-todo-2026-09-19.stub-20260921-0320.md](../execution-todo-2026-09-19.stub-20260921-0320.md)：execution-todo-2026-09-19.stub-20260921-0320
- [execution-todo-2026-09-21.md](../execution-todo-2026-09-21.md)：execution-todo-2026-09-21
- [feature-analysis-20260929/挺进地牢联机Mod功能与特色分析.md](../feature-analysis-20260929/%E6%8C%BA%E8%BF%9B%E5%9C%B0%E7%89%A2%E8%81%94%E6%9C%BAMod%E5%8A%9F%E8%83%BD%E4%B8%8E%E7%89%B9%E8%89%B2%E5%88%86%E6%9E%90.md)：挺进地牢联机 Mod：功能与特色分析
- [feature-completion-2026-09-22.md](../feature-completion-2026-09-22.md)：挺进地牢四人联机 Mod — 已完成功能清单（截至 2026-09-22）
- [GOAL_PROGRESS_2026-09-25.md](../GOAL_PROGRESS_2026-09-25.md)：联机 Mod 目标与实时进度
- [nonhost-progressive-lag-analysis-2026-09-19.md](../nonhost-progressive-lag-analysis-2026-09-19.md)：非主机随战斗加深越来越卡 — 真实联机日志分析（2026-09-19）
- [progress-v4-2026-09-24.md](../progress-v4-2026-09-24.md)：v4 收尾进度记录（2026-09-24，实时更新）
- [REAL_PLAY_FIX_PROGRESS_2026-09-26.md](../REAL_PLAY_FIX_PROGRESS_2026-09-26.md)：联机实测五项问题：当前任务进度
- [session-goal-01a105d3.md](../session-goal-01a105d3.md)：持续目标：01a105d3-942c-7690-8767-a4f6b6094fe0

### 战斗、Boss 与可见效果

- [bashellisk-death-20261007.md](../bashellisk-death-20261007.md)：Bashellisk Death Presentation
- [BOSS_INTRO_AUDIT_2026-09-26.md](../BOSS_INTRO_AUDIT_2026-09-26.md)：Boss 入场表现审查
- [boss-bar-membership-20261005.md](../boss-bar-membership-20261005.md)：Boss Bar Membership: Candidate Repair
- [boss-enemy-visual-parity-matrix-2026-09-23.md](../boss-enemy-visual-parity-matrix-2026-09-23.md)：Boss / 小怪 四端视觉一致性矩阵（自动生成，读数全部来自实跑）
- [boss-wall-replay-20261005.md](../boss-wall-replay-20261005.md)：Boss Wall Replay And Combined Live Batch
- [bossrush-batch-20261006.md](../bossrush-batch-20261006.md)：Boss Rush candidate, 2026-10-06
- [bossrush-victory-input-20261007.md](../bossrush-victory-input-20261007.md)：Boss Rush Victory Input Candidate
- [death-anim-and-charge-shot-gaps-2026-09-19.md](../death-anim-and-charge-shot-gaps-2026-09-19.md)：两个已确认的联机表现缺口（2026-09-19）
- [etg-boss-detailed-catalog-2026-09-23.md](../etg-boss-detailed-catalog-2026-09-23.md)：Enter the Gungeon Boss 详细资料库
- [etg-boss-enemy-wiki-catalog-2026-09-23.md](../etg-boss-enemy-wiki-catalog-2026-09-23.md)：Enter the Gungeon Boss / 小怪资料库
- [goal-boss-enemy-visual-parity-2026-09-22.md](../goal-boss-enemy-visual-parity-2026-09-22.md)：GOAL 提示词：四端「Boss / 小怪」表现一致性修复与全量测试（2026-09-22 交接）
- [goal-boss-enemy-visual-parity-2026-09-23.md](../goal-boss-enemy-visual-parity-2026-09-23.md)：goal-boss-enemy-visual-parity-2026-09-23
- [goal-boss-enemy-visual-parity-v3-2026-09-23.md](../goal-boss-enemy-visual-parity-v3-2026-09-23.md)：Enter the Gungeon 联机 Mod —— Boss/小怪四端视觉一致性 **v3**（判据口径 / 影子残项 / 场景稳定）
- [goal-boss-enemy-visual-parity-v4-2026-09-24.md](../goal-boss-enemy-visual-parity-v4-2026-09-24.md)：Enter the Gungeon 联机 Mod —— Boss/小怪四端视觉一致性 **v4**（判据运动感知 / 现场四个缺陷 / 收尾）
- [gull-corpse-shadow-20261007.md](../gull-corpse-shadow-20261007.md)：Gull Corpse Shadow Candidate
- [high-priest-darkness-20261007.md](../high-priest-darkness-20261007.md)：High Priest Darkness: Native Counterexample
- [HighPriest原生头部与子部件边界_2026-10-02.md](../HighPriest%E5%8E%9F%E7%94%9F%E5%A4%B4%E9%83%A8%E4%B8%8E%E5%AD%90%E9%83%A8%E4%BB%B6%E8%BE%B9%E7%95%8C_2026-10-02.md)：High Priest 原生头部与子部件边界：OMP交付的主助手复核
- [jammed-visual-retry-20261005.md](../jammed-visual-retry-20261005.md)：Jammed外观恢复：候选修复
- [normal-fullrun-boss-egress-20261004.md](../normal-fullrun-boss-egress-20261004.md)：Normal Full-Run Boss Egress
- [pi-bashellisk-integration-review-20261008.md](../pi-bashellisk-integration-review-20261008.md)：Pi Bashellisk Integration Review - 2026-10-08
- [r5-boss-retiring-2026-09-14.md](../r5-boss-retiring-2026-09-14.md)：R5 第七增量：Boss 死亡演出接入 RetiringVisualLedger（计划 8.5.4，R5-E02 Boss 分支）
- [r5-retiring-visual-2026-09-14.md](../r5-retiring-visual-2026-09-14.md)：R5 第六增量：RetiringVisual 生命周期与三个终态延迟指标（计划 8.5.3/8.5.4/8.6，R5-E01/E02）
- [r80-gull-review.md](../r80-gull-review.md)：R80 Gull Outro Review (2026-10-06)
- [r80-meduzi-egress.md](../r80-meduzi-egress.md)：R80 Meduzi egress: unresolved cause, stronger observations
- [r81-native-corpse-capture.md](../r81-native-corpse-capture.md)：R81 Native Corpse Capture
- [r87-bashellisk-worker.md](../r87-bashellisk-worker.md)：R87 Bashellisk Worker — Native Particle Death Effect Represented
- [r87-boss-parts-worker.md](../r87-boss-parts-worker.md)：R87 Boss-Parts Worker Audit (shared body/children path)
- [r87-boss-visual-batch-20261007.md](../r87-boss-visual-batch-20261007.md)：R87 Boss Visual Repair Batch
- [r87-cannonbalrog-visuals-20261007.md](../r87-cannonbalrog-visuals-20261007.md)：Cannonbalrog Visual Candidates
- [r87-dragun-implementation.md](../r87-dragun-implementation.md)：R87 Dragun intro hand-poof + eye effects — implementation (opcode 0xBB)
- [r87-dragun-verification.md](../r87-dragun-verification.md)：R87 Dragun — verification (NOT an implementation)
- [r87-meduzi-muzzle-20261007.md](../r87-meduzi-muzzle-20261007.md)：Meduzi Rotating-Shot Muzzle Candidate
- [r87-mimic-beam.md](../r87-mimic-beam.md)：R87 — BossDoorMimic (Door Lord) laser-beam visual lane
- [r87-mine-flayer-trails-20261007.md](../r87-mine-flayer-trails-20261007.md)：Mine Flayer Trail Candidate
- [r87-r86-visual-qualification.md](../r87-r86-visual-qualification.md)：R87 / R86 Visual Evidence Qualification (round 3 — conservative, corrected)
- [r87-statue-combat-trails.md](../r87-statue-combat-trails.md)：R87 Statue Combat Trails — BossStatueController Red Eye Trails (WORLD-point)
- [r88-beam-body-review-20261008.md](../r88-beam-body-review-20261008.md)：R88 independent read-only review — beam & boss-body lanes
- [r88-particle-trail-review-20261008.md](../r88-particle-trail-review-20261008.md)：R88 Particle Trail And Cannonbalrog Smoke Source Review
- [r89-bashellisk-resource-diagnostics-20261008.md](../r89-bashellisk-resource-diagnostics-20261008.md)：R89 Bashellisk Resource Failure Diagnostics
- [r89-demon-wall-death-20261008.md](../r89-demon-wall-death-20261008.md)：R89 Wallmonger Death Candidate
- [room-death-body-receipts-20261007.md](../room-death-body-receipts-20261007.md)：Room Death Body Receipts
- [visual-sync-verification-2026-09-19.md](../visual-sync-verification-2026-09-19.md)：画面同步核验（截图法）- 2026-09-19
- [wall-death-diagnostics-20261007.md](../wall-death-diagnostics-20261007.md)：R83 Wallmonger Investigation

### 专题研究与操作参考

- [联机代码审查与优化建议_2026-09-24.md](../../%E8%81%94%E6%9C%BA%E4%BB%A3%E7%A0%81%E5%AE%A1%E6%9F%A5%E4%B8%8E%E4%BC%98%E5%8C%96%E5%BB%BA%E8%AE%AE_2026-09-24.md)：挺进地牢联机 Mod：代码审查与体验优化建议
- [审查意见_给oh-my-pi_2026-09-25.md](../../%E5%AE%A1%E6%9F%A5%E6%84%8F%E8%A7%81_%E7%BB%99oh-my-pi_2026-09-25.md)：联机大厅改动审查意见（给 oh my pi，2026-09-25 01:30）
- [主机卡顿原因分析.md](../../%E4%B8%BB%E6%9C%BA%E5%8D%A1%E9%A1%BF%E5%8E%9F%E5%9B%A0%E5%88%86%E6%9E%90.md)：主机卡顿原因分析报告
- [_p57.md](../_p57.md)：_p57
- [比较条件与原生存储启动阻断_2026-10-02.md](../%E6%AF%94%E8%BE%83%E6%9D%A1%E4%BB%B6%E4%B8%8E%E5%8E%9F%E7%94%9F%E5%AD%98%E5%82%A8%E5%90%AF%E5%8A%A8%E9%98%BB%E6%96%AD_2026-10-02.md)：比较条件校验与原生存储启动阻断（2026-10-02）
- [踩踏机关门同步契约_2026-10-02.md](../%E8%B8%A9%E8%B8%8F%E6%9C%BA%E5%85%B3%E9%97%A8%E5%90%8C%E6%AD%A5%E5%A5%91%E7%BA%A6_2026-10-02.md)：踩踏机关门同步契约（部分接入，未实机验收）
- [参考资料辩证复核_2026-10-01.md](../%E5%8F%82%E8%80%83%E8%B5%84%E6%96%99%E8%BE%A9%E8%AF%81%E5%A4%8D%E6%A0%B8_2026-10-01.md)：参考资料辩证复核（2026-10-01）
- [参考资料与当前实现对照_2026-10-02.md](../%E5%8F%82%E8%80%83%E8%B5%84%E6%96%99%E4%B8%8E%E5%BD%93%E5%89%8D%E5%AE%9E%E7%8E%B0%E5%AF%B9%E7%85%A7_2026-10-02.md)：参考资料与当前实现对照（2026-10-02）
- [大厅停滞转储初审_2026-10-04.md](../%E5%A4%A7%E5%8E%85%E5%81%9C%E6%BB%9E%E8%BD%AC%E5%82%A8%E5%88%9D%E5%AE%A1_2026-10-04.md)：大厅停滞转储初审
- [发布说明_v0.9.6-p95.md](../%E5%8F%91%E5%B8%83%E8%AF%B4%E6%98%8E_v0.9.6-p95.md)：v0.9.6 / 协议 95 测试包
- [翻桌方向与金币恢复批次_2026-10-03.md](../%E7%BF%BB%E6%A1%8C%E6%96%B9%E5%90%91%E4%B8%8E%E9%87%91%E5%B8%81%E6%81%A2%E5%A4%8D%E6%89%B9%E6%AC%A1_2026-10-03.md)：翻桌方向与金币恢复批次
- [复活快照对象归属_2026-10-02.md](../%E5%A4%8D%E6%B4%BB%E5%BF%AB%E7%85%A7%E5%AF%B9%E8%B1%A1%E5%BD%92%E5%B1%9E_2026-10-02.md)：复活快照对象归属
- [副屏测试布局_2026-10-03.md](../%E5%89%AF%E5%B1%8F%E6%B5%8B%E8%AF%95%E5%B8%83%E5%B1%80_2026-10-03.md)：副屏测试布局
- [隔离测试安全补强_2026-10-01.md](../%E9%9A%94%E7%A6%BB%E6%B5%8B%E8%AF%95%E5%AE%89%E5%85%A8%E8%A1%A5%E5%BC%BA_2026-10-01.md)：隔离测试安全补强（2026-10-01）
- [恢复会话与原生夹具证据_2026-10-03.md](../%E6%81%A2%E5%A4%8D%E4%BC%9A%E8%AF%9D%E4%B8%8E%E5%8E%9F%E7%94%9F%E5%A4%B9%E5%85%B7%E8%AF%81%E6%8D%AE_2026-10-03.md)：接续证据：事务批次与原生私有夹具
- [机关门房间序号屏障_2026-10-02.md](../%E6%9C%BA%E5%85%B3%E9%97%A8%E6%88%BF%E9%97%B4%E5%BA%8F%E5%8F%B7%E5%B1%8F%E9%9A%9C_2026-10-02.md)：机关门房间序号屏障
- [机关门客机接触采集复核_2026-10-02.md](../%E6%9C%BA%E5%85%B3%E9%97%A8%E5%AE%A2%E6%9C%BA%E6%8E%A5%E8%A7%A6%E9%87%87%E9%9B%86%E5%A4%8D%E6%A0%B8_2026-10-02.md)：机关门客机接触采集复核（2026-10-02）
- [机关门扫掠夹具恢复_2026-10-03.md](../%E6%9C%BA%E5%85%B3%E9%97%A8%E6%89%AB%E6%8E%A0%E5%A4%B9%E5%85%B7%E6%81%A2%E5%A4%8D_2026-10-03.md)：机关门扫掠夹具恢复
- [机关门有序撤销_2026-10-02.md](../%E6%9C%BA%E5%85%B3%E9%97%A8%E6%9C%89%E5%BA%8F%E6%92%A4%E9%94%80_2026-10-02.md)：机关门有序撤销
- [接续验收清单_2026-10-01.md](../%E6%8E%A5%E7%BB%AD%E9%AA%8C%E6%94%B6%E6%B8%85%E5%8D%95_2026-10-01.md)：接续验收清单
- [巨龙后滚动落点失败_2026-10-04.md](../%E5%B7%A8%E9%BE%99%E5%90%8E%E6%BB%9A%E5%8A%A8%E8%90%BD%E7%82%B9%E5%A4%B1%E8%B4%A5_2026-10-04.md)：巨龙后滚动落点失败
- [联机参考资料外链核验_2026-09-30.md](../%E8%81%94%E6%9C%BA%E5%8F%82%E8%80%83%E8%B5%84%E6%96%99%E5%A4%96%E9%93%BE%E6%A0%B8%E9%AA%8C_2026-09-30.md)：联机参考资料外链核验
- [联机手感优化评估_2026-09-30.md](../%E8%81%94%E6%9C%BA%E6%89%8B%E6%84%9F%E4%BC%98%E5%8C%96%E8%AF%84%E4%BC%B0_2026-09-30.md)：联机手感优化评估
- [联机延迟证据分析_2026-09-30.md](../%E8%81%94%E6%9C%BA%E5%BB%B6%E8%BF%9F%E8%AF%81%E6%8D%AE%E5%88%86%E6%9E%90_2026-09-30.md)：联机延迟证据分析
- [平台承载回归分析_2026-10-02_060513.md](../%E5%B9%B3%E5%8F%B0%E6%89%BF%E8%BD%BD%E5%9B%9E%E5%BD%92%E5%88%86%E6%9E%90_2026-10-02_060513.md)：平台承载回归与体验边界
- [平台支撑回归分析_2026-10-02_055259.md](../%E5%B9%B3%E5%8F%B0%E6%94%AF%E6%92%91%E5%9B%9E%E5%BD%92%E5%88%86%E6%9E%90_2026-10-02_055259.md)：平台支撑回归与体验边界
- [破坏重放完成判定_2026-10-02.md](../%E7%A0%B4%E5%9D%8F%E9%87%8D%E6%94%BE%E5%AE%8C%E6%88%90%E5%88%A4%E5%AE%9A_2026-10-02.md)：破坏重放完成判定
- [任务交接_2026-09-30_联机手感优化与四通道验收.md](../%E4%BB%BB%E5%8A%A1%E4%BA%A4%E6%8E%A5_2026-09-30_%E8%81%94%E6%9C%BA%E6%89%8B%E6%84%9F%E4%BC%98%E5%8C%96%E4%B8%8E%E5%9B%9B%E9%80%9A%E9%81%93%E9%AA%8C%E6%94%B6.md)：EtG Multiplayer 交接：联机手感优化与四通道验收
- [任务交接_2026-09-30_同PC480实测与游戏转发.md](../%E4%BB%BB%E5%8A%A1%E4%BA%A4%E6%8E%A5_2026-09-30_%E5%90%8CPC480%E5%AE%9E%E6%B5%8B%E4%B8%8E%E6%B8%B8%E6%88%8F%E8%BD%AC%E5%8F%91.md)：EtG Multiplayer 任务交接：同 PC 480 实测与真实游戏转发
- [入房调用链与隔离阻断_2026-10-02.md](../%E5%85%A5%E6%88%BF%E8%B0%83%E7%94%A8%E9%93%BE%E4%B8%8E%E9%9A%94%E7%A6%BB%E9%98%BB%E6%96%AD_2026-10-02.md)：入房调用链修复、冻结与隔离阻断（2026-10-02）
- [生成调度真实对照_2026-09-30.md](../%E7%94%9F%E6%88%90%E8%B0%83%E5%BA%A6%E7%9C%9F%E5%AE%9E%E5%AF%B9%E7%85%A7_2026-09-30.md)：生成调度真实对照
- [实跑体验分析_2026-10-02_004852.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_004852.md)：实跑体验分析：2026-10-02 00:48
- [实跑体验分析_2026-10-02_010839.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_010839.md)：实跑体验分析：2026-10-02 01:08
- [实跑体验分析_2026-10-02_011911_012053.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_011911_012053.md)：默认复现与单线程诊断体验分析
- [实跑体验分析_2026-10-02_012614_015512.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_012614_015512.md)：强化采样、细分计时与整房间镜头
- [实跑体验分析_2026-10-02_021556.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_021556.md)：结算页登记优化后的双端体验
- [实跑体验分析_2026-10-02_022438.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_022438.md)：五层战斗与结局入口失败分析
- [实跑体验分析_2026-10-02_025833_031316.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_025833_031316.md)：启动停滞与图形后端诊断
- [实跑体验分析_2026-10-02_032655.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_032655.md)：03:26 五层实跑体验与后续候选
- [实跑体验分析_2026-10-02_035231.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_035231.md)：035231 五层复测与 041052 隔离启动分析
- [实跑体验分析_2026-10-02_042109.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_042109.md)：042109 五层实跑体验与后续诊断
- [实跑体验分析_2026-10-02_044345.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_044345.md)：044345 五层失败与 050213 隔离启动体验分析
- [实跑体验分析_2026-10-02_050939.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_050939.md)：050939 五层复测与后续夹具检查
- [实跑体验分析_2026-10-02_053827.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_053827.md)：053827 启动停滞体验分析
- [实跑体验分析_2026-10-02_060536.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_060536.md)：060536 五层实跑与体验分析
- [实跑体验分析_2026-10-02_063117.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_063117.md)：063117 实跑与接收分配回归
- [实跑体验分析_2026-10-02_063659.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_063659.md)：063659 双端实跑体验分析
- [实跑体验分析_2026-10-02_065753.md](../%E5%AE%9E%E8%B7%91%E4%BD%93%E9%AA%8C%E5%88%86%E6%9E%90_2026-10-02_065753.md)：065753 实跑体验与终局搜索修正
- [输入与远端呈现对照_2026-10-01.md](../%E8%BE%93%E5%85%A5%E4%B8%8E%E8%BF%9C%E7%AB%AF%E5%91%88%E7%8E%B0%E5%AF%B9%E7%85%A7_2026-10-01.md)：输入与远端呈现对照
- [吞枪机原生完成与复用保护_2026-10-03.md](../%E5%90%9E%E6%9E%AA%E6%9C%BA%E5%8E%9F%E7%94%9F%E5%AE%8C%E6%88%90%E4%B8%8E%E5%A4%8D%E7%94%A8%E4%BF%9D%E6%8A%A4_2026-10-03.md)：吞枪机原生完成与复用保护
- [外部截图终局诊断_2026-10-04.md](../%E5%A4%96%E9%83%A8%E6%88%AA%E5%9B%BE%E7%BB%88%E5%B1%80%E8%AF%8A%E6%96%AD_2026-10-04.md)：外部截图终局诊断
- [玩家弹幕时间变色证据_2026-10-02.md](../%E7%8E%A9%E5%AE%B6%E5%BC%B9%E5%B9%95%E6%97%B6%E9%97%B4%E5%8F%98%E8%89%B2%E8%AF%81%E6%8D%AE_2026-10-02.md)：玩家弹幕时间变色证据
- [玩家弹体渲染复用回归_2026-10-02.md](../%E7%8E%A9%E5%AE%B6%E5%BC%B9%E4%BD%93%E6%B8%B2%E6%9F%93%E5%A4%8D%E7%94%A8%E5%9B%9E%E5%BD%92_2026-10-02.md)：玩家弹体渲染容器复用回归
- [新会话接续_2026-10-03_1900.md](../%E6%96%B0%E4%BC%9A%E8%AF%9D%E6%8E%A5%E7%BB%AD_2026-10-03_1900.md)：新会话接续：完整多人 Mod
- [修正版远端展示ABBA_2026-10-01.md](../%E4%BF%AE%E6%AD%A3%E7%89%88%E8%BF%9C%E7%AB%AF%E5%B1%95%E7%A4%BAABBA_2026-10-01.md)：修正版远端展示 ABBA
- [音乐实机与终局失败_2026-10-04.md](../%E9%9F%B3%E4%B9%90%E5%AE%9E%E6%9C%BA%E4%B8%8E%E7%BB%88%E5%B1%80%E5%A4%B1%E8%B4%A5_2026-10-04.md)：音乐实机与终局失败
- [预警特效同步审计_2026-10-01.md](../%E9%A2%84%E8%AD%A6%E7%89%B9%E6%95%88%E5%90%8C%E6%AD%A5%E5%AE%A1%E8%AE%A1_2026-10-01.md)：攻击预警特效同步审计（2026-10-01）
- [原生存储静态路径增量_2026-10-02.md](../%E5%8E%9F%E7%94%9F%E5%AD%98%E5%82%A8%E9%9D%99%E6%80%81%E8%B7%AF%E5%BE%84%E5%A2%9E%E9%87%8F_2026-10-02.md)：原生存储静态路径增量（2026-10-02）
- [原生存储元数据候选_2026-10-02.md](../%E5%8E%9F%E7%94%9F%E5%AD%98%E5%82%A8%E5%85%83%E6%95%B0%E6%8D%AE%E5%80%99%E9%80%89_2026-10-02.md)：原生存储元数据候选
- [圆形浮台候选回归_2026-10-02.md](../%E5%9C%86%E5%BD%A2%E6%B5%AE%E5%8F%B0%E5%80%99%E9%80%89%E5%9B%9E%E5%BD%92_2026-10-02.md)：圆形浮台候选回归
- [真实反馈初审_2026-10-04.md](../%E7%9C%9F%E5%AE%9E%E5%8F%8D%E9%A6%88%E5%88%9D%E5%AE%A1_2026-10-04.md)：2026-10-03 真实联机反馈初审
- [真实联机日志分析_20261002.md](../%E7%9C%9F%E5%AE%9E%E8%81%94%E6%9C%BA%E6%97%A5%E5%BF%97%E5%88%86%E6%9E%90_20261002.md)：20261002 用户真实联机日志：七项问题与流畅度分析
- [正式存档树审计批次_2026-10-03.md](../%E6%AD%A3%E5%BC%8F%E5%AD%98%E6%A1%A3%E6%A0%91%E5%AE%A1%E8%AE%A1%E6%89%B9%E6%AC%A1_2026-10-03.md)：正式存档树审计批次（2026-10-03）
- [终局第14区域复验_2026-10-04.md](../%E7%BB%88%E5%B1%80%E7%AC%AC14%E5%8C%BA%E5%9F%9F%E5%A4%8D%E9%AA%8C_2026-10-04.md)：终局第14区域复验
- [终局第16区域落点失败_2026-10-04.md](../%E7%BB%88%E5%B1%80%E7%AC%AC16%E5%8C%BA%E5%9F%9F%E8%90%BD%E7%82%B9%E5%A4%B1%E8%B4%A5_2026-10-04.md)：终局第16区域落点失败
- [终局碰撞观察与液体字段修正_2026-10-04.md](../%E7%BB%88%E5%B1%80%E7%A2%B0%E6%92%9E%E8%A7%82%E5%AF%9F%E4%B8%8E%E6%B6%B2%E4%BD%93%E5%AD%97%E6%AE%B5%E4%BF%AE%E6%AD%A3_2026-10-04.md)：终局碰撞观察与液体字段修正
- [终局预滚延迟判定_2026-10-04.md](../%E7%BB%88%E5%B1%80%E9%A2%84%E6%BB%9A%E5%BB%B6%E8%BF%9F%E5%88%A4%E5%AE%9A_2026-10-04.md)：终局预滚延迟判定
- [主屏切换与中止轮审计_2026-10-03.md](../%E4%B8%BB%E5%B1%8F%E5%88%87%E6%8D%A2%E4%B8%8E%E4%B8%AD%E6%AD%A2%E8%BD%AE%E5%AE%A1%E8%AE%A1_2026-10-03.md)：主屏切换与中止轮审计
- [装备领取确切收据与重试边界_2026-10-03.md](../%E8%A3%85%E5%A4%87%E9%A2%86%E5%8F%96%E7%A1%AE%E5%88%87%E6%94%B6%E6%8D%AE%E4%B8%8E%E9%87%8D%E8%AF%95%E8%BE%B9%E7%95%8C_2026-10-03.md)：装备领取确切收据与重试边界
- [adversarial-review-2026-09-11.md](../adversarial-review-2026-09-11.md)：四人联机 Mod 对抗式审查
- [assembly-walk-20261007.md](../assembly-walk-20261007.md)：Assembly Walk And Incremental Candidate Review
- [batch-review-and-maintenance-20261004.md](../batch-review-and-maintenance-20261004.md)：Batch review and build maintenance, 2026-10-04
- [combined-live-20261005.md](../combined-live-20261005.md)：p102至p104 普通游玩批次证据
- [continue-after-r1-prompt-2026-09-13.md](../continue-after-r1-prompt-2026-09-13.md)：R1 交付后的继续开发提示词
- [crest-completion-replay-20261005.md](../crest-completion-replay-20261005.md)：Crest Door Completion Replay Candidate
- [crest-confirmed-offering-20261005.md](../crest-confirmed-offering-20261005.md)：Confirmed Crest Instance Guard
- [crest-replay-inventory-20261005.md](../crest-replay-inventory-20261005.md)：Deferred Crest Replay Inventory Guard
- [door-state-preload-20261006.md](../door-state-preload-20261006.md)：Door State Preload And Replay
- [DUNGEON_AUTHORITY_FIX_2026-09-27.md](../DUNGEON_AUTHORITY_FIX_2026-09-27.md)：四人地图生成不同步修复记录
- [enemy-presence-20261005.md](../enemy-presence-20261005.md)：敌人原生存在状态与普通通关复测
- [explosive-enemy-research-20261004.md](../explosive-enemy-research-20261004.md)：爆炸怪物同步调查（进行中）
- [Gallery命名与撞击特效主复核_2026-10-03.md](../Gallery%E5%91%BD%E5%90%8D%E4%B8%8E%E6%92%9E%E5%87%BB%E7%89%B9%E6%95%88%E4%B8%BB%E5%A4%8D%E6%A0%B8_2026-10-03.md)：Gallery 命名与撞击特效主复核
- [host-explosion-capture-hook-review-20261004.md](../host-explosion-capture-hook-review-20261004.md)：Host explosion VFX capture — hook design review (read-only, 2026-10-04)
- [isaac-coop-lessons-20261008.md](../isaac-coop-lessons-20261008.md)：Isaac Co-op Lessons For The Current Mod
- [kickable-authority-20261005.md](../kickable-authority-20261005.md)：水桶踢动权威候选：2026-10-05
- [mainline-route-scope-20261006.md](../mainline-route-scope-20261006.md)：Mainline Route Scope
- [modding-guide-reuse-20261008.md](../modding-guide-reuse-20261008.md)：ETG Modding Guide Reuse Review
- [native-generation-trace-20261005.md](../native-generation-trace-20261005.md)：原生换层阶段诊断
- [next-round-implementation-plan-2026-09-13.md](../next-round-implementation-plan-2026-09-13.md)：四人联机 Mod 下一轮增量开发实施计划
- [nonhost-lag-consolidated-2026-09-19.md](../nonhost-lag-consolidated-2026-09-19.md)：非主机越打越卡：合并根因分析 + 证据复核 + 修复方案（2026-09-19）
- [nonhost-lag-raw-archive-2026-09-19.md](../nonhost-lag-raw-archive-2026-09-19.md)：非主机卡顿 —— 真实联机日志归档（V-1）
- [OMP五项调查主审_2026-10-03.md](../OMP%E4%BA%94%E9%A1%B9%E8%B0%83%E6%9F%A5%E4%B8%BB%E5%AE%A1_2026-10-03.md)：五项 OMP 调查主审
- [pi-review-wave-20261008.md](../pi-review-wave-20261008.md)：Pi Review Wave: 2026-10-08
- [profiler-sampling-validity-20261004.md](../profiler-sampling-validity-20261004.md)：Profiler Sampling Validity
- [r1-delivery-2026-09-13.md](../r1-delivery-2026-09-13.md)：R1 测试基础交付记录
- [r1-runner-safety-2026-09-13.md](../r1-runner-safety-2026-09-13.md)：R1 Runner 安全修正与当前证据
- [r1-test-authoring.md](../r1-test-authoring.md)：R1 测试场地与用例编写规范
- [r1-test-dungeon-design-2026-09-13.md](../r1-test-dungeon-design-2026-09-13.md)：R1 测试地图、用例与脚本设计（2026-09-13）
- [r2-closeout-2026-09-13.md](../r2-closeout-2026-09-13.md)：R2 交付记录：Session 身份、双水位与可靠事务
- [r3-closeout-2026-09-14.md](../r3-closeout-2026-09-14.md)：R3 交付记录：货币累计提交、双层水位、每端 ACK 与 Coin/escrow 恢复
- [r4-delivery-2026-09-14.md](../r4-delivery-2026-09-14.md)：R4 交付记录：Goop 权威地形（协议 20 / recovery 3）
- [r5-dead-owner-2026-09-14.md](../r5-dead-owner-2026-09-14.md)：R5 首增量：死 owner 迟到弹丸（R1 保留 FAIL T03-02 已修复）
- [r5-descriptor-pending-2026-09-14.md](../r5-descriptor-pending-2026-09-14.md)：R5 第三增量：弹丸模板 descriptor 定向应答 + 有界 pending（计划 8.2.1/8.2.3/8.2.6）
- [r5-e03-ids-2026-09-14.md](../r5-e03-ids-2026-09-14.md)：R5 第五增量：ushort 敌人 ID 空间耗尽的显式拒绝（计划 8.6 R5-E03 前半）
- [r5-e03-soak-2026-09-14.md](../r5-e03-soak-2026-09-14.md)：R5-E03 后半：600s 长时程重放 soak（stutter 场景）
- [r5-m02-udp-t04-tiers-2026-09-14.md](../r5-m02-udp-t04-tiers-2026-09-14.md)：R5 附增量：M02 真实 UDP 定向变体 + T04 分层验证 + T08 缺口定性（计划 8.6）
- [r5-mesh-twoslot-2026-09-14.md](../r5-mesh-twoslot-2026-09-14.md)：R5 第二增量：Mesh 两个在途帧重排（计划 8.4）——定向反例先行 + 四端修复验证
- [r5-negotiation-2026-09-14.md](../r5-negotiation-2026-09-14.md)：R5 第四增量：descriptorId 协商表 + capabilities/content manifest + 资源键与 owner 关联索引分离（计划 8.2.1/8.2.4/8.2.6 前半）
- [r5-p02-capacity-2026-09-14.md](../r5-p02-capacity-2026-09-14.md)：R5-P02 实机容量压力（T03-02 `capacity-stress` 阶段）
- [r6-create-quota-2026-09-14.md](../r6-create-quota-2026-09-14.md)：R6-B：每帧创建配额与有界 deferral（Materialization）
- [r6-p02-flood-2026-09-14.md](../r6-p02-flood-2026-09-14.md)：R6-P02：B/D flood 下未受淹客户端的业务服务 + 空白通道结构空洞修复（协议 22 → 23）
- [r6-p03-classes-2026-09-14.md](../r6-p03-classes-2026-09-14.md)：R6-P03：control/bulk 工作类别（保留份额 + 有最低服务的 bulk）
- [r6-p04-single-item-2026-09-14.md](../r6-p04-single-item-2026-09-14.md)：R6-P04：每类单项原生调用超预算——真实耗时留在帧数据里
- [r6-p05-fault-trajectory-2026-09-14.md](../r6-p05-fault-trajectory-2026-09-14.md)：R6-P05 交付记录：相同 fault schedule 对比旧/新状态轨迹（2026-09-14）
- [r6-p06-prewarm-cycles-2026-09-14.md](../r6-p06-prewarm-cycles-2026-09-14.md)：R6-P06 交付记录：预热后循环生成/清理/恢复（2026-09-14）
- [r6-p07-weak-net-2026-09-14.md](../r6-p07-weak-net-2026-09-14.md)：R6-P07 交付记录：80ms/150ms 原失败场景（当前候选上重新取证，2026-09-14）
- [r6-p08-mesh-window-2026-09-14.md](../r6-p08-mesh-window-2026-09-14.md)：R6-P08 交付记录：mesh 通道合并/背压（dirty 唯一化 + 每 tick 字节窗口，2026-09-14）
- [r6-p09-calibration-2026-09-14.md](../r6-p09-calibration-2026-09-14.md)：R6-P09：mesh 发送通道的计量与预算标定（2026-09-14）
- [r6-p10-stream-credit-2026-09-14.md](../r6-p10-stream-credit-2026-09-14.md)：R6-P10：per-(class,peer) 流信用与等待升级（2026-09-14）
- [r6-p11-bulk-window-2026-09-14.md](../r6-p11-bulk-window-2026-09-14.md)：R6-P11：Bulk baseline 的 4MiB 全局窗口与单 transfer 上限（2026-09-14）
- [r6-p12-baseline-assembly-2026-09-14.md](../r6-p12-baseline-assembly-2026-09-14.md)：R6-P12 交付记录：Goop baseline 组装与安装落地（2026-09-14）
- [r6-p13-reverse-index-2026-09-14.md](../r6-p13-reverse-index-2026-09-14.md)：R6-P13 交付记录：反向索引替换热路径全表查找（2026-09-14）
- [r6-weak-net-2026-09-14.md](../r6-weak-net-2026-09-14.md)：R6-C：弱网（80/150ms）客户端大帧验证
- [r7-load-ladder-2026-09-15.md](../r7-load-ladder-2026-09-15.md)：R7 负载阶梯与见证批次（2026-09-15）
- [r8-presentation-2026-09-15.md](../r8-presentation-2026-09-15.md)：R8 玩家呈现批次（手持武器 / 描述符 / 相位）（2026-09-15）
- [r81-companion-admission.md](../r81-companion-admission.md)：R81 Companion Admission
- [r87-columns-receiver.md](../r87-columns-receiver.md)：R87 — TankTreader BreakableColumn：接收端/延迟重放真实集成（receiver 记录）
- [r87-columns-worker.md](../r87-columns-worker.md)：R87 — TankTreader BreakableColumn 同步（worker 记录）
- [r87-r86-final-capture-review.md](../r87-r86-final-capture-review.md)：R87 / R86 final capture review (compact, corrected)
- [r88-live-governor-review-20261008.md](../r88-live-governor-review-20261008.md)：R88 Live Governor And Review Audit
- [r88-native-postrun-20261008.md](../r88-native-postrun-20261008.md)：R88 Native Postrun
- [r88-send-chain-review-20261008.md](../r88-send-chain-review-20261008.md)：R88 Send-Chain Review — Cannonbalrog Smoke (0xBD) + MineFlayer Trail (0xBC)
- [r88-throne-navigation-20261008.md](../r88-throne-navigation-20261008.md)：R88 Throne Navigation Candidate
- [r89-native-postrun-20261008.md](../r89-native-postrun-20261008.md)：R89 Native Postrun
- [r89-victory-input-20261008.md](../r89-victory-input-20261008.md)：R89 Victory Input Ownership
- [r90-native-postrun-20261008.md](../r90-native-postrun-20261008.md)：R90 Native Diagnostic And Postrun Audit
- [resume-20261004-ending-walk.md](../resume-20261004-ending-walk.md)：Ending Walk Continuation, 2026-10-04
- [resume-prompt-2026-09-12.md](../resume-prompt-2026-09-12.md)：压缩后继续任务提示词（2026-09-12 01:05 生成）
- [rev65-batch-prep-2026-09-20.md](../rev65-batch-prep-2026-09-20.md)：Rev 65 批次实施前设计包（2026-09-20）
- [settlement-damage-20261005.md](../settlement-damage-20261005.md)：结算伤害候选与证据边界
- [start-r1-test-dungeon-prompt-2026-09-13.md](../start-r1-test-dungeon-prompt-2026-09-13.md)：R1-R14 全计划连续开发启动提示词
- [statue-eye-glow-repair-design-20261004.md](../statue-eye-glow-repair-design-20261004.md)：Four BossStatues intro eye red glow — repair design (read-only review, 2026-10-04)
- [statue-eye-laser-attack-findings-20261004.md](../statue-eye-laser-attack-findings-20261004.md)：四柱「眼睛激光攻击」客机不可见 —— 只读定位报告（2026-10-04）
- [statue-eye-main-review-20261004.md](../statue-eye-main-review-20261004.md)：四柱视觉：主代理审查与实现记录（2026-10-04）
- [superpowers/plans/2026-09-06-authoritative-combat.md](../superpowers/plans/2026-09-06-authoritative-combat.md)：Recoverable World and Authoritative Combat
- [superpowers/plans/2026-09-06-cooperative-lifecycle-and-interactions.md](../superpowers/plans/2026-09-06-cooperative-lifecycle-and-interactions.md)：Cooperative Lifecycle and Shared Interactions
- [superpowers/plans/2026-09-06-enemy-attacks-and-vitals.md](../superpowers/plans/2026-09-06-enemy-attacks-and-vitals.md)：Enemy Attacks and Player Vitals
- [superpowers/plans/2026-09-06-four-player-gameplay.md](../superpowers/plans/2026-09-06-four-player-gameplay.md)：Four-Player Gameplay Implementation Plan
- [superpowers/plans/2026-09-07-reliable-equipment-and-lifecycle.md](../superpowers/plans/2026-09-07-reliable-equipment-and-lifecycle.md)：Reliable Equipment and Cooperative Lifecycle
- [task-closure-20261005.md](../task-closure-20261005.md)：2026-10-05 任务逐项关闭记录
- [test-scripts-guide.md](../test-scripts-guide.md)：测试脚本使用手册
- [twin-intro-readiness-20261005.md](../twin-intro-readiness-20261005.md)：Twin Intro Readiness Candidate
- [user-log-20261004-2-triage.md](../user-log-20261004-2-triage.md)：User log triage: 20261004-2
- [user-log-20261004-3-old-king-triage.md](../user-log-20261004-3-old-king-triage.md)：20261004-3 老国王出口调查
- [user-log-20261005-triage.md](../user-log-20261005-triage.md)：20261005 / 20261005-2 实机反馈调查
- [Wiki119页素材主审计与视觉缺口_2026-10-02.md](../Wiki119%E9%A1%B5%E7%B4%A0%E6%9D%90%E4%B8%BB%E5%AE%A1%E8%AE%A1%E4%B8%8E%E8%A7%86%E8%A7%89%E7%BC%BA%E5%8F%A3_2026-10-02.md)：Wiki 119 页素材：主助手代码对照与视觉缺口审计（2026-10-02）
- [WindowsSandbox隔离候选_2026-10-02.md](../WindowsSandbox%E9%9A%94%E7%A6%BB%E5%80%99%E9%80%89_2026-10-02.md)：Windows Sandbox 隔离候选
- [work-governor-reporting-20261008.md](../work-governor-reporting-20261008.md)：Work Governor Reporting Candidate

### NPC、奖励与事务

- [currency-enemy-goop-implementation-plan-2026-09-12.md](../currency-enemy-goop-implementation-plan-2026-09-12.md)：联机 Mod 后续实现与补充审查方案：全队货币、敌人本体、地面粘液及同步可靠性
- [normal-fullrun-pedestals-20261005.md](../normal-fullrun-pedestals-20261005.md)：Ordinary FullRun Item Pedestals
- [NPC_TARGET_AUDIT_2026-10-06.md](../NPC_TARGET_AUDIT_2026-10-06.md)：NPC/LOG 目标专项审计（NPC-01..04、LOG1002-05..07）
- [NPC-05_to_08_audit_2026-10-06.md](../NPC-05_to_08_audit_2026-10-06.md)：NPC-05..NPC-08 Audit (2026-10-06)
- [NPC-09_rescue_breach_meta_trace_2026-10-06.md](../NPC-09_rescue_breach_meta_trace_2026-10-06.md)：NPC-09 Trace Report — 救援、Breach 服务与个人元进度
- [NPC-09-13-audit-report-2026-10-06.md](../NPC-09-13-audit-report-2026-10-06.md)：GOAL.md NPC-09…NPC-13 审计报告
- [NPC-11_本地商店购买与恢复追踪_2026-10-06.md](../NPC-11_%E6%9C%AC%E5%9C%B0%E5%95%86%E5%BA%97%E8%B4%AD%E4%B9%B0%E4%B8%8E%E6%81%A2%E5%A4%8D%E8%BF%BD%E8%B8%AA_2026-10-06.md)：NPC-11 追踪报告：本地商店购买、钥匙支付与恢复一致性
- [NPC-12-save-button-trace-2026-10-06.md](../NPC-12-save-button-trace-2026-10-06.md)：NPC-12 — Save Button 中途保存/离开/继续：实现追踪
- [NPC对话进入与回调归属保护_2026-10-03.md](../NPC%E5%AF%B9%E8%AF%9D%E8%BF%9B%E5%85%A5%E4%B8%8E%E5%9B%9E%E8%B0%83%E5%BD%92%E5%B1%9E%E4%BF%9D%E6%8A%A4_2026-10-03.md)：NPC对话进入与回调归属保护
- [NPC贡献持久证据与协程绑定_2026-10-03.md](../NPC%E8%B4%A1%E7%8C%AE%E6%8C%81%E4%B9%85%E8%AF%81%E6%8D%AE%E4%B8%8E%E5%8D%8F%E7%A8%8B%E7%BB%91%E5%AE%9A_2026-10-03.md)：NPC贡献持久证据与协程绑定
- [NPC贡献检查点与续局恢复_2026-10-03.md](../NPC%E8%B4%A1%E7%8C%AE%E6%A3%80%E6%9F%A5%E7%82%B9%E4%B8%8E%E7%BB%AD%E5%B1%80%E6%81%A2%E5%A4%8D_2026-10-03.md)：NPC贡献检查点与续局恢复
- [NPC换层前置保护与奖励调用点复核_2026-10-03.md](../NPC%E6%8D%A2%E5%B1%82%E5%89%8D%E7%BD%AE%E4%BF%9D%E6%8A%A4%E4%B8%8E%E5%A5%96%E5%8A%B1%E8%B0%83%E7%94%A8%E7%82%B9%E5%A4%8D%E6%A0%B8_2026-10-03.md)：NPC换层前置保护与奖励调用点复核
- [NPC奖励来源调用点实现与复核_2026-10-03.md](../NPC%E5%A5%96%E5%8A%B1%E6%9D%A5%E6%BA%90%E8%B0%83%E7%94%A8%E7%82%B9%E5%AE%9E%E7%8E%B0%E4%B8%8E%E5%A4%8D%E6%A0%B8_2026-10-03.md)：NPC 奖励来源调用点实现与复核
- [NPC交互首批实现与离线验证_2026-10-03.md](../NPC%E4%BA%A4%E4%BA%92%E9%A6%96%E6%89%B9%E5%AE%9E%E7%8E%B0%E4%B8%8E%E7%A6%BB%E7%BA%BF%E9%AA%8C%E8%AF%81_2026-10-03.md)：NPC交互首批实现与离线验证
- [NPC交枪调用方与原生分支保护_2026-10-03.md](../NPC%E4%BA%A4%E6%9E%AA%E8%B0%83%E7%94%A8%E6%96%B9%E4%B8%8E%E5%8E%9F%E7%94%9F%E5%88%86%E6%94%AF%E4%BF%9D%E6%8A%A4_2026-10-03.md)：NPC交枪调用方与原生分支保护
- [NPC交枪实例保护与恢复边界_2026-10-03.md](../NPC%E4%BA%A4%E6%9E%AA%E5%AE%9E%E4%BE%8B%E4%BF%9D%E6%8A%A4%E4%B8%8E%E6%81%A2%E5%A4%8D%E8%BE%B9%E7%95%8C_2026-10-03.md)：NPC交枪实例保护与恢复边界
- [NPC联机缺口与Wiki主复核_2026-10-03.md](../NPC%E8%81%94%E6%9C%BA%E7%BC%BA%E5%8F%A3%E4%B8%8EWiki%E4%B8%BB%E5%A4%8D%E6%A0%B8_2026-10-03.md)：NPC 联机缺口与 Wiki 主复核
- [NPC选项归属与回调提交保护_2026-10-03.md](../NPC%E9%80%89%E9%A1%B9%E5%BD%92%E5%B1%9E%E4%B8%8E%E5%9B%9E%E8%B0%83%E6%8F%90%E4%BA%A4%E4%BF%9D%E6%8A%A4_2026-10-03.md)：NPC选项归属与回调提交保护
- [NPC原生对话输入与HUD锁归属_2026-10-03.md](../NPC%E5%8E%9F%E7%94%9F%E5%AF%B9%E8%AF%9D%E8%BE%93%E5%85%A5%E4%B8%8EHUD%E9%94%81%E5%BD%92%E5%B1%9E_2026-10-03.md)：NPC原生对话输入与HUD锁归属
- [NPC原生奖励返回收据与恢复状态_2026-10-03.md](../NPC%E5%8E%9F%E7%94%9F%E5%A5%96%E5%8A%B1%E8%BF%94%E5%9B%9E%E6%94%B6%E6%8D%AE%E4%B8%8E%E6%81%A2%E5%A4%8D%E7%8A%B6%E6%80%81_2026-10-03.md)：NPC原生奖励返回收据与恢复状态
- [NPC主机层内证据日志_2026-10-03.md](../NPC%E4%B8%BB%E6%9C%BA%E5%B1%82%E5%86%85%E8%AF%81%E6%8D%AE%E6%97%A5%E5%BF%97_2026-10-03.md)：NPC主机层内证据日志
- [NPC主机原生奖励登记与客机暂存_2026-10-03.md](../NPC%E4%B8%BB%E6%9C%BA%E5%8E%9F%E7%94%9F%E5%A5%96%E5%8A%B1%E7%99%BB%E8%AE%B0%E4%B8%8E%E5%AE%A2%E6%9C%BA%E6%9A%82%E5%AD%98_2026-10-03.md)：NPC主机原生奖励登记与客机暂存
- [pedestal-authority-20261005.md](../pedestal-authority-20261005.md)：Item Pedestal：候选实现与验证边界

## 增量台账索引

候选、失败与未合入提案仍按原标识保留。存在 V46 文件不等于 V46 已接受；
脚本与轻量 JSON 也保存在该目录，完整审计重放还需要本地冻结依赖。

- [checkpoint-v47.md](../../local/sync-implementation-20261009-084000/checkpoint-v47.md)
- [goal-continuation-20261009-220005-963.txt](../../local/sync-implementation-20261009-084000/goal-continuation-20261009-220005-963.txt)
- [goal-continuation-v43-20261010-162936.txt](../../local/sync-implementation-20261009-084000/goal-continuation-v43-20261010-162936.txt)
- [goal-continuation-v45-20261011-002804.txt](../../local/sync-implementation-20261009-084000/goal-continuation-v45-20261011-002804.txt)
- [goal-continuation-v46-candidate-20261011-1330.txt](../../local/sync-implementation-20261009-084000/goal-continuation-v46-candidate-20261011-1330.txt)
- [goal-continuation-v47-20261011-2130.txt](../../local/sync-implementation-20261009-084000/goal-continuation-v47-20261011-2130.txt)
- [matrix-v1.json](../../local/sync-implementation-20261009-084000/matrix-v1.json)
- [matrix-v10.json](../../local/sync-implementation-20261009-084000/matrix-v10.json)
- [matrix-v11.json](../../local/sync-implementation-20261009-084000/matrix-v11.json)
- [matrix-v12.json](../../local/sync-implementation-20261009-084000/matrix-v12.json)
- [matrix-v13.json](../../local/sync-implementation-20261009-084000/matrix-v13.json)
- [matrix-v14.json](../../local/sync-implementation-20261009-084000/matrix-v14.json)
- [matrix-v15.json](../../local/sync-implementation-20261009-084000/matrix-v15.json)
- [matrix-v16.json](../../local/sync-implementation-20261009-084000/matrix-v16.json)
- [matrix-v17.json](../../local/sync-implementation-20261009-084000/matrix-v17.json)
- [matrix-v18.json](../../local/sync-implementation-20261009-084000/matrix-v18.json)
- [matrix-v19.json](../../local/sync-implementation-20261009-084000/matrix-v19.json)
- [matrix-v2.json](../../local/sync-implementation-20261009-084000/matrix-v2.json)
- [matrix-v20.json](../../local/sync-implementation-20261009-084000/matrix-v20.json)
- [matrix-v21.json](../../local/sync-implementation-20261009-084000/matrix-v21.json)
- [matrix-v22.json](../../local/sync-implementation-20261009-084000/matrix-v22.json)
- [matrix-v23.json](../../local/sync-implementation-20261009-084000/matrix-v23.json)
- [matrix-v24.json](../../local/sync-implementation-20261009-084000/matrix-v24.json)
- [matrix-v25.json](../../local/sync-implementation-20261009-084000/matrix-v25.json)
- [matrix-v26.json](../../local/sync-implementation-20261009-084000/matrix-v26.json)
- [matrix-v27.json](../../local/sync-implementation-20261009-084000/matrix-v27.json)
- [matrix-v28.json](../../local/sync-implementation-20261009-084000/matrix-v28.json)
- [matrix-v29.json](../../local/sync-implementation-20261009-084000/matrix-v29.json)
- [matrix-v3.json](../../local/sync-implementation-20261009-084000/matrix-v3.json)
- [matrix-v30.json](../../local/sync-implementation-20261009-084000/matrix-v30.json)
- [matrix-v31.json](../../local/sync-implementation-20261009-084000/matrix-v31.json)
- [matrix-v32.json](../../local/sync-implementation-20261009-084000/matrix-v32.json)
- [matrix-v33.json](../../local/sync-implementation-20261009-084000/matrix-v33.json)
- [matrix-v34.json](../../local/sync-implementation-20261009-084000/matrix-v34.json)
- [matrix-v35.json](../../local/sync-implementation-20261009-084000/matrix-v35.json)
- [matrix-v36.json](../../local/sync-implementation-20261009-084000/matrix-v36.json)
- [matrix-v37.json](../../local/sync-implementation-20261009-084000/matrix-v37.json)
- [matrix-v38.json](../../local/sync-implementation-20261009-084000/matrix-v38.json)
- [matrix-v39.json](../../local/sync-implementation-20261009-084000/matrix-v39.json)
- [matrix-v4.json](../../local/sync-implementation-20261009-084000/matrix-v4.json)
- [matrix-v40.json](../../local/sync-implementation-20261009-084000/matrix-v40.json)
- [matrix-v41.json](../../local/sync-implementation-20261009-084000/matrix-v41.json)
- [matrix-v42.json](../../local/sync-implementation-20261009-084000/matrix-v42.json)
- [matrix-v43.json](../../local/sync-implementation-20261009-084000/matrix-v43.json)
- [matrix-v44.json](../../local/sync-implementation-20261009-084000/matrix-v44.json)
- [matrix-v45.json](../../local/sync-implementation-20261009-084000/matrix-v45.json)
- [matrix-v47.json](../../local/sync-implementation-20261009-084000/matrix-v47.json)
- [matrix-v5.json](../../local/sync-implementation-20261009-084000/matrix-v5.json)
- [matrix-v6.json](../../local/sync-implementation-20261009-084000/matrix-v6.json)
- [matrix-v7.json](../../local/sync-implementation-20261009-084000/matrix-v7.json)
- [matrix-v8.json](../../local/sync-implementation-20261009-084000/matrix-v8.json)
- [matrix-v9.json](../../local/sync-implementation-20261009-084000/matrix-v9.json)
- [v47-release-closeout-20261011-2130.md](../../local/sync-implementation-20261009-084000/v47-release-closeout-20261011-2130.md)
