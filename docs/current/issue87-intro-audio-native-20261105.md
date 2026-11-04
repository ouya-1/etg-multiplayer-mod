# #87 Mine Flayer：N1 入场与音效/音乐原生双端读数（2026-11-05）

关联 [#87](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/87)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

窗口 `native87intro3-20261105-034000`，两个真实 `EtG.exe`，`PASS_NATIVE 71/0`，
`incomplete=0`、`problems=[]`。产品源码本轮未改（候选 `build/EtgMultiplayerMod.dll`，
`src/` 无一文件晚于它）。只有夹具与分析器改动。

## 一、N1 入场

| 端 | 读数 |
|---|---|
| A（权威） | `phases=[0,1,2,3,4,5]`、`completed=True`、`IsBossIntro` 真 496 帧、`badPhases=0` |
| B（客机） | 不跑原生 intro 生命周期（`triggered=false` 是设计如此）；产品自己的 `clientBossIntro` 真 485 帧、入场精灵峰值 1、spriteId 18 个 |

原版 `GenericIntroDoer` 真的从 `PreIntroAnim` 走完到 `Cleanup`，而不再只是「配置在那里」。
客机侧证明的是**产品自己的通用入场素材通道（#317）在客机上建了对象并逐帧画**——
`bossIntroSprites` 里有活对象、`spriteId` 逐个变化。这两件事互相独立，不能互相代替。

`spriteId` 的 18 个值（`[98,29,49,10,45,51,1,138,100,69,25,57,136,116,20,128,127,130]`）是
「客机这一窗画过哪些入场帧」，**不是**与主机逐位比对的结果；两端帧序对齐不在本轮判据内。

## 二、音效与音乐

| 端 | 事件数 | 分布 | 曲目 |
|---|---:|---|---|
| A | 13 | intro 4 / shell-natural 3 / shell-early 3 / shoot-vfx 3 | `Play_MUS_Boss_Theme_Beholster`（frame 5051） |
| B | 275 | intro 4 / shell-natural 124 | 同曲（frame 1548） |

主机 13 条全部来自 `MineFlayer(Clone)` 本体（父链归属），覆盖四个阶段。
具名事件包括 `Play_BOSS_mineflayer_jingle_01`、`_darken_01`、`_bong_01`、
`_trigger_01`、`_bellshot_01`。

客机 275 条走产品重放发射器 `EtgmAudio_*`（前缀归属）。数量差 21 倍是**预期**：
客机侧 `shell-natural` 阶段的 `Play_FS_bell_step_01` 一次铃铛落地就会连响
（`native87intro1` 该窗单阶段就算出 104 次），而主机同阶段只有 3 条。
**这不是同步缺陷**——两端各自响的是各自那一侧的真实声音。

因此判据只回答「这一侧有没有真的发生」，**不比较两端名字集合**。这一条写在票面上，
避免下一个窗口把它读成「客机多出 21 倍」。

## 三、与本轮前两次窗口的关系

- `native87intro1-20261105-020000`：`FAIL_NATIVE 70/1`。唯一失败是我自己写错的判据——
  主机分支读了一个只在客机填充的列表（`materialIds`）。读数本身全部正常。
- `native87intro2-20261105-031000`：`INVALID`。客机 17 只铃铛里 id 16/17 只活 1 帧
  （`first=last=4265`），没赶上每 2 帧一次的位姿采样，被「最多容忍 1 只」的旧容忍度判红。
  改为「容忍尾部缺口 + 多数副本有位姿」后，两窗同形。
- `native87intro3`：`PASS_NATIVE 71/0`。

**三窗的读数本身是一致的**（这是「两次失败都不是产品」的正面证据）：

| 窗口 | A 相位 | A 事件 | B 事件 | B 入场精灵 | 曲目 |
|---|---|---|---:|---:|---:|---|
| intro1 | `[0..5]` | 13 | 279 | 18 | 同 |
| intro2 | `[0..5]` | 13 | 269 | 18 | 同 |
| intro3 | `[0..5]` | 13 | 275 | 18 | 同 |

两次失败的**都不是产品**：一次是我的判据读错字段，一次是容忍度对早期轮尾部裁剪不够。
轻量读数留在 `docs/current/evidence-87/intro-audio-two-failed-windows.json`；
两窗的 63 MB 运行副本已删（失败不整套保留）。

## 四、边界

- 音效判据只判「这一侧发生过」，不判两端同名同刻。
- 入场 `spriteId` 集合不构成跨端逐位对齐证据。
- 本轮**不勾** #87 的任何验收格：入场与音效两维第一次取得读数，但票面要求的其它阶段
  （N4 死亡、N5 退场）仍未覆盖。
- 客机不跑原生 intro 生命周期是**产品设计**（副本没有 Actor 行为），
  所以 `triggered=false` 不是缺陷；判客机用的是产品自己的 `clientBossIntro` 与精灵表。
