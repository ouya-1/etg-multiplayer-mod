# #317 客机 Boss 入场回放素材通道：Gull-only → 全 Boss（PREREG v3，GO-80g 修正）

票面：Gitea #317 —— 把「客机 Boss 入场回放素材通道」从 Gull-only 泛化为全 Boss。
写者：`hephaestus-317-a1`（单写入者）；worktree `.claude/worktrees/317-a1`，branch `wt/317-a1`。
本文件是**唯一** PREREG/收据文档（六项身份、编译门原始输出、逐 Boss 覆盖表、UNCOVERED、失败码、收单自评全部写在这里；不另建 receipt 文件）。
**v3 的由来**：GO-80g 实测客机复刻体 `phases=0..0 / animators=0 / gunActive=0 / shadowEnabled=0`，
而 `x70Flags` 量具尚未接线（`BossFixtureObserveClientIntro()` 无调用点，#86 正在接）。
因此不能假定「Gull 通道已通、只缺别的 Boss」；本 PREREG 把两种情形都写成可判定的判据（§1）。

## 0. 基线与范围

- **base**：本 lane 创建时 `9897d2909f056c4a0c2b2576d6642ada5e865b8e`；2026-10-25 sisyphus 要求 rebase 到 main `f1f89dff8f80eb688fccf1727cde5eaf8874d750`（epoch 51，#86 量具接线已合），
  rebase 后 `git merge-base main HEAD` = `f1f89dff`。patch 三字段不变（`06239a3e…` / 47,527 B / 3 文件），`overlapFiles`（三个本票文件在 `9897d29..f1f89dff` 内的改动）= 空。
- 本 lane 期间 `main` 前进到 `e999d69fc3daf09c47affc35dfe161a432cd57f5`（#85 tests/docs，无 src 改动）；**本 lane 不 rebase、不移动 base**，
  patch 一律用 `git merge-base main HEAD`（= 上述 base）计算，符合 sisyphus「patchHash 用固定 base」纪律。
- 范围：**只动客机侧绘制与发送侧素材采集**。不改主机入场行为/血量/子弹/演出时序；不改楼层/房间；不 `AIActor.Spawn`；不传送。
- 产品写域：仅 `src/EtgMultiplayerBosses.cs`（热文件；最小改动、每处写理由、不重排/不重命名既有成员）。
- 测试写域：`tests/BossIntroReplaySelectionTests.cs`（新）、`tests/test_boss_intro_replay_selection.ps1`（新）。
- 构建/门：只读或可删的 `build/` 产物 + 游戏根同级 detached gate worktree `..\etgm-317-gate`（跑完 `git worktree remove --force` + `prune`）。
- 本 lane **不启动 EtG**；原生窗只由 prometheus 在 GO 下执行。

## 1. GO-80g 修正：两种情形与各自判据

### 1.1 已观测事实

| 项 | 观测 | 含义 |
| --- | --- | --- |
| GO-80g 客机复刻体 | `phases=0..0`、`animators=0`、`gunActive=0`、`shadowEnabled=0` | 客机根本没有跑进场素材/动画；不是「素材画错」 |
| `x70Flags` 量具 | `BossFixtureObserveClientIntro()` 无调用点（#86 接） | 当前窗口不能直接证明 `bit3` 到达客机；不能拿它当已通证据 |
| base 发送侧 bit3 | `:199-200` `\| (gull != null ? 8 : 0)` | 只有取到 `GatlingGullIntroDoer` 的 actor 才置 bit3；若该分量在发送端为 null，则**连 Gull 自己也不置 bit3** |

### 1.2 两种情形（窗口报告必须二选一，不许含糊）

**情形 A：`bit3` 从未置位（连 Gull 都没通）** ——「先让 Gull 自己通」。
判据 A（P0-A）：Gull 原生双端窗里，主机 `BOSS-ANIM` 出现 `fIntroSpr>=0` 且 `flags & 8 != 0`；
客机同帧 `introSpr>=0` 且 `introOn=1`（替身在画）；Gull 收尾帧仍能通过收包校验（`bit0=0/bit3=1/introSprite=0` 或 `-1` 皆可）。
窗口报告必须写明「A 成立」并附 `fIntroSpr` 原始行；若 A 成立，本票的第一价值是 **Gull 自己通了**，非 Gull 泛化是第二价值。

**情形 B：Gull 已通，只有非 Gull 缺素材** ——「泛化」。
判据 B（P0-B）：至少一个非 Gull Boss（Cannonbalrog/Beholster/BulletKing/Ammoconda/MineFlayer/HighPriest/Treadnaught/Blobulord/OldKing/AdvancedDragun 之一）
在原生双端窗里主机 `fIntroSpr>=0`、客机同帧 `introSpr>=0` 且 `introOn=1`；同时 Gull 回归窗不退化（判据 A 的字段仍成立）。

