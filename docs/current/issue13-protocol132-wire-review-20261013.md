# Issue #13 / #6 协议132候选接口只读核对（D20，2026-10-13）

## 0. 范围与边界
- 本轮**只读**：仅新增本文件。所有 `src/`、`tests/`、现有 `docs/current/` 与台账均未修改、未编译、未测试、未生成 Temp、未删除任何文件。
- HEAD：`c8ca976117db6826c5468088f832014848a57fdb`。未部署、未提交、未推送、未关闭 Issue。
- 未使用子代理/agent team/新 Run；固定绝对 pwsh7 `-NoProfile`。
- 源码在并发编辑中：下表记录读前/读后 SHA256；不一致者标 `UNSTABLE` 并保留**实际读到的版本**语义。

## 1. 源码身份（读前 → 读后）

| 文件 | 读前 SHA256 | 读后 SHA256 | 判定 |
|---|---|---|---|| `src/EtgMultiplayerProtocol.cs` | 70171C7A4F6CEEBCC17A16BF29791BD8725BE299959E7F43CD866CDC01D06213 | 70171C7A4F6CEEBCC17A16BF29791BD8725BE299959E7F43CD866CDC01D06213 | 稳定 |
| `src/EtgMultiplayerCompanionsWire.cs` | C928D4854AAB5093AB062D036E514C13F3B256DE10712E78A051E7B7DA3EFBFB | C928D4854AAB5093AB062D036E514C13F3B256DE10712E78A051E7B7DA3EFBFB | 稳定 |
| `src/EtgMultiplayerActiveEffects.cs` | FFD5766270249928585D71572DF5CF727FF84A6D81FA366920A71716D868C3B5 | FFD5766270249928585D71572DF5CF727FF84A6D81FA366920A71716D868C3B5 | 稳定 |
| `src/EtgMultiplayerTransportPolicy.cs` | 0F3745F405B94E117A00E869113E6D1EBB0B62F53A29EC61289ED32D58B1233E | 0F3745F405B94E117A00E869113E6D1EBB0B62F53A29EC61289ED32D58B1233E | 稳定 |
| `src/EtgMultiplayerWorld.cs` | 011A77AC65888A60DDDDE264B53D31EC687504B8DF17530F5A8C03EF6EEF4F87 | 011A77AC65888A60DDDDE264B53D31EC687504B8DF17530F5A8C03EF6EEF4F87 | 稳定 |
| `src/EtgMultiplayerMod.cs` | E2B54D89466621D26B7E319D9533B2AD5A875343B3E08058D35AD1EF1D1BECC2 | E2B54D89466621D26B7E319D9533B2AD5A875343B3E08058D35AD1EF1D1BECC2 | 稳定 |

## 2. 已证事实（源码直读）

### 2.1 G：CompanionsWire（`src/EtgMultiplayerCompanionsWire.cs`）
- 头部注释明确：本族在**本地重建纯表现副本**（不跑 AI、无碰撞、无伤害/掉落）。
- 帧头字段（注释第 34-35 行）：`[7] revision`、`[8..11] sequence`、`[12..15] floor`、`[16..19] origin binding`、`[20..21] reserved`。
- 变体扩展：`OrbitalVariantMax = 8`（第 54 行）；变体标记把**创建点**带上线，`"i"` = 物品自身的 `PlayerOrbitalItem` 预制体，ASCII 变体标记跟在 4 字节物品 id 之后（第 45-51 行）。
- opcode：`MsgState = 0x9E`（持有端→主机→全体，**全量**表，每拍全量，丢一拍只晚收敛，无需 ACK）、`MsgEnds = 0x9F`（显式移除，仅"立刻消失"优化）。
- 记录头：`RecordHeaderSize = 10`；`[9] definition length`，`[10..] definition` 仅当 flags bit0 置位（第 38-39 行）。
- 预算：注释给出 `22 + 20×(10+40) = 1022 ≤ 1164`（内层上限 = `DatagramBudget - EnvelopeSize`）。

