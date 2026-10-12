# #17 反射直接调用者的同栈结果边界

日期：2026-10-12。关联 [#17](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17)、
#6、#4。起点为 `2dff21bdb7d5ef84afa74db9ed24de229497fd59`。
状态：主机同栈结果边界已修复并通过离线验证，客户端权威和原生终验仍开放。
完整身份及逐轮容量见 [轻量回执](issue17-reflection-callers-20261012.json)。

## 原因与修改

原主机桥在 `PassiveReflectItem.ReflectBullet` 的 finalizer 中立即提交结果。
直接调用者随后仍可能移动弹丸、执行枪械后处理、修改反射标记或执行其他效果，
因此当时的成功结果不是该次直接调用结束后的状态。

新增 `EtgMultiplayerProjectileReflectionCallers.cs`，对七类中的八个精确方法安装
同栈 scope：`PassiveReflectItem.OnPreCollision`、`ReflectBulletsInRange`、
`ActiveShieldItem.PreventBulletCollisions`、`ReflectShieldPlayerItem.OnPreCollision`、
`KnifeShieldEffect.OnPreCollision`、`AgunimReflectProjectile.OnPreRigidbodyCollision`、
`Gun.HandleHeroSwordSlash`、`SilencerInstance.DestroyBulletsInRange`。
嵌套已知调用者合并到最外层已知 scope，结束后才采样和提交；不重放原生方法、
其他 Harmony 补丁或父调用者，也不替换参数、返回值和原生异常。

同一 scope 内顺序反射同一弹丸继续使用尚未交出的执行许可，原生 body 内的递归
仍拒绝。多次反射不再导出一个不完整的单次调用参数。作用域失效、原生跳过、
异常或池化换代不冒充成功，沿用原有对象身份核验及失败隔离。

另增加两阶段 caller finalizer：`Priority.First` 记录失败，避免其他 finalizer
吞掉异常后转成成功；`Priority.Last` 才收尾，纳入已验证的普通 finalizer 状态修改。
这不证明任意第三方补丁的所有极端优先级排列。

## 实际验证

| 运行 | 检查 / 失败 | 结论 |
| --- | --- | --- |
| `caller-before-01` | 84 / 34 | 原产品的调用者边界失败，原有 47 项通过 |
| `caller-after-01` | 84 / 0 | 首次 scope 修复通过 |
| `caller-finalizers-before-01` | 86 / 1 | 补例复现其他 finalizer 修改发生在结果提交之后 |
| `caller-after-02` | 86 / 0 | 两阶段 finalizer 修复后通过 |
| `caller-mutations-01` | 86 / 15 | 驱动指定用例名错误，汇总保持 `INCOMPLETE_OR_SURVIVING_MUTANT`，不计最终变异通过 |
| `caller-mutations-02` | 每项 86 | 五个编译成功的变异分别触发 15、2、1、1、1 个失败，指定行为均失败 |
| `caller-build-01` | 295 源码 / 63 PNG / 17 引用 | `BuildOnly` 成功，没有部署 |

五个最终变异分别取消调用者延迟、取消外层合并、取消早期失败观察、
提前 finalizer 提交、拒绝同 scope 顺序调用。第一批错误驱动及全部失败回执不改写。

最终测试编译六个完整产品文件、17 个原文世界生命周期成员和两个显式夹具，
实际执行 CLR Harmony 安装、scope、交接核心、观测编码及生命周期成员。
原生反射 body、调用者 body、Unity、实体表、资源发现和外部传输均为显式夹具；
不是 Unity 运行、真实反射、网络投递或全部父调用者效果的验收。
输入、编译器、库和提取成员有前后 SHA256 与原文 span 绑定。
只读 Cecil 核对本机游戏程序集中的八个方法签名，不等于 Unity 钩子安装成功；
没有复制或提交反编译代码、游戏程序集。

当前共享候选 DLL：
`57FFF7CC74AA964C8476191ADD1853A5768C0F064096196CF5A3A546F3AAADE5`。
正式插件前后均为：
`28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4`。
共享 `build` 会被后续合法构建更新，不将其当永久冻结副本。
OMP 只读审查已接受结算、释放并确认；排序风险由主线程补反例验证后修复，
没有把未经证实的其他推测写成产品缺陷或原生证据。

## 清理

每轮结束后核验绝对工作区边界、祖先/子项重解析点及相关活跃进程。
十个测试范围均为零重解析点、零相关活跃进程。
既有 `blocked by policy` 仍阻止同类删除，未重试或更换手段绕过，
状态均为 `BLOCKED_BY_EXECUTION_POLICY`，实际删除零文件。

| 范围 | 清理前 / 后字节 |
| --- | --- |
| `caller-before-01` | 143,770 / 143,770 |
| `caller-after-01` | 141,351 / 141,351 |
| `caller-finalizers-before-01` | 143,762 / 143,762 |
| `caller-after-02` | 144,019 / 144,019 |
| `caller-mutations-01/skip-caller-deferral` | 148,182 / 148,182 |
| `caller-mutations-02/skip-caller-deferral` | 148,199 / 148,199 |
| `caller-mutations-02/skip-outer-caller` | 131,319 / 131,319 |
| `caller-mutations-02/skip-early-failure-observation` | 131,139 / 131,139 |
| `caller-mutations-02/commit-before-other-finalizers` | 131,184 / 131,184 |
| `caller-mutations-02/reject-sequential-native-call` | 145,897 / 145,897 |
| 测试合计 | 1,408,822 / 1,408,822 |

必要输入身份、span、结果、短日志与变异驱动继续保留；生成成员、变异模块和可执行文件
为可再生受阻残留，不因失败或历史引用而永久保留。量测不含随后增加的清理回执、
根目录变异驱动及汇总。构建直接使用原输入，没有整套源码或程序集副本；
四份必要构建记录、共享候选和响应文件共 4,063,667 字节，有当前用途，
记为 `NO_DISPOSABLE_COPIES_CREATED`，不与旧共享 `build` 容量重复累加。

## 仍未完成

客户端认证通道尚未接入原生请求、必要状态恢复、唯一授权、异步父调用者续接和
最终结果。未知外层调用者不在本次 scope 保证内，公共字段观测仍不是完整组件图。
旧客户端 16 / 10 失败本轮未重跑或修复；全库 opcode 审核的多变量常量解析失败
仍保留，没有用本轮通过代替。真实反射伤害/碰撞/归属、Agunim 连续反射、
VFX/音频、池化、恢复、四端故障和性能仍需验收。
未部署、未运行游戏、未接受 V48，不关闭 #17、八组或完整 Goal。
