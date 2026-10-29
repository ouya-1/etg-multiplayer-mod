# #368 小怪具名 VFX：通用通道与数据驱动夹具（2026-10-29）

#368 合并了 38 张「具名 VFX 触发 / 原生粒子与拖尾」小怪表现票。本轮按票面方案做了两件事：

- 产品：一条通用的「敌人具名 VFX」通道（0xD1，协议 144）。
- 验证：一个数据驱动的原生名单夹具。

同一个最终 DLL 跑了五轮原生（368h–368l），主机共转发 912 条，客机全部重放，零丢弃。结果如下：

- 清单 114 项具名 VFX：
  - 91 项双端配对。
  - 7 项经独立核验确认原生从不播放。
  - 9 个敌人没有具名 VFX 池（其中 5 个属 #182、#194）。
  - 7 项属于夹具无法生成的陷阱房变体。
- 38 张子票勾选 36 张，其中 #144、#177 按 N/A 勾选，原因是该族没有任何原生会播放的具名 VFX。
- #182、#194 的粒子和拖尾不在 NamedVFX 池里，按票面规则重开，单独跟踪。

## 身份

- 基线 main `89d7f896`，分支 `feat/368-enemy-named-vfx`。
- 代码提交的暂存补丁（`git diff --cached --binary`）：22 个文件，+4026/−7，sha256 `53ADCD53…`。
- 被测 DLL `5AB70335…`（`build/cand368e`），协议修订 144。代码提交 `7e4c617a` 的干净检出重新构建得到 `7CC0861F…`，与被测 DLL 逐字节比较只差三处，共 47 字节：PE 时间戳、MVID、`<PrivateImplementationDetails>` 类型名里的 GUID。两个文件的 MVID 各自等于本文件类型名里的 GUID。
- 五轮原生的公共条件：
  - 都用这个 DLL，种子 892748981。
  - runner `5CD394FC…`，wrapper `5576F1CF…`。
  - `-Floors 1 -Seconds 300`，只做测试加载（`-ProductPath`），正式插件不变。
- 夹具 `tests/RealPlayEnemyRoster.cs` 的身份：
  - 368k 轮 `3515D17E…`，368l 轮 `A66E4F7A…`。
  - 入库版本是 368l 版本加 4 处注释修正，没有代码变化。
  - 368h/i/j 三轮的夹具源码哈希没有单独留存：runner 的 source-hashes 随运行目录一起清理了。
  - 这三轮只用到名单前几列和 `dwell/steps`，另外 368j 用了旧语义的 `ghost`（只作用于主机玩家本身）。
- 名单文件的 sha256 与运行日志里 `ROSTER begin … sha256=` 一致，见 `tests/fixtures/enemy-roster/README.md`。

## 产品改动

新增 `src/EtgMultiplayerEnemyVfx.cs`（主机捕获与客机重放）与 `src/EtgMultiplayerEnemyVfxWire.cs`（0xD1 线上格式）。

- **主机是唯一来源。** 范围是联网非 Boss 敌人的根 AIAnimator 及其 ChildAnimator 链上的全部具名 VFX，分三种来源：
  - **行为、弹幕脚本、死亡控制器调用的 `PlayVfx/StopVfx`。**
    - Harmony prefix 用 `__state` 记下原始参数。原因是有挂点的池在原生里会改写空的 `sourceVelocity`（`decompiled/AIAnimator.cs:946-948`），postfix 读到的已经是改写后的值。
    - 记下参数后由 postfix 发出。
  - **动画帧事件。**
    - 转译器把 `tk2dSpriteAnimator.ProcessEvents/WarpClipToLocalTime` 里的这两种调用换成包装：主机据此标来源，客机在主机会转发的同一批副本上不调原生。
    - 原因：早期候选让客机副本自己触发帧事件，结果两端次数对不上（Met `fire_vfx` 主机 6 次、客机 2 次）。副本从剪辑中途起播会跳过前面帧的事件，循环次数也不同。
  - **死亡之后。**
    - 两端各有一张死亡表：线上 id → 正在演死亡的身体，8 秒，上限 256，满了先清过期再挤掉最旧的。
    - 主机在死亡清扫处登记，客机在 HandleEnemyRemove 开始死亡表现之前登记。
    - id 0 是有效 id，所以不借用把 0 当「无」的 #205 碎片映射。
