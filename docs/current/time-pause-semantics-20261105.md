# 时间与暂停族：语义审计与开放候选

日期：2026-11-05。只覆盖一个机制族，**15项矩阵、2项证不足附录、3项独立八段判定、3张Issue与3张开放PR**。A=1、B=2、C=0、D=0；规则已自主确定，无用户拍板项。#418末审曾退勾1/4，r3重编译与独立静态接受后恢复3/4（本轮+2）；#419/#420各3/4（本轮+0）。原生C4均未执行，不当玩法完成率。

## 2026-11-12 当前适用边界

原15项矩阵为历史覆盖索引，不是当前全族验收。本轮#418/原PR429正常融合Clone及前厅A `d1f2554c`，255/0.255.0。r1手表D8与现役PlayerItemPoof重复，448源编译及opcode失败，Python7文本通过不能洗绿；独立核后仅迁新手表上报FE、状态D9保留；修补`adc3ee5c`独立完整448/73编译、7项文本和opcode190可达/policy189/reasons0通过，内存自测正常检出，不当Unity玩法验收。旧388/154结果不冒本版通过。#419经PR778已合入关闭、保3/4(+0)/C4未验；API/祖先核确认#420/原PR428此前随PR715合入关闭、保3/4(+0)，本票不重做、不新增其验收；此前组合段误标未接受已纠正。旧矩阵/勾选/失败保原，当前各票进度以票面和专题新段为准。

## 基线与范围

审计起点`7b4023da`，三份实现树基线`f6d04783`。主树其他会话已推进#87/#91/#93/#94/#121，最新核到`7dfe35df`；这些不是本票候选内容或已接受产品。相关菜单、手表、协议原基线均151。主树出现他人tracked WIP时只读，转净后仅独占稀疏worktree编辑；不切主树分支、不写共享构建/原生产物。

当前正式下载仍**0.151.0 / 协议151**。手表新载荷选**154 / 0.154.0、0xD8/0xD9**：开放PR424用152、PR426用153，本轮不复用它们、不包含/合并其功能。#94已合入0xD6对白，本票仅迁自己原D6/D7号，未合入其源码。两个个人菜单不改协议。

反编译是只读行为事实，wiki只索引覆盖面。手表wiki写1/60、两表1/3600，源码实际0.01起点及来源乘积，以源码为准，不改原数值。下表src锚点是审计基线；新候选状态另列，避免把旧行号当当前main实现。时间类不是都写Time.timeScale：RadialSlowInterface改目标LocalTimeScale，敌弹速度道具改属性，分开处理。

## 机制矩阵

