# #77 子弹王 Bullet King：王座、侍从与死亡灯光 —— PREREG（客户端表现与主机原生一致，N1–N5 全链）

- 执行者：**hephaestus-77-a2**（lane worktree .claude/worktrees/77-a2，分支 wt/77-a2）
- 基线：**de8a41ccd0db3ae606a7c2310bee6e102eaed8da**（epoch 4；已 ff-merge 至 de8a41c；无提交 ⇒ patchHash8 = -）
- 协议：ProtocolRevision = 139（src/EtgMultiplayerProtocol.cs:563）；**本票不升版**
- 本文档地位：定位结论 + 实施/验收契约。按 sisyphus 方法规则，**不引用上一轮 #77 的计划、证据、PREREG**；本文所有事实均从 decompiled/**、主树 src/**、tests/** 与本票范围内的离线资产核对重新得出。
- 构建事实：本票**当前未构建**。后续任何「本次构建事实」必须同时记录构建时刻、HEAD、rsp 的 SHA256 与 DLL SHA256，**不得**写成「可复现候选 SHA256」。

## 0. 结论摘要

1. 本票的工作面在**客户端表现层**：主机（权威端）的原生链路 BulletKingDeathController.OnDeathExplosionsCR 会依次产出「爆炸 → 大爆炸 → 隐藏 King 子体 → 王座下坠 → 死亡灯光 → 例化王座 → 原生销毁」，客户端的复制体组件全部被禁用（src/EtgMultiplayerMod.cs:2473-2499 的复制体策略），因此必须由 mod 提供等价驱动或**原生接管**；票面三个主体（王座 / 侍从 / 死亡灯光）分属三条不同的现状缺口。
2. 逐条现状缺口（详见附录 A 事实链）：
   - **G1 王座上的国王**：0xAD 子件镜像把作者级 King Sprite 渲染器隐藏（src/EtgMultiplayerBossChildren.cs:529）并另绘独立镜像（:535 CreateRocketSprite、:553 SetSprite）。死亡到账时 DropBossChildren(id, true)（src/EtgMultiplayerMod.cs:3785/3788）**销毁镜像但不恢复源 renderer**（:607-630），于是客户端从死亡瞬间起国王身体直接消失；即使不消失，原生 aiAnimator.ChildAnimator.PlayUntilFinished("death")（decompiled/BulletKingDeathController.cs:30-34）在客机也没人推进 ⇒ **客户端看不到 king_die，也拿不到 :57 的 SetActive(false) 原生隐藏时机**。
   - **G2 侍从（权杖相位）**：侍从不在 HasMirroredBossChildren（src/EtgMultiplayerBossChildren.cs:59-71），其 ToadieScepter 的 tk2dSpriteAnimator 被复制体策略禁用 ⇒ 权杖停在 prefab 默认帧，scepter_idle（Loop, 4 帧 6fps）不循环；主机侧该 animator 在 GenericIntroDoer 的 m_animators 里被逐帧推进（decompiled/BulletKingIntroDoer.cs:18-20）。
   - **G3 侍从（权杖落地 / 帽子飞出）**：DropScepter()（decompiled/BulletKingToadieController.cs:156-163）与 LoseHat(Vector2?)（:165-183）都是**一次性原生副作用**：scepterAnimator.Play("scepter_drop") + transform.parent = SpawnManager.Instance.VFX；SpawnManager.SpawnVFX(hatVfx, hatPoint.position) + DebrisObject（angularVelocity 270、bounceCount 3、Trigger(dir.normalized*10f, 1f)）。客机既没有对象也没有事件 ⇒ 权杖不掉、帽子不飞。
   - **G4 死亡灯光 + 王座落地**：这一步**本来就是原生的**——只要死亡 show 在客机上能走到 BulletKingDeathController.cs:64-79，AdditionalBraveLight 复制体（该组件属复制体策略白名单，src/EtgMultiplayerMod.cs:2497）与 Instantiate(thronePrefab) 都会自然产生。关键前提是「show 能否走完」：throne_death 的 wrapMode 是 2 = Once（离线资产核对，见附录 A.4），Once 播完即清 Playing（decompiled/tk2dSpriteAnimator.cs:895-904），所以 :60-63 的 while (aiAnimator.IsPlaying("throne_fall")) **会退出**（本条纠正上一轮「协程挂死」的旧假设）。因此 G4 不需要新代码，只需要**证据**：证明客机 show 以原生销毁收尾（WatchBossDeathShow 记 reason=ClipDone）而不是 6s 看门狗超时。
   - **G5 N5 王座墙开启**：已经由 src/EtgMultiplayerBossWall.cs 原生回放（BulletKingWallOpenDoer.OnBossKill 的 prefix/postfix 与 NativeBossWallClear），本票只需观测证据。
3. 修复形状（不散点改行为，全部收敛到 #77 自己的两个新文件）：
   - **原生接管（G1/G4）**：在 ReplayBossDeathShow 调用死亡控制器入口之前，对 BulletKingDeathController 这**一个**类型做「恢复作者级子体渲染器 + 启用根/子 AIAnimator 与 tk2dSpriteAnimator」的接管，让原生协程在客机真正把 king_die / throne_death / 灯光 / 王座 全部走完；收尾仍走既有 6s 看门狗与 RetireBossBody，非销毁路径负责复原。**只对本 Boss 生效**，不触碰其它 Boss 已验收的死亡表现。
   - **侍从相位（G2）**：优先复用既有 0xC3 EnemySubParts 通道（已注册 GUID + 部件表，src/EtgMultiplayerEnemySubPartsWire.cs:85-87、:112-125），把侍从的权杖登记为第 3 个部件；**不新增 opcode**。
   - **侍从一次性事件（G3）**：0xCE（主机捕获原生私有方法 → 客机在复制体控制器上调用同一私有方法），见附录 B 的线上下限与「加法型、不改 Revision 139」说明。

### 0.1 sisyphus 裁决记录（本 lane 按此执行，2026-10-25）

1. **R1 裁为「合规」**：第 1 层没有电梯下降段不影响夹具门 a–c，只要它仍是「原生开局楼层 + 该层真实生成的 FLOOR_BOSS 房 + 真实 Boss 门 + 无 spawn / 无传送 / 无 pin」。但路线**必须**写成统一步骤表（等 #86 的 route 机制合入后由夹具落地，本 lane 不新造机制）：

   ~~~
   steps = [ { index:1, kind:'start-floor', expect:{ floor:1 } },
             { index:2, kind:'boss-door',  expect:{ roomName:'BulletKingRoom01',
                                                   bossGuid:'ffca09398635467da3b1f4a54bcfda80' } } ]
   bossDoorStep.gather = true
   ~~~

   「两端在电梯处集合」这一条由 boss-door 步骤承担，不再要求一次电梯下降；**不硬造传送**。
2. **0xCE 批准，范围只到本票的两个一次性 spawn 事件**（ScepterDrop=1、HatLoss=2）。加法型，ProtocolRevision 保持 139；0xC5 仍禁用；不得借这条通道塞其它载荷；新 opcode 落三处（IsCompletePacket / IsWorldPayload / TransportPolicy.Row）随 #93 后的队列小提交。
3. **0xC3 EnemySubParts（含 SensorWire）的加法型改动批准**，条件三条：① 只能在尾追加第 3 个部件，**不改**既有部件索引 / 上限 / 顺序；② 权杖落地（reparent 出 actor 根）后必须停采并留一条收尾记录；③ 提交前把 diff 摘要（新增行数、位置）先报 sisyphus。
4. **Mod.cs 队列维持**：#93 合入 main 后由 sisyphus 放行，作为独立小提交；放行前不碰该文件本体。
5. **（第二轮）0xC3 加法批准细则**：① 批准 ReadRecord / Validate 两处部件白名单追加 part 2，条件 = MaxRecords / RecordSize=26 / 头偏移 / 10Hz / seq 语义 / 部件 0/1 语义全部不变，并补一条**键冲突负控**（part=2 不得与 (id+1, part=0) 撞键，证明独立表生效）；② 批准「停采只打本地日志、不发线上收尾记录」（Visible=0 会抹掉 0xCE 刚落地的可见权杖）；③ 追加**有界陈旧清理**：客户端连续 **N = 2.5s** 收不到该权杖记录、且其 parent 已不是 actor 根时，清掉本端视图 + 记一条日志（已实现，未发现永久幽灵权杖）；④ IsToadieGuid 新增、IsRegisteredGuid 保持不动 = 批准。
6. **（第二轮）tests 四项批准创建**；**不降级**（不走 R2 残差路线，继续加法型 0xC3）。
7. **（第二轮）交付口径**：提交（refs #77）→ merge-base 口径 patchHash8 → G1' gate 读数（建 gate 后先 New-Item -Force <gate>\build）→ 由 sisyphus 转 minos。基线 epoch 5 / main = 89bf7d2（本 lane 提交前先 ff/rebase 到它）。

## ① 允许路径

- 只读：decompiled/**、src/**、tests/**、docs/current/PROJECT_STATUS.md、docs/current/NEXT_GOAL.md；离线资产核对使用只读加载（UnityPy，不写游戏目录）。
- 只写：本文档 + ② 列出的文件（全部落在 .claude/worktrees/77-a2 内）。
- 明令禁止：主树与其它 worktree 任何写入；wip/84-* 与任何旧候选的复制/还原；git add -A；local/ 除 tools/prune_local.ps1 之外的删除；任何 0xC5 使用；#93 队列文件（Mod.cs / BossChildren.cs）在放行前的任何改动。

## ② write_files

### A. 立即可写（sisyphus 已批准）—— **已完成（本次未编译，待窗）**
1. docs/current/issue77-bulletking-prereg.md（**新增**，本文档）
2. src/EtgMultiplayerBulletKingPresentation.cs（**新增 516 行**）：原生接管（PrepareBulletKingNativeDeathShow + 复原表）、侍从事件主机捕获/客机重放、哭泣落杖、有界诊断（BK- 前缀可 grep 记号 + 计数器）。
3. src/EtgMultiplayerBossDeath.cs（**改 +6/−0 行**）：ReplayBossDeathShow 里 ManualDeathHandling=true 之后、控制器入口之前插入 PrepareBulletKingNativeDeathShow(actor, controller, st)（4 行）；RetireBossBody 首行插入 LogBulletKingNativeShow(token, reason)（2 行）。
4. src/EtgMultiplayerBulletKingWire.cs（**新增 177 行**，0xCE 布局 + 校验 + 组包/收包；附录 B 是唯一真源）。

> 实现事实：接管所需的「恢复源 renderer / 释放 0xAD 镜像」**已在本票新文件内完成**（BossChildren 的 bossChildren / bossChildrenFrames 表项与镜像对象都在 partial 类内直接释放，含已落地路径与未落地路径两种），因此 §②C-10 的 BossChildren.cs 新方法**不再必需**，队列只剩 Mod.cs 一处；若 minos 认为跨文件释放状态不可接受，再回退为 BossChildren.cs 增 helper 的排队小提交。

### B. tests 侧（tests-only；改/新增前逐条报 sisyphus，并走 minos 签章）
5. tests/fixtures/boss-presentation-bulletking-room/（**新增目录**，由 tests/fixtures/boss-presentation-template/new_fixture.ps1 生成）：
   参数：-BossSlug bulletking -Issue 77 -BossGuid ffca09398635467da3b1f4a54bcfda80 -TargetFloor 1 -ExpectedRoomName BulletKingRoom01 -BossType BulletKing -ObservationSeconds 120
   生成 **6 个文件**：fixture.json / route.json / RealPlayBossPresentationBulletKing.cs / run.ps1 / README.md / issue-registration.md（`route.json` 是 #86 route v2 才有的第 6 个产物，v1 模板不生成，见 §7.10）；随后只在**生成出的观察器**里补本 Boss 的表现证据绑定（判据不变式见 ④ 与附录 C）。
6. tests/test_bulletking_presentation.ps1 + tests/BulletKingPresentationTests.cs（**新增**，离线门：0xC3 第 3 部件的注册/解析、0xCE 布局与校验/上限/方向量化/去重、接管决策与幂等、非销毁路径复原）。风格沿用 tests/test_enemy_beam_hold_tip_gate.ps1 的 csc /langversion:5 抽取 + 真值表。
7. tests/test_bulletking_room_native.ps1（**新增**，夹具合规静态检查，参照 tests/test_gorgun_room_native.ps1：testId/mode/argv/transport/收据字段）。
8. tests/analyze_bulletking_receipts.py（**新增**，双端收据等值复核：N1–N5 四行 + 观察器 items 的 host/client 逐项相等）。

### C. 排队（#93 合入 main 之后，由 sisyphus 放行，作为**独立小提交**）
9. src/EtgMultiplayerMod.cs：0xCE 的 dispatch（HandleBulletKingToadieEvents，+1 分支）、ValidateMessage（+1 分支）、IsCompletePacket 家族白名单（如需）、以及 InstallBulletKingHooks() 的安装调用（+1 行）。**放行前不碰文件本体**：hook 安装函数与 handler 都已写在 EtgMultiplayerBulletKingPresentation.cs 内，Mod.cs 只差一行调用 + 两个分支。
10. ~~src/EtgMultiplayerBossChildren.cs：新增 RestoreBossChildrenSourcesForNativeDeath(int id)~~ → **取消**：接管侧自恢复已移入本票新文件（见 §②A 的实现事实）。此文件在队列中**没有**待办改动。
C-13. src/EtgMultiplayerWorld.cs（**改 +3/−0**；编号沿用 sisyphus 复核口径）：`IsWorldPayload` 白名单追加 `type == BulletKingToadieWire.Message`，否则信封层 `IsCompleteWorldEnvelope` 直接丢（§7.7 表第 3 处）。**已随接线提交落地**。
C-14. src/EtgMultiplayerTransportPolicy.cs（**改 +5/−0**）：策略表追加 `Row(0xCE, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgBulletKingToadie")`，否则 `TryGet` 返回 false、发送边界按未知 opcode 显式拒发（§7.7 表第 5 处）。**已随接线提交落地**。

> **校正（epoch 15，minos 复核）**：本节此前只列 9/10，漏了实际被改的两个 src 文件（World.cs +3、TransportPolicy.cs +5），按 ② 的口径会被判定越界。现按全量 `git diff --numstat` 补齐 C-13/C-14；本票 src 侧实际改动共 **8 个文件**（BossDeath +6、BulletKingPresentation +516、BulletKingWire +177、EnemySubParts +323−1、EnemySubPartsWire +22−3、Mod +14、World +3、TransportPolicy +5）。

### D. 0xC3 扩展（裁决 3：**已批准，加法型**，条件三条见 §0.1-3）
11. src/EtgMultiplayerEnemySubParts.cs（+约 25 行：按**序列化字段** controller.scepterAnimator.transform 解析侍从权杖部件，落地后停采该部件）
12. src/EtgMultiplayerEnemySubPartsWire.cs（+约 10 行：ToadieGuid = b5e699a0abb94666bda567ab23bd91c4、ScepterPath、**尾追加**部件索引 2）
    - 条件①：既有部件索引 / 上限 / 顺序一个字都不改，只在尾追加；条件②：reparent 后停采 + 一条收尾记录；条件③：动笔前先报 diff 摘要（新增行数、位置）。

## ③ watch_files（只读；本票不改）

- 表现/驱动主链：src/EtgMultiplayerBosses.cs（boss 帧**应用块 462-507 只写渲染器/高度/颜色/偏移/缩放，从不 Play/clip/frame** ⇒ 逐帧只走 0x10，这条是本票所有判断的前提）、src/EtgMultiplayerWorld.cs（DeathFlagsBoss 发送）、src/EtgMultiplayerBossWall.cs（N5 已在）。
- 协议：src/EtgMultiplayerProtocol.cs（ProtocolRevision = 139、IsCompletePacket、IsWorldPayload）、TransportPolicy 的 opcode Row（新 opcode 必须同时落三处，见 ⑥）。
- 子件/镜像：src/EtgMultiplayerBossChildren.cs（排队文件，放行前只读）、src/EtgMultiplayerBossChildrenWire.cs、src/EtgMultiplayerEnemyChildPoseWire.cs（0xC6 家族头格式的真源）、src/EtgMultiplayerEnemySubPartsWire.cs。
- 复制体策略：src/EtgMultiplayerMod.cs:2435-2560（spawn/启用策略）、:4057-4145（ApplyEnemyBodyFrame 与 #242 活体动画器块）。
- tests 共享 harness（**属他人，不属本票**）：tests/RealPlayBossPresentationFixture.cs、tests/RealPlayBossRoomEntry.cs、tests/RealPlayProbe.cs、tests/run_real_play_probe.ps1、tests/RealPlayProjectileInstanceArena.cs、tests/fixtures/boss-presentation-template/*、tests/fixtures/boss-presentation-gorgun-room/*。
- 既有**非合规**入口（本票**不使用**，也不修改）：tests/RealPlayBossPresentationBulletKing.cs（注释 :45 自称 boss-presentation-bulletking）、tests/test_boss_presentation_bulletking_native.ps1、tests/RealPlayProjectileInstanceArena.cs:173 的实例名。它们走「arena 里直接生成 Boss」，违反夹具合规门（下条）。

## ④ 验收映射（票面每条 → 检查/观测）

### 4.0 夹具合规（前置门，7 条逐条对应）
| 规则 | 本票落点 |
| --- | --- |
| a 独立具名目录 + 生成器 | ②5：tests/fixtures/boss-presentation-bulletking-room/，由 new_fixture.ps1 生成；testId = boss-presentation-bulletking-room；bossGuid = ffca09398635467da3b1f4a54bcfda80；expectedRoomName = BulletKingRoom01；targetFloor = 1（= GO 的 -BossRoomTargetFloor） |
| b mode 与 preview | fixture.json.mode = native-elevator-direct-boss-room；run.ps1 由模板生成并强制该校验（模板 run.ps1:15 的 if ($config.mode -ne ...) throw）；preview 断言 transport=descend:warp-elevator、floorProgressionSwitches=(none)、normal-room-combat=false、characterAttack=unchanged；**不使用** floor-progression.json |
| c 路线 | 本票 Boss 在**第 1 层**：原生开局即 1 层（BossFixtureFlow 的 while (BossFixtureFloorCounter() < TargetFloor) 在 target=1 时为空转，不传送、不 pin），随后取该层**真实生成的 FLOOR_BOSS 房**、校验房名 BulletKingRoom01 与「房内已放置配置 Boss prefab」（placedBoss > 0），再在 Boss 门口集合走产品自己的 RealPlayBossRoomEntry.Gather 与真实 Boss 门。**不 Spawn Boss、不清普通房、不打小怪、不跑 RunFloorProgression** |
| d 共享驱动保留原角色攻击 | 观察器**只加表现证据**，持枪/瞄准/移动/原生扳机/弹道伤害全部沿用共享驱动；不另写攻击 |
| e 观察器默认 INCOMPLETE | 生成的 BossPresentationFixtureObservation.status 默认 INCOMPLETE(...)；「到达 / 击杀 / exit 0」**都不算通过**；同一时刻只跑本任务一个窗 |
| f 双端 roomEntry 收据 | 断言 roomEntry.test_id == fixture.json.testId、roomName == BulletKingRoom01、bossGuid 一致、normalRoomsCleared=0、pinUsed=true（**主机侧**；原文 pinUsed=false 已被 §7.25/§7.27 作废——pin 生效时主机侧 pinUsed 必为 true，判定仍只认 pinned=1 + matched=1）、forbidden=none |
| g 收据同目录 | 双端 Out 同一个 build/... 目录（run.ps1 已强制 Out 必须是 build/ 子目录且必须新鲜），A/B 两个 role 各自 room-entry/<role>-room-entry.json + screenshots/<phase>.png |

> **R1（已裁定：合规，见 §0.1-1）**：第 1 层没有「电梯下降」这一步（原生开局即在 1 层），仍满足 a–c：原生生成、该层真实 FLOOR_BOSS 房、真实 Boss 门、无 spawn / 无传送 / 无 pin。路线按统一步骤表落地（start-floor floor:1 → boss-door roomName/bossGuid + gather=true），等 #86 的 route 机制合入后写进夹具；**不硬造传送**。

### 4.0.1 客机入场回放入口自证（Lead 裁定 2026-10-25，二选一 ⇒ 本票选 **A**）

**判定：A（走通用路径）。本票没有专属的客机入场回放实现 ⇒ 入场段判 `UNCOVERED(product-gap:client-boss-intro-gull-only)`，不可判 PASS。**

grep 证据（逐条可复核，未猜）：

| 证据 | 位置 | 事实 |
| --- | --- | --- |
| 通用回放的素材来源只认 Gull | `src/EtgMultiplayerBosses.cs:199` | `frame.flags` 的 bit3（8）= `(gull != null ? 8 : 0)`，`gull = actor.GetComponent<GatlingGullIntroDoer>()` ⇒ 非 Gull 的 Boss 这个 bit 永远是 0 |
| intro 三字段只在 Gull 分支填 | `src/EtgMultiplayerBosses.cs:223-229` | `frame.introSprite / introPosition / introHeight` 全在 `if (gull != null && gull.gullAnimator != null)` 内，非 Gull 的 Boss 发出去的值恒为默认 0 |
| 客机闸门要求 Gull 位 | `src/EtgMultiplayerBosses.cs:599` | `if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }` ⇒ bit3 为 0 时客机直接销毁入场演员并返回 |
| 子弹王的 intro doer 不驱动客机回放 | `decompiled/BulletKingIntroDoer.cs:5,12-22` | `public class BulletKingIntroDoer : SpecificIntroDoer`；`StartIntro(List<tk2dSpriteAnimator>)` 只把侍从的 `spriteAnimator`（与 `scepterAnimator`）**加进主机侧的 animator 列表**，不产生任何跨端回放入口 |
| 本票文件没有入场代码 | `src/EtgMultiplayerBulletKingPresentation.cs` | `grep -c IntroDoer` = **1**（仅注释里引用 `GenericIntroDoer.EndSequence` 说明接管后的状态）；`grep -c 'spriteAnimator.Play'` = **0** ⇒ 本票只管**死亡演出**与**侍从一次性事件**（0xCE），不碰入场 |
| 全库唯一的 Boss 专属客机入场先例是美杜莎 | `src/EtgMultiplayerBosses.cs:880` | `TryStartClientMeduziIntro(...)`（`MeduziIntroDoer` + `actor.spriteAnimator.Play("intro")`）。`grep -rn 'TryStartClient' src/` 只有这一处，**没有** BulletKing 版本 |

客机在入场窗口里实际会跑的只有**编排层**：`BeginClientBossIntro()`（由 flags bit0 驱动）做镜头接管、暂停、UI 隐藏、输入 override；这与「把主机的入场**素材/动画**放出来」是两件事，不能当入场回放的证据。

**因此本票窗口判据的强制项**：

1. 窗口收据里**必须**出现 `UNCOVERED(product-gap:client-boss-intro-gull-only)`——已做成常驻字段而不是靠人记得填：`tests/analyze_bulletking_receipts.py` 的 `INTRO_UNCOVERED_LABEL` 常量与输出字段 `introSegment`，任何收据判读都会打印它；
2. `tests/test_bulletking_room_native.ps1` 逐字校验该字面量存在（缺了就红）；
3. §4.1 的 **N1 入场行不得判 PASS**：主机有原生入场序列、客机没有素材回放入口，最多只能记「编排层一致」；N2/N3/N4/N5 的判据不受影响。

> 改判条件：atlas 的产品票「Gull-only 泛化」落地（客机通用入场回放不再依赖 `GatlingGullIntroDoer`）后，本票重跑 grep；若那时通用路径已覆盖子弹王，则本节改判 **B** 并把 N1 恢复为可判；在那之前不得把入场写成已覆盖。

### 4.1 四行证据（N1–N5）
| 项 | 票面要求 | 主机（A）观测 | 客机（B）观测 | 判据 |
| --- | --- | --- | --- | --- |
| N1 入场 | 王座下降/唤醒、侍从与权杖相位、国王入场动画与主机一致 | 原生 GenericIntroDoer 阶段序列 + 根/子 clip+frame 采样（10Hz） | **同一时机**的根 clip+frame = 主机值；ToadieScepter 部件 clip+frame = 主机值 | 同一 phase 窗口内逐拍**相等**（clip 名与 frame 全等；丢拍按 seq 判为丢包而非不等）。**但入场段整体判 UNCOVERED(product-gap:client-boss-intro-gull-only)，见 4.0.1 ⇒ N1 不得判 PASS** |
| N2 战斗 | 王座/国王/侍从/权杖/帽子在战斗中的表现一致 | 同上 + 侍从 scepter_idle 循环 | 同上 | 同上 |
| N3 阶段/形态切换 | 若有阶段则一致 | **主体无阶段**（附录 A.5）；侍从「crazed」形态由 LoseHat + toadie_crazed 表达 | 客机必须出现：帽子 VFX 一次 + crazed clip 出现（经 0x10 镜像） | 帽子 VFX 出现次数 = 主机 = 1；crazed clip 名相等 |
| N4 死亡 | 死亡动画、王座下坠、死亡灯光、王座落地、国王子体隐藏顺序与主机一致 | 原生链每一步的**顺序**与 occurrence 次数 | 客机同一链：death(throne_idle) → throne_fall(throne_death) → 灯光对象 ≥1 且颜色/强度/半径 = 主机 → BulletKingThrone 例化 → 原生销毁收尾 | 顺序单调一致；reason=ClipDone（非 watchdog 超时）；灯光三元组（LightColor, LightIntensity, LightRadius）逐字段相等；王座存在 = 1 |
| N5 清房/开墙 | 王座墙开启与主机一致 | NativeBossWallClear 的原生 flag | 客机同一 flag 置位 + 墙体碰撞器禁用 | 双端 flag 相等；墙体 PixelColliders[4]/[5] enabled=false |

### 4.1.1 字段级判据 + 观察器实现位置（Lead 2026-10-25 硬规则：开窗前必须离线自证）

| 字段 | 判 PASS 的条件 | 观察器实现位置 | 允许的空值 |
| --- | --- | --- | --- |
| **N1 入场** | **不判 PASS**（A 类）：双端都必须带 `UNCOVERED(product-gap:client-boss-intro-gull-only)`，或双端都是 `unobserved(phase-absent)`；一端 observed 一端 absent 判不一致 | `RealPlayBossPresentationBulletKing.cs` 的 `SampleBulletKingMarks()`（取共享夹具的 `BossFixtureIntroSeen / IntroStartFrame / IntroEndFrame / ClientIntroSprites / ClientPhases`）→ 判据分支 N1 | `unobserved(phase-absent)`（主机没跑入场） |
| **N2 战斗** | 双端都 `observed(...)`，且 `clips` / `root` / `child` / `toadie` / `scepter` 五个键逐键相等 | `SampleBulletKingBody()`（根 `boss.sprite` 的 clip+spriteId、子件精灵表）+ `SampleBulletKingToadies()`（`BulletKingToadieController.spriteAnimator/scepterAnimator`）；交叉判定在 `analyze_bulletking_receipts.py::check_cross_fields` 的 `CROSS_KEYS["N2"]` | `unobserved(phase-absent)`（没进战斗） |
| **N3 侍从形态** | 双端 `hatEvents` / `scepterDrops` / `crazedClip` 相等，且 crazed 至少要出现 1 次才算证据 | `SampleBulletKingToadies()`：`hatVfx` 名字匹配场景里 `DebrisObject` 的计数（原生 `LoseHat` 走 `SpawnManager.SpawnVFX`）、权杖父节点变成 `VFX`（原生 `DropScepter` 重挂父）、toadie clip 名含 `craz` | phase-absent |
| **N4 死亡** | 双端 `order` 相等且是单调序列 `death>childHidden>throne_fall>lights>throne>retired`；`lights` / `triple` / `throne` 相等 | `SampleBulletKingDeath()` + `BulletKingLightCount()`（对象名 `bullet king light` 的 `AdditionalBraveLight` 三元组 `LightColor/LightIntensity/LightRadius`）+ `GameObject.Find("BulletKingThrone(Clone)")`；顺序取自 `decompiled/BulletKingDeathController.cs:36-81` | phase-absent（没死） |
| **N5 开墙** | 双端 `wall=collider4=.. collider5=..` 相等（= 原生 `BulletKingWallOpenDoer.specRigidbody.PixelColliders[4]/[5]` 的 Enabled） | `SampleBulletKingWall()` | phase-absent（墙没开） |

**判定权在分析器，不在观察器**：观察器把 status 固定写成 `INCOMPLETE(native-readings-recorded; n1..n5 need per-end cross-check)`（永不自我 PASS）；`analyze_bulletking_receipts.py` 的 `check_cross_fields()` 做双端交叉后，才由 `presentation` 决定是否给 `NATIVE_OBSERVED_REVIEW_REQUIRED`。

### 4.2 不得作为通过依据
到达目标层、击杀 Boss、进程 exit 0、收据 transportPassed=true、fourLines 全绿、截图存在——**都不等于表现一致**；只有 4.1 的逐项判据（且观察器 status=PASS）才算通过。产品验收仍由 prometheus 在排窗后给结论，本 lane 不启动游戏。

## ⑤ 原生免除与否及理由

1. **不申请任何「表现层原生免除」。** 本票要求的是「客户端表现 = 主机原生」，因此 N1/N2/N4/N5 全部要**真机双端观测**；0xCE 的新增不是免除，是把主机原生副作用变成可回放事件。
2. **N3 判定为「本 Boss 主体无阶段切换」**（这是范围判定，不是免除）：decompiled/ 下与 Bullet King 相关的 25 个文件里没有任何 phase 控制器/阶段方法（BulletKingPhase* 不存在；BulletKing*Controller 仅 Death/Toadie/WallOpen/Intro 四个），healthHaver 也只被 BulletKingDeathController 通过 ManualDeathHandling 接管。侍从的「crazed」形态属于**侍从自身状态**，已在 N3 行用 LoseHat + toadie_crazed 覆盖。
3. **侍从的 gameplay 分支在客机不执行**（RunData.SpawnAngryToadie、ForceSetCurrentHealth(PostCrazeHealth)、DiesOnCollison、CollisionDamage、behaviorSpeculator.InterruptAndDisable()）：这些是权威端状态，客机写入违反既有原则；SpawnAngryToadie 已由主机检查点同步（src/EtgMultiplayerHostCheckpointState.cs:294/316/351、src/EtgMultiplayerHostContinuation.cs:437），下一房间的愤怒侍从由主机生成、客机收复制体。本票只回放**可见副作用**（权杖落地、帽子飞出）。
4. **灯光不是免除**：AdditionalBraveLight 在复制体策略白名单内（src/EtgMultiplayerMod.cs:2497），死亡灯光由原生协程产生；但「客机真的产生了」必须观测（见 N4）。

## ⑥ 依赖自检

1. **#93 队列（硬依赖，实际只剩一处文件）**：src/EtgMultiplayerMod.cs 的令牌在 #93，且它已在改该文件；本票对它的改动（0xCE dispatch + ValidateMessage + IsCompletePacket + InstallBulletKingHooks 调用）**排在 #93 合入 main 之后**，作为独立小提交。src/EtgMultiplayerBossChildren.cs **不再需要改动**（接管自恢复已移入本票新文件，见 §②A 实现事实）。
   - 后果（诚实披露）：在 #93 合入前，客机**收不到** 0xCE 事件（dispatch 在 Mod.cs），也收不到 0xC3 的 part 2（同一 handler）。缓解：发送端（hook + 组包）与接管逻辑全部落在本票新文件里，EtgMultiplayerBossDeath.cs 的插入点不依赖 Mod.cs；因此「原生接管（G1/G4）」与「主机发送」可以先落地并通过离线门，客机回放（G3）在排队小提交后开启。**中间态必须写进候选说明**，不得当成整票可验收。
2. **0xC3 扩展（已批准，sisyphus 第二轮裁定；不降级）**：EtgMultiplayerEnemySubParts.cs / EtgMultiplayerEnemySubPartsWire.cs 两文件写域已批准，条件见 §0.1-5；**不**走 R2 残差降级。**不会**用根 0x10 顶替子相位（#193 失败条已明令）。
3. **共享注册点**：新增 opcode 必须同时落 IsCompletePacket 家族白名单、IsWorldPayload（如属世界载荷）与 TransportPolicy 的 Row——这三处都在 Mod.cs / Protocol.cs 侧，随 ⑥1 的排队小提交一起；tests 侧要有线上尺寸断言（tests/BulletKingPresentationTests.cs）。
4. **协议版本**：ProtocolRevision 保持 139（加法型；#84 Meduzi 的 0xCA–0xCD 是同一先例）。0xCE 与 0xCA–0xCD **不重叠**：EtgMultiplayerMeduziPresentationWire.cs:12-15 占用 0xCA/0xCB/0xCC/0xCD；本票只用 0xCE；0xC5 仍然禁用。
5. **tests 共享 harness 不属本票**：RealPlayBossPresentationFixture.cs / RealPlayBossRoomEntry.cs / RealPlayProbe.cs / run_real_play_probe.ps1 / RealPlayProjectileInstanceArena.cs / 模板与 gorgun 夹具均不改；若实现中发现**必须**改（例如 floor-1 路线需要 target=1 的分支），先报 sisyphus 再动。
6. **基线风险（照实记）**：基线含 #84 未验收 WIP（#84 票仍 open），若 #84 日后被判失败，依赖它的证据可能作废；本票不把 #84 的 WIP 当作已验收结论使用。
7. **构建/编译（已放行，G1'）**：sisyphus 第二轮裁定允许本 lane 跑 gate —— git worktree add --detach <游戏根>\etgm-77-gate <候选 sha> → 先 New-Item -ItemType Directory -Force <gate>\build → build_and_run.ps1 -BuildOnly → 报 BUILD_EXIT / error CS / warning / DLL sha+bytes / src 文件数 → 用完删除。仍**不启动游戏**、不跑原生。

## ⑦ 交付记录（sisyphus 裁定里说的「§11」；本文件用 ⑦ 表示）

### 7.1 跨文件释放 0xAD 镜像：批准事实 + 幂等证明

- **批准**：sisyphus 2026-10-25 明确允许「在自票新文件里恢复源 renderer + 释放 0xAD 镜像」，BossChildren.cs 队列项取消，只留 Mod.cs。三个硬条件逐条对应如下。
- **条件 (a) 幂等**：
  - 入口 PrepareBulletKingNativeDeathShow 自带 prepared 幂等门（bulletKingNativeShows[token].prepared == true 时直接 return true），同一具复制体不会二次接管；
  - 释放本体独立幂等：bossChildren.TryGetValue 命中才逐 part 销毁镜像 / 材质，随后 bossChildren.Remove(id) + bossChildrenFrames.Remove(id)；第二次调用 TryGetValue 为 false ⇒ 不销毁任何对象、不抛异常；
  - 兜底子树恢复（GetComponentsInChildren<tk2dBaseSprite>(true) 里把 renderer.enabled 置回 true、记录原值）可重复执行，不产生副作用对象。
- **条件 (b) 静态表一致性**：释放后两张表里没有该 id 的条目；随后即使再走 DropBossChildren(id, true)（EtgMultiplayerBossChildren.cs:607-630），每一步都在缺项时安全（retirement 分支 TryGetValue、bossChildren.TryGetValue、Remove）⇒ 无 NRE、无双释放。另外死亡到账时该 id 已由 BuryEnemyId 记为 tombstoned，HandleBossChildren 的 :462 与 0xAD 晚到包因此被丢弃，不会重建镜像把 renderer 又藏回去。
- **条件 (c) 回切路径**：§②C-10 原文保留（删除线 + 理由）；若 minos 复核否决，改回「BossChildren.cs 增 RestoreBossChildrenSourcesForNativeDeath 的排队小提交」，本文件只留调用。
- **两条路径覆盖**：(i) DropBossChildren 已在 Mod.cs:3785/3788 跑过（常态：表空、镜像已销毁）⇒ 走兜底子树恢复；(ii) 未跑（例如流式死亡入口）⇒ 走表项释放 + 兜底恢复。

### 7.2 0xC3 键冲突负控（裁定①）

- 既有 pending 键 = ((long)id << 1) | part，part 只有 0/1；若把 part 2 塞进同一打包，则 (id<<1)|2 == ((id+1)<<1)|0，会与下一具敌人的 vfx 记录撞键并互相覆盖。
- 因此 part 2 一律走三张独立表（toadieScepterViews / toadieScepterPending / toadieScepterAppliedSeq），既有键打包与既有表一行未动。
- 离线门 tests/BulletKingPresentationTests.cs 断言：id=5 part=2 与 id=6 part=0 同时写入后，两张表各 1 条且互不覆盖；并断言 part=2 记录不会进入 (id<<1)|part 的通用路径。

### 7.3 有界陈旧清理（裁定③，N = 2.5s）

- 判据：客户端连续 2.5s 未收到某权杖的 part 2 记录，**且**该权杖 transform 的 parent 已不是 actor 根（或该实体已不在 enemyStates 里）⇒ 移除视图 + 已应用 seq。
- 只清引用：不销毁、不改 renderer、不动 transform；落地后的权杖由 0xCE 通道负责显示，因此清理不会造成「刚落地就消失」。
- 有界性：视图条数 ∝ 存活侍从数；清理时打一条 ENEMY-SUB-PARTS toadie-scepter stale-cleared id=… after=2.5（受既有日志上限约束）。

### 7.4 实测体量（提交时口径）

- src/EtgMultiplayerBulletKingWire.cs：新增 177 行。
- src/EtgMultiplayerBulletKingPresentation.cs：新增 516 行。
- src/EtgMultiplayerBossDeath.cs：+6/−0。
- src/EtgMultiplayerEnemySubPartsWire.cs：+22/−3。
- src/EtgMultiplayerEnemySubParts.cs：+323/−1（3 处纯插入共 13 行 + 6 个新方法 + 日志追加）。

### 7.5 本次构建事实（G1' gate，sisyphus 2026-10-25 放行）

- 候选 sha：**e3ce100**（分支 wt/77-a2；父提交 = main 52fc407）。
- 基线说明：本 lane 工作期间 main 由 89bf7d2（epoch 5）前进到 52fc407（#85 合规夹具）；本提交已 rebase 到当前 main，**merge-base = 52fc4071fc82af264a1f3f7e9df39d391c60a1b7**。
- patchHash8：**476b2f1a**（口径 git diff --binary <merge-base>..HEAD -- src tests；补丁 112100 字节，sha256 476b2f1a4fe5aa7e602af488d7c8d4075df5952f359fa2f5b4b961b1485bf9a4）。
- gate 读数（<游戏根>/etgm-77-gate，detached at e3ce100，build_and_run.ps1 -BuildOnly）：**BUILD_EXIT=0**、error CS=0、warning CS=72（**无一条出自本票 6 个文件**）、DLL 4445184 字节 / sha256 deb254be27afa69c946f8aa3323e22384e9e3653cb87eb5559a9db3ab6ae1178、rsp 48845 字节 / sha256 f23da10e00902934edf38c13d09b44e3b50eaa60f72de93448b8a070855545ec（349 个 src 文件）、构建时间 2026-10-25 03:08 (+08:00)。
- 离线门：tests/test_bulletking_presentation.ps1 = 71 运行时断言 + 23 静态断言；tests/test_bulletking_room_native.ps1 = 81 静态合规断言；tests/analyze_bulletking_receipts.py 已做正负控（缺收据 / 篡改 pinUsed+normalRoomsCleared / observer 未 PASS ⇒ INCOMPLETE(receipts)；双端 PASS ⇒ NATIVE_OBSERVED_REVIEW_REQUIRED 且 productAcceptance=false）。
- **候选身份口径**：以上是「本次构建事实」（构建时间 + HEAD + rsp sha + DLL sha/字节），**不**声称可复现、也不声称与任何旧候选同一 SHA256。
- 清理：gate worktree 已删除（etgm-77-gate 已不存在）、gate 构建日志与补丁临时文件已删、本 lane build/ 下离线门 exe 已删。

## 附录 A：现状事实链（全部在基线 de8a41c 上重新核对）

### A.1 死亡 show 的原生顺序（decompiled/BulletKingDeathController.cs，82 行）
- :19-23 Start()：healthHaver.ManualDeathHandling = true + 订阅 healthHaver.OnPreDeath。
- :30-34 OnBossDeath：aiAnimator.PlayUntilFinished("death", suppressHitStates:true) + StartCoroutine(OnDeathExplosionsCR())。
- :36-81 协程：15 次 SpawnManager.SpawnVFX(explosionVfx)（explosionMidDelay=0.15，:44-56）→ bigExplosionVfx 在 collider.UnitCenter（:52-56）→ aiAnimator.ChildAnimator.gameObject.SetActive(false)（:57）→ WaitForSeconds(throneFallDelay=1f)（:58）→ PlayUntilFinished("throne_fall")（:59）→ while (IsPlaying("throne_fall")) yield return null（:60-63）→ 逐个 AdditionalBraveLight 复制成新 GO「bullet king light」+ Initialize()（:64-74）→ Instantiate(thronePrefab, transform.position, identity)（:75）→ RegisterOverlappingGhostCollisionExceptions（:76）→ StealthDeath=true（:77）→ persistsOnDeath=true（:78）→ DeathAnimationComplete(null,null)（:79）→ Object.Destroy(gameObject)（:80）。
- 因此「王座落地 + 灯光」是**协程后半段**的产物：只要 show 能完成，客机就应有；反过来，客机 show 若走看门狗超时，则王座/灯光缺失——这正是 N4 要区分的两种结局。

### A.2 客机 show 的现状
- src/EtgMultiplayerBossDeath.cs:21 DeathFlagsBoss=0x01；:24-27 反射绑定 BossDeathCoroutine=OnDeathExplosionsCR、ControllerExplosions=explosionVfx；:32-49 HasManualDeathShow（含 BulletKingDeathController）；:58 BossShowDeadlineSeconds = 6f；:60 ReplayBossDeathShow（设 ManualDeathHandling=true，:104-108 Meduzi 分支，然后调控制器入口，:134 StartCoroutine(WatchBossDeathShow(actor, token))）；:217 WatchBossDeathShow；:233 RetireBossBody。
- 关键：ReplayBossDeathShow **不启用任何动画器**（Meduzi 分支是特例，:152-214 里 :157-158 显式 aiAnimator.enabled = true / spriteAnimator.enabled = true）。对 Bullet King 而言，复制体的 AIAnimator 是禁用的，但 tk2dSpriteAnimator 会因 0x10 姿态通道被 #242 的活体动画器块打开（src/EtgMultiplayerMod.cs:4114-4142，:4118-4124 liveAnim.enabled = true）。这就是为什么**根**王座能播、**king 子体**（镜像）不能播。

### A.3 子件镜像与死亡释放
- HasMirroredBossChildren（src/EtgMultiplayerBossChildren.cs:59-71）用 BulletKingIntroDoer 与 GUID 列表判定「这具 Boss 有镜像子件」；侍从**不在**其中。
- 逐拍镜像时把源渲染器关掉（:529 part.source.renderer.enabled = false），另建独立镜像（:535 CreateRocketSprite，:553 sprite.SetSprite(...)；:569 注释记录 king 在 throne 之后的 Z）。
- DropBossChildren（:607-630）只销毁镜像/材质并移除表项，**不恢复 part.source.renderer**。
- 调用点：src/EtgMultiplayerMod.cs:3785（wallDeath）、:3788（!streamedDeath && !bossChildrenRetirements.ContainsKey(id)）。两者都在 :3805 ReplayBossDeathShow **之前** ⇒ 客户端死亡瞬间国王身体失去可见性。

### A.4 离线资产核对（UnityPy 1.22.5，enemies_base_001，只读）
- BulletKingDeathController#1459512737431652：explosionVfx 1 条 = VFX_Orange_Circle_Impact_01；bigExplosionVfx = VFX_Ring_Explosion_001；thronePrefab = BulletKingThrone；explosionCount=15、explosionMidDelay=0.15、throneFallDelay=1.0。
- AdditionalBraveLight#846283162252044793（根）：LightColor={0.875, 0.6389452, 0.3860294, 1}、LightIntensity=3.5、LightRadius=15。
- BulletKingToadieController#2840231529272837963（BulletKingToadie，GUID b5e699a0abb94666bda567ab23bd91c4）：ShouldCry=1, CanReturnAngry=1, AutoCrazeTime=-1, PostCrazeHealth=1；hatVfx = VFX_BulletKingToadie_Hat；hatPoint = Transform HatPoint；scepterAnimator = GO ToadieScepter 上的 tk2dSpriteAnimator（defaultClipId=9=scepter_idle，playAutomatically=1）。BulletKingToadie_Angry GUID d4dd2b2bbda64cc9bcec534b4e920518（AutoCrazeTime=5, PostCrazeHealth=20）。
- 关键 clip 的 wrapMode（TK2D 的序数：Loop=0, LoopSection=1, Once=2, PingPong=3, RandomFrame=4, RandomLoop=5, Single=6, LoopFidget=7，decompiled/tk2dSpriteAnimationClip.cs:7-17）：throne_death=**2/Once**（6fps, 4 帧）、king_die=1/LoopSection（10fps, 7 帧）、scepter_drop=**2/Once**（12fps, 14 帧）、scepter_idle=0/Loop（4 帧）、throne_throned=2/Once（1 帧）、toadie_crazed=0/Loop、toadie_cry_*=0/Loop（10 帧 5fps）。
- 由此：throne_fall → throne_death 是 Once ⇒ Playing 会清 ⇒ 协程 :60-63 **会退出**（纠正旧假设）。

### A.5 「无阶段」证据
- decompiled/ 下 BulletKing*.cs 共 25 个文件：18 个是攻击行为（DirectedFire*/Slam*/QuadShot*/Spin*/Homing*/Suck/BigBulletUp*）、另有 BulletKingDeathController、BulletKingToadieController、BulletKingWallOpenDoer、BulletKingIntroDoer；**没有**任何 phase/stage 控制器。
- 正则检索 BulletKing.*Phase|Phase.*BulletKing 在 decompiled/ 命中 0 条。