- **判定两端共用 `EnemyVfxClassify`。** 以下都排除，且都计数：
  - Boss（`HasHealthBar`，与副本动画路径同一判据）。
  - 已有专用通道的名字：Mimic 的 `intro_shoot`，Cannonbalrog 的 `eyeflash/shoot_vfx`。
  - 动画器链上不存在的名字（`noName`，原生对这类调用本来就是空操作）。
- **线上格式。**
  - 12B 头、36B 记录、每包最多 32 条，Event/ReliableNoNagle。
  - 名字只传 FNV-1a 哈希，客机按副本自己的池名反查；撞名或查不到就不播。
  - flags bit0–3 是位置/法线/速度/相对偏移（只用于播放）。bit4–6 是 ChildAnimator 层数，三种 kind 都可带。bit7 保留。
- **客机。**
  - 待处理队列 1.5 秒，同 id 保序；溢出时丢掉该 id 的整条链，不留半截。
  - 每帧替副本修剪池：副本的 AIAnimator 关着，原生的 `RemoveDespawnedVfx` 不会跑。修前 368g 池存活数不一致 34/126，修后 368h 5/123。
  - 副本保留 `tk2dSpriteAttachPoint`。
- **其他接线。**
  - `EtgMultiplayerMod.cs`：分发、完整包判定、安装、每帧 tick、清场、两端死亡表登记。
  - 协议 143 → 144（`EtgMultiplayerProtocol.cs`，顺带补记 143 当时漏写的升版注释）。
  - `TransportPolicy` 增加 0xD1 行，`World.IsWorldPayload` 增加 0xD1。
  - `docs/current/DIAGNOSTIC_LOG_FETCH_PROMPT.md` 里的协议号同步改为 144。

## 夹具与工具

- **`tests/RealPlayEnemyRoster.cs`**
  - 设了 `ETGM_PROBE_ENEMY_ROSTER` 才启用。
  - 在第 1 层入口房间对每个名单条目依次：原生 `AIActor.Spawn` → 唤醒 → 停留 → 原生 `ApplyDamage` 击杀（方向是玩家→敌人，方向性死亡变体跟着敌人所在一侧）→ 清掉残留。
  - B 端只等 A 的完成标记。夹具不碰产品状态，证据只取产品自己的 `[enemy-vfx]` 追踪。
  - 已登记进 `run_real_play_probe.ps1`，由 `RealPlayFloorProgressionInstance.cs` 在第 1 层换层交换之后调用。
- **名单格式与五个选项**（`dwell/ghost/steps/nounseal/lane`）见 `tests/fixtures/enemy-roster/README.md`。其中三个选项是为补测加的：
  - `ghost`：368k 起覆盖所有玩家和跟随者。
  - `nounseal`：让 GrimReaper 在没封门的房间里活下来。
  - `lane`：给竖向冲撞找一条到墙的通道。
- **工具**
  - `tools/enemy_vfx_inventory.py`：逐字节重现 `vfx-inventory-368.json`。
  - `tools/enemy_vfx_analyze.py`：按 (id, kind, 名字, 主机毫秒) 配对主机 tx 与客机 replay，统计以下各项：
    - 延迟；
    - 相对目标的位置差 dRel；
    - 池存活数；
    - 帧事件让位；
    - 跳过原因；
    - 逐名单项的判定。
  - `tools/enemy_vfx_merge.py`：合并多轮结果，同一项取最强判定。

## 离线

由独立检查者对暂存补丁执行，结果都已通过：

- `build_and_run.ps1 -BuildOnly`：`BUILD-OK NOT-DEPLOYED`，0 个错误，73 条警告都不在新文件里。
- `tests/test_enemy_vfx_wire.ps1`：`ENEMY_VFX_WIRE PASS checks=73`，单包内层上限 1164 字节。
- `tests/test_protocol_revision_sync.ps1`：`REVISION_SYNC_OK revision=144 checks=9`。
- `tests/run_real_play_probe.ps1 -CompileOnly`（产品用 `cand368e`）：`COMPILE_OK`，137 个源文件，其中包括 `RealPlayEnemyRoster.cs`，0 个错误。

