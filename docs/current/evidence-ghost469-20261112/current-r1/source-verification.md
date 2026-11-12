# 幽灵输入源码核验

`verify-ghost469-current-source`独立Opus：11只读调查、6源码，无shell/执行。`confirmed`只限补丁源码控制流/接线/范围；测试与运行期不属此结论。

候选C `3a1ad09a5fa4b941a93aa07e2e02f87a114c42cf`，基线PR831 `5fe4cdd1`。commit/clean/停止写入来自主控；diff132–217为60行产品新增，5d→3a1仅doc。verifier未自行Git。

- `src/EtgMultiplayerGhostInput.cs:9–42`在Instance存在/sessionStarted/IsGhost下两个Blank、PlayerItem.Use与两个前置动作早返false并计数；Use置__result=false/destroyTime=-1。输入prefix只读UseItem键并计数。
- `src/EtgMultiplayerLifecycle.cs:169–184`保NumberTwoStatsTranspiler/CoopInteractionInputTranspiler，加五使用入口和一观察点；1632–1641保既有HUD入口限制且仅primaryghost提示。
- 明示只读主检出反编译`PlayerController.cs:216/8048–8054/8086–8106`核protected GungeonActions字段、virtual Vector2输入及null入口、ghost键映射DoGhostBlank；5411–5442/5462–5476的两个void Blank及5479–5505 UseItem前置事件/下层Use/移除均在被跳过原体。
- `PlayerItem.cs:292–365`签名bool Use(PlayerController user,out float destroyTime)匹配；效果/消费/冷却在原体。`PlayerSpaceshipController.cs:5/70–89`派生及FireMissileVolley签名成立，导弹/冷却写入在被跳过体。
- 飞船248–293独立override不调用base输入，观察prefix不能声称覆盖飞船；FireMissileVolley后仍消费UseItem按钮。114–133 Die不调base，完整飞船生命周期未由S2保证。这些不是限定claim反例，不另加guard。

6个Python检查只是源码文本。ForceBlank仅核diff未修改且新prefix未接它，未读Blanks全文；NumberTwo/救援只证接线保留，不证行为。没有新增IsGhost赋值/移动/探索/弹丸/协议，不等整体幽灵完成。真实Harmony及其他patch顺序、主客机键鼠手柄、HUD、飞船全生命周期、队友回放未实证。未借历史PASS或当前checker结果冒源码执行。
