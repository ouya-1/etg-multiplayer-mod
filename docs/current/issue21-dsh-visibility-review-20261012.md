# Issue #21 房间可见性诊断：实现与验证证据

范围：`RoomProcessingEnterPrefix` 接线形态、scope 令牌语义、未知读数、
遮挡误判清除、诊断测试与爆炸半径核验。

基线 HEAD：`23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`（= origin/main）。

**这不是黑屏实机修复验收。** 黑屏根因仍未证实；本文件交付的是可验证的
诊断接线与离线正负控，不含任何 native visibility 强改、readiness 强制或传送杀敌。

---

## 1. 决定性结论：`__state` 通道按 DeclaringType 共享

Harmony 的 `__state` 不是「参数同类型即可」，而是按 patch 方法的
**声明类**共享。跨声明类时 postfix 收到的是 `null`。

这条不是从文档抄的，是本轮实测出来的。我先前的夹具把注入型 prefix 放在
`RoomVisibilityProbeTarget`，却去接产品留在 `EtgMultiplayerPlugin` 的
`RoomProcessingExitPostfix` / `RoomProcessingFinalizer`，于是 `scopeDepth`
毫无变化，一度被误读成「产品 handler 没执行」。

**那是夹具自己接线错误，不是产品缺陷。**

修正方式（本轮已落地）：注入 prefix 放进与产品 handler **同一个声明类**的
夹具专用 partial —— `tests/RoomVisibilityStubs.cs` 末尾的
`public partial class EtgMultiplayerPlugin`，其中：

| 成员 | 作用 |
|---|---|
| `internal static RoomProcessingScope FixtureInjectedState` | 夹具准备好的产品令牌 |
| `internal static void FixtureStatePrefix(out RoomProcessingScope __state)` | 同声明类注入 prefix |
| `internal static int FixturePrefixCalls` | 注入路径健康检查计数（非产品证据） |
| `internal static void FixtureStateObserver(RoomProcessingScope, PlayerController, bool)` | 同声明类观察者，用于划边界 |

该 partial **只存在于离线夹具编译单元**，不进入产品源码。

跨类负控 `C3`（默认关，`-CrossDeclaringTypeControl` 打开）把边界钉死：

```
ok C3. a cross-DeclaringType prefix does NOT deliver __state to the product
       postfix (scopeDepth held at 1->1); the channel is per DeclaringType
```

---

## 2. 硬验收：产品 handler 的执行痕迹

判据不是测试计数器，而是**产品自身的状态**：`RoomProcessingScope.Close()`
会 `Interlocked.Decrement(ref scopeDepth)`。scopeDepth 下降即产品 handler
真的执行过。

```
ok C1. the real product postfix closed the injected product token
       (scopeDepth 1->0) — execution trace read from product state
ok C1. that token was closed exactly once (a second Close returns false)
ok C2. with a PlayerController-taking target the real product postfix still
       closed the token (scopeDepth 1->0)
ok D1. the real product finalizer runs on the SUCCESS path and closed the token
       (scopeDepth 1->0)
```

`D1` 尤其关键：Harmony 的 finalizer **在成功路径上也会执行**，不是只管异常路径。

C-1 组把「产品方法体」与「Harmony 传参」彻底分开：直接反射调用
`RoomProcessingExitPostfix` / `RoomProcessingFinalizer`（完全不经 Harmony），
方法体自身照样关闭令牌，`__runOriginal=false` 时也照样关。

---

## 3. 纯 CLR 宿主限制：3 项，不计分

`hostLimited=3` 是**如实登记**，不是通过项：

```
HOST-LIMIT B1 (prefix only): executing the product handler needs Unity metadata
  resolution, which a plain CLR host cannot provide
  (TargetInvocationException <= SecurityException: ECall 方法必须打包到系统模块中。)
HOST-LIMIT B4 (all three): 同上
HOST-LIMIT B6 (product prefix, target takes PlayerController): 同上
```

根因定位（不是猜的，靠 B5 对照分离）：`src/EtgMultiplayerRooms.cs:15-18`
有四个静态只读句柄

```csharp
private static readonly MethodInfo NativeRoomEntered = AccessTools.Method(typeof(RoomHandler), "OnEntered");
private static readonly MethodInfo NativeRoomExited = AccessTools.Method(typeof(RoomHandler), "OnExited");
private static readonly FieldInfo NativeTimedWaves = AccessTools.Field(typeof(RoomHandler), "numberOfTimedWavesOnDeck");
private static readonly FieldInfo NativeRoomTriggerAreas = AccessTools.Field(typeof(RoomHandler), "eventTriggerAreas");
```

产品 prefix 方法体读静态门 `RoomVisibilityDiagEnabledStatic` → 触发
`EtgMultiplayerPlugin` 的 `.cctor` → 上述句柄解析 Unity 元数据 → 普通 CLR
宿主报 ECall。

对照 `B5`：形态完全相同但方法体为空的 `MinimalSameShapePrefix` **通过**，
形态本身没问题。所以这是宿主边界，不是产品在默认关时乱跑 Unity。

`B2/B3`（只装 postfix / 只装 finalizer）通过 —— 默认关时这两个 handler
按门条件直接返回，不触发 `.cctor`。

---

## 4. 产品侧接线证据（源码，非计数）

