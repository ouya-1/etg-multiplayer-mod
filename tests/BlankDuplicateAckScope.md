# #1122 Blank 重复请求 ACK 夹具

产品基线 `0ae2e2b1`，Issue1122 / PR1123。作者树 `C:/Users/admin/AppData/Local/Temp/etgm-flow-blank-ack-tests-20261115`，分支 `test/flow-blank-duplicate-ack-20261115`。只编辑测试及必要 runner；作者未编译、执行 runner、启动游戏或部署，以下是设计范围，运行结论由独立执行者提供。

#1432 相邻维护基线 `8eddd856`（含 `904d143f`，compat342）：ACK runner 抽取真实 `BlankCapabilitySlots`（255）、`applyingEffectAttributionSlot` 和 `applyingFreezeHitSlot` 字段；效果端点跟随 `ExecuteBlankEffect(..., BlankEffectSpec capability = null)` 签名，非空能力明确抛范围外异常。能力查询仍为空，既有请求与无能力 relay 仍为52字节。没有提取 `InstallBlankHooks`、`blankAdditionalEffects`、`ApplyBlankStatusEffect` 或 `IsCompletePacket`，不证明原生道具、force乘法、重复能力、状态归属或变长包准入。旧 identity caller 使用的52字节空能力包仍合法；其 caller/lifecycle 通过已有 `legacy-callers` 模式验证，历史 `test_reliable_identity.ps1` 的 local/hash 入口仍不运行。reconnect 使用真实可选参数的 builder，client effect 调用仍为七参，无新增编译接线要求。

本轮定向执行：ACK 首跑11/0/0，legacy-callers 首跑97/0/0；均编译成功，无初次失败。TEMP 独占目录分别为 `etgm-1432-blank-ack-20261123-a1`、`etgm-1432-blank-legacy-20261123-a1`，生成源码/EXE已清理，compile.log/tests.log/result.json保留。未运行原生、全套 reliable identity、payload 套或本轮负控，未用 WINDOW。

#1435 相邻维护：移除 ACK/wire 的旧 `ApplyBlankCapabilityGameplay` 端点、wire 的对应调用计数及严格 scaffold 排除项；保留真实 `ExecuteHostBlank` 仍引用的两个归属字段提取。wire 只核 `ExecuteBlankEffect` 端点次数、完整能力引用与真实账本/ACK，不证明 Gold 基础与额外伤害合并、radial wrapper/context 或原生效果。旧基线 `f300b4a2` 与主树 `multiplayer_mod/src` 的该基线加未提交 #1435 改动分别运行 ACK11/0、legacy97/0、reconnect19/0、wire22/0，均首跑编译成功、无执行异常；后者实际 SourceVersion 为 `f300b4a2 + dirty src`，不能记作纯提交测试。TEMP `etgm-1435-baseline-{ack,legacy,reconnect,wire}-20261123-a1` 与 `etgm-1435-current-{ack,legacy,reconnect,wire}-20261123-a1` 保留日志，scratch 均已清理，无清理阻断。本轮未运行负控/native，未用 WINDOW。

## 真实产品链与端点

新 `ack` 套完整抽取 `BeginBlankRequest`、`BuildBlankDatagram`、`WriteBlankCapability` → 主机 `HandleBlankUsed` → `SendBlankAck` 实际16字节 → 客机 `HandleBlankAck`。客机 pending、计数、`TickBlankRequests` 重试间隔/原截止失败均为产品代码，ACK 不由 fixture 手造或翻译。`IsClient`、`SetManualPeer`、`ClearManualPeer` 为真实产品；主机 slot0/无 manual peer，客机 slot1/有目标。原 `EtgMultiplayerProtocol.cs`、`EtgMultiplayerReliableStream.cs` 完整参与编译。

Queued 来自正常请求接纳；Executed 由完整 `TickDeferredBlanks` → `ExecuteHostBlank` → receiver Commit、首次 ACK 和广播产生；Aborted 由原 `BlankReplayExpiry=2.5s` 门在实际队列 tick 中调用完整 `AbortBlankTxn` 产生，未直接塞入 Aborted。Executing 由真实 receiver 的 `MarkExecuting` API 显式设置，仅证明映射分支，当前 Blank executor 并不写该状态，不能称它是原生执行中断场景。

