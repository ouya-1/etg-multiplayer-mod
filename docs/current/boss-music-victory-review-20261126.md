# #1682 Boss 音乐胜利结束位

基线 `ad2bced5`，目标 PR1681。只修客机 `TickClientBossMusic` 的幂等键：比较胜利位，在原生调用成功后记入缓存，随状态清理复位。不改 0xCF/wire255、发送频率或事件权限。#924 现场定因仍缺证；#1240 已移除 Meduzi 额外音乐 Post、修通 Bank/Intro site4，不重复 #926/#966/#968。

## 原生来源

- **排除金化 NoVictory。** 被动 Cecil 读取安装版 `EtG_Data/Managed/Assembly-CSharp.dll`：`DraGunController.<ConvertToGold>c__Iterator1.MoveNext` 在 `IL_027F` Spawn 高级体，之后才于 `IL_02C5` 调 `EndBossState(false)`。Vector2 版 `AIActor.Spawn` 传 `deferConfiguration=false`（`IL_0039`，`IL_003E` 实例化）；`DungeonPlaceableUtility.InstantiateDungeonPlaceable` `IL_019C` 同步 Configure，`AIActor.ConfigureOnPlacement` `IL_000E` 注册到房间。`autoEngage=false` 不跳过注册。`HealthHaver.Awake` 初始化到满血，`GetActiveEnemies(All)` 返回活跃表而非 RoomClear 子集；同房有另一存活 Boss 时，`EndBossState` 在停曲分支之前返回。
- **正例为联机 GunSoul 同层复位。** 全员倒地且有 GunSoul 等待者时，`TryBeginGunSoulReset` 可启动；`TickGunSoulReset` 调 `RunGunSoulWorld` 推进实际 `HandleDarkSoulsReset_CR`，不是把单机重置假定为多人。其迭代器 `MoveNext` `IL_0171` 先 `ForceChangeRoom` 到入口或已激活篝火，`IL_022F` 再逐房重置。现役 `GunSoulResetRooms` 的 host 分支直接调用房间方法；`GunSoulRoomEnemies` 仅在客机 running 时返回空，主机保留敌人。未奖励的单 Boss 房、主玩家已离开、且房间非 OBSCURED 或在重置期间已访问时，`GunSoulRoomShouldReset` 放行；`ObserveNetworkRooms` 在正常占用时登记已访问。原生重置 `IL_011A` 调存活单 Boss 的 `EndBossState(false)`，抵达 `IL_0158` `EndBossMusicNoVictory`。
- `ClearBossMusicState` 唯一调用来自 `ClearBossState`，后者只由 `ClearEnemies` 调用；其入口是换层、会话启动/更换/退出/恢复、重开及卸载，不在正常 GunSoul 同层复位路径。重战入场 `GenericIntroDoer.<FrameDelayedTriggerSequence>c__Iterator0.MoveNext` `IL_01A6` 重新选曲；最后单 Boss 死亡 `HealthHaver.Die` `IL_014E` 调 `EndBossState(true)`，未抑制胜利的 Boss 抵达 `IL_0144` `EndBossMusic`。因此主机两次停曲之间实际重开曲，不依赖连续 stop 绕过主机 guard。
- 0xCF 是周期状态，不保证送达所有中间 Play；`PumpReceive` 可在 `TickBossMusic` 前处理多包，`HandleBossMusic` 用新序号覆盖 pending。加载早退也不会清 pending。若第二次 Play 没有应用，旧版将两个空曲目的 stop 判为同态，漏调用胜利停止。

## 作者离线复核

在编辑树用 PowerShell 7 禁 profile 执行，`$game` 为游戏安装目录（原生反编译只读输入在 `$game/multiplayer_mod/decompiled`）：

```powershell
& 'C:\Program Files\PowerShell\7\pwsh.exe' -NoProfile -File tests/test_boss_music_lifecycle.ps1 -GameRoot $game
& 'C:\Program Files\PowerShell\7\pwsh.exe' -NoProfile -File tests/test_boss_music_lifecycle.ps1 -GameRoot $game -SourceRevision ad2bced5 -ExpectRegression
```

