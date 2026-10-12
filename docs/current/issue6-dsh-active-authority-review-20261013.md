# #6 主动道具权威事件：客户端应答归属缺口（DSH 独占实现 · 2026-10-13）

本文件是 Task C4（Gitea #6）的中文证据：**一个**当前源码可证实的玩家可见缺口、先红后绿的
修复、以及本次**没有**覆盖的边界。范围只有主动道具的应答归属，不代表 #6 整组或其他机制已完成。

## 0 基线与身份

| 项 | 值 |
| --- | --- |
| 合法 Git 基线 | `2918355e9f88dc6aef10a6b336eba63c05481192`（HEAD 与 origin/main，未 reset/未 rebase） |
| 独占产品文件（改前） | `src/EtgMultiplayerActiveEffects.cs` = HEAD blob `3e25c6a4e6280f627ca3458c08cdae10008d2cde`，157,702 B，SHA256 `F7BB36199851E3897B46536BD668906BE802301228F5E130ECC6B7E18F436350` |
| 独占产品文件（改后） | 158,410 B，SHA256 `9AE0C91C19C5DB87BD6C70678E3C82D89821152500541B148DA55C973BEC21FF`（工作区 `M`，**未 commit/push**） |
| 新增夹具 | `tests/ActiveItemAuthorityTests.cs` 19,563 B，SHA256 `71711C2FE87EAAA45A82B015489BBDAF6CD1922603D4C5381C2F2B47BFDF44DC` |
| 新增运行器 | `tests/test_active_item_authority.ps1` 21,405 B，SHA256 `FEE093C78660762061C4658E176B5740FEB2500D17A7F58D6E9C4F4B3155C746` |
| 成员抽取器（只读复用） | `tools/extract_product_members.ps1` 3,174 B，SHA256 `19B871C33448336EBBE1D05AE3DEE399A7214452DBA4ADC85EB9688520872A16` |
| 编译器（输入身份之一） | `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` 2,569,832 B，SHA256 `46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00` |
| Shell | `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile` |

## 1 缺口：另一个玩家的应答会摘掉本进程尚未被应答的请求

**位置**：`src/EtgMultiplayerActiveEffects.cs` 的 `HandleActiveItemUsed`（改前 `:2332`）里那段
`if (IsClient)` 的 pending 摘除循环（改前 `:2343-2351`）：

```csharp
if (pending.itemId != itemId || pending.ordinal != ordinal) continue;   // 只比 (itemId, ordinal)
activeItemPending.RemoveAt(i);
```

**调用链**：`ActiveItemEscapePrefix` / `ActiveItemEscapeRopePrefix`（`:598`/`:696`）→ `SubmitActiveProfile`
（`:887`，`activeItemUseOrdinal++` `:899`，进 `activeItemPending`）→ `BuildActiveItemRequest`（`:1015`）→
主机 `HandleActiveItemUse`（`:1058`，watermark `:1072`/`:1241`）→ `SendActiveItemUsed`（`:2142`，
`:2160 BroadcastWorldPacket`，`:2154 packet[25] = (byte)slot`）→ **客户端** `HandleActiveItemUsed`
（`:2341-2351` 摘 pending）→ `TickActiveItemRequests`（`:1035`）不再重传。

**为什么这是真实缺口**：

1. 应答是**广播**的，产品自己的注释就写明了这一点，并写明了原因——"两个端的 ordinal 都能从 1 开始"
   （改前 `:2151-2153`）。因此 itemId 与 ordinal 的碰撞不是理论情形：两名玩家拿到同一件主动道具、
   各自第 N 次使用即可复现。
2. 摘除循环没有核对应答里的发起者字节 `packet[25]`。另一名玩家的应答会把本进程的 pending 提前摘掉，
   本进程于是**停止重传**——而重传正是产品为"请求丢失"设计的唯一恢复手段（改前 `:966-969`）。
3. 后果是玩家可见的：物品的原生消耗已经发生（本地 `DoEffect`/冷却已走），但权威世界里的效果
   **从未发生**，玩家的本地一半也不会应用。丢包场景下这本应被重传救回来。

## 2 红证据（改前，on 提交基线）

