# 客机 Past 场景永远不就绪：产品缺陷与修复（2026-11-08）

## 缺陷

客机进入任何 Past 场景（`fs_pilot` / `fs_guide` / `fs_robot` / `fs_bullet`）后，
`NativePlayerInputReady(player)` **恒为 false**，于是 `NativeFloorReady()` 永不成，
`FLOOR-NATIVE-READY` 永不发出，`lastFollowedFloor` 停在上一层世代。
后果：客机在整个 Past 场景里永远不到「就绪」，`ExplicitFloorRecoveryReady`
（`src/EtgMultiplayerFloors.cs:859-866`）同样受影响。

## 证据链

1. **压力的键是产品自己的，不是原生的。**
   客机走 `ApplyPastSceneFrame`，按主机帧的 lock 位设置
   `etgm-host-past-scene`（`src/EtgMultiplayerPastScene.cs:13` 定义，`:1011-1014` 设置），
   清除点只有 `:1014`（`locked==false`）与 `:1168`（teardown）。

2. **客机根本不会有原生 `"past"`。**
   `PastSceneStartPrefix`（`:190-198`）在客机上 `__result = PastSceneNoLocalDirector(); return false;`，
   `PastSceneRobotStartPrefix`（`:200-206`）`return !plugin.IsClient;`——
   原生 Past 的 `Start` 协程在客机上被整体跳过，`PilotPastController.cs:80` 那类
   `SetInputOverride("past")` 从不执行。Bullet 的 prefix（`:208-212`）是 postfix 不跳，
   但它加的是 `"ending"`。

3. **豁免只认 `"past"`。**
   `src/EtgMultiplayerReconnect.cs:353-354`：
   ```csharp
   bool onlyCutsceneLock = pastCutsceneLock && input == PlayerInputState.NoInput
       && PlayerHasOnlyInputOverride(player, "past");
   ```
   `PlayerHasOnlyInputOverride`（`:371-390`）要求 `m_overrides.Count == 1`
   且键名串等于 `"past"`。客机列表是 `[etgm-host-past-scene]`：`Count==1` 成立、键名不成立。

4. **try/finally 不摘这个键。**
   `:345-367` 只临时摘 `RecoveryInput` / `LobbyLoadInput` / `etgm-boss-assembly`，
   不碰 `PastSceneInput`；随后 `ReadinessPolicy.InputReady(allInput=false, …)` 返回 false。

5. **它是 `NativeFloorReady` 的必需合取项。**
   `src/EtgMultiplayerFloors.cs:844` 末项 `&& NativePlayerInputReady(player)`；
   `:1343` 守门 → `:1359` 打印 `FLOOR-NATIVE-READY` → `:1368`
   `lastFollowedFloor = clientLoadingFloor.generation;`。

## 运行时对账（w1/w2 实测）

```
FLOOR-NATIVE-READY floor=1 epoch=44289765 waited=4.3        ← 只有 floor 1
FLOOR-NATIVE-WAIT floor=2 epoch=44289765 waited=173.5
  destinationReady=True roomInDungeon=True
  inputReady=False overrides=[etgm-host-past-scene]
```

客机 overrides 分布（整窗 79 条采样）：`[etgm-host-past-scene]` × 70、
`[etgm-lobby-load]` × 7、`[none]` × 2。**从未出现 `"past"`。**

夹具侧同形证据：`past-ready hinge ... floor=2 followed=1`
（判据 `tests/RealPlayBossPastFixture.cs:73` 要求 `floor == followed`）。

## 独立核验

wf-verifier（Opus）静态独立核验结论 **CONFIRMED**，并额外排除了四条替代通路
（`AcceptSessionControl` 被 `currentFloorDescriptor == null` 挡住、
`EtgMultiplayerMod.cs:3575` 需 `followLoadTimer < 0` 且只赋 `myFloor`、
`Floors.cs:1398/1433` 在未达成分支内、无第二套 Past 就绪谓词）。
其边界：无编译/无原生执行证据；`downLock` 旁路只在客机本地合作倒地时生效，
与本场景无关。

## 修复

`src/EtgMultiplayerReconnect.cs`：豁免判据增加同一个场景锁键。

```csharp
bool onlyCutsceneLock = pastCutsceneLock && input == PlayerInputState.NoInput
    && (PlayerHasOnlyInputOverride(player, "past")
        || PlayerHasOnlyInputOverride(player, PastSceneInput));
```

`PastSceneInput` 是同 partial 类的 `private const string`，直接引用。
**不动输入状态、不清不重设任何键**——只把「场景自己的过场锁」的识别范围
从原生 `"past"` 扩到产品自己同语义的键，与原注释的意图一致。

## 验证

- 全产品编译 `BUILD-OK NOT-DEPLOYED`，`error CS` 0 行；
  DLL 中新常量出现 2 处（`#US` 堆），修复前只有 1 处。
- 离线：`test_readiness_policy` 11 项 PASS、`test_past_scene_wire` 260 PASS、
  `test_past_scene_visual` 15 PASS、`test_past_scene_native_api` 27 PASS、
  `test_cooppast_duel` 43 PASS，`failures=0`。
- 原生双端窗口：见下方补充。

## 边界

- 这是产品源码改动，候选为 Git commit（符合「候选 = commit/PR」）。
- 未据此放宽任何验收判据；夹具侧判据 `floor == followed` 保持不变。
