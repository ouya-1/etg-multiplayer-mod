# #84 N5「遗留循环」：运行时量具终于接上并取到读数（2026-11-05）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 音效格「清房通知有通道；遗留循环/专曲停止待核」。

上一轮（`issue84-n5-audio-bank-loops-20261105.md`）用声音银行导出回答了「资源侧有没有
循环对象」，但独立核验把「没有标记 ⇒ 不是循环」判为 refuted，理由都对：分组停止
`Stop_SND_all`/`Stop_MUS_All` 能停掉任何循环，同名 `Stop_` 配对只是下界；380 个 boss
事件里只有 7 个带标记。所以那一轮**不勾**，并留下一个只读量具
`AkSoundEngine.GetPlayingIDsFromGameObject`——直接问引擎「这具身上现在还在播什么」。

## 一、先修量具本身：它上一轮根本没跑

上一轮记的是「两次原生窗撞加载期帧尖峰、无收据」。这一轮先重跑同一个 wrapper 想把读数拿到，
`native84loops-20261105-180000` 跑通了、46 项检查全过，但读数仍然是：

```
A  postStopIdReads=0  postStopMaxIds=0  postStopPlayingFrames=0  postStopEventIds=[]
B  同上
```

**46/46 全过而读数全 0，说明这不是「没响」，是量具没被调用。** 查下去：

`BossPresentationGorgunSamplePlayingIds()` 当时挂在 `BossPresentationGorgunSampleExitCycle()`
末尾。而 `SampleExitCycle` 的四个调用点全在 room 流程的两条协程里
（`BossPresentationGorgunRoomEntryKillBoss` `:3937`/`:4003`、
`BossPresentationGorgunRoomEntryObserveClientFight` `:4225`/`:4238`）。
本轮的 arena 流程一次都到不了那里。

这同时解释了上一轮那两次「失败窗口」：即便它们没撞帧尖峰，也**永远读不到**——
那条线本来就没接上。上一轮把「读不到」归因于环境抖动，是错的归因。

修法：把它移到 `BossPresentationGorgunSampleUiAndMusic()` 末尾，那是 A 端
（`ObserveAuthority` `:757`）与 B 端（`ObserveReplica` `:1412`）逐帧都走的唯一出口。
顺带把 32 元素缓冲提到字段上，避免停曲后每帧新建数组。

## 二、再补两个能把结论分开的字段

只有「出现过哪些 id」不够：一个持续 1 帧的事件和一个持续整个窗口的事件，
在集合里长得一模一样。补两样：

1. `postStopEventSpans`：每个 id 的 `firstFrame`/`lastFrame`/`frames`。
2. `postStopLastReadFrame`：**最后一次真的问到引擎的帧**。
   没有它，「某事件最后一帧」与「量具最后一帧」分不开——
   前者是事件停了，后者只是没再看。判「停没停」必须比这两个数。

（`postStopLastReadFrame` 只在 `GetPlayingIDsFromGameObject` 返回之后才写，
查询失败时不写：失败的 `count` 不可信。）

## 三、读数

窗口 `native84loops6-20261105-201500`（候选 `F227DC83…6BEC79`，90 s，
两端 `PASS`，`analyze_gorgun.py` 复算 `PASS_OFFLINE 46/0/0`）。

**量具覆盖率先自证**（否则「没读到」等于「没有」）：

| | 停曲帧 | 最后读到 | 跨度 | 实际读次数 | 采样步长 | 应读次数 |
|---|---|---|---|---|---|---|
| A | 3987 | 4125 | 139 | 139 | 每帧 | 139 |
| B | 5674 | 5822 | 149 | 75 | 每 2 帧 | 75 |

两端**逐帧覆盖到主体消失为止**：A 的 boss 在 `4126` 被销毁（`actorDestroyedFrame`），
量具读到 `4125`；B 的副本 `lastFrame=5822`，量具也读到 `5822`。
所以下面的「没读到」都是「确实没有了」，不是「没看」。

