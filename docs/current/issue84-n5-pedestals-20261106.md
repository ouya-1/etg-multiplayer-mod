# #84 N5「遗留对象/奖励关联物」：Boss 奖励基座的双端读数（2026-11-06）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 行「遗留对象/奖励关联物及回收待验」。

这一格此前一直是**零采样**：夹具里没有一处读 `RewardPedestal`，
所以票面只能写「待验」。本轮补上量具并在真 boss 房取到读数。

## 一、原版会 spawn 什么（先读源码）

`decompiled/Dungeonator/RoomHandler.cs` 的 `HandleBossClearReward` 里有**三处**
`RewardPedestal.Spawn`：

| 行 | 条件 | 是否置 `IsBossRewardPedestal` |
|---|---|---|
| `:1446` | `tilesetId != FORGE` | **true** |
| `:1467` | 仅 `DoubleBeholsterRoom01`（Meduzi 不会走） | true |
| `:1492` | 无伤清场且 `BossMasteryTokenItemId >= 0`（Master Round） | **false** |

第三处（`:1492` spawn、`:1499` 赋 `contents`）**不置**那个标志——它是靠 `contents` 是精通代币来认的，这正是
`src/EtgMultiplayerWorldLoot.cs:802-809` 那条注释说的「线上实测它不带这个标志」。

`RewardPedestal.Spawn`（`:117` 的 `UnityEngine.Object.Instantiate`）直接建到场景根，所以采样只能全局找。

## 二、量具

`BossPresentationGorgunSamplePedestals()`（只读）：

```csharp
RewardPedestal[] all = UnityEngine.Object.FindObjectsOfType<RewardPedestal>();
// 逐个数：总数、IsBossRewardPedestal、contents 是否为精通代币、
//         pickedUp、contents 是否存在、首帧、清房后首帧、名字
```

挂在 `SampleExitCycle()` 里——和上一轮修遗留循环量具同一条教训：**挂在两端都走的公开出口**，
不逐个补调用点。本轮第一次跑 `native84ped2` 时字段全 `None`，原因是那份收据是
room 流程另一处构造的、我只加进了 arena 的 `audioMusic`；已改到 room 收据的 `water` 段。

## 三、读数（窗口 `native84ped4-20261106-025000`，七线全通）

```
A  pedestalSeen=1  bossFlag=1  mastery=0  pickedUp=0  withContents=1
   firstFrame=7342  roomUnsealFrame=7342   names=['Boss_Reward_Pedestal(Clone)']
B  pedestalSeen=1  bossFlag=0  mastery=0  pickedUp=0  withContents=1
   firstFrame=6288  roomUnsealFrame=6203   names=['Boss_Reward_Pedestal(Clone)']
```

### 两端都只有**一个**基座，都没有遗留、都带内容

- `pedestalSeen=1` 两端相同：不是「客机多出一个副本」也不是「客机没有」。
- `pickedUp=0`、`withContents=1`：基座仍在场、内容仍在，没有被提前取走或清空。
- A 的首帧 `7342` **正好等于它的 `roomUnsealFrame`** —— 基座与放行同帧出现，
  符合 `ON_ENEMIES_CLEARED → HandleRoomClearReward → Spawn` 的顺序。

### `bossFlag` 两端不同，这是产品的设计而不是缺陷

```
A（原生）  IsBossRewardPedestal = true      → 原版自己置的（`:1447`）
B（副本）  IsBossRewardPedestal = false
```

产品日志两侧各有一条对应记录：

```
A  Boss pedestal distributed id=79 at (129.2, 34.0)     ← 主机把基座分发出去
B  PEDESTAL-VIEW net=2 item=122                          ← 客机建的是产品**视图**基座
```

物品 id 不同（79 vs 122）不是错位：`src/EtgMultiplayerWorldLoot.cs:52-60` 明确写了
**Master Round 不重掷**，而普通 Boss 奖励会给远端各自重掷一份；这里 122 就是客机那份
独立抽出的奖励。客机的基座是产品 `Instantiate` 的视图对象，不经过原生
`HandleBossClearReward`，所以它当然不带原生那个标志。

