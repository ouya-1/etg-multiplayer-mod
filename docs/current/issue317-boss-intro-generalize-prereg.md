# #317 客机 Boss 入场回放素材通道：Gull-only → 全 Boss（PREREG，epoch 1）

票面：Gitea #317 —— 把「客机 Boss 入场回放素材通道」从 Gull-only 泛化为全 Boss。
写者：`hephaestus-317-a1`（单写入者）；worktree `.claude/worktrees/317-a1`，branch `wt/317-a1`。
本文件是**唯一** PREREG/收据文档（六项身份、编译门原始输出、逐 Boss 覆盖表、UNCOVERED、失败码、收单自评全部写在这里；不另建 receipt 文件）。

## 0. 基线与范围

- **base（固定，本 lane 创建时）** = `9897d2909f056c4a0c2b2576d6642ada5e865b8e` = 当时的 `main`。
- 本 lane 期间 `main` 前进到 `e999d69fc3daf09c47affc35dfe161a432cd57f5`（#85 tests/docs，无 src 改动）；**本 lane 不 rebase、不移动 base**，
  patch 一律用 `git merge-base main HEAD`（= 上述 base）计算，符合 sisyphus「patchHash 用固定 base」纪律。
- 范围：**只动客机侧绘制与发送侧素材采集**。不改主机入场行为/血量/子弹/演出时序；不改楼层/房间；不 `AIActor.Spawn`；不传送。
- 产品写域：仅 `src/EtgMultiplayerBosses.cs`（热文件；最小改动、每处写理由、不重排/不重命名既有成员）。
- 测试写域：`tests/BossIntroReplaySelectionTests.cs`（新）、`tests/test_boss_intro_replay_selection.ps1`（新）。
- 构建/门：只读或可删的 `build/` 产物 + 游戏根同级 detached gate worktree `..\etgm-317-gate`（跑完 `git worktree remove --force` + `prune`）。
- 本 lane **不启动 EtG**；原生窗只由 prometheus 在 GO 下执行。

## 1. 已定案事实（base 代码锚点；不重新论证）

| 事实 | 锚点（base `src/EtgMultiplayerBosses.cs`） |
| --- | --- |
| flags bit3 只在 `gull != null` 时置位 | `:199-200` `\| (gull != null ? 8 : 0)` |
| 入场素材三字段只在 Gull 专属块内填 | `:223-237` `if (gull != null && gull.gullAnimator != null) { … introSprite/introPosition/introHeight … bit4/bit5 … }` |
| 客机绘制要求 bit0+bit3 | `:599` `if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }` |
| 影子在这条早退之前 | `:583-597`（不受本票改动影响） |
| Meduzi 专属通道 | `:598` 调 `:874-902` `TryStartClientMeduziIntro`（门槛 `MeduziIntroDoer`） |
| Gull 羽毛相位 | `:800-808` `TrackGullFeatherPhase`（`flags & 9`） |
| 肖像相位用 bit3 区分 Gull | `:556` `int portraitPhase = (running.flags & 8) != 0 ? 12 : 3;` |
| 收包校验 | `:311-333`（`introSprite < 0 || gunSprite < 0` 现在会拒整包） |
| 帧结构/线长 | `BossFrame` `:92-122`；`BossRecordSize=104` `:14`；opcode `0x70` `:13` |

结论（票面已定案）：除 GatlingGull（通用通道）与 Gorgun(=Meduzi)（专属 clip 通道）外，其它 Boss 的客机入场
**没有可回放精灵素材**，这是十几张 Boss 票无法收单的结构性原因。

## 2. 改动设计（`src/EtgMultiplayerBosses.cs` 内最小改动点）

### 2.1 纯函数（无 Unity 类型；离线可测）

在 `BossFrame` 之后新增（不重排既有成员）：

1. `private struct BossIntroMaterialSelection`
   字段：`bool active; bool recordMissing; int introSprite; float x; float y; float z; float introHeight; bool visible; int gunSprite; byte flags;`
2. `private static BossIntroMaterialSelection SelectBossIntroMaterial(bool running, bool dedicatedChannel,
   bool spriteAvailable, int spriteId, float x, float y, float z, float height, bool spriteVisible,
   bool accessoryConfirmed, int accessorySpriteId, bool accessoryVisible)`
   契约：
   - `running == false` → `active=false, recordMissing=false, introSprite=-1, gunSprite=-1, flags=0`（不是入场，不记录）。
   - `dedicatedChannel == true` → 同上（Gull/Meduzi 专属通道拥有素材，通用通道不抢）。
   - `running && !dedicated && !spriteAvailable` → `active=false, **recordMissing=true**`，`introSprite=-1, gunSprite=-1`
     （负控：缺素材必须显式记录，不是静默跳过、不是只发 -1 不记）。
   - `running && !dedicated && spriteAvailable` → `active=true, introSprite=spriteId, x/y/z/height=输入, visible=输入`；
     `flags |= 8`（bit3=有素材）、`visible` 时 `flags |= 16`（bit4=素材可见）。
   - 只有 `accessoryConfirmed && accessoryVisible` 才 `gunSprite=accessorySpriteId` 且 `flags |= 32`；
     否则 `gunSprite=-1`（**禁止**用 Gull animator/装备枪冒充）。
3. `private struct BossIntroDrawState` + `private static BossIntroDrawState SelectBossIntroDrawState(byte flags)`
   契约：`draw = bit0 && bit3`；`recordMissing = bit0 && !bit3`（收尾的 Gull 帧 bit3=1/bit0=0 ⇒ 不画、不记录）。
