# #1153 618 瞬时全房弹径向慢速跨端事件

2026-11-16，基线 `517a1b13`（compat313/plugin0.313.0/wire255），正式安装271、发行0.284.0不动。范围只补 `InstantlyDamageAllProjectile.ApplySlowToEnemy` 的原生慢速跨端事件，不改601吸入权威、0x6E表现层或 #1144 第3项。

## 缺口

反编译 `InstantlyDamageAllProjectile.cs` 的 `ProcessEnemy` 在 `DoesRadialSlow` 时调用 `ApplySlowToEnemy`，后者在目标身上跑 `ProcessSlow`：`1→modifier` 的 in、constant hold、`modifier→1` 的 out，直接写 `AIActor.LocalTimeScale`。现有 `NativeRadialSlowPostfix` 只包装 host 且非 client 的 `ProcessSlow`；客机复制体不在主机私有房间表，0x20命中包也不携慢速参数。

## 实现

- `0x23`、32B：magic/type/sourceSlot/reserved/sequence/enemyId/floor/in/hold/out/modifier；严格 revision、长度、slot、非零seq、有限值、非负时间与 modifier 范围。
- 主机原生慢速直接 `Event/ReliableNoNagle` 广播；客机本地对复制体的原生慢速排队 0.15s 重试、4s 到期，发往主机；主机核对连接 slot/楼层/实际敌人后应用并转发其余客机。
- 接收端按 `(sourceSlot, enemyId)` wrap-aware seq 去重。
- 客机收到主机答案后按“目标+程序参数”清本端重试，不按跨端序号、也不整目标误清；同目标不同参数仍保留重试。
- `ClearEnemies()` 同节点清空已应用水位与待重试；换层/会话复位后旧序号不能挡新层同号敌人。
- `EtgMultiplayerActiveEffects.cs` 的 host 主动道具慢速程序与618事件共用 `RadialSlowProgram`，保留 in/hold/out、倍率、死亡/销毁提前退出与终点恢复。
- `0x23` 加入世界载荷白名单、完整性校验与 `Event/ReliableNoNagle` 策略；`CompatibilityRevision 313→314`、`PluginVersion 0.313.0→0.314.0`；诊断号文档同步314。

## 验证

| 执行 | 结果 | 输出（TEMP直属） |
|---|---|---|
| 专用夹具 Current | 17/17 PASS、0 error | `instant-slow-current-4ccfd2a88b444397ac692c0411056fb1` |
| 回退旧“按frame.Sequence清重试”负控 | 17项中3条精确失败：跨序号清重试、异目标误清、同目标误清 | `instant-slow-negout-ab9548daa50c455f892ae7a93a873ed5` |
| 慢速组合 Current | 44/44 PASS、0 failure | `etgm510-56dff5579f974a25ae11ac61b469558f`（清理按所有者保护记BLOCKED） |
| 玩家弹丸生产回归 | 136/0 PASS | `player-shot-314-f06e6761e3e74e0eb1eb7de888c6d465` |
| 完整产品编译 | 526源/63PNG/18引用，0错误/103警告 | `etgm-build-314-6dadd258580043918de3f732e1e67bba` |
| 协议同步/opcode可达性/版本角标 | 10/10、218/218可达与217分类、42/0 | 本轮命令输出 |

专用夹具执行真实产品 `InstantSlowWire`、`InstantSlow` 成员、真实 postfix 安装与 Harmony patch；敌人表、peer表、Unity对象/协程调度和 transport send 为 CLR 夹具。不是 Unity 原生副作用、真实网络、像素或实机验收。

## 失败与保留

- 首轮专用夹具编译因把 `using` 拼进 namespace 失败，修正后另跑；旧失败保留。
- 首轮 `RadialSlowProgram` 时间线断言写反，夹具红；确认是夹具期望错误后修正，产品未改以迁就。
- 首轮 `clear-floor-scope` 在 host 角色构造 client-only 路径，夹具红；改到 client 角色后通过，不把夹具错误算产品缺陷。
- `test_radial_slow_composition` 的清理因生成文件所有者不是当前用户，按现役保护记 `BLOCKED_CLEANUP`，未绕过删除。
- 未执行 Unity/Wwise/像素/真实 Steam/LAN/四端/正常难度全流程；源码合入不等于实机验收。
