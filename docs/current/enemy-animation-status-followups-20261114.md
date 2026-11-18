# 小怪状态后续实现与核验（2026-11-14）

父审查#928，候选台账#942。原实现基线96701a6b；本次从已合944–946的main667053d2正常融合947/952/957/958及其它积压，完整组合状态见[积压台账](issue411-pr-backlog-20261111.md)。本页只记状态三票的当前实现与原失败，不作实机验收。

## #948 稳态颜色与Flash

PR952读CurrentOverrideColor，FlashState以elapsed=-1表示未播放。合并独核发现原候选在绘色后累计旧帧delta，10→30ms与暂停首拍不合原生yield恢复顺序；现首次绘白，后续先累计当前BraveTime.DeltaTime，再判断40ms终点与Lerp。新增变delta/暂停首拍/长首帧与再次触发检查：当前23/0，旧源码配新用例23/5真FAIL。

已实际执行：修前15checks/5FAIL、修后15/0；sequence600/0和9/9变体；完整编译482源/63PNG/18依赖、compiler/runner0、101warnings/0errors。完整执行与清理日志：`C:/Users/admin/AppData/Local/Temp/etgm-enemy948-checker-20261114-20dd149c3e2e4be9b4e19f306894410c/result.log`；build轻量result.json同GUID目录。自有TEMP生成物清完，无清理BLOCKED。

此前独立静态代理因API403终止，旧BLOCKED保。本次新独核已完成：无代码阻断，确认真实三方法切片、稳态读色、游戏时间曲线与pending/首序号/回绕/重复分支。未动态覆盖中途换源色、同帧两次新seq、缺失材质分支；同帧Apply先写稳态/下一Flash Tick恢复曲线是明确帧内边界。独核未重读主仓原生反编译原文，原合同由前次反驳与本轮主控核对。不是实机/像素验收，不追加这些为票面子项。

上段15/0及旧完整编译属于原候选结果，不替代本次修补。组合序号600/0、9/9变异；不补实机勾选。

## #949 Keybullet

PR957淡出直接读取actor.aiAnimator.CurrentClipProgress，body/shadow按同相位写alpha，保各自原alpha、末写比较、外部新值与shadow替换恢复。原修前106/9、补替换影子用例后110/11失败均保；原最终及当前组合各110/0。原完整482源/101警告/0错误仅属原候选；当前完整组合另见积压台账。

原生进度成员在AIAnimator.CurrentClipProgress，而非tk2dSpriteAnimator；主控已核反编译getter直接读spriteAnimator.ClipTimeSeconds/(CurrentClip.frames.Length/fps)，不依赖AIAnimator.enabled。

## #950 快照稳态恢复

PR958已实现Status/Form每1秒重发当前状态，变化仍即时发；保Status60条与Form64条分包，刷新不递增变化序号、不重启闪光。原修前30/11、中间33/13与33/1及三轮编译BLOCKED保；当前组合33/0、8/8变异。旧sequence夹具新增刷新常量/字段，六次变化用例放在0.6秒内，保独立刷新测试及600/0、9/9变异的辨别力。

## 其它已交与缺证

原已合动画PR的真实祖先与行政关闭口径保留。PR947退役及PR956垂直力已纳本次组合，兼容281；零号capture夹具补codec依赖后8/0，原八条归属断言未改。#942的C3Playing/无clip正常触发、音频/Freeze等缺证保留；#963普通枪姿态尚未实现，父#928/#942不因子票合关收口。

## 2026-11-18 碎片清场与 Boss 部件深度候选（父 #928、#332）

`fix/enemy-animation-shards-r2` 基于 `f35a0571`。`ClearEnemies()` 释放 0x1B 的捕获对象、捕获标记、实例归属、旧碎片 ID、发送批和待重放记录。0x1B 与死亡附属物各自的 4096 行 trace 预算在拼串之前检查。`BossChildren` 和 `ReplicaParts` 只在垂直状态发生变化时调用 setter，每拍仍按所属路径应用材质、更新深度。

离线回归覆盖同层迟到与新层复用零号 ID、trace 关闭与最后一行及满额、平放和竖直的稳态与往返切换。碎片 29 项、零号捕获 8 项、头盔 85 项、Boss 子精灵材质 48 项、节段 531 项均通过。完整插件编译 528 源、0 错、103 警告。实机及独立验收待核。

未用WINDOW，不倒填N/T；无实机/部署/发行，原#369/370/371/v7FAIL/#194缺证保。未触local/正式DLL/资源/存档/.codegraph或他人WIP，不承诺后台合并。
