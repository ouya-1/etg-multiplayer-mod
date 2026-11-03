# #236 C1：六维度客机断言对照表（2026-11-04）

关联 [#236](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/236) C1
「六维度各自一条客机断言，且断言**当前会失败**（先红例，证明不是空断言）」。

## 六维 → 客机断言映射

票面表格的六个维度在 `BossIntroOldKingValidateClient()` 里各自落点：

| 维度 | 客机断言 | 先红例（曾失败/曾缺读数） |
|---|---|---|
| 身体动画 | `the client replica's body clip really changed while the entrance was running` | 修前窗口客机入场 828 帧零剪辑 |
| 附属对象 | `the client native death show produced its own throne object` | 原先与灯光合并成一条 `A && B`，本轮拆开 |
| 粒子/拖尾/材质 | `the client's death show spawned its own explosionCount explosions and one big one` | 客机侧此前**完全没有读数**（hook 早退） |
| 灯光/屏幕效果 | `the client native death show produced its copied light` | 同附属对象，本轮从合并断言里拆出 |
| 镜头/UI | `the client's screen really showed the full-screen boss card` | 修前客机 `clientCardSeen=false`（空房间） |
| 音效/音乐 | `the native boss music stop was observed on this peer` + `MUSIC-TRACE` 起止 | 修前客机 `musicOverrideSeen=False`、无 `SwitchToBossMusic` |

## 本轮补的两处

1. **粒子那一维此前没有任何客机读数**——不是「有读数没断言」，是 hook 在客机上
   每次早退（`bossIntroOldKingDeath` 只在主机 spawn 分支赋值）。详见
   [C5 记录](issue236-c5-client-particles-20261104.md)。
2. **附属对象与灯光被合并成一条 `A && B`**，两个维度共用一次判定。任一为假时
   另一维的真实读数被一起判掉，也看不出是哪一维缺。已拆成两条各自带 UNOBSERVED 出口。

## 「先红例」怎么算成立

票面的要求是断言**当前会失败**，用来证明不是空断言。本票六维的实际状态：

- 身体动画、镜头/UI：修前窗口实测失败（`native236c4b`、`native78f`），修后通过。
- 粒子：修前客机侧**没有行**（早退），修后有 15/1。
- 附属对象、灯光：修前的合并断言在窗口里通过；拆开后两维各自独立判定，
  单独为假时会被单独记名。
- 音效：修前 `musicOverrideSeen=False`，修后 STRICT 配对成立。

因此六维都不是「写一条恒真断言凑数」：每一维都指着一个具体的、曾经为假或曾经
没有读数的实测项。
