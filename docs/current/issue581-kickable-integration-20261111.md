# #581 桶破裂动画整合

基线`6683e9da`，原PR #582 `83c340de`，整合候选`db418589`。产品只补同id Broken终帧在本具作者default/impact/safe clip集合内匹配、原属性恢复及safe分支；generic先到则等待，special成功后调用原pending清理。Broken离屏取原缓存帧，普通滚动采样不改；协议231不变。

## 实际定向检查

独立执行在游戏目录下`etgm-integ-1110`，指定PowerShell 7 `-NoProfile -NonInteractive`，九命令各一次、全部exit0、无超时：

| 检查 | 实际结果 |
|---|---|
| `tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory <候选>/src -OutputDirectory %TEMP%/etgm-581-build-20261111-r1 -CompileTimeoutSeconds 120`，timeout180000ms | 420源完整编译，0错误73警告 |
| `tests/test_kickable_break_animation.ps1 -Repository <候选> -Baseline 6683e9da`，timeout120000ms | 20项静态通过 |
| `tests/test_kickable.ps1 -Mutation None`，timeout120000ms | 117项模型通过 |
| 同入口BreakSelection/BreakSafe/BreakCachedFrame，各timeout120000ms | 分别命中359选择、360安全分支、离屏缓存帧断言；内部exit1，runner exit0 |
| `tests/test_kickable_kick_audio_origin.ps1 -SourceDirectory <候选>/src -OutputDirectory <候选>/build`，timeout120000ms | 26项通过 |
| `tests/test_environment_break_completion.ps1`，timeout120000ms | 10项通过 |
| `tests/run_hanging_deferred_replay.ps1 -ReviewTool <候选>/tools/build_review_candidate.ps1 -SourceDirectory <候选>/src -Baseline 6683e9da7448087b1c01a7e72f07b30a3e8ed93e -Variant Candidate -OutputDirectory %TEMP%/etgm-581-hanging-20261111-r1`，timeout180000ms | 21项实际CLR通过 |

新负控使用真实产品复制件，不修改源或把编译错误当成功。共享AudioOrigin的Sprite补两个缓存字段；Hanging及break completion仅适配PrepareKickableBreak的bool签名，Hanging仍对超范围调用抛错。当前kickable runner移除旧哈希回执，旧位置负控锚点随真实snapshot.Z更新。

日志`build/issue581-{build,static,kickable,selection,safe,cached,audio,break,hanging}-r1.log`；原始模型结果在`build/kickable-20261111-0254*`、`-025500-867-BreakCachedFrame`、`kickable-kick-audio-origin-20261111-025512-536`、`environment-break-completion-57eaaaf8ce59474a9cfd9a011c52ea15`，吊灯/完整编译结果在上述TEMP。

独立静态确认本具合法clip匹配、safe属性、generic等待与special清理调用位置。七个具体sprite断言不是恒真检查，但左右/南北共享帧，不能声称单帧唯一还原主机方向/clip；真实资产像素与清队列完整寿命未在本轮核验。执行证据来自独立checker，静态审者未执行命令。

## 交付边界

S2离线/构建补齐，**2/4（本轮+1）**。合入后按用户要求关闭功能Issue，不等实机。R1/R2不补勾，未测原生动画、伤害、声、像素或全类型生命周期。未用WINDOW，N/T不适用；未部署或发行。

本轮八处模型输出已核路径、归属、重解析点、活跃进程与依赖后清理生成源码/程序集，保留原始结果和日志；单独完整候选暂留。旧被拒TEMP、local、主检出WIP均不纳入。
