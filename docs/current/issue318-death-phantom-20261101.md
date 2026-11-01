# 蛇王死亡幻影材质修复

## 本轮范围与基线

- 关联 [#318](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318)、[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。本轮从已同步 PR409 / `085844b3` 开始；产品与测试候选提交为 `f72d2d5`，后续结果文档不充当原生加载候选。
- 实时读取开放票、相关完整评论、里程碑与 main 最新提交；读取时开放31票、里程碑3个。历史关闭并入的子票不等功能验收。
- 限定产品缺口：黑化蛇王死亡时使用 `Brave/LitCutoutUberPhantom`。旧材质描述不支持该 shader，进入 legacy 后现场 `override=1` 与五个作者候选 `override=0` 不匹配，捕获抛异常并提前结束。这条有限因果链已独立静态核验；原生日志未直接记录 kind，不能排除更早的表绑定失败也曾发生。
- 增加独立幻影材质类型，沿现有死亡帧传递朝向、渐变、对比度、淡出以及 main UV、颜色、队列、已知关键字；普通作者资源保持原绑定。协议151、插件开发版本0.151.0，未正式部署。
- 量具只读死亡帧与实际精灵材质；随已有部件 Trace 启用。无血条门放宽、无正常伤害修改、无协程推进或回退放宽。
- 当前材质测试、版本回归和坦克兼容测试入口移除测试身份哈希及前后身份比较，使用普通 commit/PR 和实际执行结果。旧历史结果保持原样。

## 验收条件

1. 专属真实采样器→编码→组包→客机绘制回归通过，头部淡出1与节段淡出0分别还原；既有 Lit / outline / VFX 回归仍实际通过。
2. 真实游戏程序集引用下产品与夹具编译通过。
3. 新原生双端窗口正常击杀黑化蛇王：主机不再因该材质抛异常，有成功发出的死亡帧；客机收到并真实绘制幻影材质及参数，并记录终态与退休。
4. 缺证或其它新失败如实记录，不把启动、计数或静态结论当整体像素验收。
5. 本轮结束更新两票正文进度和短评论；只有总清单子项完全满足才勾选。当前 #318 0/6、#332 0/32，尚未新增验收。

## 当前状态

- 产品提交`f72d2d5`与结果文档提交`0daa6b86`已通过[PR410](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/410)正常合并，已接纳main为`90087279`，本地HEAD与origin/main一致。两项待推送提交各自空白/仓库检查exit0，使用指定PS7；没有重跑产品/原生或永久部署。旧不合规index检查结果仍按过程偏差保留。
- 候选 `f72d2d5` 的固定12项已由独立checker执行一次并全部exit0：材质1064项、死亡绘制54项/粒子40项、材质集成126项（含16幻影用例）、诊断31项、JSON15项、血条52/部件54项、版本42项、坦克兼容及真实产品385源/探针139源编译。材质与死亡入口本轮 `SkipMutations`，不声称完整旧变异集已运行；坦克14变异与12接线负控实际检出。
- 另在候选提交的可丢弃副本上执行基线和三项定向反例：基线compile0/run0、126/0；缺phantom shader与wire拒kind4各compile0/run1、126/16；客机丢淡出compile0/run1、126/2，命中phantom7/13。编译均成功、无UNEXPECTED，不用编译失败替代反例检出。
- `verify318-phantom-r1` confirmed仅字段表达、wire/client Apply及旧类型布局；量具完整静态claim仍unverifiable，所读off-return/getter片段有支持，Id映射与相对旧diff未在预算内收口。新原生必须按实际输出判断，不能引用为完整量具认证。
- 本地只读分类脚本先被静态反例推翻跨wire历史退休、坏字段崩溃等判定；主限定修正后两组8+4合成控制实际期望一致，最后静态confirmed只限发布顺序、最终退休序列及Pending坏shader三处修正。它们不是原生结果或完整量具认证。48个合成输入日志已清理，实际输出JSON、stdout/stderr和工具源保留。
- 新双端`native-r1`已结束，19:03:30至19:05:55，运行exit0、A/B disposed且failures为空。主机有capture/publish，客机实际死亡副本使用Phantom材质；不是启动成功或旧存活期材质读数的替代。
- 独立只读分类唯一执行exit1/partial：A/B总493/493条trace，kind4 90/99条，客机86条frame/view序列对齐且实际GPU参数匹配、13条Pending，同序列双端pair0，配置的解析/材质错误为空。四项缺证：同序列双端pair、主机最终terminal publish、客机terminal frame、对应终态退休；原`productAcceptance/pixelAcceptance/issueClosureEligible=false`。
- 原行A `realplay.log:3167/3169`、B `:2912/2914`的Part0/3及ID/frame映射经`verify318-native-material-readings-r1`有限确认；客机UV scale1,1/offset0,0、queue3000、perpendicular1/gradient.75/contrast1.3与fade1/0、known关键词与所持描述符对应。Aseq3与Bseq5不是双端同序列；材质槽位定义是主转交原文，完整shader规范映射、整量具和像素不外推。
- B末summary `:3467` closed/terminalTrue但frame sequence/ended/viewSequence为空、view0；player日志有`view dropped leave=False expired=True terminal=True`。terminalReceived不是材质帧Ended，不把超时销毁算正常退休。下轮限定调查终帧/时间窗口与同序列取证，不改门洗绿、不重跑旧窗。
- 输出目录：`build/issue318-death-phantom-20261101/`。离线55个副本和分析器48个合成输入已清；本轮原生运行/预编译复制DLL、探针、缓存、源码和多余生成PNG已清。保A/B各0450/0500四张已读最小图、index、realplay/player/etgm原日志、运行/编译/分类结果、slot备份和当前check-r1产品DLL。完整运行复制输入退役，重放须重新生成，不改旧结果。定向反例52源副本/4exe和含tracked `local/`的两个编辑工作树仍BLOCKED、不换方式重试；正式文件、存档配置、.codegraph未作为清理对象。
- 旧血条 `native-json-r2` 的完整 failed（116条未登记）与被误删图片的记录不变；旧窗口不重跑、不补造截图、不改写旧失败。
- 两编辑代理实际超过给定调查预算（完成事件分别显示62、82次tool use），编辑与执行没有混用。主审查发现首版误占 VFX 标量槽、新增缺 shader 防御分支，已在组合候选中纠正；未把编辑者的差异自检当独立编译通过。收尾index检查的Git/Python实际exit0，但checker误用WindowsApps PS7而非指定pwsh，记流程违规，不冒合规通过、不重跑原范围；提交后的逐commit检查另按指定入口执行。
