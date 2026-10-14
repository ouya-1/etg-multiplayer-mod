# #6 主动道具权威结果与可靠重传（C10+R11 / DSH 离线回归证据）

范围：`src/EtgMultiplayerActiveEffects.cs`、`tests/ActiveItemAuthorityTests.cs`、
`tests/test_active_item_authority.ps1`、本文档。不含 UI、协议文件、World opcode 与游戏内执行。
`#6` 与通用 Goal 保持开放；未 commit、未 push。

## §0 身份与基线

| 项 | 值 |
| --- | --- |
| 基线 | `eeb7292f131f347cdab773cde39c567a80b43726`（origin/main） |
| 改前产品 | `src/EtgMultiplayerActiveEffects.cs` 158,410 B `9AE0C91C…BEC21FF`（2,563 行） |
| 改后产品 | 181,022 B `D430FD8CB89C33DE7348CC2D4B0E79EAE06A62DB3032B05059FE1AE4B6BCCDED` |
| 夹具 | `tests/ActiveItemAuthorityTests.cs` 61,923 B `F10A4631A5006012AED5800881E899B72A160E3C05E8199BDDA75A935C690194` |
| runner | `tests/test_active_item_authority.ps1` 79,326 B `C1F5E0509E98CAA79323B5380958ACD30E534F3715EEC0398018EC8CF9533B73` |
| 抽取器 / csc / Roslyn | `19B871C3…` / `46809206…` / `A273EDFF…` + `CEE45314…`（runner 输入围栏逐项记录） |

runner 在生成前抓输入身份（源码/夹具/自身/抽取器/csc/System.dll/System.Core.dll/实际 pwsh/
两个 Roslyn 程序集），finally 后逐一复验；两轮正式运行 `inputs.fence.stable = true`。
结果一律 `CreateNew`，退出码由 `Get-RunExitDisposition` 单独决定：结果写失败、身份漂移、
清理失败、源码钉失败都非 0。

## §1 已证实的真实缺口（改前源码，HEAD 行号）

```csharp
            uint watermark;
            bool replayed = activeItemWatermarks.TryGetValue(connection.assignedSlot, out watermark)
                && ordinal <= watermark;
            if (replayed)
            {
                activeItemUseDuplicates++;
                SendActiveItemUsed(connection.assignedSlot, itemId, ordinal, profile, point,
                    ActiveItemResultExecuted, ActiveItemReasonNone);
                return;
            }
```

1. **应答点不是实际落点**：`point` 是请求点；profile 7 的真实结果是 `PickEscapeDestination()`
   选出的房间（`:1253-1271`），profile 9 是 `cover.transform.position`，profile 10 是
   `activeItemRopeAuthorityRoom`。首答丢失后重发会把客户端送到错误位置。
2. **水位被当成"执行过"的证据**：水位在 `:1364` 执行**之前**写；执行抛异常（`:1385-1392`）后
   `ordinal <= watermark` 依然命中 `replayed` 并回答 `Executed`。
3. **失败被粉饰**：`:1383 catch` 之后旧代码仍走 `:1394 activeItemUseExecuted++` 与 `:1398` 广播
   `Executed`；已发生的部分副作用没有任何"未知"表达。
4. 主审 `msg_a95e3f92eaf3` 追加指出：32 条 FIFO 淘汰未确认结果 + miss 沉默 + 客户端有界重试
   放弃，不满足验收；未知不能只是本地缓存且永不答复；缓存键必须绑定会话/楼层代次与
   认证身份；同 ID 改 payload 的冲突不得回放旧 `Executed`；重绑必须连同水位一起处理。

## §2 改动（只动本文件）

### 2.1 结果记录与重传（C10）

- **有界、按连接世代归档的应答记录**：`ActiveItemAnswerCapacityPerSlot = 32`；
  `activeItemAnswers`（`incarnation → ordinal → ActiveItemAnswer`）、`activeItemAnswerOrder`、
  `activeItemAnswerIncarnation`，另加世界代次 `activeItemAnswerGeneration`。
- `ActiveItemAnswer` 保存：上线时的 28 字节原包、结果/原因、item/profile、**请求点与 flags**
  （用于识别冲突）、世代、是否被发起端确认、下次慢重播时间、`unknown` 标记。
- **重传只回放记录**：命中且非 unknown → `BroadcastWorldPacket(recorded.packet)`，与首答字节完全相同。
- **水位不再冒充执行**：水位命中但无记录 → `activeItemUseUnprovenReplay++`，不应答也不重放。
- **成功路径写真实落点**：`AnswerActiveItemUse(..., requestFlags, point, applied, Executed, None)`。

### 2.2 结果合同（R11，编码已按主审要求报备 `msg_835305028678`）

| 语义 | 编码（28B 布局不变、无新 opcode、不动 Protocol 文件） |
| --- | --- |
| `Deferred`：尚未接纳（记录满 / 与记录矛盾），不执行、不丢结果、不冒充成功 | 应答 `0x5E`，`byte[5]=0`(Rejected)，`byte[6]=6` |
| `Indeterminate`：权威确实未知（效果抛错），终局、不退款、不盲重放 | 应答 `0x5E`，`byte[5]=0`，`byte[6]=7` |
| 发起端回执：确认收到了权威结果 | 复用请求 `0x5B`，`byte[26] |= 0x80`，同 ordinal/item/profile/point |

