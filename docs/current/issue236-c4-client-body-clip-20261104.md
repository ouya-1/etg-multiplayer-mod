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

> **本文曾据一份不含补丁的候选判过一次「成立」，已撤回。** 那一轮用的是
> `local/issue4-20261104-015355660-b362f981`，构建于 01:53:56，而
> `src/EtgMultiplayerBosses.cs` 的补丁改于 01:57:55；候选内那份源码 99,860 字节，
> 当前 100,091 字节，**DLL 里没有 `TryStartClientOldKingIntro`**。
> `build_review_candidate.ps1` 从当时的工作树取源，`result.json` 的 `baseline.head`
> 只是一条 Git 提交号，不反映未提交改动，所以我当时没看出差别。
> 下表最后一行的读数来自**重建后**的候选 `local/issue4-20261104-023516648-1478f5f1`
> （源 100,091 字节，与当前文件逐字节等长），窗口 `native236v2-20261104-023601`。

| 窗口 | 量具 | 产品 | 客机入场期读数 | 判定 |
|---|---|---|---|---|
| `native236c4-20261104-012500` | 粘性标志（错） | 修前 | 0 条真切换，4 条被误标 `@intro` | 假通过 |
| `native236c4b-20261104-013309` | 当帧标志（对） | 修前 | 0 条（4 条全 `@after`） | **正确失败**（对照） |
| `native236v2-20261104-023601` | 当帧标志 + 只数真切换 | **修后（含补丁）** | 2 条 `@intro` | **正确通过** |

修后窗口（候选 `local/issue4-20261104-023516648-1478f5f1`，DLL SHA256
`f227dc83f30e695f37240349c7c9ffd48beb8964e47c14a3e21efeb75e6bec79`，
`status=PASS`，两个真实 `EtG.exe`）：

```
OLDKING-CHECK True the client replica's body clip really changed while the entrance was
actually running (body:throne_idle@intro/f1636 -> body:throne_throned@intro/f2232
-> body:throne_idle@after/f2439 -> child:king_die@after/f2439
-> body:throne_death@after/f2647 -> body:throne_throned@after/f2650)

产品日志（同一客机）：
oldking client intro clip id=0 clip=throne_idle phase=0
oldking client intro clip id=0 clip=throne_throned phase=4

主机侧同一日志文件：0 条（`hosting` 守卫）
```

`clientBodyClipSwitches=5`、`clientBodyEntranceSwitches=1`、
`rootClips=["throne_idle","throne_throned","throne_death"]`。

## 五、时序对齐

剪辑切换由**产品广播的相位号**驱动（`frame.phase >= 4`），不是按墙钟猜的，
这一点由客机日志直接坐实：

```
B/realplay.log   BOSS-ANIM ... clip=throne_idle ... flags=95 phase=3 intro=1
B/BepInEx        oldking client intro clip id=0 clip=throne_idle   phase=0
B/BepInEx        oldking client intro clip id=0 clip=throne_throned phase=4
```

即客机在相位 3 仍握 `throne_idle`、到相位 4 才换 `throne_throned`，与产品
`frame.phase >= 4` 的谓词一致，没有 off-by-one。

**跨端时刻差本轮没有测到。** 主机侧只有相位时长（`CameraOutro@69` 帧这类），
没有逐帧时刻戳，也没有两端共享时钟的对齐记录，所以「Δ ≈ 一个 10 Hz 广播周期」
这一说法**不成立为实测**，撤回。要测它需要在窗口里同时记录两端的相位进入时刻。
本窗口能证的是**相位序**正确，不是**相位时差**。

## 六、同窗的一条无关失败（不属本票）

窗口 `native236c4c`（**已删除，读数无法复核**）曾出现：

```
OLDKING-CHECK False no screen-shake row was dropped (limit 16)
OLDKING-UNOBSERVED screenVisible every screen shake of this sequence
                  (57 shake row(s) exceeded the published 16-row budget)
```

`BossIntroOldKingMaximumShakes = 16` 自 `6d5293b8` 起未变。这一条问的是夹具记录了
多少行（容量），不是产品事实，所以它红了不代表产品有问题。

**但本轮没有据此改它，也不建议改。** 理由是证据链断了：

1. 那个窗口已删，「57 次」无法复核；
2. 随后用 128 的预算重跑一窗，两端 `shakes=0` —— 那一窗**一次都没摇**，
   因此既不能证实也不能否证「16 太小」。

按「不为理论上更稳扩大改动」的规则，把 128 改回去了，常量保持 16。
若将来再遇到这条变红，正确做法是**保留窗口**并记下真实摇动次数，再决定预算。

## 七、清理

窗口 `native236c4-20261104-012500`、`native236c4b-20261104-013309`、
`native236c4c-20261104-015536` 已删除（读数已引用在本文）。
`native236v2-20261104-023601` 保留至本轮收尾。
