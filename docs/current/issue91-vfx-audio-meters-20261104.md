# #91 Wallmonger：粒子与音效两维首次上量具（2026-11-04）

关联 [#91](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/91)。

按 `docs/current/boss-applicability-survey-20261106.md`，Wallmonger 矩阵 19 个适用格里
**7 格此前完全没有读数**：粒子/材质 4 格（N1/N2/N4/N5）与音效/音乐 4 格（重叠 1 格）。
本轮把这两维的量具补齐，并在真实原生窗口里拿到读数。

## 一、为什么这两维此前是零

不是「不适用」，是**没有任何采样点**：

- 粒子：这一格的唯一产出是 `leap` 剪辑上的 `eventVfx=pound_vfx`
  （`tools/survey_boss_prefabs.py` 直读 prefab：13 条剪辑里只有 `leap` 带 `eventVfx`）。
  `leap` 由昵称 **Leap Line** 的 `ShootBehavior` 的 `TellAnimation` 播放。
  夹具此前只驱动 `DemonWallMovementBehavior` 与死亡控制器，从不驱动攻击行为 ⇒ 池永远 0。
- 音效：prefab 上 4 条剪辑带 `eventAudio`（`spew`→`Play_ENM_demonwall_barf_01`、
  `pound`/`leap`→`Play_BOSS_wall_slam_01`、`idle_intro`→`Play_ENM_demonwall_intro_01`），
  另有 `GenericIntroDoer.BossMusicEvent=Play_MUS_Boss_Theme_Beholster`。
  夹具里一条都读不到，因为没有任何音频钩子。

## 二、两组只读量具

### `AIAnimator.PlayVfx` 调用点

唯一重载是 `(string, Vector2?, Vector2?, Vector2?)`（`decompiled/AIAnimator.cs:923`）。
只读 postfix，记名字/帧号/计数，不读也不改参数。

**为什么不数池的存活对象**：`VFXComplex.cs:221` 只在 `keepReferences && !persistsOnDeath`
时把对象收进 `m_spawnedObjects`，而 `VFXPool.ForEach` 遍历的正是它（`:109-118`）。
调用点计数回答的是「原版有没有要求播」，池计数回答的是「现在还亮着吗」——两件事都记，不互相代替。

### `AkSoundEngine.PostEvent` + 音乐起停

- `PostEvent(string, GameObject)`（`decompiled/AkSoundEngine.cs:1037`）prefix 记录。
  **参数名必须逐字一致**：Harmony 按参数名解析，写成 `eventName`/`emitter` 会在装补丁时抛
  "Parameter ... not found"（#84 记过同一条教训）。
- `DungeonFloorMusicController.SwitchToBossMusic` / `EndBossMusic` / `EndBossMusicNoVictory` prefix。
- 发射器归属两端不同口径：主机按 transform 父链（boss 本体及其子物体），客机按产品重放发射器的
  `EtgmAudio_` 名前缀（`src/EtgMultiplayerAuthoredAudioPlayback.cs:337` 建的
  `EtgmAudio_<stream>_<lease>`）。**客机上没有原生 boss 实例**，用主机那套父链判会恒为 0 ——
  那是量具盲区，不是产品没重放。窗口 `native91vfx2` 的 B=0 就是这个问题，`native91vfx3` 修正后
  B 立刻读到 29 条。

## 三、驱动 `leap`：单泵一次 "Leap Line"

与 #87 驱动 `ShootBehavior` 同构（`docs/current/issue87-shoot-behavior-drive-20261106.md`）：
按 `BehaviorSpeculator` 自己的顺序泵 `SetDeltaTime/Upkeep/IsReady/Update/ContinuousUpdate/EndContinuousUpdate`，
不自己播动画、不调 PlayVfx、不造弹。泵之前把 speculator 关掉（否则同帧会泵两次），结束后恢复，
**前后状态都进收据**（`leapSpeculatorWasEnabled` / `leapSpeculatorRestored`）。

昵称在 `AttackBehaviorGroup.AttackGroupItem.NickName` 上，不在行为本身上
（`decompiled/AttackBehaviorGroup.cs:9-16`）。

## 四、读数（三个窗口，同一候选 `F227DC83…6BEC79`）

| | `native91vfx1` | `native91vfx2` | **`native91vfx3`** |
|---|---|---|---|
| 相机 | room（夹具接管 18 帧 ⇒ INVALID） | native | **native** |
| 检查/失败 | 53 / 1 | 53 / 1 | **54 / 0** |
| A `vfxCalls` | 0 | 2 | **1** |
| A 池 `pound_vfx` | plays=0 | plays=2 maxLive=1 | **plays=1 maxLive=1** |
| A `leap` | 未驱动 | frames=53 `RunContinuousInClass` finished | **frames=53 finished** |
| A 音效事件 | 22 | 24 | **29** |
| B 音效事件 | 0（量具盲区） | 0（量具盲区） | **29** |
| 跨端音效 | — | A=24 B=0 | **A−B=B−A=∅（29/29）** |

`native91vfx3` 的 A 端 29 条里含全部四条作者事件：

```
Play_ENM_demonwall_intro_01 ×2   Play_BOSS_wall_slam_01 ×2
Play_ENM_demonwall_barf_01       Play_MUS_Boss_Theme_Beholster
另有 Stop_MUS_All / Play_UI_boss_intro_01 / Play_ENM_death / Play_CHR_general_death_01
```

音乐：两端 `musicStarts=1`、`track=Play_MUS_Boss_Theme_Beholster`、`musicStopped=True`。

## 五、客机具名 VFX：**产品缺口，与 #87 同源**

```
窗口 native91vfx3   A  vfxCalls=1 (pound_vfx)   hostPool plays=1 maxLive=1
                    B  vfxCalls=0               clientPool plays=0 maxLive=0
```

原因与 #87 Mine Flayer 完全一样：`src/EtgMultiplayerEnemyVfx.cs:386` 对
`owner.healthHaver.HasHealthBar` 直接 `skip = "boss"; return -1;`，DemonWall 是 Boss
⇒ 它的 `pound_vfx` 不在通用具名 VFX 通道内；产品对 Wallmonger 的专用支持只有 0xBE 死亡流
（`src/EtgMultiplayerDemonWallDeathCapture.cs`），不含战斗期具名 VFX。

判据因此只建在「量具装没装」上：主机额外判「本窗确有调用」，客机**只发布读数**。
写 `true` 等于给已知缺口发通行证，写 `false` 会把「尚未实现」误报成回归。

## 六、音效/音乐：这一维**两端实测一致**

与 VFX 不同，音频有通用通道：`src/EtgMultiplayerAuthoredAudioCapture.cs:135-142` 的
site 1..4（`tk2dSpriteAnimator.ProcessEvents` / `WarpClipToLocalTime` /
`AIActor.HandleAnimationEvent` / `AudioAnimatorListener.HandleAnimationEvent`）
**不含 Boss 排除**；`src/EtgMultiplayerEnemyScriptAudio.cs:99-115` 另把脚本直调也纳入同一通道。
所以 Boss 的 `eventAudio` 是联网的。

跨端判据按**多重集**比（时间不敏感项：比「这一场响过哪些事件、各几次」，不按帧号配对）：
`native91vfx3` 两端各 29 条，`A−B = B−A = ∅`。音乐起停两侧 `starts=1`、均停止。

`native91vfx2` 的 B=0 已归因为量具盲区（见第二节末），修正后复测通过；旧窗口保留原判，
不改写成通过。

## 七、本轮勾了什么、没勾什么

| 格 | 状态 |
|---|---|
| N1/N2 音效·音乐 | **可判**：两端 29/29 多重集一致、音乐起停一致 |
| N2 粒子/材质（主机侧） | **可判**：`pound_vfx` 主机 `plays=1`，调用点量具就位 |
| N2 粒子/材质（客机侧） | **产品缺口**：与 #87 同一条 `HasHealthBar` 跳过 |
| N1/N4/N5 粒子·音效细分 | 量具已就位，细分判据本轮未加（同一批读数可复用） |
| N5 退场 | 本轮未动（仍缺 boss 本体退场采样） |

## 八、边界与清理

- **产品源码一行未动**。两个量具都是只读 prefix/postfix；`leap` 驱动用的是原版
  `ShootBehavior` 自己的公开方法，speculator 开关前后状态都进收据。
- 三窗同候选 `F227DC83F30E695F37240349C7C9FFD48BEB8964E47C14A3E21EFEB75E6BEC79`。
- 清理：`native91vfx1`（57 MB，room 相机 + 量具盲区）与 `native91vfx2`（53 MB，B 侧盲区）
  整目录删除；保留 `native91vfx3`（52 MB，两端读数完整、`PASS_OFFLINE 54/0/0`）。
  另删 `build/wall91vfx-compile-20261104-01`（编译中间产物）。
- 分析器 `--self-test` 20 项控制全过（本轮新增 3 条：缺量具必红、量具段缺失必 INVALID、
  客机池空不得判失败）。
