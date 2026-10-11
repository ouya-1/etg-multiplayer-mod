# post-batch-plan.md（批后收尾 5 件——可直接套用的变更计划）

> 本文件为**只读调研产物**：未改任何仓库文件、未 build、未跑任何 runner/游戏。所有 `文件:行号` 均为现场 `grep`/`read` 复核（`.codegraph` 索引已过期，未采信）。
> 交付方式说明：本 Agent 工具集无写文件能力，以下全文即 `local://post-batch-plan.md` 的应落盘内容。

---

## 1. `[diag]` 增补 `DescribeShrines()` / `DescribeHeartStorage()`

**1.1 现场定位（`[diag]` 是谁、什么周期、开关是什么）**

- 传播者：`src/EtgMultiplayerMod.cs:5313` `private void TickLog(float dt)`（partial `EtgMultiplayerPlugin`）。
- 周期：`src/EtgMultiplayerMod.cs:5315-5317`
  ```csharp
            logAccumulator -= dt;
            if (logAccumulator > 0f) return;
            logAccumulator = cfgLogInterval.Value;
  ```
- 开关：**没有开关**（常开），只有间隔配置 —— `src/EtgMultiplayerMod.cs:259` `private ConfigEntry<float> cfgLogInterval;`，绑定在 `src/EtgMultiplayerMod.cs:730-731`：
  ```csharp
            cfgLogInterval = Config.Bind("Debug", "LogInterval", 5f,
                "Seconds between diagnostic log lines.");
  ```
  ⇒ 默认 **5s 一行**，cfg 键 `[Debug] LogInterval`。
- 触发链：主 tick → `src/EtgMultiplayerMod.cs:1287-1288`
  ```csharp
            ProfileFrame(Time.realtimeSinceStartup - profileFrameStart);
            TickLog(dt);
  ```
- 落盘：行尾 `LogBoth(sb.ToString())` → `src/EtgMultiplayerMod.cs:975-978` `Log.LogInfo(msg)`（进 BepInEx 日志 / 各端 `player.log`）。

**1.2 两个方法确实存在（签名/接收者/返回）**

| 方法 | 定义 | 类/接收者 | 签名 | 形态 | 现有调用点 |
|---|---|---|---|---|---|
| `DescribeShrines()` | `src/EtgMultiplayerShrines.cs:1325` | `public partial class EtgMultiplayerPlugin`（同文件 `:76`）⇒ `this` | `private string DescribeShrines()` | **返回 string**（末尾 `return sb.ToString();`） | **全仓 0 处**（只有 `:73-74` 注释提及） |
| `DescribeHeartStorage()` | `src/EtgMultiplayerHeartStorage.cs:511` | 同一 partial 类 ⇒ `this` | `private string DescribeHeartStorage()` | **返回 string** | 3 处，全部事件触发：`:321`、`:448`、`:481` |

`DescribeHeartStorage` 的现有调用形态（`src/EtgMultiplayerHeartStorage.cs:320-321`）：
```csharp
            LogBoth("Heart storage state rev=" + revision + " full=" + (full ? 1 : 0)
                + " | " + DescribeHeartStorage());
```

**1.3 插入点前后各 3 行原文 + 要加的行**

`src/EtgMultiplayerMod.cs:5485-5490`（逐字）：
```csharp
5485            sb.Append(", rx=" + packetsIn + "(" + positionPacketsIn + " pos), tx=" + packetsOut);
5486            // V-1②：逐连接的"对端自报发送数 − 本端解出数"（钳 0）。这是内核/网络/解析前丢弃的
5487            // 唯一用户态口径：Windows 读不到 `SO_RCVBUF` 溢出计数，只能让对端自报。
5488            sb.Append(", lost=").Append(DescribeDatagramLoss());
5489            LogBoth(sb.ToString());
5490        }
```
最小插入（保持既有 `sb.Append(", " + DescribeXxx());` 风格，见同函数内 `Curse/Environment/ReplicaPresentation` 等行）：
```diff
             sb.Append(", lost=").Append(DescribeDatagramLoss());
+            // F.156 证据缺口：神龛/生命分配器的计数此前只在事件点打印一次，四端读数看不到周期值。
+            sb.Append(", ").Append(DescribeShrines());
+            sb.Append(", ").Append(DescribeHeartStorage());
             LogBoth(sb.ToString());
```

