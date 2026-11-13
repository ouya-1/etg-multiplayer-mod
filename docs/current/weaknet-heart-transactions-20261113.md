# 存心事务精确回复

2026-11-13，refs #887。当前进度：已勾 1/3（本轮 +0）。从已接受 main `1f46c2fd` 正常融合正式 PR895 `aac7ecf5`（原 base `2290e8bd`），保 #486 死亡统计、金币/Goop/环境/援军/S4/S5/魔眼及全部已接受内容；compat267/0.267.0 正常推进，wire255/full20 保，既有8项事务环不扩改。当前正常祖先整合候选 `8f7870e8` 已实际编译/角标各通过：暂存与应用后两轮full464/63/18/0diag100warn、badge42/0+wiring5/267。仅main非编辑者执行；[当前证据](evidence-heart887-current-20261113/staged-r1/execution.md)分立源码与原文限定核完。局部原输入逐名同正式head，仅有限复用历史行为而未重跑，旧清理BLOCKED不洗；已PR900正常合main `08252357`并关887/原895、正文state回读；第一/第三缺证不补勾。

原受检基线 `2290e8bd`（PR890），隔离候选 `.claude/worktrees/agent-a58c66b70f4241a5b`，交付分支 `fix/weaknet-heart887`。下列74/0、actualGit2290 70/7、full464/0diag100warn与原result只属该轮历史，不是本次组合执行；[原result](evidence-weaknet887-20261113/result.json)原样保。PARTIAL1/3：仅原第二项局部回归和完整编译接受；第一项无条件同txn不重复存取被既有记忆环覆盖反例refuted，不改成环内去重偷勾；第三独立输入绑定仍unverifiable。旧local outer1/resultBLOCKED、Secure System元数据缺失及两generated输入/EXE保，不绕已发生拒绝、不搬移输出或重跑旧2290洗绿。

## 问题和最小实现

只讨论显式开启 `Gameplay/HeartStorageAuthority=true`（默认关闭）、已准入的同会话同楼层请求。原主机 B 槽存入响应丢失，另一槽的较高共享版本先到后，B 的相同 txn 重试回复会被全表版本门吞掉；主机已执行、客机本槽和原生镜像仍旧。不是默认 Steam 可靠通道乱序或永久错误的泛称。

原 full-only 重试方案因迟到 full 回退被反驳；duplicate 提升版本方案因旧回复误清新 pending 被反驳；只匹配 txn 因各客户端 counter 独立被反驳。三方案未写入产品，历史报告保留。

当前六路径产品/测试改动：

- 0x98 single 从14变18字节，末尾原 txn 位于14；host 首次和 `HeartTxnSeen` 仍命中的重发回原 slot+txn，命中分支不重复 Apply、不抬版本；主机本地状态 txn0。既有每槽8项环被后续事务覆盖后，期限内旧请求可再次执行，不承诺所有重复包 once-only，未修该边界。
- 客机四槽各自版本判断，不让另一槽的较高全表版本吞本槽状态。ACK 只清对应槽和字典 txn 的一项，在旧/同版本状态过滤前处理；旧 single 不回退状态。
- 原 value-based pending 完成逻辑和其无用字段删除。full20 不携 ACK，不取消未确认请求；保既有 full 无条件接纳及迟到回退，并对齐四槽版本。未宣称修复该旧回退或整个 Session 生命周期。
- 原 floor/txn reset、0.35秒重试、5秒期限、默认开关、原生消费与主机幂等窗口保持。wire255 保持，兼容版本267、插件0.267.0，未部署。

## 原2290轮实际执行（历史）

原轮编辑者六路径具名暂存并 STOP 后，由 main 非编辑者固定指定 PowerShell7/-NoProfile 执行。已安装 wf-checker 仍强制新增哈希回执，与项目规则冲突而 BLOCKED；原轮不是该 checker 执行，静态核验不代命令。

| 检查 | 实际结果 | 范围 |
|---|---|---|
| 当前完整 HeartStorage+Wire 局部 | compile/run0/0，74/0 | 共同70项+4项槽版本诊断 |
| actualGit2290 原版，同核心夹具 | compile0/run1，70/7 | 恰七指定 TARGET，其余控制继续 |
| 完整产品 | compiler0，464源/63资源/18引用，0错误100警告 | 警告数为 builder 摘要，非逐条审计 |
| 局部外层入口 | exit1，result BLOCKED | 清理消费者元数据未知，不是局部行为失败 |

十个场景使用整份实际业务类：跨槽重试/较低版本补槽、两客机相同 counter、旧 ACK 与新请求、同槽两个待办、旧状态 ACK、full 先到、正常存取和拒绝、期限/开关、wire/回绕、floor 清理。原版七失败都有逐项错误和状态，不能把预期红称产品通过。先 Apply 的高版本不被旧 single 回退；full 原回退用例两侧均保留。

