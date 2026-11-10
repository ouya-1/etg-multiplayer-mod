# #551 镜子尾段整合

基线`3d9b4ae7`，原PR #552 head `903668a4`，整合候选`d49725c2`。产品沿用原51行：Environment安装/清理接线，新MirrorShatter在原factory标记但不截IEnumerator；成功Break且无原协程标记时由同父镜子补眼睛/碎片尾段，不复制Break、curse或开箱收益。协议231不变。

## 本轮检查

独立执行代理在候选根`etgm-integ-1110`，指定PowerShell 7 `-NoProfile -NonInteractive`，各命令执行一次：

| 命令 | 超时 | 实际结果 |
|---|---|---|
| `tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory <候选>/src -OutputDirectory %TEMP%/etgm-551-build-20261111-r1 -CompileTimeoutSeconds 120` | 180000ms | exit0；420源完整编译，0错误/73警告 |
| `tests/test_mirror_shatter.ps1 -SourceDirectory <候选>/src` | 120000ms | exit0；20项静态/语法检查，不是镜子行为执行 |
| `tests/test_breakable_column.ps1` | 120000ms | exit0；136项模型检查 |
| `tests/test_door_state_replay.ps1 -Mutations` | 120000ms | exit0；候选59项通过，18负控均exit1且命中预期失败 |

日志为`build/issue551-{build,static,column,door}-r1.log`；完整编译结果在上述TEMP，模型结果在`build/column-20261111-021723-211-None`与`build/door-state-replay-20261111-021738-389`。

本次兼容仅给Column夹具增加镜子清理空集合；门接线检查允许精确`mirrorShatters.Clear()`在`ClearDoorLockState()`前，不接受任意位置。两个当前runner移除已取消的哈希回执/门，功能断言与负控保留。

独立静态核验对照原`MirrorController`：原factory/父链/尾序保留，主机代客与客机replay均可达postfix；没有已确认需修代码点。核验者直接读源码，执行结果来自独立checker，不称其亲自执行。原本地重复factory可能多次开启原协程仍属旧未覆盖范围，不冒称全去重。

## 交付边界

Issue原已2/4，本轮**2/4（+0）**，合入后按用户要求关闭，不再等待实机。未运行真实Unity/Harmony尾段、房间生成、粒子/可听性/跨端时序；R1/R2原生不补勾。未用WINDOW，N/T不适用；未部署、未发行。

两组模型输出已核路径、所有权、重解析点与进程依赖，退役生成源码、程序和副本，保留原始日志/结构化结果；完整候选DLL暂留。上一票#537的旧捕获生成物也已退役，原失败日志保留。此前被拒TEMP与local不动，主检出用户及其他会话WIP不纳入本票。