## 附录 B：0xCE 线上契约（加法型，不改 Revision 139）

~~~
头 8 字节（与 0x10 / 0xC3 / 0xC4 / 0xC6 家族一致）
  [0..3] magic | [4] 0xCE | [5] 保留(=0) | [6] count(≤ MaxRecords) | [7] ProtocolRevision(运行时值 139)
记录 12 字节
  id      u16  @0..1   实例级线上 id（复制体名 EtgmEnemy_<id> 里的数字）
  kind    u8   @2      1 = ScepterDrop，2 = HatLoss
  flags   u8   @3      bit0 = hasDirection（仅 HatLoss 置 1）；KnownFlags = 0x01
  dirX    i16  @4..5   归一化方向 ×1000（-1000..1000）；ScepterDrop 必须为 0
  dirY    i16  @6..7   同上
  seq     u32  @8..11  逐实体递增的逻辑时钟（接收端只接受更大值；同一实体同 kind 只重放一次）
上限
  MaxRecords = (WireProtocol.MaxInnerPayload - 8) / 12 = 96；但按 room 内侍从数（1–2）实际 ≤ 3，
  发送端另外硬限 MaxRecordsPerPacket = 8（8 + 12×8 = 104 ≤ 1164，留足余量）。
语义
  接收端解析后在复制体控制器上**调用同一原生私有方法**：kind=ScepterDrop → DropScepter()；
  kind=HatLoss → LoseHat(dir)（dir 由 i16/1000 还原，原生内部再 normalized，故量化误差不影响结果）。
  幂等：同一 (id, kind) 只回放一次；(id, seq) 单调，乱序/重复数据报不会二次回放。
  丢失：与 0xC6 同策略——事件在 0.2s 内重发 3 次（seq 递增但 kind 相同），接收端按幂等表吸收。
