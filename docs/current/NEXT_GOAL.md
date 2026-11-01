# 每个新会话通用的开发 Goal

## 2026-11-01 测试版发布纠正后的接续

[v0.151.0 测试版](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.151.0)仍为Release6、tag `a6b41111`、协议151；已恢复既有**根DLL插件包 + BepInEx整包**，首发四文件升级包标记被替代。累计说明范围是上一版`v0.143.1@2bc7e7fb`到本版标签，包含中间会话的产品变更、夹具工具进度、实际验收与剩余失败，见[完整发布说明](RELEASE-v0.151.0.md)，不再只写当前会话。新双包本地/远端回读的结构元数据检查通过，不是安装/产品验收；本机未永久部署。

本轮五票正文+0，原#369 Spectre两槽FAIL、#371 Keybullet尾11失配、血条failed116、蛇王partial/同序列pair0与终帧退休缺证不改。下一轮读实时Gitea与origin/main，继续小怪#369/#370/#371及Boss#318/#332优先；#21/#389暂缓，不重跑已结束原生窗或补记通过。不因取消hash而改变双包安装方式或遗漏跨会话内容。详见[发布台账](RELEASES-LEDGER.md)。

## 2026-11-01 当前工作：蛇王死亡幻影材质

当前已接纳检查点是 [PR410](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/410) / `90087279`，正常合并后本地main与origin/main一致；本轮起点为PR409 / `085844b3`，实际原生产品候选仍是 `f72d2d5`。继续 #318/#332。候选 `f72d2d5` 已补独立 Phantom 类型、四个实际标量和只读死亡材质量具，协议151/开发版0.151.0；12项独立检查与三项专属反例已完成。新双端死亡窗已结束，运行exit0、两端disposed；主机成功发布，客机有86条实际幻影材质匹配。分类exit1/partial：同序列双端配对0，主机/客机最终死亡帧及对应退休缺证，超时销毁不算正常退休。下一范围限定处理终帧与同序列取证，不重跑旧窗或改分析门洗绿。原整量具静态claim仍unverifiable，本窗Part0/3的ID/frame映射和真实材质参数已有限独立确认，不外推产品/像素。离线与本轮运行副本、多余图片已清，保四图/原日志/结果/必要备份和当前产品DLL；反例52源副本/4exe及含local编辑工作树仍BLOCKED，不绕过。旧血条failed116及缺图不改写，两票正文已更新0/6、0/32，本轮+0。详见[本轮记录](issue318-death-phantom-20261101.md)。

## 2026-11-01 最新流程：票面交付、正常实现、commit/PR 标识

用户最新规则立即覆盖本文后续冲突流程：每轮结束都更新对应票正文，只勾真实验收子项，顶部写 `当前进度：已勾 X/Y（本轮 +n）`，无新验收写 `+0`。评论不超过300字，只写做了什么、验到什么、下一步，不贴哈希、占用或回收量。

停止SHA256、逐字节比对、patch/manifest/inventory回执、tracked前后核对及回收统计；当前checker移除哈希断言，产物按commit/PR标识。新产品按正常写法实现，不追加防越权/回退/未来变更/双端不同的guard、fail-closed、双重不变式、自证断言或备用路径；已有产品防护不回头删除。必要原生双端测试和诚实功能判定继续，失败不改成功。

当前 #318 候选7a9556e0已通过JSON方法15项、血条52/节段54回归及固定16项编译/工具检查。新双端native-json-r2的JSON全可消费，A102/B103条真实登记血条；完整分类仍failed（116条未登记），#318正文0/6、#332正文0/32，本轮+0。A产品死亡材质捕获异常提前结束已独立确认，下一范围修实际材质目录/legacy匹配。主清理误删两窗口拟保留的四图，原图不可复查；保日志/index/结果，不补造像素通过。继续小怪/Boss优先，旧结果不改写，不恢复已取消身份流程或已结束窗。

## 2026-11-01 当前接续：PR407零号头盔源码已接纳，继续真实小怪/Boss缺项

用户自由规划/授权自行判断及小怪/Boss优先持续。先fetch/read实时Gitea开放Issue/完整相关评论/里程碑与origin/main；本轮源码PR407已正常合入cab499bca7c6e57fab5465579381589c3a93c2d1，source63bda7c4、八路径treebc4dae0135bab0548780f02841e6732ff998c443。接纳后原回执8e245a63…实际核全3580trackeddisk/index/8路径与输入前后同、安全exit0，评论10709逐字回读。**不要重做PR407或已结束r1/r2检查/新分类once；仅CaptureHelmetDrop合法wire0guard源码检查点，不是新实机/整票验收。** 本次四中文收尾自身最终提交/main以随后Issue实际同步评论核对，不预填旧发布null字段。

原r1前编译失败/无效红控、r2原failed（CRLF误分类）和后来仅读原stdout+12controls/newpassed分层保留；46/0与修前32/3及compile0/run1只证真实source分支，prefix不证nativeSpawn/Trigger，另一debris零号尚未修。#370open/旧五勾选与#135/#149/#151/#154/#205/#212 failed/partial和30帧500ms/像素缺项不变。下一范围按当前票面推进小怪#369/#370/#371与Boss#318/#332真正剩余轴，#21/#389暂缓；新原生仅按准确候选/量具与长期授权，不恢复旧窗口/隔离研究/zcode。

接纳后两生成切片/旧r1DLL4730323→0，四范围合回收5005011B；原命令/exit/rawlog/失败/身份与当前source/preimage保，r2候选DLL暂留必要输入但不作loaded证明。两editor230410591B含trackedlocal目录删除BLOCKED；用户级额外receipt5文件15039B越checkedworkspace清理BLOCKED，不换方式/不宣全清。CheckOnly求和/评论解析首失败、提取13/4超预算和checker错抽0/额外副本照实记录；原命令EXITCODE=0回显非harness结构化退出字段，不借hook填。每小任务精准freeze→differentchecker→有限独立verifier、即时清理与正常refs/PR同步，核HEAD=origin/main。详见[当前记录](issue370-helmet-wirezero-20261101.md)/[轻量身份](issue370-helmet-wirezero-20261101.json)。

## 2026-11-01 当前接续：#370 零号头盔源分支已准确应用，继续小怪/Boss缺项

用户自由规划/授权自行判断、小怪/Boss优先持续。先fetch并读实时Gitea开放Issue/完整相关评论/里程碑与origin/main入口；本轮从PR406/main a7da2f87继续，仅CaptureHelmetDrop id<=0→id<0，现有D3不重做，另一debris guard/prefix/原生调用/协议不改。r1前编译脚本失败/无效红控保原；r2真实源46/0、准确修前同suite32/3及compile0/run1、385产品源真实引用编译/wire/空白安全有证，**原r2failed不改**，另只读同完整原stdout与12分类控制exit0，非重跑六门。原binary d07a8d76…已三方应用到tree3318571a…，全部3578tracked磁盘/index同已测候选，历史112名单固定原byte门已核。最终含中文候选/正常PR/main身份及接受后字节检查在#370实际收尾评论核对，不预填本文成文之后的结果。

只接纳窄源码检查点：本轮无新实机wire0戴盔/实际Spawn或Trigger/网络客机回放/像素/同实例子相位证据；prefix tx不证native已生成成功，30帧/500ms整票门未满足，#370open/旧五勾选不变。另一debris零号尚未本范围修复；#135/#149/#151/#154/#205/#212旧failed/partial不抹掉。下一范围按最新票面推进小怪#369/#370/#371与Boss#318/#332缺项，#21/#389暂缓；#371判据PR405/406及旧原生窗/本轮各once不重做，不恢复隔离研究或zcode。

r1/r2可再生测试exe/stub/rsp与两checker重复patch已回收274688B，原日志/命令/exit/输入身份、当前源码和准确修前输入保留；生成切片7123B/当前DLL用途结束后继续审退役，失败不永久留全输出。r1编辑超预算、checker额外副本、原CR误分类及原应用历史名单门refuted保过程；文本重编码hash不能替原Gitbytes，DLL长度不证身份/差异范围。local/SystemTemp/旧runtime仍BLOCKED不换方式；每小任务准确候选→独立checker→有限verifier、即时清理、中文状态与正常refs/PR同步，核HEAD=origin/main。详见[当前记录](issue370-helmet-wirezero-20261101.md)/[轻量身份](issue370-helmet-wirezero-20261101.json)。

## 2026-11-01 当前接续：判据PR405接纳后继续小怪/Boss产品缺项

用户自由规划/需要授权自行判断和小怪/Boss优先持续。先fetch并读实时Gitea开放Issue/完整相关评论/里程碑与origin/main入口，不把固定版本当新会话接续点。PR405已正常合入main `3b572c1e745cf2216402f768ff823730bd3d13b2`，source4459c15f、七路径tree5709866d；新55/旧41/两真断言负控及最终四门已执行，接受后全部3,576 tracked/七文件/绑定输入与已测字节相同。**判据工具已接纳不等#371产品通过：原1146/85failures、11尾失配、#202未勾与#371open保持。** 本次中文收尾提交/PR/main身份另看Issue真实回读。

下一产品范围按实时票面挑一个明确轴，优先#369 Spectre两槽FAIL、#370死亡/碎片、#371真实终止相位/调用来源/发收seq、shadow/曲线/像素或Boss#318/#332剩余轴；#21/#389暂缓。先静态读完目标轴，再给准确源码候选与必要量具做新范围验证；不能从旧gzip补字段、同TickCount推原子因果、500ms当产品延迟标准，不能重做旧PR403/404/405或已结束双端窗口/旧once。#213变形仍是未满足项，不因工具回归自动勾票。

两r3重复JSON已在依赖结束后退役18,755,740→0B，check-r3剩175,064B必要原执行/负控、temp0B；r2+r3合回收37,511,480B。轻量新分类/原errors/严格聚合与原K结果/gzip、当前源码及必要回退保留，旧大输出完整回放退役且不改历史manifest。runtime170,107,048B/SystemTemp/含local源工作树仍BLOCKED不绕，不恢复隔离研究/删图/zcode。原11纯控制的未捕获退出码与原比较点缺源身份仍unverifiable，后来当前检查或接纳不回填；别名同call/uuid不当第二执行。每小任务仍准确候选→独立checker→有限verifier，逐轮清理、明确路径refs/正常PR同步并核HEAD=origin/main；不停止他人进程，不发布正式插件或Release。详见[当前记录](issue371-analyzer-evidence-20261101.md)/[轻量身份](issue371-analyzer-evidence-20261101.json)。

## 2026-11-01 当前接续：#371 判据缺证分类与播放历史，继续产品未满足轴

用户自由规划与小怪/Boss优先持续。先fetch/read实时Gitea开放Issue/完整相关评论/里程碑及origin/main入口，不把本段固定身份当永远最新。PR403/404和两个旧原生窗口已结束，不再安排旧once、重放退役输入或恢复隔离研究。新判据从main/origin7239d986继续，r1四断言失败/后六门未跑、r2七门绿但新播放历史反例A/B错误passed都保留，不洗成已接纳。

r3只补每端每(guid,inst)单调playing历史与A/B两回归，保显式三连/Astate/B活跃近样本拒收、500ms/连续相位/alpha/height与首样本坏行不洗绿。八门实际新55/旧41绿、HEAD旧源10真AssertionError、准确r2恰2新断言失败，两原gzip严格语义保全1146/85，原401c0a49…回执。原binarypatch55b43f4d…/index0513f4e8…三方准确应用，全3574 tracked字节/index同；有限startup/身份静态通过。只更正两段模块说明后最终中文候选还须准确冻结/回归/安全/文档门，最终提交/PR/main身份另核Issue真实同步评论，不把源r3当最终提交。

**产品仍未验收**：原两结果blocked2/30errors不覆盖；新分类重算failed1/0errors，1146/85原failures和11尾失配不归零。500ms是工具定义而非精确死亡/退出相位、因果或延迟认证；#371保持open、#202不勾，无新原生/产品/协议/夹具/DLL修改、正式永久部署或Release。后续从真实对象调用来源/发收seq与细粒度终止相位补Keybullet缺口，或按实时Issue继续普通shadow/曲线/像素、#213变形、#369 Spectre两槽FAIL、#370死亡/碎片和Boss #318/#332剩余轴；#21/#389暂缓。

每轮临时输入0B，r2结束后两已无活跃依赖的大重算JSON18,755,740→0B，保新分类/旧errors/严格聚合计划31,732B和原全文。原反例必要输入/输出271,427B、当前r3活动结果18,930,804B仍保必要证据，依赖结束再退役，不机械永久留全库。旧runtime170,107,048B/SystemTemp/worktree含local输入保护BLOCKED不换方式。预算、禁止Bash误用和r3 storage已产review后重复once exit1全部披露，不将外层127或后来passed洗成清理成功。详见 [本轮记录](issue371-analyzer-evidence-20261101.md) / [身份与边界](issue371-analyzer-evidence-20261101.json)。同步收尾仍明确路径、正常refs #371/PR、不强推，核local HEAD=origin/main；历史112 untracked和用户手删img不恢复、不混入提交。

## 2026-11-01 当前接续：#371黑化方法与有限原生样本检查点，继续未满足轴

用户自由规划与小怪/Boss优先继续有效。先fetch/read实时Gitea及origin/main当前文档；本轮从c0a153d7继续，准确八路径source tree `69af3d268713f05637f3d29158128b165a01312b` / patch `0750c2f58bd19307404faa3098a71662a945e1f846ffc6532a9acd905d545f01` 已测/已应用，全3572tracked实际字节同且独立核。含中文最终提交/PR/main身份看#371真实同步评论，不恢复已完成原生/离线或旧形态/cache实现。

r2黑化guard前于普通material getter/restore、保原生高度、条件恢复本分支alpha；真实源77/0与修前同suite77/30failed/exit1、判据41/0skip等十门各一次exit0。两同量具/同名单新原生窗已各一次结束，修前两个wire真phantom样本Blend/fade1/alpha1有证，修后中段离散样本Phantom/alpha100/fade0有证。**不等整相位/完整曲线或像素通过：原判据两窗blocked/exit2、30errors、1146/85failures；Keybullet尾同tc731091765仍有B退黑而Aform3/phantom1反例，11条失配不抹掉。#371保持open、#202不勾。**

两窗保存原FORMAL_SAVE_CHANGED与三failures不改；已报告差异未见Slot不是完全未写/隔离证明，freshHost=false是输入保存策略不等旧进程。编辑/执行预算与误报、主占用求和invalid0、审计checker覆盖v1失败和丢原枚举输出等偏差披露，不借后来passed洗白。每轮五清理范围合回收34,499,990B；原生树合170,107,048B仍BLOCKED，现役build工具结构不准入，不改名/搬移/改守卫或换删除脚本重试。保当前源码/r2双DLL/完整原行gzip/原结果/失败/必要回退；旧重复stdout/旧编译负载重放退役不补pass，不把目录残留变开发前置。详见 [当前记录](issue371-keybullet-phantom-20261101.md) / [身份](issue371-keybullet-phantom-20261101.json)。

下一范围先核Keybullet尾退黑原生/JAMMED/apply与采样顺序、严格判据启动未知和wire=-1分层，再补明确像素/曲线或其它小怪/Boss缺项；不凭短差宣称满足时限，也不为验收降门。#213变形与#369 Spectre FAIL、#370死亡/碎片、#318/#332剩余轴依实时Issue排期；#21/#389继续暂缓，PR401/402、PR399/400和本轮两窗不重做。不恢复隔离研究/不改权限/不走zcode；新范围仍准确freeze→checker→独立verifier并完成正常refs/PR同步。

源PR403已正常合入942964f342977bfb2892186b7ce5cf4a354a49fb（source90f48483、最终13路径tree d7b57289），实际接受后3,574 tracked字节/index同，评论10681回读；不再安排其提交/合并或旧once检查。接纳后四旧身份/文本副本2050576→0 B，六范围累计回收36550566 B，当前r2两清单/DLL/完整gzip/原result/必要回退保留，旧r1完整重放退役。两原生树170107048 B仍BLOCKED/0，另checker违规自建两System Temp副本大小未知、清理BLOCKED/0，不绕保护。

同已结束尾窗新有限核验确认A产品07:13:44.233 id63 phantom0，B44.236 jammed0重放；同tc731091765可跨B相邻phantom1/0两帧，不能当原子同时。只撤回已确定客机在主机整个相位仍黑化时自发退黑的根因推断，原11失配/blocked2/30errors/85failures不改，不把尾样本全归相位外。需要新量具时绑定真实对象的调用来源、发收seq与细粒度终止相位，不拿最后A样本或相邻STATS native号补因果。此次仅文档/清理收尾、无新实机/产品/判据修改；最终文档提交以#371后续实际同步评论为准。

## 2026-11-01 当前接续：#369 原行证据量具准确应用，继续小怪/Boss真实缺项

用户持续自由规划授权和小怪/Boss优先不变。原行量具r3已独立七门各一次exit0（新42、旧32、安全、空白、原gzip、完整currentV7、9独立控制），有限解析/缺证静态confirmed；实际三方应用tree `90f8c624b6934bf02d345d11f4a0c00f516a09e5`且全tracked同字节。产品src/protocol/DLL A616与v7未改，无新原生/永久部署/Release；最终中文提交/PR身份见#369实际同步评论，不用本段候选树充作最终提交。

**Spectre两copy槽仍FAIL/max12、3649/3650≤2，不能勾#369的#161项。** 原failedtick663627203 A[0,0]/B[12,0]，A的12早16ms；旧两端应用前/后及完全消除因果说明已明确撤回，原修复和94ms失败保留。obs缺逐条seq/applyphase，不能跨客机行取min或用vis0/后行稳定样本洗绿。量具全缺证BLOCKED、mixedslotPARTIAL，不自产票面PASS。