```
& <pwsh7> -NoProfile -File .\tests\test_active_item_authority.ps1 -ExpectRed
```
- 结果目录：`local\issue6-active-authority-20261013\active-authority-prefix-red-20261013-040327-426\`（16,338 B）
- `outcome=RED_CONFIRMED`、`SUMMARY checks=25 failures=7`、`cleanup=CLEANED`（删除 53,286 B）、`inputs.fence.stable=true`
- 输入身份与基线逐字符一致：产品 `F7BB3619…`（157,702 B = HEAD blob）
- 源码钉 `pins.clientRetiresOnlyOwnAnswers=false`（改前确实没有这条判据）
- 失败的 7 项（全部是"别人的应答不得动我的 pending"这一族，**行为失败，非编译失败**）：
  `other-slot-answer-keeps-this-pending`、`other-slot-answer-keeps-request-identity`、
  `other-slot-answer-keeps-retransmitting`、`other-slot-answer-does-not-touch-this-pendings-attempts`、
  `other-slot-rejection-keeps-pending`、`other-slot-rejection-keeps-retransmitting`、
  `other-slot-escape-answer-keeps-pending`
- 同一轮里"本槽位应答"与治疗语义各项**全绿**，说明红不是把老机制改坏，而是这一条归属判据缺失。

## 3 修复（最小，只此一处）

`src/EtgMultiplayerActiveEffects.cs`，`git diff --stat` = `1 file changed, 8 insertions(+)`
（7 行注释 + 1 行判据）：

```csharp
if (pending.itemId != itemId || pending.ordinal != ordinal) continue;
if (packet[25] != (byte)mySlot) continue;          // 新增（改后 :2354）
activeItemPending.RemoveAt(i);
```

语义：应答只在它把**本进程**写成激活发起者时，才允许摘掉本进程的 pending。`packet[25]` 是权威端
按自己对请求连接的视图写下的发起者槽位（`:2154`）；`mySlot` 是 `src/EtgMultiplayerMod.cs:535` 的
`private byte mySlot`。没有改动共享协议、Mod/World、Blank、反射、Goop、NPC、同伴、音频、恢复、
楼层/大厅或调度器。

## 4 绿证据与变异必杀

| 轮 | 命令 | 结果 | 目录 |
| --- | --- | --- | --- |
| 绿（含变异） | `-File .\tests\test_active_item_authority.ps1` | `checks=25 failures=0`、`PASS`、`CLEANED` 删除 92,553 B、`fence.stable=true`、13 项 pin 全绿 | `active-authority-current-20261013-040400-883`（23,384 B） |
| 回归重复轮 | `... -NoMutation -Label current-repeat` | `checks=25 failures=0`、`PASS`、`CLEANED` 删除 53,994 B；记录的三份输入 SHA256 与当前文件逐字符一致 | `active-authority-current-repeat-20261013-040455-253` |

**变异必杀**（同一轮内第二个构建）：把抽取出来的真实成员里 `packet[25] != (byte)mySlot` 替换为
`false` 后重新编译运行，必须**失败**——实测 `runExit=1`，失败的正是上面同一族 7 项。这说明断言绑在
产品成员本身，而不是绑在夹具上。

## 5 断言矩阵（25 项 = 6 组）

| 组 | 项数 | 断言内容 |
| --- | --- | --- |
| 归属摘除（本轮缺口） | 6 | 别的槽位/别的 itemId 的应答（含拒绝应答）不得摘本进程 pending、不得重置 attempts、必须继续重传 |
| 本槽位正控 | 3 | 本槽位应答恰好摘除一次、随后不再重传、记录含 `slot=N point=(x, y)` |
| 治疗语义回归 | 6 | 每个进程对自己身体按 (发起者槽位, ordinal) 恰好治疗一次、金额取道具自身字段、重复应答不重复治疗 |
| 本槽位治疗 | 2 | 自己发起的治疗同样只应用一次并摘 pending |
| 拒绝应答归属 | 4 | 别的槽位的拒绝不得停本进程重传；本槽位的拒绝必须停 |
| 逃生档案归属 | 4 | 别的槽位的逃生应答不得摘 pending、不得移动本地身体（世界半场 0 次、外部调用 1 次）；本槽位恰好世界半场 1 次 |

数据报是**产品自己构造**的：`SendActiveItemUsed` 生成 28 字节包，`HandleActiveItemUsed` 消费同一个包；
运行器另有源码钉把 fixture 的桩常量与产品常量逐项比对（`MsgActiveItemUse=0x5B`、`MsgActiveItemUsed=0x5E`、
`ActiveItemUseDatagramSize=28`、`ActiveItemProfileOffset=24`、`profileHeal=6`、`profileEscape=7`、
`resultExecuted=1`、`Magic=0x4D475445`、`ProtocolRevision=131` 且来自 `WireProtocol.Revision`）。

## 6 本次**没有**覆盖的边界（不得当作已验证）

1. 逃生/逃生绳的**世界半场**是夹具桩：它只保留"世界半场是发起者自己的行为、外来激活不得移动本进程身体"
   这一条规则；原生传送本身没有执行，也没有断言房间/相机/碰撞的最终结果。
2. 全程离线：**没有**启动 EtG/Unity/Wwise、**没有**执行任何原生 body、**没有**游戏内四端场景。
3. **没有**做整插件构建（不覆盖 `build/EtgMultiplayerMod.dll`、不部署）；被抽取成员单独用 csc 4.0 编译通过。
4. **没有**读原生 DLL 元数据 IL：本缺口不依赖原生语义。
5. **没有**真实网络丢包/重传注入：重传路径由真实 `TickActiveItemRequests` + 桩传输证明行为，不等于真机丢包实验。
6. 只覆盖了应答归属与治疗/逃生档案的客户端语义；其余档案（strike/control/shield/goop/summon/roomobject/
   corpseblast）本次没有新增断言。

## 7 相邻发现（本轮**未修**，记录待审）

主机在**重传应答**分支（`:1072-1083`，其中 `:1080` 就是那条"用同一个点回答"的调用）用请求包里的点回答"已执行"，
而 profile 7/9/10 的 `applied` 是主机自己解析出的落点（`:1683` 目的地房间 base、`:1789` 绳子目的地、
`:1758` 落格），不是请求点：

- 应答丢失后客户端重传时，它会把自己按**请求点**（逃生/绳子请求的是自己身上位置）应用，而主机世界半场
  已经把它传到了目的地 → 两端分叉，玩家所在房间与主机认知不一致。
- 同一分支把 `ordinal <= watermark` 一律当"已执行"，因此一个从未被主机执行过的 ordinal（丢包造成的
  空洞）也会被回答 `Executed`；客户端随后会本地应用那一半（治疗档案会白治一次）。
- 建议方向（需单独审）：主机按槽位保留最近若干次已接受应答（ordinal → applied/result），重传按 ordinal
  精确回放；从未执行过的 ordinal 不得回答 `Executed`。这与本次修好的归属判据是同一族问题，但改动涉及
  应答语义，本轮按边界不碰。

## 8 清理与容量

- 本轮三个构建根都在 `%TEMP%` 下以 `etgm-issue6-active-authority-<32hex>` 命名，**创建前**打印 planned 路径，
  `finally` 内按四项核验删除（绝对路径/父目录/名字格式 → 祖先与整棵子树无 reparse → 本轮无存活子进程且
  无进程命令行引用该根 → 逐文件独占句柄），任何一个不过即 `BLOCKED` 并以非 0 退出。实测三轮
  分别删除 53,286 / 92,553 / 53,994 B，复查 `%TEMP%\etgm-issue6-active-authority-*` 数量 = **0**。
- `local\issue6-active-authority-20261013\` 合计 **121,286 B / 32 文件 / 8 个目录**：canonical 证据为
  `prefix-red-20261013-040327-426`（红）、`current-20261013-040400-883`（绿+变异）、
  `current-repeat-20261013-040455-253`（回归）；其余 5 个是同一轮编译迭代的日志（每次失败/成功都留 result.json
  与 compile/run 日志）。本 Task 明确**禁止删除任何既有 local/Temp/build**，故全部原样登记、不删、不搬、
  不改名绕 schema 3，也不补录旧来源；本轮没有仓库内可再生生成物，故没有 schema 3 申报。

## 9 复现命令（逐条可跑）

```powershell
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
# 改前红（需要把 src\EtgMultiplayerActiveEffects.cs 复原到 HEAD blob 3e25c6a4… 才能重现）
& $pwsh -NoProfile -File .\tests\test_active_item_authority.ps1 -ExpectRed
# 绿 + 变异必杀
& $pwsh -NoProfile -File .\tests\test_active_item_authority.ps1
# 回归重复轮（单构建）
& $pwsh -NoProfile -File .\tests\test_active_item_authority.ps1 -NoMutation -Label current-repeat
```

`-ExpectRed` 要求：当前树编译通过、SUMMARY 恰好一条、退出码非 0、且失败清单包含那 4 个目标用例名；
否则运行器自己抛错——"编译失败/崩溃/没有 SUMMARY"都不算红证据。

## 10 状态

`#6` **未关闭**、整体 Goal 未关闭；未 commit、未 push、未部署；共享协议与 Mod/World/公共台账未改。
主审复核后按 `tools/sync_gitea.ps1` 精确路径提交。

