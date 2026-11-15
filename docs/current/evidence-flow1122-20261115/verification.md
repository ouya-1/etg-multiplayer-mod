# #1122：Blank重复请求ACK状态映射

基线`c7903dc5`，产品`0ae2e2b1`，PR1123。主审实现，Parfit隔离编写测试，Noether执行初轮、Wegener最终组合编译及1110组合，Pascal独立静核。3/3仅源码/离线，未实机、部署、发行，未用WINDOW。

## 根因和修改

#1110修正真实IsClient/第二peer/适配器host夹具后出现19/2业务失败：请求域正常保留，但幸存请求重投回执编号不符。TxnState Accepted2/Executed4/Aborted5与协议ACK Accepted1/Executed2/Rejected0不同。重复分支现显式映射Accepted或Executing到1、Executed到2，其余到Rejected/Stale。不会重新排队或执行，不代表增加主机伤害/扣费。原r2真实19/2保留。

## 实际验证

| 检查 | 结果 |
|---|---|
| ACK producer→16字节→consumer，`a22d99f3` | 11/0 |
| 恢复旧直传状态负控 | 11项中七个具名业务FAIL，无执行异常 |
| 原caller/lifecycle限定回归 | 97/0；只纠正三处wire ACK期待，保内部状态断言 |
| 旧caller直传负控 | 三个具名业务FAIL |
| full-r1，`a22d99f3` | 505源码/0错误/103警告 |
| full-r2，`b205e681`，含Ox与相机 | 508源码/0错误/103警告 |
| full-r3，`749f7cf9`，再合链电PR1125 | 509源码/0错误/103警告，编译/工具0，DELETED |
| #1110组合`d1b5225e` | 19/0，组合完整508源码/0错误/103警告；修复原幸存请求ACK反例 |

原生queued来自真实接纳、executed来自完整tick/Commit、aborted来自真实2.5秒过期。Executing通过真实receiver API设置，只验证映射分支，不声称真实Blank执行器产生该状态。负控要求编译成功且命中具体业务失败，不能用编译错误或任意非零退出替代。

Pascal核最终`b205e681`：七个测试文件和ACK/可靠流抽取链相比初验未改；后合1119只改传输准入及其测试，不改本票执行链。原生清弹、伤害/声音、传输/envelope、预算调度为明确端点替身，真实consumer重试/截止执行。详细边界见`tests/BlankDuplicateAckScope.md`，不是整个历史245项套通过。

本轮TEMP输出只保JSON/轻量日志，生成源码和二进制已按路径、重解析、归属、进程核验清理；full为DELETED。原失败和五项旧completion合成FAIL不改写，安装271/发行284保持。
