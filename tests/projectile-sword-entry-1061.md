# #1061 剑反射资格位夹具

基线 `f46321dd`，联合PR1062已合入。产品提交 `8dcd4291`，去空校验差量 `c462d1f1`。独立执行绑定 `ad5fdb7c`：候选20/0/0，真实基线20中八条精确Sword断言失败、十二通过、0ERROR；双方Roslyn.Emit成功，test0/1、runner0。产品和fixture独立审查接受。执行时compat294，保个人奖励后的最终组合295，记录52B、wire255；未实机、未用WINDOW。

## 独立执行入口

在完成整合的仓库，用 PowerShell 7、`-NoProfile` 调用：

```powershell
pwsh -NoProfile -File tests/test_reflection_pause_retirement_temp.ps1 -SwordEntry -Out "$env:TEMP/etgm-sword1061-current-baseline-r1"
```

`Out` 必须为不存在的 TEMP 直接子目录。runner 默认从实际游戏 `multiplayer_mod/decompiled/Gun.cs` 读取 `HandleHeroSwordSlash`，可用 `-NativeRoot` 指定同结构只读来源；不加载或启动游戏。Roslyn 按方法节点提取完整正文，不重写筛选谓词。原生反编译文本混用命名参数与后续位置参数，SwordEntry 模式使用 C# 7.2 Roslyn Emit；`result.json` 记录真实 `success`、诊断日志和引用，不伪造 csc exit code，不代替独立的 C#5 完整插件编译。

共 **20 个行为 case**：保留 #1048 原八项，新增十二项。执行符合事前冻结判据：当前20/0/0；真实基线 `f46321dd` 已含 #1048 修复，十二项PASS、八个精确断言FAIL、零ERROR。新模式不沿用 `cc9011c7` 的四个 #1048 负控。旧模式保留原八项及原基线口径；本次没有重跑全部历史反射套件。

原八项在安装本次剑 Harmony patch 前执行，当前候选的一次运行也承担共享 fixture 变化后的 #1048 限定回归。旧已完成结果保留为旧输入证据，不宣称对修改后的模型自动有效。

| 新 case | 当前期望 | f46321dd 的指定断言 |
| --- | --- | --- |
| sword-default-false | PASS | PASS |
| sword-sample-true | PASS | Live sword eligibility was not encoded. |
| sword-decode-true | PASS | Valid sword eligibility record was rejected. |
| sword-fresh-true-request | PASS | Fresh true sample did not reach the sword Request entry. |
| sword-ordinary-first-next-sample | PASS | Later true sample did not reach the sword Request entry. |
| sword-apply-before-sprite | PASS | Sprite-less Apply lost sword eligibility. |
| sword-pool-reuse-false | PASS | False sample did not clear reused eligibility. |
| sword-prepared-latest-commit | PASS | Prepared commit did not apply latest eligibility. |
| sword-snapshot-keeps-bit | PASS | Reflection snapshot cleared world sword eligibility. |
| sword-blank-417 | PASS | PASS |
| sword-blank-813 | PASS | PASS |
| sword-native-selector-controls | PASS | PASS |

`Require` 只抛专用 `AssertionFailure`；其他异常输出 ERROR，不作负控。runner 固定 case 集合、数量、退出状态、错误数和逐项精确消息。编译失败、超时、缺摘要都使运行失败。AST wiring 单列 `result.wiring`，不加进 20 个行为 case。

## 实际方法与模型边界

- 实际产品：`RegisterHostProjectile`、`ReadHostProjectile`、`TickProjectileSync`、`BroadcastProjectileChunk`、`WriteProjectileRecord`、`HandleProjectileSnapshot`、`ApplyProjectileVisual`、完整 `CommitPreparedGroupMember`、`ApplyProjectileReflectionSnapshot`；Request 使用实际 `ForwardClientReflectionRequest`、`QueueProjectileReflectionMessage`、codec、可靠 delivery、接收 Peek/Consume。
- 实际原生源码：`Gun.HandleHeroSwordSlash` 整个方法从外部只读目录提取；它决定 `HeroSwordDoesntBlank`、资格位、owner、slashId、距离/角度及 blank 分支。实际 Harmony `ProjectileReflectionTailTranspiler` / `ProjectileReflectionTailAllowed` 加在提取方法上，拒绝时不写 `LastReflectedSlashId`。
- 明示转接边界：ReflectBullet 的 fixture prefix 直接进入实际 `ForwardClientReflectionRequest` 并拒绝原生反射体。caller scope、已接纳连接和可用 lease 由 fixture 装配；没有把这段当成执行了完整 `ProjectileReflectionCallerPrefix`、`BeforeProjectileReflection` 或生产 hook 安装器。生产注册、prefix→Before→Forward 及创建/prepare/commit 接线另做 AST/源码静核。
- 资源边界：普通 `CreateRemoteProjectileCore` 的 Unity/资源装配由 `Pair` materialization 代替；随后调用实际 Apply。prepared 场景显式装入隐藏对象/字典，实际解码后续样本、执行实际 commit，再走原生筛选→Request。隐藏组件恢复、renderer、碰撞层 API、计时诊断等是 scalar/no-op 边界；commit 本体、时钟、motion、账本和集合流转是实际源码。此例不声称完整出生组账本生命周期已验。
- 不做整剑伤害测试：原生方法的共享 arc 仅计一次调用；breakable 列表为空，误入其桩会报错。没有 host 整剑重放，没有 Grant/Applied 再执行剑体的新增测试。
- 默认 `Projectile.IsReflectedBySword` 为 false。共享 Native fixture 增加自动属性；旧 ParentShape 正例工厂显式设 true，其余原断言不变。ParentShape 仍为原先的条件模型，不拿它代替此次原生方法提取，也不把历史通过结论迁移到新输入。

