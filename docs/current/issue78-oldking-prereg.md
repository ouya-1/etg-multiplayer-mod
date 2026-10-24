# #78 旧王 Old Bullet King：独立资源绑定及整场表现 —— PREREG（a2 轮，方案 B+）

- 票：Gitea #78；测试 ID `boss-presentation/old-king-abbey`（票面 `planned_not_implemented`）。
- 基线：**52fc4071fc82af264a1f3f7e9df39d391c60a1b7**（epoch 5，已含 #82/#85）。工作树 `78-a2` / 分支 `wt/78-a2`，rebase 到该 HEAD。交付为 sisyphus 冻结的 **src 单提交 `165ec28`**（产品文件 + 本 doc 初版），其后只叠加 docs-only 修订（基线更正、52fc407 口径行号重核；不计入 patchHash）；patchHash=`51612fa56ad3fe97f7963f6cb00c6c20f95f40db97f1931c1bba874a0a936a9f`（merge-base 口径，只算 `src tests`）。
- 候选身份口径：只写**本次构建事实**（HEAD + rsp sha + 构建时刻 + DLL sha256/字节数），不声称可复现、不写"同一 SHA256"。
- 基线含**未验收的 #84 WIP**（20 个 src 落点，用户授权内容合并、#84 票仍 open）。**若 #84 日后被判失败，本条依赖它的证据可能作废。**
- 分工裁定（sisyphus，本会话）：**通用修复 owner = #77**（子弹王）。#78 走 **B+**：只在**新增文件**内用**自己的惰性安装 hook**做旧王专属表现与身份自检；**禁止编辑** `BossDeath.cs / BossChildren.cs / Mod.cs / Bosses.cs / World.cs`。D1（6s 看门狗）**依赖 #77 通用修复**，未落地前记 `blocked-by-#77`，不自造兜底分支。D3（VFX 播放）本票不做，记 UNCOVERED。

## 1. 票面与本轮范围

票面要求：旧王必须**独立资源绑定**（自己的 Prefab/材质/动画，不能借用其它 Boss 身份），并覆盖 N1 入场、N2 战斗、N3 转阶段、N4 死亡、N5 退场；票面自认"本轮尚未核得旧王实际 Prefab 到 BulletKing 系控制器/材质/动画的绑定"、"客户端不执行原生 intro 生命周期"；关闭需要**独立原生双端观察 + 真实加载表现**。

本轮只做这一条：只探索/建证 + 旧王专属表现（B+ 允许范围）；不写票面、不跑游戏、不合并部署、不碰主树。

## 2. 定位结论（票面缺口的答案，均可复核）

### 2.1 身份：票面的"Old King"是 `OldBulletKing`

- prefab `Assets/Data/Enemies/Bosses/OldBulletKing.prefab`，资源包 `CAB-42ab63df5f6567654c12f066d52a9200`。
- `AIActor.EnemyGuid = 5729c8b5ffa7415bb3d01205663a33ef`；`src/EtgMultiplayerBossChildren.cs:61-62` 已把该 GUID 列入 `HasMirroredBossChildren`（0xAD 子精灵镜像对其生效）。
- 地牢 `CATHEDRALGEON=8`（`decompiled/GlobalDungeonData.cs:12`）；旗标 `CREST_BOSS_OLDKING=1230`（`GungeonFlags.cs:24`）、`BOSSKILLED_OLDKING=10180`（`:71`）。
- 票面名称建议改写为 **Old Bullet King / 旧子弹王**（由 sisyphus 写票）。

### 2.2 独立资源绑定（实体级证据，非脚本名推断）

