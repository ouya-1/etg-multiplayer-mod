# 公共接纳兼容版本

## 基线与范围

关联#790，基线PR789 `1cc2c899`。当前进度：已勾 **3/3（本轮+3）**，仅本票离线范围已核，尚未实机或部署。原#564融合仍PARTIAL，不能借本票关枪魂或改其旧验收。

独立静态确认现役`WireProtocol.Revision`及内包revision都是byte255，不能直接写256；Steam metadata有已有int字段，但公共IP hello没有独立构建兼容整数。不是所有设计都不可行，也不采用回卷、混用255或全内包扩宽。

本候选保内包wire byte255和既有布局；单一接纳真源`CompatibilityRevision=256`，插件0.256.0。hello从60到64B，后缀60为int；assignment从48到52B，后缀48为int。host原版本入口一次判线号/尺寸/兼容号，旧形状到原明确拒绝；client既有完整包入口判assignment兼容后才分配。Steam已有发布、匹配、目录筛选int字段改读同一真源。原内容门、角色/席位、绑定、前厅、CLI、FE/D9手表和D8特效不改。

## 检查计划与证据边界

- 完整产品编译、真实产品hello构造块/host到内容门prefix与assignment构造、真实新旧完整包hello section/TeamEntryWire切片，正负控必须编译成功后正常汇总。
- hello切片不执行数据库/传输/readiness或真实席位副作用；只确认版本边界是否到达内容/身份入口。assignment codec不代原生房间加载。
- 受影响TeamEntryWire、版本真源、Steam metadata/恢复兼容分列；旧hash回执入口退役身份检查，不新增hash或使用旧BLOCKED路径。
- 磁盘RecoveryState使用现有format/journal版本，与线byte无别名；本票不扩存档格式。Reconnect握手在已接纳session内仍byte255；不新增内包层层兼容门。

## 新候选有限验收

`8558adb5`新轮七命令各一次、首尾同提交/净树：完整448源/63PNG/18引用compile0、73警告；接纳正30/0、两负各30/3（compile0/runtime1、同30CHECK及唯一SUMMARY，准确三失败）；目录52项、诊断12项、版本真源10项成立。完整/接纳三raw与JSON独立核完；目录52仅汇总，独立Steam控制流及诊断链/12原输出分别核完。真实SDK发布/接纳、服务取回/上传、Unity/完整原生席位副作用不在此验收。

TeamEntry69/0与角标42/0复用r1成功输入，实际对应源/fixture/runner相对r2空diff，未冒r2重跑；Steam相位另新候选10/0与负2正常检出。原r1FAILED/BLOCKED保，原broader verifier零读UNVERIFIABLE保；补全绝对路径/真实diff后，独立IP窄核三源确认host版本判先于内容/身份/slot、client完整包入口先于绑定/赋槽，不扩为完整peer运行。tests静态独立数30非恒真判据，正项仅唯一name与计数、非完整name白名单；原始证据另外逐行核。同号内包只在已接纳session使用，恢复磁盘格式未变。

主控盘点新三接纳/目录/诊断只轻量日志结果，无生成CS/EXE或reparse；保当前协议DLL与CLI即时回退。旧失败不改写、旧拒绝/local不动，异常清理未做fault injection。原检查脚本参数/日志在会话轻量记录，真实服务未触网。源码应用后须核与受检输入一致；此处验收仍不表示已部署。

## 首轮真实结果与修补待验

`88b30b7c`首轮完整448源/63PNG/18引用编译0错73警告、角标42/0、TeamEntry69/0、opcode190可达成功；整体FAILED。接纳三套因PowerShell只读Host变量名冲突BLOCKED，零编译/零行为，外部launcher0不能当通过；revision-sync10项仅V8两旧150文案失败。两工具缺口独立核后改变量名/透传退出及兼容文案，保原失败。

另独立核确认新诊断ID256与仍255的载荷/取回上限不一致；本候选窄改载荷protocol和取回解析为同一int兼容范围，保原schema/内容校验/裸ID。新诊断切片只自产JSON/gzip解码与ID语法，不触真实取回上传。新修补未检查通过前仍0/3，不借原编译代修改后源码。

编辑阶段未实机。目标入口新输出事前独占，结束按来源、owner、reparse和消费者核清scratch；保当前候选/回退与轻量结果。未用WINDOW，未部署发行，旧失败/清理拒绝不改写。
