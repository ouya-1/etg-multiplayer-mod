把 Gitea 上未关闭的票收成状态已定的票：通过、退回修正，或卡住了。不要更细的测量报告，也不要更严密的分析。

仓库：G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod
Gitea：http://192.168.5.4:51873/admin/etg-multiplayer-mod
读票写票用 ./tools/gitea_api.ps1。评论写到 repos/admin/etg-multiplayer-mod/issues/<票号>/comments；贴「通过」时再把该票 state 改为 closed。

先读本目录和父目录的 AGENTS.md、README.md、docs/current/PROJECT_STATUS.md、docs/current/NEXT_GOAL.md，以及开放票和最新提交。以工作区实际状态为准，不靠上一会话的记忆。

领 state=open 的票，按票号从小到大。跳过 #17。#4、#8、#23、#25 这类只要求「整体流畅」「全部同步」的伞票不单独作为一轮；只有某张专项票的结论直接改进它时，才在下面追加一条结论。优先领写明了固定用例 ID、独立测试命令和关闭条件的专项票。票面已有贴纸的照贴纸办。无贴纸、但评论显示已经交给外部终端且没有回执的，视为仍在测，跳过。

一张票只做三种判定：只欠跑测，就直接测；还欠实现，就只改这张票范围内的代码，改完必须测；票面上写着「正在接线、未执行不记通过」只是现状，接线完成就要进入跑测。

跑之前冻结被测身份：源码提交、DLL 的 SHA256、-ProductPath、全新的 build 子目录。冻结后不许再改这份身份里的文件，下次修复另开一个候选提交。有改动就先提交，用 ./tools/sync_gitea.ps1，消息带 refs #N，不带关闭关键词。回执里的提交必须就是被测的那一份。

测试命令用票上写的那条，例如 tests/test_projectile_motion.ps1 -Case <用例ID>，或 tests/test_projectile_case.ps1 -Case <用例ID> -Mode Native -ProductPath <冻结候选> -Out <全新build子目录>。写代码的和跑测的必须分开，跑测方不改产品与夹具，也不新增验收条件。实机（原生双端、真起游戏）同一时间只跑一张。离线测试可以并行，各自用独立的 build 子目录。同时派发的工作（含子代理、工作流的并行分支）总数**尽量保持在 5–10 个之间**：上限 10 不许超；低于 5 路就补派到 5 路以上，不要让并发空着。已经在跑的不动，未降到 10 以下之前不许再加。实机可以直接跑，允许角色倒地；夹具增血是允许且必要的，不增血无法通关，增血诊断就等于正常难度验收，记下增血数值和作用范围即可。不改正式角色配置，不取消伤害、碰撞和权限逻辑。少见场景用专项脚本构造，不要靠反复自然闯关碰运气。

结果只写进票面：
- 通过：范围内证据都满足，关票。
- 退回修正：有明确缺口，票保持开启。同一张票只退回一次；第二次仍不通过就停止重试，把两次失败点和需要我决定的事项写上，改贴「卡住了」。
- 卡住了：缺业务决策、资料或外部条件，写明缺什么，票保持开启，不自动恢复。

回执必须有票号和用例 ID、被测身份、命令原文、原始输出、样本时长与负载、涉及性能时的帧耗时分位数、未覆盖边界、进程终态和清理前后占用。没有文件行号或命令原始输出的，不算证据。离线替身或只是编译通过，不能写成原生通过。

不要另开审计，不要追加票面关闭条件以外的要求，不要把边界越拆越细。发现自己在把范围往更严推时，承认是在钻牛角尖，放下，领下一张票。每领一张都从当前最小的 state=open 票号开始，不跳票、不挑票、不按难度排序。每收尾 5 张，把票号、状态、被测身份、证据指针和未覆盖项写入 docs/current 并同步 Gitea，然后继续，不要停下来等指令。

业务命令都用这条 PowerShell，加 -NoProfile：
C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe
git 或 Gitea 前清掉 GIT_CONFIG_KEY_0、GIT_CONFIG_VALUE_0、GIT_CONFIG_COUNT。先用 CodeGraph，再搜索。只有整票验收满足才用关闭关键词，并核对 HEAD 与 origin/main；NAS 不可用就记 UNSYNCED 和待推送提交。每轮结束清理临时产物，local/ 只用 tools/prune_local.ps1；清不掉就记 BLOCKED 和残留。

汇报只要短句：交单时是票号、冻结身份和命令；看到贴纸时是票号、贴纸和证据指针。

补充要求：必须使用 ultracode 工作流（Workflow 工具）推进本 Goal 的实质工作，不能只用普通子代理或口头说明代替。写代码与独立跑测必须分开；原生同时只跑一张票；并发派发总数尽量保持 5–10 个（上限 10，低于 5 就补派）。只读扫描用 wf-scanner / Haiku 5.5；实现用 wf-editor / Sonnet 5.5，并在调用上明确指定 worktree 隔离；核验用 wf-verifier。保留原目标全文和全部验收边界，不另开审计、不追加关闭条件，不恢复卡住票。