`src/EtgMultiplayerRooms.cs` 里调用 `Harmony.Patch` 的位置只有两处
（`:82` 与 `:107`），两者都在 `InstallNetworkRoomHooks` 内，传入的
`hooks.GetMethod(...)` 一律是**字符串字面量**方法名。测试实例化的是产品
handler 本身（同一个 `EtgMultiplayerPlugin` 类型），store/load 的是同一个
`scopeDepth` 静态字段，因此测试结论直接对应产品接线。

`I1` 断言 handler 查找使用
`BindingFlags 60 = Public|NonPublic|Static|Instance`：三个 handler 是
`internal static`，默认 `GetMethod(string)` 只匹配 public，会静默漏掉。
这正是 `m00565` 指出的实际 bug，修法已落地为
`RoomHookHandlerBinding`（`src/EtgMultiplayerRooms.cs:196-197`）。

---

## 5. 默认关与未知读数

**默认关**：`RoomProcessingEnterPrefix` 顶层为

```csharp
if (!RoomVisibilityDiagEnabledStatic) { __state = null; return; }
```

开关绑定 `Config.Bind("Debug", "RoomVisibilityDiagnostics", false, ...)`。
`A` 组用真实 IL + 反射交叉验证门在 handler 最前面，且 prefix 不改返回值、
postfix 委托、finalizer 不触碰 `__exception`（原异常对象不可被篡改）。

**未知读数（unknown 而非 false）**：`room==null`、玩家不存在、地牢数据缺失、
反射读取失败等情况一律输出 `na` / `unknown` 形态，不再把失败塌缩成 `false`。
`H` 组对四条读数路径做 IL 证据 + 纯托管可调用佐证。

**遮挡误判已拆除**：`dirty=false => converged` 的判词删除。`cellOcclusionDirty`
只表示 Pixelator 认为自己不必再迭代，不等于实测值已等于目标 —— 它至少有
四种互不可区分的成因（浮点严格相等命中、构造初值、override 强行置 0 后的
残留、chunk 复制路径新建格从未参与迭代）。

---

## 6. 复现

```
C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile ^
  -File tests\test_room_visibility_authority.ps1 -CrossDeclaringTypeControl
```

实测结果：

```
ROOM-VISIBILITY-DIAGNOSTICS checks=67 failures=0 hostLimited=3 harmonyInstalls=8 nativeUnityExecution=false deployed=false
ROOM-VISIBILITY-DIAGNOSTICS-PASS checks=67 failures=0 exitCode=0
ROOM-VISIBILITY-AUTHORITY checks=43 failures=0 nativeAssembly=e27c5245-924b-4031-bfbb-14aa632e24e2 nativeBodyReadOnly=true nativeUnityExecution=false
```

产物目录：`local/dsh-roomvis-20261013-011505`（走事前回执 runner，
`result.log` 含诊断与权威两轮完整输出）。

**依赖解析**：测试 exe 不再需要与 `0Harmony.dll` / `MonoMod.*` / `Mono.Cecil.dll`
同目录。解析器改在 `Main` 里注册 —— `Main` 自身不引用 `HarmonyLib` 类型，
因此它的 JIT 不会被解析顺序卡住；`Run` 才引用 Harmony，等它被 JIT 时解析器
已经就位。探测顺序 `managed -> core -> exe 所在目录`。

这样输出目录里**不再出现不可清理的 DLL 拷贝**（此前的做法在 `local/` 里
堆了一批 prune schema 3 白名单之外的 DLL）。

**边界**：不跑 Unity body、不跑 native body、不部署、不覆盖
`build/EtgMultiplayerMod.dll`、不跑共享 BuildOnly。

---

## 7. 未证实与未完成

- 主机黑屏**根因未证实**。本文件不主张任何 native visibility 因果。
- 私有完整产品编译曾在隔离掉并发工作者未完成改动
  （`src/EtgMultiplayerProjectileReflectionTransport.cs`、
  `src/EtgMultiplayerProjectileReflectionNative.cs`，二者带 `CS0052`/`CS0103`）
  后通过。该结果的身份是**隔离面**，不得对外称完整当前工作区构建通过。
- 旧的手写探针目录未删除、未补录，按 BLOCKED 登记（见下）。
- **本文件不是黑屏实机修复验收**，不关闭 #21，不提交、不推送。

---

## 8. 清理登记（2026-10-13 修订：本节旧版结论已被推翻）

> **修订说明（2026-10-13）**：本节初版把整批目录登记为 **BLOCKED**，理由是
> 「schema 3 不接受 `.json`、且不删目录，逐文件删会把目录剪残」。
> **这个理由是错的。** schema 3 本来就是**逐文件**执行，保留 JSON 身份/结果
> 与空目录完全正常；事前回执覆盖的 `.exe`/`.log`/工具生成 `.cs` 可以单独审其
> 真实用途后逐个删。旧结论保留在此仅作沿革记录，不作为处置依据。

### 8.1 实际执行结果（两个计划，均已 APPLIED）

| 计划 | 范围 | 目标 | 计划 SHA256 | 结果 |
|---|---|---|---|---|
| A | `012314` / `012344` / `012403` | 8 × `.exe` = 283648 B | `58B6457E79868C33092EFC88D4F5C220CE2863B65492B3EE013E36DDBA36C2D5` | **APPLIED**，8/8 `DELETED_VERIFIED` |
| B | `012421` / `012435` | 6 × `.exe` = 215040 B | `86C0DB25530AA6C6E41903B7DBD685281DFCD808DDAB84A73E5845D3BC303AAF` | **APPLIED**，6/6 `DELETED_VERIFIED` |