### 2.2 C：ActiveItem 结果契约（`src/EtgMultiplayerActiveEffects.cs`）
- `MsgActiveItemUse = 0x5B`（client → host）：`[5] slot`、`[6] flags`、`[7] revision`（第 73、94 行）。
- `MsgActiveItemUsed = 0x5E`（host → everyone）：`[5] result`、`[6] reason`、`[7] revision`（第 76、95 行）。
- `MsgDamageCredit = 0x5F`（第 96 行）；其注释提到旧端"protocol 41"的 `[5] ledger generation`、`[6] reserved`、`[7] revision`、`[8..11] uint update`（第 81 行）。
- R11 结果契约（第 144-151 行）：`Deferred` **不是**结果——权威尚未接纳，权威会慢重发占位的未确认应答；`Indeterminate` 是另一个独立原因码。常量 `ActiveItemReasonDeferred = 6`、`ActiveItemReasonIndeterminate = 7`。
- 计数分离：`activeItemAnswerWouldBlock`、`activeItemAckRejected`、`activeItemAnswerAcknowledgements`、`activeItemAnswerReacks`、`activeItemAckReclaims`、`activeItemUseUnresolved` 各自独立（第 181-187 行）——**WouldBlock 被单独计数**，不能由"Reliable"字样推断已排队。

### 2.3 传输策略（`src/EtgMultiplayerTransportPolicy.cs`）
- 策略是**逐 opcode 显式行**，每行给出 `ChannelId` + `DeliveryKind`，例如：`0xA4 MsgDeathAck`（Event / ReliableNoNagle）、`0xA7 MsgLobbyAck`（Control / ReliableNoNagle）、`0xB6 MsgStatueEye`（State / UnreliableNoDelay）、`0xC0 MsgAuthoredAudioDeliveryAck`（Control / ReliableNoNagle）。
- 注释明确：消息一旦被适配器收下并 `Release` 给应用层，应用层再丢（deferred FIFO 溢出、广播闸跳过某 peer、被背压暂停）需另用专门判定（第 141-144 行）。→ `DeliveryKind.Reliable*` 只描述通道投递，不等于应用层已排队。

### 2.4 旧端拒绝点（`src/EtgMultiplayerProtocol.cs`）
- 注释第 35 行：数据报**按 revision 拒绝**，绝不半解码（"never half-decoded"）。
- 未知类型在 `IsCompletePacket` 的 `default: return false` 与 `IsWorldPayload` 白名单两处**静默丢弃**（注释第 246-267 行），这是旧端对新类型的实际拒绝点。

## 3. 未证风险（不得当成结论）
1. **未定位到 `Revision = 132` 常量本身**：本轮只读窗口在 `src/EtgMultiplayerProtocol.cs` 前 40 行只取到注释（如第 13 行 "bumps the revision to 19"、第 35 行按 revision 拒绝），未读到当前 revision 定义点。CompanionsWire 注释自称 "Revision 120 adds the floor/binding namespace"，其变体标记也在该段。因此**"两者同属未发行 132" 未经源码证实**。
2. 两者 revision 需求可能不同源（G 文档=120；C 的 `MsgDamageCredit` 注释提及旧端 protocol 41）。**不能宣称所有 132 候选彼此兼容**；只能说：若它们是同一份最终 132 的一部分，需**联合验证**。
3. `0x9E/0x9F` 与 `0x5B/0x5E/0x5F` 的**实际认证身份**（origin binding / slot / session）本轮未逐一核到构造点，仅见 `[16..19] origin binding` 字段与 `OriginKey` 用法。
4. `WouldBlock` 的真实排队语义未从 `ReliableStream`/`SteamSocketsTransport` 调用链证实——只证实了 C 侧单独计数与策略层注释的边界声明。

## 4. 最小下一步兼容测试建议（由各 owner 现有 runner 落实）
- G（#13）：用现有 CompanionsWire runner 构造 **120 旧端 vs 变体扩展** 双向数据报，断言旧端在 `IsCompletePacket`/`IsWorldPayload` 两处**静默丢弃**且不半解码；再断言同 revision 下 `"i"` 变体标记长度边界（`OrbitalVariantMax = 8`）与 `1022 ≤ 1164` 预算。
- C（#6）：用现有 ActiveEffects runner 断言 `0x5E` 的 `result/reason` 四态（含 `Deferred=6` 非结果、`Indeterminate=7`）在**同一 revision** 下被对端接受；并单独断言 `WouldBlock` 计数与 `ackRejected`/`acknowledgements` 互不混同。
- 联合：仅在**同一份最终 revision 常量**确定后，做一次 G+C 混合数据报互操作测试；在常量未定位前，不做"132 全兼容"结论。
- 每个方向记录：opcode、长度、字节语义、作用域、发送策略、认证身份、旧端拒绝点（本文件第 2 节已给基线）。

