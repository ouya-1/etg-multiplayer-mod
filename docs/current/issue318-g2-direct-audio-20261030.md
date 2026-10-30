# #318 / g2-direct-audio：Dragun 原生直接切曲未镜像

日期：2026-10-30（本机 UTC+8）
基线：`28984a4065ebe2938586227e7ef0c1ae5dc5e400`（#375 之后）

## 缺口（`UNCOVERED(product-gap:g2-direct-audio)`，出自 #92）

High Dragun 换到第二阶段时**不走** `SwitchToBossMusic`：

| 调用点 | 原生行为 |
|---|---|
| `decompiled/DraGunController.cs:440` | 协程版 `ConvertToNearDeath`，白闪之后调用 |
| `decompiled/DraGunController.cs:503` | Advanced 形态那一支 |
| `decompiled/DungeonFloorMusicController.cs:165-172` | `SwitchToDragunTwo`：`Stop_MUS_All` + `Play_MUS_Boss_Theme_Dragun_02`，并且 `m_cooldownTimerRemaining = -1`、`m_overrideMusic = true` |

现有的 0xCF 通用 Boss 音乐权威（`src/EtgMultiplayerBossMusic.cs`，#332/#236）只挂钩
`SwitchToBossMusic` / `EndBossMusic` / `EndBossMusicNoVictory`，所以**主机切了、客机还停在前一首**。
这是 #318 六项里唯一一条**改动小、可完整取证**的（其余五项见 #318 盘点评论）。

## 实现

不新增通道、不升协议版本：同一条 0xCF 里加一个**播放帧标志**。

* `src/EtgMultiplayerBossMusicWire.cs`：新增 `FlagDragunTwo = 2`；校验规则是
  «victory 只能出现在 stop 帧、dragunTwo 只能出现在 play 帧、两者互斥、其余位必须为 0»；
  `Build(...)` 多一个 `dragunTwo` 参数，只在 play 帧写这个位。帧长、偏移、名字字段一字未改。
* `src/EtgMultiplayerBossMusic.cs`：新增 `SwitchToDragunTwo` 的 postfix（主机侧捕获），
  主机置 `bossMusicDragunTwo = true` 并立即发一帧；客机侧收到该位就**调同一个原生方法**
  `SwitchToDragunTwo()`，而不是 `SwitchToBossMusic(name, emitter)`——
  后者会把事件挂到另一个 emitter 上并留下已武装的冷却计时。
  幂等判据并入 `direct` 位：曲目名相同但 direct 不同也要重新应用。
  `ClearBossMusicState` 一并清三个新字段。普通的 `SwitchToBossMusic` 会清掉 direct 位（后一次普通选曲优先）。
* 线上传的是**标志**而不是曲目名字面量：客机执行的是原生方法本身，名字只用于日志，
  两端不会因为游戏改了事件名而漂移。

## 离线

`tests/BossMusicWireTests.cs` 新增 8 条：direct play 帧成立且只带该位、普通播放帧不带该位、
`Build` 在 stop 帧拒绝写该位、stop 帧手写该位被拒、victory + dragunTwo 组合被拒、未知位被拒。

```
BOSS_MUSIC_WIRE PASS checks=28
```

其余相关门全绿：`test_protocol_revision_sync`（`REVISION_SYNC_OK revision=147`，协议号未变）、
`test_version_badge`（42 项）、`test_boss_children_wire`（668 项）、
`test_enemy_death_drop_wire`、`test_probe_historical_entry_block`（62 项）。

## 原生（授权：docs/current/NATIVE_TEST_AUTHORIZATION.md）

走既有 Dragun 原生 wrapper（`tests/test_boss_presentation_dragun_native.ps1`，
cases = intro,combat,near-death），同一套 fixture、同一 seed、同一观察窗；只换候选 DLL：

| 轮 | 产品 DLL sha256（前 16） | 主机 | 客机 |
|---|---|---|---|
| **修前**（stash 掉本改动后构建） | `fccc216578181307…` | 无 `host direct switch` 行（postfix 不存在） | `apply track=…_Dragun_01 applies=1`，**没有**第二首 |
| **修后** | `ebd4df2db0419da0…` | `boss music host direct switch=DragunTwo track=Play_MUS_Boss_Theme_Dragun_02 starts=2` | `apply track=…_Dragun_01 applies=1` → `apply track=…_Dragun_02 direct=True applies=2` |

`MUSIC-TRACE`（探针只观察、不改行为）把两端的**原生调用**与**产品通道状态**印在同一行：

```
A: frame=3969 role=A method=SwitchToDragunTwo … bossMusic host[track=Play_MUS_Boss_Theme_Dragun_02
   playing=True direct=True seq=49 starts=2] client[... hasApplied=False …]
B: frame=2937 role=B method=SwitchToDragunTwo … bossMusic host[track= playing=False direct=False seq=0 starts=0]
   client[track=Play_MUS_Boss_Theme_Dragun_02 playing=True direct=True applied=1 appliedDirect=False hasApplied=True]
```

两端各恰好一次原生 `SwitchToDragunTwo`；客机那一行证明它是**收到主机的 direct 帧之后**才切过去的
（自己的 host 侧全空）。`applied=1` 是客机的第一次应用（_01 那首），第二首走的是 direct 分支，
所以不在这个计数器里；`appliedDirect` 在 `finally` 里写入，`MUSIC-TRACE` 读到的时点早于它。

**完整的推理链在 `build/goal-20261030/issue318/native-318-music-comparison.json`**，
逐原始日志在 `build/goal-20261030/issue318/native-318-audit-*/native-r1/{A,B}/{realplay,player}.log`。

## 验收边界（不勾选）

- 证明的是**通道**：客机跟随主机执行了同一个原生方法，两端 `m_overrideMusic=True`、
  `m_currentState` 一致。**没有**测到"玩家真的听到第二首"——证据是原生调用与产品状态，不是音频输出。
- wrapper 的 analyzer 对本轮 candidate 给出 `intro/B FAIL_NATIVE particleMax>0`
  （#92 原有的入场粒子缺口，与本改动无关：修前那一轮同一项也是红的），因此
  `issueClosureEligible=False`。本票只收 `g2-direct-audio` 这一项。
- `DraGunDeathController.cs:46` 的 `Play_BOSS_dragun_thunder_01` 是 **SFX**，0xCF 不覆盖，
  仍属未覆盖；不在本次改动范围内。
- 修后与修前的世界状态不完全可比（修前那轮 1 次运行、修后这轮 1 次运行，肉眼可辨的差异只有音乐这一项），
  所以这里只把"客机有没有跟随"当作结论，其余 case 的 PASS 只用于确认本改动没有把 Dragun 表现弄坏。

## 清理

| 范围 | 清理前 | 清理后 | 删除 |
|---|---|---|---|
| `build/goal-20261030/issue318/` | 334,661,964 B | 7,213,062 B | 327,448,902 B |

保留：每轮 `result.json`、`analysis/summary.json`、两端 `realplay.log` + `player.log`、
`music-audit.json`、修前 DLL（`prefix/`，4,677,632 B，用于"修前"这一栏可复核）、对比记录。

删除的都是可再生的运行产物：PDB、每端整份 `BepInEx/` 拷贝、帧时间表、截图、`experience-*` 包、
以及两次被中断的尝试（133531 的 `FRAME_HEARTBEAT_STALLED`、132849/132909 的 compile-only）。
