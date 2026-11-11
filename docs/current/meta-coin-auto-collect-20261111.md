# 霸权币远距领取

2026-11-11，refs #769，基线5679a338。

原生霸权币支持玩家离房自动领取，客机本地已记meta收益/销毁，主机却按普通币4单位半径拒绝其撤除请求；已记拒绝的同ID重发无法自行变为接受。主机另行拾取、退役或换层仍可清币，所以不是无条件永久残留。

修复只让`coin.isMeta`跳过普通coin接触距离；valid/terminal、槽/namespace、同楼层、倒地及去重顺序均不改。meta仍仅撤实体不进team账本。旧cached拒绝不被本修复改判，运行新候选的新claim避免首次错误拒绝。

## 证据

独立静态核验确认原缺陷和最终最小修复。主会话执行（非独立checker），指定PS7 -NoProfile、每条120000ms：

- `tests/test_coin_claim_recovery.ps1 -OutputDirectory <TEMP>/etgm-coin-review-1aec/meta-r1/current`：63/0，新增远meta、重复、楼层/倒地、普通远币拒绝。
- 同脚本`-SourceDirectory <main>/src`输出`.../before`：相关5源与5679a338差异为空；编译0，第52项far meta明确失败即抛出，后续未跑。不是完整63项结果。
- `tools/build_review_candidate.ps1 -SourceDirectory <候选>/src -OutputDirectory .../full -CompileTimeoutSeconds 120`：442源、0错误、73警告。

回归提取真实claim handler、income、结果记录等；AcceptCoinPacket/transport/flight/wallet为桩，不验证participant接包、原生Update、meta重试驱动、四端撤币或持久化。当前runner移除哈希结果，增加SourceDirectory及独占TEMP输出；合并时与PR753输出参数改动保留并集。

独立执行角色因wf-checker旧强制哈希要求与本轮禁止冲突仍BLOCKED。未实机、未部署、未发行；未用WINDOW。