旧端拒绝规则（已报备）：`byte[5]=2` 不存在（不新增结果子类型），未知 reason 在旧端按"非 Executed"
处理——不套用任何效果、摘掉 pending，行为降级为"不应用"，绝不假成功；回执沿用**已被接纳**的
ordinal，旧权威的 watermark 在接纳时（执行之前）已推进，因此旧权威只会回放旧应答、绝不二次执行。

- **接纳先于执行**：`EnsureActiveItemAnswerRoom` 在任何解析（逃生目的地会消耗随机数）与副作用
  之前预留记录位；满时先回收**已确认**记录，仍满 → 回 `Deferred`，什么都不执行。
- **未确认结果永不消失**：只由发起端回执、连接世代重绑、世界代次清理回收；没有 TTL/FIFO。
- **压力恢复状态机**：容量压力下对未确认记录按 `ActiveItemAnswerResendInterval = 1s` 慢重播
  （计数 `activeItemAnswerResends`），收到回执即确认；不是高速重试，也不把 6 秒放弃当完成。
- **冲突不回放旧结果**：同 `(incarnation, ordinal)` 但 item/profile/point/flags 变了 → 回
  `Deferred`（不摘 pending）并计 `activeItemUseConflicts`；发起端继续按原 payload 重传，命中
  原记录后收敛，合法 pending 不被误消。
- **未知 ≠ 沉默**：效果抛错 → 记录 unknown（重传绝不二次执行）并回 `Indeterminate`。
- **身份/代次**：槽位重绑时**连同水位一起清除**（新 incarnation 的 ordinal 1 不再被旧 watermark
  挡住）；`ClearActiveItemState` 递增世界代次并清空记录与水位；记录自带世代，跨代即视为不存在。
- **客户端**：`Deferred` 保留 pending（`activeItemUseDeferredAnswers++`）；`Indeterminate` 摘
  pending 终局且不套用（`activeItemUseIndeterminateAnswers++`）；收到 `Executed` 且
  `byte[25]==mySlot` 时回执（`SendActiveItemReceipt`）。
  已接受的 `packet[25]` owner 门禁与共享治疗去重未动。

### 2.3 夹具与 runner

- 夹具驱动**真实**调用链：真实 `HandleActiveItemUse`（真实 `PickEscapeDestination()` 随机选房、
  真实 `ActiveItemReason*` 拒绝）→ 真实 `SendActiveItemUsed` 编码 → 首答不下发 + 客户端真实
  `TickActiveItemRequests` 重传 → 真实 `HandleActiveItemUsed` 套用/摘 pending/回执。
  请求点 `(12,10)`，权威落点 `(100,200)` / `(300,400)`；原生世界半场仍是受控替身。
- runner 抽取清单补齐真实成员（含 `HandleActiveItemUse`、`PickEscapeDestination`、`RoomName`、
  原因码、预检状态、记录与合同成员）；同一行多变量声明只列首名（C4 教训：列第二名会重复发整行 → CS0102）。
- 新源码钉 17 条（记录回放/实际落点/水位不冒充/失败不宣告/容量 32/按确认回收/回执只确认/
  Deferred 非结果/未知终局/客户端终局/重绑清水位/世界代次/接纳先于执行/真实权威入口…），
  任一不满足即 `WIRE_PIN` 硬失败。
- 变异控制在 R11 扩为 **5 个变体**（见 §3）。

## §3 红证据：改前行为逐条复刻（实测）

改前树无法承载本夹具：共享抽取器按名字取节点，改前源码没有这些成员，结果是**编译错误**而非行为红，
而 runner 明确拒绝把编译失败计作红（`compileExit` 必须为 0）。因此改前行为逐条以变异体复刻，
每个都编译通过、退出码非 0、失败的正是描述该行为的用例：

| 变异体 | 复刻的改前行文 | 编译 | 退出 | 失败用例数 |
| --- | --- | --- | --- | --- |
| `reverted-ownership-check` | `packet[25] != (byte)mySlot` → `false` | 0 | 1 | 12 |
| `reverted-recorded-replay` | 回放改为用请求点重建 `Executed` | 0 | 1 | 3 |
| `reverted-unproven-silence` | 水位命中处补播 `Executed` | 0 | 1 | 2 |
| `reverted-indeterminate-claim` | 未知改为广播 `Executed` | 0 | 1 | 5 |
| `reverted-unconfirmed-reclaim` | 回收不再要求"已确认" | 0 | 1 | 17 |

## §4 实测（真实退出码）

| 轮 | 输出目录（`local/issue6-active-authority-20261013/`） | 结果 | 退出 | 清理 |
| --- | --- | --- | --- | --- |
| 正式绿 + 5 变异 | `active-authority-r11-green-20261013-072322-255-73780ab3` | `outcome=PASS`，current `checks=108 failures=0`，5 变异全被必杀 | 0 | `CLEANED`，删 719,553 B |
| 安全路径 | `active-authority-r11-safety-20261013-072339-180-86d08100` | `SAFETY_PATH_OK`，31 控全过 | 0 | `CLEANED`，删 4,355 B |

- 绿轮 `result.json` 35,969 B `A05D34DAF341218EE2F2C02C5D536F82080AC23E6D428A9CF11D64FC813E92A8`；
  安全轮 `result.json` 24,775 B `043EAE74A02398E9E12D515DF1B02E95B2DCEF4C04313BD922FE62F7285B4B93`。
- 过程中多轮诊断运行（编译缺口、夹具时序、变异死代码等）原样留在同目录，**未删、未改名、未补录**。
- 安全路径 31 控覆盖：scratch 创建/复用/自身/子树 junction、真实子进程按身份拦截与放行、
  命令行引用拦截、已知 pid 身份变更拦截、"未知即拒"7 控、退出码策略 8 控、结果目录契约 5 控、
  以及真实子进程 `-ResultPathOverride` 端到端拒绝控。

