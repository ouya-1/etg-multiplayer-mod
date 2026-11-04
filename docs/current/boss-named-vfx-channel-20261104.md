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

判据建在**调用点**，不建在池的存活读数上。原因有实测：`AIAnimator.Update` 每帧调
`vfxPool.RemoveDespawnedVfx()`（`decompiled/AIAnimator.cs:436-439`），放完即回收的特效
在下一次采样前就离开 `m_spawnedObjects`。Mine Flayer 窗 `native87vfxch` 里主机 `PlayVfx`
4 次、三个池 `maxLive`/`maxTracked` **全程 0**；Wallmonger 的 `pound_vfx` 只是恰好活得比
一帧久才读得到。所以判据用 `vfxCallCounts`（同名调用次数），池读数照发但只作读数。

1. **跨端 `cross_peer_named_vfx`**（`tests/analyze_wallmonger.py`）：主机 `vfxCallCounts` 里
   每个 `>0` 的名字，客机同名也要 `>0`。时间不敏感项（比「画过哪些具名 VFX」，不按帧号配对）。
2. **#87** `analyze_mineflayer.py` 新增同一条 `client replayed every named VFX the authority played`。
3. **客机夹具判据**（Wallmonger）不再只判量具装上，改为「量具装上且客机确有重放」。
4. `--self-test`：Wallmonger 20 项、Mine Flayer 12 项全过；原来「客机池空算 reading-only」
   的控制改成「客机一次没重放就是缺口」，必须红。

判据能分得开：修复前窗口 `native87pv4` 现在**红**（`client=[] missing=[bong,poof,shoot]`），
修复后 `native87vfxch` **绿**（两端 `poof×2 bong×1 shoot×1`）。

### 两个窗口的读数

Wallmonger（`native91vfxch-20261104`）：

```
PASS_OFFLINE checks=55 failed=0 incomplete=0
crossPeerVfx = A=[('pound_vfx', 2)] B=[('pound_vfx', 2)]
crossPeerAudio = multiset A=22 B=22
crossPeerDeath  eyes 5/5 shared 5, oil 12/12 shared 12
```

Mine Flayer（`native87vfxch-20261104`，三个池第一次进跨端判据）：

```
PASS_NATIVE checks=60 failed=0
A: calls=4  poof=2 bong=1 shoot=1    pools maxLive/maxTracked 全 0
B: calls=4  poof=2 bong=1 shoot=1    pools maxLive/maxTracked 全 0
产品 trace B: replay poof×2 bong×1 shoot×1，unresolved=0 gone=0 failed=0
```

## 六、边界

- 这次证明 **Wallmonger 战斗期**的 `pound_vfx` 与 **Mine Flayer 的 `poof`/`bong`/`shoot`**
  两端一致。Dragun / Rat / MetalGearRat 的池**没有**在本轮任何窗口出现，它们的格仍要各自开窗。
- Meduzi 的整 GUID 排除是**新的行为约束**：它的具名 VFX 只走自己的 0xAD/专用通道。
  本窗没有 Meduzi，这条排除未在原生窗验证（静态依据是它的通道转发任意名字）。
- `GunNut_Spectre` 是唯一 `ForceKillVfxOnPreDeath=true` 的敌人，它的 predeath `DestroyAll`
  现在会经 0xD1 到客机——这是**新上线的行为**，本窗未覆盖。
- 清理：删 `build/_wm91compile`、`_wm91compile2`（各 65 MB）、`native91audiofix4-20261104`
  与 `native91vfx3-20261104`（各 52 MB）；保留 `native91vfxch-20261104`、`native87vfxch-20261104`
  （本轮新读数）、`native87pv4-20261107-021500`（修复前对照，跨端判据在它上面是红的）
  与 `native91audiofix5-20261104`（修复前的音效窗）。
