# 2026-11-25 联机审查离线验证

候选由 `b245760c` 隔离，最终以各修复 PR 为准。所有命令使用 PowerShell 7、禁 profile；输出为本轮独占 TEMP 子目录。下列是命令实际返回结果，不把静态检查、边界桩或源码数量计为功能完成率。反编译输入来自游戏根下 `multiplayer_mod/decompiled`，不纳入 Git。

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
