# #1290 Meduzi 动画交付与接线

当前组合已在 `12c4cc2a` 落入真实Mod入口；不带覆盖开关的55项和根33例132项通过，独立静态核验无阻断。下文是作者隔离候选的验证边界与历史命令，不代表当前仍缺接线。

隔离树 `C:/Users/admin/AppData/Local/Temp/etgm-meduzi-animation-20261120`，分支 `fix/meduzi-animation-20261120`，基线 `78873e186a3aadd2cdb9cad02b25e5bb90bd2d59`。未提交、未推送、未写 Issue。完整编译、独立核验和 PR 由主代理安排。

## 线上布局

不新增 opcode，不修改记录长度。compat326 由主代理统一；本树没有修改 `Mod.cs` 或 `Protocol.cs`。

| 消息 | 长度 | 内容 | 现有发送策略 |
|---|---:|---|---|
| 0xCD | 24B | 仅 kind3 UnityAnimation 连续采样 | State / UnreliableNoDelay |
| 0xCB | 24B | kind1/2 潜水动作，kind4–11 身体/朝向/覆盖/结束/VFX 命令 | Event / ReliableNoNagle |
| 0xCB | 40B | 原石眼 distortion，原布局不变 | Event / ReliableNoNagle |

24B 的 magic、保留位、revision、seq、enemyId、kind、flags、value、nameKey 均保原偏移；只将命令的 opcode 从 CD 改为 CB。`ValidEvent` 按长度分派准入，`HandleMeduziEvent` 把24B交给动画入口。原 World 白名单、Mod 的 CB 派发/校验和 TransportPolicy 已有对应项，均无需新登记。命令与 Unity 使用独立接收水位；原石眼水位也独立。旧 CD 命令不再通过准入，因此必须随 compat326 统一合入。

可靠有序是现有 Steam 传输策略的语义。本轮没有运行 Steam，也没有扩展 UDP 的可靠性；离线只核了实际产品选路、策略、字段准入、接收水位与消费顺序。

## 主代理必须完成的一处接线

在 `src/EtgMultiplayerMod.cs` 的 `ApplyEnemyBodyFrame` 中，紧接 `bool bossPresentation = ...` 后，将原完整 Meduzi 分支（从 `if (st.guid == MeduziMuzzleGuid && liveAnim == ...` 到 `ReleaseMeduziRootAudio(enemyId);` 后的闭括号）替换为：

```csharp
                if (st.guid == MeduziMuzzleGuid
                    && ApplyMeduziRootFrame(enemyId, st, liveAnim, clip)) return;
```

随后保留原 `if (!bossPresentation && liveAnim != null ...` 分支。辅助方法在 `EtgMultiplayerMeduziBodyAnimation.cs`。它只在专用动作持有时消费同一 clip 的实际速率，intro 的权威 clip 离开时交还；其他 Boss 和普通根路径不变。

本树的根接线尚未落到产品 Mod.cs。两个离线入口的 `-ApplyRootWiring` 只在自有 TEMP 生成的消费者中应用上述明确片段；结果明确记 `rootWiringOverlay=true`。主代理合入接线后，应不带该开关运行，核验真实接线。

## 与 #1287 / #1291 测试融合的精确范围

以下行号以本隔离树为准；共享测试由主代理融合，不整文件覆盖其他工作者的修改。

| 文件/位置 | 本轮唯一所需改动 |
|---|---|
| `tests/EnemyBodyAnimationClockTests.cs:133` | 在 `meduziBodyReplays` 后补 `enemyStates`（`Dictionary<int, EnemyState>`）及 `meduziPendingBody`、`meduziUnderwaterSamples`、`meduziUnitySamples`（三个 `Dictionary<int, object>` 桩）；若 #1287 已补同名字段则复用。 |
| `tests/EnemyBodyAnimationClockTests.cs:285` | `MeduziOwnership` 中，`clientMeduziIntroStarted = true` 后补 `plugin.clientMeduziIntroId = 1;`。 |
| `tests/EnemyBodyAnimationClockTests.cs:467` | `MeduziIntroExit` 中，创建 `state` 后补 `plugin.enemyStates[4] = state;`。 |
| `tests/test_enemy_body_animation_clock.ps1:31` | Meduzi 产品方法抽取列表增加 `'bool ApplyMeduziRootFrame'`，这是根接线后编译所需。 |
| `tests/test_enemy_body_animation_clock.ps1:5`、`:16` | 可选 `-ApplyRootWiring` 参数及仅修改生成消费者的覆盖层；主代理已完成真实接线后可不纳入该覆盖层，实际复跑不带开关。 |
| `tests/test_enemy_body_animation_clock.ps1:48` | 保存编译与执行原始输出到 `compile.log` / `result.log`，保留退出码；与 #1287 的日志实现融合。 |
| `tests/test_boss_animation_clock_trace.ps1:25` | 只在 MeduziAnimation 成员抽取列表增加 `'meduziUnderwaterSamples'`。 |

`tests/BossAnimationClockTraceTests.cs` 没有任何差异，不涉及 #1291 双子断言。新增 `MeduziAnimationSyncTests.cs` / `test_meduzi_animation_sync.ps1` 是独立的 Meduzi 回归入口。上述范围可用 `git diff -- tests/EnemyBodyAnimationClockTests.cs tests/test_enemy_body_animation_clock.ps1 tests/test_boss_animation_clock_trace.ps1 tests/BossAnimationClockTraceTests.cs` 直接查看；组合后的实际消费者回归和独立核验由主代理安排。

## 产品变化

