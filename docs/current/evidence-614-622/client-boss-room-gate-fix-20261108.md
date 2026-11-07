# 客机 boss 房间判据：修复与判据选择的实测依据（2026-11-08）

## 缺陷

客机在 Past 场景里拿得到 boss 身体帧，但 boss 的**入场呈现整段被跳过**
（入场动画、肖像、Boss 音乐相位、`BeginClientBossIntro()`）。

`src/EtgMultiplayerBosses.cs` 的 `TickBossSync` 里，这是唯一的闸门：

```csharp
// :890-894（修复前）
bool roomMatch = player != null && player.CurrentRoom != null
    && player.CurrentRoom.area.basePosition == frame.room;
if (roomMatch) bossLoopRoomOk++; else bossLoopRoomBad++;
ReportBossRoomMatch(frame, player, roomMatch, actor);
if (!roomMatch) continue;
```

源码注释自述「不满足就 continue ⇒ 永不设 running ⇒ 永不调 `BeginClientBossIntro()`」。

客机在 Past 场景不会 warp 玩家（`EtgMultiplayerPastScene.cs:985-1046` 的
`ApplyPastSceneView()` 只同步相机/像素/材质/可见性/输入锁），
所以 `player.CurrentRoom` 与 `frame.room` 结构上对不上。

## 实测时序（w19 客机，这是选判据的关键）

```
07:22:03.272  BOSS-LOOP frames=1  player.Room=(165,11)  enemyStatesNow=2  roomBad=0
07:22:03.520  BOSS-ROOM-MATCH id=39 frame.room=(116,152) player.Room=(165,11) match=0
07:22:05.409  PAST-SCENE rx=1        ← 客机开始收 Past 场景帧
07:22:24.920  HUD scope -> CHARACTER_PAST 生效；roomBad 已冻结在 26
              BOSS-LOOP frames=46 player.Room=(11,11)  enemyStatesNow=0  actorNull=20
07:22:28.393  BOSS-LOOP frames=48 enemyStatesNow=0 actorNull=22 roomBad=26
```

三个要点：

1. **`roomBad=26` 全部发生在 `07:22:03`–`07:22:24` 这 21 秒内。**
2. **这 21 秒里 `CurrentLevelOverrideState` 还是 `NONE`**，`CHARACTER_PAST`
   要到 `07:22:24` 才生效。若用 `CHARACTER_PAST` 作判据，**这段时间仍然全灭**。
3. 之后 `enemyStatesNow` 变成 **0**（boss 副本被销毁），`actorNull` 持续增长，
   于是走的是更靠前的 `:803-808` 早退，与房间判据无关。

## 判据选择

用 `pastSceneActive`（`src/EtgMultiplayerPastScene.cs:66` 声明，
`:255` 在 `PastSceneControllerPrefix` 里置 true——客机也走这条）。
它在 `07:22:05` 前后就成立，比 `CHARACTER_PAST` 早约 19 秒，正好覆盖
`roomBad` 累计的那个窗口。

两个类都是 `public partial class EtgMultiplayerPlugin`，`private` 字段可直接访问。

**不从 `GameManager` 取单例**：本方法 `:784` 已声明并在 `:785` 判空的局部 `gm` 就够，
但既然判据不是它，也就不再需要 `GameManager.LevelOverrideState`。

## 改动

`src/EtgMultiplayerBosses.cs` +13/-3，单文件：

```csharp
bool pastScene = player != null && pastSceneActive;
bool roomMatch = pastScene
    || (player != null && player.CurrentRoom != null
        && player.CurrentRoom.area.basePosition == frame.room);
```

- 保留 `player != null`：`continue` 之后 `:904` 会解引用 `player.CurrentRoom`
  （`GetBossAssembly` 在 `room == null` 时返回 null，不会抛）。
