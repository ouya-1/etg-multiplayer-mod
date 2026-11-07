# pilot/robot Past：`input=NoInput` 的根因追查（2026-11-08）

> **本文早先有一处推论被实测推翻，先看这段。**
> 我原先据源码推出「`InstantBossFight` 分支在 `SetInputOverride("past")` 之前 `yield break`，
> 所以 `"past"` 覆盖不是来源」。**w4 实测否掉了它**：
> `PILOT-INSTANT set=1 seq=1 controller=EndingRoom_Pilot(Clone) overrides=[past]` ——
> `"past"` 覆盖当时确实挂着，说明 `Start()` 走的是**完整原生开场**分支，
> `InstantBossFight` 那条分支根本没被走到。

## 实测读数（w4 / w5）

```
PILOT-INSTANT set=1 seq=1 controller=EndingRoom_Pilot(Clone) overrides=[past]
PILOT-SKIP hooked control=ok
PILOT-OBSERVE boss=BossFinalRogue(Clone) instantForced=1 role=A
PILOT-OBSERVE heartbeat death=0 gone=0 clips=[core_idle] freeze=0 credits=0 settlement=0
（全程没有一行 gun combat，shots=0）
```

## 直接成因

`PilotPastController.Start()` 的**完整开场**分支在 `decompiled/PilotPastController.cs:142`
卡在 `while (FriendTalker.IsTalking)`；`:146` 的
`PastCameraUtility.UnlockConversation()`（内含 `ClearInputOverride("past")`，
`decompiled/PastCameraUtility.cs:7`）因此永远到不了。
`PlayerController.CurrentInputState`（`decompiled/PlayerController.cs:908-930`）在
`m_disableInput.Value` 为真时一律返回 `NoInput`，而 `OverridableBool.Value`
（`decompiled/OverridableBool.cs:17`）是「有任何 override 就翻转」。
所以只要 `"past"` 挂着，玩家就一直是 `NoInput`，共享战斗夹具的
`!player.IsInputOverridden` 开火门（`RealPlayBossPresentationFixture.cs:1553`）永远不放行。

## 为什么 `InstantBossFight` 没抢在 `Start()` 之前

夹具通过 `BossFixturePastIntroTick`（`RealPlayBossPastFixture.cs:529-537`）置位，
设计上在 `Start()` 之前跑。w4 的 `overrides=[past]` 说明时机仍然晚了。
**这一步的确切成因我没有证据，不写成结论**；w6 已加 `PILOT-PROBE`
每 3 秒打印 `overridden/state/hooked/pressFrames/commits/heldBy`，用它来判。

## 试过但尚未证明有效的修法（留档，避免重犯）

1. **注入 `MenuInteractPressed` 推完入场**（已提交两个 commit）。
   钩子挂上了（`hooked control=ok`），但没有 `press` 行。
   已修两处可能原因：守卫原先要求 `PilotBoss != null`（太晚，已去掉）；
   控件实例原用 `GetInstanceForPlayer(0)`，与 `GenericIntroDoer.cs:204` 读的
   `BraveInput.PrimaryPlayerInstance`（按 `PrimaryPlayer.PlayerIDX` 取）可能不是同一个，已改。
2. **未试**：直接按对话推进（Convict 那条路，`GameUIRoot.cs:2913` 的
   `MenuInteractPressed` 路径）。与修法 1 同源，但目标是 `FriendTalker` 的对话而非入场跳过。

## 对票面的影响

**#619 / #620 / #621 第 3 项仍不勾。** 本轮新增的只是「确认成因方向 + 两处夹具改动」，
其中夹具改动**尚未证明有效**，不构成任何验收。
