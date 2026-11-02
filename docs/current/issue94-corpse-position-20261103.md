# #94 Rat 尸体位置：#412 的一处补丁，与一次回退（2026-11-03）

关联 [#412](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/412)、
[#94](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/94)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 补的是什么

#412 记录：主机在 `IsDead` 之后仍让尸体移动（实测 5.3 单位），客机停在死亡瞬间。
本轮的 `#182` 量具顺带复现了同一族问题的另一面——**存活期间**两端身体轨迹是同步的
（tc 配对平均差 0.020），所以这里只处理**死亡之后**那一段。

`BroadcastEnemySnap` 的 `dead` 分支原来只把这一具放进 `removeIds`，
从不进 `alive`，所以最后一帧位置永远不发出。两处改动：

```csharp
// dead 分支末尾：还能读 transform 就带上
try { Vector3 last = a.transform.position; alive.Add(kv); }
catch (Exception) { }

// 快照移到描述符/移除包之前
for (...) BroadcastEnemySnapshotChunk(alive, ...);
```

客机侧在交出身体之前补一次位置落位：

```csharp
// HandleEnemyRemove 里，拿到 st 之后
if (hadState && st != null && st.actor != null && st.actor.gameObject != null && st.lastPacket > -50f)
{
    try { st.actor.transform.position = st.net; }
    catch (Exception) { }
}
```

必要性：客机渲染位置是逐帧插值过去的，而收包与 tick 不同步；移除包一到就把 actor
交给死亡重放时，它很可能还停在插值中途。

## 我先加错了一个东西，又撤回了

看到 `rat-burrow-death-show` 的 `lastClip=-`，我把 `ResourcefulRatDeathController`
加进了 `HasManualDeathShow` 的白名单——理由是它确实置 `ManualDeathHandling = true`
（`decompiled/ResourcefulRatDeathController.cs:8`），`BossDeathCR` 是钻地退场。

**窗口 `goal-20261103-i94burrow2` 直接崩了**：

```
NullReferenceException
  at ResourcefulRatDeathController+<BossDeathCR>c__Iterator0.MoveNext ()
```

原版 `BossDeathCR` 第一件事是 `Object.FindObjectOfType<ResourcefulRatBossRoomController>()
.OpenGrate()`，**没有 null 保护**——它假定真实鼠王房里必然有这个房间控制器。
夹具 arena 里没有，于是客机重放到这一行必然抛。

正确处置是撤回，不是给原生逻辑加防护：加防护会把「arena 不具备该场景对象」这件事
掩盖掉，也会与真实对局的行为产生分歧。已完整撤回，`src/EtgMultiplayerBossDeath.cs`
中 `ResourcefulRatDeathController` 零命中。

## 验证（窗口 `goal-20261103-i94burrow3`）

候选 `local/issue4-20261103-072340695-f6aa7794/`（`stage=compiled`、`retained=RETAINED`）。

```
verdict PASS   failures []   cases {"dialogue":"SKIPPED","burrow":"PASS","mech-transition":"SKIPPED"}
NullReferenceException 计数: 0
```

与修前（`i94rat2`，burrow CHECKED）对比：现在 PASS，且三次窗口里只有作废的那一次崩溃。


## 复测结果（2026-11-03 晚，窗口 `goal-20261103-i412`）

用 #412 自己的判据（同一 `sampleSeq` 严格配对）复测，**未通过**：

```
common seqs 424（0..423），两端死亡都在 seq=423
seq 410..422（活着）  两端 x 差 0.02
seq 423（死亡帧）     A 177.69  B 176.81   差 0.88
死亡后最终           A 180.44（+3.63）  B 177.75（+0.94）
```

残差从票面记的 5.669 降到约 2.7，但**没有解决**。客机侧时序：

```
tc=114444203 x=176.81 dead=0 seq=423
tc=114444296 x=176.81 dead=1 seq=423   ← 收到补的那一帧
tc=114444312 x=177.75 dead=1 seq=-     ← sampleSeq 变 '-'
```

`seq` 变 `-` 说明客机已把这一具移出 `enemyStates`（`BuryEnemyId`），
之后主机再发快照都会被 `IsEnemyTombstoned` 丢弃。

**本文开头那三处改动只补上了死亡瞬态那一帧，主机其后 3.6 单位的漂移仍然没有通道。**

要真正解决需要「死亡演出期间持续的位置来源」，三种做法都会动协议或通道语义
（推迟移除会改变所有敌人的移除时序；挪用 0xD1 会污染「具名 VFX 锚点」语义；
新 opcode 票面已声明不为单条缺口升协议）。本轮停在这里。

## 仍然存在的缺口（如实保留）

- `rat-burrow-death-show` 的 **move/dodge/pitfall 重放**仍未实现：客机需要
  `ResourcefulRatBossRoomController` 与格栅资源才能演这场戏，而夹具 arena 没有。
  这不是「加个 null 检查」能解决的，需要 arena 侧补出对应场景对象，或另设专门的鼠王房夹具。
- `rat-mech-room-transition`：客机无跨房执行器（`client mechId=-1`）。
- `rat-intro-dialogue`：0x70 不承载 TextBox。

## 清理

窗口 `i94burrow`、`i94burrow2`、`i94burrow3` 与更早的 `i94rat`、`i94rat2`
共约 270 MB，均已删除。候选只保留最新一份 `issue4-20261103-072340695-f6aa7794/`，
更早的四份（`-4dd3f9c1`、`-01c8b9f5`、`-d2c85377`、`-e346d1dd`）已删除。