**1.4 为什么现在读不到四端计数**
`[diag]` 是唯一周期行；`DescribeShrines()` **无任何调用点**（其 `shrine[on=…]` 串在整跑里根本不出现）；`DescribeHeartStorage()` 只在「状态 rev 落地 / 楼层清空 / 权威就绪」三个事件点各打一次 —— 所以运行日志里最多看到各端**首行** `shrine=[…]`、`heart[on=1:…h=[0,0,0,0]:rev1`，没有"每 5s 的逐端计数"，无法横向对齐四端。

**1.5 验证方式**
1. `grep -n "DescribeShrines()\|DescribeHeartStorage()" src/*.cs` → 插入后每个名字应恰有 1 处定义 + 1 处调用。
2. `.\build_and_run.ps1 -BuildOnly`（C#5/CLR2.0，零新增 warning）。
3. 四端跑一遍任意场景后：
   `Select-String -Path build\four-player\<runId>\*\player.log -Pattern '\[diag\].*shrine\['`
   断言：每端每 ~5s 一行，且四端 `shrine[on=1:…]`、`heart[on=1:…]` 的权威侧计数彼此一致（非权威端读的是镜像）。

**风险 / 前置**：① 行变长（两串合计 ~40 字段），5s 一次 ×4 进程，成本可忽略；② 会把两个方法的**死代码**变成活代码 —— 若其中引用的计数器将来被删，编译会当场报错（这是想要的）；③ 该改动换 build 哈希 ⇒ 必须与 `twins` 修复同批重建、重部署、重打哈希（`PROJECT_STATUS.md` 口径）。

---

## 2. `0x0F` 双声明清理（别名指向 `WireProtocol.MsgWorldEnvelope`）

**2.1 两处声明现场**

| # | 位置 | 原文 | 类型/取值 | 可见性 |
|---|---|---|---|---|
| A | `src/EtgMultiplayerProtocol.cs:380` | `        public const byte MsgWorldEnvelope = 0x0F;` | `const byte` = 0x0F | 类 `WireProtocol`（`src/EtgMultiplayerProtocol.cs:35` `public static class WireProtocol`），namespace `EtgMultiplayer`，**public const** |
| B | `src/EtgMultiplayerWorld.cs:11` | `        private const byte MsgWorldEnvelope = 0x0F;` | `const byte` = 0x0F | 类 `EtgMultiplayerPlugin`（`src/EtgMultiplayerWorld.cs:9` `public partial class EtgMultiplayerPlugin`），**private const** |

（C15 已裁定这不是"值冲突"缺陷——两值相同、命名空间不同；本次是 DRY 清理。）

**2.2 正确写法（`const` 别名，不是 `using` 别名）**

- C# 里 **`using` 别名只能指向类型/命名空间**，不能给常量起别名 ⇒ 必须用 `const` 别名。
- `private const byte X = WireProtocol.MsgWorldEnvelope;` **合法**：const 初始化器允许引用另一个 const（编译期常量），且 `WireProtocol` 是同 namespace 的 `public static class`，访问无碍。
- 这也正是本仓库的既有惯例（当前 18 处，例）：
  - `src/EtgMultiplayerCompanions.cs:80` `private const byte MsgCompanionState = CompanionsWire.MsgState;   // 0x9E …`
  - `src/EtgMultiplayerGoop.cs:35-41`（7 处 `= GoopWire.MsgXxx`）、`src/EtgMultiplayerHeartStorage.cs:54-56`、`src/EtgMultiplayerShrines.cs:82-83`、`src/EtgMultiplayerJammed.cs:220-221`、`src/EtgMultiplayerLordOfTheJammed.cs:182-183`。

最小改动（`src/EtgMultiplayerWorld.cs:11`）：
```diff
-        private const byte MsgWorldEnvelope = 0x0F;
+        private const byte MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope;
```
（可选一致性加分：邻居 `:12` `MsgEnemyRequest = 0x14` 保持字面量，因为它在 `WireProtocol` 里没有对应常量；不要顺手改。）

**2.3 全部引用点（改后不会重复定义）**

- 用 **B（类内私名）** 的（同一 `EtgMultiplayerPlugin` 分部类作用域解析，改后仍解析到同一个名字/同一个值）：
  `src/EtgMultiplayerWorld.cs:432`（`ProfileInvalidPacket(MsgWorldEnvelope)`）、`src/EtgMultiplayerMod.cs:3835`、`:3847`、`:4534`（`case MsgWorldEnvelope:`）、`src/EtgMultiplayerSession.cs:93`、`:215`、`src/EtgMultiplayerProfiler.cs:1332`（后两者所在文件同样是 `public partial class EtgMultiplayerPlugin`）。
