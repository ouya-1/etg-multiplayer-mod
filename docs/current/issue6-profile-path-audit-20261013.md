# #6 主动道具提交入口（SubmitActiveProfile / 11 个 profile 前缀）源码绑定审计（C15）

- 派单：task `task_da1c098f2925` / dispatch `ctx_1962abd80300`，接续已 settled 的 C14；主审尚未接受 C14。
- 基线：`c8ca976117db6826c5468088f832014848a57fdb`（C14 冻结的四路径本轮**只读**，未改一字节）。
- 本轮产物：`tests/ActiveItemSubmitProfileTests.cs`（夹具）、`tests/test_active_item_submit_profiles.ps1`（runner）、本文件。
- **状态：静态候选。按派单要求，在得到主审许可前未编译、未运行任何测试、未启动 Unity/游戏、未部署。** 因此下文所有"检查"均为待执行候选，不冒充已通过。

## §0 源码身份与 AST 跨度

`src/EtgMultiplayerActiveEffects.cs`：216,673 B / `FFD5766270249928585D71572DF5CF727FF84A6D81FA366920A71716D868C3B5` / 3,493 行。
度量方式：与共享抽取器同源的只读 Roslyn 解析（`CSharpSyntaxTree.ParseText` + `DescendantNodes`，成员必须直属 `EtgMultiplayerPlugin`），只读、零落盘（本轮临时产物 0 B）。

| 成员 | 元数 | 行 | FullSpan.Start | FullSpan.Length |
| --- | --- | --- | --- | --- |
| `ActiveItemStrikePrefix` | 2 | 864–872 | 57673 | 1009 |
| `ActiveItemGoopCirclePrefix` | 2 | 876–884 | 58682 | 710 |
| `ActiveItemGoopLinePrefix` | 2 | 889–897 | 59392 | 836 |
| `ActiveItemRadialControlPrefix` | 2 | 901–910 | 60228 | 787 |
| `ActiveItemShieldPrefix` | 2 | 915–922 | 61015 | 816 |
| `ActiveItemHealPrefix` | 2 | 927–941 | 61831 | 1229 |
| `ActiveItemEscapePrefix` | 2 | 949–957 | 63060 | 1128 |
| `ActiveItemSummonPrefix` | 2 | 968–976 | 64188 | 1450 |
| `ActiveItemCorpseBlastPrefix` | 2 | 985–1011 | 65638 | 2286 |
| `ActiveItemRoomObjectPrefix` | 2 | 1017–1026 | 67924 | 1017 |
| `RoomObjectPlacementPoint` | 1 | 1033–1039 | 68941 | 809 |
| `ActiveItemEscapeRopePrefix` | 2 | 1047–1075 | 69750 | 2492 |
| `LocalOwnerForActiveItem` | 1 | 1080–1089 | 72242 | 764 |
| `IsManagedActiveProfile` | 2 | 1092–1180 | 73006 | 5816 |
| `SummonEntityPrefab` | 1 | 1186–1202 | 78822 | 1087 |
| `SubmitActiveProfile` | **3** | 1207–1210 | 80043 | 179 |
| `SubmitActiveProfile` | **4** | 1212–1215 | 80222 | 220 |
| `AnyCorpseInUserRoom` | 1 | 1219–1236 | 80442 | 872 |
| `SubmitActiveProfile` | **5** | 1238–1266 | 81314 | 1446 |
| `ActiveItemHealKey` | 2 | 1268–1271 | 82760 | 148 |
| `MarkActiveItemHealApplied` | 2 | 1273–1280 | 82908 | 395 |
| `SendActiveItemRequest` | 1 | 1332–1349 | 86232 | 1197 |
| `BuildActiveItemRequest` | 1 | 1377–1395 | 88754 | 1059 |

抽不到的成员（**诚实标注**）：共享抽取器 `tools/extract_product_members.ps1` 按名字取节点、同名 >1 即抛 `found N`，因此三个 `SubmitActiveProfile` 重载无法用它取；本 runner 用同一套 Roslyn 解析、以 **名字+元数** 选中恰好一个（0 或 >1 直接抛 `ARITY:`），把它们作为**第二个 partial class 块**追加到抽取产物末尾，跨度与 SHA 一并写进 `result.json.aritySpans`。其余成员仍走共享抽取器（`result.json.extraction`）。

## §1 提交入口条件 / 副作用矩阵

图例：**R**=前缀返回值（`true`=放行原生体，`false`=抑制原生体）；存在性判据列的是 `IsManagedActiveProfile` 的真实表达式；副作用列的是提交路径上的真实写入。

