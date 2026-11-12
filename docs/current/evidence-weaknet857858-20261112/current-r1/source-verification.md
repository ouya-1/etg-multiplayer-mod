# 当前Wire限定静态核验

当前候选24196a6fa6af850e110bed83af0802976d542f75，基线已接受main6f8d344c。来源为两名独立wf-verifier/Opus最终报告；均未执行Git/编译/测试，候选commit与freeze来源为main交接，当前执行结果由另一个独立原文核处理。

## Boss #857

`verify-boss857-current-source`：限定static confirmed；9调查调用，6源/脚本+1diff，未执行/编辑/委派。

- BossChildrenWire27–96、125–187：最多两个已观测seq槽独立组装，Valid、新于applied且完整校验后才发布。第三较新序号淘汰最旧，第三最旧拒收；发布后清不新于applied。非连续共享序号、回绕、重复、key与override原校验保留。
- BossChildren40–45、57–62、610–612、658–678：每Boss各Assembler，发送共享计数跳0，消费者只在complete非null时换packet。
- BossChildrenWireTests7–10、70–85、87–248、251–277、372–446：原validation保，原old-nil期望仅baseline模式；candidate运行完整fixture。指定N.0→N+1.0→N.1的50/60ms调用顺序可完成旧帧；120帧trace是离线调用顺序，4521仅Check次数。
- 原runner59–99必运行negative。主控控制区adapter1–26、40–79、85–128仅去旧base导出/编译/run，显式CandidateRoot/OutputDirectory和baselineExecuted=false；完整当前Wire/Protocol/ReliableStream/fixture、flags、30000ms子进程及清理保。

本源核未读本轮运行回执，execution unverifiable；不确认SDK/原生具名Boss>15部件/像素/无限重排或3/3行政验收，父#332不因此关闭。

## Hover #858

`verify-hover858-current-source`：限定static confirmed；11调查调用、6源文件，无命令执行。

- CompanionsWire225–243只改变五个16位字段就地小端写入。guard222、clamp223–224、角度wrap/round229–233、signed Quantise246–252与creator242–243保留，无helper/unsafe/采集/动画/中继扩域。
- CompanionHoverPoseWireTests59–125静态计数185功能Check，Main196–197另1个IL断言，总186，不称186个纯功能检查；functionalFailures只是分类失败计数。
- Field17–19逐byte oracle；Inspect127–184读本次自编译writer/quantise的GetBytes call/callvirt和直接newarr，不是全调用图、shipping IL或分配/GC/FPS测量。
- 原169行runner87必baseline+candidate；控制区adapter仅三处不同：87候选循环、159 baselineExecuted=false、163 retained说明。完整fixture、flags、pose/旧literal两正控、断言、超时、清理保留。

本源核未读当前执行结果，execution unverifiable；未完整核Protocol准入/SDK/原生创建频率。合法编码调用以内静态主张，不代表整个通道零分配。

两源核均保旧负控/原失败、未实机/部署发行/WINDOW；当前运行需另核，未找到限定反例不等整体正确。
