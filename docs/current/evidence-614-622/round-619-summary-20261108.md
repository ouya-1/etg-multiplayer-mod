# #619 本轮（2026-11-08 晚）改动与读数汇总

## 四处改动

| 提交 | 文件 | 内容 |
|---|---|---|
| `6e07b368` | 夹具 `RealPlayBossPresentationPilotPast.cs` | 客机死亡表现改读 PAST-SCENE 通道（`pastNewViews`），不再读被产品停用的 replica |
| `24e7881e` | 夹具 `RealPlayBossPresentationFixture.cs` | 去掉客机重复的 post-kill hold（2×420s → 1×420s） |
| `2d8d5eb1` | 同上 | 去掉两处 `Application.Quit()`，让 `RealPlayProbe.Finish()` 能写 `done.txt` |
| `12c65d68` | `src/EtgMultiplayerPlayerShots.cs` | 飞船弹丸接入 0x77 玩家射击通道 |

## 关键读数

### w63（1700s，完整窗，夹具未改）

```
A  PILOT-OBSERVE status=NATIVE_OBSERVED_REVIEW_REQUIRED  drifted=1  credits=1
B  PILOT-OBSERVE status=INCOMPLETE(pilot-native-observation)  clips=[]  credits=1
```

根因：`TryRetainPastSceneTerminal`（`src/EtgMultiplayerPastScene.cs:389-404`）在客机收到
死亡终态时主动把 replica 的 renderer 全关、刚体全停、`SetActive(false)`，
改由 PAST-SCENE 通道每帧推渲染器状态。夹具读的正是那一具被停用的 actor。

双端通道读数（非时间敏感，WINDOW Δt=4.8s，两侧采样间隔均 5s）：

```
A 19:53:31.946 sources=21 → 19:53:36.949 sources=40 (+19) → 19:53:46.958 sources=19
B 19:53:31.731 views=20   → 19:53:41.733 views=39 (+19)   → 19:53:46.733 views=18
```

### w64（夹具改后）

```
A  status=NATIVE_OBSERVED_REVIEW_REQUIRED  drifted=1  pastNewViews=0  credits=1
B  status=NATIVE_OBSERVED_REVIEW_REQUIRED  drifted=0  pastNewViews=9  credits=1
```

两端判据都成立。`FAIL EARLY_EXIT_OR_INCOMPLETE B` 的原因是 `Application.Quit()` 抢在
`Finish()` 之前（`done.txt` 从未写出），已在 `2d8d5eb1` 修掉。

### w65（对照，飞船弹通道修复前）

```
B  client wait boss=1 alive=1 hp=4408.0 … gun=49 held=1 forceFire=1
B  client wait boss=1 alive=1 hp=4184.0 … gun=49 held=1 forceFire=1
B  client wait boss=1 alive=1 hp=3988.0 … gun=49 held=1 forceFire=1
```

boss 血量 5200→3988 持续下降 ⇒ 客机伤害生效；两端 `[shots-make]` 一条都没有 ⇒ 弹丸未进 0x77。

根因：`PlayerSpaceshipController.FireBullet` 直接 `bulletBank.CreateProjectileFromBank`，
不走 `PlayerController.DoPostProcessProjectile`，而 0x77 只挂在后者上。

## 尚未验证

- w66（飞船弹通道修复的验证窗）结果未出；
- 「客机本地玩家在 Pilot Past 里是否应是 `PlayerCoopShip`」未定论——
  原版 `Dungeon.cs:1596-1601` 的换船只发生在生成 P2 时，客机进 Past 时玩家已存在。
  w64 截图显示客机本地玩家**是**蓝色小飞机，所以 w65 的弹丸缺失与「形态」无关，
  纯粹是同步通道问题。