| profile | 前缀 | 额外前置判据 | R | 提交后的副作用 |
| --- | --- | --- | --- | --- |
| 1 Strike | `ActiveItemStrikePrefix(TargetedAttackPlayerItem, Vector2)` | `strikeExplosionData != null && damage > 0` | false | `activeItemStrikeSuppressed++`、`activeItemUseOrdinal++`、pending 入队、`SendActiveItemRequest` |
| 2 GoopCircle | `ActiveItemGoopCirclePrefix` | `doesGoop && goopDefinition != null && goopRadius > 0` | false | 同上 |
| 3 GoopLine | `ActiveItemGoopLinePrefix(DirectionalAttackActiveItem, Vector2)` | `doesGoop && goopDefinition != null && attackLength > 0` | false | 同上 |
| 4 RadialControl | `ActiveItemRadialControlPrefix(AffectEnemiesInRadiusItem, PlayerController)` | `RadialSlowItem && EffectRadius > 0 && EffectTime <= 0`（只管理即时型） | false | 同上 |
| 5 Shield | `ActiveItemShieldPrefix(ActiveShieldItem, PlayerController)` | `MaxShieldTime > 0` | **true** | 只提交（`replacedLocalEffect=false`），不抑制、不加 `activeItemStrikeSuppressed` |
| 6 Heal | `ActiveItemHealPrefix(HealPlayerItem, PlayerController)` | `HealsBothPlayers && healingAmount > 0 && !HasHealingSynergy && !DoesRevive && !ProvidesTemporaryDamageBuff` | **true** | 提交 + `MarkActiveItemHealApplied(mySlot, ordinal)`（本地原生治疗紧随其后） |
| 7 Escape | `ActiveItemEscapePrefix(TeleporterPrototypeItem, PlayerController)` | `item is TeleporterPrototypeItem` | false | 同 1 |
| 8 Summon | `ActiveItemSummonPrefix(SpawnObjectPlayerItem, PlayerController)` | 非 `IsCigarettes/IsKageBunshinItem/SpawnRadialCopies/HasOverrideSynergyItem` 且 `SummonEntityPrefab(spawn) != null` | false | 同 1 |
| 9 RoomObject | `ActiveItemRoomObjectPrefix(FoldingTableItem, PlayerController)` | `TableToSpawn != null` | false | 同 1，提交点为 `RoomObjectPlacementPoint(owner)` |
| 10 EscapeRope | `ActiveItemEscapeRopePrefix(EscapeRopeItem, PlayerController)` | `item is EscapeRopeItem`；矿车中且 `CurrentRoom.CompletelyPreventLeaving` → 直接 `true`；否则先 `cart.EvacuateSpecificPlayer(user, true)` | false | 同 1（矿车半边本地先跑） |
| 11 CorpseBlast | `ActiveItemCorpseBlastPrefix(CorpseExplodeActiveItem, PlayerController)` | `CorpseExplosionData != null` **且** `AnyCorpseInUserRoom(user)` | false | 同 1 + `flags` 携带 `CORPSE_EXPLOSHOOT(1)`/`CRISIS_ROCK(2)` |

所有前缀的第一道门都是 `LocalOwnerForActiveItem(item)`（`!sessionStarted || item == null` → null；`!IsClient` → null；`LastOwner` 为空时回退 `gm.PrimaryPlayer`；再要求 `gm.PrimaryPlayer == owner`）。**主机自己的使用永不被拦截**（`!IsClient` 即放行原生体）。

### 三个重载的真实条件与副作用

| 入口 | 行为 |
| --- | --- |
| `SubmitActiveProfile(item, profile, point)` | 转调 5 参：`replacedLocalEffect = true, flags = 0` |
| `SubmitActiveProfile(item, profile, point, replacedLocalEffect)` | 转调 5 参：`flags = 0` |
| `SubmitActiveProfile(item, profile, point, replacedLocalEffect, flags)` | `replacedLocalEffect` → `activeItemStrikeSuppressed++`；点非有限 → `activeItemUseInvalid++` + 日志 + `return 0`（**不分配 ordinal、不入队、不发包**）；否则 `activeItemUseOrdinal++` → 新建 `PendingActiveItemRequest{itemId, ordinal, profile, point, flags, nextAttemptAt=0, deadline=now+6s}` → `activeItemPending.Add` → `SendActiveItemRequest` → 写 `activeItemUseLast` + 日志 → 返回 ordinal |

| `SendActiveItemRequest(pending)` | `attempts++`、`nextAttemptAt = now + 0.15`、`activeItemUseSent++`；`!HasManualPeer` → `activeItemUseInvalid++` + `activeItemPending.Remove(pending)` + 日志 `dropped: no host connection` + 返回（**不发包**）；否则 `SendWorldPacket(BuildActiveItemRequest(pending), manualPeer)` |
| `BuildActiveItemRequest(pending)` | 28 B：`[0..3]=Magic(0x4D475445)`、`[4]=0x5B`、`[5]=mySlot`、`[6]=0`、`[7]=ProtocolRevision`、`[8..11]=itemId`、`[12..15]=ordinal`、`[16..19]/[20..23]=point`、`[24]=profile`、`[26]=flags`；同时写 `lastActiveItemRequestPacket` 与 `lastActiveItemRequestByProfile[profile]`（profile ≥ 16 越界守卫） |

