# #430 / PR431：普通锻造锤产品实现与接线交付

## 范围与状态

本轮在 `etgm-430-audit` / `fix/430-forge-hammer-audit` 补原PR431，入口为 `12b828d4`。新增真实产品源码，公共安装、调度、路由、清理已经接入；候选协议167、插件版本0.167.0。161已由另一会话的#465候选使用，本票不占用它。PR保持open、不合并、不推main、不实机。

只纳入普通 `Base_Forge` 放置的 `ForgeHammerController`。原生 `HammerTimeChallengeModifier.IsValid` 只允许前三层，本适配登记仅 `FORGEGEON`，不扩它的异层生成或个人震屏验收。

S1/S2已按实际源测试和独立静态复核验收，当前进度：已勾 2/4（本轮 +2）。R1/R2没有运行，不宣称整票通过，不改写原PR431的2正控/4失败静态红例和清理拒绝。未用WINDOW，无N/T。

## 最低闭环

- `src/EtgMultiplayerForgeHammer.cs`：原Start后冻结房间与完整 `PlacedPosition`，不是Configure前缀的默认坐标，也不拿追踪后的transform生成身份。房内合格本地/远端参与者从已有占用/生命入口取得，随机目标是实际参与者；远端中心由 `peer.netPos + vitals.hitboxOffset` 得到。沿原版左右墙距离、强制方向、边界clamp、1/16格量化跟踪。
- 主机仍使用原生六态迁移、计时、动画impact回调以及整个 `Grounded` 世界副作用。只替换原版本地玩家目标选择、房间空席判断和跟踪坐标，不关闭原生敌人伤害、破碎物、Goop、bank或碰撞。
- 客机拦住独立 `Update`、`BeginState`、物理后追踪、Activate/Deactivate与根动画impact事件；禁的是独立世界生产者，不是玩家危险区。四个原生animator从主机实际clip/frame/sprite/Height/renderer/objectActive重放，`skipEvents=true`、native animator自主更新停下；不由帧播放再次生成世界impact。
- 客机按主机相同根落点/左右16或59像素offset保持真实 `SpeculativeRigidbody` 开关，Grounded新impact仅对该端真实PlayerController运行原版0.5伤害、眨眼翻滚豁免和击退，随后原生overlap ghost例外登记；同impact多快照不重复伤害，客机不伤远端enemy副本。
- 同件锤实际bank的 `CreateProjectileFromBank` postfix在炮塔/LotJ/普通AI分支前具名接入现役 `RegisterHostProjectile`。保持真实弹体及原生Owner/物理，继续既有0x30出生组、运动/有效伤害、0x31终态和接触通道。每impact记录这次实际铸出的逐弹ID并在锤快照中送出，不假造12个ID。
- 锤弹使用 `(owner=0xFFFF, kind=3, template=原bank索引, module|variant=锤id16位)`；kind3与既有Beholster仅按owner族区分。客机按锤id找真实serialized bank资源；不新增Hash、不走炮塔内容指纹、不刷新0.8s或全局turret窗口。锤弹不进入敌人GUID缓存，避免kind3与枪源缓存混用。
- Gone/清房的实际状态会发送，静止状态0.05s续发可给迟到端建立锤id→房间放置物关联；结束/换层清掉本轮映射并归还客机animator更新权限。

## 协议方法与公共接线

`ForgeHammerWire.Message = 0xDD`，协议167。已修改公共Protocol/Mod/World/TransportPolicy及Rooms；未改正式部署版本、资源或主树。

格式：108字节固定头＋实际同impact逐弹ID（0–12条，每条4字节），最大156字节；现有floor envelope36字节不变。含phase/active/左右/刚体开关、房origin和PlacedPosition、锤id、sequence/sourceMillis/impact、targetSlot/中心、根XYZ和四动画事实。无独立0x30新大小，16+48×23既有预算保留。

已完成的公共接线：

