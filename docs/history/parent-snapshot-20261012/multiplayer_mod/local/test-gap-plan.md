# 测试侧缺口变更计划（3 项，供验收轮结束后一次落地）

- **生成**：2026-09-20（验收轮 `shots` / `twins-arena` / `gorgun-arena` **运行期间**的只读调研；未跑任何 runner、未改 `src/` `tests/` `docs/`）。
- **复核方式**：本文所有 `文件:行号` 都是本次现场 `grep -n` / `nl -ba` 复核过的（`.codegraph/` 索引已过期，一律不采信索引行号）。
  引用正文时按"复核时刻"的原文，落地前请再 `grep` 一次（同批 sibling 可能已改动）。
- **基线产物**（本文用来分类/取数的两份真实 run）：
  - `build/four-player/r1-20260920-202522-628/`：`infra=PASS product=PASS roles=4`，`cross-end-observations.tsv` **40 行（25 AGREE / 15 DIVERGE）** ⇒ 这是**完整**跑批，用作 §3 的口径基线。
  - `build/four-player/r1-20260920-211442-827/`：`infra=INVALID`、只跑了 1 个用例就被砍断 ⇒ 用作 §3 的"表会误报"反例证据。
- **纪律**：三节各自独立可落地；§3 有**前置**（见 §3⑥），§1 有**夹具前置必须成立否则判 INVALID**的要求。

---

## §1 `P5-21②d-2` 门锁"任一人解锁即对全队开启"的**断言**

### ① 要达成的效果

产品侧已经实现（裁定 2026-09-20 第 10 条，`docs/execution-todo-2026-09-19.md:5144-5148`），测试侧**一条断言都没有**：

- 现场复核：`grep -rn "DoorLock\|doorlock" tests/*.cs` ⇒ **零命中**（门锁相关测试完全不存在）；
- 现有 T10-01 只用 `door-census` / `reward-room` 两条**观测**把门"看一眼"（`tests/TestDungeonEffectsCases.cs:4436,4504-4509`），
  实测读数 `doorLocked=False`（`r1-20260920-211442-827` 的 `reward-room` 行）⇒ 它从来没有把门**变成锁着的**，所以"全队开启"这件事**一点都没被测到**。

要达到的效果：在 `T10-01` 里让**一个客户端**（B）用钥匙开一扇**真的锁着的原生门**，然后
**每一端各自断言"我这边的门已经开了"**——任何一端的门还锁着，那一端的 `PRODUCT-FAIL` 就红。
这就是"全队开启"的可判形式（不需要跨端管道，四端各自可判）。

### ② 现场事实（`文件:行号` + 逐字原文）

**产品侧（实现，已存在，无需改动）**

| 位置 | 逐字原文（节选） | 作用 |
|---|---|---|
| `src/EtgMultiplayerDoorLock.cs:103-106` | `private long doorLockRequests, doorLockRequestRetries, doorLockRequestExpired, doorLockRejects;` … `private long doorLockDuplicates, doorLockKeysCharged, doorLockFallbacks, doorLockQueueDrops;` | 断言要读的计数器（**私有字段**，夹具用反射读，见 ③） |
| `src/EtgMultiplayerDoorLock.cs:115` | `private void InstallDoorLockHooks(Harmony harmony)` | 六个挂钩（两个 `Interact` 前缀 + `Unlock/ForceUnlock` 后置 + `BreakLock` 后置） |
| `src/EtgMultiplayerDoorLock.cs:168` | `public static bool DoorLockInteractPrefix(BraveBehaviour __instance, PlayerController __0)` | 客户端按下交互 ⇒ **拦下**，改上行 `0xA0` |
| `src/EtgMultiplayerDoorLock.cs:199-212` | `if (!plugin.IsClient) return false;` … `if (interactor.carriedConsumables.KeyBullets <= 0 && !interactor.carriedConsumables.InfiniteKeys) return false;` | 只拦"客户端 + 本端玩家 + 手上有钥匙" |
| `src/EtgMultiplayerDoorLock.cs:232` / `:240` | `public static void DoorLockUnlockedPostfix(BraveBehaviour __instance)` / `DoorLockBustedPostfix(...)` | 本端刚开/刚撬 ⇒ 广播权威状态 |
| `src/EtgMultiplayerDoorLock.cs:594` | `private void HandleDoorLockState(byte[] packet)` | 客户端落地权威状态；`LOCKED` ⇒ 以权威为准回锁 |
| `src/EtgMultiplayerDoorLock.cs:675-681` | `private bool ChargeDoorKey(object target)` … `player.carriedConsumables.KeyBullets = player.carriedConsumables.KeyBullets - 1;` | **只有开门者**扣自己一把（`InfiniteKeys` 不扣） |
| `src/EtgMultiplayerDoorLock.cs:44` | `private const float DoorLockInteractRange = 6f;` | 主机侧**唯一**的空间判据（请求者必须在门旁 6 单位内） |
| `src/EtgMultiplayerDoorLock.cs:874` | `private static void UnlockDoor(object target)` | 走**原生** `Unlock()`，不是自己改字段 |
| `src/EtgMultiplayerDoorLockWire.cs:39-40` | `public const byte MsgDoorLockRequest = 0xA0;` / `public const byte MsgDoorLockState = 0xA1;` | 线格式真源 |
| `src/EtgMultiplayerMod.cs:762-764` | `cfgDoorLockSync = Config.Bind("Gameplay", "DoorLockSync", true, …); doorLockSyncEnabled = cfgDoorLockSync.Value;` | **反例开关**（§1⑤ 用它，无需改夹具） |
| `decompiled/DungeonDoorController.cs:1321` | `public void Interact(PlayerController interactor)` | 夹具要调的原生入口 |
| `decompiled/DungeonDoorController.cs:1290-1309` | `public void Unlock()` … `LockAnimator.PlayAndDestroyObject("lock_guy_side_unlock");` | 原生解锁会**销毁**锁定外观（影响 restore，见 ⑥） |
| `decompiled/DungeonDoorController.cs:377` | `public void ForceBecomeLockedDoor()` | **把一扇普通门变成真锁门的原生入口**（内部 `if (LockAnimator == null) BecomeLockedDoor();` ⇒ 建锁定外观 + 登记 `RoomHandler.unassignedInteractableObjects`） |
| `decompiled/DungeonDoorController.cs:389-391` | `protected void BecomeLockedDoor()` / `if (doorMode != 0) { return; }` | `DungeonDoorMode.COMPLEX == 0` ⇒ 组装出来的普通门**可以**走这条路（T10 西门的 `Mode=COMPLEX` 已实测：`reward-room` 行 `doorMode=COMPLEX`） |
| `decompiled/DungeonDoorController.cs:9-16` | `public enum DungeonDoorMode { COMPLEX, BOSS_DOOR_ONLY_UNSEALS, SINGLE_DOOR, ONE_WAY_DOOR_ONLY_UNSEALS, FINAL_BOSS_DOOR }` | `COMPLEX = 0` |
| `decompiled/DungeonDoorController.cs:114` / `:116` | `public bool isLocked;` / `public bool lockIsBusted;` | 断言直接读它（**每端各自一份实例**，这才是"全队开启"的判据） |

**一个必须知道的现状（产品侧死代码）**：`src/EtgMultiplayerDoorLock.cs:937` 的 `private string DoorLockDiagnostics()`
（`"doorLock requests=… unlocks=… statesSent=… charged=…"`）**全仓无人调用**：

```
grep -rn "DoorLockDiagnostics" src/ tests/ tools/ docs/*.md   ⇒  只有 src/EtgMultiplayerDoorLock.cs:937（定义）
```

⇒ 夹具想要一行现场读数，要么走反射调它（把死代码变活，推荐），要么只读 `Field<long>`。

**夹具侧（现状，要与新阶段共存）**

| 位置 | 逐字原文（节选） |
|---|---|
| `tests/TestDungeonEffectsCases.cs:4412` | `private IEnumerator RunMiniRewardRoomCase()` |
| `tests/TestDungeonEffectsCases.cs:4426-4428` | `DungeonDoorController door = null;` / `DungeonDoorController[] doors = UnityEngine.Object.FindObjectsOfType<DungeonDoorController>();` / `Vector2 westDoorPad = ExactAnchor("T10", "westDoor");` |
| `tests/TestDungeonEffectsCases.cs:4436-4437` | `observations.Observe(currentCaseKey, "door-census", role,` / `"doors=" + doors.Length + " [" + doorCensus + "]", Time.realtimeSinceStartup);` |
| `tests/TestDungeonEffectsCases.cs:4444-4445` | `yield return WaitForProduct("all four processes hold the same authored reward-room chest, pickup and west door",` / `delegate { return chest != null && reward != null && reward.PickupObjectId == 38 && door != null; }, 12f);` |
| `tests/TestDungeonEffectsCases.cs:4504-4509` | `+ " westDoor=" + (door != null ? door.name : "<none>")` … `+ " doorLocked=" + (door != null ? door.isLocked.ToString() : "n/a")` … `+ " doorAt=" + …` |
| `tests/ScenarioCoordinator.cs:56-62` | `private void CheckProduct(bool passed, string message)` … `Log((passed ? "PRODUCT-PASS " : "PRODUCT-FAIL ") + message);` |
| `tests/ScenarioCoordinator.cs:81` | `private IEnumerator WaitForProduct(string label, Func<bool> predicate, float seconds)` |
| `tests/ScenarioCoordinator.cs:132` | `private IEnumerator CoordinatedStage(string caseId, string roomId, string stage, Func<bool> ready, float timeoutSeconds, bool slowRole)` |
| `tests/FourPlayerScenario.cs:791` | `private T Field<T>(string name) { return (T)typeof(EtgMultiplayerPlugin).GetField(name, Hidden).GetValue(mod); }` |
| `tests/FourPlayerFoyerScenario.cs:26-30` | `private long ProductCounter(string name)` … `return field == null ? -1L : Convert.ToInt64(field.GetValue(mod));` |
| `tests/FourPlayerFoyerScenario.cs:20-25` | `private uint LocalContentFingerprintProbe()` … `MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("LocalContentFingerprint", Hidden);`（**反射调私有方法的现成范式**，照它读 `DoorLockDiagnostics`） |
| `tests/ScenarioCoordinator.cs:31` | `private readonly List<Action> caseRestores = new List<Action>();` |
| `tests/TestCaseCatalog.cs:283-289` | `Add("T10-01", "T10", "mini reward room contents",` … `"none", 180f, "SameRoomReset", "chest,pickups", true);` |

