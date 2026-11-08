# 客机 boss 血条不显示：定位到原生激活条件（2026-11-08）

## 现象

用户 2026-11-08 报：「客机看不到 boss 血条，可以看到 boss 弹幕」。

## 已排除的

| 候选 | 读数 | 结论 |
|---|---|---|
| 主 boss 没配血条 | 主机 `BOSS-SEND-SET id=0:bar=MainBar guid=880bbe4c… boss=最后的人类` | **有**配；200 条 `bar=None` 都是普通敌人 |
| 血条位没发/没收到 | 主机 `BOSS-ANIM flags=6`（bit1=1）161 次；客机 `flags=70`（bit1=1）171 次 | 发了也收到了 |
| 客机没注册 | w8 `BOSS-BAR rebuild visible=1 reg=1` | **注册成功了** |
| replica 没有 HealthHaver | w8 `skipNoHealth=0` | 有 |

## 定位到的环节

`BOSS-BAR rebuild visible=1 ui=ok active=0/0/0 reg=1 dereg=0 clear=3`
——注册成功、`reg=1`，但三个 `bossController` 的 `IsActive` **全是 0**。

原生 `GameUIBossHealthController`（`decompiled/GameUIBossHealthController.cs`）：

```csharp
// :297-315 UpdateBossHealth
if (percent <= 0f)
{
    if (!m_barsActive[index])
    {
        Debug.LogError("uh... activating a boss health bar at 0 health. this seems dumb");
        return;                       // ← 永远不激活
    }
    ...
}
else if (!m_barsActive[index])
{
    TriggerBossHealth(barSprite, percent);   // ← 只有 percent > 0 才点亮
}

// :356-372 TriggerBossHealth
if (!m_barsActive[index]) { m_barsActive[index] = true; ... }
```

`IsActive => m_barsActive[0]`（`:61`）。
`RegisterBossHealthHaver`（`:193-222`）**只登记 haver，不置 `m_barsActive`**
（新建槽位时显式写 `false`）。

所以「注册成功 + IsActive 恒 0」只有一个解释：
**客机这具 replica 的 `GetCurrentHealth() / GetMaxHealth()` 在某段时间里 ≤ 0**，
原生每帧走进 `0 health` 分支直接 return，血条永不点亮。

## 还需要的一步读数

w8 那次窗口用的是**加血量读数之前**的 DLL，所以 `BOSS-BAR` 行里没有 `hp=`。
已在 `src/EtgMultiplayerBosses.cs` 的 `LogBossBarDiag` 补上
`hp=<current>/<max> alive=<0|1>`（读 `bossBarHealth` 里那一具的真实值），
下一轮窗口即可判定是「血量为 0」还是另有原因。

## 另一个旁证：`skipNoFlag=3098`

同一次窗口里客机有 3098 帧 `(flags & 2) == 0`（主机没发血条位）。
主机侧的 `flags` 里 bit1 的条件是
`ui != null && ui.IsActive && actor.HasBeenEngaged`（`src/EtgMultiplayerBosses.cs:461`），
**读的是主机自己的 UI 是否激活**。所以客机与主机在这件事上是同一条判据的两端：
主机 UI 没亮 ⇒ 不发 bit1 ⇒ 客机也不亮。下一轮要同时读主机的 `IsActive`。

## 边界

- 本条**尚未定案**，缺 `hp=` 读数。
- 弹幕能看到与血条无关：弹幕走 0x77/PAST-SCENE，血条走 `GameUIBossHealthController`。
