# #638 临时 Cosmic 身体消费者

基线 `5013d2a6`；专属 partial/codec/visual，主线 PR1684 负责公共接线与 compat370/wire255。本工作树未改共享文件，未 push/API 改票。S1/S2 的作者模型证据已具备；完整共享路由、独立审查由主线完成后判定，R1/R2 未实机，不自动补勾。

## 主线精确接线

- 按主线 integration 已定调用顺序：`TickGhosts(dt)` 后依次 `TickPlayerCosmicSource()`、`TickPlayerCosmicBodies()`。source 内部复用 `sessionStarted/LocalVitalsReady`；普通玩家从未发布且无临时根时直接返回，不建 Frame、不查资源、不发空包。曾发布后退出仍立即发终点并按现有心跳重述。
- `EtgMultiplayerWorld.IsWorldPayload` 加 `type == MsgPlayerCosmic`；`EtgMultiplayerMod.IsCompletePacket` 加 `case MsgPlayerCosmic: return PlayerCosmicWire.Valid(data, ProtocolRevision);`，仅在此边界校验载荷。
- `EtgMultiplayerWorld.HandleClientWorldPacket` 在现有连接/session gate 后加 `packet[4] == MsgPlayerCosmic` → `HandlePlayerCosmicUplink(packet, connection)` 并 return；`EtgMultiplayerMod` 的 world payload 分发加 `type == MsgPlayerCosmic` → `if (IsClient) ReceivePlayerCosmic(data)`。
- `EtgMultiplayerTransportPolicy` 加 `Row(0x27, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerCosmic")`。无新增 Peer 字段，无旧 pose 保留位。固定头 13B 加实际 shader UTF-8：`[5]slot/[6]revision/[7]flags/[8..11]sequence/[12]shader长度`。flags=1 表原临时根且 `portalEeveeTex` 是 canonical；flags=2 表实际 `_EeveeTex` 也是 canonical。字符身份9不能替代根。
- final body 应用在 `TickGhosts` 返回后，此时其内部 `TickPresentation` 已完成 costume、姿态、覆盖色、metal、hollow。不能提早到 `DriveGhostAnimation`。专属消费者改 ghost 自己的 material shader/texture，不写共享 prefab、角色身份、玩家 setter、解锁、颜色、可见性或动画库。
- 主线已接 `ReleasePresentation` 开头调用 `ReleasePlayerCosmicBody(slot)`，只清材质所有权，仍保留最新接收状态供新身体使用；`ResetEnemySync`、`RemoveRemotePlayer`、`ClearRemotePlayers` 按现役生命周期调用全清/slot 清理。以上公共改动不在本作者提交内。

## Shader 与实际来源

原 `ParadoxPortalController.Interact` 先写 `portalEeveeTex=CosmicTex` 再置 `IsTemporaryEeveeForUnlock=true`；原 setter 调 `ClearOverrideShader()` 再写 `_EeveeTex`。`LocalShaderName` 先判 SupportsStencil=false 返回 NoStencil，否则临时根用 Eevee。产品采 `renderer.material` 的真实 shader 与绑定事实，接收端从 `BraveResources.Load("Global Prefabs/VFX_ParadoxPortal")` 原 prefab 的 controller.CosmicTex 取本端纹理。非 canonical source/纹理、普通角色及完整 Eevee 不会被猜成临时 Cosmic。

本机 UnityPy 只读 container `assets/resourcesbundle/global prefabs/vfx_paradoxportal.prefab` 已核原 `ParadoxPortalController.CosmicTex` 外链；沿 shared_auto_001 解引用为 `nebula_reducednoise`。无导出资源/纹理 registry。未运行 native ShaderCache、tk2d/GPU 或像素验收。

金属皮和飞船优先，SupportsStencil=false 走 NoStencil。退出/覆盖时恢复并清掉 visual 所有权，下一次激活重新采当前基线；被真实 `ApplyRemoteMetalSkin` 存进 `metalSkinOriginalShader` 的本次 Cosmic shader 会换成该 visual 原 shader，避免 metal 结束时恢复已退出的 Cosmic。仅修本次 visual 所拥有的缓存值。body/material 替换先恢复旧载体，再绑定新材质。

## 作者证据与边界

`test_player_cosmic.ps1 -SourceDirectory <worktree>/src` 使用现有 OfflineFixture、fresh TEMP，提取真实原生 Interact、临时 setter、LocalShaderName、ClearOverrideShader 和产品 ApplyRemoteMetalSkin；编译实际采集、codec、uplink/relay、receiver、final-body visual。场景覆盖普通不采发、终点重述、双向操作者/四个模型端、两色/装扮/隐藏/死亡字段保持、NoStencil、metal 两种退出顺序、inactive 后标准原生 shader 改变再激活/退出、body 与 material 替换及退休。

作者 `etgm-r13-cosmic-author-20261126-c` 曾复现 `second activation restores latest standard body shader` 失败，修复后另跑；旧失败保留。7 个有效负控分别恢复空心跳、切断采集/最终消费者/texture 写入、破坏 NoStencil、保留旧 restore 所有权、保留 metal 缓存；均须在指定行为判据失败，非仅 codec 断言。

资产、renderer、投递/envelope 边界是纯托管模型；公共调度接线由夹具显式连接，未声称真实网络/时序/Unity/Steam/Wwise/像素通过。最终独立核验由主线派发。测试只留结果日志，scratch 自动核归属/边界/消费者后清理。未用 WINDOW，N/T 不适用。
