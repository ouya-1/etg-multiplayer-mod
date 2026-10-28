# #305 根因：首领集合门每帧重复 DoSeal（主机 GC 风暴 + StackOverflow）

2026-10-29，归入总票 #372 的 #305 子项；同时是 #367「长局逐渐卡顿」的一条已确认来源。

## 现象

- #305 原始记录（`build/lane-302/...`，已退役）：主机 `player.log` 出现 62 次 `StackOverflowException`，
  每块 1004 行，帧全是 `(wrapper delegate-invoke) System.Action`3<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int>`，
  当时判断「无 mod 帧」，未定位。
- 2026-10-28 #367 五层长局（种子 892748981，`-CombatCapture`，候选 `E548FC30…` = main `1b3d0f23` + #367 剪枝日志）：
  主机 290 次同样的溢出，**全部在第 2 层**（Gungeon Proper，首领房 `MeduziRoom01`），换到第 3 层即停；
  同层主机 GC 246 次 / 214 s（其余层 16–18 次），每次 GC 帧约 100 ms，间隔从 2.8 s 一路缩到 0.47 s；
  runner 以 `RUNTIME_EXCEPTION A` 判 `FAIL_NATIVE`。客机 0 次溢出。

## 根因

`src/EtgMultiplayerBossAssembly.cs` 的 `TickBossAssemblies` 每个 tick 都执行

```csharp
if (gate.phase < 2 && gate.door != null && gate.door.gameObject.activeInHierarchy
    && !gate.door.IsSealed) gate.door.DoSeal(gate.room);
```

（自 `1f8d6c4a` 基线导入即如此）。原生 `DungeonDoorController.DoSeal(sourceRoom)`
（`decompiled/DungeonDoorController.cs` DoSeal）只封「面向 sourceRoom 的那一扇」：门带 `subsidiaryDoor` /
`subsidiaryBlocker` 且 `sourceRoom` 不是上游房时，只封子门/子挡板，**主门自己的 `isSealed` 不变**。
`gate.room` 是首领房，所以这类门的主门 `IsSealed` 永远是 false，集合阶段（phase < 2）里每帧都再封一次。

每次 `SealInternal` / `DungeonDoorSubsidiaryBlocker.Seal` 都把 `OnSealAnimationEvent` 用 `Delegate.Combine`
再挂一次到封门动画器的 `AnimationEventTriggered`，从不移除（只有解封时清空）。于是：

- 处理器表每帧 +1（约 100/s）。旧 Mono 的 `Combine` 会复制整条链 ⇒ 每帧分配随表长线性增长 ⇒ GC 越来越密；
- 旧 Mono 的多播委托按链递归调用，深度 = 表长；封门动画每播完一遍被下一帧的 `Play` 重新拉起，
  事件帧触发时表长一旦超过栈容量就溢出（本次约在进入第 2 层后 110 s）；
- 同时主机每帧都 `PostEvent("Play_OBJ_gate_slam_01")` 并重放封门特效。

## 修复

新增 `BossGateDoorSealed(door)`：主门 `IsSealed` 或 `subsidiaryDoor.IsSealed` 或 `subsidiaryBlocker.isSealed`
任一为真即视为已封，替换原条件中的 `!gate.door.IsSealed`。普通门照旧封一次；子门侧首领门只封一次；
原生解封后（解封会清空处理器表）重新封一次，表长保持有界。

## 验证

离线（`tests/test_boss_gate_seal.ps1`，从产品源码切出 `BossAssembly` 类、helper 与封门语句，原生门类型为桩）：

- 修后 10/0；5 个变异全部被拒（含「只看主门」的修前形态、漏子门、漏子挡板、永不封、封已提交的门）；
- 修前源码（`1b3d0f23`）作对照：3 项失败（子挡板/子门各 600 次重复封门、解封后 1200 次）。

实机，同种子 892748981、5 层、`-Seconds 180 -CombatCapture`，修前/修后只差这一处（主机 A，第 2 层）：

| 指标 | 修前 `E548FC30…`（after-5f） | 修后 `29EB00E9…`（after-seal-5f） |
|---|---|---|
| StackOverflowException（A/B） | 290 / 0 | 0 / 0 |
| 第 2 层 GC 次数 / 时长 | 246 / 214 s（69/min） | 21 / 181 s（7.0/min） |
| 第 2 层帧耗 p95 / p99 / max | 13.8 / 97.3 / 133.5 ms | 12.1 / 15.5 / 124.9 ms |
| 第 2 层 >100 ms 帧 | 215 | 17 |
| runner 结论 | FAIL_NATIVE（RUNTIME_EXCEPTION A） | NATIVE_OBSERVED_REVIEW_REQUIRED，`PROGRESSION PASS floors=5` |

其余各层两次运行一致（GC 5–6/min，p99 15–19 ms）。客机第 2 层 GC 39 → 20。
两次运行客机都有同样 11 行模组自捕获的诊断异常（`Goop op apply fault` ×3、`Statue trail ... node count mismatch` ×8），与本修复无关。

独立静态复核（Opus）：DoSeal 只封子门的分支、每次封门追加处理器、修复后不再每帧重封、无新增空引用——确认；
另列两种依赖预制体数据、本次未观察到的残余情形（封门中途抛异常；解封时不清空处理器表），记录在案不作宣称。

## 边界

- 只验证了这一种门型（MeduziRoom01 的首领门）与五层长局；其他首领房门型未逐个实机覆盖，离线覆盖了普通门、子挡板、子门、上游自封四种 DoSeal 分支。
- 修复不改变集合阶段的语义（仍然把首领门封住），也不改原生门逻辑。
