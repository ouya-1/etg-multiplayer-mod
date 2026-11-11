# LAN 地址族边界（#771）

## 2026-11-12 当前组合

基线接受PR780 `625160ae`、协议253，正常合原PR779 `62162940`，产品候选`4cd0f1ea`；只生成导入修复`30e2c7e6`及两旧错误期望更新`3b192be6`。保已合#754 bool选择器/入口拒绝、个人菜单/Boss复活；parser地址族与错误提示之外产品不变，无新UDP/Steam或版本改动。

- r1独立full446源/63PNG/18refs编译0、73警告；地址族current60/0、no-family60/12、当前修前60/12，三组编译0/正运行0/负运行1，负集合仅family0–5 parse/entry。修前从接受main `625160ae`导出三源，同现fixture，main实际全文比较仅两产品hunks/Steam源不变。旧peer442源/UDP5/0不冒本组合新检查。
- r1关联entry生成源码缺`System.Net.Sockets`，CS0103/编译1、正负runtime未跑；整体failed保。独立核后只补导入。r2编译0但250/9，全部旧“Invalid host address”精确期望不符新IPv4提示，两负控未执行；旧失败保。独立核9例只旧文案后，仅两调用双语expected更新，保精确相等/状态/调用顺序，不补造新增中文拒绝覆盖（该9例为英文）。
- r3入口正250/0、去join250/40、去host250/64，各编译0/正运行0/负运行1，正常汇总/目标FAIL，无UNEXPECTED。成功编译为空输出、未创建compile.log；结果compile0及完成runtime保留，不交不存在日志。r1至r3 src/tools/build与familyfixture/runner空diff由main和独立执行者确认，完整编译/地址族只r1来源复用，不称r3重跑、不洗旧r1/r2。

独立有限静态核parser/拒绝顺序/Steam分类及#754bool消费；另独立原始回执核family三组与entry三组、候选/复用输入。身份/修前三源全文来源依main/checker交接，非verifier执行Git。主证据在TEMP `etgm-triage-20261110/integrated-771-r1/r2/r3`，现C `build/lan-address-family-integration-r1`与`lan-connection-entry-family-integration-r3`。r3执行者核owner/consumer0/generated0，scratch精确退役、仅轻量日志/result；故障注入未做、verifier未独立盘面，不称所有异常已验。原旧v1失败/已结束输出和local不处理。

当前进度：已勾3/3（本轮+0）；源码合入后按用户规则关功能票，实机未验，不把行政关闭当额外验收。未游戏/Steam/socket/Unity、部署或发行，未用WINDOW。

## 修复范围

基线 main `d960feb3`。IP 加入解析只接受 `AddressFamily.InterNetwork`，提示 IPv4 或 IPv4:端口、不支持 IPv6。失败在选择传输、分配句柄、恢复准备及清表之前返回。SteamID 独立分流、UDP 实现及协议未改；不扩双栈。

本分支不包含 #754 的产品补丁；#754 后由 PR775 合入，两个修改位于不同语句。测试抽取真实 void/bool 选择器，兼容其新声明。

## 独立执行与静态核验

| 检查 | 实际结果 |
|---|---|
| 最终真实产品切片 | 60 项、0 失败，exit 0 |
| 去地址族限制负控 / 修前对照 | 各 60 项、12 个 family-only 失败，exit 1；编译均 exit 0 |
| 完整产品编译 | 442 源、63 PNG、18 引用；73 warning、0 error，exit 0 |
| 完整 UDP 源码真实 CLR 环回 | 5 项、0 失败，exit 0 |
| 独立 Opus 静态核验 | parser、入口顺序、Steam 分流及切片接受条件 confirmed；清理逻辑另行限定核验 |

`tests/test_lan_address_family.ps1` 使用 Roslyn 抽取真实 parser、client entry、UDP selector、Steam classifier；句柄、配置、清理和恢复等依赖为 stub。命令为 PS7 `-NoProfile -File tests/test_lan_address_family.ps1 -SourceRoot <候选> -BaselineSourceRoot <d960feb3修前树> -Out <新build直接子目录>`。负控仅修改临时切片，不改候选。

完整编译使用 `build_review_candidate.ps1 -SourceDirectory <候选>/src -RetainCandidate`，实际工具提交 `0f31a4ff`，源码 `d960feb3` 加本票补丁。之后仅 runner 修改，产品/UDP 输入不变，未重复已结束的完整编译和环回检查。

## 真实失败与清理

首轮 runner **failed**：候选 60/0、去限制负控 12 失败，但修前对照有 26 失败。单次诊断记录显示兼容文案参数被拆为 22 个字符，旧文案与预期相同。改为 `[string[]]$testArgs` 后，新轮修前只剩预期的 12 项地址族失败，原失败记录保留。独立核验确认诊断现象，不把诊断日志单独视为完整首轮因果证明。

最终 runner 创建输出前核祖先重解析点；记录新输出目录所有者。删除前核所有本轮生成 leaf 的直属目录、类型、重解析点与所有者，并检查 CIM 进程可执行路径/命令行消费者；全部核完才删除。异常保留 suiteStatus，清理 blocked 不报告通过。最终实际清理 completed，移除六个生成源码/exe，保留轻量日志与结果。未做重解析点、所有者或活消费者故障注入，不称全部异常分支已测。

## 边界

原始轻量执行结果见 `evidence-lan771-20261111/`。编辑、固定命令执行和静态核验分离；未实机、未部署、未发行、未用 WINDOW。通过不代表 Unity UI、实际 Steam、多机 LAN 或四人验收。
