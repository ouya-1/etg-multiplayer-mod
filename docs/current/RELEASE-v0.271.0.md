# v0.271.0 测试版 — 2026-11-13

> 本版累计覆盖 **v0.151.0 到当前已接受主线**的中间会话，不只包含今天的修复。新增实现、局部实测、仅离线检查和已知失败分别说明。发布不是“全部同步完成”或稳定版承诺。

## 下载与安装

| 包 | 用途 |
|---|---|
| [full.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.271.0/full.zip) | Windows x64整包，含BepInEx、Doorstop、联机插件及原生桥，解压到游戏根目录 |
| [EtG-Multiplayer-v0.271.0.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.271.0/EtG-Multiplayer-v0.271.0.zip) | 已有运行环境的插件升级包，根目录DLL放入`BepInEx/plugins/` |

- 插件 **0.271.0**；玩法内包wire byte **255**；接纳兼容代 **271**。**所有联机端一起升级到0.271.0**，不能与v0.151.0或其他兼容代混用，不能只看wire byte255判断兼容。
- 当前源：`4da3863cd456ae1335c060fffdec2477807c7bf0`；累计起点：`v0.151.0@a6b4111103817348d1b7cee723641901bd6ad894`。不移动旧标签。
- 用户已暂停后续合并。本版止于原PR528；**不含待合PR530/532/535/482/477、PR912及未完成#914候选**。
- 更新前退出游戏，将旧联机DLL备份到插件目录外，避免同时加载两份。整包解压到与`EtG.exe`同级的目录，不是源码目录；已有自定义加载器环境优先用插件包，保留个人配置、存档与无关插件。
- 回滚：恢复旧DLL和配套依赖，各端一起回到同一旧版本。启动后核对角标版本，F9打开联机面板。
- 运行库/加载器/原生桥沿用上一实际发行v0.151.0整包；BepInEx5.4.22、桥ABI4/buildId2026092801及第三方许可保留。未重新编译原生桥，不声称本轮Steam实测。
- 本次发布**不自动替换本机正式插件**，不启动游戏、不操作存档或个人配置。包中不含游戏本体、游戏程序集/资源、个人数据、凭据或Steam SDK头文件；不新增哈希清单或源码身份回执。

## 相比上次，主要修复和新增了什么

### 小怪、Boss和特殊场景

- **小怪子动画/死亡附属物/形态（#369/#370/#371）**：补合法零号死亡碎片捕获与后续迟发归属、挂点和形态回归。原票分别23/23、11/11、10/10收口；子动画已有16,470对STRICT同seq证据，形态9项迁移15–109ms/0xD4配对39对。适用性与量具纠正不冒充新功能，各票收口不等全族战斗终验。
- **Boss补充通道（#318）**：补枪龙死亡音效/骨屑、房间customAmbient镜像、Beholster等部件黑化材质；舱盖/pop和可见排气按原票6/6收口。原204条排气统计差属于隐藏时段复算，黑化血条原版N/A，不宣传成新增血条修复。
- **死亡根位移（#412）**：死亡演出期持续沿0x87同步身体位置，由低频改为每帧发送；原票2/2回归。记录中die帧最差偏差1.350→0.425，终点0.037；不是只补最后一帧。
- **掉坑复活（#413）**：按原生顺序恢复安全落点、fall/碰撞/翻滚/矿车状态，清临时燃烧且保Curse/装备。主机受害者局部链已验证，客机受害者倒地上行仍有缺证，不能宣传整条四端复活通过。
- **具名VFX与音效（#368/#87/#91/#372）**：Boss PlayVfx进入既有通道，Mine Flayer三池按调用点跨端取证；补敌人脚本直调音效、死亡身体音频身份/短租约，修死亡材质克隆造成通道沉默。调用数/局部音频读数不代全部听感与粒子像素。
- **鼠王（#94/#95）**：新增0xD6对白及钻地死亡专用重放；机甲TailGun/Radome纳入子件镜像并补死亡资源。对白/钻地、部件同序、机甲→Punchout/退出归还镜头输入有局部原生证据，非完整多人拳击导演验收。
- **普通/高级枪龙入场与幼龙（#93/#613）**：修入场替身采样错对象/不可见；合体幼龙按附属飞行体承载，不再找不存在的AIActor，主机可接管远端持有者的原生转换。材质/退役及远端转换有局部证据；#613仍2/3，离房换层和四人缺证，已撤回的ENDS防残留不计作本版修复。
- **身体深度与死亡材质（#612/#623）**：普通敌人带主机HeightOffGround及trimmed深度位；RoarDummy override放到tick最后写，避免死亡淡入alpha被覆盖。原票各3/3有限回归，影子像素failed measurement保留；后续材质顺序修复确已在本版累计源码中。
- **Past场景（#619–#622）**：修客机复用已销毁view的NRE、重建几何、空shader坏材质及credits UI未就绪异常；补产品Past场景键的过场锁识别。Pilot保星空Quad、按collection解析/加载图集、补巨舰激光发光参数与Timefall资源；队友飞船保层级/深度/调色板，按主机动画并接入双向射击。Robot/Bullet修血条列表、入场门及收尾；读错对象和等待条件更正属于夹具，不冒充新产品功能。
- **Door Lord（#617）**：门场景镜像与逐位源kind已合，combat门像素有预登记WINDOW局部证据；入场仍缺。EyeFireParent原生inactive不播属于误报纠正，不说修了客机Eye Fire。

