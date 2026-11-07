# Pilot w18 客机侧：`roomMatch` 恒假，boss 入场呈现被完全跳过（2026-11-08）

## 读数

主机与客机 `bossRx` 对照：

```
A  bossRx=acc:0    animSamples:280 roomOk:0  roomBad:0   sendCand:6417 sendPass:2763
B  bossRx=acc:5523 animSamples:1   roomOk:0  roomBad:27  actorNull:26 rootSkip:27
```

客机**收到了 5523 帧** boss 数据（链路是通的），但 27 次房间判定**全部为 bad**，
动画只采样到 1 次（主机 280 次）。

```
06:54:44.832 BOSS-ROOM-MATCH id=39
  frame.room=(116,152) player.Room=(165,11) match=0
  playerNull=0 roomNull=0 actorRoom=(116,152) flags=8 phase=0 intro=0
```

**三件事同时成立：**

1. `frame.room == actorRoom == (116,152)` —— 副本本身放在主机广播的房间，
   副本位置是对的。
2. `player.Room=(165,11)` —— **客机玩家不在那个房间**。
3. `match=0` → `continue`（`src/EtgMultiplayerBosses.cs:890-894`），
   后面所有 boss 呈现逻辑（入场动画、肖像、音乐相位）全部跳过。

## 产品判据原文

`src/EtgMultiplayerBosses.cs:890-894`：

```csharp
bool roomMatch = player != null && player.CurrentRoom != null
    && player.CurrentRoom.area.basePosition == frame.room;
if (roomMatch) bossLoopRoomOk++; else bossLoopRoomBad++;
ReportBossRoomMatch(frame, player, roomMatch, actor);
if (!roomMatch) continue;
```

源码注释自述这是「客机进入场流程的**唯一闸门**——不满足就 continue，
于是永不设 running、永不调 `BeginClientBossIntro()`」。

## 这说明什么

客机玩家停在 `(165,11)`（楼层 1 的常规房间坐标基准），
而 boss 副本在 `(116,152)`。两套坐标不在同一基准上。

**这不是「数据没同步」，是「玩家没被放进 Past 场景那个房间」。**
因为 `PastSceneStartPrefix` 在客机 `return false`（`src/EtgMultiplayerPastScene.cs:195-197`），
`PilotPastController.Start()` 不执行——而 `PilotPastController` 正是
把玩家 `WarpToPoint` 到 Past 场景的那段编排（`PilotPastController.cs:293`）。

## 与已修缺陷的关系

这**不是**已修的那个 `NativePlayerInputReady` 缺陷（`57d7932f`）。
那条修的是「客机 Past 楼层永远不就绪」，本轮 `FLOOR-NATIVE-READY floor=1` 正常发出、
`PAST-SCENE views=27` 也在涨，说明那条修复仍然有效。

这是一条**新的、更窄的缺陷**：客机进了 Past 楼层，但没有被放进 boss 所在的房间，
于是 boss 的入场呈现整段跳过。结局链本身仍然跑通（客机 `credits=1`）。

## 边界

- 静态判据（`EtgMultiplayerBosses.cs:890-894`）与运行时读数（`BOSS-ROOM-MATCH`、
  `roomBad=27`）互证；**但没有做端到端的修复验证**。
- **#619 第 3 项仍不勾。** 客机侧 boss 入场呈现被整段跳过，是实打实的缺口，
  虽然结局链（credits）双端都到了。
- 本轮未改产品源码。以上全部是读数与静态判据的对齐，不构成修复。

## 产品设计的确认：客机本来就不该在 boss 房间

读 `src/EtgMultiplayerPastScene.cs:985-1046` 的 `ApplyPastSceneView()` 可以定案：
客机分支只同步

- 相机（`ManualControl` / `OverridePosition` / `OverrideZoomScale` / `CurrentZoomScale`）
- Pixelator（`fade` / `FadeColor` / 三个 layer 开关 / `saturation` / gamma / 材质 pass）
- 玩家 `IsVisible`、`PreventPausing`、UI 相机、`LockToRoom`
- 输入锁（`PastSceneInput`）

**完全没有 warp 玩家、没有设置 `CurrentRoom`。** 也就是说客机不进 Past 场景的
物理空间，只镜像表现——这是产品明确的设计。

于是 `roomMatch`（要求 `player.CurrentRoom.area.basePosition == frame.room`）
在 Past 场景下**结构上不可能成立**，而 `src/EtgMultiplayerBosses.cs` 里
**没有任何 Past 场景豁免**（`grep PastScene` 只命中 `:1891` 的 `ClearPastScene()`，
与这条判据无关）。

## 被跳过的具体内容

`if (!roomMatch) continue;` 之前已完成的：
`BossAnimSample`（`:884`）、`extant.Add`（`:885`）——所以身体帧同步仍在跑
（`animSamples=1` 那一次就是它）。

被跳过的：
- `if ((frame.flags & 1) != 0) { running = frame; runningPortrait = …; }`（入场起点）
- `BeginClientBossIntro()`——源码注释自述「永不设 running、永不调」
- 入场动画 / 肖像 / 音乐相位 / `TrackGull*` 之后的整段

结论：**Past 场景下客机拿得到 boss 身体，但拿不到 boss 入场**。
这是一条可以静态定案、也有运行时读数支撑的产品缺口，
与已修的 `NativePlayerInputReady` 缺陷是两条不同的问题。

## 核验状态：未独立核验

本条主张已派 `verify-past-room-gate`（Opus，只读静态）核验，两轮催问后**未返回结论**。
按项目规则，**未核验的主张不记为已确认**。

因此本条的记账口径是：

- **已由我方直接核实**：`src/EtgMultiplayerBosses.cs:884/885/890-894` 的代码原文
  与行号（逐行读取，已修正过一次行号错误）；
  `src/EtgMultiplayerPastScene.cs:985-1046` 的客机分支不含 warp/CurrentRoom 写入；
  `grep PastScene src/EtgMultiplayerBosses.cs` 只命中 `:1891` 的 `ClearPastScene()`。
- **属运行时读数（非静态推理）**：`roomBad=27 roomOk=0 animSamples=1`
  与 `BOSS-ROOM-MATCH` 那一行。
- **仍属未证**：「这是产品缺口而非夹具或设计意图」这一步。需要有人确认
  客机在 Past 场景下是否**本就该**跳过 boss 入场（若产品有意如此，
  那就该在票面登记 N/A 而不是缺陷）。
