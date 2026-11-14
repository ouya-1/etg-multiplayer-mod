# 武器特殊弹幕审计

2026-11-15，起点 `56237532`（284源码，wire255/compat284）。用户本次目标是通读项目，排查并修复武器特殊弹幕同步的错误、不一致、低效和废弃路径。本专题是持续审计台账，四项修复不代表全量审计结束。不做实机、部署或发行；未用WINDOW，无N/T采样。

本批[PR #998](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/998)已合入main并按用户口径关四票：#667为2/4（+2，R1/R2未验），#987/#988/#990各3/3（+3，仅限定源码/离线）。最终组合含并行NPC变更，已另做完整编译通过；父#23/#373仍开放，全量Goal继续。

## 本轮修复范围

| Issue | 已确认根因 | 修复范围 | 验证状态 |
|---|---|---|---|
| [#667](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/667) | 328 Charge Shot的0x77裸精灵没有AfterImage消费者，原生依赖Projectile.OnDestruction的清理也不会执行 | 从实际prefab读取残影配置，按远端精灵姿态生成、衰减，统一退休停止生产并释放剩余影/材质 | 源审、离线35/0及六旧/两新变异成立；S1/S2有证，R1/R2仍未验 |
| [#987](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/987) | 网格24帧预算耗尽仍遍历整表，尾部饿死；变化签名遗漏RGBA并与编码精度不同 | 轮询兼顾帧/字节预算与无效项，变化识别对齐实际编码，保#849周期刷新 | 独核通过；12场景2076/0，修前60失败；清理BLOCKED保留 |
| [#988](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/988) | 终态按无用源采样时间分包挤占12包预算；广播到每个收件人都会扣共享预热 | 终态在原owner/目标域合批；模型记账每个已发送源版本一次 | 独核通过；production136/0、model16/0，修前7目标失败 |
| [#990](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/990) | 前面候选的同帧/同图集弱匹配遮住后面的真实模板名称 | 名称→同帧→图集分级搜索，每级先源枪后全库；单模块扫描不再创建临时List | 独核通过；11/0，修前7目标失败 |

`tools/inspect_weapon_projectile_resources.py`只读取安装资源中的默认/rawVolley普通与蓄力绑定，不包含final/alternate或运行时协同。328大弹的AfterImage为0.05秒间隔、0.2秒寿命、0.05最小位移、浅绿RGBA、targetHeight=-2；390高低档弹名称不同但均为sprite241/collection2926577187181167723。高档另带InstantProjectileEffectModifier。相同帧不证明本体像素不同，#990证明模板身份选择错误。反编译文件与资源不入Git。

全DB只读扫描得到379把Gun、755条模块/变体绑定（重复资源可多次出现，非验收分母）。BlackHoleDoer对应169；CerebralBoreProjectile对应362/393/624/717；Helix对应230/274/612/708；InputGuided对应372/477/744；SpawnProjModifier同时启用complex与瞄敌字段对应198。InstantlyDamageAll对应481/618；本次范围未找到InstantDamageOneEnemy，不能将类存在直接说成可用原版枪触发。未扫描分支仍按范围声明保留。

## 阅读覆盖及边界

| 链路 | 已读/核对 | 本轮边界 |
|---|---|---|
| 0x77捕获与身体 | PlayerShots的捕获、描述、编码/解码、绘制、结束及模型资格；原Projectile/ProjectileModule/Gun相关发射段 | 继续检查final/alternate、动态协同、派生弹和模板缓存；用户既定“超距”射程设计保留 |
| 生产/租约/路由 | PlayerShotProduction、PlayerShotLease全文；World/Mod/TransportPolicy对应封装、准入、分发和调度 | 旧弹的目标列表在新连接/重连后是否补建仍需独立验证；不以单Peer recoveryRequired恢复测试代替 |
| 0x79网格及持续枪表现 | PlayerMeshes、GunPresentation、GunChildPresentation全文；原TrailController、BasicBeamController、tk2dTiledSprite对应段 | #987限定发送语义；真实材质、光束效果、动态顶点数及并发压力不冒实机通过 |
| 武器脚注与VFX | Weapons的phase、描述符、charge、LifeOrb、开火/装填及调用关系 | 长文件其余段与跨事件关系尚未全部核完，不能标整文件已审 |
| 原生组件玩法 | Combat、ActiveEffects、Companions相关流程；CerebralBore/BlackHole/Helix/InputGuided/InstantDamageOneEnemy/SpawnProjModifier原生逻辑 | 以下候选需资源绑定、跨钩子反驳与实际方法离线复现 |
| 敌弹/火箭共用设施 | ProjectileDescriptor及Wire、ProjectileTemplateKey/Cache、ProjectilePooling/Presentation、Rockets/RocketSync八文件全文；Projectiles对应模板解析、创建、禁用恢复和两类退休分支 | 0x30/反射/陷阱的全部生命周期尚未通读；不将武器票修复扩大为所有敌弹已验 |

CodeGraph先查询安装目录现有索引，再以本工作树源码确认；该工作树无独立索引。游戏父目录AGENTS在当前安装位置不存在，采用用户提供规约与仓库AGENTS、PowerShell7禁profile。开场已fetch并分页读取开放票/里程碑，#373/#374/#667/#849正文与相关评论参与去重。

## 后续候选与待反驳点

这些是尚未交付的审计线索，不新增只有发现而没有修复PR的功能票，不把旧票缺证改成失败：

- 特殊选敌：CerebralBore、InstantDamageOneEnemy和SpawnProjModifier自动瞄敌分支读取原生房间敌人集合；复制体注册/AI禁用与Predator既有专项适配需逐条对照，保原目标标记及随机规则。
- 黑洞：原`BlackHoleDoer`跳过disabled AIActor；持续伤害的空来源和主机吸力执行是否有等效消费者需闭合，不能只放宽复制体AI检查。
- 钻头爆炸与控制：直接伤害、`Exploder`的`#EXPLOSION`来源、附着眩晕/打断分属不同出口；正常命中请求只传伤害，击退方向/力度缺口也需独立复现。原生资源及合法触发还未全部查清。
- 玩家派生/同伴子弹的普通Owner继承已找到原生路径，不报“全部子弹丢Owner”。黑洞吞弹/Outer Limits、死亡召唤、完整反射链和所有特殊材质仍未覆盖。
- 旧#672为敌人Astral销毁音，仍未实现；不混入玩家328残影或用另一pop声音代替。
- **下一批优先核目录ID**：World.CatalogIdFor按发现顺序分配，客机安装前排序，目录指纹又自行排序。逆序发现两个GUID可保持指纹一致却将terminal的ID映到另一个资源；需实际Build/Install/terminal消费者的同链负控，不能只比较排序函数。
- 原生弹丸先死亡分支：OnNetworkProjectileDestroyed删除身份后原生Despawn，可能绕过正常网络退休的表现注销及组件恢复；重借BeginDisabledComponentTracking清旧列表会丢恢复依据。下一批核真实回调→回池→重借，而非重复正常remove测试。
- 爆炸接触语义：ProjectilePresentation的弹体中心/零旋转法线与原生“刚体接触点+零法线、墙碰撞中心+墙法线”不同，碎屑又另取碰撞法线。需三分支实际消费者测试；不改写#664/#654的有限源码结论。
- 冗余候选：RocketSync空集合每帧构造List；SpawnManager非池Despawn已Destroy而调用方再次Destroy。kind3资源键当前空GUID也是接线疑点，但尚无不同owner同tuple对应不同prefab的实证。分别确认消费者与异常分支后再改，不做无依据的架构替换。

## 证据口径

实现、命令执行及静态核验分开。[本轮证据与失败/清理边界](evidence-weapon-special-20261115/verification.md)：融合488源/63资源/18引用完整编译0错误、102警告；离线夹具只替代Unity/资源/时钟/SDK边界，测试实际产品方法。修前负控必须实际运行失败，编译失败不算捕获产品错误。首轮工具/夹具失败原样保留，修正后另跑；#987拒绝目录未绕过删除。正式安装271保留。

#990独立静态核验已确认强度优先、charge顺序、池编号和beam排除保持原合同；同图集无名称的冷解析可能比以前多扫全库，不能将去掉临时List描述为FPS改善。现有模板缓存仍按枪ID/完整实例名/图集名，动态模块同键变更和缓存长期规模未解决。