## §5 断言矩阵（108 项，按主题）

| 组 | 项数 | 代表判据 |
| --- | --- | --- |
| 旧 owner 门禁 / pending / 治疗 / 逃生族 / 真实发送重传（C4–C9） | 48 | 他人应答保留本槽 pending 与重传身份；共享治疗只治一次；丢包后真实 tick 重传字节一致 |
| C10 真实链路 | 14 | 应答携带权威自己的落点、与请求点不同、重传与首答字节完全相同、原生动作不重复、连续两次激活都完成 |
| C10 水位与冲突 | 8 | 未记录旧序号零应答且不计执行；改写序号回 `Deferred` 并计冲突，原记录字节不变 |
| C10+R11 未知终局 | 6 | 抛错后回 `Indeterminate`（0/7）、重传同样终局、绝不 `Executed`、不二次执行、客户端终局且不套用 |
| R11 容量/背压/回执 | 22 | 32 条未确认记录后第 33 次 `Deferred` 且零执行；无回收；慢重播 1 次/秒级；回执只确认；确认后腾位并把 deferred 激活补执行 |
| R11 身份/代次/冲突 | 10 | 重绑后新 incarnation 的 ordinal 1 直接执行（水位已清）；清世界清记录；冲突不回放旧结果且原请求仍收敛 |

## §6 边界与未覆盖（不夸大）

- **回执只覆盖发起端**：`BroadcastWorldPacket` 走 `BroadcastPacket`，没有逐接收者回执通道；
  其他接收端施加共享效果是否收到**本轮没有证明**，需要新路由 case 才能覆盖，本文档不假装覆盖。
- **原生执行是替身**：没有执行任何 Unity/ETG 原生 body，也没有启动游戏；profile 7 的目的地来自真实
  `PickEscapeDestination()`，但执行分支体由夹具镜像 + runner 源码钉防漂移。
- **真实丢包/长延迟未注入网络**：首答"丢失"由夹具不下发实现，长延迟用夹具时间轴模拟。
- **`ClearActiveItemState` 未执行**：夹具以 `TestClearAnswerRecord` 镜像（清三表 + 清水位 + 递增代次），
  产品侧由源码钉证明。
- **profile 9 / 10 未逐 profile 实跑**：与 7 共用同一条记录/重传/合同路径。
- **`SubmitActiveProfile` 三重重载未抽取**（共享抽取器按名字会拒绝 `found 3`），ordinal 分配与提交前
  校验不在覆盖内。
- 未做整插件构建之外的部署、未读 DLL IL、未跑游戏内测试；本轮不声称 `#6` 完成。

## §7 相邻发现（未修）

1. 记录容量 32 与最小间隔 0.2s 的组合下，若发起端长时间不确认且持续激活，超出部分会持续
   `Deferred`——这是**有意选择**的失败方向（宁可不执行，也不丢结果、不假成功），并发强度需要
   真实联机测量。
2. 回执是"发起端已收到"的弱确认；真正的端到端确认需要协议层的 ACK/序号（属 G 的协议范围）。

## §8 清理与容量

- 每次运行只创建并只删除自己的 `%TEMP%\etgm-issue6-active-authority-<32hex>` 直接子目录；删除前核
  绝对路径/名字/父目录、祖先与整棵子树 reparse、本轮子进程身份、逐文件独占句柄。本轮运行根全部
  `CLEANED`（合计删除 723,908 B），事后 `%TEMP%` 同前缀残留 = 0。
- 轻量证据保留在 `local/issue6-active-authority-20261013/`：R11 批次 20 个目录 / 126 文件 / 754,875 B
  （含正式绿、安全轮与全部诊断轮）。**未删除任何旧 local / Temp / build**，未搬移、未改名、未补录。

## §9 复现命令

```powershell
Set-Location 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
& .\tests\test_active_item_authority.ps1 -Label r11-answer     # 正式绿 + 5 变异（约 1.5 分钟）
& .\tests\test_active_item_authority.ps1 -SafetyPath -Label r11-safety
```

## §10 状态

- `#6` 保持 **open**；General Goal 未声明完成；本轮不关闭任何 Issue、不 commit、不 push。
- 主审审查 `msg_a95e3f92eaf3` 的六项要求（容量背压/未确认不消失/未知可观察可重试/冲突不回放旧结果/
  身份与代次/先红后绿）已按 §2.2 实施并由 §3、§4 实测；精确编码报备见 `msg_835305028678`。
- C11（`task_ad656d13b7e6` / `ctx_5604679c80ea`）的五项 P1 见 §11，实测 `checks=127 failures=0`。
- 待主审独立复跑：核对 `cases[0].summary = checks=127 failures=0`、五个变体的失败清单与 §3 表一致、
  `inputs.fence.stable=true`、`cleanup.status=CLEANED`、`%TEMP%\etgm-issue6-active-authority-*` 残留 0。

## §11 C11：回执闭环、共享消费者与未知终局

### §11.1 五项 P1 的落地位置（全部在 `src/EtgMultiplayerActiveEffects.cs`）

1. **回执不再依赖 pending**：发起端把发过的回执原字节按 (owner 槽, ordinal) 存进有界环
   （`ActiveItemAckCapacityPerSlot=32`、`RememberActiveItemAck`/`ActiveItemAckLookup`）。收到重播的
   结果时先查环：命中就按**原字节**再发一次回执（`activeItemAnswerReacks++`）并直接返回——不二次施放；
   首次应答晚于 pending 被放弃时，从应答包自身构造回执（`SendActiveItemReceipt(late, kind)`）。
