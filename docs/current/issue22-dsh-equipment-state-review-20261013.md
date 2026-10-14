# Issue #22 装备共享 unsupported primitive：真实生产者合同与最小修复（DSH 离线）

## 1. 范围与基线

- 基线 `HEAD=c8ca976117db6826c5468088f832014848a57fdb`。
- 只读元数据（Mono.Cecil 读游戏程序集）+ 普通 CLR 离线夹具；**未**执行 Unity 原生方法体、未启游戏、未部署。
- 游戏程序集身份：`EtG_Data\Managed\Assembly-CSharp.dll` 7,888,896B `C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3`（只读，未改动、未入 Git）。
- 写权仅：`src/EtgMultiplayerPickupState.cs`、`tests/EquipmentStatePrimitiveTests.cs`（新）、`tests/test_equipment_state_primitives.ps1`（新）、本文档。协议、Mod/World/Session/RecoveryState/公共摘要台账均未触碰。

## 2. 真实生产者合同（IL 实测）

对 `Assembly-CSharp` 全库扫描 `MidGameSerialize` / `MidGameDeserialize` 的**全部重写**：18 个序列化体、26 处 `List<object>.Add`。按推入值的实际类型分类：

| 推入值来源 | 类型 | 出现的生产者 |
|---|---|---|
| `box int` | int | TalkingGunModifier ×4、ChestTeleporterItem、GungeonEggItem、EmptyBottleItem、EvolverGunController、GunTierController、MetronomeItem ×2、PuzzleBoxItem、ShovelGunModifier |
| `box float` | float | **Gun**、NanomachinesItem |
| `box bool` | bool | BriefcaseFullOfCashItem、**BankBagItem**、**BankMaskItem**、**PaydayDrillItem**、OnGunDamagedModifier |
| `ldfld string` 直推（**无 null 守卫**） | string **或 null** | **BankBagItem.ID01/ID02/ID03**、**BankMaskItem**（同形三字段）、**PaydayDrillItem**（同形三字段）、**ChestTeleporterItem**（`CachedChestData::Serialize()` 结果） |

关键事实（逐条来自 IL，不是按异常文字猜测）：

1. `PickupObject::MidGameSerialize(List<object>)` 本体**不 push 任何值**（基础类型不贡献 extra 项）。
2. `BankBagItem::MidGameSerialize` 的形态是 `ldarg.1; ldarg.0; ldfld string BankBagItem::ID01; callvirt List<object>::Add`——**字段直推，没有 `brtrue`/空串替换**；ID02、ID03 相同。
3. 对应的 `BankBagItem::MidGameDeserialize` 用 `unbox.any bool` + `castclass string` ×3 消费——**`castclass` 接受 null**，即原生消费合同本身允许 null 回来。
4. `EmptyBottleItem` 推 `box int`，但反序列化是 `unbox.any EmptyBottleItem/EmptyBottleContents`——枚举与底层 int 布局相同，**合法，不是缺口**（未做任何"猜枚举"的放宽）。
5. `Gun`/`NanomachinesItem` 推 `box float`：**非有限 float 会命中同一条错误消息**（`value is float && IsFinite` 为假后落到 else），这是与 null **并列的第二类真实生产者**，本次按边界要求**继续拒绝**，见 §8。

## 3. 可达性证明（为什么真实对局会走到）

- `BankBagItem` 的 `ID01/ID02/ID03` 只在两处被赋值：`StoreData(3p)` 与 `MidGameDeserialize`；`.ctor` 只初始化 `CoinLifespan/MinPercentToDrop/MaxPercentToDrop/MaxCoinsToDrop`，`Awake` 不碰字符串 → **从未 `StoreData` 的袋子三字段为 null**。
- 掉落/地面装备捕获链：`EtgMultiplayerPickups.cs:356`（`CapturePickupState(drop.pickup)`）、`:409`、`EtgMultiplayerWorldLoot.cs:77/811`、`EtgMultiplayerRecoveryState.cs:71` 都走 `CapturePickupStateCore` → `pickup.MidGameSerialize(state.extra)`（`EtgMultiplayerPickupState.cs:98`）→ 立刻 `EncodePickupState(state)`（`:99`）。
- 现有编码器只接受 `int`/有限 `float`/`bool`/`string`；**`null` 不满足任何一个 `is` 判定**，于是落到 `:139` 抛 `Equipment state contains an unsupported primitive.`——与 #22 记录的联机日志错误逐字一致。
- 结论：这是**真实可达的产品缺口**（不是黑屏根因的证明，仅解释该条日志）。

