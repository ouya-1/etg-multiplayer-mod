# 播放游标当前源码核验

`verify-playout841-current-source`独立Opus：限定`confirmed`（静态游标语义/admitted-pose seam），9调查调用/6源码，无shell/执行日志。候选C Git `1cfb714b49b8a240beb2138ef7d0ed1ee7f1e0a2`、PR846融合原845；冻结/clean及Git/PR关系来自main交接，diff为playout841-current.diff，读的是C非主检出。

- Playout:30–48/:82–88首次Started查询直接取target、允许负值；后续仅target>renderTime更新，等价max(previous,target)，目标更早hold、追上resume；未Started直接返回不seed，Reset清hasRenderTime/renderTime。diff仅字段/Reset/RenderTime及两新测试，Observe/History/Session/Mod/Protocol没有修改。
- runner:77–106列完整Playout/SampleHistory/Protocol/ReliableStream、按Session实际起止marker抽Feed原文。Session:510–541/:588–630真实准入后history.Add→Feed→Observe→PlayoutHistory.Add链，与fixture:36–60新pose路径对应，只有Peer/Vector3壳，非手抄Observe或Feed。
- fixture:112–164 EXACT/WRAP无需private-field pin；自然seed offset40ms/delay65ms，同frame两合法递增pose中间不Query，delay65→74→83.3ms、目标早>1.5ms，核hold、extrap→interp匀速x与下一frame追上。:167–208三seed长burst，:211–237未started诊断/负首time/Reset低钟；:240–252调用原PlayoutTests.Main，原test:107–205保28个Check。
- Mod:5405–5443显示端实际从此clock源时刻采样同一shown身体/动画，played用插值位置。循环Query数不是独立场景/缺陷数。

新增history仍可改变同源时刻任意轨迹插值位置，不能概括为完全无位置回拉；未无限会话、非finite或本地clock倒流。未真实Pump/SDK/Harmony/Unity/像素/部署/WINDOW。当前执行由另结果核负责，不把静态confirmed当compile/test通过。
