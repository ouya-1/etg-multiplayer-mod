# 弱网元货币终态补发（#830）

日期：2026-11-12。基线 `5fe4cdd1`；关联 #10/#769，后者的距离豁免已合入，不重写旧验收。本轮只处理原生 meta claim 已接受、撤除重播窗口全丢失后的恢复。

## 当前接收

2026-11-12，当前进度：已勾 3/3（本轮 +0）。基线已接受PR842/main `b4272f92`，正常融合原PR838；只旧PROJECT_STATUS冲突保现行，不覆盖已接受源码。当前只接收缓存Accepted/CommitSeq=0且终态仍在的同claim撤除补偿，保普通币grant/终态语义；旁观端仅在补发实际交付时恢复。受检`a1f4f155`当前独立完整458源编译compiler0/0diag/100warnings（builder摘要），coin101/0，26warning（1CS0414/25CS0649），两child/outer0、无超时，各一次；源码范围及[当前执行原文](evidence-weaknet830-20261112/current-r1/verification.md)分别限定独立confirmed。真实claim/tick/remove与Income域参与，namespace/stamp/传输/钱包/flight为stub；native领取已发生是边界假设。修前早停和原checker BLOCKED均保历史。未实机/部署/发行/WINDOW，已PR844合入并关#830/原838，不关#10、不重写#769。当前重复compile/result日志、误多建的本轮临时归档副本及旧#828 DLL已核归属/无消费者后退役，保当前#830/回退#829和Git完整原文；local/旧拒绝不动。

## 修复

`HandleCoinClaim` 命中缓存后，只有 Accepted、CommitSeq=0 且缓存 CoinId 仍为终态，才调用已有 `HostAnnounceCoinRemoval`。使用缓存 CoinId 和终态账本当前 revision，不拿完成前 receipt revision 撤除，不重领、不创建收入、不新增协议或延长所有窗口。

普通金币 Accepted 的 CommitSeq 非零，仍走 grant 路径；不能泛化为所有终态都发送 remove，否则会干扰普通币 Collected/Expired 语义。拒绝、未知、冲突请求及无终态控制组保持原意。

## 实际检查

三条命令由 main（非编辑者）逐条执行一次，外层超时各 120000ms。委派 checker 因旧固定内容哈希要求冲突 BLOCKED，零执行；保留该结果，不记成 checker 通过。命令、输入路径、退出码和原始日志见 [轻量结果](evidence-weaknet830-20261112/result.json)。

- 候选真实 claim/tick/remove 提取源码编译与执行通过：101 PASS、0 FAIL，命令 exit 0。
- 同测试、修前五个产品源：编译通过，24 PASS 后第25项 `meta lost-window: current authoritative removal published` FAIL，异常停止，命令 exit 1；后续用例未执行，没有完整 result.json，不把它写成101项失败。
- blackout 同时丢全部下行 remove 和八次真实同 claim 上行重试，跨越2.4秒窗口；恢复后交付同 claim 重试，再交付新 remove，核当前 revision、拒旧 revision、副本销毁、pending 清零、无新收入。不是只丢下行且上行持续抵达的实验。
- 全产品编译：457源、63资源、18引用，compiler exit 0、0错误、100警告；生成DLL与scratch已清理。编译器诊断原文被现役 runner 清理，保留聚合结果，不声称审阅过 warning 原文。
- 独立 Opus verifier 亲读冻结补丁、实际源码/测试和红绿 raw，确认限定修复；另读全编译 runner JSON 确认 passed 证据，执行来源仍为 main。

## 边界与清理

须 claim 缓存/终态仍存在、claimant 仍 pending，且恢复重试和 remove 后续成功交付。不保证 claimant 已停重试后、单独丢包的旁观者自行恢复。

传输、包准入、钱包/native flight 是边界桩；没有 Unity/Harmony、真实 Steam、四端或像素实机验收，未部署发行，未用 WINDOW。101断言不是功能完成率。

测试生成C#/EXE和完整编译DLL/scratch已按所属 runner 清理；保留当前候选、修前必要输入及轻量证据等待PR整合。交付/editor worktree含历史 tracked `local/`，退役必须遵守 prune入口，尚未删除；未触碰正式插件、资源、存档、配置或.codegraph。最新main组合由合并会话另核，不把旧基线通过当组合通过。
