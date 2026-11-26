# 黑洞后处理与玩法边界

2026-11-26，第十七轮基线`175326b6`，PR1695已合`66b411fb`，补基础物理和实际可达的行星吞噬爆发，保PR1688后处理。独立439/0、九有效负控、主机伤害33/0、组合637源0错48警；源码已合入、实机未验，不改原判据、不重跑r5三轴。#47原0/8（本轮+0）行政关，父#373仍0/22（本轮+0）开放。未用WINDOW，N/T不适用。

## 第十七轮已合源码

compat374，0x2E扩68B：视觉参数保留，新增真实specRigidbody.UnitCenter、radius/m_radiusSquared、两种gravity、damageRadius/DPS、源LateUpdate入口是否实际执行Core分支及destroysBullets/OuterLimits。物理中心不从精灵位置推导；实际m_radiusSquared不由radius重算，保留原Hell修改顺序。

远端执行体为禁用的裸BlackHoleDoer，不启动原生Start/LateUpdate、不克隆Prefab/刚体。Harmony仅替换三个原生方法中的自身中心读取，调用真实AdjustRigidbodyVelocity/GetFrameAcceleration/AdjustDebrisVelocity。主机处理真实敌人和敌弹，各客机保留本地拥有弹体；源客机不再改变网络敌人/敌弹副本。伤害归属沿applyingEffectAttributionSlot作用域，源与远端实例均恢复嵌套上下文。

原生m_planetsEaten>2分支并不要求OuterLimits协同开启，destroysBullets也能触发。只读三包发现9种行星Prefab携带BecomeOrbitProjectileModifier；4个Unity默认资源脚本引用未解析，未据此声称全资源覆盖。候选保留各端真实吞噬计数，以0x2F的28B累计报告转交源拥有者，重发当前计数处理UDP丢包；按报告端binding累计去重。源用自己的VFX/原生OuterLimitsProcessEnemy统一触发爆发与销毁，普通终点结束各端执行体，不让远端执行体独立爆发后重建。源端为客机时沿现役命中请求/ACK队列发送新增Nova子类型0x38；主机即时和排队都保留原IsNormalEnemy/health/!IsGone条件，不误加HasBeenEngaged。门户/实际像素与严格双端时序仍未验。

## 资源和根因

被动读取当前PickupObjectDatabase：枪169第一个charge项为null，后续真实Projectile为BlackHoleProjectile。根含Projectile/PierceProjModifier/BlackHoleDoer/FireSubBeamSynergyProcessor，不带根tk2dSprite；不能凭根组件断言没有子精灵。奇点155的objectToSpawn为BlackHole，根带tk2dSprite/Animator与BlackHoleDoer。已有玩家mesh仅枚举tk2d组件，两个路径都不复制额外Pixelator pass。

| 真配置 | 枪169 | 奇点155 |
|---|---:|---:|
| distortStrength | -1 | -0.25 |
| distortTimeScale | 0.517 | 0.517 |
| distortRadiusFactor | 0.6 | 0.9 |
| radius / damageRadius | 21 / 1 | 18 / 1 |
| gravitationalForce / Actors | 600 / 900 | 1000 / 350 |
| damageToEnemiesPerSecond | 35 | 30 |
| coreDuration | 10000，另有9秒Projectile退场 | 8 |

原Start注册Brave/Internal/DistortionRadius，LateUpdate更新本地相机UV，Outro_Fade修改私有材质当前_Strength，OnDestroy注销。生产者在真实LateUpdate后读取该材质；表现消费者只生成Material，渲染前按自己的Camera换算源世界中心；不复制源屏幕UV、不照默认字段推淡出。新增物理执行体与该材质分开生命周期管理。

## 协议和生命周期

本轮compat374、wire255；0x2E状态68B/不可靠State，0x2F终点16B或累计报告28B/可靠Event。帧带slot、instance、sequence，活跃帧带视觉和物理字段；计数报告另带源slot/binding/累计数。负材质强度合法，入站边界一次检查精确长度/版本/数值；内部消费已验证帧。已合PR1688的compat373原36B状态通过握手版本隔离，不当新协议接收。

每源实例独立采样、按现役ProjectileSnapshotInterval节流；对象失活或销毁发终点。接收端终点保留到楼层/会话清理，较旧状态不复活。玩家pose的floor迟到只暂时清画面，不删除当前楼层信封已接收的序号和终点。普通UDP不保证可靠Event重传，因此沿现役可视状态的0.75秒租期移除失联pass，后续新状态可恢复活跃实例。身份换绑、离队、换层、恢复屏障清理独立材质，不触原生本地pass。玩家死亡后仍存活的真实黑洞继续采集，不能用玩家Vitals提前截断。

独立核过枪169实际生成路径：Gun.ShootSingleProjectile以ignoresPools=true调用SpawnManager，真实实例销毁进入BlackHoleDoer.OnDestroy；不能从Prefab的PreventPooling字段推定该枪复借。池失活模型检查只证明产品轮询分支，不充当原生池路径验收。

真实相机、后处理像素、网络延迟/同Tick帧差与协同门户未验；时间敏感条款没有改成窗口配对。

## 第十六轮发现（本轮源码已修，实机未验）

- 客机enemy replica的AIActor被禁用：Mod创建副本的行为停机路径；BlackHoleDoer.AdjustRigidbodyVelocity遇!actor.enabled返回，持续伤害/拉扯不会触发。该伤害用String.Empty，通用BeforeEnemyDamage也不会按玩家来源上行。普通Projectile接触伤害仍有primaryplayer来源，不能扩大为所有枪伤失效。
- 客机吞敌弹直接DieInAir，不经Vitals玩家接触集合，现役OnProjectileDestroyed只有接触集合命中才发上行；主机原弹及其他客机仍在。局部速度/collidesWithPlayer修改被主机后续快照覆盖。主机自产黑洞正常被ReadHostProjectile与主机终点通道传播，不能混同。
- item155不属于现役ActiveProfileSummon的AIActor实体形态，不能据通用召唤profile推定主机重建。

Kant在第十六轮用源码和已安装Assembly-CSharp只读IL独立确认；当时仅修后处理。本轮对应玩法已交付源码和离线验证，不将源码发现登记为新实机FAIL，也不以展示恢复代替玩法修复。

## 旧证据保留

#47评论5745在源78405f7a接受条件1/2/6/8，3/5缺证；r5只有角色A发射、A核玩法、B核复制ID。本次客机发起缺口不改旧接受/失败。PR1688已合`503b87b3`；本轮重开原票并交付PR1695后再次按“源码已合入、实机未验”行政关闭，原0/8保，父#373仍开。

离线结果、负控、构建与清理见[本轮验证](evidence-project-review-20261125/verification.md)。
