# #332 / #84 Gorgun 双端六维（2026-11-03）

关联 [#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) 六维口径，
主体 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)。

本轮把 arena 用例此前**没有**的两维补上：镜头/UI、音效/音乐起停。#332 的服务条款是
「独立原生双端六维观察：身体、附属对象、粒子拖尾材质、灯光屏幕、镜头 UI、音效音乐起停」，
前四维 #84 已有判据，后两维此前只有 room-entry 用例采。

## 新增的量具（都在 `tests/RealPlayBossPresentationGorgun.cs`）

| 维度 | 出口 | 形式 |
|---|---|---|
| 镜头/UI | `GameUIRoot.Instance.BossHealthBarVisible` + `GameUIBossHealthController.m_extantBosscard.bossSprite.IsVisible` | 逐帧并集（两端都采） |
| 音乐起 | `DungeonFloorMusicController.SwitchToBossMusic(string,GameObject)` prefix | **时刻**（帧号 + 曲目名 + 发起者） |
| 音乐停 | `EndBossMusic()` / `EndBossMusicNoVictory()` prefix | **时刻** |
| 音效 | `AkSoundEngine.PostEvent(string,GameObject)` prefix，发射器按父链归属这一场 boss | 计数 + 事件名集合 |

三处 Harmony 前缀都照 `RealPlayBossPresentationOldKing.cs:320-332` 的既有先例。
**参数名必须与原生签名逐字一致**：`AkSoundEngine.PostEvent(string in_pszEventName, GameObject in_gameObjectID)`
（`decompiled/AkSoundEngine.cs:988`）。第一次跑写成 `eventName`/`emitter`，Harmony 抛
`Parameter "eventName" not found`，整条音效维度空白——与 `Exploder.DoDistortionWave` 那次是同一类错误
（`RealPlayBossPresentationGorgun.cs:366-372` 已有注释），本轮在音频这侧又踩了一次。

## 窗口 `build/i84-sixdim3-20261103`（150 s，单周期）

```
A: status=INCOMPLETE passed=False checks=17 unobserved=1
B: status=PASS       passed=True  checks=9  unobserved=0
analyzer: checks=26 failed=0 incomplete=1 -> INVALID(incomplete-unobserved)
```

26 条判据**零失败**；唯一 `unobserved` 是既有的「权威端玩家石化」（见 `issue84-gorgun-fixture-20261103.md`，
与本轮新增两维无关）。

### 镜头/UI

```
A: cameraUi card=True  bar=True
B: cameraUi card=True  bar=True
```

### 音乐起停（时间敏感 ⇒ STRICT）

```
A 21:52:25.8518512  SwitchToBossMusic  Play_MUS_Boss_Theme_Beholster  frame=3038  source=Meduzi(Clone)
B 21:52:25.9079991  SwitchToBossMusic  Play_MUS_Boss_Theme_Beholster  frame=1533  source=BepInEx_Manager
      Δt = 56.1 ms   STRICT（同一曲目名，非窗口配对）

A 21:52:46.3469894  EndBossMusic  frame=4262
B 21:52:46.3733657  EndBossMusic  frame=2755
      Δt = 26.4 ms   STRICT
```

- 曲目名两端一致（`Play_MUS_Boss_Theme_Beholster`），不是客机串台。
- **停止时刻与死亡同帧**：A 端 `deathFrame=4262`，`musicStopFrame=4262`。这不是夹具伪造的
  `EndSequence` 胜利音乐，而是原生 `HealthHaver` 死亡那条路自己停的。
- 两端 frame 号不可直接比（各自进程帧计数原点不同），所以配对用的是 `MUSIC-TRACE utc`。

### 音效

```
A bossAudioEvents=17  Play_UI_boss_intro_01 / Play_VO_gorgun_laugh_01,02 / Play_ENM_gorgun_dive_01,02
                      Play_ENM_gorgun_breech_01,02 / Play_ENM_gorgun_gaze_01 / Play_VO_gorgun_attack_01
                      Play_ENM_death / Play_CHR_general_death_01 / Play_ENM_statue_glow_01 / Stop_MUS_All
                      Play_MUS_Boss_Theme_Beholster / Play_OBJ_… 
B bossAudioEvents=9   Play_VO_gorgun_laugh_01,02 / Play_ENM_gorgun_dive_01,02 / Play_ENM_gorgun_breech_01,02
                      Play_VO_gorgun_attack_01 / Play_ENM_statue_glow_01 / Play_OBJ_boulder_break_01
```

B 端 9 条里有 8 条与 A 端同名，且是**客机本地** `PostEvent`（由 0xBF authored audio 重放触发），
证明这条通道对 boss 也真的出声。

## 判据与边界（如实保留）

**能勾的**：

- 入场 N1「音效/音乐」：真实 `SwitchToBossMusic` 已捕获，**且 B 端实际播放并停止**（Δ56.1 ms / 26.4 ms，
  STRICT）。原格写的是「B 实际播放/停止待验」，现已有读数。
