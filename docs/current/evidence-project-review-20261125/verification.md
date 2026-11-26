# 联机项目审查验证

2026-11-26，第十五轮。基线`d031d299`，实际[PR1687](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1687)已合`ae3a2636`，最终产品/夹具修正`f54033bc`，compat372/plugin0.372.0、wire255。本轮限定离线交付完成，全项目审查未完成。

PowerShell7/NoProfile；只编译、CLR和被动资源读取，无游戏/Unity/Wwise/Steam实机、部署或发行，未用WINDOW，N/T不适用。作者Meitner/Socrates、独立静核Halley与执行Archimedes分开。前十四轮完整记录固定在[d031d299原验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/d031d299acf442889c15d9956bfb1ef5553f82b6/docs/current/evidence-project-review-20261125/verification.md)，旧失败和拒绝不改写。

## 实际结果

| 子范围 | 独立执行 | 边界 |
|---|---|---|
| #219 GunLight | 首167/0；BaseIntensity167/21、NoDepth167/16、NoHeartbeat163/1；共享helper补两判据后169/0 | 负控均compile0、指定行为失败。真实Gun charge/end、module charge选择、ObjectHeightController和完整source/codec/consumer、实际helper执行；Unity/Light/最终visual与DescriptorFor输入是模型 |
| #233 Mask | 旧阶段340/0；当前345/0；NoCapture63/16、NoClear345/23、RestartBox345/37、RestartOnWait345/25 | 真实Harmony挂钩与TalkingGunModifier、TextBox创建/登记/寿命/缩退/清理摘取执行；localization选择内容、变换/时钟/揭字与网络是模型，真实像素/时序未验 |
| 被动资源 | Archimedes824槽、15灯绑定、338实际point/阈值3/概率.5，六项true | 独立重新读取当前包，不加载Unity；不是原生运行样本 |
| 最终组合 | 633源/63PNG/18引用、0错48警、compiler0；scratch/DLL清 | 源HEAD f54033bc，主仓现役build AST规则；仅构建资格 |
| 协议/握手 | opcode238/238，policy235行/235audited/reasons0，SelfTest20项成立；Hello372为30/0 | 11parser、7policy变异、1路由删除与1live分类漂移检查；Hello限域执行，不代Steam连通 |
| 相邻退休 | Event current41/0、baseline41/20预期失败齐；Reconnect45/0；脚本均0、编译均0 | 只补外围清理桩、未改原断言；新模块本身不由这些stub验证 |

阶段GunLight PlanOnly/full为630源、0错48警（full源05c83880），早于Mask整合；已做最终633构建，未重复PlanOnly。相邻退休各执行一次，全部输出经现役OfflineFixture清scratch；不把新模块外围stub当新产品验证。

## 反例与修正

- #219真实15绑定均base1，但444原灯3/range3，其余5.28/1.64；只采actual Light，原singleModule充能2→5→8、EndCharge回1，不能照旧失败猜曲线。首稿Intensity变化绕快照节流会随渲染帧率发包，已回既有间隔；启停与身份立即。
- 原ToggleRenderers只切枪renderer等，不切Light、不触对白OnDisable。两模块首稿乘remote renderer门已移除；hidden gun下真实灯/框仍在。源失owner/Vitals时发空对白补真实终点。
- #233原Lifespan先等揭字后等4秒；remote无限本地寿命由source登记/存在驱动终点，不自定4秒、不反复重建。同root/Instance等descriptor曾清框重播，Halley发现后修，主线345/0；静核复查接受。真实`.06s`尾部可能跨采样缺帧，时序仍未验。
- Mask原checker把源码默认10当prefab，实际3导致首次失败；修实际期待后六项true。作者用首JSON内正确实际字段，定稿改ResourceEvidence必传；独立用重新生成JSON，未改旧失败。
- 作者GunLight168→167仅删`oldPrimary!=null`前提断言；产品判据保。主线新增helper正常等待两判据后169。Mask298→340扩生命周期，再340→345补等待修复；数量非完成率。
- 首RestartOnWait345/12未命中等待标签：Unity销毁对象等号使null与销毁point相等。改point存活+ReferenceEquals后345/25有效，首结果保为失败负控；没把异常或编译失败当命中。

## 输出与来源

以下根在`C:/Users/admin/AppData/Local/Temp/`。只保result/日志，不提交游戏资源、反编译文本、生成C#/EXE/DLL。

