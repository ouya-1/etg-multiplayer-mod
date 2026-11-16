# v0.315.0 三会话复核与发行证据

关联 #1158。上一实际发行 `v0.284.0@ed1d9f7ffc4434a185bdc1ed99b40052044bf099`；复核起点 `c5f615e42105f02c91446582e1c41f585ed0d108`，当时 compat314 / wire255。独占整合树 `C:/Users/admin/AppData/Local/Temp/etgm-release-review-20261116`。复核纠正已PR1160合入，v0.315.0已发布；本文件区分合入前执行与发布后真实回读。

## 范围与独立核验

三个 Orca 会话实际对应本联机 Mod 的武器、NPC、联机流程。起点较上一发行改动122个源码文件。读取实际Git合入历史，159张关联Issue/PR、301条唯一评论，与评论数量元数据一致；开放票、PR、里程碑和Release已查询。部分评论接口忽略page，按唯一ID结束重复页，未将重复内容计数。

六路独立静核分别负责普通武器、专用武器、通用NPC、专用NPC、路线/入口、死亡/恢复/结算。修复在不同worktree进行；交叉审查由非实现者完成，命令执行与静核分别记录。Fermat另外独核NPC两次维护提交`99d19b6a/90614ac5`及`264af45c`接受；Confucius独核`272ef9ad`武器五文件接受，其ready/空接口仅属不测子系统边界，不代枪魂验收。

| 发现 | 修复与当前独核 |
|---|---|
| BigShotgun真实客机接收把shooter展示对象误作传输连接 | `29803061`，整合`44fe74cf`。真实主机连接＋原射手租约，Fermat独核接受。候选19/19，旧c5f精确11失败/8过/0异常。 |
| 瞬时慢速中继来源、模糊ACK、恢复水位 | 初版`068cffce`/`e7257458`26/0，但Rawls真实发送/Identity四场景中2失败。返修`47ba8aeb`/`c44309d3`保逐目标未接受发送、等待合法身份并按绑定退休，主组合55/0、旧068精确27失败/0异常。Rawls固定47ba独跑原四场景4/0并静核接受：旁观者WouldBlock后attempt2/applied1、Identity后补消费1，未靠测试重投包。 |
| Winchester Start覆盖属性、末弹引用和等待条件 | `597dfa3c`，整合`0848e3d3`。原生初始化后应用保存值，真实末弹回绑，AND等待，复用live对象不写空记录。Lagrange独核接受。主组合25场景732/0；五变异4/2/1/2/3失败，真旧四组4/2/3/4失败，均无异常。 |
| 枪魂journal漏队友重置落点 | `54e6b9d0`，整合`f5b8608c`。可选团队序号尾段与个人复活分离，Plato独核接受。主组合商店All40场景221/0，Winchester schema319/0，保存槽44/0。详见[机制证据](../../../tests/GunSoulJournalPositionScope.md)。 |
| 结算包先到挡住原生胜利Outcome；前缀登记早于授权 | `2470c03a`。CoopLife/最终表后仍可交接原生页并保账表，未授权客机Past先拒绝；Lagrange独核产品接受。265/0，真旧6目标失败；真实Outcome36/0、真旧2失败。审查指出旧Warp反例缺玩家，`264af45c`补真实玩家和可移动帧，删除门负控恰2目标失败。 |
| Prototype结果迟到前提前telefrag | 初版`b9780799`/`62c2698c`266/0被同房独立272项2失败否定。`556e60ef`/`8327564e`287/0又被独立310项4失败揭示到房截止前、ACK稍晚漏施效。`c28356ec`/`3d70387e`拆到房截止与回执等待，保未完成结果不被压力回收；主组合333/0。Confucius原样独立310/0及真实请求压力5/5，最终静核接受，两次拒绝均保留。 |

## 累计回归

完整命令、基线和输出路径保留在独占树 `build/release-review-20261116/`。前期输出采用新建TEMP子目录；所有产品检查均未启动游戏，编译只读安装依赖。

