# #95 N3 机甲→Punchout：首次跑通，顺带修掉三处我自己的量具/布置缺陷（2026-11-06）

关联 [#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)、
[#96](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/96)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

**产品源码本轮一行未改**；改动只在 `tests/RealPlayBossPresentationRatCase.cs` 与
`tests/RealPlayBossPresentationRatChecks.cs`。

## 一、这一格之前根本没被驱动过

夹具一直只把机甲 spawn 出来看两具部件的动画器，**从不打死它**。
而 Punchout 只在 `MetalGearRatDeathController.OnDeathCR` 里产生：

```
:113  Object.Instantiate(PunchoutMinigamePrefab)
:114  punchoutController.Init()
```

所以「缺量具(K)」这一格的真正障碍不是没有读数，而是**没有入口**。本窗补上三件事：
真实伤害打死机甲、补一具 `MetalGearRatRoomController`、逐帧读 Punchout 的六个场景对象。

## 二、Punchout 的身份（UnityPy 直读 `enemies_base_001`）

`PunchoutMinigame` prefab 根下 6 个对象：

| 对象 | 组件 | 序列化引用（`PunchoutController` 字段） |
|---|---|---|
| `player` | `PunchoutPlayerController` | `Player` |
| `coop player` | — | `CoopCultist` |
| `rat` | `PunchoutAIActor` | `Opponent` |
| `arena` | 含 `metal gear` / `Spotlight` | — |
| `ui root` | `dfGUIManager` | `UiManager` |
| `timer` | — | `TimerAnimator` |

**`coop player` 不能当判据**：`PunchoutController.cs:207` 按
`CurrentGameType == COOP_2_PLAYER` 显式开关它，而本 mod 全程 SINGLE_PLAYER 拓扑
⇒ 单人下它本来就该是关的。写成判据会得到一条恒假的红。

## 三、三处我自己的缺陷（都在夹具侧）

1. **`samples=1`**：采样写在 `if (ratMechActor != null)` 块内，而机甲一死这个字段就变 null，
   Punchout 恰恰是它死之后才出现的 ⇒ 只采到出生那一帧，镜头/输入两条判据读到的是 Init
   之前的默认值（前两窗 `locked=False zoomMax=1`、`input=False`）。移到 null 块**之外**后
   `samples=360`。
2. **`coop=1` 判据**：见上，已从判据里去掉。
3. **裸挂 `MetalGearRatRoomController` 抛 NRE**：`Start()` 的协程会调 `EnablePitfalls(false)`
   → `floorCover.SetActive`（`:70`），而裸组件的两个序列化槽位都是 null。窗口
   `rat-n3-punchout` 整窗被判 `RUNTIME_EXCEPTION`。补两个空 GameObject 后
   （只为让原生协程跑得下去，不是伪造房间内容）不再抛。

## 四、读数（窗口 `rat-n3-punchout-d`，analyzer `verdict=PASS`）

```
A  checks=13/13  caseFailed=0
   frame=4367  parts=player=1 coop=0 rat=1 arena=1 ui=1 timer=1
   samples=360  state=IntroState
   camera: locked=True  zoomMax=1.6
   input:  input=True   inited=True  initFrame=4367
B  checks=3/3   caseFailed=0
```

`InitPunchout`（`PunchoutController.cs:473-506`）整段都在 `if (Minimap.HasInstance)` 里：
`LockToRoom=true`、`SetZoomScaleImmediate(1.6f)`、逐个玩家 `SetInputOverride("punchout")`。
三项都读到，说明这条分支真的进去了——不是只建了个空壳。

## 五、边界

- **客机侧没有 Punchout 副本**：产品没有这条通道，本窗不证明也不要求它存在。
- 只跑到 `IntroState`：三阶段/胜负/逃走没推进，`TeardownPunchout`（`:537`）的
  归还镜头/输入、掉落钥匙都没触发。
- `fixture:staged-same-room`、`fixture:pitfall-physics` 两条夹具边界照旧。
- 只覆盖同机双进程；Steam/异地四端仍属 #15。

证据 `docs/current/evidence-95-mech-punchout-20261106.json`。