## 4. 消费侧合同

`ApplyPickupState`（`src/EtgMultiplayerPickupState.cs:280`）在设置 `applyingPickupState` 后调用 `pickup.MidGameDeserialize(new List<object>(state.extra))`。因此 null 必须在**解码后仍是 null**（不能被折成空串或占位类型），否则原生消费者拿到的字段值会与发送方不同。`BankBagItem` 的 `castclass string` 对 null 与空串的处理一致，但语义上两者不同（`GetID`/`HasSetOrder` 的判定依赖真实字段），所以本次保留区分。

## 5. 红 → 绿（先红后修，实测）

**红（修复前，源绑定）**：夹具以真实生产者形状（bool + 三个 null 字符串，字段直推）驱动 `CapturePickupState`，进程以未捕获异常退出：

```
ROUND_NOT_GREEN CASE_FAILED positive exit=-532462766
log = ok   a fresh bank bag carries three null id strings
      EtgMultiplayer.EtgMultiplayerPlugin.CapturePickupStateCore(PickupObject pickup, Boolean preserveMergedGun)
      EtgMultiplayer.EtgMultiplayerPlugin.LegRealProducerNullStrings()
      EtgMultiplayer.EtgMultiplayerPlugin.Main()
```

**绿（修复后）**：`PASS checks=72 cases=4 mutants=3 fixture=DELETED bytes=204253->0 fence=STABLE`（exit 0）

| case | 内容 | 结果 |
|---|---|---|
| `positive` | 4 段 setup：真实 null 形状、全设/混合/空串区分、拒绝边界、线路兼容 | 24 检查 0 失败 |
| `mutant-null-folded-to-empty-string` | 把 null 折成空串 | 被杀（1 失败） |
| `mutant-null-tag-dropped` | 去掉编码侧 null 分支 | 被杀（复现红：未捕获异常） |
| `mutant-decoder-accepts-any-tag` | 解码侧接受任意 tag | 被杀（1 失败） |

拒绝边界在修复后逐条复测仍拒：NaN float、+Infinity、未知对象（`List<int>`）、字符串 >512B、extra >64 项、payload 超 900B 预算、pickupId 越界、未知 wire tag、截断记录。

## 6. 最小修复（精确 diff，+7 / -0）

`src/EtgMultiplayerPickupState.cs`：

```csharp
// EncodePickupState（string 分支之后）
else if (value == null) { writer.Write((byte)5); }
else throw new InvalidDataException("Equipment state contains an unsupported primitive.");

// DecodePickupState（tag==4 分支之后）
else if (tag == 5) state.extra.Add(null);
else return null;
```

只新增一个 tag，其余编码/解码、拒绝规则、字段顺序、预算判定一律未改；无删除行。

## 7. 格式与协议兼容（F18 更正：**不能**以「旧端丢弃记录」当兼容成功）

- **外层 framing 不变**：记录头（pickupId/kind/flags/…/mergedGunIds/extraCount）与既有 tag 1..4 完全不变，只增加 extra 项内的 tag 5。
- **旧读者**：遇到 tag 5 走 `else return null` → **丢弃该条装备状态记录**，不崩溃、不误用；发送方（新）仍能正常共享。这严格优于现状（现状是发送侧直接抛异常、整条共享失败）。
- **新读者**：正确处理 null。
- 因此**不需要提升协议版本**；`WireProtocol.Revision`（现 132）写权在 G，本次未改、也未提出改版请求；如需主审/G 决定版本策略，本条即为方案。

## 8. 未覆盖边界（不得外推）

