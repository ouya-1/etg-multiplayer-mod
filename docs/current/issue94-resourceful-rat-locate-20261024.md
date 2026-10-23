# #94 资源丰富的鼠王 Resourceful Rat（一阶段）定位与夹具设计（2026-10-24）

票：#94 [Boss表现] 资源丰富的鼠王 Resourceful Rat：对白、钻地及机甲房衔接
lane：hephaestus-94-a1；worktree：G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-94-a1（分支 wt/94-a1）
base：建 worktree 时 main=5024d3f（交付前 rebase 到当时 main 重报）；src epoch=1；本轮 src 冻结，只登记产品缺口；本 lane 不跑原生、不写票面、不提交 main。
票面口径：docs/current/boss-presentation-discovery-20261016.md:59（Issue 索引）、:1200-1227（`resourceful-rat` / `rat-phase-one` 矩阵与原生行号）、:88-95（独立验收：原生双端观察 + 实际负载性能）。

## 1. 定位第一判（结论）

**有实现缺口，且分两层：**
1. **tests-only 入口缺口**：main 里没有 `boss-presentation-rat` 的任何驱动/实例/fixture/分析器/共享登记（`grep -rn 'boss-presentation-rat|BossPresentationRat' tests/` = 0 命中；实例目录 `tests/projectile-instances/` 无 rat 记录；`tests/RealPlayProbe.cs:524-536` 已登记到 #85 Ammoconda，`tests/RealPlayProjectileInstanceArena.cs:148-160/:588-601` 无 rat 常量/准入，`tests/run_real_play_probe.ps1:240,253,948,961-1000` 无 rat 白名单/argv 块）。本 lane 按 #77/#78/#90 同一形状补这一入口。
2. **产品通道缺口**（src 冻结，只登记 UNCOVERED）：鼠王三轴里只有「战斗期匕首瞄准线」有通道（RA 0xB1），**对白、钻地、机甲房衔接都没有客机通道**。逐条证据见第 3 节。

票面三轴 → `rat-phase-one` 矩阵格：
- 对白 = N1 镜头/UI（`B`「入场对白框、继续输入与镜头；B Boss 卡不是对白协议」）+ N1 音效（A+R）：discovery:1216。
- 钻地 = N3 身体（`E+D`「战败后钻地，随后进入机甲房；不是同体动画续播」）+ N3 附属（`C+R` 格栅/坑洞与房间导演对象）：discovery:1218。
- 机甲房衔接 = N3 镜头/UI（`B+F`「坠落/机甲房接管与玩家控制权」）与 N5 退场（`B+F`「同层房间衔接，不能只验证楼层描述符」）：discovery:1218,1220。

## 2. 运行时身份与原生组件族（本地 decompiled 只读，不提交）

运行时按组件发现，不硬编码 GUID/名字：枚举 `EnemyDatabase.Instance.Entries`，要求 `entry.GetPrefab<AIActor>()` 为 `AIActorDummy` 且其 `realPrefab` 上同时有 `ResourcefulRatController` + `ResourcefulRatIntroDoer`（`[RequireComponent(typeof(GenericIntroDoer))]`，decompiled/ResourcefulRatIntroDoer.cs:5-6）+ `ResourcefulRatDeathController`；多条命中按 entry 名字典序取最小，其余登记拒绝；0 命中 = FAIL_HARNESS，不记产品失败。
（`tests/FourPlayerParitySweepScenario.cs:806` 的 `ResourcefulRat_Boss = 6868795625bd46f3ae3e4377adce288b` 只是另一夹具的 prefab 名清单注释，不作本夹具身份依据。）

