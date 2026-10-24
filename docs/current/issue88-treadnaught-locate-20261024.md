# #88 坦克 Treadnaught：炮塔、驾驶员、舱盖与排气 —— 定位与夹具设计（2026-10-24）

票：#88 [Boss表现] 坦克 Treadnaught：炮塔、驾驶员、舱盖与排气
lane：hephaestus-88-a1；worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-88-a1`（branch `wt/88-a1`）
base：建 worktree 时 main `8d44586`；src epoch=1；产品部署件未动。本文件之外本 lane 只写自己 worktree 的 tests/ 与 build/。

## 1. 运行时身份与既有实证（不是猜的）

- **GUID `fa76c8cfdf1c4a88b55173666b4bc7fb`**（Treadnaught prefab，EnemyDatabase 枚举可得）。
  证据（主树 build/ 历史原生跑测，只读）：
  - `build/native60-motion-20261019-202411Z/native/B/BepInEx/plugins/etgm_logs/etgm_pid19204.log:341`
    `04:25:15.783 dummy[0] tree guid=fa76c8cfdf1c4a88b55173666b4bc7fb: ...`（客机副本完整子对象树）
  - 同跑测 `native/A/.../etgm_pid52796.log:331` 与 `native/B/.../etgm_pid19204.log:350`
    `boss children mapped id=0 guid=fa76c8... count=12 valid=True` ⇒ **0xAD 子精灵映射在双端都成立、12 个部件、未超 MaxParts**。
- 客机副本子对象树（上面 :341 逐字）：root(sprite=2) / main cannon{gun(97), gun base(98), hatch(29)→guy(45)} /
  turret1..turret4(94) 各带 small turret(93) / exhaust1、exhaust2 下各 `VFX_TankFart(Clone)` 粒子 /
  debris launcher / shadow(28) / BraveOutlineSprite(2)。⇒ 炮塔、驾驶员、舱盖都在 12 个 0xAD 部件里；
  排气是 **独立的 ParticleSystem 子对象**（不在部件表里，见 §3 缺口）。
- 驱动不硬编码选择：枚举 `EnemyDatabase.Instance.Entries`，**身份只看组件族**
  GenericIntroDoer + TankTreaderIntroDoer + TankTreaderController + TankTreaderDeathController + `healthHaver.IsBoss`；
  炮塔数 / 排气 ParticleSystem / guy+hatch 只作运行期产品观测（prefab 上的排气系统可为 0，控制器运行期才填
  `m_exhaustParticleSystems`），不再作为发现门槛。多条命中按 entry 名字典序取最小；GUID 不符 →
  `binding.guidMatchesProduct=false` 且 checks 失败（不静默替换）；EnemyDatabase 未命中时用
  `Resources.FindObjectsOfTypeAll<AIActor>()` 同族兜底并记 `discovery=Resources`。
  **每条扫描条目都写 entry/prefab/guid/拒绝原因**到 `binding.scan`（cap 320），并记
  `databaseCount/floorIndex/floorTileset/guidInDatabase/resourcesScanned/resourcesMatches` 便于空命中定位；
  0 命中 = FAIL_HARNESS / `INVALID(fixture:empty-list)`（不记产品失败，也不放宽成 PASS）。

## 2. 原生组件族与呈现元素（decompiled 只读）

| 元素 | 原生机制（要点） | file:line |
|---|---|---|
| 炮塔转向 | `TankTreaderController.Update` 逐帧给 `m_miniTurrets` 选 AimMode（近则 AtPlayer、远则 Away）并写 OverrideAngle（后炮塔按 `backTurretOffset=30°` 反向）；`BodyPartController.Update` 落到 aiAnimator.FacingDirection 或 transform.rotation；`TankTreaderMiniTurretController.TryGetAimAngle` 优先 OverrideAngle | TankTreaderController.cs:9/:42-84；TankTreaderMiniTurretController.cs:62-116/:128-141；BodyPartController.cs:102-128/:135-146 |
| 驾驶员 guy | 独立 tk2dSpriteAnimator；入场 `SetActive(true)` 后播 "intro"；战斗里由 AIAnimator/子动画器播 "guy_in_gun"/"guy_fire*"；Start 把 guy/hatch 精灵加入 healthHaver.bodySprites | TankTreaderController.cs:13/:31-40/:98-105；TankTreaderIntroDoer.cs:79-95 |
| PopHatch 舱盖 | guy 动画回调首次命中 "guy_in_gun"/"guy_fire*"：`hatch.Play("hatch_open")` + `hatchPopVfx.SpawnAtLocalPosition` + `Instantiate(hatchPopObject)` 抛飞 1s（缩放线性衰减、hatchFlySpeed）→ Destroy；`m_hasPoppedHatch` 一次性闩 | TankTreaderController.cs:98-122 |
| 排气 | `m_exhaustParticleSystems=GetComponentsInChildren<ParticleSystem>()`；每帧按 `BehaviorVelocity` 与 `FacingDirection` 夹角 >170° 关排、否则开（开排前 5 帧闩）；入场期由 intro 关 emission+清粒子+关 Renderer，OnCleanup 恢复 | TankTreaderController.cs:25/:34/:66-89；TankTreaderIntroDoer.cs:25-42/:52-69 |
| 死亡爆炸/烟/碎屑 | `ManualDeathHandling`+OnPreDeath；OnBossDeath 关行为与炮塔后协程：`explosionCount`×explosionVfx（0.3s 间隔）→ `bigExplosionCount`×bigExplosionVfx → `debrisCount`×debrisObjects（SpawnVFX+DebrisObject+Trigger）→ `debrisLauncher.Launch()` → DeathAnimationComplete + Destroy | TankTreaderDeathController.cs:11/:18/:23/:37-38/:47-58/:60-131 |
| 入场相位 | GenericIntroDoer.TriggerSequence 相位 0..5、锁输入/镜头/时间标；TankTreaderIntroDoer 的 PlayerWalkedIn/StartIntro/OnCleanup/DoIntro（hatch_intro 0.2s → guy "intro" 2.4s） | GenericIntroDoer.cs:532-638/:454/:872/:875；TankTreaderIntroDoer.cs:25-95 |

## 3. 产品通道（只读核对，src 本轮冻结）

- **C 0xAD 子精灵**：`src/EtgMultiplayerBossChildren.cs:69` 用 `GetComponent<TankTreaderController>()` 把该 Boss 选入白名单；
  部件图与键 `:166-241`/`:281-320`；记录字段 pathKey/collection/spriteId/flags/offsetXYZ/angle/scale/height/RGBA
  （`src/EtgMultiplayerBossChildrenWire.cs:31-33`）；MaxParts=64、15/包（`:11-12`）；广播 20Hz（`src/EtgMultiplayerBosses.cs:411`）；
  客机应用 `src/EtgMultiplayerMod.cs:1626` → `src/EtgMultiplayerBossChildren.cs:492-577`。
  → 12 个部件=gun/gun base/hatch/guy/4×turret/4×small turret（root 本体精灵按 `:294` 排除），
  炮塔角度与精灵帧、驾驶员帧、舱盖帧**理论上都在通道里**；本 lane 用双端实测判"是否真的呈现"，不据代码存在判通过。
- **D 手动死亡回放**：`src/EtgMultiplayerBossDeath.cs:42` 白名单含 TankTreaderDeathController；
  `:60-139` 客机在副本上重跑控制器 `OnBossDeath`；`:58`/`:141-155` 6s watchdog。
  → 客机爆炸/烟/碎屑由客机本地 prefab 列表重放，无需逐 Boss 协议；仍须实测双端各段计数。
- **B 0x70 Boss 状态**：intro phase 读 `GenericIntroDoer.m_currentPhase`（`src/EtgMultiplayerBosses.cs:16`/`:201`）。
  客机不执行原生 intro 生命周期（`docs/current/boss-presentation-discovery-20261016.md:805`），
  Gull 专属入场子对象回放在 `src/EtgMultiplayerBosses.cs:193-236`/`:588`/`:791`。
- **已定位产品缺口（本 lane 只登记，不改 src）**：
  1. `product-gap:treadnaught-exhaust-client`：0xAD 只承载 tk2d 子精灵（BossChildSources `:216-241` 只收 tk2dBaseSprite；
     Wire 字段 `:31-33` 无粒子），而排气是 `GetComponentsInChildren<ParticleSystem>()` 的 VFX_TankFart 独立粒子
     （TankTreaderController.cs:25/:34/:66-89）⇒ 客机没有排气开/关与粒子通道。
  2. `product-gap:treadnaught-pophatch-flyer-client`：hatch_open 的精灵帧可随 spriteId 镜像，但 PopHatchCR 抛飞的
     root 级克隆体（UnityEngine.Object.Instantiate）与 hatchPopVfx（VFXPool→VFXComplex→`SpawnManager.SpawnVFX` 4 参）
     都没有通道（TankTreaderController.cs:107-122；VFXPool.cs:61-64；VFXComplex.cs:60-80/:198）。
  3. `UNCOVERED(product-gap:client-boss-intro-gull-only)`：客机完整入场演出（卡片/锁输入/镜头/专属入场子对象回放）
     只对 Gatling Gull 放开（`src/EtgMultiplayerBosses.cs:193-236`/`:588`/`:791`）；Treadnaught 客机只收到 0x70 相位
     与 0xAD 帧，不跑原生 intro —— 该格按 UNCOVERED 登记，不改 src。

## 4. 定位第一判（结论）

- 全 `tests/` 无 Treadnaught 表现驱动：唯一相关 `tests/RealPlayTankTreaderInstance.cs`（#60 弹幕条目，2326 行）
  **0 处** turret/hatch/guy/exhaust 采样 ⇒ **实现缺口 = 独立原生双端夹具缺失**（A 类），不是产品行为缺失。
- 产品侧三条通道（C/D/B）都在，未发现票内最小 src 修复点；§3 的 3 条按项目政策登记 UNCOVERED，**本轮 src 不改**。
- 票面独立验收第 4 条要求绑定当前源码候选的双端原生观察与实际负载性能（discovery:93），不能离线替代
  ⇒ 本 lane 交夹具 + 离线门，原生由 prometheus 排 2 个 GO（Motion/Performance）。

## 5. 夹具设计要点（详见 `build/lane-88-a1/PLAN-88-A1.md`）

- arena：`tests/RealPlayProjectileInstanceArena.cs` 的冻结 ENTRANCE 房（双端同布局），A 端 `AIActor.Spawn` 原 prefab；
  入场用原 `GenericIntroDoer.TriggerSequence` 的显式调用（arena 无 boss 触发区，与 #81/#84 同一先例，逐帧发布 explicit）。
- A 端：入场相位/hatch/guy/排气时间线 → 原生 speculator 战斗窗（记录炮塔 aim/角度/精灵帧、guy clip、PopHatch、
  排气 emission 时间线）→ 真实 `HealthHaver.ApplyDamage` 死亡 → 钩 `SpawnManager.SpawnVFX(3/4 参)` 与
  `SpawnManager.SpawnDebris` 按死亡控制器自己的 prefab 列表分类计数（爆炸/大爆炸/碎屑分列）。
- B 端：只读产品复制表（enemyStates、bossChildren parts、bossChildrenFrames、bossDeathShows）与副本自身
  ParticleSystem 状态；客机死亡回放的爆炸/碎屑同样用同一钩子计数。不跑原生 intro/攻击。
- 排气单独一节：逐系统记录 name/path/父节点/是否挂在炮塔部件下、emission.enabled、renderer.enabled、particleCount、
  与 BehaviorVelocity/FacingDirection 的期望标志比对 —— 明确"独立粒子 ≠ 炮塔子精灵"。
- 四组结论沿用 objectExists / screenVisible / peersSync / performance；每个验收点单独 check，缺失记 unobserved，不折进通过。

## 6. 明确不覆盖（不折进通过）

1. 客机完整入场演出：`UNCOVERED(product-gap:client-boss-intro-gull-only)`（§3-3）。
2. 客机排气通道：`UNCOVERED(product-gap:treadnaught-exhaust-client)`（§3-1）。
3. 客机 PopHatch 抛飞舱盖与 pop VFX：`UNCOVERED(product-gap:treadnaught-pophatch-flyer-client)`（§3-2）。
4. 驻留弹（HugeBullet 悬挂/半圆/双环）归 #60，不重复判据。
5. N3 转阶段：该 Boss 无独立阶段转换（矩阵 U 格），不构造。
6. 灯光/屏幕震动/后处理、专属音效音乐：产品只挂四个音频 callsite，非全局捕获，记 UNCOVERED。
7. Steam/异地四端逐层记录：由 #15 追踪。

## 7. 证据与复算

- 运行时身份与 12 部件映射：§1 的三条日志行（主树 build/，只读；不复制到本 lane 提交）。
- 原生机制：§2 的 decompiled file:line（主树只读）。
- 产品通道：§3 的 src file:line（主树只读）。
- 本 lane 交付收据由 `tests/analyze_treadnaught.py` 离线复算（组通过从 checks 重算 + 双端不变式 + golden/负控自检），
  不启动游戏、不联网。

## 8. 原生 GO 的 argv 契约（执行者为 prometheus，lane 永不启动游戏）

runner 直跑（本票**不用 wrapper**：实例记录 `native_entry.wrapper = null`），入口
`tests/run_real_play_probe.ps1`。**三个开关缺一不可**：

- `-LaunchGame`：真的启动游戏；
- `-UserAuthorizedLive`：用户长期授权（项目级）；
- `-SaveProtectionWaived`：存档豁免。**漏掉会被 5 秒内拦下**：2026-10-24 的 #88 Motion 窗
  `gob3f1` 就是 argv 漏了它，runner 以 `NATIVE_STORAGE_ISOLATION_UNVERIFIED` 直接拒绝启动
  （prometheus 随后用 `gob3f1b` 补上开关重开）。

逐字 argv（Motion 轴；Performance 轴只把两个 `Motion` 换成 `Performance`，out 后缀换 `performance`）：

```
-ProjectileInstance boss-presentation-treadnaught
-ProjectileInstanceArena
-ProductPath <候选 EtgMultiplayerMod.dll>
-ProjectileCount 1
-ProjectileSeconds 90
-ProjectileFrameRate 60
-ProjectileObservation Motion
-ProbeProfile Motion
-CameraView room
-BossPresentationCases treadnaught-normal
-BossPresentationRepeats 1
-TimeoutSeconds 300
-OutputDirectory <检出>/build/lane-88-a1/native-88-motion-<nonce>
-LaunchGame
-UserAuthorizedLive
-SaveProtectionWaived
```

- 输出目录必须是不存在的 `build` 子目录；每窗一个 out，不混写两轴。
- 收据布局：`<out>/A/projectile-instance.json` 与 `<out>/B/projectile-instance.json`（直跑布局；
  wrapper 布局 `<out>/native/A|B/...` 也兼容）。
- lane 只读收据并跑 `tests/analyze_treadnaught.py <out>` 复算，不接触游戏进程与 out 目录写入。

## 9. 死亡回放见证与 pop-hatch 入口（2026-10-24 收窗复盘）

- **死亡回放见证**：产品在 `src/EtgMultiplayerBossDeath.cs:115-117` 先 `bossDeathShows++`，紧接着
  `LogBoth("boss death show started via " + controller.GetType().Name + "." + method.Name)`。
  本批 B 侧 `player.log:2108` 出现该行（客机自己启动了死亡秀），A 侧 0 条（正确）。但把私有的
  `bossDeathShows` 字段回读出来，在**主机上也是 0** ⇒ 该计数器不能当见证。驱动已改为捕获该日志行：
  `deathShowWitness.logTotal/logLines/logLast`（全局）+ 每 cycle `replica.deathShowLogLines`；
  analyzer 的 `death-replay` 接受「日志行或计数器」作为见证，仍要求 B 的 death spawns/bigExplosions > 0。
- **四项死亡计数两端逐个相等**（本批复核）：`explosionSpawns 25/25`、`bigExplosionSpawns 6/6`、
  `debrisSpawns 10/10`、`launcherCalls 1/1`；B `deathShowStarts` 旧读数 0 属空见证。
- **B 死亡帧**：旧收据 `replica.deathFrame=-1`；现在 replica 在 death stage 消失时记 `replicaDeathFrame`，
  并入 `replica.deathFrame` 字段（仍保留 `deathShowStarts` 作次要读数）。
- **pop-hatch 入口**：PopHatchCR 只能由 guy 动画回调命中 `guy_in_gun`/`guy_fire*` 触发，即需要**真实主炮开火**。
  本窗 `drive=pumped` 没有产生主炮 shot/latch，记 `UNCOVERED(fixture:pop-hatch-not-driven)`（写进
  `unobservedItems` 与 `uncoveredItems`，状态 INCOMPLETE）——因此 CR-5 的写读回环门在本窗**未被验证、
  也不等于被证伪**；下一窗要么让 speculator 自然开火，要么在泵驱动里补记 shot 事件后再判。
- **patchHash 口径（与团队 canonical 对齐）**：`git diff --binary <base>..HEAD -- src tests`（**docs 不进 hash**；
  docs 仍写进本 lane 的允许写路径）。此前的 `a480a1c` 用了 `-- src tests docs`，下一批按 canonical 重算后再送签。
