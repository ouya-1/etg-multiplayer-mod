# 结论：客机 Past boss 呈现走 PAST-SCENE 通道，`enemyStates` 归零是产品设计（2026-11-08）

## 三轮修复为什么全部无效——修错了通道

w20/w21/w22 我一直在让 `TickBossSync` 的房间判据在 Past 场景下成立，
目标是让 `running` 被设上、`BeginClientBossIntro()` 被调用。
**但客机在 Past 场景里根本不走这条通道。**

## 证据一：产品主动隐藏并停用 Past boss 的 actor

`src/EtgMultiplayerPastScene.cs:374-390`（`TryRetainPastSceneTerminal`）：

```csharp
private bool TryRetainPastSceneTerminal(int id, AIActor actor)
{
    if (!IsClient || actor == null) return false;
    foreach (string type in PastSceneDeathTypes) if (actor.GetComponent(type) != null) { supported = true; break; }
    if (!supported) return false;
    pastSceneActive = true;
    ...
    foreach (Renderer renderer in actor.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
    foreach (SpeculativeRigidbody body in actor.GetComponentsInChildren<SpeculativeRigidbody>(true)) body.enabled = false;
    actor.gameObject.SetActive(false);
    ...
}
```

`PastSceneDeathTypes`（`:91-93`）包含 **`BossFinalRogueDeathController`** ——
Pilot Past 的 boss 正在这张表里。

也就是说：**客机收到该 boss 的死亡终态时，产品有意把它的 renderer 全关、
刚体全停、GameObject 停用**，改由 PAST-SCENE 通道呈现。

## 证据二：PAST-SCENE 通道两端都在正常工作

w22 同一时刻：

```
主机  08:33:50.592  PAST-SCENE tx=12088 rx=0     sources=25 views=0  controls=6
客机  08:33:50.630  PAST-SCENE tx=0     rx=1203  sources=0  views=20 controls=0
```

- 主机 `sources` 19 → 21 → 25（登记的 Past 场景对象数在增长），`tx` 持续发送；
- 客机 `rx` 1 → 513 → 1203（持续接收），`views=20` 稳定。

**这条通道是通的。** 客机的 Past boss 呈现就是从这里来的。

## 证据三：`enemyStatesNow: 2 → 0` 因此是预期行为

w22 客机：

```
08:33:38.442  BOSS-LOOP frames=1  enemyStatesNow=2  roomBad=0
08:34:00.470  BOSS-LOOP frames=51 enemyStatesNow=0  roomBad=31
```

`enemyStatesNow` 归 0 与 `TryRetainPastSceneTerminal` 的 `SetActive(false)` 一致。
`roomBad` 的 31 次是那条通道在 `enemyStates` 清空前执行的判据，**结果不再重要**。

## 所以本轮的真实结论

| 我之前的判断 | 实际 |
|---|---|
| 「客机 boss 入场被 room 判据整段跳过，是缺口」 | 客机不走 `TickBossSync` 的入场流程，走 PAST-SCENE |
| 「`enemyStatesNow=0` 是副本被误销毁」 | 产品主动 `SetActive(false)`，设计如此 |
| 「需要给 room 判据加 Past 豁免」 | 加不加都不影响 Past boss 呈现 |

三轮改动全部撤回（`b745d820`）是**正确的**——它们解决的不是真问题。

## 仍未验证的部分

- **客机的 Past boss 呈现到底对不对**（位置、动画、可见性是否与主机一致）：
  本轮没有做像素比对，只确认了通道在传数据。
- `views=20` 与主机 `sources=25` 的数量差是否正常，未查。
- w22 主机侧 boss 血量被打到很低但**没有真正归零前**就被 `TryRetainPastSceneTerminal`
  接管，这中间客机看到的是什么，未采样。

## 对 #619 的影响

`#619` 第 3 项要的是「真实双端正常 Past 全段表现和结局成立」。
本轮确认了：
- **主机端成立**（w18/w19/w22 三窗：boss 被打死、`credits=1`、`line4Kill=1`）；
- **客机端的呈现通道存在且在传数据**（`rx` 持续增长、`views=20`）；
- **但没有做客机画面的一致性验证**，所以第 3 项仍不勾。

下一步该做的不是改 `roomOk`，而是**比对客机 `views` 里的 Past boss 呈现是否与主机一致**。