以上 §0–§9 是 C4 轮的原文证据，**未改写**（C4 的 25 检查、红/绿/变异值与当时的文件身份保持原样）。
下面的 §11 起是 C5 返工，产品修复本身没有变化。

---

## 11 C5 返工：runner 五点加固 + 安全路径 + 真路径控制

### 11.1 身份（C5，当前工作区，未 commit）

| 项 | 值 |
| --- | --- |
| 合法基线 | `5acebfb8624139c151de01612154e43ca62c906c`（`refs #10` 提交之上；#19 已由主审提交为 `2918355`） |
| 产品文件 | 158,410 B / SHA256 `9AE0C91C19C5DB87BD6C70678E3C82D89821152500541B148DA55C973BEC21FF`（与 C4 同一份：8 行插入，未再改） |
| 夹具 | `tests/ActiveItemAuthorityTests.cs` 26,444 B / SHA256 `351F4356CE1BF8244FFA37A5E093F6A60227D18E59A9EDD63E4368E3377BFCFF` |
| 运行器 | `tests/test_active_item_authority.ps1` 40,479 B / SHA256 `B396435628E91D2799F4A3FB25CE3380C186F3CD8FFCF15AC6214BC7355BD296`（649 行，解析 0 错误） |
| 抽取器（只读） | `tools/extract_product_members.ps1` 3,174 B / `19B871C3…`（未改） |

### 11.2 runner 五点返工（逐条对照主审要求）

| # | 要求 | 实现 |
| --- | --- | --- |
| 1 | 子进程判据不能重复 #19 的 conhost 误判 | `finally` 不再要求"`ParentProcessId=$PID` 一律 0"。改为**创建任何东西之前**先取基线快照，逐进程记 `pid/name/creationUtc/imagePath/imageReadable/imageSha256/commandLineReadable/referencesRoot`；删除前重取并按 **pid+创建时间+镜像路径+镜像哈希**四项全等判定。不是基线身份的新进程、身份变了的旧 pid、任何命令行引用本轮 root 的进程，一律 BLOCKED 并逐条列出证据；**没有任何按名字豁免**。实测本机基线子进程数=0（记录在 `child-baseline.json`），门在"有基线子进程"的机器上同样成立 |
| 2 | scratch 生成前核绝对 Temp 直接新根 + 完整祖先 reparse；删除前也核 scratch 自身 | `Test-ScratchCreateGate`：`[IO.Path]::IsPathRooted`、父目录必须 `-ceq` Temp 根、名字必须匹配 `^etgm-issue6-active-authority-[0-9a-f]{32}$`、**路径必须不存在**、祖先链 reparse-free；创建前打印 planned 路径。删除前新增 `Assert-ScratchSelfIsPlainDirectory`（root 自身必须是目录且非 reparse），再核祖先链与整棵子树 |
| 3 | finally 里 `Get-FileHash` extractor 失败会跳过结果 | 身份（含抽取器、pwsh、Roslyn 依赖、csc、两源、夹具、本脚本）**一开始就采集并复用**；`finally` 里 fence / cleanup / 结果写入是三个各自 try 的独立保证，结果只用早先捕获的值组装；结果写失败单独记 `RESULT_UNWRITTEN` 并以非 0 退出。所有会跨 `finally` 用的变量在 try 之前初始化 |
| 4 | 绑定真实 extractor 依赖与实际 pwsh，所有源/runner/csc/依赖前后身份 | 输入清单加入 `[Diagnostics.Process]::GetCurrentProcess().MainModule.FileName`（实际跑的 pwsh）与抽取器真实加载的 Roslyn 依赖 `tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.dll`、`Microsoft.CodeAnalysis.CSharp.dll`；抽取后再记录 `[AppDomain]::CurrentDomain.GetAssemblies()` 中真正从该目录加载的程序集身份（`roslynUsed`）。任一身份不可读 → 记录 + 退出非 0 |
| 5 | 结果/Label/目录不得复用覆盖；清理失败或身份不可读非 0 | `-Label` 必须匹配 `^[a-z0-9][a-z0-9-]{0,31}$`；结果目录存在即 `OUTPUT_REUSE` 抛错（绝不 `-Force` 覆盖）；只有 `failure=null` ∧ `cleanup=CLEANED` ∧ 输入身份全部可读 ∧ fence 稳定 ∧ 结果已写入，才 `exit 0`；BLOCKED / SOURCE_DRIFT / INPUT_IDENTITY_UNREADABLE / RESULT_WRITE 全非 0 |

