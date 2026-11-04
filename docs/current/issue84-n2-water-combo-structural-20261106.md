# #84 N2「水面组合」：原版结构上不可能同时发生（2026-11-06）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N2 行剩下那半：「水面组合及退场未终验」。

上一轮（`issue84-n2-spin-n5-muzzle-20261106.md`）驱动起了原版 `SpinAttackBehavior`，
但记下的边界是「水下册 2831–3301 结束、转圈跑 3438–3724，两者时序不重叠」。
当时把它记为「组合还没测到」。这一轮去查**这个组合在原版是否存在**。

## 结论：不存在，是结构决定的

`decompiled/BehaviorSpeculator.cs:637-661` 的 `UpdateBehaviors`：

```csharp
private void UpdateBehaviors(bool isTick, bool onGlobalCooldown)
{
    if (m_activeContinuousBehavior != null && m_classSpecificContinuousBehavior.Count > 1)
        BraveUtility.Log("Trying to activate a class specific continuous behavior at the same time"
            + " as a global continuous behavior; this isn't supported.", ...);
    if (m_activeContinuousBehavior != null)
    {
        ... m_activeContinuousBehavior.ContinuousUpdate() ...
    }
    else if (UpdateBehaviorClass(OverrideBehaviors, ...) != SkipAllRemainingBehaviors
          && UpdateBehaviorClass(TargetBehaviors, ...) != SkipAllRemainingBehaviors
          && (PreventMovement || UpdateBehaviorClass(MovementBehaviors, ...) != SkipAllRemainingBehaviors)
          && (!(m_attackCooldownTimer <= 0f) || UpdateBehaviorClass(AttackBehaviors, ...) != SkipAllRemainingBehaviors)
          && UpdateBehaviorClass(OtherBehaviors, ...) != SkipAllRemainingBehaviors)
    { }
}
```

**注意那个 `else if`**：只要 `m_activeContinuousBehavior != null`，
整条 `UpdateBehaviorClass(...)` 链——包括 `AttackBehaviors`——**一次都不求值**。
也就是说：一个全局连续行为在跑的时候，别的攻击行为连 `Update()` 的机会都没有。

而这两个行为抢的正是**同一个全局槽**：

| 行为 | `Update()` 返回 | 位置 |
|---|---|---|
| `MeduziUnderwaterBehavior` | `BehaviorResult.RunContinuous` | `MeduziUnderwaterBehavior.cs:146` |
| `SpinAttackBehavior` | `BehaviorResult.RunContinuous` | `SpinAttackBehavior.cs:76` |

两者都是 `RunContinuous`（**不是** `RunContinuousInClass`），所以在
`UpdateBehaviorClass` 里都走 `m_activeContinuousBehavior = behaviorBase2`（`:693`）这一支。
同一个槽只能装一个。

它是 `private` 且全文件只有一个调用点（`:353`），没有第二条并行通路。

### 另一层证据：时间尺度本来就对不上

`MeduziUnderwaterBehavior.ContinuousUpdate` 的 `Gone` 段是
`GoneTime` 1.5 / 3.0 / 5.6 秒（prefab 直读），转圈是三个剪辑顺序播完（本窗 287 帧 ≈ 4.8 s）。
两者都远超一帧，不可能靠「同一帧内先后」叠上。

## 这一格怎么判

票面原文是「水面组合及退场未终验」。按上面两条：

- **「水面组合」在原版结构上不存在** ⇒ 这一半判**不适用**，
  和 N4 死亡灯光、N1 入场显隐、N2 透明材质是同一类结论：
  不是「没测到」，是「原版不会发生，因此没有要同步的东西」。
- 上一轮把「时序不重叠」写成「还没测到」，那个措辞在**观察层面**没错，
  但它把「结构上不可能」误当成了「偶然而已」。这一轮改的是**归因**，不是读数。

## 独立核验

核验代理在预算内确认了结构本身（`if/else if` 在 `:643-656`），随后停下来去查
「`UpdateBehaviorClass(AttackBehaviors,…)` 是否还有别的不受该 `else` 约束的调用点」。
这一问我在编排侧直接查了：**全文件 `UpdateBehaviorClass` 只有两处**——
定义（`:659`）与上面那个 `else if`（`:654`）里的调用。没有第二条通路。

两个 `RunContinuous` 也确实都在各自的 `Update()` 体内
（`MeduziUnderwaterBehavior.cs:128-146`、`SpinAttackBehavior.cs:63-77`）。

## 边界

- 判的是**这两个具体行为**（Meduzi 的水下与转圈）不能并存。
  别的 boss 用 `RunContinuousInClass` 的组合行为不在此列——那种才有按类别并行的可能。
- 不判「水下与**射击**（非连续行为）能否同时」：射击走的是 `Update()` 里的
  `RunContinuous`/`Continue`，与水下同属类别链，本轮没有为此单独取证。
- 「退场」那半不在本格（归 N5 的血条/出口/环境/周期几格，均已有实测）。
- 本轮**只读反编译源码**，没跑窗口、没改夹具、**产品源码一行未动**。