| 位置 | 实际调用/语义 |
|---|---|
| Harmony安装，与房间/环境钩子同初始化段 | `InstallForgeHammerHooks(harmony);` |
| 已有房间/生命数据更新后的每帧world tick | `TickForgeHammers();`，host物理后回调还会发布当前帧 |
| World payload白名单 | `type == ForgeHammerWire.Message`，host→client、floor-scoped |
| 传输表 | `Row(ForgeHammerWire.Message, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgForgeHammer")`；phase/impact有实际owner伤害，不按可丢表现快照登记 |
| 已认证下行分派 | `else if (type == ForgeHammerWire.Message) { if (IsClient) HandleForgeHammer(data); }` |
| `IsCompletePacket` | 新case只检查内层最小108/最大156及`108 + count*4`形状；不要在此调用 `TryRead` 后handler再验一次 |
| 换层/会话/世界清理 | `ClearForgeHammers();`，在旧场景消失及新锤登记前；客户端latest/锤id关联不跨floor |
| Protocol | 167，0xDD及0x30 kind3/TrapOwnerFamily的具名锤索引语义；旧151端不参与此候选验证 |

外部完整语义只在 `HandleForgeHammer` 调 `ForgeHammerWire.TryRead` 一次，随后同一个handler一次校验本端资源索引；内部 `ForgeHammerFrame` 类型流转和 `ApplyForgeHammer` 不再解析/校验packet。shape入口不是复制语义校验。

`EtgMultiplayerProjectiles.cs`只接真实bank捕获、锤资源解析与缓存归属、客机turret窗排除。Environment未改，BasicTrap等旧路径保留。

## 定向离线验证

`tests/test_forge_hammer_product.ps1` 使用独占新TEMP，直接编译**两个完整产品源**、现役ProjectileWire和从实际Projectiles提取的0x30 record writer；其余Unity/物理/网络边界为小型fake，不运行游戏/Unity方法体，不是完整插件编译。

最近完整执行：64项产品源断言通过、0失败；5项产品变异均被指定断言抓到：重复impact、取消危险体、重放native动画事件、错误圈弹kind、丢失impact逐弹ID。静态6/6、diff检查通过。独立审查发现的过早放置登记和主机清理后空目标追踪已修：原Start后登记，非Replica清理先原ForceStop。三条新增回归和独立静态复核通过。

覆盖六phase线格式/源时刻/实际落点与四动画、整包截断/尾字节/非法flags/非有限坐标、实际远端房目标/中心、左右原生collider、同impact个人原版伤害/击退/眨眼豁免、客机不生产native world impact/第二圈、同impact实际12弹ID、实际0x30 writer normal damage、具名bank资源解析、异层Challenge不改及清理/offline回归。

最终修正后PR417先PlanOnly再私有全构建：389源/63PNG/18引用，0错误、73警告，结果 `%TEMP%/etgm430-review-final-build-16b92a85efd64423b92e4afa4a5485c3/result.json`。此前远端Vector2/Vector3加法的两处编译错误已修，旧失败保留。定向结果 `%TEMP%/etgm430-review-tests-c4215cdd9fcd45dab758a33bd1e93bf4/result.json`；runner末尾显式返回0，避免期望失败变异的退出码冒充整个套件失败。

未覆盖：实际Harmony注入、真实房运行/跨channel相位与帧差、真实弹碰撞/伤害/终态、Steam/联机、实机像素/原生副作用。R1/R2继续unverified，不能依据断言或编译数量勾原生。

## 残留与禁止动作

只生成本轮独占TEMP的离线exe/变异源与轻量result；编译入口自清scratch/DLL。只按本轮核验清理已终止且无依赖的新测试副本，不重试历史拒绝。worktree因tracked local旧SHA门保留BLOCKED，不能用remove绕过；不管理游戏/Steam进程、不部署或发行。

收尾实际：本轮final-tests、protocol167-tests、review-tests等指定TEMP已核绝对路径、祖先/后代无重解析、所有者与无活跃消费者；删除CLR二进制/生成源码的命令在CreateProcess前被策略拒绝，未执行。副本受阻残留，轻量result/log继续作证据，不换入口重试，不改变测试或静态验收。
