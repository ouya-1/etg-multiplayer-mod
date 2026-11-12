# 当前付款结果核验

独立`verify-rush629-current-evidence`：`confirmed`仅限定离线接受合同与证据分层，不是产品整体正确或实机验收。9次Read、6源码/脚本，无shell/编译/测试。

候选`4792d5e2fd06e1088c3150b8516e9817b020db71`（W `agent-a94663567a93a29a0`）；执行工具C为`adef1ef6`。独立执行者`execute-rush629-current-r1`只跑固定脚本一次，前后W/C提交与clean不变；主控随后只在C归档文档。身份来自明确交接，不是verifier自行Git。

外层命令：指定PS7 `-NoProfile -NonInteractive -File %TEMP%/etgm-triage-20261110/scripts/check_rush629_current.ps1 -CandidateRoot <W> -ExpectedCommit 4792d5e2fd06e1088c3150b8516e9817b020db71 -ExpectedChecks 54 -ExpectedIlChecks 22`，工具timeout600000ms、exit0。六child的完整命令/cwd/开始时间/timeout/exit在result.json；均执行一次，未重试或跳过计划项。原始输出在raw.json，主控逐字归档、未重跑。

- 固定脚本20–26、38–55分别判断full/正控/负控/IL/foyer；full timeout180000ms、其它120000ms。result18–146、149–198、200–354、356–461记录六child0；457源/63资源/18引用、compiler EXITED/0、waited/drained、100警告/0diagnostic。正例54检查/0失败。
- `test_bossrush_payment.ps1:35–38/46–78`要求唯一变异、compile0、完整54检查与精确SUMMARY。missing-payment-hook必须run1并含接线及before-session余额3的账户FAIL；missing-info-box必须run1且恰八具名提示FAIL。raw27/37/42/52保存实际26/8FAIL与SUMMARY；result225–281、309–353记录compile0/run1/mutationCount1。两outer0只表示预期缺陷检出。
- 固定脚本25外传255/262/0.262.0，result373–378、392–414含实际CLI/testCommand；IL runner38–46真正传入，IL程序35–44、162–171读argv比较候选常量，仅Cecil ReadAssembly，不是候选自比。raw67为22PASS/0失败及两UNVERIFIABLE，result388–421保metadata-only和缺证。
- `foyer-launch.ps1:21–37`截掉heartbeat尾、重绑路径/插六CLI退出marker；`test_foyer_lobby.ps1:3–28`实际三组csc/CLR exe，30–109的integration文案来自源码匹配。raw72/77是60/69/14PASS、六marker0及cleanupCOMPLETED；result447–455明确nativeUnityExecution=false/NOT_RUN_LEGACY_HASH。原输出“FOYER_NATIVE_EXIT”“native assembly”不代表Unity游戏执行。

保留两IL缺证：原生FSM资源资格/完整CFG；真实无付款与可见UI像素。游戏/Unity/Steam、真实付款/持久化、WINDOW均未验；test_foyer_bossrush.ps1、FoyerBossRushTests及heartbeat尾未运行。未重审产品CFG、全部fixture语义或完整build工具实现；full警告数/外层退出/快照输入身份分别来自builder/checker/主控，不伪称verifier自行执行。

本轮合同与归档原文无矛盾、无新raw defect。源码及夹具维护另核；N1/N2不补勾。历史r1编译失败/r2零断言CLR异常、旧IL缺证保持，不改写为本轮通过。
