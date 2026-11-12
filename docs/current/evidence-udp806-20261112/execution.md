# #806实际执行回执

实际candidate `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan806-f9`，branch `fix/806-udp-recovery-handle-20261112`，HEAD`feadca7103731e567bbab08e5e7b54e3d17d795e`（260/wire255）。原editor2b补丁已main正常apply，9source/test/doc pathsstage且writerstop；checker pre/post与maincachedpatch Gitdiff无差异，无required unstaged/untracked/ignored。身份用Git patch/commit，不新hash或manifest。独立静态候选核仍另进行，不把此执行回执当验收。

## 命令与结果

固定PowerShell7：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`，均`-NoProfile -NonInteractive`。

1. `-File G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-806-direct.ps1 -CandidateRoot G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan806-f9 -Suite recovery`；tooltimeout120000ms，单次。Out`candidate/build/lan806-recovery-20261112-f9-r1`。外tool成功、stderr空/未中断、`CHECK_806_COMPLETED suite=recovery`，未打印独立外数字exit，不能補造。
   - 两variant编译exit0；candidate54/0，固定old2b54/9，仅client-udp testexit1，其余4场景exit0。五场景executedTrue/summary/raw完整，9FAIL与预登记精确一致，非compilefail负控。
   - candidate rawcompile23条warning，old24条（多未使用activeTransportKind），无error；原末空格保留、不trim。
2. 同固定launcher`-Suite build`；tooltimeout180000ms、编译子120s，单次。Out`%TEMP%/lan806-build-f9-20261112-r1`。显式`FIXED_LAUNCHER_EXIT=0`，tool无错/未中断；fullcompiler ran/waited/drainedTrue、EXITED、exit0/0diag/102warning、455source/63PNG/18ref，tool/sourceHead均fead，stagecompiled/okTrue。未RetainCandidate/执行游戏程序集，原full102warning全文被现役入口自清，仅真实toolstdout/JSON汇总保，不声称审完全文。

## 来源

执行checker`execute-udp-recovery806`，Agent请求modelSonnet；实际原transcript注明group/codex-2:max，请求不保证实际backend。主会话亲读raw/JSON与原tool_result后转录，未自跑suite。原transcript：`~/.claude/projects/G--SteamLibrary-steamapps-common-Enter-the-Gungeon-multiplayer-mod/fabfc78c-1893-4425-aefa-6217f7b13ce2/subagents/agent-aexecute-udp-recovery806-b5a774d45867e511.jsonl:30-38`，32 recoverytool_result、36 buildcommand、38 fulltool_result。原日志/JSON归档在本专题证据，保限制造真。

## 证据边界

真实UDP/Transport整源及actualProcess/SetManualPeer/31-32threshold/sourceGate AST切片执行。sourceGate只clientreject完整if，不完整IsComplete/Pump/Handshake；sourceAccepted是量具。cleanup/deferred/seat/Steam为spy仅证明局部调用，不Unity/native副作用。每cycle Record由fixture建立恢复输入；fixedold第一次失败后第二cycle不证明完整旧dispatcher会创建peer或第二独立bug。54checks有重叠，不功能分母/完成率。

legacy s2/v01/fairness hash入口未执行，不能记回归pass；新增依赖静态兼容另独立核。未实机、Steam-LAN产品双端接包、Unicode渲染、FPS/GC/allocbytes、WINDOW、部署发行。

## 清理

recovery入口自身completed：只退役candidate/fixed-old generated.cs与exe四文件，保12rawlogs+JSON。fullprivatecompile DELETED/residual空/childEXITED，只保resultJSON；独立product读者结束后，外层两个completedrun已由本轮来源PS7核owner/reparse/allleaf/CIM/archive依赖后退役，必要raw/light在本证据目录。未触local/旧796/784拒绝目录、其他会话、正式插件/资源/存档配置/.codegraph，不换入口绕拒绝。