- 独立资源`etgm-r15-resource-independent-e81af64c66be4867a0ed044736a74236/result.json`与runner.log。主线`etgm-review15-20261126/gun-resources.json`保猜10失败，`gun-resources-actual.json`和`gun-resources-database.json`记录纠正/824槽覆盖；两个mask-text-budget结果仅长度，11语种198条经唯一%INSULT的13/14替换后最长95B，无嵌套，含envelope177B。
- 阶段PlanOnly `issue4-candidate-build-5c9c70748a5344cc87eb50e7c352a566`，阶段full `issue4-candidate-build-5cd2bf622a6c493d97eb7038a8336915`；最终full `issue4-candidate-build-fc1c890be7a643dab4f4ee52f79a16da`。均现役清理、无保留DLL。
- GunLight独立首green `etgm-r15-gun-light-910dd07e32f7406ea1a835ac0de3fc44`；BaseIntensity `etgm-r15-gun-light-bc93bf3ad0ea40a08fe4489e9b0f04a9`；NoDepth `etgm-r15-gun-light-9922bfdcf7b844f7a5879a9f3c7031ca`；NoHeartbeat `etgm-r15-gun-light-33fc900f273145d3a5ab725ecb67f809`；新helper green `etgm-r15-gun-light-9e5bb7def861415bb7e220b5adee7d4c`。
- Mask独立旧green `etgm-r15-talking-gun-972251971e3c470688ac91f273b66b0a`；新版green `etgm-r15-talking-gun-5302ba0232c54070baf4e8624fd28380`；NoCapture `etgm-r15-talking-gun-b74f6961e9e34678946b1cc4b83087a1`；NoClear `etgm-r15-talking-gun-46560a1ced744a3ab20f42da2812f6ea`；RestartBox `etgm-r15-talking-gun-0e41f47c48e4409ea08ec3540bca8bed`；RestartOnWait `etgm-r15-talking-gun-ebd6762357a14751986ca44c13ff8f06`。
- 主线Mask等待修正首green `etgm-r15-talking-gun-0663e6c1ab854b169c0b6eab779289ab`；首无效负控 `etgm-r15-talking-gun-30816964e5a3426e96cf8b8b59608cf3`；有效负控 `etgm-r15-talking-gun-2956794a0768450491f52d5e6d2116f9`；加强断言green `etgm-r15-talking-gun-a1bcf38573294713b1297babca0da162`。GunLight主线169/0为`etgm-r15-gun-light-15891d8cd964478080bb1fb977198fa3`。
- 协议`etgm-r15-opcode-independent-b795904903b44aaca9facbb165469eaf`含result与完整stdout/stderr；Hello `etgm-r15-hello-compat372-independent-7b2ead8ba29d45fa8efbfc9bf91f737c/result.json`。Hello生成物清。
- 相邻Event `etgm-r15-adjacent-a3710c873b314ec8a5d52035092a381f/event/result.json`，Reconnect `etgm-r15-adjacent-977184eef35a4ca4b9c413cebb65f5bf/reconnect/result.json`；两者日志同根，旧runner只在本轮新scratch子目录生成，复制轻量result/日志后首次现役清理成功，scratch不存在。

提取/替身的准确范围见[枪灯夹具](../../../tests/GunLightOffline.md)、[对白夹具](../../../tests/TalkingGunSources.md)及[专题](../gun-light-mask-dialogue-20261126.md)。作者与独立结果分开。

## 交付与清理

#219/#233保原0/6（+0），#374保0/2（+0）；离线通过不满足原全原生条款，两票正文/≤300字结论已更新，PR实际合入后依用户规则行政关闭，明确源码已合入、实机未验。父总表继续开放，整体Goal仍active。

gun-light/mask-talk/integration三工作树已在集成、clean、worker关闭、绝对TEMP/祖先后代无reparse/owner/无消费者核后移除。所有本轮CLR与build通过现役runner清scratch；相邻新生成输出接入OfflineFixture后清理，本轮无新增拒绝，不触前轮拒绝。前十四轮16文件、前十三轮七根、前十二轮14桌技文件、前十一轮八DLL与更早拒绝均保留且不重试；范围沿不可变历史链接。unitypy_site13当前被动资源依赖保留，不触local/正式插件/资源/存档配置/.codegraph，不记回收量。

逐提交安全检查、正常推送与PR合并、主仓快进并核HEAD=origin/main；历史未跟踪工具保留。未运行原生，未把关票数/离线断言当功能完成率。
