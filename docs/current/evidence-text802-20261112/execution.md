# #802 实际执行记录

2026-11-12；执行者execute-text-allocation802，仅命令checker，Agent调用请求model=sonnet不冒实际型号。本文由main按checker完成报告及实际JSON/raw转录，非checker写md；未自己重复运行三组。

## 冻结候选

CandidateRoot=`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-affb5ba9ca4e5c464`，HEAD1187bd926ed50e7080198df0a83124ddb269954b，branch fix/802-steam-room-text-20261112。固定old6ca081feb5a3d39cb4e3a459e3ac4e065f9e2d45。editor实际从最新1187启动，相关scope相对old无差异，未拷主WIP。四stage364+/1-：SteamDirectory一行、fixture134行、runner189行、doc40行。main只将doc三验收映射回Issue原文，source/tests未改。

checker before/after HEAD/branch四path/stat、unstaged/untracked均保持，原生git --output写patch，candidate↔before↔after diff--no-index exit0。main执行后再次核当前patch与三patch无diff。以下结果属于实际staged候选，不新HEAD空树；后新增doc/light不宣称重编译。

## 固定命令

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -NonInteractive -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-802-direct.ps1" -CandidateRoot "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-affb5ba9ca4e5c464" -Suite text
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -NonInteractive -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-802-direct.ps1" -CandidateRoot "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-affb5ba9ca4e5c464" -Suite directory
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -NonInteractive -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-802-direct.ps1" -CandidateRoot "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-affb5ba9ca4e5c464" -Suite build
```

各一次foreground，text/directorytooltimeout120000ms，build180000ms(child120s)。三tool成功返回各CHECK_802_COMPLETED，无额外数字outerexit原回显，不补造。实际内部exits按JSON：

| 检查 | 实际结果 | 清理 |
|---|---|---|
| text | compileExecuted/testExecuted true，compile0/test0；44具名cases/220checks/0，65536codeunits×6budgets393216cmp/1966080sweepchecks/0，总1966300/0 | completed，run.cs/run.exe退役 |
| directory | actual candidate源码片段、compile0/test0、52checks PASS transportoffline | completed，extractedCS/EXE退役 |
| full | source/toolHEAD1187、451源/63PNG/18引用、compiler0/0diagnostic/102warning、ran/waited/drained true terminalEXITED | compile私有目录DELETED/residual[]，未RetainCandidate |

text原test.log完整47行，含44case各PASS/5/0，末NAMED_SUMMARY44/220/0、BMP_SUMMARY65536/6/393216/1966080/0/0/none/none、SUMMARY1966300/0；JSON完整同分母且failures/sample空。sweep明确六budgets[-1,0,1,2,3,24]，不是空集合/只总数。每次候选对expected、baseline对expected、彼此相等及两字节预算；具名expected字面，sweep用真实EncodingAPI/原过滤而非candidate长度公式。runner真class AST Span，仅fixedoldclass identifier改名，未手写Clean业务。

directory原result.log单行52 PASS，实际fixture来自candidate runnerPSScriptRoot，非主检出替身。main親读checker transcript33后将完整tool_result.stdout归档directory-tool-stdout.json，保22条CS0649字段默认警告及三行实际完成输出；JSON未存完整参数/命名checks，不补造或以该fixture证明所有Clean char。full102warning原文本被原工具退役，未逐读，JSON原计数保。

## 证据来源与限制

本目录text-result.json/compile-result.json/directory-result.json完整原件复制；text-test.txt、text-compile.txt、directory-test.txt是原log无改内容副本。main从checker原transcript第38行真实tool_result.stdout转录compile-tool-stdout.txt（三行），不是完整102warning日志；原fullwarning全文未保，不补造。text编译原log存在真实空，空不代exit0。direct-launch.ps1为实际固定入口副本。实际Out为candidate/build/lan802-text-20261112-f9、TEMP/lan802-directory-20261112-f9、TEMP/lan802-build-f9-20261112，runner只清生成物，不代表整个证据目录消失。

checker12calls用满，source/断言/Out/保护未改，不委派/API/commit/push/额外清理。未mutation/hash/live/WINDOW/Steam/LANreceipt/deploy/allocbytes/FPS/GC。单codeunit离线对照不代用户Unicode渲染，compiler仅读游戏程序集reference不执行游戏。正常cleanup不代faultinjection/异常路径。后续独立静态核实际一行、fixture/runner与原JSON/raw，不把执行pass当产品整体正确。