| ID | 机制与原版行为／只读锚点 | 单人／本地双人假设 | 基线src／票面与本轮处置 |
|---|---|---|---|
| T01 | Super Hot Watch：双人移动比max、连续`.01→1`、持有者roll覆盖；`decompiled/SuperhotItem.cs:13`/`:19`/`:22` | 共屏、直接访问两人身体、共享钟；四人分房需新参与规则 | 基线`src/EtgMultiplayerMod.cs:7909`pose不带这组事实，Stats不是实时输入。#418/PR429：A全楼层合格max，主机合成、客机只应用 |
| T02 | 手动暂停：菜单、GameManager 0倍率及m_paused；`decompiled/GameManager.cs:2241`/`:2263`/`:2281` | 一个暂停位、菜单权限与恢复流程 | 基线Menu`:154`/`:217`/`:229`仅菜单/离会/上传。#419/PR427：B个人菜单/本人锁，不贡献世界暂停、不新增免伤 |
| T03 | 长按选枪：锁targetPlayer却注册UI全局0.05；`decompiled/GameUIRoot.cs:1376`/`:1377` | 个人选择借共屏慢钟 | 所查基线`src/EtgMultiplayerMenu.cs:143`菜单安装表未定位轮盘钩子。#420/PR428：B保UI/输入/换枪，只取消网络轮盘直接慢速 |
| T04 | Bullet Time：RadialSlowInterface、invariant计时；`decompiled/TimeSlowPlayerItem.cs:30`/`:34` | 本地房间目标与屏幕后处理 | ActiveEffects`:1156`的RadialSlowItem分支不包括此类；径向接口`:136`改AI.LocalTimeScale。纯同步移交，不造全局钟语义票 |
| T05 | Aged Bell类RadialSlowItem：activation改目标LocalTimeScale、结束归1；`decompiled/RadialSlowItem.cs:98`/`:132` | 原本本地双人也可重叠，不能先臆造新四人叠加规则 | ActiveEffects`:949`/`:1128`/`:2894`已有客机请求/主机执行，主机本地原生；有局部接线不代完整验收 |
| T06 | Sunglasses：爆炸总线订阅、每物品倍率、静态Active为持有者roll加成；`decompiled/SunglassesItem.cs:38`/`:66`、`DodgeRollStats.cs:41` | 一爆炸总线/钟/静态活跃位 | 基线`src/EtgMultiplayerMod.cs:1367`调用主动道具钩子，`src/EtgMultiplayerActiveEffects.cs:696`安装表未给此被动来源的专用适配证据；移交爆炸/时钟事实，不另造新规则票 |
| T07 | StickyFriction hit-stop：命中/爆炸摩擦项相乘写全局钟；`decompiled/StickyFrictionManager.cs:64`/`:84` | 本地伤害/爆炸共用时钟 | Projectiles`:1183`展示钟随本端BraveTime，不证明主机统一世界钟；给#8事实，未实测/未定新玩法 |
| T08 | Table Tech Sight：普通分支全局慢速、协同RadialSlow；`decompiled/TableFlipItem.cs:470`/`:171` | 翻桌借团队钟或本地房间效果 | Blanks`:393`只接blank、Environment`:725`只接flocking，不证明慢速覆盖；同步移交，保分支区别 |
| T09 | Liquid Valkyrie/Bloody Eye：本地两人敌弹速度属性相乘；`decompiled/PlayerStats.cs:106`、`Projectile.cs:593` | 可读两人属性、一敌弹世界 | Stats`:176`有属性镜像，Mod`:8432`只是读数，未证明远端值进主机消费者；不是全局Time.timeScale，移交属性/弹幕核实 |
| T10 | BossKillCam：最后活Boss死触发、0.2目标、锁本地玩家；`decompiled/HealthHaver.cs:965`/`:989`、`BossKillCam.cs:65`/`:77` | 共镜头/钟、本地玩家表 | BossDeathView`:85`及wire有表现接线；#84已接受主机native=true/客机false。沿#332既有归属，不改他票验收 |
| T11 | Boss入场冻结：GenericIntro注册0、锁玩家、清自身；`decompiled/GenericIntroDoer.cs:566`/`:568`/`:871` | 本地两个席位与共屏 | BossAssembly`:241`/`:577`有网络集结确认，`:178`分流客机；基线Bosses`:1480`Begin不注册0，旧注释非行为。余同步归#332 |
| T12 | Convict上车尾声：Primary/Secondary参与、0→清；`decompiled/ConvictPastController.cs:375`/`:462`/`:469` | 尾声只认本地两人 | ConvictDeathReplay`:211`已有重放；冻结不是新机制，跨网上车参与门尚未证需新规则，不凑票 |
| T13 | DodgeRollGameSpeedChallenge：本地玩家roll加速到上限；`decompiled/DodgeRollGameSpeedChallengeModifier.cs:18`/`:33` | 一ChallengeManager/房/钟 | RecoveryState`:427`仅恢复挑战模式，不证此modifier适配；交挑战族继续，未定/未开票，不叫完美闪避慢镜 |
| T14 | 挑战揭示慢速：显示modifier时0.1→恢复；`decompiled/ChallengeManager.cs:184`/`:242` | 一UI、一当前挑战房 | `src/EtgMultiplayerRecoveryState.cs:90`/`:427`只捕获/恢复模式，不证明揭示时间/UI消费者同步；跨族未定，不在本轮硬凑规则 |
| T15 | 加载/真正结算冻结：GameManager来源0；`decompiled/GameManager.cs:2224`/`:2256` | 一加载/暂停流程 | Floors`:374`现楼层权威、Lifecycle`:422`/`:439`多人结算冻结。已有流程，不让个人菜单误清或退回单人结算 |

分类：3项新语义靶点；5项至少有相关接线/现役流程（T05/T10/T11/T12/T15，不冒称整项通过）；5项同步事实移交（T04/T06/T07/T08/T09）；2项跨族未定（T13/T14）。这不是产品验收分母或完成率。

## 证不足附录

