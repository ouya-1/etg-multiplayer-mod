# #318 第 1 项 SFX 半边：`Play_BOSS_dragun_thunder_01` 已接入现有敌人通道（2026-11-03）

## 缺口

`DraGunDeathController.OnBossDeath`（`decompiled/DraGunDeathController.cs:41-47`）里直接调：

```csharp
private void OnBossDeath(Vector2 dir)
{
    base.behaviorSpeculator.enabled = false;
    GameManager.Instance.StartCoroutine(OnDeathExplosionsCR());
    AkSoundEngine.PostEvent("Play_BOSS_dragun_thunder_01", base.gameObject);
}
```

它不经过 authored audio 通道白名单的四个动画事件调用点（`tk2dSpriteAnimator.ProcessEvents` /
`WarpClipToLocalTime` / `AIActor.HandleAnimationEvent` / `AudioAnimatorListener.HandleAnimationEvent`），
所以客机上从来没有这声爆炸。

## 为什么不能"加第 5 个 site"

上一轮曾尝试给白名单加 site 5，**那条路是错的**，已在提交前回退。线上契约不允许：

| 位置 | 事实 |
|---|---|
| `src/EtgMultiplayerAuthoredAudioDelivery.cs:66-71` | `ValidEvent` 要求 `Site ∈ 1..6`；`Site <= 4` 是敌人通道且 `OwnerSlot` 必须为 0；`Site > 4` 一律按**枪 tenure** 校验收（`ValidGunIdentity` 解析 `s<slot>:g<gunId>:t<token>`） |
| 同文件 `:90-92` | `Site 5/6` 携带源端本地 slot，`Site 1..4` 必须留零 |
| `src/EtgMultiplayerAuthoredAudioCapture.cs:1000` | 主机侧 `ObserveAuthoredAudio` 直接 `site > 4` 拒收 |

site 5/6 已被**枪/鸭声道**占用（`AuthoredAudioPublishGunEvent(..., 5, ...)` / `..., 6, ...`）。
再加一个"第 5 个敌人 site"会与枪 tenure 的编码撞车。因此本轮改为**复用 site 3**。

## 实现

新文件 `src/EtgMultiplayerDragunThunderAudio.cs`，一个 prefix，不改任何既有调用点：

- 用 `prefix`（不是 transpiler 替换）：原生 `PostEvent` **照旧执行**，主机这一端必须自己听得到；
  prefix 只是把同一次调用**额外**登记成一条 authored audio 事实。没有 `__runOriginal`、没有跳过逻辑。
- 时机：`OnPreDeath` 在 `HealthHaver.Die` 里触发（`decompiled/HealthHaver.cs:864-867`），
  而 `Die` 只在 `currentHealth == 0f && Armor == 0f` 时进入（`:812-821`）——
  所以 prefix 里那句 `health.IsDead || GetCurrentHealth() <= 0f` 在正常击杀路径上必然为真。
- 归属：`source` 传 `actor`（`AIActor`），正好满足 site 3 的形状门
  `site == 3 ? !(source is AIActor)`（`:1001-1003`）；`AuthoredAudioSourceActor` 对 site 3
  返回 `source as AIActor`（`:936-939`）。
- 客机根本不跑这个控制器，`CaptureDragunThunder` 里仍保留 `if (IsClient) return` 作对称防御。
- 方法签名按**参数个数**解析（`OnBossDeath` 只有一个单参重载），本文件不写 `Vector2`
  ——切片夹具只带那几个 capture 文件，没有 Unity 的 `Vector2` 桩。

## 计数语义（独立核验指出并已修）

第一版在 `ObserveAuthoredAudio` **之前**无条件 `dragunThunderCaptured++`，那么当这一具没有
网络登记（`AuthoredAudioObservationAdmitted` 要求 `owner.state` 与 emitter 租约都在）时，
日志会声称"captured"，实际一条帧都不会发出去。已改成先判 `AuthoredAudioObservationAdmitted`，
不通过就走 `dragunThunderSkipped++` 并直接返回。

## 离线

`tests/test_authored_audio_capture.ps1`（切片夹具，首次把本文件纳入）：

```
SUMMARY checks=191 failures=0 skipped=0 blocked=0 uncovered=0
SUMMARY sites=4 failures=0 nativeUnityExecution=false
```

其中 4 条是本轮新增、且**调用的是产品静态方法**而不是桩副本：

| 测试 | 断言 |
|---|---|
| `dragun-thunder-captured-into-existing-site` | 捕获成一条，`eventName = Play_BOSS_dragun_thunder_01`，`site = 3`，owner id 对得上，且 `AkSoundEngine.calls == 0`（prefix 没有替原生发声） |
| `dragun-thunder-not-captured-while-alive` | 满血时不捕获 |
| `dragun-thunder-not-captured-on-client` | 客机不捕获 |
| `dragun-thunder-unnetworked-counts-as-skipped` | 未登记网络身份时 `captured=0 / skipped=1` |

产品编译：`COMPILE_EXIT=0`，`sources=386`，`NOT-DEPLOYED`。

顺带修掉一个**既有**夹具缺陷：`EnemyEnableHook` 在新 main 上多了一个 Old King 观察者，
夹具把它改写成 `OnOldKingEnemyEnabled` 却从没定义这个方法，导致整片编译 `CS1061`
（在我改动之前就红）。补了桩之后夹具才真正能跑。

## 验收边界（不勾 #318 第 1 项）

- **没有原生窗**。#318 的验收条款是「每一项至少一个原生窗证明客机侧真实呈现」，
  本轮只有离线证据，所以第 1 项**不勾**，票面仍 1/6。
- 音乐那半边（`SwitchToDragunTwo`）此前已由 0xCF 覆盖并有原生对照；本轮只补 SFX 半边。
- 没有验证客机端是否真的听到声音——离线断言只能证明"记录被正确地捕获成符合线上契约的形状"，
  不能替代 `AuthoredAudioPlayback` 在真实 Wwise 下的表现。
- `tests/test_authored_audio_mutation.ps1` 在本环境跑不起来（`tar: Cannot connect to C: resolve failed`），
  在**未改动的干净基线**上同样失败，属环境问题，不是本改动引入。该项记为 **BLOCKED**，未据此声称通过。

## 未使用 WINDOW

纯离线断言与原生日志静态阅读，没有跨序号/跨时间窗口配对。
