# #236 C4：客机旧王入场身体剪辑——缺口、修法与实测（2026-11-04）

关联 [#236](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/236) C4
「身体动画：客机副本剪辑随主机入场推进，不再恒定」。

## 一、缺口（修前实测）

窗口 `native236c4b-20261104-013309`，候选 `local/issue4-20261103-225639052-45caaf90`。

主机 `phaseRows`：入场相位 0–3 全程 `throne_idle`，**CameraOutro（相位 4）换 `throne_throned`**：

```
phase0 CameraIntro   f4109..4120  clips=[throne_idle]
phase3 BossCard      f4504..4710  clips=[throne_idle]
phase4 CameraOutro   f4711..4779  clips=[throne_idle, throne_throned]   ← 转变
phase5 Cleanup       f4780..5180  clips=[..., throne_fire, throne_death]
```

客机逐帧采样 7311 条，入场相位推进完整（`clientPhase` 0→5，帧 1666..2494），
但**入场 828 帧里根 animator 一次剪辑都没读到**；唯一的 4 次切换全部发生在
帧 2494 之后（`introRunningNow=false`），即死亡演出段。

根因（静态）：`src/EtgMultiplayerMod.cs:2790` 复制体创建时把**所有 MonoBehaviour** 关掉，
`tk2dSpriteAnimator`（`: BraveBehaviour`，不是被跳过的 `tk2dBaseSprite`）在其中；
`BeginClientBossIntro()` 只做 UI/镜头/输入，不驱动任何身体剪辑。客户端有剪辑重放的
只有 Meduzi 一家（`TryStartClientMeduziIntro`）。

## 二、我自己先犯的错（必须留在记录里）

第一版判据用 `bossIntroOldKingRunningSeen` 给每条切换打 `@intro`。这个标志是**粘性**的
「曾经为真」，入场结束后永远为真 ⇒ 4 条死亡段切换全被打成 `@intro`，
判据 `bodyEntranceSwitches > 0` **通过**。窗口 `native236c4-20261104-012500` 就是
这样出的假阳性（帧 2494 时产品报 `clientIntroRunning=0`，最后一条为 1 的采样在帧 2341）。

修法：新增 `bossIntroOldKingClientIntroRunningNow`，每帧**先清 false** 再由当帧
`flags & 1` 置位；序列行改记 `introRunningNow`；标签改 `@intro`/`@after`。

### 第二次假阳性（独立核验驳回，同日修）

改成当帧标志后，判据 `bodyEntranceSwitches > 0` 仍有一个洞：它把
`previous == "-"` 的**第一行观测**也计入。那一行不是切换，只是「本窗第一次读到剪辑」，
所以断言实际退化成「副本在入场期至少有一帧有剪辑」——一次绑定就够，
和票面问的「不再恒定」不是一回事。

修法：`BossIntroOldKingClientEntranceClipSwitches` 增加 `previous != "-"` 条件，
只数真正的换剪辑。同一份保留数据复算：收紧前 2，收紧后 **1**（唯一那条
`throne_idle → throne_throned`）。

## 三、修法（产品）

`src/EtgMultiplayerBosses.cs`，与 Meduzi 同形的最小改动（+54 行，未新增通道/opcode）：

- `TryStartClientOldKingIntro(frame, actor)`：仅客机、仅入场在跑（`flags&1`）、仅旧王 guid；
  按 `frame.phase >= 4` 选 `throne_throned`，否则 `throne_idle`；经 `animator.Library`
  确认剪辑存在后 `enabled = true` + `Play(want)`。
- **不启用 `AIAnimator`**：那会重放原生 AI 与动画事件。只开 `spriteAnimator`。
- `BeginClientBossIntro` 重置两个新字段；`EndClientBossIntro` 逐具 `Stop()` 并
  显式 `enabled = false` 还回原本的关闭状态（`Stop()` 只清播放位、不改 `enabled`）。

## 四、三窗对照

| 窗口 | 量具 | 产品 | 客机入场期读数 | 判定 |
|---|---|---|---|---|
| `native236c4-20261104-012500` | 粘性标志（错） | 修前 | 0 条真切换，4 条被误标 `@intro` | 假通过 |
| `native236c4b-20261104-013309` | 当帧标志（对） | 修前 | 0 条（4 条全 `@after`） | **正确失败**（对照） |
| `native236c4c-20261104-015536` | 当帧标志（对） | 修后 | 2 条 `@intro` | **正确通过** |

修后窗口（候选 `local/issue4-20261104-015355660-b362f981`，`status=PASS`，两个真实 `EtG.exe`）：

```
OLDKING-CHECK True the client replica's body clip advanced while the entrance was
actually running (body:throne_idle@intro/f1655 -> body:throne_throned@intro/f2249
-> body:throne_idle@after/f2571 -> child:king_die@after/f2571
-> body:throne_death@after/f2774 -> body:throne_throned@after/f2780)

产品日志（同一客机）：
oldking client intro clip id=0 clip=throne_idle phase=0
oldking client intro clip id=0 clip=throne_throned phase=4
```

`clientBodyClipSwitches=5`、`clientBodyEntranceSwitches=2`、
`rootClips=["throne_idle","throne_throned","throne_death"]`。

## 五、时序对齐

剪辑切换由**产品广播的相位号**驱动（`frame.phase >= 4`），不是按墙钟猜的：

```
主机 CameraOutro 相位 4 起   10.0436 s
客机换 throne_throned        10.1495 s      Δ = 106 ms
```

106 ms ≈ 一个 10 Hz boss 帧周期（状态广播周期），即「主机进相位 4 → 下一帧广播 →
客机当帧换剪辑」。这是发收相位差，不是窗口配对，未使用 WINDOW 口径。

## 六、同窗的一条无关失败（不属本票）

```
OLDKING-CHECK False no screen-shake row was dropped (limit 16)
OLDKING-UNOBSERVED screenVisible every screen shake of this sequence
                  (57 shake row(s) exceeded the published 16-row budget)
```

`BossIntroOldKingMaximumShakes = 16` 自 `6d5293b8` 起未变，而这一窗摇了 57 次。
这是**夹具容量**断言（记录够不够），不是产品事实；修前窗口同样存在。归属 #376，不在本票改。

## 七、清理

窗口 `native236c4-20261104-012500`、`native236c4b-20261104-013309` 已删除（读数已引用在本文）。
`native236c4c-20261104-015536` 保留至本轮收尾。
