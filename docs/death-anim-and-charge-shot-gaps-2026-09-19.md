# 两个已确认的联机表现缺口（2026-09-19）

> 承接 `code-review-and-animation-sync-coverage-2026-09-19.md`。用户实测反馈两条，均已在代码层定位到根因。

---

## 缺口一：非主机端很多怪物死亡动画不完整

### 现象
非主机看敌人死亡时，动画经常放一半、放错、或直接消失。

### 根因（代码确认）
敌人死亡描述符（`EnemyDeathDescriptor`，含权威端**实际选中的死亡 clip 变体/角度/尸体策略**）从主机发出时走的是 **一发即弃的 UDP 广播，没有重传**：

- 发送：`EtgMultiplayerMod.cs:2255` `BroadcastWorldPacket(BuildEnemyDeathPacket(...))` —— 不可靠，随 `0x10` 快照同一 tick 发出。
- 接收：`EtgMultiplayerMod.cs:2496-2503` —— 终端到达时 `pendingDeathDescriptors.TryGetValue(id, out descriptor)`，**拿不到就 `deathDescriptorMisses++`，然后 `ReplayEnemyDeathVisuals(st, null)`**。
- 回退：`EtgMultiplayerDeathFx.cs:307` —— 描述符为 null 时走 `FindDeathClip(actor, animator)` 的 legacy 顺序，注释自述"a lost death packet ... the legacy order is all that is left"。legacy 顺序对很多敌人**解析不出正确的死亡 clip**（方向变体/冻结/碎裂都依赖描述符里的权威决策），于是播错或放不完整。
- 还有一层放大：描述符 TTL 只有 5s（`DeathDescriptorTtl=5f`，`EtgMultiplayerMod.cs:488`），且 `MaxPendingDeathDescriptors=256`。战斗密集时快照洪峰 + UDP 丢包叠加，描述符常在终端之前到不了。

### 为什么"越打越常见"
死亡动画完整度**直接依赖描述符这单发 UDP 是否先到**。战斗越密 → 收包洪峰（见卡顿分析，recv/内核积压上升）→ 丢包越多 → `deathDescriptorMisses` 越高 → 越多敌人退化成 legacy/不完整死亡动画。这与卡顿是同一条收包压力链上的两个症状。

### 修复方向
1. **把 `EnemyDeathDescriptor` 从单发 UDP 升级为可靠投递**（走已存在的 `ReliableTransactionStream`，或至少随终端绑定重发到 ACK）。这是治本——让"权威选中的死亡变体"必然先于/随终端到达。
2. 终端到达但描述符未到时，**短暂挂起 terminal**（在 TTL 窗口内等描述符）而不是立刻回退 legacy；超时再回退并明确计数。
3. legacy 回退路径补全方向变体解析（即便无描述符，也按击杀角度/死因尽量选中正确 clip），降低回退时的观感损失。

---

## 缺口二：蓄力武器弹幕，队友视角看不到

### 现象
蓄力类武器（弓、弩、蓄力炮、光束等）发射的弹丸，在队友屏幕上看不到。

### 根因（代码确认）
玩家弹丸要进 `0x77 MsgPlayerShots` 才能被队友看到，但 `CaptureLocalPlayerShot`（`EtgMultiplayerPlayerShots.cs:137-147`）有一道**多重排除**，把蓄力/光束弹整类挡在门外：

```csharp
if (!sessionStarted || !LocalVitalsReady() || projectile == null || sprite == null
    || sprite.Collection == null || projectile.Owner != GameManager.Instance.PrimaryPlayer
    || projectile.GetComponent<BeamController>() != null || sprite is tk2dTiledSprite
    || localPlayerShots.ContainsKey(projectile)) return;
NetworkProjectile description = DescribePlayerShot(projectile);
if (description == null) return;
```

叠加四个具体原因：
1. **`BeamController` 无条件排除**：光束类（含大量蓄力光束武器：光束步枪、Disintegrator、Crescent Crossbow 蓄力光束等）整类被跳过（`PlayerMeshes.cs:249`、`PlayerShots.cs:142` 都排除）。**这是"蓄力看不到"最大的一块**——很多蓄力武器发的就是 beam。
2. **`tk2dTiledSprite` 排除**：部分蓄力/持续弹用平铺 sprite，同样被跳过。
3. **蓄力弹"提前生成、延迟就绪"**：蓄力帧就实例化弹丸，此刻 sprite 可能未激活/无 Collection（`sprite==null` / `sprite.Collection==null` / `!activeInHierarchy`，`:373` 只在 `activeInHierarchy` 时捕获）。捕获在这一帧 return，且**该弹丸对象此后不再补捕获**（无重试）→ 这颗蓄力弹永远不进 `0x77`。
4. **蓄力变体模板解析仍可能失败**：`DescribeGunShot` 确实会遍历 `module.chargeProjectiles`（`:95-99`，kind=2），接收端也能按 kind=2 取 `chargeProjectiles[variant].Projectile`（`EtgMultiplayerProjectiles.cs:520-521`）——**机制在**。但它要求 `PlayerShotSprite(sourcePrefab)` 非空且 collection/spriteId 匹配；蓄力 prefab 的 sprite 结构常与实发弹不一致 → `DescribePlayerShot` 返回 null → 丢弃。真实日志中 "Teammate projectile asset unresolved" 计数为 **0**，说明**主因是 1/2/3 的捕获期排除，而不是模板解析失败**。

接收端本身只画一个 sprite 影子（`ResolveProjectilePrefab` + `CreateRocketSprite`，`:408-425`），不会重演弹丸事件——所以只要发送端没把这颗弹丸收进 `0x77`，接收端就**完全没有**它的任何视觉。

敌人侧同理：`CaptureEnemyProjectile`（`EtgMultiplayerProjectiles.cs:117`）也排除 `BeamController`。

### 修复方向
1. **补一次"延迟捕获"**：对 sprite 未就绪的弹丸登记到 pending 列表，在 sprite ready/激活的后续帧重试 `CaptureLocalPlayerShot`，而不是当帧静默放弃。
2. **为 `BeamController` / `tk2dTiledSprite` 建独立同步通道**：它们的几何/朝向更新方式与普通弹丸不同，不能用同一 `NetworkProjectile` 帧格式；要么扩展 `0x77` 增加 beam/tiled 记录类型，要么用专门消息同步 beam 的起点/方向/长度/存活。
3. 蓄力弹模板匹配放宽：当 `chargeProjectiles` 的 prefab sprite 缺失时，退而按 `PickupObjectId + module + charge 等级` 直接定位变体，不依赖 sprite collection 精确匹配。

---

## 与既有文档的关系
- 卡顿主因：`nonhost-progressive-lag-analysis-2026-09-19.md`（命中重传雪球）。
- 这两条是**表现层缺口**，与卡顿共享"收包洪峰丢包"这条放大链，但根因独立：
  - 死亡动画 = 描述符**可靠性**不足（单发 UDP）。
  - 蓄力弹 = 捕获路径**覆盖不全**（蓄力/beam/tiled 被排除 + 无延迟补捕获）。
- 两者都应列入 P1 修复（不影响数值正确性，但直接是玩家观感）。
