# S1 暂存候选 r2 执行

2026-11-13，refs #481，执行者主控（非产品/夹具编辑者）。独立Opus已确认Hero四FAIL的具体IsGhost标志位链后，原隔离editor只在Hero恢复stub入口增加 `player.IsGhost = false;`，重新stage24路径并停写。主控比较r1/r2 Git diff，仅该fixture多1行，产品/源码合同/Cookie输入不变；旧r1FAILED不改写。

实际W为 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-ab7e417720955a128`，HEADfd7fd612，MERGE_HEAD97678fec。固定命令指定PowerShell7 `-NoProfile -NonInteractive -File T\scripts\check_ghost481_staged_r2.ps1 -StagedPathsFile T\ghost481-staged-paths.json`；tool600000ms，四wrapper各120000ms，前三CLR原child30000ms。每项一次，任何invalid停止；完整argv/cwd/exit/开始时间/raw保。

实际新执行：Hero compile/test0、1434Check/0失败；Chest compile/test0、137/0（life record60B、environment40B）；Boss compile/test0、78/0；NumberTwo compile/test0、62/0，其中common54/0为subset不另相加。四outer均0，frozen=true，整体r2 PASSED。局部wrapper日志记录Hero16、Chest31、Boss18条编译警告，独立于full的100；NumberTwo wrapper不直接回显compiler警告，未据此写零警告。

这些是完整原夹具的有限CLR seam，不是native验收：Hero Cecil读1276指令/6site并未执行原生；Boss patched3是fake targets、gameAssemblyLoaded=false；Chest原生callsite9是只读绑定。Unity/物理/材质/原生协程/调度/transport边界桩保。旧Recovery/RevivalReceipt hash与240B capture入口NOTRUN，无WINDOW/部署/发行。

R1产品461源完整编译、五源码检查、Cookie80/0复用只因实际输入不变，不重跑原negative。Hero r1compile0/test1、1434/4及第一次checker BLOCKED零执行保。r2通过不说明整个S1实机正确。

主控执行后亲核W HEAD/MERGE、24stage、无unstaged/untracked与cached diffcheck0。各fixture入口已自清生成source/exe/core副本，原文与子result留；本轮重复日志仅在归档后按来源/owner/reparse/可见consumer受控退役。活跃DLL/W/必要输入保，W385tracked local不force移除、不续删旧拒绝。物理/Git项保主控作者来源，不冒静态verifier亲执行。