| 项 | 旧王 OldBulletKing | 子弹王 BulletKing | 判定 |
| --- | --- | --- | --- |
| sprite 集 | `Boss_Old_Bullet_King_Collection`（123 张，全 `old_bullet_king_*`） | `Boss_Bullet_King_Collection` | 独立 |
| 动画库 | `Boss_Old_Bullet_King_Animation`（31 clips） | `Boss_Bullet_King_Animation` | 独立 |
| 片段/帧率 | `king_die`(7帧@8fps, LoopSection)、`king_intro`(28帧@6fps, Once)、`throne_death`(1帧@10fps, Once)、`throne_throned`(1帧)、`throne_liftoff`(5帧@6fps)、`toadie_cry_left`(18帧@8fps, Loop) 等 | `king_die` 7帧@10fps、`king_intro` 14帧@6fps、`throne_death` 4帧@6fps | 独立 |
| 死亡王座 | `OldBulletKingThrone` | `BulletKingThrone` | 独立 |
| Boss 卡 | `#OLDBULLETKING_TITLE`/`#OLDBULLETKING_SUBTITLE` + 自己的 `bossArtSprite`（引语沿用 `#BULLETKING_QUOTE`，是原生串行值） | `#BULLETKING_TITLE`/`#BULLETKING_SUBTITLE` | 独立 |
| 弹库 | `homing`/`homingBurst`→`small_skull_enemy_projectile`、`suck`、`homingRing`、`slam`、`goblet`→`Goblet_Projectile_Hard` | `slam`→`small_fireball_spinning_enemy_projectile_animating` | 独立 |
| 行为集 | `InitialAttackDelayBehavior`(2s, throne_awaken→throne_flying_idle) + `SpinAttackBehavior`(`BulletKingCrazySpinHard1`) + `BulletKingHomingBurst1`/`QuadShotHard1`/`SlamHard1`/`DirectedFire{Right,Left,DownLeft,DownRight}Hard`/`BigBulletUpHard1`/`HomingRing1`/`Suck1` + goblet | 另有 `SpawnReinforcementsBehavior`（`HealthThresholds=[0.33]`） | 独立；旧王**无召唤援兵** |
| 侍从 | `OldBulletKingToadie`(`02a14dec58ab45fb8aacde7aacd25b01`)：`ShouldCry=1`、`CanReturnAngry=0`、`scepterAnimator/hatPoint/hatVfx = null` | `BulletKingToadie`(`b5e699a0abb94666bda567ab23bd91c4`)：`CanReturnAngry=1`，有权杖/帽子；另有 `BulletKingToadie_Angry` | 独立（旧王侍从只会哭、不变怒） |
| 死亡控制器 | 同类 `BulletKingDeathController`，串行值仅 `thronePrefab` 不同；`explosionCount=15`、`explosionMidDelay=0.15`、`throneFallDelay=1` | 同左 | 复用同套原生脚本，但引用旧王自己的王座/动画 |

### 2.3 转阶段 N3（票面写"尚未确认原生来源"）

- 行为表里 `SpawnReinforcementsBehavior` 不存在，所有 `HealthThreshold` 为空 ⇒ **没有按血量触发的阶段切换**。
- 唯一阶段性变化是开场的 `InitialAttackDelayBehavior`（2s，`throne_awaken` → `throne_flying_idle`：王座升空进入悬浮待机）。
- 建议票面回写：N3 = "开场王座升空（一次性、时间驱动）"，非血量门槛转阶段（由 sisyphus 写票）。

## 3. 客户端现状与本轮可证缺陷

已覆盖（本票不改）：入场由 0x70（`Bosses.cs:13 MsgBossState`、`:288 HandleBossState`）驱动镜头/缩放/血条/位姿，0xAD 镜像王儿子精灵（`BossChildren.cs:492-573`），根精灵帧走 0x10，Boss 卡用副本自身 `GenericIntroDoer.portraitSlideSettings`；战斗动作走 0x10/0xAD、弹幕走 P；死亡由宿主移除包里的 `DeathFlagsBoss=0x01`（`BossDeath.cs:21`、`Mod.cs:3805`）触发客户端重放（`BossDeath.cs:60-150`）。

- **D1（N4/N5 阻断项，`blocked-by-#77`）**：`decompiled/BulletKingDeathController.cs:59-63` 等 `while (aiAnimator.IsPlaying("throne_fall"))`；副本禁用所有 MonoBehaviour（`Mod.cs:2474-2499`）；`tk2dSpriteAnimator.Play` 对 `throne_death`(Once,1帧) 置 `State.Playing`（`tk2dSpriteAnimator.cs:609-654`, :623），仅 `UpdateAnimation`(:791-797) 清位 ⇒ `IsPlaying` 恒真；于是 `BulletKingDeathController`:64-74 的死亡灯光、:75 `thronePrefab`、:77-80 收尾全部不执行，副本被 6s 看门狗 Destroy（`BossDeath.cs:58`、`:217-231`），主机约 3.9s 就位并留下王座。**修法 owner=#77**；本票只做验证与阶段观测。
- **D2（本票实现）**：客机 0xAD 子精灵在移除时被 `BossChildren.cs:607-628 DropBossChildren` 销毁，只有 DraGun 走 `:86-114 RetainBossChildrenForDeath` ⇒ 主机 `king_die` 死亡姿客机看不到。本票用**自己的 hook** 在 `DropBossChildren` 前捕获该子精灵身份，重放旧王自己的 `king_die` 片段，并跟随原生子隐藏时机收束。
- **D3（UNCOVERED/后续票）**：`AIAnimator.OtherVFX` 的 `pound`→`BossImpactDustup`、`crosshair`→`VFX_BossStatue_Pattern`（slam 预警/尘土）与旋转枪口 VFX 无通道；要新 opcode（当前 `ProtocolRevision=139`），本会话不开新 opcode，本票不做。

