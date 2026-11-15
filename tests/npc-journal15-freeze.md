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

每次默认新GUID TEMP；保现runner独占目录、owner/reparse/真实子进程HasExited及活跃消费者检查，scratch清理不跨shell，拒绝后不绕过。结果沿现 `NPC-GUNSLING-TASK` 汇总及 `result.json`，通过case与本说明区分新schema证据。`d0c729fb` 交付时为NOT_RUN；后续独立执行结果见下节，作者未重跑。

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

所有变异只改独占scratch提取源码；保留失败退出和原日志。四项新负控的独立结果见下节；旧 `legacy13-rejected` 本轮未重复。

## 独立执行结果与只读复核

2026-11-15，主代理独立执行 `d0c729fb` tests与 `77204643` 产品。作者逐份只读核对五份 `result.json`、`run.log` 汇总/定向失败、`compile.log` 及目录剩余项，未执行测试或编译，也未修改产品、夹具、runner或清理目录。五份result均记录 `case=schema`、产品revision `77204643e2e84ae0dec61620a56243f346d70f12`，sourceDirectory为上述Ox独立树，游戏及反编译路径与冻结命令一致。tests revision和实际outer退出码由主代理执行回报提供；result本身记录compile/test退出码，没有outer字段。

| 运行 | result状态 | cases/checks/failures/errors | compile/test/实际outer | 输出目录名 |
|---|---|---|---|---|
| 正控 `none` | PASS | 9/106/0/0 | 0/0/0 | `etgm-npc-gunsling-task-run-d83a6897358f4ff189e9128d8ded1b5d` |
| `legacy14-rejected` | FAIL，定向命中 | 9/88/4/0 | 0/1/1 | `etgm-npc-gunsling-task-run-4008c9a744c44b688ebbf35a7789a66d` |
| `empty-task-omitted` | FAIL，定向命中 | 9/89/6/0 | 0/1/1 | `etgm-npc-gunsling-task-run-0f51315746bc4db1863ccdfb7cb5a4b5` |
| `ox-tail-lost` | FAIL，定向命中 | 9/104/6/0 | 0/1/1 | `etgm-npc-gunsling-task-run-8c199bf6254d468fa2661c149c3c9ed8` |
| `clone-bit-lost` | FAIL，定向命中 | 9/106/6/0 | 0/1/1 | `etgm-npc-gunsling-task-run-78caf436775a4bc6af8be53cd11b258d` |

以上目录均位于 `C:/Users/admin/AppData/Local/Temp/`。五次编译均0error/9warning，warning均为提取源码未赋值字段CS0649；compile/run的err日志均为空，无runnerError或cleanupError。五份result均为 `SCRATCH_REMOVED_LOGS_RETAINED`；只读目录核对均仅剩 `result.json`、`compile.log`、`compile.err.log`、`run.log`、`run.err.log`，没有scratch源码或可执行文件。此复核确认记录与剩余项，不重新执行清理或冒称重新检查已退出进程。

正控 `run.log:1` 起覆盖实际旧12/13、旧14空尾/非空task、15四种task/Ox组合、非空jail和真实nested trade；`run.log:107` 汇总106checks/0failures/0errors。旧14/当前15的Clone等待位和库存、旧版本未知Ox均有具名通过断言。四负控保留实际FAIL与退出1，具体命中为：

- `legacy14-rejected`：`run.log:23` 起，旧14空task和非空task各自的framing接受、decoder接受断言失败，共4项。
- `empty-task-omitted`：`run.log:46` 起，当前15空task/null Ox及空task/非空Ox各自的task前缀、固定8bytes、decoder接受断言失败，共6项。
- `ox-tail-lost`：`run.log:46` 起，两种空task组合的尾布局断言共4项失败，另在 `run.log:71` 和 `run.log:99` 命中空task/非空Ox及非空task/非空Ox的Ox presence，共6项。
- `clone-bit-lost`：`run.log:26` 起，旧14两组及当前15四组的 `Clone inventory and saved life flags survive` 断言失败，共6项。

本节只新增组合schema证据，不计旧Ox150、Gunsling192、旧七负控或下列旧业务适配验收。Erdos独核结果由主代理另记；未用WINDOW，无实机执行。

## 无对方业务范围的最小接口

- `NpcOxSourceTests.cs`：无任务capture/read/write/restore/cleanup及ClearNetworkRooms所需空表/king占位；writer明确8bytes，reader只接受EOF或tag/count0，非空任务抛范围外。补完整Capture/Commit现需的Clone bool、Teleporter位置声明；实际Teleporter重放抛范围外。Ox runner提取清单和原18case业务不改。
- `NpcGunslingTaskFixture.cs`：null Ox capture、tag+false的5bytes读写及仅接受null的restore，非空Ox抛范围外；补Clone bool声明。原8bytes Vitals/库存行为模型不变，不用来证明格式兼容。
- 既有 `RecoveryJournalIncomeTests`、`RecoverySaveSlotTests`、`NpcGunPaymentTests`（原NPC_CONTRIBUTIONS域）、`NpcJailKeyTests`、`CloneRecoveryBoundaries`：仅把NoTask writer改为tag/count0、reader消费该8bytes并接受真实旧EOF；非空抛范围外。前四沿已有null Ox省写，Clone另补同边界声明。它们不是完整CJ15 schema夹具，未编译/未执行，既有旧版本断言/hash入口/其它infra缺口不修。

schema分支不引用以上fake，使用真实两段codec。世界drops/contributions为空，world packet函数误入抛错；Unity仅数据类型占位，未调用FSM、实际库存安装、游戏资源、网络或磁盘写入。以上旧业务适配仍为NOT_RUN，仅静态声明，不算编译、行为或业务验收；schema正控与四负控的独立结果不改变此边界。主线证据和票面仍由主代理统一更新。
