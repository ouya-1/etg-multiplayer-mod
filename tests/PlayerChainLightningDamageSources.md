# 链闪电直接敌人伤害来源

refs #1124 / PR1125 / 父#373。真基线 `36ddf42414772697a263e51bb8e67c4a8b3835b0`；产品4d794537/59b9a682已独核接受，整合f3149c2e/456fd336，已保相机/Ox主线。新增EnemyHit的0x08语义使候选compat308/plugin0.308.0，wire255/32B包长保持。本文件记录源码边界；本票尚未执行编译或行为测试，不把静审当测试通过。

先用现有 CodeGraph 定位，再只读核对本分支源码和实际程序集 IL。CodeGraph 使用主工作树旧索引，其 Combat 尚未体现 #1104，不能代替指定基线。原生绝对输入为 `C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/EtG_Data/Managed/Assembly-CSharp.dll`，使用同游戏目录 `BepInEx/core/Mono.Cecil.dll` 读取；对应源码是该游戏目录 `multiplayer_mod/decompiled/ChainLightningModifier.cs`、`HealthHaver.cs`、`AIActor.cs`，未复制入仓库，也未执行原生方法。29/330 资源归属沿用用户提供的独核结论，未重新抽取资源。AIActor.Awake 注册 AllEnemies、OnDestroy 移除；不另建选敌列表。

原生 `ChainLightningModifier.ApplyLinearDamage` 的敌人调用点是 `IL_00bf`，玩家调用点是 `IL_01ba`。两者签名相同，因此 transpiler 只在 `DamagesPlayers` 字段读取之前替换敌人分支的 `HasBeenEngaged` getter 和 `HealthHaver.ApplyDamage`，不会误改玩家分支。原生线段相交、`m_damagedEnemies`、冷却协程和 `result` 返回值保持不变。

新 getter 仅在客户端、已开始会话、实际 `modifier.projectile` 的 owner 是本端 `PrimaryPlayer` 时，从敌人根节点向上读取既有 `NetworkEnemyReplica.engaged`；其他 host、offline、foreign、无 plugin、无会话或无 marker 情况回到原生 `AIActor.HasBeenEngaged`。伤害入口以同一实际 modifier/projectile 条件决定是否进入现有 `BeforeEnemyDamage`，否则直接调用原生 `ApplyDamage`。

`BeforeEnemyDamage` 在原爆炸 bool 参数位置使用唯一的 `byte nativePlayerDamageFlags`，其后仍为 `ref object observation`：普通命中为 `0x00`，爆炸为 `0x04`，链闪电为 `0x08`。没有可选参数、bool 归一或兼容 overload。32B `MsgEnemyHit` 的 `packet[6]` 保留 `0x01`/`0x02` 的原有含义。客户端队列、主机 inline/deferred 队列、ACK、去重、cooldown 和原有准入继续使用同一入口；`0x04` 与 `0x08` 都使用 `engaged` 准入，不补 Boss 倍率。主机来源分别保持 `#EXPLOSION` 与 `Chain Lightning`，普通来源保持 `etgm-player-<slot>`。

原生 `HealthHaver.ApplyDamageDirectional` 先检查无敌等准入，再应用 damage type modifier、`AllDamageMultiplier` 和 Boss 来源倍率，后续 ModifyDamage/cap 仍由游戏执行。Boss 来源倍率只匹配 `primaryplayer`/`secondaryplayer`；`Chain Lightning` 与原爆炸来源不匹配，因此客机均不预乘 `DamageToBosses`，主机保留相应原生来源。普通命中的既有倍率行为不变。

本轮核对的三个 BeforeEnemyDamage 调用为 NetworkDamagePrefix（显式 0）、ApplyPlayerExplosionDamage（EnemyHitNativePlayerExplosion）、ApplyPlayerChainLightningDamage（EnemyHitNativePlayerChainLightning）。爆炸产品文件仅调整这一处 caller，三者原有语义保持。现有 pending 请求仍经 WrapWorldPacket、原 epoch/floor、重试/过期、gunId、ACK 消费；deferred 原样保存 packet flags 并在落地时重查 engaged。没有另增队列、期限或去重机制。原生 result 和 cooldown 反映原生相交路径，不表示主机已确认扣血；后续 ACK 为零时也不改写原生结果。

最小后续验证建议：实际 Harmony 安装后核对仅敌人两个调用点替换及原栈/labels，玩家 ApplyDamage 保留；用原生相交和 cooldown 驱动本端 replica.engaged 的 true/false 与 host/offline/foreign 对照；通过实际 32B 发送、inline/deferred、重复请求及 ACK 路径核对 0x08 的来源/伤害/Boss 不加倍；回归普通命中与 0x04 爆炸。现有 `test_player_explosion_damage_temp.ps1` 仅抽取 Combat 成员并包含爆炸产品，后续 executor 需纳入新链电常量依赖（或完整新文件及相应原生类型），由 fixture 自身 runner 适配真基线签名，不为旧夹具在产品保留双参数；不能将缺依赖编译错误当产品负控。本轮不修改或运行该夹具，不做实机，不使用 WINDOW；无运行生成物或清理对象。

范围只覆盖这条直接敌人伤害路径，不覆盖全链 projectile 同步、VFX、mesh、粒子、slow、音频、像素、连接选择或完整链生命周期；没有新增 ThreadStatic、iterator、context、TTL、任意 source 白名单或额外消息。
