# w25：修复后客机 Past view 异常归零（前后对照）

## 对照设置

| | w24（修复前） | w25（修复后） |
|---|---|---|
| 候选 | `issue4-20261108-091755932-58bd5274` | `issue4-20261108-100102102-991faa6a` |
| `baseline.head` | `85ccb9f7` | `c106f27d`（含 `40931263` 修复） |
| 场景 | `fs_pilot` | `fs_pilot` |

## 决定性读数

客机（B 端）`player.log`：

| 指标 | w24 | w25 |
|---|---|---|
| `PastSceneVisual.Apply` 异常 | **90,555** | **0** |
| `GameObject.set_layer` NRE | **89,177** | **0** |
| `PastSceneCapture.ApplyMaterial` NRE | **1,373** | **0** |
| `PastSceneVisual.Describe` NRE | **189** | **0** |
| `PAST-VIEW-DIAG` 行 | 1 | 0（诊断已删） |

## 排除「异常为 0 是因为没跑到」

两窗的 `PAST-SCENE` 计数模式**几乎逐行一致**，说明数据通道负载相同：

```
w24  B: rx=1 → 518 → 1209 → 1896   views=1 → 20 → 20 → 20
w25  B: rx=1 → 2139 → 4512 → 6704  views=1 → 20 → 20 → 24
```

并且客机确实进入了场景：

```
10:02:xx BOSS-FIXTURE READY native Past scene ready seconds=3.6
10:02:xx BOSS-FIXTURE past observer start observer=bound room=Pilot_End_Room
10:02:xx BOSS-FIXTURE SNAPSHOT role=B reason=sample-phase:intro-start
```

帧在持续被接收和接受（`rx` 单调增长、`views` 建立），**却不再抛任何异常**。
这正是修复要达成的状态：view 被销毁后重建，而不是对着死对象反复失败。

## 这证明什么、不证明什么

**证明**：`IsAlive()` 重建路径在真实的客机换层时序下生效，
`PastSceneVisual.Apply` 不再逐帧抛异常。这是本条修复的直接目标。

**尚未证明**（要等 combat 阶段的像素读数）：

- 客机画面是否真的出现了巨舰与星空（w19/w22 的像素缺口是否闭合）
- `ApplyPastSceneView()` 第一次真正执行后，相机/Pixelator 表现是否正常
  （该函数在修复前从未跑过，它的运行时行为没有任何历史读数）
- 死亡演出、胜利页在客机侧是否完整

## 与 #619 第 3 项的关系

第 3 项是「真实双端正常 Past 全段表现和结局成立」。
本窗的异常归零是**必要条件**，不是充分条件——画面像素与全段时序仍要看 combat/death/done 三个阶段。

在拿到像素对比之前，第 3 项不勾。
