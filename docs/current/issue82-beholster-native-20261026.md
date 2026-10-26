# #82 枪弹魔眼 Beholster 原生取证（2026-10-26）

关联：#82、伞票 #332。lane=`etgm-82-a1`，分支 `feature/boss-beholster-82`。
基线：`origin/main=4d058ef2`（#347/#83 已合并）。

## 窗口与缺陷

| 窗 | 结果 | 根因分类 |
| --- | --- | --- |
| native82a（首次） | 未启动 | worktree 新建时 `build/` 不存在，`build_and_run.ps1` 写 rsp 失败；建目录后重跑 |
| native82a（重跑） | `COMPILE_PREFLIGHT_FAILED` | main 相对 #347 合入点新增 3 个离线测试文件不在排除清单；已补 `BashelliskDeathTransportTests.cs`、`BashelliskSelfCheck.cs`、`GlitchBeholsterCaseTests.cs` |
| native82b | `INVALID(fixture:seed-baseline-diverged)` | 实际 `MeduziRoom01`、`placedBoss=0`；旧 `seed=3 fresh` 基线在当前 main 不再给出 Beholster 房 |
| native82c | transport 通过、observation 全默认 | 改 `pinBossRoom=true seed=0` 后进入真实 `BeholsterRoom01`；但观察器无 teardown finalize，收据永远不写 N1..N5，fixtureHealth 也缺 |

### 已修（夹具，不是产品）

1. `run_real_play_probe.ps1` 离线套件排除清单补齐（显式打印，非静默降级）。
2. `fixture.json`：`seed=0`、`pinBossRoom=true`、`observationSeconds=240`、`postKillHoldSeconds=30`；
   移除已漂移的 `seedBaseline`。pin 按真实 bossGuid 选房，与 #85/#88 一致。
3. `run.ps1`：新增 `-Seed`/`-BossPresentationFixturePinBossRoom` 参数与矛盾检查、postKillHold、
   precheck argv；主机要求 `pinUsed`，客机要求 `pinAuthority=client(n/a)`（pin 是主机权威）；
   `fourLines` 兼容 FullSerializer 引用形式；`presentation` 判据从「observation.status==PASS」
   改为 N1..N5 读数齐全（只读观察器永远不会写 PASS）。
4. 唯一 allowed 房间作为 pin 的精确提示，且 allowed 列表改为**限制性**匹配：
   四个 Beholster 变体 `placedHits` 全为 1，原逻辑总是 pin 到第一个 `BeholsterRoom01`，
   宽泛 pattern 又会把它错误接受。
5. 观察器注册 `FinalizeBeholsterObservation`（幂等），补 `BossFixtureProvideFixtureHealth(100,0,true)`；
   客机 `BhClientDeathSeen` 增加共享夹具的 `BossFixtureDeathChain`（副本被权威死亡/移除置位），
   不再只依赖副本存活期的 `healthHaver.IsAlive`。

## native82f：已证明的产品接线缺陷

- 候选 `F0C6763689AA9443933168B6A0A84A295DA3F21B664D2CCAD04AF904B4B91DFF`；
  双端真实 `BeholsterRoom01`，bossGuid 与 placedCount=1 正确，pin/seedBaseline=unset 正确。
- A：N2 六触手、六枪、六 attached、eye/pupil；N3 laser start/stop/beam 均到。
- B：N3 chargeViews=1、chargeParts=1、start/stop=1；N4 death=1、N5 retired=1。
- **B N2 的 bossChildren 始终 0**，`ENEMY-SUB-PARTS` 是无关通道；两端均无
  `BEHOLSTER-CHILDREN installed=1`，也没有 `beholster children ready` / `boss children mapped`。
  `src/EtgMultiplayerBeholsterChildren.cs` 虽已编入 DLL，却只靠独立 Unity runtime attribute
  引导，实际插件生命周期没调用安装器。离线 path 测试无法发现这个接线缺口。
- 修复：主插件 `Awake` 在 `Instance=this` 后调用幂等的 `InstallBeholsterChildHooks()`；
  同形态的 `InstallBlobulordPresentationHooks()` 也显式接入。失败仍各自有界日志，
  不阻断其它初始化。静态门增加真实 lifecycle 接线断言。
