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

## 最新主线组合

基线`be9410e9`、候选`6932e48c`合#766/#769，保普通币/拾取主线和协议251，不带PARTIAL #751。固定脚本/executable/完整443源编译及baseline来源见[#766组合](heart-coin-conversion-20261111.md#最新主线组合)。独立未编辑Sonnet实际两coin命令各120000ms一次：`tests/test_coin_claim_recovery.ps1 -SourceDirectory <source> -OutputDirectory <TEMP>/etgm-heart-meta-meta-<mode>-r1`；current为candidate/src、before为六源码Git基线目录。current compile0/run0、**COIN-RECOVERY63/0**；before已compile并执行前51PASS，在第52 `far meta auto-collection retires once without team income` FAIL后抛停，后11未跑，且没有before result.json/完整summary。不是编译失败负控、不称63项修前通过。

证据`%TEMP%/etgm-triage-20261110/integrated-heart-meta-r1/{checks.json,meta-current.log,meta-before.log,cleanup.json}`，before目标在外层raw:59；current内结果在`%TEMP%/etgm-heart-meta-meta-current-r1/{result.json,result.log}`，before仅compile/result.log留。主控实际no-index确认Currency仅meta距分流、四依赖无差；来源main，不写verifier亲跑。入口无-Mutations，本轮未重跑旧13变异。fullscratch与8CS/EXE精确清，当前DLL/必要baseline/轻量日志保留，验收后退役源码须重新生成。

独立Opus限定confirmed：meta距分流/前置合法性与cached答复不改、meta不进team收入，以及raw前51PASS/第52FAIL早停、后11未跑。baseline与cleanup只main/执行者交接、未独立盘点或亲跑来源比较；真实Update、重试、四端退币、wallet/flight/transport仍为未验边界。旧cached拒绝不重判、旧checker BLOCKED保留。原3/3（本轮+0），未实机/部署/发行或WINDOW。
