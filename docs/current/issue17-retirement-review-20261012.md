# #17 客户端反射退休提案复核

## 结论与范围

关联 [#17](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17)、
[#6](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/6)、
[#4](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/4)。
产品基线为 `cb8574ad138de70da9a88e5d054fd484d14c4312`；本轮只修改测试和文档，
没有产品修复、构建、部署、Unity 或 Steam 执行。

只读工作者建议本地真实玩家先执行原生反射，再让主机摘除旧世界 ID，
确认后转入玩家弹丸通道。报告已核对 Task/Dispatch 并确认收件；这只表示审查交付完成，
不表示方案通过。用户接管的工作者终端保持原样，没有关闭、重启或释放。

本轮结论为 **不能把上述操作直接当成完整权威交接**。既有主机回归 86 项 / 0 失败；
独立提案模式 92 项 / 4 失败，新增 2 个控制通过、4 个要求反例失败。
没有接受“先执行，授权以后再说”的范围缩减，也没有关闭任何 Issue。

## 源码核验

| 核验点 | 当前事实与边界 |
| --- | --- |
| `src/EtgMultiplayerProjectiles.cs:633` | `RemoveHostProjectile` 退休记录、删除双向表并广播 remove；不停止或销毁原生对象。它是现有清理原语，不应为迁就提案而无条件改成停弹。 |
| `src/EtgMultiplayerProjectiles.cs:497`、`src/EtgMultiplayerProjectileReflectionNative.cs:404` | 退休后反射登记也被移除，更新闸门找不到登记时重新放行；旧 endpoint 关闭不等于原生实体已停止。 |
| `src/EtgMultiplayerProjectiles.cs:530`、`src/EtgMultiplayerProjectiles.cs:594` | 活着的敌人拥有者弹丸在摘表后仍可能符合捕获条件；登记本身没有用于移交的原生对象 tombstone。离线反例直接调用登记，未执行资源发现或真实扫描。 |
| `src/EtgMultiplayerProjectileReflectionNative.cs:255` | 当前客户端不进入主机事务分支，原反射体可直接运行。两个夹具客户端在无 grant 时分别运行一次，不能证明唯一授权。 |
| `src/EtgMultiplayerPlayerShotProduction.cs:181`、`src/EtgMultiplayerPlayerShots.cs:141` | 世界表和玩家生产者排他；其他端的玩家弹丸是无伤害视觉，不是可执行 Agunim 回弹的原生弹丸。不能直接把 `0x77` 作为全语义接管证明。 |
| `src/EtgMultiplayerProjectiles.cs:1110` | 副本禁用大部分行为组件，但禁用组件不等于解绑已有委托，也不等于完整恢复原生行为。 |

另只读核验本地游戏反编译输入，不提交反编译源码或游戏程序集：

- `decompiled/PassiveReflectItem.cs:41`、`decompiled/PassiveReflectItem.cs:66`：
  原反射返回后还有库存、音频、位置、物理和同步反射数量语义。
  异步仅重放内部 `ReflectBullet` 不能保存整个父调用者结果。
- `decompiled/AgunimReflectProjectile.cs:21`、`decompiled/AgunimReflectProjectile.cs:58`、
  `decompiled/AgunimReflectProjectile.cs:76`：私有玩家反弹次数驱动加速、动画、摩擦、
  VFX/音频及 Boss 再反射分支；已有 190 字节公共观测没有完整组件状态。
- `decompiled/SpeculativeRigidbody.cs:969` 确有对称移除碰撞忽略层的 API，
  但恢复碰撞掩码本身不解决授权、组件图或 Agunim 往返。

这些是源码审查结论，不是原生运行观察。不能据此宣称任何完整替代架构已实现。

## 可执行证据

新夹具 `tests/ProjectileReflectionRetirementReviewTests.cs` 经
`tests/test_projectile_reflection_native.ps1 -ReviewRetirement` 显式启用，
默认既有 86 项回归保持不变。编译仍使用 6 份完整产品源码和 17 个逐字提取世界成员，
实际运行 CLR Harmony 安装器、原生桥、调用者 scope 及生命周期成员。
Unity 对象、反射 body、资源发现和外部传输为显式替身，没有复制游戏反射算法。

```powershell
.\tests\test_projectile_reflection_native.ps1 -Out 'local\issue17-retirement-regression-20261012-1510'
.\tests\test_projectile_reflection_native.ps1 -Out 'local\issue17-retirement-proposal-20261012-1511' -ReviewRetirement -ExpectFailure
```

| 轮次 | 检查 / 失败 | 编译 / 测试退出码 | 保留状态 |
| --- | --- | --- | --- |
| 既有回归 | 86 / 0 | 0 / 0 | `PASS_OFFLINE_NATIVE_HOOKS_NOT_UNITY` |
| 提案反例，含既有回归 | 92 / 4 | 0 / 1 | `FAIL_PROPOSED_RETIREMENT_SEQUENCE` |

第二条封装命令退出 0 只表示精确复现下列四个失败，不能改记为产品通过。
`-ReviewRetirement -ExpectFailure` 核对失败名称集合及数量，不接受无关失败。

```text
FAIL review-require-registered-host-stopped: Network removal left the old native object active: updates=1, projectileEnabled=True, bodyEnabled=True.
FAIL review-require-retired-endpoint-gate-stays-closed: Closed endpoint was forgotten by the native Update gate: allowed=True, updates=1.
FAIL review-require-retired-object-cannot-register-again: The same live enemy-owned object acquired another world id: old=1, new=2, births=2.
FAIL review-require-client-execution-waits-for-grant: Both client replicas entered the fixture reflection body before any grant: first=1, second=1.
```

再登记反例只建模资源扫描的登记结果，不执行 `CaptureEnemyProjectile` 或 Unity 池化。
两个客户端是同一 CLR 内依次运行的独立插件/对象替身，不是真实进程、网络争抢或延迟。
这些反例检验提案对当前 API 的使用条件，不把正常销毁/池化清理契约改成永久禁止登记。
未增加编译变异，未重跑旧客户端 16 项 / 10 失败的世界样本反例。

## 身份与清理

两轮直接读取相同原输入，前后校验 SHA256；输入清单 18 项，
共同 SHA256 为 `30A65667A0152897AD94F05DEB8A3F821298EB8832AD008ED4B65C3F70CBAF4C`。
完整结果、输入/提取成员身份及本轮测试/审查输入哈希见
[结构化回执](issue17-retirement-review-20261012.json)。

正式 DLL 仍为 3,739,648 字节 /
`28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4`；
共享未部署候选仍为 3,806,208 字节 /
`29DF2545C455293854818004136B2FDFACFD5D642C62F8D34EA2FEB064F9CB37`。
没有新原生接受检查点，不将候选当成 V47 已接受版本。

每轮退出后立即核对绝对路径、工作区边界、祖先/子项重解析点、活跃进程及实际依赖，
用 PowerShell `Remove-Item -LiteralPath` 删除对应 EXE 和提取源码：

| 输出目录，均位于仓库 `local` | 清理前字节 | 清理后字节 | 删除字节 |
| --- | ---: | ---: | ---: |
| `issue17-retirement-regression-20261012-1510` | 148419 | 18574 | 129845 |
| `issue17-retirement-proposal-20261012-1511` | 149717 | 19872 | 129845 |
| 合计 | 298136 | 38446 | 259690 |

共删除 4 个文件；每轮保留 `inputs.json`、`spans.json`、`result.json`、
`test.log`，用于当前未解决反例与对应通过控制的最小证据，没有整套输入副本。
编译成功时未产生 `compile.log`；首次清理对该不存在文件的查询发出非终止警告，
没有将其计算为已删除文件。容量不含本报告，也不重复累计共享 build。
未重试或改写任何旧轮次的 BLOCKED 清理记录；没有触碰正式插件、游戏资源、存档、
配置、`.codegraph` 或用户接管的终端。

## 后续验收

继续 #17 的真实客户端接入，但必须同时给出旧拥有者已停止、唯一授权和原生父调用者
同步语义的方案；任何执行前副作用、拒绝/超时、争抢和池化再登记均需有明确结果。
保持逻辑身份与世界/玩家通道排他，并覆盖必要组件状态、Agunim 正反/连续反射、
Owner/Shooter、伤害/统计、VFX/音频及恢复。不能只停用旧样本、退休网络 ID、
收到存储 ACK 或将结果改走玩家视觉通道就宣布闭环。
原生验证仍需新的有效授权；本轮没有获得或复用部署授权。
