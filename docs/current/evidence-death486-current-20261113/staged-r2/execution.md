# 死亡统计暂存候选 r2 实际执行

main非编辑者固定执行，非wf-checker（现役hash条款冲突BLOCKED保，未改配置），非Opus执行。W=G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-a0333e6ec983a0fe2，HEAD e6908a7d/MERGE9ef18613，六staged纯加556行、STOP后main导出death486-staged-r2.diff。Git/冻结/输入来源由main；HEAD本身不代表未提交补丁，执行指定actualW/src及fixture。

fixed check_death486_staged.ps1 -CandidateRoot W -StagedPathsFile death486-staged-r2-paths.json -Round r2，实际P7/NoProfile/NonInteractive命令、绝对输入/输出/启动时间/预算/退出码见result.json，原文raw.json。full outer180000ms/内150s，其余120000ms，Cecil两子各30000ms，各执行一次。r1只执行前过期断言静态核，未运行，不伪造r1FAILED或洗旧22/10/389历史。

| 项 | 实际结果 |
|---|---|
| full | 464源/63PNG/18refs，compilerouter0，0diagnostics/100汇总warnings；未逐条审警告，仅读游戏程序集作引用 |
| CLR | compile/testouter0，22具名PASS，SUMMARY22/0；actualFreeze/Handle/Reset/Republish/once/statcodec成员，native/session/world/duration/bossUI/checkpoint/transport替身 |
| Cecil | compile/checkouter0，10具名PASS；read actual native Assembly-CSharp和本次RetainCandidateDLL，检查NUMBER_DEATHS原数1、once后置、入口接线/reset/不Save/版本；未执行native方法 |
| badge | compile/testouter0，42/0+wiring5，wire255/compat266/0.266.0 |

两过期期望先独立8calls/4source核，再仅fixture/白名单维护：前进revision11应补正1但write1/deaths5/ACK3；真正非法reason4而非合法3，原22Check不增删，负record控制保。产品仍原Scoreboard15行，不回退已接受补正/reason3，不新增协议/Mod/Save/guard。此前静态核及本次实际不同证据层级，不能混作一次执行。

现役runner CLR生成源/exe在finally对fresh目录/祖先owner及reparse、叶owner/reparse核后具名清；Cecil仅本exe/复制Cecil核owner/path/consumer/childterminal清，badge/full现役自清。原文/结果、candidateDLL/current/rollback保；现场清理仅main/入口来源，不冒Opus现场核。后literal重复日志具名退役，不触local/旧拒绝/正式资源/存档/.codegraph/三WIP、不计回收字节。

#4862/4（本轮+0）只原S1/S2；N1/N2及Pig/Clone/圣君坎/Past/飞船/真实writer/存档/持久化缺证保。没有实机/Steam/部署/发行/WINDOW或新原版负控；旧路径错误/包装错误/旧FAIL不改写。有限源码/原文核后normalapply/merge、应用后full/badge另执行，不能apply干净代通过。