## §2 本轮只读发现（不改产品；冻结文件）

1. **非有限点会"抑制原生体但零提交"**：前缀先判 `IsManagedActiveProfile`，随后无条件 `return false`，而 `SubmitActiveProfile` 在点非有限时 `return 0` 且不发包。也就是说 `CenterPosition`/`currentTarget` 出现 NaN/Inf 时，本进程的原生效果被抑制、世界侧没有任何请求 —— 一次没有效果的消耗。可疑点：`ActiveItemStrikePrefix`/`GoopCirclePrefix`/`GoopLinePrefix` 的入参点由原生传入。
2. **`activeItemStrikeSuppressed` 名不符实**：它由 `replacedLocalEffect` 驱动，11 个 profile 里有 9 个传 `true`（1/2/3/4/7/8/9/10/11），只有 5/6 传 `false`。做监控/判定时不能把它当"打击类被抑制"。
3. **`activeItemUseSent` 含被丢弃的尝试**：`SendActiveItemRequest` 先自增再判 `HasManualPeer`，所以"无主机连接"那次也计入 `Sent`；区分只能看 `Invalid` 与日志。
4. **治疗去重标记早于原生治疗**：`ActiveItemHealPrefix` 在原生体执行前就 `MarkActiveItemHealApplied`。若原生体随后因"无人需要治疗"等自身原因不生效，本进程既没被治疗、又已标记为"已应用"，主机应答到达时会跳过这次治疗（丢失一次激活）。反之（原生生效）标记是正确去重。
5. **`AnyCorpseInUserRoom` 吞异常**：`catch (Exception) { }` 后返回 false；尸体注册表异常时静默走原生路径，客户端只在自己世界炸尸体，主机不知道这次使用。
6. **`LocalOwnerForActiveItem` 只认主玩家**：`gm.PrimaryPlayer == owner` 是硬条件，本地双人（第二本地玩家）永远无法提交（诚实标注为未覆盖边界，不是本轮结论）。
7. **`flags` 只有一条来源**：只有 `ActiveItemCorpseBlastPrefix` 会传非零 `flags`（两个协同位）；3/4 参重载恒为 0。

## §3 候选产物与命令（先交 SHA，未运行）

| 产物 | 字节 | 行 | SHA256 | 说明 |
| --- | --- | --- | --- | --- |
| `tests/ActiveItemSubmitProfileTests.cs` | 34,603 | 668 | `BFD61B80F72481BBFC65298D37D00B0361028909E3D04BEFC5DA200624C2D50D` | 与 C15 首次交付逐字节同一，本轮未改 |
| `tests/test_active_item_submit_profiles.ps1` | 82,803 | 1,121 | `284E8EFE688E6A6E27E6D1779344BA884ACA7A1ECAA7B7E008F924145F37502F` | 原候选 34,886 B / 480 行 / `B4E41CF2…` → §5 的 D1–D6 窄修后 65,946 B / 946 行 / `9DEF48D8…` → 主审 2026-10-13 打回 6 组后按 §5.1 再修成本行身份（就地重写、未另存副本） |

本轮**只读、零落盘**静态自检（不编译 C#、不运行测试、不启动游戏）：

- `[Language.Parser]::ParseFile` → `parseErrors=0`。
- 零文件负控 **40 项全 PASS**：19 项门/阈值（`Test-TempGate`/`Get-ScratchGateProblems`/`Test-ChildGate`/`Get-RecordProblems`/`Get-SnapshotFenceProblems`/`Get-CaseProof`/`Get-RunExitDisposition`/`Test-SameStart`/`New-ChildRecord`/`Select-MembersByArity`）、10 项拒绝门与结构 lint（`Test-ResultTarget`/`Get-PathIdentity`/`Test-NoLiveConsumers`/冻结副本/case 包装/单一 `exit 0`/无 `$controls++`）、8 项尾部策略（`Test-RunCompletion` 真实规则）、3 项补充（child-state 与 case 模式）。其中 2 项曾因本轮测试脚本自身参数顺序写错而误报，修正脚本后 PASS——不是 runner 缺陷。
- 只读 pin **23/23 命中**（`$productText` 19 条：`MsgActiveItemUse`、28 B 尺寸、profile/flags 偏移、11 个 profile 常量、两个协同 flag、0.15f、6f；`$identityText` 1 条；`$fixtureText` 2 条）。
- 三个 `SubmitActiveProfile` 的**名字+元数**选中恰好 3 个，跨度与上表 §0 逐字节一致；遍历 13 个 `targets` 全部能在夹具的 65 个 `Check("…")` 名字里解析，夹具无重名。
- 产品全文 `postfix` 出现 **0** 次（§6 第 4 条的关键前提）；`MarkActiveItemHealApplied` 4 处（938/1273/1303/1320）。

