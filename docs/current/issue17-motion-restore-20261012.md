# #17 完成结果的停模运动恢复

状态：本轮运动恢复的源码与离线验证完成，客户端原生权威及完整验收仍开放。
对应 [#17 开工评论](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17#issuecomment-228)，精确身份见[同名 JSON](issue17-motion-restore-20261012.json)。

## 基线与范围

- 工作树基线 `ce1b08115262fce7f1be7d54b0426a8476bc6b49`；修改前的产品基线是 `fce6d74cd2f014fc3adb2bdfa28174f092098519` 的首次租约查询。
- 已认证的完成 Snapshot 携带运动观测，但客户端消费者没有写回 `Direction`、`Speed`、`LastVelocity` 和 `AdditionalScaleMultiplier`。
- 本轮在既有停模区间恢复这些字段及刚体速度，每个完成租约、每个实际对象最多一次；重新检查世界序号，迟到结果不得回滚较新的世界样本。
- 不重放 `ReflectBullet`、`Reflected` 或组件生命周期，不改 Owner/Shooter，不授予模拟权。客户端原生授权、父调用者连续执行、碰撞例外、完整组件图、伤害统计和复合效果仍未完成。
- `V47` 仍是最近原生接受点；没有新部署授权，本轮不启动游戏。

## 红测

`tests/test_projectile_reflection_native.ps1 -Out local/issue17-motion-restore-native-20261012-01 -ExpectFailure`：
223 项检查，5 个失败，编译退出 0、测试退出 1。`ExpectFailure` 包装退出 0 不改变失败结论。
失败分别覆盖完成运动值、父调用者收尾、延迟实例化、新租约恢复及已禁用/替换对象。
此前 215 项没有新增失败；另 3 个新检查覆盖较新世界样本、延迟期间的新世界样本和序号环绕。

这些检查运行真实 CLR Harmony 和当前产品消费者；Unity、游戏反射 body、父调用者 body、资源实例化及物理世界边界是替身，不能证明实机客户端授权完成。

## 首轮修复验证

同一套 223 项检查在 `local/issue17-motion-restore-native-20261012-02` 全部通过，
编译和测试退出均为 0。此后补充组件恢复与运动序号的组合检查，以及当前全源码构建，
没有只用首轮绿色作为本轮结论。

补充两项组合检查后，`local/issue17-motion-restore-native-20261012-03` 为 225 项、0 失败：
迟到运动结果不覆盖较新 World，但仍恢复独立的 Agunim 状态；Agunim 配置不符时，
运动恢复成功与组件拒绝分别记录，不隐藏失败，不在后续 Tick 重试组件副作用。

## 构建与失败边界

`local/issue17-motion-restore-build-20261012-01/run.ps1` 调用 `build_and_run.ps1 -BuildOnly`：
300 个 C# 文件、7,647,330 字节、136,326 物理行，63 个 PNG、17 个合法引用；
383 项直接输入前后身份一致，编译响应文件与输入全集对应，编译退出 0。
有 50 项编译警告，明细保留在该目录的 `build.log`，没有声称零警告。

唯一共享候选 `build/EtgMultiplayerMod.dll` 的 SHA256 为
`C1E75EB00C5CC0820F4A63327AE3E63AAE4F1355904B0C155F913D6F3202F3C7`。
正式插件前后均为
`28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4`；
没有部署、启动游戏或新增原生接受检查点。

`local/issue17-motion-restore-retirement-20261012-01` 运行
`-ReviewRetirement -ExpectFailure`：231 项检查、4 个精确旧失败，测试退出 1、包装退出 0。
仍失败的要求是旧对象移除后停止、退休端点保持关闭、旧对象不能再次登记，以及客户端原生执行等待 grant。
JSON 保留四条原始失败文本；不是本轮运动恢复导致的新失败，也没有把它们改成通过。
旧独立客户端 authority 的 16/10，以及独立投递、传输和玩家生产套件本轮未重跑，
不把上轮成绩写成本轮证据。普通 225 项已覆盖修改所在的认证副本消费者、世界样本与父 scope。

## 本轮清理

红测目录 `local/issue17-motion-restore-native-20261012-01`：6 文件、315,672 字节，检查后仍为 6 文件、315,672 字节，删除 0 字节。
绝对路径及祖先没有重解析点。生成的 EXE 和成员副本共 279,063 字节已无继续执行用途；
其余 36,609 字节是输入身份、抽取位置、失败结果和测试明细。

当前 `tools/prune_local.ps1` 的 Apply 按 #20 规则禁用，本轮记为
`BLOCKED / APPLY_DISABLED_REVIEW_REQUIRED`。未请求 Apply、未尝试其他删除方式，
未重试旧策略拒绝，也不把只读检查写成已经清理。清理脚本正在由 Pi A 独立修改，本轮不混入其路径。

第二轮 `local/issue17-motion-restore-native-20261012-02` 同样即时盘点：
6 文件、314,824 字节前后不变，删除 0；其中 EXE/成员副本 279,113 字节可再生，
35,711 字节为输入、位置和结果明细。仍为 `BLOCKED / APPLY_DISABLED_REVIEW_REQUIRED`，
没有发起删除尝试，不沿用已结束的原生部署授权。

第三轮 `local/issue17-motion-restore-native-20261012-03`：6 文件、317,503 字节前后不变，
删除 0；EXE/成员副本 281,673 字节可再生，35,830 字节为最小证据。
绝对路径祖先无重解析点，进程路径/命令行诊断没有匹配，但不构成句柄排他证明。
清理仍为 `BLOCKED / APPLY_DISABLED_REVIEW_REQUIRED`，未请求 Apply。

退休反例轮 `local/issue17-motion-restore-retirement-20261012-01`：
6 文件、318,825 字节前后不变，删除 0；EXE/成员副本 281,673 字节可再生，
37,152 字节为输入、位置、结果和四条失败明细。
祖先无重解析点，进程诊断无匹配但不是排他证明，同样受 Apply 闸门阻止。

四轮合计 1,266,824 -> 1,266,824 字节，删除 0；8 个可再生文件共 1,121,522 字节
明确保留为 BLOCKED，145,302 字节是必要轻量证据，不以失败本身主张永久保存。
构建目录 4 文件、106,981 字节前后不变，是构建脚本、输入身份、结果及警告明细；
连同当前共享 DLL/响应共 3,974,257 字节，共享 build 只计一次。
没有新增源库、游戏程序集或候选 DLL 的整套复制。

## 后续范围

本轮只补齐完成结果的公共运动恢复，不改变协议 131，不改变远端 `Update` 闸门。
客户端 Request/Release/Grant、旧端停止和唯一授权、Owner/Shooter 及碰撞例外、
必要完整组件状态、同步父调用者、Agunim 正反连续、伤害统计及 VFX/音频仍须实现并验收。
不能用本地先执行、阻塞等待 RTT、只异步重放 `ReflectBullet` 或玩家视觉通道替代此目标。
Pi A 的 #20 校验器与 Pi B 的 #19 取回实现由各自任务独立交付，本轮不混入其未审核路径。
