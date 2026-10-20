# 枪械与形态同步探索覆盖表

状态：已建票并API回读；本轮未修复、未实机、未构建、未提交。

源码基线 `228538255d782dc0d5d7901b8219cb41410ac45e`；最近HEAD/origin `2aad627f60da2f1144b943f6fbcb7c2e9d75fd80` / `2aad627f60da2f1144b943f6fbcb7c2e9d75fd80`，产品源码无差异。

## 分母与证据边界

- 824个数据库槽：379 Gun、136 null、309其他。逐ID/identity与只读输入一致；30包字节数/SHA256一致，扫描93034对象未见额外未注册Gun。
- 57类枪绑定控制器全部有人工审阅条目；矩阵2270行×49格，类别计数{"gun":379,"controller":345,"controller-parameter":161,"module":711,"volley":116,"charge-level":189,"form-edge":257,"route-trigger":37,"enemy-gun-owner":75}。这是记录数，不是缺陷数或通过率。
- 42张掉落表/487条枪引用、13角色初始/替代/过去枪、75个敌持枪者/33个gunId、116条Volley引用、7个图集另行绑定。
- 257条具类型关系（含自边、双持伙伴和悬浮枪，不全是变形）；7条跨图集静态拒绝。
- 全局资源解析6处异常保留在resource-verification.json；variant-sources另有1处相同内建资源依赖异常。数据库Gun均成功读取，异常不抹除。
- 资源存在、掉落表权重及负quality都不能单独证明合法获取；隐藏/过去/协同/敌用枪全部保留。没有运行游戏，不声称其他第三方Mod运行时注入内容已全量观察。
- 胶带任意合法两枪与祝福合法池是参数化入口，不穷举无人要求的二次/链式组合；控制器数组、alternateVolley和每档蓄力已有独立行。

## 已建 Issue

