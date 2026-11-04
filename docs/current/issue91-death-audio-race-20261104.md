# #91 音效跨端判据抓到的真缺陷：死亡当帧音效在客机丢失（2026-11-04）

关联 [#91](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/91)。

给 Wallmonger 补上音效量具后，新加的跨端判据（按名字多重集比）立刻抓到一条稳定复现的
**产品缺陷**：主机与死亡同帧发出的两条音效，客机大约 3/4 概率收不到。

## 一、读数

四个同候选窗口，同一夹具、同一驱动：

| 窗口 | A 条数 | B 条数 | 客机有 `Play_ENM_death` | 判据 |
|---|---:|---:|---|---|
| `native91vfx3` | 29 | 29 | 是 | PASS |
| `native91phase1` | 29 | 27 | **否** | FAIL_NATIVE(cross-peer-audio) |
| `native91audiofix1` | 24 | 22 | **否** | FAIL_NATIVE(cross-peer-audio) |
| `native91phase2` | 23 | 21 | **否** | FAIL_NATIVE(cross-peer-audio) |

差值恒为这两条：`Play_ENM_death` 与 `Play_CHR_general_death_01`。

通过的那一窗（`vfx3`）与失败窗的差别在**时序**：

```
vfx3   B 的死亡音效到在帧 3894，死亡重放 firstFrame=3898   → 音效比移除早到
fail   A 的死亡音效与 deathFrame 同帧（6168/6038/6153）      → 音效与移除同帧
```

## 二、机制

原生在 `decompiled/HealthHaver.cs:817-818` 于**血量归零那一刻同步**发这两条：

```csharp
AkSoundEngine.PostEvent("Play_ENM_death", base.gameObject);
AkSoundEngine.PostEvent(string.IsNullOrEmpty(overrideDeathAudioEvent)
    ? "Play_CHR_general_death_01" : overrideDeathAudioEvent, base.gameObject);
```

而产品的帧内顺序是 `TickEnemySync(dt)`（`src/EtgMultiplayerMod.cs:1767`）先、
`TickAuthoredAudioTransport()`（`:1846`）后。`TickEnemySync` 里的死亡扫描
（`BroadcastEnemySnap`，`:3573`；死亡分支 `:3631-3654`、移除 `:3693`）把死者移出 `enemyStates`。

**移除发生在 10 Hz 的快照节拍上**（`EnemySnapInterval = 0.1f`，`:186`；只在
`enemySnapTimer <= 0f` 时调 `:3176-3181`），不是严格的「死亡当帧」。所以这条缺陷的形状是：
死亡音效进入 journal 后，若它在该快照帧之前还没被 transport 发出去（发不出去的原因包括
`authoredAudioPostsInFlight != 0` 时整段跳过 `EtgMultiplayerAuthoredAudioTransport.cs:201`、
以及 outbox 满时 `break` 于 `:214-217`），就会在快照帧之后被判为陈旧。
这解释了为什么失败率是 3/4 而不是 100%：取决于队列积压与快照节拍的相对相位。

两处判据都按 `enemyStates` 查身份，缺一不可：

1. `AuthoredAudioEnemyOwnerCurrent`（`src/EtgMultiplayerAuthoredAudioCapture.cs:981`）——
   在**发送时**经 `AuthoredAudioObservationCurrent`（`:746-750`）生效；
2. `PruneAuthoredAudioLeaseIdentities`（`src/EtgMultiplayerAuthoredAudioTransport.cs:405`）——
   每次 transport tick **先**清租约表再发，这一处才是主因：即使第 1 处放行，
   租约已被删掉，`TryMakeAuthoredAudioDelivery` 也拿不到 wire 身份。

第一次修只改了第 1 处，实测 3 次里仍有 2 次失败——这就是必须两处都修的证据。

## 三、修法

两处都接受「这具身体**确实死了**」作为 `enemyStates` 已无该 id 时的替代身份：

```csharp
// AuthoredAudioEnemyOwnerCurrent
return owner.floor == hostFloorCounter && owner.actor.healthHaver != null
    && owner.actor.healthHaver.IsDead
    && object.ReferenceEquals(owner.state.actor, owner.actor);
```

```csharp
// PruneAuthoredAudioLeaseIdentities
if (owner.actor != null && owner.floor == hostFloorCounter && owner.state != null
    && object.ReferenceEquals(owner.state.actor, owner.actor)
    && owner.actor.healthHaver != null && owner.actor.healthHaver.IsDead
    && !enemyStates.ContainsKey(owner.id))
{
    if (pair.Value.dyingUntil <= 0f) pair.Value.dyingUntil = Time.unscaledTime + AuthoredAudioDyingGraceSeconds;
    if (Time.unscaledTime <= pair.Value.dyingUntil) continue;
    expired.Add(pair.Key);
    continue;
}
```

用 `IsDead` 而不是「不在表里」：换层/主动退役同样会让 id 离开 `enemyStates`，
那种情况仍按原判据丢弃。`owner.state.actor` 的引用比对保证身份没被同 id 的新单位顶替。

**宽限必须有界**。租约表只在 `ClearAuthoredAudioTransport`（换层/换会话）时整表清，
没有 `dyingUntil` 的话，一局里每一具死掉的敌人都会永久占一个槽位，
最终吃满 `AuthoredAudioLeaseLimit`（2048）而让 `TryMakeAuthoredAudioDelivery` 拒绝此后所有音效。
取 `AuthoredAudioDyingGraceSeconds = 1f`：只需覆盖「同一快照帧前后」这一小段，
不必跟着死亡演出走。

产品改动 **3 处、共 20 行**（两处判据 + 一个租约字段与 1 s 宽限）。没有新增表、
没有改登记时机、没有新增协议字段。

## 四、验证

| 项 | 结果 |
|---|---|
| 原生（修复前） | 4 窗中 3 窗客机少 2 条 |
| 原生（修复后） | `native91audiofix3` / `audiofix4` / `audiofix5` **3/3 通过**，A/B 条数相等且都含两条死亡音效 |
| 离线 `test_authored_audio_capture.ps1` | 4 站点 0 失败（修复前后都跑过；第一版修法曾因切片测试不带 `EtgMultiplayerEnemyVfx.cs` 而编译失败，已改为不跨文件的判据） |

修复后窗口读数（`native91audiofix5`）：A=25、B=25，两端都含
`Play_ENM_death` 与 `Play_CHR_general_death_01`，`PASS_OFFLINE 55/0/0`。

**独立静态核验（Opus）**：判 `部分成立` —— 调用顺序、两处判据点、`IsDead` 语义
（`decompiled/HealthHaver.cs:290` 是派生属性，不是演出结束才置位）都确认；
纠正了本文「同一帧移除」的措辞（实为 10 Hz 快照节拍，见第二节，已改）。
它提出的风险「放行的是死后到销毁之间的所有观测，客机会不会重播音效」已核实**不成立**：
客机死亡重放（`ReplayBossDeathShow`）不调 `HealthHaver.Die`，不经过
`decompiled/HealthHaver.cs:815-818`，因此不会本地再发一次。

## 五、边界与清理

- 这是**音效维度**的缺陷，不影响 VFX/身体/镜头维度。
- 客机具名 VFX 的缺口（`src/EtgMultiplayerEnemyVfx.cs:386` 跳过 Boss）与本次修复无关，仍在。
- 清理：`native91vfx1`/`vfx2`/`wall91vfx-compile` 已删（见上一轮文档）；
  本轮删 `native91phase1`、`native91audiofix1`、`native91phase2`、`native91audiofix2`
  与两个临时编译目录，保留 `native91vfx3`（修复前通过窗）、`native91audiofix4`、
  `native91audiofix5`（修复后两窗）。
- 离线证据目录 `local/authored-audio-candidate-*` 按既有规则保留最新一份。
