# 玩家链电直接敌人伤害夹具

refs #1124。固定真基线 `36ddf42414772697a263e51bb8e67c4a8b3835b0`。实现 worktree 为 `C:/Users/admin/AppData/Local/Temp/etgm-chain-lightning-damage-20261115`，产品起点 `59b9a68272a03ae5508f13aeed4be125cb40b6b0`。主产品集成点由用户更新为 `534837db / compat308`；该提交调整兼容版本，夹具在合入后的当前工作树读取产品，不把隔离分支改写成集成分支，不 reset/rebase。

本次仅新增本说明、`PlayerChainLightningDamageFixture.cs`、`test_player_chain_lightning_damage_temp.ps1`；冻结的爆炸夹具、产品、当前状态文档均未修改。**未编译、未执行测试、未调用 API、未实机；以下全部为源码推导的预期，不是通过记录。** 未使用 WINDOW，无 N/T。Issue 勾选不因夹具实现增加；票面、PR 与集成操作由主工作者处理。

## 原生输入与入口

默认外部输入为 `C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled`。本次只读核对这些文件，runner 将所需原方法按 Roslyn 语法节点抽至独占 TEMP；反编译源码和程序集不进入 Git：

| 原生输入 | 抽取范围与用途 |
|---|---|
| `ChainLightningModifier.cs` | 完整 `ApplyLinearDamage`，保留全部敌人和玩家分支；完整 `HandleDamageCooldown`；原字段 `damageTypes/damagePerHit/damageCooldown/DamagesPlayers/DamagesEnemies/m_damagedEnemies` |
| `BraveUtility.cs` | 完整 `LineIntersectsAABB` 与其调用的完整 `LineIntersectsLine`，不替换相交算法或预设相交结果 |
| `AIActor.cs` | 原 `m_hasBeenEngaged` 字段和完整 `HasBeenEngaged` 属性；输入直接设置原私有字段，避免以 setter 调用副作用模拟同步 |
| `Exploder.cs` | `OnExplosionTriggered`、完整 `Explode/DoDefaultExplosion/DoExplode/HandleExplosion`，仅用于同一 flags 改动的爆炸回归 |
| `ExplosiveModifier.cs` | 完整类，由原 `Explode` 调用真实安装后的爆炸链 |
| `CerebralBoreProjectile.cs` | 原 `HandleBoring/OnDestroy` 和必要字段，满足爆炸 installer 依赖，不新增 Bore 行为验收 |

完整链电类的 VFX、选链对象、粒子与物理订阅依赖不在本票范围，故保留真实伤害方法与必要依赖。fixture 的 `Move` 只是反射调用抽取类的私有 `ApplyLinearDamage(start,end)`，**不是** Unity 移动、`PostRigidbodyUpdate` 或完整链生命周期。行为 case 从此原方法进入实际 Harmony transpiler 后的调用；不直接调用 `ApplyPlayerChainLightningDamage`、`PlayerChainLightningEnemyEngaged`、`BeforeEnemyDamage` 或 `QueueEnemyHit` 冒充原生入口。

几何输入固定 AABB 为 `(1,-1)+(2,2)`，覆盖线段错开、完全在框内、穿越、反向、贴边、端点接触。原算法只检查四条边，完全在框内的线段返回 false，夹具保留这个合同。原 `IsNormalEnemy`、对象存活、刚体存在、DamagesEnemies、HasBeenEngaged 和 HashSet 冷却选择均在原方法执行。没有增加 Gone、碰撞 enabled 或 CollideWithOthers 等非原生选敌门。

## 产品接线与模型

runner 从所选产品抽完整 Combat 字段/嵌套类型与方法：`NetworkDamagePrefix → BeforeEnemyDamage → TryFindEnemy/QueueEnemyHit`，以及 `HandleEnemyHit/DrainDeferredHostHits/DeferredHitQueueFor/DequeueFairHit/BuildHitAck`。`EnemyState/EnemySample/PendingEnemyPose`、包头构造与 ACK dispatch 原块从所选 Mod/World 抽取；SampleHistory、ScopedNativeIterator 和爆炸产品文件完整引入。replica marker 也使用所选产品的真实类型。

候选完整引入链电产品文件，检查 Mod 中唯一 installer 调用，并实际执行 `InstallPlayerChainLightningDamageHooks(harmony)`。基础 HealthHaver 前缀使用真实 `NetworkDamagePrefix`；本夹具不执行完整插件启动或 Combat postfix/统计。安装 case 读取 Harmony patch info 与抽取原方法 IL，核唯一敌人 engagement getter、两个原 ApplyDamage 调用，仅敌人两处变为 `ldarg.0 / call`，玩家调用及其他指令原样保留。人工 label/exception block 只用于独立 transpiler 结构断言，不输入执行方法；行为 case 另行验证真实安装结果。

