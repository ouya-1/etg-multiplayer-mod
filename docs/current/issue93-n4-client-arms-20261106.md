# #93 N4 客机侧逐帧比对：真实门路线跑通，两端同序（2026-11-06）

关联 [#93](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/93)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

**产品源码本轮一行未改**，只跑窗口 + 判读既有量具。

## 一、上一轮为什么跑不出死亡段

上一轮用 arena 路线跑 `boss-presentation-advanced-dragun -BossPresentationCases death`，
夹具自己报 `UNCOVERED(fixture:dragun-death-bridge-not-simulated)`——
`AdvancedDraGunDeathController` 的 `death` 剪辑由 Dragun 房间自己的过场桥驱动，
不是「打死 Boss 就会播」。arena 里没有那个入口。

本轮改走**真实门路线**（`tests/test_boss_presentation_advanced_dragun_native.ps1`，
`-LaunchGame`，电梯 → 真实 Boss 门 → 2/2 集结 → 入场 → 完整战斗）。
这条路线本来就是该夹具的设计入口，只是前几轮没在死亡段上跑通过。

## 二、窗口 `adv93-arm-20261106`

```
候选 build/EtgMultiplayerMod.dll（BUILD-OK NOT-DEPLOYED）
-Seconds 400 -PostKillHoldSeconds 60 -Repeats 1
两个真实 EtG.exe；A 端 22198+ 帧、B 端 26808+ 帧
wrapper status = INVALID(fixture-exit:1)
```

`INVALID(fixture-exit:1)` 是这套夹具一贯的 `INCOMPLETE(native-presentation-not-implemented)`
收尾值（`docs/current/issue93-children-gauges-20261106.md` 已记过同一现象），
**不是新失败**。两端 NRE=0、transport 全过、`floorAfter=5`/`DraGunRoom01`。

## 三、主机 14 条 `ARMSTEP`

```
297.13  lefthand_idle#46          > righthand_idle#87            > head_idle#91
299.56  death_hand_left_explode#384 > death_hand_right#373       > death_head_left#420
301.56  death_hand_left_explode#242 > death_hand_right_explode#388 > death_head_right#421
303.29  ..#242                      > ..#242                      > death_head_left#420
...（头在 left/right 之间来回，双臂已定型 242）
307.67  ..#242                      > ..#242                      > death_head#382
308.26  ..#242                      > ..#242                      > death_head_explode#382
```

与 `decompiled/AdvancedDraGunDeathController.cs:78-110` 的
`ExplodeHand(left, 2s) → ExplodeHand(right, 1.25s) → …` 逐段对应。

## 四、客机 33 个变化点（0.25 秒节流，按值去重）

```
242>314>91        idle（头 91）
386>373>422       左臂已 explode（386），右臂仍是 death_hand_right（373）
433>373>391       左臂继续推进，右臂不动
...
460>373>391
242>373>391       左臂定型 242，右臂仍 373
242>423>390       右臂开始推进（423）
242>425/428/431/464>390
242>242>390       双臂都定型 242
242>242>391/419/420/422/390   头在 left/right 之间来回
242>242>382       头落到 382（= 主机的 death_head_explode 帧号）
242>242>392/399/394/393/402/457
242>242>242       三具全 explode
```

**两端同序**：左臂先炸 → 右臂随后 → 头在 left/right 之间来回 → 头归到 `#382` → 三具全灭。
客机侧读的是 `part.sprite`（产品自建并逐帧 `SetSprite` 的镜像件），
不是 `part.source`（prefab 上被产品关掉的原件，帧号恒为初始值）——
所以这 33 个变化点是**产品在驱动**，不是夹具在拉。

## 五、口径

只比**先后**，不比条数：主机按剪辑名变化记（14 条），客机按 0.25 秒节流（33 个变化点）。
两端采样率不同，条数本来就不该相等。这与 `issue93-children-gauges-20261106.md` §四 同一口径。

## 六、#93 仍 0/2

这一格补的是 `advanced-dragun-gold` 的 **N4 附属对象客机侧**。整票两个 variant 里仍未满足的：

| 项 | 状态 |
|---|---|
| `advanced-dragun-gold` ③ 金化换体 | 双端原生成立（前几轮已证） |
| `advanced-dragun-gold` ④ 独立死亡 | 双端原生成立（本轮补齐客机拆分同序） |
| `advanced-dragun-gold` ② 幼龙客机复制体 | 合体**后**作为独立 enemy 未登记（`BabyDragunFollower` 无 `AIActor`，产品无处可取）；合体**前**走 0x9E 已见 31 秒 |
| `advanced-dragun-gold` 性能 | GO-93-P 四条已全绿（`adv93-perf5`） |
| `baby-dragun-associated` N1 客机可见性 | 同上一条 |

所以 #93 仍是 0/2：**两个 variant 各自都还差同一条**——合体后那具身体的独立登记。
这一条上一轮已判「需要独立关联体通道（新协议位）」，PREREG P1 写明不在本票静默降级。
本轮不建协议位。
