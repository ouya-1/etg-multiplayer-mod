# Goop删除重放次序

2026-11-12，refs #848。基线 `c53ab50d`，候选在隔离worktree；最新主线整合另核。限定丢失较早创建、较新删除先到，仍有有效生命/定义/manager的接收顺序；不声称所有删除错误。

## 当前接收

已通过PR861合入main并关闭#848/旧855，保3/3(+0)、实机未验；#860残差另票0/3未实现/未执行，不借本票通过，不关父#9。

2026-11-12，当前进度：已勾 3/3（本轮 +0）。基线已接受PR854/main `2c5e744a`；原PR855正常融合为`cf5d999e`，产品/测试同原交付，文档冲突保已合历史。非编辑当前执行各一次：完整458源/63资源/18引用/compiler0/0diag/100warnings（builder摘要），窄模式compile0/run0/110Check0FAIL，38条局部warning，两个child/outer0、无超时，前后HEAD相同/status为空。源码与实际原文接受门分别独立限定confirmed；归档误读缺字段已直接反驳并撤回、未改日志/重跑。当前[结果](evidence-weaknet848-20261112/current-r1/result.json)、[原文核](evidence-weaknet848-20261112/current-r1/verification.md)。原负110/24及旧checker BLOCKED保，不重复旧基线。只删除4/12/14依赖门；Add3是repair1/2完成后到达，**未覆盖Add3先于repair交错**，独立静态核确认条件调用残差并登记[#860](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/860) 0/3(+0)，未执行交错CLR/实机，自动baseline最终补偿缺证；原限定fix未被反驳，不能从110/0推广。原默认断言未运行，native/Installing/tail/cut未验；未实机/部署/发行/WINDOW，不关父#9，不改#254旧验收。

## 修改范围

`ApplyGoopOp` 将 RemoveCircle(4)、RemoveCell(12)、ForceClearCell(14) 纳入已有旧holes/snapshot/安装phase依赖门。原 transform 5–10 的门不变；Circle/Ring/Line/Rect/AddCell 的实时新地面例外保留，IgniteCell(13)旧行为不改。没有新增墓碑、协议、ACK、helper或罕见防御。

原实现可执行 Remove2 → Add1，再将 Remove2 判重，prefix已收敛但地面留下；修复先等待，再按 Add1 → Remove2 执行。更晚的合法 Add3 仍可创建。用户提供的反编译 `DeadlyDeadlyGoopManager` 删除只移除占据集合、不留永久禁Add墓碑，是条件源码参考，不是本轮shipping IL/真实画面验收。

## 实际检查

编辑者只实现、语法解析和暂存。独立wf-checker因强制新输入哈希与仓库取消哈希规则冲突，**BLOCKED，零命令/零测试**，没有修改该代理配置。主编排不是编辑者，冻结三个暂存文件后各执行一次；前后HEAD/暂存范围相同，无其他unstaged/untracked。

- 正控：实际产品成员提取，compile0/run0/outer0，110检查、0失败。
- 正负两侧均38个局部编译warning，原文随轻量证据保留，不视为产品错误。
- 修前负控：同候选fixture/runner、Git基线七源，compile0/run1/outer1，110检查、24失败。每种删除8个相关断言失败，不是24个独立缺陷。
- 三种删除逐项核原id/Eternal、早到未标记、修复Add→Remove、prefix/holes/repair、重复不重建、新Add、顺序正控、过期sentinel、phase/snapshot/loading/definition/manager/adapter/fault。新地面0–3/11仍越无关洞，transform5–10顺序保留。
- 完整产品：458源、63PNG、18引用，compiler0/0诊断、100warnings。toolHead `1ba7082e`，sourceHead `c53ab50d`。完整compiler原文/展开response已入口清理，仅结构结果，不冒称逐警告审计。
- 外层每命令120000ms，局部child30000ms，完整编译90秒。精确命令、所有局部stdout/stderr、成员源span及结果在[轻量证据](evidence-weaknet848-20261112/result.json)。

负控来源由 `prepare_baseline848.py` 使用 `git show c53ab50d:src/*` 复制。窄runner的baseline字段取SourceRoot父目录的Git HEAD，嵌套副本会显示当时主HEAD `1ba7082e`，**该字段不证明复制源版本**；原JSON保持，来源按生成脚本与实际命令，不新增哈希回执。

独立Opus核验（12调用）亲读补丁、真实录制/Build/Handle/Apply/Mark/Settle主链、Wire、fixture、两份run原文和三份结果JSON，限定confirmed。NativeAdapter wrappers和局部compile stdout/stderr未独立亲读；完整compiler原文不可用。负控复制脚本与同基线应用/文件一致核对由main实际执行提供，不冒称verifier亲核。最新main组合须另核。

## 保留边界

NativeAdapter反射调用、录制/BuildOps/Handle/Apply/Mark/Settle是真实切片；格子存储、原生入口、catalog/transport是显式桩，不能替代Unity/native效果。只运行 `--remove-order` 窄模式。旧GoopOperationTests默认断言（含饱和gap旧期望）原样保留、**未运行未改判**；不触旧hash fence入口。

本票不修baseline-tail暂拒(#851)、Installing拒绝自busy(#852)、max/prefix cut接纳（另票）。不做Steam/公网/像素/实机发生率、部署发行或WINDOW。小怪/Boss及父#9验收不因子票合入自动完成。

每轮生成C#/exe与完整DLL/scratch在进程终态、owner/reparse检查后自清；保必要负控输入、活跃候选和轻量原文，接受后退役无消费者副本。含历史tracked local的worktree暂保，不force清理，不触正式插件/游戏资源/存档配置/.codegraph；不统计回收字节。
