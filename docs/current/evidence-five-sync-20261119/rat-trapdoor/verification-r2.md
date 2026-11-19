# #1268 RatTrapdoor 桩修正后 r2

2026-11-19。**正例 169 检查、0 失败；五负控均精确命中唯一预期失败。六条脚本命令退出码均为 0，全部 compileSuccess=true。** 原六份编译失败及诊断保留，没有重写历史结果。

启动核实原鼠入口树 `C:\Users\admin\AppData\Local\Temp\etgm-rat-hidden-entrance-20261119` HEAD `6146e8979e0c0a5c87009bb3d5272a499f765384`、工作树干净；该提交仅修正 NativeStubs 的灯光方法签名。集成树对应 `62198e57526f88fe7cd464190641beb3f5e57c8d`。产品未因本次夹具修正重编译。

PowerShell 7.6.5、exec `login=false`、子脚本 `-NoProfile`，使用原树 `tests/test_rat_trapdoor.ps1 -SourceDirectory <原树>/src`。先单独执行正例，成功后才执行五负控；每次 fresh TEMP 直子目录。完整命令、时刻、退出码及原日志目录见 [r2-execution.json](r2-execution.json)。

| Run | 脚本 / 测试退出码 | 检查行数 | 原结果 |
|---|---|---:|---|
| positive / none | 0 / 0 | 169 | [r2-positive-result.json](r2-positive-result.json) |
| dirty-not-cleared | 0 / 1 | 2 | [r2-dirty-not-cleared-result.json](r2-dirty-not-cleared-result.json) |
| drop-client-dig | 0 / 1 | 8 | [r2-drop-client-dig-result.json](r2-drop-client-dig-result.json) |
| skip-client-open | 0 / 1 | 112 | [r2-skip-client-open-result.json](r2-skip-client-open-result.json) |
| local-cluster-origin | 0 / 1 | 114 | [r2-local-cluster-origin-result.json](r2-local-cluster-origin-result.json) |
| replayed-explosion-reported | 0 / 1 | 23 | [r2-replayed-explosion-reported-result.json](r2-replayed-explosion-reported-result.json) |

五负控均 `EXPECTED_BUSINESS_REJECTION`、`expectedFailureMatched=true`。分别检出 idle dirty 未清、客机挖掘未上报、权威开门未执行原生三房创建、客机本地宽度取代主机房间原点、主机爆炸回放被再次上报。负控测试退出 1 是预期拒绝，不是非预期失败。

## 已执行范围

运行时提取完整 `ResourcefulRatMinesHiddenTrapdoor` 的 13 个指定方法、`Dungeon.AddRuntimeRoomCluster/ConnectClusteredRuntimeRooms` 和 `InteractableLock.Interact`；Roslyn 编译原始 ref-local 语法，真实 Harmony installer 安装产品 hooks。完整方法清单及边界保留在原 result.json。

局部覆盖原生挖掘、客机挖掘/goop/异房 blank、渐显/锁/Open、三房原点/出口/坑洞、NORMAL 与个人咬痕钥匙、重复/乱序/迟到与遮罩上传；爆炸来源采用实际 capture/current/iterator 工厂及 ScopedNativeIterator，但 yielding 回调为端点，完整 Exploder/Rocket 不执行。

网络是显式传包：没有执行共享 ingress、Environment 队列/ledger、ACK/retry、world envelope、DoorLock 网络消费或 Steam。UI/GPU、房间内容填充、灯光/facewall/pathfinder、动画和协程等待为端点，等待手动推进，不代表像素或时序通过。**这是局部机制结果，不是集成共享接线或全链验收。** 未运行 Unity/游戏，未用 WINDOW。

六个 run 均由 runner 清理自有 exe/依赖，`SCRATCH_REMOVED_LOGS_RETAINED`；独立只读确认无 `.exe/.dll/.cs` 残留。仅归档六份原结果、精简执行记录及本说明，原日志保留 TEMP。没有重试旧 policy 清理拒绝。