- 未执行任何 Unity 原生方法体：`MidGameSerialize`/`MidGameDeserialize` 的**真实**实现只在离线夹具中以同形替身出现，原生字段类型与推入形态来自只读 IL。
- 未做真实联机复现：本机没有 #22 所述日志的原始输入，红例是**源绑定离线复现**，不是"已在真实对局中修好"。
- **NaN/Infinity 仍被拒绝**（`Gun`/`NanomachinesItem` 是这类值的真实生产者）。这是与 null 并列的另一条真实路径，本次按边界要求保持拒绝，未修、未放宽；如需处理应单独立项决策。
- 未验证每个原生消费者对 null 的容忍度：已知 `BankBagItem` 的 `castclass string` 容忍；`ChestTeleporterItem` 走 `new CachedChestData(string)`，其入参在原生路径来自 `CachedChestData::Serialize()`（非 null 格式化结果），夹具未覆盖该构造。
- 未部署、未改正式插件/共享 build DLL/存档/配置；未 commit/push。

## 9. 身份、容量与清理

| 文件 | 字节 | SHA256 |
|---|---|---|
| `src/EtgMultiplayerPickupState.cs` | 14,956 | `9C4A8BC84BA73AAFD22A0AC2FA93D1E6263F73866F3603C11D396A68F932711A` |
| `tests/EquipmentStatePrimitiveTests.cs` | 12,464 | `EDDA7AFB3E058422603FDE5226C1FC5D7DF0E27DC82742439453587026EC7966` |
| `tests/test_equipment_state_primitives.ps1` | 13,232 | `C759726F7CB04EEAD6BC4A8911A918EA08B604F2E971B9C052516202B7136087` |

- 每轮夹具：全新 GUID `%TEMP%\equip-state-issue22-<guid>`，**全部阶段在 try 内**，finally 做祖先/子树 reparse 与子进程终态核对后删除；本轮 `204,253 → 0` 字节，Temp 残留 0。
- `local\issue22-*` 7 个目录共 13,032B（历次迭代的 `result.json` 结果类，按 #20 现场不删不搬）。
- 只读 IL 探针夹具（`%TEMP%\f17probe-*`）在本轮结束时按同一核对流程清理，未保留二进制或程序集副本。
- 未扫旧 `local`/`Temp`/`build`，未补录、未搬移任何拒绝目标。

### 7.1 F18 只读证据（推翻 F17 的「不需版本变化」结论）

| 位置 | 事实 | 含义 |
|---|---|---|
| `src/EtgMultiplayerPickups.cs:450` | 发送端写 `packet[7] = ProtocolRevision;` | 装备状态报文带版本字节 |
| `src/EtgMultiplayerPickups.cs:463` | 接收端 `packet[7] == ProtocolRevision` 才继续解析 | 跨版本报文**整体拒绝**，不会半解析 |
| `src/EtgMultiplayerRecoveryState.cs:169-174` | `DecodePickupState` 返回 null → `RequireRecovery(item.state != null …, "Malformed recovery item.")` | **恢复日志里遇到未知 tag 是硬失败**，不是优雅丢弃 |
| `src/EtgMultiplayerProtocol.cs:35` | 「datagrams are rejected by revision, never half-decoded」 | 仓库既有策略 |
| `src/EtgMultiplayerProtocol.cs:106` | 「A wire-layout change advances the revision instead of letting two incompatible builds…」 | 布局变更应递增版本 |

**结论**：F17 写的「旧读者丢弃该条记录即可，不需提升协议版本」**不成立**——网络路径确实会在 `packet[7]` 处整体拒绝，但**持久恢复路径**（`RecoveryState` 编解码、`RecoveryCommit` 的 `stateBytes` 比对）会把同一个记录判为 `Malformed recovery item` 并硬失败；且按仓库自身策略，布局变化应递增版本。

### 7.2 建议（供主审与 G 协调；本次未改任何版本常量）

