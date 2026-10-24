# #319 客机场景销毁路径 parent-room 空引用 — 预注册（PREREG v1）

- 票：Gitea #319 产品缺陷（attempt a1；lane `hephaestus-319-a1`）
- 工作树：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\319-a1`
- 分支：`wt/319-a1`（唯一写分支；base = main `e999d69fc3daf09c47affc35dfe161a432cd57f5`）
- 上游：sisyphus（队列/签章/合入），prometheus（唯一原生执行者）
- 本 lane 边界：只改 `src/EtgMultiplayerPedestal.cs`（必要时才动 `src/EtgMultiplayerPickups.cs`，动前先报备）；`src/EtgMultiplayerMod.cs` 不改；不启动 EtG、不部署、不碰 Gitea、不碰别的 lane。
- 状态行：`L319 | 待签章/待原生 | - | 需要:签章/原生 | epoch_ack:39 | 阻塞:无`

## 0. 结论先行

崩溃点不是「view 为 null」，而是 `DungeonPlaceableBehaviour.GetAbsoluteParentRoom()` 在**场景销毁阶段**解引用
`GameManager.Instance.Dungeon.data` 这条未判空的全局链。修法：在 `RetirePedestalView` 里改用**同数学、逐段判空**的
安全替代读法 `PedestalViewParentRoom`；房间读不到时只跳过「房间注销」这一个依赖动作，**显式记 `[diag]` 计数**，
其余清理动作（未分配列表移除、显示精灵销毁、图标注销、entry 清空）照常执行。正常路径（房间有效）与现状逐动作等价。

## 1. 问题（崩溃链，B 侧实测）

| 项 | 事实 |
|---|---|
| 异常 | `NullReferenceException` |
| 栈 | `DungeonPlaceableBehaviour.GetAbsoluteParentRoom()` ← `EtgMultiplayerPlugin.RetirePedestalView(NetPickup)` ← `ClearPedestalViews` ← `ClearPickupState` ← `ClearEnemies` ← `OnDestroy` |
| 现场 | B 侧 `player.log:21771-21777`；时间点在 `BOSS-FIXTURE done role=B elapsed=94.6` 之后、`SAVING DATA` 之前 |
| 代码落点 | `src/EtgMultiplayerPedestal.cs:307` `RetirePedestalView`、`:313` `RoomHandler room = view.GetAbsoluteParentRoom();`、`:350` `ClearPedestalViews`、`:181` 另一调用点；`src/EtgMultiplayerPickups.cs:1361` `ClearPickupState`；`src/EtgMultiplayerMod.cs:4665` OnDestroy 上游调用 |
| 现有守卫 | 只有 `:310` `if (view == null) return;` 一层；对「view 非空但 parent room 链已失效」没有任何保护 |

## 2. 根因（decompiled/源码行号）

1. `decompiled/DungeonPlaceableBehaviour.cs:69-72`：

   ```csharp
   public RoomHandler GetAbsoluteParentRoom()
   {
       return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(base.transform.position.IntXY());
   }
   ```

   一次调用里连续 4 处未判空：`GameManager.Instance`（静态属性，销毁阶段可能返回 null / 已销毁实例 / 临时实例）、`.Dungeon`、`.data`、`base.transform`。任一处失效即 NRE 或 MissingReferenceException。
2. `decompiled/GameManager.cs:351-371`：`Instance` getter 在 `mr_manager == null` 时走 `FindObjectOfType`，仍为 null 就 `new GameObject("_GameManager(temp)")` 造临时实例；`:373` `HasInstance` 才是仓库既有的存活判据。`:545-555` `Dungeon` getter 可能返回 null。
3. `decompiled/Dungeonator/RoomHandler.cs:1821-1835`：`DeregisterInteractable` 内部还会解引用 `GameManager.Instance.AllPlayers`。⇒ 即使只在「房间解析」这一处打补丁，销毁阶段仍可能在第二处继续崩；因此修法必须保证**只在整条依赖链都活着时**才调用它。
4. `decompiled/RewardPedestal.cs:49,543-551,553-561`：`m_room` 是 `ConfigureOnPlacement` 时才写入的私有缓存，销毁阶段同样不可作为无保护读；`OnDestroy` 只做 `majorBreakable` 的委托移除，不提供房间生命周期保证。所以选「同数学 + 逐段判空」的安全读法，而不是缓存。
5. 结论：`:310` 的 `view == null` 只覆盖「组件本身已销毁」；本次是组件仍活、**全局房间图已先被拆**，必须新增显式判空链。

## 3. 修法（最小 diff，C# 5）

**写域**：`src/EtgMultiplayerPedestal.cs`（两处 parent-room 调用 `:313`/`:295`）+ `src/EtgMultiplayerMod.cs`（仅 `:7782` 后一行 `[diag] pdRet=` 收据，sisyphus 2026-10-25 批准）；`src/EtgMultiplayerPickups.cs` 不改（避免扩写域）。

- 新增字段：`private int pedestalRetireRoomMissing;`（有界、只增；销毁阶段最多 = replicaPedestals 上限 512）。
- 新增静态 helper `PedestalViewParentRoom(RewardPedestal view, out int stage)`：

  ```csharp
  // 0=resolved, 1=view null, 2=no GameManager, 3=no Dungeon, 4=no Dungeon.data,
  // 5=transform chain broken, 6=position resolves to no room.
  private static RoomHandler PedestalViewParentRoom(RewardPedestal view, out int stage)
  {
      stage = 1;
      if (view == null) return null;
      GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
      if (gm == null) return null;
      stage = 3;
      Dungeon dungeon = gm.Dungeon;
      if (dungeon == null) return null;
      stage = 4;
      if (dungeon.data == null) return null;
      stage = 5;
      Transform transform = view.transform;
      if (transform == null) return null;
      stage = 6;
      RoomHandler room = dungeon.data.GetAbsoluteRoomFromPosition(transform.position.IntXY());
      if (room == null) return null;
      stage = 0;
      return room;
  }
  ```

  （实现时可把 `stage` 赋值顺序按最终代码微调，但 1–6 每个失败分支必须唯一可辨；最终以代码为准。）
- `RetirePedestalView`：把 `:313` 的 `view.GetAbsoluteParentRoom()` 换成

  ```csharp
  int stage;
  RoomHandler room = PedestalViewParentRoom(view, out stage);
  if (room != null) room.DeregisterInteractable(view);
  else
  {
      pedestalRetireRoomMissing++;
      LogBoth("[diag] pedestal-retire room=missing stage=" + stage
          + " count=" + pedestalRetireRoomMissing + " net=" + entry.netId);
  }
  ```

  **不 early-return**：其后 `unassignedInteractableObjects.Remove(view)`、显示精灵销毁 + 字段清空、`Minimap` 图标注销、`entry.pedestal = null` 全部照常执行；`:315` 之后的行除这一处外不动。
- 正常路径等价性：当整条链存活时，`PedestalViewParentRoom` 返回的 `RoomHandler` 与旧 `GetAbsoluteParentRoom()` 是**同一个**（同 `Dungeon.data.GetAbsoluteRoomFromPosition` + 同 `transform.position.IntXY()`），随后 `room.DeregisterInteractable(view)` 与所有清理动作顺序不变。新增的只有失败分支的 1 行日志。
- **禁止项**：不用 try/catch 吞异常；不改判据；不删既有断言；不动 `Protocol`/wire；不重排既有成员；不新增消息类型或 Revision。
- **catch 措辞（minos 2026-10-25 校正，照此收单）**：**`RetirePedestalView` 内无 `catch`（静态断言）；该文件另有 2 处既存 `catch (Exception e)`（`src/EtgMultiplayerPedestal.cs:180`/`:267`，非本票改动，未用于本路径兜底）**。离线门同时断言「RetirePedestalView 无 catch」与「文件级 `catch (Exception` 数=2」，防止把方法内结论误读为全文件结论。

## 4. 离线三类用例 + 负控（不依赖游戏）

新增：
- `tests/PedestalTeardownTests.cs`（模板；最小 Unity/Harmony stub，`sword` 不启动）
- `tests/test_pedestal_teardown.ps1`（按仓库既有 `test_pedestal.ps1` 模式：从源码**抽取真实方法块**注入模板，`csc /langversion:5` 编译后运行；scope 化 static token + 3 类必测 + 实机时序补充 + 清扫周期用例 + 4 个负控，其中 `StaticContract` 是全部 static token 的负控）

**测试桩要求（证明没有退回旧读法）**：stub 的 `NativeExtensions.GetAbsoluteParentRoom(this Component)` 按反编译语义实现为**无判空**版本（`GameManager.Instance.Dungeon.data...`）；任何产品代码若仍调用它，在销毁用例上必 NRE ⇒ 用例红。

| 用例 | 构置 | 明确期望（全部断言，不是只断言不抛） |
|---|---|---|
| A room 有效（正常路径） | `GameManager.Instance` 活；`Dungeon.data` 活；`view.transform.position` 落在 room A；view 已 `room.RegisterInteractable(view)`；`pedestalPickups[view]=entry` | 不抛；`room.IsRegistered(view)==false`（注销发生）；`pedestalPickups` 无 view；`entry.pedestal==null`；`view.pickedUp==true`；显示精灵 `Destroy` 恰好 1 次且字段被清空；`unassignedInteractableObjects` 不含 view；`Minimap.DeregisterRoomIcon` 恰好 1 次；`pedestalRetireRoomMissing==0`；日志无 `[diag] pedestal-retire` 行 |
| B parent room 为 null | 图存活，但 `DungeonData.ReturnNullRoom=true`（`GetAbsoluteRoomFromPosition` 返回 null） | 不抛；`pedestalRetireRoomMissing==1`；日志恰有 1 行 `[diag] pedestal-retire room=missing stage=6 count=1 net=<id>`；`DeregisterInteractable` 调用 0 次；其余清理同 A（显示精灵销毁 1 次且字段清空、unassigned 移除、`entry.pedestal==null`、`pickedUp==true`） |
| C transform 链已断 | 图存活；`view.transform = null` | 不抛；`pedestalRetireRoomMissing==1`；日志 `stage=5 count=1`；`DeregisterInteractable` 0 次；其余清理同 A |
| D 实机销毁时序补充 | `GameManager.Instance = null`（对应 `HasInstance=false` 的销毁阶段），view/transform 仍在 | 不抛；`pedestalRetireRoomMissing==1`；日志 `stage=2`；其余清理同 A（**证明崩溃时序本身被覆盖**） |
| E 清扫周期 | `ClearPedestalViews` 前预置计数=9；`GameManager.Instance=null`；两个 view 同时登记在 `pedestalPickups` 与 `replicaPedestals` | 计数先清零后逐次累计到 2；两行日志 `count=1`/`count=2`；`replicaPedestals` 清空；两个 replica gameObject 各 Destroy 1 次 |

**静态断言（token 名必须精确描述断言范围；只覆盖某方法/某分支就带范围）**：
- `STATIC_TOKEN=0`：`src/EtgMultiplayerPedestal.cs` 全文 `GetAbsoluteParentRoom` 出现次数=0（文件级）。**期望值 0 的含义：产品源码里不允许出现旧原生读法这个 token**——0 表示「被禁止的符号不存在」，出现 1 次即视为回退、门红；0 不是「未取到读数」。
- `STATIC_DIAG_TOKEN=1` / `STATIC_RECEIPT_PDRET=1` / `STATIC_SWEEP_RESET=1` / `STATIC_SAFE_READ` / `STATIC_DIAG_COUNTER`：固定的 `[diag]` token、`Mod` 的 `pdRet=` 收据、`ClearPedestalViews` 入口清零、safe read 调用、计数自增各自存在；
- `STATIC_RETIRE_NO_CATCH=1`：仅 `RetirePedestalView` 方法体内无 `catch`；
- `STATIC_FILE_CATCHES=2 (pre-existing :180/:267)`：**文件级** `catch (Exception` 计数=2，且失败信息带行号；
- `STATIC_STAGES=0,1,2,3,4,5,6`：helper 的 `stage = 0;` 到 `stage = 6;` **逐个**断言（不是 `1..6` 聚合）；
- `src/EtgMultiplayerMod.cs` 仅允许 `pkc=` 后紧邻一行 `pdRet=` 收据（当前 `:7785`；其它 diff 即红）；
- 编译 `/langversion:5` 通过（C# 5 硬约束）。

**assertions 映射（token → 期望 → 断言范围 → source）**：

| token | 期望 | 断言范围 | source |
|---|---|---|---|
| `STATIC_TOKEN` | 0 | 全文禁止旧原生读法 token；0 = 该符号不存在 | `src/EtgMultiplayerPedestal.cs` 全文（旧读法原 `:295`/`:313`，改后 0 处） |
| `STATIC_DIAG_TOKEN` | 1 | 固定 `[diag]` token 存在 | `src/EtgMultiplayerPedestal.cs:331-332` |
| `STATIC_RECEIPT_PDRET` | 1 | 周期收据 `pdRet=` 存在 | `src/EtgMultiplayerMod.cs:7785` |
| `STATIC_SWEEP_RESET` | 1 | `ClearPedestalViews` 入口清零 | `src/EtgMultiplayerPedestal.cs:403` |
| `STATIC_SAFE_READ` | 1 | 两处调用均走 checked 读法 | `src/EtgMultiplayerPedestal.cs:301,326` |
| `STATIC_DIAG_COUNTER` | 1 | 计数自增存在 | `src/EtgMultiplayerPedestal.cs:330` |
| `STATIC_RETIRE_NO_CATCH` | 1 | **仅** `RetirePedestalView` 方法内无 `catch` | `src/EtgMultiplayerPedestal.cs:316-349`（方法范围） |
| `STATIC_FILE_CATCHES` | 2 | 文件级 `catch (Exception` = 2（既存） | `src/EtgMultiplayerPedestal.cs:180,267` |
| `STATIC_STAGES` | 0..6 全在 | helper 每个 stage 赋值逐个断言 | `src/EtgMultiplayerPedestal.cs:357-378` |

**门脚本规范（Lead 2026-10-25，三条）与本门落实**：
1. **token 名带范围**：`STATIC_RETIRE_NO_CATCH`（方法级）而非 `STATIC_NO_CATCH`（会被读成全文件）；`STATIC_STAGES` 逐个断言而非 `1..6`。
2. **每个布尔 token 有对应负控**：`-Mutation StaticContract` 在内存中同时破坏 9 个 static 条件（注入旧读法 token、删除 diag token、删除 `pdRet=`、删除 sweep reset、删除 safe read 调用、改坏计数自增、删除 `stage = 5;`、在 Retire 内注入 catch、注入第 3 个文件级 catch），断言 `STATIC_CONTRACT_BROKEN=9/9`、`STATIC_CONTRACT_MISSING=0`；任何 token 不能变假即红（不准只报告）。
3. **数量型 token 两边都有读数**：`STATIC_FILE_CATCHES=2 (pre-existing :180/:267)` 在正常读与 `StaticContract` 的 `=4` 读都打印；`STATIC_TOKEN` 正常 `=0`、`StaticContract` 的 `=1` 都打印；`patchFiles=4` 在收据列具体清单。

**负控（必须红；`-ExpectRegression` 断言具体 FAIL 行）**：
1. `RoomGuard`：去掉 `if (room != null)` 的有效性（`room != null || room == null`）⇒ B 用例 NRE 崩溃 ⇒ 期望 FAIL 出现。
2. `UnsafeRead`：把安全读法替换回旧原生读法 ⇒ D 用例在无判空 stub 上 NRE ⇒ 期望 FAIL 出现（证明修法确实移除了旧读法）。
3. `DiagCount`：删掉 `pedestalRetireRoomMissing++` ⇒ D 用例的计数断言失败 ⇒ 期望 FAIL 出现。
4. `StaticContract`：见上「门脚本规范 2」，9 个 static token 全部变假 ⇒ `STATIC_CONTRACT_BROKEN=9/9`、`STATIC_CONTRACT_MISSING=0`；任一 token 未变假即红。

**失败码**：`FAIL: room-valid path keeps full cleanup`、`FAIL: room-null path records diag count`、`FAIL: transform-broken path records diag stage`、`FAIL: teardown timing path stays safe`、`FAIL: normal path deregisters native view`、`FAIL: cleanup continues after room miss`。

## 5. 判据与失败码（收单门）

| 门 | 命令/读数 | 通过判据 |
|---|---|---|
| 离线三类 + 负控 | `pwsh -NoProfile -File tests/test_pedestal_teardown.ps1`；`-Mutation {RoomGuard,UnsafeRead,DiagCount,StaticContract} -ExpectRegression` | 五用例全绿（58 checks）；四个负控按预期红（`StaticContract` 9/9 token 变假）；C# 5 编译 0 error |
| 既有 pedestal 回归 | `pwsh -NoProfile -File tests/test_pedestal.ps1`（至少 `-Mutation None`） | **已知基线红（非本票）**：`ee55a41` 在 `src/EtgMultiplayerPickups.cs:116/118` 引入 `scratchLocalDropSnapshot`/`scratchPendingDropSnapshot`，但 `tests/PedestalTests.cs` 模板自 `1f8d6c4` 起未补对应 stub ⇒ 编译 `CS0103`；本 lane 对该模板/脚本 diff=0，未删改任何既有断言；新离线门独立覆盖本票路径 |
| G1' 编译门（`gate-base=<lane HEAD 40 位>(lane)`，见收据） | 游戏根同级 detached worktree `..\etgm-319-gate`（预建 `build/`）跑 `build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`、`BUILD_EXIT=0`、`error CS=0`、`warning CS=72`（不新增）；贴 DLL bytes+sha256、rsp sha256、构建时刻；跑完 `git worktree remove --force` + `git worktree prune` |
| 五夹具 `-CompileOnly`（`gate-base=<lane HEAD 40 位>(lane)`，同上一个 gate） | gorgun/ammoconda/beholster/bulletking/gull，各自 `run_real_play_probe.ps1 -CompileOnly -BossPresentationFixtureSource <fixture driver>` | 每个 `COMPILE_OK`、`sources=133`、`fixtureIncluded=True`、`cscExit=0` |
| 路线计划（`gate-base=<lane HEAD 40 位>(lane)`，同上一个 gate） | `pwsh -NoProfile -File tests/test_boss_route_plan.ps1` | `19/19` |
| 原生验收（不是本 lane 跑） | prometheus 在 GO-85-M3c2 窗口：同一夹具、同一段序重跑 | `result.json` 不再出现 `RUNTIME_EXCEPTION`；若崩溃消失但出现新的失败读数，原样上报，不掩饰 |

**失败码**：
- `INVALID(identity)`：base/HEAD/patchHash/bytes/文件数/plan 三字段任一与报告不符。
- `INVALID(compile:scope)`：动了 `src/EtgMultiplayerMod.cs` 或其它未批准写域。
- `FAIL(offline:*)`：上表离线断言失败。
- `FAIL(compile:cs)`：`error CS != 0`；`FAIL(compile:warnings)`：`warning CS != 72`（多一条须逐条解释）。
- `FAIL(fixture:compile)`：任一夹具不满足 `COMPILE_OK/sources=133/fixtureIncluded=True/cscExit=0`。
- `FAIL(route-plan)`：`test_boss_route_plan.ps1` 非 19/19。
- `PENDING-NATIVE(go-85-m3c2)`：原生窗未执行前不得写 PASS。

## 6. G1' gate 与清理记录（执行时填写原始读数）

- gate 路径：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-319-gate`（detached @ 本 lane HEAD；预建 `build/`）。**三组门（G1' / 五夹具 / route 19/19）的 `gate-base` 一律写本 lane HEAD 的 40 位 + `(lane)`，禁止引用 main 或旧 gate-base；本轮精确值见收据。**
- 运行：`pwsh -NoProfile -File build_and_run.ps1 -BuildOnly`；原始输出保留 `BUILD-OK NOT-DEPLOYED`、`BUILD_EXIT=0`、`error CS=0`、`warning CS=72`。
- 身份：DLL bytes + sha256、`build/product-compile.rsp` sha256、构建时刻（本地时区）。
- 收尾：`git worktree remove --force <gate>` + `git worktree prune`；临时测试输出目录删除；记录清理前后占用；`local/` 不涉及。
- 五夹具 `-CompileOnly` 与 `test_boss_route_plan.ps1` 在同一 gate 上跑（gate 是游戏根同级 detached worktree，runner 的 `$root` 解析才正确）。

## 7. 收单形态自评

- 产品改动面：2 个 src 文件（`Pedestal` 主改：1 个新 helper + 1 个字段 + 2 处调用替换 + 1 个清理分支；`Mod` 仅 1 行 `pdRet=` 收据）；无 wire/协议/Revision 改动。
- 正常路径：用例 A 以「注销 + 全部清理动作」逐项断言，证明房间有效时行为不变；失败分支只跳过 1 个依赖动作并留 `[diag]` 计数，**无静默 return**。
- 可诊断性：`[diag] pedestal-retire room=missing stage=<1..6> count=<n> net=<id>` 可被 prometheus 在 `player.log` 直接 grep；stage 能区分是 GameManager/Dungeon/data/transform/room 哪一段先失效。
- 未覆盖：原生「同一夹具同一段序 result.json 无 RUNTIME_EXCEPTION」只能由 prometheus 在 GO-85-M3c2 执行，本 lane 不自我判定；崩溃消失但出现新失败读数时原样上报。
- 诚实边界：本修复覆盖 `RetirePedestalView`（销毁路径）与 `IsNetworkBossPedestal`（为满足「文件内不再出现旧原生读法」的静态断言）两处 parent-room 读法。**`IsNetworkBossPedestal` 是语义变化**：链存活时返回与原实现同一个 room；**链失效（teardown 阶段）时由旧实现的抛异常变为返回 null ⇒ `bossRewardRooms.Contains(null)=false`，即该函数在 teardown 阶段可能返回 false**（该函数只在交互/拾取 hook 中调用，不在 OnDestroy 清理链上，因此不影响本票清理动作）。若原生仍出现同类崩溃，再按栈另行开票。

## 8. 六项身份口径（最终报告按此填原始命令与原始输出）

1. `base`：`git merge-base main HEAD`（预期 `e999d69fc3daf09c47affc35dfe161a432cd57f5`）。
2. `HEAD`：`git rev-parse HEAD` 40 位。
3. `patchHash`：`git diff --binary $(git merge-base main HEAD)..HEAD -- src tests | sha256sum`。
4. `patchBytes`：同上管道 `wc -c`。
5. `patchFiles`：`git diff --name-only <base>..HEAD -- src tests | wc -l`（docs 永不计入）。
6. `plan`：本文件 `sha256sum` + `wc -l` + `wc -c`。
附加：G1' 的 DLL bytes+sha256、rsp sha256、构建时刻；五夹具原始 `COMPILE_ONLY_*` 行；`test_boss_route_plan.ps1` 原始计数行。

## 9. 已识别的相邻风险（Lead/sisyphus 2026-10-25 追加；不 patch 游戏侧代码）

- **R1（相邻解引用，已识别，不在本票 patch）**：`decompiled/Dungeonator/RoomHandler.cs:1821-1835` 的 `DeregisterInteractable` 在 `interactableObjects.Contains(ixable)` 为真时，内部还会解引用 `GameManager.Instance.AllPlayers`。本修复只在 helper 全链存活（`stage=0`）时才调用 `DeregisterInteractable`，因此销毁阶段不会走到该解引用；但这是**游戏侧代码**，本 lane 不 patch、不用 `catch` 包裹。M3c2 窗口观察：若 `[diag] pedestal-retire room=missing` 之外仍出现 `DeregisterInteractable`/`AllPlayers` 相关崩溃，按新栈另报，不并入 #319 的「已修」范围。
- **R2（计数语义）**：`pedestalRetireRoomMissing` 在 `ClearPedestalViews()` 入口归零，`[diag] pdRet=<n>` 表示「自最近一次 pedestal 清扫以来」的 parent-room 失效次数；逐次 miss 的 `count=N` 是当前清扫内累计。M3c2 正常窗断言 `pdRet=0`；若非 0，必须同时存在 `[diag] pedestal-retire room=missing stage=<1..6> count=N` 行，stage 指出失效链位置（1=view,2=GM,3=Dungeon,4=data,5=transform,6=room）。
- **plan 版本**：v1 经 sisyphus 格式门 `VALID 0 fast`，plan=sha256 `cb6fb6d8631f75841a7f0ef6ee6bd2db00020e429188ac4c03c1e676cdeb9d96` / 168 行 / 14,590 B；v2（v1+§9 风险登记）plan=sha256 `2fdcc53ee4aba077219c5d369e5628a5ecd532c3ab2dc38d294d91fefe532c10` / 174 行 / 16,102 B；v3（v2+minos 校正：catch 措辞、stage 0/1 断言、`gate-base` 标签、`IsNetworkBossPedestal` 语义变化登记）的 sha256/lines/bytes 见最终收据。产品判据/用例/失败码未变。