- native82f A 的 N4 是 `phase-absent`，只说明主机副本消失前没采样到 `!IsAlive`，
  不能宣称 N4 主机死亡演出完整。
- native82g 候选 `B918265A3A5A1D6B9CFC3991AF1E11056868FB524EF70066FDD97D4ECEC346E5`，
  起跑后 A 已打印 installed=1、ready parts=14、mapped count=14 valid=True；完整窗结果待收。

## native82g / native82h / native82i

- native82g：安装修复后，A/B 均 ready parts=14、mapped count=14 valid=True；
  B 六 bodyPaths、六 gunPaths、六 synthetic guns、充能与死亡退休到齐，transport=True、kill=True。
  但主机 N4 缺；镜像的独立 sprite 没有 `gun` 父节点，不能用「宿主父子关系」要求
  客户端独立镜像也 attached。
- native82h：观察器仍因 `BhClientSeen && BhClientRetired` 提前 break，并在 coroutine finally
  抢先发布；当时共享死亡链尚未置位，故 N4 两端正相矛盾地 phase-absent。
  改为整个登记窗口持续采样，只由共享 teardown/finalize 采一次终态并发布。
  将 mapped parts 与已绘制 parts 分开；死亡读数每次保留最新，不把最后一次活体姿态冒充死亡帧。
- native82h 另有分析器 `EXPERIENCE_ANALYSIS_FAILED`：`Set-StrictMode` 下 LINK 行缺 `rtt`
  属性抛 PropertyNotFoundException。已修为属性存在性守卫；同一输入重跑成功，
  `test_probe_experience.ps1` 182 checks / 23 mutants PASS。这不是产品缺陷，
  也不把重算的报告当产品通过。
- native82i：待最终收据。

## 退休套件维护

`test_boss_children_retirement.ps1` 原本因旧 stub 缺 `AdvancedDraGunDeathController`、
`phantomMaterial` 而编译失败。已补这两个当前类型/字段，增加 phantom 销毁断言与
`skip-phantom-dispose` 变异；59 lifetime checks + 退休变异门 PASS。

## 离线

- `test_beholster_observer_offline.ps1`：`OBSERVER_SELFCHECK PASS checked=57 failed=[]`。
- `test_beholster_children.ps1`：PASS。
- `test_beholster_charge.ps1`：**main 上即编译失败**（与本票改动无关）：
  `MeduziMuzzleTests.cs` 仍引用已重构掉的 `meduziMuzzleScope`、`MeduziMuzzleCapture`、
  `MeduziMuzzlePoolPrefix/Spawned/Finalizer`；`src/EtgMultiplayerMeduziMuzzle.cs` 现仅保留
  `MeduziVfxLiveCount`。属既有测试维护问题，单独记录，未借此宣称 charge 已验证。

## 待续

- native82d（finalize/health 修复后）读数待写入。
- 性能切片尚未取得；未关闭 #82。

## native82j–al：榴弹表现（用户报告「客机榴弹没有尾部烟雾轨迹和击中爆炸特效」）

### native82ag / native82al 已实证的正面结果

- **模板身份**：修复前 A=`Beholster_Football_projectile_dark`、B=`DL45Projectile`。
  根因是 0x30 的 kind=1/2 从全局 `PickupObjectDatabase.GetById(32)` 取 stock 模块，
  而原生 `BeholsterTentacleController.Start()` 已把模块换成各触手自己的 `OverrideProjectile`。
  新增 kind=3（owner guid 身份 + 排序触手索引 + 从 prefab/复制体读 `OverrideProjectile`）。
  native82ag/al 两端同 id 均为 `Beholster_Football_projectile_dark(Clone)`。
- **尾部烟雾轨迹**：客机由原生 `ProjectileSpawnedTrailModifier.Update` 生成 `RunDustUp`；
  native82al B 端 `context=trail prefab=RunDustUp` 有生成记录。
- **到期终态**：effects=2 → 客机生成 `VFX_Dust_Impact_Enemy`（native82al id=10/73 实证）。

### 取证方法缺陷（本轮已修，先于产品判断）