1. **tag 5 随协议版本递增发布**，版本号由 G 决定（`WireProtocol.Revision` 现为 132 候选，写权在 G；本任务不改、不代填）。
2. 在版本递增前，**不得**把 tag 5 写入任何会被旧端读取的持久恢复日志。
3. 若主审/G 选择不递增版本，替代方案是：把 null 编码放进**已有** tag 的可表达域（例如以既有 string tag 承载长度 0 并另设标志位），或在会话握手阶段交换能力位；两者都比「让旧端硬失败」更重，需 G 决策。
4. 上述三条都**不**依赖真实对局：它们是源绑定 + 只读代码路径证据，混版拒绝/接受的实际结论仍需主审与 G 确认。

## 8. 红绿合同（F18 重写：产品红与 infra 失败必须分开）

F17 的 runner 把「任意非零退出」当 killed，并把未捕获异常 `-532462766` 当成产品缺陷证据——**这个推断方式不成立**，已被主审否决。旧回执原样保留在 §5（历史），但**不再作为可复跑证据**。

新合同（机器可读，正控与变异分列）：

- 夹具每个断言输出一行 `ASSERT <稳定id> PASS|FAIL`；结尾输出 `PRODUCT-FAIL <n>`、`CHECKS <n>`、`PRODUCT PASS|RED`。
- **未预期异常**单独输出 `PRODUCT-ERROR <异常全名>: <消息>` 并 exit 3——runner 见到它一律判 **infra/unexpected（exit 7）**，绝不据此宣称产品缺陷。
- 只有 `PRODUCT-FAIL > 0` 且 exit 2 才算**产品红**（exit 1）。
- 变异体必须命中**指定产品信号**才算 killed：`assert:<稳定id>`（断言级）或 `error:<异常类型>: <消息>`（机制级）；编译失败、超时、管道未排空、终态未确认一律 **infra（exit 7）**，不算杀死。
- 结果中 `positiveChecks` 与 `mutantChecks`/`mutants` 分列，不再出现「72 是含变异的累计数」这种口径。

## 9. F18 状态（截至本文档更新）

- 新 runner 已落盘但**尚未运行**（主审要求先静态审后运行）：`tests/test_equipment_state_primitives.ps1` 32,899B `77DF310EFBCEBD86A7B078F31DC56244B7D86934C2C9C44E30BED0ED2795607B`（复用已审 `tests/test_first_floor_seat_lifecycle.ps1` 骨架）。首版 30,195B `6ED8AED0…` 被主审静态否决（#12 模板残留、副本未逐份比对、child 身份/扫描吞错、ReceiptDir 无边界预检、fence 失败仍标 ok、mutant.killed 只看 stdout 前缀），本轮已按 6 项全部返工：去残留并改 #22 边界；每份快照副本与 before 逐字节比对且 payload 保留 path/sha256/bytes 身份行与 copiesVerified；child 记录真实 `Process.StartTime` 与身份、children 门不再吞扫描错误、移除 `IgnoreChildrenGate`；ReceiptDir 写入前 reparse 预检、cleanup 未确认即 `RECEIPT-REFUSED`；新增 `fenceOk`/`fenceError`（重算抛错不得标 ok）与 `runError`；`mutant.killed` = 编译成功 + 无 infra + 产品出口（断言变异 exit2 / 机制变异 exit3）+ `ASSERT`/`CHECKS`/`PRODUCT-FAIL` 一致 + 目标信号。
- 夹具：`tests/EquipmentStatePrimitiveTests.cs` 13,797B `AEE83EB8B29A7FFF…`（机器可读断言合同）。
- 已通过主审协调通道提交静态可审身份与协议建议，**等待批准后再运行测试**；未运行当前不安全版之外的任何新测试。
## 10. F19 返工（主审三项确证缺陷 + 纯内存静态验证；未运行任何测试）

主审以 PowerShell AST 提取 runner 原文给出的三项确证缺陷，逐项修复，并按要求只做纯内存负控（不写文件、不编译、不运行产品/安全自测）。