冻结的 `PlayerExplosionDamageStubs.cs` 只读。TEMP 副本仅把 Vector2、AIActor、PlayerController、HealthHaver、StaticReferenceManager 声明变 partial，把 GameManager 改继承现有 MonoBehaviour 调度模型，并去掉简化 HasBeenEngaged 属性以装入实际原生属性。新 fixture 补左乘 Vector2、玩家鬼魂/血量可伤字段、AllEnemies 列表和 IsNormalEnemy 输入。原属性 setter 依赖的 `OnEngaged` 是明确的抛错边界：任何意外调用算 ERROR，不能假装原生唤醒成功。

UnityEngine.Object/组件和 transform parent、静态敌人列表注册、PlayerStats、刚体/PixelCollider 属性及 HealthHaver 血量均为 CLR 模型。fixture 显式填 AllEnemies，不执行 AIActor.Awake/OnDestroy 的真实注册/移除。共享调度器在 StartCoroutine 时推进至第一个 yield，然后以手动时间处理 WaitForSeconds；执行真实 cooldown IEnumerator 的 Add/Remove，但不证明 Unity 帧序、timeScale、协程取消或销毁语义。

`WrapWorldPacket` 直接返回内部包，SendTo/SendWorldPacket 为列表记录器；手动把实际 QueueEnemyHit 生成的 32B 请求交给真实 host handler，再调用抽取的 ACK dispatch。已覆盖内部 `packet[6]=0x08`、序号、实体/collider、damage/direction/type/category、pending epoch/floor/gunId、0.15 秒 nextSend 与 4 秒 expires 元数据；不执行信封、真实路由、连接准入、兼容握手、重试 tick 或物理传输。compat308 不因离线夹具自动获得跨版本证据。

local engaged 输入直接写真实 replica marker；验证 true 覆盖原 native=false、false 压过 native=true、父节点 marker 查找。**不声称本套覆盖快照编码/解码或 marker 到达时机**，这些是既有爆炸夹具的独立范围。host/offline/foreign/null/nonplayer/no-plugin/no-session/no-marker/no-projectile 均按实际原方法和产品接线对照。

host 血量 recorder 只模拟 vulnerable 与扣血，ACK 核的是此模型的实际 delta。链电 Boss case 核客户请求保持 12 而非 `DamageToBosses=3` 的 36，主机来源为 `Chain Lightning`；普通命中保持 7×3=21、爆炸保持 12 与 `#EXPLOSION`。这些覆盖产品加倍及来源选择，**不执行原生 HealthHaver.ApplyDamageDirectional、damage type modifier、AllDamageMultiplier、ModifyDamage/cap、死亡、原生 Boss 倍率或音画副作用**。玩家分支 0.5 伤害/OwnerName/筛选/不受敌人冷却通过 CLR HealthHaver 和玩家伤害策略模型观察，不代完整玩家伤害权威。

## 24 个 case 与固定预期

候选预期 **24 PASS / 0 FAIL / 0 ERROR**；真基线预期 **11 PASS / 13 FAIL / 0 ERROR**。runner 校验完整 case 名集合、唯一性、summary、退出码、0 ERROR 及每条失败的异常类型和精确消息。候选/基线 fixture 退出预期分别为 0/1；runner 符合全部预期并完成清理才成功退出。

| case | 主要判据 | 基线 |
|---|---|---|
| installer-enemy-only-il | 实际安装、两处分支限定替换、原栈/labels/blocks | FAIL |
| local-engaged-inline-ack | native=false/replica=true，32B flag8 → inline → ACK 释放 | FAIL |
| local-engaged-deferred-ack | 同上，延后且无提前 ACK | FAIL |
| replica-false-native-true | false marker 阻止 result、请求和 cooldown | FAIL |
| replica-parent-engaged | 沿 transform parent 取 marker | FAIL |
| native-line-aabb-geometry | 六种线段与实际 AABB/线线相交 | PASS |
| native-enemy-selection | 五种敌人选择拒绝条件 | PASS |
| native-cooldown-repeat | 同目标 0/0.75/1 秒重复、不同 modifier 独立 | PASS |
| client-cooldown-new-sequence | 冷却不重复排队，释放后新序号 | FAIL |
| host-native-control | tracked host actor 使用 native engagement/原伤害 | PASS |
| offline-native-control | 离线原伤害，不排队 | PASS |
| foreign-null-nonplayer-owner | 三种非本端 owner，true/false 原 engagement 对照 | PASS |
| no-plugin-session-marker-fallback | 无插件/会话/marker/projectile 回落原语义 | PASS |
| player-only-branch | 鬼魂/死亡/无敌/几何拒绝及 0.5 重复命中 | PASS |
| mixed-enemy-player-branches | 同一原方法敌人 flag8 与玩家本地伤害分流 | FAIL |
| ordinary-inline-deferred-regression | 普通 0/1/2 flags、collider、参数、Boss 倍率与 Gone 门 | PASS |
| explosion-flag4-regression | 真爆炸 installer/原方法 → 0x04 → 两种 host/ACK | PASS |
| host-flag8-inline-source | 单独请求测试 inline 来源，隔离客户端漏报 | FAIL |
| host-flag8-deferred-source | 单独请求测试 deferred 来源 | FAIL |
| host-chain-engagement-gates | engaged 拒绝及非普通 Gone/collider 门 | FAIL |
| deferred-engagement-recheck | 入队后变 unengaged，落地重查 | FAIL |
| duplicate-before-after-ack | 排队重包不提前回零，落地重包复用 ACK 不再扣血 | PASS |
| boss-chain-no-extra-multiplier | 请求数值 12、原链电来源，无额外 Boss 倍率 | FAIL |
| zero-ack-retains-native-result | 主机模型不可伤 ACK=0，客户端 result/cooldown 保留 | FAIL |

