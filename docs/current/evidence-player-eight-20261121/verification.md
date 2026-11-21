# 八项反馈：离线与独立核验

## 新增协同宝箱反馈 #1355 / PR1356

起始main70d16e3e，产品795cb7e3（compat332/wire255），PR1356已合入a8aa1d4d，#1355保2/3行政关闭；只改Boss奖励函数的两处原生宝箱出生及其环境同步衔接。Ampere独核安装DLL实际调用和Chest_Synergy资源；Plato独核接收/回放全链，指出40字节接纳、出生期间破坏、协作位移与锁缓存四个反例，补修后有限接受。没有实机、部署、发行或WINDOW；原八项旧结论保持。

| 检查 | 结果与范围 |
|---|---|
| 主检最终产品编译 | r3：549源、63PNG、18引用，0错100警告；源码/DLL输入由现役入口清理。r1/r2早期编译不冒最终验收 |
| 新套件主检独立执行 | 13场景836项、0失败/异常，compile0/run0。实际产品出生捕获、Build/Handle/Drain、来源携带、开箱/major，真实完整性头与环境包switch、实际快照foreach |
| 新套件作者负控 | no-record、envelope40、carry-lost、birth-wait-lost、major-gate-lost、major-hp-gate-lost、instance-lookup-lost、origin-lost、coop-lock-lost九项均compile0/run1并命中指定行为失败；主检读取报告，不冒独立重跑 |
| 相邻候选 | Epicurus独立执行ChestBreak16例3317项，内置旧基线3项预期失败；神龛224项、原生初始化IL22项过 |
| 相邻缺证 | SourceRetirement/ChestRevival/SessionReset因既有Rat入口缺依赖编译失败；BossRevival因既有nativeDeathPageOwnsSettlement缺依赖失败，均未执行行为断言。5个既有文件只补本次依赖，不改期待 |
| 协议/分派 | 主检版本真源9项过；opcode219/219可达、0不可达，既有93策略差异保留 |

新夹具原样提取3个原生Spawn重载与HandleCoopChestTransform，真实Harmony patch作用于模型奖励调用点/Initialize；安装游戏DLL的IL另核真实两调用签名。Unity克隆、出生调度、帧动画完成、物理和传输均为显式端点模型，不证明实际像素/帧序；合成flags不证明每种组合原生可出现。coordinates第13例直接Record检负数/小数XY和非零Z；真实Boss调用仍整数XY、Z0。单机、重复、仅终态晚加入、出生未完opened/major、携带先到、场景未就绪/恢复等待、换层丢弃pending、协作位移/锁缓存及畸形输入均有具名行为覆盖。

所有路径位于`C:/Users/admin/AppData/Local/Temp/`：

- 主检最终编译：`etgm-synergy1355-build-r3-20261121/result.json`。
- 新套件主检正控：`etgm-boss-reward-chest-run-d7c85eab4c4342f7a155ce5a9a5a58b4/result.json`。
- 作者最终正控与九负控：`etgm-boss-reward-chest-run-f7e69ec30d2b45b4a02ec67d0fe6c2d6/result.json`。
- 实际资源与DLL：`etgm-synergy-chest-native-20261121-8066868c8bca/resource-facts.json`、`native-il-facts.json`；只读原资源，无副本入仓。
- 相邻命令/边界：`etgm-1355-adjacent-summary.md`；输出为`etgm-1355-adjacent-{chest-break,shrine,retirement-v2,revival-v2,session-reset,boss-revival}`。

主检新套件命令：`tests/test_boss_reward_chest.ps1 -SourceDirectory <候选>/src -GameDirectory <游戏根> -DecompiledRoot <主仓>/decompiled -Case all -Mutation none`。作者负控为同入口`-Mutation all`。完整编译用主仓`tools/build_review_candidate.ps1 -SourceDirectory <候选>/src -OutputDirectory <r3独占目录>`。

新套件及完整编译已清生成源码/DLL/EXE，只保轻量结果；相邻retirement-before、retirement-adapted、retirement-v2、session-reset的生成源码删除被工具策略拒绝（blocked by policy），记BLOCKED，不换方式、不改ACL。三个本轮隔离worktree净树且已提交，经绝对路径、祖先无reparse、owner及可读进程字段无消费者核查后由git worktree remove清理。所有旧失败保留，不触local、正式插件、资源、存档或.codegraph。

## 原八项反馈

2026-11-21。基线9193331a，PowerShell7 / NoProfile。所有游戏原生代码只从现有decompiled只读提取，未提交反编译源码或程序集。下表不等价于Unity、Steam、双端像素或实机全流程验收；本轮未实机、未部署、未使用WINDOW。

