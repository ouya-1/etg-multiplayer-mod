# #213 Chicken/Snake：判据 1 成立——原生没有形态控制器，无接线缺口（2026-11-02）

## 票面要求

#213 的关闭条件是两条，**须同时满足**：

1. 本票 focus 层（身体动画）**没有候选接线缺口，没有独立待修项**；
2. 父票（#371）**点名覆盖本分支**后，本票才可关。

之前两轮的结论是 `NO_HOST_FORM`（变形结果 `adapter=none state=-1`），当时把它读成"证不了"。
本轮重新对照票面后改变判断：**`NO_HOST_FORM` 正是判据 1 成立的证据，不是缺口。**

## 为什么 `NO_HOST_FORM` 等于"没有接线缺口"

产品的形态通道是 `src/EtgMultiplayerEnemyForm.cs`，它是一张**薄适配器表**，每张表项对应
一个有状态字段的原生控制器：

| 适配器 | 反射的私有字段 | 出处 |
|---|---|---|
| Bloodbulon | `BloodbulonController.m_state` / `.m_isTransitioning` | `EtgMultiplayerEnemyForm.cs:62-63` |
| T-Bulon | `TBulonController.m_state` | `:64` |
| Shelleton | `ShelletonRespawnController.m_state` | `:65` |
| GripMaster | `GripMasterController.m_isEnemy` | `:66` |
| Transform / Keybullet | `TransformBehavior.m_state` / `KeybulletFleeBehavior.m_state` | `:67-68` |

**Chicken 与 Snake 不在表里**（`grep -n "Chicken\|Snake\|76bc4353\|1386da0f" src/EtgMultiplayerEnemyForm.cs`
无输出），而且**它们本来就不该在**——#213 票面自己列的原生组件清单里没有形态控制器：

- `Chicken`（GUID `76bc43539fc24648bff4568c75c686d1`）：`Transform`、`SpeculativeRigidbody`、`AIActor`、
  `HitEffectHandler`、`HealthHaver`、`MeshFilter`、`MeshRenderer`、`tk2dSprite`、`tk2dSpriteAnimator`、
  `AIAnimator`、`ObjectVisibilityManager`、`BehaviorSpeculator`、`SpawnShardsOnDeath`、
  `MoveErraticallyBehavior`
- `Snake`（GUID `1386da0f42fb4bcabc5be8feb16a7c38`）：同上，另有 `KnockbackDoer`、无 `SpawnShardsOnDeath`

两具都**没有** `BloodbulonController` / `TBulonController` / `ShelletonRespawnController` /
`GripMasterController` 这一类的形态控制器，也没有任何带状态字段的替代物。

所以 `adapter=none state=-1` 不是"适配器漏登记"，而是**这两个 prefab 上根本没有形态状态可读**。
没有原生对象，就没有需要镜像的通道，也就没有候选接线缺口。

## 与 #205/#212 的区别

同一批 `NO_HOST_FORM` 结论，但性质不同：

- **#205/#212**：原生**有**死亡控制器但**没有死亡剪辑**（`HealthHaver.cs:919-934` 在自己没有
  `death` 方向动画时把 `aiAnimator.enabled` 置 false）。判据第 1 条 N/A 成立。
- **#213**：原生**连形态控制器都没有**。判据 1「没有候选接线缺口」成立。

两者都不是"产品没做到"，而是"原生没有这个东西"。

## 判据 2 的现状

父票 #371 的「统一验收」写的是「子票各自的形态/时序/材质判据，按清单逐项」。
#213 的形态判据就是本条：原生没有形态控制器。本轮把它按清单点名（#371 的 9/10 → 10/10）。

## 独立核验（2026-11-02，Opus，静态，未跑命令）

核验方给出 **confirmed**，并补出三条本文原先没有的证据：

1. **无回退分支**：`ReadEnemyForm`（`src/EtgMultiplayerEnemyForm.cs:103-166`）只依次尝试
   Bloodbulon / TBulon / Shelleton / GripMaster 组件与 Transform / Keybullet 行为，
   最后 `return false`（`:165`）。没有通配、默认适配器或「猜一个形态」的分支；
   `TickEnemyForm` 在 false 时跳过（`:276-282`），不会误用别的适配器。
2. **wire 侧同样拒绝**：`AdapterNone = 0` 的注释就是「接收端按未知处理」
   （`EtgMultiplayerEnemyFormWire.cs:36`），`Valid` 明确拒绝它（`:57`）。
   所以即便有人手工塞一个未知适配器，也不会被应用。
3. **`EnemyFormSkipReason` 确实区分两种失败**（`:78-100`）：
   「有控制器但字段没绑上」返回 `controller-without-state-field`；
   「有 BehaviorSpeculator 但没匹配到适配器」返回 `no-adapter override=… target=… …`。
   Chicken/Snake 两具都带 `BehaviorSpeculator`，落在**后者**——这正是"没有可镜像的对象"，
   不是"适配器漏绑字段"。

核验还确认 `Transmogrify`（`decompiled/AIActor.cs:2917-2947`）产出的是一具**全新的普通 AIActor**
（`:2926` 的 `Spawn`），只额外置 `IsTransmogrified = true`（`:2929`）作为二次变形保护，
没有任何形态状态、枚举或 morph 组件留给形态通道去读。新身体由常规的 roster/root-anim 通道服务。

`MoveErraticallyBehavior`（#213 组件清单里唯一的行为）在 `decompiled/MoveErraticallyBehavior.cs`
里只有 `PathInterval`/`PointReachedPauseTime`/`StayOnScreen` 这类配置字段，无状态机，
不可能是漏登记的适配器。

## 边界（不夸大）

- 本结论来自静态阅读：`src/EtgMultiplayerEnemyForm.cs` 的适配器表与反射字段、
  #213 票面自己列出的原生组件清单。**没有**重新开原生窗。
- 之前 `native-371n` / `transmog213-r2` 两轮原生窗的读数（`adapter=none state=-1`，
  `shader`/`tint`/`hp` 全程恒定）与本结论一致，但它们是**支持性**证据，不是本条的唯一依据。
- 本结论**不**声称 Chicken/Snake 的战斗/受击/死亡表现全部已验收——本票只承接「形态与重生时序」
  这一层；头盔脱落与碎片属 #370 的 #205/#212，已在那边单独处理。

## 未使用 WINDOW

纯静态阅读加既有窗口读数，没有跨序号/跨时间窗口配对。