## 5. 结论
- 本轮交付**只读核对**：字段表 + 已证事实 + 未证风险 + 最小下一步。未宣称原生完成，未给总机制百分比，未关闭 #8/#6/#13。
- 关键缺口：**当前 revision 常量值未在源码中定位**，因此"同一份未发行 132"目前是**假设**而非已证事实。

---

# D21 更正（2026-10-13）— 当前 revision 常量已源绑定；D20 相关结论作废

## 7.1 更正声明（保留 D20 错误历史，不删除）
D20 第 3 节称“未定位到 `Revision = 132` 常量”“G 注释自称 Revision 120”“C 提及旧端 protocol 41”，据此把“同一份未发行 132”写成假设。**该结论错误，现予作废**：
- D20 只读了 `src/EtgMultiplayerProtocol.cs` 前 40 行注释窗口，未读到常量定义点；把**历史 feature 注释**（120 = 同伴 state/end 绑定 floor/origin 那一代；41 = 更早的 ledger 字段代）误当当前版本。
- 同时 D20 第 2.1 节的预算算式抄错：源码注释是 `total = 14 + Σ(10 + defLen)`、`count ≤ 20`、`defLen ∈ {0} ∪ [1..40]`，最大 `14 + 20×50 = 1014 ≤ 1164`；D20 写的 `22 + 20×50 = 1022` 不成立。

## 7.2 已源绑定事实（本轮亲读）
| 项 | 值 | 出处 |
|---|---|---|
| 当前 revision | `public const byte Revision = 132;` | `src/EtgMultiplayerProtocol.cs:501`（工作区 SHA256 `70171C7A4F6CEEBCC17A16BF29791BD8725BE299959E7F43CD866CDC01D06213`） |
| 132 注释 | `// 132: companion orbital definitions may carry an exact creator-slot suffix after the 4-byte item id (4..4+OrbitalVariantMax bytes). A 131 peer rejects any defLength != 4 and drops the whole companion state packet when one record fails to parse, so the two generations must never share a revision.` | `src/EtgMultiplayerProtocol.cs:497-500` |
| 历史代注释 | `// 120: companion state/end bind floor and origin; explicit upgraded orbital kind.`（:485）；`// 131: recovery handshakes echo a per-attempt nonce, not only a process identity.`（:496） | 同上 |
| 信封常量 | `EnvelopeSize = 36`、`DatagramBudget = 1200`、`MaxInnerPayload = 1164`、`Magic = 0x4D475445`("ETGM" LE) | `src/EtgMultiplayerProtocol.cs:502-506` |
| 远端基线 | `git show origin/main:src/EtgMultiplayerProtocol.cs` 仍为 `public const byte Revision = 131;` | 本轮 git 只读输出 |

**结论替换**：当前工作区**已经是 132**，131 仍在 origin/main。G 的 orbital 变体扩展**正是** 132 的发行内容，不是“未发行候选”；但 132 至今**尚未在任何真实混版测试中验证**。

## 7.3 三类格式变化的实际拒绝点（真实源码）

| 归属 | 变化 | 编码/长度 | 旧端（131）拒绝点 | 失败形态 |
|---|---|---|---|---|
| G 同伴/环绕体 | orbital 定义可带 creator-slot 后缀 | `0x9E` 记录：`[0..3]` 物品 id + `4..4+OrbitalVariantMax` 后缀；`defLen ∈ {0} ∪ [1..40]`，`OrbitalVariantMax = 8` | 131 端要求 `defLength == 4`，**任一记录解析失败即丢弃整包**（`src/EtgMultiplayerProtocol.cs:497-500`）；本端 opcode/rev 门禁 `if (data[4] != MsgState || data[7] != revision) return false;`（`src/EtgMultiplayerCompanionsWire.cs:159`） | 整包静默丢弃（同伴状态不更新），非单条降级 |
| C 主动道具结果 | `0x5E` 结果/原因四态扩展 | `[5] result`、`[6] reason`、`[7] revision`；`ActiveItemResultRejected = 0`、`ActiveItemResultExecuted = 1`；reason：`None=0/UnknownItem=1/Range=2/AbsentUser=3/Busy=4/Profile=5/Deferred=6/Indeterminate=7`（`src/EtgMultiplayerActiveEffects.cs:136-151`） | 旧端按 `[7] revision` 拒绝；`Deferred`/`Indeterminate` 是**新增 reason 值**，旧端若只认 0..5 则语义不可映射 | 请求侧可能停在 pending；`Deferred` 明确**不是**结果（权威未接纳，靠慢重发占位） |
| F 拾取附加字段 | `extra` 增加 tag 5 = null | `byte tag`；`1=int32`、`2=float(有限)`、`3=bool(≤1)`、`4=utf8(u16 长度 ≤512)`、`5=null`；未知 tag → `else return null;`（`src/EtgMultiplayerPickupState.cs:188-210`） | 131 端遇到 tag5 落入 `else return null` → **整条拾取状态解析失败** | 静默丢弃整条记录，**不等于可用兼容**（无降级、无显式报错） |

