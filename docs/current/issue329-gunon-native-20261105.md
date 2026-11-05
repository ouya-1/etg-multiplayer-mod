# #329 Gunon 双端原生窗首次在当前候选上取得读数（2026-11-05）

关联 [#329](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/329)
（已并入 [#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)）。

## 一、窗口身份

```
候选：build/EtgMultiplayerMod.dll（2026-11-05 06:06 编译）
源码：HEAD c20a2471，`git status -- src/` 为空（最后一处 src 改动 06:04，DLL 晚于它）
输出：build/gunon329-native-20261105a
夹具：tests/fixtures/boss-presentation-gunon-room/（580 行 driver + 9 处登记）
命令：run.ps1 -ProductPath … -Out … -LaunchGame -TimeoutSeconds 1500
```

即：DLL 由**与 HEAD 逐字相同**的 src 编译。HEAD 提交本身只新增 `docs/`，
没有改 src。

```
GUNON_FIXTURE_STATUS NATIVE_OBSERVED_REVIEW_REQUIRED
wrapper: transportPassed=True nativeObserved=True
         productAcceptance=False issueClosureEligible=False
两进程：A PID=58072 / B PID=58908，窗口不重叠、全在屏
```

两个**真实** `EtG.exe`，不是同机副本。

## 二、两端读数（都在票面预注册的 N1–N5 口径下）

| 维度 | 主机 A | 客机 B |
|---|---|---|
| N1 身体动画 | `observed:death-clip-family`（库内无 postdeath 剪辑） | 同 |
| N2 结局 | `observed:native-ending-start` | 同 |
| N3 死亡粒子 | `attachedDeathVfx=2 distinctObjects=2` | `=4 distinct=4` |
| N3 屏幕效果 | fadeSeen / shakeSeen / zeroScaleSeen / vignetteSeen 全 True | 同 |
| N4 生命周期 | `observed:native-body-retired` | `observed:replay-exit-and-ledger-reclaimed` |
| N5 死亡音 | `deathExplosionPosted=True`、`sustainedVoices=58` | `True`、`sustainedVoices=7` |
| N5 音乐 | `musicSwitch=1 musicEnd=1` | 同 |

客机产品日志（`notes`）：

```
productStarts=1 endingHandoffs=1 replayCompleted=1 replayAborted=0
retiring=disposed=1 mismatches=0 active=0
```

即：**重放启动 1 次、结局交接 1 次、完成 1 次、中止 0 次、账本恰好回收一次**。
这正是第 2 条「恰好回收一次」和第 3 条「只重放表现」的要求。

主机 `productStarts=0`：主机跑的是**未修改的原生链**，不走重放租约。
这与夹具的既有说明一致（角色不对称是原生行为，不是缺口）。

## 三、结局链（`notes2`，两端一致）

```
endingSpriteTextures=364/368  endingSpriteAnimated=True  endingLight=True
manualCamera=True  endingInputLock=True  creditsInputLock=True
creditsStart=1  creditsEnd=1  victoryPage=False  victoryPageCalls=0
```

- 结局精灵**贴图真的换了 364/368 次**——不是「对象存在」，是像素在动。
- `victoryPage=False` 是**预期的**：产品的团队结算替换了单人 Ammonomicon 页
  （`EtgMultiplayerLifecycle.CoopVictoryPagePrefix` 返回 false）。
  夹具已把这一点写进判据注释，不当作缺口。

## 四、两处必须如实记录的读数问题

1. **Wwise 位置查询全部失败，根因已查到（此前写成「量具上限」是不准确的）。**
   读数：`advancingPositions=0`、`positionUnsupported` 等于 `playingIds` 全量
   （A 98/98，B 7/7），每条都是 `AK_Fail@0`。

   根因不在夹具也不在产品逻辑，而在 **Wwise 的启用手续**：

   ```
   decompiled/AkCallbackType.cs:21   AK_EnableGetSourcePlayPosition = 1048576
   decompiled/AkSoundEngine.cs:1267  GetSourcePlayPosition(uint, out int, bool)
   decompiled/AkSoundEngine.cs:930   PostEvent(..., uint in_uFlags, ...)
   ```

   `AK_EnableGetSourcePlayPosition` 是 `PostEvent` 的**标志位**，只有发事件时带上它，
   `GetSourcePlayPosition` 才返回 `AK_Success`。全仓库检索：这个标志
   **从未在 `decompiled/` 或 `src/` 的任何 `PostEvent` 调用点被设置**
   （唯一出现是枚举定义本身）。
   ⇒ `AK_Fail` 是「没启用」的必然结果，不是「引擎不给」。

   夹具已把这类 voice 降级为「跨帧存活」（`sustainedVoices`）并明确标成
   `observed:wwise-voice-alive-across-frames`。**这不构成音效已验**：
   现有读数只能证明 voice 活着，不能证明在播、更不能证明播得对。
2. **音乐事件名是 `Play_MUS_Boss_Theme_Beholster`——这不是缺证，是原生常量。**
   核实过两端完全一致，且 `emitter=BossFinalBullet_Gunon(Clone)`（A 端），
   即事件由 Gunon 本体发出。源码层面也已闭合：

   ```csharp
   decompiled/CoopPastController.cs:148
     GameManager.Instance.DungeonMusicController
       .SwitchToBossMusic("Play_MUS_Boss_Theme_Beholster", ...);
   decompiled/GenericIntroDoer.cs:34
     public string BossMusicEvent = "Play_MUS_Boss_Theme_Beholster";
   ```

   Past 场景（含 Gunon）**原生就复用这个事件名**，没有专属曲目可证——
   因为原版就没有。所以这条从「缺证」改判为**已闭合**：跨端无分叉即正确行为。

## 五、性能（`{A,B}/frame-times.tsv`，已剔除 `loading=1` 行）

| 端 | 帧数 | 均值 | p50 | p95 | p99 | 最大 | >33ms | >100ms |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| A | 16146 | 9.89 | 9.22 | 12.86 | 15.97 | 2475.63 | 23 | 5 |
| B | 25982 | 9.18 | 9.05 | 11.49 | 14.70 | 2441.50 | 26 | 5 |

p95 在 11.5–12.9 ms（约 78–87 fps）。两端各有 5 帧 >100 ms，
最大值 2.4 s 量级——与 #94 窗口观测到的启动帧同级，不是演出期卡顿。
**这是单窗单次读数**，不做稳定性结论。

## 六、夹具自报不可关票

`run.ps1:82-86` 把 `presentationPassed` / `productAcceptance` /
`issueClosureEligible` 全部硬编码为 `false`。这是**既有设计**（夹具只出观测，
验收由人判），本轮没有改它。

因此本窗的正确结论是：**观测完成、待复核**，不是「产品验收通过」。

## 七、与 2026-10-25 R32 的差别

R32 那次票面评论自报 `presentationPassed=False productAcceptance=False
issueClosureEligible=False`，且候选是 `01b72f014` 加**未提交**改动。
本轮用的是**已提交到 main 的当前源码**编出的 DLL（HEAD `c20a2471` 的 src），
两端结论同为 `NATIVE_OBSERVED_REVIEW_REQUIRED`，`exits=1 failures=0` 复现。

## 八、边界

- 本轮**产品源码一行未改**：这是验收窗口，不是修复。
- 静态/离线不代原生；同样，**原生观测也不代产品验收**（夹具自报不可关票）。
- `UNCOVERED` 保留：Wwise 位置推进不可测；Gunon 专属曲目名不可证。
- 只跑了 1 个窗口，未做多次重复；不据此断言稳定性。
