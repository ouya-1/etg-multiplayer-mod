# 第十一轮存心事务修复（#1678）

基线 `2a504029`，隔离分支 `review/r11-heart-20261126`。仅修改存心 partial、`EtgMultiplayerPickups.cs` 和专用离线夹具；共享 namespace、ready、恢复接线由主线集成。兼容代368由主线统一处理。

## 实际修复

- 原生 `CurrentHalfHeartsStored` setter前后只计本次真实差值；分配器扣1、空瓶扣2/1、非网络原生存入均在同一入口记账。原有网络 `HealthPickup.Interact` prefix仍抑制原生存入，镜像和Clear不另记账。
- 镜像扣除未确认取出；full与单槽都按本槽版本接纳，full不伪造ACK。5秒只记一次超时，保留同一事务继续重试；主机事务记忆覆盖整个楼层，避免8项环淘汰后重扣。
- 原生 `DelayedSpawnHalfHeart` 工厂捕获本次扣款号及当时epoch/floor。其MoveNext只替换真实 `LootEngine.SpawnItem` 调用；返回的实际产物进入 `ObserveLocalDrop`，并把来源与原租约交给 `LocalDrop`。后续空瓶扣款不能改写已捕获的吐心来源，旧层协程不在新层吐心。
- `GroundedLocalDrop` 为该真实来源保留原库存flags，以state.extra携带支付事务。客户端沿既有escrow、drop包、主机登记和ACK退休路径处理；主机未收到扣款时等待重试，重复来源只对应一个netId。主机本人的已支付吐心按本人掉落登记，避免当新世界奖励复制全员。
- 心drop不进入仅接受库存装备的恢复journal，不伪造owned或durable。namespace重置退休旧层心escrow；同层活进程重连保留pending，mySlot暂为0时不镜像主机槽、不记账。

## 必需共享接线

1. `ResetHeartStorageSession()`：离会或全新会话/epoch切换；旧namespace已失效，接收新namespace存心包之前调用。
2. `ResetHeartStorageFloor()`：真正换层namespace时调用；同层重连不调用。原生Clear只处理本地静态镜像，不能再清网络表。
3. `ResetHeartStorageSlot(byte slot)`：`ReleaseDepartedSeat`确认显式释放合法槽时调用；同身份断线保留。
4. `SendHeartStorageFull()`：`HandleFloorReady`准入后及恢复握手完成、对端可收当前楼层基线时发送。方法自身有功能开关门。
5. `private static bool IsHeartStorageDrop(PickupState state)`：主线在 `CaptureClientRecoveryJournal` 的pendingDrops枚举跳过该类型；`QuarantineInvalidEscrows` 同样先跳过，避免按非库存kind4删除并重显合法escrow。

## 离线验证与原失败

最终专用夹具：当前50项/0失败，原版36项/26个具名失败。两端运行的实际代码包括完整存心partial与Wire、提取的分配器Interact/延迟吐心、空瓶DoEffect、HealthPickup.Interact、WorldHeartStoragePrefix，以及实际Observe/Grounded/SendPendingDrop/host drop/ACK/spawn接收、PickupState编解码和组包读包方法。检查实际flags未伪造成owned，扣款迟到不被永久拒绝，ACK丢失重发不新增实体，同来源不同operation也不重复生成，普通未支付地面心仍被原规则拒绝。

命令：

```powershell
& tests/test_heart_storage_native_transaction.ps1 -SourceRoot <本工作树> -MainRoot <主仓> -OutputDirectory <新TEMP/etgm-heart-r11-*>
& <主仓>/tools/build_review_candidate.ps1 -SourceDirectory <本工作树>/src -OutputDirectory <新TEMP目录>
```

完整候选构建：601源、0错48警；最后产品构建结果为TEMP `etgm-heart-r11-build-20261126-c/result.json`。专用结果使用TEMP `etgm-heart-r11-20261126-g/result.json`，保留两版rawresult和编译/执行日志。

首轮a为夹具缺少基类spriteAnimator，编译失败且行为未执行；b为夹具未模拟原生Clear后的新层分配器Awake，31项中1项失败；另修正了同进程替身切换host/client时的Instance归属。原记录均保留。c的31/0只覆盖当时账务/本地原生方法体，不覆盖随后确认的客机吐心未登记缺口；d/e/f是扩域验证的中间结果，不能回写为原31/0已完整闭环。

## 边界

`HeartStorageAuthorityEnabled`及配置默认仍为false；这是禁用功能的源码修复，不称现役所有玩家触发。验证中的Unity对象、协程时钟、钩子分发、PickupState捕获、实体化、存储和网络递送是明确替身；没有运行游戏、Unity、Wwise、Steam，没有部署。真实Harmony补丁运行、Unity物理/拾取及真实网络仍未验，R1不能勾。

同层恢复仅指原进程存活且pending尚在。进程重启会丢失存心事务和心drop pending，本轮没有实现它们的持久恢复；不称完整重启恢复。共享namespace/ready/journal接线需主线独立核查与组合构建，本工作树不能冒称已执行其WIP。未用WINDOW，N/T不适用。

本轮测试输出均为独占新TEMP目录，核绝对路径、祖先/重解析点、合法owner（含Administrators）及进程消费者后清理生成源码副本与可执行文件。完整构建入口已清候选DLL和compile目录；保留最小结果与原失败日志，不统计回收量，不触local、此前拒绝路径或正式插件。
