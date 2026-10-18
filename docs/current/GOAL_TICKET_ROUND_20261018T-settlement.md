# 票收口 T 轮 — #49 通过关票；#52/#57/#59 驱动缺陷定位与修复（2026-10-18）

本轮从 S 轮接续。用户在中途要求「手上几个完成后先暂停 goal」，因此本文件是本轮
**暂停点交接**，不是终点。

## 一、本轮的票结论

| 票 | 状态 | 关键读数 / 证据 |
|---|---|---|
| **#49** | **通过（已关闭）** | Motion `native49p` + Performance `native49o`，**同一冻结身份 `0141d1e2`**。A 957/0 与 2660/0、B 各 14/0，`uncoveredCount=0`、`unobservedCount=0`、`harnessFailed=false`、`frameDrops=0`。客机 144/144 id 全到（`missing` 空），`onScreenSamples=46276`。帧耗时 p50 16.59 / p95 19.34 / p99 20.87 / max 235.89 ms。评论 4994 |
| #52 | 未收口 | 三个驱动已并入 main、离线 75 项过，**未跑原生**；静态审计另发现 2 条确认缺陷（见四） |
| #57 | 未收口 | 驱动已并入 main 并修掉 3 条确认缺陷（`e46406b`），离线 73/0；**未跑原生** |
| #59 | 未收口 | 驱动已并入 main、离线 49/0；审计发现 4 条缺陷，修复代理在途；**未跑原生** |
| #78 | 退回修正（上轮） | 客机 boss 入场演出晚约 2.5 s；身体动画/附属对象/粒子三项有同相位证据；音效维度静图判不了 |

## 二、#49 本轮定位并修掉的 10 处驱动/夹具缺陷（都不改产品）

1. EnemyDatabase 发现键误用脚本类名茎 `LeadMaidenSustain`（敌人名是 `LeadMaiden`）。
2. fireTick 期望公式差一波：应为 `90+(3-wave)*30` = 180/150/120。
3. 票面第 7/8 条要求「碰撞提前结束单独记录、不当成寿命」的合法提前结束被当整轮否决项
   → 新增 `earlyExits` 单列。
4. `projectileInstanceIssue` 从未赋值 → 包装脚本按票号拒收。
5. 尾部 180-tick 判据用 `DieInAir` 当脚本 `Vanish` 证据；`Projectile.HandleRange`
   射程耗尽也走 `DieInAir` → 改用 `AIBulletBank.DestroyBullet` 钩子。
6. 伤害闩锁未限定本票自己的弹 → 外来弹进计数。
7. 惰性 world id 在闩锁时解析成 0 → 用记录已追踪 id 兜底。
8. Performance 轴去核只有逐 tick 采样才有的量（`stopTick`/`speedBeforeStop`、逐发尾部）。
9. `pathComplete` 计数写在 Performance 分支 `return` 之后 → 该轴恒为 0、自判 harness failure。
10. **夹具血只抬 `PrimaryPlayer` 且只在 setup 抬一次** → 见下。

## 三、最重要的一条：夹具血量的结构性缺陷（用户明确指出「已经发生好多次了」）

**症状**：客机「看不到弹幕」，包装脚本报「客机从未收到部分 host id」，看起来像产品丢包。

**实测根因**（`build/native49n`）：客机 phase-2 观测窗口停在帧 5072 / 40.5 s，而主机第 4 组
50.6 s 才生成；客机最后一帧与最后一发生成行**同帧**。⇒ 不是产品丢包，是**夹具观测被打断**。

**为什么**：驱动只在 setup 调一次 `SetHealthMaximum(1000f)`，而游戏自己会在 session epoch
变更 / 楼层重置 / 合作角色初始化时把血量**改回真实 3 血**，角色随即被弹幕打倒、逐帧钩子停止。
改用共享的逐帧重扫 `AllPlayers` 路径（`InstanceCaptureFixtureHealth` /
`InstanceApplyFixtureHealth` / `InstanceRestoreFixtureHealth`）后 144/144 全到。

**尚未结构性修复**：`grep -l SetHealthMaximum tests/RealPlay*.cs` 显示仍有 **26 个驱动**是
一次性抬血（只有 `RealPlayProjectileInstance.cs` 与 `RealPlayLeadMaidenInstance.cs` 走了
逐帧路径）。这意味着**其余驱动过去那些「产品丢包/客机没收到」的读数都需要按这条重审**。

我尝试把这个修法上移到探针的共享每帧分发，两次都发现会引入更严重的问题，已回滚：
- 用 `instancePhase != 0` 门禁 → 驱动专用的观察模式（BlueShotgun/MineFlayer/GatlingGull/
  TankTreader/Shotgrub 等）**不设** `instancePhase`，门禁不生效；
- 直接无条件 `InstanceApplyFixtureHealth()` → `InstanceAdoptNewFixturePlayers` 会把驱动
  setup 时**已经抬到 1000** 的值当成「原始值」记下，teardown 就还原不回真实 3 血。

**正确的下一步**（未做）：在探针 `Awake`（任何驱动 setup 之前）对 `AllPlayers` 做一次
`InstanceCaptureFixtureHealth`，再在共享每帧路径无条件 `InstanceApplyFixtureHealth`，
并在 `Finish` 里 `InstanceRestoreFixtureHealth`；或改为「钳制」语义（每帧把超过真实上限的
当前值拉回真实上限），从而不需要知道驱动是否抬过血。做完需重跑所有已通过票的原生。

## 四、静态审计发现的确认缺陷（未修，除 #57 外）