## 原生轮次

368h 起全部用最终 DLL `5AB70335…`。结果状态都是 `NATIVE_OBSERVED_REVIEW_REQUIRED`，这是该 harness 的正常结论，配对结论由分析脚本给出。

| 轮 | 名单（条目数） | 停留 | 主机 tx（帧事件/死亡后/子链） | 客机重放 | 丢弃 | 延迟 中位/p95/最大 ms | 要点 |
|---|---|---|---|---|---|---|---|
| 368h | `roster-368-full`（62） | 12 s | 184（81/3/2） | 184 | 0 | 16/16/32 | 基线；有挂点且带速度的记录 0/121 |
| 368i | `roster-368-cover`（35） | 20 s | 380（30/1/6） | 380 | 0 | 16/16/62 | 补测 1：带陪练与方位 |
| 368j | `roster-368-cover2`（18） | 逐条 | 209（17/0/0） | 209 | 0 | 15/16/78 | Kaliber 分两段受伤（96→64→32），`eye_vfx` 配对 |
| 368k | `roster-368-cover3`（8） | 逐条 | 65（12/0/0） | 65 | 0 | 16/16/16 | GrimReaper `nounseal` 后 `attack` 配对 |
| 368l | `roster-368-cover4`（6） | 14 s | 74（0/0/0） | 74 | 0 | 15/16/63 | `lane` 后三种立方体 `impact_up/down` 配对 |

延迟是同机两端的 `Environment.TickCount` 差，16 ms 是 Windows 计时粒度。

每轮还有两项计数：

- 客机「让位」帧事件数（`frame side=C … suppressed=1`）：368h 83，368i 24，368j 21，368k 12，368l 0。
- 客机自己调用原生的帧事件数：368h 6，368i 1，其余为 0。这几次都是动画器上不存在的名字，原生本来就是空操作。

最终 DLL 之前的几轮只用于发现问题，不计入结论：

- **368a/368s**：早期候选，只转发行为侧。
- **368f**：DLL `1DA173A1…`，`FAIL_NATIVE`。`MetalCubeGuy_TrapVersion` 离开陷阱房生成时，原生 `ZeldaChargeBehavior.Start` 抛出 `GetDirectionalAnimationLength` 空引用，探针整轮拒收。之后把这个变体移出名单。
- **368g**：DLL `2DEEBD61…`。暴露了两个问题，都已在最终 DLL 修掉：
  - postfix 读到被原生改写的参数：有挂点的记录 34/35 带上了挂点朝向速度；
  - 客机池存活数不一致。

### 补测里查清的三件事

- **竖向冲撞撞不到墙：入口起点那一列有障碍。**
  - 现象：368j/368k 里，从北面冲下的立方体每 1.0–1.3 秒冲一次，但一直停在玩家北面；从南面冲上的只冲一次，之后改成横向冲撞，并且横向能撞到墙。
  - 368k 把猎人的狗也设成不碰撞（它在玩家西南 0.3 格），现象不变。
  - 368l 的 `lane` 射线读出了原因：起点那一列上方 2.9 格是一个 `Candle` 刚体，玩家身旁还有远端玩家的目标代理 `EtgmTarget_slot1`。
  - 挪到 x=178.5/180.5 之后，上方 9.4 格、下方 9.9 格都直达墙，三种立方体 `impact_up/impact_down` 全部打出并配对。
- **GrimReaper 从不出招：它带 `KillOnRoomUnseal`。**
  - 它是增援兵，带原生 `KillOnRoomUnseal`。入口房间没封门，它播完 `spawn` 当帧就自杀。
  - 这能解释 368h–368j 的 `ROSTER-KILL dead=0`：对象已销毁，Unity 判空。
  - `nounseal` 在停留期间关掉这个组件，两次各打出 5 次 `attack` 帧事件，全部配对。
- **Cubulead 攻击了，但 `attack` 池从不播放。**
  - Cubulead 的攻击确实在打：368j 两次 40 秒停留期间，客机持续收到弹丸快照。
  - 但它的 `attack` 动画映射到 `attack_*_hot` 剪辑，这两个剪辑不带 eventVfx（见下文「原生从不播放」）。