- 死亡 N4「音效/音乐」：真实死亡事件与音乐起停已在同一帧读到（`deathFrame == musicStopFrame == 4262`）。

**不能勾的**：

- 入场 N1「镜头/UI」原格写的是「GenericIntro 卡片/锁输入/镜头/HUD：局部证据，未完整终验」。
  本轮补上了**卡片与血条**两端可见，但夹具里从来没有采过「入场期间是否锁输入」
  （`IsInputOverridden` 只在等待条件里用过，从未作为判据记录），**输入锁这一半仍然缺证**。
- 战斗 N2「音效/音乐」原格要的是「动画/移动/战斗音乐**分开**」。本轮的 17 条是整场并集，
  没有按 N2 阶段切分，也没有区分「动画音效 / 移动音效 / 战斗音乐」三类。
- 转阶段 N3、退场 N5 的音效/音乐格本轮没有单独判据。

**其他边界**：

- 同机双端、正常难度。Steam/异地四端由 #15 追踪，此窗不代证。
- 未做像素/听感验收；上面的 Δ 是调用点到调用点的时间差，不是音频输出对齐证明。
- 首轮 90 s 窗口的 `corpse-shatter` 失败是**夹具窗口时长不足**，不是产品回归：
  meduzi 尸体碰撞只在 `HandlePostDeathExplosionCR` 走完后才挂上
  （`decompiled/MeduziDeathController.cs:49-60`），90 s 把 30 s 的开火窗压到了游戏收尾阶段。
  150 s 下恢复 `pulses=20` 通过。

## 本轮清理

- 窗口输出 `build/i84-sixdim-20261103`（56 MB）、`i84-sixdim2-20261103`（54 MB）、
  `i84-sixdim3-20261103`（54 MB）与 `build/gull-intro-identity-20261103-055024-104`（1 MB）、
  `local/authored-audio-i372-20261103-…`（2 MB）已删除，合计 167 MB。
- 保留：`docs/current/issue332-gorgun-six-dimension-20261103.json`（3.5 KB，本文两端的
  cameraUi / audioMusic 字段、分析器结论与 STRICT 配对时刻）。
- 未清理：`build/EtgMultiplayerMod.dll`（当前候选，`build_and_run.ps1 -BuildOnly` 产物）保留，
  后续原生窗口还要用它。`build/i182.json`、`build/i372.json` 等票面回读副本可删除，本轮暂留。
- 旧窗口目录 `build/goal-20261103-i372r*` 已不在（更早轮次清理）。

## 续轮：N1 输入锁与 N2 战斗期血条（2026-11-03 晚）

上一节留下两处缺口，本轮补掉。轻量证据见
`docs/current/issue332-gorgun-n1n2-20261103.json`。

### N1「镜头/UI」的锁输入

原生入口是 `GenericIntroDoer.cs:572` 的 `SetInputOverride("BossIntro")`（`:858` 清除），
相邻一步是 `:575` 的 `PreventPausing`。判据照 `RealPlayBossPresentationOldKing.cs:2062`：
读 live 对象的 `PlayerController.IsInputOverridden`，**不打补丁**。

窗口 `build/i84-n1input-20261103`：

```
A: card=true  bar=true  inputOverride=true  preventPausing=true   checks=17 failed=0
B: card=true  bar=true  inputOverride=true  preventPausing=true   checks=9  failed=0
```

两端四项全真 ⇒ N1 镜头/UI 格勾选。

### N2「镜头/UI」的战斗期血条

`SampleUiAndMusic` 此前只在 intro 阶段（经 `SampleIntro`）被调，战斗阶段没有采样点。
补了两个调用点后仍读不到 A 端，因为血条累加写在了 `ObserveAuthority` 里——那是 A 专用的。
最终把它折进两端都跑的 `SampleUiAndMusic`，并在 `ObserveAuthority` 补上非 intro 阶段的调用。

三次窗口的读数正好把两个夹具缺陷都暴露出来：

| 窗口 | A 战斗期血条 | B 战斗期血条 | 说明 |
|---|---:|---:|---|
| `i84-n2bar-20261103` | 603 帧 | 0 | 累加只在 A 端分支 |
| `i84-n2bar2-20261103` | 0 | 305 | 删掉 A-only 块后 A 端没有调用点 |
| **`i84-n2bar3-20261103`** | **603 帧** | **304 帧** | 折进共享采样器后两端都对 |

`i84-n2bar3`：`checks=27 failed=0`，A 端 18 项 / B 端 9 项。

**只勾「血条战斗期可见」这一半**：票面原格写的是「Boss 血条/战斗镜头」，
战斗镜头的运镜本身本轮仍未采，已在票面注明。

### 本轮清理

`i84-n1input`、`i84-n2bar`、`i84-n2bar2`、`i84-n2bar3` 四个窗口目录各约 54 MB，
共 216 MB，全部删除。保留 `issue332-gorgun-n1n2-20261103.json`（4 KB）。