### ③ 最小 diff 草案

**唯一改动文件**：`tests/TestDungeonEffectsCases.cs`，**插入点 = 第 4445 行之后、第 4446 行空行之前**
（即 `reward-room-baselines` 那道 `WaitForProduct` 通过、门已被四端确认存在之后；放在 P5-21②b 开箱与 Scarf 越闸**之前**，
因为这两个后续阶段在今天就是在"门开着"的状态下跑的，本阶段的终态同样是门开着 ⇒ 不扰动既有已验证口径）。

```csharp
        // ---- P5-21②d-2：门锁"任一人解锁即对全队开启"（裁定 2026-09-20 第 10 条）----
        // 产品侧：`src/EtgMultiplayerDoorLockWire.cs`（0xA0/0xA1 纯数据层）+
        // `src/EtgMultiplayerDoorLock.cs`（前缀拦下客户端交互、主机校验并广播、开门者扣自己一把钥匙）。
        // 夹具侧：把 T10 的出口门**用原生入口**变成一扇真锁门，让**一个客户端**（B）按交互键，
        // 然后每一端**各自**断言"我这边的门已经开了" —— 这就是"全队开启"的可判形式
        // （任何一端的门还锁着，那一端的 PRODUCT 断言就红，不需要跨端管道）。
        bool doorLockEligible = door != null && !door.IsSealed && door.LockAnimator == null
            && door.Mode == DungeonDoorController.DungeonDoorMode.COMPLEX;
        observations.Observe(currentCaseKey, "door-lock-eligible", role,
            "door=" + (door != null) + " sealed=" + (door != null && door.IsSealed)
            + " mode=" + (door != null ? door.Mode.ToString() : "n/a")
            + " lockAnimator=" + (door != null && door.LockAnimator != null)
            + " eligible=" + doorLockEligible, Time.realtimeSinceStartup);
        // 夹具前置必须成立，否则本用例对"门锁"这一项**什么都没证明** ⇒ 按夹具失败（INVALID）记，
        // 不用"降级"伪装成通过（口径同 `FireplaceProbe`：夹具不成立时只降级、不当产品缺陷，
        // 但这里的降级会让整个用例失去意义，所以用 `Check`（infra 级）而不是 `CheckProduct`）。
        Check(doorLockEligible, "the fixture turned the authored west door into a real native key door on " + role);
        long doorUnlocksBefore = ProductCounter("doorLockUnlocksApplied");
        long doorSentBefore = ProductCounter("doorLockStatesSent");
        long doorRecvBefore = ProductCounter("doorLockStatesReceived");
        long doorReqBefore = ProductCounter("doorLockRequests");
        long doorChargedBefore = ProductCounter("doorLockKeysCharged");
        int myKeysBefore = 0;
        Vector2 doorCentre = door != null ? (Vector2)door.transform.position : ExactAnchor("T10", "westDoor");
        if (doorLockEligible)
        {
            // 四端各自把这扇门变成**真锁门**：`isLocked` 是权威字段，`ForceBecomeLockedDoor()` 是原生入口
            // （`decompiled/DungeonDoorController.cs:377`，内部建锁定外观 + 登记交互对象；
            // 直接只写 `isLocked` 会让 `OnEnteredRange`（`:1262-1270`）去碰 null 的 `LockAnimator`）。
            door.isLocked = true;
            door.ForceBecomeLockedDoor();
            // 用例收尾把门恢复到"开着"（= 今天的基线状态）：产品权威状态包到达后门本来就是开的，
            // 这一条只在红路径（某端没收到状态）上兜住后续用例，幂等、不改基线。
            caseRestores.Add(delegate { if (door != null && door.isLocked) door.Unlock(); });
            // 每端都备**恰好两把**钥匙：这样"其余端只开不扣"与"没被拦住就会各自扣一把"两种结果都可判
            // （本用例不给 `InfiniteKeys`）。
            ScenarioOracle.Player().carriedConsumables.KeyBullets = 2;
            myKeysBefore = ScenarioOracle.Player().carriedConsumables.KeyBullets;
        }
        yield return CoordinatedStage(currentCaseId, "T10", "door-locked-on-all-ends",
            delegate { return !doorLockEligible || (door != null && door.isLocked); }, 15f, false);
        // 开门者（B，一个**客户端**）站到门旁：主机侧的判据是
        // `src/EtgMultiplayerDoorLock.cs:504-514`（请求者位置 vs 门心，`DoorLockInteractRange = 6f`），
        // 而它读的是**主机看到的远端位置** `remotePlayers[slot].netPos` ⇒ 必须等位置真的同步过去。
        Vector2 openerSpot = doorCentre + new Vector2(2.5f, 0f);
        if (doorLockEligible && role == "B") ScenarioOracle.Player().WarpToPoint(openerSpot, false, true);
        yield return CoordinatedStage(currentCaseId, "T10", "door-opener-staged", delegate { return true; }, 15f, false);
        yield return WaitForProduct("the host sees the key holder within door interact range", delegate
        {
            if (!doorLockEligible || role != "A") return true;
            IDictionary doorRemotes = Map("remotePlayers");
            if (doorRemotes == null || !doorRemotes.Contains(1)) return false;
            return ((Vector2)Value<Vector3>(doorRemotes[1], "netPos") - doorCentre).sqrMagnitude <= 25f;
        }, 20f);
        if (doorLockEligible && role == "B" && door.isLocked)
            door.Interact(ScenarioOracle.Player());   // 原生入口：客户端应被前缀拦下并改成上行 0xA0
        yield return CoordinatedStage(currentCaseId, "T10", "door-unlocked-by-key", delegate { return true; }, 15f, false);
        // 判据①（**本项核心**＝全队开启）：每一端都必须在窗口内看到"我这边的门已经开了"。
        // `WaitForProduct` 不成立时自己会 `CheckProduct(false, …)` ⇒ 某端没收到权威状态就是该端红。
        yield return WaitForProduct("the key door one teammate unlocked is open on this end too",
            delegate { return !doorLockEligible || (door != null && !door.isLocked); }, 20f);
        int myKeysAfter = ScenarioOracle.Player().carriedConsumables.KeyBullets;
        observations.Observe(currentCaseKey, "door-lock-team", role,
            "locked=" + (door != null && door.isLocked ? 1 : 0), Time.realtimeSinceStartup);
        observations.Observe(currentCaseKey, "door-lock-keys", role,
            "opener=" + (role == "B") + " keys=" + myKeysBefore + "->" + myKeysAfter
            + " charged=" + (ProductCounter("doorLockKeysCharged") - doorChargedBefore)
            + " req=" + (ProductCounter("doorLockRequests") - doorReqBefore)
            + " unlocks=" + (ProductCounter("doorLockUnlocksApplied") - doorUnlocksBefore)
            + " sent=" + (ProductCounter("doorLockStatesSent") - doorSentBefore)
            + " recv=" + (ProductCounter("doorLockStatesReceived") - doorRecvBefore)
            + " diag[" + ProductValue("DoorLockDiagnostics") + "]", Time.realtimeSinceStartup);
        if (doorLockEligible)
        {
            // 判据② 开门者付钱：B 恰好少一把（本用例不给 `InfiniteKeys`，所以不涉及"无限钥匙不扣"的分支）。
            CheckProduct(role != "B" || myKeysBefore - myKeysAfter == 1,
                "the door opener pays exactly one key on " + role);
            // 判据③ 其余端只开不扣（裁定原话）：A/C/D 的钥匙数**一个都不许动**。
            CheckProduct(role == "B" || myKeysAfter == myKeysBefore,
                "a non-opener pays nothing for the door another end unlocked on " + role);
            // 判据④ 链路真的走的是门锁同步（而不是某端本地原生解锁）：客户端发请求、主机应用并广播、非主机端收到。
            CheckProduct(role != "B" || ProductCounter("doorLockRequests") - doorReqBefore >= 1,
                "the client's key press became an upstream door request on " + role);
            CheckProduct(role != "A" || ProductCounter("doorLockUnlocksApplied") - doorUnlocksBefore >= 1,
                "the host applied the request and broadcast the authoritative state on " + role);
            CheckProduct(role == "A" || ProductCounter("doorLockStatesReceived") - doorRecvBefore >= 1,
                "every non-host end received the authoritative door state on " + role);
            // 判据⑤ 扣钥匙这件事恰好发生一次、且只在开门者身上（计数器增量口径，进程级累计 ⇒ 只比增量）。
            CheckProduct(ProductCounter("doorLockKeysCharged") - doorChargedBefore == (role == "B" ? 1 : 0),
                "exactly the opener charged its own key through the door-lock path on " + role);
        }
```

配套（同一批，**建议但非必须**）：

```csharp
        // `tests/FourPlayerFoyerScenario.cs:26` 的 `ProductCounter` 只读 `long`；
        // `DoorLockDiagnostics()` 是**私有字符串方法**（`src/EtgMultiplayerDoorLock.cs:937`，目前全仓无调用），
        // 用 `LocalContentFingerprintProbe` 的同款反射调它，把一行现场读数带进观测（死代码就此变活）。
        private string ProductValue(string name)   // 若 `FourPlayerFoyerScenario.cs:32` 的 ProductValue 已够用则不必新增
        {
            System.Reflection.MethodInfo method =
                typeof(EtgMultiplayerPlugin).GetMethod(name, Hidden);
            if (method == null) return "?";
            try { return Convert.ToString(method.Invoke(mod, null)); } catch { return "error"; }
        }
```

> **`ProductValue` 撞名提醒**：`tests/FourPlayerFoyerScenario.cs:32` 已有 `private string ProductValue(string name)`（**读字段**）。
> 落地时**不要**新增同名重载（C# 允许但会让调用点语义变模糊）——直接复用字段版，
> 另起一个名字（例如 `ProductDiagnosticLine(string privateMethodName)`）专读私有方法。

### ④ 验证方式

1. **编译 + 自检**（不启游戏，验收轮结束后才跑）：
   ```powershell
   multiplayer_mod/tests/run_four_player.ps1 -Scenario dungeon -CaseSet T10-01 -CompileOnly
   ```
   期望：`R1_FIXTURE_COMPILE_OK`（夹具编译必须过；`-DeployOnly` **不编译夹具**，见常驻规则 R2）。
