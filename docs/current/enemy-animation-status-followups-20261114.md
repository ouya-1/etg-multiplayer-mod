# 小怪状态后续实现与核验（2026-11-14）

父审查#928；三票均从实际停止点继续。固定实现基线96701a6b，不把主区移动源码或本地中间态当accepted；主线现有944–946已合，947融合按实际回读另记。

## #948 稳态颜色与Flash：独核已补齐，待提交PR

本树src/EtgMultiplayerEnemyStatus.cs已读CurrentOverrideColor；FlashState.until改elapsed=-1inactive，新seq=0，Tick先Lerp白→稳态再加BraveTime.DeltaTime。tests/EnemyStatusSequenceTests.cs仅期待改elapsed；新增EnemyStatusColorTests.cs/test_enemy_status_color.ps1。原sender/Form未改。

已实际执行：修前15checks/5FAIL、修后15/0；sequence600/0和9/9变体；完整编译482源/63PNG/18依赖、compiler/runner0、101warnings/0errors。完整执行与清理日志：`C:/Users/admin/AppData/Local/Temp/etgm-enemy948-checker-20261114-20dd149c3e2e4be9b4e19f306894410c/result.log`；build轻量result.json同GUID目录。自有TEMP生成物清完，无清理BLOCKED。

此前独立静态代理因API403终止，旧BLOCKED保。本次新独核已完成：无代码阻断，确认真实三方法切片、稳态读色、游戏时间曲线与pending/首序号/回绕/重复分支。未动态覆盖中途换源色、同帧两次新seq、缺失材质分支；同帧Apply先写稳态/下一Flash Tick恢复曲线是明确帧内边界。独核未重读主仓原生反编译原文，原合同由前次反驳与本轮主控核对。不是实机/像素验收，不追加这些为票面子项。

本次旧修前/修后/序号/full不重跑，产品未因独核改变。

## #949 Keybullet：完成中间实现，待真实修前/修后

本次主控从产品中间态继续：淡出在Apply中直接读取actor.aiAnimator.CurrentClipProgress，移除无用elapsed计时，body/shadow都按同一progress写alpha；保留各自原alpha、末写比较，退出/黑化不覆盖外部新alpha。既有材质/高度/phantom/对象回收及状态机/权威移除不变。当前待执行已准备的修前/修后与独立核验，没有编译/测试通过结论。

原生进度成员在AIAnimator.CurrentClipProgress，而非tk2dSpriteAnimator；主控已核反编译getter直接读spriteAnimator.ClipTimeSeconds/(CurrentClip.frames.Length/fps)，不依赖AIAnimator.enabled。

## #950 快照稳态恢复：草稿固定修前入口核验中

保树 `.claude/worktrees/agent-a613fef087481ac9b`；产品Status/Form与旧sequence未改，仅EnemySnapshotRefreshTests.cs/test_enemy_snapshot_refresh.ps1草稿。入口尚未验证，不报ready；before/after/compile/mutation/独核均未运行。

后续先核入口，再就近实现普通固定刷新clock，变更即时/稳态间隔重发（计划1秒），保cap60/低延迟State/序号和真实changes计数；不用可靠旁路或新pending。Form实体前丢包由后续刷新恢复。与#948组合时sequence期待elapsed，不恢复until旧字段。

## 其它已交与缺证

PR932/933/936/943/944/945/946的原真实heads已核为origin/main祖先，部分平台merged=false行政关闭不能误报平台merge。PR947退役已提交并独核/回归/full完成，最后回读仍open未合，交主线会话实际接纳。所有对应功能票真实离线勾选保、实机未验。#940垂直force/boost合同静态成立但资源/兼容缺证；#942 C3Playing/无clip普通正常触发缺证，Once/Single/换clip/0xCE可反驳泛称，不加入理论停播guard。

未用WINDOW，不倒填N/T；无实机/部署/发行，原#369/370/371/v7FAIL/#194缺证保。未触local/正式DLL/资源/存档/.codegraph或他人WIP，不承诺后台合并。
