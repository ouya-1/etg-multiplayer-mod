# #1283 性能配置退役与 P2 离线入口

基线 `dea93db3`，分支 `fix/steam-perf-tools-20261120`。本轮仅退役无消费者配置、恢复现役夹具；不重开 GC 或旧候选性能研究。历史失败、缺证和旧运行记录不改写。

## 当前有效配置

- 删除 `allocSpikeEnabled/Bytes/Ms` 及三个读取方法。`ETGM_ALLOC_SPIKE`、`ETGM_ALLOC_SPIKE_MS`、`ETGM_ALLOC_FRAME_MB` 不再读取；旧记录中请求过这些变量，不证明当时实际阈值受它们控制。
- `AllocRecorderPlan` 保持游戏内资格 **100ms 或 8MiB**，保留 Top20、加载桶及堆增长最大值的原规则。`ETGM_RECORDER_MODE` 与 `ETGM_ALLOC_INTERVAL` 行为不变。
- `ETGM_PERF_ARM_ITEM` 只接受大小写精确匹配的 `A/B`；`C/D/E` 与其它值均回退 `none`，`ArmForItem` 返回 `-1`。A/B 仍在 arm 1 激活，默认单臂关闭；Count 1–4、Seconds 1–120 的原范围不变。

## 夹具和命令

在本 worktree 用 PowerShell 7、`-NoProfile` 执行：

```powershell
& .\tests\test_perf_arms_offline.ps1
& .\tests\test_perf_p2_equivalence.ps1 -ParserDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\sync_audit\bin\Debug\net8.0'
```

两个入口默认新建独占 TEMP 子目录，可选择本 worktree 的 build 输出；不读取旧 local 快照。P2 显式指定已有 Roslyn 程序集路径，缺依赖即报错，不写索引。入口移除哈希、文件大小身份统计和固定路径覆盖，只留下日志、TSV、结果；生成源码和可执行文件按归属、祖先、重解析点与活跃消费者检查后删除。

P2 编入真实 `PerfArms`，抽取真实 A 臂扫描方法和 scratch 字段。默认、A、B 三种进程配置分别验证调度与扫描集合；数组/List 调用计数检验 A 臂实际执行，避免以恒 false 替身绕过分支。B 在该夹具中验证真实调度及扫描仍走原分支，不代表弹丸 B 构包性能验收。原四种场景、非空观测、动态子对象、trail memo 失效、异常/卸载诊断及规则真值表保留。

## 本轮作者执行

| 检查 | 实际结果 |
|---|---|
| PerfArms | 11 模式、1565 项通过；C/D/E 配置实际输出 none |
| 旧 PerfArms + 当前断言 | 编译成功；默认组 152 项中 7 项失败，命中三个 parser、三个 mapping 与候选真值表 |
| AllocRecorderPlan / Mode | 41/0、115/0；使用现役纯逻辑源码和既有测试 |
| 旧 P2 投影 | 编译失败，两个 CS0103：PerfArms、DiscoverLocalPlayerMeshesArmListReuse |
| 当前 P2 默认/A/B | 各 4 场景、6 tick、27 行、19 项、0 差异/失败 |
| P2 List / A 臂 List 负控 | 均编译成功、exit 1；各 10 处差异、3 项失败 |
| P2 规则 | 48/0；异常、卸载及回执字段源码检查成立，取消 productHash 条件 |
| 完整插件编译 | 544 源、63 PNG、18 引用，0 错误、102 警告 |

轻量证据在本机 TEMP：`perf-arms-offline-85dfcdc3d9d34e9fb68b69cea165452d/offline-receipt.json`、`p2-equiv-20261120-024629-691-dd483adf/receipt.json`、`etgm-1283-build-6eaa2e8a8bec427bbe383fad05c3ef7c/result.json`。本轮生成输入和二进制已清，保留结果/日志/TSV，无清理阻断。

这些是 CLR 夹具、编译与源码连接证据；Unity 枚举和捕获边界由夹具模拟，未执行真实 Harmony 安装、Steam、实机或性能比较。旧投影失败作为失败证据保留，不算产品负控或性能改善。未用 WINDOW，未部署、未发行；独立执行/静态核验留集成方，不补票面验收勾选。