基线错误必须为 `EtgMultiplayer.EtgMultiplayerPlugin+FixtureAssertion`，精确消息如下：

| case | 精确消息 |
|---|---|
| installer-enemy-only-il | `chain installer did not patch ApplyLinearDamage` |
| local-engaged-inline-ack | `local engaged chain did not queue its native intersection` |
| local-engaged-deferred-ack | `local engaged chain did not queue its native intersection` |
| replica-false-native-true | `replica false engagement did not suppress native intersection and cooldown` |
| replica-parent-engaged | `ancestor replica engagement did not enable native chain intersection` |
| client-cooldown-new-sequence | `client cooldown case did not queue first chain hit` |
| mixed-enemy-player-branches | `mixed native method did not forward only enemy branch as flag8` |
| host-flag8-inline-source | `host flag8 did not retain Chain Lightning source` |
| host-flag8-deferred-source | `host flag8 did not retain Chain Lightning source` |
| host-chain-engagement-gates | `host accepted unengaged flag8 request` |
| deferred-engagement-recheck | `deferred flag8 ignored current engagement` |
| boss-chain-no-extra-multiplier | `Boss chain did not reach the damage queue` |
| zero-ack-retains-native-result | `zero-ACK case did not queue native chain hit` |

基线直接 `git show` 上述固定提交：其 BeforeEnemyDamage/QueueEnemyHit 保原 bool 签名，NetworkDamagePrefix 和爆炸 caller 也使用该提交的原实现。基线没有链电文件/installer，fixture 以反射跳过缺失安装，安装 case 报指定 FAIL；不添加候选常量、空 hook、helper、bool→byte 适配或移植 engaged 修复。36ddf424 已有爆炸与 marker.engaged，因此爆炸仍实际安装并作为 PASS 回归。未知 flag8 在基线按普通请求处理，故主机来源与 engagement 指定失败；duplicate case 仅验证原去重，不以源差异制造额外 FAIL。

行为断言尽量在访问 sent/ACK 索引前检查存在性；反射/缺依赖/编译失败/安装失败/未预期运行异常都保持执行失败或 ERROR，不折算产品负控。不存在固定忽略异常的 case。

## 后续执行与清理

本次不执行；以下供独立执行者使用。用 `pwsh -NoProfile`，从已整合这三文件的候选树调用：

```powershell
& ./tests/test_player_chain_lightning_damage_temp.ps1 -Control Current -Out "$env:TEMP/etgm-chain1124-current-r1"
& ./tests/test_player_chain_lightning_damage_temp.ps1 -Control Baseline -Out "$env:TEMP/etgm-chain1124-baseline-r1"
```

Out 须为不存在的 TEMP 直属绝对目录；NativeRoot 使用本文路径，CoreDirectory 默认同游戏的 `BepInEx/core`，ParserDirectory 默认 PS7 目录。runner 用 Roslyn C#7.2 针对 Framework64 引用编译独立 EXE，实际依赖 0Harmony、Mono.Cecil、MonoMod.RuntimeDetour、MonoMod.Utils。原生源码只读，不调用游戏 EXE 或正式插件，不修改安装资源/配置，不写 `local/`。

生成源、EXE、DLL 副本均加入 owned 清单。finally 核绝对目录、祖先重解析点、所有者与活跃进程消费者后逐文件清理，不递归删除；保留 `compile.log/test.log/test.stderr.log/spans.json/result.json`。日志与 spans 仅在 TEMP 留最小执行证据，result 记录 sourceHead、固定基线、绝对输出目录、边界和清理状态。任何清理阻断会使 runner 失败；不统计回收字节，不生成哈希/身份回执。本次无运行生成物和清理操作，未触碰旧结果。
