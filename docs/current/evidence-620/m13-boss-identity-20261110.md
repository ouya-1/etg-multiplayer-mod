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

## 二、真正的缺陷：客机 boss 副本的动画器从未有当前剪辑

同一时刻两端的 `BOSS-ANIM id=0` 对照：

| | 主机 | 客机 |
|---|---|---|
| `clip` | `idle` / `blank` / `idle` | **`null`（全程）** |
| `animOn` | 1 / 0 / 0 | **0（全程）** |
| `frameIdx` | 0 / 0 / 1 | **−1（全程）** |
| `sprite` | 42 / 60 / 16（在变） | 60（不变） |
| `stClip` | 0 | 10 → 0 → 7 → 8 → 3 → 4 → 2（**在变**） |

`stClip` 是主机下发到 `EnemyState.clipIndex` 的值，它在变——**通道在往下发**。
但客机副本的 `tk2dSpriteAnimator.CurrentClip` 恒为 `null`、`enabled` 恒为 0，
`CurrentFrame` 恒为 −1。

客机侧计数器：`replicas=anim22:reinit103:animOn21:resync6048`。
`resync=6048` 说明应用路径跑了很多次，但每次都走不到设置剪辑那一步。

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

`deathFrames=0` 的成因现在有了具体位置：

1. 窗口末尾本体已从 `enemyStates` 移除 → 我的 `replicaActors` 快照读不到它
   （这是我新加量具的**取样时刻**问题，不是产品缺陷）；
2. 更需要紧的是：**本体在场的那段时间里，客机副本的动画器也是 `clip=null`/`animOn=0`**。
   没有当前剪辑，就没有「死亡剪辑」可数，`deathFrames` 自然是 0。

第 3 项**仍不勾**，且这一条是产品缺陷（客机 boss 副本无动画），不是观测面。

## 五、边界与清理

- 真实双端原生窗，私有候选 DLL，未替换正式插件、未部署、未发行。
- 单机双进程，不是异地四人。
- 窗口产物已删除；**本页是唯一留存，没有转录文件**，所有数字不可独立复核。
- 「应用链被哪条 `invalid` 拦住」**未归因**，下一轮需要给那四个 `invalid = true` 各加分项计数，
  否则只能继续看 `resync` 总量。
