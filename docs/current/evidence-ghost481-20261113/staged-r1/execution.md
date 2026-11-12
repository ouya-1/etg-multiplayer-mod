# S1 暂存候选 r1 执行

2026-11-12，refs #481。执行者：主控，未参与产品/夹具编辑；编辑由独立 wf-editor 完成并停写。实际受检目录 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-ab7e417720955a128`，HEAD 基线 `fd7fd612599684f0cfdb46493ac63185b20708bb`，MERGE_HEAD 原PR484 `97678fecdfd770598b4231816a84fd8db33298f5`。24项交付已暂存，无未暂存、未跟踪或未解决冲突；执行后相同状态。HEAD是基线，不是已提交S1实现。

原 wf-checker 因定义要求新增内容哈希而返回 **BLOCKED**：2次Read，Git/11入口均未运行，exit全部null，无输出与清理。未改定义、权限或配置。主控随后执行已固定的无哈希脚本，不把代理BLOCKED改写成通过。

固定命令：仓库指定PowerShell7绝对可执行文件，`-NoProfile -NonInteractive -File T\scripts\check_ghost481_staged.ps1 -StagedPathsFile T\ghost481-staged-paths.json`。外层tool600000ms；完整编译wrapper180000ms/compiler150秒；每Python/CLR/NumberTwo wrapper120000ms，CLR原子进程30000ms。每入口一次，首invalid后停止。完整参数、cwd、开始时间、exit、子结果和真实日志在result/raw。

| 检查 | 实际结果 |
|---|---|
| 完整产品 | 461源、63PNG、18引用；compiler0、0诊断错误、100warnings，DLL保留；只是builder结构摘要，非逐warning审计 |
| S1形态源码 | 5合同/10内存负控，exit0；未编译或运行Unity |
| S1颜色源码 | 4合同/9内存负控，exit0 |
| S2输入源码 | 6 unittest，exit0；源码接线判定 |
| S3探索/地图源码 | 6合同/6内存负控、2合同/7内存负控，各exit0 |
| Cookie CLR | compile0/test0，80条Check、0失败；Unity/原生协程/调度/transport边界桩 |
| Hero CLR | compile0/test1，1434条Check、4失败，四次 `owner recovery reaches Alive`；不是产品或夹具归因结论 |
| Chest/Boss/NumberTwo | 首失败后未执行，NOTRUN，不引用旧结果冒通过 |

整体 **FAILED**，frozen=true。Hero失败由独立静态核归因；未确认前不称产品缺陷或夹具缺陷。旧RecoveryCompletion/RevivalReceipt哈希与240B capture入口未执行；静态接线、完整编译、Cecil读原IL均不证明实机或Harmony实际安装。未Unity/EtG/Steam、部署、发行或WINDOW。

本轮编译/fixture入口已自行清生成source/exe/core副本；主控按实际已归档日志路径、用户所有权、叶与祖先重解析点及可见进程消费者核后，清Cookie/Hero重复child日志。保result/raw归档、aggregate/子result、活跃候选DLL与已接受current/rollback、W及静态核读取输入。没有恢复旧S1/S3清理保护拒绝，不碰local/正式插件/资源/存档配置/.codegraph，不统计回收字节。未知不可见进程字段不当全系统保证。
