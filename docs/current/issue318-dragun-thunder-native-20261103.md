# #318 第 1 项 SFX 半边：原生双端窗证据（2026-11-03）

## 窗口

| 项 | 值 |
|---|---|
| 输出 | `build/goal-20261103-i318/native-r2`（首次成功窗）、`native-r3`（补 `tc` 时标的复跑） |
| wrapper | `tests/test_boss_presentation_dragun_native.ps1` |
| 候选 | `local/build-318trace/EtgMultiplayerMod.dll`（当前源码构建，`NOT-DEPLOYED`） |
| cases | `near-death,death`（**不是 all**，见下方边界） |
| 选项 | `ETGM_AUDIO_TRACE=1`（客机 authored 音频只读逐条日志，默认关闭） |

## 证据：主机捕获一次，客机重放一次

**主机 A**（`A/BepInEx/LogOutput.log`）：

```
dragun thunder captured id=0 captured=1
```

**客机 B**（`B/BepInEx/LogOutput.log`）：

```
[audio] client post name=Play_BOSS_dragun_thunder_01 target=EtgmAudio_1_2 tc=91265312
```

客机整份日志里 `Play_BOSS_dragun_thunder_01` 出现**恰好 1 次**——不重复、不丢失。
`target=EtgmAudio_1_2` 是播放通道自己建的 Wwise 发射器对象（`AuthoredAudioPlayback` 为
site 1..5 的非 6 帧创建并 `RegisterGameObj`），说明它走的确实是既有的 authored audio 重放路径，
不是别的兜底通道。

主机侧 `Play_BOSS_dragun_thunder_01` 在 A 日志里出现 0 次是**预期**的：主机的原生
`PostEvent` 不经过我的 trace 点（那条只挂在客机重放函数 `AuthoredAudioPlaybackPostEvent` 上）。
主机自己那一份由 prefix 之外的原始调用照常发出——prefix 没有 `__runOriginal`、没有跳过逻辑。

## 为什么这条能勾而离线断言不能

离线测试（`dragun-thunder-captured-into-existing-site` 等 4 条）证明的是「记录被捕获成符合线上契约的形状」；
本条证明的是「两个真实进程里，主机捕获、客机**真的调用了** `AkSoundEngine.PostEvent`」。
#318 的验收条款要求的正是后者。

## 窗口 `status=INVALID(analysis)` 的准确归属

`native-r2` 的 analyzer 给 `INVALID`，`problems` 是四条
`missing receipt … receipt-intro.json / receipt-combat.json`。原因是我这次只跑了
`-Cases near-death,death`，而 analyzer 仍按四个 case 找收据。

**这不是产品失败，也不是夹具缺陷**：同一次分析里 `near-death` 与 `death` 两个 case 的
A/B 判据**全部 PASS**（`death A=PASS B=PASS`、`near-death A=PASS B=PASS`）。
我如实保留 `INVALID(analysis)` 这个窗口级标签，不把它改写成 PASS。

## 时序（`native-r3` 复跑，主机行补了 `tc`）

| 端 | 行 | `tc` |
|---|---|---|
| 主机 A | `dragun thunder captured id=0 captured=1 tc=91406250` | 91406250 |
| 客机 B | `[audio] client post name=Play_BOSS_dragun_thunder_01 target=EtgmAudio_1_2 tc=91406281` | 91406281 |

两端同为 `unchecked((uint)Environment.TickCount)`（同一台机器、同一 boot session），可直接相减：
**31 ms**。客机仍是恰好 1 次。

这是**同一条事件**的配对，不是跨序号/跨时间窗口的近似匹配：主机那条只在
`OnPreDeath` 里发一次（`captured=1`），客机那条也只出现一次，且事件名唯一。
不涉及时间敏感项之外的模糊配对，故未登记 WINDOW。

`Environment.TickCount` 的分辨率约 10–16 ms，所以 31 ms 是「约 2–3 个 tick」，
不是零延迟——如实按读数记。

## 验收边界（不夸大）

- **没有做音频输出验收**。判据是「客机调用了原生 `PostEvent`」，不是「玩家真的听到了声音」。
  与 `issue318-g2-direct-audio-20261030.md` 对音乐那一半的口径一致。
- 只跑了 `near-death,death` 两个 case（`death` 必须先经过 near-death——`BpDrCaseDeath` 会等
  `BpDrNearDeathState() == 3`，180 s 上限）。init/combat 两个 case 本轮没有收据。
- 这一条同时是 **0xBF/0xC0 通道复用 site 3** 的第一个原生用例：证明「不新增 site」这条路走得通。
- 高级枪龙（`AdvancedDraGunDeathController`）的 `OnBossDeath` 里**没有**这条 `PostEvent`
  （`grep PostEvent decompiled/AdvancedDraGun*.cs` 无命中），所以本项对高级体是 N/A，
  不是「未覆盖」。

## 清理

本轮临时构建目录 `local/build-318trace/`、两次失败窗 `native-r1`（参数错误：`death` 单独跑等不到
near-death 状态）与 `native-r2`（收据不全）在结论写完后按轮清理，只保留本文件与提交。
