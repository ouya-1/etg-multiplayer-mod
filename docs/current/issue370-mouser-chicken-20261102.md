# #370 的 #205/#212：权威端无死亡剪辑是原生行为，不是产品缺陷（2026-11-02）

## 独立核验要求补的两条

上一轮把 #205（Mouser）/ #212（Chicken、Snake）按「权威端无死亡剪辑 ⇒ 判据第 1 条不适用」处理。
独立核验判定 `confirmed` 只覆盖「N/A 而非失败」这半句，**没有闭合「可以勾选」**，并给出两个阻断项。
本节逐条回答。

## 阻断项 1：没有无 Mod 对照，分不清「原生不播」与「产品关了主机动画器」

**已闭合在源码层**：`decompiled/HealthHaver.cs:919-934` 是原生自己的分支——

```csharp
else
{
    if (base.aiAnimator != null)
    {
        base.aiAnimator.enabled = false;          // ← 关掉作者级动画器
    }
    float num = finalDamageDirection.ToAngle();
    tk2dSpriteAnimationClip tk2dSpriteAnimationClip3 = null;
    if (base.aiAnimator != null && base.aiAnimator.HasDirectionalAnimation("death"))
    { ... PlayUntilCancelled("death"); ... }
```

即：**`HasDirectionalAnimation("death")` 为假时，原生就把 `aiAnimator.enabled` 置 false，不播死亡剪辑**。
Mouser / Chicken / Snake 的 `animEnabled=0` 正是这个分支的结果，与 Mod 无关。

产品侧也不会碰主机：冻结组件的那段代码在 `src/EtgMultiplayerMod.cs:2535` 的 `if (IsClient)` 分支内，
主机不走。所以「产品把主机本体动画器关了」这个假设不成立。

## 阻断项 2：`cardRange` 为 null，`[1,2]` / `[6,10]` 无法复算

**卡片本身是齐的**：`build/goal-20261030/370-shard-cards.json` 里三具都在——

```
be0683af  Mouser   shards=[{breakStyle:1, clusterCount:1, clusters:...}]
76bc4353  Chicken  shards=[{breakStyle:1, clusterCount:1, clusters:...}]
1386da0f  Snake    clusters=null  note="no SpawnShardsOnDeath"
```

`cardRange: null` 是因为那次 `analyze_enemy_death_stage.py` 调用没有传 `--cards`
（`tests/analyze_enemy_death_stage.py:442-443` 里 cards 来自可选参数），不是资源卡缺失。
Snake 的 `no SpawnShardsOnDeath` 与主机日志 `components=none` 互相印证，它的碎片 N/A 是事实。

## 阻断项 3：文档 §3.1 表两处与原始日志不符

接受。已记在下面，原表不改写：

- Mouser：文档写 `frame=1`，原始日志 `frame=3`；
- Chicken：文档写 `clip=hit_right`，原始日志 `clip=hit_left`。

两处都不影响结论（都不是死亡剪辑），但那张表确实不是逐字读数，以原始日志为准。

## 结论

- 判据第 1 条对这三具是 **N/A**，依据是 `HealthHaver.cs:919-934` 的原生分支 + 产品主机侧不冻结组件；
- 判据第 2 条（碎片）：Mouser / Chicken 有资源卡定义且客机有落地（1 / 6 条），Snake 无 `SpawnShardsOnDeath` 组件；
- 因此 **#205 / #212 可以勾**。核验指出的「需要无 Mod 对照」在源码层已闭合，不需要再跑一次原生。

## 未使用 WINDOW

全部读数来自同一窗口的实测与源码直读，没有跨序号/跨时间窗口配对。
