# w12：血条「持续可见」逐帧占比判定通过 + 一处我引入的收尾回归

## 窗口

`build/native-621-robot-w12`，候选 = w11 同一份（`9384e06b` + `60456708` + `a6e67c3e` 的 `lit` 计数）。
夹具 `boss-presentation-robot-past-room`。`result.json` → **`status=PASS`，`failure=` 空**。

```
A  BOSS-FIXTURE boss health zero frame=7751 gun=狙击步枪 gunId=49 gunShots=1 fightSeconds=17.5
B  BOSS-FIXTURE client wait ... hp=380.0 → 94.0 → replica boss gone frame=24055 → post-kill hold 420
```

## 决定性读数：`lit=19065/19065`

客机 `BOSS-BAR` 四条（值变化时打印）：

```
rebuild visible=0 active=0/0/0 reg=0 dereg=0 clear=0 skipNoFlag=0    havers=0 lit=0/0
rebuild visible=0 active=0/0/0 reg=0 dereg=0 clear=0 skipNoFlag=1    havers=0 lit=0/0
rebuild visible=1 active=0/0/0 reg=1 dereg=0 clear=0 skipNoFlag=3074 havers=1
        hp=1195.0/1200.0 nhp=1195.0/1200.0 alive=1                 lit=0/1
prune   visible=0 active=1/0/0 reg=1 dereg=1 clear=0 skipNoFlag=3074 havers=0 lit=19065/19065
```

`lit=19065/19065` 是**严格相等**，而 `BossBarCountFrames`（`src/EtgMultiplayerBosses.cs:1884-1890`）
的 `else` 分支（`visible==0 且 IsActive`）也会给分子 +1。两者相等 ⇒ 该分支**从未执行**，
即分子里没有一帧来自「无可见 boss 却亮着」。19065 帧全部是 `visible>0` 的帧。

扣掉注册当帧（第 3 条 `lit=0/1`：注册发生在 `UpdateClientBossBars` 内，
原生 `LateUpdate` 当帧尚未跑，**原版同样如此**）：
**19064 / 19065 的「该有血条」帧血条亮着 = 99.995%**，唯一缺口是注册那一帧本身。

⇒ 「客机在整个 boss 战期间持续显示 boss 血条」**成立**。w11 的边界（只有一次 `active=1` 采样）由此关闭。

`skipNoFlag` 停在 3074（w9/w10 是 1936~3266 量级且伴随 `clear` 增长），本窗**一次都没有再增长**，
因为 `60456708` 去掉 `HasBeenEngaged` 门槛后，boss 入场即有 bit1。

## 一处必须写清楚的更正：`clear=0` 不是证据

w11/w12 的 `clear=0` **无信息量**：`9384e06b` 把 `ClearBossBars()` 调用连同
`bossBarClears++` 一起删掉了，计数器从此不再自增（`git show 9384e06b^` 有 `bossBarClears++`，
`git show 9384e06b` 没有）。因此「修复一成立」**不能**用 `clear=0` 论证。
真正的证据是：`havers=1` 在注册后**全程保持**（w9/w10 会反复归零），以及 `lit` 占比。

## 我自己引入的收尾回归（必须修，已修）

`prune` 那条 `active=1/0/0`、`havers=0`、`dereg=1` —— boss 已经注销，血条**仍然亮着**。

原生 `DeregisterBossHealthHaver`（`decompiled/GameUIBossHealthController.cs:219-236`）
只把 `m_healthHavers[num] = null` 并调 `UpdateBossHealth(barSprites[num], 0f)`；
后者在 `percent<=0` 且 `!m_barsActive` 之外的路径只做 `m_targetPercent=0` +
`m_cachedPercentHealths[index]=0`，**不清 `m_barsActive[0]`**。

原版靠 `HealthHaver.EndBossState`（`decompiled/HealthHaver.cs:965-996`）：
先 `DeregisterBossHealthHaver`，若房间内已无别的存活 boss，再连调三个
`DisableBossHealth()` —— 后者（`:266-277`）才把 `m_barsActive`/`m_cachedPercentHealths` 清零、
`tankSprite.IsVisible=false`。

客机副本的血量走 `ForceSetCurrentHealth`，**永不进 `Damaged()`** ⇒ 永不触发 `EndBossState`。
我上一处修复把每帧 `ClearBossBars()` 整个拿掉，等于连唯一的收尾路径一起拿掉了。
后果：`GameUIRoot.BossHealthBarVisible`（`decompiled/GameUIRoot.cs:230`）恒真 ⇒
`AmmoPickup.cs:108/143`、`EncounterTrackable.cs:278`、`PassiveItem.cs:283` 的拾取通知被永久抑制；
空血条与 tank 精灵也永久留在屏幕上。

**修法**：在 `visible` 落到空、且上一帧确实注册过 haver 时，代做原生那一步
（`DeregisterBossHealthHaver` 之后再 `ClearBossBars()`），并把 `bossBarClears` 接上计数。
`visible.Count > 0` 时仍只注销不收尾 —— 与原版 `EndBossState` 里「还有别的存活 boss 就 return」一致。

稳态不会反复触发：`visible` 空集合的 `signature` 是 `""`，清空后 `bossBarSignature` 也被写成 `""`，
下一帧 `removalsOnly && signature == bossBarSignature` 直接提前返回。

## 结论表

| 命题 | 判定 |
|---|---|
| 客机 boss 血条在整场战斗**持续可见** | **成立**（19064/19065 帧，缺口仅为注册当帧） |
| 血条位 bit1 不再依赖 `HasBeenEngaged` | **成立**（`skipNoFlag` 停 3074 不增，boss 入场即亮） |
| `clear=0` 证明「不再清空 haver」 | **不成立**（计数器已成死代码，不能作证） |
| boss 死后血条收起 | **w12 未成立**（`prune` 后仍 `active=1`），已修，待 w13 验证 |

## 边界

- 血条名称、位置、多段血条的视觉细节不在本轮范围。
- 弹幕可见与血条无关（走 0x77 / PAST-SCENE）。
- `lit` 只在 `UpdateClientBossBars` 被调用时累加；该函数在 boss 通道无帧时不跑，
  所以它衡量的是「有 boss 帧的期间」，不是整个游戏时长。
