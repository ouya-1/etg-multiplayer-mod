# 应用后灯光组合执行

refs #892。main非编辑者执行，非wf-checker或静态核验者。候选 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`，commit76a58ffaa1ba24d8e2170bdee9a47d0edd6e12d8。main在执行前核clean和src/tests/tools对受检Wf4b80de6空diff，仅主控来源非独立binding。

指定PowerShell7/-NoProfile/-NonInteractive，new full/badge各一次，精确args/cwd/started/timeouts/exit在result，字面原文在raw。

- full外层180000ms/csc150s：outer/compiler0、ran/waited/EXITED/drained、464源/63资源/18引用、0diag100warning（builder摘要，非逐条警告审计）；私有currentDLL留作当前候选，scratch入口自清。只读游戏引用无方法执行。
- badge外层120000ms：outer/compile/test0，stdout42/0、wiring5/0.267.0；生成source/exe入口清理completed，无更强terminal/drained单列字段，visual未验。

Visual当前原32后累计980、actualGit85negative原32后MISSING_REUSE/run42、Wire92/Integration15仅src/tests/tools相同后沿用staged-r1新实际证据，不称应用后局部重跑。旧2290仍历史，oldhashwrappers/mutationNOTRUN。2/3(+0)第三独立binding、GC/FPS/弱网/native/wholeSession未验，checker定义哈希冲突只main定义来源仍BLOCKED。无WINDOW、部署或发行。
