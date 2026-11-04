# #94 鼠王一阶段：原生双端窗首次 `PASS`（dialogue + burrow）（2026-11-05）

关联 [#94](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/94)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

本轮在 #91 收口、#93/#95 记入口阻塞之后，跑通 #94 的既有夹具。
**这是 #94 首次拿到两个真实 `EtG.exe` 的 `applied verdict = PASS`。**

## 一、窗口

`build/native94-20261105`，wrapper `tests/test_boss_presentation_rat_native.ps1`
（`-Cases dialogue,burrow -Seconds 180`），两个真实 `EtG.exe`，`runnerExit=0`。
分析器 `analyze_rat_receipts.py`：

```
verdict = PASS   failures []   problems []
cases = { dialogue: PASS, burrow: PASS, mech-transition: SKIPPED }
```

`status` 是 `NATIVE_OBSERVED_REVIEW_REQUIRED`（wrapper 的既有口径：原生读到了，
但格子是否算验收要人来判，不是自动通过）。

## 二、主机侧读数（A）

### dialogue（N1 镜头/UI + 身体动画）

```
objectExists  entry=ResourcefulRat_Boss prefab=ResourcefulRat_Boss spawned=True
screenVisible 文本框真的出现在鼠王身上
              seen=True parentIsRat=True
              text=「我刚刚热了身，现在我要融化你！」
              sourceLang=CHINESE
              key=#RATFIGHTINTRO_START_POSTVICTORY  textboxFrames=7
screenVisible finished=True phases=5 advanceRequests=1
peersSync     advancePresses=1
```

注意 `phasesSeen=6`（stage 段）与 check 里 `phases=5` 的差别是采样点不同，不是矛盾。

### burrow（N3 钻地→机甲房 / N4 退场）

```
objectExists ManualDeathHandling=True  OverrideKillCamTime=5  TrackDuringDeath=True
screenVisible clipSequence=intro_idle>idle_front>idle_left>run_left>dodge_left>pitfall
              move=True dodge=True pitfall=True        ← 三族齐全（别名族判定）
peersSync     EnablePitfalls 真的翻了格：before=0 after=16 cells=16
screenVisible BossKillCam 接受原生倒计时：countdownSeen=True countdown=4.983434
peersSync     goneFrame=3637（原生死亡序列销毁了鼠王 actor）
```

### 性能（同窗口）

```
A frames=806  p50=16.57 p95=17.03 p99=17.02 max=1191.5 over50=2 over100=2
B frames=811  p50=16.51 p95=16.52 p99=16.57 max=1176.1 over50=2 over100=1
```

`max`/`over100` 都落在启动帧，与既往 34 窗一致。

## 三、客机侧读数（B）

```
dialogue  samples=484 maxTextBoxes=0 controlSeen=True controlMax=1
burrow    goneFrame=2074 tombstoned=True
          retiringClips=run_left>dodge_left>pitfall  retiringFrame=1525
```

**客机钻地三族是真的重放出来了**（`retiringClips` 与主机 `clipSequence` 同三族）。
但客机 `maxTextBoxes=0` —— 对白框没有跟到客机。

## 四、这一格的真实缺口（已登记，不掩盖）

`UNCOVERED(product-gap:rat-intro-dialogue)`：0x70 只发 Boss 状态
（`src/EtgMultiplayerBosses.cs:182-285`），**没有 TextBox 通道**；
客机副本组件全冻结（`src/EtgMultiplayerMod.cs:2473-2498`），客机不跑鼠王入场。

⇒ N1 的「对白框」这一半**客机侧不成立**，主机侧成立。
按判据口径，它算 `UNCOVERED(product-gap:rat-intro-dialogue)`，不算通过。

## 五、本轮可勾与不可勾

**可勾（主机原生 + 客机有对应读数或原生不适用）**：

- N3 身体动画：钻地三剪辑 `run_left>dodge_left>pitfall` 主机原生播完；
- N3 附属对象：`EnablePitfalls` 翻 16 格（`before=0 after=16`）；
- N3 镜头/UI：`BossKillCam` 接受原生倒计时 4.983；
- N4 退场：主机 `goneFrame=3637`、客机 `retiringClips` 同三族 + `tombstoned=True`。

**不可勾**：

- N1 对白框的客机侧（`product-gap:rat-intro-dialogue`，0x70 无 TextBox 通道）；
- `mech-transition` case 本窗 `SKIPPED(not-selected)`，没有读数。

## 六、边界

- `arena` 是单房间 staged，**不冒充跨房**：`UNCOVERED(fixture:staged-same-room)`。
- 格栅动画与坑洞物理是夹具缺口（`grate-animation-not-authored`、
  `pitfall-physics-not-authored`），不是产品读数。
- 对白嘴型不可观测（原生协程没有嘴型调用），只用文本出现代证「对白框在」。
- 本窗产品未改；用的是既有夹具与既有分析器。
