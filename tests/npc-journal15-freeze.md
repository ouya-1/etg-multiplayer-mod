# CJ15组合schema冻结输入

2026-11-15，refs #1091。专测作者隔离树 `C:/Users/admin/AppData/Local/Temp/etgm-npc-journal15-tests-20261115`，分支 `test/npc-journal15-20261115`，产品基线 `77204643`。本次只改tests及本文，不改src、版本、主线台账或票面。作者未执行测试、编译或游戏；PowerShell AST与C#语法检查只作静态检查，不记行为通过。主代理已报告该产品组合505src、0error/102warning、outer0，输出 `issue4-candidate-build-367bcb231b5c4fefbc51a0c0907bf541`；完整编译不代本组schema行为。

## 唯一组合入口

复用 `test_npc_gunsling_task_recovery.ps1 -Case schema`，不另建大runner。执行者必须显式选schema；默认all仍是旧任务业务范围，本轮不执行它，也不重复Ox150、任务192或旧七负控。

```powershell
pwsh -NoProfile -File 'C:/Users/admin/AppData/Local/Temp/etgm-npc-journal15-tests-20261115/tests/test_npc_gunsling_task_recovery.ps1' `
  -GameDirectory 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' `
  -DecompiledRoot 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled' `
  -SourceDirectory 'C:/Users/admin/AppData/Local/Temp/etgm-npc-ox-source-20261115' `
  -SourceRevision '77204643' -Case schema
```

每次默认新GUID TEMP；保现runner独占目录、owner/reparse/真实子进程HasExited及活跃消费者检查，scratch清理不跨shell，拒绝后不绕过。结果沿现 `NPC-GUNSLING-TASK` 汇总及 `result.json`，通过case与本说明区分新schema证据；尚无实跑checks/failures/errors或退出码。

## 真实来源与判据

| 输入 | 提取来源 | 覆盖边界 |
|---|---|---|
| 旧CJ12 | `6560220d` 的 `EncodeClientJournal`、`ClientJournalFormat`、`PackRecoveryFile` | trade后即结束；即使夹具当前对象有jail/task/Ox，旧writer不写它们，读回未知 |
| 旧CJ13 | `8eb412c9` 的同名三成员 | 非空合法trade与非空jail，task/Ox均缺席 |
| 旧CJ14 | 已合主线 `67600025` 的上述三成员，另提取同revision `WriteNpcGunslingTasks` | 命名为 `WriteNpcGunslingTasksLegacy14`，历史writer调用也只改名；空task整段省写，非空task保留，Ox未知 |
| 当前CJ15 | SourceRevision当前产品 | `trade → jail → GSK1/tag+count → Ox`；空task固定8bytes，Ox为tag+presence及有值时32bytes进度 |
| 公共codec | 当前产品 `RecoveryJournal/RecoveryState/PickupState/Vitals/NpcContributions/NpcRewardReceipt/NpcJailRecovery/NpcGunslingTaskRecovery/NpcOxJournal`，完整 `NpcTradeLedger/MeterWire/NpcOxSourceWire` | 实际Validate、库存、31bytes起PickupState、104bytes Vitals、合法nested trade和两段真实任务codec；没有schema假writer/空Validate |

旧writer/framing从Git原件提取，仅为共存改成员名称，未重写header伪装旧格式。12/13绝不调用当前task/Ox尾。共享公共codec使用当前真实实现；这验证历史外层布局兼容，不声称运行全部历史产品或读取真实个人旧存档。旧14空尾另与真实13相同公共输入的长度比较，防止误接当前writer制造8bytes假历史输入。

具名组为旧12、旧13、旧14空task、旧14非空task、当前15空task/null Ox、空task/非空Ox、非空task/null Ox、非空task/非空Ox及HCP framing。旧12用真实空trade；其余组合用真实非空trade，payment equipment由 `WriteRecoveryEquipment` 生成并由真实reader读回。全部有当前输入中的非空jail，用来确认12不写、13以后保留。任务记录包括真实指定枪库存索引以及另一条已成功/礼物步骤与地面PickupState；这里只验证codec字段，不声称两个NPC同时在当前房间执行。

Clone边界：`Vitals.cs` 的flags=1为死亡，bit4为Clone等待；当前 `RecoveryJournal.CaptureClientJournal` 也保留该位。旧14选含Clone改动的 `67600025`，14/15输入flags=5；更早12/13只放flags=1，不把后来capture能力倒填历史。实际codec须保flags、死亡数和库存572，原生死亡/Clone协程、capture与握手不在此组执行。HCP仍14，只检查真实framing和client帧不能当host帧；host内部payload是opaque，不代HCP业务验收。

## 最少新负控建议

仅正控绿后由独立执行者按需使用同命令加 `-Mutation`，每次新GUID，不用IncludeMutations或旧all。

| Mutation | scratch中的真实产品改动 | 必须出现的具名失败 |
|---|---|---|
| `empty-task-omitted` | 当前task writer恢复Count0省写 | `journal15-empty-ox` 的空task8bytes/Ox前缀或当前decoder断言 |
| `legacy14-rejected` | 仅移除当前framing的旧14接受条件 | `journal15-legacy14-empty` / `journal15-legacy14-task` 的framing接受断言 |
| `ox-tail-lost` | 当前writer不调用WriteNpcOxProgress | `journal15-task-ox` 的Ox存在断言 |
| `clone-bit-lost` | 实际WriteVitalsCore清bit4 | `journal15-legacy14-task` / `journal15-task-ox` 的saved life flags断言 |

所有变异只改独占scratch提取源码；保留失败退出和原日志。新负控未跑，旧 `legacy13-rejected` 仍可调用但本轮不要求重复。

## 无对方业务范围的最小接口

- `NpcOxSourceTests.cs`：无任务capture/read/write/restore/cleanup及ClearNetworkRooms所需空表/king占位；writer明确8bytes，reader只接受EOF或tag/count0，非空任务抛范围外。补完整Capture/Commit现需的Clone bool、Teleporter位置声明；实际Teleporter重放抛范围外。Ox runner提取清单和原18case业务不改。
- `NpcGunslingTaskFixture.cs`：null Ox capture、tag+false的5bytes读写及仅接受null的restore，非空Ox抛范围外；补Clone bool声明。原8bytes Vitals/库存行为模型不变，不用来证明格式兼容。
- 既有 `RecoveryJournalIncomeTests`、`RecoverySaveSlotTests`、`NpcGunPaymentTests`（原NPC_CONTRIBUTIONS域）、`NpcJailKeyTests`、`CloneRecoveryBoundaries`：仅把NoTask writer改为tag/count0、reader消费该8bytes并接受真实旧EOF；非空抛范围外。前四沿已有null Ox省写，Clone另补同边界声明。它们不是完整CJ15 schema夹具，未编译/未执行，既有旧版本断言/hash入口/其它infra缺口不修。

schema分支不引用以上fake，使用真实两段codec。世界drops/contributions为空，world packet函数误入抛错；Unity仅数据类型占位，未调用FSM、实际库存安装、游戏资源、网络或磁盘写入。以上冻结均为NOT_RUN，未用WINDOW；Erdos独核与主代理独立执行结果另记，不由作者更新主线证据。
