# R5 第四增量：descriptorId 协商表 + capabilities/content manifest + 资源键与 owner 关联索引分离（计划 8.2.1/8.2.4/8.2.6 前半）

候选：**`r5-945744c7c0bf`**（**协议 22** / recovery 3；build == deployed；profile 94 项
`build/candidates/r5-945744c7c0bf.json`；门禁 `R4_CONTRACT_FAILURES 0 cases=21`）。

本增量把上一批遗留的三件事做完：

1. **网络只传受协商的 descriptorId**（8.2.1）：模板资源身份进入一个双方协商的表，
   线上传 `{owner, catalogId, fingerprint}` 而不是内联 guid + 元组；
2. **capabilities / content manifest**（8.2.6 前半）：加入时用内容清单指纹判断对端能否解析本局内容，
   不能则显式拒绝（reason 2），而不是先接纳、之后静默丢实体；
3. **资源键与 owner 关联索引分离**（8.2.4）：缓存键改为资源键（kind 0 用 enemy guid，其余为空 +
   模板元组），`owner -> 资源键` 只作关联索引，pinning 一律由 live/pending 两个权威 map 派生。

---

## 1. 实现（产品）

### 1a. 协商表（新 `src/EtgMultiplayerProjectileDescriptor.cs`，Unity-free）

- `ProjectileDescriptorCatalog`：`MsgTemplateCatalogRequest = 0x16`（请求）/ `MsgTemplateCatalog = 0x17`（分片应答）。
  分片头 16B（含 part/parts/total/fingerprint），每条定长 6B，单片最多 16 条，整表 4096 条上限；
- id 是**按内容规范序**（guid 序，再 template/kind/module/variant）的 1-based 序号：
  同一份内容在任何进程都得到同一张表与同一个 `fingerprint`（FNV-1a），
  `fingerprint` 改变即代表内容增长（新 floor 的敌人定义入表）；
- `ValidateCatalogChunk` 校验分片头、条数、长度、fingerprint 自洽，乱序/重复分片由
  `CatalogAssembly` 按 part 装回；缺片则重发 `0x16`，装表失败记 `catalogRejects`；
- `ContentManifest`：44B hello（`fingerprint` 在偏移 40），`Fingerprint(enemyGuids, gunIds)`
  对敌人 guid 与枪 id 做**顺序无关**的规范哈希；`Missing()` 供诊断列出对端缺哪些内容；
- `ProjectileResourceKey`：`kind == 0`（敌人弹）才使用 enemy guid 作 Source，其余（枪/其它）Source 归一为
  `""`；`Equals/GetHashCode` 完整实现，可作字典键。

### 1b. 终态 descriptor 改为「协商 id」

`MsgEnemyTerminalDefinition = 0x15` 由可变长（guid 内联）改为**固定 16B**：
`magic(4) type(1) revision(1) owner(2) catalogId(4) fingerprint(4)`。
host 回答“owner 已死且本端无 live 实体”时先 `CatalogIdFor(guid,...)` 把该资源加入协商表
（表增长即广播新 fingerprint），再回 `0x15`；客户端用 `fingerprint` 判断自己的表是否过期，
过期则发 `0x16` 重取，表命中后写终态槽（`terminalDescriptorCatalogMisses` 记未命中）。

### 1c. 资源键缓存 + owner 关联索引（8.2.4）

- `enemyBulletTemplates` 改为 `Dictionary<ProjectileResourceKey, Projectile>`，
  `ownerResourceKeys` 是独立的 `owner -> 资源键` 关联索引（上限 2048，纯优化，
  淘汰别名不改变解析结果）；
- pinning **完全由权威 map 派生**（`ReferencedResourceKeys`：遍历 `remoteProjectiles` /
  `pendingProjectiles` 求引用集合），不再维护独立计数器，所以不会漂移、不会为负；
- 表满时 `ProjectileTemplateCachePolicy.SelectVictim`（资源键 + LRU + refs）只淘汰最久未用且
  无引用的条目；全部被引用则记 `enemyBulletTemplatePinned`（背压），绝不删半数表、绝不交通用弹；
