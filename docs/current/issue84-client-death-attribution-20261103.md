# #84 Gorgun：客机死亡读数被主机专有字段误导（2026-11-03）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 本轮修正的是一处归因错误，不是产品缺陷

票面此前写着「**客机死亡表现缺失**：`death.viaHealthHaver=False`、`clipSeen=False`、
`actorDestroyedFrame=-1`，而主机 `viaHealthHaver=True`、`clipSeen=True`」，
并据此判「退场/死亡这条不成立，故不勾」。

但这四个键只在 `role == "A"` 的分支里赋值（`tests/RealPlayBossPresentationGorgun.cs`，
`bossPresentationGorgunDeathViaHealthHaver` / `DeathFrame` 的唯一写入点在死亡步骤的 A 分支），
客机上它们**必然**是默认值。把它们当客机的死亡读数，等于拿一个从未被赋值的字段判客机失败。

客机真正的死亡事实在另外两个字段上，且各有独立判据：

```
replica.deathClipSeen = True    -> 判据 "replica played the product's death clip"
replica.removed       = True    -> 判据 "replica retired after the death show"
replica.clips = dive,idle,intro,idle_gun,surface,eye,die,burst
```

`die` 与 `burst` 都在里面，即原生死亡剪辑与石化碎裂都在客机播过。

## 改法

`death` 段按角色发布：主机保留原有全部键；客机只发布它真正维护的
`replayed` / `retired` / `lastFrame` / `note`。这样下游不会再拿默认值当观测结果。
`analyze_gorgun.py` 本来就只读 `authority.death`（`:140`），客机判据走 `replica.*`，所以判定不变。

## 窗口 `i84-gorgun-20261103-234015`

候选 `local/issue4-20261103-225639052-45caaf90`（`stage=compiled`，`head=af0a4278`），
两个真实 `EtG.exe`，`-Seconds 150 -Repeats 1 -Observation Motion`。

```
A: status=INCOMPLETE passed=False checks=18 failed=0 unobserved=1
B: status=PASS       passed=True  checks=9  failed=0 unobserved=0
analyzer: checks=27 failed=0 incomplete=1 -> INVALID
```

`failed=0`。analyzer 的 `INVALID` 唯一来源仍是既有的石化缺口（A 端
`CurrentStoneGunTimer` 全程 0，`gateSkip=not-vulnerable`），与本次改动无关，本轮未动它。

客机这一窗的六维读数：血条/卡片/输入锁/PreventPausing 全 True、战斗中血条 304 帧、
`Play_MUS_Boss_Theme_Beholster` 起停各一次、9 个 boss 自身音频事件、死亡重放与退休均 True。

## 作废窗口

`i84-gorgun-20261103-233607`：A 端卡在 `WAIT-PROGRESS selected`（等 B 选角屏障），
心跳 90 s 未更新，runner 判 `FRAME_HEARTBEAT_STALLED` / `CAPTURE_PROFILE_RECEIPT_INVALID`。
加载抖动，非产品，已删除。

## 仍不勾

石化那条 `UNOBSERVED` **没有被这次改动洗掉**：A 端玩家仍未被波锋石化
（`gateSkip=not-vulnerable(currentHealth=99.5,clip=idle_hand)`、`vulnerableBeforeWave=True`、
距离 12.78 恒定、朝向 -178.3）。夹具已按原作四条前置逐条等过，剩余原因是石眼阶段的
伤害来源未测到（详见 `issue84-gorgun-fixture-20261103.md`）。#84 仍不勾。

同时仍缺：C 通道逐子对象、N3 转阶段、退场环境/灯光复原、性能轴以外的 Steam/异地四端。

证据：`docs/current/evidence-84/gorgun-death-role-20261103.json`。
产品源码本轮**一行未改**（只改 `tests/`）。