## 逐票结论

合并口径：同一 DLL 五轮（368h–368l）里，同一项取最强的判定。各判定的含义：

- **配对**：主机 tx 与客机 replay 按 (id, kind, 名字, 主机毫秒) 一一对上，且客机没有自己调原生。
- **来源**：`behaviour` 是行为侧调用，`frame` 是动画帧事件，`dying` 是死亡后通过死亡表转发。

勾选规则：

- **✓**：该票有配对项，其余项都有核验过的原因。
- **N/A ✓**：该族没有任何原生会播放的具名 VFX，可以关闭，但不是配对证据。
- **重开**：转出本总表，单独跟踪。

| 子票 | 敌人 | 已配对（名字·来源·轮次） | 未配对与原因 | 勾选 |
|---|---|---|---|---|
| #122 矿工子弹 | BulletManMiner | BulletManMiner/dirt_poof·frame·368h；BulletManMiner/jump_poof·frame·368h | — | ✓ |
| #127 木乃伊子弹 | BulletMummy | BulletMummy/curse·behaviour·368h；BulletMummy/summon_target_floor·behaviour·368h | BulletMummy/curse_floor：原生从不播放：唯一来源是 Homing Curse Bullet（ShootBehavior.Vfx，UseVfx=true），它在 AttackBehaviorGroup 里 Probability=0，而组只挑 Probability>0 的子行为（decompiled/AttackBehaviorGroup.cs:79/91）；BulletMummy 没有运行期改概率的控制器（同组 curse/summon_target_floor 来自 Summon Zombullet，已配对） | ✓ |
| #128 魔法子弹 | BulletManMagic | BulletManMagic/attack·frame·368h；BulletManMagic/teleport_in·frame·368h | — | ✓ |
| #129 海盗子弹/霰弹 | BulletMan_Pirate、BulletShotgunMan_Pirate | BulletMan_Pirate/hat·frame·368h；BulletShotgunMan_Pirate/hat·frame·368h | — | ✓ |
| #130 骑士子弹 | BulletMan_Knight | BulletMan_Knight/die_vfx_left·frame·368i；BulletMan_Knight/die_vfx_right·frame·368h | — | ✓ |
| #136 怒书四色 | AngryBook、AngryBook_Blue、AngryBook_Green、AngryBook_Necronomicon | AngryBook/attack·frame·368h | AngryBook_Blue/attack：原生从不播放：attack 只作动画名出现（剪辑名、ShootBehavior.FireAnimation）；逐帧事件没有任何 eventVfx，四个 ShootBehavior 都是 UseVfx=false 且 VFX 字段为空（同族 AngryBook 的 attack 剪辑带 eventVfx=attack，已配对）；AngryBook_Green/attack：原生从不播放：同上；AngryBook_Necronomicon/attack：原生从不播放：同上 | ✓ |
| #139 Bullat/幽灵/霰弹/爆破变体 | Bullat、Bullat_Ghost、Bullat_Grenade、Bullat_Shotgun | Bullat/fire·frame·368h；Bullat_Ghost/fire·frame·368h；Bullat_Grenade/fire·frame·368h；Bullat_Shotgun/fire·frame·368h | — | ✓ |
| #143 Poopulon/Corn | Poopulon、PoopulonCorn | Poopulon/whirl_vfx·behaviour·368h | PoopulonCorn/(none)：没有具名 VFX 池，不属本通道 | ✓ |
| #144 Cubulon/Cubulead | Cubulead、Cubulon | — | Cubulead/attack：原生从不播放：AIAnimator 的 attack 动画映射到 attack_right_hot/attack_left_hot（这两个剪辑只有音效和 fire 事件），带 eventVfx=attack 的 attack_left/attack_right 剪辑没有动画映射或行为引用（AIAnimator.cs:1158-1165 只按 OtherAnimations 名字解析；Cubulead Slam 的 TellAnimation=attack）；Cubulon/(none)：没有具名 VFX 池，不属本通道 | N/A ✓ |
| #152 红/黑/鼠拟态 | Mimic_Black、Mimic_Rat、Mimic_Red | Mimic_Black/fire·behaviour·368h；Mimic_Red/fire·behaviour·368h | Mimic_Rat/(none)：没有具名 VFX 池，不属本通道 | ✓ |
| #155 基座拟态 | PedestalMimic | PedestalMimic/move_poof·frame·368h | — | ✓ |
| #158 GunNut | GunNut | GunNut/slam·frame·368h | — | ✓ |
| #160 Spectre GunNut | GunNut_Spectre | GunNut_Spectre/slam_east·frame·368i；GunNut_Spectre/slam_north·frame·368h；GunNut_Spectre/slam_south·frame·368h；GunNut_Spectre/slam_west·frame·368i | — | ✓ |
| #162 GrimReaper | GrimReaper | GrimReaper/attack·frame·368k；GrimReaper/portal·frame·368h | — | ✓ |
| #163 CursedReaper | CursedReaper | CursedReaper/hole·frame·368i；CursedReaper/muzzleflash·behaviour·368h；CursedReaper/smoke·frame·368h | — | ✓ |
| #169 Killithid | Killithid | Killithid/magic·behaviour·368h | — | ✓ |
| #170 蓝/黄枪巫 | WizardBlue、WizardYellow | WizardBlue/charge·behaviour·368h；WizardBlue/teleport_in·frame·368h；WizardBlue/teleport_out·frame·368h；WizardYellow/charge·behaviour·368h；WizardYellow/teleport_in·frame·368i；WizardYellow/teleport_out·frame·368i | — | ✓ |
| #171 红枪巫 | WizardRed | WizardRed/cast·behaviour·368h；WizardRed/teleport_in·frame·368h；WizardRed/teleport_out·frame·368h | — | ✓ |
| #172 紫枪巫 | WizardPurple | WizardPurple/fire·behaviour·368h；WizardPurple/slam·frame·368h | — | ✓ |
| #173 LeadWizard 双色/Jamerlengo/Jamromancer | Jamerlengo、Jamromancer、LeadWizard、LeadWizard_Blue | Jamerlengo/magic·behaviour·368i；Jamromancer/magic·behaviour·368i；LeadWizard/magic·behaviour·368i；LeadWizard_Blue/magic·behaviour·368i | — | ✓ |
| #174 Necromancer | Necromancer | Necromancer/magic·behaviour·368i；Necromancer/summon·behaviour·368i | — | ✓ |
| #177 Kaliber Cultist | Cultist_Kaliber | — | Cultist_Kaliber/magic：原生从不播放：根动画库没有 eventVfx，唯一的 ShootBehavior 是 UseVfx=false 且 VFX 字段为空，反编译代码里没有 "magic" 字面量；子动画器 vfx 的剪辑库未被抽取，但它的帧事件只落在子动画器上，而子动画器没有 magic 池 | N/A ✓ |
| #178 Kaliber | Kaliber | Kaliber/bottom_die·behaviour·368h；Kaliber/eye_pound_vfx·behaviour·368h；Kaliber/eye_vfx·behaviour+frame·368j | — | ✓ |
| #179 LeadMaiden/Fridge | LeadMaiden、LeadMaiden_Fridge | LeadMaiden/attack·behaviour·368h；LeadMaiden/move_vfx·frame·368h；LeadMaiden_Fridge/attack·behaviour·368h；LeadMaiden_Fridge/move_vfx·frame·368h | — | ✓ |
| #180 ShotgunCreecher | ShotgunCreecher | ShotgunCreecher/attack·frame·368h | — | ✓ |
| #181 大小蘑菇 | MushroomGuy_Giant、MushroomGuy_Small | MushroomGuy_Giant/slam·frame·368h | MushroomGuy_Small/(none)：没有具名 VFX 池，不属本通道 | ✓ |
| #182 PowderSkull/Black/Head | PowderSkull、PowderSkull_Black、PowderSkull_Head | — | PowderSkull/(none)：没有具名 VFX 池：粒子/拖尾不在 NamedVFX 预制体内，按总表规则保留专用管线，重开 #182 单独跟踪；PowderSkull_Black/(none)：同上；PowderSkull_Head/(none)：同上 | 重开 |
| #184 Shelleton | Shelleton | Shelleton/death·frame+dying·368h；Shelleton/shell_suck·frame·368h | — | ✓ |
| #187 Revolvenant | Revolvenant | Revolvenant/attack_left_vfx·frame·368h；Revolvenant/attack_right_vfx·frame·368i | — | ✓ |
| #190 Met | Met | Met/fire_vfx·frame·368h | — | ✓ |
| #194 Dynamite/DynaM80 | DynaM80_Guy、DynamiteGuy | — | DynaM80_Guy/(none)：同上；DynamiteGuy/(none)：没有具名 VFX 池：粒子/拖尾不在 NamedVFX 预制体内，按总表规则保留专用管线，重开 #194 单独跟踪 | 重开 |
| #195 Bombshee | Bombshee | Bombshee/bullet_vfx·behaviour·368h；Bombshee/screech·behaviour·368i | — | ✓ |
| #198 冰/肉/金属立方体 | FleshCubeGuy、IceCubeGuy、MetalCubeGuy、MetalCubeGuy_TrapVersion | FleshCubeGuy/impact_down·behaviour·368l；FleshCubeGuy/impact_left·behaviour·368j；FleshCubeGuy/impact_right·behaviour·368j；FleshCubeGuy/impact_up·behaviour·368l；FleshCubeGuy/trail_left·behaviour·368i；FleshCubeGuy/trail_right·behaviour·368i；FleshCubeGuy/trail_up·behaviour·368i；IceCubeGuy/impact_down·behaviour·368l；IceCubeGuy/impact_left·behaviour·368j；IceCubeGuy/impact_right·behaviour·368j；IceCubeGuy/impact_up·behaviour·368l；IceCubeGuy/trail_left·behaviour·368i；IceCubeGuy/trail_right·behaviour·368i；IceCubeGuy/trail_up·behaviour·368i；MetalCubeGuy/impact_down·behaviour·368l；MetalCubeGuy/impact_left·behaviour·368j；MetalCubeGuy/impact_right·behaviour·368j；MetalCubeGuy/impact_up·behaviour·368l；MetalCubeGuy/trail_left·behaviour·368i；MetalCubeGuy/trail_right·behaviour·368i；MetalCubeGuy/trail_up·behaviour·368i | MetalCubeGuy_TrapVersion/impact_down、impact_left、impact_right、impact_up、trail_left、trail_right、trail_up：夹具不生成：离开陷阱房时原生 ZeldaChargeBehavior.Start 抛空引用，探针整轮拒收（native-368f）；与 MetalCubeGuy 同一行为、同名池 | ✓ |
| #200 HellFace | HellFace | HellFace/attack·behaviour·368h；HellFace/death·frame+dying·368h | — | ✓ |
| #201 钥匙/Chance 子弹 | ChanceBulletMan、KeybulletMan | ChanceBulletMan/death·frame+dying·368i；KeybulletMan/death·frame·368h | — | ✓ |
| #206 Cylinder 双色 | Cylinder、Cylinder_Red | Cylinder/attack_vfx·behaviour+frame·368h | Cylinder_Red/attack_red_vfx：原生从不播放：attack_grey/attack_red 剪辑帧事件与 ShootBehavior.Vfx 都写 attack_vfx（FireVfx 写 beam_impact），Cylinder_Red 只有 attack_red_vfx 一个池、没有子动画器，PlayVfx 按名字精确匹配，两端都是空操作（主机钩子实测 attack_vfx/beam_impact 全部 skip noName，attack_red_vfx 零次） | ✓ |
| #209 Musketball | Musketball_Man | Musketball_Man/launch_vfx·frame·368h | — | ✓ |
| #210 Terminator 杂兵 | BossFinalRobot_Terminator | BossFinalRobot_Terminator/spawn_poof·behaviour+dying·368h | — | ✓ |