4. `private static bool BossIntroFieldsValid(byte flags, int introSprite, int gunSprite)`
   契约（sisyphus 2026-10-25 裁定的精确组合，方案 B + Gull legacy 白名单）：
   - ① `bit0=1 ∧ bit3=1 ⇒ introSprite >= 0`（Gull 收尾 bit0=0/bit3=1 豁免）；
   - ② `bit5=1 ⇒ gunSprite >= 0`；
   - ③ `bit3=0 ⇒ introSprite ∈ {-1, 0}`（-1 = 通用「无素材」；0 = Gull legacy 默认值）；
   - ④ `bit5=0 ⇒ gunSprite ∈ {-1, 0}`（同上）；
   - ③④ 拒绝 `> 0` 的「没置位却带真值」；任何 `< -1` 的值均非法。

以上三个纯函数 + 两个纯结构只收发 `bool/int/float/byte`，**不引用任何 Unity 类型**；离线单测直接抽取编译。

### 2.2 flags 位语义（wire 不变长：仍 104B/记录、仍 0x70、ProtocolRevision 不升）

| 位 | 旧语义 | 新语义 |
| --- | --- | --- |
| bit0 (1) | 主机入场 running | 不变 |
| bit1 (2) | 血条在画 | 不变 |
| bit2 (4) | 本体 renderer enabled | 不变 |
| bit3 (8) | **是 Gull**（component 存在即置位） | **本帧有可回放的入场精灵素材**：Gull 帧＝专属通道素材（入场期 `gullAnimator`，其余时间 Gull 本体 sprite）；非 Gull/非 Meduzi 入场期＝`actor.sprite` 素材 |
| bit4 (16) | Gull 素材 renderer enabled | 入场素材可见（非 Gull＝`actor.sprite.renderer.enabled`；Gull 专属块原样） |
| bit5 (32) | Gull 枪可见 | 附属 sprite 已确证且可见（非 Gull 恒 0，gunSprite=-1） |
| bit6 (64) | 影子可见 | 不变 |

**Gull 兼容关键**：Gull 的 bit3 仍由 `:199-200` 的 `(gull != null ? 8 : 0)` 原样产生（该行不改），因此
Gull 收尾帧 `phase=14`（`GatlingGullIntroDoer.m_currentPhase` 上限 14，`:400/:568-571`）继续通过 `:329` 的
`phase > ((flags & 8) != 0 ? 14 : 6)` 校验；**不这样做会让 Gull 收尾后的整包被拒、血条/帧同步全断**。

**E3 已撤销（sisyphus 2026-10-25 裁定方案 B）**：Gull 专属块 / Meduzi 方法**代码一个字节都不改**，专属块实际填写的字段值也不变；
只在接收侧把 `bit3 ⇒ introSprite>=0` 限定为 `bit0=1 && bit3=1`。Gull 收尾帧（`bit0=0/bit3=1/introSprite=-1`）
继续被接受；bit3 的语义仍是「本帧有可回放素材」，Gull 在入场期由专属块填素材、收尾期由 `bit0=0` 豁免。

**E1b（Gull legacy 还原，sisyphus 2026-10-25 复核要求）**：E1 的 -1 初始化之后，在 Gull 专属块**之后**加 4 行：
`if (gull != null) { if (frame.introSprite < 0) frame.introSprite = 0; if (frame.gunSprite < 0) frame.gunSprite = 0; }`。
理由：专属块只在 `gullAnimator != null` 时覆盖 intro 三字段、只在 bit5 置位时覆盖 gunSprite；专属块**未填**的字段
必须回到 base 默认 0，这样 **Gull 帧的 wire 与 base 完全一致**（零差异，Gull 回归基线可直接前后对比）。
通用帧仍用 -1 表达「无素材」；接收侧规则③④允许未置位时取 `{-1, 0}`（见 §2.1）。E1b 在冻结块之外，冻结块仍 0 字节改动。

### 2.3 发送侧（`BroadcastBossState`，10Hz）

- **E1**：`BossFrame frame = new BossFrame();` 之后初始化 `frame.introSprite = -1; frame.gunSprite = -1;`
  理由：通用帧用 -1 表达「本帧没有素材」；旧默认 0 会与 Gull legacy 混淆。
- **E1b**：Gull 专属块之后加 Gull-only legacy 还原（`gull != null` 时把 `< 0` 的两字段恢复 0），
  使 Gull 帧 wire 与 base 逐字节一致。理由：Lead 硬要求 Gull/Meduzi 既有专属路径逐字节保持；
  Gull 收据要靠前后对比做回归基线，不能多出 0→-1 的差异。
- **E2**：Gull 专属块（`:223-237`）**字节不动**；其后新增通用块：
  `if (running && gull == null && actor.GetComponent<MeduziIntroDoer>() == null) { … SelectBossIntroMaterial(true, false, actor.sprite != null, actor.sprite.spriteId, actor.sprite.transform.position.x/y/z, actor.sprite.HeightOffGround, actor.sprite.renderer.enabled, false, -1, false); frame.flags |= sel.flags; frame.introSprite/pos/height/gunSprite = sel…; }`
  理由：用**该 Boss 自己的** `actor.sprite` 采样；Gull/Meduzi 被显式排除；`accessoryConfirmed=false` ⇒ 非 Gull 不发枪。
- **E3（不做，sisyphus 裁定方案 B）**：不引入 Gull 兜底填充。Gull 专属块未填素材的帧保持 wire 原值（`introSprite=0`），
  由接收侧规则 `bit0=1 && bit3=1 ⇒ introSprite>=0` 豁免；这样 Gull/Meduzi 的发送字节不变，改动只发生在接收侧校验。
