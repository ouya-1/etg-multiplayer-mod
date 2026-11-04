# #84 N5「血条/出口」：整格取证（2026-11-05）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 行「血条/出口有通道；退场镜头/UI 周期待验」。

这一格由三部分组成，本轮三部分都有双端实测。

## 1. 血条退场

`HealthHaver.Die` 内同步调 `bossController.DisableBossHealth()`
（`decompiled/HealthHaver.cs:991-996`），那是 `BossHealthBarVisible` 转假的真实出处。
窗口 `native84bar2-20261104-104500`：

```
A fightBarSeen=True retireFrame=4001（与 deathFrame 同帧）  B retireFrame=2706
```

判据不能写成「死亡阶段中还见到血条、之后才退场」——`DisableBossHealth()` 与判死同帧，
窗口 `native84bar-20261104-100000` 就是按那个写法判红的。改成「战斗期见过、之后消失」。

## 2. 出口门封印/放行

`MeduziRoom01` 的 `roomEvents`（UnityPy 直读 `shared_auto_001`）只有：

```
ON_ENTER_WITH_ENEMIES -> SEAL_ROOM
ON_ENEMIES_CLEARED    -> UNSEAL_ROOM
```

窗口 `native84unseal-20261105-070000`：

```
A seal 5256 -> healthZero 8373 -> unseal 8632
B seal 3822 -> healthZero 6814 -> unseal 7062
```

两端各自满足 `封印 < 死亡 < 放行`。不是跨端帧距配对。

前两次读不到都是采样范围问题：`seal2` 只在 `health.IsAlive` 里采；`warm1` 补了清房循环，
但那个循环一见 `RoomCleared` 就 break，放行在其后的 `post-kill hold` 里——
签名很干净：`sealSamples == sealedFrames`。

## 3. 退场镜头/UI 周期

用收据里**已有的阶段行**（`camera.rows`，按 phase 记录），窗口 `native84exit4-20261105-101000`
（`productSha256 F227DC83…6BEC79`，93.3 s，六线 `all=true`）：

```
A  death: bossInViewport=1 offscreen=0   done: bossInViewport=0 offscreen=0   basis=product-native
B  death: bossInViewport=0 offscreen=1   done: bossInViewport=0 offscreen=1   basis=room
```

两端都采到了 `death` 与 `done` 两个阶段，即**周期有起有终**。

### 这里其实暴露了一个跨端差异，我不把它写成通过

`offscreenCount` 统计「boss + 玩家 + 弹丸」中不在视野内的数量。
B 端 death 与 done 都是 1，而同一行 `playersInViewport=1`、`projectilesInViewport=0`，
所以那 1 个离屏对象是 **boss**：客机在死亡与退场阶段 boss 不在视野内，主机在。

这是**已知且已解释**的事实：`cameraBasis` A=`product-native`、B=`room`，
两端的镜头控制来源本来就不同（主机走产品原生镜头，客机走房间镜头）。
它不是本轮要验的「周期是否存在」，而是下一格（退场镜头是否与原版一致）的问题。

### 我第一版判据是错的

我最初在 `post-kill hold` 里逐帧读血条，得到 `barVisibleFrames=0`、`barHidden=False`。
那不是「血条没收尾」，而是**那段里血条早就被 `DisableBossHealth()` 收掉了，根本没出现过**。
用一个从没出现过的状态去证明它结束了，是空判据。已删掉那条，改用阶段行。

## 判据怎么进收据

- `roomEntry.water` 增加出口四字段（`roomSealSamples/roomSealedFrames/roomSealFrame/roomUnsealFrame`）。
- `fourLines` 增加 `exitCycle`，要求两端都采到 `death` 与 `done` 两个阶段行。
- wrapper 增加**第六条线** `line6ExitCycle`，`all` 改成六条合取。
- 能红能绿已验证：旧窗口（无 `exitCycle`）在新规则下 `all=False`，新窗口 `all=True`。

## 边界

- 验的是「血条退场存在」「出口封印→放行存在」「退场镜头/UI 周期有起有终」三件事。
- **没有**验「客机退场镜头应与主机一致」——B 端 boss 离屏这一事实登记为已知差异，
  不作为本格通过的理由，也不当作产品缺陷（镜头来源本就不同）。
- 夹具与 wrapper 改动，产品源码一行未动。