`MetalCubeGuy_TrapVersion` 的 7 项按 #198 关闭条件属于「矩阵其余格」，不阻断关闭。它与 MetalCubeGuy 用同一个行为、同名的池，但本轮没有原生证据（见上文 368f）。

## 原生从不播放 / 没有具名池（独立核验）

每条都由一个独立的静态核验者对照两份材料尝试反驳：一是 2026-10-16 资源抽取行（原样格式化放在本地 `build/goal-20261029/verify/`），二是反编译源码。下面是结论。

| 项 | 原因 | 核验 |
|---|---|---|
| BulletMummy `curse_floor` | 唯一来源是 Homing Curse Bullet（`ShootBehavior.Vfx`，`UseVfx=true`），它在 AttackBehaviorGroup 里 Probability=0；组只挑 Probability>0 的项（`AttackBehaviorGroup.cs:77-93`） | 确认。两处补充核验也都确认：`BehaviorSpeculator.ProcessAttacks` 只改冷却、不调子项的 Update；`CrazedController` 不在该敌人身上，也从不被运行期添加。改 Probability 的 9 个写入者都碰不到这一项 |
| Cubulead `attack` | `attack` 动画（TwoWayHorizontal）映射到 `attack_right_hot/attack_left_hot`，只有音效与 fire 事件；带 `eventVfx=attack` 的 `attack_left/right` 剪辑没有任何映射或行为引用（`DirectionalAnimation.cs:367-374` 只在名字为空时才用前缀） | 确认（静态）。另有运行时佐证：4 次生成、共停留 112 秒，主机钩子在它身上零调用，而停留期间客机一直收到弹丸快照 |
| AngryBook_Blue / Green / Necronomicon `attack` | `attack` 只作动画名出现；所有帧都没有 eventVfx；4 个 ShootBehavior 都是 `UseVfx=false` | 从书本身出发的路径全部确认。跨对象调用点逐个核过：6 处是固定名字或作用于自身动画器；`ZeldaChargeBehavior` 的两处只作用于自身，而这 7 个敌人都不带该组件。另外 4 类行为在 Cultist_Kaliber 那份核验里已确认只作用于自身动画器 |
| Cylinder_Red `attack_red_vfx` | 帧事件与 `ShootBehavior.Vfx` 都写 `attack_vfx`（`FireVfx` 写 `beam_impact`）；Cylinder_Red 只有 `attack_red_vfx` 这一个池，按名字精确匹配（`AIAnimator.cs:936`） | 确认。运行时：主机钩子记到 `attack_vfx/beam_impact` 全部 skip noName，`attack_red_vfx` 零次 |
| Cultist_Kaliber `magic` | 根动画库没有 eventVfx；ShootBehavior `UseVfx=false`；反编译代码里没有 `"magic"` 字面量 | 确认。子动画器 `vfx` 的剪辑库没被抽取，但它的帧事件只落在子动画器上，而子动画器没有 `magic` 池 |
| PowderSkull / _Black / _Head、DynamiteGuy、DynaM80_Guy | 所有 AIAnimator（含 Dynamite 的嵌套 `/vfx`）`OtherVFX` 都为空，ChildAnimator 都为空 | 5/5 确认没有具名池。效果来源：PowderSkull 是 `vfx_particles` 粒子系统 + `PowderSkullParticleController`；Dynamite 是 `/spark` 的 `SimpleSparksDoer` + `ExplodeOnDeath` 预制体。PowderSkull_Head 的抽取行里没有粒子组件，来源未证实 |