### 11.3 安全路径（`-SafetyPath`：不编译、不抽取，只证门）

命令（可反复跑，秒级）：

```powershell
& $pwsh -NoProfile -File .\tests\test_active_item_authority.ps1 -SafetyPath
```

实测：`outcome=SAFETY_PATH_OK cleanup=CLEANED deleted=9 cases=0 controls=10`，退出码 **0**，
结果 `local/issue6-active-authority-20261013/active-authority-safety-path-20261013-042611-750/result.json`
（16,959 B，SHA256 `F479576AEE28BFE5…`）。10 项控制全部用**真实对象**：

| 控制 | 真实证据 |
| --- | --- |
| 预创建门放行新根 | planned 路径不存在、直接子目录、祖先无 reparse |
| 复用门拒绝已存在路径 | 同一路径已建好 → `problems=already-exists` |
| self 门拒绝真实 junction 当 root | `mklink /J` 造的真实 junction → `SCRATCH_SELF: reparse point` |
| 子树扫描发现真实 junction | 同一 root 内 2 个真实 junction → 计数 2 |
| 删 junction 不动目标 | `rmdir` 后扫描 0、`payload/keep.txt` 仍在 |
| 真子进程被身份门拦下 | `Start-Process` 真 pwsh（pid 记录在案）→ `newOrChanged` 列出该 pid |
| 额外子进程结束后恢复放行 | kill 后重取快照 → `allowed=true` |
| 引用 root 的真子进程被拦下 | 命令行里带本轮 root 路径的真子进程 → `referencingRoot` 命中 |
| 已知 pid 身份变了要拦 | 快照副本改 `creationUtc`（记录级控制，不动磁盘）→ 该 pid 进 `newOrChanged` |
| 精确 root 清理 | 只删本轮 GUID root，删除前后字节 9→0 |

> 这些是**时点**检查，不是内核级穷举或完整 TOCTOU 证明：真正的排除手段是删除前对每个文件的排他句柄打开；结果里记了每项检查看到了什么。首次运行（`042129-089`）曾因"基线子进程为空时篡改控制取不到样本"而 FAILED，该失败**留在原处**并在 `042153-208` 之后修正为用真子进程快照做记录级控制。

### 11.4 真路径控制（夹具新增 23 检查，总数 25 → 48）

- `TestQueuePendingViaRealSend`：队列项是真实 `PendingActiveItemRequest`，首包由**真实 `SendActiveItemRequest`** 发出（包体=真实 `BuildActiveItemRequest`，attempts 与重试时刻也是产品的），随后跑**真实 `TickActiveItemRequests`**、真实答案处理与真实治疗去重。
- 新增三组：`real-send-*`（原请求丢失→真实 Tick 重传、字节一致、attempts+1、自己应答后不再发）、`foreign-answer-*` + `real-tick-still-retransmits-after-a-foreign-answer`（别槽同 itemId/ordinal 应答后仍重传）、`global-heal-*`（不同槽位同 ordinal 各自治疗一次、重复应答不再治、新 ordinal 再治、金额取道具自身、20 个不同激活不被 64 键上限误限）。
- **诚实边界（seam）**：`SubmitActiveProfile` 有 3 个同名重载，共享抽取器 `tools/extract_product_members.ps1:32` 对同名多节点直接抛错（"found 3"），所以夹具不能调用真实 submit 家族；seam 由夹具补 ordinal，首包/重传/应答/治疗全部走产品成员。要做到连 ordinal 都从真实 submit 出来，只有两条路：给抽取器加"按参数个数选重载"（改公共工具）或把产品里 5 参重载改名成唯一名（会连带改 3 处原生钩子调用点 + 2 处委托重载）——两条都超出"最小修复"合同，按规则**先 ask**，本轮不做。
- runner 新增源码钉：`fixtureDrivesRealSend`（夹具必须在 `TestQueuePendingViaRealSend` 里调真实 `SendActiveItemRequest(pending)`）、`fixtureDrivesRealTick`；绿轮额外要求 `clientRetiresOnlyOwnAnswers=true`，即"修复不在产品里就不算绿"。

### 11.5 三段实测（全部用最终版 runner，退出码为真实值）

| 段 | 命令 | 结果 |
| --- | --- | --- |
| 安全路径 | `-SafetyPath` | `SAFETY_PATH_OK`，10/10 控制，exit **0**，CLEANED 9 B |
| 正式红（真改前文件） | 先把 `src/EtgMultiplayerActiveEffects.cs` 临时还原成 HEAD blob `3e25c6a4…`（157,702 B / `F7BB3619…`）跑 `-ExpectRed`，`finally` 还原 | `RED_CONFIRMED`，`checks=48 failures=12`（含 5 个目标用例），exit **0**，CLEANED 56,870 B；还原后产品 = 158,410 B / `9AE0C91C…`（核对通过） |
| 正式绿 + 变异 | 默认（当前树 + 把判据换成 `false` 的变异构建） | 当前树 `checks=48 failures=0`，变异 `failures=12`（含同一批目标用例），exit **0**，CLEANED 99,721 B |

结果文件：红 `active-authority-prefix-red-20261013-042555-420`、绿 `active-authority-current-20261013-042533-590`、
安全路径 `active-authority-safety-path-20261013-042611-750`。

### 11.6 清理与容量

- 本轮每个构建根都在创建前打印 planned 路径，`finally` 按 §11.2 的门核验后同 pwsh 删除；复查
  `%TEMP%\etgm-issue6-active-authority-*` 数量 = **0**。C5 各轮删除 34,346 / 99,721 / 56,870 / 99,721 / 9 / 9 B。
- `local/issue6-active-authority-20261013/` 全部保留（本 Task 禁止删除既有 local/Temp/build）：C4 的 8 目录 + C5 新增
  安全路径 3 个、红 1 个、绿 2 个（其中 `042312-916` 抽取冲突、`042511-029` 变异轮夹具越界崩溃都作为失败记录保留）。