### 10.1 子进程门禁：未知扫描错误不得当作「已消失」
- 原 `catch { $live = $null }` 把所有错误（含合成 UnauthorizedAccessException）都当作进程已退出，与旧的 -ErrorAction SilentlyContinue 本质相同。
- 现只把真正的「无此进程」（System.Management.Automation.ItemNotFoundException、Microsoft.PowerShell.Commands.ProcessCommandException）当作已消失；其它任何扫描失败一律 `return $false`（UNKNOWN，拒绝删除）。
- 同时：startedAt 为空或 unknown 视为身份不完整 → 拒绝；finally 内另一处 -ErrorAction SilentlyContinue 一并改为显式分类。

### 10.2 回执拒绝路径不得继续写文件
- 原 RECEIPT-REFUSED 分支只置 `resultWriteFail = $true` 后继续执行 [IO.File]::Open，仍会写入已拒绝路径。
- 现写入被 `if (-not $resultWriteFail) { ... }` 包裹（含 Open/Write/Flush/ReadBack），拒绝时输出 RECEIPT-SKIPPED no write attempted。
- ReceiptDir 规范化为必须位于 local\issue22 之下，越界即 RECEIPT-REFUSED outside local/issue22；-Out 的任意 caller-owned 形态已移除（只使用自有 Temp）。

### 10.3 Windows CRLF 输出解析
- 实测 ASSERT case-one PASS\r\nPRODUCT-FAIL 0\r\nCHECKS 24\r\n 下 `(?m)^ASSERT (.+) (PASS|FAIL)$` 匹配 0 条。
- 现按行结构化解析（-split "\r?\n"），并新增合同门：无 ASSERT 且无 PRODUCT-ERROR → 视为格式合同破裂（非静默通过）；ASSERT 条数 != CHECKS → 拒绝；exit 3 允许 CHECKS == 0（错误可发生在首条断言之前）。

### 10.4 其余上一轮未真正完成项
- 失败证据先于 Fail 登记：每例在 Invoke-Case 内即写入 caseRecords/mutantRecords/positiveChecks/mutantChecks 与日志，spanProof 在编译前登记 → 早期 Fail 不再丢证据。
- copyRows 保留每份输入副本的实际行（path/sha256/bytes），不只计数。
- mutant 一致性验证 ASSERT 条数 == CHECKS；不再用 checks > 0 掩盖定义的 null 红。

### 10.5 静态验证（纯内存，20/20 PASS；无文件、无编译、无产品运行）
CONTROL gate-denied-scan-refuses PASS（主审反例）、gate-unknown-starttime-refuses、gate-nostarttime-refuses、gate-genuine-notfound-confirms（正控）、gate-live-process-refuses、gate-undrained-refuses、old-regex-missed-crlf、crlf-assert-parsed、crlf-productfail-parsed、crlf-checks-parsed、assert-count-mismatch-refused、zero-assert-refused、receipt-guard-wraps-open、receipt-refusal-markers、receipt-root-restricted、no-caller-owned-out、cleanup-no-silentlycontinue、evidence-registered-in-case、copy-rows-kept、mutant-checks-per-case。

### 10.6 身份与待批
- runner tests/test_equipment_state_primitives.ps1：35,803 字节，SHA256 F6425C40770FBA1D9DF0558F9E7097C5674345B99DA2D0B342B1F4F56F8B9ED2（F18 的 32,899B 77DF310E… 为历史）。
- 夹具 tests/EquipmentStatePrimitiveTests.cs：13,797B AEE83EB8B29A7FFF1EAD9572263DFDFD00129E926D059F9799FD5ED8B43C719F（未变）。
- 产品 src/EtgMultiplayerPickupState.cs：14,956B 9C4A8BC84BA73AAFD22A0AC2FA93D1E6263F73866F3603C11D396A68F932711A（未变，仍冻结只读）。
- 仍未运行任何安全自测或产品测试；等主审批准后再跑新 GUID Temp 全量与变异。
## 11. F20 二次静态返工（主审 6 项缺口；仍未运行任何测试）

主审复核 F6425C40 版后指出 6 项确定缺口，逐项修复并只做只读/零文件 AST 反例（不写文件、不编译、不运行产品/安全自测）。