**停曲后仍在播的事件，逐个到帧：**

```
A  Play_ENM_gorgun_gaze_01      3987..4047   61 帧
A  Play_ENM_Death               3987..4077   91 帧
A  Play_CHR_general_death_01    3987..4050   64 帧
A  Play_ENM_statue_glow_01      3987..4114  128 帧

B  Play_ENM_statue_glow_01      5676..5804  129 帧
B  Play_OBJ_boulder_break_01    5778..5822   45 帧
```

**A 端四条全部在量具停止观察之前就结束了**（最后读到 `4125`，四条末帧分别留下
78/48/75/11 帧余量）。B 端 `statue_glow` 也是（余量 18 帧）。

**B 端 `boulder_break` 不是**：它的末帧 `5822` 正好等于最后读到帧，而那一帧同时就是
副本的 `lastFrame=5822`。也就是说它是**被主体销毁一起带走的**，不是自己播完的。
这一条不能记「自然停止」；第二窗（下节）复现了同一形态（余量 0）。

## 四、这七/五个 id 是什么

用 Wwise 的 FNV-1 32 位哈希逐个复算，与 `SFX.txt` 事件段对照，全部命中命名事件
（不是野 id、不是解析错位）：

| ID | 事件名 | 名字带 loop | 有 `Stop_` 同名兄弟 |
|---|---|---|---|
| 1075162602 | `Play_MUS_Boss_Theme_Beholster` | 否 | 否 |
| 1668708927 | `Play_ENM_Death` | 否 | 否 |
| 1719055345 | `Play_ENM_statue_glow_01` | 否 | 否 |
| 1939108961 | `Play_CHR_general_death_01` | 否 | 否 |
| 2149760595 | `Play_ENM_gorgun_gaze_01` | 否 | 否 |
| 3027495195 | `Play_VO_gorgun_attack_01` | 否 | 否 |
| 4175971831 | `Play_OBJ_boulder_break_01` | 否 | 否 |

（`Stop_` 事件全 bank 46 个；`Play_MUS_Boss_Theme_Beholster` 确实有一个
`Stop_MUS_Boss_Theme`——那是专曲停止，不是同名循环停止。

**注意读法**：`SFX.txt` 的 Event 段列序是 `空 | ID | Name | … | Wwise Object Path | Notes`，
ID 在**第 2 列**。上一轮我按第 1 列取，所以这次先复算哈希再取名字，七条全对。）

## 五、`PostEvent` 与播放实例两套读数互相对得上

这不是重复计数，是交叉验证——两套独立通道给出同一个故事：

- **同帧起播**：A 的 `Play_ENM_death`/`Play_CHR_general_death_01`/`Play_ENM_statue_glow_01`
  三条 `PostEvent` 都在停曲帧 `3987`，而引擎侧也正是在 `3987` 第一次看见它们。
- **B 的 `boulder_break`**：`PostEvent` 在 `5777`，引擎侧首次看见在 `5778`（差 1 帧，
  与 B 端每 2 帧采样一致）；`PostEvent` 之前它不可能在播，读数也没有提前出现。
- **B 的 `statue_glow`**：`PostEvent` `5676`，首次看见 `5676`——同一帧。

所以读数不是「把老早就在响的东西捞出来了」，就是这几次真实起播的尾巴。

## 六、第二个窗口独立复现

同一份夹具再跑一窗 `native84loops5-20261105-194500`（同样 46/46 过）。
这一窗是在加 `postStopLastReadFrame` **之前**的版本，所以它自己的读数里没有这个字段；
但它的 `postStopIdReads` 与停曲帧可以反解出覆盖上界，判据不变：

| | 停曲帧 | 读次数 | 反解最后读到 | 主体末帧 |
|---|---|---|---|---|
| A | 4002 | 139 | 4140 | 4141（销毁） |
| B | 2696 | 74 | 2842 | 2842（副本 lastFrame） |