本文档自身的交付身份写在交付消息里（自引用会把哈希写花，故不进表）。

冻结四路径的当轮核对：`src/EtgMultiplayerActiveEffects.cs`、`tests/ActiveItemAuthorityTests.cs`、`tests/test_active_item_authority.ps1` 的 SHA256 与 C14 交付值逐字节一致；`docs/current/issue6-dsh-active-result-review-20261013.md` 在 C14 交付之后已被**他人**改动（现 38,072 B / `C33B0DAE204C7479622ADAF42E91F8E9FC7835A2F6EFA67D6EC6773D45B5BA4F` / lastWrite `2026-10-13T02:18:55.1121823Z`，C14 交付时为 38,020 B / `AD2D5E64…`），本轮未触碰该文件。

命令（**待主审许可后才执行**）：

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File tests\test_active_item_submit_profiles.ps1 -Label c15-audit
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File tests\test_active_item_submit_profiles.ps1 -SafetyPath -Label c15-safety
```

结构与已审 C14 runner 相同：GUID Temp 直接子目录 + 命名/reparse/存在性门、子进程身份门（未知即 BLOCKED）、三个独立保证（源 fence / 清理 / 结果写）、结果 `CreateNew` 不覆盖、`Get-RunExitDisposition` 单一退出策略、静态安全控（`-SafetyPath`）。分组互相独立：`redControl[]`（编译成功、必须失败的历史行为控）→ `cases[0]=current`（当前树绿）→ `mutation[]`（8 个条件变异，各带具名目标用例）。所有产物写进 `local/issue6-active-submit-20261013/<label>-<时间>-<hex>/result.json`。

## §4 未执行 / 未证明（诚实 unknown）

- **本轮没有编译、没有运行**：夹具 C# 编译、变异模式的 `-replace` 是否命中、抽取器成员树的 4 条 pin、以及 §5/§6 中所有"待执行才能证伪"的项，全部 **UNKNOWN**，要等首次被许可的 `-SafetyPath` 与 `-NoMutation` 运行才能定论。
- 未执行任何原生 body：`TeleportToPoint`、爆炸、goop、尸体、矿车、`EnemyDatabase.GetOrLoadByGuid` 都是候选夹具里的桩；本审计只判定**产品在这些边界前的条件与写账**。只读反编译见 §6（不执行 native）。
- C14 冻结的四路径未改、未复跑；C13 的 174/0 与 9 变异、C14 的 186/0 与 10 变异保持历史原样。本轮只读复核（哈希 + mtime）：`src/EtgMultiplayerActiveEffects.cs` 216,673 B / `FFD576…C3B5` / mtime `2026-10-13T02:07:16.3247785Z`（与 §0 同一身份）；`tests/ActiveItemAuthorityTests.cs` 117,653 B / `6A8505C7D282AB88B7611DCD397472933F7F12DF93645934CC02E6156461FC9E`；`tests/test_active_item_authority.ps1` 94,129 B / `8D3F18334E126DAE5C6A056C29B2004EFF851DA5A198C435B5E5F550B6350621`；`docs/current/issue6-dsh-active-result-review-20261013.md` 38,072 B / `C33B0DAE204C7479622ADAF42E91F8E9FC7835A2F6EFA67D6EC6773D45B5BA4F`（C14 之后已被他人改动，本轮未触碰）。四个 mtime 都不晚于本轮起始，未被本轮写入。
- 本地双人第二玩家、`EffectTime > 0` 的持续型 radial、召唤的数据库真实解析、`Repair`/复活类治疗变体：未覆盖，标 unknown。

## §5 对 C15 runner 真实执行流的静态核查（本轮新增；不按"复用骨架"放行）

对候选（480 行 / `B4E41CF2…`）逐行核查其**失败与清理执行流**，发现 6 处"永远到不了 PASS"的硬缺陷；每处都是窄修（1–3 行），不是风格重写：

| # | 缺陷（候选原文机制） | 后果 | 修法（当前行） |
| --- | --- | --- | --- |
| D1 | 一批 wire pin 用 `$pinProblems += <布尔表达式>` 记账，数组里存的是 `$true/$false` | `Count -gt 0` 恒真 → **恒抛 `WIRE_PIN`**，任何 case 都跑不到 | 全部改成 `+= '<名字>'`（723–747） |
| D2 | `$hasFailure`、`$extractIdentity` 等在最外层终于块的收据路径被读，却只在 try 内赋值 | `Set-StrictMode -Version Latest` 下先抛 `PropertyNotFoundException`（`-SafetyPath` 与任何失败路径都命中）→ **失败前的收据写不出来**，与"失败前保存每 case 退出与目标信号"直接冲突 | 顶部统一初始化（543/546/547），失败路径也能落收据 |
| D3 | 抽取身份取自子进程 stdout 管道；而抽取器把身份写到 `<Out>.identity.json`，stdout **什么都不打印** | `$extractIdentity` 恒 `$null` → `output/extractor` 身份 pin 必失败 | 读完 `<Out>.identity.json` 再 `ConvertFrom-Json`（705–709），并回读报告成员数与 SHA |
| D4 | 清理后用 `Get-TreeBytes` 复测目录；该函数会把缺失目录**重建** | 恒判 `cleanup-PARTIAL`，自证"删干净又冒出来" | 改成存在性 + 兄弟快照对照（`path-still-exists-after-delete`），复测不写盘 |
| D5 | `return @()` 经管道塌缩成 `$null`；候选在多处直接取 `.Count` | StrictMode Latest 下 `.Count` 抛异常（实测 `$null.Count` → `PropertyNotFoundException`），D6 的门是第一个受害者 | 所有捕获点包 `@(...)`（含 `Test-ChildGate` 基线 `Where-Object` 内的 `.Count`），并留负控 `array-returning-helpers-stay-count-safe-when-empty` |
| D6 | 名字门拿**全路径**去匹配锚定模式 `^etgm-issue6-active-submit-[0-9a-f]{32}$` | 每个真实 scratch 都被判 `unexpected-name` → 与 D5 一起在第一个 case 之前就停 | 改按叶子名匹配 `[IO.Path]::GetFileName`，负控 `temp-gate-accepts-a-fresh-guid-child` 作回归钩 |

PowerShell 语义实测（只读、零落盘，用于定性 D5）：`@()` 经函数 `return` 后 `-eq $null` 为真、`@(...)` 包裹后 `.Count` 为 0；`Set-StrictMode -Version Latest` 下 `$null.Count` 抛 `PropertyNotFoundException`。D1/D2/D3/D4 的原文语义由此直接可证伪，不需要编译。

本轮同时按派单补齐了 runner 的真实执行流（**不是**因为"复用骨架"就算安全）：

- 每个子进程在 `Start` 当刻登记 `PID + Process.StartTime + 映像路径 + 映像 SHA256 + 命令行可读性`（`New-TrackedChild`/`New-ChildRecord`），等待有界（`$ExtractTimeoutMs`/`$CompileTimeoutMs`/`$RunTimeoutMs`）+ 排空宽限；超时/排空超时/后代未知一律记 `unproven`，**不因 PID 消失就当作干净退出**（`Get-RegisteredChildProblems`、`Get-RunExitDisposition` 的两个新参数）。
- before/after 快照各自独立做身份 fence：基线里不可读的记录、新增的未知子进程、引用本仓库根的命令行 → 各自记 fence 失败，无法声称 PASS（`Test-ChildGate`/`Get-SnapshotFenceProblems`）。
- 输入副本、编译副本、实际抽取器、runner、编译器（Roslyn 目录）、pwsh 身份同一（`$inputs` 逐项哈希），三个重载的完整成员跨度证据写进 `result.json.aritySpans`。
- 输出只允许新独占 Temp 子目录（`New-ExclusiveDirectory`，命名/祖先/重解析/存在性门）；轻量回执 `CreateNew + Flush(true) + 回读`（文本、字节、解析三项一致）并另写 `result.verify.json`；被拒绝的路径在拒绝后**不再写**（只读复核其身份未变）。
- 失败前保存每 case 的编译/运行退出与目标信号；`Get-CaseProof` 明确要求 `compileExit=0`、无超时、SUMMARY 完整、`failed=harness-exception` 不算目标红、退出非零、且每个具名目标确实失败——**语法/编译/无关异常不是变异产品红**。

## §5.1 主审 2026-10-13 打回 6 组的修正（原地窄修，逐条给行号）

裁决为 (c) HOLD：`9DEF48D8…` 版不得运行 `-SafetyPath`/`-NoMutation`/编译。以下修正在**零文件 AST/纯内存控制**边界内自检，未运行 runner（§3 的 40 项）。

| 组 | 主审原文问题 | 修正（当前行号） |
| --- | --- | --- |
| F1 | `:589 $problems=Test-TempGate` 空数组塌缩 `$null`、`:591 .Count` 在 StrictMode 抛错；`:623` 无对应 control 的 `controls++` 多计 | `@(...)` 捕获（:708）；**删除全部 `$controls++`**，计数改为派生 `$controls = @($safetyControls).Count`（:773），并加结构 lint `control-ledger-is-derived-not-incremented`（:770）与 `process-scan-is-fail-closed`（:771） |
| F2 | `:941` 算了 disposition 但 `:943` SafetyPath / `:944` ExpectRed 直接 `exit 0`，绕过 fence/回执/清理失败；`NOT_CREATED` 需明确"无 scratch"合法态 | `Get-RunExitDisposition` 增 `$noScratchMode`/`$sourceStable`：静态模式只接受 `NOT_CREATED`，否则 `created-state-in-static-mode`（:425-430）；新增纯函数 `Test-RunCompletion`（:446-459）承担真实尾部规则；尾部唯一出口 `$tailProblems = @(Test-RunCompletion $runMode $outcome $disposition)`（:1119）与唯一 `exit 0`（:1121）。8 项零文件尾部负控 + 1 项 `exit 0` 计数 lint |
| F3 | `:184 Get-CimInstance -ErrorAction SilentlyContinue` 把扫描拒绝变空表；`:282` 启动后到 `:297` 才登记，`ReadToEndAsync`/构造异常可失踪 child | 扫描改 **fail-closed**：`try { Get-CimInstance … -ErrorAction Stop } catch { throw 'CHILD-SCAN: …' }`（:233-234）；`New-TrackedChild` 在 `Start()` 后**立即**登记 PID/时间戳（`$script:registeredChildren += $child`，:349），再补 StartTime 与流读取，读流异常记 `record.error`（:350-357）；`Complete-TrackedChild` 把 timeout/退出码/`terminalHasExited`/stdout-stderr EOF/字节数/错误写回 record（:388-396）；`Get-RegisteredChildProblems` 新增未排空/终态仍活/child-error 三类未证明（:415-417） |
| F4 | `:836` 只看 scratch 存在就走 `Remove-VerifiedScratch`；`:389` 递归删除前缺消费者检查、扫描异常被当"无消费者" | 清理分支改为**必须有本 run 所有权**：`$scratchCreated` 仅在 `New-ExclusiveDirectory` 成功处置位（:789），否则 `BLOCKED / scratch-not-owned-by-this-run`（:992），**拒绝路径从不删除**；新增 `Test-NoLiveConsumers`（:128-141，扫描 `-ErrorAction Stop`，命中即 `consumers:` 列表，扫描失败即 `scan-failed`）并在 `[IO.Directory]::Delete` **之前**执行（:481-482） |
| F5 | `ResultPathOverride:865-871` 绕过根/祖先且接受已有目录；`ResultBase:875` 先创建后检查；`Test-PlainAncestors` 不检查自身 | 新增 `Test-ResultTarget`（:161-170：canonical + **已存在即拒** + 含自身的 plain 祖先 + 必须在 Temp 下）与 `Get-PathIdentity`（:143-159：零写身份；文件哈希、目录 listing 摘要、不存在路径记 `existed=false`）；override 走该门（:1025-1031），base **先门后建**（:1036-1048），emergency 也过门；回执写完后用 `Get-PathIdentity` 复核"拒绝路径未被写"——原本不存在的路径**必须仍不存在**（:1092 起） |
| F6 | 回执只留 `child.record` 启动元数据，退出/EOF/错误证据没入 record；case 失败抛出前未登记；删 Temp 后丢证据；Compile 读活源 fixture/Identity | 子进程 record 携带退出/信号/超时/EOF/字节/错误（同 F3）；`Invoke-CaseChildren` 变**永不抛出**的包装（:596-612），异常记 `case-threw`（:601）并保留已登记的 compiler/runner 记录，另嵌 `logTail`（:608）；抽取器启动异常记 `$extraction.error`（:839）且 `$extraction` 在启动前就建立（:823-829）；新增**冻结副本**：compile 用 `$frozenFixture`（:618）、抽取器读 `-sourceDir $frozenSrc`（:831）、pin 读冻结文本（:864-867），`finally` 仍复核活源与冻结副本一致，漂移即 `source-drift`（:979 起） |

## §5.2 主审第二轮：StrictMode 缺键崩溃 + 输出门三处（`77562CB3…`）

主审从 `284E8EFE…` 的**真实 AST** 加载 `Get-RegisteredChildProblems`，用与 SafetyPath `:727/728` 同一最小 record 调用，得到真实异常「在此对象上找不到属性"stdoutEof"。请验证该属性是否存在。」。本机 pwsh 复核机制：`Set-StrictMode -Version Latest` 下 `[ordered]` 字典**缺键访问**同样抛 `PropertyNotFoundException`（`pscustomobject` 缺属性亦然）——主审结论成立，原函数确实直接读 record 字段。

| # | 主审问题 | 后果 | 修法（当前行号） |
| --- | --- | --- | --- |
| R1 | `Get-RegisteredChildProblems` 直接读 `$child.record.stdoutEof/.stderrEof/.terminalHasExited/.error` | 任何缺字段的 record（包括控制组自己的最小 record）在 StrictMode 下抛异常 → 静态运行整体中止，"缺字段"被读成"崩溃"而不是"未证明" | 新增 `Get-RecordField`（`:418-429`：字典缺键/对象缺属性一律返回 fallback，绝不抛）；该函数全字段改防御式读取：缺 `terminalHasExited` → `terminal-state-unregistered`、缺 `stdoutEof/stderrEof` → `output-streams-not-drained`、`process=$null` → `process-handle-missing`（`:431-464`）；`Get-RecordProblems`/`Get-SnapshotFenceProblems`/`Test-ChildGate` 同样改走 `Get-RecordField`（`:268-285` / `:296-305` / `:307-329`） |
| R1b | 缺字段负控必须保留 | — | 两条最小 record 负控原样保留（`:800-801`），另新增 `Test-ControlRecordShapes`（`:467-493`）：把控制组用到的每种合成 record 都喂给真实消费函数（含 `$null`），任一抛错即记问题；新控制 `control-record-shapes-survive-the-real-readers`（`:802`） |
| R2 | `Test-ResultTarget:167` 仅 `StartsWith($tempRoot)` | `<tempRoot>-sibling` 这类兄弟目录会被当成"在 Temp 下" | 新增 `Test-UnderRoot`（`:160-166`）：等于根、或 `根 + '\'` 前缀；`Test-ResultTarget` 改用它（`:175`）；新控制 `root-containment-compares-whole-path-segments`（`:803`） |
| R3 | `ResultPathOverride` 过门后直接 `$writeDir` | 目录从未创建 → 回执写入必然失败 | 过门后必须 `New-ExclusiveDirectory` 成功才置 `$writeDir`，失败按拒绝路径处理（`:1109-1120`）；lint 控制 `result-path-override-is-created-before-use`（`:851`） |
| R4 | `ResultBaseOverride` 仍任意路径 | 可在仓库外自建输出树 | base 必须落在批准根 `$project\local` 之下，否则记 `base-not-approved`（`:1123-1130`）；lint 控制 `base-override-is-restricted-to-the-approved-tree`（`:850`）。默认 base `local/issue6-active-submit-20261013` 的祖先无重解析、目录当前不存在 |

