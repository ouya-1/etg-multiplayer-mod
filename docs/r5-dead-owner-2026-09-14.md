# R5 首增量：死 owner 迟到弹丸（R1 保留 FAIL T03-02 已修复）

日期：2026-09-14
候选：**最终认定 `r4-8365be229951`**（协议 20 / recovery 3，build == deployed，profile 82 项）；
  首轮证据在 `r4-3a71b4deb5a1` 上取得，同样保留。
状态：**该保留 FAIL 已修复并四端实测通过**；R5 其余条目（两槽 mesh、descriptor 定向请求的显式用例、模板 pin 压力实跑）进行中。

## 1. 缺陷（R1 记录的真实产品 FAIL）

`tests/TestCaseActions.cs` 的 T03-02（`TestDungeonMechanicCases.cs:RunDeadOwnerCase`）：
主机先扣住首批 3 枚弹的网络包 → 用原生伤害杀掉 owner → 再投递这些包。
三个客户端必须仍然创建**真实的原生弹体**（可见 + 可碰撞 + 正确模板）。

旧产品路径的必然失败点（`src/EtgMultiplayerProjectiles.cs`）：
- `CreateRemoteProjectile` 只在 `enemyStates[owner].actor != null` 时解析模板；
- owner 死亡时 `HandleEnemyRemove` 立即 `enemyStates.Remove(id)` 并销毁/播放死亡视觉；
- 兜底缓存 `enemyBulletTemplates` 只在**一次成功的远端创建之后**才写入 → 死 owner 的**第一枚**弹
  永远进不了缓存，于是 `missingEnemyIds.Add(owner); return false;` —— 弹体缺失。

## 2. 修复（计划 8.2/8.5 的最小闭环，不复活 owner、不启用 AI）

1. **终态描述槽**（`EtgMultiplayerWorld.cs`）：新增有界 `deadEnemyGuids`（≤256，随层清理，
   `deadEnemyGuidEvictions` 计数）。`HandleEnemyRemove` 在移除任何东西之前先取 owner 的 guid：
   有 EnemyState 用 `state.guid`；只有延迟中的 spawn 包时用新增的
   `EnemyGuidFromSpawnPacket`（只读 guid 字段，不消费包），满足“墓碑即便 Spawn 未到也要写”。
2. **owner 无关的模板解析**（`EtgMultiplayerProjectiles.cs`）：`ResolveProjectilePrefab(state, null)`
   允许 owner 为空；`kind==0`（子弹银行）时改用 `ResolveEnemyTemplate(ownerId)`
   —— 先查 EnemyState.guid、再查终态槽，经 `EnemyDatabase.GetOrLoadByGuid(guid)` 取**预制体**
   （不 Instantiate、不跑 AI）作为 bullet bank 来源；`kind>=1`（枪/模块）本就不依赖 owner。
   解析结果照旧写入模板缓存，后续同 owner 的迟到弹走缓存。
3. **模板缓存不再“删一半 keys”**（计划 8.2 第 5 条）：`RememberBulletTemplate` 改为
   **pinned + LRU**——被 `remoteProjectiles`/`pendingProjectiles` 引用的模板键 pin 住不淘汰，
   其余按 `enemyBulletTemplateUse` 时间戳淘汰最久未用的一条；全部 pinned 时计
   `enemyBulletTemplatePinned` 作为背压显式上报，不静默换通用弹。

## 3. 实测证据（run `build/four-player/r5-deadowner1`，CaseSet T03-02，RoomSet all）

- A/B/C/D：`infra=PASS product=PASS`，各 1 项产品断言全过；
  四端日志均有 `PRODUCT-PASS all three exact native projectile bodies are visible and collidable`。
- B 端逐弹观测（原生 oracle）：
  `path=_SpawnManager/Projectiles/8x8_enemy_projectile_dark(Clone)/Sprite visible=True dangerous=True
   sprite=True renderer=True texture=True vertices=4 pixels=1`（3 枚）；
- 主机 A 端同一批弹：`8x8_enemy_projectile_dark(Clone)001/002/...`，同为 4 顶点、可见、危险
  —— **跨端模板同一性**（不是通用/隐藏弹兜底）。
- `missingEnemyIds` 相关日志 0 条（没有落到“缺定义请求”分支）。

## 3b. 终态停玩法（计划 8.5）同批补测

T03-02 追加了终态断言（`tests/TestDungeonMechanicCases.cs`，run `build/four-player/r5-deadowner4`）：
owner 终态后，客户端上
- `enemyStates` 中该实体**立即消失**（`state=gone`）；
- 复刻体（retiring visual，允许短留）**全部 Collider 处于禁用**（`colliders=off`）；
- `HealthHaver`/`BehaviorSpeculator` 均不处于启用（`actor=inert`）；
- 同时该 owner 的三枚迟到弹仍为真实原生弹体（可见/可碰撞）。
四端 B/C/D 两项产品断言全过（A 端保持 1 项）。这条把“立即停玩法”从“对象被销毁”升级为
**可测的原生事实**，并明确允许视觉迟退（与计划 8.5.3/8.5.4 的 RetiringVisual 一致）。
（首版断言要求“复刻体必须消失”，实测 `replica=present state=gone` 后按计划改为上述口径：
视觉迟退是设计，玩法残留才是缺陷。）

## 4. 与 R1 记录的关系

- R1 交付记录/关闭记录**保持原样**，未改写：T03-02 在 R1 期间确实是产品 FAIL。
  本次是 R5 批次按计划在其所属批次修复，并保留修复前的失败 attempt 作为反例证据。
- 同一批候选上 R4 门禁仍全绿（`R4_CONTRACT_FAILURES 0 cases=13`），T06-01 普通网/弱网四端全绿
  （见 `docs/r4-delivery-2026-09-14.md` §3），说明本增量未回退 R4。

## 5. R5 剩余（未完成，继续推进）

- 敌人终态立即停止玩法：**基础已补测**（见 §3b，state/colliders/health/AI 四项原生事实）；
  仍缺“取消该实体 pending create/snapshot 的显式计数”与“Boss 无匹配视觉入口也必须回收”。
- `PlayerMeshes` 两槽在途帧（计划 8.4）：**已完成并四端验证**（R5 第二增量）。
  反例先在候选 `r4-8365be229951` 上取得（`build/four-player/20260914-045216-959`，四端各 10 FAIL：
  N片2 被丢弃 → N 永不完成、提交后 superseded 残留 1920B、迟到旧片把显示从 seq 11 回退到 seq 10、
  冲突重复被静默接受并渲染成 beam、End 只释放 pending 槽且旧分片能复活 beam），
  随后按 8.4 七条重排 `HandlePlayerMesh`/`HandlePlayerMeshEnds`，在候选 `r5-5e48fbf34e75` 上
  普通网（`build/four-player/20260914-045626-996`）与 80ms±20/3%/2%dup（`20260914-050154-750`）四端全绿。
  详见 [R5 两槽 mesh 记录](r5-mesh-twoslot-2026-09-14.md)（含“676 项 smoke 套件对当前产品已不可用”的同批发现）。
- 迟到弹 descriptor 的**定向请求**与有界 pending（当前靠 guid 解析已覆盖 owner 已死的场景；
  “定义从未到达”的 pending 请求仍走 `missingEnemyIds`）。
- 模板容量压力用例（R5-P02：513 模板 + pinned 不被淘汰）与 M02 的真实 UDP 定向变体。
- 512 起点容量的**真实压力实测**（离线合同 + 四端实开）。