组件行为（本机 decompiled/ResourcefulRat*.cs）：
- **入场对白**：`DoIntro` 播 `#RATFIGHTINTRO_*` 文本，走 `TextBoxManager.ShowTextBox(transform.position+(2.25,7.5,0), transform, 5f, plaintext, "ratboss", instant:false)`，每行等待 `BraveInput.GetInstanceForPlayer(0/1).WasAdvanceDialoguePressed()` 后 `ClearTextBox`（ResourcefulRatIntroDoer.cs:20-28/:77-106；ShowTextBox:98；advance:102；候选 key 与多行分支:30-75）。**文本与继续输入原生可观测；该协程里没有任何嘴型/动画播放调用**（`SpecificIntroDoer.StartIntro` 是空实现，SpecificIntroDoer.cs:29-31），嘴型不能被文本通道代证。
- **战败钻地**：`Start` 置 `ManualDeathHandling=true / OverrideKillCamTime=5 / TrackDuringDeath=true`（ResourcefulRatDeathController.cs:8-11）。`BossDeathCR`：等 0.66s → `ResourcefulRatBossRoomController.OpenGrate()` → 0.33s → 朝 `room.area.UnitBottomLeft+(17,12)` 播 `move`/`dodge` → `pitfall` 播完 → `EnablePitfalls(true)` → `BossKillCam.SetPhaseCountdown(0.5)` → `StealthDeath=true; DeathAnimationComplete; Destroy`（ResourcefulRatDeathController.cs:25-70；OpenGrate 调用:28-29；pitfall:59；EnablePitfalls:61；末段:62-69）。
- **机甲房衔接**：房间控制器 `LateStart` 找到鼠王/机甲两具 actor 后，把鼠王房 `TargetPitfallRoom` 指向机甲房、`ForcePitfallForFliers=true`、挂 `OnTargetPitfallRoom` 与 `OnDarkSoulsReset`、把鼠王房登记为机甲房的 DarkSouls 重置依赖（ResourcefulRatBossRoomController.cs:23-41）；`OpenGrate` 封印房间并播 `rat_grate`（:63-67）；`EnablePitfalls` 把房间基址 +(16,10) 的 4×4 格 `fallingPrevented=false`（:86-98）；玩家坠落后 `PlayerController` 调 `CurrentRoom.OnTargetPitfallRoom()`（PlayerController.cs:6020-6023），`PitfallIntoMetalGearRatRoom`→`DoMetalGearPitfall` 做镜头 0.66/锁房、`"lich transition"` 输入覆盖、`DoSpinfallSpawn(3f)`、淡出、机甲 `MetalGearRatIntroDoer.Init()`、`TriggerSequence`（ResourcefulRatBossRoomController.cs:100-176；`Init` 见 MetalGearRatIntroDoer.cs:45-62）。
- 相关公开原生字段：`RoomHandler.TargetPitfallRoom/ForcePitfallForFliers/OnTargetPitfallRoom/OnDarkSoulsReset`（decompiled/Dungeonator/RoomHandler.cs:232,235,237,241）；`HealthHaver.IsDead => current <= 0 && armor <= 0`（decompiled/HealthHaver.cs:290），`Die` 在 `OnPreDeath` 后遇 `ManualDeathHandling` 直接 return（decompiled/HealthHaver.cs:847-888）。

## 3. 产品通道审计（main=5024d3f，逐条 file:line）

