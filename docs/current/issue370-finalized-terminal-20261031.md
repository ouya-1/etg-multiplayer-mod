# #370 同步终局捕获与明确销毁终点（2026-10-31）

## 当前边界

本轮关联 [#370](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370)，重点为合并子项 #205 Mouser、#212 Chicken/Snake。基线 `cdbbb5241ebacdb44e9859e726ed163e053e5ecc`。**整票未验收、不勾子项，不把原生启动或分析器 PASS 当产品完成。** 可移植的轻量结论、输入 SHA256 与各执行/核验边界集中在 [本轮回执](issue370-369-evidence-20261031.json)，不包含原始游戏日志、个人存档内容、二进制或反编译正文。

### 先更正原生证据

`native-370z2` 评论 10601 的两处推断已在 [评论 10612](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370#issuecomment-10612) 撤回，旧记录不改写：

- 62/79/63 ms 是客机最后一条 `ROSTER-ROOT-STATE` 距主机击杀的时间；STATE 只在值变化时输出，**不是身体消失或停止绘制时刻**。静止但仍可见的对象可以不再写行。
- 当时 WallMimic 名单无 `destroy=erase`，走普通 health kill，不能作为显式擦除负控。
- 可保留主机捕获/发布进到 3/3、客机 `miss=0`/`grace=0/0/0` 的产品日志观察；这不代替销毁终点或像素证据。
- 原轮仍是 `NATIVE_OBSERVED_REVIEW_REQUIRED`。存档审计仍记录 `FORMAL_SAVE_CHANGED`，列出的变化在 Unity/Analytics；不改成隔离通过。

## 产品候选 v2

主机 `HealthHaver.FinalizeDeath` postfix 在原生请求销毁、对象仍有效时调用共用 `AssembleHostDeath`，把成品保存到 `finalizedHostDeaths`。扫描的 null/dead 分支取成品，不重跑装配副作用；正常 erase 与同伴捕获前有既有过滤。线格式、协议版本及客机接收/重放不改。

追加生命周期清理：`ClearEnemies` 在 `enemyStates.Clear()` 之后、`nextEnemyId=0` 之前清空捕获表；TTL 只管同层残条。独立静态复核确认接线无条件、位置正确；10 个静态源码测试含 3 个内存负控通过。该测试**不运行产品**，不能证明实际跨楼层串票发生或不发生。

身份：

| 项目 | SHA256 |
|---|---|
| 产品源 `src/EtgMultiplayerMod.cs` | `a80d9f70fbf9daec6595c890e457cef5cc17ac626931ef9bbec7741bcc8a191a` |
| 编辑 v2 暂存补丁 | `fd7d96d15cb10eec0524fbb5806b6a922dfafe1df4db9b426c5f04f79e834393` |
| 清理接线测试 | `1bed8d7f624a1d1f7a8e75c1c57911793ea21e1c93168e891cb49830e1f3adbc` |

v2 经规定三方应用时只有 Prune 注释产生冲突；仅解析该块为已检查的 v2，再核对源与 index 都逐字节相同。原应用失败日志保留，组合候选必须重新检查，不能借 v1 编译或原生回执通过。

### 尚未接受的产品边界

独立复核仅确认成功捕获后的 cache-hit 不重装配；整条复合主张仍有未核验部分：若同层先 capture、随后 erase 且同帧 actor 还非 Unity-null，dead 分支取旧记录，而 null 分支先处理 erase。此为**静态条件差异**，原生实际可达时序没有确认，不写成已发生产品缺陷。捕获后 Manual/同伴状态变化及跨楼层时序也未由本轮覆盖。

## 终点量具 v3

新增只读生命周期记录，缓存 actor 引用跨 `enemyStates`/`AllEnemies` 移除继续轮询；只有 Unity 自己的对象失效判定写一次 GONE。每具 poll 只取一个 `sampleTc`，lastAlive/lastDrawn/GONE.tc 共用该值。lastDrawn 仅表示 renderer 启用与层级激活，**不是像素可见性证明**。

- 主机击杀前写 `ROSTER-DEATH-OWNER`：线上 wireId、本端 instance、GUID、method、tc。
- 客机写 LIFE/LIFE-BIND/GONE/LIFE-END；配对用 wireId、GUID与客机本端生命周期身份，**不比较两端 native instance 编号**。
- 无 owner/GONE/采样覆盖、身份冲突、矛盾终点一律未核验，不能用末条 STATE 顶替。
- 500 ms 不变；erase/control 仅列观察，不自动使产品票通过。
- 名单现在显式给 WallMimic `destroy=erase`；旧名单输入及错误注释单独保全，不覆盖 v1 身份回执。

v1 独立核验发现同 wire 不同 GUID、dead/owner时序/END/polls门未执行及 late bind 无效；v2 补齐后又发现未知 GONE wire 可假 OK、回绕 bind 误拒，以及同 poll 两次时钟读取与消费端矛盾。前两版回执和 refuted 结论保持。v3 限定修正后三文件已合入，独立 52 个合成/源码接线测试与 14 个旧根自测通过；终点 wire/BIND 回绕及单 sampleTc 各有独立限定静态确认，不是 C# 编译或原生通过。

| v3 输入 | SHA256 |
|---|---|
| `tests/RealPlayEnemyRoster.cs` | `384444ed7398c05a97b9480a1269e9bd005b330a2d07a088ca6b865436e936a8` |
| `tests/analyze_enemy_noclip_terminal.py` | `c5be3d17a045d71b1fc8495e56645e8dcb60a46301bbbda85f69b6ccf2aba235` |
| `tests/test_enemy_noclip_terminal.py` | `0302366e60016a5ded9782c6f614be3a9acb909baacc8881da6d478b8f0b3a27` |
| v3 编辑补丁 | `887c7e0f7f4678a5bd06c58152f1d238735ee24f9b690b7716ab3cff412fa69e` |

### 同伴切片既有红灯

原切片缺三个外部表现桩，未修改基线和 v1 都 CS0103。只加 `DropBossActorVisual`、`DropTreadnaughtPresentation`、`NoteEnemyVfxDying` 三个 void 空桩，不改断言或产品。独立执行 310 检查/0 失败、22 个变异全部拒绝，独立静态复核确认不是把编译失败算 killed。应用文件与测试候选相同，组合产品仍须另检。

## 组合检查与原生收口

组合候选 `build/goal-20261031-s2/combined-370-v2-root-v3/candidate.json` 绑定 2042 源/测试/资源输入、21 编译引用，以及准确暂存树。补丁 SHA256 `93718a050271e219a27b9b6dfb38bec8f189eac411af8bdb9455e3e7be6d4d4a`，产品源码集合摘要 `83E1C4D980A2662B94C0168A1F19C50364FD761F3F70D0FB34C1A4D0346DF0F7`。

独立检查者固定 9 项检查已执行完，每命令 120 s、每项一次：静态重置 10、终点 52、旧根 14、同伴 310/22 变异、0x1B 8 变异、0xD3 80、完整产品 BuildOnly、23 IL 契约、探针 138 源 CompileOnly（errors=0、warnings=155、点名 Roster 进编译集），全部 exit 0。DLL SHA256 `a6169bd3a81d6c7d43cd21c1dd9d345cc8b3e9b86382eabee1c7b8a37c11a86a`。回执记 `inputsUnchanged=true`；独立静态核验确认编译诊断/执行范围，但未取得完整逐输入前后测量，**不把布尔值当成已独立证明的全部输入恒等**。这些是离线/编译回执，不是实机通过。

### 新原生窗口 `native-370z3`

原生只开一个双端窗口，加载上述同一 DLL，`Floors=1/Seconds=300`、名单 `dwell=30`、开启 shard/death-drop/child 只读 trace。准确七文件暂存树 `b4d7ef7b46841dfde0f7b1cbae23485eaaf69b2a`；探针 DLL `30c1561efbb73ac960df62428773f885028a7996257caabd408ea96fd1e25596`。流程自然结束 exit 0、两端 owned process disposed=true/failures=[]；原状态保持 `NATIVE_OBSERVED_REVIEW_REQUIRED`，不是产品验收。

| 目标 | 主机计划 kill.tc | 客机 GONE.tc | 差值 ms | 口径 |
|---|---:|---:|---:|---|
| Snake，wire 61 / 客机 instance -146448 | 685779984 | 685780062 | 78 | 同 wire/GUID/本端 LIFE 身份且主机 dead=1，日志层有限确认 |
| Mouser，wire 62 / 客机 instance -155864 | 685812515 | 685812562 | 47 | 同上；若改用 owner.tc 则是 62 ms，本文不偷换 kill 锚 |
| Chicken | 685747468（dead=0 / owner=-1） | 685721406（更早） | 不配对 | 驻留期已终局，计划 kill 锚无效，未核验 |
| AngryBook / Mimic_Black | 685845015 / 685877531 | 685845390 / 685877953 | 375 / 422 | 有剪辑控制，仅观察 |
| WallMimic，wire 65 | 685912078（method=erase） | 685912218 | 140 | 实际 erase，单列，不套无剪辑 500 ms 判据 |

独立核验 `v-root-identity` 逐条读 OWNER/KILL/LIFE/GONE/END，确认前两具配对与 Chicken 的 fail-closed 拒收。TickCount 差值不是精确销毁瞬时/像素消失证明；本次没有独立证明全部 DLL↔源码↔完整原始日志历史恒等。总分析 **BLOCKED：3 个目标只有 2 个有效观测**，不勾 #205/#212。

Chicken 的同 wire 60 原生 `OnPreDeath` 在 spawn 后 3.916 s（685721390）已发生，8 条碎片与 finalize 同期；客机 GONE 比 30 s 后的计划 kill 早 26,062 ms。独立 `v-root-lifecycle` 确认事件顺序和夹具驻留循环没有 actor 存活早退。**真正致死调用/伤害来源仍未知**，不能说它从未死亡、也不猜测 KillOnRoomUnseal 已实际触发。后续若补计划死亡，只在同 actor 有效且可读 owner 时安排更早窗口；先前死亡拒收/单列，不抬血、不改产品或关闭猜测组件。

### 同窗死亡阶段/碎片边界

独立 checker 保存实际退出码：death-stage **exit 1 / failed**，包含 `print(text)` 的 GBK `UnicodeEncodeError`（JSON 在崩溃前已经写出）；death-drop **exit 1 / failed**；root-match **exit 3 / partial**。没有重跑覆盖失败，也没有为了绿改变门限。

- Chicken/Mouser/AngryBook/Mimic_Black 的碎片日志数量为 8/8、2/2、6/6、10/10，独立 `v-370-135` 有限确认 id=60/62/63/64、GUID/cluster/object/hframe/tc 的对应。分析器自报总 26 对、时差全 0，但已展开日志没有 seq，**完整同 wire/seq 的主张仍未核验**。
- AngryBook 原生 OnPreDeath→第一条 shard tx 恰为 **500 ms**；仅这一个窗口/变体，不能替怒书四色及更早 Necronomicon 的 1141 ms 证据通过。
- Snake 无 `SpawnShardsOnDeath` 是 N/A；death-drop 把它列 unobserved 不转成产品缺陷。WallMimic 是实际 erase，本窗 0/0 不套正常死亡 cardRange `[6,8]` 判断产品缺陷；它的原生关闭动画器事实不证明正常死亡也失败。
- 0xD3 本窗没有触发，0/0 不是通过。根 STATE 最后变化不是 GONE；不拿本次控制相位代替 #149/#151/#154 的同窗手/影/独立子节点缺项。

### 正式文件、存档审计与执行限制

正式 exe/appid/doorstop/插件 DLL/Mod 配置五项 before/after SHA256 均相同；正式插件没有部署/Release。存档审计仍保持 **FORMAL_SAVE_CHANGED**，失败 `FORMAL_SAVE_MISSING/SAVE_FILE_SET_CHANGED/FORMAL_SAVE_METADATA_CHANGED`。本回执列出的 missing/added/metadataChanged 均在 Unity/Analytics，changed=[]；这只是差异集合的范围，**不是隔离成立、存档未写过或原生审计通过**。必要正式存档备份保留，不发布个人路径/内容、不恢复或删除正式存档。

终点 checker 初猜 Python 路径不存在，打印的陈旧 LASTEXITCODE 不算执行；初次真实调用因自建输出目录 FileExistsError exit 1，随后移动 3 个自产文件并删自产空目录，偏离“不清理”任务边界。自报 7 调用超过 6；原 JSON 的 `no cleanup performed` 与实际迁移相冲突，原件保留，本条补充说明不改写历史。独立终点复核 8 调用/5 文件、碎片复核 10 调用/6 文件；两次超长日志 Read 限制不是产品失败。编译/执行/静态核验各自范围分开记。

#369 v7 两文件在原生 `afterVerified=true` **之后**才应用，产品与 Roster 没变。后来九文件暂存树 `f9f824549667c9d0a8915be95b69f6e2e3dc4f64` 不回填成本次原生树；最终提交身份另冻。

## 已完成清理

| 范围 | 清理前 B | 清理后 B | 回收 B |
|---|---:|---:|---:|
| `native-370z2` 已审运行副本/重复输入/日志/缓存 | 133,222,376 | 27,372,865 | 105,849,511 |
| 编辑者及独立检查者两轮同伴离线输出 | 3,067,069 | 0 | 3,067,069 |
| 组合检查编译/变异/探针重复输出 | 20,447,362 | 0 | 20,447,362 |
| `native-370z3` 可再生运行副本/完整日志/缓存 | 129,378,140 | 27,029,299 | 102,348,841 |
| 本轮七组重复准确源码快照 | 2,828,094 | 0 | 2,828,094 |
| 五个本轮编辑工作树（local 守卫 BLOCKED） | 591,826,449 | 591,826,449 | 0 |

旧原生最小证据 1,164,611 B、新窗口最小证据约 1.16 MB 另行保全；必要存档备份、配置副本与审计留存，正式插件/资源/正式存档/配置/`.codegraph`/`local/` 未动。本轮新原生清理前验证所有摘录源与死亡轴输入 SHA256、绝对路径、重解析点、owned 进程已结束，当前复核没有原始完整日志消费者；删除完整日志/副本不会改写原 manifest，原样重放需重新生成输入。清理回执 `build/goal-20261031-s2/cleanup-native-370z3.json`，结果仍 BLOCKED。旧清理前两次只读盘点因祖先类型误判受阻，无删除；单独诊断明确 `DirectoryInfo.Parent` 不含 provider 的 `PSIsContainer` 属性，按真实类型修正后通过原路径、重解析点、进程检查再清理，未绕过守卫。

### 同步与收尾身份

[独立收尾回执](issue370-369-closeout-20261031.json) 记录合入身份及其后清理成功/BLOCKED 的范围；先前测试 manifest 和执行结论不回填。

源/测试/六项中文记录共 15 路径，经独立最终 checker 与独立静态核验后在任务分支提交 `d785d8715e611e1cbf650aa50fa053f860ab3920`，正常 [PR #396](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/396) 合入 `88632a5b41ed5426ce274fa14f8a2384a7e52330`；本地/远端 main 一致，合入 tree `e9ce309f0e175977a5ad8382fa8003487e10ed89` 与最终候选相同。提交补丁 SHA256 `4fd06d3ec0c9d85e4cc137d98766c238be408d96ebbc061b1ccc0051ce64ce05`。仓库检查扫描待推送提交（3555 文件 / 114028182 唯一 blob 字节）；没有强推、全区暂存或正式部署。源检查点同步不代表 #370/#369 验收。

最终 checker 五条固定命令各记录 exit 0；其另一个辅助 `git cat-file --output` 不支持，实际 exit 129 保留。四个 Git/仓库检查是在同一工具 120 s 窗口顺序执行，不能说各自独立超时；既有 before/after status 计数字段错误另有说明，不报告干净工作区（历史 untracked 保留）。独立 verifier 静态确认精确 15 路径/hash/checksum 门与真实退出记录，只限登记内容及所列回执；全历史 2042 输入/未跟踪内容恒等/工具历史源绑定仍未核验。

后收尾七组 source-only 准确快照已删除 2,828,094 B，外层身份/补丁/原失败保留；`cleanup-round-snapshots.json` 记录原样回放退役。五个本轮编辑 worktree 的 `-Apply` 在验证阶段因 `local` 目录守卫停止（exit 1），没有进入任何 worktree remove：各为 133,670,512 / 114,527,935 / 114,498,949 / 114,624,173 / 114,504,880 B，合计 **591,826,449 B**。`cleanup-owned-editors-blocked.json` 保留错误与范围；不得改守卫/搬移或删除 local/换通路执行。源已集成，副本暂无产品输入用途但受策略保护，明确 BLOCKED、不宣称已清理；必要输入仍在主检出/Git。

Gitea 当前新增 [#370 评论 10614](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370#issuecomment-10614)、[#369 评论 10616](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/369#issuecomment-10616)，均保持原清单和 open。