- 不动 `bossLoopRoomOk/Bad` 计数、不动 `ReportBossRoomMatch`、不动 `continue` 之后任何逻辑。
- 无 try/catch、无 helper、无新字段、无额外守卫。
- `tests/BossBarTests.cs` **未改**（判据不再依赖 `GameManager` 的新成员，
  前一轮为 `CHARACTER_PAST` 方案加的 stub 已回退）。

## 验证

- 全产品编译：`PASS stage=compiled sources=416 ... drift=false cleanup=DELETED`。
  编译通过两次（`CHARACTER_PAST` 方案一次、`pastSceneActive` 方案一次）。

## 边界

- **这是编译通过，不是原生验收。** 尚未跑窗口验证 `roomOk` 是否真的从 0 变正数、
  入场动画/肖像/音乐相位是否真的出现。
- 已知残余缺口（不在本次修复范围）：`enemyStatesNow` 归 0 后
  `:803-808` 的 `actorNull` 早退仍会把后续帧全部丢弃。本次修复只解决
  「actor 还在、但房间不匹配」那 26 帧。
- `pastSceneActive` 的生命周期见下节（源码层面已核，实机路径未全验）。

### 生命周期核对

已核，**顺序安全**：

- `pastSceneActive = false` 在 `src/EtgMultiplayerPastScene.cs:1214`
  （`ClearPastScene()` 末尾）。
- `ClearPastScene()` 由 `ClearBossState()`（`EtgMultiplayerBosses.cs:1901`）调用，
  后者由 `ClearEnemies()`（`EtgMultiplayerMod.cs:5150`）调用。
- `ClearEnemies()` 的调用点：`EtgMultiplayerFloors.cs:647`（`BeginHostFloor`）、
  `:758`（客机收到楼层描述符）、`EtgMultiplayerMod.cs:7526`（会话重置）、
  `:8239`（主机停会话）。**都在换层开始时**。
- `pastSceneActive = true` 在 `:255`（`PastSceneControllerPrefix`），
  是 Past 场景控制器 Start 时，**在换层之后**。

所以顺序是「换层 → 清零 → 加载 fs_* → 置 true」，不会在非 Past 场景误留 true。
离开 Past 时下一次换层会清掉。

仍未证的一点：如果客机在 Past 场景里**直接结束会话**（不经换层），
`ClearEnemies()` 走 `:7526` 或 `:8239`，同样会清。这条路径未实机验证。

## 新判据能覆盖多少？用 w19 时间线反推

`pastSceneActive = true` 由 `RegisterPastSceneController`（`PastScene.cs:255`）设置，
调用点三处：`PastSceneStartPrefix:194`、`PastSceneRobotStartPrefix:204`、
以及 `TickPastScene():532` 每 0.5 秒的 `FindObjectsOfType` 兜底扫描。

**可用日志反推它何时为真**：`TickPastScene` 在 `:537` 有 `if (!pastSceneActive) return;`，
而 `PAST-SCENE` 日志行在它之后才打印。客机最早一条 `PAST-SCENE` 是
**07:22:05.409**，所以那一刻 `pastSceneActive` 必已为 true。

对照 `roomBad` 的窗口（07:22:03–07:22:24，共 26 次）：

| 时段 | `pastSceneActive` | 新判据 |
|---|---|---|
| 07:22:03.0 – 07:22:05.4（约 2 秒） | 假（未注册） | 不生效 |
| 07:22:05.4 – 07:22:24.9（约 19 秒） | **真** | **生效** |
| 07:22:24.9 之后 | 真 | 但 `enemyStatesNow=0`，走 `:803` 早退，与房间判据无关 |

所以本次修复预计能覆盖 26 次 `roomBad` 里的绝大多数（07:22:05 之后的那些）。
07:22:03–05 那 2 秒内的少数帧仍在门外，但那段时间客机的 Past 场景控制器
还没注册，属于加载前窗口。

**这是反推，不是实测。** 真正的确认需要跑一个窗口看 `roomOk` 是否转正，
而当前 `#695` 的 EtG 进程（另一会话）占着运行槽。