两窗的跨度与读次数都对得上（A 每帧、B 每 2 帧），且反解出的最后读到帧
与主体销毁帧只差 1——即量具一直观察到主体消失。该窗六个跨度**全部**落在上界之内：
```
A  1075162602 (Boss_Theme)  4002..4002      1 帧
A  gorgun_gaze_01           4002..4063     62 帧
A  VO_gorgun_attack_01      4002..4009      8 帧
A  ENM_Death                4002..4093     92 帧
A  CHR_general_death_01     4002..4066     65 帧
A  statue_glow              4002..4130    129 帧
B  statue_glow              2696..2822    127 帧
B  boulder_break            2796..2842     47 帧
```

第二窗里 B 的 `boulder_break` 同样以副本末帧 `2842` 收尾（余量 0），
与第一窗形态一致：**它是被销毁带走的，不是自己播完的**。

两窗给出同一结论，且 `Boss_Theme` 那一行本身就是**对照**：专曲在停曲帧当帧消失
（跨度 1 帧），说明量具**能看见停止**——不是「什么都读不到」的量具。

## 七、结论

**停曲之后，这具 boss 身上没有任何仍在播放的实例越过主体生命周期。**
不是靠命名推的，是逐帧问引擎问出来的；而且量具覆盖率自证到「最后一个可读帧」。

这句要连着上面 B 端 `boulder_break` 那条一起读，不能简化成「全都自然播完」：

- **A 端（原生 boss）**：停曲后残留的四个事件各自自然播完，之后主体才被销毁。
  结论是「没有越过生命的循环」——成立。
- **B 端（产品副本）**：`statue_glow` 自然播完；`boulder_break` 是被副本销毁一起带走的。
  对它只能说**「没有活过主体」**，不能说「自然结束」。
  这一条是否构成缺陷，取决于原版里那块石头在该帧是否本来就会没——本夹具不是原版场景，
  没有回答这个问题，所以**不往任何方向写**。

这一格此前一直被两件事挡住：判据（命名推断）不可靠、量具（`PostEvent`）看不见存量。
本轮换量具 + 修接线 + 补跨度字段之后，两件都解决。

## 八、独立核验

**静态核验（opus，无 shell）** 对四件事分别给了结论：

1. **量具确实在 `SampleUiAndMusic` 末尾**（`:898`，方法 `:836`），该方法三条
   `try/catch` 都是吞掉继续，没有提前 `return`，所以哪怕 `GameManager` 读抛也走得到量具。
2. **两端都调 `SampleUiAndMusic`**：A 端 `:757`（`ObserveAuthority`，非 intro 阶段）
   加 `:802`（`SampleIntro`，intro 阶段）——即 A 端**每个阶段**都到；
   B 端 `:1445`（`ObserveReplica` 末尾，`:1432` 奇数帧提前返回，与「每 2 帧」一致）。
3. **`bossPresentationGorgunMusicStopped` 全文件只有一处赋值**：`:379` 的
   `= true`（停曲钩子）。其余全部是读。**没有地方能在置真之后又置回假。**
4. **`ObserveBossPresentationGorgunFrame` 在本文件内只有声明处一次引用**——
   所以它报 `unverifiable`：本文件证明不了「每帧被泵」。

第 4 点它按规则没有越界去查，我在编排侧补查了：

- 泵在 `tests/RealPlayProbe.cs:540`，位于 `LateUpdate()`（`:395`）体内。
  `RealPlayProbe` 继承 `BaseUnityPlugin`（`:17`，BepInEx 的 MonoBehaviour），
  `LateUpdate` 是 Unity 自己每帧调的——不需要外部调用者。
- `BossPresentationGorgunMode`（`tests/RealPlayBossPresentationGorgun.cs:87`）
  是**实例 id 相等**判据，不是 `role == "A"` 判据。
- `tests/run_real_play_probe.ps1:1380` 把同一个夹具 DLL 复制进**两个**进程的
  `plugins` 目录。

