# #93 高级枪龙 Advanced Dragun —— 定位 + 计划/PREREG（定稿，epoch 4）

票面：高级枪龙 Advanced Dragun：幼龙合体、金化换体与独立死亡。
sisyphus 细化范围（最高优先）：**客机侧同伴环绕体（`PlayerOrbital`）复制体**
① 客机不得因复制体拆除而崩溃（历史 `PlayerOrbital.OnDestroy` NullReferenceException 会让整窗被拒）
② 幼龙合体、金化换体、独立死亡的客户端表现要与主机原生行为一致；**不得减少特效/不得隐藏效果**。

写者：`hephaestus-93-a3`（#93 attempt a3，单写入者）；worktree `.claude/worktrees/93-a3`，branch `wt/93-a3`。

## 0. 基线与源码身份

- **base = `de8a41ccd0db3ae606a7c2310bee6e102eaed8da`（epoch 4）**。
- base 变更史与理由（Plan 第⑥项要求写清）：
  - `a6b820f` → `62a41bc`：main ff 合入 #84 旁支 WIP（20 个 src 文件）。**用户授权的内容合并，不等于 #84 验收、不关闭 #84**；本线只读这些文件，不改（`Bosses/BossDeath/World/Goop*/Meduzi*/Projectiles*/TransportPolicy/AuthoredAudio*/BeholsterCharge` 现为 main 正式内容）。
  - `62a41bc` → `34d2ad1`：main 补 `build_and_run.ps1` 的 AnimationModule 引用（构建所需）。
  - `34d2ad1` → `9f6ab46`：#85 的 3 个测试/文档文件（`tests/RealPlayBossPresentationAmmocondaCase.cs`、`tests/analyze_ammoconda_receipts.py`、`docs/current/issue85-bashellisk-native-prereg.md`）。与本票无交集。
  - `9f6ab46` → `850a29a` → `de8a41c`：docs-only（#85 PREREG 定稿、候选身份修订），不进编译、不改本票 patch 内容。
- 源码身份口径（sisyphus 2026-10 观察：同一份 src 两次构建 DLL 字节数相同但 sha256 不同 ⇒ **构建不可复现**）：候选身份只写"本次构建事实" = **构建时刻 + HEAD + rsp sha 三元组**，不写"同一候选 SHA256"，不声称可复现。
- patchHash 口径：`git diff --binary --output=<f> de8a41ccd0db3ae606a7c2310bee6e102eaed8da..HEAD -- src tests` 的 sha256，逐字节；docs 不计入。
- **基线声明（必须随证据一起读）**：本次基线含**未验收 #84 WIP**（#84 票仍 open、不写票面）。若 #84 日后被判失败，本票依赖它的证据可能作废。
- **rebaseline 复核（a6b820f→de8a41c，逐个落点文件）**：被改动的只有
  `src/EtgMultiplayerBossDeath.cs`（+76，Meduzi 客户端死亡重放分支）、`src/EtgMultiplayerMod.cs`（+20/−4，Meduzi 钩子/消息接线）、
  `src/EtgMultiplayerWorld.cs`（148 行重排，`BuildEnemyRemovalPacket` 的 flags 语义未变）。
  `Companions/EnemyResources/BossChildren/Protocol/CompanionAdmission/TombstoneLedger/BossChildrenWire` 与
  `tests/RealPlayBossPresentationAdvancedDragun.cs`、`tests/analyze_advanced_dragun.py`、`tests/fixtures/boss-presentation/advanced-dragun/cases.json`、
  共享 runner（`tests/run_real_play_probe.ps1`、`tests/RealPlayProbe.cs`、`tests/RealPlayProjectileInstanceArena.cs`）**均未被 #84 改动**。
  `HasManualDeathShow` 仍是同一张 10 类型白名单（仍不含高级体）、`BossShowDeadlineSeconds=6` 未变 ⇒ **语义未变，只是行号位移**。
- **行号复核表（对 de8a41c 重新逐条验证；本文正文已用新行号）**：
  `Companions`：`BuildCompanionProxy` 1956 / `Instantiate` 1964 / destroy 循环 1992 / `CompanionProxy` 423 / `EnsureCompanionHoverHooks` 872 / `DriveCompanionOrbital` 2296；
  `EnemyResources`：`EnemyResourceIdentity` 68 / `ResolveEnemyResourcePrefab` 82 / `ResolveAdvancedDragunPrefab` 102；
  `BossChildren`：`HasMirroredBossChildren` 59 / `HasStreamedBossDeath` 84（改前 73-77）；`BossDeath`：`HasManualDeathShow` 32；
  `Mod.cs`：`ActorIsCompanion` 判据 2277 / 复制体冻结循环 2486-2500 / `TryRetireCompanionEnemy` 3267 / `RetainBossChildrenForDeath` 3304 / 静默退役读取 3781-3783 / `ReplayBossDeathShow` 3807 / 身份判空 2315-2316；
  `World.cs`：`BuildEnemyRemovalPacket` 888 / 静默退役 898 / `DeathFlagsStreamedBoss` 908 / `TryRetireCompanionEnemy` 调用 1061；
  `CompanionAdmission`：14 / 53 / 153-161；`TombstoneLedger`：19；`BossChildrenWire`：12。
- 冻结期：可写代码与 PREREG，**不编译、不跑原生**，直到 sisyphus 解冻。

## 1. 定位结论（只依据 `decompiled/` + main `src/**` + 票面；不引用旧 issue93 文档/旧候选/旧 worktree）

### 链 ① 客机复制体拆除 → `PlayerOrbital.OnDestroy` NRE（崩溃根因）

- 客机建环绕体复制体：`src/EtgMultiplayerCompanions.cs` 的 `BuildCompanionProxy`（kind=2）里
  `UnityEngine.Object.Instantiate(prefab)`（`src/EtgMultiplayerCompanions.cs:1956/:1964`），**然后 `UnityEngine.Object.Destroy(behaviour)`
  掉除 `tk2dBaseSprite`/`tk2dSpriteAnimator`/`SpeculativeRigidbody` 外的每个 MonoBehaviour**（`src/EtgMultiplayerCompanions.cs:1992`），
  其中就包含原生 `PlayerOrbital`。
- `PlayerOrbital.Initialize(PlayerController)` 是 `m_owner` 的**唯一赋值点**（`decompiled/PlayerOrbital.cs:127-152`）；
  客机接收端没有 `PlayerController`，也从不调用 `PlayerOrbitalItem.CreateOrbital`/`Initialize`
  （`decompiled/PlayerOrbitalItem.cs:36-46`），客机复制体只走 `Instantiate`（`src/EtgMultiplayerCompanions.cs:1964`）⇒ 复制体的 `m_owner == null`。
- 原生 `OnDestroy`（`decompiled/PlayerOrbital.cs:327-337`）**无条件解引用 `m_owner`**：
  `for (…m_owner.orbitals.Count…)`，随后 `m_owner.orbitals.Remove(this)` ⇒ 拆除复制体必抛 NullReferenceException，
  整窗被拒绝。**这正是 sisyphus 点名的历史失败。**
- 真机路径不受影响：`DecoupleBabyDragun`（`decompiled/PlayerOrbital.cs:180-194`）先 `orbitals.Remove`、`Destroy(this)`，
  owner 全程非空；原生 `OnDestroy` 体内**没有** `base.OnDestroy()`，被跳过的只有 tier 序号回填与自我摘除。

### 链 ② 幼龙合体（Baby Dragun merge）

- 原生转换点：`DraGunController.Update` 在近死阶段 `FindObjectOfType<BabyDragunController>()` 后
  `BecomeEnemy(this)`（`decompiled/DraGunController.cs:249-263`）。
- `BabyDragunController.BecomeEnemy(DraGunController)`（`decompiled/BabyDragunController.cs:205-234`）：
  `GetComponent<PlayerOrbital>().DecoupleBabyDragun()`（→ `PlayerOrbital.cs:180-194`：`SourceItem.DecoupleOrbital()`、
  `m_owner.RemovePassiveItem`、`orbitals.Remove`、`Destroy(this)`）、`m_srb.CollideWithOthers=false`、`IsEnemy=true`、
  `EnemyTargetPos`、`Parent = FindObjectOfType<DraGunController>()`、`ParentHeart = Parent.GetComponentsInChildren<AutoAimTarget>(true)[0]`、
  `HeightOffGround += 1`、`m_bulletBank = GetComponent<AIBulletBank>()`、`ActorName = Parent.aiActor.GetActorName()`、
  `m_bulletBank.enabled = true`、`m_behaviorSpeculator = GetComponent<BehaviorSpeculator>()`、`.enabled = true`、`AttackCooldown = 5f`。
