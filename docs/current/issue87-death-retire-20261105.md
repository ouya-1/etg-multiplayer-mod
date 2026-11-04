# #87 N4 死亡 / N5 退场：判据设计与两次量具缺陷（2026-11-05）

关联 [#87](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/87)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

票面 N4「死于 shell game 时替身清理」与 N5「清房后铃铛/替身不得残留」此前**没有任何量具**。
本轮补上，并在过程中修掉两处我自己写错的判据。**产品源码一行未动。**

## 一、N4：死亡剪辑 + 对象真的被销毁

判据形态沿用 #84（Gorgun）已验证的那一套，理由是同一条：

- **不能只看 `enemyStates` 表**。产品在死亡终端当帧就把实体摘表，而副本对象还要按自己的
  死亡演出继续放——#84 实测摘表后 1.7 s 仍在放 `die`。所以夹具保留最后一次看到的副本引用，
  表里找不到时继续在**那个对象**上采样，直到对象真的被 `Destroy`。
- **死亡剪辑名必须按 prefab 读**，不能照搬 #84 的 `die`/`burst`。`MineFlayer` 的剪辑库
  （`survey_boss_prefabs.py` 直读）里死亡剪辑叫 **`mine_flayer_die`**（12 帧、无事件）；
  `mine_flayer_poof` 也有「消失」语义，但那是 `mine_attack_out` 的攻击剪辑，**不能当死亡证据**。

读数（窗口 `native87death2-20261105-061000`，客机）：

```
deathClip=mine_flayer_die  clipFrame=8298  replicaDestroyed=8366  → 68 帧
```

原版死亡剪辑播完后，产品自己的退役路径确实把副本对象销毁了。

## 二、N5：不依赖清房通知

第一版判据订阅原版 `RoomHandler.OnEnemiesCleared`。窗口 `native87death1` 证明**它不会触发**：
本夹具跑在 ENTRANCE arena 里，boss 是夹具直接 `AIActor.Spawn` 的，房间从未进入
「先有活跃敌人、随后清空」那条判定路径——**主机侧自己也读到 `roomCleared=false`**。
所以这不是客机缺陷，是这个 arena 的形状。

改为直接问 N5 真正要问的事：**死亡演出跑完后还有没有东西留着**。
该订阅与它的三个辅助方法已删除（不留死代码）。

## 三、两处判据缺陷（都是我写错的，不是产品）

### 缺陷一：主机分支读了只在客机填充的列表

第一版主机判据读 `materialIds`，而那个列表只在客机分支写入 ⇒ 恒为空 ⇒ 假失败。
改为读 `GameManager.IsBossIntro` 的真实帧数（`:567` 置真、`:872` 置假），
这是「原版入场代码真的跑过」的直接证据，与相位读数互相独立。

### 缺陷二：把「曾经出现过」当成「仍然存在」

第一版残留判据用 `ring.lastFrame >= 0` 数倒计时环 ⇒ **恒真** ⇒ 假报 `rings=9`。
但同一个窗口的原始数据已经说明它是错的：

```
ring mine25: last seen 8297  |  mine actor removed 8298  |  death clip 8298
```

环在死亡剪辑首帧就随地雷 actor 一起退役了——`lastFrame=8297` 只是**最后一帧被看到**。
判据改为「取残留那一刻仍在最近 2 帧内被看到」，同一份收据上读数为 `0/0/0`。

**这两条都不是产品缺陷。**如果照第一版判据写进票面，会把一个正确的退役报成残留。

## 四、最终窗口读数（`native87death3-20261105-071000`）

两个真实 `EtG.exe`，`PASS_NATIVE 74/0`、`incomplete=0`。

```
A  host drove the boss death                                  killFrame=10265
B  client replica played the death clip and was destroyed      deathClip=True
                                                              clips=['mine_flayer_die']
                                                              removedFrame=8749
B  client left no bell/countdown/trail residue after death     bells=0 rings=0 streams=0
```

## 五、边界

- N5 判的是「死亡演出结束后无残留」，不是「清房动作本身」——后者在这个 arena 里不存在。
- N4 判的是客机副本的死亡剪辑与销毁；主机侧只判「死亡被驱动」（`killFrame`）。
- 两格都用真实 `HealthHaver.ApplyDamage` 杀本体，不手动销毁、不调用死亡控制器。
- 本轮仍是**夹具与分析器**改动，产品未动；读数来自真实双端窗口。
- 判据口径是「按各格既有定义成立」，不构成「任意更严的判据也成立」。
