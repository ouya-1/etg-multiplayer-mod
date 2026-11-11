# #796 独立执行记录

2026-11-12；执行者 `execute-foyer-gate796`（仅命令checker）；Agent调用请求model=sonnet，但实际transcript记录model/requestedModel=`group/codex-2:max`，不将请求标签冒实际模型身份。本记录由main按其完成报告及实际JSON转录。checker开发者限制禁止写md，未生成原预定796-execution.md；不声称此文是checker直接写入。

## 实际输入

- 候选绝对根 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan796-f9`；分支 `fix/796-foyer-gate-single-pass-20261112`；HEAD `65224d8954b6fa55a8671bdfb0551a5fb8e10b4a`。
- 四个暂存文件：Gate、SinglePass fixture、runner、专题，377增/6删；源码writer已停，无unstaged/untracked输入。main应用前核editorpatch、正常3way干净应用后完整patch与原无diff；checker执行前核applied/before、后核before/after，均git diff --no-index exit0。main完成后再次核三patch与当前暂存patch无diff，源码未变。
- 固定旧方法基线 `7d2dfac6e81894ac3400d33a3e460fc272aaf3a9`，诊断旧负控基线 `625160ae209a3aa12af1b59f2e104ca290059bd5`。
- 检查期间主线已正常接受PR798/F9至838288ed。实际sourceHead仍652；full工具使用主检出toolHead838。不能把此结果冒838+796组合已检查。

## 命令与结果

以下四命令各执行一次，前三工具timeout120000ms，build180000ms（child编译120秒）：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -NonInteractive -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-796-direct.ps1" -CandidateRoot "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan796-f9" -Suite gate
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -NonInteractive -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-796-direct.ps1" -CandidateRoot "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan796-f9" -Suite diagnostics
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -NonInteractive -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-796-direct.ps1" -CandidateRoot "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan796-f9" -Suite foyer
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -NonInteractive -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-796-direct.ps1" -CandidateRoot "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan796-f9" -Suite build
```

四项工具均成功返回并打印CHECK_796_COMPLETED；没有另存数字outerexit的原日志，不虚构额外原回显。原native编译/运行退出如下：

| 组 | 实际结果 | 清理 |
|---|---|---|
| gate | compile0/test0；102具名场景、918具名检查、0FAIL；candidate与真旧方法boolean/present/required/slots及显式预期一致 | completed，run.cs/run.exe退役 |
| diagnostics | candidate compile0/test0、207/0；旧baseline compile0/test1、207/48；no-log compile0/test1、207/45，准确具名预期失败 | completed，六临时source/exe退役 |
| foyer | rules60/wire69/navigation14与integration通过；checker工具stdout六FOYER_NATIVE_EXIT=0 | COMPLETED，三EXE退役；hash heartbeat尾NOT_RUN_LEGACY_HASH |
| full product | 450源/63PNG/18引用、compiler0、0diagnostic、102warning；ran=true/terminalEXITED/drained=true/ok=true | private compile目录DELETED/residual[]；未RetainCandidate |

Gate raw SUMMARY为102/918/0，每个场景有9个观察量检查，不仅彼此相等，还各自核布尔/人数/完整观察顺序的明确预期；包括mask0、边界/越界、NaN/±Inf、有限极值/溢出、未连接坏点、非门/null、刚体优先/transform回退。Observe与typedVector2仅为边界stub。两方法共用未修改真实helper；固定baseline读取成功并仅改方法标识，未手写业务body。

诊断三份compile原log各有10个CS0414字段未使用warning、无error（checker亲读）；两负控均编译成功后失败，保48/45名单，不把负控编译失败当PASS。当前候选更改Evaluate，回归是本轮新候选，不改写已结束#709旧结果。

## 原始来源与归档

- gate、diagnostics、foyer实际Out为候选build下 `lan796-{gate,diagnostics,foyer}-20261112-f9`；full在 `C:\Users\17559\AppData\Local\Temp\lan796-build-f9-20261112`。
- 本目录gate/diagnostics/foyer-result.json复制各原JSON，gate仅删除918个逐CHECK对象；102场景、summary/exits/limits保。gate-test.txt保全部原918 CHECK/102 CASE。其它*.txt为原*.log内容不改的归档副本；gate-compile.txt是存在但真实空的原compiler输出。
- foyer-execution.txt原件只有四摘要PASS；main后来亲读checker原transcript第63行tool_result.stdout，将包含六EXIT的完整原stdout无改转录为foyer-tool-stdout.txt，来源不同，未补造到原runlog。`integration native assembly`字样不是游戏实机执行。
- compile-result.json原件完整保sourceHead652/toolHead838与compile退出。full工具未保102warning原文，checker及main没有逐条审读原流；只报JSON与stdout的计数，不推断来源。
- direct-launch.ps1/foyer-launch.ps1是实际固定编排输入原副本。

## 失败与限制

前置Get-Item把scratch误读为子目录导致退出1，当时四suite都未运行、未创建patch或改候选；main明确真实绝对目录后核输入并执行。原12call不足，main只授权同任务一次扩到总20call，最终用满，未自动重启或补跑。该前置错误非产品失败；正常清理passed不证明故障注入或异常全路径。

未Unity/Steam/socket/WINDOW/实机/部署/发行/帧率或分配字节与GC暂停测量；编译只读游戏程序集作引用，不执行其代码。收益目前仅源码可见的两临时heap数组与第二遍移除。命令checker不承担静态语义定案，另交独立Opus反驳核；无缺证补造。
