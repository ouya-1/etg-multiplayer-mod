# #1336 主机反射 Grant 出队背压

隔离分支 `fix/melee-reflection-queue-r2-20261120`，起点 `f6a8824d`；真实负控固定 `94188764b72726a9d4df7cff355286a4b2a16c35`。主仓未修改，未游戏、部署、API写入或推送。

## 产品边界

`HostProjectileReflection` 保存已由真实仲裁产生的 `pendingGrant`、原调用参数和原 delivery channel。仲裁成功即记录 `inProgress`，发送背压不再丢掉授权；Tick 在原 channel 恢复容量后入队同一 Grant。重复 Request 只尝试发送该缓存，不重复 Release/提升租约。成功入队即释放这些待发引用，后续丢包由现有可靠层重试，不另造定时重发协议。

待发项只在当前主机世界对象、AwaitingApplication、同一 channel 和原请求者持有租约时发送；退休/清场清除引用，换层/换 channel 不发送旧项。客户端授权、tail、恢复、pending 及 Owner/Agunim 架构未修改。

## 专用离线夹具

- 完整产品 `ProjectileReflectionTransport` 的 Tick/收包/业务分派，以及完整 codec、可靠16项 outbox、storage ACK、交接核心与 endpoint。
- Roslyn 原样抽取完整主机 Request、Suspend、capture、Grant、Applied、state复现、Result、retire/clear 等成员；Baseline 原样读取真实94188764，不移植新实现。
- 填满16个合法 LeaseReply；第17项确认无法入队。合法客户端 Request 通过实际 wrapper receive→实际主机业务仲裁；首次以及重复 Request 均可在队列仍满时处理。真实 ACK 排空容量后调用实际 transport Tick 恢复。
- 回归9项：Tick恢复、队满重复、恢复后重复不提升、入队后的可靠重试、正常Applied/Result与Applied重试、退休、换层、清场、换channel。
- 检查同Request/lease、原retarget/minimum/scale/damage/spread、只停模一次、只执行一次、只采纳一次、主机实际damage/启用状态与Result。没有新增hash断言、逐字节身份核对或身份回执；构造协议消息仍调用现有业务hash消费者。

Unity对象/运动标量、连接握手与准入输入、世界登记和物理SendResult为显式模型。客户端执行是实际endpoint的一次委托，读取released状态后构造合法post-state，并非原生ReflectBullet。ReadHostProjectile、Snapshot/LeaseQuery周期维护是明确排除的sink，不作验收；不运行Harmony游戏钩子、Steam、完整插件或原生Agunim。未使用WINDOW。

## 独立执行

在本隔离worktree，以PowerShell7禁profile执行；每次fresh TEMP直属目录，勿重用已有输出：

```powershell
$out = Join-Path $env:TEMP ('etgm-grant1336-current-' + [guid]::NewGuid().ToString('N'))
& ./tests/test_projectile_reflection_grant_queue_temp.ps1 -Control Current -Out $out
$out = Join-Path $env:TEMP ('etgm-grant1336-baseline-' + [guid]::NewGuid().ToString('N'))
& ./tests/test_projectile_reflection_grant_queue_temp.ps1 -Control Baseline -Out $out
```

Current预期9/0/0、testExit0；Baseline预期9/4/0、testExit1，四条精确失败由runner核对：容量恢复缺Grant、队满重复被误判stale、恢复重复缺Grant、可靠重试之前未发送Grant。编译失败/异常/超时不算负控通过。Baseline包装正常退出不改变其产品失败。

作者只作调试：第一批Current9/0、Baseline9/4；收紧重复请求必须仍16项满和原调用参数后，第二批Current9/0、Baseline9/4，均0异常。正式独立执行由另一executor完成，这些作者调试不当独立验收。

输出仅保留compile/test短日志、result、原文成员跨度和生成物来源。runner逐文件核TEMP直属边界、祖先/重解析点、所有权及活跃消费者后清理本次登记的生成源码/EXE/依赖DLL；不递归删除、不操作local。作者第二批已独立回查生成源码/EXE/DLL零残留，历史输出只留同类最小结果，不重跑已结束窗口。