- 用 **A（限定名）** 的：`src/EtgMultiplayerProtocol.cs:466`（`ScopeOf` 自拒嵌套信封）、`:753`（`IsCompleteWorldEnvelope`）、`:806`（信封写入）、`src/EtgMultiplayerGoopBaseline.cs:1093`、`src/EtgMultiplayerRecoveryJournal.cs:74`。
- 注释提及（非代码）：`src/EtgMultiplayerMod.cs:3773`。
- **不会重复定义**：改动只是把 B 的**字面量初始化器**换成对 A 的常量引用，声明本身仍在 B 处保留（名字不变、值不变），别名形式正是可达性门显式支持的第 19 种写法（`tests/test_opcode_reachability.ps1:12-16` 的 fidelity rule 1）。

**2.4 验证方式**
1. `grep -rn "= 0x0F" src` → 只剩 `src/EtgMultiplayerProtocol.cs:380` 一处。
2. `powershell -NoProfile -ExecutionPolicy Bypass -File tests\test_opcode_reachability.ps1 -Detailed`
   - 断言：`0x0f reachable EtgMultiplayerPlugin.MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope @EtgMultiplayerWorld.cs:11 ; WireProtocol.MsgWorldEnvelope @EtgMultiplayerProtocol.cs:380 <- …`
   - 汇总行 `OPCODE_REACHABILITY declared=136 values=117 aliases=19 unreachable=0`，**exit 0**。（`aliases` 由 18 → 19 是**预期**变化，不得当成缺陷回退。）
3. `powershell … -File tests\test_r2_contracts.ps1` → `registryDrift=0 failures=0`（作用域漂移门不受影响，因为作用域名册只看值）。
4. `powershell … -File tests\test_r1_contracts.ps1` → `TOTAL PASS 206/206`。

**风险 / 前置**：改动落在 `src/` ⇒ 换 build 哈希、必须在解冻后与其它改动同批构建（否则 R1/契约门的冻结 manifest 哈希对不上，见第 3 条）。

---

## 3. opcode 可达性门（解冻后正式接入）

**3.1 "名册文件"在哪 —— 事实更正**

- **不存在独立的 opcode 名册文件**（`grep` 全仓无 opcode roster 类资产）。门的"名册"是**从 `src/*.cs` 文本派生**的：`const byte Msg*` 声明即名册（`tests/test_opcode_reachability.ps1` 的 `DeclPattern`，注释见该脚本 `:1-16`）。
- 因此**没有任何 opcode 需要手工"加进名册"**；需要"更新名册"的是**输入清单**（把新 gate 脚本本身钉进哈希清单）：
  - 契约门的候选 profile（`build/candidates/*.json`）——`build/_r8_make_profile.py` 自动收录**全部** `tests/*.cs` 与 `tests/*.ps1`（含新门脚本）。
  - 四开/R1 runner 的冻结合同清单（见 3.3）。
- 每个 opcode 的**注册点**（4 张表，全部已落盘，现场 grep 核实）：
  1. 形状门 `IsCompletePacket`：`src/EtgMultiplayerMod.cs:4447-4474`；
  2. 世界载荷白名单 `IsWorldPayload`：`src/EtgMultiplayerWorld.cs:266-283`；
  3. 作用域名册 `RunScopedTypes`：`src/EtgMultiplayerProtocol.cs:403`（本批只加 `0x9E/0x9F`，见 `:436-437`）；
  4. dispatch：主机链 `src/EtgMultiplayerWorld.cs:556-591`（0x94 `:556`、0x9B `:583`、0x96 `:586`、0x99/0x9A `:588/:590`），客户端链 `src/EtgMultiplayerMod.cs:4235-4251`（0x95 `:4236`、0xA1 `:4245`、0x9C/0x9D `:4247-4248`、0x96-relay `:4251`）。

**3.2 本批新增 opcode 的实际清单（以源码声明为准，逐条现场核对）**

⚠️ 票面写的是 `0x94~0x9D`；源码实际是 **14 条 `0x94~0xA1`**：