## 7.4 不兼容矩阵（当前结论，逐格可复核）
| 组合 | 状态 | 依据 |
|---|---|---|
| 132 ↔ 132（同一工作区构建） | 需联合验证 | 常量一致 ≠ 已验证；G/C/F 三处格式同属 132 但尚无混版运行证据 |
| 131 ↔ 132（同伴包） | **不兼容** | 132 注释显式要求“两代绝不共享 revision”；131 端 `defLength != 4` 即丢整包 |
| 131 ↔ 132（0x5E 结果） | **不兼容**（按 revision 门禁） | 各 wire 普遍 `data[7] != revision` 拒绝（`src/EtgMultiplayerCompanionsWire.cs:159` 等 14 处以上） |
| 131 ↔ 132（拾取 extra tag5） | **不兼容** | `else return null` 整条丢弃 |
| 132 混合 WIP（工作区各文件被并发编辑） | **未验，禁止宣称通过** | 本轮读到 `src/EtgMultiplayerActiveEffects.cs` SHA `FFD5766270249928585D71572DF5CF727FF84A6D81FA366920A71716D868C3B5`，而 #6 评论 363/373 记录 C 当前为 `F4938B77…`/`FC95578E…` → **UNSTABLE**，本文件 C 侧结论仅绑定读到的版本 |

## 7.5 集成依赖（给主审/G 的明确项）
1. **G 独占 Protocol**：`Revision = 132` 的推进与任何 orbital 布局变化只能由 G 在 `src/EtgMultiplayerProtocol.cs` 统一落，其他 owner 不得在同一 revision 内塞不兼容格式。
2. **一次升级、联合验证**：132 是**统一尚未验证**的一代；升级必须 G+C+F 同批验证，不能按模块各自宣称兼容。
3. **混合 WIP 不算候选**：当前工作区多文件并发编辑（见 7.4 第 5 行），不能当“132 候选”直接发布。
4. **待跑（未跑，不得宣称通过）**：131↔132 同伴整包丢弃复现、0x5E 新增 reason 的旧端语义、tag5 整条丢弃复现、132 三模块联合数据报互操作。建议由各 owner 现有 runner 落实。

## 7.6 未覆盖项
- 未运行任何编译/测试/原生程序；未建立 Temp；未删除任何旧输出；未部署/提交/推送。
- 未核 `0x9E`/`0x9F` 与 `0x5E` 的认证身份构造点（origin binding/slot/session）逐调用链；未核 131 端实现（本仓库只有 132 源码，131 端行为取自注释与 git 远端常量）。
- `#22` 本轮 0 条评论；`#13` 最近两条为音频（H）内容，未涉及 G 的 CompanionsWire。

---

# D22 权威更正（2026-10-13）— 132 是未发行候选；真实包头 22B；131 旧编解码器已亲核

## 8.1 更正声明（D20/D21 失败历史保留，不删除）
D21 第 7.2 节称“132 **是** 132 的发行内容 / 当前工作区已经是 132 的发行内容”、第 7.4 节把工作区 SHA 与历史评论 SHA 不同标成 `UNSTABLE`、并把预算算式改成 `14 + 20×50 = 1014`，**三处均错，现作废**：
1. **132 不是发行内容**：它是**工作区未提交、未发行、未原生接受**的候选。最新已接受检查点仍是 **V47 / p131**；`origin/main` 的 `src/EtgMultiplayerProtocol.cs`（blob `fa1b4dc75b63796514177b95749e41f177279bd2`，87059 B）仍为 `Revision = 131`。
2. **跨时间差异 ≠ DRIFT**：本轮对四个文件的**读前/读后 SHA256 完全一致**（见 8.2），故读窗口内**稳定**；与历史评论中 C 记录的 SHA 不同只说明**评论时刻不同**，不得标 UNSTABLE。
3. **预算必须读真实包头**：旧注释 `total = 14 + Σ(10 + defLen) … 1014` 是**历史注释**，不能替代真实头。真实代码 `src/EtgMultiplayerCompanionsWire.cs:158` 用 `data.Length < StateHeader` 作首检，随后 `:161 data[6] > MaxRecords`、`:163 data[20] != 0 || data[21] != 0` —— 真实包头覆盖到下标 21，即 **StateHeader = 22 字节**（常量：`'@ + $shVal + @'`）。因此 MsgState 真实上界 = **22 + MaxRecords(20) × (10 + 40) = 1022 ≤ MaxInnerPayload(1164)**。
4. **“仓库只有 132 所以未核 131”同样错误**：`git show origin/main:src/...` 可只读旧编解码器，本轮已亲核（8.2/8.3）。