- `BhVfxProjectileId` 过去是**跨帧粘滞**的「当前榴弹 id」：tick 里赋值后从不清空，
  `CaptureBhGrenadeWindow` 还会把它在整整 0.2 秒截图窗内保持为当前 id。
  期间任何弹丸的 `SpawnVFX` 都会被记成 `id=<榴弹> context=flight`，**这不是因果**。
  native82al A 端那条 `VFX_Explosion_Small_ver1` 因此不能归属于这发榴弹；
  该榴弹自身读数就是 `explosive=False`，根本没有 `ExplosiveModifier`。
- 改为同步作用域括号（`BhVfxEnter`/`BhVfxExit`，带嵌套深度），只在原生
  `ProjectileSpawnedTrailModifier.Update` 与产品 `ReplayRemoteProjectileTerminal`
  的调用栈内归属；调用点之外一律不归因。
- 补**发送侧真值** `BEHOLSTER-VFX-SENT effects=/collision=`：只读客机 `effects=` 无法区分
  「权威没发」和「客机丢了」。

### 产品缺陷（native82al 已定位，本轮修复）

A 端日志顺序是决定性证据：

```
BEHOLSTER-VFX id=16 role=A phase=remove ...            <- 0x31 发出（effects=0）
BEHOLSTER-GRENADE-REMOVED id=16 pos=270.250,112.563
BEHOLSTER-VFX id=16 role=A context=flight prefab=VFX_Dust_Impact_Enemy   <- 之后才播命中特效
```

该榴弹 `midair=VFX_Dust_Impact_Enemy`，命中特效只会由 `DieInAir → HandleHitEffectsMidair`
产生。移除**早于**该调用，说明走的是「先 `RemoveHostProjectile`、后 `DieInAir`」的强制退休路径：

- `HandleProjectileContact`（客机回报接触）：`RemoveHostProjectile(id); projectile.DieInAir(...)`
- 主动道具护盾：同一顺序

于是主机先按 `terminalEffects=0` 发出 0x31，之后才在本地播放命中特效；客机永远收不到那次终态。
这正好对应用户报告的「客机没有击中特效」。

修复：新增 `RetireHostProjectileAfterNativeDeath(id, suppressInAirEffects)`，先让原生
`DieInAir` 被观察、再退休并发送；两处调用点统一改走它。

### 离线

- `test_projectile_creation.ps1`：`PROJECTILE_CREATION checks=35 failures=0`，PASS_OFFLINE。
  新增 `forced-host-retirement-observes-native-death-before-sending`（断言顺序 die→send、
  报文携带 midair 位、权威表已清空）。
- 调用点守卫：脚本直接读 `EtgMultiplayerVitals.cs` / `EtgMultiplayerActiveEffects.cs`，
  出现「`RemoveHostProjectile(id)` 紧跟 `DieInAir`」的旧形态即失败；已用旧文本做过正控。

## 2026-10-27 追加：用户报告的"客机榴弹没有尾部烟雾轨迹和击中爆炸特效"

### 结论先行

用户所说的"榴弹"是 `Beholster_Homing_Missile`（gun=129），不是足球弹（gun=32）。
真实 prefab 已用 bundle 直读确认：

- `Beholster_Football_projectile_dark`：`Transform`、`SpeculativeRigidbody`、`Projectile`、`BulletScriptBehavior`；子对象只有 `Sprite`。
  `TrailRenderer`、`CustomTrailRenderer`、`ParticleTrail` 三个字段实测全空 —— **它本身没有尾迹**。
- `Beholster_Homing_Missile`：`RobotechProjectile` + `ExplosiveModifier` + `BounceProjModifier` +
  `BeholsterBounceRocket` + `AutoAimTarget`；子对象 `Sprite`、`Trail`（`tk2dTiledSprite` + `TrailController`）、`Exhaust`。
  其 `TrailController` 配置 `usesStartAnimation/usesAnimation/usesCascadeTimer=1`、
  `startAnimation=robotech_missile_cloud_breakup`、`animation=robotech_missile_trail_breakup_01`、`cascadeTimer=0.1`。
  `ExplosiveModifier.explosionData.effect=VFX_Explosion_Small_ver1` —— 这就是"击中爆炸"。

### 两个产品缺陷

**1) 强制退休先发包、后播特效（客机丢命中特效）**

`HandleProjectileContact`（客机回报接触）与主动道具护盾路径都是：

```
RemoveHostProjectile(id);            // 发 0x31，此时 terminalEffects=0
projectile.DieInAir(false,true,true,false);   // 之后才由原生播 midair/爆炸/死亡特效
```

