# `credits=1` 不是可信的阶段判据：`IsTimeTubing` 是 static 且从不按层清理

日期：2026-11-08
方法：读 `decompiled/TimeTubeCreditsController.cs`，未跑窗口。

## 事实

```csharp
// :8
public static bool IsTimeTubing;

// :94  HandleTimeTubeCredits 协程开头
IsTimeTubing = true;

// :329  同一协程末尾
IsTimeTubing = false;
```

`IsTimeTubing` 是 **static**，只在 `HandleTimeTubeCredits` 协程的**开头和末尾**成对设置。
如果该协程被中断（换场景、关卡销毁、超时、协程宿主禁用），`:329` 就执行不到，
这个 static 会**永久停在 true**。

而 `GameManager` 换层时调的清理：

```csharp
// TimeTubeCreditsController.cs:60-64
public static void ClearPerLevelData()
{
    PreAcquiredTunnelInstance = null;
    PreAcquiredPastDiorama = null;
}
```

**不重置 `IsTimeTubing`。**

## 影响

夹具 `RealPlayBossPresentationPilotPast.cs:508` 用 `TimeTubeCreditsController.IsTimeTubing`
写心跳里的 `credits=`，而心跳又从观察窗**第一秒**就开始打。
所以只要同一进程此前跑过结局（或上一局被中断），`credits=1` 会在本局一开始就为真,
**与该局是否真的进入 credits 阶段无关**。

w33 的读数正是这个形态：

```
[首] PILOT-OBSERVE heartbeat ... credits=1 ...
[中] PILOT-OBSERVE heartbeat ... credits=1 ...
[末] PILOT-OBSERVE heartbeat ... credits=1 ...
```

三条全 1、且首条就是 1。当时把它读成「观察器一开始就在 credits 阶段」，
现在的解释更直接：**这是一个不会自己归零的 static**。

## 该判据不能用来做什么

- 不能用 `credits=1` 断言「本局已进入结局」。
- 不能用它判断「客机也走到了 credits」。
- w18 系列里「`credits=1` 说明 `PilotPastController.OnBossKilled` 已经跑起来」
  这条**推得过头**：同一窗口里 `heldBy=[past, time tube]` 才是真正的证据
  （`"time tube"` 输入覆盖由 `HandleTimeTubeCredits` 自己设），`credits` 只是旁证。

## 这一条不改变 #619 的结论

- 光柱那条结论基于 `rogue-beam` 的几何/材质/图集尺寸读数，与 credits 无关。
- 但**死亡演出/结局段**要作验收时，必须换一个能真正区分阶段的判据
  （例如 `heldBy` 里出现 `time tube`、或直接在场景里找 `TunnelThatCanKillThePast`）。

## 边界

- 上述由源码直接读出。
- 未统计历史各窗口中「`credits=1` 其实是残留」的具体次数；
  能确定的只是**这个判据本身不可靠**，不宣称此前每条 credits 结论都错。

## 现场印证（w43，同日）

w43 是全新进程启动的双端窗口，同一夹具、同一路线：

```
主机 126.90  PILOT-OBSERVE heartbeat death=0 gone=0 clips=[core_idle] freeze=0 credits=0 settlement=0
主机 156.93  PILOT-OBSERVE heartbeat death=0 gone=0 clips=[core_idle] freeze=0 credits=0 settlement=0
```

**`credits=0`**。而 w33 在同一夹具、同一阶段读到的是 `credits=1`。
两次唯一的差别是进程历史（w33 那个进程此前跑过结局段）。

这印证了「`credits` 反映的是进程内的残留状态，而不是本局的阶段」。