链路：`-ReviewManifest`（admission `REVIEW_ONLY`，8/8 `EVIDENCE_MATCHED_READ_ONLY`）
→ `prune-execution-review-v1` 逐文件用途审查 → `-PrepareManifest`
→ `-ApplyPlan <plan.json> -ApprovePlanSha256 <精确SHA> -ConfirmQuiescent`。
**没有补录、没有搬迁、没有换姿势重试**：每个目标都由它自己那轮的事前
`run-start.json` / 完成 `run-completed.json` 回执绑定；`inputs/` 必要输入与空目录原样保留。

本轮 6 个目录：**1862947 B → 1364259 B**（删 14 文件 / 498688 B）。

`-PrepareManifest` 首次调用抛 `SCHEMA_FIELDS`：这是**审查结构错误**
（把 admission 清单直接喂给执行入口，它要的是 `prune-execution-review-v1`），
**不是余额耗尽策略拒绝**，已就地定位修正。

### 8.2 结果/身份文件永不申报 `currentUse NONE`

`run-start.json`、`run-completed.json`（来源回执）、`source-manifest.json`（输入身份）、
`summary.json`（结果）**从不进入任何 `GeneratedNames` 声明、从不被标 `currentUse NONE`、
从不作为删除候选**。`inputs/` 同理。声明清单只写本轮真正可再审的产品生成物。

### 8.3 仍未清理项（如实 BLOCKED）

| 范围 | 文件数 | 字节 | 状态 | 原因 |
|---|---|---|---|---|
| `local/dsh-roomvis-20261013-011505` 及后续 PASS 轮次 | — | — | **保留** | 冻结证据，供独立复跑 |
| 其余旧 `local/dsh-roomvis-*` 目录 | — | — | **BLOCKED（部分）** | 部分旧目录含 76 个 `.dll`（移除依赖复制之前的轮次遗留）与 `-r` 复制的 Harmony 依赖链，`.dll` 不在 schema 3 白名单内；逐文件删只覆盖白名单内文件，`.dll` 残留如实记为 BLOCKED |
| `local/state-contract-20261013` | 37 | 1593813 | **BLOCKED** | 手写探针，含 `.dll`/`.csproj`/`apphost.exe`；禁止补录来源 |
| `local/host-check-20261013` | 18 | 1337002 | **BLOCKED** | 同上 |
| `local/scope-probe-20261013` | 2 | 19837 | **BLOCKED** | 手写探针，禁止补录 |
| `local/ilprobe-issue21-20261012` | 22 | 84446 | **BLOCKED** | 含原生/产品 IL `.txt` 转储，`.txt` 不在白名单，禁止补录 |

### 8.4 二进制与扩展名策略（本轮更正）

- runner 的 fixture 是 `-target:library`：**真实形态就是 `.dll`**，不再命名为
  `.exe`；JSON 证据就是 `.json`，不再命名为 `.log`。**清理白名单从不作为改名理由。**
- 编译产物不再改名：fixture 是 `-target:library`，落地就是
  **`RoomVisibilityFixture.dll`**，与两个测试宿主 `.exe` 一起落在**同一个本轮独占 GUID
  的 Temp 目录**，记账后一起受控清理；**既不留在 local 堆可再生库，也不改名**，
  更不动既有 local 库。
- Temp 目录**生成前**就核验：完整绝对路径链（一直到所在盘的根）不得含重解析点，
  且**新根一律拒绝已存在**（不用 `-Force` 盖过去）。
- 受控删除前的核验（任一不通过即记 `cleanup BLOCKED` 并**留下残留**，绝不硬删）：
  ① leaf 名必须匹配 `^etg-roomvis-[0-9a-f]{32}$`（只认本轮归属）；
  ② 解析后的绝对路径必须正好落在系统 Temp 根下、且不在仓库内；
  ③ 父级绝对路径链**到盘根**逐层不得含重解析点，目标自身也不得是重解析点，
     整棵子树同样不得含重解析点（防止 `-Recurse` 顺链接跑出去）；
  ④ **先按本轮实际子进程 PID 复核**（覆盖 Windows 目录下的 `csc.exe`——镜像路径扫描
     抓不到它），再按镜像路径兜底扫 Temp 内进程；
  ⑤ 用途核验：目录内只允许出现本轮显式生成的三个名字，混入陌生文件即拒绝。
  负控实测：外来 leaf、混入 `stranger.dll`、仓库内路径、空路径、活进程 PID 五种全部
  拒绝并保留残留；合法独占目录正常删除。
- 本轮实际子进程由 `Invoke-RecordedProcess` 同步记录：**PID / 起始 / 终态 / 退出码 /
  是否超时**（3 次 `csc.exe` + 2 个测试宿主），进 `source-manifest.json.fence.toolRuns`。
  此前 `childProcessIds` 只初始化从未赋值、也不扫 Windows 目录里的编译器，
  那种"child 核验"是站不住的，已换成真记录。
- 本地目录因此只保留：文本日志、JSON 身份/结果与必要输入快照。

### 8.7 活源绑定（快照之外）

