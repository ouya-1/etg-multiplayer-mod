# #1270 Book 修订夹具 r2

2026-11-19。**专属 Book 正例 1159/0、九负控精确命中；旧菜单 all 636/0、loading/level-clear 两负控精确命中。** 13 条命令退出 0，全部夹具 compileExit=0；正例 testExit=0、负控 testExit=1。没有非预期失败。首轮 `236672bc` 的两份 INFRA 原结果与完整诊断全部保留。

## 输入、门槛与结果

启动核实原树 `C:\Users\admin\AppData\Local\Temp\etgm-personal-book-handoff-20261119` HEAD `8b8b5580eb201df91f145ae06f76ddcccf49ec54`、工作树干净。主控报告集成 `41c15052`。本次在原冻结树执行，PowerShell 7.6.5、`login=false`、`-NoProfile`，每 run 新建 TEMP 直子目录。

先执行 `test_personal_book_handoff.ps1 -SourceDirectory <原树>/src -OutputDirectory <新TEMP>`，1159/0 后才逐一运行九个 `-NegativeControl`。随后执行 `test_personal_menu_input.ps1 -Scenario all`（同源参数及新输出），636/0 后再运行 loading/level-clear。完整命令、时刻、原目录、编译诊断计数和实际失败文本见 [r2-execution.json](r2-execution.json)。

| Run | 实际结果 | 归档 |
|---|---|---|
| Book positive | 1159/0，PASS_OFFLINE_ONLY | [r2-positive-result.json](r2-positive-result.json) |
| missing-raw-handoff | handoff immediately retires personal state host/menu/death | [结果](r2-missing-raw-handoff-result.json) |
| missing-level-book | old native coroutine stopped host/opening/level | [结果](r2-missing-level-book-result.json) |
| old-coroutines | old native coroutine stopped host/opening/death | [结果](r2-old-coroutines-result.json) |
| old-bookmarks | old native coroutine stopped host/bookmarks/death | [结果](r2-old-bookmarks-result.json) |
| opening-stays | same DoGameOver call enters native death pages host/opening/death | [结果](r2-opening-stays-result.json) |
| closing-stays | old page input rendering and transition shader retired host/closing/death | [结果](r2-closing-stays-result.json) |
| queued-turn-stays | interrupted turn loses references and queued transition host/queued-turn/death | [结果](r2-queued-turn-stays-result.json) |
| untracked-card | native queued-unlock allocation is tracked through Harmony | [结果](r2-untracked-card-result.json) |
| confirm-cancelled-card | interruption does not acknowledge displayed or pending unlocks host/queued/death | [结果](r2-confirm-cancelled-card-result.json) |
| Menu all | 636/0，PASS_OFFLINE_ONLY | [结果](r2-menu-all-result.json) |
| loading-takeover | loading rejects personal pause before menu or input lock host | [结果](r2-menu-loading-takeover-result.json) |
| level-clear-takeover | level clear closes the personal pause panel before the UI root is released host | [结果](r2-menu-level-clear-takeover-result.json) |

表中所有负控实际文本带 `FAIL ` 前缀，runner 要求唯一失败与登记文本严格相等，均为 EXPECTED_BUSINESS_REJECTION。结果文件按原 JSON 归档，**仅换行归一为 LF，字段不改**，不覆盖旧同名文件。raw logs/source/binaries 不入仓库。

`git diff 236672bc 8b8b5580 -- tests/test_personal_pause_static.py` 无输出，静态文件未改，按指令不重跑；此前静态17保留。没有重复全量编译或未变鼠迷宫回归。

## 边界

专属 Book 运行完整产品 PersonalBook 及投影的 Pause handoff 方法、真实 Harmony；提取 native PauseRaw/DoGameOver、OpenInternal、开关书/翻页/queued unlock、书签协程和 PageRenderer.Disable。修订用 native 动画总长规则和原生 queued-unlock iterator；死亡/清层时的旧协程、页面/卡片、未确认条目、锁/倍率与死亡页交接在该夹具范围内检查。

Unity 调度、页面/缓存创建、资源、GUI、输入、时间、实际对象销毁仍是可观测端点，scheduler 每次显式 step 只推进一次 MoveNext。没有执行真实 LoadPageUIAtPath/PrecacheAllData 或 Unity 资源生命周期，不证明像素/真实帧序。旧菜单套件保留 book/engine 端点，仅作菜单兼容回归，不能替代专属生命周期覆盖。未执行真实网络、readiness、Steam、Unity/游戏或完整共享链路，未用 WINDOW。

## 清理

菜单三个 run 已由 runner 清理 scratch，独立核实登记文件全部不存在。专属 Book 十个 run 的 runner 不自动清理；本轮清理与新 Crest 输出合并发起后，被自动审批审查拒绝 `blocked by policy`，命令未执行，计划中的检查也未执行。产物留各自新 TEMP，记 BLOCKED_POLICY，未换方式重试；见 [记录](r2-cleanup.json)。所有旧被拒目录未触碰。

最终组合仍待主控冻结命令；包括 full 编译及 `test_opcode_reachability.ps1 -Detailed`。不把已有 Crest129/持久化结果当完整 envelope 接包证据。