原轮固定命令（P 是指定绝对 PowerShell7，C 为上述旧候选；这些旧输出不得复用）：

```powershell
& $P -NoProfile -NonInteractive -File "$C\tests\test_heart_storage_transaction_temp.ps1" -SourceRoot $C -OutputDirectory "$env:TEMP\etgm-heart887-local-r1" -OriginalRef 2290e8bddcfea29879f15c6f639bd124348b9bb0
# 外层180000ms；每child30000ms。
& $P -NoProfile -NonInteractive -File "$Main\tools\build_review_candidate.ps1" -SourceDirectory "$C\src" -OutputDirectory "$env:TEMP\etgm-heart887-build-r1" -CompileTimeoutSeconds 90
# 外层120000ms。
```

主检查前后暂存候选未变，六路径从同2290基线用 `git diff --cached --binary | git apply --3way` 应用到交付树，应用内容与受检内容相同。这是 main 的 Git 证据，不冒独立代理执行或另一个最新组合重跑。

## 模型与独立核验边界

完整实际 HeartStorage.cs 和 Wire.cs 编译，不提取或复制业务算法。Unity 健康/分配器/地牢、Harmony安装、已准入World队列、显式 unscaledTime、计数地面移除是条件桩。实际原生消费、Pickups/Currency/World 副作用、信封授权、wholeSession、真实UDP/Steam、实机像素未验；不实机、部署、发行或 WINDOW。

独立产品新核8调用支持 slot+txn、按槽状态门、ACK先于过滤、full四槽对齐和原生命周期；无条件“duplicate不重复Apply/抬版本”被既有8项环覆盖反例反驳。只在 `HeartTxnSeen` 命中分支成立，原第一验收不补勾，反例未执行、完整上游来源未扩核。适配新核12调用/4源确认全类业务及七TARGET合同；原文另核74/0、70/7及full，清理BLOCKED不改。原缺实际patch而0源码unverifiable报告保，新增既有patch后核验另记。第三精确输入/运行绑定和现场清理仍main来源、不冒独立命令执行；wholeSession/native仍缺证。请求的模型精确运行ID未可认证。

## 当前组合执行与限定核

当前候选W `agent-ac4906297c4565f2c` STOP十项暂存，full/badge先执行；正常candidate commit `4ae846a5`、application `866c17fd`及normalmerge `8f7870e8`保原PR895祖先。main实际Git核src/tests/tools与受检候选无差异，应用后另各执行full/badge。两个完整编译均464源/63资源/18引用、compiler/outer0、0diag100warn，仅builder摘要；角标两轮compile/test/outer0、42/0、wiring5/0.267.0。独立12调用/6源限定核确认原slot+txn、ACK先于本槽state门、full四槽及下行形状接线；无条件once-only仍refuted。各轮原文另限核，不把static当测试或输入绑定；badge无独立terminal/drained字段，不夸大显式终态证据。

精确命令/退出/raw/来源见[暂存](evidence-heart887-current-20261113/staged-r1/result.json)、[应用](evidence-heart887-current-20261113/staged-r1/application.md)、[当前](evidence-heart887-current-20261113/current-r1/result.json)。外层full180000ms/csc150s、badge120000ms，指定P7/-NoProfile。旧2290局部source/wire/fixture/runner及receipt对正式PR895逐名相同，只main来源；本轮不运行旧入口，74/0、70/7和整体BLOCKED仍原历史限定证据，不当本次局部PASS。

## 清理

- 新两轮full scratch自清；接受后已核绝对路径/owner/祖先叶重解析点/可见活跃消费者/证据依赖，退役staged重复DLL和更旧金币回退，保当前存心/回退死亡统计。角标生成源码/EXE自清，字面归档后仅重复compile/result日志已退役；保result/raw/实际源码和轻量核验。旧2290完整编译清理结果不改。inactive编辑W有tracked local，未force移除；旧拒清输出不动。

- 局部入口发现 `Active process consumer metadata is unknown: PID 336`，独立只读盘点名称为 Secure System，路径/命令行缺失。入口清理 BLOCKED，current-generated 和 original-generated 源码/EXE仍保；不绕已发生拒绝、不搬移生成物、不重跑结束测试，也不改历史结果为通过。
- 当前候选及回退、实际 raw/result 为必要输入/证据。未清理生成物仅因本轮清理阻断保留，不构成永久 pin。正式插件、游戏资源、存档配置、local、.codegraph 与用户三原 WIP 未动，无字节统计。

完整项目弱网审查仍未完成。
