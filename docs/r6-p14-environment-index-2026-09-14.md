# R6-P14 交付记录：环境索引查询缓存 + 对象移动的脏更新（2026-09-14）

批次：R6（计划 §9.4 步骤 6「环境 spatial index 改为房间/块 dirty 更新；缓存 body/components/资源查询」）。
入口：`docs/r6-p13-reverse-index-2026-09-14.md` 的「未做」清单（步骤 6 剩余子项）。
最终候选：`r6-p14-env-eca02ec84143`（protocol 23 / recovery 3，**无 wire 变更**）。
**结论：环境 id 查询由「每次线性遍历 + 每元素重算 id」改为「单次场景扫描播种的字典命中」，
对象因我们自己的翻桌移动时做定向脏更新；离线反例成立、现场 environment 场景四端 0 失败。**

## 1. 先测量（热点定位）

| 观测 | 现状 | 结论 |
| --- | --- | --- |
| `SearchEnvironmentLists` | 每个请求**线性遍历**该 kind 整表，对**每个元素**重算 `EnvironmentId`（含一次 `GetAbsoluteRoom()` 房间查询） | 主热点：按 id 查一个对象的代价是 O(表长) |
| `environmentIndex` | 只在查找成功后写入 | floor 内**首次**查任何对象都走线性扫描 |
| 桌子位姿 | id 是位姿的函数（`TableId`）；翻桌/推动后旧条目要等下次查找才发现失效，新 id 要等重建 | 缺少「对象移动」的脏更新 |
| 既有计数器 | hits/misses/stale/rebuilds/scans **未输出到任何诊断行** | 先补测量（`env=` 段） |

## 2. 实现（`src/EtgMultiplayerEnvironment.cs`）

1. **查询缓存**：`EnvironmentIndexRebuild` 的同一次场景扫描在填完列表后调用 `SeedEnvironmentKindIndex(kind)`，
   把每个对象的 id（桌子用 `TableId`）写入 `environmentIndex` ⇒ floor 内首次查找即字典命中；
   计数 `environmentIdIndexSeeded`。线性扫描仍保留（最近位置回退路径需要），
   但**每次比较都计数** `environmentListWalkItems`，使节省成为数字而不是声明。
2. **移动的脏更新**：`environmentTableIdByInstance`（实例 id → 上次索引的 table id）+
   `ReindexTableAfterMove(cover)`，在**我们自己**造成移动的两条路径调用：主机 `PublishTableFlip`
   与客户端 `HandleTableFlip` 本地 `Flip()` 之后。旧条目定向移除（`environmentIndexInvalidated`）、
   新 id 立即入索引（`environmentTableReindexes`），不再等重建；换层清索引处同步清该映射。
3. **诊断**：新增 `env=hit/ms/st:rb/sc:seed:walk:inv:tre:live`（四端可读）。

## 3. 离线反例（门禁 `cases=34→35`，`r6-p14-gate-03` 全绿）

`R6-P14a`（`tests/R6LegacyIndexReference.cs` 旧语义镜像 + `tests/R4GoopContractTests.cs`）：

```
objects=320 lookups=200 tableMoves=6
legacyIdComputations=22020 shippedIdComputations=206
legacyRebuilds=10 shippedRebuilds=4
invalidations=6 legacyMovedFoundWithoutRebuild=0 sameSize=True
```

旧形状每次查找按表长做 id 计算，且对象移动后**必须重建**才能按新 id 找到；
新形状 206 次计算（200 命中 + 6 移动）、4 次重建（只来自既有重建场合）、6 次定向失效，
**最终表内容一致**。

## 4. 现场（run `build/four-player/20260914-202036-403`，environment 四端场景）

- 结果：`FOUR-PLAYER-PASS`，A 150/150、B 137/137、C 133/133、D 133/133，failures=0；
  场景自带判据（主机动态生成桌子 + 原生翻桌回放 + 可破坏物销毁四端收敛）通过。
- `env=` 实测：

```
A: hit19/ms28/st9:rb14/sc14:seed692:walk2448:inv1:tre2:live268
B: hit136/ms621/st8:rb25/sc25:seed1619:walk49138:inv2:tre2:live333
C: hit149/ms734/st8:rb27/sc27:seed1707:walk56281:inv2:tre2:live278
D: hit153/ms687/st6:rb27/sc27:seed1656:walk51013:inv2:tre2:live269
```

`seed 692-1707` = 单次场景扫描填满 id 索引（`live 268-333`）；`tre2 / inv1-2` = **我们自己的翻桌移动
确实触发了定向脏更新**；`walk 2448-56281` = 仍存在的线性比较（最近位置回退/位姿漂移路径），
**作为剩余实测成本记录，不声称已消除**。四端零失败说明索引与脏更新未改变行为。

## 5. 回归

`build/_r6p14_cohort.sh` → `r6-p14-cohort.log`（结果见证据文件第 5 节）：
`t06fam`(T06-01,T06-03) 与 `t03`(T03-02) 的 infra/product 结论按 run 记录。

## 6. 未做

- 最近位置回退路径的进一步降本（需要按房间/块维护空间桶）。
- mesh index/normal buffer 复用与增量提交、测量后 pooling；Goop/spatial dirty 唯一化。
- P13b 的 detach 登记索引：平台否证（Harmony `IL Compile Error`），不再计划。
- 真实四机 / 公网 / Steam（R7-R14 需要，见进度文档的外部条件节）。

## 7. 证据索引

- 现场：`build/four-player/20260914-202036-403/`（environment 四端）、`build/four-player/r6-p14-reg-*/`。
- 离线：`build/next-round/r6-p14-gate-01…03/`（35 例）。
- 候选归档：`build/next-round/r6-p14-env-index-20260914/`（`src-current-*/`、DLL、`r6-p14-evidence.txt`）。
