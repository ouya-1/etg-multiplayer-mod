# 四柱「眼睛激光攻击」客机不可见 —— 只读定位报告（2026-10-04）

范围：只读复核。判据来自 `multiplayer_mod/decompiled/`（游戏逻辑）、`multiplayer_mod/src/`（本 mod 现状）、
当前运行时转储 `build/real-play-20261004-191628-698/`（A=主机, B=客机）。
与出场红光（`docs/statue-eye-glow-repair-design-20261004.md`）是**两条独立路径**，本文不重复其设计，也不把身体材质/体色当成红眼修复。

## 0. 结论摘要

1. 四柱的"眼睛激光"**不是光束、也不是 BulletScript 子弹**：`decompiled/BossStatues*.cs` 里没有任何
   `BeamController` / `LaserSight` / `AIBeamShooter` 引用；攻击本体是子弹（已由弹丸通道同步）+ 三条
   **纯 VFX** 发射（见 §2）。
2. 三条 VFX 发射全部发生在**只跑在主机的原生代码路径**上；本 mod 对它们**零覆盖**（§3 证据：`src/` 内
   对 `VfxController` / `transformVfx` / `kaliExplosionVfx` / `EyeTrailVFX` / `MuzzleFlash` 的引用数为 0）。
3. 因此"主机看得到、客机看不到"的成因**不是同步被丢弃，而是从没有过这条网络路径**：没有报文、没有 dispatch、
   没有传输策略行（§4）。
4. 最高置信度的生产点：`BossStatuesCrosshairBehavior` 在攻击前调用
   `VfxController.PlayVfx(AttackVfx)`，而 `VfxController.PlayVfx` 用 **`keepReferences: true`** 生成
   （`decompiled/VfxController.cs:23-41`）⇒ 该效果**可被 `VFXPool.ForEach` 观测**，因此可以用与
   `EtgMultiplayerBeholsterCharge`（0xB2）**同一套**"主机观测 → 报文 → 客机只渲染"的机制修复（§5）。
5. 仍需一次双端实测去钉死的点（不假装已知，§9）：到底哪一条是用户说的"激光"（十字准星前摇 VFX / 枪口闪光 /
   最终形态变身爆发），以及客机娃娃上 `VfxController.OtherVfx` 是否带着同一批名字。

## 1. 为什么"眼睛激光"看起来像激光

- `docs/etg-boss-detailed-catalog-2026-09-23.md:339-372` 的四柱目录里**没有激光攻击**：只有旋转弹幕、群体跳、
  快速中心跳、排成一线扫射。⇒ 用户描述的"激光"是**表现**（VFX）而不是独立武器。
- `decompiled/BossStatuesCrosshairBehavior.cs` 是唯一带前摇 VFX 的石像攻击行为：`:14` `public string AttackVfx;`、
  `:16` `public float AttackVfxPreTimer;`；`:51-58`（跳前）与 `:76-83`（落地前）在
  `attackHopTime - m_timeElapsed < AttackVfxPreTimer` 时执行
  `m_statuesController.GetComponent<VfxController>().PlayVfx(AttackVfx); m_hasPlayedAttackVfx = true;`
  这正是"攻击前，眼睛那一带亮一下/射一条"的观感来源，且它是**在雕像控制器根上播放的命名 VFX**。
- 同一行为 `:193-194` 与 `:219` 设置 `bossStatueController.SuppressShootVfx = true;` ⇒ 原生**故意压制**
  `attackVfx`（0xAD 已同步的那条），所以主机看到的"激光"主要不是 `attackVfx`，而是上面这条命名 VFX。

## 2. 全部候选生产点（精确锚点，全部主机私有）