- 无仓库内可再生生成物，故无 schema 3 申报；未补录旧来源、未改名搬移。

## 12 profile 7/10 重传结果语义：真实红控与准确缓存设计（待实施，先 ask）

**现状**（`src/EtgMultiplayerActiveEffects.cs`，行号为当前 158,410 B 版本）：重传分支 `:1072-1083` 命中
`ordinal <= watermark` 时，用**请求包里的点**回 `SendActiveItemUsed(..., point, Executed, None)`；而真正执行时
profile 7 用的是 `ResolveRopeDestination`/目的地房间 base（`:1683` 一带）、profile 10 用绳子目的地（`:1789` 一带）、
profile 9 用落格（`:1758` 一带）。客户端 `HandleActiveItemUsed` 拿这个点去做应用，于是"请求点"和"已执行点"分叉。

**两个真实结果差异**：
1. 应答丢失后客户端重传 → 主机回放请求点 → 客户端按请求点应用，主机世界半场已按目的地执行 → 两端位置认知分叉。
2. `ordinal <= watermark` 里可能有主机**从未执行过**的 ordinal（丢包造成的空洞，比如主机只见过 ordinal 5 而 3 没有）
   → 也回 `Executed` → 客户端本地应用一半（治疗档案会白治一次）。

**设计（全部落在本模块内，不改公共协议）**：
- 主机按发起者槽位维护一个小环缓存 `acceptedResults[slot] = [(ordinal, profile, appliedPoint, result, reason)]`，容量按最近 8 次
  （或按 `ActiveItemMaxAttempts` 推导），插入点在"接受并执行完成"那一处（`:1241` 写 watermark 附近），记录**实际 applied 点**与 result/reason。
- 重传命中缓存 → 用缓存里的 applied 点与 result/reason 原样回放（字节级与首次应答一致）。
- 重传未命中缓存（从未执行过该 ordinal 或已被淘汰）→ 回 `Rejected`，并新增本模块内的 reason 常量
  `ActiveItemReasonNotExecuted`（reason 字节由本文件定义、只在该 answer 里消费；旧客户端只看 result 字节，故向后兼容）。
  客户端因此保留 pending 并在 give-up 前继续重传，而不是本地应用一半。
- **真实红控**（夹具侧，需给主机半场补原生桩：`Peer`/连接、`ResolveRopeDestination`、`GetNearestAvailableCell`、目的地房间）：
  主机收到 ordinal=1 的 profile 7 请求（请求点 A），桩解析出目的地 B → 断言主机应答携带 B；随后**重放同一 ordinal 的重传**
  → 断言应答仍携带 B（当前实现会回 A，红）；再对主机从未执行过的 ordinal（例如直接跳到 watermark 之后）断言
  result ≠ `Executed`（当前实现回 Executed，红）。
- 影响的文件只有 `src/EtgMultiplayerActiveEffects.cs` + `tests/ActiveItemAuthorityTests.cs` + 本 runner（都在本 Task 写权内），
  但夹具要新增主机半场桩，工作量与语义风险都不小；按主审"需变更更多文件先 ask"的口径，**本轮只交设计与红控方案，等指令再实施**。

## 13 C5 状态

- 已闭环：runner 五点返工 + 安全路径 10 控制 + 真路径控制（48 检查）+ 三段实测（红/绿/变异）+ 退出码与清理证据。
- 未做（等主审）：§12 的实施；把真实 `SubmitActiveProfile` 家族也纳入抽取（需改公共抽取器或产品重载改名）。
- `#6` 与 Goal 保持开放；未 commit/push；只改本 Task 写权内的四个文件。

---

## 14 C6：门禁"未知即拒"返工（主审纯内存探针两反例成立）

### 14.1 缺口与修复

主审用纯内存 AST 探针直接调 runner 原文 `Test-ChildGate`（runner SHA `B3964356…`）证明：**未知被当成了安全**。
根因在两处：`Get-ProcessSnapshot` 把命令行读取失败折成 `commandLineReadable=$false` 并把
`referencesRoot` 算成 `[bool](...)`（读不到 → `$false`）；`Test-ChildGate` 只做相等比较，于是"两个字段都不可读"
也被判成匹配 → `allowed=true`。

修复（`tests/test_active_item_authority.ps1`）：

- 新增 `Test-ChildRecord`：逐字段形状校验。`creationUtc` 必须是 ISO 前缀字符串、`imageReadable` 必须是显式
  `$true`、`imagePath` 必须非空、`imageSha256` 必须 64 位 hex、`commandLineReadable` 必须是显式 `$true`、
  `referencesRoot` 必须是 `[bool]`；记录自带 `readable=$false` 或 `problems` 非空也算未知。null、缺键、
  非布尔字符串一律进 `unknown`。
- `Test-ChildGate`：`unknown` / `referencingRoot` / `newOrChanged` 三者任一非空即 `allowed=false`；只有
  **记录完全已知 + 基线记录完全已知且显式 `referencesRoot=$false` + pid/创建时间/镜像路径/镜像哈希四项 `-ceq` 全等**
  才进 `matchedBaseline`。进程名字从不参与判定，也不为绿放过任何其它未知 child。
- 清障原因 `CLEANUP_CHILDREN` 现在把 `unknown` 逐条列出（pid/name/problems），不再只报新进程与引用者。

### 14.2 独立复核（我自己的内存探针，写入 0 文件）

按主审同样方式从 runner AST 取 `Test-ChildRecord`/`Test-ChildGate` 原文调用（不重新实现）：

| 输入 | 结果 |
| --- | --- |
| 主审反例 1：同 pid，creation/image/hash 不可读，`commandLineReadable=false` | `allowed=False unknown=1` ✅ 拒 |
| 主审反例 2：身份可读但 `commandLineReadable=false` | `allowed=False unknown=1` ✅ 拒 |
| `referencesRoot=$null`（哪怕自称 readable） | `allowed=False unknown=1` ✅ 拒 |
| 只给 `pid` 的缺字段记录 | `allowed=False unknown=1` ✅ 拒 |
| 正控：全可读 + 显式 `referencesRoot=$false` + 四项全等 | `allowed=True matched=1` ✅ 放行 |