| 轴 | 通道 | 状态与证据 |
|---|---|---|
| 对白（发言文本） | B 0x70 只发 Boss 状态（flip 显隐/入场 phase/血条/镜头/颜色/影子），**不含 TextBox** | src/EtgMultiplayerBosses.cs:182-285（记录字段 92-121：id/flags/phase/health/camera/zoom/height/sprite/color）、:287-352（接收）；无 TextBox 字样 |
| 对白（客机本地播放） | 客机副本创建时**冻结所有 MonoBehaviour**（只留 tk2d 精灵、入场光效、AdditionalBraveLight） | src/EtgMultiplayerMod.cs:2473-2498；因此 `ResourcefulRatIntroDoer` 在客机不跑，文本不会出现 |
| 对白（既有 textbox 通道只在别处） | 只有 crest 石碑对话与 NPC 对话锁，非 Boss 对白 | src/EtgMultiplayerCrestConversation.cs:12,177,192,256；src/EtgMultiplayerNpcConversationLocks.cs:248 |
| 钻地（身体 clip） | E 0x10 快照带 clip 下标，客机 `Play(clip)` 能续播；但**死亡当帧即被移出快照 alive 表** | 采样/应用：src/EtgMultiplayerMod.cs:2174（CurrentClip.name）、:4125-4132（换 clip Play）；死亡过滤：:3298-3303（`healthHaver.IsDead` ⇒ `removeIds`，不再活在 alive 表） |
| 钻地（客机死亡演出） | D 的手动死亡演出是**通用**的（找 `*DeathController` 的 `OnBossDeath`），但主机白名单不含鼠王 | 通用回放：src/EtgMultiplayerBossDeath.cs:79-124；白名单：:32-49（BulletKing/Blobulord/Helicopter/TankTreader/Bunker/Gunon/Meduzi/DemonWall/GiantPowderSkull/Infinilich，无 ResourcefulRat）；标志位：src/EtgMultiplayerMod.cs:3314-3315 |
| 钻地（格栅/坑洞） | 无房间演出通道：0x74 只同步房间进入/清房/封印等状态 | src/EtgMultiplayerRooms.cs:13（`MsgRoomState=0x74`）；无 `rat_grate`/`fallingPrevented` 生产 |
| 机甲房衔接 | 客机**布局**带 `TargetPitfallRoom` 与 DarkSouls 依赖（静态接线可复现），但**没有运行期执行器**（grate/pitfall/DoMetalGearPitfall/机甲镜头接管均无 0x74/0xB/F 通道） | 布局读写：src/EtgMultiplayerDungeonLayout.cs:332/:506；执行器证据：上述 Rooms:13 + Bosses 0x70 不含房间目录 |
| 客机入场演出 | 客机合成入场只做 UI/镜头/输入覆盖；**入场根精灵只对 Gatling Gull 放开**（bit3=8 仅 gull 置位；`(flags & 9)!=9` 直接销毁） | src/EtgMultiplayerBosses.cs:193-200、:588、:861-894；按 #85 已登记 `UNCOVERED(product-gap:client-boss-intro-gull-only)` |
| 战斗期匕首瞄准线 | RA 0xB1 有通道（本票三轴之外） | src/EtgMultiplayerDaggerReticles.cs:181,:203 |
| Boss 子精灵白名单 | C 0xAD 白名单不含鼠王 | src/EtgMultiplayerBossChildren.cs:59-71 |
| 非 Boss 敌人藏枪窗口备注 | 与鼠王相关的 pitfall/「枪是否在画」缺口已记录，不在本票三轴 | src/EtgMultiplayerEnemyVisuals.cs:71,:136 |

**结论**：三轴在客机侧都没有产品通道。鼠王 prefab 上的 `ResourcefulRatDeathController` 虽然类名以 `DeathController` 结尾、通用回放代码能命中（BossDeath.cs:79-84），但主机白名单不置 `DeathFlagsBoss`（:32-49、Mod.cs:3314-3315），且即使置位，回放会执行 `OpenGrate`/`EnablePitfalls` 这类**只有主机房间对象才有**的副作用（ResourcefulRatDeathController.cs:28-29/:61），客机副本上没有对应房间导演对象。故登记：
- `UNCOVERED(product-gap:rat-intro-dialogue)` — 对白文本无客机通道（src/EtgMultiplayerMod.cs:2473-2498 冻结副本组件；EtgMultiplayerBosses.cs:182-285 无 TextBox）。
- `UNCOVERED(product-gap:rat-burrow-death-show)` — 死亡当帧即从快照移除（src/EtgMultiplayerMod.cs:3298-3303），客机看不到 move/dodge/pitfall；手动死亡白名单缺鼠王（src/EtgMultiplayerBossDeath.cs:32-49）。
- `UNCOVERED(product-gap:rat-mech-room-transition)` — 无房间接管/坑洞执行通道（src/EtgMultiplayerRooms.cs:13；src/EtgMultiplayerDungeonLayout.cs:332/:506 只有静态接线）。
- `UNCOVERED(product-gap:client-boss-intro-gull-only)`（照登记）— src/EtgMultiplayerBosses.cs:193-200/:588。

