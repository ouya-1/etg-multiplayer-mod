# #1069 relay接纳与首份末姿态夹具

真实修前固定 `a25bc9bf`。产品为 `bcb8647b` 和 `277e5ff7`；执行时compat296，保并行监牢后的最终组合297，wire255。fixture `1ceec29f`整合为主树`cc75b59e`后，独立执行r1完成，独核接受fixture及原日志；实现者未运行测试或编译。无实机、无WINDOW，原#1051及#988的执行结果不改写。

## 复用入口与预期

复用 `test_player_shot_production_temp.ps1 -Relay`，完整production/lease/receiver/model/codec文件和真实Hello/assignment/binding/DropConnection提取沿原入口。原159项由production136项与#1051新增23项组成；只移除锁定旧范围的`admission1051-relay-unchanged`，其余136项和22项本地接纳用例保持，再加入20项新relay合同，合计178（159−1＋20），不是原159项全保。model仍16项，非法flags输入由0x10改0x20，r1已取得新结果，没有继承旧16/0。

`-Admission`现在仅是`-Relay`别名，在issue和baseline处理前归一化；两者均为#1069、默认`a25bc9bf`、production178/model16。源码直接调用`RunPlayerShotRelayTests`，旧relay不变分支、159计数及六失败配置已退休。显式传入退休基线`cc9011c7`（含完整commit写法）会在创建输出目录、复制或编译前报错并给出现役Relay命令，不静默覆盖。未指定两个开关时仍走#988默认入口及其原基线`56237532`。

现役完整命令形状如下；只有另有执行任务时才使用尚不存在的TEMP直接子目录：

```powershell
pwsh -NoProfile -File tests/test_player_shot_production_temp.ps1 -Relay -Mutation NoRecordFilter
```

首次三控制组合已在`TEMP/etgm-relay1069-current-20261115-r1`执行结束，原日志和result保留。别名维护仍映射同一178/16集合，不重跑六套；独立差量核接受，executor在0c24a6f9完成PS解析0错误、初始化AST映射检查，并实际以-Admission/cc901基线调用一次，退出1、明确退休提示，输出目录调用前后均不存在。完整cc901哈希仅静读核匹配同条件，未重复调用。这是入口拒绝预检，不计产品失败，也不宣称更新后全suite重跑。若后续只复查变异，按实际需要窄调入口，不直接重复全套。

冻结判据与r1实际结果一致：候选production178/0、model16/0；真基线production恰好8项指定断言失败、另170项通过，model16/0；NoRecordFilter仅混合window用例1项指定失败、另177项通过，model16/0。六次编译均退出0，无ERROR、无超时，case无缺失/重复；production退出码分别0/1/1，model均0。runner逐项核完整`FAIL case :: InvalidOperationException: message`，同名不同消息或任意其他异常不得充当负控。这些是原r1证据，不声称本次别名差量已运行。

| 真基线指定失败 | 精确消息 |
|---|---|
| relay1069-live-hello-birth | Fresh live relay missed the accepted recipient. |
| relay1069-reconnect-birth | Fresh live relay missed the reconnected recipient. |
| relay1069-terminal-bit-produced | Local End did not encode TerminalReplay. |
| relay1069-terminal-bit-decoded | TerminalReplay bit rejected by frame decoder. |
| relay1069-same-pump-birth-before-end | Pending relay birth was skipped before End. |
| relay1069-wouldblock-waits-before-end | Blocked terminal birth did not attempt pose first. |
| relay1069-independent-target-ending | Pending relay birth was skipped before End. |
| relay1069-wrapped-pose-end-headers | Pending relay birth was skipped before End. |

## 实际链路与边界