## 4. 实现设计（B+：单文件、自装 hook）

新文件 `src/EtgMultiplayerOldKingPresentation.cs`（`partial class EtgMultiplayerPlugin`），内容三类：

1. **惰性自装（sisyphus 已批准）**：`[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]` 里创建独立 `Harmony` 实例（Harmony id 带本模块唯一前缀 + GUID 后缀）并安装 **5 个 patch（功能 3 + 观测 2）**；安装成功/失败都打一行 `OLDKING-HOOK installed=1|0`。**不依赖 `Mod.cs` 的安装链，不改任何共享文件**。
   - 安装约束：patch **幂等**（重复 RuntimeInitialize 调用只装一次，用静态闩锁）；提供 **`UnpatchSelf` 反注册**入口（场景重载/模块停用时清理，不影响下一场景）；失败只打日志并停手报 sisyphus，**不许绕道改共享文件**。
   - 说明：本方案原文曾写"必要时由 `Mod.cs` 单行安装"，现按裁决改为**纯自装版本**；`Mod.cs` 一律不碰（#93 令牌）。
2. **P1 身份自检**（host+client）：postfix `AIActor.Awake`（或 `OnEnable`）里仅对 GUID `5729c8b5…` 输出一行 `OLDKING-BIND`：prefab 名、`sprite.Collection.name`、`spriteAnimator.Library.name`、`BulletKingDeathController.thronePrefab.name`、`portraitSlideSettings` 三串、`AIAnimator.OtherVFX` 名称、`ChildAnimator` 名、战斗控制器存在性。每个进程每 GUID 只打一次（计数上限 4）。作用：把"独立资源绑定"变成实机可核证据 + 回归哨兵。
3. **P2 D2 子精灵死亡姿重放**（client）：prefix `DropBossChildren(int id, bool dropFrame)`，只对旧王副本（`enemyStates[id].actor.EnemyGuid == 5729c8b5…`）生效：
   - 从 `bossChildren[id].parts` 里找「王儿子」（路径含 `King`，且 `part.source != actor.sprite`）；
   - **接管既有镜像精灵**（不新建）：把该条记录里的 `part.sprite`/`part.material` 置空后再让原函数走完，于是 `DropBossChildren` 的 `Destroy(part.sprite.gameObject)`/`Destroy(part.material)` 不再命中它；精灵的材质、描边子对象、世界位姿原样保留，`SetParent(null, true)` 脱离副本层级；
   - 接管后先隐藏，等 `ReplayBossDeathShow` postfix 确认（同一帧稍后发生：`Mod.cs:3788` 先 drop、`:3805` 再 replay ⇒ 必须两段式，不能只靠 replay 时捕获）；确认后由本模块的驱动组件 `EtgmOldKingDeathPose` 按 `king_die`（7 帧 @8fps，取自 `ChildAnimator` 的 `Library.GetClipByName`）逐帧 `SetSprite` 播一遍并保持末帧；
   - 收束：驱动在 `ChildAnimator.gameObject` 变为非激活（原生在大爆炸同一帧隐藏王儿子）时销毁自己；未确认 2s 内自毁；最长 6s 兜底。纯表现对象：不参与玩法/碰撞、不跑原生动画器、不激活任何原生 dummy。
4. **观测（不改行为，2 个 patch）**：prefix `BulletKingDeathController.OnBossDeath` 打 `phase=entry`（`OnBossDeath` 是原生 `Start` 里订阅 `OnPreDeath` 的入口）、postfix `RetireBossBody(actor, token, reason)` 打 `phase=retire reason=…`，带 `unscaledTime`，供 #77 落地后双端对表（D1 验证）。
5. 不新增消息、不改 opcode、不改 `ProtocolRevision`、不改测试、不改共享文件。

## 5. 六项（格式门）

### ① 允许路径
- 写：仅本工作树 `.claude/worktrees/78-a2/**`，且仅 ② 所列文件。
- 只读：`decompiled/**`、`src/**`（write_files 以外）、`_hpcheck/i78.json`、`tests/**`、`docs/current/*`。
- 禁写：主树全部、其它 lane 工作树、`src/EtgMultiplayer{BossDeath,BossChildren,Bosses,Mod,World}.cs`、Gitea 票面。