## 4. 三轴「可观测 / 不可观测」判定（写进收据，不用相似 Boss 代证）

- **对白**：
  - 可观测（A 端）：`TextBoxManager.HasTextBox(rat.transform)`、文本框文本（反射读私有 `textMesh.text`）、父节点=鼠王 transform、挂点位置、行数、继续输入（原生 `MenuSelectAction/InteractAction` 经 `InputManager.OnUpdate` + `CommitWithState` 提交，参照 tests/FourPlayerFoyerInteractionScenario.cs:104-117/:57-73）、`SuppressSkipping` 的置/复位、入场相位 0..N 与收尾（`IsIntroFinished` + `GameManager.IsBossIntro`）。
  - 不可观测/需单列：**实际嘴型/动画**。`TalkRaw` 只 ShowTextBox/ClearTextBox（ResourcefulRatIntroDoer.cs:96-106），基类 `StartIntro` 空实现（SpecificIntroDoer.cs:29-31）；驱动逐帧记录 intro animators 的 clip 名，若没有独立 talk/mouth clip，就按 `UNCOVERED(cell:rat-dialogue-mouth-animation)` 记录理由，不把「文本出现」当作嘴型证明。
  - 客机：`textboxCount=0 / text=""` 作为 product-gap 的实测证据，记 UNCOVERED，不判 FAIL。
- **钻地**：
  - 可观测（A 端）：真实 `HealthHaver.ApplyDamage` 致死 → `OnPreDeath` → `BossDeathCR` 的 clip 轨迹（`move`→`dodge`→`pitfall`）、`EnablePitfalls(true)` 后 4×4 格 `fallingPrevented` 真值、`BossKillCam` 阶段倒计时、`StealthDeath` 与 actor 销毁帧。
  - 夹具边界：arena 没有 `ResourcefulRatBossRoomController`，原生在 `OpenGrate` 处必 NRE；驱动在房间上补一个**同类型组件**（ResourcefulRatBossRoomController）并把 `grateAnimator` 指向鼠王自己的 `spriteAnimator`（真动画库无 `rat_grate` clip，只记 `grateClipPresent=false`，不伪造格栅动画）。该装配与「格栅视觉不在本夹具」写进 unobserved，不冒充通过。
  - 客机：只能观测副本移除帧（预期≈死亡帧）；无 move/dodge/pitfall 续播 → UNCOVERED(product-gap:rat-burrow-death-show)。
- **机甲房衔接**：
  - 可观测（A 端，仅当 arena 内同时有鼠王与机甲两具 actor 时）：控制器 `LateStart` 接线（`TargetPitfallRoom` 非空、`ForcePitfallForFliers`、`OnTargetPitfallRoom` 非空）、调用原生 `room.OnTargetPitfallRoom()` 后 `DoMetalGearPitfall` 的镜头 0.66/锁房、`"lich transition"` 输入覆盖的置/清、`Pixelator` 淡入淡出、玩家 spinfall、机甲 `GenericIntroDoer` 触发与相位。
  - 不可观测/不冒充：**真实跨房**（arena 是单房间，无坑洞几何，机甲只能同房/邻房静态接线；不把同房 staged 当跨房通过）→ `UNCOVERED(product-gap:rat-mech-room-transition)`；坑洞物理、客机房间切换、客机机甲镜头接管同列 UNCOVERED。
  - 若机甲 prefab 发现失败：`mech-transition` case 记 `INVALID(harness:no-metalgear-rat-prefab)`，不把缺少机甲证成鼠王缺口。

## 5. 夹具设计（本 lane 新增，不部署正式插件）

