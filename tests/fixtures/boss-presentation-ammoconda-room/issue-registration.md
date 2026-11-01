## 原生 Boss 专属房测试夹具登记

- 关联：#85；本次补证：#318 / #332。
- `test_id`：`boss-presentation-ammoconda-room`；目录：`tests/fixtures/boss-presentation-ammoconda-room/`。
- 观察器：`RealPlayBossPresentationBashellisk.cs`；入口：`run.ps1`。
- 目标：原生二层 `BashelliskRoom01`，Boss GUID `da797878d215453abba824ff902e21b4`。
- 沿现有原生电梯直达 Boss 层、集合进门；不清普通小怪，不取消原角色攻击、原生伤害或碰撞。夹具角色血量上限100，不称为正常难度验收。
- 原生流程的 `NATIVE_OBSERVED_REVIEW_REQUIRED` 仅说明观察流程完成，不能代替 N1–N5、像素或整票功能验收。主要输出为 `wrapper-result.json`、各端 `projectile-instance.json` 和 `realplay.log`。

## 已有黑化节段范围

- `-ForceBlackPhantom` / `-JammedPartsTrace` 默认关闭。Force隐含节段Trace，A在本具原生生成前写既有Force flag，B没有赋值钩子。
- 现有只读部件量具读真实根和非根节段的 `sharedMaterial`、原生黑化标志与 `healthHaver.bodySprites`；不实例化材质。
- 先前已接受 Ammoconda 原生黑化、客机标准phantom节段材质与两帧可见的有限证据；不代全部Boss、全部件或完整寿命验收。此前失败和有限验收不因本次血条工作改写。
- 入口：`python -I -B -X utf8 tests/analyze_bashellisk_jammed_parts.py <run> --mode forced|control --out <输出JSON>`；回归 `tests/test_bashellisk_jammed_parts.py`。
- 历史详细边界见 [黑化节段记录](../../../docs/current/issue318-jammed-parts-native-20261101.md)。

## #318 黑化死亡材质量具

- [PR410](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/410)已正常合并到`90087279`；实际原生候选仍`f72d2d5`，不把合并标记当新实测。候选 `f72d2d5`：补独立 Phantom 材质类型和朝向、渐变、对比度、淡出四标量；协议151/开发版0.151.0，无正式部署。
- 随既有节段 Trace 启用，在原 Sample → JammedParts → Publish 之后记录 `BASHELLISK-DEATH-MATERIAL-TRACE {json}`。主机读真实捕获帧及采样器精灵；客机读真实stream帧和view精灵，另记viewSequence以区别未应用帧。
- 使用sharedMaterial/getter读取实际shader、UV、队列、关键字和幻影标量，不推进死亡协程、改HP或实例化材质；整套量具静态claim仍unverifiable，不能把局部getter片段当完整认证。
- 独立12项离线检查已通过，含126项材质集成；三项专属反例真实编译成功后被断言检出。新双端`native-r1`运行exit0并收尾两端进程；主机有死亡发布，客机86条实际材质/所持描述符匹配，不代产品或像素验收。
- 固定分类exit1/partial：A/B各493条trace，幻影90/99条，13条客机Pending，同sequence双端pair0；最终主机死亡发布/客机终帧及对应退休缺证。B的`terminalReceived=True`可与`frame.Ended=False`共存，末次超时销毁不作正常退休。本窗Part0/3的ID/frame映射和实际UV/queue/keyword/四标量有独立窄确认，旧完整量具claim仍不升级。
- 本轮运行/预编译副本、缓存及多余图片已清，保A/B各0450与0500、index、原日志/结果、必要备份与当前候选DLL；完整复制运行输入需重新生成，不改旧结果。已有local工作树和反例保护BLOCKED不绕过。

## #318 黑化血条补证

- 独立开关 `-BossHealthBarTrace`，默认关闭，环境变量 `ETGM_BOSS_HEALTHBAR_TRACE=1`；Force不隐含本开关。
- 保既有 `SampleBashellisk` → `SampleBashelliskJammedParts` → `PublishBashelliskObserved` 顺序；开启后等 `WaitForEndOfFrame` 写一行 `BASHELLISK-BAR-TRACE {json}`。该相位只标采样点，不证明原生 `LateUpdate` 已执行。
- 从产品 `enemyStates` 取真实字典键和actor/HealthHaver引用。wire0合法；`state.wireId`仅诊断。客机只读同wire `bossFrames`，不借其它实体帧补缺项。
- 按原生 vertical/secondary 标志选controller；记录三个controller的实例、真实HealthHaver登记列表、条段容量和选中条段。以引用定位 `m_healthHavers` 下标，再读 `barSprites` 相应条段。
- 读数包括HP/最大HP、黑化标志、SpriteName/Atlas/Color32转换后的RGBA、FillAmount、Opacity、可见/启用和父链活动状态。缺字段、对象或列表仍写缺证；合法负实例（含-1）不是未知哨兵。
- 原生有1.5秒填充动画，不用 `FillAmount == HP比例` 判产品缺陷；不按序号/近TickCount推两端同刻或因果，不增加延迟门。
- 分析器保真实错frame身份、重复controller/登记错位等异常，后续好样本不抹掉坏样本；缺证保blocked/partial。`productAcceptance`、`pixelAcceptance`、`issueClosureEligible`始终false。
- 入口：`python -I -B -X utf8 tests/analyze_bashellisk_bossbar.py <run> --out <输出JSON>`；回归 `tests/test_bashellisk_bossbar.py`。

### 当前执行状态

- r3离线52项血条回归、54项旧节段回归与真实产品/探针编译已通过；不是新原生或产品验收。
- 新血条第一次双端窗口已结束，但真实日志缺 `selectedBar`、`controllers`、`wireFrame` 嵌套字段；596条被必填形状校验拒绝，分类failed。保原失败，不据此判血条产品失败。
- 当前DTO普通JSON写出已过真实方法15项与完整探针编译；新双端A288/B270条JSON合法，A102/B103条选中血条。完整分类仍failed（A68/B48未登记），不据此称整窗没血条或完整生命周期通过。A产品死亡材质捕获异常另范围继续。
- 两新血条窗口的拟保留PNG被主清理表达式误删，原图不可复查；原日志、index、失败分类与进程结果保留，不补造图片或像素验收。
- 2026-11-01按用户修订取消本入口及相连checker的测试哈希校验，候选以Git commit/PR记录。必要备份、真实编译、双端执行和功能判据继续。
- #318 / #332 本轮未新增功能验收；不能把工具回归或启动成功勾作产品子项。每轮结束更新票正文进度并留不超过300字结论。
