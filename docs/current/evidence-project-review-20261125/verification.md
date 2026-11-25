# 2026-11-25 联机审查离线验证

候选由 `b245760c` 隔离，最终以各修复 PR 为准。所有命令使用 PowerShell 7、禁 profile；输出为本轮独占 TEMP 子目录。下列是命令实际返回结果，不把静态检查、边界桩或源码数量计为功能完成率。反编译输入来自游戏根下 `multiplayer_mod/decompiled`，不纳入 Git。

## 第十一轮当前证据（基线2a504029）

实际修复PR1680：#1677/#1678/#1679/#662。实现、独立静态核验和命令执行分开；compat368/wire255，不实机、不部署、不发行，未用WINDOW。原失败、缺证与被拒清理不改写。

同伴独立执行汇总：`%TEMP%/etgm-1677-worker-position-20261126-033354-0731883a4cff46ff9cde5990d72026de/batch-summary.json`。五入口均使用适配测试树与integration/src，编译/执行/入口均0：`test_companion_position.ps1`193/0、`test_companion_source_flip.ps1`147/0、`test_companion_lute_buff.ps1`50/0、`test_companion_orbital_lute.ps1`192/0、`audit4-enemy-companion-clock.ps1`28/0。orbital内嵌50项不重复计入专项192。全部scratch清理passed，报告与日志保留；Unity/资源构建/传输为明确边界。通用runner原independentExecution=false字段已移除，该属性由实际执行者报告说明，旧输出不改。

同伴首独立构建`etgm-r11-1677-worker-fullbuild-20261126-031935-07bc4d574c0a47519e4a3ad62537b708`为600源、1错5警：BabyDragun消费sineMotion身份被误删。恢复实际SpecialID采集后，新输出`etgm-r11-1677-worker-rebuild-20261126-032201-a4631b0b092e4e75b79be6f70dad2cab`为600源0错48警，compiler/tool0、cleanup DELETED。该结果不代随后新增三产品的组合构建。

首组合`abb8a8e0`独立报告：`%TEMP%/etgm-r11-final-worker-build-20261126-034415-ce1a119d2db741748a1a402beb0a7139/independent-verification.json`。完整607源/63PNG/18引用，0错48警；香烟197/0、Meduzi57/0、被动Meduzi IL6/0、存心50/0（旧36/26失败）、Hello30/0均compiler/tool0。opcode228/228可达、policy reasons0及20条selftest目标捕获；225政策行按既有规则排除外层0x0F与退休接收only0x04/05，不能把三条计数差说成新增缺登记。各专项scratch已清，组合DLL按要求暂留作后续必要输入。

独立静核Carson确认存心shared namespace/ready/journal及真实drop链无新增阻断；Herschel报告`%TEMP%/etgm-r11-enemy-static-review-20261126-a1/review.md`确认C7共享接线无阻断，但退回香烟正常落坑材质及批量断连清理。被动实际DebrisObject.FallIntoPit IL明确实例化材质、切Brave/DebrisPitfallShader、_OverrideColor渐黑、延迟Destroy；当前Material65535使整帧拒收。批量ClearRemotePlayers未逐槽清view，源已退表后无法自愈。首197/0和607源编译没有覆盖这些缺陷，不作为最终接受证据；修复与新增反例继续在同PR。

作者结果、原失败及实际输入见`tests/review_heart_storage_transaction_20261126.md`、`tests/MeduziCorpseReview.md`、`tests/PlayerCigaretteSources.md`。香烟过期build-a/b/c三DLL删除被自动策略拒绝，保`etgm-r11-cigarette-build-20261126-d/cleanup.json`，未改用其它入口。旧清理BLOCKED均不触碰。

## 第一轮

| 范围 | 入口与结果 | 判定边界 |
|---|---|---|
| #1549 Goop | `test_goop_tail_retry.ps1` 当前58/0；审查基线36/2，命中两项必须重试反例；旧#851负控保留 | 请求调度与传输桩，未验真实丢包和几何重放；#860旧48/3失败不变 |
| #1552 宝箱 | `test_chest_source_retirement.py` 139/0，`test_chest_carry_recovery.ps1` 56/0 | 实际携带/计划/来源方法，含重问过期后失败升档通知及保存；放置位置、Unity生成和网络为明确边界 |
| #1553 发行元数据 | `test_release_packages.ps1` 合成Build/Verify53项通过 | 验加载器必需字段和范围，不计算或比较SHA；不是真实发行 |
| #1554 拳套 | `test_punchout_source_temp.ps1` Current26/0；ReviewBaseline仅新增多播切枪用例失败；ResetBaseline仍六个具名历史失败 | 提取真实伤害前缀、ACK、原生拳套代码；Unity碰撞与主机伤害验证是边界 |
| #1555 装备统计 | `test_vitals_equipment_temp.ps1` 当前20项通过；审查基线在同序号装备变更用例失败 | 实际AcceptPlayerVitals与装备解析；不证明长库存47字节完整性 |
| #1557 音频 | `test_authored_audio_capture.ps1 -Journal -Transport -Playback` 443/0及挂点元数据4/0；`test_player_impact_audio.ps1` 61/0；`test_dual_wield_operation_temp.ps1 -Suite ContinuousMuzzle` 当前27/0，历史baseline28/14、regression28/10精确命中原失败集 | 历史控制取审查前夹具；真实Wwise听感、Unity与网络未验 |
| #1558 激光伤害 | `test_boss_combat_camera_and_past.ps1` 行为83项、接线56项通过 | 真实方法的伤害参数和动画无敌判定；原生碰撞、像素与伤害未验 |
| #1559 休眠机关 | `test_moving_hazard_runtime.ps1` 独立执行7/0；完整572源编译0错50警 | 实际缓存方法，层级/对象为边界桩；物理纠偏未改、乘员/地格未验 |
| #1561 拳击收尾 | `test_minigame_authority.ps1` wire48项；运行时77项；审查基线主机最后收尾重入反例失败 | 原生Teardown为明确调用边界；教程/暂停超时未修 |
| #1562 按键导航 | `test_key_binding_navigation.ps1` 39项通过 | 真实链接方法，原生控件重建为夹具边界；Unity手柄操作未验 |
| #1563 历史墓碑 | `test_transaction_counterexamples_temp.ps1` 74/0 | Bloom仅用于历史反例；精确墓碑仍是生产判定 |
| #1568 空闲工作 | `test_shrine_transactions.ps1` 224/0；`test_gun_child_negative_cache.ps1` 10/0 | 实际枪分类/退休，空待办不分配快照及交易重试回归；未测帧耗或GC |

各候选用 `tools/build_review_candidate.ps1 -SourceDirectory <候选>/src -OutputDirectory <独占TEMP>` 编译完整插件，不保留候选DLL。独立编译均0错误，旧房间实现清理候选49警告，其余候选50警告。最终合并态`7bd142b8`实编译572源、63 PNG资源、18引用，0错误49警告；结果在`%TEMP%/etgm-review-combined-20261125/result.json`，生成候选已由入口清理。

## 第二轮（基线1da1e3e7）

独立输出仍为新建TEMP目录，PowerShell7禁profile。除注明的静态核验外，表内数字来自实际命令退出与结果；所有游戏引用仅编译/抽取，未运行游戏、Unity或Steam。

| Issue | 入口与实际结果 | 范围 |
|---|---|---|
| #1579 | `native/steamnet_bridge/tests/run_registry_fixture.ps1 -PostFix -ProbeSource <candidate>`：15559/0；旧probe同fixture有8100失败、来自9类请求；`build_bridge.ps1` bridge+probe编译链接过 | 真实桥C++＋SDK替身，11处真实请求各100轮；ABI4/27导出，未执行真实Steam probe |
| #1580 | `test_active_shield_lifecycle.ps1`：72/0；`-Mutation IgnoreEnd`72/17、`IgnoreOrdinal`72/4均exit1；`test_active_item_submit_profiles.ps1 -NoMutation`74/0、`test_active_item_authority.ps1 -NoMutation`342/0 | 原生ActiveShieldItem＋两实际Harmony钩；generic dispatch/pending/reset为AST投影，Unity/Steam未验 |
| #1581 | `test_mimic_beam_multi_emitter.ps1 -Mode Runtime`：wire419/0、多束56/0；`-Mode RealApi`编译通过 | 真实beam生产方法，组件/资源为边界替身；反向观察顺序、交错分片、独立stop/水位、失联和死亡清理 |
| #1582 | `test_gunjurer_absorb_phase.ps1`139/0；旧wire106/0、receive173/0、snapshot_refresh36/0及8变异检出 | 真实产品采样/收包/筛选方法；Wizard行为、Unity/传输为形状替身，原生Owner转移未验 |
| #1583 | `test_vitals_inventory_temp.ps1`最终分支81/0，`-Control Baseline`真实长库存反例失败；旧`test_vitals_equipment_temp.ps1`20/0；`test_vitals_recovery_containers.ps1`670/0 | 槽位重用、空清单、同批多包、退休最终头先到均覆盖；实际ClientJournal/CheckpointPlayer/完整HostCheckpoint raw容器，0/80/416库存与Crest空/有值；统计/Vitals/NPC内容为明确替身 |
| #1584 | 独立静核：先切割再空队列早退，活跃调度不变 | 无新增镜像测试，无真实帧耗/GC结论 |
| #1585 | 独立核验现役构建、定向入口及参数，旧硬编码输入实际已缺失 | 文档修正，未运行会创建local的旧入口 |
| #1587 | `test_recovery_meatbun.ps1`398/0；`-SourceRevision d8dde9b8`398/19、exit1；`test_npc_turbo_recovery.ps1`280/0 | 实际Capture/Inventory/ClientJournal/CheckpointPlayer/Apply＋原生受伤末尾清标；Vitals/Stats/NPC helper是边界，非完整真实伤害/存档流程 |

各产品候选均经主仓 `tools/build_review_candidate.ps1 -SourceDirectory <候选>/src -OutputDirectory <新TEMP>`：盾573源，Vitals574源，其余572源，均0错误49警告。编译输出由入口删除，保result；这些是各分支结果，不能替代最终合并态。

第二轮失败保留：盾首轮AST只查顶层漏try中的profile5，次轮缺真实WireProtocol.Revision依赖，两轮NOTRUN；修测试提取后才执行72项。beam首轮RealApi把noconfig放rsp导致重复System引用，修命令后新轮编译通过。Wizard首轮缺System.Core不能编译，补引用后139/0。Vitals首轮缺页场景误保留第0页重传而失败，过滤全部副本后原断言通过；产品count遮蔽曾编译失败，修变量名后通过；Baseline标量开关展开及旧装备替身缺字段也曾编译失败，修测试后分别取得真实反例与20项回归。以上均不冒称产品通过或删去旧结果。

Vitals独核还发现留场客机槽位复用、完整空清单、退休克隆版本及退休最终头先到后的历史回退；修复后由主控在`etgm-audit2-vitals-current-r4`执行81项通过。恢复容器r1/r2因常量声明锚点误含右值引用而NOTRUN，未编译；修测试锚点后`etgm-audit2-vitals-containers-r3`670/0，未开启肉包断言，不能代替最终组合。旧51/0及77/0只覆盖其当时范围。

