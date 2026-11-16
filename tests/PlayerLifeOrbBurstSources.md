# LifeOrb 放魂玩法闭环来源

refs #373。固定产品基线 `f34f914b62b7664b842bc962da21bbe074cf1219`，来自 `fix/chain-lightning-damage-integration-20261115`；独立分支 `fix/lifeorb-burst-20261116`，worktree `C:/Users/admin/AppData/Local/Temp/etgm-lifeorb-burst-20261116`。本轮只实现产品和本说明，未编译、未测试、未调用 API；版本/兼容号由主线稍后顺延，当前不代表可发布候选。未用 WINDOW，无 N/T。

## 原生来源与保留的调用

先用既有 CodeGraph 定位 LifeOrb、HealthHaver、OnDidDamage、pending/ACK，再以指定 Git 产品和本机原生源码核对。索引来自游戏工作树，不代替当前分支源码。原生输入目录为 `C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled`；只读源码，未重扫资源或复制反编译代码入仓库。

| 文件与入口 | 核对事实 |
|---|---|
| `LifeOrbGunModifier.cs:32` Awake | 真实 Gun.OnReloadPressed 订阅 HandleReloadPressed；reloadSomething 不参与储魂释放判定 |
| `LifeOrbGunModifier.cs:39` HandleReloadPressed | 有魂时原枪口 VFX → burst=true → owner.CurrentRoom.ApplyActionToNearbyEnemies(owner.transform.position.XY(),100f,ProcessEnemy) → burst=false → ClearSoul(false) |
| `Dungeonator/RoomHandler.cs:4065` ApplyActionToNearbyEnemies | 私有 activeEnemies 遍历，CenterPosition 到传入位置的平方距离严格小于 radius²，负 radius 不限距，传 callback 的是实际线性距离 |
| `LifeOrbGunModifier.cs:74` ProcessEnemy | actor 存在、IsNormalEnemy、healthHaver 存在、!IsGone；伤害是 storedSoulDamage×damageFraction、方向 zero、来源 m_lastOwner.ActorName，owner 缺失时来源 projectile；随后保原敌人 VFX |
| `PlayerController.cs:1329` / `Projectile.cs:350` | 正常本端 ActorName 为 Player ID 0；玩家 Projectile.OwnerName 为 primaryplayer/secondaryplayer，两种来源不能混同 |
| `HealthHaver.cs:633` / `:735` | Boss 来源倍率只匹配 primaryplayer/secondaryplayer；Player ID 0 也能同步调用 PrimaryPlayer.OnDidDamage，但不乘该倍率 |
| `PlayerController.cs:3707` / `LifeOrbGunModifier.cs:108` | OnDidDamage 同步调用 OnDealtDamageContext；LifeOrb 在 CurrentGun 不是本枪或 burst=true 时于累计前返回 |

客户端普通伤害由 Combat 截断并排队，延后 ACK 时原 burst 已复位、ClearSoul 已结束；因此只补 room 选敌会让放魂非致死 ACK 污染累计、致死 ACK 再储魂。ClearSoul 只清 storedSoulDamage 和相关表现，不清 lastTarget/累计字段。本实现以实际伤害来源随请求存活，不延长原 burst 状态。

## 本轮产品接线

`src/EtgMultiplayerPlayerLifeOrbBurst.cs` 的 installer 只 patch 真实 `HandleReloadPressed` 和 `ProcessEnemy`。一个 transpiler 按已安装的原方法选择替换点：前者仅替唯一房间 ApplyAction 调用并追加原参数 owner；后者仅替 HealthHaver.ApplyDamage 调用，并通过真实 `this.m_lastOwner` 追加来源。ProcessEnemy 的有 owner 和缺 owner 两处调用都保留各自原参数。替换前将 labels/blocks 放在追加参数的首条指令上，保留入口栈；不伪造 Projectile、不改原方法分支、伤害计算或 VFX/ClearSoul 顺序。

选敌适配器只处理已开局本端客机 owner；其他情况执行原 room 方法。候选来自现有 enemyStates 的当前 floor、存在且带 NetworkEnemyReplica 的 actor；用 actor.CenterPosition 的 dungeon cell 判断实际所属 room，复用现有副本选敌口径。距离原点仍是原调用传入的 **owner.transform.position.XY()**，不会改成 owner.CenterPosition。保原 radius（正常 100）、严格边界和 callback 实距；原 ProcessEnemy 继续执行正常敌人/Gone/health 判据，不额外套 engaged、碰撞、Boss 排除或 harmless 排除。

真实本端 ProcessEnemy 的伤害适配器把 `EnemyHitNativePlayerLifeOrbBurst=0x10` 传入既有唯一 byte BeforeEnemyDamage→QueueEnemyHit。无本端 owner 的路径回到原 HealthHaver 调用，原 host/offline 的同步回调与 burst 抑制继续成立。flags 非零沿既有 BeforeEnemyDamage 分支保持原数值，不在客机预乘 Boss 倍率。

