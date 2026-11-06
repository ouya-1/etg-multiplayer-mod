# #616 双巫妖宇宙材质候选

基线 `ddffe8a4`，独立分支 `ouya_1/616-lich-cosmic`，协议212/0.212.0，`0xF8` State/UnreliableNoDelay。没有修改 #332 持有的 Claude 会话或主树；Codex只交修复PR，不合并、不部署、不发行。

## 实现

- 从真实 actor 的 `Brave/PlayerShaderEevee`、`_EeveeTex` 与 `BRIGHTNESS_CLAMP_OFF` 采样，按 enemy wire id 传递；不重新实例化第二体，不运行客机 Lich intro，不重复 Jammed/spawn 通道。
- 客机从该副本自身 `LichIntroDoer.CosmicTex` 解出真实材质纹理，创建自身独占材质，更新 `OverrideBlackPhantomShader`；包先于出生时挂起，出生后实际应用。
- 未符合源材质的普通巫妖不会收到 active cosmic；退出/移除/换层恢复原 shader、材质与 override flag 并销毁自有材质。
- 双体最终死亡/credits/outcome 为 PR644 的场景子范围，本候选不重复、不声称包含那一实现。两 PR 整合时需要统一协议后重新编译与原生验证。

## 实测与边界

独立命令槽实际 CLR：`LICH_COSMIC PASS checks=23; nativeUnityExecution=false`。真实源 shader/texture/keyword、普通体不误入、pending/apply/restoration均为实际产品成员执行，不是仅字符串断言。全产品391源/63资源编译exit0。

尚未进行真实 Unity 材质/像素、正常双巫妖战斗与最终结局、重连/跨房和四人/Steam验收。材质修复只勾票面实现子项；整票原生外观/死亡条款不勾。未用WINDOW，无N/T窗口判定；旧FAIL/BLOCKED不改。

Claude最终审查和验证后决定合并；保留draft/open。轻量运行结论可按此处记录再生，不提交游戏程序集、缓存、原始日志或哈希回执。