`inputs/` 里的快照只证明"复制那一刻是什么"，**发现不了轮内活 `src/` 或 runner 被改**。
因此在快照绑定之外另记一组活路径（4 个受测源 + 3 个测试源 + 驱动脚本，共 8 件）：
事前 `manifest.live`、事后 `fence.liveAfter` 逐件对照；复制时还要求
**快照哈希 == 活源哈希**，复制前后的变化都拒绝。
`nativeAssembly` 不再留空字段，直接取身份清单里那条只读原生程序集记录的 SHA256。

### 8.8 main-v2 批：独立复跑回执与 Prepare 计划（2026-10-13）

**主审独立复跑**（同一 runner，未由 DSH 代跑）：
`ROOM-VISIBILITY-DIAGNOSTICS checks=86 failures=0 hostLimited=3 harmonyInstalls=8`、
`ROOM-VISIBILITY-AUTHORITY checks=43 failures=0`，范围不变（`hostLimited=3` 不计入覆盖）。
回执目录 `local/dsh-roomvis-20261013-main-v2-0d567cb3`，
`summary.json` 1126 B / `C1808EDC9226494D07924BB3CD34D339AB05961F6F6159B2D01D7B1423985B31`；
16 条身份 + 8 条活源前后一致；5 个子进程真 exit 且流已排空；Temp 三份二进制 108544 B → 0。

**冻结身份**：`tests/test_room_visibility_authority.ps1`
`01146675E2D401FFBAC61B9FB9E96B0FDAC162BB70336ADFEC594233EBAF2F70`（40543 B）。

**Prepare 计划（两阶段，未 Apply）**：

| 项 | 值 |
|---|---|
| 计划 | `local/prune-20261013-065305-883/plan.json`（7187 B） |
| 计划 SHA256 | `52720D5A7703BF7BBED439AEB920133E943EFB4D9FFC4C812EE32708C0E56E0F` |
| kind / count / logicalBytes | `PRUNE_LOCKED_FILES_V1` / 3 / **915** |
| status | `PREPARED_NOT_APPLIED`（Apply 未执行） |
| 来源入口 | `local/dsh-issue21-mainv2-review.json` `8FB8EFA5A97E7CEC166CF5B826B7DFD19C3248DFA32170E135C65ADF24A6A338` |
| 窄清单 | `local/dsh-issue21-mainv2-admission.json` `1AC0C1C09A3EE8948663C701790B09AFAADBB37E5DA6ABE7D055EC6F9760218D` |
| 事前回执 | `run-start.json` `30F690217DAFC85926D156B36C82AE0F511EA761178E49CBBB317BC22F4CDB6C` |
| 完成回执 | `run-completed.json` `F673F6E9D36738E9BF407E1140E6A05B661EB5EF498C27528C182BC23E4B168D` |

三个目标（全部来自该轮 `run-completed.json` 的 `recorded-generated-output-v1` 来源，`currentUse=NONE`、`producerStopped=true`、`regenerable=true`）：

| 目标 | 字节 | SHA256 | 用途判定 |
|---|---|---|---|
| `…-main-v2-0d567cb3/fixture-compile.log` | 911 | `66311D4F5FE6A09CEA0FF3E4B0C6A3D50D71EF0D2FCDEE578A338B04BA0E8F69` | 编译告警文本，完全可再生 |
| `…-main-v2-0d567cb3/test-compile.log` | 2 | `7EB70257593DA06F682A3DDDA54A9D260D4FC514F645237F5CA74B08F8DA61A6` | 编译器零输出，无信息 |
| `…-main-v2-0d567cb3/diag-compile.log` | 2 | `7EB70257593DA06F682A3DDDA54A9D260D4FC514F645237F5CA74B08F8DA61A6` | 编译器零输出，无信息 |

**未触及**：`result.log`、`summary.json`、`source-manifest.json`、`run-start.json`、`run-completed.json`、
`inputs/`、`native-*-il.txt`、旧 `maincheck` 批、旧批任何字节。`directories` 只作为祖先/文件 ID 绑定记录，
**本入口不删目录**；`processObservation.status = NO_VISIBLE_SELECTED_SCOPE_PROCESS`（`unknown=166`，
该字段仅为诊断，不代表静默窗口已清场）。

**待办（不在 DSH 授权内）**：Apply 需主审给出
`-ApplyPlan local/prune-20261013-065305-883/plan.json -ApprovePlanSha256 52720D5A… -ConfirmQuiescent`，
一次机会、不自动续删。

> **已被 §8.9 取代**：该 Apply **不执行**。§8.9 已把本批定为 **BLOCKED**——
> 首次 Prepare 的 `SELECTED_SCOPE_PROCESS_LIVE` 被拒条件**未真正解除**，
> 先用 `-File` 掩盖路径不构成 quiescent 证明。上面的计划与 SHA 仅作留存索引。

### 8.9 main-v2 三份 compile.log：**BLOCKED，不 Apply、不再 Prepare**

> 结论：**清理合规未获证**。本批三份日志一律保留，状态 **BLOCKED**，不放行删除。

**① 首次 Prepare 被拒的真实回执**

