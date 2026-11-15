# #1048 反射等待期间的world生命周期夹具

产品提交 `880aa465`，另有退休后晚到Applied入口窄修 `5ea57e03`，修前基线固定 `cc9011c7`。独立执行r2绑定 `929e01e7`：候选8场景/0失败/0ERROR，真基线恰好4项指定失败、另4项通过、0ERROR。双侧compiler0、89警告，test0/1、runner0；独立静态核验接受。PR1053交付限定源码/离线结果，未实机、未用WINDOW。

## 实际产品路径

runner从当前工作树以及 `git show cc9011c7:src/...` 各自取源码。15个完整协议/交接/codec/消息投递/replica/时钟/出生组策略文件，加6个文件的指定成员，名单写在runner的 `$complete`、`$selections`，执行时将来源与原行段记入 `spans.json`。字段声明按原节点整体提取、在单个源文件内按Span.Start去重，`CaptureNativeReflectionFrame`两个重载均保留；`NetworkProjectile`所引用的collision/explosion类型同时提取。`AdvanceReplicaPresentationClock`只取真实产品方法及依赖字段，fixture无同名stub。不文本替换基线，不沿用旧runner或运行旧测试。

- `RegisterHostProjectile`→`WatchProjectile`→`ReadHostProjectile`产生实际首包；fixture调用已存在的扫描补捕获路径，让首包直接走真实`BroadcastProjectileChunk`。接收端先用实际`HandleProjectileSnapshot`解码，再在资源边界物化标量Projectile并放入live两表。
- 实际`ProjectileReflectionMessageDelivery`双方通道编码、发送、接收、ACK、peek/consume Request和Grant。host用真实`HandleProjectileReflectionRequest`→`ArbitrateProjectileReflectionRequest`→`SuspendNativeReflection`→`CaptureNativeReflection`。`HostReflectionCurrent`、对象映射、scope/peer当前性均用实际产品方法。
- 调用真实`TickProjectileSync`→`WriteProjectileRecord`/`BroadcastProjectileChunk`，将编码后的0x30送入真实`HandleProjectileSnapshot`→client `TickProjectileSync`/`TickRemoteProjectiles`。TTL判断及remove编码、接收、表退休均取实际方法。
- client用实际endpoint `Execute`，但delegate**手造postState**，模拟已完成反射的速度/伤害/归属等标量，然后编码Applied。真实host `HandleProjectileReflectionApplied`→`ReproduceGrantedClientReflection`→`ResumeNativeReflection`恢复；实际publish/replica接收落实world sequence水位并拒绝晚到冻结包。此处不是实际client native反射，不证明原生ReflectBullet、完整caller tail、Owner/mask修复或客户端入口guard。

只为请求/协议成立保留必要的hash计算，未新增源文件hash、身份回执或encoded前后hash断言；产品原hash校验原样保留。stopped是否被冻结分支改写，用实际速度及位置值判断。浮点比较容差固定 `0.00001f`，NaN也会失败；sequence与phase用精确比较。

## 8个场景及真基线负控

| 场景 | 检查内容 | cc9011c7预期 |
|---|---|---|
| request-tick-applied-resume | 真实Request停用对象；等待时跳Read且发送最后world值/零速度，stopped值保持，未完成状态不发布；Applied恢复并拒绝同水位旧freeze | FAIL `awaiting reflection retired at world tick` |
| freeze-keeps-replica-past-ttl | 每50ms真实0x30发收，连续20次跨1秒，逐次核sequence/lastPacket/零速度，最后Applied | FAIL `awaiting reflection retired before freeze renewal` |
| applied-watermark-wrap | 首包在MaxValue-1，freeze推进到MaxValue再到0；Applied水位0拦两份晚包，恢复样本1继续接收 | FAIL `awaiting reflection retired before wrapped watermark` |
| ordinary-disabled-retires | 无反射记录与Stable反射记录两种普通disabled仍走0x31和client退休 | PASS |
| terminal-and-namespace-retire | 桩Die触发真实订阅回调；inactive/body缺失/null对象、epoch/session/branch/floor失效和实际ClearHostProjectileReflections均保world退休 | PASS |
| holder-route-offline-retire | timeout/closed/not-ready/移除连接；另一个当前peer的route虽包含同namespace但不是实际holder，不能续租 | PASS |
| retired-late-applied | Request后Die触发真实退休并传递0x31；随后实际编码/投递Applied并调用真实host入口，要求拒绝、不抛null-key异常、不恢复表/enable、不发送结果 | FAIL `retired Applied used null projectile dictionary key` |
| no-packets-still-expires | 仅client推进到0.80秒无包，实际TTL仍删除副本 | PASS |

