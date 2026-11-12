# 当前首层准入结果核验

候选 `2d0dec8133a74f35754d7f3f878b0097a0220993`，基线 PR822 `1f8f0f15e9d583c24ba67e47937daaca63bfcaef`。执行者 `execute-firstload815-current-r1`，独立静态核验者 `verify-firstload815-current-evidence`：**confirmed，仅当前执行证据与接受契约**。8次只读调查、4个源码/脚本，另读本目录 result/raw；没有执行 shell、编译、测试或文件系统清理。

- result.json 7–28、97–128、136–170、221–259、468–506：两个child exit0；完整455源/63资源/18引用，compiler ran/waited/drained、EXITED、exit0、diagnostics0、warnings100。current compile/run 0/0、fixed-old 0/1，均complete、未timeout；确切参数/PID见715–823。
- raw.json 22/42：亲读两套各41个按序ROW与唯一对应SUMMARY，current 41 PASS/0 FAIL，fixed-old 37 PASS/4 FAIL。四失败为 NewUdpBeforeActualFloorReject、NewUdpWaitingReadyReject、FirstLoadConnectedUnassignedReject、FirstLoadKnownUnassignedIdentityReject；实际细节为两次 `C participant unexpectedly allocated`，以及 connected/known 的 `slot expected=0 actual=2`。
- raw.json 12/32：当前25条CS0649，旧25条CS0649及1条CS0414；中文乱码原样保，四stderr为空。完整产品100 warning/0 diagnostic来源为构建入口记录，verifier未独立重数完整编译器流。
- `tests/test_first_load_admission.ps1:145–162,253–274`约束数量、唯一名称、顺序、对应summary、完整过程、编译0、current0且无FAIL、old1且精确四名FAIL；315–321清理异常会将outer设7。本轮raw满足这些条件，不主张对任意畸形stdout全面拒绝。
- 同runner193–252：真实AST声明来自当前候选，旧对照仅替换固定 `bb55d570` 的 HandleParticipantHello，两组其余输入相同，并非完整旧产品。Transport/LobbyRules为真实文件。
- `tools/build_review_candidate.ps1:483–535,638–642`检查编译终态、输出读完、未超时、exit0及产物存在。主控固定 `check_firstload815_current.ps1:6,11–14,18–43`固定候选及两child命令，180000/120000ms上限，outer0正确接纳负对照run1，不是所有运行全绿。
- `tests/FirstLoadAdmissionTests.cs:5–7,23–62,144–208`执行具名断言，失败后继续完成，Main有失败返回1；phase/Unity/Steam/发送等是stub。

冻结、前后HEAD/clean及局部输入空diff来自主控与执行者交接，verifier未运行Git；raw由主控原样复制，无重跑。清理只采用runner/checker来源，未独立盘点。原r1/r2/r3不改写；未验证整体产品正确性、真实传输/GameplayBegin、完整握手、发生率或任意未Begun后层可达性。无本范围阻塞，无WINDOW；未实机、部署或发行。
