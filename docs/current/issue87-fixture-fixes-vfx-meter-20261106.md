# #87 Mine Flayer：三处夹具判据缺陷 + 具名 VFX 池首次量具（2026-11-06）

关联 [#87](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/87)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

按 `docs/current/boss-applicability-survey-20261106.md` 的排序，先做 #87
（适用格最少）。本轮**不开新格验收**，修掉三处挡住适用格的判据缺陷，
并补上「粒子/材质」格此前完全缺失的量具。

## 一、`correctBellHit` 永远读到 false（判据缺陷，非产品）

窗口 `native87base2` 报 `FAILED bellSelected: correctBellHit=False`。读源码：

```csharp
// decompiled/MineFlayerShellGameBehavior.cs:259-263
private void OnMyBellDeath(Vector2 obj)
{
    if (State != ShellGameState.Reappear)
    {
        m_correctBellHit = true;
        State = ShellGameState.Reappear;     // ← 立刻切状态
    }
}
```

而 `BeginState(Reappear)` 的 `:210-211` 是：

```csharp
m_spawnedActors.Clear();
m_correctBellHit = false;                // ← 立刻复位
```

`State` 的 setter（`:84-86`）同步调 `EndState`/`BeginState`。所以
`m_correctBellHit = true` 与 `= false` 在**同一次调用栈**里先后发生，
中间只隔几行。

夹具原先的读法（`tests/RealPlayBossPresentationMineflayer.cs:449-451`）是
「第一次看到 Reappear 的那一帧读」——那时 `BeginState` 早已把它清回 false。
**这个 true 在 Reappear 里根本不可观测。**

**这不是产品缺陷**：原版自己的状态机就是这个顺序，客机不跑这套 AI。

修法：在 `MineflayerKillSelectedBell` 的 `ApplyDamage` **调用点当场读**。
`HealthHaver.Die` 同步触发 `OnPreDeath`（`decompiled/HealthHaver.cs:864-867`），
所以这一行返回时 true 还在。

## 二、`isFirstFrame` 吞掉了提前击杀那一枪（判据缺陷）

修好读法后仍是 false。窗口 `native87fix1` 给出：
`earlyKillFrame=7503` **正好等于**该铃铛的 `firstFrame`，而 `deadFrame=8405`
（Reappear 全体击杀）——说明那一枪**没生效**。

```csharp
// decompiled/HealthHaver.cs:212
private bool isFirstFrame = true;        // 在 :442 才置 false
// :608
if (PreventAllDamage || ... || isFirstFrame) return;
```

铃铛在 `BeginState(Gone)` 里 Spawn（`MineFlayerShellGameBehavior.cs:296-305`），
同一帧 `bellsFrame` 就被置位。若这一帧 `ApplyDamage`，伤害被 `isFirstFrame` 吞掉。

修法：`MineflayerEarlyKillWindow` 增加 `Time.frameCount > round.bellsFrame`。
改后 `native87fix2` 的 `bellSelected` 组全过。

## 三、出生位置快照 ≠ 位置同步（判据量错了对象）

`FAILED bellsCreate: client bell spawn positions match the authority: badIds=[1,2,3,4,5,7,8]`
——差 0.531，卡在 `SPAWN_TOL=0.5` 外。

看两端 pose 轨迹（`native87fix2`，id 1）：

```
A  (5248) 31.09375, 45.875      → 恒定
B  (3014) 31.62500, 46.000
B  (3018) 31.39293, 45.94198
B  (3020) 31.16045, 45.88386    → 已收敛到 A 附近
```

产品的副本位置是**插值**过去的：`enemyStates` 的 `history` 先塞一条权威 spawn
样本（`src/EtgMultiplayerMod.cs:2810-2812`），后续 pose 才推进。
所以「建副本那一刻的 transform.position」本来就不是权威点。

改成判**稳态**：每端取末 8 个 pose 的中位。结果 9/9 全过，
最大差 0.176（id 9 差 0.000）。

变异验证：把 B 端 id 1 的末 8 个 pose 平移 3.0 →
`FAIL_NATIVE badIds=[1] measured=9`。判据能红。

另记：第二轮 9 只铃铛两端各只有 1–4 个 pose（窗口在它们刚生成时结束）。
这记 UNOBSERVED 不记失败，由「至少一轮被测过」兜住。

## 四、具名 VFX 池：首次量具（粒子/材质格）

普查把 #87 的「粒子/材质」判为适用，依据是 prefab 直读的三个 `eventVfx`：

```
mine_flayer_shoot_attack      → eventVfx=shoot
mine_flayer_bong_attack       → eventVfx=bong
mine_flayer_mine_attack_out   → eventVfx=poof
```

而这些由 `tk2dSpriteAnimator.cs:963-969` 的 `aiAnimator.PlayVfx(eventVfx)` 消费。

**关键结构事实**：产品的通用具名 VFX 通道**明确跳过 Boss**——

```csharp
// src/EtgMultiplayerEnemyVfx.cs:386
if (owner.healthHaver != null && owner.healthHaver.HasHealthBar) { skip = "boss"; return -1; }
```

Mine Flayer 是 Boss，所以它这三个池不在通用通道里。产品对它的专用支持只有拖尾
（`src/EtgMultiplayerMineFlayerTrailResources.cs:8` 那个 GUID）。

新增只读采样器 `MineflayerObserveNamedVfx`：逐帧数 `AIAnimator.OtherVFX` 里三个具名池的
`activeInHierarchy` 对象，发布 `namedVfx.pools`（`samples`/`plays`/`stops`/`maxLive`/`firstLiveFrame`）。

窗口 `native87vfx1`（`PASS_NATIVE 57/0/0`）读数：

```
A  poolCount=3   poof/bong/shoot 各 samples=4118  plays=0  maxLive=0
B  poolCount=3   poof/bong/shoot 各 samples=4119  plays=0  maxLive=0
```

**`plays=0` 两端都是，这一窗不能证明任何一方有/没有** —— 夹具只驱动
`MineFlayerShellGameBehavior`，从不播 `bong`/`shoot`/`spin` 剪辑，
`eventVfx` 一次都没触发。这是**样本未到**，不是量具失效（4118 次采样说明量具在跑）。

要触发它必须驱动 `ShootBehavior`（prefab 直读）：

| NickName | 类型 | 关键字段 |
|---|---|---|
| Sound Waves | ShootBehavior | `FireAnimation=twirl` |
| Spiral Bong | ShootBehavior | `TellAnimation=bong` |
| Mines (Circle) | ShootBehavior | `FireAnimation=spin` |
| Mines (Seeking) | ShootBehavior | `FireAnimation=spin` |
| Shoot | ShootBehavior | `TellAnimation=shoot` |

**这一格本轮未闭合**：量具就位，驱动未做。

## 五、结论

| 项 | 状态 |
|---|---|
| `correctBellHit` 判据 | 修好（两处：读法 + `isFirstFrame`） |
| 位置同步判据 | 改为稳态判据，9/9 通过，变异能红 |
| 具名 VFX 量具 | 新增，两端各 3 池 4118+ 次采样 |
| 粒子格本身 | **未闭合**：需驱动 `ShootBehavior` 才能触发 `eventVfx` |

窗口：`native87base2`（重跑确认基线失败）、`native87fix1`（第一处修完仍红，
暴露 `isFirstFrame`）、`native87fix2`（`PASS_NATIVE 57/0/0`）、
`native87vfx1`（51 项全过，VFX 量具接入）。

## 六、边界

- 三处修正全在夹具与分析器，**产品源码一行未动**。
- 「Boss 不在通用 VFX 通道」是**代码读出来的**（`EnemyVfx.cs:386`），
  没有跑对应窗口证明客机确实看不到——但那三个池在这一窗本来就零触发，
  所以也无法从这一窗反证产品有通道。
- 本轮不勾 #87 任何格：量具补齐不等于验收。
