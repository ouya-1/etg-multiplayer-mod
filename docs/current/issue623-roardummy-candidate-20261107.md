# #623 RoarDummy 材质属性承载候选

基线 `ddffe8a4`，独立分支 `ouya_1/623-roardummy-material`，协议213/0.213.0。本票用户要求实际修复代码，而非继续只建跟踪票；Codex交PR，Claude最终审查、真实像素/双端验证并决定合并。未改主树或 #332 持有会话，未运行游戏、部署、发行或合并。

## 最小实现

- 只点名 AdvancedDraGunDeathController 的真实 RoarDummy renderer material `_OverrideColor`，复用0xAD子件通道尾部16B float RGBA，不新建独立消息。
- 不启用原生 `usesOverrideMaterial`；实际原生该位为false，不能改成true制造像素差异。client使用自有材质克隆写真实收到的alpha，保留baseline与原生flag；先SetSprite再Apply到renderer.material，避免collection更新在同帧抹掉承载。
- 尾部只在最后分片，完整重组帧用payload判据而非单MTU包判据，修正32/64子件被当单包拒绝；frame终态与floor清理恢复baseline/销毁自有材质。
- 不回退已有高级枪龙/crack/Jammed表现，也不宣称 `_OverrideColor` 的原生像素影响已证明。

## 最终独立验证

- 实际产品材质成员CLR：36 PASS，源码接线3 PASS，5个mutation rejected；包含falseoverride、真实alpha采样、材质刷新后重绑、baseline不改、恢复与cleanup。
- wire实际CLR684 PASS，覆盖32件含尾部逆序分片、重组、非末片夹尾拒绝与现有材质边界。
- retirement实际CLR：lifetime59、product446 PASS，10个mutation rejected。
- 全产品389源/63资源/18真实游戏引用编译exit0；既有Treadnaught专项上次实际OFFLINE PASS且exit0，本轮不重跑。
- 独立静态指出SetSprite顺序、falseoverride承载与非末片尾边界；按真实路径修正，不作为原生PASS。早期fixture缺类型/using位置、成功runner继承负控退出码等失败保留，只在最终fresh run记通过。

## 票面与未验边界

第1项仍未验：真实双端证明该material alpha是否影响最终可见像素，尤其override=false时的原生shader行为。第3项仍未验：正常死亡末段与退休、实际peer分片、像素和严格相位。第2项的最小属性代码与离线/编译条件已完成，但不能因它勾第1/3项。

未用WINDOW，不提供旧窗口N/T倒填，不改写已有FAIL/BLOCKED或冻结验收。最终源候选及最小证据保留；本轮清理已遇工具策略拒绝，停止不绕过，未碰local、历史被拒目标、正式插件/资源和存档配置，不统计回收量。