| 项 | 值 |
|---|---|
| 路径 | `local/prune-20261013-065221-457/result.json` |
| 字节 | 458 |
| SHA256 | `FF1E9FBB9C77235FE336ADBECF94834320CC6681B88C945CC95B6C94B34AD067` |
| 写入时刻 | 2026-10-13T06:52:22.2267806+08:00 |
| schema / status | `2` / **`BLOCKED`** |
| error | `SELECTED_SCOPE_PROCESS_LIVE: [{"pid":16436,"name":"node.exe"},{"pid":25208,"name":"pwsh.exe"}]` |

**② 首次命中的 PID 与终止证据**

| PID | 名称 | 创建时间 | 终止证据 |
|---|---|---|---|
| 16436 | `node.exe` | **UNKNOWN** | **UNKNOWN** —— 该 PID 现已不存在，事后无法取得创建/终止时刻；无独立捕获记录 |
| 25208 | `pwsh.exe` | **UNKNOWN** | **UNKNOWN** —— 同上 |

命中判据（`tools/prune_local_execution.ps1:123-136`）：遍历 `Win32_Process`，
若 `ExecutablePath + CommandLine` 文本**包含选中 scope 的绝对或仓库相对路径**即计入。

**③ 有效计划（未 Apply）**

| 项 | 值 |
|---|---|
| 计划 | `local/prune-20261013-065305-883/plan.json` 7187 B |
| 计划 SHA256 | `52720D5A7703BF7BBED439AEB920133E943EFB4D9FFC4C812EE32708C0E56E0F` |
| 计划回执 | `local/prune-20261013-065305-883/result.json` 703 B / `33D26FB2085922B75EC015D7125CE85BDA49CB1426C77CE53DFAC0307515D8AD` |
| 来源入口 | `local/dsh-issue21-mainv2-review.json` `8FB8EFA5A97E7CEC166CF5B826B7DFD19C3248DFA32170E135C65ADF24A6A338` |
| 窄清单 | `local/dsh-issue21-mainv2-admission.json` `1AC0C1C09A3EE8948663C701790B09AFAADBB37E5DA6ABE7D055EC6F9760218D` |

**④ 为什么第二次能出计划、且为什么这不算解除**

第二次把准备脚本落成临时 `.ps1` 再以 `-File` 调起，使**调用方**命令行不再出现 scope 字符串，
于是 `SELECTED_SCOPE_PROCESS_LIVE` 不再命中。但这**只改变了检测输入，没有改变被检测的状态**：

- 该门禁是**全机 `Win32_Process` 文本包含**判据，任何**第三方**进程（编辑器、终端、索引器、
  语言服务器、代理进程）只要命令行里出现该 scope 路径，都会再次命中；
- 首次命中者之一是 `node.exe`（并非本仓库进程），说明命中面**不限于 DSH 自己的调用链**；
- 因此"隐藏自己命令行里的路径"**不构成** quiescent 的证明，也不能替代原被拒条件的解除。

**⑤ 状态与后续**

| 目标 | 字节 | 状态 |
|---|---|---|
| `…-main-v2-0d567cb3/fixture-compile.log` | 911 | **BLOCKED（保留）** |
| `…-main-v2-0d567cb3/test-compile.log` | 2 | **BLOCKED（保留）** |
| `…-main-v2-0d567cb3/diag-compile.log` | 2 | **BLOCKED（保留）** |

不再 Prepare、不绕删、不补造回执、不换办法重试。`result.log`、JSON、`inputs/`、旧批未受影响。
独立的 `86/0 + 43/0` 正常回执不受本节影响；**清理合规需另证**。

### 8.6 finally 收尾保证（本轮加固）

- `tempRoot` / `tempRemoved` / `identityIntact` 等早失败变量在**任何可能抛出的步骤之前**
  定型，避免 finally 读到未定义变量。
- finally 里**不再使用 `Write-Error`**（`$ErrorActionPreference='Stop'` 下会立刻抛出，
  把 summary 与 `Complete-PruneOutputRun` 回执整段跳过）。所有问题进 `$problems` 表，
  逐个受控收集。
- `$outcome` 在**身份复验、Temp 记账、受控删除、fence 写入全部完成之后**才结算；
  `tempRemoved -ne $true`、源漂移、身份不可读、`cleanup BLOCKED`、结果写失败
  **全部导致 `outcome=FAIL` 且出口码非 0**，并如实留下残留与字节数。
- `summary.json` 写失败本身也算失败：会改写结论并补写一次，两次都失败则记入 `problems`。
- 出口处 `problems.Count > 0` 时抛出逐条清单，不再只报一句笼统失败。

### 8.5 身份前后 fence

`source-manifest.json.fence` 同时留有：`identityBefore`（事前 16 件：7 个被测源快照 +
驱动脚本 + `csc.exe` + 5 个 `-r` 引用 + 回执写入器 + 只读原生程序集）、
`identityAfter`（轮内逐件重算）、`identityIntact`、`declaredBeforeAbsent`、
`after`（本轮落盘实物）、`tempBinaries`、`tempRemoved`。
任一件在轮内被改动 → `identityIntact=false` 且本轮不计通过。

---

## 9. 诊断可信度四面修正（2026-10-13）

### 9.1 记录失败可传播进原生 prefix —— 已隔离 + 可注入负控

**病灶**：`KeepOccupiedRoomVisible` / `RemoteRoomOccupancyPostfix` 直接调用
`RecordRoomVisibility`，而后者做 `List.RemoveAt`/`Add` 会分配、会抛。
诊断开启时该异常会顺着 Harmony prefix 传播回原生调用，改变原返回值/原异常语义。

