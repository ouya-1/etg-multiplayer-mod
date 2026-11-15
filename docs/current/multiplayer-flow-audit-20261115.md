# 联机游玩流程审查

目标是通读项目，核对联机正常游玩、隐藏/特殊路线、结束与再开，修复有充分证据的问题并提供对应 Issue/PR。当前只完成首批调用链审查，**未完成全项目审计**。原版基准见[路线全集](game-route-branches-20261115.md)，最新用户允许调整强制结算设计；不启动游戏、不部署，正式安装仍271。

## 基线与已审范围

首批独立工作树 `etgm-play-flow-20261115`，基线 `6fdf819d`。原工作树正在处理武器目录，NPC也有独立在途修复，本专题不接管它们。已读实时开放Issue两页、开放PR、里程碑和最新提交；定向读#436/#438/#655/#982/#12及全部评论。

已沿源码读取：`Lifecycle`死亡/胜利/重开入口、`Scoreboard`建账/最终确认/冻结/补正/显示、`TeamSettlement`返回按钮、`Restart`协调回前厅、`Floors`原生入口/描述符/跟随、`PastScene`结果事件。原版核对Ark、GameManager的延迟重开以及PauseMenu调用链；独立审查另核隐藏坑、地狱抓取、普通捷径和Eevee接力。

## 已有候选

### #1006：结算总截止被统计/确认更新推迟

- 问题：`TickSettlement`先检查统计revision变化并早退，之后才检查六秒总期限；`HandleFinalStatsReady`又会刷新稳定计时。持续更新可无限推迟冻结。起点0被`>0`排除。普通缺确认时到期也额外等待稳定窗口。
- 修复：六秒总期限在稳定窗口之前判定，仍调用现有`FreezeSettlement`保留真实缺端/未确认/未落地标记和补正；正常稳定0.5秒路径保留。未改胜负、复活优先级或消息结构。
- 纠错：创建本票时误把`settlementVisible`读为`settlementPending`。已在票面撤回；真实主机入口正常建账，不为误报修改产品。新增组合测试抽取真实`RequestVictorySettlement`、`BeginSettlement`和ready处理，替换旧夹具的建账/就绪替身。
- 执行：`tests/test_settlement_correction.ps1 -OutputDirectory <全新TEMP>`；基线加`-BaselineRevision 6fdf819d -ExpectRegression`。最终current-r4为237项0失败，baseline-r5为165项30失败（截止），基线缺最终包而跳过72项后续断言。覆盖真实主客入口/ready、稳定提前收尾、0/40秒起点、三种结算reason、持续revision/ready、积压、在线未确认、保留席位的实际断线及补正后的缺端/未确认标记。完整488源编译成功、0错误/102警告，非实机。
- 失败保留：首个夹具CS0176修正后初版99/24、147/0；独核指出缺端用例未断席，补测current-r2/r3分别24/12失败，原因是夹具把离线席位当在线未确认并要求它等满六秒。已改真实断席及独立预期，未改产品迎合测试。此前未提交文档预写的124/36及172/0无执行证据，已撤回。
- 边界：游戏对象/暂停/网络/GUI/存档写入为替身；真实方法覆盖入口、tick、ready、冻结、完整性、codec、ACK及补正。未验真实伤害、Unity画面、Steam或四端。未使用WINDOW，N/T不适用。
- [最终轻量证据](evidence-flow1006-20261115/current-result.json)及同目录基线/编译结果已收录。临时结果在`%TEMP%/etgm-flow1006-{baseline-r1,baseline-r2,baseline-r5,current-r1,current-r2,current-r3,current-r4,full-r1}`；生成EXE/抽取源及完整编译DLL/响应文件已清理。产品与最终测试独立只读核验无阻断；三秒排空精确时点未单独断言。待PR交付。

## 确定缺口与后续实现顺序

以下是源码结论，尚未据此声称修复或功能验收；只在实际准备实施时开子票，确保每张新票都有对应修复PR。

| 路径 | 当前证据 | 待处理 |
|---|---|---|
| 普通图鉴与Past/Lich结果事件 | `PastSceneOutcomePrefix`未判`isDeath/isVictory`；客机Outcome消费一律请求胜利。Lich第一阶段后`pastSceneActive`仍真，主机开普通图鉴可能使客机进入单边结算 | 普通图鉴不得发布结果或被客机钩子拦截，真实结果按语义消费 |
| 暂停菜单延迟重开（#1009） | 原版先设置loading再调用QuickRestart；Mod前缀转`RestartToFoyer`又因loading拒绝，原版调用同时被取消 | 已在独立`etgm-flow-restart-20261115`实施：延迟入口接管、客机菜单副作用前提示，验证/PR待交 |
| END_TIMES Ark | 当前交互直接团队胜利，不执行原生瞄准/资格/选路。#12评论4959已决定恢复主机原版选路，本次用户再次授权 | 连同客机角色重置、模式标志、演出和换层衔接一起实现，不只删除前缀分支 |
| 地狱洞/隐藏坑 | 客机输入锁/黑屏发生在DelayedLoad/LoadCustom被拦截之前；本地待办无主机请求和恢复 | 在抓取/跨层坠落之前实现协调入口；大教堂已有提前拦截不重复修 |
| 普通捷径 | `sessionStarted=false`的普通Shortcut放行主机原生，未走大厅准备提交；客机留前厅 | 衔接现有集合/准备/首层描述符并保SHORTCUT模式 |
| Eevee→Gunslinger接力 | 原版QuickRestart换角色继续下一局；Mod改为回前厅且重置统计，Outcome参数接收仅日志 | 与Ark双Lich路线一起实现协调续局；`nextFloorRestartsRun`目前没有生产端写true，不把接收代码当已实现 |

## 未完成范围

仍需通读大厅/准入/连接/断线退出、角色与运行模式、常规出口/隐藏层门禁、生成与就绪、保存恢复、Clone/英雄/枪魂及全灭、各角色Past/BossRush/SuperBossRush结局、结算后继续/回前厅，再跨查战斗/NPC/经济等对流程的调用影响、重复工作和不可达旧代码。并行武器/NPC专题仅作关联输入，不以它们已有修复替代本审计。

游戏父目录及其祖先未发现AGENTS.md；已使用仓库现行规则和PowerShell7禁profile。新工作树CodeGraph未初始化，查询明确失败后转源码检索；未改`.codegraph`。工作树含既有tracked local输入，作为活跃审计工作树保留，未自行删除或启动历史清理。
