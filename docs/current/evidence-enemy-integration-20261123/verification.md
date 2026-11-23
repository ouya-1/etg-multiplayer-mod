# 十项敌人同步候选整合验证

基线 `d112d2f4`，整合PR #1411已合入 `b67f6b1b`；compat337、wire255。原PR #1379/#1380/#1383/#1384/#1386/#1398/#1400/#1402/#1403/#1405 的提交保留。八功能Issue已关闭，#23/#332开放，正文进度均+0；原十PR已关闭并注明经1411整合。没有运行游戏、Unity或Steam，没有WINDOW判定，N/T不适用。

## 生产源码与独立复核

Wiki通过 `.wiki.git` 取得 `33770063`，对照联机实现地图与本批 `AIActor.ConfigureOnPlacement`、`SpawnEnemyOnDeath.HandleSpawn`、`TeleportBehavior.DoTeleport`、`AdvancedDraGunDeathController.OnBossDeath` 等函数页。直接回读合法游戏的反编译目录；高级龙震屏及机枪鸥灯光关联另经只读资源核实。

独立静态审查发现并推动三处补修：

1. 房间登记过滤使原生 `BossLightHelper.Start` 的敌人列表取首项失败。客机灯光改等同房网络Boss，使用实际同步的健康对象；死亡登记直接补绑和传递终态，继续原生脉冲/旋转协程。未再将隔离敌人放回游戏活动名单。
2. 暂停续包超过八样本窗口时，队友弹从历史最旧点及0.02位移下限继续爬行。接收仍更新历史，零游戏时差的渲染保持当前点，恢复后继续推进。
3. 较早完整快照虽不回退位置序号，却重置预测年龄。新增位置接收时刻，仅随接受的位置推进；完整包新鲜度、动画、存在性和beam仍按各自状态更新。

静态复核不能替代Unity对象生命周期、真实网络及视觉验收。

## 实际命令与结果

所有PowerShell命令以7.x、`-NoProfile`执行。下表只写限定命令结果，数字不是全项目完成率。

| 入口（tests/下，除注明者） | 结果与范围 |
|---|---|
| 游戏原目录 `tools/build_review_candidate.ps1 -SourceDirectory <当前树>/src` | 最终553源、63PNG、18引用，0错误101警告；exit0，编译目录自动清理，不保留/部署DLL |
| `test_projectile_catalog_flow.ps1` | 候选10/0；`-BaselineRevision d112d2f4` 10项仅owner0失败（exit1预期负控） |
| `test_enemy_presentation_wire_allocations.ps1` | 血量3663项、laser194、VFX73、分配275项：语义/分配失败均0；不推断实机帧时收益 |
| `test_bulletking_presentation.ps1` | wire71、零ID实际接收/死亡准备、observer67、analyzer12、接线35均通过 |
| `test_native_enemy_placement.ps1` | 20项及7个变异负控通过 |
| `test_enemy_death_script_capture.ps1` | 21/0 |
| `test_enemy_spawn_position.ps1` | 补修后36/0；`-SourceRevision dddabaca` 36项6失败。live预测2.5→2、pending约2.5→3在补修后均保持约2.5 |
| `test_enemy_teleport_radius.py` | 10/0；CLR几何/同房收集/validator，不是原生落点观察 |
| `test_enemy_target_scratch_allocations.ps1` | 0/1/3远端槽位的暂存分配对照及剪枝通过；敌人消费与Unity对象为桩 |
| `test_player_shot_variant_catalog.ps1 -BaselineRevision d112d2f4 -BaselineProfile OwnerlessShooter` | candidate99/0、baseline99项预期两类ownerless失败，runner exit0 |
| `test_projectile_motion.ps1` | 31/0 |
| `test_player_shot_delay_step.ps1` | 暂停历史淘汰新反例修前34项1失败、修后34/0；独立执行同为34/0 |
| `test_source_offset_estimator.ps1` | 14/0 |
| `test_enemy_height_snapshot.ps1` | 46/0，桩字段1条未赋值编译警告 |
| `test_enemy_presence.ps1` | 1331/0，26个变异均被检出 |
| `test_enemy_root_time_scale.ps1` | 13 cases、123/0 |
| `test_enemy_snapshot_refresh.ps1` | 36/0，8个变异均被检出 |
| `test_admission_compatibility.ps1` | 30/0 |
| `test_version_badge.ps1` | 42/0，未视觉验收 |
| `test_opcode_reachability.ps1 -ParserDirectory $PSHOME` | 219/219可达，策略reasons=0；93个既存live/target策略差异及1项未分类仍照录 |

最终独立执行：`test_boss_light.ps1` 24/0；`-NegativeControl missing-terminal` 为24项8失败，runner正确记录NEGATIVE_CONTROL_REFUTED。测试编译完整原生BossLightHelper并安装真实Harmony Start前缀，实际生产死亡登记和血量写入参与执行；Unity对象、房间及协程调度为桩。`test_enemy_vfx_dying_clock.ps1` 32/0、`test_enemy_child_dying_clock.ps1` 21/0，后者两条既有桩字段警告。四次入口均exit0，负控内部程序exit1为预期。

## 失败记录与清理

初轮catalog因旧四参桩及缺出生字段编译失败；高度/存在性/根时标因旧内联提取锚点失效而受阻。适配真实生产apply方法后通过，未复制方法或放宽原检查；存在性适配中还保留一份变异编译失败。variant初轮将新基线误当旧历史profile，candidate99/0，但runner拒绝负控；改用显式profile后双方同99项。opcode初次缺默认Parser目录，指定现有Roslyn后通过。以上旧失败日志保留。

主树TEMP前缀 `etgm-integration-20261123-` 下保留命令、结果及失败日志；无原生日志或个人资料。catalog、delay、height、presence、root、BossLight及编译入口已清各自生成物；额外清除了本轮bulletking、child、death-script、VFX、旧root、snapshot-refresh及build下placement目录的exe/源码切片/旧identity，仅留必要结果。清理前核对绝对路径、祖先无重解析点、当前所有权及无活跃消费者。

独立执行阶段，`command-afcd21d30fa0/enemy-teleport-radius` 的两个生成文件与build下同前缀source-offset目录的exe，在同一清理命令中被自动策略以 `blocked by policy` 拒绝；未换方式重试，保留CLEANUP_BLOCKED。旧会话清理阻断也不重试。Wiki克隆保留作后续全量审查输入；未触local、正式插件、游戏资源、存档配置或.codegraph。

灯光实现者的 `etgm-boss-light-*` TEMP输出和隔离工作树清理也被策略拒绝，保留CLEANUP_BLOCKED；主线程未重试。独立执行者最后两套 `light-vfx-clock-ade5f1723678` / `light-child-clock-ade5f1723678` 以及主树 `root-fixed` 的生成源码和exe已按相同检查清除，保留日志/结果。主树本轮已无运行测试进程；原有未跟踪请求JSON和工具未暂存。
