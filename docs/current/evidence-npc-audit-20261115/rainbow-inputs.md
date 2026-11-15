# Rainbow 入口箱独立夹具交接

2026-11-15，refs #1026 / #10，承接既有 #534 的个人奖励边界。测试树 `etgm-npc-rainbow-tests-20261115`，基线 `9b7ee216`。作者只编写夹具；Faraday独立执行旧版112项/36失败→0380候选113/0，随后最终Ark/Ox组合9737802c及新适配夹具为9场景177/0，旧失败保留，未重跑旧版本。实现、编写、执行与独立静核分开；不是实机验收。

冻结文件为 `tests/NpcRainbowModeTests.cs`、`tests/test_npc_rainbow_mode.ps1` 和本文。产品输入是另一树 `etgm-npc-rainbow-entry-20261115`：当前 `83f329ca`，wire255/compat288/plugin0.288.0，已含client续局raw偏好修复、Ark/main及Ox整合；主线交接确认Floors与 `f4874836` 相同，后续新增涉及Recovery。runner从所选源码读取版本，不硬编码兼容号。旧版仍可选择 `9b7ee216`，不为它补造Rainbow或Ark实现；旧对照与已完成测试均不因本适配自动重跑。

## 已有实测引用与本次状态

| 历史输入 | cases/checks/failures/errors | compile/test/runner退出 | 编译错误/警告 | 独占结果路径 |
| --- | --- | --- | --- | --- |
| `9b7ee216` | 8/112/36/0 | 0/1/1 | 0/9 | `%TEMP%/etgm-npc-rainbow-mode-8309cdc43a6d4c24b9a02559dd946f35/result.json` |
| `0380b5c3`（Faraday交接的产品WORKTREE） | 8/113/0/0 | 0/0/0 | 0/9 | `%TEMP%/etgm-npc-rainbow-mode-830cc3ae4ede4c8880b4ddaba00c668f/result.json` |

两份同目录 `run.log` 均有完整NPC-RAINBOW summary，实际context恢复场景分别为22 checks/8 failures与22/0。两份result均记录 `cleanup=SCRATCH_REMOVED_LOGS_RETAINED`，编译与测试子进程已退出、无超时；本轮没有再清理这些目录。修后result自身记录 `sourceRevision=WORKTREE`、compat287/plugin0.287.0，`0380b5c3` 的提交归属来自执行者交接，不把WORKTREE字段解释为提交身份证明。

Ark适配在9737802c首次独立运行：**9场景、177检查、0失败/0错误，compile/test/runner均0，局部编译0错误/10警告**。新增Ark/Rainbow位共存64项、实际续局context22项全过，另列3项SOURCE_ONLY均成立。结果`%TEMP%/etgm-npc-rainbow-mode-6b1fb6f4ab294bc8bbe05298ebf426e5/result.json`；scratch已清、日志保留、子进程正常退出。Rainbow复用已有native.rainbow，不增磁盘字段；Ark整合已带format13，不将历史布局结论扩大为整个组合不变。

最终Bowler/Ox源码组合4decf360完整编译**492源、18引用、63PNG，0错误/102警告，退出0**。结果`%TEMP%/etgm-npc-rainbow-candidate-b4203e26c0074104b4768a65abc95c0e/result.json`，compile已清、DLL保留当前候选；至9737802c仅文档/测试变化，无需重编。此前0380的490源及f4874836的491源构建保留各自归属，不冒充最终组合。未用WINDOW，N/T不适用。

交付前并入并行铲子单行修复，e3cbab87再次独立完整编译492源/18引用/63PNG，0错误/102警告、退出0；结果`%TEMP%/etgm-npc-rainbow-candidate-5a7b55166fd34c5a9eb3e92f9bdc4f23`，compile已清、DLL保当前候选。NPC局部未重复。PR1040已合入，#1026/#1035按限定源码/离线3/3关闭，源码已合入、实机未验，父#10开放。

## 实际执行对象

- 完整提取所选产品 `InstallFloorHooks`、`BuildFloorDescriptor`、`AcceptFloorDescriptor`、`SendEarlyFloorDescriptor`、`BeginHostFloor`、`IsClient`、`IsPastScene`、`FloorDestinationAvailable`，以及真实描述符/常量、BossRushRoutes 和 FoyerLobbyRules.Count；不复制实现为另一份测试算法。
- 所选源码存在 `ValidPastRoute` 时，额外提取完整真实 `ValidPastRoute`、`ArkResetPlayersPrefix`、`pendingArkReset`、`clientArkReset`。runner据此定义 `NPC_RAINBOW_ARK`，只控制新增场景是否编译，不替换产品方法。旧 `9b7ee216` 无这些成员，明确输出 `NOT_APPLICABLE ark-rainbow-flag-coexistence`，不计该场景通过；原Rainbow缺hook仍应行为红。
- 完整提取 `ApplyCheckpointNativeContext` 与实际 `CheckpointNativeContext` 类型。以主机/客机本地偏好和检查点相反为输入，在真实恢复方法之后检查raw偏好、当前getter及离会getter；同时确认主机仍恢复raw，客户端的其它模式/RunData/商店/Turbo设置仍执行。没有以手写rainbow赋值代替恢复方法。
- 整个可选 `EtgMultiplayerRainbowMode.cs` 原样编译。旧基线缺文件时不注入假hook，不给旧FloorDescriptor补rainbow字段；夹具通过反射访问可选字段，让旧源码正常走到行为失败。真实 `InstallFloorHooks` 在真实 Harmony 中给提取的原生 getter 安装补丁。
- 指定反编译根 `GameStatsManager.cs:96` 的完整 `IsRainbowRun` 属性，getter 仅加 NoInlining 供CLR补丁使用，保留Foyer/Tutorial/CharacterPast前置排除。
- 同根 `Dungeonator/Dungeon.cs` 的 **Dungeon.Regenerate**（当前方法起始346行）中505行的唯一 `if (GameStatsManager.Instance.IsRainbowRun)`：整条if语句由语法树提取到薄wrapper执行。其原生分支使用入口teleporter或可用位置，调用Chest.Spawn，设置IsRainbowChest并BecomeRainbowChest。不是整个Regenerate协程实跑；runner记录实际读取路径、方法和行号。
- 完整提取同根 `ArkController.ResetPlayers`（当前492行），添加NoInlining，由真实InstallFloorHooks安装实际ArkResetPlayersPrefix。场景通过原生ResetPlayers调用前缀，不以空前缀或自写pending规则代替。玩家factory reset/health/input是替身；实际客户端reset消费、Ark瞄准与选路协程不在本套运行范围。