## 8.2 源码身份（本轮读前/读后一致，未编译未运行）

| 文件 | 工作区 SHA256（读前=读后） | origin/main blob / bytes |
|---|---|---|
| `src/EtgMultiplayerProtocol.cs` | `70171C7A4F6CEEBCC17A16BF29791BD8725BE299959E7F43CD866CDC01D06213` | `fa1b4dc75b63796514177b95749e41f177279bd2` / 87059 |
| `src/EtgMultiplayerCompanionsWire.cs` | `C928D4854AAB5093AB062D036E514C13F3B256DE10712E78A051E7B7DA3EFBFB` | `83476bb1b3b2a28de0d9c5d655d747470af1a6ed` / 19862 |
| `src/EtgMultiplayerActiveEffects.cs` | `FFD5766270249928585D71572DF5CF727FF84A6D81FA366920A71716D868C3B5` | `b6aec3ab9064b479c60a795642a74811550e1c85` / 158410 |
| `src/EtgMultiplayerPickupState.cs` | `9C4A8BC84BA73AAFD22A0AC2FA93D1E6263F73866F3603C11D396A68F932711A` | `ae534cf7c9af2c6ef7a3f037b12f83cc599933ad` / 14421 |

说明：工作区与历史评论中的 SHA 不同只表示读取时刻不同，不是同窗口 DRIFT；本表四文件在本轮读前/读后哈希一致，结论绑定该窗口。
## 8.3 逐方向字段表（真实 Build/Parse 行号）
### G — CompanionsWire `0x9E` / `0x9F`（`src/EtgMultiplayerCompanionsWire.cs`）
| 项 | 132 工作区 | 131（origin/main 同文件） |
|---|---|---|
| opcode | `MsgState = 0x9E`(:30)、`MsgEnds = 0x9F`(:31) | 同 |
| 包头 | `StateHeader = 22`（:158 首检 + :161 `data[6] > MaxRecords` + :163 `data[20]/[21] == 0`） | 同结构 |
| 记录头 | `RecordHeaderSize = 10`(:39)，`[9]` = defLength（:83） | 同(:39/:73) |
| 记录数 | `MaxRecords = 20`(:43) | 同 |
| orbital defLength 合法值 | `if (defLength < 4 \|\| defLength > 4 + OrbitalVariantMax) return false;`(:94)，后缀逐字节校验 `for (int i = 4; i < defLength; i++)`(:96) | `if (defLength != 4) return false;`(:83) |
| 旧端拒绝形态 | — | 记录级 `return false`(:83) → 按 `src/EtgMultiplayerProtocol.cs:497-500` 注释，**一条失败即丢整包** |
| 认证 | `[16..19] origin binding`、`[20..21] reserved`（:163 强制为 0） | 同 |

### C — ActiveItem `0x5E`（`src/EtgMultiplayerActiveEffects.cs`）
| 项 | 132 工作区 | 131（origin/main） |
|---|---|---|
| opcode | `MsgActiveItemUsed = 0x5E`(:95) | 同(:95) |
| Build 字节布局 | `packet = new byte[ActiveItemUseDatagramSize]`；`[4]=0x5E`、`[5]=result`、`[6]=reason`、`[7]=ProtocolRevision`、`[25]=slot`、`[8..11]=itemId`、`[12..15]=ordinal`、`[16..19]/[20..23]=point`（:2884-2900） | **逐字节相同**（:2143-2159，原 `SendActiveItemUsed`） |
| 新增 reason 值 | `ActiveItemReasonDeferred = 6`(:150)、`ActiveItemReasonIndeterminate = 7`(:151) | 本轮 grep 在 origin/main 中**未出现** Deferred/Indeterminate 常量 |
| 结论 | **0x5E 帧长度与字段未新增字节**；132 的差异是 reason **取值语义**扩展（6/7 在 131 无映射） | 旧端门禁是 revision 字段（`[7]`），**不是长度**；不得用别族 `data[7] != revision` 代证本族 Parse |

