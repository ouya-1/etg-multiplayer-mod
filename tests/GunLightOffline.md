# #219 枪灯源绑定离线夹具

在 PowerShell 7 `-NoProfile` 下执行：

```powershell
./tests/test_gun_light_offline.ps1 -ResourceFile <GunEffectResources.py输出的JSON>
```

`ResourceFile` 读取主线 `tests/GunEffectResources.py` 的 `lights`，使用真实十五个灯的强度、范围、RGBA、类型、阴影、渲染模式、cullingMask、bounceIntensity、spotAngle、位置、ObjectHeightController.heightOffGround 与 singleModule 充能档位。独立工作树还未整合共享锚点源码时，增加 `-AnchorSource <integration/src/EtgMultiplayerGunEffectAnchor.cs>`；整合后默认读取当前仓库的同名源码。

夹具提取当前游戏反编译源码的 `Gun.HandleChargeIntensity`、`EndChargeIntensity`、`ProjectileModule.GetChargeProjectile`、`ChargeProjectile.UsesLightIntensity` 和整个 `ObjectHeightController`，执行这些方法。充能属性表达式仅降为 C#5 getter，算法不改。产品的 `SampleGunLight → GunLightWire → ReceiveGunLight → TickGunLight → GunLightVisual` 与主线实际锚点 helper 一起编译执行。

覆盖 singleModule/空 Volley 的 2→5→8、原生结束回1、常亮5.28、444常亮3/range3、主副枪同ID不同实例、强度按快照间隔发送、灯状态显隐与隐藏枪renderer分离、最终枪锚点旋转、移动后按worldZ-worldY恢复深度、旧revision拒贴新枪与下一采样重述、descriptor晚到补建、双手独立、ghost替换、切枪/丢枪/slot/floor/session退休、终点丢包后heartbeat重述、从未亮灯不发送空包，以及来源转发与边界字段。

三个负控分别执行：

```powershell
./tests/test_gun_light_offline.ps1 -ResourceFile <JSON> -Mutation BaseIntensity
./tests/test_gun_light_offline.ps1 -ResourceFile <JSON> -Mutation NoDepth
./tests/test_gun_light_offline.ps1 -ResourceFile <JSON> -Mutation NoHeartbeat
```

负控只修改独占scratch中的产品源码，不向被测程序传变异名：分别把真实强度改为baseLightIntensity、删除深度残差恢复、停止absent heartbeat。仍运行同一套行为断言，要求被测程序失败并命中对应充能8、移动后深度或丢终点恢复断言。未命中修改目标、编译失败或程序异常不算有效负控。

输出为新建 `%TEMP%/etgm-r15-gun-light-*` 下的 result.json、compile.log、test.log；finally通过 `tests/steam-evidence/OfflineFixture.ps1` 核路径、所有权、重解析点与活跃消费者后清scratch，不使用哈希或旧local入口。

本夹具属于作者离线执行，不执行游戏、Unity、Wwise或Steam。Light、Transform、帧末调度、transport、DescriptorFor输入及最终remoteGunVisual对象是替身；实际helper在这些输入上执行，完整武器身份门仍需独立静核。资源字段是被动读取事实，非原生运行样本。未验证真实网络、像素、帧误差、主客轮换或全流程；未使用WINDOW。#219历史native失败与作废预跑全部保留，不因离线通过改写。
