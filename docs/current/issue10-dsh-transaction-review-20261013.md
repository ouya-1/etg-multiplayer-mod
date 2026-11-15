# Gitea #10 / 任务F：NPC 事务「主机权威未知付款」真实缺口与最小修复（2026-10-13）

## 2026-11-15 runner维护冻结交接（#1052）

PR1056已合入，#1052按限定工具/源码离线3/3关闭，源码已合入、实机未验。独立静核接受13路径、无产品改动、实际提取/七场景与原判据保留；最终53负控及350/178正控由主线执行，旧ERROR保留。随后已正常接入实时main，未重复无关构建；父#10开放。

本节为当前入口说明；下文2026-10-13正文、hash、退出码、旧失败和实测均为历史证据，原样保留。下文“重跑”建议、隐式游戏目录及hash身份栅栏不再是现役执行要求。维护起点`9bcf6f20`，已正常快进合入main `a37bb35c`（含`f1cbf0da`、compat289、HostCheckpoint14/ClientJournal12），保留NpcContribution/Checkpoint的shortcut新内容。隔离树`C:\Users\admin\AppData\Local\Temp\etgm-npc-runner-maintenance-20261115`、分支`fix/npc-runner-maintenance-20261115`。维护编写者未编辑产品/Bowler，未自行运行维护测试或编译；下列实测由主线独立执行。36项交易负控已分三有效批检出，最后两处断言修改后的正控也已由主线定向确认。专项票为[#1052](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1052)，本提交仅绑定该票；最终独立静核结论由主线收取，不以本编写者的语法检查代替。

本专项冻结范围仅以下13路径，提交也限定这些路径；不含产品、Bowler夹具或其它工作树：

| 路径 | 操作 |
| --- | --- |
| `docs/current/issue-resumption-plans-20261017.psd1` | 更新现役/历史入口说明 |
| `docs/current/issue10-dsh-transaction-review-20261013.md` | 更新维护交接与执行证据 |
| `tests/NpcContributionTests.cs` | 更新旧格式文案，保当前格式断言 |
| `tests/NpcTradeAdapterTests.cs` | 当前共享fixture、Ark门禁与具名reader判据 |
| `tests/NpcTradeLedgerTests.cs` | 具名Uncertain→Paid行为断言与错误区分 |
| `tests/NpcTransactionResultRegressions.cs` | 七场景接共享真实执行链 |
| `tests/NpcTransactionServiceIdentityTests.cs` | 当前服务身份夹具与错误报告 |
| `tests/test_npc_reward_origin.ps1` | 现代化输入、独占TEMP及退出报告 |
| `tests/test_npc_talk_admission.ps1` | 现代化输入、独占TEMP及退出报告 |
| `tests/test_npc_transaction_api_compile.ps1` | 退役删除 |
| `tests/test_npc_transaction_result_regressions.ps1` | 接共享交易runner，保七场景 |
| `tests/test_npc_transaction_service_identity.ps1` | 现代化输入、独占TEMP及退出报告 |
| `tests/test_npc_transactions.ps1` | 现代化共享执行链及Mutation筛选 |

五入口统一显式传入产品`src`目录，不从其它树补缺失源码；GameDirectory/DecompiledRoot仅用于实际需要的依赖。输出默认各自独占TEMP，保留result与编译/运行日志，记录compile/test/runner退出、警告及清理；准备/编译/缺summary/异常均记ERROR，不能当行为红或负控命中。scratch清理核绝对路径、重解析点、所有者及活跃消费者；不清旧产物、不写local，不计算输入/产物hash或回收字节。产品`NpcTradeWire`完整性hash负控及服务身份DeriveGuid保留。

| 入口 | 真实执行依赖与边界 | 独占TEMP前缀 |
| --- | --- | --- |
| `test_npc_talk_admission.ps1` | 完整产品TalkAdmission、提取原生Interact/TalkingPlayer、真实Harmony；共享准入、Unity/FSM为替身。保11负控，可`-NoMutations`先跑基线。 | `etgm-npc-talk-admission-` |
| `test_npc_reward_origin.ps1` | 完整产品RewardOrigin与真实Harmony；掉落工厂/协程宿主/Unity为替身，不证明付款权威。保6负控，可`-NoMutations`。 | `etgm-npc-reward-origin-` |
| `test_npc_transactions.ps1` | 真ledger/wire、request/reply、付款准入、retry/tick、领取与恢复方法。补真实NpcHostJournalCurrent、HarmlessUnreservedNpcTrade、NpcGunPaymentCurrent及付款类型；付款native动作、几何、库存codec/磁盘封装仍是夹具。保20+16负控，post-write-generation锚点随当前真实门禁更新，可`-NoMutations`。 | `etgm-npc-transactions-` |
| `test_npc_transaction_service_identity.ps1` | 六个实际服务身份/解析/距离/预约/DeriveGuid方法；几何与设备codec为替身。显式反编译文件仅作语义参考，不假称执行原生方法。 | `etgm-npc-service-identity-` |
| `test_npc_transaction_result_regressions.ps1` | 转调用同一transactions提取链，默认先共享adapter基线再七场景，`-NoBaseline`仅跳共享基线。移除旧空类替换与重复Gun/Origin/Delivery/维护字段，不镜像当前产品。 | `etgm-npc-transactions-` |

共享adapter现以同一服务实例和具名本机付款上下文承接#1004首枪续交输入；真实AuthorizeNpcActionDebit负责校验，夹具不替代该规则。日志门禁的settlement/recovery旗标、Muncher反射字段宿主及付款动作仍为明确替身。原七场景完整保留：丢结果后服务消失、跨层/库存不符的固定结果重放、提案不可替换、提案冻结后续扣款、付款/结果乱序及冲突重复、原生插入结果未知、连贯恢复仅补缺失奖励。它们不等于真实NPC/Unity/Steam或生产磁盘codec验收。

主线独立执行交接：Talk97/0、Origin46/0、Identity64/0，三组compile/test/runner均0；Talk/Origin共17负控compile0/test1，本轮不修改或重跑这两个入口。交易首轮ledger350/0；adapter在`%TEMP%/etgm-npc-transactions-faac539e002f41b488b1e3e62289a18c/native-boundary-adapters-compile.log`报CS0103缺ArkController，compile1、test未启动、runner1、cleanup=SCRATCH_REMOVED_LOGS_RETAINED。该轮是基础设施ERROR，Result尚未执行，不记行为红。

共享adapter已补`ArkController.IsResettingPlayers`的public static bool形状，对照原生`ArkController.cs:45`。实际`EquipmentPickupPrefix`仍从产品原样提取；新增ArkResetPickupGate检查同一无授权嵌套私有奖励在重置前拒绝、重置期间放行、结束后恢复拒绝，并在finally恢复旗标。只控制原生状态输入，不替代产品门禁，不执行Ark.ResetPlayers/Unity。已有领取/嵌套拒绝与结果七场景均保留。主线独立正控已完成：`%TEMP%/etgm-npc-transactions-b06ac300939f454596513922370fd3a5/result.json`为ledger350/0、adapter178/0；`%TEMP%/etgm-npc-transactions-1478dae6cc534a8d949a97db3498b79c/result.json`为结果七场景86/0。compile/test/runner均0，ledger编译0警告，adapter/结果各26警告；两轮cleanup均SCRATCH_REMOVED_LOGS_RETAINED。本编写轮仅回读，不重跑。

交易负控旧轮`%TEMP%/etgm-npc-transactions-494a528aa53b475ba4b2096ae793bfd1/result.json`保持ERROR：前6个负控各compile0/test1/failures1/errors0；第7个payment-resolution-removed为compile0/test2、248 checks/0 failures/1 error，编译1警告，runner1，cleanup=SCRATCH_REMOVED_LOGS_RETAINED。产品在Transitions的Uncertain→Paid处抛`InvalidDataException("NPC trade: payment terminal conflict")`，此前被顶层当异常。现在仅在该具名转换调用处捕获此类型且消息完全一致的拒绝，将其交回原“持久回执解决未知扣款”断言；其它类型或消息仍向顶层传播为ERROR。没有放宽任意异常为负控命中。

后续筛选轮`%TEMP%/etgm-npc-transactions-2df6b610395f43ec8740af49cc65a4c1/result.json`也保持ERROR：余下14个ledger及wait-before-enter共15负控均compile0/test1/errors0检出；host-write-before-publish为compile0/test2、22 checks/0 failures/1 error，编译27警告，runner1，cleanup=SCRATCH_REMOVED_LOGS_RETAINED。该变体省去Persist后，NormalAndDuplicateFlow真实reader重读得到空账本，原索引访问越界。小修仅在原具名ACK消费Check中、索引访问前加入实际`host.npcTrades.Count == 1`，保留Ensure调用、ACK内容判据及原断言文字，使缺写造成的空账本成为该行为断言失败；不捕获任意索引异常，不改产品或变体。

最后筛选轮`%TEMP%/etgm-npc-transactions-3b2c56bd13274ffcaf83753ae99a201a/result.json`为PASS：host-write-before-publish及后14个adapter共15负控，每项compile0/test1、failures1/errors0，runner0；无正控执行（baselineRun=false），请求15/检出15。修后的host-write-before-publish为22 checks/1 failure/0 errors。该轮每项编译0错误，host-write-before-publish与retry-entry-skips-payments各27警告，其余各26警告；cleanup=SCRATCH_REMOVED_LOGS_RETAINED。旧两轮ERROR不改写。

以下按真实输出划分证据；路径均为`%TEMP%/etgm-npc-transactions-<目录后缀>/result.json`，所有列出的轮次均已结束、scratch清理完成并保留日志。失败数是测试判据失败，不是基础设施错误；负控test1为预期检出。

| 目录后缀 | 有效范围与checks/failures/errors | compile / test / runner退出 | 编译警告与整轮状态 |
| --- | --- | --- | --- |
| `b06ac300939f454596513922370fd3a5` | 修改最后两处断言前正控：ledger350/0/0、adapter178/0/0 | 各0 / 各0 / 0 | ledger0、adapter26；PASS |
| `1478dae6cc534a8d949a97db3498b79c` | 原七结果场景86/0/0 | 0 / 0 / 0 | 26；PASS |
| `494a528aa53b475ba4b2096ae793bfd1` | 有效前6 ledger，每项failures1/errors0；第7项248/0/1不计检出；该轮另含修改前正控350/0/0、178/0/0 | 前6各0/1，第7项0/2；runner1 | 前6各0或1，第7项1；ERROR保留 |
| `2df6b610395f43ec8740af49cc65a4c1` | 有效余14 ledger＋wait-before-enter，每项failures1/errors0；下一项22/0/1不计检出；无正控 | 有效15各0/1，下一项0/2；runner1 | ledger各0或1、wait26、阻断项27；ERROR保留 |
| `3b2c56bd13274ffcaf83753ae99a201a` | 有效最后15 adapter，每项failures1/errors0；无正控 | 各0 / 各1 / 0 | 各26或27；PASS |
| `f6417652a3b5430287d5d6f03d4adff3` | 最后两处断言修改后正控：ledger350/0/0、adapter178/0/0；无负控 | 各0 / 各0 / 0 | ledger0、adapter26；PASS |

三批有效范围互不重复，共36个具名负控（20 ledger＋16 adapter），是6＋15＋15的累计证据，不是重跑旧整套，也不把ERROR整轮算PASS。前6仅为receipt-cannot-lock-service、one-shot-service-consumed、byte-capacity、authorization-required、normal-two-guns、global-payment-id，发生在ledger窄异常判据修改前；中批为payment-resolution-removed至request-cannot-deny这14个ledger及wait-before-enter，发生在ledger修改后、adapter Count修改前；末批从host-write-before-publish至nested-private-claim，发生在Count修改后。修前两次阻断另存为真实ERROR，不在36个有效检出中重复计数。

最后ledger的Uncertain→Paid精确异常处理、adapter的`Count == 1`具名reader判据修改后，主线只执行一次现有`-NoMutations`正控，没有重跑全部套件。结果`%TEMP%/etgm-npc-transactions-f6417652a3b5430287d5d6f03d4adff3/result.json`为PASS：ledger350/0/0、adapter178/0/0，两个编译器与两个test进程均退出0，runner0；编译错误0、ledger警告0、adapter警告26；`baselineRun=true`、`mutantsRequested=0`、`cleanupOk=true`、`residualPaths=[]`，scratch已清理。该轮才是两处修改后的正控证据，修改前正控与36负控不代替它；不新增PositiveOnly参数，未重跑已结束的36负控、Talk/Origin、Identity或七结果场景。

`test_npc_transaction_api_compile.ps1`无独有checker/调用者，已退役；完整编译改用安装主仓现役`tools/build_review_candidate.ps1 -SourceDirectory <候选src> -RetainCandidate -OutputDirectory <全新独占TEMP>`，不复用正式build入口。本轮不执行它。NpcContributionTests的“v10 journal”仅改说明文字，保留主线现役ClientJournal12/HostCheckpoint14断言。

以下为主线已完成的最终正控命令记录，非待执行指令；从本测试树以PS7/NoProfile启动，产品输入为`src`，默认独占TEMP。本编写者未执行：

```powershell
$npcSource = 'C:\Users\admin\AppData\Local\Temp\etgm-npc-runner-maintenance-20261115\src'
pwsh -NoProfile -File .\tests\test_npc_transactions.ps1 -SourceDirectory $npcSource -NoMutations
```

Talk、Origin、Transactions入口不加`-NoMutations`时包含各自原具名负控；已结束轮次不重跑。交易新增可选`-Mutation`名称筛选：单名、PowerShell字符串数组或逗号分隔字符串，名字不带`mutant-`前缀；显式筛选自动跳过ledger和adapter正控，只按原目录顺序执行选中的变体，不需`-NoBaseline`。未知名称在编译前记ERROR，不能与`-NoMutations`或ResultRegressions混用。无筛选仍保原默认行为。结果另记selectedMutations、baselineRun与请求总数，提前停止不把未执行变体漏出分母。

以下为最后15项已完成轮次的筛选范围记录，非待执行指令；不再次运行：

```powershell
$npcCompletedMutations = 'host-write-before-publish,atomic-applied-marker,unknown-inventory-capture,native-acquisition-once,post-write-generation,prepared-before-native,early-native-instance-tag,merged-once,receipt-retry-fairness,payer-retry-query-only,stale-receipt-raises,retry-entry-skips-payments,transient-pose-refusal,host-authority-fallback,nested-private-claim'
```

ResultRegressions的`-Label`旧参数退役，必要时用`-OutputDirectory`指定不存在且匹配前缀的TEMP直接子目录。初次冻结静核：5个runner及1个psd1语法0错误，5个C#文件按C#5语法0错误；实际交易提取链、身份六方法和原生Talk提取语法0错误，交易/身份未解析直接调用0，交易共享字段无重复；交易20+16、Talk11、Origin6负控的原锚点（post-write-generation已迁到当前门禁）及变异后语法均匹配。原七场景名与原断言文字保留。初次静核未发现Ark外部类型缺失，不能代编译。后续两处断言修改静态语法0错误、diff检查通过；当前行为证据为三批有效负控及最终定向正控，首轮Ark编译ERROR和两轮判据ERROR均保留。最终独立静核由Erdos交主线确认，本节不预填通过。未用WINDOW。

## 原2026-10-13记录

状态：离线实现 + 离线验证完成，未部署、未提交、未改共享 current 进度。
范围：`src/NpcTradeLedger.cs`、`src/EtgMultiplayerNpcTradeNetwork.cs`、`src/EtgMultiplayerNpcTradeDelivery.cs`、
`tests/NpcTradeAdapterTests.cs`、`tests/NpcTradeLedgerTests.cs`、`tests/test_npc_transactions.ps1`（均为本任务独占文件）。

## 1. 基线身份

| 项 | 值 |
| --- | --- |
| 目录 | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod` |
| HEAD = origin/main | `23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076` |
| shell | `pwsh` 7.6.6 Core（`C:\Program Files\WindowsApps\Microsoft.PowerShell_7.6.6.0_x64__8wekyb3d8bbwe\pwsh.exe`），未用 5.1 |
| 正式 DLL | `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293`（未接受，未覆盖，未部署） |
| 原生边界 | V47 保留；本任务只离线普通 CLR 编译（csc `-langversion:5`），未运行任何 Unity 原生方法体 |

改动前（绑定输入 SHA256，`tests/test_npc_transactions.ps1` 会自动写入 `inputs.json`）：

```
32C54AC932AB225D7A7F18718070C9708F2885410A77A79B22D1B383D9896F6A    21315  src/NpcTradeLedger.cs
E6B0F2E9B9F73FDFCC008D4817A0D10E98A6CCD34ABEB66C030886839B1DA088     7574  src/NpcTradeWire.cs
9CA2C13390981A750861500FF2375A55A1A6311D47E8756272DC72A929DDDA97    22242  src/EtgMultiplayerNpcTradeNetwork.cs
A71284118A8397C874AA789CE479684946D44D762CB151B25995D4E490811A66    19446  src/EtgMultiplayerNpcTradeAdmission.cs
35230F2B9AD8483DBDE5E2D31BE02396C6FB9C1573E14FCA5785032E0E44B4E5    29282  src/EtgMultiplayerNpcTradeDelivery.cs
E5C8A0E69C80A22C10EBC987D39F20CB51DFB6A339D57D81CB79056919F6D99E    18629  src/EtgMultiplayerNpcTradeStorage.cs
FF4D48393FE55F2297CCE8F29518A01BDCE3F5E00703712DB125BC89B748DC46    50012  tests/NpcTradeAdapterTests.cs
4B66B10ED8771DB4C162222DC9DD14650D38CE2CA04BA61BF1DD35FB00D4F9D9    23662  tests/NpcTradeLedgerTests.cs
A256001FB6FEB96E95D4BA32AE138AA0FCBEEF5686CBD42FE70BB7D0AF0F115F    14763  tests/test_npc_transactions.ps1
```

改动后：

```
8BE7C535EF412355614358DEC2566B4C1946DF786090E05DB8FBC29DD53FA6C4    22154  src/NpcTradeLedger.cs
A230EDBF5E669648657FFE20D01029764A4AC305528EFA16FE3E6094922121A5    29783  src/EtgMultiplayerNpcTradeDelivery.cs
5FFD58DB78AA90F5BEC5EC12B43E4999F66A7F27D50EE403C11D7A4ECDD54668    22957  src/EtgMultiplayerNpcTradeNetwork.cs
3375A582C39FEFE1361C24D9C30B0736C12EF5F5637D7F4E0D1474200304B0F6    61578  tests/NpcTradeAdapterTests.cs   （改版前）
1D014BF7B4B2A5E0287E700CA86D4BFA52047FA195845083FF6FEC231B80920B    24984  tests/NpcTradeLedgerTests.cs
D425939181B0319A769460E55B8EBA19FD955F4F1353054907C315E47CF2F8B4    15455  tests/test_npc_transactions.ps1 （改版前）
```

**最终（真实消费器改版后，即被绿跑验证的那一份）**：

```
8BE7C535EF412355614358DEC2566B4C1946DF786090E05DB8FBC29DD53FA6C4    22154  src/NpcTradeLedger.cs
A230EDBF5E669648657FFE20D01029764A4AC305528EFA16FE3E6094922121A5    29783  src/EtgMultiplayerNpcTradeDelivery.cs
5FFD58DB78AA90F5BEC5EC12B43E4999F66A7F27D50EE403C11D7A4ECDD54668    22957  src/EtgMultiplayerNpcTradeNetwork.cs
B28706949B33C11E8E9720678272165505AC5837A82946E5B707D0778C07AF1B    64729  tests/NpcTradeAdapterTests.cs
1D014BF7B4B2A5E0287E700CA86D4BFA52047FA195845083FF6FEC231B80920B    24984  tests/NpcTradeLedgerTests.cs
971E2A89CA01566C4DB9BB70463702B8E9DE0015C84FCF6AAEE3A8A5E0AFD0C7    15531  tests/test_npc_transactions.ps1
（本文件不自我哈希；其自身内容与 SHA 见 Gitea #10 回执与 `local/issue10-20261013-021421-038/`。）
```

上述 6 个 source/runner SHA 已逐一在保留的
`local/issue10-20261013-021421-038/result.json` 的 `inputs` 清单中命中（`present=True`），
即证据工件与当前工作树自洽，可独立复算。

`git diff --stat` 仅 6 个文件：`+211 / -6`。其他工人的未提交工作（Goop、Companions、AuthoredAudio、Rooms/RoomVisibility、
ProjectileReflection、`NEXT_GOAL.md`、`PROJECT_STATUS.md` 等）一律未触碰；未 commit、未 push、未改 `docs/current` 共享进度。

## 2. 审计结论：真实可达性（含主审纠正后的更正）

### 2.1 authority `stage = Uncertain` 的真实来源（唯一）

`src/EtgMultiplayerNpcTradeStorage.cs:298-333` `RestoreHostNpcTrades(HostCheckpoint)`：

- `:304` `RequireRecovery(trade.host == participantId && trade.floor < checkpoint.floor.generation, ...)`
  → **只接受严格更旧楼层**的事务；
- `:306` `trade.epoch = sessionEpoch; trade.branch = branch;` → 旧事务被**改绑到当前 epoch/branch**；
- `:307-312` `if (payment.stage == Reserved) { payment.stage = payment.authorized ? Uncertain : Cancelled;
  if (!authorized) payment.local = Cancelled; }` → **这是唯一把 authority `stage` 写成 `Uncertain` 的地方**；
- `:320-332` 逐玩家 checkpoint 重编码，要求 host authority 能代表它（或 `HarmlessUnreservedNpcTrade`）。

同分支重启消费器 `EnsureNpcHostTransactions`（`:184-236`）在 `:221-228` **只**对 `trade.participant == participantId`
的付款者自身 `local` 做 `Executing → Uncertain`，**完全不改 `payment.stage`**。
`CommitNpcHostTransactions`（`:258-285`）在 `:270-278` 的「写盘可能已成功但上下文已变」分支只做
`npcTradeLoadedBranch = Guid.Empty` 强制重读，同样不改 stage。

**更正（原提交的红测在此处不成立）**：本任务早先版本在测试里直接 `recovered.Payment(id).stage = Uncertain`，
绕过了 `:304` 的楼层门禁与 `:306` 的改绑。该状态**没有同层生产者**，不能据此声称「主机重启后原层服务奖励恢复并释放给别人」。
本次已改为**真实持久化 → 真实消费器**：`CaptureHostNpcTrades()`（`:287-296`）→ `hostFloorCounter` 前进一层 →
`RestoreHostNpcTrades(checkpoint)`，并在断言里要求该 `Uncertain` 是真实消费器产出、且
`recovered.floor == older && recovered.epoch == sessionEpoch && recovered.branch == branch`。

### 2.2 准确边界：只适用旧层对账，原层服务不可继续

- `NpcServiceIdentity`（`src/EtgMultiplayerNpcTradeAdmission.cs:29-55`）把楼层写进服务 key
  （`etgm-npc-service-v1|<floor>|...`），且 `AdmitAuthorizedNpcAction` 的检索要求
  `known.floor == entry.floor`（`:113-126`）⇒ 旧层 trade 永远不会被新层同一组件认领。
- `Result` 分支 `src/EtgMultiplayerNpcTradeNetwork.cs:227` 要求 `request.floor == hostFloorCounter`
  ⇒ 恢复后的旧层 trade（`trade.floor` 留在旧层）**不会**在新层重新提交奖励。
- `RetryNpcTrade`（`src/EtgMultiplayerNpcTradeDelivery.cs:393-404`）的**真实控制流**是：
  `:390 if (!RetryNpcTradePayments(trade)) return;` → `:391-398` 的 `proposedResult` 分支
  （`:395 trade.floor == myFloor ? Result : Query`）→ `:400 if (trade.result == null) return;`。
  **纠正（主审 2026-10-13，本文件旧版此处过宽且行号过时）**：楼层门禁只落在**奖励提交** lane
  —— 只有 `RetryNpcTradePayments` 返回 `true`（无未决付款）时才会走到 `:395`，此时旧层 trade 才只发只读 `Query`。
  **付款重试 lane 不受楼层限制**：付款未决时 `RetryNpcTrade` 先执行 `RetryNpcTradePayments` 并按其结论
  `return`，该函数走 `Reserve`/`Query`/`Payment`（`:373 receipt`），与 `trade.floor`/`myFloor` 无关。
  所以「旧层 trade 只走 Query」对**付款回执**是错的；对本修复而言，恰恰是这条不受限的付款 lane 才让
  旧层对账可达（见 §4 leg 1/leg 3 的真实入口断言）。
- 归纳成一句可引用的边界：**付款 helper 在结果楼层 gate 之前**（`RetryNpcTradePayments` 先于 `:395` 的
  `trade.floor == myFloor` 判定），因此旧层付款回执可对账；**旧层奖励的 `Result` 仍不可在新层重领**
  （`:227 request.floor != hostFloorCounter` 拒绝）。该结论已由主审独立复跑复核（见 §9）。

**因此本修复只主张：旧层已授权但无法证明的原生扣款，能被付款者自己的持久 `Paid` 回执对账为 `Paid`（账目闭合、
不再永久 unknown、不再误报诊断）。不主张原层奖励可继续领取，也不主张原层服务可释放给他人。** 该边界在测试中以
`an older-floor reward cannot be re-committed on the new floor`（Network:227 拒绝）显式断言。

### 2.3 缺口本身

`MarkPayment` 的终态断言原为 `Require(payment.stage == Reserved && next != Reserved, "payment terminal conflict")`。
于是：

- 付款者真实完成原生扣款并持有持久 `Paid`，而 authority 因旧层对账记为 `Uncertain` 时，回执在
  `NpcTradeCodec.MarkPayment` 抛 `InvalidDataException("NPC trade: payment terminal conflict")`；
- `HandleNpcTradeRequest`（`Network:282-297`）捕获后走 `:285 ReportNpcInteractionError(error)`；
- 该函数是**共享有界预算**：`src/EtgMultiplayerNpcInteraction.cs:80-84`
  `if (npcInteractionErrors++ < 8) LogBoth("NPC interaction outcome requires review: " + e);`
  ⇒ 一条**预期内**的可靠信道重传会占用 8 格诊断预算中的一格、写出假「requires review」；
- 且该付款永远停在 `Uncertain`：`Validate` 的 `unresolved == 0`（`NpcTradeLedger.cs:120`）永不能满足，
  `CanAppendPayment`/`CanAwaitPaymentAuthority`（`:255-266`/`:237-253`）都拒绝，账目永久不闭合；
- `RetryNpcTradePayments` 对 `stage == Uncertain` 只发只读 `Query`（原 `Delivery:364-368`），
  即使付款者自己持有 `Paid`，也永远不会把唯一证据再送一次。

## 3. 最小修复（三处，均在本任务独占文件）

1. `src/NpcTradeLedger.cs` 新增纯判定并在两处复用（防止规则漂移）：

```csharp
public static bool CanAdvancePayment(NpcTradePaymentStage current, NpcTradePaymentStage next)
{
    if (current == next) return true;
    if (current == NpcTradePaymentStage.Uncertain && next == NpcTradePaymentStage.Paid) return true;
    return current == NpcTradePaymentStage.Reserved && next != NpcTradePaymentStage.Reserved;
}
```

   - `MarkPayment`：`Require(CanAdvancePayment(payment.stage, next), "payment terminal conflict");`
   - `ValidateSuccessor`：`Require(CanAdvancePayment(payment.stage, current.stage), "payment terminal regression");`

   边界**只**多一条：`Uncertain → Paid`（未知被付款者后到的**持久证据**解决）。`Uncertain → Cancelled`
   （超时退款）、`Paid/Cancelled` 的改写与回退、`→ Reserved` 一律仍然拒绝；`Uncertain → Reserved` 亦拒绝。

2. `src/EtgMultiplayerNpcTradeDelivery.cs`（原 `364-374`）：付款者持有持久 `Paid` 时，重试必须携带回执而不是只问：

```csharp
NpcTradeCommand receipt = payment.local == NpcTradeLocalPayment.Paid
    ? NpcTradeCommand.Payment : NpcTradeCommand.Query;
if (IsClient && QueueNpcTradeRequest(trade, receipt, payment.id)) queued++;
```

   `local == Uncertain`（付款者自己也没有证据）仍只发 `Query`，不凭空断言。

3. `src/EtgMultiplayerNpcTradeNetwork.cs`（`216-230`）：把「对已结算 stage 的重复/迟到/矛盾回执」变成
   **单调拒绝**而不是账本异常，使有界诊断预算留给真实故障：

```csharp
NpcTradePayment known = target.Payment(payment);
if (known == null || !NpcTradeCodec.CanAdvancePayment(known.stage, stage)) return null;
NpcTradeCodec.MarkPayment(target, payment, stage);
```

   合法分支全部保留：`known.stage == stage`（重复回执）仍返回 authority 副本；`Reserved → Paid/Cancelled/Uncertain`
   仍照常结算；`authorized` 前置条件、`unresolved == 0`、pickupId 唯一性、`SameNpcRequestPayments`、
   `Validate({request})` 全部未放宽；没有删除任何功能，也没有靠全拒绝刷绿。

## 4. 红绿证据（离线私有夹具）

夹具：`tests/NpcTradeAdapterTests.cs` 的 `Issue10OlderFloorReconciliation()`。
真实 source → runner → 引用身份由 `tests/test_npc_transactions.ps1` 的 `inputs.json` 绑定（含 runner 自身）。
`ReportNpcInteractionError` 替身由原来的裸 `errors++` 改为镜像产品语义有界预算
（`errors++; if (npcInteractionErrorCalls++ < 8) npcInteractionErrorLogs++;`），否则有界预算在离线夹具里**不可观测**。

四个 setup 互不相同：

| # | setup | 断言要点 |
| --- | --- | --- |
| A | 真实落盘 → `RestoreHostNpcTrades` 旧层对账 → 付款者（未知情）发 `Paid` 回执 | authority 产出 `Uncertain`（非手填）；回执把其结算为 `Paid`；共享诊断预算**零消耗**；账本字节前进；旧层奖励被 Network:227 拒绝 |
| B | 同一真实对账 → 付款者先 `Query` 得知 `Uncertain` → `RetryNpcTradePayments` | 重试**必须携带回执**并真的把 authority 结算成 `Paid`（证明修复 2 是承重的） |
| C | 同层真实 `Pay`→`Offer` 成功链 | 重复回执幂等且零诊断消耗；结果落地后的迟到回执不回退、不重新分配 pickupId；可复用服务由持久结果释放 |
| D | 同层已 `Paid` 后收到矛盾退款声明（`local = Cancelled`） | authority 无异常地拒绝（`null`），账本字节不变，`stage` 保持 `Paid`，诊断预算不变 |

另有负控：未取得主机授权的 `Paid` 声明**连编码都不允许**（`QueueNpcTradeRequest` 抛
`NPC trade: native payment lacks a host reservation`），且 authority 账本不变。
再加 16 组 `CanAdvancePayment` 全矩阵断言，把上述窄规则逐对钉死，防止以后被放宽成通用终态绕过。

变异体（新增 4 个，全部必须被杀死）：

| 变异 | 位置 | 期望 |
| --- | --- | --- |
| `payment-resolution-removed` | core：删掉 `Uncertain → Paid` 分支 | 杀（ledger 层 + 夹具层） |
| `payment-advance-widened` | core：`if (current != Reserved) return true;` | 杀（`Uncertain → Cancelled` 不再是拒绝） |
| `payer-retry-query-only` | adapter：回执一律降级为 Query | 杀（setup B） |
| `stale-receipt-raises` | adapter：去掉单调拒绝前置判定 | 杀（setup D） |

红/绿（最终文件）：

- 红：把三处修复分别撤掉（即上表 4 个变异体），套件必须变红 —— 本轮实测 `mutant-payment-resolution-removed`、
  `mutant-payment-advance-widened`、`mutant-payer-retry-query-only`、`mutant-stale-receipt-raises` 全部被杀死
  （exit≠0），即红/绿由同一份最终 source + runner 互相印证，而不是另一批次的历史输出。
- 另有更早一次「只加夹具、未加修复」的真实红：`native-boundary-adapters` 失败于
  `ASSERT: the payer's durable receipt resolves the recovered unknown outcome`（回执被丢弃，stage 停在 `Uncertain`）。
  该次夹具尚未改为真实消费器，只作为缺口方向的旁证，不作为最终证据。
- 绿（最终）：`build/npc-transactions-20261013-021421-038/result.json`，
  `ledger-wire` 350 项、`native-boundary-adapters` 164 项（基线 114）、共 37 个 case 全部 PASS、
  35 个变异体全部被杀死；命令 `pwsh -NoProfile -File tests/test_npc_transactions.ps1`（csc `-langversion:5`，
  离线普通 CLR，未运行 Unity 原生方法体）。

主审复核建议：只需重跑 `tests/test_npc_transactions.ps1`（含变异扫描）并与 `local/issue10-20261013-021421-038/result.json`
逐项比对；该 `result.json` 内嵌 `inputs.json` 的逐文件 SHA256，可独立核对 source/runner 身份。

## 5. 未覆盖边界（不得当成实机通过）

- 未运行任何 Unity 原生方法体：不启 EtG、不跑 FSM/物理/渲染，未执行原生 `TossPlayerEquippedGun`。
- 未运行四 lane / Steam 网络；`npcTradeInbox`、`SendRunPacket`、客户端磁盘与主机文件均为私有夹具替身
  （主机的 `CaptureHostNpcTrades`/`RestoreHostNpcTrades` 是**真实产品代码**，但 checkpoint 由夹具构造）。
- `NpcTradeActionCurrent`/`ResolveNpcService`/`ValidateNpcReservationNative`/`NpcRemoteInReach`/`CanUseLocalNpc`
  在夹具中是替身；原生服务解析、距离与姿态判定、真实付款人姿态未覆盖。
- 未做真实 Steam 反馈、未做真实异地四人连续通关；本证据只到「离线 + 私有夹具」层。
- 旧层对账的**真实楼层切换**由夹具直接推进 `hostFloorCounter` 并构造 `HostCheckpoint` 触发，
  未经过真实楼层生成/检查点发送链；`checkpoint.players` 只放一个空载荷。

## 6. 每轮容量与清理

- 本任务开始时（基线段）：`build` 3566 文件 / 211,907,699 字节。
- 本轮共产生 10 个 `build/npc-transactions-20261013-*` 测试目录，合计 17,675,839 字节，**全部已删**；
  删除前逐一核对绝对路径必须位于 `build\` 之下（`PATH_ESCAPE` 自检），删除后 `build` 内不再有
  `npc-transactions-*` 目录。
- 只保留轻量结果与身份：`local/issue10-20261013-021421-038/result.json`（16,939 字节）与
  `inputs.json`（4,669 字节）。二者只有 `.json`，不含 `.exe`/`.log`/工具生成 `.cs`，因此按 #20 边界
  没有可执行清理项，不需要 `tools/prune_local_outputs.ps1` 回执，也**未**调用 `tools/prune_local.ps1`。
- 清理后 `build`：3779 文件 / 229,080,532 字节（本任务净贡献 0 字节 build 输出）。
  相对基线的剩余增长来自其他工人本轮各自的测试运行，不属于本任务范围，未触碰。
- 按最新指令**不扫描全 `local`** 作本任务容量，也不触碰正式插件、游戏资源、存档、配置、`.codegraph`
  及其他工人的目录/文件。
- 未 commit、未 push：`git diff --stat` 仅上列 6 个独占文件；`docs/current` 共享进度文件未改。

## 7. 审查返工（F2，2026-10-13；task_f8ce6518bf16 / ctx_60825349e011）

本节**追加**，不改写上文任何失败记录与旧口径。上文 §4 的绿色（`local/issue10-20261013-021421-038/result.json`）是对当时
source/runner 形态的**真实记录**，但其 runner 形态已被主审拒绝（批次留在 `build`、`$ok` 在 try 外、无自动清理、
未绑定 csc、无前后 source fence），故**不再作为可复跑证据**；本节给出取代它的形态与结果。基线由 #14 纯离线审计推进到
`3a23bb8ac665c24ba10a716bcbce076402eddac6`（`HEAD == origin/main`），原三处产品修复原样保留、未回退。

### 7.1 更正过宽结论（不改正确控制流）

主审指出的两点已核实并更正，见上文 §2.2 的「纠正」段：`RetryNpcTrade` 的真实控制流是
`src/EtgMultiplayerNpcTradeDelivery.cs:390` 先 `if (!RetryNpcTradePayments(trade)) return;`，再 `:391-398`
的 `proposedResult` 分支（`:395 trade.floor == myFloor ? Result : Query`）。**楼层门禁只落在奖励提交 lane**；
**付款重试 lane 不受楼层限制**，旧层 trade 付款未决时照样发 `Reserve`/`Query`/`Payment` 回执。
旧文「旧层 trade 只走 Query」与 `:395` 单行引用均过宽/过时，已改；产品控制流未动一行。

### 7.2 真实重试入口正控（取代直接调用 `RetryNpcTradePayments`）

runner 新增纳入**真实入口链**：`private void TickNpcTransactions(`、`private void RetryNpcTrade(` 及其依赖
`private void MaterializeNpcTradeReward(`（`EtgMultiplayerNpcTradeDelivery.cs`）与
`private bool NpcRewardOriginCurrent(` + 真实 `private sealed class NpcRewardOrigin`（`EtgMultiplayerNpcRewardOrigin.cs`，
该文件新纳入快照表）。`RetryNpcTradePayments` 仍是**被真实入口调用**的实现，不再由夹具直接调用。
新增 source fence：`RETRY_ENTRY_SHAPE` 要求 `private void RetryNpcTrade(` 唯一、且 `RetryNpcTrade(trade);`
调用点恰为 1（即 tick 只从这一处进入），声明数或调用点数变化即 `throw`。

夹具与真实链路（leg 1 / leg 3 均走此路）：

1. 真实 `CaptureHostNpcTrades()` 把主机权威 trade 编码落盘（真实产品序列化）；
2. 推进楼层（主机 `hostFloorCounter` 与客户端 `myFloor` **同时**前进，旧 trade 的 `trade.floor` 保持旧层）；
3. 真实 `RestoreHostNpcTrades(checkpoint)` 消费：断言 `recovered.floor == 旧层`、`epoch/branch` 已重绑、
   `stage == Uncertain`（**该 `Uncertain` 由真实消费器产出，不是手填**）；
4. 客户端持有持久 `local == Paid`；leg 3 再经真实 `Query` 回执把客户端镜像的 stage 也变成 `Uncertain`；
5. **真实入口** `TickNpcTransactions()` → `RetryNpcTrade` → `RetryNpcTradePayments`，经真实
   `QueueNpcTradeRequest` 编码进真实出站队列，再由真实 `TickNpcTradeNetwork` 分片、`Pump` 走真实
   `HandleNpcTradeRequest`/`HandleNpcTradeReply`；
6. 断言 authority 由 `Uncertain` 结算为持久 `Paid`（`unresolved == 0`、账目闭合）、共享诊断预算未被消耗。

同轮补的负控/边界（均经同一真实入口，setup 实际不同）：

| # | setup | 断言 |
|---|---|---|
| A | 真实旧层对账 + 客户端持久 `Paid` + 真实入口 | 必须发 `Payment` 回执并把 authority 结算为 `Paid`（修复 2 承重） |
| B | 先经 `Query` 得知 `Uncertain`（客户端镜像 stage 也是 `Uncertain`） | 重试仍必须携带回执，不得退化成无限只读 `Query` |
| C | 同层重复/结果后迟到回执 | 幂等、不报错、不消耗诊断预算 |
| D | 对已 `Paid` 的矛盾退款声明 | 被单调拒绝且**不抛异常**（修复 3） |
| E | 未知且**无**持久 `Paid` | 仍只发只读 `Query`，绝不声称已付（不可凭空断言） |
| F | 旧层奖励重发 | 奖励提交 lane 被楼层门禁挡住：`TickNpcTransactions` 只发 `Query` 不发 `Result`；反向正控 —— 当客户端回到该 trade 自己的楼层时同一入口**会**发 `Result`（证明不是被永久拒绝而过绿），而 authority 已在新层，仍拒绝重新授予 |

### 7.3 runner 基础设施（按主审要求重做）

- **全新独占 GUID Temp 夹具**：`%TEMP%\npc-tx-issue10-<guid:N>`，生成前断言它在规范 Temp 直接根之下、
  且其**全部祖先**无重解析点；生成后再断言树内**自身及后代**无重解析点。
- **整个生成纳入 `try`/`finally`**：`finally` 内重新核验规范绝对路径与重解析点，统计 `bytesBefore`/`bytesAfter`，
  同 pwsh 递归自清（实测 `fixture=DELETED bytes=5414768->0`）。`$ok` 判定移入 try 内。
- **绑定 csc 与实际引用**：`state.compiler` 记录 csc 绝对路径、SHA256、FileVersion；`inputs` 清单逐文件
  path/snapshot/sha256/bytes；**前后 source fence**：结束前对每个输入重新取 SHA 并比对，实测 `sourceFence=STABLE`。
- **变异编译失败不算杀死**：编译失败路径打印 `COMPILE_FAILED ... (not a kill)` 并 `throw FIXTURE_COMPILE_FAILED`，
  绝不把 build error 记成覆盖。
- `local` 每次运行**只写一个** `result.json`（内嵌 inputs 身份、compiler 身份、用例/变异逐项结果、容量与清理）；
  Temp 夹具不留任何残件。

### 7.4 本轮命令、身份、红绿

```
pwsh -NoProfile -File tests/test_npc_transactions.ps1              # 含 36 变异扫描
& '.\tests\test_npc_transactions.ps1' -NoMutations                 # 仅两基础用例（调试/快速复核）
```

结果（最终 source/runner）：

- `ledger-wire` **350** 项 PASS；`native-boundary-adapters` **175** 项 PASS（返工前 164，新增 11 项真实入口断言）；
- 共 **38** 个 case 全部 PASS，**36/36** 变异体全部被杀死（新增 `mutant-retry-entry-skips-payments`：把真实入口
  的付款调用短路，若产品真的跳过付款即被杀死）；
- `fixture=DELETED bytes=5414768->0 sourceFence=STABLE`；`result.json` = `local/issue10-20261013-024925096-a68fb625/result.json`
  （23,498 字节，sha256 `7C844B7D46ADFA46…`）。

输入身份（本轮跑完后重取，与 `result.json` 内嵌清单一致）：

| SHA256(前 16) | 字节 | 路径 |
|---|---|---|
| `8BE7C535EF412355` | 22154 | `src/NpcTradeLedger.cs` |
| `E6B0F2E9B9F73FDF` | 7574 | `src/NpcTradeWire.cs` |
| `5FFD58DB78AA90F5` | 22957 | `src/EtgMultiplayerNpcTradeNetwork.cs` |
| `E5C8A0E69C80A22C` | 18629 | `src/EtgMultiplayerNpcTradeStorage.cs` |
| `A230EDBF5E669648` | 29783 | `src/EtgMultiplayerNpcTradeDelivery.cs` |
| `A71284118A8397C8` | 19446 | `src/EtgMultiplayerNpcTradeAdmission.cs` |
| `5111A8D2CD79E79E` | 15732 | `src/EtgMultiplayerNpcRewardOrigin.cs` |
| `6005EE35E30B72EC` | 18583 | `src/EtgMultiplayerPickupAcquisition.cs` |
| `690C95C475BA3C4A` | 73697 | `src/EtgMultiplayerPickups.cs` |
| `3C4310382A6871A1` | 14421 | `src/EtgMultiplayerPickupState.cs` |
| `2307F2982ABF7366` | 12195 | `src/EtgMultiplayerNpcInteraction.cs` |
| `1D014BF7B4B2A5E0` | 24984 | `tests/NpcTradeLedgerTests.cs` |
| `11C540343DC731B7` | 73779 | `tests/NpcTradeAdapterTests.cs` |
| `4671A2B65FD2EFB1` | 24712 | `tests/test_npc_transactions.ps1` |

本轮**未新增产品修复**：真实入口正控在最终 source 上直接为绿，说明 §3 的三处修复已覆盖该真实链路；
`NpcRewardOrigin` / `NpcRewardDelivery` / `UnityEngine.Object` / `Gun.DropGun` / `DebrisObject.Priority` /
`EphemeralObject` / `GameManager.IsLoadingLevel` / `npcRewardDeliveries` / `npcRewardOriginGeneration`
改为**真实产品类型/成员**（`NpcRewardDelivery` 只保留被内联代码读取的 `origin` 字段形态，见夹具注释）。

### 7.5 本轮容量与清理

- Temp 夹具：`%TEMP%\npc-tx-issue10-*` 残留 **0** 个（runner `finally` 自清 + 逐次人工复核）；
  `build/npc-transactions-*` **0** 个 —— 本轮 runner 完全不写 `build`，不再产生整批输出。
- `local`：本轮每次运行只写 1 个 `result.json`。调试迭代共产生 9 个中间 `result.json`
  （`024330535`/`024543425`/`024618995`/`024630012`/`024740956`/`024803293`/`024848537`/`024916821` 及上一轮 `021421-038` 的 2 文件），
  均**属结果类**：按 #20 边界「结果/必要输入不删」，且 `local` 只能经 `tools/prune_local.ps1` schema 3 授权执行，
  本轮**未**现场删除、未改名、未搬移、未补录来源；保留用途 = 迭代过程与旧口径回执。
- 清理前后容量按 fixture 统计记录在每份 `result.json`（`bytesBefore -> 0`）；`build` 与正式插件、游戏资源、
  存档、配置、`.codegraph`、其他工人目录本轮**零改动**。

## 8. 审查返工（F3，2026-10-13；task_e64d8cdfebc4 / ctx_48597a2d0284）

产品三处语义改动（第 3 节）本轮**冻结未动**，未扩大 NPC 行为范围；只修运行器与记录口径。

### 8.1 主审指出的 5 项运行器缺陷与修复（`tests/test_npc_transactions.ps1`）

| # | 缺陷（修订前） | 修复（现行为） |
| --- | --- | --- |
| 1 | 结束只记 `compilerAfter`，从不与 `compiler` 比较，编译器漂移仍可 `sourceFence=STABLE` | 比较两次哈希得 `compilerChanged`；为真则置 `sourceFence=CHANGED`、`ok=false`、`COMPILER_CHANGED_DURING_RUN`、退出非 0 |
| 2 | 结束重哈希若抛错会在 `finally` 内提前跳出，真实 Temp 清理与 `result.json` 都不执行 | 栅栏读取包在独立 `try/catch`：异常只写 `fenceError` + `sourceFence=FENCE_ERROR` + 失败标记，**不阻止**其后的必做清理与结果写入 |
| 3 | 清理 `BLOCKED_*` 时仍按 `ok` 给 `PASS`，无异常时 `exit 0`，CLI 绿掩盖残留 | 拆出 `testPassed` / `cleanupOk` / `status` / `exitCode` 四字段；`status=CLEANUP_BLOCKED`、`exitCode=1` 且抛 `ROUND_CLEANUP_NOT_COMPLETE`；新增 `residualPaths`（真实残留清单，源读取失败时也照记 before/after/residue）；另加 `ROUND_NOT_GREEN` 兜底，禁止 `testPassed=false` 走到绿退出 |
| 4 | `Get-LivePaths` 只按 `csc`/`test` 名字筛且要求可执行文件在 fixture 下，装在 `%WINDIR%` 的 csc 永不匹配 | 改为**记录本轮真实子进程**：`Invoke-RoundProcess` 用 `Start-Process -Wait -PassThru` 逐个同步等待并记下 `pid`/`exitCode`/`waited`；清理前用 `Get-LiveRoundProcesses` 核实每个 PID 已退出。不扫描全机命令行、不按名字白名单、不杀任何进程（含系统 `conhost` 与其他工作者） |
| 5 | 结果里写死 F2 的 `task`/`dispatch`，主审复跑会被冒认成旧执行 | 拆为 `implementationProvenance`（仅实现来源）与 `run`（现场记录：`pid`/`utc`/`powershell`/`edition`/`executable`/本进程 `invocation`/`script`/`user`/`machine`） |

### 8.2 函数边界负控（本轮合成 Temp；**未**修改真实产品或编译器）

做法：把 runner 逐字复制到本轮全新 Temp 根下的三份副本，各注入**一处**文本变异（同时把 `$project` 指向真实仓库、
把 `$localDir` 重定向到 Temp，避免污染仓库 `local/`），以 `-NoMutations` 运行并读取各自的 `result.json`。
变异锚点缺失即 `mutation anchor missing` 直接判失败，不做静默替换。

| 控制 | 注入变异 | status | testPassed | cleanup | sourceFence | compilerChanged | exit | 结果落盘 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A 栅栏读取失败 | 栅栏块内直抛 `NEGCTL_FENCE_READ_FAILED` | `FAIL` | False | `DELETED` | `FENCE_ERROR` | False | 1 | 是（`fenceError` 非空） |
| B 清理受阻 | 跳过 `Remove-Item`，故意留残留 | `CLEANUP_BLOCKED` | True | `BLOCKED_RESIDUAL` | `STABLE` | False | 1 | 是（`residualPaths` 记 20 条） |
| C 编译器漂移 | `compilerAfterHash` 换成固定串 | `FAIL` | False | `DELETED` | `CHANGED` | True | 1 | 是 |

三项 `expectMatched=True`。A/C 证明「栅栏失败也要清理」，B 证明「测试通过也不能用绿退出掩盖残留」：
B 的实测容量 `728564 -> 728564`、`residualPaths` 20 条、退出 1。B 留下的夹具由控制脚本按同套安全检查
（Temp 内、祖先无重解析点）删除，控制根与副本一并清理（本轮 `npc-tx-*`/`npctl-*` 残留 **0**）。

### 8.3 保留项与回归（本轮实测）

- `ledger-wire` 350 项、`native-boundary-adapters` 175 项（38 case）、变异体 **36/36** 全部击杀
  （编译失败**不计**为击杀，实测 `mutantsCompileFailed=0`）；真实 `TickNpcTransactions -> RetryNpcTrade -> RetryNpcTradePayments`
  正控（含旧层对账携带 durable Paid 回执、旧层奖励只查询）全部保留，字符串花括号提取为既有模式，本轮未改。
- 绑定输入 13 个（含 6 个受审源与 `NpcRewardOrigin` 等），前后 source fence `STABLE`、`compilerChanged=False`。

### 8.4 本轮身份、命令与容量

- 命令：`pwsh -NoProfile -File tests\test_npc_transactions.ps1`（pwsh 7 绝对路径，禁 5.1）。
- 执行身份（`run`，现场记录）：`pid=33848`、`utc=2026-10-12T19:03:43.2924251Z`、`powershell=7.6.5`、`edition=Core`；
  实现来源另记为 `task_f8ce6518bf16 / ctx_60825349e011 (F2 implementation; not this run)`。
- 唯一结果：`local/issue10-20261013-030343290-72cdb30a/result.json`（SHA256 `0764FE0469FC5BC242C143C7C5DBBAF4F16D9C66B76BD3535684ED4DF727B375`），
  `status=PASS testPassed=True cleanup=DELETED exitCode=0 bytes=5390798->0`；本轮子进程 76 次调用全部 `waited=True`。
- Temp：本轮新建夹具自动清理后残留 **0**；负控脚本及其三个副本/结果一并删除（`100048 + 6110` 字节）。
- `local`：本轮只**新增 1 个**轻量 `result.json`；既有 10 个旧 `result.json` 及更早中间 JSON **未删、未改名、未搬移、未补录来源**。
  口径更正：旧 `local` 中间 JSON 属结果类，**不是** schema 3 可删类别，不得以「schema 3 通过即可清」为由处理，
  本轮亦未调用任何删除适配器。
- `build`、正式插件、游戏资源、存档、配置、`.codegraph`、其他工人文件本轮**零改动**；未 commit / 未 push、未改共享 `docs/current` 进度文档。

### 8.5 受审源与运行器身份（本轮冻结）

| 文件 | 字节 | SHA256 |
| --- | --- | --- |
| `src/NpcTradeLedger.cs` | 22154 | `8BE7C535EF412355614358DEC2566B4C1946DF786090E05DB8FBC29DD53FA6C4` |
| `src/NpcTradeWire.cs` | 7574 | `E6B0F2E9B9F73FDFCC008D4817A0D10E98A6CCD34ABEB66C030886839B1DA088` |
| `src/EtgMultiplayerNpcTradeNetwork.cs` | 22957 | `5FFD58DB78AA90F5BEC5EC12B43E4999F66A7F27D50EE403C11D7A4ECDD54668` |
| `src/EtgMultiplayerNpcTradeStorage.cs` | 18629 | `E5C8A0E69C80A22C10EBC987D39F20CB51DFB6A339D57D81CB79056919F6D99E` |
| `src/EtgMultiplayerNpcTradeDelivery.cs` | 29783 | `A230EDBF5E669648657FFE20D01029764A4AC305528EFA16FE3E6094922121A5` |
| `src/EtgMultiplayerNpcTradeAdmission.cs` | 19446 | `A71284118A8397C874AA789CE479684946D44D762CB151B25995D4E490811A66` |
| `tests/test_npc_transactions.ps1` | 29673 | `6B45EF332D19AF85FC36312673709DC35F5116A9140C3B53AF0B5CFDA7C13EB3` |

## 9. 主审独立复跑回执与台账增量（F4，2026-10-13；task_712317948513 / ctx_6ea6bd95bb97）

### 9.1 基线区分（三份身份不得混用）

- **起始基线**（F 派发时）：`23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`。
- **当前 HEAD / origin/main**：`3a23bb8ac665c24ba10a716bcbce076402eddac6`（#14 纯离线审计增量提交）。
- **F / F2 / F3 历史**：F（缺口定位 + 三处最小修复 + 旧层红绿，当时 350/164）、F2（返工：真实
  `TickNpcTransactions → RetryNpcTrade → RetryNpcTradePayments` 入口正控 + runner 基建重写，350/175、38 case、36 变异体）、
  F3（runner 5 项缺陷返工 + 三项函数边界负控）。三者的旧结论与旧失败记录**一律保持原样、不改写成最新成功**，
  也**不是**本次主审独立复跑。

### 9.2 主审独立复跑（外部执行，非本 worker 结果）

- 结果文件：`local/issue10-20261013-031403033-d8358d10/result.json`，**40899 字节**，
  SHA256 `58D43352683876242345844587AD660324E23E73C237D65ABB6BE04224DEFF82`。
- `status=PASS`、`testPassed=True`、`cleanup=DELETED`、`cleanupOk=True`、`exitCode=0`。
- 绑定 13 个输入前后 `fenceStable`（0 个变化）、`compilerChanged=False`（编译器两次哈希一致）。
- `ledger-wire 350` + `native-boundary-adapters 175`、`cases=38`、变异体 **36/36**、`mutantsCompileFailed=0`。
- Temp 容量 `5398300 → 0`，且该夹具目录**已不存在**；`residualPaths=0`；本轮 **76 个子进程全部 `waited=True`**。
- runner 实际运行环境为 **PowerShell 7.6.5 / Core**（按现场记录，不照抄 7.6.6）；`run.pid=6328`、
  `utc=2026-10-12T19:14:03…`；未清理任何旧 `local`。
- 本 worker 同口径结果为 `local/issue10-20261013-030343290-72cdb30a/result.json`（40894 字节，
  SHA256 `0764FE0469FC5BC242C143C7C5DBBAF4F16D9C66B76BD3535684ED4DF727B375`，`run.pid=33848`）。
  **两份结果并列引用、互不替代**；只有主审那份算独立复跑。

### 9.3 台账增量（`tools/sync_implementation_progress.json`）

- 只改 `groups[]` 里 `transaction-result` 一项：`evidence` 追加 3 条（上述两份 `result.json` 与本文件），
  并新增子项 `npcTransactionOfflineIncrement20261013`（缺口、修复、受审源 6 个 SHA、主审复跑回执、边界、未主张项）。
- `status` / `implemented` / `remaining`、其它 7 组、`commands`（82 条）、`schema`（4）、完成总量与
  `closeoutEvidence` **全部未动**；LF 行尾与既有缩进格式保持，`git diff --numstat` 为 **+57 / -2**，改动全部落在该组内。
- F4 写入后文件为 **248662 字节**、SHA256 `D43CB85A8CE8756AB5AEC6AB53C43209246E3336EBDA0967795B8DFD56BA77A4`——
  **该状态不是合法 JSON**（新增子项末尾多一个逗号），见 §10 更正；**最终身份以 §10 为准，`D43CB85A…` 已作废**。

### 9.4 证据层级与未主张（不得越级）

- 证明层仅：**普通 CLR** + 受控原生/传输/存储替身 + 离线文件；**未**执行 Unity 原生方法体、未启动 EtG、
  无四 lane 与 Steam 网络。
- **不主张**：整个 NPC 同步或全部玩家可见同步完成、真实游戏/四端/Steam 验收通过、任何完成总量或机制关闭。
- 旧 `local` 结果 JSON 属结果类，**不是** schema 3 可删的单文件，不得以「准备计划即可删」处理；
  本轮未删除任何旧文件、未生成新辅助脚本、未做全仓盘点、未补录旧批来源。
- 共享 `docs/current/PROJECT_STATUS.md` / `NEXT_GOAL.md` 当前处于 C 的提交序列冻结期，本轮**未写**；
  待主审授予后再做公共摘要短更新与同步。
- 产品与测试/runner 六文件本轮**冻结未改**（身份见 §8.5）。

## 10. F4 台账尾逗号更正与最终身份（F5，2026-10-13；task_e69a06f1068c / ctx_ed4d757be6d9）

### 10.1 失败事实（纯文档/台账更正，**不是**产品红绿）

- 主审用纯内存严格解析器读 F4 台账即抛：
  `The JSON object contains a trailing comma at the end which is not supported in this mode. LineNumber: 3003 | BytePositionInLine: 4.`
- 本 worker 复核确认：`tools/sync_implementation_progress.json` 第 3003 行是新增子项
  `npcTransactionOfflineIncrement20261013` 的闭合 `},`——它是该 group 对象的**最后一个成员**，不得带尾逗号。
- 漏检原因：F4 自检只用 `ConvertFrom-Json`，而它**容忍**尾逗号 ⇒ **容忍型解析器不能作为 JSON 合法性的唯一证明**。
- 该失败**只影响台账 JSON 的合法性**，不改变 F/F2/F3 的任何产品结论、测试数字或主审独立复跑回执（§9.2）；
  **不得把它写成新的产品红绿或新的测试轮次**。

### 10.2 更正与严格验证

- 更正内容：仅删除该行多余逗号（**1 行**），未整体重排、未重格式化、未排序，未制造无关 diff。
- 严格解析器 `System.Text.Json.JsonDocument.Parse`（不允许尾逗号）：更正前 **`FAIL`**（同上报文）→
  更正后 **`CURRENT_STRICT_OK`**；HEAD 版本为 `HEAD_STRICT_OK`（即该缺陷由本次新增引入，非既有）。
- 结构化比较 HEAD（blob `fb7122cd43ba0d2bd799424aaea5c84fe891cc3f`，244681 字节）：
  `schema` / `status` / `protocol` / `scope` / `remainingCommon` / `phaseZero` / `closeoutEvidence` /
  `commands`（82 条）**全部相同**；其余 7 个 group（含各自 `status`）**逐组相同**；
  `transaction-result` 仅新增键 `npcTransactionOfflineIncrement20261013` 且 `evidence` 19 → 22
  （原 19 条为前缀、逐条相同），其余字段 `id`/`status`/`implemented`/`remaining`/`recoveryAndOwnershipV47` **相同**。
- 更正后最终身份：**248661 字节**，SHA256 `1DECEE48D4B0A8EE0092C106A6B507E1A7BC88A067A6C5533CDFC5CA80F35BF8`；
  `git diff --numstat` = **+56 / -1**，改动全部落在该 group 内。
- **`D43CB85A8CE8756AB5AEC6AB53C43209246E3336EBDA0967795B8DFD56BA77A4` 已作废，不再作为最终身份引用。**

### 10.3 基线时点（各标时点，不自含未来 SHA）

- 起始基线（F 派发时）：`23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`；
- F 获主审独立复跑时基线：`3a23bb8ac665c24ba10a716bcbce076402eddac6`；
- 本次准备提交前基线：`2918355e9f88dc6aef10a6b336eba63c05481192`（#19 离线工具层 8 路径同步）。
- 本文件**不写入**本次同步将产生的未来 commit SHA；具体同步结果以 Gitea Issue 回执与后续 Git 核对为准。

### 10.4 本轮清理与边界

- 本轮**未跑测试、未做清理、未生成新试验产物**：无新 Temp、无新 local 结果、未删除任何旧 local 或 Temp、
  未改动历史独立结果与失败记录。
- 共享 `PROJECT_STATUS.md` / `NEXT_GOAL.md` 本轮只更新 **#19 已同步状态**与 **#10 离线摘要**；
  不改完成总量、不改其它 7 组 `status`、不关闭 #10 与整体 Goal。

