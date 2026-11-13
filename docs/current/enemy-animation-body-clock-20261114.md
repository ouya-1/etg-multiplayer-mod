# #937 根身体播放头与逐实体纠偏（2026-11-14）

父审查 #928；审查发现基线 b801cc46，实际独立实现/执行基线为已接受 b6b1e24c。限定非 Boss 同 clip 纠偏，不改 wire、换 clip Play、Playing/Paused 或 Freeze 协议。

## 最小实现

原 SetFrame 只更新贴图，下一次 Update 从旧 clipTime 回跳；插件级 nudgeAt 让同 Tick 首具抢走其它具预算。时间改放已有 EnemyState，各自初始化 -1000；纠偏复用现有 EnemyChildPlayback.Seek，仅将其 private 改 internal，不套用子动画 Apply 策略。Seek 先写 clipTime 再 SetFrame(false)，保既有 PingPong 方向算法。仍 >6 帧且 >=0.5 秒；Boss 权威贴图及 frame255 保持分支不变。

## 实际执行与独核

- 修前：编译成功，3 cases / 5 checks / 2 FAIL，exit1；失败为播放头未移动、两实体共享门。2 warnings（CS0162/CS0649）。旧失败不重写。
- 修后：4 cases / 9 checks / 0 FAIL，exit0；3 warnings（CS0162/CS0414/CS0649）。原三个用例覆盖 Loop 纠偏后推进、同具限流、同 Tick 两具、六帧不纠、Boss 和255。新增 PingPong 用例仅记修后。
- 独立完整私有编译一次：482源码、63PNG、18依赖，compiler/runner0，101 warnings / 0 error diagnostics；不保 DLL、不部署。
- 独立窄静态核验无阻断：state 归属/初始化、阈值、Boss、换 clip 与无 clip 分支保持；Seek 方法体未改。

## 证据边界

runner 抽真实 body 方法、阈值与 Seek；state/Unity/tk2d 为明确边界桩。state 实际字段归属靠源码核验，不由手写桩证明。Playing/Paused、换 clip 和恰好0.5秒未执行，不声称已覆盖。PingPong 用例只证明该桩的下降方向保持；反编译 Update 分支与桩不同，原生连续续帧未验。不以静态或收到帧值代像素。

仅源码/离线，未用 WINDOW，不倒填 N/T；保 #369/#370/#371、v7 FAIL 与 #194 缺证。不做实机、部署或发行。

## 清理与交付

自有 TEMP 生成源码/EXE和编译scratch/DLL已核绝对路径、祖先重解析点、owner与活跃消费者后清理，无 BLOCKED；保全部红/绿 result.log 及私有编译 result.json。local、游戏资源、正式插件、存档配置、.codegraph和其它会话产物未动。提交/PR为本候选，合入由后续轮接纳，不保证后台合并。