### 11月11日至本版的主线整合

下列是正常融合旧候选、保已有主线后纳入本版的增量；主要做了编译/离线机制检查与限定静态核验，**没有在本版重新跑全部实机**。

- **连接、大厅与兼容**：LAN地址族和CLI、首层UDP准入与恢复句柄、阶段心跳和入席等待、前厅孤立快捷残留/F9集结显示及大厅门单遍处理；接纳兼容号改用整数，内包保持byte255（#750/#754/#771/#784/#790/#793/#796/#802/#806/#810/#815/#840）。
- **弱网播放与投递**：死亡宽限到期、稳定播放时间/游标单调、子动画迟到缓存、弹丸迟到接收、Legacy逐消息投递；首枪表现、音频冷scope首条捕获、位置帧和满窗退休终点（#747/#749/#826/#828/#829/#841/#868/#898/#899/#906）。
- **属性、Goop与环境**：属性镜像收敛、玩家mesh租约稳定、Goop删除重放与暂拒尾请求/拒绝安装释放旧组装、双wire和环境Alive/乱序/resource复用维护（#837/#848/#849/#851/#852/#853/#857/#858/#874/#875/#884/#892）。这些条目中仍有PARTIAL/缺证；#860仅三删除交错诊断，功能未修。
- **幽灵链**：设计/输入屏蔽、形态、探索、伤害、射击和生命周期候选整合（#466/#469/#473/#481/#487/#501）。原生失败和跨间接域未验不被闭票洗掉。
- **复活与个人控制**：本人选枪/暂停菜单不贡献网络全局慢速，Boss同房免费复活、宝箱/友情饼/英雄/Clone及枪魂相关路径整合；本人续局选角不再收新局费用（#419/#420/#521/#548/#558/#564/#579/#588/#604/#494）。各路径仅按本票边界，不扩任意恢复或免费复活承诺。
- **物品与神龛**：Spice共享污染、水弹奖励、老者合作拒赠、魔眼配方、彩虹选择、金币/红心转换和元币领取补偿、普通主动拒绝及领取重置/补弹；玻璃/弹药/Peace/YV/普通神龛成功声光与爆炸/护甲/尘效等增量（#529/#534/#555/#560/#565/#572/#628/#677/#682/#685/#693/#700/#706/#745/#751/#757/#758/#763/#766/#769/#830）。真实持久化、像素和部分神龛前置仍缺证。
- **个人统计与地图**：普通终局死亡本人统计、普通Frifle猎杀、石柱整组资格、普通击杀累计以及共享本层地图知识（#486/#492/#512/#506/#583）。共享资格/本次+1而非复制主机历史；本人任务、原数值/领奖及存档结构不擅改，持久化未验。
- **其他表现**：同伴翻转/鲁特增益、Rage脸谱/黑烟、眩晕星环/绿火/奶酪晶体/径向减速、活弹尾迹/立方体、锻造锤/抓手遣返、镜子/桶破裂/吊灯/引信与爆炸尾段、Bello商店反应、个人撤离和最终结算等已纳入（#423/#425/#430/#432/#434/#436/#440/#442/#446/#448/#450/#452/#456/#495/#510/#513/#517/#537/#539/#541/#551/#568/#581/#596/#608/#664/#668）。具体未验范围保原票，不由名称保证整个机制完成。

