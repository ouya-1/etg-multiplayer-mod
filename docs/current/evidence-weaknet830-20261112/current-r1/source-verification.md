# 元货币当前源码核验

`verify-meta830-current-source`独立Opus，限定`confirmed`（静态）；11调查调用/5源码，无shell/执行、不审当前执行日志。候选C Git `a1f4f155977ee7de243634bc43e12ccfd62708fd`，PR842/main正常融合原PR838；冻结/clean/关系由main交接，diff为主控meta830-current.diff，非verifier自行Git。

- Currency:892–906缓存命中先重放原result，仅Accepted/CommitSeq=0/记录CoinId已terminal调用原HostAnnounceCoinRemoval(previous.CoinId)，随后return；不进GrantTeamIncome/FinishCoin/原生拾取。请求另coin不会替换记录CoinId。普通非零commit、Rejected/RejectedGone/Duplicate/Unknown不满足新谓词；产品仅4行（含两行注释），无协议/字段改动。
- Currency:1014–1033首次meta receipt在Finish前登记，:1227–1234以新revision标Collected。:279–298重播已有remove或取terminal RevisionOf建包/登记，不用旧receipt revision。Income:642–699只读保留记录、IsTerminal为非Grounded，主机first terminal wins。Currency:2091–2124客机remove安装Expired终态，不声称双端状态字节同为Collected；:2182–2194实际清世界表/索引并Destroy，:2663–2703 pending在记录消失/terminal后停止。
- Income:881–905与CoinBaselineTransfer:25–70表明cut可回收记录；限定缓存及terminal仍保留的重放路径，不承诺跨compaction/namespace或无请求旁观端自行恢复。
- runner:24–45抽真实claim/result/GrantTeamIncome/Finish、native meta入口、removal/destroy/完整TickCurrency；:25–27/:80编完整Income/Protocol/ReliableStream，输入声明不代表真实传输驱动。fixture:210–300/:384–385两case；:240–267丢全部remove和8轮真实tick同claim上行，超过2.4s并清host resend后，104s恢复重试再交remove。:275–299核当前revision/拒旧receipt/清pending/observer fake Destroy及索引/finishes1与无新增收入/Apply，不用baseline。
- fixture:303–379保拒绝/gone/普通Accepted/源Duplicate/conflicting meta/无terminal控制，:405–412保Unknown disposition。:122–126 bypass namespace/stamp；:146–172传输/钱包/flight/native为stub；:220–222明确native collection已发生是边界假设，不是实机授予证据。

当前执行由独立结果核负责；旧checker BLOCKED及修前第25项FAIL早停、未跑完整101保持历史。未Unity/Harmony/真实网络/钱包/画面/实机/部署/发行/WINDOW，不外推整体正确性。
