# 当前开发顺序

2026-12-06 #2173 [特殊模式独立红队审查](special-modes-redteam-20261205.md)：04需返工，未授权据此实施全队祝福迁移；本轮仅审查，不改下列开发队列。当前发行392.13见PROJECT_STATUS。

## 当前已就绪阶段：[v0.388.9](RELEASE-v0.388.9.md) 已发布（2026-12-04）

- Batch H1（#2123 / PR #2125）、H2（#2124 / PR #2126）、H3（#2127 / PR #2134）、H4（#2128 / PR #2133）全部审查通过并合入 `main`，已于 Tag `v0.388.9`（`0ddb6212`）正式发版（compat388 / wire255 / ABI5 `2026120301`），且完成 18/18、34/34 离线回归与 1–6 层带战斗双开实机通关（`build/real-play-h1h4-floorprog6-20261204-090920`），未永久部署。
- **待排期基线跟进单（保持 open）**：`#2129`（恢复装备快照 3 字段 320/323）、`#2130`（原生反射 219/225）、`#2131`（敌怪独立闪光 233/235）、`#2132`（历史抽取夹具漂移清单）。

各批台账见 [H1](review-h1-20261203.md)、[H2](review-h2-20261203.md) 与 [H3/H4 及基线对照](project-review-20261125.md)，发布记录见 [PROJECT_STATUS](PROJECT_STATUS.md) 与 [RELEASES-LEDGER](RELEASES-LEDGER.md)。

## 既有后续队列

本轮不改变既有验收。以下原队列等待当前 Review 门禁解除后按最新用户指令安排：

1. #1901 检查点整份 Deflate、#1903 HUD/结算/Goop/隐藏楼层减负、#1905 射手本地接触提示、#1907 Steam 卡顿定因。[性能](steam-stutter-audit-20261120.md) · [动画反馈](enemy-animation-status-followups-20261114.md)
2. #1909 房门、#1911 四人协作、#1913 运行时减负、#1916 韧性连接。[门与流程](level-flow-review-20261121.md) · [协作](team-signals.md) · [连接](connection-resilience.md)
3. Steam 官方能力 #1918/#1920/#1922/#1924；默认 Sockets #1926 已合入，显式 p2p 仍仅好友房，未部署。[既有发行](RELEASE-v0.383.0.md)

v0.388.8 已包含 E/F、增量 `_Rooms` 索引、六层 MovingPlatform 清理与 Batch G；同机双开 1–6 层已有通过记录，公网跨机、四人满编、独立第五层 Boss 死亡帧耗与 Abbey Old Crest 全程仍缺复测。发行或源码合入不等于实机验收。全仓审查暂停，旧失败/缺证不改写。