2. **单用例实跑**（四端，带候选 profile）：
   ```powershell
   multiplayer_mod/tests/run_four_player.ps1 -Scenario dungeon -CaseSet T10-01 -LaunchGame -CandidateProfile <候选>
   ```
   期望在每端 `result.log` / `dungeon-<role>.tsv` 里：
   - 四端都出现 `PRODUCT-PASS the key door one teammate unlocked is open on this end too`；
   - B 端出现 `PRODUCT-PASS the door opener pays exactly one key on B`；
   - A/C/D 出现 `PRODUCT-PASS a non-opener pays nothing …`。
3. **逐端原始读数**（判据之外的取证）：
   ```
   grep -a "door-lock-team\|door-lock-keys\|door-lock-eligible" <run>\<role>\*.tsv
   ```
   `door-lock-team` 四行必须都是 `locked=0`（这也是 §3 的一条 must-agree 行）；`door-lock-keys` 允许逐端不同（设计如此）。
4. **产品日志级旁证**（可选，很强）：`src/EtgMultiplayerDoorLock.cs:559-576` 的 `PublishDoorState` 会在 `:573-574`
   打 `DOOR: key=<id> locked=0 unlockedBy=1 ends=4 …`（`DOOR:` 行的格式真源 = `src/EtgMultiplayerDoorLockWire.cs:244-260` 的
   `public static string Describe(int doorId, byte state, byte unlockedBy, int ends, byte doorClass, byte lockMode, string extra)`），
   主机端 log 里应**恰好一条** `unlockedBy=1`（B 的槽位），客户端 log 里应有一条 `txn=<非0> charged=0/1`。
   ```
   grep -a "DOOR: " <run>\A\*.log
   ```
5. **R3（每跑必看卡顿）**：本轮照样看 `STUTTER role=… p95/max` 与 `stutter-summary.csv`（见常驻规则 R3），
   本阶段会多出一次 `ForceBecomeLockedDoor()` 与两个 `CoordinatedStage` ⇒ 关注 `max` 尖峰是否出现在该阶段。

### ⑤ "能红"的反例设计（这是本项最需要交代的部分）

反例**不需要改夹具**：产品自己就有开关 `Gameplay/DoorLockSync`（`src/EtgMultiplayerMod.cs:762-764`，
`doorLockSyncEnabled`）。关掉它 ⇒ 前缀一律放行 ⇒ B 走**原生**路径**只开自己那扇门、只扣自己一把钥匙**（= 裁定前的行为）。

| 步骤 | 命令 | 期望（这就是"断言能红"的证明） |
|---|---|---|
| 1 基线 | `run_four_player.ps1 -Scenario dungeon -CaseSet T10-01 -LaunchGame` | `FOUR-PLAYER-PASS`；四端 `door-lock-team locked=0` |
| 2 反例 | 把 `BepInEx\config\com.local.etg.multiplayer.cfg` 的 `DoorLockSync` 改成 `false`（**四端读同一份 cfg**，写的是源码生成的那一份；改完再跑，让 runner 把它当新基线备份）后重跑同一条命令 | 期望 **A/C/D 三端** `PRODUCT-FAIL the key door one teammate unlocked is open on this end too`（它们的门还锁着）+ `PRODUCT-FAIL a non-opener pays nothing…`（它们的钥匙被原生路径扣掉）+ `PRODUCT-FAIL the client's key press became an upstream door request`（B 端 `doorLockRequests` 增量为 0）；整体 `product=FAIL`，`exit 1` |
| 3 还原 | 把 `DoorLockSync` 改回 `true` | 再跑一次回到第 1 步结果 |

- 第 2 步还同时证明了**判据④**是有效的（`doorLockRequests` 增量为 0 ⇒ 说明链路没走门锁同步），
  这条比"门锁着"更能区分"产品没同步"与"同步了但落地失败"。
- 如果第 2 步**仍然全绿**，说明断言写错了（例如只断言了开门者那一端）——按上面 ③ 的写法不可能全绿，
  因为 A/C/D 的 `WaitForProduct` 只等**自己**那扇门。

**夹具自身的单元级反例**（更便宜、可离线）：`tests/TestDungeonFacilityCases.cs` 的 FIXTURE-01 范式
（正例 → 反例 → 恢复，`:23-35`）可以照抄一条"读同一具身体、把 `isLocked` 拷到复制体上"的离线对拍——
**不必需**，因为 §1 的判据依赖真实的四端网络路径，离线对拍证明不了门锁同步。

### ⑥ 前置条件 / 风险

| # | 条件/风险 | 处置 |
|---|---|---|
| 1 | **门必须能变锁门**：`door == null`（今天不会，`door-census` 实测 `doors=17` 且四端一致）、`IsSealed`、`Mode != COMPLEX`、`LockAnimator != null`（已被别人开过） | ③ 里的 `doorLockEligible` 生效前先判，不成立就 `Check(false, …)` ⇒ `infra=INVALID`，**不伪装通过** |
| 2 | **`LockAnimator == null` 是必要条件**，否则 `OnEnteredRange`（`decompiled/DungeonDoorController.cs:1262-1270`）会去碰空引用 | 已写进 `doorLockEligible` |
| 3 | **主机侧距离判据**：请求者必须在门心 6 单位内，而主机读的是**远端同步位置** `netPos`（`src/EtgMultiplayerLifecycle.cs:260-285`，含 1.5s 新鲜度） | ③ 里让**主机自己**等到 `netPos` 进范围再放行；`CoopSlotConnected` 要求 `remote.lastRx < PeerTimeout` |
| 4 | **B 必须是客户端**（`role != "A"`）。若 `-RoleCount` 小于 3 或 B 端槽位不是 1（`remotePlayers[1]`）⇒ 等待会超时 | 本用例在 `RoleCount=4` 下跑（`TestCaseCatalog.Select:504` 已强制 4 端：`entry.CaseId != "HUB-01"` 时 `roleCount != 4` 直接抛） |
| 5 | **钥匙数不被产品同步**（现场复核：`grep -rn KeyBullets src/*.cs` 只有门锁/撬锁/恢复三处，没有逐玩家钥匙同步）⇒ 夹具在本端写 2 是安全的 | 若将来产品加了钥匙同步，本条断言要改成"读同步后的权威值" |
| 6 | **原生 `Unlock()` 会销毁锁定外观**（`decompiled/DungeonDoorController.cs:1301-1307` 的 `PlayAndDestroyObject`）⇒ 同一用例内**不能**干净地把门"重新锁上再开一次"（这也是 ③ 只做一扇门、一个开门者的原因） | 若将来要补"主机自己开门"的路径，**另开一个用例/另一扇门**，不要在 T10-01 里重复锁同一扇门 |
| 7 | `ForceBecomeLockedDoor()` 会把门加进 `RoomHandler.unassignedInteractableObjects`，原生交互提示可能出现 | 无害；但**不要**依赖"走进去按交互键"，③ 用的是直接调 `door.Interact(player)`（确定性最好） |
| 8 | 本阶段改变门的终态吗 | 否（绿路径终态 = 门开着，和今天一致）；`caseRestores` 里再加一条幂等回开兜底 |
| 9 | 用例顺序：`T10-01` 在 `TestCaseActions.All()` 里**不是最后一个**（其后还有 T07/T08/T09/HUB-02） | 已核对：后续用例不经过 T10 西门（`T10` 只有 `westDoor` 一个锚点、`flow.json:18` 只有 `T09.EAST→T10.WEST` 一条连边），且终态与今天一致 |

### ⑦ 需用户裁定项（§1）

1. **前置不成立时怎么办**：按 ③ 用 `Check(false, …)` 判 **infra INVALID**（我的建议），还是按仓库既有惯例
   `PHASE-DEGRADED` 只降级、让用例其余部分照跑？（后者会让"门锁这一项"在某些环境下**静默不测**。）
2. **开门者选谁**：本文选**客户端 B**（能覆盖 上行→校验→广播→落地 全链路，信息量最大）。
   要不要**同时**断言"主机自己开门"那条路径（需要第二个门或第二个用例）？
3. **"其余端只开不扣"要不要扩展**：裁定原文只说"其余端只开不扣"，本文按"钥匙数一个不动"判；
   是否要求额外断言 `InfiniteKeys` 时不扣（需要夹具给无限钥匙，属新的夹具能力）？
4. **是否把 `DoorLockDiagnostics()` 反射进观测**（把 `src/EtgMultiplayerDoorLock.cs:937` 的死代码变活）——
   如果不要，就在落地时把该私有方法删掉（否则它继续是"没人调用的诊断"）。

---

## §2 `-CaseSet implemented` 选择器（已裁定"加"，`docs/execution-todo-2026-09-19.md:5144`）

### ① 要达成的效果

`-CaseSet` 新增一个按**实现状态**筛选用例的取值 `implemented`：选中**全部已实现用例**（不含 draft），
并且**像 `references`/`baselines` 那样的别名**——不被当成用例 id/tag 去查表（因此不会与任何 tag 撞名）。

### ② 现场事实（`文件:行号` + 逐字原文）

**选择器的真实现状**（唯一实现点；两个 runner 都调这同一个静态方法）：

| 位置 | 逐字原文 |
|---|---|
| `tests/run_four_player.ps1:29-30` | `[string]$RoomSet = 'all',` / `[string]$CaseSet = 'facility',`（**无 `ValidateSet`** ⇒ 不需要改参数块） |
| `tests/run_four_player.ps1:76-80` | `if ($Scenario -eq 'dungeon' -or $Isolated -or $CompileOnly) {` / `& (Join-Path $PSScriptRoot 'run_r1_dungeon.ps1') -Scenario $Scenario -RoleCount $RoleCount ` … `-CaseSet $CaseSet …`（**原样转发**） |
| `tests/run_four_player.ps1:339-340` | `'-etgm-four-roomset', $RoomSet,` / `'-etgm-four-caseset', $CaseSet,`（**非 dungeon 场景只把它透传给夹具**） |
| `tests/run_r1_dungeon.ps1:7-8` | `[string]$RoomSet = 'all',` / `[string]$CaseSet = 'facility',` |
| `tests/run_r1_dungeon.ps1:306-307` | `$requireImplemented = (-not $CompileOnly) -and (-not $AllowDraftCases)` / `$selection = @([TestCaseCatalog]::Select($RoomSet, $CaseSet, $TestLayout, $RoleCount, $requireImplemented))` |
| `tests/run_r1_dungeon.ps1:309-311` | `Write-NewJson (Join-Path $inputs 'selected-cases.json') @($selection \| ForEach-Object {` / `[pscustomobject]@{id=$_.CaseId; room=$_.RoomId; implemented=$_.Implemented; suite=$_.Suite; budgets=$_.Budgets}` |
| `tests/run_r1_dungeon.ps1:180-182` | `if ($FacilityCheck -ne 'normal' -and ($Scenario -ne 'dungeon' -or $CaseSet -ne 'facility')) {` / `throw 'FacilityCheck self-tests require Scenario=dungeon and CaseSet=facility.'`（**不受影响**：新取值只在 `Scenario=dungeon` 下有意义） |
| `tests/run_r1_dungeon.ps1:324-326` | `if ($CompileOnly) {` … `Write-Output "R1_FIXTURE_COMPILE_OK; INPUTS_VALIDATED; GAME_NOT_LAUNCHED; selected=$($selection.Count)"`（**离线可验证**的出口） |
| `tests/run_r1_dungeon.ps1:536` | `# （`tests/TestCaseCatalog.cs:478`）`（**注释里的行号已过期**：`facility` 早返回现在是 `:487` ⇒ 本批顺手改掉） |

