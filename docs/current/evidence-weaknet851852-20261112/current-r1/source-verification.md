# 当前两Goop静态核验

候选761a777bbcea7d6732ddc2d6c56669f2563817ec，基线已接受PR871/mainf10f0212；两名独立wf-verifier/Opus只读核，未Git/编译/执行，身份/freeze为main来源。当前执行原文另核，不以静态代运行。

## #851

verify-goop851-current-source限定confirmed，10调查calls/5源+diff（含一次无效Grep）。仅normal-return边、原完整fixture新实例路径及current-only adapter。

Goop2892–2907发布cut清holes/snapshot并arm；2995–3023入口/0.5秒门保；3145–3171到达normal时非Sent/BufferConsumed保pending，accepted且holes0才清reason。definition2726–2731仍按attempt消费，perID3150–3156/busy3028–3055/escalation3060–3141未改。World527–540/583–587及Mod8118–8236真实封装/准入与返回值保。

TailTests115–123新实例首次signature changed=true，161–190限定一次WouldBlock→1.499不发→1.5仍normal Sent消费；192–211为BufferConsumed/其它单边拒绝及准入。id0/Idle在83–86/144–154为seed，不是native完成。不能推出任意Publish/fresh旧signature下一tick必normal或接受必静默，旧NoProgressLimit2不改。

控制区runner1–22显式Output/freshTEMP/原前缀/当前fixture；84–145原fields/members/4完整输入/flags保，Get-Field返回组声明；70child30000、111current-only、154–158仅正退出判定；171–203其它consumer/owner/reparse仍保，187–192只排自身PID；209–213 originalRef=null/baselineExecuted=false。原else不可达，不借旧negative。

字段RAW独立verify-goop851-field-closure-claim以3calls/3文件refuted：Goop2814 NeedEpisodes带Asks；2828 SigLowest带Expected；2825 StallEvents带AskMax/AskCapped/Waits；2826 Escalations带BaselineAckWhileBusy。不是缺字段，不改声明，不作为编译通过。

## #852

verify-goop852-current-source限定confirmed，12调查calls；5源出现（4深入+Wire定位）、diff。Baseline2942–2983原ClaimInstalled判拒、统计/Refused/Idle、Abandon/Request后return，不进2987–3023成功Applied/Verified/Cut/Release；1491–1519 Abandon不ReleaseClaim，1699–1780接纳Begin后才ReleaseClaim；2326–2348实际释放claim，456–477原coverage/2%删除cap保。Goop2734–2774原busy/节流与2842–2851/2951–2956原Request保，851只normal返回，不越busy/escalation。

RefusedTests46–48保原void并增加同名Sent返回SDK桩，两者只sent.Add，不是真hostdelivery；84–105仅seed到Report、其它native阶段throw；116–254全部38Check（含六次循环）保，255明确fullfloor/native/host NOTRUN。控制区runner相对原244行保members/fields/4完整inputs/utf8flags/child30000及cleanup，仅显式Output/fixture/current判定、originalnull/falsebaseline、consumer自PID排除。

前置闭包独立核8calls/8文件confirmed：原852fixture没851新TrySendWorldPacketToPeer，4完整编译输入也无该Plugin成员但SendResult已存在；只补SDK边界两行。此为静态闭包维护，不是已发生compile失败或native成功。

两源核execution均unverifiable，未读当前raw；完整换层dispatcher/真实SDK/原生覆盖/Steam/像素/WINDOW/部署发行未验。原1/3和2/3，补勾仅按新执行证据决定，不行政洗3/3。重复同cut signature范围RAW另独立核，不借原22通过。