| 票 | 状态 | 范围 | 资源集合 | 具名用例 |
|---|---|---|---|---|
| [#215](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/215) | U | [枪械待核] 普通弹匣与多模块：射击、空枪和装填操作相位 | 299 | `gun-sync/cycle-magazine`、`gun-sync/cycle-sequence`、`gun-sync/cycle-trick` |
| [#216](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/216) | U | [枪械待核] 持枪、锁向与冷却：实际枪姿态和显隐 | 51 | `gun-sync/pose-lock`、`gun-sync/pose-cooldown`、`gun-sync/pose-hands` |
| [#217](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/217) | G | [枪械静态缺口] 普通与多模块枪：开火、装填的枪口/枪身VFX和动画材质事件 | 329 | `gun-sync/vfx-fire`、`gun-sync/vfx-reload` |
| [#218](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/218) | G | [枪械静态缺口] 射击与装填：主机抛壳、数量/延迟和弹夹残骸 | 160 | `gun-sync/casing-host-client`、`gun-sync/casing-reload` |
| [#219](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/219) | G | [枪械静态缺口] 蓄力与持续射击：枪灯强度和枪触发屏幕效果 | 361 | `gun-sync/light-charge`、`gun-sync/light-steady`、`gun-sync/screen-gun-scope` |
| [#220](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/220) | G | [枪械静态缺口] 枪音效：开火、空枪、装填、蓄力循环及混音恢复 | 379 | `gun-sync/audio-core`、`gun-sync/audio-custom`、`gun-sync/audio-duck` |
| [#221](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/221) | G | [枪械静态缺口] 蓄力枪：分档VFX、松开与取消的枪侧生命周期 | 58 | `gun-sync/charge-levels`、`gun-sync/charge-retire` |
| [#222](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/222) | G | [枪械静态缺口] 持续光束枪：开始/停止和切枪时的枪口循环 | 30 | `gun-sync/beam-switch`、`gun-sync/beam-reconnect` |
| [#223](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/223) | U | [枪械待核] 近战挥击：Hero Sword出手、空血形态与枪侧相位 | 3 | `gun-sync/melee-hero` |
| [#224](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/224) | G | [枪械静态缺口] 协同换形态：保留枪ID的跨图集变形被descriptor拒绝 | 7 | `gun-sync/atlas-synergy`、`gun-sync/atlas-control` |
| [#225](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/225) | G | [枪械静态缺口] 双持：第二把枪及双枪切换/拆开未进入weapon表示 | 33 | `gun-sync/dual-pair`、`gun-sync/dual-break` |
| [#226](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/226) | G | [枪械静态缺口] 悬浮召唤枪：独立枪体、触发射击与退出 | 15 | `gun-sync/hover-constant`、`gun-sync/hover-lifetime` |
| [#227](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/227) | G | [枪械静态缺口] Tachyon、Gunderfury与Planet：独立待机子动画和枪身粒子 | 3 | `gun-sync/child-tachyon`、`gun-sync/child-gunderfury`、`gun-sync/child-planet` |
| [#228](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/228) | U | [枪械待核] 放置与挖掘枪：装填出物、延迟挂点和枪侧清理 | 12 | `gun-sync/reload-fossil`、`gun-sync/reload-shovel`、`gun-sync/reload-object` |
| [#229](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/229) | U | [枪械待核] Life Orb：储魂待机、装填释放和失去枪时的表现 | 1 | `gun-sync/life-orb-soul` |
| [#230](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/230) | U | [枪械待核] Big Shotgun：装填吸入替身、手部终点与回弹药 | 1 | `gun-sync/big-shotgun-reload` |
| [#231](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/231) | U | [枪械待核] Boxing Glove：星数、满星蓄力覆盖动画与枪UI | 1 | `gun-sync/punchout-stars` |
| [#232](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/232) | U | [枪械待核] Predator：持枪锁定标记、目标切换与枪侧发射输入 | 1 | `gun-sync/predator-lock` |
| [#233](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/233) | U | [枪械待核] Mask Gun：持枪对白挂点、友情阶段与切枪清理 | 1 | `gun-sync/mask-dialog` |
| [#234](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/234) | U | [枪械待核] Mimic Gun：强制换枪、补弹笑声、还原与恢复身份 | 1 | `gun-sync/mimic-cycle`、`gun-sync/mimic-recovery` |
| [#235](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/235) | U | [枪械待核] 敌人/Boss持枪：Gun开火、装填与枪口事件补充边界 | 33 | `gun-sync/enemy-gun-events` |

## 并入已有、未证实、N/A

| 归类 | 具体范围 | 去向/理由 |
|---|---|---|
| 并入已有 | 生成后Projectile/Beam运动、碰撞、拖尾、命中 | #23；Tachyon #42、瞬时单目标 #44、整房瞬时 #45等，不改其实现/正文 |
| 并入已有 | 普通同伴/PlayerOrbital的owned表现 | #13，0x9E/0x9F已有；HoveringGun另建票，不能互相代证 |
| 并入已有 | Boss/小怪身体、枪/手栈与挂点 | #82/#83/#88/#92/#93/#118/#120/#133/#134/#161/#203/#208等，既有正文不改 |
| 已有合同引用 | ammo/clip/extra、胶带重建、恢复、事务 | #7/#10/#22已有；不是新建“只有枪ID”缺陷，也不扩大旧票关闭条件 |
| 未证实 | 祝福、同图集换形、胶水新ID合并、楼层/等级/击杀类型推进、耗尽奖励、Gun原生私有状态 | 各枪/控制器/形态/触发行完整保留；#22只覆盖已存在的序列化部分，剩余U不冒称已并入或通过 |
| 未证实 | 私有UI/镜头、合法获取、定制击杀/伤害上下文、Mimic源枪恢复 | 需具名原生输入；未广播字段不等于缺陷 |
| 未证实 | InstantDamageOneEnemyProjectile玩家枪资源绑定 | 保留#44引用；已绑定481 Camera/618 Mega Flash的整房入口交#45，枪体入口走本轮通用票 |
| N/A | 非Charged模块的蓄力、无资源绑定的灯/壳/该阶段VFX、普通枪专属BGM | 逐格有原因；lowersAudioWhileFiring是混音duck而非BGM切曲 |
| N/A | 玩家身体、主动/被动物品独立逻辑、弹体生成后与Boss/小怪身体 | 用户范围外；只保留直接改枪触发源，不扩大任务 |

## 全量逐枪表

每行都有完整7×7格及独立模块/控制器/形态分叉，见 `matrix.json` 的稳定key。G/U票号可以重叠，不可相加成枪数量。

| gunId / 资源名 | 类型 | 绑定控制器 | 来源证据 | 新票/本轮归组 | 全格与分叉 |
|---|---|---|---|---|---|
| 0 Lamp | semi | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #221 | `gun:0`，49格；控制器1，参数/模块2 |
| 1 Winchester_Shotgun | semi, multi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用2 | #220, #215, #217, #219, #235 | `gun:1`，49格；控制器0，参数/模块8 |
| 2 Thompson | auto, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色1/掉落5/敌用2 | #220, #215, #217, #218, #219, #235 | `gun:2`，49格；控制器1，参数/模块1 |
| 3 Screech_Gun | auto | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #219, #217, #221 | `gun:3`，49格；控制器1，参数/模块2 |
| 4 Sticky_Crossbow | semi | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色1/掉落1/敌用0 | #220, #215, #217, #219, #218, #221 | `gun:4`，49格；控制器1，参数/模块2 |
| 5 AWP | semi, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落5/敌用0 | #220, #215, #217, #218, #219 | `gun:5`，49格；控制器1，参数/模块1 |
| 6 Zorgun | auto | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219, #221 | `gun:6`，49格；控制器1，参数/模块3 |
| 7 Fish_Barrel_gun | semi, synergy | VolleyModificationSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落4/敌用0 | #220, #215, #217, #219, #221 | `gun:7`，49格；控制器2，参数/模块4 |
| 8 Bow | charge, synergy | VolleyModificationSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用1 | #220, #217, #219, #221, #215, #224, #235 | `gun:8`，49格；控制器2，参数/模块4 |
| 9 Dueling_Pistol | semi, synergy | VolleyModificationSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落4/敌用1 | #220, #215, #217, #219, #221, #235 | `gun:9`，49格；控制器2，参数/模块2 |
| 10 Super Soaker | beam | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落4/敌用0 | #220, #222 | `gun:10`，49格；控制器0，参数/模块1 |
| 12 CrossBow | semi | 通用Gun | 静态来源已绑定；未原生获得；角色2/掉落4/敌用0 | #220, #215, #217, #219 | `gun:12`，49格；控制器0，参数/模块1 |
| 13 Plasma_Rifle | semi, scene, synergy | TransformGunSynergyProcessor, AuraOnReloadModifier | 静态来源已绑定；未原生获得；角色0/掉落3/敌用5 | #220, #215, #217, #219, #228, #235 | `gun:13`，49格；控制器2，参数/模块1 |
| 14 Beehive | auto, synergy | AmmoRegenSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #219, #226 | `gun:14`，49格；控制器2，参数/模块1 |
| 15 AK-47 | auto, synergy | DualWieldSynergyProcessor, GunFormeSynergyProcessor | 静态来源已绑定；未原生获得；角色1/掉落5/敌用3 | #220, #215, #217, #218, #219, #225, #235 | `gun:15`，49格；控制器2，参数/模块3 |
| 16 Yari_Rocket_Launcher | auto, scene | HoveringGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #226, #219, #222 | `gun:16`，49格；控制器1，参数/模块1 |
| 17 Earthworm Gun | auto | AmmoRegenSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219 | `gun:17`，49格；控制器1，参数/模块1 |
| 18 Looper | semi, multi, scene | HoveringGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219, #226 | `gun:18`，49格；控制器1，参数/模块8 |
| 19 M79_Grenade_Launcher | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219, #218 | `gun:19`，49格；控制器0，参数/模块1 |
| 20 moonrakerLaser | beam, synergy | OrbitalSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #219, #222 | `gun:20`，49格；控制器2，参数/模块1 |
| 21 BSG | charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #219, #221 | `gun:21`，49格；控制器0，参数/模块6 |
| 22 Bro Revolver Red | semi, synergy | DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用1 | #220, #215, #217, #219, #225, #235 | `gun:22`，49格；控制器1，参数/模块1 |
| 23 desertEagle | charge, synergy | PierceProjModifier, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #217, #218, #219, #221 | `gun:23`，49格；控制器2，参数/模块3 |
| 24 Dart_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色1/掉落4/敌用0 | #220, #215, #217, #219 | `gun:24`，49格；控制器0，参数/模块1 |
| 25 M1 | semi, scene, synergy | TransformGunSynergyProcessor, StealthOnReloadPressed | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219, #218, #228 | `gun:25`，49格；控制器2，参数/模块1 |
| 26 Nailgun | semi, synergy | AmbientProjectileSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落5/敌用0 | #220, #215, #217, #219, #218 | `gun:26`，49格；控制器2，参数/模块1 |
| 27 Zapper | semi, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:27`，49格；控制器1，参数/模块1 |
| 28 Mailbox_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219 | `gun:28`，49格；控制器0，参数/模块2 |
| 29 Spine_Gun | auto | PierceProjModifier | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:29`，49格；控制器1，参数/模块1 |
| 30 M1911 | semi, scene | HoveringGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落4/敌用1 | #220, #215, #217, #218, #219, #226, #235 | `gun:30`，49格；控制器1，参数/模块1 |
| 31 Klobb | auto, synergy | DualWieldSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219, #218, #225 | `gun:31`，49格；控制器2，参数/模块1 |
| 32 dl45 | semi | ReloadSwitchSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用1 | #220, #215, #217, #219, #226, #221, #235 | `gun:32`，49格；控制器1，参数/模块1 |
| 33 Eyeball_Gun | semi, synergy | TransformGunSynergyProcessor, ExoticSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #216, #220, #215, #217, #219, #218, #224 | `gun:33`，49格；控制器2，参数/模块1 |
| 35 Bro Revolver Green | semi, synergy | DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用1 | #220, #215, #217, #219, #225, #235 | `gun:35`，49格；控制器1，参数/模块1 |
| 36 Mega Buster | charge, synergy | PushNearbyProjectilesOnReloadModifier, GunFormeSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #216, #219, #220, #217, #221, #215 | `gun:36`，49格；控制器2，参数/模块13 |
| 37 Serious Cannon | charge | FireOnReloadSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #217, #219, #221, #215 | `gun:37`，49格；控制器1，参数/模块2 |
| 38 Magnum | semi, synergy | TransformGunSynergyProcessor, DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色1/掉落3/敌用23 | #220, #215, #217, #219, #218, #224, #225, #235 | `gun:38`，49格；控制器2，参数/模块1 |
| 39 RPG | semi | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219, #221 | `gun:39`，49格；控制器1，参数/模块2 |
| 40 FreezeRay | beam, synergy | TransformGunSynergyProcessor, AmmoRegenSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #222 | `gun:40`，49格；控制器2，参数/模块1 |
| 41 Samus Arm | charge, synergy | GunFormeSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #216, #220, #217, #219, #221 | `gun:41`，49格；控制器1，参数/模块8 |
| 42 Baretta | semi, synergy | TransformGunSynergyProcessor, GunWeaponPanelSpriteOverride | 静态来源已绑定；未原生获得；角色0/掉落3/敌用3 | #220, #215, #217, #219, #218, #224, #226, #235 | `gun:42`，49格；控制器2，参数/模块10 |
| 43 Uzi | auto, synergy | DualWieldSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落6/敌用3 | #220, #215, #217, #218, #219, #225, #226, #235 | `gun:43`，49格；控制器2，参数/模块1 |
| 45 Skull_Gun | semi | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #221 | `gun:45`，49格；控制器1，参数/模块2 |
| 47 boltRifle | semi, scene, synergy | HoveringGunSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #218, #219, #226, #222 | `gun:47`，49格；控制器2，参数/模块1 |
| 49 Sniper Rifle | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用2 | #220, #215, #217, #218, #219, #235 | `gun:49`，49格；控制器0，参数/模块1 |
| 50 SAA | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用1 | #220, #217, #215, #219, #218, #235 | `gun:50`，49格；控制器0，参数/模块1 |
| 51 shotgun | semi, multi | GunExtraSettingSynergyProcessor, AkGameObj | 静态来源已绑定；未原生获得；角色0/掉落5/敌用3 | #220, #215, #217, #219, #235 | `gun:51`，49格；控制器2，参数/模块8 |
| 52 Crescent_Moon_Crossbow | charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #219, #221 | `gun:52`，49格；控制器0，参数/模块3 |
| 53 Golden_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219, #218 | `gun:53`，49格；控制器0，参数/模块1 |
| 54 Bowcaster | burst, synergy | TransformGunSynergyProcessor, VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #219, #221 | `gun:54`，49格；控制器2，参数/模块2 |
| 55 space_shotgun | semi, multi, scene | HoveringGunSynergyProcessor, HoveringGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #218, #219, #226 | `gun:55`，49格；控制器2，参数/模块8 |
| 56 38_special | semi, synergy | DualWieldSynergyProcessor, TransformGunSynergyProcessor, AkGameObj | 静态来源已绑定；未原生获得；角色1/掉落6/敌用0 | #220, #215, #217, #219, #218, #225 | `gun:56`，49格；控制器3，参数/模块1 |
| 57 Pulse_Handgun | charge, synergy | VolleyModificationSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #217, #219, #221, #215 | `gun:57`，49格；控制器2，参数/模块4 |
| 58 space_rifle | burst, scene | HoveringGunSynergyProcessor, HoveringGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #218, #219, #226 | `gun:58`，49格；控制器2，参数/模块1 |
| 59 E12_Blaster_Rifle | semi, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219 | `gun:59`，49格；控制器1，参数/模块1 |
| 60 Demon_Head | beam | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #216, #220, #219, #222, #226 | `gun:60`，49格；控制器0，参数/模块1 |
| 61 Bundle_Wands | semi, multi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219 | `gun:61`，49格；控制器0，参数/模块5 |
| 62 colt1851 | burst, synergy | DualWieldSynergyProcessor, FireOnReloadSynergyProcessor | 静态来源已绑定；未原生获得；角色1/掉落4/敌用0 | #220, #215, #217, #219, #225, #218 | `gun:62`，49格；控制器2，参数/模块1 |
| 79 Makarov | semi, synergy | DualWieldSynergyProcessor, AmbientProjectileSynergyProcessor | 静态来源已绑定；未原生获得；角色1/掉落4/敌用0 | #220, #215, #217, #218, #219, #225 | `gun:79`，49格；控制器2，参数/模块1 |
| 80 SNS | semi | 通用Gun | 静态来源已绑定；未原生获得；角色2/掉落6/敌用0 | #220, #215, #217, #219, #218 | `gun:80`，49格；控制器0，参数/模块1 |
| 81 Bladerunner | semi | MultiTemporaryOrbitalSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219, #218 | `gun:81`，49格；控制器1，参数/模块1 |
| 82 Elephant_Gun | semi, multi, synergy | TransformGunSynergyProcessor, VolleyReplacementSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #218 | `gun:82`，49格；控制器2，参数/模块9 |
| 83 Raw_Iron_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:83`，49格；控制器0，参数/模块1 |
| 84 Minigun | auto, synergy | TransformGunSynergyProcessor, DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #218, #219, #225 | `gun:84`，49格；控制器2，参数/模块1 |
| 86 SPMA1 | semi | 通用Gun | 静态来源已绑定；未原生获得；角色2/掉落3/敌用0 | #220, #215, #217, #218, #219 | `gun:86`，49格；控制器0，参数/模块1 |
| 87 Radiation_Laser | beam, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落4/敌用0 | #220, #219, #222 | `gun:87`，49格；控制器1，参数/模块1 |
| 88 Robot_Gunhand | semi, synergy | DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色2/掉落3/敌用0 | #216, #220, #215, #217, #219, #225 | `gun:88`，49格；控制器1，参数/模块1 |
| 89 Knav3 | semi | AkGameObj | 静态来源已绑定；未原生获得；角色1/掉落6/敌用0 | #220, #215, #217, #219, #218 | `gun:89`，49格；控制器1，参数/模块1 |
| 90 Beholster_Gun | semi, scene | HoveringGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用1 | #220, #215, #219, #218, #226, #217, #235 | `gun:90`，49格；控制器1，参数/模块6 |
| 91 H4MMER | auto, synergy | TransformGunSynergyProcessor, FireOnReloadSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #218, #219 | `gun:91`，49格；控制器2，参数/模块1 |
| 92 Missile_Launcher | semi, multi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:92`，49格；控制器0，参数/模块6 |
| 93 Gold_Double_Barrel_Shotgun | semi, multi | AkGameObj | 静态来源已绑定；未原生获得；角色0/掉落3/敌用1 | #220, #215, #217, #218, #219, #235 | `gun:93`，49格；控制器1，参数/模块12 |
| 94 MAC10 | burst, synergy | DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219, #225 | `gun:94`，49格；控制器1，参数/模块1 |
| 95 AKey-47 | auto, synergy | TransformGunSynergyProcessor, InfiniteAmmoSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #218, #219 | `gun:95`，49格；控制器2，参数/模块1 |
| 96 M16 | burst, synergy | DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #218, #219, #225 | `gun:96`，49格；控制器1，参数/模块3 |
| 97 Polar_Star | semi, multi, synergy | GunTierController, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #218, #219 | `gun:97`，49格；控制器2，参数/模块11 |
| 98 Excaliber | auto | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #218, #219 | `gun:98`，49格；控制器0，参数/模块1 |
| 99 Rusty_Sidearm | semi | 通用Gun | 静态来源已绑定；未原生获得；角色1/掉落2/敌用0 | #220, #215, #217, #219, #218 | `gun:99`，49格；控制器0，参数/模块1 |
| 100 Unicorn_Horn 2 | multi, beam | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落4/敌用0 | #220, #217, #219, #222 | `gun:100`，49格；控制器0，参数/模块4 |
| 107 Raiden_Laser | beam, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #219, #222 | `gun:107`，49格；控制器1，参数/模块1 |
| 121 Energy_Cannon | beam | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #222, #219, #217 | `gun:121`，49格；控制器0，参数/模块1 |
| 122 Blunderbuss | multi, charge, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #218, #219, #221 | `gun:122`，49格；控制器1，参数/模块23 |
| 123 Pulse_Rifle | semi, multi, scene | HoveringGunSynergyProcessor, AkGameObj | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219, #226 | `gun:123`，49格；控制器2，参数/模块8 |
| 124 Cactus | auto, synergy | VolleyModificationSynergyProcessor, TransformGunSynergyProcessor, AmbientProjectileSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219, #221 | `gun:124`，49格；控制器3，参数/模块3 |
| 125 Burning_Hand | semi, synergy | BurningHandModifier, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #216, #219, #220, #215 | `gun:125`，49格；控制器2，参数/模块1 |
| 126 Crossbow_Shotgun | semi, multi, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219 | `gun:126`，49格；控制器1，参数/模块8 |
| 128 Purple_Raygun | semi, synergy | GunMergeSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219 | `gun:128`，49格；控制器1，参数/模块1 |
| 129 Box_Rocket | semi, synergy | DualWieldSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用1 | #220, #215, #217, #219, #225, #226, #218, #235 | `gun:129`，49格；控制器2，参数/模块1 |
| 130 Ice_Gun | auto | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:130`，49格；控制器0，参数/模块1 |
| 142 Yellow_Blaster | semi, synergy | GunMergeSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219 | `gun:142`，49格；控制器1，参数/模块1 |
| 143 Shotgun_Hate | semi, multi, synergy | DualWieldSynergyProcessor, AkGameObj | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #218, #219, #225 | `gun:143`，49格；控制器2，参数/模块8 |
| 145 Magic_Revolver | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #218 | `gun:145`，49格；控制器0，参数/模块1 |
| 146 Dragonbreath_Machine_Gun | auto, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #218, #219 | `gun:146`，49格；控制器1，参数/模块1 |
| 149 Electric_Guitar_Gun | auto, multi, scene, synergy | FireOnReloadSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #228 | `gun:149`，49格；控制器2，参数/模块6 |
| 150 TShirt_Gun | semi | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #221 | `gun:150`，49格；控制器1，参数/模块2 |
| 151 Squad_Green_Gun | semi, multi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #218, #219 | `gun:151`，49格；控制器0，参数/模块8 |
| 152 Squad_Red_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:152`，49格；控制器0，参数/模块1 |
| 153 Electric_Rifle | semi, synergy | AmmoRegenSynergyProcessor, DualWieldSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219, #225 | `gun:153`，49格；控制器3，参数/模块1 |
| 154 Trash_Gun | semi, deplete, synergy | SpawnItemOnGunDepletion, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219 | `gun:154`，49格；控制器2，参数/模块1 |
| 156 Plasma_Cell_Gun | semi, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219 | `gun:156`，49格；控制器1，参数/模块1 |
| 157 Bigiron | semi, multi, synergy | TransformGunSynergyProcessor, VolleyReplacementSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219, #218 | `gun:157`，49格；控制器2，参数/模块5 |
| 169 Black_Hole_Gun | charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #217, #219, #221, #218 | `gun:169`，49格；控制器0，参数/模块6 |
| 175 Rectangle_Gun | semi, multi, synergy | TransformGunSynergyProcessor, AkGameObj | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219, #224 | `gun:175`，49格；控制器2，参数/模块8 |
| 176 Ant_Gun | semi, multi, charge, scene, synergy | TransformGunSynergyProcessor, HoveringGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219, #226, #221 | `gun:176`，49格；控制器2，参数/模块12 |
| 177 Jet_Engine | auto, scene, synergy | ExoticSynergyProcessor, VolleyModificationSynergyProcessor, HoveringGunSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #216, #220, #215, #217, #219, #221, #226 | `gun:177`，49格；控制器4，参数/模块3 |
| 178 Crestfallen_Gun | semi, synergy | HollowGunModifier, FireOnReloadSynergyProcessor, AkGameObj, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:178`，49格；控制器4，参数/模块1 |
| 179 Proton_Pack_Beam | multi, beam, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #219, #222 | `gun:179`，49格；控制器1，参数/模块4 |
| 180 Noisy_Cricket | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #226 | `gun:180`，49格；控制器0，参数/模块1 |
| 181 Winchester_rifle | semi | FireOnReloadSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219 | `gun:181`，49格；控制器1，参数/模块1 |
| 182 Mauser_Pistol | semi, scene | FireOnReloadSynergyProcessor, StealthOnReloadPressed | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219, #228 | `gun:182`，49格；控制器2，参数/模块1 |
| 183 Tutorial_Knight_Revolver | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用1 | #220, #215, #217, #219, #218, #235 | `gun:183`，49格；控制器0，参数/模块1 |
| 184 Lawgiver | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219 | `gun:184`，49格；控制器0，参数/模块2 |
| 186 Machine_Gun_Hand | auto | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #216, #220, #217, #215, #218, #219 | `gun:186`，49格；控制器0，参数/模块3 |
| 196 Fossilized_Gun | beam, scene | SpawnObjectOnReloadPressed | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #216, #220, #222, #217, #228 | `gun:196`，49格；控制器1，参数/模块1 |
| 197 Pea_Shooter | semi, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219 | `gun:197`，49格；控制器1，参数/模块1 |
| 198 Urn_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219 | `gun:198`，49格；控制器0，参数/模块1 |
| 199 Crystal_Gun | auto, synergy | TransformGunSynergyProcessor, VolleyModificationSynergyProcessor, AkGameObj | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #221 | `gun:199`，49格；控制器3，参数/模块2 |
| 200 Bow_Charmed | charge | OrbitalSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #217, #219, #221 | `gun:200`，49格；控制器1，参数/模块3 |
| 202 Sawedoff_Shotgun | semi, multi | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色2/掉落4/敌用1 | #220, #215, #217, #218, #219, #221, #235 | `gun:202`，49格；控制器1，参数/模块7 |
| 207 Rusty_Goop_Gun | semi, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219, #218 | `gun:207`，49格；控制器1，参数/模块1 |
| 208 Syringe_Gun | beam | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #222 | `gun:208`，49格；控制器0，参数/模块1 |
| 210 BulletBow | charge, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #218, #219, #221 | `gun:210`，49格；控制器1，参数/模块3 |
| 221 AK-47_tutorial | auto | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219 | `gun:221`，49格；控制器0，参数/模块1 |
| 223 Cold_45 | semi, synergy | DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #218, #225 | `gun:223`，49格；控制器1，参数/模块1 |
| 225 Ice_Breakers_Gun | semi, multi, synergy | TransformGunSynergyProcessor, AkGameObj, AmmoRegenSynergyProcessor, TransformGunSynergyProcessor, AmmoRegenSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219 | `gun:225`，49格；控制器5，参数/模块12 |
| 227 Hand_Crossbow | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用3 | #220, #215, #217, #219, #235 | `gun:227`，49格；控制器0，参数/模块1 |
| 228 Distortion_Launcher | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:228`，49格；控制器0，参数/模块1 |
| 229 Future_Assault_Rifle | auto, synergy | TransformGunSynergyProcessor, VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色1/掉落1/敌用0 | #220, #215, #217, #218, #219, #221 | `gun:229`，49格；控制器2，参数/模块2 |
| 230 Twin_Energy_Blaster | semi, multi, synergy | VolleyModificationSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #221 | `gun:230`，49格；控制器2，参数/模块5 |
| 231 Gilded_Hydra | semi, multi | OnDamagedGunImprovementModifier, AkGameObj | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219 | `gun:231`，49格；控制器2，参数/模块6 |
| 251 ArtfulDodger_ChallengeGun | semi | ArtfulDodgerGunController | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:251`，49格；控制器1，参数/模块1 |
| 274 Matter_Antimatter_Gun | semi, multi, charge | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #219, #221, #215 | `gun:274`，49格；控制器1，参数/模块10 |
| 275 Flare_Gun | semi, synergy | BarrageSynergyProcessor, TransformGunSynergyProcessor, VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #221 | `gun:275`，49格；控制器3，参数/模块2 |
| 292 Molotov_Cocktail_Launcher | semi, synergy | TransformGunSynergyProcessor, VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #221 | `gun:292`，49格；控制器2，参数/模块2 |
| 299 SST_ISSUE | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用1 | #220, #215, #217, #218, #219, #235 | `gun:299`，49格；控制器0，参数/模块1 |
| 327 Sailgun | charge, synergy | VolleyModificationSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #218, #219, #221, #215 | `gun:327`，49格；控制器2，参数/模块3 |
| 328 Charge_Shot | charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #219, #221 | `gun:328`，49格；控制器0，参数/模块2 |
| 329 Zilla_Combat_Shotgun | multi, charge, scene | HoveringGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #218, #219, #221, #226, #222 | `gun:329`，49格；控制器1，参数/模块27 |
| 330 Electro_Shark_Gun | burst | ReloadSwitchSynergyProcessor, VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #221 | `gun:330`，49格；控制器2，参数/模块2 |
| 331 Disintegrator | beam | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #222, #219, #217 | `gun:331`，49格；控制器0，参数/模块1 |
| 332 Bomb_Gun | charge, synergy | VolleyModificationSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #219, #221, #215 | `gun:332`，49格；控制器2，参数/模块4 |
| 333 Mutant_Arm | beam, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #216, #220, #222 | `gun:333`，49格；控制器1，参数/模块1 |
| 334 Wind_Up_Gun | auto | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #221 | `gun:334`，49格；控制器1，参数/模块2 |
| 335 Pillow | semi, multi | AkGameObj | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219 | `gun:335`，49格；控制器1，参数/模块4 |
| 336 Pitchfork | semi, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用1 | #219, #220, #215, #235 | `gun:336`，49格；控制器1，参数/模块1 |
| 337 Composite_Gun | multi, charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #219, #221, #218, #215 | `gun:337`，49格；控制器0，参数/模块7 |
| 338 Mask_Gun | semi | PierceProjModifier, BounceProjModifier, TalkingGunModifier | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219, #233 | `gun:338`，49格；控制器3，参数/模块1 |
| 339 Wood_Gun | semi, multi | AkGameObj, VolleyReplacementSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219 | `gun:339`，49格；控制器2，参数/模块7 |
| 340 Lower_Case_r | burst, sequence, synergy | TransformGunSynergyProcessor, TransformGunSynergyProcessor, AlphabetSoupSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #218, #224 | `gun:340`，49格；控制器3，参数/模块15 |
| 341 Saw_Gun | semi, synergy | TransformGunSynergyProcessor, DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #218, #225 | `gun:341`，49格；控制器2，参数/模块1 |
| 345 Excaliber_Green | auto | GunExtraSettingSynergyProcessor, OrbitalSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:345`，49格；控制器2，参数/模块1 |
| 346 Shotgun_Axe | semi, multi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用1 | #220, #215, #217, #218, #219, #235 | `gun:346`，49格；控制器0，参数/模块8 |
| 347 Shotgrub | semi, multi | AkGameObj, VolleyReplacementSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用1 | #220, #215, #217, #218, #219, #235 | `gun:347`，49格；控制器2，参数/模块6 |
| 355 Hmon_Autorifle | burst | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用1 | #220, #215, #217, #218, #219, #235 | `gun:355`，49格；控制器0，参数/模块1 |
| 357 Claw | auto | OnDamagedSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #216, #220, #215, #217, #219 | `gun:357`，49格；控制器1，参数/模块1 |
| 358 Railgun | charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #219, #221 | `gun:358`，49格；控制器0，参数/模块3 |
| 359 Shark_Gun | charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #217, #219, #221 | `gun:359`，49格；控制器0，参数/模块2 |
| 360 Snakepoof_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #218 | `gun:360`，49格；控制器0，参数/模块1 |
| 362 Cerebral_Bore | semi, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #216, #220, #215, #217, #219 | `gun:362`，49格；控制器1，参数/模块1 |
| 363 Trick_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #215, #219, #218 | `gun:363`，49格；控制器0，参数/模块13 |
| 365 ME_Shotgun | semi | AkGameObj | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219 | `gun:365`，49格；控制器1，参数/模块3 |
| 368 Tiger_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:368`，49格；控制器0，参数/模块1 |
| 369 Meat_Launcher | charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #219, #221 | `gun:369`，49格；控制器0，参数/模块2 |
| 370 Railgun Variant | charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #219, #221 | `gun:370`，49格；控制器0，参数/模块3 |
| 372 Nikita | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219 | `gun:372`，49格；控制器0，参数/模块1 |
| 376 Block_Gun | semi, synergy | DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #225 | `gun:376`，49格；控制器1，参数/模块1 |
| 377 Swordgun | burst, synergy | FireOnReloadSynergyProcessor, VolleyModificationSynergyProcessor, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #221 | `gun:377`，49格；控制器3，参数/模块2 |
| 378 Derringer | semi | AmbientProjectileSynergyProcessor, VolleyReplacementSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219, #218 | `gun:378`，49格；控制器2，参数/模块2 |
| 379 Shotgun_Love | semi, multi, synergy | DualWieldSynergyProcessor, AkGameObj, OrbitalSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #218, #219, #225 | `gun:379`，49格；控制器3，参数/模块8 |
| 380 Shieldmet_Gun | auto, scene, synergy | TransformGunSynergyProcessor, InfiniteAmmoSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用2 | #220, #215, #217, #219, #228, #224, #235 | `gun:380`，49格；控制器2，参数/模块1 |
| 381 Triple_Crossbow | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:381`，49格；控制器0，参数/模块7 |
| 382 Sling | charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #219, #221 | `gun:382`，49格；控制器0，参数/模块2 |
| 383 Flash_Raygun | semi, synergy | TransformGunSynergyProcessor, FireOnReloadSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #219 | `gun:383`，49格；控制器2，参数/模块1 |
| 384 Phoenix | semi, multi, synergy | TransformGunSynergyProcessor, CompanionSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #218 | `gun:384`，49格；控制器2，参数/模块4 |
| 385 Magic_Sniper_Rifle | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #218 | `gun:385`，49格；控制器0，参数/模块1 |
| 387 Ice_Giant_Gun | semi, multi | AuraSynergyProcessor, AkGameObj | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #218 | `gun:387`，49格；控制器2，参数/模块4 |
| 390 Mjolnir | charge | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #219, #221, #215 | `gun:390`，49格；控制器1，参数/模块4 |
| 393 Anvil_Gun | charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #216, #220, #217, #219, #221 | `gun:393`，49格；控制器0，参数/模块2 |
| 394 Mining_Laser | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:394`，49格；控制器0，参数/模块5 |
| 395 Hybrid_Magic_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:395`，49格；控制器0，参数/模块3 |
| 401 Engine_Gun | auto | ExoticSynergyProcessor, MotionTriggeredStatSynergyProcessor, VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #216, #220, #215, #217, #218, #219, #221 | `gun:401`，49格；控制器3，参数/模块2 |
| 402 Snowball_Launcher | auto, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #216, #220, #215, #217, #219 | `gun:402`，49格；控制器1，参数/模块1 |
| 404 Mermaid_Gun | semi, multi | AkGameObj, OrbitalSynergyProcessor, VolleyReplacementSynergyProcessor, VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #221 | `gun:404`，49格；控制器4，参数/模块7 |
| 406 Rattler_Shotgun | semi, multi | VolleyReplacementSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219 | `gun:406`，49格；控制器1，参数/模块11 |
| 417 Blasphemy | semi, melee | 通用Gun | 静态来源已绑定；未原生获得；角色1/掉落1/敌用0 | #220, #217, #223, #219, #215 | `gun:417`，49格；控制器0，参数/模块1 |
| 444 Trident | semi | VolleyReplacementSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #219, #220, #215, #217 | `gun:444`，49格；控制器1，参数/模块2 |
| 445 Scrambler | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:445`，49格；控制器0，参数/模块1 |
| 464 Shellegun | semi, beam | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219, #222 | `gun:464`，49格；控制器0，参数/模块4 |
| 472 Mummy_Gun | auto | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用1 | #220, #215, #217, #218, #219, #235 | `gun:472`，49格；控制器0，参数/模块1 |
| 474 Tentacle_Gun | beam, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #219, #222 | `gun:474`，49格；控制器1，参数/模块1 |
| 475 Quad_Laser | semi | AkGameObj, VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #219, #221 | `gun:475`，49格；控制器2，参数/模块2 |
| 476 Cash_Register_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:476`，49格；控制器0，参数/模块3 |
| 477 Origami_Gun | semi, synergy | AmbientProjectileSynergyProcessor, TransformGunSynergyProcessor, VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #221 | `gun:477`，49格；控制器3，参数/模块4 |
| 478 Banana_Gun | charge, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #219, #221 | `gun:478`，49格；控制器1，参数/模块2 |
| 479 Super_Meat_Gun | semi, synergy | DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #216, #220, #215, #217, #219, #225, #218 | `gun:479`，49格；控制器1，参数/模块1 |
| 480 Kirkcannon | multi, charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #219, #221 | `gun:480`，49格；控制器0，参数/模块15 |
| 481 Camera_Gun | charge, instant | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #221, #215 | `gun:481`，49格；控制器1，参数/模块3 |
| 482 Guzheng | auto | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215 | `gun:482`，49格；控制器0，参数/模块1 |
| 483 Tetris_Gun | semi, synergy | DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219, #225 | `gun:483`，49格；控制器1，参数/模块1 |
| 484 Devolver | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219 | `gun:484`，49格；控制器0，参数/模块1 |
| 486 Tank_Treader_Gun | charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #217, #219, #221 | `gun:486`，49格；控制器0，参数/模块2 |
| 503 Bullet_Gun | semi, synergy | DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219, #225 | `gun:503`，49格；控制器1，参数/模块1 |
| 504 HLD_Gun | semi, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落3/敌用0 | #220, #215, #217, #219 | `gun:504`，49格；控制器1，参数/模块1 |
| 505 Wicked_Sister | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219, #224, #225 | `gun:505`，49格；控制器0，参数/模块1 |
| 506 Lute_Gun | auto, multi | VolleyReplacementSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217 | `gun:506`，49格；控制器1，参数/模块7 |
| 507 Starpew | multi, charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #217, #219, #221 | `gun:507`，49格；控制器0，参数/模块33 |
| 508 Dueling_Laser | semi | GunRechargeSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219 | `gun:508`，49格；控制器1，参数/模块1 |
| 510 JK-47 | auto, synergy | ScareEnemiesModifier, DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #217, #215, #218, #219, #225 | `gun:510`，49格；控制器2，参数/模块1 |
| 511 Controller_Gun | auto | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #219, #217 | `gun:511`，49格；控制器0，参数/模块1 |
| 512 Shotgun_Gun | semi, multi, synergy | DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219, #225 | `gun:512`，49格；控制器1，参数/模块4 |
| 513 Poxcannon_Gun | semi | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #221 | `gun:513`，49格；控制器1，参数/模块2 |
| 514 dpad_Gun | burst, multi, deplete | SpawnItemOnGunDepletion, TrackInputDirectionalPad | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:514`，49格；控制器2，参数/模块6 |
| 515 Hammer_of_Dawn | beam | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落4/敌用0 | #220, #222, #219 | `gun:515`，49格；控制器0，参数/模块1 |
| 516 Trigun_Gun | semi, deplete | TransformingGunModifier | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219, #222 | `gun:516`，49格；控制器1，参数/模块4 |
| 517 Trigun_Hand_Gun | auto | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #215, #217, #219 | `gun:517`，49格；控制器0，参数/模块1 |
| 518 Trigun_Angel_Gun | beam | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #222, #219 | `gun:518`，49格；控制器0，参数/模块2 |
| 519 Combine_Rifle | auto | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #216, #220, #215, #217, #218, #219 | `gun:519`，49格；控制器0，参数/模块3 |
| 520 Balloon_Gun | auto, deplete | AmbientProjectileSynergyProcessor, PierceProjModifier, OnGunDamagedModifier | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #216, #220, #215, #219 | `gun:520`，49格；控制器3，参数/模块1 |
| 535 Bow_Cool | charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #217, #219, #221, #224, #215 | `gun:535`，49格；控制器0，参数/模块2 |
| 537 Critical_Pistol | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落4/敌用0 | #220, #215, #217, #219 | `gun:537`，49格；控制器0，参数/模块1 |
| 539 Boxing_Glove_Gun | charge | PunchoutGunController | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #219, #221, #231 | `gun:539`，49格；控制器1，参数/模块3 |
| 540 Glass_Cannon | charge, deplete, synergy | OnGunDamagedModifier, TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #216, #220, #217, #219, #221 | `gun:540`，49格；控制器2，参数/模块2 |
| 541 Baseball_Bat_Gun | charge, synergy | TransformGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落5/敌用0 | #216, #220, #217, #219, #221 | `gun:541`，49格；控制器1，参数/模块3 |
| 542 StrafeNailGun | auto | AuraSynergyProcessor, MotionTriggeredStatSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落4/敌用0 | #220, #215, #217, #218, #219 | `gun:542`，49格；控制器2，参数/模块1 |
| 543 Predator_Gun | semi, scene | StealthOnReloadPressed, PredatorGunController, VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #216, #220, #215, #217, #219, #228, #232, #221 | `gun:543`，49格；控制器3，参数/模块2 |
| 544 Armored_B_Gun | auto | ArmoredGunModifier | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219 | `gun:544`，49格；控制器1，参数/模块1 |
| 545 Armored_A_Gun | auto | ArmoredGunModifier | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219 | `gun:545`，49格；控制器1，参数/模块1 |
| 546 Sprun_Gun | auto | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:546`，49格；控制器0，参数/模块2 |
| 550 Shovel_Gun | semi, multi, scene | SpawnObjectOnReloadPressed, AkGameObj, ShovelGunModifier | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #218, #219, #228 | `gun:550`，49格；控制器3，参数/模块5 |
| 551 Crown_Of_Guns | auto, multi, synergy | TransformGunSynergyProcessor, VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #216, #220, #215, #217, #218, #219, #221 | `gun:551`，49格；控制器2，参数/模块7 |
| 562 Tachyon_Gun | auto | GunIdleVFX | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #227 | `gun:562`，49格；控制器1，参数/模块2 |
| 563 Exotic_Gun | semi | OrbitalSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219 | `gun:563`，49格；控制器1，参数/模块1 |
| 566 Rad_Gun | semi, multi, synergy | TransformGunSynergyProcessor, AkGameObj | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219 | `gun:566`，49格；控制器2，参数/模块7 |
| 574 Wonderboy | semi, melee | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #223, #217, #219, #215 | `gun:574`，49格；控制器0，参数/模块1 |
| 576 Uberbot_Gun_Hand | auto, synergy | DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色1/掉落1/敌用0 | #216, #220, #215, #217, #219, #225 | `gun:576`，49格；控制器1，参数/模块3 |
| 577 Recharge_Gun | semi | RechargeGunModifier | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:577`，49格；控制器1，参数/模块5 |
| 593 Voidcore_Rocket_Launcher | burst, scene | HoveringGunSynergyProcessor, HoveringGunSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219, #226, #218 | `gun:593`，49格；控制器2，参数/模块1 |
| 594 Moon_Crown | auto, multi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #215, #219, #221 | `gun:594`，49格；控制器0，参数/模块5 |
| 595 Life_Orb_Gun | multi, beam | LifeOrbGunModifier | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #222, #229 | `gun:595`，49格；控制器1，参数/模块4 |
| 596 Teapot_Gun | semi, scene | AuraOnReloadModifier | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #219, #228 | `gun:596`，49格；控制器1，参数/模块1 |
| 597 Planet_Gun | semi | VolleyReplacementSynergyProcessor, GunParticleSystemController, OrbitalSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #227 | `gun:597`，49格；控制器3，参数/模块5 |
| 598 Big_Giant_Head_Gun | auto | VolleyModificationSynergyProcessor, ScareEnemiesModifier | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #216, #220, #215, #219, #221 | `gun:598`，49格；控制器2，参数/模块4 |
| 599 Bubble_Blaster | auto, charge | PushNearbyProjectilesOnReloadModifier, MaxNumberAliveModifier | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #219, #217, #221 | `gun:599`，49格；控制器2，参数/模块4 |
| 601 Big_Shotgun | semi, multi | BigShotgunController, VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #219, #230, #221 | `gun:601`，49格；控制器2，参数/模块18 |
| 602 Gunner | semi | GunnerGunController | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219 | `gun:602`，49格；控制器1，参数/模块1 |
| 603 Lamey_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色1/掉落0/敌用0 | #220, #215, #217, #219 | `gun:603`，49格；控制器0，参数/模块2 |
| 604 Slinger_Gun | semi | FireOnReloadSynergyProcessor | 静态来源已绑定；未原生获得；角色1/掉落0/敌用0 | #220, #215, #217, #219 | `gun:604`，49格；控制器1，参数/模块2 |
| 608 Mutant_TechArm | beam | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #222 | `gun:608`，49格；控制器0，参数/模块1 |
| 609 Rubeadyne_Rifle | auto | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:609`，49格；控制器0，参数/模块1 |
| 610 Wood_Beam | beam | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #222 | `gun:610`，49格；控制器0，参数/模块1 |
| 611 AK-47_Island | auto | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219, #225 | `gun:611`，49格；控制器0，参数/模块1 |
| 612 Samus Arm (Wave) | multi, charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #217, #219, #221 | `gun:612`，49格；控制器0，参数/模块8 |
| 613 Samus Arm (Ice) | charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #217, #219, #221 | `gun:613`，49格；控制器0，参数/模块3 |
| 614 Samus Arm (Plasma) | charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #217, #219, #221 | `gun:614`，49格；控制器0，参数/模块3 |
| 615 Samus Arm (Hyper) | charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #217, #219, #221 | `gun:615`，49格；控制器0，参数/模块3 |
| 616 Nailbat_Gun | multi, charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #217, #219, #221 | `gun:616`，49格；控制器0，参数/模块11 |
| 617 Mega Buster (Quick) | charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #219, #220, #217, #221, #215 | `gun:617`，49格；控制器0，参数/模块3 |
| 618 Mega Buster (Flash) | charge, instant | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #219, #220, #217, #221, #215 | `gun:618`，49格；控制器0，参数/模块3 |
| 619 Mega Buster (Metal) | charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #219, #220, #217, #221, #215 | `gun:619`，49格；控制器0，参数/模块3 |
| 620 Mega Buster (Leaf) | charge | MultiTemporaryOrbitalSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #219, #220, #217, #221, #215 | `gun:620`，49格；控制器1，参数/模块3 |
| 621 Mega Buster (Heat) | charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #219, #220, #217, #221, #215 | `gun:621`，49格；控制器0，参数/模块3 |
| 622 Mega Buster (Bubble) | auto, multi, charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #219, #220, #217, #221, #215 | `gun:622`，49格；控制器0，参数/模块6 |
| 623 Mega Buster (Air) | charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #219, #220, #217, #221, #215 | `gun:623`，49格；控制器0，参数/模块3 |
| 624 Mega Buster (Crash) | charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #219, #220, #217, #221, #215 | `gun:624`，49格；控制器0，参数/模块3 |
| 626 Resourceful_Rat_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219 | `gun:626`，49格；控制器0，参数/模块2 |
| 647 Chamber_Gun_Castle | semi, progression | ChamberGunProcessor | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #218, #222 | `gun:647`，49格；控制器1，参数/模块2 |
| 648 Circle_Gun | semi, multi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218, #224 | `gun:648`，49格；控制器0，参数/模块8 |
| 649 Upper_Case_R | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #219, #224 | `gun:649`，49格；控制器0，参数/模块3 |
| 650 PaydayShoot_Shotgun | semi, multi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用1 | #220, #215, #217, #219, #235 | `gun:650`，49格；控制器0，参数/模块8 |
| 651 Knav3_Alt | semi | AkGameObj | 静态来源已绑定；未原生获得；角色1/掉落0/敌用0 | #220, #215, #217, #219, #218 | `gun:651`，49格；控制器1，参数/模块1 |
| 652 SNS_Alt | semi | 通用Gun | 静态来源已绑定；未原生获得；角色1/掉落0/敌用0 | #220, #215, #217, #219, #218 | `gun:652`，49格；控制器0，参数/模块1 |
| 656 Glaive | charge | VolleyModificationSynergyProcessor | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #216, #220, #219, #221, #215 | `gun:656`，49格；控制器1，参数/模块3 |
| 657 Chamber_Gun_Oubliette | semi | FireOnReloadSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:657`，49格；控制器1，参数/模块1 |
| 658 Chamber_Gun_Forge | multi, beam | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #219, #222 | `gun:658`，49格；控制器0，参数/模块6 |
| 659 Chamber_Gun_Catacomb | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:659`，49格；控制器0，参数/模块1 |
| 660 Chamber_Gun_Gungeon | semi, multi | AkGameObj, GunExtraSettingSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219 | `gun:660`，49格；控制器2，参数/模块8 |
| 668 Resourceful_Rat_Enemy_Gun | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用1 | #220, #215, #217, #219, #235 | `gun:668`，49格；控制器0，参数/模块2 |
| 670 HighDragonbreath_Machine_Gun | auto | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219 | `gun:670`，49格；控制器0，参数/模块1 |
| 671 Radiation_Laser_Synergy | beam | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #219, #222 | `gun:671`，49格；控制器0，参数/模块1 |
| 672 Elephant_Gun_Synergy | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218 | `gun:672`，49格；控制器0，参数/模块3 |
| 673 Uzi_Synergy | auto, synergy | DualWieldSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219, #225 | `gun:673`，49格；控制器1，参数/模块1 |
| 674 Pea_Shooter_Synergy | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:674`，49格；控制器0，参数/模块1 |
| 675 Dueling_Pistol_Synergy | semi | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221 | `gun:675`，49格；控制器1，参数/模块2 |
| 676 Bowcaster_Synergy | burst | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #219, #221 | `gun:676`，49格；控制器1，参数/模块2 |
| 677 Dragonbreath_Machine_Gun_Kaliber | auto | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219 | `gun:677`，49格；控制器0，参数/模块1 |
| 678 Blunderbuss_Synergy | multi, charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #217, #218, #219, #221 | `gun:678`，49格；控制器0，参数/模块23 |
| 679 Snowball_Launcher_Synergy | semi, multi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #215, #217, #219 | `gun:679`，49格；控制器0，参数/模块5 |
| 680 Swordgun_Synergy | burst | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221 | `gun:680`，49格；控制器0，参数/模块1 |
| 681 38_special_Synergy | semi | AkGameObj | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218, #225 | `gun:681`，49格；控制器1，参数/模块1 |
| 682 Rusty_Goop_Gun_Synergy | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218 | `gun:682`，49格；控制器0，参数/模块1 |
| 683 Plasma_Rifle_Synergy | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #228 | `gun:683`，49格；控制器0，参数/模块1 |
| 684 M1_Synergy | semi, scene | StealthOnReloadPressed | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218, #228 | `gun:684`，49格；控制器1，参数/模块1 |
| 685 Thompson_Synergy | auto | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219 | `gun:685`，49格；控制器0，参数/模块1 |
| 686 Sailgun_Synergy | charge | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #217, #218, #219, #221, #215 | `gun:686`，49格；控制器1，参数/模块3 |
| 687 Crestfallen_Gun_Synergy | semi | HollowGunModifier, AkGameObj | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:687`，49格；控制器2，参数/模块1 |
| 688 Banana_Gun_Synergy | charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #217, #219, #221 | `gun:688`，49格；控制器0，参数/模块2 |
| 689 Tentacle_Gun_Kaliber | beam | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #219, #222 | `gun:689`，49格；控制器0，参数/模块1 |
| 690 Klobb_Synergy | auto, synergy | DualWieldSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218, #225 | `gun:690`，49格；控制器1，参数/模块3 |
| 691 Molotov_Cocktail_Launcher_Synergy | semi | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221 | `gun:691`，49格；控制器1，参数/模块2 |
| 692 Nailgun_Synergy | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218 | `gun:692`，49格；控制器0，参数/模块1 |
| 693 BulletBow_Synergy | charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #217, #218, #219, #221 | `gun:693`，49格；控制器0，参数/模块3 |
| 694 Bigiron_Synergy | semi | VolleyReplacementSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218 | `gun:694`，49格；控制器1，参数/模块4 |
| 695 HLD_Gun_Synergy | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:695`，49格；控制器0，参数/模块1 |
| 696 Pulse_Handgun_Synergy | auto | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221 | `gun:696`，49格；控制器1，参数/模块2 |
| 697 Electric_Rifle_Synergy | semi, synergy | DualWieldSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219, #225 | `gun:697`，49格；控制器1，参数/模块1 |
| 698 Burning_Hand_Synergy | semi | BurningHandModifier | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #219, #220, #215 | `gun:698`，49格；控制器1，参数/模块1 |
| 699 E12_Blaster_Rifle_Synergy | auto | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:699`，49格；控制器0，参数/模块1 |
| 700 Cactus_Synergy | auto | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221 | `gun:700`，49格；控制器1，参数/模块2 |
| 701 Crystal_Gun_Synergy | auto | AkGameObj, VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221 | `gun:701`，49格；控制器2，参数/模块2 |
| 702 Electric_Guitar_Gun_Synergy | auto, multi, scene | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #228 | `gun:702`，49格；控制器0，参数/模块4 |
| 703 Beehive_Synergy | auto | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #219 | `gun:703`，49格；控制器0，参数/模块1 |
| 704 Trash_Gun_Synergy | semi, sequence, deplete | SpawnItemOnGunDepletion | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:704`，49格；控制器1，参数/模块1 |
| 705 Flash_Raygun_Synergy | semi | FireOnReloadSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #219 | `gun:705`，49格；控制器1，参数/模块1 |
| 706 Flare_Gun_Synergy | semi | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221 | `gun:706`，49格；控制器1，参数/模块2 |
| 707 Minigun_Synergy | auto, synergy | DualWieldSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219, #225 | `gun:707`，49格；控制器1，参数/模块1 |
| 708 Twin_Energy_Blaster_Synergy | semi, multi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221 | `gun:708`，49格；控制器0，参数/模块4 |
| 709 Fish_Barrel_gun_Synergy | semi | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221 | `gun:709`，49格；控制器1，参数/模块3 |
| 710 FreezeRay_Synergy | beam | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #222 | `gun:710`，49格；控制器0，参数/模块1 |
| 711 Zapper_Synergy | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:711`，49格；控制器0，参数/模块1 |
| 712 Raiden_Laser_Synergy | auto, multi, beam | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #219, #222, #215 | `gun:712`，49格；控制器0，参数/模块4 |
| 713 moonrakerLaser_Synergy | beam | OrbitalSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #219, #222 | `gun:713`，49格；控制器1，参数/模块1 |
| 714 Plasma_Cell_Gun_Synergy | auto | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:714`，49格；控制器0，参数/模块1 |
| 715 H4MMER_Synergy | auto | FireOnReloadSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219 | `gun:715`，49格；控制器1，参数/模块1 |
| 716 AWP_Synergy | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219 | `gun:716`，49格；控制器0，参数/模块1 |
| 717 Cerebral_Bore_Synergy | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #215, #217, #219 | `gun:717`，49格；控制器0，参数/模块3 |
| 718 Polar_Star_Synergy | auto, multi | GunTierController | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219 | `gun:718`，49格；控制器1，参数/模块11 |
| 719 Bomb_Gun_Synergy | charge | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #217, #219, #221, #215 | `gun:719`，49格；控制器1，参数/模块4 |
| 720 Proton_Pack_Beam_Synergy | multi, beam | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #219, #222 | `gun:720`，49格；控制器0，参数/模块4 |
| 721 boltRifle_Synergy | semi, scene | HoveringGunSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219, #226, #222 | `gun:721`，49格；控制器1，参数/模块1 |
| 722 Pitchfork_Synergy | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #219, #220, #215 | `gun:722`，49格；控制器0，参数/模块1 |
| 723 Box_Rocket_Synergy | semi, synergy | DualWieldSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #225, #218 | `gun:723`，49格；控制器1，参数/模块1 |
| 724 Future_Assault_Rifle_Synergy | auto | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219, #221 | `gun:724`，49格；控制器1，参数/模块2 |
| 725 Eyeball_Gun_Synergy | semi | ExoticSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #215, #217, #219, #218 | `gun:725`，49格；控制器1，参数/模块1 |
| 726 AKey-47_Synergy | auto | InfiniteAmmoSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219 | `gun:726`，49格；控制器1，参数/模块1 |
| 728 Gunderfury_LV_50 | auto | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221, #227 | `gun:728`，49格；控制器1，参数/模块2 |
| 729 Gunderfury_LV_60 | auto | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221, #227 | `gun:729`，49格；控制器1，参数/模块4 |
| 730 Gunderfury_LV_40 | semi | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221, #227 | `gun:730`，49格；控制器1，参数/模块2 |
| 731 Gunderfury_LV_30 | semi | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221, #227 | `gun:731`，49格；控制器1，参数/模块2 |
| 732 Gunderfury_LV_10 | semi, multi, progression | VolleyModificationSynergyProcessor, GunderfuryController | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219, #221, #227 | `gun:732`，49格；控制器2，参数/模块15 |
| 733 Gunderfury_LV_20 | auto | VolleyModificationSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221, #227 | `gun:733`，49格；控制器1，参数/模块2 |
| 734 Mimic_Gun | semi, deplete | MimicGunController | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218, #234 | `gun:734`，49格；控制器1，参数/模块1 |
| 736 Phoenix_Synergy | semi, multi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218 | `gun:736`，49格；控制器0，参数/模块4 |
| 737 Shieldmet_Gun_Synergy | auto, scene | InfiniteAmmoSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #228, #224 | `gun:737`，49格；控制器1，参数/模块1 |
| 738 Lower_Case_r_synergy | burst, sequence | AlphabetSoupSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218 | `gun:738`，49格；控制器1，参数/模块14 |
| 739 Ant_Gun_Synergy | semi, scene | HoveringGunSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #226 | `gun:739`，49格；控制器1，参数/模块7 |
| 740 Saw_Gun_Synergy | semi, synergy | DualWieldSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218, #225 | `gun:740`，49格；控制器1，参数/模块1 |
| 741 Eyeball_Head_Synergy | semi | ScareEnemiesModifier | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #215, #219, #224 | `gun:741`，49格；控制器1，参数/模块1 |
| 742 Jet_Engine_Synergy | auto, scene | VolleyModificationSynergyProcessor, HoveringGunSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221, #226 | `gun:742`，49格；控制器2，参数/模块3 |
| 743 Rad_Gun_Synergy | semi, multi | AkGameObj | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:743`，49格；控制器1，参数/模块7 |
| 744 Origami_Gun_Synergy | semi | VolleyModificationSynergyProcessor, AmbientProjectileSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #221 | `gun:744`，49格；控制器2，参数/模块4 |
| 745 Ice_Breakers_Gun_Synergy | semi, synergy | TransformGunSynergyProcessor, AkGameObj | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #218, #219 | `gun:745`，49格；控制器2，参数/模块4 |
| 747 Space_Turtine_Turtle_Gun | auto | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用1 | #220, #215, #217, #218, #219, #235 | `gun:747`，49格；控制器0，参数/模块1 |
| 748 Sunlight_Spear | charge | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #216, #219, #220, #221 | `gun:748`，49格；控制器0，参数/模块2 |
| 749 Crossbow_Shotgun_Synergy | semi, multi | VolleyReplacementSynergyProcessor | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:749`，49格；控制器1，参数/模块8 |
| 750 desertEagle_synergy | charge | PierceProjModifier | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #217, #218, #219, #221 | `gun:750`，49格；控制器1，参数/模块3 |
| 751 Magnum_Titan | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用3 | #220, #215, #217, #219, #218, #235 | `gun:751`，49格；控制器0，参数/模块1 |
| 752 Bro West Revolver Nome | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218 | `gun:752`，49格；控制器0，参数/模块1 |
| 753 Bro West Revolver Tuco | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218 | `gun:753`，49格；控制器0，参数/模块1 |
| 754 Bro West Revolver Angel | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218 | `gun:754`，49格；控制器0，参数/模块1 |
| 755 Evo_Gun_001 | semi, progression | EvolverGunController | 静态来源已绑定；未原生获得；角色0/掉落2/敌用0 | #220, #215, #217, #219, #222 | `gun:755`，49格；控制器1，参数/模块1 |
| 756 Evo_Gun_002 | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #215, #217, #219 | `gun:756`，49格；控制器0，参数/模块1 |
| 757 Evo_Gun_003 | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:757`，49格；控制器0，参数/模块1 |
| 758 Evo_Gun_004 | semi, multi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:758`，49格；控制器0，参数/模块5 |
| 759 Evo_Gun_005 | beam | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #222 | `gun:759`，49格；控制器0，参数/模块1 |
| 760 Evo_Gun_006 | auto, deplete | OnGunDamagedModifier | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #216, #220, #215, #219 | `gun:760`，49格；控制器1，参数/模块1 |
| 761 Kthuliber_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #218, #219 | `gun:761`，49格；控制器0，参数/模块1 |
| 762 Finished_Gun | semi | 通用Gun | 静态来源已绑定；未原生获得；角色0/掉落1/敌用0 | #220, #215, #217, #219, #218 | `gun:762`，49格；控制器0，参数/模块1 |
| 763 Chamber_Gun_Hell | beam | AkGameObj | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #218, #219, #222 | `gun:763`，49格；控制器1，参数/模块1 |
| 806 Chamber_Gun_Abbey | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219 | `gun:806`，49格；控制器0，参数/模块2 |
| 807 Chamber_Gun_Mine | auto | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215 | `gun:807`，49格；控制器0，参数/模块2 |
| 808 Chamber_Gun_Rat | semi | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #219 | `gun:808`，49格；控制器0，参数/模块1 |
| 809 SPMA1_Alt | semi | 通用Gun | 静态来源已绑定；未原生获得；角色1/掉落0/敌用0 | #220, #215, #217, #218, #219 | `gun:809`，49格；控制器0，参数/模块1 |
| 810 Rusty_Sidearm_Alt | semi | 通用Gun | 静态来源已绑定；未原生获得；角色1/掉落0/敌用0 | #220, #215, #217, #219, #218 | `gun:810`，49格；控制器0，参数/模块1 |
| 811 Dart_Gun_Alt | semi | 通用Gun | 静态来源已绑定；未原生获得；角色1/掉落0/敌用0 | #220, #215, #219 | `gun:811`，49格；控制器0，参数/模块1 |
| 812 Robot_Gunhand_Alt | semi, synergy | DualWieldSynergyProcessor | 静态来源已绑定；未原生获得；角色1/掉落0/敌用0 | #216, #220, #215, #217, #219, #225 | `gun:812`，49格；控制器1，参数/模块1 |
| 813 Blasphemy_Alt | semi, melee | 通用Gun | 静态来源已绑定；未原生获得；角色1/掉落0/敌用0 | #220, #217, #223, #219, #215 | `gun:813`，49格；控制器0，参数/模块1 |
| 816 Baretta_Tranq | semi | GunWeaponPanelSpriteOverride | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #215, #217, #219, #218, #224 | `gun:816`，49格；控制器1，参数/模块10 |
| 819 Glass_Cannon _Synergy | charge | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #219, #221 | `gun:819`，49格；控制器0，参数/模块2 |
| 823 Chamber_Office_Gun | beam | 通用Gun | 合法获取未证实；不因负quality删除；角色0/掉落0/敌用0 | #220, #222 | `gun:823`，49格；控制器0，参数/模块3 |

## 验证与避让

- 所有379资源、57控制器类型、逐行49格、N/A理由、候选票关闭条件和引用路径已由生成器结构校验；结构完整不等于产品通过。
- 本轮只新增本目录。未改tests/RealPlayBashelliskPressure.cs、tests/RealPlayProjectileInstance.cs及bashellisk-side-wave.json；其他扫描与未跟踪工具不动。
- 不提交/推送是本轮用户要求。Gitea票面与本地未提交探索材料分开记录，不声称已进入origin/main。