| `tests/TestCaseCatalog.cs:473` | `public static CaseEntry[] Select(string roomSet, string caseSet, string layout, int roleCount, bool requireImplemented)` |
| `tests/TestCaseCatalog.cs:487` | `if (string.Equals(caseSet, "facility", StringComparison.OrdinalIgnoreCase)) return new CaseEntry[0];` |
| `tests/TestCaseCatalog.cs:488-490` | `string suite = string.Equals(caseSet, "references", StringComparison.OrdinalIgnoreCase) ? "reference"` / `: string.Equals(caseSet, "baselines", StringComparison.OrdinalIgnoreCase) ? "baseline" : null;` / `string[] caseTokens = suite != null ? new string[0] : SelectionTokens(caseSet, cases, "CaseSet");` |
| `tests/TestCaseCatalog.cs:501` | `if (!roomMatch \| !caseMatch \| (suite != null && entry.Suite != suite)) continue;` |
| `tests/TestCaseCatalog.cs:506-507` | `if (requireImplemented && !entry.Implemented)` / `throw new InvalidOperationException("NOT_IMPLEMENTED full contract: " + entry.CaseId);` |
| `tests/TestCaseCatalog.cs:524-537` | `private static string[] SelectionTokens(string value, HashSet<string> allowed, string parameter)` … `throw new ArgumentException(parameter + " unknown/duplicate selector: " + tokens[i]);` |

**用例清单的真源**（回答"清单来源"）：

- 用例清单 = **`tests/TestCaseCatalog.cs` 的 `All()`**（`Add(...)` 38 条；`Configure(...)` 定 suite/anchors），
  执行顺序 = **`tests/TestCaseActions.cs` 的 `All()`**（`Select` 末尾 `:513-520` 按它排序）。
- `tests/r1-fixture-sources.txt` **不是**用例清单：它是**夹具源文件清单**（被 `run_r1_dungeon.ps1:183-190` 读来做编译与
  受保护输入哈希）。注意 `TestCaseCatalog.cs` / `TestCaseActions.cs` / `TestCaseSchema.cs` 同时进
  **两组源列表**：`$sources`（夹具 DLL）与 `$toolSources`（`run_r1_dungeon.ps1:192-198` → `R1FaultRuntime.dll`），
  所以 runner 里的 `[TestCaseCatalog]::Select` 走的是 **tool 副本**，与夹具内的副本同源。
- `-Scenario shots/boss/…` 那一侧的 `RunXxxCase` 命名（`tests/FourPlayerShotsScenario.cs` 等）与本选择器**无关**：
  `grep -rn "etgm-four-caseset" tests/*.cs` ⇒ 只有 `tests/TestDungeonScenario.cs:36` 一处读它 ⇒
  非 dungeon 场景下 `-CaseSet` 是**惰性**的（透传但不消费）。

**今天的取值集合**：`facility`（返回空，`:487`）、`references`→suite `reference`、`baselines`→suite `baseline`、
`all`（空 token = 全选，`SelectionTokens:527`）、其余按 `,` 切分的**用例 id 或 mechanism tag**。
**数量基线**（本次现场统计）：`Add(...)` 共 **38** 条，其中末位布尔 `, true);` **11** 条 / `, false);` **27** 条；
且 `ValidateContract`（`:417`）强制 `Implemented == (Suite != "draft")` ⇒ 今天 `implemented` ≡ `reference|baseline|regression` = **11** 个用例。
`"implemented"` **不是**任何用例 id、也不是任何 tag（现场核对：`grep -n '"implemented' tests/TestCaseCatalog.cs` 零命中）⇒ 无撞名风险。

### ③ 最小 diff 草案

**改动 1（唯一必需）**：`tests/TestCaseCatalog.cs`

```csharp
        string[] roomTokens = SelectionTokens(roomSet, rooms, "RoomSet");
        if (string.Equals(caseSet, "facility", StringComparison.OrdinalIgnoreCase)) return new CaseEntry[0];
        // 按**实现状态**筛选（裁定 2026-09-20：`-CaseSet implemented` 已定案"加"）：
        // 与 `references`/`baselines` 同类——是**别名**，不参与 `SelectionTokens` 的 id/tag 查表，
        // 因此拼错（`implementedx`）仍然按原有口径抛 "unknown/duplicate selector"。
        bool implementedOnly = string.Equals(caseSet, "implemented", StringComparison.OrdinalIgnoreCase);
        string suite = string.Equals(caseSet, "references", StringComparison.OrdinalIgnoreCase) ? "reference"
            : string.Equals(caseSet, "baselines", StringComparison.OrdinalIgnoreCase) ? "baseline" : null;
        string[] caseTokens = (suite != null || implementedOnly)
            ? new string[0] : SelectionTokens(caseSet, cases, "CaseSet");
```
（原 `:487-490` 四行 → 六行；其余不动。）

```csharp
            if (!roomMatch || !caseMatch || (suite != null && entry.Suite != suite)) continue;
            if (implementedOnly && !entry.Implemented) continue;   // 新增一行：draft 不进这个集合
```
（原 `:501` 一行后加一行。）

**改动 2（证明"选择器真的生效"的可打印口径）**：`tests/run_r1_dungeon.ps1`，插入到 `:311`（`selected-cases.json` 写完）**之后**、
`:313` 之前 —— **必须在这里**，因为 `-CompileOnly` 会在 `:324-326` 就结束、根本走不到 `:528-551` 的 `R1-CASES` 行：

```powershell
    if ($Scenario -eq 'dungeon') {
        # 选择器取证：总数/选中/其中已实现/被排除，一行可 grep（-CompileOnly 也打）。
        $catalogTotal = @([TestCaseCatalog]::All()).Count
        $selectedImplemented = @($selection | Where-Object { $_.Implemented }).Count
        Write-Output ("R1-SELECTION caseSet={0} roomSet={1} selected={2} implemented={3} draft={4} catalogTotal={5} excluded={6}" -f `
            $CaseSet, $RoomSet, @($selection).Count, $selectedImplemented,
            (@($selection).Count - $selectedImplemented), $catalogTotal,
            ($catalogTotal - @($selection).Count))
    }
```

**改动 3（同批顺手，1 行注释）**：`tests/run_r1_dungeon.ps1:536` 的 `` `tests/TestCaseCatalog.cs:478` `` → `` `tests/TestCaseCatalog.cs:487` ``。

**改动 4（可选，但这是"选到/排除"的最硬证据）**：`tests/test_r1_runner_contracts.ps1` 加第 7 个 probe：

```powershell
    $implemented = Probe 'implemented' @('-CaseSet','implemented') 0 'COMPILE_OK' ''
    $implCases = @(Get-Content -LiteralPath (Join-Path $implemented 'inputs\selected-cases.json') -Raw -Encoding UTF8 | ConvertFrom-Json)
    $implLog = Get-Content -LiteralPath (Join-Path $output 'implemented.log') -Raw -Encoding UTF8
    $implOk = $implCases.Count -eq 11 -and @($implCases | Where-Object { -not $_.implemented }).Count -eq 0
    $implOk = $implOk -and @($implCases | Where-Object { $_.id -eq 'T01-01' }).Count -eq 0          # draft 必须被排除
    $implOk = $implOk -and @($implCases | Where-Object { $_.id -eq 'T10-01' }).Count -eq 1           # 已实现必须在
    $implOk = $implOk -and $implLog -match 'R1-SELECTION caseSet=implemented roomSet=all selected=11 implemented=11 draft=0 catalogTotal=38 excluded=27'
    $results.Add([pscustomobject]@{name='implemented'; passed=$implOk; exitCode=0; run=$implemented; reason=''})