最终集成产品`c59e5e08`：`etgm-audit2-integration-full-r1`完整575源、63PNG、18引用，0错49警；`etgm-audit2-integration-vitals-r1`81/0；`etgm-audit2-integration-containers-r1`显式`-ExpectMeatBun`，718/0，确认完整装备尾与肉包标记并存。实际RecoveryState的格式17/18及旧格式准入、肉包Capture/Encode/Decode/Apply分别合入。文件Pack/Unpack由Vitals夹具覆盖；容器组合不代真实Vitals/Stats/NPC内容、原生挂载、完整伤害或恢复调度。

共享runner扩展后重跑原肉包模式，`etgm-audit2-integration-meatbun-r1`因夹具未提取新依赖ReadRecoveryEquipmentText而COMPILE_FAILED（两处CS0103），未执行任何断言，保留原结果。补同来源实际helper闭包与空Crest边界后，`etgm-audit2-integration-meatbun-r2`原模式compile/run均0、398/0；`etgm-audit2-integration-meatbun-baseline-r2`重新选择旧d8dde9b8，compile0/run1、398/19真实失败，原断言未改。两轮scratch清理成功，仅保日志/result。

测试闭包修正合入后，`etgm-audit2-integration-containers-r2`再次运行显式`-ExpectMeatBun`组合，compile/run均0、718/0，scratch清理成功，确认共享runner两种模式可用。此后仅文档收尾，未因测试修正重复完整产品编译。最终共享文件独核确认肉包及格式兼容改动同时保留，既有beam/Wizard/盾/idle修复未被覆盖；文档复核将组合718项与原模式398项分开表述。

第二轮清理：native三执行区scratch、独立Wizard新轮scratch、构建候选、肉包正反例和Turbo scratch已由入口清理。盾独立清理及主控beam三输出目录清理被自动策略以 `blocked by policy` 拒绝，保留生成物及日志，不换方式续删；beam目录为`etgm-audit2-beams-runtime-r1`、`etgm-audit2-beams-realapi-r1`、`etgm-audit2-beams-realapi-r2`。其它尚有消费者的夹具输入保留至集成核验结束。local、游戏资源、正式插件、存档配置和.codegraph未动，未统计回收量。未用WINDOW，N/T不适用。

最终集成构建及恢复容器的scratch由入口成功清理。另一次对本轮自有Vitals/Wizard生成源码、EXE、DLL、rsp的清理在执行前被自动策略拒绝，仍为BLOCKED，未换方式重试。范围为`etgm-audit2-vitals-current-r1..r4`、`etgm-audit2-vitals-baseline-r1..r2`、`etgm-audit2-vitals-equipment-r1..r3`、`etgm-audit2-integration-vitals-r1`及`etgm-audit2-wizard-{wire,receive,refresh}-r1..r2`，均在TEMP；日志/结果与生成物一并保留。已拒绝的beam/盾目录未包含在本次命令内。隔离worktree保留供PR审阅定位。

## 第三轮（基线ecc041e9）

仅PowerShell7禁profile、独占TEMP输出；未运行游戏、Unity或真实Steam。以下是独立执行结果；完整插件最终组合另记，不把各分支编译拼成最终组合编译。

| 范围 | 命令/结果 | 边界 |
|---|---|---|
| #1589 | `python -I -B -X utf8 tests/test_gitea_sync.py`：15/0，exit0 | TEMP本地裸仓库，不向NAS测试推送；现有同步安全回归保留 |
| #1591 | `test_stats_convergence.ps1 -SourceDirectory <candidate>/src`：77/0；同新增夹具配旧ecc041e9源：77/6，exit1 | 原有70项通过，新增7项构成一段恢复序列；6失败不是6个独立根因 |
| #1592 | `test_player_name_utf8.ps1 -SourceDirectory <candidate>/src`：72/0；同夹具旧源72/17，exit1 | 两侧编译成功；严格UTF-8接收验证完整名字，不含Steam persona或GUI |
| #1590 | `test_active_shield_lifecycle.ps1 -SourceRoot <candidate> -Out <new>`：75/0；`-Mutation UnscaledClock`75/5，exit1 | 真正原生盾方法+Harmony边界，计时静态模型；旧#1580终态72项保留 |
| #1595 | `test_reload_scene_intro.ps1 -SourceRoot <candidate> -Out <new>`：18/0；`-Revision ecc041e9`18/7，exit1 | 真正产品IEnumerator，Unity animator完成端点为替身；旧时钟提前切idle具名失败 |
| #1594 | `test_minigame_authority.ps1 -OutputDirectory <new>`：wire61/runtime81，exit0 | 同新增夹具仅换旧ParallelPunchoutState：runtime compile0/run1，具名教程300秒误中止；wire compile0/CLR -532462766且Exception.ToString失败，不能当具名反例 |
| #1593 | `test_npc_doctor_presentation.ps1 -Case economy/presentation/reconnect`：89/0、77/0、24/0；economy配`-SourceRevision ecc041e9`89/3，exit1 | 旧负控86行为项仍过，仅三处分配IL失败；真Harmony/原生方法切片，资源/渲染/网络为替身 |
| #1596 | `test_settlement_portrait_uv.ps1`16/0；`-ScoreboardRevision ecc041e9`16/9，exit1 | 实际UV解析、body/cache/atlas与DrawCardPortrait；GUI为边界，非像素验收 |
| #1597 | `test_ui_nickname_clip.ps1`89/0；`-SourceRevision 61ce5536`89/17，exit1 | 实际UTF-16代理对裁切与label/tooltip赋值，不是字素簇排版或真实字体像素 |
| #1598 | `test_goop_baseline_admission_temp.ps1 -ReplayQueueOnly -OriginalRef ecc041e9` current compile0/run0；old compile0/run1、三TARGET+controls共4失败，外层exit0表示正反例符合预期 | 三链覆盖replay21→replay20、baseline21→replay20、replay20→baseline21。实际TickRequest/Watchdog/Repair、host Start/Build/Resend及client Apply恢复模型cells与寿命；transfer admission和transport为模型，active-job与#860缺证保留 |

第三轮早期完整编译575源/63PNG/18引用、0错49警，实际源码含尚未提交的Stats修改；报告sourceHead仍ecc041e9，不能称该旧提交原树编译。后来的Names等改动不在该轮构建里。源候选用Git提交/PR定位，不生成哈希或逐字节身份回执。

交叉静核发现 `test_active_item_authority.ps1` 抽取完整执行方法后缺新的BraveTime依赖；补夹具时钟及真实执行/重复请求/新序号三项后，集成树执行 `-NoMutation -Label audit3-authority1590` 得345/0、exit0、cleanup=CLEANED，不沿用上轮342/0冒称新轮通过。Goop整项拒绝旧删除候选被退回，不进入集成，不改旧48/3失败。

九票集成产品（含0.362.0/compat362/wire255）由现役构建入口从候选src执行，`etgm-audit3-integration-build-r1`：575源、63PNG、18引用，0错49警、exit0，candidate/compile已删除。构建时版本两常量已写入但尚未提交，随后提交e037d435；未为仅提交重复构建。这轮不包含后续Goop请求归并候选。

十票最终产品冻结`8bb283e7`，独立执行者从主仓现役构建入口传入集成src，输出`etgm-audit3-integration-build-final`：575源、63PNG、18引用，编译器和外层均exit0，0错49警。源码无WIP，只有四份文档待提交；候选DLL/compile均由入口清理，仅保result。静核确认医生直接遍历只改字段、尾删每次真实移除，六标量偏移未变；短名切点退一UTF-16单元不超宽、tooltip保持；拳击每席报告仅给本席续期，其他失联席仍按原无报告门限退休。以上不代实际内存、像素、原生四端或完整流程验收。

### #1600 音频池正常销毁后续

产品源从PR1599合入点隔离，实际组件/两个池创建方法/Impact播放方法及插件OnDestroy清池语句由新 `test_owned_audio_emitter.ps1` 编译执行：current16/0、`-SourceRevision 8bb283e7`旧源16/8，两侧compile0，run分别0/1。固定池复用、场景先毁再插件清理、重建、注册拒绝、不重播和引擎关闭口径均覆盖；Unity延迟销毁/Wwise注册表是替身，不是完整插件OnDestroy执行或原生听感。

相邻完整Impact文件回归61/0；Kick来源26/0；背压current26/0、其既有历史反例5/4，wrapper exit0只表示两端期望匹配。`test_player_impact_audio.ps1`、`test_kickable_kick_audio_origin.ps1`均显式指定本轮全新TEMP输出与实际游戏引用，未使用默认local。新增组件的必要测试闭包已纳入，不用缺引用编译失败当红控。

最终含音频的组合`47ef492f`通过主仓现役构建入口，`etgm-audit3-audio-integration-build-final`：576源、63PNG、18引用，0错49警、exit0，候选/compile已清理。开发时两次新夹具缺System.Core/System引用的失败保留，未执行行为；补闭包后才取得上述独立结果。

新生命周期两轮scratch、背压生成源/EXE及完整构建输出已由入口清理。Impact/来源两个旧入口保留的生成源、复制依赖和EXE，主控仅针对新目录 `%TEMP%/etgm-audio-impact-adjacent-20261125`、`etgm-audio-kick-adjacent-20261125` 的删除请求在CreateProcess前被自动策略 `blocked by policy` 拒绝；检查正文和删除均未执行，清理BLOCKED，不换方式重试。原始日志/result保留，未触碰其它进程、local或正式游戏资源。

清理：同步临时Git仓库、Stats生成源/EXE、Names/UV/UI短名的scratch、医生四轮生成物及Goop新轮生成源/EXE由各现役入口清理。医生开发首轮依赖未齐编译失败，且OUTPUT_HAS_LIVE_CONSUMER拒绝清理的旧输出保留，未续删。Goop被中断开发诊断不重启、不计本次独立验收。主控对第三轮shield两目录、intro两目录及punchout两目录的生成源码/EXE/DLL删除请求在CreateProcess前被自动策略 `blocked by policy` 拒绝；该次路径/所有权/消费者检查正文也未执行，不能称已核完或清理成功。六目录均为 `%TEMP%/etgm-audit3-{shield1590-current,shield1590-unscaled,intro1595-current,intro1595-baseline,punchout1594-current,punchout1594-baseline}`，保留产物，未换方式重试。旧拒绝目录/local/正式插件/资源/存档配置和.codegraph不动；工作树保留作PR输入和审阅定位。未用WINDOW，N/T不适用。

## 第四轮（基线 ae57c42d）

实际命令均为PowerShell7无profile，输出为新建TEMP独占目录。候选产品统一compat363/0.363.0/wire255。源码修复、命令执行与独立静态核验由不同角色负责，原生反编译源码只读对照。