Combat 仅在 inline/deferred 解析新增位，并在共同实体/楼层/health/未死亡检查后，对放魂使用 `IsNormalEnemy && !IsGone`。这条分支不要求 engaged、specRigidbody、enabled 或 CollideWithOthers。实际原调用 collider=null，继续编码 ushort.MaxValue。延后落地重新检查当前状态；来源沿既有普通远端分支保持 `etgm-player-<slot>`，不把 Player ID 0 在主机重放成主机玩家的 OnDidDamage。伤害、归属统计、原生 caps/无敌副作用、去重和 ACK 使用既有链。

`PendingEnemyHit.packet` 保存 **WrapWorldPacket 后的重试包**，不是裸 32B 命中包。EnvelopeCodec.Write 把原命中包完整复制到 `WireProtocol.EnvelopeSize`（当前 36）之后；因此原 hit[6] 在 `pending.packet[WorldEnvelopeSize+6]`，索引 6 本身是信封 floor 字节。ACK prefix 只做一次 TryGetValue，在真实 pending 存在时读该原命中 flags；含 0x10 则跳过 ConfirmLifeOrbHit，并继续返回 true，让原 dispatcher 删除 pending。无需重新解码本机已构造的包、重复 flags 字段、另建队列/TTL 或按 ACK 时刻猜测 burst。

请求内部长度仍 32B，ACK 布局不变；pending 原 epoch/floor/gunId/期限、重试及移除路径不改。普通、爆炸 0x04、链电 0x08 保原准入和来源；新位的兼容版本待主线顺延。#1038 的 ClearSoul release hook 和视听队列不变；切枪归属没有扩展，ConfirmLifeOrbHit/原 HandlePlayerDealtDamage 的 CurrentGun 规则保留。pending.gunId 只是提交时持枪 ID，该既有缺口独立处理。

## 后续夹具与未验边界

后续独立夹具应从实际 installer 驱动原 HandleReloadPressed/ProcessEnemy/HealthHaver 回调顺序，覆盖私有 room 列表空而当前房间有 replica、原点不同于 owner.CenterPosition、100 严格边界与实际 callback 距离、错误楼层/房间、host/offline/foreign，以及无魂/重复按键和原清魂顺序。

命中链须覆盖 0x10 原数值（含 Boss stat 不为 1）、inline/deferred、不 engaged/无 body/禁碰撞仍按放魂原判据准入、IsGone/非正常敌人拒绝、落地重查、ACK 非致死/致死/零伤害/重复确认。ACK 夹具必须使用真实封包或同布局 36B 信封，不能用旧 WrapWorldPacket 恒等 stub 的裸包误测 pending flags；核 ACK 跳过储魂但 dispatcher 真正移除 pending，随后普通命中仍能储魂。普通/0x04/0x08 和原 release hook 单列回归，不以统计行数代玩法验收。

## 夹具结果（2026-11-16）

`tests/test_lifeorb_burst_temp.ps1` 用 Roslyn 从当前 `src/` 逐字抽取产品成员，编译真实 `LifeOrbGunModifier` 反编译成员，并由真实 `InstallPlayerLifeOrbBurstHooks` 安装 Harmony transpiler。Current 产 23 case / 23 PASS / 0 error；基线 `f34f914b` 产 23 case / 22 精确失败 + 1 expected PASS / 0 error，脚本判 `EXPECTED_PRODUCT_GAP`。未用 WINDOW，无 N/T。

覆盖：私有 `activeEnemies` 为空而当前房间有副本、owner `transform.position` 原点与默认 `CenterPosition` 分离、100 严格边界/实际 callback 距离/负半径、父链副本识别、错误房间/楼层/非副本排除、无魂不 spawn burst VFX、native `ProcessEnemy` 正常/Gone/无 health 判据、0x10 单字节 flags、Boss 不预乘、inline/deferred ACK 抑制储魂、普通 ACK 真实 Confirm 交付、重复/零伤害 ACK、随后普通与致命普通命中仍可储魂、真实 installer 两处 transpiler。

边界照实：Current 的 `FixtureDispatchAck` 调用真实 `HandleEnemyHitAck`；基线没有该成员，现有 `#if` 分支仅用于基线一行删除，不能当 Current dispatcher 证据。`WrapWorldPacket`/`BuildPacket` 是边界模型，未执行真实会话闸门、EnvelopeCodec 全字段校验、Unity、Harmony 原生时序、Steam/LAN、四端、像素/VFX、原生 caps/无敌/死亡副作用与完整切枪生命周期。夹具不计产品像素或实机验收。
