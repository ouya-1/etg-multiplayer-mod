# #84 N5「专曲停止 / 遗留循环」两端判据（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 行「清房通知有通道；遗留循环/专曲停止待验」。

## 缺口

「清房通知」那一段上一轮补了主机侧判据（订阅 `OnEnemiesCleared`）。
「专曲停止」只有一条隐式的 `musicStopped` 布尔挤在音效维度的大判据里，
「遗留循环」则**完全没有读数**——没有任何东西回答「音乐停了之后还有没有循环配音在响」。

## 改法

复用已有的逐次音效记录 `bossAudioFires`（`name` + `frame`），加一条：

```
BossPresentationGorgunAudioAfterMusicStop():
  -1  —— 音乐没停，或停止帧无效
   n  —— 停止帧之后、名字含 gorgun_laugh / gorgun_breech / gorgun_dive 的触发次数
```

两端各一条判据：`musicStopped && stopFrame > 0 && AudioAfterMusicStop() == 0`。

### 为什么只排除这三种，而不是全部

`gorgun_laugh` / `gorgun_breech` / `gorgun_dive` 是**战斗期的循环类事件**——
本轮实测它们在 crawl/stone 段被反复触发（A 端 17 次触发里这三种占 5 次，
分布在 3130..4082 帧的整段战斗中）。
而 `ENM_death` / `statue_glow` / `boulder_break` 是**死亡之后的收尾音效**，
本来就应该在音乐停止后响。把它们算进「遗留循环」等于要求产品在死亡时静音，
那不是原版行为。

**这不是为了让判据通过而挑的排除项**，有窗口读数作证（下面「实测」一段）。

## 实测

窗口 `native84n5t-20261104-055705`（候选 `local/issue4-20261104-023516648-1478f5f1`）：

```
A  musicStop=4168   触发 17 次   停止后循环类 0
B  musicStop=2741   触发  9 次   停止后 2 次：statue_glow@2743、boulder_break@2844
B  death 阶段起于 2740 —— 这两次都在死亡段里，属收尾音效，不是循环
```

两端 `status=PASS`，`analyze_gorgun.py` 复算 `PASS_OFFLINE 42 checks / 0 failed / 0 incomplete`
（比上一轮多 2 条，即两端新增的这一条）。

## 边界

- 这一格现在覆盖「专曲确实停了」+「停下之后没有战斗期循环配音继续响」。
- **不覆盖**：声音是否与主机逐帧对齐（那属于音效同步，不是本格）；
  也不覆盖 `Wwise` 内部是否真的把 loop 停了（只能看到 `PostEvent` 不再发生）。
- 夹具改动，**产品源码一行未动**。