```
并把同一文件 `:66` 的 `$ok = $results.Count -eq 6 …` 改成 `-eq 7`。
（`Probe` 在 `:27-37` 只把 exit/infra/reason 纳入 `passed`，所以这里手工把"用例集合"这条判据补上；
`implemented.log` 由 `Probe` 在 `:32` 写出，可直接读。）

**两个 runner 的参数块都不用改**：`CaseSet` 两边都是 `[string]`（无 `ValidateSet`），转发在 `run_four_player.ps1:77`。

### ④ 验证方式

```powershell
# 1) 选择器本身（离线，零游戏进程；这也是能进 CI 的那条）
multiplayer_mod/tests/run_r1_dungeon.ps1 -Scenario dungeon -CaseSet implemented -CompileOnly -OutputDirectory build/next-round/sel-impl
#   期望 stdout: R1-SELECTION caseSet=implemented roomSet=all selected=11 implemented=11 draft=0 catalogTotal=38 excluded=27
#   期望文件: build/next-round/sel-impl/inputs/selected-cases.json 恰好 11 条、每条 implemented=true、无 draft 用例
# 2) 与既有别名对拍（证明"implemented ⊇ references ⊇ baselines"）
multiplayer_mod/tests/run_r1_dungeon.ps1 -Scenario dungeon -CaseSet references -CompileOnly -OutputDirectory build/next-round/sel-ref
#   期望 R1-SELECTION … selected=7（HUB-01/HUB-02/FIXTURE-01/T04-01/T05-02/T06-03/T10-01）
# 3) 房间相交（证明它不是"全选"的别名）
multiplayer_mod/tests/run_r1_dungeon.ps1 -Scenario dungeon -RoomSet T10 -CaseSet implemented -CompileOnly -OutputDirectory build/next-round/sel-impl-t10
#   期望 selected=1（T10-01）
# 4) 拼错仍然要红（回归既有契约）
multiplayer_mod/tests/run_r1_dungeon.ps1 -Scenario dungeon -CaseSet implementedx -CompileOnly -OutputDirectory build/next-round/sel-typo   # 期望 exit 2 + reason 含 implementedx
# 5) 既有契约测试整体（它已经包含 -CaseSet references / TYPO 两条）
multiplayer_mod/tests/test_r1_runner_contracts.ps1
#   期望 R1_RUNNER_CONTRACTS pass=True（加了改动 4 之后是 7 条）
```

### ⑤ "能红"的反例设计

| 反例 | 做法 | 期望红在哪 |
|---|---|---|
| 忘了把 `implemented` 当成别名 | 只加 `if (implementedOnly && !entry.Implemented) continue;`、不改 `caseTokens` 那一行 | `SelectionTokens` 立刻抛 `CaseSet unknown/duplicate selector: implemented` ⇒ `run_r1_dungeon.ps1` catch → `infra=INVALID`、exit 2（改动 4 的 probe 会红） |
| 忘过滤 draft | 删掉 `if (implementedOnly && !entry.Implemented) continue;` | `selected=38`（不是 11），改动 4 的三条断言全红；`R1-SELECTION … draft=27` 一眼可见 |
| 过滤方向写反 | 把 `!entry.Implemented` 写成 `entry.Implemented` | `selected=27`（全是 draft）、`implemented=0`，probe 红 |
| 把 `implemented` 做成 `[ValidateSet]` 之外的硬编码字符串 | 在 `run_four_player.ps1` 里另写一份选择逻辑 | 夹具侧 `TestDungeonScenario.cs:54` 的 `Select(roomSet, caseSet, …)` 与 runner 选择**分叉** ⇒ 四端与 runner 选的用例集合不一致（`R1-CASES selected=… executed=…` 不等）⇒ 用"runner 选择 vs 夹具实际执行"对拍即可红 |

### ⑥ 前置条件 / 风险

1. **`TestCaseCatalog.cs` 被编译两次**（夹具 DLL + `R1FaultRuntime.dll`，`run_r1_dungeon.ps1:192-198`）⇒ 改一处两边同时生效，
   但也意味着**改了源就改了受保护输入的哈希**：本批必须走 `build/make_candidate.ps1` 出新候选再跑（常驻规则 R2）。
2. **`Select` 的语义边界**：`implemented` ≡ 今天的 `references|baselines|regression`（因为 `ValidateContract:417` 把
   `Implemented` 与 `Suite != draft` 绑死）。所以这个选择器今天**不会**选出新集合；它的价值是"一个跨房间的、语义化的全量已实现集合"
   与"将来 suite 细分后仍然对的入口"。若用户期望的是"比 11 更多"，那需要先改 `ValidateContract` 那条约束（**不建议**，它正是防"draft 混进已实现"的闸）。
3. **`-RoomSet` 与 `-CaseSet` 是交集**（`:501` 的 `roomMatch && caseMatch`）⇒ `implemented` 不是"忽略房间"。
4. **`-AllowDraftCases` / `-CompileOnly` 下 `requireImplemented=false`**（`:306`）⇒ 只有 `implemented` 能在这两种模式下
   仍然拿到"只要已实现"的集合；`-CaseSet all -AllowDraftCases` 会把 27 个 draft 一起选走。
5. **零用例门禁**（`:539-541`）：`implemented` 若在某个 `-RoomSet` 下选空会判 `infra=INVALID`（`NO_CASES_SELECTED`），
   这是既有正确行为、不要改。

### ⑦ 需用户裁定项（§2）

1. **`-CaseSet implemented` 是否要求与 `references` 完全一致**（今天恰好一致：11 个）——如果将来 `Suite` 拆得更细，
   要不要在 `-CompileOnly` 的 `R1-SELECTION` 行上加一条硬断言（`selected == catalogTotal - draft`）？
2. **要不要把 `implemented` 也接进 `run_four_player.ps1` 的非 dungeon 分支**（`:339-340`）——现状是透传给夹具、
   而夹具只有 `TestDungeonScenario` 读它 ⇒ 其它场景**静默无效**。是否需要一个"给了 `-CaseSet` 但场景不消费"的告警？
3. **改动 4（改 `test_r1_runner_contracts.ps1` 的 probe 数 6→7）**是否本批一起做（会动既有契约测试的期望值）。

---

## §3 回归盲区补门：`cross-end` 表**要判分** + 断言**要读 `spriteId/clip/frame`**

### ① 要达成的效果

两件事一起做（它们是一对：判分需要"能判的量"，而今天表里的身体类读数只有布尔量）：

- **(A) `cross-end-observations.tsv` 从"归档表"升级为"判据表"**：每个 `kind` 按口径分流
  `must-agree`（四端必须逐字相同）/ `per-end`（设计上逐端不同——含"夹具消息级"如 `product-pass`，必须写明依据），
  并**逐行打印判定**；`must-agree` 出现 `DIVERGE` ⇒ 整个 run 不能判 `FOUR-PLAYER-PASS`。
  （**默认严**：只有明确列进 `per-end` 白名单的 kind 才豁免，新增观测不会悄悄变成"不判"。）
- **(B) 断言真的读 `spriteId/clip/frame`**：今天身体/弹丸/幽灵的读数里只有一个布尔 `sprite=True/False`
  （`tests/ScenarioOracle.cs:260-264`），"四端画的是不是同一张图/同一个动作"**根本没被比对**；
  同时 `tests/TestCaseCatalog.cs:103` 声明了 `animClip` 观测字段，而**全仓没有任何代码产生或读取它**。

### ② 现场事实（`文件:行号` + 逐字原文）

**(A) 表的产出链**

| 位置 | 逐字原文（节选） |
|---|---|
| `tests/ScenarioCoordinator.cs:431-439` | `private void WriteObservationJournal()` … `lines.Add("ordinal\tkey\tkind\tsubject\tmonotonicSeconds\tfacts");`（每端每用例一份 `<caseId>-<ord>-observations.tsv`，列名在此） |
| `tests/run_r1_dungeon.ps1:645-647` | `# 四端观测对照（R1 的"四端对照"要求）：把每个端自己写下的 `*-observations.tsv`` / `# 按 (case, key) 对齐，逐 key 打印同值/异值；全表落 `cross-end-observations.tsv`。` / `# 只对下面这份**关注键**清单打印逐行结论（其余键太多会淹没日志），但总是写全表。` |
| `tests/run_r1_dungeon.ps1:648-660` | `$crossEndKeys = @('trap-state', 'hanging-state', …)`（**只决定"打印哪几行"**，不决定判分） |
| `tests/run_r1_dungeon.ps1:684-685` | `$crossEndRows += [pscustomobject]@{case=$name; kind=$key; ends=$facts.Count` / `distinct=$distinct.Count; verdict=$verdict; facts=($distinct -join ' \|\| ')}`（**列名 = case/kind/ends/distinct/verdict/facts**） |
| `tests/run_r1_dungeon.ps1:693-698` | `$crossEndRows \| Export-Csv -LiteralPath (Join-Path $run 'cross-end-observations.tsv') …` / `Write-Output ("CROSS-END-TABLE rows={0} agree={1} diverge={2} file=cross-end-observations.tsv" -f …)` |
| `tests/run_r1_dungeon.ps1:627-629` | `Write-NewJson (Join-Path $run 'result.json') ([ordered]@{schema=2; run=$run; infraResult=$infra; productResult=$productResult` …（**写在 `finally` 里**） |
| `tests/run_r1_dungeon.ps1:756-759` | `if ($infra -eq 'PASS' -and $productResult -eq 'PASS') { Write-Output "FOUR-PLAYER-PASS $run" }` / `if ($infra -notin @('PASS','COMPILE_OK')) { exit 2 }` / `if ($productResult -eq 'FAIL') { exit 1 }` / `exit 0` |

**两条结构性缺陷（判分前必须先认下来）**：

1. **同 kind 多次 `Observe` ⇒ 表里只留最后一次**（`tests/run_r1_dungeon.ps1:676-677` 的 `$groups[$row.kind][$role] = [string]$row.facts` 是**覆盖写**）。
   实测依据：`fireplace` 在夹具里有 **3 个** `Observe` 站点（`tests/TestDungeonEffectsCases.cs:5365`、`:5409`、`:5417`），
   完整基线 run 里该 kind 只有**一行**（值是 `phase=after …`）⇒ 前面两个站点的读数被丢掉。
   ⇒ **判分口径要求"一个 kind 一行、facts 形状唯一"**；多站点要么改名（如 `fireplace-baseline/watered/after`），要么合并成一条。
2. **`infra=INVALID` 的跑批也照样打 `CROSS-END-TABLE`**：`build/four-player/r1-20260920-211442-827`（`infra=INVALID`，
   只跑了 1 个用例就被砍断）仍然产出 29 行表，其中 `fireplace DIVERGE`（distinct=3）**不是产品差异**，
   而是"有的端跑完了、有的端在 `:5391-5397` 提前 `yield break`"造成的**未完成读数**（逐端原始行：A/B/D 各 2 条 `fireplace`、
   C 1 条 + 1 条 `fireplace-degraded`）。⇒ 判分必须**先看用例是否完成**，否则会把"跑批被砍断"记成产品回归。
   （**结论**：本文的分类表**只**用完整 run `r1-20260920-202522-628`（40 行 / 25 AGREE / 15 DIVERGE）做基线。）

**(B) 身体形态读数的现状**

