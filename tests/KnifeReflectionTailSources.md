# #1334 光刀授权销毁尾部

## 范围与启动

工作树：`C:\Users\admin\AppData\Local\Temp\etgm-melee-reflection-tail-r2-20261120`；
分支 `fix/melee-reflection-tail-r2-20261120`，初始 HEAD `f6a8824d27ef72df21a10c8fd61677a7cdd1b346`，
启动无本地差异。PowerShell 7.6.5 / 禁 profile；已读本仓 AGENTS/current 入口，指定游戏父目录 AGENTS 不存在。
CodeGraph 在主仓查询 RunGrantedReflectionTail、KnifeShieldEffect；实际实现只使用本工作树源码。
fetch 后 origin/main 为 `94188764b72726a9d4df7cff355286a4b2a16c35`，已核当前文档、最新提交、
开放票及里程碑至末页，已只读 #1334 正文和全部评论（0条）。

只改 ProjectileReflectionNative.cs 的 RunGrantedReflectionTail 中 KnifeShieldEffect.OnPreCollision 分支：
在真实反射成功后，对记录的 effect 实例和 `deferred.arguments[0]`（original myRigidbody）
调用一次实际原生 DestroyKnife；不重放碰撞方法、不重查当前刀索引，也不新增授权或去重结构。
原来的“四个尾部已经在同栈运行”错误注释删除，未新增行内注释。其它方法和三个其它分支未修改。

现有 ExecuteGrantedClientReflection 只在 `consumed && bodyCompleted` 后运行尾部，ClaimReplay/
endpoint 已限制同一授权重复执行；这次修法沿用这些现有机制。异常或拒绝的反射不会执行 DestroyKnife。
未改巨大既有 fixture。Issue、PR、完整插件编译及正式独立执行/静核由主控和独立 worker 完成；
本 worker 未 push、票/PR写操作、游戏、部署或发行，未用 WINDOW。

## 源码驱动链与依赖

- 原生 `decompiled/KnifeShieldEffect.cs` 的 OnPreCollision、DestroyKnife 和所需字段原样提取到 TEMP；
  前者真实顺序是 ReflectBullet → DestroyKnife，后者原样清 m_knives 对应位置、播放 deathVFX、Destroy 原刀 GameObject。
- 真正的 InstallProjectileReflectionCallerHooks 安装在该原生入口；反射体安装真实
  ProjectileReflectionPrefix / Finalizer / TailFinalizer。授权前真实 BeforeProjectileReflection
  抛 ClientReflectionAbort，真实 caller finalizer 吞掉控制信号；待授权期间不消费刀。
- 使用真实 ForwardClientReflectionRequest、QueueProjectileReflectionMessage、Handoff.Receive/
  ConfirmReleased、HandleProjectileReflectionGrant、Restore/Execute/RunGrantedReflectionTail/Apply
  及 endpoint，读取真实 pending 和 Applied 状态。Grant 由产品 authority 产生，不用委托代替执行 tail。
- 产品完整依赖与 Native 成员清单、Read-Source/Write-ProductSlice 复用
  `test_projectile_reflection_lifetime_temp.ps1` 的现有声明，仅加载 AST 中指定函数和列表；
  不执行该旧 runner、不复制巨脚本，也不使用其旧基线/静态审核结论。
- Unity标量、原生反射体模型来自 ProjectileReflectionNativeTests.cs；连接/lease建立、客户端表和
  host-only明确边界来自 ProjectileReflectionLifetimeTests.cs 的指定成员；Agunim标量类型依赖来自
  ProjectileReflectionAgunimStateTests.cs（不运行其行为）。补充模型只提供刀对象、Sprite/VFX计数和原刀组件查找。
- Baseline 对所选完整产品文件、Native/Queue 提取均使用 `git show 94188764:src/...`。
  同一原生入口、模型及断言，不移植候选分支；生成反编译源码不入仓。
- CLR .NET Framework 4 + PS7内置 Roslyn；默认只读主仓 decompiled 和游戏 BepInEx/core 的
  0Harmony、MonoMod.RuntimeDetour、MonoMod.Utils、Mono.Cecil。无新增哈希/逐字节身份断言。

## 用例与负控