### #57 GatlingGull — **已修**（`e46406b`）
1. 抑制控制组自我否决（控制组的 `preventSpawningProjectiles=true` 覆盖
   `parent.preventSpawnsSeen`，而校验要求 ==0）。
2. `GatlingGullChildRows` 不发布包装脚本要读的 `motionRows`/`motionRowsPublished`。
3. 伤害闩锁无成员判定，外来弹进计数。

### #57 未修（记录）
4. 控制组的负半段是自己给原版传 `true`，测的是**原版的 guard**，不是产品的抑制路径。

### #52 BlueShotgun — 未修（2 条确认）
1. `blueShotgunClusterGapTicks = max(1, WaitTicks*2)` = **80 帧**，而两波到达间隔约 40 帧，
   于是两波被并成一个 9 发簇；包装脚本要求「≥2 簇且最大簇 ≤5」，**正确复制也会被拒**。
2. 第一波的期望中心取自该波自己（`bullets[2].direction`），从不与真实瞄准核对，
   于是两波整体偏 10° 也能通过。

### #59 MineFlayer — 未修（4 条确认）
1. **`mineFlayerHostIds` / `mineFlayerHostArcIds` 从不填充**（只有声明、判据、序列化）
   → 权威侧 `peersSync` 必然失败，包装脚本也拒空的 hostIds。
2. 逐 tick 钩子在 `if (!mineFlayerMotion) return;` 之前不填 arc 计数，而
   `MineFlayerValidateMine` 无条件要求 `arcCovered && arcSamples != 0` → Performance 必然 false。
3. arc 迭代推导漏掉原版的 `Wait(63)` → 报 `j+3`、面朝角反、最后 3 次推导不出。
4. `Bullet.Fire` 前缀不检查开火实例 → 其它脚本的发射被计入 root 计数。

## 五、本会话提交（origin/main → `e46406b`）

```
e46406b fix(#57): 修驱动三处已确认缺陷（控制组自否决、子行缺字段、伤害闩锁纳外来弹）
0141d1e fix(#49): 夹具血量改为逐帧覆盖全部 AllPlayers，不只 PrimaryPlayer
3031878 fix(#49): Performance 轴不再求值只有逐 tick 采样才有的量
5aff259 fix(#49): pathComplete 计数移到 Performance 提前返回之前
f00c141 fix(#49): 伤害闩锁用本票自己已追踪的 world id 兜底
2af71a8 fix(#49): 伤害闩锁只认本票自己的弹；尾部判据改用 scriptVanishSeen
1af1e05 test(#59): 接入 MineFlayer 追踪地雷转换驱动
79b58f4 test(#57): 接入 GatlingGull 大招死亡环驱动
55b60bc fix(#49): 合法提前结束单独记录，不再当作整轮否决项
f665d55 test(#52): 接入蓝霰弹枪 BlueShotgunStaggered1 分波驱动
a5d2c71 fix(#49): 驱动器两处判据缺陷——fireTick 公式差一波、DieInAir 误当脚本 Vanish
5b7200e fix(#49): EnemyDatabase 发现键改用敌人名 LeadMaiden，不用脚本类名茎
```

## 六、方法教训（本轮新增，重要）

**跑原生的前置条件是先把该轴的判定路径静态读完。** #49 一共跑了 11 次原生
（49a–49p），其中 8 次是因为驱动自身一处判据缺陷被逐次暴露出来 —— 每次约 4 分钟
并要起两次游戏进程。用户指出「为什么你要跑 7 次？我看你后面几次也没修改代码」，
其中一部分确实是重复跑（我未能在同一冻结身份上完成两轴）。正确做法：**先把驱动
在该轴上的完整判定路径（含提前 return、逐 tick 门禁、包装脚本该轴断言）静态读一遍、
一次改完，再跑原生**。本轮后半段已在改这个做法（Performance 那次是先读完再改）。

## 七、清理

`build/` 3.9 GB → **3.5 GB**（回收约 0.4 GB）；`local/` 本轮无新增。

保留（#49 冻结证据）：
- `build/native49p` — Motion 轴，HEAD `0141d1e2`
- `build/native49o` — Performance 轴，HEAD `0141d1e2`

删除：`native49a–49n` 共 13 个被取代的诊断/失败副本（含 `native49m` 那次 Performance 假失败）、
`build/patch*.bin`、本轮临时 json（issue/comment/label 回执）、离线选项测试目录
（`offgg57*`/`offmf59*`/`offmaiden49*`/`off52c`）。
移除已并入的 #57 / #59 编辑 worktree（补丁已应用并验证）。

未清理（有用途）：`build/EtgMultiplayerMod.dll` 及其 `local/issue4-20261018-*/` 候选——
两轴收口评论的 ProductPath/DLL SHA256 指向它，是 #52/#57/#59 后续原生跑测的同一冻结身份。

## 八、暂停时的未完成清单（交接）

1. **结构性夹具血量修复**（第三节末的「正确的下一步」）——影响面最大，应先做。
2. **#52/#57/#59 三票的原生两轴跑测**——驱动已并入且离线通过，但**一张都没跑过原生**。
   原生同时只能一票，需排队。跑之前建议先应用第三节的夹具修复与第四节的已知缺陷修复。
3. **#52 的 2 条 + #59 的 4 条确认缺陷**——修复代理在途（#59），#52 未派。
4. **26 个一次性抬血的驱动需重审历史读数**——见第三节。
5. #78 等 boss 族仍待在 `docs/current/GOAL_TICKET_ROUND_20261018M/N` 的结论上继续，
   未在本轮推进。