| 位置 | 逐字原文（节选） |
|---|---|
| `tests/R1EventJournal.cs:153-178` | `public sealed class R1BodyFacts` … `public bool validSprite;`（**只有布尔**，没有 `spriteId`/`clip`/`frame`） |
| `tests/R1EventJournal.cs:168-172` | `public bool Visible` / `{ get { return exactBody && active && rendererEnabled && materialPresent && texturePresent` / `&& validSprite && vertices >= 4 && alpha > 0.001f; } }`（`Visible` 的全部判据） |
| `tests/ScenarioOracle.cs:220-244` | `public static R1BodyFacts Body(tk2dBaseSprite body, SpeculativeRigidbody rigidbody)` … `f.validSprite = body.Collection != null && body.Collection.spriteDefinitions != null` … （**没有读 `spriteId` 的值、没有读动画**） |
| `tests/ScenarioOracle.cs:260-264` | `public static string DescribeBody(R1BodyFacts f)` / `return "path=" + f.path + " instance=" + f.instanceId + " visible=" + f.Visible + " dangerous=" + f.Dangerous` / `+ " sprite=" + f.validSprite + " renderer=" + f.rendererEnabled + " texture=" + f.texturePresent` / `+ " vertices=" + f.vertices + " pixels=" + f.pixelColliders;` |
| `tests/ScenarioOracle.cs:146-164` | `public static bool GhostBodyVisible(GameObject ghost, out string detail)` … `R1BodyFacts facts = Body(body, ghost.GetComponent<SpeculativeRigidbody>()); detail = DescribeBody(facts); return facts.Visible;` |
| `tests/TestDungeonPlayerWeaponCases.cs:22-25` | `string name = "pose-" + leg;` / `WriteOnce(Path.Combine(directory, currentCaseKey.Replace('/', '_') + "-" + name + ".txt"),` / `player.transform.position.x.ToString("R", CultureInfo.InvariantCulture) + "\t"` / `+ player.transform.position.y.ToString("R", CultureInfo.InvariantCulture));` |
| `tests/TestDungeonPlayerWeaponCases.cs:35-41` | `yield return WaitForProduct("body follows independently sampled native position " + other, delegate` / `{ GameObject ghost = Map("ghosts")[slot] as GameObject; string detail;` / `return ScenarioOracle.GhostBodyVisible(ghost, out detail)` / `&& ((Vector2)ghost.transform.position - native).sqrMagnitude <= 0.09f; }, 3f);`（**T01-01 对远端身体的全部断言 = 可见 + 位置**） |
| `tests/TestCaseCatalog.cs:103` | `"none", 90f, "SameRoomReset", "slot,character,x,y,bodyVisible,shadowVisible,animClip", false);`（T01-01 的观测 schema **声明了 `animClip`**） |

**`animClip` 从未被实现**（现场复核，这是本节的"盲区证据"）：

```
grep -rn "animClip" tests/*.cs src/*.cs   ⇒  只有 tests/TestCaseCatalog.cs:103（声明处）
```

（`ObservationSchema` 这一列只写进 `case-catalog.tsv`（`tests/TestCaseCatalog.cs:66`）、**全仓无人校验**：
`grep -rn "ObservationSchema" tests/*.cs tools/*.cs` 只有定义/写盘/赋值三处。）

**仓库里已有的"形态身份"口径（照抄它，别另立一套）**：

| 位置 | 逐字原文（节选） |
|---|---|
| `tests/FourPlayerLifecycleScenario.cs:3625-3640` | `// 这一端**画出来的**形态：sprite 集合 + spriteId 是"哪一张图"，clip/frame 是它在动画里的位置。` … `private static string DrawnFormOf(AIActor actor)`（`:3627`）… `string form = SpriteCollectionOf(actor) + "#" + actor.sprite.spriteId;`（`:3630`）… `form += "/" + animator.CurrentClip.name + ":" + animator.CurrentFrame;` |
| `tests/FourPlayerLifecycleScenario.cs:3790-3791` | `// 观测窗：逐帧记"这一端画出来的形态"，按出现顺序去重。形态是 (collection, spriteId)，动画位置` / `// 只在第一条读数里带（它每帧都在变，不能当身份）。` |
| `tests/FourPlayerLifecycleScenario.cs:3811-3820` | `string form = FormNameOf(drawn); if (!forms.Contains(form)) forms.Add(form);` … `string clip = animator.CurrentClip.name; if (!clips.Contains(clip)) clips.Add(clip);` |
| `tests/TestDungeonEffectsCases.cs:6185-6223` | `string spriteId = "-", collection = "-", clip = "-", frame = "-", position = "-";` … `spriteId = body.spriteId.ToString(CultureInfo.InvariantCulture);` … `clip = anim.CurrentClip.name; frame = anim.CurrentFrame.ToString(CultureInfo.InvariantCulture);`（`SampleBodies` 已经在**记**这些字段，只是**没有断言**） |
| `src/EtgMultiplayerMod.cs:3519-3527` | `bool clipChanged = p.clipIndex < clips.Length && anim.CurrentClip != clips[p.clipIndex];` / `bool drifted = !clipChanged && anim.CurrentClip != null && Mathf.Abs(anim.CurrentFrame - p.clipFrame) > 2;`（**产品自己的重同步阈值 = 2 帧**，远端姿态落地真源） |
| `src/EtgMultiplayerMod.cs:500-501` | `public byte clipIndex;` / `public byte frameIndex;`（线上真的带 clip/frame） |
| `src/EtgMultiplayerMod.cs:3140-3145` | `if (st.clipIndex >= pa.Library.clips.Length) { invalid = true; break; }` … `tk2dSpriteAnimationFrame frame = clip.frames[frameIndex];`（按 (clip, frame) 落到 `spriteId`） |

### ③ 最小 diff 草案

#### (A) 判分（`tests/run_r1_dungeon.ps1`，两处）

**A-1：把 `result.json` 与 `R1_RESULT` 的写入下移**（否则判分结果进不了产物，见 ② 的 `:627-629`）：

```
- 删除 `:627-629`（finally 里的 `Write-NewJson (Join-Path $run 'result.json') (…)`），
- 删除 `:631`（`Write-Output "R1_RESULT …"`），
+ 把这两段**原样**粘贴到 `:754`（`}`，即 cross-end 大块结束）之后、`:756`（`FOUR-PLAYER-PASS`）之前。
```
理由：`finally` 在 cross-end 块**之前**执行（`:562-630`），今天 `:756-759` 的退出码用的是**判分前**的 `$productResult`。
只搬运 10 行、**不需要重新缩进**（两处都在脚本顶层列 0）；**不要**把整块 110 行搬进 `try`（那是 R6 明令禁止的高风险改动）。
副作用：`finally` 里若抛异常，result.json 将不再产出（今天同样在 `:604` 之后才写，等价）。

**A-2：在 `:698` 的 `CROSS-END-TABLE` 行之后插入判分块**：

```powershell
        # ------------------------------------------------------------------
        # 判分（2026-09-20 补门）：`CROSS-END-*` 从此不是"归档表"而是**判据表**。
        # 每个 kind 必须落在三类之一，且**默认是 must-agree**（新增观测不会悄悄变松）：
        #   must-agree —— 同一份层生成数据 / 同一份权威状态 ⇒ 四端必须逐字相同；
        #   per-end    —— **设计上逐端不同**（实例 id、个人份额、时钟、按端视角、夹具消息）⇒ 只归档；
        #   （未列入前两类的 kind 一律按 must-agree 判分；其中不在 `$crossEndKeys` 里的会被计进 unlisted）
        # 分类基线 = 完整跑批 `r1-20260920-202522-628`（40 行 / 25 AGREE / 15 DIVERGE，infra=PASS product=PASS）。
        # **前置**：一个 kind 在夹具里只能有一个 Observe 站点、facts 形状唯一（见 §3⑥ 第 1 条），
        # 且本判分只在"用例真的跑完"的 run 上有意义（未完成的 run 会把截断读成 DIVERGE）。
        $crossEndPerEnd = [ordered]@{
            'cursepot'                  = 'D4：个人份额逐槽不同'
            'conveyor-state'            = '观测含时钟值（逐端秒数不同）'
            'cartturret-state'          = '观测含时钟值（逐端秒数不同）'
            'reward-room'               = 'chest 实例 id 逐端不同（原生实例，不是同一对象）'
            'reward-room-census'        = '同上：现场拾取物集合与实例逐端不同'
            'reward-room-content'       = 'D5/D34：箱内内容=个人份额，四人可以不同'
            'scarf-cross'               = '按端视角取数：A 报自己坐标，其余端报远端 netPos 列表'
            'table-clear'               = '桌面清理的 alive 计数按端口径不同（台账 F.15x 已归档）'
            'trap-family-probe'         = '邻域枚举顺序/命中集合逐端不同（台账 F.15x 已归档）'
            'native-final'              = '逐端 oracle 终态（按端角色不同）'
            'product-pass'              = '夹具消息级，句尾带端名（与"四端一致"无关）'
            'product-fail'              = '同上'
            'frozen-shatter'            = 'P5-25①：host 报表、非 host 报复制体落地情况（按端角色不同）'
            'frozen-shatter-witness'    = '同上：localEnemy 是否在本端存在（按端角色不同）'
            'gunbermuncher-guns'        = 'facts 里含**逐端自己的**枪数前置（夹具读数差，不是产品差）'
            'hanging-state'             = '吊灯下落采样含 NaN/子帧抖动（台账 2026-09-20 已定位为观测抖动，另立跟进项）'
            'door-lock-keys'            = '§1：钥匙/扣减/计数按端角色不同（opener vs 非 opener）'
        }
        $judgedFailures = @()
        $mustAgreeRows = 0; $perEndRows = 0; $unlistedRows = 0
        foreach ($row in $crossEndRows) {
            if ($crossEndPerEnd.Contains($row.kind)) {
                $perEndRows++
                Write-Output ("CROSS-END-JUDGE kind={0} class=per-end expected=either verdict={1} ends={2} distinct={3} result=ARCHIVED" -f `
                    $row.kind, $row.verdict, $row.ends, $row.distinct)
                continue
            }
            if (-not ($crossEndKeys -contains $row.kind)) { $unlistedRows++ }
            $mustAgreeRows++
            $ok = $row.verdict -eq 'AGREE'
            if (-not $ok) { $judgedFailures += $row }
            Write-Output ("CROSS-END-JUDGE kind={0} class=must-agree expected=AGREE verdict={1} ends={2} distinct={3} result={4}" -f `
                $row.kind, $row.verdict, $row.ends, $row.distinct, $(if ($ok) { 'PASS' } else { 'FAIL' }))
        }
        Write-Output ("CROSS-END-JUDGED rows={0} mustAgree={1} perEnd={2} unlisted={3} failures={4}" -f `
            $crossEndRows.Count, $mustAgreeRows, $perEndRows, $unlistedRows, $judgedFailures.Count)
        if ($judgedFailures.Count -gt 0) {
            $productResult = 'FAIL'
            $failureReason += '; CROSS_END_DIVERGED:' + (($judgedFailures | ForEach-Object { $_.kind }) -join ',')
            Write-Output ("CROSS-END-FAIL four ends disagree on " + ($judgedFailures.Count) + " kind(s): " + `
                (($judgedFailures | ForEach-Object { $_.kind + '=' + $_.distinct }) -join ', ') + `
                " (rows in cross-end-observations.tsv; see CROSS-END-JUDGE lines)")
        }