r1六門passed与两静态反例、r2入口/临时生命周期缺陷及作者预算/launcher偏差均如实留证；七门泛化标签保证被反驳不影响本次准确批准plan已核实际七命令/回执，但不宣称任意计划/trace已认证。本轮即时清重复图，r3 61553→59613 B、temp0B；三个源worktree344968662 B含local目录清理BLOCKED不换方式，原gzip1824668 B为后续必要输入。详见 [#369当前记录](issue369-raw-tick-evidence-20261101.md) / [身份回执](issue369-raw-tick-evidence-20261101.json)。

新会话先fetch并读实时Issue/相关评论/里程碑与origin/main文档，按真正缺项接续#369/#370/#371/#318/#332；如要确定Spectre具体应用边界，另范围补默认关闭frame/seq/apply-boundary量具与准确候选实机，不从旧gzip造字段、不安排tick或降门。#21/#389不抢占；PR396–400及旧#370z4不重做，#371已有形态/Keybullet实现不回退为新待办。目录清理BLOCKED不作为产品开发前置，不改权限/守卫或恢复隔离研究。

源和初始中文记录已由 [PR #401](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/401) 正常合入c34fedafb4990105b395e43f269c766c6b9f5806（source359a393f，tree3567134cec9844cbb8a5a9255136ec29495e14a7）。独立接受后实际3567tracked字节同候选/安全exit0；接纳后重复manifest/patch4098949→0 B，四清理范围合回收4104404 B，保轻量SHA/失败、不改冻结结果，旧完整回放退役不重跑缺输入检查。原369qgzip/当前Git源码和必要产品回退仍在，三个完整worktree344968662 B目录BLOCKED不动。本次四文档收尾最终PR/HEAD以#369实际同步评论为准；之后从最新合法远端接续，不重做PR401量具。

## 2026-11-01 当前接续：#318 黑化节段有限原生检查点已接纳，继续小怪/Boss缺项

用户持续授权自由规划，技术选择自行决定，优先小怪表现与Boss表现。现役 Ammoconda 默认关闭黑化前提/真部件量具及同具分析器已完成本轮有限检查：`native-forced-r1`一次双端结束，主机本具真实原生flag写入/Start jam、客机实际标准phantom节段材质及两帧非根蛇身红黑可见有证。产品DLL A616/产品src未改；无永久部署/Release。**仅Ammoconda有限范围，不勾整体部件项或关闭#318，Beholster/其它shader与寿命、黑化血条、Treadnaught排气等边界仍显式未验收。**

原r3分析器跨具贪心误选的failed结果保留；r4离线passed但两样本时序/安装窗口形状被静态refuted。r5补同窗口和POSTFIX→SAMPLE门，原54项回归及完整原A/B日志forced复算、真实139来源探针编译等五项独立检查各一次exit0，两个原形状与合法同tick/同actor正控独立有限confirmed；实际三方应用主tree `3ed10ee83d6d9c995d8ff33b691a3e67b193f0d0`/全部tracked字节与已测r5相同。最终含文档提交树与旧原生/离线identity分开记录，不将复算称新实机，不重新跑已完成窗口来补计数。机器product/pixel/ticket自动验收字段仍false。

正式五文件不变不是隔离证明；本轮save-after-audit在授权豁免分支未执行，freshHost=false，缺证不填通过也不搬用历史FORMAL_SAVE_CHANGED。B图片/index实际存在，但没有可靠同流共同时钟锚，不按序号/realtime配A/B同刻，不把rootbounds/renderer当全体部件像素。原runtime/全图像已退役 **752,947,253→5,449,012 B**，最小原行、四原帧/index、原失败/身份/必要回退留存。r5离线生成物已即时清理 **8,021,892→1,519,712 B**，wrapper前检回收5,749,725 B；后续source工作树/活跃复算输入的依赖结束后按实际清理，local只能prune，BLOCKED不换方式。详情 [#318记录](issue318-jammed-parts-native-20261101.md) 与 [轻量身份](issue318-jammed-parts-native-20261101.json)。

本轮源+初始中文记录经 [PR #399](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/399) 正常合入 `f0f45050cb55333736997c21675e08bb1995ebf1`，本地/origin/Gitea main与已审13路径tree `93a33f4c626461ddd8daace8eaf72835de8c3231` 对齐。最终四门各exit0、唯一待推提交安全检查exit0，不作新原生/编译。接纳后完整原日志/重复全集摘录6,066,301 B已退役，保留26,037 B最小原行/原SHA/四PNG/原index/失败与必要回退；旧完整复算须重新生成输入，删除后没有重跑或补造通过。七份完整candidate/editor含tracked local输入，目录清理BLOCKED，803,876,231 B仍在、回收0，不换方式；旧#370五editor另列。收尾文档增补的最终PR/HEAD以#318实际同步评论回读为准，不回填旧manifest。

之后重新fetch并读最新Gitea开放Issue/评论/里程碑与origin/main，再选#369真实剩余子动画（v7 Spectre FAIL不洗绿）、#370未满足死亡/碎片、#371未观测变形/迁移及#318/#332其它Boss缺项；#21/#389不抢占。PR396–399和已结束#370z4不重做，#371已实现形态/Keybullet修复不恢复旧实现待办；旧五editor仍local守卫BLOCKED，无重试、权限或守卫变更。新范围必须独立freeze→checker→verifier并实际闭环，计数/静态/启动不代整票验收。

## 2026-10-31 当前接续：#370 三具终点补窗已结束，继续小怪/Boss 未满足项

用户持续授权自由规划、技术选择自行决定，优先小怪表现与 Boss 表现。最新补窗从已同步 `871b6180544f1e5ee188d494bd955509eb3697bf` 继续，只有新名单的 Chicken 追加现有 `dwell=2`；产品/量具 C#/500 ms 门未改、产品 DLL 仍 `a6169bd3…`。`native-370z4` 已自然结束，独立核验本次首次 OnPreDeath 后的有效死亡：Chicken/Snake/Mouser **KILL→GONE 47/32/78 ms，OnPreDeath→GONE 47/32/94 ms**。三具均有有效同 wire/GUID/客机本端 instance 观测；整体 partial 仅由 erase 集合非空触发，不是三具缺项。**整票未验收、未勾 #205/#212、没有正式部署/Release。** 直接生成的 Chicken/Snake 不代替 #371 变形迁移。本轮客机预算随 dwell 少 28 秒、后续条目前移，不称仅改变主机时轴。

同窗死亡阶段/附属物仍 failed（exit 1/1）、根剪辑 partial（exit 3）；本次控制台编码异常已不出现。AngryBook PreDeath→首客机碎片 **516 ms/LATE**，不能用通道 16 ms 代总门；Snake N/A、WallMimic 实际 erase、D3 无正例、唯一同 seq/像素均不判过。退役前独立身份门核 DLL/probe 落盘副本、声明输入与最小原行摘录，工具缺数字 exit 字段照实保留；不据其 count/布尔认证完整历史输入、旧 DLL 重建或实际加载观察。存档原审计仍 `FORMAL_SAVE_CHANGED`；正式五文件回执相同不等于 OS 隔离。运行副本已清理 **123,403,426 → 26,451,895 B，回收 96,951,531 B**，最小证据、身份/失败/审计和必要回退保留。详见 [新补窗记录](issue370-noclip-early-20261031.md) 与 [轻量回执](issue370-noclip-early-20261031.json)；本小范围按正常 PR 同步后继续，不重跑已完成 z4。

前轮 `native-370z3` 仍 BLOCKED：Snake 78 ms/Mouser 47 ms 有证，Chicken 驻留期先死导致计划 owner=-1/dead=0；未知致死来源不猜、不关闭组件，旧失败不改写。旧 z2 的 62/79/63 ms 仅末条 STATE，不是 GONE；WallMimic 旧输入也不是 erase。#369 v7 已合入，32 测试/7 旧窗口严格字段等价，369q 两槽 FAIL 不能沿用 v6 假绿列表；#371 已有形态驱动与 keybullet 修复不重做。晚到 erase/捕获后状态变化等未覆盖边界如实留档，不扩成本轮新主线。

必要历史记录：[终局/终点](issue370-finalized-terminal-20261031.md)、[同刻帧差](issue369-same-tick-verdict-20261031.md)。PR396 源检查点和 PR397 收尾记录已合入，不恢复旧待提交/待跑状态。七组重复源码快照已回收 2,828,094 B；五 editor 的 591,826,449 B 仍 local 守卫 BLOCKED，本轮不重试/改守卫/换通路，不把残留当开发前置。之后继续 #318/#332 原生缺项及 #369/#370/#371 各自缺项，#21/#389 暂不抢占。新范围先 fetch/读取 Gitea 与 origin/main 实际状态，不用本文旧计数或旧 Goal 恢复已结束任务。

## 2026-10-28 晚（当前）：用户恢复 Goal——「看看 issues，自由规划，没完成所有 issues 不要停」

本轮已合并关闭 #382、#360、#361、#362、#364，收口关闭 #316、#317、#326。
10-29 又合并 #305（#372 子项），关闭 #367、#366；随后 #325/#327 完成换层窗口取证，并修复客机 Boss 开场停发姿态。
证据见 [项目状态](PROJECT_STATUS.md) 顶部。
继续按「产品缺陷 → 现有总表的通用通道 → 旧同步组票」推进，每票：实现/取证 → 独立核验 → PR 合并 → 关闭并记清理字节。
10-29 续：#365 已合并关闭，完成两档截图并修复 6 处；新开 #389。
10-29 续三：按用户「先把小怪和 boss 同步做了」调整顺序。#368 已合并关闭（通用敌人具名 VFX 通道，协议 144），#182、#194 重开。
10-30：#369 实现已合入但**未关闭**——通用 `0xD2` 子动画器通道（协议 145）与双端取证到位，23 张子票只有 27/46 槽位按「PAIRED 才算通过」成立，19 个 PARTIAL 需重测。
10-30 续一：#370 实现已合入但**未关闭**——`0xD3` 死亡附属物通道成立，头盔 3/3 配对；顺手修掉 0x1B 碎片
客机重放缺陷（102/35 → 98/98）。碎片 8 张子票缺「30 帧/500 ms」逐帧取证，未勾。
10-30 续二：#371 实现已合入但**未关闭**——`0xD4` 形态状态通道成立（客机 16 收 / 16 应用 / 0 未知）；
随后补了逐记录判据与一个真实缺陷（`FindBehavior` 只扫 `BehaviorSpeculator` 第一层，Miner/Met 的
`TransformBehavior` 嵌在 `AttackBehaviorGroup` 里，永远读不到；已下钻，离线切片测试带负控）。
native-371e：34/34 配对、0 未配、时差 max 63 ms，7/11 GUID 有完整状态序列；GripMaster 本窗未观测，
CoalGuy/Chicken/Snake 无形态控制器。**0 张子票勾选**。
10-31：#369 查出并修掉一个真实产品缺陷——1 帧 Once 剪辑播完后原生每帧翻转 `Playing`，
产品把它当成重播，**每帧递增播放代次**（实机 1038 条 tx、代次打满 255、客机 512 次 replay）。
单帧剪辑不再计代次；`native-369k` 复核 1248 条 tx 中 1218 条 gen=0，无环绕。
同时修掉分析器的「同 clip 短切换抢走客机 episode」归属缺陷。剩余 8 PARTIAL 都是 15–16 ms 瞬时
或「一个客机 episode 覆盖两次主机切换」，1 个 FAIL 实测 78 ms（约 5 帧）远在门限内但按严格口径判红。仍未勾子票。
  10-31 续：把 59 条非 OBSERVED 切换逐条归因——11+32 条是宿主可见 ≤ 1 个观测间隔的亚采样切换，
  10+6 条是「客机整段都在显示该 clip、只是进入那一帧被占用」，其余 0 条。分析器只加只读分类字段，
  判定不变。票面字面三项在 15 个非 PAIRED 槽位上 0 越界。名单覆盖 17/23 张子票，
  #133/#148/#156/#164/#167/#188 六张本窗零记录（已显式列出）。**仍不勾子票**。
  10-31 续二：名单扩到 9 GUID 重跑 `native-369L2`——#133/#156/#164/#167/#188 五张全部登记（两端一致），
  16 槽位 10 PAIRED / 6 PARTIAL；#148 三个拟态仍是 `slots=0`（产品侧没建槽）。口径不变，仍未勾。
10-31 续三：#376/#328 夹具一致性门三处「把 N/A 当失败」的判定已修，81 条断言从 FAIL 转 PASS；
  #376 里 #328 子项已勾，其余 6 张子票（#245/#287/#297/#298/#299/#315）未动。
10-30 续七：#370 逐记录判据落地——两条通道加只读 `[death-drop]`/`[shard]` 出口 + 资源卡 dump；
修掉 0x1B 每次死亡上限 8 < Mimic 族 Σmax 16 的真实截断缺陷（提到 16）。
native-370f：114 条配对、0 未配、max 16 ms、15/15 具碎片数落在资源卡区间。票面「OnPreDeath 后 500 ms」
与实测的「捕获→重放」不是同一段（主机原生死亡链自己占 0–1125 ms），**仍不勾子票**。
10-30 续三：#389 来源已定案——右上角碎块是**原生** `MetaCurrencyPanel` 的 `KeySprite`/`KeyLabel`，
控件枚举 + 隐藏对照截图两条判据一致；按票面第二分支让时钟与角标避让（新增 hud-corner 纯函数与只读探测），
顺带修掉 `PluginVersion` 落后协议三代导致的既有红灯（0.143.1 → 0.147.0）。
10-30 续四：#375（合并 #294/#295/#296）实现完成——候选枚举统一到
`src/EtgMultiplayerPickupSources.cs`：地面（含子级 Gun）、奖励台、商店三条来源共用同一套过滤与排序，
候选改为「内容 + 实际展示 sprite + 原生可交互对象 + 候选身份」，描边/面板/距离都跟展示 sprite。
离线 25 条 + 接线 12 条全绿；原生五轮（前厅，单进程）分别取证奖励台 / 商店 / 丢枪 / 地面道具 / 地面枪。
顺带修掉两条长期红门（`test_pickup_sweep_options` 钉死 Revision=140、诊断取日志文档还写 145）。
详见 [issue375 记录](issue375-pickup-sources-20261030.md)。
10-30 续五：#318 两项缺口落地——`g2-direct-audio`（0xCF direct 位，客机执行同一个原生
`SwitchToDragunTwo`）与 `dragun-spawnbones-debris`（0xD3 第三类 kind，协议 148）都有双端原生窗。
详见 [g2-direct-audio](issue318-g2-direct-audio-20261030.md)、
[dragun-spawnbones](issue318-dragun-spawnbones-20261030.md)。
10-30 续六：#318 `room-customAmbient` 已修——0xBB 记录 +6 承载源 layer（协议 149），客机终于应用了
KindAmbient/KindFade：双端两轮 `ambientMin 0.5822 → ambientMax 0.9167`、`fadeMin 0.0`，
而修前客机 `screenAmbient=0` 恒定。见 [room-ambient](issue318-room-ambient-20261030.md)。
当前：#318 Treadnaught 0xD5 已合入（7814f34d）、未部署；飞舱盖与 pop 实机通过，排气记 BLOCKED（既有门控语义），整票仍 open。飞舱盖与 pop 已在实机窗 after-resource-v9 真实通过；排气剩余 204 个失配全部落在两端皆不绘制的门控窗口（可见窗口 390 配对 0 失配），受既有 CanCreateEnemyDummies/隐藏语义阻挡，不能靠降阈值或手写 IsLoading 解决，暂记 blocker。见 [Treadnaught记录](issue318-treadnaught-20261030.md)。
boss-healthbar-jammed与jammed-replica-body-parts仍需按原生实际呈现/前提收口，不把先前静态排查当实机通过。
之后回 #371/#370补逐项判据，再回 #369补齐；#21暂缓。

## 2026-10-28（当前）：用户要求**暂停 Goal**；#355 已收口，#382 留下 WIP

用户在 #382 修复进行中明确指示「你先暂停 goal 吧」。**不再自动取下一张票**。
恢复会话时先按 AGENTS.md 重新读 Gitea 开放 Issue、评论、里程碑与 origin/main 状态，再决定接续点。

- **#355 已合并关闭**：PR #381 → main `a281d57c`，随后文档 `cbede7d0`、清理回执 `44bb51f6`。
  详见 [issue355 记录](issue355-coin-wire-pose-20261028.md)。
- **#382 是 WIP，未合并、未关闭**：分支 `fix/382-coin-baseline-pose`，commit `71194087`（基于 `a281d57c`）。
  修的是 #355 的同族残留——`BuildCoinBaseline` 仍发入世位姿、`ApplyLiveCoinBaseline` 不纠正已有错位副本。
  已跑 `recovery-coin-snapshot`：修前/修后都是 `checks=80 failures=0`，但**这 80 条不覆盖新增行为**，
  所以只是无回归，不是通过。**续做优先级**：
  1. 补两条专属断言（基线带当前落点、已有错位副本被基线纠正）+ 变异拒绝；
  2. 「币入世 20 s 后才装基线」的原生双端取证；
  3. 再开 PR、合并、关闭 #382。
  另：该 runner 在 main 上本就编译失败（自 #327 起缺 pickup 切片成员），本轮已在 `tools/sync_implementation.ps1`
  与 `tests/RecoveryLiveCoinTests.cs` 的桩里一并修掉，这部分属于工具修复，续做时不要回退。
- **暂留的续做输入**：`local/sync-implementation-20261028-172327-299` 8,878,013 B
  （`before.json`、`matrix-v1.json`，以及两次成功的运行目录 `recovery-coin-snapshot-pre355c` /
  `-fixedf`，各含 `result.json` 输入身份与 `tests.log`）；`build/issue382-coin-baseline-pose` 202,015 B
  （`c382.json` 评论正文、`NEXT_GOAL.wip.md`）。
  本轮已就地清掉：失败与重复的 6 次 runner 输出（`fixed`/`fixedb`–`fixede`、`mainbase`、`pre355b`）、
  `before-src/` 源码快照、`build/` 里的 `pre355` 与 `main` 两份源码树，共约 **23.6 MB → 9.1 MB**。
  修前源码可由 `git archive 4bf01f49 src` 重建，不需要留副本。
  `local/` 其余内容仍只能走 `tools/prune_local.ps1` schema 3 两段式，本轮未执行。

## 2026-10-28（最新）：#355 霸权币客机落点已修，#381 已合并关闭

#355 的根因是重播只带入世位姿：客机三枚霸权币永远叠在同一点，与主机落点差 1.5–3.1 单位，
主机 claim 半径 4 校验时便「看得见却捡不到」。修复 `src/EtgMultiplayerCurrency.cs` +51/−5
（`CoinWirePose` / `FollowCoinWirePose`），真机双端同夹具修前 `FAIL 47/3`、修后 `PASS 47/0`，
客机三枚全部 `origin=collision` 拾取、`META_CURRENCY 3→6`、主机 `served=3`。分支
`fix/355-coin-wire-pose`（`3c1e506a`）经 PR #381 合入 main `a281d57c`，票已关闭。
核验与边界见 [issue355 记录](issue355-coin-wire-pose-20261028.md)，顶部摘要见
[项目状态](PROJECT_STATUS.md)。

**注意用户原话「客机无掉落」在本夹具未复现**：客机一直有 3 枚可见副本，能判的是落点。自然
Boss 战掉落路径未复核——下一轮若要坐实原始描述，应在自然 `HandleLootPinata` 掉落（非受控标记
BulletMan）上重跑同一分析器。

下一张候选（实时 open 票需重新拉取核对，不要沿用旧快照）：#325/#327 换层窗口、
#332 下未阻塞的 Boss 表现票、以及 #368–#377 总表下的分项。

## 2026-10-28：自由规划轮——先修客机卡死类产品缺陷（#343、#330 均已合并关闭）

用户本轮指示「看看 issues 中的情况，自由规划，需要授权的自行判断」。实时 Gitea 开放 45 张
（10-27 已把大量表现票合并成 #368–#377 总表）。本轮优先处理会让客机整局卡死的生成/输入缺陷：
**#343** 已修复、PR #379 合并、关闭；**#330** 已修复、PR #380 合并（main `e8b503e5`）、关闭。证据与边界见
[项目状态顶部](PROJECT_STATUS.md)。下一张候选：#355 霸权币客机不掉落（需先按角色分文件取证）、
#325/#327 换层窗口，及 #332 下未阻塞的 Boss 表现票。

## 2026-10-27：用户要求**暂停 Goal**，#111 已收口待合并，恢复时从 #332 下一张票继续

用户在本轮明确指示：「可以关闭这个 issues 了，然后先暂停 goal，我后续再恢复会话继续」。
因此本轮收口 #111 后**不再自动取下一张票**；恢复会话时先按 AGENTS.md 读 Gitea 开放 Issue、
评论、里程碑与 origin/main 当前状态，再从 #332 下挑一张未阻塞的 Boss 表现票。

#111 罪犯过去 `BossFinalConvict` 双端 N1–N5 实测（候选 `6A72E851…`，`build/native111-convict-27`），
两端 `wrapper-result.json` 均为 `NATIVE_OBSERVED_REVIEW_REQUIRED`、`transportPassed=True`。
**三处产品修复**：客机死亡表现重放（`die` 剪辑）、Past 场景自带输入锁的就绪判定、
客机复制体 `ObjectVisibilityManager` owner。核验与边界见
[issue111 记录](issue111-convict-past-20261027.md)。音频转 #334。

**清理口径**：每轮结束即删已结束的整窗与重复 preflight；`local/` 只能走 `tools/prune_local.ps1`
schema 3 两段式，当前该目录仍是 schema 2（`reviewCount=0`），记为 BLOCKED，不得换方式绕过。

## 2026-10-27（历史）：#110 已收口（合并 `0abd683b`）

#110 猎人过去 Dr. Wolf 双端 N1–N5 达标（`1904EBE7…`，双份回执落盘），三处产品修复已合并
`main`。提交 `bf4d217c` → PR #358 → `0abd683b`；本地 HEAD 与 `origin/main` 一致。
核验见 [issue110 记录](issue110-hunter-past-death-20261027.md)。音频转 #334。

下一步候选（按 #332 顺序，均已确认 open 且非 `lane-blocked`）：
#84 Gorgun/Meduzi（已有 `wip/84-scream2` 与本目录大量前置证据，**优先复核现状再决定是否续做**）、
#94 Resourceful Rat、#96 Punchout、#102 Agunor/Helicopter、#104 Phantom Blockner、
#107 Ser Manuel、#111 Black Stache、#113 子弹过去 Agunim、#115 邪教徒过去、#117–#120 挑战变体、#121 Boss Rush。
`lane-blocked`（#81 #87 #91 #93 #95 #101 #116）先读阻塞原因，不自动解除。

**清理口径**：每轮结束即删已结束的整窗与重复 preflight；`local/` 只能走 `tools/prune_local.ps1`
schema 3 两段式，当前该目录仍是 schema 2（`reviewCount=0`），记为 BLOCKED，不得换方式绕过。

## 2026-10-26（历史）：#332 继续，#92 枪龙已收口，接下来挑下一张未阻塞的 Boss 表现票

`main=a408dd36`（PR #344 合并 #92 High Dragun）。#114/#77/#78/#79/#80/#88/#89/#92 均已关闭并合并。
#92 的候选 `BD4ECD7E…` 双端 `NATIVE_OBSERVED_REVIEW_REQUIRED`
（`transportPassed=True` / `presentationPassed=True`），**零 src 改动**：
13 处缺陷全在夹具/包装/gate，其中「第 5 层楼层映射缺失」「Boss 卡只读主 controller」
「客机副本过滤把 `-` 当真 guid」「客机身体经 0xAD 镜像件绘制」四处影响面超出本票。
取证见 [issue92 记录](issue92-dragun-native-20261026.md)，逐窗读数抽到
[issue92 抽取](issue92-native-window-extract-20261026.md)。

离开 #92 的两件待办：**#343**（客机换层 `Dungeon.PlaceWallMimics` 生成期
`IndexOutOfRangeException`，生成期崩溃，优先级高于表现类）；产品侧客机 Boss 卡回放
固定写 `bossController` 而原生按 `bossHealthBar` 选（未见可见症状，留档待统一）。

**性能读数纪律**：采集帧时前先确认没有同机使用。#88 的 t6 与 #89 的 h4 都没做这一步，
后续票照此办理；#92 本轮同样**不给**性能结论。

**2026-10-27 用户统一修订 Boss 表现收口口径**：Boss 音频不在各 Boss 票内补做，
统一由 #334 处理；若某票只剩音频未达标，可以先关闭。后续所有 Boss 表现票同样适用。
关闭说明必须明确「音频转 #334」，不得写成音频已通过；视觉、弹丸、死亡、地图变化、
退休与联机传输等非音频验收不因此降低。

下一步：从 Gitea 未关闭的 Boss 表现票里挑下一张未阻塞的推进；口径与 #114/#92 相同
（真实房间路线 + A/B 双端 + 性能切窗 + 离线闸门 + 每轮清理），音频按上述 #334 口径。
每票闭环 =
取证 → 独立核验 → 逐文件暂存提交（`refs #N`）→ PR 合并 `main` → 核对 HEAD/origin →
关闭并写清理字节。新票开工前先按 AGENTS.md 读 Gitea 开放 Issue、评论与 origin/main 当前状态。

## 2026-10-26（历史）：#332 Boss 表现持续收口，#79 Trigger Twins

用户重新设定长期 Goal，继续 #332；每关闭一张 Boss 表现 Issue 都把对应已验证提交合并到 `main`。
#114/#77 已关闭并经 PR #331 合并，main=`3ee856c289ae09b21e4ef5d408d97bffb6971389`；
#78 Old King 已经 PR #335 合并进 `main`，当前 `main=167a8a9e`。

#79 Trigger Twins 在分支 `feature/boss-twins-79-332`：候选
`C13B827F4E2CECE288492097F35FCD3B0E479B92E527262449151188704D849C` 上三个 variant
（t40 pair+shades、t38 smiley）各取得 A/B receipt、analyzer `failures=0`、双进程 disposed，
性能切片已按 case 窗口记录。剩余步骤：提交、PR、合并 `main`、核对 HEAD 与 origin/main，
然后关闭 #79 并领取下一张未阻塞的 Boss 表现票。详见
[#79 取证记录](issue79-twins-native-20261026.md)；#332 父任务与收口口径见
[GOAL-332](GOAL-332-boss-presentation-closure-20261026.md)。
旧 Goal 条目只作历史证据，不自动恢复。


## 2026-10-24：#314 时间已点名到测试探针，字节分配未点名

客机 500 ms 级长帧是楼层夹具把血写成 1000、心形 UI 按最大生命重铺控件，不是弹丸或物理。客机被打回 3 血 34 次，主机 3 次。产品插件帧 1–16 ms。正式局没有这 1000 血。记录见 [issue314-gap-window-20261024.md](issue314-gap-window-20261024.md)。#314 保持 open。

## 2026-10-22 21:03：最新测试请求已执行，下一步仅有界验证 #293

用户随后要求实际试测；#289 的 Very Sleepy 已取得 Boss 原生栈，WPR 仍受普通权限限制。
原生函数范围已核的 `mono_runtime_get_main_args` 出现在 57.0838% 抽样权重中，
测试探针 `Arg` 的重复参数获取是具体候选；不是已证明的真实分配字节/独占 CPU 或产品总根因。

- [#293](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/293) 是本次新发现的测试侧小票：
  缓存参数需保持 Arg 语义，用固定产品候选与现有 short-boss 做聚焦验证；**本轮未改代码、未实施修复**。
- #289 仍 open，等待时间线和精确托管调用者未覆盖；#290/#291 本轮未执行，不自动整批安装/跑测。
- 当前源绑定候选 `0F5FED42…`/4,337,152B，正式 0.138.3 `C1DDC5B2…` 不变；
  原生两轮串行、有效外部样本一段，首轮漏采如实保留；他人 #23i WIP 不动。
- 详见 [实测/证据/边界](issue289-external-probe-20261022.md)。
  输出根约 426.6MB 清理为 BLOCKED/删除 0B，禁止改换方式绕过。
  后续新任务仍先读实时 Gitea/当前身份；不从以下较早立票和旧 Goal 自动恢复执行。

## 2026-10-22：本轮仅立外部取证票，不自动恢复执行

用户本轮只要求建票；已创建并逐字回读 #289/#290/#291，均 open、未派单、未安装/注入/跑测、未修改代码。
后续选择范围时先看实时 Gitea，不把本节当自动执行或恢复旧 Goal 的指令：

- [#289](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/289)：优先 WPR/WPA 补原生 CPU/线程等待时间线；
  AMD uProf / Very Sleepy 仅为备选，不安装全套工具作为前置。
- [#290](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/290)：Simple Mono Profiler 托管方法/协程热点，
  明确估算堆差、父子重复记账及测量扰动，不充当真实分配或正常 FPS 验收。
- [#291](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/291)：旧 Mono 原生分配回调 / Frida 适配，
  先正控再短窗，事件覆盖/丢样/未知栈明确记录；接口存在不等于已实跑兼容。

#272/#278 本日 limited close 仍属根因未建立，保留旧结论；新票关联 #23/#242/#288，不重开旧票，
不改变 #288 的只读归因边界，也不把诊断成功写成修复。立票检查点 `73235e8` 非冻结候选，
执行前重新 fetch、核身份与在途所有权；实现与独立跑测分开、原生同时一票，不调用 zcode/pi，不恢复 #17。

## 2026-10-18（T2 轮暂停点）：先修 #52 large 样本，再跑 #57/#59

本轮只完成一件事的收口：#52 两轴原生跑测（冻结身份 754fa90 / DLL `38FC36B6…8140`）均 FAIL_NATIVE，
失败全部在 large 样本（瞄准只推动 7.47°，未达原版 30° 条件重瞄阈值；第二波中心与第一波相同），
已贴【退回修正（第 1 次）】票面评论 5004，票保持 open，#52 还剩 2 次机会。
#57 / #59 两轴本轮**未跑**，命令与参数、准入结论、冻结身份、需重审的已通过票清单
全部见 [T2 轮交接](GOAL_TICKET_ROUND_20261018T2-settlement.md)。

恢复时的顺序：① 修 #52 large 样本瞄准位移 → 新提交 → 新冻结 → 重跑两轴；
② 跑 #57 / #59（原生同时一票）；③ #37 跑前先修包装脚本 `tests/test_boomerang_return_native.ps1:74`
读错字段（Performance 必拒正确实现）；④ 之后按 A 档 40 张票号升序领（清单见 `local/ttmp/t8-readiness.md`）。
C 档 21 张「卡住了」维持原状、不自动恢复；#17 继续暂缓；不调用 zcode/pi。

## 2026-10-18：卡住票先读源码决定，不再重复请示

用户本轮要求据反编译源码作决策，21张卡住票的单一结论与后续动作见
[决策记录](issue-decisions-20261018.md)及其逐票发布源稿/回读回执。
本轮没有实施、跑游戏或改变原验收结果；标签保留不等于仍须对同一事项请示。
21/21已回写并逐字回读，评论4951至4971，后续直接沿各票决定接续。

#38修“带变形组件就是协同态”的错误判断，使用普通362号枪；
#39使用已核实的普通230号枪同Volley正反模块，不降成单相；
#30复用#31原版根+真实bank直构专项，不再扫描旧菜单；
#33审核接续既有压力/几何WIP，#34复用已交付ring夹具并补同时间比较；
#61按脚本完整结束/真实碰撞分流寿命评分；#62保留80碎屑全量范围，
补本轮ID发送/接收/创建/退休记录定位，不靠漏1发豁免或重跑碰运气。

#7新身份入真正空席，角色原生起始装备/个人资源、主机模式，不复制队友库存；
#12后续保留原版Ark合法路线、主机唯一团队目的地，真正结束才结算，不把过去全流程
设为#23/普通换层前置；现有提前结算不算原版路线支持，本轮不改实现或历史验收。
其余票沿既有定稿和具名增量，#12/#236仍缺实际冻结栈，真实Steam/异地格仍须实测。
新决定不抢占W1-W7在途所有权；指定输入/修正实际交付并新冻结后才进一个独立验证轮，
旧失败次数不清零，未解除的其他条件照实记录。#17仍暂缓，不调用zcode/pi，
实现与独立跑测分开，原生同时一票。

## 2026-10-17：枪械明细与夹具接续

本轮用户只要求为#215至#235写明细并编写夹具，不自动开始整批产品修复，也不打断W1-W7等在途主线。
21票方案已发布并回读，按[本批索引](gun-sync-fixtures-20261017/index.md)查看文件级动作和批内顺序；
使用[独立夹具入口](gun-sync-fixtures-20261017/README.md)，不要把GunCase传给旧弹幕runner。

独立离线1848项/1378次准入、夹具与预加载器C#5编译通过，不是原生通过；
重连相关4个case的状态准备已写，进程重连/恢复自动化仍未完成。先读
[实际回执与未覆盖](gun-sync-fixtures-20261017/delivery.json)，按实时Gitea和当前源码接续，不重做已交付输入层。
原票关闭条件不增加，U先证明当前实现是否正确，G先留现状样本；实现与独立跑测分开、原生同一时间一票。
本轮文件未提交/推送，不当成远端源码已存在；两份catalog清理BLOCKED原样记录，不绕过。#17继续暂缓。

## 2026-10-17：29票恢复方案交接

用户本轮要的是“明确明细方案写入Issues，再交给现有逐票修复agent操作”，不是本会话全面复工。
29票明细已发布并逐字回读，见[方案索引](issue-resumption-index-20261017.md)和
[完整执行提示词](issue-resumption-agent-prompt-20261017.md)。用户交出该提示词时，它明确覆盖旧Goal
对#25的伞票排期限制，并允许其他暂停票在指定前置解除后执行一个新候选；不清零历史失败、不自动改载体或关票。
在途任务先结算，主线仍#23；不恢复#17，不调用zcode/pi/旧Orca，不整文件覆盖候选树共享接线。

用户随后要求先写一份新测试夹具，本轮选择#34 ring，已实现并经独立核验：ring 35/0、
mouth 7/0、完整C#5开发编译exit 0；可再生产物已清理，未启动游戏。
接手时先读[#34交付回执](issue34-ring-fixture-20261017.md)，复用其独立native/options入口，
保留每组20ring+1mouth；不能用编译/离线或#35 mouth通过替代#34原生/同时间几何/性能验收。
本轮交付为`23a38481dc8cdba0e54bc6af3880309a7c5330ea`及#34评论4037，#4总回执4039；执行前仍重新fetch核现状。
下方2026-10-16暂停及更早排期是各轮历史记录，不得据其重做已接受项或覆盖实时Gitea与用户本轮指令。

## Goal 补充：必须使用 ultracode 工作流（2026-10-16）

用户明确要求：本 Goal 的实质工作必须启动 ultracode 工作流（Workflow 工具），不能只用普通子代理或口头说明代替。
实现与独立跑测仍分开；原生双端同一时间只跑一张票，离线可用独立 build 目录并行。
**并发派发总数尽量保持在 5–10 个之间**：上限 10（2026-10-17 用户两次压额度后定：先 30→20，再 20→10），不许超；
低于 5 路就补派到 5 路以上，不要让并发空着。含子代理与工作流并行分支；已经在跑的不动，未降到 10 以下之前不许再加。
**每轮领票都从当前最小的 state=open 票号开始**，不跳票、不挑票、不按难度排序。
只读扫描用 wf-scanner / Haiku 5.5，实现用 wf-editor / Sonnet 5.5 并在调用上指定 worktree 隔离，核验用 wf-verifier。
已有未提交工作先说明并保留；工作流不增加原票关闭条件，不恢复卡住票，不调用 zcode/pi/旧 Orca。
本补充不改变原 Goal 的逐票顺序、冻结身份、三态、重试上限、清理和每五张同步规则。
当前逐票 Goal 的完整原文及本补充见 [完整目标](GOAL_TICKET_SETTLEMENT.md)（并发上限与最小票号两条已写入该文件正文）；可整体复制给内置 /goal，不用旧的全量开发模板替换本轮目标。

## 最新执行点（2026-10-16，四票开发交回齐备，已暂停）

本次用户恢复逐票后又明确：**目前分配出去几个任务完成就暂停总结**。#31、#32、#35、#36四个后台实现代理已交回，现已暂停；不再领取新票，不派原生测试，不自动恢复卡住票。本条覆盖下方旧暂停时间点和旧派单。

接管实测 HEAD=origin/main=782a8894b938cba9474509a4172cfacdc7cb255d；本轮四票只做实现与开发验证：#31开发编译exit0并验证具名序列化；#32修CS0052与首发绑定，开发编译exit0；#35开发编译exit0、选项7/0；#36捕获替身13/0、选项60/0、开发编译exit0。均无本轮原生冻结/样本，不新增通过或关闭。完整回执与清理见[本轮暂停检查点](pause-checkpoint-20261016-resume.md)。本节及暂停检查点随本次文档提交保存；原实现WIP和build证据仍在原工作区、未提交，不整树暂存。

停用 zcode/pi/旧Orca，原生同时一票的后续规则不变。#30/33/34继续卡住，#31仍是1901第一次退回，#17暂缓。

**下次同一Goal的接续点**：本次暂停仅限当前会话；用户在新会话重发原逐票提示词即按实时现场恢复，先接#31→#32→#35→#36已交回开发工作，不重做旧实现。代码仍未提交，须先限定提交同步、新冻结，再由独立方跑原票命令；#31只剩第二轮机会，卡住#30/#33/#34不自动恢复。具体文件边界与本地回执见上述检查点末节。

## 最新执行点（2026-10-16 20:29，按用户要求全部暂停）

用户最后要求“全部暂停，然后保存进度吧”，随后仅要求“继续总结”。**不等当前四票完成，不恢复实现、补修、重编或原生，不再领取新票。** 本节覆盖下方旧派单、zcode排期和“待派跑测”描述；详细现场见[全部暂停检查点](pause-checkpoint-20261016.md)。

- **实现均未提交、未冻结、未原生验收**：暂停前 HEAD=origin/main=`0d1fbef1fda5df94ce1ba41cd0e19dec3f745feb`。本次仅保存AGENTS规则和暂停文档，不把半成品当已接受候选，不新增通过/关闭。
- **#31** 仍为[评论1901：第一次退回修正](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/31#issuecomment-1901)。两个测试文件有未提交修正，无最终实现回执、无第二轮原生；第二次仍不过即卡住，不能第三次。
- **#32** [评论1902](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/32#issuecomment-1902)旧备单仍作废且从未跑测；新的CrazySpin DTO为未提交半成品，最新完整开发编译报 `tests/RealPlayBulletKingCrazySpin.cs:75 CS0052`，已停止，不继续修。
- **#35** mouth独立入口及接线已落盘但未提交、未验收；完整47源编译曾exit0，随后因#32 CS0052变为exit1。7项选项/序列化离线检查通过，无原生样本。**#36** 零发/压力分离修正为半成品；options 60/0、抽取回调引擎替身exit0，完整开发编译曾因#31当时匿名根Add报CS1502/CS1503，无最终重编、无原生。
- **卡住票不自动恢复**：#30[评论1890](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/30#issuecomment-1890)、#33[评论1907](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/33#issuecomment-1907)、#34[评论1908](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/34#issuecomment-1908)，均open。#35共用完整20 ring+1 mouth不等于#34独立通过。
- #35/#36后台代理已TaskStop停止；#31/#32精确Ctrl+C后显示PowerShell提示符，旧Dispatch已abandoned、Task为failed/cancelled:user pause，**不是原生失败**。用户所有PTY仍retained/user_takeover，未关闭、不冒称退出；#34用户终端退出未知。查无EtG/csc/dotnet/MSBuild/RealPlayProbe进程。
- 所有未提交/未跟踪文件保留，不整树暂存。`RealPlayProjectileInstance.cs`中#36仅一行路由增量，其余#33半成品不整文件夹带；runner混合hunk以后提交需 `refs #35 refs #36`。本地差异与23份测试文件身份见 `build/goal-ticket-sweep-20261016/pause-tracked.patch`、`pause-state.json`；这些不是原生冻结身份。暂停阶段无新增删除，local/、正式插件、资源、存档、配置及.codegraph未动，旧清理BLOCKED残留如实保留。
- **不再调用zcode**。下次仍可用相同Goal，先读本节、实时Gitea与git现场，不续旧Task/Dispatch。后续实现与独立跑测使用不同后台代理；实机同时仅一票，先提交同步再新冻结。#17继续暂缓；本次不推进#37或新一批。

## 历史执行点（2026-10-16 晚，Claude Code 会话因额度暂停）

本节覆盖下方旧执行点中 #31/#32 的「待派跑测」描述；其余旧记录仍是历史事实。下次会话用同一 Goal 提示词接续，先读本节。

- **#31 已贴「退回修正」**（[评论1901](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/31#issuecomment-1901)，第一次退回，保持open，只剩一次修正机会）。被测54827ce7/DLL `25F59EFE…DD0`，三条命令均exit1/FAIL_NATIVE；原生实际发出24发原版SmokeBullet并采到逐帧位置。三处夹具缺口：①证据JSON用 `fsSerializer` 序列化匿名类型只写出 `$type`（`tests/RealPlayBulletKingInstance.cs:441-461`、`tests/RealPlayBulletKingPattern.cs:197-208`），外层 `test_bulletking_homing_ring_pattern_native.ps1:83-104` 必然失败；②根脚本先 `Initialize()` 后登记（`RealPlayBulletKingInstance.cs:317-318`），同帧Fire记成unbound；③寿命检查要求每发活满600帧，把正常HitRigidbody判失败（`:359-363`）。**下一步：实现方只修这三处→新提交→重新冻结→全新跑测方跑原三条命令**；第二次仍不过即贴卡住了。
- **#32 旧备单3d139fd作废、从未跑测**：`tests/RealPlayBulletKingCrazySpin.cs:379` 同样匿名类型序列化（空JSON），第280行同类Initialize先于登记。须与#31同样修正后另冻新候选再跑测，不补记失败/通过。
- **#33 实现方中途被停，主工作区留未提交、未编译、未验证的半成品**：改 `tests/RealPlayBashelliskPressure.cs`、`tests/RealPlayProjectileInstance.cs`、`tests/projectile-instances/bashellisk-side-wave.json`；新增 `tests/analyze_bashellisk_side_wave_geometry.ps1`、`tests/test_bashellisk_side_wave_geometry.ps1`；另有g197遗留 `tests/test_bashellisk_side_wave_pressure.ps1`、`tests/test_bashellisk_side_wave_pressure_options.ps1`、`tests/test_projectile_case_wave_mutations.ps1`。目标：补完压力入口（Motion/Performance分离）＋A/B同机时钟的主客机同时间几何对照（误差/瞬移/额外回拉计数）。下次先 `git diff` 审阅，决定续写或丢弃，不要直接当已完成提交。
- **#34/#35、#36 实现方刚启动即停止，未产出任何文件**；对应worktree已移除。#34/#35可仿照#31库存原版根构造路线（实测能发弹），#36须先查g188为何0发/观察窗0.01s。三票都不要沿用上面的匿名类型序列化、Initialize先于登记、要求活满寿命三种写法。
- #30 维持卡住了（评论1890）。#17及伞票#4/#8/#23/#25不单独领。#37–#121尚无入口实现，按票号顺序领。#5–#22为同步组/记录类，排在专项票之后。
- 本会话写代码与跑测分开：实现与跑测都用 Claude Code 后台子代理，主控只负责提交、冻结与清理。实机同一时间只跑一个。冻结辅助流程：HEAD=origin/main且无已跟踪改动 → `tools/build_review_candidate.ps1 -RetainCandidate` → `git clone --depth 1` 到游戏根 `etgm-native-candidate-<短SHA>-<时间>` → identity.json写入 `build/issue<N>-<标签>-freeze-<时间>/`。
- 清理：#31证据290文件19920645B已核SHA迁入 `build/issue31-round1-candidate3-20261016-174315-evidence/`（含archive-map.json，迁移不算回收）；快照54827ce7共2055文件55001860B→0，快照3d139fdc（未跑测）共1764文件35072040B→0。旧 `etgm-frozen-issue30/31` 两树含local，仍BLOCKED未动。local/未动，无EtG进程。
- 同步：`3942ba5`（docs，refs #31 #24 #26）已SYNCED；本节所在提交另见git log。

## 最新执行点（2026-10-16 首批五张已定状态）

一票一轮，实时 Gitea 贴纸定状态，不取 #17/伞票，不加审计。**#24/#26/#27/#28/#29 均通过并已关闭**（评论1848/1845/1861/1865/1875），见 [批次01：身份/证据/未覆盖](batch-specialists-20261016-01.md)。

**当前并发分档**：实机（原生双端/真起游戏/Native）同一时间只允许1个，绝不并发；非实机离线入口允许多个全新zcode并行，各自独立票号/用例与全新build目录、各写各的票面，不覆盖产物。一票一轮不等于同时只能有一个终端。每张票每轮仍用新实例，完成结算后关闭并核退出，离线不能代替原生关闭条件。

**本主控接续#32**：原版普通CrazySpin1的238发顺序/末波速度8、真实资源与结束、独立8组重叠压力入口已实现接线，开发编译exit0/PS解析0，临时编译生成物957501B→0B；没有原生样本，不记通过。已提交冻结 `3d139fdc3f872ef4be9a8a0d7d96431b8b9ec890` / DLL `426B4A5855CDD09151AA4B4392AA70C627C8AABBB492781DDBB08A1501CEE1BB`，[首轮备单](issue32-round1-task-20261016.md)尚未派发；原生只读快照1764文件35072040B（未复制local/.codegraph）。后续按票号先#31、再#32领取唯一实机位。#30已挂起、实例已关；#31候选三已提交冻结54827ce7，下一步交全新实例占唯一实机位，旧备单未执行。

1. #29 新 zcode `task_5a26698fa676 / ctx_a9db8e32d8e5` 已结算并正常释放关闭，终端 `term_ceb5479b-54eb-4027-a33f-5f881d3372c3` 已核 `exited`；此前已完成的本轮实例均已关闭。每张票/每次重测重新创建 zcode，绝不复用。
2. #29 实际候选二已通过。旧未执行备单9份重复输入已退役408992B，412941B→3949B身份记录（加轻量退役回执），原 manifest 不改、`local/` 未动；不把未运行的候选一补记通过。
3. #30第一轮已由独立跑测方贴 **退回修正**，见评论1882：原生选择器未找到，没有弹丸/性能样本。原 zcode `ctx_c3b5ecede1c3 / term_2cb325df-0381-4e79-b64d-a91106f5d55c` 已结算、释放、关闭并核 `exited`。
4. #30唯一一次修正后第二轮仍失败，跑测方直接贴 **卡住了 / BLOCKED**（评论1890），保持open并挂起，禁止第三次重试；需用户决定是否突破一次修正上限。原生0有效弹丸/样本，4715a118/C0CA身份不改。`ctx_a5e2dffd67a5 / term_1635f034-65ed-431f-901b-2187c3694a34` 已结算、释放、按授权关闭并核exited；9条历史消息整批确认，待处理0。
5. #31候选三已提交冻结：源码 `54827ce77381167f46f140da413be6f9773b6f2c`、DLL `25F59EFE308E82F49819A835858660962FEEEEC3F3FBF8243BDF1F7B71D66DD0`，[交单](issue31-round1-candidate3-task-20261016.md)。去掉本票关闭条件之外的攻击菜单挂接前置，库存原版类/真实bank/Top/轨迹/碰撞不变；只读输入1765文件35081215B，无local/.codegraph。旧70039/4715备单从未测试，不以#30失败代本票结论；候选三三条原生命令马上交全新zcode。#32冻结备单不动，随后主控补#33压力入口。
   #30 R2已退役61340668B→0，删除复制输入58422231B，2918437B证据比SHA迁存（移动不算回收），映射见 `build/issue30-round2-20261016-165254-evidence/archive-map.json`；原manifest未改、local不动。4715旧快照不再可原样回放；旧R1两棵含local树仍BLOCKED。
6. 已按5张定状态写批次小结；后续仍每5张一次。已有退回贴纸最多修一次，第二次不通过由票面写卡住；卡住票不自动恢复。#23 本批只追加专项结论，不关伞票。

产品304源文件无本轮修改。#30修正仅开发编译923709B生成物已清零，没有本轮原生结论。旧#30/#31冻结树因含local而退役清理BLOCKED，没有绕过删除；两树剩余103542269B/103582745B。#30第一轮最小证据156文件3408722B已比SHA移入 `build/issue30-round1-20261016-154134-evidence/`，原manifest不改，移动不算回收。旧记录不是新待办。

## 当前执行方式：逐票定状态（2026-10-16）

当前用户任务覆盖下方旧接续：按 Gitea 开放专项票号顺序逐张收尾，排除 #17 与伞票。
交付为跑测方给出的「通过 / 退回修正 / 卡住了」，不是继续细化测量或新增审查条件。
#24 `enemy-scripted` 已领取，票型「只欠跑测」，独立 zcode
`task_d800ec6d608c/ctx_cb721f92a618` 已实际读任务书；终端
`term_3a850b46-6622-4b1a-afeb-7a6dc001c8cb`，只跑票面离线与原生命令。
冻结 HEAD/origin/main `359784a7f578101c4b6b7cc74e99d2279d19587d`，ProductPath
`local/issue4-20261016-041652853-6b3535e5/EtgMultiplayerMod.dll`，DLL SHA256
`327D4EED873AD13489B1B3B9E79C6E907135D5B7C2E05D0B0ED2A37CF8C5AC42`。
原生命令已实际启动，离线用例自报通过，最终贴纸尚未交付。
用户随后要求派发后继续下一票，不同步等候；#26 `enemy-stop-go` 已领取，票型「只欠跑测」，
独立 zcode `task_52debb432439/ctx_69adee3a26fe`、终端
`term_1ec00749-6581-4ef6-8e72-3156ca3f3ba0` 已实际读取
[本轮任务书](issue26-round1-task-20261016.md)。现在只核身份/准备，#24 释放跑测位后才获许可开测，
不以派发回执当开测、不同时启动第二张票测试。协调方在下一票自然检查点机械收贴纸。
任务与所有权见 [本轮任务书](issue24-round1-task-20261016.md)；本轮 src/tests/候选目录冻结，
遗留未提交测试不覆盖、不冒称清洁树，实际输入 SHA 由跑测回执登记。
主协调不做实现或独立审计；实现与跑测各用不同 zcode，不新增 dsh/OMP/pi/astra。
收尾机械按跑测贴纸：通过关票；退回只修一次再测；第二次未通过或缺外部条件转卡住、
写具体下一步并挂起不自动恢复，再领下一票；每五张写批次小结并同步继续。
增血按本轮用户修订等价正常难度验收，记录数值/范围，不改正式角色、不削弱伤害碰撞权限。
旧 g197 已 failed/operator_close、原终端 observation=exited；其遗留文件保留，
下方旧“进行中”不恢复为当前任务。

## 独立探索入口（2026-10-16）

用户指定的只读源码探索已补 #37-#76 共40张开放票，见
[源码发现索引](issue23-source-discovery-20261016.md)及同名JSON。
28个具名行为与12个组件资源线索分别注明边界；测试ID只是待实现设计，
不是已接线用例或原生/性能通过，不增加原台账7个可执行源码用例的统计。
同步修复仍由另一会话推进；本批不改变其派单/文件所有权，
不自动成为 #25 的前置，不恢复 #17。选取后续原版专项时可从本索引取具体实例。

## 先读：不要再钻牛角尖

2026-10-16用户最新纠偏已原文写入[AGENTS.md](../../AGENTS.md)：
主路径已经足够判断时，不再把局部边界、没人要求的特殊情况及其二次/链式反应
扩成整个任务，不在计划和审查里不断追加条件。
发现自己又在把范围推向更严密时，直接承认“我在钻牛角尖”，先放下该细节，
去看更重要、尚不存在的基础能力，不解释细节为什么也重要。
这覆盖下方旧接续及g166/g167原派单中自行扩大的边界清单；先收束必要主路径，
不为填平旧清单继续深挖。未覆盖如实记录，不冒充通过。

## g197当前任务：补#33独立压力能力

基线`359784a7f578101c4b6b7cc74e99d2279d19587d`。
复用已有BashelliskSideWave1真实资源、单次发射、40x30场地和双端握手，
实现可独立运行的重复齐射压力入口，分离Motion与Performance，不改原版运动或减少弹数。
任务书`local/issue33-pressure-g197-zcode-20261016/task.md`；
zcode `task_c2d069f9e7c6/ctx_53a8bc805040`已实际CodeGraph读源，
终端`term_ea55966a-cb6e-4056-863a-f33fe454783b`，开工已核；
运行时随后标记`retained/user_takeover`，Dispatch仍在执行，不强关或重启。
主协调只做聚焦核验和原生观察，不新建资源扫描或边界矩阵。
g196是无进展停止点，不重复启动其扫描；#39和g195细节均不是本轮前置。

## g196停止点：不再扩展资源扫描

基线`d9a4b56fc995d44d09a161fce7e513fc7744968f`。#39派单再次陷入离线资源调查，
没有产出入口代码，主协调已承认在钻牛角尖并收住；不是实现或验收完成。
zcode `task_c7011b5826b1/ctx_a347c4d42003`在主协调interrupt后退出130，
已failed结算、release=closed_exited_terminal，原终端确认exited，无待释放项。
没有重启或替补；`helix-inverted-phase`仍不可运行，#39开放，不增加通过数。
任务与失败记录：`local/issue39-helix-g196-zcode-20261016/`。
build同名目录清理被策略拒绝，28文件678041B原样残留，BLOCKED，不重试。

接续回到#23/#25主线及已有真实资源入口，不把#39离线资源闭合作为前置，
不自动恢复这一轮扫描、g195空回合、A未导出、驻留步或旧边界矩阵。
后续实现仍用zcode；产品仍g179，本轮src/tests未改、未运行新实机，Goal未完成。

## g195已取得局部队友样本，不再打磨普通枪弹夹具

原`task_47566587697f/ctx_f4425d8e9baa`已交付结算，delivery已ack。
同一zcode的`task_231697e9a1c0/ctx_7bdd7f64252f`仅补forceAimPoint接线，
也已worker_done succeeded、release=closed_agent_terminal，原终端确认exited，
跟进delivery已ack，无待释放工作者，不重新派单。
主协调独立选项29/0、场地101/0、观察40用例483/0；观察6生成物已清，
旧options/实例场地红项保留，不升级为新前置。

g194同g179/default/Motion、Count12脉冲、15秒、legacy和FixtureArena已运行，
B在进层时FRAME_HEARTBEAT_STALLED，双端无用例结果/帧表/轨迹TSV。
两端已退出，FAIL_NATIVE/childExit1；native22474124到3419093B、
132删除/81保留逐项核同，正式5文件不变，Analytics差异与恢复备份保留。
不原样重跑，不把加载内部研究扩成主线。

g195仅改用既有single/Motion，其他输入不变，已实际在同一场地完成双方轮流开火。
A/B实际发出6/5发，对端记录全部对应ID且均排空；B第12回合无产弹，
FAIL_NATIVE/childExit1保持，不追加空回合审查或放宽断言。
B有效轨迹2135行，5个本地/6个队友ID；A仅缓冲1791行、未导出，不补跑追齐。
独立复算B队友476个位置无反向步进，131组收包前后位置改写0，
但有驻留步且没有A源端逐帧，不作完整流畅、默认性能或#25压力通过。
原始phase2双方各911帧、15.2043687/15.1994202秒，p99=21.344/23.0035ms，
最大26.9167/28.3015ms，普通枪弹峰每端本地1/队友1。

两端已退出并即时清理：native22520782到3363404B，
185删除/93保留逐项核同，正式5文件不变，Analytics差异与恢复备份保留。
输出`build/issue23-native-g195-teammate-single-motion-20261016`，
分析JSON SHA256=`29643ECC75668201318D181274A1A15FA957341EF33B4D82B0525A36FDEA7E74`。
详见[g195记录](issue23-projectile-motion-20261015.md#g195普通队友弹单线程诊断)。
普通队友基础入口已存在，下一步从当前Gitea选择尚无专项能力的高级弹种继续；
不要按旧清单回头修采样器、空回合、A未导出或追加边界矩阵。
单线程不能替代默认性能或掩盖g194失败。主协调独占原生/docs/Issue/Git，
不新开dsh/OMP/pi，#23/#25/Goal开放，#17暂缓。

## g192接续：圆环轨迹已取得，补队友主路径

g192已运行既有default/Motion、512乘5波、15秒及FixtureArena，不再重做此轮。
同一g179产品，A/B46964/30784已退出，childExit0；
双端实际场地、四次重叠、完成交换及排空成立，仍为REVIEW_REQUIRED。
既有分析器已成功导出`build/issue25-native-g192-default-arena-motion-20261016/native/ring-analysis.json`，
SHA256=`A88AFDDFB6DB7A0967FA9293BB2E9C6597E5122310DA6A6F18A096426AD672F2`。
双端各100000行、每阶段最多24状态；A/B确认69/23个圆环ID，抽样反向0/0、
偏大步进0/23，不称完整阵列或全时段通过，不逐个细分这23次步进。

原始phase2为890/902帧、15.0491790/15.0489417秒，峰1535/1454，
p99=42.5473/23.6189ms、max159.3773/76.7069ms、超过50ms为6/2。
2560目标均收包、创建2559，创建p99=267.63ms；不追ID386，不以Motion替代g191性能。
已一次清理native73929519到54903124B，163删除/94保留逐项核同，
随后仅新增4080B分析结果；正式5文件不变，Analytics差异与16089685B恢复备份保留。

接下来补仍缺的队友弹幕实机主路径：复用现有真实玩家发射、确定性场地和Motion队友通道，
先取得本地射手与远端队友的真实轨迹，再按证据改产品。确有缺失的独立驱动交zcode实现，
不要把普通玩家弹伪装成敌弹世界通道，不增加没人要求的特殊情况或反射边界。
当前无实现工作者，未新启dsh/OMP/pi；g179未永久部署，#23/#25/Goal开放、#17暂缓。
完整身份和边界见[g192记录](issue23-projectile-motion-20261015.md#g192同场地默认线程圆环轨迹)。

## g191接续：默认性能已有样本，继续取得同场地轨迹

g190显式`-FixtureArena`接线已交付，主协调独立场地选项92/0、实例选项216/0、
观察回归40用例483/0，六输入稳定；不要重做场地、准入或旧字符串锚点。
zcode `task_26255983ada6/ctx_bc48b5538a64`已结算释放，
原终端`term_5fb0b007-c2a3-4b19-823b-abf79f3dd80a`确认exited，delivery已ack。
没有本轮活跃实现工作者；任务书及报告保留在
`local/issue25-arena-g190-zcode-20261016/`，路由和输出目录偏差不抹去。

g191同g179、default/Performance、512乘5波、15秒script-overlap及FixtureArena，
双端实际进入T00ARENA33，五波、四次重叠、完成交换和排空成立，childExit0。
原始phase2 A/B为900/902帧、QPC15.0486114/15.0482658秒、峰1536/1262，
最近秩p99=40.8897/23.6206ms、最大77.4805/73.9394ms、超过50ms为6/1。
2560目标均收包、客机创建2559，收包至创建p99=133.05ms；不追未创建ID386的下一层。
这补上了默认线程性能样本，不是无卡顿、全几何或队友通过。
原始输入/数据在`build/issue25-native-g191-default-arena-performance-20261016`；
case-result SHA256=`35C688D8EDCA476F6DB4DA8D5D0530AE8CF8317552A78628B2414A14F4DF4DC5`。

下一步直接用已存在的同一入口跑default/Motion、512乘5波、15秒及FixtureArena，
由主协调取得两端圆环轨迹，沿用缓冲采样与已修正的目标/波次分析器。
本轮未启动下一次测试；测试前仍核实际HEAD/候选和新输出目录。
不为摘要秒数字段、单个短命目标或二次/链式条件再改采样器；不把加载驱动调查
恢复为前置，不重跑#36零样本入口或#17。实现需要改动时才派zcode。

g191已退出并一次清理native22521437到3493694B，163删除/90保留逐项核同；
正式5文件不变，Analytics新增8条/元数据3条及16088513B必要恢复备份保留。
g190观察回归6生成物已清；其local原记录292745B未删，旧BLOCKED不重试。
产品仍g179未永久部署；g189自然层加载失败保留，#23/#25/Goal保持开放。
详情见[g190/g191记录](issue23-projectile-motion-20261015.md#g190g191确定性场地接线与默认性能样本)。

## g189检查点：默认线程自然层加载失败

当前产品仍g179，304源、DLL SHA256
`327D4EED873AD13489B1B3B9E79C6E907135D5B7C2E05D0B0ED2A37CF8C5AC42`，
未永久部署。g186/g187已独立回归19项检查/6用例/1对照/0失败、options60/0，
六输入稳定；已结算释放，原终端exited，两delivery已ack，没有本轮活跃工作者。
不重做默认Bullet、选择器或旧g184阵列分析，不再细分那23次偏大步进。

g188已实际找到普通红霰弹的顶层ShootGunBehavior选择器并生成actor/bank，
但目标弹观测0/5，B无副本，完成交换失败，FAIL_NATIVE/childExit1。
请求15秒不等于有效观察15秒；A约0.05秒内已有完成收据。
先放下该发射入口下一层，保留失败，不再追加特殊情况或审查矩阵。

g189已按现有入口执行当前g179的default/Performance、512乘5波、
15秒script-overlap；B在WAIT native floor 1后FRAME_HEARTBEAT_STALLED。
双端帧表0行、没有projectile-case结果或phase2，默认重压力样本仍不存在。
两端已退出，不重复原命令、不切single冒充默认性能。
本段是g189结束时的失败检查点；日志和小型stall.dmp仍保留，不原样重跑。
后续已由g190/g191复用确定性场地取得默认性能样本，见上节，
不再把加载内部调查扩成主线前置，也不向选择器或#17扩展。

两轮原生已即时清理：g188 21934815到2936166B、160删除/94保留；
g189 22395011到3417367B、131删除/79保留，逐项核同，正式5文件不变。
Analytics实际差异及两轮恢复备份保留，不称隔离成立。
g186/g187四个离线目录的20份重复源94702B删除被策略拒绝，
28文件99289B均仍在，BLOCKED、不重试、不换删除方式。
详见[g186至g189记录](issue23-projectile-motion-20261015.md#g186至g189正常选择器结算与默认性能加载失败)。
后续只派zcode，主协调独立核实和同步；#23/#25/#36及Goal开放，#17暂缓。

## g183 检查点：已有轨迹，不再打磨采样器

g182已独立回归188/0、结算释放并确认原终端退出；不重新派发。
g183同g179候选、single/Motion、512乘5波、15秒script-overlap实跑结束，
双端100000行均完整导出，childExit0、外层REVIEW_REQUIRED。
目标创建2559/2560，收包至创建p99=402.07ms（g180旧采样3743.69ms）；
A/B长帧仍6/1，最大158.7449/82.6874ms，不是流畅或默认性能通过。
产品仍g179/`327D4EED...F8C5AC42`、未永久部署。

当时派出的g184现已交付并独立验收、释放，详见上节，不再按旧派单等待或重做。
非目标ID19已从拟合中筛除，305有效圆帧、圆心约(175,21)；
相邻间距已按真实wave/ordinal配对，成功结果写入全新的native/ring-review.json。
不扩大采样、池化、异常链式边界，不恢复#17。

g183清理native75273093到56001675B，160删除/97保留逐项核同；
正式5文件未变，Analytics差异和16089685B恢复备份保留，不称隔离成立。
后续分析产生的新必要结果另记，不篡改清理回执。#23/#25/Goal及特殊实例仍开放。
详情见[g182/g183记录](issue23-projectile-motion-20261015.md#g182g183缓冲采样交付与原生对照)。

## g181 接续：先去掉 Motion 采样热路径，再判断创建延迟

g181沿用g179候选及同负载single/512乘5波/15秒script-overlap，
只用现有Allocation、不写逐行Motion。原始目标创建2559/2560，
收包至创建p99=170.95ms、最大186.01ms；g180为3743.69/3753.23ms。
g180的Motion在客机frame1254封顶，下一帧起创建明显加快。
这支持先处理采样干扰，不支持直接改产品预算或声称默认性能通过。

当时zcode g182 `task_949441992902 / ctx_8131392469f0`已实际读源，
终端`term_3603df63-03a8-4d13-9a0a-e70d10b4cc4c`；
只拥有`tests/RealPlayProjectileMotion.cs`及新增两份聚焦回归。
任务书`local/issue25-motion-buffer-g182-zcode-20261016/task.md`：
采集数值快照、结束导出，列/时间/100000行与24状态/90秒上限保持不变。
现已完成主协调独立回归、真实probe编译与g183同配置Motion实机，结算退出见上节；
不重复派单或恢复本段旧接续。
不增加池化边界、异常链式矩阵或恢复#17。

g181已退出并即时清理，native39591606到20325411B，160删除/103保留逐项核同。
原始phase2 A/B892/899帧、峰1536/1308、超过50ms为5/1，仍不是性能通过；
正式5文件未变，Analytics差异及16089685B恢复备份保留。
详情见[g181记录](issue23-projectile-motion-20261015.md#g181观察模式对照与motion热路径)。
产品仍g179、未永久部署；#23/#25与Goal保持开放。

## g180 接续：池化已存在，处理最初几波创建等待

g179已结算、释放并确认同终端退出，delivery已ack；不重新派发g178/g179。
主协调独立创建回归23/0、运动回归18/0及304源全量构建通过。
当前源绑定候选`local/issue4-20261016-041652853-6b3535e5/EtgMultiplayerMod.dll`，
SHA256 `327D4EED873AD13489B1B3B9E79C6E907135D5B7C2E05D0B0ED2A37CF8C5AC42`，
已用于g180、未永久部署。g137只保留为改动前对照，不回退。

g180与g177同为single/Motion、512发乘5波、15秒script-overlap；
已用原始objectId与网络id核实19个客机对象复用，不再为池化扩展边界审查。
2560目标仍有342发未创建，收包至创建p99=3743.69ms；第0/1/2波创建p99分别
3752.90/2287.53/438.86ms，第3/4波为20.10/70.04ms。
下一步聚焦这条最初几波的创建等待，不把全部延迟归因于池化，
不以调整配额、少发弹或隐藏特效凑通过。先用已有事件和产品主路径判断。
原始phase2 A/B867/898帧、峰1534/1090、超过50ms为9/4，卡顿未解决；
轨迹每端100000行封顶，不能当全量几何或默认性能通过。#17继续暂缓。

g180两端退出，native75082195到55825527B、160删除/97保留独立核同；
正式5文件不变，Analytics差异及16089685B恢复备份保留。
详见[g177至g180记录](issue23-projectile-motion-20261015.md#g177至g180池化主路径已接通)。
g178早期失败原始回执已删，不补造；报告已原样移回任务目录。
实现继续用zcode，当前没有本轮实现工作者，Goal保持开放。

## g176 接续：没有新的默认性能样本

g176的default/Performance、enemy-ring、512发、15秒、script-overlap在
`WAIT native floor 1`后被`FRAME_HEARTBEAT_STALLED A`终止，未到phase2。
两端已退出，128项运行副本已清并逐项核验；保留79项3349150B必要证据，
另留16088513B恢复备份用于Analytics元数据变化。没有新产品改动或工作者。
不重复相同失败启动，也不将它当g171的性能对照；主线仍为下面的可见生成路径。
详情见[g176记录](issue23-projectile-motion-20261015.md#g176默认性能入口未进入测量)。

## 当前接续：g171 已复算，先处理可见生成延迟

本轮起始同步基线`5e1635dcd2bd88708ddbaf55898b342dcf22bb6c`，产品仍g137。
g170已结算关闭，主协调独立完整编译42源/18引用通过、观察回归40/483/0，
随后g171确定重叠+C1原生双端已跑完并独立复算。
A/B phase2 893/900帧、QPC15.048/15.047秒，峰1536/1211、长帧6/1。
C1为2265组匹配查询/回复、每端每组两次解码，不是4530组网络请求，也未证明长帧根因。
客机收包至可见创建p99约169ms、最长约185ms，优先处理这条与阵列直接相关的主路径；
轨迹和不带分配观察的性能仍需分别测量。不要重新派g170，
不为summary中的计时字段偏差或未要求的反射边界展开新任务。

g172的#36单波未启动游戏：`$VolleySize`外层未赋值导致
`Missing an argument for parameter 'ProjectileCount'`；保留原FAIL_NATIVE。
g173已结算关闭。g174新目录实跑已接到发数5，但A加载层时FRAME_HEARTBEAT_STALLED，
未到五发测量，两端退出；不重复原样启动，也不重新扩大场地审查。
g173回归的手工注值/大小写误判已由g175仅修该段，主协调独立options60/0、四输入稳定，
已结算释放、原终端退出、delivery已ack，没有活跃实现工作者，不重新派g173/g175。
g174清理22639816到3744171B，128删除项不存在、80保留项核同。
g172无用备份70文件16089685B清理受工具策略阻止，BLOCKED，不换方式重试。
本轮详细身份、数据、失败及清理见
[g170至g175记录](issue23-projectile-motion-20261015.md#g170至g175真实重叠与c1内容已取得36尚未进入测量)。
保留用户原有未跟踪工具；五发不充当重压力通过，#23/#25/#36及Goal仍开放。

## g170 派发时的基线与范围（已结束，不重新执行）

当前HEAD/origin/main/Gitea main=`2aa26be2ecbd14bd03a6a836fce863e79f4f70a8`加未提交测试；
产品仍g137。g169已接好#36的真实runner清单/场地准入/参数，
主协调独立选项检查49/0、三个绑定true；工作者报告的完整编译待最终输入稳定后独立复跑。
不要按下方旧段重新派g166/g167/g168或重新调查#33场地。

先处理已核的真实调用缺口：#25的B没有source，却进入A波次循环；收据未跨进程传递，
Barrier只有ready文件。#36同样让B等待不增长的本地波数，overlap还会读取空actor。
原作者同一zcode现为g170：`task_6353b8db7eb0/ctx_6ac3e267506e`，
终端`term_f9badde7-8089-4606-8974-09b824021092`，实际Cases/Wave/fixture读源已核。
任务书`local/issue25-client-path-g170-zcode-20261016/task.md`及补充msg_16dded8d225a
明确Cases/Wave/回归、必要Probe和RedShotgun文件所有权；主协调不交叉编辑。
只补真实A发弹/B观察/完成交换，加一条正常双端回归，不追加边界矩阵。
交付后主协调独立完整编译，直接运行#25确定重叠+C1观察，再运行#36单波。
保留碰撞/伤害/视觉，100血仅夹具；25发多波不算大量压力验收，整票满足才关闭。

## 离线结论更正与结算

g166最终R2仍39用例/470检查/0失败，输入稳定，但抽取循环绿色未覆盖上述真实调用；
此前“双端离线主路径接受”过宽，现更正，旧结果不改写。
R2六生成物196127B已清并核无，四必要文件61220B；详情见
[主审更正](issue25-g165-review-20261016.md#g166最终输入复跑与双端入口更正)。
g167正常C1离线20/0/1未覆盖接受，仍非原生/性能。
g166/g167均已worker_done、release=retained/user_takeover/processAction=none，
Delivery均ack，保留用户拥有终端、不强关。g169已settled并复用给g170，
delivery_bb901548eb15已ack，实际报告`build/issue36-g169-probe/report.md`。
不得恢复旧边界清单；#23/#25/#36与Goal开放。

## 最新断点：两路 dsh 已关闭，zcode g166/g167 实际开工

g164/g165均已结算、release及独立确认exited，Delivery均已ack；
用户要求的切换条件已满足，不再启dsh/OMP/pi，也不恢复旧astra监督任务。
新zcode g166（task_59c50b704901/ctx_659f774a178a）修真实波次驱动；
g167（task_42979207a2e4/ctx_2552ff56be92）修包观察器及独立候选引用编译。
已见各自实际读源/证据及SHA核验，不只input_accepted；禁止重复创建或交叉编辑。

g164仍拒收：A五波2560后退出，B推进1200次仍不结束；Unity帧不等于原生tick，
计划寿命不证明实际重叠，缺load-complete及末波寿命等待。需要保持默认线程
Performance入口，只禁single Performance；保留runner已恢复的BOM/行尾。
g165主审41源/18引用C#5独立编译12错误/sourceStable=true，自报16项同程序集
离线通过不能覆盖。本轮先补独立编译与正常C1观察；解码内部异常、嵌套等
扩展边界只记录未覆盖，不继续加码或作为本轮结算前置。
双方容量接口固定默认8192/合法16..65536，由g166转发、g167解析，不增加Performance观察。
两路初始直接Bash只读路由偏差已要求纠正，后续核PS7实际执行，不改写旧偏差。

证据见[g164主审](issue25-g164-review-20261016.md)和
[g165主审/zcode接续](issue25-g165-review-20261016.md)。
先审真实执行回归及联合编译，才用g137做有区别的原生诊断；草稿不得进实机。
全phase2/实际负载窗口分开，解码不等于业务接受，跨GC不等于暂停。
主协调两份必要复现分别22057B/31705B，无磁盘程序集或临时源；
g165旧重复收据的额外审查先放下，不声称已删。#23/#25及Goal保持开放。

## 代理切换（2026-10-16 用户最新指令）

现有 dsh 完成原任务后改用 zcode，不新增 dsh；本轮 g164/g165 已结算关闭。
此后的实现与核实分派统一用 zcode，旧“只用 dsh/OMP”的接续不再有效。
本机 `G:\ZCODETUI\bin\zcode.cmd`，帮助版本 `0.16.9`；已启动g166/g167，
实际文件所有权以上节及各自任务书为准，下方旧dsh在执行段不再作为当前排期。
后续通过 Orca 监督流程派发，并核实际读源/日志等开工证据；启动失败记录原错误，
不自动回退 dsh/OMP 或重复创建。`dsh-ops` 仅供现有 dsh 收尾，不移植为 zcode 要求。
pi/astra 本轮保持停用，不轮询、干预旧监督任务，也不因代理切换重做已完成检查。

## 最新接续（2026-10-16）：g164/g165 尚在实现与主审

Goal 仍为弹幕流畅一致、重压力不卡顿，每种特殊弹幕独立建票与专项测试，通过后关闭。
重新 fetch 及读取 Gitea 后，HEAD/origin/main/Gitea main 为
`5c87aa30f1b35031de26e267b4a608b920fa4bb3`；产品仍 g137，
303源/8009227B 逐项核同，DLL `10C46F06...D4C10ACF` 未永久部署。
用户明确 pi/astra 额度已耗尽，本轮不启动、不派单、不轮询或干预旧监督任务，
不等待外部复核；下方四路 pi 段为历史，不恢复执行。#17 继续低优先级暂缓。

原 dsh g164（`task_9f748ae1770a / ctx_ca0179ab3a18`）负责双方 phase2-ready、
独立原生脚本 tick 调度及真实重叠；g165（`task_ecb054072aac / ctx_b795aec2a902`）
负责包调用 serial/Unity frame/QPC 和实际解码 Kind/ID 的只读观察。
两者均已有实际读源/日志证据，尚未结算。主审已退回 g164 的 Unity 协程帧冒充
script tick、理论寿命冒充实际重叠及 B 端不结束草稿；不能据未审初稿做原生。
保留 legacy；script-overlap 固定五波，Count 为每波数量、90tick间隔/180tick寿命，
Seconds 是最低墙钟观察时间，不截掉波次；B 必须等真实 load-complete 才离开 phase2。

下一步审实际驱动、独立复跑新回归及既有采样/选项/回执门，结算关闭工作者，
再用源绑定 g137 做有区别的原生诊断。全 phase2 与实际负载窗口分别计算帧分位，
解码成功不算业务接受，跨 GC 的完整调用不算 GC 暂停。每轮即时核验清理并同步
明确路径；single/Allocation 不作为默认 Performance 或特殊弹原生通过。
g163 合成包的17检查与5000次5112B/次测量已核，不重跑、不称实机根因。

## 外部只读复核通道（2026-10-15 用户新增）

实现仍用 dsh；临时 pi/astra 只读通道慢且额度随时耗尽，不阻塞主线，用完即停。
用户最新要求四路并行，由一个专职 dsh 管理。监督任务
`task_1d71f25c4f3b / ctx_e52881e82dea` 已实际开工，
目录 `local/astra-controller-20261015-202100/`；四路为 #33证据续接、夹具真实性、
20字段源码待核清单、六个诊断用例覆盖。各路开工及退出以独立回执为准，
不以已派单或活PTY计已执行；监督者不能代主审采纳结论。
首单 #25 g144 已按“astra + 主协调独立核验”接受70.3434/76.0954ms空白及静态边界，
没有接受GC暂停或根因判断。原 #33 TUI 因工具参数变成空格串只返回PARTIAL，
已保留并关闭；续接同session，20:52:59原截止不重置，不算额度耗尽。
真正交互 pi 必须在 Orca 当前工作树；不以后台 `-p` 和日志壳替代。
仅允许各自任务目录输出；TUI捕获标明来源，不声称缺失的实时stdout或退出码。
有出处并经主协调独立核验后才可进入 Issue/台账。完整边界见 AGENTS.md。
耗尽仅以模型实际返回 `Budget pool` 判定，限流、超时、其他错误及引用标志均不算；
旧启动器的额外错误匹配不能沿用，原回执保持原样，需要更正则另记独立复核。

## 最新接续：g160至g162，长帧仍在，实际负载不可混比

接续 `6bbe0fe19fdf7591a5a5d013591a099091f5aed1`，产品仍g137/`10C46F06...D4C10ACF`，
没有新增产品修改或永久部署。g160主审真实观察成员/Harmony离线23用例、394断言、
0失败；g162只精确化观察器尾段三行注释，与g161冻结源的2804个可执行token完全相同。
g159/g160/g162均已结算关闭；上述专职dsh另行管理四个pi，不是新的产品编辑者。

g161 single/Allocation、512弹乘5波：A/B实际峰512/512，phase2共1868/1729帧，
p99=16.2179/16.9126ms、max=84.9653/103.9686ms，超过50ms仍3/2帧。
全帧2816/2565连续、heap53641/61732，边界次序错误/drop均0。
实际transport全表max3.8831/2.1945ms；B的phase2最大1.4981ms，不能混用。
A5024的74.2722ms空白位于Pump.finalTick到Sync.prefixTick之间，外层Update跨GC；
B3756的Pump为95.0114ms跨GC，都不是独立GC暂停计时。
A5587/B4151同QPC区间无GC长帧主要在已记录Update之前，不能只归因弹丸同步。

新确认两个测试口径缺口：g144波次重叠、峰1021，g161没有重叠、峰512，
所以不能据两轮max变化宣称同压力优化。B未记replica_created的19/403/1939中，
19源寿命3.23521秒，不能一概归为短命弹；B2847在phase1已调用九次创建，
而事件观察门要求phase>=2。尚无逐ID关联，不能直接断言那一颗就是19。
下一步用确定性真实路径专项覆盖双方进入phase2后才发弹、持续重叠的实际负载，
并按已缩小的区间区分产品调用与观察器尾部；不原样重复压力或扩展#17。

g161清理39006594到19979385B，156删除/90保留；66冻结输入及正式五文件核同，
游戏已退出，Analytics差异及16089684B恢复备份保留，不称隔离成立。
g160六生成物已清，146468到33185B，含回执41418B。
下方g155/g157与g144是历史检查点，不覆盖本节。#23/#25/#33及Goal均开放。

## 最新接续：g155/g157，覆盖下方旧检查点

当前 Goal 不变：**让弹幕流畅一致、重压力不卡顿；每种特殊弹幕独立建 Issue 和专项测试，通过后关闭。**
只用dsh，任务结算后释放并核对退出；用户已授权关闭返回
`retained/user_takeover` 的本次已完成dsh，不操作无关或仍执行的终端。
用户最新要求dsh优先使用已安装的`dsh-ops`专用接口，不以手写PowerShell替代
插件已有能力；此项覆盖旧派单的全PowerShell要求。文件工具优先，短命令可用
`ops_bash`，Windows原生操作和现有`.ps1`入口用PS7/禁profile；原清理安全边界不变。
#17保持低优先级暂缓。实机是症状诊断，允许倒地、夹具增血，罕见场景使用确定性专项。

当前接续 `1c2f1653b6d346224f072406d8d5e1fb0d034493` 加本阶段测试改动，
产品仍g137、303源/8009227B、digest
`52A8B3BAFED1D6AB7329A824D54E7D94A7247FE56E26480222486D96D362CB26`，
候选 `local/issue4-20261015-142001018-f89dd048/EtgMultiplayerMod.dll`，
SHA256 `10C46F061C14C4F5512A9A2CDF08C087CA86618F2AE8AC515E8CA129D4C10ACF`。
已用于g143/g144/g149/g151/g155，未永久部署，不再按旧“未实机”状态接续。

- #25：g141观察器20用例/245断言/0失败；g144新候选512弹乘5波，峰1021/849，
  p99=16.2969/16.2980ms、max139.8263/83.4022ms，仍3/1帧超过50ms。
  全帧2626/2565连续gap0、所有drop0；single/Allocation只是诊断。
  原生首次/重叠创建仍慢，另有70.3434/76.0954ms空白跨反射传输和观察器边界。
  g147只读复算已结算；未定因。下一步只补实际transport和观察器自身的低开销计时，
  覆盖这段空白，不泛加GetTotalMemory、不原样重复压力或恢复#17完整任务。
- #33：确定性场地已解决，不再重跑场地碰运气。g148重复空原型清理门132/0；
  g149原生Awake私有方法解析失败、0发弹；g150共用真实解析方法146/0及十一负控。
  g151真实两发到tick212，但原观察器各误报一次起飞跳变，原FAIL_NATIVE保留。
  主审复算1422个相邻同弹对均为上一预测位置逐轴取整到1/16，不把物理追赶套进脚本tick。
  g154实际观察方法38/0，三AST负控检出；脚本0.05余量不变，刚体核当前/前次合法预测。
- g155新原生：两弹各667条profile、0速度不符/0源端跳变候选、各2真正反向阶段，
  tick212后script_vanish；双端ID/场地身份相符，A/B帧表1332/1387、drop0。
  外层NATIVE_OBSERVED_REVIEW_REQUIRED、childExit0，不是完整原生或性能通过。
  先用现有轨迹做同时间主客机几何比较，再决定新实机；本弹压力尚未运行。
  g157元数据/关闭门16/0、原生options216/0、源码26/0，native=review_required。
- 原版仍55待核分类、7源码确认记录、资源1、原生/压力/完成0；其他六个原生入口
  尚未接入，不能按断言数或夹具场地成功关闭Issue。

g148/g150生成物已即时清理，g149/g151/g155 native分别降至1977484/3617459/3544572B；
g155的158删除项不存在、89保留项逐项核同，67输入/正式五文件未变、游戏已退出。
Analytics差异和16089099B恢复备份保留，不称隔离成立；旧local/BLOCKED不重试。
g153/g154六个内存测试目录仅保留轻量JSON，g157仅4578B结果，无可删运行副本。
g146/g147/g152/g156均已结算并关闭，无活跃工作者。g146覆盖/删除历史失败的缺口
不补造；g156越界用bash写删临时脚本，当前已无残留但峰值未知，不记0生成。
完整事实见[当前记录](issue23-projectile-motion-20261015.md)。
下方是旧接续与检查点证据，不覆盖本节的候选运行状态、代理选择和任务排期。

## 当前排期覆盖旧接续（2026-10-15 用户最新指令）

当前简短 Goal：**让弹幕流畅一致、重压力不卡顿；每种特殊弹幕独立建 Issue 和专项测试，通过后关闭。**

集中 #23 弹幕流畅与压力性能：队友末态、脚本敌弹位置轨迹、密集弹幕和高级特效。
#17 为低优先级、暂缓，不从下方历史待办自动恢复；保留实现，只做当前改动必需的兼容回归。
除用户重新排期或有直接证据阻塞 #23，不追加反射边界研究和成套复测。
用户最新要求后续核实改交 dsh，不再新启 OMP；已启动的 OMP 仅结算交接，
再按监督流程释放。此前“只用 OMP”的排期已被覆盖，dsh 启动失败不自动回退 OMP。
g131定向核实、g132空态测试
均已结算、释放和ack，无活跃编辑任务；原两个保留终端不操作。
g131只接受精确帧对应和静态线索，不接受空表/14对象/52分钟堆积/首波全在插件外推断。
g132报告的replay-only 0B当时未实际测量，主审g135已补测为200000B、
g136修后0B，不采纳旧报告的过时结论。g125的heap残差归因/排除观察器等仍未接受。
g97报告的“转储无栈、无调试器、必须重跑”已由主协调独立核查否定，
报告结算不等于结论接受；不重复派发同一核实。

当前原生测试是诊断，不是两层/通关验收；角色倒地允许，已取得症状证据仍有效。
需要更久观察可在夹具增加血量并记录，不取消碰撞/伤害。罕见场景使用专项脚本，
不反复闯关碰运气。性能测量与逐弹详细观察分开，记录负载及帧耗时。

当前保留四样本位置历史、末态冻结、换帧Collider清理、UDP接收缓冲及弹丸LE写包，
新增按首次收到时间统一创建、活owner模板回退、共享4ms预算/成本估计和128数量硬限。
g137从`aecf6ecad0d4e96abacc3183348762c9b17047dc`加四处空态Count守卫后全量编译：
303源/8009227B、63PNG/17引用，加五个入口/工具/编译器/PS身份共388项独立核同；
protocol132，未永久部署、未实机运行。
候选 `10C46F061C14C4F5512A9A2CDF08C087CA86618F2AE8AC515E8CA129D4C10ACF`，
源digest `52A8B3BAFED1D6AB7329A824D54E7D94A7247FE56E26480222486D96D362CB26`，
路径`local/issue4-20261015-142001018-f89dd048/EtgMultiplayerMod.dll`。
爆炸空视图在脉冲/日志之后返回，空pending只跳过快照而继续replay；
空音频清理/inbox返回，非空ToArray、重入/重试/独立Clone保持。
g135旧17/5到g136相同fixture/runner17/0，六项5000次普通CLR分配测量均降0B；
19输入仅四产品源不同，普通入口拒红、AST门8个内存正负控通过。
不重做已通过的空态测试/全量构建，也不把有限CLR分配当Mono/FPS收益。
0x30形状校验不再复制inner，GUID读取不创建临时数组；handler独立副本、
身份/来源/楼层门、运动/创建调度/伤害/碰撞/视觉不变。
g128候选`17C1DEC6...F65FDCE`仍是g130/g134实际运行的对照，不能改写成g137结果。
g126a旧产品19/3到g127同断言19/0，有限路径5000次线程分配12320000到5960000B；
g129实际候选非0x30入口78/0及两个Cecil负控均已结束，不以此代替原生性能。
g92创建20/0、g93运动18/0、
g94必要兼容225/0、g88预算三套normal通过及负控检出均已结束，不因旧接续重跑。
g86的225/56、g87a预算失败、g91的20/1保留；R4旧PS5.1入口未运行。
冻结47项未改、未重跑，#17不扩展；0.05ms成本模型512颗7帧不是原生FPS。

下一步按真实缺口推进：

1. g133八段观察器已独立16用例/136断言/0失败；g134保持g128产品，
   512弹乘5波/请求15秒single/Allocation，65输入相对g130仅观察器不同。
   A/B帧表2558/2507行连续gap0，phase2为1662/1667帧；
   p99=18.1038/17.4388ms、max145.8836/92.0042ms，4/1帧超过50ms、GC0=2/1。
   实际峰1021/817、有波次重叠，内层PASS但外层REVIEW_REQUIRED，
   默认Performance/关闭资格false；g134不是四Count守卫后的实机结果。
   八段各2027/1979次记录均不跨GC、最大低于0.105ms，没复现g130的Telegraphs长区间。
   B3760整帧跨GC，已记录Update仅10.273ms且不跨GC，其前80.977ms尚未定位；
   全B heap无跨GC记录，不由此排除观察器或未覆盖产品钩子。
   A首波创建138.1762ms含注册89.1032ms，单次注册74.7861ms跨GC；
   第四波创建54.2863ms无跨GC，注册11.9291ms已包含，不相加。
   A5549的PumpReceive78.5399ms跨GC，不把完整调用当GC停顿。
   下一步针对首次/重叠创建及未覆盖区间/观察开销设计有区别的诊断，
   不机械再加八段钩子、不原样重复压力、不将小额空态分配当已定因。
   客机接收/创建/删除各2560ID，无详细运动，不是首帧可见、几何或高级特效通过。
   JSON仍按endPhase2，尾段TSV不算聚合；60FPS仍只是请求设置。
2. 默认线程性能仍未验证：g96停在首层，g97的Map/Present等待已取证，g98确认夹具
   floor截图位于该阶段之后，没有证据定为根因。g99/g99a门禁67/0与回执5/0已通过；
   single只准Native Motion/Allocation，禁止用于Performance验收。一次g100成功不是
   默认线程修复，不原样重跑或重新调查无栈/缺调试器。补有区别的定向观察后再测默认线程。
   g100未创建ID403/1421/2445源寿命1/1/4帧且删除均收到，具体原因及首个可见帧仍需专项。
3. 按[实例台账](projectile-inventory.md)继续原版实例、Prefab/组件与高级特效核实。
   55项只是分类，#30至#36的7记录各有独立源码用例，尚无已接受的原生专项结果。
   #33已独立确认三资源、bigBullet实际PPtr、静态组件/精灵/单攻击接线，
   OverrideProjectile=0的纠正已入20字段；g102资源正负控、源码接线26/0与统计12/0完成。
   原生驱动已接入并实际运行，g113/g114编译失败、g115 selector失败、
   g117/g121场地失败均保留。最新g121有限2916候选/50次物理扫描仍无合格路径，
   0发弹，未增血或创建源actor；FullSerializer已原生证实空数组/失败检查不丢失。
   native状态为fail，不再写not_run或未实现；也不把场地失败计为已覆盖运动。
   g122只读确认TestDungeonFactory/probe有空场地候选；先核最小依赖与双端相同原型
   的布局索引，再限定接入。当前未实现这一步，不原样重复入口房或改碰撞凑通过。
   不再以资源未找到为前置或用自编反向弹替代。
   原生/压力/完成仍0；5玩家候选、6自编诊断不计原版分母。

g135两轮各96259到11586B，g136为96083到11230B，均2生成物删除并独立回查；
含最终回执实占分别15575/15659/14561B。g133六生成物已清、必要实占37920B。
g137 Temp3956319到0B，候选及身份4339360B保留。
g134 native29949493到11021614B、156删除/89保留，精确SHA计划单次执行并独立回查；
游戏退出、65冻结输入和5正式文件核同，Analytics真实差异及16089684B恢复备份保留。
g134是旧g128产品，g137尚未原生运行；#33未重跑、仍为g121场地失败。
不称隔离成立，旧local/BLOCKED未重试，既有g126至g130失败和清理不改写。

g73旧候选Allocation仍有2长帧/客机p99 25.3564ms，不能代替独立Performance；
g96真实FAIL_NATIVE及清理已收尾：native21322961 -> 3047927B，两端退出、5正式文件未变，
128删除目标不存在、74保留项哈希核同，外层16088513B恢复备份保留；不是隔离证明。
g97两份必要栈报告182091B保留，两个越界生成的临时文本已核不存在，峰值字节未知；
不改旧清理计划、不声称从未生成输出。g97分析没有启动游戏，CDB进程已退出。
g100即时清理23257174 -> 4533002B，156删除项不存在、88保留项核同；
5正式文件未变，Analytics新增/元数据变化保留真实失败标签与16088513B恢复备份。
g102资源/统计输出0B，源码接线只有4578B必要结果，无原版副本或缓存。
g120观察器回归六个生成物已清，最终必要实占37766B。
g123 native27269813 -> 8342665B、156删除/89保留；g121为21991844 -> 2875461B、
148删除/88保留，均单次清理并独立核同。65/66份冻结输入、5正式文件核同、游戏退出；
两轮Analytics差异及各16089685B恢复备份保留，不称隔离成立。旧g113备份BLOCKED不重试。
完整游戏分母未知，当前原生/压力/完成均0。每轮即时清理，旧BLOCKED不重试。
详情见[#23当前记录](issue23-projectile-motion-20261015.md)、[当前状态](PROJECT_STATUS.md)
及[诊断授权](NATIVE_TEST_AUTHORIZATION.md)。下方为历史接续，不恢复其旧任务和旧限制。

## 2026-10-15：最新用户反馈优先 #23 弹幕跳变

用户报告队友弹幕来回跳动/瞬移、客机敌弹排列与主机不一致。
优先继续 [#23 当前记录](issue23-projectile-motion-20261015.md)，
原 #17 反射、早prefix/容量/终止边界暂排后，不重开 A/K2 或缩小完整 Goal。
g46候选950E0433…591D5已在g47同机四端运行，但战斗失败、0换层；
#17评论1016保留结果、源身份、存档审计及即时清理事实。不能复跑已结束g47，
不能以本轮原生启动/钩子/4房计数替代弹幕一致性验收。
先核查0x77队友弹与0x30敌弹的逐帧位置、采样/到达时间及实际运动写入；
末态补发旧速度与速度受限纠偏只是待验证线索，补有界只读观察后按证据修复。
新实机按全项目长期授权直接执行，候选优先测试目录加载，保留正常伤害和权限门。
g47 build 83125533B -> 15209495B，保留#23所需107弹丸样本、12截图、时序/失败
及各端配置/恢复状态；外层必要备份16089684B、local活跃候选与构建身份保留。

## 2026-10-15：所有 Issue 按需直接实机测试

用户已明确授权本项目所有Issue及后续会话：需要实机就直接跑，不再重复询问。
[长期授权及边界](NATIVE_TEST_AUTHORIZATION.md)覆盖下面旧历史中的禁止游戏/Unity/Wwise
和逐轮申请限制；备份/改动审计、进程归属、现有存档豁免与每轮清理不取消。
不恢复隔离研究，不把存档豁免写成隔离成立。

#17评论1005已核验原会话最后实际完成的g45：301源/63PNG/17引用编译通过，
Temp3952521B已清零，local只留438111B结果；不重跑该旧轮、不改历史清单。
实际子进程为指定cache路径PS7.6.5，预登记外层7.6.7是已披露差异；
前/后/fence其余385输入及受保护产物核同。生成新的活跃私有候选用于原生运行，
先核当前多端启动/会话/钩子，再推进反射实际场景和早prefix、容量/终止边界。
冻结47项及既有失败不改；A/K2不重开，完整Goal和发布收尾范围保持。

## 2026-10-15：g44晚finalizer反例修复，继续剩余A线边界

#17评论998：原16父形状全部PASS，栈平衡、安装/卸载、元数据均通过；
取消外层尾部为0，g39失败在原断言下修复，g39/g40失败历史原样保留。
当前源码正常47/0→225/0→原3反例→16/0完成有界验证，不等完整A线/Goal接受。
后续当前源码BuildOnly、更早第三方prefix重入、账户容量/终止和原生终验仍开放；
不修改冻结47项、不重开已接受K2，不以优先级假定任意补丁顺序已覆盖。
78唯一路径核同，501329B未变、464559B生成物清理BLOCKED，未绕过。
无游戏/Unity/Wwise/部署，完整Goal保持。

## 2026-10-15：g43原3反例核同，继续原16父形状

#17评论993：231/3精确原3失败，已修客户端等待授权项PASS，真实结果/回执仍FAIL。
正常47/0→225/0→原3反例顺序门已完成；下一轮全新目录ReviewParentShapes，
运行原16项及栈平衡，不先宣称g39已修，不改原断言。
78唯一路径核同，473587B未变、433327B生成物清理BLOCKED，未绕过。
完整Goal保持，无游戏/Unity/Wwise/部署，A/K2不重开。

## 2026-10-15：g42正常225/0，继续原3退休反例

#17评论988：同g41源码正常225/0，三个退出码0，78唯一路径核同。
下一步ReviewRetirement/ExpectFailure只核当前原3反例，保留真实FAIL及fixture退出1；
之后原16父形状及栈平衡，不恢复旧第四反例，不以两个正常门替代g39复测。
g42清理BLOCKED：472453B未变，433327B生成物受阻，未绕过。
完整Goal开放，无游戏/Unity/Wwise/部署，A/K2不重开。

## 2026-10-14：g41正常47/0，继续同源码后续门

#17评论983：单prefix加早finalizer逐调用记录，正常47/0，三个退出码0；
冻结客户端和原16父形状不改，主授权用例通过，g40失败保留。
接下来正常native225/0，再当前原3退休反例，再原16父形状及栈平衡。
g39未复跑或销账，任意更早第三方prefix重入也不能据此称已覆盖。
78唯一路径核同，Temp436150B清零、local76504B必要记录；
无游戏/Unity/Wwise/部署，A/K2不重开，完整Goal保持。

## 2026-10-14：g40单prefix合同失败，先调整调用记录方案

#17评论977：入口另加观察prefix的候选正常47/1，产品prefix计数2违反冻结合同。
不能改冻结断言、换owner避开数量检查或把46项PASS当主授权用例通过；
该用例在计数检查处提前退出，g39晚finalizer反例尚未复跑或销账。
继续调整只保留一个权限prefix的逐调用归属，不改已修尾部transpiler凑绿。
修后重新正常47/0→225/0→当前原3反例→原16父形状及栈平衡，不跳门。
g40输入153记录/78唯一路径核同，Temp436205B已清零，
local80017B只留必要失败证据；旧BLOCKED不重试。
无游戏/Unity/Wwise/部署，A/K2不重开，完整Goal保持。

## 2026-10-14：先修g39晚finalizer覆盖外层结果

#17评论971：父形状16/1，原15项保持PASS；真实after-owner晚finalizer触发内层直接反射，
取消的外层仍跑尾部，收尾发布槽缺口已实测。不能以原15/0或调晚finalizer优先级接受。
下一步由不改变参数/返回值的观察prefix在入口绑定独立记录，逐线程栈跟踪早取消及嵌套，
父scope只认已绑定的待消费记录，晚到内层不能覆盖；增加观察栈平衡检查。
产品变更后重新按正常47/0→225/0→原3退休反例→原16父形状执行，原断言不改。
g39清理BLOCKED：501086B未变、464047B生成物受阻；78唯一路径核同，未绕过。
无游戏/Unity/Wwise/部署，不重开A/K2，完整Goal保持。

## 2026-10-14：g38父形状15/0后继续剩余A线边界

#17评论965：原9项与新增6对照全部通过，g34两条失败在原断言下已修复，
metadata/install/unpatch均完成，三个退出码0；78唯一路径核同。
正常47/0→225/0→当前原3退休反例及父形状15/0均为当前源码的离线有界证据。
继续晚finalizer重入、账户容量和终止清理等未覆盖边界，不重复已接受K2，
不将15项或顺序门当作完整A线、Unity原生或完整玩家可见Goal完成。
g38清理BLOCKED，498483B未变、461999B生成物未删；不重试或绕过。
禁止游戏/Unity/Wwise/部署和冻结客户端边界保持。

## 2026-10-14：g37顺序门完成，验证独立父形状15项

#17评论960：231/3精确保持原3反例，已修复客户端等待授权项PASS；
compiler=0/fixture=1/runner=0，result与真实回执仍FAIL，不当成业务全绿。
新尾部源码已过正常47/0、225/0及原3反例。下一轮以全新目录ReviewParentShapes
执行原9用例与新增6对照，不先宣称g34两条业务失败已修复。
76唯一路径独立核同；g37清理BLOCKED，473075B未变、432815B生成物受阻，未绕过。
完整Goal和禁止游戏/Unity/Wwise/部署保持，A/K2不重开。

## 2026-10-14：g36正常225/0，继续当前原3退休反例

#17评论955：尾部候选同源码正常225/0，三个退出码均0，76唯一路径核同。
下一步ReviewRetirement/ExpectFailure仅检验当前原3反例，保留真实FAIL及fixture退出1，
不能恢复旧第四反例或把预期失败写成产品通过；随后独立父形状原9+6。
g36清理BLOCKED，8文件471941B未变、432815B生成物未删；不重试或绕过。
正常47/0和225/0不等完整A线接受；完整Goal和禁止游戏/Unity/Wwise/部署边界保持。

## 2026-10-14：g35正常47/0，继续新源码后两门

#17评论950：逐调用尾部记录及Range 1f候选在原冻结客户端正常47/0，
compiler=0/fixture=0/runner=0，未用诊断或ExpectFailure代替正常门。
75实际输入核同；Temp435638B已清零，local76504B为必要记录，成功日志全文未保留。
接下来以同源码正常native225/0，再当前原3退休反例，然后独立父形状原9项及新增6对照。
父形状新增用例本轮未编译/运行，g34失败未销账；不放宽冻结47项或其他验收。
主审继续，不重开A/K2，不执行游戏/Unity/Wwise或部署，完整Goal不缩小。

## 2026-10-14：按g34两条实际反例修复产品尾部

#17评论944：修正夹具接线后完整9/2，安装和卸载完成、owner零残留；产品未改。
授权不再停在hostInbox，Range/Sword各2账户已执行并确认，Sword批量用例通过。
剩余Range授权后处理scalar/final-damage不符及取消本体后的尾部泄漏。
继续实现逐调用、逐颗且可嵌套的尾部门禁，并匹配当前游戏Range后处理合同；
不靠共享布尔状态借用结果，不改原9用例或冻结47项，新增必要取消/嵌套/正常对照。
产品改动后依序正常47/0→225/0→当前原3退休反例，再独立父形状及剩余A线边界。
g34当前78输入核同，490959B未变、454319B生成物清理BLOCKED；不重试或绕过。
完整Goal和禁止游戏/Unity/Wwise/部署边界不变。

## 2026-10-14：先补父形状夹具接线，再验证产品尾部

#17评论938为g33当前证据：6 PASS/3 FAIL后卸载异常，无完整摘要，checks=null。
两批量请求停在hostInbox且无grant，不能把静态0f线索当成已授权失败的实测根因。
取消的反射本体没有执行，但池移除/后处理执行；产品卸载阶段才出现__runOriginal异常。
下一轮在新目录接上两端真实业务处理器，并沿用既有native的先Finalizer后其余钩子卸载，
保留原9项断言与冻结客户端，查清实际授权后的剩余失败，再限定范围修产品。
当前78输入核同；g33清理BLOCKED，492504B未变、生成CS/exe453807B未删，不绕过。
正常回归仍须47/0→225/0→当前原3退休反例；完整Goal及禁止原生/部署边界不变。

## 2026-10-14：接管已有 g32，按当前环境继续诊断

#17评论932核对g32的8输出与原记录一致；四测试与四文档先归档为失败WIP，
不重跑旧目录。40项Windows .NET编译器/框架输入与#930已不同，仓库/游戏/Harmony
等其余38项核同；新轮次用当前PowerShell7.6.7及实际依赖重新绑定身份。
下一步补父形状授权账户、逐颗尾部及卸载阶段证据，提前解析metadataVerified，
不改冻结47项或原断言，不将旧47/0和225/0冒充当前环境重新通过。
主审直接继续；K2不重开，旧BLOCKED不重试，完整玩家可见目标与原生边界不变。

## 2026-10-14：先解决父形状候选的真实失败

#17评论931：g32独立父形状模式编译0/夹具70/runner1，缺完整摘要，不接受候选。
Range/Gun游戏元数据门与安装已执行，但两个授权批量、取消反射用例失败；
最后真实捕获`Parameter __runOriginal does not contain a valid index`，不等历史安装异常重现。
下一步补授权账户状态和卸载阶段证据，并提前解析独立metadataVerified事实。
只按实际失败修复，不删卸载、不改旧断言、不把兼容47/225切换模型凑绿。
g29正常47/0、g30正常225/0、g31原3反例只证明其原兼容边界，不能填补真实父方法缺口。
g32清理BLOCKED，8文件483637B未变，CS/exe451247B仍在，禁止绕过。
主审直接继续，A/K2不重开；完整玩家可见Goal保持，无游戏/Unity/Wwise/部署。

## 2026-10-14：顺序门已复核，继续A线剩余边界

#17评论925：g31精确保持原3退休反例，compiler=0/fixture=1/runner=0，
231/3不是业务全绿；g29正常47/0和g30正常225/0仍有效，冻结客户端未改。
下一步核对Range/Gun夹具与真实游戏IL形状，以及多账户报告容量、终止清理等剩余边界，
按证据扩大必要验证，不通过改旧断言、去掉钩子或恢复旧输入缩小验收。
g31清理BLOCKED，8文件472657B未变，CS/exe432303B仍在，未绕过。
主审直接继续，A/K2不重开；没有Unity/Wwise、游戏或部署，完整玩家可见Goal开放。

## 2026-10-14：g30正常225/0，继续原3退休反例

#17评论920：新传输源码正常native225/0，compiler=0/fixture=0/runner=0，
76唯一路径核同，未改源码或冻结客户端。g29正常47/0保持有效。
下一步以同源码和当前套件使用ReviewRetirement/ExpectFailure检查原3条历史反例，
保留真实FAIL及各退出码，不恢复旧231/4或改预期凑绿。
g30清理BLOCKED，8文件471525B未变，临时CS/exe432303B仍在，未绕过排除策略。
随后继续A线剩余边界；A/K2不重开，不部署或执行Unity/Wwise，完整Goal继续。

## 2026-10-14：g29客户端门已复核，继续native门

#17评论915：g28传输修复后正常客户端47/0，compiler=0/fixture=0/runner=0。
无诊断或ExpectFailure替代正常门，冻结客户端未动，75输入独立核同。
主审下一步以同源码运行正常native225/0，再当前套件原3退休反例，
不恢复旧231/4或修复前输入，随后继续A线容量、终止与真实父方法形状边界。
Temp435126B已清零，local4文件76514B为必要结果/输入/回执；
成功日志未复制，仅其身份保留，不能声称全文仍在。完整玩家可见Goal继续。

## 2026-10-14：g28已修队首丢失，重新执行顺序门

#17评论910：正常传输69/0，原66项全部保留并通过，新增3项也通过。
业务处理器缺席时不再消费可执行队首，明确拒绝仍为终态；
不是放宽重入或预算限制。下一步以该源码按47/0→225/0→当前原3退休反例顺序复核，
逐轮完成输入核验、即时清理边界记录、Issue及四文档归档后再继续剩余A线边界。
81唯一路径核同，local9文件173558B未删，CS/exe152983B清理BLOCKED；
不绕过排除策略，不重开A/K2，不执行Unity/Wwise、游戏或部署。
完整玩家可见机制与效果同步Goal不因传输离线套件通过而缩小。

## 2026-10-14：先修复g27可执行队首保留

#17评论904：Transport正常66/1，新增三项重入回归通过，但无业务处理器时
Grant仍被消费，违反原Snapshot不得越过可执行队首的断言。
主审继续核对处理器缺席与明确拒绝的消费合同，保留有界嵌套与共享预算，
不修改冻结客户端或旧传输断言；修复后重跑完整传输并复核客户端顺序门。
本轮81唯一路径核同，9文件169675B未删，CS/exe148887B清理BLOCKED。
不重试旧排除策略、不改名移位，不重开A/K2、部署或执行Unity/Wwise。
离线47/0、225/0、原3反例不是完整A线或完整玩家可见同步Goal的完成证据。

## 2026-10-14：三阶段离线门完成，转向传输和剩余边界

g26/#17评论898：当前退休套件231/3，失败恰为原3条，
client-execution-waits-for-grant保持PASS；compiler=0/fixture=1/runner=0，
result与完成回执仍FAIL，不是业务全绿。此前正常47/0、225/0不变。
主审下一步先为既有Transport runner接入生成前/完成回执，再运行新增3个重入回归，
不改断言或现有业务边界；后续继续容量、终止清理及真实Range/Gun形状审查。
g26的76唯一路径核同，8文件472659B未删，CS/exe432303B清理受策略排除记BLOCKED。
不改前缀规避、不重开A/K2、不部署或执行Unity/Wwise；完整玩家可见Goal继续。

## 2026-10-14：正常47/0及225/0已过，继续原3退休反例

g25/#17评论893为正常native225/0，compiler=0/fixture=0/runner=0，
无源码修改或诊断模式；76唯一路径独立核同。接下来仅用当前源码和原套件，
以ReviewRetirement/ExpectFailure验证原3反例，不恢复修复前输入或旧40/4、231/4口径。
逐轮闭环后再运行新增Transport回归，并继续容量、终止和真实父方法形状审查。
g25清理为BLOCKED：local8文件471525B未变，临时CS/exe共432303B仍在；
不改local/issue17-*排除规则，不改名、移位或换删除方式。其他证据继续保留。
没有Unity/Wwise/游戏或部署授权，完整Goal不因两个离线门通过而完成。

## 2026-10-14：g24客户端门已过，按顺序继续验证

正常47/0/#17评论888，compiler=0/fixture=0/runner=0。冻结客户端未改，
不是诊断替代正常门。下一步以当前源码运行native225/0，再运行当前套件原3条
退休反例；逐轮核对全部输入、实际退出码、真实生成回执并立即清理和归档。
随后运行新增Transport有界重入回归，并审查未确认报告容量、终止清理等未覆盖边界。
g24的Temp435126B已清零，local4文件76512B保留；成功日志未复制，
结果保留原日志字节/SHA，不能声称日志全文仍在。A/K2不重开，不部署或启动游戏。
本轮只是客户端离线门通过，完整玩家可见同步Goal不缩小。

## 2026-10-14：继续修正g23两个失败

正常47/2/#17评论883：嵌套事务键碰撞、连续反射旧报告引用的确认回归。
主审下一步让每次新调用使用新账户，旧报告继续独立重试/确认；
事务身份全客户端唯一，而投递序号保持每投影连续，不能把二者混为同一计数。
冻结用例、真实确认清理语义及后续47/0→225/0→原3退休反例不变。
75输入核同，Temp434983B到0B，local80710B保留，当前候选未接受。

## 2026-10-14：分离调用记录与重传状态，不改冻结期望

g22/#17评论878已确认两body完成并收到确认；真实NullReferenceException出自
冻结用例读取request的阶段，账户request/applied已被执行/确认收尾清空。
主审继续分离完成调用记录与可变重传跟踪，不保留待重试applied来冒充未确认，
不延迟确认、不改冻结47项。先正常47/0，再native225/0和原3退休反例。
g22仅诊断47/1，75输入核同，Temp483608B到0B，local179425B保留。

## 2026-10-14：先定位g21空引用及账户收尾，再继续正常门

#17评论873：正常47/1，唯一嵌套用例错误“未将对象引用设置到对象的实例。”，
当前没有具体类型/抛出方法的运行证据。主审下一步扩展现有只读观察，
记录实际异常TargetSite及账户request/applied/confirmed，不读StackTrace或改异常。
重点核对执行结束清空request与冻结用例随后读取授权身份之间的关系，不凭静态猜测接受。
75输入核同，Temp433125B到0B，local6文件80008B保留；正常47/0前不运行后两套。

## 2026-10-14：继续g20内层执行，不能再当成缺独立账目

#17评论868是最新正常结果：47/1，innerAccountOwn已通过，失败为
`The inner invocation did not complete inside the outer body, so the inner grant was never applied there.`
首次发现修复只解开前一失败点。下一步检查授权处理期间的Tick重入，
保护同一消息只消费一次、整轮入站/发送预算及原快照/查询背压，不简单移除busy。
产品LeaseDiscovery及非冻结补充断言按未完成WIP归档，冻结47项不改；
75输入核同、Temp432672B到0B，local6文件80126B保留。正常47/0前不跑后两套。

## 2026-10-14：修复g19证实的首次发现节流，再验证独立嵌套

#17评论863绑定g19真实调用：第二投影首次查询10.15被挡、10.2才发出，
租约在外层授权执行后的10.26才接受，嵌套接触因此没有自己的pending。
下一步主审仅将新投影首次查询与已尝试对象的重试节流区分，仍受每tick最多4、
窗口、nonce、对象/通道/租约有效性门限制；不改冻结时间或虚构已获得租约。
随后正常原47项验收，可能存在的下一层嵌套执行问题以真实结果判断。
本轮47/1、75输入核同、Temp464798B到0B，local6文件147785B保留。
完整Goal、禁止原生游戏/部署及47/0后225/0再原3退休反例的顺序不变。

## 2026-10-14：沿g18实际缺租约证据核查查询和回包

g18 TraceEntry为47/1，原47项及摘要与正常g15逐字同序；#17评论858绑定结果和输入。
第二投影id2在嵌套接触时无租约，Classify=Unavailable，自己的pending尚未建立。
继续增加只读查询/回包时序观察，查清缺失原因，不改冻结用例时钟、断言或产品权限门。
单精度10.15f-10.1f为0.049999237，小于0.05f，是待实际调用证实的调度线索。
Temp443400B已清零，local6文件109622B保留。诊断不是正常47/0；
仍须正常client47/0后再native225/0、当前原3条退休反例，完整Goal不缩小。

## 2026-10-14：先消除g17观察干扰，再定位原来的47/1

g17真实诊断为47/26，#17评论853已记录所有失败；它不是正常业务验收。
主审继续实现：移除观察回调对Harmony特殊 `__args` 的依赖，改为显式索引按值读取，
新g18目录验证原47项及失败原文与g15是否一致，并读取第二投影的真实调用链。
不根据受干扰的g17去改产品/冻结期望。Temp438448B到0B，local6文件101247B保留。
原A已按用户授权先撤销能力、后关闭页签，终态failed/process_exited，不重开；
完整Goal及正常client47/0、native225/0、原3条退休反例的后续顺序不变。

## 2026-10-14：g16未进入测试，先修诊断编译接线

#17评论848是最新诊断结果：compiler=1、fixture未启动、runner=1、checks=null。
下一步由主审修复Caller观察器的object参数转换及Harmony已弃用五参数重载，
再以全新g17目录运行TraceEntry。不得把未编译的g16当作真实产品拒绝证据；
冻结原47项不动，产品仍g15失败候选。Temp25976B已清零，local最小5文件保留。
下文用户接手授权有效，不再等待或派回原A，不改变完整Goal与后续验收顺序。

## 2026-10-14：主审接手A自行完成，停止向原A派回实现

用户的新授权允许主审直接实现、验证并调整Goal。原DSH独占实现及12次余额耗尽例外
不再约束A接手工作；旧段落中的继续派回原A要求已经退役。完整同步Goal不缩小，
不新建/重启/轮换DSH。原A只剩如实交接和本人结算，不准继续写入或自测。

先完成g16原套件TraceEntry诊断，读取第二投影创建pending前的实际拒绝点，再针对证据修产品。
不改冻结 `tests/ProjectileReflectionClientAuthorityTests.cs` 的169841B/
`9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32`；
不把诊断充当正常47/0，不用计数或绕过保护凑绿。随后依序正常47/0、225/0及
当前原3条退休反例，每轮新目录、真实回执、即时清理和四文档/Issue/精确路径同步。
历史安装异常未重现，Message仍未知；不故意改坏输入复现。

## 2026-10-14：先审原A的TraceEntry完整观察候选

#17评论843/844是本阶段范围：原A仅静态编辑
`tests/ProjectileReflectionCallerTests.cs` 和
`tests/test_projectile_reflection_client_authority.ps1`，不复制冻结用例或runner。
首版未能关联第二颗投影，且Observe早于依赖解析、缺摘要先throw后挂观测，因此未运行。
`msg_9e5656776d05`要求真实调用/对象/租约关联、不可见字段的原因、依赖bootstrap、
任何验证失败前保全原文及真实截断状态；原A已读并开始修订。候选再审后主审独立运行，
原A仍不得自测或编译。诊断不能充当正常client47/0，后续225/0及原3条退休反例不变。

K2已按用户新授权直接关闭原终端页签；不恢复、不重开、不派新任务。旧保留状态已退役，
本人settled和三Host接受不变，Mine等效回执及V04/S2未验边界也不变。
本轮仅静态审查和终端操作，无新增测试输出或清理；完整Goal不缩小。

## 2026-10-14：g15未修嵌套账目，继续定位创建pending之前的真实拒绝点

#17评论838为最新正常client证据：47/1，compiler=0、fixture=1、runner=1，
仍失败于 `a-body-driven-nested-contact-keeps-its-own-account`。不能将两处
全局replay门收窄视为根因已解决，也不能靠改冻结输入或期望推进后两套。
Native候选及失败身份按WIP归档；主审没有实现产品或修改测试。

下一步仍交原A同Task/Dispatch，先审清第二颗投影的租约、接触入口与请求创建链；
若需新增只读诊断接线，先交确切路径及取证方案审核，不自扩权限或自测。
保留同调用/租约/generation/token/endpoint及外层恢复保护，不盲删门凑绿。
先静态候选，再主审client47/0、native225/0、当前源码原3条退休反例，顺序不变。

g15的75输入及真实回执已核同；Temp419310B到0B，local6文件79829B保留为活跃
失败证据，无额外local删除。历史安装异常未重现、Message仍unknown；g14仅安装
通过不扩大为业务或原生接受。K2不重开，外部a22只追加接续，完整Goal继续开放。

## 2026-10-14：g14没有重现安装异常，继续原A真实账目修复

#17评论831及主审独立记录为最新证据：g14仅安装诊断通过，compiler/fixture/runner
均0、checks=null；75输入及真实Start/Complete核同，Temp416517B到0B，local保留
6文件77103B。没有捕获异常，历史Message继续unknown；不要故意改坏输入重现。
五个A测试载体本轮原样归档为WIP，不是正常业务接受，独立native runner未实跑。

原A继续原Task/Dispatch，不新起或轮换DSH；下一阶段在g14证据上处理真实
Range/Gun形状及独立嵌套接触账目。主审仍只调度、审查、独立验证、文档与同步。
先审候选，再固定依次验证client47/0、native225/0、当前源码原3条退休反例；
冻结客户端夹具及旧失败不可改写，g13当前47/1不能因为安装通过而销账。
每轮新目录、真实生成回执、立即清理并同步；禁止游戏/Unity/Wwise原生/自动部署。
K2已本人结算并保留，不重开；外部a22仅WIP且不重复归档。完整玩家可见同步Goal
没有因本轮诊断、A归档或任何预发布而完成。

## 2026-10-14：从外部WIP归档之后接续，不重复入库

已接收并独立核实 `a22fceabdb01f1369e4d98fa63d57f8df324a187`，见#4评论812和
主审独立记录的集中回执；关联#4/#6/#8/#9/#11/#13/#14/#21/#22，不改变验收状态。
该提交直接接在主审 `69dbc3ff0ff0214ab178153149481d855d604e05` 之后，四份当前
文档未变。原55条显式路径的72个文件已经是WIP检查点，不再重复暂存或提交，
后续修改只追加，不reset、覆盖或rebase；无关bill/配色/上下文工具不纳入。

原A修正版两runner的只读语法检查已通过，保持停止编辑，下一步由主审独立
做真实InstallProjectileHooks仅安装诊断；这不是业务或原生验收。
#17五个测试WIP与专项记录仍未归档，冻结client47/0、native225/0、当前源码原3条
退休反例的次序不变；K2三Host已接受并本人结算，不重开。完整Goal继续开放。

## 2026-10-14：先过原A四文件语法门，再独立做仅安装诊断

接续基线为 `725f8b60bf5ea3a1b37c44e504a3c9c380fa7d7c`，不重做K2已接受载体
归档或本人结算。#17评论800记录当前原A四文件候选；安装控制流已接上，但两个
runner新增条件checks后仍保留原checks=0，只读解析报重复键，当前版本不可运行。
原A已实际读取 `msg_64878e7869cd`，仅修重复初始化和诊断执行标志的证据语义。
安装诊断失败不得从预填true/false推断Harmony或插件钩子的实际执行情况；
只有真实PASS、INSTALLED=1且fixture退出0才能将诊断执行标志置true。

仍只允许原A在四个捕获文件内静态修改，不编译、自测、改产品或冻结业务夹具。
主审重新核对候选身份、语法和完整控制流后，才用全新local输出独立诊断；
安装失败必须保留capture/原始行、公共输入核验、真实完成回执和非零退出。
未重现如实记录，不能改坏输入重演旧异常；取得证据后再推进Range/Gun真实形状
和嵌套接触账目。client47/0、native225/0、当前源码原3条退休反例的次序不变。

最新正常g13仍47/1，真实历史InvalidOperationException Message未知。
正式磁盘DLL已只读核到 `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293`，
不能用旧V47发行身份代替；禁止自动部署或原生执行不变。
本轮无新增测试/清理，新增占用0B到0B；完整Goal不得缩为A线或预发布。

## 2026-10-14：K2已接受载体入库，继续原A完整捕获候选

#8评论791登记的四个K2载体已与已接受轮次的留存输入逐字节核同，
随本轮归档保存；详情见主审独立记录。既有三Host接受及本人结算不重开，
不重跑、不补录Mine回执、不把未验V04/S2设为结算门。

原A在pwsh-694读到 `msg_adf0c1ba0551`、`msg_1e22aa800463`，仍须完整交齐
四文件候选：outer起链、准确截断/unknown与坏记录保全，以及实际只调用
InstallProjectileHooks的显式安装模式。两个runner是编译时选Main后直跑exe，
不是用反射调用Main；只读定位已授权，不因尚有入口未读而停等。
depth转换不得逃逸并跳过证据解析，坏marker不得保留“no exception”，
未证截断必须unknown，截断原因解码失败必须明示。保持冻结客户端、业务断言、
产品实现及进程/清理围栏不变；禁止原A编译、诊断或自测。

主审先静态审齐，再用全新输出独立做仅安装诊断；未重现时如实记未重现，
不构造坏输入迎合旧崩溃。后续正常client47/0、native225/0与退休原3反例的门不变，
当前g13的47/1并未被本次文档或K2归档替代。完整Goal仍按附件和总分母推进。

## 2026-10-14：继续原A第三轮静态修补，不重开已结算K2

原K2的本人结算已核实为completed/succeeded/settled，终端明确保留，
收件页已ack；#8评论782为本轮记录。三Host不重跑、不补录，V04/S2未验不变。
原A第二增量尚未接受：outer起链已有，两个parser还须拒绝缺失/重复的异常及
截断标记、保留真实截断原因和已解码部分，并完整接入真实InstallProjectileHooks
仅安装模式。#17评论783、消息 `msg_9d1110baeb60` 已交回原A，仍仅四文件静态编辑。

主审静态接受后才独立诊断，不把诊断当业务套件，不改坏输入重现旧崩溃；
随后仍按client47/0、native225/0、当前源码原3条退休反例逐轮验收。
本轮没有新增测试或清理，新增占用0B到0B；旧g13为47/1、实际异常Message未知。
成果须及时精确路径入库，K2结算不代表原A、#8全体或完整Goal完成。

## 2026-10-14：第6代主审已接管，先审原A四文件捕获候选

原Run已由真实身份 `term_791120cf-985c-437e-a9a6-4c4b31dd54b1`
正常接管，generation6、legacy0。基线 `0ecd8f2e28c54942571619903ccb740c7bc17561`
和28文件代码检查点已核同；不用旧接续文字重复归档或另起DSH。
原A已通过pwsh-686读取恢复消息 `msg_9a2706405ee2`，#17评论776登记范围。

先审四文件静态候选：保留Main(string[] args)/原返回码，从outer保留异常链、
显式truncated，真实type/message及targetType/method/tailName缺证据时记unknown和原因；
两个runner须在缺摘要throw前写result.capture；提供真实InstallProjectileHooks的
仅安装模式。原A不得自测、编译、跑内存诊断，不改产品、业务夹具或断言。
主审审查通过后独立诊断；未重现旧异常不得改坏输入强行复现。

当前g13是47/1，不是47/0；后续仍按client47/0、native225/0、
当前源码原3历史退休反例的顺序验收，冻结客户端169841B及既定SHA不变。
K2三Host已按用户修订接受，不重开、不补录；原A/K2本人Task结算尚未完成。
完整Goal与发布/真实原生验收门不缩小。此次无新测试输出或删除，0B到0B。
每个后续实际轮次仍须全新输出、真实回执、立即清理、四文档/Issue及精确路径同步。

## 2026-10-14：换会话接续，完整Goal保持开放

最新接管身份、原A停留点及窄任务见DSH_HANDOFF_20261013.md顶部“再次换会话”。
旧主交付提示词后不再派发；新会话使用自己的真实身份接管原Run，不新起DSH。
先确认以下28文件代码检查点及本次文档已同步，再恢复原A仅捕获、先审后诊断的工作。
不重做K2三Host，不把归档、单批收尾或预发布当作完整玩家可见同步Goal完成。

## 2026-10-14：用户指定的28文件成果已先行归档

“先提交、记录精确SHA，再谈跑测试”的前置项已完成：
代码检查点 `46fdee42b45ba5b990cb3cd8e3e2cd0f6dfcd6d6`，
父提交 `07c84d7aa1831da0f0e16729ca92b14e3ff8e3f1`。
#17评论769、#4评论770记录实际结果；不等待未完成候选变绿才归档。

范围为5项新跟踪测试载体：ClientAuthority夹具、client_authority runner、
client_authority_memory runner、client_wire runner、ClientArbitrationWire夹具，
以及当时23项已修改src源码。完整相对路径、字节和SHA256见独立记录。
`tools/sync_gitea.ps1` 只提交28个字面路径，实际28文件、8809增加/419删除；
1个待推送提交经检查，代码提交后HEAD=origin/main=远端main已核同。
28项Git blob与提交前记录相同，现盘字节/SHA256未改，暂存区为空。

本轮未进行任何A编译、检查、诊断或测试；未生成或删除测试产物。
冻结客户端169841B /
`9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32`
保持不变。原A已确读停止指令并保持原状，归档不自动表示获得新的运行许可。
其他未指定的已修改/未跟踪文件未纳入，不能把本提交称为完整备份或可独立构建。

A仍开放：先补齐非冻结入口的真实异常捕获及runner落盘，再审诊断候选，
随后按client47/0、native225/0、当前源码原3历史反例的次序逐轮闭环。
不把工作检查点当作验收，不修改既有失败，不重开K2三Host或旧目录。
完整Goal未完成；本次另行同步四份当前文档，不代原Task结算或释放。

## 2026-10-14：K2三Host已完成，保留回执格式缺口

以最新用户接受和#8评论760为准：第三Mine的清理前/清理后两张真实回执
作为该轮生成前证据的等效凭据；缺失的独立生成前落盘回执仍记为格式缺口，
不因此扣留通过。评论752及下面的K2收尾BLOCKED是已被覆盖的历史口径，
不得据此再次重跑、补录或改动旧目录，也不把此次接受推广到其他轮次。

Cannon第六轮611/0、254变异，Demon第三轮564/0、256变异，
Mine第三轮721/0、247变异全部符合预期；三项直接runner0，
PASS/CLEAR/DONE成立。Mine的77输入/497子进程/1014删除凭据核同，
三Host收尾记为完成，Cannon/Demon既有认可不改。
本次仅更新#8与四份docs/current，经tools/sync_gitea.ps1精审路径同步，
核HEAD=origin/main；没有测试、补录或额外清理。

V04/S2保留未验收WIP，不是本次K2完成条件，不增加收尾任务或代结算原Task。
整个#8、完整Goal与原生验收仍开放。当前实现方向仍为A：
先在可编辑夹具入口取得真实异常字段，再按client47/0、native225/0、
retirement当前源码及原3历史反例逐轮验证；冻结客户端及原A实现边界不变。

## 2026-10-14：仅推进 A，先取得真实守卫消息

最新用户冻结验收为client47/0、native225/0，退休复核使用当前源码和套件原3个
历史反例；不再采用旧40/0、231/4或修复前输入方案。按client→native→retirement
逐项在全新local根实跑，生成前/完成回执及result.json不可补录，逐轮同步#17、
四份当前文档与审过路径，并核HEAD=origin/main。

前轮记录已核：#17评论751/753的g13 client真实47/1、runner1，
仅`a-body-driven-nested-contact-keeps-its-own-account`失败，原因是
`The nested contact did not open an account of its own.`。
Temp417262→0B，local79304B保留；g13后两项未跑。g12崩溃闭环见#17评论736
及9a3d2b264df5053e7c1699aff8f88d4b89ffb728，不修改或自跑g12证据。

正常复跑前必须从夹具入口把真实守卫消息写入test.log及result.json，
包含异常类型和目标类型/方法/tailName，不调用Exception.ToString来代替字段。
只解决327的ProjectileReflectionTailTranspiler及真实Range/Gun夹具形状，
不能删hook、改期望或动172的ProjectileReflectionReflectTailTranspiler。
客户端测试文件169841B /
`9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32`
在本轮完成前冻结；实现仍交原A，主审核验和同步。

K2/V04/S2及其他方向暂停推进，不撤回Cannon/Demon认可。#8评论752指出旧Mine
缺真实生成前落盘回执，K2收尾仍BLOCKED；禁止补录或重试旧根。此处仅保留已知
状态，不另开K2任务。完整Goal不因本轮、静态控制或单套件通过而完成。

## 2026-10-14：验证实际接入，不以 helper 比对替代正常入口

原A继续#17评论744的单ret可达性修正：分支绕过count-copy不能被接受，
保留旧两负控及真实计数/返回/tail，稳定SHA再由主审从A1正常验证。
g12三项仍安装失败，七父、逐pending、双授权嵌套与Gun合同不缩减。

原K2只继续V04/S2。#8评论745已确认19个helper移植相同，但日志实参、
CSV生成账、失败统计初始化/结果、目录保留及API边界字段仍须修正；
从真实读写点关联原/冻结源、childId与消费，不能以函数存在或引用次数验收。
三Host与fixture/src保持，候选审后才登记新根完整运行并逐轮闭环。
本轮零文件静态控制不算正常套件；无旧根重试、本人结算或提前释放。
全部未合并候选、归档、预发布及完整Goal仍继续。

## 2026-10-14：修 A 返回数据流，补原 K2 的 V04/S2 候选安全

g12三项已按原序结束，均在安装期失败、无检查摘要；第三项#17评论736
runner1/2.9003972秒，75/35输入核同，local439514B政策保留，无补录或重试。
原A输入已解除固定，先修真实返回临时量/分支识别，保留计数及tail合同，
拒绝返回不同源/常数/缺计数，不改期望或优化参数；稳定候选再由主审从A1验证。
完整七父、逐pending、双真实授权嵌套和Gun消费者仍须完成。

原K2尚未完成原Task：三Host独立通过不验证当前V04/S2的新围栏。
只解冻tests/test_v04_producers.ps1和tests/test_s2_integration.ps1，
复用已验证安全helper并补齐实际生成、消费、清理前身份/证据及一次尝试门；
三Host、fixture、产品及旧BLOCKED根不动，不能靠恒BLOCKED或跳过测试结算。
主审先审静态候选/指定7.6.5零文件控制，再安排新根正常入口与逐轮闭环。
本人结算、全部候选合入/归档和预发布仍待完成，不缩减完整Goal。

## 2026-10-14：完成 g12 第三项，收尾原 K2 的真实结算

第三Mine已真实721/0、247变异、runner0，#8评论729保存报告读取前置、
497子和1014项删除凭据，现39文件15479303B；旧失败及UNKNOWN均不改写。
Cannon第六轮和Demon第三轮已有同层离线闭环，三Host不是原生或完整Goal。
原K2只读准备原Task最终报告；待主审接受/同步后由本人有效worker_done，
再核正确Task/Dispatch和释放状态、归档候选，不新增或给完成者下一轮任务。

g12第二项仍在安装时失败，compiler0/fixture -532462766/runner1，无225摘要。
#17评论728的真实IL证明计数local0通过V8返回，当前直接ldloc.0/ret匹配过窄；
原A仍保持输入，四文档闭环后按序第三项，再解除固定修真实返回数据流。
不改变断言/优化参数、不硬编码返回、不把初值记0/0或回退产品制造第四条红例。
完整七父、逐pending、Gun、全部未合并候选、归档和预发布继续。

## 2026-10-14：保持 g12 输入，继续后两项真实验证

g12第一项compiler0、fixture -532462766、runner1，没有检查摘要，不记0/0。
#17评论722保存同PID Windows事件、75输入与真实回执，Temp412414→0B，
local76315B按活跃#17边界保留；异常来自TailTranspiler的Harmony安装链。
原A仍固定输入，闭环后依次新根运行native和retirement，再解除固定修实际问题。
第三Mine登记721待完整实跑；所有旧根不补录、不续删或重试。
七父、逐pending、Gun、全部未合并候选、归档和预发布继续，完整Goal未完成。

## 2026-10-14：修复 Mine 报告消费顺序，再作完整验证

第二Mine721/0及247变异完成后，报告读取已被清理的adapter导致runner1，
#8评论715保存全部结论；较早PASS阶段回执不能覆盖最终FAIL。
1014文件48678574B已经删除，现39文件15476738B保留，其中adapter未来用途漏记。
原K2只修Mine：在清理前完成/登记所需报告读取，或按真实待用状态保留，
不能删字段、置null、补写旧结果或放宽安全门，不能续删/重试旧根。
候选核实后重新登记新根，正常完整回归及逐轮闭环；Cannon/Demon/src保持。
原A继续真实双授权及完整七父/逐pending/Gun，其他候选与完整Goal继续。

## 2026-10-14：Cannon 完整闭环后验证 Mine 新候选

第六Cannon同F8D2输入新根真实611/0、254变异、runner0，#8评论709保存独立证明。
77输入、八API前置身份、511子及1043项清理凭据核同，回收55047218B，
现37文件16128182B；第五UNKNOWN根及所有旧根未重试，不追溯改写结论。
Demon760也已有新门下完整通过，三Host整体仍待Mine完整回归与本人结算。

原K2 Mine FD3A/118492保持固定，方法内唯一签名、精确允许实参及调用顺序已复核，
指定pwsh7.6.5下正常源和11项负控符合预期，但不替代正常入口全部变异。
四文档闭环后按实际77项输入登记新根，运行完整Mine并立即核验、清理、记录和同步。
不改src或期望，不补录或续删旧根，不提前释放原K2。
原A真实双授权嵌套及完整七父/逐pending/Gun仍继续，其他候选、归档和预发布不缩减。

## 2026-10-14：修 Mine 方法内顺序检查，再恢复完整变异回归

Mine首轮721/0及API编译0后因调用点邻接检查而runner1，变异未到达，
#8评论703记录真实失败、77输入和26文件667510B清理；现2224803B保留。
原产品的Mine清理调用未缺失，既有Reflection清理插入使两个紧邻条件失效。
原K2只修Mine runner：保持正确方法、唯一调用、lookup后/移除映射前及
Capture→Streams→Sender先后关系，不改产品或放宽为全文件子串搜索；
纯内存负控确认删调用/调序/重复/移出方法仍拒绝，再新根完整复跑。
不补录、续删或重试旧根，Cannon/Demon当前候选保持不动。
原A继续真实计数、双grant、七父和逐pending/Gun；所有其他候选及完整Goal不缩减。

## 2026-10-14：继续 Mine，原 A 推进剩余真实合同

g11三项47/4、225/13、231/16已按序真实执行但未接受，#17评论694保留全部失败。
第三项75输入/真实回执核同，local449492B政策保留，不补录或重试旧根。
原A固定已解除，已核查的3D803D/75569夹具未测；Reached写点不能代替完整验证，
旧delegate scope控制须明确与inline调用点覆盖分开，继续Range原计数、
第二实际projectile与独立Request/Grant、七父、逐pending及Gun真实返回。

Demon第三轮564/0、256变异、runner0，八实际API引用已在清理前工具链核同，
1048文件51320607B按真实凭据回收，36文件15317994B保留，详见#8评论696。
同步后固定原K2三runner输入，正常新根完整Mine及即时闭环。
不回填旧Demon登记，也不把此次成功改写成Cannon第五轮UNKNOWN通过。
所有其他候选、归档和预发布仍在范围，本批收尾不代表完整玩家可见同步Goal完成。

## 2026-10-14：闭环 native13条失败及 Cannon 安全拒绝，继续正常回归

g11已实际47/4、225/13，#17评论687保留13条空引用失败及75输入，
local448554B为ACTIVE_ISSUE17_EXCLUDED，无补录/删除重试。
四文档同步后继续同输入退休第三项，再让原A修真实驱动和剩余合同；
已告知ClientFixture的Reached没有写点，不从未测自述推定探针已修复。

第五Cannon611/0及254变异完成，八API引用已在真实预清理工具链中；
但现时PID启动时间不可得触发UNKNOWN，runner1、清理删除0。
#8评论685记录1082文件79676892B保留；不把功能全过写成整体PASS，
不为绿灯放宽身份门，也不补证重试该旧根。原K2三SHA继续固定，
闭环后新根完整Demon、Mine及逐轮记录，Mine尚未运行。
七父、逐pending、Gun真实消费者、所有未合并候选、归档和预发布继续，
不把本批收尾或发版等同完整玩家可见同步Goal完成。

## 2026-10-14：g11 第一项已实跑，保持顺序完成后两项

g11第一项47/4、直接runner1，与gg四条失败完全相同，详见#17评论677/679。
75输入及真实回执已核，Temp410843B至0，local79976B政策保留，不重试旧根。
闭环同步后继续同输入native、退休，不把未测修改或原四红转绿当作47/0。
原K2新API登记门的第五Cannon仍在执行；完成前不宣告三Host或清理验收通过。
七父、逐pending、Gun真实消费者、其他候选、归档/预发布及完整Goal继续。

## 2026-10-14：补实际 API 引用的清理前身份检查，再完整回归

第二Demon真实564/0、256变异捕获、runner0，515子退出/EOF完整，
#8评论670保存功能通过及1048文件51320607B清理；当前36文件15310898B保留。
主审发现八项实际API引用未进删除前Fence，只有清理后检查；
事前登记660/669还漏0Harmony，须如实保留遗漏，不回填记录。
原K2按msg_51c796a71d7b在API编译前用既有工具链登记函数绑定实际路径/bytes/SHA，
使已有child/Fence身份门在删除前拒绝缺失/漂移，不用结束时的新hash覆盖旧值。
核三runner真实引用及窄差异后，新根逐一完整回归和闭环；Mine尚未运行。
此前Cannon功能通过不替代共同身份门修改后的证明，不重试或续删旧根。

A额外gg为47/4，取消原体转绿但两条直接/本地探针新红，嵌套/Range仍红。
#17评论672保留全部失败和清理边界，不从工具退出推定独立runner退出。
继续原驱动的真实进入/完成观测和单调用点/出口契约，不换用例或手工门来变绿；
native runner原本已含clientFixture，主审已撤回无关解耦要求。
稳定候选再由主审有序验证；七父、逐pending、Gun真返回及全部未合并候选继续，
不把原四红转绿、三Host功能绿灯或本批预发布等同于完整玩家可见同步Goal完成。

## 2026-10-14：先完成 Demon/Mine 正常回归，A 继续真实调用点

Demon首轮真实564/0、17变异门通过，第18标签解包拒绝令runner1；
resource-collection实际564/1，声明标签resource 14未错，次数2被错误吸收。
#8评论661保存失败与96文件4273023B即时清理，现3067431B保留，不续删旧根。
原K2已窄修字段提取，主审核实Demon01E98DF6/Mine9AB32D39，固定输入后
按正常入口新根完整Demon、Mine；次数2、标签及所有安全门不放宽，Cannon已过无需重做。

A的gd47/20、ge47/3已独立核查，不把12行截断或缺失runner退出当通过；
#17评论663/664保留全部失败。235129候选的Label分配和模拟体漏接仍须原A修正，
再由主审有序跑三轮。不得把Range无握手合同改成等待grant来掩盖同步计数问题。
仅原A/K2继续；其余候选、归档、预发布和完整玩家可见同步范围不缩减。

## 2026-10-14：Cannon 已通过本轮离线回归

第四Cannon实际611/0、254变异捕获、runner0，77输入未变，511子退出和EOF已核。
#8评论654/656为登记及结果；清理前后回执与38条替代链均核实，
1043文件55047218B已即时回收，当前37文件16122153B含必要回执和未证用途输入。
这不是三Host、K2结算或完整Goal完成，不重试前三旧根，也不补凭据续删第四根。
四文档精审同步后，保持原K2三runner输入，按顺序新根完整Demon、Mine及逐轮闭环。
原A三个红例和七父完整合同、全部未合并候选、归档及预发布仍在范围；
不能用Cannon绿灯替代玩家可见效果验收，无游戏/Unity/Wwise体或部署。

## 2026-10-14：g10 已跑完，继续原 A/K2

g10同源顺序47/3->225/0->231/3已实际完成，用户231/4仍未满足，
不改期望或回退产品凑红。#17评论647保存退休证据，local446008B政策保留。
已向原A发送msg_858f9e8f34df解除输入固定，继续三个红例和七父完整合同，
不要重做原四个已绿项，也不能止于三个计数转绿。

第三Cannon611/0及254变异虽已完成，768行泛型集合转换令最终runner1；
首次harness未落盘，删前大小/精确删除量/持久逐子账缺失，#8评论648为依据。
当前35文件1789237B BLOCKED，三个旧Cannon根均不补录或重试。
已向原K2发送msg_259d76175b2d：窄修三runner的实际7.6.5计数，
并在清理前持久保存真实生成、来源、用途、当前身份及进程结论，保持所有拒绝门。
新候选独立核查后新根完整Cannon->Demon->Mine；不缩为静态检查。
其余候选、归档、预发布及完整玩家可见同步仍在范围，无部署或原生体执行。

## 2026-10-14：g10 第二项 225/0

同源native正常轮已实际225/0，三个退出均0，75输入与35 manifest项匹配，
225原case保留。#17评论640/642是完整证据；本轮无Temp，
local444888B政策BLOCKED，不补录或重试删除。四文档同步后同源继续退休。
客户端47/3及用户231/4仍未满足，原A七父合同不能用native绿灯代替；
第三Cannon完整回归运行中，不提前宣称通过。其余候选与完整Goal照常继续。

## 2026-10-14：g10 第一项 47/3

主审在新根实际运行Native1606E1EB候选：47/3，直接runner1，
compiler0/fixture1。原四个失败已全绿，但三个新增回归仍红，不能删case验收。
本轮75输入匹配，Temp409237->0B，local79765B政策BLOCKED保留；
#17评论633/635是命令、完整失败和真实回执依据，未补录或重试旧根。
四文档精审同步后，同输入按顺序继续native和退休，不改用户231/4。
原A继续取消原体、双弹嵌套、Range真返回及七父完整副作用；
K2三Host、其余候选、归档、预发布与完整玩家可见同步Goal仍开放。

## 2026-10-14：g9 三项已跑，Cannon 最终门仍失败

主审同源顺序已实际执行 47/5 -> 225/0 -> 231/3。退休 runner=0 只表明
现存三反例规则满足，不改变用户 231/4；第四项仍 PASS，不改期望或回退产品。
#17 评论 626 保存本轮交数，local 445488 B 政策 BLOCKED 保留，无删除重试。
原 A 的输入固定已解除，继续五失败、七父完整副作用、每颗独立 grant 与真返回消费者；
候选稳定后由主审正常有序复跑，旧绿灯不适用于新源。

第二 Cannon 正常轮 baseline611/0、254 变异捕获，但最终 38 项生成歧义令
runner=1；#8 评论 627 是实际结论，不能仅看首次 harness 的 PASS 字段。
清理删除 54731124 B 后 PARTIAL，最终证据根 16250321 B，不补录、续删或重试。
原 K2 继续三 runner 的逐代生成凭据、最终状态与已删衍生物判定，兼顾真实空进程集合；
保留所有源、用途、进程、EOF、nonce 与当前身份门，修后全新根完整三 Host。
不新增 DSH、不执行 Unity/Wwise 体或部署；所有未合并候选和完整玩家可见同步
仍在原 Goal 范围，完成本批或预发布均不等于完整 Goal 完成。

## 2026-10-14 04:52 g9 第二项结果

主审同源 native 正常轮实际 225/0，compiler/fixture/runner 均为 0，
75 项输入不变，全部 225 个 case 保留。#17 评论 617/620 给出完整交数。
local 444370 B 因 ACTIVE_ISSUE17_EXCLUDED 保留，无 Temp、补录或删除重试。
本轮精审同步后按顺序同输入运行退休复核，不改用户 231/4 或反例期望。
客户端47/5、完整七父、三 Host、其余候选与完整 Goal 都仍有未完工作。

## 2026-10-14 Cannon 首轮真实失败

主审已正常执行 Cannon，但在指定 PowerShell 7.6.5 的泛型集合数组包装处退出 1，
编译器、baseline、API 和 mutants 均未到达，checks/fail 不是 0/0。
#8 评论 612/613 保存完整输入、命令、失败和结果身份。
本轮 Temp 2112141 B 缺 harness 生成/清理结论而 BLOCKED，不补录或重试清理。
原 K2 修原三 runner 的同类转换，收尾后新根继续三 Host；不是恢复静态冻结。
A 线同输入继续 g9 native -> 退休，保留全部反例、真实失败和未合并工作；
不新增 DSH、不执行 Unity/Wwise 体、不部署，完整 Goal 未完成。

## 2026-10-14 04:16 正常轮进度

主审 g9 客户端正常入口实际 47/5，直接 runner exit 1；仅重复请求项由红转绿。
75 项输入一致，所有 case 保留，五个失败仍须完成。#17 评论 606/607 是本轮证据。
本轮 Temp 408906 -> 0 B，local 80244 B 政策 BLOCKED；四文档同步后同输入继续
native -> 退休，再根据真实结果推进原七父合同。K2 仍由原工作者配合完整独立三 Host，
不新增 DSH、不改期望凑绿；本批与完整 Goal 都未完成。

## 2026-10-14 03:24 新产品候选

原 A g8 客户端实际为 47/6，13 项转绿、1 项取消-body 回归；原四失败还剩三项。
#17 评论 599 记录输入、命令、真实前后回执及缺失的独立 runner exit。
Native 已改为 A3C24211，旧 g7 native/退休结果不适用于新源。继续原七父及六个失败修复，
保留全部 case、期望和一 grant 一执行，再由主审按稳定输入 A1 -> native -> 退休复跑。
本轮 Temp 409170 -> 0 B，local 80838 B 政策 BLOCKED 保留；没有删除或旧 BLOCKED 重试。
K2 尚须保证同轮清理不二次执行、失败结果真实且受独占根门保护，之后完整三 Host。
客户端目标、用户 231/4、其余候选与完整玩家可见同步 Goal 均未完成。

## 2026-10-14 02:56 额外诊断

原 A 额外 g7 native 得到 225/0，紧接的退休复核为 231/3，第四反例仍 PASS。
#17 评论 593/594 记录真实命令、输入、结果和缺失的独立 runner exit；这两轮不替代
下一次主审 A1 -> native -> 退休的逐轮验证，也不把用户 231/4 改成 231/3。
local 444330、445448 B 均政策 BLOCKED 保留，无本轮 Temp 或删除尝试。
原 A 继续七父、逐 pending、真实消费者及客户端失败修复；原 K2 接齐前提后真跑。
旧三连失败、未合并候选、下一次发行与完整玩家可见同步 Goal 均未完成。

## 2026-10-14 02:14 执行位置

主审已按开闸令依序真跑 A1 47/18、A2 225/23、A3 231/26，
每轮 compiler=0、fixture=1、runner=1；三轮执行结束但验收均未成立。
A3 指定四反例中前三个 FAIL、等待授权项 PASS，另有与 A2 相同的 23 个
额外失败。#17 评论 580/581 给出完整交数，不能以内部三反例口径替换用户 231/4。
本轮 local 448810 B 因 `ACTIVE_ISSUE17_EXCLUDED` 保留，无 Temp、
清理计划或旧 BLOCKED 重试。先完成 A3 当前文档精审同步。

随后原 A 继续修复真实失败及完整七父合同，按新身份安排必要复跑；
禁止改期望、删除反例或回退产品凑四红。原 K2 三 Host 在真实生成账、
来源身份、实际用途和删除前当前身份前提满足后执行，不把静态修正写成通过。
全部候选、发行及完整玩家可见机制与效果同步 Goal 仍未完成。

## 2026-10-14 02:00 执行位置

A1 已完成 47/18 并同步文档 `8942b5dd3500ece3153dbdc68cf4687100678f09`；
A2 接着实跑 225/23（compiler=0、fixture=1、runner=1），未达到 225/0。
本轮 #17 评论 574/575 有完整交数；local 447866 B 因
`ACTIVE_ISSUE17_EXCLUDED` 保留。先闭环 A2 文档同步，再按顺序 A3
退休复核；不改期望、不减少反例，不把正常运行次数当作任务完成。

## 2026-10-14 01:50 执行位置

正常复跑许可仍有效。新 A1 已实际结束：47/18，compiler=0、fixture=1、
runner=1，#17 评论 567/568 保存命令、75 项输入和全部失败。
旧 40 项未删除，但 13 项原 PASS 退化、旧 4 项仍失败；不是 40/0。
本轮先完成当前文档精审同步，然后按用户顺序运行 A2 native、A3 退休复核，
不改期望凑数。A1 的 Temp 409716 -> 0 B；local 83735 B 因
`ACTIVE_ISSUE17_EXCLUDED` 保留，不绕过清理边界。
随后原 A 继续真实父体/尾部、逐颗授权、真实返回消费者和实测失败修复；
K2 三 Host 仍以完整生成账、身份及实际用途门为前提。批次、发布和完整
玩家可见机制与效果同步 Goal 均未完成。

在 Orca 的 `multiplayer_mod` 项目、现有 `main` 工作树中继续：
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`。
不搬动游戏目录，也不为换会话新建缺少父游戏依赖的工作树。
管理迁移已经结束；最新产品增量与未覆盖项见当前状态和 Gitea 实时记录。
本文件末尾的提示词可在每个新会话重复使用。它要求 agent 自行读取 Gitea，
不把某个版本、提交、候选或本文件的历史快照当作永久接续点。

## 2026-10-14 开闸后下一步

用户已批准正常复跑，全线解冻；下方历史“拒绝复跑”“静态 only”不再生效。
不以诊断零错误、读码确认或内存对照代替套件结果，也不为凑绿改期望或删反例。
原 A/K2、原 Run 及主协调仅调度/审查/独立验证/记录/同步的分工不变。

1. 完成 A 开闸后三次启动失败的真实记录。三轮均未到断言，`checks=0`，
   fixture `exit=-532462766`；首轮缺生成前/完成回执，三轮原始命令和
   单独 runner 退出码仍欠完整证据。已有结果不得回填，失败不得包装成通过。
   见[独立记录顶部](dsh-independent-review-20261013.md)与 #17 评论 558。
2. 原 A 修复 Range/Gun 忠实夹具与尾部匹配、接齐 client runner 生成前/完成
   回执，保持 hook 和拒绝控制。接着按
   `tests/test_projectile_reflection_client_authority.ps1`、
   `tests/test_projectile_reflection_native.ps1`、
   `tests/test_projectile_reflection_native.ps1 -ReviewRetirement -ExpectFailure`
   的顺序真跑。逐轮新输出、完整命令/输入路径字节 SHA/checks-fail/退出码/
   result 路径 SHA/逐项原因，并完成清理、Gitea、当前文档和精审同步后再下一轮。
   client 原四失败要逐条交代；native `225/0` 不回退；退休 `231/4` 的四个
   精确失败不能删掉或“修绿”。现盘退休 runner 期望差异也必须原样报告。
3. K2 继续接齐三 Host 全部真实写点的生成账、来源和实际剩余消费者用途，
   删除前核当前 SHA/字节，补齐 generation/child、输入闭包及最终清理门。
   当前前提缺项记 `BLOCKED`，不是未获批准；齐备后依次完整独立运行
   Cannon、Demon、Mine，逐轮同样闭环，不硬跑、不补录。
4. 继续所有未合并候选的审查、独立验证、归档和同步；本批全部收尾后准备
   下一次预发布。既有静态结论、离线结果或本批发布都不能完成整个机制与
   效果同步 Goal，真实四端/Steam/原生边界不能被代替。

三个新 A `local/` 目录 `937599 B` 因 `ACTIVE_ISSUE17_EXCLUDED` 未清理，
不得改名或换工具绕过。旧 `BLOCKED` 不重试，`local/` 只走既有 schema 3。
不部署、不启动游戏、不执行 Unity/Wwise 原生方法体；不新增、重启、轮换
DSH 或给已结算者新任务。余额耗尽仍 `0/12`。

## 2026-10-14 当前下一步

本节优先于下方 `df75da1adcb25810e534229d5b1b451ed702ad38` 之前的快照。
仍只接续原 A/K2，不新建、重启、补位、再次轮换或给已结算者派新任务；
明确余额耗尽 `0/12`，主协调不代实现。具体身份见[独立记录顶部](dsh-independent-review-20261013.md)。

1. A 继续两反射源与原夹具：以真实内层原体/独立账证明嵌套隔离，明确
   veto 相对产品 prefix 的顺序与授权调用归属，再闭合逐 pending 寿命、
   七父完整副作用、Gun 真实返回消费者及多弹/乱序/单拒/重复/重入。
   `68862FCF...` 两新场景仍未接受；当前不批准正常复跑，实跑仍 `40/4`。
2. K2 将来源/完成身份/实际消费者用途接到三 runner 的全部真实生成点，
   不能只加 helper。删除前核对当前身份，保留必要共享输入/脚本/失败证据，
   统一拒绝缺失清理或生成终态，保留已有 `unprovenChildren -> problems`
   失败链。预审、冻结、新轮登记后才可进行三个 Host 完整独立回归。
   精确恢复、PID 内存矩阵 `13/0` 与旧第 208 个变异失败都不改写。
3. 继续全部未合并候选的独立处理。G 原 18 输入身份与窄离线结论已复核，
   但 G/C/F/E 联合 132 门未满足；#22 的 Chest null 说明和持久化格式边界
   仍待处理，F20/Goop/F7 等 runner 未获执行许可。不能用已结算、自证数字
   或拒绝行为替代完整机制同步。整批闭环后才准备下一预发布。

本次只记录静态审查，`0 -> 0 B / NOT_CREATED`，无套件、Temp、删除或原生
执行；旧 BLOCKED 不重试。最新原生接受仍 V47/p131，完整 Goal 保持开放。

## 2026-10-13 第五代后续的当前下一步

本节优先于下方上一文档闭环 `fd987c0451442eaf9405241394e3061d710fa59f`
的快照。只继续原 A/K2，12/14 已归档关闭、余额耗尽 `0/12`；不新建、重启、
补位、再次轮换或给已完成工作者派新任务，主协调不代实现。

1. A 的两处空引用已修，不重做旧修复。接实质性的本体异常/嵌套/其他 prefix
   拒绝控制，再完成逐 pending 寿命、七父同步副作用、Gun 真实返回消费者及
   多弹/乱序/单拒/duplicate/重入；最新正常套件仍 `40/4`。
   仅两反射源与原夹具可继续静态修改，runner 和其他源码冻结。
2. K2 的 Demon/Mine 恢复已通过；新判活函数独立内存矩阵 `13/0`，
   Cannon 重复 Clear 控制及失败标签已对齐，但正常变异仍未跑。
   先补失败轮按真实来源/用途清理及 `reused` 最终回执，经预审、冻结与
   新一轮登记后才开展三个 Host 完整独立回归，旧 `BLOCKED` 不重试。
3. 继续全部未合并候选的独立审查。Goop 与 F7 runner 的子进程/所有权/
   清理/输入绑定缺口已经记入 #9 评论 526、#11 评论 527，尚不授权执行；
   不把自证数字或静态审查代替验收，不复活已完成工作者来补这些缺口。
   全批收尾后才准备下一版预发布，不自动部署或启动游戏。

来源、输入身份、控制矩阵和剩余问题见[独立记录顶部](dsh-independent-review-20261013.md)。
本次判活验证无文件和额外测试子进程，`0 -> 0 B / NOT_CREATED`；没有清理或
原生运行。完整玩家可见同步 Goal 不因恢复、13 个控制、批次或预发布而完成。

## 2026-10-13 第五代接管后的当前下一步

真实新主 `term_88874a93-4d52-46ca-b759-350c95d394ce` 已正常接管原
`run_d6efcfa69096`，消费代次 5；本节优先于下方旧交接快照。
只接续原 A/K2，12/14 已归档关闭，不新增、重启、补位或再次轮换工作者，
明确余额耗尽仍 `0/12`，实现继续交原 DSH。

1. A 先修当前逐调用状态的空引用及 client/Host 完成分支，落实忠实负控；
   继续七父同步副作用、逐 pending 寿命、Gun 真实返回消费者以及
   多弹/乱序/单拒/duplicate/重入合同。最新正常实跑仍 `40/4`，
   两反射源和原夹具之外不扩大范围，静态诊断不是套件通过。
2. K2 的 Demon/Mine 精确恢复已写盘并经主审独立逆 Edit 核验，见
   [#8 评论 520](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/8#issuecomment-520)。
   不再把下方多 `16/21 B` 的历史状态当现状；但恢复不等于 runner 安全验收。
   继续 Cannon `capture-generation` 漏检、重复生命周期控制、PID 复用判断，
   之后按新一轮审查、输入冻结和 Issue 登记开展三 Host 完整回归。
3. 继续审查所有未合并候选，保留真实失败、原生验收边界和必要输入；
   本轮文档同步不接受或提交产品 WIP，不替代每个候选的独立验证。
   全部批次收尾后才准备下一版 prerelease，不自动部署或启动游戏。

文件身份、原任务与清理边界见[交接顶部](DSH_HANDOFF_20261013.md)和
[独立记录顶部](dsh-independent-review-20261013.md)。本轮没有新主审测试输出，
临时占用 `0 -> 0 B`；旧 `BLOCKED` 不重试。完整玩家可见同步 Goal 未完成，
本批收尾、恢复或预发布都不是最终验收。

## 2026-10-13 再次换会话

用户要求新提示词，由新会话接管原 DSH；以
[DSH_HANDOFF 最顶部](DSH_HANDOFF_20261013.md) 和 #4 评论 508 为最新入口。
旧主 `term_f1ad19a9-c5cf-416e-897f-248b3e30dc14` 的原 Run 仍为
`run_d6efcfa69096`、消费代次 4；新主使用真实身份接管，不新建 Run 或工作者。
当前 12/14 已归档关闭，H4 的限定路由 90/0 不重做，只继续原 A/K2。
A 新载体及 slashId 尾部尚未通过正常套件，最新实跑仍 40/4；
K2 已跨旧机械链，但末尾 Demon 多 16 B、Mine 多 21 B，尚未精确恢复。
主审新原日志锚点证明偏差早于 NEW1137，不允许通过枚举旧步骤换行凑 hash。
最新文件身份、剩余缺口和精确恢复锚点见交接及独立记录顶部。
本次只交接，不把本批收尾、预发布或新提示词交付当作完整 Goal 完成。

## 2026-10-13 本轮收尾与发布目标

本节记录用户在 D24 之后的最新指令，覆盖下文历史并行数量与暂停描述：

- 前主交接后，新 Goal 已用真实终端 `term_f1ad19a9-c5cf-416e-897f-248b3e30dc14`
  正常接管原 `run_d6efcfa69096`；Orca runtime 切换后，同一协调终端
  核实归属并恢复原绑定，`consumer_generation=4`，三个原 Task 身份不变。
  当前接续以 [交接文档最顶部](DSH_HANDOFF_20261013.md)、#4 评论 476/483
  及 #13 评论 497/498/500 为准。H4 首轮 `90/3` 和完整跨度失败保留；
  修复后真实生成体八控经冻结复验通过，第二轮正常 route 为 `90/0`、`exit0`，
  三个完整入口跨度及 333 条输入记录/319 唯一路径稳定。
  Temp `8653145 -> 0 B`，正常/失败两份必要回执合计 `782068 B`。
  H4 的五个测试/证据路径已同步 `1e2a6a66a9d9a3227152656c6961b9a16d76385f`，
  本人有效结算后已按授权归档关闭；只接受源绑定 World 路由离线任务。
  已明确解除 A 两反射源及原夹具冻结继续原任务。
  A 最新实跑仍为 40/4，44 例夹具的静态诊断不等于正常通过，七父完整合同未验收；
  K2 继续纯内存精确恢复，已推进旧机械步骤至 OLD2955，
  但后续成功 Edit 链尚有 16/21 B 差异；
  未达两个完整 SHA 检查点前不写回、不运行旧基底。
  这是完整 Goal 的接续，不是新产品检查点，也不重新执行旧单轮许可。
- **不再增加 DeepSeek Harness，不重启失败终端、不补位、不给已完成者开下一轮。**
  现有 14 个先收尾；未完成但暂停的继续给出原任务的具体下一步，已完成的先归档再关闭。
  先前「维持 7–10 个实际工作者」不再作为本轮补位依据。
- 用户随后仅批准 K2 会话 `df251671-2a8a-4f23-8dcc-f5441dcd2b14` 轮换一次。
  已在原终端用 `/new` 建立 `ea2597c8-c935-46e3-8454-00366b86093d`；
  原 Run/Task/Dispatch 不变、任务未结算，A/G/H4 不轮换。详情及尚待核实项见
  [K2 接续检查点](issue8-k2-checkpoint-20261013.md)，这不是新增任务或普遍补位许可。
- 实现仍交给 DSH；主协调负责调度、审查、独立验证、记录和同步。只有连续 12 次明确余额耗尽
  才允许主协调自行实现，当前确证为 0；限流、超时、`turn max-tokens`、`agent_readiness` 不计入。
  消息入队、`input_accepted` 和 PTY 存活不代表正在执行任务。
- 本次收尾盘点为 **12/14 已归档关闭，只继续 A、K2 两个原任务**。
  归档回执见 Gitea #4 comments 377–380、391；C16 的静态交付及主审失败见 #6 comment 390
  和 [C16 主审记录](issue6-c16-final-review-20261013.md)。这不是产品机制完成率，
  也不是代码已合并的证明；已关闭的失败候选不自动重开下一轮。
  G 已本人结算，证据文档同步 `18f7cf021943f7e4321a438a8e9aef80b918d3d2`，
  `retained/user_takeover` 释放回执后按授权精确关闭并回查 `exited`；不再向 G 派新工作。
  H4 的本人结算 `msg_d28412024a7c`、五路径归档、`retained/external_terminal`
  释放回执及精确关闭后 `observation=exited` 见 #13 评论 500；不再向 H4 派新任务。
- 用户已授权：**这批 DSH 全部收尾后发布下一个新版本**。先完成候选审查、必要的独立验证与
  精确路径同步，再从明确的提交构建、审核包内容和校验值并发布 Gitea Release。
  尚未接受的候选不得夹带为已修复；未经新一轮实机验收的包明确标为预发布版并列出验收边界。
  本次发布授权不等于部署正式插件、启动游戏或执行 Unity/Wwise 原生方法体的授权。
- 完整玩家可见同步 Goal 仍 active。终端全部关闭、离线测试通过或发出预发布版，
  均不自动关闭完整 Goal 或尚未满足验收条件的 Issue。

未合并候选的当前阻断项见 [项目状态顶部](PROJECT_STATUS.md)。后续以实时 Gitea、
实际源身份和独立回执更新，不把本次盘点固定为永久状态。

用户于本轮要求换会话继续。原四个 DSH 的句柄、当前状态、待审输入和归档步骤见
[四个 DSH 接续提示词](DSH_HANDOFF_20261013.md)。换会话没有完成或暂停完整 Goal，
也没有新增工作者、重新执行旧许可或直接关闭未结算终端的授权。

### 本批验证进展

- K2 的 V04 Smoke 已经主审独立复跑 `42/0`，不含 P05；S2 早期获准轮编译失败后，
  补齐夹具依赖的主审独立轮为 `15/0`，清理和源码身份已写 Gitea #8 评论 420。
  新引用围栏下 Cannon 前两次正常入口均整体失败：先是编译前 residual 计数不符，
  后是基线 `610/0` 与 API 元数据编译通过后，旧四参数策略正则拒绝当前五参数 `Row(...)`。
  当时 254 个变异未开始。第三次基线 `610/0`、接线通过，但第 208 个
  `capture-generation` 变异未被捕获，余 46 个未运行，整体仍失败，详见 #8 评论 453。
  三个 Host 完整套件尚未验收，不把窄项通过当作 B/J 联合候选可提交。
  随后三个 runner 被 K2 的 `RD` 读函数与 `Remove-Item` 别名冲突误删，根因已记评论 445。
  Cannon 曾在恢复过程中又被旧基底覆盖，运行前 SHA 门已拦截；17:29 精确恢复后
  才运行第三轮。Demon/Mine 当前仍是旧基底，尚待原 K2 从真实编辑链恢复，
  不准用旧 HEAD 直接覆盖 WIP，不执行历史脚本或重试 BLOCKED 清理。
- G 主审独立轮 `116/0` 已验证默认 p132 与合法 p1 完整接收链；
  随后源身份接线修正后的兼容轮为同伴 `116/0`、R13 `91/0`，
  132 合法入场和 131 拒入各有实跑控制，见 #13 评论 431。
  G 已完成本人结算和证据归档关闭，六项产品/测试仍须与 G/C/F/E 协议候选联合核验后
  才能明确路径同步，不扩张为原生或整个 #13 已接受，也不恢复已完成者。
  旧 `103/0`、`105/1`、编辑事故、夹具修正与 `107/0` 分别保留。
- A 实跑历史为 36/7、40/21、40/8、最新 40/4，见 #17 评论 455、457、464、465。
  新静态 scope 修改未复跑，七父的多弹授权、完整同步副作用和返回合同仍开放。
  真实 `condition` 枚举和布尔夹具不符的发现不能被窄测试掩盖。
  H4 早期七树内存语义归零不等于套件通过；预检拒启、独立子记录留证、
  完整方法 AST 绑定与首次正常 `90/3` 均曾失败。其后修正真实生成体合同，
  冻结复验后正常 `90/0`，仅该离线源绑定任务归档接受，详见 #13 评论 498/500。
- 上述已执行轮次的输入、回执和即时清理见
  [四个 DSH 主审记录](dsh-independent-review-20261013.md)；
  任何后续改源都须新身份复核，未结算终端不能直接关闭。
- 两处 K2 旧失败 Temp 根的定点清理已被消费者门拦停，保持 `BLOCKED`、0 删除，
  不因所见进程随后消失而更换过滤规则重试；这不阻塞其他原任务继续。
  新两次 Cannon Temp 清理也被 `rejected: blocked by policy` 拒绝，
  分别保留 23 文件/1126760 B、62 文件/2478002 B；完整路径见主审记录，不换方式重试。
  第三轮 Cannon 清理因 ORPHANS 阻断，保留 894 文件/48266928 B；
  已查出至少一例 PID 复用误判，未来工具需修精确身份判断，本轮 BLOCKED 不重试。

## 2026-10-12 换会话交接（**已被 2026-10-13 恢复工作覆盖，勿当当前暂停指令**）

> **状态更正**：本节记录的是 **2026-10-12 当时的暂停决定**（用户要求 A 收尾、记录 B 后暂停当前 Goal）。
> 该暂停**已被下文「2026-10-13 接续状态」正式取代**：工作已恢复，主审复跑完成，文档集成准备已获授权。
> 保留本节只为交代 B 的未提交身份与 `RoomPresentation.cs` 用户修改的来源，**不是**当前入口指令。

用户要求 A 收尾、记录 B 后暂停本会话，完整同步 Goal 未完成。
A 已提交 `089cdad17e1e3b44291a2834176879feee0e5619`，#20 已关闭；
B 的 96/0 离线回执和五个本地未提交文件身份已保存，但实现尚未获主助手独立审核。
另有 `src/EtgMultiplayerRoomPresentation.cs` 用户修改未提交，不覆盖、不混入旧构建证明。
详见 [本次交接](SESSION_HANDOFF_20261012.md)。下一会话仍先读取实时 Gitea 和当前磁盘。
用户明确 Pi 余额用尽，不要继续派 Pi，不自动唤醒或换池。

## 2026-10-13 接续状态（#14 离线交付与并行分工）

#14 已交付**离线**可追溯验收矩阵与轻量检查器，主审**两轮独立复跑**确认：
首轮 **51/0**（**历史回执，保留**），收紧源位移判定后 **57/0、`exit 0`**、守卫 `G8` 仍 `SKIP`、
4 个输入 SHA/mtime 前后 STABLE；合成证据合同 8 行 `PASS`；
临时目录总账 40 项 CLEAN=38、BLOCKED=0、未创建=2，226,006 → 0 字节、39 次动作。
**当前工作区**下真实矩阵判 `INVALID`：受审快照 23 个文件中有 3 个（`Companions` / `Goop` / `NpcTradeLedger`）
在审核之后被别的 worker 改动，属**源位移、不是检查器回归**——**因此当前不能写「引用绑定全绿」**，
29 行 / 8 组的**机制验收仍未通过**，详见 [专属审查包](issue14-dsh-audit-review-20261013.md)。

三件套身份**仅供本次复跑对照**（2026-10-13 复跑期间 SHA/mtime 前后 STABLE），
不是永久封条；后续正当返工须完成新一轮自检并重新登记身份。

**该结果只代表检查器离线通过**：全目标、八组终局、全量机制分母**仍未完成**，
本轮未新增原生、Steam、四端或性能验收；矩阵自身的机制验收结论仍是 `NON-PASS`。

当前身份与并行事实（不要沿用旧说法）：

- 当前磁盘正式插件是**未接受候选** `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293`；
  **V47 仍是最近接受的原生检查点**。不得再写「正式 DLL 仍为 V47」当作当前事实，
  也不得把其他工人的**未验收**改动说成已接受。
- **顶层 DSH 共 10 个已派**，第 10 个是 **J**（任务 **#8**，见 comment 284）。
- #19（C）**以最新段为准**：**已合入的只是离线合成层**——第三轮主审在四个冻结输入身份上整套复跑
  **`143/0`、0 跳过、`exit 0`、源身份 STABLE、新 Temp `12,587 → 0 B`**（#19 comment 286 已登记），
  已由 `2918355 fix: 加固离线诊断取回并记录验收边界 refs #19` 同步 **8 个路径**（本文件与
  `PROJECT_STATUS.md` 的 #19 段、专属证据 [issue19-dsh-fetch-review-20261012.md](issue19-dsh-fetch-review-20261012.md)、
  维护者提示词 `DIAGNOSTIC_LOG_FETCH_PROMPT.md`、runner `tests/test_fetch_diagnostic_log.ps1`、
  entry `tools/fetch_diagnostic_log.ps1`、core `tools/diagnostic_log_core.ps1`、transport `tools/diagnostic_log_transport.ps1`）：
  entry `7185E521…`(1,471 B)、core `51156619…`(32,871 B)、transport `64C2FFBE…`(15,393 B)、
  runner `64E0EBCF…`(127,367 B)；**可变文档的哈希不在本摘要里重复**（避免摘要与证据互相引用的哈希循环），
  以专属证据为准。
  **真实服务整体验收仍未完成**：真实**飞书通道 / 凭据归属 / 产品输出祖先 TOCTOU 均未验收**，
  上传/撤回/轮换与游戏侧从未运行；更早的 **138 整轮失败**与 **142 失败**记录**保留**，不清零、不改写。
- #12（D）**本轮落地的是离线窄增量**（#12 comment 321）：主审独立复跑 D8 冻结版 `37B76BC0…` 得
  **`175/0`、`protocol=132`、`SPANS 83`、17 项输入前后 SHA 相同、runner 与 span 两个真实 child 终态且排空、`exit 0`**；
  失败分支（真实 span 超时）被严格拒绝为 **infra `exit 7`**（**不是产品红、也不是「变异体被杀」**）；
  `linger`（父退出后继承管道仍开）**本环境未复现**，按「未复现」保留，**不说通过**。
  **`protocol=132` 来自未提交的并发输入，不等于 origin 现状**；真实**原生 / Steam / 真实四端 / 默认 D3D11 性能仍未接受**，
  `#12` 保持 open；专属证据 [issue12-dsh-floor-readiness-review-20261013.md](issue12-dsh-floor-readiness-review-20261013.md)；
  台账只在 `groups` 内 `id=floor-readiness` 追加**独立子对象** `lobbySeatReceiptBinding`
  （`status=independently-accepted-offline`，与 `remaining` 序号无关），
  **不改原 status/implemented/remaining、不让任何原生待办变 closed、不改分母、不重排 JSON**。
- #6（C）**本次收录 = 主审独立复跑通过的离线窄项**：客户端 `HandleActiveItemUsed` 摘除 pending 前必须核对广播应答里的
  发起者槽位（`packet[25] == (byte)mySlot`），其他玩家同 `itemId`/`ordinal` 的应答不再误清本进程尚未被应答的请求，
  重传与共享治疗去重保留；runner 同时把结果目录契约收窄为**首选路径已存在即拒绝且零写入**（CreateNew + 独占句柄 +
  `Flush(true)`、证据落新 GUID、`finally` 不重建被拒目录、快照不落完整命令行、pid 必须正整数）。主审独立复跑：
  普通 `48/0`、私有去 owner 门禁变异 `48/12`、安全 `31/31`，两轮真实 `exit 0`，Temp `99,721 → 0` 与 `3,665 → 0`；
  普通回执 `83B18A39…`(21,217 B)、安全回执 `C76BE092…`(24,170 B)（`local/issue6-active-authority-20261013/`），
  C6 旧两回执 `B09F7AEC…`/`F3EF3F2D…` **保留不改写**。台账只在 `groups` 内 `id=authority-events` 追加**独立子对象**
  `activeAnswerOwnerBinding`（`status=independently-accepted-offline`，与 `remaining` 序号无关），
  **不改原 status/implemented/remaining、不挂任何 remaining 序号 closeout、不改分母、不重排 JSON**。
  **不是全 #6 完成、也不是全 Goal 完成**：31 项安全控是 runner 契约控制而非产品机制数；`SubmitActiveProfile` 三个同名重载
  入口的 ordinal 分配与提交前校验未覆盖，profile 7/9/10 主机重传响应点与「从未执行的 ordinal 不得假回 Executed」仍未实现，
  真实 Unity/游戏内/Steam/四端未验；`#6` 保持 open。专属证据
  [issue6-dsh-active-authority-review-20261013.md](issue6-dsh-active-authority-review-20261013.md)。
- #7（I）**已同步**：12 路径随 `005653263acfdfdea3e3a048025ad4fbc6a508f7` 落地、四方 HEAD 一致。
- #10（F）**本次收录 = 主审离线验证的三处窄修复**：旧层对账中付款者已持久 `Paid` 的回执不再被判为终态冲突
  （`NpcTradeCodec.CanAdvancePayment` 只额外放行 `Uncertain→Paid`），付款重试携带真实 `Payment` 回执而非空查询，
  主机对不前进的回执不再写假诊断；**付款 helper 在结果楼层 gate 之前**，因此旧层付款可对账为 `Paid`，
  而**旧层奖励的 `Result` 仍不得在新层重领**。主审独立复跑：`350 + 175`、38 case、36/36 变异体、
  13 输入 STABLE、`compilerChanged=False`、`exit 0`、Temp `5398300 → 0`、76 子进程全 Waited
  （`local/issue10-20261013-031403033-d8358d10/result.json`）；本轮无旧 local 删除、无新试验产物。
  **不声称整个 NPC 或全部可见同步完成**：证据层仅普通 CLR + 受控原生/传输/存储替身，无 Unity 原生方法体/四端/Steam。
- #7（I）**本次收录 = 主审独立复跑通过的离线窄项**：客户端**已完成**恢复回执在合法新楼层代次上**只续期、不重放 native**——
  同一 `player`/`host`/`connection`/`journal` 身份、合法新 `Dungeon`/`data` 与 ready 门齐备才续期；失败、`quarantine`、
  旧代与身份漂移仍拒绝，新的活 `player` 不得采纳另一个活 `player` 的已完成回执。主审三轮均真实 `exit 0`、source fence
  无漂移：楼层回执 `10/0` + `base 65/0` + `postinventory 96/0`；第二轮 `10/0` + `equipment`/`hostcontinuation` 两入口
  `PASS/compile0/test0`（这两个旧入口没有同形 checks 总数，未造数）；`SafetySelfTest 16/0`。三轮 Temp
  `30,692,382/86 → 0`、`30,862,639/88 → 0`、父安全根 `150,295/23 → 0`（父根数字不代表全部子控制累计）；回执 SHA
  `569F8DD9…`、`1F9A5A3A…`、`17771ED4…`（`local/issue7-main-review-20261013/`）。**不是全 #7 完成、也不是全 Goal 完成**：
  Unity 世界、NPC/drop/native 执行边界仍为替身，进程/文件检查不是内核穷举或 TOCTOU 证明，主机恢复仍是楼层边界续局。
  实现与 9 条精确提交路径见 [issue7 恢复专项](issue7-dsh-recovery-review-20261013.md)（§14 实现、§15 验收）。
  B 的诊断日志工作与 A 的反射工作**均未获接受**；**I 是 #7 恢复任务**；其余 E/F/G/H 在实施中。
- #13（H，音频）**本次离线窄增量已获主审独立通过，已同步 `c643c29abdbddafb74cb3105c8511984e9845fd5`（只离线）；历史返工如下**：AuthoredAudio 播放恢复合同
  （有界原地重试 → 按 lease 有界待办 → 待办满以"接收不回 ACK"形成真背压 → 同 lease 的 End/Position 按到达顺序排队 →
  进入 `PostEvent` 后绝不重放）之外，主审在提交前发现 hold 调度只从队首 lease 取、而持续补货的队首永不空 → 后面的健康
  lease 被饿死。已先红后修：纯内存探针（反射调**真实** `TryTakeAuthoredAudioPlayback`，形状"首 lease 63 + 第二 lease 1"，
  每拍补到 64 再取 8）修复前 `servedFirst=512 servedSecond=0`，真实 tick/inbox 控制同样失败 →
  `SUMMARY checks=355 failures=2`（其余 353 条全过，`local/issue13-audio-20261013/review-fair-red-final.json`，22,240 B，
  `A6CD89493601E9DB9E285BD43149422ADFEEBA6AAE2532EBB0F24FB37047EA07`）；最小修复 =
  `TryTakeAuthoredAudioPlayback` 服务后把该 lease 轮转到队尾（`src/EtgMultiplayerAuthoredAudioPlayback.cs`
  `F7CF65B2C87071A086AAA6AC81161D395B3F46D7BA54494C0D78E5DAEE3C41A0`，20,605 B，上一版 19,860 B `726A10B8…`）；
  绿控 `checks=355 failures=0`（`review-fair-final2.json`，21,753 B，
  `EB96B5C488FD55D63C062577D620B44C3F7FCA0E0187DEBE207038E9CB4FDC3D`，`sourceBound=true`、`stable=true`）。
  七路变异（`mutation-fair-7b441af3476546a2a12683bf66e0ec42.json`，43,400 B，
  `4CD15DBEDF03B02A4514DB51574169C4E1587B5709F620E7F86AF56B5D3F5133`，`passed=true`、`problems=0`、`baselinePins 9/9`、
  `unmet=0`、`fixtureRemoved=true`）：green 0、red-baseline 16、m1 2、m2 1、m3 8、m4 3、新增 `m5-hold-no-rotation` 2
  （恰好杀掉两条公平性新控），每项 compile/terminal/fence/cleanup/infra/expected/summary 合取真通过。
  **主审已独立复跑本返工（#13 comment365，不是 worker 自报）**：`tests/test_authored_audio_mutation.ps1 -Label main-h-fair-v2`
  外层真实 exit 0，当前 `355/0`、固定基线 `5acebfb8624139c151de01612154e43ca62c906c` 为 `355/16`、m1/m2/m3/m4/m5 = `2/1/8/3/2`
  （m5 恰好命中两条公平性控制；真实 tick 控验证第二 lease 自身 `GameObject` 的 `PostEvent` 一拍内恰一次、纯探针峰值 64，
  不再把失败位置调用当成功、也不偷增队列上限）；27 批输入稳定、4 关键文件 SHA+mtime 前后相同、七个 review PID 均终态；
  独立回执 `local/issue13-audio-20261013/mutation-a63f4e74ce5e4676a2ce672273e5dd29.json`，43,404 B，
  `6AD5981D818A540F163AB5640CAFE13B580E4F0B86F2E0A8C4772D2711B97A2C`，父 Temp 5,366,700→0、无旧产物删除。
  **本次收录仅"主审独立离线窄增量通过"，未同步、未原生。**
  台账只在 `groups` 内 `id=owned-presentation` 的**独立子对象** `authoredAudioPlaybackRecovery` 更新（`state` 改为
  `fairness-rework-offline-narrow-increment-accepted-not-synced-native-open`，`evidence`/`independentEvidence` 换成本轮两回执；
  **不改原 status/implemented/remaining、不挂任何 remaining 序号 closeout、不改分母、不重排 JSON、不新增完成计数**）。
  **不是全 #13 完成、也不是全 Goal 完成**：证据层仅普通 CLR + Wwise 替身，无 Unity 原生方法体、无真实听感/四端/Steam/性能终验，
  故障驱动拒绝模式尚未由主审独立全跑；`protocol=132` 是工作区并发输入而非 origin 现状；WorldRoute 两文件
  （`tests/AuthoredAudioWorldRouteTests.cs`、`tests/test_authored_audio_world_route.ps1`）只有旧 worker 69/0 证据，
  本次**留未提交**待后续独立验证，不回退、不称已验；`#13` 保持 open。专属证据
  [issue13-dsh-audio-review-20261013.md](issue13-dsh-audio-review-20261013.md) §22。
- 协调规则（**2026-10-13 D24 历史修订；并行补位要求已被本文件顶部的最新收尾指令覆盖**）：
  - **实现全部交给 DeepSeek Harness（DSH）**。主协调只负责**把关审查、独立测试、同步**这三件事，
    **不亲自实现、不插手其他环节**。
  - 并行上限 **10 个**，同时**尽量保证实际在干活的不少于 7 个**。
    这是 D24 当时的调度要求，现已停止补位；「最多 6 个 / 3 次」更早规则也不恢复执行。
  - **实际调度核验**：`input_accepted`、PTY alive、消息入队**都不算在真干活**；必须**读终端及时接续**，
    以**完成**或**等待审批**为真实状态，不得拿「已派单/已入队」充数。历史并行目标为 **7–10 个、上限 10**；
    **连续 12 次明确余额耗尽**的判据（当前 **0 次**）继续有效。
  - 渠道共 **3 个：两个低余额 + 一个高余额**，三个渠道的余额**均已补过（充值到位）**。
  - 只有**连续 12 次明确「余额耗尽」**，才允许主协调亲自下场实现（当前 **0 次**）。
    **超时、限流、turn max-tokens、agent_readiness 一律不算**，不得拿它们凑数。
  - 并发核验按 **Orca 任务句柄 + 实际 task-specific 工作**，**不得**用本机 pwsh 进程计数代替
    （一个 agent 可能对应多个 pwsh 进程，也可能一个 shell 都没有），也不把派单数当恒定并发值。

## 当前主线

实现并验收全部玩家可见机制与效果同步。从 **Gitea 与实际源码共同核实的最新合法基线**继续，
不是重做整个项目，也不缩减成单项所有权修复、八组首轮或某个 Release。
九月和十月初旧计划已退役，不恢复旧待办；83 项只用于历史兼容测试。
此前已实现的会话、战斗、奖励、世界、Steam、前厅、NPC、恢复及界面能力继续保留。

## local 清理入口的当前边界

[#20 执行验收](issue20-execution-20261012.md)已完成：唯一入口
`tools/prune_local.ps1` 的旧 schema 1/2、`-Before` 盘点及只读匹配仍不可删除；
独立 schema 3 须先 `-PrepareManifest`，逐文件核对计划后再以精确 SHA256 和
`-ConfirmQuiescent` 执行。已验证真实 NTFS 句柄、全项预检、中断留证及一次性计划。
99/43/137 项回归和反射 runner 的 225 项接入验证通过，真实清理 9 文件 / 328,494 字节。
新 runner 必须先记录生成来源，不能补录旧目录。旧策略 BLOCKED 不重试，
未知/活跃/回退用途及未审残留另记，不用其他删除命令绕过。操作说明见
[存储清理](STORAGE_CLEANUP.md)，不将已退役历史样例重新执行。
这不取代下述产品开发 Goal，V47 仍是最近接受的原生检查点。

## 每次开始必须读取 Gitea

1. 读父目录与本仓库 `AGENTS.md`。执行 `git status`、核对 remote、`git fetch origin`；
   先保留并理解本地未提交工作，不自动 pull、reset、rebase 或覆盖。
2. 必须通过现有 `tools/gitea_api.ps1` 和安全存储主动读取 Gitea 实时进度：
   最新提交、开放 Issue、相关 Issue 的评论、里程碑和发行记录。
   列表按页读到末尾；判断接续点前，至少完整读取主目标和相关未完成任务的正文及评论。
   不以 `gitea-tracking-import.json`、旧会话记忆或本地旧文替代服务器查询。
3. 用 `git show origin/main:docs/current/PROJECT_STATUS.md` 等命令读取远端 main 的
   最新状态、接续规则、开发与协作说明，并与本地版本和未提交工作比较。
   具体 API 入口见 [Gitea 协作](GITEA_WORKFLOW.md)。
4. 从这些记录定位最新已接受检查点、进行中的 Issue、失败与未覆盖项、未合入候选。
   再核对实际源码、协议、DLL、部署和包身份；最后一次提交不自动等于已接受产品版本。
   已接受的更晚增量优先，已关闭的候选不重复做，旧开放记录不自动复活为待办。
5. 先给出简短中文接管摘要：远端提交、可信基线、本地差异、当前 Issue 和下一步，
   随即推进。本次用户指示优先；出现真正冲突时明确说明，不盲信任一文档。
   NAS 不可用时标记读取/同步受阻，列出最后可信本地记录，不谎称已读到最新远端。

## 迁移时的起点快照

以下仅记录 2026-10-12 迁移时的状态，**不是每次重做的固定顺序**。
当时为 `0.9.6 / p131 / V47`、287 源码，前驱 V45，V46 候选未接受。
[V47 检查点](../../local/sync-implementation-20261009-084000/checkpoint-v47.md)与
[发布收口](../../local/sync-implementation-20261009-084000/v47-release-closeout-20261011-2130.md)
只作历史身份锚点。后续必须按 Gitea 实时状态判断下列工作是否仍待完成。

1. 复核 [弹丸原生所有权转移提案](../../local/sync-implementation-20261009-084000/pi-shot-next-20261011-190935-083/REPORT.md)
   是否仍未合入。其 95 检查为现行 15 失败、提案 0 失败、8 个编译变异被杀死，
   只证明离线提案范围。以最新源码绑定的反例、回归、变异、审查和原生验证完成最小修复。
2. 根据最新代码和仍然存在的缺口继续全量同步。八组是组织维度，不是完成分母：
   原生权威/事件、恢复命名空间、时钟预算、Goop、NPC 结果事务、展示租约、
   楼层就绪、独立拥有者的表现。全量语义机制分母仍须建立。
3. 不遗漏同伴/orbital、Phantom、音频、粒子与复合特效、特殊路线、
   Boss 全生命周期、统计/结局、真实四端故障组合和当前默认后端性能。
   这是当前全可见同步目标的范围，不是重新挂起九月旧任务。
4. 按机制集中修复，离线反例和回归完成后审查、冻结，再批量原生验证。
   不为每个小编辑反复开场，不以离线绿色或一次通关代替整项验收。

## 2026-10-12 后续增量

#5 的 Owner/SetOwnerSafe 退休修复已进入当前源码，101 检查前后 16/0 失败，
9 个有效编译变异及相关回归完成；另修复测试封装错误 PASS。
见 [所有权增量证据](issue5-owner-transition-20261012.md)。不要重新套用迁移时的旧 patch。
随后完成 [世界/玩家通道排他增量](issue5-world-channel-20261012.md)：119 项相同夹具
前后 16/0 失败，再补预算反例后 121/0，三个定点变异及完整构建通过。
已登记世界弹丸不会继续发布为第二个玩家展示生产者，也不会耗尽玩家捕获预算；
不删除世界 ID，不改原生 Owner/Shooter 或伤害。
这些只是离线增量，没有正式部署或 Unity 验收，V47 仍是最近接受的原生检查点。
后续先核对 Gitea 是否又有更新，再继续客户端反射权威回传、Agunim 反向归属、
原生池化/世界生产者联合执行、机制分母与其他可见同步缺口。
上一增量的四次测试已实际清理；本轮七个测试范围清理受策略阻止，未回收
10,299,698 字节，不重试绕过。本轮构建只保存必要身份记录和活跃候选，
没有新增整套源码快照；容量口径及保留用途见各自证据，不把旧 BLOCKED 写成已清理。

#17 的 [客户端反射失败基线](issue17-projectile-reflection-20261012.md) 已建立：
16 项完整成员离线检查中 6 个控制通过、10 个反例失败，该轮未修改产品。
旧世界样本会覆盖本地反射后的速度、伤害、碰撞标记与外观；主机已产生反射后的
字段下行控制通过。不要把失败基线当成已修复，也不要只停用客户端校正就宣布完成。
接着完成合法请求、主机接受/拒绝、原生回调及各端最终结果，同时保留所有权与
Agunim 连续反射、伤害归属、VFX/音频、池化及恢复边界。两轮测试清理继续受策略阻止，
261,621 字节未删除，具体口径见该证据。

其后实现 [反射交接核心](issue17-reflection-handoff-20261012.md)，首轮 49 项 / 4 失败
修正并补控制后为 55 / 0，可靠生命周期 245 / 0，全量只构建通过。
这是绑定命名空间和参与者代次的交接/执行闸门；该阶段尚未接入插件、消息或原生反射，
旧 16 / 10 覆盖反例仍开放。后续主机接入见下段，不重复已完成的核心。
本增量三轮测试的 616,249 字节清理仍 BLOCKED；构建直接使用现有输入，
没有新增整套快照，没有正式部署。

随后完成 [主机同步反射入口](issue17-reflection-native-20261012.md)，原栈 prefix/finalizer
接入真实安装和生命周期入口，避免递归重复其他补丁并保留原异常。
CLR Harmony 夹具完整卸载后 35 / 0，核心拆分接口 62 / 0，三个编译变异被杀死，
玩家弹丸 121 / 0，全量 289 源码构建通过。
客户端反例重跑仍为 16 / 10 失败，**不把主机同步接入当作客户端权威已修复**。
下一步按实时 Issue 继续客户端合法请求、主机接受/拒绝、停止/状态传递、
授权和结果重试、真实拥有者模拟及父调用者同步语义；
验证 Owner/Shooter、碰撞/伤害/统计、Agunim 连续反射、VFX/音频和恢复。
本轮测试输出 3,398,428 字节清理仍 BLOCKED，未重试绕过；
构建只保留必要记录、当前共享候选及编译参数，没有部署或 Unity 原生验收。

再补齐 [反射参数与观测编码](issue17-reflection-observation-20261012.md)：
可解析的原生 Owner/Shooter 使用玩家代次或当前楼层敌人 ID，规范字节绑定完整租约；
未知对象不伪造为无对象或主机玩家。编码 60 / 0、主机 CLR Harmony 钩子 47 / 0、
四个编译变异及 290 源码全量只构建通过。
这只是参数和公共字段的跨进程数据基础，不是可恢复全部原生组件的快照，
也未接入客户端请求/授权/结果；旧客户端 16 / 10 本轮未重跑或改写。
继续上段的真实拥有者模拟、父调用者语义和完整最终效果，不重新实现已完成的编码。
六个测试范围的 1,373,808 字节清理仍 BLOCKED；必要构建记录及共享候选共
4,038,385 字节，没有整套输入复制、正式部署或原生验收。

随后完成 [反射六阶段投递](issue17-reflection-delivery-20261012.md)：窗口 16、
重试 0.25 秒，明确存储 ACK 与业务终态，严格校验阶段来源、路由代次与消息租约。
最终 66 / 0，六阶段真实 UDP 回环、共享路由错对象拒绝和连续 258 次交接控制通过；
核心 62 / 0、主机 CLR 钩子 47 / 0、四个定点编译变异及 292 源码全量只构建通过。
这不是游戏客户端接入。阶段分派与原生委托仍为夹具，不透明状态不是完整原生组件图，
旧客户端 16 / 10 本轮未重跑或修复。
下一步接入真实连接认证、游戏分派和恢复生命周期，再完成原生状态、
真实拥有者模拟、父调用者语义及最终效果，不重复已完成的投递层。
15 个测试范围共 2,949,018 字节清理仍 BLOCKED，未重试绕过；
必要构建记录、共享候选和响应共 4,048,903 字节，无整套输入复制或正式部署。

随后完成 [反射 World 传输接线](issue17-reflection-transport-20261012.md)：真实
发送策略、World 分派、连接身份握手及生命周期入口已接入。补齐 `0xC1` 策略和
原生离局退休后，真实发送/封包/解包成员夹具为 52 / 0，五个有效编译变异、
投递 66 / 0、主机 CLR 钩子 47 / 0 和 294 源码全量只构建通过。
父分派器仍只做 AST 检查，身份/恢复和物理传输为显式夹具，没有 Unity/Steam 实测。
不要重做传输层；下一步使用当前认证通道接入原生请求、必要状态交接、唯一授权、
父调用者续接和最终结果，旧客户端 16 / 10 仍未修复。
该阶段全库 opcode 审核因旧工具多变量常量解析失败，原失败保留；后续修复见下文。
21 个测试范围的 2,532,856 字节清理仍 BLOCKED；审核证据 65,561 字节、
必要构建记录与共享候选 4,058,925 字节没有整套副本，不重复累计共享 build。
没有部署或新增原生接受检查点。

其后修复 [主机反射直接调用者收尾](issue17-reflection-callers-20261012.md)：
八个精确方法的同栈 scope 保留调用者后处理，不在内部 `ReflectBullet` 刚返回时
提前提交成功。首轮 84 项前后 34 / 0 失败，补 finalizer 排序反例后 86 项前后 1 / 0；
五个有效编译变异和 295 源码全量只构建通过。原生 body、调用者、Unity 与外部传输
仍为显式夹具；八个游戏方法签名只做元数据核对，没有原生运行或部署。
不重做已完成的主机同栈 scope；继续把认证通道接到客户端原生请求、必要状态交接、
唯一授权、异步调用者续接和最终效果。未知外层调用者及全部原生组件状态仍开放，
该阶段旧客户端 16 / 10 和全库 opcode 审核失败未重跑或修复。
十个测试范围的 1,408,822 字节清理仍 BLOCKED，未重试绕过；四份必要构建记录、
共享候选和响应共 4,063,667 字节，没有整套副本，不重复累计共享 build。

此前完成 [全库包号审核与音频 ACK 策略](issue17-opcode-audit-20261012.md)：
结构化解析多变量、AckMessage、跨非 Msg 常量依赖和五参数策略行；
最终 172 声明 / 149 包号静态可达，148 策略行无差异，解析与策略负控均通过。
既有编译 A44 复现 C0 Control/Reliable 后，窄改为 ReliableNoNagle；
全 managed Adapter 68 / 0，295 源码全量只构建通过，正式插件未变。
审核自测没有源码副本；六次必要审核记录 806,682 字节，两个 Adapter 范围
729,721 字节清理仍 BLOCKED，0 删除、未重试绕过。必要构建记录和共享候选/
响应共 4,063,667 字节，不与旧共享 build 重复相加。
不重新修复已完成的审核器，不把静态可达或托管假桥当成真实 Steam/原生终验。
继续上述客户端权威与完整机制目标；旧客户端 16 / 10 仍未重跑或修复。

随后独立复核 [客户端反射退休提案](issue17-retirement-review-20261012.md)：
默认主机 CLR 回归 86 / 0；`-ReviewRetirement -ExpectFailure` 为 92 / 4，
精确复现摘表后旧实体仍更新、已关闭 endpoint 不再拦截、同实体再次登记、
无 grant 的两个客户端分别进入夹具反射体。预期失败不能记为产品通过。
没有执行真实资源扫描、Unity、网络争抢或 Agunim 原生流程；没有修改产品。
不直接采用“本地先执行、主机摘表、再走玩家视觉通道”作为完整交接，
不以异步只重放内部方法替代父调用者同步返回与库存/物理等副作用。
下一步需同时解决旧拥有者停止、唯一授权、必要组件状态和原生调用者语义，
保持逻辑身份、世界/玩家通道排他以及 Agunim 正反/连续反射的完整范围。
旧客户端 16 / 10 仍未重跑或修复，不重做已完成的主机 scope、投递和传输。
两轮即时清理从 298,136 到 38,446 字节，删除 4 个 EXE/提取源码文件共
259,690 字节，只留最小结果与身份；旧 BLOCKED 未重试，DLL 与候选均未变。
没有构建、部署或新原生接受检查点。

随后补入 [Agunim 必要标量状态](issue17-agunim-state-20261012.md)：
私有反弹计数与动画倍率进入主机停止/最终采样；普通 190 字节观测不变，Agunim
206 字节扩展绑定租约。停模恢复接口核对六组数值配置，不重放生命周期或原生回调，
配置指纹不是授权或 VFX 身份。CLR Harmony/标量夹具 129 / 0，投递 70 / 0、
92 个真实回环 UDP 数据报，297 源码全量只构建通过。首次投递用例参数错误造成的
编译失败保留，没有把未执行测试写成通过。
这不是完整组件快照或客户端接入：恢复接口尚无客户端消费者，公共状态与委托、
摩擦和表现状态仍须按真实原生行为恢复；唯一授权和父调用者同步返回仍须共同解决。
继续原生请求/停止/授权/恢复/最终结果的端到端主线，不重复已完成的标量编码、
主机 scope、投递或传输，也不把新的离线绿色当作旧 16 / 10 已修复。
三轮测试共 280,004 -> 280,004 字节，0 删除；两个范围的 244,021 字节可再生产物
清理被策略阻止，保留 BLOCKED，不重试绕过。其余 35,983 字节是最小结果与身份。
构建必要记录、共享候选和响应共 3,954,051 字节，不重复累计旧共享 build。
正式插件仍未变，没有部署、游戏运行或新增原生接受检查点。

随后完成 [反射异常隔离生命周期修复](issue17-reflection-quarantine-20261012.md)：
失败/未结算对象的弱引用隔离不再随世界摘表或清场丢失，更新、再次反射与重新登记均受约束。
正常已结算移除不强制停弹；仅成功原生 `OnSpawned` 解除旧记录，保留原先启用条件，
veto、异常与被吞异常不算出生，晚到完成回调不能隔离新出生。
先复现 152 / 21；第一版 152 / 0 的宽松池化模型遗漏原生启用门槛，纠正后出现 154 / 3，
再修产品为最终 CLR Harmony 157 / 0（129 原控制加 28 新检查）。保留完整失败过程。
退休提案模式仍为 163 / 4 精确预期失败，不把异常隔离修复当成客户端授权或移交完成。
297 源码全量只构建通过，正式 DLL 未变，未部署、未启动游戏或新增原生接受检查点。
下一步继续客户端原生请求/旧端停止/唯一授权/必要状态/同步父调用者/最终效果主线，
不重做已完成的主机、传输、标量和异常隔离增量；旧客户端 16 / 10 仍未重跑或修复。
五轮输出共 916,957 -> 916,957 字节、0 删除；可再生 EXE/提取源 794,357 字节
清理 BLOCKED，未重试绕过，其余 122,600 字节为必要记录。
构建必要记录、当前共享候选和响应共 3,956,192 字节，不累计旧共享 build。

随后接通 [已完成主机反射结果的客户端副本](issue17-reflection-replicas-20261012.md)：
独立 `Snapshot` 经认证 0xC1 投递，等待主机最外层已知父调用者完成后发布；
携带租约、持有者、世界序号水位和 190/206 字节观测，不创建请求或 grant。
客户端业务 Tick 已使用 Peek/Consume 接收该类结果，未知元数据保留有界队头，
旧 0x30 不覆盖完成结果，更新世界样本不倒退，remove 不复活副本。
Agunim 停模标量恢复保留远端 Update 闸门，不是完整组件恢复或客户端原生执行。
该阶段原六种请求/移交业务仍待接入，首次尚未反射的弹丸也没有由此获得初始租约。
首轮传输测试方向错误 58 / 1 修正为 58 / 0；收紧客户端角色模型后复现
`hostFloorCounter` 误用造成的 176 / 13，再修产品为 `myFloor`，最终同夹具 176 / 0。
投递 78 / 0、92 回环 UDP；玩家通道 61 / 0、身份 80 / 0，299 源码全量只构建通过。
旧客户端反例重跑仍 16 / 10，退休提案仍 182 / 4 精确预期失败，不能用新绿色替代。
该阶段留下客户端原生请求、首次租约取得、旧端停止、唯一授权、必要状态、
同步父调用者和最终效果；保留 Agunim 正反连续、VFX/音频及完整原生四端验收。
不要重做已有主机 scope、投递、传输、标量、隔离或完成结果副本，也不采用
本地先做副作用后申请授权、同步 RTT 阻塞或只重放 ReflectBullet 丢失父调用者语义。
十三个测试范围 2,606,455 -> 1,149,207 字节，删除 16 文件 / 1,457,248 字节；
五个范围的 749,852 字节可再生产物仍 BLOCKED，未重试绕过，必要记录 399,355 字节。
两次构建记录和当前共享候选/响应共 4,082,254 字节，共享 build 只计一次。
候选 `20D9153C14DC2977F99048F6B3789B21435478A15943210AAFB7525DEC80AF03` 未部署；
正式 DLL 未变，没有启动游戏、沿用 V47 授权或新增原生接受检查点。

## 2026-10-12 首次租约阶段的历史交接

用户当时要求保存后暂停该会话，后续已恢复同一完整 Goal。该阶段增量是
[#17 首次租约非执行查询](issue17-lease-discovery-20261012.md)，同名 JSON
保留源码、测试、构建和清理身份。先按本文实时接管规则读取 Gitea 与 origin/main，
核对本地差异，不把本文记录的构建基线固定成新会话起点。

- 已完成：认证 `LeaseQuery` / `LeaseReply` 取得初始元数据，不授予执行权；
  主机共享 Version1 初始化，客户端绑定连接/流/对象/nonce，池化和失效拒复用；
  轮转查询及缺世界元数据的完成结果有界暂存，不丢结果、不伪报应用。
- 已验证：CLR Harmony/查询副本业务 215/0；投递 89/0、100 回环 UDP；
  传输 63/0、7 项 AST；玩家生产 121/0、p131；300 源码全量 BuildOnly。
  Unity/原生反射和父方法体仍为替身，没有游戏运行或部署，不是原生终验。
- 仍失败：旧客户端反例 16/10，退休提案 221/4 精确预期失败。
  wrapper 退出 0 不改变 testExit=1，既有失败史不改写。
- 下一步：沿当前客户端原生入口继续 Request/Release/Grant 等业务、旧端停止、
  唯一授权、必要完整状态和同步父调用者语义，保留 Agunim 正反连续、
  Owner/Shooter、伤害碰撞统计、VFX/音频以及原生四端完整验收。
  不重做首次租约查询，不用本地先副作用、同步 RTT 阻塞、只异步重放 ReflectBullet
  或 0x77 玩家视觉通道替代权威闭环。
- 清理：本轮 11 范围 3,688,299 -> 2,503,160 字节，5 范围 23 文件
  共 2,213,166 字节为策略阻止的可再生残留，保持 BLOCKED，未重试；
  必要记录 289,994 字节。构建记录及当前共享候选/响应 3,968,838 字节。
  正式 DLL 仍为 V47，不能复用已结束的部署授权。
- 工作者：本轮启动失败的工作者已回收，没有可计入的独立审查成果；
  用户接管的旧终端未操作，新会话不得据历史任务自动恢复或关闭它们。

## 2026-10-12 公共运动恢复接续

最新 [#17 运动恢复](issue17-motion-restore-20261012.md)已完成源码及离线验证：
完成 Snapshot 停模恢复 Direction、Speed、LastVelocity、附加缩放及刚体速度，
每租约/实际对象一次；迟到结果不回滚较新 World，Agunim 状态恢复或拒绝单独记录。
红测 223/5 -> 223/0，补组合检查后 225/0；退休提案 231/4 精确旧失败不变，
旧独立客户端 16/10 本轮未重跑。300 源码的 383 项输入全量 BuildOnly 通过，
候选 `C1E75EB00C5CC0820F4A63327AE3E63AAE4F1355904B0C155F913D6F3202F3C7` 未部署，
正式插件仍为 V47，CLR 替身检查不是原生 Unity 或 Steam 验收。

继续客户端 Request/Release/Grant、旧端停止和唯一授权、必要完整组件图、
Owner/Shooter 与碰撞例外、同步父调用者及 Agunim 正反连续和最终效果。
不重做首次查询/结果副本/运动恢复，不以较窄的离线成绩替代完整玩家可见同步。
本轮四测试范围 1,266,824 字节未删除，其中可再生 1,121,522 字节因统一 Apply
禁用仍 BLOCKED；最小证据 145,302 字节。构建记录及共享候选/响应 3,974,257 字节。
详细范围与身份在同名 JSON；不能换删除方式绕过 #20 闸门。

## 执行边界

- 不放宽产品验收，不强制 readiness，不删除所有权检查，不伪造接包、胜利或原生副作用。
  不传送、强开门、强杀或关闭正常伤害制造通过。
- 保留已接受结论和失败事实，不重新追查用户已确认处理的改动，不把旧失败当当前新复现。
  不改写冻结 manifest；已退役的原始输出缺失时如实记录，必要输入重新生成。
- 隔离研究已经停止，隔离仍未证明。原生测试遵循当前有效的存档豁免、备份和改动审计。
  **V47 的一次性部署授权已经使用完毕，不是未来任意部署授权。**
- 需要识图交给 OMP。派发前读已安装 Orca/orchestration 指南；
  验证真实开工，`input_accepted` 不是工作证明，接受结算后及时释放工作者。
- Pi 可用性以当前配置和实际结果为准。`402 Budget pool quota has been exhausted`
  不重试、不换池绕过；旧额度和“下一次刷新”不永久有效。
- local 只保留继续开发必需文件。旧测试输出、重复快照、已结束失败日志和旧无损内容库
  可以直接删除，不为保存整套历史压缩备份。删除前核对边界、链接、进程及真实依赖。
  游戏资源、正式插件、个人存档/配置、.codegraph 不属于清理范围。
- 每轮测试结束立即按同一标准实际清理，不拖到 Goal 结束。保留轻量结果和仍需使用的输入，
  删除临时运行副本与缓存，在对应 Issue 记录前后占用、删除范围和必要保留项。
  失败不自动保留整套产物，仍需复现的最小证据则必须保留。

## 每任务闭环

每个小任务关联 Gitea Issue，写清基线、范围和验收条件；完成后更新结果、未覆盖项、
中文状态文档和适用台账。审查 diff，只提交明确文件路径，推送并核对远端提交号。
只关闭已满足完整验收的 Issue；NAS 不可用则记 `UNSYNCED` 与待推送提交。
不强推、不覆盖他人修改、不自动上传秘密或大型原始数据。

## 完成标准

全可见同步范围有匹配当前身份、充分且可核对的证据，全量机制分母明确；
静态、离线、同机多进程、真实 Steam 和异地四端严格区分。
性能、故障恢复、原生流程和可见效果的未覆盖项清空，或取得用户明确范围修订。
最终状态、Issue、提交、Release 对账完成后，才结束开发 Goal。

## 可直接设置为 Goal 的提示词

```text
继续完成挺进地牢联机 Mod：实现并验收全部玩家可见机制与效果同步。
必须使用 ultracode 工作流（Workflow 工具）推进实质工作；实现与独立跑测分开，原生同时只跑一张票，不追加关闭条件。
工作目录：G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod
Gitea：http://192.168.5.4:51873/admin/etg-multiplayer-mod

每个新会话都必须自行读取 Gitea 实时进度，不能依赖旧会话记忆或固定版本号。
先读父目录和项目 AGENTS.md，检查本地差异并 git fetch origin；
通过现有 tools/gitea_api.ps1 逐页读取开放 Issue、相关评论、里程碑、最新提交和发行记录。
读取 origin/main 上 docs/current 的最新 PROJECT_STATUS.md、NEXT_GOAL.md、
GITEA_WORKFLOW.md、DEVELOPMENT.md，与本地源码及未提交工作交叉核对。
据此确定最新合法已接受基线、当前进行中的任务和真正剩余缺口，给出简短中文接管摘要后继续实施。
不固定从 V47 或任何旧候选重新开始，不重做已完成任务，不覆盖本地工作。
九月和十月初旧计划已退役，83 项仅作兼容测试输入，不恢复旧待办。

每个小任务更新中文 Issue、源绑定证据及当前文档，明确路径提交、推送并核对远端。
每轮测试结束立即清理，只留开发必需输入、当前基线、活跃问题最小证据和轻量结果；
记录前后容量，不积累整套运行副本、重复快照、缓存或压缩历史。
清理受阻如实列明残留，不绕过限制；NAS 不可用明确标记读取受阻或 UNSYNCED。
不放宽验收、不伪造成功、不复用已结束的部署授权，按当前有效规则测试和协调工作者。
不得以单项修复、八组首轮或一次发布代替整体目标，真正完成并完成 Gitea 对账后才结束 Goal。
```

## 2026-10-13 D17：#12 Session/Identity→Floors 串联测试（离线窄增量，主审独立通过）

- 三冻结测试身份：`tests/run_floor_readiness_review.ps1` `F15BD85B48354413DCBF4E514E6DF3F07396A2C31EA71D196FCCD2B4831EC40A`（40,840 B）、`tests/test_first_floor_seat_lifecycle.ps1` `186165B39741A76DEB83A7B29C9DD8345E598F7F5F46F87C66AA2412F2C53F28`（35,288 B）、`tests/FirstFloorSeatLifecycleTests.cs` `CA9A1D9CFBAA9D5BF8D6DB686DDED8CB19A2B632547B3A8F26358BC0F234D8DD`（80,012 B）。
- 主审独立复跑（#12 comment358）：正常 `193/0` exit 0；`drop-identity-guard` `193/10`、`shrink-by-connected-mask` `193/5`（预期红）；Roslyn 跨度 51/51；三轮 21 parent/20 child 输入未漂移、child 终态与管道排空确认；Temp 各 30272110/30273347/30272845 B→0 且逐根回查不存在，未清旧产物。
- 轻量回执：`local/issue12/review-main-d15-current-aca76851.json` 7604 B/`EACB4F38…`、`review-main-d15-identity-mutant-a92aca0c.json` 8495 B/`3E0BB082…`、`review-main-d15-members-mutant-7de4d937.json` 8106 B/`72D8E1B7…`（原样保留）。
- 边界：`193` 是整条 seat 套件检查数（含原 175 项与席位交叉路径），**不是 193 条全新机制**；本轮仅普通 CLR 离线，无 Unity/native/真实网络/四端/性能；工作区 Protocol 132 与 Mod 联合候选是绑定输入，不是本次协议升级。#12 与完整 Goal 保持 open。


## 2026-10-13 D18：#8 预算 clock 与 #21 房间诊断联合离线提交准备

- 本轮只做提交准备（未改代码/未跑编译测试/未生成 Temp/未删除旧产物）。联合源 11 = J 9 + B 2（`src/EtgMultiplayerMod.cs` 为两者共享按一次计；含 `src/EtgMultiplayerRooms.cs` 诊断 hook 接线），测试/driver 10 = **J 6 + B 4**（`WorkGovernorReportingTests.cs` 已在 HEAD 未改，只作输入；未跟踪的 `tests/RoomVisibilityStubs.cs` 为 runner 必需）；精确 27 条候选路径与逐文件字节/SHA256/git 状态见 `docs/current/issue8-21-joint-offline-review-20261013.md`（D19 更正版）。
- #8（J，离线已审）：driver `241324846DA7CC88169CB68F38341A599CF952045F84E6DB88CF31B8F98B7EA2` 正常 exit0/PASS/fullyClean=true，cleanup 写入冲突 exit5/WRITE_FAILED、writeFailures=1 且清理事实 fullyClean=true；18 输入 fence 无差异、6 child EXITED/drained、两 Temp 4537292→0 根回查不存在（主审 comment367）。旧 clocks 18/0、reporting 43+14 变异+4 wiring、clockbudget 3 变异均仅离线模型。
- #21（B，离线已审）：房间诊断 runner 正常 `diagnostics 86/0`、`authority 43/0`、真实出口 0；`hostLimited=3` 仅证明 Harmony 安装身份（普通 CLR 因 Unity ECall 未执行），不外推原生；16 身份 + 8 活源前后一致、5 child exit0/exited/streamsComplete、Temp 三二进制 108544→0 根回查不存在（主审 comment340）。
- 界限：黑屏**根因未写已修**；原生房间处理/四端/性能/Unity 未验；#4 comment346 全量 compile 只对其冻结版本成立，不外推当前 WIP；用户 RoomPresentation WIP、Protocol132、A/C/E/G 产品排除且未动；#8/#21 与完整 Goal 保持 open，主审独立审完才 sync。

## 2026-10-13 D24：并行/渠道协调规则修订（用户最新指令；只改文档，本地未同步）

- 用户 2026-10-13 指令：把最新并行/渠道规则**原样**写进当前文档协调节；D23 已 settled 收工，不回翻；D20-D23 历史原件一个都不许改。
- 本次规则四条（权威表述见上文「协调规则」节）：① **实现全部交给 DSH**，主协调只做**把关审查、独立测试、同步**，别的环节不插手；② 并行**最多 10 个**、实际在干活的**尽量不少于 7 个**，**取代旧「最多 6 个 / 3 次」，旧规作废**；③ 渠道**三个＝两低余额＋一高余额**，余额**均已补过**；④ 仅**连续 12 次明确余额耗尽**才允许主协调亲自实现，**超时/限流/turn max-tokens/agent_readiness 不算**（当前 0 次）。
- 白名单三文件全部处理：`docs/current/NEXT_GOAL.md`、`docs/current/PROJECT_STATUS.md`、`docs/current/issue8-21-joint-offline-review-20261013.md`。第三个本轮**铲除了自引用 SHA 固定点**（原「文档/台账」表把本文件自身的 SHA256 列进表内，写入即失效、永不收敛），并把 3 个专项文档 + 2 个 current 文档 + `tools/sync_implementation_progress.json` 这类可变总结改成**只列精确路径、由最终 Git 提交绑定**；**21 条产品+测试路径的字节数/SHA256 原样保留、一个字节未动**。其余 doc／台账／src／tests 未碰，台账 JSON 只列路径、**未编辑**。
- **D24 追加更正（#8/#21 联合候选状态）**：候选状态统一为「**等待既有回归修复和独立复跑**」，**不得**再描述成「27 路径现已可安全提交」。K1 主审复核已确证：**5 个旧的 `Time.realtimeSinceStartup` 变异锚点当前全是 no-op**、**5 个旧夹具与产品 `Stopwatch` 时域分叉**，因此 **B/J 禁止同步（冻住）**；K2 只在**测试层**修、**尚未验收**。D18 段「主审独立审完才 sync」继续有效；历史已通过回执与未接受边界**原样保留**，不改写成新成功。
- 本轮未跑测试、未生成 Temp、未删除、未动产品源码与台账、未 commit／push。基线 HEAD `c8ca976117db6826c5468088f832014848a57fdb`。
- **UNSYNCED**：本次三文件改动仍只在本地。两 current 文档同时载有 #8/#21 提交准备（D19）的既有未提交改动，其边界写明「主审逐项核完才 sync」；**commit/push 由主审执行，本任务不代跑**。

## 2026-10-22 会话收尾（交接）

- 完整交接记录见 `docs/current/HANDOFF-20261022.md`（本会话产物、提交链、票状态、关键结论、工作树状态、native 队列、事故与下会话建议）。
- 线上身份：部署件 `C1DDC5B2…`/4,337,152B（v0.138.3，Release id=4、tag `v0.138.3`→`73235e8`）；0.138.2 回滚备份 `.bak-pre138-3-20261022-184855`=`4F7AFD0D…`；wire Rev=138 未变。
- 基线 HEAD=origin/main=`b6be568`（`1b51625` 0.138.3 台账之后为 docs-only 建票提交）。
- 收尾时开放票：#287/#288/#289/#290/#291/#248/#23x/#23f/#23i；已关 #279/#282/#283/#285/#286/#281/#292/#48(limited)/#272(limited)。
- 注意：工作树有 #23i D3/T9 两个 `tests/*` 未提交 WIP（未完成，刻意未提交），下会话决定完成或丢弃；`build/` 约 27.5GB 待按存储规则清理（清单见交接文档 §8）。


> **2026-10-23 会话收尾指针**：下一会话按 HANDOFF-20261023.md §8 顺序（#306 → #307 → #308 → 61+ 弹样本窗）。
\n> **2026-10-25 会话收尾指针（最新）**：接续入口 = （九段全量）。第一件事 = 答死  的 Q1/Q2/Q3（ 为何到不了 ），**不需要 native 窗口**。今日主树 （epoch 201）·  · 硬规则 R1–R39 · 台账  8560→8646 · **今日未关闭任何新票**。\n
> **2026-10-25 会话收尾指针（最新）**：接续入口 = （九段全量 + §5 未提交工作清单 + §8 worktree 存量债）。第一件事 = 答死  的 Q1/Q2/Q3 —— 答案已在 handoff §9 附录。今日主树  ·  · 硬规则 R1–R39 · 台账  8560→8646 · **今日未关闭任何新票**。
> **2026-10-25 会话收尾指针（最新）**：接续入口 = docs/current/HANDOFF-20261025.md（九段全量 + 5 未提交工作清单 + 8 worktree 存量债）。第一件事 = 答死 #80 的 Q1/Q2/Q3 —— 答案已在 handoff 第9节附录。今日主树 f5e56ab4 · HEAD:src = bf5e24e5 · 硬规则 R1–R39 · 台账 #4 8560→8646 · 今日未关闭任何新票。

## 2026-10-28 联机体验五项（UI/网络/卡顿/合并票/版本号）

- 分支 `feature/ux-netperf-20261027`（基于 origin/main `07d2030d`）：`396ef2d7` UI 主题与结算页重设计、`70020c20` 远端播放缓冲+上行保活+断流保留副本+游戏中心跳、`7db5d638` 两处长局卡顿、`e27e6d1a` 联机大厅/房间浏览/前厅集结换肤、`f096d672` 版本角标避让与原生 UI/呈现取证入口。
- Gitea 合并同类项：新建总票 #368（敌人 VFX·38 票）、#369（子动画与挂点·23 票）、#370（死亡附属物·11 票）、#371（形态与材质·10 票）、#372（音频·11 票）、#373（弹幕实例·22 票）、#374（枪械·2 票）、#375（HUD 邻近提示·3 票）、#376（夹具·7 票）、#377（性能归因·15 票），并把剩余 Boss 表现票（32 张）与 Goop 子票（2 张）并入既有 #332 / #9；共关闭 176 张、逐项贴「已合并」并留指针评论，开放票 211→45。子票正文与状态原样保留，**关闭不代表已实现**。
- 原生取证：`run_real_play_probe.ps1 -UiCapture`（Weak80：80ms 延迟 / 30ms 抖动 / 2% 丢包 / 1% 重复，两端，主屏）。run c `status=PASS`；两端结算页 `cards=2 style=brass-plum`。同一局内播放缓冲开/关对照（两端合计 6 组 12 秒窗口）：开时回退相等（A 13/13、15/13、13/13；B 13/13、13/13、13/13），速度变异系数 0.124–0.324；关时 A 14/13、B 14/13 各多 1 次回退，变异系数 0.459–0.520。客户端播放延迟 A≈125–133ms、B≈248ms（B 迟到量 158ms）。
- 独立静态复核（2026-10-28，Opus）：远端外推/无抖动缓冲、客户端 `>2s` 静音即停发上行、游戏中心跳缺失、枪图集每秒全量重扫——均 confirmed；反射表「从不移除」被部分 refuted（存在重入时的 Remove，保留结论改为「已销毁对象不会被回收」）；子动画通道实为六条（新增 #369 更正评论）。角度表反向核对仍在 #373。
- 截图与读数摘要：`build/ux-native-uica-20261028/`（7 张 PNG + `ux-netperf-20261028-evidence.txt`），原始输出已按存储规则清理（合计约 677 MB）。
- 未做：敌人快照自身的时间轴（0x10 无发送端 tick）、弹丸时钟重估、Steam 可靠传输、原生 ESC 菜单重绘（字体/行高与原生导航风险）、通用敌人 VFX/子动画通道实现（#368/#369 方案已写、未实现）。

## 2026-10-28 发布 v0.143.1 之后的接续

- 正式版已是 `v0.143.1`（Rev 143），部署件 `1466123BA…`；下一版按 `0.143.2` 递增，只有再次正式部署才出 Release。
- 未覆盖轴仍是下一轮主线：真实 Steam/公网链路、4 人、3 层以上、长局（≥30 分钟）卡顿原生前后对照、敌人快照自身时间轴（0x10 加源 tick）、弹丸时钟重估、Steam 可靠传输、原生 ESC 菜单重绘。
- 总票：#332 Boss 表现（逐个 Boss 原生双端验收）、#368–#377 十张族总票（统一通道 + 数据驱动夹具）、#334 音频规格输入；#364/#365/#366/#367 仍开，评论里挂着本轮证据与边界。
