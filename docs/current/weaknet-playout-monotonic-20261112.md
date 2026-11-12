# 弱网播放时钟单调（#841）

日期2026-11-12，基线 `a2ab3f60`；关联 #8/#366，不否定已有播放缓冲与原生断流验收。本票只修已登记递增迟到双包令播放游标回退的反例。

## 当前接收

2026-11-12，当前进度：已勾 3/3（本轮 +0）。基线已接受PR846/main `c53ab50d`，正常融合原PR845，当前Playout/两个新增测试与原交付同；摘要不恢复旧进度。受检`1cfb714b`当前非编辑full458源/0diag/100warnings（builder摘要）、聚焦14828/0和原28/0，compile/test双0无超时、编译输出与stderr为空，suite仅一次。源码与[执行原文](evidence-weaknet841-20261112/current-r1/verification.md)分别限定confirmed；完整后置冻结仍partial/unverifiable，不记全clean。main写源码报告令checker后验全树dirty/exit1，保partial而不称前后clean；main已核src/tests/tools/build输入空diff，后置盘点生成slice/exe不存在；不据此重跑。范围只已Started的游标单调与匀速反例，不保证任意轨迹同源时刻无位置回拉；未实机/部署/发行/WINDOW，已PR850合入并关#841/原845，不关#8/重写#366，用户test_playout.ps1 WIP不动。四份重复编译/测试stream日志和旧#830 DLL已核归属/无消费者后退役，保当前#841/回退#837与Git原文，旧拒绝/local不碰。

## 修复

`PlayoutClock.RenderTime` 在Started后维护源时间游标。delay/offset变化使目标变早时保持，目标追上后继续，不倒放；未Started的诊断查询不初始化游标，首次源时间允许负值，Reset清游标。查询不按固定步长推进，状态未变的同now重复查询保持一致。

只改PlayoutClock字段/Reset/RenderTime；Observe/History、Session/Mod/Protocol、用户dirty `test_playout.ps1`及原208行PlayoutTests均不改。不修武器footer时间匹配，不承诺所有非匀速插值不回拉。

## 实际执行

编辑者停止且三文件全部暂存后，main非编辑者各执行三命令一次，外层120000ms，测试内部每child30000ms，full90秒。精确命令、raw与结果见 [轻量记录](evidence-weaknet841-20261112/result.json)。

- 候选compile0/test0/外层0；聚焦14,828断言0失败；原PlayoutTests.Main实际执行28/0。
- 同candidate测试+基线五产品源compile0/test1/外层1；聚焦14,828断言152失败，原28/0。大量循环/三次query重复，不能说152独立缺陷或14,828功能验收。
- EXACT与WRAP真实gate/Feed自然seed到offset40ms/delay65ms，双包把目标推到5.4167。修前render5.418333→5.4167、匀速x32.50999→32.5002；修后render保持5.418333、x32.50999→32.51（浮点微差），下一帧恢复。
- 三seed长burst分别保持25/28/23次，最终追上目标，没有永久冻结；负值起点/Reset低新时钟/同帧query及原传送/外推测试保留。
- 完整产品编译458源/63资源/18引用、compiler0、0 diagnostics、100 warnings。当前runner已清编译DLL/scratch，聚合结果亲核，不声称审阅过完整compiler/response/100条warning原文。
- 独立Opus verifier亲读冻结patch、候选clock/Feed/显示接线、实际test seam、红绿raw/result与full JSON，confirmed限定修复；执行来源main，不是编辑者或verifier执行。

## 边界与清理

测试入口是admitted-pose boundary：真实gate/watermark与Feed切片、完整clock/history，Peer/Vector3等为壳；未运行实际Pump/SDK/Unity。完整入口可达性是独立静态材料，不冒充真实接收测试。真实Steam/公网/像素/四端未验，未部署发行或WINDOW。

保证限已Started、有限正常输入及本次匀速反例；新增历史样本可能改变同一时间的插值位置，不能扩大为任意轨迹完全无回拉；不证明无限长会话或本地时钟倒流。

正负生成slice/EXE、full DLL/scratch已runner自清；保必要基线/候选及轻量证据等PR组合。含历史tracked local的worktree未force删，清理须遵守prune入口；正式插件/游戏资源/存档配置/.codegraph不触碰。当前main组合由接收会话另核，不能把原基线通过当最新组合通过。