冲突检查
  0xCA/0xCB/0xCC/0xCD = #84 Meduzi（已合入 main，src/EtgMultiplayerMeduziPresentationWire.cs:12-15）；
  0xC5 作废禁用；0xC9 已被 AuthoredAudioPlayerImpactWire 使用；
  0xCE 在基线内**无任何占用**（对 src/** 全量检索 Message = 0x 已核对）。
旧端行为
  旧端在 IsCompletePacket 的 default 分支、IsWorldPayload 白名单与 TransportPolicy.Row 三处静默丢弃，
  行为退回到「侍从权杖不落、帽子不飞」的今日状态，不会错读。
tests 断言
  tests/BulletKingPresentationTests.cs 断言：HeaderSize=8、RecordSize=12、MaxRecords 由预算推出、
  头字段偏移、kind 白名单、dir 范围、seq 单调去重、超限截断（不越界）。
~~~

## 附录 C：实现形状（关键调用点，不含代码）

**C.1 原生接管（G1/G4，src/EtgMultiplayerBulletKingPresentation.cs）**
1. 入口 PrepareBulletKingNativeDeathShow(AIActor actor, Component controller, EnemyState st)：controller.GetType().Name != "BulletKingDeathController" 时立即返回 false（不触碰别的 Boss）；id 取 st.wireId；token 取 actor.gameObject.GetInstanceID()（与 BossDeath 的 watch 同一个键）。
2. 实际顺序（**跨文件释放已获 sisyphus 批准**，见 §11）：① 若 bossChildren[id] 仍在，逐个 part 恢复 part.source / outlines / outlineOwner / replicaOutlineChildren 的 renderer 并销毁镜像与材质，然后 bossChildren.Remove(id) + bossChildrenFrames.Remove(id)（幂等；DropBossChildren 已跑过一遍时为 no-op）→ ② 再对 aiAnimator.ChildAnimator 子树做一次 GetComponentsInChildren(true) 兜底恢复（镜像已被既有 DropBossChildren 释放时的主路径）→ ③ 打开根 sprite.renderer.enabled → ④ aiAnimator.enabled = true → ⑤ spriteAnimator.enabled = true → ⑥ ChildAnimator：gameObject.SetActive(true)（若被关）、enabled = true、其 spriteAnimator.enabled = true。全部先记复原表。
3. 幂等：每 actor 只做一次（表 + prepared 标记）；重复调用无副作用。
4. 收尾：WatchBossDeathShow 成功后身体被原生销毁（reason=ClipDone），无需复原；若走 6s 看门狗或提前失败，按复原表回滚（enabled 状态、子体 SetActive）。
5. 有界诊断（可 grep）：BK-takeover id= token= root= child= lights0=（接管时一次）；BK-show reason=<ClipDone|Timeout|MissingEntry> lights0= lights= lightsAdded= throne=<0/1> childHidden=<0/1> lightColor= lightIntensity= lightRadius=（RetireBossBody 时一次，即 N4 的证据行）；BK-toadie publish/replay 各最多 8 行。

**C.2 侍从一次性事件（G3，已实现）**
- 主机：Harmony postfix 于 BulletKingToadieController.DropScepter（私有）与 LoseHat（私有，参数 Vector2?，用 __args 取值以免疫参数改名）；守卫 IsClient / hosting / sessionStarted + state.floor == hostFloorCounter + state.actor == actor；按 (id, 1<<kind) 幂等后发 0xCE，并由协程在 0.2s 内重发 3 次（BroadcastWorldPacket）。
- 客机：enemyStates[id].actor → GetComponent<BulletKingToadieController>()（组件禁用但方法可调）→ 反射调用同一个原生私有方法；MethodInfo 静态缓存；失败只留位 + 记账（BK-toadie），不抛。ScepterDrop 前只把 scepterAnimator 这一支启用（+其 sprite renderer），让原生 scepter_drop 一次性 clip 能播完；侍从其它组件保持禁用。
- 哭泣落杖（ShouldCry 分支，:62-66）不需要新事件：客机在**回放国王死亡 show 的同一次调用**里，对同房间每个 BulletKingToadieController（ShouldCry==true）走同一条 ApplyToadieEvent(ScepterDrop)，用同一张幂等表避免与 0xCE 重复。

**C.3 侍从权杖相位（G2，0xC3 尾追加第 3 部件，**已批准并实现**）**
- 部件号 PartToadieScepter = 2；记录字段与既有的 vfx 轨道同构（clipKey/frame/spriteId/局部 pos/angle/scale/flags），RecordSize=26、MaxRecords、头偏移、10Hz、seq 语义都不动。
- 主机采样：解析优先**序列化字段** controller.scepterAnimator（不猜路径），兜底按名 ToadieScepter；一旦 transform.parent 不再是 actor 根（DropScepter 的 reparent），**立刻停采**并只打一条本地日志 ENEMY-SUB-PARTS toadie-scepter stopped id=… reason=reparent（**不发**线上收尾记录，理由见 §0.1-5②）。
- 客机应用：只启用该子体的 tk2dSpriteAnimator，按 clipHash 反查同名 clip 后贴 clip/frame/spriteId/局部变换/可见性；**不运行 AIAnimator、不写 gameplay 状态**；若本端先收到 0xCE 已让权杖落地（parent 已变），直接丢弃该记录并计数（不把权杖拽回侍从身上）。
- **独立表**：part 2 用 toadieScepterViews / toadieScepterPending / toadieScepterAppliedSeq，**不复用** (id<<1)|part 的既有键打包（part=2 会与 (id+1, part=0) 撞键）；离线门含这条负控。
- **有界陈旧清理（N = 2.5s）**：客机若连续 N 秒收不到该权杖记录且 parent 已不是 actor 根（或实体已退场），清掉视图与已应用 seq，只清引用、不销毁对象，并记一条 ENEMY-SUB-PARTS toadie-scepter stale-cleared。
- 实测体量（提交时）：EtgMultiplayerEnemySubPartsWire.cs +22/−3；EtgMultiplayerEnemySubParts.cs +323/−1（3 处纯插入 13 行 + 6 个新方法 + 日志追加 6 行）。比 PREREG 初版估的 +25/+10 大得多，已当面报 sisyphus。

### 7.6 接线后（第二笔提交）的身份与读数

本节**替代 §7.5** 作为当前候选身份：§7.5 记的是接线前的 e3ce100 / 476b2f1a，接线后全部重算。

**身份（本次构建事实，不是“可复现”声明）**

| 项 | 值 |
| --- | --- |
| 分支 / worktree | wt/77-a2 / .claude/worktrees/77-a2 |
| HEAD | 9b37104（接线提交）← 5dea92e（文档）← f2d35d9（实现） |
| merge-base（epoch 9 基线） | 3f7bde5（#83 收尾已合入） |
| patchHash8 | c4090285（sha256 c4090285f469…f51cd6f7；120064 B；18 文件；+2115/−4） |
| 构建树 | <游戏根>/etgm-77-gate（git worktree --detach 到 9b37104） |
| BUILD_EXIT | 0；error CS = 0；warning CS = 72（无一条来自本票文件） |
| 产物 DLL | 4,454,912 B / 51bf869b8690421e7977d505e484ffaeb9276c1cc33072bd3bd830a8999e704d |
| 编译响应文件 | build/product-compile.rsp 49,166 B / a9b8f45590227d89f76afe24022c20b30e1187537529e857837a2a5974ef7270；352 条 .cs |
| 构建时刻 | 2026-10-25 03:14:43 +08:00 |

**离线门（全部 0 失败）**

- 形状/静态门：pwsh -NoProfile -File tests/test_bulletking_presentation.ps1 → PASS bulletking presentation offline: 71 checks ＋ PASS bulletking presentation statics: 33 checks（接线后由 23 条增到 33 条）。
- 新增的 10 条接线读数（只读源码文本，不含注释匹配）：dispatch 分支存在、分支落在 HandleWorldPacket 内、分支调用 HandleBulletKingToadieEvents(data)、IsCompletePacket 有 case BulletKingToadieWire.Message 且委托 Unity-free 校验器、InstallBulletKingHooks(h) 被调用、IsWorldPayload 白名单含 0xCE、策略表有 Row(0xCE, ChannelId.Event, DeliveryKind.ReliableNoNagle…)、禁号 0xC5 未被占用。
- 夹具合规门：pwsh -NoProfile -File tests/test_bulletking_room_native.ps1 → PASS 81 checks。

**夹具 driver 的离线真编译（#85 事故后 sisyphus 新增硬门）**

命令（不带 -LaunchGame ⇒ 只编译、不启动）：

~~~
pwsh -NoProfile -File tests/run_real_play_probe.ps1 -ProductPath build/EtgMultiplayerMod.dll -OutputDirectory build/bk77-compile-only -BossRoomEntry boss-presentation-bulletking-room -ProgressionStartFloor 1 -BossRoomTargetFloor 1 -BossRoomBudget 600 -BossRoomMode native -BossPresentationFixtureSource tests/fixtures/boss-presentation-bulletking-room/RealPlayBossPresentationBulletKing.cs -BossPresentationFixtureId boss-presentation-bulletking-room -BossPresentationFixtureIssue 77 -BossPresentationFixtureBossGuid ffca09398635467da3b1f4a54bcfda80 -BossPresentationFixtureTargetFloor 1 -BossPresentationFixtureRoomName BulletKingRoom01 -BossPresentationFixtureObservationSeconds 120 -CameraView room -RoleCount 2 -FloorCount 2 -TimeoutSeconds 1200
~~~

原始输出尾三行（exit 0）：

~~~
RUN G:\...\etgm-77-gate\build\bk77-compile-only
COMPILE-ONLY NOT-LAUNCHED
EXPERIENCE_REPORT G:\...\build\bk77-compile-only\experience-20261025-031630-759
~~~

- error CS 计数 = 0；warning CS = 157，全部来自其它 lane 的既有 driver，本票 stub 一条也没有。
- 输入通道证明：driver 被拷成 inputs/RealPlayNamedBossFixture.cs（1737 B，sha256 acc10657851676439a167523c2f0970b047f3e0dfe0938e36af057923c889d22，与 fixture 目录里同一文件一致），与共享 harness 一起经同一条 csc 编出 RealPlayProbe.dll。

**两条必须同时报的事实（不夸大、不隐瞒）**

1. 夹具包装脚本自身有缺陷（不是 driver 的）：tests/fixtures/boss-presentation-bulletking-room/run.ps1 把 FloorCount 传成 $config.targetFloor；本 Boss 在第 1 层 ⇒ FloorCount=1，而 run_real_play_probe.ps1 的 FloorCount 是 ValidateRange(2,5)。包装脚本因此在**编译前**就退出（exit 1、零输出、拿不到 COMPILE_OK），窗口期同样会失败。证据：run_real_play_probe.ps1: Cannot validate argument on parameter 'FloorCount'. The 1 argument is less than the minimum allowed range of 2.
   - 本轮用 -FloorCount 2 直接调 runner 取到 driver 的编译证据；**没有擅自改共享模板**（tests/fixtures/boss-presentation-template/run.ps1 属夹具基建，不归本票）。等裁决：A) 授权本 lane 改模板一行 FloorCount = [Math]::Max(2, [int]$config.targetFloor)；B) 只在 #77 夹具内改（与模板分叉）；C) 由夹具基建持有人统一修。
2. 共享 harness 第 831 行仍把旧的 tests/RealPlayBossPresentationBulletKing.cs（145,374 B，旧竞技场驱动）编进 RealPlayProbe.dll，对所有夹具一视同仁。本 lane 未读取、未引用其符号（fixture.json 的 excludedDriverFiles 里点名它，合规门另有禁用标记断言）。若复核认为必须从源清单剔除，属 harness 拥有方改动，不在本票写域。

**tests/test_opcode_reachability.ps1 在 main 上本来就是红的（非本票引入）**

- main（3f7bde5）实跑 exit 1：OPCODE_REACHABILITY_POLICY_FAIL policy-delta-list 0xc9 moved from Event to State without being added to the audit list。
- 接线后实跑：同一族既有 delta（0xc4 / 0xc6 / 0xc9 / 0xca / 0xcd）照旧报；**0xCE 不在 delta/FAIL 任何一行里**（本票这条是 Event→Event 无迁移，grep 计数 0）。
- 结论：该门红是既有状态，与本票无关；本票不修 audit 名单（超出写域，且会动到别的 lane 钉住的集合）。
- tests/test_r2_contracts.ps1 需要 -CandidateManifest（“Unknown candidate 51BF869B8690: supply -CandidateManifest for a non-frozen product”），本 lane 没有该清单 ⇒ 记为未跑；tests/test_r3_contracts.ps1 要求 Windows PowerShell 5.1。

**仍然不闭合**：GO-77-M1 未到；#86 route v2 未合；观察器仍是 stub（observer INCOMPLETE; native presentation bindings required）；无任何原生证据。候选说明保留历史中间态表述，并改成“#93 接线已完成（第二笔提交）、尚未实机验证”。

### 7.7 接线为什么是五处（不是四处）+ 两处裁决记账

**ValidateMessage 与 IsCompletePacket 在本仓是同一个 switch。** src 全量 grep `ValidateMessage` 的计数是 0 —— 本仓不存在这个函数名。内层包的形状校验入口是 `EtgMultiplayerMod.cs` 里 `private static bool IsCompletePacket(byte[] data)`（0xCE 接线时在第 6064 行）；信封 `MsgWorldEnvelope` 的路径在 `EtgMultiplayerWorld.cs:471/481`：先 `!IsWorldPayload(innerType)` 丢弃，再 `return IsCompletePacket(inner)`。所以「ValidateMessage + IsCompletePacket」这四处里的两处，实际是同一个 switch 的一处 `case`。

五处清单（接线提交；epoch 15 rebase 后哈希 = `6c56288`，早前轮次写的 9b37104 是同一提交 rebase 前的位置）：

| # | 位置 | 改法 | 少了它会怎样 |
| --- | --- | --- | --- |
| 1 | Mod.cs:6026，HandleWorldPacket 的 `else if` 链 | `else if (type == BulletKingToadieWire.Message) { if (IsClient) HandleBulletKingToadieEvents(data); }` | 包过完闸门进了 dispatch 链却落空，静默丢 |
| 2 | Mod.cs:6306，IsCompletePacket 的 switch | `case BulletKingToadieWire.Message: return BulletKingToadieWire.Valid(data, ProtocolRevision);` | 形状不校验，截断包会半解码成「权杖落在某个方向上」 |
| 3 | World.cs:377，IsWorldPayload 白名单 | 追加一项 `type == BulletKingToadieWire.Message`（与既有各项同样用两个竖线连接） | 信封层 IsCompleteWorldEnvelope 直接丢，客机永远收不到 |
| 4 | Mod.cs:1246，hooks 安装列表 | `try { InstallBulletKingHooks(h); } catch (Exception e) { LogBoth("Bullet king hooks failed: " + e); }` | 主机侧 DropScepter / LoseHat 的 postfix 一个都不装 |
| 5 | TransportPolicy.cs:368，策略表 | `Row(0xCE, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgBulletKingToadie")` | TryGet 返回 false ⇒ 发送边界按 unknownOpcodes 显式拒发（0xB6 / 0xC3 / 0xCD 的注释同例） |

`TransportPolicy.TryGet` 对未列表的 opcode 返回 false、由调用方显式拒发，所以第 5 处不是加戏而是接线的一部分；第 3 处同理（信封白名单）。0xC3 也没有独立的 IsCompletePacket 信封 case，本票与它同构。

**F1（裁决 A 已落地）**：`tests/fixtures/boss-presentation-bulletking-room/run.ps1:38` 由 `FloorCount = [int]$config.targetFloor` 改为常量 `FloorCount = 2`，并加注释说明契约来源（`run_real_play_probe.ps1:222` 对 BossRoomEntry 要求 `$FloorCount -ne 2` 即 throw ⇒ boss-room-entry 是「恰好两层」，不是「≥2」）。夹具合规门新增 2 条断言（正向：必须有 `FloorCount = 2`；负控：不得再出现 `FloorCount = [int]$config.targetFloor`），计数由 81 变 83（**后被 §7.10 的白名单口径 90、§7.11 的 93 取代**）。共享模板 `tests/fixtures/boss-presentation-template/run.ps1` 属 #86 写域，本 lane 不动；与本夹具「同值不同步」不构成分叉。

**F2（记为已知限制，不改；epoch 15 按 minos 复核改写为「四条实况」）**：`tests/run_real_play_probe.ps1` 的共享 harness 会把 `tests/RealPlayBossPresentationBulletKing.cs`（145,374 B，旧竞技场驱动）一并编进 `RealPlayProbe.dll`，对所有夹具一视同仁（`-CompileOnly` 实测 `COMPILE_ONLY_SOURCES=133`）。隔离**不是**靠 `excludedDriverFiles`——**v2 夹具里根本没有这个字段**（全目录 grep 0 命中），此前本节写它是错的；实际隔离是下面四条：

1. **白名单**：`fixture.json.driverFiles` 恰好 1 条，且只能是 `tests/fixtures/<id>/RealPlayBossPresentationBulletKing.cs`（`test_bulletking_room_native.ps1:120-122`）；共享 harness 改由 `run.ps1` 的 `$files` 显式入列（`:123-125`）。
2. **run.ps1 不含 arena 引用**：`:130` 断言 `run.ps1` 文本不含 `RealPlayProjectileInstanceArena`。
3. **8 条禁用 token**：`:96-99` 断言 `run.ps1` 不含 `RunFloorProgression / Teleport / DirectSpawn / ForceSpawn / SpawnBoss / PinRoom / RealPlayProjectileInstanceArena / RealPlayBossPresentationBulletKing.cs`。
4. **`excludedDriverFiles` 只在未来出现时校验**：`:127-129` 是 `if ($null -ne $config.excludedDriverFiles) { ... }`，对 v2 产物**恒不触发**。这在 minos 那边记为**记录项 b**：该断言目前是死分支，保留只为向后兼容旧形状夹具（gorgun 等），不构成本票任何隔离声明。

**partial class 自证（minos 需修点 2，选 (a)）**：夹具 driver 与旧 arena driver 同为 `partial class RealPlayProbe`（驱动侧最外层就是 `public sealed partial class RealPlayProbe`），但夹具 driver **只**调 `RegisterBossPresentationFixture(` 登记观测结构（identity + expectedRoom + issue + bossGuid），**不**引用 arena 的任何成员：`bossPresentationKing` / `BossPresentationCase` / `bossPresentationToadie` 在该文件里 grep 计数全为 **0**。这条现在有断言兜底（`test_bulletking_room_native.ps1:132-136`，规则 f2）：正向要求文本含 `RegisterBossPresentationFixture(`、要求含 `partial class RealPlayProbe`；负向要求上述三个 arena 成员名一个都不出现（命中就把命中项拼进失败信息）。

合起来的口径是：**编译进来 ≠ 被调用 ≠ 用到 arena 成员**；结构上由白名单 + `$files` + token + partial 成员三条独立断言约束，不再引用一个不存在的字段。

本节的夹具改动落在 tests 侧，patchHash 会随之变化，故统一在 rebase 后重算并记进 §7.8（本节不写会过期的哈希）。

### 7.8 最终候选读数（epoch 11，rebase 到 dc96827 之后）

本节**替代 §7.5 与 §7.6**，是送审的最终身份。

**身份（本次构建事实，不是「可复现」声明）**

| 项 | 值 |
| --- | --- |
| 分支 / worktree | wt/77-a2 / .claude/worktrees/77-a2 |
| 候选 HEAD（rebase 后） | 7e707c1（夹具）← 4da3502（docs）← c0d35db（接线）← 415db1c（docs）← f969594（实现） |
| merge-base（epoch 11） | dc968279ba7821d7ed40c61ab7939049a60afdb3（#81 a081604 与 #92 dc96827 已合入） |
| patchHash8 | 66025fdd（sha256 66025fdd75a1e669586454e13fa61ffc50935c35e615eb30ba972f5d3c258a9f） |
| 补丁体量 | 120,900 B；口径 src+tests = 17 文件 / +1848−4（含本文档的整支 diff 是 18 文件 / +2201−4） |
| 构建树 | <游戏根>/etgm-77-gate（git worktree --detach 到 7e707c1） |
| BUILD_EXIT | 0；error CS = 0；warning CS = 72（无一条涉及 BulletKing 文件） |
| 产物 DLL | 4,461,056 B / 76ed3ed2ab7784d49ea6020a42362ca9104dc098f8e008b3a948b9a301935ba3 |
| 编译响应文件 | build/product-compile.rsp 49,276 B / baff3259bf2e7c4576f7bbcc5ea843eea3cbcc7fa41f4990c3a13569cb763985；353 条 .cs |
| 构建时刻 | 2026-10-25 03:28:11 +08:00 |

**patch 命令原文（照抄可复算）**

~~~
cd .claude/worktrees/77-a2
git diff --binary $(git merge-base dc968279ba7821d7ed40c61ab7939049a60afdb3 HEAD)..HEAD -- src tests > /tmp/77.patch
stat -c %s /tmp/77.patch   # 120900
sha256sum /tmp/77.patch    # 66025fdd75a1e669586454e13fa61ffc50935c35e615eb30ba972f5d3c258a9f
~~~

**离线门（0 失败）**

~~~
$ pwsh -NoProfile -File tests/test_bulletking_presentation.ps1
PASS bulletking presentation offline: 71 checks
PASS bulletking presentation statics: 33 checks
$ pwsh -NoProfile -File tests/test_bulletking_room_native.ps1
PASS bulletking fixture compliance: 83 checks (boss-presentation-bulletking-room)
~~~

**driver 离线真编译（0 error，未启动游戏）**

~~~
$ pwsh -NoProfile -File tests/run_real_play_probe.ps1 -ProductPath build/EtgMultiplayerMod.dll -OutputDirectory build/bk77-compile-only \
    -BossRoomEntry boss-presentation-bulletking-room -ProgressionStartFloor 1 -BossRoomTargetFloor 1 -BossRoomBudget 600 -BossRoomMode native \
    -BossPresentationFixtureSource tests/fixtures/boss-presentation-bulletking-room/RealPlayBossPresentationBulletKing.cs \
    -BossPresentationFixtureId boss-presentation-bulletking-room -BossPresentationFixtureIssue 77 \
    -BossPresentationFixtureBossGuid ffca09398635467da3b1f4a54bcfda80 -BossPresentationFixtureTargetFloor 1 \
    -BossPresentationFixtureRoomName BulletKingRoom01 -BossPresentationFixtureObservationSeconds 120 \
    -CameraView room -RoleCount 2 -FloorCount 2 -TimeoutSeconds 1200
RUN G:\...\etgm-77-gate\build\bk77-compile-only
COMPILE-ONLY NOT-LAUNCHED
EXPERIENCE_REPORT G:\...\build\bk77-compile-only\experience-20261025-032821-541
# exit 0；error CS = 0；warning CS = 157（全部来自其它 lane 既有 driver）
~~~

**F1 修复的端到端验证（夹具包装脚本本体）**

~~~
$ pwsh -NoProfile -File tests/fixtures/boss-presentation-bulletking-room/run.ps1 -ProductPath build/EtgMultiplayerMod.dll -Out build/bk77-wrapper-only
"status": "COMPILE_OK_NOT_LAUNCHED"
# exit 0。修复前：exit 1、零输出（FloorCount=1 在参数校验就被拒）。
~~~

**仍然不闭合（送审必须一并看）**

- 无任何原生证据；观察器仍是 stub（observer INCOMPLETE; native presentation bindings required）；等 GO-77-M1。
- 已知限制：tests/run_real_play_probe.ps1:831 无条件编入旧竞技场驱动（F2，见 §7.7）；test_opcode_reachability.ps1 在 main 上本来就红（0xc9 系列历史 delta，0xCE 不在其中）；test_r2_contracts.ps1 需 -CandidateManifest、test_r3_contracts.ps1 需 PS 5.1 ⇒ 均记为未跑。
- #86 route v2 未合；若其改动 fixture schema，本夹具需再补一笔（sisyphus 已排好顺序）。

**清理记录（本轮）**：gate worktree etgm-77-gate 用后即删（含 build/bk77-compile-only 与 bk77-wrapper-only 两次编译产物）；/tmp 的 5 个日志删除；本 worktree build/ 只留可再生的编译脚本占位，无提交二进制。

### 7.9 epoch 12 再基线（rebase 到 58d8c54 之后，src/tests 字节未变）

- 新基线：**58d8c5461ccc2eee9a030af4ff97791e6e92c75f**（#80 Gull 表现合入：`src/EtgMultiplayerBosses.cs` +10、新文件 `src/EtgMultiplayerGullIntroPresentation.cs` 431 行、3 个 tests）。
- patchHash **不变**：66025fdd / 120,900 B / 17 文件（src+tests 口径），rebase 后实测。
- 零字节证明：`git diff 82f9627369a0edbc1be75382fda87a7e1d0ddd48..<新 HEAD> -- <本票碰过的 17 个路径>` = **0 字节**（sha256 e3b0c44298fc1c14…，即空串摘要）。整树 diff 82f9627..新 HEAD 只有 #80 的 6 个文件 / +1186 −27 ⇒ 本票的 17 个文件字节级完全未变。
- 未重跑离线门与 G1'（按 sisyphus 指示：src / tests 字节未变）。§7.8 的读数继续有效，且明确属 **epoch 11 的构建事实**：71 + 33 + 83 全绿；BUILD_EXIT=0 / error CS=0 / warning CS=72；DLL 4,461,056 B / 76ed3ed2…1935ba3；rsp 49,276 B / baff3259…763985（353 条）；构建时刻 2026-10-25 03:28:11 +08:00。
- 本节只改文档，因此不改变 src/tests 身份，也不改变 patchHash。

### 7.10 epoch 13：用 main 的生成器重生成 route v2 + 合规门转白名单（最终身份）

- 基线：main = **ae8ab8a**（#86 的 route v2 与修好的生成器已合入）；本分支 rebase 到它，8 个提交重放、**无冲突**。
- 生成器来源（按 sisyphus 回执要求原话）：夹具由 **main 的** `tests/fixtures/boss-presentation-template/new_fixture.ps1`（commit ae8ab8a，含 F1 修复 `FloorCount = 2` 与 route v2）生成，参数 `-BossSlug bulletking -Issue 77 -BossGuid ffca09398635467da3b1f4a54bcfda80 -TargetFloor 1 -ExpectedRoomName BulletKingRoom01 -BossType BulletKing -ObservationSeconds 120`；生成前把 v1 夹具副本留在 /tmp 用于 diff。
- 与 v1（我手写那版）的差异**只有 3 处**：
  1. `fixture.json`：route 段换成 `schema=1 / id / kind=elevator-direct / steps[{index,kind,expect{floor|bossGuid},allowRoomClears}] / bossDoorStep=1 / gatherRequired=true / budgetSeconds=900 / saveAdvance=false / multiActor=false`；`driverFiles` 收窄为「只列夹具自己的 driver」。
  2. **新增 `route.json`**（sha256 661186cfe890d521582b95b2759e2a9cd9abcaa25b95aecb9ff67a7d096d0966）——v1 从来没有这个文件，因为那时的模板不生成它。
  3. `run.ps1`：加 `RoutePlan` 参数、加编译前 preflight 硬闸（`COMPILE_PREFLIGHT_FIXTURE=` / `COMPILE_PREFLIGHT_FAILED`）、`SaveProtectionWaived` 改为 `$config.route.saveAdvance`、`$driver` 走 `Resolve-Path`、`$files` 增加 `tests/RealPlayBossRoutePlan.cs` 与 `tests/ProbeBossRoutePlan.ps1`。
  `README.md` / `issue-registration.md` / `RealPlayBossPresentationBulletKing.cs` **逐字节未变**（说明 v1 手写与 #86 模板同源，不需要替换）。
- 合规门转白名单（4 处，sisyphus 已批准）：
  1. route 断言 v1→v2 形状（含 `steps[].expect`、`allowRoomClears=false`、`bossDoorStep`、`gatherRequired`、`budgetSeconds`、`saveAdvance=false`、`multiActor=false`）；
  2. **新增**「`route.json` 与 `fixture.json` 的 route 段逐字段相等」——生成器两处独立写盘，这条能抓任何手改漂移；
  3. `driverFiles` 从「≥4 且含 4 条共享 harness」改为「**恰好 1 条 = 夹具自己的 driver**」，共享 harness 入列改由 run.ps1 `$files` 文本断言（`RealPlayBossPresentationFixture.cs` / `RealPlayProbe.cs` / `run_real_play_probe.ps1`）；
  4. `excludedDriverFiles` 改为「存在则必须含旧 arena 驱动」（向后兼容）+ 保留两条硬断言：`driverFiles` 不含 `tests/RealPlayBossPresentationBulletKing.cs`、禁用 token 一个都不出现。
  这是**黑名单→白名单**，强度不降；检查数 83 → **90**。
- 离线门（全 PASS，exit 0）：`presentation offline: 71 checks` + `presentation statics: 33 checks` + `fixture compliance: 90 checks`。
- G1'（构建树 <游戏根>/etgm-77-gate，`--detach` 到 5cadb78）：BUILD_EXIT=0 / error CS=0 / warning CS=72 / DLL 4,468,736 B / ffb4dcfab196e15ea0c8a99bcc64ead6858ad44a9ef601676e61e8b0f2e59c6a / rsp 49,386 B / a4d6e2dc37c36a426e5d4b17bc1990a311fa3fca43b76439998b02b2d55a89ad（354 条 .cs）/ 构建时刻 2026-10-25 03:36:50 +08:00。
- **main runner 的 `-CompileOnly`（真前置）**：`COMPILE_ONLY_SOURCES=133`、`COMPILE_ONLY_FIXTURE_INCLUDED=True`、exit 0、error CS=0。产品 DLL 先由 `build_and_run.ps1 -BuildOnly` 产出（-CompileOnly 现在要求候选 DLL 先存在）。
- **新发现 F3（环境/共享 harness，本票不改，只报）**：本会话是**单显示器**（`SCREENS=1`，`\\.\DISPLAY1` 2560×1440 @144dpi）；包装脚本 preflight 之后的那次**非** `-CompileOnly` runner 调用在 `tests/ProbeWindowLayout.ps1:83` 抛 `The property 'Count' cannot be found on this object`（StrictMode 下 `$Displays` 为 $null），包装脚本因此 `$status` 未赋值、静默 `exit 1`。`-CompileOnly` 前置路径不受影响（它在此之前返回）。归属：`ProbeWindowLayout` / runner 属共享 harness（#86 写域），窗口冻结期不动；排窗时由 prometheus 侧在真实会话执行。
- **身份**：本节提交前 HEAD = 5cadb78；patchHash8 = **7b842091**（sha256 7b842091ad2b6bc250c8f627825e2d47fd6f965a3e5dc53109bbd34c87c10757；**124,632 B**；src+tests **18 文件**；+1911−4；merge-base ae8ab8a）。

### 7.11 epoch 15：minos 复核的三处修正 + 最终身份（冻结版）

复基线：main = **6c9ce4d502af6fd1755ef86d1861bfbba66941a0（epoch 15）**，本分支 rebase 到它（11 个提交、无冲突）。epoch 13 之后 main 的变化与本票无交集。

**修正 1（假隔离说法）**：§7.7 的 F2 原文写「以 `fixture.json` 的 `excludedDriverFiles` 点名 + 禁用 token 做隔离」，但 **v2 夹具没有这个字段**（minos 全目录 grep 0 命中，我复核 0 命中）——已改写为四条实况：①`driverFiles` 白名单恰好 1 条（`:120-122`）；②`run.ps1` 不含 arena 引用（`:130`）；③8 条禁用 token（`:96-99`）；④`excludedDriverFiles` 只在**未来出现时**校验（`:127-129`），对 v2 产物恒不触发 ⇒ **minos 记录项 b**（死分支，只为向后兼容旧形状夹具保留，不构成本票任何隔离声明）。

**修正 2（partial class 自证缺失，选 (a)）**：§7.7 现在写明「夹具 driver 与旧 arena driver 同为 `partial class RealPlayProbe`；夹具 driver 只调 `RegisterBossPresentationFixture(` 登记观测结构，不引用 `bossPresentationKing` / `BossPresentationCase` / `bossPresentationToadie`」，并新增**规则 f2 三条断言**（`:132-136`）：positive 要求含 `partial class RealPlayProbe`、含 `RegisterBossPresentationFixture(`；negative 要求三个 arena 成员名一个都不出现（命中即把命中项拼进失败信息）。

**负控实测（证明断言有牙齿）**：把 `// bossPresentationKing` 追加到 driver 副本 → `positive=True negative_clean=False hit=bossPresentationKing`（断言会红）；原文件 → `positive=True negative_clean=True`。

**修正 3（§② 漏列两个真实被改文件）**：补 `C-13 src/EtgMultiplayerWorld.cs（+3，`IsWorldPayload` 信封白名单）` 与 `C-14 src/EtgMultiplayerTransportPolicy.cs（+5，策略表 `Row(0xCE, …)`）`；§② B5 的生成文件从 5 个补为 **6 个**（含 `route.json`）。src 侧实际改动共 **8 个文件**。

**记录项**：a) §7.7 F1 的「81→83」已注明「后被 §7.10 的 90、§7.11 的 93 取代」；c) **93 checks 是运行时累加值**，minos 无法独立计数——按 sisyphus 指示记为「自述计数」，断言内容由 minos 逐条复核。

**身份与读数（本次构建/运行事实，非「可复现」声明）**

| 项 | 值 |
| --- | --- |
| src/tests 身份提交 | `b79f6aa`（本节文档提交不改变补丁口径：`src`+`tests` 不在本节 diff 内） |
| merge-base | `6c9ce4d502af6fd1755ef86d1861bfbba66941a0` |
| patchHash8 | **7e91ca38**（sha256 `7e91ca382132adf28cfc938b7811f452407afc03efa31c021f52b287dfd4bd9c`） |
| 补丁体量 | **125,287 B**；**18 文件**；+1917 −4 |
| 合规门 | `PASS bulletking fixture compliance: 93 checks`（exit 0） |
| 表现离线门 | `PASS bulletking presentation offline: 71 checks` + `PASS bulletking presentation statics: 33 checks`（exit 0） |
| G1'（构建树 etgm-77-gate --detach 到 b79f6aa） | BUILD_EXIT=0 / error CS=0 / warning CS=72 / DLL 4,468,736 B / `2637a0d550582e7bc946e98a256802a678fa0ad3ca2a4525ad218c3e2000cca7` / rsp 49,386 B / `a4d6e2dc37c36a426e5d4b17bc1990a311fa3fca43b76439998b02b2d55a89ad`（354 条 .cs）/ 构建时刻 2026-10-25 03:46:31 +08:00 |
| main runner `-CompileOnly` | `COMPILE_ONLY_SOURCES=133` / `COMPILE_ONLY_FIXTURE_INCLUDED=True` / exit 0 / error CS=0 |

注：DLL sha 与 §7.10（`ffb4dcfa…`）不同是**基线变了**（epoch 13→15 的 main 内容），rsp sha 与条数（354）逐字节相同说明编译文件集合没变；差异来自源码内容而非本票新增文件。

**验收边界（请 sisyphus 原样写进合入说明）**：minos 签的是**范围合规，不是行为验收**。本票当前状态 = 实现 + 接线 + 离线门 + 编译前置门全绿，**没有任何原生证据**（观察器仍是模板 INCOMPLETE 桩，未开窗），因此不得据此关闭 #77 或宣称客户端表现已与主机原生一致。

### 7.12 Lead 裁定：客机入场回放入口自证 ⇒ 本票判 **A**（覆盖 sisyphus 转述的 B 归类）

Lead 要求每张 Boss 票在 PREREG 里二选一声明客机入场回放入口。**sisyphus 的名单把 #77 归进 B（已有专属实现），grep 结果是 A**：#77 的专属实现是**死亡演出接管 + 侍从一次性事件（0xCE）+ 权杖相位（0xC3 part2）**，**不含入场回放**。证据表见 §4.0.1（`Bosses.cs:199 / :223-229 / :599` 的 Gull-only 三连、`decompiled/BulletKingIntroDoer.cs:5,12-22`、本票文件 `grep -c IntroDoer`=1、`grep -c 'spriteAnimator.Play'`=0、全库唯一专属先例是 `TryStartClientMeduziIntro`）。

**落地（写进判据，不只写散文）**

1. §4.0.1 紧贴 §4.0 判据表，声明 **A** + 三处强制项；
2. §4.1 的 N1（入场）行末尾标 `UNCOVERED(product-gap:client-boss-intro-gull-only)`，并写明**不得判 PASS**；
3. `tests/analyze_bulletking_receipts.py` 新增常量 `INTRO_UNCOVERED_LABEL = "UNCOVERED(product-gap:client-boss-intro-gull-only)"` 与输出字段 `introSegment`（每次判读必打印，不依赖人记得填）；
4. `tests/test_bulletking_room_native.ps1` 第 94 条断言逐字校验该字面量。**负控实测**：把字面量改成 `UNCOVERED(x)` → 门红并打印 `ASSERT FAILED: analyzer stamps the Gull-only intro gap as UNCOVERED ...`；`git checkout` 还原 → 94 PASS。

**改判条件**：atlas 的产品票「Gull-only 泛化」落地后重跑 grep；若通用路径已覆盖子弹王，本节与 §4.0.1 改判 B、N1 恢复可判。在此之前入场段一律 UNCOVERED。

**身份（本次）**

| 项 | 值 |
| --- | --- |
| src/tests 身份提交 | `d56d88f` |
| merge-base | `6c9ce4d502af6fd1755ef86d1861bfbba66941a0` |
| patchHash8 | **dbd3e275**（sha256 `dbd3e2759fd7100f97aad4ca77c137b892767eb46e2cf8d3255692e991637e7a`） |
| 补丁体量 | **126,415 B**；**18 文件**；+1929 −4 |
| 合规门 | `PASS bulletking fixture compliance: 94 checks`（93 → 94） |
| 表现离线门 | 71 + 33 checks（src 未变，与 §7.11 同值） |

### 7.13 epoch 23：补丁口径校正（增量只算未合入部分）+ 前置门重跑

**为什么改口径**：本 lane 的产品提交已在 `d4855a9`（`Merge commit '8e1abe135293547765779af3b1e12a073de5205f'`，`--no-ff`）合入 main，`src` 的 8 个文件**已经属于 main**。因此 §7.11 / §7.12 里用「提前基线」算出的 `+1929 −4 / 18 文件 / 126,415 B` 会把**已合入的产品码重复计一遍**，不能当增量口径。以本节为准。

**新基线**：main = `32ed5e5e475b65048b11aa8ab0a0760ea52652d7`（epoch 23，pin 已合入）；本分支 rebase 到它（2 个提交重放，无冲突）；`MB = 32ed5e5`。

**增量（校正后）**

| 项 | 值 |
| --- | --- |
| 变更文件 | **2 个**：`tests/analyze_bulletking_receipts.py`、`tests/test_bulletking_room_native.ps1` |
| `-- src` 增量 | **0 个文件**（`git diff --name-only $MB..HEAD -- src` 为空 ⇒ 本分支 src 与 main 完全相同，没有悬空改动） |
| 体量 | 2,493 B；+12 −0 |
| patchHash8 | **d3a0d35c**（sha256 `d3a0d35cc9e6b08bd678c23a6d7653ff33aafb0acdfd261256a512d928979755`） |

**门读数（rebase 后重跑，全部本轮新读）**

| 门 | 读数 |
| --- | --- |
| presentation offline | `PASS bulletking presentation offline: 71 checks` |
| presentation statics | `PASS bulletking presentation statics: 33 checks` |
| fixture compliance | `PASS bulletking fixture compliance: 94 checks` |
| analyzer 强制戳 | `"introSegment": "UNCOVERED(product-gap:client-boss-intro-gull-only)"` |
| 产品构建（etgm-77-gate，`--detach` 到本 HEAD） | BUILD_EXIT=0 / error CS=0 / warning CS=72 / DLL 4,468,736 B / `f1f995d415907de6edf88320f78aefcb25d481281d4a9d8b49ce3a48375abbbf` / rsp 49,386 B / `a4d6e2dc37c36a426e5d4b17bc1990a311fa3fca43b76439998b02b2d55a89ad`（354 条）/ 04:48:59 +08:00 |
| main runner `-CompileOnly` | exit 0 / `COMPILE_ONLY_SOURCES=133` / `COMPILE_ONLY_FIXTURE_INCLUDED=True` / error CS=0 |

**前置门命令现在必须带 `-RoutePlan`**：main 的 runner 在 `tests/ProbeBossRoutePlan.ps1:238` 对「有 route 的夹具但没给 `-RoutePlan`」直接 `throw 'INVALID(route-plan-missing)'`。本轮实测：不带 → `COMPILE_ONLY_EXIT=1`；补上 `-RoutePlan tests/fixtures/boss-presentation-bulletking-room/route.json` → exit 0、133/True。这是 #86 pin/route 的既有行为，不是本票回归；本夹具的 `run.ps1` 本来就传 `RoutePlan`，不受影响。

**仍不闭合项**：① 入场段 `UNCOVERED(product-gap:client-boss-intro-gull-only)`（依赖 atlas 的 Gull-only 泛化，见 §4.0.1）；② 观察器仍是模板 `INCOMPLETE` 桩；③ **零原生证据**、窗口未开；④ 因此本票不得关闭、不得宣称客户端表现与主机一致。

### 7.14 epoch 24：观察器真实现 + 离线自证（Lead 硬规则落地）

- 基线 main = `bd075dc`（epoch 24）；rebase 无冲突。
- **观察器从模板桩变成真实现**：`tests/fixtures/boss-presentation-bulletking-room/RealPlayBossPresentationBulletKing.cs` 39 行桩 → **496 行**（其中 149 行是内联的判据块），`SummarizeBulletKingObservation()` 回填 N1..N5 + status + notes。
- **判据唯一真源** `tests/BulletKingObservationVerdicts.cs`（纯逻辑、无 Unity 引用）；同一块**内联**进 driver，因为 runner 的编译清单是共享 harness 的硬编码 `.cs` 列表（fixture 只能贡献一个 driver 文件），跨文件引用会 `error CS0246`。两块由离线门**逐字节比对**（statics 35 条里的一条）；负控实测：改动内联块一个字 → `STATIC ASSERT FAILED: observer mirror block equals the canonical verdict block (no drift)`。
- **离线自证原始输出**（本轮实测，命令 = `tests/test_bulletking_presentation.ps1` + `tests/test_bulletking_room_native.ps1`）：
  ```
  PASS bulletking presentation offline: 71 checks
  PASS bullet king observer self-check: checked=49 passed=49 failed=[]
  PASS bullet king analyzer self-check: checked=8 passed=8 failed=[]
  PASS bulletking presentation statics: 35 checks
  PASS bulletking fixture compliance: 111 checks (boss-presentation-bulletking-room)
  ```
  自证覆盖：**每字段最小合成用例**（host 全相位 / client 全相位 / 全 phase-absent / 王座计数未知 -1）；**负控**（root 签名置 null、wall 置 null、`lights=-1`、`hatEvents=-1` 都必须显式 `MISSING(input-dropped)`，`readings=null` 必须抛 `ArgumentNullException`）；**禁值断言**（任何字段都不得出现 `unobserved(not-implemented)`）。分析器自检 8 条 = 2 正向 + 6 负向（桩串、root 不一致、字段缺失、N1 未盖章、输入被删、observed vs absent）。
- **门级负控（实机化的两条）**：删掉 driver 的 `BulletKingObservation.N3 = n3;` → 合规门红（`ASSERT FAILED: observer assigns observation.N3`）；把内联块改一个字 → statics 红。两者都当场复原并复跑绿。
- **`-CompileOnly`（真编译验证，非纸面）**：`COMPILE_ONLY_EXIT=0`、`COMPILE_ONLY_SOURCES=133`、`COMPILE_ONLY_FIXTURE_INCLUDED=True`、**error CS=0**（145 warning 全部来自他人 harness 文件）。过程中踩到并修掉一个真坑：`out string triple` 的内联声明是 C# 7，而 runner 用 `-langversion:5` 编夹具 driver ⇒ 11 条 error CS；改成 C# 5 的先声明后 `out` 后归零。
- **资产表口径（epoch 24 起强制）**：`docs/current/boss-asset-table-20261025.md:68` 的本票行 = `#77 | Bullet King | floor 1 | CASTLEGEON | ffca09398635467da3b1f4a54bcfda80 | BulletKingRoom01 | unverified`；表里注明「guid 已原生取证；**房名待窗口钉死**（否则 `INVALID(fixture:seed-baseline-diverged)`）」。因此本票记 **`UNVERIFIED(asset:bulletking-room-name)`**：`BulletKingRoom01` 是生成器输入，真名由窗口第一次运行钉死；房名不符时 `run.ps1` 的 roomEntry 断言会直接拒收，不会静默通过。guid / 层 / tileset 与表一致，无需改。
- **身份（本次）**

| 项 | 值 |
| --- | --- |
| src/tests 身份提交 | `56a678d` |
| merge-base | `bd075dce482968dfefa02cd562b94d02f0a11010` |
| patchHash8 | **85a28970**（sha256 `85a2897013381907f1449c1137e03b4efe46675d590e38551fd1e722520f67c5`） |
| 补丁体量 | **60,251 B**；**6 文件**；+981 −13；`-- src` 增量 **0** |

**仍不闭合**：① 零原生证据（窗未开）② 入场段 `UNCOVERED` ③ 房名 `UNVERIFIED(asset:…)` ④ 观察器已自证、已真编译，但**没在真机跑过**。

### 7.15 层判定口径更正（`BossTable_XX` 前缀**不是**层号）+ 本票代码已合入

**sisyphus 2026-10-25 更正**：#80 用 UnityPy 只读实读 `AAA_BOSS_MANAGER.BossFloorData`（pathId 5974075702160152746）得到 8 层权威映射；**不得用资产表前缀推层**（`02a_HighPriest` 属 4 层、`01a_Blobulord` 属隐藏 Sewers、`04_OldKing` 属隐藏 Cathedral）。

**本票核对结果（无需改任何参数）**

| 项 | 本票值 | BossFloorData 权威行 | 一致 |
| --- | --- | --- | --- |
| 目标层 | 1 | `01_BulletKing` 属 **1 层 Castle** | ✓ |
| tileset | `CASTLEGEON`（=2） | 1 层 = Castle `CASTLEGEON`=2 | ✓ |
| bossGuid | `ffca09398635467da3b1f4a54bcfda80` | `AIActor.EnemyGuid` 已证为身份 guid（同读法 11 个已知 Boss 全等） | ✓ |
| 房名 | `BulletKingRoom01` | 仍 `UNVERIFIED`（表 :68 与 §7.14 记录一致：待窗口钉死） | 待窗 |

补充口径：本票是**第 1 层**，`BossFloorData` 的层判定与 §4.0 的「原生开局即 1 层、无需电梯下降」结论一致，因此 route 的 `steps[0].expect.floor = 1` 不动。前缀规则只影响他人票（#89/#81/#78），本票不受影响。该更正落在 `578d5b6`，现已随 `d6d4e27` 合入 main；权威行是 `docs/current/boss-asset-table-20261025.md:49`（`BossFloorData[0]` = `Castle` / `2` = `CASTLEGEON` / `BossTable_01_BulletBros` / `01_BulletKing` / `01_GatlingGull`），本票行现为同文件 `:68`（§1.2 插入后行号下移）。

**交付状态（重要）**：本票的 `src`+`tests` 全部改动**已随 `ed16601`（`Merge commit 'dc703c63ab925d49fdea07aa643e3b627bd92ebb'`）进入 main**。因此本分支相对当前 main（`edfaf711c405715e22d1515587e99c7fa78ae5ff`）的**增量补丁为空**：`git diff $(git merge-base main HEAD)..HEAD -- src tests` = 0 文件 / 0 字节（空 diff 的 sha256 = `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`）。本 lane 后续只有文档改动，不再有代码增量。

**仍不闭合**：① 零原生证据（窗未开）② 入场段 `UNCOVERED(product-gap:client-boss-intro-gull-only)` ③ 房名 `UNVERIFIED(asset:bulletking-room-name)` ④ 观察器已自证并真编译，但未在真机运行。

### 7.16 收单形态自评（Lead 收单政策 2026-10-25；本票当前 = 卡住了）

**政策逐条对照**

| 政策条件 | 本票现状 | 结论 |
| --- | --- | --- |
| ① 票面 **P0/主判据**全部有真实原生读数且 PASS（不接受推算、不接受主机侧替代客机侧） | **一条都没有**：本票至今**零原生证据**（窗口未开）。现有读数全部是离线门（合成读数 49 条自证、静态断言 111+35）与编译前置门（`-CompileOnly 133/True`），**都不是原生读数** | **不满足** |
| ② 每条 `UNCOVERED(...)` 有明确归属 | 只有一条：**N1 入场** = `UNCOVERED(product-gap:client-boss-intro-gull-only)` ⇒ 归属 **#317（客机 Boss 入场泛化）**，Lead 已按 A 类批准（§4.0.1）。除此之外本票**没有**其它 UNCOVERED。**承接票约定**：`client-boss-intro-gull-only` 一律归 **#317**；若后续窗口出现其它 `UNCOVERED(product-gap:*)` 通道（`g2-direct-audio` / `dragun-spawnbones-debris` / `room-customAmbient` / `boss-healthbar-jammed` / `jammed-replica-body-parts` / `treadnaught-exhaust-particles` / `treadnaught-hatch-pop` 等），一律归**伞票 #318**；route 能力类归 route v3（#86 需求）或 #318 视内容而定。**不许用「超出本票范围」代替归属。** | **满足** |
| ③ 每条 `INCOMPLETE(...)` 写清类别，且不含「没实现却当没发生」 | 见下表逐条归类；**不含**「没实现当没发生」：`unobserved(not-implemented)` 被常量、门断言、自证三重禁止（负控实测） | **满足** |

**`INCOMPLETE` / 空值逐条归类（本票可能出现的全部形态）**

| 出现的字符串 | 出处 | 类别 | 说明 |
| --- | --- | --- | --- |
| `INCOMPLETE(native-readings-recorded; n1..n5 need per-end cross-check)` | 观察器 status | **量具状态（设计态）** | 观察器**永不**自证 PASS 是 Lead 硬规则；PASS 由分析器交叉判定授予。不是缺陷，也不是「没实现」 |
| `INCOMPLETE(presentation-not-earned)` | 分析器 | **相位未发生 / 未达判据** | 双端 N2..N5 任一未 observed、或键值不等、或 N1 未按要求盖章 |
| `INCOMPLETE(receipts)` | 分析器 | **量具缺陷（收据缺失/不一致）** | 收据缺失、productSha256 不一致、dungeonSha 不一致 |
| `INCOMPLETE(four-lines)` | 共享夹具 | **载具/流程未满足四行** | room/gather/introCardBar 任一未达成 |
| `unobserved(phase-absent)` | 判据层（N1..N5 任一） | **相位未发生** | 例：N4 没死、N5 墙没开、N1 主机没跑入场；数值仍然写出来（samples= 等），不是空白 |
| `MISSING(input-dropped)` | 判据层 | **量具缺陷（输入被删/被破坏）** | 采样抛异常或字段为 null 时显式标缺；负控已验证（root=null / wall=null / lights=-1 / hatEvents=-1） |
| `unobserved(not-implemented)` | —— | **禁止出现** | 常量 NotImplemented + 合规门断言 + 自证 AssertNoStub 三重拦截 |

**本票当前收单形态（三选一）**：**卡住了**，`BLOCKED(native-window-not-scheduled)`。

- 为什么不是「通过关闭」：条件 ① 零原生读数；且 **P0 里的 N1（入场）依赖客机入场回放** —— `#317` 未落地前 N1 不可能有客机侧真实读数 ⇒ **在 `#317` 落地（或 Lead 按 `#317` 的验收口径决定 N1 的处理方式）之前，条件 ① 结构上无法满足**；不得用「超出本票范围」代替归属。
- 为什么不是「退回修正」：窗口还没跑过，没有任何失败读数，不存在可归因于产品的失败。
- 解除条件：① prometheus 在 sisyphus 的 GO 下开窗并产出双端收据；② `#317` 落地，或 Lead 按 `#317` 的验收口径决定 N1 的处理方式；③ 分析器交叉判定给 `NATIVE_OBSERVED_REVIEW_REQUIRED`。

**如果窗口跑出读数，形态怎么转**

| 窗口结果 | 形态 | 动作 |
| --- | --- | --- |
| N2..N5 双端逐键相等 + N1 按 §4.0.1 盖章（#317 已落地或已获豁免） | **通过关闭** | 交 minos 签；附收据路径、分析器 JSON、productSha256 |
| 任一 P0 出现失败读数且属产品问题 | **退回修正**（保持 open 回 lane 修） | 不改判据、不放宽阈值；把失败读数与对应 N* 字段原样贴回票里 |
| 结构不可达（房名始终不符 ⇒ `INVALID(fixture:seed-baseline-diverged)`，或窗口拿不到干净启动） | **卡住了** | 打标签 + 写 `BLOCKED(<具体码>)`，保持 open，并同步更新资产表 :68 的 `UNVERIFIED(asset:bulletking-room-name)` |

**禁止项自检（政策第三条）**

- 不把 UNCOVERED 当 PASS：N1 明文「不得判 PASS」，且只在双端都盖章或都 phase-absent 时才不被判不一致。
- 不把 INCOMPLETE 当通过：PASS 只能由分析器授予（观察器写死 INCOMPLETE）。
- 不用「次数够多」替代判据：N2..N5 判据是**逐键相等 / 有序序列相等**，没有任何计数阈值；samples 只作可复核上下文。
- 不用主机侧读数冒充客机侧：N2..N5 必须**双端**都有 observed 且逐键相等；一端 observed 一端 absent 直接判不一致（分析器自检第 8 条负控即此情形）。

**采样频率与归属（sisyphus 2026-10-25 定口径）**：本票采样 4 Hz（`next = now + 0.25f`），判据为签名/逐键相等；**逐帧级一致性不在本票范围，归 `#316`**。条件②因此有归属。

### 7.17 GO-77 实测后的观察器接线（gull 已验证形态）

**GO-77 实测现象**：A/B 两端都是 `observation.status=INCOMPLETE(native-presentation-not-implemented)`、`N1..N5` 全 `unobserved`、`notes=` 模板串 ⇒ 收据里拿到的是**默认观察对象**，说明收尾代码没跑。

**根因（我这边）**：旧实现的 `SummarizeBulletKingObservation()` 写在 `while` 循环**之后**。窗口切场景 / `StopCoroutine` / Dispose 时协程被中断，循环之后的代码永不执行，于是 N1..N5 / status / notes 一次都没写回，收据只剩默认值。这正是 gull 夹具当年用 `try/finally` 修掉的同一个坑（`RealPlayBossPresentationGatlingGull.cs:571-572` 的原注释就是这件事）。

**本轮接线（照 gull 已验证形态）**

| 形态要素 | 落点 |
| --- | --- |
| `BK-OBSERVER attach` 首行（带 role/product/room/bossGuid/targetFloor/budgetSeconds） | `ObserveBulletKingPresentation` 开头 |
| 每相位一行 `BK-OBSERVER attach role=… phase=… samples=…` | 相位变化时（`BkPhase()`: begin/intro/fight/death/retired/waiting） |
| `BK-ALIVE observedSeconds=… samples=… phase=…` | 每 2 s（= 8 × 0.25 s） |
| `0.25 s` 采样与发布节奏 | `next = now + 0.25f` |
| `observedSeconds` + `exitReason` | `exitReason ∈ {deadline, death-chain, retired, disposed}`，`BkElapsed()` 取整 |
| `BK-SUMMARY` / `BK-OBSERVER exit` | **`try/finally` 的 finally 里**，协程被 Dispose 也照样出收尾 |
| `windowFull` | `BulletKingObservationVerdicts.WindowFull(observedSeconds, exitReason, budgetSeconds)`；`budgetSeconds` 来自 `BossFixtureRegistrationIdentity.observationSeconds`（= fixture.json 的 120 s），**驱动里没有硬编码阈值** |
| 收尾行不被日志上限吞掉 | `BulletKingLog` 对 `BK-SUMMARY`/`BK-OBSERVER exit`/`RESULT`/`N1..N5` 豁免 240 行上限 |

**新判据语义（Lead 2026-10-25 定，避免歧义）**

- 观察器**从没进过 Boss 房** ⇒ N1..N5 全部 `unobserved(phase-absent:never-entered-boss-room)`（`BulletKingReadings.enteredRoom=false`）。
- **进了房但一次都没采到** ⇒ 全部 `unobserved(phase-absent:no-samples)`。
- 相位确实没发生 ⇒ `unobserved(phase-absent:<具体原因>)`：`intro-not-started` / `no-fight-samples` / `no-toadie` / `toadie-stable` / `no-death` / `wall-not-open`。
- `native-presentation-not-implemented` 只适用于「进了房但驱动返回未实现」；本观察器**永不**返回它（判据层常量 `NotImplemented` 只作禁止值 + 门断言 + 自证 `AssertNoStub`）。

**门读数（本轮，全绿）**

| 门 | 读数 |
| --- | --- |
| static | `bulletking presentation statics: 35 checks`；`fixture compliance: **128** checks`（新增 18 条：never-entered / no-samples / attach / ALIVE / SUMMARY / exit 五个发射行 / windowFull / budget 来自 fixture / 窗口上限必须读 budget / `120f` 只许出现在 identity 声明行 / **finally 收紧为跨行位置断言（3 条）** / enteredRoom / 桩串排除） |
| observation | `observer self-check: **checked=66 passed=66 failed=[]**`（新增：never-entered、no-samples、windowFull 4 例、enteredRoom/observedSeconds/exitReason 记录）；`analyzer self-check: checked=8 passed=8 failed=[]` |
| transport | 0xCE 三点断言全绿：`Row(0xCE, ChannelId.Event, DeliveryKind.ReliableNoNagle …)`、`IsCompletePacket` 形状分支、`IsWorldPayload` 白名单（均在 statics 35 内） |
| 编译前置 | 产品 `-BuildOnly` → `BUILD_EXIT=0`、`error CS=0`；`-CompileOnly -RoutePlan …` → `COMPILE_ONLY_EXIT=0`、`SOURCES=133`、`FIXTURE_INCLUDED=True`、`error CS=0` |

**边界（本条遵守）**：没动 `tests/RealPlayBossPresentationFixture.cs`（#86）、没动 gull 夹具、没动 #316 产品访问器；**seed/route 基线交给 #322**，本 lane 未改任何 seed；观察器仍**永不**自证 PASS（status 固定 INCOMPLETE，PASS 由分析器交叉判定）。

**身份（本轮）**

| 项 | 值 |
| --- | --- |
| HEAD | `b80216786022782e33c12958e7c42dcf8744a858` |
| merge-base | `b22352f5e9267dfa79fefdbbaa00070c90213bb6`（= 当前 main） |
| cumulative（`d3f67bf7..HEAD`，批2 门内断言） | **1,978 B** / **1 文件**（`tests/test_bulletking_room_native.ps1`）/ sha256 `b70c4939f538f10a21e68756976f1a33a7b4c24555b0eff24d7fdbd6ec244515` |
| incremental | 同 cumulative（批2 只动了一个门文件） |
| `-- src` 增量 | **0 文件** |
| overlapFiles | `tests/BulletKingObservationVerdicts.cs`、`tests/BulletKingObservationVerdictsTests.cs`、`tests/fixtures/boss-presentation-bulletking-room/RealPlayBossPresentationBulletKing.cs`、`tests/test_bulletking_room_native.ps1`、`docs/current/issue77-bulletking-prereg.md` |


**门级负控（本轮实测，四条全红）**

| 注入的 bug | 门反应 |
| --- | --- |
| 把 `finally` 改成 `if (true)`（= GO-77 那个 bug 的形状） | `ASSERT FAILED`（finally 关键字行断言） |
| 把 `BulletKingLog("BK-SUMMARY role=` 改名 | `ASSERT FAILED`（SUMMARY 发射行断言） |
| 把窗口上限写成 `float limit = started + 120f;` | `ASSERT FAILED`（预算必须读 fixture；`120f` 只许出现在 identity 声明行） |
| **把 `SummarizeBulletKingObservation(exitReason)` 挪到 `try` 之前、finally 只留空语句** | `ASSERT FAILED`（跨行位置断言：summary 调用必须在 finally 之后并落在 600 字符内；旧「只看有一行 finally」的正则会放过这个注入） |

**批2 收紧（minos 2026-10-25）**：原先 `(?m)^\s*finally\s*$` 只证明「文件里有一行 finally」，无法排除「summary 移出去、另留空 finally」。现改为三条机械断言：

1. `finally` 关键字行存在；
2. 全文**恰好一个** `SummarizeBulletKingObservation(exitReason)` 调用点（防止外面再放一份）；
3. 该调用点位置在 finally 之后，且匹配 `(?s)finally\s*\{[\s\S]{0,600}SummarizeBulletKingObservation\(exitReason\)`（跨行，把「在 finally 块里」变成可机械验证的事实）。

负控 E（summary 挪到 `try` 之前 + finally 留空）实测红，见上表。

**另一条已转 #86（共享 conformance）**：驱动 `observationSeconds = 120f` 与 `fixture.json` 的 `120` 是同一个数的两处拷贝；本票门只断言「唯一 `120f` 且必须是 identity 声明行」，**没有**断言它等于 fixture 值。`DRIVER_IDENTITY_SECONDS_MATCH_FIXTURE` 在共享 conformance 门统一做（gull 240 / bulletking 120 / beholster 120 一并受益），本 lane 不单独改。
**送签口径**：接线完成，等排窗（`#82b → #77b → #89 → #92`）；开窗前必须过 `seedBaseline=matches` 且 `bossGuidSeen != -`（seed 由 #322 修，我不动）。
### 7.18 批2 身份（代码提交与文档头分开记；不写预测性数字）

| 项 | 值 |
| --- | --- |
| 代码提交（本批唯一代码改动 = 门断言收紧） | `7339b35c` |
| 文档头（lane HEAD） | 以 `git rev-parse HEAD` 为准 —— 本表所在提交本身就是文档头，写死会自引用 |
| 批2 时的 merge-base | `6affff3e4e94cd3faeaa7427a3d889d88bccc235`（当时 main 尖端） |
| 批2 补丁（`d3f67bf7..7339b35c`，src+tests） | **1,978 B** / **1 文件**（`tests/test_bulletking_room_native.ps1`）/ sha256 `b70c4939f538f10a21e68756976f1a33a7b4c24555b0eff24d7fdbd6ec244515` |
| incremental | 同上一行（批2 只动门文件；文档不计入 src+tests 口径） |
| `-- src` 增量 | **0 文件** |
| PREREG | 行数 / 字节 / sha256 一律以 `git show HEAD:docs/current/issue77-bulletking-prereg.md` 再 `wc -lc` 与 `sha256sum` 为准 —— 文内写预测值必然被下一次 docs 提交打脸（本节上一版就写错过一次字节数） |
| 门读数 | static `35` + compliance `128`；observation `66/66` + analyzer `8/8`；transport 0xCE 三点全绿 |

批2 只做了一件事：把 `finally` 断言从「文件里有一行 finally」收紧为**跨行位置断言**（并配负控 E）。`DRIVER_IDENTITY_SECONDS_MATCH_FIXTURE` 按 minos 指示留在共享 conformance 门（#86），本 lane 不改。

### 7.19 floor-1 boss 选择机制（GO-SEED-2 12/12 同房的离线解释）

**一句可复算的结论**：floor 1 的 boss = `BossManager.SelectBossRoom()`；`BossFloorData[0]`（`Castle` / `CASTLEGEON`）三个条目里 `BossTable_01_BulletKing` 要「该存档已遭遇过 `GatlingGullRoom02`」、`BossTable_01_BulletBros` 要「已遭遇过 `BulletKingRoom01`」才通过 `GlobalPrereqsValid()`，而 `BossTable_01_GatlingGull` 无门槛、其 5 个房间里**只有 `GatlingGullRoom02` 不带前置**（其余要求 `TIMES_REACHED_GUNGEON` > 0/4/9）⇒ **全新存档的 floor 1 恒为 `GatlingGullRoom02`，与 seed 无关**；BK 只在「该存档已遭遇过 `GatlingGullRoom02`」之后才以 1/3 权重进池。

**① floor-1 boss 由哪条路径决定（源码行号）**

- 调用点：`decompiled/Dungeonator/LoopFlowBuilder.cs:1035` —— `if (buildData.node.UsesGlobalBossData) buildData.assignedPrototypeRoom = GameManager.Instance.BossManager.SelectBossRoom();`（`DungeonFlowBuilder.cs:677` 另用 `SelectBossTable()` 取候选表）。
- `BossManager.SelectBossRoom()`：`decompiled/BossManager.cs:33-77` —— `:35-38` 若 `PriorFloorSelectedBossRoom != null` **直接返回钉房**（与 seed 无关）；`:39` 取表；`:44-56` `OverrideBosses` 覆盖；`:65` `GenericRoomTable.SelectByWeight()`；`:75` 写回钉房。
- 取表：`SelectBossTable()`（`:79-84`）→ `GetBossDataForFloor(tilesetId)`（`:16-31`）：按 `AssociatedTilesets` 位掩码匹配 `BossFloorData[i]`，floor 1 = tileset 2 = `BossFloorData[0]`（`Annotation=Castle`）。**floor 1 不是 GlobalDungeonData 固定 boss**，`GlobalDungeonData.ValidTilesets` 只提供位掩码。
- 选 boss：`decompiled/BossFloorEntry.cs:16-42` —— 先 `GlobalPrereqsValid()` 过滤，再按 `BossWeight × GetWeightModifier()` 加权抽（`:29` 用 `BraveRandom.GenerationRandomValue()`）；`IndividualBossFloorEntry.cs:12-40` 的 modifier 由 `QueryRoomDifferentiator` 与「上一次打过的 boss」决定。
- 选房：`decompiled/WeightedRoomCollection.cs:20-62` `SelectByWeight()`（`:50` 同样用 `BraveRandom.GenerationRandomValue()`），过滤条件是 `WeightedRoom.additionalPrerequisites` + `PrototypeDungeonRoom.CheckPrerequisites()`（`decompiled/PrototypeDungeonRoom.cs:593-615`）。
- 覆盖表：`OverrideBosses` 全库只有一条 `Boss Door Mimic`（`AssociatedTilesets=49`、`ChanceToOverride=0.01333`），与本现象无关。

**② 探针是否清空（清空代码行 + 同帧性）**

- 探针：`tests/GenerationProbe.cs:171-172` 在 `InitializeForRunWithSeed`（`:175-176`）与 `GenerateDungeonLayoutDeferred()`（`:192`）**之前**清空 `BossManager.PriorFloorSelectedBossRoom = null;` 与 `BossManager.HasOverriddenCoreBoss = false;`；两者与生成之间没有 `yield return`（`yield` 只出现在生成循环内部 `:217`）⇒ **同一协程步内先清后生成**，不存在跨帧残留。
- 游戏自身也会清：`decompiled/Dungeonator/Dungeon.cs:499` 生成结束后置 null；`GameManager.cs:2827`（`ClearPerLevelData`）置 null；`GameManager.cs:2901` 每次开跑重置 `HasOverriddenCoreBoss`。
- 结论：**12/12 同房不是探针/override 假象**（探针既不清不干净、也不钉房）。

**③ BulletKing 在 floor 1 生成池里到底存不存在（数据依据）**

存在，但被门槛挡住。UnityPy 只读实读 `brave_resources_001` 的 `AAA_BOSS_MANAGER`（复现配方：`UnityPy.load(<游戏>/EtG_Data/StreamingAssets/Assets/brave_resources_001, .../shared_auto_001)` → 取 `m_Name == AAA_BOSS_MANAGER` 的 MonoBehaviour → `read_typetree()["BossFloorData"][0]`）：

| `BossFloorData[0].Bosses` | 表 | 权重 | 门槛（`prerequisiteType=ENCOUNTER`, `GT`, `requiredNumberOfEncounters=0`） | 房 | 房级前置 |
| --- | --- | --- | --- | --- | --- |
| [0] | `BossTable_01_BulletBros` | 1.0 | **已遭遇 `BulletKingRoom01`** | `BulletBrosRoom01` | `DEMO_MODE`（`requireDemoMode=0` ⇒ 恒过） |
| [1] | `BossTable_01_BulletKing` | 1.0 | **已遭遇 `GatlingGullRoom02`** | `BulletKingRoom01` | 无 |
| [2] | `BossTable_01_GatlingGull` | 1.0 | 无 | 5 间见下 | — |

Gull 表 5 间房的房级前置（`TrackedStats[28] = TIMES_REACHED_GUNGEON`，已用脚本按枚举顺序核对）：`GatlingGullRoom01` > 0（权重 1.0）、**`GatlingGullRoom02` 无前置（权重 1.0）**、`GatlingGullRoom03` > 0（1.0）、`GatlingGullRoom05` > 4（0.5）、`GatlingGullRoom04` > 9（0.5）。

⇒ 全新存档（`TIMES_REACHED_GUNGEON = 0`、未遭遇任何 boss 房）时，候选集 = {`BossTable_01_GatlingGull`} × {`GatlingGullRoom02`} = **单元素**，所以 10/10（合此前 12/12）必然同房；而 `dungeonSha` 各不相同（`14EE4E60` / `DD7DC32F` / `3098D2B7` / `875ED97F` / `6118D975` / `582A52CB` / `24A901C3` / `59C9E79D` / `3CD5F899` / `32E55DA5` / `FF63B244`）证明 **seed 确实生效**，只是 boss 房不走 seed。

#### 7.19.1 #322 evidence A 的两条候选解释（并列，不写单一）

- **(a) 非 virgin 存档**：该次扫描所用存档已遭遇过 `GatlingGullRoom02` ⇒ `BossTable_01_BulletKing` 通过 `GlobalPrereqsValid()` 进池（本文前面的 floor-1 门槛表）；
- **(b) 外部 pin**：该 run 走了 RealPlay 路径，`tests/RealPlayBossRoomEntry.cs:194` 写 `PriorFloorSelectedBossRoom` ⇒ 直接钉到 BK 房。

**进程内残留已排除**：pin 每 run 清（`tests/GenerationProbe.cs:175`，且清空在生成之前、同一协程步内）、遭遇历史不写（`GameStatsManager.HandleEncounteredRoom` 只在 `RoomHandler.OnEntered(p)` 里调用，`GameStatsManager.cs:962-979` / `RoomHandler.cs:518-522`），GO-SEED-3 实测 `gull02Encountered`/`After` 三 run 全 0。
**对本票/对 #322 的直接含义**

1. 「用 seed 扫出 BulletKing」在**全新存档**上前提不成立（BK 被 `GatlingGullRoom02` 遭遇门槛挡住）——继续烧 fresh seed 只会重复 Room02。
2. 要 BK 进池，必须让存档满足「已遭遇 `GatlingGullRoom02`」（走一次 floor-1 到 boss 房，或在 `unlocked` 进度存档上跑）；此时 floor-1 boss 是 Gull/King/Bros 三选一（各权重 1.0），仍需 seed 抽签。
3. 本票 fixture 用 `PinBossRoom`（`tests/RealPlayBossRoomEntry.cs:194` 写 `PriorFloorSelectedBossRoom`）本来就绕过该门槛 ⇒ **我这边不需要 seed 也能进 BK 房**；`seedBaseline` 按**声明值**记（pin 路径无基线行时合法值就是 `unknown`，取值域见 §7.24），**不要写 `seedBaseline=pin`**（该取值不存在）。

**证据（本轮生成，只读，未开窗）**：`build/bosstable-dump3.txt`（8 层全表 + 覆盖表）、`build/bosstable-dump5.txt`（门槛房名解析）、`build/bosstable-dump6.txt`（三张表的房级前置）；seed 行见 `build/322-go-seed-rooms-summary.tsv` 与 `build/generation-probe-20261025-101217-389-f9ca07/seed-room.tsv`（10 行 fresh 全 `GatlingGullRoom02`，sha 各不同）。

### 7.20 排窗形态改 `BLOCKED(gauge:…)` + 三条防混记（Lead 2026-10-25）

**形态词**：本票从 `BLOCKED(native-window-not-scheduled)` 改为 `BLOCKED(gauge:…)`——挡的不是「没窗」，而是**量具/口径尚未闭合**（seed→BK 房在本票路径上不可证，只能证房内表现）。

**① 收据两个独立字段，`pin` 不是 `matches`**：

- 必须分开打：`seedBaseline=<声明值>` 与 `pinUsed=true` / `armWrites>0`（后者沿用 `tests/RealPlayBossPresentationFixture.cs:219/471-484` 的 arm 计数）。
- **`seedBaseline` 的两步要求（GO-77b 第一窗后修正）**：①字段必须先**声明**（`route.json.seedBaseline` 或 fixture 同名字段）；②声明后必须**透传且值等于声明值**。取值域是 `unset` / `unknown` / `diverged` / `matches`（`tests/ProbeBossRoutePlan.ps1:221-247`）——**没有 `pin` 这个取值**；pin 夹具在没有基线行时合法取值就是 `unknown`（本窗实测见 §7.24）。
- **任何汇总表的「seed 命中」列对 BK 一律写 `n/a(pin-path)`**，不许写 `pin`、更不许写 `matches`。
- 依据：pin 走的是 `BossManager.SelectBossRoom()` 的 `:35-38` 短路，绕过了 `GlobalPrereqsValid()`；`seedBaseline=matches` 在 BK 上**永远不可能成立**（floor-1 BK 需「已遭遇 GatlingGullRoom02」，见 §7.19）。

**② 本窗能力的明文边界**：本票用 pin 绕过 `GlobalPrereqsValid`，因此**本窗不能证明 seed→BK 房**，只能证明「BK 房内的客户端表现与主机原生一致」。N2..N5 的判据不受影响；N1 仍是 `UNCOVERED(product-gap:client-boss-intro-gull-only)`（归 #317）。

**③ 进房后仍走完整七步首查，且 guid 必须是 BK 自己的**：`bossGuidSeen` 必须是 `ffca09398635467da3b1f4a54bcfda80`、`bossPlacedCount=1`；**禁止复用 gull 的 guid/房名**（gull 是 `f3b04a06…`/GatlingGullRoom* 系，混用会让「进了 BK 房」变成假阳性）。

**④ 硬规则引用（已核到 main 实体：`docs/current/prereg-hard-rules.md`，`6ee9ab39` 创建、`492f9718` 扩到 R1–R12）**：本票直接受 **R1/R2/R4/R10/R11/R12** 约束，逐条落点见 §7.22。

**⑤ 与 #322/#82 的接口**：基线表已按 Lead 要求拆成 `saveKind` / `encounterHistory` / `seedEffect` 三列并加 `bossRoomSource`（BK 行写 `prereq-derived`，pin 路径写 `pin`）；探针新增 `PROBESTATE/POSTSTATE` 三列供判定；本批**不动** `tests/ProbeBossRoutePlan.ps1`，故与 #82 的 `2:3:fresh` 行无冲突（详见 #322 文档的合并顺序说明）。

### 7.21 批3 R2 修正（minos 2026-10-25：两处硬伤 + 三条要求）

**R2-1「未观测」不得写成数值**：`GenerationProbe.QueryGull02Encountered()` 的 `return -1` 与 `Read-StateField` 的 `return ''` 都改掉了 —— 现在两端统一写/透传 **`unobserved(input-missing:<字段>)`**（`timesReachedGungeon` 与 `gull02Encountered` 两个字段都覆盖；`-1` 会被读成「遇到 -1 次」、空串会被读成 0，正是 `replicaTable=-1` 的同类反例）。

**R2-2 `pinWasNull` 恒为 1、无信息量**：它在本探针 `PriorFloorSelectedBossRoom = null;` **之后**读。已删除，改成两个真实信号：

- `PROBESTATE.pinBeforeClear` —— **清空前**读，=1 表示上一 run / 别的 harness 留下的钉房残留（这正是 Lead 的「同进程残留」假设要看的量）；
- `POSTSTATE.pinAfterGen` —— 生成后读，=1 表示生成期 `SelectBossRoom` 真的写过 pin（与「被钉房」区分开）。

**三条要求落地**：

1. `bossRoomSource` 不许落空：空/未知一律 `unknown(no-probe-state)`（`saveKind`/`encounterHistory`/`seedEffect` 同理），已写进 #322 基线表的列义。
2. 「floor 2/4 三表与房级全 0 gate」标注为 **`verified-by-lane (UnityPy 实读) / not-verified-by-signer`**（minos 只核到 `GetWeightModifier()` 的 0.5 分支），已写进 #322 文档。
3. 本节的 patch/PREREG 三字段 + `HEAD_src/base_src/main_src` + `errors=/warnings=` 见下面「批3 身份」。

**自证（改后实测）**：结构测试 `8 → 19 → **25** checks PASS`（新增：pin 清空前读、`unobserved(input-missing:` 标记、无 `gull02Encountered=-1`、runner 透传标记、合成缺失行解析）；探针离线编译 `PROBE_CSC_EXIT=0 / error CS=0 / warning CS=0 / 29,696 B`；产品 `-BuildOnly` `BUILD_EXIT=0 / error CS=0 / warning CS=72`。

### 7.22 硬规则 R1–R14 在本票的落点（`docs/current/prereg-hard-rules.md`）

**R1 连续同结果先解释机制**：§7.19 就是这条的产物——12/12 同房不是 seed 选得不好，而是 floor-1 门槛决定；以后出现「连续 3 个 seed 同结果」，先出机制结论再决定是否烧窗。

**R2 三态不许压两态**：本票新加三列（`timesReachedGungeon` / `gull02Encountered` / `pin*`）读不到时**一律** `unobserved(input-missing:<字段>)`，探针端与 `Read-StateField` 端都原样透传；结构回归断言 `-not ($text -match 'gull02Encountered=-1')` 挡住回退。历史反例（`pinUsed` 未观测写 `false`、`replicaTable=-1` 当 `0`）与本票原稿同类，已改。

**R4 seed→boss 房前先查门槛**：floor-1 门槛权威表见 §7.19；`BossFloorData[0]` 三条目 + `GatlingGullRoom02` 遭遇计数是本票任何 seed 陈述的前置。基线行四字段 + `dungeonSha` + 来源路径缺一不得入表。

**R10 wrapper 必须透传夹具声明的每个有运行时效果的键（正负控成对）**：GO-77b 的 wrapper 必须显式透传 `seed` / `pinBossRoom` / `-HostSaveDirectory` / `-ClientSaveDirectory`，并**成对**给出：

- 正控：`pinBossRoom=true` + 夹具声明 seed ⇒ 必须进 BK 房（`bossGuidSeen=ffca0939…`、`placed=1`）；
- 负控：`-Seed 4` ⇒ 必须红（`INVALID(fixture:seed-baseline-diverged)`）；`pinBossRoom=false` ⇒ 必须红（`INVALID(fixture:pin-not-honoured)`）。

只写负控不算证明「对的时候过得去」——这正是 GO-89/GO-82b 两次烧窗的原因。

**R11 夹具能力缺口 ⇒ 记夹具缺陷**：若 GO-77b 因夹具缺能力（如 pin 未生效、save dirs 未透传）而失败，形态写 **`BLOCKED(fixture:<原因>)`** 并明写「**本窗未产生任何产品读数**」，**不得**记成产品问题。

**R12 字样出现 ≠ 判据成立**：收据里出现 `seedBaseline=pin` / `pinUsed=true` **不算**任何判据；BK 判据只看 `bossGuidSeen=ffca09398635467da3b1f4a54bcfda80` 且 `bossPlacedCount=1`，且必须确认它们对应的是**夹具请求的 seed/pin**，不是 runner 默认值。

**R13 观察 ≠ 判据**：收据里出现 `seedBaseline=pin` / `pinUsed=true`、或房内看到正确 boss，都只是**观察**；BK 的判据只有 `bossGuidSeen=ffca09398635467da3b1f4a54bcfda80` + `bossPlacedCount=1` + N1..N5 逐项判读（阈值来源见 §7.23 第 7 条）。`INCOMPLETE(...)` 不得因「看起来对」升格为 PASS。

**R14 换行符必须字节计数**：本票任何「EOL/伪重写」结论只认字节计数（`git cat-file blob <rev>:<path> | tr -cd "\r" | wc -c`），不认 `awk "/\r/"` 之类正则口径（POSIX awk 把 `\r` 当字面 `r`，会恒得 0）。实测基线：`bab7b737:tests/run_generation_probe.ps1` CR=308，`93572a16` CR=324（324 = 308+16 行，配 `+19/−3` 自洽）。
**附（同样适用）**：**R8** 首行四值 + `floor N seed = base + 7919·N`（收据分写「请求 seed」与「实际 floor seed」）；**R9** 一切字节/sha 必须标口径，本票 sign-off 用 `canonical`（`git diff --binary <base>..<rev> -- src tests | wc -c`）；**R5** 基线行删除/改写留三件（原值/现结论/依据）；**R3** 身份串不推测补全。

### 7.23 GO-77b 开窗前可核对清单

开窗前逐条打勾；缺一条不得标「窗口失败」，按 R11 记 `BLOCKED(fixture:<原因>)` + 「本窗未产生任何产品读数」。

**1. wrapper 透传四键（R10）**：`tests/fixtures/boss-presentation-bulletking-room/run.ps1` 必须显式把 `Seed` / `PinBossRoom`（→ `BossPresentationFixturePinBossRoom`）/ `HostSaveDirectory` / `ClientSaveDirectory` 放进 `$arguments`，**并**在 `-Argv` 清单里列出对应 flag。

**2. 透传的离线自证（不开窗）**：`tests/test_bulletking_wrapper_argv.ps1` 用 `-EmitArgvOnly`（在 preflight **之前** `exit 0`）序列化最终 `$arguments` 并比对：

- 正控：`Seed == fixture.seed`、`BossPresentationFixturePinBossRoom == fixture.pinBossRoom`、两个 save dir 等于传入值，且**不创建 output 目录、不产生 `compile-preflight-*`**（证明该开关不会开窗）；
- 负控（四条必须红）：`-Seed 4` ⇒ `INVALID(fixture:seed-baseline-diverged)`；`-PinBossRoom false` ⇒ `INVALID(fixture:pin-not-honoured)`；从 wrapper 删掉 `Seed` ⇒ 判据报 `argv:seed-missing`；删掉 `ClientSaveDirectory` ⇒ 判据报 `argv:client-save-missing`；
- 非空断言：把正控 JSON 的 `Seed` 改成 4，同一判据必须报 `argv:seed-mismatch`（防止判据恒绿）。

**3. 绑定门 per-target 例外 + 参数化变异负控**：`tests/check-fixture-launcher-binding.ps1` 的例外表按 target 记（只有 gull 豁免 `HostSaveDirectory`，行为逐字不变）；bulletking 四个新 flag 必须全部出现在 `-Argv`。

新增 `tests/test_fixture_wrapper_mutations.ps1`（参数化，不手写 9 份）：对 **9 个 target** 逐一复制 wrapper 到 `build/mut/` 并删掉一行转发（`$arguments` 里的 `RoutePlan = ...`；bulletking 另加一例删 `$arguments.Seed = ...`），断言**同一个** binding 门变红。实测：`positive_green=9/9`、`mutationA_red=9/9`、`mutationB_red=1/1`（33 checks）。

失败信息统一三点名：`argv:<key>-missing fixture=<id> key=<key> wrapper=<path>`（GO-82b 的教训：原信息只说「缺了个东西」，要人肉翻代码才能定位到夹具/键/文件）。

另：`-PinBossRoom` 的空串不再静默回落 —— 显式抛 `INVALID(fixture:pin-argument-empty) fixture=... key=PinBossRoom wrapper=...`，非法值抛 `INVALID(fixture:pin-argument-invalid)`；`test_bulletking_wrapper_argv.ps1` 相应加第 5 条负控（14 → 15 checks）。

**4. R12「字样出现 ≠ 判据成立」**：`seedBaseline=<声明值>`（取值域 `unset|unknown|diverged|matches`，**无 `pin`**，见 §7.24）/ `pinUsed=true` 只作记录；判据只看第 7 条的数值。

**5. R11 夹具缺口记法**：若因夹具能力不足失败 ⇒ `BLOCKED(fixture:<原因>)` + 「**本窗未产生任何产品读数**」，**不得**记成产品问题。

**6. R8/R9 身份与口径**：收据首行回显四值（DLL sha256 lower+UPPER / bytes / mtime / rsp sha256）+ `baseMainTree` + `product.srcTree`；**分写**「请求 seed」与「实际 floor seed（`base + 7919·N`，`src/EtgMultiplayerMod.cs:161` / `:2956-2958`）」；一切字节/sha 标 `canonical` 口径并附可复算命令。

**7. 收单口径（R13：观察 ≠ 判据）+ 每项阈值来源**：

| 判据 | 合格阈值 | 阈值来源 |
| --- | --- | --- |
| `bossGuidSeen` | `ffca09398635467da3b1f4a54bcfda80` | `fixture.json.bossGuid`（机器可读，唯一权威） |
| `bossPlacedCount` | `1` | `fixture.json` + `tests/run_real_play_probe.ps1` 的 boss-room-entry 断言 |
| 房名 | `BulletKingRoom01` | `fixture.json.expectedRoom.name` |
| N1（intro/王座） | 当前 `UNCOVERED(product-gap:client-boss-intro-gull-only)` | `tests/BulletKingObservationVerdicts.cs` 的 `GullOnlyGap` + PREREG §4.1.1（归 #317，本票不判 PASS） |
| N2–N5 各字段 | 逐项 `observed` / `unobserved(<原因>)` / `MISSING(<字段>)` 三态 | `tests/BulletKingObservationVerdicts.cs` 常量（`NotImplemented`/`NeverEntered`/`NoSamples`/`InputMissing`/`StatusIncomplete`）+ PREREG §4.1 判据表 |
| 窗口完整性 | `observedSeconds >= budgetSeconds` 且 `exitReason == deadline` | `WindowFull(...)`（`budgetSeconds = fixture.observationSeconds = 120f`） |

**8. 多 run 同进程扫描的使用边界**：pin 跨 run 粘滞是事实（`pinBeforeClear` 0→1→1）；本探针每 run 生成前显式清 pin（`tests/GenerationProbe.cs:175`），故多 run 结果在 floor 选择上仍可比；但 `pinBeforeClear` 只能作诊断列，不得当作 virgin 判据；任何 harness 若不清 pin，其多 run 结果不得用于 seed→房 结论。
⇒ 每个阈值都来自 **fixture.json 或 PREREG/verdicts 常量**，不靠读收据的人主观判断；收据写 `INCOMPLETE` 就按 `INCOMPLETE` 记，不因「看起来对」升格。
### 7.24 GO-77b 窗口 #1（2026-10-25）记录：`BLOCKED(fixture:pin-audit-failed)`

**形态**：`BLOCKED(fixture:pin-audit-failed)`。**本窗未产生任何产品读数**（R11）。

**pin 侧做对的一半（阳性项照录，不作通过判据）**：

- `armWrites=1`、`priorFloorSelectedBossRoomTouched=true`；
- `pinResolveHow … bestPlacedHits=1 match=BulletKingRoom01/df123190-3f46-4488-a491-52d8dcf2720d`（候选全列：`BulletKingRoom01:hits=1`，其余 `hits=0`）；
- 四键 argv 全中（`Seed=892780657` / `BossPresentationFixturePinBossRoom=true` / 两个 save dir 均到达 runner），`FloorCount=2` 未绑 `targetFloor`；
- 无 NRE（A0B0）；`save.real=unchanged(6/6)`；探针 warnings **136 < 147**（未增）；`COMPILE_ONLY_SOURCES=133`，sha `e5a60e82…`。

**pin 侧失败的一半（本窗被 BLOCKED 的唯一原因）**：

- `pinAuditHow … scan:room=- guid=14046d71-2c19-4a37-80e8-efb8c08a0673 sub=FLOOR_BOSS at=52,13 pinned=0`；
- `pinAuditRoomName=GatlingGullRoom04`、`pinAuditMatched=false`。

⇒ **pin 写进了存档，但生成出来的 floor-1 boss 房是 `GatlingGullRoom04`（guid `14046d71…`），不是被钉的 `BulletKingRoom01`（原型 guid `df123190…`）**。

**`seedBaseline` 一项的实测缺口**：`seedBaseline=` 实测为 `unknown` —— `argv-emitted.json` 无 `BossPresentationFixtureSeedBaseline` 键、`route.json` 无 `seedBaseline` 字段、runner 只 `Arg("-etgm-boss-seed-baseline") ?? "-"`（`tests/RealPlayBossPresentationFixture.cs:1978`），`tests/run_real_play_probe.ps1:1408` 从 `$bossRoutePlan.SeedBaseline` 取；而 `tests/ProbeBossRoutePlan.ps1:221-247` 在 pin 路径、无基线行时**本就产 `unknown`**。故本项记：

`seedBaseline=MISSING(route.json-no-seedBaseline-field;runner-received-unknown)`

并明确：**「`seedBaseline=pin` 必须出现」这条以当前夹具不可能满足**（取值域里没有 `pin`），已按 §7.20 ① 的两步要求改写。

**判读（两段式）**：第一段只抄以上数值；第二段判据 = `bossGuidSeen=ffca0939…` + `bossPlacedCount=1` + 房内表现逐项 —— 本窗 `bossPlacedCount=0`/未进 BK 房 ⇒ **`BLOCKED(fixture:…)`，不记产品问题、不写 `INCOMPLETE` 了事**。

### 7.25 `pin-audit` 与 `pin-resolve` 的口径差异（第一窗失败的直接原因分析）

两者**看的不是同一个集合**，不能互相代替（代码：`tests/RealPlayBossRoomEntry.cs`）：

| | `pin-resolve`（`Resolve`，`:120-174`） | `pin-audit`（`AuditFloor`，`:232-266`） |
| --- | --- | --- |
| 扫什么 | **候选原型资产**（`rooms=<n>` 个 `PrototypeDungeonRoom`） | **本层已生成房间**（`Dungeon.data.rooms`，`bossRooms=` 只计 `sub=FLOOR_BOSS`） |
| 怎么判 | 统计每个原型 `placedObjects[].enemyBehaviourGuid == bossGuid` 的命中数（`bestPlacedHits`），取命中者，否则按 `roomHint` 名称兜底（`resolveBasis=placed-guid|name+subtype`） | 逐房比较 `area.prototypeRoom.GUID`（或 `runtimePrototypeData.GUID`）与**被钉原型**的 `GUID`，输出 `pinned=0|1`，并把 `FLOOR_BOSS` 房作为 `found` |
| 回答的问题 | 「BK 房对应哪个**原型**」 | 「**生成出来的** boss 房是不是被钉的那个原型」 |
| 权威性 | **不能**证明 pin 生效（它只读资产） | **pin 是否生效只认这一侧**：`pinned=1` |

⇒ 本窗 `resolve` 命中 `BulletKingRoom01/df123190…` 只说明「BK 原型存在且其 placed object 带 BK guid」；`audit` 的 `pinned=0`（且生成房 guid `14046d71…` = `GatlingGullRoom04`）说明 **pin 没有生效**。两者不矛盾，**判据以 `audit` 为准**。

**为什么 pin 没生效——两条候选（并列，不写单一，均需一次观测才能定案）**：

- **(a) arm 晚于选房**：夹具每帧 `BossFixtureArmPin()` 只在 `BossFixtureCurrentFloor() >= BossFixtureTargetFloor - 1` 时写（`tests/RealPlayBossPresentationFixture.cs:471-484`），而 `BossFixturePinnedRoom` 要等 `SelectBossRoom(...)` 成功解析后才有（`:459-465`）⇒ 对 `targetFloor=1`，「解析/arm 开始」与「本层生成开始」的先后取决于加载时序；若选房早于第一次 arm，pin 必然错过该层。
- **(b) 被清空**：pin 只有两处会被清 —— `Dungeonator/Dungeon.cs:499`（本层生成结束时）与 `GameManager.ClearPerLevelData()`（`GameManager.cs:2824-2827`，仅 quick-restart / 回主菜单路径，`:1219`/`:1296`）。若 (a) 成立，则 `armWrites=1` 的那一次写入发生在选房之后，下一次生成前又被 `Dungeon.cs:499` 清掉，形成「写了但永远不参与选房」。

**下一次观测只需要两行**（不烧大窗）：`pin arm-first` 的 `currentFloor` 与时间戳（已有日志），以及该层 `GenerateDungeonLayoutDeferred()` 开始的时间戳/房数快照 —— 两者先后一摆，即可判定 (a) 是否成立。

**§7.25 补：`pinAuditMatched=true` 的充要条件（代码级，`tests/RealPlayBossPresentationFixture.cs:519-527`）**

设 `audited = AuditFloor(pinned)` 返回的房（`tests/RealPlayBossRoomEntry.cs:261-263`：遍历本层已生成房，只取 `sub == FLOOR_BOSS`，命中 `pinned.GUID` 者优先，否则取第一个 `FLOOR_BOSS` 房），则 `pinAuditMatched = true` **当且仅当同时满足**：

1. `BossFixtureName(audited)` 非空（即 `audited.area.prototypeRoom.name` 非空）；
2. `BossFixturePinnedRoom != null`（pin 解析成功）；
3. `BossFixturePlacedBossCount(audited) > 0`（该房内有 boss 放置对象）；
4. `name` 与 `BossFixturePinnedRoom.name` **Ordinal**（大小写敏感）相等；
5. `fp.guid` 与 `BossFixturePinnedRoom.GUID` **OrdinalIgnoreCase** 相等。

任一条不满足 ⇒ `false`。注意 **`matched` 与「pin 是否被使用」是两件事**：`pinUsed=true` 只在 `FinishPin` 末尾设（`:548`），而 `matched` 判的是「生成出来的 boss 房原型是否就是被钉原型」。**第二窗通过判据只用 `pinned=1` 与 `matched=1`，不得再用 `pinResolveHow` 命中去代表成功。**

### 7.26 H4 判定（静态调用序，离线）：**不成立** —— 真正原因是 arm 晚于选房，不是「写了被清掉」

**H4（Lead 假设）**：pin 在游戏清空 `PriorFloorSelectedBossRoom` 之前写入，随后被清 ⇒ 生成时为空 ⇒ 自然抽签 ⇒ Gull04。

**静态调用序（全部可复算的行号）**：

1. 选房发生在**生成协程内部**：`Dungeonator/LoopDungeonGenerator.cs:129` 构造 `LoopFlowBuilder`；`Dungeonator/LoopFlowBuilder.cs:1035` 调 `GameManager.Instance.BossManager.SelectBossRoom()`；生成窗口由 `Dungeonator/Dungeon.cs:357` `IsGenerating = true` 起算。
2. 清空发生在**生成协程末尾**：`Dungeonator/Dungeon.cs:499` `BossManager.PriorFloorSelectedBossRoom = null;`（在 `IsGenerating = false` 之后）；另一处是 `GameManager.cs:2827`（`ClearPerLevelData()` 内），调用点在 `GameManager.cs:1219/1296/1330/1384/1424/1476/1802/1967`，均为重启 / 回主菜单 / 会话重建路径，**不含正常下楼**。
3. 夹具写入发生在**本层就绪之后**：`tests/RealPlayBossPresentationFixture.cs:2012-2017` 先 `BossFixtureWait("native floor 1", BossFixtureFloorReady(1), 180f)`，`:2019` 才 `BossFixtureResolvePin()`（唯一设置 `BossFixturePinnedRoom` 的地方，`:465`）；`BossFixtureArmPin()` 要求 `BossFixturePinnedRoom != null`（`:473`）才写。

⇒ 对 `targetFloor=1`：floor 1 的整段生成（含第 1 步选房）在「native floor 1 ready」之前就已结束，而 pin 最早只能在 `:2019` 之后写入 ⇒ **写入时刻必晚于选房时刻**，与「是否被清」无关。H4 的前提（写在清空之前、选房之前）不成立。

**与收据一致**：`armWrites=1`（target=1 时下楼循环 `while (BossFixtureFloorCounter() < 1)` 直接跳过，之后只剩一个 wait 循环调用过一次 arm）、`pinAuditMatched=false` + 生成房 `GatlingGullRoom04`（`guid 14046d71…`）≠ BK 原型（`df123190…`）。

**推论（重要）**：本夹具**无法**钉 floor 1 —— 因为 floor 1 的生成早于任何本层内的 resolve。要钉目标层 N，写入必须早于第 N 层生成：`N ≥ 2` 时现有 floor 门（`:475` `current >= TargetFloor - 1`）即可满足；`N = 1` 只能靠**在生成之前**写（见下）。

**修法（下一批 tests-only，二选一；不需要窗口）**：

- **(i) 前缀钩子（推荐）**：在 `BossManager.SelectBossRoom()` 前加 Harmony prefix，进入时立刻写 pin（或直接返回被钉原型）。这样写入与选房同一次调用内，floor 1 也能钉。
- **(ii) 生成开始事件**：监听 `Dungeon.IsGenerating` 由 false→true 的首帧写 pin（`Dungeon.cs:357` 之后、`:1035` 之前必然成立）。

两种都要求离线门断言：**「arm 时刻 < 选房时刻」**（可用同一批加入的两行时间戳做静态 + 运行双重验证）。

### 7.27 前置批（GO-77b 第二窗前置）：SelectBossRoom 入口钩子 + `seedBaseline` 声明

**(a) 选房入口钩子（结构保证 arm < select）**：`tests/RealPlayBossRoomEntry.cs` 新增顶级类 `BossRoomPinSelectHook`，用 Harmony 在 `BossManager.SelectBossRoom()` 上加 prefix，**进入选房的同一次调用内**写 `PriorFloorSelectedBossRoom`（`writes>0` 才算数）；`tests/RealPlayBossPresentationFixture.cs` 在 resolve 成功后 `Arm(pinned)`，`FinishPin` 开头先 `Disarm` 前的 `Receipt()` 检查：`writes=0` ⇒ `INVALID(fixture:pin-never-select)`。这样「arm 早于 select」不再依赖 Update 帧序（§7.26 已证原方案对 floor 1 必晚）。

**(b) `seedBaseline` 声明（R18：取值域 `unset|unknown|diverged|matches`，禁止 `pin`）**：`route.json` 与 `fixture.route` **同时**声明 `seedBaseline`（两处必须逐字相等，否则 `INVALID(route-plan-invalid:routePlan)`）；`tests/ProbeBossRoutePlan.ps1` 读取声明值并**校验取值域**（越界 ⇒ `INVALID(fixture:seed-baseline-vocabulary) value=<v> allowed=…`），仅在算不出来（`unknown`）时采用声明值，并在计划对象与合规回执新增 `seedBaselineSource`（`route.json` / `computed`）。

**(c) 离线门**：新增 `tests/test_bulletking_pin_select_hook.ps1`（**12 checks**）：8 条结构断言（钩子类、`AccessTools.Method(typeof(BossManager), "SelectBossRoom")`、prefix 写 pin、`armedBeforeSelect=` 收据、`Arm(pinned)`、`INVALID(fixture:pin-never-select)`、`Disarm()`、`pin hook` 日志）+ 2 条计划层（声明 `unknown` 被采用且 `source=route.json` / 声明 `pin` ⇒ 红）+ **2 条变异负控**（删钩子写入行 ⇒ 结构断言红；删 `Arm(pinned)` ⇒ 结构断言红）。

**(d) 门读数**：route-plan 25 / pin-hook 12 / argv 15 / compliance 128 / presentation 71+66+8+35 / probe 结构 30 / binding 82(skipped=9, real=73) / mutations 34(skipped=0) —— 全绿；产品 `-BuildOnly` `errors=0 / warnings=72`。

#### 7.27.1 minos 复审后的修正（2026-10-25，方案 A）

- **`armedBeforeSelect` 已删除**（vacuous：它测的是「prefix 跑过」而不是「arm 早于第一次 select」）。改为 `selects`（分母）/ `writes`（真写次数）/ `firstSelectArmed`（**第一次** select 时 Room 是否已登记），收据形如 `selects=<n> writes=<n> firstSelectArmed=<0|1> selectFloor=<n> targetFloor=<n> t=<F2> pinned=<name/guid>`。`firstSelectArmed` 在 `Room == null` 早退**之前**取。
- **守卫改为证明名字宣称的事实**：`if (BossRoomPinSelectHook.Selects <= 0 || !BossRoomPinSelectHook.FirstSelectArmed) ⇒ INVALID(fixture:pin-never-select)`。原守卫（`Writes <= 0`）的盲区是「第一次 select 没钉上、后来某次钉上了」，正是本批要修的竞态；现在该盲区被真值表负控钉住：`selects=2 firstArmed=false ⇒ 红`、`selects=1 firstArmed=true ⇒ 绿`。
- **计数器跨 run**：新增 `Reset()`；`Arm()` 在 `Room == null → 非 null` 转变时清零（`Writes/Selects/FirstSelectArmed/LastSelectFloor/LastArmTime`），避免同进程多次运行累加。
- **`LastFloor` 语义更名**：改为 `LastSelectFloor`（select 入口那一刻的楼层），与 `targetFloor`（夹具写入）并列输出，**不得**把 `selectFloor` 当作「这就是目标层」的证据。
- **EOL 声明（R14）**：本票两个夹具 JSON（`fixture.json` / `route.json`）保持 **CRLF**，与基线一致；对 base `4ee913f6` 的 `git diff --numstat` 为 `2+/1−`（每个文件），语义增量仅 `"multiActor": false` 加逗号 + 新增 `"seedBaseline": "unknown"` 一行。后续 EOL 基线 = CRLF。
- **③ 逐字相等校验的证据**：真正的比对行是 `tests/ProbeBossRoutePlan.ps1:287`：`if (-not (Test-BossJsonEqual $route $plan)) { throw 'INVALID(route-plan-invalid:routePlan)' }`（**注意**：`:261` 是 `if ($legacy -and $RoutePlanPath) { throw ... }` 的**另一个分支**，引用时别拿错）。门不硬编码行号，而是断言「该行同时含比对与 throw」并把实测行号打进 detail；负控「只改 `route.json` 一侧 ⇒ 必红」实测通过（`INVALID(route-plan-invalid:routePlan)`）。
- **门**：`tests/test_bulletking_pin_select_hook.ps1` **12 → 25 checks**（结构 13 / 计划层 2 / 两侧不等负控 2 / 守卫真值表 5 / 变异负控 2 / 汇总 1）。

#### 7.27.2 minos 第二次复审后的修正（2026-10-25）

- **恒真式变异负控已换真**：原那条拿字符串字面量去匹配正则，与仓库文件无关 ⇒ 任何情况下都通过（R20 第 4 例）。现改为对 `$fixtureText` 做 `-replace` 得到 `$mutantGuard`，断言「新守卫消失 + 旧守卫出现」，并把**变异文本**喂回同一个 `Test-PinGuardFromText`，证明「盲区会回来（selects=2/writes=1 ⇒ 不红）」。真值表条件从源码文本抽取，不再手写第二份语义。
- **计数如实**：pin-hook 门 **25 → 27 checks**（结构 14 / 守卫真值表 5（含 1 条「新守卫在源码里在位」）/ **变异负控 3**（删钩子写入、删 Arm 调用、守卫回退）/ 计划层 2 / 两侧不等负控 1 / 相等校验在位 1 / 汇总 1 = 27；逐个 `Check` 调用数出来的，不是估算）。
- **行号更正（R5）**：两侧相等比对落在 `tests/ProbeBossRoutePlan.ps1:287`；`:261` 是另一分支的 `INVALID(route-plan-invalid:routePlan)`，此前报文引用有误，已改。

#### 7.27.3 GO-77b2 窗口收窗记录 + 三条读数更正（离线定位，不烧第三窗）

**收窗形态**：`BLOCKED(fixture:pin-never-select)` + 「本窗未产生任何产品读数」（R11）。收据要点：6 条 `pin hook` 行全同 `selects=0 writes=0 firstSelectArmed=0 selectFloor=-1 targetFloor=1 t=-1.00`；`transport=none floorBefore=-1 floorAfter=-1 elevatorScanned=0`；`pinned=0 matched=0 pinAuditRan=false`；argv 14 键全中；`SeedBaseline=ABSENT`（R18 遵守）；`WINDOW-PREREG` 开窗前写入（R19 A 档）。

**更正 1：`floorBefore=-1` 不能读成「没进任何楼层」。** `BossFixtureFloorBefore` 初值就是 `-1`（`RealPlayBossPresentationFixture.cs:195`），只在 `BossFixtureDescend()` 里被赋值（`:775`）。本窗 `targetFloor=1` 而当前层已是 1，下行循环 `while (BossFixtureFloorCounter() < BossFixtureTargetFloor)`（`:2023`）**直接跳过** ⇒ `floorBefore` 保持 -1、`transport=none`、`elevatorScanned=0` 都是「**没走下行分支**」，不是「没进楼层」。

**更正 2：`selects=0` 的准确含义是「钩子装好之后没有任何一次 select」，不是「生成从未启动」。** 钩子是在 `Arm()` 里才 Harmony patch 的，而 `Arm()` 由 `BossFixtureResolvePin()` 调用（`:2019`），它发生在 `BossFixtureWait("native floor 1", BossFixtureFloorReady(1), 180f)`（`:2012-2017`）**之后**。floor 1 的生成发生在该等待**之前**（正是它等待的事件），也就是说：**floor 1 的唯一一次 SelectBossRoom 早在钩子安装之前就跑完了** ⇒ `selects` 永远停在 0。若 floor 1 根本没就绪，夹具会在 `:2021-2025` 以 `INVALID(fixture:floor1-not-ready)` 提前退出，收据不会是本形态。

**更正 3：`t=-1.00` / `selectFloor=-1` 是「prefix 一次都没写」的必然伴随值**，由更正 2 决定；`pinAuditRan=false` 是因为 `FinishPin` 的守卫（`:497`）在审计**之前**就返回了，所以本窗**没有进入 audit 阶段**，也就没有 `pinned` 判据可言。

**根因（夹具能力缺口，不是产品问题）**：钩子装得太晚。对 `targetFloor=1`，需要把「解析 + 安装钩子」提到 **floor 1 生成之前**（插件 Update 已经在跑，只是流程先等了 floor1-ready）。可离线验证：`BossFixtureTryTargetTileset()` 只用 `gm.GetNextTileset` / `GetTargetLevelIndexFromSavedTileset`（`:431-444`），**不依赖已生成的地牢**，因此可以在 `GameManager.Instance != null` 之后立即解析并 `Arm()`，再进入 floor1-ready 等待。

**下一批修法（tests-only，两处）**：
1. 在 `BossFixtureFlow()` 开头（forbidden-transport 检查之后、floor1-ready 等待之前）插入「等 `GameManager.Instance != null` → `BossFixtureResolvePin()` → `BossRoomPinSelectHook.TargetFloor = BossFixtureTargetFloor`」；floor1-ready 之后再 resolve 一次作为幂等兜底（`Arm()` 已支持重复调用）。
2. **失败码细分**（把本窗的诊断歧义消掉）：
   - `selects == 0` 且 floor1-ready 已通过 ⇒ `INVALID(fixture:pin-hook-installed-after-generation)`（生成早于安装，属夹具能力缺口）；
   - `selects > 0` 且 `!firstSelectArmed` ⇒ 维持 `INVALID(fixture:pin-never-select)`（生成跑了但第一次 select 时没 arm，才是真竞态）。

**新判据（写死，供后续窗口复用）**：`selects=0` ⇒ **钩子安装之后没有任何 select**；要断言「生成从未启动」必须另有 `INVALID(fixture:floor1-not-ready)` 或等价失败码作证，**不得只凭 selects=0 推断**（本窗即是反例：floor 1 已生成，只是发生在安装之前）。

#### 7.27.4 第三窗前修正（tests-only）：钩子提前装 + 失败码细分 + minos 两条记录项

- **钩子提前装**：`BossFixtureFlow()` 在 forbidden-transport 检查之后、floor1-ready 等待之前插入「等 `GameManager.Instance != null` → `BossFixtureTryTargetTileset` → `BossFixtureResolvePin()`」的早装段（`pin early-arm`）。早装**失败不致命**：保存/还原 `BossFixtureProblem` 与 `BossFixtureStage` 后记 `pin early-arm deferred`，floor1-ready 之后再 resolve 一次（`Arm()` 幂等，`Room==null→非 null` 时 `Reset()` 计数）。依据：解析只用 `GetNextTileset` / `GetTargetLevelIndexFromSavedTileset`，不依赖已生成地牢（§7.27.3）。
- **失败码细分**：`selects==0` ⇒ `INVALID(fixture:pin-hook-installed-after-generation)`（生成早于安装，夹具能力缺口）；`selects>0 && !firstSelectArmed` ⇒ `INVALID(fixture:pin-never-select)`（真的竞态）。两者不再混用。
- **记录项 1（guard 正则去重 + 静态绑定）**：两条守卫正则提为文件级 `$script:PinGuardSelects` / `$script:PinGuardArmed` / `$script:PinGuardWrites`，`Test-PinGuardFromText` 与断言共用；新增静态断言「函数体引用同一组常量」（用 `$PSCommandPath` 读回本文件再匹配，防止常量与函数各改一处）。
- **记录项 2（分组计数自动化）**：每组检查加前缀映射，脚本打印 `GROUPS struct=… truth=… mutants=… plan=… mismatch=… equal=… total=…`，并断言 ①每条检查都被映射（未映射 ⇒ 红）②六组之和等于「加入 GROUPS 自检之前」的快照 ③自检恰好新增两条。实测 `GROUPS struct=19 truth=6 mutants=4 plan=2 mismatch=1 equal=1 total=33`。
- **门**：`tests/test_bulletking_pin_select_hook.ps1` **27 → 36 checks**。
- **本批门读数**：pin-hook 36 / route-plan 25 / argv 15 / compliance 128 / presentation 71+66+8+35 / binding 82(skipped=9) / mutations 34(skipped=0)。

#### 7.27.5 GO-77b3 收窗记录：守卫作用域错误（客机不选房），不是 pin 时序问题

**A 侧（主机）阳性读数（原样，证明 §7.27.4 的早装修法有效）**：`pin hook selects=4 writes=4 firstSelectArmed=1 selectFloor=1 targetFloor=1 t=26.74` ⇒ floor 1 的 `SelectBossRoom()` **确实发生在钩子装好之后**，早装段生效。

**B 侧（客机）读数**：`selects=0 writes=0 firstSelectArmed=0 selectFloor=-1 t=-1.00` ⇒ 触发 `INVALID(fixture:pin-hook-installed-after-generation)`，窗口在 B 侧终止、A 侧虽有阳性读数却未落收据。

**判读（高置信）**：**选房是主机权威 —— 客机的 `BossManager.SelectBossRoom()` 根本不会被调用**。所以「`selects>=1` 两侧都必须满足」是**夹具缺陷（守卫作用域错）**，不是产品问题、也不是 pin 时序问题。

**`armWrites=1529` 的成因（已查明，不是 `Reset()` 失效）**：存在两条 arm 路径。①**钩子路径**：`BossRoomPinSelectHook`（计数器 `Selects/Writes`，由 `Reset()` 清零）——本窗 B 侧为 0；②**遗留的每帧路径**：`BossFixtureArmPin()`（`RealPlayBossPresentationFixture.cs:483-505`）在等待循环里**逐帧**调用 `RealPlayBossRoomEntry.Arm(...)`，累加的是**夹具字段** `BossFixturePinArmWrites`（`Reset()` 不管它）。客机侧 `BossFixturePinnedRoom` 解析成功（原型表不依赖权威）⇒ 每帧都 arm ⇒ 1529 次。**它本身就是「客机侧不该跑这套逻辑」的第二份证据**。

**修法（已落地，tests-only）**：
- 新增 `BossFixtureIsHostAuthority()` = `BossFixtureSlot == 0`（slot 读产品 `mySlot`）；`BossFixturePinAuthority()` 返回 `host` / `client(n/a)`。
- **host-only**：早装段（`if (BossFixturePinBossRoom && BossFixtureIsHostAuthority())`）、遗留每帧 arm（`if (!BossFixtureIsHostAuthority()) return;`）、resolve（客机直接 `return true` 且不登记 PinnedRoom ⇒ arm 路径整体空转）、`FinishPin` 的钩子守卫（客机在守卫之前短路）。
- **客机记 n/a，不记失败**：`pin hook n/a(client-not-boss-authority) role=<r> slot=<n> <receipt>`；收据新增 `role= / slot= / pinAuthority=` 三个字段，避免下次把「客机不选房」误读成「钩子装晚」。
- **规则化**：`selects=0` 只有在 **host 侧**才是失败信号；客机侧 `selects=0` 是**结构性事实**（不选房）。凡涉及「谁执行」的守卫，必须先判角色再判读数。

**门**：`tests/test_bulletking_pin_select_hook.ps1` **36 → 42 checks**（+6：host 判定、遗留 arm host-only、resolve 客机 n/a、FinishPin 客机 n/a、收据 pinAuthority、早装 host 门）。

#### 7.27.6 minos 复审后的 slot fail-loud 修正（2026-10-25）

- **阻断项**：`BossFixtureSlot` 的反射失败路径原本 fail-open 成 host（`catch { return 0; }` + `Slot == 0` 即 host 判定）⇒ 「读不到 mySlot」会被当成「我是主机」⇒ 客机走 host 分支 ⇒ 报 `INVALID(fixture:pin-hook-installed-after-generation)`，把反射失效污染成「钩子装晚」（与 #92 的 `@GetProperty("Instance")` 静默取不到` 同类）。
- **修法（fail-loud）**：`private int BossFixtureSlot = -1;`；`BossFixtureReadSlot()` 失败返回 **-1**；新增 `BossFixtureSlotKnown()`（`>= 0`）；`BossFixtureIsHostAuthority()` 仍为 `Slot == 0`（**未知 ⇒ 不是 host**）；`FinishPin` 第一条守卫改为 `if (!BossFixtureSlotKnown()) ⇒ INVALID(fixture:slot-unknown)`，先于任何 host 判定。
- **记录项**：两个 JSON 收据对象都补 `pinAuthority` 与 `slot`（此前只有日志行有），机器判读与日志口径一致。
- **门**：`tests/test_bulletking_pin_select_hook.ps1` **42 → 52 checks**：新增 slot 哨兵/失败返回 -1/`SlotKnown`/`slot-unknown` 守卫/两份收据字段/slot 政策真值表（-1 ⇒ 非 host、0 ⇒ host、1 ⇒ client）/变异负控（把 `return -1` 换成 `return 0` ⇒ 判定「fail-open 可检出」）。实测 `GROUPS struct=… total=49`（不含两条 GROUPS 自检）+ 自检。

#### 7.28 GO-77b4 窗口记录（A 侧全绿 + 一处读数矛盾分析 + B 侧 stub 来源）

**A 侧（主机，全部原样）**：`role=A slot=0 pinAuthority=host`；`pin hook selects=4 writes=4 firstSelectArmed=1 selectFloor=1 targetFloor=1`；`pinAuditPlaced=1` / `pinAuditMatched=true` ⇒ **`pinned=1` + `matched=1`**；`pinAuditHow` 原文 `… sub=FLOOR_BOSS at=125,130 pinned=1`；`windowFull=1 observedSeconds=120 exitReason=deadline enteredRoom=1`；`INVALID(fixture` **0 命中**。
呈现：`N2=observed(root=throne_spin#66 rootClips=8 … toadie=toadie_die_right#107 scepter=scepter_drop#30@VFX fightSamples=159)`、`N3=observed(hatEvents=1 scepterDrops=1 crazedSamples=3 crazedClip=toadie_crazed#48)`、`N5=observed(wall=collider4=0 collider5=0 walls=1 wallSamples=470)`、`N1=unobserved(phase-absent:intro-not-started)`、`N4=unobserved(phase-absent:no-death)`（**相位未到，属正确记录，不是缺陷**）。

**B 侧（客机）**：`bossGuidSeen=ffca09398635467da3b1f4a54bcfda80`、`bossPlacedCount=1`、`bossGuidMatches=1`、四行闸全 True、`done.txt=[PASS real play]`；N1..N5 全 `unobserved(native-presentation-not-implemented)`。

**B 侧 `INCOMPLETE(native-presentation-not-implemented)` 来源（已离线定位：夹具桩，不是产品）**：`tests/fixtures/boss-presentation-bulletking-room/run.ps1:145` 的 wrapper 状态机 `elseif ($transport) { 'INCOMPLETE(native-presentation-not-implemented)' }`；同一记号在 `tests/BulletKingObservationVerdicts.cs:4` 的注释里被定义为「观察器是桩时」的产出。⇒ **这条永远不能当产品缺陷记**。

**读数矛盾：`present=0 required=2` vs 等待行 `present=2/2`（先解释，后定性）**
1. **是同一个字段的两个时点**：等待行是 `tests/RealPlayBossRoomEntry.cs` 的集结等待循环每 5 s 打一次 `GateSummary(Gate(bossRoom))`；`gather` 行是 `BossRoomGatherResult.present/required`，在 gather 进入时写一次（warp 之前），此后只在 phase2 循环里每帧刷新。
2. **产品侧写点只有两处**：`src/EtgMultiplayerBossAssembly.cs:240`（`EvaluateBossAssembly` 内 `gate.present = (byte)present; gate.required = (byte)required;`）与 `:333`（客机收包 `gate.present = packet[6];`）。
3. `EvaluateBossAssembly` **只在 `gate.phase == 0` 分支被调用**（`:540`），而 `gate.phase` 只会被置 1/2（`:542`、`:474`、`:589`），**不会被置回 0**；清表 `bossAssemblies.Clear()`（`:592`）只由 `EtgMultiplayerMod.cs:4659` 的整层清理调用 ⇒ 同一 gate 上「phase=2 之后 present 又变 0」**不可能**。
4. 因此 `present=0 required=2` 只可能来自：(a) `gather` 读到的是**另一个 gate 实例**（`GetBossAssembly` 以 `NetworkRoomKey(basePosition)` 为键，键变即新建，新 gate phase=0 且立即重算 present）；或 (b) `gather` 行是**进圈前**的快照（`result.present` 在 warp 之前赋值），而等待行的 2/2 是之后才达成的。
5. **决定证据**（都在本窗日志里，需原文）：`gather result=<failure>` 的**具体取时**（`phase2-timeout` / `boarding-timeout` / `landing-timeout` / `intro-timeout` 四者不同结论）、`wait room-entry phase2 role=A …` 的逐行序列、产品日志同一时刻的 boarding 行。
6. **判读纪律（升为规则候选）**：同一字段的**不同时点采样**既不能互相当作矛盾，也不能互相替代；收据必须带采样时点/帧号。

**H5 两条**：①`gather` 行改名 `gather-at-close` 并打印 `t=`/`frame=`（码草案已暂存，见 7.29 备注）②票面记「**等待行 = 战前（房门口集结时采），gather 行 = 收窗时采**」。

#### 7.28.1 定档：`stage-timeout:gather` = 集结判据与产品 boarding 冲突（A 侧），不是 gate 重建

**窗口原文（A 侧 realplay.log，四行，原样）**

| 时刻 | 行 |
| --- | --- |
| 34.53 | `room-entry gather role=A phase=0;present=0;required=2;token=0;meeting=(118.5,139.5);currentRoom=148,16` |
| 34.56 | `wait room-entry meeting role=A 0.0s phase=1;present=2;required=2;token=1;meeting=(118.5,139.5)` |
| 209.75 | `wait … 175.2s phase=2;present=2;required=2;token=1;meeting=(118.5,139.5)` |
| 214.56 | `gather result=INVALID(boss-assembly:meeting-timeout:role=A;meeting=(118.5,139.5)) present=0 required=2 phase2=0 boarded=0 boardings=1` |

**判读（三条，全部由这四行 + 代码定死）**
1. **`gather result` 里的 `present=0 required=2 phase2=0` 是「进入 gather 时的快照」，不是收窗读数。** `BossRoomGatherResult.present/required` 只在 gather 进入时赋值一次（`tests/RealPlayBossRoomEntry.cs` 中 `result.present = GateInt(gate, "present")`，在 `WarpToPoint` **之前**），之后**只有** `while (!result.indirect)` 的 phase2 循环会刷新。本窗集合等待先超时 `yield break`，phase2 循环**一次都没跑** ⇒ 结果行保留 34.53 的 0/2、`phase2=0`。**所以这不是「同一量两个数」，而是「两个时点 + 控制流提前退出」。**
2. **不是 gate 实例重建（否定假设 (a)）。** 34.53 与 34.56 只差 0.03 s（约 2 帧），同一 gate 从 `phase=0 present=0 token=0` 推进到 `phase=1 present=2 token=1`——**同实例推进**的两个相邻采样，不需要换实例解释；`meeting=(118.5,139.5)` 两次一致，key 未变。
3. **真正的超时原因：集结判据与产品 boarding 冲突。** `ApplyBossBoarding`（`src/EtgMultiplayerBossAssembly.cs`）在 `gate.localToken != gate.token` 时把**本地玩家 `WarpToPoint(gate.landing[slot])`**（落点在 boss 房**内**，由 `PrepareBossLanding` 从房内空格挑出、离 `gate.inside` 最近），并加输入锁。而夹具的集合等待判据是 `Vector2.Distance(player.CenterPosition, meeting) <= MeetingRadius(2.5)` —— **产品把玩家传去房内落点之后，玩家永远回不到 `meeting` 圈内** ⇒ `meetingSatisfied` 恒 false ⇒ 175 s 后 `meeting-timeout`。B 侧没被 boarding（`boardings=1` 只发生在 A）⇒ 客机玩家一直站在 `meeting` 上，故 `meeting satisfied role=B seconds=0.0`。**两侧 `landing=(0.0,0.0)`、`radius=2.5`、`indirect=False`、`meeting=(118.5,139.5)` 完全相同 ⇒ 不是参数差异，是「谁被 boarding」的时序差异。**

**票面用语（定档结论）**：`stage-timeout:gather` 已定档 = **集结判据与产品 boarding 冲突（A 侧），B 侧正常**；A 侧四行闸 `room=True, gather=False` **是该超时的直接结果，不是独立缺陷**；**不使用 BLOCKED**。并记：产品侧握手在本窗**是成功的**（`phase=2 present=2/2 token=1` 持续到 209.75），失败在夹具判据。

**下一批修法（两条）**
1. 集合等待改成**产品权威信号优先**：`gate.phase >= 1 && gate.present == gate.required`（或本地 `localBossBoardingKey == gate.key` 已置）即视为「已集结」，**同时**保留「本地玩家在圈内」作为备选通过条件，两者取先到者——避免「玩家被产品传走后判据永远不成立」。
2. 实例透明化：`gather-at-close` 与每 5 s 的 `wait` 行都打印 `gateKey=<key> token=<n> phase=<n> present/required=<n>/<n> player=<x,y>` ⇒ 下次实例/时点分歧一行分辨，不再靠推理。

**结果字段语义修正（随修法 1）**：`BossRoomGatherResult` 增加 `presentAtClose/requiredAtClose`（收窗时再读一次），并注明 `present/required` 为**进入时快照**。

#### 7.28.2 两条修法已落地 + #325 后新基线（rebase 到 src cb85addb）

- **修法 1（产品权威信号优先）**：集合等待改为「先到者通过」——`productGathered = !result.indirect && GateInt(gate,"phase") >= 1 && GateInt(gate,"present") > 0 && present == required` **或** `inCircle = Distance(player, meeting) <= MeetingRadius`，两者任一成立即 `meetingSatisfied`；日志写明 `by=product-gate|player-in-circle`。
- **修法 2（时点/实例透明 + 语义修正）**：`BossRoomGatherResult` 新增 `gateKey/phaseAtClose/presentAtClose/requiredAtClose/tokenAtClose/playerX/playerY`，由 `SnapshotGate()` 在「超时退出、phase2 达成、收窗」三处读取；`wait` 行与 `gather-at-close` 行统一打印 `gateKey= token= phase= present/required= player=x,y`；`present/required` 保留**进入时快照**语义并在字段注释里写明。
- **记账口径（Lead 确认）**：本窗 `stage-timeout:gather` 记为「**夹具判据自相矛盾**」——**不是产品 handshake 失败**（产品侧 `phase=2 present=2/2` 持续到 209.75 是成功的）。
- **新基线（#325 合入后）**：`HEAD:src = cb85addb`（原 `3312b24a` 作废）；产品 `@-BuildOnly` `errors=0 / warnings=72`（**重测后仍为 72**）、`EtgMultiplayerMod.dll = 4,491,776 B`；门读数：pin-hook **57** / compliance 128 / argv 15 / route-plan 25 / presentation 35 / binding 82(skipped=9, real=73) / mutations 34(skipped=0)。
- **离线可编译性说明**：`tests/RealPlayBossRoomEntry.cs` 引用游戏类型与 HarmonyLib，**离线无法单独编译**（只有 CS0246 缺类型，无语法错误）；其语法正确性由门的结构断言 + 花括号配平 + 窗口编译共同保证，本条不假称「离线编译通过」。

#### 7.29.1 三条补充（Lead 批准时追加，均已并入正文档口）

- **① 参数包 schema 校验**：加载时逐键校验，**未知键 ⇒ 红**（否则参数包会变成第二个自由文本区）；**每个键必须有不填时的默认值，且默认值只能写在骨架里**，参数包不得自带默认（门断言：骨架内存在 `ParamDefaults` 表；参数包文件内出现 `default` 键 ⇒ 红）。
- **② 冻结记号单一来源**：`gauge-pending:n1-client-fields-retargeted` **每棵树侧只允许一处常量定义** —— tests 侧 `ClientGaugeTokens.N1FieldsRetargeted`（骨架），src 侧 `EtgMultiplayerBosses.cs:1228` 的 `public const string N1FieldsRetargeted`（#317 产品半，实测存在）。**门断言**：tests 侧命中 == 1、src 侧命中 <= 1、且**每处出现都必须在 `const string N1FieldsRetargeted` 定义行上**（第三处或非 const 用法 ⇒ 红）。理由：哪天 #317 改名，观察器会静默变成「能力永远缺失」而无人发现。
- **③ D2 的「允许整行 unobserved」白名单**：`unobserved(phase-absent:*)` **允许**（相位没到，是正确记录）；`unobserved(gauge-pending:*)` **只允许出现在 mirror 列**，且票面必须逐条列出「等 #317 的哪一项能力」；**两者都不许出现在 `must` 格上当作「完成」**（门断言：`must` 格的 `observed` 判定不得接受任何 `unobserved(*)`；`gauge-pending` 出现在非 mirror 列 ⇒ 红）。

#### 7.28.3 台账更正与能力边界（minos 复审要求，2026-10-25）

- **§7.29.1 三条的性质**：参数包 schema 校验 / 冻结记号单源（`ClientGaugeTokens.N1FieldsRetargeted`）/ D2 白名单，**目前只是 PREREG 的规范要求，实现与门断言都还不存在**（全仓 `ClientGaugeTokens`、`ParamDefaults` 各 1 处，且都在本文档里）。台账口径照 minos 给的原话：
  > §7.29.1 三条（参数包 schema / 冻结记号单源 / D2 白名单）＝ PREREG 定规，门断言待骨架+#317 批实现；本轮未实现，不计入已完成项。
  实现时 ② 必须配**变异负控**：把 #317 侧引用改成第二份字面量 ⇒ 门必须红（R21 同族：一个记号只能有一处定义，否则改名后观察器会静默变成「能力永远缺失」）。
- **能力边界原文保留**（不得在收单时改写）：
  > `RealPlayBossRoomEntry.cs` 引用游戏类型与 HarmonyLib，离线只能确认「无语法错误（仅 CS0246 缺类型）」，不能宣称离线编译通过；结构正确性由门 57 条断言 + 花括号配平（92/92）保证，真正编译在窗口。
- **DLL 字节数不可跨树比较**：`4,491,776 B`（新树 `cb85addb`） vs 旧 `4,489,216 B`（`3312b24a`）——`src` 换了树，字节数当然变；**任何窗口读数必须与 `HEAD_src = cb85addb` 绑定**，不得与旧树读数并列比较。
- **`src` 树前移的归属（不在本 lane）**：`3312b24a → cb85addb` 由 #325 的两笔带来 —— `2e15fac2`（C1 姿态计数/日志）、`7a52f984`（C2 同源修订包恢复姿态可用性，仅 `Session.cs ` +7/-0）。**本 lane（#77-a2）既未产生也未送签这两笔**；签章台账缺口应由 #325 归属方补送 minos（按增量核）。补送时 minos 会重点看 `revisionHadPos` 守卫真值表：`revisionHadPos=false` 时**不得**置 `hasPos`。

#### 7.29.2 命名裁定（Lead 裁，R18「一个字段只承载一种语义」的应用）

- **`bossId`** = **网络 Boss id**（产品 `BossFrame.id`，与 `bossIntroSprites` 同键）。用于「哪一只 boss 的帧流/子件」。
- **`playerSlot`** = **玩家槽位**（`0` = host，`1..3` = client）。用于「谁的输入/位置/可见性」。
- **冻结接口改为两者并列**：`TrySlotFields(int playerSlot, int bossId, out …)`；任何只有一个参数的旧签名作废。
- **§7.29 与所有参数包里出现裸 `slot` 一律改成二者之一**（本文档 §7.29 已改；参数包 schema 里 `slot` 键 ⇒ 门直接红）。理由：笼统写 `slot`，半年后没人分得清是「第几只 boss」还是「第几个玩家」。

#### 7.29.3 R23（断言活性体检）对本 lane 的实现门要求（epoch 137 = `aac92ad7`）

- **每条门做一次「期望值反向负控」**：把期望值改成不可能出现的值（例：`expected=99999`，或把 `observed` 断言临时改成 `unobserved`），**确认门真的变红**，再改回并记录两次读数。目的：暴露死变异 / 死 wiring / 死分母。
- **附则三条**：①**删改行必须逐条交代**（哪个断言被谁改、为什么、改回后读数）②**post-hoc 签章必须标 `post-hoc`** ③**两个方向都要变异**：只测「多打」不测「少打」等于只测一半 ⇒ 每条三态判据都要有「本该 observed ⇒ 改成 unobserved 必须红」与「本该 unobserved ⇒ 改成 observed 必须红」两侧。
- 与 §7.29.1 ② 合并执行：**冻结记号 `gauge-pending:n1-client-fields-retargeted` 的第二份字面量 ⇒ 必红**（R21/R23 同族）。

#### 7.29.4 #317 边界文档里归本 lane 的三条缺口（G5/G6/G7）

- **G6：观察器不是 boss 作用域**（`tests/RealPlayBossPresentationBulletKing.cs:938-949`）。现状：capture 行只带 `file/role/tag/requestFrame/phase/lights/deathSpawns`，**没有 `bossId`** ⇒ 一窗多 boss 时无法分辨行属于哪一只。修法：所有 capture/镜像行加 `bossId`（网络 Boss id，§7.29.2），并按 `bossId` 分组汇总。
- **G7：三态语义没落到字段**。现状：三态只以字符串出现在日志/备注里，收据结构没有「哪一格是三态中的哪一个」的机器字段。修法：每格产出 `{cell, probe, state: observed|phase-absent|gauge-pending|missing, values, samples, reason}`，字符串只用于人读。
- **G5：观察器 `catch` 静默吞错**（`tests/RealPlayBossPresentationBulletKing.cs:950/:957/:963` 三处 `catch (Exception) { }`）。现状：文件存在性/长度/hash 三处异常被吞，失败退化成 `bytes=-1` 而**无原因**。修法：每处改成「计数 + 原因串」（如 `captureProbeErrors++` 且 `row["error"]=…`），收据里必须能回答「为什么这一格没采到」；门断言这三处不得再出现空 `catch` 体（正则 + 变异负控：改回 `catch { }` ⇒ 必红）。

#### 7.29 客机侧可复用观察器矩阵（一次实现、全 Boss 复用；本步只交 PREREG）

**0. 为什么必须参数化**：客机没有素材回放入口，只有镜像通道 + 本地场景；而且 23 张未启动票共用同一前置。**按票各写一份 = 23 份必然分叉的判据**，故先定骨架，再让每个 boss 只提供参数包。

**1. 矩阵骨架：行 = N1..N5，列 = 6 个观察面（固定，不随 boss 变）**

| 行＼列 | 身体动画 | 附属对象 | 粒子·拖尾·材质 | 灯光·屏幕 | 镜头·UI | 音效·音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| **N1 入场** | `clipSet(intro)` | `objectSet(introSubParts)` | `idSet(introVfx)` | `flagSet(screenFade/introLights)` | `rectSet(introCamera)` | `handleSet(introCue)` |
| **N2 战斗** | `clipSet(fight)` | `objectSet(children)` | `idSet(trail/material)` | `flagSet(lights)` | `rectSet(shake)` | `handleSet(sfx)` |
| **N3 侍从形态** | `clipSet(toadie)` | `objectSet(hat)` | `idSet(cryVfx)` | `flagSet(-)` | `rectSet(-)` | `handleSet(crySfx)` |
| **N4 死亡** | `clipSet(deathOrder)` | `objectSet(throneFall)` | `idSet(deathExplosion)` | `idSet(lightTriple)` | `rectSet(deathHold)` | `handleSet(deathSfx)` |
| **N5 开墙** | `clipSet(wallBreak)` | `objectSet(wallColliders)` | `idSet(debris)` | `flagSet(-)` | `rectSet(wallCamera)` | `handleSet(wallSfx)` |

- **探针类型是封闭集合**（7 种）：`clipSet / objectSet / eventCount / idSet / flagSet / rectSet / handleSet`。新增需求只能映射到已有探针，**不许**为单个 boss 增加新探针。
- **每格三属性**：`required = must|nice`、`phase = intro|fight|death|wall|any`、`source = mirror|scene|product`。
- **三态产出**（每格一条）：`observed(<probe>=<值> samples=n)` / `unobserved(phase-absent:<原因>)` / `MISSING(<field>)`；**`not-implemented` 永不出现**（离线门断言，含变异负控）。
- **行汇总**：某行存在 ≥1 个 `must` 格 `observed` ⇒ 该行 `observed`；否则 `unobserved`，原因取该行全部格原因去重后的并集（便于一眼看出「缺哪一面」）。

**2. 骨架与内容分离：Boss 只给参数包**

- 骨架（固定、全 boss 共用，**文件内不得出现任何 boss 名**）：矩阵遍历 + 探针实现 + 三态判定 + 收据行格式。
- 参数包（每 boss 一份 JSON，**只有名字/正则/阈值**）：如 BK 的 `rootClip=throne_spin`、`toadieName=toadie*`、`scepterClip=scepter_drop`、`crazedClip=toadie_crazed`、`deathLightTriple`、`wallColliders=[4,5]`、`bossGuid=ffca0939…`；另含 `required`/`phase` 覆盖。
- 参数包加载是**唯一**的 boss 差异点；骨架通过 `MatrixCell` 描述符消费它，不做 `if (boss == …)` 分支（gate 用正则 + 变异负控断言）。

**3. 与 #317 的边界（`BLOCKED(gauge:n1-client-fields-retargeted)` 是同一件事的另一半）**

| 半 | 归属 | 内容 | 触碰路径 |
| --- | --- | --- | --- |
| **产品半（字段重定向 + 客机侧采集供给）** | **#317** | 产品把「客机侧能读到的 N1 字段 / 镜像行」重定向并稳定暴露（含 cap 声明） | `src/**` |
| **夹具半（矩阵骨架 + 参数包 + 三态判据 + 离线门）** | **#77-a2 lane（本票）** | 遍历矩阵、按探针采样、产出 N1..N5 三态、离线自证 | `tests/**` |

- **接口（冻结，双方按此对接）**：`ClientGaugeSource` 四个读方法 —— `TrySlotFields(int playerSlot, int bossId, out …)`（#317 供给；**命名见 §7.29.2**）、`TryMirrorRows(int bossId, out …)`（现有镜像行；**按 bossId 作用域**，§7.29.2 命名裁定）、`TrySceneObjects(out names)`（本地场景，夹具自有）、`Capabilities`（产品声明的能力串）。
- **能力缺失时不许静默**：`Capabilities` 里没有对应项 ⇒ `source=mirror` 的格一律记 `unobserved(gauge-pending:n1-client-fields-retargeted)`，**与 #317 的 BLOCKED 记号同一个 token**；`source=scene` 的格照常工作 ⇒ 观察器**不会整体退化成全 unobserved**（这正是「永不 not-implemented」的落地方式）。
- **能否并成一条 lane**：**不建议并**。本 lane 是 tests-only（签章口径 `-- src` = 0）；#317 要动 `src/**` 且需产品级验收 ⇒ 合并会破坏 tests-only 的签章边界。**但可以并窗**：一窗同时带两份件（收据同时记 `HEAD_src` 与本 lane 的 patch sha8 + #317 的 patch sha8）。

**4. 交付判据（不看「能编译」，只看三态读数）**

- **D1 三态成立**：任意参数包下，客机侧 N1..N5 每项 ∈ {`observed(...)`, `unobserved(<具体原因>)`, `MISSING(<field>)`}；出现 `not-implemented` / `native-presentation-not-implemented` / 空串 ⇒ 红。
- **D2 BK 实证**：BK 夹具一窗，B 侧 N1..N5 每项都有**具体**读数（≥1 项 observed，或每项都是 `phase-absent:<可解释原因>`），并把 5 行原文贴进 PREREG；若某行整行 `unobserved`，必须能指出是「客机没有该通道」而非「观察器没实现」。
- **D3 骨架不变性**：另加 1 个 boss 参数包（离线，仅参数不同），**矩阵骨架文件 sha256 不变**，只有参数文件变化 ⇒ 证明「改内容不改骨架」。
- **D4 静态禁令 + 变异负控**：骨架文件内不得出现 boss 名/票号分支；向骨架塞入 `if (boss == "BulletKing")` 后门必须被门检出。

**5. 落地顺序**：本步**只交本 PREREG**（docs-only）。码草案（客机侧判据纯逻辑模块 + 离线自证 + `gather-at-close` 改名）已暂存在本 worktree 的 `git stash@{0}`（message: `77-draft: 客机侧观察器码草案…`），**未提交、未合入**；待 Lead 批准后在下一批按 §7.29 的骨架/参数分离重写（草案里的 per-file 判据要拆成骨架 + BK 参数包）。

#### 7.29.5 实现批（tests-only）：骨架 + BK 参数包 + G5/G6/G7 + R23 双向自检

- **新增文件**：`tests/ClientPresentationObservationSkeleton.cs`（骨架：5×6=30 格、封闭 7 探针、`ClientGaugeTokens.N1FieldsRetargeted` **唯一字面量**、`ParamDefaults` 默认表、`TryLoadParamPack` 未知键/裸 slot/default 键一律拒、`StateOf` 五态、`RowVerdict` 行汇总、`Json` 六字段）、`tests/ClientPresentationObservationSkeletonTests.cs`（离线自证 33 条）、`tests/fixtures/boss-presentation-bulletking-room/client-observation-params.json`（BK 参数包：只有键值，无默认、无裸 slot）、`tests/test_bulletking_client_observation.ps1`（门 21 条）。
- **D3 骨架不变性（实测）**：BK 参数包与「第二个 boss」参数包各跑一次，骨架 `sha256 = d81ad8c60185be7c83605c9f7248a02ced43e1ff19efcc46fd316273ba363ef1` **两次相同**，只有参数值不同 ⇒ 「参数化接入不改骨架」成立。
- **R23 双向负控（原文两次读数）**：`--break=observed-to-unobserved` ⇒ `failures=1 `+ exit 1（`FAIL R23: expected observed => mutated to unobserved (must fail)`）；`--break=unobserved-to-observed` ⇒ `failures=1` + exit 1（`FAIL R23: expected unobserved => mutated to observed (must fail)`）。**门自身**也有反向负控：`-SelfCheck` 把期望 failures 改成 1（正常态是 0）⇒ 门必红（实测退出 1、失败项 `R23 self: gate expectation matches the observed harness failures`）。
- **G5（静默 catch）实测改前/改后**：改前 `:950`/`:957`/`:963` 三处 `catch (Exception) { }`；改后三处均为 `catch (Exception error) { bossPresentationCaptureProbeErrors++; bossPresentationCaptureProbeReason = "probe-…"; row["probeError"] = …; }`。文件里**仍有两处**空 catch，属**非探针**用途并已记录：`:1471`（`Destroy` 兜底）与 `:1501`（`actor.spriteAnimator` 取用）；门断言空 catch 数**恰为 2**，多一处即红（变异负控：往文本里塞回一个空 catch ⇒ 计数变 3 ⇒ 红）。
- **G6（bossId）**：新增 `BossPresentationBossId(out string reason)` —— 客机取 `bossPresentationClientBossIds[0]`（`client-mirror-id`），主机取 `bossPresentationKing.actorID`（`host-actor-id`），拿不到时 **-1** + 原因（`unresolved` / `host-actor-id-unreadable:<异常名>`），**绝不用 0 冒充**；capture / lights / death 三类行都带 `bossId` 与 `bossIdReason`。
- **G7（三态落到字段）**：每格产出 `{"cell","probe","state","values","samples","reason"}`；`state` ∈ `observed|phase-absent|gauge-pending|missing|not-required`；**gauge-pending 只可能来自 mirror 列且永不计入 must 格的 observed**（自证里有专门一条）。
- **门读数**：client-observation **21** / pin-hook 57 / compliance 128 / argv 15 / route-plan 25 / presentation 35 / binding 82(skipped=9, real=73) / mutations 34(skipped=0)；产品 `@-BuildOnly` `errors=0 / warnings=72`（`src cb85addb` 树）。
- **命名同步（#317 提示）**：接口行已改成 `TryMirrorRows(int bossId, out …)`，与 `TrySlotFields(int playerSlot, int bossId, out …)` 并列；`Capabilities` 不带 slot。

#### 7.29.6 读数分层：**门自证** 与 **窗读数**（minos 记录项 3 + Lead 要求分节）

本票所有读数分两层，**收单时不得混排**（两者层级不同，混排会把「门会红」当成「产品对」）。

**A. 门自证（gate self-evidence）** —— 只能证明「门在该红时红、在该绿时绿」，**不是产品读数**：
- `--break=observed-to-unobserved` / `--break=unobserved-to-observed`：**故意把期望改错** ⇒ `failures=1` + exit 1（R23 双向）。
- `-SelfCheck`：把期望 failures 由 0 改成 1 ⇒ 门必红（R23 门自身反向负控）。
- `skeletonSha256` 两次相同（两个参数包）：证明**骨架未被参数改动**；但「真能兼容第二个 boss」仍需**再跑一次真实参数包**才能验，本轮的第二个包是**合成包**，只能验「换值不改骨架」。
- 空 catch 计数变异、未知键/裸 slot/default 加载器负控等：**都是门自证**。

**B. 窗读数（window observations）** —— 只有窗口能产出：客机侧 N1..N5 三态、A 侧 pin/呈现读数、`windowFull`、`enteredRoom` 等。**本轮实现批没有窗读数**（未开窗），故本节空，不得用它当「观察器可用」的证明。

**已落地的记录项**（同一批）：①裸 `slot` 与 `default` 键改走**完整加载路径**负控（`TryLoadParamPack("{\"slot\":\"1\"}")` / `TryLoadParamPack("{\"defaultRootClip\":\"x\"}")` 必须被拒且原因以 `unknown-keys:…` 开头）——「谓词为真 ≠ 调用方用了它」；②空 catch 变异断言由 `-gt` 改成**精确值**（`[regex]::new(...).Replace(text, …, 1)` 只替换一处，断言 `-eq ($emptyCatches + 1)`）。

#### 7.30 观察器接线批 PREREG 草案（docs-only；窗内不碰 `tests/*.cs`，窗后开批）

> 排期理由（Lead）：合并窗正在跑，`tests/*.cs` 属探针编译源集，窗内改动有污染风险；且「骨架对不对」与「接线对不对」必须能分开归因 ⇒ 接线单独一批、单独签。

**① 接线点清单**（全部在 `tests/RealPlayBossPresentationBulletKing.cs`；**不新增文件**）

| # | 接线点 | 现状 | 接线后动作 |
| --- | --- | --- | --- |
| W1 | `BossIntroSampleHost()` `:704` | 采主机 boss 的 clip/子件/侍从 | 每帧把本帧读数投进「格采样器」，不直接打日志 |
| W2 | `BossIntroSampleClient()` `:802` | 采客机镜像帧（`bossPresentationClientFrames`） | 同上，来源标 `source=mirror` |
| W3 | 侍从行 `bossPresentationToadies.Add()` `:434` | 只记行，无 bossId | 行内补 `bossId`/`bossIdReason` 并按 `bossId` 分组 |
| W4 | 灯行 / 死亡行（`:472` / `:498`） | 已带 `bossId` | 采样器把这两类行映射到 `N4.lights` / `N4.particles` 格 |
| W5 | capture 行 `:930` | 已带 `bossId` + `probeError` | 映射到 `N1.camera` / `N1.particles` 的 `rectSet/idSet` |
| W6 | `BossIntroPublishBoundedCensus()` `:2011` | 只做有界统计 | **唯一出口**：把 30 格的最终三态行一次性打出（每格一行）并汇总到收据 |

- **分组规则**：所有三态行都带 `bossId`（客机取 mirror id、主机取 `actorID`；拿不到 `-1` + `bossIdReason`，**不用 0 冒充**）；同窗多 boss 时按 `bossId` 分组，汇总里每人一组。
- **禁止**：在 BK 专属文件里写「如果 boss 名是 X」这类分支；boss 差异只能来自参数包（§7.29.2）。

**② 每格三态行样例格式**（一行一格；字段顺序固定，缺一即 `MISSING(<field>)`）

    样例 1: client-cell bossId=<id> cell=N2.body probe=clipSet state=observed values=throne_spin#66 samples=159 reason=-
    样例 2: client-cell bossId=<id> cell=N3.particles probe=eventCount state=phase-absent values=- samples=0 reason=crazed-not-entered
    样例 3: client-cell bossId=<id> cell=N1.body probe=clipSet state=gauge-pending:n1-client-fields-retargeted tokenSource=ClientGaugeTokens.N1FieldsRetargeted values=- samples=0 reason=awaiting-#317:G1
    样例 4: client-cell bossId=<id> cell=N5.attachment probe=objectSet state=missing values=- samples=3 reason=no-wall-colliders-visible

- 字段：`cell= probe= state= values= samples= reason=`；**`gauge-pending` 行额外带 `tokenSource=`**（该 token 的单一常量来源，如 `ClientGaugeTokens.N1FieldsRetargeted`）—— 与 §7.29.1 ② 的单源要求一致，收单时一眼看出「等哪个能力」，而不是一串自由文本。
- `state` 词表固定：`observed | phase-absent | gauge-pending:<token> | missing | not-required`。

**③ R23 双向自检如何覆盖接线后的新断言**
- **单元层（harness，纯逻辑）**：格采样器保持无 Unity 依赖，新增用例双向：样本齐全 ⇒ `observed`；样本为空 ⇒ `phase-absent`；mirror 缺能力 ⇒ 冻结 token；有样本无值 ⇒ `missing`。每条断言都配「把期望改错 ⇒ 必红」的 `--break=` 读数。
- **接线层（门）**：对行格式做正则断言（字段顺序、state 词表、`bossId` 必出现），并做**双向变异**：(a) 删掉 `reason=` 字段 ⇒ 必红；(b) 把 `state=` 写成恒定 `observed` 的副本 ⇒ 必红。
- **出口唯一性**：断言只有 W6 一处打 `client-cell `（正则计数 == 1），防止采样点重复打行造成顺序漂移。

**④ D2 判据：哪些格允许整行 `unobserved`**
- `unobserved(phase-absent:*)` **允许**（相位确实没到，如 N1 未入场、N4 未死亡），但**必须给具体原因**，不接受空原因。
- `unobserved(gauge-pending:*)`（即冻结 token，**行内必须带 `tokenSource=ClientGaugeTokens.<字段>`**）**只允许出现在 mirror 列**，且票面必须逐条列出「等 #317 的哪一项能力」（G1…G8 具体编号）。
- **`must` 格（每行 body 列）不接受任何 `unobserved(*)` 作为完成**：一旦出现，该行整体记 `unobserved` 并在汇总标红，不能因 nice 格 observed 就报「行通过」。
- **整行 `unobserved` 上限**：BK 窗最多 2 行整行 `unobserved`（预期 N1/N4，相位未到）；`N2/N3/N5` 整行 unobserved 需单条解释（A 侧本窗已 observed）。

**⑦ 反射残留的 fail-loud（minos 附注 2，接线批一并做）**：`tests/RealPlayBossPresentationBulletKing.cs` 现存两处反射 —— `:1225 GetType().GetFields(...)` 与 `:1290 typeof(EtgMultiplayerPlugin).GetProperty("IsClient", …)`。二者**不在实现批 diff 内**，不算实现批问题；但按 #92 教训（反射静默取不到 ⇒ 两个字段永远 `unobserved`），接线批要给 `GetProperty("IsClient")` 加 **fail-loud 守卫**：属性不存在时 `GetProperty` 返回 null、后续强制转换会在字符串拼接里抛 ⇒ 必须**显式判 null 并记 `INVALID(probe:isclient-property-missing)`**，不得静默退化。

**⑧ 范围证明（R25）与「先红后绿」手法（接线批及以后每批都用）**：
- **读数覆盖哪个范围，必须有证明，不能只用个数**：`sources=132` 是数量，不是范围。做法：`-CompileOnly` 支持 `-RequireCompiledSource <叶子名>`，缺了就 `COMPILE_ONLY_REQUIRED_SOURCE_NOT_COMPILED:<名>` 直接红；读数行同时打印 `COMPILE_ONLY_TOUCHED_IN_SOURCE_SET=True|False|no-touched-cs` 与 `COMPILE_ONLY_TOUCHED=<名单>`。
- **三态优先于布尔（R24 附则）**：`COMPILE_ONLY_FIXTURE_STATE=not-requested|requested-and-compiled|requested-but-missing`；`requested-but-missing` 直接失败，不再让「没传开关」与「路径不对」共用同一个 `False`。
- **「先红后绿」是本项目最强的范围证明**：同一命令、同一集合，改动前在**被改文件**上红（`CS1061 …:1001`），改动后绿 ⇒ 集合包含关系由集合自身证明，不需要清单。凡争议「读数是否覆盖被改文件」，先找同一命令的先红后绿。
- **基线自我限定（原文照录，勿删）**：「`132`/`145` 这组数不是我测的基线，是 Lead/#95 在警报里给的 `aac92ad7` 读数；我亲手只测了两棵树、两次 run；所以断言只到『当前树与 #317 合入后的树之间没有新增编译告警』，不到『与 `aac92ad7` 逐字节等同』。」⇒ 故 `warnings=145` **只在这两棵树之间可比**。

**⑨ R25 的可接受集、可达性与「跑过了」守卫（minos 三处必修 + 两条记录项，已实现）**
- **可接受集是代码不是复述**：`TOUCHED_IN_SOURCE_SET` 只接受 `True` / `no-touched-cs`（函数 `Test-CompileOnlyTouchedAcceptable`）；门把**该函数原文抽出来 eval**，喂 `True` / `no-touched-cs` / `unknown:no-git` / `False` 四个值 ⇒ 前两真、后两假；变异（放宽成任何值都收）后同一判据必把 `unknown` 判成可接受 ⇒ 断言红。run 侧命中不可接受值直接 `COMPILE_ONLY_TOUCHED_NOT_ACCEPTABLE:<值>` 失败。
- **三态可达性靠纯函数真值表，不靠「坏路径会抛」**：`Get-CompileOnlyFixtureState(Requested,Copied,MarkerOk)` 是纯函数，门 eval 同一段代码跑四行真值表；**内容标记**（副本里是否真有 `RealPlayNamedBossFixture`）才是 `requested-but-missing` 的可达构造 —— 因为 copy 会把叶子名改成 `RealPlayNamedBossFixture.cs`，叶子名本身不可信。**实测：CLI 上这个参数在 :387/:390 就被 fixture 定义校验拦下**（坏路径 ⇒ PowerShell `Resolve-Path` 错；存在的非夹具文件 ⇒ `INVALID(route-plan-invalid:fixture)`），**到不了编译层的两个码** ⇒ 两码互斥只在函数真值表 + 分支文本层成立，不在 run 层。这条写出来是为了不把旁证当归错因。
- **「csc 真的跑了」的机械守卫（记录项 1）**：`COMPILE_ONLY_DIAGNOSTICS=errors=<n> warnings=<n>`；若 `exit==0 && warnings<=0` ⇒ `COMPILE_ONLY_NO_DIAGNOSTICS:<n>-sources-produced-0-warnings` 直接失败。理由：`errors=0` 从来不能证明跑过，`warnings=0` 才是「csc 没跑」的可靠信号（本仓基线 145）。
- **反思三条分支各有断言（措辞更正：两条 INVALID + 一条普通串）**：`fixture-mod-missing`（普通串）/ `INVALID(probe:isclient-property-missing)` / `INVALID(probe:isclient-value-null)` 各一条；变异文本**喂给同一条表达式**再断言其为 `$false`，而不是「替换后自查记号没了」。
- **两句自曝原文进正文（记录项 2）**：
  1. 「第一版 touched 用 `try/catch` 兜住 git ⇒ git 失败时**静默变成 `no-touched-cs`**（看着正常，其实没算）。已改成不吞异常：`unknown:no-git` / `unknown:merge-base-failed` / `unknown:diff-failed` 逐种写明。」
  2. 「第二版把仓库根写成了 `$projectRoot`（该脚本里不存在）⇒ 直接 `COMPILE_ONLY_FAIL=The variable '$projectRoot' cannot be retrieved…`、**csc 根本没跑**（`errors=0 warnings=0` 但 `CO_EXIT=1`）。已改用 `$project`（`$PSScriptRoot` 的父目录兜底）。**「绿读数 + 没跑」比红更危险**。」

**⑩ 一条可复用事实：编译层两个码在 CLI 上到不了（原文照录）**
「`…_NOT_COPIED` / `…_NOT_COMPILED` 在 CLI 上根本到不了（`:387 Resolve-Path` / `:390 fixture 定义校验` 先拦）」——实测：`-BossPresentationFixtureSource tests/RealPlayBossPresentationBulletKing.cs` ⇒ `INVALID(route-plan-invalid:fixture)`；`-BossPresentationFixtureSource tests/NoSuchFixture.cs` ⇒ PowerShell `Resolve-Path` 错。故三态可达性只能在**纯函数真值表 + 分支文本**层证明，**不得**拿「坏路径会抛」当三态证据（那是归错因）。

**⑪ 变异必须自校验（记录项 2）**：任何 `-replace` 变异先断言 `$mutant -ne $原文本`（替换真的发生了），再断言行为变化；否则「变异没生效」会被误读成「门抓到了漏洞」。

#### 7.30.1 接线批实现记录（tests-only；W1–W6 已落地）

- **骨架进编译集**：`ClientPresentationObservationSkeleton.cs` 同时加入 `run_real_play_probe.ps1` 的**真实 csc 源清单**与 staging 清单 ⇒ `COMPILE_ONLY_SOURCES 132 → 133`；`-RequireCompiledSource` 支持逗号分隔并逐项校验（本轮两个文件都点名）。
- **W1–W6 接线点（实测落在这些行）**：W1 `BossIntroSampleHost`（注释标注入口）；W2 客机镜像 boss id 到达 ⇒ `N2.body`（`clientBossId#<id>`）；W3 侍从行 ⇒ `N2.attachment`（`toadie#<key>`）；W4 灯行 ⇒ `N4.lights`、死亡行 ⇒ `N4.particles`；W5 capture 行 ⇒ `N1.particles`；**W6 `BossIntroPublishClientCells()` 是唯一出口**（全文件 `\"client-cell\"` 字面量计数 == 1，门做「复制一份 ⇒ 计数 2 ⇒ 红」的变异）。
- **行格式**：`client-cell bossId=… bossIdReason=… hostEnemyGuid=… role=… cell=… probe=… must=… phase=… source=… state=… values=… samples=… reason=…`，gauge-pending 行尾追加 `tokenSource=ClientGaugeTokens.N1FieldsRetargeted`；行汇总 `client-cell-row row=N1..N5 verdict=… reason=…`。
- **D2 落地**：`state` 只经 `ClientObservationMatrix.StateOf` 产出、行汇总只经 `RowVerdict` ⇒ must 格不会被 unobserved 满足（变异「把 state 写成常量 observed」⇒ 门红）。
- **访问器到达计数（§7.30 ⑥）**：三行 `accessor TrySlotFields / TryMirrorRows / Capabilities`，含 `calls/empty/rows/threw/role/lastReason` 与 `capabilityReads`；分区等式不成立 ⇒ `INVALID(probe:accessor-partition-mismatch)`（变异删守卫 ⇒ 门红）。**本轮 calls 全为 0**：夹具尚未调用产品访问器 ⇒ 如实记 `never-called`（属夹具/接线缺口，不是产品缺陷）。
- **基线：warnings 未增（不接受「新基线」说法）**。接线批首次 `-CompileOnly` 出现 **8 条 CS0649**，逐条查清：正是八个访问器计数器 （`clientAccessorSlotCalls/Empty/Rows/Threw`、`clientAccessorMirrorCalls/Empty/Rows/Threw`）**从未被赋值** ⇒ 编译器把「夹具没调用访问器」这个接线缺口标了出来（不是噪音）。修法 = **补真实调用**（夹具直接调 `EtgMultiplayerPlugin.TrySlotFields` / `TryMirrorRows`，按空/行/抛三分区计数，`plugin==null` 不计入 calls 只记 `fixture-mod-missing`），**不是** `= default` 静音。结果：`SOURCES 133 / errors=0 / warnings=145` —— **与接线前的 145 对齐，零新增告警**。

**⑫ 分区计数的**单位必须一致**（接线批实测缺陷）**：`calls == empty + rows + threw` 里**四个量都是「次数」**；`rows` = 「有行的调用次数」，**总行数另记 `rowCount`**。反例（已修）：曾把 `rows += rows.Length` 与按次数的等式放在一起 ⇒ 一次返回 2 行就 `calls=1 / rows=2` ⇒ **真窗第一帧就误报 `INVALID(probe:accessor-partition-mismatch)`**，而离线门看不出来（1 行时恰好相等）。**教训**：一个字段只给一种语义（R18），门放宽了「增量形态」时**必须同步放宽不变式**，否则同一字段两种判定会互相矛盾。

**⑬ marker 门已删（Lead 裁定）+ R27 分母纪律 + R28 同参送签（接线批实测事故）**
- **事故**：`COMPILE_ONLY_FIXTURE_NOT_COMPILED` 让窗口在 **0.8 s** 内硬失败（`sources=0`、csc 从未跑）。根因：`markerOk` 判「复制后的驱动文本含 `RealPlayNamedBossFixture`」，而**复制内容就是驱动原文**，该字面量在任何驱动里都是 0 次 ⇒ 恒 false。
- **修法（裁定）**：**删掉内容标记判据**（任何「必须出现的符号」都是在猜），只留三项更强证据：`-RequireCompiledSource <驱动>` 的 `COMPILE_ONLY_REQUIRED_OK`、`TOUCHED_IN_SOURCE_SET=True`、`sources>0` 且 `warnings>0`。三态第三参改为 `Included`（副本是否真在编译集里）。
- **R27（分母纪律）**：`COMPILE_ONLY_DENOMINATORS sources=<n> fixturesRequested=<n> fixturesInSet=<n> checked=<n>`；守卫 `sources<=0 ⇒ INVALID(harness:never-ran:sources=0)`、请求夹具但未进集 ⇒ `INVALID(harness:never-ran:fixture=0)`；`0 failures` 不得单独当通过。**每个 phase 记耗时**（`COMPILE_ONLY_PHASE phase=compile sources=<n> ms=<n>`）。
- **R28（送签读数走窗口真实入口）**：`-CompileOnly` 送签必须与窗口同参（`-BossPresentationFixtureSource <驱动> -BossPresentationFixtureId <id> -RoutePlan <route.json>`）；只用离线纯函数或不同参数的调用**不算**。
- **N≥2 合成用例（minos 建议）**：分区等式按次成立（`calls=1 empty=0 rows=1 threw=0`）；旧语义（rows 记行数 ⇒ 2）在同式下不成立 ⇒ 门能抓到「只喂 N=1」。

**⑭ R28 补强：入口脚本改动必须过一次「真入口执行」（原文留档）**：
「第一次改 ARGV 行写出多行 `+ $(if …)` ⇒ PowerShell 解析错、窗口等价 run 直接 `EXIT=1`；**这类错在门里看不出来，只有真入口能抓**。」⇒ 规则：**凡改动入口脚本（`run.ps1` / `run_real_play_probe.ps1` / 门脚本），除过门外必须有一次「真入口执行」并记录 exit code**；语法/解析错只有真入口能暴露。
- **同参从「名字对应」升级为「值相等」**：`run.ps1 -EmitArgvOnly` 打 `FIXTURE_ARGV fixtureSource=… fixtureId=… routePlan=…`；门在有产物 DLL 时**真跑一次 dry-run** 取该行并与 `COMPILE_ONLY_ARGV` 比字段值，无产物时如实记 `skipped=1`（分母不为 0 的证明在各批 run 里）。

**⑮ 跳过不是通过（notRun 三数分列）+ 跨入口「值相等」**（接线批实测，第三、四次当场兑现 R28）：
- **notRun 独立状态**：门里任何「本批没跑」的项**不得**用 `Check … $true` 记成通过；单列 `R28: … not-run <reason>`，汇总行改成 `checks=<n> passed=<n> notRun=<n>`。**反例（已修）**：`else { Check 'dry-run value comparison skipped (no product DLL)' $true 'skipped=1' }` ⇒ 每轮清理 `build/` 后下一次必走该分支，**整段值比较不执行而门照样全绿** —— 与 `-CompileOnly` 的「绿读数 + csc 没跑」是同一口。
- **缺产物即显式失败**：`-RequireValueCompare` 时没有 `build/EtgMultiplayerMod.dll` ⇒ **直接红**，不静默跳过。
- **跨入口值相等**：门内**真跑两个入口**（夹具 runner 的 `-EmitArgvOnly` 与 `run_real_play_probe.ps1 -CompileOnly` 同参），取 `FIXTURE_ARGV` / `COMPILE_ONLY_ARGV` 的**运行时值**做 `-eq`（fixtureSource / fixtureId / routePlan 三项），再与冻结驱动、`route.json` 的绝对路径比对。**只断言「源码里出现了 GetFullPath」不算同参** —— 那是证明写法，不是证明值。
- **⑭ 第二个实例（路径空格）**：「离线纯函数测不出路径解析，因为离线用例里的路径通常不含空格。」本仓路径是 `…\Enter the Gungeon\…`，第一版 regex 用 `[^ ]+` 抓路径被空格截断 ⇒ 匹配失败。**推论：凡涉及路径的断言，测试输入必须包含含空格 / 含非 ASCII 的路径。**

**⑯ 开关的义务必须写死＋性能观测项定格＋开关四格模板**（minos 记录项，接线批）：
- **`-RequireValueCompare` 的义务**：**合并前验收 run 与窗内 run 必须带此开关**；**不带该开关的 run，其 R28 结论记为 not-run，不得引用**。（写「调用方自行带上」等于没写。）
- **`COMPILE_ONLY_PHASE … ms=` 的定位**：**仅供性能观测，任何判据都不得引用它**；保留价值在于「跑得太快 = 没跑」这类异常的旁证。
- **新开关验收模板（四格）**：任何新开关至少实测「开/关 × 前提成立/不成立」四格。本批实测：A 有产物+开 ⇒ `checks=105 passed=105 notRun=0`；B 无产物+开 ⇒ `EXIT=1`（指名 `value comparison is required but no product DLL exists`）；C 无产物+关 ⇒ `EXIT=0` 但 `checks=99 passed=99 notRun=1` 且打出 `NOTRUN … reason=no-product-dll`；D `-SelfCheck` ⇒ 仍必红。

**⑱ 丢读数归因更正（317-a1 审计，推翻早前假设）**：本窗「收据里 N1..N5 与 client-cell/accessor 全无」**不是**「B 侧提前结束 / 观察器收尾没跑」——B 自己的 done 与 PASS 都在（`B/realplay.log:278 done role=B stage=combat-client elapsed=61.0`、`:280 PASS real play`、`transportPassed=true`、`result.json status=PASS`、process-finalization failures 空），且首条 `observedSeconds=1` 在 B=27.32 / A=39.13（A 晚 11.81 s）、两者 elapsed 均 ≈61、observedSeconds 均 44。
**真因是 wrapper 误红**：`INCOMPLETE(native-transport-or-runner)` 是 wrapper 的 fallback 状态；判据在 `run.ps1:130-146`，三处与 receipt 对不上：`floorAfter`（`-1` vs `targetFloor=1`）、`pinUsed`（A 为 `true` 源自主机 pin 权威却要求 `$false`）、`fourLines`（被序列化成 `$ref`，真值在 root）。
**对本 lane 的含义**：组 1+2 的「中止路径收尾 + 相位快照 + final」**仍是防御性收益，但不是本窗解药**；wrapper 判据未定前**不动 wrapper**（它影响 10 个夹具的收单口径）。**外部依赖更新**：①Lead 对 wrapper（改判据 vs 改 receipt 序列化）的裁定；②`319-a1` 的 `elevator-unavailable` 归因。

**⑱-b 「零行」的完整解释：观察器 budget 120 s > 本窗存活 100.5 s（既非采集错、也非角色门）**
三条互相独立的判别，全部离线可复核：
1. **排除 (b) 采集文件读错**：收尾行与 attach 行**同一条 sink** —— `BulletKingLog`(:563) → `BossFixtureLogBoth("BULLETKING-" + line)`；且 240 行上限**豁免** `BK-SUMMARY`/`BK-OBSERVER exit`/`RESULT`/`N1..N5` ⇒ 同一条 sink 里有 attach（5 条）却没有 SUMMARY，**只能是收尾没被调用**，不是被写到了别处。
2. **排除 (a) 观察器只在 A 侧跑**：共享夹具 `:2221 if (BossFixtureObserver != null) StartCoroutine(BossFixtureObserver(this, room));` —— **无角色门**，两端都启动。
3. **确定 (c) 窗口短于预算**：观察器 `:250 float limit = started + BossFixtureRegistrationIdentity.observationSeconds;`，`:212 observationSeconds = 120f`（来自 fixture.json）；本窗存活 **100.5 s**、B 侧 `done` 在 **61.0 s** ⇒ **循环从未到达自己的 120 s 收尾点**，进程结束协程被销毁 ⇒ `finally` 不执行 ⇒ 零收尾行 + 收据仍是 stub 默认值。
**这同时解释了为什么 GO-77b4 有读数**：那窗 **232.5 s > 120 s** ⇒ 循环自行到点 ⇒ `finally` → `Apply` → N1..N5 真值。
**⇒ 真正的判别量是「窗口存活是否越过观察器 budget（120 s）」，不是 wrapper、也不是「中止路径」。** wrapper 的三处不一致解释的是**状态串**（`INCOMPLETE(native-transport-or-runner)`），与本条是**两个不同的洞**。
**组1+2 的定性随之修正**：相位快照（retired ≈ 78.6 s < 100.5 s）**正是本窗的解药**，不再只是「防御性收益」；(c) 顺序修正仍需要（保证 `final=true` 能发出去）。
**R35 标记类改动必须双端成对（minos 提案，入册）**：①置位点必须存在且**唯一命中**；②消费点必须存在；③门对「置位」与「消费」**各一条断言**；④负控：**删掉置位点 ⇒ 门必须红**。缺 ④ 时「接收侧写好、发送侧没写」的惰性件可完全合法地过门。本会话两次同族事故：组1 `BkFinalized` 只赋不读；本轮 `FlagLoadingPose` 能收不能发。

**锚点两课（本轮实证）**：①**定锚前先 `git grep -n <锚>` 并要求唯一命中**，锚必须取自代码而非草案假设；②**补丁脚本先输出 diff 停住（dry-run 自审）再 apply**，锚点错位会停在「看到 diff 不对」，而不是「写了一半才发现」。本轮失败根因：`byte flags = 0;` 在 `Mod.cs:6591`（`if (TryGetLocalPlayerPosition…)` **之前**），我却按草案在 `if` **之后**找。

**warnings +1 的记账状态：未证实**。当时只记录了**计数**（73 vs 基线 72），**没有保存被指名的警告文本与行号**；`src` 已整批回滚，该警告当前不存在，故「很可能是 `localPoseStale` 只写不读」**只是推断，不得引用为事实**。
复现方式（不脏 `src`）：把 `src/` 复制到临时目录，在副本上重新施加同一补丁，用同一 `product-compile.rsp` 命令在副本树编译，捕获**被指名的 `warning CSxxxx` 文本与行号**；随后按 R25 在同一棵树给出「先红 73 / 后绿 72」并附 **R34 五元组**：`worktree=<abs> HEAD=<sha> src=<tree sha> dirty=0 productDll=<sha256|absent>`。
**⑰-c 已知账目债（挂组 3，暂不改码）**：接线半 `:1989 + " samples=" + bossPresentationSampleDrops` **语义错名** —— 它是「溢出丢弃的样本数」，写成 `samples=` 会被读成「没有样本」（把否定当零值），应改 `sampleDrops=`；夹具半 `:513` 的 `snapshot=` 别名同批清；`:2197 sample.Samples` 与夹具半帧样本数同义，**保留**。这些是既有债、非本批引入，随组 3（共享夹具 `done/evidence` + `notes` 拆分）一次清。

**⑱-c 收据模板新增两个判别量（把 (c) 从「一次性发现」变成「可复判」）**
§0 身份行新增：`windowAlive=<s>` 与 `observerBudget=<s>`。
- `observerBudget` 观察器日志已有（观察器 `:249` 打 `budgetSeconds=`，来源 `fixture.json` 的 `observationSeconds`，`:212` 默认 120）；
- **`windowAlive` 缺**：超短窗下 `finally` 不跑 ⇒ `BK-SUMMARY … observedSeconds=` 也不会出现 ⇒ 收据侧无从知道窗活了多久，必须由 wrapper/收据侧记录。
**判读规则（写死）**：`windowAlive < observerBudget` ⇒ N1..N5 **只可能来自中途快照**，收据必须标 `final=false` + `no-final-snapshot-yet`，**不得据此判「产品没有该行为」**。

**⑱-d 台账更正（minos 自请）**：
- `minos 曾接受「中止路径跳过收尾」为断点解释` → **作废**（由「B 侧 done/PASS 齐全」+「窗存活 100.5 s < budget 120 s」联合证伪）；
- `minos 曾同意「组1+2 降级为防御性收益」` → **作废**，按 (c) 相位快照（retired ≈ 78.6 s < 100.5 s）在本窗内可触发 ⇒ **组1+2 是本窗解药**；
- 由此加一条规矩：**给「治愈 / 防御」定性前必须先说出判别量**（本例判别量 = 窗存活秒数 vs observer budget）；说不出判别量时只记「待判」。

**⑱-e 不可复核数值的记账方式（本轮自定）**：B 侧 `done role=B … elapsed=61.0` / `PASS real play` / `done.txt` 三行**本 lane 不持有**（随 build 清理）⇒ 文档中一律写「**由 sisyphus 从窗口机取路径 + sha256**」，**不照抄数值**：源码行号可复算，日志数值不可。

**⑰-b 清理与 -CompileOnly 互斥（顺序纪律，实测事故）**：**「清 build/」与「跑 -CompileOnly」互斥** —— 清理会删掉探针的前置产物。每轮顺序必须是 **编译 → 跑门 → 跑窗 → 清理**，不是 **清理 → 测**。**判别**：看到 `CO_EXIT=1` 且**一行 `COMPILE_ONLY_*` 都没有** ⇒ 第一反应是**「前置缺失，没跑」**，不是「编译错」；两者修法相反（补产物 vs 改代码）。同一时刻门报 `notRun=1` 而非假绿，即 R27/⑮ 的第一次真实兑现。

**⑰ 可见性必须按真实采集路径验证（输出流纪律）**：`Write-Host` 写的是 **information stream(6)**，`重定向到文件` / `Tee-Object` 默认只采 **success stream(1)** ⇒ 控台能看见、**日志里没有**。本门曾 3 处 `Write-Host` / 0 处 `Write-Output`（另一门正好相反），于是「notRun 可见」会退化成「只在控台上可见」——**同一个问题换了个位置复现**。**规则**：门的读数与跳过原因一律 `Write-Output`；验证方式为**重定向到文件后 grep**（`> log 2>&1` 再 `grep NOTRUN` / `grep PASS client`），**只在控制台肉眼看不算**。

**⑱ 收据的两套 sha 口径（模板 vs PREREG）+ 填表溯源**：
- 收据头必须同时出现两个 sha，且**语义不同不得混填**：`plan=` = **本 PREREG** 文件 sha256 前 8 位（**要求什么**，**以 `sha256sum docs/current/issue77-bulletking-prereg.md` 现算为准，本文不写死现值**）；`TEMPLATE-SHA=` = **收据模板** `docs/current/issue77-window-receipt-template.md` 的 sha256 前 8 位（**按哪版模板填**，同样现算）。
- **自指哈希禁令（self-referential hash）**：**文件不得在自己的内容里引用自己的哈希** —— 写进去那一刻内容就变了、哈希也就变了，任何写死的「现值」必然过期。需要可引用的现值时，放到**另一个文件**（台账 / 收据头）并注明「示例，非现值」。本文件同理：`plan=` 只描述**怎么算**，不写数。
- **摘录清单必须含 notRun 两行**：`PASS client observation checks=… passed=… notRun=…` 与（有则逐条）`NOTRUN <name> reason=<...>` —— 否则「未取得」在收据上没有出处（fix displacement **第四次**换层：状态层 → 日志层 → 收据层 → 摘录层）。
- 收据头还必须带填表溯源：`filled-by=<name> at=<ISO8601> log-sha256=<原始收据日志 sha256>` —— 因为**清理纪律每轮清 build/，日志路径会失效**；收据须自带**关键行原文摘录**（`WINDOW-START`、`COMPILE_ONLY_SOURCES/DENOMINATORS`、`accessor …` 三行、`by=product-gate`），使收据在日志被清后仍可核。摘录清单还**必须**含 `PASS client observation checks=… passed=… notRun=…` 与（有则逐条）`NOTRUN <name> reason=<...>` —— 否则「未取得」在收据上没有出处（同一问题**第四次**换层：状态层 → 日志层 → 收据层 → **摘录层**）。
- `notRun>0` ⇒ 对应判据记为「未取得」（跳过在收据层不得隐身；这是 fix displacement 的第三次换层：状态层 → 日志层 → 收据层）。

**⑥ 访问器到达计数（#317 产品半的覆盖责任落在本 lane 的 #77-B）**

minos 对 #317 产品半的台账原话：

> #317 产品半：纯 src 访问面、无测试增量；**访问器是否被调用/是否正确调用尚无可执行证据，归 #77-B 写域**。

**归属先写死（否则 `calls=0` 会被误读成产品缺陷）**：三个访问器 `TrySlotFields` / `TryMirrorRows` / `Capabilities` 都在 **`src/`（产品）**，但**调用方是夹具**。因此：

- `calls=0` ⇒ **夹具从未使用该访问器** ⇒ 属**夹具/接线缺口**，**不是产品缺陷**；
- 因此计数行必须与 `role=` 并列：`accessor X calls=… role=<host|client>` —— 两侧期望不同（主机可能用 `TryMirrorRows`、客机用 `TrySlotFields`），"客机 TrySlotFields calls=0" 与 "主机 TrySlotFields calls=0" **不得混成同一个数**。

**分区计数（minos 修正：`lastReason` 是快照语义，判不了分布）**：

    accessor TrySlotFields calls=<n> empty=<n> rows=<n> threw=<n> role=<host|client> lastReason=<never-called|called-empty|called-rows=<n>|threw:<异常名>>
    accessor TryMirrorRows  calls=<n> empty=<n> rows=<n> threw=<n> role=<host|client> lastReason=<…>
    accessor Capabilities   value=<…> capabilityReads=<n> role=<host|client>   ← 见下方「属性特例」

- **门断言（分母纪律）**：`calls == empty + rows + threw`。将来任何一条 return 路径漏了 `++`，等式立刻不成立；只靠 `lastReason` **永远发现不了**（它会把前几次 `called-empty` 抹掉）。
- `lastReason` **保留但不得作为唯一证据**（人读方便）。
- 这与 #325 C2 上「日志数要配 `sameRevAccepted==2` 分母」是同一件事，也与「快照行不判频次」一致。

**属性特例（`Capabilities` 无参）**：在 getter 里递增会把**任何读者**（含收据组装、调试输出）都算进来 ⇒ 不采用 getter 计数。做法：`Capabilities` 只打印 `value=`，另设 `capabilityReads=` **由夹具在真正使用它的分支显式 `++`**，并在票面注明「`capabilityReads=1` 是夹具自己读的那一次，不代表产品用过」。

**门断言两层分开（静态 ≠ 动态）**：

- **静态层**：`正则计数 == 3` —— 只能证明「三行打印语句存在」，**证不了它们被执行过**；
- **动态层（R23 反向负控）**：删一行 ⇒ 必红；缺 `lastReason` ⇒ 必红；分区等式被破坏（把某次 `empty` 记成 `rows`）⇒ 必红；
- **正向层（防 vacuous 全绿）**：夹具**故意各调用一次**三个访问器 ⇒ 断言 `calls >= 1` 且 `calls == empty + rows + threw` 成立。**没有这条，「永远 calls=0」也能全绿**。

**⑤ 接线后窗读数收单格式（严格两节，沿用 §7.29.6）**
- **A. 门自证**：client-observation 门读数（含 R23 双向 + `-SelfCheck`）、接线层行格式变异负控读数、出口唯一性计数。**不混入窗读数。**
- **B. 窗读数**：逐格三态行原文（按 `bossId` 分组）+ 每行汇总（`N1..N5` 各自 `observed/unobserved(<原因>)`）+ `windowFull`/`enteredRoom`/`exitReason` + 四行闸。**未开窗时 B 节留空，不得以 A 节代替。**

## 附录 D：风险与降级

| 编号 | 风险 | 影响 | 降级/处置 |
| --- | --- | --- | --- |
| R1 | 第 1 层无电梯下降段 | 夹具合规性解释（4.0 c） | **已裁定合规**（§0.1-1）：按 steps[] 形状落地（start-floor → boss-door + gather=true），等 #86 route 机制；不硬造传送 |
| R2 | 0xC3 两文件写域 | 权杖相位 | **已批准、不降级**（§0.1-5 四条细则 + §7.2/7.3）；若 minos 复核否决 → 回切「残差方案」：保持现状 + 候选说明列「已知残差」，N2 去掉权杖相位项 |
| R3 | 权杖子体名/层级与假设不符 | 部件解析失败 | 主解析走序列化字段（不靠名字）；名字只做 childHash 校验；解析失败只记账 |
| R4 | 打开 AIAnimator 引起非预期侧效（额外朝向/基动画覆盖） | 客机死亡表现与主机不同步 | 只对 BulletKingDeathController 生效；打开前记录原状态；收尾复原表回滚 |
| R5 | #93 未合入前客机收不到 0xCE | G3 在客机上不可验收 | **已消解**：第二笔提交（refs #77 接线）已把信封白名单 / 形状校验 / dispatch / hook 安装 / 策略表行五处接上，§7.6 有静态读数；仍缺实机证据 |
| R6 | 原生窗冻结（夹具合规门） | 本票暂无原生证据 | 本 lane 只做实现 + 离线门；PREREG 已按 a–g 准备合规夹具；不排期 |

## 附录 E：证据与离线门形态

- 离线门（窗开时跑）：pwsh -NoProfile -File tests/test_bulletking_presentation.ps1（csc /langversion:5，纯离线，不启动游戏）。
- 夹具静态合规门：pwsh -NoProfile -File tests/test_bulletking_room_native.ps1（testId/mode/argv/transport/收据字段/观察器默认 INCOMPLETE）。
- 原生（**由 sisyphus 排窗后由具备窗口权限的一端执行；本 lane 不启动游戏**）：
  tests/fixtures/boss-presentation-bulletking-room/run.ps1 -ProductPath <候选 DLL> -Out build/<fresh>
- 收据判据（A/B 两份）：roomEntry.test_id == boss-presentation-bulletking-room、roomName == BulletKingRoom01、bossGuid == ffca09398635467da3b1f4a54bcfda80、normalRoomsCleared=0、pinUsed=false、forbidden=none、transport=descend:warp-elevator、观察器 status 默认 INCOMPLETE（只有 N1–N5 逐项判据全绿才可置 PASS）。
- 清理：窗后按 AGENTS.md 立即清理 build/ 临时产物；local/ 只经 tools/prune_local.ps1。