2. **逐消费者投递与 WouldBlock 恢复**：记录在接纳时捕获 `consumers`（heal=6 才包含全部认证槽位，其余
   只需发起端），`SendActiveItemAnswerToConsumers` 用 `TrySendWorldPacketToPeer` 逐 peer 发；被拒绝的
   投递计入 `activeItemAnswerWouldBlock` 并保留记录，慢重发按 1s 节奏补投。只有"仍存在的消费者全部
   确认"才 `confirmed`（`IsActiveItemAnswerSettled`），发起端单独确认**不足以**释放记录；消费者离开
   会话后不再阻塞。
3. **未知的终局收据**：`unknown` 记录不再存 `null` 包，而是把 `Indeterminate`（`byte[5]=0`、
   `byte[6]=7`）的真实字节记下来并入慢重发；客户端收到后以 `kind=2` 回执，记录随即可回收——32 个
   异常不再永久占满（无 TTL/FIFO、不假 Executed、不退款、不重放）。
4. **回执先校验后释放**：`HandleActiveItemAnswerConfirmation` 要求回执匹配记录的 item/profile、
   请求点**或**实际点、请求 flags、世界代次，发送者必须是该记录的消费者，`kind` 必须与记录一致
   （2 只对 unknown 且只由 owner 发出）；不匹配一律计入 `activeItemAckRejected` 且不释放；重复回执幂等。
   回执在 `packet[25]` 写结果归属者、在 `packet[6]` 写种类，旧权威读到的仍是同一个请求包。
5. **接纳仍在随机数与副作用之前**（§2.2 的 `EnsureActiveItemAnswerRoom`），且客户端在确认之前先落地
   自己的可恢复状态（先应用/记录、后回执）；C10 遗留的"FIFO 淘汰/静默即合法"注释已按实际代码改写。

### §11.2 实测（真实退出码、真实 fence）

| 轮次 | 结果 | 关键读数 |
|---|---|---|
| 首轮 `active-authority-c11-receipt-20261013-075924-365-c4350548` | **FAILED**（留证） | `checks=123 failures=3`，全部是 c11 断言的绝对计数口径（循环内已触发一次 Deferred） |
| 正式绿 `active-authority-c11-receipt2-20261013-080053-416-b2b6a73f` | **PASS** | `checks=127 failures=0`、`runExit=0`、5 变异体全部被必杀（失败用例 16/5/2/7/26）、`fence.stable=true`、`CLEANED` 删 888,871 B |
| 安全路径 `active-authority-c11-safety-20261013-080124-526-7a1ef88a` | **SAFETY_PATH_OK** | 31 控全部符合要求、`CLEANED` 删 4,355 B |

- 首轮失败原样保留，**未改写为通过**；修正的是断言口径（改用差值），不是产品行为。
- 变异体 `reverted-indeterminate-claim` 的注入点改成记录包的三元表达式（unknown 被写成 Executed），
  `reverted-recorded-replay` 改成把重播换成"请求点 + Executed"——两者都仍然编译通过且被必杀。
- `%TEMP%\etgm-issue6-active-authority-*` 残留 **0**；本轮未删除任何旧 `local/Temp/build`。

### §11.3 本轮四路径身份

| 路径 | 字节 | SHA256 |
|---|---|---|
| `src/EtgMultiplayerActiveEffects.cs` | 198,617 | `75EC348DC1988054934195B3FE4722D1A054ACFE28FF962F8C77E2EDC78A36BB` |
| `tests/ActiveItemAuthorityTests.cs` | 75,060 | `E135C7DAD9A0F5162E04A67829D9EBCFD78ECD0C6C3BE1C13BE1DE6DD5A01D7D` |
| `tests/test_active_item_authority.ps1` | 82,339 | `B348766CA7AE9AC035DB4E22D88AF06A64EF06D7C8D60EEF0AEF4F6EB723D457` |
| `docs/current/issue6-dsh-active-result-review-20261013.md` | 本文件 | 见提交后实测（写入前为 13,969 / `183820E4…`） |

### §11.4 边界（本轮未证明的部分）

- 未注入真实网络丢包/长延迟：丢失与 WouldBlock 都由夹具的投递缝（`TestWouldBlockSlotOnce`、不回投回执）
  确定性地产生；`TrySendWorldPacketToPeer` 的返回值语义来自产品源码，未在真实 socket 上复验。
- 原生 Unity 世界半场、`PickEscapeDestination` 之外的原生执行点仍是受控替身；profile 9/10 未逐档案实跑。
- 共享消费者只覆盖 heal(6)（产品里唯一会在其它进程施加半个效果的档案）；其它档案只需发起端确认。
- 旧协议号 131 的准入拒绝走既有 `packet[7] != ProtocolRevision` 分支，本轮未新增 131 包用例。
- 回执环上限 32 意味着比权威记录更老的 ordinal 不会被重复确认；该 ordinal 在权威侧同样已不存在。

## 12. C12：真实结果闭环（A/B/C/D 四项）