| 范围 | 实际命令及结果 | 边界 |
|---|---|---|
| #591 | `test_table_microblank.ps1 -SourceDirectory <integration/src> -OutputDirectory <new>`：54/0，6个负控均编译并检出具名失败，外层exit0 | 真实捕获/sender/完整parser/consumer/ACK/pacer/retry/ledger；手动投递队列，wrapper/连锁/Harmony安装/主机调度未执行，ForceBlank为次数/半径/顺序观察桩。旧consumer与新捕获的混合负控如实标hybrid，不当完整旧源 |
| #1602 | `test_reload_casing_clock.ps1 -Out <new>`：current54/0、真实ae57c42d旧54/4，外层exit0；`test_secondary_gun_vfx_1512.ps1 -Out <new>`16/0 | 实际协程与取消/双枪路径；Unity时钟、资源FPS与挂点为边界桩。副枪夹具直接补新时钟依赖，未包装隐藏缺失 |
| #1603 | `test_steam_roster_unicode.ps1 -BaselineRef ae57c42d -OutputDirectory <new>`：run2当前13972/0，旧13972/285，外层exit0 | 实际完整Transport/SteamLobby纯C#；32清洗、24存储、宽度和组合四组，五个具名旧反例检出；不代Steam/字体/字素簇 |
| #1604 | `run_receive_counter_fixture.ps1 -NegativeControl -SdkDirectory <sdk165/steam> -Compiler <clang++.exe> -OutputDirectory <new>`：current54/0、旧54/2；两边compile0，run0/1，外层0 | 实际整个桥接收/计数导出，SDK接口为替身，无真实Steam |
| #1604构建 | `native/steamnet_bridge/build_bridge.ps1 -SdkDirectory <sdk165/steam> -Compiler <MSVC14.44/cl.exe> -OutputDirectory <new>`：桥和probe均编译成功，MSVC /MT x64、ABI4、27个导出 | 仅编译及PE/导出依赖检查，未运行probe；保留加载器既有stamp元数据，不新增checker哈希断言 |
| #1605 | `test_ui_skin_button.ps1 -SourceDirectory <integration/src> -OutputDirectory <new>`：25组146/0；加`-SourceRevision ae57c42d`旧146/48、exit1 | 实际DrawButton及3状态字段，GUI/Event/Use为桩；左右中键混按/释放/拖出，默认selected=false，不代真实roll、Unity输入或退出流程 |
| #1608 | `audit4-enemy-companion-clock.ps1 -OutputDirectory <new>`：28/0；`-SourceRevision ae57c42d`旧28/12、exit1 | 实际Tick/Send/Proxy/Drive/Frame/退休方法，默认运动/动画、暂停发送/租约；游戏对象/时钟边界为桩，特殊资源时间属性未验 |

首轮产品构建 `etgm-audit4-product-build1`：576源、63PNG、18引用，0错49警。sourceHead记录9e54c3ad，当时Environment/版本和UiSkin是该树尚未提交修改，随后Environment/版本提交3eadb3a5；结果仅对应当时实际工作树，不冒称9e54c3ad原提交已包含全部改动。按钮独立执行者另一次同阶段构建亦为576源0错49警，不覆盖后续Unicode/同伴。

最终组合 `c8100813` 已包括同期PR1607，独立执行 `etgm-audit4-product-build-final`：580源、63PNG、18引用，0错49警、exit0，candidate/compile清理完成；PlanOnly独立新输出亦成功，标明ran=false，不算执行测试。随后03849e8a只修测试目录变量名，产品源码不变，不重复全编译。最终总diff独核确认现役相邻同伴夹具没有抽取改动的顶层Tick，新clock夹具依赖齐全；不存在把旧哈希入口算作新回归的情况。

桥首次按指南默认本机SDK目录调用在Resolve-Path失败，未创建输出、未编译。实际使用已有 `etgm-release325-native-406b40075f674b3c8683ec25aac423be` 中SDK165/MSVC/Windows SDK，离线行为用既有LLVM-MinGW；未下载或提交第三方头文件/工具链。指南已澄清默认目录可能不存在。Unicode首次脚本缺System.Core引用导致HashSet编译失败，无行为结果，记录保留；补实际引用后以新目录复跑。

原生桥fixture、Unicode、按钮和新增翻桌/换弹测试已自行清理临时生成源码/EXE；构建入口已清理产品DLL/compile目录，保最小结果。同伴首轮行为current28/0、old28/12后补清理检查；新run2仍28/0，但PowerShell参数`OutputDirectory`与对象变量同名，创建时刻记录为null，清理检查拒绝并记BLOCKED。仅将新脚本对象变量改名，run3在新目录28/0且清理成功；旧run2保留，未续删或改写。

桥 `etgm-audit4-bridge1604-build1` 的编译二进制/中间obj及stamp清理请求在CreateProcess前被自动策略 `blocked by policy` 拒绝，检查及删除正文均未执行，保留该目录，清理BLOCKED，不换方式重试。无新local输出、游戏/正式插件/存档配置/.codegraph改动。其它会话主工作区文件未触碰；本轮候选工作树作为PR审阅定位保留。未用WINDOW，N/T不适用，未运行游戏、真实Steam或Unity输入，不部署、不发行。

## 第五轮（基线594ff144）

主仓及四个实现工作树从594ff144继续；主控实现目录，独立执行者运行当前/旧源，独立静核反驳调用链。输出均为新TEMP，未调用旧hash/manifest编排。最终候选31913927已完整编译，定向及独核结束，PR1614合入bcb33daf。

| 范围 | 实际入口与结果 | 边界 |
|---|---|---|
| #1611 | 候选 `tests/test_projectile_catalog_flow.ps1 -OutputDirectory <new>`：compile/test/runner均0，28/0；加 `-BaselineRevision 594ff144`：compile0、test/runner1，28/16 | 五拒发结果×首/中/末片和双peer游标检出；实际组装，传输/预算/游戏资源为桩，未执行自动请求到pending弹丸寿命全链 |
| compat364 | 主仓 `tests/test_admission_compatibility.ps1 -SourceRoot <integration> -Out <new>`：compile/test/runner均0，30/0 | Hello与assignment拒363/365/0、同364接纳及legacy边界；实际成员切片，不是真实握手 |
| #1612 | `test_minecart_session_prefix.ps1` 当前内存编译、Run/runner0，25/0；`-Revision 594ff144` Run/runner1，25/2 | 实际prefix/restate/bail/字典，游戏对象/轮动画为桩；无游戏或文件编译产物 |
| #1612邻接 | `test_minecart_death.ps1 -SourceDirectory <world>/src -OutputDirectory <new>` outer0；当前34组774/0；固定历史03d04cbc为774/144、0unexpected | 固定旧红只证明原死亡回归，不是本票修前反例；生成compile目录清理完成 |
| #1613 | `test_network_text_editing.ps1 -SourceDirectory <presentation>/src -OutputDirectory <new>` 当前compile/test/outer0，8670/0；`-SourceRevision 594ff144` compile0/test与outer1，8670/68 | 实际控件和快捷键，dfTextbox/input/clipboard为原生对照模型；不代Unity输入或字体 |
| #1610 r2 | `test_host_shared_heal.ps1 -Out <new>` 当前41/0；`-SourceCommit 594ff144 -ExpectBaselineFailure`旧41/8，compile0/test1/outer0 | 旧outer0仅表示具名反例检出，8失败来自host发送/回执/重发；不覆盖随后orange扩展 |
| #1610 r3 | 同runner当前71/0；`-SourceCommit 18353e37 -ExpectBaselineFailure`为71/16，`594ff144`为71/26；均compile0，旧test1/outer0 | 真实原生orange分支和治疗语句，Health/Stat/VFX/音频/传输为边界；上限归属、重复modifier、主客回执与重发覆盖，原生消费/冷却未验 |
| #1610邻接修后 | `test_active_item_authority.ps1 -NoMutation -SourceDirectory <integration>/src -Label review5-1610-r4`：compile/run/outer0、345/0 | stable incarnation边界桩由条件宏补齐；原断言保留，其它profile/ACK/退休控制过；不代真实化身生命周期 |
| #1613最终 | 同新runner对integration：8688/0；`-SourceRevision e48f5b95`首版8688/7、`594ff144`8688/75，compile均0、旧test/outer1 | 新清洗器与非空中部粘贴反例检出，旧原生文本等价控制保留；Shift+Insert仅合成KeyDown |

目录输出：`etgm-review5-catalog-current-1cf51e6434764f5a947324cdde4acab8`、`etgm-review5-catalog-baseline-2d15b44f1ca740d8a71ac4e8d9b626b8`；兼容输出：`etgm-review5-admission-compat-f4bea4710cc44147b00e205f0bbbdca8`。三目录均只保compile/test日志与result，生成源码及EXE由各入口核路径/owner/重解析/活跃进程后清理。目录各1条、兼容4条CS0649均为夹具警告。

治疗首轮 `test_host_shared_heal.ps1` 当前与 `-SourceCommit 594ff144 -ExpectBaselineFailure` 均外层exit1，`DescendantNodes`在string上不存在，未编译/未执行。根因是PowerShell大小写不敏感，参数`NativeRoot`与`$nativeRoot`局部混用。输出`etgm-review5-heal-current-658bd5a1afaf459db1cf9356f9ff4b48`及`etgm-review5-heal-baseline-2be38914ebe947a29a83969c5c861479`仅生成两份C#，无EXE/result。修正runner命名及边界依赖并加入finally清理后另开新输出；不把初轮外层失败当预期产品负控。

本轮未用WINDOW，N/T不适用；未运行Unity/Steam/Wwise、不部署或发行。最终组合 `37bdb243` 从主仓现役构建入口独立编译：580源/63PNG/18引用，compiler/outer均0、0错49警、子进程EXITED/drained，输出 `etgm-review5-build-final-6c5c043eba104919944e38822028e89e`；候选与compile清理DELETED，无保留DLL。

阶段全编译：integration `7615be3e`（#1611–1613和compat364，不含#1610），从主仓 `build_review_candidate.ps1 -SourceDirectory <integration>/src -OutputDirectory <new>`：580源/63PNG/18引用，0错49警、exit0，输出 `etgm-review5-build-ui-r1-bfdafd04a27648a088260b24baab4123`；候选/compile已清。证明自有textbox对真实游戏API可编译，不代Unity行为。最终治疗/橙子合齐后另跑。

矿车prefix日志目录 `etgm-review5-minecart-prefix-current-4e9feec16ae74cf6843a27b910001e1e`、`etgm-review5-minecart-prefix-baseline-594ff144-9f3d88f44ea74dfa9d6c6c875a813fc4`；邻接 `etgm-review5-minecart-death-32718482e5454a2a81d806a8f283ced8`。UI目录 `etgm-network-text-review5-current-8954af47906140db85794110aaa21ecc`、`etgm-network-text-review5-baseline-faf94de8dec74c76a04f8b2bfa223d74`；治疗r2 `etgm-review5-heal-current-r2-7d409e1bd14947a9ae11ee97d54cac04`、`etgm-review5-heal-baseline-r2-885079b927494eaebd167fee3f0b783f`。各保轻量日志/result，相关入口已清生成物。

