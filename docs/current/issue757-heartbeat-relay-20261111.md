# #757 心跳中继连接归属修复

基线：`458b5d9a`（PR748，协议248）。本次不修改消息格式、协议版本或正式插件；与 #750 独立 PR，不互相依赖。

## 问题与窄修

星型三端中，主机 A 将客机 B 的心跳转给客机 C，用于 B 槽位保活。原接收方法按运输来源 A 解析 B 的连接专属累计计数与 stamp/echo，可能污染 C↔A 的丢包诊断和正常 RTT 回显。既有 echo 匹配通常仍拒绝错误 RTT 样本，不代表每条 RTT 都错误，更不能据此声称游戏卡顿或无限回包风暴。

`ApplyRemotePlayerPacket` 仅增加 `(!IsClient || slot == 0)` 的尾部处理条件：主机仍解析直接客机，客机只解析主机 slot0 的连接尾。中继槽位 `lastRx` 在条件之前更新，原心跳 return 与姿态年龄保持不变，不删除中继。

## 检查与独立核验

- 产品/测试由编辑代理编写，主会话执行命令，独立静态代理核验；主会话不是产品/测试作者。
- `tests/test_heartbeat_relay.ps1` 从实际候选抽取 Apply/Relay/计数/RTT/Prompt/Send/Fill/Ping 表方法。四种包长 24/28/36/45、双计数基线、真实星型存储及双向直接连接：**192检查、0失败，编译/测试退出0**。
- 修前负控只在内存切片去掉新条件：**192检查、23失败、退出1**，均属于 relay；其中目标 count 6、ping 4、prompt 4 均检出，直接连接用例无失败。测试总入口按预期负控返回0。
- 私有全产品编译：**440源码、63 PNG、18引用、73警告、0错误，退出0**。
- 独立静态核验 **confirmed（S1/S2方法行为与测试有效性）**，审阅完整补丁、实际候选及执行日志；全编译结果亦与候选源目录相符。不是 Steam/Unity 实机结论。

固定 `wf-checker` 因旧哈希要求与现行无哈希规则冲突而 BLOCKED、零执行；本轮命令均明确记为主会话执行，不冒称 checker 通过。

## 复跑与轻量证据

```powershell
& <pwsh7> -NoProfile -File <候选>/tests/test_heartbeat_relay.ps1 -SourceDirectory <候选> -OutputDirectory <候选>/build/heartbeat-relay-review
# 从游戏主检出读取编译规则，产品源固定为候选
& <pwsh7> -NoProfile -File tools/build_review_candidate.ps1 -SourceDirectory <候选>/src -OutputDirectory <TEMP>/steam-heartbeat-review -CompileTimeoutSeconds 110
```

指定 PowerShell 7：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`；每命令外层120秒。

本轮方法回归日志与结果：编辑候选 `agent-a20b3679cf8a510d3/build/heartbeat-relay-maincheck-20261111-a20b3679/` 的 product/before-fix 编译与运行日志、`result.json`。全编译结果：`%TEMP%/steam-heartbeat-build-4b-20261111/result.json`。生成 CS/EXE 和全编译 scratch 已由入口清理，仅留日志、小结果与活跃候选；不创建 local 产物。

## 边界

- 未实机、部署或发行；未用 WINDOW。当前真实 Steam、异地四人及完整流程不在本轮检查内。
- `hbNoCount` 不再计入旧24字节的中继心跳，这是尾处理短路的诊断变化；不能称所有诊断完全不变。
- 测试 SendTo 边界本身复制数据，所以“不同引用”断言不单独证明产品 relay 克隆；核心计数/RTT/回包隔离由独立状态断言与负控证实。
- 本轮修复与原始发现曾分别核验；交付复核未重新穷尽全部接收 dispatcher、slot认证或网络运输路径。

## 最新主线四票组合

基线`d960feb3`，组合`0f31a4ff`包含#750/#757/#758/#763，保协议249及既有主线。独立未编辑执行者`execute-715`运行指定PowerShell7 `-NoProfile -NonInteractive -File <candidate>/tests/test_heartbeat_relay.ps1 -SourceDirectory <candidate> -OutputDirectory <candidate>/build/heartbeat-relay-integration-r1`，timeout120000ms，一次exit0。candidate绝对路径见[#750组合记录](issue750-steam-connection-phase-20261111.md#最新主线四票组合)，该记录亦保本轮完整442源编译证据。

本轮product compile0/run0 **192/0**，before compile0/run1 **192/23**，均正常summary、无少跑。23均relay：count6、baseline3、ping4、no-prompt4、keepalive4、table2。此为实际日志分布；runner硬门只锁count6/ping4/no-prompt4、无非relay FAIL及单一summary，不声称硬门完整锁23项。

证据：`%TEMP%/etgm-triage-20261110/integrated-network-pickups-network-r1/{checks.json,heartbeat.log}`及上述candidate/build目录的product/before-fix compile/log/result。生成CS/EXE已由owner/reparse/双字段consumer核验后精确清理，保轻量日志。旧checker零执行BLOCKED不改写。独立产品/runner/full限定确认后额度402停止，旧partial保留；后续独立Opus五份证据窄补核已确认上述退出码、summary与23项实际分布，未执行测试、不重审产品。compile按result、cleanup未盘点，来源与限制不扩大。无真实网络/Steam/Unity/实机或WINDOW；原3/3本轮+0。