**修复**（`src/EtgMultiplayerRoomVisibilityDiagnostics.cs`）：
- `RecordRoomVisibility` 的环形缓冲操作整块进入 `try/catch`。
- 新增唯一发射出口 `TryRecordRoomVisibility(plugin, axis, detail)`，自身再包一层。
- 新增可注入接缝 `internal static Action RoomVisibilityRecordFault`（产品运行时恒 `null`）。
- `src/EtgMultiplayerRooms.cs` 新增守卫方法 `NoteVisibilitySuppressed(...)`，
  把「计数 + 记录」整块包住；原生 prefix 只调这一个方法。

**验证（真调产品方法，不是只查 catch 存在）**：

| 检查 | 结论 |
|---|---|
| J2 注入必抛的记录失败后真调 `RemoteRoomOccupancyPostfix` | 无异常逃出；`__result` 仍为 `true`（原返回值不变） |
| J2 同一调用下环形缓冲 `ring=0` | 证明注入的失败**确实打到了**记录路径，不是空跑 |
| J3 清掉接缝后同一条路径 | `__result` 同样为 `true`，且 `ring=1`（阳性对照：记录真的写入） |
| J4 注入失败后真调 `NoteVisibilitySuppressed` | 无异常逃出；`roomVisSuppressedOnPlayerExit` 仍 `+1`（计数先于记录） |
| J5 结构 | `KeepOccupiedRoomVisible` **零个 catch/filter 子句**（只有 1 个 foreach 枚举器 finally），
原生 prefix 的返回路径不可能被诊断捕获；`try/catch` 在 `NoteVisibilitySuppressed` 内 |

### 9.2 同一 handler 装在两个目标上，语义不能混为一谈

**病灶**：`KeepOccupiedRoomVisible` 同时装在 `PlayerExit` 与 `OnBecameInvisible`
（`src/EtgMultiplayerRooms.cs:77-78`）。旧注释把每次 `return false` 都说成
「native 本会把房间标成 VISITED」——但 `PlayerExit` 本身**不是 visibility setter**。

**修复**：prefix 增加 `MethodBase __originalMethod` 注入，按真实目标分开计数：
`roomVisSuppressedOnPlayerExit` / `roomVisSuppressedOnInvisible` / `roomVisSuppressedUnknownTarget`，
日志输出 `on=<真实方法名>`。措辞改为「本 prefix 拦下了这次原生调用」。

### 9.3 假计数：`shows=0` 不是观测

**病灶**：`roomVisSeenPrefixObserved` 只被声明/输出/清零，**从未递增**，
`shows=0` 是把"没接线"冒充成"观测到 0 次"；`hides` 也只计被拦下的那次。

**修复**：删除未接线的字段，计数器改名到真实事件：
`suppressed[PlayerExit=.. OnBecameInvisible=.. unknownTarget=..]` + `occupancyForced=..`。
字段名即语义，没接线的一律不声明。

### 9.4 安装证据必须核精确身份

**病灶**：`LogRoomHookInstalled` 只按 `patchMethod.Name == handlerName` 匹配，
同名他者也会被计成"自己的安装证据"。

**修复**：新增 `IsSameHandler(a, b)`，要求 `DeclaringType == EtgMultiplayerPlugin`
且 `MetadataToken` 相等且参数类型逐个相等；同时校验 `patch.owner == harmony.Id`。
日志区分 `exact=` / `foreignSameName=` / `foreignOwner=`。

### 9.5 语义降级（超出代码所证的语句一律删除）

- 头部历史注释与「四个真实分支 / 遮挡已收敛 / 默认关整条无 Unity 依赖」等
  断言已删除或移入本文件；代码里只留短注释。
- **prefix 只表示观察点被执行**，不表示原生方法体一定跑 —— 那要看 `__runOriginal`。
- `PlayerEnterTransitionPrefix` / `PlayerExitTransitionPrefix` 增加 `bool __runOriginal` 注入。
- `NoteRoomTransition` 的 `caller=` 改为 `scopeContext=inside-handle-room-processing|outside`
  —— scope 深度**只是上下文，不是直接调用者的证明**。
- 原可见性逻辑一字未改。

### 9.6 复现（一条命令）

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' `
  -NoProfile -File tests\test_room_visibility_authority.ps1
```

结果（`local/dsh-roomvis-20261013-012453`）：

```
ROOM-VISIBILITY-DIAGNOSTICS checks=86 failures=0 hostLimited=3 harmonyInstalls=8 nativeUnityExecution=false deployed=false
ROOM-VISIBILITY-AUTHORITY   checks=43 failures=0 nativeAssembly=e27c5245-924b-4031-bfbb-14aa632e24e2
                            productAssembly=b4ab1997-b9ed-44f7-93b3-f40a16da4cb6
                            nativeBodyReadOnly=true nativeUnityExecution=false