## 夹具、工具与证据进展（不冒充产品修复）

- 真实目标/资源、同刻截图与STRICT/WINDOW分开、Cecil只读、故障负控及源绑定离线测试均继续补齐；撤回恒真/空读数/时刻错配造成的旧绿结论，失败不改成功。
- PR715合入20个旧候选并保原提交；旧92入口轮含32项baseline失败与Arc夹具新增失败，后续仅限定修桩/重检，不是92项全绿。PR716是夹具与证据收尾。
- LAN、兼容接纳、构建入口及中文导航有工具维护；常见旧checker哈希要求冲突仍BLOCKED，执行来源如实区分main非编辑者/独立执行者，不把静态核当测试。
- 本版发行编译：466源、63嵌入素材、18引用、编译exit0；100警告为构建摘要，不称零警告。打包检查只验证ZIP流、安装布局、版本/兼容/资源与依赖元数据，不是安装、启动、Steam或产品验收。

## 已知问题与验收边界

- 全部玩家可见同步仍未完成；#332总表仍8/33（+0）。小怪三票和#318按各自原清单收口，不代表全族战斗/全Boss死亡生命周期通过。
- #620 Marine Past仍2/3：雾半径m24未过，End早于排队Mesh和终局仍有缺证；旧“3/3/通道完整”已撤回。#436已有A结算1/B0记录，不能拿发布/闭票代双端结算通过。
- #613离房换层/四人，#614–#616末项、#618 R&G路线、#610真实MINI_BOSS入口、#611渐铺Goop、#609完整死亡爆炸、#625多人拳击/Coop Past组织仍有缺证或未完成。
- #182粒子散布残差80.6%未归因；#194 DynaM80 0xC6有sent40/rx24，仅1/2。旧Spectre、Keybullet、黑化血条/图不可复查等失败记录不删除，不把后来不同子范围的收口冒成旧窗口通过。
- **#860 Goop三删除交错诊断仍48/3 FAILED，功能未修**；#853/#875/#884等仍PARTIAL，弱网#887/#892仍有未勾项。诊断代码已合不等问题消失。
- 幽灵旧Hero4/D6失败、枪魂/恢复/持久化边界、若干神龛的原S2/来源缺证保留。发布不增加任何票的实机勾选，行政关闭不代验收。
- 真实公网Steam、异地四人、正常难度连续全流程及全Boss像素/死亡生命周期未在**此0.271.0组合**重新验收；此前局部原生窗口只证明各自场景与判据。
- 本轮不实机、不安装/启动、不永久部署、不操作玩家存档；原生桥沿旧实际发行，未重新Steam实测。

## 完整合入索引

完整first-parent合入索引及PR715二十原候选的主题附录随包提供；这里只作为累计范围可核对导航，不把合并数量作完成率。

### PR715纳入的二十个原候选

原入口均由整合PR715保提交纳入main，部分原PR平台状态是closed/merged=false，不能写成原PR直接合并。该批原证据含STATIC/Parse/PrepareOnly、局部CLR/IL以及后续失败/修桩，不代实机。