`RelayScenario`复用现有Unity/资源/传输桩及实际Hello、DropConnection。实际Capture登记本地shot，`ForgetLocalPlayerShot`调用实际End采集最终位置/冻结速度/置位；正常sender Step调用真实BuildPlayerShotPacket及BuildPlayerShotEndsPacket。主机先读实际EnvelopeCodec产物，再连续调用真实RelayPlayerShotPacket，真实HandlePlayerShots/HandlePlayerShotEnds、Enqueue、Tick/Flush参与。主same-pump场景先让sender按正常时间生成两包，再在相同host时间连续交付，期间无host Tick；原序号自然递增。回绕场景仅设置初始sequence为MaxValue-1，后续由原header方法推进并跳0。

实际外层PumpReceive/HandleWorldEnvelope调度未执行，等价输入次序由夹具驱动，不宣称实际网络泵或Steam测试。WouldBlock/expiry场景先交末态，再让sender正常推进发End，保留较早observedAt；没有手动改target due。双目标场景正常live发送让一个目标成功、另一个WouldBlock，再正常推进sender至末态/End，证明已birth目标直接结束、未birth目标独立补姿态。

live接纳两个负控使用实际低4位live包，基线decoder正常接受，失败归因新目标缺发。末态生产/同Pump用候选和基线各自真实End/编码产物，不向基线补0x10。仅`terminal-bit-decoded`在实际结束包副本上显式OR0x10，以单独核新位decoder合同，不当本地producer证据；其余高位0x20/40/80仍必须拒绝。

`RequireRelayOrder`按目标核实际发送顺序、各自seq/sourceMillis、最终位置和零速度，再交实际receiver建立/退休。它不要求晚到末态恢复已退休接收对象，也不宣称至少显示一帧。expiry恰为原observedAt+0.75秒时禁止补姿态、允许End；重复End不得刷新该时刻。End成功后的1秒重复及unsent End原可持续保留合同不变，本票不修后者。

其余对照包括terminal不接纳新人、未知entry首terminal保原捕获、已birth直接End、End先处理后的tombstone拒绝、只有live缓存不能冒末态、同tuple保进度、重复/非法record不接纳、无Hello不接纳、namespace退休和会话清空。

## 独立NoRecordFilter控制

`277e5ff7`前的P1来自独立静态发现，未执行过旧bcb，不登记为旧负控失败。runner仅在独占TEMP中的candidate源码副本去掉一次frame合批的`entry.record == null`筛选；真基线不变。`relay1069-end-only-and-live-window`真实producer生成未知A的End和同origin活B，先让A End，再在同一次Tick的Flush尝试B的frame合批。

只在该用例实际Tick调用处，将`ArgumentNullException`且`ParamName == value`、StackTrace含`System.BitConverter.`及`FlushPlayerShotProduction`、A确实header/record皆null，转换为指定失败消息`End-only pose batch passed a null header to BitConverter.`。这仍是FAIL，候选必须零失败；其他异常不转换，按ERROR拒绝。其他位置的InvalidOperationException也必须精确匹配所属控制的case/type/message，不能假通过。真基线保留旧非null header，不应触发此P1，属于正常对照。

## 依赖与清理

PowerShell7、自带Roslyn用于原成员提取，Framework64 v4 csc/System/System.Core；Harmony/MonoMod/Cecil从明确GameDirectory的BepInEx/core临时复制。Unity、资源查询、物理发送、内容/Steam名册及无关清理为原fixture边界，CLR owner钩子仍由原用例安装执行。runner固定model/source-clock/default编码路径，不加载游戏程序集，不启动游戏。

沿原runner只清本次owned TEMP文件列表；结束核绝对路径、重解析祖先、owner和活跃消费者，移除本次源码/fixture/库/exe副本，保留stdout/stderr、提取成员行号JSON和result.json。r1结果已记录清理完成。六次compile均0error，production各19warnings、model各16，test0/0、1/0、1/0，stderr空/无超时/runner0。没有新增hash/身份回执或旧checker。完整组合另核最终2541b9b2的499源码0错误/102警告，前497源组合结果保留；不据入口预检重复行为套件或冒实机通过。