```

### 9.7 私有全量产品编译

`build/issue21-dsh-20261013-isolated`：EXIT=0，
SHA256 `84B72FC01ED5D7F39E1477A17A06AB2B8C030F13E3DE5060746DD71113CDB4B6`，3813888 字节。

**身份必须记为"隔离面"**：`EtgMultiplayerProjectileReflectionCallers.cs` /
`Native.cs` / `Transport.cs` 三个文件被**其他 worker** 的未完成改动占据
（`CS0246 ClientReflectionPending` / `CS0052` / `CS0103` 成对缺失），
不在本次独占范围内，我未修改；隔离面用这三个文件的 HEAD 版本替换后编译通过。
**不得对外称"完整当前工作区构建通过"。**

---

## 10. 最终路径 / SHA256 清单（#21 DSH 面，2026-10-13）

本节是本次交付的**唯一权威索引**。凡未列出的路径，都不属于本任务交付面。

### 10.1 冻结点（本轮不再改动）

| 角色 | 路径 | 字节 | SHA256 |
|---|---|---|---|
| runner | `tests/test_room_visibility_authority.ps1` | 40543 | `01146675E2D401FFBAC61B9FB9E96B0FDAC162BB70336ADFEC594233EBAF2F70` |
| 诊断测试 | `tests/RoomVisibilityDiagnosticsTests.cs` | 53181 | `0E1842FE7C78A142307F6AD4D4AEF59C232C5B50C39E4506DB1472D52449183A` |
| 权威测试 | `tests/RoomVisibilityAuthorityTests.cs` | 25066 | `AB4E8B39C9A2648A9F410961E4AFC89CC070150F94A7264CC67114B8BA89BEAF` |
| 产品诊断 partial | `src/EtgMultiplayerRoomVisibilityDiagnostics.cs` | 24536 | （见该轮 `inputs/` 快照，未再改动） |

产品源码（`src/`）与 runner **自冻结点起未再改动**；本节之后不再有代码编辑。

### 10.2 正常回执（主审独立复跑）

| 项 | 值 |
|---|---|
| 目录 | `local/dsh-roomvis-20261013-main-v2-0d567cb3` |
| `summary.json` | 1126 B / `C1808EDC9226494D07924BB3CD34D339AB05961F6F6159B2D01D7B1423985B31` |
| 结论 | `ROOM-VISIBILITY-DIAGNOSTICS checks=86 failures=0`、`ROOM-VISIBILITY-AUTHORITY checks=43 failures=0`、`hostLimited=3`（**不计入覆盖**）、Temp 三份二进制 108544 B → 0、16 身份 + 8 活源前后一致 |
| 外部登记 | Gitea #21 comment 340（主审记录） |

### 10.3 清理台账

| 批次 | 计划 / 回执 | SHA256 | 状态 |
|---|---|---|---|
| main-v2 三份 compile.log | `local/prune-20261013-065305-883/plan.json` | `52720D5A7703BF7BBED439AEB920133E943EFB4D9FFC4C812EE32708C0E56E0F` | **BLOCKED，未 Apply** |
| 首次 Prepare 被拒 | `local/prune-20261013-065221-457/result.json` | `FF1E9FBB9C77235FE336ADBECF94834320CC6681B88C945CC95B6C94B34AD067` | 失败回执，原样保留 |
| 命中 PID | 16436 `node.exe` / 25208 `pwsh.exe` | — | 身份与终止时刻 **UNKNOWN**（原样，不倒填） |

`915 B` 目标三份日志保留；不再 Prepare、不 Apply、不绕删。

### 10.4 外部身份（**主审报告转录，非 DSH 产出，不作背书**）

| 项 | 值 | 说明 |
|---|---|---|
| 共享 build 候选 | `build/EtgMultiplayerMod.dll` 3869184 B / `45B9E65344C90016B56CFCECCC111D36BC3C4AB0A6F8070FB8C7209AB613A837`，mtime `2026-10-12T23:06:00Z` | **远端共享工作区 build**，含 Mod `E2B54D89…` / Rooms `98725AD7…` / Diagnostics `EAC84C74…` 及 J 的时钟改动。**来源未知，不倒填为 DSH 产物** |
| 正式插件 | `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293` | V47 之后最近原生接受；与上面**不是同一件**，勿混用 |
| 主审私有全量编译 | DLL `90774D96…` | 外部登记 Gitea #4 comment 346 |

**这三者互不等价**：共享 build 是共享工作区当前字节，正式插件是已接受检查点，
主审私有编译是主审自己那一次的产物。任何一处都**不构成**本任务的编译身份。

### 10.5 明确未覆盖（本任务不给结论）

1. **真实黑屏根因未证实** —— 全链路未产出因果证明，不关闭 #21。
2. **`hostLimited=3`** 是宿主限制，**不计入覆盖**，也不代表产品行为已验证。
3. **产品行为修复未做** —— 未改 native visibility、未强制 readiness、未传送/杀敌。
4. **未部署、未启动 EtG、未跑 Unity body、未覆盖 `build/EtgMultiplayerMod.dll` 与 BepInEx 正式 DLL。**
5. **Mod 侧同时存在 J 的时钟改动** —— 整文件同步须联合审核后进行，**DSH 不自行提交**。
6. **历史失败与旧批不改写**：上一轮对 `prune_local_admission.ps1` 键数的误判、
   以及 `SELECTED_SCOPE_PROCESS_LIVE` 的"用 `-File` 绕过"仅改变检测输入、
   **不构成 quiescent 证明** —— 均按原样留在 §8.8 / §8.9，不回填、不粉饰。
7. **共享 `docs/current` 状态文档与台账未改** —— 本轮只动本文件。

### 10.6 复跑一条命令

```
& C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe `
  -NoProfile -File tests\test_room_visibility_authority.ps1
```