### F — PickupState `extra` tag5（`src/EtgMultiplayerPickupState.cs`）
| 项 | 132 工作区 | 131（origin/main） |
|---|---|---|
| tag 合法值 | 1=int32、2=float(有限)、3=bool(≤1)、4=utf8(u16≤512)、5=null（:189-208） | 1..4（:189-201），无 tag5 |
| 未知 tag | `else return null;`(:210) | `else return null;`(:202) |
| tag5 在旧端 | — | 落入 `else` → **整条状态 `null`**（无降级、无显式报错） |
| 持久化容器版本 | 本轮读到的读写入口（`SharedPassiveDeserializePrefix` :292 及同段 tag 解析）**未见协议版本字段**；合法性靠 tag 白名单、`uses ∈ [0,1000000]`、`count ≤ 64`、子字段边界与 `stream.Position == stream.Length` 末尾校验（:185-212） | 同结构，无版本字节 |
| 回退语义 | **无版本回退**：旧端遇到 tag5 只能整条判失败 | — |

## 8.4 仍未证项（不得当结论）
1. 未编译、未运行、未建立任何混版会话；131 侧行为全部来自 `origin/main` **源码直读**，不是运行观测。
2. C 侧旧端 `0x5E` **Parse 分支对 reason 6/7 的具体处理**未逐行核（本轮核到 Build 逐字节相同 + 常量在 131 不存在）；需 C 用自己 runner 补 Parse 断言。
3. F 的“恢复持久化容器”完整写入路径（哪个函数写 tag、是否有外层 framing）本轮只核到解析侧与入口符号；写入侧未逐行核。
4. G 的 `MsgEnds 0x9F` 与 132 变体的交互、`OrbitalVariantMax` 后缀字符集边界（:96-113 的字符校验细节）未逐条列出。

## 8.5 下一步独立用例（各 owner 现有 runner 落实，不由本文件代跑）
- **G**：对 132 `BuildStateForTest`（:337）产出的 `defLength ∈ {4,5,12}` 记录，喂给 **origin/main 版 ParseRecord**，断言 `defLength != 4 → false`（记录级）并复现整包丢弃；再用 132 ParseRecord 断言同字节被接受。
- **C**：构造 `result=Rejected(0), reason=Deferred(6)` 与 `reason=Indeterminate(7)` 的 0x5E 包，断言 132 Parse 接受且语义为“未接纳/未知”，并对 origin/main Parse 断言其处理（本项待 C 补）。
- **F**：构造含 tag5 的 extra 容器，断言 132 解析出 `null` 项、origin/main 解析返回 `null`（整条），并断言容器无版本字节时**不存在**格式回退路径。
- **集成**：以上三例只在**同一份未发行 132 候选**上联合跑；在未跑之前不得宣称任何混版兼容或联合通过。

## 8.6 边界
- 仅改本文件；未建 Temp、未编译、未测试、未删除、未运行游戏、未部署、未提交/推送；`#22` 本轮 0 条评论（如实记录），读取失败项未出现 credentials dump。
- G 独占 Protocol；F/C 各自源码由各自 owner 维护；本文件不定义第三个版本、不宣称联合通过。132 仍是**未发行候选**，最新已接受检查点为 **V47 / p131**。

---

# D23 补齐（2026-10-13）— 排版修复 + 实际入口完整链 + 四类问题分离

## 9.1 排版修复（只动当前更正节，不改 D20/D21 冻结历史）
- 8.1 第 3 条内的字面模板残留（@ 拼接表达式）已替换为真实常量行 `src/EtgMultiplayerCompanionsWire.cs:36 public const int StateHeader = 22;`。
- 8.2 表格原为“连行 + 重复表头”，已重建为三列对齐表（文件 / 工作区 SHA256 / origin/main blob+bytes），并补“跨时刻差异≠DRIFT”说明。