| 值 | 符号 | 声明类 | `文件:行号`（实测） | 原文 |
|---|---|---|---|---|
| 0x94 | `MsgPlayerStats` | `PlayerStatsWire` | `src/EtgMultiplayerStatsWire.cs:35` | `public const byte MsgPlayerStats = 0x94;` |
| 0x95 | `MsgPlayerStatsSnapshot` | `PlayerStatsWire` | `src/EtgMultiplayerStatsWire.cs:36` | 同上（0x95） |
| 0x96 | `MsgUse` | `ShrineRules` | `src/EtgMultiplayerShrineRules.cs:252` | `public const byte MsgUse = 0x96;      // client -> host（请求）/ host -> all（世界物件结果 relay）` |
| 0x97 | `MsgState` | `ShrineRules` | `src/EtgMultiplayerShrineRules.cs:253` | `public const byte MsgState = 0x97;    // host -> all（消耗登记 + 兼作 ACK）` |
| 0x98 | `MsgStorage` | `EtgMultiplayerHeartStorageWire` | `src/EtgMultiplayerHeartStorageWire.cs:46` | `public const byte MsgStorage = 0x98;` |
| 0x99 | `MsgDeposit` | 同上 | `src/EtgMultiplayerHeartStorageWire.cs:47` | `…MsgDeposit = 0x99;` |
| 0x9A | `MsgWithdraw` | 同上 | `src/EtgMultiplayerHeartStorageWire.cs:48` | `…MsgWithdraw = 0x9A;` |
| 0x9B | `MsgChestCarry` | `ChestCarryWire` | `src/EtgMultiplayerChestCarryWire.cs:54` | `public const byte MsgChestCarry = 0x9B;` |
| 0x9C | `MsgChestCarryAck` | 同上 | `src/EtgMultiplayerChestCarryWire.cs:55` | `…MsgChestCarryAck = 0x9C;` |
| 0x9D | `MsgChestCarryRemove` | 同上 | `src/EtgMultiplayerChestCarryWire.cs:56` | `…MsgChestCarryRemove = 0x9D;` |
| 0x9E | `MsgState` | `CompanionsWire` | `src/EtgMultiplayerCompanionsWire.cs:31` | `public const byte MsgState = 0x9E;` |
| 0x9F | `MsgEnds` | `CompanionsWire` | `src/EtgMultiplayerCompanionsWire.cs:32` | `public const byte MsgEnds = 0x9F;` |
| 0xA0 | `MsgDoorLockRequest` | `DoorLockWire` | `src/EtgMultiplayerDoorLockWire.cs:40` | `public const byte MsgDoorLockRequest = 0xA0;` |
| 0xA1 | `MsgDoorLockState` | `DoorLockWire` | `src/EtgMultiplayerDoorLockWire.cs:41` | `public const byte MsgDoorLockState = 0xA1;` |

（附：`0x90/0x91`=JammedRules、`0x92/0x93`=LordOfTheJammedRules 属更早批次，不在本批 14 条内。）

**3.3 可执行命令序列**

```powershell
# ① 门本体（离线、PS5.1、不 build/不 deploy/不起游戏）
powershell -NoProfile -ExecutionPolicy Bypass -File tests\test_opcode_reachability.ps1 -Detailed
# ② 自我证伪（在 %TEMP% 副本里删一个单站点别名分支，必须恰好转红）
powershell -NoProfile -ExecutionPolicy Bypass -File tests\test_opcode_reachability.ps1 -SelfTest -Detailed

# ③ 输入清单"重生成"三条线（解冻 + 重建 + 重新部署之后做，顺序不能并行跑）
#   ③a 契约门候选 profile（把 tests\test_opcode_reachability.ps1 等新脚本钉进名册）：
python build\_r8_make_profile.py            # 产出 build\candidates\r8-<sha12>-p64-<fixture6>.json
#   ③b 四开 runner 的候选清单（runner 自己出，无需外部脚本）：
.\tests\run_four_player.ps1 -Scenario <scene> -RoleCount 4      # 自动写 <run>\candidate-manifest-before.tsv
.\tests\run_four_player.ps1 -Scenario <scene> -RoleCount 4 -CandidateManifest <上一跑>\candidate-manifest-before.tsv
#   ③c R1 冻结 round manifest（唯一生成器；它会跑完整 20 用例整轮，约 100 分钟，故"批后"做）：
.\build\run_b10_round.ps1                   # 写 build\manifests\round-manifest-<yyyyMMdd-HHmmss>.csv + build\round-manifest-latest.csv
```

