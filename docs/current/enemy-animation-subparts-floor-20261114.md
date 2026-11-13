# #938 子部件楼层状态与合法零号（2026-11-14）

父审查 #928；发现基线 b801cc46，实际隔离实现/执行基线为已接受 b6b1e24c。

## 最小实现

ClearEnemies 换层归零 enemy id，但0xC3 vfx/shadow 与 Toadie 表、水位/队列未清；新层同 id seq1 被旧 seq80/81 拒绝。新增就近 ClearEnemySubPartsState，清六表、待发batch/queued、三工作列表和三计时器，ClearEnemies 在已有子动画清理点只加一行调用。只清引用，不销毁/reparent原生子物体，不清累计诊断。脱离权杖由现役0xCE专线负责；原停采和不拽回规则不动。

AcceptToadieScepterRecord 取消 id<=0 检查，ushort 的0..65535均合法；保 seq0拒绝、旧序号/容量等既有边界。无新guard、协议、Playing 或事件策略。

## 实际证据

- 修前：38 checks / 29 failures，exit1，编译成功；缺 Clear 经反射成为断言失败，不补空实现、不拿编译失败充红。
- 修后：38 checks / 0 failures，exit0；局部修前/修后各15 warnings。真实 Accept/Handle/Clear、wire及序号方法切片，覆盖零号/最大ID/重复旧seq、清表清队列、同id新层seq1、对象标记与计数保留。
- ClearEnemies 调用关联单独标 STATIC，不冒充执行整个换层函数。
- 独立完整私有编译一次：482源码、63PNG、18依赖，compiler/runner0，101 warnings / 0 error diagnostics。
- 独立窄静态核验无阻断；核原生 Toadie 播 scepter_drop 后挂到 SpawnManager.VFX，与清理不占对象所有权合同一致。

独核后仅修注释/测试标签 DeathDrop→0xCE，不改断言或产品逻辑，不重跑已经结束检查；原日志标签保留。

## 边界与清理

边界桩未执行 Unity、原生权杖脱落/0xCE、网络换层或渲染；对象不销毁断言不是原生验收。未用 WINDOW，不倒填 N/T；保 #369/#370/#371及全部旧失败/缺证。不实机、部署或发行。

各自 TEMP 源码/EXE与编译scratch/DLL核绝对路径、祖先重解析点、owner、活跃消费者后清理，无 BLOCKED；保全部失败与修后 result.log、独立编译 result.json。local、正式插件/资源/存档配置/.codegraph和其它会话产物未动。交自有PR，由后续轮按实际主线接纳，不承诺后台合并。
