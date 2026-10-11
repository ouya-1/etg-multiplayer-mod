# 环境回放顺序修复与证据边界

日期：2026-10-04。离线修复记录，不是 LOG1004-02／04 实机通过凭据。

## 已证实的产品缺陷

`src/EtgMultiplayerEnvironment.cs` 的 `HandleEnvironmentState` 接收较新状态后更新权威账本，但没有撤销同一对象较旧的 `pendingEnvironmentReplays`。当旧 HP=90 因预算不足排队，而新 HP=30 立即应用时，下一次 drain 仍会把本地 HP 写回90。此处不是无写入方的旧 `pendingEnvironmentStates`。

`DeferEnvironmentReplay` 在4096项满队列时直接拒绝所有入队，包括已有ID的较新状态替换；这会保留旧状态而丢弃新状态。

改动：

- 仅在新修订通过完整校验及序列去重后，清除该ID的旧回放包、时间、楼层／代次及重试记录，再接纳新状态。
- 容量限制只拒绝新增ID，允许满队列中的同ID替换；仍克隆输入包。
- 不改变协议、宿主伤害权威、原生门逻辑或原有终态重试策略。

## 可执行证据

扩展既有 `tests/test_environment_terminal_replay.ps1` 和 `tests/EnvironmentTerminalReplayTests.cs`，从冻结源码提取真实接收、入队、清除及drain方法。原生对象应用使用桩，`nativeUnityExecution=false`。

| 证据目录（相对于build） | 结果 |
| --- | --- |
| `environment-terminal-replay-20261004-230549-247` | 修复前实际方法反例失败：`FAIL: superseded queued HP cannot overwrite newer HP` |
| `environment-terminal-replay-20261004-231158-181` | 修复后41项通过，包含旧包／坏包不驱逐、终态替换、序列回绕、满队列和楼层／连接隔离 |
| `environment-terminal-replay-20261004-231158-235` | 移除覆盖清除的变异被同一HP反例检出 |
| `environment-terminal-replay-20261004-231158-420` | 恢复满队列拒绝替换的变异被检出 |
| `environment-terminal-replay-20261004-231158-445` | 恢复原终态丢弃策略的变异被检出 |
| `environment-break-completion-8f6abf626e884c178492b6eb16995cd1` | 相邻破坏终态10项通过 |
| `dragun-bridge-20261004-231047-492` | 相邻桥梁31项通过，并检出桥梁变异；夹具补齐既有压力门分流边界 |

旧 `audit_live_20260929_round2.ps1` 的方法提取和队列桩同步加入新清除依赖；该审计所需历史PID262760／93648日志未找到，尚未运行，不计作通过。

`build_and_run.ps1 -BuildOnly` 编译通过，未部署。当前DLL包含本修复及原先已有的诊断／结算改动，不对应旧拾取hotfix：

```text
src/EtgMultiplayerEnvironment.cs
CCC4CD35C7E2005C6E658DCC3718E737AF00E4E3E1A7579DA1BB0806D99C8AD4
build/EtgMultiplayerMod.dll
43D0797E28997F6F46C9E71B3B5756A1F5993A4A0DC2F9BE8B65F3FFC6503E15
```

这只是本次观测身份，不是完整批次冻结或发布凭据。各回放用例目录保留输入快照、SHA清单和结果。

## 水桶／壁炉OMP报告复核

只读工作 `ctx_0097ccbb1afb` 已交付并释放。原报告保留在 `build/review-20261004-batch/environment/REPORT-log1004-02-env-kick.md`，SHA256为 `3BE028EB9E6D7F05920D6B1ABDD809B0A2A5F88BF877C6DA41E3A8330FF38201`。

只接受其原生调用链及缺少直接集成入口的源码定位，不接受其根因及实现方案已获证明的表述：

- 报告C1～C3是条件模型，不证明历史场景里水迹必然无法抵达壁炉；还须核对现有goop回放等间接路径。
- 在客机重复原生 `Kick` 不等于同步权威轨迹，可能重跑碰撞、伤害或水迹副作用。运动、停止／破坏及宿主校正尚未实现。
- 报告建议的新类型白名单上限与10／11类型不一致，不能直接照搬；直接写门碰撞也未获接受。
- “隔离阻断所有启动”已过时；现有显式授权路径可启动，并保留备份与变化审计，隔离仍未证。
- 静态／模型检查不是当前产品回归，更不是双端实机验收。

本次队列缺陷不能据此认定为老国王门或水桶／壁炉反馈的根因。LOG1004-02／04及相关原任务保持开放。后续仍需同批源码／DLL／配置冻结后的原生轨迹、灭火、开关、暗门碰撞与实际双端通行证据；本轮未启动游戏，帧率／连接／运行稳定性未采集。