- 初始完整编译526源码、63PNG、18引用，0错误/103警告。四修复组合及加入Winchester后的315组合也各完整编译通过，未部署。实际使用游戏主仓 `tools/build_review_candidate.ps1 -SourceDirectory <本轮src> -OutputDirectory <独占TEMP路径>`；已核入口/构建工具与候选版本一致。
- 发行DLL实际构建源`76fab0582b4ec922a3d61c35c04f47ea6914adf7`，526源码/63PNG/18引用，0错误103警告，产物保留`build/release315-product/EtgMultiplayerMod.dll`；scratch已安全清理。其后的文档/测试提交不改变此产品源码。
- 结算265/0、Outcome36/0、完整Past演出484/0、时长55/0、Boss计数83/0；原生页与画面仍是CLR端点。
- 路线419/0、捷径入口390/0、隐藏入口260/0、Eevee接力243/0、延迟重开22/0、回前厅159/0、个人菜单208/0、取消加入115/0、换房259/0、Steam在途292/0；LAN入口250/0、两个负控40/64失败，地址族60/0、负控12失败。
- 传送眼246/0，真实DrillRoomRecoveryActive已抽取；枪魂online18/0、真实helper/live/断线216/0、世界回放86/0、个人魂堆41/0；journal位移新专项包含在商店221/0。Hero1434/0。各自局部端点不当作一次联合完整恢复。
- 普通模板、变体目录、终态/中继、恢复目标、网格租约/身份、双持、蓄力倍率、持续枪口、反射资格/暂停、铲子退休、链电连线/直接伤害、玩家爆炸、LifeOrb、390范围伤害、601权威/线协议均运行现役专项；有效旧控与当前结果分别保留。变体目录候选94/0、旧93/44指定失败；runner成功显式exit0，避免继承预期负控的退出1。
- NPC维护先在c5f组合执行21组3500检查、64个有效负控；GunSoul尾段整合后四组690检查及四新负控6/16/2/2失败。原输入归属不改为最终315全量结果。详见[NPC报告](../../../tests/NpcReleaseReview1158.md)。
- 最终315候选`c44309d3`由第八工作者独立重跑schema256、Jail92、Ox150、Gunsling192，690检查零失败、编译/运行/runner全0；输出[执行摘要](journal-execution.json)。另schema319/Shop221/Winchester732按实际提取成员与输入差量核对可用于当前限定范围，保原执行HEAD，不伪称已全部重跑。
- 相邻主动道具维护`49ad6ce7`/`ab5914c2`补真实移动关联和提交flags。authority342/0、19变异有效，submit74/0、2红控与9变异有效；Anscombe独核接受。整合树最终两组另跑342/0、74/0，编译/执行/runner退出均0，见[相邻执行摘要](active-item-adjacent.json)。0.6秒移动及ownerAcked世界半部是显式模型，不执行telefrag/清房/Harmony，径向执行为抛错端点；不以旧application-gate负控单独证明“未应用却回执”，telefrag仍以Prototype独立专项为证。最终只改测试/文档，无产品改动，不重编DLL。
- 协议单一来源10/10；315握手兼容30/0；opcode当前218值全部可达、策略检查与内存变异负控成立。静态可达不等于真实网络执行。

## 失败与兼容边界

首轮四伤害夹具缺`applyingEffectAttributionSlot`、取消/Ark/Foyer/Eye/mesh等夹具缺并行新增恢复依赖，均未进入行为执行；补真实提取或限定模型依赖后另跑。隐藏PowerShell默认GB2312使git show源码失真，输出命名前缀/SourceDirectory参数误配，以及UTF8包装器调用失败，均保留原日志，不当产品负控。真正的旧业务FAIL和交叉拒绝也不改写。

旧`test_player_shot_production.ps1`及`test_revival_receipts.ps1`仍含取消的SHA门，按规则不执行，记BLOCKED；玩家生产采用现役`test_player_shot_production_temp.ps1`的真实生产/中继/恢复专项，Hero另有真实方法/IL检查。未把旧runner当当前已通过，也未绕过其保护删除历史产物。