- `BabyDragunController` 本身是 **MonoBehaviour**（`decompiled/BabyDragunController.cs:6`），没有 `AIActor` 字段：
  它是否挂在带 `AIActor` 的对象上，离线无法从源码断言（**探测 P1**）。
- 产品侧现状：幼龙作为 companion 被 `CompanionAdmission.ActorIsCompanion` 挡在 `enemyStates` 之外
  （`src/EtgMultiplayerMod.cs:2277` 一带 `if (CompanionAdmission.ActorIsCompanion(actor)) { …; return; }`），
  转换后**没有任何登记点** ⇒ 主机不广播、客机永远不会给合体后的幼龙建复制体（票面第二条的缺口）。
- 客机可见的只有"环绕体复制体"（kind=2），而它在 `DecoupleBabyDragun` 拆除时会踩链 ①。

### 链 ③ 金化换体（Gold swap）

- 触发：`DraGunNearDeathBehavior`/`DraGunController.MaybeConvertToGold()`（`decompiled/DraGunController.cs:407-415`）
  → `StartCoroutine(ConvertToGold())`（`:474-524`），关键拍：
  `IsVulnerable=false`、`PlayVfx("heart_heal")`、镜头 Override（`:476-485`）→ 等 3s、`InterruptAndDisable`、
  `DestroyAllEnemyProjectiles`×2（`:486-490`）→ 杀刀（`:491-498`）→ `ToggleRenderers(false)`、`head.OverrideDesiredPosition`、
  `SwitchToDragunTwo`、`StopVfx`（`:499-505`）→ **`AIActor.Spawn(AdvancedDraGunPrefab, specRigidbody.UnitBottomLeft, ParentRoom, false, Default, autoEngage:false)`（`:506`）** →
  位置 + `specRigidbody.Reinitialize()`（`:507-508`）→ **`healthHaver.EndBossState(false)`（`:509`）** →
  **`Object.Destroy(base.gameObject)`（`:510`，旧体销毁，不是战死）** → `ShowCoreUI`、`ObjectVisibilityManager.ChangeToVisibility(CURRENT)`（`:511-513`）→
  `GenericIntroDoer.TriggerSequence(BestActivePlayer)`（`:514`）→ `DragunCracktonMap.PreGold()`（`:515`）→ 销毁幼龙对象（`:516-523`）。
- `AdvancedDraGunPrefab` 是**普通枪龙预制体上的公开字段**（`decompiled/DraGunController.cs:29`），
  高级体不是独立 `EnemyDatabase` 条目 ⇒ `EnemyResourceIdentity`（`src/EtgMultiplayerEnemyResources.cs:68`）对它返回 null，
  主机注册点直接 return（`src/EtgMultiplayerMod.cs:2315-2316`）⇒ 客机从来没有高级体复制体（票面第三条的缺口）。
- 高级体入场：`AdvancedDraGunIntroDoer`（`decompiled/AdvancedDraGunIntroDoer.cs:7`）在 `StartIntro` 里调
  `DragunCracktonMap.ConvertToGold()`（`:74-81`），`DragunCracktonMap` 管房间环境色 2s + 裂纹 3.83s（`decompiled/DragunCracktonMap.cs:87-154`）。

### 链 ④ 独立死亡（Advanced death）

- 高级体自带 `AdvancedDraGunDeathController`（`decompiled/AdvancedDraGunDeathController.cs`）：`Awake` 找 `"RoarDummy"`（`:39`），
  `Start` 设 `ManualDeathHandling = true`、`OnPreDeath += OnBossDeath`、`OverrideKillCamTime = 16.5f`；演出含输入锁、
  `HideCoreUI("dragun")`、`ToggleLowerPanels(false)`、`FadeToColor`、RoarDummy `death`、`PlayVfx("roar_shake")`、
  双臂 `DraGunLeftAdvancedDeath`/`DraGunRightAdvancedDeath` + `predeath`、头 `predeath`、`dragun_gold_death_body_001`、
  手部爆炸、`fingerDebris`/`neckDebris`、镜头恢复、`ExtendDeathBridge`、`DeathAnimationComplete`。
- 产品侧两条死亡通道都把它挡在外面（**离线可证**）：
  - 手动演出白名单 `HasManualDeathShow`（`src/EtgMultiplayerBossDeath.cs:32-49`）按类型名枚举 10 个 `*DeathController`，
    **不含 `AdvancedDraGunDeathController`**。
  - 流式死亡资格 `HasStreamedBossDeath`（`src/EtgMultiplayerBossChildren.cs:84`，改前 73-77）要求 `DraGunDeathController` **且** `DragunCracktonMap`，
    高级体只有后者。
  - 子件镜像白名单 `HasMirroredBossChildren`（`src/EtgMultiplayerBossChildren.cs:59`）含 `DraGunIntroDoer`，
    **不含 `AdvancedDraGunIntroDoer`** ⇒ 高级体的 RoarDummy/双臂/头/IntroDummy 从不进 0xAD。
- 为什么**不能**把高级体塞进 `HasManualDeathShow`：客机复制体的所有 MonoBehaviour 都被禁用/销毁
  （`src/EtgMultiplayerMod.cs:2486-2500` 逐组件 `enabled=false`），`AdvancedDraGunDeathController.OnBossDeath` 的
  协程要在禁用动画器上 `while (…IsPlaying("death"))` 等帧，会一直挂到 `BossShowDeadlineSeconds`（6s）看门狗，
  结果是"什么都没有的 6 秒 + 收尸"。**这条通道对本票是死路**。
- 正确通道 = 既有 **DV（0x02 + 0xAD 子件镜像 + 0xAF 死亡视图/退休）**：主机死亡清扫
  （`src/EtgMultiplayerMod.cs:3300-3326` 的 `dead` 分支）调 `RetainBossChildrenForDeath(id, actor, false)`（`:3304`）→
  `src/EtgMultiplayerWorld.cs:888-908` 的移除 flags 置 `DeathFlagsStreamedBoss`（`:908`）→ 客机
  `src/EtgMultiplayerMod.cs:3807` `if (!streamedDeath && (flags & DeathFlagsBoss) != 0) ReplayBossDeathShow(st);` 被流式分支接管。

## 2. 六项必需

### ① 允许路径（可读/可写/可运行）