边界替身：`SendWorldPacket` 记录原始字节/目标，不运行 socket/envelope dispatcher；控制预算允许发送且不计真实性能；原生 Blank 效果仅计调用次数并核 authoritative/replaying 模式，不证明实际清弹、伤害或声音。能力查询返回明确空能力，真实 capability 字段写入仍执行；不覆盖道具协同。profile/perf/log 为端点。没有修改方法体投影，负控除外。

## 场景与负控

新套静态枚举11场景：四状态各有 wire/consumer 两条；首次 Accepted、首次 Executed 消费；ACK 丢失的实际重试及截止。每次重复都检查账本状态、前缀、原 pending 引用、接纳计数和效果次数不变。

- Wire 固定协议期望 `Accepted=1/Executed=2/Rejected=0`，reason None0/Stale2；内部真实状态仍分别检查 `TxnState.Accepted/Executing/Executed/Aborted`，不互换这两个编号域。
- Consumer 通过实际 ACK 字节区分 accepted/executed 计数与 pending 结束；Rejected 保原 pending/firstSentAt/nextRetryAt，实际重试后仍不重执行，在原 deadline 到达且调度 due 时计失败，不误当成功。
- `direct-state` 只在生成副本的 Duplicate 分支恢复旧 `SendBlankAck(... decision.State, BlankReasonNone, ...)` 调用。要求编译成功、11场景完整结束、无 ERROR、业务 exit1，并命中四条 wire + queued/executed/expired 三条 consumer 的七个具名 FAIL。Executing 的旧值3在现 client 仍会停止等待而不计 executed，故不把它的 consumer 列为负控必败目标。额外失败保留；异常不能代替业务负控。

## 旧 caller/lifecycle 维护

修正 `ReliableIdentityCallerTests` 的 terminal retry 和 `ReliableLifecycleTests` 的 existing/terminal retry 三个 ACK 断言，新增/保留 receiver 内部状态与结果断言。旧 `test_reliable_identity.ps1` 只补产品新依赖 `BlankAckExecuted`，其历史 local/hash 流程不调用、不声称已现代化。

同一新 runner 的 `-Suite legacy-callers` 完整执行原 `RunIdentityCallerCases`、`ReliableLifecycleTests.Run`、`RunBlankLifecycleCases`，静态枚举17+40+40=97项，编译两份旧 fixture 原文件和实际 Blank/Death caller members。只有计分入口新建，不运行旧 `ReliableIdentityTests.Main` 的旧协议125断言、payload 套或 R2 全套，不冒充完整245项历史回归。此模式保持旧 ACK 记录端点边界；完整 byte→consumer 由新套承担。`direct-state` 必须检出上述三个修正后的具名 FAIL，不能改内部 state 期待制造通过。

## 执行入口与组合边界

独立执行者用 PS7 `-NoProfile`，传实际产品 `-SourceDirectory`，每次全新 TEMP 直接子目录：

```powershell
pwsh -NoProfile -File tests/test_blank_duplicate_ack.ps1 -OutputDirectory "$env:TEMP/etgm-flow1122-ack-r1"
pwsh -NoProfile -File tests/test_blank_duplicate_ack.ps1 -NegativeControl direct-state -OutputDirectory "$env:TEMP/etgm-flow1122-direct-state-r1"
pwsh -NoProfile -File tests/test_blank_duplicate_ack.ps1 -Suite legacy-callers -OutputDirectory "$env:TEMP/etgm-flow1122-callers-r1"
pwsh -NoProfile -File tests/test_blank_duplicate_ack.ps1 -Suite legacy-callers -NegativeControl direct-state -OutputDirectory "$env:TEMP/etgm-flow1122-callers-direct-state-r1"
```

PSHOME Roslyn 只抽完整成员；不调用历史 hash/local 入口、不复制游戏程序集。结束检查输出绝对路径、祖先/文件无重解析、所有权及活跃消费者，清理生成 C#/EXE，保留 compile.log/tests.log/result.json；拒绝保持 BLOCKED，不绕过。

本树未引入 #1110 产品或其四个测试文件，避免把仍含旧 DropAll 的基线当流正控运行。#1110 r2 19/2 原证据保留；待1122产品前置合入后，执行者在组合源运行其独立流套。当前 Blank/ACK 抽取不经过 `DiscardConnectionWork` 或 reconnect reset，因此没有医生 cursor/catchup 的 stub 依赖。完整产品编译、1110组合回归、真实传输/Unity 均不由本套代证。未用 WINDOW，N/T不适用。