| # | 生产点 | 锚点 | 是否可被 `VFXPool.ForEach` 观测 | 现状 |
|---|--------|------|--------------------------------|------|
| 1 | 十字准星前摇命名 VFX | `decompiled/BossStatuesCrosshairBehavior.cs:56`、`:81` → `VfxController.PlayVfx(AttackVfx)`；实现 `decompiled/VfxController.cs:23-41`，两支都 `keepReferences: true` | **可以** | 未同步 |
| 2 | 雕像枪口/攻击闪光（假开火） | `public void FakeFireVFX()` `decompiled/BossStatueController.cs:412-431`：`bullet.MuzzleFlashEffects.SpawnAtLocalPosition(Vector3.zero, transform.localEulerAngles.z, transform)` 对 `bulletBank.transforms[i]` 逐个 | 不可以（默认 `keepReferences: false`） | 未同步；`decompiled/` 内**无调用点** ⇒ 需实测确认是否由 prefab/动画事件触发 |
| 3 | 落地/攻击 `attackVfx`（序列化引用） | `decompiled/BossStatueController.cs:34-36`、`:183-184` 原生 reparent 到 `SpawnManager.Instance.VFX`；`:269-274` 激活 | 不适用（引用本身） | **已同步**（0xAD `BossChildren`）；十字准星形态被 `SuppressShootVfx` 压制 |
| 4 | 最终形态变身爆发 | `public void LevelUp()` `:307-310` → `private IEnumerator LevelUpCR()` `:312-401`：`:333-342` `kaliExplosionVfx`/`kaliFireworkdsVfx`（`SpawnManager.SpawnVFX`）、`:361-366` `transformVfx` 在 `transformPoints[i]`（**两个眼睛点**）、`:379-392` `EyeTrailVFX`（TrailRenderer，父到雕像） | 不可以（`SpawnVFX`/`Instantiate` 无 retain） | 未同步；`EyeTrailVFX` 是持续性 Trail，画面观感最强 |
| 5 | 枪口闪光（真实开火路径） | `:417-418`（与 `FakeFireVFX` 同段代码） | 不可以（`keepReferences: false`） | 未同步 |

补充事实（避免误判）：
- 石像攻击本体是子弹，已同步：`decompiled/BossStatuesKaliSlam1.cs`（`spiralbullet1/2/3`、`"egg"`）、
  `decompiled/BossStatuesCrosshair.cs`（`defaultLine`/`defaultCircle`/`defaultCircleExtra`/`defaultPulse`，
  `forceBlackBullet: true`）、`decompiled/BossStatuesLineBehavior.cs`（只算位置/速度）。
  根 bank 走的是 `src/EtgMultiplayerProjectiles.cs:152-157` `IsStatueRootBank(bank)` ⇒
  `root.bulletBank == bank` 的根枪管被单列；子雕像枪管保留普通敌人身份。
- `decompiled/BossStatuesPatternBehavior.cs` 是按 `TimedAttacks`/`ConstantAttacks` 排队的状态机
  （`Idle/MovingToStartingPosition/InProgress/Ending`），死亡时 `ForceStopBulletScript()` + `OnStatueDeath()`；
  这些都在主机跑，客机不跑。

## 3. 现状核对：已同步 / 未同步

已同步（不要重复建设）：
- 石像子弹：弹丸通道（含 `IsStatueRootBank` 分支）。
- 石像子件（身体/dust/ghost/impact/`landVfx`/`attackVfx`）：`BossChildrenWire`（0xAD），
  见 `src/EtgMultiplayerBossChildren.cs:150-158`（`BossChildSources` 跟随 `statue.landVfx`/`statue.attackVfx`
  身份而不是层级）与 `:167-172` 的 `$etgm-statue/land-vfx/`、`$etgm-statue/attack-vfx/` 前缀。
  当前运行时客机侧确有镜像行：`EtgmBossChild_51..54_*`（`ak_statue_dust_*`、`ghost_intro_*`、
  `boss_statue_impact_008/009`，`active:true`）。
  已存缺陷（历史审计 `docs/OMP五项调查主审_2026-10-03.md:21-27`，仍待修）：`src/EtgMultiplayerBossChildren.cs:358`
  的 `packet[6] == children.parts.Count` 门（实测主机 2 / 客机 4）会整包拒绝 —— 必须按部件身份修，禁止用
  "取交集/忽略残缺"糊过去。
- 敌人"眼睛激光"这一类**枪管激光瞄准线**有独立通道：`src/EtgMultiplayerEnemyLaserSights.cs`
  （patch `Gun.HandleAimRotation` 与 `LaserSightController.UpdateCountdown/ResetCountdown`，客机只建
  `tk2dTiledSprite`，注释 `:233-235` 明确"不带 LaserSightController/动画/弹丸/刚体/伤害回调"）。
  该通道**不覆盖**雕像的命名 VFX/变身爆发 —— 两条不要混为一谈。

