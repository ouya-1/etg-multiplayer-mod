# Hero r1 四处失败独立核

2026-11-13，独立Opus只读归因核，12次调查调用/6文件；未执行、未改文件。候选W实际路径及fd7/MERGE97678由主控交接，不借主检出代W。

- **confirmed（原文）**：Hero compile0/test1，1434Check/4失败，四次是robot×falling组合相同 `owner recovery reaches Alive` 断言。
- **confirmed（差异）**：fixture `RestoreCoopPlayerNative` 不清 `IsGhost`，真实Lifecycle恢复会清；最后断言通过vitals往返，runner没有切完整 `TickCoopLifecycle`。
- **unverifiable（不能报告）**：上述差异就是四FAIL唯一原因、或这是S1产品回归。该首核未读Vitals flags完整链，不能据fixture差异直接归因，旧FAILED不改。

另一个独立窄followup只核实际flags链：Hero stub是否留下IsGhost→TickPlayerVitals bit1仍1→专用恢复终结分支不达。它不是重启旧预算任务，不让首核继续扩读或跑测试。修法仍待该静态结果与新实际执行，不把建议当通过。
