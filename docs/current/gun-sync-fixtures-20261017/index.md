<!-- gun-fixture-index-v1:20261017 -->
## 枪械文件级方案与夹具交付

2026-10-17，#215至#235的21份明细评论已经追加并逐字回读。每票包含已核源码、修改文件和具体动作、独立用例与资源选择、验证入口、结果处置及执行顺序；原正文、历史失败、标签和开放状态不改，不增加原关闭条件。

### 执行顺序

以下仅是枪械批内的共享文件顺序，不打断当前#23、W1-W7等在途主线，不要求前票整票关闭。共享源码串行修改，独立用例可以分别准备；实现与跑测分开，原生同时只跑一票。

| 顺序 | 明细评论 | 范围 | 具名用例 |
|---|---|---|---|
| 1 | [#215](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/215#issuecomment-4074) | 弹匣、模块、装填 | 3 |
| 2 | [#216](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/216#issuecomment-4095) | 枪角、显隐、手状态 | 3 |
| 3 | [#224](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/224#issuecomment-4115) | 合法跨图集形态 | 2 |
| 4 | [#225](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/225#issuecomment-4135) | 双持主副枪 | 2 |
| 5 | [#217](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/217#issuecomment-4155) | 枪口池与材质 | 2 |
| 6 | [#218](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/218#issuecomment-4175) | 壳与弹夹 | 2 |
| 7 | [#219](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/219#issuecomment-4195) | 灯与屏幕效果作用域 | 3 |
| 8 | [#220](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/220#issuecomment-4215) | 枪音频来源 | 3 |
| 9 | [#221](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/221#issuecomment-4235) | 蓄力效果 | 2 |
| 10 | [#222](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/222#issuecomment-4255) | 光束枪口循环 | 2 |
| 11 | [#227](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/227#issuecomment-4275) | 子动画与粒子 | 3 |
| 12 | [#226](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/226#issuecomment-4295) | 悬浮召唤枪 | 2 |
| 13 | [#223](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/223#issuecomment-4315) | 合法挥击 | 1 |
| 14 | [#228](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/228#issuecomment-4335) | 装填出物 | 3 |
| 15 | [#229](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/229#issuecomment-4355) | 存魂与释放 | 1 |
| 16 | [#230](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/230#issuecomment-4375) | 装填吸入 | 1 |
| 17 | [#231](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/231#issuecomment-4395) | 星数与覆盖动画 | 1 |
| 18 | [#232](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/232#issuecomment-4415) | 持枪锁定 | 1 |
| 19 | [#233](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/233#issuecomment-4435) | 友情对白 | 1 |
| 20 | [#234](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/234#issuecomment-4456) | Mimic源枪与恢复 | 2 |
| 21 | [#235](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/235#issuecomment-4476) | 敌人Gun事件 | 1 |

### 已写的夹具

- `tests/GunSyncFixture.cs`：双端入场、屏障、输入和恢复。
- `tests/GunSyncFixtureActions.cs`：真实Gun/Controller动作及host-only目标构造。
- `tests/GunSyncFixtureObservers.cs`：实际对象、枪帧、图集、挂点、原生调用、包与截图请求。
- `tests/gun-sync/cases.json`：41个具名case、302个case内变体行，严格绑定枪/变体/拥有者；75条敌方持枪引用保留独立选择。
- `tests/run_gun_sync_fixture.ps1`：`-List`、`-ValidateOnly`、`-CompileOnly`及源码绑定候选的`-LaunchGame`；默认只编译。
- `tests/test_gun_sync_fixture.ps1`：独立离线准入、分析器负控及C#5编译。
- `tests/analyze_gun_sync_fixture.ps1`：双端回执与样本完整性、匹配包时间、帧耗时分位数；Functional与Timing分开。

PS7、禁profile。原生manifest必须来自`tools/build_review_candidate.ps1 -RetainCandidate`，不接受任意DLL，不部署正式插件。独立入口不改已有`run_real_play_probe.ps1`，也不伪造其不存在的`-GunCase`参数。

### 实际结果和剩余工作

独立完整离线检查退出0：**1848项检查、1378次准入**；夹具和预加载器的C#5原生引用编译均exit0。4份PS7脚本AST通过，前后7份文件SHA256一致，编译输入30项身份无漂移。首轮PS解析和第二轮4处C#失败原回执保留，修正后另轮通过。

**原生启动与音画、网络、性能样本均0，没有关票。** 检查数不是原生用例通过数或完成率。`charge-retire`、`beam-reconnect`、`dual-break`、`mimic-recovery`目前只准备原生状态并写`reconnect-handoff.json`，进程重连/恢复自动化仍未完成。Wwise/池调用不能代证听感/可见像素，玩家weapon包统计不能代证敌人或owned通道；未触发的控制器输入仍记未覆盖。

两轮runner清理可再生编译物/输入副本共437326字节，最终轮659398→357231字节（后者为写最后回执前计数）。两份重复catalog的退役命令在启动前被策略拒绝，未重试或绕过：**BLOCKED，残留catalog共698516字节，两目录实际710424→710424字节**；其余是必要回执。未动其他会话输出、local、正式插件、游戏资源、存档/配置或.codegraph。

### 身份与接续

HEAD=origin/main=`6ba986dfe35b488df3b51a998d16c5db45d95b04`；产品src相对发现基线`228538255d782dc0d5d7901b8219cb41410ac45e`无差异。本轮只交付测试与文档，按本轮范围**未提交或推送**；Issue评论已写入Gitea，本机文件不是已存在的远端源码链接。

本机入口：`docs/current/gun-sync-fixtures-20261017/README.md`；完整明细：`plans/plan-spec.json`与`plans/plans.md`；实际身份/结果：`delivery.json`、`verification/final-summary.json`；21票发布回读：`publish-receipt.json`。后续只按本票已有判据跑基线、修证实的缺口、独立复测和结算，不恢复#17或扩大原关闭条件。
