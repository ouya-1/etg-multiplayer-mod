# 客机 boss 血条永不点亮：根因与修复（2026-11-08）

## 用户报告

「客机看不到 boss 血条，可以看到 boss 弹幕」。

## 定位过程与决定性读数（w9）

```
A  BOSS-BAR-HOST id=0 ui=1 active=1 engaged=1 bar=MainBar hp=930.0/1200.0
B  BOSS-BAR rebuild visible=1 reg=1 skipNoFlag=1936 hp=1200.0/1200.0 alive=1 active=0/0/0
```

主机：血条亮（`active=1`），boss 挨打（`engaged=1`），血量在掉（1200→930）。
客机：注册成功（`reg=1`）、haver 健康（`hp=1200/1200 alive=1`）、
**但 `active=0/0/0` 恒不点亮**。

已排除的候选（都有读数）：主 boss 没配血条（`bar=MainBar`）、
血条位没发/没收到（两端 `flags` bit1 均正常）、客机没注册（`reg=1`）、
replica 没有 `HealthHaver`（`skipNoHealth=0`）。

## 根因：产品每帧清空了原生的 `m_healthHavers`

原生 `GameUIBossHealthController` 的三段事实：

```csharp
// :101-120 LateUpdate —— 只有列表非空才推进
if (m_healthHavers.Count > 0)
    for (int i = 0; i < m_healthHavers.Count; i++)
        if ((bool)m_healthHavers[i])
            UpdateBossHealth(barSprites[i], ...);
else if (m_barsActive[0] && m_cachedPercentHealths[0] > 0f)
    UpdateBossHealth(barSprites[0], 0f);

// :297-315 UpdateBossHealth —— 只有 percent > 0 才点亮
else if (!m_barsActive[index]) TriggerBossHealth(barSprite, percent);

// :356-372 TriggerBossHealth —— 唯一置 m_barsActive 的地方
if (!m_barsActive[index]) { m_barsActive[index] = true; ... }

// :193-222 RegisterBossHealthHaver —— 只 Add，不点亮
if (!m_healthHavers.Contains(healthHaver)) { m_healthHavers.Add(healthHaver); ... }

// :266-277 DisableBossHealth —— 最后一句清空列表
m_healthHavers.Clear();
```

而产品在 `UpdateClientBossBars`（`src/EtgMultiplayerBosses.cs`）里，
`visible` 一旦变空就落到 `else` 分支调 `ClearBossBars()` → `DisableBossHealth()`
→ `m_healthHavers.Clear()`。

客机 `skipNoFlag=1936` 说明大部分帧 `visible` 本来就是空的，
于是**反复清空**：刚注册进去的 haver 下一帧就被清掉，
原生 `LateUpdate` 永远走 `else` 分支（而 `else` 分支还要 `m_barsActive[0]`，
它从未被点亮过），血条因此**永远亮不起来**。

这与同步无关：两端血量、flags、注册全部正常。

## 修复（`9384e06b`）

`UpdateClientBossBars` 不再调 `ClearBossBars()`，改为：

- 只对**不再可见**的 haver 逐条调原生 `DeregisterBossHealthHaver`；
- 仍然可见的 haver 保留在原生列表里，让 `LateUpdate` 继续推进点亮与掉血动画。

`ClearBossBars()` 保留给换层/结束路径（`ClearBossState`），那里清空是应当的。

## 验证

窗口 `build/native-621-robot-w10`。判据：
客机 `BOSS-BAR ... active=1/0/0`（至少 `bossController` 点亮），
且后续血量随主机下降。

## 边界

- 本修复只解决「客机血条不出现」；**不**涉及血条名称/位置/多段血条的视觉细节。
- 弹幕能看到与血条无关：弹幕走 0x77 / PAST-SCENE，血条走 `GameUIBossHealthController`。
- 离线编译通过不等于原生验收，以 w10 读数为准。