生成后**校验**：
- ③a：`build\candidates\*.json` 里 `inputs` 必须含 `multiplayer_mod/tests/test_opcode_reachability.ps1` 且 `recovery=6`（生成器从 `src/EtgMultiplayerRecoveryState.cs` 解析，不再硬编码）；随后用 `tests\test_r2_contracts.ps1 -CandidateProfile <json>` 跑 `registryDrift=0 failures=0`。
- ③b：用 `-CandidateManifest` 复跑时 runner 会打印 `CANDIDATE-MANIFEST OK items=<n> manifest=…`（校验逻辑 `tests/run_four_player.ps1:198-220`；`fixture` 项按设计跳过，见 `:206-209`）。
- ③c：新 round manifest 生成后，**同批**更新以下硬编码消费者，否则 R1 侧继续 `infra=INVALID`：
  - `tools\run_contract_tests.ps1:11`（默认 manifest 路径）与 `:36`（DLL 哈希字面量 `0DBECB82…`）、`:36` 上方 52 个 product-source 数量断言（`:$sources.Count -ne 52`）；
  - `tests\run_r1_dungeon.ps1:156`；`tests\test_r2_contracts.ps1:17-18`、`test_r3_contracts.ps1:17-18`、`test_r12_contracts.ps1:20-21`、`test_r13_contracts.ps1:17-18`；`tools\protect_r1_inputs.ps1:45`、`:60`。

**3.4 "门跑通"的标志**
- 主判：末行 `OPCODE_REACHABILITY declared=136 values=117 reachable=117 unreachable=0 domains=3`，**exit 0**（F.156 部署轮实测即此行）。
- 变异判：`OPCODE_REACHABILITY_SELFTEST baseline_unreachable=0 baseline_exit=0 mutated_unreachable=1 mutated_exit=1 caught=True surgical=True`，exit 0。
- 任何 `OPCODE_REACHABILITY_UNREACHABLE …` / `..._ALIAS_UNRESOLVED` / `..._TOKEN_UNRESOLVED` 行 = exit 1（`tests/test_opcode_reachability.ps1` 末尾 `if ($failures -gt 0) { exit 1 }`）。

**风险 / 前置**：① 门按文本读 `src/`，第 2 条的别名化会把 `aliases` 从 18 抬到 19（预期）；② C24 已裁定本轮**不要**动 `tools/run_contract_tests.ps1` 的哈希门禁（会破坏冻结 manifest）⇒ 正式接入只能在"重生成 manifest"那一步做；③ C25 的定向变异（删 0x9B/0x9C/0x9D dispatch ⇒ `reachable=114 unreachable=3`、EXIT=1）已由 owner 补跑，可作回归基线；④ 三档 `twins`/`gorgun`/`routes` 不读 profile，别用它们推断 recovery=6。

---

## 4. `tests/EnemyVisualRuntimeTests.cs` 接进现行 gate

**4.1 文件形态与调用链（现场核实）**

- **不是 xunit、没有 `Main`**：它是 `public sealed partial class RuntimeSmokeTests`（`tests/EnemyVisualRuntimeTests.cs:10` 起），属于**游戏内 BepInEx 烟测插件**的分部类 —— 宿主声明在 `tests/RuntimeSmokeTests.cs:10-12`：
  ```csharp
  [BepInPlugin("com.local.etg.multiplayer.smoketests", "EtG Multiplayer Smoke Tests", "1.0.0")]
  [BepInDependency(EtgMultiplayerPlugin.PluginGuid)]
  public sealed partial class RuntimeSmokeTests : BaseUnityPlugin
  ```