## 边界

- **相对位置差 dRel。** 多数配对接近 0。两处偏大：
  - GunNut_Spectre：中位 0.31、最大 0.71。客机根动画相位与主机不同。
  - Revolvenant：子动画器挂点在客机上没跟上，dRel 1.67。属于 #369（子动画器通道）。
  - 两处 VFX 都挂在客机自己的挂点上，偏差来自挂点本身。
- **池存活数。** LeadMaiden/Fridge 偶有不一致，发生在剪辑边界上，原因是两端回收时机不同。
- **Boss 不在本通道。** Meduzi、Cannonbalrog 的专用转发保留原样。票面方案里「把它们收编为通用通道的使用者」本轮没有做，因为 Boss 的入场与阶段时序由 Boss 通道自己管，转给 #332/#318。
- **#182、#194 只做了核实。** 粒子与拖尾不在 NamedVFX 池里，按票面规则保留专用管线。现有专用管线只有 Mine Flayer/Cannonbalrog/Demon Wall 三条，这两族都还没有，所以重开单独跟踪。
- **静态核验的范围。** 只覆盖反编译树与抽取行。抽取是否完整、反编译树是否覆盖全部程序集，核验者都标了「未查」。
- **范围外观察。** 368k 客机出现 3 行 `Goop op apply fault: opId=2690/2697 def=0 kind=13 (TargetInvocationException…)`，kind 13 是 `OpIgniteCell`。这属于 Goop 组（#9），原始日志已按规则清理，只留这一行文字。