- **E4**：新增主机侧有界日志/计数：首次为某 id 发通用素材时打一条 `BOSS-INTRO-MATERIAL id= sprite= phase= flags=`
  （每进程每 id 最多 1 条）；收据字段 `[diag] introMat:<frames>/<bosses>`。理由：逐 Boss 覆盖与原生窗对齐需要可核对的收据。
- **E5**：`BossAnimSample`（`:737-793`）在 Gull 兜底块之后补一行：`if (introSprite == null && (frame.flags & 8) != 0 && actor.sprite != null) introSprite = actor.sprite;`
  理由：主机侧同窗口 `introSpr/introOn` 不再恒 -1，窗口收据能与客机同字段对比（只读诊断，不改行为）。

### 2.4 接收侧（`HandleBossState`）

- **E6**：把 `:333` 的 `frame.introSprite < 0 || frame.gunSprite < 0` 换成 `!BossIntroFieldsValid(frame.flags, frame.introSprite, frame.gunSprite)`。
  判据（sisyphus 裁定的精确组合）：
  ① `bit0=1 && bit3=1 ⇒ introSprite>=0`；② `bit5=1 ⇒ gunSprite>=0`；③ `bit3=0 ⇒ introSprite ∈ {-1,0}`；④ `bit5=0 ⇒ gunSprite ∈ {-1,0}`；
  ⑤ 其余既有校验（`flags & ~127`、phase 上限、血量、zoom、shadowSprite、重复 id）**全不动**。
  违规单独计 `bossRxIntroInvalid++` 并显式打 `BOSS-RX-REJECT INVALID(boss-intro-frame) id= flags= phase= introSprite= gunSprite=`
  （有界 8 条；收据 `[diag] introBad:<n>`）。理由：允许无素材帧的 -1；负控要求拒收可见、不静默、不崩。

### 2.5 客机绘制（`DrawBossIntroActors` + `TickBossSync`）

- **E7**：`DrawBossIntroActors` 在 `TryStartClientMeduziIntro` 之后：
  `BossIntroDrawState drawState = SelectBossIntroDrawState(frame.flags); if (!drawState.draw) { if (drawState.recordMissing) RecordBossIntroMaterialMissing(frame, actor); DestroyBossIntroActors(frame.id); return; }`
  理由：去掉 Gull 专属前置条件，改为 bit0+bit3；无素材显式记录。
  `RecordBossIntroMaterialMissing`：每 id 每次入场最多 1 条日志 `BOSS-INTRO-NOMAT id= flags= phase= reason=…`
  + 收据 `introNoMat:<frames>/<bosses>`；`BeginClientBossIntro` 重置去重集合，`ClearBossState` 清理。
- **E8**：肖像相位改 `runningGull = actor.GetComponent<GatlingGullIntroDoer>() != null`，`portraitPhase = runningGull ? 12 : 3`（`:556`）。
  理由：bit3 语义变化后，非 Gull 入场期也会置 bit3；若继续用 bit3 判断，非 Gull 的 portraitPhase 会从 3 抬到 12、Boss 肖像永不弹（回归）。
  Gull 行为不变（Gull component 存在 ⇒ 12），非 Gull 行为不变（⇒ 3）。

### 2.6 明确**不动**的代码（字节级冻结，离线用源码块 SHA256 钉住）

| 冻结块 | base 位置 | base 源码块 SHA256（LF 归一化；离线测试硬断言） |
| --- | --- | --- |
| Gull 素材块 | `:223-237` | `561FFD6BE142C8E200FD66F5F1EC649B7B7470E41E2D56AB436353BB3A55997F`（822 B） |
| Meduzi 方法 `TryStartClientMeduziIntro` | `:874-902` | `9C7AFC258D1E18163725EDBC793D1D9445666330FB74100DD391F6919AF2C2D7`（1267 B） |
| `TrackGullFeatherPhase` | `:800-808` | `D9CCC89B47F1F03BEC3BFAB9BF5850D23B33EA31016E5FA6F475001BE5EEE925`（482 B） |
| Gull bit3 置位项 `\| (gull != null ? 8 : 0)` | `:200` | `20D103AB5B0714A981486E8F4B2DBFC09C2292EDCE263093768304C760DE20FC` |

> 风险 A（sisyphus 已接受，不重构）：bit3 语义变化后 `TrackGullFeatherPhase(flags & 9)` 会对非 Gull 入场帧暂时成立；
> `GenericIntroDoer` 相位上限 5/6，永不触发 `GullFeatherPhase=11`，故无行为影响。该函数字节不动。
>
> **改动后复测**：上表四块的 SHA256 与字节数仍与 base 完全一致（离线测试硬断言；原始输出见 §8.1 的 `frozen ...` 行）。

## 3. 允许路径 / write_files / watch_files

### 3.1 允许路径

- 只读：`decompiled/**`（本地，不入库）、`src/**`（除写域）、`tests/**`（除写域）、`docs/current/**`、游戏 `EtG_Data/Managed/**` 引用、`BepInEx/core/**`。
- 可写（全部绝对路径）：
  - `.claude/worktrees/317-a1/src/EtgMultiplayerBosses.cs`
  - `.claude/worktrees/317-a1/tests/BossIntroReplaySelectionTests.cs`（新）
  - `.claude/worktrees/317-a1/tests/test_boss_intro_replay_selection.ps1`（新）
  - `.claude/worktrees/317-a1/docs/current/issue317-boss-intro-generalize-prereg.md`（本文件）
  - `.claude/worktrees/317-a1/build/**`（本 lane 编译/门产物，gitignored）
  - `<游戏根>\etgm-317-gate`（detached gate worktree；构建后 `git worktree remove --force` + `git worktree prune`）