- `tests/RealPlayBossPresentationRatCase.cs`：驱动（`public sealed partial class RealPlayProbe`），3 个独立 case `dialogue|burrow|mech-transition`；A 端运行时发现并生成；B 端只读产品副本表/收据；两端 plan/ready/done 屏障；每 case 每 role 一份收据 + 每 role 汇总 `projectile-instance.json`。
- `tests/projectile-instances/boss-presentation-rat.json`：实例记录（schema 1、issue 94、runtime discovery、arena 准入、argv、收据布局、UNCOVERED 声明）。
- `tests/fixtures/boss-presentation/rat/catalog.json`：三个 case、矩阵格映射、跨端不变式、UNCOVERED 清单。
- `tests/fixtures/boss-presentation/rat/receipt.schema.json`：收据字段约束。
- `tests/fixtures/boss-presentation/rat/selftest/{pass,fail-dialogue,fail-burrow,fail-transition,missing}/native/{A,B}/...`：analyzer 自测正/负控输入。
- `tests/analyze_rat_receipts.py`：`--self-test`（内存/夹具正控 + 4 类负控）、`--offline`（实例记录/catalog 契约）、`--run <dir>`（原生后独立复算）。
- 无 wrapper：与 #90 一致，native 窗由 runner 直接调用，argv 全文写收据。
- 共享三文件（RealPlayProbe.cs / RealPlayProjectileInstanceArena.cs / run_real_play_probe.ps1）**只出 patch**，第二段等 sisyphus 给 W-SHARED 位次；第一段提交不含。
- 血量口径：#314 唯一规则（上限 100、掉血不补、只走 RequestFixtureHealth），收据写 `fixtureHealth=100/fixtureHealthNoRefill=true`。
- 边界：不改伤害/碰撞/权限/角色配置；不生成合成弹；不部署正式插件；`productAcceptance=false`、`issueClosureEligible=false`。

## 6. 原生窗口计划（2 窗，每窗 ≤30min）

- **窗 1（dialogue + burrow，鼠王单具）**：arena 内生成鼠王 → 显式 `GenericIntroDoer.TriggerSequence(player)` 走原生对白（驱动按原生输入 API 逐行推进）→ 对白收尾后真实伤害致死 → 观察钻地链。预计 3-5 min。
- **窗 2（mech-transition，鼠王+机甲同房 staged）**：arena 内先发现/生成鼠王与机甲（`AIActor.Spawn`，参照 tests/MetalGearRatLaserInstance.cs:2151），补房间控制器并等 `LateStart` 接线 → 真实伤害致死（跳过对白）→ 调原生 `OnTargetPitfallRoom` 观察导演链。预计 3-5 min。
- 真实跨房窗口：main 无通往鼠王巢穴的原生夹具路线（无 floor/room warp 参数，`tests/run_real_play_probe.ps1` param 面见 :1-33），**不承诺**；该项以 UNCOVERED 记录，若后续要补须另立票并先做路线夹具。
- 两窗均由 prometheus 执行、逐窗 GO/NORETRY；本 lane 不自行启动游戏/原生。

## 7. 离线门

- `python tests/analyze_rat_receipts.py --self-test`：pass→PASS；fail-dialogue / fail-burrow / fail-transition→FAIL_NATIVE；missing→INVALID。
- `--offline`：校验实例记录 schema/issue/script 路径与 catalog 三个 case/格集合/UNCOVERED 与发现文档一致。
- PS7 AST：新增文件无 .ps1（无 wrapper）；若加 wrapper 则用 `[System.Management.Automation.Language.Parser]::ParseFile` 过 AST。
- fixture JSON 契约：catalog/receipt.schema/selftest 收据逐份 json.loads + 字段核对。
- compile-only：申请 sisyphus 的 compile 槽，共享登记只在本 worktree 临时 apply，编完还原（`git checkout -- tests/RealPlayProbe.cs tests/RealPlayProjectileInstanceArena.cs tests/run_real_play_probe.ps1`）。
