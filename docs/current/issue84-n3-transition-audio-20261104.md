# #84 N3「转阶段音效」按水下状态段取证（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N3 行「转阶段音效/音乐适用性与实际事件待核」。

## 这一格原来缺什么

音效维度此前只有一个总数（`bossAudioEvents`）和一份名字集合，
能证明「这一场有声音」，证不了「转阶段那一段有声音」。
而 Meduzi 的 dive/breech 音效**在入场里也会响**（作者编排的一部分），
所以光看名字存在性会给出错误的肯定。

## 改法

### 逐**次**记录，而不是按名字折叠

`BossPresentationGorgunBeforePostEvent` 里每触发一次就追加一行
`name / frame`（`bossAudioFires`）。

第一版是「按名字聚合成 名-首帧-末帧-次数」。审阅指出那条路会把同名的第二次
触发吃掉：`firstFrame` 只在建行时写，之后只推进 `lastFrame`。
如果入场和转阶段用同一个事件名，转阶段那次就永远看不见——**只会误判成失败，
不会误判成通过**，但仍然是错的记录方式。改成逐次记录后这个问题不存在。

### 判据用**水下状态段**，不是阶段窗口

第一版我按 stage 窗口判（crawl 开始到 stone 开始），**实测直接失败**：

```
A stage crawl 3347 → stone 3817
  Play_ENM_gorgun_dive_02   @2920   ← 入场，在窗口外
  Play_ENM_gorgun_dive_01   @3384   ← 窗口内
  Play_ENM_gorgun_breech_01 @3784   ← 窗口内
```

`diveAudioOutside=1` 说明「这一场所有 gorgun_dive 都必须落在 crawl 窗口内」是错的：
`_02` 就是入场的。

正确的窗口是**原生的水下状态段**（`MeduziUnderwaterBehavior` 的
`Disappear → Gone → Reappear → None`）：

- `gorgun_dive*` 的首次触发必须落在 `Disappear..Gone`（消失动画段）；
- `gorgun_breech*` 的首次触发必须落在 `Reappear..None`（浮出动画段）。

这两段是原作语义（`decompiled/MeduziUnderwaterBehavior.cs:327`
在 Disappear 里 `PlayUntilCancelled(disappearAnim)`、`:370` 在 Reappear 里
`PlayUntilFinished(reappearAnim)`），不是我为凑通过挑的窗口。

## 实测

窗口 `native84n3g-20261104-044755`（候选 `local/issue4-20261104-023516648-1478f5f1`）：

```
A transitions = Disappear(3465) → Gone(3545) → Reappear(3884) → None(3939)
  Play_ENM_gorgun_dive_02   @3037   intro，不计
  Play_ENM_gorgun_breech_02 @3092   intro，不计
  Play_ENM_gorgun_dive_01   @3502   ∈ [3465,3545]  ✓
  Play_ENM_gorgun_breech_01 @3902   ∈ [3884,3939]  ✓
```

判据 `the transition dive sound fired inside the Disappear state and the breech
sound inside the Reappear state` passed；两端 `status=PASS`；
`analyze_gorgun.py` 复算 `PASS_OFFLINE 36 checks / 0 failed / 0 incomplete`。

## 两次被打断的运行

1. `native84n3c`：全部判据都对，但分析器判 `INVALID` —— 石化项 `UNOBSERVED`，
   `landingCleared=False`，伤害源是 `#GOOP`。那是票面已登记的夹具缺陷
   （玩家被放进 Goop ⇒ 持续环境伤害重置无敌期），与本次改动无关。
2. `native84n3f`：`FRAME_HEARTBEAT_STALLED`，游戏启动阶段卡住（`inputReady=False`），
   连判据都没跑。

两次都是**原样记录、换一个新窗口重跑**，没有把失败窗口删掉换成通过的那一份。

## 边界

- 夹具改动，**产品源码一行未动**。
- 这一格只覆盖「转阶段音效有实际事件且落在对应状态段」。
  转阶段的**音乐**（起停/重复）由 N2 那两格负责，不在这里重复计。
- 「音乐适用性」整句仍不在这格里下结论：本文件只判音效事件。
