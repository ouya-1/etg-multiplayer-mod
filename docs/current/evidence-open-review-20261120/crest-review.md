# #509 与纹章队列：独立离线复跑

日期：2026-11-20，Asia/Shanghai。只读产品、测试和运行器；未编辑源码/测试，未 API、提交、游戏、Unity 或部署；未运行最终全产品编译。未用 WINDOW。

## 输入与命令

主仓/cwd：`C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod`。PowerShell 7.6.5，禁 profile。

集成树：`C:\Users\admin\AppData\Local\Temp\etg-open-fixes-20261119`，开场 HEAD `fd425ec5257db6fe74a972795bd6977cc901edd0`。执行读取工作区文件，包括当前产品、吊灯 runner 的新增提取和 CrestOfferingTests 适配；不是纯提交快照。

```powershell
pwsh -NoProfile -File 'C:\Users\admin\AppData\Local\Temp\etg-open-fixes-20261119\tests\test_hanging_interaction.ps1' -SourceRoot 'C:\Users\admin\AppData\Local\Temp\etg-open-fixes-20261119' -OutputRoot 'C:\Users\admin\AppData\Local\Temp\etg-audit-509-rerun-20261120-0021' -Mutations
pwsh -NoProfile -File 'C:\Users\admin\AppData\Local\Temp\etg-open-fixes-20261119\tests\test_crest_offering.ps1' -Mutations
```

调用前完整审阅两套 runner 及 fixture。吊灯指定新的 TEMP 直属目录；纹章 runner 没有输出路径参数，按原逻辑在隔离树创建新目录 `build/crest-offering-20261120-002356-695`。未写主仓共享 build。两套运行器无哈希门禁。

## #509：行为符合预期，运行器清理受阻

实际输出：baseline executable exit 0；`RESULT scenarios=6 passed=6 failed=0`。六个场景为：

- ManualRoundTrip：请求、Busy 入队、原生入口源码模型、发布、ACK、请求者和观察者重放、fallen 后不再创建事务。
- InvalidRequests：格式/slot/ID/事务/坐标控制，以及壁链中心实际距离除二、严格小于 1 的边界。
- BodyCenterAndConnectionBoundary：hitboxOffset 将 transform 边界修正到身体中心；连接、恢复、楼层、姿态过期控制。
- RetryAndIdempotence：相同事务等待期间返回 Busy、不重复排队；丢失 ACK 后返回记录结果；已fallen新事务不重落；原超时。
- FloorLifecycle：旧楼层排队请求变 Unknown，真实清理成员重置队列/ledger/pending/计数器，清层后同序号重新执行。
- OriginalPathsAndSharedChain：主机/单机、自动触发、shot 回调、共享链实际 SubTriggerAnim 方法体、双方附属原入口及重放不新增请求。

三个变异均编译成功、executable exit 1，且各仅运行指定场景，实际命中特定断言：

| 变异 | 实际失败 |
| --- | --- |
| NoInteractPrefix | client manual interaction sends request before local fall |
| NoHostDispatch | host tick performs native entry then publication and applied ACK |
| NoSubsidiaryPassThrough | client shared-chain animation enters subsidiary native fall without request |

随后 finally 抛出 `Cleanup blocked: output still has active consumers.`，**runner exit 1**。结果应记为行为正控/负控符合预期、整体运行器 `CLEANUP_BLOCKED`，不能写整体 PASS。

清理异常发生于删除循环之前，并阻止尾部 result.json 写出；实查 result.json 不存在。原结果保存在：

- `C:\Users\admin\AppData\Local\Temp\etg-audit-509-rerun-20261120-0021\runner-console.log`
- 同目录 baseline / NoInteractPrefix / NoHostDispatch / NoSubsidiaryPassThrough 下各自的 compile.log、result.log。

没有补造缺失 result.json，没有重新运行已结束测试或重试/绕路删除。四个场景目录内生成源码和 EXE 因清理拒绝仍保留，其用途不是永久证据，只是本轮受阻残留。随后只读消费者查询为 0，不追改旧清理结论。

runner 的消费者筛选会匹配任何包含 OutputRoot 的命令行，因此父级启动包装命令也可能被计入。此次错误未输出阻断 PID，不能确认本次是哪一个进程；这只是已定位的筛选范围限制。另一个实际问题是 finally 的异常使已完成的行为结果无法落到 result.json，需使用保留下来的原始日志报告。

## 吊灯夹具边界

