# pilot/robot Past：`input=NoInput` 的根因链（2026-11-08 静态追查）

2026-11-05 的 `past-fixtures-instantbossfight-timing-20261105.md` 把 `input=NoInput` 记为
**未归因**（它当时自己更正过「过场锁导致」是未确认假设）。本轮把链路查清了。

## 链路

1. 夹具把 `PilotPastController.InstantBossFight` 置 1，跳过原生开场。
2. `InstantBossFight` 分支（`decompiled/PilotPastController.cs:48-70`）对每个 boss
   `HealthHaver` 调 `GenericIntroDoer.TriggerSequence(primaryPlayer)`（`:58`），然后 `yield break`。
   **注意**：这条分支在 `SetInputOverride("past")`（`:80`）之前就退出了，
   所以 2026-11-05 文里怀疑的 `"past"` 覆盖**不是**这里的来源。
3. `TriggerSequence` → `GenericIntroDoer` 的入场序列在 `:567` 起把
   `GameManager.IsBossIntro = true`，并在 `:572` 对每个玩家
   `SetInputOverride("BossIntro")`。
4. 该覆盖只在 `EndSequence()`（`:784`，清除点 `:858`）里被 `ClearInputOverride("BossIntro")` 移除，
   同时 `:872` 复位 `IsBossIntro`、`:875` 清 `m_isRunning`。
5. `CurrentInputState` 的 getter（`decompiled/PlayerController.cs:908-930`）只要
   `m_disableInput.Value` 为真就返回 `NoInput`，而 `OverridableBool.Value`
   （`decompiled/OverridableBool.cs:17`）是「有任何 override 就翻转」。
   所以只要 `"BossIntro"` 那条还在，`CurrentInputState` 就一直是 `NoInput`。

## 结论

`shots=0 / input=NoInput` 的直接原因是 **`"BossIntro"` 覆盖仍在**，
而它只有在 `EndSequence()` 跑完才会被清。`InstantBossFight` 分支只把入场「推起来」，
并没有把这条序列推到 `EndSequence`。

**未验的部分**：具体卡在哪个 phase（`PreIntroAnim` 还是等待 boss card）需要运行时读
`GenericIntroDoer.m_currentPhase` / `m_waitingForBossCard` 才能定。
本轮没有为此再跑窗口，所以只把「`BossIntro` 覆盖未被清除」记为已核实的直接原因，
不把 phase 归因写成事实。

## 对夹具模型的意义

这与 2026-11-05 的结论方向一致但更具体：不是「Past 场景本来就不给玩家自由战斗」，
而是**夹具没有把入场序列推进到 `EndSequence`**。
要让 `fs_pilot` / `fs_robot` 打起来，正确做法是让夹具推进入场（或在序列结束后再开火），
而不是去 `ClearInputOverride("past")`——那条覆盖在这一路径里根本不存在。

修法方向（未实现、未验证）：夹具在 `InstantBossFight` 之后等 `GameManager.IsBossIntro == false`
（或驱动 `GenericIntroDoer` 的 phase 走到 `EndSequence`）再开始开火判定。

需要注意：`tests/fixtures/boss-presentation-pilot-past-room/RealPlayBossPresentationPilotPast.cs:130-137`
的注释**已经把这条链路写对了**（`BossIntro` 覆盖，`:572` 设 / `:858` 清），
但它把结论留在「未归因」，且观察循环看到 Boss 就开始采样、不等入场结束。
本轮把「覆盖未清」这一步补成已核实；phase 卡点仍未验。
