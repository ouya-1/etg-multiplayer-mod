# PR715 整合与积压收尾

## 当前结果

- 基线 `b7632247`，整合 PR [#715](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/715)，合并提交 `accddd9b`。
- 2026-11-11 实时 API：开放 Issue **179**、PR **100**；起始为179/134。关闭PR不等于产品验收率上升。
- 已关闭13个head原已在main的PR：#627 #632 #633 #635 #636 #641 #644 #645 #648 #649 #652 #657 #659。Gitea为closed、merged=false；实际提交已在main，不伪造平台merge标记。
- PR715保留20个原分支提交：#416 #422 #428 #439 #445 #455 #463 #489 #702 #523 #549 #578 #586 #589 #594 #602 #606 #656 #675 #691。原PR现已关闭并说明经715整合，分支保留。
- PR #600作为已撤回产品补丁的纠错报告行政关闭，未合入；Issue #598仍open、0/3。原先“保持open”是历史处置，本轮明确更改行政状态，不当验收。
- 20张关联产品Issue和#598的正文及短评论已回写、回读，本轮均+0；未关闭产品Issue。#485/#673分别区分历史文字验收2/4、1/4与当前实际空框0/4，不替补勾选、不撤回历史结论。#473空框属于历史代码块，先前矛盾推断已反驳，票面不改。

## 执行证据与限制

此前主代理在专用整合树执行，不属于独立checker证据：

- `build_and_run.ps1 -BuildOnly`：exit=0、0错误、73警告，`BUILD-OK NOT-DEPLOYED`。最后产品编译对应`83bbcba8`，其后至合并提交没有产品源码变化，只有测试/文档调整；未另跑原生。
- 固定PS7、`-NoProfile -NonInteractive`成对脚本：以`b7632247`为baseline，92个相关PowerShell入口结果为47两侧通过、12候选新增通过、32两侧失败、1候选新增编译失败（ArcProjectile测试桩缺失）。**这轮本身不是全绿。**
- 后续`3e372e5a`补ArcProjectile桩，单跑`test_projectile_creation.ps1 -Out <fresh build child>`：exit=0、36检查、0失败。没有因此把整套92项重写成全部通过；32项baseline失败仍在。
- 先前两项测试对齐：恢复切片补当前CaptureRecoveryChallengeMode依赖；结算去除固定151协议号条件但保留布局检查。对应70/39个离线检查通过。
- Python静态入口：召唤3、钥匙3（条件字符串对齐后）、个人选枪7、挑战揭示6、Coolness源码合同通过。RemoteShoot补当前Summon/Keybullet桩后10项通过。挑战神龛33项通过，缺hook负控29失败是预期拒绝，原生IL只读12项通过。假目标/源码检查不能替代真实游戏。
- Cecil只读原版程序集：GetFleePoint有3处BraveBehaviour.specRigidbody getter；房间奖励两处GetStatValue前紧邻ldc.i4.4；两个迭代器Register/Clear分别2/2与1/1。这是匹配点检查，不是原生Harmony运行验收。
- 四组独立静态核验给出了限定confirmed、refuted与unverifiable，**不是全量通过**：迭代器与部分IL疑问后由主代理只读补查；群组g4对Reconnect hunk的原概括被反驳（实际是readiness临时剥离/恢复原生输入锁）。Arc完整退休路径、更多运行期副作用等未全证。

### 独立执行检查：旧BLOCKED保留，后续限定检查完成

最初wf-checker因developer层定义强制哈希/manifest，与项目规则冲突，仅只读脚本，**没有执行命令**。此旧BLOCKED不改写，没有改代理配置或补造通过。

随后由独立通用代理只承担执行，使用主控固定`check_715.ps1`，实际文档tip `b0778c6a`，产品/测试与PR715合并提交相同。15条命令各一次，整体exit1：编译及恢复70/结算39/弹丸创建36/静态接线/RemoteShoot10/只读IL通过；Arc退休编译CS0101（两个同名ArcProjectile桩）；神龛因TEMP必须直接子目录而未运行；全树diff包含两文档更新，不是产品源码差异。日志在`build/pr715-independent-check/`，原`checks.json`含脚本固定的产品提交，实际doc-tip另由`candidate.log`标明。

确认重复桩后，`243bf932`仅把通用Arc空桩移到完整夹具文件末尾，避开退休测试的共享前缀切片，不改产品或断言。执行方在此commit各重跑一次：Arc退休7/0、弹丸创建36/0、scorch AST7/0、神龛改正确直接TEMP子目录后33/0、缺hook负控29项预期失败、原生IL12/0，四条exit均0。旧失败及参数阻塞保留；新结果写`*-r2.log`，不把原15项结果改成全绿，未重跑92项全套。scorch仅AST、神龛仅假目标真实Harmony；均不是游戏实机验收。

### 仓库安全检查

最初推送仅检查部分新提交和最终树，未完整覆盖引入历史。2026-11-11通过现役`tools/gitea_sync.py.check_tree`补查`b7632247..accddd9b`全部48提交，全部通过。明确记为**合并后审计**，不伪称当时已逐提交预检。后续待推提交必须在推送前逐一检查。

## 未合候选与下一步

PR #538 #552 #571 #582 #597 #678曾在整合试验中导致旧离线夹具编译/源码断言失败，已从最终候选排除；这不等于已经证明产品有缺陷。不得原样重复整批试验，下一轮定位兼容依赖并修复对应夹具。

PR #666 #669 #684 #687 #696 #704 #708单独对旧main无冲突，但与同批候选修改同文件发生冲突；继续按语义逐项整合，不能按mergeable标记一键吞并。其余叠放链与协议变更先核真实依赖，不按标题重复协议号直接判运行缺陷。

## 清理与保留

- `etgm-integ-1110`保留作当前合法候选/文档交付树；`etgm-base-1110`的baseline提交仍可由Git取得。
- 两树337个本轮build子项已核绝对路径、无重解析/消费者、无tracked build后删除；保当前DLL与独立检查/Arc修补的最小日志。后续检查新生成物另按真实依赖收尾。TEMP删除此前收到保护拒绝，本轮不换工具重试该范围。
- 两树local含本轮生成物和历史tracked输入，只能走`tools/prune_local.ps1`；该入口仍需已取消的SHA参数，清理记BLOCKED，不通过删除整个worktree绕过。
- 因误解会话Goal而创建的干净`etgm-goal-1111`已核无变更/消费者后移除；没有修改NEXT_GOAL.md。
- 主检出的原有`native-summary.json`改动及历史untracked不属于本批，不提交、不覆盖。主检出仍落后remote；不得声称所有本地工作树已同步。

未启动游戏、未正式部署、未发行；未用WINDOW，不登记或倒填N/T。
