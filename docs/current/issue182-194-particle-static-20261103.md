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
