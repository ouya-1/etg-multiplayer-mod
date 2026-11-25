# 第十轮：具名敌人特效回池后复借

本工作树基线 `cb8de8eb`，分支 `review/r10-enemies-20261126`。已 fetch 并核到 `origin/main=bbe501a7`，该增量只有测试与文档，未移动工作树基线。实现与下述执行均属作者开发检查，尚未进行独立执行或独立静态验收。没有提交、推送、创建或修改 Issue。

## 可建票的正常触发

普通敌人 `GunNut_Spectre`，GUID `383175a55879441d90933b5c4e60cf6f`：

- 四个攻击剪辑 `attack_back/right/front/left` 的第 6 帧分别触发 `slam_north/east/south/west`。
- 四个具名池共用实际 `VFX_Gunnut_Spectre_Muzzleflash` 预制体；`persistsOnDeath=0`。
- 预制体自动播放 `gunnut_spectre_muzzleflash`，`Once`、16 帧、15 fps；启用 `SpriteAnimatorKiller`，`onlyDisable=0`，delay/fade 均为 0。
- 原生 `SpriteAnimatorKiller.OnAnimationCompleted → BeginDeath → FinishDeath → SpawnManager.Despawn` 将此对象回池。
- 该敌人的 `ForceKillVfxOnPreDeath=1`。原生 `AIAnimator.Awake` 订阅 `HealthHaver.OnPreDeath`，其 `OnPreDeath` 对各具名池执行 `DestroyAll`。现役产品 `EnemyVfxPreDeathPostfix` 捕获同一实际调用，发送既有 `KillAll` 记录。

最小序列：A 的枪口特效正常播完回池；在客机下一次维护前，B 的攻击复借同一 GameObject；A 随后正常死亡，客机处理其既有 `KillAll`。`VFXComplex.RemoveDespawnedVfx` 只看当时的 `activeSelf`，B 已把对象重新激活，A 的旧引用不会被删掉，故 A 的死亡清池会误收 B 的枪口特效。

产品 `PumpReceive` 先处理包，`HandleEnemyVfx` 立即重放，稍后 `TickEnemyVfx` 才调用 `PruneReplicaVfxPools`，所以“复借后再清扫”是现役入口可达顺序。此处证明的是该正常调用序列的缺陷，没有实机发生频率或 Unity 调度采样。回归包含“回池后先清扫再复借”的原有正常控制；不靠丢包、损坏资源、强杀或取消伤害制造结果。

## 修复范围

仅改 `src/EtgMultiplayerEnemyVfx.cs` 的 `ReplayEnemyVfx`，新增 `src/EtgMultiplayerEnemyVfxPoolReference.cs`：

播放成功后，对实际根/ChildAnimator 链同名池的保留对象登记其原生引用列表。对象收到原生 `OnDespawned` 时，将列表中的自身条目置空并释放列表引用；原有维护负责随后移除空项。不在回池回调里删除列表元素，因为原生 `DestroyAll` 正在正向遍历，删除会跳过后面的对象。

继续使用真实 SpawnManager 池，不改原生预制体、玩法或伤害，不增加消息、字段、兼容代或共享接线。范围是通用 `0xD1` 的播放入口；Meduzi 等专用通道直接调用 `PlayVfx` 的路径未扩入本修复。

## 开发执行结果

| 检查 | 实际结果 | 边界 |
| --- | --- | --- |
| 最终 GunNut 候选 | 72 checks / 0 failures，exit 0 | 执行真实 `ReplayEnemyVfx`、维护及名字解析成员 |
| 最终 GunNut 原版 `cb8de8eb` | 72 / 14，exit 1 | 保留原文失败；普通当前借用者收尾及先清扫控制仍执行 |
| NoReferenceBinding | 72 / 14，exit 1 | 编译成功后行为失败 |
| RemoveInsteadOfNull | 72 / 1，exit 1 | 命中原生 DestroyAll 遍历跳项 |
| RootOnly | 72 / 3，exit 1 | 命中根调用递归到子动画器的漏登记 |
| 当前正式游戏程序集只读 IL | 13 / 0，exit 0 | API、OnDespawned 顺序、实际清池订阅及 Once 枚举；不执行游戏方法 |
| 实际资源只读 | 7 条实际池记录，exit 0 | 四条 GunNut 完整正常来源；另外三条保留反证 |
| 相邻 wire | 73 / 0，exit 0 | 现役 wire 编解码检查 |
| 相邻死亡归属时钟 | 32 / 0，exit 0 | 不改变既有死亡归属判据 |
| 完整产品编译 | 594 源、63 PNG、18 引用，0 错误/49 警告，exit 0 | 使用主仓现役构建入口、工作树源码，不部署；候选已由入口清理 |

池行为夹具从主仓 `decompiled/PathologicalGames/PrefabPool.cs` 抽取实际 `SpawnInstance`、双参数 `DespawnInstance`，从 `VFXComplex.cs` 抽取实际 `RemoveDespawnedVfx/DestroyAll/ForEach`。测试验证同一对象被复借且只分配一次，覆盖旧 Stop、旧 KillAll、根递归/直接子调用、非敌人借用、同 actor 不同名字、三对象清池和连续复用。Unity GameObject、消息派发、AIAnimator 的生成派发及新分配是 CLR 边界模型；没有执行 Unity、原生游戏、Wwise 或 Steam，没有像素、正常难度或双端时限结论。

## 已执行命令与输出

以下在工作树根执行，均使用 `C:\Program Files\PowerShell\7\pwsh.exe`、`-NoProfile`，工具层 `login=false`。这些目录已经用过；独立复核必须指定新 TEMP 目录。

