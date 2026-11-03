# #84 N2「重复」那一半：战斗音乐发起次数（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N2 行「动画/移动/战斗音乐分开；实际播放、重复与停止待验」。

## 这一格原来缺什么

票面把「**重复**」与「播放」「停止」并列。原夹具只有布尔：

```csharp
private bool bossPresentationGorgunMusicStarted, bossPresentationGorgunMusicStopped;
```

它回答「有没有切到战斗音乐」，回答不了「切了几次」。换阶段或重入若让同一场战斗
反复重启战斗音乐，布尔值永远是 `true`，看不出来。

## 改法

`BossPresentationGorgunBeforeSwitchToBossMusic` 里加计数（只加，不改既有布尔）：

```csharp
probe.bossPresentationGorgunMusicStarts++;
```

日志行带上 `count=`，发布字段加 `musicStarts`，两端各加一条判据：

```
role=A  boss music was started exactly once for this fight (no stage re-entry restart)
role=B  client switched to the boss theme exactly once for this fight
```

## 为什么期望恰好 1 次

Gorgun 用的是 `MeduziIntroDoer`（`decompiled/MeduziIntroDoer.cs`），它**不重写**
音乐切换，走通用路径 `decompiled/GenericIntroDoer.cs:563`：

```csharp
GameManager.Instance.DungeonMusicController.SwitchToBossMusic(
    (!string.IsNullOrEmpty(text)) ? text : "Play_MUS_Boss_Theme_Beholster", base.gameObject);
```

该调用位于 `TriggerSequence` 的入场起点，一场战斗只走一次。
（对照：`GatlingGullIntroDoer:215` 与 `MetalGearRatIntroDoer:115` 各自重写，
所以那两族的期望次数需要单独核。）

## 兜底赋值不计数

`SampleUiAndMusic` 里有一条 `music.MusicOverridden` 的兜底：

```csharp
if (music != null && music.MusicOverridden) bossPresentationGorgunMusicStarted = true;
```

它的作用是「hook 没装上时至少不整块空白」。它**不**增加 `MusicStarts`，
否则会把「一次都没发起」粉饰成「一次」。这样 hook 缺失时：
旧布尔判据仍可能过，新计数判据必然失败 —— 这正是想要的。

## 实测

窗口 `native84music2-20261104-030643`（候选 `local/issue4-20261104-023516648-1478f5f1`，
两个真实 `EtG.exe`）：

```
A  GORGUN-PRESENTATION music start track=Play_MUS_Boss_Theme_Beholster frame=2871 count=1 source=Meduzi(Clone)
B  GORGUN-PRESENTATION music start track=Play_MUS_Boss_Theme_Beholster frame=1502 count=1 source=BepInEx_Manager
A  GORGUN-CHECK role=A group=peersSync passed=True name=boss music was started exactly once for this fight
B  GORGUN-CHECK role=B group=peersSync passed=True name=client switched to the boss theme exactly once for this fight
```

两端 `passed=False` 计数均为 0；`tests/analyze_gorgun.py` 复算
`{"status":"PASS_OFFLINE","cycles":1,"receipts":2,"checks":30,"failed":0,"incomplete":0}`。

## 边界

- 只补「重复」这一半。N2 格里的「动画/移动/战斗音乐**分开**」与其余未勾子项不受影响，
  该格**仍不整格勾选**。
- 夹具改动，产品源码一行未动。
