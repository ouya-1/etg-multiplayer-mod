# #370：合法零号头盔捕获的限定源码检查点

## PR407 实际接纳与存储收尾

- [PR407](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/407) 已正常合入 main `cab499bca7c6e57fab5465579381589c3a93c2d1`，source `63bda7c449125a3c086658f0658bf2ee8907a85f`，八路径 tree `bc4dae0135bab0548780f02841e6732ff998c443`；[收尾评论10709](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370#issuecomment-10709) 已逐字回读，Issue 正文/清单/open 未改。
- 提交、唯一待推安全、普通 ref 推送、PR 创建后目标/正文回读、合并前八路径/单提交/当前正文检查及正常 merge 实际完成。接受后另一 checker 实际核 **3,580 tracked 磁盘/index、八路径及全部冻结输入前后同**，实际 merge 安全 exit0，原回执 `8e245a63dfac2d432cbcfc9807e6a5513b9414c1f46117281ef72d687af41bb7`；本地 HEAD/origin/Gitea main 一致。创建后的双 repo 核对不冒 POST 前完整守卫，原统一“创建/合并同门”表述的 refuted 保留。
- 接纳后两个生成切片与 r1 旧候选 DLL **4,730,323→0B** 已退役，计划 `724fa2d2bad572a1e334bb82a723027b070ce8fe5a8628ec97f5a152c928c239`、原结果 `4509333bf6ba9588e33a96bb56a8e83fce9d7055fc9bee92ee39b2dae6372d02`；与此前三范围合回收 **5,005,011B**。原命令/exit/raw logs/失败与轻量输入身份、当前源码/准确修前源保留，当前 r2 编译 DLL 4,723,200B 暂作必要候选输入，未来原生仍须重新绑定，不能直接当 loaded 证明。旧生成切片/r1 DLL 的逐字回放退役，不重跑引用已删输入的旧 once。
- 两 editor 工作树分别 115,204,817B/115,205,774B，合 230,410,591B；各含 385 份 tracked local、19,336,936B，**目录删除 BLOCKED/回收0**，不借 worktree remove 绕 local 规则。checker 额外用户级 receipts 五文件 15,039B 位于 checked workspace 外，清理 BLOCKED；未声称全清。匹配活跃消费者 0 不等独立用途确认或删除授权。
- 首个接纳后 CheckOnly 因 OrderedDictionary 属性求和为空在删除 intent 前退出，修正显式取值后新 CheckOnly 通过才单次执行；没有把失败记为删除成功。收尾评论脚本首次 SyntaxError 在 Python 解析期退出、未发生 POST，修正续行括号后才发布一次10709；两个过程失败保留。
- 原分类调用来源已取转录20/22行、`call_00_WqOI9oZDUhdOvO6iC0J84965`，原命令父层显式回显 EXITCODE=0，并由子 pwsh 末尾 exit LASTEXITCODE 透传 Python；harness 数字 exit 字段缺失保 null，不借 hook exit0。来源提取者13/4超预算、accepted checker多Read/额外副本及错取顶层 deliverables 得0如实保留；实际原入口已读全字节，不冒第二次八路径独立复算。
- 下文与 JSON 的旧发布待同步/null 字段保原成文时刻；此节追加真实接纳结果，不把后来身份回填成此前就成功。本节自身中文收尾提交/PR身份在后续 Issue 同步评论另记，不预填。**没有新实机/像素或整票验收，#370仍open，旧五勾选与原failed/partial不变。**

## 范围与当前身份

- 关联 [#370](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370)，范围及两轮结果已分别在 [评论10703](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370#issuecomment-10703)、[评论10704](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370#issuecomment-10704) 发布并逐字回读。Issue 正文、旧五项勾选及 open 状态未改。
- 本轮基线为 PR406 后 main/origin `a7da2f87e300d218bd202995ab67dcf1a3c7cc1f`。新会话仍须 fetch 并读取实时 Gitea 与 origin/main，不以这个固定身份替代当前接续点。
- 旧正文以 `07d2030d` 说 HelmetController 零实现，不能代表当前代码：现有 0xD3 已有钩子、头盔捕获和客机重放。本轮不重做通道或撤销旧正常非零头盔的有限证据。
- 唯一产品行为变化为 `CaptureHelmetDrop` 的 `id <= 0` 改成 `id < 0`，附解释注释。线上敌人 0..65535 合法；真实 `EnemyIdForActor` 按 actor 引用查表，未找到才返回 -1。另一 `EndDebrisCapture` guard、ShardFx、0xD3/0x1B、prefix、原生调用、位置回退和 Record 字段未改。

## 确认的源码缺陷及回归边界

独立反驳核验确认：主机已开启捕获钩子、这具敌人登记在 `enemyStates[0]`，且原生 OnPreDeath 到达、非坠落、有效 actor/gameObject/helmetEffect/索引时，旧 guard 把合法 0 早退，本次 Record/tx/计数缺失。这是条件性源码缺陷；没有本轮新实机首具 wire0 戴盔样本。

新增 `tests/EnemyHelmetCaptureTests.cs` 与 `tests/test_enemy_helmet_capture.ps1`。runner 从产品原文切出完整 `CaptureHelmetDrop`、`HelmetIndexFor`、`EnemyIdForActor`，保唯一签名、完整结尾、花括号和调用形状检查；实际编译真实 wire 与分配器。测试里的 `CaptureDeathDrop` 只观测 Record，不模拟 Unity 生成、发送或客机重放。

回归覆盖分配器首编号 0、表内 0/1/65535、负数/65536、未登记、缺 actor/gameObject、坠落、缺 effect、索引不匹配，以及 kind/index/nameHash/force/spawn/height/spin/frame 与本机调用前后时标。时间断言使用 unchecked uint 差值窗口，不用绝对阈值；不是原生跨端时标同步认证。测试中的协议常量只满足编译形状；协议兼容另由既有真实 wire suite 检查。

## 两轮原执行与新分类，失败不回写

输出根为 `build/issue370-helmet-current-20261101`，每条命令各一次、timeout 120000ms，源码编辑和执行者分离。

### r1：交付测试脚本失败

- 三路径 tree `5fca23e19c5422895be6a5324e3538f2caf75503`，原 binary patch `0723bef45bd330688affb9ed5beb013f2bec5b49051ad8257cd60b791186db5b`。
- 六门实际 exit **1/1/0/0/0/0**，整体 **failed**，原回执 `f8f2d780336fdafd91099530fcb0059a5a5a788f43592e7568d5aecdfce8a729`。
- 两切片 suite 在日志格式化处中断，未编译、未运行断言，修前 exit1 是无效红控。独立核验确认 Count+1 未整体括号导致 `-f` 参数缺失；另确认测试 WireProtocol 桩缺 Magic 的静态编译形状，但 r1 没有实际进入 C# 编译，不能写成已发生编译错误。
- r1 编辑调用超预算 20/16 保留。checker 的“suite 目录不存在”观察已纠正：目录已创建但为空，不改变原失败。

### r2：真实源方法的绿控、修前断言红控

- 新三路径 tree `3318571ae0c6114390d74298211648245026cf3a`，原 binary patch `d07a8d76dcfbe3caf99c880f4163b23e5795ce1293845e68e7a9ef187911d259`，manifest `e50e6fad3c1a4f9cefcf2b858303cb065c6c74d5d61116411cf98000888029c2`。
- 产品源 `46,589B / 5f70ad9673e9f86e4246ee9cf844ab77c5d4a8f8c24f72327e1a26d4e16eab8a`；测试 `19,580B / b89da6cf15c7365dc450916b243065b2029185f88521c820fa6d85ae3b3e9a46`；runner `9,530B / 00b4775eb57facd6d1b6fb5db0941462ac9557cf5d68d15fb6b747b72ba0eb43`。
- 六门实际 exit **0/1/0/0/0/0**。候选切片 compile0/run0、46 checks/0 failures；同一新 suite 仅换准确修前源 `25d952aebbf60e09fdf55f4a24057cde5020d63cc1564d5ddea9a940af5d93e1` 后 compile0/run1、32 checks/3 failures，恰 `id0-captured-once`、`fields-captured-once`、`no-rigidbody-captured-once`，没有异常、时间或其它 FAIL。检查数差 14 来自三个 CapturedOnce 后的正常字段断言早 return，不是漏执行用例。
- 既有 wire、385 份产品源/18 引用/63 资源的真实游戏引用 C#5 编译、staged 空白及仓库安全各 exit0。DLL `4,723,200B / a99e2c5b893f337d96319e7fa3d9b411036563d35fe945d444814d5349ffca7f` 仅为编译输出，未部署/加载。
- **原 r2 整体回执仍为 failed**，SHA `ea3199a8db9aa684164be264a104a03cf7b75da4cd991b3214d224ae4217c52d`：入口把 CRLF 的 CR 收进三个 FAIL 标签，集合等值误拒，独立读取原日志/单门回执核实了这个归因，不覆盖原件。
- 随后另一 checker 只读同一完整原 stdout，执行新分类和 12 项 LF/CRLF 正负控，实际 exit0，结果 `5b537b045b0862feca5516de5ef142a90dc56fa1e4483645191fd005d5def4db`。只移除行界 CR、不 strip 标签，额外 FAIL、异常后缀、时间标签、空格、compile 失败、重复摘要、缺标签/run 均拒。原六门没有重跑，原 failed 保留。这项工具核验仅限本次绑定输入/固定负控，不保证任意未知 stdout 错误行都被拒。
- r2 checker 另造身份/前后 patch 副本超出固定入口任务范围，过程偏差保留；DLL 同长度但不同字节未独立检查差异范围，不声称已证明差异只有旧 csc 非确定性。

## 独立核验与实际准确应用

- 独立候选核验在 6 文件/10 调查调用内确认有限源码分支和真实完整方法回归，来源为不同 checker 的原命令/exit/输入身份；静态核验者未运行 Git、编译或游戏。
- 应用入口原历史名单门被 refuted：仅取调用时名单不能证明原历史 112 项未变。实际应用前已新增固定原 Git NUL 字节名单门 `4,879B / 112 / 70b0dcdf35c32b824bffcd90572d295ebe105ee871912a319df946627e0f73ca`，新增门独立只读核验 confirmed。旧 refuted 版不回写，不使用 PowerShell 文本重编码 hash 代原字节身份。
- 实际以原 `git diff --cached --binary` stdout 字节通过 stdin `git apply --3way` 应用到 feature 分支；应用后全部 **3,578 tracked 磁盘/index**、三路径及 tree 与已测候选相同，历史 untracked 名单不变。原应用回执 `b42ec4f801c72d5488574e83f71b57c49b8d6a1dd0987f70d12af928f02395db`，状态 APPLIED_EXACT_BYTES。
- 本文件与中文当前摘要构成随后最终候选，需另做实际冻结、空白/安全/证据对照与正常提交/PR。最终 commit/PR/main 与接受后全文件字节检查在 Issue 收尾评论记录，**此处不预填尚未执行的发布结果**。

## 即时清理与仍保留的实际用途

| 范围 | 清理前 | 清理后 | 回收 |
| --- | ---: | ---: | ---: |
| r1 wire 桩/测试 exe/product rsp 三文件 | 87,346B | 0B | 87,346B |
| r2 测试 exe/wire 桩/rsp 五文件 | 125,234B | 0B | 125,234B |
| checker 额外的两个相同 binary patch 副本 | 62,108B | 0B | 62,108B |
| 已执行三范围合计 | 274,688B | 0B | 274,688B |

删除前核绝对路径、普通/重解析点、所有者、活跃进程及当前用途，指定 PS7 原生单文件删除，未删目录或 local。保原 failed 回执、全部原命令/exit/stdout/stderr、输入身份、当前源码与准确修前输入。两生成切片共 7,123B 已被独立核验读取，仍待本轮证据收尾后再审；当前候选 DLL 与 r1 必要回退是否保留也在依赖结束后审，不因旧引用无限保全。

旧原生 runtime/SystemTemp/含 local 的源工作树保护仍 BLOCKED，不换删除方式或把残留变成产品开发前置。清理记录不是全工作区清理证明；旧 once 引用退役产物不再运行，历史 manifest 不改。

## 产品验收边界与接续

**只接纳这处有限源码修复检查点，不接受整票。** 本轮无新实机、没有准确 wire0 戴盔、实际 SpawnDebris/Trigger、网络/客机回放、同实例子物体相位或像素证据。prefix tx 在原生方法体之前，不能证明 native 已生成成功；位置 fallback 的桩覆盖不证明异常 prefab 实机可达。

#370 保持 open，旧五项勾选不变；#135/#149/#151/#154/#205/#212 既有 failed/partial 与 30帧/500ms 真实验收缺项不抹掉。另一 debris 零号 guard 尚未在本范围修复，不能说所有死亡通道零号已修。继续优先小怪 #369/#370/#371 与 Boss #318/#332 缺项，#21/#389 暂缓；不恢复已结束窗口、旧 PR、隔离研究或 zcode，不正式部署或 Release。
