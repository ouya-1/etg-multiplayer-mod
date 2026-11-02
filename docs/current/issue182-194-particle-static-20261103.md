# #182 / #194 粒子与拖尾：静态事实与 #194 的接线缺口（2026-11-03）

关联 [#182](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/182)（PowderSkull 族）与
[#194](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/194)（Dynamite 族）。
两票的 focus 层都是「粒子 / 拖尾 / 材质」，唯一分支是「入场 / 战斗 / 离场：原生粒子与拖尾」。

## 资源事实（只读 UnityPy，`enemies_base_001`，本轮未跑游戏）

五个 prefab 的层级与组件逐节点读出（`tests/fixtures/enemy-roster/vfx-inventory-368.json`
里 `OtherVFX` 全空，与 `issue368-enemy-vfx-20261029.md` 的静态结论一致）：

| prefab | GUID | 粒子相关节点 |
|---|---|---|
| `PowderSkull` | `af849512…` | `vfx_particles`：`ParticleSystem` + `ParticleSystemRenderer` + `PowderSkullParticleController` |
| `PowderSkull_Black` | `1cec0cdf…` | 同上 |
| `PowderSkull_Head` | `c2f902b7…` | **无**任何粒子组件（与 368 文档「来源未证实」一致） |
| `DynamiteGuy` | `c0260c28…` | `vfx`：tk2dSprite + tk2dSpriteAnimator + AIAnimator；`spark`：`SimpleSparksDoer` |
| `DynaM80_Guy` | `5f15093e…` | 与 `DynamiteGuy` **逐节点相同** |

`PowderSkull/vfx_particles` 的序列化值：`playOnAwake=1`、`looping=1`、`prewarm=1`、
`moveWithTransform=1`、`maxNumParticles=1000`、`rateOverTime=30`、无 burst；
`PowderSkullParticleController.VelocityFraction=0.9`，且 `ParentAnimator` / `RotationChild`
两个引用在 prefab 上都是 0（`LateUpdate` 的朝向分支因此不生效，只剩「粒子跟位移」。

## 客机侧的实际行为

- `src/EtgMultiplayerMod.cs` 的复制体创建循环把除 `tk2dBaseSprite` / `tk2dSpriteAnimator` /
  `PlayParticleSystemDuringBossIntro` / `AdditionalBraveLight` / `tk2dSpriteAttachPoint` 之外的
  MonoBehaviour 全部 `enabled = false`。`PowderSkullParticleController` 与 `SimpleSparksDoer`
  都不在豁免名单里 ⇒ 客机上这两个控制器是关的。
- `ParticleSystem` 本身不是 MonoBehaviour，没有被关；但 `PowderSkullParticleController.LateUpdate`
  才是那套粒子「跟着身体走」的唯一来源（`decompiled/PowderSkullParticleController.cs:35-52`：
  `m_particles[i].position += delta * VelocityFraction`）。控制器关掉 ⇒ 粒子照旧自模拟，
  却不再跟位移。
- `SimpleSparksDoer.Update`（`decompiled/SimpleSparksDoer.cs:28-45`）是火星唯一的发射源，
  关掉它 ⇒ 客机上 `spark` 一颗都不喷。`DynamiteGuyController.Update`
  （`decompiled/DynamiteGuyController.cs:6-13`）在唤醒后 `SparksDoer.enabled = true`，
  这条也不跑（控制器本身被关）。

## #194 的接线缺口（已修）

0xC6 通道（`src/EtgMultiplayerEnemyChildPoseWire.cs`）此前只登记 `DynamiteGuy`：

```csharp
public static bool IsRegisteredGuid(string guid)
{
    return !String.IsNullOrEmpty(guid)
        && String.Equals(guid, DynamiteGuid, StringComparison.OrdinalIgnoreCase);
}
```

`DynaM80_Guy` 因此完全不走 0xC6。它原来唯一被覆盖的只有 `vfx`——走 0xD2 通用子动画器通道
（`BuildEnemyChildTable` 按 prefab 枚举子 `tk2dSpriteAnimator`）。`spark` 在 0xD2 里没有表达
（0xD2 只认 `tk2dSpriteAnimator`，`SimpleSparksDoer` 不是动画器），所以客机侧那半条**没有任何通道**。

改法（三处常量 + 一处表项，无新报文、无新字段）：

- `EnemyChildPoseWire.DynaM80Guid` = `5f15093e6f684f4fb09d3e7e697216b4`，`IsRegisteredGuid` 一并接受；
- `EnemyChildAnimator.EnemyChildDedicatedGuids` 加入 `DynaM80Guid` —— 否则同一具的 `vfx`
  动画器会被 0xD2 与 0xC6 两条通道各自按自己的 seq 同时驱动。

## 取证出口的缺陷（同轮修复，只改记录条件）

0xC6 唯一的汇总行 `ENEMY-CHILD-POSE …` 在主机分支里用
`enemyChildPoseLogTimer += Time.unscaledDeltaTime` 累计，但 `BroadcastEnemyChildPose` 每
0.1 s 才被调一次 ⇒ 累计速度只有真实时间的约 1/6，10 秒的门要 600 次调用（≈60 s 真实）。
短窗口里这行**从来没打出来过**：`build/native193-motion-r3-20261020-055554Z` 与
`native193-perf-20261020-055704Z` 两份 #193 原生窗日志里都是 0 行。客机分支更是完全没有调用点。

本轮把两处都改成墙钟差（`Time.unscaledTime >= enemyChildPoseLogAt`），并在
`HandleEnemyChildPose` 里补上同一个出口。**只动日志门，不动采样、发送、应用任何一行。**

## 验收边界

- 上述静态事实来自 prefab 序列化数据，不是运行时观测。
- 「客机看不到火星 / 粒子不跟位移」在修前**没有**原生窗读数（该行日志此前不存在）；
  修后的原生窗见下一节。
- `PowderSkull_Head` 连粒子组件都没有，本票在它身上没有可修的粒子层缺口。

## 原生双端窗（2026-11-03）

候选 `build/EtgMultiplayerMod.dll` SHA256 `17CA18B0212F21…`，两端副本字节相同（同一 sha）。

| 窗口 | 名单 | 结果 |
|---|---|---|
| `build/goal-20261103-i194` | `roster-194-dynamite`（两具） | 0xC6 汇总行**一行都没有**（见上「取证出口」），无法判定 |
| `build/goal-20261103-i194b` | 同上，dwell=20 | 修好门限后出现汇总行：主机 `sent=34→72`，客机 `rx=22 applied=22 clipResolved=11 sparkToggles=1` |
| `build/goal-20261103-i194c` | `roster-194-dynam80`（只放 DynaM80） | 主机 `sent=40`；客机只有 1 行且 rx=0 —— 汇总行当时挂在收包处，这具之后没有新包就再也不打 |
| **`build/goal-20261103-i194d`** | `roster-194-dynam80` | **判据窗**：见下 |

`194d`（`-Floors 1 -Seconds 160`，`ETGM_PROBE_ENEMY_ROSTER_DWELL=25`）读数：

```
A: 02:32:36 ENEMY-CHILD-POSE sent=30 …
A: 02:32:47 ENEMY-CHILD-POSE sent=40 …      (之后稳定 40)
B: 02:32:39 ENEMY-CHILD-POSE sent=0 rx=24 applied=24 invalid=0 stale=0 drops=0
                             missing=0 clipResolved=12 clipUnresolved=0
                             animatorEnabled=1 sparkToggles=1
B: 02:32:49 / 02:32:59 同上（不再增长，因为该具静态驻留）
```

窗口级 `status=NATIVE_OBSERVED_REVIEW_REQUIRED`、`failure=None`、`remainingGamePids=[]`。
两端的 `[enemy-child] table guid=5f15093e slots=0 excluded=dedicated` 与
`guid=c0260c28 …excluded=dedicated` 确认二者已被 0xD2 排除、只走 0xC6。

## 判据与边界

#194 的关闭条件是「本票 focus 层没有候选接线缺口，没有独立待修项」。
本轮把查到的两处补上后又实测：

- `spark` 半条此前**完全没有通道**（0xD2 只认 `tk2dSpriteAnimator`，`SimpleSparksDoer` 不是），
  现在走 0xC6，客机 `sparkToggles=1` 说明本端真的切换过 `SimpleSparksDoer.enabled`；
- `vfx` 半条从 0xD2 挪到 0xC6，避免两条通道各按自己的 seq 驱动同一个动画器。

**未验收的部分（如实保留）**：

- 「客机上真的看得见火星/粒子」没有像素验收。`sparkToggles=1` 只证明本端把发射器打开了；
  `SimpleSparksDoer.Update` 之后的 `GlobalSparksDoer.DoRandomParticleBurst` 是全局粒子，
  不做逐帧遥测。
- `PowderSkull` 族的 `PowderSkullParticleController`（客机上被禁用 ⇒ 粒子不跟位移）
  **本轮未修**，见下节。

## #182 为什么本轮不动产品

`PowderSkull` / `PowderSkull_Black` 的 `vfx_particles` 上只有一个 `PowderSkullParticleController`，
它与 #194 的 `SimpleSparksDoer` **不是同一类缺口**：

- `SimpleSparksDoer` 是发射器：`enabled=false` ⇒ 一颗都不喷，开关状态可观测、可计数，
  所以 #194 那条是确定的可见缺失。
- `PowderSkullParticleController.LateUpdate` 只做一件事：把「这一帧的位移 × `VelocityFraction`」
  加到已有粒子上（`decompiled/PowderSkullParticleController.cs:35-52`）。它不发射、不清除，
  也不控制可见性。粒子系统本身是 `moveWithTransform=1`、`playOnAwake=1`、`looping=1`，
  在复制体上照常自模拟（`ParticleSystem` 不是 MonoBehaviour，没有被那条循环关掉）。

于是**在没有运行时可观测量的前提下**把它打开，有两种可能同时成立：少了拖尾跟随，
或者对已经在跟位移的粒子再叠一次（双倍位移）。本轮无法区分，也没有任何一个原生窗显示
「客机上 PowderSkull 的粒子画错了」。按项目规则不为「理论上更稳」改产品，故 **#182 维持不勾**，
把缺口如实留在这里。

要继续推进需要的是：一个能读「同一时刻主机/客机粒子与身体的相对位置差」的原生量具，
先证明修前确实有偏差，再决定是否打开。本轮没做这个量具。

## #182 本轮尝试：撤掉了"打开控制器"的改动（2026-11-03）

上一轮把 #182 停在「缺一个能读同一时刻主机/客机粒子与身体相对位置差的量具」。本轮试着
直接补上产品改动，结果是**撤掉**，理由记在这里。

### 静态事实（本轮用 UnityPy 重新确认）

`PowderSkull` 的 `vfx_particles` 节点：

```
[ParticleSystem]                    moveWithTransform=1  playOnAwake=1  looping=1  prewarm=1
[PowderSkullParticleController]     VelocityFraction=0.9  ParentAnimator={0,0}  RotationChild={0,0}
```

`ParentAnimator` / `RotationChild` 两个引用都是空的，所以
`PowderSkullParticleController.LateUpdate`（`decompiled/PowderSkullParticleController.cs:35-52`）
只剩「把这一帧的位移 × 0.9 加到已有粒子上」那一段；朝向分支不执行。

全 bundle 里带这个组件的只有 4 处：2 个 PowderSkull 皮肤 + 2 个 Cannonbalrog 烟雾节点。
Cannonbalrog 那两处走自己的采样/重放通道（`src/EtgMultiplayerCannonbalrogSmoke*.cs`），
不依赖复制体的组件开关。

### 试过什么

在 `src/EtgMultiplayerMod.cs` 的复制体 MonoBehaviour 禁用循环里给
`PowderSkullParticleController` 加一条豁免（与 `PlayParticleSystemDuringBossIntro` /
`AdditionalBraveLight` / `tk2dSpriteAttachPoint` 同形式），让客机上这个控制器保持开启。

### 为什么撤销

**没有可判定的验证路径。** 跑了一个原生窗口（`build/goal-20261103-i182r1`，
`status=PASS`，PowderSkull 正常生成并自然死亡 `dead=1`），但那份读数是"这具敌人能正常
生灭"，不是"粒子有没有跟上身体"——夹具里没有任何「粒子相对身体的偏移」量具。改动前后
窗口读数不会有任何区别，也就无法证明改动是对的。

按项目规则「严禁为『理论上更稳』私自膨胀代码」，这个改动已全部撤回，
`src/` 回到提交 `acafc0a0` 的状态，没有新增任何未经验证的行为。

### 要继续推进需要什么

一个**粒子位置量具**：在两端同一帧读 `vfx_particles` 上 `ParticleSystem` 里若干粒子的
世界坐标，与该具身体的世界坐标求相对位移，比较两端的相对位移序列。有了它才能回答
「客机粒子是不是没跟上」以及改动之后的差值有没有变小。

本轮的窗口输出已按逐轮清理删除，只留
`docs/current/issue182-powderskull-window-20261103.json`（窗口状态与名单生灭两行）。

## #182 粒子-身体偏移量具与基线（2026-11-03）

上一节说「要继续推进需要的是一个粒子位置量具」。本轮把它做出来了，并在同一窗里量了两端。

### 量具

`tests/RealPlayEnemyRoster.cs` 的 `rootpose` 行尾追加（与既有字段同一行，不新开采样点）：

```
particles=<n> ps=<粒子系统 GameObject 名> world=<0|1> pdx=<…> pdy=<…>
```

取 `GetComponentInChildren<ParticleSystem>()` 命中的那一套，读前 64 个活粒子的坐标，按
`simulationSpace` 统一转世界坐标后求均值，再减去身体 `transform.position`。
只读 `GetParticles`，不写回、不调用产品方法、不改任何状态。

`ps=` 与 `world=` 是必须的：没有它们，两端拿到的可能不是同一套粒子，读数就没有可比性
（本轮第一次跑就因为缺这两项看不出差异）。

### 基线读数（`build/goal-20261103-i182r5`，单具 PowderSkull，`dwell=20;rootpose`）

两端命中的是同一套粒子系统（每行都有 `ps=vfx_particles world=1`）。剔除启动首帧未就位的
样本（`|pdx|>50`）后：

| 端 | 样本 | pdx 中位数 | 最小 | 最大 |
|---|---|---|---|---|
| 主机 A | 325 | **1.182** | 0.837 | 1.425 |
| 客机 B | 293 | **1.177** | −49.350* | 1.498 |

\* `-49.350` 是客机刚建出复制体、粒子还没落到新位置时的第一帧，不是稳态值。

**两端中位数只差 0.005。** 在这个窗口里，客机粒子相对身体的位置**没有可见偏差**。

### 结论

`PowderSkullParticleController` 的复制体豁免**继续不启用**——量具给出的证据是不支持改动，
而不是支持。改动本身已在上一轮撤回，本轮也没有重新加。

这条基线现在可以复用了：以后任何"客机粒子没跟上身体"的说法，都要先跑一次这个量具，
`pdx/pdy` 的两端中位数对得上就是没有这个问题。