- “完美闪避慢镜”：`decompiled/PlayerController.cs:3780`擦弹通知、`KiPulseItem.cs:138`ForceBlank/roll加速链，在所查范围未证明该慢镜。实际读取[Dodge Roll (Move)](https://enterthegungeon.fandom.com/wiki/Dodge_Roll_(Move))，未读FSM/资源不在结论覆盖；不宣称原版绝无、不建票。
- [Blue Guon Stone](https://enterthegungeon.fandom.com/wiki/Blue_Guon_Stone) wiki有受伤慢速索引，但未绑定实际prefab/组件/字段，不能拿普通PlayerOrbital回调或另一件受伤道具冒充；只列待核、不编行为/票。

## 三项判定与PR

| Issue | 机制／已定规则 | 原版锚点 | 开放PR／候选 | 协议与当前进度 |
|---|---|---|---|---|
| [#418](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/418) | 手表：A全楼层合格max，每持有者roll覆盖与多表乘积 | `decompiled/SuperhotItem.cs:19` | [PR429](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/429)，既有候选上续修首次准入 | 154/0.154.0、D8/D9；3/4（+2），本次独立静态接受、原生未验 |
| [#419](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/419) | 手动暂停：B个人菜单，不暂停世界、不新增免伤 | `decompiled/GameManager.cs:2263` | [PR427](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/427)，`9b70deae` | 不动151；3/4（+0），原生未验 |
| [#420](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/420) | 选枪：B保原UI/换枪，取消自身网络慢速贡献 | `decompiled/GameUIRoot.cs:1377` | [PR428](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/428)，`f54f04dd` | 不动151；3/4（+0），原生未验 |

每票有八段：wiki/反编译原行为、假设、具体破坏点、至多两个候选及代价、已定推荐理由、实际影响/协议、静态判据、后续原生。不是把“没同步”独立再开语义票。详细实现/失败/命令分别见[手表](issue418-superhot-clock-20261105.md)、[个人暂停](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/branch/fix/419-personal-pause/docs/current/issue419-personal-pause-20261105.md)、[轮盘](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/branch/fix/420-personal-gun-select/docs/current/issue420-personal-gun-select-20261105.md)。

### 方案代价补齐

无影响项也明确写出，不增加原票验收条件。未选方案只分析，不声称实现。

| 票／方案 | 协议 | 表现与UI | 存档 | 旧版兼容 |
|---|---|---|---|---|
| #418 A全楼层max（采用） | 新移动比/roll/表数上报和合成状态，154、D8/D9 | 跨房移动也影响所有人的手表钟；无新增UI资产，按版本/票面说明规则 | 不改槽位/序列化或物品数值 | 151/152/153不能混连154；旧未发行154 D6/D7候选不混装，拒混连仍未实测 |
| #418 A同房max（不选） | 还需房间归属与每表参与集合、revision | 条件难解释且仍拖别房；须额外说明同房范围 | 无需持久化房间时钟，不改存档 | 新布局不与旧版混连，未实现 |
| #419 B个人菜单（采用） | 无线布局变化，151 | 保原菜单内容，本人输入锁；无免伤，显示风险提示 | 不改存档或暂停持久字段 | 线语法不变；旧端保原暂停行为，混版玩法未验证 |
| #419 A主机团队暂停（不选） | 权限请求/状态下行及新revision | 主机仍能拖住别人；需权限/冻结提示，世界暂停不代表全员菜单打开 | 不保存临时冻结状态，不改存档 | 需拒旧版混连，未实现 |
| #420 B个人轮盘（采用） | 无线布局变化，151 | 保原UI/换枪，去直接0.05项；失去慢动作帮助并提示伤害风险 | 不改枪库存或存档 | 线语法不变；旧端仍注册慢速，混版玩法未验证 |
| #420 A全局轮盘慢速（不选） | 开关席位/并发关闭/状态下行及新revision | 个人仍拖全队，需团队慢速/开菜单来源提示 | 不保存开菜单席位，不改存档 | 需拒旧版混连，未实现 |

静态判据锚点：#418 `src/EtgMultiplayerSuperhot.cs:125`要求首入层前不改seq/样本、`:94`不读动态loadedFloor、`:145`只清自身source；#419开放候选的`src/EtgMultiplayerPersonalPause.cs:41`接实际手动入口、`:118`关闭仅个人页、`:17`限原菜单靶，`src/EtgMultiplayerMenu.cs:218`/`:227`保离会/上传接线；#420开放候选的`src/EtgMultiplayerPersonalGunSelect.cs:22`只换Register/Clear operand、`:40`网络不注册、`:53`按本次登记收尾。锚点各归本票分支，不拿main不存在的文件冒充现状。

## 独立反驳与真实命令

实现、命令执行、独立只读审查分开；没有借用他票编译，也没把字符串checker当原生通过。

- 手表：初版7/7文本检查及编译绿，仍被独立审查指出pendingStartSeen误将本端落坑清全队钟、hosting提前接管却未计算。r2修后曾获定向接受；末审第三处P1（主机落坑经HandleFloorReady清客机loadedFloor，Tick误排两表项）撤回无阻断接受、退勾1/4。r3入口一次准入、Tick只读superhotFloor；先增强既有checker抓旧产品两FAIL，再修为7/7，独立actual diff静态ACCEPT并恢复C1/C2。旧失败/绿结果均保留。
- 暂停：初版11/11文本绿，仍有本人NoInput触发楼层未就绪并停远端弹幕；只接现役readiness剥本项key/原finally还回，修后12/12和独立定向接受。关闭相对输入更新的真实相位仍未验。
- 轮盘：初版6/6文本绿，仍有F9跨态漏清/误清共用UI/Boss来源及readiness缺口；修后只实际会话接管、按本次登记收尾、现役锁检查，7/7和独立定向接受。保正常每进程一个原生玩家边界，不建立弱表/时钟框架。
- 手表opcode入口曾缺稀疏树Roslyn引用，随后D6/D7策略审计delta漏登记失败；只增可选ParserDirectory与两项State登记。r3迁D8/D9后重新核170/170reachable、policy169/reasons0，PS7语法0错误。旧失败不改写。
- Cecil仅只读元数据/IL：实际iterator/暂停靶/栈/标签、candidate版本与方法；没有执行游戏body、Harmony、Unity/Wwise副作用。

合法构建入口是#414开放PR417正常整改版本（工具源`c9be5d38`），直接SourceDirectory读各自树，不复制main源码、不执行旧hash/local入口、不合并工具PR。#418本次r3重新PlanOnly/完整私有编译，其余保各自既有记录：**388源/63PNG/18引用、csc exit0/0错误/73条既有警告、child EXITED/drained=true、scratch DELETED**。编译仅资格，原生C4均unverified。

| 票 | PlanOnly独占TEMP | 最终候选独占TEMP |
|---|---|---|
| #418 | `etgm418-plan-r3-f254636f94c1425887370c3cb323f02f` | `etgm418-build-r3-63fd3a2ac24f409784b4d2a0c1eb4bab` |
| #419 | `etgm419-plan-09dd3010469b4149b777305d4d9cf39a` | `etgm419-build-52a380251ded40d4b5338df151b8ea1f` |
| #420 | `etgm420-plan-867322b281994cb58f03f9a85f8208c4` | `etgm420-build-6a353c3c756c4897875c3e4a06d7f36b` |

## 自主决定与移交

无需用户拍板：手表全楼层max比同房多加条件更贴原双人且可解释；ESC个人菜单比主机团队权限更小、不拖别人；轮盘保个人选择仅去直接慢速。两个菜单NoInput可按原版撤本人表贡献，不额外保菜单手表资格、不承诺最终总倍率不变。

T04/T06/T07/T08/T09已在#8评论移交径向/全局来源/属性消费者事实；T08原移交只明确翻桌协同，本次另补普通分支`decompiled/TableFlipItem.cs:470`注册全局倍率、`:474`缩放时间累计、`:479`清自身来源，建议分别核主机时间/持续期，不把协同LocalTimeScale当全量覆盖。T10/T11沿#332现有集结/展示链建议核时间，不要求客机重跑原生killcam、不改#84接受。父票正文/勾选/排期未动，纯同步项不再开语义票。

## 环境、清理与下一步

未游戏/Steam启动或停止、未原生/双端/像素验证、未部署正式插件/资源/存档配置、未碰save_backup/local/.codegraph，不推main、不合并/关闭票、不发行。三个topic提交均明确路径审diff/index，逐待推提交仓库安全检查并正常push，远端tip核对；#418本次修正`56170700`、其余候选未变。NAS可用，无待推UNSYNCED；晚到main`c20a2471`仅新增#329专题，不改变本次源码/消息核验。

构建工具已清自己scratch/rsp/原始编译日志，保当前候选DLL/result与最小旧失败结果。三份旧树此前均已移除；本次#418实现/验证树已核绝对路径、祖先/子级重解析点0、活消费者0、依赖/未提交内容/远端tip后正常移除，目录不存在，分支/PR保留，历史local/资产未materialize。只为实际收尾记录另开仅docs稀疏树，源码与编译资格仍是`56170700`，不冒称新编译。

先前TEMP重复API缓存、旧手表DLL、此前只读轮TEMP及本次fresh请求副本清理均被策略拒绝，删除未执行、BLOCKED_BY_POLICY，不换方式重试或统计回收量；必要输入为当前DLL/result、静态红绿、最终回读，其余请求副本因保护拒绝未清。独立最终文档回验确认矩阵/六候选字段/三票锚点/T08移交四项整改全部完成，未把文档回验当产品运行证据。

后续最值得先原生验证#418：正常四人同房/分房移动比、持有者roll、多表叠加/掉落/死亡/救起/换层/离会、命中碰撞/枪冷却及慢速心跳。再验两个个人菜单输入相位、实际风险/选项/图鉴/#19上传/真正冻结叠加。所有时间/发收判据STRICT；本轮**未用WINDOW**，没有实测采样窗，不补N/T。
