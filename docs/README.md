# 文档导航

当前开发只从 **V47 或其后合法检查点**继续。九月及十月初旧计划已退役，
不继承其待办；此前已实现的能力和已接受结论不因此失效。

| 当前入口 | 职责 |
| --- | --- |
| [项目状态](current/PROJECT_STATUS.md) | 整体分析、产品身份、能力、当前缺口与证据边界 |
| [接续 Goal](current/NEXT_GOAL.md) | 下一会话的完整目标和执行规则 |
| [v0.151.0 累计发布说明](current/RELEASE-v0.151.0.md) | 上一版以来跨会话产品/工具进度、双包安装与仍失败/缺证边界 |
| [#318 黑化节段](current/issue318-jammed-parts-native-20261101.md) | Ammoconda真实黑化/两帧非根部件可见、原分析失败与同具判据修正；整票未关闭 |
| [#370 零号头盔捕获](current/issue370-helmet-wirezero-20261101.md) | 单guard源码修复、真实方法红绿/原CRLF误分类及逐轮清理；无新原生，不代整票验收 |
| [#370 终局/终点](current/issue370-finalized-terminal-20261031.md) | 同步终局捕获、明确 GONE、原生 BLOCKED 与逐轮清理边界 |
| [#371 判据缺证分类](current/issue371-analyzer-evidence-20261101.md) | 显式启动缺证、未绑定身份与单调播放历史；真实红绿负控、旧窗复算仍failed、原11尾失配保留 |
| [#371 黑化钥匙子弹](current/issue371-keybullet-phantom-20261101.md) | PR403接纳、尾段主机也退黑的有限分层与旧身份退役；原判据仍blocked，不勾#202 |
| [#369 原行量具](current/issue369-raw-tick-evidence-20261101.md) | 原行序与v7同义解析、零对齐缺证拒收、两Spectre FAIL及已撤回的应用因果解释 |
| [#369 同刻帧差](current/issue369-same-tick-verdict-20261031.md) | v6 假绿反例、v7 限定修正及旧窗口复算，不代实机验收 |
| [弹幕实例台账](current/projectile-inventory.md) | 55项待调查分类、20字段、独立Issue/用例及覆盖统计口径 |
| [#23 弹幕平滑](current/issue23-projectile-motion-20261015.md) | 队友回拉、客机阵列错位与密集弹幕性能的当前证据 |
| [开发验证](current/DEVELOPMENT.md) | 构建、测试入口及本地依赖 |
| [Gitea 协作](current/GITEA_WORKFLOW.md) | 每任务 Issue、提交、推送和回读 |
| [迁移记录](current/MIGRATION_REPORT.md) | 本次实际删除、存储清理与远端核验 |
| [存储清理](current/STORAGE_CLEANUP.md) | 实测容量、保留边界与每轮测试清理规则 |
| [日志取回提示词](current/DIAGNOSTIC_LOG_FETCH_PROMPT.md) | 按上传 ID 取回诊断日志并分析（配套 [#19](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/19)） |
| [#14 审查包](current/issue14-dsh-audit-review-20261013.md) | 离线验收矩阵与检查器的冻结身份、红绿全清单、清理全额与并发核验（配套 [矩阵](current/issue14-sync-acceptance-matrix-20261012.md)、[#14](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/14)） |

旧文档已经从当前树实际删除。原文通过 [Git 历史入口](history/INDEX.md)
和 [逐文件恢复映射](history/catalog.json)查阅，不再维护数百份并行计划。
仅 21 份仍被旧审核测试读取的文档保留为
[固定测试输入](../tests/fixtures/legacy-goal-20261008/README.md)。

V47 的 [检查点](../local/sync-implementation-20261009-084000/checkpoint-v47.md)、
[发布收口](../local/sync-implementation-20261009-084000/v47-release-closeout-20261011-2130.md)
和轻量台账是历史身份锚点。旧接续中的授权和时间安排不是当前指令。
本地大型测试输出按实际开发需要退役，不保证所有旧路径可重放。

静态、离线、同机多进程、真实 Steam、异地四机分别记账；
候选不等于已合入，历史“完成”不等于当前全目标完成。