| 子范围 | 实际验证与结果 | 独立性和边界 |
|---|---|---|
| #1342黑暗r4 | 完整547源0错100警告；Integration32、Enumerator18、Transport26、静态wiring5、Visual原控制30/复用978，旧复用负控exit42 | 产品由主检实现，Gibbs/Pasteur分别指出并复核本地阻挡/多房抢占/主机全局污染，Avicenna独立执行。r1/r2不是最终证据；r4四机制runner因清理BLOCKED exit1，compile/run均0 |
| #1343/#1344碰撞375f7e15 | 完整549源0错100警告；桶196与3负控，翻滚78与6负控 | Hubble实现，Pasteur独核发现并复核非桶pre副作用补修，Avicenna独立执行。负控命中指定失败run1且runner0。冻结镜像冻碎未修；实际碰撞/像素未验。纯常量c55410fc升compat331后待最终整合编译 |
| #1345个人补弹61404d8b | 原生补弹48/0、实际outcome316/0、548源0错100警告 | Russell实现，主检独立执行并对照原生/调用链；网络为SINGLE_PLAYER，删除实际D21赠弹，不新增理论coop补丁。PR1347已合，2/3行政关闭 |
| #1346延后亡语1b3d776f | 捕获21/0、548源0错100警告；实现者修前8败 | Fermat实现，Hubble独核普通亡语/死GUID消费，主检独立执行。新增ordinary夹具不覆盖Meduzi特殊资源，原生调度与像素未验。PR1348已合，2/3行政关闭 |
| #1341结算a5847f44 | 最终296/0独立执行，作者12负控、死亡22/用时55/Boss83/前厅159，548源0错100警告 | Pasteur实现，Gibbs独核发现并核销final先于life的未暂停反例，Avicenna独立最终主套件。Hero1436/Clone327/恢复185/死亡入口36是实现者先前不变路径结果，不冒独立执行。PR1353已合2/3 |
| #1352幽灵b22c6759 | 呈现38/0、收发48/0独立执行；旧9193331a四槽client指定失败，host通过 | Fermat实现，Hubble从实际Objects[197]资源引用独立核层级、原生getter/Awake及材质清理，Avicenna独立执行。PR1354已合2/3；像素/帧序未验 |
| 合并main e1584587 | 完整548源/63 PNG/18引用，0错误100警告；协议9项通过，opcode219/219可达 | 主检执行，compat331/wire255；编译私有DLL已清理。opcode policy既有93差异不冒已修，不等实机 |

## 可定位的执行记录

所有目录位于`C:/Users/admin/AppData/Local/Temp/`，是本轮预先独占输出；`result.json`为命令结果，源码和二进制不入Git。

- 黑暗r4：`etgm-darkness-independent-build-r4-20261121-a837c6d2`；`etgm-light892-independent-darkness-r4-{integration,normal,transport,enumerator}-20261121-a837c6d2`。
- 黑暗首版/第二版及真实旧基线负控：`etgm-1342-independent-evidence-20261121-4c763a59/verification.md`。负控命中`client room event cannot mutate global lighting before host state`；仅证明该旧缺陷，不能替代r4新host场景反例。
- 碰撞：`etgm-collision-independent-build-375f7e15-20261121-b9a6c731`、`etgm-collision-independent-kickable-375f7e15-20261121-b9a6c731/build`、`etgm-collision-independent-roll-375f7e15-{None,Collision,Duplicate,Source,DeathFlag,Freeze,Mask}-20261121-b9a6c731`。
- 补弹：`etgm1345-independent-native-ammo`、`etgm1345-independent-outcome`、`etgm1345-independent-build`。
- 亡语：`etgm1346-independent-capture`、`etgm1346-independent-build`。
- 结算/幽灵独立命令与负控原文：`etgm-independent-settlement-ghost-20261121-67dfab82/verification.md`；结算作者完整分版本结果见`etgm1341-handoff/verification.md`与`final-review.json`。
- 最终合并编译：`etgm-feedback-eight-integrated-e1584587-20261121/result.json`。
- 幽灵资源只读证据：`etgm-feedback-eight-20261121/ghost-shot-resource-evidence-1352.json`及同目录`ghost-shot-resource-audit.py`。从实际数据库索引197的枪模块引用解析Pea_Projectile：根只有Transform/SpeculativeRigidbody/Projectile；直接Sprite子级含唯一tk2dSprite/MeshRenderer（启用、layer22），局部零位置/单位旋转与缩放，attachParent空。独立复核重新解析原始四bundle而非只读作者报告；无资源副本入库。

## 清理与失败

完整编译由现役build_review_candidate完成输入/DLL清理，仅留轻量报告。灯光与碰撞局部输出因owner与当前SID不一致被现役入口拒清，记录BLOCKED；曾发生的自动策略拒绝同样保留，不改ACL、不搬移、不换入口重试。库存及亡语旧拒清记录也保留。未操作local、正式插件、资源、存档、配置或.codegraph。

测试中的Unity/Harmony/物理/收发桩及提取的原生方法各有范围；计数仅说明覆盖断言执行，不是产品完成率。七项确定修复已合入，丢弃尚未定因，不能宣布八项全部完成。

丢弃审查者另外读取实际UI资源和安装DLL，核按钮/图标/相机/碰撞/显示事件、原生G长按与Tab地图入口、Mod前缀及物品领取/恢复字段。入口40/0、个人菜单636/0为审查者离线结果，没有独立实机鼠标命中或具体物品状态证据。未知反馈未作猜测修复、未建无对应修复PR的占位票。

丢弃实际UI轻量证据保留于TEMP的`etgm-feedback-eight-20261121/inventory-ui-assets-20261121.json`，含三份UI控制器、按钮/面板引用及祖先状态；后续图集/碰撞链/DLL核对仅有该审查会话工具输出，没有独立落盘文件，不冒完整可重放证据。

收尾只读检查五个本轮worktree的解析绝对路径均在该TEMP任务根内，祖先无重解析点，owner均为Administrators；可取得的进程ExecutablePath/CommandLine未发现消费者，不保证不可读字段。保留库存树未定因测试及其输入；其余树含已被拒清理的测试产物/证据，不重试删除。全部子代理已关闭，未建立后台同步。
