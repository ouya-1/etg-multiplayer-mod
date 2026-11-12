# 子动画当前源码核验

`verify-child826-current-source`独立Opus，7调查calls/5源码，另diff及旧raw，未执行命令。`confirmed`限定4行修复及夹具真实调用结构；当前执行由另核，不是实机结论。

候选`f5f93d5c6a1dc9f50b622dd75eebeb174710f10e`，base PR833 `d8190f56`。主控实际Git交接identity/clean/原PR832三文件一致；diff1–22仅三行pending比较+一行frame复制，无协议改动。

- `src/EtgMultiplayerEnemyChildAnimation.cs:294–315`在构造与TTL赋值前用现IsEnemySampleNewer拒旧/重复，不替换/延寿；记录复制含frame及name完整Array.Copy。Wire83–97每Record自建name[24]，198–204只合法slot0，id级pending不混其他合法slot。
- `src/EtgMultiplayerMod.cs:4122–4125`复用unchecked有符号差规则含uint wrap。TTL26仍6秒；消费321–334先Remove再严格>判断过期；接收275–290/消费326–334保已应用seq拒旧重复，Apply346–347更新；prune489–501/reset506–512未改。Mod2983/3376/5297有消费/清理/reset接线。
- runner24–58从候选抽完整原声明，编完整child/wire产品，非重实现cache/比较。fixture115–141直接Build→Handle→ApplyPending并观察stub Play起点；153–295六组、301–308注册，Unity/tk2d7–69为stub，非实际动画/网络/全插件启动。
- 历史raw2指原acheck-child826 transcript，7是旧worktree正6/314，12是旧508负compile0/test1、6例4FAIL/112checks。frame7actual0与wrap nameLength可观测；普通ordering先停frame8actual0，TTL先停Play frame，不能称独立排序/TTL反证，不能当本候选负控重跑。

未审完整协议常量/真实传输/原生动画/全插件，没新raw缺陷；当前正控编译在本核时尚未有日志，不以此静态结论背书实际执行。旧#196验收不改。
