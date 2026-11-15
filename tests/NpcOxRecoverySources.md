# Ox 同层持有恢复：实现来源与执行边界

2026-11-15，refs #1035 / #10，基线 `9b7ee216`，分支 `fix/npc-ox-recovery-20261115`。实现、命令执行、静态核验分开；实际执行结果见末节。仅源码与离线，不实机、部署或发行。

## 产品范围

- `EtgMultiplayerNpcOxRecovery.cs` 提供 `private static byte CaptureNpcOxItems(PlayerController player)`：`0x40` 为实际持有 `RobotArmItem`，`0x80` 为实际持有 `RobotArmBalloonsItem`；排除已销毁对象，不按 ID 猜测类型。
- 主线负责 `RecoveryState.cs` 的两处接线：现有 flags 赋值后 OR 上述方法；移除旧 `~63` 拒绝。磁盘布局不变，旧文件的高位零继续可读，不把零当作清除两种来源的指令。兼容版本由主线统一处理。
- `RestoreClientJournalTransaction` 现有同层分支中，位置恢复后调用 `RestoreNpcOxItems`。`ApplyRecoveryInventory` 不接入 Ox；跨层预加载和旧 journal 对新楼层均不装配这些物品。
- 新对象记录到 `restore.created`，设置已拾取私有字段、停用该物品的 MonoBehaviour、关闭刚体及 renderer，调用原生 `AcquirePuzzleItem`。停用物品脚本用于避免稍后 `Start` 再加 outline/碰撞回调；气球附件是独立脚本，仍正常初始化到新玩家。
- 现有清理循环在销毁本轮创建的 PickupObject 前将它从对应玩家 `additionalItems` 移除；附件也使用同一创建列表，不新增事务或回滚框架。
- 只清理当前 Dungeon 所在场景、已恢复持有种类的地面实例、对应 giver 及敌人 drop-list 引用。扫描包括 inactive 实例；无有效 scene 的数据库资源、其他场景与任何玩家持有列表中的对象不删除。
- giver 依据真实 `pickupIdToGive`，复用 `NpcGiverPicked/NpcGiverRoom`。置已领取、停用 Start、注销交互；只在原有 `destroyThisOnAcquisition` 为真时销毁外观，不写 `flagToSetOnAcquisition`。
- 只移除实际被删去 balloon drop-list 条目的敌人对应附件，保留玩家及无关敌人附件。未持有的另一种来源不变。不会调用首次 Pickup、组合、再次分发、存档旗或修改 `CurrentRobotArmFloor`。

## 原生源码依据

以下均为安装主仓 `decompiled` 的只读依据，不把反编译代码提交进仓库。

| 来源 | 核实内容 |
|---|---|
| `PlayerController.cs:5161`、`:8632` | Acquire 仅挂到 GunPivot、去 outline、加入 additionalItems；ClearPerLevelData 销毁并清空它 |
| `RobotArmItem.cs:16`、`:82` | Start 无条件加 outline；Pickup 设置 m_pickedUp、可能组合或 armPickedUp/置旗/分发，然后隐藏并 Acquire |
| `RobotArmBalloonsItem.cs:17`、`:83`、`:90` | 同类 Start；附件由 BalloonAttachPrefab 克隆并 Initialize(player)，Pickup 会先检查组合 |
| `BalloonAttachmentDoer.cs:17`、`:81` | Initialize 设置 AttachTarget 并创建绳子对象；OnDestroy 清理绳子 |
| `BasicInteractItemGiver.cs:17`、`:45` | m_room 注册交互；Interact 先改旗、置 m_pickedUp 再发物品，因此恢复必须直接退役 giver，不能调用 Interact |
| `RobotArmDumbwaiterController.cs:8`、`:66` | RobotArmObject 是用于原生分配的模板引用；不是应直接销毁的地面实例。交付流程仍由原生处理 |
| `RobotArmQuestController.cs:8`、`:83` | 生成期会重新放 arm placeable/分配任务物；组合消费两物并递减任务层数 |
| `Dungeonator/DungeonData.cs:2008` | 分配写入 AIActor.AdditionalSimpleItemDrops，balloon 同时建立敌人附件 |
| `AIActor.cs:2697` | 原生死亡链会读取 drop list，但当前客户端隔离/复制体奖励限制意味着这里只能证明来源数据，不能宣称真实重新掉落已验证 |

