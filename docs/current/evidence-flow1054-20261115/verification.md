# #1054 接力源码与离线验证

基线`77b7ffde`，PR1057；已融合NPC PR1055/1056及武器PR1053，候选compat292/插件0.292.0/host14。产品主链`40819779`，合法枪手checkpoint选择`fddf248a`，返回Eevee`6bbda746`，整合`b6c67f6e`。当前4/4（+4）只限票面源码/离线，不实机/发行/部署；未用WINDOW，N/T不适用，安装271保持。

## 实现边界

仅原Infinilich接力调用排队，原Eevee/未解锁条件及主机Prefab赋值不替写；等待旧局Boss/个人进度ACK，随后复用新run/epoch/首层描述符。主机换枪手，在线队友保自己的Prefab并执行真实QuickRestart；清旧演出、NPC贡献和钱包命名空间。SHORTCUT保原起点，SUPER接力仅此分支规范NORMAL，不补原接力已跳过的Super奖励。

原生QuickRestart负责ClearPlayers/EndSession/BeginNewSession，不提前设置Gunslinger Past/解锁。Mod结算按钮原来绕过未解锁枪手返回Eevee逻辑，现把同原生条件置于EnterFoyerRestart。主机合法checkpoint枪手已获该局授权而前厅旗不存在时，以inactive临时参数复用原选角协程，同步生成后销毁；不注册长期旗、不写解锁或收费。

离线跨接力未支持：既有ResetParticipantRun会移除离线记录，旧epoch journal无法恢复第二局；全员在场主链静态无阻断，不把预捕获名单说成离线恢复成立。等待ACK仅覆盖该进度通道，不声称所有旧消息排空。

## 已执行

| TEMP输出 | 结果 | 限制 |
|---|---|---|
| `etgm-flow1054-full-r1` | 首轮接力产品完整编译通过，0错误/102警告 | 当时dirty核心候选，未含后续恢复及回Eevee补点 |
| `etgm-flow1054-full-r2` | 495源、0错误/102警告 | 6bbda746，含NPC合并与恢复/返回补点，工具/编译器exit0 |
| `etgm-flow1054-full-r3` | 495源、0错误/102警告 | b6c67f6e，融合武器PR1053后的完整编译，工具/编译器exit0 |
| `etgm-flow1054-selection-r1` | 23/0，编译/测试/runner均0 | 完整产品选择方法及原生Foyer协程；Unity生命周期/资源、认证前置、完整恢复编排为替身 |
| `etgm-resume494-flow1054-cost-r1` | 21/0 | 旧角色恢复费用回归，按现役TEMP入口执行 |
| `etgm-flow1054-foyer-r1` | 编译失败CS0103 LobbySeatReservationMask | 新依赖未进旧夹具，非产品编译失败；原输出保留 |
| `etgm-flow1054-foyer-r2` | 390/0 | 补普通StartSession(false)未用分支依赖，真实nativeRestart席位留接力夹具 |
| `etgm-flow1054-delayed-r1` | 22/0 | 保延迟重开/菜单早分流，原生QuickRestart主体在该回归是替身 |
| `etgm-flow1054-route-r1` | 419/0 | Ark/捷径真实方法与codec回归，原生生成及恢复编排仍有替身 |
| `etgm-flow1054-relay-r1` | 243/0 | 原接力分支投影、真实Harmony及完整原生重开/角色清理/统计会话方法 |
| `etgm-flow1054-relay-r2` | 243/0 | 仅修负控断言空指针后复验，编译/测试/runner均0 |

选择五负控missing-fallback、active-selection、leak-selection、wrong-checkpoint-character、charge-existing均编译0/test1/runner0，命中授权选择、临时对象或费用业务FAIL。静态独核确认inactive参数的原生Start不运行、选角首次yield前不再需要flag、延迟输入协程只持玩家，销毁参数不终止Foyer宿主。

接力九类负控：missing-relay-hook、ack-bypass、restart-flag、client-first、clear-players、end-stats、mod-live-stats、foyer-locked-prefab在r1均编译0/test1/runner0；coordinated-r1编译0/test2，是错误回厅后断言访问空描述符的INFRA，不算有效负控。修断言先检查描述符存在/sessionStarted后，coordinated-r2编译0/test1/runner0，命中“relay creates one new run”业务失败；旧INFRA保留。

夹具抽取原Infinilich中包含QuickRestart的整个顶层PrimaryPlayer分支，保真实资格、clear-Hell flag、Prefab、options、等待及重开；此前clockhair/死亡与之后普通结局未执行。完整原生QuickRestart、ClearPlayers、ClearActiveGameData、PostQuickStartCR、GameStats的BeginNewSession/EndSession执行。ResetCombatSession只投影其真实统计清理语句，其他战斗重置未执行。引擎加载替身按Prefab新建玩家并调用真实DescribeNativeDestination/BeginHostFloor，不是真实加载钩子。主链用两在线席；另一个离线槽仅证明捕获早于ResetParticipantRun，未跑后续屏障及名单收缩。

原生ClearPerLevelData在夹具只计调用，旧37击杀归档断言不能证明完整原生层统计落盘。装备为夹具初始值；NPC/钱包端点、ACK收集、资源/存档/收发/世界生成及Unity生命周期均为替身。真实方法覆盖新run/epoch、描述符接收与Tick、原生身体销毁和会话统计替换、SHORTCUT0–4、SUPER规范、主客回厅Prefab与未写解锁/Past。不能把以上结果升级为真实Steam、四端、装备资源或原生全流程验收。

产品与夹具由独立只读人员复核；临时选角对象、首层restart/journal及同epoch恢复未发现新增在线阻断。客户端journal不含完整原生sessionStats/savedStats/synergy是既有边界；接力首层主机checkpoint被restart门跳过，后续层描述符不带restart，checkpoint codec不保存此动作。离线跨接力未支持、首层主机恢复缺口和旧客户端原生统计缺证保留，不通过静态分析补造验收。

## 清理

各runner已核TEMP路径/重解析祖先/所有权/消费者后清生成源码、依赖、EXE/DLL/RSP，保轻量结果/日志。选择组无编译诊断时部分旧runner未落compile.log，退出码由result记录；不倒填旧日志。活跃隔离树作为输入保留，不触碰local、正式插件、存档或.codegraph。