- 测试方法：`tests/EnemyVisualRuntimeTests.cs:11` `private void TestEnemyVisibilityReplication()`（含 alive-set 收敛接线断言）。
- 编译入口：`tests/run_runtime_smoke.ps1:56`
  ```powershell
      (Join-Path $PSScriptRoot 'EnemyVisualRuntimeTests.cs') `
  ```
  （该 csc 目标 = `BepInEx/plugins/EtgMultiplayerSmokeTests.dll`）。
- 运行入口：`tests/RuntimeSmokeTests.cs:83` `TestEnemyVisibilityReplication();`（在 `Start()` 里；整个插件由命令行 `-etgm-smoke` 门控，`tests/RuntimeSmokeTests.cs:68-70`），结果由 `run_runtime_smoke.ps1` 校验末行 `RESULT: \d+/\d+ passed; failures=0`。

**4.2 现行 gate 是哪个 —— 结论**

- **不是 `tools/run_contract_tests.ps1`**：它是 R1 的**纯离线**契约 runner（内部只编译 `tests/test_r1_contracts.ps1` 的 10 个离线源，`tests/test_r1_contracts.ps1:13-24`，无 Unity、不起游戏），且被冻结 manifest + DLL 哈希锁死（`tools/run_contract_tests.ps1:11,36`）——**结构上无法承载 Unity 运行时夹具**。
- 能跑这个文件的**只有** `tests/run_runtime_smoke.ps1`，而它已死（见第 5 条）⇒ **第 4 条与第 5 条是同一问题的两面**："写对了但没人跑"指的是「唯一能跑它的 runner 坏了」。
- 另有一个调用方：`build/run_matrix2_round.ps1:31-36`（旧的整轮驱动，内含单进程烟测一段），当前同样不可用。

**4.3 两条落地路线（各给插入点）**

**路线 A（若第 5 条裁定"修"）—— 文件本身无需任何改动**：编译列表（`run_runtime_smoke.ps1:56`）与调用点（`RuntimeSmokeTests.cs:83`）**已经就位**。要补的只是"谁来跑它"，插入点在常用命令清单：`docs/execution-todo-2026-09-19.md:1970-1971`（原文）：
```
# 真实 runtime smoke（会启动游戏）
.\tests\run_runtime_smoke.ps1
```
改为在部署前/后清单里强制一条（与 C24 的 opcode 门并列）。**成本**：每次 +~3 分钟游戏启动 + 需要先完成第 5 条的全部夹具迁移；**额外前置产物**：`build/smoke-save/` 隔离存档 + 无人占用 plugins 目录（脚本自带互斥检查）。

**路线 B（若第 5 条裁定"废"）—— 把唯一独有的覆盖移进现行离线 gate**（**推荐**）：
EnemyVisualRuntimeTests 中真正无人替代的只有 **alive-set 接线**（决策表本身已由离线门覆盖，见 `tests/EnemyVisualRuntimeTests.cs:86-88` 自述）。三处接线现场（本次 grep 实测）：
- `src/EtgMultiplayerMod.cs:2615` `                    if (ShouldSyncEnemy(kv.Value)) alive.Add(kv);`
- `src/EtgMultiplayerMod.cs:3023` `                    if (EnemyReplicaParked(st)) continue;`
- `src/EtgMultiplayerWorld.cs:684` `                    if (EnemyReplicaParked(staleState)) continue;`
（谓词定义 `src/EtgMultiplayerEnemyViews.cs:331`。）
插入位置 `tests/test_aliveset_contracts.ps1:24-27`（原文）：
```powershell
$sources = @(
    (Join-Path $project 'src\EtgMultiplayerEnemyScope.cs'),
    (Join-Path $PSScriptRoot 'AliveSetContractCases.cs')
)
```
即在 `Add-Type` 之前追加一段**源码文本守卫**（与仓库既有做法同构：`tests/test_exit_gate_contracts.ps1:56-60` 的逐字抽取、`tests/test_r12_contracts.ps1:143-172` 的源码树扫描）：
```powershell
# alive-set 接线守卫（自 EnemyVisualRuntimeTests 迁移；决策表已由上方用例覆盖，这里只钉接线）
$expectedWiring = @(
    @{ file='EtgMultiplayerMod.cs';   regex='if \(ShouldSyncEnemy\(kv\.Value\)\) alive\.Add\(kv\);';  why='snapshot alive 集合必须过收敛谓词' },
    @{ file='EtgMultiplayerMod.cs';   regex='if \(EnemyReplicaParked\(st\)\) continue;';                        why='3s 静默销毁不得回收停放副本' },
    @{ file='EtgMultiplayerWorld.cs'; regex='if \(EnemyReplicaParked\(staleState\)\) continue;';               why='陈旧扫描同样不得回收停放副本' }
)
foreach ($w in $expectedWiring) {
    if ([IO.File]::ReadAllText((Join-Path $project ('src\' + $w.file))) -notmatch $w.regex) {
        Write-Output ('ALIVESET-WIRING-MISSING ' + $w.file + ' :: ' + $w.why); $failures++
    }
}
```
**成本**：毫秒级、无新产物、无游戏。**前置**：无。

**4.4 会不会拖慢 / 需要额外前置**
- 路线 A：每次 +1 个游戏进程（约 3 分钟）+ 需要已修好的夹具 + 隔离存档目录；**且第 5 条不修就不可能跑**。
- 路线 B：无额外时间/产物，只是把断言换成"源码文本 + 决策表"，**代价**是失去"真游戏世界里注入 awake room / viewport"的行为验证（这部分在四开 `exploration` 场景下已有等价的行为级覆盖）。

---

## 5. `tests/run_runtime_smoke.ps1` 的处置：**建议「明确废弃」**（附依据）

**5.1 它当初为什么跑不起来 —— R12 后的形状漂移（全部现场核实）**

| # | 漂移 | 夹具现状（旧形状） | 产品现状 | 后果 |
|---|---|---|---|---|
| D1 | 连接表形状 | `tests/WorldRuntimeTests.cs:375-382`（共享 `AddAssignedConnection`）：`type.GetField("ep").SetValue(peer, endpoint); … connections[endpoint] = peer;` | `private readonly Dictionary<PeerHandle, Peer> peers` `src/EtgMultiplayerMod.cs:393`；`PeerHandle` 是 **struct**（`src/EtgMultiplayerTransport.cs:80-83`：`int id; IPEndPoint endpoint;`）；嵌套 `Peer` 已改为 `handle/assignedSlot/participantId/processIdentity/lastRx/viewport`（`src/EtgMultiplayerMod.cs:119+`） | `GetField("ep")` 返回 **null ⇒ NRE**（正是 `PROGRESS.md:948-949` 记的"先夹具 NRE"）；即便绕过，`IDictionary[endpoint]` 在 `Dictionary<PeerHandle,Peer>` 上会抛 |
| D2 | 传输字段 | `SetField(mod, "udp", transport)` / `GetField("udp")` —— 12 个文件共 ~27 处（Combat 36/141/287、EnemyVisual 14/24/166、Floor 25、HostCheckpoint 235、Identity 14/33、Lifecycle 15/53、Pickup 71/89、Projectile 71、Session 15/38/64/348、Target 27、Vitals 21、World 14/25/77/96/107/240） | `private UdpTransport udpTransport;` `src/EtgMultiplayerMod.cs:289`（R12 把 bind/send/recv 收进 adapter，`src/EtgMultiplayerUdpTransport.cs`，adapter 有 `Client`/`TryBind`/`HandleFor`/可注入 `Clock`） | 字段不存在 ⇒ `SetField`/`GetField` NRE；且夹具注入的是裸 `UdpClient`，产品现在只认 adapter |
| D3 | 客户端目标 | `SetField(mod, "manualPeer", null)` / `…, new IPEndPoint(...)` / `Check(GetModField("manualPeer") == null …)` —— 约 15 个 `*RuntimeTests.cs`、40+ 处（如 `RoomRuntimeTests.cs:46`、`MenuRuntimeTests.cs:138`、`LifecycleRuntimeTests.cs:54/130/144/164`） | `private PeerHandle manualPeer;` `src/EtgMultiplayerMod.cs:345`（**非空结构体**）+ `HasManualPeer` `:346`、setter `:350-359` | 往 struct 字段写 `null` 必抛；`== null` 判据恒假 ⇒ 断言语义失效 |
| D4 | 真值旁证 | 最后一次烟测归档 `build/smoke-history/20260914-044506-961`（之后再无 run）；`PROGRESS.md:948-949`「R1 时代 676 项 `run_runtime_smoke.ps1` 对当前协议 20 产品已不可用——先夹具 NRE 后挂起超时」 | 本批全部验证改由四开 runner + R1 + 离线门产出（F.152/F.155/F.156） | 该套件**已连续 6 天零运行**，红绿未知 |

**5.2 "修"的最小方案与工作量判断**
1. `UdpClient transport = NewTestSocket()` 用法改为：`var adapter = new EtgMultiplayerPlugin.UdpTransport(); adapter.TryBind(0, 1, out port, out err, out log); adapter.Client`（等价 IPEndPoint 从 `adapter.Client.Client.LocalEndPoint` 取），然后 `SetField(mod, "udpTransport", adapter)`。
2. 全部 `"manualPeer"` 赋值改为 `SetField(mod, "manualPeer", handle)`（`handle = adapter.HandleFor(endpoint)`；"清空"改 `default(PeerHandle)`/调 `ClearManualPeer()` 之类的既有入口），`== null` 判据改 `!((PeerHandle)GetModField("manualPeer")).IsValid`。
3. 共享构造器 `tests/WorldRuntimeTests.cs:375-382` 改为 `PeerHandle` 键 + `handle` 字段（`tests/EnemyVisualRuntimeTests.cs:176` 里那份局部实现就是正确样板），`tests/RuntimeSmokeTests.cs:341-344` 与 `tests/PickupRuntimeTests.cs:56-60` 同步。
4. 规模：**≈15 个夹具文件、≈27 处 `udp` + ≈40 处 `manualPeer` + 8 处 Peer 构造点**；之后必须**整轮在游戏里重验**（一次 ~3 分钟，但 676 项里未知数量的断言会继续暴露新漂移）。
5. 结论：**工作量 = 半天到 1 天+，尾部风险不可控**；而且这套夹具断言的正是"字段名/包内部"这类实现细节，与仓库已转向的"场景级可观测断言"方向相悖。

**5.3 "废弃"的落地方案（建议采纳）**
1. `tests/run_runtime_smoke.ps1` 头部加退役横幅（一行注释 + `Write-Warning`），保留文件（历史证据可复现，不删）。
2. 调用方标注：`build/run_matrix2_round.ps1:31-36`（唯一脚本级调用方）注释掉 runtime-smoke 段或标 `RETIRED`；`docs/execution-todo-2026-09-19.md:1970-1971`（附 B 常用命令）删/改该行。
3. 名册：`tests/assets/test-dungeon/legacy-migration.csv` 有 41 行 `oldEntryKept=run_runtime_smoke`（`EnemyVisualRuntimeTests.cs` 在第 7 行）——**不从名册删除**（该文件是历史迁移表），而是加一列/一行说明"`run_runtime_smoke` 已退役，这些行不再有运行入口"，避免后人把它当活的守护。
4. 覆盖保全：把唯一独有项（alive-set 接线）按第 4 条**路线 B** 移进 `tests/test_aliveset_contracts.ps1`（离线、毫秒级）。
5. 不改 `build/run_b10_round.ps1` 与 `build/_r8_make_profile.py` 的收录规则（`tests/*` 自动入表，留档无害）。

**5.4 我的建议：废弃（retire），理由**
- **覆盖不丢**：单进程烟测提供的两类价值（(a) 真实 socket 上的协议行为、(b) alive-set 接线）分别由四开 runner（4 进程 + 真实 UDP + 原生游戏，比单进程更强，F.155 六场景全绿）与第 4 条路线 B 的离线守卫承接；
- **修的成本/收益比差**：D1–D3 是跨 15 个文件的语义迁移（不是改名），首次复活的整轮还会暴露未知数量的后续漂移，而它已经 6 天零运行、没有增量证据；
- **方向一致性**：该套件的断言口径（反射私有字段、包内偏移）与仓库当前"离线门 + 场景级可观测"的双轨策略冲突，修好它等于重新引入一条需要手工同步的高维护面；
- **风险可控**：废弃是"标注 + 保全一项覆盖"，随时可在需要时按 5.2 方案复活（文件不删）。

**5.5 验证方式（废弃后）**
- `grep -rn "run_runtime_smoke" tests tools build\*.ps1 docs\*.md *.md` → 所有命中均带 `RETIRED/已退役` 说明；
- `grep -rn "run_runtime_smoke" tests\*.ps1 build\*.ps1` → **0 命中**（今天实测：无 runner 调用它，只有 `build/run_matrix2_round.ps1` 这一历史驱动引用）；
- `powershell -NoProfile -ExecutionPolicy Bypass -File tests\test_aliveset_contracts.ps1` → `ALIVESET failures=0`，且人为删掉 `src/EtgMultiplayerMod.cs:2615` 那一行后必须转红（守卫有效性自证）。

---

## 附：执行顺序建议（一次性落地）
1. 解冻 → 第 1、2 条（纯加法/DRY）+ `twins` 修复同批 → `build_and_run.ps1 -BuildOnly|DeployOnly` → 重打哈希。
2. `powershell -File tests\test_opcode_reachability.ps1 -SelfTest -Detailed`（期望 117/0 + SELFTEST caught/surgical=True）→ `test_exit_gate_contracts.ps1` / `test_aliveset_contracts.ps1` / `test_r2/r3/r4/r12/r13` 全绿。
3. `python build\_r8_make_profile.py` → 用新 profile 复跑契约门 → `.\tests\run_four_player.ps1`（twins/gorgun 实房）→ 视裁定决定第 5 条落地方案。
4. `.\build\run_b10_round.ps1` 或手工产出新 `round-manifest-*.csv` 后，同批更新 3.3③c 列出的 7 个消费点。
5. 回填 `docs/execution-todo-2026-09-19.md`（F.156）与 `PROJECT_STATUS.md` 的哈希/证据。