### 14.3 残留计量与退出码

- `Get-TreeBytes` 改为返回 `{ok, bytes, error}`：不可读残留是 **UNKNOWN，不再是 0**。cleanup 删除前/删除后
  测量失败都 BLOCKED 并以非 0 退出；catch 里残留记 `afterBytes='UNKNOWN'` 与 `residue='unreadable: …'`。
- 退出决策抽成单一函数 `Get-RunExitDisposition(hasFailure, cleanupStatus, unreadableCount, fenceStable,
  resultWritten, safetyFailed)`：任一保证失败即 `exit=1`，运行器尾部与结果 JSON 的 `exitPolicy` 用同一个函数。
- safety path 新增 8 条该表控制：clean→0，failure / cleanup=BLOCKED / cleanup=NOT_CREATED / 身份不可读 /
  fence 漂移 / 结果未写 / safety 失败 → 全部 1 且原因正确。

### 14.4 safety path 控制数 10 → 25

新增 `unknown-gate-*` 7 条（正控 + 主审两反例 + 缺字段 + null 标志 + 非布尔标志 + 不可读基线授权者）
与 `exit-policy-*` 8 条；原有 7 条真实对象控制（真 junction、真子进程、真身份篡改等）保留。

### 14.5 共享输入漂移：协议号 131 → 132（如实 FAIL 后重新冻结）

C6 首次绿轮 **失败**并原样保留：`local/issue6-active-authority-20261013/active-authority-current-20261013-044615-812/`
`outcome=FAILED failure=WIRE_PIN: the fixture no longer describes the product wire: ProtocolRevision`。
原因不是我的改动：协调通知（2026-10-12 20:41）确认 **G 获准仅改 `src/EtgMultiplayerProtocol.cs` 的
`Revision` 131 → 132**（旧端会整包拒绝新同伴变体），该文件当前为 ` M`（`src/EtgMultiplayerMod.cs` 同，属 J 的预算 clock 写权）。
我的 pin 按"运行期读 `WireProtocol.Revision`、禁硬编码"的要求如实 FAIL，没有忽略漂移，也没有为绿重绑旧结果。
处置：把夹具桩 `ProtocolRevision` 重新冻结为 **132**（等于实际 `WireProtocol.Revision`），注释写明了这次漂移的原因；
C4/C5 的旧 p131 证据与完成记录原样留历史，**未做全仓数字替换**。若该值再动，pin 会继续 FAIL。

### 14.6 覆盖边界（本轮不夸）

- 产品文件**冻结未动**：`src/EtgMultiplayerActiveEffects.cs` = 158,410 B / `9AE0C91C…`（与 C4/C5 同一份）。
- `SubmitActiveProfile` 三个同名重载仍未抽取，夹具以 `TestQueuePendingViaRealSend` 供 ordinal：本回归覆盖真实首包、
  真实重传、真实答案与真实治疗，但**不覆盖该入口的 ordinal 分配与提交前校验**。结果 JSON 新增 `coverageGaps`
  如实写明。升级路径（主审已指明可行）：在本 runner 内用已加载 Roslyn 按精确签名/参数表取该方法原文并记录
  span 与输入 hash，之后才可把它称为真的 Submit 覆盖。
- profile 7/9/10 的主机重传响应点与"从未执行的 ordinal 不得假回 Executed"仍是下一产品目标（§12），未实施。

### 14.7 C6 实测（最终 runner / fixture，退出码为真实值）

| 段 | 命令 | 结果 |
| --- | --- | --- |
| 安全路径 | `-SafetyPath` | `SAFETY_PATH_OK`，**25/25** 控制，exit **0**，CLEANED 9 B，结果 `…safety-path-20261013-044546-573/result.json` 21,629 B / `ADC330E1…` |
| 正式绿 + 变异 | 默认 | 当前树 `checks=48 failures=0`，变异 `failures=12`（含同批目标用例），exit **0**，CLEANED 99,721 B，结果 `…current-20261013-044706-850/result.json` 20,734 B / `D76483F2…` |
| 正式红（真改前 blob `3e25c6a4…` / 157,702 B） | 临时还原后 `-ExpectRed`，finally 还原 | `RED_CONFIRMED`，`checks=48 failures=12`（含 5 个目标用例），exit **0**，CLEANED 56,870 B，结果 `…prefix-red-20261013-044720-974/result.json` 17,365 B / `CDEF1D88…`；还原后产品 = `9AE0C91C…`（核对通过） |

`%TEMP%\etgm-issue6-active-authority-*` 复查 = **0**；`local/issue6-active-authority-20261013/` 全部保留
（21 目录 / 75 文件 / 453,559 B），含上面的漂移失败记录，本 Task 未清扫任何旧 local/Temp/build。

### 14.8 C6 身份

| 项 | 值 |
| --- | --- |
| runner | `tests/test_active_item_authority.ps1` 55,456 B / SHA256 `34DFE0224BDEC7899846697F26F29B3A58D644CABB06DF9694D8AEC0BB424080`（解析 0 错误） |
| 夹具 | `tests/ActiveItemAuthorityTests.cs` 26,682 B / SHA256 `64E439334EBA05AF9E58BC2188EFCBA1252C2FE4A58B87DD189D4222690840DC`（仅协议号重新冻结） |
| 产品（冻结） | 158,410 B / `9AE0C91C19C5DB87BD6C70678E3C82D89821152500541B148DA55C973BEC21FF` |
| 基线 | `5acebfb8624139c151de01612154e43ca62c906c`（未 commit/push） |

## 15 C7：结果目录"拒复用"零写入 + CreateNew + 快照脱敏（只改 runner）

### 15.1 缺口与修复

