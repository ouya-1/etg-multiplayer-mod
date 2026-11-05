# 当前项目状态

更新：2026-11-06。开场核Gitea、origin/main与本地差异。**全玩家可见同步**未完成。

## 检查点与发行

- 最新有限量具源 `4420746d`：#369只补默认关闭逐seq/实际应用边界，新Spectre窗两FAIL/max12保留，不是功能验收。#370此前`90adf1de`迟发同具归属及D3 2→2有限证据保留，可见归属仍未验；`c657728c`合法零号修复不回退。最新可下载测试版仍为 **v0.151.0 / 协议151**，产品tag `a6b41111`（PR410），双包/累计说明纠正`32bbe9e3`；本轮未发行、未替换正式插件。
- [下载与累计变化](RELEASE-v0.151.0.md)；[发行台账](RELEASES-LEDGER.md)。V47仅历史增量，非当前起点。
- 已有会话/角色、探索/战斗/交互、救援/重连/楼层检查点及HUD/结算；代码或局部实测不等于全量终验，不给统一完成百分比。
- 默认`LegacyP2P`，Sockets显式选择；主机恢复只承诺楼层续局。Boss身体快照不代附属特效/粒子/材质/镜头/换体/特殊路线。
- 普通个人装备约25%降档、60%同档、15%升档，边界合并、token/席位缓存；可重复/回退，用主机物品库/解锁状态，非各客机独立池。Master Round另行处理。
- 救援3秒/范围2.5，倒地重连不免费复活；经济为共享收入/个人支出，商店/钱包有本地边界。
- 幽灵S0/PR468、S2/PR471、S3/PR478、S1/PR484、S4/PR499均open未合并。**#501 S5/PR507**静态5/5，叠加S4补换层/重连/离线/全灭，[专题](issue501-ghost-lifecycle-20261106.md)。协议175，运行期unverified；不实机/存档，TEMP清理被拒不重试；dirty按文件判。

## 当前优先项

