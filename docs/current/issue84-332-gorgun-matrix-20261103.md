# #84 / #332 Gorgun 矩阵进度（2026-11-03）

**勾选位置说明**：#84 已于 2026-10-27 并入 #332，按合并规则「之后的实现、证据与勾选在
总票上进行」，本轮这四格的**判据与证据在此记录**，#84 票面的勾选属于位置错误，
正确口径是 #332 子项 #84 仍未完成。

## 本轮勾选的四格（依据）

| 格 | 判据 | 证据窗口 |
|---|---|---|
| 入场 N1 音效/音乐 | `SwitchToBossMusic` 捕获 + B 端实际播放并停止，起点 Δt=56.1 ms、停点 Δt=26.4 ms（STRICT） | `i84-sixdim3-20261103` |
| 入场 N1 镜头/UI | card / bar / `IsInputOverridden` / `PreventPausing` 四项两端全真 | `i84-n1input-20261103` |
| 战斗 N2 镜头/UI（半格） | 战斗期血条 A 603 帧 / B 304 帧 | `i84-n2bar3-20261103` |
| 死亡 N4 音效/音乐 | `deathFrame == musicStopFrame == 4262`（STRICT） | `i84-sixdim3-20261103` |

## 矩阵现状（9/34）

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕 | 镜头/UI | 音效/音乐 |
|---|---|---|---|---|---|---|
| 入场 N1 | ✅ | — | — | — | ✅ | ✅ |
| 战斗 N2 | — | ✅ | — | — | ✅（仅血条半格） | — |
| 转阶段 N3 | — | — | — | — | — | — |
| 死亡 N4 | ✅ | — | ✅ | — | — | ✅ |
| 退场 N5 | — | — | — | — | — | — |

## 为什么 N3 / N5 仍是 0

这两行在 arena 用例里**没有任何采样点**，不是「测了没通过」：

- N3「转阶段」的镜头/UI 要读 `CameraController` 的运镜状态，而当前夹具的
  `BossPresentationGorgunRoomEntryCameraView` 只回答「相机被谁拥有」，不回答「运镜做了什么」。
  真正要判的是 dive→surface 期间镜头是否跟随，需要新的采样设计。
- N5「退场」的实体退休在 B 端已有 `replica retired after the death show`（`peersSync` 组，已通过），
  但 A 端的「尸体末态 / 遗留对象 / 材质残留」三类没有独立判据；`children.seen=false` 说明
  附属对象通道在这个 arena 里根本没被触发，不能拿它判定 N5。

按项目规则不为「理论上更稳」加代码，也不把「没采」写成「没通过」。要继续推进 N3/N5，
需要先设计对应的采样点，再跑窗口。

## 六个量具出口（可复用到其他 boss 夹具）

```
GameUIRoot.Instance.BossHealthBarVisible                    UI：血条
m_extantBosscard.bossSprite.IsVisible                       UI：Boss 卡
PlayerController.IsInputOverridden                          UI：入场锁输入（GenericIntroDoer.cs:572）
GameManager.Instance.PreventPausing                         UI：暂停抑制（:575）
SwitchToBossMusic / EndBossMusic 调用点前缀                  音乐起停（时刻 + 曲目名）
AkSoundEngine.PostEvent 前缀 + 发射器父链归属                 音效（只数这一场 boss）
```

音乐起停是**时间敏感**项，配对必须用 `MUSIC-TRACE utc`（STRICT），不能用帧号——两端帧原点不同。
UI 与音效属非时间敏感项，可用窗口配对，但本轮所有读数都是同一窗口内两端各自成立，未用保守窗口。