```powershell
$P = 'C:\Program Files\PowerShell\7\pwsh.exe'
$G = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'
$N = Join-Path $G 'multiplayer_mod\decompiled'

& $P -NoProfile -File .\tests\test_enemy_vfx_pool_reuse.ps1 -NativeRoot $N -OutputDirectory "$env:TEMP\etgm-r10-enemy-vfx-gunnut-current-20261126"
& $P -NoProfile -File .\tests\test_enemy_vfx_pool_reuse.ps1 -NativeRoot $N -OutputDirectory "$env:TEMP\etgm-r10-enemy-vfx-gunnut-original-20261126" -BaselineRevision cb8de8eb
& $P -NoProfile -File .\tests\test_enemy_vfx_pool_reuse.ps1 -NativeRoot $N -OutputDirectory "$env:TEMP\etgm-r10-enemy-vfx-gunnut-no-binding-20261126" -Mutation NoReferenceBinding
& $P -NoProfile -File .\tests\test_enemy_vfx_pool_reuse.ps1 -NativeRoot $N -OutputDirectory "$env:TEMP\etgm-r10-enemy-vfx-gunnut-remove-list-20261126" -Mutation RemoveInsteadOfNull
& $P -NoProfile -File .\tests\test_enemy_vfx_pool_reuse.ps1 -NativeRoot $N -OutputDirectory "$env:TEMP\etgm-r10-enemy-vfx-gunnut-root-only-20261126" -Mutation RootOnly
& $P -NoProfile -File .\tests\test_enemy_vfx_pool_native_il.ps1 -GameRoot $G -OutputDirectory "$env:TEMP\etgm-r10-enemy-vfx-il-r3-20261126"

python -I -B -X utf8 .\tests\inspect_enemy_vfx_pool_resources.py --game-root $G

& $P -NoProfile -File "$G\multiplayer_mod\tools\build_review_candidate.ps1" -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-r10-enemies-20261126\src' -OutputDirectory "$env:TEMP\etgm-r10-enemy-build-r1-20261126"
```

资源最终 stdout 保存在 `%TEMP%/etgm-r10-enemy-resources-gunnut-20261126/resources.log`。行为入口保存 `test.log/result.json`，IL 入口保存 `result.json`，构建入口保存其原始编译结果。相邻两入口由既有 `OfflineFixture.ps1` 启动绝对 PS7 子进程，实际子命令如下，日志保在 `%TEMP%/etgm-r10-enemy-adjacent-20261126/{wire,dying-clock}.log`：

```powershell
& $P -NoProfile -File .\tests\test_enemy_vfx_wire.ps1 -OutputDirectory "$env:TEMP\etgm-r10-enemy-adjacent-20261126\scratch\wire"
& $P -NoProfile -File .\tests\test_enemy_vfx_dying_clock.ps1 -OutputDirectory "$env:TEMP\etgm-r10-enemy-adjacent-20261126\scratch\dying-clock"
```

原版及变异原文包含：

```text
FAIL returned effect no longer belongs to old animator
FAIL old Stop or KillAll preserves new borrow
FAIL old terminal sends no second OnDespawned
FAIL old enemy Stop preserves non-enemy borrower
FAIL old name Stop preserves new name
FAIL OnDespawned does not skip entries during native DestroyAll iteration
```

前五类属于原版/不绑定/只根变异，最后一类只属于列表删除变异，不能混写为候选失败。

## 反驳与未修缺口

- Met 火口与 LeadMaiden 移动烟尘确实是一次性并正常回池，但无 Stop 帧事件，`ForceKillVfxOnPreDeath=0`，不能独自证明正常误收链。初稿将其当完整触发过强，已撤回，最终以 GunNut 真实死亡清池为依据。LeadMaiden 的 attack 特效还是 LoopSection，不作为自动播完回池样本。
- 阶段简报误写过“32 帧/30 fps”，实际资源为“16 帧/15 fps”；只使用后者作为资源读数，时长计算不替换原始参数。
- 状态晶体原生明确 `ignoresPools=true`，不作为本缺陷或新修复。
- Meduzi 客机 `ReplayMeduziDeathShowRoutine` 在死亡剪辑后主动 Shatter，而原生尸体等待真实弹丸碰撞。这是此前 `EnemyDeathR3Review.md` 已保留的缺口，未重复建票、未用单改时钟冒充权威终点修复；本候选未改它。
- 未重做 LoopSection、Goop 因果、SpinningTrap；无完整新证据的分支不建空票。

## 首次失败与清理

开发最早几轮是夹具错误，不是产品反例，工具原始错误保留：

- `dev1`：`Expected one method: ReplayEnemyVfx; got 2`，抽取误命中调用点。
- `dev2`：`CS1519: Invalid token '}' in a member declaration`，PowerShell 数组未展开。
- `dev3`：`CS0103: 当前上下文中不存在名称“ChainMask”`。
- `original`：`CS7036`，缺 `PrefabPool.DespawnInstance(Transform)` 的边界包装。

补齐后首次有效原版为 `original-r2` 的 47/12；扩展控制后 `original-r3` 为 72/14；最终绑定 GunNut 名字/资源再取 `gunnut-original` 的 72/14。失败未覆盖或改写。

`original-r2` 与 `candidate-r1` 当时用 LoadFile 加载测试 DLL，清理命中文件锁，原结果分别保留 `BLOCKED: Access to the path ... EnemyVfxPoolReuseTests.dll is denied.`；未重试这两个目录。后续新轮改用字节加载，独占 scratch 经既有入口核绝对 TEMP/祖先/重解析点/所有权/活跃消费者后清理，日志及结果保留。构建候选和相邻回归 scratch 由入口清理。工作树留作当前审核输入，不动 local、旧拒绝路径、正式插件、游戏资源、存档配置或 .codegraph。

未用 WINDOW，N/T 不适用。源码/离线结果不能替代独立验收或实机通过。