未同步（本票要补的网络路径）：
- 上表 #1、#2、#4（+ #5）。`src/` 全域对 `VfxController`、`transformVfx`、`kaliExplosionVfx`、
  `kaliFireworkdsVfx`、`EyeTrailVFX`、`MuzzleFlash` 的引用数 = 0（grep 证据）。
- 现有"原生 VFX 捕获"钩子**只服务爆炸**、不是通用 VFX 通道：`src/EtgMultiplayerNativeExplosionCapture.cs`
  patch `SpawnManager.SpawnVFX(GameObject, Vector3, Quaternion)` 的 postfix
  `NativeExplosionSpawnPostfix` + `SpawnManager.Despawn(GameObject)` 的 prefix，作用域由
  `ExplodeOnDeath.Trigger` 的 prefix/finalizer + 迭代器包装（`ScopeNativeExplosion`）限定；
  客机回放 `src/EtgMultiplayerEnemyExplosionVisuals.cs:149`。**不要**把它放宽成全局 SpawnVFX 捕获
  （会抓到所有生成物，且池化对象的销毁时序不可控）。

## 4. 缺失的网络路径（精确到行）

一条新视觉观测要从主机走到客机，需要同时存在 7 个落点（`BeholsterCharge` 0xB2 的现成清单）：

1. `src/EtgMultiplayerMod.cs:1156` 附近：`try { InstallXxxHooks(h); } catch (Exception e) { LogBoth(...); }`
2. `src/EtgMultiplayerMod.cs:1509` 附近（战斗 tick）：`TickXxx(dt);`
3. `src/EtgMultiplayerMod.cs:3816` 附近（清理）：`ClearXxx();`
4. `src/EtgMultiplayerMod.cs:4631`：`IsBudgetExemptDatagram` 白名单
5. `src/EtgMultiplayerMod.cs:5092`：dispatch `else if (type == XxxWire.Message) { if (IsClient) HandleXxx(data); }`
6. `src/EtgMultiplayerMod.cs:5286`：校验 `case XxxWire.Message: return XxxWire.Valid(data, ProtocolRevision);`
7. `src/EtgMultiplayerWorld.cs:334`：world 允许列表 **+** `src/EtgMultiplayerTransportPolicy.cs:325` 起
   追加 `Row(0xB6, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited)`。

字节占用现状（避免撞号）：0xB5 已是 `EnemyExplosionWire`（策略行在 `src/EtgMultiplayerTransportPolicy.cs:325`），
0xB2 是 `BeholsterChargeWire`；**0xB6 空闲**，可直接用。

## 5. 建议的最小修复 B1（高置信度，复用 0xB2 形态）

**只在主机捕获，客机只渲染**，完整复制 `src/EtgMultiplayerBeholsterCharge.cs` 的结构（该类 312 行，
已含全部防守：所有者上限、序列号丢旧、过期回收、资源拒绝计数、Actor 变更重建视图）。

主机捕获（新增 `InstallStatueVfxHooks(Harmony)`）：
- postfix `decompiled/VfxController.cs` 的
  `public void PlayVfx(string name, Vector2? sourceNormal = null, Vector2? sourceVelocity = null)`：
  - 主机门：`plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || !plugin.CanCreateEnemyDummies() || __instance == null` → return；
  - 所有者 = 命名池所在**雕像**：`Transform anchor = __instance.GetVfx(name)?.effects[0].effects[0].effect`（或
    `namedVFXPool.anchorTransform`）→ `anchor.GetComponentInParent<BossStatueController>()?.aiActor` →
    `plugin.TryFindEnemyActor(actor, out id)`；拿不到 anchor（`SpawnAtPosition` 分支，落在控制器中心）时
    记 `id = 0` 的"控制器级"所有者，并在日志里明写"per-statue attribution unavailable"。
  - 记录 `name`（用于 `StopVfx` 对应）与池引用。
