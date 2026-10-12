# #17 反射异常对象的隔离生命周期

日期：2026-10-12。关联 [#17](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17)、
[#6](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/6)、
[#4](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/4)。
本轮范围预先记录于 [#17 评论 186](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17#issuecomment-186)。
结构化身份、原始失败文本和清理数据见[同名 JSON](issue17-reflection-quarantine-20261012.json)。

## 结论与边界

修复同一插件实例内，失败或尚未结算的反射对象在世界摘表、清场后丢失隔离的问题。
独立弱引用记录同时约束 `Projectile.Update`、再次 `ReflectBullet` 和世界重新登记；
角色、会话、epoch、楼层、绑定、branch、incarnation 或 sessionStarted 改变不解除旧隔离。
正常已结算对象的移除不变成强制停弹，也不永久禁止池化。

池化成功边界由真实 `OnSpawned` 钩子确认：原方法实际运行，且没有观察到原方法、
postfix 或后续 finalizer 的失败，才移除同一隔离记录。`OnDespawned`、跳过原方法、
异常被其他补丁吞掉，都不算成功出生。旧反射完成回调仍须匹配原世界对象身份，
不能停掉新的池化出生。弱引用不把已经清场、失去其他引用的对象保活。

最终 CLR/Harmony 回归 **157 项、0 失败**；其中原有 129 项控制保留，新增 28 项。
完整 297 源码只构建通过。以上不是 Unity、原生 `ReflectBullet`、真实池化或网络验收。
本轮没有客户端业务消费者，也没有解决唯一授权、同步父调用者或完整效果同步；
旧客户端 16 / 10 反例未重跑、未修复。#17、#6、#4 与整体 Goal 均保持开放。

## 基线与并行工作

- 开始时产品基线：`03ef725c06eed0d9c94696e5e5e58ae23b384b4f`。
- 构建时 HEAD：`301476f497b221cc9d9ea657aa049e630b22e0a8`。
- 收尾时另有合法文档提交：`cda46a31287b72a66daa7f247a76728d07bd413d`、
  `573fef94501de3b142091463d782d2db57a8fcb2`。
  三个并行提交仅维护 #19 诊断日志需求及导航，不改变本轮产品输入；没有覆盖或回退。
  首次同步前检查发现 HEAD 更新，在暂存和提交前停止；复核文档范围以及全部
  22 个测试输入、380 个构建输入未变后继续，不把这次保护性停止计作测试失败。
- 当前产品：297 个 C# 文件、7,608,786 字节、135,625 行；版本 0.9.6 / 协议 131 不变。
- 正式 DLL：`28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4`。
- 本轮未部署候选：`F2A2683E5E64399EF1C3FBB837FC81A0F83A4D07738F053073D3F209FCDBBD02`。
  构建前候选为 `64889FC25CF855ABFEAA7A929B2446D80FFF614E31B43C9D13D55BEFE7F9EF37`。

## 实现与失败纠正

`EtgMultiplayerProjectileReflectionNative.cs` 在世界记录退休前保存未结算对象的隔离。
查询隔离时再次关闭弹丸和刚体并清速度；记录只弱引用对象。编码参数前先保留原
`Projectile.enabled`，覆盖编码失败、尚未来得及进入停模回调的路径。
`EtgMultiplayerProjectiles.cs` 的登记入口拒绝仍隔离的对象，避免发布第二个世界 id。

第一版在宽松夹具下得到 152 / 0，但随后只读核对游戏输入发现：
`decompiled/Projectile.cs:2841` 的 `OnSpawned` 只有在弹丸启用时才初始化刚体，
而 `decompiled/Projectile.cs:2922` 的清理不会替本修复恢复弹丸启用状态。
旧夹具无条件启用，遗漏了这个门槛。改为显式门槛模型后，第一版出现 154 / 3：

```text
FAIL reuse-inside-native-does-not-quarantine-new-birth: Old completion disabled the pooled birth.
FAIL caller-pool-rebirth-is-not-quarantined: A retired caller committed or disabled the pooled birth.
FAIL quarantine-successful-spawn-allows-new-birth: Successful native spawn retained the previous birth's quarantine.
```

最终 prefix 只恢复隔离前的弹丸启用条件，让原 `OnSpawned` 完成初始化，不自行重放
`Start` 或打开刚体；异常、veto 路径重新停模。原本禁用的弹丸不被无条件启用。
两阶段 finalizer 保留已观察到的异常，再判断是否解除隔离。门槛模型仅模拟条件和
可注入失败，不复制游戏池化算法；第一版通过记录及后续失败均保留，不改写成一次成功。
任意第三方极端补丁优先级、插件实例替换和真实 Unity 生命周期仍没有本轮运行证据。

## 执行记录

下表目录均在 `local/`；每次调用都事先指定独立输出目录，使用 PowerShell 7。

| 目录 | 检查 / 失败 | 编译 / 测试退出 | 原始状态 |
| --- | --- | --- | --- |
| `issue17-quarantine-before-20261012-1624` | 152 / 21 | 0 / 1 | `FAIL_ACTUAL_PRODUCT_PATH` |
| `issue17-quarantine-after-20261012-1629` | 152 / 0 | 0 / 0 | `PASS_OFFLINE_NATIVE_HOOKS_NOT_UNITY`，旧宽松池化模型 |
| `issue17-quarantine-pool-before-20261012-1641` | 154 / 3 | 0 / 1 | `FAIL_ACTUAL_PRODUCT_PATH`，门槛纠正后 |
| `issue17-quarantine-final-20261012-1650` | 157 / 0 | 0 / 0 | `PASS_OFFLINE_NATIVE_HOOKS_NOT_UNITY` |
| `issue17-quarantine-retirement-review-20261012-1652` | 163 / 4 | 0 / 1 | `FAIL_PROPOSED_RETIREMENT_SEQUENCE` |

入口为 `tests/test_projectile_reflection_native.ps1 -Out <目录>`；
失败基线添加 `-ExpectFailure`，退休审查添加 `-ReviewRetirement -ExpectFailure`。
封装退出 0 只表示预期失败被复现，不能把测试退出 1 写成产品通过。
退休模式精确保留四个既有失败：正常摘表不停止实体、关闭 endpoint 后失去旧更新闸门、
存活敌弹可重新登记、两个客户端替身在 grant 前都能进入反射体。它们针对未接受的
退休提案，不是要求普通移除无条件停弹；本轮未改变该提案结论。

夹具直接编译 8 个完整产品文件和 Roslyn 提取的 17 个真实世界成员，共绑定 22 项
输入的执行前后 SHA256。实际运行 Harmony 安装器、事务/编码、组件标量访问、
原生桥和世界生命周期成员；Unity、反射/父调用者方法体、资源扫描和传输为显式替身。
没有编译变异测试、Steam、UDP、游戏启动、部署或原生反射执行。

`local/issue17-quarantine-build-20261012-1655` 记录全量 `build_and_run.ps1 -BuildOnly`：
297 源码、63 PNG、17 引用，380 项输入前后哈希及实际响应文件输入集合一致，
退出 0，状态 `PASS_BUILD_ONLY_NOT_DEPLOYED_NOT_NATIVE`。正式 DLL 前后不变。
本轮不调用 Deploy/default 分支，不复用 V47 的已结束授权。

## 每轮清理

每轮结束后立即核对绝对目录在工作区内、各级祖先及子项无重解析点、无活动进程依赖。
首轮原生 `Remove-Item -LiteralPath` 被 `rejected: blocked by policy` 拒绝，未发生删除；
后续同类残留只读核验并继续记录 BLOCKED，没有换命令、换 shell 或重试绕过。

| 目录后缀 | 清理前字节 | 清理后字节 | 必要记录字节 | 可再生受阻字节 |
| --- | ---: | ---: | ---: | ---: |
| `before-20261012-1624` | 182519 | 182519 | 27074 | 155445 |
| `after-20261012-1629` | 180781 | 180781 | 23229 | 157552 |
| `pool-before-20261012-1641` | 182977 | 182977 | 23889 | 159088 |
| `final-20261012-1650` | 184663 | 184663 | 23527 | 161136 |
| `retirement-review-20261012-1652` | 186017 | 186017 | 24881 | 161136 |
| 合计 | 916957 | 916957 | 122600 | 794357 |

必要记录为每轮 `inputs.json`、`spans.json`、`result.json`、`test.log`，用于输入身份、
失败演变和当前回归的最小证据。5 个 EXE 与 5 个提取源码共 794,357 字节可再生，
保留仅因策略阻止，不是永久保留理由；删除数为 0。成功编译无输出，未生成 compile.log。
旧 BLOCKED 范围未重试，本轮没有整套输入副本或压缩历史。

构建目录仅有三份必要记录，101,062 -> 101,062 字节，无可删除副本。
加当前共享候选 3,810,816 字节及响应 44,314 字节，共 3,956,192 字节；
共享 build 只计一次，不累计被替换的旧候选。本报告不计入上述测试输出测量。