- 同一 fixture 编译完整实源 BossMusic/BossMusicWire，加原样 `GunSoulRoomShouldReset` 和反编译 `EndBossState`。模型驱动回房/复位与 controller；真实 postfix → `TickBossMusic` → `Build/Valid` → `HandleBossMusic` → `TickClientBossMusic`。链路不手设产品音乐状态；不执行原生 coroutine、Harmony 游戏挂接、网络收发或 Wwise。
- 最终候选 11/0；原版 11 项中仅 `reset-refight-victory-{dropped,same-pump,loading}` 三项失败，均为 `victory-only terminal change suppressed`，其余 8 项过（包括金化反例、连续 stop guard、重复与失败重试）。结果分别位于 `%TEMP%/etgm-boss-music-lifecycle-r12-current-final-20261126` 与 `%TEMP%/etgm-boss-music-lifecycle-r12-baseline-final-20261126`；OfflineFixture 已清生成源码/EXE，仅留日志及结果。
- 保留早期结果：首版未接真实房间准入的 fixture 11/0 仅作中间结果；接准入后先后缺 `System.Core`、`System`、模型 `stepCursor` 而编译失败；之后候选和基线的三个 `rewarded boss room unexpectedly reset` 是模型未设 `BOSS` 房型，不是产品失败或有效基线红例。该版另有 reset 前未恢复 host 的夹具错误，最终版均修正。早期 `test_boss_music_apply.ps1` 的 6/0 仅是局部手置状态，不代源收闭环；该旧局部测试未为本修复改动或重跑，既有音频套件 503/0 未重跑。

本记录不计独立 S1/S2 或 R1；完整产品编译及独立核验由集成线执行。未启动游戏/Unity/Wwise/Steam、未部署、未用 WINDOW。

## #1880 单机和已开房未开局不发布音乐状态

`19f2408f` 的 `Awake → InstallNetworkRoomHooks → InstallBossMusicHooks` 不限于联机局；`IsClient == false` 也可能是纯单机。三个原生选曲、直切和停曲后缀此前会记录发布状态；`Update → TickBossMusic` 随后增加序号并构包。实际 `WrapWorldPacket` 在无活动会话时拒绝封装，不会发给对端。前厅先提交开局再加载；会话或楼层切换另清音乐状态，不靠局外选曲给新局预热。

只在三个后缀写状态前排除 `!sessionStarted`。不拦原生方法，不改开局后的 0.5 秒播放/2 秒停止重播、客机 pending、重试或协议。

| 同一最终夹具与原版 `HealthHaver.EndBossState` 输入 | 结果 |
|---|---|
| 父版 `19f2408f`，默认 13 例 | 编译 0、测试退出 1；原 11 例过，单机和开房候场各 **6 次尝试、0 次接受**，仅这两例失败。 |
| 修复候选，默认 13 例 | 编译/测试退出均 0，13/13。上述两种场景各 **0 次尝试、0 次接受**；本地控制器模型仍各执行一次普通选曲、二阶段直切和普通停曲；开始联网后不先发旧曲，新选曲正常发布。 |
| 冻结胜利负控 `ad2bced5`，`-ExpectRegression` | 仅运行原 11 例，仍是 dropped/same-pump/loading 三例胜利终态失败。编译 0、测试退出 1、负控脚本退出 0。 |

初稿广播桩一律接受，只能证明到达调用点；以上采用区分尝试与接受的终版桩，接受不是实际收发。三个终版运行均清除 scratch，结果 JSON 的 `issue` 沿用夹具原编号 1682。相邻 wire 托管用例 28/28；完整游戏引用编译 642 源、63 PNG、18 引用、0 错 48 警，未留 DLL。独立静核未发现阻断；未捕获开曲时原有 `!bossMusicPlaying` 也会使停曲早退，停曲新增门本身由源码核对。未实机、未部署、未用 WINDOW；不据此判定 Wwise 可闻、真实送达或 #924 根因。