新CJ17尾段是可选uint团队水位：新版读旧载荷，旧无尾段保持unknown，不推断其已消费历史；旧插件拒绝新尾段。回滚需升级前恢复资料。HCP15未变。老版本和未来格式边界、截断/额外尾段均按真实codec验证。

已知未完成：#710经济baseline、#860 Goop旧失败、完整反射原生语义、#1159的274湮灭来源、Synergrace/Lost/医生本人普通服务恢复以及全量武器/表现边界。发行不补原#1144 3/4、#667 2/4、商店0/4、枪魂0/4或父总表勾选。

本轮没有Unity/实机、实际Steam/LAN、异地四端、像素、正常难度和全流程验证；没有WINDOW，N/T不适用。本机正式插件仍271。

## 双包与清理

上一运行依赖输入已实际下载Gitea v0.284.0整包asset27。独立包审查发现BUILD-INFO全文匹配会把版本号315误当兼容代315；`164a83df`/`76fab058`改为三个具名字段各唯一且精确匹配，4正/12反例均符合，原工具12反例误放。Rawls独核接受，旧包依赖继承不受影响。首包技术391项通过、说明PARTIAL：慢速晚Identity/回压及Prototype晚回执/压力缺述，相对证据链接在包内无目标；补齐说明、改绝对tag链接后另建最终双包Build399项通过，[包构建结果](package-build.json)。Mendel实际打开最终两包说明，独立Verify391项通过并接受，见[结果](package-independent.json)。插件0.315.0、compat315、wire255、63嵌入资源，整包12个core。

PR1160回读`merged=true`，合入`709ba977a2539f950f877c97a6cbfd96101df33c`；本地先快进与origin/main一致，再创建同目标tag `v0.315.0`。Release9先以draft上传插件asset28（`EtG-Multiplayer-v0.315.0.zip`）与整包asset29（`EtG-Multiplayer-v0.315.0-full-20261116.zip`），从实际Gitea下载两附件到新独占TEMP目录，现役Verify391项通过；见[真实下载检查](package-downloaded.json)。随后公开为`draft=false/prerelease=true`，回读tag、Release及两个附件元数据成立，见[发布元数据](published.json)。没有用本地构建包冒充下载件。仓库README、当前Goal/状态、发行台账与专题均更新；tag内证据是合入前快照，发布后事实在main本文件，不移动tag。

发布后独立API审计确认Release/tag/PR1160和附件、累计边界成立，但Basic/匿名网页GET均404，先记网页可访问性BLOCKED。主线程用该私有Gitea正常登录表单建立仅内存session后，精确tag证据链接与Release页均200，正文及双附件名可见，见[网页结果](private-web.json)。未改链接、tag或发行包，旧404观察保留；这不是产品或包失败。PR1161已合入发布文档，#1158更新5/5并关闭，结论短评139字；#1159仍open、0/3。

现役runner已清的生成物按各result保留证据。主线程另按已记录命令的独占TEMP输出，核绝对目录、祖先/子项无重解析、owner及无活跃消费者，逐文件清除剩余生成`.cs/.exe/.dll/.pdb/.rsp`；保留日志、结果及保存槽夹具生成的两套最小fixture-config输入。记录在`build/release-review-20261116/cleanup-owned.json`，没有递归删除、没有回收量统计，也未在清理后补记测试通过。仍保必要候选、上一包和当前复核输入；旧清理BLOCKED不续删，不触local、正式插件、资源、存档或配置。

外部审计结束、无读取消费者后，按同样路径/祖先/owner/进程核验，仅删除说明纠正前的双ZIP和已完成Verify的实际下载双ZIP；保最终发行包、当前DLL、上一full输入及轻量结果，见[收尾清理](cleanup-final.json)。下载证据记录的是删除前真实执行，删除后未补记复跑。新submit输出的local最小result保留；现役`tools/prune_local.ps1`执行仍要求已取消的`ApprovePlanSha256`，记BLOCKED/NOTRUN，不改入口或另法删除。此前保护拒绝不重试。