- 采样（`SampleStatueVfx(id, owner, edge)`）：每 `SampleInterval = 0.05f`；
  `owner.pool.ForEach(go => go.GetComponentsInChildren<tk2dSprite>(true))`，逐 sprite 记录
  `Id / Collection = BossChildrenWire.Key(sprite.Collection.name) / Frame = sprite.spriteId / Flags(FlipX|FlipY|IsPerpendicular) /
  X,Y,Z / Angle = transform.eulerAngles.z / ScaleX,Y = lossyScale / Height = HeightOffGround / RGBA = sprite.color`；
  跳过 `sprite == null || !sprite.gameObject.activeInHierarchy || sprite.renderer == null || !sprite.renderer.enabled ||
  sprite.Collection == null || spriteId ∉ [0, 65535]`。`sprites.Count == 0 && now - visibleAt > EndReplayFor` 时停发。
- 生命期：`VfxController.StopVfx(name)`（内部 `DestroyAll`）与 `OnDestroy`（`decompiled/VfxController.cs:9-17`）
  之后池内不再有保留对象 ⇒ 采样自然出 0 ⇒ 客机停止回放；另外在 `ClearStatueVfx()`（房间/楼层切换）里彻底清。

客机回放（`HandleStatueVfx` → `Replay` → `DrawStatueVfx`）：
- 门与 `EtgMultiplayerBeholsterCharge.TickBeholsterCharge` 的客机分支**逐条相同**：
  `!IsEnemyTombstoned(id) && Fresh(at, now) && enemyStates.TryGetValue(id, out state) && state.floor == myFloor &&
  state.visible && state.actor != null && state.actor.gameObject.activeInHierarchy && !state.actor.IsGone &&
  state.actor.healthHaver != null && !state.actor.healthHaver.IsDead`，否则 `DestroyStatueVfxView(id)`。
  （`state.visible` + `IsGone` 两道闸是 0xAD 那套"客机镜像安静时被整只丢掉"的老坑，别再删。）
- 模板解析：优先用客机娃娃自己的同名对象（客机确有 `BossStatues(Clone)`，见 §10；
  `src/EtgMultiplayerEnemyResources.cs:18-29` 已在用它解析石像部件 ⇒ 根控制器在客机存在）。形状校验照抄
  `GetChargeTemplate` 的严格式：池形状必须恰好 1 个 `tk2dSprite`（`GetComponentsInChildren<tk2dBaseSprite>(true)` 长度==1），
  集合必须以 `BossChildrenWire.Key(name)` 命中；不满足就把该视图标 `invalid` 并**只记一次日志**
  （`"Statue vfx resource rejected enemy=" + id`），绝不猜、不兜底。
- 渲染：新建裸 `tk2dSprite`（`new GameObject("EtgmStatueVfx_" + id + "_" + part.Id)`，层沿用模板，`useOverrideMaterial`
  与 `sharedMaterial` 照抄，`ignoresTiltworldDepth = true`），逐帧 `SetSprite/position/rotation(0,0,Angle)/localScale(ScaleX,ScaleY,1)/
  HeightOffGround/FlipX/FlipY/IsPerpendicular/color = new Color32(R,G,B,A)/UpdateZDepthAttached(Z + Height, Y, IsPerpendicular)`，
  再 `renderer.enabled = true`。**不要** `vfxPool.SpawnAtLocalPosition(...)` —— 那会在客机启动原生池
  （可能带碰撞/粒子/生命周期副作用），与 `EtgMultiplayerBeholsterCharge` 的既有约定相反。
- 定义拒绝：`definition.physicsEngine == Physics2D && definition.colliderType == Box` 的帧一律不画
  （同 `ChargeCreatesCollider`）。

报文：新建 `src/EtgMultiplayerStatueVfxWire.cs`，**逐字段照抄** `src/EtgMultiplayerBeholsterChargeWire.cs`
（`Message = 0xB6; HeaderSize = 16; RecordSize = 44; MaxSprites = 16; MaxOwners = 32; SampleInterval = 0.05f;
StaleAfter = 0.35f; EndReplayFor = 0.75f`），记录里的 `Kind` 复用为
`1 = VfxController 命名池 / 2 = 雕像变身爆发（transformVfx+kali 爆炸）/ 3 = 枪口闪光`。

## 6. 与 path A 的关系

