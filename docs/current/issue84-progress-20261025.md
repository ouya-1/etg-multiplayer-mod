# #84 当前进度记录（2026-10-25）

## 1. 当前结论

- Gitea #84 保持开放，父 #315 只作汇总；没有完成全部 N1–N5，没有正式部署插件。
- 本记录对应的同步基线为 `c535c15adf704300d46bca2b0fad98d50ee27e52`，记录时已核对 `HEAD == origin/main`。
- 该提交只包含具名 Boss 夹具、共享电梯驱动、模板回归、轻量证据和通用提示词；**不包含当前 #84 产品 WIP**。
- 用户要求先给提示词。已停止继续核对清单和产品实现；后续先使用本记录及 `issue84-next-session-20261025.md` 交接，不把继续实现当作默认已授权的新范围。

## 2. 已接受，禁止回退或重做

1. 身体攻击动画：外层 `BehaviorSpeculator.Update` 捕获原生 `AIAnimator`，真实 `spin_start → spin → spin_end/spin_out` 后恢复；不是按弹幕名猜动画。
2. Goop：新的 circle/ring/line 直接调用原生铺设；用户确认“毒液正常了”。不恢复已撤回的小范围逐格实验。
3. 转圈枪口：真实来源是 `AIAnimator.OtherVFX` 的 `SpinAttackBehavior.spinVfx`，客户端 `PlayVfx/StopVfx`，停止后实际对象归零；用户确认“转圈开火没有残留了”。
4. Intro、`die → Shatter()/burst`、boss record **104B**、Revision **139**、既有 `0xCA–0xCD` 及 **24-byte `0xCD`** 保持。
5. 具名模板 `boss-presentation-gorgun-room` 的原生电梯、集合通过真实 Boss 门、原角色攻击和伤害链已有双端证据；只证明交通/原战斗，不证明全部表现。
6. 夹具必须继续使用原生 `ElevatorDepartureController` 直达目标层，**不打普通小怪**；不得使用 `RunFloorProgression`、普通房清怪、直接改楼层传送或 `-StartFloor>1` 代替。
7. **角色攻击逻辑不变**：保留 #84 的 `PlayerController/Gun`、瞄准、移动、原生扳机、弹道碰撞、`HealthHaver` 死亡与移除；不得用 `CombatTick` 或直接伤害替代。

## 3. 已同步的模板与登记

- 提交：`c535c15adf704300d46bca2b0fad98d50ee27e52`。
- Gitea #84 评论 [7648](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84#issuecomment-7648)：精确 `test_id`、目录、配置、wrapper 和回执登记。
- Gitea #84 评论 [7650](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84#issuecomment-7650)：同步提交、验证边界和清理记录。
- 模板入口：`tests/fixtures/boss-presentation-template/`；示例：`tests/fixtures/boss-presentation-gorgun-room/`。
- 默认观察器仍为 `INCOMPLETE(native-presentation-not-implemented)`；交通、击杀、进程 exit 0 都不是表现验收。
- 模板回归 **27/27**、既有 Meduzi wire **27/27**、身体/VFX **13/13** 已通过；这些不是完整产品或性能验收。

## 4. 当前 Scream2 WIP：不是接受候选

### 原生实现已核实

- `MeduziScream2.TimedBullet` 仅在 `m_bulletsFromSafeDir == 4` 且已 `SetArc` 时，在同一弹丸上调用 `BulletArcLightningController.Initialize`，初始半径 **0.25**。
- 原生 `Initialize` 创建 **16 点 LineRenderer、宽 1**，材质来自 `BraveResources.Load("Global VFX/ArcLightningMaterial", ".mat")`；不是转圈 `OtherVFX`，不能用枪口验收代替。
- 原生 `Update` 按 `BraveTime.DeltaTime * velocity` 增长半径，无 24 上限；`UpdateCollision` 会造成真实伤害。客机视觉复述禁用该 Update，不能新增第二伤害源。
- 正常结束是弹丸 `Vanish/DieInAir → SpawnManager.Despawn → OnDespawned`；控制器清线、销毁 LineRenderer 和自身，不存在独立 `StopVfx` 电弧。
- UV 是同一弹丸上的另一类原生事件：95 帧后 Trigger、再 45 帧 Reset；弹丸脚本帧与电弧墙钟增长不是同一时间语义。

### 本轮未提交修改

