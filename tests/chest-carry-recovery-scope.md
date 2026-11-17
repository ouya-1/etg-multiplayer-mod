# #1190 普通缓存恢复登记

产品基线 `e273d49f`，范围限普通缓存的两阶段恢复及已经持有缓存的领取接管。接管要求 LastOwner.activeItems 实际包含道具；`CreateRecoveryItem` 的新地面对象没有持有者，不登记，`MountRecoveryItem` 等待最终反序列化。`DeserializeRecoveryItem` 的 MidGameDeserialize postfix 接管最终新建的缓存引用，RecoveryState 无改动。网络领取通过 `ApplyPickupState(... inventory:true, acquired:true)` 接管原有数据，不再反序列化。正常原生续局仍由同一 postfix 接管。主机继续按引用判重，同内容的不同箱子都保留；客户端复用 HasLiveCarry 避免同引用重复宣告。

`test_chest_carry_recovery.ps1` 使用真实 Harmony，原样抽取原生 ChestTeleporterItem.MidGameDeserialize 和 CachedChestData.Serialize/Deserialize；真实产品 Create/Apply/Mount/Deserialize、RegisterHostLocalCarry、AnnounceChestCarry、SpawnCarriedChest、ProcessHostCarry 串联。包含主机单箱/同内容双箱、客户端双箱、网络地面数据领取后接管、重复库存态、两件相同内容道具、原生持有者续局、落点失败、最终反序列化失败及离线/开关关闭原生放行。编写 worker 仅编译诊断，不执行测试；执行结果由命令负责人登记。

克隆、库存插入、协程、地形、SpawnChest 和传输为夹具边界；生成计数仅为 CLR 端口调用。完整 ApplyRecoveryInventory、Unity、Wwise、Steam、实机及网络接包未验，未用 WINDOW。

夹具真实调用产品 MountRecoveryItem：由 prepared.Pickup 的库存模型设置 LastOwner 并插入 activeItems，随后断言实际持有关系再调用最终 DeserializeRecoveryItem；不是直接给恢复对象补 LastOwner。普通缓存真实原生 PlayerItem.Pickup 完整方法未执行。原生 MidGameSaveData.InitializePlayerData 源码核查为先 GivePrefabToPlayer，再对 activeItems 中的对象调用 MidGameDeserialize，符合该接管条件。

原有投影仅补 ChestTeleporterItem 类型及 TakeOverChestCarry 空桩，个人奖励投影提取新 helper 并用已有模式记忆客户端引用。ChestSourceRetirementTests 的 PlayerController 显式补 activeItems 原生 API 桩，供 #1191 共用；runner 不动态替换 fixture。

独立静核发现共享 ChestSourceRetirementTests 构造只写 LastOwner，缺 activeItems 实际持有关系，已补 player.activeItems.Add(item)。NpcPersonalRewardTests 的 HeldCarrier 已调用 Pickup，原生 PlayerItem.Pickup 通过 GetEquippedWith 插入 activeItems，无需另补。相邻正控及真实基线需使用更新后的共享 fixture；本次不执行行为，专用恢复夹具未改。

编写者静态诊断：专用夹具当前版及 e273d49f 基线均可编译；产品 526 源编译 0 错误/103 警告。所有测试均未执行，进度不补勾。临时编译源码/二进制已清理，仅保留 TEMP 中编译日志和 result.json。

## 原生掉落的相邻边界

源码反驳核查：原生 `ChestTeleporterItem.m_chestos` 为私有字段且没有 SerializeField；ChestTeleporterItem 不重写 CopyStateFrom。原生 PlayerItem.Drop 克隆地面道具后调用 CopyStateFrom，PlayerItem 默认实现为空；因此普通缓存不会复制到该原生掉落克隆。现有 NpcPersonalChestCopyPostfix 只搬个人缓存，也不搬普通缓存。本票不改变此语义，不以手工给掉落克隆补数据冒充真实掉落成功。原持有者的已登记箱与掉落克隆的关系仍属相邻链路问题。

专用 ground-transfer 用例明确从网络序列化缓存交付开始，只证明地面数据应用后，实际挂载的接收者会登记且不重复，不证明原生 Drop 能携带普通缓存。

## 执行入口

在 PS7 `-NoProfile` 中执行，游戏目录与反编译目录只读，输出为新建的 TEMP 直系子目录。

```powershell
./tests/test_chest_carry_recovery.ps1 -GameDirectory '<游戏目录>' -DecompiledRoot '<反编译目录>'
./tests/test_chest_carry_recovery.ps1 -GameDirectory '<游戏目录>' -DecompiledRoot '<反编译目录>' -SourceRevision e273d49f -ExpectRegression
```

`-CompileOnly` 仅编译，不执行夹具；不能与 ExpectRegression 同用。编译失败或运行异常不算反例成功。无 Git/Gitea 写操作、游戏启动或正式部署。
