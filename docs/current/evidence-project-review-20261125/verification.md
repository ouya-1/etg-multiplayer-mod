# 联机项目审查验证

2026-11-26，第十八轮，开场基线`c8323c85`、已快进并行main`f4182d2d`，#44瞬时单目标候选compat375/plugin0.375.0、wire255。实际PR与最终验证待完成，整体Goal未完成。PowerShell7/NoProfile，无游戏/Unity/Wwise/Steam执行、部署或发行；未用WINDOW，N/T不适用。

主线产品/集成、Mill隔离表现、Faraday隔离伤害夹具、Arendt独立资源/静核、Russell独立执行。前十七轮固定在[c8323c85验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/c8323c85ee3c31c2bedd2147ff21b8cecc36ab4a/docs/current/evidence-project-review-20261125/verification.md)，保旧失败/作废/r5接受，不改写。

## 已取得证据

| 项目 | 结果 | 限制 |
|---|---|---|
| 实际资源 | 三共享包379枪/18815组件，gun537启用单一Critical替换，761默认禁用；伤害100/力150/白闪/sticky0.6/Firework | 3空脚本+1内置skin未解析，不代全游戏资产覆盖 |
| 安装程序集IL | Move原房间/active/瞄点/最近目标、ProcessEnemy原伤害8参数及HandleKnockback true,false已核 | 只读Cecil，不执行Unity |
| 伤害阶段全量构建 | 独立638源/63PNG/18引用、0错48警 | 早于表现整合，只算阶段构建 |
| 既有Combat回归 | 独立33/33、compileSuccess=true/testExit0 | 实际Before/Queue/Host/Deferred/ACK，Health/Unity/transport为模型；不代新#44行为验收 |
| 相邻剑/刀/翻滚/Devolver | 独立31/0、29/0、78/0、182/0 | 原生方法与产品提取的CLR回归；原编译失败/剑旧shape失败保留 |
| 相邻Freeze | 独立219/0、compile0/test0 | 仅Freeze正控，不代其余状态效果suite；scratch已清 |
| 表现整合阶段构建 | 独立640源0错48警；并行PR1699合并后组合也640源0错48警 | 早于副枪资源归属修正，最终需更新 |
| 最终源码d6e7a0e9构建 | 独立640源/63PNG/18引用、0错48警、compiler0、scratch已清 | 包含副枪地址修正与并行PR1697/1699；不代专项行为 |
| 独立静核 | 伤害/击退与最终视觉源均无产品阻断 | 核原生力/权重/0.5秒、源选敌、副枪资源归属、最终VFX位置及绑定转发；未实机 |
| Hello375 | 独立30/0 | 实际握手内容投影，不代Steam |
| opcode与策略 | 241/241可达、0不可达，SelfTest退出0 | 独立控制台输出，未单独落日志，不代内容行为 |
| 可复现资源入口 | 独立执行InstantSingleResources.py退出0，379枪、唯一启用537、761禁用 | DB critical替换遍历，未遍历全部MonoBehaviour或普通/充能/final |

新候选和相邻模型的最终独立结果待补。本轮未重跑旧实机，不以旧5727作废读数作正控。

## 已暴露并处理的问题

- 相邻剑/刀/翻滚/Devolver入口首次编译缺BlueGuon、Nova、新Single常量以及刀圈的roll伤害转发依赖。已从实际产品抽取这些成员，并补最小模型字段，不用虚构常量掩盖依赖；首编译失败不算产品失败或有效负控。
- 剑入口随后编译成功，但旧包长场景把所有非剑包当成至少32字节，未反映BlueGuon/Nova精确32B与Single精确36B。按现役子类型明确检查实际包长，不跳过这三个类型；旧行为失败保留，修正后独立31/0。
- 视觉夹具首轮在历史IL sidecar条件判断停止，未进入编译，不是行为负控。改为直接只读安装程序集IL后继续，保原结果。
- 主线审查发现Projectile.Owner按player.CurrentGun填PossibleSourceGun，副枪发出的537暴击可能携主枪资源号；已交作者核实并修正真实Critical资源归属。此项未完成前不合PR。

