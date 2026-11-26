# 新会话开发 Goal

## 当前目标

接续[联机项目审查](project-review-20261125.md)第十九轮，#1706[Goop恢复](issue1706-goop-reaction-state.md)/PR1708已合`137c1915`、compat376：补火冰传播累计float和已消费火尾效，独立558/0、三负控有效，2560不同run/64片过。冻结历史疑点已反证；640源0错48警，**未实机**；#1706离线2/3行政关、父#9 0/2开，S3两旧失败保。前轮PR1700及并行实现保。全Goop/恢复等继续；前轮32文件、pyc测试树及更早16文件/七根/14文件/八DLL清理拒绝不重试。爆点身份迟到、存心默认关/重启pending保。

图鉴、Boss集结、Meduzi夹具与变形首姿态见[并行审查](project-review-20261125.md)；#1723 普通弹变形离线过。继续枪200魅惑、626奶酪，勿计实机。

当前**霸权币**（#1570/PR1572）、**非Boss/多阶段/飞行员过去**（#1529–#1564）、**老鼠/拳击**（#1517–#1527）及**无伤/隐藏与道具**（#1646–#1719）已过离线回归，**实机未验**；双端拾取、机关、Boss物理与全流程仍缺证，继续全量同步，不将合入视作完成。

前序基础（均仅源码/离线过，**实机未验**，旧 FAIL/BLOCKED 保）：[动画同步](animation-sync-audit-20261124.md)六票入`cab8fb37`（含副枪playout边界）；[流程](level-flow-review-20261121.md)PR1371/1373/1375；[敌人](enemy-sync-audit-20261122.md)#1472 6/7；[玩家八反馈](player-eight-feedback-audit-20261121.md)compat332；**v0.348.0**（Release16/`d1aa85f8`，前版v0.336.0/`64575cb0`，安装仍271）。[近战](melee-audit-20261120.md)#1329；[敌怪三轮](enemy-animation-review-r3-20261120.md)/[总审](issue-displacer-image-fade-20261123.md)#1406；[开放票](open-issue-review-20261120.md)/[五反馈](player-five-sync-audit-20261119.md)/[丢弃](player-drop-sharing-audit-20261117.md)；[武器](weapon-special-projectile-audit-20261115.md)/[NPC](npc-interaction-audit-20261115.md)/[旧流程](multiplayer-flow-audit-20261115.md)旧缺口保留。

## 开场只读这些

1. 父目录与本仓库 `AGENTS.md`：现行规则和授权。
2. [PROJECT_STATUS.md](PROJECT_STATUS.md)：短的当前进度、失败与下一步。
3. 本文件：目标与接续方式。README只作项目导航；专题文档按当前任务的链接读取，不在开场展开全部历史。

检查本地未提交工作并 `git fetch origin`，读 `origin/main` 上述文档。用 `tools/gitea_api.py` 读Gitea最新提交、开放Issue、正文/全部评论与里程碑，列表逐页取完；NAS不可用记受阻，不称已读到最新。

## 接续与交付

- 按真实剩余缺口选一个明确子范围，先确认现有实现，不重复已完成PR、已结束测试或已退役输入。
- 不强制ultracode/Workflow，按任务需要选择工具；独立检查与并发上限见AGENTS。实现与独立检查分开，发现须独立反驳核验。当前积压不做实机测试，PR合入后直接关闭对应功能Issue，注明实机未验、不补勾；已有证据与失败保留。测试、正式部署和发行仍分开。
- 失败、partial、缺证照实保留；离线、启动、同机双端、真实Steam、异地四人、正常难度及全流程不能互相替代。整体目标不能缩成一次修复、一次发布或旧八组统计。
- 每轮更新Issue正文 `当前进度：已勾 X/Y（本轮 +n）`，只勾真实验收项；短评论≤300字。正常实现，不新增防御结构或测试哈希/身份回执工程。具体边界以AGENTS为准。
- 本轮进程结束即清理可再生副本，只留必要输入、回退和最小证据；local只走现役入口，BLOCKED不绕过。明确路径提交、检查待推内容并同步，核对本地与origin/main一致。
- 不调用zcode，不恢复已停止的隔离研究、旧暂停/排号任务或旧部署授权。

## 维护方式

只保当前Goal，≤4 KiB；结果放短状态和对应Issue/专题。

旧计划按[历史检索](../README.md#历史)查阅；83项旧审核仅作兼容输入。
