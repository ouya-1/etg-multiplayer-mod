# Pilot Past 夹具：w4–w9 九窗追查记录（2026-11-08）

## 一句话结论

**九次窗口，没有一次产出可验收的双端读数。** 但有实质进展：把「为什么打不动」这条链
从「未归因」推到了**可复现、可读数的具体位置**，并且证明了夹具的 skip 注入确实能被原生读到。
#619 / #620 / #621 第 3 项**仍然不勾**。

## 先修好的：环境

前两次 `STARTUP_NO_FRAME_HEARTBEAT A` 是启动目录缺 `UnityPlayer.dll` / `winhttp.dll`
（`run_real_play_probe.ps1:418` 默认取 worktree 父目录）。
显式传 `-GameDirectory <真实安装目录>` 后游戏正常启动 —— 这是本轮确定可复用的修法。

## 逐窗读数（只记决定性的）

| 窗 | 关键读数 | 结论 |
|---|---|---|
| w4 | `PILOT-INSTANT set=1 … overrides=[past]`、`PILOT-SKIP hooked control=ok`、无任何 `PILOT-PROBE` | `"past"` 覆盖确实挂着；泵没跑 |
| w6 | 同上，仍无 probe | tick 在 `controller == null` 时 early return，泵被跳过 |
| w7 | 修掉 early return 后仍无 probe | `PilotNativeEntryDone` 一看到 Boss 就返回 true，harness 立刻停 tick |
| w8 | `PILOT-PROBE-EXIT not-forced` | 泵的门槛用了 `PilotInstantFightForced`，而它由 observer 协程才置位 |
| w9 | `PILOT-PROBE overridden=1 state=NoInput hooked=1 commits=24 heldBy=[past]` → `heldBy=[past,etgm-npc-response-1]` | **泵真的在按了**；按下去推进了 `FriendTalker` 对话（产品自己的 `etgm-npc-response-1` 出现） |

w9 是九窗里唯一把链路走通的：skip 注入被原生读到、`FriendTalker` 的对话被推进。

## 卡在哪

w9 里 `heldBy=[past, etgm-npc-response-1]` 之后就不再变化（`commits` 停在 24）。
`etgm-npc-response-1` 是**产品自己的** NPC 对话选项覆盖
（`src/EtgMultiplayerNpcResponses.cs:149`），说明此刻停在
`DisplayPlayerConversationOptions` 的选项 UI 上，等的是选项输入，不是 `InteractAction`。

也就是说：把「让对话开始」解决了，但「在选项 UI 上选一项、把对话走完」还没解决。
`PilotPastController.cs:93` 的 `while (FriendTalker.IsTalking)` 仍然不结束，
`:146` 的 `UnlockConversation()` 仍然到不了。

## 本轮改了哪些夹具文件（均已提交）

`tests/fixtures/boss-presentation-pilot-past-room/RealPlayBossPresentationPilotPast.cs`：

1. 注入 `BraveInput.PrimaryPlayerInstance.ActiveActions.InteractAction.WasPressed`
   （原版自己读的同一个控件，`GenericIntroDoer.cs:204`）。
2. tick 不再因 `controller == null` early return。
3. skip 泵的门槛改用 tick 自己的 `PilotInstantSeq`。
4. 恢复「看到 Boss 就完成开场」，避免 observer 起不来。
5. 增加 `PILOT-PROBE` / `PILOT-PROBE-EXIT` 读数。

**这些改动都没有让任何一票通过验收**，只是把下一步定位到「选项 UI 输入」。

## 下一步要做什么（未做）

- 在选项 UI 出现时注入 `MenuSelectAction` / 方向键，把 `DisplayPlayerConversationOptions`
  走完；或
- 换一个没有对话锁的 Past 场景做第 3 项证据。

两者都属夹具能力扩展，本轮没有时间窗再验证一次，故不声称完成。

## 边界

- 产品源码本轮**未改动**（只改夹具）。
- 每个窗口只停自己 `OWNED` 的 PID，未触碰其它进程。
- 九窗的完整 `build/native-619-w*` 目录已删，只保留上表的决定性读数。