当前 runner 从主仓 decompiled 提取实际 Interact、Trigger、TriggerFallInteracted、TriggerFallBroken、GetDistanceToPoint、SubTriggerAnim 方法体；从当前 Lifecycle 提取 CoopSlotConnected、TryCoopPosition；从 Environment 提取当前 hook 安装片段及发送、排队、Tick、ACK、重试、发布、重放与清理成员。独立核查 fixture 的共享链事件确实调用所提取的 SubTriggerAnim；不是单纯由测试直接把 m_subsidiary 置真。

但 `HarmonyLib` 在这套 fixture 内由自定义类模拟注册/前后缀派发，**没有加载真实 Harmony 或实际打补丁**。网络是内存队列；对象身份是 fixture Identity；Unity对象、房间和组件是 CLR 替身；Start 的资源/共享链装配没有提取，而由 LinkSubsidiary 建立事件订阅。Fall 只计数和触发模拟 animator.Play，StartCoroutine 同步执行；真实物理落下、碰撞、破坏副作用、伤害/爆炸、音画、异步动画调度和真实帧序未执行。

本次定向回归支持之前 P2 修正：真实 SubTriggerAnim 方法体先写 m_subsidiary，再进入当前前缀；撤去 subsidiary 放行后命中预期失败。TryCoopPosition 的身体中心计算也由当前产品方法体执行。六个场景是测试组织单位，**不对应六项 Issue 验收，不新增票面勾选**。

## 纹章：129 检查及 8 个指定负控符合预期

runner exit 0，baseline executable exit 0，实际输出 `CREST-OFFERING checks=129 failures=0 nativeUnityExecution=false`。

八个变异均 executable exit 1，且逐个核对实际日志与指定失败一致：

| 变异 | 实际失败 |
| --- | --- |
| NoQueueDeadline | expired queued request never begins collection |
| NoCollectionDeadline | collection deadline does not renew |
| NoDialogDrain | host dialog does not block crest queue |
| NoQualification | replacement cannot qualify original confirmation |
| NoCommitJournal | failed host journal cannot authorize open |
| NoExactReference | concurrent rejection never recaptures replacement |
| NoNonrequester | requester and nonrequester consume at commit |
| NoRecoveryBinding | recovery binds old token to restored exact inventory |

结果：`C:\Users\admin\AppData\Local\Temp\etg-open-fixes-20261119\build\crest-offering-20261120-002356-695\result.json`；各 case 的 result.log/compile.log 和 runner-console.log 同目录保存。

独立核查本次适配：fixture 加入 EnvironmentHangingRequest=9 及 RatTrapdoor 类型/常量，ApplyHangingInteractionRequest 与 RatTrapdoor 入口均使用明确 throw 的排除场景桩。当前实际 TickHostEnvironmentRequests 仍由 runner 从当前产品提取，没有用旧 Tick 副本替代。129 检查通过说明既有纹章队列、对话例外排队和普通队列恢复场景未误入这些新桩；不是无条件返回成功来掩盖分支执行。

这是当前所测纹章场景的回归证据，未测试真正吊灯请求与纹章并发的混合压力，也不证明所有环境队列分支。此次命令未传 -Persistence，不能称完整持久化专项重跑。

纹章 fixture 的 Harmony 为桩；CrestDoorController.Open/玩家物品移除、Dungeon协程和传输由 CLR 模型提供。相关产品源码、队列方法和本次内存序列化路径实际执行，但没有加载游戏程序集或执行 Unity 原生门动画、真实存档 I/O、实际网络或游戏伤害。

## 本轮收尾

纹章 runner 不自带清理。独立核对本轮精确输出根、所有祖先、case目录和目标文件均非重解析点，目标均在此新输出内，文件所有者与根一致（BUILTIN\Administrators，当前 token 所属组），无活跃进程依赖后，只删除本轮 baseline + 八个变异生成的七个 .cs 和 test.exe。删除采用同一 PowerShell 的 Remove-Item -LiteralPath，未递归处理 build、未碰其他输出。无残余生成目标，保留编译/运行日志、result.json、runner-console.log、cleanup.json 和本报告。

纹章清理记录：同目录 cleanup.json；清理后未重跑测试，不把只读收尾当测试通过。吊灯已受阻目录保持不动；未碰 local 或旧拒绝目录。

最终全产品编译按用户要求等待 poof 提交集成后另跑；本轮上述测试不替代该编译，也不替代任何实机验收。