上表为执行前冻结的判据，r2结果符合：候选8场景0失败0ERROR；真基线上表**恰好4条指定断言**失败、其余4条通过、0ERROR。前三条定位误退休；第四条定位退休后的真实Applied入口：`ReflectionProjectileOf`返回null被传入Dictionary。该用例仅在实际handler调用处、且处于retired场景时，把`ArgumentNullException`且`ParamName == "key"`判为明确的“不应抛异常”断言失败；不吞掉它当成功，也不将任意崩溃当预期负控。其他异常仍记ERROR。setup异常、编译失败、超时、缺case、不同断言都不算负控成立。各variant在所属场景内串行，第一次失败就终止该场景；场景数不等于所有variant独立验收数。

## 明确边界与依赖

复用 `ProjectileReflectionNativeTests.cs`、`ProjectileReflectionAgunimStateTests.cs` 的非插件标量类型，以及 `ProjectileReflectionTransportTests.cs` 的Peer/Readiness/FindPeerBySlot成员；不复用它们的测试主体。Unity对象是普通CLR对象；Die主动触发Action，真实Unity销毁后的fake-null不在本夹具内。实例化、物理transport/envelope/握手接纳、展示组件副作用与回池为桩；意外资源创建路径抛setup错误。scan列表保持空，已注册对象经真实Tick处理。实际Agunim适配器参与编译，但这些场景不挂Agunim组件，不能据此称验证了Agunim玩法。

现有Unity标量类型避免复制另一套框架。依赖PowerShell7、自带Roslyn解析程序集、Framework64 v4 csc/System/System.Core，以及游戏BepInEx/core的Harmony/MonoMod/Cecil依赖；仅临时复制库到独占TEMP输出以解析实际Agunim适配器，不做Harmony patch或读取/复制原生反编译源码。runner子进程固定关闭相关legacy/visual-only诊断开关，默认路径不受调用者环境混入。

续发仅证明有正常冻结样本抵达时不被0.75秒TTL误退；连续丢包超过0.75秒仍退休，不保证弱网永不消失。无实机、原生或性能结论；独立完整plugin编译见专题证据。

## 执行与清理交接

在拥有候选与此fixture的工作树运行一次，输出必须是不存在的TEMP直接子目录：

```powershell
pwsh -NoProfile -File tests/test_reflection_pause_retirement_temp.ps1 -Out "$env:TEMP/etgm-reflection-pause-1048-r1"
```

runner在finally核绝对输出路径、祖先重解析点、owner与生成文件活跃消费者，只按本次明确生成路径删除源码副本、exe和DLL副本；保stdout/stderr、spans.json、result.json。清理拒绝会记BLOCKED并非零退出。日志和result不改写旧运行，重新执行必须另用新目录。实现、独立审查、命令执行分立。

首次 `TEMP/etgm-reflection-pause1048-current-20261115-r1` 编译1，旧 `ReflectionNativeTestEntry` 引用了未提取的两个测试入口；test/baseline未运行，不算负控。环境循环的 `$name` 覆写了PowerShell不区分大小写的参数 `$Name`，原编译日志名为 `ETGM_REPLICA_VISUAL_ONLY.stdout.log`。`d60ea41e` 排除旧入口并改循环变量为 `environmentName`，未补无声stub。另用r2目录执行得到前述结果，双侧89警告为CS0169×15、CS0414×1、CS0649×73。r1/r2生成源码、exe及库副本已清，原日志、spans和result保留；不重复已结束验证。
