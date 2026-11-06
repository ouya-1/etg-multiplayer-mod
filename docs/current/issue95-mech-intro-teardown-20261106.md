# #95 N1 退场半格：跳过 → `EndIntro` → 解除暗房（2026-11-06）

关联 [#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)。

**产品源码本轮一行未改**；改动只在 `tests/RealPlayBossPresentationRatCase.cs` 与
`tests/RealPlayBossPresentationRatChecks.cs`。承接
`issue95-mech-intro-light-20261106.md`（上一窗只测了入场那一半）。

## 一、退场从哪进

`MetalGearRatIntroDoer.EndIntro()`（`:132-149`）里才有
`ParentRoom.EndTerrifyingDarkRoom(1f, 0.1f, 1f, "Play_Empty_Event_01")`（`:142`）。
它由 `GenericIntroDoer` 调，两条路径：

| 路径 | 位置 | 本窗用哪条 |
|---|---|---|
| 正常走完 CameraOutro → Cleanup | `GenericIntroDoer.cs:421+` | 不用（要等完整 intro） |
| **玩家跳过** | `:203-258` | 用这条 |

跳过分支的条件链：

```
MenuInteractPressed                      // BraveInput.cs:261
  = InteractAction.WasPressed || MenuSelectAction.WasPressed
⇒ m_singleFrameSkipDelay = Ready         // :220
⇒ 下一帧 == Ready：m_currentPhase = CameraOutro + m_specificIntroDoer.EndIntro()  // :222-258
```

夹具已有的 advance 钩子提交的正是 `MenuSelectAction`，所以**不需要新输入通道**，
同一个钩子就能驱动跳过。

## 二、读数（窗口 `rat-n1-end`，analyzer `verdict=PASS`）

```
A  checks=10/10  caseFailed=0
   darkSeen=True   ambientDark=0.1   pointLightMin=0          ← 入场那半，与上一窗一致
   skipFrame=4826  ended=True  darkEndFrame=4828  ambientAfterEnd=0.1153
B  checks=3/3   caseFailed=0
   mechReplicaId=1  partDiffer=True  partChanged=False
```

**跳过请求后 2 帧**就翻掉了 `IsDarkAndTerrifying`——`HandleBecomeTerrifyingDarkRoom`
第一句就是 `IsDarkAndTerrifying = !reverse`（`RoomHandler.cs:733`），标志位是立即翻的。

`ambientAfterEnd=0.1153` 这一点要照实说：`EndTerrifyingDarkRoom` 的 `duration=1f`，
本窗在渐变**途中**读到 0.1153（起点 0.1、目标 1.0），**没有等到 1.0**。
所以本窗成立的是「暗房态已解除」，**不是**「环境光已完全恢复」。

## 三、判据为什么不是「按了键」

按键只是触发条件；按了键而没退场，等于没过。所以判据写的是
`!darkSeen || (skipRequested && darkEnded)`，并且只在**确实变暗过之后**才发跳过请求
——没变暗就不按，免得把房间默认亮度读成「退场成功」。
按键失败有独立出口：`UNOBSERVED(screenVisible:mech-transition:mech-dark-teardown)`，
写明「跳过请求已发但房间仍暗，可能卡在 `SuppressSkipping` 或非 BossCard 相位」。

## 四、边界

- 客机侧这一对（变暗 + 解除）仍**不可归因**：arena 单房间，夹具把机甲 spawn 在客机同一间房里。
  已登记 `UNOBSERVED(fixture:client-dark-same-room)`。
- 环境光的**完全恢复**（等到 1.0）未证。
- N3 转阶段（机甲→Punchout）仍未触发，Punchout 场景对象身份仍缺量具。
- 普查里另外三处脚本直调变暗未测。其中 `DraGunSpotlight1` 是 BulletScript 的 `Script` 子类，
  在 `enemies_base_001` 里没找到运行期绑定，连「可达」都还没证。
- 只覆盖同机双进程；Steam/异地四端仍属 #15。

证据 `docs/current/evidence-95-mech-intro-teardown-20261106.json`。