### ② write_files
- **新增** `src/EtgMultiplayerOldKingPresentation.cs`（唯一产品文件；含自装 hook、身份自检、D2 重放、观测日志）。
- **新增** `docs/current/issue78-oldking-prereg.md`（本文件）。
- 证据/扫描脚本与 json 只在 `build/issue78/**`（gitignore，不进提交）。
- 若原生验证需要新增夹具（`tests/**`），事先逐条报 sisyphus 批准后再加；当前计划**不新增测试**。

### ③ watch_files（只读核对，若被改动需重核行号）
`src/EtgMultiplayerMod.cs`（副本组件禁用表 :2474-2499、`DropBossChildren` 调用 :3787/:3790/:3838、`wireId` :3806、`ReplayBossDeathShow(st)` :3807、wire 分派 :5956-5958）、`src/EtgMultiplayerBosses.cs`（0x70/入场/肖像）、`src/EtgMultiplayerBossChildren.cs`（0xAD 与 `DropBossChildren` 声明 :620-643）、`src/EtgMultiplayerBossDeath.cs`（`BossShowDeadlineSeconds` :58、`ReplayBossDeathShow` :60、`RetireBossBody` :233，#77 将改：看门狗/分支）、`src/EtgMultiplayerBossAssembly.cs`、`src/EtgMultiplayerTransportPolicy.cs`、`src/EtgMultiplayerEnemyVisuals.cs`。以上行号为 base 52fc407 口径。
- base 52fc407 复核（#85/#93 合入后）：`BossChildren.cs` 新增高级枪龙分支（`AdvancedDraGunIntroDoer`/`AdvancedDraGunDeathController`），不影响旧王 0xAD 路径与 `DropBossChildren` 语义；`Mod.cs` 新增金化换体静默退休（:2316-2317）。D2 依赖的次序未变：`DropBossChildren` 先（:3790）、`ReplayBossDeathShow` 后（:3807）。

### ④ 验收映射（N1–N5）

| 阶段 | 票面要求 | 依赖通道/代码 | 本轮改动 | 判定（原生双端） |
| --- | --- | --- | --- | --- |
| N1 入场 | 王座升空、王儿子 `king_intro`(28帧@6fps)、旧王 Boss 卡、镜头/缩放 | 0x70 + 0xAD + 0x10 + 副本自身 `portraitSlideSettings`；`BossAssemblyIntroPrefix` 阻断原生 intro | P1 只输出身份自检 | 双端截屏/日志：入场起点、`king_intro` 帧、卡面三串+画面、镜头缩放；`OLDKING-BIND` 两端一致；**入场回放入口见 ④.1：`UNCOVERED(product-gap:client-boss-intro-gull-only)`，入场段不可判 PASS（token 语义脚注见 ※）** |
| N2 战斗 | 王座+王动作、弹幕、slam 预警 | 0x10/0xAD/P | 无 | 同帧对比；**D3 记 UNCOVERED**，不作本轮通过条件 |
| N3 转阶段 | 票面"尚未确认" | 无血量门控；开场 `InitialAttackDelayBehavior` 2s 王座升空 | 无（证据回写票面） | 实证"只有开场升空、无血量阶段"，证据=行为表阈值全空 |
| N4 死亡 | `death`→15 爆炸→大爆炸→子隐藏→`throne_fall`→灯光→王座→销毁 | `BulletKingDeathController.OnDeathExplosionsCR` | **P2**（王儿子死亡姿客机可见）+观测 | 客机可见 `king_die` 7 帧；`OLDKING-DEATH` 阶段日志；王座/灯光出现（依赖 #77 通用修复） |
| N5 退场 | 遗留旧王王座、侍从哭嚎、血条/音效收束 | 原生 coroutine + 0x10 + 0xAD | **P2**（幽灵收束） | 客机可见 `OldBulletKingThrone` 遗留与侍从 `toadie_cry_*` 帧一致；D1 部分标 `blocked-by-#77` |

※ 脚注（token `client-boss-intro-gull-only`）：**码名沿用历史命名、不改名**；实际语义 =「该 Boss **无专属客机入场通道**，且通用回放仅对 **GatlingGull** 生效」；**Meduzi(=Gorgun) 另有专属通道** `TryStartClientMeduziIntro`（`src/EtgMultiplayerBosses.cs:880-886`，调用点 `:598`）。