### 12.1 身份与基线
- 基线 HEAD `eeb7292f131f347cdab773cde39c567a80b43726`；本轮只改四个独占路径，未 commit/push，#6 与 Goal 保持 open。
- 产品 `src/EtgMultiplayerActiveEffects.cs` 205,742 B `F4938B77E3DA5A727F259D6193109D3283A458167746C70AD11B8FA789EF47A6`（C11 末态 198,617 B `75EC348D…`）。
- 夹具 `tests/ActiveItemAuthorityTests.cs` 87,279 B `5C9988891F555F989709399283BF9FB661DB469713B169057D347788B67D1354`。
- runner `tests/test_active_item_authority.ps1` 84,449 B `72325ED539FC4407D7F6B2576A13527EEDB049D38A5EA74656AF3875E69EABF8`。
- 测试树 145 checks / 0 failures，6 个变异体全部被杀（失败数 20/5/2/7/28），安全路径 31 控全绿；`%TEMP%\etgm-issue6-active-authority-*` 残留 0。

### 12.2 A：恢复由真实每帧 tick 驱动
`TickActiveItemRequests` 在权威侧（`!IsClient && hosting`）每帧对每张记录表调用 `ResendUnconfirmedActiveItemAnswers(table, hostNow)`；1 秒 cadence、按未确认消费者逐个重发，不再只有缓存满这一条路径。owner 首个回执到达、共享端被 `WouldBlock` 拒绝后无新激活时，`c12-the-host-tick-re-sends-without-any-new-activation`、`c12-the-tick-does-not-re-send-inside-the-cadence` 直接断言该行为。

### 12.3 B：先落地再确认
客户端把回执后置：pending 退休/迟到应答/共享消费者只置 `ackPending`，应用段各分支改为 `goto applied;`，方法末尾的 `applied:` 标签块才发回执（owner 用 kind=1，共享消费者用 kind=1 且 `packet[25]=ownerSlot`）。无法应用的应答（非有限点等）不确认；权威侧只接受枚举 kind（1=应用成功，2=终局未知），其它 kind `activeItemAckRejected++` 且不释放。检查：`c12-the-receipt-is-sent-only-after-the-world-half-ran`、`c12-an-answer-that-cannot-be-applied-is-not-confirmed`、`c12-an-undefined-receipt-kind-is-rejected`。

### 12.4 C：消费者绑身份/代次
`ActiveItemAnswer.consumerIncarnations` 记录每个消费者槽位被捕获时的连接 incarnation；`IsActiveItemAnswerSettled` 对已不在 peer 表里的消费者 `return false`（暂断不等于离会），只有 `peer.incarnationId != bound` 的可证实换主才退休。检查：`c12-a-missing-consumer-keeps-the-result-unconfirmed`、`c12-a-provably-rebound-consumer-retires-and-settles-the-result`、`c12-the-owners-receipt-alone-does-not-settle-the-result`、`c12-the-result-settles-only-when-its-consumer-confirms`。

### 12.5 D：Deferred 不再到期丢弃
`PendingActiveItemRequest.deferred` 一旦被权威以 Deferred 答复即置位；`TickActiveItemRequests` 的放弃判据改为 `!pending.deferred && (now >= deadline || attempts >= max)`，即被延后的激活只由真实结果（成功/拒绝/终局未知）或会话结束终结，容量忙超过 6 秒、多轮重试都不会让已被原生消耗的激活静默消失。容量只回收 `confirmed` 记录（按 ordinal 最老者），未确认与终局未知记录永不因腾位被丢弃。检查：`c12-a-full-record-defers-the-next-activation`、`c12-the-deferred-activation-is-still-retrying-after-six-seconds`、`c12-the-capacity-wait-is-recovered-not-dropped`，以及 r11/c11 既有的“满记录延后而非丢弃/只回收已确认”系列。变异体 `reverted-unconfirmed-reclaim`（把 `if (!pair.Value.confirmed) continue;` 改成 `if (false) continue;`）被杀于 28 条行为用例。

### 12.6 本轮实测（cleanup 前后）
- 绿：`local/issue6-active-authority-20261013/active-authority-c12-green8-20261013-084851-844-4a940632/result.json` 41,794 B `83C766C09E44A9FCE0C867A38BF4D373F969909EBCAADB0E68B4D56BEA90F11B`，`outcome=PASS`、145/0、5 个变异体被杀、`cleanup=CLEANED` 删 977,697 B、`inputs.fence.stable=true`、退出码 0。
- 安全：`active-authority-c12-safety-20261013-084920-903-69de9101/result.json` 24,776 B `E20E0D3C46AE72997167231292B863D7879FB0FF8FF0A1D87BB7117F3AC3D4F2`，`SAFETY_PATH_OK` 31 控、删 4,355 B、退出码 0。
- 诊断迭代（同轮中间态，保留为失败记录）：`c12-receipt*`、`c12-diag*`、`c12-green4/5/6/7` 等目录；每个 Temp 构建根均由 finally 按身份校验后删除，未删除任何既有 local/Temp/build 内容，全部旧检查点原样保留。

### 12.7 未覆盖边界（不宣称已完成）
- 真实网络丢包/乱序仍用内存投递与 `WouldBlock` 注入模拟；原生世界半场（`ApplyEscapeOnThisProcess`/heal）仍是夹具替身，profile 9/10 的 applied 点未逐档案实跑；共享消费者场景只覆盖 heal。
- 未做整插件真机验证、未部署、未启动游戏；Protocol132 由 G 独占，本轮未改 28B 布局与 Mod 路由。
- Deferred 激活在会话/楼层切换时随 `ClearActiveItemState` 一并清理的行为只由源码钉覆盖，未做跨会话实跑。

## 13. C13：共享展示消费者、真实身份绑定、真离会退休、未决重试与应用判据