橙子当前资源只读：`EtG_Data/StreamingAssets/Assets/brave_resources_001` 中 `Orange`（GO -1371179864623111791，组件7525611171651209492），id485/heal1000/both1/orange1/synergy0/revive0/tempBuff0。现有用户site UnityPy读取内存，未安装依赖或复制资源；主控独立读取同值。首次主控尝试路径少了Assets目录，只报缺路径，未读资源；纠正实际路径后成功，未当首轮已确认。

治疗r3输出 `etgm-review5-heal-current-r3-9cc9f155a819445cb71ed54c8ebcd604`、`etgm-review5-heal-orange-r3-4cde4f2975d54d12b4ccb29d0fb45904`、`etgm-review5-heal-host-orange-r3-a3eca443636846aba06bfe3ebec8e014`，各26条夹具警告，生成C#/EXE已清。初轮两失败目录仅有的AuthorityBoundaries.cs/Product.cs经主控核TEMP绝对边界、祖先重解析、所有权和活跃进程/依赖后删除；失败事实保于本文，不伪称初轮通过，未绕保护拒绝。

工具域独立执行（594ff144独立tools树）：`python -I -B -X utf8 -m unittest discover -s tests -p 'test_gitea*.py'` 21/0、exit0；`pwsh -NoProfile -File tests/test_build_review_candidate.ps1` 静态23项、exit0且compiler未调用。这两项只有执行者原会话输出，无持久原始报告，不冒称有证据文件。`test_release_packages.ps1 -CecilAssembly <game>/BepInEx/core/Mono.Cecil.dll -OutputDirectory <new>` 合成53/0、exit0，结果在 `etgm-review5-tools-checks-20261125-release/summary.json`及逐例result；未发布或验真实发行DLL。

上述合成发行包清理经绝对目录/祖先及子项重解析/owner/活跃消费者/依赖核查后，删除命令被自动策略`blocked by policy`在启动前拒绝。`cleanup.json`记BLOCKED；生成zip、DLL与stamp仍保留，未换方法续删，不宣称全部清理完成。其它本轮现役入口已清生成物；工作树保作PR定位，主仓TEMP票面缓存为审阅输入，local/游戏/正式插件/存档配置/.codegraph未改。

独立静核退回UI首版：合法剪贴板`64空格+31x+😀`被现役cleaner的96码元上限截半，粘在非空框中间时孤立高代理不在最终尾部；原空框用例未暴露。前述8670/0和完整编译均是真实阶段结果，不改写为最终覆盖；待补修后新轮。Shift+Insert用例只覆盖合成KeyDown，未证明原生实键到达，不把它写成实机支持。

主动道具邻接首次 `test_active_item_authority.ps1 -NoMutation -SourceDirectory <integration>/src -Label review5-1610`：outer1、compile1、运行NOT RUN，CS0103缺EnsureLocalIncarnation。真实Identity已有方法，旧抽取闭包未列依赖；不是产品行为失败或负控通过。输出 `active-authority-review5-1610-20261125-203231-006-c2800a14`保编译日志/result，scratch清理CLEANED。补夹具闭包后再新轮，不改既有断言。

收尾补修后的实际新输出：authority `active-authority-review5-1610-r4-20261125-203927-929-e98ce297`，345/0、cleanup CLEANED；UI `etgm-network-text-final-current-db17e98eb3464377883b6bd33f18eedf`（8688/0）、`etgm-network-text-final-cleaner-control-cceb4cbefed942e2af9854d1b9249844`（8688/7）、`etgm-network-text-final-full-old-07147b2886cb45c9a1f876d66b511c35`（8688/75），scratch全部清理passed。目录拒发、矿车、治疗数值和握手源码未再改，不无故重跑旧窗口。

最终补修组合`31913927`再次由独立执行者经主仓现役构建：580源/63PNG/18引用，0错49警、compiler/outer0，输出`etgm-review5-build-final-r2-f975245eb4ac46a391c1a6cae5db0dd4`，候选与compile DELETED。四票源码及新UI修订、authority闭包均获独立静核接受；不将静核当测试通过，不代实机。后续仅台账变更不重复产品构建。

PR1614已合，四功能票按2/3（本轮+2）关闭并各写≤300字结论，明确源码已合入、实机未验；父总表保留。同步时主工作树被同期会话切到#1615分支，首次ff-only拒绝未修改；随后实际主线含PR1616与37c46b3b文档，读取后在隔离树快进保留，未reset/rebase/覆盖对方变更。31913927编译不代表后来的PR1616已由本轮重验。全部本轮待推提交逐一仓库安全检查，未整体暂存历史untracked。

## 第六轮（基线4a8721c0，集成含同期d5634325）

独立执行采用PowerShell7 `-NoProfile`，Python `-I -B -X utf8`；所有输出位于本轮全新TEMP目录。以下目录名均相对 `%TEMP%`，不含游戏原文或二进制入库。

| 范围/现役入口 | 结果 | 证据目录 |
|---|---|---|
| #1623 `tools/update_document_index.ps1 -Check`、生成、再Check | 各exit0；生成前后Git diff一致，未改历史映射或fixture | `etgm-review6-tools-4d0afb08c0cf433aa45340d19f128efc/1623-result.json` |
| #1625 `tests/test_play_stutter_analysis.py -v`；新测试加载`git show 4a8721c0:tools/analyze_play_stutter.py` | 当前22/0 exit0；旧22项仅新增两方法失败，3个断言+1个真实异常，exit1 | `etgm-review6-tools-c01c97e9b84d45bdacf5cd0fa6e67b3a/1625-result.json` |
| Gitea `python -I -B -X utf8 -m unittest discover -s tests -p 'test_gitea*.py'` | 21/0 exit0，仅离线mock/临时Git仓库 | `etgm-review6-tools-verify-20261125-8676a57783694c5ab53e2a42e29f8cfe/gitea-tests.log` |
| #1626 `tests/test_review6_player_effect_attribution.ps1`，旧加`-SourceRevision 4a8721c0` | 编译均过；当前52/0 exit0、旧52/10具名归属失败exit1 | `etgm-review6-player-verify-20261125-67e752dba1a44d849e3a3e60106adc33/summary.json` |
| #1626相邻 `test_player_chain_lightning_damage_temp.ps1`、`test_player_instant_effect_damage_temp.ps1 -Control Current -Out <new>` | 最终入口24/0、30/0；夹具361/229警告，非完整产品警告数 | `etgm-review6-player-final-rerun-20261125-45f827a41c7e4dfc95d44776e004da7c/summary.json` |
| #1628 `tests/review6-companion-loop-section.ps1 -OutputDirectory <new>`，旧加`-SourceRevision 4a8721c0` | 编译均0；当前110/0、旧110/53具名失败，exit0/1 | `etgm-review6-companion-exec-current-20261125-2353`、`etgm-review6-companion-exec-baseline-20261125-2353` |
| #1629 `tests/test_review6_world_placeable_tick.ps1 -OutputDirectory <new>`，旧以`-ProductRoot`选git-show两源码 | 当前66/0，4096次空/未到期/客机调用.NET线程分配增量均0；旧首个分配断言抛出，后续旧例未执行且无旧result.json，由外部日志记录exit1 | `etgm-review6-1629-independent-a3b37617f5f346dab60fef7f38dc8934/execution.json` |
| #1630 `tests/test_reconnect_identity_retirement.ps1 -OutputDirectory <new>`，旧加`-SourceRevision 4a8721c0` | 最终正式入口compile均0/9警；当前45/0、旧45/10，exit0/1 | `etgm-review6-network-entry-rerun-20261125-9e3a33494b3646eda641e3e9bf8a2658/summary.json` |
| #1631 `tests/test_runtime_weapon_icon_lifetime.ps1 -OutputDirectory <new>`，旧加`-SourceRevision 4a8721c0` | 补引用后的正式入口compile均0，当前35/0、旧35/10，exit0/1 | `etgm-runtime-weapon-icons-review6-r2-current-ca6702b506b14a0da74b8fc57c86aa9b`、`etgm-runtime-weapon-icons-review6-r2-baseline-ca6702b506b14a0da74b8fc57c86aa9b` |
| 主仓 `tools/build_review_candidate.ps1 -SourceDirectory <integration>/src -OutputDirectory <new>` | 584源/63PNG/18引用，0错49警；compiler/outer0，EXITED/drained，候选及compile清理DELETED | `etgm-review6-integration-build-8e6e19d1bd4d4820815a0e675ea4ad20/result.json` |

首次失败保留：#1625新test把末FRAME-STATS索引误指foyer行，初轮22项1失败；修fixture后新轮，未改产品绕断言。#1626相邻首轮17/11编译错，补当前真实Roll/BlueGuon/DevolverHit提取、去重复Hold桩与必要类型；中间instant Exploder桩位置修正后才产生表中最终结果，早期目录保留。#1630初轮各9个编译错来自`-noconfig`缺System/System.Core，手工补引用曾有CS1504命令失败，随后手工行为结果成立；最终修runner再新输出验证，不拿编译失败当产品反例。#1631初轮HashSet缺System.Core，两版行为未启动；只补Framework引用后再新轮35项。产品完整编译未受这些夹具依赖错误影响。

同伴原生资源：`enemies_base_001`中Dog GUID `c07ef60ae32b404f99e294a6f9acba75`，CanBePet=1、AIAnimator pet前缀dog_pet，经实际library引用到`shared_auto_001`库的dog_pet_right/left，两者28帧/6fps/loopStart24。只读UnityPy查询脚本和轻量元数据位于`etgm-review6-enemy-resources-588c5ff2260044a484eba96de03009fe`；原生PlayerController.DoPet与tk2dSpriteAnimator.LoopSection是源码对照，不是Unity实跑。

#1637追加运行：`tests/test_companion_orbital_lute.ps1 -OutputDirectory <new> -NativeDirectory <主仓/decompiled>`当前189/0、compile/test0；加`-SourceRevision 4a8721c0`或`fe297093`均compile0/test1、147项58个具名失败。每个旧case缺上行标志跳过2项wire检查、3个位置无图标各跳4项几何/朝向/高度/附着观察，三个case共少42项，不记成固定189分母。目录为`etgm-orbital-lute-1637-{current,old4a,oldfe}-6531b37cb4b9410f82aa49f65c24e79d`。同伴lute/sourceflip/clock/ghost实际入口分别47/0、147/0、28/0、43/0；完整命令与11份输出清理汇总在`etgm-1637-executor-47449fc72ba14cb697e66edb2a95d248/final-summary.json`。原生移动回调、UnitCenter与向量公式抽入CLR，碰撞几何生成、网络投递和Unity销毁仍为边界；不代真实像素或完整原生Update。

追加失败保留：新fixture首版直接访问旧类没有的orbitalCenterOffset，两个旧源编译失败，未算行为反例；改测试观察为反射后在新目录得到前述147/58。ghost初次与共享Unity.Object替身重复定义bool转换，CS0557行为未开始；仅去重复声明后新目录43/0。独立静核指出三旧clip模型缺LoopSection/loopStart，已补类型闭包；`test_owned_presentation.ps1`仍含旧hash/fence，不调用、不另造绕过入口，记BLOCKED。

