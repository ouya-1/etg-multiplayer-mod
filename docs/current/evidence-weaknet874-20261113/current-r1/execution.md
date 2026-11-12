# Alive 当前组合执行

2026-11-13，refs #874。执行者主控，非产品/fixture编辑者。实际C `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`，受检commit `5238a2cfa5ab8dbed99d3348afd8735cd66a01f9`：正常merge原PR877最新18f2e144到已接受PR878/S1主线，保原814cd基线祖先及退役台账。两文档冲突按当前进度融合，产品只有Alive gate，S1/wire255/compat264未回退。

固定命令 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -NonInteractive -File C:\Users\17559\AppData\Local\Temp\etgm-triage-20261110\scripts\check_env874_current.ps1 -ExpectedCommit 5238a2cfa5ab8dbed99d3348afd8735cd66a01f9`。tool600000ms，fullwrapper180000/compiler150秒，local/legacywrapper各120000ms、六局部child各30000ms。每入口一次，firstinvalid停止，完整argv/cwd/开始时间/exit和原文保。

- 完整461源/63PNG/18refs，compiler0/0diag/100warnings；builder结构摘要，不是完整compiler逐warning审计。
- local current-only：compile/test0，5case共30Check/0失败，2child无timeout，3条警告（1×CS0414+2×CS0649）。当前完整fixture/真实产品方法/完整ledger；只跳旧Git negative，baselineExecuted=false、originalRef=null，一case表示候选侧，不是只运行fixture的一个case。
- legacy Both：Major137Check/0失败、Terminal49/0，四compile/run0/无timeout。Major编译stdout无警告；Terminal18条警告（17×CS0649+1×CS0169）。两个旧完整fixture的真实提取/模型保，仅无关类型和当前source闭包维护；旧wrapper hash/static机械门/baseline/mutation未执行。
- 三outer及tool exit0，accepted/frozen=true。执行后主控亲核HEAD5238/clean、原S1/协议等产品与accepted0cfc差异为空；Git/物理项归作者来源，不冒独立static核验者亲跑。

控制区current-only适配由Opus5call/3files静态confirmed，只四处去旧negative合取与结果标签，原提取/fixture/flags/30秒/清理保。不可达original分支留，不执行或声称旧负控重跑。原PR877实际负18/3、旧parse/compile/legacy-r2 outer1和旧不足记录保Git，退役的peer TEMP未被复用。未改旧失败。

模型边界：native Major.ApplyDamage/绝对HP、Unity/Harmony、发送/选择数据报交付/worldlookup为桩。发送捕获不host admission，local第一Alive90时第二真实数据报从未喂给host；重试才准入再一次相对伤害至80，不以强杀/开门/传送制造通过。完整World/Session dispatcher、真实UDP/Steam/HP/VFX/像素/其它kindABI未验。未实机/部署/发行/WINDOW。

本轮独占输出：aggregate `C:\Users\17559\AppData\Local\Temp\etgm-triage-20261110\env874-current-r1`；full `C:\Users\17559\AppData\Local\Temp\etgm-env874-build-current-r1`；local `C:\Users\17559\AppData\Local\Temp\etgm-env874-local-current-r1`；legacy `C:\Users\17559\AppData\Local\Temp\etgm-env874-legacy-current-r1`。入口已自清source/exe/ledger，归档原文/子result后退役重复streams，保当前/回退DLL/最小证据与真实依赖。local与旧保护拒绝不续删，main三WIP/正式插件/资源/存档配置/.codegraph不动，无回收统计。