- 可运行：离线 `csc.exe`（v4.0.30319，`-langversion:5`）、PowerShell 7、`git` 只读/commit/worktree 命令、`build_and_run.ps1 -BuildOnly`。
- **不可**：启动 EtG、部署插件、push、改 Gitea、改别的 lane、写主树、rebase/reset 别人的工作。

### 3.2 write_files（sisyphus 已批准）

1. `src/EtgMultiplayerBosses.cs` —— 唯一产品码，改动点 E1/E2/E4–E8（E3 已按裁定撤销，§2）。
2. `tests/BossIntroReplaySelectionTests.cs` —— 新；纯函数正/负控（无 Unity 类型）。
3. `tests/test_boss_intro_replay_selection.ps1` —— 新；抽取产品纯函数 + 冻结块哈希静态断言 + 变异负控。
4. `docs/current/issue317-boss-intro-generalize-prereg.md` —— 本文件（唯一 PREREG/收据）。

### 3.3 watch_files（只读观察，被改动即报 sisyphus 并停手）

`src/EtgMultiplayerBlobulordPresentation.cs`（Harmony postfix 依赖 `DrawBossIntroActors` 名称/签名）、
`src/EtgMultiplayerRocketSync.cs`（`CreateRocketSprite` 签名）、`src/EtgMultiplayerEnemyVisuals.cs`（影子/本体绘制次序）、
`src/EtgMultiplayerGullIntroPresentation.cs`（Gull 表现）、`src/EtgMultiplayerBossChildren.cs`（0xAD 子件通道）、
`src/EtgMultiplayerOldKingPresentation.cs`（旧王死亡表现）、`tests/run_real_play_probe.ps1`（共享 runner，**未批准不改**）、
`tests/fixtures/boss-presentation-{gorgun,ammoconda,beholster,bulletking,gull}-room/**`（五夹具，**不改**）、
`build_and_run.ps1`（模型构建入口，不改）。

## 4. 验收映射（票面 → 检查）

| 票面条目 | 产品改动 | 检查方式 | 失败码 |
| --- | --- | --- | --- |
| 1) 入场期用该 Boss 自己的 `actor.sprite` 取 spriteId/世界坐标/HeightOffGround；枪不确证则 -1，禁止 Gull animator 冒充 | E2（通用块）+ 纯函数 A | 离线单测（有/无 sprite、有/无 accessory）；静态断言 Gull animator 只出现在冻结块；原生窗 `BOSS-ANIM fIntroSpr>=0` 且 `introSpr` 客机同帧匹配（非 Gull） | `INVALID(unit:material-selection)` / `INVALID(pin:gull-block-changed)` |
| 2) bit3 语义改为「有素材」；Gull/Meduzi 专属路径保持 | E6 + §2.6 冻结（不做 E3；Gull 发送字节不变） | 单测 bit3 语义；四个冻结块 SHA256+bytes；`bit0=0/bit3=1/introSprite=-1`（Gull 收尾典型值）必须被接受（单测 `BossIntroFieldsValid`） | `INVALID(pin:*)` / `INVALID(wire:bit3-intro-contract)` |
| 3) 客机去掉 Gull 前置，改为 bit0+bit3；无素材显式记录（日志+收据字段） | E7 + E8 + 计数 | 单测 draw-state（bit0/bit3 四组合）；负控 bit0&!bit3 ⇒ recordMissing=true 且不是静默；原生客机日志 `BOSS-INTRO-NOMAT`（Meduzi 每入场 1 条）与 `[diag] introNoMat=` | `INVALID(unit:draw-state)` / `INVALID(unit:missing-record)` |
| 4) 逐 Boss：Cannonbalrog/Beholster/BulletKing/Ammoconda/MineFlayer/HighPriest/Treadnaught/Blobulord/OldKing/AdvancedDragun 拿到非 -1 `introSprite` | E2 | 静态覆盖表（§5）+ 单测覆盖"只被 Gull/Meduzi 排除"的两个谓词；原生窗至少 1 个非 Gull Boss 的 `fIntroSpr>=0` 且 `bit3=1`（P0） | `INVALID(native:P0-not-observed)` |
| 硬约束：不改主机入场/血量/子弹/时序 | 无主机改动：只读 `running/phase` 既有值、只写客机侧字典/精灵 | diff 审查：无 `AIActor.Spawn`/传送/楼层/房间写入；`BroadcastBossState` 对主机状态的写入集合不变（只新增 frame 字段） | `INVALID(scope:host-behavior-change)` |
| C# 5 语法 | — | 构建门 `-langversion:5`；出现元组/插值/out-var/表达式体即 error CS | `INVALID(build:error-cs>0)` |

## 5. 逐 Boss 覆盖表（静态判定 + 原生待观测）

静态判定规则（base 代码 + `decompiled/` 类声明，不猜运行时资产）：
通用块执行条件 = `running && gull == null && GetComponent<MeduziIntroDoer>() == null`。以下 Boss 的入场组件均要求
`GenericIntroDoer`（有专属 `SpecificIntroDoer` 的类都带 `[RequireComponent(typeof(GenericIntroDoer))]`），且**不是**
`GatlingGullIntroDoer`/`MeduziIntroDoer` ⇒ 全部进入通用块；`actor.sprite` 由 `:189` 过滤保证存在 ⇒ `introSprite>=0`。

