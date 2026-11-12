# 地面基线接纳候选

关联[#853](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/853)。已测基线 `0cfc4810`，产品仅把 Begin 的过旧 cut 比较从最高零散 `goopCutApplied` 改为连续 `appliedGoopOpPrefix`；不改 Goop发送、#851尾补暂拒、#852失败安装释放、协议或当前主线其它能力。尚未提交PR，当前 **PARTIAL1/3（本轮+1）**：只第1条固定cut/跨帧live/admission正负控接受；第2条完整补偿/饱和洞及第3条全部成员提取独立覆盖缺证不勾。

## 修复与执行边界

host Prepare固定N，Encode跨帧期间actual TickGoop/Build可先发N+1，客机存在holes但Apply新创建地面升最高M；N<M不是快照已经过旧。新的比较允许P≤N<M，仍保N<P、旧baselineId、同idshape与已安装cut保护。安装Sweep会删新地面，不能只接纳Begin便称成功。

主non-editor固定P7在编辑者STOP和所有必需输入暂存后执行；既有checker哈希规则冲突保持BLOCKED，不改代理定义或权限，不冒独立checker执行。

|检查|实际结果|不能外推|
|---|---|---|
|完整产品编译|461源/63PNG/18引用，compiler0/0error/100warnings|不是运行、逐警告审计或Steam验收|
|首local提取|GoopJournalCapacity2匹配，编译/运行NOTRUN|BLOCKED历史保|
|Admission修后r2|current compile/run0；actualGit原版compile0/run1指定旧gate TARGET|仅Mark元数据+安装边界，不是live收发|
|旧完整S3 current/原baseline|均compile0/run1、67checks/2同名HARNESS_FAIL|两FAIL未修或洗绿；不能称旧S3全通过|
|首完整LiveTail范围|普通链与controls通过，手工highercut研究控FAIL；总failed|手工前请求21合法来源缺证，独立overallunverifiable|
|普通LiveTail单范围|current compile/run0；同完整新fixture actualGit原版compile0/run1指定TARGET；outer0|明示无已有highercutslot假设，研究控NOTRUN，原wholeFAIL不改|

## 普通链做了什么

实际Prepare/分步Encode固定N20，Encode未完时actualTick/Build发id21；客户端真实HandleOps/Apply执行模型AddCell，P0/M21/20holes。Begin20接纳后actualInstall/Sweep保两snapshotcells、清之前收到的21地面；Publish清窗口后P/M20、holes0。实际TickRepair在WouldBlock保pending，下一0.5s节拍Sent请求cut20；host实际Handler/slot/Start/Build/Resend发回同id21。client回放恢复occupancy3/P21/holes0，实际ReplayAge计算进入模型age边界，life8.5；重复不再native模型写入也不刷新寿命。旧cut/id/shape/installed/重复/饱和holes控保持。

captured-record直接batch/journal是明确输入；捕获hooks和GoopAppend未执行。AddCell/age/maps/clock/catalog/WorldSDK接纳/排队是模型，不是Unity地形、真实网络或像素证据。整个Session、evicted/settled-marker地形、Steam/异地四人仍未验。没有改产品添加理论cache/guard/failclosed。

## 旧失败与独立核

S3 P301/R1旧断言要求拒绝安装后保持Installing/旧ID，与#852现有Abandon teardown相冲突；限定独立静态核确认这个冲突，不等于整体产品正确。另独立4Read亲读原/current同两namedFAIL67/2与原模式实际Git读取/完整fixture入口方法；执行输入绑定保main来源，没有逐源身份/哈希核验。

highercase手工BuildRequest21不能从当时P0/20holes的客户端cut0推出：busy时只baseline/definitions，补齐洞P21又会拒Begin20。独立12call/3source overallunverifiable，条件max合并失尾逻辑confirmed而非合法可达缺陷；保完整case和原red，普通模式仅Main选择，不删函数断言。未据此新Issue或加产品防御。

普通raw核亲读current/original/result及compilerstdout，限定confirmed正负契约。source11calls/4source确认具体id21/位置与门限保护；import10calls/3source确认Prepare/Encode/Finalize/Begin/Install/Commit/Sweep完整提取，Publish和其它Goop成员正文未全读，整体仍unverifiable。没有补造check数，ids21/21的语义由source具体断言而非字符串推定。outer命令和Git候选保持main执行来源；没有补身份哈希工程或把静态当运行。

## 输入、清理与交付

四个具名暂存文件：产品Baseline、一份AdmissionFixture、一份LiveTailFixture、一个显式TEMP runner。新mode范围分别记录；默认S3 failed与完整highercasefailed保持。每轮生成source/exe/私有DLL立即由入口按absolute/owner/reparse/活跃消费者核后清；raw/result作为当前最小证据保留。含trackedlocal工作树不强移除，local只走现役prune，不触正式插件/资源/存档/.codegraph/他人WIP。

尚未实机、部署、发行或使用WINDOW。基线不同于最新S4/S5组合，未来合入须核最新实际候选，不借本轮结果自动覆盖新main；父#9不随子范围自动关闭，整个弱网审查尚未完成。