## 最小证据与清理

独占输出均在`C:/Users/admin/AppData/Local/Temp/`：

- `etgm-review18-20261126`：开场API与原#44完整正文/评论。
- `etgm-review18-resource-a56669688bc840ffb14fd2b734edd92f/resources.json`、`native-il.json`：独立资源与安装程序集IL只读结果。
- `etgm-r18-independent-combat-481f061803834128969ce362b0727c88/result.json`：33/33；生成源码/程序集由runner清理。
- `etgm-r18-sword-1699-507c9cddcb0142bfbcd708dfe68788a5`、`etgm-r18-knife-rerun-58e827cb91d24b9286c8b8a3a8ae022d`、`etgm-r18-roll-rerun-d7517f49ad6c49c8ba2c5444ca4f0919`、`etgm-r18-devolver-rerun-b9bf7fa68a6d401a84bbf754c881ab30`：四相邻最终阶段结果。
- `issue4-candidate-build-21458a1d07f34ecd94584ff6b040d6e6`与`issue4-candidate-build-3c1a7e23acf34376b5f192c1c08addfc`：640源阶段/并行main组合构建，scratch已清。
- `issue4-candidate-build-079e3a14177442a998aee56fb5ca3bc4`：最终源码d6e7a0e9完整构建640源0错48警，scratch已清。
- `etgm-r18-hello-375-f408467b018444f59684e9c04fe49090`：Hello30/0。
- `etgm-r18-freeze-positive-3747e70fc11d4cdeb47d2bf1df8fb95d`：Freeze219/0，scratch已清。
- `etgm-r18-fresh-instant-resources-6fb6d450bad740cca0f8ecab543af870.json`：独立重新读取安装资源，供最终两套夹具消费；无历史IL sidecar依赖。

独立构建scratch已清，活跃三工作树暂留。本轮一条TEMP直接文件清理请求被自动审批以`blocked by policy`在执行前拒绝，没有删除。涉及以下首轮输出，全部原地保留，不重试或递归包含根绕过：

- `etgm-r18-sword-0cbdea138e1544b0b5d1b8ee8d17910b`与`etgm-r18-knife-46ce8b00d5b741308fedbfe25f0793da`各自的`generated-sources.json`、`spans.json`。
- `etgm-r18-roll-31a8c854b9674e73bb9f0f1b80db90b7`内`0Harmony.dll`、`Combat.cs`、`EtgMultiplayerDeathStreamWire.cs`、`EtgMultiplayerEnemyDeathProfiles.cs`、`EtgMultiplayerProjectileWire.cs`、`Mono.Cecil.dll`、`MonoMod.RuntimeDetour.dll`、`MonoMod.Utils.dll`、`NativeRoll.cs`、`Roll.cs`、`RollDamageFixture.cs`、`RollDamageFixture.exe`、`RollDamageStubs.cs`、`SwordDamageStubs.cs`。
- 请求还枚举`etgm-r18-devolver-1602be66688a4110bc3a47168d2ec3d1`，当时两个日志/结果均在保留名单，没有拟删文件。Roll rerun与其他rerun不在该拒绝请求范围内。

随后主线只读确认Roll rerun为直接TEMP子目录、祖先无reparse、归属Administrators且无活跃消费者，尝试删除该目录同名14个生成源码/程序集（保留compile.log/result.json/result.txt）。该独立请求也在执行前被自动审批以`blocked by policy`拒绝；`etgm-r18-roll-rerun-d7517f49ad6c49c8ba2c5444ca4f0919`及其14文件现同样冻结保留，不再重试。上述两次拒绝均不改变离线测试结果。

第十七轮作者pyc及包含测试树、此前16文件/七根/14文件/八DLL拒绝保留，不重试、不递归整树绕过；本轮清理不触正式插件、资源、存档、local或.codegraph。
