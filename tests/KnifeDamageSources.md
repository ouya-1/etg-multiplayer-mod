# #1326 旋转刀伤害交接

基线：`1096cf83793d6df10c166e3690106857c580abe6`。隔离目录为
`C:\Users\admin\AppData\Local\Temp\etgm-melee-knife-20261120`，分支 `fix/melee-knife-20261120`。
启动已核 cwd、Git、PS 7.6.5 / 禁 profile；游戏目录的父级规则文件实际不存在，按用户提供的规则及隔离仓 AGENTS 执行。
CodeGraph 查询使用主仓索引；实际修改以隔离仓源码为准。无 API、push、Mod/Protocol 版本或正式部署改动。

## 实现与主控接线

- 新 `EtgMultiplayerKnifeDamage.cs` 在 `KnifeShieldEffect.HandleCollision` 的实际 `ApplyDamage` 调用处压入 `m_player`，仅活跃客机的本端玩家使用独立 `EnemyHit` 能力位 `0x40`。
- 沿现有 `BeforeEnemyDamage` → `QueueEnemyHit` 上报，后者及 `PendingEnemyHit` 未修改。普通前缀仍以 flags=0 运行，`Knife Shield` 字符串本身不获得上报权限。
- `HandleEnemyHit` 和 `DrainDeferredHostHits` 识别 `0x40`，保留 `Knife Shield` 来源；沿原生碰撞只要求 `IsNormalEnemy`，不另加 Gone、engaged 或 rigidbody 条件。已有通用楼层、生命及去重规则继续适用。
- 原有 flags 非零分支已经不追加 `DamageToBosses`，所以无需修改 `BeforeEnemyDamage`。原生 LIGHTKNIVES 的三倍伤害直接上报。
- 主控在现有 Harmony 初始化处接入 **`InstallKnifeDamageHooks(h);`**。本 worker 未改 Mod。现有 `MsgEnemyHit` 入口仅检查长度≥32，无 flags 掩码，故无需协议校验源码改动。
- 原生 `HandleCollision` 普通刀清弹分支调用 `Projectile.DieInAir()`，可由剑清弹 worker 的通用调用点处理；本补丁未改 Projectiles，也不传输刀视觉或重放整个道具。

## 原生依据

下列文件均只读自主仓 `decompiled`，不提交反编译代码：

| 文件/方法 | 本票依据 |
|---|---|
| `KnifeShieldEffect.Initialize` | 绑定 `m_player`、LIGHTKNIVES、刀数组及实际碰撞委托 |
| `KnifeShieldEffect.OnPreCollision` | 跳过玩家、玩家弹及非普通 AIActor；LIGHTKNIVES 反弹并消耗刀 |
| `KnifeShieldEffect.HandleCollision` | AIActor 碰撞以 `knifeDamage` / 三倍、零方向、`Knife Shield` 调用原生伤害，随后销毁对应刀；普通敌弹调用 DieInAir |
| `KnifeShieldEffect.ThrowShield` | 修改盾速度，允许刀撞墙；伤害仍走同一碰撞调用 |
| `KnifeShieldItem.DoEffect/CreateEffect/DoOnCooldownEffect` | TWO_BLADES 的第二圈倍率为半径1.25、转速-1；双圈分别投掷 |
| `HealthHaver` 伤害主体，约633行 | Boss 的 DamageToBosses 仅对 primaryplayer/secondaryplayer 来源追加，Knife Shield 不适用 |

资源 ID65 的认定来自本轮任务输入；本 fixture 不声称重新读取资源验证 ID65。

## 独立 executor 命令

在本隔离目录运行，每次创建全新 TEMP 子目录：

```powershell
pwsh -NoProfile -Command '& ./tests/test_knife_damage_temp.ps1 -Out (Join-Path $env:TEMP ("etgm-knife-current-" + [guid]::NewGuid().ToString("N")))'
pwsh -NoProfile -Command '& ./tests/test_knife_damage_temp.ps1 -Control Baseline -Out (Join-Path $env:TEMP ("etgm-knife-baseline-" + [guid]::NewGuid().ToString("N")))'
```

`-CompileOnly` 仅编译，不执行行为用例。默认运行29组用例，包含普通/光刀/投掷/双圈、所有者、host/offline、来源字符串负控、Boss、原生碰撞过滤与刀消耗、主机即时/延后过滤和重查、真实 TickCombat 重送/去重/ACK、零伤/致死及旧能力位。

Baseline 通过 `git show 1096cf83:src/...` 抽取真实旧产品成员，不借用候选的 wrapper/常量；缺失 installer 被跳过后由明确断言报告。预先登记16个预期行为断言失败与13个通过控制项，必须完全匹配才报告 `EXPECTED_PRODUCT_REGRESSION`。编译错误、崩溃、超时或用例缺失均为执行失败，不能代替基线 FAIL。

脚本使用 Roslyn 原样抽取原生 Initialize、CreateEffect、DoEffect、ThrowShield、DoOnCooldownEffect、OnPreCollision、HandleCollision、DestroyKnife 和产品伤害/队列/重送/ACK成员，在 CLR 上安装真正 Harmony transpiler。包校验直接抽取当前/旧 Mod 的 EnemyHit switch 分支。

Unity 对象、物理触发分发、血量副作用、粒子/材质/声音和传输为明确桩边界；HealthHaver 桩模拟来源名对应的 Boss 倍率，以发现错误来源重写。未运行原生 Unity、真实物理/像素/Steam、整插件或主控尚未加入的 Mod 安装调用。未用 WINDOW。

## 作者本轮检查

- 当前候选与真实1096基线 fixture 均编译通过，状态 `COMPILED_BEHAVIOR_NOT_RUN`；行为断言和基线 FAIL **待独立 executor**。
- 初次编译因模型缺 HeaderAttribute/StringTableManager 失败，修补测试模型后重编通过；未修改产品来迁就桩。
- 编译目录 `etgm-knife-compile-current-8b25a19d65274cc0b78ecb93a39e4f95` 与 `etgm-knife-compile-baseline-e9e4a04db8af4d65a283689f89a99d64` 位于 TEMP；保留 compile.log、spans、生成物来源及 result。首次失败记录保留于 `etgm-knife-compile-current-db5fc4ffc930401d942f91297cbda63d`。
- 所有本轮编译生成的源码副本、EXE、依赖 DLL 已由脚本校验绝对路径、祖先/重解析点、所有者和活跃消费者后逐文件删除。无哈希检查，无 local 清理，无实机、API、push。
- Issue 更新、Mod 接线、最终独立执行及合入由主控完成；此文件不代替票面验收。