期望：`checks=86 failures=0 hostLimited=3` + `checks=43 failures=0`，退出码 0，
新证据目录 `local/dsh-roomvis-<日期>-<时刻>`，且该目录内**零 `.dll` / 零 `.exe`**
（编译产物落在本轮独占 Temp 夹具，记账后由 runner 自行清除）。

---

## 11. 提交准备：精确路径 / SHA256 与归属划分（2026-10-13）

### 11.1 外部验收来源（转录，非 DSH 产出）

| 来源 | 内容 | 登记 |
|---|---|---|
| 主审正常回执 | `86/0 + 43/0`、`hostLimited=3`、Temp 3 份二进制 108032 B → 0 | Gitea #21 **comment 340** |
| 主审私有全量编译 | 当前共享源整树编译 DLL `90774D96…` | Gitea #4 **comment 346** |

**这两条是主审侧的独立结果，DSH 只做索引登记，不背书、不改写、不据此宣称黑屏根因。**

### 11.2 本轮 DSH 应提交的精确路径与 SHA256

以下 6 个文件**全部为新增（`??`）**，归属 DSH #21 面，可直接进入提审路径：

| 路径 | 字节 | SHA256 |
|---|---|---|
| `src/EtgMultiplayerRoomVisibilityDiagnostics.cs` | 24536 | `EAC84C746229BA85DC8BD6A7570E3312925A542E12A409852C01C2942386F51C` |
| `tests/RoomVisibilityAuthorityTests.cs` | 25066 | `AB4E8B39C9A2648A9F410961E4AFC89CC070150F94A7264CC67114B8BA89BEAF` |
| `tests/RoomVisibilityStubs.cs` | 12144 | `C10ED4BA3284187CE4B414D433886455A199164AD7910298251D82CC4682EEDD` |
| `tests/RoomVisibilityDiagnosticsTests.cs` | 53181 | `0E1842FE7C78A142307F6AD4D4AEF59C232C5B50C39E4506DB1472D52449183A` |
| `tests/test_room_visibility_authority.ps1` | 40543 | `01146675E2D401FFBAC61B9FB9E96B0FDAC162BB70336ADFEC594233EBAF2F70` |
| `docs/current/issue21-dsh-visibility-review-20261012.md` | 31819 | `320F7688C048EE5D88A9B64FDD1B65932F6185297E8E2B247BC12FAB93572194` |

> `docs/` 那一份的 SHA 是**本节写入前**的值；本节追加后该文件自身哈希会变，
> 提审时以 `git hash-object` / 现场 `Get-FileHash` 重算为准。

**`git status` 里其余全部 `M` / `??` 条目均不属于本任务交付面**，一个字都不许顺手带上。

### 11.3 归属必须分开（不得混算）

| 归属 | 路径 | 身份 | 处置 |
|---|---|---|---|
| **用户既有 WIP** | `src/EtgMultiplayerRoomPresentation.cs` | 28665 B / `E59E9F7D213A3DF8A584C441DF74EC10377549088B4BCEAAB56C515F879CAD8C` | `ETGM-DEBUG-BLACK` 用户自己的未提交诊断。**DSH 新增的 RoomVisibility 诊断与它无关**，两者不得互相顶替或合并声明 |
| **DSH 独占范围** | `src/EtgMultiplayerRooms.cs` | `M` | 本轮改动集中在此文件的 hook 安装/计数/读回身份；**提交前需 diff 复核只含 #21 面** |
| **共享，须联合审核** | `src/EtgMultiplayerMod.cs` | 448488 B / `E2B54D89466621D26B7E319D9533B2AD5A875343B3E08058D35AD1EF1D1BECC2` | 含 DSH **仅两处**接线（`InitRoomVisibilityDiagnostics()` / `TickRoomVisibilityDiagnostic()`），**同时含 J 的预算时钟改动** → 整文件须与主审联合审核后再同步，**DSH 不自行提交** |

### 11.4 两个 DLL 身份必须分开，且黑屏根因**未证**

| 身份 | 值 | 含义 |
|---|---|---|
| 正式插件 | `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293` | V47 之后最近原生接受 |
| 共享 build 当前字节 | `45B9E65344C90016B56CFCECCC111D36BC3C4AB0A6F8070FB8C7209AB613A837`（3869184 B，mtime `2026-10-12T23:06:00Z`） | 共享工作区产物，来源未明 |

**二者不是同一件**。本任务既未证明、也不声称**真实的黑屏根因**；
交付的是可验证诊断与经过正负控的验证面，因果结论**空缺**。

### 11.5 915 B 清理计划：维持 BLOCKED

`local/prune-20261013-065305-883/plan.json`
（`52720D5A7703BF7BBED439AEB920133E943EFB4D9FFC4C812EE32708C0E56E0F`）
与首次被拒回执 `FF1E9FBB…` **原样保留**：
**不 Apply、不再 Prepare、不删除、不补录、不换姿势绕删。**
`node.exe 16436` / `pwsh.exe 25208` 的创建与终止时刻仍为 **UNKNOWN**，
**不得推断、不得倒填**。

### 11.6 本轮未做

不新增测试、不删除任何文件、不改共享 `docs/current` 状态文档与台账
（音频面正独占）。本文件是**本轮唯一被修改的路径**。
