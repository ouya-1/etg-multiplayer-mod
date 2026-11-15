# #1072 回前厅恢复退休验证

基线`09709adf`，PR1074；产品`717be327`，已正常融合NPC/武器最新main至`ed0907d3`。沿用compat298/wire255/host14/CJ13，无本票新协议。PR1074合入`22dc7d1c`，#1072按源码已合入、实机未验关闭，独立树已快进并核HEAD=origin/main。当前3/3只限源码/离线；未发行/部署，安装271保持。未用WINDOW，N/T不适用。

## 行为与范围

完成主机检查点续局后，`continuingHostCheckpoint`残留使真实`LobbyExclusiveWorkClear`永久拒绝；客机新进程恢复未完时回厅，`peer.recoveryRequired`残留使`LobbyAdmissionsClear`拒绝，但旧局已结束，握手不能再清它。候选在正常回厅退休旧恢复/续局引用与标记，保连接、身份和席位；不通过清标记声称旧局恢复完成，也不改保存的历史失败/检查点。

无玩家的已有前厅先保本人checkpoint/journal角色，随后清旧恢复工作，使用真实选角入口建体；客户端仍等房主/席位匹配，未解锁Gunslinger按原语义回Eevee。已有玩家走原QuickRestart回厅。游戏中真实在途恢复仍阻止出发。两条退出路径移除外层重复ResetCoopSession，保ResetCombatSession中的单次合作清理；不声称显著性能收益。

正常Enter路径已有ResetFloorDescriptors→CancelCheckpointTransactions，无重复新增清理。早返回路径为新进程已有前厅，不接旧barrier；当前未找到需新增防御的实际链。

## 独立执行

| TEMP输出 | 结果 | 边界 |
|---|---|---|
| `etgm-flow1072-foyer-r1` | 159/0，compile0/test0/runner0 | f43ff069 |
| `etgm-flow1072-foyer-neg-*-r1` | 17/17负控命中指定业务FAIL，compile0/test1/runner0 | 原产品与真实准入/排他门、角色及重复清理反例 |
| `etgm-flow1072-full-r1` | 497源/0错/102警告，工具/编译器0 | 首候选 |
| `etgm-flow1072-foyer-r2` | 159/0 | 新main合入后补Jail无操作依赖，真实新回厅方法未变 |
| `etgm-flow1072-relay-r1` | 243/0 | 接力/locked-Eevee回归，旧恢复退休端点为空替身 |
| `etgm-flow1072-delayed-r1` | 22/0 | 延迟重开/菜单回归，旧恢复退休端点为空替身 |
| `etgm-flow1072-entry-r1` | 390/0 | 前厅/BossRush/普通捷径回归，旧恢复退休端点为空替身 |
| `etgm-flow1072-full-r2` | 499源/0错/102警告，工具/编译器0 | f507dd1f，已含监牢/武器main |
| `etgm-flow1072-full-r3` | 499源/0错/102警告，工具/编译器0 | ed0907d3，含NPC PR1075；其后只有文档改动 |

真实执行RetireFoyerRecovery、EnterFoyerRestart、消息/Tick、角色选择方法、LobbyAdmissionsClear/LobbyExclusiveWorkClear/空间集合/prepare/倒计时/commit复查、完整ResetCombatSession/ResetCoopSession，Harmony观察次数。未把门判据恒真化；未入席/未验内容连接仍阻止准备。已有恢复证据对象保原failed/未完成，不伪造成功。

原生QuickRestart、选角协程建体、完整StartSession、Steam/网络、远端到厅及ACK是明确替身/注入；门碰撞hook和自动TickFoyerGate入口未执行，完整恢复/落盘/Unity时序及全流程未验。旧三夹具只保旧机制，不以其stub证明新退休行为；新行为由本票完整方法套覆盖。独立产品/夹具静态核验无具体阻断。

## 清理

各runner核fresh TEMP绝对路径/重解析/所有权/活跃消费者后清生成源、EXE及复制依赖，保轻量日志/result；完整编译未Retain，输出仅result。活跃隔离树保当前实现和审查输入；不触local、正式插件、存档或.codegraph。
