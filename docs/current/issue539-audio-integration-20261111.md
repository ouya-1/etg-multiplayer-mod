# #539 冻结死亡音频整合

基线`09e75662`，原PR540 `69c7282e`，实际候选`e8b21238`。保三处修复：真实Freeze死亡闭包传原敌人/site3；捕获时已致死的具名记录保留终态；客机在PrimaryPlayer原发射器播放，End仍清自有proxy。保魅惑与增援接线，协议236不变，无新报文字段/声长/延时或永活租约。

合并时EnemyDatabase与FreezeEffect模型各自保留，PrimaryPlayer桩改强类型；保main单时钟alias与既有LogBoth，去掉incoming重复桩和同刻冗余赋值。未改原冻结/伤害/ForceDeath/Destroy/晶体流程。

## 实际检查

独立执行在clean `e8b21238`，前后HEAD不变、暂存/工作树/未跟踪为空。C=`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-integ-1110`，TEMP=`C:/Users/17559/AppData/Local/Temp`。指定PowerShell 7、`-NoProfile -NonInteractive -WorkingDirectory C`；两命令各一次、timeout均180000ms、顶层exit均0、无超时。

1. `tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory C/src -OutputDirectory TEMP/etgm-539-build-20261111-r1 -CompileTimeoutSeconds 120`：424源/63资源/18引用，0错误73警告，完整产品编译。
2. `tests/test_freeze_death_audio_runtime.ps1 -SourceDirectory C/src`：正向和三负控、旧/新Cecil均实际执行。输出`TEMP/etgm-539-freeze-482ce803f214415ebe41edd383a651db`，status=passed、fatalError=null。

| 变体 | compile / run | checks / failures / skipped | blocked / uncovered / unexpected |
|---|---|---|---|
| 当前正向 | 0 / 0 | 406 / 0 / 0 | 0 / 0 / 0 |
| drop-freeze-source | 0 / 1 | 11 / 8 / 395 | 0 / 0 / 0 |
| drop-terminal-at-capture | 0 / 1 | 11 / 6 / 395 | 0 / 0 / 0 |
| drop-persistent-emitter | 0 / 1 | 11 / 1 / 395 | 0 / 0 / 0 |

负控全部失败名由执行方读取，均为普通assertion而非编译/运行异常。省略共同`freeze-death-`前缀：
- source：closure-posts-once-from-player-and-preserves-death、signature-keeps-actor-without-force-death-or-destroy、terminal-survives-actor-and-reaches-frame、live-capture-keeps-original-scope-and-leases、terminal-lease-fence、terminal-floor-fence、site3-playback-uses-primary-player-and-owns-proxy-end、transpiler-synthesizes-actor-site3-stack。
- terminal：上述closure、signature、terminal-survives、terminal-lease、terminal-floor、site3-playback六项。
- emitter：仅site3-playback（源断言299）。

runner仅要求对应泛前缀至少一个普通断言失败，匹配数1/3/1；不冒称预登记精确失败集门。本轮额外逐名归因并核各组blocked/uncovered均0。旧Cecil4sites/0失败、新Cecil5/0/closureIl45，均compile/run0；检查真实闭包名/原声/玩家发射器/ForceDeath与Destroy顺序及候选安装/签名形状。

## 独立核验与边界

两份独立静态核验确认限定源码机制及测试设计，未确认本范围必须修复项；执行证据由独立执行方实读后交接，主控另读result计数。不是整体无缺陷证明。真实Harmony作用于手写FreezeDeathClosure，八份音频产品源在假Unity边界运行；真实游戏闭包只读Cecil，未实际安装或执行。没有单独的真实API运行阶段，真实引用类型绑定来自完整产品编译。406/0是本次结果，不沿用原389/0；增援模型返回普通路径，不据此补验实际红圈音画相位。

#539保持**当前进度：已勾 3/5（本轮 +0）**；合入后按用户要求关闭直接功能票。保[原专题](issue539-freeze-death-audio-20261107.md)的诊断BLOCKED、两次旧离线失败与R1/R2未验；旧17信号入口未改未重跑。本轮未实机/听感/PCM/真实网络，未用WINDOW，N/T不适用；未部署发行。

原主日志`C/build/issue539-{build,runtime}-r1.log`及输出根各compile/run日志、result保留。runtime入口已清私有compile树，清理结果removed=true；完整候选暂留作当前输入。未触碰local、旧拒绝根、正式插件/资源/存档配置或他人WIP。