零文件验证（本轮，全部在内存执行、**零落盘**）：`PARSE_ERRORS=0`；从真实 AST 抽出**整个 `-SafetyPath` 分支**（连同 runner 自己的 prelude 与全部函数定义）在原样 `Set-StrictMode -Version Latest` 下执行 → `[safety] 49 controls behaved as required`、`SAFETY_BATTERY=49 FAILED=0 DERIVED_LEDGER=49 OUTCOME=SAFETY_PATH_OK`；主审那次真实调用形状现在返回 4 条问题而非抛异常（`process-handle-missing` / `timeout after 10ms (killed=True)` / `output-streams-not-drained` / `terminal-state-unregistered`）；`Test-ControlRecordShapes` 0 问题；finally 变量初始化 lint：72 处读取、0 处未初始化（5 处"疑似"全是 param 或 foreach 变量）。`%TEMP%` 下 `etgm-issue6-*` 计数 0，`local/issue6-active-submit-20261013` 仍不存在。

## §6 七项发现的定性（原始 callers / postfix / error 回程，不靠变量名）

| # | 发现 | 定性 | 证据 | 证伪方式 |
| --- | --- | --- | --- | --- |
| 1 | 非有限点：前缀 `return false` 抑制原生体，而提交 `return 0` 不发包 | **真机制缺口（接口不一致）**，不是"按合同拒绝非法输入"就没事 | 5 参重载在点非有限时 `activeItemUseInvalid++` + 日志 + `return 0`；9 个抑制型前缀丢弃提交返回值，无条件 `return false`。拒绝非法输入本身是**有意**的（有专门计数器与日志），缺的是把"拒绝"回传给前缀的抑制决定 | 受控夹具把 NaN/Inf 送进 9 个前缀：断言 `activeItemUseInvalid` +1、`activeItemUseOrdinal` 不变、pending 空、无包，同时原生体被抑制 → 一次无世界效果的消耗。原生是否真会传 NaN/Inf 仍需原生运行 |
| 2 | `activeItemStrikeSuppressed` 名不符实 | **不是缺口，是命名陷阱**（保留） | 由 `replacedLocalEffect` 驱动：11 个 profile 里 9 个 true、只有 5/6 为 false | 监控/判定不得把它当"打击类被抑制" |
| 3 | `activeItemUseSent` 含被丢弃的尝试 | **保留**（语义澄清） | `SendActiveItemRequest` 先自增再判 `HasManualPeer` | 只能靠 `Invalid` + 日志区分 |
| 4 | 治疗先 `MarkActiveItemHealApplied` 再跑原生体 | **撤回一半 + 一条真不一致** | 撤回：`GetHealingAmount` 仅在 `HasHealingSynergy` 时返回 `synergyHealingAmount`，而 heal 前缀门要求 `!HasHealingSynergy` → 返回 `healingAmount`，前缀门又要求 `healingAmount > 0` → 原生 `DoEffect` 的 `if (!(num > 0f)) return;`（`decompiled/HealPlayerItem.cs:116-120`）在受管路径**不可达**，故"原生失败造成假 ACK"这条**不成立**。真不一致：产品全文 `postfix` 出现 **0** 次，所以原生 `DoEffect` 的任何早退都不会回滚 L938 的标记；而该 key 的消费者 `ApplyHealOnThisProcess` 先查 key（1293）再看 `IsAlive`（1298），产品自己的注释（1289–1292）声称 key"记录已完成的本地应用"——**唯一的生产者却写在原生体之前**，注释与实现矛盾。实际影响：`HealsBothPlayers` 只治疗 `IsAlive` 的身体（`HealPlayerItem.cs:121-131`），死亡的本地身体本就按同一规则不治疗，因此目前**没有可观察的失血**，定性为过度声明（ACK 不实）而非玩家可见损失 | 若日后出现"死亡也可被治疗/复活回程"的路径，这条升级为真缺口；受控运行可钉住"标记 true 而本地 HP 不变" |
| 5 | `AnyCorpseInUserRoom` 吞异常 | **保留**（静默走原生路径，主机不知道） | `catch (Exception) { }` → false | 夹具已用"协同检查抛异常仍提交"覆盖提交侧 |
| 6 | `LocalOwnerForActiveItem` 只认主玩家 | **未覆盖边界**（保留 unknown，不是结论） | `gm.PrimaryPlayer == owner` 硬条件 | 本地双人第二玩家实机 |
| 7 | `flags` 只有尸体爆炸一条来源 | **保留**（3/4 参重载恒 0） | 两个协同位常量 | — |

