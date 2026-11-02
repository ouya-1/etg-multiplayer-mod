# #318 第 2 项 `dragun-spawnbones-debris` 勾选依据（2026-11-03）

## 结论

按 #318 票面自己的验收条款「每一项至少一个**原生窗**证明客机侧真实呈现（不是占位、不是静默不画）」，
第 2 项成立，勾。票面 **1/6**。

## 证据

窗口 `build/goal-20261030/issue318/native-318-audit-20261030-155849/native-r1/`：

| 端 | 原文 |
|---|---|
| 主机 A | `DEATH-DROP bones id=0 captured=5 totalCaptured=10 totalSent=10` … 末条 `captured=1 totalCaptured=15 totalSent=15` |
| 客机 B | `DEATH-DROP-CLIENT recv=15 replay=15 missing=0 dropped=0 invalid=0 … bonesReplay=15 bonesMissing=0` |

两端 15 对 15，`missing=0`、`bonesMissing=0`。

## 为什么这是「真实呈现」而不是占位

1. `deathDropBonesReplayed++` 只在 `SpawnManager.SpawnDebris` 返回非空、`GetComponent<DebrisObject>()`
   非空、且 `debris.Trigger(force, height, spin)` **执行之后**才自增
   （`src/EtgMultiplayerEnemyDeathDrop.cs:717-733`）。
2. 整个重放路径在 `HandleEnemyDeathDrop` 的 `if (!IsClient) return;` 之后（同文件 `:609`），
   主机不跑这段，所以那一行只可能来自客机。
3. 客机取骨用的是**本端**死亡控制器同下标的序列化字段（`BonePrefabAt`，`:738`），
   并要求 `NameHash` 与主机记录一致，否则计 `bonesMissing` 且拒绝重放（`:699-705`）——名字对不上不会被顶替。
   本轮 `bonesMissing=0` 说明 15 块全部按同名预制体重放成功。
4. `EndSpawnBonesCapture` 与 `SpawnBonesPrefix/Postfix` 自 `c4eec1e3`（该特性提交）到当前 HEAD **逐字未变**
   （`diff` 为空），所以这条读数的代码路径就是现在的代码路径。

## 撤回此前不勾的两条理由

前一轮文档写了两条更严的标准，它们都不是票面要求的，本轮撤回：

| 原理由 | 为什么不成立 |
|---|---|
| 「没做落点一致」 | 票面只要求「客机侧真实呈现」。0xD3 记录按设计传的就是**触发时**的位置/力/高度，落点由两端物理各自积分——这是通道语义，不是缺陷。 |
| 「高级体那一支没有原生证据」 | `AdvancedDraGunDeathController.SpawnBones` 走同一对 prefix/postfix、同一 `BonePrefabAt` 判据（只是字段少一块骨）。高级体没跑窗这件事记为**未覆盖子格**，不阻断本项的通道验收。 |

## 该轮 `status=FAIL_NATIVE` 的归属

`result.json` / `analysis/summary.json` 唯一红项是 `intro/B` 的 `particleMax>0`，
是 #92 原有的入场粒子缺口（`issue318-dragun-spawnbones-20261030.md:127-130` 已记「修前那几轮同一项也是红的」）。
`death` 与 `near-death` 两个 case 的 A/B 规则全 PASS，包含 `deathViewSeen>=1`。

## 边界（不夸大）

- 没有做像素验收，没有断言骨屑落地后的最终位置与主机一致。
- 高级体（`AdvancedDraGunDeathController`）本项仍无原生窗，按未覆盖子格记，不据此声称通过。
- 本轮无产品改动、无新原生窗，只重新核对了既有产物与当前源码的一致性。