- 容量常量唯一来源：`ProjectileTemplateCachePolicy.ResourceCapacity`（512），
  产品与离线容量用例共用，防止漂移；
- 遥测（`enemyBulletTemplateResources / LiveRefs / PendingRefs / ownerResourceIndexSize`）
  每 tick 在 `TickProjectileSync` 之后由**结算后的 map** 重算。

### 1d. 加入时内容闸门（8.2.6 前半）

- hello 从 40B 扩到 44B 携带内容指纹；**指纹为 0（数据库未就绪）时不发**，
  而不是发出一个立不住的声明（`contentManifestHeldBack` 记扣压次数，就绪时打印
  `Content manifest ready: 0x… (enemies=N guns=M)`）；
- host 在**分槽之前**比对：不一致 → `MsgReject` reason 2（`RejectReasonContentManifest`），
  并打印双方指纹；host 自己的指纹未就绪则不判不拒（`contentManifestDeferred`），
  并打点说明原因（`enemies=0 guns=0 error=…`）；
- 通过者置 `Peer.contentVerified`；**ping 路径的补槽同样要求 `contentVerified`**，
  否则同样 reason 2 —— 内容闸门不能从旁路绕过；
- 客户端收到 reason 2 记录 `contentManifestRejectsReceived` 并给出“内容不一致”的 link 错误。

### 1e. 实机暴露并修复的三个真实缺口（本增量最有价值的部分）

1. **加入包形状门未随 hello 扩容更新**：`IsCompletePacket` 仍要求 `data.Length == 40`，
   于是协议 22 的 44B hello 在 dispatch 之前被**静默丢弃** —— 四端日志表现为
   “收到 ping、没有 Hello refused、没有 Session OPEN、roster 永不成立”。
   修复：形状判定移入 off-line 可测的 `ContentManifest.IsHelloShape`（44B 与旧 40B 都算**形状合法**，
   但必须 header revision 一致）。旧 40B 保持合法是**有意的**：让“无法报告 manifest 的对端”
   走到闸门拿到显式 reason 2，而不是被形状门静默丢弃（与丢包不可区分）。
2. **资源遥测在“半注册”时刻刷新**：`RememberBulletTemplate` 里刷新时，状态还没进
   `remoteProjectiles`、调用方也还没把它从 `pendingProjectiles` 移除，于是发布的是
   `liveRefs=2 / pendingRefs=1`（三枚 live 弹）这样的半成品视图，且之后无人重算，永远不会收敛。
   三端的实机观测与本断言抓到了它。修复：刷新点后移到 `TickProjectileSync` 之后（每 tick 结算后一次），
   清场路径显式归零。
3. **authority 端不应期待副本缓存**：host 不会给自己的弹建副本，T03-02 的 host 侧
   `resources == 0 && liveRefs == 0 && pendingRefs == 0 && evictions == 0` 才是**正确**的权威状态；
   原断言把副本端的语义套到 host 上，属夹具缺陷（已在夹具中改为 role-aware，
   并新增 `resource-state` 观测逐条记录每个状态的 owner/kind/元组/guid/解析结果）。

## 2. 离线证据（门禁 21 用例）

`tests/R4GoopContractTests.cs`（Revision 22）新增：

| 用例 | 内容 | 旧语义真实反例 |
| --- | --- | --- |
| R5-P02 | 513 个资源键打 512 容量：表有界、**pinned 绝不淘汰**、淘汰最久未用、全引用时背压、引用释放后恢复、决策确定性 | `LegacyUnpinnedVictimCount` = 删掉半张表（256 条，含被引用者） |
| R5-P05 | 资源键缓存：同 guid 多 owner 共享一条、重复 owner 不产生重复项、refs 派生 pinning、背压、`kind != 0` 的 Source 归一 | `EntryCount = resources × owners`、`EvictsStillReferenced` |
| R5-P06 | 协商表：id 确定性（规范序）、分片乱序装回、fingerprint 篡改拒绝、id 0 非法 | `NegotiatedIdFor` 恒 0（旧端没有协商表） |
| R5-P07 | 内容清单：顺序无关规范哈希、缺内容检测、`Missing` 精确列出 | `AdmitsAnyPeer`（旧端不设闸门） |
| R5-P08 | 加入包形状：44B 与旧 40B 在本 revision 下合法、外来 revision 与截断非法 | 旧规则 `Length == 40`：**丢弃当前 revision 的 hello**、放行外来 revision |