主审 comment363 指出 C12 的 145/0 只算 worker 结果：①消费者筛选按档案漏掉玩家可见效果；②投递/回执不核连接身份；③peer 缺失一律当"未结算"，没有真实离会路径；④未收到 Deferred 的请求仍被 6 秒预算丢弃；⑤"调用 Apply 之后 ACK"不自动等于应用成功。本轮按真实入口先红后绿，全部落在 `src/EtgMultiplayerActiveEffects.cs`（独占）。

### 13.1 基线与本轮身份
- 基线 `eeb7292f131f347cdab773cde39c567a80b43726`（HEAD == origin/main，未 commit/push）。
- `src/EtgMultiplayerActiveEffects.cs` 212,627 B `FC95578E73839881CC6844466A7B2DDCAA5A6AD56DFDF8A173D96FCCC0390C9D`
- `tests/ActiveItemAuthorityTests.cs` 108,425 B `C47AA40AB49B0BED0D7A12EA727B4A0AAE5514F554639B97947A83617732F5BD`
- `tests/test_active_item_authority.ps1` 90,446 B `5039546F043C71305338BC6028090F7CB9C7B5FB2B032CAF2AE5976D6B8FEAA3`

### 13.2 A–E 的落地位置
- **A（共享展示消费者）**：新增 `private static bool ActiveProfileHasSharedHalf(byte profile)`（heal 与 strike 返回 true，注释说明 strike 的本地 `Instantiate` 展示就是它与 heal 并列的"共享半场"）；`RememberActiveItemAnswer` 的消费者捕获改为 `if (peer.assignedSlot != slot && !ActiveProfileHasSharedHalf(profile)) continue;`；客户端"共享半场也要确认"的分支同样由 `profile == ActiveProfileHeal` 放宽为 `ActiveProfileHasSharedHalf(profile)`。strike 的首投 WouldBlock、重发、丢回执后恰一次 VFX 由 `c13-*strike*` 六项断言覆盖。
- **B（投递与回执绑身份）**：`SendActiveItemAnswerToConsumers` 逐消费者核对 `consumerIncarnations`，不符则 `activeItemAnswerStaleIdentity++` 并跳过；`HandleActiveItemAnswerConfirmation` 在消费者校验之后同样核对 `connection.incarnationId != boundConsumer` → `activeItemAckRejected++`。旧身份拿不到旧结果，也确认不了旧结果。
- **C（真离会才退休）**：新增 `private bool ParticipantStillHoldsSlot(int slot)`，只读遍历 `participants`（`src/EtgMultiplayerIdentity.cs:28`）；`IsActiveItemAnswerSettled` 改为：peer 在且身份绑定一致→未结算；peer 在且身份可证实换主→退休；peer 不在但 roster 仍持座→未结算；只有 roster 证明离会才退休。socket 掉线与显式离会因此被分开，"暂断=离会"的假设被移除。
- **D（未决不丢）**：`TickActiveItemRequests` 的预算分支不再丢弃：置 `pending.deferred = true`、清零 attempts、把 `nextAttemptAt` 推到慢节奏（`ActiveItemAnswerResendInterval`）、刷新 deadline，并 `activeItemUseUnresolved++` 留痕后 `continue`；请求保持 pending 继续重试，直到真实结果、会话结束或世界代次替换。无 TTL、无假退款。
- **E（应用判据与终局）**：`ApplyHealOnThisProcess`/`ApplyEscapeOnThisProcess`/`ApplyEscapeRopeOnThisProcess` 改为返回 `bool`：已应用键→true；物品在本进程不可解析→false；数量为 0 或本进程无需动作→true；世界未就绪→false；目的地房间不在本 dungeon→按语义拒绝记 `activeItemUseInvalid++` 后 true。客户端先看返回值，为 false 时记 `activeItemPresentationFailed++` 并 **不确认**（等权威重发）；strike 展示资产缺失是语义终局（`activeItemStrikeSuppressed++` 后正常确认），`Instantiate` 抛错则不确认并等重发，且播放计数只在真正创建后自增，所以重试不会出现两个特效。
- 抽取器同步：成员清单新增 `ActiveProfileHasSharedHalf`、`ParticipantStillHoldsSlot`、`activeItemAnswerStaleIdentity`；runner 新增 6 条源码钉（共享半场含 strike、投递/回执绑身份、真离会退休、未决不丢、应用判据门控确认）。

### 13.3 本轮实测（真实退出码，`checks=174`）
- 绿+变异：`local/issue6-active-authority-20261013/active-authority-c13-green-20261013-092737-520-c5ff528e/result.json` 55,388 B `CCCD8A6C509838AB65C299B4C9D01A92E76D314076F166425235D792F648D8DE`：`outcome=PASS`、当前树 `SUMMARY checks=174 failures=0`、`inputs.fence.stable=true`、`cleanup=CLEANED`（`after=0`、删 1,796,426 B）、退出码 0。
- 9 个变异体全部被杀（编译通过、退出码非 0、目标用例确实失败）：`reverted-ownership-check` 22 例、`reverted-recorded-replay` 6 例、`reverted-unproven-silence` 2 例、`reverted-indeterminate-claim` 7 例、`reverted-unconfirmed-reclaim` 28 例、`reverted-shared-half-consumer` 4 例、`reverted-stale-identity-delivery` 1 例、`reverted-unresolved-drop` 3 例、`reverted-application-gate` 13 例。新增的 4 个 C13 变异体分别回退共享半场筛选、身份绑定投递、未决保留与应用判据。
- 安全路径：`active-authority-c13-safety2-20261013-092820-295-96b64f64/result.json`，`SAFETY_PATH_OK` 31 控、`cleanup=CLEANED` 删 4,355 B、退出码 0。
- 清理：每个构建根都是生成前打印、只创建一次的 `%TEMP%\etgm-issue6-active-authority-<32hex>` 直接子目录，finally 内按绝对路径/祖先与子树 reparse/身份化子进程/排他句柄核验后删除；`%TEMP%` 同前缀残留 0；**本轮未删除任何既有 local/Temp/build 内容**，旧检查点（含 C12 的失败与诊断轮）原样保留。`local/issue6-active-authority-20261013/` 现在 91 目录 / 578 文件 / 3,867,845 B。

