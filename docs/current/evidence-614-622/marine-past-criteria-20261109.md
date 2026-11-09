# #620 Marine Past 观测与验收边界

更新：2026-11-09。**第 3 项仍不可验收，保持 2/3（本轮 +0）**。此前根据 m5 摘要关闭票的结论已撤回；m1–m5 的实际观测不改写成失败或新的通过。

## 已保留的 m5 观测

runner 记录 `status=PASS / failure="" / launched=2`，两端 `fourLines` 为真，观察器状态均为 `NATIVE_OBSERVED_REVIEW_REQUIRED`。摘录如下，完整的保留摘要见 [m5](marine-past-m5-20261109.md)：

| 字段 | A | B |
| --- | --- | --- |
| deathFrames / gone | 134 / 1 | 0 / 1 |
| portal | 1 | 1 |
| fogRadius（累计，1位小数） | 0.0..16.0 | 0.0..16.0 |
| actorsMax / actorsHidden | 4 / 1 | 4 / 1 |
| victoryTalk | 1 | 1 |
| freeze / credits / settlement / timeScaleRestored | 1 / 1 / 1 / 1 | 1 / 1 / 1 / 1 |

这些读数是进展，但不是逐对象、逐时刻或像素一致性的完整证明。`candidateCommit=ace590cc` 是 runner 当时记录的源码提交；实际产品 DLL 来源没有完成独立核实，不能仅据该字段称“产品与夹具同版”。

## 量具修正的有效部分

- m1/m2 的 B 侧控制器采样曾被 `role == "A"` 门置空；m3 两端都读到控制器及四个演员字段。m4 去掉该门后 B 的 `actorsMax` 从 0 变为 4。
- 客机不跑 Marine 本地导演，而由 `pastSceneViews`、Dialogue 和 Fog 帧承载表现。本地 GameObject 的 `activeInHierarchy` 不等于远端 view 的实际表现；“客机所有本地对象必定 inactive”也不成立，m4 的四具演员就是反例。
- `TerrorPortal.localScale.x` 不是雾半径；原生 `HandlePortal` 推进材质 `_LocalTime`，量具现改读 `DimensionFogController.radius`。
- m5 的 B 侧 `portal=1` 表示该窗通道可见性量具曾命中 portal，不能回推 m4 同一对象的传输或时序。

机制参考：`src/EtgMultiplayerPastScene.cs:255-324,668-671,924-940,1014-1024,1304-1327`；`src/EtgMultiplayerPastSceneVisual.cs:169-172,351`。先前 `marine-criteria-verifier` 核实的是这些源码机制，不是 m5 整票验收。

## 独立验收复核：unverifiable

`verify620-acceptance` 对当前源码与保留摘要独立静态复核；结论是**摘要不足以关闭第 3 项**，不是产品 FAIL。主要限制：

1. **状态不是全项汇总。** `MarineWriteVerdict` 的状态只依赖 body、credits、settlement 与 victoryTalk，没有要求 portal、fog、四具演员及隐藏、freeze 或恢复成立。通用回执的 `passed` 另要求观察器状态为 `PASS`，不能把 runner PASS 与 REVIEW_REQUIRED 拼成通过。
2. **范围相同不是过程相同。** `MarineSampleFog` 将所找到 fog 的多次读数累计成 min/max，仅输出一位小数；没有按身份/序列/时间配对。原文“雾半径两端逐位一致”撤回。
3. **名字计数不等于本体呈现。** B 按四个演员名字区分，但演员路径下任意可见子 renderer（包括阴影）都能计入。`actorsHidden` 只表示曾经计数非零后某次为零，未绑定死亡边界或四具本体的逐个退休。
4. **对白来源未闭合。** B 只认 `MarineBodyGone` 后首次采到任意新字符串，未绑定文本 id、VictoryTalkDoer 或预期台词；A 只认对象激活。两者都不足以证明完整胜利对白。
5. **结局标志有歧义。** `freeze` 取 saturation<0.95；`restored` 取之后任一 timeScale>0；`settlement` 接受 visible/requested/pending 任一。尚无完整发生顺序及最终可见页面证据。

源码位置：`tests/fixtures/boss-presentation-marine-past-room/RealPlayBossPresentationMarinePast.cs:337-561`；`tests/RealPlayBossPresentationFixture.cs:2501-2520`。核验读取6文件、8次调查调用，没有执行游戏或测试，也没有把当前 HEAD 的源码当作已核实的 m5 DLL。

## 清理与下一步

m3/m4/m5 运行目录和原始截图/输入已被前段工作退役；当前只留摘录，不能声称原始日志仍在那些目录，也不保证旧窗完整重放。原文把 m4 的 `health zero frame=11706` 误写进 m5 复现说明，该引用已撤回。

下一窗只补原票所需：明确候选、分别读取四具本体与 portal、绑定胜利对白来源、记录实际雾状态及结局边界，保留最小配对和画面证据。不开新的产品 guard，不扩大验收范围。

本次没有使用 WINDOW，也没有完成 STRICT 配对；不对旧窗补填 N/T 或采样间隔。100血是夹具条件，不是正常难度验收。没有证据支持把 `introCardBar=1` 解释为实机出现了名片：m1 已记录 `card=0`，后续该字段经过 Past 判据豁免。