### ④.1 客机入场回放入口自证（Lead 裁定 2026-10-25；grep 取证，不猜）
- **结论（两轴判定，避免自相矛盾）**：**轴 1（A/B 划分 = 是否有专属客机入场实现）＝无**；**轴 2（是否被通用回放覆盖）＝未覆盖**（通用回放只有 GatlingGull 有素材）。两轴合起来：本 Boss 归 **A 类**，N1 入场段记 `UNCOVERED(product-gap:client-boss-intro-gull-only)`，本轮不可判 PASS。
- grep 证据（main `69bcc85` 口径）：
  - `src/EtgMultiplayerBosses.cs:199`：`frame.flags` 的 bit3(8) 只在 `gull != null`（`GatlingGullIntroDoer`）时置位（bit0=intro running、bit1=血条、bit2=sprite 可见）。
  - `src/EtgMultiplayerBosses.cs:223-229`：通用客机入场回放的素材 `introSprite/introPosition/introHeight` **只从 `gull.gullAnimator.Sprite` 取**。
  - `src/EtgMultiplayerBosses.cs:599`：客机 `if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }` ⇒ 通用入场回放（`bossIntroSprites`）只对 GatlingGull 生效。
  - **专属客机入场通道两条**：**Gorgun(=Meduzi)**（`src/EtgMultiplayerBosses.cs:880-886` `TryStartClientMeduziIntro`，门槛 `GetComponent<MeduziIntroDoer>()`，调用点 `:598`）与 **GatlingGull**（`:199` bit3 / `:223-229` `gullAnimator` 素材 / `:599` `flags & 9` 闸）；**旧王两条都不沾** ⇒ 缺口成立。
  - 客机原生入场被阻断：`src/EtgMultiplayerBossAssembly.cs:165-172` `BossAssemblyIntroPrefix` 在 `IsClient` 时 `return false`。
  - 我的文件 **无入场回放实现**：`src/EtgMultiplayerOldKingPresentation.cs` 里 `intro` 只出现在 :183-186（读 `GenericIntroDoer.portraitSlideSettings` 做 Boss 卡/身份日志），不驱动入场。
- 因此 N1 的可用证据边界：客机入场可见画面来自 **0xAD 子件镜像（`king_intro` 等子精灵帧）+ 0x10 根精灵帧 + 0x70 镜头/缩放/血条/肖像**；这属于「入场视觉跟随」，**不等于**通用 `introSprite` 回放，不作 PASS 判据。
- 待 atlas 的「Gull-only 泛化」产品票落地后（若把 `king_intro` 素材接进通用回放），本票可改判并补观测。

### ⑤ 原生免除与否及理由
- 票面关闭要求「独立原生双端观察 + 真实加载表现」，本票**原本不申请免除**。
- **但现行合规门（全量冻结令 7 条）与旧王路线天然冲突**：旧王在隐藏层 Abbey（详见 §7），`TargetFloor` 只允许 1–5、只认 `transport=descend:warp-elevator`，而 Abbey 只能经二层 `CrestDoorController` 祭坛放冠后 `DelayedLoadCustomLevel(tt_cathedral)` 进入 ⇒ **本票无法产出合规原生证据**。
- 因此本轮交付改为：候选源码 + 离线静态门 + G1' 合并前编译门 + 观察清单（`OLDKING-HOOK`/`OLDKING-BIND`/`OLDKING-DEATH`）+ 票据证据；原生判定按 sisyphus 裁定**同时记两条**：**`NEEDS_NATIVE(route:secret-floor-abbey-pending-protocol)`**（暂时，等 #86 协议）+ **`UNCOVERED(route:no-elevator-path)`**（结构不可达）；票保持 open，不计入 PASS/FAIL，不判产品失败。
- 我不排窗、不跑原生；候选身份写「本次构建事实」，不写可复现。

### ⑥ 依赖自检
- base `52fc407`（epoch 5）；工作区干净；src 交付为单提交 `165ec28`（doc 基线更正另计一次 docs-only 提交）；patchHash 按 merge-base 口径 `git diff --binary $(git merge-base main HEAD)..HEAD -- src tests` = `51612fa56ad3fe97f7963f6cb00c6c20f95f40db97f1931c1bba874a0a936a9f`。
- 协议：**不新增消息、不改 opcode、不改 `ProtocolRevision=139`**；本文件只用本地原生调用与既有通道。
- 安装点：不编辑共享文件；用 `[RuntimeInitializeOnLoadMethod]` 自装独立 Harmony 实例（幂等 + 可反注册；理由与失败兜底见 §4.1）。**worktree 不常驻编译**：本 lane 只做离线静态门；已按 sisyphus 指令跑 **G1' 合并前编译门**（临时 gate worktree `etgm-78-gate` 上 `build_and_run.ps1 -BuildOnly` → BUILD_EXIT=0、0 error CS、72 warning；未部署、未启动游戏，gate 已 remove+prune）。已在新 main 核对：`Mod.cs` 的安装链与 `BossDeath.cs` 的 `ReplayBossDeathShow` 结构在 `a6b820f→de8a41c` 之间被 #84 追加（`BossDeath.cs` +76、`Bosses.cs` +53、`Mod.cs` +20），本方案不依赖它们的内部结构，只 patch 五个签名（`AIActor.Awake`、`DropBossChildren(int,bool)`、`ReplayBossDeathShow(EnemyState)`、`BulletKingDeathController.OnBossDeath`、`RetireBossBody(AIActor,int,RetiringVisualReason)`）。
- 共享夹具：`tests/run_real_play_probe.ps1`、`tests/RealPlayProbe.cs`、`tests/RealPlayProjectileInstanceArena.cs` 在 `a6b820f→de8a41c` 未被改；本轮不改测试。
- **#84 WIP 依赖声明**：基线含未验收 #84 WIP（#84 票仍 open）；若 #84 日后被判失败，本条依赖它的证据可能作废。
- **#77 依赖**：D1 的通用修复 owner=#77；未落地前本票 D1 记 `blocked-by-#77`，我不写兜底分支；#77 合入后我 rebase 复验。
- **#93 令牌**：`Mod.cs` 归 #93，不写。
- 构建不可复现：只报本次构建事实。