**两情形共用的离线前提**（不依赖窗口）：① bit3 置位逻辑改为「本帧有可回放素材」（不限 Gull）；
② 客机绘制去掉 Gull 专属前置；③ **Gull 在新逻辑下必须拿到非 `-1` 的 `introSprite`**（入场期由专属块或自身 `actor.sprite` 兜底）；
④ 保持「无 E3 回退、Gull 遗留 `0` 恢复、`bit3=0 ⇒ introSprite ∈ {-1,0}`、`bit5=0 ⇒ gunSprite ∈ {-1,0}」四条裁定；
⑤ 四个负控 + 冻结块 SHA/byte 断言（§9）。

## 2. 已定案事实（base 代码锚点；不重新论证）

| 事实 | 锚点（base `src/EtgMultiplayerBosses.cs`） |
| --- | --- |
| flags bit3 只在 `gull != null` 时置位 | `:199-200` `\| (gull != null ? 8 : 0)` |
| 入场素材三字段只在 Gull 专属块内填 | `:223-237` `if (gull != null && gull.gullAnimator != null) { … introSprite/introPosition/introHeight … bit4/bit5 … }` |
| 客机绘制要求 bit0+bit3（Gull 专属前置） | `:599` `if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }` |
| 影子在这条早退之前 | `:583-597`（不受本票改动影响） |
| Meduzi 专属通道 | `:598` 调 `:874-902` `TryStartClientMeduziIntro`（门槛 `MeduziIntroDoer`） |
| Gull 羽毛相位 | `:800-808` `TrackGullFeatherPhase`（`flags & 9`） |
| 肖像相位用 bit3 区分 Gull | `:556` `int portraitPhase = (running.flags & 8) != 0 ? 12 : 3;` |
| 收包校验 | `:311-333`（`introSprite < 0 || gunSprite < 0` 现在会拒整包） |
| 帧结构/线长 | `BossFrame` `:92-122`；`BossRecordSize=104` `:14`；opcode `0x70` `:13` |

结论（票面已定案）：除 GatlingGull（通用通道）与 Gorgun(=Meduzi)（专属 clip 通道）外，其它 Boss 的客机入场
**没有可回放精灵素材**，这是十几张 Boss 票无法收单的结构性原因；GO-80g 进一步表明 **Gull 自己也可能没通**（情形 A）。

## 3. 改动设计（`src/EtgMultiplayerBosses.cs` 内最小改动点；v3 已实施并提交 `91459ed`）

### 3.1 发送侧（`BroadcastBossState`，10Hz）

**E1**：`BossFrame frame = new BossFrame();` 之后初始化 `frame.introSprite = -1; frame.gunSprite = -1;`
理由：通用帧用 -1 表达「本帧没有素材」；旧默认 0 会与 Gull legacy 混淆。

**E1b（Gull legacy 还原 + 无素材清 bit3）**：在 Gull 专属块**之前**声明（冻结块本身不插行）：
`bool gullIntroFilled = gull != null && gull.gullAnimator != null; bool genericMaterialFilled = false;`
通用块内 `genericMaterialFilled = material.active;`。通用块之后做 Gull-only 还原：
- `if (!gullIntroFilled && !genericMaterialFilled && frame.introSprite < 0) frame.introSprite = 0;`
- `if ((frame.flags & 32) == 0) frame.gunSprite = 0;`
- **无素材清 bit3**：在通用块的 `else if (material.recordMissing)` 分支内执行 `if (gull != null) frame.flags &= unchecked((byte)~8);`，
  且只调用一次 `RecordBossIntroMaterialUnavailable(frame)`；否则 Gull 的冻结项 `gull != null` 会让 `bit0=1&bit3=1&intro=-1` 被接收侧 ① 拒收。
理由：①入场前/收尾（`bit0=0`）Gull 的 wire 与 base 完全一致（intro=0、gun=0）；②入场期专属块填的字段不动；
③若 Gull 运行中取不到 `gullAnimator`（情形 A），通用块会用 Gull 自己的 `actor.sprite` 填 `introSprite>=0`，**不被还原成 0**；
④gun 未置位时 Gull 恢复 legacy 0（规则④允许），非 Gull 不受影响；⑤无素材时宁可 bit3=0（显式 no-material）也不发契约非法帧。

**E2（bit3 = 本帧有可回放素材，不限 Gull）**：Gull 专属块（`:223-237`）**字节不动**；其后新增通用块：
```csharp
// gullIntroFilled / genericMaterialFilled 已在专属块之前声明
if (running && !gullIntroFilled && actor.GetComponent<MeduziIntroDoer>() == null)
{
    BossIntroMaterialSelection material = SelectBossIntroMaterial(true, false,
        actor.sprite != null, actor.sprite != null ? actor.sprite.spriteId : -1,
        actor.sprite != null ? actor.sprite.transform.position.x : 0f,
        actor.sprite != null ? actor.sprite.transform.position.y : 0f,
        actor.sprite != null ? actor.sprite.transform.position.z : 0f,
        actor.sprite != null ? actor.sprite.HeightOffGround : 0f,
        actor.sprite != null && actor.sprite.renderer != null && actor.sprite.renderer.enabled,
        false, -1, false);
    frame.flags |= material.flags;
    frame.introSprite = material.introSprite;
    frame.introPosition = new Vector3(material.x, material.y, material.z);
    frame.introHeight = material.introHeight;
    frame.gunSprite = material.gunSprite;
    genericMaterialFilled = material.active;
    if (material.active) RecordBossIntroMaterialSent(frame, actor);
    else if (material.recordMissing)
    {
        if (gull != null) frame.flags &= unchecked((byte)~8);
        RecordBossIntroMaterialUnavailable(frame);
    }
}
```
理由：Gull 在 `gullAnimator != null` 时走专属块（不抢）；Gull 在运行中但取不到 `gullAnimator` 时走本块，用**自己的** `actor.sprite`
填 `introSprite>=0`（满足判据③）；非 Gull 非 Meduzi 同样走本块。**绝不复用 Gull animator**。

**E4**：主机侧有界日志/计数：首次为某 id 发通用素材时打一条 `BOSS-INTRO-MATERIAL id= sprite= phase= flags=`
（每进程每 id 最多 1 条）；收据字段 `[diag] introMat:<frames>/<bosses>`。无 sprite 时打 `BOSS-INTRO-NOMAT host` + `[diag] introNomat`。

**E5**：`BossAnimSample`（`:737-793`）在 Gull 兜底块之后补一行：`if (introSprite == null && (frame.flags & 8) != 0 && actor.sprite != null) introSprite = actor.sprite;`
理由：主机侧同窗口 `introSpr/introOn` 不再恒 -1，窗口收据能与客机同字段对比（只读诊断，不改行为）。

### 3.2 接收侧（`HandleBossState`）

**E6**：把 `:333` 的 `frame.introSprite < 0 || frame.gunSprite < 0` 换成 `!BossIntroFieldsValid(frame.flags, frame.introSprite, frame.gunSprite)`。
判据（sisyphus 2026-10-25 裁定的精确组合）：
① `bit0=1 && bit3=1 ⇒ introSprite >= 0`；② `bit5=1 ⇒ gunSprite >= 0`；③ `bit3=0 ⇒ introSprite ∈ {-1, 0}`；④ `bit5=0 ⇒ gunSprite ∈ {-1, 0}`；
⑤ 其余既有校验（`flags & ~127`、phase 上限、血量、zoom、shadowSprite、重复 id）**全不动**。
违规单独计 `bossRxIntroInvalid++` 并显式打 `BOSS-RX-REJECT INVALID(boss-intro-frame) id= flags= phase= introSprite= gunSprite=`
（有界 8 条；收据 `[diag] introBad:<n>`）。负控：`bit0=1&bit3=1&intro=-1` 拒收；`bit3=0&intro=5` 拒收；`bit5=1&gun=-1` 拒收；
`bit3=0&intro=0` / `bit5=0&gun=0` 接受（Gull legacy）；`bit0=0&bit3=1&intro=0`（Gull 收尾）接受。

### 3.3 客机绘制（`DrawBossIntroActors`）

**E7**：`DrawBossIntroActors` 在 `TryStartClientMeduziIntro` 之后：
`BossIntroDrawState drawState = SelectBossIntroDrawState(frame.flags); if (!drawState.draw) { if (drawState.recordMissing) RecordBossIntroMaterialMissing(frame, actor); DestroyBossIntroActors(frame.id); return; }`
理由：去掉 Gull 专属前置，改为 bit0+bit3；无素材显式记录（每 id 每次入场 1 条 `BOSS-INTRO-NOMAT` + `[diag] introNoMat:<frames>/<bosses>`）。
`BeginClientBossIntro` 重置去重集合；`ClearBossState` 清理。

**E8**：肖像相位改 `runningGull = actor.GetComponent<GatlingGullIntroDoer>() != null`，`portraitPhase = runningGull ? 12 : 3`（`:556`）。
理由：bit3 语义变化后，非 Gull 入场期也会置 bit3；若继续用 bit3 判断，非 Gull 的 portraitPhase 会从 3 抬到 12、Boss 肖像永不弹。Gull 行为不变。

### 3.4 纯函数（无 Unity 类型；离线可测）

1. `private struct BossIntroMaterialSelection`：`bool active; bool recordMissing; int introSprite; float x,y,z,introHeight; bool visible; int gunSprite; byte flags;`
2. `private static BossIntroMaterialSelection SelectBossIntroMaterial(bool running, bool dedicatedChannel, bool spriteAvailable, int spriteId, float x, float y, float z, float height, bool spriteVisible, bool accessoryConfirmed, int accessorySpriteId, bool accessoryVisible)`
   契约：`running=false` → 全 -1/不记录；`dedicatedChannel=true` → 通用块不抢；`running && !spriteAvailable` → `recordMissing=true`、两字段 -1；
   `running && spriteAvailable` → `introSprite=spriteId`、`flags|=8`、可见时 `|=16`；枪只在 `accessoryConfirmed&&accessoryVisible` 时发。
3. `private struct BossIntroDrawState` + `SelectBossIntroDrawState(byte flags)`：`draw=bit0&&bit3`；`recordMissing=bit0&&!bit3`。
4. `private static bool BossIntroFieldsValid(byte flags, int introSprite, int gunSprite)`：§3.2 的 ①-④ + `< -1` 非法。

### 3.5 明确**不动**的代码（字节级冻结，离线用源码块 SHA256 钉住）

| 冻结块 | base 位置 | base 源码块 SHA256（LF 归一化；离线测试硬断言） |
| --- | --- | --- |
| Gull 素材块 | `:223-237` | `561FFD6BE142C8E200FD66F5F1EC649B7B7470E41E2D56AB436353BB3A55997F`（822 B） |
| Meduzi 方法 `TryStartClientMeduziIntro` | `:874-902` | `9C7AFC258D1E18163725EDBC793D1D9445666330FB74100DD391F6919AF2C2D7`（1267 B） |
| `TrackGullFeatherPhase` | `:800-808` | `D9CCC89B47F1F03BEC3BFAB9BF5850D23B33EA31016E5FA6F475001BE5EEE925`（482 B） |
| Gull bit3 置位项 `\| (gull != null ? 8 : 0)` | `:200` | `20D103AB5B0714A981486E8F4B2DBFC09C2292EDCE263093768304C760DE20FC`（24 B） |

> 新 E2 只在专属块**之后**加通用块；E1b 也在冻结块之外。四块代码与字节数必须与 base 完全一致。

## 4. 允许路径 / write_files / watch_files

### 4.1 允许路径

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

### 4.2 write_files（sisyphus 已批准）

1. `src/EtgMultiplayerBosses.cs` —— 唯一产品码，改动点 E1/E1b/E2/E4–E8（E3 已按裁定撤销）。
2. `tests/BossIntroReplaySelectionTests.cs` —— 新；纯函数正/负控（无 Unity 类型）。
3. `tests/test_boss_intro_replay_selection.ps1` —— 新；抽取产品纯函数 + 冻结块哈希静态断言 + 变异负控。
4. `docs/current/issue317-boss-intro-generalize-prereg.md` —— 本文件（唯一 PREREG/收据）。

### 4.3 watch_files（只读观察，被改动即报 sisyphus 并停手）

`src/EtgMultiplayerBlobulordPresentation.cs`（Harmony postfix 依赖 `DrawBossIntroActors` 名称/签名）、
`src/EtgMultiplayerRocketSync.cs`（`CreateRocketSprite` 签名）、`src/EtgMultiplayerEnemyVisuals.cs`（影子/本体绘制次序）、
`src/EtgMultiplayerGullIntroPresentation.cs`（Gull 表现）、`src/EtgMultiplayerBossChildren.cs`（0xAD 子件通道）、
`src/EtgMultiplayerOldKingPresentation.cs`（旧王死亡表现）、`tests/run_real_play_probe.ps1`（共享 runner，**未批准不改**）、
`tests/fixtures/boss-presentation-{gorgun,ammoconda,beholster,bulletking,gull}-room/**`（五夹具，**不改**）、
`build_and_run.ps1`（模型构建入口，不改）。

## 5. 验收映射（票面 → 检查）

| 票面条目 | 产品改动 | 检查方式 | 失败码 |
| --- | --- | --- | --- |
| 1) 入场期用该 Boss 自己的 `actor.sprite` 取 spriteId/世界坐标/HeightOffGround；枪不确证则 -1，禁止 Gull animator 冒充 | E2 + 纯函数 A | 离线单测（有/无 sprite、有/无 accessory）；静态断言 Gull animator 只出现在冻结块；原生窗 `BOSS-ANIM fIntroSpr>=0` 且 `introSpr` 客机同帧匹配（非 Gull） | `INVALID(unit:material-selection)` / `INVALID(pin:gull-block-changed)` |
| 2) bit3 语义改为「有素材」；Gull/Meduzi 专属路径保持 | E2 + E6 + §3.5 冻结 | 单测 bit3 语义；四个冻结块 SHA256+bytes；`bit0=0/bit3=1/introSprite=0` 与 `-1`（Gull 收尾典型值）都必须接受 | `INVALID(pin:*)` / `INVALID(wire:bit3-intro-contract)` |
| 3) 客机去掉 Gull 前置，改为 bit0+bit3；无素材显式记录（日志+收据字段） | E7 + E8 + 计数 | 单测 draw-state（bit0/bit3 四组合）；负控 bit0&!bit3 ⇒ recordMissing=true 且不是静默；原生客机日志 `BOSS-INTRO-NOMAT`（Meduzi 每入场 1 条）与 `[diag] introNoMat=` | `INVALID(unit:draw-state)` / `INVALID(unit:missing-record)` |
| 4) 逐 Boss：Cannonbalrog/Beholster/BulletKing/Ammoconda/MineFlayer/HighPriest/Treadnaught/Blobulord/OldKing/AdvancedDragun 拿到非 -1 `introSprite`；Gull 在新逻辑下也非 -1 | E2 + E1b | 静态覆盖表（§6）+ 单测覆盖「只被 Meduzi 排除」；原生窗按情形 A/B 判据（§1.2） | `INVALID(native:P0-not-observed)` / `INVALID(native:gull-intro-material-missing)` |
| 硬约束：不改主机入场/血量/子弹/时序 | 无主机改动：只读 `running/phase` 既有值、只写客机侧字典/精灵 | diff 审查：无 `AIActor.Spawn`/传送/楼层/房间写入；`BroadcastBossState` 对主机状态的写入集合不变（只新增 frame 字段） | `INVALID(scope:host-behavior-change)` |
| C# 5 语法 | — | 构建门 `-langversion:5`；出现元组/插值/out-var/表达式体即 error CS | `INVALID(build:error-cs>0)` |

## 6. 逐 Boss 覆盖表（静态判定 + 原生待观测）

静态判定规则（base 代码 + `decompiled/` 类声明，不猜运行时资产）：
通用块执行条件 = `running && !dedicatedGullMaterial && GetComponent<MeduziIntroDoer>() == null`。以下 Boss 的入场组件均要求
`GenericIntroDoer`（有专属 `SpecificIntroDoer` 的类都带 `[RequireComponent(typeof(GenericIntroDoer))]`），且**不是**
`GatlingGullIntroDoer`/`MeduziIntroDoer` ⇒ 全部进入通用块；`actor.sprite` 由 `:189` 过滤保证存在 ⇒ `introSprite>=0`。

| # | 票面 Boss | 原生入场组件（decompiled 证据） | 客机专属通道 | 静态期望 `introSprite` | 静态覆盖 | 原生 P0 目标 |
| --- | --- | --- | --- | --- | --- | --- |
| 0 | GatlingGull | `GatlingGullIntroDoer` | **有**（`gullAnimator` 专属块） | 入场期 >=0（专属块或自身 sprite 兜底）；收尾/入场前 0（legacy） | **必须**（情形 A 的主判据） | 判据 A：Gull 自己先通 |
| 1 | Cannonbalrog(=GiantPowderskull) | `GiantPowderSkullIntroDoer`（`[RequireComponent(typeof(GenericIntroDoer))]`） | 无（烟/粒子另有 `EtgMultiplayerCannonbalrogSmoke*` 专属文件，属既有通道） | >=0（入场期） | 是 | 可作 P0-B 候选 |
| 2 | Beholster | 无专属类 ⇒ `GenericIntroDoer` | 无 | >=0 | 是 | 可作 P0-B 候选 |
| 3 | BulletKing | `BulletKingIntroDoer`（Require Generic） | 无；toadie/scepter 子件由 0xAD 镜像（`HasMirroredBossChildren` 命中 `BulletKingIntroDoer`） | >=0（根部） | 是 | 可作 P0-B 候选 |
| 4 | Ammoconda（内部名 Bashellisk） | 无专属 IntroDoer ⇒ `GenericIntroDoer` | 无 | >=0 | 是 | 可作 P0-B 候选 |
| 5 | MineFlayer | 无专属 IntroDoer ⇒ `GenericIntroDoer` | 无 | >=0 | 是 | 可作 P0-B 候选 |
| 6 | HighPriest | `HighPriestIntroDoer`（Require Generic） | 无；head/amulet 子件走 0xAD | >=0（根部） | 是（只根部） | 可作 P0-B 候选（head 缺口见 §7） |
| 7 | Treadnaught | `TankTreaderIntroDoer`（Require Generic） | 无；子件走 0xAD | >=0（根部） | 是 | 可作 P0-B 候选 |
| 8 | Blobulord | `BlobulordIntroDoer`（Require Generic） | 无 body 通道；#81 shadow 补丁保留 | >=0（根部） | 是 | 可作 P0-B 候选 |
| 9 | OldKing | 无专属 IntroDoer ⇒ `GenericIntroDoer` | 无 intro 通道（`EtgMultiplayerOldKingPresentation` 只做死亡） | >=0 | 是 | 可作 P0-B 候选 |
| 10 | AdvancedDragun | `AdvancedDraGunIntroDoer`（Require Generic） | 0xAD 子件镜像（#93），非通用素材通道 | >=0（根部） | 是 | 可作 P0-B 候选 |

## 7. UNCOVERED（必须随窗口收据披露，不是失败）

| 码 | 内容 | 归属/理由 |
| --- | --- | --- |
| `UNCOVERED(product-gap:boss-intro-accessory-sprite)` | 非 Gull 的枪/头/权杖等**附属 sprite** 不进 bit5（恒 -1）；本票只做根部 `actor.sprite` | 无可确证谓词：`aiShooter.CurrentGun.GetSprite()` 只证明"装备的枪"，不证明"入场正在画的附属"；`HideGunAndHand` 还会整组关闭。需逐 Boss 资产表，另票 |
| `UNCOVERED(scope:boss-intro-particles)` | 入场粒子/VFX（Cannonbalrog 烟、Gull 羽毛等）不由本通道回放 | 粒子不在 `actor.sprite` 素材内；Gull 羽毛与 Cannonbalrog 烟已有既有通道；其余按现状 |
| `UNCOVERED(scope:native-intro-timeline)` | 客机不跑原生 `GenericIntroDoer` 时间轴/协程（相位、镜头、UI 由既有 0x70 字段/客户端合成） | 本票只扩素材通道；相位/镜头/肖像行为不变 |
| `UNCOVERED(visual:replica-body-overlay)` | 通用入场期"替身 sprite"与客机复制体本体可能同点叠放（本体播 idle）；排序并列时可能闪 | sisyphus 已接受为 P0 前风险；P0 判据按「非 Gull 出现与主机同帧的入场 sprite」，并要求窗口收据用 `spriteId`+`clip` 区分替身/本体；若 P0 失败→另票，不静默判过 |
| `UNCOVERED(wire:old-build-compat)` | 精确 -1/0 契约假设双端同版本；未升 `ProtocolRevision`，旧端会拒 0x70 帧 | 部署边界；本票不改协议版本（与 #84 等加法型先例一致） |
| `UNCOVERED(scope:meduzi-generic-channel)` | Meduzi 继续走专属 clip 通道，通用 sprite 通道对其不发素材 | 票面明确要求专属路径保持；客户端每入场记录 no-material（属预期） |
| `UNCOVERED(gauge:x70Flags-unwired)` | `x70Flags` 量具未接线（#86 接），窗口不能直接读 flags | P0 判据改用 `BOSS-ANIM` 的 `fIntroSpr` + 客机 `introSpr/introOn` 对齐；不把量具缺失判成通过 |

## 8. 失败码

- `INVALID(build:error-cs>0)` / `INVALID(build:warning-cs!=72)` / `INVALID(build:dll-missing)`
- `INVALID(compile-only:sources!=133)` / `INVALID(compile-only:fixture-not-included)` / `INVALID(compile-only:csc-exit!=0)`
- `INVALID(unit:baseline-fail)` / `INVALID(unit:mutation-not-caught:<case>)`
- `INVALID(pin:gull-block-changed)` / `INVALID(pin:meduzi-method-changed)` / `INVALID(pin:feather-method-changed)` / `INVALID(pin:gull-bit-term-changed)`
- `INVALID(wire:bit3-intro-contract)` / `INVALID(wire:bit5-gun-contract)` / `INVALID(wire:unset-but-nonnegative)`
- `INVALID(scope:host-behavior-change)`
- `INVALID(native:P0-not-observed)` / `INVALID(native:gull-intro-material-missing)` / `INVALID(native:receipt-cannot-distinguish-clone-vs-body)`
- `UNCOVERED(...)` 见 §7（不是失败，但必须随窗口收据披露）

## 9. 离线门（v3 已执行；原始输出逐字回填）

### 9.0 计数口径与身份口径（minos 2026-10-25 记录项，已收）

- **两套计数分开写**：C# fixture 断言 = **40** 条（`Check(` 41 次含 1 次定义）；门自身断言 = 3 条 baseline + 17 条静态 token + 23 条变异 = **43** 条。
  不得混写成「40 条全绿」；报告分列为 `checks=40 failures=0`（C#）与「门 43 条断言全 PASS」。
- **`checks=40` 是字面计数钉**：增/删 C# 用例必须同时改 `tests/test_boss_intro_replay_selection.ps1` 的 `$summary[0] -eq 'SUMMARY checks=40 failures=0'` 与本节数字，否则门会红。
- **构建身份三元组**：`src 树 + rsp sha + base commit`；DLL sha（本次 `b35a3ef9…`）是单次构建读数，run-to-run 不稳，不当作可复现身份。
- **GO-80i 收据**：必须带 `gate-base=f1f89dff; lane-local`；DLL 身份用上述三元组；口径与本 lane `BUILD-OK NOT-DEPLOYED` 一致。
- `epoch_ack` 已从 38 更新为 **51**（main `f1f89dff`，#86 已合）。

### 9.1 产品构建门（gate worktree @ `307b9e58`，rebase 后 HEAD）

~~~
GATE_STARTED=2026-10-25 06:54:32 +08:00
BUILD-OK NOT-DEPLOYED
GATE_FINISHED=2026-10-25 06:54:34 +08:00
BUILD_EXIT=0
$ grep -c 'error CS' build/gate-build.log        → 0
$ grep -c 'warning CS' build/gate-build.log      → 72
$ sha256sum build/EtgMultiplayerMod.dll
b35a3ef9487d4f896163957f75aba1b1e4a75a5f0a3b72c0f57cb05360e3dea0 *build/EtgMultiplayerMod.dll
$ stat -c '%s' build/EtgMultiplayerMod.dll        → 4476416
$ sha256sum build/product-compile.rsp
f80b99a7567f8181ac1776facc7c29d81018d801ab6f42dd1ac9586a1f70fe7d *build/product-compile.rsp
$ stat -c '%s' build/product-compile.rsp          → 49804
$ sha256sum build/gate-build.log
72101943f1539ba9c85b84fdcf9d82ae215368016614e22171f06d2debabb777 *build/gate-build-307b9e5.log
~~~
清理：`REMOVE_EXIT=0`、`PRUNE_EXIT=0`、`GATE_GONE`；gate 目录 114,823,926 B 已释放。

### 9.2 五夹具 `-CompileOnly`（gate DLL 为 ProductPath）

| 夹具 | driver | exit | status | sources | fixtureIncluded | cscExit | error CS |
| --- | --- | --- | --- | --- | --- | --- | --- |
| gorgun | RealPlayBossPresentationGorgun.cs | 0 | COMPILE_OK | 133 | True | 0 | 0 |
| ammoconda | RealPlayBossPresentationBashellisk.cs | 0 | COMPILE_OK | 133 | True | 0 | 0 |
| beholster | RealPlayBossPresentationBeholster.cs | 0 | COMPILE_OK | 133 | True | 0 | 0 |
| bulletking | RealPlayBossPresentationBulletKing.cs | 0 | COMPILE_OK | 133 | True | 0 | 0 |
| gull | RealPlayBossPresentationGatlingGull.cs | 0 | COMPILE_OK | 133 | True | 0 | 0 |

（gorgun/beholster/bulletking/gull 带 `-RoutePlan`；ammoconda 夹具无 `route.json`，按实况不传。）

### 9.3 纯函数/静态门

```
SUMMARY PASS failures=0 run=...\build\boss-intro-replay-20261025-065513-843
PASS baseline summary SUMMARY checks=40 failures=0
PASS STATIC_FROZEN gull-material-block sha=561FFD... bytes=822
PASS STATIC_FROZEN meduzi-intro-method sha=9C7AFC... bytes=1267
PASS STATIC_FROZEN gull-feather-method sha=D9CCC8... bytes=482
PASS STATIC_FROZEN gull-bit3-term sha=20D103... bytes=24
（STATIC_WIRING ×8、STATIC_OLD_GULL_GATE、STATIC_GENERIC_BLOCK ×4 全 PASS；23 个变异负控全部被捕获）
```

### 9.4 其它

```
$ pwsh -NoProfile -File tests/test_boss_route_plan.ps1
SUMMARY pass=19 fail=0 temp=...\boss-route-92165e3482044e54a66a0793e8b36333
$ git diff --check
(exit 0，无输出)
```

**门定义（供复核，与上面执行结果一一对应）**

1. **产品构建门**（gate worktree `..\etgm-317-gate`，detached 到本 lane 新 HEAD，预建 `build/`）：
   `pwsh -NoProfile -File <gate>\build_and_run.ps1 -BuildOnly`；要求 `BUILD_EXIT=0`、`error CS=0`、`warning CS=72`；
   记录 DLL bytes+sha256、`build/product-compile.rsp` bytes+sha256、构建时刻（+08:00）；跑完 `git worktree remove --force` + `git worktree prune`。
2. **纯函数/静态门**：`pwsh -NoProfile -File tests/test_boss_intro_replay_selection.ps1`；要求 **每个布尔 token 都有负控**：
   - `STATIC_FROZEN {gull-material-block,meduzi-intro-method,gull-feather-method,gull-bit3-term}` → 4 个 pin 篡改负控（SHA/bytes 变假）；
   - `STATIC_WIRING {generic-material-call,draw-state-call,wire-contract-call,missing-record-call,meduzi-exclusion,gull-legacy-restore,gull-no-material-bit3-clear,gull-legacy-guard}` → 8 个 needle 移除/改错负控；
   - `STATIC_OLD_GULL_GATE` → 重新插入旧 gate 负控；`STATIC_GENERIC_BLOCK` + `gull-animator/sprite-id-sample/height-sample` → 4 个块内篡改负控；
   - 纯函数 6 个变异（`missing-never-records`、`material-no-bit3`、`draw-silent-missing`、`draw-without-running`、`contract-allows-negative-intro`、`contract-allows-unset-intro`）；
   - Gull 情形 A：`SelectBossIntroMaterial(true,false,true,0,...)` 必须 `active && introSprite==0 && bit3`（spriteId 0 不能被当缺素材，由 fixture 断言）；
     `STATIC_WIRING gull-no-material-bit3-clear` / `gull-legacy-guard` 各有「改坏后 token 变假」的负控；`bit0=0` ⇒ legacy 0 由 restore 守卫 + 四条 wire 契约负控覆盖。
   要求 baseline 全 PASS、变异负控全部被捕获、四个冻结块 SHA256+bytes 命中 §3.5。
3. **五夹具 `-CompileOnly` 回归**：对 gorgun/ammoconda/beholster/bulletking/gull 五个 fixture 分别跑
   `tests/run_real_play_probe.ps1 -CompileOnly -ProductPath <gate DLL> -OutputDirectory build/... -BossPresentationFixtureSource <fixture driver> -BossPresentationFixtureId <id> [-RoutePlan <fixture route.json>]`；
   要求每份 `status=COMPILE_OK`、`COMPILE_ONLY_SOURCES=133`、`COMPILE_ONLY_FIXTURE_INCLUDED=True`、`cscExit=0`；
   ammoconda 夹具无 `route.json`，按夹具实况不传 `-RoutePlan`（sisyphus 2026-10-25 已认可该处理）。
4. `pwsh -NoProfile -File tests/test_boss_route_plan.ps1` → `SUMMARY pass=19 fail=0`。
5. `git diff --check`（空白错误）。

## 10. 六项身份

> **v3 说明**：2026-10-25 按 sisyphus 要求 rebase 到 main `f1f89dff`（#86 已合）；`base` 改为 `f1f89dff`，
> `patchHash / 文件数` 与 rebase 前完全一致（`06239a3e…` / 47,527 B / 3 文件），`overlapFiles` 空。
> `HEAD(40)` 是 rebase 后的 v3 代码提交 `61712ca4`；构建门构建于 rebase 后的最终 docs HEAD `307b9e58`（src 与代码提交相同）。
> 上一轮（v2）身份仅作历史留档：HEAD `7b20327`、patchHash `b9629f67…`（38,384 B / 3 文件）——**作废**。

| 项 | 值 |
| --- | --- |
| base | `f1f89dff8f80eb688fccf1727cde5eaf8874d750`（rebase 后 `git merge-base main HEAD`；原 base `9897d29`） |
| HEAD(40) | `61712ca49af4210d21f8211a2da4355ca8cbaaad`（rebase 后 v3 代码提交；构建门构建于 docs HEAD `307b9e58`，src 相同） |
| patchHash（`git diff --binary $(git merge-base main HEAD)..HEAD -- src tests \| sha256sum`） | `06239a3e44022baa1e3e97f65992360b453b52d987739dc007ea786ea386958b` / `47,527 B` / `3 文件` |
| 文件数 | 3（`src/EtgMultiplayerBosses.cs` + 2 个 tests 文件；docs 不计入 `-- src tests`） |
| plan（本 PREREG v3） | 回填前：321 行 / 31,088 B / `b94f845f78f8fcc59bdb6e1c8a94f05fa5f1722521848995c5e1930bcb629fe3`；回填后最终版三字段由交付报告给出 |
| 构建事实 | `2026-10-25 06:54:32→06:54:34 +08:00` + gate HEAD `307b9e58` + rsp `f80b99a7567f8181ac1776facc7c29d81018d801ab6f42dd1ac9586a1f70fe7d`；不声称可复现 |

## 11. 原生窗（prometheus 执行，本 lane 不启动 EtG）

- **P0-A（情形 A）**：Gull 原生双端窗里，主机 `BOSS-ANIM` 出现 `fIntroSpr>=0`、`flags` bit3=1、`phase` 在入场期；
  客机同窗口 `BOSS-ANIM` 出现 `introSpr>=0`/`introOn=1` 且与主机同帧/近帧一致；收据必须用 `introSpr` vs `sprite/clip/bodyOn` 区分替身/本体。
- **P0-B（情形 B）**：至少一个非 Gull Boss 满足同样字段对齐；同时 Gull 回归窗不退化。
- **回归**：Meduzi 窗 `meduzi client intro clip started` 仍出现，且 `BOSS-INTRO-NOMAT` 每入场 1 条（预期，不是失败）。
- 原生窗未跑前，本票 P0 不可判；离线门全绿也不能替代。窗口报告必须标明 A 或 B。

## 12. 原生免除与否及理由

**不申请原生免除。** P0 是「客机在原生窗里画出 Gull/非 Gull Boss 的正确入场素材」，离线只能证明代码路径与字段契约，
不能证明渲染结果。本 lane 不启动游戏；窗口由 prometheus 在 GO 后执行。

## 13. 依赖自检（没有新增注册点/协议变更）

- 不新增 Harmony 安装点；`EtgMultiplayerBlobulordPresentation.cs` 的 postfix 依赖 `DrawBossIntroActors` 名称+签名，本票保持。
- 复用既有反射字段：`BossIntroRunning`（`:15`）、`BossIntroPhase`（`:16`）、`GullIntroGun`（`:19`）；不新增反射。
- `MeduziIntroDoer` / `GatlingGullIntroDoer` 为 Assembly-CSharp 公开类型（`decompiled/MeduziIntroDoer.cs:6`、`decompiled/GatlingGullIntroDoer.cs:6`）。
- `tk2dBaseSprite` 的 `spriteId`/`transform.position`/`HeightOffGround`/`renderer.enabled` 已在同一文件使用（`:225-228`），无新 API。
- `CreateRocketSprite`（`src/EtgMultiplayerRocketSync.cs:381`）签名不变；`BossRecordSize=104`、opcode `0x70`、`ProtocolRevision` 均不变。
- 严格字段契约假设双端同构建（见 §7 `old-build-compat`）；部署时两端一起换 DLL。
- 每秒 10Hz 的 `GetComponent<MeduziIntroDoer>()`/`GetComponent<GatlingGullIntroDoer>()` 与既有逐帧 `GetComponent` 同量级，有界。

## 14. 收单形态自评（P0 = 情形 A 或 B 至少一个成立，且字段可对齐）

| 项 | 状态 |
| --- | --- |
| 产品码 + 离线单测 | **已实施**：baseline `checks=40 failures=0`；23 个变异负控全部被捕获；四块冻结 SHA+bytes 命中（822/1267/482/24 B） |
| 编译门（BUILD_EXIT=0 / error CS=0 / warning CS=72） | **已通过**：`BUILD_EXIT=0`、`error CS`=0、`warning CS`=72、`BUILD-OK NOT-DEPLOYED` |
| 五夹具 `-CompileOnly` | **已通过 ×5**：全部 `COMPILE_OK / sources=133 / fixtureIncluded=True / cscExit=0 / error CS=0` |
| P0 原生窗 | **未跑（本 lane 不启动 EtG）** ⇒ 当前**不可收单**；形态 = `BLOCKED(native-window:P0-not-run)`，等 prometheus GO |
| 诚实自评 | 离线通过 ≠ 功能通过；若 P0 没看到 Gull/非 Gull 入场素材，本票不得关闭，转「退回修正」并保留真实读数 |

## 15. 风险与停手条件

1. **Gull 收尾帧校验**：接收侧规则若被写成「`bit3=1` 无条件要求 `introSprite>=0`」，Gull 收尾帧（`bit0=0/bit3=1/introSprite=0`）会让整包被拒 ⇒ 单测 `gull tail...` 先 FAIL，立停。
2. **Gull legacy 还原过度**：若还原把「运行中无 gullAnimator、由自身 sprite 填充的 introSprite」也清回 0，判据③失败 ⇒ 单测/静态负控必须捕获，立停。
3. **肖像相位**：若 E8 未生效，非 Gull Boss 肖像不弹 ⇒ 立停（回归）。
4. **同点叠放**（风险 B）：P0 窗口若只见本体 idle / 替身被遮 ⇒ 按 UNCOVERED 披露，不静默判过；另票处理。
5. **任一冻结块哈希不匹配**：立停，先解释再继续。
6. **主树/其他 lane 被写**：立停并报 sisyphus。

## 16. 版本记录

- epoch 1（2026-10-25）：PREREG 初稿，供 sisyphus 格式门。base 固定 `9897d29`；main 已前进到 `e999d69`（#85 tests/docs），本 lane 不 rebase。
- epoch 2（2026-10-25）：sisyphus `VALID 0 reviewed hits:1`；按裁定撤销 E3、接收侧改方案 B（①只在 `bit0=1 && bit3=1` 时要求 `introSprite>=0`；③④ 未置位允许 legacy 0）。产品码/两个 tests/PREREG 落盘并提交 `245b008`。
- epoch 3（2026-10-25）：按 sisyphus 复核加 E1b（Gull-only legacy 还原，wire 与 base 零差异）与 legacy 0 白名单；提交 `7b20327`，v2 离线门/构建门/五夹具全绿（原始输出仅留档）。
- epoch 4（2026-10-25）：**GO-80g 修正**。`x70Flags` 量具未接线，不能假定 Gull 已通；本 PREREG v3 把「情形 A：先让 Gull 自己通」与「情形 B：非 Gull 泛化」各写成判据，并要求 Gull 在新逻辑下拿到非 -1 `introSprite`。只改 PREREG，未动 src。
- epoch 5（2026-10-25）：sisyphus 批准 v3 实施。`src` 落盘 E1b（`gullIntroFilled`/`genericMaterialFilled` + 无素材清 bit3）与 E2 泛化（Gull 运行中无专属素材时用自身 `actor.sprite`），冻结四块仍 822/1267/482/24 B；提交 `91459ed`。构建门 `BUILD_EXIT=0 / error CS=0 / warning CS=72`、五夹具 `-CompileOnly` ×5 全 `COMPILE_OK`、单测 `checks=40 failures=0`（23 个负控）、route 19/19、`git diff --check` 0。P0 原生窗仍未跑；等 #86 量具先合、v3 合入后由 prometheus 跑 GO-80i（报告须标明情形 A/B）。
- epoch 6（2026-10-25）：按 sisyphus 要求 `git rebase f1f89dff`（#86 已合），rebase 干净无冲突；新 `merge-base=f1f89dff`、新 HEAD `307b9e58`、代码提交 `61712ca4`。patch 三字段不变（`06239a3e…` / 47,527 B / 3 文件），`overlapFiles` 空。rebase 后重跑：构建门 `BUILD_EXIT=0 / error CS=0 / warning CS=72`（DLL 4,476,416 B / `b35a3ef9…`）、五夹具 `sources=133` 全 `COMPILE_OK`、单测 `checks=40 failures=0`、route 19/19；gate 已删（114,823,926 B 释放）。
- epoch 7（2026-10-25）：minos `#317 v3 PASS` 戳 `merge_ok 06239a3e @ HEAD f10b46b / plan 7332f139`；按 minos 三条记录项补 §9.0：C# 40 与门 43 两套计数分开写、`checks=40` 字面钉的同步规则、构建身份三元组与 GO-80i 的 `gate-base=f1f89dff; lane-local` 口径；`epoch_ack` 更新为 51。本次仅改 PREREG（docs），patch 三字段不变。
