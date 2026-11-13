# 客机混音位置帧误播

2026-11-13，关联 [#898](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/898)、#220/#372。限定客机 Site6 lower/stop 的稳定枪 tenure，不改旧验收、音频 baseline 或 #899 RelayEnd。

## 候选与范围

本轮融合基线（latest accepted）为 `6306b1b8829bf08b99474140c3aee0df9b90c266`：#494/PR903、#887/PR900、#892/PR901及#486/PR897与全部 main 已接受内容保留，wire255/compat267/0.267.0不改。仅在显式隔离 worktree 用 `git merge --no-commit --no-ff` 融合 #898 正式 PR902 原 head `0ea8e8fa9d6611355713e73f014ae6293bbf09f6`，原 base `1f46c2fdcc7847fa732bbd2afc74e2df6849f2be`；保原祖先，局部文档融合，不触主检出三个WIP/untracked或正式head，不reset/rebase/旧整文件覆盖。当前进度：已勾 3/3（本轮 +1），仅补原第三限定核验条款，不新增全量binding门；完整binding/归档/最终清理独立核仍缺证。此前2/3保为历史口径判断，旧失败不改。当前6306组合新四plan已main非编辑实际完成：current403/0、actualGit6306negative403/4仅四target（其余399据summary），full464/63/18/0diag100warn、badge42/0+wiring5/0.267.0过；源码/原文有限分核完。normalmerge候选ec16800a，src/tests/tools对受检3133b477空diff仅main来源，应用后full/badge另过且字面原文限定核confirmed；已PR904合main887e1435并关898/原902，正文state精确回读，实机未验。当前generatedscope清理固定集合缺native-compile.log预检BLOCKED，未删除/未改集合或换路重试。

以下 r1/r2、“当前/修前”、403/0、actualGit1f46旧403/4四target/full464及限定核验均为原 base1f46 的历史结果，不能冒称本轮6306组合执行或验收；旧 result.json 原样保留。原 r1 current/original403/8前置 FAILED、完整 cold wholeSession unverifiable、四TEMP拒清 cleanup BLOCKED 均不洗绿，不碰旧输出或扩大白名单；无本轮Unity/Wwise/听感/真实Steam/GC-FPS/部署/发行，未用WINDOW。

历史受检基线 `1f46c2fdcc7847fa732bbd2afc74e2df6849f2be`，独立 worktree 中的三路径暂存候选；编辑者 STOP 后 main 非编辑执行，非 installed wf-checker。后者仍要求已取消的 hash 回执，当时 BLOCKED，不改代理配置、不伪称独立执行。

产品仅 `EtgMultiplayerAuthoredAudioPlayback.cs` 新增一行：host Site6 分支只让 Event 调用 PostEvent，非 Event 消费返回。End 仍先恢复 duck 并清理；实际 lower/stop Event、Site5空间 Position/Switch、wire/版本/ACK/租约不改。只修多余 API 调用，不宣称听感或真实弱网改善已实测。

夹具增加 byte 席位边界，走安装的 Harmony/PostEvent 捕获、Open/ACK、真实 Journal/Transport/Inbox/hostApply；移动同一枪生成 Position，不手造 Position/End。149 为鸭子枪；另一个枪 ID 15 的 duck 输入明确是 fake，非原生枪发鸭叫证明。四 target 分别 lower/stop × 两枪边界；控制 Event/重复、正常所有权退役 End/恢复/cleanup、Site5坐标更新、Switch。原 Residual 项零删除。

现役 child 只追加正常可选 GameDirectory/ExtractorPath/OutputDirectory：隔离目录父级不是游戏安装根，Roslyn 依赖在原工具位置。完整产品模块仍复制编译；唯有既有 EnemyEnableHook/OldKing 外部 seam。未跑旧巨大 hash review/mutation 包装。

## 原1f46两轮实际结果（历史）

| 检查 | r1 | r2 |
|---|---|---|
| 当前完整音频夹具 | compile0/test1；403项、8FAIL，旧395 PASS | compile0/test0；403项全PASS |
| 同夹具 Git 修前 | compile0/test1；403项、同8个前置FAIL，**非指定负控** | compile0/test1；403项、四target恰在 `898-position-must-not-repost-duck` 失败，其余399 PASS |
| native IL元数据 | 编译/读取0 | 编译/读取0；仅Cecil读元数据，不运行原生方法 |
| 全产品 | 464源/63资源/18引用，exit0、0错误/100警告 | 同规模exit0、0错误/100警告；toolHead16441，source仍受检1f46候选，不冒267组合验收 |

每轮三命令各运行一次，outer r1为1/1/0，r2为0/1/0，均无超时；执行前后三路径未变。警告数来自 builder 摘要，未逐条审核100警告。r2 current/original测试名、顺序一致；原负控四个FAIL均到误播目标行383，不是捕获前置。

r1四target停在首次 PostEvent 后 Journal 条数，四control停在 source送包数量。独立静态确认条件机制：冷 scope 时先取得 tenure，Publish 内 CaptureOrigin 清旧 tenure，Current 拒收；完整八项唯一根因及生产全Session首次冷启动仍 unverifiable，保旧报告。r2只在夹具首次事件前调用真实 CaptureAuthoredAudioOrigin 初始化稳定 namespace，不设置 capability/sequence/frame、不造事件。独立夹具核确认该适配不绕目标；r1失败不改写。

## 独立核验与证据

产品12调用/4源+实际patch/receipt限定 confirmed：End前置、Event不变、Position消费后由调用者退役Inbox，正常Switch只在Site5；可编码的Site6 Switch也被消费，不宣称所有可编码帧语义不变。夹具 r2 12调用/5源+实际patch/receipt限定 confirmed，完整真实捕获及目标非恒真；原始结果12调用限定 confirmed，逐读403 PASS与399 PASS/4个目标FAIL及native IL。原始执行由main非编辑，不是verifier执行。

[轻量原文](evidence-weaknet898-20261113/result.json)保两轮命令、退出、raw及边界；生成程序集、游戏反编译源码/资源不入Git。r1失败、旧verifier refuted/unverifiable、未运行包装和清理状态均保留。正式候选 commit/PR 在交付后记录于票面，不把裸基线当未提交改动身份。

本轮6306暂存及应用后证据见[当前记录](evidence-audio898-current-20261113/current-r1/verification.md)。应用后独立核4Read/Grep、3证据、0源码只确认full/badge记录与原文，不确认输入绑定/唯一执行；staged403全序列未独立逐名核。原第三条另5Read/5记录逐句confirmed，要求“独立实际补丁、夹具和原始执行结果限定核验完成；候选commit/PR与执行来源、旧失败、清理状态及缺证保留”，不是全部binding通过；补第三不冒实机、不重跑旧检查，正式PR902head不改。

## 清理与未验

r1清理先只读检查，白名单漏 `ProductHook.cs.identity.json` 而保护拒绝；**BLOCKED，四TEMP输出未删**，不扩白名单、不换路。r2按现役 extractor 实际来源纳入已知 member-span metadata，仅管理新-r2范围；核绝对范围、祖先/叶重解析点、SID owner、进程终点与可取得消费者，四-r2输出已退役。最小raw/results、当前候选、Git原版基线保留；未来重验重新生成原输入。不可取得的系统进程字段不是全机器无消费者证明。

本方两轮badge生成源/EXE已入口清；字面归档后核独占目录、owner/祖先叶重解析点、终态结果与可取得消费者，四份重复compile/result日志已清，仅此无关scope。当前音频generated清理BLOCKED仍原样保，不借badge清理换路续删。

合关后另核来源/owner/reparse/可取得消费者及证据依赖，仅退役staged重复音频DLL和旧灯光回退DLL，保current音频/前一续局费回退与Git最小记录；不包含generated拒清范围，不强删含trackedlocal的inactive W。

不触碰 r1/#887拒清范围、local、正式插件、游戏资源、存档配置/.codegraph；不统计回收字节。无Unity/Wwise/Steam/听感/真实弱网/部署/发行，未用WINDOW。源码合入对应PR后按现行规则行政关功能票，实机未验不补勾、不关父表。