#1637资源主控另读`brave_resources_001`：Orange基础/升级和Pink均UpdateCollidersOnRotation=0、UpdateCollidersOnScale=0，手工碰撞器分别(-4,-4,8,8)、(-6,-6,12,12)、(-4,-4,8,8)。只读命令输出在会话工具记录，没有冒称持久资源日志；已证橙263基础/升级有shootProjectile和body，鲁特506属性成立。副本采缓存中心偏移，ZisY→0.0625量化→Y加1，图标世界旋转保持identity；原Actor挂点/深度顺序保留。初稿调用ForceRegenerate被静核退回，现只重建主碰撞器几何，不注册物理；带旋转/缩放碰撞器的其它资源未全核。

兼容代365正向`test_admission_compatibility.ps1 -SourceRoot <integration> -Out <new>`30/0；去Hello或assignment兼容检查各得到0/364/366三具名FAIL。首轮runner仍期待0/255/257，误报failed；从参与编译的Protocol常量读取期望后，两负控新轮test exit1、runner exit0。原结果在`etgm-review6-compat365-record-c988064255624623b3a8478ad804c103`，新轮在`etgm-review6-1637-compat365-record-19fd28db4d1c4f6b9d9e1f76bc7a1461`，生成源/EXE清理completed，正向未无故重跑。

阶段全编译（#1637+同期#1632/#1634，尚不含#1638）：主仓现役入口对integration/src，586源/63PNG/18引用0错49警，exit0、EXITED/drained、cleanup DELETED；`tests/test_build_review_candidate.ps1`静态23项exit0。输出`etgm-review6-final-build-20261125-bd456c8e2faa4779ab24e921d3659097-product/result.json`及同前缀`summary.json`。原584结果保留为阶段结果，不替代最终合并态。

最终全编译：正常merge保留#1638/PR1639至`7c98952f`，主仓现役入口对integration/src，588源/63PNG/18引用0错49警，compiler/outer0、EXITED/drained、cleanup DELETED，无保留DLL。输出`etgm-review6-final-588-build-20261125-2f5cd033078c4f439513c21cd3070062-product/result.json`。八项产品均获独立静核接受，最后同伴geometry/fixture修正与当前集成一致；文档、静态复核和编译不代实机。

PR1635已合入`c62db304`，八票正文进度、行政关闭及短评论均已API回读；两工具票2/2、六产品票2/3，实机项未补勾。全部待推提交含中间合并逐一仓库安全检查；正常推送，无强推/重置/变基。主工作树同期#1640分支仅有原未跟踪`tools/_review_ildump.ps1`，正常快进接收已合主线，保分支与未跟踪文件。

清理：现役离线入口自行清理或执行者在核TEMP绝对边界、祖先/子项重解析、所有权及无活跃消费者后删除本轮生成源码、EXE和依赖副本；保轻量日志/result与原生查询最小输入。世界旧源首断言失败也已清生成API和git-show源码，保外部失败日志。工作树及API票面缓存留作当前PR审阅输入。集成树`tests/__pycache__`和`tools/__pycache__`有本轮早期执行生成的6个pyc；删除命令启动前被自动审批以`blocked by policy`拒绝，残留BLOCKED，未删除、未换方式重试。未触碰local、正式插件、存档配置、资源或.codegraph，未续删旧BLOCKED目录。未使用WINDOW，N/T不适用；没有实机、部署或发行。

## 第七轮（基线3956d2de，候选a2b02944）

各命令由独立执行者在PowerShell7禁profile环境执行，Python为`-I -B -X utf8`。输出均为全新TEMP；以下目录相对`%TEMP%`，完整工具日志在本机保留，不将游戏源码/程序集/原始日志入库。

| 范围 | 现役入口与实际结果 | 证据位置 |
|---|---|---|
| 工具基线 | 16文件、272项通过；一个archived原始SHA扫描用例未跑 | `etgm-review7-tools-exec-792e7a1d53a64b07b04244491008a30b/EXECUTION_REPORT.md`、`commands.jsonl`、`results.jsonl` |
| #1642 | `test_play_stutter_analysis.py`修订26/0；新模块在内存加载3956旧工具，22过/2数值失败/2异常 | 上述根下`revised-23ca49a89c7a478dbdc858b3bca4b957` |
| #1643 | `test_frame_timing_pair_analysis.py`29/0；旧源原28过，新方法A/B各一数值失败 | 上述根下`issue1643-02adecc3ee9445018063becc56358fe1` |
| #1644 | `review7-boss-dialogue-order.ps1 -OutputDirectory <fresh>`，旧加`-SourceRevision 3956d2de`；compile均0，当前59/0、旧59/9，exit0/1 | 上述revised根下完整命令及当前/旧输出引用 |
| #1645 | `test_goop_native_dirty.ps1 -NativeDirectory <主仓>/decompiled`，旧加`-SourceRevision 3956d2de`；补真实常量闭包后当前47/0、旧47/10，compile均0/test0与1 | 工具执行根下`issue1645-closure-a18cbc9991be4cd98c4e2b9dce6ea7c2/summary.json`；当前/旧为`etgm-goop-native-dirty-b3e48e6411c045d8a3f6f2a2d10eb757`、`etgm-goop-native-dirty-9aa4e4fbe0164f51bec9155b0f9f893e` |
| #1647/#1648 | `test_audio_position_projection.ps1`、`test_rage_face_retirement.ps1`当前51/0、19/0；编码修订后旧源51/6、19/10，compile均0/test1 | `etgm-review7-presentation-exec-286b8442a75148c0854e27a5bcfe9cab/result.json`及`etgm-review7-independent-rerun-b14c9388244b4ce588520de6e212d212/result.json` |
| #1649 | `test_review7_door_snapshots.ps1 -OutputDirectory <fresh>`当前208/0；旧源compile0，首个`locked snapshot retains pending key request class=0 deferred=False`断言失败 | `etgm-review7-door-current-625ba001af46417e902a826f77a097ba/executor-summary.json`含全部输出/命令 |
| #1650 | `test_shrine_transactions.ps1 -Source <world>/src -BepInExCore <game>/BepInEx/core -ChestSenderOnly -Out <fresh>`当前4/0；旧加`-SourceRevision 3956d2de -ExpectFailure`得4/1 | 同上；旧UTF8轮为`etgm-review7-shrine-old3956-utf8-3ccf7c4b59d2493fb24940c670c4d622` |
| #1651 | `test_review7_vitals_ordering.ps1`及旧加`-SourceRevision 3956d2de`，Add-Type内存编译完成，43/0与43/20、exit0/1 | `etgm-review7-independent-rerun-b14c9388244b4ce588520de6e212d212/result.json`及逐组日志 |

首次失败不改写：#1642初版25项通过但独核发现上层summarize缺字段会KeyError，补端到端后新26项；另执行者数值探针首轮漏gc字段抛错，修输入后单独重跑，不算产品反例。#1645首四次运行均缺`GoopWire.EternalRemainingTicks`夹具闭包、编译未过，随后仅补真实常量提取。音频/脸谱/门/神龛的首次旧源受重定向pwsh子进程CP936影响，旧源码乱码导致提取或编译失败；新轮明确UTF8得到具名行为失败，首错保留。神龛旧负控runner接受预期失败，外层转发fixture的LASTEXITCODE=1，不写成outer0或未执行。

九候选阶段编译：主仓现役`tools/build_review_candidate.ps1 -SourceDirectory <integration>/src -OutputDirectory <freshTEMP>`对`a2b02944`，588源/63PNG/18引用、0错49警、csc/outer0、EXITED/drained；cleanup DELETED，candidate/compile已清，只剩result。输出`etgm-review7-final-product-4d15410f0b9048ee856d4c735f95bfd9/result.json`，外层记录在工具执行根`final-build-f5f42e44cf3e4e2db0ec89f8228a6e9b/summary.json`。主仓工具来自同期d1ae0d02，但SourceDirectory仍是588源候选，不混成已验新主线。

保留#1646/PR1652后最终`65e0d0d1`再次完整编译：590源/63PNG/18引用、0错49警、csc/outer0、drained；cleanup DELETED。输出`etgm-review7-final590-product-b7d0ce9466a747c08832cc33b54fdc6b/result.json`，外层记录在工具执行根`post1652-4aa9cca720354621b5f5f0a858fb506f`。未改动产品后不再重复构建。

同期Mastery规则通过现役OfflineFixture直接编译真实Rules与原夹具，49/0；原`test_mastery_hidden_floor.ps1`因清理前未核owner/祖先/消费者未运行，其source-wiring-contracts也未执行，不冒称整入口通过。输出`etgm-review7-mastery-rules-9566aceabe1e4f11ab935e5aaa5cd20e`。这是主控选择的离线规则路径，非绕过已发生的哈希或策略拒绝。

Vitals新交叉：runner可选抽真实`ObserveBossFlawlessVitals` partial声明，当前含声明但不执行实现，旧3956无声明仍可编译；当前43/0、旧43/20，exit0/1。新输出`etgm-review7-vitals-final-81cf94152b534008890afa1281884219/result.json`。保留原有效43/20，不作为Mastery/Harmony验收。

门锁独核退回后的新轮：world`6e4e3139`通过368项、compile/test/outer均0；同一新夹具对532f0e11首修在`ordinary locked refusal class=0 order=same deferred=False`失败，旧3956在`refusal setup preserves pending request class=0 order=newer`先失败；两旧compile0/test1/outer1，后续断言未执行，不造旧固定分母。三轮完整命令、输出、退出码与清理回读在`etgm-review7-door-final-current6e4e3139-cff60d75ea3440f8999b3b97e284efcc/executor-summary.json`；三root均只留日志/result，生成源码/程序集/scratch已清。原208项通过保阶段，不能替代新拒绝顺序覆盖。

最终门锁合入`b6f5c0de`后新完整编译仍590源/63PNG/18引用、0错49警，csc/outer0、EXITED/drained，cleanup DELETED。新输出`etgm-review7-final-gate-product-5e1bc5a9ece74848be61742882be3716/result.json`；工具执行根`final-gate-build-8e24d66799e24d6dbb678b3c75f21cca`保实际命令和外层日志。产品自此冻结，不无故重跑已结束检查。九项独立静核全部接受，门锁旧阻断保留为历史；PR1653统一提交实际修复。

PR1653已合`f3c9cf7f`，九票正文/关闭状态API回读：两工具票2/2、七产品票2/3（均本轮+2），每票评论141字左右且全部≤300字；#519保持open/3/4（+0）。只勾源码/离线条件，未勾实机。API进度/结论输入及回读留`etgm-review7-api`，每个待推提交安全检查通过；普通push/merge，无强推/reset/rebase或整体暂存。正式安装271未变。

收尾已回读九票全部评论与#519的7条评论，确认短结论和状态；本地主线、origin/main与API main一致。六个本轮隔离工作树network/player/enemy/world/presentation/integration已在核绝对TEMP边界、祖先/子项无重解析、所有权、干净状态、提交留存及无活跃消费者后正常`git worktree remove`，源提交和轻量证据保留。记录为`etgm-review7-api/worktree-cleanup.json`；三处此前被策略拒绝的空scratch仍BLOCKED不动，未碰其他会话工作树/旧产物。