## §7 交付身份

| 路径 | 字节 | 行 | SHA256 |
| --- | --- | --- | --- |
| `tests/ActiveItemSubmitProfileTests.cs`（夹具，本轮未改） | 34,603 | 668 | `BFD61B80F72481BBFC65298D37D00B0361028909E3D04BEFC5DA200624C2D50D` |
| `tests/test_active_item_submit_profiles.ps1`（§5.1+§5.2 修正后） | 90,427 | 1,215 | `77562CB395468761BC414448FF0D60FBA6D124A910CE63610A7DD33E8520EC01` |
| `docs/current/issue6-profile-path-audit-20261013.md`（本文件） | — | — | 自指不列：文件无法包含自身的最终哈希；该值由收尾命令计算并在派单消息与 Gitea 提交信息中给出 |

产品 `src/EtgMultiplayerActiveEffects.cs` 本轮只读：216,673 B / 3,493 行 / `FFD5766270249928585D71572DF5CF727FF84A6D81FA366920A71716D868C3B5`（未改）。C14 四路径未改（`tests/ActiveItemAuthorityTests.cs` `6A8505C7…`、`tests/test_active_item_authority.ps1` `8D3F1833…`、`src/EtgMultiplayerActiveEffects.cs` `FFD57662…`；`docs/current/issue6-dsh-active-result-review-20261013.md` 由他人改动，本轮未碰）。**候选原文仍未另存副本**（就地重写）：逐行 diff 只能按 `B4E41CF2…`（C15 首版） + §5 缺陷清单复核当前实现。