另一支**更窄的核验**（8 次调用预算内）独立确认了 (a)(b)(d) 三项，结论与我一致；
它对 (c) 给出同样的 `unverifiable` 并按预算停下，没有越界臆断。

**我自己改掉的一处**：第一版把 `postStopLastReadFrame` 的赋值放在 `AKRESULT`
检查**之前**，与旁边「只有成功才算看过这一帧」的注释自相矛盾。已改成先查结果再赋值。

**第三窗复现**（`native84loops8-20261105-211000`，改完之后的版本，同样 46/46）：

```
A stop=3970 lastRead=4107 reads=138 bossDestroyed=4108
  Boss_Theme 3970..3970(1)  gaze 3970..4030(61)  VO_attack 3970..3974(5)
  ENM_Death 3970..4060(91)  CHR_death 3970..4033(64)  statue_glow 3970..4097(128)
B stop=2714 lastRead=2860 reads=74 replicaLast=2860
  statue_glow 2714..2840(127)  boulder_break 2814..2860(47)
```

与 `loops6` 逐项同形：A 端把每条残留都看穿了（余量 10~137 帧），
B 端 `boulder_break` 仍是余量 0。**读数形态不因这次改法而变**，所以改法没有把结论改出来。

## 边界

- 判的是**这一场、这具、这两端**：A 端原生 boss（`Meduzi`）、B 端产品副本。
  不是「所有 boss 都没有遗留循环」。
- 判的是**引擎侧播放实例**，不是「有没有声音从别处发出」：`GetPlayingIDsFromGameObject`
  只回答挂在**这个 gameObject** 上的实例。环境音、其他发射器不在此列，也不该在此列。
- `frames` 是「被看到的帧数」，不是「实际持续时间」：B 端每 2 帧才读一次，
  45 帧的读数是 45 个**观测帧**跨度，不是 45 个连续帧。跨度语义已在表里逐条注明。
- 本轮窗口：`loops5`/`loops6`/`loops8`（三次独立读数，形态一致）保留两端收据 +
  `wrapper-result.json` + `gorgun-analysis.*`，各 0.4 MB。
- **`loops`（量具未接上的反例窗）、`loops3` 与三个 compile-only 窗（`loops2`/`loops4`/`loops7`）
  已按本轮清理删除**：它们的读数（`loops` 的两端 `postStopIdReads=0`）在本文件里已逐字引用，
  原始窗口不再是继续开发所需输入。**删除后未运行的检查不计为通过**——本文所有判据
  都来自仍保留的三个窗口。
- 本轮只改夹具（`tests/RealPlayBossPresentationGorgun.cs`），**产品源码一行未动**。

## 清理记录

| | 文件数前 → 后 | 占用前 → 后 |
|---|---|---|
| 本轮 8 个窗口合计 | 8 目录 → 3 目录（每目录 6 个文件） | 约 466 MB → 1.23 MB |
| `build/` 总量 | — | 32 GB → 32 GB（四舍五入到 GB 看不出这 466 MB） |

删除的都是本轮自己的运行副本。先整目录删掉 5 个窗口（原 `du` 读数：`loops` 54 MB、
`loops2` 65 MB、`loops3` 54 MB、`loops4` 65 MB、`loops7` 65 MB，合计 303 MB）；
剩下 3 个保留窗口各从 54~56 MB 瘦身到 0.4 MB，再减约 163 MB。
删除内容包括每个窗口内的**整份复制源码树**（`cycle-1/inputs/`）、编译出的 DLL/EXE、
截图、存档备份与审计 JSON。保留的是三个被引用的窗口的两端 `projectile-instance.json`、
`wrapper-result.json`、`gorgun-analysis.{json,csv}`，共 18 个文件（3 窗 × 6），
删后逐份重新解析确认字段仍在（`postStopIdReads`/`postStopLastReadFrame`/
`postStopEventSpans` 均可读）。

未清理：`local/`（3.8 GB）按规则只走 `tools/prune_local.ps1`，本轮未调用；
正式插件、游戏资源、存档配置、`.codegraph` 一律未触碰。
