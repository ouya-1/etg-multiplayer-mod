# 枪械与道具联机审查（2026-11-23）

基线 `origin/main` `51b8421b`，终态 `572bece3`（compat335/wire255）。对照中文 Wiki《联机实现地图》与 `decompiled/` 反编译源码审查多人联机枪械与道具相关的损坏、不一致、低效及废弃代码，分 5 张 Issue 与 5 个对应 PR 合入 `main` 并按离线验收闭环（实机联机勾选保留待实机验证）：

| Issue | 对应 PR（合入 commit） | 修复子范围 | 离线与基线负控验证 |
|---|---|---|---|
| [#1387](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1387) | [PR #1388](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1388)（`6f30b9fb`） | Dark Marker（`274`）`MatterAntimatter` 线程静态 `pendingPlayerExplosionSource` 泄漏（补 `Postfix` + `finally` + 第 8 参数 `object source`）；`InstantProjectileEffectModifier` 延迟 1 帧空引用护栏；Big Shotgun（`601`）负整数房间基坐标被 `BitConverter.ToSingle` 当 `NaN` 拒包；`EtgMultiplayerBigShotgunPresentation` / `Wire` / `Combat` 冗余分配与死计数器清理 | 551 源 0 错误；`test_big_shotgun_presentation.ps1` 19/19；当前 6/6 PASS、基线 `51b8421b` 负控通过（3/4 勾选） |
| [#1389](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1389) | [PR #1391](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1391)（`ebf40f7d`） | 双持副枪精灵动画帧变化在 `WriteWeaponFooter` 误刷切枪脉冲且 `SameWeaponIdentity` 漏比对副枪身份字节（`40..41, 44..47, 56..57`）；空手玩家身体染色同步跳出 `if (gun != null)`；`TickRemoteGunChildPresentation` 首帧绕过两阶段延迟激活及 `TryCreateRenderOnlyChild` 异常泄漏；`ReplayRemoteGunFire/Reload` 与 `StartRemoteGunPresentation` 传入 `[0,360)` 旋转角致右下象限 `(270,360)` 枪口 VFX 倒置；移除未接线 `IngestWeaponDescriptorRequest`、补 `descriptorRequestsAnswered++` 与 `DisposeAllRemoteGunVisuals` 复用列表 | 551 源 0 错误；`DualWield` 25/25、`Presentation` 104/104、`test_gun_vfx_batch.ps1` 73/73；当前 PASS、基线 `6f30b9fb` 负控通过（3/4 勾选） |
| [#1392](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1392) | [PR #1393](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1393)（`beac5f0d`） | `HandleActiveItemUsed` 迟到分支 `!ackPending` 护栏与 `RememberActiveItemAnswer` 持久化 `Executed` 回执 `flags`；`ClearActiveItemState` 复位客机 `damageCreditApplied*`、新局 `seq == 1` 清空 `lifeOrbAckRing`、`HandleDamageCredit` 幽灵态推进 `damageCreditAppliedTotal` 不积攒死后伤害充能；`TickSuperhot` `moveSpeed > 0.0001f` 除零护栏；`FoldingTablePrePrefix/Postfix` 仅主机执行避免客机全场景扫描与 `tablesBeforeFoldingEffect` 驻留 | 551 源 0 错误；`test_teleporter_prototype.ps1` 333/333、`test_active_item_authority.ps1` 342 项 20 用例；当前 PASS、基线 `ebf40f7d` 负控通过（3/4 勾选） |
| [#1394](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1394) | [PR #1395](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1395)（`72daddfb`） | `ReadCompanionProxySettings` 改从 `BehaviorSpeculator.MovementBehaviors` 提取 `CompanionFollowPlayerBehavior` 跟随参数；`DriveCompanionOrbital` 瞬移同步重置 `average` 与 `proxy.orbitAverage`；`TryResolveSourceLessOrbitalOwner` 保留已识别不可上线 `itemId` 且池化清空 `entry.target`；`SameMeshFragment` 顶点量化改用 `Mathf.RoundToInt` 且 `ServiceLocalPlayerMesh` 分片向上取整；`PlayerBurnBurstRadialPrefix` 改用 10 强类型参数消装箱；`TickSpectreHost` 记录 `enteredAt` 使 2.5s 空闲停发守卫生效 | 551 源 0 错误；`test_companion_lute_buff.ps1` 45/45、`test_companion_source_flip.ps1` 147/147、`test_companion_hover_pose_wire.ps1`、`test_player_burn_burst_wiring.ps1` 39/39、`test_player_mesh_lease_temp.ps1`；当前 PASS、基线 `beac5f0d` 负控通过（3/4 勾选） |
| [#1396](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1396) | [PR #1397](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1397)（`572bece3`） | `DecodePickupState` 允许合法的 `mergedId == 0`（Magic Lamp `magic_lamp`）胶带融合枪并校验 `mergedCount <= 16 && (state.kind == 1 || mergedCount == 0)`；`DestroyGroundPickup` 增加 `LocalGameReclaimed(pickup)` 守卫防误毁已收回玩家手中的投枪；`EtgMultiplayerDropInfoPanel` 4 处右内边距扣减乘 `scale` 对齐预排版 `layoutWidth`；移除 `EtgMultiplayerWorld.cs:906` 重复 `MsgBlankUsed` 死分支 | 551 源 0 错误；`test_dropinfo_details.ps1` 54/54、`test_v04_retransmit.ps1` 48/48、`test_pickup_session_reset.ps1` 8/8；当前 PASS、基线 `72daddfb` 负控通过（3/4 勾选） |

以上五票已随 v0.336.0 测试版（#1408/Release15/tag`v0.336.0`）发布，但实机验收仍缺，发行不等于全量武器/道具同步完成。

## [#3528 客机布雷与投弹落点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3528)（2026-12-26）

基线 `ff79cc82a`。原版 `DoSpawn` 已对齐精灵，客机 0xE1 请求发送物体原点。主机再按中心对齐，导致感应雷的触发原点从 (9.5625, 19.5625) 变为 (9.125, 19.125)。原版按原点测距、按精灵中心爆炸。主机现直接在请求原点生成。

[定向回归](../../etg-test-lab/offline/Gameplay/test_decoy_authoritative_entity_sync.ps1) 在旧基线复现上述偏移。用原版初始精灵中心偏移检查感应雷、炸弹、冰冻炸弹、集束地雷，覆盖直接放置和投掷后取位，另验诱饵按中心对齐。修复后 75/75，BuildOnly 和单并发 Core 11/11 通过。仅离线，未验实机命中，未用 WINDOW。

## [#3585 队友共享治疗特效](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3585)（2026-12-26）

原版给存活角色回血后在该角色播放道具的治疗特效。联机接收端原先只结算血量。现沿用每次使用的去重记录，按原版零偏移播放一次。

[定向回归](../../etg-test-lab/offline/Gameplay/test_t3_p3_w20_10.ps1) 在旧基线复现漏播，修复后通过，覆盖重复结果、幽灵、未加载后重试和无特效配置。BuildOnly、单并发 Core、主动道具与会话回归通过。仅离线，实机画面未验，未用 WINDOW。

## [#3591 客机逃生绳的移动与击退保护](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3591)（2026-12-26）

客机用逃生绳时由主机选房，发起者收到有效结果后自行传送。原先只调用传送，漏掉了原版 `EscapeRoom` 对自身的两个动作。现发起移动后清零刚体速度，调用原生接口给予 1 秒击退保护。重复结果保留玩家的新速度，保护也只触发一次。

[离线回归](../../etg-test-lab/offline/Gameplay/test_t3_p3_w20_10.ps1) 在旧基线复现速度残留，只补清速时仍缺保护。修复后通过，覆盖无效房间后重试、主机、其他客机和重放。BuildOnly、单并发 Core、主动道具与压力回归通过。R18A 首次因夹具仍要求兼容版本 415 报 `FAIL protocol`，按主线 417 更新预期后通过。仅离线验证调用及参数，实机未验，未用 WINDOW。

## [#3597 客机折叠桌使用音效](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3597)（2026-12-26）

客机接管折叠桌使用时跳过了原版的放桌音效。现在发起者提交摆放请求后，在道具自身对象上调用一次 `Play_ITM_Folding_Table_Use_01`。主机、使用者不符和缺少桌子预制体时仍走原生逻辑。

[离线回归](../../etg-test-lab/offline/Gameplay/test_t3_p3_w20_10.ps1) 在旧基线复现漏发，修复后核对了请求次数与落点、事件名、发送次数和对象。BuildOnly 与单并发 Core 通过。实机听感未验，未用 WINDOW。

## [#3600 客机 Melted Rock 使用音效](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3600)（2026-12-26）

房内有尸体时，客机接管使用会跳过原版的本地音效。现在每次提交尸爆请求后，向道具自身发送一次 `Play_OBJ_dead_again_01`。主机与空房放行原生逻辑。#6 的远端爆炸声仍待核实。

[R29-B](../../etg-test-lab/offline/Gameplay/test_r29_b_playerexplosiondam.ps1) 在旧版四次使用均复现漏发。修复后核对了事件名、调用次数、发声对象、原生放行和重复回执。共用夹具的 R32-C、BuildOnly 与单并发 Core 通过。实机听感未验，未用 WINDOW。

## [#3609 客机 Aged Bell 本地闪白反馈](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3609)（2026-12-26）

基线 4fa8181ca。Aged Bell 的实际资源 FlashScreen=1，原版 AffectEnemiesInRadiusItem.DoEffect 在 FlashScreen 分支以 0.1f, Color.white, reverse=true, hold=0.1f 调用白闪。客户端 managed radial 前缀在提交请求后跳过该基类，客机因此缺少本地反馈。

ActiveItemRadialControlPrefix 现在在客户端发起 managed radial use 时按实例的 FlashScreen 只调用一次原版参数。主机原生路径继续由基类处理，结果回放与重试不再触发白闪。

[定向回归](../../etg-test-lab/offline/Gameplay/test_r3_active_remaining_sync.ps1) 在旧源码夹具中复现 FAIL managed radial client flashes once before submission，修复后 SUMMARY checks=443 failures=0 wire=255 nativeUnityExecution=false。BuildOnly、单并发 Core 与本轮定向回归均已通过。仅离线，实机画面未验，未用 WINDOW。