## 独立执行入口

```powershell
pwsh -NoProfile -NonInteractive -File tests/test_npc_ox_recovery.ps1 -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-ox-recovery-20261115'
```

`SourceDirectory` 指向 WT 根。runner 只生成 `%TEMP%/etgm-npc-ox-recovery-tests-<GUID>`；编译/运行日志与 `result.json` 保留。结束时检查绝对路径、祖先/子项 reparse、目录 owner、自有子进程及其他消费者，再删除本轮 scratch。没有新哈希清单或身份校验；提取现有磁盘 codec 时保留产品已有文件封装逻辑。

修复接线的行为负控使用同一入口的 `-Mutation Capture`、`-Mutation Restore` 或 `-Mutation CaptureAndRestore`。分别只在独占 scratch 提取结果内去掉 capture OR、同层 restore 调用或两者；产品工作树、夹具和判据均不改变。`CaptureAndRestore` 表示关闭本修复的两处接线，不冒称历史 `9b7ee216` 整体执行结果。正常候选使用默认 `-Mutation None`。

负控必须编译成功、测试 exit=1、infrastructure=0，且 arm/balloon 两个真实初次拾取→capture→codec→新 player 恢复用例都出现指定持有失败；Capture 类还须出现对应 capture 失败。结果保留 `status=FAILED`、`testExit=1`、`negativeControl.confirmed=true`，runner 仍退出 1，不把预期红改成产品绿。编译失败或基础设施错误不算负控成功。

真实执行部分：完整新 Ox partial、当前 capture、库存/装备/pickup 编解码、原有磁盘封装、恢复事务入口与失败清理；未修改的原生两种 item 源码、Acquire、跨层 Clear、giver Start/Interact、balloon Initialize/OnDestroy。

替身部分：Unity/scene/资源与 Start 调度、物理/渲染/图标；外围恢复身份与 receipt 判据、receipt renewal、普通装备 Apply、钱包/NPC/预加载边界。组合是抛异常的计数边界，初次 Pickup 的其他副作用由替身计数。磁盘兼容输入是独立写出的旧 46 字节库存布局，使用现有 kind-2 封装读回；不冒称历史个人存档，也不声称完整 journal/握手已执行。

用例包含旧高位零、真实初次 Pickup 后 capture/codec 与新 player 还原、同层重复事务、已持有对象复用、跨层 prepared 分支不装、原生跨层清空后不再装、同类来源退役/另一类保留、其他 holder/场景/模板保留、附件及后续事务失败的创建物清理。

未证明：真实新进程加载、原生世界重新生成、真实敌人重新掉落、首次动态 balloon 来源重建、已组合/已交付的世界消耗记录。此改动不是整个 Ox 任务完成；无 WINDOW 判定。

## 主线需接线的既有提取消费者

此清单来自静态阅读；主线已提交下列最小共同fixture接线，未运行这些旧入口。Ox专测仍使用真实产品partial。

| runner / fixture | 实际依赖与最小接线 |
|---|---|
| `test_metronome_recovery.ps1:42` / `MetronomeRecoveryTests.cs` | 提取真实 CaptureRecoveryInventory；该无 Ox 场景 partial 增加 `private static byte CaptureNpcOxItems(PlayerController player) { return 0; }` |
| `test_recovery_journal_income.ps1:57` / `RecoveryJournalIncomeTests.cs` | 基础、Equipment、PostInventory、HostContinuation 模式都提取 Capture；在共同 fixture partial 加同样的明确零持有边界即可覆盖各模式 |
| `test_recovery_floor_receipt.ps1:907` / 同一 `RecoveryJournalIncomeTests.cs` | 复用上述共享 fixture，不能另外重复定义 CaptureNpcOxItems |
| 最新 main `test_npc_turbo_recovery.ps1:45` / `NpcTurboRecoveryTests.cs` | 已只读确认 PR1032 的 Tonic 入口提取真实 Capture；由主线给其无 Ox 场景增加同样的零持有接口 |
| 上述 journal-income 与 floor-receipt / `RecoveryCommitFixture.cs` | 两入口还编译完整 RecoveryCommit；无 Ox 场景在 `RECOVERY_COMMIT` 下提供 `RestoreNpcOxItems(ClientJournalRestore)` 空边界 |
| 同上 / `RecoveryJournalIncomeTests.cs`、`RecoveryInventoryFailureTests.cs` | 新失败清理使用 GameObject.GetComponent<PickupObject> 与 PlayerController.additionalItems。普通模式前者缺失；equipment 模式已有 GetComponent。两个 PlayerController 形状均需空 additionalItems 容器（也可在共同 partial 条件下定义一次） |

