# 当前项目状态

更新：2026-11-07。本页为未合入候选分支摘要，不把候选当主线或发行。整体全部玩家可见同步目标未完成。

## 本分支候选

- refs #500 / [PR503](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/503)：从真实origin/main `2150b17d` 独立修Winchester射击房镜头归属，产品 `d732311f` 已正常topic推送。队友在另一房占区，不再触发本端Artful镜头；同area其它世界事件仍按原顺序/区域序号派发。产品只4加1删、净增3行，协议151/0.151.0不变，付款/临时枪/目标/箱/成绩仍#10/#464 M22。[专题与20项镜头族矩阵](issue500-artful-dodger-camera-20261106.md)。
- 实际资产核到WinchesterRoom_Joe_003、area0的40格(5..8,7..16)、camera zoom0.75，独立反驳确认合法离房延迟reward窗中的旧派发静态可达。票面 **2/3（本轮+0，仅S1/S2旧STATIC＋fake）**：既有完整真实Tick/IsLiving方法同夹具38项旧7失败→新0、独立静审接受；既有PR417先PlanOnly后389源全编译0错误/73警告，scratch/DLL和fake源/EXE自清。本轮没改src/测试、没重跑；R1原生未验。未用WINDOW，N/T不适用。
- 本轮现役源只读核到 `8437eb87`，扩展跟随/瞄准/区域/缩放/Boss/震屏/传送/特殊场景矩阵，不将main合入旧候选。Scarf blink不置manual、Subboss不入0x70、Boss全员集结三点排除伪反例；非Boss manual来源交叉未证成，不加guard。仅Exploder末尾震屏调用未在EnemyExplosionVisuals回放的缺口归同步会话，PlayVfx/OtherScreenShake已有重放；#91/#95旧验收与#332票面不动。

## 已有实现与边界

- #457/[PR461](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/461)已经有真实房组/产物/锤/链电/受击源码，1/3仅STATIC＋fake；#458/[PR462](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/462)已有真实翻滚共享钟/单镜像源，原2/3保留。它们不是“只提PR未实现”，也未由本票变成原生完成。
- #488/PR490共享单波采点、#493/PR497每框同时合成贡献均已有真实源码及有限红绿测试/全编译，各2/3 STATIC；本分支不堆叠这些产品或协议173/174。#419/PR427个人Pause、#420/PR428轮盘及#459/PR463揭示已有源码，不重开伪缺口。其它同步会话WIP不能由本页证明已经修复。
- main基线保留#456新眩晕量具及此前小怪/Boss接线与验收；#369/#370/#371关闭只表示原票点名有限条件，原失败和残余缺口不洗绿。#318、#332、#14全量机制与#15终验按实时票面，#21/#389暂缓。NPC纯同步缺证沿#10/#464，不抢他会话#476/#491/#492/#494/#495。
- 既有大厅/传输、独立探索、奖励、交互、倒地救援、重连/楼层检查点及HUD实现保留；源码/局部测试不代表全量终验。最新可下载仍v0.151.0/协议151，[累计说明](RELEASE-v0.151.0.md)，本候选未部署或发行。真实Steam已有历史证据，但本候选四端、正常难度连续全流程及全Boss像素/生命周期未重新验收。

## 接续与清理

开场按[NEXT_GOAL](NEXT_GOAL.md)、父/本仓AGENTS及实时Gitea，不按旧版本或勾选数量排期。本会话不实机、不执行Unity/Wwise、启停他人进程、写存档/资源、改规则、合并PR或推main；只明确路径topic提交、安全检查及开放PR。

新稀疏候选/测试树checkout前排除local/assets/build/decompiled，不以worktree删除旁路旧prune。资产probe与中间JSON清理调用被策略拒绝，未删、不重试。fake/PR417自清真实完成；最终重复测试树/API输入目录的核验与删除又在CreateProcess前拒绝，未执行、BLOCKED_BY_POLICY，不重试，具体路径/用途见专题。当前候选保留供open PR审查，不统计回收量。