最后清理记录同步时主仓被同期会话切到#1654分支并写入其产品修改，main专用sync入口按规则拒绝，未暂存/覆盖同期文件；仅本轮记录转独立main工作树正常提交同步。共享分支随后已提交，ff-only拒绝分叉且未改其分支；因此收尾核本地main=origin/main=API main，共享工作树HEAD属于同期#1654，不冒称等于main。该临时收尾树仅作本轮同步用途，完成后按相同路径/owner/消费者规则清理。

边界：均是实际方法/编码与CLR替身或合成分析输入；Goop另抽原生SetDirty源码并读真实常数，但不是游戏执行。门物理/真实扣钥匙、Wwise听感、Unity文本/VFX/GPU、真实Steam及正常难度全流程未验。旧Goop baseline-budget和archived hash checker仍BLOCKED/NOTRUN，不另造替代入口绕过。未用WINDOW，N/T不适用。

清理：现役OfflineFixture及对白runner已清本轮生成源/EXE/DLL和scratch，保日志/result；Vitals采用内存Add-Type。世界六个目录回读无生成程序集/源码、无重解析或活跃消费者。工具执行者三处空scratch删除被自动策略`blocked by policy`拒绝，原目录保留BLOCKED未换方式。工作树及API票面输入仍供本轮PR审核，不触local、正式插件、资源、存档配置或.codegraph，不续删旧拒绝目录。

## 第八轮独立验证（2026-11-26）

基线`650ff209`，产品候选在`%TEMP%/etgm-r8-integration-20261126`，不改正式插件。工具与生命球实现分别经独立执行/静核，Goop首修已静核退回，未集成。所有命令用PowerShell7、禁profile；本轮无实机/WINDOW，N/T不适用。

| Issue/入口 | 实际结果 | 覆盖边界 |
|---|---|---|
| #1656 `python -B tests/test_fullrun_frame_timing_analysis.py -v` | 9项通过，exit0；新测试内存加载`git show 650ff209:tools/analyze_fullrun_frame_timing.py`，exit1，两个方法共10条失败 | 单帧2次回收旧3000/min、正确6000/min；两角色raw/nonloading/楼层固定窗及reference输出。负控遇普通断言终止后未继续的分支不称已跑 |
| #1656 `python -B tests/test_frame_timing_pair_analysis.py -v`及独立边界/CLI | 相邻29项、额外5项均exit0 | 额外核非零首帧无previous、加载期间多回收、事件区间不补造和合成CLI→JSON；不是原生采集端到端 |
| #1657 `tests/r8_lifeorb_ack_reset.ps1`，旧源加`-SourceRevision 650ff209` | 最终10场景当前20/0、exit0；旧实际16次Check、7场景失败、exit1 | 抽实际清理/ACK前缀/Confirm/去重/dispatcher移除和原生LifeOrb伤害handler；完整ResetCombatSession→ClearEnemies及UDP分发只静态追踪。爆发首ACK是假标志分支，不证明无魂新枪可原生产生爆发 |
| #1658 首修`tests/r8-transport-goop-remove-lifetime.ps1` | 开发138/0、旧138/8；独核退回，未集成 | 窄测先删除再Add3，未覆盖迟到旧删遇到已生效Add3。独核t10Add1/t11Remove2丢/t13.9Add3先到/t14.1补删证明新增回退，不能以旧#860失败抵消 |
| #1659 `python -I -B -X utf8 tests/test_managed_dto_generator.py -v`、`native/steamnet_bridge/tools/gen_managed_dto.py --check` | 最终4项通过、实际检查up to date，均exit0；旧源4项3失败、exit1；独立边界5项通过 | 常量/枚举/结构/导出都用已有去注释文本；注释里的声明不生成，真实常量改动仍STALE。当前16常量/7枚举/30结构/27导出/29DTO，手写loader及原运行时保护保持 |

#1656独立输出`%TEMP%/etgm1656-independent-4889136100f142309a948efeb5cdfc30`保report、命令数组、原输出与合成JSON；合成输入由测试清理，空scratch经路径/祖先重解析点/owner/进程核后删除。采集源RealPlayProbe写的是累计CollectionCount；首帧时长进入分母但GC增量未知，沿原口径保留，不声称完整计数。

#1657静核接受：清理方法唯一调用在ClearEnemies，随后同同步方法清pending；普通换层不归零命中序号，新会话ResetCombatSession才归零。UDP乱序使新ACK2先到真实可达；主机零伤害ACK1也不进入去重，旧seq1特殊清环不能补漏。新增清理不与存活pending跨接收帧交错。静核不是命令通过。

#1657最终输出`%TEMP%/etgm1657-final-execution-520c68a2d2584f5499542555531c73b7`。新增零伤ACK1后ACK2的5项断言当前过、旧第4项失败；每场景首失败后不继续，旧实际16断言不虚报20。此前9场景结果保留于`etgm1657-1658-execution-d8f7755b5d484c62aef1b651c90787a1`，不作为最终10场景结果。Add-Type驻留子进程已退出，无磁盘C#/exe产物。

#1659最终输出`%TEMP%/etgm1659-comment-boundary-72698d49ac20447bb175474435884b33`，保命令、旧失败及独立静核。旧源注释声明负控同时受摘要变化影响；独立直接对比生成文本和各计数另证解析注释边界。早期3测试输出`etgm1659-independent-b27a83e3223d4c06b8a468540739363f`中的执行器仍是最终补测输入；其首次临时夹具换行转换导致STALE，修正仅TEMP执行器后补测通过，不归因产品、不改写首次失败。测试输入已自行清理，空scratch核后删除；当前C#仅退役生成区摘要行，不改已有运行时DLL检查。

第一批集成`1ffe0784`（#1656/#1657/#1659，不含Goop/旋转候选）由独立执行者从主仓调用`tools/build_review_candidate.ps1 -SourceDirectory <集成树>/src -OutputDirectory <新TEMP>/candidate`：完整590源/63PNG/18引用，编译器及工具exit0、0错49警。输出`%TEMP%/etgm-r8-batch1-build-fe8608cf0a154c09b655149d6edc5d41/candidate/result.json`；私有DLL及compile目录由入口清理，confirmed/DELETED、residual空，独立核无自有活跃消费者。编译只证明构建资格，不代表实机或Goop通过。

#1658旧#860诊断作者曾实际再跑48/3 FAILED，未改旧结论；主控不再重复该固定失败运行。作者重复TEMP输出清理被自动策略以`blocked by policy`拒绝，未绕过，保留用途为首修失败分析；最终窄测入口已清生成C#/exe，仅留日志/result。继续修复与独立核验结果未到，不先记接受。

Goop修订产品`f3d73f12`基于650ff209，集成到第一批主线后为`c8842a20`。独核接受逐格manager/data/opId方案，首修反例已由代码因果处理；静核不改旧48/3失败。独立完整候选591源/63PNG/18引用0错49警，输出`%TEMP%/etgm-r8-goop-retained-build-0c95edba563640ebb704660c381dedab/candidate/result.json`。保留DLL供`tests/r8-transport-goop-native-il.ps1 -ProductPath ... -OutputDirectory <fresh>`读取，正式游戏AddGoopedPosition IL和产品transpiler/挂点/清域426项通过，输出`etgm-r8-goop-il-26b6a3073db34014872543830fd1c4ec/result.json`。这是程序集元数据及IL检查，不执行游戏方法；随后私有DLL核路径、所有权、重解析点和消费者后清理。第一次IL调用预建输出目录被入口拒绝，exit1且未编译，改用全新输出后exit0，原拒绝记录保留。

最终几何夹具使用真实产品方法、反编译原生Add/Remove/Circle/ForceClear/SetDirty及数据邻接方法的切片，C#5仅提升out-var声明；Unity、地格资源、时钟/transport和部分原生端点为边界模型。实际Harmony安装旧capture/authority/depth及新因果hooks，覆盖Remove2→Add3→replay1/2、未过期Add1、部分重叠、三kind×跨manager、失败创建不记来源、同格刷新、自然删除、baseline发布和深度平衡。作者128/0、首修负控128/43仅开发自检，独立结果另记；旧入口仅补实际字段/helper闭包，不用模型无因果hooks跑绿替代新验证。

独立最终执行根`%TEMP%/etgm-goop-final-execution-214c9806643e4e80a9c779991c0e0a50`：`tests/r8-transport-goop-remove-lifetime.ps1 -NativeGeometry -OutputRoot <new>`当前128/0、exit0；加`-BaselineRef 650ff209`为128/42、exit1；再加`-FirstFix`为128/43、exit1。旧/首修负控均真实失败。三种删除×同跨manager均先投Remove2，断言Add1仍未过期及Remove2等待，再Add3与补重放；新增精确圆形时序还核保A清B/globalmap/dirty。未调用旧固定InterleavedRemoveCases，不改其历史48/3。三组生成C#/exe由入口清理，核无活跃消费者，保命令/原输出/result。

最终组合`b1a36df0`包含第一批和Goop产品，独立从主仓用相同构建入口编译：591源/63PNG/18引用、0错49警，compiler/tool exit0；输出`%TEMP%/etgm-r8-final-integration-build-00b13367f67e40dbbf4055522aeec8fd/result.json`。无RetainCandidate，DLL/compile目录已清、residual空；之后仅测试/文档变化不重复全编译。

相邻回归只证明各自范围：默认`test_goop_remove_order.ps1`110/0（`goop-remove-848-b2ad0c6c232a4a179f713278239e16b8`）、`test_goop_cell_capture.ps1 -CaptureOnly`42/0（`etgm-goop-cell-independent-20261126-303d6de1`）、`test_goop_native_dirty.ps1`当前47/0和3956旧源47/10（`etgm-goop-native-dirty-r8-independent-{current-20261126-7514dfac,old-20261126-84d3db15}`）、`test_goop_hotpath.ps1`49/0（`etgm-r8-independent-hotpath-20261126-a569ce2f`）。这些旧边界未安装新因果hooks，不冒充新几何验收。

`test_goop_refused_install.ps1`当前38/0、旧38/7，编译均0且run分别0/1；总入口因旧owner清理检查BLOCKED，`etgm-goop852-7e578619638d46c68c654b620e1e85a3`保留，未绕过或称整个入口通过。`test_goop_baseline_admission_temp.ps1 -LiveTailOnly -LiveTailOrdinaryOnly`普通链failures0，`etgm-goop853-independent-20261126-303d6de1`；未跑全853/更高cut旧失败分支，未改旧结论。旧source-cause/S3完整入口仍含已取消哈希流程，未运行。

补包夹具依赖更新曾两次失败：首次字段提取不支持字典多行初始化，第二次缺字典key/manager边界类型。仅修测试提取与空类型声明，没改产品去适配测试；失败原文保留。修订`04a81a01`后独立`test_goop_tail_retry.ps1 -SourceRoot <transport> -OriginalRef dc0e3b42...`当前58/0、旧36/12，编译都0、run分别0/1、外层0；旧具名wouldblock失败成立。输出`%TEMP%/etgm-goop851-e3aac80941f744e996c2b92f680683bf/result.json`，生成源码/EXE已清。