### 11.1 进程消失判别必须用 FullyQualifiedErrorId（行 141-148、429）
- 仅「异常类型属于 ItemNotFoundException 或 ProcessCommandException」不足：类型不等于 NoProcessFoundForGivenId。现同时要求 `$_.FullyQualifiedErrorId -like 'NoProcessFoundForGivenId*'`，否则一律 `return $false`（UNKNOWN，拒绝删除）。finally 内另一处扫描（行 429）同规则，未知记为 UNKNOWN。

### 11.2 清理只能删本轮独占 GUID 根（行 154-162、175）
- `Invoke-OwnedRootCleanup` 入口先 `$resolvedRoot = [IO.Path]::GetFullPath($Root)` 并要求 `$resolvedRoot -eq $Out`（本轮 GUID 预定根），否则 BLOCKED + exit 3，不做任何删除；删除改 `Directory.Delete($resolvedRoot, $true)`。祖先/reparse/子项/进程门全部保留。

### 11.3 回执目录边界、零触盘与写前复验（行 504-505、507、512、518）
- 边界改为「等于 local\issue22 或以 `local\issue22 + 目录分隔符` 开头」，`issue22-evil` 不再通过。
- 拒绝后**零触盘**：目录创建加 `-not $resultWriteFail` 前置条件，写入仍在 `if (-not $resultWriteFail)` 内。
- 清理阻塞/残留时不复验不写回执：写前要求 `Test-Path $Out` 为假，否则 RECEIPT-REFUSED root still present after cleanup。

### 11.4 每个失败出口都带已取得证据（行 294、310-311、313、327-329、474）
- 新增 `Register-Attempt`，在 compile-infra / compile-failed / run-infra / format-contract / assert-count / no-product-fail 每个 `Fail` 之前登记：stdout、stderr、exit、exeSha256、note。
- payload 增 `cases`（全部登记行，含失败出口）与 `spanProofRows`；`exeSha` 在编译后立即计算，不再只在成功尾部。

### 11.5 payload 内子进程门独立 fail-closed（行 454-456、532）
- 汇总行与 payload 都不再直接调用可能抛异常的门：改为先 try/catch 得 `childrenConfirmedFinal`，异常即 $false 并记入 failures，回执照常落盘。

### 11.6 移除不安全自测路径
- `-SafetySelfTest` 开关、`Invoke-SafetySelfTest` 函数（原 172-196）与调用点全部删除：该路径在总 finally 之外启动 cmd、无 startedAt、扫描吞错。阶段内禁止创建进程。

### 11.7 静态验证（23/23 PASS，纯内存零文件）
- 门禁：`gate-denied-scan-refuses`（主审反例）、`gate-wrong-fqid-refuses`（类型对但 FQID 错）、`gate-documented-notfound-confirms`（FQID 正确正控）、`gate-unknown-starttime-refuses`、`gate-nostarttime-refuses`、`gate-undrained-refuses`、`gate-live-process-refuses`。
- 解析：`parse-block-located`、`crlf-assert-parsed`、`crlf-productfail-parsed`、`crlf-checks-parsed`、`assert-count-mismatch-refused`、`zero-assert-refused`、`missing-product-fail-refused`。
- 结构：`no-safety-selftest-path`、`cleanup-root-bound-to-out`、`receipt-boundary-has-separator`、`receipt-newitem-guarded`、`receipt-root-reverified`、`cases-and-spanproof-in-payload`、`failure-exits-registered`、`payload-gate-fail-closed`、`summary-uses-fail-closed-value`。

### 11.8 身份与待批
- runner tests/test_equipment_state_primitives.ps1：**36,159 字节**，SHA256 `6557060EDB94BF8243958068C72CADF95674DD91A61ABA957608A9B695621FAA`（F19 的 35,803B F6425C40… 为历史）。
- 关键行号：FQID 146/429、清理根绑定 156/175、回执边界 504-505、目录创建前置 507、写前复验 512、证据登记 294/310/311/313/327/328/329、payload cases 474、fail-closed 454-456/532。
- 夹具与产品源码未变（13,797B AEE83EB8… / 14,956B 9C4A8BC8…，仍冻结只读）。**仍未运行任何编译、全量、变异或落盘安全测试**，不自批开测。