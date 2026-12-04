# #2145：罪犯/猎人过去客机导演与副本冲突

本轮仅本地实现和离线验证，基线 `f7915040ac00a8450436a4c42a56ea63c4816035`，工作树 `C:\workbase\etgm-third-past`，分支 `fix/three-player-past`。未改共享摘要、协议、已有清理及结局通道；未开游戏、推送、部署或访问 Gitea。原实机失败没有改写。未用 WINDOW。

## 修改与验收边界

| 子项 | 修改/保留 | 证据与结论 |
|---|---|---|
| 罪犯即时开战、正常对白及恐慌开战 | 在 `ConvictPastController.Start`、`HandleBossStart` 的 `MoveNext` 内替换 `AllHealthHavers` 读取；仅联机会话客机得到共享空列表，主机/单机仍取原生列表。 | 客机导演不再对 Boss 副本移动、重建刚体、调用可见性或原生 intro；谈话对象退场、相机解锁仍执行。CLR 正控及两个独立漏挂负控通过。 |
| 猎人启动 | `Guide.Start` 的敌人列表同样按端权选择；客机在原生 `TriggerPastFadeIn` 后结束迭代器，跳过 Dr. Wolf 刚体禁用和 Boss 停用。 | `m_transform/m_guide/m_coop/m_dog`、两个互动订阅、等待生成及淡入保留。有/无本地狗、合作/单机初始化覆盖。原生 IL 确认淡入后没有其他对白初始化，且无异常清理区，状态机每次入口已置 `$PC=-1`。 |
| 猎人战斗触发 | `Guide.TriggerBoss` 只在主机/单机运行；客机对白及结局方法不被本补丁屏蔽。 | 实际 Harmony 安装器在 CLR 夹具中执行；前置缺失负控能触发失败。完整 Unity 对白和结局未执行。 |
| 切关清状态 | 不新增清理调用。 | 编译 DLL 静核：`ApplyRecoveryFloor → ClearEnemies → ClearBossState → ClearPastScene`，且唯一 `ClearEnemies` 在 `currentFloorDescriptor` 替换前。主机 `AdvanceToNextQueuedPastCR.MoveNext` 原有一次 `ClearPastScene` 保留。三条断链、一次倒序的内存 IL 负控均被静态判据识别；不是实际切层运行证据。 |
| 敌人属性与结局 | 不新增 `IsGone`、碰撞开启、全局可见性写入；保留 `NativeRoomVisibilityOwnerPrefix` 和既有两角色死亡重播。 | 敌人存在性专项 1337 项及 30 个负控通过；两角色结局源码形状检查分别 57、42 项通过。既有反射 owner 的值仍是 `__instance.gameObject`；本票通过阻断导演写入消除争用，不移除该修复。 |

源码：`src/EtgMultiplayerPastCombatDirectors.cs`（安装、端权和迭代器改写），`src/EtgMultiplayerPastScene.cs:349`（接入）。无热路径 Find；空列表仅静态初始化一次，反射查找和 IL 构建只发生在安装时。

原生只读输入：安装目录 `multiplayer_mod/decompiled/ConvictPastController.cs:41,247,255` 与 `GuidePastController.cs:46,228`；安装版 `EtG_Data/Managed/Assembly-CSharp.dll`。罪犯两迭代器各一次 `ldsfld AllHealthHavers`，猎人 Start 同样一次；不是只改返回 `IEnumerator` 的外层工厂方法。

## 命令与结果

全部在该隔离树以 PowerShell 7.6.5、禁 profile 执行，输出只在本树 `build`。

| 命令 | 结果 |
|---|---|
| `./tools/build_and_run.ps1 -BuildOnly -BuildGameRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'` | `BUILD-OK NOT-DEPLOYED`，0 错误、48 警告，警告均在本票未修改的源码。 |
| `./tests/test_past_combat_directors_2145.ps1` | CLR 正控 40 项，7 个产品负控均编译成功、按预期退出 1；23 项 IL 静态检查含 4 个切层链负控。 |
| `./tests/test_enemy_presence.ps1` | 正控 1337 项；30 个负控均命中预期失败。 |
| `./tests/test_guide_death_replay.ps1` | 57 项源码形状检查通过。 |
| `./tests/test_convict_death_replay.ps1` | 42 项源码形状检查通过。 |
| `git diff --check` | 通过。 |

新增专项入口 `tests/test_past_combat_directors_2145.ps1`，夹具 `tests/PastCombatDirectors2145.cs`。运行时从反编译源抽取完整 Guide.Start、Convict.HandleBossStart 和 HandlePrematurePanic；罪犯 Start 只抽生成等待、恐慌订阅与即时开战分支，正常长对白不包含在此投影内。Guide 的互动处理/TriggerBoss 是可观测桩，检验回调保留及前置端权；不声称执行了完整原生过场。敌人、物理、渲染、Unity 协程调度和网络是边界，不能据此验收真实三端可见性或帧序。

负控分别覆盖罪犯即时/对白漏挂、猎人隐藏列表/淡入后退出/TriggerBoss 漏挂、误禁主机和断开会话客机。切层负控仅修改内存 Cecil 对象，不写回产品 DLL。生成源码、可执行文件和依赖复制件在核绝对路径、祖先重解析点、所有权及活跃消费者后删除；保留最小日志/result.json 与当前产品编译候选，不触碰 `local/`。

不把本轮离线通过视为公网联机、实机恢复或两角色完整结局验收；按用户本轮限制没有更新远端票面。