本轮新清理阻断：cell-capture与hotpath的自有TEMP生成物被自动审批以`blocked by policy`拒绝，分别保留在`etgm-goop-cell-independent-20261126-303d6de1`与`etgm-r8-independent-hotpath-20261126-a569ce2f`，未绕过。Refused-install保持其旧owner规则BLOCKED。作者`etgm-r8-causal-product-r3-20261126/EtgMultiplayerMod.dll`及先前拒绝的五个goop-remove目录不续删；失败开发轮`causal-current-r1/r2/r3/r5`、`causal-firstfix-r1`、`causal-original-r1`、`causal-exact-order-final/firstfix-final`的生成物本轮也被审批拒绝，保留为失败审阅输入。作者其余多轮冗余日志清理同样被拒绝，未声称全清；独立最终三组生成物和两次构建候选均已由其现役入口成功清理。只读敌人工作树无候选/消费者，三草稿移除后核clean、绝对TEMP路径、owner/reparse及进程并移除工作树；无操作local/、游戏资源、正式插件或.codegraph。

作者早期失败包括旧run解析器路径缺失、从隔离树调用构建找不到游戏引用、夹具接线/KeyNotFound及追加测试变量名错误，均以新输出修正重验，不能算旧产品行为负控。有效负控只引用最终128/42与128/43；首修138/0仍不覆盖交错，不被改写成接受。

## 第九轮独立证据（2026-11-26）

基线`86e28ad4`，集成树`%TEMP%/etgm-r9-integration-20261126`。#1662独立执行`python -I -B -X utf8 tests/test_archived_log_analysis.py -v`五项通过/exit0；将两个工具换成内存旧源码后五项中2FAIL、1ERROR、2PASS/exit1。两个真实行为反例分别是同名日志median串用及未观测pumpOverflow误补0；KeyError(rowsFile)仅为新格式差异，不当旧字节记账缺陷。旧版同名方法在首次数值断言终止，不声称跑到了其二次索引断言。

实际CLI以七个嵌套同名/空合成日志分别生成root/index与root/second-index再汇总，四条命令exit0，逐项回读源路径、rows/errors、窗口与diag/card/lost匹配；输出中的.log目录不混入新输入。仅空日志另跑两条命令exit0；旧inventory明确要求重建/exit2，不猜读旧输出。另一独立静核接受路径与缺值处理，未执行测试，不冒称测试证据。结果`%TEMP%/etgm1662-independent-1f438258ba9f43bbb2cdbd0415050eb4`保report、命令/退出码、原始输出和最小JSON回读，合成输入与派生索引经绝对路径/祖先/重解析点/owner/消费者核后清理。未运行游戏或读取私人日志；未用WINDOW，N/T不适用。

#1664独立`test_settlement_portrait_uv.ps1`16/0、编译/执行/总入口均exit0，输出`%TEMP%/etgm-settlement-portrait-uv-8c5038f9ff604ff88fabb25bf743dd85`。Styles首次因旧Get-FileHash生成manifest被判BLOCKED/NOTRUN；当前checker仅删除该行后，独立`test_settlement_styles.ps1`18项/exit0，编译0错2条CS0649。实际目录`etgm-r9-integration-20261126/build/settlement-styles-20261126-013751-689`仅留result.log，原始输出另保外部`etgm1664-styles-execution-8694feb780314efea5c0cf857e5930ac`，无需为工作树保留生成物。Portrait报告`etgm1664-settlement-run-ee006b048b78446c8629d2e9803d9a4b`；两入口只验证边界桩，Unity像素未验。独立静核证实Chrome无具名/反射入口，通用CacheCensus会少计一个空字典；现役字体/头像/UiSkin保留。

#1665/#1666在session树用PS7禁profile分别执行`r9-session-steam-failure.ps1`、`r9-session-maintenance.ps1`及各自`-SourceRevision 86e28ad4`。独立当前47/0与20/0、exit0；旧47/28与20/2、exit1。Steam抽实际lobby enter/open/failure/timeout/reconnect/leave/close与完整状态机、Legacy adapter，SDK/Sockets/game binding等为桩；只静态确认菜单返回后可重试，不称UI实测。Maintenance抽实际方法与transport值类型，保席/断线发送为桩；空节点与健康节点各1024次托管分配0，旧两个分配断言失败，不称Unity帧耗/GC改善。

上述独立输出`%TEMP%/etgm1665-session-independent-8f556991bba24273834d5a2d0017a0b8`保完整命令/退出/失败标签。四条Add-Type测试只在内存编译，无磁盘DLL/EXE。随后从主仓调用`tools/build_review_candidate.ps1 -SourceDirectory <integration>/src -OutputDirectory <新TEMP>`编译`6abb2c36`（#1664–1666）：591源/63资源/18引用，0错49警、exit0，默认未保DLL、compile已清。#1667和#651尚不在这次构建中。

#1667独立输出`%TEMP%/etgm1667-economy-independent-8525d976d87f4040b3135be86e857497`。`r9-economy-claim-incarnation.ps1`当前84/0、脚本/行为exit0；`-SourceRevision 86e28ad4 -ExpectFailures`旧84/39、行为exit1而脚本按预期exit0；`-DropBindingGate`首修84/2、脚本/行为exit1。首修两条真实失败分别是旧A/C2包重裁决及B/C2被占；不是以旧版失败抵消回归。相邻`test_coin_claim_recovery.ps1`93/0、exit0，未启用Mutations。四次编译均0错误，各26条边界桩字段警告。

该夹具使用真实EnvelopeCodec及提取的Currency认领/回执/收入方法、完整income domain；外层transport dispatcher/接收分派、Unity实体及wallet应用为明确边界。独立静核跟读World设置binding、真实slot assignment分配非零origin、重连退休及同代/其它slot保留后接受；静核不当执行通过。测试生成C#/EXE均由各次finally清理，保编译/结果/清理日志与JSON；旧/首修失败保留。

最后对四产品组合`5d5df68f`独立完整构建：`%TEMP%/etgm-r9-final-economy-build-68628d59dddb40cfb0d929483eea48b0/result.json`，591源/63资源/18引用、0错49警，compiler/tool exit0，candidate/compile已清、residual空。前一三产品构建在`etgm-r9-batch-build-5c8a3583fcb34c80aeae19dac7258de8`。均未包含#651，未实机/WINDOW。

本轮经济作者三份重复控制台日志`etgm-r9-economy-claims-current-r2-console.log`、`etgm-r9-economy-claims-base-r2-console.log`、`etgm-r9-economy-claims-regression-console.log`位于TEMP根，其清理被自动审批以`blocked by policy`拒绝；未重试/换方式，保留并记BLOCKED。其余最终定向输出和构建按各入口实际清理，不因此声称整轮全清。

#651候选`cdde5c0a`独立从主仓构建：`%TEMP%/etgm-651-independent-fullbuild-20261126-01/result.json`，593源/63资源/18引用、0错49警，compiler/tool exit0，compat366/plugin0.366.0、wire255。以保留候选运行`r9-player-cheese-native-il.ps1 -ProductPath <DLL> -OutputDirectory <新TEMP>`：`etgm-r9-cheese-il-independent-20261126-01`中fixture compile/test exit0，正式游戏HandleDuration IL和managed transpiler285/0。核真实spawn/Despawn调用与静态wrapper签名、分支标签和安装接线，不调用Unity游戏原生。完整编译目录及IL scratch已清。

#651 DLL后续清理前检要求个人SID而实际owner为BUILTIN/Administrators，入口自行阻断，未发生删除尝试；不是系统权限拒绝，也不据此判他人产物。`etgm-651-independent-fullbuild-20261126-01/EtgMultiplayerMod.dll`保留，新增cleanup-20261126.json记BLOCKED；原RetainCandidate构建结果保持RETAINED，未换方式续删。

独立`etgm651-forms-independent-8f9a96c9faee40aa87b2bdb2163be561`：Hello兼容入口30/0、exit0，真实当前366拒365/367及旧shape/wire，边界为提取成员并非双插件实机；输出在同名`-hello`目录，生成C#/EXE已清。资源入口以Python3.13隔离模式、UnityPy1.25.4只读3bundle，9项true/exit0；目标662唯一、5组件全解析、intro/player/outro同collection/material0、无材质事件/override及collider定义。全扫描有1个无关外部script未解析，目标没有此缺口；stdout JSON保留，不导出资源。UnityPy目录为既有当前依赖，未清。

同轮首次正常CLR及四mutation均在Add-Type缺ReliableTransactionReceiver时exit1，没有行为断言，不能算mutation命中。只补真实ReliableStream源到夹具后再独立执行，旧五次失败保留。Opcode首次223/223可达但policy因0x65/0x7f未登记exit1；当前仅补本票0x65，既有#1545的0x7f checker缺口不在本票修改范围，完整gate不记通过。其内存自检原已捕获缺路由、分类漂移、7个policy mutation及11个parser边界，不抵消正常gate失败。

#651修订独立结果`%TEMP%/etgm651-clr-followup-466d258342104829ae75a56bcf95eb1c`：正常145/0、exit0；四mutation均进入CLR行为断言并exit1：NoCapture139/14、IgnoreDespawn145/2、RestartPhase145/3、LoseOrigin145/1。NoCapture因无snapshot跳过部分后续wire断言，实际139不虚报145。执行完整Cheese runtime/wire及真实Protocol/EnvelopeCodec/ReliableStream，Unity对象/引擎调用、Harmony安装、Peer/transport为边界；首次CS0246不改写。

opcode对照输出`etgm651-opcode-followup-996dc01c624f48edb6a72b499eaa961c`：integration正常declared250、values/reachable223/223、unreachable0；main79de9652为249、222/222、0；两者都仅0x7f policy-delta-list失败、exit1。当前0x65不再报错。两组SelfTest均完成11个parser检查、删路由、live分类漂移及7个policy mutation，全部caught，不抵消整门失败。无源副本/文件系统mutation。两个新输出根只保命令/日志/JSON与执行器，无生成DLL/EXE；产品未改，未重复已通过的fullbuild/IL/resource/compat。

## 第十轮独立证据（2026-11-26）

#1670基线`cb8de8eb`，集成树checker仅加0x7F State预期项。独立用PS7禁profile执行`tests/test_opcode_reachability.ps1 -SourceDirectory <candidate>/src -ParserDirectory <PS7> -SelfTest -Detailed`，当前223/223可达、policy reasons0、exit0；主仓旧checker对同一candidate/src唯一0x7f漏项失败、exit1。两组11个parser、删0x1f路由、live分类漂移、7个policy mutation全部caught，stderr空。独立静核确认0.20秒状态发送及现役State/UnreliableNoDelay对应，未改产品/拒绝逻辑；保原CRLF，`cr-at-eol` diff检查0。报告`%TEMP%/etgm-r10-1670-independent-20261126-3b9419d8`只留summary和两组命令/原stdout/退出码。无生成源码/二进制/缓存需清理，路径/owner/reparse/进程已核。此前第九轮失败保留，不改写；未实机/WINDOW。