`sword-ordinary-first-next-sample` 仅证明 **普通首样本已编码 false → live 属性改 true 不重写旧包 → 下一次实际 Tick 采样/解码/Apply → 原生筛选与 Request**。`Pair` 使用 scanCapture 普通立即发送；它没有执行 `CaptureBirthGroupMember` 或原生 Fire，因此不证明 Fire 内真实出生组冻结时序。

真实出生组只保静核：`RegisterHostProjectile` 先 ReadHost；`CaptureBirthGroupMember` 立即 `WriteProjectileRecord` 到 member.record；`FlushBirthGroupBatch` 用已捕获 record，未重新采样。`BossFinalBulletAgunimReflect1` 在 `Fire` 返回后才设 true。首包边界不改变，true 等后续新样本。

## 实际触发与反例依据

资源目录：`EtG_Data/StreamingAssets/Assets`，此前只读资源核查保留为源码/资源证据，本 runner 不解析 Unity 资源。

- DB 574 Wonderboy：`IsHeroSword=1`、`HeroSwordDoesntBlank=1`；Gun pathID `-1363200892170486052`、GameObject `-8831828894437112805`，CAB `a8f24eb0ea0aa32d916e54aecc3fb639`。`dungeons/finalscenario_bullet` 的 NPC_Uncle_Bullet Gift FSM 实际 SpawnPickup 为 pickupId574、GiveToBothPlayers。fixture 据此给剑配置值，不声称运行资源绑定。
- DB 417 Blasphemy / 813 Blasphemy_Alt：`HeroSwordDoesntBlank=0`。两个 blank case 对资格 false/true 都必须进原生 blank 分支，不能发反射 Request。
- `enemies_base_001` / `assets/data/enemies/bosses/bossfinalbullet_agunim.prefab`，GUID `2ccaa1b7ae10457396a1796decda9cf6`、IsNormalEnemy1，实际行为 `BossFinalBulletAgunimReflect1`。bank index1 `reflect` 对应 Projectile pathID `-513836385498640762`，AgunimReflectProjectile `2995530982120495462`。`BossFinalBulletAgunimReflect1.cs:62–64` 的 Fire 后赋 true 是动态入口依据。
- 属性没有 serialized 字段，裸 prefab 默认 false；fake ring 分支不设 true。PhantomAgunim 虽有同名 reflect bank/component，却用 `PhantomAgunimNonReflect1`，不能因类/模板存在而统一设 true。本次只传实际 live 值。

## 输出与冻结边界

完整原生方法只生成在本次独占 TEMP 中；其源文件、方法、行/span 登记到 `spans.json`，生成路径登记到现有 `generated` 清理清单。finally 检查绝对目录、祖先/reparse、owner、活跃消费者后删除本轮生成源码、exe、库副本，保留日志、spans/result。没有新 hash/identity 回执，没有提交原生反编译源码或程序集。

实际输出 `TEMP/etgm-sword1061-current-20261115-r1`：双方Emit为C#7.2，0error、各239warnings（CS0169×16、CS0649×97、CS1701×126），另12条hidden CS8019不计warning；没有独立csc退出码。test分别0/1、无超时、stderr空、runner0。九项AST wiring双方9/9单列，不加进20行为case。八条基线失败名称与消息精确匹配上表；原#1048八项双方全过。

生成源码/exe/库副本已清，保compile/test/spans/result。完整组合另由executor以C#5编译496源，0错误/102警告，见专题证据；本套原生Gun方法的CLR执行仍不代真实游戏、完整生产prefix链、资源创建或像素验收。实现、静核、命令执行分立，无非预期失败，不重复已结束检查。
