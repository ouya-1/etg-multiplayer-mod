# #677 玻璃神龛整合

基线`91aeb69b`，原PR #678 `63de98ed`，整合产品`3ae05f0f`，测试补强`2697a3cc`。保留原判决到accepted状态，仅Granted启动未播放的系统；Spent/repeat只收敛顶饰。共享spent终态不提前吞掉另一个真实Granted首播；不复制收益、声音或生命周期，协议231不改。

## 实际检查

独立执行使用指定PowerShell 7 `-NoProfile -NonInteractive`，候选根`etgm-integ-1110`。以下均实际执行、各一次无超时：

- 完整编译：`tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory <候选>/src -OutputDirectory %TEMP%/etgm-677-build-20261111-r1 -CompileTimeoutSeconds 120`，timeout180000ms，exit0；420源、0错误73警告，产品3ae05f0f。
- 静态：`tests/test_glass_shrine_shatter.ps1 -SourceDirectory <候选>/src -BaselineRevision 91aeb69b -Variant Candidate -OutputDirectory %TEMP%/etgm-677-static-20261111-r1`，timeout120000ms，exit0，12/0。传了baseline参数但未执行Baseline变体。
- CLR：`tests/test_shrine_transactions.ps1 -Source <候选>/src -Out <独占目录> -Mutation <组>`，各timeout120000ms。完整四产品文件、真实Harmony、明确Unity/原生/传输替身，不是游戏行为。

| 组/目录（%TEMP%下） | compile/test exit | case数/失败 | 判定 |
|---|---|---|---|
| candidate-r1（etgm-677-clr-candidate-20261111-r1） | 0/0 | 158/0 | 原五新增case通过 |
| hide-r1（同前缀，hide） | 0/1 | 158/3 | 命中Spent隐藏case |
| play-r1（同前缀，play） | 0/1 | 158/2 | 命中Granted首播case |
| verdict-r1（同前缀，verdict） | 0/1 | 158/3 | 命中Spent不能播case |
| early-r1（同前缀，early） | 0/1 | 158/1 | 命中repeat先于Granted首播case |
| candidate-r2（etgm-677-clr-candidate-20261111-r2） | 0/0 | 158/0 | 补强后通过 |
| active-r2（etgm-677-clr-active-20261111-r2） | 0/1 | 158/1 | 唯一已播放系统case失败，符合预期 |

所有顶层runner均exit0。负控需编译成功、内部exit1、指定case出现一次；不是预登记全部失败集合，也没有声称runner锁定summary内部数值。实际日志及result给出的数量由checker核对。

独立静态指出已播放用例原仅检查入表与计数不增，删除Drain也可能绿；补精确key的accepted.stateDone，再加删除active门的负控。r2真正命中该case，产品未改。静态与执行职责分离；审者直接读r2两个结果，r1各结果采用独立checker交接。

日志`build/issue677-{build,static,candidate,hide,play,verdict,early}-r1.log`及`issue677-{candidate,active}-r2.log`；各TEMP保result/compile/test日志。七组生成源码、依赖与程序已核归属/路径/重解析点/进程依赖后退役，单独完整候选与最小证据保留；旧拒绝范围和local不动。

## 交付边界

本輪未跑完整原baseline CLR及票面全部变体，不因已有158通过补齐S2整条；保持**1/4（本轮+0）**。现检查无待修产品点，按用户要求合入后关闭功能Issue，不继续为勾选扩大流程。旧首候选缺陷、失败与缺证保留；R1/R2没有实机、粒子/像素/双端相位验收。未用WINDOW，N/T不适用；未部署或发行。
