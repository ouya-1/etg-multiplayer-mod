# #495 R2 原生窗口：stealth-only 仍发 Rage（读数完整，窗口判 FAIL）（2026-11-06）

关联 [#495](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/495)。

## 一、窗口状态先说清

`rage495-r17` 的 `result.json` 是 **`status=FAIL`**：

```
PROBE_FAILED A: FAIL floor 1 room-clear-timeout: kind=room-clear-timeout
  phase=boss-approach room=Castle_Monicas_Apartment_001 elapsedMs=224247
  line=Combat room did not clear Castle_Monicas_Apartment_001
```

按「缺证即缺证」，**这窗的读数不记作验收通过，R2 不勾**。

失败与隐身路径无关：

- roster 在同一窗里正常跑完（`A-enemy-roster-done.ok` 存在，A 端 2961 条、
  B 端 3728 条 `ROSTER-RAGE` 读数）；
- 隐身只作用于玩家（`GameActor.SetIsStealthed`），不碰房间清怪；
- 超时发生在那之后的楼层推进，是同关卡随机到 4 只敌人（`BulletMan` /
  `RubberBulletMan`）没打完的环境性超时。

## 二、夹具改动

新增 `ragestealth` 选项：Rage 生效后 0.6 秒调原生
`GameActor.SetIsStealthed(true, "stealth")`（`decompiled/GameActor.cs:278`，
`CardboardBoxItem.cs:41` 用的同一入口）。**不动 renderer / root / `IsVisible`。**

为什么这个判据应当成立（静态依据）：`PresStealth` 在产品里只是信息位——
`src/EtgMultiplayerPlayerPresentation.cs:37` 注释写明
`ability visibility (informational)`，而 `PresHiddenMask`（`:45`）只有
`PresLink | PresBodyResource | PresShooterHidden`。所以 stealth-only 时
`visible` 应保持 1，`EmitRageSparks` 的门（`src/EtgMultiplayerMeters.cs:174`）不关。

夹具 `roster-495-rage-stealth.tsv` = `rage;ragestealth;dwell=30`。

## 三、读数

### A 端（主机，持 353 Rage，被 GunNut 打）

```
63.75  ROSTER-SPAWN  label=gun-nut-rage-stealth  name=GunNut  tc=383408390
68.26  ROSTER-RAGE-APPLY  item=Rage id=353 bag=3 mIsRaged=0
69.95  ROSTER-RAGE-STEALTH  stealthed=1 visible=1  tc=383414593
```

- `present=s1=1` 全窗 **2959 行无一例外**（stealth 之后仍是 1）；
- `raged`：0（117 行）→ **1（1198 行）** → 0（1644 行）；
- `mt` 的 Rage 位与 `raged` **逐行一一对应**：空 1761 行 / `[----R,-----,-,-]` 1198 行，
  没有多也没有少。

### B 端（客机，自己发烟）

```
tc=383414609  stealthSlots0  rage=s0=0.6767  bursts=24  slots=74   ← 翻转前
tc=383414625  stealthSlots1  rage=s0=0.3349  bursts=25  slots=76   ← 翻转，Δtc=32ms
tc=383414640  stealthSlots1  rage=s0=0.9917  bursts=25  slots=78
tc=383414640  stealthSlots1  rage=s0=0.3365  bursts=26  slots=79
tc=383414656  stealthSlots1  rage=s0=0.6870  bursts=26  slots=80
tc=383414656  stealthSlots1  rage=s0=0.0229  bursts=27  slots=81
```

- 客机收到隐身标志（`stealthSlots 0→1`）晚 A 端 **32 ms**；
- 翻转**之后** `bursts` 继续从 25 涨到 **382**（3013 个采样），`slots` 同步增长；
- `rage=s0=<非零余数>` 在 stealth 之后仍有 **1066 个采样**（0.33→0.69→0.99→…→0.37）。
  这一条是关键：`bursts` 是 `meterBursts`，**混了红火与黑烟**；而 `rage` 余数是
  `EmitRageSparks` 自己的累积器（`src/EtgMultiplayerMeters.cs:257-258`），
  它持续非零才证明黑烟真的一直在发；
- 全窗 `vfxMissing=0`。

## 四、判据逐条

| R2 分句 | 读数 | 结论 |
|---|---|---|
| 正常可见仍发 Rage | `present=1` + `mt` Rage 位 + `bursts` 40/s | 成立（R1 已证，本窗复现） |
| stealth-only 仍发 Rage | `stealthSlots 0→1` 后 `bursts` 25→382、`rage` 余数 1066 个非零采样 | **读数成立，但窗口 FAIL，不勾** |
| shader 原门正确 | 未取读数（本窗 shader 档位未记录） | 缺证 |
| 火粒子不受影响 | 未取读数 | 缺证 |
| 各槽互不串 | 只有一具敌人、一个玩家受伤，第二槽无数据 | 缺证 |

## 五、边界

- 窗口 `status=FAIL`，全部读数只作「已观察」，不作验收通过。
- 要转正需在房间清怪不超时的条件下复跑同一夹具。
- 未用 WINDOW 配对：`stealthSlots` 翻转与 `bursts` 增长是同一条采样记录里的字段，
  没有靠窗口推断；Δtc=32ms 是两端各自时钟的实测差，照实写。
- 单一窗口、同机双进程；Steam/异地四端属 #15。