### 13.4 记录纠正（按实际 records，不改失败为通过）
- 主审提到的"6 变体"与实际记录不符：`active-authority-c12-green8-…/result.json` 里 `mutation` 数组长度为 **5**（C12 实际是 5 个变异体）；C13 记录为 9 个。此处只按 records 更正计数，不改写 C12 的 145/0 结论。
- C12 的失败/诊断轮（`c12-receipt2`、`c12-diag1..9`、`c12-green*/receipt*` 中间态）全部保留，未删除、未改名。

### 13.5 未覆盖边界（不宣称已完成）
- profile 9（RoomObject）的真实执行分支需要 `FoldingTableItem`/`SpawnFoldingTableAuthoritative`/`TableId` 等原生面，本轮仍未建模；profile 7 与 profile 10 走的是夹具对权威分支的逐行镜像（`activeItemRopeAuthorityRoom` 语义与源码钉一致），原生传送/绳索世界半场仍是替身，未在 Unity/game 内执行。
- 投递仍是内存 seam 与 `WouldBlock` 注入，未注入真实网络丢包/乱序；共享消费者场景覆盖 heal 与 strike，未覆盖其它档案的组合。
- 未做整插件真机验证、未部署、未启动游戏；Protocol132 只读，未改 28B 布局、Mod 路由或 Session/World。
- 会话/楼层切换清理 Deferred 请求仍只有源码钉覆盖，未跨会话实跑。

### 13.6 复现命令
- 绿+变异：`& tests\test_active_item_authority.ps1 -Label <新名>`
- 安全路径：`& tests\test_active_item_authority.ps1 -SafetyPath -Label <新名>`
- 只跑当前树（不跑变异）：加 `-NoMutation`；结果目录在 `local/issue6-active-authority-20261013/<label>-<时间>-<hex>/`。

## 14. C14：本地应用 helper 的真实执行、应用证明与未应用即不宣告

### 14.1 基线与本轮身份
- 基线/HEAD：`c8ca976117db6826c5468088f832014848a57fdb`（#19 已同步该基线，本轮不动 #19 任何文件）。
- 派单：task `task_79d3c7b3fab8` / dispatch `ctx_0ffd20ab0f82`；写权仍为本文件加 `src/EtgMultiplayerActiveEffects.cs`、`tests/ActiveItemAuthorityTests.cs`、`tests/test_active_item_authority.ps1`。
- 本轮四路径身份（改后）：

| 路径 | 字节 | SHA256 |
| --- | --- | --- |
| `src/EtgMultiplayerActiveEffects.cs` | 216,673 | `FFD5766270249928585D71572DF5CF727FF84A6D81FA366920A71716D868C3B5` |
| `tests/ActiveItemAuthorityTests.cs` | 117,653 | `6A8505C7D282AB88B7611DCD397472933F7F12DF93645934CC02E6156461FC9E` |
| `tests/test_active_item_authority.ps1` | 94,129 | `8D3F18334E126DAE5C6A056C29B2004EFF851DA5A198C435B5E5F550B6350621` |
| 本文件 | 38,020 | `AD2D5E641874C39E65DA3AE158455B1D77ED9DE6E9A23E5B92EF78C423E0A694` |

### 14.2 主审源码发现的修复（全部在 `src/EtgMultiplayerActiveEffects.cs`）
1. `ApplyEscapeOnThisProcess`（旧 :2581 一带）与 `ApplyEscapeRopeOnThisProcess`（旧 :2736 一带）原来是 **先 `Add` applied key，再检查 world/玩家**：第一次 world 未就绪 `return false`，第二次同一个 key 被 `Contains` 短路成"已应用"→ `true`，于是**没有传送也被确认**。现在：`Contains` 命中仍是幂等 `true`；world 未就绪、目的地房间在本 dungeon 找不到、`local`/`healthHaver` 缺失或已死一律 `false`；只有 `TeleportToPoint(target, true)` 真正执行之后才 `activeItemEscapeAppliedKeys.Add(key)` + 容量裁剪 + `activeItemEscapeAppliedRoom` + `activeItemEscapeApplied++` + 日志（rope 同形，用 `activeItemRopeAppliedKeys`/`activeItemRopeAppliedRoom`/`activeItemRopeApplied`）。
2. `ApplyHealOnThisProcess`：删掉原来的提前 `MarkActiveItemHealApplied`；`Contains` 幂等、物品不可解析/world 未就绪 `false`、`amount <= 0` 视为无事可做、真正 `ApplyHealing(amount)` 之后才标记键并计数。
3. `ExecuteAuthoritativeActiveProfile(..., out bool applied)`：所有 preflight 内部拒绝（goop line 无方向、7/10 无目的地房间、8 无 prefab/房间、9 无 cell/prefab 或 cover 创建失败、"无实现"档案、以及内部 catch）都置 `applied = false`；调用方 `HandleActiveItemUse` 新增 `if (!appliedOk)` 分支，把"一点效果都没跑"的激活交给新的私有 `ReportActiveItemUnknown(...)`（把原 catch 内联体收敛成一处：计数、记录 unknown、日志、按 tracked delivery 发送/重发终局 Indeterminate），**不再把请求点当作已执行点广播**。原内层 catch 吞掉异常导致外层 unknown 分支实际不可达，这一并修掉。