| Issue | 已合入与当前边界 | 下一步/按需证据 |
|---|---|---|
| [#369 子动画与挂点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/369) | **23/23 已收口（关闭）**。两轮原生双端窗（full 29具 / dense 11具），按产品自己的`(实体id,slot,seq)`三元组**严格同 seq**配对、不用时间窗口，客机侧读收到的记录帧号：合计 16,470 对，clip 名与 frame 差≤2 **全部达标、零超出**。v1 曾误把客机本地播放头当收到值而假报 4 处超差，已用同一条记录 `rxframe frame=0/aframe=3` 证伪并更正 | 原v7两FAIL/max12与新rootpose死后位移缺口原样保留，未被本次收口洗绿；[配对方法](issue369-child-anim-strict-20261102.md)、[死亡边界](issue369-raw-tick-evidence-20261101.md) |
| [#370 死亡附属物](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) | **11/11 整票收口**。本轮勾 #135：票面通过条款只有两条（根 clip+帧差、碎片簇），无子对象条款，「只验收独立子对象」是该族共用抬头行。失败条款的 `0x10` 指 `MsgEnemySnap` 报文，判据 1 读的是两端 animator 实时读数 | 四色：判据 1 78/62/16/63 ms、帧差 0；判据 2 tx==rx 8/8/6/10、`cardRange=[4,10]`。[窗口](issue135-clean-window-20261102.md)、[三族](issue370-mimics-three-20261102.md) |
| [#371 形态与材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371) | **10/10，已关闭（用户确认）**。`native-371n` 按票面逐子项点名：9 项形态迁移全在门限内（15–109ms）、0xD4 配对 39/39 max 78ms。末项 **#213** 判据1成立——`EnemyForm` 适配器表只登记六个有状态字段的控制器，`ReadEnemyForm` 末尾 `return false` 无通配无默认；两具原生本就无形态控制器；`Transmogrify` 产出全新普通 AIActor、只置 `IsTransmogrified` 作二次变形保护 | **关闭只表示本票清单内判据逐项判定**，不代表各族战斗表现整体验收；头盔碎片属 #370，公共身体/房间/状态/黑化/动画音频仍按 #13/#14。[记录](issue213-no-form-controller-20261102.md)、[点名覆盖](issue371-named-coverage-20261102.md) |
| [#318 Boss剩余通道](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) | 票面 **3/6（本轮 +1）**。第2项 `dragun-spawnbones-debris`：`native-318-audit-20261030-155849` 主机 `bones totalSent=15`、客机 `recv=15 replay=15 bonesMissing=0`。第1项 `g2-direct-audio`：`src/EtgMultiplayerDragunThunderAudio.cs` 复用 site 3，原生窗两端 `TickCount` 相差 31 ms、客机恰好 1 次。第3项 `room-customAmbient`：`Angle` 写回客机本端 `runtimePrototypeData`，原生窗 `roomAmbient=191` | 剩余第4项 `boss-healthbar-jammed` 原生无对应物、第5项 `jammed-replica-body-parts` 覆盖有限、第6项 treadnaught exhaust BLOCKED。不能再加 site：`ValidEvent` 把 `Site>4` 当枪 tenure。[六项盘点](issue318-status-20261102.md)、[SFX](issue318-dragun-thunder-native-20261103.md)、[ambient](issue318-room-customambient-20261103.md) |
| [#332 Boss表现总表](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) | 票面0/32；并入子票不算验收。本轮#91修一处产品缺陷+两处判据缺陷：真因是原生`HealthHaver.FlashOnHit`读`renderer.material`，Boss首次挨打即克隆`(Instance)`材质，`MaterialKey`恒0，0xBE每帧抛异常后沉默；改6行后`replay-eyes/oil/body/terminal`由FAIL转PASS。`death-colliders`判据原按「全0」，而原生是逐体`Enabled=!Enabled`（实测`110000->001111`）。`cross-peer-wall-position`原按归一化进度插值，改为共享`TickCount`严格配对（`|Δt|≤50ms`，457对）后median 0.48/max 0.5（预算2.0） | 两周期窗口`i91k`：`failed`由8降到4类，`death-colliders`两次都PASS。仍未过：`replay-ended`（三条收尾条件一条不触发）、`advance-travel`与cycle2的`wall-formula`/`camera-follows-wall`（A端墙推进）。[#91详情](issue91-wallmonger-0xbe-silent-20261103.md)。2026-11-03 补：#77 客机截图缺口（截图门错用主机专有字段）已修，窗口 A 58/58、B 14/14、独立 receipts PASS 42/42（B 截图 0→17 张真实 PNG）；`client.retirement` 经独立核验确认对本 Boss 不可满足，改显式不适用并登记 uncovered；修掉自 2026-11-02 起一直红的 G5 门；44 个原生 wrapper 里恒假的哈希断言已全部修好 |

以上全部open，上轮发行纠正均+0，精简文档不新增产品验收。小怪/Boss优先；#21/#389暂缓。具名VFX #368已收口的有限范围不含另票重开的#182/#194。#194 补 DynaM80 的 0xC6 登记，原生窗 194d 主机 sent=40/客机 rx=24，票面 1/2（关闭条件 2 是父票点名口径问题，已复核：父票那行是「已重开…单独跟踪」的移交，不是覆盖声明）。#182 **2/2 已收口（关闭）**：复制体缺 `PowderSkullParticleController` 豁免已修，独立核验 confirmed 两端同一条 `LateUpdate`。UNCOVERED(particle-offset-residual-80.6%)：客机粒子散布仍约主机 2.7 倍，传递函数只解释 19.4%，其余未归因；未见可见画错。

## 整体仍需验收

- #5–#13权威/恢复/时钟预算/Goop/事务/展示租约/换层/独立拥有者，以及同伴/orbital/音频/复合特效/特殊路线/统计结局，不能缩出目标。
- #14分母、#15终验与#372–#377各专题按实时票面。#375三项未验，长局增长归#377/#274；五层对照不等于≥30分钟四人通关。
- 历史真实Steam证据保留；App480双账号只证明对应路由，非后续改动/本版四人验收。旧协议115 BossRush倒地失败非当前复现/通关。本版公网Steam、异地四端、正常难度全流程及全Boss像素/死亡生命周期**未重新验收**。
- 编译/启动、静态、局部与原生验收分开；存档豁免不证明隔离，不恢复隔离研究，旧失败/未知/清理BLOCKED不洗绿。

## 后续维护

文档精简与规则修订见[#411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/411)，不新增验收。此页≤8 KiB，在原节更新，不追加流水账/重复全文。详情放Issue/专题，发行累计放发布说明；开场按[NEXT_GOAL](NEXT_GOAL.md)与根AGENTS。

精简前历史见Git `32bbe9e3`及[检索说明](../README.md#历史)。旧结论/专题/兼容fixture保留；退役输入须重新生成，不能补记重放。
