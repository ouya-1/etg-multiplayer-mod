# R6-P13 交付记录：反向索引替换热路径全表查找（2026-09-14）

批次：R6（计划 §9.4 步骤 6 的第一个子项；§9.3 相关）。
入口：P12 交付记录 `docs/r6-p12-baseline-assembly-2026-09-14.md` 与 PROGRESS 中的「R6 剩余」列表。
最终候选：`r6-p13-index-e1ff1665865d`（protocol 23 / recovery 3，**无 wire 变更**）。
**结论：拾取物表的反向索引已落地并现场生效（四端退化 0 次）；detach 侧的房间遍历按实测判定为「索引不能解决」，
以现场计数记录为下一子项的入口，不冒充完成。**

## 1. 先测量，再改（计划 §9.2/§9.4 的要求）

对 §9.4 步骤 6 的四个子项先做定位：

| 位置 | 现状 | 结论 |
| --- | --- | --- |
| 环境对象查找 `FindEnvironmentObject` | 已有 `environmentIndex` + 每层列表 + miss 缓存 + 预算化重建 | 已索引，无需改 |
| 房间占用 `occupiedNetworkRooms`/`awakeNetworkRooms` | `HashSet<RoomHandler>`，O(1) | 已索引，无需改 |
| 工质 (class,peer) 流账本 | P10 已落地 | 已索引，无需改 |
| `UnregisterPickup` | **遍历整张 ground-object 表按值找键**，O(table)/次 | 本轮修复 |
| `DetachPickupInteraction` | **对每间房问 `IsRegistered`**，O(rooms)/次，且每次询问本身是房间注册表扫描 | 本轮测量 + 判定（见 §4） |

## 2. 实现（`src/EtgMultiplayerPickups.cs`）

- `NetPickup` 增加 `groundObjectId`：键写在条目上。写入点唯一（`TrackPickup`，在条目可达之前），
  且 `entry.pickup` 之后不再变化 ⇒「一个条目恰好一个键」成立，移除即 O(1)。
- `UnregisterPickup` 走索引并计数；只有在条目没有键时才退化到旧扫描，**退化必计数**。
- **被避免的工作是实测的**：每次走索引时累加当时的表大小（旧形状这次会遍历多少条目），
  而不是事后估算或声称。
- `DetachPickupInteraction`：先按位置解析该拾取物自己的房间，命中则只注销它；未命中保留旧整表遍历
  （语义不变：绝不因索引不完整而漏注销），并分因计数 `nr`（本房间没登记）/`oob`（位置无效）。
- 诊断行新增 `pkc=` 段，四端可读。

## 3. 离线反例（门禁 `cases=33→34`，`r6-p13-gate-02/03` 均 0 失败）

`R6-P13a`（`tests/R4GoopContractTests.cs` + `tests/R6LegacyIndexReference.cs` 旧语义镜像）：

```
legacyScanVisits=14432 indexedScanVisits=64
legacyDetachRooms=2560 indexedDetachRooms=64 fallbacks=0
table=256 removals=64 rooms=40 sameFinalTable=True
```

旧形状每次移除遍历整表、每次 detach 问 40 间房；新形状每次 1 个键、1 间房，且**最终表内容一致**
（不是靠“删得更少”换来的数字）。

## 4. 现场（run `build/four-player/20260914-195124-242`，pickups 场景四端）

```
A: pkc=unreg15/0:0:12:detach0/13:286:0/nr13:oob0
B: pkc=unreg9/0:0:0:detach0/7:154:0/nr7:oob0
C: pkc=unreg8/0:0:0:detach0/6:132:0/nr6:oob0
D: pkc=unreg9/0:0:0:detach0/5:110:0/nr5:oob0
```

- **表反向索引在用**：A 15 次移除全部走索引、退化 0 次；四端 `unregFallbacks=0`。
- **detach 侧未生效**（如实记录）：索引命中 0 次、退化 13/7/6/5 次、遍历 286/154/132/110 间房、
  避免 0 间；**退化原因全部是 `nr`**（该拾取物的房间并未登记它），`oob=0`。
  即：本场景里交互项挂在**静态未分配表**而非房间注册表，「按位置找自己的房间」这一步帮不上忙。
  要真正去掉这次遍历，需要一个**登记反向索引**（hook `RoomHandler.RegisterInteractable`/
  `DeregisterInteractable` 维护 `interactable→rooms`），并保留「索引为空时仍核验一次」的走查。
  该子项留作 P13 续批，现场计数即是入口证据。

## 5. 回归

- **地下城队列**（`build/_r6p13_cohort.sh` → `r6-p13-cohort.log`）：`t06fam`(T06-01,T06-03)、`t03`、`t05a`、`t04`
  全部 `infra=PASS product=PASS protected=True`；T06-01 的 baseline-check 仍是 `expected=387 got=387 mismatch=none`。
- **pickups 四端场景**：本候选与上一候选 `r6-11ab69a05ef2` 出现**同样两条 FAIL**
  （`the scenario actually dropped first spawn, result and acknowledgement datagrams`、
  `drop and claim retries recover lost requests and the host drop receipt`；167/169 与 166/168）。
  A/B 使用 `build/candidates/r6-p12-recheck-11ab69a05ef2.json`（归档 r6-p12 DLL + 当前夹具，按版本化输入规则重新钉定），
  运行目录 `20260914-194314-532`（P13）与 `20260914-194822-778`（r6-p12）。
  ⇒ **既有红灯、非本轮引入**，按规则原样保留、不改 SKIP，留给所属批次（fault 计划/夹具）处理。

## 6. 未做（记录）

- detach 的**登记反向索引**（hook 注册/注销，含核验走查）——见 §4 的判定与入口计数。
- §9.3 Goop/spatial dirty 唯一化、§9.4 步骤 6 的其余子项（环境 spatial index 房间/块 dirty 更新、
  body/components/资源查询缓存、mesh index/normal buffer 复用与增量提交、测量后 pooling）。
- goop baseline 的 per-peer 化；目录广播字节入窗口；合成饱和下 dirty-mesh 延迟硬上限。
- 真实四机 / 公网 / Steam 条件仍缺（R7-R14 的 dist 与公共 G 门槛需要它们）。

## 7. 证据索引

- 现场 attempt（只追加）：`build/four-player/20260914-195124-242/`、`build/four-player/20260914-194314-532/`、
  `build/four-player/20260914-194822-778/`、`build/four-player/r6-p13-t0501-a/`、`build/four-player/r6-p13-reg-*/`。
- 离线门禁：`build/next-round/r6-p13-gate-01…03/`（34 例）。
- 候选归档：`build/next-round/r6-p13-reverse-index-20260914/`（`src-current-*/`、DLL、证据正文）。
- 证据正文：`build/next-round/r6-p13-reverse-index-20260914/r6-p13-evidence.txt`。
