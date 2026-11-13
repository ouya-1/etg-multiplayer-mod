# 当前产品限定核

refs #906，候选c2d0d6e9/W已停写并固定。独立Opus静态核只支持此顺序claim：Capture.cs625–650先owner/PrimaryPlayer/client slot/gunId资格，638 CaptureOrigin，然后641 lookup/645create；418/420、427/429、435/438传同Origin，Publish441–479无重采。Origin837–855通过1085–1097先清旧tenure再lookup，所以此顺序冷路径不再先建再清自己。

saved stop519–527保原Current资格及清saved，再refresh/recheck，失效走原fallback，稳定scope保记录枪。无新产品finding；未核Compilation/native/allSession或整体899/898/268正确。未变文件scope来自main真实Git差异/status/commit命令，不是verifier执行。首轮无diff时change范围unverifiable的请求与后续main实际补diff分开，不新增哈希manifest门。

夹具及raw由另两独立scope，结论与限制见verification.md；本项静态不当测试pass或全输入binding。原设计refuted、强化首枪必无声claim缺证均保。
