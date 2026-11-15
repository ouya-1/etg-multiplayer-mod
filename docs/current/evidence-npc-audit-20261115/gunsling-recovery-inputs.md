# Gunsling 指定枪恢复：冻结输入与边界

基线 `e1e97d57`，隔离树 `etgm-npc-gunsling-recovery-20261115`，分支 `fix/npc-gunsling-recovery-20261115`。本轮只实现任务枪语义的保存与恢复，专项 [#1047](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1047)，所属 NPC 总审查 #10。Dewey 已完成独立执行，主线确认 Erdos 限定核接受；作者未编译或运行测试，不把静态审查记作执行通过。协议由主线与 Truth #1046 组合协调，未使用 WINDOW。

## 实际调用链

- `decompiled/HutongGames.PlayMaker.Actions/SpawnGunslingGun.cs:10` 取 TalkingPlayer（空则 PrimaryPlayer），`:17` 调用 `LootEngine.TryGiveGunToPlayer`，`:20`–`:26` 设置不可丢、不可卖、`IsMinusOneGun=true` 并绑定 checker 的枪与 prefab。原生源码仅此处写 `IsMinusOneGun=true`。
- `decompiled/PickupObject.cs:448` 的原生序列化为空；`decompiled/Gun.cs:5616`/`:5632` 只处理 recharge cooldown 和 `IGunInheritable`，`:5648` 的 `CopyStateFrom` 也仅复制 cooldown。当前产品没有另存这三个字段的路径。
- 实际资源核读：`shared_auto_001` 的 `GunslingKingShittyGunTable` 给出 31/378/26/197/541；`brave_resources_001` 中五个 prefab 都为可丢、可卖、`PreventSaveSerialization=0`。所见附属组件没有替这三个字段补序列化。此为只读资产证据，不是 Unity 执行；资源、反编译原文和二进制不入仓。
- `src/EtgMultiplayerRecoveryState.cs:117` → `CaptureRecoveryEquipment` → `CapturePickupStateCore`；inventory codec 包住 pickup codec。`:368` 的 `MountRecoveryGun` 从数据库 prefab 挂枪，调用真实 `ApplyPickupState` 和原生反序列化；完整 `ApplyRecoveryInventory` 最后再次应用保存的装备状态。
- `CheckGunslingChallengeComplete.cs:105` 的成功与 `:142` 的失败均调用 `GetRidOfSuppliedGun`。`:150`–`:170` 按当前 `AllPlayers` 库存的 **marker + journal display name** 清枪，依赖 `GunToUsePrefab`，不要求当前枪等于旧 `GunToUse`。因此恢复后的新枪只要保留标记，且原生 checker prefab 上下文仍有效，就能被原生结果路径清掉。
- 原生 `GunInventory.AddGunToInventory` 遇已有同 ID 枪会复用，测试不构造同一库存中不自然的同 ID 双枪；普通同 ID 对照放在另一个原生玩家库存。

## 产品变化

唯一产品文件 `src/EtgMultiplayerPickupState.cs`：capture 从实例 `IsMinusOneGun` 写 `flags` 的 `0x10`；decoder 允许低五位，仍拒绝 `0x20/0x40/0x80`；Apply 恢复 marker，为 true 时恢复不可丢、不可卖。不按枪 ID 推断、不泛化其它 Gun 状态。高位为零的旧记录继续用数据库 prefab 原有的丢卖规则，不强写可丢/可卖。

该语义同时适用于调用真实 `ApplyPickupState` 的现有装备入口，不修改 RecoveryJournal、Commit、Reconnect、挑战房间实现或协议号。旧程序会拒绝带新位的装备状态；主线需分配兼容版本，新程序仍能读取旧零高位库存。

三个既有消费者的 Gun 替身仅补新增成员：`EquipmentStatePrimitiveTests.cs`、`MetronomeRecoveryTests.cs`、`RainbowLootTests.cs`。在本基线所检的现有 pickup codec 用例中未找到以 bit16 为非法值的断言；保留原有非法 tag/截断等负控，并在 primitives 及新专测中明确用 32/64/128 拒绝非法位，不把 16 再当非法。

## 专测来源与判据

入口 `tests/test_npc_gunsling_recovery.ps1`，夹具 `tests/NpcGunslingRecoveryTests.cs`。runner 提取方法体，不修改产品或原生方法体，不用保存值帮 prefab 克隆替身恢复 marker。

- 产品：真实 capture、pickup/inventory 编解码、asset validation、MountRecoveryGun 和完整 ApplyRecoveryInventory；Ox capture helper 也从当前产品提取，additionalItems 为空。依赖当前 RecoveryState；后续组合源码变化另记检查，不能用本树结果覆盖新组合。
- 原生：Spawn.OnEnter、LootEngine.TryGiveGunToPlayer、PickupObject/Gun 序列化、CopyStateFrom、Succeed、Fail、GetRidOfSuppliedGun、GunInventory.DestroyGun。runner 将方法放入 fixture partial 类型，`GunInventory` 容器名映射为 fixture `Inventory`，方法体不变。
- 生命周期矩阵：host/client 字段路径 × 成功/失败 × 同玩家/新玩家。每次用真实 Spawn 标记，再 capture → 双层 codec → 真实 ApplyRecoveryInventory，用旧 checker 的 stale GunToUse / 原 prefab 走成功或失败，检查恢复新枪清除与其他玩家普通同 ID 枪保留。
- 普通同 ID 枪与旧零高位库存保持原丢卖规则；额外不可丢卖 prefab 控制组确保未被强制放开。非五 ID 的合成枪只检语义独立性，不冒充真实选枪资源。
- bit16 与低位组合可解码，32/64/128 仍拒绝；原生序列化独立控制证实只回填 cooldown，不回填任务 marker 或限制。

边界：Unity 对象、挂枪创建/同 ID 复用、FSM action lookup、随机选择 prefab、UI/统计容器和通知是替身；未跑原生随机选枪、付款、战斗触发、保存文件 I/O、网络、实机。统计容器替身只观察真实 Succeed/Fail 的调用。测试保留 checker prefab 上下文；新玩家不代表新进程恢复了完整 NPC FSM、任务状态、目标房间或奖励资格。`GunToUsePrefab` 丢失时原生清枪直接返回，仍是另一事实缺口。

## 独立执行结果（2026-11-15，Dewey）

首轮旧版在 runner 第133行遇 `List.Add` 的 `-replace` 表达式缺括号，报 `Cannot find an overload for "Add" and the argument count: "2".`；compileExit/testExit 均为空，属于编译前基础设施阻断，不计行为红。作者仅补表达式括号后重新冻结，产品与判据未改。原记录保留在 `C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-recovery-run-23900698eaa34c27826c1d6261c01ab5\result.json`。

| 真实产品输入 | cases / checks / failures / errors | compile / test / runner 退出 | 编译 errors / warnings | 结果目录（均在 `C:\Users\admin\AppData\Local\Temp\`） |
| --- | --- | --- | --- | --- |
| 旧版 `e1e97d57` | 11 / 165 / 40 / 0 | 0 / 1 / 1 | 0 / 10 | `etgm-npc-gunsling-recovery-run-ad6e843adc9b4bba9e43c20f70fe0466` |
| 冻结候选 `WORKTREE` | 11 / 165 / 0 / 0 | 0 / 0 / 0 | 0 / 10 | `etgm-npc-gunsling-recovery-run-42e1af7c6bc940a5af0f47ba85cd0dd6` |

三次报告的 cleanup 均为 `SCRATCH_REMOVED_LOGS_RETAINED`；独占目录保留 JSON 和已生成阶段的日志。旧40项行为失败照实保留，新结果不覆盖首轮阻断或旧版失败。作者本轮只读上述 JSON/日志核录，不重跑。限定接受不包含完整 NPC FSM/任务、付款/战斗/奖励恢复，也不代表 Unity、网络、实机或后续主线组合编译通过。

## 独立执行入口（已由 Dewey 执行，命令留作来源）

在 PowerShell 7 中使用 `-NoProfile`；以下两次各自生成新独占 TEMP 输出，不覆写前次。先基线，再候选，出现编译/提取/运行阻断先回传，不把它计作行为红。本轮已完成，不安排重复执行。

```powershell
$gunslingTree = 'C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-recovery-20261115'
$nativeRoot = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled'
pwsh -NoProfile -File "$gunslingTree\tests\test_npc_gunsling_recovery.ps1" -DecompiledRoot $nativeRoot -SourceDirectory $gunslingTree -SourceRevision e1e97d57
pwsh -NoProfile -File "$gunslingTree\tests\test_npc_gunsling_recovery.ps1" -DecompiledRoot $nativeRoot -SourceDirectory $gunslingTree
```

首行报告 `NPC_GUNSLING_RECOVERY_OUTPUT=...`，目录默认 `%TEMP%\etgm-npc-gunsling-recovery-run-<随机GUID>`。保留 `result.json`、`compile.log`/`compile.err.log`、`run.log`/`run.err.log`（仅发生相应阶段时）。结果分别记录 compileExit、testExit、cases/checks/failures/errors，不设置“预期红自动通过”。退出 1 为行为失败，异常退出 2 或 runner 抛错与行为失败分开看。只有 compile=0、errors=0 的正常行为结果才可解释红绿；实际数量以独立执行为准。

runner 只清本次生成的两个提取源、fixture 副本和 exe；删除前核绝对路径、祖先重解析点、ACL owner、自有进程结束与活跃消费者。不能确认则 cleanup=BLOCKED，不绕保护、不碰旧目录、`local/`、正式插件或资源。作者未生成任何运行目录。

## 另行待办：临时挑战最小支持方向

最终交付组合与#1046共用wire255/compat291/plugin0.291.0，已保并行武器/隐藏入口。f25bd914独立完整编译494源、18引用、63PNG，0错误/102警告、compiler/runner均0；输出`%TEMP%/etgm-npc-truth-hidden-candidate-fe02b30c90914a0494e8012ecc7f7254`，compile清、DLL保当前候选。后续只改测试/文档，未重复已结束局部。此组合不提升新进程任务FSM缺证。

PR1055已合入，#1047按限定源码/离线3/3关闭，源码已合入、实机未验；父#10与临时挑战/完整任务恢复剩余审查保持开放。

`CheckGunslingChallengeComplete.OnEnter` 的 DAISUKE 分支只设置本机 temporary mode/target；现役 `ChallengeRooms` 禁止本地原生 EnteredCombat/Update，由 host root 驱动共享组。`ChallengeRoomTransport` 的 host snapshot 会改写 client mode，client 上行只有现有 profile/overheat/blob 等消费事件，缺客机接受此任务的通知。反证：host 发起时已有目标房过滤、远端占房组与 modifier 同步，不能说完全不支持。

后续最小实现至少需接通两处：从真实接受后的 action 上报本层目标房到 host 的现有组驱动；让组的 temporary mode 与目标房能够跨 snapshot 保留。已有 GroupRecord 含 Room/Generation/Mode 可复用，但接收处目前要求 record.Mode 等于全局 root mode，不能只加一次上行后就宣布完成。普通 Daisuke root 与 temporary target 的共存、结束/离层撤销仍需定案，避免直接覆盖全局常驻模式。付款、个人任务结果、奖励和原版“目标房清空即可完成”规则保留；不能新增付款人必须在场/击杀规则，也不以禁客机全部 King 服务代实现。本轮不修改此链。