## 6. 风险 / 回滚 / 清理
- R1 `[RuntimeInitializeOnLoadMethod]` 未被调用（Mono/加载顺序）→ `OLDKING-HOOK installed=0` 或完全无日志；**停手报 sisyphus**，不自选替代安装点、不改共享文件。
- R2 幽灵精灵位置/深度偏差 → 仅用捕获的世界坐标+缩放+翻转+`UpdateZDepth`；偏差记录到日志并回退为"不做 D2"（P2 可整体删除，P1/P4 独立）。
- R3 patch 原生方法签名变化（`DropBossChildren` 为插件私有方法，`AIActor`/`BulletKingDeathController` 为原生）→ 全部走 `AccessTools.Method` 空值保护，安装失败只打日志。
- 回滚：删新文件即完全回滚（无共享文件改动）。
- 清理：`build/issue78/**` 为 gitignore 扫描产物，结束按需删除；不入库游戏日志/存档/构建产物。

## 7. 原生路线合规性（全量冻结令，2026-10-25）

按 7 条合规门逐条核旧王路线，结论：**route 不满足 (a)/(b)/(c)，且不是夹具能修的，属协议缺口**。

| 条 | 要求 | 旧王实际 | 判定 |
| --- | --- | --- | --- |
| a | 独立具名目录 + template 生成，`TargetFloor 1–5` = GO 的 `-BossRoomTargetFloor` | 旧王在 `CATHEDRALGEON`（Abbey，隐藏层），夹在 GUNGEON(2) 与 MINEGEON(3) 之间（`decompiled/GameManager.cs:966`）；`new_fixture.ps1:6` 与 `run_real_play_probe.ps1:18` 都是 `[ValidateRange(1,5)]` | ✗ 无对应电梯楼层 |
| b | `mode=native-elevator-direct-boss-room`、preview `transport=descend:warp-elevator` | 现协议只认该 mode（`RealPlayBossPresentationFixture.cs:417,478`）；Abbey 进入是楼层加载 | ✗ |
| c | 原生电梯直达 → 双端电梯口集合 → 真实 Boss 门 | Abbey 路线 = 电梯到二层 → 拿 `CathedralCrestItem`（受伤即掉）→ `CrestDoorController` 祭坛放冠 → `GameManager.DoMidgameSave(CATHEDRALGEON)` + `DelayedLoadCustomLevel(0.5f, tt_cathedral)`（`decompiled/CrestDoorController.cs:121-139`）→ Boss 门 | ✗ 非电梯，且多一段楼层加载 |
| d | 驱动保留原角色持枪/瞄准/移动/原生扳机 | 与路线无关，可沿用 `RealPlayBossRoomEntry` 门内驱动 | ○ |
| e | 观察器默认 INCOMPLETE；同一时刻一窗 | 遵循 | ○ |
| f | 双端 roomEntry 收据 roomName/bossGuid 一致、normalRoomsCleared=0、pinUsed=false | 字段可沿用，但 route 本身不合格 | ○（字段可沿用） |
| g | 双端收据同目录 + layout preflight | 遵循 | ○ |

