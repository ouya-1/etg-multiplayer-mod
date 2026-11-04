# #368/#87/#91 Boss 具名 VFX：删掉 `skip = "boss"`，客机首次画出 `pound_vfx`（2026-11-04）

关联 [#368](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/368)、
[#87](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/87)、
[#91](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/91)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 一、问题

`src/EtgMultiplayerEnemyVfx.cs` 的 `EnemyVfxClassify` 里有一行：

```csharp
if (owner.healthHaver != null && owner.healthHaver.HasHealthBar) { skip = "boss"; return -1; }
```

它对**每一个** `HasHealthBar` 的敌人直接返回，于是 Boss 的具名 VFX 全部不进 0xD1 通道。
这一行挡住了**每一张 Boss 票**的「粒子/材质」格：#87 Mine Flayer 的三个池、
#91 Wallmonger 的 `pound_vfx`、#93 Dragun 的 `heart_burst`/`hand_poof_*`、
#94 Rat 的 `stomp` 震屏，客机永远拿不到。

## 二、静态核验：删它安不安全（独立 verifier，Opus）

结论「移除有明确风险（需同时扩排除表 + 复核帧事件让位）」，逐条：

| 问题 | 结论 |
|---|---|
| 客机按名字找池 | 是。`ReplayEnemyVfx:725` 用 `EnemyVfxResolveName` 在副本自己的 `OtherVFX`/`OtherScreenShake`（根+`ChildAnimator` 链）里按 `HashName` 反查；失败记 `enemyVfxUnresolved` 并 trace，不静默 |
| 副本 `AIAnimator` 被 `enabled=false` 会不会失效 | 不会。`decompiled/AIAnimator.cs:923` 的 `PlayVfx` 是普通方法，无 `enabled` 检查 |
| 谁会和通用通道双播 | **只有 Meduzi**：`EtgMultiplayerMeduziAnimation.cs:47-50` 全局 patch `PlayVfx/StopVfx`，转发该 GUID 的**任意**名字，客机 `EtgMultiplayerMeduziBodyAnimation.cs:240-241` 原样重放 ⇒ 名字级排除做不干净，必须整 GUID |
| 其它 Boss 专用通道 | Dragun 入场（`Instantiate` 粒子 prefab）、MineFlayer 拖尾、BeholsterCharge 眼睛/枪口（自建 `tk2dSprite`）、DemonWall 0xBE、Mimic 入场——**都不调 `AIAnimator.PlayVfx`**，不冲突 |
| 帧事件让位会不会丢 | 入场/死亡窗口里客机会打开 spriteAnimator 并 `Play(clip)`，`ProcessEvents` 会跑到 `EnemyVfxYieldFrameEvent`。它用的判据与主机捕获**是同一个函数** `EnemyVfxClassify`：主机能给出 id 的，客机就抑制并等那一条；给不出的两边都按原样播。所以删掉 boss 行不会造成「抑制了但收不到」——这一条是双向同判据 |
| 新的 `KillAll`（predeath）行为 | 只看 `ForceKillVfxOnPreDeath`。bundle 直读 366 个 `AIAnimator` 里**只有 `GunNut_Spectre` 为 true**，六个 Boss prefab 全为 false ⇒ Boss 不新增 predeath `DestroyAll` |

bundle 直读还确认：六个 Boss 的 `OtherVFX` 每一池都带 `anchorTransform`
（`MineFlayer` 3 个、`DraGun` 4 个、`AdvancedDraGun` 3 个、`DemonWall` 1 个），
所以客机重放走的是原生「按挂点生成」分支，不是 `specRigidbody.UnitCenter` 回退。

## 三、改动（产品 3 处、净 -2 行）

```csharp
// 删这一行
- if (owner.healthHaver != null && owner.healthHaver.HasHealthBar) { skip = "boss"; return -1; }
// 换整条 GUID 排除
+ if (actor.EnemyGuid == MeduziMuzzleGuid) return true;
// 计数与摘要里的 skip(boss=…) 随之删除（死代码）
```

没有新增表、没有改登记时机、没有新增协议字段、没有加防御分支。

## 四、原生双端读数（窗口 `native91vfxch-20261104`，两个真实 EtG.exe）

```
A  vfxCalls=2  names=pound_vfx   hostPool  pound_vfx plays=2 maxLive=1 samples=1331
B  vfxCalls=2                    clientPool pound_vfx plays=2 maxLive=1 samples=1134
```

**这是 Boss 具名 VFX 第一次在客机上画出东西。** 之前四个窗口（`native91vfx3`、
`native91audiofix4/5`）客机都是 `plays=0 maxLive=0`。

产品自己的 trace 两端对得上：

```
A 10:01:00.266 [enemy-vfx] tx id=0 guid=f3b04a06… kind=play name=pound_vfx src=f pools=1 anchored=1 live=1 rel=12,0
B 10:01:00.278 [enemy-vfx] replay id=0 guid=f3b04a06… kind=play name=pound_vfx pools=1 anchored=1 live=1 rel=12,-0.027
   lat=0ms late=0
A 10:01:07.165 tx …   B 10:01:07.195 replay … lat=31ms late=0
```

`replayed=2 unresolved=0 gone=0 failed=0`，`dyingNoted=1`（死亡表也在这条路径上生效）。

## 五、判据

1. **客机 `namedVfx`**（夹具）：从「只判量具装上」改为判**客机自己的池从 0 变正**
   （`BossPresentationWallmongerVfxPlays(pools) > 0`）。旧写法是给已知缺口发通行证。
2. **跨端 `cross_peer_named_vfx`**（`tests/analyze_wallmonger.py`）：主机 `hostPools` 里
   每个 `plays>0` 的池名，客机 `clientPools` 同名也必须 `plays>0`。时间不敏感项
   （比「画出来过哪些池、各几次」，不按帧号配对）。
3. `--self-test` 20 项控制全过；原来那条 `client-vfx-pool-empty-is-reading-only`
   改成 `client-vfx-pool-empty-is-a-gap`（旧基线是「产品整条通道没有」，现在它才是真缺口）。

窗口结果：

```
PASS_OFFLINE checks=55 failed=0 incomplete=0
crossPeerVfxpound_vfx = host=2 client=2
crossPeerAudio = multiset A=22 B=22
crossPeerDeath  eyes 5/5 shared 5, oil 12/12 shared 12
```

## 六、边界

- 这次只证明 **Wallmonger 战斗期**的 `pound_vfx` 两端一致。Mine Flayer / Dragun / Rat /
  MetalGearRat 的池**没有**在本窗出现，它们的格仍要各自的窗口。
- Meduzi 的整 GUID 排除是**新的行为约束**：它的具名 VFX 只走自己的 0xAD/专用通道。
  本窗没有 Meduzi，这条排除未在原生窗验证（静态依据是它的通道转发任意名字）。
- `GunNut_Spectre` 是唯一 `ForceKillVfxOnPreDeath=true` 的敌人，它的 predeath `DestroyAll`
  现在会经 0xD1 到客机——这是**新上线的行为**，本窗未覆盖。
- 清理：删 `build/_wm91compile`、`_wm91compile2`（各 65 MB）、`native91audiofix4-20261104`
  与 `native91vfx3-20261104`（各 52 MB）；保留 `native91vfxch-20261104`（53 MB，本轮新读数）
  与 `native91audiofix5-20261104`（52 MB，修复前对照）。