## 用例范围与替身

原八个具名场景保留：真实安装；host彩虹/client普通；反向偏好；early与Begin从raw toggle捕获；原生排除/离会本地回退/入口位置；restart/resume/boss/clone报文；非法标志；实际续局context恢复与raw偏好。Ark源码另增一个 `ark-rainbow-flag-coexistence` 场景。`-Case CheckpointContext` 仍只运行真实安装和续局场景。两端在同一CLR进程切换独立plugin、GameManager与GameStatsManager实例；传输sink直接传递真实Build生成的报文给真实Accept。包含重复世代、旧世代/旧epoch不回退、新描述符切换、resume位按peer、clone准备和既有restart输入锁。

新增场景的路线来源为原生 `ArkController.cs:423` CoopCultist分支（IsCoopPast=true、ResetPlayers、fs_coop）及`:429` Gunslinger分支（IsGunslingerPast=true、ResetPlayers(true)、tt_bullethell）。使用对应 `(pastMode,arkReset)=(1,1)/(2,2)`、bossRushMode=0，由实际ValidPastRoute与FloorDestinationAvailable确认可接收。楼层目录/索引是明确夹具输入：castle/tt5/bullethell的主线表、独立fs_coop custom条目，不是安装资源目录验收。检查彩虹/restart四种bit组合在packet24中变化不覆盖packet7，真实Build→Accept→Build保持两字节，主机Begin保rainbow捕获且清pendingArkReset，客户端只在继续同会话且玩家存活时登记reset。restart组合只证明描述符契约，不声称原生Ark会触发全套这些组合。向普通castle带reset的非法路线由真实校验拒绝。

Chest.Spawn/BecomeRainbowChest、Unity对象、位置搜索、网络运输、加载调度、无关hook、商店恢复及描述符reset依赖均为替身。入口分支会实际调用这些sink，但不证明游戏里已生成/渲染箱、双机时序或完整Dungeon生命周期。离会通过连接/会话状态切换模拟，不证明真实断线收尾；续局由实际恢复方法设置主机raw，客户端raw必须保持原偏好。八选一/领取沿用#534，未重复实现或验证。

Checkpoint编解码只对真实 `DecodeHostCheckpoint` 中先读native、再将native.rainbow赋给floor的语句做具名源码断言；同时检查真实native boolean读写保留、EncodeHostCheckpoint没有额外写floor.rainbow。它们单列为 `sourceChecks/evidence=SOURCE_ONLY`，**checkpointDecodeExecuted=false**。新增的实际context恢复另记 `checkpointNativeContextExecuted`；夹具先用真实Accept安装描述符，再调用实际Apply。完整生产caller未执行，**checkpointCallerExecuted=false**；真实caller的先后由独立静核确认，不将夹具顺序冒充调用链证据。完整磁盘布局、库存恢复和存档仍缺运行证据。

## 独立执行命令（本轮未运行）

在测试树中，每条用独立PowerShell7进程。下列保留修前/修后复现入口；旧对照与历史已完成轮次不要求重跑，独立执行者仅按主线选定的新冻结候选执行：

```powershell
pwsh -NoProfile -File .\tests\test_npc_rainbow_mode.ps1 -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -SourceRevision 9b7ee216
pwsh -NoProfile -File .\tests\test_npc_rainbow_mode.ps1 -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-rainbow-entry-20261115'
```

SourceDirectory是产品仓根，不是src。两轮使用同一份本测试树夹具；不调用Daisuke旧112项。没有默认批量变异扫描。修前必须是compileExit=0、有完整NPC-RAINBOW summary、testExit=1且failures>0/errors=0才称行为红；编译、解析、安装异常或缺summary记ERROR。修后要求testExit=0、failures/errors=0，并分别读取SOURCE_ONLY结果，不能提升替身边界。

续局一行修复的定向红绿使用以下入口；`9f76f241` 的既有完整构建不重跑，也不把旧构建当新条件的编译结果：

```powershell
pwsh -NoProfile -File .\tests\test_npc_rainbow_mode.ps1 -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -SourceRevision 9f76f241 -Case CheckpointContext
pwsh -NoProfile -File .\tests\test_npc_rainbow_mode.ps1 -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-rainbow-entry-20261115' -Case CheckpointContext
```

runner默认独占 `%TEMP%/etgm-npc-rainbow-mode-<guid>`，不使用hash/manifest。输出 `NPC_RAINBOW_OUTPUT`、`NPC_RAINBOW_RESULT`，保留result.json、compile/run stdout与stderr。记录编译/测试/runner退出、编译错警告、checks/failures/errors和子进程终止状态；准备/编译/运行均在try/finally内。清理核独占绝对路径、祖先/文件重解析点、所有者与消费者，只删本轮登记的源码/EXE/依赖副本；受阻记BLOCKED，不清旧产物/local。未用WINDOW。
