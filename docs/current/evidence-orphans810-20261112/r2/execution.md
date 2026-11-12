# #810 r2 修后诊断执行

候选etgm-lan810-f9，HEADd506f754/261wire255，27paths全部stage且writer停。只主控diagnostics分支换新Out并在既有JSONpassed/cleanupcompleted合同后suiteExit0；原product85del、fixture/assertions/control负例不改，r1outerfailed保。

一次固定命令（PowerShell工具timeout120000ms）：
```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-810-direct.ps1' -CandidateRoot 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan810-f9' -Suite diagnostics
```
执行checker在同命令前后capturedHEAD/stage/cached/unstaged/exportpatch、expectedbefore及beforeafterGitcompare0，实际outer0打印；原command52/result54，JSON完整解析command73/result75。没有foyer/full重跑，实际后端transcriptgroup/codex-2:max而请求Sonnet。

- current207checks/0FAIL、compile0/test0。
- fixedold625160ae207/48FAIL、compile0/test1。
- no-log207/45FAIL、compile0/test1。
- 三accepted/statuspassed、实际具名FAIL与expectedmismatch0、completeSUMMARY。原negative1保持真实。
- cleanupcompleted，6generatedcs/exe自清；本目录保七run原输出与两原tool来源。nativeExecutedfalse/windowfalse，time/scanning/transport/Steam/UI/events是边界stubs，不接包/选角实机。

main已亲读全部raw/JSON/原54/75后复制归档；独立修后核在途，不凭本记录自动勾票。原r1freeze/JSON初缺证保；此后置归档不是checker输入。原当前main8f有Glass/UDP产品变化，本r2不提供该组合full通过。