- 旧 runner 开头 `if (Test-Path $out) { throw OUTPUT_REUSE }`，但 `finally` 里 `if (-not (Test-Path $out)) { New-Item … }`
  会**重建刚被拒绝的目录**，随后 `Set-Content result.json` 把旧回执覆盖掉——"拒绝复用"本身仍是一次写入。
  同一 `-Label` 的毫秒级目录名并发碰撞也会走到这条路径。
- 修复：`Write-NewTextFile`（`[IO.FileMode]::CreateNew` + `[IO.FileShare]::None` + `Flush($true)`）成为
  result / 输入身份 / 子进程基线 / 编译与运行日志的唯一写入方式；`New-RunResultDirectory` 先试首选路径，
  已存在或创建失败即 `refused=true`，**绝不进入、绝不重建**，证据改写进新的 GUID fallback（最多重试 5 次，
  仍失败才 throw `OUTPUT_REUSE`）；`finally` 不再重建任何被拒路径（仅当自身 owned 目录仍在时复用，否则新建
  `active-authority-emergency-…`）；result.json 新增 `output`{planned,dir,fallback,emergency,refused} 块。
- 快照脱敏：子进程记录不再落盘完整 `commandLine` 原文，只留 `commandLineReadable` + `commandLineLength` +
  `referencesRoot`，避免把无关设备/路径/口令意外写进证据；`pid` 必须是有效正整数（快照侧 `pid-invalid`、
  `Test-ChildRecord` 侧 `pid-not-a-positive-integer` 双向校验），未知一律仍拒。
- 控制专用参数 `-ResultPathOverride` / `-ResultBaseOverride`（默认空；正常轮不使用，取值记入 result）；
  带 override 的子 run 跳过"正常轮目录"控制且不再嵌套子 run，防递归。

### 15.2 主审独立回执（#6 comment331，2026-10-13）

| 段 | 结果文件 | 字节 / SHA256 | Temp |
| --- | --- | --- | --- |
| 普通轮 | `local/issue6-active-authority-20261013/active-authority-main-c7-current-20261013-054755-793-7ab041c2/result.json` | 21,217 B / `83B18A39D15A3B90BB8377C3AC427207E5FE592452F645FA1532B0398013C027` | 99,721 → 0 |
| 安全轮 | `local/issue6-active-authority-20261013/active-authority-main-c7-safety-20261013-054755-973-101400a1/result.json` | 24,170 B / `C76BE09258A3CE5907E5CD33A987BD20184CC6588D3DCD00E735C4ED4C00D78B` | 3,665 → 0 |

主审在冻结 runner `7EAE9F43…` 上独立复跑：当前 48/0、私有移除 owner 门禁变异 48/12（编译成功后精确行为失败）、
安全路径 31/31，两个主驱动均立即捕获并以真实 exit 0 传出，输入 fence 稳定；两精确 Temp 根回查不存在，
未清扫任何旧产物。

### 15.3 我方 C7 实测（退出码为真实值）

| 段 | 命令 | 结果 |
| --- | --- | --- |
| 安全路径 | `-SafetyPath -Label safety-path-c7` | `SAFETY_PATH_OK`，**31/31** 控制，exit **0**，CLEANED 3,665 → 0 B，`…active-authority-safety-path-c7-20261013-052218-490-dc9e1f0b/result.json` 24,169 B / `667C70656B91E8E2ECEDC7792BAB44A119D38CF12B6E919F8DA21EB63E33E70A` |
| 正式绿 + 变异 | 默认（`-Label main-c7-current`） | current `checks=48 failures=0`；变异 `checks=48 failures=12`（12 项精确行为失败），exit **0**，CLEANED 99,721 → 0 B，`…active-authority-main-c7-current-20261013-052251-306-f7e002b5/result.json` 21,217 B / `5A22F23EF96295EAE180E4BC18B5A1858CFCAF35A0BCE313C89EB414CE47300B` |

新增 6 项控制（安全路径 25 → 31）：`result-writes-are-createnew-and-never-overwrite`（sentinel 二次写必拒且哈希不变）、
`result-refusal-does-not-write-into-the-taken-root`（taken 根哈希/字节/文件数全不变）、
`result-refusal-falls-back-to-a-new-identity`、`result-refusal-is-a-failed-run`（exit=1 reason=failure）、
`result-normal-run-gets-a-fresh-owned-directory`、以及真实子 run 端到端负控
`result-refusal-end-to-end-keeps-the-taken-root-untouched`（childExit=1、taken 根字节/文件数不变、
refusal 记录指向 taken 根、fallback 目录内有自己的 result.json、exitPolicy=1）。

### 15.4 未覆盖边界（本轮不夸）

- `SubmitActiveProfile` 三个同名重载入口的 ordinal 分配仍未覆盖（同 §14.6），本轮只碰结果目录与快照字段。
- profile 7/9/10 的主机重传响应点、"从未执行的 ordinal 不得假回 Executed"仍未实施（§12），不得夹进本批。
- 未跑真实 Unity / 原生 body / 网络；并发同毫秒碰撞只用 `-ResultPathOverride` 子 run 复现，未做多机压力。
- 产品源与夹具本轮**一行未动**（哈希见 15.5）；C4/C5/C6 各段为历史原文，未改写。

### 15.5 C7 身份与状态

| 项 | 值 |
| --- | --- |
| runner（本轮唯一改动） | `tests/test_active_item_authority.ps1` 67,366 B / SHA256 `7EAE9F43F483F4E0905A43BBF8D1876E343AA34AA61883E04FF6342EA384B7F1`（1,000 行，解析 0 错误） |
| 产品（冻结候选） | `src/EtgMultiplayerActiveEffects.cs` 158,410 B / `9AE0C91C19C5DB87BD6C70678E3C82D89821152500541B148DA55C973BEC21FF` |
| 夹具（冻结） | `tests/ActiveItemAuthorityTests.cs` 26,682 B / `64E439334EBA05AF9E58BC2188EFCBA1252C2FE4A58B87DD189D4222690840DC` |
| 基线 | `5acebfb8624139c151de01612154e43ca62c906c`，未 commit / 未 push |