`verify_recovery_journal_spans.ps1:42` 是同组提取核验消费者，`test_recovery_commit_review.py` 使用同组 SUPPORT；不是额外 Capture 实现。现役清单确认前，不为它们重跑旧哈希流程。

不因新增 Capture 调用而受影响的已核入口：`test_recovery_save_slot.ps1` 使用自己的 Capture 替身；challenge-mode 只抽 challenge 方法；muncher 只抽 RecoveryEquipment 及装备 codec；completion 只抽 CopyRecoveryVitals/RecoveryVitalsSame。加载完整产品 DLL 的 runtime/IL 消费者不是缺少 partial 符号的问题。

Tonic 的专属 WT 名为 `npc-turbo-recovery`，最新 main 的 runner 与 fixture 已核实。其消费者接线由主线处理，不把真实 Ox 类型与来源扫描拉入 Tonic 专测。Ox 专测始终链接真实新 partial，禁止用该替身。

## 独立执行与静核

以下均为同一冻结产品与夹具的独立执行，12个用例；三个负控只去掉实际接线，不冒称历史版本整套修前结果。

| 输入 | 检查/失败 | compile/test/runner | 输出（%TEMP%下） |
|---|---|---|---|
| 默认正控 | 41/0 | 0/0/0 | etgm-npc-ox-recovery-tests-84f69d1778f949beaae1e8cbb03cc1a1 |
| Capture | 41/11 | 0/1/1 | etgm-npc-ox-recovery-tests-3a365705d5484257986a3c882342580d |
| Restore | 40/20 | 0/1/1 | etgm-npc-ox-recovery-tests-b1f3bf23ee7346b88e47458ac1abce75 |
| CaptureAndRestore | 40/22 | 0/1/1 | etgm-npc-ox-recovery-tests-37a6e7f9813f4a71bd5a36f2189c0935 |

四轮infrastructure均0，负控均confirmed=true；检查数差来自失败后的执行分支。scratch已清，保result与日志。整合Ark后的`ee29bc7e`完整编译490源、18引用、63PNG，0错误/102警告，编译/runner退出0；输出`%TEMP%/etgm-npc-ox-candidate-ee724fac2d98470a8bf700041b819361`，DLL保留供当前候选，编译scratch已清。随后`59854e1c`仅补五个共同fixture，不改变产品。

独立静核接受同层接点、Start停用、附件归属、当前scene及持有类型过滤、giver直接退役和created失败清理。失败清理只处理本次创建物及持有引用，不声称回滚已经退役的世界来源或完整原生事务。最终与Bowler/Ark组合4decf360共用compat288/0.288.0，独立完整编译492源、18引用、63PNG，0错误/102警告、退出0；结果`%TEMP%/etgm-npc-rainbow-candidate-b4203e26c0074104b4768a65abc95c0e`，compile清理完成、DLL保当前候选。后续9737802c只有测试/文档变化，未重编。未用WINDOW，N/T不适用。

PR1040已合入，#1035按限定源码/离线3/3关闭，源码已合入、实机未验；父#10保持开放。并入并行铲子修复后的e3cbab87新组合另行独立编译492源0错/102警告，结果`%TEMP%/etgm-npc-rainbow-candidate-5a7b55166fd34c5a9eb3e92f9bdc4f23`，compile已清，DLL保当前基线。Ox局部没有重复执行。
