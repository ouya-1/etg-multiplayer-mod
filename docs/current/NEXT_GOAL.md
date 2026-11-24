# 新会话开发 Goal

## 当前目标

当前[动画同步专项](animation-sync-audit-20261124.md)：六票（#1503/1506/1507/1508/1512/1514）已随 PR1504/1509/1510/1511/1513/1515 合入 `cab8fb37`，112文件44,909行，564源0错50警、离线全过、**实机未验**；副枪playout等边界登记未修。

[流程复审](level-flow-review-20261121.md)：PR1371/1373/1375已合；鼠锁/Coop/教程缺证，旧FAIL/BLOCKED保，实机未验。

当前[敌人同步复审](enemy-sync-audit-20261122.md)：#1438/#1441/#1444已合关；#1472 Blue270反击源码6/7已验，564源0错50警、Devolver182/0，实机未验。下一项Charm/Cheese；全量未完。

[玩家反馈](player-eight-feedback-audit-20261121.md)八票已PR1356及此前PR合关，compat332；协同箱2/3，549源/836项离线过。丢弃未定因，旧失败/清理BLOCKED保，实机未验。

**v0.348.0测试发行中**：#1516，tag/Release在本提交后创建并回读；[说明](RELEASE-v0.348.0.md)、[证据](evidence-release348-20261124/verification.md)。覆盖336以来敌人命中/状态权威十票、表现/传输/性能与鼠锁口径变更，实机未验；正式271不变，旧失败/清理BLOCKED保。上一版v0.336.0（Release15/tag`64575cb0`）保留。

接续：[近战复审](melee-audit-20261120.md)两批八票已合关，真实ActorName的Boss倍率反例已PR1338补修再关#1329；65刀圈、539尸体弹、Owner/Agunim仍缺，旧FAIL/清理BLOCKED保。PR1328保。[敌怪三轮](enemy-animation-review-r3-20261120.md)PR1321已合，#1312保2/3；#21/#389暂缓。[敌人同步总审](issue-displacer-image-fade-20261123.md)：#1406淡化已PR1407合、随336发；无实机、清理BLOCKED，全量审查续。

[开放票复核](open-issue-review-20261120.md)原39票保留；[五项反馈](player-five-sync-audit-20261119.md)与[丢弃共享](player-drop-sharing-audit-20261117.md)旧PR已合，实机缺证、存心2/3及清理BLOCKED保。

[武器](weapon-special-projectile-audit-20261115.md)：1131/1138各0/3、1144为3/4、667为2/4；[NPC](npc-interaction-audit-20261115.md)医生/Lost/Synergrace恢复未完、商店0/4。[旧流程](multiplayer-flow-audit-20261115.md)枪魂0/4、1134为1/3、五FAIL/旧252/49/广播19/2保，跨接力未支持；CJ17/HCP16。旧失败/缺证不改。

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
- 不调用zcode，不恢复已停止的隔离研究、旧暂停/排号任务或旧一次性部署授权。

## 维护方式

只保当前Goal，≤4 KiB；结果放短状态和对应Issue/专题。

旧计划按[历史检索](../README.md#历史)查阅；83项旧审核仅作兼容输入，不是完成率分母。