native82al A 端日志顺序可证：`phase=remove` → 之后才有 `VFX_Dust_Impact_Enemy`。
修复：`RetireHostProjectileAfterNativeDeath(id, suppressInAirEffects)`，先让原生 `DieInAir`
被观察、再退休发包；两处调用点统一改走它。

**2) 客机副本把 `TrailController` 永久关掉（客机没有尾部烟雾）**

副本创建时会把除 `Projectile`/`SpeculativeRigidbody`/`tk2dBaseSprite` 外的所有 `MonoBehaviour`
`enabled=false`，而 `StartRemoteProjectilePresentation` 过去只重新启用
`ProjectileSpawnedTrailModifier` 与 `ProjectileTrailRendererController`，从未处理 `TrailController`。
修复：展示层重新启用 `TrailController`，并以 `SpawnManager.IsPooled` 为前置条件——
`TrailController.Start` 会把自己的 `Trail` 子对象移出弹丸挂到 `SpawnManager.VFX` 并在骨骼耗尽时销毁，
池化对象不能运行它，否则回池后拿到的就是被拆过的 prefab。

### 取证方法的两处修正（先于产品判断，均为探针缺陷）

- **粘滞 id 伪因果**：`BhVfxProjectileId` 过去跨帧保留并在 0.2 秒截图窗内常开，
  窗口内任何 `SpawnVFX` 都会被记成"当前榴弹"。native82al 里 A 端那条
  `VFX_Explosion_Small_ver1` 实际属于导弹，足球弹自身 `explosive=False`。
  已改为同步作用域括号（`BhVfxEnter`/`BhVfxExit`，带嵌套深度）。
  同理 `RunDustUp` 是 `DustUpVFX`（玩家跑动/翻滚扬尘），不是弹道尾迹。
- **只观察 gun=32**：探针把所有采样、终态、创建/移除都限定在足球弹，
  导弹与 10x10 弹完全没有读数。已按 `BhProjectileGunIds = {32, 90, 129}` 全量覆盖，
  并在采样里加入 `trailControllers=`/`tiled[i].enabled=`/`childOfProjectile=`。
- **只挂 3 参数 `SpawnVFX`**：`ProjectileImpactVFXPool.SpawnVFXEnemy`（敌/物撞击路径）
  走的是 4 参数重载，所以过去敌方撞击 VFX 对探针不可见。已同时挂 4 参数重载。

### native82ap（候选 `915A7D7713D91ED91BE8AD6C71A74EC015F27D1669E7201DEA2AFE38A0A2A478`）

`transportPassed=True`、`presentationPassed=True`。同 id 发送/接收逐条一致：

| id | gun | A 发送 | B 接收 |
| ---: | ---: | --- | --- |
| 10 / 115 / 117 | 32 | `effects=2` | `effects=2` |
| 63 / 118 / 125 | 32 | `effects=72 collision=exact` | `effects=72`（含 contact/normal） |
| 64 | 129 | `effects=81 collision=exact` | `effects=81` → 生成 `VFX_Explosion_Small_ver1` |
| 65 | 129 | `effects=9 collision=exact` | `effects=9` → 生成 `VFX_Explosion_Small_ver1` |
| 116 | 90 | `effects=0` | `effects=0`（不凭空生成） |
| 188 / 189 | 129 | `effects=3` | `effects=3` |

客机导弹尾迹实测：`phase=created tiled[0].enabled=False` → `phase=tick tiled[0].enabled=True
childOfProjectile=True` → 随后 `trailControllers=0`（`TrailController.Start` 已按原生行为把
`Trail` 子对象移出）。主机侧同 id 读数为 `trailControllers=1 tiled[0].enabled=True childOfProjectile=True`。

### 离线

`test_projectile_creation.ps1`：`PROJECTILE_CREATION checks=36 failures=0`，`PASS_OFFLINE`。
新增 `visual-tiled-trail-runs-only-on-an-unpooled-replica` 与调用点顺序守卫
（直接读 `EtgMultiplayerVitals.cs` / `EtgMultiplayerActiveEffects.cs`，出现
"`RemoveHostProjectile(id)` 紧跟 `DieInAir`"的旧形态即失败）。
