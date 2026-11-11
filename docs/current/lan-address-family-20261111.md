# LAN 地址族边界（#771）

## 2026-11-11 当前组合（待验）

基线接受PR780 `625160ae`、协议253，正常合原PR779 `62162940`。保已合#754 bool选择器/入口拒绝及个人菜单/Boss复活，产品只有parser地址族与错误提示两处语句；无新UDP/Steam或版本改动。当前编译/地址族和LAN入口组合检查未执行，原下文442源/60/0/UDP5/0仅旧候选来源，不冒新通过。修前从本轮接受main导出三源，用同一个现fixture；旧v1失败/已结束输出不改写。当前进度：已勾3/3（本轮+0）；实机未验、未合PR/部署/发行，未用WINDOW。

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
