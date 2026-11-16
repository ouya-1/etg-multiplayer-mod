# 601 Big Shotgun 权威夹具

固定真基线 `fe17b23f06483fbe8d03895859605f02a1a62d48`；产品候选核验到 `41f68ddcd74458dda035314fd45e2fc6c90a5fa0`。独立 detached worktree `C:/Users/admin/AppData/Local/Temp/etgm-601-fixture-20261116`，PowerShell7、禁 profile，pwd/Git root/HEAD/status 已核验。写范围仅本文件、`BigShotgunAuthorityFixture.cs`、`test_big_shotgun_authority_temp.ps1`。未修改1142树、产品或共享测试；无 API、无游戏执行、无部署、未用 WINDOW。

状态：作者自查完成，不是独立验收。`Current` 编译成功，44/44 用例通过；`Baseline` 在 `fe17b23f` 编译成功，精确产生 31 个预期产品缺口失败、13 个原生/离线对照通过、0 error。最近输出：Current `C:/Users/admin/AppData/Local/Temp/etgm-1144-fixture-current-r11-20261116-151902`，Baseline `C:/Users/admin/AppData/Local/Temp/etgm-1144-fixture-baseline-r10-20261116-152001`。

`NativeBaseline` 用 Roslyn 逐字抽完整 `BigShotgunController` 类、真实 `RoomHandler.ApplyActionToNearbyEnemies`、`Gun.GainAmmo(int)/AdjustedMaxAmmo/PrimaryHandAttachPoint/UnprepGunForThrow`、`AIActor.EraseFromExistence`。Cecil 只读实际 Assembly-CSharp 核对 Mono iterator `$this`、`CreateEmptySprite`、0.5 秒、`GainAmmo(int)`，不执行游戏程序集。CodeGraph 已先定位原生成员。

产品接线抽实际 `InstallBigShotgunHooks`、`BigShotgunTargetsTranspiler`、`BigShotgunProcessEnemyPrefix`、`BigShotgunCreateCopyPrefix`、kind18 `RequestBigShotgun/ValidBigShotgunRequest/ApplyBigShotgunRequest/CompleteBigShotgun/ClearBigShotgun`、`EraseNativeBigShotgunEnemy/EraseBigShotgunEnemy`，以及 Environment 的真实 Dispatch/Register/节流/重试、HandleEnvironmentRequest、HostQueue、drain、ACK、清理、`ScopedNativeIterator<Transform>`。请求和 ACK 走实际世界/Mod dispatch 语句，不直接调用 Apply 冒充完整链。

Combat 归属覆盖为真实 `BeforeEnemyDamage` 与由实际 `observation/applied/attribution/stats` 语句组成的 `NetworkDamagePostfix`（解决 fixture health sink 名称差异），不宣称完整统计、死亡归属或所有 Combat 分支。Environment 其它属性的同整数 id 清理、kind18 排除与 host/client 竞争均由真实入口驱动。

默认原生目录为 `C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled`。源码只生成到新独占 TEMP 直接子目录，不入仓库。每个生成物记录来源与新建时实际 owner，结束复核路径/祖先/重解析点/owner/活跃消费者再删除源码、EXE及依赖副本，保留日志、spans、来源登记和结果。未用用户 SID 作为 owner 初始假设。

模型边界：Unity bool/null、组件/层级、帧末 Destroy、Dungeon 持有的协程调度、Vector Lerp/Z旋转、sprite/material texture sink、health damage sink。运动公式、时长、选敌、匹配名单、擦除次序、取原枪和补弹条件均来自真实源码。Transform 模型只覆盖本协程需要的 world position 与父子平移，未模拟 Unity TRS/渲染；材质调用只记录，不证明像素。Prepared thrown-gun 分支遇到则抛错；普通 UnprepGunForThrow 声音 sink 不执行 Wwise。统计不代产品验收。

Destroy 在夹具中延迟到显式 frame flush，用于验证同帧 client/host 竞争不会在真实销毁前重复启动协程；这不代表原生 Unity 帧末时序已运行。

原生基线用例：完整 LateUpdate→query→ProcessEnemy→StartCoroutine→erase；0.125 帧步长下最后 yield 恢复后才销毁/补弹；CreateEmptySprite 资源、palette、wrapper/child偏移；换枪/停reload/禁用原枪仍跟随原枪 hand 并补原枪；毁原枪后 Dungeon 协程仍结束但不补弹；目标退役后不再读 target；copy 提前消失不取消原生补弹；reload/owner/room 入口；严格 radius8/负半径；真实 GainAmmo 容量与禁用条件。

业务用例：同 enemy 两连接/相同 txn 竞争仅一个成功；queued duplicate 只 Busy、完成后重发同结果；失败/Unknown/5 秒超时清 snapshot 且无补弹、late ACK 不复活；精确 txn/wire ACK；隐藏 snapshot 已取得后 actor 被销毁并从 enemyStates 删除仍能成功回放；ACK 前和 0.5 秒期间原 Gun 切换/销毁；重复 ACK 不二次开协程/补弹；同 reload 新目标仍请求；会话清理、Environment 同整数 id 不抢 kind18、epoch/floor/generation 重查；host 真实 ProcessEnemy 原生擦除归 slot0、client 请求归 requester、其它环境归属不抢；Erase 抛出时 `applyingHitSlot` 经 finally 恢复且不伪造成功 ACK。

材质：成功路径由 `ReleaseBigShotgunMaterial` 包装迭代器在完成/异常时释放；拒绝/超时/会话清理走 `DestroyBigShotgunSnapshot`。夹具在成功、拒绝、超时、会话清理四路径登记 `Renderer.material` 并断言销毁；夹具的 `Renderer.material` 是固定单实例，不能证明原生 Unity 的“每次访问新建实例”语义，故不宣称完整材质实例生命周期。表现层远端对象/End帧/空帧防护只做静态审查，未由本夹具运行。

线协议另由 `test_big_shotgun_wire_temp.ps1` 实际执行 `BigShotgunWire.Build/Valid/ReadValidated`，6/6 通过；输出 `C:/Users/admin/AppData/Local/Temp/etgm-1144-wire-20261116-152309`。未验证：native Unity、实机、四端或 API；没有把静态/Roslyn/Cecil 核验当产品验收。
