# #95「战斗」子项：机甲两具部件的跨端 id 配对成立（2026-11-06）

关联 [#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 一、为什么只能比 id

0xAD（boss children）包头 16 字节、记录 72 字节、每包 15 条、上限 64 条，
**载荷里只有 `spriteId`，没有剪辑名**。所以战斗期的跨端同步只能比 id 序列，
不能比「主机播 attack 时客机也在播 attack」——那需要新协议字段，属于扩张，不在本票。

## 二、三次落点才对

| 窗口 | 结果 | 原因 |
|---|---|---|
| `rat95-combat-20261106` | `hostIds=[]` | 判据写在夹具客机分支里，主机列表在 A 端进程，客机看不到 |
| `rat95-combat2-20261106` | `INVALID`，`host=0 client=0` | 数组写进了 stage 级字典，analyzer 读的是 `WriteBossPresentationRatEvidence` 的那份 |
| `rat95-combat3-20261106` | **PASS** | 主机写 `transition.hostMechPartIds`，客机写 `replica.clientMechPartIds`，analyzer 两端都读 |

`RealPlayBossPresentationRatChecks.cs` 里有两处构造点
（`RatRecordStage` 与 `WriteBossPresentationRatEvidence`），
它们输出到不同层级。判据必须落在 analyzer 实际读的那一层。

## 三、判据与实测

判据：主机发出去的部件 id 对，客机至少画出来过一对（**交集非空**）。
不要求逐项相等——两端采样时机不同、客机按 0.25 秒节流，条数本来就不该相等。

实测（`build/rat95-combat3-20261106`）：

```
RAT-ANALYSIS verdict=PASS failures=0

host   32 条：214>168 150>141 212>163 162>148 447>429 468>430 459>433 456>452 …
client 32 条：214>168 150>141 212>163 162>148 447>429 468>430 459>433 456>452 …
shared 32    equal-order True
```

比预设判据更硬：**两端 32 条同序全等**。说明客机不是「偶尔跟上」，
而是逐个 `spriteId` 跟着主机走，连 `121>121`（两具重合帧）和
`447>429` 这类中间态都对得上。

客机侧六项检查同窗全绿：
`mirrorChanged=True steps=…>214>168>121>121>214>168>…`；
`deathClips=[death] deathFrame=3481 goneFrame=3508`；
`zoomMin=0.66`；`frames=2400 p95=16.42 max=1241.93 over100=1`。

## 四、仍然不成立

- **客机跨房接管**：`WarpToPoint`/`TransformToDestroyedRoom`/`Instantiate(Punchout)` 是权威写，客机按设计不跑。
- **拳击回合**：#96 的 punch/uppercut/tail 状态机与三阶段胜负分支未跑；
  多人玩法怎么组织尚未定，按用户 2026-11-06 指示先跳过。

## 五、结论

#95「战斗」子项在**镜像部件跟随**这一层成立（id 级）。
整票四子项仍不整票满足——「跨房接管」是权威边界，不是缺陷。
#95 与 #96 按用户指示暂缓。
