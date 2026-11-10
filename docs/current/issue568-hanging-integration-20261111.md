# #568 吊灯排队回放

基线`672b33d2`，原PR #571 `e46e72a4`；整合产品`330ae65a`，补齐离线投影依赖后`a3311ca7`。即时与延后Triggered/Trap共用现有TryReplay；普通Trap优先，再按原id/位置找Hanging。CallHangingFall仅在原反射调用正常返回后报告成功，未改协议231、原队列门限或原Fall。

## 实际检查

执行代理使用指定PowerShell 7、`-NoProfile -NonInteractive`，候选根`etgm-integ-1110`；每条一次、未超时。

- `tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory <候选>/src -OutputDirectory %TEMP%/etgm-568-build-20261111-r1 -CompileTimeoutSeconds 120`，timeout180000ms：exit0，420源/63资源/18引用，0错误73警告，tool/source为330ae65a。
- `tests/test_hanging_deferred_replay.ps1 -Repository <候选> -DecompiledDirectory <候选>/decompiled -Baseline 672b33d2`，timeout120000ms：15项静态通过，不是原生执行。
- `tests/test_environment_break_completion.ps1`及`-TestOriginalSuccess`各timeout120000ms、exit0；正向10项，负控内部exit1、命中`blocked major remains pending`。
- `tests/test_breakable_column.ps1`，timeout120000ms、exit0，136项通过。
- 四组`tests/run_hanging_deferred_replay.ps1 -ReviewTool <候选>/tools/build_review_candidate.ps1 -SourceDirectory <候选>/src -Baseline 672b33d215baab85ffc883362047ad5f91762d14 -Variant <组> -OutputDirectory <下述独占目录>`，各timeout180000ms，a3311ca7上均exit0，实际PlanOnly、编译与CLR完成。

| 组 | 输出目录（%TEMP%下） | 检查/失败 | 判定 |
|---|---|---|---|
| Candidate | etgm-568-clr-candidate-20261111-r2 | 21/0 | 通过 |
| Baseline | etgm-568-clr-baseline-20261111-r2 | 21/7 | 精确预期失败集合符合 |
| WithoutHanging | etgm-568-clr-without-20261111-r2 | 21/10 | 精确预期失败集合符合 |
| FalseDispatchSuccess | etgm-568-clr-false-20261111-r2 | 21/4 | 精确预期失败集合符合 |

首轮四组因投影遗漏EnvironmentDragunBridge全部编译失败、没有CLR。只新增从真实DragunBridge.cs:10提取该常量，36→37成员；未手写替代值、改产品或放宽预期。r2的新结果不改写r1失败。临时投影目录的Git探测打印`not a git repository`保留，后续编译/模型实际完成。

旧break completion补真实EnvironmentFlipDirectionOffset投影，数量2→3，原blocked-major负控保留；移除该runner旧哈希门。其它专项fixture均有自己的TryReplay桩，不因未投影的Hanging分支批量改五个旧void桩，也不运行依赖旧实机日志的Live审计。

原始日志`build/issue568-{build,static,candidate,baseline,without,false,break,break-negative,column}-r1.log`及四variant的`-r2.log`；各TEMP `result.json`保完整21项transcript与编译结果路径。独立静态对照原生入口、当前产品和diff；另直接读四份r2结果逐项核固定名称与精确失败集合。未发现本范围仍需修正的代码点。

## 交付与边界

S2源绑定离线/构建补齐，**2/4（本轮+1）**。合入后按用户要求关闭功能Issue，不做实机；R1/R2不勾。fake场景/时钟/Unity/Harmony明确，Invoke正常返回不是原生下落、伤害、碰撞或画面完成。未用WINDOW，N/T不适用，未部署或发行。

r1/r2私有投影、模型DLL及旧break/column程序已核绝对路径、归属、重解析点、活跃进程和依赖后清理；保留最小结果/日志与单独完整候选。旧被拒TEMP/local不动，主检出用户WIP不纳入本票。