## §8 清理

本轮（含主审打回后的第二、第三轮修正）无 `local/` 写入（`local/issue6-active-submit-20261013` 不存在）、无编译产物、未运行 `prune`、未删除或搬移任何旧 local/Temp/build；`%TEMP%` 下 `etgm-issue6-*` 计数 **0**。§5.2 的 49 项控制是在内存中把真实 `-SafetyPath` 分支跑完的（`Set-StrictMode Latest` 原样），**零落盘**。唯一的临时文件是只读复核时解压旧会话摘要得到的 `%TEMP%\dsh-b2.md`（429,653 B），已删除并复核不存在（`stillExists=False`），Temp 净增 **0 B**。保留物仅三个交付路径本身（夹具、runner、本文件）。

## §9 待主审

- 裁决 **(c) HOLD**（对 `9DEF48D8…`，随后对 `284E8EFE…` 同样成立）已执行：两个版本都未运行 `-SafetyPath`/`-NoMutation`/编译。
- 主审第二轮点名的 4 处已按 §5.2 修完，并用**真实 AST + 原样 `Set-StrictMode -Version Latest`** 把整个 `-SafetyPath` 分支跑通：49/49 控制通过、0 文件、0 落盘。当前 runner 身份 `77562CB395468761BC414448FF0D60FBA6D124A910CE63610A7DD33E8520EC01`（90,427 B / 1,215 行）。
- 请求：优先核准**一次默认输出、无 override 的 `-SafetyPath`**（纯静态负控：只读产品源码与 Roslyn，只写自有独占目录 `local/issue6-active-submit-20261013/<label>-<stamp>-<guid>/` 下的 `result.json` + `result.verify.json`；不编译夹具、不跑游戏、不跑变异）。本轮不请求 `-NoMutation`/编译/实机。
- 若 §5.2 仍有异议：请在 `77562CB3…` 上按"真实 runner 执行流"继续给可证伪反例，我按同样零文件方式先复现、再窄修。