- `src/EtgMultiplayerMeduziProjectileVisuals.cs`：旧 24 半径钳制已移除；加入 age 读取/累加、后续包跨 0° 归一化、`RetireMeduziArc` 调原生 `OnDespawned`。文件本身仍是未跟踪 WIP。
- `src/EtgMultiplayerProjectiles.cs`：在显式移除、prepared abandon、会话清理接入电弧退休。
- `src/EtgMultiplayerProjectilePooling.cs`：池复用前加入退休调用。
- 上述修改只是实现草案；没有实际电弧创建/几何/材质/退休的原生通过证据。混合文件还有更早 WIP，不得未经逐段审核整文件提交。
- 私有完整源码编译通过：`local/issue4-20261025-013024887-8d9ab476/`，DLL SHA256 `3BF5E79ABE6D959843520C2FDC1583E2D8E053C644DC80B33CCA01AB9CE4C966`。**编译通过不等于实机通过。**
- `tests/test_meduzi_scream2_arc.ps1` 是新增源码契约检查，最后 **16/16**；只检查关键原生约束和退休接线，不执行 Unity 真实对象。

### 必须先处理的静态缺口

1. `meduziProjectilePending[id]` 每个弹丸只有一个槽，UV 与 arc 会互相覆盖；`meduziProjectileLatest` 共用槽也会影响 arc 去重。先证明并修独立事件不丢，不得把最新一包当成完整序列。
2. age 只是 `radius/velocity` 推导并累加，目前没有用于几何、寿命或延迟补偿；不能宣称时相已闭合，更不能用 age 替代原生 Vanish。
3. 退休调用已接，但尚未证明 Unity 延迟销毁后 LineRenderer/controller 真消失、池复用不复活。
4. 真实材质/shader、LineRenderer.enabled、宽度、坐标、时相漂移、材质/UV reset 和负控二次伤害均未终验。
5. 原生首次 `Initialize` 不立即 `UpdateRendering`；当前客户端立即 Draw 的时序差异需实测，不能自行认定完全一致。

## 5. 已运行窗口与尚未运行的观察器

- `build/issue84-scream2-native-01/` 使用上述私有候选，双端加载 DLL hash 一致。
- 日志能到二层 Boss 房并进入战斗，但整个 runner 结果是 **FAIL / INCOMPLETE**：`UNOBSERVED(observation-complete:combat-still-active)`，wrapper 为 `INCOMPLETE(compile-or-runner-error)`。
- 该窗没有 `0xCC kind=2` / 原生电弧对象样本；UV 日志不能当电弧证据。不能称为 Scream2 通过，也不能称为完整正常收尾或性能验收。
- `tests/fixtures/boss-presentation-gorgun-room/RealPlayBossPresentationGorgun.cs` 和 `fixture.json` 后续又加入了**尚未编译、尚未启动**的定点观察：主机调用原生 `MeduziScream2.TimedBullet`、`SetArc(350,10)`、`Fire`，采样真实 controller/line/material/radius。
- 此定点路径不是实际 `BehaviorSpeculator` 自然选择 Scream2 的证据；只能作为原生弹丸/电弧机制观察。其静态 `SeenA/SeenB` 分处两个进程，不能在一个进程内合并成双端通过；使用前必须审查并改为独立角色证据。
- 自然 Scream2 的 attack selector、ShootPoint、真实触发以及完整 16×64 弹幕仍未验收；不得减弹、缩短特效或把单颗定点弹当作完整 N2。

## 6. 其余未完成范围

- 水下/出入水、crawl、shadow/outline、透明材质、gun/hand 的组合时序与实际退休。
- UV reset 与材质恢复；Scream2 完整原生触发、UV/arc 独立事件与时相。
- StoneEyes/distortion 实际绘制和石化；水/屏幕/UI；脚本音频/音乐；死亡/退场组合。
- 多客户端证据和独立真实负载性能。性能不得靠减弹、隐藏特效或隐藏最终帧获得。

## 7. 工作区、清理和下一步

- 当前工作区有大量既有未提交修改和未跟踪文件；**禁止 reset/rebase/全量暂存**。Scream2 文件也含早期 WIP，必须逐段审核。
- 模板阶段已按 `tests/fixtures/boss-presentation-gorgun-room/evidence/cleanup.json` 清理临时副本；这不代表本轮 Scream2 输出已清理。
- 当前 `build/issue84-scream2-native-01/` 留作失败边界核查，离线测试缓存和本轮新输出仍待按依赖审查清理；活动候选 `local/issue4-20261025-013024887-8d9ab476/` 暂保留。
- `local/` 的后续清理只能走 `tools/prune_local.ps1` 的规定流程；不得直接删除活动候选、正式插件、存档或配置。
- 下一步先使用 `docs/current/issue84-next-session-20261025.md` 交接，复核当前 WIP 的独立事件与时相缺口，再决定最小实现和同候选实机验证；不要重新扩展通用夹具，也不要重新实现已接受的身体、Goop 或转圈枪口。
