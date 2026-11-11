# #414 私有构建工具收口

2026-11-11。原PR417 `c9be5d38` 的两个文件不原样覆盖：主线当前实现已包含其TEMP独占/SourceDirectory/取消旧哈希门合同，并有后续Probe及helper Target扩展。独立静态核验读取topic→当前实际diff及当前两个文件，确认核心内容已被后续实现包含；没有为了合并旧topic回退现役工具。

## 原票三项

- C1：新鲜TEMP目录容纳响应文件、编译日志、结果和可选DLL；原祖先/重解析点/活跃消费者清理规则保留，未扩写local/正式插件。
- C2：移除输入SHA256、逐字节及tracked前后身份栅，保源码/资源/引用/csc存在性、AST规则、真正子进程退出与产物检查。Git HEAD仅作报告，不是新哈希门。
- C3：本轮相邻静态检查23项、exit0（未调用编译器）；显式不同工作树源码的PlanOnly exit0、435源/63PNG/18引用、ran=false、无DLL。完整编译复用本轮#560独立执行：同外部源码`b60af84c`，435源、compile0/EXITED/drained、0错误/73警告，未重复跑full。

## 候选与来源

当前工具两文件及build_and_run相对`87355688`的Git限定diff为空；Plan执行时工具root为整合树、toolHead `abac71ea`，full工具head `0ab1c484`，都是工具身份，不拿它替代产品sourceHead `b60af84c`。SourceDirectory明确指向Torch独立候选src，而非工具检出的src。独立执行者execute-pr558运行static/Plan及先前full；核验者直接读取新checks/Plan与实际工具diff，full数值采用checker和先前Torch核验交接，不声称再执行。

精确命令/超时/exit及raw日志在`%TEMP%/etgm-triage-20261110/checks-414-r1/`；Plan结果`%TEMP%/etgm414-plan-current-r1/result.json`。full原证据`%TEMP%/etgm-triage-20261110/parallel-560-r1/`及`%TEMP%/etgm-parallel-560-build-r1/result.json`。Plan根只保result，compile scratch已清；full保DLL/result供活跃候选，不动旧拒绝或local。

**当前进度：已勾 3/3（本轮 +3）**。三项仅工具合同接受，旧0/3和BLOCKED历史不改写；关闭原PR417重复入口及#414，不伪造平台merged标志或宣称其原head成为祖先。源码由后续主线实现覆盖，不是本轮再合原topic。未验全部后续helper Target，未实机、部署、发行，未用WINDOW；这不计玩家功能完成率。