**这一条不判为缺陷**：该标志是原版用来区分「主基座 vs 其它基座」的内部记号，
产品在客机侧用自己的 `CreatePedestalPickup`/`pedestalVariant` 记账，不依赖它。
若哪天产品需要读这个标志而副本上没有，那才是缺陷；当前代码路径不读。

### Master Round 这一局没出现

`pedestalMastery=0` 两端一致，且全场只有一个基座 —— 说明这一局没有触发无伤清场的
Master Round 基座（`:1439` 的 `flag2` 要求 `!PlayerHasTakenDamageInThisRoom`）。
这是**本窗的样本情况**，不是「Master Round 不工作」的证据；那一半仍然缺证。

## 四、结论

| 问 | 结论 |
|---|---|
| 清房后基座在两端的对象数 | 各 1 个，**无双出、无缺失** |
| 有没有遗留/提前回收 | `pickedUp=0`、`contents` 都在，**无遗留问题** |
| 客机基座是否由产品建 | 是（`PEDESTAL-VIEW net=2 item=122`），物品为客机个人化重掷 |
| `bossFlag` 两端不同是否缺陷 | **不是**，见上 |

这一格按「Boss 奖励基座的对象与回收在两端都正确」判**通过**。

## 五、独立核验

这一轮的核验代理**超预算且只回了开场白**（16 次调用、没有任何 verdict 文本），
按规则它不构成核验，不能记 `confirmed`。五条断言改由我**逐条自查源码**，行号已逐个 `sed` 打印核对：

```
RoomHandler.cs:1446  RewardPedestal.Spawn(component, zero, this)
RoomHandler.cs:1447  rewardPedestal.IsBossRewardPedestal = true
RoomHandler.cs:1467  RewardPedestal.Spawn(...)   ← DoubleBeholster 分支
RoomHandler.cs:1468  rewardPedestal2.IsBossRewardPedestal = true
RoomHandler.cs:1492  RewardPedestal.Spawn(component, zero, this)   ← Master Round
RoomHandler.cs:1499  rewardPedestal3.contents = ...BossMasteryTokenItemId
RewardPedestal.cs:117  UnityEngine.Object.Instantiate(...)         ← 不挂父级
EtgMultiplayerWorldLoot.cs:52-60   Master Round 不重掷
EtgMultiplayerWorldLoot.cs:806-809 IsBossRewardPedestal || masteryPedestal || bossRewardRooms
```

自查中**改掉一处错**：我原先写 Master Round 的 spawn 在 `:1494`，实际 `:1492`
（`:1494` 是 `data[zero + IntVector2.Right].isOccupied = true`）。已改。

因此本节的状态是：**五条断言经编排方自查成立，但没有独立第三方核验**。
按项目规则，这不足以把「静态正确」升格为「已验」——不过本格的结论主要建立在
**运行时读数**（`ped4` 两端各 1 个基座）之上，源码只是解释 `bossFlag` 差异，不单独承担验收。

## 六、边界

- **Master Round 那一路本轮没样本**：本局无伤判定没成立，所以 `:1492` 那条
  不置标志的基座没出现。产品对它的处理（`src/EtgMultiplayerWorldLoot.cs:806-809`
  的 `masteryPedestal`）因此**未在本窗被走到**，不能算验过。
- 判的是「对象存在性/数量/内容/是否被取走」，**不判**玩家真的走过去捡起来之后
  两端的结算一致性——那要驱动交互，本轮没做。
- `pedestalAfterClearFrame` 本窗仍可能是 -1：房间流程不订阅 `OnEnemiesCleared`，
  我改用房间**放行帧**当清房锚点；A 的 `firstFrame` 与 `unsealFrame` 同帧已经说明时序，
  这个字段只是留作以后对比用。
- 本轮只改夹具；**产品源码一行未动**。