| # | 票面 Boss | 原生入场组件（decompiled 证据） | 客机专属通道 | 静态期望 `introSprite` | 静态覆盖 | 原生 P0 目标 |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | Cannonbalrog(=GiantPowderskull) | `GiantPowderSkullIntroDoer`（`[RequireComponent(typeof(GenericIntroDoer))]`） | 无（烟/粒子另有 `EtgMultiplayerCannonbalrogSmoke*` 专属文件，属既有通道） | >=0（入场期） | 是 | 可作 P0 候选 |
| 2 | Beholster | 无专属类 ⇒ `GenericIntroDoer` | 无 | >=0 | 是 | 可作 P0 候选 |
| 3 | BulletKing | `BulletKingIntroDoer`（Require Generic） | 无；toadie/scepter 子件由 0xAD 镜像（`HasMirroredBossChildren` 命中 `BulletKingIntroDoer`） | >=0（根部） | 是 | 可作 P0 候选 |
| 4 | Ammoconda（内部名 Bashellisk） | 无专属 IntroDoer ⇒ `GenericIntroDoer` | 无 | >=0 | 是 | 可作 P0 候选 |
| 5 | MineFlayer | 无专属 IntroDoer ⇒ `GenericIntroDoer` | 无 | >=0 | 是 | 可作 P0 候选 |
| 6 | HighPriest | `HighPriestIntroDoer`（Require Generic） | 无；head/amulet 子件走 0xAD | >=0（根部） | 是（只根部） | 可作 P0 候选（head 缺口见 §6） |
| 7 | Treadnaught | `TankTreaderIntroDoer`（Require Generic） | 无；子件走 0xAD | >=0（根部） | 是 | 可作 P0 候选 |
| 8 | Blobulord | `BlobulordIntroDoer`（Require Generic） | 无 body 通道；#81 shadow 补丁保留 | >=0（根部） | 是 | 可作 P0 候选 |
| 9 | OldKing | 无专属 IntroDoer ⇒ `GenericIntroDoer` | 无 intro 通道（`EtgMultiplayerOldKingPresentation` 只做死亡） | >=0 | 是 | 可作 P0 候选 |
| 10 | AdvancedDragun | `AdvancedDraGunIntroDoer`（Require Generic） | 0xAD 子件镜像（#93），非通用素材通道 | >=0（根部） | 是 | 可作 P0 候选 |
| — | GatlingGull | `GatlingGullIntroDoer` | **有**（`gullAnimator` 专属块） | 专属块不变 | **排除通用块**（冻结） | 回归观测：既有 Gull 窗不得退化 |
| — | Gorgun(=Meduzi) | `MeduziIntroDoer`（Require Generic） | **有**（`TryStartClientMeduziIntro` 播 authored clip） | 通用块**不发**；bit3=0；客机显式记录 no-material | **排除通用块**（冻结） | 回归观测：Meduzi clip 仍启动、`BOSS-INTRO-NOMAT` 每入场 1 条 |

> 说明：本表是**静态**可证部分（组件归属 + 通用块条件 + `actor.sprite` 存在）；真实 `spriteId` 读数与「画得对不对」只能由原生窗给出（§11）。
> 表中 10 个 Boss 不是 P0 的全部要求；P0 只要求**至少一个非 Gull Boss**。逐 Boss 真值采样是后续 Boss 票的复评输入。

## 6. UNCOVERED 清单（本票不做，如实登记）

| 码 | 内容 | 归属/理由 |
| --- | --- | --- |
| `UNCOVERED(product-gap:boss-intro-accessory-sprite)` | 非 Gull 的枪/头/权杖等**附属 sprite** 不进 bit5（恒 -1）；本票只做根部 `actor.sprite` | 无可确证谓词：`aiShooter.CurrentGun.GetSprite()` 只证明"装备的枪"，不证明"入场正在画的附属"；`HideGunAndHand` 还会整组关闭。需逐 Boss 资产表，另票 |
| `UNCOVERED(scope:boss-intro-particles)` | 入场粒子/VFX（Cannonbalrog 烟、Gull 羽毛等）不由本通道回放 | 粒子不在 `actor.sprite` 素材内；Gull 羽毛与 Cannonbalrog 烟已有既有通道；其余按现状 |
| `UNCOVERED(scope:native-intro-timeline)` | 客机不跑原生 `GenericIntroDoer` 时间轴/协程（相位、镜头、UI 由既有 0x70 字段/客户端合成） | 本票只扩素材通道；相位/镜头/肖像行为不变 |
| `UNCOVERED(visual:replica-body-overlay)` | 通用入场期"替身 sprite"与客机复制体本体可能同点叠放（本体播 idle）；排序并列时可能闪 | sisyphus 已接受为 P0 前风险；P0 判据按「非 Gull 出现与主机同帧的入场 sprite」，并要求窗口收据用 `spriteId`+`clip` 区分替身/本体；若 P0 失败→另票，不静默判过 |
| `UNCOVERED(wire:old-build-compat)` | 精确 -1 契约假设双端同版本；未升 `ProtocolRevision`，旧端会拒 0x70 帧 | 部署边界；本票不改协议版本（与 #84 等加法型先例一致） |
| `UNCOVERED(scope:meduzi-generic-channel)` | Meduzi 继续走专属 clip 通道，通用 sprite 通道对其不发素材 | 票面明确要求专属路径保持；客户端每入场记录 no-material（属预期） |

## 7. 失败码