- path A（出场红眼，`docs/statue-eye-glow-repair-design-20261004.md`）与本文 B1 共用同一套"池观测 + 裸 sprite 回放"
  骨架与同样的 7 个落点（`0xB6` 这一格谁先用谁占，另一个顺延 `0xB7`）。
- **不要**把两者合并成一个"石像视觉"包：A 是房间 intro 池（`BossStatuesIntroDoer.eyeVfx`，`keepReferences: true`），
  B 是战斗期的三条发射路径，生命周期、失败模式、验收观测都不同。

## 7. 客户端只做视觉：安全边界

- 客机**不** hook 这些生成路径的执行体（`VfxController.PlayVfx` 的 postfix 在客机直接 return，见 §5 主机门）、
  **不**调用 `PlayVfx/SpawnVfx/SpawnAtLocalPosition`、**不**给雕像娃娃补任何 `AIActor` 行为/契约/伤害。
- 客机不新增 `LaserSightController`、`BeamController`、`BulletScriptSource`、`Projectile` 之一（与
  `src/EtgMultiplayerEnemyLaserSights.cs:233-235` 的既有边界一致）。
- 新增对象只挂 `tk2dSprite`，随视图销毁（房间切换/实体退役）一起 `Destroy`，不注册进任何原生池/管理器。

## 8. 验收观测（双端实跑，缺一不可）

主机（A）日志：
- `STATUEVFX emit id=<n> kind=<k> name=<name> sprites=<c> seq=<s>`（每序列一行，计数有界）；
- 资源异常 `Statue vfx resource rejected ...` 出现次数必须为 0（>0 即说明模板/资源键不匹配，先修资源再谈视觉）。

客机（B）日志：
- `STATUEVFX draw id=<n> sprites=<c> seq=<s>` 与主机同刻、同 `id`、同 `c`；
- 反例守卫：`IsEnemyTombstoned` / `state.visible` / `IsGone` 任一门命中时必须是"销毁视图"，日志里 `destroy` 计数与之一致。

画面（R1：运行中随机时刻四窗口截图）：
- 同一时刻四端画面里，雕像前摇闪光/变身爆发的位置与形态对得上（逐端裁剪到雕像区域比对，不只看整屏）；
- 客机无任何新增伤害/AI 行为（雕像不追人、不掉血、不生成子弹）。

收敛（R3 同时读卡顿）：
- 房间清理后客机 `EtgmStatueVfx_*` 对象计数 = 0（用现有场景扫描/探针打印）；
- 跑完读 `stutter-summary.csv`，`p95` 不得因本改动跨过 50ms 告警线。

## 9. 风险与未知（必须实测钉死，不许当已知）

1. **哪一条才是用户说的"激光"**：本报告给的是三个候选（§2 #1/#2/#4）。当前运行时转储
   `build/real-play-20261004-191628-698` 里 `statue-attack-reference` 采样帧全为 `active:false`，
   即这一轮**没有捕捉到眼睛发光/发射的那一瞬** ⇒ 生产点判定是代码级 [INFERENCE]，不是实测。
   最小验证：在一次石像战里按 `0.1s` 打点 dump `VfxController.GetVfx(*)` 各池的 `ForEach` 对象数与
   `BossStatueController.FakeFireVFX` 是否被调用（Harmony 计数，不打日志行）。
2. **客机 `VfxController.OtherVfx` 是否同名同形**：客机有 `BossStatues(Clone)`（§10），但"有根对象"≠"序列化列表完好"。
   需在客机打一次 `OtherVfx.Count` + 名字列表；缺失就退化为"按 `(Collection, Frame)` 建裸 sprite"
   （仍可行，因为记录自带集合键与帧号；只是模板形状校验要按集合回退）。
3. **粒子型 VFX 无法用 sprite 复刻**：若某条是纯 `ParticleSystem`，形状校验会失败 ⇒ 该条标 unsupported 并在
   报告里留白，不要用体色/材质近似冒充（这正是历史上"体色冒充红眼"错误的翻版）。
4. **`EyeTrailVFX` 是 TrailRenderer**：裸 sprite 复刻不了拖尾；B1 先只覆盖 sprite 类，Trail 单列一个后续票
   （或客机在雕像上克隆同 prefab 的 TrailRenderer 并逐帧喂采样点，但那要另做资源校验）。
