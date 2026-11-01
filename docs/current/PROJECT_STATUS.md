# 当前项目状态与整体进度分析

## 2026-11-01 测试版双包与累计说明纠正

- [v0.151.0 测试版](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.151.0)仍为Release id6，tag绑定`a6b41111`、协议151；本轮不改产品源码或本机部署。
- 首发四文件包改变了既有插件包形态且缺整包，首发说明也遗漏中间会话。已恢复根DLL插件包与含12个BepInEx core、winhttp、Doorstop、原生桥的整包，两包均附累计CHANGELOG/安装/已知问题/BUILD-INFO；旧包保留为被替代附件，不再推荐。
- 累计范围为上一版`v0.143.1@2bc7e7fb`到本版`v0.151.0@a6b41111`：含换层/输入锁、霸权币落点与基线、四槽延迟、断流/长局对照、界面及拾取来源、小怪0xD1–0xD4和后续修正、Boss直接切曲/骨屑/ambient/0xD5/黑化及死亡Phantom，也单列跨会话量具/分析器进度。[完整发布说明](RELEASE-v0.151.0.md)按实际Git与Gitea结果整理，不将已合入都写成已验收。
- 本地和上传后两个实际下载ZIP的布局/可读性/版本协议/依赖说明限定检查通过；不是安装、Steam或整体产品验收。运行库和桥来自上一发行整包，无新编译或原生执行，不新增hash/manifest流程。
- Spectre两槽FAIL、Keybullet尾11失配、血条failed116、蛇王partial/同序列pair0与终帧正常退休缺证均不改；#369/#370/#371/#318/#332正文更新，本轮+0。下载副本/过时许可取数临时物已清，必要发行物、现用输入与轻量结果保留；local及旧保护BLOCKED不重试。详见[发布台账](RELEASES-LEDGER.md)。

## 2026-11-01 首次测试版发布（保留当时结果，双包/清单见上方纠正）

- 用户要求先发布一版；[v0.151.0 测试版](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.151.0)已上线，Release id6，源码tag绑定`a6b41111`，协议151。所有联机端必须一起升级。
- 本次为需要已有BepInEx5的插件升级包，含DLL/现有原生桥/README；发行编译与本地、远端回读ZIP结构/元数据检查均exit0，不等于安装、Steam或产品验证。未替换本机正式插件，DeploySeq保持0。
- 蛇王原生仍partial，同序列双端配对0、终帧/正常退休缺证，#318 0/6、#332 0/32本轮+0。旧失败与清理BLOCKED不改变。下载副本和编译rsp已清，必要发行物和结果保留。详见[发布台账](RELEASES-LEDGER.md)。

## 2026-11-01 续二十：#318 蛇王死亡幻影材质

- 从PR409 / `085844b3` 开始的修复与结果已通过 [PR410](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/410) 正常合并到 `90087279`；本地main与origin/main已核对一致。实际原生候选仍为`f72d2d5`，合并提交不冒充重跑。旧死亡捕获的现场幻影 shader 不在材质描述中，随后作者资源 override 不匹配而抛异常；有限因果链已独立核验，不把 legacy 放宽作为修复。
- 候选 `f72d2d5` 增加幻影材质类型及实际渐变、对比度和淡出参数，协议151、开发版0.151.0；12项独立检查全部exit0，1064材质/126集成/真实产品与探针编译通过，三项定向反例实际检出。新双端窗运行exit0、两端disposed；主机有死亡帧发布，客机86条实际幻影材质与所持描述符相符。固定分类exit1/partial：同序列双端配对0，最终死亡帧与对应退休缺证，不能以超时销毁代替正常退休。只读量具完整旧claim仍unverifiable，本窗两part的映射/实际读数有独立限定确认，不外推产品/像素验收。
- 本轮离线与原生/预编译复制物、缓存和多余图片已清，保四张已读最小图、原日志/结果、必要备份和当前产品DLL；反例52源副本/4exe清理被保护规则阻断、未重试，两个含local的编辑工作树整树清理BLOCKED。两票正文和短评论已更新原生partial，本轮+0，0/6与0/32不变。
- 旧血条全窗 failed 与原图误删事实保持；本轮进度仍 #318 0/6、#332 0/32，按实际新结果更新票面。详见[本轮记录](issue318-death-phantom-20261101.md)。

## 2026-11-01 续十九：#318 血条量具失败修正与测试流程简化

- 黑化蛇王血条第一次新双端窗口已经结束，运行层完成，但真实日志漏 `selectedBar` / `controllers` / `wireFrame` 嵌套字段。A307条、B289条被必填形状判据拒绝，血条分类failed；不据此判产品血条失效，也不覆盖原失败。
- 候选 `7a9556e0` 的普通JSON写出已通过独立真实方法15项、52/54回归与固定16项编译/工具检查，另93项/5合成变异检出；JSON写出及关闭Trace分支的有限静态核验已确认。不是血条产品验收。
- 新双端 `native-json-r2` 真实JSON可消费：A288/B270条非法0，A102/B103条真实登记和选中血条；完整分类仍exit1/failed，有A68/B48未登记记录，后续好样本不洗掉早期失败。A产品死亡材质捕获异常并提前结束已独立确认，下一范围修该产品缺口，不称夹具错误或像素已通过。两端进程已终结，无正式永久部署。
- 清理时主的PowerShell数组表达式误把两个保留文件名合成一项，导致两新窗口原计划保留的四图均被删；原日志、分类、进程结果和index仍在，截图不可复查，不补造或补记像素通过。运行复制程序集、缓存、重复输入和合成测试输出已清理，必要备份和下轮产品DLL保留。
- 用户最新规则已写入AGENTS和Goal入口：每轮必改票正文进度，只勾实际验收项，短评论不超过300字；停止测试哈希、逐字节、身份manifest/patch/inventory和回收量统计，新代码不增防御性结构。候选用commit/PR记录，真实编译/原生/功能判据继续。
- #318当前正文0/6、#332当前正文0/32，本轮+0。当前去哈希迁移包括shared runner、参数自检、FullRun判据/回归及Boss路线入口；检查和原生结论完成后继续更新正文，不关闭总票或永久部署插件。

## 2026-11-01 续十八：#370 零号头盔源码PR407接纳后收尾

- [PR407](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/407) 已正常合入main `cab499bca7c6e57fab5465579381589c3a93c2d1`（source63bda7c449125a3c086658f0658bf2ee8907a85f、八路径treebc4dae0135bab0548780f02841e6732ff998c443）。原最终检查/唯一待推安全/普通refpush/创建后回读/合并均完成；接纳后独立实际全部3,580 tracked磁盘/index、八路径/冻结输入前后同，actualmerge安全exit0，回执8e245a63…。[评论10709](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370#issuecomment-10709)逐字回读，#370open/正文和五勾选不改。
- 接纳后两生成切片与r1旧候选DLL **4,730,323→0B**，四范围合回收 **5,005,011B**；原失败/命令/exit/rawlogs/轻量身份与当前source/准确preimage保留，当前r2候选DLL4723200B暂保必要输入，未来原生须新绑定。两editor合230410591B，各含385份tracked local/19336936B，目录删除BLOCKED；额外用户级receipt5文件15039B越checkedworkspace清理BLOCKED，未称全清。原CheckOnly求和失败和评论首SyntaxError均发生删除/POST前，修正后才一次执行，旧过程不洗白。
- 原分类唯一调用转录20/22行明示父层EXITCODE=0透传，harness数字exit字段仍缺失不借hook填；提取13/4超预算、acceptedchecker额外副本/多Read和错误抽顶层deliverables0保过程，不冒8逐条二次复算。原r1/r2failed与新分类passed分层继续，create后验不冒merge前验的同一守卫保证。
- **仅合法wire0头盔单guard源检查点，未新实机/Spawn/Trigger/网络回放/像素或整票30帧500ms验收**，另一debris零号未修。#370/#369/#371和Boss#318/#332缺项继续优先，#21/#389暂缓，无正式部署/Release。新[记录](issue370-helmet-wirezero-20261101.md)/[轻量身份](issue370-helmet-wirezero-20261101.json)只追加真实收尾，旧发布null/原失败不回写；本段自身文档同步身份在后续Issue评论另记。

## 2026-11-01 续十七：#370 合法零号头盔捕获的有限源码修复

- 从PR406/main `a7da2f87e300d218bd202995ab67dcf1a3c7cc1f` 继续，确认现有0xD3已实现，旧票正文的“HelmetController零实现”不再作当前结论。只改CaptureHelmetDrop的id<=0为id<0，合法enemy wire0可捕获；另一debris guard/ShardFx/prefix/原生调用/回退/协议一字不动，不说所有死亡通道零号已修。
- r1两源suite前编译格式化异常，六exit1/1/0/0/0/0、原failed保留，修前exit1无效红控；缺Magic仅独立静态编译形状，不伪装已发生compile失败。r2新真实完整方法切片compile0/run0、46 checks/0 failures；准确修前同suitecompile0/run1、32/3，恰三零号失败；真实385产品源/18引用/63资源编译、wire、空白/安全均exit0，前后3578tracked/输入同。**原r2整体failed不覆盖**：CRLF标签误拒独立confirmed，后另一checker只读原完整stdout+12新正负控分类exit0/5b537b04…，未重跑六门。
- 独立有限源码核验confirmed后，原binarypatch `d07a8d76dcfbe3caf99c880f4163b23e5795ce1293845e68e7a9ef187911d259` 已准确三方应用，tree `3318571ae0c6114390d74298211648245026cf3a`，全部3,578磁盘/index及三路径同已测字节，原回执b42ec4f8…。历史112原NUL名单固定SHA/count门实际应用前补齐，旧门refuted不洗白。最终中文候选提交/PR/接受后main字节核对另在Issue真实收尾评论记，不预填。
- 三范围生成测试负载/额外重复patch **274,688→0B** 已清；保原failed/命令/exit/logs/当前源码/准确修前源，生成切片7123B及双候选DLL用途结束再审。r1编辑20/16超预算、checker额外产物、文本hash不当原bytes和未核DLL差异范围保限制；local/SystemTemp/旧runtime保护BLOCKED不绕。
- **仅源码检查点，不是实机或整票验收**：没有新wire0戴盔/实际SpawnDebris/Trigger/发包/客机像素证据，prefix tx仍在原生方法体前。#370open/旧五勾选不动，#135/#149/#151/#154/#205/#212 failed/partial与30帧/500ms缺项保留；详见[#370当前记录](issue370-helmet-wirezero-20261101.md)/[轻量身份](issue370-helmet-wirezero-20261101.json)、[评论10704](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370#issuecomment-10704)。继续小怪/Boss优先，#21/#389暂缓，无正式部署/Release。

## 2026-11-01 续十六：#371 判据PR405已接纳，重复结果已退役

- [PR405](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/405) 正常合入main `3b572c1e745cf2216402f768ff823730bd3d13b2`（source `4459c15f6ac98ed27130d814c7b163099608a297`、七路径tree `5709866d44f3ffbb00a4ae0c8c3cf768dd4aac41`）。最终四门实际exit0、新55项零失败/错误/跳过；新当前源身份补核和接纳后全部3,576 tracked磁盘/index及七文件/绑定输入前后相同，安全exit0、回执62fdfac5…。不是产品或像素验收。
- 接纳后两个r3重复大JSON **18,755,740→0B**，check-r3保175,064B必要轻量原执行/负控、temp0B；与r2合回收 **37,511,480B**。31,562B计划保完整新分类/原errors/七strict聚合，原K失败/gzip与当前源码保留；旧大输出原样回放退役，历史manifest不改，引用已删输出的旧once不重跑。旧runtime170,107,048B/SystemTemp/local工作树保护仍BLOCKED不绕。
- 原11项纯控制报告passed但执行退出码缺失，仍unverifiable；原比较点的r3源身份未核时刻也不回填。正常main快进后末读引号错误另保过程，不重复快进；代理别名转录同call/uuid不算两次执行，主名称误推已撤回。原两窗blocked/exit2/30errors、新分类failed/exit1、1146/85failures及11尾失配不改变，**#371open/#202不勾**。
- [当前记录](issue371-analyzer-evidence-20261101.md) 与 [轻量身份](issue371-analyzer-evidence-20261101.json) 已追加实际接纳/清理，前节保当时状态；本次收尾文档自身提交/PR以Issue实际回读为准。继续小怪#369/#370/#371与Boss#318/#332缺项，#21/#389暂缓，无新实机/正式部署/Release。

## 2026-11-01 续十五：#371 判据缺证分类有证，原生语义失败仍保留

- 从实时 main/origin `7239d986527e6f941ce70dfcbe8b5f3df2c874bd`（PR404）继续，仅改Keybullet-VIS判据/回归，不改产品/协议/夹具/DLL或重跑旧原生。r1新53项有4断言失败、后六门未跑；r2四测试输入修正后七门绿，但“已playing1后又未知”的独立反例实际A/B均错误passed，故r2未接纳。原失败/静态unverifiable与新增执行后confirmed分开保留，不借绿测洗白。
- r3新增每端每(guid,inst)单调playing历史及A/B两回归；具名优先原因不变，已playing1后的三连未知仍blocked，playing0不复位；显式字段/Astate/B最近form3样本500ms拒收门、按首时间样本/逐B坏行审查与alpha/height门不降。Bwire-1只单列本端身份，不聚实体/借inst配对，wire0与真实冲突仍严格。500ms是工具窗口，不认证精确原生相位或可接受延迟。
- 准确r3 index tree `0513f4e86bb128b81cf5286593c13dcb7d1ce4d2`、rawpatch `55b43f4d83a76cf77525aea271871e54f378169c51f1d3602a22835cf6ef02a3`；独立八门各一次120000ms：新55/旧41绿、HEAD旧源同55有10真AssertionError、准确r2同55恰2新AssertionError，空白/安全与两原gzip重算符合期望，原回执401c0a49…。startup/身份有限静态核验通过，原binary三方应用后全3574 tracked磁盘/index同，回执837ffb1f…。应用后仅更正两段模块说明，最终说明/中文文档候选另冻结检查，不用r3源身份冒最终提交。
- 原两窗仍blocked/exit2/30errors/1146及85failures不覆盖；新重算只有限定错误分类移除、均failed/exit1/0errors，原failures/missing/cap/phases/pairs/shadow/groups逐值不变，**11尾失配保留，#202不勾、#371open**。此轮无新游戏/产品/像素/正常战斗/四端验收，不建立尾退黑唯一调用/终止相位或延迟结论，无永久部署/Release。
- 每轮临时输入实际0B；r2结束18,905,782B，两重复新JSON在核验依赖结束后 **18,755,740→0B**，check-r2剩150,042B轻量原结果。新分类/旧errors/严格聚合保31,732B计划，全文仍在原K结果；独立字段门、CheckOnly与条件式静态范围核后一次原生PS7实际退役。反例必要输入/输出271,427B与r3活动输出18,930,804B保留，依赖结束再退役。旧runtime170,107,048B/SystemTemp/worktree local保护BLOCKED不绕。r3 checker错误Bash存储外层exit127、已产review后又重跑once exit1、编辑预算/shell偏差均披露，原review不当外层exit0。
- 详见 [判据分类与播放历史](issue371-analyzer-evidence-20261101.md) / [轻量身份](issue371-analyzer-evidence-20261101.json)。正常提交/PR与最终main实际同步以Issue收尾评论核对，当前不预填。继续#371真实终止相位/影子/曲线/像素、#213变形及#369/#370/Boss剩余轴，#21/#389暂缓；不恢复已结束窗口、隔离研究或zcode。

## 2026-11-01 续十四：#371 黑化钥匙子弹方法守卫与中段样本有证，整项仍未验收

- 从最新合法 main `c0a153d7cc35390f08ee42457fec47bcbf683e49` 继续，只修 Keybullet/Chance 黑化分支及量具/回归；不改0xD4协议、AI/伤害/概率/种子/移除。准确八路径 source tree `69af3d268713f05637f3d29158128b165a01312b`、binary patch `0750c2f58bd19307404faa3098a71662a945e1f846ffc6532a9acd905d545f01` 已三方应用，全部3572 tracked实际字节与已测候选相同，独立重核。最终含中文文档提交/PR/main身份以#371同步评论为准，不用测试树代提交。
- 黑化守卫先于普通material getter/restore，保原生高度；普通→黑化时只在当前alpha等于本分支最后赋值的容差内恢复，不覆盖不同的新alpha。Color值复制/赋回桩修正；保正常恢复/引用身份/两miss回收。r2十门各一次120000ms/exit0：真实源77/0、同suite修前77/30失败且suiteexit1、判据41tests/0skip、全产品修前后与真实probe编译、旧wire84/visual31及仓库检查。离线/静态不代原生或像素。
- 两个同量具/名单的新原生窗各一次、均正常结束且输入前后同：修前06:35:29→06:37:46、修后07:11:53→07:14:11，wrapperexit0仅NATIVE_OBSERVED_REVIEW_REQUIRED。两端本轮新进程/owned disposed、DLL leases released；freshHost=false是保存输入策略，不等已有host或隔离成立，无正式插件永久部署/Release。
- **有限原行观察**：修前wire61/63的真phantom副本出现LitBlendUber/fade1/alpha1；修后两wire所查中段样本Phantom shader/alpha100/fade0，分别独立核验。**Keybullet尾仍有同tc731091765的B phantom0/LitCutoutUber、A仍form3/phantom1反例；11尾部失配不归零。** 原完整新判据两窗均blocked/exit2、errors30，failures1146/85；启动playing未知和wire=-1别名与短差分层保留，不将中段好样本升级整相位/完整曲线/像素PASS。#371open，#202不勾。
- 两窗原保存审计仍FORMAL_SAVE_CHANGED/三failures，added8/missing8/metadata3在Unity/Analytics且已报告Slot差异零；reason未实际排除，不改存档完全未变。过程预算、误报、主占用求和错误及审计checker覆盖v1失败回执/丢原枚举输出全部披露，后pass不洗白。
- 每轮即时清理原五范围合回收 **34,499,990 B**；完整gzip/原result/失败/当前双DLL和必要回退保留。原生树 **84,964,081与85,142,967 B、合170,107,048 B，清理BLOCKED/回收0**：现役build工具结构不准入，不改名/搬移/新删脚本重试；系统Temp/worktree含local保护仍不绕。详见 [本轮记录](issue371-keybullet-phantom-20261101.md) / [轻量身份](issue371-keybullet-phantom-20261101.json)；#369 Spectre FAIL/Boss缺项继续，#21/#389暂缓。
- 源检查点已由 [PR403](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/403) 正常合入 `942964f342977bfb2892186b7ce5cf4a354a49fb`（source90f48483、最终tree d7b57289），原接受后回执2315255b…核3,574 tracked实际字节/index同；[评论10681](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371#issuecomment-10681)逐字回读。接纳后四旧manifest/PS文本patch **2,050,576→0 B**；六范围累计 **36,550,566 B**，保轻量原身份与当前r2两清单，不重跑退役旧输入检查。两原生树BLOCKED/0不变；字段checker额外造两个System Temp副本，大小未知、清理BLOCKED/0，过程偏差保留，不称全清。
- 同已结束尾窗新有限核验确认A产品07:13:44.233 id63也退黑，B44.236有jammed0重放；B同tc731091765相邻两帧phantom1/0说明tc不是原子同时。**只撤回已确定客机自发退黑的根因推断，原11失配与两窗blocked/exit2不改。** 唯一调用来源、精确终止相位、可接受延迟/像素未证；未新跑游戏、编译、改产品或改判据。当前文档收尾身份另在Issue同步评论核对。

## 2026-11-01 续十三：#369 原行量具与缺证拒收已准确应用，Spectre 两槽仍 FAIL

- 只新增原行证据工具及回归，不改产品src、0xD2协议、v7判据/旧32项测试或产品DLL A616；没有新原生、永久部署或Release。实际准确r3 tree `90f8c624b6934bf02d345d11f4a0c00f516a09e5`、patch `cb164d4c90102c89ea2d79d6f3a5802a7080c0e9296eaae493f8c11eaf9c7ba1`已三方应用，全部tracked字节与被测候选相同；最终中文提交树另记。
- 新完整回归42项、旧32项、安全、空白、原gzipCLI、完整currentV7对照和9独立reader控制七门各一次/120000ms、exit全0，原输入前后相同；两有限静态范围确认解析/缺证控制流，明细控制/所有日志不是全量静态审过。原r1解析反例、r2测试入口/临时生命周期和作者预算偏差保留，不借新passed洗白。
- 原Spectre wire63/GUID56f5a0f2的两个copy槽仍 **FAIL/max12，3649/3650≤2**；failedtick663627203的A原[0,0]、B原[12,0]。**撤回旧“两端同tick应用前/后、产品缺陷已完全消除”的因果解释**，保留发送rewind修复及修前94ms证据。量具OK仅能列证；全零对齐槽UNVERIFIABLE、全缺证BLOCKED，不凭0/None自比称通过，也不把纯mismatch失败证据吞掉。
- 本轮重复图分别回收1575/1940/1940 B；r3输出61553→59613 B，新临时输入实际0文件/0B。三完整源worktree含385份tracked local输入，**344968662 B目录清理BLOCKED/回收0**，未尝试移除；原gzip1824668 B为活跃后续输入。#161closed只是已合并，#369总票open、本清单项未勾，#21/#389继续暂缓。
- 详情 [原行序与拒收](issue369-raw-tick-evidence-20261101.md) / [轻量回执](issue369-raw-tick-evidence-20261101.json)。第一次应用包装前检BLOCKED保留，变量碰撞修正后实际准确应用；正常八路径PR/提交及最终main身份以#369真实同步评论回读为准，不回填旧原生manifest。
- 源检查点已由 [PR #401](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/401) 正常合入 `c34fedafb4990105b395e43f269c766c6b9f5806`，源提交359a393f、tree3567134cec9844cbb8a5a9255136ec29495e14a7与准确候选相同；独立接受后比3567tracked文件实际字节相等，安全exit0。接纳后9个重复完整manifest/patch **4098949→0 B**，本轮四清理范围合回收 **4104404 B**；原SHA/轻量身份/失败保留，旧完整重放退役且删除后没有重跑缺输入的检查。当前Git/source/原gzip继续输入保留，三个worktree344968662 B目录BLOCKED仍在；四文档收尾最终身份在Issue实际同步评论另记，不把源PR当整体验收。

## 2026-11-01 续十二：#318 Ammoconda 黑化节段原生有证，分析器同具链修正已接纳

- 从已同步 PR398/main `0adc4c557143b1a5dbbd9912446d1fbf4e5c1128` 继续；现役 Ammoconda 房间补默认关闭的 A-only 原生 Force 前提和真节段只读量具。产品 `ApplyReplicaPartJammed` 此前已实现，本轮 src/协议/概率/伤害碰撞和产品 DLL A616未改，没有正式部署或 Release。
- `native-forced-r1` 一次双端自然结束，流程 exit0/NATIVE_OBSERVED_REVIEW_REQUIRED，输入前后原字节相同、A/B owned disposed/EtG0。原A本具 -128870 的目标层 placement/BIND→Start flag0→1→原生jammed1 及 B wire25 的真实部件材料有证；独立实际查看 B0200/B0400确认多个非根蛇身红黑可见。**仅接纳 Ammoconda 标准 phantom/两帧可见的有限检查点，不代 Beholster、全部部件/帧、自然性、同刻像素或整项/整票验收，#318保持open。**
- 原 r3 分析仍 exit1/failed：贪心选上一层 -73458 placement/BIND接本具Start，已独立确认误选和原结果归属，失败不改写。r4五项离线passed但静态两形状refuted（POSTFIX前样本、另一安装窗口样本）；r5补同窗口/POSTFIX/rebind门，**54项回归与全原日志复算、完整139源探针编译等五门各一次exit0**，两原反例及正常正控独立有限confirmed。实际三方增量应用后主tree `3ed10ee83d6d9c995d8ff33b691a3e67b193f0d0` 和完整tracked字节与已测候选相同；最终含文档提交树另记，不回填旧实机manifest。
- static60行PASS、selfcheck实际52检查/failed[]；assertions10仅元数据，原七死亡变异compiled/caught7不扩新增hook故障注入。78引用是程序集/工具输入不是Git refs数；冲突数组长度不是事件数。原生后未再运行游戏，r4/r5只复算同一完整原日志，三项自动product/pixel/ticket验收字段仍false。
- 正式五文件前后相同；freshHost=false/SaveProtectionWaived=true/AllowSaveAdvance=false时现役runner跳过存档审计，**本轮save-after-audit未执行，不记通过或搬用旧FORMAL_SAVE_CHANGED**。没有OS模块加载独立取证、没有存档隔离证明，同刻PNG配对无共同锚。
- 每轮已即时清理生成副本。原生runtime/图像 **752,947,253→5,449,012 B，回收747,498,241 B**；wrapper编译前检回收5,749,725 B；r5离线 **8,021,892→1,519,712 B，回收6,502,180 B**，此前离线失败和清理详见 [本轮记录](issue318-jammed-parts-native-20261101.md) / [轻量身份](issue318-jammed-parts-native-20261101.json)。最小原行/四原帧/身份/必要回退保留，旧全回放退役；准确候选/editor/活跃原日志依赖结束后的清理或BLOCKED另记，不称全部清理完成。旧五#370 editor的local守卫BLOCKED不重试。
- scope/失败/逐轮清理已在 #318评论10641–10644回读记录；源检查点经 [PR #399](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/399) 合入 `f0f45050cb55333736997c21675e08bb1995ebf1`，本地/origin/Gitea main对齐，tree `93a33f4c626461ddd8daace8eaf72835de8c3231` 与准确13路径候选相同。最终四门各exit0、逐待推提交安全检查exit0；没有新实机/编译或关闭总票。
- 接纳后复算完整原日志/全集重复摘录 **6,066,301→0 B**；保留26,037 B最小原行/原SHA/四PNG/原index/失败与必要回退，旧完整日志重测须重新生成，不在删除后重跑或冒称通过。最终检查重复patch/before/after **262,502→37,506 B**，回收224,996 B；原八范围加两退役范围合回收 **786,306,705 B**。本轮七份完整candidate/editor含tracked local输入，目录清理 **BLOCKED，803,876,231 B未减、回收0**；不换方式绕过，旧#370五editor另列。详情见本轮记录的实际同步与接纳后退役段；112条历史untracked不提交，#21/#389暂缓。

## 2026-10-31 续十一：#370 更早计划死亡补窗，三具终点有证，整票未验收

- 从已同步 `871b6180544f1e5ee188d494bd955509eb3697bf` 继续；仅新增六行测试名单，Chicken 追加现有 `dwell=2`，另五条数据不变。产品/量具 C#/500 ms 门未改，没有重新构建产品 DLL。显式默认仍 30 秒（源码 fallback 9 秒），客机总预算同时少 28 秒、后续条目前移，不称仅改变主机时轴。
- `native-370z4` 自然结束，独立核验确认 Chicken/Snake/Mouser 先 OWNER、后本具首次原生 OnPreDeath、再 KILL；同 wire/GUID/客机本端 instance 的 KILL→GONE 为 **47/32/78 ms**，OnPreDeath→GONE 为 **47/32/94 ms**。三项均有效观测、OK；原混合分析 partial 仅由显式 erase 条目触发，不是三具缺项。仅确认本窗对象终点，不代像素/碎片完整序列/整票验收，#205/#212 不勾。
- 死亡阶段/附属物分析仍 **exit 1/failed、exit 1/failed，根剪辑 exit 3/partial**；本次 `-X utf8` 后没有控制台编码异常。AngryBook 主机先等 500 ms、通道再 16 ms，总 **516 ms/LATE**；四具碎片记录 9/9、1/1、6/6、9/9，唯一同 seq 全量主张未核验。Snake 是碎片 N/A，WallMimic 是实际 erase，D3 没有正例，不能改失败或据此判常规死亡产品缺陷。
- 独立退役前固定身份门核候选/运行 DLL 与探针副本、声明输入和原行最小摘录，2106 项前后等值；静态复核确认不是复制布尔。工具没有数字 exit 字段，保留这个缺证，不补造。完整原生键集合/旧 DLL 重建/实际加载观察/像素仍未核验。正式五文件回执相同；实际 case/save 审计仍 **FORMAL_SAVE_CHANGED**，列示缺失/新增各 8 条、元数据 3 条均属 Unity/Analytics，changed=0 不等于没有变动、reason 文字没有实际排除。
- 本轮 build 运行副本/完整日志/重复输入/缓存 **123,403,426 → 26,451,895 B，回收 96,951,531 B**；最小原行证据、原身份/失败/审计、必要备份和继续开发输入保留。旧五 editor 的 591,826,449 B 仍 local 守卫 BLOCKED，本轮未重试；没有触碰 local/.codegraph/正式资源。
- 详见 [新补窗记录](issue370-noclip-early-20261031.md) 与 [轻量回执](issue370-noclip-early-20261031.json)。#370 保持 open、无正式部署/Release；原 z3 失败不改写。此小范围按正常 PR 同步后继续 #318/#332 和小怪缺项，不重做 #369 v7/#371 已有实现，#21/#389 暂缓。

## 2026-10-31 续十：#370 终局捕获与明确销毁终点；#369 帧差假绿已定位并收紧

- #370 候选补 `FinalizeDeath` 同步终局捕获与楼层/会话清表，恢复同伴切片缺失外部桩；新增只读 LIFE/GONE/LIFE-END 与击杀前 owner，终点按 wireId/GUID/客机本端实例绑定。分析器 v1/v2 的身份、终点未知线号、回绕与同 poll 时钟反例均保留并在 v3 限定修正。
- 组合候选由独立检查者执行 9 项检查：重置 10、终点 52、旧根 14、同伴 310/22 变异、0x1B 8 变异、0xD3 80、全产品编译、23 IL、138 源探针编译，全部 exit 0。回执记 `inputsUnchanged=true`；独立静态核验未取得完整逐输入前后测量，不把这一布尔值当成已独立证明的全部输入恒等。**编译/离线通过不是实机验收。**
- `native-370z3` 已自然结束、原生流程 exit 0，终点分析 **BLOCKED**。独立复核确认日志层面的 Snake 78 ms、Mouser 47 ms 是有效主机击杀后同 wire/GUID/客机本端实例的明确 GONE；Chicken 在驻留期约 3.916 s 已发生原生 OnPreDeath，30 s 计划击杀时 owner=-1/dead=0，不能补算通过。真正致死来源未知，不据此改产品或关闭猜测组件。控制组 375/422 ms 与实际 erase 140 ms 单列；不勾 #205/#212。
- 同窗碎片分析保留 death-stage exit 1/failed（控制台 GBK 编码异常）、death-drop exit 1/failed、root-match exit 3/partial。四具的 8/8、2/2、6/6、10/10 日志字段对应有限确认；完整同序列号主张未核验。Snake 无组件是 N/A，WallMimic 本轮 erase 不能套正常死亡卡判产品缺陷。存档审计仍为 `FORMAL_SAVE_CHANGED`，不改成隔离通过；正式插件/游戏配置前后五项哈希不变。
- 旧 `native-370z2` 的“末条 STATE=消失时刻”和“WallMimic 是 erase 对照”已在 #370 [评论 10612](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370#issuecomment-10612) 撤回；原数据/失败回执不改写。旧原生目录 133,222,376 → 27,372,865 B；两轮同伴输出 3,067,069 → 0 B；组合检查输出 20,447,362 → 0 B。**新原生 `native-370z3` 129,378,140 → 27,029,299 B，回收 102,348,841 B**；原始完整日志/运行副本已退役，最小行号证据/输入身份/必要存档备份留存，失败与未核验不改写。
- #369 v6 有独立执行确认的**分析器假绿**：持续 3 帧滞后被跨时标最小帧差算成 2。v7 只在完全同 TickCount 消歧；32 测试及 7 个旧窗口复算通过，严格字段全部不变。369q 的 Spectre 两槽从票面 PASS 回到 FAIL/max12，不能沿用旧“21 全 PASS”验收。已发 [评论 10613](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/369#issuecomment-10613)；v7 两文件在原生窗口 `afterVerified=true` 后才合入，未改变本次原生冻结输入，最终提交树另行记录。
- 详见 [#370 本轮记录](issue370-finalized-terminal-20261031.md)、[#369 同刻判据](issue369-same-tick-verdict-20261031.md)。有限源检查点已通过 [PR #396](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/396) 正常合入 `88632a5b41ed5426ce274fa14f8a2384a7e52330`，本地/远端 main 核对一致，合入 tree 与已审最终候选逐字节相同；总票仍 open，无正式部署/Release。另退役七组重复源码快照 2,828,094 → 0 B；**五个本轮编辑 worktree 删除被 local 保护守卫 BLOCKED，591,826,449 B 原样留存，回收 0 B**，没有换方式绕过。源代码已集成，不把残留清理当下一实机的产品前置条件；随后继续小怪/Boss 优先项。

## 2026-10-31 续九：#371 第六轮（`native-371n`）——#213 变形压在窗口里 + 三处采样盲区

夹具新增 `transmog=SOURCE`：生成一具 BulletKin，驻留中途调它自己的原生 `AIActor.Transmogrify`
（真实游戏里变成 Chicken/Snake 的那一句）。`371m` 先因 `formWatch` 的作用域错误整轮编译失败；
修好后 `371n` 让变形第一次真的发生在窗口里，同时暴露两个采样口径问题并写进判据：
客机在 `ROSTER begin` 同一毫秒录到的 30 多具楼层既有同 GUID 怪不参与配对，
名单外 guid（变形源）只在主机采样那一具的寿命窗内比、且不作鬼影判据。

读数：11 具里 9 具 OK（GripMaster 第一次拿到 3 次可判迁移，最大 109 ms），0xD4 配对 39/39、
max 78 ms、0 不符。**#213 Chicken/Snake 仍是 `NO_HOST_FORM`**：变形跑起来了，但主机对结果那一具
只采到 2 行、没有「变形前后」的迁移可比，未观测、不判过；仍不勾任何子票。
身份与清理见 `build/goal-20261031/cleanup-371-round3.json`（build 27,281,591,470 → 26,907,302,262）。

独立核验又查出产品侧一处真实缺陷（R-B）：`keybulletFades` 只回收进入过消失态的条目，其余按收到的
0xD4 记录数在同一层里单调增长，只有换层才回落。已修（回收判断移到 `applied` 之前、每帧按现存副本表判、连续两拍才丢）；独立复核判 R-B **confirmed**，
并点出实例 id 复用风险，一并闭合（记录改存 actor 引用、按 `ReferenceEquals` 判存活）。
`BUILD-OK` 未部署，**待实机窗**。

## 2026-10-31 续八：#371 形态切换/形态材质：0xD4 判据加严 + 双端可见形态判据 + #202 客机离场淡出

先把 0xD4 判定链上三处可推导的假通过堵住（主机单边 GUID、`rx.flags` 不比对、500–2000 ms 仍算通过，
并按 `guid+adapter` 计缺项），再加一套**可见形态**判据（`tests/analyze_enemy_form_visual.py`）：两端夹具
`form` 选项逐变化采 `vis`/`shader`/逐部位激活位/影子/`tint` RGB/顶点色 alpha，主机每一次可见形态变化
客机必须在 500 ms 内画出同一组位，颜色与 alpha 按包络比。

这样一跑就查出 #202 的真实缺陷：原生 `KeybulletFleeBehavior` 离场时把材质换成 `Brave/LitBlendUber`
并把 `sprite.color.a` 从 1 淡到 0，客机副本不跑 AI、这一整段从来没发生过（修复前客机 `LitBlendUber`
出现 0 次、alpha 恒 100）。新增 `src/EtgMultiplayerEnemyFormKeybullet.cs` 只重放这三条表现后，
修复后客机 `LitBlendUber` 88/68 次、alpha 100→0，判据从两具 MISSED 变为 OK。

`native-371i`：11 具里 8 具在可见形态与 0xD4 两条判据上成立（最大延迟 109 ms，0xD4 配对 39/39、
max 63 ms、0 不符）；GripMaster 与 Chicken/Snake 三具 `NO_HOST_FORM`（主机本窗没进入该形态），
**未观测、不判过，一张子票也不勾**。详见 [记录](issue371-forms-20261031.md)，
清理见 `build/goal-20261031/cleanup-371-round1.json`（build 27,365,064,792 → 26,907,791,665）。

## 2026-10-31 续七：#369 查出并修掉「同一 clip 内帧回退不立即发送」的产品缺陷

0xD2 发送侧只把 clip/flags/代次变化当关键变更，**同一 clip 内的帧号回退**只能等 15 帧心跳（≈250 ms）。
Spectre 的 `teleport_out`（13 帧 / Once，播完由主体脚本把播放头压回 0）就撞在这上面：修复前主机
`662811796` 回到 0，客机 `662811890` 才跟上（94 ms、帧差 12），`-369n/-369o/-369p` 三轮都判 FAIL。

修法只加一种关键变更（同一 `clipHash`/`clipIndex` 且新帧号小于上一次**真正发出去**的帧号），
心跳与变换节流一字未动。修复后同名单同观测间隔：主机 `663627203` 回到 0，客机**同一毫秒**跟上，
跟随延迟 0。

逐票对比（21 槽）：修复前 11 PAIRED / 7 PARTIAL / 3 FAIL，修复后 11 / 6 / 4。**本段旧“产品缺陷已完全消除、剩余越界是应用前/后排序”的解释于2026-11-01撤回**，发送rewind修复保留；现v7两个Spectre槽仍FAIL/max12，原A同tick只有0/0，B12/0，不能据无seq的obs判断应用因果。见 [当前原行证据](issue369-raw-tick-evidence-20261101.md)。
另发现 #176 有 1 次帧差 3 的推进漂移、#167 第二槽 1 次 MISSED，均如实记，不当通过。
详见 [记录](issue369-frame-rewind-20261031.md)，清理见 `build/goal-20261031/cleanup-369-round3.json`
（build 27,531,323,485 → 26,912,052,411）。
## 2026-10-31 续六：#148/#149 拟态枪/手（`GunHandController`）产品缺口已补，两端相位对照成立

`GunHandController.Start()` 是造枪/手的唯一位置，而副本的 `Start` 被冻结 ⇒ 三具宝箱拟态在两端都只有
两个空手节点。本轮在客机侧补了一次原生形状的创建（`gun` 子节点 + `Magnum(Clone)` + 只手 + 描边，
不跑 `Update`/`LateUpdate`、不注册受击精灵、`m_gun` 保持 null），枪与手按权威端两位**分开**驱动；
并把权威端武器位采样从「只看 `AIShooter`」扩到「有 `GunHandController` 就看它自己造的那把」——
后者是实测出来的真缺陷：主机还没造枪时客机已收到「在画」，把自己造的那把提前画了出来。

| 轮次 | 内容 | 读数 |
|---|---|---|
| `native-370am` | #148 票面三具 | 枪/手画出来相延时 47/32/47 ms，最大迁移 47/32/47 ms，形状两端逐字一致 |
| `native-370an` | 三判据一次跑齐 | 根 clip 109/78/110 ms、帧差 1/0/1；枪手 46/78/31 ms；碎片 11/10/9 条、`OnPreDeath`→客机 375/297/250 ms，均落资源卡 [5,16] |
| `native-370aq` | 回归（普通带枪小怪） | BulletCardinal/BulletManWest 的 `AIShooter` 路径 78/31 ms，`abits=00` 与改动前同口径 |
| `native-370as` | 加严后单窗（三拟态 + 两小怪） | 相位 31/46/79 ms（gunhand）与 78/31 ms（shooter），根 clip 78/78/78 ms 帧差 0/0/1，碎片 28/28 配对、max 16 ms |

两个独立核验各推翻一处口径（相位本身没有 500 ms 门限、名单里某一端缺读数会静默消失），均已加严并重跑 `native-370as`。
判据第 2 条（`GunHandController` 两处 + `shadow`）在三具上都成立；#148/#149 两票本身已在 10-27
按「合并同类项」并入 #370 关闭，本轮是**总票清单项**的证据补齐。墙拟态这一轮没被唤醒
（`NO_HOST_PHASE`），如实记。详见 [记录](issue148-149-gunhand-20261031.md)，
清理见 `build/goal-20261031/cleanup-370-round3.json`（退役 13 个运行目录、共 1,196,272,737 B；实测 build 28,287,728,913 → 27,089,616,429）。

## 2026-10-31 续五：#375 双端四种来源全部取证（提交见下）

`build/native-376p-2p`：地面 / 奖励台（#295）/ 商店货位（#296）/ 丢枪（#294）四段，
**主机与客机各自**都读到正确卡片，且四段内容各不相同（`102/110/111/1`），所以卡片行能直接指认来源。

| 段 | 主机 | 客机 |
|---|---|---|
| 地面 | `row=102/瞄准镜/D` | `row=102/瞄准镜/D` |
| 奖励台 | `row=110/魔术糖/A` | `row=110/魔术糖/A` |
| 商店货位 | `row=111/重子弹/C` | `row=111/重子弹/C` |
| 丢枪 | `row=1/温彻斯特霰弹枪/C` | `row=1/温彻斯特霰弹枪/C` |

六处修的都是**夹具读数**（同款内容分不清来源、主机销毁广播清掉客机副本、`RewardPedestal.Spawn`
不自动注册、开局枪丢不掉、共享键发布的是最近那件、奖励台的 `SpawnsTertiarySet` 会撒钱污染 #239 币数）。
详见 [记录](issue375-pickup-sources-20261030.md)。

**仍不勾的两处**：#294 的「货币仍直接吸取且不出货币信息卡」在双端没有单独取证（与 #239 的"币被吸走"
在同一窗互斥，试过两次都把 #239 判红）；#295/#296 的「离开/售罄后清除」只在单进程轮取证。
`native-376p` 的 #239 判定与基线一致（仍只有既有的 `ac1-direction covered=1/2`）。

## 2026-10-31 续四：#375 夹具补齐「已领取 / 售罄 / V 切换 / 同场邻件」，三张子票仍不勾

上一轮列出的三条缺口，本轮全部补成可读数的夹具能力（产品源码一行未改），并跑完五轮实机：

| 缺口 | 本轮补法 | 读数 |
|---|---|---|
| 「已领取的奖励台」 | 夹具调**原生** `RewardPedestal.DoPickup`（`decompiled/RewardPedestal.cs:321`），下一帧再读（`Destroy` 帧末生效） | `SOURCE-BEFORE-TAKEN rowName=Potion of Lead Skin` → `SOURCE-TAKEN pickedUp=True display=destroyed … candidates=1 row=cleared` |
| 「售罄的货位」 | 夹具调**原生** `ShopItemController.ForceOutOfStock`（`:699`） | `acquired=True sprite=alive go=alive srcShop=0 candidates=1 row=cleared` |
| 「V 切换正确、描边与信息不串」 | 用 `FourPlayerShotsScenario` 的同一手法注入一次 `Input.GetKeyDown(V)`（按**帧号**，不是按调用次数） | `cycles=1 sel=1/2 manual=True selectedId=-45838 outlineId=-45838 rowId=67`，卡片从 `Potion of Lead Skin / D` 换成 `Key / 普通` |
| 「与地面物品同时在 2.5f 内」 | 台子/货位旁放一件**内容不同**的地面拾取物（Half Heart, 73） | 切换后卡片与描边一起换到邻件，走开再回来（`SOURCE-BACK`）自动回到最近那件 |

两个夹具坑（都不是产品缺陷，写进夹具注释免得下一个人重走）：

* 「销毁」必须**下一帧**读：`UnityEngine.Object.Destroy` 帧末才生效，同一帧读永远是 `alive`（前几轮
  `display=alive` 就是这么来的）。判据用 `UnityEngine.Object` 的 `==`（查 `m_CachedPtr`），
  `ReferenceEquals` 只能回答「字段是不是托管 null」。
* 切换键注入不能按调用计次：同一帧里游戏自己的输入代码会先把那一次拿走，产品的
  `IsInputOverridden` 路径永远问不到。按 `Time.frameCount` 注入才对。
* 另两条试过并放弃的路记在夹具注释里：`LootEngine.SpawnItem(Gun)` 会变成真实丢枪碎片（落点不可控、
  被玩家捡走）；前厅无会话时 `GivePrefabToPlayer` 后 `inInventory=False`，`DropPassiveItem` 无物可丢。

**双端已拿到一条来源的读数**（`build/native-375p-2p`）：同一件非货币地面拾取物在主机与客机**各自**
进入候选并成为选中项（`A srcGround=1 candidates=1 selected=Scope(Clone)(Clone)(102)` /
`B srcGround=1 candidates=1 selected=Scope(Clone)(102)`）。这条读数经过三次夹具修正才成立
（旁路 `SpawnItem` 不在同步通道上 / 丢弃物默认私有、要按原生共享键发布 / 必须等产品登记完再按）。

**仍不勾**：#294 的「普通主动/被动道具无回归」在双端轮里没有单独取证；#295/#296 的双端读数
（奖励台、商店）还没做——双端轮里只布置了地面这一条来源。三张子票一张都不勾。

顺带修掉两条长期红门（都与本轮无关，改动前后同样失败/通过）：
`tests/test_pickup_sweep_native.ps1 -Mode Compile` 自 `f6ee9977` 起把 runner 里**条件包含**的
`RealPlayNamedBossFixture.cs` 当成必需源，编译门永远 `probe source missing`；现按 runner 自己的规则跳过。
修后 `PICKUP-SWEEP-COMPILE PASS sources=138`。


## 2026-10-31 续三：#375 读数缺陷已修，三张子票仍不勾

- 上一轮把「候选首项 `MetalSkin`、卡片印 `Potion of Lead Skin`」当成产品矛盾——**是读数缺陷**：
  ①候选与卡片相隔 1.6 s 分两次读；②候选 `name` 是 prefab 名，卡片印的是显示名
  （`DropInfoName` → `EncounterNameOrDisplayName`，`src/EtgMultiplayerDropInfoPanel.cs:405-409`）。
- 夹具改为「卡片与候选同刻读」并新增 `selectedName=`（`93fb52f6`）。重跑 `native-375y-{pedestal,shop,thrown}`：
  三轮 `selectedName` 与 `rowName` 逐字相同，`SOURCE-LEFT` 都是 `candidates=0 row=cleared`，
  奖励台轮还有 `candidates=2` 的最近优先读数。
- **仍不勾**：判据要求「主机、客机**各自**靠近」（本轮是前厅单进程），且缺「已领取的奖励台」「售罄的货位」两支与 V 切换轮次。
- 本轮 `pickup-sweep-2p` 实机窗 34/35 PASS，`ac1-direction covered=1/2`（币 2 `neverReachedClient`）如实记 FAIL，与本票无关。
- 清理：七个运行目录 4,308,978 B 退役，只留 7 份 `report-*.log`（17,213 B）。

## 2026-10-31 续二：夹具一致性门的三处恒假判定（#376/#328）

`check-fixture-conformance.ps1` 改动前是 `ASSERTIONS=81 FAIL(new-gates)`，**6 条恒假**。
逐条查到根因，全部是「把不适用当成失败」，不是夹具坏了：

| 断言 | 根因 | 修法 |
|---|---|---|
| `ROUTE_PLAN_SHAPE_*`（4 条） | 只认 `-Argv @(...)`；ammoconda/beholster/treadnaught 用 `$precheckArgv = @(...)` | 两种写法都算接线，唯一失败是「声明了却不往下传」 |
| `FIXTURE_SEED_BASELINE_DECLARED` | 要求「至少有人声明基线」，但 `2edfa1cd` 已刻意删掉基线声明 | 改成「声明了就必须接线」，0 个声明时不适用 |
| `DRIVER_IDENTITY_SECONDS_MATCH_FIXTURE` | 把运行时取值（convict-past/hunter-past）与默认值被覆盖（beholster 120f vs 240）当成不一致 | 运行时取值也算登记；字面量在被覆盖时不比对 |

现在 `ASSERTIONS=81 PASS(new-gates)`，`check-fixture-launcher-binding.ps1` `PASS 82/0`，主检出 `BUILD-OK NOT-DEPLOYED`。
三条负控各只让对应断言变红（删 ammoconda 的 `-RoutePlan`、把 gorgun 的 120f 改成 127f）。
提交 `b6683fed`；#376 里 #328 这一子项已勾，其余 6 张子票仍未动。

## 2026-10-31：#369 补齐 6 张子票的名单（16 槽位，10 PAIRED）+ #318 复制体部件黑化

- **#369 名单扩容**：`roster-369-gap.tsv`（9 GUID）实机窗 `native-369L2` 实际生成并登记了
  #133 `Bulletman_Mech`、#156 `WallMimic`、#164 `GripMaster`、#167 `DisplacerBeast`、
  #188 `BulletShark`/`BulletSharkBig`——全部有 `table`+`ent` 且两端一致。分析器给出 16 个槽位：
  **10 PAIRED**、6 PAIRED_PARTIAL。`#148` 的三个拟态依然 `slots=0`，是产品侧没建槽，不是没观测。
  口径未变（PAIRED 才据以勾选），因此这 5 张子票**仍未勾**；但「名单里没有」这一类不再成立。
- **#318 `jammed-replica-body-parts` 已实现**（`a7578b12`）：反编译确认 Bashellisk 节段就是原生
  `healthHaver.bodySprites`（`BashelliskBodyController.cs:65-68`），原生会给它们全部换 phantom shader；
  客机此前只换根精灵。已补 `ApplyReplicaPartJammed`（只读本端事实，不改通道）。
  离线 517 checks / 0，两条负控 KILLED。**尚无原生窗**（Ammoconda 夹具不制造黑化），故不勾此项。
- 既有红灯：`check-fixture-conformance.ps1` 的 `FAIL(new-gates)`（`ROUTE_PLAN_SHAPE_*`、
  `FIXTURE_SEED_BASELINE_DECLARED`、`DRIVER_IDENTITY_SECONDS_MATCH_FIXTURE`）改动前后同样失败，非本轮引入。

## 2026-10-30（续六）：#318 Treadnaught 0xD5 已合入（7814f34d），排气一项记 BLOCKED

新 0xD5（State，协议 150 / 0.150.0）已合入 main 并同步；**未永久部署，整票仍 open**。实机 after-resource-v9：飞舱盖与 pop **客机真实通过**（pop A24/B6、共享 layer22/frame 596–602 中 5 组），排气仍 failed——204 个失配全部落在主机 IsGone/renderer=0、客机 CanCreate 门控关闭、两端皆不绘制的一段，双方实际呈现的 390 个稳定配对 0 失配；该轴受既有门控语义阻挡，按票面边界记 **BLOCKED**，不降阈值。离线 220 checks/0、14 mutation 全 killed、12 接线负控；主检出 BUILD-OK 且四门外层检查通过。`boss-healthbar-jammed` 经独立核验 **confirmed** 为原生血条 UI 无对应物，归 `UNCOVERED(no-evidence)`；`jammed-replica-body-parts` 的 `ReplicaParts` 全集 0 命中，仍需按实际部件形态取证。详见 [Treadnaught记录](issue318-treadnaught-20261030.md)。

## 2026-10-30（续五）：#318 Treadnaught 加法通道 WIP，未合入/验收

隔离候选0xD5/协议150，接受主检出仍461f2610。首次修后实机只有飞舱盖采样轴passed，排气和pop均failed；不以旧#88 wrapper或编译绿灯关闭票。新的只读资源/owner诊断已通过独立编译与静态接线核验，资源原生窗已结束且原三轴仍failed/passed/failed；已确认真实pop层22与作者层0的比较阻断，限定修正、214项/11完整mutation已通过离线及独立静态核验，后续两轮修正（作者默认剪辑目录 + 隐藏存活主机保留实际排气 flags）已离线 220 checks/0、14 mutation 全 killed、12 接线负控通过；实机 v9 中飞舱盖与 **pop 首次真实通过**（客机 6 个 pop 可见样本、5 组共享 layer/frame），排气仍 failed：204 个失配全部位于主机 IsGone/renderer=0、客机创建门控关闭的 0~11 秒、两端皆不绘制的窗口，双方实际呈现的 390 个稳定配对 0 失配。该轴受既有门控语义阻挡，已按 blocker 记录而未调低判据。v5/v9 分别即时回收 517389636 与 512674973 字节。失败、源码/DLL身份、清理字节及后续步骤集中见 [Treadnaught记录](issue318-treadnaught-20261030.md)。当前代码未永久部署。

## 2026-10-30（续四）：#318 两项缺口——Dragun 直接切曲与骨屑

- **`g2-direct-audio`（合入）**：0xCF 播放帧新增 `direct` 位，主机 `SwitchToDragunTwo` 打上、
  客机收到就调**同一个原生方法**（不走 `SwitchToBossMusic`，那会把事件挂到别的 emitter 并留下已武装冷却）。
  双端原生窗各恰好一次原生调用、客机在收到主机帧之后才切（见 [记录](issue318-g2-direct-audio-20261030.md)）。
- **`dragun-spawnbones-debris`（合入）**：0xD3 新增第三类 kind（协议 → 148）。骨屑由
  `DraGunDeathController.SpawnBones` 自己 `SpawnVFX`+`Trigger`，既不经过头盔也不经过 launcher；
  主机在 private `SpawnBones` 上装 prefix/postfix、按 `AllDebris` 差集取（与 launcher 共用深度计数，
  不会重复计数），客机按同一字段下标取本端 prefab，名字哈希不符就记 missing。
- **两处真实的坑**：①`SpawnManager.SpawnVFX` 走池管理器，`PrefabPool.SpawnNew` 会给实例名追加补零编号，
  `name == prefab || name == prefab+"(Clone)"` 永远不中；②到骨屑时距击杀已 9 s 以上，
  `enemyStates` 早被摘、#368 的 dying 表只有 8 s，id 必须另记（同一次死亡扫描处登记、30 s）。
- **实机**：主机 `id=0 captured=5/3/2/2/1 totalSent=13`，客机 `recv=13 replay=13 missing=0 bonesReplay=13`；
  并由 `28984a40` 现构建跑了修前基线（主机无骨屑字段、客机 `recv=0`）。
  analyzer 仍有一项既有红（`intro/B particleMax>0`，修前同红），故 `issueClosureEligible=False`。
  详见 [dragun-spawnbones 记录](issue318-dragun-spawnbones-20261030.md)。
- **`room-customAmbient`（已修）**：客机 `KindAmbient`/`KindFade` 此前**一帧都没应用过** ——
  `VFX_Enemy_Collection` 同一集合里 layer 0 的手部 poof 与 layer 22 的枪口闪光被判歧义，
  `TryApplyDragunIntroFrame` 把**整条流**关掉，同帧屏幕记录一起丢。修法是让 0xBB 记录 +6
  承载**源 layer**（`0xFF` = 未携带，旧语义不变），客机按 layer 选中同一对象；协议 148 → 149。
  原生双端两轮独立运行：客机 `apply ok=511/743 threw=0 screenAmbient=120/353`、
  `ambientMin 0.5822 → ambientMax 0.9167`、`fadeMin 0.0`（修前 `0.605968` 恒定、`fadeMin 1.0`）。
  详见 [room-ambient 记录](issue318-room-ambient-20261030.md)。
- **仍未做**：`TryApplyDragunIntroFrame` 的失败语义仍是整帧全有或全无（本轮只把"必然歧义"变成
  "能选中"）；`MetalGearRatIntroDoer` 写 `Dungeon.OverrideAmbientColor` 那一支未覆盖。
- **静态排查（未勾）**：`boss-healthbar-jammed` 在原生 UI 侧**没有对应物**
  （`GameUIBossHealthController` / `BossCardUIController` 全不读 `IsBlackPhantom`），
  应按 `UNCOVERED(no-evidence)` 处理；`treadnaught` 尾气与舱盖确实未覆盖（副本 MonoBehaviour 被停用，
  `Update` 的 `Emission` 开关与 `guy` 的帧事件都不会发生）。

## 2026-10-30（续二）：#371 通用形态状态通道 0xD4（合入，不勾子票）

- **#371（合入，保持 open，0 张子票勾选）**：新增 `0xD4`（State/UnreliableNoDelay，8 B 头 / 8 B 记录），
  六个适配器读各形态控制器的状态值：`bloodbulon` / `tbulon` / `shelleton` / `gripmaster` /
  `transform`（Miner、Met）/ `keybullet`（Chance、Key 子弹）。协议升到 147。
  - 根动画器已由 `0x10` 按 clip 镜像；本通道补的是 **clip 读不出来的状态值**（goop 半径、材质、碰撞盒、影子）。
  - 主机 0.1 s 采样、只有状态真正变化才发；客机只贴「隐藏 / 无碰撞」这两个原生动画事件本身的结果，
    **不写控制器私有状态**（它们的进入/退出都是私有协程，反射硬写只会造残影）。
- **实机**（两轮同名单）：主机累计发 16 条，客机 **`recv=16 applied=16 unknown=0 invalid=0`**；11/11 生成。
  逐 GUID 只有 7 个拿到客户端窗口读数，#191 Met、#202 钥匙子弹、#213 Chicken/Snake 未观测。
- **离线**：BuildOnly exit 0；`0xD4` 84 项、`0xD3` 回归 75 项、`0xD2` 回归 95 项、探针 CompileOnly 137 源 errors 0。
- **为什么不勾**：票面要求「状态序列与时间差」的逐项判据；本轮只证明状态值发出/到达/应用且无未知/非法。
  CoalGuy 的形态材质、Chicken/Snake 的变形结果都没有形态控制器可比。
- 详见 [#371 记录](issue371-enemy-forms-20261030.md)。

## 2026-10-30（续一）：#370 通用死亡附属物通道（不关闭），并修掉 0x1B 碎片客机重放缺陷

- **#370（合入，保持 open）**：新增 `0xD3`（Event/ReliableNoNagle，8 B 头 / 28 B 记录），主机把
  `HelmetController.OnPreDeath` 与 `ExplosionDebrisLauncher.Launch` **真的产生**的 debris 作为事实发出，
  客机用本端同一 prefab 走原生 `SpawnManager.SpawnDebris` + `DebrisObject.Trigger` 重放。协议升到 146。
  - 主机只观测：不改原生字段、不替换返回值、不拦调用；只收死亡事务里的 debris（血量 ≤0），排除尸体。
  - 记录带预制体名 FNV-1a 身份；客机名字对不上就记 missing，不换预制体顶上。
  - 头盔按 `HelmetController` 组件索引取，不再「取第一个」；同名 debris 源视为歧义、解析成 missing。
- **同时修掉真实产品缺陷（0x1B，#205 遗留）**：客机重放从 `enemyStates` 取 guid，而死亡终态已经把这具删掉，
  于是永远解析不到 prefab、记录挂到 pending 过期，重试还逐帧记 missing。
  改为回落到 `DeadEnemyGuid`，重试不再计 missing。
- **实机**（同机双端，21 GUID）：头盔 **3/3 配对**（`recv=1 replay=1 missing=0` 每具，#125/#126/#131）；
  0x1B 修复前后对比 **102 收 / 35 放 / 缺 47,958** → **98 收 / 98 放 / 缺 0**。
- **离线**：BuildOnly exit 0；`0xD3` 75 项、`0xD2` 回归 95 项、`0x1B` 契约 + 8 个变异控制、探针 CompileOnly 137 源 errors 0。
- **边界**：碎片 8 张子票的「30 帧/500 ms 内进入脱落阶段」没有逐帧取证，**不勾**；两个无死亡控制器的 GUID、
  两个客户端窗口空白的 GUID 记未覆盖。11 张子票本轮勾 3 张。
- 详见 [#370 记录](issue370-enemy-death-attachments-20261030.md)，读数在同名 JSON。

## 2026-10-31：#369 单帧剪辑每帧递增代次（已修）+ 分析器归属缺陷（已修）

- **真实产品缺陷**：1 帧 Once 剪辑（`GunNut_Chain` 的 `blank`）播完后原生清 `Playing`、完成回调又立刻
  `Play`，`Playing` 位每帧翻转；产品的重播判据把 `!observedPlaying` 当成重播，于是**每帧**递增播放代次。
  实机 `native-369j`：同一槽位 1038 条 tx、代次涨到 255 环绕，客机做了 512 次 `replay`。
  修法：单帧剪辑不计代次（其余判据不变）。`native-369k` 复核：1248 条 tx 里 1218 条 `gen=0`，无环绕。
- **分析器缺陷**：同 clip 的 0 ms 占位切换会抢走客机 episode，紧跟着的长 episode 被判「不可分辨」。
  改成「最近的同 clip 切换优先，等距归后一个」。19 个 PARTIAL 里有 24 个 episode / 17 个槽位属此类。
- **离线**：BuildOnly exit 0；播放 28、wire 95、pose 34、分析器 14、新增 `test_enemy_child_replay.ps1`
  4 项 + 负控 killed，全部 exit 0。
- **仍未勾子票**：剩余 8 个 PARTIAL 全是 15–16 ms 瞬时切换或「一个客机 episode 覆盖两次主机切换」；
  唯一 FAIL 实测延迟 78 ms（约 5 帧）远在门限内，判红是因为前一次 0 ms 切换无法被独立观测——
  分析器严格，不是产品超时，不降低判据。

### 2026-10-31 续二（同票）：把「够不着」和「没跟上」分离，判定不变

- 21 个非 PAIRED 槽位逐条归因（两窗合计 59 条非 OBSERVED 切换）：`subSampleSwitches`
  （宿主可见 ≤ 1 个观测间隔，15–16 ms 或 0 ms）11 + 32；`heldWholeSpan`（客机每次观测都显示该 clip，
  只是进入那一帧被上一段 episode 占掉）10 + 6；**其它 0**。分析器新增这两个只读字段，
  `verdict` 与各 miss/applied/ambiguous 列表算法一行未改，判定结果与上一轮逐槽一致。
- 票面字面三项（clip 一致、帧差 ≤ 2、已观测切换延迟 ≤ 500 ms）在 15 个非 PAIRED 槽位上 **0 越界**；
  判红全部来自我们自己加的「每次切换都必须被独立观测」。该条不写在票面上，故既不构成票面失败，
  也不构成票面通过：**仍不勾子票**。
- 名单 23 GUID 覆盖 17 张子票；#133/#148/#156/#164/#167/#188 六张本窗一条记录都没有（其中
  `Mimic_Wood/Green/Silver` 有名单但零 `ent` 行），已在票面显式列出，不静默跳过。

## 2026-10-30（续二）：#370 逐记录判据落地，并修掉 0x1B 每次死亡上限缺陷

- **补齐判据**（不是补齐解释）：两条通道各加只读逐记录出口 `ETGM_DEATH_DROP_TRACE` / `ETGM_SHARD_TRACE`
  （`[death-drop]` / `[shard]` 的 `tx|rx|rx-late` 行，同一把 `Environment.TickCount` 时钟，默认关闭），
  新增 `tests/analyze_enemy_death_drop_trace.py` 做 guid+kind+index / guid+cluster+object 配对与资源卡核对。
- **真实缺陷（已修）**：0x1B 主机每次死亡上限 8 条 < Mimic 一族资源卡 Σmax=16。
  `native-370f` 实测主机原生甩出 `fresh=13/10/10/13` 条被截断成 8 条，客机必然少画。
  上限提到 16（= 单包 ChunkMax），wire 不变；新增只读 `ShardFxCapTruncated` 计数。
- **资源卡**：从 `enemies_base_001` 直读 21 个 GUID 的 `SpawnShardsOnDeath.shardClusters`
  （`build/goal-20261030/370-shard-cards.json`）。Mimic 族 [5,16]、AngryBook/Bird [4,10]、Mouser [1,2] 等。
- **实机**（`native-370f`，21/21 生成与击杀）：附属物 3/3、碎片 **111/111**，**114 条逐记录配对、0 未配**，
  时差 **max 16 ms**，**15/15 具碎片数落在资源卡区间**，截断行 0。
- **口径写清**：票面「`OnPreDeath` 后 500 ms」与实测的「捕获→重放 ≤16 ms」不是同一段——
  主机 `ROSTER-KILL` 到产品捕获之间是原生死亡链自己的等待（实测 0–1125 ms），不归本通道管。
  所以**仍不勾子票**：不把通道侧结论当成原生死亡链侧的观测。
- #157 WallMimic 仍无逐记录行（原生没走到 `HandleShardSpawns`）；#126 BulletSkeleton、#212 Snake 资源里
  没有任何死亡附属物组件，按 N/A。

## 2026-10-30：#369 通用子动画器通道实现合入（不关闭）

- **#369（合入实现，保持 open）**：新增 `0xD2` 通用子动画器通道，协议升到 145；非 Boss 敌人 prefab 的
  根外 `tk2dSpriteAnimator`（含带动画器的影子）按路径表逐槽同步 clip/帧/代次/可见/翻转/激活/位姿。
  - 路径先转义再附同名兄弟序号，避免 `Eye#1` 与 `a/b` 错绑；两侧由同一 prefab 构造最多 16 槽。
  - clip/标志/播放代次变化立即发送，位姿至多每两帧、其余每 15 帧心跳；代次随心跳走，不依赖单次不可靠事件。
  - 客机 `Stop → Play(clip,0) → Seek → Resume/Pause`，RandomFrame 走 clipTime，PingPong 做镜像相位换算；
    前缀只拦本通道已绑定的客机子动画器，主机、根与未绑定实例放行。
  - ShadowObject 自身是槽位时，根 `0x10` 的影子贴片停止抢写。
- **离线**：BuildOnly、wire 95、播放 27、分析 13、探针 CompileOnly 137 源 errors 0，均各执行一次 exit 0，
  前后输入与暂存 patch 未变（回执 `build\check369h\checker-receipt.json`）。
- **原生双端**（同一 DLL `5892e86b…`）：7 GUID + 23 GUID 两轮，spawned 30/30、missing 0；
  46 个槽位 **27 PAIRED / 19 PAIRED_PARTIAL**，0 丢失切变、clip 不匹配 0，
  320,890/320,890 已配对帧差 ≤2（max 2），tx→rx median 0 / p95 16 ms。
- **边界**：23 张子票只有 27/46 槽位满足「PAIRED 才算通过」，**不勾满、不关闭**；19 个 PARTIAL
  是 15–31 ms 内的同剪辑来回或末端窗口不足，保留为未核验。
  「同毫秒观测折叠」的放宽判定实测会把真实 2–3 帧折掉，已回滚。
- **静态复核**：播放分支三条主张独立 confirmed；两处边界（`fps==0` 的 Once、前缀短路另两处旧前缀）已写明。
- 详见 [#369 记录](issue369-enemy-child-animator-20261030.md)，读数在同名 JSON。

## 2026-10-29（续三）：#368 小怪具名 VFX 通用通道合并关闭，#182/#194 重开

- **#368**（关闭）：新增 0xD1 通用敌人具名 VFX 通道，协议升到 144。
  - **主机是唯一来源**，范围是联网非 Boss 敌人的根 AIAnimator 及其子动画器链上的具名 VFX，涵盖行为调用、动画帧事件和死亡后的调用。客机副本让位，不自己调原生。
  - **验证用数据驱动的名单夹具** `tests/RealPlayEnemyRoster.cs`，选项有 `dwell/ghost/steps/nounseal/lane`。
    - 同一 DLL `5AB70335…` 跑了五轮原生（368h–368l），主机共转发 912 条，客机全部重放，零丢弃，延迟中位 15–16 ms。
  - **114 项结果**：
    - 91 项配对；
    - 7 项经独立核验确认原生从不播放；
    - 9 个敌人没有具名池；
    - 7 项是陷阱房变体，夹具无法生成。
  - **38 张子票勾 36 张**，其中 #144、#177 按 N/A 勾选。#182、#194 的粒子不在 NamedVFX 池里，已重开单独跟踪。
  - **补测查清的两件事**：
    - 入口起点那一列有 `Candle` 和远端玩家的目标代理，挡住了竖向冲撞，用 `lane` 绕开；
    - GrimReaper 带 `KillOnRoomUnseal`，在没封门的房间里一生成完就自杀，用 `nounseal` 关掉。
  - **边界**：Revolvenant 子动画器挂点不跟手，转 #369；Boss 的专用转发保留原样，转 #332/#318。
  - 详见 [#368 记录](issue368-enemy-vfx-20261029.md)，读数在同名 JSON。

## 2026-10-30（续三）：#389 定案为原生钥匙图标，时钟与角标改为避让

- **来源已定案**：右上角白色碎块是**原生** `MetaCurrencyPanel` 下的 `KeySprite`(`hbux_icon_001`)
  与 `KeyLabel`(钥匙数)。控件枚举（`UI-SCAN-VISIBLE`，逐控件矩形/sprite/文本/父链）与对照截图
  （隐藏这两个控件后白色像素 911 → 22，剩下的 22 是时钟数字）两条独立判据一致。不是 Mod 画的，
  与 #365 暂停页灰块（注入行被放大 27.9 倍）不是同一原因。
- **处理**：按票面第二分支——原生元素 → 时钟与角标避让。新增 `src/EtgMultiplayerHudCorner.cs`
  （纯函数）+ `src/EtgMultiplayerHudCornerAvoidance.cs`（每帧**只读**原生叶子控件的屏幕矩形），
  时钟与角标在原生占住右上角时整体下移；不占时一个像素都不动（保住用户 2026-10-06 接受的位置）。
- **顺带修既有红灯**：`PluginVersion` 落后协议三代（0.143.1 vs Rev 147），`test_version_badge.ps1`
  在 HEAD 上本来就是红的；按该测试声明的规则改为 `0.147.0`。
- 离线：hud-corner 26/0、system-clock 16/0、version-badge 42/0、`-BuildOnly` exit 0。
- 详见 [#389 记录](issue389-hud-corner-native-key-icon-20261030.md)。

## 2026-10-29（续二）：#365 两档实机截图与 6 处修复；新开 #389

- **#365**（关闭）：
  - UiCapture 新增 `-UiLargeRole A|B` 和 `-UiSettlement End|Victory`。
  - 960x540 与 1920x1080 各跑一整轮：u365-f、u365-g，最终 DLL `35715F02…`，都 PASS。
  - 大厅五页、看板、两种结算和 F9 面板在两档下都不溢出、不重叠，已逐图独立核验。
  - 修了 6 处：
    1. 540 下大厅位图字丢笔画：`LobbyTextScale` 保证字形不小于 1:1。
    2. 右上按钮压在系统时钟上：`LobbyTopActionY`。
    3. 大厅里版本角标压左下按钮：改用底栏空位 `LobbyBadgeSlot`。
    4. F9 面板下沿盖住角标：`PanelMaxHeightAboveBadge`。
    5. 房主看板文案。
    6. 暂停页灰块：#19 的注入行继承了打开动画的缩放，放大 27.9 倍。
  - 离线：version-badge 42/0，lobby-metrics 449/0，变异 15/15 被拒。
  - 详见 [#365 记录](issue365-ui-capture-20261029.md)，读数在同名 JSON。
- **#19**：注入行尺寸已修好。行内文字被裁成「上传诊断」、贴着边框，这部分仍归本票。
- **#389（新）**：前厅和暂停页右上角有来源不明的白色碎块，10-23 的截图里已经有，比版本角标早；时钟与角标盖住了它的一部分。

## 2026-10-29（续）：#325/#327 换层窗口取证，客机 Boss 开场停发姿态已修

- **#325**：main `b295a6c0`（DLL `1E529077…`）跑原生 3 层和 4 层，种子 892748981。
  - 每次换层，主机 `hasPos` 都在约 10 s 内由 new-sample 恢复；2→3、3→4 的离场门都放行。
  - veto 只出现过 `blocked-players`，没有出现 `readings-missing:position`。
  - `sameRev=0`，`poseDrop` 只有连接期计数，H1/H2/H3 都没有触发。原始 no-pos 机制没有复现，按 PREREG §7 判据 4 记为合格，不写成「机制已确认」。
  - `-BuildOnly`：errors=0，warnings=73，SOURCES=369。
- **#327**：
  - 行为判据满足：5 次换层的 `follow-window` 都约 10 s，之后回到 `ok`，`poseTx` 持续增长。
  - D3 是原生事实，由 180 s 的 `FailClientFloorWait` 兜底，不手写 `IsLoadingLevel`。
  - D4 定位为「当前代码里结构上不存在」：客机的离场和各换层入口都被拒绝或记入待办；主机描述符只在门放行之后发出。
  - **新修复**：客机每次 Boss 开场都会停发姿态 10–20 s，主机 `ghosts=0`。原因是输入锁让 `readiness-wait` 重新武装 `pendingStartSeen`，姿态门把它当成了「开局未完成」。
    - 改为纯函数 `FloorWindowState.PoseGate`，配合 `ClientFloorEstablished()`：只在本层已为当前 epoch/世代报过就绪、原生楼层仍在原地时放行。
    - 换层窗口照旧停发，`pendingStartSeen` 及其他读者都不改。
    - 修后原生 4 层两次 PASS（最终 DLL `89678F5B…`）：三次开场 `poseGate=ok`，`poseTx` 每 5 s 增加 100，主机 `ghosts=1`；修前同窗 `pending-start` 8 个采样。
- 同 PR 修好被 #366 弄坏的两个离线测试：`test_heartbeat_pose` 92/0、`test_weapon_presentation` 104/0。
- 详见 [#325/#327 记录](issue325-327-window-20261029.md)，读数在同名 JSON。

## 2026-10-29：#305 首领集合门、#367 长局对照、#366 断流保留

- **#305**（#372 子项，PR #385 → `958f0af8`）：首领集合门每帧重复 `DoSeal`（子门侧的门主门 `IsSealed` 恒假），
  封门动画事件处理器每帧 +1 ⇒ 主机 GC 风暴与 StackOverflow；改为主门/子门/子挡板任一已封即视为已封。
  离线 10/0、5 变异全拒。详见 [issue305 记录](issue305-boss-gate-seal-20261029.md)。
- **#367**（PR #386 → `e762d39a`，已关闭）：五层同负载前后对照，确认 #305 是长局卡顿来源之一；剩余堆增长归属转 #377/#274。
  详见 [issue367 记录](issue367-long-session-20261029.md)。
- **#366**：原生断流窗口证明 10-27 的「断流保留敌人副本」从未生效（同阈值竞态，修前 `heldTicks=0`、屏内 3 只全毁），
  并且客机上主机身体断流 3 s 即消失；改为「断流能解释副本自身静默」才保留、队友身体同规则、PeerTimeout 边界。
  离线 22/0、10 变异全拒；原生 4 s 断流 PASS（62→62、屏内 3/3、主机身体缺帧 0）。
  详见 [issue366 记录](issue366-outage-hold-20261029.md)。
- 更正：main 上 `1b3d0f23` 的提交标题是占位的「docs: test」，实际内容是 10-28 晚的状态更新；不强推改写，在此注明。

## 2026-10-28 晚：自由规划轮（恢复 Goal）——#382、#360/#361/#362/#364 合并关闭，#316/#317/#326 收口

- **#382**（PR #383 → `775b7eb4`）：霸权币基线包改发当前落点，已有副本按基线跟位；`FollowCoinWirePose` 死区改按显示位置判断。
  离线 `test_coin_baseline_pose` 19/0、7 变异全拒；原生 `meta-coin-sweep-2p -LateBaseline`：修前 FAIL 51/3（仅三条落点）、修后 PASS 51/0，默认 47/0。
  详见 [issue382 记录](issue382-coin-baseline-pose-20261028.md)。
- **#361/#362/#360/#364**（PR #384 → `10ef3307`）：四端延迟列统一读主机已发布的四槽快照（无实时 RTT/本地兜底）；Weak80 回环 UDP 两端
  17 发布=17 收、四端 27 发布按序收、HUD 行全部匹配；版本角标五画面截图。详见 [issue361 记录](issue361-ping-display-20261028.md)。
- **#317/#326**：通用入场素材通道（`d750da79`）的原生下限由 #77/#85/#92 三个非 Gull Boss 窗口满足，关闭；**#316**：目的随 #85 关闭达成，关闭。
- 清理：两个已合并 worktree 共回收 1,112,170,332 B；轻量证据保留于 `build/issue382-20261028/`（9.2 MB）、`build/issue361-20261028/`（5.7 MB）。

## 2026-10-28：#355 霸权币客机落点跟随已修复合并并关闭

**#355**（分支 `fix/355-coin-wire-pose`，commit `3c1e506a`，PR #381 → main `a281d57c`，已关闭）：
`0x40 MsgCoinSpawn` 只带 `RegisterHostWorldCoin` 记的**入世位姿**，而原生 `LootEngine.SpawnCurrency`
给每枚币不同初速、`DebrisObject.Trigger` 把它们弹开，实测三枚相距 1.5–3.1 单位；客机首包即建副本，
之后的重播被 `HandleCoinSpawn` 的早退丢弃，于是客机三枚永远叠在入世点，主机 claim 又用本地真实位置
（半径 4）校验，偏差再大就「看得见却捡不到」。

修复（`src/EtgMultiplayerCurrency.cs` +51/−5）：`CoinWirePose` 让重播带副本实时位置；
`HandleCoinSpawn` 对已知币改为 `FollowCoinWirePose`；后者只在 grounded、未拾取、未在收集动画、
本地已落定时移动副本（0.25 死区）并重初始化刚体，权威状态与终态不动。

真机双端同夹具 `meta-coin-sweep-2p`（受控标记 BulletMan 原生奖励）：
修前 `native-r26`（`81D5A27A…`）`FAIL 47/3`，三条全是 `ac1-position-and-form`（客机三枚全在
174.50/20.06）；修后 `native-r25`（`3F5582DF…`）`PASS 47/0`，客机落点 176.50/22.25、175.31/18.88、
173.69/18.88 与主机逐枚 ≤0.25，三枚均 `origin=collision`、距离 1.24/1.51/0.97，`META_CURRENCY 3→6`，
主机 `served=3 native=0`。离线 `test_coin_wire_pose` 10/0（4 变异全拒）、`test_meta_coin_json` 15/0、
`test_meta_coin_sweep_options` 67/0、`test_coin_claim_recovery` 58/0。

**边界**：用户原话「客机无」在本夹具**未复现**——客机一直有 3 枚副本且可见，可复现并可判的是
落点不一致；自然 Boss 战掉落未复核，不含音频，不证明存档跨重启，未做四人客户端验收，正式插件未部署。
详见 [issue355 记录](issue355-coin-wire-pose-20261028.md)。

清理：移除两个已合并 worktree（检查树 144 MB、编辑器树 126 MB）；会话目录 17,882,642 B → 13,893,374 B，删 35 项 3,993,562 B；保留 `evidence/` 2.66 MB 与两个候选 DLL。`local/` 无本轮生成物，记 BLOCKED 不绕过。

## 2026-10-28：#343 客机换层墙拟态崩溃已修复合并；#330 首层大厅输入锁泄漏已修复合并

**#343**（PR #379 → main `6de0ff25`）：客机在 `AIActor.OnEnable` 里把本地生成敌人流放 `+500,+500`，
原生 `InstantiateDungeonPlaceable` 随后才调 `WallMimicController.ConfigureOnPlacement`，按流放后坐标
无边界检查索引 `Dungeon.data` → `IndexOutOfRangeException`、`Regenerate` 中止、客机永不 ready。
新增 `src/EtgMultiplayerNativeEnemyPlacement.cs` 在原生配置期间退回 `NativeEnemyQuarantine.ExileOffset`。
离线 `tests/test_native_enemy_placement.ps1` 13/0、5 变异全拒；原生 seed `861003981` 双端 3 层：
修前客机 floor 2 超时，修后 `PASS`、客机 `QUARANTINE-PLACEMENT … count=1 ok`、三层 layout 两端一致。
未覆盖：其他 `IPlaceConfigurable` 仍见流放坐标（无已知崩溃）；主机墙拟态在客机上的假墙表现未取证。

**#330**（PR #380 → main `e8b503e5`）：客机先接受 gen 2 描述符时首层 begin 永远被丢弃、
`etgm-lobby-load` 留到整局结束。`AcceptFloorDescriptor` 在同会话 generation > 1 且屏障未放行时释放本端锁，
写 `LOBBY GAMEPLAY_BEGIN client … via=descriptor`。离线 `test_first_floor_seat_lifecycle` 196/0（新增 3 项，
去掉产品改动后 2 项 FAIL）；顺带修复该 runner 自 #327/#111 起在 main 上的编译失败（抽取缺口）。
原生 Gunon Past 夹具 `NATIVE_OBSERVED_REVIEW_REQUIRED`，但本次 begin 先于描述符 591 ms 到达，
**竞争路径未在原生复现**，只证明无回归。

清理：#343 原生两窗/候选/离线目录与修前 worktree 共回收 330,065,671 B；#330 原生窗 93,867,656 B → 0。
`local/issue12/seat-standalone-*.json` 5 份测试回执（89,389 B）为工具生成的 JSON，`prune_local.ps1`
不收此类文件，按轻量结果保留。

## 2026-10-27：#111 罪犯过去 BossFinalConvict 已收口（分支 `feature/boss-convict-111`）

#111 在真实过去场景 `fs_convict` 以候选 `6A72E851…` 取得双端 `NATIVE_OBSERVED_REVIEW_REQUIRED`：
`transportPassed=True`，两端 N1–N5 有实测行。A 端 `bodyClips=[idle,intro,…,die]`、
`deathFrames=120`、增援 `rappel×8`、`carClips=[idle,open,close]`、`exhaust=2/2`、
`headlightAlpha=0.21`、`carDriveDelta=30.0`、`freeze/timeTube/credits/creditsScrolled/
timeTubeFinished/victorySettlement/timeRestored` 全真、`blockedWrites=0`；
B 端 `deathShows=1 completions=1 bodyClips=[die]`、同一组结局读数（唯 `timeTubeFinished=False`）、
`endingReplays=1 endingCompleted=0 blockedWrites=3 localPastFlag=False`（客机零持久写）。

**三处产品修复（不是夹具缺陷）**：
1. 客机死亡表现重放：`BossFinalConvictDeathController` 不设 `ManualDeathHandling`，
   必须显式认领并重放原生 `HandleBossKilled` 结局；复制体死亡剪辑名是 `die`。
2. Past 场景自带 `"past"` 输入锁让 `NativeFloorReady` 恒假 → 主机从不发布 gen authority
   （`GEN-DIAG … closed=timeout layout=00000000`）；改为只读判定，修复后 `closed=ready layout=99E50…`。
3. 客机复制体在原生 `ObjectVisibilityManager.ChangeToVisibility` 上 NRE，掐断整条原生开场协程
   （runner 判 `RUNTIME_EXCEPTION B`）；加 client-scoped owner 前缀后零 NRE。

离线门：`test_convict_death_replay.ps1` PASS 41、`test_guide_death_replay.ps1` 回归 PASS 56、
`check-fixture-conformance.ps1` 9 夹具全 PASS（`COMPILE_SOURCE_SET=136`）；
两条 `new-gates` 断言在 main `75bc6717` 上同样红（gunon 的 wrapper/驱动），非本轮引入。

验收边界：B 端 N2 增援无客机侧证据（复制体无 PlayMaker FSM，本就不该跑）；
B 端 `timeTubeFinished=False`（credits 由团队结算接管，`settlement=1`）；夹具血量上限 100，
不等于正常难度。音频转 #334。用户已要求**暂停 Goal**，恢复后从 #332 下一张票继续。
详见 [issue111 记录](issue111-convict-past-20261027.md)。

## 2026-10-27（历史）：#110 猎人过去 Dr. Wolf 已收口合并

#110 在真实 `fs_guide` Past 场景以候选 `1904EBE7B4E69E2C431A7D9AE2E90162F39A6F55939C5437005E559055DE4F72`
取得双端 `NATIVE_OBSERVED_REVIEW_REQUIRED`、`error=-`，两份 `projectile-instance.json` 均落盘。
A 端 `die` 226 帧、`childAnimatorOff=226`、`buffClip=True`、`buffed=1296`/`unbuffed=4236`/`wolfBuff=1522`；
B 端 `die` 460 帧、`childAnimatorOff=460`、`endingCompleted=1`、`blockedWrites=3`、未写本地 Past 旗标。
双端 `victorySettlement=True`、`timeTubeFinished=True`、`timeRestored=True`、`dogWarped=True`。

三处**产品**修复：客机 `HandleDogGoingNuts` 在无本地同伴时不再解引用 `m_dog`（原为 NRE）；
`RestoreGuideEnding`/`ObserveGuideEnding` 先读 `GameManager.HasInstance`（原为 OnDestroy 期新建
`_GameManager(temp)` 致 SteamAPI 二次初始化）；`BossNativePresentationDriver` 增加 Unity 自有等待
谓词（原把 credits 子协程误判 Stalled）。提交 `bf4d217c`，PR #358 → `0abd683b`；本地 HEAD 与
`origin/main` 一致。独立核验：C1/C2/C3/C5/C7 confirmed，C4 路径 confirmed、Steam 二次初始化的
静态依据 unverified（但 `guide1` 原生打出该错误、修复后计数为 0），C6 静态不可核验，无 refuted。
清理：build 463 MB → 6 MB（回收 467,019,848 B 目录 + 2,148,079 B 过期 preflight 日志 +
6,966,531 B 本轮临时日志）；`local/` 为 `prune_local.ps1` schema 2（`reviewCount=0`，
`-Before` 只盘点不授权），列为 BLOCKED。详见
[取证记录](issue110-hunter-past-death-20261027.md)。音频转 #334。

## 2026-10-27：Boss 音频统一归 #334

用户明确：所有 Boss 表现票先不处理音频，音频统一由 #334 后续处理；若只剩音频未达标，
该 Boss 票可以先关闭，后续票同样适用。关闭回执须列明音频转 #334，不得声称音频已通过。
非音频产品验收标准不变。当前 #82 按此口径继续收口，尚未提交/合并/关闭。

## 2026-10-26：#92 High Dragun 已收口合并，八张 Boss 表现票完成

#92 在真实五层 `DraGunRoom01` 以候选 `BD4ECD7E…` 取得 `NATIVE_OBSERVED_REVIEW_REQUIRED`：
`transportPassed=True` / `presentationPassed=True` / `runnerError=None`，两端 N1–N5 全实测
（A `fields=29 concrete=29`、B `fields=17 concrete=17`，`phaseAbsent=0 inputMissing=0`）。
A 端 `intro 11759→16801`、`nearDeathFrames=258`、`deathClip=die`、`hp 3817.8→0.0`、
`ambientRestoredDelta=0.106`；B 端 `clientBodyOnFrames=347`（主机 346）、
`clientCrackMax=48353.97`（原生终值 50000）、`clientDeathSeen=1`、`clientRetired=1`。
死亡桥同 id 跨端：`A published id=1467120551` → `B kind=7 replayed id=1467120551`。
**零 src 改动**：13 处缺陷全在夹具/包装/gate，其中楼层映射、Boss 卡 controller 选择、
`-` 占位符当真 guid、以及客机经 `0xAD` 镜像件绘制身体这四处影响面超出本票。
提交 `9222a253`，PR #344 → `a408dd36`；本地 HEAD 与 `origin/main` 已核对一致。
清理：退役七个已结束整窗，回收 6,875,082,061 B。详见
[取证记录](issue92-dragun-native-20261026.md)。
新建 **#343**：客机换层 `Dungeon.PlaceWallMimics` 生成期崩溃（生成期缺陷，优先于表现类）。
**性能不给结论**：本轮未做同机使用隔离。

## 2026-10-26（历史）：#88 Treadnaught 已收口合并

#88 在真实三层 `TankTreaderRoom` 以候选 `FBF2103C…` 取得 `NATIVE_OBSERVED_REVIEW_REQUIRED`：
transport/presentation 双真，两端 N1–N5 全实测。A 端死亡三段与控制器配置逐项相等
（`spawns=25/6/10 launcherCalls=1`，另排除 1 次矩形外同 prefab 生成），舱盖 `popFrame=14264`；
B 端 `deathShow=1`、`replica=seen=1 retired=1`。六轮窗口（t1–t6）共暴露 **8 处缺陷，
全部在夹具/包装/gate，零 src 改动**。离线门 static 75 / compile PASS / self-check 49 全绿。
提交 `72a5ac4c`，PR #339 → `80ab6346` 已在 `main`（本地 HEAD 与 origin/main 一致）。
p95 A 12.90 ms / B 14.06 ms（12 s 死亡窗，锚点为本端真实事件）。
边界：受控 Boss 房、血量上限 100，不等于正常难度；无 GPU/跨机/Steam 终验；
客机排气与舱盖弹飞仍按 #318 追踪。
详见 [取证记录](issue88-treadnaught-native-20261026.md)。

## 2026-10-26（历史）：#80 Gatling Gull 已收口合并

#80 在真实一层 Boss 房（seed 892756900 → `GatlingGullRoom02`）以候选 `30B35F8C…` 取得
`NATIVE_OBSERVED_REVIEW_REQUIRED`：两端 `transportPassed/presentationPassed=True`，
A `phases=0..14`、B `replicaTable=1 hit=1 fields=15`，两端 `crowMax=100`，N1
`shadowEnabled=1 gunActive=1`，双进程 disposed；p95 13.7–16.6 ms（战斗/退场两窗）。
提交 `924072de`，PR #337 → `4e7a6335` 已在 `main`。19 处缺陷里只有两处动产品，且都是只读
访问面（`SnapshotGullOutroCrowForActor`、`SnapshotBossIntroGun(int id)`），其余是夹具/包装/gate
量具缺陷——含 `analyze_probe_experience.ps1` 在泄漏的 `Set-StrictMode 2.0` 下抛错（跨票共享）
和 GB2312 控制台把 `git show` 解成乱码导致的 gate 假 DIFF。边界：受控 Boss 房不等于自然路线
（五个房型只跑了一个），音频只到 L2/L3，无 GPU/跨机/Steam 终验。
详见 [取证记录](issue80-gull-native-20261026.md)。

## 2026-10-26（历史）：#114/#77/#78 已合并，#79 Trigger Twins 双端收口

#79 在候选 `C13B827F…D849C` 上以 `twins-pair` + `twins-shades-enraged`（t40）和
`twins-smiley-enraged`（t38）三个 variant 各取得 A/B receipt 与 analyzer `failures=0`，
双进程 disposed、性能切片已按 case 窗口切分。产品侧本轮修掉三处真实缺陷：
0xD0 漏登记 `IsWorldPayload`、Boss 副本本地动画器覆盖线上入场、客机狂暴 VFX 无通道
（新增 0xD0 `MsgBossActorVisual`，revision 141）。边界：受控 arena 不等于自然路线，
音频无 L4，无 GPU/跨机/Steam 终验。详见 [取证记录](issue79-twins-native-20261026.md)。

## 2026-10-26（历史）：#114/#77 已合并，#78 双端验证完成

PR #331 合并提交为 `3ee856c2`，远端/本地 main 已核对；#114/#77 均 closed。
#78 复用 #77 通用死亡接管，修复了 actor 销毁会取消通用回收协程的问题。o15 双端六维通过，
B 具体 token `Active=1`、disposedDelta=1、mismatch=0，死亡窗 A/B p95 为 20.23/20.08 ms。
音频只声明 L2/L3，L4 未覆盖；受控 arena 不等于 Abbey 自然路线。详见
[#332 当前接续](GOAL-332-boss-presentation-closure-20261026.md)。


## 2026-10-24：#314 一窗点名客机长帧时间，分配字节仍未点名

- 用户同意按 prox40b 同夹具开 heavy/gapRing。一窗 `build/lane-314/native-314-gap-20261024-0253`，包装 exit 0，`result.json` PASS，两端楼层回执 PASS。未改产品，未部署正式插件。候选 `3A77179C…97A0`。
- 客机保留的 20 条 ALLOC-SPIKE 里 19 条第一名是 `RealPlayProbe.LateUpdate`（239–280 ms）。接着对相位表和 `changing health` 日志：这 250 ms 是楼层夹具把血写成 1000 时重铺约 1000 个心形控件。客机被打回 `3|3` 34 次，主机只有 3 次。产品插件帧只有 1–16 ms。正式局没有这 1000 血。
- 2026-10-24 实测 `ETGM_FIXTURE_HEALTH=100` + `ONESHOT=1`：没有 200 ms 级 `health` 分段。游戏把血打回 3 后不再补，主机机器人倒地，包装 exit 1。进游戏后客机超过 200 ms 的帧是 0。
- 同日改探针 `ETGM_FIXTURE_HEALTH_NO_REFILL=1` 后再测：上限保持 100，掉血不补回。包装 exit 0。客机进游戏后超过 100 ms 的帧是 0，`health` 段最大 0.2 ms。游戏仍会写 `3|3`，夹具再把池子设回 100。
- 该 250 ms 记为测试夹具干扰，不是正式角色血量。共享夹具入口改为只允许上限 100、掉血不补；`ETGM_FIXTURE_HEALTH` 不能再选 1000。#23 / #314 保持 open。
- 详情见 [本窗记录](issue314-gap-window-20261024.md)。

## 2026-10-22 21:03：外部采样已实测，命令行参数重建是具体测试探针热点

- 用户最新要求“你这边测测看？”；本轮实际尝试 #289，不改产品/现有测试源码、不正式部署。
  WPR 返回 `0xc5585011`、前后未录制，未提权/安装 WPT；便携解包 Very Sleepy 0.91 成功附加。
- 首轮两层观察 native PASS 但采样器进程路径绑定错误，Boss 外部栈漏采，失败保留；
  修正为 runner 的 PID/启动时刻后补一次现有直达 Boss，原生两轮串行、有效外部采样一段。
- 客机 Boss 入场 15s / 7,487 样本；**57.0838% 栈权重包含 `mono_runtime_get_main_args`**，
  原生函数范围已用本机导出表/x64 unwind 表核验。探针 `Arg()` 每次重建命令行；
  三个 inactive FullRun observer 仍逐帧调用，另有 PlayerController.Update 前缀。
- 新建 [#293 测试侧参数热点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/293)，
  只验证参数缓存等价性和同候选短窗，未实施。**不把抽样权重当真实分配、CPU 独占或玩家卡顿总根因**。
- #289 保持 open（逐长帧线程等待/精确托管调用者未覆盖），#290/#291 未执行；
  0.138.3 正式插件和关键 Slot 文件未变，首轮 Analytics 目录有变化，不称隔离通过。
- 输出 `build/289-external-20261022-2024/` 约 426.6MB，清理被策略拒绝，BLOCKED/删除 0B，不换方式。
  详情及可复算输入见 [外部实测记录](issue289-external-probe-20261022.md)；旧失败和他人 WIP 保留。

## 2026-10-22：外部卡顿取证三票已立（仅建票，未执行）

- 用户要求为外部诊断工具建 Issue；本轮未安装、未注入、未构建、未启动游戏、未修改产品/测试代码。
- [#289 WPR/WPA 原生 CPU 与线程等待](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/289)：
  优先补实际长帧的原生时间线与可复算 CSV；AMD uProf / Very Sleepy 仅作备选，不要求全套安装。
- [#290 Simple Mono Profiler 托管热点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/290)：
  比较 Boss 前/存活/死后的方法与协程；堆差估算不当真实分配量，instrumentation 耗时不当正常性能。
- [#291 旧 Mono 真实分配事件与调用栈](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/291)：
  原生分配回调 / Frida 适配须先过已知分配正控，尚未证明实机可用，不用完善整个 profiler 阻塞弹幕主线。
- 三票均 open、未派单，绑定“全部玩家可见同步终验（持续）”里程碑及“证据与范围”标签；正文逐字回读核验。
  立票检查点 `73235e850e40094a3f59abff36640ba24dc0b968`，不是测试候选冻结；执行前重新 fetch 核源码/候选。
- #272/#278 已于本日 limited close，根因仍未建立；不重开、不改旧失败/未覆盖，关联 #23/#242/#288。
  本批建票不恢复 #288 的原生执行，不代表已定位/已修复；后续按现有文件所有权与原生单票规则排期。
- 本轮测试临时产物 0B -> 0B，无清理删除；他人未提交/未跟踪文件保留。Issue 已在 Gitea 回读，文档同步另核提交身份。

## 2026-10-20（Q 轮，#238 5 层实机推进观察）：当前候选首次 5/5 层 PASS；客机长帧落在探针侧、未复现三连；#238 保持 open

- 用户直接要求"跑一次 5 层实机测试"。冻结 Q1（`build/floors5-freeze-q1-20261020-0050`，json `C74915A6…`）后用当前源绑定候选 `9D2FA938…` 跑 `tests/test_floor_progression_native.ps1 -Floors 5 -Seconds 180`，一次、未重试、未改产品/夹具。
- **结果 5/5 层 PASS**：`build/238-floors5-q1-20261020-0052`，case `NATIVE_OBSERVED_REVIEW_REQUIRED`、`native/result.json PASS`、`floorProgression=true/floors=5/seconds=180`、双端 `done.txt=PASS real play`、两端 floor-progression.tsv 各 5 行全 `passed=True`、逐层 fingerprint 与 dungeonSha 双端一致、departures 每端 4 条全 elevator、runner 无 REJECTED/TIMEOUT/STALLED、残留 EtG=0；墙钟 925.8s（预算 1080s）。
- 对照：旧候选 clean5b（0459FEF7，同 seed/参数）floor1 就 `Combat room did not clear Castle_Whirlydoos`；本次同场景通过并跑完 5 层。clean12b（旧时代 5/5 PASS）五个 fingerprint 与本次逐层相同，enter/总墙钟同量级（918s vs 926s）。
- 性能观察（非验收）：游戏层长帧以整堆 GC 同帧为主（GC 间隔 p50 A 0.67–0.96s / B 0.91–1.32s，pause p50 A 137–161ms / B 146–180ms）。客机非 GC >250ms 共 58 帧（f1–f4=10/14/12/22，A 仅 1），独立复核归因为**测试探针 LateUpdate**（12/12 对上的 ALLOC-SPIKE top=`RealPlayProbe.LateUpdate` 222–391ms；pluginFrame p50 17.1ms；相机 render 0.1–0.5ms），且 52/58 在 2s 内紧接 GC（heap 增长 p50 34.6MB）⇒ 是 probe 分配→GC 的前置帧，不是产品/渲染开销；同样形态在旧 clean12b 上更多（B 78 / A 4），不能判客机产品回归。
- **三连**：双端每层严格三连=0，无 chain 行、无 6–7s 周期；clean5b 的 17 个严格三连簇未被复现。**#238 保持 open**（live 三连仍只有旧 pre-M 本地双开的 REPRODUCED 记录）。
- 边界：观察跑测，不是验收基线；探针开销若要细分需 `-etgm-teammate-capture off` 或 `ETGM_PROBE_CHUNKS=1`（本 run 未开）。详情见 [Q 轮记录](GOAL_TICKET_ROUND_20261020Q-floors5.md)。

## 2026-10-20（P 轮，#238 live-like 受控夹具）：2 链锤错峰 + 客机移动跑通且不复现三连；旧候选同夹具也不复现；#238 保持 open

- 夹具：新 instance `chaingunner-chain-spin-live`——2 只真实 GunNut_Chain 错峰 2.2s、各 10 次真实 GunNutSpin1（20 攻/90s），客机攻击窗内沿 native 输入通路移动、主机静止对照；host 瞄准用产品自身的 `Peer.netPos` 经 `AIBulletBank.FixedPlayerPosition` 注入（人工喂 aim，已记边界）。旧单敌用例与证据格式不变。
- 入口/护栏：新 live wrapper + 新 options（172 checks）、旧 options（129）全绿；新 `tests/verify_chaingunner_live_evidence.py` 可在不启动游戏时校验硬门禁与 driver/probe 反射成员；analyzer 增 live 规则而 run4 输出逐字节不变（golden diff）。
- 结果（detector BC0981C0，同版本）：主臂 `build/238-live-p3-main-20261020-0032` **PASS + NOT_REPRODUCED**（20 攻、A rootsSeen=20、280 worldId、B received=created=280、unbound=0、rootsSeen=0；attack >150/>250=0，无 >100ms 非 GC 帧）；旧候选 0459FEF7 的 legacy 臂 `build/238-live-p5-legacy-20261020-0042` **PASS + NOT_REPRODUCED**（max≈105ms）。而 clean5b 历史（180s 本地双开整层推进）是 REPRODUCED（strict=17、周期 6.63s、host=0）。
- 判定：**live-like 90s 夹具不是 #238 三连的充分复现条件**，换旧候选也不复现；本轮不做产品修复、不宣称修复，攻击期卡顿仍为"未通过/未定位"，**#238 保持 open**。客机运动跟随只覆盖"攻击窗内移动 + 主机静止"的部分场景。
- 诚实记录：本轮共 5 次原生启动、2 次有效；3 次是 harness 缺陷（uncovered null 判定、driver 反射名笔误、cross-table 20000 容量溢出），均已定位到行并修复，且每次都补了离线护栏后才进 native。
- 身份：P5 冻结 `6092E73A…`（10 输入全 match）、产品主候选 `9D2FA938…` 与 legacy `0459FEF7…`（派生 manifest `38DC108F…`）；产品源码改动 0。
- 详情见 [P 轮记录](GOAL_TICKET_ROUND_20261020P-livelike.md)。

## 2026-10-19（O 轮，#23/#238 周期性整堆 GC 基线归因）：引擎/环境基线，非夹具专属、非产品窄修点；#238 保持 open

- 目标：查清 N 轮 run4 双端基线里约每 2.4–2.5s 一次、100–135ms 的整堆 GC 单帧（`maxGeneration=0`、tail 空闲段同样发生）来源，区分夹具/观测器/测试入口开销 vs 游戏/产品基线；不改产品、离线优先，最多 2 次短原生对照，实际只用 1 次（O1 诊断跑）。
- 证据链：① run4 帧表：GC 间隔 p50 2.467/2.316s、pause p50 116.7/113.8ms，fixture spawn 前已有同节奏 GC（A 30.71/32.71/34.57s）、攻击窗与 tail 空闲同节拍、pluginFrame 同帧 p50≈1ms；② 历史 40 个 run 的产品自有 ALLOC-ATTR：mod（插件 Update）份额 p50 2.62–4.23%、p90 8.95–20.13%，GC 频率与总分配 r=0.686–0.823、与 mod 份额 r=−0.114；foyer 低活动负对照 4MB/s → GC 20–25s/54–64ms；③ 测试入口静态上界典型 0.3–0.8MB/s、最坏 <1.3MB/s，不可能解释 27–29MB/s；④ O1 诊断跑（freeze-o1，`ETGM_ALLOC_INTERVAL=2`，保留 player.log）：total A 27.66/B 30.47MB/s、mod A 0.95(3.44%)/B 0.70(2.30%)、other 26.71/29.77，相位 pre/attacks/tail 几乎不变；ALLOC-SPIKE 首次落盘，游戏期 GC 尖峰 wallMs 113–131ms、engineMs p50 5.0ms，暂停可落任意相位。
- 判定：周期整堆 GC 是**引擎/游戏环境基线**，与 #238 夹具/observer/probe 无因果，产品插件 Update 仅 2.3–3.4%，不是产品可窄修点；不做 T7 产品修复，#238 四项验收结论不变、保持 open（live 三连与客机运动跟随/甩链动画仍未覆盖）。
- 环境口径（供 #23 弹幕性能票复用）：本机 ETG/Mono Boehm 非分代整堆；轻场景约 10MB/s→20–25s/55–65ms，重场景 27–31MB/s→2.1–2.5s/110–135ms；性能测量必须把 GC 帧单列，不把环境 GC 当弹幕/网络回归，也不用降弹丸/特效“消除”。
- 身份：freeze-o1 `A40C5440…`（9 输入全 match、product `9D2FA938…` 不变、HEAD=origin/main=`ee63e79`）；O1 run `build/238-chaingunner-baseline-o1-20261019-2323`，wrapper `NATIVE_OBSERVED_REVIEW_REQUIRED`、A/B 26/26、attacks 10/10、unbound=0、residual EtG=0；产品源码改动 0。
- 清理：O1 run 85MB→**16MB**（保留 logs 7MB/d-analysis/analysis/case-result/evidence 帧表与 realplay，删除 native 游戏副本 62MB、formal-save-backup 16MB），freeze-o1 1MB 与 run4 12MB 保留；local/ 轻量文本保留。细节见 [O 轮记录](GOAL_TICKET_ROUND_20261019O-gc-baseline.md)。

## 2026-10-19（N 轮，#238 单敌甩链锤夹具与双端原生基线）：夹具交付并 PASS，攻击期卡顿未复现三连、无产品定位，#238 保持 open

- 交付单敌真实攻击夹具（`tests/RealPlayChainGunnerInstance.cs` + `tests/projectile-instances/chaingunner-chain-spin.json` + `tests/test_chaingunner_chain_spin_native.ps1` + `tests/analyze_chaingunner_frames.py`）：运行时按 EnemyDatabase 配置 selector 发现 `GunNut_Chain`，同一 `AICharacter`/`AIBulletBank`/真实 `AttackBehavior` 的 ShootPoint 上由 prefab 自己的 `GunNutSpin1` selector 驱动，10 次完整攻击、90s、fixture_health=20、固定 arena，不改伤害/碰撞/权限。
- 冻结 v4 + run4 `build/238-chaingunner-baseline-v4-20261019-2251`：wrapper 成功状态 `NATIVE_OBSERVED_REVIEW_REQUIRED`、native runner PASS、双端 26/26、attacks 10/10；A 140 个非零 worldId（每攻 9 spin+5 bolas）、B received=created=140、unbound=0；20 次跨表 join 全匹配（overTolerance=0）。v1→run1（fixture 两处驱动缺陷）、v2→run2（wrapper `$type` 计数）、v3→run3（wrapper `$attacks` 遮蔽）三次 FAIL_NATIVE 均归因夹具/wrapper，不是产品失败；全部原始证据保留。
- 性能事实（**不充当验收通过**）：攻击窗 >250ms=0、>150ms=0，无“450+250+250 三连”；但双端存在周期性整堆 GC 单帧约 100–135ms（约 2.4–2.5s 一次，tail 空闲段同样发生，`maxGeneration=0`），非甩链攻击专属。C 只读判据：no-localization（C1 无 CREATE 型、C2 方向是长帧→预算推迟、C3 GC-FULL、C4/C6 闭合），本轮不发生 T7 产品修复。
- #238 四项验收：位置/同步层通过（仅攻击起点 anchor，worstDistance≈4.26e-06；静止夹具未覆盖运动跟随）；甩链肢体动画未覆盖归 #159；攻击期卡顿未通过/未定位；弹丸来源通过；独立小测试通过。**#238 保持 open**；“三连未再出现”只限本夹具 4 次双端跑测，“零 >100ms 帧”未达成（whole-run A50/B51、攻击窗 A13/B10）。
- 产品源码改动 0（src/ 空，HEAD=origin/main=`3e11d87`）。清理：run 副本 351MB→46MB、compile/options/freeze 中间目录与预览约 0.2GB，本轮合计约 0.58GB；旧 local/ 2.6GB 未动。
- 细节见 [N 轮记录](GOAL_TICKET_ROUND_20261019N-chain-gunner.md)；#23 记 N 轮完成，接回弹幕专项主线；#159 未派未改。

## 2026-10-19（#23 记录仪子任务收口）：记录仪修复已接受，HP20 单轮定位观察完成，总体性能未验收

- 记录仪修复已接受：未入选帧不再构造诊断摘要（`AllocRecorderFrameBegin` 先判定后生成）；
  相机条目进入新帧时清零另外两个端点（`AllocRecorderPlan.CameraTouch`，含实际更新序列离线回归 41/41）；
  每帧 `gc0`/`heapDelta` 与 `wallMs`/`cpuMs` 统一在帧首边界采样。候选
  `build/EtgMultiplayerMod.dll` SHA256 `1F7F8E4CE62BB9CCA7EFADE49C82FC0EE7345D45FC92BDD99099512231A1CDDB`。
- 六轮固定弹幕 A/B（enemy-ring，双端记录仪候选对比，非“仅改客机”）已接受为记录仪自身开销的可测结果：
  回收帧与 >100 ms 帧数各降约一半，**收益是次数减少，不是每次减半**；p50/p90/p99/used 未分辨。
  未重跑。
- HP20 单轮定位观察：9 条 >150 ms 长帧（TSV 口径：回收 6、无回收 3），无回收三条全在开局 10.4 s 内；
  记录仪 20 条样本中 18 条 `gc0=1`、2 条 `gc0=0`——两套采样边界不同，不按近似时间合并。
  保留目录无全量 `frame-times.tsv`，全量分位数与帧/回收计数均为跑测方报告值。
- 仍未结案且**不升级为后续前置条件**：旧 671 ms 未归因；1000 心形控件对占用的贡献未测。
- 细节见 [L 轮记录](GOAL_TICKET_ROUND_20261019L-flight-recorder-gap-gc.md)；#23 保持 open，接回弹幕专项主线。


## 2026-10-18（T2 轮，用户中途暂停）：夹具血量结构性修复；#52 两轴退回修正

- 结构性夹具血量修复已落地并提交 `754fa90703e9b5858f5f4932e9c51dfc89705334`：Awake 只捕获
  (`tests/RealPlayProbe.cs:107`)、LateUpdate 逐帧无条件 apply (:214，不用 instancePhase 门禁)、
  Finish 统一还原 (:644)、唯一抬高入口 `RequestFixtureHealth()` (`tests/RealPlayProjectileInstance.cs:1397`)，
  26 处驱动的裸抬血全部改走该入口。独立复核（只读 + 隔离 worktree 编译 CSC_EXIT=0）确认
  「先捕获后抬高」是构造性事实、未转换的玩家抬血点 = 0。
- 同提交修掉 #52 两条确认缺陷：波簇间隔阈值 80→20；第一波期望中心改用 `waves[0].aimAtFire`
  （不再自比自），包装脚本补 NaN 守卫。
- **#52 两轴原生跑测均 FAIL_NATIVE**（冻结身份同上；Motion 45s/4 组、Performance 45s/4组×3样本）：
  失败全部落在 large 样本——瞄准只推动 7.47°，未达原版 30° 条件重瞄阈值，第二波中心与第一波相同。
  判定：**退回修正（第 1 次，票保持 open）**，票面评论 5004；失败点是夹具缺陷，产品是否重瞄本轮无证据。
- #57 / #59 两轴**未跑**（用户暂停）；准入与命令已核准，见
  [T2 轮交接](GOAL_TICKET_ROUND_20261018T2-settlement.md)。
- 需用新夹具行为重审的已通过票见交接文档第四节（A/B/C 三类）。
- 清理：删 `build/off52c`(编译临时副本 2,297,404B→0) 与 `build/t9-blue-shotgun-options-20261018T1522`(224B→0)；
  保留 `build/issue52-motion-20261018T1535`(56M) 与 `build/issue52-perf-20261018T1535`(59M) 作为票面证据指针，
  保留 `build/native49o`/`build/native49p`。`local/ttmp/` 本轮产物为 .json/.md/.py 原始回执（实测 27MB / 23 项，含 t5raw 原始 JSON；prune_local 执行只接受 .exe/.log/.cs，见 tools/prune_local.ps1:158），
  prune_local schema-3 执行只接受 `.exe`/`.log`/工具生成 `.cs`，**BLOCKED**：未清理，残留清单与用途见交接文档。

## 2026-10-18：21张卡住票的源码决策

本轮按用户要求只作决策，实时盘点215张open及21张“卡住了”，逐票结论见
[源码决策记录](issue-decisions-20261018.md)。该记录替代相同事项的“等待业务决定”，
不是产品改动、跑测通过或自动关票；原标签/失败/负责人和在途W1-W7所有权保持。
21/21已回写并逐字回读，评论4951至4971；源稿、身份和回执均在同批决策记录中。

关键结果：#38普通362号枪被误判为协同来源；#39普通230号枪的同Volley两模块
原本就是inverted=0/1，mirror=0不代表没有成对弹。本轮直接解析当前原版资源确认，
不再要求用户批准协同载体、降为单相或提供特殊存档。#30允许复用#31原版根及真实bank
作直接构造专项；#33接续已有WIP，#34复用已交付夹具；#61脚本寿命与碰撞终止分流；
#62完整80碎屑仍属范围，缺1发不得豁免，现有计数尚不能定为网络丢包。

#7新身份可入真正空席，采用角色原生起始装备/个人资源、主机模式，不复制队友库存；
#12后续目标保留原生Ark合法路线，由主机决定全队目的地，真正结束才结算，
本轮不改旧实现/验收记录，不让过去全流程阻断普通换层或#23。
其余12票按既有具名增量、六域定稿与分拓扑证据继续，不以整组未闭合阻止基础工作。
#12/#236的换层冻结仍需真实主线程栈，Steam/异地样本不能由源码补齐。
只在指定修正实际交付并新冻结后进入下一验证轮，不清零旧失败、不盲重跑。
本轮未编译/原生/部署，测试临时产物0B到0B；#17继续暂缓，未干预其他会话合并。

## 2026-10-17：枪械21票明细与夹具交付

用户要求的#215至#235文件级方案已逐票追加并回读21/21，包含改动文件、具体动作、验证入口、
结果处置与执行顺序；见[本批索引](gun-sync-fixtures-20261017/index.md)和
[夹具入口](gun-sync-fixtures-20261017/README.md)。只交付测试/文档，不改产品或原关闭条件，不接管在途W1-W7主线。

独立完整自检1848项、1378次准入，夹具/预加载器C#5编译均exit0，PS7 AST 4/4通过；
原生样本0，41个case不是41项原生通过。4个重连相关case只完成状态准备/交接，自动重连恢复仍未完成。
完整身份、首轮失败、最终验证及未覆盖见[交付回执](gun-sync-fixtures-20261017/delivery.json)。
两轮编译副本清理437326字节；两份重复catalog退役被策略拒绝，698516字节残留记BLOCKED，未绕过。
本轮未提交/推送，核对HEAD=origin/main为`6ba986dfe35b488df3b51a998d16c5db45d95b04`；他人WIP保留，#17继续暂缓。

## 2026-10-17：29票恢复明细已发布，#34夹具先行

用户要求逐票写明恢复方案，再给正在修复Issues的agent一份执行提示词；随后要求先写一份所需测试夹具。
本轮29票为#4–#15、#23、#25、#30、#33、#34、#37–#48，已逐票发表评论并逐字回读29/29，
原标签/state/失败记录未改。见[方案索引](issue-resumption-index-20261017.md)、
[发布回执](issue-resumption-publication-20261017.json)和[完整交接提示词](issue-resumption-agent-prompt-20261017.md)。
方案评论不是跑测结果；用户把提示词交给现有agent后才按各票前置复工，不由旧暂停/伞票模板一概阻止具名增量。

本会话另补#34 `chancebulon-ring` 独立夹具，复用#35原版20ring+1mouth构造，未改产品。
独立核验已完成：ring 35/0、mouth 7/0，完整49单元/18引用C#5编译exit 0（2条既有警告）。
清理可再生产物2502478 -> 0字节；没有本轮原生/同时间几何/性能通过，仍不可关票。
具体身份、核验和未覆盖见[#34夹具交付](issue34-ring-fixture-20261017.md)。
交付提交`23a38481dc8cdba0e54bc6af3880309a7c5330ea`已同步；#4总回执4039及#34交付4037已回读。
main既有#33 WIP和无关未跟踪文件保留，未干预另一会话的#53–#56等在途工作；#17继续暂缓。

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

- 当前用户规则：每张票/每次重测均新开独立 zcode；完成并结算后立即释放、关闭、核对退出。不复用实例，不设主控审计轮，不新增关闭条件，结果按 Gitea 跑测贴纸机械跟进。
- **并发按验证类型分档（用户最新修订）**：原生双端、真起游戏或 Native 模式同一时间硬上限1，绝不并发；纯离线入口可以同时开多个全新zcode，每个绑定独立票号/用例、全新独立build子目录，互不覆盖、各写各的Gitea票面。一票一轮不是所有终端总数上限1；离线结果仍不得冒充原生通过。
- **#32 还欠实现→入口已接通，只欠原生跑测**：原版普通 `BulletKingCrazySpin1` 配置选择器、`default_novfx` 真实弹体，29×6发（每6逻辑帧、37度）及末64发速度8，单组238；另有8组重叠Performance，不替换Hard分支、不删弹/特效/伤害/碰撞。新增 `tests/test_bulletking_crazy_spin_native.ps1`，本轮完整夹具开发编译exit0、PS解析0；只编译未跑原生。编译临时生成物957501B→0B，保留 `build/issue32-implcompile-20261016/compile.ps1` 与 `compile.log`，无本票通过结论。已提交 `3d139fdc3f872ef4be9a8a0d7d96431b8b9ec890` 并冻结 DLL `426B4A5855CDD09151AA4B4392AA70C627C8AABBB492781DDBB08A1501CEE1BB`；[首轮备单](issue32-round1-task-20261016.md)尚未派发。只读原生输入 `etgm-native-candidate-3d139fdc-20261016-172724` 为1764文件35072040B，无local/.codegraph复制，身份见 `build/issue32-freeze-20261016/identity.json`。#30实机位和#31备单身份不动。
- #24/#26/#27/#28/#29 均由跑测方直接「通过」并关闭。完整身份、回执指针、未覆盖见 [批次01](batch-specialists-20261016-01.md)，评论1848/1845/1861/1865/1875。只结这五张专项，不宣布 #23 整体通过。
- #29 `task_5a26698fa676 / ctx_a9db8e32d8e5` 已 succeeded/completed/settled，release=`released/closed_agent_terminal`；终端 `term_ceb5479b-54eb-4027-a33f-5f881d3372c3` 已核 `exited`。此前 #26/#27/#28 本轮终端也已关闭，不复用。
- #29 旧候选一从未执行；已退役9份复制输入408992B，目录412941B→3949B原身份记录（另保留轻量退役回执），见 `build/issue29-prepared-v1-inputs-20261016-153600/retirement.json`。实际通过的是候选二，不把旧备单补记通过；未动 `local/`。
- **#30 第一轮退回修正**：[跑测方回执1882](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/30#issuecomment-1882)。原版源码核验通过；两条原生命令均在实际选择器查找失败，未取得发射/轨迹/性能样本，不关闭本票。原被测源码 `98fb2d44075d96adc07d0202b50e9aa9d6407a63`、DLL `2046CE2697BB34322C56EE2B7A3E33C1451BB50319319257E02BCD89ABC7982E`，不改原身份或回执。
- 原跑测 `task_e8860992e4ea / ctx_c3b5ecede1c3` 已 completed/succeeded/settled，release=`retained/user_takeover` 后按用户授权关闭 `term_2cb325df-0381-4e79-b64d-a91106f5d55c`，已核 `exited`，不复用。
- **#30 第二轮卡住，挂起不再重试**：[跑测方回执1890](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/30#issuecomment-1890)。原生实际遍历已见CrazySpin等9个子行为，但没有HomingRing1；两命令仍0弹丸/轨迹/性能样本。由跑测方直接贴BLOCKED/open，需用户决定是否突破一次修正上限；本主控不自动恢复。被测4715a118/C0CA身份及原manifest不改。`task_95f95e8ee7d2 / ctx_a5e2dffd67a5` 已 completed/succeeded/settled，release=retained/user_takeover 后按授权关闭 `term_1635f034-65ed-431f-901b-2187c3694a34`，已核exited；消息delivery_44fd38660271已整批确认，待处理0。
- **#31 候选三已提交冻结，只欠跑测**：[首轮交单](issue31-round1-candidate3-task-20261016.md)，源码 `54827ce77381167f46f140da413be6f9773b6f2c`，DLL `25F59EFE308E82F49819A835858660962FEEEEC3F3FBF8243BDF1F7B71D66DD0`。本票直接调用库存原版HomingRing1/真实bank，不再添加必须位于当前Boss攻击菜单的前置；不自写Top/轨迹/伤害/碰撞，不恢复#30。独立原生输入 `etgm-native-candidate-54827ce7-20261016-174315` 为1765文件35081215B，无local/.codegraph；旧70039/4715备单均未测试。开发编译958013B、产品构建3957964B/4文件临时物均已清零；Natural/Blank/Performance三命令交全新zcode直接定状态。
- **#30 R2退役已执行**：关闭实例、核无消费者后，原快照61340668B→0，删除不再用的复制输入58422231B；2918437B轻量证据比SHA迁入 `build/issue30-round2-20261016-165254-evidence/`（移动不计回收），保留archive-map及 `build/issue30-round2-archive-20261016/retirement.json`。原manifest未改，local/正式文件未动。该4715快照及#31候选二不再可原样回放，不伪称曾测试。旧R1两棵含local的树仍BLOCKED，不混称已清。
- **#31 旧备单未派发、未测试**：[原备单](issue31-round1-task-20261016.md)，源码 `70039dcfcd9423d10231efc9c4dd6f4f0af7238e`。其共用旧选择器已由#30第一轮证明缺口，因此不派旧候选；从修正提交重新冻结后再进入测试位，不把备单记为原生失败或通过。
- **旧冻结树退役清理 BLOCKED**：两树含 `local/`，未绕过 prune_local 策略，未删除任何源副本（原合计210533736B）。#30轻量结果156文件3408722B已逐文件比SHA迁入 `build/issue30-round1-20261016-154134-evidence/`，见 `archive-map.json`，原manifest不改；移动不是回收。旧#30树103542269B、旧#31树103582745B仍保留，见 `build/issue30-round1-archive-20261016/retirement.json`。冗余Orca别名688afcc1暂无移除接口，登记元数据清理也记BLOCKED；没有活跃跑测终端。
- 2026-10-16 Orca runtime 从 `c033fd61-37eb-438f-8b21-9208467c7ec5` 重启为 `aa63de71-2417-4517-be6f-f1cbe9316e6a`，首次#30启动因丢失consumer绑定被拒且无新worker；核旧run仍归本主控后，仅重新绑定原 `run_ca9ca65cbe24`（generation3）再启动上述唯一实例，没有重复工作者。

下方保留旧执行记录；与本节冲突时以本节、最新用户指令和实时 Gitea 为准。

## 逐票定状态（2026-10-16 当前用户指令）

每轮一张专项票，按票号领取，排除 #17 与伞票；优先已有固定用例、独立命令和关闭条件的票。
本轮 #24 `enemy-scripted` 为「只欠跑测」，冻结 HEAD/origin/main
`359784a7f578101c4b6b7cc74e99d2279d19587d`；候选 DLL
`local/issue4-20261016-041652853-6b3535e5/EtgMultiplayerMod.dll`，SHA256
`327D4EED873AD13489B1B3B9E79C6E907135D5B7C2E05D0B0ED2A37CF8C5AC42`。
实际遗留测试改动冻结不覆盖，身份由跑测回执逐项登记。
任务书 [#24 本轮任务](issue24-round1-task-20261016.md)。独立 zcode 跑测方
`task_d800ec6d608c/ctx_cb721f92a618`，命名终端
`term_3a850b46-6622-4b1a-afeb-7a6dc001c8cb` 已实际读取该任务书，开工已核。
跑测方已交 **ACCEPTED（通过）**，回执 [#24 结果](issue24-round1-20261016.md)。
主协调只按贴纸关票，不新增审计或改写回执边界；原生240发、双端峰48、15秒负载，
轨迹截断与未做跨端逐点比对仍按回执保留。清理71666210B→51991997B，游戏均已结束。
原 Dispatch 已 completed/succeeded；release 返回 retained/user_takeover，processAction=none，
保留该用户所有终端，不强关、不复用旧生命周期。
用户随后要求派发后继续下一票，不同步等候。#26 `enemy-stop-go` 已领取，票型「只欠跑测」，
独立 zcode `task_52debb432439/ctx_69adee3a26fe`、终端
`term_1ec00749-6581-4ef6-8e72-3156ca3f3ba0` 已实际读取
[本轮任务书](issue26-round1-task-20261016.md)。准备已完成；#24 结算后已通过
`msg_103b10b2b3fd` 的回复授权 #26 独占跑测位，按两条原命令跑测。
#27/#28/#29 按票号预领为只欠跑测，排在 #26 后；协调方不等候、只在自然检查点收回执。
输出仅为两个全新 build/issue24-round1-20261016-134123-{offline,native}。
跑测方按票面定「通过 / 退回修正 / 卡住了」，主协调机械贴票，不设独立审计轮、
不加验收条件、不启用外部复核；实现与跑测均由不同 zcode 承担。每票最多一次修正重测，
第二次仍未通过转卡住并挂起；每五张票写批次小结并同步后继续。
夹具增血按本轮用户修订等价正常难度验收，仅记录数值/作用范围，不削弱伤害碰撞权限。
旧 g197 已 failed/operator_close、原终端 observation=exited，不恢复旧派单；
其未提交文件保留，下面“进行中”的段落仅为旧检查点，不是当前所有权。

## 独立探索补票（2026-10-16）

按用户要求，另一会话继续修同步；本探索会话仅补40张开放票 #37-#76。
见[源码发现索引](issue23-source-discovery-20261016.md)：28个具名弹体/攻击/模式，
另12个具体组件仍待武器/Prefab绑定；43源身份、独立测试ID及验收设计已登记。
全部测试尚未实现，未改产品/测试、未构建或运行游戏，不增加现有7个源码用例
或原生/压力/完成数。新票不是 #25 当前修复的前置，#17继续暂缓；
下方另一会话的主路径状态与文件所有权不变。

## 最新工作方式修正：停止钻牛角尖

用户于2026-10-16明确指出主协调把局部细节不断扩成整个任务、反复提高审查要求，
却让尚不存在的基础能力空缺。主协调承认本轮出现了这一问题。
原话及执行要求已写入[AGENTS.md](../../AGENTS.md)的“防止钻牛角尖”节。
发现继续追边界、二次或链式情况时，直接承认并放下，不解释细节为什么也重要；
先看更重要且尚未存在的基础能力。已派g166/g167不再追加边界验收，
收束必要主路径；下面旧派单的扩展清单不是必须逐项追完的前置条件。
已知失败/未覆盖照实保留，不因放下而改成通过。

## g197进行中：补原版WaveBullet独立压力入口

上一轮g196没有代码进展，本轮不再恢复其资源调查。基线`359784a7f578101c4b6b7cc74e99d2279d19587d`，
选择资源和原生单次发射均已有证据的#33，补重复原版齐射及低开销帧耗时入口。
任务书`local/issue33-pressure-g197-zcode-20261016/task.md`；
zcode `task_c2d069f9e7c6/ctx_53a8bc805040`已实际CodeGraph读源，
终端`term_ea55966a-cb6e-4056-863a-f33fe454783b`，开工已核。
运行时随后标记`retained/user_takeover`，不强关或重启该终端；Dispatch仍在执行。
仅修改列明的测试文件；主协调独占原生、docs、Issue、Git。
主协调旧单次options基线216/0，纯内存0产物，不是新的原生通过。
旧单次入口和产品g179保持不动；当前尚未新增原生/性能通过。

## g196已停止：螺旋弹入口未实现

基线`d9a4b56fc995d44d09a161fce7e513fc7744968f`。本轮选择#39后，
主协调又让离线资源调查挡住了入口实现，已明确承认在钻牛角尖并收住。
zcode `task_c7011b5826b1/ctx_a347c4d42003`有实际读源和扫描，但没有测试代码交付；
收束提醒未证实被消费，主协调的interrupt输入使zcode退出130。
worker-stop回执为failed/alreadySettled，release=closed_exited_terminal；
`term_1cb065df-95aa-40ae-a490-385aa1eb4339`已确认exited，无待释放工作者。
没有重启、替补或新实机；`helix-inverted-phase`仍未实现，#39继续开放。

`build/issue39-helix-g196-zcode-20261016`仅有未核验的扫描候选。
清理命令在创建进程前被策略拒绝，28文件678041B到678041B，删除0，BLOCKED；
不重试或换方式。候选记录与生成脚本有后续核实用途，其余26份为待清临时残留。
任务与主协调失败记录在`local/issue39-helix-g196-zcode-20261016/`。
产品仍g179，src/tests未改，无新增资源、原生、压力或完成通过；Goal仍未完成。
不恢复该扫描链或g195边界，不把资源盘点变成#23/#25主线的前置。

## g193至g195：普通队友弹已有局部原生样本

g192已同步`2d6c27298e7d5c8f68c168480cb184cddc748916`。
g193已接入真实双方轮流开火及既有local/teammate观察；主协调独立选项29/0、
场地101/0、共享观察40用例483/0，观察6生成物已清。
原任务及同终端的瞄准补线跟进均已结算，ctx_7bdd7f64252f已释放，
term_a3d306a0-c77e-420a-8ff7-312ac5ec6e0f确认exited，两delivery均ack；
无本轮实现工作者，不重做旧红项或新增边界矩阵。

g194同g179/default/Motion、Count12脉冲、15秒及FixtureArena已实际启动双端，
但B停在进层加载后FRAME_HEARTBEAT_STALLED；双方均无用例结果、帧表或轨迹TSV。
两端28192/38528已退出，FAIL_NATIVE/childExit1，不是队友开火或流畅通过。
native22474124到3419093B、132删除/81保留逐项核同；正式5文件不变，
Analytics缺8条/元数据3条及16089685B恢复备份保留，不称隔离成立。
详见[g193/g194记录](issue23-projectile-motion-20261015.md#g193g194队友入口已接入首次原生停在加载)。

g195同g179/single/Motion、其余输入不变，双端实际进入同一场地，
A/B发射6/5发，对端分别记录全部对应ID且均排空。
B的第12回合无产弹，FAIL_NATIVE/childExit1；不追这个空回合或放宽失败条件。
B导出2135行，含5个本地/6个队友ID；A缓冲1791行未导出，不算有效轨迹。
独立复算B队友476个位置无反向步进，131组收包前后位置改写0；
仍有驻留步，且缺A源端逐帧，不能称完整流畅或双向几何通过。
原始phase2双方各911帧，p99=21.344/23.0035ms，最大26.9167/28.3015ms；
只是普通枪弹、single/Motion诊断，不替代默认性能或#25压力。

g195两端34796/46476已退出，native22520782到3363404B，
185删除/93保留逐项核同；正式5文件不变，Analytics增4/元数据3，
16088513B恢复备份保留。详细身份与算法见
[g195记录](issue23-projectile-motion-20261015.md#g195普通队友弹单线程诊断)。
先保留现有失败与样本，不补跑追齐缓冲、不追加普通枪弹边界；
下一步继续弹幕主线，优先补尚未存在的高级弹种专项能力。
不改产品/采样器、不新开dsh/OMP/pi；#23/#25/Goal开放，#17暂缓。

## g192：同场地轨迹已取得，队友样本仍缺

当前g179/default/Motion、512乘5波、15秒及FixtureArena已实跑，双方实际场地一致，
五波/四次重叠、完成交换及排空成立；childExit0，仍为NATIVE_OBSERVED_REVIEW_REQUIRED。
既有分析器从双端各100000行中确认A/B为69/23个圆环ID：
半径误差p95约0.000020/0.000404，相邻间距误差p95约0.0000083/0.0000106，
抽样反向步进均0，偏大步进0/23。仅前24状态且触及行数上限，
不是完整圆环、同时间全阵列或队友通过；不继续逐个追这23次步进。

原始phase2 A/B为890/902帧、15.0491790/15.0489417秒、峰1535/1454；
p99=42.5473/23.6189ms、max159.3773/76.7069ms，超过50ms为6/2帧。
2560目标均收包、创建2559，创建延迟p99=267.63ms；Motion不作无观察开销性能对照。
双端已退出，native73929519到54903124B、163删除/94保留逐项核同，
清理后新增4080B分析结果；正式5文件不变，Analytics实际差异及16089685B备份保留。
详见[g192记录](issue23-projectile-motion-20261015.md#g192同场地默认线程圆环轨迹)。

主线仍缺可重复的队友弹幕实机样本，下一步复用真实玩家发射与既有Motion队友通道，
缺少独立驱动时交zcode补齐；不再修采样器、场地或追单个漏创建目标。
本轮未改产品、未永久部署，无活跃实现工作者；#23/#25/Goal开放，#17暂缓。

## g190/g191：默认线程重压力样本已取得

g190已接通显式`-FixtureArena`，只让enemy-ring/Native复用已有T00ARENA33，
默认关闭，不改变产品、图形线程、负载、伤害碰撞及#33/#36入口。
主协调独立场地选项92/0、实例选项216/0、观察回归40用例483/0，六输入稳定。
zcode `task_26255983ada6/ctx_bc48b5538a64`已结算释放，
原终端`term_5fb0b007-c2a3-4b19-823b-abf79f3dd80a`确认exited，delivery已ack；
当前无本轮实现工作者，不重新派发。

g191用当前g179、default/Performance、512发乘5波、15秒script-overlap实跑。
两端实际场地身份一致，五波各512发、四次实际重叠、完成交换及排空成立；
childExit0，外层仍NATIVE_OBSERVED_REVIEW_REQUIRED，不是流畅或整票通过。
原始phase2 A/B为900/902帧、QPC15.0486114/15.0482658秒、峰1536/1262；
最近秩p99=40.8897/23.6206ms、最大77.4805/73.9394ms、超过50ms为6/1帧。
目标2560均收包，客机创建2559，收包至创建p99=133.05ms、最大135.49ms。
未创建ID386如实保留，不把它扩成新边界任务；本轮没有Motion几何或队友样本。

g191双端已退出，native22521437到3493694B，163删除/90保留逐项核同；
正式5文件不变，Analytics新增8条及元数据3条变化，16088513B恢复备份保留，
不称隔离成立。观察回归6生成物已清；工作者local记录292745B保留，
其任务目录外build输出及Bash路由偏差单独记录，不冒充主协调核验。
详见[g190/g191记录](issue23-projectile-motion-20261015.md#g190g191确定性场地接线与默认性能样本)。
下一步用既有同场地default/Motion入口取得圆环轨迹，不重写采样器或追旧驱动等待。
g189自然层失败未修复；产品仍g179未永久部署，#23/#25/Goal开放，#17暂缓。

## g186至g189：选择器已结算，默认性能仍停在加载

g186/g187已完成选择器与默认Bullet正常检查，主协调独立回归为19项检查、
6用例、1 fail-first对照、0失败，现有options60/0，六输入SHA稳定。
两任务均已结算，原终端已释放并确认exited，delivery均ack；当前没有本轮工作者。
不再追加选择器、默认Bullet或TEMP边界审查。

g188使用当前g179、default/Motion、legacy单波，真实编译并启动双端，
已从普通BulletShotgunMan的顶层ShootGunBehavior取到选择器、生成actor/bank。
随后仍FAIL_NATIVE/childExit1：记录的目标弹数0/5，B无副本；
请求15秒但A约0.05秒内已发完成收据，不是15秒有效样本，也未判定未发射或未捕获。
先放下该发射入口的下一层，不把它升级成整个主线。

g189转回#25，以同g179、default/Performance、512乘5波、15秒script-overlap运行。
双端启动后B在加载层时FRAME_HEARTBEAT_STALLED；A/B22636/25044均已退出。
两端帧表只有表头，均无projectile-case结果或phase2数据，不能给出负载、QPC或分位数。
默认线程性能样本仍缺失；下一步从本轮已留日志/小型stall.dmp处理实际加载主路径，
不原样重跑、不改single冒充默认性能，也不细分g183的23次步进。

两轮原生已即时清理并逐项核验：g188 native21934815到2936166B，160删除/94保留；
g189 native22395011到3417367B，131删除/79保留。正式5文件均不变；
Analytics实际差异及16089099/16089685B恢复备份保留，不称隔离成立。
另四个g186/g187离线目录20份重复源94702B删除被策略拒绝，99289B保持原样，
记BLOCKED、不重试。完整身份与证据见
[g186至g189记录](issue23-projectile-motion-20261015.md#g186至g189正常选择器结算与默认性能加载失败)。
产品仍g179未永久部署，#23/#25/#36和Goal开放，#17暂缓。

## g184/g185：阵列分析已结算，选择器失败原记录

g184只修目标筛选和同帧wave/ordinal相邻配对，主协调独立自测10/0，并对原g183
轨迹成功生成全新的`native/ring-review.json`。305个源端圆帧，A/B相邻对6710/2970；
半径误差最大0.00006561/0.00159543，采样内无反向步，但B在frame1164仍有23次
偏大步进，最大0.273436单位/约13.4ms。只接受部分轨迹分析，不是整环或流畅通过。
g184已worker_done、release=closed_agent_terminal，原终端exited、delivery已ack；
误写根目录的报告已按原SHA原样移回任务目录，不扩展该偏差的审查。

g185以同g179、default/Motion、legacy五发单波、15秒实际启动双端。
两端已进入T00ARENA33且场地身份成立，随后都因
`no EnemyDatabase prefab configures the original selector`失败，未发出目标五发；
外层FAIL_NATIVE/childExit1，A/B36288/44136均已退出。此轮不再是层加载失败。
native21619546到2666455B，148删除/92保留逐项核同；保留冻结RedShotgun源和最小失败。
正式5文件不变，Analytics缺8/增4/元数据3及16089685B恢复备份保留，不称隔离成立。

g186当时交付选择器修复，但默认Bullet两处检查与TEMP删除校验尚未落实；
原报告及自报16检查/编译门保留，不作为原生通过。
同终端随后复用给g187收束上述两项，现已独立回归、结算释放，详见上节；
不再持有文件，也不按此旧段重新派发。
产品仍g179/`327D4EED...F8C5AC42`未永久部署，#23/#25/#36及Goal开放，#17暂缓。
详见[g184/g185记录](issue23-projectile-motion-20261015.md#g184g185阵列分析结算与红霰弹选择器缺口)。

## g183：缓冲采样已实机导出

g182已交付并结算释放，原终端确认exited；主协调独立Motion回归188检查/0失败，
9输入仍核同，41列固定合同不变。采集期保存数值、结束导出，未改产品或采样上限。
g183沿用g179候选、single/Motion、512发乘5波及15秒script-overlap，
双端正常结束、childExit0；各100000行均完整导出，原生钩子/导出路径已实际执行。
目标创建2559/2560，ID404在源端仅存活1帧；收包至创建p50=35.03ms、
p99=402.07ms、最大406.64ms。g180旧采样对应2218/2560和p99=3743.69ms，
观察干扰明显降低，但仍不是默认性能或流畅通过。

原始phase2 A/B884/901帧、QPC15.0490586/15.049874秒，峰1534/1526，
p99=44.2458/26.2670ms、最大158.7449/82.6874ms、超过50ms为6/1。
采样范围内同步包前后位置写入0，不是全量几何或队友通过。
g183已即时清理native75273093到56001675B，160删除/97保留逐项核同；
正式5文件不变，Analytics缺8/增8/元数据3及16089685B恢复备份保留，不称隔离成立。

原圆环分析器把非目标ID19混入拟合而失败；主协调按真实source_created筛选后，
已有305帧能拟合圆心约(175,21)，无需重跑游戏或继续改采样器。
当时派出的zcode g184现已交付、独立验收并释放，见上节；不重新派发。
#23/#25/Goal开放，不增加原版实例完成数、不恢复#17。
详情见[g182/g183记录](issue23-projectile-motion-20261015.md#g182g183缓冲采样交付与原生对照)。

## g181：无逐行 Motion 时创建等待回到百毫秒，先处理采样热路径

同g179候选、single、512发乘5波、15秒script-overlap，仅切为现有Allocation观察。
主协调原始事件复算目标创建2559/2560，未创建ID404只活1帧；另有非目标ID19。
目标收包至创建p50=67.52ms、p99=170.95ms、最大186.01ms，
不再出现g180的数秒等待。两种观察模式不同，不据此宣称产品性能通过。
g180客机Motion恰在frame1254封顶100000行，下一帧起创建明显加快；
原采集在产品调用内逐行格式化/写TSV，先移除这项观察干扰，不调整产品预算。

g181双端退出、childExit0、外层REVIEW_REQUIRED，四次实际重叠并完成交换/排空。
原始phase2 A/B892/899帧、QPC15.047624/15.048633秒，峰1536/1308，
p99=44.8483/27.0135ms、最大90.7834/97.7391ms、超过50ms为5/1。
native39591606到20325411B，160删除/103保留逐项核同；正式5文件未变，
Analytics缺8/增8/元数据3及16089685B恢复备份保留，不称隔离成立。

zcode g182 `task_949441992902 / ctx_8131392469f0`已实际读测试/CodeGraph，
终端`term_3603df63-03a8-4d13-9a0a-e70d10b4cc4c`；任务书
`local/issue25-motion-buffer-g182-zcode-20261016/task.md`。
仅拥有Motion采集文件和新增聚焦回归，改为有界数值快照、结束后导出，
保持列合同、时间与采样上限；主协调独占实机/文档/Issue。
初始Bash只读路由偏差已由`msg_f05a9ae5a734`要求纠正，未抹去。
本段为派单时记录；现已交付、独立回归并用于g183，结算退出见上节。
不追加异常矩阵；#23/#25和Goal仍开放。详情见
[g181记录](issue23-projectile-motion-20261015.md#g181观察模式对照与motion热路径)。

## g180：池化已实机证实，创建长延迟仍在

g179已完成普通副本的原生池借出/归还，归还只恢复本次实际禁用的组件，
删除推测复用计数；未改配额、伤害、碰撞或特效。主协调独立创建回归23/0、
运动回归18/0，输入稳定；304源/8019148B全量构建通过，三次围栏无漂移。
当前产品候选为`327D4EED...F8C5AC42`，未永久部署。
g179 `task_9fdf7f021bcf / ctx_a41e743d47e8`已结算，
release=`closed_agent_terminal`，同终端退出及delivery ack已核；本轮无实现工作者。

g180使用与g177相同的single/Motion、512发乘5波、15秒script-overlap。
双端正常结束，childExit0、外层REVIEW_REQUIRED。客机原始轨迹中19个对象ID先后
对应不同目标网络ID；g177采样中为0。这是已观察到的真实复用，不是全量复用率。
但2560目标中仍有342发未创建（g177为389），收包至创建p99仍3743.69ms
（g177为3904.79ms）；不能把池化当作全部延迟根因或声称卡顿解决。
原始phase2 A/B867/898帧、QPC15.048/15.049秒，峰1534/1090，
p99=77.5545/26.5166ms、最大143.8340/78.4189ms、超过50ms为9/4。
Motion每端100000行封顶，不是完整几何或默认性能通过，#23/#25及Goal保持开放。

g180 native75082195到55825527B，160删除/97保留逐项核验；正式5文件未变，
Analytics差异及16089685B恢复备份保留，不称隔离成立。
g178越界报告已原样移回任务目录；旧run1至5原始失败已丢失，不补造。
详情及完整候选身份见[g177至g180记录](issue23-projectile-motion-20261015.md#g177至g180池化主路径已接通)。
下一步处理最初几波的创建等待，不追加池化边界矩阵，不恢复#17。

## g176 收尾：默认性能入口未进入测量

在同步基线`7337b2e265afae1da9d1708909d7241744d928ad`上，g176使用g137、
default/Performance、enemy-ring、512发、15秒及script-overlap；A在加载层时
`FRAME_HEARTBEAT_STALLED`，未取得phase2或性能样本，不作为g171的性能对照。
两端已退出；native运行副本22164673到3349150B，128项删除、79项保留逐项核同。
正式5文件不变；Analytics元数据变化及16088513B恢复备份保留，不称隔离成立。
未改产品、未新派工作者、不重复相同失败启动。详情见
[g176记录](issue23-projectile-motion-20261015.md#g176默认性能入口未进入测量)。

## 当前断点：g171 已复算，#36 停在原生测量前

本轮起始同步基线`5e1635dcd2bd88708ddbaf55898b342dcf22bb6c`，产品仍g137。
g170已结算、release=`closed_agent_terminal`、同终端已确认退出，delivery已ack。
主协调独立完整probe编译42源/18引用通过，观察回归40用例/483检查/0失败；
两者输入稳定。g171已实际运行512乘5波的script-overlap/C1诊断，双端正常结束，
四次实际重叠转换。独立复算A/B phase2为893/900帧、15.048/15.047秒，
峰1536/1211，最近秩p99=43.2594/25.8709ms、最大91.7673/86.2414ms，
超过50ms为6/1；并非默认性能或整票通过。
C1是2265组匹配的LeaseQuery/LeaseReply，每组每端解码两次，不能将4530解码当成4530个包。
原始帧及包表已核，下一步优先客机可见生成延迟（收包至创建p99约169ms），不恢复#17。

g172红霰弹人单波在启动前失败：wrapper外层`$VolleySize`未赋值，
原始runner.log为`Missing an argument for parameter 'ProjectileCount'`，childExit1，
没有native目录、没有启动游戏。旧49项options绿色未覆盖真实argv，不能当入口已通过。
zcode g173已补真实赋值并结算关闭，退出及delivery均已核。
主协调g174实跑已证明runner接到ProjectileCount=5，但A在`WAIT native floor 1`后
FRAME_HEARTBEAT_STALLED，未取得五发测量，两端已退出。正常伤害/碰撞/视觉不改。
g173的新增回归手工注入发数且误用大小写，不证明真实初始化；g175仅修这一小段，
主协调独立options60/0、四输入稳定，真实初始化去除后同一检查失败。
g175已结算释放、同终端退出及delivery已核；没有活跃实现工作者，不追加边界矩阵。
g174运行副本22639816到3744171B，128项删除/80项保留已独立核同；
正式5文件不变，Analytics差异及恢复备份保留。详情见
[本轮原生记录](issue23-projectile-motion-20261015.md#g170至g175真实重叠与c1内容已取得36尚未进入测量)。
g172备份70文件16089685B的受检删除被工具策略拒绝，记为BLOCKED且不换方式重试；
原74文件16285950B仍保留，另有轻量清理回执。工作者自报清理数字不作为主协调通过；
g173目录外临时脚本位置/残留未核，详见记录。#23/#25/#36及Goal保持开放。

## g170 接通前的失败与更正记录

重新fetch及读取Gitea后，HEAD/origin/main/Gitea main为`2aa26be2ecbd14bd03a6a836fce863e79f4f70a8`；
保留另一会话的40票探索。产品仍g137，未新构建、未永久部署。
主协调发现#25真实调用中B的source为null，却进入A的发弹循环；完成收据只写本地对象，
通用Barrier只交换ready文件。旧39用例/470检查绿色不覆盖这条实际调用，
此前“双端离线主路径接受”的表述过宽，现更正，不改写旧结果。
#36新入口也有B本地波数不增长、overlap时无actor的问题。

g169已完成#36真实runner的源清单、场地准入和argv接线；主协调独立复跑49项选项检查/0失败，
三项绑定均true。其42源/18引用编译是工作者报告，主协调待下述输入稳定后独立重编。
原作者的同一zcode终端现复用为g170：`task_6353b8db7eb0/ctx_6ac3e267506e`，
已核实际Cases/Wave/fixture读源，不仅是input_accepted。白名单为Cases/Wave/现有回归、
必要Probe接线及新RedShotgun文件，只补A发弹、B观察并经真实完成交换结束；
不追加边界矩阵、不重做#33场地。任务书`local/issue25-client-path-g170-zcode-20261016/task.md`。
完成后主协调直接组合编译、源绑定原生#25与#36观察；修复前不启动已知必败路径。

## 离线证据与工作者结算

g167正常C1关联/落盘离线20项/0失败/1未覆盖已独立接受，不计原生或性能。
g166最终输入R2独立复跑仍39用例/470检查/0失败，输入稳定；仅证明已抽取的循环/观察成员，
不证明上节真实双端入口。六生成物196127B已删并核不存在，四必要文件61220B保留。
R1和旧失败保留；详情见[主审更正](issue25-g165-review-20261016.md#g166最终输入复跑与双端入口更正)。
g166/g167均已worker_done，release为retained/user_takeover、processAction=none，
不强关用户拥有的zcode；delivery_894e6019b789及delivery_19e62eb40dd6均已ack。
g169报告实际位于`build/issue36-g169-probe/report.md`，同终端移交g170后
delivery_bb901548eb15已ack，不再拥有runner。当前没有新原生通过，#23/#25/#36及Goal仍开放。

## 2026-10-16：dsh 已结算关闭，zcode 已实际开工

本轮g164/g165均已结算、release=`closed_agent_terminal`、同句柄exit wait确认
exited，Delivery均已ack。`exitCode=1/operator_close`为关闭终端状态，
不是测试失败码；Run列表确认两者released，不再拥有编辑文件。
按用户要求不再新开dsh/OMP，pi/astra本轮继续停用。

g164真实驱动仍拒收：A五波后退出，B推进1200次仍不结束；Unity帧冒充原生tick、
计划寿命推算重叠、缺load-complete等见[g164主审记录](issue25-g164-review-20261016.md)。
g165另被真实独立probe编译拒收：41源/18真实引用，C#5内存编译12错误，
sourceStable=true；缺Unity名称解析及访问产品internal类型。自报16项离线绿色
使用产品源同程序集，不证明独立probe可编译。本轮收束独立编译与正常C1观察，
异常/嵌套等扩展边界仅记录未覆盖，不继续加码或作为结算前置。

zcode g166（task_59c50b704901/ctx_659f774a178a）修波次驱动，
g167（task_42979207a2e4/ctx_2552ff56be92）修包观察器及独立编译门。
Orca requested/effective均为zcode；实际screen已见g166读取Cases与复现脚本、
g167读取编译证据并核SHA，不仅是input_accepted。文件白名单不相交。
初始直接Bash只读路由偏差已发消息纠正，不抹去；详见
[g165主审及zcode接续](issue25-g165-review-20261016.md)。
主协调编译证据仅保留31705B，无磁盘程序集/临时源；旧g165重复收据额外审查先放下。
产品仍g137、无新原生或永久部署，草稿不得进实机，#23/#25及Goal保持开放。

## 2026-10-16：现有 dsh 完成后改用 zcode

用户最新要求现有几个 dsh 完成后换成 zcode；不再新开 dsh，也不打断原任务。
主线 Run `run_4214eb90d043` 的 g164/g165 已完成上述结算关闭；
新实现与核实分派已改用 zcode，当前所有权以上节 g166/g167 为准。
本机入口 `G:\ZCODETUI\bin\zcode.cmd`，`zcode --help` 返回版本 `0.16.9`；
入口查询本身不证明开工；上节已有实际两路启动及任务相关读源证据，尚未交付。
旧“只用 dsh/OMP”段仅保留历史事实，`dsh-ops` 只适用于现有 dsh 收尾。
pi/astra 本轮仍停用，不因切换代理恢复旧监督任务；#23/#25 主线和验收边界不变。

## 2026-10-16：g164/g165 接续在审，pi/astra 本轮停用

本轮重新读取 Gitea 开放 Issue、相关评论、里程碑、最新提交及 origin/main current，
HEAD/origin/main/Gitea main 仍为 `5c87aa30f1b35031de26e267b4a608b920fa4bb3`。
产品 303 源/8009227B 与 g137 逐项核同，候选 `10C46F06...D4C10ACF` 未永久部署。
用户明确 pi/astra 额度已耗尽，本轮不启动、不派单、不轮询旧监督任务，也不等待其结果。
下方四路监督段保留历史事实，不作为本轮继续启动或干预的指令。

仅原 dsh g164（`task_9f748ae1770a / ctx_ca0179ab3a18`）实现双端 phase2-ready
和可选 script-overlap；g165（`task_ecb054072aac / ctx_b795aec2a902`）实现
真实 HandlePacket/反射 transport/MessageCodec.TryRead 的同次包内容观察。
均已核实实际读源/日志开工，尚未结算或通过主审，文件所有权分离。
g164 初稿的 Unity 协程帧映射、计划寿命推算重叠和 B 端终止条件已由主审退回；
必须以独立原生 Script 的 tick 调度五波、核实际存活重叠及 load-complete 握手，
不能以理论计划或离线替身替代现场负载。Count 保持每波数量，Seconds 仅为最低
墙钟观察时间，不裁剪五波；全 phase2 与实际负载窗口须分别分析。

g163 的 11 输入身份、17 检查已独立核实；合成 LeaseReply 的 5000 次完整
transport-decode/Receive/Peek/Consume 为 25560000B（5112B/次），仅普通 CLR
窄路径，不是 g161 慢包内容、Mono/FPS 或根因证明。四份必要输入/结果共28184B，
本轮只读无新增副本。#23/#25/#33 及 Goal 保持开放，#17 继续暂缓。

## 2026-10-15：新增 astra 外部只读复核

pi/astra 是慢且限额的临时只读复核通道，不替代 dsh 实现、不阻塞主线。
用户最新要求由一个专职dsh管理四个真正的Orca交互pi，主协调继续弹幕主线。
监督任务 `task_1d71f25c4f3b / ctx_e52881e82dea` 已实际开工，
`local/astra-controller-20261015-202100/` 保存四路白名单及启动/退出记录。
四路为#33证据续接、夹具真实性、20字段源码待核清单、六个诊断用例覆盖；
监督者只能收集候选报告，不能代主协调验收，不按派单数计完成数。
首单 #25 g144 位于 `local/astra-issue25-g144-20261015-192335/`；
“astra + 主协调独立核验”仅接受70.3434/76.0954ms空白、嵌套并集及源码边界，
未接受GC暂停时长、根因或通过判断。11输入再次核同；B内层直接求和重复计入0.3593ms。
原#33 TUI工具参数成为空格串，PARTIAL没有TSV复算，已保留并关闭；监督者续接
同session、20:52:59原截止，不重新计60分钟，也不把这次启动错误算额度耗尽。
各路只能在独立任务目录输出，用完即停。TUI transcript捕获与实时stdout区别记录。
用户明确耗尽判据仅为模型实际返回 `Budget pool`；限流、超时或其他错误均不算，
也不把提示词/报告引用当成耗尽。旧启动器的额外错误匹配不再作为判据，原回执不改写。
结果须有出处并由主协调独立复算，登记时注明“astra + 主协调独立核验”，
不能按 pi 自述完成计通过。完整操作/禁止事项见 AGENTS.md。

## 2026-10-15：g161仍有长帧，确认负载与事件采样缺口

基线 `6bbe0fe19fdf7591a5a5d013591a099091f5aed1`；本阶段仅观察测试及记录变更，
产品保持g137/`10C46F06...D4C10ACF`，无永久部署。
g160主审23用例/394断言/0失败，只证明真实抽取观察成员与Harmony接线，
产品业务/Unity仍替身；g162三行注释修正经Roslyn核对2804个token相同，未改执行代码。
两者与g159均已结算关闭。旧g158假负控和公开peer报告不追认为通过。

g161双端single/Allocation、512弹乘5波，实际峰512/512：
phase2 1868/1729帧，p99 16.2179/16.9126ms，最大84.9653/103.9686ms，
超过50ms仍3/2帧，GC各1。全2816/2565帧连续，heap53641/61732，
新增边界次序错误0、所有drop0。外层仍REVIEW_REQUIRED，不是默认Performance。

实际transport全表最大3.8831/2.1945ms，无跨GC；B在phase2最大1.4981ms。
A5024的74.2722ms空白转而落在Pump.finalTick至Sync.prefixTick之间，
外层Update 75.3336ms跨GC，旧Sync至Refresh间仅0.3573ms。
B3756的Pump 95.0114ms跨GC；A5587/B4151同QPC附近无GC长帧的已记录Update前
分别有75.8566/76.3454ms。不能把跨GC调用全长当暂停，也不能排除未覆盖观察器尾部。

g144实际波次有重叠而g161无重叠，不能用最大帧下降作同压力因果结论。
B缺创建事件的19/403/1939中，19源存活3.23521秒；B2847在phase1已有九次创建调用，
事件门却要求phase>=2。这是明确采样缺口，尚无ID证明把该调用与19直接相连。
接下来针对双方phase2握手及确定重叠负载做真实路径专项，不重复闯关或扩大#17。

g161即时清理39006594到19979385B，156删除/90保留、66冻结输入/正式五文件核同，
游戏退出；Analytics差异和16089684B恢复备份仍保留，不称隔离成立。
g160六生成物清理146468到33185B，含回执41418B。#23/#25/#33和Goal保持开放。
完整数据、身份及接受边界见[#23记录](issue23-projectile-motion-20261015.md)；
下方g155/g157及g144保留原检查点含义，不覆盖本节。

## 2026-10-15：g155原版反向运动已观察，密集弹幕长帧仍开放

接续 `1c2f1653b6d346224f072406d8d5e1fb0d034493`，本阶段只改专项测试及文档，
产品仍为 g137 / `10C46F06...D4C10ACF`，303源/8009227B，未永久部署。
g137 已实际用于 g143/g144/g149/g151/g155；下方“未实机”仅是构建时的历史状态。

#33已在双端正常生成的40x30入口内实际发出两发原版WaveBullet。
g155两弹各到tick212、667条profile、0速度不符/0源端跳变候选、各2真正反向阶段，
均script_vanish；A/B帧表1332/1387、drop0，双端ID和场地身份相符。
外层NATIVE_OBSERVED_REVIEW_REQUIRED、childExit0；客机同时间几何、实际伤害碰撞、
派生VFX和本弹压力仍待核实，不能关闭#33或增加原生通过数。

场地只读取证与方法解析经g148的132/0、g150的146/0及十一负控验证。
g149原生Awake失败与g151原生FAIL_NATIVE原样保留。g151起飞的0.22534695位移包含
上一帧预测位置的物理追赶，主审复算1422对均匹配逐轴1/16取整；不是反向拐点。
g154只修观察器，脚本0.05余量不变，刚体须对应当前或前次合法预测；
真实方法38/0、三个AST负控均检出，不通过统一放大阈值消除报警。
g157状态门16/0、原生options216/0、源码26/0，台账native=review_required。
仍55待核分类、7源码确认记录、资源1、原生/压力/完成0。

g141 独立观察器回归20用例/245断言/0失败；新增三个原生创建点只采时间/GC边界，
不增加 `GetTotalMemory`，`heapSampled=false`、delta=`NA`。
g144 的512弹乘5波、single/Allocation，A/B峰1021/849，
p99=16.2969/16.2980ms、max=139.8263/83.4022ms，仍有3/1帧超过50ms。
首波注册有跨GC长调用，第四波原生创建无GC也慢；包含区间不能相加。
另有70.3434/76.0954ms空白位于弹丸同步与资源统计之间，包含未计时的
反射传输及观察器边界，尚不能归因。不是默认Performance、阵列或高级特效通过。

下一步优先#25：小范围计时实际transport及观察器自身，定位这段空白和首次/重叠
创建成本，不泛加GetTotalMemory、不原样重复压力。#33先分析现有g155主客机轨迹，
不再恢复场地调查或自然闯关碰运气；single诊断不能替代默认线程Performance。

即时清理：g141六生成物已删，126038到32470B，含回执40151B；
g142两轮各八生成物已删；g143 native21579073到2743001B，148删除/89保留；
g144 native32578404到13585353B，156删除/90保留，均已有独立回查。
g149/g151/g155 native分别20467761到1977484B、22683266到3617459B、
22586991到3544572B，删除/保留独立回查完成。g155的67输入/正式五文件核同、
游戏退出，Analytics真实差异及16089099B恢复备份保留，不称隔离成立。
g153/g154只留六轮轻量JSON；g157仅4578B结果，清理前后不变。
dsh g140/g145/g146/g147/g152/g156均已结算关闭，无活跃工作者。g146丢失的旧失败
不能补造；g156越界写删临时脚本已无残留、峰值未知，不记零生成。只用dsh，完成后关闭。
#17仍低优先级暂缓，#23/#25/#33和Goal保持开放；详情见
[#23当前记录](issue23-projectile-motion-20261015.md)。

## 2026-10-15：后续分派改用 dsh

用户最新要求不再新启 OMP，后续核实改交 dsh；此前“只用 OMP”的排期已被覆盖。
后续补充：dsh应优先使用已安装的`dsh-ops`专用接口，不以手写PowerShell替代
插件已有能力；旧派单中全PowerShell要求由此覆盖。文件工具优先、短命令可用
`ops_bash`，Windows原生操作和现有`.ps1`入口用PS7/禁profile，清理安全边界不变。
原 OMP 任务只做交接并按监督流程释放。主线仍为 #23/#25 弹幕流畅与重压力诊断，
#33 使用确定性专项，#17 继续低优先级暂缓；不因换代理重跑已完成任务或放宽验收。
下方为已有检查点，不能据其中旧的代理选择覆盖本节。

## 2026-10-15：g137空态分配已减，g134仍有长帧

从`aecf6ecad0d4e96abacc3183348762c9b17047dc`继续#23/#25，#17低优先级暂缓。
OMP g131/g132均已结算、释放及ack；仅接受实有证据，未接受空表推断、
BCL对象数外推及g132未执行的replay分配结论。当前无活跃编辑工作者。

g134在原g128产品上仅增加八个Telegraphs调用观察：512弹乘5波、
single/Allocation，A/B峰1021/817，p99为18.1038/17.4388ms，
max145.8836/92.0042ms，仍有4/1帧超过50ms。2558/2507帧行连续gap0。
八段各2027/1979次记录均不跨GC、最大低于0.105ms，没有复现g130的特效组长区间。
B3760整帧跨GC，但已记录Update仅10.273ms且不跨GC；此前80.977ms区间尚未定位，
不据此排除产品钩子或观察器。A首波注册74.7861ms跨GC，包含于创建；
第四波创建54.2863ms无跨GC，首次/重叠波次创建仍需定位。
该轮与g130只有观察输入不同，不能作同观察条件的性能因果对照。

随后只加四个空表Count守卫，保留爆炸脉冲/日志、非空清理/快照、
音频重入重试和独立包复制；pending空时轨迹replay仍运行。
g135旧产品17/5到g136同断言17/0，19输入仅四产品源不同；
5000次普通CLR的六项空态/仅replay测量均降为0B，其余校准和行为检查通过。
普通入口红测真实exit1，预期失败门8个内存正负控通过，不吞行为失败。
这是有限路径线程分配，不是Mono/FPS收益或原生高级特效通过。

g137新候选`10C46F06...D4C10ACF`全量303源/8009227B、63PNG/17引用编译通过，
383项加入口/工具/runner/编译器/PS共388项独立核同，未永久部署、尚未实机运行。
g134仍绑定旧g128，不能作为新候选的实机结果。下一步针对首次/重叠创建和
尚未覆盖区间及观察开销设计有区别的诊断，不继续机械增加特效观察或原样重复压力。

即时清理：g133六生成物已清；g134 native29949493到11021614B，
156删除/89保留逐项核同；g135两轮各96259到11586B，g136为96083到11230B，
均两生成物已删。g137 Temp3956319到0B，活跃候选及身份4339360B保留。
两游戏退出、五正式文件未变；Analytics差异和16089684B恢复备份保留，不称隔离成立。
#33仍是g121场地失败0发弹，本轮未重跑；原版原生/压力/完成覆盖仍0。
完整身份、失败及清理见[#23当前记录](issue23-projectile-motion-20261015.md)。
下方为原检查点事实，不覆盖本节；#23/#25/#33与Goal保持开放。

## 2026-10-15：g130接收分配已减，双端仍有长帧

从`5c981102526e4597e6ffba1f0720e61166e63f39`继续#23/#25，#17低优先级暂缓。
产品仅取消0x30形状检查副本和GUID读取临时数组；处理器独立副本、身份/来源/楼层门、
协议132、运动、创建调度、伤害/碰撞/视觉不变。OMP g125只读报告已结算释放，
仅接受静态线索，不接受heap残差归因或排除观察器的推断。

g126首轮AST失败0用例保留；g126a旧产品19/3到g127同断言19/0，三失败均为分配目标。
5000次普通CLR中GUID200000到0B、形状6160000到0B、形状加handler12320000到5960000B，
最后一项约减51.6%，不是全接收/Mono分配或FPS收益。g128全量303源/8008997B、
63PNG/17引用编译通过并独立核同；新候选`17C1DEC6...F65FDCE`未永久部署。
g129实际候选非0x30入口78/0，两个Cecil负控均检出。

g130新候选512弹乘5波/请求15秒single/Allocation，65冻结输入与g123仅DLL不同。
A/B帧表2603/2493行连续gap0，首波A4445完整132.1077ms；尾段仍仅在TSV，
JSON聚合按endPhase2。A/B的p99为16.3711/16.9245ms，max132.1077/83.9873ms，
仍有3/1帧超过50ms、GC0为2/1；实际峰1022/821，有波次重叠。
客机接收/创建/删除各2560唯一ID，但无详细运动，不能据此接受首帧可见或阵列一致。
内层PASS、外层REVIEW_REQUIRED，默认Performance和关闭资格仍false。

首波512创建121.5186ms含注册11.9582ms；第四波创建52.4609ms无跨GC。
客机剩余长帧Update76.3438ms跨GC，PumpReceive只有0.4086ms且未跨GC；
本轮phase2接收max1.4312ms。下一步拆分未覆盖的Update阶段及原生创建，
含观察开销，不把整个调用当GC停顿，也不把单轮长帧数减少全归因产品优化。

g126a/g127各2生成物已清；g128 Temp3956319到0B，活跃候选及身份4339360B保留。
g129清理12215448到23593B、9删除/5保留，含回执实占29415B；
g130 native27231331到8304066B、156删除/89保留，均独立回查。
两游戏退出、5正式文件未变；Analytics差异及16089685B恢复备份保留，不称隔离成立。
#33仍为g121场地失败0发弹，本轮未重跑；原生/压力/完成覆盖仍0。
完整源身份、失败及清理见[#23当前记录](issue23-projectile-motion-20261015.md)。
下方均为原检查点事实，#23/#25/#33和Goal保持开放。

## 2026-10-15：g123首波连续采样成立，卡顿仍在

主线#23/#25及原版专项#33，#17低优先级暂缓，只用OMP。
接续HEAD/origin/main为`83b91ace41f76a5a1fbc73615e3bdbc26cd11d96`；
303份产品源/8008274B及g95候选逐项核同，本阶段只改测试，未永久部署。

g119观察器已交接、释放，主审g120独立16用例/120断言/0失败。
g123使用同产品、512弹乘5波/15秒single/Allocation，A/B帧表2666/2581行、
时间区间及帧号连续无缺口，首波A4290完整记录137.1482ms；不再漏记阶段切换帧。
2到3尾段仍只写TSV，JSON聚合按endPhase2，不能称覆盖整个尾段。

A/B仍3/2帧超过50ms，max137.1482/87.9877ms；内层PASS但外层REVIEW_REQUIRED，
不是默认Performance通过。首波512次创建129.641ms，其中一次70.4934ms跨GC；
注册13.0566ms已包含其中，不能相加。第四波49.6931ms无跨GC、峰1022。
客机两长帧落在PumpReceive的78.484/74.7271ms区间并跨GC，尚不能将全段归因GC。
实际峰A1022/B859，有波次重叠；60FPS是请求设置，不是实测锁定帧率。
g116漏记首波的旧分位数不改写，采样修复不等于产品卡顿修复。

#33 g121已编译并双端启动，有限2916候选/50物理扫描仍FAIL_ARENA，0发弹；
100血未应用、源actor未创建。FullSerializer在原生回执保留真实空数组及失败检查。
台账native改为fail，原生/压力/完成数仍0。OMP g122只读核实后已结算释放：
既有TestDungeonFactory的probe空场地是候选，须双端提前建立相同原型、核对布局索引，
未接入或实跑，不接受“仅三处改动即可”的范围推断，不原样重跑入口房。

g123 native27269813 -> 8342665B、156删除/89保留；g121为21991844 -> 2875461B、
148删除/88保留，均单次执行及独立回查。两轮游戏退出、5正式文件未变；
Analytics差异保留失败标签及各16089685B恢复备份，不称隔离成立。
g120六个生成物已清，必要实占37766B；旧g113备份BLOCKED未重试。
完整身份、历史失败与下一步见[#23当前记录](issue23-projectile-motion-20261015.md)。
下方g110及更早检查点不覆盖本节状态，#23/#25/#33与Goal保持开放。

## 2026-10-15：g110精确观察器离线通过，尚无新实机结论

主线仍为#23弹幕流畅和重压力性能，#17低优先级暂缓；只用OMP核实。
接续HEAD/origin/main为`5dd3888aae3c7bb556bf6d5848ca503e3a749847`。
本轮只改测试与文档，g95的303项产品源码逐项核同，DLL及protocol132不变。

g103报告的近似帧映射、GC因果和排除观察污染结论未接受。g105/g107补入
真实Unity帧号与Stopwatch起止区间，扩到原生创建、产品注册及销毁/移除；
只在Allocation启用heap观察。每调用使用struct状态和唯一finalizer，保留嵌套、
异常身份、跨帧和显式drop。数据仍是包含式进程live-heap，不是线程分配量或GC停顿时长。

主审先退回runner入口、重复字段声明、fixture命名空间和清理边界问题。
独立g108为11用例/88断言/1失败；g109补非零ID后仍88/1，ID假说不成立。
仅对被Harmony拦截的测试替身加NoInlining后，g110为11用例/89断言/0失败，
compiler/test/wrapper均0，11输入核同、47审核行对应42个唯一声明。
这是普通CLR/Harmony与Unity替身检查，未编译原生probe、未启动游戏或部署，
不代表弹幕性能改善，#23/#25保持开放。

三轮各单次删除6个明确生成文件，无CS/EXE残留：
g108为88594 -> 28156B，g109为88615 -> 28177B，g110为88538 -> 28100B；
计入最终结果回执后的必要实占分别34836/34878/34607B，空scratch目录保留。
保留输入身份、跨度、轻量日志和真实失败，旧local/BLOCKED未动。
g105/g107已结算且同一终端已释放；g106的#33原版专项仍在实现、未结算，
相关WIP不在本次观察器提交内。下一步待其停止编辑并独立审查后，
运行新观察器的固定压力诊断及真实WaveBullet专项，不重复g100旧统计。
详见[#23当前记录](issue23-projectile-motion-20261015.md)及#25评论1141至1143。
下方g100与旧检查点是已有证据，不覆盖本节状态。

## 2026-10-15：g100创建延迟缩短，原版资源核实1例，压力仍开放

当前优先 #23：消除队友/客机敌弹回拉、瞬移和阵列错位，同时诊断密集弹幕、
高级特效弹幕下的帧耗时与卡顿。#17 明确降为低优先级并暂缓，不沿历史接续自动恢复。
核实只用 OMP，不再排查 dsh；必要兼容回归不等于继续扩展反射边界。
长期实机授权、允许倒地、夹具增血和罕见
场景使用专项脚本的规则已记入 AGENTS.md 与[实机诊断授权](NATIVE_TEST_AUTHORIZATION.md)。

当前g95候选由 `d430a9217a234125183619c67d2de174bdcf72cb` 加本轮创建调度改动构建，303源、
63PNG、17引用编译通过，产品已合入 `fa528b216d7eeec5e292f863051143b49934efee`。
本轮只改测试与台账，protocol 132不变。私有 DLL 为
`BEAFD48AC8264EC7F8DC7F631FBA8153548ACBA6D73681603B28381BEC83E573`，
源码digest `F77A75C515CD4158FCBDC37723EA97B516A9828C5C442B10495076E82AB8D5F4`；
303项当前源再次独立核同。
未永久部署；V47/protocol 131 仍是历史已接受发行检查点，不改写其证据。

- 已合入的末态冻结、四样本位置历史、BraveTime刚体扫掠、换帧Collider清理、
  容器复用、UDP接收缓冲及LE写包保留。g63旧候选部分轨迹回退222 -> 0、
  半径误差p95 0.931574 -> 0.00054819，仅前24状态且截断，不代表当前候选全量验收。
- g80复用g73逐ID事件：2560收到、2557创建；同端收到到创建p50=499ms、
  p95=1000.46ms、max=1053.22ms，317帧恰好建8颗。三个未创建ID的源寿命1/1/5帧，
  均收到删除，不称漏包；分析器12/0，观测积压不是直接读取产品pending表。
- 创建统一进入pending drain，按首次收到时间/ID排序；缺模板不占创建槽，活owner弹库
  与资源回退均保留。敌人配额仍2，弹丸128只是数量硬限，实际受共享4ms剩余预算及成本
  估计限制；完整原生初始化在finally结算，不开池、不改协议/伤害/碰撞/删除语义。
- 创建g82原14/9 -> g83的14/0；活owner模板反例g91的20/1 -> g92的20/0。
  g93运动18/0，g94必要兼容225/0；g88预算三套normal通过且负控仍检出。
  0.05ms成本模型512颗7帧、峰80/帧只代表CLR模型，不是原生FPS。
  g86兼容225/56和g87a预算失败保留；R4旧入口要求PS5.1/历史DLL，未运行、不切换。
- g96在g95候选上做512弹/波、15秒Allocation对照，真实FAIL_NATIVE/childExit1：
  A心跳670停，两端均WAIT native floor 1，无projectile-case.json，专项未开始。
  不能判断创建延迟改善；g73旧候选客机p99 25.3564ms/2长帧及峰511失败仍未销账。
  g58/g70/g74同类停滞保留，不原样重复、不将Allocation开关相关性当因果。
- g97离线读取已有A/B转储，未重跑游戏。A主线程在Unity等待，图形线程在
  D3D11资源Map经AMD驱动等待；B图形线程在D3D11/DXGI Present等待。
  这是等待症状，不是屏障代码或驱动根因确证，也不证明B独立死锁。
  A转储122线程都有栈，现有WinDbg/CDB可用；OMP的“无栈、无调试器、必须重跑”
  结论未采纳，不恢复这项已完成的转储核查。
- g99/g99a增加受限single诊断入口，默认不变，Offline/Performance拒single。
  真实AST/门禁/回执测试67/0、既有清理回执5/0；大小写及子作用域失败过程保留。
  g100仅改线程，当前候选完成512弹乘5波的Allocation专项，没有复现载入停滞；
  内层PASS，外层仍REVIEW_REQUIRED，默认Performance/关闭资格均false。
- g100源/收2560、创建2557，收到至创建p50=55.19ms、p95=133.27ms、max=137.61ms，
  最多8帧，末尾观测积压0；源短寿命1/1/4帧的三个ID均收到删除，具体销毁原因未知。
  实际峰A1021/B738且有波次重叠；与g73旧p95=1000.46ms仅作参照，
  线程和实际负载不同，不能将降幅全部归因代码，更不是首帧可见或几何验收。
- g100 A/B的p99=32.9771/25.7787ms、max=87.9760/74.7117ms，
  仍有3/2帧超过50ms，GC0=1/2；B两长帧均跨GC。
  包含式heap观察不能相加或当线程分配量，single+Allocation不替代默认线程独立Performance。

[弹幕实例台账](projectile-inventory.md)已登记55待调查分类、20字段、7源码确认记录，
各绑定#30至#36及独立源码小用例；#33新增独立三资源专项，实际PPtr确认bigBullet
指向10x10_enemy_projectile_dark。Prefab speed7/range1000，弹库保存speed9/range100，
但OverrideProjectile=0，不算生效覆盖；单攻击/组件/精灵证据已进入20字段。
g102正常PASS_RESOURCE_ONLY、缺根路径负控exit1、源码接线26/0、台账自测12/0。
资源核实1，原生驱动尚未实现，原生/压力/完成均0。
5玩家候选及6自编诊断不计入原版确认分母，完整游戏分母未知；本轮未扩大覆盖分母。

即时清理：g91/g92/g93分别76605 -> 5656B、76822 -> 5593B、58903 -> 6779B；
g94原测试480308 -> 42623B（用途元数据另2305B），g95 Temp3956319 -> 0B；
g96 native21322961 -> 3047927B，128删除项不存在、74保留项哈希不变。
g97两份必要栈报告182091 -> 182091B，无重复运行副本；OMP越过只读边界生成的
两个临时文本已核不存在，峰值字节未记录，不称从未产生输出。
g100 native23257174 -> 4533002B，156删除项不存在、88保留项核同；
两游戏已退出，5正式文件前/后/当前一致，存档changed/missing=0、
added8/metadataChanged3均在Analytics，保留失败标签及16088513B必要备份，不称隔离成立。
创建分析另8270B；g102资源/统计测试0B产物，源码接线只保留4578B结果。
当前Run run_a5c1301bff29六个OMP Dispatch均已结算、释放及ack，无待结算工作者。
旧BLOCKED未动。
精确身份、全部失败及清理范围见[#23当前记录](issue23-projectile-motion-20261015.md)
和#25评论1118至1130（1124的UXGI为DXGI笔误）、#33资源专项记录。

下一步利用g100现有heap/frames定位剩余长帧与创建成本，补源短寿命/首帧可见的定向观察；
默认线程Map/Present等待和独立Performance仍开放，不把single成功当修复、不原样重复。
#33资源确认后接入真实WaveBullet原生专项，再扩展其他特殊弹和高级特效。
下方历史检查点不覆盖本节排期，Goal和相关Issue保持开放。

## 2026-10-15：g47 实机失败已收尾，优先 #23 弹幕跳变

用户新报队友弹幕来回跳动/瞬移、客机敌弹阵列与主机不一致，已建
[#23](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/23)，
优先于 #17 后续反射边界审查；完整 Goal 不缩小，长期实机授权继续适用。
g46 活跃候选 `950E0433…591D5` 完整编译并绑定 386 输入；g47 四端原生运行
实际退出 1，首层各清 4 战斗房后 A 倒地，其余端进入恢复保护被正常伤害门拒绝，
0 换层，不是两层或反射验收。详情见 #17 评论1016及
[弹幕跳变当前记录](issue23-projectile-motion-20261015.md)。
四端已退出，5项正式文件未变；存档审计的增删/元数据变化仅在 Unity Analytics，
没有观察到 Slot 内容变化，但不构成隔离证明。必要备份16089684B保留。
本轮 build 删除450可再生文件67916038B，83125533B降至15209495B；
保留弹丸/时序及最小失败证据、配置/恢复状态，local候选和旧BLOCKED不动。
下一步按同一弹丸逐帧取证后限定修复，不把静态线索或随机截帧当已定因。

## 2026-10-15：全项目实机授权与 g45 构建核验

用户已授予所有 Issue 及后续会话按需实机测试的长期授权，不再逐轮询问；
旧禁止游戏/Unity/Wwise语句仅为历史。见[实机测试授权](NATIVE_TEST_AUTHORIZATION.md)。
存档豁免、必要备份/改动审计、进程归属、清理及验收边界保持。

#17评论1005核验原会话已完成的g45，未重复编译：301源码/7999122B、63PNG、
17引用，compiler/wrapper退出0，私有候选3895296B，运行后临时4文件3952521B清零。
仅留438111B结果，候选未保留，正式插件与共享build产物未变。
预登记误把外层PS7.6.7当子进程；实际指定路径为PS7.6.5，三阶段身份一致，
其余385输入与预登记及当前盘一致，不声称386项完全匹配原计划。
这不是原生验收。下一步生成活跃私有候选并运行当前多端原生检查，
继续#17反射实测、早prefix重入及容量/终止；完整Goal不缩小，A/K2不重开。

## 2026-10-15：g44原16父形状与栈平衡通过

#17评论996/998：同源码完整16/0，compiler=0/fixture=0/runner=0。
原15项PASS保留，g39晚finalizer反例在原断言下通过：
outerCalls0/innerCalls1/finalizerCalls1，外层remove/postprocess均0，不再借内层成功结果。
完整卸载后调用栈为空，元数据/安装/卸载及owner零残留成立，无capture异常。
115记录/78唯一路径独立核同，8文件501329B未变，464559B生成物清理BLOCKED，未绕过。
g41正常47/0→g42正常225/0→g43原3反例→g44原16项完成有界离线复核；
不是完整A线、Unity原生或玩家可见Goal完成。当前全量构建、更早第三方prefix重入、
账户容量/终止及原生终验仍待覆盖。无游戏/Unity/Wwise/部署，A/K2不重开。

## 2026-10-15：g43当前原3退休反例匹配

#17评论991/993：同源码231/3、228 PASS，三失败与g37逐字同序，
客户端等待授权项保持PASS；compiler=0/fixture=1/runner=0，真实回执仍FAIL。
113记录/78唯一路径独立核同，8文件473587B未变、433327B生成物清理BLOCKED，未绕过。
当前正常47/0、225/0及原3反例顺序门完成，下一步原16父形状及栈平衡；
g39尚未复跑，完整Goal开放，无游戏/Unity/Wwise/部署，A/K2不重开。

## 2026-10-15：g42单prefix同源码正常native225/0

#17评论986/988：继g41正常47/0后，未改源码/测试/runner，正常native225/0，
compiler=0/fixture=0/runner=0，无capture异常。113记录/78唯一路径独立核同。
真实Start/Complete为PASS；CLR/Harmony和Unity替身，不是原生验收。
8文件472453B未变，433327B生成CS/exe清理BLOCKED，其余39126B为必要记录，未绕过。
下一步当前原3退休反例，再原16父形状及栈平衡；g39仍未销账，完整Goal开放，
无游戏/Unity/Wwise/部署，A/K2不重开。

## 2026-10-14：g41单prefix候选正常客户端47/0

#17评论980/982/983：移除额外观察prefix，原权限prefix建立记录，早取消由早finalizer
补记录并写回ref __state，晚finalizer不再从栈顶猜所属调用；原冻结47项正常47/0。
compiler=0/fixture=0/runner=0，单prefix合同及主授权用例通过。
153记录/78唯一路径核同，Temp436150B到0B，local四文件76504B为必要记录。
g40失败不改写，g39尚未复跑；下一步同源码正常225/0、原3反例及原16父形状。
不外推任意更早第三方prefix重入，无游戏/Unity/Wwise/部署，完整Goal开放。

## 2026-10-14：g40调用栈候选正常客户端47/1，不接受

#17评论974/976/977：新增观察prefix及逐线程调用栈后，正常BUSINESS完整47/1，
compiler=0/fixture=1/runner=1。唯一失败为产品prefix数量2而非冻结合同要求的1；
其余46项PASS，但主授权用例在数量检查处提前失败，不称该用例业务通过。
不改冻结47项，不换owner隐藏额外钩子，不跳跑后续门，g39反例仍未销账。
153记录/78唯一路径核同；Temp436205B到0B且根目录不存在，
local六文件80017B为输入、结果、真实回执和最小失败日志，无CS/exe残留。
候选只作失败留档；下一步调整单prefix的逐调用记录，修后从正常47项重新开始。
无游戏/Unity/Wwise/部署，不重开A/K2，完整Goal开放。

## 2026-10-14：g39晚finalizer重入反例16/1

#17评论968/970/971：只加一条after-owner晚finalizer直接反射反例，产品及原15断言不改。
原15项保持PASS；新增失败，compiler=0/fixture=1/runner=1，完整16/1。
外层body0、内层body1、晚finalizer1次，外层却执行remove/postprocess各1；
父scope收尾发布槽被后续内层成功覆盖已实测，不能仅靠Priority.Last保证调用归属。
安装/卸载完整，无capture异常；78唯一路径核同，8输出501086B未变，
464047B生成物清理BLOCKED，未绕过。下一步入口绑定独立调用并用逐线程栈保留嵌套身份，
父scope只消费自己的记录；修后重新执行固定顺序门和原16项。
完整Goal开放，无游戏/Unity/Wwise/部署，A/K2不重开。

## 2026-10-14：g38独立父形状15/0，原两条失败已覆盖

#17评论963/965：原9用例与新增6对照全部通过，compiler=0/fixture=0/runner=0。
Range授权后处理1f及客户端/主机damage97通过，取消本体的尾部不再执行；
Sword、相邻取消、双向嵌套、同scope直接嵌套及吞body异常对照均通过。
Cecil元数据、安装、卸载及owner零残留成立，无capture异常；115记录/78唯一路径核同。
8文件498483B未变，461999B生成物清理BLOCKED，未绕过。
连同g35正常47/0、g36正常225/0、g37原3反例，构成当前源码的有界离线回归，
不是完整A线/Unity原生或玩家可见Goal完成；晚finalizer重入、容量、终止及多端边界继续审查。
无游戏/Unity/Wwise/部署，A/K2不重开。

## 2026-10-14：g37新尾部源码原3退休反例匹配

#17评论958/960：同源码退休审查231/3、228 PASS，三条失败与g31逐字同序，
已修复的client-execution-waits-for-grant仍PASS。compiler=0/fixture=1/runner=0，
result和真实完成回执均保留FAIL，不是业务全绿。110记录/76唯一路径独立核同。
8文件473075B未变，432815B生成物清理BLOCKED，未Prepare/Apply或绕过。
新源码47/0→225/0→原3反例顺序门完成，下一步独立父形状原9+6；完整Goal开放，
无游戏/Unity/Wwise/部署，不重开A/K2。

## 2026-10-14：g36同尾部源码正常native225/0

#17评论953/955：继g35正常47/0后，同源码正常native225/0，compiler=0/fixture=0/runner=0。
75依赖与35直接输入共110记录/76唯一路径独立核同；没有capture异常，冻结客户端不改。
真实Start/Complete为PASS，仍为CLR/Harmony/Unity替身，不是原生验收。
清理BLOCKED：8文件471941B未变，生成CS/exe432815B受阻，其余39126B为必要记录，未绕过。
下一步当前原3退休反例，再独立父形状原9+6；完整Goal开放，无游戏/Unity/Wwise或部署。

## 2026-10-14：g35新尾部候选正常客户端47/0

#17评论947/949/950：反射每次调用使用独立__state记录，早观察失败、晚发布到所属父scope，
尾部一次性消费该调用结果；Host可复用权限账目与实际调用完成分开。Range授权后处理改为1f。
冻结47项正常47/0，compiler=0/fixture=0/runner=0；75实际输入及3个额外只读输入核同。
Temp435638B到0B，local4文件76504B保留身份、结果和真实回执；成功日志只保留身份。
独立父形状新增6对照尚未编译/运行，不能据此宣称g34两反例已解决。
下一步同源码正常225/0、当前原3退休反例，再独立父形状；完整Goal仍开放，无原生或部署。

## 2026-10-14：g34修正夹具接线，剩余两项产品尾部失败

#17评论941/943/944：仅父形状夹具两端绑定真实业务处理器，沿用Finalizer优先卸载并核零残留。
原9用例断言、产品和冻结47项不改；compiler=0/fixture=1/runner=1，完整9/2。
Range/Sword均实际完成两次授权，bodyCompleted/confirmed=true，applied=2、inbox清空；
Sword逐颗slash及不重放外部工作通过，Range次数正确但scalar/final-damage断言仍失败。
取消本体0次却执行尾部的问题保留。安装/卸载完成且无capture异常，不改写g33失败。
当前78唯一路径独立核同，8文件490959B未变，生成CS/exe454319B清理BLOCKED，未绕过。
下一步限定产品逐调用尾部门禁和Range后处理参数，随后重过正常顺序门及父形状反例；
完整Goal开放，不重开A/K2，不执行游戏/Unity/Wwise或部署。

## 2026-10-14：g33拆分授权、取消尾部与卸载失败

#17评论937/938：仅两测试文件加只读账户和阶段取证，产品及原9项断言不改。
compiler=0/fixture=70/runner=1；观察6 PASS、3 FAIL后卸载异常，checks=null。
Range/Sword各2请求停在hostInbox，grant/consumed/bodyCompleted均false，尚未进入授权尾部；
取消用例反射本体0次，却执行池移除及后处理，尾部门禁缺口已实测。
安装和取消钩子卸载均完成；产品卸载仅BEGIN，完整异常末层仍为
`Parameter __runOriginal does not contain a valid index`，不是安装异常重现。
78唯一路径当前输入独立核同；清理BLOCKED，8文件492504B未变，其中生成CS/exe453807B。
下一步先修夹具业务处理器接线和依赖卸载顺序，再验证实际授权尾部；冻结47项不改。
主审继续，不重开A/K2，不执行游戏/Unity/Wwise或部署，完整Goal开放。

## 2026-10-14：新会话接管 g32 失败检查点

已读取指定会话 `01a135a4-ef82-78d0-ab37-1f11094644c3`，并以实时远端及
#17 评论932接续。g32四测试与四文档先按失败WIP归档；8输出483637B与#931全数核同。
冻结客户端及仓库源码未变；#930的78输入有40项Windows .NET编译器/框架身份不同，
其余38项核同，原因与变化时点未知。当前PowerShell为7.6.7；历史清单不改写，
新轮次须重绑当前环境。此轮未测试或删除，新增输出0B到0B，旧清理BLOCKED保持。
主审按#846授权继续父形状失败诊断，不重开A/K2、不执行游戏/Unity/Wwise或部署。

## 2026-10-14：g32父方法形状发现新失败，候选未接受

#17评论929/930/931：新增独立ReviewParentShapes模式，普通兼容夹具和冻结47项不改。
Cecil只读当前游戏Range/Gun签名、计数、池/后处理和SlashId尾通过，真实产品钩子已安装；
观察到6条PASS、3条FAIL，随后卸载抛异常，无完整摘要，checks=null。
compiler=0/fixture=70/runner=1；4层真实异常链末层为
`System.Exception: Parameter __runOriginal does not contain a valid index`，前三层为
`HarmonyLib.HarmonyException: IL Compile Error (unknown location)`，不是历史安装异常重现。
两批量授权尾部及取消反射用例失败，先补阶段/状态取证，不凭笼统失败直接改产品。
37直接输入与运行前78输入联合115条/78唯一路径核同；清理BLOCKED，8文件483637B未变，
临时CS/exe451247B仍在，未Prepare/Apply或绕过。完整Goal开放，无游戏/Unity/Wwise/部署。

## 2026-10-14：g31当前原3退休反例精确匹配

#17评论924/925：同g29/g30源码退休审查231/3，228条PASS，原3条反例逐项核同，
已修复的`review-require-client-execution-waits-for-grant`仍PASS。
compiler=0/fixture=1/runner=0，result和真实完成回执仍FAIL，不称业务全绿。
110条输入记录/76唯一路径核同；8文件472657B前后未变，临时CS/exe432303B
清理BLOCKED，没有Prepare/Apply或绕过。g28传输69/0及g29正常47/0、g30正常225/0
构成本次源码的离线回归证据，不是完整A线或玩家可见Goal完成。
下一步继续Range/Gun真实夹具形状、账户容量与终止边界；不执行Unity/Wwise或部署。

## 2026-10-14：g30同源码正常native225/0

#17评论919/920：继g29正常47/0后，正常native225/0，compiler=0/fixture=0/runner=0。
35直接输入与g29的75完整依赖基线联合110条/76唯一路径独立核同，冻结客户端未动。
真实Start/Complete为PASS，但仍为CLR/Harmony/Unity替身，不是Unity原生验收。
清理BLOCKED：8文件471525B前后未变，临时CS/exe432303B仍在；
没有Prepare/Apply或绕过删除。下一步同源码当前原3退休反例，再剩余A线边界。
不以两个正常离线门通过关闭完整玩家可见同步Goal。

## 2026-10-14：g29新传输源码正常客户端47/0

#17评论914/915：继g28传输69/0后，同源码正常客户端47/0，
compiler=0/fixture=0/runner=0，没有TraceEntry/InstallOnly/ExpectFailure，冻结47项未改。
75输入独立核同，源/进程/EOF/关闭围栏完整；Temp435126B到0B且独立确认不存在。
local4文件76514B保留结果、输入身份和两真实回执；成功日志依原规则只保留身份。
下一步同源码正常native225/0，再当前原3退休反例，逐轮闭环。
本轮不等完整A线或玩家可见Goal完成，没有Unity/Wwise、游戏或部署。

## 2026-10-14：g28传输69/0，继续新源码顺序复核

#17评论908/909/910：业务处理器全部缺席时保留可执行队首，已有处理器明确拒绝
仍按原终态消费；共享预算、Grant回调前消费及Snapshot/LeaseQuery背压语义不变。
原66项及新增迟到注册、明确拒绝、回调移除处理器三项均PASS，正常69/0，
compiler=0/fixture=0/runner=0；7项AST接线不等父dispatcher实跑。
97条输入记录/81唯一路径按本轮身份核同，冻结客户端未改。
清理BLOCKED：9文件173558B未变，临时CS/exe152983B仍在，没有Prepare/Apply或绕过。
下一步按新源码复核47/0、225/0和原3退休反例；A线及完整玩家可见Goal继续。

## 2026-10-14：g27传输66/1，业务队首保留未通过

#17评论902/903/904：既有Transport runner已接入真实Start/Complete，正常66/1，
compiler=0/fixture=1/runner=1，新增有界重入、非Grant重入拒绝及异常恢复三项PASS。
唯一失败为`transport-snapshot-does-not-consume-executable-head`：
未安装业务处理器时Grant仍被消费，后面的Snapshot越过了可执行队首。
不改旧断言；下一步区分处理器缺席与业务明确拒绝，再验证完整传输套件。
97条输入记录/81唯一路径独立核同，清理BLOCKED，9文件169675B未变，
临时CS/exe148887B仍在；没有Prepare/Apply或绕过删除。
此前正常47/0、225/0及原3退休反例不改写，当前传输候选未接受，完整Goal继续。

## 2026-10-14：g26恰好原3退休反例，继续传输回归

#17评论897/898：当前源码退休审查231检查/3失败、228条PASS，
compiler=0/fixture=1/runner=0；结果及完成回执均保留真实FAIL。
三条失败恰为注册Host未停止、关闭endpoint被遗忘、同对象可重新注册；
已修复的client-execution-waits-for-grant明确PASS，不恢复旧231/4口径。
76唯一路径独立核同；清理BLOCKED，8文件472659B未变，临时CS/exe432303B仍在。
47/0→225/0→原3反例的离线顺序门已完成，完整A线及完整Goal并未完成。
下一步给现有Transport runner补真实生成回执，再运行已新增的有界重入回归。

## 2026-10-14：g25正常native225/0，清理受策略排除

#17评论892/893：继g24正常client47/0后，同源码正常native225/0，
compiler=0/fixture=0/runner=0；补充首查时序断言实际通过，225计数未改。
35直接输入及g24的75输入基线共110条/76唯一路径独立核同，冻结客户端未改。
本轮local8文件471525B前后不变；其中CS/exe共432303B被现有
ACTIVE_ISSUE17_EXCLUDED规则排除，清理记BLOCKED，没有Prepare/Apply或绕过删除。
下一步当前原3退休反例，再独立Transport回归；native仍是CLR/Harmony替身，
不是Unity原生或完整玩家可见同步验收，完整Goal保持开放。

## 2026-10-14：g24正常客户端47/0，继续native与退休门

#17评论887前置、888结果：正常BUSINESS模式47/0，compiler=0/fixture=0/runner=0，
没有观察器、InstallOnly或ExpectFailure。每次新调用使用新账户，未确认报告独立保留；
客户端事务ID与每投影连续投递序号分离，确认继续清理重传状态。冻结47项未改。
75输入独立核同，Temp435126B到0B；成功日志按原runner规则未复制到local，
只保留结果中的原日志身份。local4文件76512B为结果、输入身份及两真实回执。
客户端离线门已通过；native225项、当前原3退休反例和新增Transport回归尚未运行。
跨投影报告容量、完整原生及玩家可见同步终验仍未覆盖，不据此关闭#17或完整Goal。

## 2026-10-14：g23正常47/2，记录分离候选未接受

#17评论883：嵌套已越过request空引用，现失败于两投影事务键相同；
`two-reflections-keep-their-own-adopted-results`回归，旧报告引用未得到自己的确认。
新调用仍复用旧报告对象、transactionId仍沿用每投影投递序号，下一步分别修正。
compiler=0/fixture=1/runner=1，无观察器，无CAPTURE。冻结47项不改，不运行后两套。
75输入核同，Temp434983B到0B，local6文件80710B保留两个活跃失败，完整Goal仍开放。

## 2026-10-14：g22确认调用记录被重传收尾清空

#17评论878：只读诊断47/1，48行原结果与g21逐字同序。12挂点/55观察无fault、
无截断；真实NullReferenceException来自冻结用例的方法，两个body均完成且已确认，
但两个账户request/applied均为空。下一步分离完成调用记录与可变重传跟踪，
保留调用证据，同时保持确认后清理重试状态的原语义；冻结输入不改。
75输入核同，Temp483608B到0B，local6文件179425B保留。未通过正常47/0，后两套未运行。

## 2026-10-14：g21有界重入候选仍47/1，待定位空引用

#17评论873：正常client唯一失败仍在嵌套用例，原文为“未将对象引用设置到对象的实例。”
compiler=0、fixture=1、runner=1；用例内部捕获异常，当前无CAPTURE链，不能推断抛出位置。
传输候选允许Grant回调内嵌套，并共用8入站/8发送预算，尚未接受；
新增3个独立Transport回归未运行。下一步用只读观察核实实际方法和账户收尾状态。
75输入核同、Temp433125B即时清零，local6文件80008B保留。冻结输入不改，后两套未运行。

## 2026-10-14：g20已建立内层独立账目，仍卡在嵌套执行

#17评论868：首次发现调度修复后正常client仍47/1，但原innerAccountOwn断言已通过。
唯一失败改为内层调用未在外层body内完成；不是整个用例已通过。
主审继续核查传输Tick的全局busy早退及入站消息消费顺序，不能直接删除重入保护，
须保留一次消费、共享工作量上限和快照/租约查询背压。冻结客户端未改。
compiler=0、fixture=1、runner=1，75输入核同；Temp432672B已清零，
local6文件80126B保留当前失败证据。补充租约断言尚未经过native门执行，后两套仍未运行。

## 2026-10-14：g19坐实首次租约查询延迟，正常仍47/1

#17评论863：12挂点、43条实际观察，原48行结果与正常g15逐字同序。
第二投影在10.15的两次Queue均被全局间隔挡住，10.2才发出nonce2；
主机虽回复Available，客户端先执行排在前面的外层授权，嵌套接触仍无租约，
直到外层返回后才接受第二租约。下一步分开首次发现与已尝试对象的重试节流，
保留原每tick4项、窗口和所有对象/通道/权限门，不改冻结输入或硬编码夹具时间。
compiler=0、fixture=1、runner=1，47/1不是业务接受；75输入核同，
Temp464798B即时清零，local6文件147785B保留时序证据。原生及后两套未运行。

## 2026-10-14：g18恢复原47/1，第二投影缺少租约

#17评论858：观察postfix改为显式按值参数后，原47项及摘要48行与正常g15逐字同序，
仍只有嵌套独立账目失败；compiler=0、fixture=1、runner=1，不是正常47/0。
19条有效观察显示第二投影id2在外层回放中被Classify判为Unavailable，尚无租约，
因此没有走到Forward创建自己的pending。产品和冻结客户端未改，不再凭猜测放宽回放门。
下一步核查真实租约查询/回包时序；静态浮点差值不足以单独证明运行根因。
75输入核同，Temp443400B即时清零，local6文件109622B保留当前问题与正常对照证据。
原A及K2均不重开；主审继续直接实现，完整Goal与后续验收顺序不变。

## 2026-10-14：g17观察器产生干扰，尚不能用于产品定位

#17评论853：g17 TraceEntry编译通过，但为47/26，compiler=0、fixture=1、runner=1。
原产品与冻结输入未改；正常基线仍g15 47/1，不能将26项失败当成产品新增回归。
9挂点和完整END只证明记录闭合；ReadFields返回true却观察到owner=null，
疑似观察回调的Harmony `__args` 回写干扰out/ref。下一步主审改显式按值读取，
以新目录对照原47项结果，仍不运行native或退休后门。
Temp438448B已即时清到0B，75输入核同；local6文件101247B保留当前问题证据。
用户授权的原A停止及页签关闭已执行，Dispatch最终failed/process_exited；
这是会话终止状态，不改变#17功能结论，不再等待原A本人成功交付或重开任务。

## 2026-10-14：g16诊断编译失败，未执行夹具

#17评论848：主审新增观察器的 `object` 到 `Projectile` 参数及Harmony旧重载导致
CS1502/CS1503/CS0619；compiler=1、runner=1、fixture未启动、checks=null。
没有观测到实际拒绝点，不称0/0或47/1。Temp已即时清理25976B到0B，
75项输入独立核同；local保留5文件75559B作为当前缺陷证据。
两测试和四文档按失败WIP归档，下一轮修正诊断接线后换新目录，不改冻结输入。
最新正常仍g15 47/1，native和退休后门未运行；主审继续按用户授权直接实现。

## 2026-10-14：用户授权主审接手A，转入直接实现和独立验证

#17评论846/847记录新授权和g16运行前范围。用户明确允许主审自行完成A任务并调整Goal；
此前“产品必须交原DSH、连续12次余额耗尽才可自行实现”的限制已被此次授权覆盖。
完整玩家可见同步Goal不缩小，不新增/重启/轮换DSH。A的编辑权限已撤销，
`msg_c373c218642b`只要求停手及只读交接；提醒回合出现上游502，尚无已读/交接回执，
不能写成已本人结算。其上一完成回合已声明停止编辑，主审核同候选后接手。

主审已修正现有两文件TraceEntry观察器，尚未改产品或冻结客户端夹具。g16仅诊断：
真实原47项一次执行、只读原调用返回/参数和字段、独立Harmony owner、平衡接触与replay、
真实截断及任何验证失败前保全，不把诊断通过称正常client47/0。
后续仍以正常client47/0、native225/0、当前原3条退休反例为序；
未满足前门不推进后门。K2已结算且按用户授权关页签，不重开。

## 2026-10-14：TraceEntry首版未接受，K2页签按用户授权关闭

从 `bbb42c9975dc04dc5a585d21f8a086ed199c7975` 接续，#17评论843/844记录两文件
观察授权与首版静态复核。首版只输出五个方法名和返回值，未关联用例、Contact、
投影id及对象/lease/pending；依赖解析顺序和缺摘要前保全观测也未完成，因此未运行。
原A已实际读取 `msg_9e5656776d05` 并继续静态编辑，不能将报告文字当作落盘或通过。
主审未改产品、冻结客户端或测试输入；最新正常仍g15的47/1，后两套未推进。

用户另明确授权直接关闭原K2页签。close返回 `ok=true`、`closeMode=tab`、
`ptyKilled=false`；show为未连接、不可写、orphaned，退出原因 `operator_close`，
终端列表已无原handle。未使用worker-release，不重开已settled的K2或三Host验收。
这覆盖下文旧“保留终端”状态，不改本人结算与功能接受的历史事实。

本轮无编译、套件、诊断产物或删除，新增测试输出0B到0B。g14/g15最小证据继续保留，
完整玩家可见同步Goal仍开放；真实Range/Gun元数据的只读核验不等于原生验收。

## 2026-10-14：g15正常client仍47/1，双门候选未解决独立嵌套账目

从 `324a07dd7337f43b2857b1c623fc604ad61c1e6d` 接续，#17评论837/838分别为
运行前登记和主审结果。原A仅改Native中两处全局replay拒绝，主审独立正常client
得到47/1，compiler=0、fixture=1、runner=1。唯一失败仍是
`The nested contact did not open an account of its own.`，test.log与g13逐字节相同。
本轮不能接受为修复，也不推进native或retirement；g14仅安装通过的边界不扩大。

75项输入独立重算无变化，冻结客户端及五个归档测试未改。候选Native为128616B/
47DEC394782CCDBB4745C19B99FBEA4B2D405289D0B356067B765552813C2DF2，
本轮与四份当前文档原样归档为失败WIP，不代表业务验收。capture无异常，历史
InvalidOperationException真实Message仍未知；具体结果及身份见主审独立记录。

真实Start/Complete核同，原runner即时清理排他Temp419310B到0B，目录及两子进程
均已不存在；local保留6文件79829B到79829B，用于当前失败、输入、回执及最小日志。
没有额外local删除、Prepare/Apply、游戏/Unity-Wwise执行或部署。原A继续在同
Task/Dispatch定位第二颗投影创建pending前的实际拒绝点，候选先审后测；K2不重开，
外部a22不重复归档，完整玩家可见同步Goal仍开放。

## 2026-10-14：g14仅安装诊断通过，A五个测试载体归档为WIP

从 `f172b2bae7a188da22afb3a2e546b7cadee7f3f0` 接续，#17评论831记录主审独立
g14结果：`PASS_INSTALL_ONLY_DIAGNOSTIC`，compiler/fixture/runner均0、checks=null。
真实InstallProjectileHooks在CLR替身上完成，75项输入重算无变化；不是业务0/0、
游戏IL或Unity/Wwise原生验收。没有捕获异常，历史InvalidOperationException真实
Message仍未知。g13正常client仍47/1，独立嵌套账目未修，完整Goal继续开放。

本轮把五个A测试载体连同四份当前文档原样归档为WIP，精确字节/SHA及Git blob见
主审独立记录。未改测试字节；独立native runner只过静态/语法门，捕获失败分支与
正常client/native/retirement本轮均未运行。旧专项报告仍待审，无关工具不纳入。
不重复外部a22的55路径，不重开已本人结算并保留的K2三Host。

g14的真实Start/Complete已核同。既有runner即时清理排他Temp副本416517B到0B，
主审核目录及两子进程均不存在；local保留6文件77103B到77103B，均为当前活跃
诊断的结果、输入身份、两回执及最小日志，没有额外local删除或Prepare/Apply。
下一步在该证据之上由原A继续真实Range/Gun形状及嵌套账目，候选先审再独立验证；
冻结client47/0、native225/0、当前源码原3条退休反例的顺序和全部验收边界不变。

## 2026-10-14：已接收外部非A非K2的WIP归档

用户通知的 `a22fceabdb01f1369e4d98fa63d57f8df324a187` 已fetch并核实
HEAD=origin/main；直接父提交为本会话 `69dbc3ff0ff0214ab178153149481d855d604e05`。
主审独立核到72文件、28451增/418删、机制清单夹具18文件，唯一src为
`src/EtgMultiplayerRoomVisibilityDiagnostics.cs`；四份当前文档在父/子提交
blob均未变，#17载体未包含。仓库检查PASS：2223文件/73858968唯一blob字节。
#4评论812集中登记，关联#4/#6/#8/#9/#11/#13/#14/#21/#22。

这是外部WIP检查点，不是新测试或验收，不改变任何Issue计数或状态。
不重复暂存或提交原55条显式路径，不reset、覆盖或rebase；后续在该提交之后追加。
#17五个测试WIP与专项记录仍由本线处置，无关工具不纳入；K2既有接受不重开。
原A随后修正版两runner已通过只读语法检查，独立安装诊断尚未运行。
本次无新增测试输出、删除或部署，新增占用0B到0B，完整Goal不变。

## 2026-10-14：原A安装诊断控制流已交，语法门尚未通过

当前基线为 `725f8b60bf5ea3a1b37c44e504a3c9c380fa7d7c`；K2四载体已原样归档，
本人结算与终端保留不变，不重开。#17评论799/800记录原A捕获候选的静态复核。
outer异常链、真实截断、缺摘要前保全capture、真实InstallProjectileHooks仅安装
路径、原异常rethrow、AssemblyResolve、模式互斥、公共输入核验及完成回执接线
已落，但最后一版两个runner均被只读PowerShell解析器拒绝：
`哈希文本中不允许重复的键“checks”。`

主审已将重复初始化及诊断执行标志必须有真实证据的问题交回原A，
消息 `msg_64878e7869cd` 已在pwsh-712实际读取；不以投递回执推定阅读。
候选尚未接受，未编译或运行诊断；四文件身份及已修控制流见主审独立记录。
冻结客户端及两个产品源身份未变，最近正常g13仍47/1，真实历史安装异常Message
仍未知。完整玩家可见同步Goal、原生四端及发布门继续开放。

只读核验正式磁盘 `BepInEx/plugins/EtgMultiplayerMod.dll` 为3824640B，
SHA256=`0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293`，
不是旧V47预发布DLL身份；本轮未修改或部署，不沿用旧文档中的正式插件身份结论。
本轮无新增测试产物或删除，新增占用0B到0B，未执行Prepare/Apply。

## 2026-10-14：原样归档K2三Host的已接受载体

在 `d53618aa34c4c3ecfcb4ce72ffe9896e70bb6960` 基线上，按#8评论791登记的范围，
原样保存三Host runner及 `tests/CannonbalrogSmokeCaptureTests.cs`，共四个文件。
主审逐个核对现盘与已接受轮次留存输入的SHA256一致，未编辑这些载体，也未重跑K2。
精确字节、Git blob、接受输入路径及边界见主审独立记录本轮条目。

沿用Cannon第6轮611/0与254个变异、Demon第3轮564/0与256个变异、
Mine第3轮721/0与247个变异的既有离线结论；本次只补Git归档，不新增验收。
Mine等效生成前回执的用户接受及格式缺口不变，V04/S2仍未验；K2已本人结算，
终端保留，不再派新任务。未声称当前所有源码输入与旧轮一致或干净克隆已重测。

原A第三增量仍未静态接受。主审已发 `msg_adf0c1ba0551` 与 `msg_1e22aa800463`，
A在pwsh-694实际读到二者；继续四文件内的捕获修补和真实仅安装模式，仍禁止自测。
真实安装异常Message仍未知，最近正常client仍为47/1，完整玩家可见同步Goal不缩小。
本次没有新增测试输出或删除，新增测试占用0B→0B；旧输入、结果和回执保留作身份依据。

## 2026-10-14：K2本人已结算，A第二增量仍未静态接受

在 `80132886a3e2f4399aa244804f5a5523cd5f6213` 基线上，原K2本人
worker_done `msg_3c5b267d7f9e` 已获运行时接受；原Dispatch为completed，
worker为succeeded/settled。主审核对合同与身份后保留终端，再ack完整收件页；
没有代结算、释放、重跑或给已完成者派新工作。#8评论782记录详情。
三Host既有接受及Mine等效回执边界不变，V04/S2仍是未验WIP。

A的outer异常链和入口截断标记已落；两runner仍有缺失/重复标记被误判、
截断原因未解码及部分层证据未及时挂入的问题，且仅安装模式尚缺。
#17评论783与 `msg_9d1110baeb60` 已反馈原A继续四文件静态修补；
没有解除禁止自测的限制。g13仍47/1，真实异常Message仍未知。
本轮仅协调、静态审查与文档；新增测试占用0B到0B，无新增删除。
原A尚未结算，完整玩家可见同步Goal、原生四端和发布门继续开放。

## 2026-10-14：第6代主审已正常接管，原A恢复窄捕获候选

接管基线为 `0ecd8f2e28c54942571619903ccb740c7bc17561`，fetch后与
origin/main一致；前述28文件代码检查点已确认，不重做归档或覆盖其余WIP。
本会话真实身份 `term_791120cf-985c-437e-a9a6-4c4b31dd54b1` 已正常
run-use原 `run_d6efcfa69096`，consumer_generation=6、legacy=0。
未冒用旧主、未创建Run、未新增或重启DSH。#17评论776记录本轮范围。

原A在真实工具调用pwsh-686中读取 `msg_9a2706405ee2`，恢复范围仅为
CallerTests、NativeTests和client/native两个runner的捕获接线，候选先主审；
禁止A编译、内存诊断及任何自测，不改产品、夹具业务、断言或冻结客户端。
独立安装诊断须只调真实提取的InstallProjectileHooks，真实异常未重现时据实记录。
接管时g13仍47/1，真实InvalidOperationException的Message尚未知，不能记成通过。

K2三Host沿用#8评论760/763的接受结论，不重跑、不补录旧回执。
原A/K2的Task均未有accepted worker_done，资源仍user_owned/retained；
功能接受不等于Task结算。完整玩家可见同步Goal、原生四端及最终发布门仍开放。
本次仅协调/静态读取/文档，无新测试产物或删除，测试占用0B到0B。
身份、失败边界与恢复消息见独立记录同日“第6代主审接管”节。

## 2026-10-14：28文件工作检查点已提交，未做新验证

按用户最新优先级，先把指定5项未跟踪测试与23项已修改src源码原样入库。
代码检查点：`46fdee42b45ba5b990cb3cd8e3e2cd0f6dfcd6d6`；
父提交：`07c84d7aa1831da0f0e16729ca92b14e3ff8e3f1`。
这解决了指定成果仅在工作区磁盘上的风险，不表示实现已经完成或验收通过。
#17评论769、#4评论770为本次归档记录。

5项新跟踪文件为 `tests/ProjectileReflectionClientAuthorityTests.cs`、
`tests/test_projectile_reflection_client_authority.ps1`、
`tests/test_projectile_reflection_client_authority_memory.ps1`、
`tests/test_projectile_reflection_client_wire.ps1`、
`tests/ProjectileReflectionClientArbitrationWireTests.cs`。
加上23项src，实际28文件、8809行增加/419行删除；提交前后28项
字节/SHA256未变，提交树Git blob与提交前记录全部一致。
冻结客户端169841B /
`9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32`。

通过 `tools/sync_gitea.ps1` 精确路径提交并推送，1个待推送提交经安全检查；
独立核对代码提交后HEAD=origin/main=远端main，暂存区为空。
其余WIP未暂存，包括CallerTests、native runner及房间诊断新源码；
不声称工作区干净、完整备份或干净克隆构建通过。四份当前文档另行精审提交。

原A已实际读取msg_d649c7ecac79并停止全部编辑/运行。本轮没有编译、
内存检查、诊断或正常测试，没有测试产物、新清理、部署或游戏启动。
真实异常仍未捕获，#17评论766所列入口解析、异常链截断和仅安装模式缺项
仍开放，client47/0、native225/0、当前源码原3退休反例验收均未被归档替代。
K2三Host已完成结论保持，完整Goal与原生验收未完成，无worker_done或终端释放。

## 2026-10-14：K2三Host收尾完成，用户认可等效回执

最新用户接受第三Mine既有清理前/清理后回执，作为该轮生成前证据的等效凭据。
#8评论760据此确认三Host收尾完成，评论752的严格BLOCKED只保留为历史记录。
缺少“独立生成前落盘回执”是已知格式缺口，不改写真实时间或历史文件，
不因此扣留通过，不重跑、不补录、不动本轮及任何旧目录。

既有通过不变：Cannon第六轮611/0、254变异（#8评论709），
Demon第三轮564/0、256变异（评论696），Mine第三轮721/0、247变异
（评论729），所有变异符合预期、直接runner0，PASS/CLEAR/DONE已落盘。
Mine的77项输入、497个子进程与1014项删除凭据全部核同；
原轮回收48678574B，最终39文件15479303B，此次没有新测试或新增删除。
原Mine结果173514B /
`67D112FAF831E2F2184BFF73FED39B738FC3C9DE0BE3F6ABB90A8F2D5A685B29`。
三runner当前字节/SHA未变，Cannon/Demon认可不撤回。

此次完成仅覆盖三Host离线功能、真实API仅编译和输入/进程/消费/清理证据收尾；
V04/S2仍是未验收WIP，非此次收尾门，不关闭整个#8，不代原K2结算或释放。
只更新#8及四份当前文档并精审同步，产品与测试保持。
A的真实异常捕获、固定47/225/当前3验收和冻结客户端继续有效；
原生游戏验收、全部候选及完整Goal未因此完成。

## 2026-10-14：g13 客户端实测47/1，A新口径生效

#17评论751/753闭环g13第一项：47检查/1失败，compiler0、fixture1、runner1，
耗时4.0734239秒；唯一失败为
`a-body-driven-nested-contact-keeps-its-own-account`，
`The nested contact did not open an account of its own.`。原四历史失败已绿，
全部47名称/顺序不变，不能据此声称client47/0或完整父调用合同通过。
75项输入身份核同；真实Start/Complete存在，Temp417262→0B，
local六文件79304B保留，未Prepare/Apply、补录或重试旧根。后两项未运行。

结果为 `local/issue17-client-main-20261014-g13-main-e487cdbd/result.json`，
57252B / `95FF62119445DDD1EB84A479F09A82C1FA01624060290FC1AB454F754183EB30`。
当前Callers70996B /
`4B2AF2F2F32A5A7946E210ABCE4959F6A93E22B7A846335162F36D427C5192B7`；
返回边界证明仍未接受，功能计数不替代该审查。

最新验收固定client47/0、native225/0、retirement当前源码及原3历史反例；
冻结客户端文件169841B /
`9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32`。
只推进A：先从夹具入口捕获327方法的完整真实守卫消息到log/result，再正常复跑；
172方法已修，不再修改。g12已于#17评论736/9a3d2b2闭环，旧证据保持。

K2停放，#8评论752严格收尾为BLOCKED：旧Mine虽实测721/0、247变异符合预期、
runner0与CLEAR/DONE，但缺真正生成前落盘回执，不可事后改名或补录。
Cannon/Demon既有认可不变，V04/S2不是本次K2收尾门，当前不推进任何K2代码。
无新DSH、原生游戏执行、部署或代结算，完整Goal继续开放。

## 2026-10-14：新候选静态进展与仍未闭合的真实调用

#17评论744：DB5F/65828已拒绝旧覆写/两ret反例，但指定7.6.5
同语义模型中，分支跳过count-copy后唯一ret仍被错误判作返回计数。
五项控制四项符合预期、一项失败；没有运行Harmony或正常套件。
原A已收到具体标签路径，继续原范围修改；g12安装失败结论保留。

#8评论745：V04 77006B/9C6112CC、S2 76509B/64F556BC的19个helper
确与Cannon逐字一致且parse0，但S2真实日志被compile/run字面量替代，
CSV未入生成账，V04失败trap会读取未声明baseline并吞掉result生成错误；
S2丢失已知统计，目录递归删除及realApiCompile=true也与执行边界不符。
已发原K2补实际调用/来源/消费者/结果，三Host F8D2/7606456B/86D1未变。
主审未运行这两入口，零新增/零删除测试文件，无旧根重试；
helper比对不替代完整验收，三Host既有通过不撤回，原Task与完整Goal仍开放。

## 2026-10-14：g12 三项均安装失败，K2 仍有原范围候选未验收

g12第三项按#17评论735/736真实compiler0、fixture **-532462766、runner1**，
2.9003972秒，仍报`Missing or ambiguous native-hook fixture summary.`。
result5723B / `DD658375CE6E359FF72E61A18E8B518E7BAD1BB3A2D67D19F847E7DE00BADA00`；
未产生231摘要，checks0/空失败是初值，三项没有47/225/231通过证明。
事件1026/62122/PID32016再次为TailTranspiler安装异常；
75登记/35记录/当前输入及生成回执核同，local八文件439514B政策保留，
无Temp、Prepare/Apply、补录或旧根重试。原A已解除输入固定，
继续原范围修返回数据流及七父，不改断言/优化参数或伪造返回。

实时原K2 Task还包含V04/S2，不仅三Host。#8评论737独立核实当前
V04的42916B/587FB9A5和S2的42412B/0863E378仍缺安全及新输入验收；
旧V04 42/0、S2 15/0属于更早runner，不转移为新围栏通过。
当前Fence只用liveness/unproven决定删除，随后才并身份/工具链错误；
Cleanup按名字/PASS推定可再生，缺逐生成、实际用途和删除前SHA/bytes证明，
回执落在清理后、trap仍可再调Fence。这两候选未执行，0新增/删除产物。
三Host729/709/696接受不撤回；原K2只继续这两runner，其他已通过输入不动，
暂不结算、释放或关闭#8。全部未合并候选、归档及完整Goal保持开放。

## 2026-10-14：第三 Mine 完整通过，g12 native 仍无检查摘要

第三Mine86D1按#8评论721/729真实 **721/0、247变异、直接runner0**，
159.8721082秒；11源集成、API仅编译0，未执行安装游戏/Unity/Wwise方法体。
result173514B / `67D112FAF831E2F2184BFF73FED39B738FC3C9DE0BE3F6ABB90A8F2D5A685B29`。
新runId=201ee320920d45a5acbad37caad40acc，77输入、55工具账八API及
497个唯一子身份/退出/EOF核同；250 exit0、247 exit1，无超时或身份问题。
adapter唯一生成凭据8352B/FF88AF25与最终报告一致，249项消费者包含真实
清理前报告读取，解决前轮715的提前删除；不修改旧失败结论。
前后PASS/CLEAR，1014项删除凭据及38条前驱链核同；预回执前50597960B，
加5333840B回执、删48678574B后余7253226B，再加后回执及结果，
当前39文件15479303B，字节守恒，无主审续删、补录或旧根重试。
结合Cannon第六轮709、Demon第三轮696，三Host各自离线闭环已有实际证明；
原K2仍须本人结算、候选审查合入及归档，不宣称#8或完整Goal已完成。

g12第二项按#17评论727/728真实compiler0、fixture **-532462766、runner1**，
报`Missing or ambiguous native-hook fixture summary.`，没有225检查摘要。
result5719B / `1E52E4D77215C494387A4946BC857591F3A04515F72F00887EADA025A94A44C2`；
checks0/空失败仅初值。事件1026/62120/PID16348确认TailTranspiler安装异常。
75/35输入及Start/Complete核同，local八文件439500B政策保留，无Temp或删除重试。
只读Cecil实证：夹具计数仍local0，返回经V8；游戏直接ldloc.0/ret。
当前455-479返回匹配拒绝正常临时变量，不是计数槽改变或已证明非法emitted IL。
原A保持g12输入，按序第三项闭环后再修；七父、其他候选和完整Goal保持开放。

## 2026-10-14：g12 第一项在钩子安装时终止，无检查摘要

g12第一项按#17评论720实际执行，compiler0、fixture **-532462766、直接runner1**，
3.6525984秒；runner报`Missing or ambiguous client-authority fixture summary.`。
result.checks=0、failures为空是统计初值，不是0/0，也没有47检查通过。
同PID8984的Windows事件1026/62118确认ProjectileReflectionTailTranspiler中
InvalidOperationException沿Harmony安装链退出，不据此臆断非法emitted IL。
#17评论722保存完整事件与六文件，result57063B /
`8BFE612F154D519B0FD98465570E58CF81C6863CB8C85EF0D8BF8458FB2CA715`。
75登记/identity/fence/当前输入核同，真实Start/Complete为FAIL；
两子身份、退出和有界EOF完整，Temp412414→0B，local76315B政策保留。
未补录或删除重试，原A继续保持输入，四文档闭环后按序native及retirement。
第三Mine已登记新根，仍待实际运行；其他候选、七父及完整Goal不缩减。

## 2026-10-14：Mine 247变异完成，报告读取已清理输入而失败

第二Mine按#8评论714实际 **721/0、247变异完成、直接runner1**，156.3314598秒。
API仅编译0及11项源集成门通过，所有变异exit1/checks721/failures>0，
但最终报告1600行读取已被1585行Fence删除的NativeCustomTrailRenderer.cs。
#8评论715保存真实错误、77输入、497子及39文件；
result173743B / `FDE5BA29197ACC1A21DDF38DA2EDE0EE0EF2CB4B2996265165277A6888E4FE59`。
两份较早PASS/CLEAR/DONE回执不代表整轮成功，最终result正确记录FAIL。
adapter消费者只列编译读取，遗漏报告未来用途，不能把物理身份核同当用途验收。

77输入及八API身份未变，497子退出/EOF完整，38条生成前驱链核同。
预回执前1050文件50596088B，加5333379B回执后已删1014文件48678574B，
余37文件7250893B；加后回执与失败结果后39文件15476738B，字节守恒。
其中adapter不应提前删除；主审未补录、续删或重试本根/任何旧根。
原K2仅Mine解除固定，先完成并绑定真实报告读取再清理，保留字段、原期望及安全门；
候选须重新审查并在新根完整验证，Cannon/Demon/src不动，不自跑。
原A和其他候选继续，三Host、本人结算、归档和预发布仍未完成，完整Goal不缩减。

## 2026-10-14：Cannon 同输入新根完整通过，继续 Mine

第六Cannon按#8评论708登记实际 **611/0、254变异捕获、直接runner0**，
269.6985601秒，六项源集成及真实API仅编译通过，未改变期望或安全门。
#8评论709保存77输入、254变异、37文件及独立来源/清理核验；
result28759B / `1D5B80F3686BAD9D9FAFE822B714EA33F5A5CC7A54FE5074F57A730A69625491`。
真实runId为f3fb8201eb4b40c08269715dc55d725f，不能用与旧轮相同的结果摘要代替新来源证明。
511子唯一PID/start/imageSHA及退出/EOF完整，55项工具链中八API初末/当前核同。
预后PASS/CLEAR无problems，1043项生成/完成/消费者/删除身份和38条替代链核同。
预回执前1077文件56811989B，加5707416B回执后回收1043文件55047218B，
余35文件7472187B；加最终回执与结果后37文件16128182B，字节守恒。
cleanup DONE不是根空，必要输入和证据仍保留；主审未补录或续删。

第五Cannon的UNKNOWN及79676892B残留未改写或重试，其它旧根也不动。
CannonF8D2与Demon760均已有API前置门下的真实完整通过，Mine尚未完整通过。
原K2的Mine FD3A/118492候选仅窄修方法内顺序条件，主审在指定pwsh7.6.5
按当前条件复刻12项纯内存对照，正常源通过，11项删改/调序/重复等负控拒绝。
这不是完整Host回归；已固定候选，四文档同步后在新根执行Mine完整入口。
原A仍继续真实双grant重入、七父、逐pending及Gun合同，未本人结算或释放；
所有未合并候选、归档和下一预发布仍在范围，不把本轮通过当完整Goal完成。

## 2026-10-14：Mine 首轮基线通过，调用点邻接检查拒绝

Mine按#8评论702实际运行 **721/0、API编译0、直接runner1**，2.9469829秒。
1187行报`Mine Flayer trail capture callsite integration missing`，
变异未开始，result.mutants为null，不把基线通过记成完整回归通过。
#8评论703保存77输入、三子真实身份、39文件及失败原因；
result554B / `15CAD9A6E96E6DABA9483080A7CA413A58034909414BA6FF489D18571A282185`。

实际RemoveHostProjectile在lookup后先RetireHostProjectileReflection，
再RemoveMineFlayerTrailCapture、再移除映射；合法反射清理打破旧紧邻文本检查。
ClearProjectileState中的Capture、Streams、Sender之间也有两条既有反射清理，
尚未运行的transport组紧邻检查同样会拒绝，不能删除产品调用来迎合检查。
原K2仅Mine解除固定，窄修方法内唯一性/先后关系并做纯内存负控；
Cannon、Demon与所有src保持不动，不自跑或重试旧根。

77输入及八API前置身份核同，三子均exit0/EOF完整，FAIL/CLEAR无凭据问题。
预回执前62文件2530349B，加163447B回执后回收26文件667510B，
余37文件2026286B；加最终回执与结果后39文件2224803B，字节守恒。
26删除凭据和四条替代链已核；cleanup DONE不是测试PASS，未补录或续删。
稳定候选再新根完整回归，原A继续剩余合同，三Host与完整Goal未接受。

## 2026-10-14：g11 三项结束未接受，Demon 新 API 门完整通过

g11第三项实际 **231/16、compiler0/fixture1、直接runner1**，3.2724341秒。
13条非review失败与第二项逐字符串相同，另有3条原退休FAIL；
第四grant前执行仍PASS，用户231/4未达，不改期望或倒退产品。
#17评论692/694保存75输入、八文件和真实回执，result7528B /
`2FDF7F95FD323932728CA1E8F380A0457B86D6EDB6E4EBB2C1C649F03814127E`。
local449492B政策保留，无Temp副本/删除重试，native子进程账目缺口仍披露。
三项47/4、225/13、231/16已按序执行但未验收，原A输入固定已解除。
新CallerFixture3D803D/ClientFixture75569仅静态，Reached现在确有写点；
旧delegate scope控制仍绕过inline点，不能把它当真实调用点覆盖或参数修复。
原A继续区分驱动边界、Range原计数、双实际grant及其余七父合同，不自跑。

第三Demon按#8评论693正确登记实际 **564/0、256变异、runner0**，129.1097851秒。
九项源集成和API仅编译通过，515子唯一身份/退出/EOF完整；
74输入与八API引用初末/当前核同，八项已在清理前55项工具链中。
#8评论696保存全部变异、36文件身份和真实runId/预后回执。
预回执前1081文件53214638B，加5282722B回执后回收1048文件51320607B，
余34文件7176753B；加最终回执与结果后36文件15317994B，字节守恒。
32条生成替代链及1048项凭据核同，CLEAR/DONE，无补录或旧根重试。
相同结果摘要SHA不作重跑证明，新来源/回执才是本轮依据。
闭环后继续Mine新根；Cannon第五轮UNKNOWN仍保留，三Host及完整Goal未接受。

## 2026-10-14：g11 native225/13，Cannon 功能通过但清理 UNKNOWN

g11第二项实际 **225/13、compiler0/fixture1、直接runner1**，3.1648434秒。
225个名字及顺序保持，13条均报告空引用，不能沿用g10的225/0。
#17评论684/687保存75输入、全部失败、命令和八文件身份；
结果7168B / `22FD7B378391145A2D9DCF1E0620C0E2DACD55BCE189C4FCE0F2880F82394AEF`。
真实Start/Complete及35项manifest核同；local448554B政策保留，无Temp副本。
未补录或删除重试，native逐子PID/start/有界EOF缺口仍披露。
第一项仍47/4；闭环后继续同输入退休，再解除原A输入固定。

第五Cannon实际 **611/0、254变异捕获、直接runner1**，263.4579718秒。
新增8项API引用已进入真实预清理工具链，55项工具及77登记输入核同；
511子均有身份、退出和EOF证明，1077当前生成物及38条替代链核同。
但现时PID10036的启动时间不可得，liveness=UNKNOWN令两次Fence均拒绝，
删除0；不能以旧child已退出或后来PID消失改写这一结论。
#8评论678/685保存全部变异和回执；result29165B /
`F1B2DBE634E6464FD59E441A64BA9569449F3D3B72531B10F5D979659186ECCD`。
预回执前1077文件56811989B，加入四回执及结果后1082文件79676892B，
全部保留为BLOCKED，不补证续删或重试旧根。这是安全拒绝，不要求放宽门。
原K2保持F8D2/7606/84DE输入，单轮闭环后继续Demon、Mine新根完整回归。
三Host、七父、其余候选、归档/预发布及完整Goal尚未验收。

## 2026-10-14：g11 主审第一项47/4，继续同输入后两项

91927/85836候选实际 **47/4、compiler0/fixture1、直接runner1**，3.9051951秒。
47个名字及结果与gg完全一致，探针修改没有消除两条新红，嵌套/Range仍红。
#17评论677/679保存75输入、命令、真实回执和六文件身份；
结果57685B / `FA5300CF7BA3FFC289C726D6D5F3F15BB9302451DC29E66D3AC368B3E53AFB6E`。
真实输入/fence核同，两个子进程退出/EOF完整；Temp410843B至0，
local六文件79976B为ACTIVE_ISSUE17_EXCLUDED保留，不补录或删除重试。
单轮闭环后继续同输入native、退休；原A输入暂固定，其他合同与完整Goal仍开放。
第五Cannon在新API登记门上完整执行中，不能提前计为通过。

## 2026-10-14：Demon 功能通过，API 清理前身份门仍缺；A gg 为47/4

第二Demon按#8评论669实际运行，**564/0、256变异捕获、runner0**，
128.6004288秒；九项源集成检查及真实API仅编译通过，515子全部退出且EOF完整。
resource-collection保持标签`resource 14`及次数2，实际564/1，未放宽期望。
结果 `C:\Users\17559\AppData\Local\Temp\etgm-k2-dw-29ee58438c854f86a0b93e711fce243e\result.json`：
102149 B / `A26A13A5A5163DD06CA62F45865B2473F9498AB44AC361B9EF8914ECFD66256B`。
#8评论670保存256变异、515子、36文件身份、命令及以下未接受边界。
预回执前1081文件53213800B，加预回执5279593B后删除1048文件51320607B，
余34文件7172786B；加最终回执和结果后为36文件15310898B，字节守恒。
1048删除项及32条生成替代链独立核同，未补录/续删/重试任何旧根。

主审登记669误沿用Cannon外部列表，漏实际引用的`BepInEx\core\0Harmony.dll`，
带入未用ParticleSystemModule；第一Demon登记660同样遗漏，不回填旧记录。
实际api-inputs.json在API编译前记录了0Harmony的SHA，当前内容一致；
但八项实际API引用全部未进入harness工具链或源码Fence。
01E98DF6基底Demon1596行先清理、1605-1606才复查API，
不能证明API漂移会在删除前拒绝。真实功能PASS保留，完整收尾安全验收尚未接受。
原K2已收到msg_51c796a71d7b，在API编译前用既有登记函数接入实际引用；
三runner共同改动后须新根完整回归，不能沿用Cannon功能绿灯作新门的证明。

原A额外gg实际 **47/4**，compiler0/fixture1，独立runner退出仍缺失，不回填。
取消原体一项转绿，新增直接/本地入口探针两红，嵌套及Range返回仍红；
原四项历史失败均PASS，但47例、七父、逐pending及Gun返回尚未验收。
#17评论672保存75输入、六文件及真实Start/Complete；Temp410843B至0，
local79966B为ACTIVE_ISSUE17_EXCLUDED保留，无Prepare/Apply或删除重试。
主审对共享夹具依赖的质疑已撤回：native runner原本含clientFixture，
仍12036B/EC4B682C590C39D35654F56AF64812F8AB856BCA5F14E7005EE0DC9EEFD4D3EA。
原A继续原驱动探针及真实调用点契约，未要求无关解耦；最新静态候选待有序主审。
完整Goal、其他候选、归档及预发布继续；无原生体、部署、新DSH或代结算。

## 2026-10-14：Demon 首轮失败及 A 两次额外运行

Demon实际 **baseline564/0、前17变异门通过、第18拒绝、runner1**，11.6503452秒。
第18resource-collection的compiler0/fixture1、564/1与`FAIL resource 14`真实产生；
runner把可选次数2吸收到最后的expected变量，误查`FAIL resource 14 2`。
指定pwsh7.6.5纯内存对照复现，不能删次数或放宽标签门来过关。
#8评论660/661保存74输入、命令、39子、失败及36文件身份。
结果 `C:\Users\17559\AppData\Local\Temp\etgm-k2-dw-e46b70645387462fb8fc27cdcf165199\result.json`：
4762 B / `BBEBF926316BC280212D315F093891311CB9E0A3C4B49172B5375FD55D24AE20`。
39子均退出且EOF完整，74输入未变，liveness=CLEAR，预后回执已落；
清理前129文件6111272B，加预回执501072B后删除96文件4273023B，
余34文件2339321B，再加最终回执和结果为36文件3067431B，等式守恒。
不补录/续删/重试旧根；后续变异未执行，基线0失败不代表全套通过。
原K2的Demon01E98DF6/Mine9AB32D39字段修正已核，正常新根复跑待本轮同步。

原A额外gd实际 **47/20**，不是First12截断后误报的47/12；ge实际 **47/3**，
三条失败仍为取消原体、双弹嵌套和Range真返回。#17评论663/664保存原命令和全部失败。
两轮compiler0/fixture1，独立runner退出缺失，不回填；75身份与本轮fence匹配，
后来Callers/夹具变化不算本轮漂移。Temp410715/409237B至0，
local六文件83819/79753B各自ACTIVE_ISSUE17_EXCLUDED保留，无删除重试。
当前235129/CDBD候选未由主审运行，Label分配及真实调用点覆盖仍有问题，已交原A修正。
七父/逐pending/Gun真返回、其余候选与完整Goal未验收，无原生体或部署。

## 2026-10-14：第四 Cannon 完整离线回归通过

主审按#8评论654登记输入运行CE0D候选，实际 **611/0、254变异捕获、runner0**，
耗时266.1865924秒。capture-generation为611/1，六项源集成检查及真实API仅编译通过。
结果 `C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-eb01d5be20ee4918b2c53be94a24dbce\result.json`：
28759 B / `1D5B80F3686BAD9D9FAFE822B714EA33F5A5CC7A54FE5074F57A730A69625491`。
成功schema没有failures字段，基线0失败来自真实子输出，不是将缺失字段解释为0。
#8评论656保存完整254变异、37现存文件身份、命令及接受边界。

77登记输入、回执27源项/47工具链项结束时均核同；511子全部EXITED、
PID/start/imageSHA完整、drainComplete/streamsEnded=true，无超时或错误。
真实PID21328新旧start不同被记录为复用，未误判为原子存活；liveness=CLEAR，
unproven/drift/problems为空。预后回执都已落盘，38条生成替代链独立核同，
1043项删除凭据的唯一当前代次、SHA-byte、来源与消费者均核实，现已不存在。

预回执创建前1077文件56811570B，加入5704611B预回执后，
实际删除1043文件55047218B，余35文件7468963B；再加入最终回执8624431B
及result28759B，当前37文件16122153B，大小和文件数守恒。
cleanup=DONE只指已证明可删范围；回执和33项未记录消费者关系的输入/源码/API日志/
runner继续保留，不冒充全清，不补录或续删，三个旧BLOCKED/PARTIAL根均不重试。
下一步本轮同步后新根完整Demon、Mine；K2未结算，A七父及完整Goal仍开放。
未执行游戏/Unity/Wwise体、网络、产品整构建或部署。

## 2026-10-14：g10 三轮与第三 Cannon 的最终事实

g10退休入口实际 **231/3，compiler0/fixture1/runner0**，原三条退休失败不变，
`review-require-client-execution-waits-for-grant`仍PASS，不是用户231/4通过。
#17评论646/647保存75输入、完整原因、真实Start/Complete及八文件身份。
结果 `local/issue17-native-retire-20261014-g10-main-fff70e38/result.json`：
6190 B / `B6737D2B73B4D52A433AECD77791F383188FD3FAE617414BEC16B3E72C24E4A3`。
无Temp，local446008->446008B，ACTIVE_ISSUE17_EXCLUDED，无补录或删除重试。
同源47/3->225/0->231/3已实跑但未验收，原A输入固定已解除，
继续三个红例、七父完整副作用、逐颗独立授权及真实返回消费者；原四个旧失败已绿。

第三Cannon实际 **611/0基线、254变异全捕获，runner1，266.0317513秒**。
最终在原runner768行`@($live.orphans).Count`再次触发7.6.5的
`Argument types do not match`；这不是先前已修的receipt空数组问题。
#8评论638/648保存77输入、全部变异摘要和35个现存文件身份。
结果 `C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-6f07ec4707734247a0433b2f6a6ec729\result.json`：
29069 B / `9E27E819B2583D1530A182A1A729CF02039B9EAB186D607FF0B17458E434F2AE`。
清理已发生但首次harness尚未落盘；删前大小、精确删除量、持久逐子账均缺失，
不借用第二轮511子进程或删除量。当前35文件1789237->1789237B，BLOCKED保留，
无路径消费者/重解析，不补录、续删或重试，前两个旧Cannon根也保持不动。
原K2继续原三runner的计数修正及清理前真实证据持久化，再新根完整三Host。
没有游戏/Unity/Wwise/网络执行、部署或新DSH；全部未合并候选与完整Goal仍开放。

## 2026-10-14：g10 native 同源回归 225/0

主审在g10 A1闭环后，同源正常运行native：**225/0，compiler/fixture/runner均0**。
全部225条日志与g9正常轮一致，未删case；75登记输入和35 manifest项逐项匹配。
Native1606E1EB / Callers0CBFD8未变，#17评论640/642保存完整命令与身份。
结果 `local/issue17-native-main-20261014-g10-main-b9ff1e04/result.json`：
5652 B / `799267BAF54B9ED27822982C70D18C492E4D0504C07754A75075A57E0938C3AF`。
真实Start/Complete为PASS；原native逐子PID/start/有界EOF账缺口仍披露，不补写。
无本轮Temp；local八文件444888->444888B，ACTIVE_ISSUE17_EXCLUDED，
无路径消费者、Prepare/Apply、补录或删除重试。本轮同步后继续同源退休。
客户端47/3、用户231/4、七父完整合同和完整Goal仍未验收；第三Cannon仍在运行。

## 2026-10-14：g10 客户端实际 47/3

原 A 的 Native1606E1EB / Callers0CBFD8 候选由主审正常实跑，
**47 检查 / 3 失败，compiler=0、fixture=1、直接 runner=1**。
全部47个case名字和顺序保留；相对g9仅动画状态变化、重入记录两项转绿。
原40/4的四项现均PASS，但不能丢掉新增回归写成整体验收通过。
仍失败：取消原体后反射计数为1、双弹原体重入只完成一次、Range真实返回1而非2。
#17 评论633/635保存完整命令、75输入、三个完整原因及六文件身份。
结果 `local/issue17-client-main-20261014-g10-main-f8b07225/result.json`：
57546 B / `9A61CADF26D81D1EB3F9B7A68DBF7EC0B38BD26B4BEFA42D0234211E0250E032`。
75登记输入、identity记录和当前文件全部匹配；真实Start/Complete为FAIL，
两子进程PID/start/退出/有界EOF/日志身份均已核实，closingErrors=[]。
Temp 409237 -> 0 B；local六文件79765 -> 79765 B，
ACTIVE_ISSUE17_EXCLUDED，无Prepare/Apply、补录、删除或旧BLOCKED重试。
本轮精审同步后同源继续native、退休；用户231/4不改，七父完整合同、
三Host、其余候选与完整Goal仍未完成。未执行Unity/Wwise原生体或部署。

## 2026-10-14：g9 退休与第二轮 Cannon 的真实结论

主审在 g9 A2 闭环后同源运行退休入口，实际 **231/3，compiler=0、
fixture=1、runner=0**。这是现存 runner 接受三反例，不是用户 231/4 通过。
三条退休失败保持，`review-require-client-execution-waits-for-grant` 仍 PASS；
未改期望或回退产品凑四红。75 项登记输入及 35 项 manifest 匹配。
#17 评论 625/626 保存命令、完整身份、失败与真实 Start/Complete。
结果 `local/issue17-native-retire-20261014-g9-main-73989b18/result.json`：
6187 B / `560CFFF59E3798198C41E585E50388B855FD8C0CAFB87C61C87DDDBAA1C04680`。
local 445488 -> 445488 B，ACTIVE_ISSUE17_EXCLUDED，无 Temp、补录、
Prepare/Apply 或删除重试。原 native 逐子 PID/start/有界 EOF 证据缺口仍在。
g9 有序三轮为 **47/5 -> 225/0 -> 231/3**，执行完成但验收未完成；
输入固定已解除，原 A 继续五失败、七父完整副作用、逐颗授权与真实返回消费者。

第二个全新 Cannon 根实际 **baseline 611/0，254 变异全部捕获，
runner exit=1**。capture-generation 为 611/1，真实 API 仅编译且退出 0，
511 个子进程均有身份、EXITED 及完整流结束证据，77 项原输入在结束时不变。
最终 Fence 因 38 个同路径双完成生成凭据失败，不是三 Host 验收通过。
#8 评论 619/627 保存完整命令、输入及全部原因；结果
`C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-00f32f01a33a43ae9a6f19c9e0b7d2fa\result.json`：
33514 B / `D721B6F6309A7C87AA4B6ADF1C9055F04C38D791D586E54054D395F221B611A3`。
首次清理 56802504 -> 2071380 B，删除 1008 文件 / 54731124 B，PARTIAL；
两份 harness 与 result 落盘后残留 72 文件 / 16250321 B。
后续 trap 只留证，没有二次删除；22 项 derived drift 是已删除副本，不是原输入漂移。
首次 harness 的 PASS 字段不能覆盖其 38 个问题与 PARTIAL；另有空进程集合写成
null 后被计为一项的后续校验门问题。原 K2 修三 runner，两个旧 Cannon 根均不重试。
没有部署、游戏或 Unity/Wwise 原生执行；其余候选、发布与完整 Goal 仍开放。

## 2026-10-14 04:52：主审 g9 native 正常轮 225/0

在 g9 A1 同输入上，主审直接运行正常 native 入口：
**225 检查 / 0 失败，compiler=0、fixture=0、runner=0**。
75 个登记输入及原 manifest 的 35 项独立逐项匹配，225 个原 case 全部保留。
Native 75511070、Callers 0CBFD8 未变化；#17 评论 617/620 保存完整命令和身份。
结果 `local/issue17-native-main-20261014-g9-main-74676f26/result.json`：
5649 B / `6CD8D7176594C7C32F597DB4F413152B011C08FC679E883D142E8FB08129A664`。
真实 Start/Complete 为 PASS，notProduced=[]。local 八文件
444370 -> 444370 B，ACTIVE_ISSUE17_EXCLUDED，未 Prepare/Apply 或删除重试；
无本轮 Temp 或路径消费者。原 runner 缺逐子 PID/start/有界 EOF 账，未补写。
本结果限 CLR/Harmony 及显式替身，不是游戏原生验收或七父完整合同通过。
本轮同步后继续同源退休；客户端五失败、用户 231/4 与完整 Goal 仍未完成。

## 2026-10-14：Cannon 首轮未到达编译

主审使用正常命令执行 E368 runner，**runner exit 1，checks/fail/mutants 未到达**。
失败在 `tests/test_cannonbalrog_smoke.ps1:300`：
`foreach ($k2Tool in @($script:k2Toolchain))` 报 `Argument types do not match`。
因此没有 compiler/fixture exit，也没有本轮 baseline、API 或变异通过数。
77 个登记输入前后不变；runner 为 105846 B /
`E368ED605EC990476CFF77CE967D1CA4CFFC28C279555786D6501247FE558EB4`。
#8 评论 612/613 保存命令、全部输入及失败；结果为
`C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-469dc68b6c7246b8afb6c98af39c4e73\result.json`，
500 B / `DD8B51A6F9D8E9C5EB293C14FC32067714C50FDEE495615F0506C597D026B57B`。

指定绝对路径的 pwsh.exe 实测为 7.6.5；同一纯内存 List<object> 对照的数组包装
复现异常，显式 object[] 转换得到 1 项。外层工具环境 7.6.6 未复现，不能代替前者。
本轮 56 个平面文件共 2112141 B，无 exe、harness 回执、重解析点或路径消费者；
即时核查 2112141 -> 2112141 B，因生成/清理结论未落盘而 **BLOCKED**。
未补录、删除或重试此根，local 无新增。原 K2 修三套实际集合转换后全新目录复跑。
历史 Cannon 变异失败不改写；三 Host、A 线及完整 Goal 都尚未完成。

## 2026-10-14 04:16：主审客户端 g9 为 47/5

主审直接执行正常客户端命令，**47 检查 / 5 失败，runner exit 1**，
compiler=0、fixture=1。原47个 case 都保留；相对 g8 只有 AwaitingApplication 重复项
FAIL -> PASS。原四失败还剩动画变化与重入记录，取消原体后的尾、双原体控制和 Range 返回也仍红。
Native 126346 B / `75511070B48E078C36F196526A1F53D6AC3A612CC687873B9E56B135BAF768B9`；
Callers 55795 B / `0CBFD8E451E53873B1466B03F0FBE13C0F56B85DFA660163968D048BDD5231E1`。
75 项输入登记、结果及盘面逐项一致，#17 评论 606/607 保存原命令、身份与全部失败。
结果 `local/issue17-client-main-20261014-g9-main-375e5ff8/result.json`：
57847 B / `D430B46A9BD4E717196F71B78A60E78254446289999BCE4E22D869ADE5E3125D`。
真实 Start/Complete 为 FAIL；两子进程身份、退出、有界 EOF 和日志校验完整。
Temp 408906 -> 0 B，local 六文件 80244 -> 80244 B，
`BLOCKED: ACTIVE_ISSUE17_EXCLUDED`；未 Prepare/Apply、删除、补录或旧 BLOCKED 重试。
本轮同步后继续同源 native、退休。旧 g7 绿灯不覆盖此新输入，完整 Goal 未完成。

## 2026-10-14 03:24：客户端 g8 实际 47/6

原 A 修改了真实产品入口后又运行客户端：**47 检查 / 6 失败**，compiler=0、fixture=1。
47 个 case 仍在；相对 g5 47/18，13 个 FAIL 转 PASS，但
`a-cancelled-body-never-records-completion` 从 PASS 变 FAIL。
原四失败中异常关闭 guard 窗口项已绿，接受后动画变化、重入记录、AwaitingApplication 重复项仍红。
另外还失败的是取消原体后的尾、双层原体完成控制、Range 真实返回计数。

Native 为 123795 B / `A3C24211E0569BEE4DD85B1979BDD3A94E6C424947609BB9041F729A7D2D1298`，
Callers 仍 55433 B / `3C17459F5DC9B1D0B8344B237352883686CAD5D4AC18A605AC198838EDF4687E`。
#17 评论 599 保存原命令和 75 项输入。原命令经过管道且随后又读日志，独立 runner exit
没有即时捕获，不补填；result 的空命令字段不改写。

结果 `local/issue17-client-main-20261014-g8-b229a73b30ae/result.json`：
58182 B / `B470D625826DC3A8A94DAE3D7C5FA80E01E860DFCEE8955912773BC69ACB646A`。
真实 Start/Complete 回执为 FAIL；两个子进程有注册身份、有界 EOF、stdout/stderr 和日志校验。
Temp 409170 -> 0 B，主审确认路径不存在；local 六文件 80838 -> 80838 B，
`BLOCKED: ACTIVE_ISSUE17_EXCLUDED`，未 Prepare/Apply、删除或重试旧 BLOCKED。

这次进展不掩盖新回归：非 immediate 不等于父体尚未开始，整父分流可能重复已执行部分；
另一个 prefix 取消 ReflectBullet 后父尾仍跑，也不能仅事后标 Indeterminate。
继续完整七父、逐 pending、真实返回消费者与上述失败；g7 的 225/0、231/3 不迁移到 A3C。
K2 三 Host 尚未实跑，当前收束问题见 #8 评论 601；完整 Goal 未完成。

## 2026-10-14 02:56：g7 native 225/0，退休 231/3

原 A 修改测试专用 scope 控制后额外运行两次，主审核对原日志、35 项输入和真实前后回执。
native 为 **225/0**，compiler=0、fixture=0；退休为 **231/3**，compiler=0、fixture=1。
两条原命令均在运行后继续过滤/读文件，未独立即时捕获 runner exit，不能补填。
两轮由原 A 紧接运行，没有逐轮等待文档同步，不追认为新的主审有序三连验收。

| 输出目录 | result.json 字节 / SHA256 | local 前后占用 |
| --- | --- | --- |
| `local/issue17-native-main-20261014-g7-32d42605` | 5634 / `FE9CC327253ABFE5661133FBD465B25671A84C2E6CE7C4E427B48FA50BB825DE` | 444330 -> 444330 B |
| `local/issue17-native-retire-20261014-g7-70c98ca6` | 6172 / `50C8945792562CE39B1100C7841B736CA4ED841C258D79225D218C130EC9E233` | 445448 -> 445448 B |

退休仍仅前三个指定反例 FAIL，`review-require-client-execution-waits-for-grant` 为 PASS，
没有其它失败；用户 231/4 未满足。现有 runner 的三反例口径不取代用户要求，
不改期望、删反例或倒退产品制造四红。是否把历史反例单独绑定不可变修复前输入尚待用户确认。
两轮均无本轮 Temp，local 因 `ACTIVE_ISSUE17_EXCLUDED` 保留；未 Prepare/Apply、
删除或重试旧 BLOCKED，未见引用输出路径的进程。原 runner 仍缺逐 child PID/start/有界 EOF。

g7 CallerTests 为 31390 B / `1751A41EEE66A9132DFE776AAFD456F97B23472C6F6486405346FB74E47B439D`，
两产品源当时仍为 5870/3C17。#17 评论 593/594 保存命令原文、完整输入和验收缺项；
后续源身份改变不能沿用这组结果。客户端、七父、K2 三 Host、全部候选及完整 Goal 仍未完成。

## 2026-10-14 02:46：原 A 额外 native 诊断为 225/1

原 A 修改 CallerTests 的准备/驱动后额外运行一次 native，实际为 **225 检查 / 1 失败**。
主审核对本轮 35 项输入、真实生成前后回执及日志：225 个 case 名称和顺序与 A2 相同，
22 项 FAIL 转 PASS，仍失败的是 `caller-return-and-empty-call-preserved`。
compiler exit 0、fixture exit 1，原工具外层 exit 1；独立 runner exit 未单独即时捕获，
不能补填。命令原文、完整输入及证据在 #17 评论 587。

结果 `local/issue17-native-main-20261014-g6-3e23d093/result.json`：
5918 B / `39AE22E5359764837BD9660176DBA0597F8A2005F73488A2AFB71943B1E56201`。
local 八文件 444152 -> 444152 B，`BLOCKED: ACTIVE_ISSUE17_EXCLUDED`；无本轮 Temp，
未 Prepare/Apply、未删除或补录。该 runner 仍缺逐 child PID/start/有界 EOF 记录。

本轮 CallerTests 为 29336 B / `4AC8629376ADB26F87470D7262D685AB044B928FAB4DB259B2443015DC6F9644`，
两反射产品源未改。原合成 scope 的返回值 23 控制必须保留，同时另核真实空 Range 返回 0；
不能修改产品返回值、删反例或改期望凑绿。此额外诊断不是新的主审三连跑，
不覆盖 A1 47/18、A2 225/23、A3 231/26，七父完整合同和完整 Goal 仍未完成。

## 2026-10-14 02:14：A3 退休复核未通过

主审第三轮实际结果为 **231 检查 / 26 失败**，compiler exit 0、
fixture exit 1、独立 runner exit 1。命令确实包含
`-ReviewRetirement -ExpectFailure`，产品、夹具和期望未因本轮改变。

- `review-require-registered-host-stopped`：FAIL，对象移除后仍 active。
- `review-require-retired-endpoint-gate-stays-closed`：FAIL，旧 endpoint 的 Update 门重新放行。
- `review-require-retired-object-cannot-register-again`：FAIL，同一对象取得第二个 world id。
- `review-require-client-execution-waits-for-grant`：PASS，缺少用户要求的第四个失败。
- 额外 23 条失败与 A2 完整失败字符串逐条相同；全部 26 条原因见 #17 评论 581。

结果为 `local/issue17-native-retire-20261014-g5-a60417bc/result.json`，
8782 B / `D783892CE2D20B6C4CC2CA746CFCBF688A0AE1B25E3D25DAEFA97CDF55B5C03F`。
#580 登记的 75 项输入和 runner 的 35 项均核对一致；真实生成前/完成回执
齐备且 outcome=FAIL。local 八文件 448810 -> 448810 B，
`BLOCKED: ACTIVE_ISSUE17_EXCLUDED`；无本轮 Temp，未删除或补录。
独立扫描未见引用该目录的进程，但旧 runner 缺少逐 child PID/start/有界 EOF 记录。

本次 A1 47/18、A2 225/23、A3 231/26 已按顺序完成执行，未达到用户验收。
原 A 继续修复，不改变期望制造通过；K2 尚未获得新的三 Host 实跑结果。
产品与测试 WIP 未随文档提交，未部署、未执行 Unity/Wwise 原生体，完整 Goal 未完成。

## 2026-10-14 02:00：A2 真跑失败

A1 文档同步后，主审正常 A2 得到 **225 检查 / 23 失败**，
compiler exit 0、fixture exit 1、独立 runner exit 1。
225/0 目标未达到；失败涉及父调用绑定、嵌套/异常收束、生命周期边界、
父后处理后的结果与运动发布，全部原文见 #17 评论 575。
结果为 `local/issue17-native-main-20261014-g5-f42ed76a/result.json`，
8416 B / `457F4E949B2CA92748EA295E418A4D73EDC084D736350FF9C16CAE48391C24BC`。
主审独立 75 项和 runner 35 项输入均与 #574 登记一致，前后回执状态 FAIL。
本轮 local 八文件 447866 -> 447866 B，清理
`BLOCKED: ACTIVE_ISSUE17_EXCLUDED`；未发现本轮路径的活跃进程，
但旧 native runner 没有逐 child PID/start/有界 EOF 记录，不冒称具备。
本轮文档同步后继续 A3；未提交产品或测试 WIP，未部署或做原生验收。

## 2026-10-14 01:50：A1 真跑失败

主审新的正常 A1 已完成，结果为 **47 检查 / 18 失败**；
compiler exit 0、fixture exit 1、独立捕获 runner exit 1。
和最后 40/4 的日志逐名比较：40 条旧检查全部保留，13 条原 PASS 变为 FAIL，
4 条旧 FAIL 仍 FAIL；另加 7 条检查，其中 1 条失败。目标 40/0 未达到。

- 结果：`local/issue17-client-main-20261014-g5-32b8c6af/result.json`，
  60041 B / `0B26D8A9AFCEB42BFB2DEB38FA3DFD46CB1B3299E5F5E9576E17A8B4BD147356`。
- 输入：75/75 与 #17 评论 567 的完整登记及运行后 SHA/字节一致；
  真实 `run-start.json` / `run-completed.json` 配对，完成状态 FAIL。
- 主要实测现象：授权后 `calls=1` 却父体效果 `reflections=0`，
  报告进入 Indeterminate；Range 返回 1 而不是 2；重复请求被归类为 stale；
  重入未实际发生，另有故意异常影响后续 pooled-spawn 检查。
- 原 4 条及全部 18 条失败原因：#17 评论 568、
  `docs/current/dsh-independent-review-20261013.md` 本轮章节。
- 即时清理：本轮 Temp 409716 -> 0 B，两子进程退出且 EOF 完整；
  local 六文件 83735 -> 83735 B，`ACTIVE_ISSUE17_EXCLUDED`，
  未执行 schema3 计划，保留失败、身份和真实来源证据。

完成本轮文档同步后再依次 A2/A3。没有把本次结果记为通过，没有提交产品
或测试 WIP，没有部署或新实机验收；原 A/K2、其他未合并候选及完整 Goal
继续开放。下方三次启动失败为历史，不再是最新运行，但记录不改写。

## 2026-10-14 开闸后的实跑状态

用户已批准正常复跑，覆盖下方旧冻结口径。以下是实际失败，不是通过，
也不是完整 Goal 或本批完成。原 A/K2 尚未结算，12/14 已归档关闭，
原 Run/第五代协调者不变；明确余额耗尽 `0/12`，主协调无产品实现。

| A 轮次 | 实际检查 / 断言失败 | compiler / fixture exit | 当前结果 |
| --- | --- | --- | --- |
| client authority | `0 / 未执行` | `0 / -532462766` | 初始化崩溃，缺生成前/完成回执 |
| native | `0 / 未执行` | `0 / -532462766` | 初始化崩溃，有生成前/完成回执 |
| native retirement | `0 / 未执行` | `0 / -532462766` | 初始化崩溃，有生成前/完成回执 |

三轮 `result.status=FAIL_EXECUTION_OR_VALIDATION`；`failures=[]` 不等于零失败。
三份 `invocation.command` 为空，原 A 报告中的省略号也不是原始命令证据；
独立 runner 退出码未完整采集，外层管道退出码不得代替 fixture 退出码。
原始命令补证和首次违规串跑的逐轮收尾尚未全部交齐。

主审核对 Client 75 项、Native/Retirement 各 35 项原输入完整身份均一致；
Windows 1026 事件定位到 `ProjectileReflectionTailTranspiler` 内
`InvalidOperationException`，随后包装为 Harmony 异常。当前 Range/Gun
夹具缺产品 transpiler 所需真实尾部形状；不接受删除 hook 来恢复启动。
原 A 继续修复后按 client -> native -> retirement 顺序复跑。
历史 client `40/4`、native `225/0`、退休 `231/4` 没有被本次启动失败改写。
完整结果路径/SHA 与验收缺项见[独立记录顶部](dsh-independent-review-20261013.md)
及 [#17 评论 558](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17#issuecomment-558)。

K2 三 Host 授权同样生效，但生成/来源/实际消费者用途及删除前当前身份、
generation/child 和最终门尚未全部接齐，依用户要求记 `BLOCKED`，未运行
新 Host 套件。Cannon 的 `AADE13CF... / 92765 B` 仅部分进展，不是三套接受。

清理实测：client 独占 Temp `404734 -> 0 B`；三个新 A local 目录
`937599 -> 937599 B`，因现行 `ACTIVE_ISSUE17_EXCLUDED` 清理受阻。
未执行 Prepare/Apply，未重试旧 BLOCKED，未换方式删。失败结果、输入/
来源回执、日志及失败二进制/生成源码暂留用于当前崩溃定位。
本次只更新四份当前文档，范围 #4 评论 557；不提交产品 WIP、不部署、
不启动游戏、不执行 Unity/Wwise 原生方法体。后续每轮均须即时 Gitea/
文档/精审同步并核 `HEAD=origin/main`，静态检查不得充当交数。

## 2026-10-14 第五代静态审查增量

本节优先于下方旧快照，不改写失败或接受记录。上一文档闭环为
`df75da1adcb25810e534229d5b1b451ed702ad38`；本次仅四文档，见 #4 评论 545。
原 A/K2 仍未结算，12/14 已归档关闭；主协调无产品实现，余额耗尽 `0/12`。

- **A 有新夹具，但行为未接受。** 异常用例补双端绑定后，又新增嵌套/veto
  场景；`68862FCF...` 仍只有同颗接触尝试和返回后的 outer 完成断言，
  没有证明独立内层原体归属。相同 prefix 优先级不保证顺序。七父、真实
  返回及逐请求寿命仍开放，当前拒绝复跑请求，真实套件仍 `40/4`。
- **K2 新生成账未通过预审。** 三 runner 已改，但所审快照仍有多处复制/
  clock/mutant/日志/结果写点未登记，删除前不核凭据对应的当前文件身份，
  且最后 case 名不是失败依赖或无剩余用途证明，见 #8 评论 546。
  原 K2 继续静态补齐；恢复门和 PID `13/0` 均不是三个 Host 接受。
- **G 既有证据身份仍匹配。** 六 WIP 路径与原回执全部 18 输入一致，
  `116/0 + R13 91/0` 保留原 stand-in 离线边界，见 #13 评论 544。
  这不是新运行或 G/C/F/E 联合 132 接受，本次不提交这些产品/测试路径。
- **F20 原生说明与格式门仍有缺口。** 三个 Bank 类 nullable ID 有真实
  元数据证据；Chest 的 `CachedChestData.Deserialize(string)` 则无保护地
  `Split`，不能声称接受 null。RecoveryFormat 10/ClientJournalFormat 11
  未变，wire 132 不能代替持久化新写旧读策略，见 #22 评论 541。

完整身份与行号见[独立记录顶部](dsh-independent-review-20261013.md)。
本次 `0 -> 0 B / NOT_CREATED`，没有新套件、Temp、删除、部署或原生执行；
旧 BLOCKED 保持原状。全部候选、下一预发布及完整玩家可见同步 Goal 均开放。

## 2026-10-13 第五代后续独立结论

本节是上一文档提交 `fd987c0451442eaf9405241394e3061d710fa59f` 之后的增量，
优先于下方旧候选状态，不改写旧失败。仍只接续原 A/K2，12/14 已归档关闭，
两原 Task 未结算；主协调无产品实现，明确余额耗尽 `0/12`。

- **K2 判活窄控制通过，三 Host 未通过。** 精确恢复之后的三 runner 使用
  PID 与启动时间识别实例，确认 EXITED+EOF 的复用记录与未知情况分开。
  主审独立内存矩阵 `13/0`、三函数逐字一致、源前后完整 SHA 稳定，且复用
  不能覆盖根目录消费者拒绝，见 [#8 评论 530](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/8#issuecomment-530)。
  这不是操作系统 PID 重用实测或正常 suite。Cannon 新重复 Clear 控制与变异
  标签已对齐，仍未实际杀死第 208 个变异；失败轮清理用途及最终回执门待补。
- **A 的确定空引用已修，完整行为仍未接受。** `82485956...` 已分离 client
  完成与 Host 空 entry 路径。真实本体异常、尾部异常、嵌套归属和其他 prefix
  拒绝不能混为一类；七父完整合同、逐 pending 寿命、Gun 真实返回及多请求
  夹具仍开放。最新正常套件仍 `40 检查 / 4 失败`。
- **其他候选预审继续，未冒充验收。** Goop 新审到异常子进程失账、所有权/
  清理与框架输入绑定缺口；F7 爆炸 runner 有无界等待、所有权/消费者证明、
  编译输入及变异精确标签缺口，分别见 #9 评论 526、#11 评论 527。
  两者暂不授权运行，不给已完成工作者重新派活。

本次只提交 #4 评论 531 登记的四文档；产品、runner、夹具及其他 WIP 不纳入。
判活验证仅内存观测替身，无文件和额外测试子进程，`0 -> 0 B / NOT_CREATED`；
没有删除，旧 `BLOCKED` 保持原状。最新原生已接受边界仍 V47/p131，
未部署、未运行游戏或 Unity/Wwise 原生体。全批、预发布和完整同步 Goal 均开放。

## 2026-10-13 第五代接管与恢复增量

本节优先于下方旧快照，不覆盖当时失败与未完成记录。
新主真实身份 `term_88874a93-4d52-46ca-b759-350c95d394ce` 已正常接管原
`run_d6efcfa69096`，消费代次 5，接管时本地/远端基线为
`9affdc986c4875f3264989cfe340f8a0e0af8c59`。实时 Gitea 与四份远端当前文档
已读取；没有新开、重启或轮换工作者，仍只继续原 A/K2，12/14 已归档关闭。

- **K2 恢复门已通过，功能与安全门未通过。** 按已安装 Harness 的真实
  whole-file `Edit` 换行语义重建，完整核对原日志检查点后，仅写回 Demon/Mine。
  主审从磁盘逆原最后 Edit 恢复 PRE 完整 SHA，再正向还原逐字节一致：
  Demon 当前 `83186 B / CE0DCDADD934EADC5A061ACB938B465B7C424B22234AA899416FE3A43EC2DAB0`；
  Mine 当前 `80422 B / 43D5465012427F28146E7F4A21D1BEDBF53E5B1B5A6463FEFDD6E9D8E79D03DF`。
  见 [#8 评论 520](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/8#issuecomment-520)。
  Cannon 仍须修第 208 个 `capture-generation` 变异漏检及 PID 复用判断，
  三 Host 完整回归未做；原 Task 不结算，旧 `BLOCKED` 不重试。
- **A 仍未接受。** 当前逐调用完成载体候选有确定的 client `call/entry`
  空引用，已反馈原 A；完整七父副作用、逐 pending 寿命、真实返回消费者及
  多请求忠实夹具仍开放。正常实跑仍 `40 检查 / 4 失败`，没有新套件通过。
  最新候选身份与具体路径见[独立记录顶部](dsh-independent-review-20261013.md)。
- **本轮仅文档同步。** #4 评论 516 登记的四文档更新不夹带产品或恢复 runner，
  不改变其他未合并候选的接受状态；主协调无产品实现，余额耗尽仍 `0/12`。
  本轮静态/内存核验无新临时文件，清理占用 `0 -> 0 B`，必要恢复脚本继续保留。

最新原生已接受边界仍为 V47/p131；没有新部署、游戏或 Unity/Wwise 方法体执行。
本批剩余候选、下一版预发布及完整玩家可见同步 Goal 都未完成。

## 2026-10-13 最新收尾与发布状态

- 用户再次要求换会话，以新提示词作为新 Goal 接管原 DSH，见 #4 评论 508。
  整理前已同步文档基线 `9c257caaec6d7046cc70d7dd7b5aab26dd616b33`；
  最新接管身份、原 A/K2 文件身份、恢复锚点及未接受边界见
  [DSH_HANDOFF 最顶部](DSH_HANDOFF_20261013.md)。交接时两原 Task 仍
  `dispatched/in_progress`，原 PTY `live/exactWorker=true`，未新增或重启。
  A 最新两源为 `3C17459F.../A64BCAA7...`，依赖尾部/多 pending 寿命/
  真实返回消费者仍待完成；K2 已跨旧机械链，但最终 Demon 多 16 B、
  Mine 多 21 B，未匹配完整 SHA、未写回。新原日志证明偏差早于 NEW1137，
  不允许改已匹配旧机械步骤的换行凑 hash。本次只交接，完整 Goal 仍未完成。
- 前主交接后，新 Goal 已由真实终端 `term_f1ad19a9-c5cf-416e-897f-248b3e30dc14`
  正常接管原 Run；runtime 切换后的原绑定恢复为 `consumer_generation=4`，见 #4 评论 476 与
  [DSH_HANDOFF 顶部](DSH_HANDOFF_20261013.md)。
  H4 首轮正常 route `exit1/90/3` 及字段/完整跨度失败保留，见 #13 评论 491。
  修复后真实生成体八控经冻结复验通过，第二轮正常 route `exit0/90/0`，
  三个完整入口跨度通过，333 条输入记录/319 唯一路径及 301 src 集合稳定。
  compile/run 均终止且双流排空，fresh Temp `8653145 -> 0 B`；
  正常 `390493 B` 与失败 `391575 B` 两份必要回执合计 `782068 B`。
  五个测试/证据路径已同步 `1e2a6a66a9d9a3227152656c6961b9a16d76385f`，
  仅接受源绑定 World 路由离线任务，没有部署或游戏/Unity/Wwise 执行，
  默认 capture 全套未重新执行，未扩张为整个 #13、协议 132 联合或原生接受。
  已明确解除 A 两反射源和原夹具冻结；A 最新实跑仍为 40/4，
  44 例夹具的内存诊断与逐颗候选不能证明七父多弹/依赖尾部/真实返回合同已通过。
  K2 继续纯内存精确恢复，Demon/Mine 未达到检查点前不写回、不运行。
  A、K2 未结算，H4 已本人结算并归档关闭，完整 Goal 继续 active。
- 用户要求现有 14 个 DSH 收尾，不再新建、重启或补位；未完成者接续原任务，
  已完成者先归档再关闭。本次已归档关闭 12 个，剩余 A、K2。
  Gitea #4 comments 377–380、391 保存关闭身份与未接受边界；关闭终端不等于合并代码。
  C16 已结算静态交付，但主审完整安全入口失败，候选未接受，详见
  [C16 主审记录](issue6-c16-final-review-20261013.md)。
  G 已本人结算，专项证据已同步 `18f7cf021943f7e4321a438a8e9aef80b918d3d2`，
  `worker-release` 返回 `retained/user_takeover` 后，按授权关闭精确终端并回查 `exited`。
  H4 本人 `msg_d28412024a7c` 已有效结算；五路径同步后，
  `worker-release` 返回 `retained/external_terminal`，按授权精确关闭并回查
  `observation=exited`、`exactWorker=true`，见 #13 评论 500，不再派新任务。
  这不是 Orca 自动归档或产品合并；具体句柄、回执与待审结果见
  [四个 DSH 接续提示词](DSH_HANDOFF_20261013.md)，接手时须重新读取实时状态。
- 用户随后只批准 K2 的 DSH 会话轮换一次；原 `df251671-2a8a-4f23-8dcc-f5441dcd2b14`
  已在原终端通过 `/new` 换为 `ea2597c8-c935-46e3-8454-00366b86093d`。
  旧会话持久化保留，Run/Task/Dispatch 与进程 incarnation 不变；A/G/H4 未轮换。
  接续证据与未完成项见 [K2 接续检查点](issue8-k2-checkpoint-20261013.md)。
- 用户已授权本批全部收尾后发布下一版。发布前仍须完成审查、必要验证、明确路径同步、
  包内容审核与校验值记录；未做新实机验收时标为预发布版，不自动部署或启动游戏。
  完整同步 Goal 及各 Issue 的原验收要求不因发版降低。
- 本次复核前，上一份收尾文档已同步为 `dd8fac856979af616889842c573f994b0de08521`；
  最近已同步的产品增量仍是 #12 席位生命周期离线增量 `c8ca976` 与 #13 音频公平调度
  离线增量 `c643c29`。此前在 `c8ca976` 上盘点的 47 个已跟踪修改文件、65 个未跟踪文件
  是历史文件数，不是任务数；当前候选还在变更，以实时 `git status` 为准。
  积压主要是未提交候选，不把文档提交当作这些候选已经合并。
- 最近接受的原生检查点仍为 V47/p131。正式插件候选
  `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293` 未获新原生接受；
  公共构建产物 `38172EAAA83E2B504941B2055ECC32378696947D4C717A29A1445E2B4E2E3373`
  来源为 UNKNOWN，不能沿用下文历史时点的「build 与正式插件相同」结论。

### 未合并候选

| 范围 | 本次状态与提交前阻断项 |
| --- | --- |
| #8 / #21，B/J 联合候选 | V04 Smoke 主审 `42/0`，不含 P05；旧 S2 主审 `15/0`。Cannon 三次正常入口整体均失败，前两次为 residual 计数和策略接线漂移；第三次基线 `610/0` 后，第 208 个 `capture-generation` 变异未捕获，余 46 个未运行。419 个 child 均 EXITED/EOF，但清理 ORPHANS 门阻断，894 文件/48266928 B 保留；已查出 PID 复用缺口，本根及旧两次 Cannon BLOCKED 均不重试，详见 #8 评论 453。Demon/Mine 误删及旧基底覆盖后仍在精确恢复中，三个完整套件和原 27 路径未接受。 |
| #17，A 反射 | 实跑历史 36/7、40/21、40/8、最新 40/4，详见 #17 评论 455、457、464、465；75 项输入复核无漂移，Temp 即时清至 0。真实枚举/animator 门禁与观察时点的历史失败保留。两反射源及原夹具已明确解冻，scope 静态修正尚未复跑，七父的多弹授权、完整同步副作用与返回合同仍未完成，见评论 473。 |
| #6，C14 / C16 | 先前 owner 应答窄项已同步；新的执行结果、真实提交入口与 profile 候选未接受。C16 已归档关闭；主审 `-SafetyPath` 的 49 控制通过，但不存在的 `File.Open` 六参数重载导致回执失败、整体 `exit 1`，不合并该运行器，不当产品复跑。 |
| #9，E2 / I18 | 工作者已归档关闭；来源编码运行器和 Goop 时序分析仍是待独立审查的候选，未获新产品/原生接受。 |
| #13，G / H4 | G 的同伴 `116/0`、R13 `91/0`、5 child EXITED/EOF 及 Temp 719021 B 清至 0 保留，详见 #13 评论 431；本人已结算归档关闭，六项产品/测试仍为 WIP，不再派新工作。H4 首轮正常 `90/3` 后修正完整源绑定合同，经冻结八控及正常 `90/0` 独验，五个测试/证据路径已同步 `1e2a6a6`，本人结算后归档关闭，见评论 498/500。仅接受该离线 World 路由任务，不代表 G/C/F/E 协议联合、听感、原生或整个 #13 已接受。 |
| #14，I14 / I15 / B3 | 目录工具与冻结输入审查尚待独立复跑；627 是候选数量，不是全量机制分母或完成率。 |
| #22，F20 | 工作者已归档关闭；主审已记录运行器所有权、拒绝路径仍写入、输入/消费者闭包及最终退出门缺口，见 #22 评论 387，仍不批准运行或同步。null tag 5 与旧端/恢复兼容性未接受；旧端丢弃新记录不是可用兼容性。 |
| 协议 132 | 仍是未提交、未发行的工作区候选；须联合核对 G/C/F/E 的格式与行为变化，不能以旧功能注释或相同 revision 代替兼容验证。 |

接管后的独立结果、输入身份和逐轮清理见
[四个 DSH 主审记录](dsh-independent-review-20261013.md)；
早先 K2 结果仍见 [K2 主审记录](issue8-k2-main-review-20261013.md)。
本次文档同步不携带上述产品或测试候选，
不代表原生、四端或整个 Issue 已接受。

### 后续验证补充

下列记录补充上表的实测范围与清理边界，历史失败均保留：

- A 两次后续主审为 40/21、40/8，详见 #17 评论 455、457；合法 guard 前置和观察
  时点修正后仍有八项失败，涉及授权前父体进入、迟到门禁、重入/异常及 duplicate。
  两轮 75 项输入复核无漂移，Temp 分别 387016/386722 B 清至 0，
  local 各留四文件/80785 B、78334 B，用于结果、失败和输入身份。
- Cannon 第三次正常轮基线 `610/0`、API 元数据编译及接线通过，
  但第 208 个 `capture-generation` 变异未捕获，余 46 个未运行，整体仍失败。
  419 个 child 均 EXITED/EOF，清理被 ORPHANS 阻断，894 文件/48266928 B 保留。
  主审查出 PID32312 已被新建 `svchost.exe` 复用，未来工具需修身份判断；
  本轮回执与 BLOCKED 不改写、不重试，详见 #8 评论 453。
- H4 此前在生成器 `1E3E037EF4454B674DBF7B7242F48253897F7BCF7EAB6A47846F2E4CDB710595`
  上报告七树/CSharp5/ConsoleApplication/三引用的内存诊断为 0。
  主审仍发现父子跨度 schema 不一致、片段只有签名而非方法体，以及异常收集未阻止清理；
  当时尚无 route 套件实跑结果。此后首轮正常 `90/3` 的失败未改写，
  最终真实生成体/manifest/parent 合同修正并冻结复验后才获得正常 `90/0`，
  当前接受及归档边界以上节和 #13 评论 498/500 为准。

### K2 恢复中的事故

三个 Host runner 随后被 K2 的同名读函数 `RD` 命中内置 `rd -> Remove-Item`
别名误删，主审已以实际 v4 工具记录和命令解析顺序查实，见 #8 评论 445；
不再采用工作者早先“外部删除、零删除、不可恢复”的结论。
原 K2 已恢复 Cannon，主审以原冻结副本加成功 Edit 在内存重放，
确认 79943 B、`F8C4EC1DCFC80A1C9F836D01AB064EB739834FAA983117D6C9AEAB324442724E`
与当时文件逐字节一致。随后恢复算法又以旧基底覆盖三文件，运行前 SHA 门已拦下；
原 K2 于 17:29 精确恢复 Cannon 后才执行第三轮，结果见上节。
本次核对时 Demon/Mine 是 43607/40962 B 的旧基底，不是恢复完成，
按新旧会话的真实编辑链继续纯内存恢复，详见 #8 评论 451、453。
已纠正恢复器遗漏 `replace_all`、JS 替换串解释美元符号及错误纳入失败 Edit；
主审和 K2 已对齐中间身份，但未把中间文本当最终 WIP。
不直接用旧 HEAD 覆盖，不执行含写删操作的历史脚本。
此前 IEX 的副作用仍是 UNKNOWN；两次主协调 Temp 清理请求均在执行前被策略拒绝、
零删除，不能与本次别名误删混为一谈。所有 BLOCKED 根继续保留、不换路重试。

此前 C16 轮只执行安全分支，整体失败，没有编译产品或执行原生方法体。
该轮没有 Temp 产物，留下两个空 `local/` 目录，文件占用 `0 -> 0 B`；
目录不在现行 schema 3 可删单文件范围，清理记 `BLOCKED`，没有换路删除。
此前失败、原有必要输入与活跃候选继续保留。
下文保留早先各轮事实，出现并行数量、暂停、未同步或产物身份的旧描述时，
以本节和 [当前 Goal](NEXT_GOAL.md) 的最新收尾指令及实时 Gitea 为准。

## 历史核查与已接受边界

核查日期：2026-10-12。范围是数周的完整项目，不只是 V1-V47。
管理迁移已结束；随后完成 #5 玩家弹丸所有权转移及世界/玩家通道排他的源码修复、
离线回归与源码复核。
另在 #17 建立客户端反射权威的源绑定失败基线，实现交接核心、主机同步反射入口、
参数/观测编码、六阶段投递、游戏 World 传输接线及主机直接调用者结果边界；
随后修复全库包号审核与音频存储 ACK 策略，并独立复核客户端退休提案。
随后补入 Agunim 私有反弹计数和动画倍率的采样、租约编码与停模标量恢复接口。
随后修复异常反射对象跨世界清理的隔离生命周期，并校正池化出生的启用门槛。
随后接通完成结果副本及首次租约的非执行查询，补齐查询公平性和缺世界元数据的有界暂存。
最新补齐完成结果的停模公共运动恢复，迟到结果不回滚较新世界样本，组件拒绝独立记录。
客户端权威及完整原生反射验收仍待完成。
没有部署插件或运行游戏，原生已接受基线仍为 V47。

2026-10-13 增补：#14 交付**离线**可追溯的玩家可见同步验收矩阵与轻量检查器
（[专属审查包](issue14-dsh-audit-review-20261013.md)）。检查器与正负控只在**离线**层通过：
首轮独立复跑 51/0（**历史回执，保留**），收紧源位移判定后为 **57/0、`exit 0`**。
**当前工作区**下真实矩阵判 `INVALID`——受审快照 23 个文件中有 3 个在审核之后被别的 worker 改动，
属**源位移、不是检查器回归**，**因此现在不能写「引用绑定全绿」**；29 行 / 8 组的**机制验收仍未通过**；
合成证据合同 8 行 `PASS` 只证明该证据合同可满足。
**全目标、八组终局、全量机制分母仍未完成**，本轮没有新增任何原生、Steam、四端或性能验收。
当前磁盘正式插件是**未接受候选** `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293`
（`build/EtgMultiplayerMod.dll` 与父目录 `BepInEx/plugins/EtgMultiplayerMod.dll` 字节级同一）；
**V47 仍是最近接受的原生检查点**，因此不得再把「正式 DLL 仍为 V47」当作当前事实。
并行进展：**顶层 DSH 共 10 个已派**，第 10 个是 **J**（任务 **#8**，见 comment 284）。
#19（C）**以最新段为准**：**已合入的只是离线合成层**——第三轮主审在四个冻结输入身份上整套复跑
**`143/0`、0 跳过、`exit 0`、源身份 STABLE、新 Temp `12,587 → 0 B`**（#19 comment 286 已登记），
已由 `2918355 fix: 加固离线诊断取回并记录验收边界 refs #19` 同步 **8 个路径**（本文件与 `NEXT_GOAL.md`
的 #19 段、专属证据 [issue19-dsh-fetch-review-20261012.md](issue19-dsh-fetch-review-20261012.md)、
维护者提示词 `DIAGNOSTIC_LOG_FETCH_PROMPT.md`、runner `tests/test_fetch_diagnostic_log.ps1`、
entry `tools/fetch_diagnostic_log.ps1`、core `tools/diagnostic_log_core.ps1`、transport `tools/diagnostic_log_transport.ps1`）：
entry `7185E521…`(1,471 B)、core `51156619…`(32,871 B)、transport `64C2FFBE…`(15,393 B)、
runner `64E0EBCF…`(127,367 B)；**可变文档的哈希不在本摘要里重复**（避免摘要与证据互相引用的哈希循环），
以专属证据为准。
**真实服务整体验收仍未完成**：真实**飞书通道 / 凭据归属 / 产品输出祖先 TOCTOU 均未验收**，
上传/撤回/轮换与游戏侧从未运行；更早的 **138 整轮失败**与 **142 失败**记录**保留**，不清零、不改写。
#12（D）**本轮落地的是离线窄增量**（#12 comment 321）：主审独立复跑 D8 冻结版 `37B76BC0…` 得
**`175/0`、`protocol=132`、`SPANS 83`、17 项输入前后 SHA 相同、runner 与 span 两个真实 child 终态且排空、`exit 0`**；
失败分支（真实 span 超时）被严格拒绝为 **infra `exit 7`**（**不是产品红、也不是「变异体被杀」**）；
`linger`（父退出后继承管道仍开）**本环境未复现**，按「未复现」保留，**不说通过**。
**当前 `protocol=132` 来自未提交的并发输入，不等于 origin 现状**；这些只证明**普通 CLR / 原生替身**，
真实**原生 / Steam / 真实四端 / 默认 D3D11 性能仍未接受**，`#12` 保持 open；
专属证据 [issue12-dsh-floor-readiness-review-20261013.md](issue12-dsh-floor-readiness-review-20261013.md)；
台账只在 `groups` 内 `id=floor-readiness` 追加**独立子对象** `lobbySeatReceiptBinding`
（`status=independently-accepted-offline`，与 `remaining` 序号无关），
**不改原 `status`/`implemented`/`remaining` 列表、不让任何原生待办变 closed、不改分母、不重排 JSON**。
#6（C）**本次收录 = 主审独立复跑通过的离线窄项**：客户端 `HandleActiveItemUsed` 摘除 pending 前必须核对广播应答里的
发起者槽位（`packet[25] == (byte)mySlot`），其他玩家同 `itemId`/`ordinal` 的应答不再误清本进程尚未被应答的请求，
重传与共享治疗去重保留；runner 同时把结果目录契约收窄为**首选路径已存在即拒绝且零写入**（CreateNew + 独占句柄 +
`Flush(true)`、证据落新 GUID、`finally` 不重建被拒目录、快照不落完整命令行、pid 必须正整数）。主审独立复跑：
普通 `48/0`、私有去 owner 门禁变异 `48/12`、安全 `31/31`，两轮真实 `exit 0`，Temp `99,721 → 0` 与 `3,665 → 0`；
普通回执 `83B18A39…`(21,217 B)、安全回执 `C76BE092…`(24,170 B)（`local/issue6-active-authority-20261013/`），
C6 旧两回执 `B09F7AEC…`/`F3EF3F2D…` **保留不改写**。台账只在 `groups` 内 `id=authority-events` 追加**独立子对象**
`activeAnswerOwnerBinding`（`status=independently-accepted-offline`，与 `remaining` 序号无关），
**不改原 `status`/`implemented`/`remaining`、不挂任何 remaining 序号 closeout、不改分母、不重排 JSON**。
**不是全 #6 完成、也不是全 Goal 完成**：31 项安全控是 runner 契约控制而非产品机制数；`SubmitActiveProfile` 三个同名重载
入口的 ordinal 分配与提交前校验未覆盖，profile 7/9/10 主机重传响应点与「从未执行的 ordinal 不得假回 Executed」仍未实现，
真实 Unity/游戏内/Steam/四端未验；`#6` 保持 open。专属证据
[issue6-dsh-active-authority-review-20261013.md](issue6-dsh-active-authority-review-20261013.md)。
#7（I）**已同步**：I 的 12 路径随 `005653263acfdfdea3e3a048025ad4fbc6a508f7` 落地、四方 HEAD 一致。
#10（F）**本次收录 = 主审离线验证的三处窄修复**：旧层对账中付款者已持久 `Paid` 的回执不再被判为终态冲突
（`NpcTradeCodec.CanAdvancePayment` 只额外放行 `Uncertain→Paid`），付款重试携带真实 `Payment` 回执而非空查询，
主机对不前进的回执不再写假诊断；**付款 helper 在结果楼层 gate 之前**，因此旧层付款可对账为 `Paid`，
而**旧层奖励的 `Result` 仍不得在新层重领**。主审独立复跑：`350 + 175`、38 case、36/36 变异体、
13 输入 STABLE、`compilerChanged=False`、`exit 0`、Temp `5398300 → 0`、76 子进程全 Waited
（`local/issue10-20261013-031403033-d8358d10/result.json`）；本轮无旧 local 删除、无新试验产物。
**不声称整个 NPC 或全部可见同步完成**：证据层仅普通 CLR + 受控原生/传输/存储替身，无 Unity 原生方法体/四端/Steam。
#7（I）**本次收录 = 主审独立复跑通过的离线窄项**：客户端**已完成**恢复回执在合法新楼层代次上**只续期、不重放 native**——
同一 `player`/`host`/`connection`/`journal` 身份、合法新 `Dungeon`/`data` 与 ready 门齐备才续期；失败、`quarantine`、旧代与
身份漂移仍拒绝，新的活 `player` 不得采纳另一个活 `player` 的已完成回执。主审三轮均真实 `exit 0`、source fence 无漂移：
楼层回执 `10/0` + `base 65/0` + `postinventory 96/0`；第二轮 `10/0` + `equipment`/`hostcontinuation` 两入口
`PASS/compile0/test0`（这两个旧入口没有同形 checks 总数，未造数）；`SafetySelfTest 16/0`。三轮 Temp
`30,692,382/86 → 0`、`30,862,639/88 → 0`、父安全根 `150,295/23 → 0`（父根数字不代表全部子控制累计）；回执 SHA
`569F8DD9…`、`1F9A5A3A…`、`17771ED4…`（`local/issue7-main-review-20261013/`）。**不是全 #7 完成、也不是全 Goal 完成**：
Unity 世界、NPC/drop/native 执行边界仍为替身，进程/文件检查不是内核穷举或 TOCTOU 证明，主机恢复仍是楼层边界续局。
实现与 9 条精确提交路径见 [issue7 恢复专项](issue7-dsh-recovery-review-20261013.md)（§14 实现、§15 验收）。
B 的诊断日志工作与 A 的反射工作**均未获接受**；**I 是 #7 恢复任务**；其余 E/F/G/H 在实施。
#13（H，音频）**本次离线窄增量已获主审独立通过，已同步 `c643c29abdbddafb74cb3105c8511984e9845fd5`（只离线）；历史返工如下**：AuthoredAudio 播放恢复合同（有界原地重试 → 按 lease
有界待办 → 待办满以"接收不回 ACK"形成真背压 → 同 lease 的 End/Position 按到达顺序排队 → 进入 `PostEvent` 后绝不重放）之外，
主审在提交前发现 hold 调度只从队首 lease 取、而持续补货的队首永不空 → 排在后面的健康 lease 被饿死。已先红后修：纯内存探针
（反射调**真实** `TryTakeAuthoredAudioPlayback`，形状"首 lease 63 + 第二 lease 1"，每拍补到 64 再取 8）修复前
`servedFirst=512 servedSecond=0`，真实 tick/inbox 控制同样失败 → `SUMMARY checks=355 failures=2`（其余 353 条全过，
`local/issue13-audio-20261013/review-fair-red-final.json`，22,240 B，`A6CD89493601E9DB9E285BD43149422ADFEEBA6AAE2532EBB0F24FB37047EA07`）；
最小修复 = `TryTakeAuthoredAudioPlayback` 服务后把该 lease 轮转到队尾（`src/EtgMultiplayerAuthoredAudioPlayback.cs`
`F7CF65B2C87071A086AAA6AC81161D395B3F46D7BA54494C0D78E5DAEE3C41A0`，20,605 B，上一版 19,860 B `726A10B8…`）；
绿控 `checks=355 failures=0`（`review-fair-final2.json`，21,753 B，`EB96B5C488FD55D63C062577D620B44C3F7FCA0E0187DEBE207038E9CB4FDC3D`，
`sourceBound=true`、`stable=true`）。七路变异（`mutation-fair-7b441af3476546a2a12683bf66e0ec42.json`，43,400 B，
`4CD15DBEDF03B02A4514DB51574169C4E1587B5709F620E7F86AF56B5D3F5133`，`baselinePins 9/9`、`unmet=0`）：green 0、
red-baseline 16、m1 2、m2 1、m3 8、m4 3、新增 `m5-hold-no-rotation` 2（恰好杀掉两条公平性新控）。
**主审已独立复跑本返工（#13 comment365，不是 worker 自报）**：`tests/test_authored_audio_mutation.ps1 -Label main-h-fair-v2`
外层真实 exit 0，当前 `355/0`、固定基线 `5acebfb8624139c151de01612154e43ca62c906c` 为 `355/16`、m1/m2/m3/m4/m5 = `2/1/8/3/2`
（m5 恰好命中两条公平性控制；真实 tick 控验证第二 lease 自身 `GameObject` 的 `PostEvent` 一拍内恰一次，纯探针峰值 64，
不再把失败位置调用当成功、也不偷增队列上限）；每项 compile/terminal/fence/cleanup/infra/expected/summary 全满足，
27 批输入稳定，4 个关键文件 SHA+mtime 前后相同；独立回执 `local/issue13-audio-20261013/mutation-a63f4e74ce5e4676a2ce672273e5dd29.json`，
43,404 B，`6AD5981D818A540F163AB5640CAFE13B580E4F0B86F2E0A8C4772D2711B97A2C`，七个 review PID 均终态，父 Temp 5,366,700→0。
**本次收录仅"主审独立离线窄增量通过"，已同步 `c643c29abdbddafb74cb3105c8511984e9845fd5`（只离线）、未原生**；**不是全 #13 完成、也不是全 Goal 完成**：证据层仅普通 CLR + Wwise 替身，
无 Unity 原生方法体、无真实听感/四端/Steam/性能终验，故障驱动拒绝模式尚未由主审独立全跑；
WorldRoute 两文件（`tests/AuthoredAudioWorldRouteTests.cs`、`tests/test_authored_audio_world_route.ps1`）只有旧 worker 69/0
证据，本次明确**留未提交**待后续独立验证，不回退改动、不称已验。台账只在 `groups` 内 `id=owned-presentation` 的
**独立子对象** `authoredAudioPlaybackRecovery` 更新（`state` 改为 `fairness-rework-offline-narrow-increment-accepted-not-synced-native-open`，
`evidence`/`independentEvidence` 换成本轮两回执；组的 `status`/`implemented`/分母与总量不动、不新增完成计数）。专属证据
[issue13 音频专项](issue13-dsh-audio-review-20261013.md) §22。
其他工人的未验收改动一律**不算已接受**。
**协调规则（2026-10-13 D24 历史修订；并行补位要求已被本文件顶部的最新收尾指令覆盖）**：
- **实现全部交给 DeepSeek Harness（DSH）**。主协调只负责**把关审查、独立测试、同步**这三件事，**不亲自实现、不插手其他环节**。
- 历史并行上限 **10 个**，当时要求实际工作者尽量不少于 7 个；本轮已停止补位，更早「最多 6 个 / 3 次」规则也不恢复执行。
- **实际调度核验**：`input_accepted`、PTY alive、消息入队**都不算在真干活**；必须**读终端及时接续**，以**完成**或**等待审批**为真实状态，不得拿「已派单/已入队」充数。历史并行目标为 **7–10 个、上限 10**；**连续 12 次明确余额耗尽**的判据（当前 **0 次**）继续有效。
- 渠道共 **3 个：两个低余额 + 一个高余额**，三个渠道的余额**均已补过（充值到位）**。
- 只有**连续 12 次明确「余额耗尽」**，才允许主协调亲自下场实现（当前 **0 次**）。**超时、限流、turn max-tokens、agent_readiness 一律不算**，不得拿它们凑数。
- 并发核验按 **Orca 任务句柄 + 实际 task-specific 工作**，**不得**用本机 pwsh 进程计数代替（一个 agent 可能对应多个 pwsh 进程，也可能一个 shell 都没有），也不把派单数当恒定并发值。

清理入口 [#20 执行验收](issue20-execution-20261012.md)已完成：旧盘点仍只读，
独立 schema 3 按逐文件来源/用途、精确计划和同一排他句柄执行。99 项执行与中断、
43 项旧入口、137 项只读回归通过；真实旧候选与本轮反射生成物共删除
9 文件 / 328,494 字节，保留文件散列不变。现有反射 runner 已接入生成前/完成回执，
225 项离线通过并完成本轮生成物清理。866 项旧盘点没有整体授权，旧策略 BLOCKED
未重试，待审残留与用途单独记录；不是全库清空或原生验收。

B 的维护者取回实现仍未提交、未获主助手独立源码审核；R11 96/0 离线回执、
五个待审文件身份和清理残留已记录。用户要求 A 收尾、记录 B 后暂停当前 Goal，
不再派 Pi，完整同步目标未完成。下一会话先读
[本次交接](SESSION_HANDOFF_20261012.md)并重新核对 Gitea 与未提交工作。

## 总体判断

项目已具备广泛的四人联机玩法与工程基础，处于“已有可运行测试版，继续补齐
复杂机制一致性、故障组合和完整验收”的阶段，不是只实现了重连或几项修复。
另一方面，现有证据不足以宣布所有原生可见机制、全部特殊路线及真实异地四人
连续通关均已完成。**不提供失真的统一完成百分比。**

本轮 #17 已验证构建输入有 **300 个 C# 文件、7,647,330 字节、136,326 物理行**。
这些数字用于说明该次输入规模，不衡量质量或验收完成度；
共享工作区后续未审核的 `src/EtgMultiplayerRoomPresentation.cs` 修改不在该构建证据内。

## 当前可信基线

| 项目 | 核查结果 |
| --- | --- |
| 版本 / 协议 | `PluginVersion = 0.9.6`，`WireProtocol.Revision = 131` |
| 最近接受的增量检查点 | V47；前一接受检查点为 V45，不能把 V46 候选当作已接受版本 |
| 已验证产品源码 | #5 两个模块增量之后，#17 已有交接核心、主机入口、观测/投递/World 传输、直接调用者 scope、Agunim 标量、异常隔离、结果副本及首次租约非执行查询；最新补齐停模运动恢复。构建绑定该次 300 源码，不涵盖随后未审的 RoomPresentation 修改 |
| 部署 / 打包 | **当前磁盘正式插件是未接受候选** `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293`（`build/EtgMultiplayerMod.dll` 与父目录 `BepInEx/plugins/EtgMultiplayerMod.dll` 同哈希同 3,824,640 字节）；V47 发行 ZIP 存在，但其内嵌 DLL 与当前磁盘插件**不是**同一构建。V47 仍是最近接受的原生检查点 |
| 产品后续增量 | #17 运动恢复离线 225/0，结果副本及首次租约查询不授权模拟。客户端主动请求/唯一授权未接入；旧独立客户端 16/10 本轮未重跑，退休提案本轮 231/4 精确预期失败。原生验收开放，不存在已接受 V48 |
| 八组最终关闭 | 8 组仍开放，终局接受为 0；这是严格终局口径，不是已有实现为 0 |
| 全量语义分母 | 尚未完成，观察/关系/覆盖条目不能当成机制总数 |

V47 归档时的精确身份（台账随后有增量更新，不把旧台账哈希当作当前文件哈希）：

| 文件 | SHA256 |
| --- | --- |
| `tools/sync_implementation_progress.json` | `1D36F928E3E2281DBF841BCD2ECFD5F232F5D5D910AE81E801BB55D116FCFF73` |
| 台账 `matrix-v47.json` | `3FB2F3F0C0D159BBDD59C82D3A3712C7CCE1B1F4851BE7A9D138E63AFBAB1F72` |
| `BepInEx/plugins/EtgMultiplayerMod.dll`（**V47 归档时**） | `28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4` —— 历史身份，**不是**当前磁盘哈希；当前磁盘为未接受候选 `0305E2F2…696293` |
| `EtG-Multiplayer-v0.9.6-p131-V47-20261011-210731-268.zip` | `81D7F345754C1ADC5265B95E2FDFB4F950578641B1FA9926EEAA0E9D0FA5D683` |

上述身份是本次接管快照。后续任务须先核对 Gitea 与本地是否已有更新，不能机械
回退至这些哈希。原始证据见 [V47 检查点](../../local/sync-implementation-20261009-084000/checkpoint-v47.md)
及 [发布收口](../../local/sync-implementation-20261009-084000/v47-release-closeout-20261011-2130.md)。

## 数周来已建立的能力

| 领域 | 当前已有实现与历史证据 | 仍须保留的边界 |
| --- | --- | --- |
| 会话与传输 | 主机加 3 客机、UDP 直连、Steam 房间/邀请/浏览器、席位/名单、会话与连接代次、身份和版本拒绝 | 当前默认仍为 `LegacyP2P`；Sockets 为显式选择，不能用旧迁移计划宣称默认已切换 |
| 大厅与角色 | 原生前厅走动、角色交互、重复角色、集合开局、ESC 退出/解散、加载屏障 | 历史本机菜单回归不等于当前跨账号所有时序验收 |
| 玩家与协作 | 位置/动画/武器表现、生命护甲、个人属性、主动道具、倒地/救援、独立房间探索和相机 | 本地玩家保留原生行为；原生可见表现与所有极端生命周期仍有缺口 |
| 战斗与敌人 | 主机敌人/命中权威、生成/移除/快照、敌弹复制、玩家子弹/光束/轨迹、状态染色、Jammed 和 LotJ | 原生对象所有权、池化/变身/换代及多通道终止仍需补齐 |
| Boss 与演出 | 多部件身体、子精灵、入场/死亡/血条、奖励、目标代理、特定 Boss 的专项同步 | 身体快照通过不能替代每种附属特效、粒子、材质、镜头、阶段换体和特殊路线验收 |
| 掉落与经济 | 个人奖励、装备共享、主机随机奖励、金币与收入、拾取状态和去重、Master Round | 普通商店与钱包有刻意的本地/个人边界；完整 NPC 服务事务不能被普通掉落验证替代 |
| 世界与交互 | 房间/布局/关卡、门锁/封门、破坏物/翻桌/压力机关、Goop、矿车、地图/宝箱传送、神龛、同伴和 Guon | 全类型 Goop 具有通道不等于全生命周期权威已终验；特殊入口与原生控制器分开验收 |
| 恢复与可靠性 | 编号可靠流、ACK、去重、墓碑、客户端重连、库存/角色恢复、主机楼层检查点、回前厅后再开局 | 主机恢复是楼层边界续局，不是任意崩溃房间还原；分区/换层/重入交叉组合仍开放 |
| 界面与交付 | 四人 HUD、名单/延迟、拾取信息、高亮、统计/结算、分辨率适配、打包和历史宣传视频 | 旧演示视频和截图只证明当时内容，不代表当前所有画面与流程已验收 |
| 性能与工具 | 每帧收包/创建预算、工作调度、弱网代理、离线契约/变异、实机探针、源冻结与审计存储 | 预算代码存在不等于当前默认图形后端下 ABBA 性能、长局和四端弱网已全部通过 |

当前代码交叉核对包括 `EtgMultiplayerMod.cs`、`EtgMultiplayerProtocol.cs`、
`EtgMultiplayerSession.cs`、`EtgMultiplayerWorldLoot.cs`、
`EtgMultiplayerLifecycle.cs`、`EtgMultiplayerWorkScheduler.cs` 等。
其他能力由现存模块与多阶段台账交叉支撑；本次没有重新运行全部历史测试。

两项容易被旧 README 误导的实现：

- 普通个人装备已不是一律同物品复制。主机按同类装备约 25% 降档、60% 同档、
  15% 升档抽取，边界合并，按 token/席位缓存；仍可能重复或回退，
  使用主机物品库/解锁状态，不是各客机独立解锁池。Master Round 等另行处理。
- 原生救援有 3 秒持续时间与 2.5 范围；死亡状态重连不免费复活。
  经济采用共享收入与个人支出的设计，不能把所有不同步都当作缺陷。

## 历史阶段如何衔接

| 阶段 | 已有进展 | 正确解读 |
| --- | --- | --- |
| 9 月早中旬至 9 月 22 日 | 联机基础、网络 R1-R13、大量战斗/世界/奖励/恢复/HUD；旧主清单 59/59 | 是旧范围的交付记录，当时 W7 和外部验证仍有边界 |
| 9 月 23 日至 26 日 | Boss 部件与演出、原生前厅、弹幕寿命、HUD、恢复/席位、菜单与视频 | 多次真实缺陷修复及本机四端证据；旧总览不是当前版本号 |
| 9 月 27 日至 30 日 | SteamNetworkingSockets 原生桥/ABI、真实玩家 Steam 反馈、网络饥饿与同步修复、两层回归 | 项目确实有真实 Steam 使用反馈；不能说“从未试过 Steam” |
| 10 月 1 日至 8 日 | 普通/Abbey/BossRush 路线、环境/NPC、可见效果与性能、83 项审核 | 旧审核仍绑定 protocol 115；16 接受、67 开放是历史快照 |
| 10 月 9 日至 11 日 | V1-V47 多轮源绑定、可靠性/权威/恢复/表现修复与严格增量验收 | 最近一轮质量收敛，不覆盖或抹去早期实现史 |

历史原件见 [Git 历史入口](../history/INDEX.md)。上述阶段只解释已建立的能力，
不恢复九月和十月初的旧任务。后续唯一开发主线是 V47 或更晚合法检查点。
83 项审核留作兼容测试输入，不是当前任务表或进度分母。

## 证据强度与未完成项

### 不能混淆的几种“通过”

- V47 九阶段审计、16 门、最终/产物比较、工具测试以及 287 源码绑定，
  支持该增量的明确验收范围，不支持总目标已完成。
- V47 当前审计 DLL 有三层 `HostRestartWorld` 原生通过。
  早前 `RecoveryRestart` 使用另一 DLL，不得并作同一构建的全链验收。
- 发布 DLL 后补入 63 张已有大厅素材，没有重新编译产品逻辑。
  它与冻结 DLL 的非资源规范化逻辑一致，但发布 DLL 没有新增一轮完整实机验收。
- Steam App 480 曾有真实双账号传输实验，玩家也提交过真实 Steam 游戏日志。
  路由、后续 S4 改动、四人完整游戏及当前构建的证明范围不同。
- 较早 BossRush protocol 115 跑到枪龙时，客机倒地导致整跑失败。
  保留这个历史结论，不要求永久保留整套旧运行输出；它既不是当前 p131 的新复现，
  也不是通关通过。
- 原生测试有既有存档豁免授权，隔离仍未证明。不得恢复无期限隔离研究，
  也不得把豁免或“正式文件未变”写成隔离成立。

### 当前明确缺口

| 组 | V47 记录的状态 | 后续主要要求 |
| --- | --- | --- |
| `authority-events` | 部分回归 | 原生生产者/所有权、事件生命周期、取消与恢复下的正确权威 |
| `recovery-namespace` | 已实现并有代表性回归 | 实例/世界/连接代次交叉组合、过期身份拒绝和恢复对账 |
| `clock-and-budget` | 已实现并有代表性回归 | 当前构建下的时钟/预算/弱网与默认后端性能验收 |
| `goop-authority` | 部分实现 | 类型、来源、点火/灭火/持续/接触伤害与世界回收完整链 |
| `transaction-result` | 已实现并有代表性回归 | 所有 NPC/交互的实际付款人、原生结果、唯一授权与恢复 |
| `lease-aware-visual` | 已实现并有代表性回归 | 对象池、重绑定、所有权转移与迟到消息的展示租约 |
| `floor-readiness` | 协调者复核离线实现 | 合法就绪、真实换层/重启与丢包组合，不得强制 readiness |
| `owned-presentation` | 部分回归 | 同伴/orbital、Phantom、音频、粒子/复合特效及全部独立拥有者 |

#5 的玩家弹丸所有权转移修复已进入当前源码：Owner 与 SetOwnerSafe 前缀、
采样兜底在失去原玩家所有权时退休旧 ID，保留末态重试，不重放外来资源帧。
相同夹具前后为 101 检查 / 16 失败与 101 / 0，9 个有效编译变异被指定断言杀死；
租约身份 80 / 0、可靠生命周期 245 / 0，完整 BuildOnly 通过。
另修复测试封装抛错却可能记录 PASS 的问题，协议及预期结果反例验证失败状态。
详见 [#5 增量证据与清理边界](issue5-owner-transition-20261012.md)。
旧 95/15/8 提案只保留历史角色，不再作为当前待合入任务。
随后补齐世界/玩家通道排他：已登记世界弹丸不再重复进入玩家展示生产，也不占用
玩家捕获预算；已有旧租约在采样发送前退休。相同夹具 119 项前后 16/0 失败，
再补两项预算反例后 121/0；三个定点编译变异被杀死，租约身份 80/0，全量构建通过。
详见 [跨通道增量与清理回执](issue5-world-channel-20261012.md)。
该轮候选 DLL 为 `9C7C632AF8FF4A0F2B873E7E0EE64AF47022D55D9797564A6F82C6C1390B8B4F`，
没有部署。该增量只证明显式世界登记夹具下的捕获排他，不证明完整反射权威。
这些均非 Unity 原生验收；真实池化、Shooter 语义、客户端反射回传、Agunim 反向归属、
世界生产者联合执行、换层/恢复/网络和热路径开销仍须验证，#5 与整组均不关闭。

#17 已进一步复现客户端反射被旧世界样本覆盖：完整产品成员离线执行的 16 项检查中，
6 个控制通过，10 个反例失败，同拍与 100 ms 包间隙均覆盖反射后的速度、伤害、
玩家碰撞、缩放与朝向。主机已反射结果的读取/发布及客户端应用控制均通过。
详见 [反射失败基线与边界](issue17-projectile-reflection-20261012.md)。
这轮没有修改产品，没有原生反射或网络执行；合法请求、主机结果、回调与归属仍待实现，
不以只保留客户端运动代替完整闭环。两轮输出清理受策略阻止，261,621 字节未回收。

随后实现 [#17 交接核心](issue17-reflection-handoff-20261012.md)：复用可靠流，
绑定命名空间与参与者代次，旧拥有者停止并给出快照身份后才授权新拥有者；
原生委托异常或撤销后不复跑。首轮 49 项 / 4 失败修正后，补控制为 55 / 0；
可靠生命周期 245 / 0，全量 288 源码、63 PNG、17 引用只构建通过。
该阶段候选为 `011A5B2E5E13CF220C19241C5119935A8F24D010BF5F0AFC6DAC6E6675BF4013`，
正式插件未变。该阶段核心尚未被插件调用，使用显式委托和直接投递夹具，
不代表上述 16 / 10 反例已修复；后续接入见下段。
本增量三轮测试清理受阻，616,249 字节未回收；构建没有新增整套输入副本。

其后完成 [#17 主机同步入口接入](issue17-reflection-native-20261012.md)：
原调用栈 prefix/finalizer 使用交接核心，保留原生异常与其他 Harmony 补丁语义，
并接入对象池、销毁和世界清理。修复作用域失效后旧刚体未停、递归桥重复其他补丁的问题；
夹具完整卸载后 35 / 0，拆分执行接口核心 62 / 0，三个编译变异被指定断言杀死，
玩家弹丸 121 / 0，289 源码、63 PNG、17 引用全量只构建通过。
该阶段候选为 `6437AE274D72922F7A7E65D0AAD0597976339329D2EF2895B5A49A3F03924AAB`。
没有部署或启动游戏；CLR Harmony 不等于 Unity 原生反射。
客户端反例重跑仍是 16 / 10 失败，合法请求、主机结果、状态传递及全部最终效果仍开放。
本轮测试清理继续 BLOCKED，3,398,428 字节未回收；构建只保留必要输入身份和活跃候选，
不与旧共享 build 容量重复相加。

随后补齐 [#17 参数与观测编码](issue17-reflection-observation-20261012.md)：
参数 108 字节、观测 190 字节，绑定完整租约和玩家/敌人实体身份；敌人 ID 0
与无对象不同，未知拥有者或 Shooter 不伪造身份。主机同步钩子为可解析实体生成
规范字节及指纹，保持原调用栈和生命周期语义。
纯编码 60 / 0、CLR Harmony 主机钩子 47 / 0，四个定点编译变异被指定断言杀死，
290 源码、63 PNG、17 引用全量只构建通过。
该阶段共享候选为 `AF54C8F3DC73810AFEC83C4797CCEE29AA0839F9079B1EABBB69AE4F48830D1B`。
没有部署。观测不是完整原生状态快照，也没有接入客户端投递/恢复；
旧客户端 16 / 10 本轮未重跑、未改写，原生及网络未执行。
六个测试范围清理仍 BLOCKED，1,373,808 字节未回收；必要构建记录和共享候选
共 4,038,385 字节，没有整套输入复制，不与旧共享 build 重复累计。

其后完成 [#17 六阶段有界投递](issue17-reflection-delivery-20261012.md)：
窗口 16、0.25 秒重试，绑定完整路由代次，存储 ACK 与业务结果分离；
六阶段在存储前校验来源方向、调用参数和租约，背压/抛错不提交同步重入 ACK。
最终 66 / 0，覆盖六阶段丢包/重复、真实回环 84 个 UDP 数据报、
共享路由错对象拒绝和同对象 258 次连续交接；核心 62 / 0、主机 CLR 钩子 47 / 0。
四个最终夹具定点变异均编译成功并触发指定失败，292 源码全量只构建通过。
该阶段共享候选为 `12125FE4A24FCB5F591A5D9D65E1EC1D5610E0E37D804CC070AD0D7C984C3DB2`。
没有部署。应用分派和原生委托仍是夹具，未接入游戏 World/Steam、
客户端状态恢复或父调用者续接；旧 16 / 10 本轮未重跑或修复。
15 个测试范围清理继续 BLOCKED，2,949,018 字节未回收；必要构建记录、
共享候选和响应共 4,048,903 字节，无整套输入复制，不与旧共享 build 重复累计。

随后完成 [#17 游戏 World 传输接线](issue17-reflection-transport-20261012.md)：
实际分派、发送策略、连接身份握手和清理入口已接入；修复真实发送缺少 `0xC1`
策略及原生离局不退休通道的问题。最终 52 / 0、五个有效编译变异，投递回归
66 / 0（84 个回环 UDP 数据报）、主机 CLR 钩子 47 / 0，294 源码全量只构建通过。
传输夹具执行 10 完整产品文件及 7 个原文方法、4 常量，父大分派器仅 7 项 AST
接线检查；物理传输、身份/恢复与 Unity 是显式夹具，原生请求/授权/结果尚未接入。
该阶段共享候选为 `FF9D3C330BE04B7580EC5A281C2C400D6A8899F3422F589948B3597B27666BEA`。
没有部署。旧客户端 16 / 10 未重跑、未修复；全库 opcode 审核因旧工具不能解析
音频多变量常量而失败，保留 `FAIL_SOURCE_AUDIT`，不以局部通过替代。
21 个测试范围清理仍 BLOCKED，2,532,856 字节未回收；opcode 审核只留必要证据
65,561 字节，必要构建记录、共享候选与响应共 4,058,925 字节，无整套输入复制。

其后修复 [#17 主机直接调用者结果边界](issue17-reflection-callers-20261012.md)：
八个精确方法的同栈 scope 纳入调用者后处理，嵌套作用域合并到最外层已知调用者；
保留原方法和异常，不重放副作用。两阶段 finalizer 记录被吞掉的失败并延后最终采样。
相同夹具前后 84 项 / 34 失败与 84 / 0；补 finalizer 反例后 86 / 1，再修复为 86 / 0。
五个有效编译变异分别触发 15、2、1、1、1 个失败；295 源码、63 PNG、17 引用
只构建通过，该阶段共享候选为
`57FFF7CC74AA964C8476191ADD1853A5768C0F064096196CF5A3A546F3AAADE5`。
这是 CLR Harmony 与显式原生 body/调用者/Unity 夹具，非 Unity 原生验收；
只读游戏程序集核对八个方法签名，不证明实际钩子安装。客户端业务及未知外层
续接仍开放，该阶段旧 16 / 10 和 opcode 审核失败未重跑或修复，正式插件未变。
十个测试范围的 1,408,822 字节清理继续 BLOCKED，未重试绕过；四份必要构建记录、
共享候选与响应共 4,063,667 字节，无整套副本，不重复累计共享 build。

此前完成 [#17 包号审核与音频 ACK 策略增量](issue17-opcode-audit-20261012.md)：
Roslyn 逐变量读取常量与真实五参数策略行，内存自测不复制源码。
最终 172 声明归并 149 包号，三处分派域静态可达 149 / 149、148 策略行无差异；
9 项解析自测、精确单分派删除及兼容/策略负控均检出对应错误。
既有 A44 先编译复现 C0 Control/Reliable 错误，再将该 ACK 改为 ReliableNoNagle，
保留 Control/lane 1、兼容 fallback 和业务语义；全 managed Adapter 68 / 0。
295 源码、63 PNG、17 引用只构建通过，该阶段共享候选为
`29DF2545C455293854818004136B2FDFACFD5D642C62F8D34EA2FEB064F9CB37`。
这是静态审核与 DTO 假桥托管回归，非 Steam/Unity；旧客户端 16 / 10 未重跑、未修复。
六次审核只有必要记录共 806,682 字节；两个 Adapter 范围 729,721 字节清理仍 BLOCKED，
0 删除，未重试绕过。构建四份必要记录、共享候选和响应共 4,063,667 字节，
无整套副本，不与旧共享 build 重复相加。正式插件仍为 V47。

随后完成 [#17 客户端反射退休提案复核](issue17-retirement-review-20261012.md)，
只改测试和文档。既有主机 CLR 回归 86 / 0；独立提案模式 92 / 4：
摘除网络表不停止旧实体，关闭的 endpoint 被更新闸门遗忘，同一存活实体可重新登记，
两个夹具客户端可在无 grant 时分别进入反射体。再登记直接调用真实登记成员，
没有执行资源扫描；客户端为同 CLR 替身，不是 Unity、网络争抢或 Agunim 实测。
因此不接受“本地先反射、主机摘表、再转玩家视觉通道”作为完整权威方案，
也不为此无条件改变正常清理/池化契约。同步父调用者副作用、必要组件状态、
唯一授权与 Agunim 往返仍开放；旧客户端 16 / 10 未重跑或修复。
两轮结束后立即删除 EXE 与提取源码，共 4 文件、259,690 字节，
298,136 -> 38,446 字节；只留输入/成员哈希和最小结果，旧 BLOCKED 未重试。
没有构建、部署或新原生检查点，正式 DLL 与共享候选均未变。

随后补入 [#17 Agunim 必要标量状态](issue17-agunim-state-20261012.md)：
主机停止/最终采样包含私有 `m_playerReflects` 与 `OverrideTimeScale`，以六组数值配置
指纹约束停模实体恢复；不重调生命周期、反射事件或父调用者。普通观测仍为 190 字节，
Agunim 扩展为绑定租约的 206 字节，不冒充完整组件图，也不以配置指纹代替鉴权。
CLR Harmony/标量夹具 129 / 0（原 86 加 43），投递 70 / 0、92 个真实回环 UDP
数据报，四个携带状态的阶段均保持字节和存储 ACK 边界。投递首轮因测试 helper
少传两个 socket 参数编译失败，保留失败，修正用例后重跑通过。
297 源码、63 PNG、17 引用全量只构建通过，380 项输入前后身份一致，该轮共享候选为
`64889FC25CF855ABFEAA7A929B2446D80FFF614E31B43C9D13D55BEFE7F9EF37`。
真实游戏程序集仅核对字段元数据，没有 Unity、Steam 或原生反射运行，也没有部署。
恢复接口尚无客户端消费者；公共状态、委托/摩擦/表现等组件状态、唯一授权、
父调用者同步语义及 Agunim 往返终验仍开放，旧客户端 16 / 10 未重跑或修复。
三轮测试范围共 280,004 -> 280,004 字节、0 删除；其中两个范围清理受策略阻止，
244,021 字节的 EXE/提取源仍 BLOCKED，未绕过。保留最小记录 35,983 字节。
构建仅保留必要记录、共享候选和响应共 3,954,051 字节，不与旧共享 build 重复相加。

随后完成 [#17 反射异常隔离生命周期修复](issue17-reflection-quarantine-20261012.md)：
弱引用记录独立于世界表，失败或未结算对象在摘表、清场、命名空间改变后仍拒绝更新、
再次反射和登记；正常已结算移除不无条件停弹。只有成功运行的原生 `OnSpawned` 才解除
同一旧隔离，veto、异常或被吞异常不算新出生；晚到反射回调不隔离新出生。
新增反例先得到 152 / 21，第一版宽松池化夹具为 152 / 0；核对原生启用门槛并收紧模型后
暴露 154 / 3，再修正初始化前的启用条件与失败重停，最终 CLR Harmony 157 / 0。
原 129 项控制保留，新增 28 项；原生 body/池化/Unity/传输仍为显式替身，不是实机验收。
独立退休提案模式 163 / 4，精确保留四个旧反例，不把普通清理强制停弹当成完整交接。
297 源码、63 PNG、17 引用只构建通过，380 项输入及实际响应集合一致；该轮共享候选为
`F2A2683E5E64399EF1C3FBB837FC81A0F83A4D07738F053073D3F209FCDBBD02`，未部署。
客户端消费者、唯一授权、同步父调用者和最终效果仍开放，旧客户端 16 / 10 未重跑或修复。
五轮测试结束均即时核验清理，916,957 -> 916,957 字节、0 删除；
10 个可再生 EXE/提取源共 794,357 字节受策略阻止，记录 BLOCKED，未重试绕过。
必要结果与输入身份共 122,600 字节；构建三份记录、共享候选和响应共 3,956,192 字节，
不重复累计旧共享 build。并行 #19 文档提交保持原样，正式 DLL 仍为 V47。

随后接通 [#17 主机反射完成结果的客户端副本](issue17-reflection-replicas-20261012.md)：
认证 0xC1 通道新增独立 `Snapshot` 消息，携带已完成租约、持有者、世界序号水位及
190/206 字节观测，不构造请求或 grant。发布等待最外层已知父调用者完成，并刷新主机
世界缓存；每 peer 的发送窗口满时保留待发布版本，重建通道后重新发布最新结果。
客户端业务 Tick 消费结果，拒绝旧租约、冲突结果及反射前迟到 0x30；更新的世界样本
不倒退。未知资源元数据保留在有界 inbox，remove tombstone 不复活对象。
Agunim 标量只在精确绑定且暂时停模的副本恢复，保留原启用状态与远端 Update 闸门，
不恢复完整组件图、不改 Owner/Shooter、不授予客户端模拟权，存储 ACK 不等于执行成功。
首轮传输夹具把 Snapshot 发往主机而失败 58 / 1，修正测试方向后 58 / 0；
独立复核又发现客户端误用 `hostFloorCounter`。先将夹具改为真实角色字段分离，
复现 176 / 13，再将产品检查改为 `myFloor`，同夹具最终 176 / 0。
其中原 157 项控制保留，19 项副本检查执行真实 Harmony、编解码、投递和世界成员；
Unity、原生反射/父方法体、资源实例化及物理发送仍为替身。
投递 78 / 0、92 个真实回环 UDP 数据报；玩家通道 61 / 0、身份模式 80 / 0。
旧客户端反例重跑仍为 16 / 10，退休提案仍为 182 / 4 精确预期失败，未据此关闭问题。
全量 299 源码、63 PNG、17 引用只构建通过，382 输入及实际响应集合一致。
该轮未部署候选为 `20D9153C14DC2977F99048F6B3789B21435478A15943210AAFB7525DEC80AF03`。
构建原回执的 `sourceLines=129443` 是排除空行的统计；该轮独立核对为 135,908 物理行，
原回执不改写。正式 DLL 未变，没有启动游戏、部署或新增原生接受检查点。
十三个测试范围逐轮清理共 2,606,455 -> 1,149,207 字节，删除 16 文件 / 1,457,248 字节；
五个范围的 9 个 EXE/提取源共 749,852 字节仍 BLOCKED，未重试绕过。
其余 399,355 字节为必要记录；两次构建记录加当前共享候选与响应共 4,082,254 字节，
共享 build 只计一次。完整客户端主动请求、首次租约取得、旧端停止、唯一授权、
必要状态、同步父调用者、Agunim 往返和全部可见效果的原生终验仍开放。

此前完成 [#17 首次租约非执行查询](issue17-lease-discovery-20261012.md)：
独立 `LeaseQuery=8` / `LeaseReply=9` 经认证 0xC1 业务 Tick 查询普通远端弹丸的
初始租约，绑定连接、流、世界记录、原生对象和 nonce；查询不 Capture 新弹丸、
不反射、不停模、不创建执行请求或 grant。主机共享 Version1 元数据初始化。
每 0.05 秒最多查询 4 项、pending 上限 16、超时 2 秒、负回复退避 0.25 秒；
轮转避免不可用前缀饿死后续对象。缺世界元数据的完成结果按 id 有界暂存，
每 peer 最多 16 项，保留最新无冲突版本；满额仍保留 inbox 背压，不丢结果或伪报应用。
原生池化查询失效首轮 206/1；加公平性和队头反例后 208/2；无效时钟夹具
错误要求业务消费造成 215/3，修正为拒准入并保留 pending、时钟恢复后处理。
最终 CLR Harmony/真实查询及副本业务 215/0，投递 89/0 与 100 个回环 UDP，
传输 63/0 与 7 项 AST 接线，玩家生产 121/0、p131；不是 Unity、Steam 或四端原生验收。
旧客户端仍 16/10，退休提案仍 221/4；预期失败包装退出 0 不改变实际 testExit=1。
全量 300 源码、63 PNG、17 引用只构建通过，383 输入前后及响应集合一致。
该阶段候选 `F1C13DB3263F9D4336FA20BA2C3552F9ED430AA1D30274CA8A14CF2A7F917EF4`
未部署，正式 DLL 未变。11 个测试范围 3,688,299 -> 2,503,160 字节；
5 个范围 23 个可再生文件共 2,213,166 字节仍 BLOCKED，未重试绕过；
其余 289,994 字节为必要记录。构建记录和当前共享候选/响应共 3,968,838 字节，
共享 build 只计一次。逐轮范围、失败和输入/结果哈希见同名 JSON。
按用户要求保存并交接，整体目标不关闭。客户端原生 Request/Release/Grant 等业务、
必要完整状态、同步父调用者、Agunim 正反连续和全部可见效果的原生四端终验仍开放。

其后按当前全可见同步目标覆盖普通和隐藏路线、Boss 全生命周期、NPC 服务、统计/
结局、玩家可见特效与音频、真实四端故障组合和默认图形后端性能。
八组是组织方式，不得替代或缩小完整机制分母。

最新完成 [#17 停模公共运动恢复](issue17-motion-restore-20261012.md)：
完成 Snapshot 在既有停模区间恢复 Direction、Speed、LastVelocity、附加缩放和刚体速度，
每租约/实际对象一次；新 World 水位阻止迟到运动回滚，Agunim 恢复与拒绝独立记录。
红测 223/5 修复为 223/0，补组合检查后 225/0；真实 CLR Harmony 与产品消费者运行，
Unity、原生反射和父方法体、资源及物理世界仍为替身。退休提案本轮仍 231/4，
四条旧失败不变；旧独立客户端 16/10 本轮未重跑。
300 源码、63 PNG、17 引用全量 BuildOnly 通过，383 项输入前后相同，
当前未部署候选为 `C1E75EB00C5CC0820F4A63327AE3E63AAE4F1355904B0C155F913D6F3202F3C7`。
正式 V47 DLL 不变，无游戏运行；此增量不等于 Owner/Shooter、碰撞例外、完整组件图、
客户端唯一授权、同步父调用者或最终音画效果已验收。
四轮测试 1,266,824 -> 1,266,824 字节、删除 0；8 个可再生文件 1,121,522 字节
因 Apply 闸门禁用仍 BLOCKED，必要证据 145,302 字节，未重试旧策略拒绝。
构建记录与共享候选/响应共 3,974,257 字节，共享 build 只计一次。

## 工程与管理风险

1. 单个 partial 插件包含很多跨域状态；源码量大、测试入口多，后续应按明确
   机制与绑定边界小步变更，不借迁移进行无关重构。
2. 老文档反复使用“当前/完成”，新旧协议、候选和证据范围混杂。本次已统一入口，
   旧文原文留在 Git 历史，后续以提交和 Issue 关联具体事实，不在当前树并排维护旧计划。
3. 编译需要本地游戏程序集、BepInEx、旧 CLR/C# 5 和资源输入，
   原生桥需要 SDK 165；克隆后不能假定是独立、任意路径可构建的软件包。
4. 大量审计库、源冻结、原始日志和截图不适合塞入 Git。远端保存进度、轻量
   回执和发行物；按用户要求直接删除不再需要的测试产物，不保证所有旧运行原样重放，
   不能将这次上传称为全盘灾备。
5. 后续每次更新必须同时更新相应 Issue、证据和文档，提交后推送并核对远端。
   Git 本身不会让所有手工修改自动同步。

建议推进顺序：核对最新身份与 Gitea -> 所有权转移小步闭环 -> 按当前缺口继续
全量同步 -> 当前构建完整原生/四端/性能验收 -> 最终对账与发布。
当前完成 #5 的源码及离线增量；#17 已有失败基线、交接核心、主机入口、
观测编码、投递层、World 传输、主机直接调用者 scope、Agunim 标量、异常隔离、
完成结果副本与首次租约非执行查询，
游戏客户端原生权威与完整目标仍开放。
**（历史结论，2026-10-12 该检查点当时的事实）** 当时正式 DLL 与 V47 一致。
**当前身份见文首 2026-10-13 增补段与「当前可信基线」表**：磁盘正式插件已是未接受候选 `0305E2F2…696293`，
V47 仅作为最近接受的原生检查点保留。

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


> **2026-10-23 会话收尾指针**：当日全部状态见 HANDOFF-20261023.md（§19.52 台账末节；build/ 冻结保留 46.10 GB；索引 build/lane-302/ANALYSIS-HANDOFF.md）。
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

## 2026-10-28 发布 v0.143.1（首个 Rev 143 正式版）

- 部署件 `BepInEx/plugins/EtgMultiplayerMod.dll` = `1466123BA…`/4,605,952 B，构建源 `main@2bc7e7fb`；回滚备份 `.bak-pre01431-20261028-020223` = `54EB31AA…`/4,356,608 B（上一版，wire Rev 139）。
- Gitea Release id=5 `v0.143.1`：插件包 `B2BA64F3…`/1,941,510 B、整包 `36F72920…`/2,642,953 B，§4 两个 ZIP 内 DLL 同一份；发布后已回读下载并逐字节核对。
- smoke：窗口化启动 20 秒由测试器结束，`EtgMultiplayer v0.143.1 protocol 143 initialized`、`errorLines=0`、正式存档哈希前后一致。
- wire 138→143：与 0.138.3 及更旧版本不互通；两端必须同为 Rev 143。
- 台账见 `docs/current/RELEASES-LEDGER.md`；正文 `build/release-0143-0/RELEASE-BODY.md`。