- 旧资产**不可复用**：`tests/RealPlayBossPresentationOldKing.cs:1030` 是 `AIActor.Spawn(bossIntroOldKingPrefab, kingPoint, room, …)` 的直生路线（`tests/fixtures/boss-presentation/old-king/instance.json` 的 `route` 写的正是「隐藏路线 Abbey」），属冻结令点名的非合规路径；我不复用、不引用其证据、不改动它。
- 若未来要合规：需协议层新增 mode（例 `native-crest-door-secret-floor`）：transport 认 `route:crest-altar→load:tt_cathedral`（原生 `DelayedLoadCustomLevel`，仍禁 `AIActor.Spawn`/直接传送）；楼层语义由 `targetFloor` 换成 `targetTileset=CATHEDRALGEON`；收据要求不变；并需先验证「冠在二层是否 100% 生成、受伤掉冠如何规避」。这属共用夹具改造（template + `run_real_play_probe.ps1` + 新驱动），须 sisyphus/lead 先批协议并走 minos 签章，不是我这一票能定的。
- 同源受影响票：Oubliette(Blobulord)、Rat 等隐藏层 Boss 同样无电梯路径。

### 7.1 epoch 14 复核账（main `69bcc85`，2026-10-25，可复核）
- **main 实测**：`main`=`origin/main`=`HEAD`=`69bcc85abcaf588f54cb05083f6b56a875ce2f55`；本 lane 无 delta（`git diff --binary $(git merge-base main HEAD)..HEAD -- src tests` = 空，sha256 `e3b0c442…`、0 B、0 文件）。产品码已在 main：`git cat-file -e main:src/EtgMultiplayerOldKingPresentation.cs`=YES、`main:docs/current/issue78-oldking-prereg.md`=YES（rebase 时三条 lane 提交被识别为已上游并 drop，零冲突）。
- **route v2 生成器实测**（`tests/fixtures/boss-presentation-template/new_fixture.ps1`，main 版）：`kind=elevator-direct`；`steps`=`elevator`(index 0，`expect.floor=TargetFloor`,`allowRoomClears=false`) → `boss-door`(index 1，`expect.floor=TargetFloor`,`expect.bossGuid`);`bossDoorStep=1`;`gatherRequired=true`;`budgetSeconds=900`;`saveAdvance=false`;`multiActor=false`；`TargetFloor` 为 `[ValidateRange(1,8)]`。**词表里没有 `level-load`/`door` 等入口方式**（入口不因放宽层号而放宽）。
- **裁定（sisyphus，2026-10-25）**：本票 = **`BLOCKED(entry-capability)`**，与 #81（Oubliette）、#93（Bullet Hell）同类；记 `UNCOVERED(route:no-elevator-path)` + `NEEDS_NATIVE(route:secret-floor-abbey-pending-protocol)`，票保持 open。**`UNCOVERED` 是「能力缺口、可补」，不是「已尽力/不可达」**；**禁止**用 `TargetFloor=3` 等假路线凑夹具（第 3 层 Mines 无旧王）。
- **判据不变**：本次记账不改 N1–N5 的验收判据，也不把任何离线/健康读数当验收。
- **§9.4(a) 的证据态度**：`flows_base_001` 无 crest/abbey 注解 ⇒「生成保证只藏在注入数据」目前只是**待观测证伪/证实的假设**，不得当结论；将来用实机观测（多次进入统计生成率）判定。

## 9. 交给 #86 的 route 抽象清单（#78 只提需求，实现归 #86）

### 9.1 新增文件
- `tests/fixtures/boss-presentation-template/route.schema.json`：route 段 schema + `kind` 词表（`elevator|door|gate|level-load|boss-door`）+ 失败码表。
- `tests/fixtures/boss-presentation-old-king-abbey-room/`（由 template 生成）：`fixture.json`（含 route 段）、`run.ps1`（强制 mode）、`RealPlayBossPresentationOldKingAbbeyRoom.cs`（旧王专属观察器，默认 INCOMPLETE）、`README.md`、`issue-registration.md`。
- （可选，若 #86 需要独立执行器）`tests/RealPlayBossRouteCrestDoor.cs`：`level-load` 腿执行器 = 找 `CrestDoorController` → 交互放冠 → 等 `DelayedLoadCustomLevel(tt_cathedral)` 完成 → 记录 `routeSteps`。

### 9.2 修改文件
- `tests/fixtures/boss-presentation-template/new_fixture.ps1`：新增 `-RouteKind` / `-RouteTargetTileset` / `-RouteSteps`；`-TargetFloor` 改为仅 `kind=elevator` 必填。
- `tests/fixtures/boss-presentation-template/fixture.example.json`、`run.ps1`：加入 route 段与强制校验。
- `tests/run_real_play_probe.ps1`：`$BossRoomTargetFloor` 由 `[ValidateRange(1,5)]` 改为**条件必填**；新增 `-RouteKind/-RouteTargetTileset/-RouteSteps/-AllowSaveAdvance`；下发 `-etgm-boss-room-entry-route-kind|-route-target-tileset|-route-steps|-allow-save-advance`。
- `tests/RealPlayBossRoomEntry.cs`：路线执行抽象——`elevator` 沿用 `transport=descend:warp-elevator`；新增 `door/gate/level-load/boss-door` 腿；保留 `pinUsed=false`、`normalRoomsCleared=0`、`forbidden` 必含 `AIActor.Spawn`。
- `tests/test_boss_presentation_fixture.ps1`：`generator-elevator` 断言按 `route.kind` 分派；新增 route schema 校验与失败码断言。
- `tests/test_boss_presentation_oldking_native.ps1`（现为旧 spawn 驱动）：**不由我改**；建议 #86/owner 标记 retire 或改造成 route 驱动。

