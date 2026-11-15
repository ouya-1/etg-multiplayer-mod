# #1034 普通捷径离线验证

基线`d5617453`，路线候选`c91f2e8a`；正常融合武器PR1033/1039与NPC PR1040，新增取消修正`ef83757b`，当前产品`6fd43cb9`、入口夹具`7ac4a47f`。修复PR1037。未实机、发行或部署，安装271不动。未用WINDOW，N/T不适用。

PR1037已合入`477c493f`，Issue1034按4/4源码/离线关闭，明确源码已合入、实机未验。

后续纠错PR1049：用户指定的原版资源表明确主线七项，Bullet Hell为index6。r2/r3夹具误列Hell为custom，原“真实列表”核验口径撤回，旧结果不能证明真实Forge→Hell(nextIndex7)。产品按定义索引计算及接收校验正常，本次只修测试；修订836c17c2独立路线r4为419/0，明确Forge→Hell走next分支且主客游标7，四个相关负控均编译0/test1/runner1，独立补丁核验无遗漏。旧结果保留。

## 产品与依据

- 普通捷径复用现有全员集合、prepare/ACK、三秒倒计时、commit与原生电梯碰撞；普通项不要求Rush付款，Rush/Super仍保付款和原选择资格。冻结之后选择变化或离开取消，客机不能凭本地转盘单独发车。
- byte7分配Past两位、Ark两位、shortcut起点三位、首次生成一位；28字节头和scene偏移不变。NPC合入的rainbow独立在byte24 bit1。最终兼容号289，主机检查点格式14；旧格式按既有入口拒绝，不承诺跨版本续局。
- 原生TriggerShortcut在loader前写SHORTCUT/起点/first；DungeonData生成会清first。描述符保存生成输入，就绪比较模式与起点，不比较已消费first。后续换层和Clone保起点、不重开首层生成。
- 原生ReturnToFoyer保留GameManager且不清模式；StartSession清NORMAL/0/false，之后冻结电梯原生协程写本次选择。主机续局的loader重建目标first；同层恢复不重播生成。

## 已执行

实现者不运行测试；独立执行者使用全新TEMP直属目录，runner用真实产品方法和CLR替身，完整编译仅读取游戏程序集为引用。

| 输出目录（TEMP下） | 实际结果 | 边界 |
|---|---|---|
| `etgm-flow1034-entry-r1` | 编译0、测试0，324项0失败 | 完整入口、gate/prepare/ACK/countdown/StartSession与原版TriggerShortcut，Harmony作用于CLR替身 |
| `etgm-flow1034-entry-r2` | 编译0、测试0，390项0失败 | 新增真实名单/reset、prepare和countdown取消，3→2人改前门与重选捷径重新提交 |
| `etgm-flow1034-route-r1` | 编译0、测试0，327项0失败 | 初版Clone错误模拟新局，floor列表漏前厅；保留结果，但不能据此验收Clone |
| `etgm-flow1034-route-r2` | 编译0、测试0，355项0失败 | 修正前厅index0/Hell custom，真实Clone包装方法、同epoch及递增generation；保Ark回归 |
| `etgm-flow1034-route-r3` | 编译0、测试0，419项0失败 | NPC合并后四捷径/first/rainbow组合及checkpoint；保原Ark与Clone回归 |
| `etgm-flow1034-route-r4` | 编译0、测试0，419项0失败 | 修复真实七层表及Hell index6/nextIndex7；mixed flags与非法包prior索引同步修正 |
| `etgm-flow1034-npc-r1` | 186项0失败，30个内置负控拒绝 | 贡献/主机与客机journal/checkpoint格式回归，host14/client12/NPC2 |
| `etgm-flow1034-npc-r2` | 186项0失败，30个内置负控拒绝 | NPC合并后同一贡献回归，新增字段不移位 |
| `etgm-flow1034-full-r1` | 489源、0错误、102警告 | 当时HEAD为d561但含未提交路线改动，非纯d561基线构建 |
| `etgm-flow1034-full-r2` | 490源、0错误、102警告 | 完整产品090a7cf2，已含武器PR1033；不加载游戏、不保留候选DLL |
| `etgm-flow1034-full-r3` | 490源、0错误、102警告 | 再融合PR1039铲子修复；尚未包含后发现的readiness-reset一行修正 |
| `etgm-flow1034-full-r4` | 492源、0错误、102警告 | 7ac4a47f，含取消修复与NPC PR1040，compat289/host14 |

入口11个选定负控均编译成功、业务断言失败（test exit1）：ordinary-bypass、ordinary-paid、ack、countdown、selection、start-mode、start-shortcut-floor、start-shortcut-first、client、client-payment、timer。该runner遇预期负控仍报告FAIL/exit1，按真实负控结论记录，不修改原result为PASS。

路线11个选定负控均编译0、test exit1，命中业务失败：read-reset-mask、wire-shortcut-first、describe-first-generation、loader-shortcut-mode、loader-shortcut-start、loader-shortcut-first、readiness-shortcut-first、checkpoint-shortcut、checkpoint-shortcut-first、restore-shortcut、restore-shortcut-first。每组在首个失败停止，不把不同检查数相加算功能覆盖。

NPC融合后另跑四个相关路线负控：wire-rainbow、read-rainbow、read-reset-mask、checkpoint-shortcut-first，均编译0、test/runner exit1，分别命中wire、admission或restore业务断言。最终正控入口390/0、路线419/0、NPC186/0；完整产品492源/0错/102警告。

Hell夹具纠错r4仅重跑相关read-reset-mask、shortcut-range、loader-shortcut-start、loader-shortcut-first，均编译0/test1/runner1，命中预期业务FAIL；没有重复独立入口/NPC/完整编译。此轮运行产品已含后续hidden-entry及武器main修复，compat290，测试修正未改产品。

独立入口审查发现成员变化经`ResetLobbyReadiness`清stage却残留冻结电梯，余下玩家不能改走前门；已补调用`ResetFoyerRushEntry`。原入口r1未抽真实名单/reset，且取消仅覆盖prepare阶段。修订r2通过390项，并新增readiness-reset负控准确命中剩余两人无法改前门；selection/ACK/countdown三组相关负控重跑也成立，均编译0/test1。原r1保留，不能拿它代新增缺陷验证。

独立产品复核确认reset只在成员/身份等变化时执行，非每帧清入口；原生持续碰撞允许重选入口。路线/夹具独核未见新阻断。恢复静态复核追查实际checkpoint生产顺序，未找到合法mode/start与目标分歧；撤回人为构造不一致引出的冗余应用建议，不额外膨胀产品。完整恢复编排仍只是静态核验。NPC合并位分配、checkpoint读写顺序及主客rainbow来源独核无新增阻断；最终两组修订夹具独核无新增阻断。源码/离线限定验收4/4，不代原生全流程或像素验收。

## 替身与保留边界

实际源码方法覆盖Describe/Begin、codec/Accept/Tick、loader、模式就绪匹配、检查点编解码、恢复接收比较、native context应用和Clone包装。Unity生成、首次标志消费、完整主机续局编排、背包恢复、网络/chunk传输、部分就绪通知、动画和费用转账均有替身；不代Rat实体、随机装备、真正Steam接包、原生费用扣除或全流程验收。

初版路线失真由静态审查发现；修订仅改夹具，未修改产品迎合错误预期。旧r1不覆盖、不删改。

runner核TEMP绝对路径、重解析祖先、所有权与活跃消费者后清除生成源码、复制依赖、EXE/DLL/RSP，保日志/result。活跃工作树及现有输入保留，不触碰正式插件、存档/配置、local或.codegraph。
