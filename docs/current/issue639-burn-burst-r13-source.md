# #639 第十三轮燃烧阈值爆点候选

基线 `5013d2a6`，编辑树 `review/r13-fire-20261126`。仅原 S1/S2；票面由主线更新，本编辑交付不自行验收，当前进度仍 0/4（本轮 +0）。完整正文与 3 条评论已读。共享 PR1684 由主线整合，本树不 push、不改票、不部署。

## 真实来源与修复

现役 `EtG_Data/Managed/Assembly-CSharp.dll` 经 Cecil 被动遍历，PlayerController 唯一 `DoRadialParticleBurst` 调用在 **LateUpdate / IL_06f6**，不是任务文字中的 Update。`decompiled/PlayerController.cs:2026` 方法及 `:2157` 燃烧分支一致；保留真实 LateUpdate hook。`!m_isFalling` 只包原 ApplyDamage，12/red/15/2.25/1/null/null 爆点在门外。产品不读取 meter/累计伤害来推断事件，消费者只重放粒子；新增 PrimaryPlayer 归属，防止把同进程其他 PlayerController 计为本槽。

旧链已完整，实际缺陷是 D7 不可靠 State、发送前出队、eventId 未用于去重。当前实现每个事件保存原 ownerSlot/binding 与目标 Peer 引用；SDK Sent/BufferConsumed 后只移除已接受目标，拒绝则保留。本 tick 只遍历开始时的队列长度，用 blockedTargets 阻止同一目标的新事件越过未接受旧事件，健康目标仍继续接收后续事件。相同 handle 的新 Peer 不继承旧目标。保留原 32 条上限及溢出计数，不增加 ACK、持久日志或恢复框架。

主机转发保留原 envelope binding（复用 `WrapPoseForOrigin`）；收端在已有入口按连接/remotePlayers 当前 binding 判定来源，按 `(ownerSlot,binding,eventId)` 高水位消费一次。换 binding 后 eventId 从 1 开始可接受，旧 binding 包被拒。正常 reconnect 可复用同一个 `Peer` 实例；`ClearPlayerBurnBurstSlot(slot)` 因而同时删除 pending 的该槽目标，即便 handle 和对象未换，避免旧 incarnation 包被新 binding 接收。目标退休不删除 source 属于别的槽位、仍发往其他 peer 的事件。原 D7 内层布局不变。原 GunSoul reset barrier 内暂不发送，phase3 后从本队列继续。

## 主线必须完成的共享接线

1. `src/EtgMultiplayerTransportPolicy.cs` 的唯一 D7 行改为：

   ```csharp
   Row(0xD7, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "PlayerBurnBurstWire.Message"),
   ```

   同处旧 State 注释应更新；共享 checker 移除 D7 State 审计 delta。旧 `tests/test_player_burn_burst_wiring.ps1` 仍硬编码 State（含 SelfTest 变异），应随主线统一更改或改走新 pipeline 入口，不能把旧字符串检查当功能验收。
2. `EtgMultiplayerMod.ClearEnemies` 中现有 `ClearPlayerCigarette/ClearPlayerDownwellAfterImage` 旁调用 `ClearPlayerBurnBurst()`，退休旧层待发和去重；保留原 Install/Tick/接收 dispatch，不另加 producer。
3. `EtgMultiplayerSession.ResetRemotePoseState` 和 `ClearRemotePlayers` 调用 `ClearPlayerBurnBurst()`，涵盖 wire-session、session-epoch、本地 slot/binding 变更及断连。`RemoveRemotePlayer(slot)` 调用 `ClearPlayerBurnBurstSlot(slot)`。
4. `DiscardConnectionWork(connection)` 在 `ReleasePeerOrigin(connection)` 前调用 `ClearPlayerBurnBurstSlot(connection.assignedSlot)`，让主机不再转发已退休来源的 pending。远端 `EnsurePoseNamespace` 确认 namespace 发生变化、通过现有早退后，也调用 `ClearPlayerBurnBurstSlot(player.assignedSlot)`；不在每个 pose tick 清去重。主机新 binding 的 seen 本身已分 namespace，这些调用同时负责旧来源队列退休。
5. 正常业务兼容升版归主线；wire255 与 D7 布局不变。未接上述清理前，不把本分支编译成功当 S1/S2 完整接线通过。

## 测试入口与作者实际结果

新入口 `tests/test_player_burn_burst_pipeline.ps1` 使用 `tests/steam-evidence/OfflineFixture.ps1`，仅 fresh TEMP。Cecil 定位现役 producer，Roslyn 从本地反编译文本取该方法的完整火分支到临时文件；不把反编译代码入库。实际产品 BurnBurst/codec、TransportPolicy、EnvelopeCodec 与 World 发送包装方法参与编译执行；Harmony 调度、Unity 粒子出口与 SDK 结果为桩，顶层 envelope 分发是夹具模型，真实 Harmony/Steam/像素与共享生命周期调用点由主线另核。

18 个行为用例覆盖原阈值参数/区域、falling 有爆点无伤害、原免疫等排除、本机归属、持续火苗不能替代、主客互换、SDK 拒收/BufferConsumed、部分目标成功、连续两事件健康目标不停、拒收目标顺序、同 handle 换 Peer、原 Peer 对象 reconnect 换 binding 时退休目标且 source 仍向其他人转发、重复上/下行、slot reuse/reset eventId、旧 binding、无效包、会话/来源退休与原 reset barrier。有效旧源码 baseline、丢拒收队列/关闭去重/仅按槽位/接收旧 binding/忽略 Peer 引用/忽略同对象 slot 退休/取消 per-target 顺序/旧 policy 共八个缺陷负控，每个都须编译成功再运行，并匹配指定失败用例；编译失败不算负控命中。

主线整合政策后独立执行（仍在编辑树时可指向主线 policy）：

```powershell
pwsh -NoProfile -File tests/test_player_burn_burst_pipeline.ps1 -SelfTest -PolicySourceDirectory 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/src'
```

作者只运行 `-CompileOnly -SelfTest`：候选、原基线、八个变异和原 wire 测试共 11 个编译退出码均为 0，**没有运行测试、没有自验收**。最近新增 same-Peer reconnect 回归的编译记录 `%TEMP%/etgm-burn-pipeline-4da9093f167042a29ddb00b1639854a8/result.json` 为 `compiled-not-run`。首轮记录 `%TEMP%/etgm-burn-pipeline-54b054dd2b3b4e66a6bac0513e2b7b05/result.json` 是早先的 17 用例/七负控夹具，同样只编译未运行。此前三次编译未过（输出参数、ReliableStream 引用、GunSoulResetWire 引用）已修正，旧失败保留。

主 main `tools/build_review_candidate.ps1 -SourceDirectory <本树>/src` 的 PlanOnly 与一次 full 均通过：611 源、0 错误、48 警告。报告分别为 `%TEMP%/issue4-candidate-build-9c7f031882c34f2186e7c7034192d670/result.json` 和 `%TEMP%/issue4-candidate-build-b99300418ca94141b276f0d8aefc6c1a/result.json`；不是产品或原生验收。

所有本轮入口已清理自有 scratch/编译目录及候选 DLL，留下小型编译日志/result 供主线查看；未清历史拒绝目录、local、正式插件或资源。未启动游戏/Unity/Wwise/Steam，未用 WINDOW，N/T 不适用。
