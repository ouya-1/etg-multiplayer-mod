# #796 回归执行凭证补核

2026-11-12；作者 `verify-796-regression-receipts`，独立只读8调查call用满/0source；main按完成通知转录。此为新的窄证据核，不重审产品、不重跑suite，不倒写第一轮验收3 unverifiable。

本次原验收3 **confirmed**：实际候选完整编译及相关前厅rules/wire/navigation回归原凭证支持通过，compile/test退出分开，未实机/FPS/GC收益。候选HEAD65224d89+四staged377+/6-，patch一致性采用main交接与execution.md7–10，不称verifier执行Git。

- compile-result.json7–14绑定toolHead838/sourceHead652、450源/63PNG/18ref；71–84实际compiler0、0diagnostic、102warning；86–101私有compile清理与非原生边界，不冒838+796组合。
- foyer-tool-stdout.txt1–12与亲读checker原transcript61–63的真实tool_result.stdout一致；原命令明确固定pwsh -NoProfile -NonInteractive -File check-796-direct、CandidateRoot及Suite foyer/timeout120000ms；工具is_error=false、stderr空、未interrupted。六FOYER_NATIVE_EXIT=0、rules60/wire69/nav14及integration PASS确为执行输出，不是预期文本。原foyer-execution.txt1–4只四摘要，未补造EXIT；foyer-result2–9绑定候选652、cleanup COMPLETED、non-native及NOT_RUN_LEGACY_HASH。不补单独数字outerexit或把hook exit当suite exit。
- diagnostics-result.json12/32/36/40 candidate compile0/test0/accepted；876/902/906/910 old compile0/test1/accepted；1844/1864/1868/1872 no-log compile0/test1/accepted；2808suite passed、2835–2836预期失败48/45。亲读三个原raw匹配行：candidate208 SUMMARY207/0；baseline1–207中48具名FAIL且208 SUMMARY207/48；no-log1–207中45具名FAIL且208 SUMMARY207/45。负控不是编译失败假绿。
- execution.md明确main转录、真实命令及120000/180000ms，前置scratch误读发生suite前，不重跑；未实机/部署/FPS/GC。

限制：本次未独立逐名审diagnostics FAIL是否等于expectedFailures白名单，固定baseline625160ae绑定采用main移交/执行记录；checker已验证该名单，不能说本verifier逐名确认。未审102warning原文或外部refs全面行为；静态receipt核不是自己执行测试。正常生成物cleanup字段不证明异常故障注入清理，外层completedrun删除BLOCKED采用main移交，不绕保护。

来源更正：Agent调用请求checker model=sonnet，但原transcript61实际model/requestedModel=`group/codex-2:max`，因此不确认Sonnet实际身份；不改变工具退出证据。独立核验调用请求model=opus，本文只记录请求/角色，不据此额外保证后端型号。历史第一轮unverifiable保，后续证据补足另记。