- `INVALID(build:error-cs>0)` / `INVALID(build:warning-cs!=72)` / `INVALID(build:dll-missing)`
- `INVALID(compile-only:sources!=133)` / `INVALID(compile-only:fixture-not-included)` / `INVALID(compile-only:csc-exit!=0)`
- `INVALID(unit:baseline-fail)` / `INVALID(unit:mutation-not-caught:<case>)`
- `INVALID(pin:gull-block-changed)` / `INVALID(pin:meduzi-method-changed)` / `INVALID(pin:feather-method-changed)` / `INVALID(pin:gull-bit-term-changed)`
- `INVALID(wire:bit3-intro-contract)` / `INVALID(wire:bit5-gun-contract)` / `INVALID(wire:unset-but-nonnegative)`
- `INVALID(scope:host-behavior-change)`
- `INVALID(native:P0-not-observed)` / `INVALID(native:receipt-cannot-distinguish-clone-vs-body)`
- `UNCOVERED(product-gap:boss-intro-accessory-sprite)` 等见 §6（不是失败，但必须随窗口收据披露）

## 8. 离线门（已执行；原始输出逐字回填）

### 8.1 纯函数离线单测（csc `-langversion:5`；无 Unity、无游戏）

命令：`pwsh -NoProfile -File tests/test_boss_intro_replay_selection.ps1`
原始日志：`build/evidence317/unit.log`；脚本/产品源码快照与 sha 清单在 run 目录的 `inputs/source-manifest.json`。

原始输出（逐字节；这次运行的 run 目录以最后一行 `run=` 为准）：

~~~
SUMMARY checks=39 failures=0
PASS baseline exit exit=0
PASS baseline summary SUMMARY checks=39 failures=0
PASS baseline has no FAIL
PASS frozen gull-material-block sha=561FFD6BE142C8E200FD66F5F1EC649B7B7470E41E2D56AB436353BB3A55997F bytes=822
PASS frozen meduzi-intro-method sha=9C7AFC258D1E18163725EDBC793D1D9445666330FB74100DD391F6919AF2C2D7 bytes=1267
PASS frozen gull-feather-method sha=D9CCC89B47F1F03BEC3BFAB9BF5850D23B33EA31016E5FA6F475001BE5EEE925 bytes=482
PASS frozen gull-bit3-term sha=20D103AB5B0714A981486E8F4B2DBFC09C2292EDCE263093768304C760DE20FC bytes=24
PASS wired generic-material-call
PASS wired draw-state-call
PASS wired wire-contract-call
PASS wired missing-record-call
PASS wired meduzi-exclusion
PASS wired gull-legacy-restore
PASS gull-only draw gate removed
PASS generic block located
PASS generic block never reuses the gull animator
PASS generic block samples the boss own sprite id
PASS generic block samples the boss own height
PASS mutation missing-never-records exit=1 expected=FAIL missing sprite records an explicit missing event
PASS mutation material-no-bit3 exit=1 expected=FAIL running with sprite sets bit3 (has replayable material)
PASS mutation draw-silent-missing exit=1 expected=FAIL running without material is an explicit missing record
PASS mutation draw-without-running exit=1 expected=FAIL gull tail (bit3 only) is not drawn and is not a missing record
PASS mutation contract-allows-negative-intro exit=1 expected=FAIL bit3 with introSprite=-1 is rejected
PASS mutation contract-allows-unset-intro exit=1 expected=FAIL unset bit3 with nonnegative introSprite is rejected
SUMMARY PASS failures=0 run=G:\...\317-a1\build\boss-intro-replay-20261025-053840-278
~~~

覆盖的负控（与 sisyphus 裁定一一对应）：
`bit0=1 ∧ bit3=1 ∧ introSprite=-1` 拒收（`FAIL bit3 with introSprite=-1 is rejected`）；
`bit3=0 ∧ introSprite=5` 拒收（`FAIL unset bit3 with nonnegative introSprite is rejected`）；
`bit5=1 ∧ gunSprite=-1` 拒收；
`bit0=0 ∧ bit3=1 ∧ introSprite=-1` / `introSprite=0`（Gull 收尾两种基线）**都必须接受**（`PASS gull tail frame with introSprite=-1/0 is accepted`）；
`bit3=0 ∧ introSprite=0` 与 `bit5=0 ∧ gunSprite=0`（Gull legacy 默认值）**必须接受**（`PASS gull legacy zero fields are accepted`）；
`bit0+bit5 无 bit3 ∧ introSprite=5` 拒收（`FAIL bit0+bit5 without bit3 rejects a non-legacy introSprite`）。
「无素材必须显式记录」的负控：`PASS missing sprite records an explicit missing event` + `PASS running without material is an explicit missing record`；
把 `recordMissing=true` 改成 `false` 的变异被 `FAIL missing sprite records an explicit missing event` 捕获。

### 8.2 产品构建门（游戏根同级 detached gate worktree）

构建树：`<游戏根>\etgm-317-gate`（git worktree --detach 到 `245b008d8dbf2c7cb4a8361f597cac37b0ee7320`，预建 `build/`）。
命令：`pwsh -NoProfile -File build/run-gate.ps1`（内部调 `build_and_run.ps1 -BuildOnly` 并记录退出码与起止时刻）。
原始日志：`build/gate-build-245b008.log`（此副本 sha256 `72c83aaead598a897ca6d49ac18d698b31d4a542e91712f21a289ca9bb7ae11d`）。

