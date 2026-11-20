# #1335 迟到Grant与弹丸退租

## 起点与写集

指定worktree `C:/Users/admin/AppData/Local/Temp/etgm-melee-reflection-grant-r2-20261120`，分支 `fix/melee-reflection-grant-r2-20261120`，启动HEAD `f6a8824d27ef72df21a10c8fd61677a7cdd1b346`、工作树干净。PowerShell7.6.5禁profile；父AGENTS不存在，仓库规则已读。CodeGraph从主仓只读查询Restore/GrantedExecution，再核指定worktree实际源。#1335正文GET读取，票面0/2、comments=0；没有API写、push、游戏或其它fixture改动。

产品写集只有 `EtgMultiplayerProjectileReflectionNative.cs` 的Restore入口及新增client退休helper，`EtgMultiplayerProjectilePooling.cs`的实际退租/复用/完整clear入口。Host方法、RunGrantedReflectionTail、Projectiles.cs及现有fixture均未修改。独立测试与runner是新 `tests/*ReflectionGrantLifetime*`。

## 根因与修复

旧Request保留projectile及父调用，0x31的DestroyRemoteProjectile归还同对象后，新ID可以借回该对象。旧Grant在Restore写Owner/Shooter/运动/伤害之前不核当前world绑定，随后ClientReflectionGrantedExecution又能消费旧permit；Capture的晚检查阻止不了已发生的污染。

新增外部边界只在 `RestoreGrantedClientReflection` 的第一次写入前核 `remoteProjectileIds[projectile] == pending.id`、`remoteProjectiles[id].id == id`及记录回指同对象。没有在ClientReflectionGrantedExecution重复world检查，没有新代际字典或防回退路径。后置Capture原有校验保留，未回头删除既有防护。

`RetireClientReflectionExecution`在真实退租同步Close endpoint，解除projectile/request/deferred/ownerActor执行引用；未开始且没有待确认报告的记录删除。已经执行中的记录暂留，让现役Apply完成Indeterminate及可靠报告；已有Applied保留原消息和重试时刻，不因对象退租丢失报告。调用点：

- `RestoreReusedComponentState`：现役0x31 DestroyRemoteProjectile、对象自身销毁及prepared放弃均在归还/销毁前调用。
- `ForgetReusedProjectileIdentity`：**仅当前映射的旧ID与newId不同**才退旧执行引用；同ID重绑定不删除pending或重置序号。
- `ForgetPooledProjectileState`：现役创建失败的真实销毁路径，不经过正常归还。
- `ClearPooledProjectileState`：复用现役完整ClearProjectileState调用，在反射transport及world scope退休时Close并清掉pending；不是单个父调用中断的钩子。

因此本轮无需主控在Projectiles.cs新增调用。单个scope中断/同ID继续没有接入清序号逻辑。`CreateReportTracker`仍是原有MemberwiseClone，**没有改成new或修改nextRequest**；普通报告tracker仍保留projectile，用现役Forward的previous.reportTracker分支继承同lease的nextRequest。只有真实对象退租才把该引用断开；新ID的新stream从1开始。

## 真源与替身边界

Current读取本worktree；Baseline对全部产品输入执行固定 `git show 94188764:<path>`，同一12项测试与模型，不把candidate helper塞进baseline。

- 完整生产Callers、协议/可靠流、reflection handoff/endpoint、observation/state/Agunim、messages/delivery等作为产品输入。
- Native按成员原文抽取真实Forward、Grant、Restore、Execute、ClientReflectionGrantedExecution、Apply、Capture、report retry/result及必要依赖。候选新增退休helper仅候选存在。
- **只读抽取实际Projectiles.DestroyRemoteProjectile**，由场景直接驱动0x31退休的现役消费方法；并抽实际Pooling Restore/ForgetReuse/ForgetState/Clear/TryReturn。没有重写一个简化的映射删除当生产退休证据。
- QueueProjectileReflectionMessage为实际生产成员。亲自接收Grant并执行真实授权判定/Harmony调用；handoff提供合法Request、Release、Grant。
- 只读复用现有测试的Unity标量和反射/父方法模型，runner仅抽取非产品namespace中的模型声明，SpawnManager加入显式Despawn模型。模型归还只停用对象，模型重新借用显式激活，**不代表Unity对象池或真实ReflectBullet算法**。prepared、其它birth分支触及即抛错，不当通过。
- 外部world注册、网络peer准入及本测试的完整scope选择是模型输入。未运行游戏、物理、Steam、完整武器或原生回调终点；0x31网络解包不在本测试运行范围，真实退休消费方法在范围内。

## 调试与独立执行

当前12项0失败0错误，94188764精确9项行为失败0错误：Restore旧绑定、0x31归还复用、活旧映射复用、新ID请求、退休报告对象引用、已Executing token、执行中退休报告对象引用、完整scope清理和失败创建引用。三个通过对照是普通Grant/重复Grant、同IDpending保留、同ID第二次请求DeliverySequence=2并正常执行。测试还核新ID首次seq1、重复Request/Grant、报告退租后重试和Result确认、执行中退休Indeterminate报告可靠重试。

作者调试结果：`etgm-grant1335-author-current-r6` / `etgm-grant1335-author-baseline-r6`位于TEMP。早期r1卸载顺序、r2模型double参数编译及r3归还再借缺激活失败保留，r4/r5是较小用例版本，不改写旧结果。最终全产品 `etgm-grant1335-author-product-r2`：548源、63PNG、18引用，0错误/100警告；仅编译资格，不代独立静核或实机。

全部输出在独占TEMP直接子目录，入口核绝对路径、祖先/重解析点、所有权与活跃消费者后删除生成源码/EXE/DLL；只保日志、spans、result。未碰local/、正式插件、资源、存档或.codegraph。

独立最终执行待主控另派，不以作者调试结果代验。在本worktree用PS7禁profile：

```powershell
& ./tests/test_ReflectionGrantLifetime_temp.ps1 -Out 'C:/Users/admin/AppData/Local/Temp/etgm-grant1335-executor-current-r1'
& ./tests/test_ReflectionGrantLifetime_temp.ps1 -Out 'C:/Users/admin/AppData/Local/Temp/etgm-grant1335-executor-baseline-r1' -Control Baseline
```

指定输出必须未存在；`-CompileOnly`只编译。编译失败、运行异常、用例不完整或失败集合不符不算负控通过。未使用WINDOW，N/T不适用；未部署发行；票面、PR及独立最终执行由主控续接。