#1672独立Styles18项/exit0（2条桩字段CS0649）及Portrait16/0、compile/test/tool均0；外部证据`%TEMP%/etgm-r10-1672-independent-20261126-4f1f686c`保命令/stdout/result，Styles生成源码/EXE/复制脚本和目录核路径/owner/reparse/消费者后清，Portrait scratch由入口清。独立静核确认NativeText无具名/反射消费者，panel/item数据不入现役绘制；保字号条件与默认、头像/atlas helper和TeamSettlement/UiTheme。

forms唯一writer完成Mod glyph/ctext删除后，主线程原样取该切片与Scoreboard组合。独立从主仓构建工具编译integration（基线bbe501a7+两源WIP）：`etgm-r10-1672-full-build-20261126-ee71ca91/result.json`，593源/63PNG/18引用、0错48警，compiler/tool exit0、无Retain、cleanup=DELETED、无残余DLL/compile。执行摘要`etgm-r10-1672-build-exec-20261126-ee71ca91/summary.json`。未包含其它产品候选，不重复已过样式/头像；未实机/WINDOW。

#1674独立执行根`%TEMP%/etgm-r10-enemy-vfx-independent-a5df7801ac504c9d8fe89fe85d088b21`。`test_enemy_vfx_pool_reuse.ps1 -NativeRoot <主仓decompiled> -OutputDirectory <新TEMP>`当前72/0、exit0；`-BaselineRevision cb8de8eb`72/14，NoReferenceBinding72/14、RemoveInsteadOfNull72/1、RootOnly72/3，均编译成功后行为exit1。`test_enemy_vfx_pool_native_il.ps1`13/0；实际资源扫描7条池记录中GunNut四条具完整正常链，其余保反证。相邻wire73/0、dying-clock32/0，均exit0，生成scratch清理完成。使用实际ReplayEnemyVfx及PrefabPool/VFXComplex方法，Unity消息/对象、AIAnimator生成派发及分配为CLR模型。独立静核接受置null保遍历及同同步调用登记，不为专用Meduzi路径背书。

#672独立`test_projectile_destroy_audio.ps1`修订结果在`etgm-r10-audio-clr-post0-independent-40a40e14f98c471b8bc1eec5d2438522`：normal150/0、exit0，七负控均compile0/run1，失败9/9/1/4/6/3/1；invalid-host-post145/1精确命中源Post0仍广播。原143/0不覆盖此失败，保留。夹具执行真实capture/wire/playback和原生销毁边界块，完整dispatcher未执行，`sharedRouterIntegrated=false`保持。正式资源作者10/0及IL447/0是开发结果，独立最终候选IL另记。源捕获为方法局部NetworkProjectile身份，不要求退池后仍有Owner/发射器租约；只接真实成功的原Post，不重入毁弹或18子弹。

#1675独立`test_moving_hazard_physics.ps1`当前61/0、exit0（`etgm-1675-independent-current-5ee0720227b8446199648eef921c6e27`）；`-CancelWaitRegression`61/10、exit1（`etgm-1675-independent-wait-negative-fb135add46244a65a9765af4571d0acd`）；`-OldPathEnd`实际2/2、exit1（`etgm-1675-independent-pathend-negative-a6742d40081946fca5e0014623718727`）。三组都到complete、error=null；正式IL核物理替换2点、Invoke捕获1点。执行原Physics每刚体主循环、MovingPlatform乘员/地格回调、PathMover节点切片，碰撞查询/广相、Unity对象与Invoke调度为模型。独立静核接受latest-only、纠偏耗尽重算方向、同等待期限/跨相位continuation；不代原生物理。作者新28B相邻126/0但旧脚本硬断言compat360导致整体exit1，当前checker更新最低367后最终再执行，旧失败保留。

#650原localZ独立轮在`etgm-r10-cardboard-independent-audio-01cf32ea76b24236bfed3bc4b806382b`：正常260/0，五mutation194/3、257/7、260/3、260/4、245/2，内层行为均1、预期负控外入口0；资源独读9/0，UnityPy依赖不清。此轮不覆盖独立真实child深度反例。worldZ修订独立根`etgm-r10-650-independent-20261126-192abe07`：None/All307/0，compiler/test/tool均0；LocalDepthCapture/Depth47/6、NoGhostDepthOffset/Depth47/4，compile0/test1/tool0。三组rootY0/1/-1与off后ghost移动证明对应深度修正，仍非实际像素/跨包帧序。所有scratch/二进制清理通过，owner为Administrators合法；之前IL/全编旧localZ候选仅保历史，最终组合另取证。

本轮作者清理阻断保留：EnemyVfx早期`original-r2`、`candidate-r1`加载DLL锁定导致Access denied；平台`etgm-r10-platform-fullbuild-32637b219d6b42799c89e3693599789f`与`etgm-r10-platform-final-fullbuild-bb32342a340e4270939a750e89fddae5`生成DLL/RSP被自动策略`blocked by policy`拒绝；audio证据根`etgm-r10-audio-evidence-20261126/product-build`旧0x66中间DLL删除被策略拒绝。Cardboard重复资源结果目录同样被策略拒绝，具体路径留作者交接。均未换方式续删，不作为必须保留的产品依赖。当前输入/未拒绝候选后续清理单列，未说整轮全清。无操作local/、游戏资源、正式插件、存档或.codegraph。

第十轮最终组合独立汇总`%TEMP%/etgm-r10-final-bca5eb4b-independent-20261126-fbc1ffd8/summary.json`。从主仓用`build_review_candidate.ps1 -SourceDirectory <integration>/src -OutputDirectory <新TEMP> -RetainCandidate`编译`bca5eb4b`：600源/63PNG/18引用、0错48警、compiler/tool0，候选在`etgm-r10-final-fullbuild-20261126-fbc1ffd8`。随后实际候选`r10-player-cardboard-native-il.ps1`109/0（worldZ补两项）、`test_projectile_destroy_audio_native_il.ps1`447/0，compile/test/tool均0；分别在`etgm-r10-cardboard-il-final-20261126-fbc1ffd8`和`etgm-r10-audio-il-final-20261126-fbc1ffd8`。正式程序集元数据+managed transpiler执行不等于Unity运行。

同候选源`test_admission_compatibility.ps1`30/0、compile/test/tool0；`test_boss_combat_camera_and_past.ps1`行为126/0与source77/0、总入口0，内部子进程码该旧入口未独立导出，不补造。opcode-SelfTest225/225、policy0、tool0，11parser、删路由、live漂移及7policy全部caught。无重复已通过的行为或资源采样。各入口scratch/生成物已清，最终Retain DLL清理待另记；此前仍为RETAINED，不能冒称默认未保留。

平台当前等待候选`etgm-r10-platform-wait-fullbuild-f79f282223de4046ba142356f764ed07`退出用途后，已核owner Administrators、祖先reparse/无consumer，但DLL/RSP删除也被`blocked by policy`拒绝，命令未执行，保cleanup-preflight-1675.json；不换方式。旧拒绝继续保留，清理不修改功能结论。

最终回读后只删除`etgm-r10-final-fullbuild-20261126-fbc1ffd8/EtgMultiplayerMod.dll`，已核实际owner Administrators、无reparse、consumer0；确认文件不存在，原build RETAINED及stdout不改，另在最终独立汇总根保存retained-dll-cleanup.json。Cardboard`etgm-r10-cardboard-build-344a98c998ce476a9bda5a1cb2a5cd7f`唯一DLL及audio`etgm-r10-audio-postzero-evidence-20261126/product-build`、`etgm-r10-audio-evidence-20261126/product-build-67`两DLL同样成功核清，保报告。audio共享接线静核接受，报告`etgm-r10-audio-shared-audit-20261126-bca5eb4b/verification.md`。

纸箱被拒的重复资源目录精确为`etgm-r10-cardboard-resource-5652fed855a34f2ab38c18617db08a4f`，因policy而非运行依赖保留，未续删。五个r10工作树最终均移除；integration仅空build目录，样式原始输出早已外置。旧拒绝、最小失败原文与当前依赖UnityPy保持，不称所有TEMP已清。

## 曾失败或不构成通过的运行

- 旧拳套夹具缺当前爆炸/蓝色石弹源常量，先记编译失败，再补实际常量提取。ResetBaseline曾漏登记新增用例名，测试体通过而核对失败；修正名称列表后保留原六项失败。
- 宝箱原测试入口缺近期Environment依赖，编译失败不是行为反例或通过。
- 宝箱补闭包后136行为项通过，但终态回发静态检查误指向TickEnvironmentSends；核实回发仍在TickEnvironment，只是多了switchDirection参数，修正检查位置后新运行整体通过。未修改产品终态回发行为。
- 宝箱独立复核随后发现远端持有者重问过期后没有主动升级通知；补权威ACK及40秒后写回/保存场景后139/0，恢复夹具补真实ACK提取后56/0。原136项结果不覆盖该缺口。
- 音频首次全套443项中两项冷启动stop失败；独立检查当次输入发现夹具查固定旧枪`fixture.local.gun`，而场景传入的是新fallback枪。改为查实际参数`gun`、保留唯一租约及来源断言后，诊断全套443/0、原生挂点元数据4/0；第一次失败保留，未改产品来绕过断言。撞击TTL61/0。
- 音频`-Only cold-capture`选择零项，不算覆盖。连续枪口首次缺飞船边界类型，第二次当前27/0但旧基线字段抽取失败，均不记整入口通过。
- 首次Goop清理、历史墓碑输出owner检查被拒，原结果及拒绝保留；不以改入口续删旧拒绝路径。

## 实机及清理边界

没有启动游戏、Unity/Wwise、真实Steam或四端流程，没有部署或发行。未使用WINDOW，N/T不适用。检查中读取原生程序集元数据，不等于执行原生游戏。

输出清理保留命令日志、成员位置和result。生成源码、复制DLL、测试EXE和合成包仅在确认绝对目标、祖先/内部无重解析点、所有权及活跃消费者后删除。`local/`、正式插件、存档配置、游戏资源与`.codegraph`未改。

独立检查者的TEMP清理命令及主控的Vitals清理被自动审批拒绝，返回仅为`blocked by policy`；没有执行删除，没有换方式重试。以下目录均在`%TEMP%`，保留生成物与日志，清理记BLOCKED：

- `etgm-review-release-1553-20261125`：合成发行包与输入。
- `etgm-review-1561-20261125`、`etgm-review-1562-20261125`：离线夹具生成物。
- `etgm-minigame-1561-b245-source-20261125`、`etgm-minigame-1561-b245-run-20261125`、`etgm-minigame-1561-b245-run2-20261125`：拳击基线来源与运行输出。
- `etgm-review-vitals-1555-current`、`etgm-review-vitals-1555-baseline`：Vitals生成源码/EXE与日志。

此前owner拒绝的Goop与墓碑路径仍保留，未重试。音频/宝箱无自动清理的运行输入、复制DLL和测试EXE也保留，未声称清理完成。成功运行的现役构建、拳套与连续枪口入口自行删除其生成物并留下日志；已合入隔离工作树保留为本轮审阅定位，不混入主根其它会话文件。