| 用例 | 主要观察 |
|---|---|
| grant-consumes-original | 授权前反射0、销毁0；成功Grant后实际反射1，原刀DestroyKnife调用1、原数组项消失、deathVFX1且对象失活；另刀不变，原碰撞总调用仍1，Applied为Executed |
| recorded-effect-not-new-contact | 对记录effect消费原刀，后来另建effect无任何销毁 |
| duplicate-grant-no-extra-consumption | 重复相同真实Grant被拒；实际反射、销毁和VFX仍各1，不再进入原碰撞 |
| recorded-second-blade | 接触第二刀时必须消费记录的第二刀，第一刀仍在；反证固定索引/当前刀推断 |
| invalid-grant-no-consumption | 错误invocation的Grant被真实handler拒绝；反射与刀消耗均0 |
| throwing-reflection-no-consumption | 模型反射体在实际Grant窗口中抛出预定异常；真实finalizer不记bodyCompleted，Applied非Executed、indeterminate1，刀消耗0 |
| missing-lease-no-consumption | 缺lease的投影反射被拒绝，刀仍在，无Request |
| non-light-control | 普通刀原生OnPreCollision不反射、不消费、无Request |
| player-projectile-control | 已属玩家的弹走原生skip，不反射、不消费、无Request |
| local-projectile-native-control | 非主机投影弹直接原生反射并销毁一次，未改普通原生路径 |

前3项及 recorded-second-blade 是预先登记的基线指定FAIL，另外6项必须PASS，零ERROR。
runner 核对用例完整/唯一、精确失败消息、summary和退出码；编译错误、崩溃、超时、用例缺失均为执行失败，
不能冒充真实基线的行为FAIL。实际DestroyKnife计数来自该原生方法的只读Harmony观察前缀，不由测试手动递增消费。

## 独立执行

在包含产品修法与本测试文件的工作树运行，每次使用新独占TEMP子目录：

```powershell
pwsh -NoProfile -Command '& ./tests/test_projectile_reflection_client_authority.ps1 -KnifeReflectionTail -Out (Join-Path $env:TEMP ("etgm-knife-tail-current-" + [guid]::NewGuid().ToString("N")))'
pwsh -NoProfile -Command '& ./tests/test_projectile_reflection_client_authority.ps1 -KnifeReflectionTail -ExpectFailure -Out (Join-Path $env:TEMP ("etgm-knife-tail-baseline-" + [guid]::NewGuid().ToString("N")))'
```

加 `-CompileOnly` 仅编译。也可直接调用 `test_KnifeReflectionTail_temp.ps1 -Baseline` 并指定
NativeRoot/CoreDirectory。新增switch在旧runner生成/哈希/工作区输出之前转入本独立TEMP流程；
未选择KnifeReflectionTail时旧流程不变，本轮没有执行旧大型审核模式。

作者调试：最终10项候选PASS；真实94188764为6 PASS / 4指定FAIL / 0 ERROR；两者编译成功，
fixture分别退出0/1。独立执行尚待另人，作者结果不代其验收。
最终输出为 `%TEMP%\etgm-knife-reflection-author-debug-{current,baseline}-20261120-b`；
早先9用例的 `-a` 调试保留。初次compile的 `current-20261120-a/b/c` 分别出现AST列表读取、
顶层成员筛选、缺System.Linq的问题，均只修测试并保留失败记录，未当基线FAIL。
本轮生成源码、EXE、依赖副本均经绝对路径、祖先/重解析点、所有权与活跃消费者核对后删除；
只保compile/test日志、spans和result，无local清理。

边界：真实Knife入口/销毁逻辑和产品授权tail在CLR上执行；Unity销毁/VFX只观察模型调用与失活，
不是原生Unity死亡/物理/像素证据。ReflectBullet仍是既有模型，不证明游戏反射算法；连接/lease setup
和队列传输边界不证明实际网络认证、Steam收发、主机原生Suspend/adopt或完整插件编译。

## 三个相邻分支：只报告

- ActiveShieldItem.PreventBulletCollisions（原生约89行）：反射分支之后为 PhysicsEngine.SkipCollision=true。
  AIActor/knockback是另一独立分支，不是该弹反射后的必需尾部。BeforeProjectileReflection在真实接触时已经
  设置SkipCollision=true，不能要求成功Grant再次写skip才算正确。本轮未确认盾类有同类销毁缺陷。
- ReflectShieldPlayerItem.OnPreCollision（约52行）：反射后仅SkipCollision=true，同上已在接触时处理；未修改。
- AgunimReflectProjectile.OnPreRigidbodyCollision（约75–102行）：Boss反射后确有StickyFriction注册、
  AI动画/VFX及PostSliceVelocity，不能概括成只有skip。但当前请求的NewOwner需为requester.Player，
  不接Boss反射语义；属#17大架构缺口，不作本票可达Grant尾部回归结论，也未擅改。