原始输出（逐字）：
~~~
GATE_STARTED=2026-10-25 05:32:07 +08:00
BUILD-OK NOT-DEPLOYED
GATE_FINISHED=2026-10-25 05:32:09 +08:00
BUILD_EXIT=0
$ grep -c 'error CS' build/gate-build.log
0
$ grep -c 'warning CS' build/gate-build.log
72
$ sha256sum build/EtgMultiplayerMod.dll
e4bf959ee26f24b0879c3757ca21156ab11588adf44c57466a941388d521c58e *build/EtgMultiplayerMod.dll
$ stat -c '%s' build/EtgMultiplayerMod.dll
4475904
$ ls -l --time-style=full-iso build/EtgMultiplayerMod.dll
-rwxr-xr-x 1 17559 197121 4475904 2026-10-25 05:32:09.316335200 +0800 build/EtgMultiplayerMod.dll
$ sha256sum build/product-compile.rsp
f80b99a7567f8181ac1776facc7c29d81018d801ab6f42dd1ac9586a1f70fe7d *build/product-compile.rsp
$ stat -c '%s' build/product-compile.rsp
49804
~~~
构建事实（三元组，不声称可复现）：构建时刻 `2026-10-25 05:32:07 → 05:32:09 +08:00`；gate HEAD `245b008`；
rsp sha256 `f80b99a7567f8181ac1776facc7c29d81018d801ab6f42dd1ac9586a1f70fe7d`（49,804 B）。
清理原始输出：`REMOVE_EXIT=0`、`PRUNE_EXIT=0`、`GATE_GONE`、`git worktree list | grep -c etgm-317-gate` = `0`。

### 8.3 五夹具 `-CompileOnly` 回归（gate DLL 为 ProductPath）

统一命令（每个夹具一个全新 OutputDirectory）：
~~~
pwsh -NoProfile -File tests/run_real_play_probe.ps1 -CompileOnly   -ProductPath <gate>/build/EtgMultiplayerMod.dll -OutputDirectory build/compile317-<name>   -BossPresentationFixtureSource tests/fixtures/<id>/<driver>.cs -BossPresentationFixtureId <id>   [-RoutePlan tests/fixtures/<id>/route.json]
~~~
（gorgun/beholster/bulletking/gull 有 `route.json` 并传入；ammoconda 夹具无 `route.json`，按夹具实况不传，已在此声明。）

| 夹具 | driver | 退出码 | result.json `status` | `sources` | `fixtureIncluded` | `cscExit` | 日志 error CS |
| --- | --- | --- | --- | --- | --- | --- | --- |
| boss-presentation-gorgun-room | RealPlayBossPresentationGorgun.cs | 0 | COMPILE_OK | 133 | True | 0 | 0 |
| boss-presentation-ammoconda-room | RealPlayBossPresentationBashellisk.cs | 0 | COMPILE_OK | 133 | True | 0 | 0 |
| boss-presentation-beholster-room | RealPlayBossPresentationBeholster.cs | 0 | COMPILE_OK | 133 | True | 0 | 0 |
| boss-presentation-bulletking-room | RealPlayBossPresentationBulletKing.cs | 0 | COMPILE_OK | 133 | True | 0 | 0 |
| boss-presentation-gull-room | RealPlayBossPresentationGatlingGull.cs | 0 | COMPILE_OK | 133 | True | 0 | 0 |

原始汇总行：`COMPILE_ONLY_SOURCES=133` ×5、`COMPILE_ONLY_FIXTURE_INCLUDED=True` ×5（`build/compile317-*.log`）；
每份 `build/compile317-<name>/compile-only-result.json` 的 `{"status":"COMPILE_OK","cscExit":0,"sources":133,"fixtureIncluded":true}` 已逐份读取。

### 8.4 其它离线门

~~~
$ pwsh -NoProfile -File tests/test_boss_route_plan.ps1
SUMMARY pass=19 fail=0 temp=C:\Users\17559\AppData\Local\Temp\boss-route-7230d0f7408b40c89793d02cb1637a94
$ git diff --check
(exit 0，无输出)
~~~

## 9. 编译门（已执行；见 §8.2）

- 构建树：`<游戏根>\etgm-317-gate`（detached `245b008`，预建 `build/`）。
- `BUILD_EXIT=0`；`error CS` = 0；`warning CS` = 72；`BUILD-OK NOT-DEPLOYED` = 1 行。
- 产物：DLL 4,475,904 B / `e4bf959e...c58e`；rsp 49,804 B / `f80b99a7...fe7d`；构建时刻 `2026-10-25 05:32:07→05:32:09 +08:00`。
- 清理：`git worktree remove --force` → `REMOVE_EXIT=0`；`git worktree prune` → `PRUNE_EXIT=0`；gate 目录已不存在（`GATE_GONE`）。

## 10. 六项身份（已回填；原始命令/输出见 §8 与交付报告）

| 项 | 值 |
| --- | --- |
| base | `9897d2909f056c4a0c2b2576d6642ada5e865b8e`（`git merge-base main HEAD`，固定） |
| HEAD(40) | `245b008d8dbf2c7cb4a8361f597cac37b0ee7320`（代码提交；构建门构建于此；其后只有本 PREREG 回填的 docs 提交） |
| patchHash（`git diff --binary $(git merge-base main HEAD)..HEAD -- src tests \| sha256sum`） | `b9629f6738636268b3fba1967adf561c656ec7c6e59d2a13cae1e4285bb7056f` / `38,384 B` / `3 文件` |
| 文件数 | 3（`src/EtgMultiplayerBosses.cs` + 2 个 tests 文件；docs 不计入 `-- src tests`） |
| plan（本 PREREG） | 格式门版本：291 行 / 27,204 B / `82311304ee5817dc08ceaab0ecce2365dc88b08dc417f75898ae10b55f29c5fb`；回填后最终版本的行数/字节/sha256 由交付报告给出（文件无法内嵌自身哈希） |
| 构建事实 | `2026-10-25 05:32:07→05:32:09 +08:00` + gate HEAD `245b008` + rsp `f80b99a7567f8181ac1776facc7c29d81018d801ab6f42dd1ac9586a1f70fe7d`；不声称可复现 |