`local/issue6-active-authority-20261013/` 共 25 目录 / 93 文件 / 583,775 B，含 C7 两轮 (37,219 B + 29,389 B) 全保留；
`%TEMP%\etgm-issue6-active-authority-*` 复查 = 0；本 Task 未清扫任何旧 local/Temp/build；#6 与整目标保持 open。

## 16 C8：独立接受后的收口（两批回执区分、7 路径、边界）

### 16.1 主审两批回执（C6 旧批 / C7 当前批，两批都保留、不改写、不互相冒充）

| 批次 | 回执（均在 `local/issue6-active-authority-20261013/`） | 字节 / SHA256 | Temp |
| --- | --- | --- | --- |
| C6（旧批，主审对 C6 runner `34DFE022…`） | `active-authority-main-c6-current-20261013-050958-002/result.json` | 20,742 B / `B09F7AEC76F62145E53A66B650A46FFE95A61504B683A93FEE957B899421D14F` | 99,721 → 0 |
| C6（旧批） | `active-authority-main-c6-safety-20261013-050958-012/result.json` | 21,632 B / `F3EF3F2DF9CBA536D7A04335EBB872023C786991777028B38374912925641DC0` | 9 → 0 |
| C7（当前批，主审对冻结 runner `7EAE9F43…`） | `active-authority-main-c7-current-20261013-054755-793-7ab041c2/result.json` | 21,217 B / `83B18A39D15A3B90BB8377C3AC427207E5FE592452F645FA1532B0398013C027` | 99,721 → 0 |
| C7（当前批） | `active-authority-main-c7-safety-20261013-054755-973-101400a1/result.json` | 24,170 B / `C76BE09258A3CE5907E5CD33A987BD20184CC6588D3DCD00E735C4ED4C00D78B` | 3,665 → 0 |

两批都是主审在自己机器上的独立复跑：C6 批是 25 项安全控下的 `48/0` + 变异 `48/12`；
C7 批是 `7EAE9F43…` 上 `48/0` + 变异 `48/12` + 安全 `31/31`（新增"拒绝复用零写入"等 6 项控制），两轮真实 `exit 0`。
**本文件不改写 C6 记录**：C6 的 25/25 就是 25/25，不追认为 31。

### 16.2 本批 7 路径（主审 sync 前冻结；本文件自身哈希不写进本文件，避免哈希循环）

| # | 路径 | 字节 | SHA256 |
| --- | --- | --- | --- |
| 1 | `src/EtgMultiplayerActiveEffects.cs`（冻结产品候选） | 158,410 | `9AE0C91C19C5DB87BD6C70678E3C82D89821152500541B148DA55C973BEC21FF` |
| 2 | `tests/ActiveItemAuthorityTests.cs`（冻结夹具） | 26,682 | `64E439334EBA05AF9E58BC2188EFCBA1252C2FE4A58B87DD189D4222690840DC` |
| 3 | `tests/test_active_item_authority.ps1`（冻结 runner） | 67,366 | `7EAE9F43F483F4E0905A43BBF8D1876E343AA34AA61883E04FF6342EA384B7F1` |
| 4 | `docs/current/issue6-dsh-active-authority-review-20261013.md`（本文件） | 见 worker_done / 回执 | 不进本表（避免自引用） |
| 5 | `tools/sync_implementation_progress.json` | 257,941 | `5835A19F964F2D77C10FE89E9168E31B67CF6531EF0135DE116FF750F03A26EE` |
| 6 | `docs/current/PROJECT_STATUS.md` | 41,922 | `59674F354247806D583DF39C6BD335F2A6311B20372767897F1BD871B65E5BCE` |
| 7 | `docs/current/NEXT_GOAL.md` | 36,810 | `3DBAA7637B59D057CBD8236EF530E65FFD3E0242FF69FA2C527E13B52BC869ED` |

台账自证（在 HEAD `b23b663818a14e3a0ca98e343d09ff818cd50d40` 的 blob 上做）：新增子对象整块 3,583 B，
**剥掉它之后与 HEAD blob 逐字节相同**（`SequenceEqual` 通过、首差 −1，严格 `JsonDocument` 解析通过、无尾逗号）；
`authority-events` 的 `status` 仍 `partial-regression`、`remaining` 仍 3 条，未改原 `status`/`implemented`/`remaining` 与分母。
**C9 口径更正（只改字段名，不改结论）**：子对象 `cleanup` 的 `deletedFiles: 0` 改为 `oldFilesDeleted: 0`——该字段本意是
「**旧产物**删除数」，而本轮 Temp 确实删除了 99,721 B / 3,665 B 两份运行树，原字段名会被读成"总删除文件数为 0"；
不猜总删除文件数，也不新增/删除字段。`normalTempBefore/After = 99721 → 0`、`safetyTempBefore/After = 3665 → 0`、
`oldArtifactsUntouched = true` 与 §16.1、§15 的全部旧失败/验收结论**均未改变**。
两 current 只加本段 `#6（C）` 摘要与台账去向，`#7（I）`/`#12（D）` 既有同步状态原样保留、不抢其它模块。

### 16.3 边界（不得当作全 #6 完成）

- **31 项安全控是 runner 的契约控制**（结果目录不覆盖、子进程身份门、退出码策略），**不是产品机制计数**，
  更不能拿它当 #6 的完成度或"已验证的机制数"。
- 未覆盖：`SubmitActiveProfile` 三个同名重载入口的 ordinal 分配与提交前校验；profile 7/9/10 的主机重传响应点与
  「从未执行的 ordinal 不得假回 Executed」；真实 Unity / 游戏内 / Steam / 四端时序与丢包组合都未验证。
- 本轮只写 4 个核验路径 + 3 个共享文档/台账，**无新功能、无新测试、无任何删除、无临时脚本**；无部署、不 commit / 不 push。


