# 前厅集结面板候选

关联 [#793](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/793)。基线 `bbed96dc88ec955b60a9988e4e32c462723445a9`；兼容整数256、内包wire255均不改。

**当前进度：已勾 3/3（本轮 +3）。三组固定执行与实际补丁/证据独立限定核验完成；未实机。** 只本票离线范围，不是全LAN验收。

## 最新257组合（2026-11-12）

原PR794正常merge已接受PR797/main`65224d89`，当前受检`bc4a306b`、compat257/wire255；实际产品只Mod两UIhunk13增9删，枪魂/接纳/诊断/已退役前厅岛均未改。不拿原256/448源编译冒本轮。

独立checker三命令各一次：完整450源/63PNG/18引用compiler0、0诊断102警告；当前真UI语句192/0、修前固定bbed192/108，二者compile0、修前runtime1/准确预登记FAIL及唯一SUMMARY；前厅rules60/wire69/nav14与静态接线通过，六compiler/test退出均0。合成UI只24case×8可见调用/文本/enabled，不能代Unity像素或真实取消接包。命令/退出/完整产品输入绑定在TEMP `etgm-triage-20261110/integrated-793-r1`和`etgm-integrated-793-build-r1/result.json`；C/build两独占输出保完整两raw/结果。

限定静态再次核stage0只读，客机非零stage保原enabled及false取消，host后部逻辑只改文字；实际if切片/固定baseline/全部192域及108预期失败完整，已有取消后台可达。完整已接纳功能历史不在该核验范围，产品其他路径未改只由主控Git差分确认；原raw结果另独立核，不冒整个LAN正确。

两输出仅轻量日志/结果、生成源码/EXE已由本轮入口清并实盘核；保当前与必要回退DLL，local及旧保护拒绝不触。当前进度保3/3（本轮+0）；源码合入后关原PR794重复入口及功能票，未实机/WINDOW/部署/发行，不关父总表。

## 最小修改

- `DrawPanel` 原前厅入口条件与本席 `ownReady` 读取保持不变，只读显示“已在出发入口集结”/“请到出发入口集结”；措辞同时覆盖普通门与 BossRush 电梯。
- stage0不再提供手动准备/取消准备。仅客机且stage非零显示“取消本次出发”（pending为“正在确认取消...”），原按钮可用条件不变，点击仍走现有 `SetOwnLobbyReady(false)`。这保留客机取消权限，**不是永久取消/退出集结**；后续集结和出发仍由现有流程裁决。
- 房主在该分支只读；后部专门出发/取消的逻辑不改，仅将出发提示改为集结措辞。没有修改ready网络、Tick、角色变化、协议、#790接纳、枪魂或待合#788代码。

## 输入、切片与待执行检查

`tests/test_foyer_ready_panel.ps1` 接收绝对 `Root`/`Out`；Out必须为新建的 `Root/build` 直接子目录。使用PS7的 `Microsoft.CodeAnalysis/CSharp` 从实际Mod的 `DrawPanel` 唯一目标if节点提取**原文statement**，追加到临时partial方法；固定 `git show bbed96dc88ec955b60a9988e4e32c462723445a9:src/EtgMultiplayerMod.cs` 取baseline，同一fixture分别编译、各运行一次。没有候选树变异源、第三同逻辑组、哈希或身份manifest。

`tests/FoyerReadyPanelTests.cs` 明确覆盖host/client、ownReady0/1、stage0/1/2及pending、epoch0、slot0、角色未知、无点击、GUI初始禁用、非前厅、session已开始与未连接点击。逐case核label、取消按钮及enabled、SetOwn调用/false与GUI恢复；入口未执行时按case保留原GUI，不要求全路径最终true。baseline具体预期失败名称在fixture中预先声明；必须编译成功、运行exit1且实际名单相符才算负控检出，不能把编译失败或预期数量当实测。

[独立执行](evidence-foyer793-20261112/execution.md)已完成：候选/修前均compile0，候选192/0/test0，修前192/108/test1且精确预登记失败名单匹配；full448源/63PNG/18refs编译0/73警告，foyer60/wire69/nav14与静态接线通过。首次Git输出参数捕获128发生suite前，修命令后单次执行，非产品失败；原fullcompiler警告流已退役，不逐73条原文。原runner只清本run源/exe，日志/light归档后本轮输出目录退役，保护异常未故障注入。[独立静态](evidence-foyer793-20261112/static-verification.md)完整actualpatch/ModUI邻近host控制/真slice/fixture/JSON/raw负例及完整编译回执已核，原三条限定验收均成立；物理mask生成沿原finding静态范围，未补实机。

**证据边界**：只执行该if分支；GUI/GUILayout与状态/调用均为边界stub。不能证明Unity像素、真实ready网络副作用、房主后部控制执行、正常门/BossRush实机出发或永久取消。未用WINDOW。最终组合检查、独立核验及Issue正文交付由主编排接续。