## 9.2 本轮新增源码身份（同一窗口，读前=读后）
| 文件 | 工作区 SHA256 | origin/main blob / bytes |
|---|---|---|
| `src/EtgMultiplayerGoopWire.cs` | `DA9EC7D6BD5E6F4A522DE12187D414861EEB239AA57EBC888464C6E1DC60A7FA` | `30ba323d5ec36883b3c03981e8c7de690fb1fa04` / 45597 |
| `src/EtgMultiplayerPickups.cs` | `690C95C475BA3C4A8C26AF91E155B1924A5AB43CF57B6EF4DAC78D08E37242B3` | （本轮未取 blob） |
| `src/EtgMultiplayerHostCheckpointState.cs` | `E8D977AFFA8D86F340C46C3AEAD38B45B914D112F8D60BAD411FECACBC91EEE9` | （本轮未取 blob） |

## 9.3 C：`0x5E` 完整链（真实函数）
- **接收入口（132）**：`src/EtgMultiplayerActiveEffects.cs:3074 private void HandleActiveItemUsed(byte[] packet)`；**131**：`origin/main` 版同文件 `:2332` 同名函数。
- **131 实测前段**：`if (!sessionStarted || packet.Length < ActiveItemUseDatagramSize) return;` → `if (packet[7] != ProtocolRevision) { activeItemUseInvalid++; return; }` → 读 `itemId([8..11]) / ordinal([12..15]) / profile` → 客户端仅当 `packet[25] == (byte)mySlot` 才从 `activeItemPending` 移除请求，并 `LogBoth(... "result=" + packet[5] + " reason=" + packet[6])`。
- **结论**：131 的门禁是 **revision 相等 + 长度下限**；`result/reason` 只被记录；131 中不存在 `ActiveItemReasonDeferred/Indeterminate` 常量 → reason 6/7 在 131 **结构接受、语义无分支**。
- **长度/字节**：Build 在 132(`:2884-2900`) 与 131(`:2143-2159`) 逐字节相同（`[5]result [6]reason [7]revision [25]slot [8..11]itemId [12..15]ordinal [16..23]point`，`new byte[ActiveItemUseDatagramSize]`）→ **本族无新增字节**。
- **仍未逐行核**：131 该函数 `LogBoth` 之后的**应用/资源扣除**分支。

## 9.4 F：RecoveryState 真实数据流（`SharedPassiveDeserializePrefix` 不是恢复容器）
- **网络写/读门禁**：`src/EtgMultiplayerPickups.cs:450 packet[7] = ProtocolRevision;`（写）与 `:463 return packet.Length >= PickupSpawnLength && packet[7] == ProtocolRevision`（读，等值门禁）。
- **解码器**：`src/EtgMultiplayerPickupState.cs:153 private static PickupState DecodePickupState(byte[] packet, int offset, int length)`；tag 循环在其内部 `:188-210`（tag5 → `extra.Add(null)`，未知 tag → `return null`）。调用点：`src/EtgMultiplayerPickups.cs:475`、`src/EtgMultiplayerWorldLoot.cs:750`。
- **恢复容器（真正路径）**：`src/EtgMultiplayerRecoveryState.cs:173 item.state = DecodePickupState(encoded, 0, length);` → `:174 RequireRecovery(item.state != null && item.state.kind == kind, "Malformed recovery item.");` → 旧端遇 tag5 返回 `null` 后**硬失败**，不是静默丢弃。
- **版本与回退**：tag 循环内**无协议版本字节**；合法性靠 tag 白名单、`uses ∈ [0,1000000]`、`count ≤ 64`、子字段边界与 `stream.Position == stream.Length`（`:185-212`）。**无格式回退路径**。
- **方向性**：旧数据（tag 1..4）→ 新解码器可读；新数据（tag5）→ 旧解码器 `null` → 恢复容器硬失败（风险方向为**新写旧读**）。

## 9.5 G：`0x9E` 整包失败引真实循环；后缀字符列全
- **整包判非法位置**：`src/EtgMultiplayerCompanionsWire.cs:155 public static bool IsStateShape(byte[] data, byte revision)`：`:158 data.Length < StateHeader`、`:159 data[4] != MsgState || data[7] != revision`、`:161 data[6] > MaxRecords`、`:163 data[20]/[21] != 0`；随后 `int at = StateHeader;` 起**逐记录循环** `for (int i = 0; i < data[6]; i++) { ... if (!TryReadRecord(...)) ... }` → 任一记录失败即整包返回 false。
- **记录级（`TryReadRecord` `:76-133`）**：`:94 if (defLength < 4 || defLength > 4 + OrbitalVariantMax) return false;`；**后缀合法字符** `:96-101` orbital 逐字节 `if (v < 0x20 || v > 0x7E) return false;`（可打印 ASCII `0x20..0x7E`）；guid 分支 `:103-110` 同规则；`:113` 长度边界；`:119` `extra <= 0` 时无变体字符串。
- **131 对照**：`origin/main` `:83 if (defLength != 4) return false;`。
- **常量**：`StateHeader = 22`(:36)、`RecordHeaderSize = 10`(:39)、`MaxRecords = 20`(:43)、`OrbitalVariantMax = 8`(:54)；上界 `22 + 20×(10+40) = 1022 ≤ 1164`。

