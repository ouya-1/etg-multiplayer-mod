# Bullet Past 窗口 w2–w6：身份修好、场景加载成功，卡在共用 harness 的单房假设（2026-11-08）

## 一句话结论

夹具的 GUID 字段改正后，`fs_bullet` **能加载、控制器能被解析**（`line1Room=1`），
但共用 Past harness 假设「一个 Past = 一个 boss 房」，而 Bullet Past 是
**四个房间串联**（`ROOM_A/B/C/D`，`BulletPast_Room01..04`），
`WarpToPoint` 到 Gunon 房没有产生 `CurrentRoom` 归属，40 秒后超时。
这是夹具模型的适配缺口，不是产品缺陷。

## 逐窗读数

| 窗 | 结果 | 关键读数 |
|---|---|---|
| w1 | `INVALID(fixture:past-boss-not-found)` | GUID 用了 `EncounterTrackable`（图鉴编号），守卫拒绝 fallback |
| w2–w3 | `Named fixture identity does not match` | 诊断补上后看清：注册 `1ffc5cf8…` vs argv `2ccaa1b7…`（驱动常量没跟着改） |
| w4 | `Probe compile failed` | 我在静态注册方法里调了实例方法 `BossFixtureLogBoth` |
| w5 | 同上 identity 错误，但**带出四个实际值** | 定位到驱动常量是旧的 |
| w6 | `UNOBSERVED(stage-timeout:past-room-membership)` | 见下 |

## w6 的实际进展

```
35.71 BOSS-FIXTURE past native load scene=fs_bullet seed=892748981
37.35 BOSS-FIXTURE WAIT Past native scene controller budget=60
37.36 BOSS-FIXTURE READY Past native scene controller seconds=0.0
37.36 BOSS-FIXTURE past scene controller resolved inactive-or-prefab:BulletPast_Room04(Clone)
      activeInHierarchy=False name=BulletPast_Room04(Clone) inputOverride=False
37.36 BOSS-FIXTURE WAIT Past native room membership after warp budget=40
77.38 BOSS-FIXTURE TIMEOUT ...
77.38 BOSS-FIXTURE FAIL UNOBSERVED(stage-timeout:past-room-membership)
      detail=WarpToPoint did not produce native CurrentRoom membership for Gunon
      player=(93.8, 15.6) current=Bullet_End_Room_01@87,12
      target=Bullet_End_Room_03@50,12 dim=26,25 same=False
37.39 BOSS-FIXTURE evidence role=A line1Room=1 line2Gather=0 line3IntroCardBar=0
      line4Kill=0 all=0
```

**`line1Room=1`**：场景确实进了 `fs_bullet`，这是可复用的确认。

## 卡点性质

共用 harness 的 Past 入口模型是「warp 到那一个 boss 房，要求 `CurrentRoom` 归属」。
Bullet Past 不是这个形状：

- `BulletPastRoomController.Start()` 按 `RoomIdentifier` 分 A/B/C/D 四房
  （`decompiled/BulletPastRoomController.cs:72-131`），场景里是
  `BulletPast_Room01..04` 四个 `BulletPastRoomController`；
- 解析到的是 `BulletPast_Room04(Clone)`，且 `activeInHierarchy=False`——
  这是**未激活的房**，`CurrentRoom` 判定自然不会落在它上面；
- 目标格 `Bullet_End_Room_03@50,12` 与当前 `Bullet_End_Room_01@87,12` 不同房间。

也就是说，Bullet Past 需要先按原生顺序走完 A→B→C→D（含对白与地板断裂），
而不是「warp 进一个 boss 房就开打」。

## 本轮做了什么 / 没做什么

- **做**：新建 `tests/fixtures/boss-presentation-bullet-past-room/`
  （fixture.json / route.json / run.ps1 / 驱动 / issue-registration.md）；
  补上两具 boss 的真 `AIActor.EnemyGuid`（含 `BossFinalRogue` 对照组自检）；
  把 harness 的身份不符异常改成**带四个实际值**，避免下一个人再靠猜。
- **没做**：没有为「跑通」去改共用 harness 的 Past 入口模型，也没有放宽任何判据；
  没有把任何窗口当验收。

## 对票面的影响

**#622 第 3 项不勾。** 本轮产出的是「夹具存在、身份正确、场景能加载」，
不是「正常 Past 全段及后继 Boss 衔接成立」。

## 下一步（未做）

需要给 Bullet Past 写**多房串联**的入口推进：按 `RoomIdentifier` 顺序驱动
A→B→C→D，而不是复用单房 warp。这是夹具模型扩展，与 #619/#620/#621 的
单房模型不同，不能互相外推。
