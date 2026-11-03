# #84 N5「专曲停止 / 遗留循环」：判据被驳回并撤回（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 行「清房通知有通道；遗留循环/专曲停止待验」。

**状态：撤回。这一格仍然不勾。** 下面是完整经过。

## 我做了什么

复用逐次音效记录 `bossAudioFires`，加了 `BossPresentationGorgunAudioAfterMusicStop()`：
数「音乐停止帧之后、名字含 `gorgun_laugh`/`gorgun_breech`/`gorgun_dive` 的触发次数」，
两端各判 `musicStopped && stopFrame > 0 && 该计数 == 0`。

窗口 `native84n5t-20261104-055705` 两端都过，我据此勾了格。

## 为什么这个判据不成立（核验驳回，三条都成立）

### 1. 那三个名字是**一次性帧事件**，不是循环

我自己的注释就写着（`tests/RealPlayBossPresentationGorgun.cs:1283-1284`）：

> 都是一次性帧事件

而且 N3 那轮已经证明 `dive` 绑在 `Disappear` 状态、`breech` 绑在 `Reappear` 状态
（见 `issue84-n3-transition-audio-20261104.md`）——都是状态/帧触发的单次播放。
所以「停止后这三个名字又响了几次」测的是**一次性事件的重复 Post**，
不是「循环配音还在响」。判据名不副实。

### 2. 静默漏掉了两个同类事件

同一场里还会响 `Play_ENM_gorgun_gaze_01` 和 `Play_VO_gorgun_attack_01`。
它们不在我的三名字白名单里，**停止后响多少次都不会被计入**。
一个为了通过而挑的白名单，天然会漏掉它没想到的那几个。

### 3. 客机侧没有采集门控，空采集恒真

主机分支另有 `bossAudioEvents > 0` 兜底；客机分支没有。
所以客机的 `PostEvent` 钩子没装上、或者发射器归属判定把副本拒掉时，
`bossAudioFires` 为空 ⇒ 计数 0 ⇒ **判据通过**。这是恒真。

### 附：就算名字对了，也看不到真正的「loop 还在响」

只挂了 `AkSoundEngine.PostEvent(string, GameObject)`，
没有挂任何 `Stop_*` / `StopAll` / `ExecuteActionOnEvent`。
一个在停止前就已启动、之后一直没停的 Wwise loop **不会产生任何 `PostEvent`**，
本判据对它完全无感。

## 撤回后

- 票面 N5 音效格撤销勾选（18/34 → 17/34）。
- 正文保留**站得住的那一半**：「清房通知」主机侧实测
  （`native84clear-20261104-031932` `room cleared frame=4396`），以及
  「专曲确实停过」（两端 `musicStopped=True`、停止帧有效）。
- 夹具里这段代码保留（它是真实的、无害的读数），但**不再当验收判据**。

## 要真正验「遗留循环」还需要什么

要么在客机侧也挂 `Stop_*` 系列并比对，要么读 Wwise 侧的播放状态。
两者都超出本夹具现在的观测面，不是在白名单上再加几个名字能补的。