```

> **不新增 `$crossEndMustAgree` 变量**：判分口径就是"**除 `$crossEndPerEnd` 之外的每个 kind 都按 must-agree 判**"
> （默认严、新增观测不会悄悄变松）。`$crossEndKeys`（`:648-660`）**不是** must-agree 集合——它只是"额外逐行打印"的
> 关注键，两者既不等也不互相包含：
> - `$crossEndKeys` 里有一批**已经归到 per-end** 的键（`hanging-state`、`trap-family-probe`、`table-clear`、`cursepot`、
>   `conveyor-state`、`cartturret-state`）⇒ per-end 表**优先**，不会被误判；
> - 反过来，基线里一批 AGREE 的 kind **不在** `$crossEndKeys` 里（`door-census`、`mastery-token`、`native-unseal`、
>   `non-traversal-room-entry`、`hanging-state-target`、`hanging-state-cavein-target`、`shrine-state` 等）⇒ 它们照样按 must-agree 判分。
>
> `unlistedRows` 就是"不在关注键清单里、但因默认严而被判分"的行数，**是给审查用的计数**（基线应为 25 − 关注键里的 must-agree 数）。
> 真正要改的是 `$crossEndKeys` 上面那段注释（现在写的是"只决定打印哪几行"，判分上线后要补一句"其余按 must-agree 判分"）。

**分类基线核对（完整 run `r1-20260920-202522-628`，40 行）**

- `per-end`（上表 17 个 kind 中出现在该 run 的 15 个）：`cursepot, conveyor-state, cartturret-state, reward-room,
  reward-room-census, reward-room-content, scarf-cross, table-clear, trap-family-probe, native-final, product-pass,
  product-fail(未出现), frozen-shatter, frozen-shatter-witness, gunbermuncher-guns, hanging-state` ⇒ 该 run 的 15 条 DIVERGE **全部**落进 `per-end`。
- `must-agree`（该 run 的 25 条 AGREE）：`trap-state, fireplace, door-census, native-component-census,
  patched-native-methods, pathing-family-probe, robotdave-trap-tiers, robotdave-trap-tier-components,
  bundle-prefab-scan, bundle-component-candidates, deferred-trap-diagnostics, shrine-state, mastery-token,
  non-traversal-room-entry, native-unseal, table-clear-degraded, simpleturret-state, simpleturret-degraded,
  hanging-state-cavein, hanging-state-cavein-target, hanging-state-target, gunbermuncher-present,
  gunbermuncher-milestone-pending, gunbermuncher-fed, gunbermuncher-after` ⇒ 25 条，**全绿**。
  ⇒ 判分块落在**同一个候选**上必须给出 `CROSS-END-JUDGED … failures=0`（这是本项的落地验收线）。
- **`ends` 不参与判分**（今天 `native-unseal` 的 `ends=3` 是合法的：主机门未封印时该钩子只在部分端触发）。
  是否要判 `ends == 四端在场数` 见 ⑦-2。
- **本批新增的 kind 落哪一类**（落地时随 §1 一起生效）：
  - `door-lock-team`（只报 `locked=0/1`）⇒ **must-agree**（这正是"全队开启"的跨端形式，不进 `per-end` 表）；
  - `door-lock-eligible`（门属性前置，四端同值）⇒ **must-agree**；
  - `door-lock-keys`（钥匙/扣减/计数器增量）⇒ **per-end**（已在白名单里，opener 与非 opener 按设计不同）；
  - `ghost-form` ⇒ 去掉 `own*` 字段后**must-agree**（见 (B) 的注意事项）。

#### (B) 断言读 `spriteId/clip/frame`（`tests/R1EventJournal.cs` + `tests/ScenarioOracle.cs` + `tests/TestDungeonPlayerWeaponCases.cs`）

**B-1 `tests/R1EventJournal.cs:153-178`（`R1BodyFacts`）** —— 在 `validSprite` 之后加四个字段（身份 + 动画位置）：

```csharp
    public int spriteId = -1;
    public string collection = "";
    public string clip = "";
    public int frame = -1;
```

**B-2 `tests/ScenarioOracle.cs:220-244`（`Body(...)`）** —— 在 `f.validSprite = …` 之后补：

```csharp
        f.spriteId = body.Collection != null ? body.spriteId : -1;
        f.collection = body.Collection != null ? body.Collection.name : "";
        tk2dSpriteAnimator bodyAnimator = body.GetComponent<tk2dSpriteAnimator>();
        if (bodyAnimator == null) bodyAnimator = body.GetComponentInChildren<tk2dSpriteAnimator>();
        if (bodyAnimator != null && bodyAnimator.CurrentClip != null)
        {
            f.clip = bodyAnimator.CurrentClip.name;
            f.frame = bodyAnimator.CurrentFrame;
        }
```
（`using` 已足够：`tk2dSpriteAnimator` 在 `ScenarioOracle.cs` 其它方法里已经用过。）

**B-3 `tests/ScenarioOracle.cs:260-264`（`DescribeBody`）** —— 追加形态字段（**这一行会同时进入所有 `native-*-body*` 观测 ⇒ §3(A) 的 must-agree 行从此对形态敏感**）：

```csharp
            + " vertices=" + f.vertices + " pixels=" + f.pixelColliders
            + " collection=" + f.collection + " spriteId=" + f.spriteId
            + " clip=" + f.clip + " frame=" + f.frame;
```

**B-4 `tests/ScenarioOracle.cs`（在 `GhostBodyVisible` 之后，即 `:165` 附近）新增远端形态读取 + 形态序列采样（照抄 `FourPlayerLifecycleScenario.cs:3790-3827` 的既有口径）**：

```csharp
    // 远端身体"画出来的形态"：`collection#spriteId/clip:frame` —— 与 `FourPlayerLifecycleScenario.DrawnFormOf`
    // 同一口径（`tests/FourPlayerLifecycleScenario.cs:3630`：身份 = (collection, spriteId)，clip 是动作名，
    // frame 每帧都在变、**不能当身份**）。
    public static string GhostDrawnForm(GameObject ghost, out bool visible)
    {
        visible = false;
        if (ghost == null) return "none";
        tk2dBaseSprite body = null;
        foreach (tk2dBaseSprite sprite in ghost.GetComponentsInChildren<tk2dBaseSprite>(true))
        {
            if (sprite == null) continue;
            if (sprite.gameObject.name == "PlayerSprite") { body = sprite; break; }
        }
        if (body == null) return "no-body";
        R1BodyFacts facts = Body(body, ghost.GetComponent<SpeculativeRigidbody>());
        visible = facts.Visible;
        return facts.collection + "#" + facts.spriteId + "/" + facts.clip + ":" + facts.frame;
    }

    // 观测窗内"这一端画出来的形态序列"（按出现顺序去重）：身份集 + clip 集分开返回，
    // 理由同上—— frame 不进身份。返回 false 表示**一个采样都没拿到**（不是"形态一致"）。
    public static bool GhostFormSequence(GameObject ghost, float seconds, out List<string> forms, out List<string> clips)
    {
        forms = new List<string>();
        clips = new List<string>();
        bool any = false;
        System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        watch.Start();
        while (watch.Elapsed.TotalSeconds < seconds)
        {
            bool visible;
            string drawn = GhostDrawnForm(ghost, out visible);
            if (drawn.StartsWith("no-body", StringComparison.Ordinal)) { any = false; break; }
            any = true;
            int slash = drawn.IndexOf('/');
            string form = slash > 0 ? drawn.Substring(0, slash) : drawn;       // collection#spriteId（**不含 frame**）
            if (!forms.Contains(form)) forms.Add(form);
            int colon = drawn.IndexOf(':');
            string clip = slash > 0 && colon > slash ? drawn.Substring(slash + 1, colon - slash - 1) : "noclip";
            if (!clips.Contains(clip)) clips.Add(clip);
        }
        return any;
    }
```

**B-5 `tests/TestDungeonPlayerWeaponCases.cs:22-41`** —— T01-01 的远端身体断言从"可见+位置"升级为"可见+位置+形态"：

```csharp
            string name = "pose-" + leg;
            // 本端自己**画出来的**形态（原生身体，不是副本）：远端必须画出同一个身份集与同一个 clip 集。
            R1BodyFacts own = ScenarioOracle.Body(player.sprite, player.specRigidbody);
            WriteOnce(Path.Combine(directory, currentCaseKey.Replace('/', '_') + "-" + name + ".txt"),
                player.transform.position.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + player.transform.position.y.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + own.collection + "\t" + own.spriteId + "\t" + own.clip);
```
读取侧（原 `:30-34`）：

```csharp
                string[] values = File.ReadAllText(Path.Combine(Path.Combine(root, other),
                    currentCaseKey.Replace('/', '_') + "-" + name + ".txt")).Split('\t');
                Vector2 native = new Vector2(float.Parse(values[0], CultureInfo.InvariantCulture),
                    float.Parse(values[1], CultureInfo.InvariantCulture));
                string wantCollection = values[2];
                string wantSprite = values[3];
                string wantClip = values[4];
```
断言侧（原 `:35-41`）：

```csharp
                yield return WaitForProduct("body follows independently sampled native position and drawn form " + other,
                    delegate
                    {
                        GameObject ghost = Map("ghosts")[slot] as GameObject;
                        bool visible;
                        string drawn = ScenarioOracle.GhostDrawnForm(ghost, out visible);
                        if (!visible) return false;
                        if (((Vector2)ghost.transform.position - native).sqrMagnitude > 0.09f) return false;
                        return drawn.StartsWith(wantCollection + "#" + wantSprite + "/", StringComparison.Ordinal)
                            && drawn.IndexOf(wantClip + ":", StringComparison.Ordinal) > 0;
                    }, 3f);
```
并在同 leg 结束时把**形态序列**记进观测（供 §3(A) 的 must-agree 行使用；`subject` 用远端槽位）：

```csharp
                List<string> forms; List<string> clips;
                if (ScenarioOracle.GhostFormSequence(Map("ghosts")[slot] as GameObject, 0.5f, out forms, out clips))
                    observations.Observe(currentCaseKey, "ghost-form", "slot" + slot,
                        "collection#spriteId=[" + string.Join(",", forms.ToArray()) + "] clips=["
                        + string.Join(",", clips.ToArray()) + "] ownCollection=" + own.collection
                        + " ownSprite=" + own.spriteId + " ownClip=" + own.clip, Time.realtimeSinceStartup);
```
**注意**：`ghost-form` 的一行 facts 含**逐端自己的** `own*` 字段 ⇒ 该 kind 必须落进 §3(A) 的 `per-end` 或先把 `own*` 去掉。
**建议**：只保留 `collection#spriteId=[…] clips=[…]`（去掉 `own*`），这样它是**四端必须一致**的 must-agree 行
（四端都在报"我给每个远端画了什么"）。

