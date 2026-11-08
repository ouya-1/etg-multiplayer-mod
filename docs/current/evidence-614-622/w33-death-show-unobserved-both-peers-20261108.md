# w33：死亡演出**两端都没有读数**，不是客机独有的缺口

## 读数（w33，两端各自 `PILOT-OBSERVE heartbeat` 全程）

```
主机 A  BOSS-FIXTURE PILOT-OBSERVE heartbeat death=0 gone=0 clips=[core_idle] freeze=0 credits=1 settlement=0
客机 B  BOSS-FIXTURE PILOT-OBSERVE heartbeat death=0 gone=0 clips=[]         freeze=0 credits=1 settlement=0
```

**两端 `death=0`、`gone=0`。**

## 这纠正了什么

我此前把「客机没有 death 截图」记成客机的观测缺口。实际情况是：

- 主机**有** `death.png`，但那只是 `BossFixtureSamplePhase("death")` 的相机快照
  （`tests/RealPlayBossPresentationFixture.cs:1681`），触发条件是
  **boss 血量归零**，不是「boss 进入死亡剪辑」。
- 真正的死亡演出读数来自夹具自己的 `PilotDeathClipFrames`
  （`tests/fixtures/boss-presentation-pilot-past-room/RealPlayBossPresentationPilotPast.cs:466-470`），
  它读 `PilotLastClip` 里是否含 `death` / `die`，且要求
  `actor.healthHaver` 已死。**两端全程 0。**

**所以「死亡演出」这一半在双端都没有观测到**，不是客机独有。

## 更强的一条读数：**从头到尾就没变过**

w33 客机三条心跳（首、中、末）：

```
[首] PILOT-OBSERVE heartbeat death=0 gone=0 clips=[]          freeze=0 credits=1 settlement=0
[中] PILOT-OBSERVE heartbeat death=0 gone=0 clips=[]          freeze=0 credits=1 settlement=0
[末] PILOT-OBSERVE heartbeat death=0 gone=0 clips=[]          freeze=0 credits=1 settlement=0
```

主机三条：

```
[首] PILOT-OBSERVE heartbeat death=0 gone=0 clips=[core_idle] freeze=0 credits=1 settlement=0
[中] ...（同上）
[末] ...（同上）
```

**两端从第一条心跳起就已经是 `credits=1`。** 观察器启动时结局早已发生，
所以它**从未观测到死亡演出的任何一个阶段**。这不是「演出了但没采到」，
是**观察窗口根本没覆盖那一段**。

## 截图时机的旁证

w33 两端 `screenshots/death.png`：

| 端 | 时刻 | 大小 | 内容 |
|---|---|---|---|
| 主机 | 12:47 | 477 KB | **战斗中**的巨舰与弹幕 |
| 客机 | 12:54 | 46 KB | **结算页**「地牢已破」 |

两者相差 7 分钟，内容完全不同。说明两端的 `death` 相位截图触发点
各自落在流程的不同位置——**主机拍在战斗里，客机拍在结算后**。

## 为什么是 0

`credits=1` 说明时间隧道结局过场**已经开始**。而 `PilotPastController.HandleBossKilled`
（`decompiled/PilotPastController.cs:282-328`）的顺序是：

```
:287  ToggleFriendAndJunk(true)
:293  WarpToPoint
:315  Pixelator.Instance.FreezeFrame()
:316  BraveTime.RegisterTimeScaleMultiplier(0f, ...)   ← 时间冻结
:326  ttcc.HandleTimeTubeCredits(...)                  ← credits 从这里开始
```

**在 credits 开始之前**，`BossFinalRogueDeathController.OnBossDeath` 应该先跑完死亡演出。
但 `PilotDeathClipFrames` 读的是 `PilotLastClip`，来自本夹具采样的
**boss 身体动画剪辑名**。如果 boss 在 `:315` 的 FreezeFrame 之后被隐藏/销毁，
采样就再也读不到 `death` 剪辑。

**这是夹具采样时机的问题，不必然是产品缺陷。**

## 与 #619 第 3 项的关系

第 3 项判据是「真实双端正常 Past 全段表现和结局成立」。其中：

| 子项 | 状态 |
|---|---|
| 结局链（credits / 胜利页） | ✓ 两端 `credits=1` |
| 战斗画面呈现 | ✓ 双端截图都有完整巨舰、弹幕、UI |
| **死亡演出** | **✗ 双端都无读数** |
| `Salvage` 可见性 | ✗ 客机多出（已归因，未修） |
| 三个缺失 shader 的实见效果 | ✗ 无读数 |

**「死亡演出无读数」是双端共同缺口，不能记成客机缺陷。**

## 下一步需要什么

要让夹具在 `BossFinalRogueDeathController` 真正播放死亡剪辑的那几帧采样并截图，
需要一个新的触发点（现有 `SamplePhase("death")` 挂在战斗计时上，时机不对）。

本轮不改进夹具。

## 边界

- 只有 w33 一个窗口的读数；w31/w32 的同类行需另行核对才能推广。
- 「为什么是 0」给出的时序解释是**静态推断**，没有逐帧读数支撑。
