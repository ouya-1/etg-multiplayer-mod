# #1153 618 瞬时全房弹径向慢速跨端事件

2026-11-16，refs #1153 / #1144。初版 `c3a5f053` 已由 PR #1155 合入 `ebbb966a`；本补丁在其上补中继来源槽、信封内层重试清理与过期计数。正式安装271、发行0.284.0不动。范围只补 `InstantlyDamageAllProjectile.ApplySlowToEnemy` 的原生慢速跨端事件，不改601吸入权威、0x6E表现层或 #1144 第3项。

## 缺口

反编译 `InstantlyDamageAllProjectile.cs` 的 `ProcessEnemy` 在 `DoesRadialSlow` 时调用 `ApplySlowToEnemy`，后者在目标身上跑 `ProcessSlow`：`1→modifier` 的 in、constant hold、`modifier→1` 的 out，直接写 `AIActor.LocalTimeScale`。现有 `NativeRadialSlowPostfix` 只包装 host 且非 client 的 `ProcessSlow`；客机复制体不在主机私有房间表，0x20命中包也不携慢速参数。

## 实现

- `0x23`、32B：magic/type/sourceSlot/reserved/sequence/enemyId/floor/in/hold/out/modifier；严格 revision、长度、slot、非零seq、有限值、非负时间与 modifier 范围。
- 主机原生慢速直接 `Event/ReliableNoNagle` 广播；客机本地对复制体的原生慢速排队 0.15s 重试、4s 到期，发往主机；主机核对连接 slot/楼层/实际敌人后应用并转发其余客机。
- 接收端按 `(sourceSlot, enemyId)` wrap-aware seq 去重。
- 客机接受 slot 0 的主机慢速，或 `packet.Slot` 与真实连接分配槽一致的其他客机慢速；伪造来源槽被拒。
- 客机收到主机答案后先按真实 36B 世界信封 `InnerOffset` 取出 32B 内层，再按“目标+程序参数”清本端重试，不按跨端序号、也不整目标误清；同目标不同参数仍保留重试。
- `TickInstantSlow` 的过期计数只发生在循环内真实移除外，不再在移除后调用恒 false 的辅助方法。
- `ClearEnemies()` 同节点清空已应用水位与待重试；换层/会话复位后旧序号不能挡新层同号敌人。
- `EtgMultiplayerActiveEffects.cs` 的 host 主动道具慢速程序与618事件共用 `RadialSlowProgram`，保留 in/hold/out、倍率、死亡/销毁提前退出与终点恢复。
- `0x23` 加入世界载荷白名单、完整性校验与 `Event/ReliableNoNagle` 策略；`CompatibilityRevision 313→314`、`PluginVersion 0.313.0→0.314.0`；诊断号文档同步314。

## 验证

| 执行 | 结果 | 输出（TEMP直属） |
|---|---|---|
| 专用夹具 Current | 19/19 PASS、0 error | `etgm-instantslow-131bca0808344883a886599b138b6331` |
| 旧实现负控（无原生Hook桩） | test exit2，安装断言精确失败，不把编译失败算产品负控 | `etgm-instantslow-base-4d5f4a3819024b05bb7cc87b330a22ed` |
| 慢速组合 Current | 44/44 PASS、0 failure | `etgm510-2373f35e130e419ca11de488772623f2`（清理按所有者保护记BLOCKED） |
| 玩家弹丸生产回归 | 136/0 PASS | `etgm-player-shot-314-d25bf032693f48828f25216c207781a9` |
| 完整产品编译 | 526源/63PNG/18引用，0错误/103警告 | `etgm-build-314-49cb682486264435ad9b0f61ab6cba28` |
| 协议同步/opcode可达性/版本角标 | 10/10、218/218可达与217分类、42/0 | 本轮命令输出 |

专用夹具执行真实产品 `InstantSlowWire`、`InstantSlow` 成员、真实 postfix 安装与 Harmony patch，以及从产品源码抽取的真实 `EnvelopeCodec`/`WireEnvelope` 36B 信封解码；敌人表、peer表、Unity对象/协程调度和 transport send 为 CLR 夹具。没有声称 Unity 原生副作用、真实网络、像素或实机通过。0x23 的丢包由 `ReliableNoNagle` 加客户端 0.15s 应用层重试覆盖；宿主接受后广播一次，接收端 seq 去重。

## 失败与保留

- 初版 `#1155` 的专用夹具 17/17 与旧“按frame.Sequence清重试”负控 3 条失败保留，不因本轮补丁改写。
- 首轮专用夹具编译因把 `using` 拼进 namespace 失败，修正后另跑；旧失败保留。
- 首轮 `RadialSlowProgram` 时间线断言写反，夹具红；确认是夹具期望错误后修正，产品未改以迁就。
- 本轮先发现 `TickInstantSlow` 在移除过期项后又调用 `PendingInstantSlowExpired()`，过期计数不会命中；已将计数收回循环内的真实过期分支，并新增重复 `Tick` 只计一次用例。
- 本轮发现 `RetireInstantSlowRequest` 把世界信封后的 68B 包按 32B 内层偏移读，导致收到答案也不清重试；已改为按 `EnvelopeCodec` 真 `InnerOffset` 取内层，并让“不同序列/不同参数仍保留重试”用例执行真实信封路径。
- 本轮发现客机只接受 slot 0，主机中继其他客户端来源 slot 时全体旁观客机（含发起者）会拒收；已改为核对真实连接槽，并新增“主机中继 slot 2 被旁观客机接受、伪造来源被拒绝”用例。
- 首轮 `clear-floor-scope` 在 host 角色构造 client-only 路径，夹具红；改到 client 角色后通过，不把夹具错误算产品缺陷。
- `test_radial_slow_composition` 的清理因生成文件所有者不是当前用户，按现役保护记 `BLOCKED_CLEANUP`，未绕过删除。
- 本轮曾把 `517a1b13`（尚无 0x23 文件）作为 `-SourceRevision` 使用，runner 明确报缺文件；该失败保留，不冒充旧实现负控。
- 未执行 Unity/Wwise/像素/真实 Steam/LAN/四端/正常难度全流程；源码合入不等于实机验收。
