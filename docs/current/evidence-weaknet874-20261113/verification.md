# #874 限定独立核验

## 产品与新局部夹具（原 r2）

`verify-env874-product`：**confirmed，仅限定范围**；12次调查/3个 sourcefiles。亲读产品补丁、新 fixture、runner 与实际 r2 raw/result。

- Alive 的对象级 pending 清理被移除，原非 Alive 清理门、同 revision Broken 特殊路径、HP/replay/revision、精确 txn ACK/Busy/对象 helper 语义保持。
- 新 fixture 使用实际 Capture/Send/Register/State/ACK/Retry/Host admission/drain/apply/publication 与完整产品 ledger。第一 Alive 后第二未准入 txn 保留并重试；30/0 对实际 Git 原版同完整 fixture 的18已执行 checks/3失败。case 在首失败时退出，不误称三项独立缺陷或不同负控夹具。
- native ApplyDamage/绝对 HP回放、Unity/Harmony、SDK、world lookup、选择数据报交付为明确模型边界；没有真实 UDP/完整 World或Session dispatcher。
- 原 fixture 未执行的 Torch/Water kind 声明当时不匹配实际值，未作为该两 kind 的 ABI/行为通过；后来单独修为14/15并重跑最终 local，原 r2结论与限制不改写。
- outer命令、停写与冻结来源为 main `functions.PowerShell(timeout120000)` 实际执行/exit0；verifier 没运行 Git，也没把 sourceHead 基线当暂存 patch身份。后续 Major-only维护不属于新 local输入。

## 旧完整 CLR 夹具、adapter 与执行原文

`verify-env874-legacy-evidence`：**confirmed，仅旧夹具保持、抽取方式与亲读执行记录**；12次Read/5个 sourcefiles，已停止。

亲读 candidate r4 patch、旧 Major/Terminal完整源码、原 Major wrapper、正式收录前的实际 legacy adapter；旧 Main/Check/断言与 Major伤害模型不删不弱化。新增仅未执行 kind声明/throw边界、无 Chest的 GetComponent/Chest边界、EnvironmentId static签名适配。

- 旧 Major原 Main/Check及五参伤害模型保持；实际 `major-r4/major-run.stdout.log` 明示137/0/native=false，`result.json` 含compile/run原 argv、均exit0、30000ms/noTimeout。
- 旧 Terminal原完整测试保持；实际 `legacy-r2/terminal-run.stdout.log` 明示49/0/nativeUnityExecution=false。r2 result保outer1及Major compile1，仅Terminal compile/run0，不报r2整轮通过。
- adapter保留原 Major完整 extractionregion及 Terminal两段连续产品region；Column依赖从现役源码抽取。`Suite`只选执行loop，Major输入和flags不变；生成未选Terminal源不代表重跑Terminal。
- full-r1结构收据明示实际460源/63资源/18引用、compiler0、0错误、100警告、私有生成物已清；不是逐警告审计或运行验收。

**unverifiable/来源限制保留**：该 verifier 预算耗尽时没独立读取最后 postcheck补证；Terminal-r2/full-r1沿用于最终候选的输入未变关系仅 main执行来源。已清的生成 slices未独立逐字再审；没额外读全部 Environment/Columns产品region，唯一 marker由adapter guard与成功执行支持。旧 Major r1/r3完整失败原文不在它本次复核范围，历史真实失败仍完整保留于 result。

## 最终局部与新增输入

最终候选相对 r4仅两处新 fixture kind常量校正与原样收录 legacy adapter。main在STOPWRITES后实际核六项stage/无额外输入，逐patchsection确认产品/newrunner/旧Major/旧Terminal不变；正式adapter文本与已执行版相同。同基线暂存binary patch应用到交付分支后，六个实际文件由main `git diff --no-index`核一致。

`verify-env874-final-local`：**confirmed，仅新增输入关联方法及最终局部原文**；8次调查/2个sourcefiles。依次亲读最终candidate stdout30/0、original stdout18/3及result中的两侧compile0、candidate run0/original run1、30000ms/noTimeout；另读两份compile stdout只有警告。当前worktree正控/实际Git原版同完整fixture和指定失败负控contract由runner支持，original case.result=passed不表示原版行为通过。

该verifier亲读的是最初版check874_final_scope.py的r4 section比较/六项stage冻结/adapter文本一致方法；脚本成功执行/exit0归main实际函数收据，未执行Git。后来显式比对初始/full-r1产品section及r2 Terminal/newrunner的脚本补充与再次exit0只记main执行报告，没有独立再读，不倒填legacy原预算缺证。未重做旧产品/Major/Terminal/full轴，清理仅依据result，不冒独立执行。

所有 Git/输入关联/清理及外层命令是 main执行，不冒独立 checker/verifier。原两独立核的最终关联缺证不因新任务倒填。

## NOTRUN

原 wrapper整体的静态机械门、旧hash、baseline/mutations；真实 SDK/UDP/Steam/原生伤害或VFX/像素、完整 World/Session dispatcher、其它kind真实ABI、WINDOW、部署和发行。静态confirmed不是测试pass，完整编译不是产品或实机终验，#450/#576历史与父#6/#10保持。
