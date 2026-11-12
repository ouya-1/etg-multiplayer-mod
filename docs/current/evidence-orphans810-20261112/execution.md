# #810 执行记录

实际受检目录 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan810-f9`，基线 `d506f754`（compat261/wire255）加已暂存两文件补丁，23+/85-。产品仅删指定旧私有方法/三字段/两Reset写，全部source writers停止；主编排先正常apply --3way且补丁与editor相同。checker捕获before/after全cached与unstageddiff、必要输入及ignored产物，Git比较一致，未stage/改source。新增本证据为检查后main归档，不冒原冻结输入。

## r1：三套各一次

| 检查 | 实际结果 |
|---|---|
| foyer规则/wire/nav与接线prefix | outer0，三compile+三test六exit均0；60/69/14项及接线通过。旧heartbeat/hash尾NOT_RUN |
| diagnostics | **outer1，整组执行failed**；内部candidate207/0、old625207/48、no-log207/45，三compile0，test0/1/1；原预登记负控全accepted，cleanupcompleted |
| 完整产品编译 | outer0，455source/63PNG/18ref，compiler0、0错误/100warning，ran/waited/drained true、EXITED；noRetain，产物自清 |

固定命令为指定PS7 `-NoProfile -File <scratch>/check-810-direct.ps1 -CandidateRoot <实际目录> -Suite foyer|diagnostics|build`，分别timeout120000/120000/180000ms，full child120s。执行者用PowerShell工具each once并显式`exit $LASTEXITCODE`。

原来源 `subagents/agent-aexecute-foyer-orphans810-fd3deca21a5dbef3.jsonl`，before27/after64，suite33/38/43；原command31/36/41。请求模型Sonnet，实际transcript标记`group/codex-2:max`，不保证后端。完整warning流与DLL/rsp由现役runner自清，只有full原stdout与JSON保；不称warningfree。foyer-summary只有四summary，六exit仅原toolstdout，不补造文件日志。

r1主控把最后负控LASTEXITCODE1传播为外层失败，独立核confirmed；原r1failed保。只主控成功合同后suiteExit0并换新Out，产品/fixture/断言/负控不改，r2只诊断once120000ms：outer0、207/0/48/45、三compile0/test0/1/1、具名FAIL精确匹配。原r1foyer/full未重跑；r2基线仍d506，不冒当前8f组合full。旧checker定义hash冲突blocked不变。

原r1product与执行核已结束，其freeze27/64及完整JSON初未亲读unverifiable保。r2实际主控/原run54和完整JSON名单75以及三raw由新窄独立核在途，不提前勾。main全读r1/r2raw/JSON后复制归档；r1两个completedrun按owner/reparse/allleaf/CIM及依赖正常退役。r2原目录仍有活跃独立读者，暂不清。无游戏/Unity/真实LAN/Steam/完整开局/未知外部反射/FPS/WINDOW/部署发行。