门禁结果：`R4_CONTRACT_FAILURES 0 cases=21`（protocol=22 recovery=3，profile 94 项逐项哈希校验，
门禁另行从**二进制**读取 protocol/recovery 交叉校验，profile 不能自称版本）。

## 3. 旧候选上的真实反例（先反例、后修复）

| 反例 | 目标机制 | 旧候选上的表现 |
| --- | --- | --- |
| `build/four-player/20260914-053759-571`（foyer） | 内容闸门 | 四端各 2 FAIL：外来指纹的 44B hello 未被拒（reason 2 不出现）、无法报告 manifest 的对端未被拒 |
| `build/four-player/r5-neg-prefix-dungeon`（T03-02） | 资源键遥测 | 四端各 4 FAIL：`resources/liveRefs/pendingRefs/ownerAliases` 全为 0（旧候选没有资源键缓存） |

## 4. 新候选四端实测

| run | 用例/场景 | 结果 |
| --- | --- | --- |
| `build/next-round/r4-contracts-20260914-055756-524` | 门禁 21 用例 | `R4_CONTRACT_FAILURES 0 cases=21`，protocol=22 recovery=3 由二进制校验 |
| `build/four-player/20260914-060544-735` | `-Scenario foyer`（内容闸门 + 两个拒绝对照探针） | **四端 32/32 PASS**，`FOUR-PLAYER-PASS`；A 端 `CONTENT-GATE … fingerprint=0xA8311B8B matches=100 rejections=6`，host 日志 6 条 `Hello refused`（3 端 × 2 探针），B/C/D 各自 `Content manifest ready: 0xA8311B8B (enemies=257 guns=379)`，与 host 完全一致 |
| `build/four-player/r5-neg2-t0302-fixed` | T03-02（never-observed owner + 资源键遥测 + 逐状态观测） | **四端 infra=PASS product=PASS**（A 2 / B 8 / C 6 / D 6 项） |
| `build/four-player/20260914-060021-185` | `-Scenario meshes`（R5-M01/M02 回归 + 全部既有可视化阶段） | 四端 132/132/134/132，**0 FAIL**，`FOUR-PLAYER-PASS` |
| `build/four-player/r5-neg2-t0601` | T06-01（R4 goop 回归） | 四端 `infra=PASS product=PASS`（A 39/39） |

### 4a. T03-02 资源键遥测（修复后）

| 端 | `resource-key` 观测 | 逐状态观测 |
| --- | --- | --- |
| A（权威） | `resources=0 liveRefs=0 pendingRefs=0 ownerAliases=0 evictions=0` | 三枚 `hostProjectiles` 都解析到同一资源键 `01972dee89fc4404a5c408d50007dad5/0/0/0/0`，**不建副本缓存** |
| B/C/D（副本端） | `resources=1 liveRefs=3 pendingRefs=0 ownerAliases=1 evictions=0` | 三枚 `remoteProjectiles` 全部 `resolves=True` 且键相同 → 一个资源、三条引用、无 owner 重复项 |

同一候选上还完成了：修复前 `r5-neg2-t0302` 的失败保留（A 3 FAIL / B,C,D 各 2 FAIL，值分别为
`resources=0…` 与 `resources=1 liveRefs=2 pendingRefs=1`），与修复后形成真实 FAIL→PASS 对照。

### 4b. 夹具竞态（非产品缺陷，已修）

`build/four-player/20260914-055902-561`（meshes，同一候选）A 端在三个客户端的探针数据报被处理**之前**
读取 `contentManifestRejections`（`matches=98 rejections=0`），于是“host 记录两次拒绝”失败。
夹具改为有界等待（8s）后重跑得 `20260914-060021-185` 四端全绿。
`20260914-055237-167` 的 foyer PASS 本身是真实通过（`rejections=6`、三端探针断言全过），
但断言顺序有竞态，已在夹具中消除；该 attempt 原样保留。

