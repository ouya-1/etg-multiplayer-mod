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
