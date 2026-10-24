# #84 Meduzi 续接提示词（2026-10-25）

请继续 Gitea **#84 Meduzi 全阶段原生表现同步**。当前不是干净起点：已有用户接受成果、已同步的电梯夹具，以及**未提交、未实机验收的 Scream2 WIP**。先准确接续，不要重做已接受项，也不要把 WIP 当成完成。

## 一、先读与核对

1. 工作目录：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`。
2. 读游戏父目录和仓库 `AGENTS.md`、`README.md`、`docs/current/PROJECT_STATUS.md`、`docs/current/NEXT_GOAL.md`。
3. 必读当前记录：
   - `docs/current/issue84-progress-20261025.md`
   - `docs/current/issue84-meduzi-coverage.md`
   - `docs/current/boss-presentation-native-sync-lessons-20261024.md`
   - `docs/current/boss-presentation-sync-universal-prompt.md`
4. 读 Gitea #84 正文、最新评论、相关里程碑和最新提交，尤其评论 7646/7647/7648/7650；不要把父 #315 当成新的工作清单。
5. 执行 `git fetch origin`，核对 `HEAD`、`origin/main`、完整 `git status --short` 和实际文件。记录时同步基线为 `c535c15adf704300d46bca2b0fad98d50ee27e52`，但后续必须以实时远端为准。
6. 有 `.codegraph` 的产品代码先用 CodeGraph；原生实现读 `decompiled/`，不能按类名、资源名或截图猜。PowerShell 使用既有 PowerShell 7 `-NoProfile`。
7. 不 reset、不 rebase、不覆盖或全量暂存他人/既有 WIP。混合文件必须逐段审核。

## 二、必须保留的接受结论

- 身体攻击动画及真实 `spin_start → spin → spin_end/spin_out`；不要重走 bank/弹幕名推断身体动画。
- Goop 新 circle/ring/line 直接原生创建；用户已确认“毒液正常了”。
- 转圈枪口来自 `AIAnimator.OtherVFX` 的 `SpinAttackBehavior.spinVfx`，客户端原生 `PlayVfx/StopVfx`，停止实际归零；用户已确认无残留。
- Intro、`die → Shatter()/burst`、boss record **104B**、Revision **139**、既有 `0xCA–0xCD` 和 **24-byte `0xCD`**。
- 不减少弹丸/特效，不隐藏最终帧，不部署正式插件，不关闭 #84。

## 三、固定测试边界

- Boss 夹具使用 `tests/fixtures/boss-presentation-template/` 生成独立 `boss-presentation-<boss>-room`，在对应 Issue 登记精确名称、目录、配置、wrapper 和回执。
- 必须从一层反复调用原生 `ElevatorDepartureController` 到目标层，双端集合后通过真实 Boss 门；**不打普通小怪**。
- 禁止用 `RunFloorProgression`、普通房清怪、直接改楼层、`LoadCustomFlowForDebug` 或 `-StartFloor>1` 替代。
- **角色攻击逻辑不变**：保留 #84 的 `PlayerController/Gun`、瞄准、移动、原生扳机、弹道伤害、`HealthHaver` 死亡/移除；不得另写 `CombatTick` 或直接伤害。
- 默认观察器保持 `INCOMPLETE`；交通、击杀、进程 exit 0 不是表现通过。

## 四、本轮优先：先复核 Scream2 当前 WIP

当前私有编译候选 `local/issue4-20261025-013024887-8d9ab476/`，SHA256 `3BF5E79ABE6D959843520C2FDC1583E2D8E053C644DC80B33CCA01AB9CE4C966`，仅完整源码编译通过，未获电弧实机接受。

先读：

- `decompiled/MeduziScream2.cs`
- `decompiled/BulletArcLightningController.cs`
- `decompiled/UVScrollTriggerableInitializer.cs`
- `decompiled/Brave.BulletScript/Bullet.cs`
- `decompiled/AIBulletBank.cs`
- `src/EtgMultiplayerMeduziProjectileVisuals.cs`
- `src/EtgMultiplayerProjectiles.cs`
- `src/EtgMultiplayerProjectilePooling.cs`
- `tests/test_meduzi_scream2_arc.ps1`

原生真源是 `MeduziScream2.TimedBullet → Initialize`：同弹丸 LineRenderer 16 点、宽 1、`Global VFX/ArcLightningMaterial`、初始半径 0.25；Update 增长且无 24 上限；弹丸 Despawn 时 `OnDespawned` 注销。客机禁用原生 `UpdateCollision`，不得新增第二伤害源。

先处理已确认问题，而不是直接宣称可验收：

1. `meduziProjectilePending[id]` 与 `meduziProjectileLatest[id]` 单槽会让 UV 和 arc 互相覆盖；保留每类必要事件及原生 Trigger/Reset 顺序。
2. 当前 age 没有用于几何、寿命或延迟补偿；不要把字典存在当时相证据。量化采样/排队/网络漂移，并区分弹丸脚本帧与电弧墙钟。
3. 复核首次 Initialize/Draw 的原生时序，以及后续包跨 0° 的真实行为；不把已归一化的原生 Initialize 误报为 bug。
4. 退休必须落到真实对象：正常 Vanish、显式移除、会话清理和池复用后，LineRenderer/controller 不残留、不复活；不能只清字典或只记录调用。
5. 当前源码契约检查为 16/16，wire 27/27、身体/VFX 13/13；保留反例，不把文本检查当成 Unity 通过。

## 五、实机证据要求

- `build/issue84-scream2-native-01/` 是失败/未完整观察窗：没有 kind=2 电弧样本，不能算 Scream2 通过；UV 日志也不能代替电弧。
- `tests/fixtures/boss-presentation-gorgun-room/RealPlayBossPresentationGorgun.cs` 当前定点观察**尚未编译/启动**。先审查：
  - 它调用原生 `MeduziScream2.TimedBullet`，不是自然 `BehaviorSpeculator` 触发证明。
  - `SeenA/SeenB` 是各进程自己的静态字段，不能在一个进程内合并成双端 PASS。
  - 定点单颗弹不能替代完整 Scream2 的 16×64 弹幕、真实 selector/ShootPoint 和完整 N2。
- 使用新构建的源码绑定候选、`go_precheck` 和既有原生入口，同候选 A/B；核对候选与实际加载 hash。不得混用旧候选日志。
- 证据链必须是：真实原生触发 → 网络事件 → 客户端真实 LineRenderer/材质/坐标/时相 → 原生 Vanish/Despawn 后销毁 → 池复用不复活。
- 对 UV Trigger/Reset 与 arc 交错、arc 先于 replica 到达做负控；同时验证客机没有第二次电弧伤害。
- 截图只作最终目视复核；没有实际对象/几何/材质/退休证据就保持 `INCOMPLETE`。
- 性能另行测量，不把本窗长帧直接归因为产品，也不以减弹/隐藏特效换性能。

## 六、未完成清单与收尾

Scream2 未闭合前，不把水下、crawl、材质/gun 时序、StoneEyes、UV reset、水/屏幕/UI、音频音乐、退场组合、多客户端和性能称为完成。不要重新扩展通用夹具代替产品实现。

每项完成后立即更新 #84：实际源码/候选身份、A/B 证据、失败与未覆盖项。每轮按实际依赖清理临时输出并记录前后占用；`local/` 只能按 `tools/prune_local.ps1` 的规定流程处理。保留活动候选，不碰正式插件、存档和配置。

最后审核限定 diff，使用 `tools/sync_gitea.ps1` 提交明确路径，消息含 `refs #84`，核对 `HEAD == origin/main`。不提交凭据、游戏程序集、缓存或大型原始日志。

**请先回读并报告实时基线、当前 Scream2 WIP 和单槽/时相缺口，再实施最小修复与证据收集。若用户只要求提示词或进度记录，先交付文本，不自行进入实现。**