| 原PR | 关联与产品主题 |
|---|---|
| #416 | refs #415：死灵法师召唤选址复用目标客机视口 scope |
| #422 | refs #421：钥匙/Chance 子弹开跑复用目标客机视口和逃跑身体 |
| #428 | refs #420：个人选枪取消网络慢速贡献，按本次登记配对收尾 |
| #439 | refs #438：已冻结客机接收主机新版结算，保整表单次校验 |
| #445 | refs #444：恢复选枪按初始化通知，保留节拍器连杀 |
| #455 | refs #454：客机 Arc 榴弹落点准星随副本退休，两处原生清理接线 |
| #463 | refs #459 挑战揭示仅去自身慢速，保留原生个人UI（协议151） |
| #489 | refs #485：魔法子弹/Killithid远程落点复用目标客机视口 |
| #702 | refs #701：挑战神龛按房内存活队员续战（44行实码） |
| #523 | refs #520 客机Coolness进入共同清房奖励（未编译、未实机） |
| #549 | refs #545 单向门压板终态与后续首次触碰消费（未编译/未实机） |
| #578 | refs #576 保留受损Major首次失败回放，原重试条件单行修复（未编译/未实机） |
| #586 | refs #585 宝箱出生无敌期HP回放不再假成功（未编译/未实机） |
| #589 | refs #587 棺材可推门交还原生延迟，移除两处强开（未编译/未实机） |
| #594 | refs #592 保留火箭原生爆炸队列配置（未编译/未实机） |
| #602 | refs #601 恢复敌人受击与死亡声的CHR_Enemy选择（未编译/未实机） |
| #606 | refs #603 无对象火状态保留配对空槽，独立清毒图标（未编译/未实机） |
| #656 | refs #654 弹丸爆炸真实scorch背景层（未编译/未实机） |
| #675 | refs #673 客机鼠王宝箱gold子动画（最小三行，原生未验） |
| #691 | refs #660 Macho Brace原两尘爆与池回调后最终摆位（原生未验） |

### 其余已合入主题缺口补充

- #851：[弱网][Goop] baseline-tail无缺口时过早消费请求，SDK暂拒后不再重试（原有限证据保留，实机未验）。
- #852：[弱网][Goop] 安装覆盖校验拒绝后停在Installing，自动补偿被自身busy门挡住（原有限证据保留，实机未验）。
- #500：[适配] Winchester射击房：远端区域事件不应接管别人的独立镜头（原有限证据保留，实机未验）。
- #517：[适配] Number 2：本地单人标志不能代表四人队伍只剩本人存活（原有限证据保留，实机未验）。
- #558：[适配] 枪魂私人尸包：本人失物不能进入四人公共掉落托管（原有限证据保留，实机未验）。

### 实际主线合入记录

下面覆盖本轮积压整合前后的103条平台PR合入和列出的专题合入；两次主线同步单列如下，不把同步当新产品功能。历史native/夹具过程已在前文分主题，不再逐行复制旧实验日志。

- `08ca6e18`：同步origin/main进入Boss整合分支（parents `a222fb63` / `5e83d57c`）。
- `6341c09c`：同步origin/main并保留#623材质顺序修复（parents `7402031c` / `59fab1a3`）。