### 14.3 真实调用链（不再有手写镜像）
- 夹具删除了自写的 `ExecuteAuthoritativeActiveProfile` 镜像与 `ApplyEscape*`/`ApplyEscapeRope*` 桩；现在由 `tools/extract_product_members.ps1`（只读 Roslyn）把**真实的** `ExecuteAuthoritativeActiveProfile`、`ApplyEscapeOnThisProcess`、`ApplyEscapeRopeOnThisProcess`、`ReportActiveItemUnknown` 与 `PickEscapeDestination` 抽取进夹具编译单元，测试直接调用真实代码。
- 仅原生动作边界是替身：`PlayerController.TeleportToPoint`、`Exploder.Explode`、`DeadlyDeadlyGoopManager`、`SpawnFoldingTableAuthoritative`/`TableId`/`EnvironmentTableSpawn`、`ExplodeCorpsesInRoom`/`SendCorpseBlastFx`、`HostEscapeWorldHalf`/`HostRopeWorldHalf`/`HostRadialControl` 协程，以及 `GameManager.worldNotReadyOnce`（"世界还没就绪一次"的确定性注入）。新增 runner pin `refusalIsNotAnExecutedAnswer`（`out bool applied` + `applied = false;` + `if (!appliedOk)`）与第 10 个变异体 `reverted-refusal-is-announced`（把 9 的拒绝分支还原成宣告请求点），实测杀死 3 条用例。

### 14.4 本轮实测（真实退出码）
- 绿+10 变异：`local/issue6-active-authority-20261013/active-authority-c14-green2-20261013-101710-152-ef986273/result.json`（61,146 B `C659AAC9F8C45D89341E89A096E4DC93310F47660C4FE3A0B02A0609C6A571B6`）：`outcome=PASS`、当前树 `checks=186 failures=0`、`inputs.fence.stable=true`、`cleanup=CLEANED`（after=0、删 2,455,230 B）、exit 0。
- 10 个变异体全部被杀死（失败例数）：`reverted-ownership-check` 22、`reverted-recorded-replay` 10、`reverted-unproven-silence` 2、`reverted-indeterminate-claim` 9、`reverted-unconfirmed-reclaim` 28、`reverted-shared-half-consumer` 4、`reverted-stale-identity-delivery` 1、`reverted-unresolved-drop` 3、`reverted-application-gate` 18、`reverted-refusal-is-announced` 3。
- 安全路径：`active-authority-c14-safety2-20261013-101757-010-fcb337f3/result.json`（24,778 B `4749CDD773945A521FBA3281BC9A9B5292208F1BEDBEB21D72BC88F31BB82AD5`）：`SAFETY_PATH_OK` 31 控、删 4,844 B、exit 0。
- 清理：每轮构建树都在同一次 pwsh 的 finally 内按精确 GUID Temp 根核验后删除；`%TEMP%\etgm-issue6-active-authority-*` 残留 0；旧 local/Temp/build 零删除、零搬移、零补录。
- 新增/更新的具名用例（节选）：`c14-the-room-object-answer-carries-the-placed-cells-position`、`c14-the-room-object-answer-is-not-the-request-point`、`c14-the-repeated-room-object-request-replays-the-recorded-bytes`、`c14-the-repeated-room-object-request-creates-no-second-object`、`c14-a-completed-outcome-is-never-applied-twice`、`c14-the-escape-outcome-teleports-the-initiator-once`、`c14-a-completed-escape-is-not-teleported-twice`、`c14-a-refused-room-object-is-not-announced-as-executed`、`c14-the-refusal-is-recorded-as-unknown-and-never-executed`、`c14-the-refused-ordinal-replays-its-terminal-unknown`。

### 14.5 历史保留
- C13 的 `checks=174 failures=0` 与 9 变异体记录（`active-authority-c13-green-…`）原样保留，不改写、不重跑覆盖；本轮新增结果另起目录。C10–C13 的失败/诊断轮全部保留。

### 14.6 边界（本轮未证明的部分，不宣称已完成）
- 原生 body 仍未执行：没有启动 Unity/游戏、没有部署；`TeleportToPoint`、爆炸、goop、绳索/逃生世界半场、尸体爆炸都是受控替身，因此"原生动作本身"的验收不成立，只证明**产品在这些边界前的判定与上报**。
- profile 10 与 1–6/8/11 未逐档案实跑（分支在抽取树里编译通过）；profile 7 与 9 是本轮真实分支实跑对象。
- 未注入真实 UDP 丢包/乱序；投递仍是内存 seam 与 `WouldBlock` 注入。
- `SubmitActiveProfile` 三重重载仍未被抽取（共享抽取器按名字提取会拒绝 found 3），提交前校验与 ordinal 分配由 `TestQueuePendingViaRealSend` 旁路。
- 会话/楼层切换清理 Deferred 请求仍只有源码钉覆盖，未跨会话实跑。

### 14.7 复现命令
- 绿+变异：`& tests\test_active_item_authority.ps1 -Label c14-<新名>`
- 安全路径：`& tests\test_active_item_authority.ps1 -SafetyPath -Label c14-safety`
- 只跑当前树：`-NoMutation`；结果目录同上。