**B-6 `tests/TestCaseCatalog.cs:103`**：把 T01-01 的 schema 里那个**从未实现**的 `animClip` 对齐到真实字段名：

```
- "none", 90f, "SameRoomReset", "slot,character,x,y,bodyVisible,shadowVisible,animClip", false);
+ "none", 90f, "SameRoomReset", "slot,character,x,y,bodyVisible,shadowVisible,ghostForm,animClip", false);
```
（`animClip` 保留：它现在是 `GhostFormSequence` 的 `clips` 集；至少让声明与实现对得上。schema 列**无人校验**，
所以这一行是文档级修正，不会让任何门禁变红。）

### ④ 验证方式

```powershell
# 1) 夹具编译（B 系列改动只在夹具/工具源里，必须重编）
multiplayer_mod/tests/run_four_player.ps1 -Scenario dungeon -CaseSet T10-01 -CompileOnly
# 2) 完整单用例实跑（四端），B 的形态断言在这里生效
multiplayer_mod/tests/run_four_player.ps1 -Scenario dungeon -CaseSet T10-01 -LaunchGame -CandidateProfile <候选>
#    期望: 四端 log 有 "PRODUCT-PASS body follows independently sampled native position and drawn form <other>"
#    期望: <run>\<role>\*.tsv 有 kind=ghost-form 行（T01-01 用例）
# 3) 判分口径本身（A 系列）——先离线对拍、再实跑
#    (a) 离线：把判分块临时接到"读旧产物"的路径上（把 $run 指向 r1-20260920-202522-628）不现实；
#        改为**实跑一次**并核对：期望
#        CROSS-END-JUDGED rows=40 mustAgree=25 perEnd=15 unlisted=7 failures=0
#        （与完整基线 r1-20260920-202522-628 的 25 AGREE / 15 DIVERGE 逐行相同；
#          unlisted=7 是"不在 `$crossEndKeys` 里、但因默认严而被判分"的那 7 条：
#          door-census / shrine-state / mastery-token / non-traversal-room-entry / native-unseal /
#          hanging-state-cavein-target / hanging-state-target）
#        然后 grep -a "CROSS-END-JUDGE" <run log> 逐行核对 class/expected/verdict。
#    (b) 与基线的逐行 diff（防"分类把真回归洗掉"）：
#        comm/diff 比较 r1-20260920-202522-628\cross-end-observations.tsv 与 <新run>\cross-end-observations.tsv 的 kind+verdict 两列
#        （必须是"行集相同、verdict 逐行相同"，任何差异都要给出解释）
# 4) result.json 一致性（A-1 的证据）：判分失败时 result.json 的 productResult 必须同时是 FAIL
grep -a '"productResult"' <run>\result.json
```

### ⑤ "能红"的反例设计

| 反例 | 做法 | 期望红在哪 |
|---|---|---|
| **(A) 表会抓到真回归** | 造一个**四端真不一致**的观测：把 §1 的 `door-lock-team` 当作 must-agree 行，用 `DoorLockSync=false` 的反例 run（见 §1⑤） | `CROSS-END-JUDGE kind=door-lock-team class=must-agree expected=AGREE verdict=DIVERGE result=FAIL` + `CROSS-END-JUDGED … failures≥1` + `CROSS-END-FAIL …` + `productResult=FAIL` + `exit 1`（同一 run 里 §1 的逐端断言也会红，两条证据互相印证） |
| **(A) 表把"没跑完"误判成回归** | 人为把 T10-01 跑到一半砍断（今天 `r1-20260920-211442-827` 就是这个状态） | 会看到 `fireplace DIVERGE`、`trap-state DIVERGE` ⇒ **这暴露的是本判分的前置缺陷**：所以落地前必须先加"A 阶段只对完整用例判分"（见 ⑥-1、⑦-3），否则这条反例**在正确实现下也应该红**——这正是要用户在 ⑦ 里裁定的那一条 |
| **(B) 形态断言能红（离线、最便宜）** | 在 `RunPlayerPoseCase` 的 `WaitForProduct` 断言里临时把 `wantClip` 改成 `"not-a-clip"` | 四端立刻 `PRODUCT-FAIL body follows independently sampled native position and drawn form <other> … [deadline expired]` ⇒ 证明该断言真的在读 clip（而不是恒真） |
| **(B) 形态断言能红（真实反例）** | 用 `-RoleCharacters B=PlayerRobot` 之类的**异角色**档：远端画错角色/画错动画时 `collection#spriteId` 与 `clip` 都不匹配 | 同上断言红；这是这条断言存在的**真正理由**（用户报的"同一队友在不同端不同模型/不同动作"） |
| **(B) 别把身份写成 frame** | 若有人把 `forms` 的去重键写成整条 `drawn`（含 `:frame`） | 每次采样都是新形态 ⇒ 四端 `ghost-form` 行必然 DIVERGE（表格立刻红），这正好是"frame 不能当身份"的现场证明（口径见 `FourPlayerLifecycleScenario.cs:3790-3791`） |

### ⑥ 前置条件 / 风险

| # | 条件/风险 | 处置 |
|---|---|---|
| 1 | **一个 kind 只能有一个 Observe 站点、facts 形状唯一**（`fireplace` 今天 3 个站点，见 ② 的第 1 条缺陷） | 落地 A 之前先把多站点 kind 改名或合并（`fireplace` → `fireplace-baseline/watered/after`）；否则判分口径不成立 |
| 2 | **判分只对"用例跑完"的 run 有意义**（run 211442-827 就是反例） | 至少要求：该 kind 的 `ends` 等于在场端数、且 `control\commands.tsv` 里该用例的 arm 有 `OK`（`run_r1_dungeon.ps1:530-533` 已有这套取数范式）；做不到就把本项降级为"只在 `-CaseSet T10-01` 单用例 run 上判分" |
| 3 | **`$crossEndKeys` 的语义会变得含混**：它今天只是"值得逐行打印的关注键"，判分上线后"**没进 per-end 表的一律按 must-agree 判**"——两者既不等也不互相包含 | 落地时把 `:645-647` 那段注释补一句"其余 kind 一律按 must-agree 判分（per-end 白名单见判分块）"；**不要**把 must-agree 也塞进 `$crossEndKeys`（那会把 per-end 键误判） |
| 4 | **A-1 的搬运会影响所有跑批的 `result.json` 写入时机** | 按 R6 纪律做：改完做括号深度扫描（逐行累计 `{`/`}`、各分支回到 0）→ `[Parser]::ParseFile` → **跑一次会走到该分支的场景**（`-CompileOnly -CaseSet references`）确认 `R1_RESULT` 与 result.json 都正常 |
| 5 | **B 系列会让既有断言的文案变化**（`"body follows independently sampled native position "` → `"… and drawn form "`） | `grep -rn "body follows independently" tests/ docs/` 现场复核：只有 `TestDungeonPlayerWeaponCases.cs:35` 一处（文档引用要同步） |
| 6 | **B-3 会让所有 `native-*-body*` 观测变长**：facts 变长 ⇒ `cross-end-observations.tsv` 的 `facts` 列变化 | 属预期（正是目的）；但同一批里**不要**再改这些 kind 的站点数量，否则无法分辨"变红是因为形态还是因为站点搬家" |
| 7 | **`GhostFormSequence` 用 `Stopwatch` 阻塞主线程 0.5s**（T01-01 每个 leg × 3 个远端 = 1.5s） | 与既有 `TraceBodies`（`TestDungeonEffectsCases.cs:6150-6157` 用 `while (yield return null)` 采样）不同：这里不 yield ⇒ 会压掉帧。**建议改成 `yield return null` 版本**（写在用例里、不要写在 `ScenarioOracle` 静态方法里），否则 §1/§3 的 R3 卡顿读数会被自己污染 |
| 8 | `R1BodyFacts` 是**冻结契约**的一部分吗 | 现场复核：`tests/R1FixtureContractTests.cs:434` 用对象初始化器构造它（`new R1BodyFacts { … }`）⇒ 加字段不会破坏该测试；`DescribeBody` 的字符串被 `TestDungeonFacilityCases.cs:23-35` 当 detail 打印（不比较字面量） |

### ⑦ 需用户裁定项（§3）

1. **判分失败的口径**：`must-agree` DIVERGE 应判 **product=FAIL（exit 1）**（本文建议；四端画的不一样就是产品症状），
   还是只判 **infra=INVALID（exit 2）**（把它当"证据不完整"）？两者的区别会被台账/看门狗引用。
2. **是否判 `ends`**：`must-agree` 行是否同时要求 `ends == 在场端数`（今天 `native-unseal` 是 3/4，要么解释、要么修观测）？
3. **落地分两步还是一次**：A（判分）与 B（形态断言）是否同批？A 一旦上线，今天**未完成**的跑批也会打出 `FAIL` 行——
   是否要求"先修 前置 ⑥-1/⑥-2，再上 A"（建议：**是**，分两步）。
4. **frame 的判据**：确认"frame 不进身份、只记录"（沿用 `FourPlayerLifecycleScenario.cs:3790-3791` 的既有裁定），
   还是要求同帧对齐（需要夹具在**同一屏障**同时采样两端的形态，成本更高、且产品的重同步阈值是 2 帧——
   见 `src/EtgMultiplayerMod.cs:3521`，同帧相等**不是**产品不变量）。
5. **`hanging-state` 的 NaN**（台账 `docs/execution-todo-2026-09-19.md:5195` 已记"值得单独跟进"）：
   在 NaN 修掉前，它继续留在 `per-end`（本文建议）还是先移出关注键清单？
6. **`-CaseSet implemented` 与 §3 的先后**（§2 是纯脚本改动、风险最低，建议先落地）。

---

## 附：落地顺序建议（全部在验收轮结束、四端无游戏进程时执行）

1. §2（纯选择器，风险最低，先做完并用 `-CompileOnly` 自证）。
2. §1（夹具断言；与 §3B 共用同一批夹具改动，建议合批编译一次）。
3. §3B（形态字段 + T01-01 断言）。
4. §3A 的前置（多站点 kind 改名、增加"用例是否跑完"的取数）。
5. §3A 判分块 + `result.json` 写入下移（按 R6 纪律做结构验证，**必须**用一次实跑确认 `CROSS-END-JUDGED failures=0`）。
6. 回填台账 `docs/execution-todo-2026-09-19.md`（§0.5 格式）：`P5-21②d-2` 收口、`-CaseSet implemented`（F.49 的 `[WARN]` 转正）、
   §3 的两项（判分口径 + 形态断言），并把 `build/make_candidate.ps1` 的新候选与 `runId` 一起记进去。