### 4c. 弱网（80ms/±20ms/3%/2%dup）暴露的断言顺序依赖

`build/four-player/r5-weak80-t0302`：A/C/D 四端 `product=PASS`，B（被扣下 owner 定义的一端）
在“the unresolvable spawn waited in the bounded pending path”失败，观测为
`descriptors=1 retries=0 drops=0`，且三枚弹 `visible && collidable`、缓存 `resources=1 liveRefs=3`。
定性：**不是产品缺陷，而是夹具把两种合法到达顺序当成了一种**——host 在 T0 广播终态 descriptor、
在 T0+1s 才回放被扣下的快照，80ms 时延下 descriptor 先到，于是客户端首次看到该弹时模板已可解析，
`retries` 合法地为 0（普通网下是快照先到，所以 `retries>=1` 恰好成立）。
修复：夹具改为**在 host 的定向发送路径上同时扣下终态 descriptor**，直到被扣下的快照回放之后再放行
（`holdTerminalDescriptors` / `InvokeDirectedSend` 走真实 `SendTo`，不是注入外来包）。
这样“弹先到、身份后到”的顺序被确定化，`retries >= 1` 重新具备牙齿，
且相比原来**更强**：先出现的是一枚完全没有资源身份的弹。

| run | 时延/丢包/重复 | 结果 |
| --- | --- | --- |
| `build/four-player/r5-weak80-t0302` | 80ms ±20ms / 3% / 2% | 顺序依赖导致的夹具失败（B 1 项），保留 |
| `build/four-player/r5-weak80-t0302b` | 80ms ±20ms / 3% / 2% | 四端 `infra=PASS product=PASS`；B `descriptors=2 retries=3 drops=0`，三枚弹 `visible && collidable`，`resources=1 liveRefs=3 pendingRefs=0`；A 端 replay 记录显示被扣的 1 个 `0x15` 在 27 个 `0x30` 之后放行 |
| `build/four-player/r5-weak150-t0302` | 150ms ±40ms / 3% / 2% | 四端 `infra=PASS product=PASS`；B `descriptors=2 retries=15 drops=0`，`resources=1 liveRefs=3 pendingRefs=0` |

### 4d. 弱网分层结果

定向请求-应答在 80ms 与 150ms（各含 3% 丢包、2% 重复、±25% 抖动）下**四端全部通过**，
且被扣下 owner 定义的一端始终：等待在**有界的 pending 路径**（`retries` 随时延自 3 升到 15、
`drops` 恒为 0）→ 收到定向 descriptor → 三枚弹成为真实可见可碰撞的原生弹 → 缓存恰为
一个资源、三条 live 引用、0 条 pending 引用。这正是计划 §8.6 “四端 T03 经普通/80/150ms”那一行，
T03 部分已满足；T04/T08 的分层验证仍未做。

## 5. 明确未做（不得当作已验证）

- 计划 §8.6 分层行的 **T04/T08**（含恢复 lane）在 80/150ms 下的验证未做（T03 已完成）；
- R5-E01/E02/E03（终态演出与资源回收时刻、Boss/换层/退出回收、ushort ID 耗尽显式错误）未实现；
- R5-P02 的**实机容量边界压力**（513 模板）未做：只在离线决策层、以及 T03-02 的真实单资源遥测上验证；
- M02 的真实 UDP 定向变体（受控乱序/重复走代理）未做。

## 6. 与既有记录的关系

- 上一增量（0x15 定向应答 + 有界 pending，协议 21）见
  [R5 descriptor/pending 记录](r5-descriptor-pending-2026-09-14.md)；两槽 mesh 见
  [R5 两槽 mesh 记录](r5-mesh-twoslot-2026-09-14.md)；死 owner 首增量见
  [R5 死 owner 记录](r5-dead-owner-2026-09-14.md)。
- 协议版本 21 → 22：R4 交付记录里的“协议 20”、上一增量的“协议 21”都是其历史时点的候选描述，
  未改写。R1 冻结基线（协议 17，SHA256 `0DBECB82…3E73`）与其只读记录不受影响。
- 全部失败 attempt、门禁目录、四端 run 目录原样保留（append-only）。
