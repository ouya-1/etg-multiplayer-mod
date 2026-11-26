# 黑洞后处理与玩法边界

2026-11-26，基线`94f00329`，关联#47及父#373。当前只修非协同基础后处理；不实机、不改原判据、不重跑r5三轴。当前进度：#47已勾0/8（本轮+0），#373已勾0/22（本轮+0）。未用WINDOW，N/T不适用。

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

原Start注册Brave/Internal/DistortionRadius，LateUpdate更新本地相机UV，Outro_Fade修改私有材质当前_Strength，OnDestroy注销。新生产者在真实LateUpdate后读取该材质；接收者只生成Material，渲染前按自己的Camera换算源世界中心；不复制源屏幕UV、不照默认字段推淡出。

## 协议和生命周期

compat373、wire255；0x2E状态36B/不可靠State，0x2F终点16B/可靠Event。帧带slot、instance、sequence，活跃帧带世界XY/当前三个材质float。负强度合法，入站边界一次检查精确长度/版本/数值；内部消费已验证帧。

每源实例独立采样、按现役ProjectileSnapshotInterval节流；对象失活或销毁发终点。接收端终点保留到楼层/会话清理，较旧状态不复活。玩家pose的floor迟到只暂时清画面，不删除当前楼层信封已接收的序号和终点。普通UDP不保证可靠Event重传，因此沿现役可视状态的0.75秒租期移除失联pass，后续新状态可恢复活跃实例。身份换绑、离队、换层、恢复屏障清理独立材质，不触原生本地pass。玩家死亡后仍存活的真实黑洞继续采集，不能用玩家Vitals提前截断。

独立核过枪169实际生成路径：Gun.ShootSingleProjectile以ignoresPools=true调用SpawnManager，真实实例销毁进入BlackHoleDoer.OnDestroy；不能从Prefab的PreventPooling字段推定该枪复借。池失活模型检查只证明产品轮询分支，不充当原生池路径验收。

真实相机、后处理像素、网络延迟/同Tick帧差与协同门户未验；时间敏感条款没有改成窗口配对。

## 独立玩法发现（未修）

- 客机enemy replica的AIActor被禁用：Mod创建副本的行为停机路径；BlackHoleDoer.AdjustRigidbodyVelocity遇!actor.enabled返回，持续伤害/拉扯不会触发。该伤害用String.Empty，通用BeforeEnemyDamage也不会按玩家来源上行。普通Projectile接触伤害仍有primaryplayer来源，不能扩大为所有枪伤失效。
- 客机吞敌弹直接DieInAir，不经Vitals玩家接触集合，现役OnProjectileDestroyed只有接触集合命中才发上行；主机原弹及其他客机仍在。局部速度/collidesWithPlayer修改被主机后续快照覆盖。主机自产黑洞正常被ReadHostProjectile与主机终点通道传播，不能混同。
- item155不属于现役ActiveProfileSummon的AIActor实体形态，不能据通用召唤profile推定主机重建。

Kant用源码和已安装Assembly-CSharp只读IL独立确认。本轮仅后处理候选，以上保留#47/#373待修；不登记为新实机FAIL，也不以展示恢复代替玩法修复。

## 旧证据保留

#47评论5745在源78405f7a接受条件1/2/6/8，3/5缺证；r5只有角色A发射、A核玩法、B核复制ID。本次客机发起缺口不改旧接受/失败。PR1688已合`503b87b3`，票面0/8保持，依现行规则行政关闭并注明“源码已合入、实机未验”，父#373仍开；后续玩法修复继续重开原票。

离线结果、负控、构建与清理见[本轮验证](evidence-project-review-20261125/verification.md)。
