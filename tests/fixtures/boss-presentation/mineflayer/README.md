# #87 Mine Flayer 表现夹具（boss-presentation/mineflayer）

- 票：[#87](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/87)「夺心魔 Mine Flayer：铃铛替身、倒计时与原生拖尾」
- 入口：`-etgm-projectile-instance boss-presentation-mineflayer`（wrapper：`tests/test_boss_presentation_mineflayer_native.ps1`）
- 驱动：`tests/RealPlayBossPresentationMineflayer.cs` + `tests/RealPlayBossPresentationMineflayerDrive.cs`
- 判据：`tests/RealPlayBossPresentationMineflayerRules.cs`（Unity-free；本目录 `rules-selftest.cs` 是它的离线正/负控）
- 复算：`tests/analyze_mineflayer.py`（`--selftest` 用合成正负控自检；带 outRoot 时复算两端收据）

## 一窗内的四个阶段（同一进程，串行）

| 阶段 | 驱动什么 | 判什么 |
|---|---|---|
| S1a `shell-natural` | 原版 `MineFlayerShellGameBehavior` 自己的 Disappear→Gone→Reappear 三态（泵 `SetDeltaTime/Upkeep/Update/ContinuousUpdate/EndContinuousUpdate`） | 铃铛创建（数量==`enemiesToSpawn`、guid、两端 id 集合/出生位置）、被选中（`m_myBell` wire id；自然轮不是铃铛死亡路径；锚点=被选中铃铛底部中心 + `(-6,-2)` 像素换算后的单位偏移，原版自己 `DoReposition` 时只记 repositioned、不判锚点）、销毁（全体死亡、清表、两端退役） |
| S1b `shell-early` | 同上；Gone 时只对原版自己选中的那只铃铛（`m_myBell`）施加一次真实 `HealthHaver.ApplyDamage(1e10,"Bell Death")` | 选中身份的可观测后果：`m_correctBellHit`（必须在 `EndContinuousUpdate` 之前读，它自己会复位）、Gone 比天然轮短、锚点仍在同一只上 |
| S2 `countdown-mines` | 真实 `MineFlayerMineSeeking1` 在真实 `AIBulletBank` 上开火，地雷由原版自己的 `AIActor.Spawn` 落地 | 倒计时跟随该次实际对象：逐地雷 actor id 的 0xAD `$etgm-mine-flayer/countdown/` part，客机 spriteId/位置跟随、不串线、随 actor 退休 |
| S3 `trail-waves` | 真实 `MineFlayerSoundWaves1` 的 `bounce` 弹（原版自己在首撞后 `TrailRendererController.Stop()`） | 原生拖尾：0xBC 宿主捕获 `(id,sequence,顶点数)` 与客机 `Drawn` 相等、流 id ⊆ 宿主、ended 后 Dispose |

## 明确不判（UNCOVERED，见 cases/实例记录）

- `product-gap:mineflayer-bell-selection-no-channel`：`m_myBell` 是主机本地随机，无线上字段；只按锚点/集合间接判。
- `product-gap:replica-frozen-behaviour`：客机复制体 MonoBehaviour 全关，铃铛自身行为表现不判。
- `product-gap:client-boss-intro-gull-only`：客机 Boss 入场只对 Gatling Gull 放开。
- `channel-absent:bells-vfx-audio`：铃铛受击/死亡 VFX 与音效无专用通道。
- **地雷转敌人归 #59**：本驱动只把它当前置 `preconditionMineActors`，不重复判据。
- 性能轴不在票面关闭条件内。

## 边界

- 不改 `src/`；不改 prefab/资源；不关伤害/碰撞/特效；不造铃铛、不造弹、不造子对象。
- 血量口径：#314 唯一口径（上限 100、掉血不补，只走 `RequestFixtureHealth`）。
- `productAcceptance=false`、`issueClosureEligible=false`：原生窗口里出的是证据，不是产品验收。