5. **`keepReferences: true` 的池是"直到 `DestroyAll` 都不消失"**：采样期必须以 `activeInHierarchy`/`enabled` 判定
   当前是否在播，否则会在效果早已结束时继续发帧（0xAD/0xB2 都有同类守卫，照抄）。
6. **0xB6 兼容性**：未升级的客户端收到未知 opcode 会被 `IsBudgetExemptDatagram`/校验拒掉并计数
   （`src/EtgMultiplayerMod.cs:4631`、`:5286`）；这属于既有版本策略，不要为兼容去放宽白名单。

## 10. 当前运行时证据 vs 旧证据（明确区分）

**当前运行时**（`build/real-play-20261004-191628-698`，本轮五层实跑）：
- A：雕像实体路径 `_Rooms/Room_BossStatuesRoom01/BossStatues(Clone)/AK47`（另有 `/Shotgun` 及
  `uzi_statue_dust_*`、`eagle_statue_dust_*` ⇒ 四具为 AK47 / Shotgun / Uzi / Eagle），材质 `boss statue emissiveness`，
  shader `Brave/LitTk2dCustomFalloffTiltedCutoutEmissive`，纹理 `atlas0`。
- A：`kind:"statue-eye-resource"` 池存在但空闲（`VFX_BossStatue_EyeIntro` / `statue_eye_intro_vfx_001`）；
  `kind:"statue-land-reference"` 在战斗帧 `active:true`；`kind:"statue-attack-reference"` 采样帧 `active:false`。
- B：`BossStatues(Clone)` 存在（`B/realplay.log:3341` `FULLRUN intro name=BossStatues(Clone) actor=False enabled=True active=True boundToRoom=True`），
  雕像子件镜像行 `EtgmBossChild_51..54_*` 全 `active:true`；**没有任何 eye/attack/trail VFX 行**。
- B：`realplay.log:3342-3344` 有 `boss-presentation id=51..54 floor=4`（四具雕像都作为 boss 表现体在客机登记）。
- 探针限制：`tests/RealPlayEnemyVisuals.cs:137` 的 `if (role != "A")` 之后才是雕像引用采样
  （`:133-134` `statue.attackVfx == null ? null : statue.attackVfx.sprite, "statue-attack-reference"`）
  ⇒ **当前探针对石像引用只采主机**，客机侧"有没有同名引用"从未被记录过。这是 §9.2 必须补的原因。

**旧证据（不得当成本轮结论，只能当线索）**：
- `run=20260923-031012-507`（paritysweep）的客户端 `BossStatuesDummy` 条目 `active=0 / sprite=-`（整具不可见），
  见 `src/EtgMultiplayerProtocol.cs:423-429` 注释与 `src/EtgMultiplayerMod.cs:2267-2271`；本轮 B 端已经能看到
  娃娃与子件，说明那条"整具不可见"已被修掉，**不能再拿它解释本票**。
- `docs/OMP五项调查主审_2026-10-03.md:21-27` 的用户截图（17:41:09.956 蓝 VFX、17:41:27.970 红色弹幕 + 白闪）
  是**旧一轮**的失败证据，与"眼睛激光"不是同一帧；本票不要用它们做完成判据。
- `docs/入房调用链与隔离阻断_2026-10-02.md:109-111` 记的"2 部件 / 4 部件"计数差是**现状缺陷清单**，
  与 VfxController 路径无关，但同一场战斗会同时暴露；修 0xAD 门时不要顺手动 VFX 路径。

## 11. 与本票相关的只读定论（一句话版）

- 眼激光 = 主机私有的**池化/瞬时 VFX**（最可能是 `VfxController.PlayVfx(AttackVfx)`，因 `keepReferences: true` 可观测），
  客机缺失的原因是**通道不存在**，不是通道丢包；
- 修复形态照抄 `BeholsterCharge`（0xB2）：主机后置钩子 + 保留池采样 + 新报文 0xB6 + 客机裸 sprite 回放；
- 一切"客机自己跑原生"的方案（跑 `BossStatuesPatternBehavior`/`PlayVfx`）都在禁区，因为它会带出攻击 AI 与伤害；
- 判据是双端日志 + R1 四窗口同刻画面 + 清理后对象数为 0 三项同时成立。