## 9.6 E：GoopWire 第 43 字节 form/source 位（131↔工作区互读边界）
- **132 定义**（`src/EtgMultiplayerGoopWire.cs`）：`:59 public const int OpCauseFormOffset = 43;`、`:56 CauseFormLegacy = 0x00`、`:57 CauseFormExact = 0xA5`、`:58 CauseFormSplashBit = 0x40`；`:48-51` 注释：第 43 字节 form 决定如何读 `cause`——legacy = 修复前发送端读作 `SourceCauseNone`；exact = 主机自己的 int32；splash 位可 OR 表示主机抑制本次 splash；其他格式按 legacy 读。
- **131（origin/main blob `30ba323d…`）**：grep `[42]|form|source|CauseForm|OpCauseFormOffset` **无命中**（`:47-79` 仅旧头字段表）→ 131 无 form 字节概念。
- **互读边界**：旧→新按 `:49-51` 明示 legacy 解释（已定义兼容）；新→旧为**静默误读**（第 43 字节被当普通数据），本轮未逐行核 131 `ValidateShape` 的 ops 分支，故不断言 131 是否另有拒绝。
- **网络外门**：`src/EtgMultiplayerTransportPolicy.cs:231 Row(0x48, Event, ReliableNoNagle, "MsgGoopOps")`、`:232 Row(0x49, Control, ReliableNoNagle, "MsgGoopRequest")`；`IsWorldPayload` 白名单含 `:91-93 0x4D/0x4E/0x4F`。

## 9.7 四类问题分离（不得互相代证）
| # | 问题 | 证据 | 判定 |
|---|---|---|---|
| 1 | 未发行 132 候选 | 工作区 `Revision = 132`(:501)，origin/main 仍 131 | 未提交/未发行/未原生接受；最新已接受 = V47/p131 |
| 2 | 网络拒绝混版 | G `:159`、F `Pickups.cs:463`、C 131 `packet[7] != ProtocolRevision` | 混版在门禁层被拒；C 因长度不变，门禁是 revision |
| 3 | 同版本 WIP 一致性 | 本轮多文件读前=读后哈希一致 | 编辑窗口一致性问题，非协议问题 |
| 4 | 旧持久化数据迁移 | `RecoveryState.cs:173-174`、`DecodePickupState` 无版本字节 | 风险在**新写旧读**，且**无回退路径** |

## 9.8 给 G 的统一候选依赖表（G 独占 Protocol，本文件不自定编号）
| 依赖方 | 依赖内容 | 阻塞条件 | 需要 G 做什么 |
|---|---|---|---|
| C（`0x5E`） | 同 revision 下 reason 6/7 语义 | 131 无该语义分支（仅记录） | 决定 reason 扩展是否并入统一候选及旧端降级口径 |
| F（tag5 + `Pickups.cs:463` 等值门禁） | 恢复数据迁移与 revision 门禁 | 新写旧读 → `Malformed recovery item.` | 决定 revision 推进与旧数据迁移策略 |
| E（`OpCauseFormOffset = 43`） | form/source 位互读 | 新写旧读静默误读 | 决定 form 位是否随统一候选发布 |
| 全体 | `Revision` 常量与包头/预算 | — | **只有 G 改 `src/EtgMultiplayerProtocol.cs`**；本文件不提议版本号 |

## 9.9 仍未证 / 边界
- **未运行任何编译、测试、混版会话**：以上全部为源码直读，不是实测。
- 131 `HandleActiveItemUsed` 的 `LogBoth` 之后分支、131 `GoopWire.ValidateShape` 的 ops 分支本轮未逐行核。
- F 恢复容器**写入侧**（谁写 tag5、外层 framing）本轮未逐行核；`RecoveryState.cs` 其余 `RequireRecovery` 断言未逐条列。
- 仅改本文件；未建 Temp、未删除、未部署、未提交/推送；不输出凭据或环境变量。