- 只读：`decompiled/**`（本地，不入库）、main `src/**`、`docs/current/**`、`tests/**`（除本票写域）。
- 可写：**仅**第 ② 项列出的路径。
- 可运行：离线只读检查（grep/读文件/git 只读命令/**不编译**）；原生窗口只在 main 线由 sisyphus 安排（G1/G2），
  本线不启动游戏、不部署、不 push、不碰 Gitea。
- 共享写点：`src/EtgMultiplayerMod.cs` 有**本票独占令牌**（见 ②），令牌不空转，早报 patchHash。

### ② write_files（本轮已写入 = 已批准项；标 ★ 的为**新申请**）

1. `src/EtgMultiplayerCompanions.cs`：新增 `EnsureCompanionReplicaHooks()`（惰性 Harmony 安装，跟随 `EnsureCompanionHoverHooks` 的既有模式，**不改 `EtgMultiplayerMod.cs` 的安装入口**）、
   `CompanionOrbitalDestroyPrefix`（`Owner == null` 才跳过原生 `OnDestroy` 体）、`CompanionBabyBecomeEnemyPrefix/Postfix`、
   `RegisterConvertedBabyEnemy`（主机侧把转换后的幼龙登记进 `enemyStates`，与 `OnEnemyEnabled` 注册块同字段）。
2. `src/EtgMultiplayerEnemyResources.cs`：新增 `AdvancedDragunResourcePrefix = "etgm-dragun-advanced"`、
   `OrbitalItemResourcePrefix = "etgm-orbital-item:"`、`IsAdvancedDragunActor`、`ResolveAdvancedDragunPrefab`（场上普通枪龙的公开字段优先，
   `EnemyDatabase.Entries` 兜底，带缓存/计数/限次日志）、`ResolveOrbitalItemPrefab(itemId)`、
   `MarkReplacedDragunBodiesSilentRetired`；`EnemyResourceIdentity`/`ResolveEnemyResourcePrefab` 接入两条新身份。
3. `src/EtgMultiplayerBossChildren.cs`：`HasMirroredBossChildren` 增 `AdvancedDraGunIntroDoer`；`HasStreamedBossDeath` 改为
   "有 `DragunCracktonMap` + 有本族死亡控制器（`DraGunDeathController` 或 `AdvancedDraGunDeathController`）"；保留日志加 `advanced=` 字段。
4. `src/EtgMultiplayerMod.cs`：**仅 2 行**（`OnEnemyEnabled` 身份判空之后）：
   `if (IsAdvancedDragunActor(actor)) MarkReplacedDragunBodiesSilentRetired(actor);` —— 让被 `ConvertToGold` 销毁的旧体走静默退役，
   客机不把它当尸体。独占令牌归我，合并前其他 lane 不得改该文件。
5. `tests/RealPlayBossPresentationAdvancedDragun.cs`（本票测试）：删掉 5 条已闭合缺口声明（swap/children/death/baby/baby-proxy/orbital-proxy），
   把"客机高级体子件 == 0"翻成 `> 0`，把死亡视图从"缺口旁路"改成硬断言，新增客机合体复制体观测格
   `mergeReplicaSeen`（读产品 `enemyStates` 里带 `BabyDragunController` 的 actor）。**零阈值放宽**（只收紧）。
6. `docs/current/issue93-advanced-dragun-prereg.md`（本文件）+ 收尾的证据报告文档。
7. **（sisyphus 已批准 ★7）** `tests/analyze_advanced_dragun.py`：`REQUIRED_GAPS` 现在**要求**缺口声明存在
   （`REQUIRED_GAPS = (GAP_BABY, GAP_CHILDREN, GAP_DEATH, GAP_INTRO, GAP_ORBITAL_PROXY)`，:40），
   产品闭合后会让分析器报 "uncovered omits …"。需要：`REQUIRED_GAPS` 收缩为 `(GAP_INTRO,)`（入场回放仍未做，属全局边界），
   并把 :122/:154/:190 三处 `… or gap_declared(...)` 旁路改成硬判据。**只收紧，不放宽**。
8. **（sisyphus 已批准 ★8）** `tests/fixtures/boss-presentation/advanced-dragun/cases.json`：`client_rules` 文案与 `uncovered_when_absent` 里已闭合缺口条目同步
   （:74/:149/:211-216）。**goldens 本轮不是"不改"，而是受控修改**（口径见 §11、逐条证据见 §8）：
   只删四条已闭合缺口声明、新增 `forbidden-closed-gap` 负控、把 `pass` 标 SYNTHETIC(not-a-run)；**观测值零改动**。

### ③ watch_files（默认只读观察，被改动即报 sisyphus 并停手；**goldens 本轮为受控修改，见 §11**）

`src/EtgMultiplayerBossDeath.cs`、`src/EtgMultiplayerWorld.cs`、`src/EtgMultiplayerProtocol.cs`、`src/EtgMultiplayerCompanionAdmission.cs`、
`src/EtgMultiplayerTombstoneLedger.cs`、`src/EtgMultiplayerBosses.cs`、`tests/test_boss_presentation_advanced_dragun_native.ps1`（**wrapper，未批准不改**）、
`tests/fixtures/boss-presentation/advanced-dragun/golden/**`（**本条例外：受控修改** —— 删四条已闭合缺口声明 + 加 `forbidden-closed-gap` 负控 + `pass` 标 SYNTHETIC，
观测值零改动，批准口径见 §11、逐条证据见 §8；其余 golden 内容与其它 watch 文件仍是只读）、`build_and_run.ps1`。

### ④ 验收映射（票面每条 → 具体检查/观测）

| 票面/细化条目 | 产品改动 | 具体检查/观测（原生窗口） |
| --- | --- | --- |
| ① 客机不因复制体拆除崩溃 | Companions: `CompanionOrbitalDestroyPrefix` | 客机 `player.log` 无 `NullReferenceException at PlayerOrbital.OnDestroy`；出现 `COMPANION: replica orbital … has no owner; native OnDestroy skipped`（每局最多 3 条）；窗口退出码 0 且 case 收据非 `FAIL_HARNESS` |
| ② 幼龙合体：客机表现与主机一致 | Companions: `BecomeEnemy` 前后缀 + `RegisterConvertedBabyEnemy`；EnemyResources: `etgm-orbital-item:` 身份与解析 | 主机 `BP93-BABY: converted baby registered id=… identity=…`；客机 `enemyStates` 出现带 `BabyDragunController` 的复制体（`mergeReplicaSeen=1`）；主机原生格 `converted=1 / isEnemy=1 / bulletBankEnabled / behaviorEnabled / parentIsBoss / parentHeartBound` 同时成立 |
| ③ 金化换体：客机出现高级体、旧体不是尸体 | EnemyResources: `etgm-dragun-advanced` 身份 + `MarkReplacedDragunBodiesSilentRetired`；Mod.cs 2 行 | 客机 `bpAdClientAdvancedSpawnObserved=1` 且 `newReplicaFrames>0`；`oldReplicaRemoved=1`；客机 `deathShowSeen` 不因旧体移除而 +1；主机 `BP93-GOLD: replaced dragun body marked silent retire ids=N` |
| ④ 独立死亡：客机得到死亡视图与子件镜像保留/退休 | BossChildren: `HasMirroredBossChildren`+`HasStreamedBossDeath` 扩高级体 | 客机 `deathViewSeen>=1`、`retirementSeen>=1`、`advancedChildrenParts>0`；宿主 `boss children death retained id=… replica=false advanced=1`；移除包 flags 含 `0x02`（`EtgMultiplayerWorld.cs:908`） |
| 不得减少特效/不得隐藏效果 | 无（不改渲染、不隐藏、不减弹） | 客机子件镜像 `parts>0`、死亡视图/退休都真实发生；**不接受**"隐藏渲染器/主机空集/删特效"式通过；若某类效果无法进通道，只按 `UNCOVERED(...)` 诚实登记，不折叠成通过 |

**客机入场回放入口自证（A/B 二选一 → 本条判 A：走通用路径，Gull-only）**

- **结论**：本 Boss 的客机入场**依赖通用 Boss 入场回放路径**，而该路径当前只对 `GatlingGullIntroDoer` 成立（素材门与客机闸门都是 Gull 专属）⇒ **入场段不可判 PASS**；窗口判据里**强制**记 `UNCOVERED(product-gap:client-boss-intro-gull-only)`。
  ※ 注：`UNCOVERED(product-gap:client-boss-intro-gull-only)` 的 token 名沿用历史命名 `gull-only`；实际语义 = 该 Boss 无专属客机入场通道、通用回放仅对 GatlingGull 生效。
  ※ 现有客机入场通道实为**两条**：Meduzi（`src/EtgMultiplayerBosses.cs:598` 调 `:880-886` `TryStartClientMeduziIntro`，门槛 `MeduziIntroDoer`）与 GatlingGull（`:199` bit3 仅 gull 置位、`:223-229` 只有 `gullAnimator` 填 `introSprite/introPosition/introHeight`、`:599` `(flags & 9) != 9` 早退）。
  ※ Gorgun 在 `src/EtgMultiplayerBosses.cs` 无专属入口（`grep -n Gorgun` = 0 命中）。
- **grep 证据（不猜）**：① 素材门 `src/EtgMultiplayerBosses.cs:200` —— `frame.flags` 的 bit3（`8`）只在 `gull != null` 时置位；同文件 `:223-229` —— 只有 `gull.gullAnimator != null` 才填 `frame.introSprite/introPosition/introHeight`。② 客机闸门 `src/EtgMultiplayerBosses.cs:599` —— `if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }`，非 Gull 永远拿不到 `9`。③ 本 Boss **无专属**入场回放：`grep -rn "AdvancedDraGunIntro" src/` 只命中 `src/EtgMultiplayerBossChildren.cs:68-73`，那是把 `AdvancedDraGunIntroDoer` 加进 **0xAD 子精灵镜像白名单**（子部件镜像），**不是** Boss intro 回放；其余 0 命中。④ 专用 Dragun intro 通道只覆盖**普通**枪龙：`src/EtgMultiplayerDragunIntro{Capture,Transport,Wire,Visual,Sampler,Resources}.cs` ↔ 0xBB `MsgDragunIntro`（`src/EtgMultiplayerMod.cs:5485` / `:5973` / `:6209`；`src/EtgMultiplayerTransportPolicy.cs:336`），且 `grep -rn "advanced\|isAdvanced" src/EtgMultiplayerDragunIntro*.cs` = **0 命中**。
- **判据影响**：gold 窗里任何「客机看到 intro 精灵/入场姿态」的判据一律降级为 `UNCOVERED`、不得判 PASS；主机侧 `AdvancedDraGunIntroDoer` 状态照常记录（`introRunningSeen` / `introCompleted` / `intro_baby` / `intro_vfx`），**只作主机侧证据**。
- **夹具一致性**：`tests/fixtures/boss-presentation/advanced-dragun/cases.json` 的 `uncovered_required` 已列同一码（`:143` 亦写明 `introDummiesSeen==false (declared gap: client-boss-intro-gull-only)`）⇒ 本条不新增运行时码、不改夹具。
  ※ **已知不精确引用（不得当事实引用）**：`tests/fixtures/boss-presentation/advanced-dragun/README.md:28` 现指向 `src/EtgMultiplayerMod.cs:2473-2499` 与 `src/EtgMultiplayerBosses.cs:861-925`（实测是副本组件清理与 `DestroyBossIntroActors`/相机 UI，不是 Gull-only 素材门）；**正确引用**为 `src/EtgMultiplayerBosses.cs:200` / `:223-229` / `:599`（+ Meduzi `:598` / `:880-886`）。按 sisyphus 裁定 (b) 只留本 PREREG 脚注作权威口径，README 待以后有 `tests/**` 批次时再修。
- **复评触发**：Lead 已让 atlas 开「Gull-only 泛化」产品票；落地后本票按新能力复评，从 A 改判并按真实收据更新。

### ⑤ 原生免除与否及理由

- **不申请原生免除**。本票必须在真机双端跑 GO-93-M（Motion）与 GO-93-P（Performance）两个窗口，理由：
  ① 的 NRE、② 的合体登记、③ 的换体身份、④ 的死亡通道**全部只能由真机日志+客机状态反射证明**；离线只能证明"代码里没有那条解引用/白名单多了一个类型"，不能证明"客机真的建出了复制体并演了死亡视图"。
- 编译不算原生：主线 compile-only 与"实机观察"严格分开记录（BUILD-OK ≠ 功能通过）。
- 本线（worktree）不跑原生：原生只在 main 线由 sisyphus 安排，避免双线抢游戏进程。

### ⑥ 依赖自检（共享注册点 / 拿不准项）

- 共享注册点（**不新增**）：Harmony 安装仍走各文件既有的惰性入口（`EnsureCompanionHoverHooks` 模式），
  `EtgMultiplayerMod.cs` 的安装区只多我批准的 2 行（且不在安装区，而在 `OnEnemyEnabled` 内）。
- 依赖的既有契约（读自 main 正式内容，均未改）：
  - `CompanionAdmission.ActorIsCompanion`（`src/EtgMultiplayerCompanionAdmission.cs:14`）与
    `TryRetireCompanionEnemy`（`:153-161`）在 `src/EtgMultiplayerMod.cs:3267`、`src/EtgMultiplayerWorld.cs:1061` 两处调用：
    合体后的幼龙必须能活过这两条"同伴静默退役"路径（我的登记在 `BecomeEnemy` 之后、由原生自己把 `CompanionOwner/CompanionController` 摘掉，
    因此下一次 `OnEnemyEnabled`/清扫不会把它当同伴；**P1/P2 观测项**）。
  - `TombstoneLedger.Add` 返回 void（`src/EtgMultiplayerTombstoneLedger.cs:19-25`），我的计数用 `Contains` 先去重。
  - `EnemyDatabase.Instance.Entries`（`decompiled/AssetBundleDatabase.cs:9`）与 `EnemyDatabaseEntry.GetPrefab<AIActor>()`（`decompiled/EnemyDatabaseEntry.cs:48`）存在且可用。
  - `PickupObjectDatabase.GetById(int)` 是静态（`decompiled/PickupObjectDatabase.cs:34`），`PlayerOrbitalItem.OrbitalPrefab` 是 `PlayerOrbital` 组件（`decompiled/PlayerOrbitalItem.cs:6`）。
- 拿不准项 → 五个探测（第 4 节）。任一探测推翻假设：**停手报 sisyphus**，不硬猜。

## 3. 已知边界（不隐瞒）

- 客机**不重放入场序列**（`SpecificIntro`/`GenericIntroDoer` 生命周期）：复制体组件被冻结，这是全局既有边界
  `UNCOVERED(product-gap:client-boss-intro-gull-only)`，普通枪龙一样；本票不扩这条，也不假装它被覆盖。
- 客机高级体死亡表现 = 0xAF 死亡视图（镜头/淡入淡出/输入锁）+ 0xAD 子件镜像冻结保留至退休 + 退休，
  与普通枪龙死亡**同一条通道、同一程度**；原生 VFX（`roar_shake`、手部爆炸、碎片）与 rig 动画不在该通道内，
  这是既有通道的边界，**不新增隐藏、不删任何原生效果**。
- 金化的房间环境色/裂纹淡出（`DragunCracktonMap`）与死亡屏幕震动属 `UNCOVERED(lighting-and-screenshake)`（既有登记）。

## 4. 五个探测（探测方式 / 判据 / 失败退路 / 停手条件）

| # | 假设 | 探测方式（原生窗口内，只读） | 通过判据 | 若失败 |
| --- | --- | --- | --- | --- |
| P1 | 幼龙预制体根/子节点上有 `AIActor`（否则无法进 `enemyStates`） | 主机日志 `BP93-BABY: converted baby carries no AIActor…` 是否出现 | 出现 `converted baby registered id=… identity=…` | 停手报 sisyphus：② 需要独立"关联体"通道（新协议位），不在本票静默降级 |
| P2 | `BecomeEnemy` 时组件与 `SourceItem` 仍可读 | 主机日志 identity 是否带 `etgm-orbital-item:<itemId>`（说明 guid 空、itemId 成功）或 `guid=<32hex>` | 二者之一 | 停手报 sisyphus（同 P1） |
| P3 | 高级体可由场上普通枪龙的 `AdvancedDraGunPrefab` 本地解析（两端一致） | 主机/客机日志 `advanced dragun prefab resolved from live body …` | 两端都出现；客机成功 `Instantiate`（`advancedSpawnObserved=1`） | 退到 `EnemyDatabase.Entries` 兜底（已实现）；两者都失败则停手报 sisyphus |
| P4 | 高级体死亡时主机 `HealthHaver.IsDead` 在尸体仍存在时变真 ⇒ 进 `dead` 分支 ⇒ 0x02+0xAF | 主机 `boss children death retained … advanced=1`；客机 `deathViewSeen`/`retirementSeen` | 客机 `deathViewSeen>=1 && retirementSeen>=1` | 若走 `a == null` 的无描述符移除：停手报 sisyphus，改为在 `AdvancedDraGunDeathController.OnBossDeath` 后置钩子里预登记流式死亡（需新批准） |
| P5 | 高级体子件精灵数 ≤ 0xAD 上限（`MaxParts=64`，`src/EtgMultiplayerBossChildrenWire.cs:12`）且镜像有效 | 客机 `advancedChildrenParts` 值 | `0 < parts <= 64` | 若超限：只登记实际镜像到的子集并`UNCOVERED(0xad-part-cap)` 记录；不静默丢件 |

## 5. 两个原生窗口

- **排期前提**：等 **#86 的 runner 扩展合入**后排（路线见 §10，第 6 层放宽通道已获用户批准；`UNCOVERED(route:no-elevator-path)` 已撤销）。
- **GO-93-M（Motion / 行为与表现）**：`tests/test_boss_presentation_advanced_dragun_native.ps1 -etgm-boss-presentation-boss advanced-dragun -cases all`（main 线，sisyphus 安排）。
  判据：三 case 收据非失败；客机侧 ①无 NRE ②`mergeReplicaSeen`（或 `BP93-BABY` 明确拒绝理由）③`advancedSpawnObserved`+`oldReplicaRemoved`+`childrenParts>0` ④`deathViewSeen>=1 && retirementSeen>=1`。
- **GO-93-P（Performance / 独立窗口、独立判据）**：同入口的独立一轮，判据 = ①帧率不因新增复制体/镜像显著下降（对照上一轮同场景基线，跌幅 > 20% 即不过）②客机 `enemyStates`/`companionProxies` 不泄漏（退役后计数回落）③无重复 `NullReferenceException`/`BP93-` 刷屏（每类 ≤ 3 条）④弹幕数量与原生一致（**不得减弹/降特效换性能**）。
- **补第二窗的预声明条件**（先写死，事后不找理由）：GO-93-M 通过但出现下列任一情况时必须补 GO-93-P：新增日志每类 > 3 条；客机复制体/proxy 计数在 case 结束后不回落；帧率跌幅 > 10%；`advancedChildrenParts` 触到 64 上限。
- 入口/wrapper 若有改动需求（`tests/test_boss_presentation_advanced_dragun_native.ps1` 属 wrapper）：**先报 sisyphus 批准**，直连优先解析 + 布局预检（F-01 家族），不得改判据阈值。

## 6. 证据与清理

- 证据包：`receipts/` + host/client frames TSV + `ADVDRAGUN-*` 日志摘录 + 两窗口的构建三元组（构建时刻/HEAD/rsp sha）+ 清理前后占用。
- 收尾：按 `docs/current` 规则写证据报告，不改写冻结结论；`local/` 只用 `tools/prune_local.ps1`（schema 3 两段式），不删 `.codegraph`/正式插件/游戏资源/存档/配置。
- `task-13` 在收单时置 completed；结束时发 `LANE_IDLE`。

## 7. 执行记录与剩余步骤

- ★7/★8 已批准并落地：`REQUIRED_GAPS=(GAP_INTRO,)` + 新增 `FORBIDDEN_GAPS`（四个已闭合缺口重新出现即判问题）；
  `:122/:154/:190` 的"缺口顶替观测"旁路删除；客机 `advancedChildrenParts` 判据 `==0 → >0`；客机 `retirementSeen` `>=0 → >=1`。
  `cases.json`：`client_rules` 文案与判据同步、`uncovered_when_absent` 清空、`uncovered_required` 收缩为 intro + bridge 边界并新增 `uncovered_forbidden`。
  goldens 本轮**受控修改**（不是"未动"）：删四条已闭合缺口声明 + 加 `forbidden-closed-gap` 负控 + `pass` 标 SYNTHETIC，观测值零改动；批准口径见 §11，逐条证据见 §8。
- 离线门：`python tests/analyze_advanced_dragun.py --self-test`（读数贴给 sisyphus，若黄金样本状态翻转立即上报而不是改 golden）、
  `python -m py_compile`（analyzer 语法）、`git diff --check`（空白错误）。
- 之后：提交（`refs #93`）→ patchHash → sisyphus → minos 六项签章 → sisyphus ff 合并 → 主线 compile-only（**等 #85 原生窗收**）→ GO-93-M/GO-93-P → 证据包 → 清理 → `LANE_IDLE`。

## 8. goldens 修订逐条证据（sisyphus 口径 §11）

只删四条已闭合缺口，保留 `UNCOVERED(product-gap:client-boss-intro-gull-only)` 与 `UNCOVERED(fixture:dragun-death-bridge-not-simulated)`；expected 状态未动。
每删一条，先在产品代码里证明确实闭合（行号对应 3e88544 候选）：

| 删掉的缺口声明 | 产品侧闭合证据（file:line） | 分析器里守住它的判据 | 自检控制 |
| --- | --- | --- | --- |
| `product-gap:baby-dragun-merge-not-wired` | 合体登记链：`src/EtgMultiplayerCompanions.cs:1008` `CompanionBabyBecomeEnemyPostfix` → `:1011` → `:1017` `RegisterConvertedBabyEnemy`（主机把转换后的幼龙写进 `enemyStates` 并广播 definition，身份 `etgm-orbital-item:<id>`，见 `src/EtgMultiplayerEnemyResources.cs:24`、`:176`） | `rules_baby` 客机分支硬判据 `tests/analyze_advanced_dragun.py:125-130`（`proxySeen`/`proxyFrames>0`/`proxyRetiredAfterDecouple`） | `pass`（正控） |
| `product-gap:advanced-dragun-children-not-mirrored` | `src/EtgMultiplayerBossChildren.cs:73` `HasMirroredBossChildren` 增 `AdvancedDraGunIntroDoer`（0xAD 子件镜像资格） | `tests/analyze_advanced_dragun.py:162` `advancedChildrenParts>0`（原 `==0` 已翻） | `pass`（正控） |
| `product-gap:advanced-dragun-death-show-not-replayed` | `src/EtgMultiplayerBossChildren.cs:88` `HasStreamedBossDeath` 收 `AdvancedDraGunDeathController`（走既有 DV 通道 0x02+0xAD+0xAF），`:125` 保留日志带 `advanced=` | `tests/analyze_advanced_dragun.py:191` `deathViewSeen>=1`、`:192` `retirementSeen>=1`（原 `>=0` 已收紧） | `pass`（正控） |
| `product-gap:companion-orbital-proxy-ondestroy-nre` | `src/EtgMultiplayerCompanions.cs:932` `EnsureCompanionReplicaHooks`（惰性安装）→ `:968` `CompanionOrbitalDestroyPrefix`：仅当 `__instance.Owner == null`（复制体）时跳过原生 `OnDestroy` 体；原生真路径 `decompiled/PlayerOrbital.cs:180-194` 不经过该前缀 | 同上 `rules_baby` 客机分支（不再允许缺口顶替观测） | `pass` + `forbidden-closed-gap`（负控） |

换体身份（支撑 gold 分支不再是缺口）：`src/EtgMultiplayerEnemyResources.cs:74` 身份优先判高级体、`:87` `ResolveAdvancedDragunPrefab`、
`:154` `MarkReplacedDragunBodiesSilentRetired`，配合 `src/EtgMultiplayerMod.cs:2315-2316` 的 2 行调用。

**负控（硬约束 3）**：新增 `tests/fixtures/boss-presentation/advanced-dragun/golden/forbidden-closed-gap/`，
输入 = `pass` 的输入再往 A/B 两侧 `uncovered` 各加一条 `UNCOVERED(product-gap:baby-dragun-merge-not-wired)`，
`expect.json` = `{"status": "INVALID"}`。由 `tests/analyze_advanced_dragun.py:44` `FORBIDDEN_GAPS` + `:239` 禁声明检查驱动，
证明"声明已闭合缺口仍被拒"，且 **未** 把 `FORBIDDEN_GAPS` 降级成 schema 门。

**观测值红线（Lead 裁定，优先于任何先前口径）**：**观测值必须是真实运行读数，一律不得手改**。`pass` 正控的三处客机观测格保持原值
`advancedChildrenParts=0`、`deathViewSeen=0`、`retirementSeen=0` —— 曾经为让正控变绿而把它们改成 3/2/2 的许可已被撤回，工作区里也已**回滚为原值**（未提交、未入库）。

**正控标记为 SYNTHETIC(not-a-run)**：`golden/pass/expect.json` 显式写 `"synthetic": true`、
`"not_a_run": "人工合成样本，非实机读数；仅用于分析器结构自检，不构成正控通过"`、
`"positive_control": "UNCOVERED(positive-control:pending-real-run)"`；`status` 字段保持原值不动。
`golden/pass/input.json` 的 A/B `uncovered` 各追加同一条 `UNCOVERED(positive-control:pending-real-run)`（声明项，不是观测量）。

**分析器必须把两类结论分开**（`tests/analyze_advanced_dragun.py` 的 `run_self_test`）：声明了 `positive_control` 且评估结果与 `status` 不等的样本，
只输出 `structural=OK positive-control=NOT-COVERED evaluated=… expected=… declared=…`，不计入失败、也**不打印 PASS**；
末尾汇总 `selftest STRUCTURAL-OK (N golden) | positive-control=NOT-COVERED (<样本> synthetic, not-a-run)`，
并以**独立退出码 3**（结构通过但正控未覆盖）结束 —— 0 只留给"结构通过且正控真的被覆盖"。
这样"结构自检通过"与"正控未覆盖"是两条不同的结论，不存在把 FAIL 洗成 PASS 的路径。

**后续**：等真实合规收据出来（通道问题见 §10）后，用真实读数**版本化重生成** golden（旧合成样本留档），届时 `positive_control` 声明才可删除。

## 9. 离线门实时读数（逐轮追加）

- 只改 analyzer（未动 goldens）后：`invalid-missing` OK，其余 5 个 MISMATCH（全部由 `FORBIDDEN_GAPS` 命中旧缺口声明），末行 `selftest FAIL (6 golden)`。
- 删完四条已闭合缺口（未动 `pass` 观测格）：`selftest fail-baby/fail-death/fail-gold/fail-no-placeable` OK，
  `forbidden-closed-gap` OK（`status=INVALID expected=INVALID`），`invalid-missing` OK，
  `pass` MISMATCH（`status=FAIL_NATIVE expected=PASS`，命中的三条规则：`advancedChildrenParts>0`、`0xAF death view streamed`、`retirement count recorded>0`），末行 `selftest FAIL (7 golden)`，EXIT=1。此状态不提交，等 sisyphus 对正控观测格的裁定。
- 观测值回滚为原值 + `pass` 标 SYNTHETIC + 分析器分两类结论后（**当前最终读数，逐字原样**）：
```
selftest fail-baby        structural=OK status=FAIL_NATIVE expected=FAIL_NATIVE OK
selftest fail-death       structural=OK status=FAIL_NATIVE expected=FAIL_NATIVE OK
selftest fail-gold        structural=OK status=FAIL_NATIVE expected=FAIL_NATIVE OK
selftest fail-no-placeable structural=OK status=FAIL_NATIVE expected=FAIL_NATIVE OK
selftest forbidden-closed-gap structural=OK status=INVALID     expected=INVALID     OK
selftest invalid-missing  structural=OK status=INVALID     expected=INVALID     OK
selftest pass             structural=OK positive-control=NOT-COVERED evaluated=FAIL_NATIVE expected=PASS        declared=UNCOVERED(positive-control:pending-real-run)
selftest STRUCTURAL-OK (7 golden) | positive-control=NOT-COVERED (pass synthetic, not-a-run)
EXIT=3
```
  说明：EXIT=3 是刻意的独立退出码（结构通过 / 正控未覆盖），不是 0 —— 不把"正控没做到"伪装成通过。

## 10. 路线已批准（第 6 层放宽通道，合规门 v2）；入口能力见 §10.5 —— 原 `UNCOVERED(route:no-elevator-path)` 撤销

用户裁定（经 Lead 转达）：**主机存档 = 全解锁存档**，Bullet Hell / Rat's Lair / R&G 的前置全部满足 ⇒ **不存在「前置未解锁」**，
第 6 层放宽通道在**合规门 v2** 下生效。之前那条 `UNCOVERED(route:no-elevator-path)` **作废**，改为下面的真实路线。

### 10.1 路线草案（双端，逐步骤 + 失败码）

| # | 步骤 | 通过判据（证据里必须有） | 失败码 |
| --- | --- | --- | --- |
| 1 | 电梯到 Forge（第 5 层） | 双端 room/floor = Forge，电梯过场结束时刻 | `INVALID(route-step:1:elevator-not-forge)` |
| 2 | 真实 High Dragun 战（普通体，非 advanced） | 主机 `DraGunController` 存活 + 血量下降；客机普通枪龙复制体在场 | `INVALID(route-step:2:not-real-high-dragun)` |
| 3 | 骷髅口进入 Bullet Hell（第 6 层） | 骷髅口交互事件 + 双端层号变 6 | `INVALID(route-step:3:no-skull-mouth)` |
| 4 | Bullet Hell 真实门（非调试传送） | 门交互事件 + 下一房间为 Dragun 房 | `INVALID(route-step:4:no-real-door)` |
| 5 | Advanced Dragun 门前双端集合 | 双端坐标在同一门前 ±2 tiles、时间差 ≤ 3 s | `INVALID(route-step:5:peers-not-assembled)` |
| 6 | 进门 → 高级体入场（`AdvancedDraGunIntroDoer`/`DragunCracktonMap.PreGold`） | 主机 `IsAdvanced` + 客机 `advancedSpawnObserved=1` | `INVALID(route-step:6:no-advanced-intro)` |
| 7 | 完整战斗（金化前 → 金化 → 独立死亡） | 三 case 收据全部非失败 | `INVALID(route-step:7:fight-not-completed)` |

任何一步不满足，该窗口结果按对应失败码记 **INVALID**，不得降级成"观测缺失"、不得跳步或用调试传送替代真实路线。

### 10.2 存档纪律（每窗强制）

- 窗**前**：备份主机存档副本（`Slot*/` 目录 + `meta` 相关文件），逐文件记 `sha256` 与实际路径，**写入证据包**；备份保留到本票收单。
- 窗**后**：对同一批文件做差分，**逐条解释**每个变化（哪个内容项、为什么变、是否可归因于本次推进）。
- **未在允许清单里出现的变化一律判 `INVALID(save-drift:<file>)`**，不得解释成"游戏自动写入"糊过去。
- 允许真实推进存档（这类事以后不再逐窗问用户），但上面三条纪律不放松：备份、逐条差分解释、备份保留到收单。

### 10.3 排期

- 原生窗前置＝§10.5 的「`BLOCKED(entry-capability) 待验`」解除：需先按 (b) 重建 **floor-5 真实门**入口并跑出双端集结收据；#86 的 runner 扩展已进 main，**>5 层链式能力不再**是本票前置。
- 本线在排期前只做离线门与实现，不排构建、不自造 runner 改动。

### 10.4 票面

- `UNCOVERED(route:no-elevator-path)` 已撤销；仍保留 `UNCOVERED(positive-control:pending-real-run)`，因此**票 #93 保持 open**，直到真实合规收据出来。

### 10.5 真实准入要求与入口能力阻塞（Lead 裁决）

**真实准入要求（硬性，不放宽）**：放宽的只有层号/通道，**入口方式没有放宽** —— 必须「从门口集结进入完整战斗」。用户原话：「这类票放宽通道，但是也必须是从门口集结进入完整战斗」。

**本票的正确路线（2026-10-25 更正，原稿作废）**：电梯到 Forge(5) → 真实 High Dragun 门 → **双端在门口集结** → 进门 → 完整战斗（幼龙在身）→ 近死 `MaybeConvertToGold` → 金化换体 → 独立死亡。**原稿「骷髅口下 Bullet Hell(6) → 真实门」整段作废**：高级体的合体/金化只发生在普通体所在的**同一房间**，Bullet Hell 的高级体是直接放置、永不触发该路径。

**证据链（decompiled 逐行，2026-10-25 复核）**：
- 合体只发生在普通体：`decompiled/DraGunController.cs:249` `if (isAdvanced || !HasBeenEngaged || HasConvertedBaby) return;` → `:260-261` `babyDragunController.BecomeEnemy(this); HasConvertedBaby = true;`。
- 金化仅当已合体：`:407-412` `MaybeConvertToGold()` 仅 `HasConvertedBaby` 时 `StartCoroutine(ConvertToGold())`；调用点在近死阶段 `decompiled/DraGunNearDeathBehavior.cs:117`。
- 高级体生在**同一个 `ParentRoom`**：`:506` `AIActor.Spawn(AdvancedDraGunPrefab, …, base.aiActor.ParentRoom, …)`；`:510` 销毁旧体；`:514-516` `GenericIntroDoer.TriggerSequence` + `DragunCracktonMap.PreGold()`；`:516-522` 销毁幼龙。
- 高级体自己永不走该路径：`:117-122` 仅 `!isAdvanced` 才设 `minimumHealth = NearDeathTriggerHealth` 与 `OnPreDeath += OnPreDeath`；`:204` 血量 ≤ 阈值才 `ConvertToNearDeath()`。
- 资产表（epoch 24 `bd075dc`，`docs/current/boss-asset-table-20261025.md`）：#93 行「层 5（同 Dragun 房转体）/ `FORGEGEON` / guid `05b8afe0b6cc4fffa9dc6036fa24c8ec`（原生 target-dropped 行）/ 房名 UNVERIFIED」；#92 行房名 `DraGunRoom01`（verified）+ 普通体 guid `465da2bb086a4a88a803f79fe3a27677` ⇒ 高级体房间即 `DraGunRoom01`（`ParentRoom` 继承）。
- ⇒ 目标层 = **5**（`FORGEGEON`），不是 6；`elevator-direct`（1..5）即可表达，**不需要** #86 的 >5 层链式能力。

**现状不合规（引当前收据字段，不美化）**：现入口 `boss-presentation-advanced-dragun` 是 frozen instance arena（`tests/projectile-instances/boss-presentation-advanced-dragun.json`）。收据含 `engagementStagedByDriver=true`、`goldTriggerSource=driver`、`introRoomBoundByDriver`，driver 自身发出 `UNCOVERED(arena-trigger-route)`（`tests/RealPlayBossPresentationAdvancedDragun.cs:1717-1719`；字段见 `:1748-1752`）⇒ 本入口**不得**作为原生准入证据，**不得**写成「真实进门」；它只证明产品逻辑（原生 `ConvertToGold` 真 Spawn 高级体、`HealthHaver` 真死亡、幼龙合体/金化换体/独立死亡三条表现接线）。

**阻塞登记（待验，不直接解除）**：`BLOCKED(entry-capability) 待验` + `NEEDS_NATIVE(route:dragun-floor5)` —— 票 #93 保持 **open**。更正后「第 5 层可由 elevator-direct 表达」只是**降低**了能力门槛，**不等于已解除**：仍需按下面的重建方案跑出「真实门 + 双端集结」的收据后才能改判。任何情况下不得用 arena 触发或 driver staged engagement 冒充放宽通道。

**重建方案（sisyphus 有条件批准，2026-10-25）**：`boss-presentation-advanced-dragun-room` —— `targetFloor=5`、`bossType=AdvancedDragun`、`bossGuid=465da2bb086a4a88a803f79fe3a27677`（**普通体 guid**，boss-door 门 identity 用它）、`expectedRoom.name=DraGunRoom01`；入口 = **真实电梯 + 真实 Boss 门 + 双端集结**，**不许**任何 spawn/瞬移；高级体身份用**预制体 / `isAdvanced`** 判（`05b8afe0…` 只作**观测**用，不进 route identity）；**幼龙物品前置（Lead 硬口径）**：「幼龙在身」必须走**真实 pickup**（宝箱 / 掉落 / NPC 原生交互）；若在合规路线内拿不到，记 `UNCOVERED(route:advanced-dragun-baby-item-precondition)`；若**只能靠控制台或改存档**注入，则记 `UNCOVERED(route:baby-dragun-item-not-native)` 并且**不许开窗冒充**。任何情况下**绝不许**夹具 spawn 幼龙或改存档注入。落盘后重跑离线门并重报 patch 三字段 + 双签。

**route v2 缺口清单（历史记录，已不再是本票前置）**：`elevator` / `boss-door` 两步的验证位置（`tests/RealPlayBossPresentationFixture.cs:1743` / `:1780`）、链式步只记录不校验（`tests/RealPlayBossRoutePlan.cs:166-168`）、`-RoutePlan` 需配 `-BossPresentationFixtureSource`（`tests/run_real_play_probe.ps1:171`）、`boss-door.expect.bossGuid == fixture.bossGuid`（#86 契约）—— 更正到第 5 层后本票只用 `elevator + boss-door`，这四条不再阻塞。已合入 main 的产品代码（4 个 `src/**` + `src/EtgMultiplayerMod.cs` 2 行）**不动**；driver 只做观测、不 stage engagement。

## 11. 变更记录（min 六项签章口径）

按提交顺序逐版记本票实际改了什么；签章以「HEAD + plan sha256 + patchHash8」三元组为准。

| 版本 | 提交 | 内容 | src/tests 影响 |
| --- | --- | --- | --- |
| v1 | `3e88544` | 产品件 4 个 src（复制体拆除守卫 / 幼龙合体登记 / 换体身份 / DV 死亡通道 + Mod.cs 2 行）、`tests/RealPlayBossPresentationAdvancedDragun.cs`、★7 `analyze_advanced_dragun.py`、★8 `cases.json`、PREREG 初稿 | 是（进 patchHash） |
| v2 | `90618cb` | **goldens 受控修订**：删四条已闭合缺口声明、新增 `golden/forbidden-closed-gap` 负控、`pass` 标 SYNTHETIC(not-a-run)；分析器把「结构自检」与「正控覆盖」分成两类结论（结构通过/正控未覆盖时退出码 3） | 是（fixtures + analyzer） |
| v3 | `4d02466` | docs-only：路线已批准（第 6 层放宽通道，合规门 v2），撤销 `UNCOVERED(route:no-elevator-path)`，写入存档纪律 | 否 |
| v4 | `c09abd9` | docs-only：修 mino 审出的自相矛盾 —— §2②-8、§1③、§7 三处补「goldens 受控修改」指向；新增本节变更记录 | 否 |
| v5 | `de7898e` | **修 compile 门失败 CS0120**（见下）：`ResolveAdvancedDragunPrefab` 及其三个缓存字段改 `static`，新增静态日志桥；主线索引进 `c09abd9` 后主线上 `build_and_run.ps1 -BuildOnly` 报错、由 Gate G1 抓出 | 是（src） |
| v6 | 本条 | 删掉 v1 顺手加过但全仓无引用的 `prefabIdentityRegistrations` / `prefabIdentityResolveMisses` 两个字段 —— 它们在 G1' 门里表现为 2 条新增 CS0169，删掉后告警数与 base 持平 | 是（src，仅清理） |
| v7 | 本条（docs-only） | 新增 §10.5：真实准入要求（门 + 集结**硬性**、入口方式不放宽）、现状不合规（frozen arena / `engagementStagedByDriver` / `goldTriggerSource:driver` 一律不作原生证据）、`BLOCKED(entry-capability)`、route v2 四项缺口与 #86 能力依赖；产品代码不改 | 否 |
| v8 | 本条（docs-only） | 按 Lead 裁定在 §2④ 判据表后新增「客机入场回放入口自证（判 **A**：走通用路径，Gull-only）」：强制记 `UNCOVERED(product-gap:client-boss-intro-gull-only)`；grep 证据（`src/EtgMultiplayerBosses.cs:200`/`:223-229`/`:599`、`src/EtgMultiplayerBossChildren.cs:68-73` 仅 0xAD 子精灵、0xBB 只覆盖普通枪龙）；客机入场判据一律降级，运行时码与夹具不改 | 否 |
| v9 | 本条（docs-only） | **路线更正**：删「骷髅口 → Bullet Hell(6) → 真实门」整段，改为「电梯 Forge(5) → 真实 High Dragun 门 → 双端门口集结 → 进门 → 完整战斗（幼龙在身）→ 近死 `MaybeConvertToGold` → 金化换体 → 独立死亡」；补 decompiled 证据链（`DraGunController.cs:249`/`:260-261`/`:407-412`/`:506`/`:510`/`:514-516`/`:516-522`/`:117-122`/`:204`、`DraGunNearDeathBehavior.cs:117`）与资产表 #93/#92 行；`BLOCKED(entry-capability)` 改**待验**并写重建方案（floor-5 room 夹具 + 幼龙真实 pickup 前置）；§2④ 增 P1 脚注（`gull-only` 语义/两条通道/Gorgun 无专属）与 P2「README 旧引用不精确，不得当事实引用」备案 | 否 |
| v10 | 本条（docs-only） | 对齐 Lead 第 3/4 条：阻塞登记加 `NEEDS_NATIVE(route:dragun-floor5)`（真实窗证明前不解除）；「幼龙在身」改为**真实 pickup（宝箱/掉落/NPC）**口径，拿不到记 `UNCOVERED(route:advanced-dragun-baby-item-precondition)`、只能控制台/改存档注入则记 `UNCOVERED(route:baby-dragun-item-not-native)` 且不许开窗冒充 | 否 |
| v11 | 本条 | **wrapper 切换**：`tests/test_boss_presentation_advanced_dragun_native.ps1` 改走夹具 `boss-presentation-advanced-dragun-room/run.ps1`（真实门 + 2/2 集结），旧 instance 入口标 `retired`（保留 + 回退命令 `git checkout 5d847be -- …`）；新增 §12（新旧收据字段对照 / analyzer 退出码口径 / `BossFloorData` 层判定纪律 / 身份基准纪律 / 收单形态自评） | 是（tests：wrapper 1 文件 + docs） |
| v12 | 本条（docs-only） | §12.5 条件 2 承接票更新（#318 伞票建立后）：`product-gap:*` → **#318**、`client-boss-intro-gull-only` → **#317**、route 类 → **#86 route v3**、`fixture:*` 明示为夹具边界（非产品缺口）、`steam-four-peer` → **#15**；取消「超出本票范围」作为归属替代 | 否 |

**goldens 修订的批准口径（以本节为准）**：sisyphus/Lead 批准，范围只有三件 ——
①删掉四条**已被产品代码闭合**的缺口声明（`baby-dragun-merge-not-wired` / `advanced-dragun-children-not-mirrored` /
`advanced-dragun-death-show-not-replayed` / `companion-orbital-proxy-ondestroy-nre`），保留 intro 与 bridge 两条边界；
②新增 `forbidden-closed-gap` 负控（声明已闭合缺口仍判 INVALID，`FORBIDDEN_GAPS` 未降级成 schema 门）；
③`pass` 标 SYNTHETIC(not-a-run) 并记 `UNCOVERED(positive-control:pending-real-run)`。
**观测值零改动**：三处客机观测格保持原值 `advancedChildrenParts=0` / `deathViewSeen=0` / `retirementSeen=0`；
先前"改成 3/2/2"的许可已由 Lead 撤回并已回滚，从未入库。

**v5 修复记录（编译门失败 CS0120）**

- 现象：主线 `HEAD=c09abd9` 上 `build_and_run.ps1 -BuildOnly` 报
  `src/EtgMultiplayerEnemyResources.cs(87,70): error CS0120: 非静态字段、方法或属性 EtgMultiplayer.EtgMultiplayerPlugin.ResolveAdvancedDragunPrefab() 要求对象引用`（关联位置 `:102`）。
- 根因（诚实记）：实现阶段本线没有编译验证（冻结期 + G1 旧口径），`ResolveEnemyResourcePrefab` 是 `static`（`:82`），
  却在 `:87` 调用了实例方法 `ResolveAdvancedDragunPrefab`（`:102`，依赖实例缓存字段 `:27-:29`）。同类里 `ResolveOrbitalItemPrefab`（`:176`）本来就是 `static`，
  所以只有高级体这一支坏了 —— 这是**我漏做的静态/实例签名核对**，不是口径问题。
- 修法：把 `ResolveAdvancedDragunPrefab()` 与三个缓存字段 `advancedDragunPrefabResolved` / `advancedDragunResolveAttempts` / `advancedDragunResolveMisses` 改为 `static`。
  理由：解析入口本身就是 static（调用方含 Harmony 静态后缀，例如 `src/EtgMultiplayerRocketSync.cs:264` 所在的静态 `NetworkRocketDiePostfix`），
  而预制体是**进程级资源**、本类实例是进程级单例（`public static EtgMultiplayerPlugin Instance`，`src/EtgMultiplayerMod.cs:916`），
  所以缓存从实例级提到 static 后「同一 prefab 只解析一次、失败 ≤3 次日志」的语义**完全等价**；没有改 `:87` 的调用语义，也没有去掉 `EnemyDatabase` 兜底逻辑。
- 附带：静态路径不能直接调实例方法 `LogBoth`，因此新增 `private static void LogAdvancedDragunResolve(string)`，经 `EtgMultiplayerPlugin.Instance` 走**原有日志出口**
  （实例未建时静默），不新增日志通道、不放宽刷屏上限。
- 自检：修完对 4 个改动文件做了静态/实例签名逐条核对（静态上下文里出现的成员：`Instance`(public static field)、`LogBoth`(经实例)、
  `EnemyResourceIdentity`/`IsAdvancedDragunActor`/`FindStatueResourcePart`/`IsStatuePartName`/`ResolveOrbitalItemPrefab`/`LogAdvancedDragunResolve`(均 static)、
  `EnemyDatabase.HasInstance`/`Entry.GetPrefab<T>`、`PickupObjectDatabase.GetById`(static)、`DraGunController.isAdvanced`/`AdvancedDraGunPrefab`(对象实例成员)），
  并按 G1' 新规则在**游戏根同级** detached worktree 上跑合并前编译门（读数另附）。

**明确一条**：`src/tests` 自 `v5` 起再次变更（仅 `src/EtgMultiplayerEnemyResources.cs` 一个文件）；
patchHash8 因此从 `82c02058` 变成新值，需 minos 重签。

## 12. wrapper 切换（2026-10-25）与收单形态自评

### 12.1 wrapper 切换与旧路径 retired

- **切换**：`tests/test_boss_presentation_advanced_dragun_native.ps1` 从 instance-record/frozen-arena 入口切到夹具 `tests/fixtures/boss-presentation-advanced-dragun-room/run.ps1`（真实电梯 → Forge(5) 真实 Boss 门 → 2/2 门口集结 → 进门 → 完整战斗）。
- **原因**：M3b 已证明 pin（`pinBossRoom=true` / `seedRoom=MeduziRoom01` 口径）可用；Lead 裁定 wrapper 必须走真实门，不得静默换窗口身份。
- **旧路径保留可回退（不删，历史证据链）**：`tests/projectile-instances/boss-presentation-advanced-dragun.json`（旧 instance 记录）与 `tests/RealPlayBossPresentationAdvancedDragun.cs`（旧 driver）仍是历史身份凭据，wrapper 结果里记录两者 sha256；**不再**产生原生准入证据。
- **回退命令**：`git checkout 5d847be -- tests/test_boss_presentation_advanced_dragun_native.ps1`（`5d847be` = 切换前最后一个已签快照）。
- **旧 `UNCOVERED(arena:instance-record)` 行不删**：该历史登记保留原行，只在本次切换说明里标注 `retired`；新窗口不再产生该码。

### 12.2 新旧收据字段对照（旧 instance receipt ↔ 夹具收据）

| 旧 instance receipt 字段（`<out>/<role>/receipts/receipt-<case>.json`） | 夹具侧对应（`<out>/<role>/projectile-instance.json` + 共享夹具收据） | 状态 |
| --- | --- | --- |
| `caseCells.<case>.*`（A/B 观测格） | 新夹具 observer 的 `N1..N5`（`AdvancedDragunObservation`）+ 共享夹具 `intro/client phases` | 映射待首窗真实收据钉死 |
| `engagementStagedByDriver` / `introRoomBoundByDriver` / `goldTriggerSource` | 夹具不再 stage 交战：对应字段由 `route.*.gather` / `boss-door` 收据替代；`goldTriggerSource` 由原生 `HasConvertedBaby`+`ConvertToGold` 取代 | 语义替换（待钉死字段名） |
| `arenaRequested/arenaIdentityOk/arenaRoomIndex/arenaPrototypeIndex/arenaEntrance` | 改为 `route` 步收据（elevator/boss-door 的 floor/tileset/roomName/bossGuid/gather） | 语义替换（待钉死字段名） |
| `UNCOVERED(arena-trigger-route)` | 不再产生（真实门路线） | retired |
| `UNCOVERED(product-gap:client-boss-intro-gull-only)` | 保留（§2④ 判 A 口径） | 不变 |
| `fixtureHealth*` / `health` 上限 100 不补血 | 共享夹具同口径 | 不变 |

在对照表钉死之前，native 分支状态一律 `INCOMPLETE(window-not-judged: fixture receipts await analyzer mapping)`，**不得**判 PASS。

### 12.3 analyzer 退出码口径（防止 exit≠0 被当红）

- `0` = 全绿；`1` = 结构失败；**`3` = 正控未被覆盖（`positive-control=NOT-COVERED`），不是失败**（当前自检即为此码，刻意保持）。

### 12.4 层判定与身份基准纪律

- **层判定一律以 `BossFloorData`（`AAA_BOSS_MANAGER.BossFloorData`，UnityPy 只读实读）为准**，不得用 `BossTable_XX` 表名前缀推层（`02a_HighPriest` 属 4 层、`01a_Blobulord` 属隐藏 Sewers、`04_OldKing` 属隐藏 Cathedral）。本票 Advanced Dragun 不是 room-table boss（由 `ConvertToGold` 在同房 Spawn），其房名继承 `DraGunRoom01`，与表名前缀无关。
- **身份基准**：已合入票复核用**固定 base**（本票 `e5481b1..5d847be` = `31ec84e1… / 37,784 B`，不跟 main 漂）；**新提交**用提交当时的 main 作 base（本次 = `edfaf71`）。

### 12.5 收单形态自评（Lead 收单政策）

**充分条件核对（逐条）**：
- **条件 1（P0/主判据全部真实原生读数且 PASS）**：**当前不满足**。三 case 里 ①客机不崩（产品件已在 main）与 ②幼龙合体、③金化换体、④独立死亡都需要真实双端窗口读数；本票 native 分支在对照表钉死前只能是 `INCOMPLETE(window-not-judged)`。**并且**：P0 中依赖「客机入场回放」的判据在 `#317`（Gull-only 泛化）落地前**不可能满足条件 1** —— 本票判 A（`UNCOVERED(product-gap:client-boss-intro-gull-only)`），客机入场段明确不可判 PASS。
- **条件 2（每条 `UNCOVERED` 有归属；2026-10-25 按承接伞票更新）**：
  - `UNCOVERED(product-gap:client-boss-intro-gull-only)` → **#317**（客机入场泛化）。
  - 所有其他 `UNCOVERED(product-gap:…)` → **#318**（[product] 客机 Boss 剩余表现通道）：动态项 `product-gap:advanced-dragun-swap-not-replicated` / `product-gap:baby-dragun-orbital-not-replicated`；运行期项 `UNCOVERED(native-audio)`→`product-gap:g2-direct-audio`、`UNCOVERED(lighting-and-screenshake)`→`product-gap:room-customAmbient`（含屏幕震动口径）。
  - `UNCOVERED(product-gap:advanced-dragun-{children-not-mirrored,death-show-not-replayed,baby-dragun-merge-not-wired,companion-orbital-proxy-ondestroy-nre})` → **本票已闭合**（v2 已删四条闭合声明，不在当前清单）。
  - `UNCOVERED(route:advanced-dragun-baby-item-precondition)` / `UNCOVERED(route:baby-dragun-item-not-native)` → **route 能力票（#86 route v3 需求）**（真实 pickup 前置属路线能力，不是产品表现通道）。
  - `UNCOVERED(fixture:dragun-death-bridge-not-simulated)` / `UNCOVERED(fixture:dragun-room-placeables-absent)` → **夹具边界（`fixture:` 前缀，非产品缺口）**：由 §3 已知边界与 §10.5 明示，不需要承接票；判据按 fail-closed 处理。
  - `UNCOVERED(steam-four-peer)` → **#15**（四端传输既有票）。
- **条件 3（每条 `INCOMPLETE` 注明类别）**：`INCOMPLETE(window-not-judged: fixture receipts await analyzer mapping)` = **量具缺陷**（收据映射未钉死，非产品问题）；`INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)` = **相位未发生/待判**（观察器只记录、不判 PASS）；`retired` 的旧 instance 入口 = **载体退役**。

**收单形态**：本票当前只能维持 **「卡住了」** 的一种前置态 —— `BLOCKED(entry-capability) 待验` + `NEEDS_NATIVE(route:dragun-floor5)`；**不得**按 `通过关闭` 收单，也**不**属于「窗口有失败读数」的 `退回修正`（尚未开窗）。窗出真实读数后再按三形态之一收单。