```text
1f9047ad Merge pull request 'refs #506：原击杀累计融合当前主线（实机未验）' (#528) from fix/506-personal-enemy-kill-stat into main
b3f3b7be Merge pull request 'refs #512：原石柱猎杀融合当前主线（实机未验）' (#525) from fix/512-personal-statue-hunt into main
79325b03 Merge pull request 'refs #583：地图知识最新主线整合（实机未验）' (#915) from integ/map583-current-20261113 into main
389a29c3 Merge pull request 'refs #906：冷捕获当前主线整合（实机未验）' (#913) from integ/audio906-current-20261113 into main
1dcdd616 Merge pull request 'refs #899：满窗音频终点当前整合（实机未验）' (#910) from integ/audio899-current-20261113 into main
f71d23b0 Merge pull request 'refs #492：个人猎杀当前整合（实机未验）' (#908) from integ/hunt492-current-20261113 into main
887e1435 Merge pull request 'refs #898：音频位置帧当前整合（实机未验）' (#904) from integ/audio898-current-20261113 into main
5376beed Merge pull request 'refs #494：本人续局选角费当前整合（实机未验）' (#903) from integ/resume494-current-20261113 into main
b8e6e8ad Merge pull request 'refs #892：灯光复用当前主线整合（实机未验）' (#901) from integ/light892-current-20261113 into main
08252357 Merge pull request 'refs #887：存心事务当前主线整合（实机未验）' (#900) from integ/heart887-current-20261113 into main
6292cce6 Merge pull request 'refs #486：普通终局死亡统计当前主线整合（实机未验）' (#897) from integ/death486-current-20261113 into main
a71a1db4 Merge pull request 'refs #860：当前主线三删除交错诊断（功能未修）' (#894) from integ/goop860-current-20261113 into main
3837882d Merge pull request 'refs #751：金币双前缀入口当前主线整合（离线已检）' (#893) from integ/coin751-current-20261113 into main
2290e8bd Merge pull request 'refs #884：援军复用当前主线整合（PARTIAL）' (#890) from integ/reinforcement884-current-20261113 into main
939d8b96 Merge pull request 'refs #853：Goop前缀当前主线整合（PARTIAL）' (#889) from integ/goop853-current-20261113 into main
816e6c4d Merge pull request 'refs #875：环境乱序当前主线整合（PARTIAL）' (#888) from integ/env875-current-20261113 into main
131a6a58 Merge pull request 'refs #464：魔眼共享配方当前主线整合' (#885) from integ/beholster464-current-20261113 into main
3628b5ed Merge pull request 'refs #501：幽灵S5当前主线组合整合' (#881) from integ/ghost501-current-20261113 into main
7f929a61 Merge pull request 'refs #487：幽灵S4当前主线组合整合' (#880) from integ/ghost487-current-20261113 into main
0cda694b Merge pull request 'refs #874：Alive事务当前主线组合整合' (#879) from integ/env874-current-20261113 into main
0cfc4810 Merge pull request 'refs #481：幽灵S1当前主线组合整合' (#878) from integ/ghost481-current-20261112 into main
fd7fd612 Merge pull request 'refs #868：首枪表现当前主线组合整合' (#876) from integ/weapon868-current-20261112 into main
814cd537 Merge pull request 'refs #851 #852：两Goop当前主线组合整合' (#873) from integ/goop851852-current-20261112 into main
f10f0212 Merge pull request 'refs #859：踢击音频当前主线组合整合' (#871) from integ/audio859-current-20261112 into main
943e55b2 Merge pull request 'refs #857 #858：双Wire当前主线组合整合' (#870) from integ/wire857858-current-20261112 into main
6f8d344c Merge pull request 'refs #473：幽灵S3当前融合组合整合' (#867) from integ/ghost473-current-20261112 into main
fa921829 Merge pull request 'refs #849：稳定玩家mesh租约当前组合整合' (#864) from integ/mesh849-current-20261112 into main
dc0e3b42 Merge pull request 'refs #848：Goop删除重放当前组合整合' (#861) from integ/goop848-current-20261112 into main
2c5e744a Merge pull request 'refs #840：入席等待接续当前组合整合' (#854) from integ/floor840-current-20261112 into main
1ba7082e Merge pull request 'refs #841：播放游标单调当前组合整合' (#850) from integ/playout841-current-20261112 into main
c53ab50d Merge pull request 'refs #837：属性镜像收敛当前组合整合' (#846) from integ/stats837-current-20261112 into main
b90d9283 Merge pull request 'refs #830：元货币撤除补偿当前组合整合' (#844) from integ/meta830-current-20261112 into main
b4272f92 Merge pull request 'refs #829：弹丸迟到接收当前组合整合' (#842) from integ/shot829-current-20261112 into main
a2ab3f60 Merge pull request 'refs #828：Legacy逐消息投递当前组合整合' (#839) from integ/legacy828-current-20261112 into main
de9cd89e Merge pull request 'refs #826：子动画迟到缓存当前组合整合' (#836) from integ/child826-current-20261112 into main
d8190f56 Merge pull request 'refs #466 refs #469：幽灵设计与输入屏蔽当前整合' (#833) from integ/ghost469-current-20261112 into main
5fe4cdd1 Merge pull request 'refs #470：老者合作拒赠当前主线整合' (#831) from integ/oldman470-current-20261112 into main
db5a4879 Merge pull request 'refs #629：普通Boss Rush付款原生提示当前整合' (#827) from integ/rush629-current-20261112 into main
5086228f Merge pull request 'refs #555：水弹共享奖励当前环境事务整合' (#825) from integ/demon555-current-20261112 into main
f9ce0e98 Merge pull request 'refs #655：Ark入口说明当前主线整合' (#824) from integ/ark655-current-20261112 into main
c414193c Merge pull request 'refs #815：首层UDP准入当前主线整合' (#823) from integ/firstload815-current-20261112 into main
1f8f0f15 Merge pull request 'refs #818：根开发导航当前主线整合' (#822) from integ/rootdev818-current-20261112 into main
da70805f Merge pull request 'refs #706：五具普通神龛成功声光当前261融合' (#821) from integ/standard706-current-20261112 into main
0536c82e Merge pull request 'refs #700：Peace YV成功声光当前261融合' (#817) from integ/reusable700-current-20261112 into main
7aa56902 Merge pull request 'refs #810：前厅孤立快捷残留当前261融合' (#816) from integ/orphans810-current-20261112 into main
bb55d570 Merge pull request 'refs #693：弹药神龛视听当前261融合' (#814) from integ/ammo693-current-20261112 into main
8f03149d Merge pull request 'refs #806：UDP恢复句柄当前261融合' (#812) from integ/udp806-current-20261112 into main
dcf49dab Merge pull request 'refs #682 refs #685：玻璃祈祷三声融合当前261' (#811) from integ/glass682-685-20261112 into main
d506f754 Merge pull request 'refs #608：实际冰桶引信火花融合当前261组合' (#808) from integ/608-fuse-20261112 into main
feadca71 Merge pull request 'refs #628：真实掉盔事件融合当前260组合' (#807) from integ/628-armor-20261112 into main
2b576c36 Merge pull request 'refs #802：文本字节计数融合当前259组合' (#805) from integ/802-text-20261112 into main
66a85185 Merge pull request 'refs #572：成功拾取闪光融合当前259组合' (#803) from integ/572-consumable-20261112 into main
1187bd92 Merge pull request 'refs #796：大厅门单遍融合当前258组合' (#801) from integ/796-gate-20261112 into main
6ca081fe Merge pull request 'refs #529：Spice258共享污染融合当前主线' (#800) from integ/529-spice-20261112 into main
838288ed Merge pull request 'refs #793：F9集结显示最新257组合' (#798) from integ/793-f9-20261112 into main
65224d89 Merge pull request 'refs #788：旧前厅退役保257当前组合' (#797) from integ/788-foyer-20261112 into main
7d2dfac6 Merge pull request 'refs #564：枪魂257当前主线组合整合' (#795) from integ/564-gunsoul-20261112 into main
bbed96dc Merge pull request 'refs #790：公共接纳兼容整数保内包255' (#791) from integ/790-compatibility-20261112 into main
1cc2c899 Merge pull request 'refs #784：CLI最新255主线组合整合' (#789) from integ/784-lan-cli-20261112 into main
0f1b4042 Merge pull request 'refs #418：共享手表FE通道最新整合' (#787) from integ/418-superhot-20261112 into main
d1f2554c Merge pull request 'refs #709：前厅A诊断最新组合整合' (#785) from integ/709-foyer-20261112 into main
5c0ec0f1 Merge pull request 'refs #521：Clone最新主线组合整合' (#783) from integ/521-clone-20261112 into main
3fee435b Merge pull request 'refs #771：LAN地址族最新主线整合' (#781) from integ/771-lan-family-20261111 into main
625160ae Merge pull request 'refs #604：Boss免费同房复活最新主线整合' (#780) from integ/604-boss-revival-20261111 into main
3b71e8ce Merge pull request 'refs #419：个人菜单最新主线整合' (#778) from integ/419-personal-pause-20261111 into main
9008f388 Merge pull request 'refs #588：宝箱复活最新主线整合' (#777) from integ/588-chest-revival-20261111 into main
db138af4 Merge pull request 'refs #766 #769：红心转换与霸权币领取整合' (#776) from integ/766-769-heart-meta-20261111 into main
be9410e9 Merge pull request 'refs #754：LAN入口拒绝最新主线整合' (#775) from integ/754-lan-entry-20261111 into main
ee0502e2 Merge pull request 'refs #579：最后倒地者英雄豁免最新主线整合' (#774) from integ/579-hero-sacrifice-20261111 into main
53457c1f Merge pull request 'refs #745：普通主动拒绝确认最新主线整合' (#773) from integ/745-active-rejection-20261111 into main
cd0352d2 Merge pull request 'refs #750 #757 #758 #763：连接阶段与拾取结果四票整合' (#772) from integ/750-757-758-763-network-pickups-20261111 into main
d960feb3 Merge pull request 'refs #747 #749：整合死亡宽限到期与稳定播放时间' (#765) from integ/747-749-runtime-20261111 into main
5679a338 Merge pull request 'refs #474 #534 #744：整合源箱退休、彩虹选择与API写入修复' (#760) from integ/474-534-744-loot-tools-20261111 into main
458b5d9a Merge pull request 'refs #440 #548：整合结算冻结用时与友情饼单目标复活' (#748) from integ/440-548-settlement-revival-20261111 into main
6db9c5fd Merge pull request 'refs #560 #565：整合火炬权威状态与玩家尘效' (#743) from integ/560-565-effects-20261111 into main
16ef5c3d Merge pull request 'refs #500 #517 #558：整合三路独立离线检查候选' (#742) from integ/500-517-558-parallel-20261111 into main
ede93740 Merge pull request 'refs #436：整合主机冻结首领总数与最终结算' (#741) from integ/436-settlement-bosses-20261111 into main
fa983545 Merge pull request 'refs #450：整合major原生伤害方向与标志' (#740) from integ/450-major-damage-20261111 into main
2495c5cc Merge pull request 'refs #541：整合个人撤离的留守保护与源房清弹' (#739) from integ/541-personal-escape-20261111 into main
69eb83fe Merge pull request 'refs #442：整合Bello真实开枪反应与商店结果链' (#738) from integ/442-bello-reaction-20261111 into main
8330afb9 Merge pull request 'refs #495：整合Rage黑烟可见门并保留脸谱' (#737) from integ/495-rage-hidden-20261111 into main
05fd5276 Merge pull request 'refs #446：整合同伴源水平翻转并保留旧探针' (#736) from integ/446-companion-flip-20261111 into main
91af6207 Merge pull request 'refs #448：整合同伴鲁特增益标与主线探针' (#735) from integ/448-companion-lute-20261111 into main
b36ddf7d Merge pull request 'refs #465：整合诅咒罐共享占用与罐身动画' (#734) from integ/465-curse-pot-20261111 into main
1aca6ba7 Merge pull request 'refs #452：整合抓手掌原生遣返与取消收尾' (#733) from integ/452-gripmaster-banish-20261111 into main
942a5029 Merge pull request 'refs #430：整合普通锻造锤状态与环弹身份' (#732) from integ/430-forge-hammer-20261111 into main
6fd91669 Merge pull request 'refs #425：整合活弹停尾与52字节快照' (#731) from integ/425-bounce-trail-20261111 into main
31b26507 Merge pull request 'refs #510：整合同敌多来源径向减速' (#730) from integ/510-radial-slow-20261111 into main
d2cae9ed Merge pull request 'refs #539：整合冻结死亡音频三处修复' (#729) from integ/539-freeze-audio-20261111 into main
09e75662 Merge pull request 'refs #434：整合冻结奶酪晶体生命周期' (#728) from integ/434-status-crystals-20261111 into main
0dbc6188 Merge pull request 'refs #432：整合绿火与眩晕独立表现位' (#727) from integ/432-green-fire-20261111 into main
25512aac Merge pull request 'refs #456：整合实际眩晕星环与公共清理' (#726) from integ/456-stun-vfx-20261111 into main
55508c5a Merge pull request 'refs #423：整合立方体远端冲撞与坠落位' (#725) from integ/423-cube-charge-20261111 into main
7c1d0212 Merge pull request 'refs #513：整合默认增援表现与协议232' (#724) from integ/513-reinforcement-20261111 into main
d86fa25f Merge pull request 'refs #664 #668：整合爆炸碎屑与默认声并保留焦痕' (#723) from integ/664-668-explosion-tail-20261111 into main
0336f931 Merge pull request 'refs #677：整合玻璃神龛视觉与事务负控' (#722) from integ/677-glass-shrine-20261111 into main
91aeb69b Merge pull request 'refs #581：整合桶破裂动画及定向回归' (#721) from integ/581-kickable-break-20261111 into main
6683e9da Merge pull request 'refs #568：整合吊灯排队回放及实际CLR验证' (#720) from integ/568-hanging-replay-20261111 into main
672b33d2 Merge pull request 'refs #551：整合镜子视觉尾段及定向回归' (#719) from integ/551-mirror-tail-20261111 into main
3d9b4ae7 Merge pull request 'refs #537：整合魅惑生效音并补离线CLR检查' (#718) from integ/537-charm-audio-20261111 into main
67c40962 Merge pull request 'refs #596：整合高级枪龙落石尾段并执行CLR正反检查' (#717) from integ/596-rocket-tail-20261111 into main
056e5d74 Merge pull request 'refs #454 #411：修正Arc测试桩冲突并完成PR715证据收尾' (#716) from docs/pr715-bookkeeping-20261111 into main
accddd9b Merge pull request 'refs #411：合入 20 个无冲突小候选 PR（编译与离线通过，原生未验）' (#715) from integ/clean-batch-20261110 into main
f5611ed3 merge #332: 625-minigame-authority（协议 220 整合点）
a4957541 merge #332: 625-cooppast-duel（协议 220 整合点）
7fbcd655 merge #332: 623-roardummy-material（协议 220 整合点）
bfe959b0 merge #332: 618-helicopter-death（协议 220 整合点）
2a155f80 merge #332: 617-doorlord-scene（协议 220 整合点）
daff9c9d merge #332: 616 双巫妖第二体宇宙材质（0xF8，源自 212）
4de2b203 merge #332: 614/#615/#616 结局与 #619–#622 共享场景（协议 220 整合点，源自 214）
a222fb63 Merge remote-tracking branch 'origin/main' into integ/332-five-candidates
eb0cb14d Merge remote-tracking branch 'origin/main' into integ/332-five-candidates
27e98268 Merge remote-tracking branch 'origin/ouya_1/332-sync-gap-candidates' into integ/332-five-candidates
a9ab48a6 Merge remote-tracking branch 'origin/ouya_1/613-baby-dragun' into integ/332-five-candidates
0e3ef679 Merge remote-tracking branch 'origin/ouya_1/612-enemy-height' into integ/332-five-candidates
d252ed64 Merge remote-tracking branch 'origin/ouya_1/611-timed-goop' into integ/332-five-candidates
eb3a97ee Merge remote-tracking branch 'origin/ouya_1/610-fuselier-traps' into integ/332-five-candidates
```

详细提交历史：[v0.151.0…v0.271.0](http://192.168.5.4:51873/admin/etg-multiplayer-mod/compare/v0.151.0...v0.271.0)。
问题反馈请附版本、主客角色、场景和复现步骤；不要上传个人存档、配置或凭据。
