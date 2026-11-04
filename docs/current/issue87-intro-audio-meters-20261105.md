# #87 Mine Flayer：N1 入场与音效/音乐量具（2026-11-05）

关联 [#87](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/87)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

本轮只改夹具与分析器，**产品源码一行未动**。补的是 #87 六个阶段里此前
**完全没有量具**的两维：N1 入场、以及贯穿 N1/N2/N4/N5 的音效与音乐。

## 一、两维此前为什么零读数

### N1 入场

夹具从 2026-10-24 建票起只泵 `MineFlayerShellGameBehavior`，**从不调
`GenericIntroDoer`**。所以「原版入场有没有走完相位」「客机上入场有没有被画出来」
这两件事，本票一个读数都没有。

票面此前把这一格登记成 `UNCOVERED(product-gap:client-boss-intro-gull-only)`，
依据写的是 `src/EtgMultiplayerBosses.cs:199-233/:588/:791`。**这个依据已经过时**：
Gull-only 在 `72434090`（2026-10-25, #317）就泛化成了全 Boss——

- `SelectBossIntroDrawState(byte flags)`（`src/EtgMultiplayerBosses.cs:249-257`）只要求
  bit0（入场在跑）+ bit3（本帧有可回放素材），**没有任何 Gull 判定**；
- 主机侧 `SelectBossIntroMaterial`（`:216-`）对非 Gull 用**它自己的** `actor.sprite` 填素材
  （注释写明「决不复用 Gull 的 animator」）；
- `MineFlayer` prefab 直读确认带 `GenericIntroDoer`
  （`introDirectionalAnim=intro`、`BossMusicEvent=Play_MUS_Boss_Theme_Beholster`）。

所以缺的是**夹具**，不是产品。该 UNCOVERED 已改为
`fixture-not-driven:mineflayer-intro` 并写明理由；旧标签不再对本票成立。

### 音效/音乐

`AkSoundEngine.PostEvent` 与 `DungeonFloorMusicController` 的起停此前在本票零量具。
普查把 N1/N2/N4/N5 的音频格判「适用」（prefab 有 12 条 `eventAudio`，含
`mine_flayer_intro`），但没有任何窗口能回答「这一次到底响没响」。

## 二、驱动方式（都用原版自己的路径，不新写演出）

### N1：`GenericIntroDoer.TriggerSequence`

`m_room` 由 `AIActor.Spawn` → `DungeonPlaceableUtility.InstantiateDungeonPlaceable`
遍历 `IPlaceConfigurable` 时经 `ConfigureOnPlacement`（`GenericIntroDoer.cs:512`）写入，
所以夹具**不需要自己接房间**——spawn 完之后直接 `TriggerSequence(player)` 即可。
这与 #84（Gorgun）、#91（Wallmonger）用的是同一形态。

入场阶段插在 `mineflayer-ready` 之后、`shell-natural` 之前；A 侧等
`m_currentPhase >= 5 && !m_isRunning`（超时 40 s），B 侧什么都不做。

**副作用的恢复交给原版自己**：`EndSequence`（`GenericIntroDoer.cs:840-880`）里
`:854 GameManager.Instance.PreventPausing = false`、`:855-861 ClearInputOverride("BossIntro")`、
`BraveTime.ClearMultiplier`、`GameManager.IsBossIntro=false`、`m_isRunning=false`，
并在 Cleanup 相位把 `spriteAnimator.enabled` / `audioAnimator.ChildAnimator.spriteAnimator.enabled`
重新启用。夹具不绕过、不提前解除任何一项。

### 音效/音乐：两个只读 prefix

- `AkSoundEngine.PostEvent(string, GameObject)` prefix：参数名与原生签名**逐字一致**
  （Harmony 按参数名解析实参，#84 记过这条教训）。
- `DungeonFloorMusicController.SwitchToBossMusic` / `EndBossMusic` / `EndBossMusicNoVictory`。

## 三、归属口径（两端不同，不能互相代替）

- **主机**：按父链判发射器是否属于这具 boss（最多上溯 8 层）。
- **客机**：客机上没有原生 boss 实例，按产品重放发射器的 `EtgmAudio_` 前缀判
  （与 #91 同一条口径）。用主机那套父链判会恒为 0，那是量具盲区而不是产品没重放。

判据因此只回答「**这一侧**有没有真的发生」，**不比较两端名字集合**。

## 四、判据（全部可证伪，分析器自检 15 项控制）

夹具（`RealPlayBossPresentationMineflayer.cs` 的 `MineflayerEvaluate`）：

| 组 | 端 | 判据 |
|---|---|---|
| `intro` | A | 原版入场走过 ≥5 个相位、`m_isRunning` 真置过、且以 `completed` 收尾、无越界相位 |
| `intro` | A | 主机在入场期确实发过入场素材（`materialIds` 非空）——只作读数 |
| `intro` | B | 客机从通用素材通道真的建出过入场精灵（帧数、峰值、spriteId 三者都非零） |
| `audio` | A/B | 两个量具都装上 |
| `audio` | A/B | 本端确实响过 boss 音效 |
| `audio` | A/B | 本端 boss 音乐确实起过 |

分析器（`tests/analyze_mineflayer.py`）用收据里的原始读数**重算**同一组，
不信任夹具自报。新增三条负控证明它们不是恒绿：

```
SELFTEST-OK host intro never finished -> FAIL_NATIVE
SELFTEST-OK client never drew intro material -> FAIL_NATIVE
SELFTEST-OK no boss sound events -> FAIL_NATIVE
MINEFLAYER_ANALYZER_SELFTEST controls=15 failures=0
```

旧收据（`native87vfxch-20261104`）在新增判据下**是红的**——它的 `audio`/`intro` 段
根本不存在。这证明判据能分得开「加了量具」与「没加」。

## 五、边界（先说清楚）

**超时不静默继续。** `MineflayerWaitUntil` 自身超时只打日志、不抛。入场没走完就开跑
`shell-natural`，会在「输入被 `BossIntro` override 锁住、时标仍是 0」的状态下采集——
`FrameDelayedTriggerSequence` 的 `:566/:572/:575` 只在 `EndSequence` 的 `:853-871` 才恢复。
所以 A 侧等完 40 s 后显式判 `mineflayerIntroCompleted`，为假即 `FAIL_HARNESS` + `yield break`，
不把这一窗后续阶段当读数。

**入场有两处不可逆副作用**（原版行为，不是夹具新加的保护）：
`FrameDelayedTriggerSequence:602` 的 `DestroyAllProjectiles()`（一次性清场）与
`:543` 的 `m_room.Entered -= PlayerEntered`（单向退订）。其余副作用都在 `EndSequence` 里逐项恢复。
`aiAnimator.ChildAnimator.spriteAnimator.enabled` 的重新启用发生在 Cleanup 相位体
（`:443-451`）而非 `EndSequence` 内，顺序是「先启用、`:456` 再 `EndSequence`」，之后无再次禁用。

- 本轮**没有开新原生窗**。以上是量具与判据就位 + 离线门通过，
  **不是**这两格的验收。真读数要等下一窗。
- `MineflayerObserveIntro` 客机分支读 `bossIntroSprites`（产品自己的入场精灵表）。
  它证明「产品建了对象」，**不**证明像素与主机一致。
- 音效判据只判「这一侧响过」，不判「两端响的是同一条」。多集比对需要两端都在
  同一窗口采到，属于下一窗的事。
- 判据口径是「按各格既有定义成立」，不是「任意更严的判据也成立」。

## 六、离线门

```
wrapper -ValidateOnly        -> VALIDATE_OK
wrapper -CompileOnly         -> COMPILE_ONLY_DIAGNOSTICS=errors=0 warnings=158
analyzer --selftest          -> controls=15 failures=0
rules-selftest               -> MINEFLAYER_RULES checks=39 failures=0
rules 变异（AnchorTolerance 0.05 -> 100）-> 被拒，checks=39 failures=1
```

编译门用的候选 DLL 是当前 `build/EtgMultiplayerMod.dll`（产品源码本轮未改）。

## 七、独立核验（只读静态，未执行）

一个独立静态核验（Opus，只读、不执行命令）逐条确认了本轮的三个关键前提：

1. **顺序**：`Barrier("mineflayer-ready")` → `MineflayerEnterStage("intro")` → A 侧块 →
   `Barrier("mineflayer-intro-done")` → `MineflayerEnterStage("shell-natural")`，客机侧
   `if (role == "A")` 无 `else`，确实什么都不做。
2. **恢复**：`EndSequence` 内 `ClearInputOverride` / `PreventPausing=false` /
   `BraveTime.ClearMultiplier` / `IsBossIntro=false` / `m_isRunning=false` 逐项在位。
3. **成员名**：`m_isRunning`(`GenericIntroDoer.cs:77`)、`m_currentPhase`(`:83`)、
   `bossIntroSprites`(`src/EtgMultiplayerBosses.cs:21`，键类型确为 `int`) 均存在且可读。

它同时指出三处必须写在旁边的事实，已分别落到夹具与本文第五节：
超时不阻断、ChildAnimator 的启用点在 Cleanup 相位体内、以及两处不可逆副作用。

**核验的边界**：它是纯静态的，未编译、未跑夹具、未开游戏，所以只能支持到
「副作用恢复层面」；「实跑中读数不变」仍需下一窗的执行证据。
