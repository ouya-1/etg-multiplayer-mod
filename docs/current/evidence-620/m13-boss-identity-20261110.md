# #620 m13：客机 boss 副本无动画（2026-11-10）

关联 [#620](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/620)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

窗口 `build/native-620-m13-20261110-082014`（`status=PASS`，产物已删除，本页是唯一留存）。

## 一、先更正上一条结论

我一度写下「Marine Past 的 boss 本体从未进入主机 `enemyStates`」。**那是错的。**
主机 `BOSS-SEND-SET` 在 `08:20:58.705` 明写：

```
BOSS-SEND-SET n=10 id=0:bar=MainBar/dead=0/guid=dc3cd41623d447aeba77c77c99598426/boss=异度恐怖
```

`id=0`、`bar=MainBar`、guid 是本体 `BossFinalMarine`。客机侧也在
`08:21:00.088` 收到 id=0：`sprite=60 bodyOn=1 introOn=1 flags=93`，`BOSS-ROOM-MATCH match=1`。

**本体同步过。** 我先前读到的 `n=8` 是窗口末尾的快照——本体在 `08:24:38` 前后被移除，
只剩 8 个 `BossFinalMarine_Imp`（`异度恐怖`，`bar=None`）。时间线：

```
08:20:50 n=59 → 08:20:58 n=10（含 id=0）→ 08:23:2x 增至 14 → 08:24:38 n=8（无 id=0）
```

## 二、`clip=null` / `animOn=0` 是**设计行为**，不是缺陷

同一时刻两端 `BOSS-ANIM id=0` 对照：

| | 主机 | 客机 |
|---|---|---|
| `clip` | `idle` / `blank` / `idle` | `null`（全程） |
| `animOn` | 1 / 0 / 0 | 0（全程） |
| `frameIdx` | 0 / 0 / 1 | −1（全程） |
| `sprite` | 42 / 60 / 16（在变） | 60（不变） |
| `stClip` | 0 | 10 → 0 → 7 → 8 → 3 → 4 → 2（**在变**） |

> **本页初稿把「客机 boss 副本无动画」写成了产品缺陷，那是错的。**
> `src/EtgMultiplayerMod.cs:4622-4629` 明写 boss 副本**刻意**不走本地 animator：
>
> ```
> // Boss replicas therefore use the authoritative clip/frame directly
> bool bossPresentation = st.actor.healthHaver != null && st.actor.healthHaver.HasHealthBar;
> if (!bossPresentation && liveAnim != null && ...)   // ← boss 被排除在这条之外
> ```
>
> boss 副本走的是 `spr.SetSprite(collection, frame.spriteId)`（`:4653`），
> **直接贴图，不经 animator**。所以 `clip=null`、`animOn=0`、`frameIdx=-1` 是预期读数，
> 与主机那一列不可比——主机跑的是自己的 animator。

所以上一轮得出的「这就是客机 boss 无动画的根因」**不成立**，已撤回。

## 三、那么 `sprite=60` 全程不变说明什么

`stClip` 在变、但客机的 `sprite` 恒为 60，这两种读法可以并存：
`spriteId` 是 `tk2dBaseSprite` 上的当前贴片 id，而 `stClip` 是 `EnemyState.clipIndex`
（主机下发的剪辑索引）。`stClip` 变、`sprite` 不变，意味着**剪辑索引到了、贴片没跟着换**。

可能的两条：
1. `ApplyEnemyBodyFrame` 的某个 `invalid = true` 把它挡住了；
2. `st.frameIndex == 255`（主机此刻没有当前 clip 的哨兵）让它 `return`。

产品对这两条有现成判据：`invalid` 会打
`Enemy body frame invalid: enemyId=… clip=… frame=… (total=…)`（`:4660-4671`），
`frameIndex == 255` 则直接 `return` 不打日志。

**本轮没有保留 m13 的客机日志，所以无法判定是哪一条。** 这是本页的证据缺口。

## 三、应用路径与它的失效条件

`src/EtgMultiplayerMod.cs:4565-4600` 有完整的应用逻辑：

```csharp
if (pa == null || pa.Library == null || pa.Library.clips == null)
{ invalid = true; break; }
if (st.clipIndex >= pa.Library.clips.Length) { invalid = true; break; }
tk2dSpriteAnimationClip clip = pa.Library.clips[st.clipIndex];
if (clip == null || clip.frames == null || clip.frames.Length == 0)
{ invalid = true; break; }
```

`stClip` 的分布（`0`×8、`2`×51、`3`×28、`4`×62、`7`×55、`8`×12、`10`×1）
说明下发的索引值域很宽。**本轮没有逐条判定是哪一条 `invalid` 拦住的**——
`invalid` 只汇总成 `resync`，没有分项计数。

**所以「为什么每次都被拦」这一层仍未归因。** 能确定的是：不是通道没发（`stClip` 在变、
`bossRx acc/dx` 都在涨），也不是副本不存在（`bodyOn=1`、`sprite=60` 在变），
而是**应用链在设置剪辑之前就退出了**。

## 四、这对 #620 第 3 项意味着什么

`deathFrames=0` 现在的解释只剩一层：

- 窗口末尾本体已从 `enemyStates` 移除 → 我的 `replicaActors` 快照读不到它
  （这是我新加量具的**取样时刻**问题，不是产品缺陷）；
- 本体在场的那段时间里，夹具的 `MarineFindBoss()` 仍没认出来（`replicaFound=0`），
  所以 `MarineSampleClip` 从没采到它的剪辑。

**`deathFrames=0` 依然是夹具侧问题**，不是产品缺陷。第 3 项**仍不勾**，
但缺证的性质回到「客机的 boss 表现没有被观测到」，而不是「产品坏了」。

要补这个洞，下一轮需要：
1. 在 `MarineSampleClip` 里改成按 `enemyStates` 的 id 找（不再依赖 `BossFixtureFindReplicaBoss`
   的 guid 过滤），这样本体在场时能采到；
2. 保留客机日志，读 `Enemy body frame invalid:` 与 `st.frameIndex==255` 各自的占比，
   才能判定 `sprite` 不换的原因。

## 五、边界与清理

- 真实双端原生窗，私有候选 DLL，未替换正式插件、未部署、未发行。
- 单机双进程，不是异地四人。
- 窗口产物已删除；**本页是唯一留存，没有转录文件**，所有数字不可独立复核。
- 本页有两次自纠：先误判「本体从未进 `enemyStates`」（实为窗口末尾快照），
  再误判「boss 副本无动画是缺陷」（实为产品刻意设计）。两处都在正文保留。

> **后续（m14）**：本页留下的未定项已被 m14 回答。
> `replicaEver=1` 证明客机收到过本体；`replicaSpriteChanges=1236` 证明副本在播；
> `Enemy body frame invalid:` 0 次证明贴图应用没失败。
> `clip=null`/`animOn=0` 的成因已确认为「boss 副本刻意不走 animator」的产品设计。
> 见 `m14-window-20261110.md`。
