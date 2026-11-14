# 旧前厅 UI 退役范围

关联 #788；编辑基线 `0f1b4042`，实际冻结执行基线 `1cc2c899` / 协议255（2026-11-12）。当前进度：已勾 3/3（本轮 +3）。

2026-11-14 后续候选：[#967 延迟审查](ping-audit-20261114.md)删除仅供测试调用的 `LobbyLatencyText` 及对应假大厅显示覆盖；下面的257组合与历史结果保留，不能据此证明现役大厅有延迟列。

## 当前257组合（2026-11-12）

原PR792候选正常merge已接受PR795/main`7d2dfac6`，受检`da043fcd`；compat257/wire255/0.257.0保持，未改接纳、Steam整数、诊断载荷、枪魂或其状态位。角标runner语义融合：保CompatibilityRevision整数版代规则和compat78/wire77夹具，接原票fresh Root/Out、编译/运行退出、结果与逐文件清理；没有整文件ours/theirs。

独立checker五项各一次：当前完整450源/63PNG/18引用compiler0、0诊断102警告；metrics449/0+接线16，ping26/0+static8，角标42/0+接线5及0.257.0，前厅rules60/wire69/nav14通过。命令/退出/冻结HEAD与pending[]在TEMP `etgm-triage-20261110/integrated-788-r1/checks.json`及五完整log，当前编译输入/结果在TEMP `etgm-integrated-788-build-r1/result.json`。原255版本447源/102警告与旧metrics失败不倒填为本轮。

产品限定静态核再次确认只有485+193行删除、现役Tick/出发判据/输入/LAN/共享纹理/Dispose与角标消费者保留；角标runner及真实fixture已独立核compat/wire分列、原断言、正常结果与清理边界。runner本身不校验打印42项，该数量来自本轮执行日志及fixture，不冒新增数量门。原始结果另独立核，未发现本限定范围需修复问题；不是全历史/外部动态反射/Unity像素/FPS正确证明。

主控盘点四独占build子目录仅剩result/summary与日志，全部生成源/EXE已清，无新local，当前DLL及必要回退保；目录本身存在，不写目录已删。当前进度保持3/3（本轮+0），源码合入后按用户口径关票，实机/FPS缺证保留，未WINDOW、部署或发行。

## 源码候选

- 独立静态核验已确认旧 `EnsureFoyerLobby` / `LayoutFoyerLobby` / `UpdateFoyerLobby` 无现役入口；这里只退役该死代码岛，不将静态确认等同编译或功能验收。
- 删除这三个方法及其专属字体、标签、按钮、栏条、摆放方法；移除 `EtgMultiplayerFoyerPresentation.cs` 的旧展示实现与专属字段。只删除字体方法专属缓存，其余 Lobby 广字段暂留，可能有 unused warning。
- 保留 `TickFoyerLobby` 全部事务、隐藏与输入持有/释放、展开兼容入口及 panel/collapsed 字段、角色选择与规则事务、事件记录、原开局判据。保留 `LobbyLatencyText` 切片入口、LAN 扫描字段/方法、共享精灵和纹理缓存；`DisposeFoyerLobbyUi` 清理不改。
- 三个离线 runner 保留原夹具、切片、业务断言及 ping 可选变体。metrics 不再枚举已删除的 Presentation；metrics/ping 停止 SHA/inputs 身份收据，改记 candidateCommit 和输入路径。三者接收绝对 Root/Out，只在候选 build 下使用新输出目录，清理前核路径、所有权与活跃消费者，保留轻量结果和原始日志；保护拒绝不绕过。

## 验证与边界

第一轮独立五组执行：full447源/63PNG/18refs编译exit0、102警告；ping26/0+static8、badge42/0、foyer60/62/14与接线通过。metrics数值449/0且编译/测试exit0，但旧时钟字面接线失败，整体failed/wiring未完成0。[第一轮](evidence-foyer788-20261112/execution-r1.md)保原失败；[独立静态](evidence-foyer788-20261112/clock-wiring-verification.md)确认真实常量默认126/6/120/20与合法避让，测试窄修完整表达式/四常量/非拥挤零偏移并登记HudCorner，不改产品。[metrics新轮](evidence-foyer788-20261112/execution-r2.md)编译/运行exit0、449/0与wiring16通过，未重跑输入不变的其它四组。

普通cleanup completed，两metrics/ping/badge/foyer已归档light/raw后退役本轮运行目录，旧失败仍保；full只JSON，原compiler流已工具退役，不逐102警告原文归因。实际删除补丁与指定保留接口已独立静态confirmed，[核验](evidence-foyer788-20261112/product-verification.md)亲读编译JSON；前两项勾选。三runner[独立核](evidence-foyer788-20261112/tools-verification.md)完整读实际tool patch/三个入口/固定launcher/原JSONraw，保夹具与切片条件、真实clock接线和正常清理；第3离线范围成立。3/3只本票offline，外部动态反射/旧归档展开场景运行及输出保护故障注入仍未验。最新main另已合compat256，本候选仍1cc/255，不用原255角标/编译结果冒最新组合通过；顺序整合须保新接纳与badge规则。未跑ping Mutations或旧hash heartbeat尾，不使用 WINDOW。

未实机、未部署、未发行；不声称 FPS 或卡顿改善。未删除旧探针、PNG 或素材，未改 Mod、协议、版本或共享纹理销毁。旧失败与缺证保持原状，主线汇总和票面交付由主代理处理。