- 一次性命令与连续 Unity 姿态分流；迟建时所有动作及潜水共用按到达顺序消费的 pending 列表。已有 pending 时新到命令也排队，防止新结束命令先执行、随后旧动作又起播。移除实体时丢弃本具待处理命令和采样，换层清两水位。
- intro 依据根快照的实际 `intro` clip/帧/速率接管，不在 CameraIntro/InitialDelay 的 idle 阶段抢播；首次从权威帧起步，重复调用不重置小数时钟。
- `BehaviorSpeculator.Update` finalizer 只恢复作用域，不返回 null 抑制异常。
- 同次视觉采样复用已遍历的 underwater 列表；日志 key 仅输出时构造；删除没有消费者的 `meduziPending` 数组。没有新增长期资源缓存。

## 原生合同与离线范围

直接抽取主仓 `decompiled/AIAnimator.cs` 的 FpsScale、IsIdle、EndAnimation/EndAnimationIf、GetFps，`tk2dSpriteAnimator.cs` 的 ClipFps、UpdateAnimation、SetFrameInternal，以及 GameActorFreezeEffect 的实际减速公式/写入语句。Unity 对象、资源库、Play 入口和动画完成通知是边界桩，不能作为 Unity/资源像素验收。finalizer 使用本机 BepInEx 的真实 Harmony 安装到夹具 BehaviorSpeculator.Update，核原异常对象与正常/嵌套作用域。

入场合同：GenericIntroDoer 在 preIntroAnim 后设置运行标志，CameraIntro/InitialDelay 后才进入 PreIntroAnim 播 introAnim。SpinAttackBehavior 的 PlayUntilFinished → PlayVfx → spin_end/StopVfx 和 MeduziUnderwaterBehavior 的 dive → surface → EndAnimationIf 是命令顺序依据。

## 结果与复跑

最终同一组55项：旧源 `78873e18` 编译成功、38项失败；修后加明确根接线覆盖层55项全过。覆盖十类命令可靠策略/事件准入、跨通道水位、重复/旧序、错通道拒绝、石眼兼容、迟建动作与水下命令顺序、移除/清场、37.5%/75%积冻及解除、换clip、intro中段接入、交还、Harmony异常/嵌套作用域、三个潜水变体共享crawl引用与活跃引用选择。普通根既有15例82项通过；Meduzi诊断 unset/0/1各23项通过；visual诊断三模式各2项通过。

接线负控：修后源码不加覆盖层运行，同55项有5项失败，全部落在专用速率及intro交还，确认真实 Mod 接线仍是必需工作。opcode 入口检查219个值全部可达，策略 reasons=0；未新增消息号。

结果根均在 `C:/Users/admin/AppData/Local/Temp/`：

- `etgm1290-final-red-20261120/result.log`、`result.json`：55项/38失败。
- `etgm1290-final-green-20261120/result.log`、`result.json`：55项/0失败。
- `etgm1290-body-final-20261120/result.log`：82项/0失败。
- `etgm1290-trace1-20261120/meduzi-{unset,0,1}.log`：各23项/0失败。
- `etgm1290-visual1-20261120/meduzi-visual-{unset,0,1}.log`：各2项/0失败。
- `etgm1290-unwired-20261120/result.log`、`result.json`：未接根消费者55项/5失败，保留为整合负控。
- `etgm1290-opcode-20261120/result.log`、`result.json`：219可达、0 unreachable、策略0 reasons。

早期结果保留：red1 缺 Harmony 的运行依赖，编译成功但 CLR退出异常，不算产品红例；补齐依赖后的 red2 为43项/33失败。green1 的遍历读取计数期望误写3，真实单遍为2，修正该计量后重跑；green2/red3 为49项/0与38失败。最终55项另外补嵌套作用域和三个潜水变体，旧失败日志未覆盖。

```powershell
pwsh -NoProfile -File tests/test_meduzi_animation_sync.ps1 -OutputDirectory <全新绝对TEMP目录> -NativeRoot <主仓decompiled> -HarmonyPath <游戏BepInEx/core/0Harmony.dll> -ApplyRootWiring
pwsh -NoProfile -File tests/test_meduzi_animation_sync.ps1 -OutputDirectory <另一全新绝对TEMP目录> -NativeRoot <主仓decompiled> -HarmonyPath <游戏BepInEx/core/0Harmony.dll> -BaselineRevision 78873e18
pwsh -NoProfile -File tests/test_enemy_body_animation_clock.ps1 -OutputDirectory <全新绝对TEMP目录> -ApplyRootWiring
pwsh -NoProfile -File tests/test_boss_animation_clock_trace.ps1 -OutputDirectory <全新绝对TEMP目录> -Suite meduzi
pwsh -NoProfile -File tests/test_boss_animation_clock_trace.ps1 -OutputDirectory <全新绝对TEMP目录> -Suite meduzi-visual
```

未游戏、未部署发行、未用WINDOW。未宣称完成全产品编译、独立核验或PR交付。

清理 **BLOCKED**：已只读核验本轮各 `etgm1290-*` 明确输出根的绝对路径和祖先、无重解析点、归属 `BUILTIN/Administrators`、无活动测试进程；生成物仅为本轮编译输入、EXE及Harmony/Cecil/MonoMod运行依赖副本。随后的PowerShell原生删除命令被自动审批审查拒绝，原文仅 `blocked by policy`，命令未执行，没有换方式重试。所有原始日志/结果及生成物暂留以上TEMP根；当前源码隔离树供整合使用。不触碰local、正式插件、游戏资源、存档、.codegraph或他人产物。
