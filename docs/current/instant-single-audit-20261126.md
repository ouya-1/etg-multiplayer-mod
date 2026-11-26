# 瞬时单目标攻击同步

2026-11-26，全项目审查第十八轮，功能票[#44](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/44)，父票#373，实际PR1700已合`8701de74`。基线`c8323c85`；compat375/plugin0.375.0、wire255，独立专项核验已过。只做离线验证，不执行游戏/Unity/Wwise/Steam，不部署或发行。

## 已核资源与原生语义

- 三个共享资源包中379把枪、18815个MonoBehaviour的只读扫描，唯一标准启用入口是枪537 Grey Mauser的CriticalReplacementProjectile。枪761有同一指针但CanCriticalFire=false；未发现该类型的普通/充能/final/volley挂接。3个空脚本与1个内置skin引用未解析，不能据此声称全游戏资源无遗漏。
- Critical_Pistol_Critical_Projectile只有Transform、SpeculativeRigidbody及InstantDamageOneEnemyProjectile，无根tk2d精灵。真实伤害100、力150；white=true、sticky=true/0.6秒，camera=false、ambient=false且空引用。伤害VFX为VFX_Explosion_Firework；同一资源还在撞墙和命中池，不能把一次攻击约定成一个烟花。
- 只读核对Firework完整层级为单一根，组件仅Transform、MeshFilter、MeshRenderer、tk2dSprite、tk2dSpriteAnimator、SpriteAnimatorKiller，没有子层级或伤害/爆炸组件；远端实例化此资源不会因此另触发一套原生伤害行为。
- 安装程序集IL与反编译方法一致：Move查所在房间，按IsNormalEnemy、health及isActiveAndEnabled过滤，从源玩家unadjustedAimPoint找最近目标；同距保列表先遇者。ProcessEnemy只调用一次，然后DieInAir。同一帧没有普通根精灵快照可替代这些效果。
- 原始ProcessEnemy直接使用ModifiedDamage/baseData.damage、零伤害方向、OwnerName，没有普通弹丸Boss倍率。随后LastVelocity按目标中心减Owner中心，HandleKnockback传killedTarget=true。原生固定方向优先、死亡倍率默认5；s_delayPlayerDamage时不执行此次击退。原生HealthHaver仍决定无敌、死亡、伤害上限等结果。

## 修复范围

在原版Move/ProcessEnemy调用点适配房间候选和网络副本活动性，仍执行原生最近瞄点选择；只把副本AIActor禁用与GameObject真实不活跃区分开，不重启副本AI。客机将实际伤害和击退上送，主机即时/排队路径均处理。命中子类型0x3C使用36字节，保留零伤害、零伤害方向、原生来源和目标条件；现有序号/ACK负责去重。

表现消息0x36走现有楼层/来源binding封套和可靠Event通道。在源Move范围记录实际发生的白闪、sticky、冻结调用以及匹配DamagedEnemyVFX的真实SpawnVFX返回对象；结束时采最终位置、旋转、缩放与精灵状态，接收端只回放表现。按实际DamagedEnemyVFX引用匹配启用的CriticalReplacementProjectile资源；原生PossibleSourceGun来自玩家CurrentGun，副枪不能直接用这个字段定位。没有根精灵也不调用普通枪模块描述器。清理接入楼层、会话、恢复和槽位退休。

资源输入通过`tests/InstantSingleResources.py --game <游戏根> --unitypy-path <UnityPy安装目录> --output <新TEMP JSON>`重新生成，Python使用`-I -B -X utf8`。入口只遍历三包PickupObjectDatabase中的critical替换绑定；本轮独立生成379枪/537启用/761禁用，不冒开场18815组件全扫描。夹具直接只读安装程序集核方法，不要求保留临时IL sidecar；不复制游戏资产或生成程序集进Git。

## 验证与保留边界

独立单目标伤害8/0与固定基线/5负控、表现85/0与12负控；实际Harmony原生方法CLR体与产品路由执行，Unity/Health/对象池/传输等终端为模型。五组相邻回归、Hello375与opcode通过，最终产品640源0错48警；各次组合构建、有效/无效负控与清理见[本轮验证](evidence-project-review-20261125/verification.md)。

原票8个原生/压力验收框保持0/8（本轮+0），父#373保持0/22（本轮+0）。旧5112 Motion19/20与VFX缺证、Performance无有效负载保留；5727因夹具身份不一致而作废的结果仍作废。实际合入后已按源码已合入、实机未验行政关闭#44，父票仍开放；不将关闭或离线断言当原生通过。未用WINDOW，N/T不适用；双端像素、真实伤害副作用、合法射速压力与实机时序均未验。

## 清理

构建与CLR scratch按入口清理，保留最小结果；两作者树和集成树已清，四工作者关闭。本轮首剑/刀4元数据与首Roll14文件、复跑Roll14文件删除被自动审批拒绝，已冻结保留。前轮pyc测试树、此前16文件/七根/14文件/八DLL等拒绝保，不重试或递归包含目录绕过。不触local、正式插件、资源、存档配置及.codegraph。