## 11. 原生窗（prometheus 执行，本 lane 不启动 EtG）

- **P0**：至少一个**非 Gull** Boss 在原生双端窗里画出正确入场素材。判据：
  ① 主机 `BOSS-ANIM` 行出现该 Boss `fIntroSpr>=0`、`flags` bit3=1、`phase` 在入场期；
  ② 客机同窗口 `BOSS-ANIM` 行出现 `introSpr`/`introOn=1`（替身在画）且与主机 `fIntroSpr` 同帧/近帧一致；
  ③ 收据必须能区分替身 vs 本体：`introSpr`（替身 spriteId）与 `sprite`/`clip`/`bodyOn`（本体 idle/入场 clip）同时落盘。
- **回归**：Gull 窗既有判据不退化；Meduzi 窗 `meduzi client intro clip started` 仍出现，且 `BOSS-INTRO-NOMAT` 每入场 1 条（预期，不是失败）。
- 原生窗未跑前，本票 P0 不可判；离线门全绿也不能替代。

## 12. 原生免除与否及理由

**不申请原生免除。** P0 是「客机在原生窗里画出非 Gull Boss 的正确入场素材」，离线只能证明代码路径与字段契约，
不能证明渲染结果。本 lane 不启动游戏；窗口由 prometheus 在 GO 后执行。

## 13. 依赖自检（没有新增注册点/协议变更）

- 不新增 Harmony 安装点；`EtgMultiplayerBlobulordPresentation.cs` 的 postfix 依赖 `DrawBossIntroActors` 名称+签名，本票保持。
- 复用既有反射字段：`BossIntroRunning`（`:15`）、`BossIntroPhase`（`:16`）、`GullIntroGun`（`:19`）；不新增反射。
- `MeduziIntroDoer` / `GatlingGullIntroDoer` 为 Assembly-CSharp 公开类型（`decompiled/MeduziIntroDoer.cs:6`、`decompiled/GatlingGullIntroDoer.cs:6`）。
- `tk2dBaseSprite` 的 `spriteId`/`transform.position`/`HeightOffGround`/`renderer.enabled` 已在同一文件使用（`:225-228`），无新 API。
- `CreateRocketSprite`（`src/EtgMultiplayerRocketSync.cs:381`）签名不变；`BossRecordSize=104`、opcode `0x70`、`ProtocolRevision` 均不变。
- 严格字段契约假设双端同构建（见 §6 `old-build-compat`）；部署时两端一起换 DLL。
- `GetComponent<MeduziIntroDoer>()`（发送 10Hz/每个 Boss）与 `GetComponent<GatlingGullIntroDoer>()`（客机每秒一次）成本与既有逐帧 `GetComponent` 同量级，有界。

## 14. 收单形态自评（P0 = 至少一个非 Gull Boss 在原生窗画出正确入场素材）

| 项 | 状态 |
| --- | --- |
| 产品码 + 离线单测 | 已实施：纯函数单测 baseline 39 checks / 0 failures；6 个变异全部被捕获；四块冻结 SHA+bytes 命中 |
| 编译门（BUILD_EXIT=0 / error CS=0 / warning CS=72） | **已通过**：`BUILD_EXIT=0`、`error CS`=0、`warning CS`=72、`BUILD-OK NOT-DEPLOYED` |
| 五夹具 `-CompileOnly` | **已通过 ×5**：全部 `COMPILE_OK / sources=133 / fixtureIncluded=True / cscExit=0 / error CS=0` |
| P0 原生窗 | **未跑（本 lane 不启动 EtG）** ⇒ 当前**不可收单**；形态 = `BLOCKED(native-window:P0-not-run)`，等 prometheus GO |
| 诚实自评 | 离线通过 ≠ 功能通过；若 P0 没看到非 Gull 入场素材，本票不得关闭，转「退回修正」并保留真实读数 |

## 15. 风险与停手条件

1. **Gull 收尾帧校验**：接收侧规则若被写成「`bit3=1` 无条件要求 `introSprite>=0`」，Gull 收尾帧（`bit0=0/bit3=1/introSprite=-1`）会让整包被拒 ⇒ 单测 `gull tail frame...` / `bit0=0...` 会先 FAIL，立停。
2. **肖像相位**：若 E8 未生效，非 Gull Boss 肖像不弹 ⇒ 立停（回归）。
3. **同点叠放**（风险 B）：P0 窗口若只见本体 idle / 替身被遮 ⇒ 按 UNCOVERED 披露，不静默判过；另票处理。
4. **任一冻结块哈希不匹配**：立停，先解释再继续。
5. **主树/其他 lane 被写**：立停并报 sisyphus。

## 16. 版本记录

- epoch 1（2026-10-25）：PREREG 初稿，供 sisyphus 格式门。base 固定 `9897d29`；main 已前进到 `e999d69`（#85 tests/docs），本 lane 不 rebase。
- epoch 2（2026-10-25）：sisyphus `VALID 0 reviewed hits:1`；按裁定撤销 E3、接收侧改方案 B（①只在 `bit0=1 && bit3=1` 时要求 `introSprite>=0`；③④ 未置位必须 -1）。产品码/两个 tests/PREREG 落盘并提交 `245b008`；离线门、构建门、五夹具 `-CompileOnly`、route plan 19/19 全绿，原始输出见 §8。P0 原生窗仍未跑。
