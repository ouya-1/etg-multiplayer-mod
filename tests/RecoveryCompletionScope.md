# #1098 幽灵恢复保护顺序回归

产品基线 `76537ab8`，PR1099，仅 completion 一增二删。测试隔离树 `etgm-flow-recovery-damage-tests-20261115`；作者仅写夹具、静态审查及提交安全检查，未编译、运行 runner、游戏或部署。由 Wegener 独立执行。#1098 当前 0/3，本提交不补勾。

共用 `RecoveryCompletionTests.cs` 和现役 `test_recovery_completion.ps1`，沿用 #1085 的 runner 维护前置；没有第二套 completion runner。Clone 三文件随共用入口保留，但该产品基线没有 Clone 新捕获/恢复实现，不能在此基线上跑 `-CloneRecovery` 并当作 Clone 验收。后续合入 Clone 产品后仍使用同一入口。

## 执行入口

以下命令交执行者使用，本次作者没有执行：

```powershell
pwsh -NoProfile -File tests/test_recovery_completion.ps1 -OutputDirectory "$env:TEMP/etgm-flow1098-completion-r1"
pwsh -NoProfile -File tests/test_recovery_completion.ps1 -NegativeControl old-damage-order -OutputDirectory "$env:TEMP/etgm-flow1098-old-order-r1"
```

每次输出必须是全新 TEMP 直接子目录；已有输出不覆盖。`-SourceDirectory` 可指定整合产品 src。保持 PSHOME Roslyn、真实编译/退出/具名失败判据、重解析/所有权/活跃消费者检查与 finally 清理。无 SHA/前后身份回执/回收量统计，不依赖旧 `verify_recovery_completion_spans.ps1`。

## 新用例

- journal/checkpoint 两条路径，各自真实执行完整 Capture/Require/Apply/Publish completion 和共享 RestoreCoopPlayerNative；普通角色、Robot、已有生命、仅甲，以及保存保护、debug god、无旧 coop owner 的 recoverySavedPreventDamage true/false。
- 每个接入 CompletionNative.Run 的替身端点调用前后观测保护：进入 ghost 恢复时为 true，ghost 退出、输入处理、invulnerability 均仍受保护；只有既有最后保护写回恢复最终值。未插桩端点及 Unity 内部过程不在观测范围。期间 Managed（含 flags/waiting）不提前发布，成功后相同 ACK 不重放。
- 失败注入：ghost helper 入口前后、ghost input 段后、invulnerability 后、RecoveryInput 释放后、最终保护写入前后。检查未发布、未持久化、失败实例被保留、相同 ACK/新 nonce 不重放。旧健康写回退休用例及其余 fault/retire 用例保留。
- `old-damage-order` 只在生成的完整 completion 副本恢复旧的提前 `nativeDamage=coopDamage` 和旧 helper 参数；要求编译成功、testExit=1，并命中 `completion-damage-order-revive-journal-normal`，失败原因包含真实保护不一致。编译错误、任意其它断言失败不代目标负控。

静态枚举预计旧 252 条中 247 条保持主业务，5 条移为独立执行的 observations；新增 30 条保护成功/失败用例，预计主业务 277 条与 observations 5 条。此数字是代码枚举，不是执行结果；runner 从实际日志与唯一 summary 核对数量。

## 五项旧反例照实报告

旧 `etgm-flow1085-completion-r1` 的 **252/49** 与五条原 FAIL 保持原样。按原生调用核对及 Parfit 独核，新 run 仍真正执行原退休注入，计算原 `Calls.Count` 立即不再增长断言并打印 `oldAssertion=FAIL/PASS`，不改成 SKIP，也不把 observation 计入主业务 PASS。

| 原用例后缀 | 超出真实调用保证的假设 |
| --- | --- |
| boundary-down-collisions | CollideWithOthers 是普通字段，夹具人工赋予退休回调 |
| boundary-down-flat-color | 材质函数没有该退休回调；产品在整组末尾校验 |
| boundary-down-shader-flag | 同上，组内继续调用不等于真实回调后漏校验已证 |
| boundary-down-animation-stop | 原 Stop 状态处理后还有 input，整组末尾校验 |
| boundary-revive-hand-render | 首次 ghostliness 调用后还有 shadow/input，整组末尾校验 |

每项 observation 记录注入确实命中、继续的具体调用、旧立即停止判据、Managed 未发布、持久化未执行、失败实例及重复 ACK 不重放；后面这些边界若失败，runner 仍整体失败。输出独立 `RECOVERY-OBSERVATIONS` 摘要，必须五项各一条；成功业务状态为 `PASS_OFFLINE_ONLY`，整体状态为 `PASS_OFFLINE_WITH_REPORTED_LIMITATIONS`，不能报告“全部测试无缺口”。负控同样保留五项观测，不用它们替代目标业务 FAIL。

## 原生边界与证据限度

`HealthHaver.PreventAllDamage`（decompiled/HealthHaver.cs:74）、`SpeculativeRigidbody.CollideWithOthers`（:123）是普通字段，真实保护尾部没有 setter 回调。夹具属性上的 Before/After/异常是模拟端点。最终字段写入前抛错的合成用例会在预期已经更新、字段尚未赋值时失败，catch 不再拥有匹配租约：记录保护仍 true、未 Publish、输入此前已解除、失败实例不重放；这不是原生 stfld 存在可抛回调的证明，也不据此新增生产 guard。写入后故障则检查现有 catch 重新保护与输入锁。

`ClearGhostShots` 原端点增加 `ghost-restore-entry` 观察点，仅用于定位完整 helper 的入口；不抽换完整 helper，不把这个空端点称为真实 ghost 弹清理。Unity 物体/HealthHaver/材质/渲染/碰撞、admission、原生 floor-ready、inventory 安装、transport 和 persistence 仍为原夹具替身。真实完整编译、Unity/Harmony、双端/四端、实机与进程重启均由其它证据单列，本提交不声称通过。未用 WINDOW，N/T 不适用。
