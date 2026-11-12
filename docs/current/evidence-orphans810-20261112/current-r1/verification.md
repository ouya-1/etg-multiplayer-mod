# 当前执行结果独立核

受检 `c1b95b1565105eccdc233f293d28c3df005a81c6`，基线 `bb55d57016445c9664b322f9eebe5152d6a941af`。执行者 execute-orphans810-current，命令由主控固定，实际调用/退出见 result.json；独立STATIC核不执行任何命令。候选Git、执行后clean与总wrapper outer0仅主控/checker来源。

## 原始结果核：部分确认

verify-orphans810-current-evidence 用满12只读调用，完整claim为 **unverifiable**，不能写成全部源码契约已独立审核。

已逐行亲读三个207 CHECK及各第208行唯一SUMMARY，名称/顺序一致：current207/0、baseline207/48、no-log207/45，失败名与checks.json的failures/expectedFailures一致，无状态断言FAIL。三compile0、test0/1/1保留；负例exit1没有被改成0。

亲读诊断外层launch_diagnostics810_current.ps1:3–7，依实际result.status/cleanup后explicit exit0；总check_orphans810_current.ps1:31–33另核suite、3 runs、compile0、accepted及207检查。亲读foyer.log:1–11六EXIT0、规则60/wire69/导航14及接线标记；foyer-launch.ps1:21–37只取原heartbeat前缀、重绑定路径并插退出标记，保原LASTEXITCODE throw。FOYER_NATIVE_EXIT不是Unity运行；native=false、heartbeat=NOT_RUN_LEGACY_HASH。完整编译回执toolHead/sourceHead均c1b、455源/63资源/18引用、compiler0/diagnostics0/**100警告**。

唯一未核项当时为原tests/test_foyer_lobby_diagnostics.ps1的解析/负控接受分支；宽搜索截断且额度耗尽。以下窄核另补该缺证，不重跑命令/不重读产品删除，上一partial保留。

## 原runner接受条件窄补核

verify-orphans810-diagnostic-contract直接读原runner与current result，限定confirmed：runner59–118预登记207身份顺序及baseline48/no-log45；198/212/222–230要求compile0、匹配CHECK完整207且顺序/失败名单相符，正例exit0、负例exit1及一个正确格式SUMMARY/计数吻合；234–240未接收/缺run/异常不能suite passed，268–278清理阻断降status/exit1。三run实际compile0/test0-1-1/accepted和固定失败名单保留。原始日志完整性来自前一核，不冒本次又读raw；执行与Git身份仍是checker/主控来源。

其“对任意错误输出全面拒绝”的宽claim **refuted**：216–225只统计符合正则的CHECK/SUMMARY，额外SUMMARY|206|0会被忽略。verify-orphans810-parser-boundary独立1Read/1source反驳后确认此构造反例成立。只是已有解析器通用边界，不是本票85行删除产生的缺陷；本轮三raw已被前一核逐行读成207正确CHECK+唯一SUMMARY，未出现该额外行，所以不据构造反例推翻实际结果，也不加原票之外的guard/验收。后一个核未亲读raw或Git，不声称其独立重认执行通过。

## 合成结论

当前源码删除与保留接口、实际编译/前厅/三诊断raw、原runner对这三份正常输出的接受条件分别得到限定独立核验。不能称整个runner任意异常输出健壮性、全部旧功能或总体产品正确性通过。当前执行passed；静态多份证据按各自范围合成，原partial/refuted边界不洗绿。

清理仅runner/checker回执，不是独立物理删除证明。未Unity/EtG/LAN/Steam/Wwise、heartbeat旧尾、WINDOW、部署或发行；原诊断outer1历史不改写。