### 9.3 判据是否变化
- 收据：新增必填 `routeKind`、`routeSteps`、`targetTileset`、`damageTakenDuringRoute`；原有 `roomName/bossGuid/normalRoomsCleared/pinUsed/transport` 全部保留。
- 断言：`transport=descend:warp-elevator` 从「唯一合法」变成「`kind=elevator` 时必填」；新增 `kind` 词表校验、`routeSteps` 必须覆盖必需腿、`forbidden` 必含 `AIActor.Spawn`、`damageTakenDuringRoute=0`（crest 前置）。
- 产品 PASS/FAIL：**不变**（观察器仍默认 INCOMPLETE，#78 的 N1–N5 判据不动）。

### 9.4 前置验证结论（#78 侧，离线/只读）
- **(b) 受伤掉冠：已证**。`decompiled/HealthHaver.cs:681-683`：`if (damage > 0f && HasCrest) { HasCrest = false; }`（伤害管线内直接清标志）；另有 `decompiled/CathedralCrestItem.cs:14-18` 受伤即移除道具。⇒ route 必须带 `damageGuard`（`damageEnabled=false` 或路线段无敌）并让收据记 `damageTakenDuringRoute=0`；否则 #78 记 `UNCOVERED(route:precondition-unmet)`。
- **(a) 冠/石棺房生成保证：代码无法证明，资产侧已定位到具体 prefab**。运行时侧只有 `decompiled/CrestDoorController.cs:9-21`（`AltarRigidbody`/`SarcoRigidbody`/`CrestSprite`）、`GlobalItemIds.CathedralCrest=305`（`decompiled/GlobalItemIds.cs:21`）、`HealthHaver.HasCrest`（`decompiled/HealthHaver.cs:83`）；对 `decompiled/` 全量 grep `GungeonCrestStairs`/`CathedralEntrance`/`Cresto` **0 命中** ⇒ 没有「二层必生成」的代码路径。资产侧（UnityPy 只读）：`EtG_Data/StreamingAssets/Assets/shared_auto_002` 内含特殊房 prefab `Gungeon_Special_CathedralEntrance_01`，其对象 `GungeonCrestStairs` 挂 `CrestDoorController`（另有 `Cresto`、`Elevator_Departure_Cathedral`）；`flows_base_001` 的 `SharedInjectionData`/`DungeonFlow` 里没有任何 `crest/abbey/cathedral/altar/sarco/secret` 注解字符串 ⇒ 生成保证只藏在注入数据（`flowInjectionData`/`sharedInjectionData`）里，代码与资产扫描都不能判「100%」。⇒ #86 协议需补 `precondition:room-generated` 与失败码 `route:precondition-unmet`；若最终无法保证 100%，#78 记 `UNCOVERED(route:precondition-unmet)`。扫描脚本：`build/issue78/scan_crest.py|scan_crest2.py|scan_crest3.py|scan_flows.py|scan_names.py`（gitignore，仅本地，随时可重跑）。

## 8. 待 sisyphus 批（格式门 + 写域）
1. 批准 ② write_files（1 个新 src 文件 + 本 doc；无共享文件、无测试改动）。
2. 认可 §4.1 的自装方式（`RuntimeInitializeOnLoadMethod`）作为"惰性安装"，以及它在失败时的兜底流程。
3. 认可 D1=`blocked-by-#77`、D3=UNCOVERED/后续票、D2=本票实现。
4. 票面回写建议（你写票）：身份名 Old Bullet King、独立资源绑定表、N3 实为「开场王座升空」、原生记 `NEEDS_NATIVE(route:secret-floor-abbey-pending-protocol)` + `UNCOVERED(route:no-elevator-path)`。
5. 原生路线：已按裁定双记 `NEEDS_NATIVE(route:secret-floor-abbey-pending-protocol)` + `UNCOVERED(route:no-elevator-path)`；§9 的 route 抽象清单交 #86（我不实现第二套）。