## 核验

- **产品改动（静态，各自独立）**
  - V1：反驳成立。当时的主机借用 #205 碎片映射登记死亡，而 id 0 会被当成「无」，满 512 条就整表清空。改为两端各一张死亡表，并共用判定函数。
  - V2：确认两处问题：溢出时只丢单条会留下半截链；postfix 读到被改写的参数。两处都已修。运行时佐证：368g 有挂点的记录 34/35 带改写速度，368h 为 0/121。
  - V3：没找到反例。它记下的边界情况：同伴退场窗口、两端到期起点不同、没有握手、嵌套根动画器（理论上存在）。
- **原生从不播放 / 没有具名池**：6 份核验加 2 份补充核验，结论见上表。
- **执行检查（独立检查者，针对暂存候选）**：对暂存补丁 `53ADCD53…` 跑了构建、逐字节比较、两项离线测试和探针编译，全部通过。
  - 跑前跑后补丁哈希不变。探针编译前后，工作区里 `.git`、`build` 以外的 3461 个文件清单也不变。
  - 代码提交后，又在提交 `7e4c617a` 的干净检出里重新构建了一次：检出状态为空，`HEAD~1..HEAD` 的补丁哈希等于上面的暂存补丁。干净检出没有被忽略的 `build\` 目录，第一次构建在写响应文件时失败（exit 1）；补建空目录后重跑，`BUILD-OK`，得到 `7CC0861F…`，与被测 DLL 同样只差那三处。
  - 读数见同名 JSON 的 `checker` 段。
  - 探针的「改动文件」清单只比较提交，候选还没提交时这份清单为空，所以是否纳入以源文件清单为准。`checked=136` 与 `sources=137` 相差 1，原因没有查明。
  - 第一次探针编译把输出目录放在了工作区 `build` 之外，被脚本拒绝；改到 `build/probe-compile-368` 后重跑通过。
  - DLL 身份经三次独立核验。第一次确认了比较结果、MVID 与类型名 GUID 的对应和比较脚本的分类，构建退出码与构建前的补丁哈希超出了它的文件预算；第二次确认了构建退出码、DLL 写入落在构建时间窗内、构建前后暂存补丁一致，未跟踪文件与 HEAD 不在它的证据里；第三次针对干净检出重建，结论为确认。被测 DLL 就是各轮原生回执记录的 `5AB70335…`。

## 清理

#368 各轮原生输出都在跑完后立即删除。删除前核对了绝对路径、没有重解析点、没有 EtG 进程。下表是各批回收的字节数：

| 批次 | 字节 |
|---|---|
| native-368a | 537,251,670 |
| native-368s | 81,661,105 |
| native-368f/g、cand368c/d、四个日志 | 407,199,896 |
| native-368h（含日志） | 212,156,646 |
| native-368i | 195,729,962 |
| native-368j | 172,375,267 |
| native-368k | 106,610,758 |
| native-368l | 93,242,733 |
| **合计** | **1,806,228,037** |

保留的东西：

- `build/goal-20261029`（约 2.6 MB）：各轮的 `[enemy-vfx]` 摘行、`ROSTER` 行、配对结果与回执，`verify/` 下的抽取行，以及分析脚本。这些是 #369–#371 复用夹具时的对照基线。
- `etgm-368/build`（9,332,236 B）：被测 DLL `cand368e` 与离线测试产物。合并后删除。
- 矩阵 `docs/current/enemy-presentation-discovery-20261016-matrix.json`（约 21 MB）：仍在主检出目录，未入库；`tools/enemy_vfx_inventory.py` 需要它。
