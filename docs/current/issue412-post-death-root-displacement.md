# #412 死后根位移：现状、可行改法与停止点（2026-11-03）

关联 [#412](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/412)。
票面来源：#369 rootpose 同 seq 边界观察时发现的独立缺陷，当时未修。

## 票面事实（已独立核验，本轮未复跑）

- 412 对同 `sampleSeq` 严格配对（非时间窗口），410 对逐轴差 ≤ 1/32；客机 seq 0..411 连续无漏号
  ⇒ **不是丢包**。
- 死亡后主机根位移 5.3355 单位（死前样本起算 5.648），客机 0（8 样本逐位相同），终点残差 5.669。
- 客机副本 `Velocity=0`、`ForceAlwaysUpdate=false`。

## 产品侧为什么是零位移

两条独立的代码路径：

1. **主机侧停止发送。** `BroadcastEnemySnap` 遍历 `enemyStates`，`healthHaver.IsDead` 为真时
   走死亡分支：`removeIds.Add(kv.Key)` 后 `continue`（`src/EtgMultiplayerMod.cs:3626-3639`）。
   这一具当帧就从 `enemyStates` 摘除，之后的 0x10 里再也没有它的位置。
2. **客机侧主动清零。** 副本的刚体被 `body.Velocity = Vector2.zero` 且
   `ForceAlwaysUpdate = false`（`src/EtgMultiplayerMod.cs:4303-4308`），位置只由网络插值写。

而主机上尸体仍在动，因为 `AIActor.Update` 在 `IsDead` 时**照旧**写刚体速度：

```csharp
if (base.healthHaver.IsDead)
{
    base.specRigidbody.Velocity = ((!PreventDeathKnockback) ? m_knockbackVelocity : Vector2.zero);
    return;
}
```

（`decompiled/AIActor.cs:1232-1236`）。`m_knockbackVelocity` 由 `KnockbackDoer` 继续衰减写入，
所以尸体沿击退方向滑行数单位。

## 为什么不能"加一个死后位置记录"了事

票面明确：**协议 151 已发行，不为单条缺口升版**；#369 票面也规定根 0x10 不计。
所以任何"加字段 / 加报文 / 改记录长度"的做法都越界。

## 可行的、不升版的做法

`MsgEnemySnap`（0x10）的记录里**已经有** `x i16(1/16)` / `y i16(1/16)`（`src/EtgMultiplayerMod.cs:68-70`）
和 `seq`，而且它的判长来自 `WireProtocol.Revision` 的既成事实 —— 复用它不改变任何既有字节语义。

缺的只是**主机愿不愿意继续发**。最小改动是：死亡实体在 `enemyStates` 保留一段有限的
"尸体宽限"（与客机 `corpseGraces` 对称），期间照常进 `alive` 列表但不带 `hittable`/`visible`
以外的语义变化，让 0x10 继续携带尸体的真实位置。

但这条路本轮**没有实施**，原因是它要同时改三处且每一处都需要独立验收：

- `BroadcastEnemySnap` 的 `dead` 分支（保留 vs 摘除的时机）；
- 客机 `ApplyEnemySnap` 对"已收到死亡终端的 id"的态度（现在是丢弃所有后续帧）；
- 客机的 `ForceAlwaysUpdate=false` 决策（继续发位置之后必须允许刚体跟随）。

而且它与 #369（rootpose 同 seq 配对）共用同一批样本窗口：改完必须在同一个窗口里
同时证明"死后位置收敛"和"同 seq 根姿态仍然逐位一致"，否则会把一个已验收的判据弄坏。

## 本轮结论

- **未修**。产品代码一行未动。
- 状态保持 `open`。票面进度不变。
- 下一步需要一个专门的窗口：主机保留尸体快照 + 客机接受死后帧，两端在同一批样本上
  同时量 `死后位置残差` 与 `同 seq 根姿态差`。这不是"理论上更稳"，是有原生读数支撑的真实缺口
  （客机 0 vs 主机 5.3355），但改动面跨三处、验收面跨两票，不能顺手做。
