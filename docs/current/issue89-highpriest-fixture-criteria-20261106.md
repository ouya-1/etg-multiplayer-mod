# #89 大祭司 HighPriest：两处夹具判据缺陷修好，三周期 PASS_OFFLINE（2026-11-06）

关联 [#89](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/89)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)、
[#119](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/119)。

## 一、起点：三周期全红，但只红在同一条

窗口 `j89-native-20261106`（候选 `bf9c438e` 的 DLL，3 周期 × 90 s）：

```
status=FAIL_NATIVE  checks=81  failed=6
  FAIL_NATIVE(death-clear) cycle=1 death=6958 roomCleared=-1
  FAIL_NATIVE(death-clear) cycle=2 death=7047 roomCleared=-1
  FAIL_NATIVE(death-clear) cycle=3 death=7025 roomCleared=-1
```

81 项里只有 6 条，且全部是同一条判据在两端的重复。

## 二、缺陷一：清房判据把「死掉的 Boss 还挂在表里」当成「房间没清」

驱动原来这样判断房间清空：

```csharp
int enemies = room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.All);
bossPresentationHighpriestActiveEnemiesAfterDeath = enemies;
if (bossPresentationHighpriestRoomClearedFrame < 0 && enemies == 0) { ... }
```

`All` 是**未过滤**的原始计数。`decompiled/Dungeonator/RoomHandler.cs:3967-3978`：

```csharp
if (type == ActiveEnemyType.RoomClear)
    return activeEnemies.Count((AIActor a) => !a.IgnoreForRoomClear);
return activeEnemies.Count;          // All：不过滤
```

Boss 死亡后仍留在 `activeEnemies` 列表里，于是 `enemies` 恒为 1、`roomClearedFrame` 恒为 -1。

共享夹具里早有同一个修法：

```csharp
// tests/RealPlayBossPresentationFixture.cs:1295-1313
// Native RoomClear filters IgnoreForRoomClear. FloatingEye deliberately stays alive
// ... All would misclassify that correct native state as a blocked room.
private bool BossFixtureRoomCleared(RoomHandler room)
{
    List<AIActor> left = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
    ...
    if (enemy != null && enemy.healthHaver != null && enemy.healthHaver.IsAlive) return false;
    return true;
}
```

**改法**：驱动直接复用 `BossFixtureRoomCleared(room)`，并把计数换成 `RoomClear`。

### 归因更正（核验后修，2026-11-06）

我最初把修复效果归因给「从 `All` 换成 `RoomClear` 的过滤」。**那是错的**：
修后三周期的 `activeEnemiesAfterDeath` **仍然是 1**，说明 `RoomClear` 过滤没有把那只
排除掉——HighPriest 的 `IgnoreForRoomClear` 不是 true。

真正让它变成「已清」的是共享 helper 里的**另一件事**：它不只看数量，而是逐具检查
`healthHaver.IsAlive`，把已经死掉的那一只跳过。

所以这条缺陷的准确描述是：**旧判据用「列表长度是否为 0」代替「是否还有活着的敌人」**，
而 Boss 死后它的 `AIActor` 仍留在列表里。换成 `RoomClear` 本身并不能解决这个问题，
起作用的是 `IsAlive` 过滤。


## 三、缺陷二：把「原生不适用」记成了「未观测」

修完第一条后窗口变成：

```
status=INVALID  checks=81  failed=0
  INVALID(incomplete-unobserved) cycle=1/2/3 unobserved=[
    'screenVisible: Mergo readiness gate advanced across the authored health threshold
     -- product:mergo-has-no-health-thresholds']
```

`failed=0` 说明所有实判据都过了，剩下这条是驱动自己发的 `unobserved`。
但 `HealthThresholds` 为空**不是缺证**：

- `decompiled/BasicAttackBehavior.cs:84-91`：`public float[] HealthThresholds = new float[0];`
  ——默认值就是空数组，还有 `ShowHealthThresholds` 控制它在 Inspector 里露不露；
- `decompiled/HighPriestMergoBehavior.cs` 根本没有这个字段。

而 `tests/analyze_highpriest.py:check_health_gate` 对空阈值是**直接 return（跳过）**：

```python
thresholds = mergo.get("healthThresholds") or []
if not thresholds or gate_unreached(receipt):
    return
```

**两处口径本来就矛盾**：分析器认为「空 = 不适用」，驱动认为「空 = 未观测」，
后者把整窗拖成 `INVALID`。按分析器口径统一：空阈值不发 `unobserved`、也不发 `check`。

（`mergo-gate-not-reached` 那一条 `unobserved` 保留——它是真实的覆盖缺口，不是不适用。）

## 四、修后三周期实跑（窗口 `j89-native3-20261106`）

```
status=PASS_OFFLINE   checks=81   failed=0   incomplete=0
wrapper status=NATIVE_OBSERVED_REVIEW_REQUIRED
```

三条跨端判据逐周期成立：

| 周期 | A `deathFrame` | A `roomClearedFrame` | B `replica.seen` | B `darkSeen` | B `darkCleared` |
|---|---:|---:|---|---|---|
| 1 | 7013 | 7013 | True | True | True |
| 2 | 6936 | 6936 | True | True | True |
| 3 | 6929 | 6929 | True | True | True |

`roomClearedFrame == deathFrame` 是**判据选择的直接结果**，不是原生事实：
`BossFixtureRoomCleared` 只要「列表里没有活着的敌人」就返回 true，所以 Boss 一死那一刻
就成立。而同一个收据里的 `clearObservedFrame` 是 **8266 / 8189 / 8182**，比死亡晚约
1250 帧——那才是原生把房间真正走完清房流程的时刻（`HIGHPRIEST-CLEAR darkness restored`）。

**这条要说清楚**：本轮修的是「判据永远为 -1」这个缺陷（它让整条判据无论如何都不成立），
修完之后 `roomClearedFrame` 反映的是「最后一个参与清房的敌人死亡帧」。
如果票面要的是「原生清房流程完成帧」，那就该用 `clearObservedFrame`，本轮的改动不回答
那个问题。两者都记录在收据里，由判据作者选。

## 五、边界

- **本轮产品源码一行未改**，两处改动都在夹具（`tests/RealPlayBossPresentationHighpriest.cs`）。
- `PASS_OFFLINE` 是分析器对**收据本身**的复算结论，不等于产品验收。wrapper 的
  `NATIVE_OBSERVED_REVIEW_REQUIRED` 就是这个意思。
- 没有像素验收；没有证明客机屏幕上画出来的高祭司与主机逐像素一致。
- 票面的 `UNCOVERED(challenge-variant #119)` 不因本窗消失——挑战变体没跑。
- 三周期都是 Motion 档，负载档未跑。
