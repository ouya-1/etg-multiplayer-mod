#if !ETGM_DIFFICULTY_OFFLINE_TEST
// EtG Multiplayer Mod v0.7.0
// Transport: UDP direct connect, host-authoritative C/S model.
//   - Only the HOST needs a reachable IP (public IP / port forward / DMZ).
//   - Clients behind NAT send first; host replies keep their NAT mappings alive.
//   - Multi-session peer table (max 3 clients => 4 players with host).
//   - Host session flow: clients appear in the panel as they ping; the host
//     presses [开启主机] to open the session; only then are slots granted.
//   - Slot assignment: host keeps slot 0; each client gets 1..3 via msg 0x03.
// Player packets: 24 bytes, magic "ETGM"; world events have variable sizes.
//   [0..3] magic [4] type [5] slot [6] flags [7] clip [8..19] float x,y,z
//   [20] frame [21] sprite anchor [22..23] floor (ushort, 0 = foyer)
// Command line:
//   -etgm-listen N          bind UDP port N (auto-retries N+1..N+8 if busy)
//   -etgm-connect ip:port   client mode: send to peer
//   -etgm-autohost          host session opens automatically on start
//   -etgm-showui            open the multiplayer panel on start
//   -etgm-tag NAME          log/UI label (handy when dual-boxing)
//   -etgm-window WxH        force windowed resolution (beats game options)
//   -etgm-pos X,Y           move the game window (arrange side-by-side)
//   -etgm-steam-backend K    Steam backend: sockets (default) or p2p/legacy (friends-only rooms)
// Target runtime: Unity 2017.4 CLR 2.0 legacy profile (.NET 3.5 API).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public partial class EtgMultiplayerPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.local.etg.multiplayer";
        public const string PluginName = "EtG Multiplayer";
        // 版本号规则：0.<CompatibilityGen>.<DeploySeq>；CompatibilityGen=WireProtocol.CompatibilityRevision，
        // DeploySeq 是同代正式部署序号，0 表示尚未正式部署；内包 WireProtocol.Revision 独立保留 byte255。
        // 常驻角标见 src/EtgMultiplayerVersionBadge.cs。
        // 0.143.1 = 2026-10-28 首次正式部署 v0.143。
        // 0.147.0 = **未部署**：#369/#370/#371 把协议推到 145/146/147，但版本号一直没跟着走，
        // 角标会显示「v0.143.1 · 协议 147」这种自相矛盾的组合（tests/test_version_badge.ps1 在 HEAD 上是红的）。
        // 按上面的规则把 WireGen 跟到 147、DeploySeq 归零，等这一代正式部署时再加序号。
        // 0.148.0 = **未部署**：#318/dragun-spawnbones-debris 给 0xD3 加第三类 kind（骨屑），协议 147 → 148。
        // 0.149.0 = **未部署**：#318/room-customAmbient 让 0xBB 记录 +6 承载源 layer，协议 148 → 149。
        // 0.150.0 = **未部署**：#318 Treadnaught 排气与飞舱盖/pop 独立 0xD5 完整表现帧。
        // 0.151.0 = **未部署**：#318 蛇王死亡幻影材质类型与实际参数。
        // 0.152.0 = **未部署**：#639 玩家着火跨阈值红径向爆点独立 0xD7 通道。
        // 0.153.0 = **未部署**：#640/#647 道具一次性 poof 独立 0xD8 通道。
        // 0.154.0 = **未部署**：#642 可踢物 Interact 音效独立 0xDA 通道。
        // 0.155.0 = **未部署**：#643 玩家围巾（ID 436）持续网格独立 0xDB 通道。
        // 0.208.0 = **未部署**：#332 五个候选整合（0x10 20B 身体高度 / 0xB5 MechDeath /
        // 0xF3 Fuselier 地刺 / 0xF4 幼龙附属体 / AddCell 允许分数 0）。
        // 0.220.0 = **未部署**：#332 第二批七候选整合（PastScene 214 / Duel 215 / Punchout 216 /
        //   DoorLord 210 / Helicopter 211 / LichCosmic 212 / RoarDummy 213）。
        // 0.231.0 = **未部署**：#332 与协议155主线整合，LichCosmic改用0xFC，保留钻头候选0xF8。
        // 0.232.0 = **未部署**：#513 默认增援红圈/appear实际相位与位置快照使用0xFD。
        // 0.233.0 = **未部署**：#423 Vitals flags新增坠落位，供立方体远端冲撞判定。
        // 0.234.0 = **未部署**：#456 敌人状态增加实际眩晕星环位。
        // 0.235.0 = **未部署**：#432 绿火活动位迁至0x40，与眩晕0x20共存。
        // 0.236.0 = **未部署**：#434 冻结/奶酪晶体实际实例与脱落生命周期使用0xDE。
        // 0.237.0 = **未部署**：#425 活弹停止拖尾状态扩展0x30至52B记录，每包22条。
        // 0.238.0 = **未部署**：#430 普通锻造锤六态与同impact环弹身份使用0xDD。
        // 0.239.0 = **未部署**：#452 远端抓手掌命中、owner确认及原生遣返使用0xE0。
        // 0.240.0 = **未部署**：#465 诅咒罐共享占用与罐身动画使用0x7D/kind13。
        // 0.241.0 = **未部署**：#448 普通同伴实际鲁特增益标使用0x9E/flag32。
        // 0.242.0 = **未部署**：#442 普通Bello开枪事实与商店反应使用0xDF。
        // 0.243.0 = **未部署**：#450 major伤害请求保留原生方向与三标志。
        // 0.244.0 = **未部署**：#436 结算表携带主机冻结首领总数。
        // 0.245.0 = **未部署**：#560 普通弹墙火把熄灭/重燃使用0x7D/kind14。
        // 0.246.0 = **未部署**：#565 新增0xDC/48B原玩家扬尘、翻滚与落地结果事件。
        // 0.247.0 = **未部署**：#440 结算表追加主机首次冻结的本局用时。
        // 0.248.0 = **未部署**：#548 0x60保留字节承载友情饼满血复活类型。
        // 0.249.0 = **未部署**：#474 源箱退休及逐条放置楼层进入宝箱缓存事务。
        // 0.250.0 = **未部署**：#745 普通主动道具拒绝确认kind3与答案原flags。
        // 0.251.0 = **未部署**：#579 最后倒地者原生英雄豁免。
        // 0.252.0 = **未部署**：#588 宝箱单目标原生复活类型3/4、生命包箱模式/楼层与环境双位。
        // 0.253.0 = **未部署**：#604 Boss首台落地/Forge原点同房复活类型5。
        // 0.254.0 = **未部署**：#521 全队Clone等待位及floor/checkpoint选中消费席位。
        // 0.255.0 = **未部署**：#418 全楼层共享手表合成时间项使用0xFE/0xD9。
        // 0.256.0 = **未部署**：#790 公共接纳兼容号256，内包wire byte仍为255。
        // 0.257.0 = **未部署**：#564 枪魂全灭单目标与共享世界重置，wait32/F0/F1/F2。
        // 0.258.0 = **未部署**：#529 团队Spice污染状态0xEB与生成快照P:Spice；内包wire byte仍255。
        // 0.259.0 = **未部署**：#572 原成功拾取闪光事件改用0x1E，保留Superhot 0xD9与wire byte255。
        // 0.260.0 = **未部署**：#628 Marine原失甲掉盔事件0xE1；内包wire byte仍255。
        // 0.261.0 = **未部署**：#608 既有Kickable flags bit4携原生timerVFX活动状态；wire byte仍255。
        // 0.262.0 = **未部署**：#555 恶魔脸水弹共享奖励事务使用Environment kind15；保留CursePot13/Torch14与wire byte255。
        // 0.263.0 = **未部署**：#473 0x34追加本人固定倒地锚点8B，0x74 bit16携活人探索并集；wire byte仍255。
        // 0.264.0 = **未部署**：#481 0x34尾追加冻结幽灵速度，0x60记录56→60B；core56/记录104B与wire byte255保留。
        // 0.265.0 = **未部署**：#487 新增0xE2意图/0xE3状态/0xE4终点与主机最终非致死门；现有包形与wire byte255保留。
        // 0.266.0 = **未部署**：#464 神龛0x97由22→31B携共享六位配方与完成版本；保留S4/S5及wire byte255。
        // 0.267.0 = **未部署**：#887 0x98单槽14→18B回带原事务；full20及wire byte255保留。
        // 0.268.0 = **未部署**：#492 普通猎杀资格与ACK使用run-scoped 0xE5/0xE6；内包wire byte仍255。
        // 0.269.0 = **未部署**：#583 0x74 bit32共享本层地图知识，保留探索bit16与wire byte255。
        // 0.270.0 = **未部署**：#512 既有0xE5[6]新增16B石柱组资格kind1，E6仍12B/kind0；wire byte仍255。
        // 0.271.0 = **未部署**：#506 原生击杀累计事件与ACK使用run-scoped 0xE7/0xE8；内包wire byte仍255。
        // 0.272.0 = **未部署**：#504 普通Boss原奖旗事件与ACK使用run-scoped 0xE9/0xEA；内包wire byte仍255。
        // 0.273.0 = **未部署**：#505 既有E9合格枪龙事件按本人角色消费三原位；内包wire byte仍255。
        // 0.274.0 = **未部署**：#508/#515/#543/#547 E7尾stat与生成Master本人run；wire byte仍255。
        // 0.275.0 = **未部署**：八项原终点/本人模式与平台成就内容融合；wire byte仍255。
        // 0.277.0 = **未部署**：#457/#458/#488/#493 挑战房融合，EC/ED/EE/EF；wire byte仍255。
        // 0.279.0 = **未部署**：#480 本人原生存档槽恢复载荷；保留当前全部通道与wire byte255。
        // 0.280.0 = **未部署**：#476 钻头共享房/成员恢复使用0xF8/80B，主动profile13避友情饼12；wire byte仍255。
        // 0.276.0 = **未部署**：玩家反馈币终态/图鉴/敌弹/开场与音乐失败缓存窄修；wire byte仍255。
        // 0.278.0 = 未部署：十一Past/Super原进度账，保Day kind1；wire255不变。
        // 0.281.0 = **未部署**：#940碎片/死亡附属记录携实际垂直力、高度及有符号launcher补偿；wire byte仍255。
        // 0.336.0 = **未部署**：#1406 以0xD4逐实体同步Displacer shader fade、影子alpha与轮廓；wire byte仍255。
        // 0.347.0 = **未部署**：#1472 Blue Guon升级270反击15/3秒由客机生成请求、主机空来源落地；wire byte仍255。
        // 0.348.0 = **未部署**：#1503 0xC6记录@22..23改为量化clipFps（旧接收端按保留0拒包，需升接纳兼容号）；wire byte仍255。
        // 0.351.0 = **未部署**：#1531 复用 0x70 包头标志位同步大 Boss 战斗镜头缩放/锁房与枪龙封坑；wire byte仍255。
        // 0.352.0 = **未部署**：#1535 同步美杜莎客机石眼石化判定与枪龙黑房探照灯；wire byte仍255。
        // 0.353.0 = **未部署**：#1537 补齐多眼/宝箱怪/机械鼠/机器人过去光束客机伤害与机器人过去360度毒光束同步；wire byte仍255。
        // 0.354.0 = **未部署**：#1541 修复陆战队员次元毒雾隐形、枪龙/阿古尼姆/大祭司客机边界与火炬碰撞及枪龙二阶段空响弹限幅；wire byte仍255。
        // 0.355.0 = **未部署**：#1545 新增非Boss移动机关（轨道电锯/移动平台/旋转火棒）0x7F相位同步；wire byte仍255。
        // 0.356.0 = **未部署**：#1547 同步常规房间陷阱 TriggerTrap/定时器、宝箱引信与自爆、黑火药矿洞 MineCartSwitch 变道开关；wire byte仍255。
        // 0.357.0 = **未部署**：#1550 同步 ForgeFlamePipeController 喷火管、BrazierController 踢翻砸碎及 WarpWing/MarineLava 幽灵护栏；wire byte仍255。
        // 0.358.0 = **未部署**：#1556 同步 AlarmMushroom/BabyDragun 笼/开关秘密门并补 WarpPoint/PortalGun/SlideSurface 护栏；wire byte仍255。
        // 0.359.0 = **未部署**：#1564 同步 Chamber4 InvisibleBridgeMaker 隐形桥、TrapEnemyConfigurator 与 GungeonEggItem；wire byte仍255。
        // 0.360.0 = **未部署**：#1570 霸权币掉落改为每人独立拾取并拦截幽灵误触与跨端磁吸；wire byte仍255。
        // 0.390.4 = #2178 修复锁定 NPC/神龛/医生帐篷中断及传送残留锁、同房空闲/孤立 TalkPartner 卡死（compat 390 / wire 255 不变）。
        // 0.390.5 = #2180-#2184 修复 Blasphemy 防护闪光客机消弹误杀已反射弹丸、武器帧事件音效回环吞音、影子换弹预输入误挥砍/PhaseSlash脉冲/空池VFX计数及鼠王捕鼠夹重连重放（compat 390 / wire 255 不变）。
        // 0.391.0 = 异教徒选角与过去 2-4 人同场混战版（compat 391 / wire 255 不变）。
        // 0.391.1 = 修复中途加入前厅 ForceNoGun 延迟重锁导致无武器/切枪卡死，并将中途加入补偿武器改为直接发放到玩家身上（compat 391 / wire 255 不变）。
        // 0.391.2 = 修复隐藏房客机拾取残留、客机方向键宝箱掉落物消失与清房宝箱电钻卡房（compat 391 / wire 255 不变）。
        // 0.392.0 = 修复中途加入重连身份锁死、Boss战幽灵位置/移动/尸体避让奖励、全补偿直发、异教徒过去空手开局与近战弧/受击动画、过去间自定义短过场与全结局自绘结算（compat 392 / wire 255 不变）。
        // 0.392.1 = 修复自绘全队战绩结算面板期间系统鼠标指针被原版 GameCursorController 每帧隐藏导致看不到鼠标的问题（compat 392 / wire 255 不变）。
        // 0.392.2 = #2191 修复三轮对抗审查实锤的 7 项池化/协议/复活/同步缺陷及 2 项弹丸池清理收尾微修（compat 392 / wire 255 不变）。
        // 0.392.4 = #2197（12 项 P1）+#2200（11 项 P2）共 23 项联机稳定性/视觉同步/HUD 与收尾顺序修复，并通过隔离无头双端第一层实机战斗全验（compat 392 / wire 255 不变）。
        // 0.392.5 = #2202（2 项 P0 + 19 项 P1 + 复审与实机热修）+#2205（16 项 P2）共 37 项联机漏洞与体验修复，并通过隔离无头双端第一层实机战斗全验（compat 392 / wire 255 不变）。
        // 0.392.6 = #2208–#2220（7 批次修复 53 项高纯度联机缺陷）+#2222/#2224（合入后两轮对抗复审热修与加固），兼容代 392 / wire 255 不变，已完成双进程真实 EtG.exe 引擎内 9/9 专项与有窗口联机验证。
        // 0.392.7 = #2226（PR #2227）5 项通用第三方 QoL Mod 兼容原语（个人暂停对称、镜头缩放租约与基线、队友栏停靠与视口坐标、消耗品拾取零 Transpiler、复活/切层 HUD 兜底），兼容代 392 / wire 255 不变，已完成 13 轮隔离双端实机与 4 轮多子 Agent 对抗审查。
        // 0.392.8 = #2228（PR #2229）Tab 全屏地图底部道具栏鼠标悬浮效果卡（非交互 Repaint 渲染，零干扰点选/按钮丢弃/G 键丢弃/向上拖出丢弃/地图平移/传送/缩放），兼容代 392 / wire 255 不变，已完成离线单测、红/蓝队对抗审查与真实 EtG.exe 隔离实机及 1280x720 DX11 截图验证。
        // 0.392.9 = #2230（PR #2231 + #2232 + #2233）三轮多子代理对抗审查实锤修复（10 项 P1 + 17 项 P2：客机金钱/火箭桌技同步、消耗品特效/个人暂停/Tab 地图悬浮与拖拽遮挡加固、元素射线/激光网格/子动画高刷/小金龙扫描性能优化、散装弹药共享与连续过去/音效/热路径加固），兼容代 392 / wire 255 不变，已完成离线回归与无头双端隔离实机 0 异常验证。
        // 0.392.10 = #2234（PR #2235，ArkController.HandleClockhair 改用 HarmonyX ILManipulator 消除与 Alexandria 同开启动红字报错）+#2236（PR #2237，修复伙伴祭坛误判为垃圾祭坛、伙伴/鲜血祭坛心容器代价描述及 11 处 NPC 图鉴别名误匹配与漏匹配），兼容代 392 / wire 255 不变，已完成编译、Harmony 静态契约 0 错、版本徽章与无感隔离实机全量预制体验证。
        // 0.392.11 = #2238（PR #2239 静态+实机对抗审查 9 项 P1 + 13 项 P2 实锤修复 + PR #2240 修复后对抗复查 7 项热修加固），兼容代 392 / wire 255 不变，已完成全量编译、Harmony 契约 0 错、16 项离线套件与两阶段隔离实机 16/16 PASS 验证。
        // 0.392.12 = #2241（PR #2242 静态+实机对抗审查 3 项 P0 + 16 项 P1 + 25 项 P2 共 44 项实锤修复 + PR #2243 合入后 3 轮对抗复查 9 项回归热修），兼容代 392 / wire 255 不变，已完成全量编译、Harmony 契约 0 错、核心离线套件、test_version_badge 与双端 Scene C 隔离实机 19/19 PASS 验证。
        // 0.392.13 = #2244（PR #2245 彻底关闭联机复活宝箱，队友倒地后统一由长按救援、击杀 Boss 复活与切层复活承担，不再把普通宝箱变成复活宝箱），兼容代 392 / wire 255 不变，已完成全量编译、Harmony 契约 0 错、核心离线套件与 test_version_badge 验证。
        // 0.392.14 = 三轮静态+实机对抗审查确认的 25 项深层缺陷修复（11 项 P1 + 14 项 P2：闪烁消弹/吊灯机关/主机幽灵态切层门控/未握手包静默丢弃/Steam 主机离房与重连守卫/拾取回退清理/复活协程恢复/钻头房断连释放/诅咒版本单调递增/英雄献祭暂停守卫/迷你锁与原版锁同步/老鼠光束多目标与怪物穿墙视线/盾徽传送幽灵拦截/影分身与幽灵清理/高频热路径零分配与缓存加固），兼容代 392 / wire 255 不变，已完成全量编译、Harmony 契约 0 错、离线套件与隔离实机 EtG.exe 12/12 PASS 验证。
        // 0.392.15 = #2246（PR #2247 恢复房主权威资源鼠偷取、资源鼠戒指团队每层 1 次换货与客机动画/纸条同步）+ #2248（PR #2249 客机同步累加被老鼠偷取次数以支持前 5 张老鼠纸条解锁）+ #2250（PR #2251 修复客机嘲讽纸条预制体提取导致纸条不落地），兼容代 392 / wire 255 不变，已完成全量编译、Harmony 契约 0 错、离线线协议与版本徽章单测、以及双端隔离实机验证（S1+S2+S3 100% PASS）。
        public const string PluginVersion = "0.409.0";
        private const byte MsgBlankBossCap = WireProtocol.MsgBlankBossCap;
        private const byte MsgFoyerShortcutSync = 0xC5;

        private const uint Magic = 0x4D475445; // "ETGM" LE
        private const byte MsgPlayerState = 0x01;
        private const byte MsgMinigameAuthority = 0xF9;
        private const byte MsgHeartbeat = 0x02;
        private const byte MsgSlotAssign = 0x03;
        private const byte MsgSessionStart = 0x04; // [8..11] int seed for floor 1
        private const byte MsgFloorSync = 0x05;    // [8..11] int seed, [12..15] int floor number
        private const byte MsgIdentity = 0x06;     // [6] PlayableCharacters byte
        private const byte MsgLeaveSession = 0x7E;  // explicit cooperative leave
        private const byte MsgEnemySnap = 0x10;    // host->client: 12B hdr (with batchSeq), then variable 10..26B/enemy
        //   记录：id u16 | x i16(1/16) | y i16(1/16) | flags u8 | clip u8 | frame u8 |
        //   shadowSprite u8 | seq u32 | height f32 | gunRotation i16(1/16 degree) |
        //   gunFlags u8 (present/input/attachSide/FlipY/handsHigh) | gunHeightTier u8 | reserved u16 | clipFps f32 | rootTimeScale f32
        // Enemy-pose flags byte (one per record, at record offset 6).  Bits 0-2 were the
        // original three; bits 3-4 are the weapon-visibility pair and ride the same byte,
        // so this is not a layout change: an older sender never sets them, and an older
        // receiver must not drop the record (see `EnemySnapDefinedFlags` below).
        private const byte EnemySnapFlagFlip = 1;
        private const byte EnemySnapFlagHittable = 2;
        private const byte EnemySnapFlagVisible = 4;
        // **Negative** bits: set only while the authority is *not* drawing that weapon part.
        // Polarity matters: a positive "drawn" bit could not be told apart from an older
        // sender's silence, so a genuine authority-side hide would be unrepresentable.  With
        // this polarity the receiver treats a clear bit as "no information" and keeps its
        // own rule, which is exactly the backward-compatible fallback.
        private const byte EnemySnapFlagGunHidden = 8;
        private const byte EnemySnapFlagHandHidden = 16;
        private const byte EnemySnapFlagGone = 32;
        private const byte EnemySnapFlagInactive = 64;
        private const byte EnemySnapFlagEngaged = 128;
        private const byte EnemySnapDefinedFlags = EnemySnapFlagFlip | EnemySnapFlagHittable
            | EnemySnapFlagVisible | EnemySnapFlagGunHidden | EnemySnapFlagHandHidden | EnemySnapFlagGone
            | EnemySnapFlagInactive | EnemySnapFlagEngaged;
        private const byte MsgEnemyRemove = 0x11;  // host->client: [6]=count, then 2B/enemy id
        private const byte MsgRoomSeal = 0x12;     // host->client: [6]=1 sealed / 0 unsealed
        // [6..7]=id, [8]=guidLen, [9..9+guidLen)=guid, then protocol 48 adds the entity's own
        // position (three floats) so a replica is born where the authority has the body.
        private const byte MsgEnemySpawn = 0x13;
        // R8.3 / plan 11.3: the low-frequency weapon descriptor and the request that asks for one.
        // The ids are chosen from the free high range: 0x14/0x15 were already taken by the goop and
        // enemy-terminal families (the compiler caught the collision as a duplicate case label).
        private const byte MsgWeaponDescriptor = 0x18;
        private const byte MsgWeaponDescriptorRequest = 0x19;
        // D27（矿车契约，见 `src/EtgMultiplayerMineCart.cs`）：上/下车请求（上行）与权威乘员表（下行）。
        // 加法型：旧端不认识这两个类型，`IsCompletePacket`/`IsWorldPayload` 都会把它们丢掉，
        // 所以协议号不动（`Revision` 保持原值），新旧混跑时矿车契约在新端之间成立、旧端不参与。
        private const byte MsgMineCartRequest = 0x8C;
        private const byte MsgMineCartState = 0x8D;
        private const int PacketSize = 24; // [20] anim frame index, [21] sprX, [22..23] floor
        // Shared header and tail checks stay here for test_heartbeat_pose; sending lives in ModNetworkHeartbeat.
        // V-1②（`Revision` 不动，同版追加）：心跳 `MsgHeartbeat = 0x02`（`ControlScopedTypes` 成员、
        // 控制域裸包、双向）的**完整字节表**。尾部字段一律"够长才读"，旧端照收不误：
        //   偏移     长度  含义
        //   0..3      4    magic "ETGM"
        //   4         1    类型 0x02
        //   5         1    发送方槽位
        //   6         1    flags（移动/冲刺等位）
        //   7         1    动画 clip 索引
        //   8..19    12    float x,y,z（心跳带自身位置，既保活 NAT 也做握手）
        //   20        1    动画帧索引
        //   21        1    精灵锚点 sprX
        //   22..23    2    floor（ushort，0 = 前厅）
        //   24..27    4    u32 本端**在这一条连接上**累计成功发送的数据报数 ← V-1② 本次新增
        //   28..31    4    u32 本端发送时刻（ms，本端时钟；ping/pong 用）
        //   32..35    4    u32 对端时刻回显（把收到的 [28..31] 原样回给对端）
        //   36        1    Host 权威 ping 表标志（bit0 = 本次带表）
        //   37..44    8    4 × u16 ping 毫秒（0xFFFF = 该槽位未知）
        // 判据：`IsCompletePacket` 对心跳判的是 `data.Length >= PacketSize(24)`（**禁止**收紧成
        // `==`，否则新旧心跳互相拒收、`lastRx` 不刷新 ⇒ 广播跳过该 peer、对端被判离线）。旧端
        // 只读 [0..23]、从不看尾部；长度 24..27 的**短包按"无该字段"处理并计数**（`heartbeatCountAbsent`），
        // 绝不因缺尾丢掉整条心跳。
        private const int HeartbeatDatagramCountSize = 4;
        // 用户需求（2026-09-21 深夜）：心跳再追加 8 字节做延迟测量（[28..31] 本端发送时刻、
        // [32..35] 对端时刻回显）。与上面的计数尾同理：读侧只在"够长"时才读，旧端照收不误。
        private const int HeartbeatPingSize = 8;
        // 用户需求（2026-09-22）：Ping 采用 **Host 权威**方案 —— B/C/D 各自只测"自己 ↔ 主机"的 RTT，
        // 主机把四端 Ping 汇总后**低频（约 5s）**搭在心跳尾部广播，四端显示同一份数据。
        // 块 = 1 字节标志（bit0 = 本次心跳带 Ping 表）+ 4×u16 毫秒（0xFFFF = 该槽位未知）。
        private const int HeartbeatPingTableSize = 9;
        // F3: MsgPlayerState adds [24..27] = monotonic pose sequence.
        // R2/protocol 18: [28..31] = sender source tick (ms, wrap-safe).
        private const int PlayerStatePacketSize = PacketSize + 8 + WeaponFooterSize + RoomFootprintWire.Size + DeathPresentationSize;
        // R2 identity/pose diagnostics.  These are counters, not gates: the
        // gates are the envelope decoder and the per-peer pose watermark.
        private long wireSessionRejects;
        private long envelopedPosePacketsOut;
        private long poseNamespaceResets;
        private long duplicatePlayerSamples;
        private long poseSessionRejects;
        private long poseOriginRejects;
        private long barePoseRejects;
        // #325: pose availability / drop observability. Counters only; no decision reads them.
        private long sameRevAccepted;
        private long poseTx;
        private string poseGate = "ok";
        private readonly long[] poseRxBySlot = new long[MaxPeers + 1];
        private long poseDropSlot, poseDropFootprint, poseDropNonFinite, poseDropEnvelope,
            poseDropClientNotHost, poseDropClientOwnSlot, poseDropClientIdentity,
            poseDropHostLink, poseDropHostBinding, poseDropHostIdentity;

        // #366: the downlink gap the replica hold can account for (see ReplicaHeldByOutage).
        private const float EnemyOutageHoldSlack = 0.5f;
        private const float EnemyOutageRecoveryGrace = 1.5f;

        // #366: an enemy's last snapshot always precedes the link's last packet (snapshots are 10 Hz and
        // rotate through the tracked set, poses and heartbeats keep arriving in between, and a degraded
        // queue still drains for ~0.1 s), so when its own 3 s timeout fires the link silence is still a
        // little under 3 s. Testing both against the same threshold never held anything (native 4 s
        // outage, 2026-10-29: heldTicks=0, all three on-screen replicas destroyed). A replica is held when
        // the link silence explains its own silence up to EnemyOutageHoldSlack - during the gap, and for
        // EnemyOutageRecoveryGrace after it while snapshots catch up. An enemy that had already stopped
        // updating while the link was alive keeps the ordinary destroy. The client's remote teammate bodies
        // use the same rule: during a downlink gap every relayed pose stops at once, so a body that went
        // quiet with the link stays (frozen) instead of vanishing at 3 s and popping back afterwards.
        internal static bool ReplicaHeldByOutage(float replicaSilence, float linkSilence, float lastGap, float sinceGapEnded)
        {
            float explained = linkSilence;
            if (sinceGapEnded >= 0f && sinceGapEnded <= EnemyOutageRecoveryGrace)
                explained = Math.Max(explained, lastGap + sinceGapEnded);
            return explained + EnemyOutageHoldSlack >= replicaSilence;
        }

        // The body object (TickGhosts) and its presentation (TickPresentation) share this freshness rule. A held
        // body never outlives PeerTimeout: from there the teammate counts as disconnected and is hidden as before.
        private bool RemotePoseFresh(Peer p)
        {
            float poseAge = Time.unscaledTime - p.lastPacketTime;
            return poseAge < 3f || IsClient && sinceLastRx < PeerTimeout
                && ReplicaHeldByOutage(poseAge, sinceLastRx, lastDownlinkGap, Time.unscaledTime - lastDownlinkGapEndedAt);
        }

        private const int WindowId = 0x474D;
        private const int MaxPeers = 3; // + host = 4 players
        private const byte FlagFlipX = 0x01;      // PLAYER_STATE [6] flags bit
        // R8.4: the two presentation bits the shooter's own game is the only authority on.  The
        // flags byte already exists, so this is not a layout change; a peer that does not know the
        // bits ignores them, exactly like any other unknown flag.
        private const byte FlagBodyHidden = 0x02;  // the shooter's own game is hiding its body
        private const byte FlagStealthed = 0x04;   // ability visibility (SetIsStealthed)
        private const byte FlagAltCostume = 0x08;  // the shooter is on its alternate costume
        // #646: 金属皮药水（ID 64 ReflectShieldPlayerItem）在原生里是
        // `user.sprite.usesOverrideMaterial = true; user.SetOverrideShader(
        //   ShaderCache.Acquire("Brave/ItemSpecific/MetalSkinShader"))`
        // （`decompiled/ReflectShieldPlayerItem.cs:26-27`），结束时 `ClearOverrideShader` +
        // 恢复 `usesOverrideMaterial`（`:42-45`）。身体与双手同时换，不只是身体。
        // 这个位只说明"此刻正处在那个 shader 下"，接收端按同一 shader 名自己取一份。
        private const byte FlagMetalSkin = 0x10;
        private const byte FlagPetting = 0x20;
        private const byte FlagPilotPose = 0x40; // [7] indexes Pilot's base library; 255 = no common action

        // 原生那件物品用的 shader 名（`ReflectShieldPlayerItem.cs:26`）。
        private const string MetalSkinShaderName = "Brave/ItemSpecific/MetalSkinShader";

        // 主机侧判定：身体 sprite 此刻确实处在那份 shader 下。
        // 判据是**实际比较 shader 名**，不是看背包里有没有 64 号物品 ——
        // 拿在手上没生效、或别的来源用了同一份 shader，都要按当前真实状态算。
        private static bool LocalMetalSkinActive(PlayerController player)
        {
            if (player == null || player.sprite == null || player.sprite.renderer == null) return false;
            Material material = player.sprite.renderer.sharedMaterial;
            if (material == null || material.shader == null) return false;
            return string.Equals(material.shader.name, MetalSkinShaderName, StringComparison.Ordinal);
        }

        private ConfigEntry<bool> cfgRemotePlayerArrivalExtrapolation;
        private ConfigEntry<bool> cfgRemotePlayout;
        private long playoutInterpolatedFrames, playoutExtrapolatedFrames, playoutLegacyFrames;
        private ConfigEntry<KeyCode> cfgToggleKey;
        private ConfigEntry<KeyCode> cfgShareKey;
        private ConfigEntry<KeyCode> cfgPickupCycleKey;
        // R13.2：开局之后的邀请入口。房间只在主菜单创建，但好友常常是在房主已经进前厅
        // 之后才被叫来的——所以邀请必须在对局里也能按。
        private ConfigEntry<KeyCode> cfgInviteKey;
        private ConfigEntry<bool> cfgDropInfoEnabled;
        private ConfigEntry<KeyCode> cfgDropInfoToggleKey;
        private ConfigEntry<string> cfgTeamHudDock;
        private ConfigEntry<float> cfgTeamHudOffsetX;
        private ConfigEntry<float> cfgTeamHudOffsetY;
        private ConfigEntry<bool> cfgDebugMode;
        // V-1 遗留①：全帧序列采样开关（默认关）。见 `EtgMultiplayerProfiler` 的同名字段注释。
        private ConfigEntry<bool> cfgProfileFrameSeries;
        private ConfigEntry<bool> cfgDebugFakeJoin;
        // P4-1（D17）：夹具无法通过存档打开 Turbo，用这个默认关闭的调试开关强制打开，
        // 才能在实跑里读到 ×1.3 这个有效倍率（而不是只靠源码推断）。
        private ConfigEntry<bool> cfgDebugForceTurbo;
        // 强制 Turbo 生效的次数（调试开关用，证明该路径确实执行）。
        private long turboForceApplied;
        private ConfigEntry<bool> cfgGodMode;
        // P5-7/P5-8 与 P5-11 的 feature gate（默认关；见各自的 Config.Bind 注释）。
        private ConfigEntry<string> cfgHostDifficultyV1;
        private ConfigEntry<bool> cfgShrineAuthority;
        private ConfigEntry<bool> cfgHeartStorageAuthority;
        // 门锁与 P5-19 宝箱传送器的开关（默认开；见各自的 Config.Bind 注释）。
        private ConfigEntry<bool> cfgDoorLockSync;
        private ConfigEntry<bool> cfgChestCarryAuthority;
        // 规格 B：本端已按"原生保存退出"离开会话（停发表决 + 待办的本地清理）。
        private bool localSessionLeftNatively;
        private bool nativeSessionExitTeardownPending;
        // 第 24 轮（M4）：`MsgLeaveSession` 单发丢一包就退化成 8s 超时兜底；3 连发抵一次丢包。
        // 只在检测那一帧连发（不引入重发状态机）——突发丢包仍由对端的 `PeerTimeout` 兜底。
        private const int NativeLeaveSendCount = 3;
        private bool? debugModeOverride;
        private float godModeTimer;
        private Vector2 networkPanelScroll;
        private bool panelOpen;
        private const string NetworkPanelInputSource = "etgm_network_panel";
        private PlayerController panelInputLockedPlayer;
        private int panelEscapeConsumedFrame = -1;
        // 版本角标在左下角时面板不能压过去（EtgMultiplayerVersionBadge.cs 的角标宽度上限约 400）。
        private const float ScreenshotPanelMaxWidth = 418f;
        private string ipField = "127.0.0.1";
        private long packetsOut;
        private bool loggedPlayerStructure;
        private bool? lastLocalFlip;

        private bool wantWindow, wantWindowPosition;
        private int winW = 960, winH = 540, winX = -1, winY = -1;
        private bool windowPlacedLogged, windowPlaceFailLogged;
        private const float WindowForceSeconds = 20f;

        // remote player ghosts: one visible stand-in per live peer
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, byte> ghostIdentity = new Dictionary<int, byte>();
        // #619：哪些槽位的 ghost 是按「Past 小飞机」建的。原版只在 Past 里换体
        // （`Dungeon.cs:1590-1601`），进/出 Past 时 `charIdentity` 不变，
        // 只有靠这一位才能触发重建，否则 ghost 会一直停在常规角色形态。
        private readonly HashSet<int> ghostShips = new HashSet<int>();
        // #619：飞船 ghost 的调色板。tk2d 的 `ForceUpdateMaterial()` 会把材质换回
        // 共享实例、把 `_PaletteTex` 冲掉（w51 读数：pal 从 atlas0_palette 变成 null），
        // 所以这里存住引用，由 `DriveGhostAnimation` 每帧重写。
        private readonly Dictionary<int, Texture> shipPalettes = new Dictionary<int, Texture>();
        // #619：飞船 ghost 的 shader。`PlayerController.Start()` 会把非
        // `PlayerSpaceshipController` 的玩家 sprite 换成 `Brave/PlayerShader`，
        // 那个 shader 没有 `_PaletteTex`，索引图就被当普通贴图显示成红球。
        // ghost 上没有该组件，所以要自己把 shader 拉回 prefab 那一份。
        private readonly Dictionary<int, Shader> shipShaders = new Dictionary<int, Shader>();

        // Native placement configuration reads positions with this exile undone (#343).
        internal static readonly Vector3 NativeEnemyExileOffset = new Vector3(500f, 500f, 0f);
        // 复制体补回原生表现初始化的计数（描边光 / 影子对象），进 diag 读数。
        private long replicaOutlinesRestored;
        private long replicaShadowsRestored;
        // 影子三路各自的有界计数器（2026-09-23 P0）：原生反射成功 / 反射拿不到方法 / 自建兜底成功 /
        // 兜底也建不出来（`ShadowPrefab` 为空）。三者之和 + 失败数 = 走过影子补建分支的复制体数，
        // 所以"影子为什么没有"永远能从这四个数里读出来，不必靠日志有没有出现。
        private long replicaShadowReflectionOk, replicaShadowReflectionMissing;
        private long replicaShadowFallbackOk, replicaShadowFallbackFailed;
        // 复制体不建影子、因为 prefab 自己就没有（`HasShadow == false`，例如 `Agonizer`、`DraGun_Knife`）：
        // 主机也没有 ⇒ 这是**对齐**，不是失败（2026-09-23 全量扫荡后加的门禁，见 `RestoreReplicaNativeVisuals`）。
        private long replicaShadowSkippedNoHasShadow;
        // 复制体影子按原生 `AIActor.Start` 的三条收尾（AttachRenderer / HeightOffGround=-0.05 / ShadowParent）对齐的次数。
        private long replicaShadowHeightMatched;
        // 复制体影子补了原生 `SetIsFlying(true, "innate flight")` 那 -0.3 世界 Y 位移的次数
        // （`PathableTiles & CellTypes.PIT` 的 prefab；v3 主线 B 的根因，见 `RestoreReplicaNativeVisuals`）。
        private long replicaShadowInnateFlight;
        // 描边补建的两条失败路径（原来那只 `catch (Exception) { }` 是**空**的，静默失败 ⇒ 客户端
        // `comps=…nooutline` 时无从判断"没进分支"还是"进了但建不出来"）。
        private long replicaOutlineFailures, replicaOutlineExceptions;

        // #23 诊断开关：见副本组件循环处的说明。默认关。
        private static readonly bool replicaStrictOff =
            Environment.GetEnvironmentVariable("ETGM_REPLICA_STRICT_OFF") == "1";

        private static readonly Color[] GhostColors = new Color[]
        {
            new Color(0.40f, 0.90f, 1.00f, 0.80f), // slot1 cyan
            new Color(1.00f, 0.85f, 0.30f, 0.80f), // slot2 yellow
            new Color(1.00f, 0.45f, 0.70f, 0.80f), // slot3 pink
        };

        // co-op session: shared seeds make both machines generate identical floors
        public static EtgMultiplayerPlugin Instance;
        private int hostSeed;               // session root seed (host-decided)
        private int hostFloorCounter;       // host: floors entered this session
        private int myFloor;                // client: last floor number told by host
        private int sessionSeedCache;       // client: latest seed received from host
        private int lastFollowedFloor;      // client: highest floor we already followed
        private bool sessionStarted;        // host pressed [开始联机游戏] / client got SESSION_START
        private bool pendingStartSeen;      // client: start arrived before we were in the foyer
        private float startLoadTimer = -1f; // delayed LoadNextLevel (session start, host)
        private float followLoadTimer = -1f;// delayed LoadNextLevel (client follow)

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        private const uint SWP_NOSIZE = 0x1;
        private const uint SWP_NOACTIVATE = 0x10;
        private const uint SWP_SHOWWINDOW = 0x40;
        private static readonly IntPtr HWND_BOTTOM = (IntPtr)1;

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder text, int maxCount);

        // Mono's Process.MainWindowHandle stays IntPtr.Zero in this player
        // build (measured: -etgm-pos never moved a window), so the top-level
        // game window owned by this process is located directly.  Prefer
        // UnityWndClass (even while still hidden under -WindowStyle Hidden) so
        // auxiliary titled/overlay windows cannot hijack placement or show.
        // The delegate and buffer are cached in fields so EnumWindows is zero-alloc.
        private EnumWindowsProc windowLookupProc;
        private IntPtr windowLookupUnity;
        private IntPtr windowLookupResult;
        private IntPtr windowLookupHiddenFallback;
        private System.Text.StringBuilder windowLookupClassBuf;
        private IntPtr FindOwnWindowHandle()
        {
            windowLookupUnity = IntPtr.Zero;
            windowLookupResult = IntPtr.Zero;
            windowLookupHiddenFallback = IntPtr.Zero;
            if (windowLookupProc == null) windowLookupProc = WindowLookup;
            if (windowLookupClassBuf == null) windowLookupClassBuf = new System.Text.StringBuilder(128);
            EnumWindows(windowLookupProc, (IntPtr)(long)Process.GetCurrentProcess().Id);
            if (windowLookupUnity != IntPtr.Zero) return windowLookupUnity;
            if (windowLookupResult != IntPtr.Zero) return windowLookupResult;
            if (windowLookupHiddenFallback != IntPtr.Zero) return windowLookupHiddenFallback;
            return Process.GetCurrentProcess().MainWindowHandle;
        }

        private bool WindowLookup(IntPtr hWnd, IntPtr lParam)
        {
            uint owner;
            GetWindowThreadProcessId(hWnd, out owner);
            if (owner != (uint)lParam.ToInt64()) return true;
            windowLookupClassBuf.Length = 0;
            int classLen = GetClassName(hWnd, windowLookupClassBuf, windowLookupClassBuf.Capacity);
            if (classLen > 0 && string.Equals(windowLookupClassBuf.ToString(), "UnityWndClass", StringComparison.OrdinalIgnoreCase))
            {
                windowLookupUnity = hWnd;
                return false;
            }
            if (GetWindowTextLength(hWnd) == 0) return true;
            if (!IsWindowVisible(hWnd))
            {
                if (windowLookupHiddenFallback == IntPtr.Zero) windowLookupHiddenFallback = hWnd;
                return true;
            }
            if (windowLookupResult == IntPtr.Zero) windowLookupResult = hWnd;
            return true;
        }

        private bool TryInstallStartupHook(string name, Action install)
        {
            try { install(); return true; }
            catch (Exception error) { LogCritical("Harmony hook " + name + " failed: " + error); return false; }
        }

        private void Awake()
        {
            Log = Logger;
            Instance = this;
            OpenFileLog();
            TryInstallStartupHook("PickupObjectDatabase.Instance", () => new Harmony(PluginGuid).Patch(
                AccessTools.PropertyGetter(typeof(PickupObjectDatabase), "Instance"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveStockPickupLoad")));
            CheckStockPickupColdLoadPreemption();
            TryInstallStartupHook("GameManager.LoadMainMenu", () => new Harmony(PluginGuid).Patch(
                AccessTools.Method(typeof(GameManager), "LoadMainMenu"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "LoadMainMenuPostfix")));
            // #82: the native two-process run never emitted BeholsterChildBootstrap's log.
            // Install the additive boss-child hooks from the actual plugin lifecycle instead of
            // relying on that standalone Unity runtime attribute; both methods are idempotent.
            try { InstallBeholsterChildHooks(); }
            catch (Exception e) { LogCritical("Beholster child hooks failed: " + e); }
            try { InstallBlobulordPresentationHooks(); }
            catch (Exception e) { LogCritical("Blobulord presentation hooks failed: " + e); }
            // 诊断开关通道自检（#23）：run13/run14 用 `$env:ETGM_REPLICA_STRICT_OFF=1` 起跑，
            // 但副本侧日志一次都没出现 ⇒ 要么环境变量没到进程，要么开关没生效。这一行无条件打印，
            // 下一次跑测即可判定是"通道不通"还是"开关逻辑没走到"。
            LogBoth("diag env ETGM_REPLICA_STRICT_OFF="
                + (Environment.GetEnvironmentVariable("ETGM_REPLICA_STRICT_OFF") ?? "null"));

            // keep simulating when the window loses focus (mandatory for
            // dual-boxing and for real sessions where one side alt-tabs)
            Application.runInBackground = true;

            BindStartupConfig();

            InitRoomVisibilityDiagnostics();
            ParseArgs();
            InitializeParticipantIdentity();
            // Bind the socket before recovery so the port-derived identity
            // (unique per simultaneously running instance) also scopes the
            // recovery journal filename; otherwise all instances of one
            // installation share one recovery file and collide.
            StartListen();
            InitializePlayerName();
            InitializeRecovery();

            // The game auto-pauses when a window loses focus, which makes
            // multi-instance play impossible. Skipping GameManager.
            // OnApplicationFocus is safe: its focus flag only feeds the
            // auto-pause path we are disabling.
            try
            {
                Harmony h = new Harmony(PluginGuid);
                InstallStartupCoreHooks(h);
                InstallStartupCombatHooks(h);
                InstallStartupRoomInteractionHooks(h);
                InstallStartupPresentationHooks(h);
                InstallStartupRulesAndPickupHooks(h);
                InstallStartupProgressAndLifecycleHooks(h);
                Log.LogInfo("Harmony patches applied (focus-loss auto-pause disabled).");
            }
            catch (Exception e)
            {
                LogCritical("Harmony patch failed: " + e);
            }

            BeginVersionBadgeIdentity(typeof(EtgMultiplayerPlugin).Assembly.Location);
            LogBoth(PluginName + " v" + PluginVersion + " protocol " + WireProtocol.Revision + " initialized (" +
                    (HasManualPeer ? "client -> " + manualPeer : hosting ? "host OPEN" : "host, press panel to open") +
                    "). Press " + cfgToggleKey.Value + " to toggle the panel.");
        }

        private void BindStartupConfig()
        {
            steamSocketsRoomPolicy = new SteamSocketsRoomPolicy(Config);
            cfgListenPort = Config.Bind("Network", "ListenPort", 7777,
                "UDP port to listen on. Forward this port on your public IP to host.");
            cfgRemotePort = Config.Bind("Network", "RemotePort", 7777,
                "UDP port of the peer.");
            cfgSendRateHz = Config.Bind("Network", "SendRateHz", 60f,
                "Player state packets per second.");
            cfgShadowPlayerGuns = Config.Bind("Network", "ShadowPlayerGuns", true,
                "Use isolated shadow PlayerController for remote teammates' guns, beams, and weapon VFX (0Hz player bullets/beams).");
            cfgRemotePlayerArrivalExtrapolation = Config.Bind("Network", "RemotePlayerArrivalExtrapolation", false,
                "Experimental: use accepted pose arrival age for remote-player visual extrapolation; source velocity and prediction cap stay unchanged.");
            cfgRemotePlayout = Config.Bind("Network", "RemotePlayerPlayout", true,
                "远端玩家按发送端时间轴插值播放（自适应缓冲 60-300ms，随实测抖动收放），身体与动画同一时刻；"
                + "关掉则回到旧的「最新样本外推」。");
            cfgLogInterval = Config.Bind("Debug", "LogInterval", 5f,
                "Seconds between full diagnostic snapshots (-etgm-verbose-logs or ETGM_VERBOSE_LOGS=1).");
            cfgToggleKey = Config.Bind("UI", "PanelKey", KeyCode.F9,
                "Key to toggle the multiplayer panel in game.");
            cfgShareKey = Config.Bind("UI", "ShareKey", KeyCode.F,
                "Key that publishes a private equipment drop to the party.");
            cfgPickupCycleKey = Config.Bind("UI", "PickupCycleKey", KeyCode.V,
                "Key that cycles between nearby ground pickups.");
            cfgInviteKey = Config.Bind("UI", "InviteKey", KeyCode.F10,
                "Key that opens the Steam invite dialog for the current Steam room.");
            cfgDropInfoEnabled = Config.Bind("UI", "DropInfoEnabled", true,
                "Whether the left-side drop & NPC info panel is visible.");
            cfgDropInfoToggleKey = Config.Bind("UI", "DropInfoToggleKey", KeyCode.F8,
                "Key to toggle the left-side drop & NPC info panel.");
            cfgTeamHudDock = Config.Bind("UI", "TeamHudDock", "TopLeft",
                new ConfigDescription("Corner where the co-op team status HUD docks (TopLeft, TopRight, BottomLeft, BottomRight).",
                    new AcceptableValueList<string>("TopLeft", "TopRight", "BottomLeft", "BottomRight")));
            cfgTeamHudOffsetX = Config.Bind("UI", "TeamHudOffsetX", 0f,
                new ConfigDescription("Horizontal offset in 1080p reference pixels for the co-op team status HUD.",
                    new AcceptableValueRange<float>(-1000f, 1000f)));
            cfgTeamHudOffsetY = Config.Bind("UI", "TeamHudOffsetY", 0f,
                new ConfigDescription("Vertical offset in 1080p reference pixels for the co-op team status HUD.",
                    new AcceptableValueRange<float>(-1000f, 1000f)));
            BindEncounterGuardConfig();
            BindPitSweepConfig();
            cfgDebugFakeJoin = Config.Bind("Debug", "SteamBoardFakeJoin", false,
                "单设备调试：主菜单 Steam 房间页用 F7/F8 增减假人格子，预览四格大厅填充效果（只改显示，不影响真实联机）。");
            cfgDebugForceTurbo = Config.Bind("Debug", "ForceTurbo", false,
                "调试：强制打开 Turbo（写入存档标志 isTurboMode）以便在夹具里实测 D17 的敌人子弹速度倍率；只在显式打开时生效，默认关。");
            BindLayoutBarrierConfig();
            cfgDebugMode = Config.Bind("Debug", "Enabled", false,
                "Enable debug-only controls in the F9 panel.");
            // V-1 遗留①：逐帧记录帧时长（真实帧序）并在会话离开/卸载时落成 CSV
            // （`BepInEx/plugins/etgm_logs/frame-series-<pid>-<n>.csv`）。默认关：直方图
            // 回答不了"绝对 fps"与"停顿后是否回落"，而弱网归档需要这两条。
            cfgProfileFrameSeries = Config.Bind("Debug", "ProfileFrameSeries", false,
                "Record a per-frame series (real order) and dump it to etgm_logs/frame-series-*.csv "
                + "on session leave; needed for absolute fps and post-stall recovery.");
            FrameSeriesEnabled = cfgProfileFrameSeries.Value;
            cfgGodMode = Config.Bind("Debug", "GodMode", true,
                "Debug-only local invulnerability. Ignored when debug mode is disabled.");
            // P5-7/P5-8：默认开启神龛主机权威（包括客机与 Challenge Shrine / Blank 神龛交互）。
            cfgHostDifficultyV1 = Config.Bind("Gameplay", "HostDifficultyV1", "",
                "Difficulty preference for new locally hosted rooms.");
            cfgShrineAuthority = Config.Bind("Gameplay", "ShrineAuthorityV2", true,
                "P5-7/P5-8：神龛的消耗登记与收益由主机裁决（默认开，确保客机交互挑战神龛等由主机权威执行）。");
            ShrineAuthorityEnabled = cfgShrineAuthority.Value;
            cfgHeartStorageAuthority = Config.Bind("Gameplay", "HeartStorageAuthorityV2", true,
                "P5-11：生命分配器的 4 槽存储由主机权威（默认开，确保四端同步存心与取出）。");
            HeartStorageAuthorityEnabled = cfgHeartStorageAuthority.Value;
            // 门锁（本批判定④"任一人解锁即对全队开启"）与 P5-19 宝箱传送器：这两项**默认开**
            // （它们修的是"四端各自为政"的既有缺陷，关掉就等于退回原样，所以默认打开）。
            cfgDoorLockSync = Config.Bind("Gameplay", "DoorLockSync", true,
                "门锁同步：任一人解锁即对全队开启（默认开；关 = 每端各自的原生解锁行为）。");
            doorLockSyncEnabled = cfgDoorLockSync.Value;
            cfgChestCarryAuthority = Config.Bind("Gameplay", "ChestCarryAuthority", true,
                "P5-19：宝箱传送器由主机裁决落点与外观、跨层重放与权威移除（默认开）。");
            chestCarryAuthorityEnabled = cfgChestCarryAuthority.Value;
        }

        private void InstallStartupCoreHooks(Harmony h)
        {
            TryInstallStartupHook("EnemyGunFlipPrefix", () => h.Patch(AccessTools.Method(typeof(Gun), "HandleSpriteFlip"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("EnemyGunFlipPrefix"))));
            TryInstallStartupHook("EnemyGunDestroyed", () => h.Patch(AccessTools.Method(typeof(Gun), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("EnemyGunDestroyed"))));
            // patch one by one: a single broken target must not abort the rest
            TryInstallStartupHook("FocusSkip", () => h.Patch(typeof(GameManager).GetMethod("OnApplicationFocus", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("FocusSkip"))));
            try
            {
                TryInstallStartupHook("NativeFloorLoadFinalizer", () => h.Patch(typeof(GameManager).GetMethod("LoadNextLevel", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("LoadNextLevelHook")),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("LoadNextLevelPostfix")),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NativeFloorLoadFinalizer")));
                TryInstallStartupHook("FoyerProcessPlayerEnteredPrefix", () => h.Patch(
                    AccessTools.Method(typeof(Foyer), "ProcessPlayerEnteredFoyer", new Type[] { typeof(PlayerController) }),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("FoyerProcessPlayerEnteredPrefix"))));
            }
            catch (Exception e) { LogCritical("LoadNextLevel patch failed: " + e); }
            try
            {
                // client-side: frozen dummies must not count as live enemies,
                // otherwise rooms stay locked forever. HasActiveEnemies=false
                // keeps doors/seals open on the client (host drives pacing).
                TryInstallStartupHook("ClientHasNoActiveEnemies", () => h.Patch(typeof(Dungeonator.RoomHandler).GetMethod("HasActiveEnemies"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ClientHasNoActiveEnemies"))));
            }
            catch (Exception e) { LogCritical("HasActiveEnemies patch failed: " + e); }
            try
            {
                TryInstallStartupHook("SealRoomPostfix", () => h.Patch(typeof(Dungeonator.RoomHandler).GetMethod("SealRoom"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("SealRoomPostfix"))));
                TryInstallStartupHook("UnsealRoomPostfix", () => h.Patch(typeof(Dungeonator.RoomHandler).GetMethod("UnsealRoom"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("UnsealRoomPostfix"))));
            }
            catch (Exception e) { LogCritical("Seal patches failed: " + e); }
            try
            {
                MethodInfo onEnable = typeof(AIActor).GetMethod("OnEnable", BindingFlags.NonPublic | BindingFlags.Instance);
                if (onEnable != null)
                {
                    if (TryInstallStartupHook("EnemyEnableHook", () => h.Patch(onEnable, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("EnemyEnableHook")))))
                        Log.LogInfo("AIActor.OnEnable patched.");
                    EnsureOldKingPresentationHooks(h);
                }
                else LogCritical("AIActor.OnEnable not found!");
            }
            catch (Exception e) { LogCritical("OnEnable patch failed: " + e); }
            try
            {
                // R10.3: the two inputs of the authority's own death decision, read where the game
                // itself hands them over - `ApplyDamage` receives them and `Die` receives the direction
                // it will select the clip with.  Both stay host-side: a client's local damage never
                // decides a death.
                MethodInfo dieHook = AccessTools.Method(typeof(HealthHaver), "Die",
                    new Type[] { typeof(Vector2) });
                if (dieHook != null)
                {
                    if (TryInstallStartupHook("HealthHaverDieHook", () => h.Patch(dieHook, prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("HealthHaverDieHook")))))
                        Log.LogInfo("HealthHaver.Die patched.");
                }
                else LogCritical("HealthHaver.Die not found!");
                // #205/#212：`Die` 在**没有死亡剪辑**时同步调私有 `FinalizeDeath`（decompiled
                // 1310-1329）：`OnDeath` 先登记原生尸体，随后 `Destroy(gameObject)`。那个终局从不
                // 经过扫描的 `dead` 分支，所以在这里捕获它自己的事件，描述符由扫描取走。
                MethodInfo finalizeHook = AccessTools.Method(typeof(HealthHaver), "FinalizeDeath");
                if (finalizeHook != null)
                {
                    if (TryInstallStartupHook("HealthHaverFinalizeDeathPostfix", () => h.Patch(finalizeHook, postfix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("HealthHaverFinalizeDeathPostfix")))))
                        Log.LogInfo("HealthHaver.FinalizeDeath patched for the finalized-death descriptor.");
                }
                else LogCritical("HealthHaver.FinalizeDeath not found!");
                MethodInfo damageHook = AccessTools.Method(typeof(HealthHaver), "ApplyDamage",
                    new Type[] { typeof(float), typeof(Vector2), typeof(string),
                        typeof(CoreDamageTypes), typeof(DamageCategory), typeof(bool),
                        typeof(PixelCollider), typeof(bool) });
                if (damageHook != null)
                {
                    if (TryInstallStartupHook("HealthHaverDamageHook", () => h.Patch(damageHook, prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("HealthHaverDamageHook")))))
                        Log.LogInfo("HealthHaver.ApplyDamage patched for the death cause.");
                }
                else LogCritical("HealthHaver.ApplyDamage not found!");
                // R10.3 (plan 13.4.6): the one native call that means "this body is deliberately
                // erased".  It is what the game itself uses for the dissolve/evaporate path, so the
                // corpse policy of the terminal descriptor follows the game's own decision.
                MethodInfo eraseHook = AccessTools.Method(typeof(AIActor), "EraseFromExistence",
                    new Type[] { typeof(bool) });
                if (eraseHook != null)
                {
                    if (TryInstallStartupHook("EnemyErasePrefix", () => h.Patch(eraseHook, prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("EnemyErasePrefix")))))
                        Log.LogInfo("AIActor.EraseFromExistence patched for the corpse policy.");
                }
                else LogCritical("AIActor.EraseFromExistence not found!");
                // #205：SpawnShardsOnDeath 的碎片簇事实（主机 → 全体，Event/ReliableNoNagle 加法型 0x1B）。
                // 只观测原生死亡链自己产生的 debris（AllDebris 差集），不改写伤害/物理/死亡权威。
                MethodInfo shardHook = AccessTools.Method(typeof(SpawnShardsOnDeath), "HandleShardSpawns");
                if (shardHook != null)
                {
                    if (TryInstallStartupHook("ShardSpawnPostfix", () => h.Patch(shardHook,
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShardSpawnPrefix")),
                        postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShardSpawnPostfix")))))
                        Log.LogInfo("SpawnShardsOnDeath.HandleShardSpawns patched for the shard-fx facts.");
                }
                else LogCritical("SpawnShardsOnDeath.HandleShardSpawns not found!");
            }
            catch (Exception e) { LogCritical("Death-descriptor hooks failed: " + e); }
        }

        private void InstallStartupCombatHooks(Harmony h)
        {
            try { InstallCombatHooks(h); }
            catch (Exception e) { LogCritical("Combat hooks failed: " + e); }
            try { InstallProjectileHooks(h); }
            catch (Exception e) { LogBoth("Projectile hooks failed: " + e); }
            try { InstallMovingHazardPhysics(h); }
            catch (Exception e) { LogBoth("Moving hazard physics hooks failed: " + e); }
            try { InstallPlayerShotHooks(h); }
            catch (Exception e) { LogBoth("Player shot hooks failed: " + e); }
            try { InstallShooterContactHook(h); }
            catch (Exception e) { LogBoth("Shooter contact hook failed: " + e); }
            try { InstallPlayerMeshHooks(h); }
            catch (Exception e) { LogBoth("Player mesh hooks failed: " + e); }
            try { InstallPlayerCheeseHooks(h); }
            catch (Exception e) { LogBoth("Player cheese hooks failed: " + e); }
            try { InstallPlayerCardboardHooks(h); }
            catch (Exception e) { LogBoth("Player cardboard hooks failed: " + e); }
            TryInstallStartupHook("InstallPlayerCigaretteHooks", () => InstallPlayerCigaretteHooks(h));
            TryInstallStartupHook("InstallPlayerDownwellAfterImageHooks", () => InstallPlayerDownwellAfterImageHooks(h));
            TryInstallStartupHook("InstallCompanionPetHooks", () => InstallCompanionPetHooks(h));
            TryInstallStartupHook("InstallPlayerBattleStandardHooks", () => InstallPlayerBattleStandardHooks(h));
            TryInstallStartupHook("InstallPlayerRageFaceHooks", () => InstallPlayerRageFaceHooks(h));
            TryInstallStartupHook("InstallPlayerJetpackHooks", () => InstallPlayerJetpackHooks(h));
            TryInstallStartupHook("InstallGunLightHooks", () => InstallGunLightHooks(h));
            TryInstallStartupHook("InstallTalkingGunHooks", () => InstallTalkingGunHooks(h));
            TryInstallStartupHook("InstallBlackHolePresentationHooks", () => InstallBlackHolePresentationHooks(h));
            TryInstallStartupHook("InstallInstantSingleHooks", () => InstallInstantSingleHooks(h));
            TryInstallStartupHook("InstallInstantSingleVisualHooks", () => InstallInstantSingleVisualHooks(h));
            try { InstallCompatProjectileImpactVfxHooks(h); }
            catch (Exception ex) { LogBoth("CompatProjectileImpactVfx hooks failed: " + ex.Message); }
            try { InstallGunPresentationHooks(h); remoteGunVfxReplay = ReplayRemoteHandGunVfx; }
            catch (Exception e) { LogBoth("Gun presentation hooks failed: " + e); }
            try { InstallBigShotgunPresentationHooks(h); }
            catch (Exception e) { LogBoth("Big Shotgun presentation hooks failed: " + e); }
            try { InstallInstantSlowHooks(h); }
            catch (Exception e) { LogBoth("Instant slow hooks failed: " + e); }
            try { InstallPredatorLockOnHooks(h); }
            catch (Exception e) { LogBoth("Predator lock-on hooks failed: " + e); }
            try { InstallPlayerProjectileTargetHooks(h); }
            catch (Exception e) { LogBoth("Player projectile target hooks failed: " + e); }
            try { InstallBlueGuonOrbitalHooks(h); }
            catch (Exception e) { LogBoth("Blue Guon orbital hooks failed: " + e); }
            try
            {
                TryInstallStartupHook("InstallPlayerExplosionDamageHooks", () => InstallPlayerExplosionDamageHooks(h));
                TryInstallStartupHook("InstallPlayerChainLightningDamageHooks", () => InstallPlayerChainLightningDamageHooks(h));
                TryInstallStartupHook("InstallPlayerLifeOrbBurstHooks", () => InstallPlayerLifeOrbBurstHooks(h));
                TryInstallStartupHook("InstallPlayerInstantEffectDamageHooks", () => InstallPlayerInstantEffectDamageHooks(h));
                TryInstallStartupHook("InstallKnifeDamageHooks", () => InstallKnifeDamageHooks(h));
                TryInstallStartupHook("InstallSwordDamageHooks", () => InstallSwordDamageHooks(h));
                TryInstallStartupHook("InstallBigShotgunHooks", () => InstallBigShotgunHooks(h));
            }
            catch (Exception e) { LogBoth("Player native damage hooks failed: " + e); }
            try { InstallRocketHooks(h); }
            catch (Exception e) { LogBoth("Rocket hooks failed: " + e); }
            try { InstallVitalsHooks(h); InstallEnemyProjectileSpeedHooks(h); }
            catch (Exception e) { LogBoth("Vitals hooks failed: " + e); }
            try { InstallTargetHooks(h); }
            catch (Exception e) { LogBoth("Target hooks failed: " + e); }
        }

        private void InstallStartupRoomInteractionHooks(Harmony h)
        {
            try { InstallNetworkRoomHooks(h); }
            catch (Exception e) { LogBoth("Room hooks failed: " + e); }
            try { InstallKeyOptionsHooks(h); }
            catch (Exception e) { LogBoth("Key options hooks failed: " + e); }
            try { InstallFloorHooks(h); }
            catch (Exception e) { LogBoth("Floor hooks failed: " + e); }
            try { InstallCrestConversationHooks(h); }
            catch (Exception e) { LogBoth("Crest conversation hooks failed: " + e); }
            try { InstallNpcInteractionHooks(h); }
            catch (Exception e) { LogBoth("NPC interaction hooks failed: " + e); }
            try { InstallNpcRewardOriginHooks(h); }
            catch (Exception e) { LogBoth("NPC reward origin hooks failed: " + e); }
            try { InstallNpcGunPaymentHooks(h); }
            catch (Exception e) { LogBoth("NPC gun payment hooks failed: " + e); }
            try { InstallNpcContributionHooks(h); }
            catch (Exception e) { LogBoth("NPC contribution hooks failed: " + e); }
            try { InstallGenerationDiagHooks(h); }
            catch (Exception e) { LogBoth("Generation diagnostics hooks failed: " + e); }
            try { InstallGenerationRandomHooks(h); }
            catch (Exception e) { LogBoth("Generation random hooks failed: " + e); }
            try { InstallGenerationAuthorityHooks(h); }
            catch (Exception e) { LogBoth("Generation authority hooks failed: " + e); }
            try { InstallEncounterGuardHooks(h); }
            catch (Exception e) { LogBoth("Encounter guard hooks failed: " + e); }
            try { InstallExitGateHooks(h); }
            catch (Exception e) { LogBoth("Exit gate hooks failed: " + e); }
            try { InstallFoyerGateHooks(h); }
            catch (Exception e) { LogBoth("Foyer gate hooks failed: " + e); }
            try { InstallEnvironmentHooks(h); }
            catch (Exception e) { LogBoth("Environment hooks failed: " + e); }
            TryInstallStartupHook("InstallRatTrapdoorHooks", () => InstallRatTrapdoorHooks(h));
            try { InstallRatBossRoomHooks(h); }
            catch (Exception e) { LogBoth("Rat boss room hooks failed: " + e); }
            try { InstallNativeEnemyObstacleHooks(h); }
            catch (Exception e) { LogBoth("Native quarantine obstacle hooks failed: " + e); }
            try { InstallNativeEnemyPlacementHooks(h); }
            catch (Exception e) { LogBoth("Native quarantine placement hooks failed: " + e); }
            try { InstallEnemyReplicaLifecycleHooks(h); }
            catch (Exception e) { LogBoth("Enemy replica lifecycle hooks failed: " + e); }
            try { InstallEnemyTransmogrifyHooks(h); }
            catch (Exception e) { LogBoth("Enemy transmogrify hooks failed: " + e); }
            try { InstallCompanionAdmissionHooks(h); }
            catch (Exception e) { LogBoth("Companion admission hooks failed: " + e); }
            try { InstallMineCartHooks(h); }
            catch (Exception e) { LogBoth("Mine cart hooks failed: " + e); }
            try { InstallGoopHooks(h); }
            catch (Exception e) { LogBoth("Goop hooks failed: " + e); }
            try { InstallBlankHooks(h); }
            catch (Exception e) { LogBoth("Blank hooks failed: " + e); }
            try { InstallActiveItemHooks(h); }
            catch (Exception e) { LogBoth("Active-item hooks failed: " + e); }
            try { InstallAllocHooks(h); }
            catch (Exception e) { LogBoth("Alloc hooks failed: " + e); }
            try { InstallBackgroundInputGuard(h); }
            catch (Exception e) { LogBoth("Background input guard failed: " + e); }
            try { InstallConsumablesHudHooks(h); }
            catch (Exception e) { LogBoth("Coin counter hooks failed: " + e); }
            try { InstallDeathSummaryHooks(h); }
            catch (Exception e) { LogBoth("Death summary hooks failed: " + e); }
        }

        private void InstallStartupPresentationHooks(Harmony h)
        {
            try { InstallEnemyStatusHooks(h); }
            catch (Exception e) { LogBoth("Enemy status hooks failed: " + e); }
            try { InstallEnemyLaserHooks(h); }
            catch (Exception e) { LogBoth("Enemy laser sight hooks failed: " + e); }
            try { InstallMimicBeamHooks(h); }
            catch (Exception e) { LogBoth("Mimic beam hooks failed: " + e); }
            try { InstallDaggerReticleHooks(h); }
            catch (Exception e) { LogBoth("Dagger reticle hooks failed: " + e); }
            try { InstallNativeExplosionHooks(h); }
            catch (Exception e) { LogBoth("Native explosion hooks failed: " + e); }
            try { InstallCompatExploderVfxHooks(h); }
            catch (Exception e) { LogBoth("Compat exploder VFX hooks failed: " + e); }
            TryInstallStartupHook("InstallFuselierTrapHooks", () => InstallFuselierTrapHooks(h));
            try { InstallBashelliskDeathCapture(h); }
            catch (Exception e) { LogBoth("Bashellisk death hooks failed: " + e); }
            try { InstallHelicopterDeathCapture(h); }
            catch (Exception e) { LogBoth("Helicopter death hooks failed: " + e); }
            try { InstallBossDialogueHook(h); }
            catch (Exception e) { LogBoth("Boss dialogue hook failed: " + e); }
            try
            {
                TryInstallStartupHook("InstallNativeCorpseHooks", () => InstallNativeCorpseHooks(h));
                TryInstallStartupHook("InstallCorpsePresentationHooks", () => InstallCorpsePresentationHooks(h));
            }
            catch (Exception e) { LogBoth("Native corpse hooks failed: " + e); }
            try { InstallTreadnaughtPresentationHooks(h); }
            catch (Exception e) { LogBoth("Treadnaught presentation hooks failed: " + e); }
            try { InstallBeholsterChargeHooks(h); }
            catch (Exception e) { LogBoth("Beholster charge hooks failed: " + e); }
            try { InstallMeduziPresentationHooks(h); }
            catch (Exception e) { LogBoth("Meduzi presentation hooks failed: " + e); }
                            try { InstallCannonbalrogEyeHooks(h); }
            catch (Exception e) { LogBoth("Cannonbalrog eye hooks failed: " + e); }
            // #77：子弹王侍从的两个一次性原生副作用（DropScepter / LoseHat）+ 死亡 show 接管。
            // 装不上（MethodInfo 为 null）时 InstallBulletKingHooks 抛 MissingMemberException，
            // 这里按既有口径记一条错误、不影响其它 hook。
            try { InstallBulletKingHooks(h); }
            catch (Exception e) { LogBoth("Bullet king hooks failed: " + e); }
            try { InstallAuthoredAudioCaptureHooks(h); }
            catch (Exception e) { LogBoth("Authored audio capture hooks failed: " + e); }
            // #372：敌人脚本**直接调用** `AkSoundEngine.PostEvent` 的音效（不经四个动画
            // 事件站点）。只捕获宿主解析到已联网敌人的调用，其余原样放行。
            try { InstallEnemyScriptAudio(h); }
            catch (Exception e) { LogBoth("Enemy script audio hooks failed: " + e); }
            // #318/g2-direct-audio 的 SFX 半边：枪龙 `OnBossDeath` 直调的
            // `Play_BOSS_dragun_thunder_01` 不在上面四个调用点白名单里，走自己的 prefix，
            // 复用**现有**敌人通道（不新增 site，site 5/6 已是枪/鸭通道）。
            try { InstallDragunThunderAudio(h); }
            catch (Exception e) { LogBoth("Dragun thunder audio hooks failed: " + e); }
            // #368：通用敌人具名 VFX（帧事件转译器 + PlayVfx/StopVfx/OnPreDeath 捕获）。形状不符时整条通道不启用。
            try { InstallEnemyVfxHooks(h); }
            catch (Exception e) { LogBoth("Enemy VFX hooks failed: " + e); }
            try { InstallReinforcementVfx(h); }
            catch (Exception e) { LogBoth("Reinforcement VFX observation hook failed: " + e); }
            TryInstallStartupHook("InstallStatusCrystalHooks", () => InstallStatusCrystalHooks(h));
            try { InstallEnemyChildAnimatorHooks(h); }
            catch (Exception e) { LogBoth("Enemy child animator hooks failed: " + e); }
            // #370：通用死亡附属物（头盔脱落 + 死亡 debris launcher）的主机捕获事实通道。
            try { InstallEnemyDeathDropHooks(h); }
            catch (Exception e) { LogBoth("Enemy death drop hooks failed: " + e); }
            // #220：本机玩家枪/duck 的原生 PostEvent/SetSwitch 观察（只读参数，不替换调用）。
            try { InstallAuthoredAudioGunCaptureHooks(h); }
            catch (Exception e) { LogBoth("Authored audio gun capture hooks failed: " + e); }
            TryInstallStartupHook("PlayerImpactAudioInstall", () => PlayerImpactAudioInstall(LogBoth));
            // #639：玩家火烧满时原生那一次 12 粒红径向爆点（本机 PlayerController.LateUpdate 作用域）。
            try { InstallPlayerBurnBurstHooks(h); }
            catch (Exception e) { LogBoth("Player burn burst hooks failed: " + e); }
            // #640/#647：玩家道具的一次性 poof（Blink 翻滚起止、SmokeBomb 潜入/解除）。
            try { InstallPlayerItemPoofHooks(h); }
            catch (Exception e) { LogBoth("Player item poof hooks failed: " + e); }
            // PR17：固定世界坐标的一次性物品特效（LootEngine.DoDefaultItemPoof，临时号 0x3E）。
            try { InstallCompatWorldPointVfxHooks(h); }
            catch (Exception e) { LogBoth("Compat world-point VFX hooks failed: " + e); }
            TryInstallStartupHook("InstallPlayerDustHooks", () => InstallPlayerDustHooks(h));
            TryInstallStartupHook("InstallConsumablePickupVfxHooks", () => InstallConsumablePickupVfxHooks(h));
            try { InstallCompatAttachedVfxHooks(h); }
            catch (Exception e) { LogBoth("Compat attached VFX hooks failed: " + e); }
        }

        private void InstallStartupRulesAndPickupHooks(Harmony h)
        {
            // P5-10：Magnificence 全局掉落调控器（四人共享一个计数器，主机权威）。
            try { InstallMagnificenceHooks(h); }
            catch (Exception e) { LogBoth("Magnificence hooks failed: " + e); }
            // P5-26：Jammed 判定（主机用四人 Curse 均值掷一次 + 广播；客户端只重放）。
            try { InstallJammedHooks(h); }
            catch (Exception e) { LogBoth("Jammed hooks failed: " + e); }
            try { RegisterDifficultyScalingPatches(h); }
            catch (Exception e) { LogBoth("Difficulty scaling hooks failed: " + e); }
            try { RegisterDifficultyRewardsPatches(h); }
            catch (Exception e) { LogBoth("Difficulty rewards hooks failed: " + e); }
            try { RegisterDifficultyElitePatches(h); }
            catch (Exception e) { LogBoth("Difficulty elite hooks failed: " + e); }
            try { RegisterDifficultyBossPatches(h); }
            catch (Exception e) { LogBoth("Difficulty boss hooks failed: " + e); }
            try { RegisterDifficultyModesPatches(h); }
            catch (Exception e) { LogBoth("Difficulty modes hooks failed: " + e); }
            // P5-5：Lord of the Jammed（唯一触发点 `Dungeon.SpawnCurseReaper`；主机按四人均值裁决，
            // 每端各有一只本地原生实体，客户端只按主机裁决生/灭）。
            try { InstallLordOfTheJammedHooks(h); }
            catch (Exception e) { LogBoth("Lord of the Jammed hooks failed: " + e); }
            ConfigureBlankBossCapRoute(MsgBlankBossCap);
            TryInstallStartupHook("InstallSharedKeysHooks", () => InstallSharedKeysHooks(h));
            TryInstallStartupHook("InstallBlankBossCapHooks", () => InstallBlankBossCapHooks(h));
            // 门锁（本批判定④）：`DungeonDoorController`/`InteractableLock` 的解锁入口。
            try { InstallDoorLockHooks(h); }
            catch (Exception e) { LogBoth("Door lock hooks failed: " + e); }
            try { InstallDoorLordSceneHooks(h); }
            catch (Exception e) { LogBoth("Door Lord scene hooks failed: " + e); }
            // P5-19：宝箱传送器（`ChestTeleporterItem.DoEffect` 缓存 + `LaunchChestSpawns` 换层重放）。
            try { InstallChestCarryHooks(h); }
            catch (Exception e) { LogBoth("Chest carry hooks failed: " + e); }
            // P5-19①（Revision 65）：地图点选传送（已访问授权 + 主机房间校验，fail closed）。
            try { InstallMapTeleportHooks(h); }
            catch (Exception e) { LogBoth("Map teleport hooks failed: " + e); }
            // P5-7/P5-8：神龛（`ShrineController` / `AdvancedShrineController` 的交互入口）。
            try { InstallShrineHooks(h); }
            catch (Exception e) { LogBoth("Shrine hooks failed: " + e); }
            // P5-11：生命分配器（`HealthPickup` 的存入与 `HeartDispenser` 的取出/每层清零）。
            try { InstallHeartStorageHooks(h); }
            catch (Exception e) { LogBoth("Heart storage hooks failed: " + e); }
            try { InstallBossAssemblyHooks(h); }
            catch (Exception e) { LogBoth("Boss assembly hooks failed: " + e); }
            try { InstallMinigameAuthorityHooks(h); }
            catch (Exception e) { LogBoth("Minigame authority hooks failed: " + e); }
            try { InstallPickupHooks(h); }
            catch (Exception e) { LogBoth("Pickup hooks failed: " + e); }
        }

        private void InstallStartupProgressAndLifecycleHooks(Harmony h)
        {
            TryInstallStartupHook("HuntProgressPostfix", () => h.Patch(AccessTools.Method(typeof(MonsterHuntProgress), "ProcessKill"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HuntProgressPostfix")));
            TryInstallStartupHook("StatueHuntProgressPostfix", () => h.Patch(AccessTools.Method(typeof(MonsterHuntProgress), "ProcessStatuesKill"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StatueHuntProgressPostfix")));
            TryInstallStartupHook("EnemyKillStatTranspiler", () => h.Patch(AccessTools.Method(typeof(GameStatsManager), "RegisterStatChange"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyKillStatTranspiler")));
            TryInstallStartupHook("BossFlagProgressTranspiler", () => h.Patch(AccessTools.Method(typeof(AIActor), "HandleRewards"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler")));
            TryInstallStartupHook("BossFlagProgressTranspiler", () => h.Patch(AccessTools.Method(typeof(BulletBroDeathController), "OnDeath"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler")));
            TryInstallStartupHook("BossFlagProgressTranspiler", () => h.Patch(AccessTools.Method(typeof(BossStatuesController), "OnStatueDeath"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler")));
            foreach (Type controller in new[] { typeof(DraGunDeathController), typeof(AdvancedDraGunDeathController) })
                TryInstallStartupHook("BossFlagProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(controller, "OnDeathExplosionsCR")),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler")));
            TryInstallStartupHook("BossFlagProgressTranspiler", () => h.Patch(AccessTools.Method(typeof(Dungeonator.Dungeon), "FloorCleared"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler")));
            TryInstallStartupHook("JammedBossAchievementTranspiler", () => h.Patch(AccessTools.Method(typeof(AIActor), "PreDeath"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "JammedBossAchievementTranspiler")));
            TryInstallStartupHook("PersonalCharacterProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(InfinilichDeathController), "OnDeathExplosionsCR")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalCharacterProgressTranspiler")));
            TryInstallStartupHook("BossFlagProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(InfinilichDeathController), "OnDeathExplosionsCR")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler")));
            TryInstallStartupHook("SuperRushMetaProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(InfinilichDeathController), "OnDeathExplosionsCR")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SuperRushMetaProgressTranspiler")));
            TryInstallStartupHook("LichParadoxProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(InfinilichDeathController), "OnDeathExplosionsCR")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "LichParadoxProgressTranspiler")));
            TryInstallStartupHook("BossFlagProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(PilotPastController), "HandleBossKilled")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler")));
            TryInstallStartupHook("StoryPastProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(PilotPastController), "HandleBossKilled")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StoryPastProgressTranspiler")));
            TryInstallStartupHook("PastSceneStartPrefix", () => h.Patch(AccessTools.Method(typeof(PilotPastController), "EndPastSuccess"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneStartPrefix")));
            TryInstallStartupHook("StoryPastProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(PilotPastController), "EndPastSuccess")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StoryPastProgressTranspiler")));
            TryInstallStartupHook("BossFlagProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(ConvictPastController), "HandleBossKilled")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler")));
            TryInstallStartupHook("StoryPastProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(ConvictPastController), "HandleBossKilled")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StoryPastProgressTranspiler")));
            TryInstallStartupHook("BossFlagProgressTranspiler", () => h.Patch(AccessTools.Method(typeof(PastLabMarineController), "OnBossKilled"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler")));
            TryInstallStartupHook("StoryPastProgressTranspiler", () => h.Patch(AccessTools.Method(typeof(PastLabMarineController), "OnBossKilled"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StoryPastProgressTranspiler")));
            TryInstallStartupHook("BossFlagProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(GuidePastController), "HandleBossKilled")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler")));
            TryInstallStartupHook("StoryPastProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(GuidePastController), "HandleBossKilled")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StoryPastProgressTranspiler")));
            TryInstallStartupHook("StoryPastProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(RobotPastController), "OnBossKilled_CR")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StoryPastProgressTranspiler")));
            TryInstallStartupHook("PersonalCharacterProgressTranspiler", () => h.Patch(AccessTools.Method(typeof(BulletPastRoomController), "TriggerBulletmanEnding"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalCharacterProgressTranspiler")));
            TryInstallStartupHook("BossFlagProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(CoopPastController), "HandleIntro")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler")));
            TryInstallStartupHook("BossFlagProgressTranspiler", () => h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(LichDeathController), "HandleDoubleLichPostDeathCR")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler")));
            try { InstallLifecycleHooks(h); }
            catch (Exception e) { LogBoth("Lifecycle hooks failed: " + e); }
            try { InstallTeleportOverlapGhostPatches(h); }
            catch (Exception e) { LogBoth("Teleport overlap ghost hooks failed: " + e); }
            try { InstallCoopPastDuelHooks(h); }
            catch (Exception e) { LogBoth("CoopPast duel hooks failed: " + e); }
            try { InstallGuideReplayHooks(h); }
            catch (Exception e) { LogBoth("Guide replay hooks failed: " + e); }
            try { InstallConvictReplayHooks(h); }
            catch (Exception e) { LogBoth("Convict replay hooks failed: " + e); }
            TryInstallStartupHook("InstallPastSceneHooks", () => InstallPastSceneHooks(h));
            TryInstallStartupHook("InstallSequentialPastHooks", () => InstallSequentialPastHooks(h));
            try { InstallGunonReplayHooks(h); }
            catch (Exception e) { LogBoth("Gunon replay hooks failed: " + e); }
            try { InstallNetworkMenuHooks(h); }
            catch (Exception e) { LogBoth("Native network menu hooks failed: " + e); }
            try { InstallResultExitHooks(h); }
            catch (Exception e) { LogBoth("Result exit hooks failed: " + e); }
            try { InstallNpcCoopFixesHooks(h); }
            catch (Exception e) { LogBoth("NPC coop fixes hooks failed: " + e); }
            try { InstallCultistSelectionHooks(h); }
            catch (Exception e) { LogBoth("Cultist selection hooks failed: " + e); }
            try { InstallMasteryAndHiddenFloorHooks(h); }
            catch (Exception e) { LogBoth("Mastery and hidden floor hooks failed: " + e); }
            try { InstallShadowPlayerHooks(h); }
            catch (Exception e) { LogBoth("Shadow player hooks failed: " + e); }
            TryInstallStartupHook("InstallSuperhotHooks", () => InstallSuperhotHooks(h));
        }

        private RunDifficultyRules LoadLocalHostDifficultyPreference()
        {
            RunDifficultyRules rules;
            return RunDifficultyRules.TryParseConfigString(cfgHostDifficultyV1.Value, out rules)
                ? rules : RunDifficultyRules.CreateNormal();
        }

        private void SaveLocalHostDifficultyPreference(RunDifficultyRules rules)
        {
            cfgHostDifficultyV1.Value = rules.ToConfigString();
        }

        private void ParseArgs()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    if (string.Compare(a, "-etgm-listen", true) == 0 && i + 1 < args.Length)
                    {
                        int p;
                        if (int.TryParse(args[i + 1], out p) && p > 0 && p <= 65535) requestedListenPort = p;
                    }
                    else if (string.Compare(a, "-etgm-connect", true) == 0 && i + 1 < args.Length)
                    {
                        IPEndPoint target;
                        if (ParseConnectTarget(args[i + 1], cfgRemotePort.Value, out target))
                        {
                            // 句柄要等 UDP adapter 绑定之后才能分配（`StartListen` 在 `ParseArgs` 之后），
                            // 所以这里只记下目标；绑定成功后再由 `ApplyPendingConnectTarget` 变成对端。
                            pendingConnectEndpoint = target;
                            ipField = target.Address.ToString();
                            link = LinkState.Connecting;
                        }
                        else Log.LogWarning("-etgm-connect requires an IPv4 address or IPv4:port; ignoring invalid target.");
                    }
                    else if (string.Compare(a, "-etgm-autohost", true) == 0)
                    {
                        hosting = true;
                    }
                    else if (string.Compare(a, "-etgm-godmode", true) == 0 && i + 1 < args.Length)
                    {
                        bool value;
                        if (bool.TryParse(args[i + 1], out value)) godModeOverride = value;
                    }
                    else if (string.Compare(a, "-etgm-perf", true) == 0)
                    {
                        perfReportAlways = true;
                    }
                    else if (string.Compare(a, "-etgm-verbose-logs", true) == 0)
                    {
                        verboseLogs = true;
                    }
                    else if (string.Compare(a, "-etgm-frame-series", true) == 0)
                    {
                        // V-1 遗留①：命令行开关优先于配置（与 `-etgm-godmode` 同形），
                        // 这样四端 runner 不必改写被 stage 的 config 就能拿到全帧序列。
                        bool seriesValue;
                        FrameSeriesEnabled = i + 1 < args.Length && bool.TryParse(args[i + 1], out seriesValue)
                            ? seriesValue : true;
                    }
                    else if (string.Compare(a, "-etgm-debug", true) == 0)
                    {
                        bool value;
                        debugModeOverride = i + 1 < args.Length && bool.TryParse(args[i + 1], out value) ? value : true;
                    }
                    else if (string.Compare(a, "-etgm-showui", true) == 0)
                    {
                        panelOpen = true;
                    }
                    else if (string.Compare(a, "-etgm-tag", true) == 0 && i + 1 < args.Length)
                    {
                        tag = args[i + 1];
                    }
                    else if (string.Compare(a, "-etgm-window", true) == 0 && i + 1 < args.Length)
                    {
                        string[] wh = args[i + 1].Split('x');
                        int w, h;
                        if (wh.Length == 2 && int.TryParse(wh[0], out w) && int.TryParse(wh[1], out h))
                        {
                            winW = w; winH = h; wantWindow = true;
                        }
                    }
                    else if (string.Compare(a, "-etgm-pos", true) == 0 && i + 1 < args.Length)
                    {
                        string[] xy = args[i + 1].Split(',');
                        int x, y;
                        if (xy.Length == 2 && int.TryParse(xy[0], out x) && int.TryParse(xy[1], out y))
                        {
                            winX = x; winY = y; wantWindowPosition = true;
                        }
                    }
                    else if (string.Compare(a, "-etgm-steam-backend", true) == 0 && i + 1 < args.Length)
                    {
                        // 计划 11.4：迁移期两种后端同时在世，必须显式选择且两端相同；房间 metadata 的
                        // `t=`（ActiveSteamTransportCapability）跟着这个选择走，日志里对不上就能看出来。
                        string backendValue = args[i + 1];
                        if (string.Compare(backendValue, "sockets", true) == 0
                            || string.Compare(backendValue, "sns", true) == 0)
                        {
                            requestedSteamBackend = SteamBackendKind.Sockets;
                        }
                        else if (string.Compare(backendValue, "p2p", true) == 0
                            || string.Compare(backendValue, "legacy", true) == 0)
                        {
                            requestedSteamBackend = SteamBackendKind.LegacyP2P;
                        }
                        else
                        {
                            Log.LogWarning("-etgm-steam-backend got an unknown value " + backendValue
                                + "; keeping " + TransportName(TransportKind.Steam) + ".");
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Log.LogWarning("Arg parse failed: " + e.Message);
            }
        }

        private void Update()
        {
            // unscaled: keep the transport and ghosts alive even when the game
            // pauses itself (Time.timeScale = 0)
            float dt = Time.unscaledDeltaTime;
            // The frame delta IS the stutter signal the release gates talk
            // about; the plugin's own Update duration is a separate metric.
            ProfileBeginFrame(dt);
            double profileFrameStart = Time.realtimeSinceStartup;
            ProfileBegin();
            TickFileLog(dt);
            // #308：帧首 tick 一次 arm 轮换；本帧所有消费者（候选门控/探针）读同一个 Current。
            // 默认 ETGM_PERF_ARMS 未设（Count=1）时 Current 恒 0、Candidate 恒 false，不分配。
            PerfArms.Tick(Time.realtimeSinceStartup);
            TickCrestConversation();
            // #389：原生右上角面板占位时，时钟与角标整体下移（只读原生矩形，不改它）。
            TickHudCorner();
            TickNpcResponses(false);
            TickNpcConversationLocks(false);
            TickNpcTransactions();
            // Instance lazily creates GameManager; only native startup may do that.
            if (!GameManager.HasInstance)
            {
                ProfileMark("prelude");
                ProfileFrame(Time.realtimeSinceStartup - profileFrameStart);
                return;
            }
            TickFramePrelude();

            TickFrameInput(dt);
            TickFrameReceive();
            TickGunSoulReset();
            reconnectWait.Tick(this);
            if (gunSoulReset != null && gunSoulReset.frame.phase < 3)
            {
                // The normal room tick is below this return. Only pump the ordered
                // topology dependency here, not room observations or gameplay.
                if (IsClient ? drillRoomAppliedSequence < gunSoulReset.frame.topologyCut : gunSoulReset.waitingForTopology)
                    TickDrillRooms();
                TickNativeSessionExit();
                TickNativeSessionExitTeardown();
                TickPeerMaintenance(dt);
                TickSend(dt);
                if (udpTransport != null) udpTransport.TickNetworkEmulation();
                workGovernor.EndFrame((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency), dt * 1000.0);
                AllocFrameEnd();
                ProfileMark("reset");
                ProfileFrame(Time.realtimeSinceStartup - profileFrameStart);
                return;
            }
            TickFrameControl(dt);
            TickFrameActors(dt);
            TickFrameShotsAndMeshes(dt);
            TickFramePresentation(dt);
            TickFrameStateAndRooms(dt);
            TickFrameWorld(dt);
            TickFrameTail(dt);
            // R6 (plan 9.2.1/9.2.2): the frame closes with union, exclusive and
            // unknown times published next to the frame distribution.
            workGovernor.EndFrame((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency), dt * 1000.0);
            // #242/#23：GC 节拍器**已停用**（2026-10-19 实机判定失败）。
            // 证据（build/gcpace-run2-20261019-0128，head=7918b357，含本机制）：
            //   * 主机 boss 窗引擎收集 56→43（-23%，确实挪走了一部分）；
            //   * 客机 47→46，**等于没挪**——整段战斗没有安全窗口（missed=571 ≈ 114 秒无窗口）；
            //   * 客机 >100ms 帧 47→83、非 GC 的 >50ms 帧 33→391，帧率由 ~25fps 跌到 12~15fps，两轮复现；
            //   * 根因一：`frozen`（`Time.timeScale<=0.05`）把**打击停顿 hitstop** 当成安全窗口，
            //     日志实测 boss 战中途命中并强制收了 187MB——正是要避免的"战斗中收"；
            //   * 根因二：强制收集后堆在 480↔746MB 之间摆动，Boehm 的收集成本随堆线性增长，
            //     强行收反而让后续引擎收集更贵。
            // 结论：这条路在客机侧不成立，已回退；保留 `src/EtgMultiplayerGcPacer.cs` 作为失败记录，
            // 不再接入 Update。详见票 #242。
            TickLog(dt);
            AllocFrameEnd();
            ProfileMark("epilogue");
            ProfileFrame(Time.realtimeSinceStartup - profileFrameStart);
        }

        private void TickFramePrelude()
        {
            SyncUiLanguageState();
            TickNpcGunslingTasks(false);
            TickNpcWinchesterGames();
            // The native Gunon yield may be pending forever; its watchdog cannot live only in
            // that coroutine. TickGunonReplays polls bounds without advancing a pending yield.
            TickGunonReplays();
            TickGuideReplays();
            TickConvictReplays();
            TickSequentialPastTransition();
            // ALLOC-ATTR 帧首探针（A）：从这里到帧尾的差就是本插件整个 Update 的净堆增长。
            AllocFrameBegin();
            // R6 (plan 9.4 step 1): the frame begins once and every phase below
            // charges the same budget; no Tick re-arms it.
            workGovernor.BeginFrame((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            ResetEnvironmentScanBudget();
            ResetHostHitBudget();
            activeItemResendsLeft.BeginFrame();
            ProfileMark("prelude");
            // #313：菜单/加载期的内容指纹预热（不占 TickSlot，不改 TickSections 的聚合口径）。
            // 指纹就绪后它每帧只读一个 bool；未就绪时按 ContentPrewarmRetrySeconds 节流重试。
            TickContentPrewarm();
            // R12（计划 14.3.3）：会话内的单调 tick。冻结结算要记下"这一次冻结发生在哪一拍"，
            // 而 `Time.unscaledTime` 会被读表的时刻带着漂；tick 是这一局自己的时间轴。
            sessionTick++;
        }

        private void TickFrameInput(float dt)
        {
            long tickMark;
            workGovernor.Enter(FrameWorkGovernor.PhaseOther, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            tickMark = tickSectionAllocEnabled ? TickSectionBegin() : 0L; EnforceWindowArrangement(); TickSectionEnd(TickAllocSlotWindow, tickMark);
            workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            ProfileMark("window");
            tickMark = tickSectionAllocEnabled ? TickSectionBegin() : 0L; TickKeyConflictNotice(); TickSectionEnd(TickAllocSlotKeyConflictNotice, tickMark);
            if (nativeRebindTarget < 0 && Input.GetKeyDown(cfgToggleKey.Value))
            {
                ToggleNetworkUi();
            }
            TryConsumeNetworkPanelEscape();
            SyncNetworkPanelInputLock();
            // R13.2：开局后的 Steam 邀请入口。只在真的有一个 Steam 房间时才有意义；
            // `SteamInviteFromGame` 在没有房间时会给出明确提示（不静默吞掉按键）。
            if (nativeRebindTarget < 0 && cfgInviteKey != null && Input.GetKeyDown(cfgInviteKey.Value))
            {
                SteamInviteFromGame();
            }
            if (nativeRebindTarget < 0 && !(dfGUIManager.ActiveControl is dfTextbox)
                && cfgDropInfoToggleKey != null && Input.GetKeyDown(cfgDropInfoToggleKey.Value))
            {
                ToggleDropInfoPanelEnabled();
            }

            coopCommsHud.Tick(this);
            tickMark = tickSectionAllocEnabled ? TickSectionBegin() : 0L; TickGodMode(dt); TickSectionEnd(TickAllocSlotGodMode, tickMark);
            ProfileMark("input");
        }

        private void TickFrameReceive()
        {
            long tickMark;
            // 计划 6.6：Steam 连接事件必须**先于**业务收包泵消费。`TransportReady` 不能当作
            // "要不要处理 Connected 回调"的前置条件——Sockets 后端正是靠这个事件才从
            // Connecting 走到 Connected，把它放在泵后面就会永远等不到。
            tickMark = tickSectionAllocEnabled ? TickSectionBegin() : 0L; TickSteamSocketsFlow(); TickSectionEnd(TickAllocSlotSteamSocketsFlow, tickMark);
            tickMark = tickSectionAllocEnabled ? TickSectionBegin() : 0L; ProcessTransportRecovery(); TickSectionEnd(TickAllocSlotRecoveryBeforeReceive, tickMark);
            workGovernor.Enter(FrameWorkGovernor.PhaseReceive, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            tickMark = tickSectionAllocEnabled ? TickSectionBegin() : 0L; PumpReceive(); TickSectionEnd(TickAllocSlotPumpReceive, tickMark);
            tickMark = tickSectionAllocEnabled ? TickSectionBegin() : 0L; ProcessTransportRecovery(); TickSectionEnd(TickAllocSlotRecoveryAfterReceive, tickMark);
            workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            ProfileMark("net");
        }

        private void TickFrameControl(float dt)
        {
            long tickMark;
            workGovernor.Enter(FrameWorkGovernor.PhaseControl, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            // ---- 逐 tick 耗时归因（纯观测；机制与自身开销见 src/EtgMultiplayerTickSections.cs）----
            // 形态固定：tickMark = TickSectionBegin(); TickX(...); TickSectionEnd(TickSlotX, tickMark);
            // 默认每个 tick 两次 Stopwatch 读、零分配；ETGM_TICK_ALLOC 另量净堆；tick 顺序、节流、提前返回、
            // 协议，以及下方 `ProfileMark("session")` / `ProfileMark("tail")` 的**聚合值**全部不变。
            // 规格 B：原生"保存并退出"的检测与停发（必须排在 `TickSend` 之前），以及它的延迟清理。
            tickMark = TickSectionBegin(); TickNativeSessionExit(); TickSectionEnd(TickSlotNativeSessionExit, tickMark);
            tickMark = TickSectionBegin(); TickNativeSessionExitTeardown(); TickSectionEnd(TickSlotNativeSessionExitTeardown, tickMark);
            tickMark = TickSectionBegin(); TickPeerMaintenance(dt); TickSectionEnd(TickSlotPeerMaintenance, tickMark);
            tickMark = TickSectionBegin(); TickRecoveryBarrier(); TickSectionEnd(TickSlotRecoveryBarrier, tickMark);
            tickMark = TickSectionBegin(); TickParticipantHello(dt); TickSectionEnd(TickSlotParticipantHello, tickMark);
            tickMark = TickSectionBegin(); TickClientRecovery(dt); TickSectionEnd(TickSlotClientRecovery, tickMark);
            tickMark = TickSectionBegin(); TickHostCheckpoints(dt); TickSectionEnd(TickSlotHostCheckpoints, tickMark);
            // 测试专用的出站网络劣化层（ETGM_NET_*）：延迟包必须**在主循环**里按到期时间放出
            // （契约禁止 Thread.Sleep / 后台线程），所以由这里每帧驱动一次。这是本层唯一需要的
            // Mod 侧挂点：transport 自己没有 logger，统计行以返回值形式交给既有的 LogBoth。
            // 未启用时 TickNetworkEmulation 只读一个 bool 就返回 null——不读时钟、不分配、不打日志。
            if (udpTransport != null)
            {
                // 只量 `TickNetworkEmulation` 本体；随后的 LogBoth 落在 residual 里（不是 tick）。
                tickMark = TickSectionBegin(); string emulationLine = udpTransport.TickNetworkEmulation(); TickSectionEnd(TickSlotNetworkEmulation, tickMark);
                if (emulationLine != null) LogBoth(emulationLine);
            }
            tickMark = TickSectionBegin(); TickSend(dt); TickSectionEnd(TickSlotSend, tickMark);
            tickMark = TickSectionBegin(); TickSession(dt); TickSectionEnd(TickSlotSession, tickMark);
            TickSuperhot(dt);
            // R13（计划 16.2）：Steam lobby/连接的每帧推进——消费状态机的决定、处理排队邀请、
            // 刷新菜单状态行。没有 `-etgm-steam-*` 时它只在菜单打开时做一次可用性探测。
            tickMark = TickSectionBegin(); TickSteamBridge(dt); TickSectionEnd(TickSlotSteamBridge, tickMark);
            tickMark = TickSectionBegin(); TickGroundLootSweep(); TickSectionEnd(TickSlotGroundLootSweep, tickMark);
            tickMark = TickSectionBegin(); TickFoyerLobby(dt); TickSectionEnd(TickSlotFoyerLobby, tickMark);
            tickMark = TickSectionBegin(); TickFoyerGate(dt); TickSectionEnd(TickSlotFoyerGate, tickMark);
            workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            ProfileMark("session");
            AllocMarkSession();
        }

        private void TickFrameActors(float dt)
        {
            workGovernor.Enter(FrameWorkGovernor.PhaseState, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            long ghostMark = ProfileGhostBegin(); TickGhosts(dt); ProfileGhostPart(GhostProfilePlayers, ghostMark);
            TickPlayerCosmicSource();
            TickPlayerCosmicBodies();
            TickCompatPersistentVisuals();
            TickPlayerBattleStandard();
            TickPlayerRageFace();
            TickPlayerJetpack();
            TickGunLight();
            TickTalkingGun();
            TickBlackHolePresentation();
            TickPlayerCheese();
            TickPlayerCardboard();
            TickPlayerCigarette();
            TickPlayerDownwellAfterImage();
            // P5-12/P5-13：同伴/Guon 的全量表每拍推进（持有端上报；其余端本地重建表现体）。
            ghostMark = ProfileGhostBegin(); TickCompanions(dt); ProfileGhostPart(GhostProfileCompanions, ghostMark);
            TickCompanionPetting();
            TickBabyDragun();
            ghostMark = ProfileGhostBegin(); TickEnemySync(dt); ProfileGhostPart(GhostProfileEnemies, ghostMark);
            ghostMark = ProfileGhostBegin(); TickEnemyStatus(dt); ProfileGhostPart(GhostProfileEnemyStatus, ghostMark);
            ghostMark = ProfileGhostBegin();
            TickStatusCrystals(dt);
            // P5-10：Magnificence 的每帧推进（主机读原生 generated 账并广播；客户端镜像 + 补发上报）。
            TickMagnificence(dt);
            TickSpice(dt);
            TickClover(dt);
            // P5-26：Jammed 的每帧推进（主机每 0.5s 重播整层 Jam 集合；客户端重放/清理镜像）。
            TickJammed(dt);
            // P5-5：LotJ 的每帧推进（主机每 0.5s 心跳 + 补建本地实体；客户端重发上报/补齐镜像）。
            TickLordOfTheJammed(dt);
            // R11：尸体运动归权威端（反例 §11.67：A moved=4.20 对客户端 0.00）。
            TickCorpseSync(dt);
            ProfileGhostPart(GhostProfileCorpseAndMisc, ghostMark);
            ProfileMark("ghosts");
            ProfileCombatBegin();
            TickCombat(dt);
            // #203：客户端应用独立子物体相位（仅 IsClient 分支生效；host 端不做）。
            TickEnemySubParts(dt);
            ProfileCombatMark(CombatProfilePart.Core);
            // 计划 14.4：HUD 作用域的每帧驱动（原生只在拾取/换钥匙/进出前厅时调那个方法）。
            TickConsumablesHudScope();
            if (GameUIRoot.HasInstance && GameUIRoot.Instance != null) TickConsumablesHud(GameUIRoot.Instance);
            ProfileCombatMark(CombatProfilePart.ConsumablesHud);
            // R11（用户 2026-09-18）：结算页上的"队友显示 + 切换"。结算页是按需生成的，
            // 所以这里按固定间隔找一次；找到就接管那几个 label 的读数。
            TickDeathSummary(dt);
            ProfileCombatMark(CombatProfilePart.DeathSummary);
            try
            {
                TickProjectileSync(dt);
                UpdateProjectileReflectionLeasePrefetch();
                TickProjectileReflectionTransport();
            }
            catch (Exception ex) { LogUpdatePhaseException("CombatProjectiles", ex); }
            ProfileCombatMark(CombatProfilePart.Projectiles);
            workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
        }

        private void TickFrameShotsAndMeshes(float dt)
        {
            workGovernor.Enter(FrameWorkGovernor.PhaseBusiness, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            try
            {
                TickPlayerShots(dt);
                TickBigShotgunPresentation();
                TickInstantSlow();
                TickPlayerImpactAudio(dt);
                TickPlayerBurnBurst();
                TickPlayerItemPoof();
                TickCompatAttachedVfx();
                TickCompatWorldPointVfx();
                TickKickableKickAudio();
                TickCatalogRequests(dt);
            }
            catch (Exception ex) { LogUpdatePhaseException("CombatPlayerShots", ex); }
            ProfileCombatMark(CombatProfilePart.PlayerShots);
            workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            workGovernor.Enter(FrameWorkGovernor.PhaseMesh, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            try
            {
                TickPlayerMeshes(dt);
                // #643：玩家围巾的持续飘动网格（与玩家网格同拍；采集本机原生那一份并上行/广播）。
                TickScarfMesh();
            }
            catch (Exception ex) { LogUpdatePhaseException("CombatPlayerMeshes", ex); }
            ProfileCombatMark(CombatProfilePart.PlayerMeshes);
            workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
        }

        private void TickFramePresentation(float dt)
        {
            workGovernor.Enter(FrameWorkGovernor.PhaseBusiness, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            try
            {
                TickRocketSync(dt);
                ProfileCombatMark(CombatProfilePart.Rockets);
                TickCameraZoomBaseline();
                TickPersonalPauseCompat();
                TickCoopUiRestore();
            }
            catch (Exception ex) { LogUpdatePhaseException("CombatRocketsCompat", ex); }
            try
            {
                TickBossSync(dt);
            }
            catch (Exception ex) { LogUpdatePhaseException("BossSync", ex); }
            TickBossDialogue();
            TickBossMusic();
            TickBossActorVisuals(dt);
            TickLichCosmic(dt);
            // 顺序契约：`TickBossSync` 的 bit2 分支会对整个 actor 子树 `ToggleOutlineRenderers`
            // （`EtgMultiplayerBosses.cs:233`），把副本武器栈刚关掉的**描边子节点**又点亮 —— 所以镜像的
            // 收尾修复必须排在它**之后**（第 21 轮：combat 姿 4 条 divergence 里剩下的 2 条就是这个）。
            // 见 `EtgMultiplayerEnemyVisuals.cs` 的 `TickReplicaRenderReassert`。
            TickReplicaRenderReassert();
            TickBossChildren();
            TickBossDeathView();
            StepHelicopterDeaths();
            TickRoomLighting();
            TickBashelliskDeathCaptures();
            TickDemonWallDeathCaptures();
            TickDemonWallDeathStreams();
            TickDemonWallDeathSender();
            TickBashelliskDeathStreams();
            TickDragunIntroCaptures();
            TickDragunIntroStreams();
            TickCannonbalrogSmokeCaptures();
            TickCannonbalrogSmokeStreams();
            TickCannonbalrogSmokeSender();
            TickMineFlayerTrailCaptures();
            TickMineFlayerTrailStreams();
            TickMineFlayerTrailSender();
            ProfileCombatMark(CombatProfilePart.BossPresentation);
            TickEnemyLaserSights(dt);
            TickMimicBeams(dt);
            TickEnemyBeamHolds(dt);
            TickClientEnemyBeamDamage();
            TickClientGunjurerBulletAbsorb();
            TickDaggerReticles(dt);
            TickTreadnaughtPresentation(dt);
            TickBeholsterCharge(dt);
            TickEnemyExplosionVisuals();
            TickFuselierTraps();
            TickReinforcementVfx();
            TickAuthoredAudioTransport();
            TickStatueEyeGlow();
            TickGullOutro();
            ProfileCombatMark(CombatProfilePart.Telegraphs);
            workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            ProfileMark("combat");
        }

        private void TickFrameStateAndRooms(float dt)
        {
            workGovernor.Enter(FrameWorkGovernor.PhaseState, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            TickPlayerVitals(dt);
            TickPlayerViewport(dt);
            TickCoopLifecycle(dt);
            TickClientGameplayReadiness();
            TickClientHotJoinAutoWarp();
            TickMidRunJoiners();
            TickGhostShots(dt);
            TickCoopPastDuel();
            TickNumberTwo();
            TickRemoteTargets(dt);
            workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            ProfileMark("vitals");
            TickNetworkRooms(dt);
            TickNetworkChallengeRooms(dt);
            TickNpcOxSources(dt);
            TickNetworkAdrenaline(dt);
            TickRoomChallengePlaceables();
            TickForgeHammers();
            TickMovingHazards(dt);
            TickGripMasterBanish();
            TickBelloReactions();
            TickBelloPresentation();
            TickCircleBurstChallenge();
            // Issue #21 取证：房间处理 gate/脚点/visibility/遮挡四轴的有界只读汇总（默认关）。
            TickRoomVisibilityDiagnostic();
            ProfileMark("rooms");
        }

        private void TickFrameWorld(float dt)
        {
            long worldTickMark;
            worldTickMark = WorldTickSectionBegin(); TickBossAssemblies(dt); WorldTickSectionEnd(WorldTickSlotBossAssemblies, worldTickMark);
            FlushMeduziCorpseTerminals();
            // 用户 2026-09-20「为什么四个冰面不一样」：Gorgun(Meduzi) 房地面水层
            // （caustics + 倒影四边形）的**本机选项复述**与四端一致性诊断。只对本端当前
            // boss 房生效，选项已生效且四边形还在时一个字节都不写。见
            // `src/EtgMultiplayerRoomPresentation.cs`（含逐端读数与判据）。
            worldTickMark = WorldTickSectionBegin(); TickRoomPresentation(dt); WorldTickSectionEnd(WorldTickSlotRoomPresentation, worldTickMark);
            workGovernor.Enter(FrameWorkGovernor.PhaseIndex, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            worldTickMark = WorldTickSectionBegin(); TickEnvironment(dt); WorldTickSectionEnd(WorldTickSlotEnvironment, worldTickMark);
            // P5-7/P5-8：神龛的每帧推进（主机裁决队列/超时重发；客户端重试与镜像收敛）。
            worldTickMark = WorldTickSectionBegin(); TickShrines(dt); WorldTickSectionEnd(WorldTickSlotShrines, worldTickMark);
            TickHuntProgress();
            // P5-11：生命分配器的每帧推进（主机权威表 + 客户端镜像与拒绝回滚）。
            worldTickMark = WorldTickSectionBegin(); TickHeartStorage(dt); WorldTickSectionEnd(WorldTickSlotHeartStorage, worldTickMark);
            TickEnemyKillProgress();
            worldTickMark = WorldTickSectionBegin(); TickMinigameAuthority(dt); WorldTickSectionEnd(WorldTickSlotHeartStorage, worldTickMark);
            TickBossFlagProgress();
            // D27：矿车契约（乘员表/驾驶权/乘员钉住）与 `TickEnvironment` 同一个 PhaseIndex 槽，
            // 不新开 Update。它自己的每帧工作量是常数级的（字典查询 + 每辆有人的车一次位姿写入）。
            worldTickMark = WorldTickSectionBegin(); TickMineCart(dt); WorldTickSectionEnd(WorldTickSlotMineCart, worldTickMark);
            // 门锁（本批判定④）：主机侧请求队列按帧排空 + 权威广播；客户端侧重发与兜底。
            worldTickMark = WorldTickSectionBegin(); TickDoorLock(dt); WorldTickSectionEnd(WorldTickSlotDoorLock, worldTickMark);
            worldTickMark = WorldTickSectionBegin(); TickDoorLordScene(); WorldTickSectionEnd(WorldTickSlotDoorLock, worldTickMark);
            // P5-19：宝箱传送的登记重发与主机侧换层生成计划（与门锁同一 PhaseIndex 槽）。
            worldTickMark = WorldTickSectionBegin(); TickChestCarry(dt); WorldTickSectionEnd(WorldTickSlotChestCarry, worldTickMark);
            // P5-19①（Revision 65）：地图点选传送的在途请求重发与超时放弃。
            worldTickMark = WorldTickSectionBegin(); TickMapTeleport(dt); WorldTickSectionEnd(WorldTickSlotMapTeleport, worldTickMark);
            workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            workGovernor.Enter(FrameWorkGovernor.PhaseBusiness, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            worldTickMark = WorldTickSectionBegin(); TickDeferredBlanks(); WorldTickSectionEnd(WorldTickSlotDeferredBlanks, worldTickMark);
            // R9.2: a suppressed strike whose answer never came is retransmitted here, in the tick,
            // never from inside the item's own use call.
            worldTickMark = WorldTickSectionBegin(); TickActiveItemRequests(dt); WorldTickSectionEnd(WorldTickSlotActiveItemRequests, worldTickMark);
            // R9.5: the authoritative half of the shield profile - the host's own projectiles stop at a
            // shielded body while that window is open.
            worldTickMark = WorldTickSectionBegin(); TickActiveItemShieldBlock(); TickPendingCheeseEats(); WorldTickSectionEnd(WorldTickSlotActiveItemShield, worldTickMark);
            worldTickMark = WorldTickSectionBegin(); TickDamageCreditLedger(); WorldTickSectionEnd(WorldTickSlotDamageCredit, worldTickMark);
            worldTickMark = WorldTickSectionBegin();
            PruneDeathDescriptors();
            PruneErasedActors();
            PruneFinalizedHostDeaths();
            WorldTickSectionEnd(WorldTickSlotPrune, worldTickMark);
            // R9.8: the summon/spawn-object profile's own bookkeeping - which entities this session
            // created for which slot are still really there, and which ended (their own controller
            // destroys them: the turret's timed undeploy, its room-clear hook, or a floor change).
            worldTickMark = WorldTickSectionBegin(); TickSummonedEntities(); WorldTickSectionEnd(WorldTickSlotSummonedEntities, worldTickMark);
            workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            worldTickMark = WorldTickSectionBegin(); FlushSlowHandlerSamples(); WorldTickSectionEnd(WorldTickSlotFlushSlowHandler, worldTickMark);
        }

        private void TickFrameTail(float dt)
        {
            long worldTickMark, tickMark;
            workGovernor.Enter(FrameWorkGovernor.PhaseOther, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            worldTickMark = WorldTickSectionBegin(); TickBlankRelay(); WorldTickSectionEnd(WorldTickSlotBlankRelay, worldTickMark);
            worldTickMark = WorldTickSectionBegin(); TickSpectrePhase(dt); WorldTickSectionEnd(WorldTickSlotSpectrePhase, worldTickMark);
            ProfileMark("world");
            tickMark = TickSectionBegin(); TickPlayerName(dt); TickSectionEnd(TickSlotPlayerName, tickMark);
            tickMark = TickSectionBegin(); TickPauseMenuLabel(); TickSectionEnd(TickSlotPauseMenuLabel, tickMark);
            tickMark = TickSectionBegin(); TickReopenNetworkMenu(); TickSectionEnd(TickSlotReopenNetworkMenu, tickMark);
            tickMark = TickSectionBegin(); TickFoyerRestart(); TickSectionEnd(TickSlotFoyerRestart, tickMark);
            tickMark = TickSectionBegin(); TickNativeKeyRebind(); TickSectionEnd(TickSlotNativeKeyRebind, tickMark);
            // 注意：`ProfileMark("ui")` 仍在原位（既有相位口径不动），它自己的耗时落在
            // TICKS 汇总行的 residual 里，不会被任何 slot 吸收。
            ProfileMark("ui");
            tickMark = TickSectionBegin(); TickExitGate(dt); TickSectionEnd(TickSlotExitGate, tickMark);
            tickMark = TickSectionBegin(); TickMasteryAndHiddenFloor(); TickSectionEnd(TickSlotMasteryAndHiddenFloor, tickMark);
            tickMark = TickSectionBegin(); TickSharedPickups(dt); TickSectionEnd(TickSlotSharedPickups, tickMark);
            tickMark = TickSectionBegin(); TickCurrency(dt); TickSectionEnd(TickSlotCurrency, tickMark);
            tickMark = TickSectionBegin(); TickGoop(); TickSectionEnd(TickSlotGoop, tickMark);
            tickMark = TickSectionBegin(); TickGoopResend(); TickSectionEnd(TickSlotGoopResend, tickMark);
            tickMark = TickSectionBegin(); TickGoopRequest(); TickSectionEnd(TickSlotGoopRequest, tickMark);
            tickMark = TickSectionBegin(); TickGoopRepair(); TickSectionEnd(TickSlotGoopRepair, tickMark);
            tickMark = TickSectionBegin(); TickGoopBaselineOutbox(); TickSectionEnd(TickSlotGoopBaselineOutbox, tickMark);
            // R6-P10: a catalog publish is a bulk transfer that may have been
            // interrupted by the frame budget; it resumes here.
            tickMark = TickSectionBegin(); ServiceCatalogBroadcast(); TickSectionEnd(TickSlotServiceCatalogBroadcast, tickMark);
            tickMark = TickSectionBegin(); TickGoopBaselineDrain(); TickGoopBaselineInstall(); TickSectionEnd(TickSlotGoopBaselineInstall, tickMark);
            TickPitGuard();
            TickPitSweepCarryover();
            tickMark = TickSectionBegin(); TickPickupSharingInput(); TickSectionEnd(TickSlotPickupSharingInput, tickMark);
            // 掉落物信息卡文案的外置 JSON：1Hz mtime 热更新 + 失败回落
            //（用户需求 2026-09-20 第③项）；实现见 src/EtgMultiplayerDropInfoText.cs
            tickMark = TickSectionBegin(); TickDropInfoText(); TickSectionEnd(TickSlotDropInfoText, tickMark);
            // 掉落物靠近白描边（用户需求 2026-09-20 第①项）；实现见 src/EtgMultiplayerPickupHighlight.cs
            tickMark = TickSectionBegin(); TickPickupHighlight(); TickSectionEnd(TickSlotPickupHighlight, tickMark);
            tickMark = TickSectionBegin(); TickSettlement(dt); TickSectionEnd(TickSlotSettlement, tickMark);
            tickMark = TickSectionBegin(); TickFlipMonitor(); TickSectionEnd(TickSlotFlipMonitor, tickMark);
            tickMark = TickSectionBegin(); ProcessTransportRecovery(); TickSectionEnd(TickSlotProcessTransportRecovery, tickMark);
            workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            ProfileMark("tail");
            AllocMarkTail();
        }

        // ALLOC-ATTR: splits the "other" bucket into "rest of this frame" (other MonoBehaviours,
        // physics, coroutines) and "gap to the next Update" (rendering, engine workers, transport).
        private void LateUpdate()
        {
            long lateProfileStart = profileEnabled ? profileClock.ElapsedTicks : 0L;
            TickLateGameplay();
            AllocLateProbe();
            DrawSmoothing.Tick();
            // #248（GO 批准 +1 行）：帧尾 flush 出生批（Update 相位敌人生成之后、同帧末发送）。
            FlushBirthGroupBatch(false);
            FlushStateCoalescer();
            if (steamSocketsTransport != null) steamSocketsTransport.FlushFrame();
            ProfileLateUpdate(lateProfileStart);
        }

        private void TickLateGameplay()
        {
            TickBlackHoleAuthority();
            TickNpcGunslingTasks(true);
            TickNpcWinchesterGames();
            TickDoctorPresentation();
            PrepareRemoteBabyDragun();
            TickPastScene();
            TickClientPilotPastPlay();
        }


        private bool DebugModeEnabled
        {
            get { return debugModeOverride.HasValue ? debugModeOverride.Value : cfgDebugMode.Value; }
        }

        private bool DebugGodModeSelected
        {
            get { return godModeOverride.HasValue ? godModeOverride.Value : cfgGodMode.Value; }
        }

        private void SetDebugGodMode(bool enabled)
        {
            if (!DebugModeEnabled) return;
            godModeOverride = enabled;
            cfgGodMode.Value = enabled;
            godModeTimer = 0f;
            TickGodMode(0f);
        }

        private void TickGodMode(float dt)
        {
            if (!GameManager.HasInstance) return;
            godModeTimer -= dt;
            if (godModeTimer > 0f) return;
            godModeTimer = 0.5f;
            bool enabled = DebugModeEnabled && DebugGodModeSelected;
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm == null) return;
                for (int i = 0; i < gm.AllPlayers.Length; i++)
                {
                    PlayerController p = gm.AllPlayers[i];
                    if (p == null || p.healthHaver == null) continue;
                    if (enabled && !p.healthHaver.PreventAllDamage)
                    {
                        p.healthHaver.PreventAllDamage = true;
                        godModePlayers.Add(p);
                        LogBoth("GodMode: player " + i + " is now invulnerable.");
                    }
                    else if (!enabled && godModePlayers.Remove(p))
                    {
                        bool protectedElsewhere = false;
                        if (localDowned && p == coopProtectedPlayer)
                        {
                            coopSavedPreventDamage = false;
                            protectedElsewhere = true;
                        }
                        if (p == recoveryProtectedPlayer)
                        {
                            recoverySavedPreventDamage = false;
                            protectedElsewhere = true;
                        }
                        if (!protectedElsewhere) p.healthHaver.PreventAllDamage = false;
                        LogBoth("GodMode: released player " + i + " invulnerability.");
                    }
                }
            }
            catch (Exception) { }
        }

        // static Harmony hooks (patch targets are static methods)
        public static bool FocusSkip()
        {
            return false; // never auto-pause on focus loss
        }

        // `GenerateDefaultBlobShadow` **只定义在 `GameActor`**（`decompiled/GameActor.cs:1073`，protected，
        // 签名 `(float heightOffset = 0f)`；`AIActor` 只有调用点 `decompiled/AIActor.cs:989-993`，没有自己的
        // 重载）。原来的写法 `AccessTools.Method(typeof(AIActor), "GenerateDefaultBlobShadow")` 传了**参数表
        // = null**：HarmonyX 在 `parameters == null && generics == null` 时会走 `FindIncludingBaseTypes`
        // 的裸名字查找，这条路径对**带默认参数的单个重载**并不保证命中；一旦拿不到方法，影子分支就只剩那句
        // "method not found"（这条日志在实机里一次都没出现过 —— 因为当时的候选 profile 指向的是**没有这段
        // 代码的旧 DLL**，见台账 2026-09-23 的候选 md5 取证）。现在按**声明类型 + 精确参数表**取，
        // 并保留两条退路（原生反射 → `AIActor` 基类查找），取法本身也进有界计数。
        private static readonly System.Reflection.MethodInfo GameActorBlobShadowBuilder = ResolveBlobShadowBuilder();

        private static System.Reflection.MethodInfo ResolveBlobShadowBuilder()
        {
            try
            {
                System.Reflection.MethodInfo method = AccessTools.Method(typeof(GameActor), "GenerateDefaultBlobShadow",
                    new Type[] { typeof(float) });
                if (method != null) return method;
                method = typeof(GameActor).GetMethod("GenerateDefaultBlobShadow",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                    null, new Type[] { typeof(float) }, null);
                if (method != null) return method;
                return AccessTools.Method(typeof(AIActor), "GenerateDefaultBlobShadow", new Type[] { typeof(float) });
            }
            catch (Exception) { return null; }
        }

        /// 不依赖反射的兜底：照 `GameActor.GenerateDefaultBlobShadow`（`decompiled/GameActor.cs:1073-1121`）的
        /// `ShadowPrefab` 分支自己建一块影子。原生那一段做的事逐条复刻：`Instantiate(ShadowPrefab)` →
        /// `parent = actor.transform` → 按 `specRigidbody.UnitCenter` 摆局部位置 → `DepthLookupManager
        /// .ProcessRenderer(renderer, BACKGROUND)` → `ShadowHeightOffGround` 写进 `HeightOffGround` →
        /// 落到 `ShadowObject`。**只建表现**，不碰任何游戏状态（与原生同一处写的东西完全一致）。
        private static GameObject BuildReplicaBlobShadow(AIActor actor)
        {
            if (actor == null || actor.ShadowObject != null || actor.ShadowPrefab == null) return null;
            GameObject shadow = UnityEngine.Object.Instantiate(actor.ShadowPrefab);
            shadow.transform.parent = actor.transform;
            SpeculativeRigidbody body = actor.specRigidbody;
            if (body != null)
            {
                body.Reinitialize();
                shadow.transform.localPosition = body.UnitCenter.ToVector3ZUp() - actor.transform.position.WithZ(0f);
            }
            else shadow.transform.localPosition = Vector3.zero;
            Renderer shadowRenderer = shadow.GetComponent<Renderer>();
            if (shadowRenderer != null)
                DepthLookupManager.ProcessRenderer(shadowRenderer, DepthLookupManager.GungeonSortingLayer.BACKGROUND);
            tk2dBaseSprite shadowSprite = shadow.GetComponent<tk2dBaseSprite>();
            if (shadowSprite != null && actor.ShadowHeightOffGround != 0f)
                shadowSprite.HeightOffGround = actor.ShadowHeightOffGround;
            actor.ShadowObject = shadow;
            return shadow;
        }

        /// 复制体**不跑原生生命周期**（`Instantiate` 之后我们立刻关掉它全部 MonoBehaviour ⇒ `AIActor.Start()`
        /// 永不执行），所以原生在那里做的**纯表现**初始化要手动补：
        ///
        /// * `procedurallyOutlined → SetOutlines(true)`（`decompiled/AIActor.cs:1029-1036`）—— 就是 Boss/
        ///   精英身上那圈描边光。用户 2026-09-22 实测："主机 Boss 模型周围有微弱的光芒，但是非主机是没有的"。
        /// * `HasShadow → GenerateDefaultBlobShadow(...)`（`decompiled/AIActor.cs:989-993`，在 `Awake` 里；
        ///   正常情况下 Instantiate 时已执行，这里只兜底"影子对象缺失"）。
        private void RestoreReplicaNativeVisuals(EnemyState state)
        {
            if (state == null || state.actor == null) return;
            if (IsClient) TrackClientBossPlayCandidate(state);
            AIActor actor = state.actor;
            try
            {
                if (actor.procedurallyOutlined && actor.sprite != null
                    && !SpriteOutlineManager.HasOutline(actor.sprite))
                {
                    actor.SetOutlines(true);
                    if (SpriteOutlineManager.HasOutline(actor.sprite)) replicaOutlinesRestored++;
                    else if (replicaOutlineFailures++ < 3)
                        LogBoth("replica outline not created for " + state.guid + " sprite=" + actor.sprite.name);
                }
            }
            catch (Exception e)
            {
                replicaOutlineExceptions++;
                if (replicaOutlineExceptions <= 3)
                    LogBoth("replica outline failed for " + state.guid + ": " + e.GetType().Name + " " + e.Message);
            }
            try
            {
                // 只看"有没有影子对象"：原生在 `AIActor.Start()` 里 `if (HasShadow) GenerateDefaultBlobShadow(...)`
                // （`decompiled/AIActor.cs:989-993`），而复制体的 `Start()` 不会跑 ⇒ 这里必须补。
                //
                // 2026-09-23 修正（全量扫荡读数）：**门禁必须是 `HasShadow`**。`HasShadow` 是 prefab 上的
                // 序列化字段（`decompiled/GameActor.cs:20` `public bool HasShadow = true;`），复制体与主机
                // 用的是同一份 prefab ⇒ 取值必然相同；主机 `Start()` 不建影子就等价于 `HasShadow == false`
                // （`AIActor.cs:989` 的 if 就是全部条件）。此前"不拿它当门禁"的写法让**主机根本没有影子对象**
                // 的实体在客户端凭空多出一块：实测 `Agonizer` 与 `DraGun_Knife`（召唤物）主机
                // `shadowPresent=0`、三个客户端 `present=1 on=1 sid=10/71`（run `20260923-015213-396` /
                // `20260923-015521-150`）⇒ 客户端多画一块影子，与主机画面不一致。
                // 三路有界计数（见字段声明）：反射成功 / 反射缺方法 / 自建兜底成功 / 兜底失败。
                if (!actor.HasShadow)
                {
                    replicaShadowSkippedNoHasShadow++;
                }
                else
                {
                    if (actor.ShadowObject == null)
                    {
                        if (GameActorBlobShadowBuilder != null)
                        {
                            GameActorBlobShadowBuilder.Invoke(actor, new object[] { actor.shadowHeightOffset });
                            if (actor.ShadowObject != null) replicaShadowReflectionOk++;
                        }
                        else replicaShadowReflectionMissing++;
                        if (actor.ShadowObject == null)
                        {
                            if (BuildReplicaBlobShadow(actor) != null) replicaShadowFallbackOk++;
                            else replicaShadowFallbackFailed++;
                        }
                    }
                    // 影子**已经存在**（prefab 的 `Awake` 建好了 —— 大多数复制体走的就是这条）时，上面那段
                    // 建影子的分支整段跳过 ⇒ 收尾也必须放在这一层，否则高度对齐永远不生效。
                    if (actor.ShadowObject != null)
                    {
                        // 原生 `AIActor.Start` 在同一个 `if (HasShadow)` 块里还有三件事（`decompiled/AIActor.cs:995-1004`），
                        // 复制体不跑 `Start` ⇒ 必须照抄，否则影子**高度**会停在生成时的原生值、与主机不一致：
                        //   ① `base.sprite.AttachRenderer(shadowSprite)` —— 影子并进身体的渲染器表（层序/像素化归属）；
                        //   ② `shadowSprite.HeightOffGround = -0.05f` —— **就是这一条**：主机稳态 -0.05，
                        //      复制体原来停在 `GenerateDefaultBlobShadow` 写下的 -1.5/-2.0（实测 11 只：
                        //      `Cactus`/`Mimic`/`Bloodbulon`/`Snake Guy`/`Dead Blow`/`Bullet Shark`/`Great Bullet Shark`/
                        //      `Jamerlengo`/三种 `Titan`；DoD §7-1 要求"同 sprite/位置/高度"）；
                        //   ③ `ShadowParent` 存在时把影子挂过去并归零局部位置。
                        tk2dBaseSprite shadowSprite = actor.ShadowObject.GetComponent<tk2dSprite>();
                        if (shadowSprite != null)
                        {
                            if (actor.sprite != null) actor.sprite.AttachRenderer(shadowSprite);
                            shadowSprite.HeightOffGround = -0.05f;
                            if (actor.ShadowParent != null)
                            {
                                shadowSprite.transform.parent = actor.ShadowParent;
                                shadowSprite.transform.localPosition = Vector3.zero;
                            }
                            replicaShadowHeightMatched++;
                            // ④ **先天飞行的影子位移**（v3 主线 B 的根因，`decompiled/AIActor.cs:1019-1022`）：
                            //    原生 `AIActor.Start` 在同一个 `if (HasShadow)` 块之后还有
                            //      `if ((PathableTiles & CellTypes.PIT) == CellTypes.PIT) SetIsFlying(true, "innate flight");`
                            //    而 `GameActor.SetIsFlying`（`decompiled/GameActor.cs:295-308`）在 `adjustShadow` 默认
                            //    为 true 时把影子**世界** Y 减 0.3（`transform.position + (0,-0.3,0)`）。
                            //    复制体不跑 `Start` ⇒ 影子停在"没减过 0.3"的位置：实测四端逐列对差里
                            //    36 只（Dead Blow/Hollowpoint/Bullat 系/Bullet Shark/…）**恒定** `Δy=+0.30`
                            //    （客户端比主机高 0.3 单位 = 4.8px@1080p），是 v2 之后唯一剩下的影子残项。
                            //    只搬**表现**那一句（世界 Y -0.3），不碰 `m_isFlying`/`CanBeCarried` 这类游戏状态。
                            if ((actor.PathableTiles & Dungeonator.CellTypes.PIT) == Dungeonator.CellTypes.PIT)
                            {
                                shadowSprite.transform.position =
                                    shadowSprite.transform.position + new Vector3(0f, -0.3f, 0f);
                                replicaShadowInnateFlight++;
                            }
                        }
                        replicaShadowsRestored++;
                        if (replicaShadowsRestored <= 3)
                            LogBoth("replica blob shadow created for " + state.guid + " (total=" + replicaShadowsRestored
                                + " reflect=" + replicaShadowReflectionOk + " fallback=" + replicaShadowFallbackOk + ")");
                    }
                    else if (replicaShadowFallbackFailed + replicaShadowReflectionMissing <= 3)
                        LogBoth("replica blob shadow unavailable for " + state.guid
                            + " (method=" + (GameActorBlobShadowBuilder == null ? "missing" : "found")
                            + " prefab=" + (actor.ShadowPrefab == null ? "none" : "set") + ")");
                }
            }
            catch (Exception e) { LogBoth("replica blob shadow failed: " + e.Message); }
        }

        private void ApplyEnemyChildVisibility(int id, AIActor actor, Renderer renderer, bool visible)
        {
            if (renderer == null) return;
            EnemyState state;
            if (enemyStates.TryGetValue(id, out state) && state.actor == actor)
            {
                if (state.visibilityChildren == null) state.visibilityChildren = new Dictionary<Renderer, bool>();
                bool previous;
                if (!state.visibilityChildren.TryGetValue(renderer, out previous))
                {
                    state.visibilityRenderers = null;
                    state.visibilityPrimed = false;
                }
                else if (previous != visible) state.visibilityPrimed = false;
                state.visibilityChildren[renderer] = visible;
                visible &= state.visible;
            }
            if (renderer.enabled != visible) renderer.enabled = visible;
        }

        private static void ApplyEnemyVisibility(EnemyState state)
        {
            if (state == null || state.actor == null) return;
            tk2dBaseSprite sprite = state.actor.sprite;
            if (sprite == null || sprite.renderer == null) return;
            bool hasShooter = state.actor.aiShooter != null;
            int hierarchyCount = state.actor.transform.hierarchyCount;
            bool cacheChanged = state.visibilityRenderers == null || state.visibilitySprite != sprite
                || state.visibilityShadowObject != state.actor.ShadowObject
                || state.visibilityHierarchyCount != hierarchyCount || state.visibilityHasShooter != hasShooter;
            bool refresh = cacheChanged || Time.unscaledTime >= state.visibilityRefreshAt;
            if (refresh)
            {
                List<Renderer> renderers = state.visibilityScratch;
                renderers.Clear();
                if (state.visibilityChildren != null)
                {
                    foreach (Renderer child in state.visibilityChildren.Keys)
                        if (child == null) renderers.Add(child);
                    foreach (Renderer child in renderers) state.visibilityChildren.Remove(child);
                    renderers.Clear();
                }
                state.actor.GetComponentsInChildren<Renderer>(true, renderers);
                if (!cacheChanged)
                {
                    cacheChanged = renderers.Count != state.visibilityRenderers.Length;
                    for (int index = 0; !cacheChanged && index < renderers.Count; index++)
                        cacheChanged = renderers[index] != state.visibilityRenderers[index];
                }
                if (cacheChanged) state.visibilityRenderers = renderers.ToArray();
                state.visibilityHasGunHandController = state.actor.GetComponentInChildren<GunHandController>(true) != null
                    || state.actor.GetComponentInParent<GunHandController>() != null;
                int kept = 0;
                for (int index = 0; index < renderers.Count; index++)
                {
                    Renderer renderer = renderers[index];
                    if (renderer == null || renderer is ParticleSystemRenderer) continue;
                    if (!state.visibilityHasGunHandController) { renderers[kept++] = renderer; continue; }
                    Transform ancestor = renderer.transform;
                    while (ancestor != null && ancestor.GetComponent<GunHandController>() == null)
                        ancestor = ancestor.parent;
                    if (ancestor == null) renderers[kept++] = renderer;
                }
                renderers.RemoveRange(kept, renderers.Count - kept);
                bool bodyChanged = state.visibilityBodyRenderers == null
                    || renderers.Count != state.visibilityBodyRenderers.Length;
                for (int index = 0; !bodyChanged && index < renderers.Count; index++)
                    bodyChanged = renderers[index] != state.visibilityBodyRenderers[index];
                if (bodyChanged)
                {
                    state.visibilityBodyRenderers = renderers.ToArray();
                    cacheChanged = true;
                }
                if (cacheChanged)
                {
                    Transform outline = sprite.transform.Find("BraveOutlineSprite");
                    state.visibilityOutline = outline != null ? outline.GetComponent<Renderer>() : null;
                    state.visibilityShadowObject = state.actor.ShadowObject;
                    state.visibilityShadow = state.visibilityShadowObject != null
                        ? state.visibilityShadowObject.GetComponent<Renderer>() : null;
                    state.visibilitySprite = sprite;
                    state.visibilityHierarchyCount = hierarchyCount;
                    state.visibilityHasShooter = hasShooter;
                    state.visibilityPrimed = false;
                }
                renderers.Clear();
                int staggerSeed = Math.Abs(state.actor.GetInstanceID()) & 31;
                state.visibilityRefreshAt = Time.unscaledTime + 2.5f + staggerSeed * 0.08f;
            }
            bool apply = !state.visibilityPrimed || state.visibilityApplied != state.visible || refresh
                || !sprite.enabled || sprite.renderer.enabled != state.visible;
            if (!sprite.enabled) sprite.enabled = true;
            float depthOffset = sprite.depthUsesTrimmedBounds && sprite.IsPerpendicular
                ? 2f * sprite.GetBounds().min.y : 0f;
            if (!state.visibilityPrimed || sprite.HeightOffGround != state.bodyHeight
                || state.visibilityDepthOffset != depthOffset
                || sprite.IsZDepthDirty || (sprite.transform.position - state.visibilityDepthPosition).sqrMagnitude > 0f)
            {
                sprite.HeightOffGround = state.bodyHeight;
                sprite.UpdateZDepth();
                state.visibilityDepthPosition = sprite.transform.position;
                state.visibilityDepthOffset = depthOffset;
            }
            if (state.visible)
            {
                if (state.visibilityOutline != null && !state.visibilityOutline.enabled) state.visibilityOutline.enabled = true;
                if (state.visibilityShadow != null && !state.visibilityShadow.enabled) state.visibilityShadow.enabled = true;
            }
            if (!apply) return;
            state.visibilityPrimed = true;
            state.visibilityApplied = state.visible;
            if (sprite.renderer.enabled != state.visible) sprite.renderer.enabled = state.visible;
            if (!state.visible)
            {
                for (int index = 0; index < state.visibilityRenderers.Length; index++)
                {
                    Renderer renderer = state.visibilityRenderers[index];
                    if (renderer != null && renderer.enabled) renderer.enabled = false;
                }
                return;
            }
            if (!hasShooter)
            {
                for (int index = 0; index < state.visibilityBodyRenderers.Length; index++)
                {
                    Renderer renderer = state.visibilityBodyRenderers[index];
                    if (renderer != null && renderer.gameObject.activeInHierarchy && !renderer.enabled)
                        renderer.enabled = true;
                }
            }
            if (state.visibilityChildren != null)
                foreach (KeyValuePair<Renderer, bool> child in state.visibilityChildren)
                    if (child.Key != null && child.Key.enabled != child.Value) child.Key.enabled = child.Value;
        }

        private readonly Dictionary<string, float> updatePhaseExcLastLog = new Dictionary<string, float>();
        private readonly Dictionary<string, int> updatePhaseExcCounts = new Dictionary<string, int>();

        internal void LogUpdatePhaseException(string phase, Exception ex)
        {
            if (ex == null) return;
            string key = string.IsNullOrEmpty(phase) ? "unknown" : phase;
            int count;
            updatePhaseExcCounts.TryGetValue(key, out count);
            count++;
            updatePhaseExcCounts[key] = count;
            float now = Time.unscaledTime;
            float lastAt;
            if (updatePhaseExcLastLog.TryGetValue(key, out lastAt) && now - lastAt < 5f) return;
            updatePhaseExcLastLog[key] = now;
            string stack = ex.StackTrace ?? "";
            int nl = stack.IndexOf('\n');
            if (nl >= 0)
            {
                int nl2 = stack.IndexOf('\n', nl + 1);
                if (nl2 >= 0) stack = stack.Substring(0, nl2).Replace("\r", "").Replace("\n", " | ");
                else stack = stack.Replace("\r", "").Replace("\n", " | ");
            }
            LogBoth("UPDATE-EXC phase=" + key + " count=" + count + " type=" + ex.GetType().Name
                + " msg=" + (ex.Message ?? "") + " at=" + stack);
        }

        private static Vector3 InterpEntity(Vector3 prev, Vector3 net, float lastPacketTime, float interval)
        {
            float sinceLast = Time.unscaledTime - lastPacketTime;
            float alpha = (sinceLast - interval) / interval;
            if (alpha <= 0f) return prev;
            if (alpha < 1f) return Vector3.LerpUnclamped(prev, net, alpha);
            Vector3 velocity = (net - prev) / interval;
            float excessSec = Mathf.Min(sinceLast - 2f * interval, 0.25f);
            return net + velocity * excessSec;
        }

        // Same contract as InterpEntity, but sampled from the entity's own
        // history when it has one: the alpha then comes from the real time
        // between the two newest samples instead of the configured 20Hz/10Hz
        // interval, which is what the plan requires when a stream jitters or
        // drops datagrams (sections 6.2/6.3).
        private static Vector3 InterpEntityHistory(PositionSampleHistory history, Vector3 prev,
            Vector3 net, float lastPacketTime, float interval)
        {
            if (history == null || history.Count < 2)
                return InterpEntity(prev, net, lastPacketTime, interval);
            float x, y, vx, vy;
            if (!history.TrySample(Time.unscaledTime, out x, out y, out vx, out vy))
                return InterpEntity(prev, net, lastPacketTime, interval);
            return new Vector3(x, y, net.z);
        }

        private void TickFlipMonitor()
        {
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.PrimaryPlayer == null) { lastLocalFlip = null; return; }
                tk2dBaseSprite ps = gm.PrimaryPlayer.sprite;
                if (ps == null) return;
                if (lastLocalFlip == null || lastLocalFlip.Value != ps.FlipX)
                {
                    lastLocalFlip = ps.FlipX;
                    if (verboseLogs) LogBoth("LOCAL flip-> " + ps.FlipX +
                            " sprLocalPos=" + ps.transform.localPosition.ToString("F3") +
                            " rootPos=" + gm.PrimaryPlayer.transform.position.ToString("F3"));
                }
            }
            catch (Exception) { }
        }

        // One replica's presentation state, read from the live objects (no shadow values).
        private void MeasureReplicaPresentation(tk2dBaseSprite spr, EnemyState st)
        {
            if (spr == null || spr.renderer == null) { replicaNoGeometry++; return; }
            if (st.visible)
            {
                if (spr.renderer.enabled) replicaVisOn++;
                else replicaRendererOff++;
                if (spr.Collection == null || spr.Collection.spriteDefinitions == null
                    || spr.spriteId < 0 || spr.spriteId >= spr.Collection.spriteDefinitions.Length)
                    replicaNoGeometry++;
                else if (spr.color.a <= 0.001f) replicaAlphaZero++;
            }
            else
            {
                replicaVisOff++;
            }
        }

        // Printed once per diag line, then zeroed so the numbers describe that window only.
        private string DescribeReplicaPresentation()
        {
            string text = "rep=on" + replicaVisOn + "/off" + replicaVisOff + "/ren" + replicaRendererOff
                + ":geo" + replicaNoGeometry + ":a0" + replicaAlphaZero;
            replicaVisOn = replicaVisOff = replicaRendererOff = replicaNoGeometry = replicaAlphaZero = 0;
            return text;
        }

        // E2: apply one enemy body frame the way the native animator does, as
        // a (collection, spriteId) pair, with every resource resolved and
        // bounds-checked before any assignment.  No native SetFrame/Play is
        // used here: the replica must show the frame without re-running
        // animation events (bullets, goop, sounds, drops).  Failures are
        // counted and reported at a bounded rate instead of being silently
        // swallowed into a long-lived broken visual.
        private long enemyBodyFrameInvalid;
        // Replica presentation counters (why a materialized enemy can still be invisible).
        // "materialized" and "rendered" are different facts: the fixture's hosts-only
        // enemies exist on every client as replicas and are driven every tick, yet the
        // party reports an empty room.  These four numbers separate the cases without
        // guessing: the host said hidden, the renderer is off, the body has no geometry
        // (collection), or the sprite was left fully transparent.
        private int replicaVisOn, replicaVisOff, replicaRendererOff, replicaNoGeometry, replicaAlphaZero;
        // P6-1：缓存命中/未命中与真正调用 `Reinitialize()` 的次数。改前 `replicaReinitializes` 每帧
        // 每副本各加一次（86 副本 ⇒ 每秒数千次）；改后只在碰撞态变化/首次施加时加。
        private long replicaAnimatorLookups, replicaReinitializes;
        // #242：复制体本地动画驱动（见 `TickReplicaBody` 里"让复制体自己走帧"那段）。
        // 漂移阈值刻意放大到 6 帧：主机快照是 10Hz，`st.frameIndex` 天生滞后最多 100ms，
        // 按 2~3 帧判漂移会把采样噪声当成失步，反而制造频闪（玩家幽灵那条路径已记录过该教训）。
        private const int ReplicaFrameDriftMax = 6;
        private const float ReplicaFrameNudgeSeconds = 0.5f;
        private long replicaFrameNudges, replicaAnimatorEnabled;
        private float enemyBodyDiagAt;
        private readonly HashSet<int> enemyBodyDiagReported = new HashSet<int>();

        private void ApplyEnemyBodyFrame(int enemyId, EnemyState st, tk2dBaseSprite spr)
        {
            bool invalid = false;
            do
            {
                if (st.actor == null) return;
                // v3（附属 E）：主机这一刻**没有当前 clip** ⇒ 快照带 `frameIndex = 255` 哨兵。
                // 这一刻主机自己画的是 prefab 默认贴片，复制体**保持现状**就是最接近的还原；
                // 拿 `clip 0 第 0 帧` 去猜会把复制体摆到 `shadow_in` 第 0 帧（实测 Kill Pillars
                // 主机 77 / 客户端 278）。这里**不能**落到下面的 `Mathf.Clamp`（那会取最后一帧）。
                if (st.frameIndex == 255) return;
                // P6-1：动画器**缓存**在 state 上。原来每帧对每个副本做一次 `GetComponent` +
                // 一次 `GetComponentInChildren`（后者会走层级树）——86 个副本就是每帧 ~172 次查找，
                // 全是无谓功（副本的 Collider 已禁用，动画也是逐帧手工贴的）。
                // 失效条件写清楚：组件被销毁（Unity 的 `== null` 重载会命中）或 actor 换了人。
                tk2dSpriteAnimator pa = st.animator;
                if (pa == null || pa.gameObject != st.actor.gameObject)
                {
                    try
                    {
                        pa = st.actor.GetComponent<tk2dSpriteAnimator>();
                        if (pa == null) pa = st.actor.GetComponentInChildren<tk2dSpriteAnimator>();
                    }
                    catch (Exception) { return; }
                    st.animator = pa;
                    replicaAnimatorLookups++;
                }
                if (pa == null || pa.Library == null || pa.Library.clips == null)
                { invalid = true; break; }
                if (st.clipIndex >= pa.Library.clips.Length) { invalid = true; break; }
                tk2dSpriteAnimationClip clip = pa.Library.clips[st.clipIndex];
                if (clip == null || clip.frames == null || clip.frames.Length == 0)
                { invalid = true; break; }
                int frameIndex = Mathf.Clamp(st.frameIndex, 0, clip.frames.Length - 1);
                tk2dSpriteAnimationFrame frame = clip.frames[frameIndex];
                if (frame == null) { invalid = true; break; }
                tk2dSpriteCollectionData collection = frame.spriteCollection != null
                    ? frame.spriteCollection
                    : (spr != null ? spr.Collection : null);
                if (collection == null || collection.spriteDefinitions == null)
                { invalid = true; break; }
                if (frame.spriteId < 0 || frame.spriteId >= collection.spriteDefinitions.Length)
                { invalid = true; break; }
                if (spr == null) return;
                // #242 修正（用户 2026-10-19 实机："boss 动画还是卡住"）：
                // 原来这里**每次快照**都把主机采到的 `frameIndex` 直接 `SetSprite` 上去，
                // 于是客机的 boss / 敌人动画被硬性锁死在**快照频率**（10Hz）——
                // 看起来就是"一跳一跳"或"卡住"。主机自己按 60fps 播，两端根本不同频。
                //
                // 改法与玩家幽灵那条已修好的路径（本文件 `ghostFrameNudgeAt` 那段，
                // "换 clip 才 Play、同 clip 内挪播放头并限流"）保持一致：
                //   * **换 clip** 才 `Play`，并把播放头跳到主机采到的相位；
                //   * 同一条 clip 内让**本地 animator 自己按本帧率走**，不再逐快照贴图；
                //   * 只有相位漂移超过阈值时才挪播放头并贴图，且逐实体限流，避免网络抖动
                //     把动画打成频闪（那条路径的注释里记着实测过的频闪原因）。
                // animator 不可用（被禁用且打不开 / 不在同一 GameObject / 无动画库）时，
                // 退回原来的逐帧贴图，行为与改动前完全一致。
                tk2dSpriteAnimator liveAnim = pa;
                // Boss intro controllers explicitly drive the authored animators while native time
                // is paused. A client-side free-running animator instead advances idle under scaled
                // time and then overwrites the streamed intro (Twins: stClip=27 but visible idle).
                // Boss replicas therefore use the authoritative clip/frame directly; frameIndex=255
                // above still means "authority has no clip", so their current presentation is kept.
                // Other enemies retain the smooth local playback introduced for #242.
                bool bossPresentation = st.actor.healthHaver != null && st.actor.healthHaver.HasHealthBar;
                if (st.guid == MeduziMuzzleGuid
                    && ApplyMeduziRootFrame(enemyId, st, liveAnim, clip)) return;
                if (!bossPresentation && liveAnim != null && liveAnim.Library != null
                    && ReferenceEquals(liveAnim.gameObject, spr.gameObject))
                {
                    if (st.replica != null && (st.clientTerminal || st.inactive || st.lastPacket < -50f
                        || !liveAnim.gameObject.activeInHierarchy)) return;
                    bool takingOverRoot = st.replica != null && st.replica.rootPlayback == null && st.guid != MeduziMuzzleGuid
                        && ReferenceEquals(liveAnim.gameObject, st.actor.gameObject)
                        && st.actor.healthHaver != null && !st.actor.healthHaver.IsBoss
                        && !CompanionAdmission.ActorIsCompanion(st.actor);
                    if (takingOverRoot)
                        st.replica.rootPlayback = new ReplicaRootPlayback(liveAnim, st.actor);
                    if (st.replica != null && st.replica.rootPlayback != null
                        && !st.replica.rootPlayback.Owns(liveAnim)) return;
                    if (!liveAnim.enabled)
                    {
                        // 造副本时统一关掉了 MonoBehaviour，animator 也一起被关；
                        // 不打开它就只能逐帧贴图，动画永远停在快照频率上。
                        liveAnim.enabled = true;
                        replicaAnimatorEnabled++;
                    }
                    bool liveClipChanged = liveAnim.CurrentClip != clip;
                    ReplicaRootPlayback root = st.replica != null ? st.replica.rootPlayback : null;
                    if (root != null)
                    {
                        bool first = takingOverRoot || liveClipChanged;
                        float fps = st.clipFps > 0f ? st.clipFps : clip.fps;
                        bool frozen = st.rootTimeScale == 0f || fps <= 0.001f;
                        bool wasFrozen = root.timeScale == 0f || liveAnim.ClipFps <= 0.001f;
                        root.timeScale = st.rootTimeScale;
                        bool once = clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once;
                        bool loop = clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Loop
                            || clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.RandomLoop
                            || clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.LoopSection
                            || clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.LoopFidget
                            || clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.PingPong;
                        bool running = !frozen && !tk2dSpriteAnimator.g_Paused
                            && clip.frames.Length > 1 && (once || loop);
                        bool replay = running && (loop ? !liveAnim.Playing : st.bodyFrameRewound);
                        if (first || running || !once) st.bodyFrameRewound = false;
                        if (first || replay)
                        {
                            if (first) root.BeginClip();
                            if (replay && !first && once) liveAnim.Stop();
                            liveAnim.Play(clip, 0f, st.clipFps, true);
                        }
                        else if (liveAnim.ClipFps != fps) liveAnim.ClipFps = st.clipFps;
                        root.SetFreezePause(frozen && clip.frames.Length > 1
                            && clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.PingPong);
                        if (running && liveAnim.Playing && liveAnim.Paused) liveAnim.Resume();
                        // Freeze entry seeks once, but only a host rewind can restart a stopped Once.
                        if (!first && !replay && !(frozen && !wasFrozen))
                        {
                            if (!running) return;
                            int currentFrame = EnemyChildPlayback.ReadFrame(liveAnim);
                            if (!liveAnim.Playing)
                            {
                                // A stopped Once cannot catch up on its own after thaw.
                                if (!once || (currentFrame == frameIndex && spr.spriteId == frame.spriteId
                                    && spr.Collection == collection)) return;
                            }
                            else
                            {
                                if (EnemyChildPlayback.Drift(currentFrame, frameIndex, clip)
                                    <= ReplicaFrameDriftMax || Time.unscaledTime - st.replicaFrameNudgeAt
                                    < ReplicaFrameNudgeSeconds) return;
                                st.replicaFrameNudgeAt = Time.unscaledTime;
                                replicaFrameNudges++;
                            }
                        }
                        EnemyChildPlayback.Seek(liveAnim, frameIndex, !first && !replay);
                        root.RestoreOutlineAt(clip, frameIndex);
                        return;
                    }
                    bool enteringFreeze = !liveClipChanged && liveAnim.ClipFps != st.clipFps
                        && st.clipFps > 0f && st.clipFps <= 0.001f;
                    bool rewound = st.bodyFrameRewound;
                    st.bodyFrameRewound = false;
                    if (liveClipChanged)
                    {
                        float startTime = (clip.fps > 0f && st.frameIndex > 0)
                            ? Mathf.Min(st.frameIndex / clip.fps, (clip.frames.Length - 0.01f) / clip.fps)
                            : 0f;
                        liveAnim.Play(clip, startTime, 0f);
                        liveAnim.ClipFps = st.clipFps;
                    }
                    else if (clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once && clip.frames.Length > 1
                        && (rewound || (enteringFreeze && !liveAnim.Playing && frameIndex < clip.frames.Length - 1)))
                    {
                        liveAnim.Stop();
                        liveAnim.Play(clip, 0f, st.clipFps, true);
                        EnemyChildPlayback.Seek(liveAnim, frameIndex, false);
                    }
                    else
                    {
                        if (liveAnim.ClipFps != st.clipFps) liveAnim.ClipFps = st.clipFps;
                        if (enteringFreeze && liveAnim.CurrentFrame != frameIndex)
                            EnemyChildPlayback.Seek(liveAnim, frameIndex, true);
                        else if (EnemyChildPlayback.Drift(liveAnim.CurrentFrame, frameIndex, clip) > ReplicaFrameDriftMax
                            && Time.unscaledTime - st.replicaFrameNudgeAt >= ReplicaFrameNudgeSeconds)
                        {
                            st.replicaFrameNudgeAt = Time.unscaledTime;
                            replicaFrameNudges++;
                            EnemyChildPlayback.Seek(liveAnim, frameIndex, true);
                        }
                    }
                    return;
                }
                if (spr.spriteId == frame.spriteId && spr.Collection == collection) return;
                spr.SetSprite(collection, frame.spriteId);
            } while (false);
            if (invalid)
            {
                enemyBodyFrameInvalid++;
                if (Time.unscaledTime - enemyBodyDiagAt > 2f
                    && st.actor != null
                    && enemyBodyDiagReported.Add(st.actor.GetInstanceID()))
                {
                    enemyBodyDiagAt = Time.unscaledTime;
                    LogBoth("Enemy body frame invalid: enemyId=" + enemyId + " clip=" + st.clipIndex
                        + " frame=" + st.frameIndex + " (total=" + enemyBodyFrameInvalid + ")");
                }
            }
        }

        // =========================================================================================
        // #207：SnakeGuy 的 vfx 子物体独立相位通道（0xC4，主机 → 全体，floor 作用域）。
        //
        // 票面 5327 的退回原文要求补一条独立子物体相位通道：子物体路径/挂点 + clip 名 + frame
        // （含局部变换），并且不得用根身体 0x10 顶替。SnakeGuy（GUID e861e59012954ab2b9b6977da85cb83c）
        // 的 vfx 子物体上有自己的 tk2dSpriteAnimator（可渲染 clip 仅 attack_vfx，19 帧 @ 12fps；
        // 根是 attack，15 帧 @ 12fps），所以这里单独为它记一份相位：
        //   * 主机：每一帧读子物体自己的 clip 名/帧/可见性/局部变换，只有变化或 30 帧心跳才发一条
        //     记录（逐实体 seq 递增，≤ MaxRecords 一条数据报）；只采样注册表里的 guid。
        //   * 客机：收到后按路径 hash 解析本端复制体上的同一个子物体，用子动画器自己的
        //     Play + SetFrame 手工贴相位（不启用副本动画器、不跑 AI），并按可见位切 renderer。
        //   * 既有 0x10 一个字节都不改：本通道是加法型，旧端在 IsCompletePacket 的 default 与
        //     IsWorldPayload 白名单两处静默丢掉它（行为退回到今天）。
        // 线上布局/量化的真源是 EtgMultiplayerEnemyChildAnimWire；本段只做采样/应用与有界计数。
        // =========================================================================================

        private const int EnemyChildAnimHeartbeatFrames = 30;
        private const float EnemyChildAnimPendingSeconds = 6f;
        private const int EnemyChildAnimPendingMax = 64;
        private const int EnemyChildAnimLogCap = 12;
        private const float EnemyChildAnimLogSeconds = 1f;

        private sealed class PendingEnemyChildAnim
        {
            public uint pathHash;
            public uint clipHash;
            public byte clipIndex;
            public byte frame;
            public byte flags;
            public short x;
            public short y;
            public short z;
            public short rot;
            public short scale;
            public uint seq;
            public uint hostUtcMs;
            public float until;
        }

        private readonly List<EnemyChildAnimWire.Record> enemyChildAnimBatch =
            new List<EnemyChildAnimWire.Record>();
        private readonly Dictionary<int, EnemyState> hostEnemyChildAnimCandidates = new Dictionary<int, EnemyState>();
        private readonly EnemyChildAnimWire.Record enemyChildAnimScratchRecord = new EnemyChildAnimWire.Record();
        private readonly Dictionary<int, PendingEnemyChildAnim> enemyChildAnimPending =
            new Dictionary<int, PendingEnemyChildAnim>();
        private readonly List<int> enemyChildAnimScratch = new List<int>();
        private readonly Dictionary<int, float> enemyChildAnimLogAt = new Dictionary<int, float>();
        private int enemyChildAnimQueued;
        private float enemyChildAnimPendingTimer;
        private long enemyChildAnimSentRecords, enemyChildAnimReceived, enemyChildAnimApplied;
        private long enemyChildAnimStaleSeq, enemyChildAnimUnknownPath, enemyChildAnimUnknownClip;
        private long enemyChildAnimMissingActor, enemyChildAnimResolveFailed, enemyChildAnimIndexMismatch;
        private long enemyChildAnimRejected, enemyChildAnimLogLines;

        private static uint EnemyChildAnimNowUtcMs()
        {
            return (uint)(DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond);
        }

        private EnemyChildAnimWire.Record GetEnemyChildAnimRecord(int index)
        {
            while (enemyChildAnimBatch.Count <= index) enemyChildAnimBatch.Add(new EnemyChildAnimWire.Record());
            return enemyChildAnimBatch[index];
        }

        // 解析/缓存子物体与动画器。路径来自注册表（本票只有 SnakeGuy → vfx），找不到就保持未绑定、
        // 下一帧重试；不臆造挂点、不退化成根动画器（票面失败条：不得用根 0x10 顶替）。
        private bool BindEnemyChildAnimState(EnemyState state, string path)
        {
            if (state == null || state.actor == null) return false;
            if (ReferenceEquals(state.childAnimActor, state.actor) && state.childAnimTransform != null
                && state.childAnimAnimator != null && state.childAnimSprite != null
                && state.childAnimTransform.IsChildOf(state.actor.transform))
                return true;
            Transform child = null;
            try { child = state.actor.transform.Find(path); }
            catch (Exception) { child = null; }
            if (child == null)
            {
                try
                {
                    Transform[] all = state.actor.GetComponentsInChildren<Transform>(true);
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i] == null) continue;
                        if (!String.Equals(all[i].name, path, StringComparison.Ordinal)) continue;
                        child = all[i];
                        break;
                    }
                }
                catch (Exception) { child = null; }
            }
            if (child == null)
            {
                enemyChildAnimResolveFailed++;
                return false;
            }
            tk2dSpriteAnimator animator = null;
            try { animator = child.GetComponent<tk2dSpriteAnimator>(); }
            catch (Exception) { animator = null; }
            if (animator == null)
            {
                try
                {
                    AIAnimator ai = child.GetComponent<AIAnimator>();
                    if (ai != null) animator = ai.spriteAnimator;
                }
                catch (Exception) { animator = null; }
            }
            tk2dBaseSprite sprite = null;
            try { sprite = child.GetComponent<tk2dBaseSprite>(); }
            catch (Exception) { sprite = null; }
            if (sprite == null && animator != null) sprite = animator.sprite;
            if (animator == null || sprite == null)
            {
                enemyChildAnimResolveFailed++;
                return false;
            }
            state.childAnimActor = state.actor;
            state.childAnimPathHash = EnemyChildAnimWire.HashText(path);
            state.childAnimTransform = child;
            state.childAnimAnimator = animator;
            state.childAnimSprite = sprite;
            if (hosting) state.childAnimPrimed = false;
            return true;
        }

        private void TrackHostEnemyChild(int id, EnemyState state)
        {
            if (EnemyChildAnimWire.TryGetChildPath(state.guid, out state.hostChildAnimPath))
                hostEnemyChildAnimCandidates[id] = state;
            else
                TrackHostEnemyChildAnimator((ushort)id, state.guid);
        }

        // 主机：只采样注册表里的 enemy，变化或心跳才排队；组包成功才记账（会话未开时下一帧重试）。
        private void TickEnemyChildAnim()
        {
            if (hostEnemyChildAnimCandidates.Count == 0) { enemyChildAnimQueued = 0; return; }
            // 会话未开时单机不该为这一票的怪反复组包：没有接收方，广播必然失败，
            // 记账也不会前进（childAnimSentFrame 不动 → 每帧都“变化”）。直接跳过，
            // 会话一旦开始 childAnimPrimed 仍是 false，第一条变化记录会把当前相位补齐。
            if (!sessionStarted) { enemyChildAnimQueued = 0; return; }
            int frame = Time.frameCount;
            foreach (KeyValuePair<int, EnemyState> kv in hostEnemyChildAnimCandidates)
            {
                EnemyState state = kv.Value;
                if (state.floor != hostFloorCounter || !BindEnemyChildAnimState(state, state.hostChildAnimPath)) continue;
                tk2dSpriteAnimator animator = state.childAnimAnimator;
                Transform child = state.childAnimTransform;
                if (animator == null || child == null) continue;
                tk2dSpriteAnimationClip clip = animator.CurrentClip;
                if (clip == null || clip.frames == null || clip.frames.Length == 0) continue;
                if (clip.name == null) continue;
                tk2dSpriteAnimation library = animator.Library;
                tk2dSpriteAnimationClip[] clips = library != null ? library.clips : null;
                if (!ReferenceEquals(state.childAnimLastClip, clip) || !ReferenceEquals(state.childAnimLastClips, clips)
                    || state.childAnimLastClipName != clip.name)
                {
                    int index = clips != null ? Array.IndexOf(clips, clip) : -1;
                    state.childAnimLastClip = clip;
                    state.childAnimLastClips = clips;
                    state.childAnimLastClipName = clip.name;
                    state.childAnimLastClipHash = EnemyChildAnimWire.HashText(clip.name);
                    state.childAnimLastClipIndex = index >= 0 && index <= byte.MaxValue ? (byte)index : (byte)0;
                }
                uint clipHash = state.childAnimLastClipHash;
                byte clipIndex = state.childAnimLastClipIndex;
                int frameIndex = Mathf.Clamp(animator.CurrentFrame, 0, clip.frames.Length - 1);
                bool visible = false;
                tk2dBaseSprite sprite = state.childAnimSprite;
                if (sprite != null && sprite.renderer != null)
                    visible = sprite.renderer.enabled && sprite.gameObject.activeInHierarchy;
                Vector3 localPosition = child.localPosition;
                Vector3 localEuler = child.localEulerAngles;
                Vector3 localScale = child.localScale;
                short x = EnemyChildAnimWire.QuantizePosition(localPosition.x);
                short y = EnemyChildAnimWire.QuantizePosition(localPosition.y);
                short z = EnemyChildAnimWire.QuantizePosition(localPosition.z);
                short rot = EnemyChildAnimWire.QuantizeRotationZ(localEuler.z);
                short scale = EnemyChildAnimWire.QuantizeScale(localScale.x);
                bool changed = !state.childAnimPrimed
                    || state.childAnimClipHash != clipHash
                    || state.childAnimClipIndex != clipIndex
                    || state.childAnimFrame != (byte)frameIndex
                    || state.childAnimVisible != visible
                    || state.childAnimX != x || state.childAnimY != y || state.childAnimZ != z
                    || state.childAnimRot != rot || state.childAnimScale != scale;
                bool heartbeat = frame - state.childAnimSentFrame >= EnemyChildAnimHeartbeatFrames;
                if (!changed && !heartbeat) continue;
                if (enemyChildAnimQueued >= EnemyChildAnimWire.MaxRecords) FlushEnemyChildAnimBatch();
                EnemyChildAnimWire.Record record = GetEnemyChildAnimRecord(enemyChildAnimQueued);
                record.id = (ushort)kv.Key;
                record.pathHash = state.childAnimPathHash;
                record.clipHash = clipHash;
                record.clipIndex = clipIndex;
                record.frame = (byte)frameIndex;
                record.flags = (byte)(EnemyChildAnimWire.FlagClipValid
                    | (visible ? EnemyChildAnimWire.FlagVisible : 0)
                    | EnemyChildAnimWire.FlagTransformValid);
                record.x = x;
                record.y = y;
                record.z = z;
                record.rot = rot;
                record.scale = scale;
                record.seq = state.childAnimSeq + 1u;
                record.hostUtcMs = EnemyChildAnimNowUtcMs();
                enemyChildAnimQueued++;
            }
            FlushEnemyChildAnimBatch();
        }

        private void FlushEnemyChildAnimBatch()
        {
            int queued = enemyChildAnimQueued;
            enemyChildAnimQueued = 0;
            int start = 0;
            while (start < queued)
            {
                int count = Math.Min(EnemyChildAnimWire.MaxRecords, queued - start);
                byte[] packet = EnemyChildAnimWire.Build(ProtocolRevision, enemyChildAnimBatch, start, count);
                if (packet == null) break;
                if (!BroadcastWorldPacket(packet)) break;   // 会话未开：不留账，下一帧重来
                for (int i = 0; i < count; i++) CommitEnemyChildAnimHost(enemyChildAnimBatch[start + i]);
                enemyChildAnimSentRecords += count;
                start += count;
            }
        }

        private void CommitEnemyChildAnimHost(EnemyChildAnimWire.Record record)
        {
            EnemyState state;
            if (!enemyStates.TryGetValue(record.id, out state) || state == null) return;
            state.childAnimPathHash = record.pathHash;
            state.childAnimClipHash = record.clipHash;
            state.childAnimClipIndex = record.clipIndex;
            state.childAnimFrame = record.frame;
            state.childAnimVisible = (record.flags & EnemyChildAnimWire.FlagVisible) != 0;
            state.childAnimX = record.x;
            state.childAnimY = record.y;
            state.childAnimZ = record.z;
            state.childAnimRot = record.rot;
            state.childAnimScale = record.scale;
            state.childAnimSeq = record.seq;
            state.childAnimHostUtcMs = record.hostUtcMs;
            state.childAnimSentFrame = Time.frameCount;
            state.childAnimPrimed = true;
        }

        private void HandleEnemyChildAnim(byte[] data)
        {
            if (!IsClient) return;
            if (!EnemyChildAnimWire.Validate(data, ProtocolRevision)) { enemyChildAnimRejected++; return; }
            int count = data[EnemyChildAnimWire.CountOffset];
            for (int i = 0; i < count; i++)
            {
                EnemyChildAnimWire.Record record = enemyChildAnimScratchRecord;
                if (!EnemyChildAnimWire.ReadRecord(data, i, record)) continue;
                enemyChildAnimReceived++;
                int id = record.id;
                EnemyState state;
                AIActor actor = null;
                if (enemyStates.TryGetValue(id, out state) && state != null) actor = state.actor;
                if (actor == null) { DeferEnemyChildAnim(record); continue; }
                ApplyEnemyChildAnimRecord(id, state, actor, record);
            }
        }

        private void DeferEnemyChildAnim(EnemyChildAnimWire.Record record)
        {
            enemyChildAnimMissingActor++;
            PendingEnemyChildAnim existing;
            if (enemyChildAnimPending.TryGetValue(record.id, out existing)
                && !IsEnemySampleNewer(record.seq, existing.seq)) return;
            if (!enemyChildAnimPending.ContainsKey(record.id)
                && enemyChildAnimPending.Count >= EnemyChildAnimPendingMax) return;
            PendingEnemyChildAnim pending = new PendingEnemyChildAnim();
            pending.pathHash = record.pathHash;
            pending.clipHash = record.clipHash;
            pending.clipIndex = record.clipIndex;
            pending.frame = record.frame;
            pending.flags = record.flags;
            pending.x = record.x;
            pending.y = record.y;
            pending.z = record.z;
            pending.rot = record.rot;
            pending.scale = record.scale;
            pending.seq = record.seq;
            pending.hostUtcMs = record.hostUtcMs;
            pending.until = Time.unscaledTime + EnemyChildAnimPendingSeconds;
            enemyChildAnimPending[record.id] = pending;
        }

        // 定义比读数晚到（新实体的 MsgEnemySpawn 晚一个往返）：建出镜像时把等着的那条落上去。
        private void ApplyPendingEnemyChildAnim(int id, AIActor actor)
        {
            if (actor == null) return;
            PendingEnemyChildAnim pending;
            if (!enemyChildAnimPending.TryGetValue(id, out pending)) return;
            enemyChildAnimPending.Remove(id);
            if (Time.unscaledTime >= pending.until) return;
            EnemyState state;
            if (!enemyStates.TryGetValue(id, out state) || state == null) return;
            EnemyChildAnimWire.Record record = enemyChildAnimScratchRecord;
            record.id = (ushort)id;
            record.pathHash = pending.pathHash;
            record.clipHash = pending.clipHash;
            record.clipIndex = pending.clipIndex;
            record.frame = pending.frame;
            record.flags = pending.flags;
            record.x = pending.x;
            record.y = pending.y;
            record.z = pending.z;
            record.rot = pending.rot;
            record.scale = pending.scale;
            record.seq = pending.seq;
            record.hostUtcMs = pending.hostUtcMs;
            ApplyEnemyChildAnimRecord(id, state, actor, record);
        }

        private void TickPendingEnemyChildAnim(float dt)
        {
            enemyChildAnimPendingTimer += dt;
            if (enemyChildAnimPendingTimer < 0.5f) return;
            enemyChildAnimPendingTimer = 0f;
            if (enemyChildAnimPending.Count == 0) return;
            enemyChildAnimScratch.Clear();
            foreach (KeyValuePair<int, PendingEnemyChildAnim> kv in enemyChildAnimPending)
                if (Time.unscaledTime >= kv.Value.until) enemyChildAnimScratch.Add(kv.Key);
            for (int i = 0; i < enemyChildAnimScratch.Count; i++) enemyChildAnimPending.Remove(enemyChildAnimScratch[i]);
            enemyChildAnimScratch.Clear();
        }

        // 客机落写：clip 名 hash 是真源（clipIndex 交叉校验）、seq 拒乱序，Play+SetFrame 手工贴帧，
        // 不启用副本动画器、不跑 AI；可见位与局部变换照抄权威端。
        private void ApplyEnemyChildAnimRecord(int id, EnemyState state, AIActor actor,
            EnemyChildAnimWire.Record record)
        {
            if (actor == null || state == null) return;
            string path;
            if (!EnemyChildAnimWire.TryGetChildPath(state.guid, out path))
            {
                enemyChildAnimUnknownPath++;
                return;
            }
            if (record.pathHash != EnemyChildAnimWire.HashText(path))
            {
                enemyChildAnimUnknownPath++;
                return;
            }
            if (!BindEnemyChildAnimState(state, path)) return;
            if (state.childAnimPrimed && !IsEnemySampleNewer(record.seq, state.childAnimSeq))
            {
                enemyChildAnimStaleSeq++;
                return;
            }
            tk2dSpriteAnimator animator = state.childAnimAnimator;
            tk2dSpriteAnimationClip clip = null;
            bool clipValid = (record.flags & EnemyChildAnimWire.FlagClipValid) != 0;
            if (clipValid)
            {
                if (animator == null || animator.Library == null || animator.Library.clips == null)
                {
                    enemyChildAnimUnknownClip++;
                    return;
                }
                tk2dSpriteAnimationClip[] clips = animator.Library.clips;
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i] == null || clips[i].name == null) continue;
                    if (EnemyChildAnimWire.HashText(clips[i].name) != record.clipHash) continue;
                    clip = clips[i];
                    break;
                }
                if (clip == null)
                {
                    enemyChildAnimUnknownClip++;
                    return;
                }
                if (clips.Length > 0)
                {
                    int expected = Array.IndexOf(clips, clip);
                    if (expected >= 0 && expected != record.clipIndex) enemyChildAnimIndexMismatch++;
                }
                int frameIndex = Mathf.Clamp((int)record.frame, 0, clip.frames.Length - 1);
                try
                {
                    // 只在换 clip 时 Play：同一 clip 内逐条 SetFrame 贴相位，避免每包重播动画事件。
                    if (animator.CurrentClip != clip) animator.Play(clip);
                    animator.SetFrame(frameIndex, false);
                }
                catch (Exception)
                {
                    enemyChildAnimUnknownClip++;
                    return;
                }
                state.childAnimClipHash = record.clipHash;
                state.childAnimClipIndex = record.clipIndex;
                state.childAnimFrame = (byte)frameIndex;
            }
            if ((record.flags & EnemyChildAnimWire.FlagVisible) != 0)
            {
                if (state.childAnimSprite != null && state.childAnimSprite.renderer != null)
                    state.childAnimSprite.renderer.enabled = true;
                state.childAnimVisible = true;
            }
            else
            {
                if (state.childAnimSprite != null && state.childAnimSprite.renderer != null)
                    state.childAnimSprite.renderer.enabled = false;
                state.childAnimVisible = false;
            }
            if ((record.flags & EnemyChildAnimWire.FlagTransformValid) != 0 && state.childAnimTransform != null)
            {
                Transform child = state.childAnimTransform;
                child.localPosition = new Vector3(
                    EnemyChildAnimWire.DequantizePosition(record.x),
                    EnemyChildAnimWire.DequantizePosition(record.y),
                    EnemyChildAnimWire.DequantizePosition(record.z));
                float scale = EnemyChildAnimWire.DequantizeScale(record.scale);
                if (scale > 0f) child.localScale = new Vector3(scale, scale, scale);
                child.localRotation = Quaternion.Euler(0f, 0f, EnemyChildAnimWire.DequantizeRotationZ(record.rot));
                state.childAnimX = record.x;
                state.childAnimY = record.y;
                state.childAnimZ = record.z;
                state.childAnimRot = record.rot;
                state.childAnimScale = record.scale;
            }
            state.childAnimPathHash = record.pathHash;
            state.childAnimSeq = record.seq;
            state.childAnimHostUtcMs = record.hostUtcMs;
            state.childAnimAppliedUtcMs = EnemyChildAnimNowUtcMs();
            state.childAnimPrimed = true;
            enemyChildAnimApplied++;
            LogEnemyChildAnimClient(id, state);
        }

        private void LogEnemyChildAnimClient(int id, EnemyState state)
        {
            if (enemyChildAnimLogLines >= EnemyChildAnimLogCap) return;
            float now = Time.unscaledTime;
            float last;
            if (enemyChildAnimLogAt.TryGetValue(id, out last) && now - last < EnemyChildAnimLogSeconds) return;
            enemyChildAnimLogAt[id] = now;
            enemyChildAnimLogLines++;
            LogBoth("ENEMY-CHILD-ANIM key=" + id
                + " clip=" + state.childAnimClipHash.ToString("X8")
                + " index=" + state.childAnimClipIndex
                + " frame=" + state.childAnimFrame
                + " visible=" + (state.childAnimVisible ? 1 : 0)
                + " seq=" + state.childAnimSeq
                + " hostUtcMs=" + state.childAnimHostUtcMs
                + " appliedUtcMs=" + state.childAnimAppliedUtcMs);
        }

        // 楼层/会话级清理：与 ResetEnemyHealthState 同一处调用（逐实体表按层重开）。
        private void ResetEnemyChildAnimState()
        {
            enemyChildAnimQueued = 0;
            hostEnemyChildAnimCandidates.Clear();
            enemyChildAnimPending.Clear();
            enemyChildAnimScratch.Clear();
            enemyChildAnimLogAt.Clear();
            enemyChildAnimPendingTimer = 0f;
        }

        private string DescribeEnemyChildAnim()
        {
            return "echild[tx=" + enemyChildAnimSentRecords
                + ":rx" + enemyChildAnimReceived
                + ":app" + enemyChildAnimApplied
                + ":stale" + enemyChildAnimStaleSeq
                + ":nopath" + enemyChildAnimUnknownPath
                + ":noclip" + enemyChildAnimUnknownClip
                + ":noactor" + enemyChildAnimMissingActor
                + ":resolve" + enemyChildAnimResolveFailed
                + ":idx" + enemyChildAnimIndexMismatch
                + ":rej" + enemyChildAnimRejected
                + ":pend" + enemyChildAnimPending.Count
                + ":log" + enemyChildAnimLogLines + "]";
        }

        // 两端层号不一致持续了多久（迟滞用；层号一致时清零）。键 = `Peer.assignedSlot`。
        private readonly Dictionary<int, float> peerFloorMismatchSince = new Dictionary<int, float>();
        private readonly List<int> scratchOrphanGhostIds = new List<int>();
        private const float GhostFloorMismatchGraceSeconds = 0.4f;   // 呈现层"先藏"的宽限
        private const float GhostDestroyGraceSeconds = 2.5f;         // 真正回收身体的宽限

        private float PeerFloorMismatchSeconds(Peer peer, bool sameFloor)
        {
            int slot = peer.assignedSlot;
            if (sameFloor)
            {
                peerFloorMismatchSince.Remove(slot);
                return 0f;
            }
            float since;
            if (!peerFloorMismatchSince.TryGetValue(slot, out since))
            {
                peerFloorMismatchSince[slot] = Time.unscaledTime;
                return 0f;
            }
            return Time.unscaledTime - since;
        }

        private void TickGhosts(float dt)
        {
            bool localInGame = lastLocalValid;
            if (!localInGame || gameOverRequested || settlementPending || settlementFinalized)
            {
                ClearGhosts();
                return;
            }

            scratchDeadIds.Clear();
            List<int> dead = scratchDeadIds;
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                Peer p = kv.Value;
                // 迟滞（用户 2026-09-23 现场报"队友一直闪烁"，读数 `ghosts=0→3→0→41→0→471→0`）：
                // 身体"在不在"**不能逐帧硬判** —— 换层时两端层号本来就有一小段不同步（带延迟时更长），
                // 原来 `alive` 里直接带 `floor ==` 会让身体**反复销毁重建**。现在：层号不一致在
                // `GhostFloorMismatchGraceSeconds` 内仍按"在"处理（要不要藏交给呈现层），
                // 连续不一致到 `GhostDestroyGraceSeconds` 才真的回收。
                bool fresh = p.hasPos && p.hasIdentity && RemotePoseFresh(p);
                bool sameFloor = p.floor == (IsClient ? myFloor : hostFloorCounter);
                float mismatch = PeerFloorMismatchSeconds(p, sameFloor);
                bool alive = fresh && (sameFloor || mismatch < GhostDestroyGraceSeconds);
                GameObject go;
                if (alive)
                {
                    ghosts.TryGetValue(kv.Key, out go);
                    // rebuild when the remote player changed character or switched to/from the
                    // Past spaceship form (`charIdentity` alone doesn't change there).
                    byte knownId;
                    ghostIdentity.TryGetValue(kv.Key, out knownId);
                    bool wantShip = GhostWantsShip();
                    if (go != null && (knownId != p.charIdentity || ghostShips.Contains(kv.Key) != wantShip))
                    {
                        // The body is about to be replaced: its outline (and the material this mod
                        // owns) is released while the body still exists, not after a destroy.
                        ReleasePresentation(p.assignedSlot);
                        DestroyShadowPeer(p.assignedSlot);
                        DetachPlayerCheeseGhost(p.assignedSlot);
                        RetirePlayerCardboardGhost(p.assignedSlot);
                        ghostBodies.Remove(kv.Key);
                        DrawSmoothing.Clear(go.transform);
                        UnityEngine.Object.Destroy(go);
                        ghosts.Remove(kv.Key);
                        go = null;
                    }
                    if (go == null)
                    {
                        go = MakeGhost(p);
                        if (go != null)
                        {
                            p.ghostFrameNudgeAt = -99f;
                            ghosts[kv.Key] = go;
                            ghostIdentity[kv.Key] = p.charIdentity;
                            if (wantShip) ghostShips.Add(kv.Key); else ghostShips.Remove(kv.Key);
                            LogBoth("Ghost online for " + kv.Key + " (slot " + p.assignedSlot +
                                    ", character " + p.charIdentity + (wantShip ? ", ship" : "") + ")"
                                    + GhostShape(go)
                                    + (wantShip ? ShipCompare(PrefabBodyAnimator(go) != null
                                        ? PrefabBodyAnimator(go).GetComponent<tk2dBaseSprite>() : null) : ""));
                        }
                    }
                    if (go != null)
                    {
                        float interval = 1f / Mathf.Max(cfgSendRateHz.Value, 1f);
                        Vector3 target = Vector3.zero;
                        bool played = false;
                        p.presGunPlayed = false;
                        // 2026-10-27 播放缓冲：有发送端时间轴就按「现在 - 自适应延迟」插值（身体与动画同一时刻），
                        // 没有（旧端/裸姿态/刚换命名空间）才回到旧的最新样本外推。
                        if (cfgRemotePlayout.Value && p.playoutClock.Started && p.playoutHistory.Count >= 2)
                        {
                            float px, py;
                            PlayoutFrame shown;
                            bool extrapolated;
                            if (p.playoutHistory.Sample(p.playoutClock.RenderTime(Time.unscaledTime),
                                    out px, out py, out shown, out extrapolated))
                            {
                                target = new Vector3(px, py, p.netPos.z);
                                p.presClip = shown.clip;
                                p.presClipFlags = shown.flags;
                                p.presFrame = shown.frame;
                                p.presFlip = (shown.flags & FlagFlipX) != 0;
                                p.presSprX = shown.sprX;
                                p.presGunId = shown.gunId;
                                p.presGunAngle = shown.gunAngle;
                                p.presGunOffset = new Vector2(shown.gunOffsetX, shown.gunOffsetY);
                                p.presGunPlayed = true;
                                played = true;
                                if (extrapolated) playoutExtrapolatedFrames++; else playoutInterpolatedFrames++;
                            }
                        }
                        if (!played)
                        {
                            playoutLegacyFrames++;
                            p.presClip = p.clipIndex;
                            p.presClipFlags = p.clipFlags;
                            p.presFrame = p.clipFrame;
                            p.presFlip = p.flipX;
                            p.presSprX = p.sprLocalX;
                            target = InterpEntityHistory(p.history, p.prevNetPos, p.netPos, p.lastPoseRenderTime, interval);
                            if (cfgRemotePlayerArrivalExtrapolation.Value && p.poseGate.Watermark.HasPoseSeq && p.history.Count >= 2)
                            {
                                float x, y, vx, vy;
                                if (p.history.TrySampleFromAge(Time.unscaledTime - p.poseUpdatedAt, out x, out y, out vx, out vy))
                                    target = new Vector3(x, y, p.netPos.z);
                            }
                        }
                        target.z -= 0.5f; // keep the ghost behind the local player
                        Vector3 cur = go.transform.position;
                        float distSq = (cur - target).sqrMagnitude;
                        go.transform.position = target;
                        if (distSq >= 2.25f)
                        {
                            p.smoothVel = Vector2.zero;
                            DrawSmoothing.Clear(go.transform);
                        }
                        else if (distSq > 0.000004f && dt > 0.0001f)
                        {
                            Vector2 expected = (Vector2)cur + p.smoothVel * dt;
                            Vector2 err = expected - (Vector2)target;
                            if (err.sqrMagnitude > 0.0004f)
                                DrawSmoothing.Corrected(go.transform, expected, target);
                            Vector2 stepVel = ((Vector2)target - (Vector2)cur) / dt;
                            p.smoothVel = Vector2.Lerp(p.smoothVel, stepVel, 0.5f);
                        }
                        else
                        {
                            p.smoothVel *= 0.5f;
                        }
                        DriveGhostAnimation(p, kv.Key, go);
                        // R8.4: the outline is created once per body (idempotent - the native
                        // manager keeps the child in step with SpriteChanged, nothing is added or
                        // removed per frame), so this is a lookup on the frames after the first.
                        EnsureRemoteOutline(p.assignedSlot, BodySpriteFor(kv.Key, go));
                        // R8.2/R8.3: the gun uses the same sample time as the body it belongs to
                        // (both are driven from this ghost's interpolated pose in the same tick).
                        UpdateRemoteGunVisual(p, go);
                        TickShadowPlayer(p, go);
                    }
                }
                else if (ghosts.TryGetValue(kv.Key, out go) && go != null)
                {
                    dead.Add(kv.Key);
                }
            }
            // R8.4: one decision per frame for body/gun/outline visibility, taken after the ghosts
            // and their guns were updated so the three cannot disagree.
            TickPresentation(dt);
            // R11（用户要求：队友需要在小地图显示）：原生只给本地玩家画地图标记，这里在同一个
            // Minimap 下为每个远端队友补一个。放在呈现之后，标记的可见性直接取同一帧的身体结论。
            TickMinimapMarkers(dt);
            TickGhostCorpses();
            // 孤儿清理（用户 2026-09-23 现场读数：`ghosts` 字典一度到 **471** 条）：队友从
            // `remotePlayers` 消失时不一定经过上面的 `dead` 分支，剩下的键原本只会在 `!localInGame`
            // 时被整体清掉 ⇒ 泄漏。这里每帧只做一次"字典比队友多"的便宜判断，多了才扫。
            if (ghosts.Count > remotePlayers.Count)
            {
                scratchOrphanGhostIds.Clear();
                foreach (KeyValuePair<int, GameObject> kv in ghosts)
                    if (!remotePlayers.ContainsKey(kv.Key)) scratchOrphanGhostIds.Add(kv.Key);
                for (int i = 0; i < scratchOrphanGhostIds.Count; i++) dead.Add(scratchOrphanGhostIds[i]);
            }
            for (int i = 0; i < dead.Count; i++)
            {
                GameObject go;
                if (!ghosts.TryGetValue(dead[i], out go)) continue;
                if (go != null) UnityEngine.Object.Destroy(go);
                ghosts.Remove(dead[i]);
                ghostIdentity.Remove(dead[i]);
                // The outline and the material this mod created for that body go with it.
                int orphanSlot = PeerSlotForKey(dead[i]);
                bool orphan = orphanSlot < 0;
                if (orphan) orphanSlot = dead[i];
                ReleasePresentation(orphanSlot);
                DestroyShadowPeer(orphanSlot);
                if (orphan) RetirePlayerCheeseGhost(orphanSlot);
                else DetachPlayerCheeseGhost(orphanSlot);
                RetirePlayerCardboardGhost(orphanSlot);
                ghostBodies.Remove(dead[i]);
                ghostCostumes.Remove(dead[i]);
                ghostShips.Remove(dead[i]);
                LogBoth("Ghost removed for " + dead[i]);
            }
            PruneRemoteGunVisuals();
        }

        private sealed class GhostCostume
        {
            public tk2dSpriteAnimation baseLibrary;
            public tk2dSpriteAnimation altLibrary;
            public tk2dSpriteAnimation shipCorpseLibrary;
            public bool altApplied;
            public byte overrideApplied;
            public byte character;
        }

        private readonly Dictionary<int, GhostCostume> ghostCostumes = new Dictionary<int, GhostCostume>();
        private long costumeSwaps, costumeMissing;

        private int PeerSlotForKey(int key)
        {
            Peer peer;
            return remotePlayers.TryGetValue(key, out peer) ? peer.assignedSlot : -1;
        }

        // #619：原版的条件是**这一局是 Pilot 的 Past**（`Dungeon.cs:1596-1601`：
        // `LevelOverrideState == CHARACTER_PAST && PrimaryPlayer.characterIdentity == Pilot`），
        // 不是「队友自己是 Pilot」。Pilot 的 Past 一到，**所有队友**都换成 `PlayerCoopShip`。
        // 判据读场景里的 `PilotPastController`（`pastSceneIsPilot`），不读本机
        // `PrimaryPlayer`——客机上那是本地玩家，他未必是开场那个角色。
        private bool GhostWantsShip()
        {
            return pastSceneActive && pastSceneIsPilot;
        }

        // #619 诊断：ghost 建好后它到底长什么样——层级、sprite、动画。
        // 用户截图里队友显示成一颗红球/或整架消失，日志只看得到「建了」，
        // 看不出建出来的东西有没有可渲染的 sprite。
        private static string GhostShape(GameObject go)
        {
            if (go == null) return " shape=null";
            tk2dSpriteAnimator anim = PrefabBodyAnimator(go);
            tk2dBaseSprite sprite = anim != null ? anim.GetComponent<tk2dBaseSprite>() : null;
            StringBuilder sb = new StringBuilder(" shape=");
            sb.Append(go.name).Append("{children=").Append(go.transform.childCount);
            sb.Append(",anim=").Append(anim == null ? "-" : anim.name);
            sb.Append(",sprite=").Append(sprite == null ? "-" : sprite.name);
            if (sprite != null)
            {
                sb.Append(",id=").Append(sprite.spriteId);
                sb.Append(",tex=").Append(sprite.Collection != null ? sprite.Collection.spriteCollectionName : "-");
                sb.Append(",en=").Append(sprite.renderer != null && sprite.renderer.enabled ? 1 : 0);
                Vector3 lp = sprite.transform.localPosition;
                sb.Append(",lp=").Append(lp.x.ToString("F2")).Append(",").Append(lp.y.ToString("F2"))
                    .Append(",").Append(lp.z.ToString("F2"));
                // 机身实际渲染用的那张图，以及调色板槽有没有被写进去。
                // `tex=` 读的是 collection 名（`Pilot_Ship_Collection`），那是图集**身份**；
                // 真正决定像素的是材质上的 `_MainTex`——`PlayerPalettized` 下它是
                // `atlas0_pmap` 那张红色遮罩，靠 `_PaletteTex` 才映射成真实颜色。
                // 两者要一起看才知道画出来是飞船还是那颗红球。
                Material mat = sprite.renderer != null ? sprite.renderer.sharedMaterial : null;
                if (mat != null)
                {
                    Texture main = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                    Texture pal = mat.HasProperty("_PaletteTex") ? mat.GetTexture("_PaletteTex") : null;
                    sb.Append(",main=").Append(main != null ? main.name : "-");
                    sb.Append(",pal=").Append(pal != null ? pal.name : "-");
                    sb.Append(",shader=").Append(mat.shader != null ? mat.shader.name : "-");
                }
            }
            if (anim != null && anim.CurrentClip != null) sb.Append(",clip=").Append(anim.CurrentClip.name);
            return sb.Append("}").ToString();
        }

        // #619 诊断：把「原版自己渲染的飞船」与「ghost 飞船」并排打出来。
        // 原版本机玩家在 Pilot Past 里用的是 `PlayerRogueShip` + `PlayerSpaceshipController`，
        // 它渲染正确；拿它当基准才能知道 ghost 差在哪一字段，而不是继续猜。
        private static string ShipCompare(tk2dBaseSprite ghost)
        {
            StringBuilder sb = new StringBuilder(" shipcmp{ghost=");
            DescribeShipSprite(sb, ghost);
            sb.Append(" | native=");
            try
            {
                PlayerController[] all = GameManager.Instance != null ? GameManager.Instance.AllPlayers : null;
                tk2dBaseSprite found = null;
                if (all != null)
                    for (int i = 0; i < all.Length; i++)
                        if (all[i] is PlayerSpaceshipController && all[i].sprite != null) { found = all[i].sprite; break; }
                DescribeShipSprite(sb, found);
            }
            catch (Exception e) { sb.Append("err:").Append(e.Message); }
            return sb.Append("}").ToString();
        }

        private static void DescribeShipSprite(StringBuilder sb, tk2dBaseSprite s)
        {
            if (s == null) { sb.Append("-"); return; }
            sb.Append("id=").Append(s.spriteId);
            sb.Append(",mode=").Append((int)s.OverrideMaterialMode);
            Renderer r = s.renderer;
            if (r == null) { sb.Append(",noRenderer"); return; }
            Material im = r.sharedMaterial;
            sb.Append(",mat=").Append(im != null ? im.name : "-");
            sb.Append(",matId=").Append(im != null ? im.GetInstanceID() : 0);
            if (im != null)
            {
                Texture main = im.HasProperty("_MainTex") ? im.GetTexture("_MainTex") : null;
                Texture pal = im.HasProperty("_PaletteTex") ? im.GetTexture("_PaletteTex") : null;
                sb.Append(",main=").Append(main != null ? main.name : "-");
                sb.Append(",pal=").Append(pal != null ? pal.name : "-");
                sb.Append(",shader=").Append(im.shader != null ? im.shader.name : "-");
                if (im.HasProperty("_OverrideColor")) { Color c = im.GetColor("_OverrideColor"); sb.Append(",ov=").Append(c.r.ToString("F2")).Append("/").Append(c.g.ToString("F2")).Append("/").Append(c.b.ToString("F2")).Append("/").Append(c.a.ToString("F2")); }
                if (im.HasProperty("_FlatColor")) { Color c = im.GetColor("_FlatColor"); sb.Append(",flat=").Append(c.r.ToString("F2")).Append("/").Append(c.g.ToString("F2")).Append("/").Append(c.b.ToString("F2")).Append("/").Append(c.a.ToString("F2")); }
                if (im.HasProperty("_Perpendicular")) sb.Append(",perp=").Append(im.GetFloat("_Perpendicular"));
            }
            sb.Append(",en=").Append(r.enabled ? 1 : 0);
            sb.Append(",visible=").Append(r.isVisible ? 1 : 0);
            sb.Append(",sort=").Append(r.sortingOrder);
        }

        private GameObject MakeGhost(Peer p)
        {
            try
            {
                if (p.charIdentity == byte.MaxValue) return MakeFallbackGhost(p);
                bool custom = CompatShadowCharacter.IsCustomIdentity(p.charIdentity);
                bool shipForm = GhostWantsShip();

                // #619：Pilot 的 Past 场景里，原版把**合作玩家**换成异色小飞机——
                // `Dungeon.cs:1590-1601`：`LevelOverrideState == CHARACTER_PAST`
                // && `PrimaryPlayer.characterIdentity == Pilot` && `!IsCoopPast`
                // → `BraveResources.Load("PlayerCoopShip")`。那个 prefab 的
                // `PlayerSpaceshipController.PaletteTex` 指向 `atlas0_coop_palette`，
                // 就是「异色」的来源（`PlayerSpaceshipController.cs:33-36` 把调色板
                // 塞进 `_PaletteTex`）。
                // 不换的话，客机看到的是队友**步行常规角色**，不是小飞机。
                string path = shipForm ? "PlayerCoopShip"
                    : CharacterSelectController.GetCharacterPathFromIdentity(custom
                        ? PlayableCharacters.Pilot : (PlayableCharacters)p.charIdentity);
                GameObject prefab = BraveResources.Load(path) as GameObject;
                if (prefab == null) return custom ? null : MakeFallbackGhost(p);

                GameObject go = UnityEngine.Object.Instantiate(prefab);
                go.name = "EtgmGhost_slot" + p.assignedSlot;
                // R8.6: the character's alternate costume is a different tk2dSpriteAnimation
                // library (often with its own atlas), authored on the prefab.  The instantiated
                // ghost has its logic stripped, so the libraries are read off the prefab here and
                // kept with the body: the receiver then swaps to *its own* copy of that library,
                // which is why a teammate's costume matches without shipping assets over the wire.
                try
                {
                    PlayerController prefabPlayer = prefab.GetComponent<PlayerController>();
                    // R11：这个角色自己的小地图图标 prefab（原生 `PlayerController.minimapIconPrefab`），
                    // 地图标记用它，而不是拿本地玩家的图标顶替。
                    try { ghostMinimapIcons[p.assignedSlot] = prefabPlayer != null ? prefabPlayer.minimapIconPrefab : null; }
                    catch (Exception) { }
                    GhostCostume costume;
                    if (!ghostCostumes.TryGetValue(p.assignedSlot, out costume))
                    {
                        costume = new GhostCostume();
                        ghostCostumes[p.assignedSlot] = costume;
                    }
                    // PlayerController.BaseAnimationLibrary is private; the prefab's *body*
                    // animator carries the base library, and AlternateCostumeLibrary is public.
                    // The body animator is the named one (a prefab also has item/held-object
                    // animators - taking the first one reverted a costume to ItemAnimation).
                    tk2dSpriteAnimator prefabAnimator = PrefabBodyAnimator(prefab);
                    costume.baseLibrary = prefabAnimator != null ? prefabAnimator.Library : null;
                    costume.altLibrary = prefabPlayer != null ? prefabPlayer.AlternateCostumeLibrary : null;
                    GameObject template;
                    if (custom && !shipForm && CompatApi.TryGetShadowCharacterPrefab(p.charIdentity, out template))
                    {
                        // Only the Pilot shell was cloned. Borrow the registered body's art, never
                        // its controller, events, children or minimap prefab (also instantiated later).
                        PlayerController sourcePlayer = template.GetComponent<PlayerController>();
                        tk2dBaseSprite source = sourcePlayer.sprite ?? FindBodySprite(template);
                        if (source != null && source.Collection != null)
                        {
                            tk2dSpriteAnimator anim = PrefabBodyAnimator(go);
                            tk2dBaseSprite target = anim.GetComponent<tk2dBaseSprite>();
                            tk2dSpriteAnimator sourceAnim = source.GetComponent<tk2dSpriteAnimator>();
                            anim.Stop();
                            anim.ForceClearCurrentClip();
                            anim.playAutomatically = false;
                            anim.MuteAudio = true;
                            anim.Library = costume.baseLibrary = sourceAnim != null ? sourceAnim.Library : null;
                            if (sourceAnim != null) anim.DefaultClipId = sourceAnim.DefaultClipId;
                            costume.altLibrary = sourcePlayer.AlternateCostumeLibrary;
                            target.usesOverrideMaterial = false;
                            target.SetSprite(source.Collection, source.spriteId);
                            Material authored = source.renderer.sharedMaterial;
                            if (authored != null && source.usesOverrideMaterial)
                            {
                                Material material = target.renderer.material;
                                material.shader = authored.shader;
                                material.CopyPropertiesFromMaterial(authored);
                                target.OverrideMaterialMode = source.OverrideMaterialMode;
                            }
                            target.scale = source.scale;
                            target.transform.localScale = source.transform.localScale;
                            target.transform.localPosition = source.transform.localPosition;
                        }
                    }
                    PlayerSpaceshipController prefabShip = prefabPlayer as PlayerSpaceshipController;
                    costume.shipCorpseLibrary = prefabShip != null ? prefabShip.TimefallCorpseLibrary : null;
                    costume.altApplied = false;
                    costume.character = p.charIdentity;
                }
                catch (Exception e) { LogBoth("costume libraries for character " + p.charIdentity + ": " + e.Message); }

                // keep only the body ("PlayerSprite") and a shadow if present:
                // hands are positioned by destroyed logic (they render as pink
                // error quads) and CollectedCoin is a prop with a gold icon
                // #619：`PlayerCoopShip` 的 `PlayerSprite` **不在根的直接子对象里**，
                // 它挂在 `PlayerRotatePoint` 下面（UnityPy 直读 brave_resources_001：
                // 根→PlayerRotatePoint(localPos 1.06,1.19,0)→PlayerSprite(localPos -1.06,-1.19,0.5)，
                // 两者相抵正好归零）。原来的裁剪只看直接子对象，`PlayerRotatePoint`
                // 不叫 `PlayerSprite` 就被整棵删掉，连同里面唯一的可见 sprite——
                // 客机因此只看到本地那一架飞船（用户截图 2026-11-08）。
                // 先把 `PlayerSprite` 提到根下（保持世界位姿），再按名字裁。
                // #619：`PlayerSprite` 的父节点因角色而异——
                // 常规角色直接挂在根下，`PlayerCoopShip` 挂在
                // `PlayerRotatePoint`（localPos (1.06,1.19,0)）下、
                // 子节点 localPos (-1.06,-1.19,0.5)，两者相抵归零。
                // 早先为「只保留机身」把 sprite 提到根下并写死 (0,0,0.5)，
                // 但那样会丢掉 `PlayerRotatePoint` 携带的旋转/位置补偿，
                // 用户实测 ghost 会偏到屏幕顶部（2026-11-08 图 22）。
                // 现在保持原层级不动，只裁掉不用的兄弟节点。
                Transform body = null;
                foreach (Transform candidate in go.GetComponentsInChildren<Transform>(true))
                    if (candidate.name == "PlayerSprite") { body = candidate; break; }
                for (int i = go.transform.childCount - 1; i >= 0; i--)
                {
                    Transform c = go.transform.GetChild(i);
                    if (c.name == "PlayerSprite" || c.name == "shadow" || c.name == "Shadow") continue;
                    // 机身所在的父节点要留住（飞船是 `PlayerRotatePoint`，
                    // 它携带位置/旋转补偿；删掉会让 sprite 归零到根上）。
                    if (body != null && c == body.parent) continue;
                    UnityEngine.Object.Destroy(c.gameObject);
                }

                // strip every remaining logic component; keep the tk2d visual stack
                MonoBehaviour[] comps = go.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = 0; i < comps.Length; i++)
                {
                    MonoBehaviour mb = comps[i];
                    if (mb is tk2dBaseSprite || mb is tk2dSpriteAnimator) continue;
                    UnityEngine.Object.Destroy(mb);
                }
                Collider[] cols = go.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) UnityEngine.Object.Destroy(cols[i]);
                Rigidbody[] rbs = go.GetComponentsInChildren<Rigidbody>(true);
                for (int i = 0; i < rbs.Length; i++) UnityEngine.Object.Destroy(rbs[i]);

                // #619：前面把 `PlayerSpaceshipController` 剔掉了（它不在保留名单里），
                // 而「异色」正是它在 `Start()` 里做的：
                // `sprite.renderer.material.SetTexture("_PaletteTex", PaletteTex)`
                // （`decompiled/PlayerSpaceshipController.cs:33-36`）。
                // 组件既然被删，这里就把同一个操作直接做掉。
                if (shipForm)
                {
                    PlayerSpaceshipController ship = prefab.GetComponent<PlayerSpaceshipController>();
                    // 必须落在**机身**上。`GetComponentInChildren` 返回的是第一个，
                    // 而 `PlayerCoopShip` 的层级里 `CollectedCoin` 排在 `PlayerSprite` 前面，
                    // 且 `Destroy` 要到帧末才生效——上面裁剪掉的金币此刻还在，
                    // 于是调色板/离地高度/Z 深度全部写到那枚即将消失的金币上，
                    // 机身仍是未经过调色板映射的红色遮罩（`atlas0_pmap` 整片红），
                    // 画面上就是用户截图里那颗红球（2026-11-08）。
                    tk2dSprite shipSprite = body != null ? body.GetComponent<tk2dSprite>() : null;
                    if (shipSprite == null) shipSprite = go.GetComponentInChildren<tk2dSprite>(true);
                    LogBoth("SHIP-PATCH obj=" + (shipSprite != null ? shipSprite.gameObject.name : "-")
                        + " body=" + (body != null ? body.name : "-")
                        + " id=" + (shipSprite != null ? shipSprite.spriteId : -1)
                        + " mat=" + (shipSprite != null && shipSprite.renderer != null && shipSprite.renderer.sharedMaterial != null
                            ? shipSprite.renderer.sharedMaterial.name : "-"));
                    if (shipSprite != null && shipSprite.renderer != null)
                    {
                        // `PlayerController.Start()` 对**所有**玩家（含飞船）无条件做这两步
                        // （`decompiled/PlayerController.cs:1387-1388`）：
                        //   sprite.usesOverrideMaterial = true;
                        //   renderer.material.SetFloat("_Perpendicular", ...GetFloat(...));
                        // 组件被剔掉后 Start() 不会跑，这里补上——顺序也照原版：
                        // 先开 override，再写材质属性。`renderer.material` 第一次访问
                        // 才会创建实例；如果先调 `IsPerpendicular` 的 setter（它会 ForceBuild
                        // → UpdateMaterial），走到的还是共享材质那条分支。
                        shipSprite.usesOverrideMaterial = true;
                        Material shipMat = shipSprite.renderer.material;
                        if (shipMat.HasProperty("_Perpendicular"))
                            shipMat.SetFloat("_Perpendicular", shipMat.GetFloat("_Perpendicular"));
                        // 调色板：**统一用材质自带的 `atlas0_palette`**（蓝色系）。
                        // 用户 2026-11-08 决定：所有 ghost 小飞机都保持蓝色，
                        // 靠**机体周围的描边颜色**区分队友（与普通角色 ghost 同一机制，
                        // 见 `EnsureRemoteOutline` / `OutlineColorForSlot`）。
                        // 之前试过改用 `PlayerCoopShip.PaletteTex`（`atlas0_coop_palette`，
                        // 粉紫系），确实能跟本地那架区分开，但游戏里只有固定几张调色板、
                        // 没有按 P1–P4 分的版本，做不到「颜色与左上角玩家色一一对应」；
                        // 描边方案不需要新生成纹理，且与角色 ghost 的表现一致。
                        Texture shipPal = shipMat.HasProperty("_PaletteTex")
                            ? shipMat.GetTexture("_PaletteTex") : null;
                        if (shipPal == null && ship != null) shipPal = ship.PaletteTex;
                        if (shipPal != null) shipPalettes[p.assignedSlot] = shipPal;
                        // #619：shader 也必须存住并每帧拉回。
                        // `PlayerController` 的 `Start()` 里有
                        //   if (... && !(this is PlayerSpaceshipController))
                        //       sprite.renderer.material.shader = ShaderCache.Acquire(LocalShaderName);
                        // （`decompiled/PlayerController.cs:1408-1411`）
                        // ——飞船本该被这条豁免，但 ghost 上没有 `PlayerSpaceshipController`
                        // 组件，于是被当成普通玩家换成了 `Brave/PlayerShader`。
                        // 那个 shader **没有 `_PaletteTex` 属性**，索引图就被当普通贴图显示，
                        // 画出来正是用户看到的那颗红球。
                        // w56 读数直接拍到这次替换：第一帧 shader=PlayerPalettized、hasPalProp=1，
                        // 之后 shader=PlayerShader、hasPalProp=0、wrote=0。
                        if (shipMat.shader != null) shipShaders[p.assignedSlot] = shipMat.shader;
                        LogBoth("SHIP-PAL fromMat="
                            + (shipMat.HasProperty("_PaletteTex") && shipMat.GetTexture("_PaletteTex") != null
                                ? shipMat.GetTexture("_PaletteTex").name : "-")
                            + " fromPrefab=" + (ship != null && ship.PaletteTex != null ? ship.PaletteTex.name : "-")
                            + " stored=" + (shipPal != null ? shipPal.name : "-")
                            + " prop=" + (shipMat.HasProperty("_PaletteTex") ? 1 : 0)
                            + " shader=" + (shipMat.shader != null ? shipMat.shader.name : "-"));
                        // `PlayerSpaceshipController.Start()` 还会把 sprite 抬到离地 3，
                        // 再按高度重算 z 深度（`decompiled/PlayerSpaceshipController.cs:38-41`）:
                        //   ToggleHandRenderers(false); IsPerpendicular = false;
                        //   HeightOffGround = 3f; UpdateZDepth();
                        // 那个组件被剔掉了、`Start()` 不会跑，于是 ghost 停在默认 ZDepth 上，
                        // 被飞船舰体/背景挡住——用户截图里就是「本地那架不见了」(2026-11-08)。
                        shipSprite.IsPerpendicular = false;
                        shipSprite.HeightOffGround = 3f;
                        shipSprite.UpdateZDepth();
                    }
                }

                // native look: no tint, the ghost renders with the character's
                // original colors (slot colors kept in GhostColors for future use)

                Vector3 pos = p.lastPos;
                pos.z -= 0.5f;
                go.transform.position = pos;
                LogBoth("Ghost spawned as '" + path + "' for slot " + p.assignedSlot);

                // one-shot visual tree dump: where are the body sprite/animator?
                StringBuilder sb = new StringBuilder("Ghost tree [" + path + "]: ");
                tk2dBaseSprite[] spr = go.GetComponentsInChildren<tk2dBaseSprite>(true);
                for (int i = 0; i < spr.Length; i++)
                {
                    sb.Append("S:").Append(spr[i].gameObject.name);
                    tk2dSpriteCollectionData col = spr[i].Collection;
                    sb.Append("(").Append(col != null ? col.name : "?").Append(") ");
                }
                tk2dSpriteAnimator[] ans = go.GetComponentsInChildren<tk2dSpriteAnimator>(true);
                for (int i = 0; i < ans.Length; i++)
                {
                    sb.Append("A:").Append(ans[i].gameObject.name);
                    sb.Append("(clips=").Append(ans[i].Library != null && ans[i].Library.clips != null
                        ? ans[i].Library.clips.Length : 0).Append(") ");
                }
                LogBoth(sb.ToString());
                return go;
            }
            catch (Exception e)
            {
                LogBoth("Ghost make failed: " + e.Message);
                return null;
            }
        }

        private GameObject MakeFallbackGhost(Peer p)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.PrimaryPlayer == null) return null;
            tk2dBaseSprite src;
            try { src = gm.PrimaryPlayer.sprite; } catch { src = null; }
            if (src == null || src.Collection == null) return null;

            GameObject go = new GameObject("EtgmGhost_slot" + p.assignedSlot);
            go.AddComponent<MeshRenderer>();
            go.AddComponent<MeshFilter>();
            tk2dSprite sp = go.AddComponent<tk2dSprite>();
            sp.Collection = src.Collection;
            sp.spriteId = src.spriteId;
            sp.scale = src.scale;
            // 与描边同一个来源：按槽位取色（槽位 0 以前被夹到槽位 1 的颜色，和 P2 撞色）。
            Color ghostColor = SlotColor(p.assignedSlot);
            sp.color = new Color(ghostColor.r, ghostColor.g, ghostColor.b, 0.80f);
            sp.Build();

            Vector3 pos = p.lastPos;
            pos.z -= 0.5f;
            go.transform.position = pos;
            return go;
        }

        // Custom walking bodies need a common clip order: e.g. index 4 is Convict idle but Pilot death.
        // Only an index goes over C384; names and artwork are resolved from this process's own libraries.
        private tk2dSpriteAnimation pilotPoseLibrary;
        private tk2dSpriteAnimation PilotPoseLibrary
        {
            get
            {
                if (pilotPoseLibrary == null)
                {
                    GameObject prefab = CompatShadowCharacter.ResolvePrefab((int)PlayableCharacters.Pilot);
                    tk2dSpriteAnimator body = prefab != null ? PrefabBodyAnimator(prefab) : null;
                    if (body != null) pilotPoseLibrary = body.Library;
                }
                return pilotPoseLibrary;
            }
        }

        private void DriveGhostAnimation(Peer p, int key, GameObject go)
        {
            try
            {
                // one-shot structural comparison: local player vs ghost visual
                // mount points (sprite local offsets drive turn-around jitter)
                if (!loggedPlayerStructure)
                {
                    loggedPlayerStructure = true;
                    try
                    {
                        GameManager gm = GameManager.Instance;
                        tk2dBaseSprite ls = gm.PrimaryPlayer.sprite;
                        tk2dSpriteAnimator la = gm.PrimaryPlayer.spriteAnimator;
                        if (ls != null)
                        {
                            LogBoth("LOCAL sprite: obj='" + ls.gameObject.name + "' parent='" +
                                    (ls.transform.parent != null ? ls.transform.parent.name : "<root>") +
                                    "' localPos=" + ls.transform.localPosition.ToString("F3") +
                                    " scale=" + ls.transform.localScale.ToString("F3"));
                        }
                        if (la != null)
                        {
                            LogBoth("LOCAL animator: obj='" + la.gameObject.name + "' parent='" +
                                    (la.transform.parent != null ? la.transform.parent.name : "<root>") + "'");
                        }
                        tk2dBaseSprite gs = go.GetComponentInChildren<tk2dBaseSprite>(true);
                        if (gs != null)
                        {
                            LogBoth("GHOST  sprite: obj='" + gs.gameObject.name + "' parent='" +
                                    (gs.transform.parent != null ? gs.transform.parent.name : "<root>") +
                                    "' localPos=" + gs.transform.localPosition.ToString("F3") +
                                    " scale=" + gs.transform.localScale.ToString("F3"));
                        }
                    }
                    catch (Exception e2) { LogBoth("structure log failed: " + e2.Message); }
                }

                // prefab visual tree: CollectedCoin(props) / PlayerSprite (BODY)
                // / hands. The body animator is the child named "PlayerSprite";
                // fall back to the animator with the most clips.
                // Resolved once per ghost (the cache also keeps the presentation tick free of this
                // search): scanning the children every frame allocated an array per frame.
                GhostBody ghostBody = GhostBodyFor(key, go);
                tk2dSpriteAnimator anim = ghostBody.animator;
                if (anim == null || anim.Library == null || anim.Library.clips == null) return;
                ApplyRemoteCostume(p, anim);

                // #619：飞船形态不能按索引映射 clip。主机发的是**常规角色**的 clip 索引，
                // 而 `PlayerCoopShip` 的库是另一套（shared_auto_002 的
                // `8280630779479504734`，32 个 clip：`idle_e`/`fire_e`/`dodgeroll_*`）——
                // 索引指过去是无关帧，画面上就是那颗红球（用户截图 2026-11-08）。
                // 飞船只需要姿态与朝向，动画按自己库的 `idle_e` 循环即可。
                if (ghostShips.Contains(key))
                {
                    // #619：原先写死播 `idle_e`，所以客机上队友的小飞机**永远不开火**。
                    // 原版的开火表现就是 `fire_<octant>` 这组 clip，由
                    // `PlayerSpaceshipController.GetBaseAnimationName()`
                    // （`decompiled/PlayerSpaceshipController.cs:164-195`）按
                    // `m_isFiring` 在 `idle_<octant>` / `fire_<octant>` 之间切换。
                    // ghost 没有这个组件，但**两端的飞船库是同一个**
                    // （`Pilot_Ship_Animation`，shared_auto_002 的 8280630779479504734），
                    // 所以主机发来的 clip 索引在客机这边指的是同一条 clip——
                    // 直接按索引播放即可，不需要额外的开火位。
                    // （先用 `FlagFireCaptured` 试过：飞船走的是
                    // `bulletBank.CreateProjectileFromBank`，不经武器 muzzle pool，
                    // 那个位在飞船形态下不会置起。）
                    tk2dSpriteAnimationClip[] shipClips = anim.Library != null ? anim.Library.clips : null;
                    tk2dSpriteAnimationClip want = null;
                    if (shipClips != null && p.presClip < shipClips.Length) want = shipClips[p.presClip];
                    if (want == null && shipClips != null && shipClips.Length > 0)
                    {
                        want = anim.GetClipByName("idle_e");
                        if (want == null) want = shipClips[0];
                    }
                    if (want != null && anim.CurrentClip != want) anim.Play(want);
                    bool firing = want != null && want.name != null && want.name.StartsWith("fire");
                    tk2dBaseSprite shipSpr = ghostBody.animatorSprite;
                    if (shipSpr != null)
                    {
                        ApplyRemoteOverrideColor(p, shipSpr);
                        // #619：`_PaletteTex` 必须在**每帧**重写。
                        // w51 持续读数（同一材质实例 matId=-119188 不变）显示：
                        //   第一次采样 pal=atlas0_palette
                        //   之后每次都是 pal=-
                        // 即写进去的调色板在建好后被换掉了。原因是 tk2d 的
                        // `ForceUpdateMaterial()`（`decompiled/tk2dBaseSprite.cs:509-515`）
                        // 会把 `renderer.material` 重新赋成 collection 的共享材质。
                        //
                        // 2026-11-08 更正（独立核验指出，已复核）：这份共享材质**并不是**
                        // 「只有 mainTexture、没有 _PaletteTex」。`tools/inspect_pilot_ship_palette.py`
                        // 的 `m_TexEnvs` 直读证明它本来就绑着 `atlas0_palette`（16×16 默认调色板）。
                        // 丢的是 `PlayerSpaceshipController.Start()` 写进去的 **coop 调色板**；
                        // 与此同时 shader 被换成不认 `_PaletteTex` 的那份
                        // （`Brave/PlayerPalettized` → `Brave/PlayerShader`，`hasPalProp=1 → 0`，
                        //  SHIP-POKE 实读）。所以画面上那颗红球的直接原因是 **shader 被换**，
                        // 不是「贴图槽不存在」。
                        // `needMaterialInstance == 0` 只说明不必按 spriteDefinition 逐条建实例，
                        // 推不出「只有 mainTexture」。
                        //
                        // 而 `atlas0_pmap` 是**索引图**（G/B 恒 0、A 只有 0/255），
                        // shader 不认调色板时就只剩索引本身的红色。
                        // 写 `sharedMaterial`，不是 `renderer.material`。
                        // `renderer.material` 在 sharedMaterial 是共享资源时会**复制**一份实例，
                        // 而 tk2d 的 `tk2dSprite.UpdateMaterial()`（`decompiled/tk2dSprite.cs:305-318`）
                        // 在 `OVERRIDE_MATERIAL_SIMPLE` 下操作的正是 `renderer.sharedMaterial`：
                        // 它比较 `sharedMaterial != materialInst` 后直接写 `sharedMaterial.mainTexture`。
                        // 换句话说 tk2d 承认的持久载体是 sharedMaterial；
                        // 写实例的那一份会在它下一次处理时被绕开（w52 实测：写了仍读到 null）。
                        Material sm = shipSpr.renderer != null ? shipSpr.renderer.sharedMaterial : null;
                        Texture shipPal;
                        shipPalettes.TryGetValue(p.assignedSlot, out shipPal);
                        Shader shipShader;
                        shipShaders.TryGetValue(p.assignedSlot, out shipShader);
                        bool wrote = false;
                        if (sm != null && shipShader != null && sm.shader != shipShader)
                            sm.shader = shipShader;
                        if (sm != null && sm.HasProperty("_PaletteTex") && shipPal != null)
                        {
                            sm.SetTexture("_PaletteTex", shipPal);
                            wrote = true;
                        }
                        // 读完立刻读回，确认 SetTexture 有没有真的落在这份材质上。
                        if (Time.unscaledTime - ghostPokeLogAt >= 5f)
                        {
                            ghostPokeLogAt = Time.unscaledTime;
                            LogBoth("SHIP-POKE pal=" + (shipPal != null ? shipPal.name : "-")
                                + " wrote=" + (wrote ? 1 : 0)
                                + " readback=" + (sm != null && sm.HasProperty("_PaletteTex") && sm.GetTexture("_PaletteTex") != null
                                    ? sm.GetTexture("_PaletteTex").name : "-")
                                + " smId=" + (sm != null ? sm.GetInstanceID() : 0)
                                + " shader=" + (sm != null && sm.shader != null ? sm.shader.name : "-")
                                + " hasPalProp=" + (sm != null && sm.HasProperty("_PaletteTex") ? 1 : 0)
                                + " hasMainProp=" + (sm != null && sm.HasProperty("_MainTex") ? 1 : 0)
                                + " sharedIsSame=" + (sm != null && shipSpr.renderer != null && shipSpr.renderer.sharedMaterial == sm ? 1 : 0));
                        }
                        shipSpr.FlipX = p.presFlip;
                        bool rolling = want != null && want.name != null && want.name.StartsWith("dodgeroll", StringComparison.Ordinal);
                        ApplyGhostShipRotation(p, shipSpr, rolling);
                    }
                    if (Time.unscaledTime - ghostShipLogAt >= 5f)
                    {
                        ghostShipLogAt = Time.unscaledTime;
                        tk2dBaseSprite s2 = shipSpr;
                        // 读 `renderer.material`（实际渲染用的那份），不是 `sharedMaterial`：
                        // 重写调色板写的就是前者，读数必须看同一个对象。
                        Material m2 = s2 != null && s2.renderer != null ? s2.renderer.sharedMaterial : null;
                        LogBoth("SHIP-ANIM firing=" + (firing ? 1 : 0)
                            + " lib=" + (anim.Library != null ? anim.Library.name : "-")
                            + " clip=" + (anim.CurrentClip != null ? anim.CurrentClip.name : "-")
                            + " frame=" + anim.CurrentFrame
                            + " id=" + (s2 != null ? s2.spriteId : -1)
                            + " obj=" + (s2 != null ? s2.gameObject.name : "-")
                            + " mat=" + (m2 != null ? m2.name : "-")
                            + " matId=" + (m2 != null ? m2.GetInstanceID() : 0)
                            + " pal=" + (m2 != null && m2.HasProperty("_PaletteTex") && m2.GetTexture("_PaletteTex") != null
                                ? m2.GetTexture("_PaletteTex").name : "-")
                            + " main=" + (m2 != null && m2.HasProperty("_MainTex") && m2.GetTexture("_MainTex") != null
                                ? m2.GetTexture("_MainTex").name : "-")
                            + " vis=" + (s2 != null && s2.renderer != null && s2.renderer.isVisible ? 1 : 0));
                    }
                    return;
                }

                // replay the exact clip AND phase the remote player is on (same
                // character asset => identical clip ordering), plus facing flip.
                // Restart on clip changes; nudge drift over 3 frames at most once per peer per cooldown.
                // 2026-10-27：读 pres*（播放缓冲在渲染时刻取出的那一条），与身体位置同一时刻。
                tk2dSpriteAnimationClip[] clips = anim.Library.clips;
                tk2dSpriteAnimationClip poseClip = p.presClip < clips.Length ? clips[p.presClip] : null;
                bool localFallback = false;
                if ((p.presClipFlags & FlagPilotPose) != 0)
                {
                    tk2dSpriteAnimation common = PilotPoseLibrary;
                    tk2dSpriteAnimationClip named = p.presClip != byte.MaxValue && common != null && p.presClip < common.clips.Length
                        ? common.clips[p.presClip] : null;
                    poseClip = named != null && common != anim.Library ? anim.GetClipByName(named.name) : named;
                    localFallback = poseClip == null;
                }
                else if (CompatShadowCharacter.IsCustomIdentity(p.charIdentity)
                    && p.remoteOverrideAnimKind == OverrideAnimNone)
                {
                    // An older native pose can outlive its announced body in the playout history.
                    // Its private library index says nothing about the new custom body's action.
                    localFallback = true;
                }
                if (localFallback) poseClip = anim.GetClipByName("idle") ?? anim.DefaultClip;
                bool clipChanged = poseClip != null && anim.CurrentClip != poseClip;
                // 用户 2026-09-23 现场（"自从开始 3 非主机不同延迟测试，角色就一直闪烁"）：
                // 旧代码把"相位漂移 > 2 帧"和"换 clip"一样处理 —— 都 `anim.Play(clip, startTime)`，
                // 而 `Play` 会**重启整条 clip**。带抖动（12/30/62ms）时收到的 `clipFrame` 来回摆，
                // 每一摆就重启一次 ⇒ 播放头反复跳 = 肉眼看到的"角色闪烁"（等延迟时漂移稳定，所以不闪）。
                // 现在：换 clip 才 `Play`（必须重启）；同一条 clip 内的相位漂移只**挪播放头**
                // （原生 `SetFrame(frame, triggerEvent:false)`），并且**限流**（0.2s 最多一次），
                // 抖动再快也不会把动画打成频闪。
                int frameDrift = (!localFallback && !clipChanged && anim.CurrentClip != null)
                    ? Mathf.Abs(anim.CurrentFrame - (int)p.presFrame) : 0;
                // 对照计数：**旧逻辑**（阈值 2 帧、`Play` 重启）会触发多少次 —— 用来量化
                // "抖动把动画打成频闪"这件事，而不是只给一句结论。
                if (frameDrift > 2) ghostFrameWouldRestart++;
                bool drifted = !clipChanged && poseClip != null && frameDrift > 3;
                if (clipChanged)
                {
                    tk2dSpriteAnimationClip c = poseClip;
                    float startTime = (!localFallback && c.fps > 0f && p.presFrame > 0)
                        ? Mathf.Min(p.presFrame / c.fps, (c.frames.Length - 0.01f) / c.fps)
                        : 0.001f; // non-zero forces the time warp even on frame 0
                    anim.Play(c, startTime, 0f);
                }
                else if (drifted && Time.unscaledTime - p.ghostFrameNudgeAt >= GhostFrameNudgeSeconds)
                {
                    tk2dSpriteAnimationClip c = poseClip;
                    // 空帧表的 clip 不能 `SetFrame`（`Clamp(x, 0, -1)` 会把 -1 递进去）。
                    if (c == null || c.frames == null || c.frames.Length == 0) return;
                    p.ghostFrameNudgeAt = Time.unscaledTime;
                    ghostFrameNudges++;
                    anim.SetFrame(Mathf.Clamp((int)p.presFrame, 0, c.frames.Length - 1), false);
                }
                tk2dBaseSprite bodySpr = ghostBody.animatorSprite;
                if (bodySpr != null)
                {
                    // R10.3 (protocol 46): 射手身上那份覆盖色（燃烧等效果的颜色）落到同一具身体的材质上——
                    // 原生写的就是这个属性（GameActor.RegisterOverrideColor → renderer.material.SetColor），
                    // 双方都不带效果时它是 (1,1,1,0)，所以两端在**任何状态**下读到的都是同一个值。
                    ApplyRemoteOverrideColor(p, bodySpr);
                    // replicate the game's turn-around anchor compensation: the
                    // remote sprite localPos.x rides along with the flip
                    Vector3 lp = bodySpr.transform.localPosition;
                    lp.x = p.presSprX;
                    bodySpr.transform.localPosition = lp;
                    bodySpr.FlipX = p.presFlip;
                }
            }
            catch (Exception) { }
        }

        private static readonly int RemoteOverrideColorId = Shader.PropertyToID("_OverrideColor");
        private static readonly int RemoteFlatColorId = Shader.PropertyToID("_FlatColor");
        private static readonly int RemoteSpecialFlagsId = Shader.PropertyToID("_SpecialFlags");
        private long remoteOverrideColorApplied, remoteOverrideColorMissing, remoteOverrideColorChanges;
        private long remoteFlatColorApplied, remoteFlatColorMissing, remoteFlatColorChanges;
        // #619：飞船形态的持续读数（每 5 秒一次），用来回答「播的是哪一帧、
        // 材质上实际挂着哪张调色板、这具 sprite 到底可不可见」。
        private float ghostShipLogAt = -99f;
        private float ghostPokeLogAt = -99f;
        // 幽灵动画相位纠正的**限流**与计数（见 `DriveGhostAnimation`）：抖动下"漂移就重启 clip"
        // 会把动画打成频闪，改成"只挪播放头 + 每个幽灵 0.2s 最多一次"。计数写进 `pres=` 诊断行，用来证明
        // 修复前后纠正次数的量级变化。
        private const float GhostFrameNudgeSeconds = 0.2f;
        private long ghostFrameNudges, ghostFrameWouldRestart;

        // R10.3 (protocol 46): put the two colours the shooter's own body is carrying onto the body this
        // process draws for it.  The native player body has `usesOverrideMaterial` set before those
        // writes (GameActor.OnOverrideColorsChanged / PlayerController.ChangeFlatColorOverride both do
        // it), so the same flag is set here: without it tk2d re-assigns the collection's shared material
        // on the next sprite change and the colour is silently lost.
        private void ApplyRemoteOverrideColor(Peer p, tk2dBaseSprite body)
        {
            if (body == null || body.renderer == null) return;
            try
            {
                body.usesOverrideMaterial = true;
                Material material = body.renderer.material;
                RemotePresentation presentation = PresentationFor(p.assignedSlot);
                CoopLife life;
                bool downed = coopLives.TryGetValue(p.assignedSlot, out life) && life.downed;
                if (presentation.ghostMaterial != null && (!downed || presentation.ghostMaterial != material))
                    RestoreRemoteGhostFormMaterial(presentation);
                if (downed && presentation.ghostMaterial == null && material != null
                    && material.HasProperty(RemoteSpecialFlagsId))
                {
                    Vector4 flags = material.GetVector(RemoteSpecialFlagsId);
                    presentation.ghostMaterial = material;
                    presentation.ghostShaderFlag = flags.x;
                    flags.x = 1f;
                    material.SetVector(RemoteSpecialFlagsId, flags);
                }
                if (material == null || !material.HasProperty(RemoteOverrideColorId))
                {
                    remoteOverrideColorMissing++;
                }
                else
                {
                    bool hurtFlashing = !downed && Time.unscaledTime < presentation.hurtFlashUntil;
                    Color want = downed ? Color.clear
                        : hurtFlashing ? new Color(1f, 1f, 1f, 0.85f)
                        : p.hasRemoteOverrideColor ? p.remoteOverrideColor : new Color(1f, 1f, 1f, 0f);
                    if (material.GetColor(RemoteOverrideColorId) != want) material.SetColor(RemoteOverrideColorId, want);
                    remoteOverrideColorApplied++;
                    p.remoteOverrideColorShown = true;
                    if (p.remoteOverrideColorShownValue != want)
                    {
                        p.remoteOverrideColorShownValue = want;
                        remoteOverrideColorChanges++;
                    }
                }
                if (material == null || !material.HasProperty(RemoteFlatColorId))
                {
                    remoteFlatColorMissing++;
                    return;
                }
                Color wantFlat = downed ? GhostFormColor
                    : p.hasRemoteFlatColor ? p.remoteFlatColor : new Color(0f, 0f, 0f, 0f);
                if (material.GetColor(RemoteFlatColorId) != wantFlat) material.SetColor(RemoteFlatColorId, wantFlat);
                remoteFlatColorApplied++;
                p.remoteFlatColorShown = true;
                if (p.remoteFlatColorShownValue != wantFlat)
                {
                    p.remoteFlatColorShownValue = wantFlat;
                    remoteFlatColorChanges++;
                }
            }
            catch (Exception) { remoteOverrideColorMissing++; }
        }

        private static void RestoreRemoteGhostFormMaterial(RemotePresentation presentation)
        {
            Vector4 flags = presentation.ghostMaterial.GetVector(RemoteSpecialFlagsId);
            flags.x = presentation.ghostShaderFlag;
            presentation.ghostMaterial.SetVector(RemoteSpecialFlagsId, flags);
            presentation.ghostMaterial = null;
        }

        // R8.6 "非默认皮肤": swap the ghost's animation library to the character's alternate costume
        // when the shooter says it is wearing it, and back when it is not.  The library comes from
        // this process's own prefab, so the atlas is the one this build ships; a character with no
        // alternate costume is counted instead of silently drawn in the wrong one.
        private static tk2dSpriteAnimator PrefabBodyAnimator(GameObject prefab)
        {
            tk2dSpriteAnimator[] animators = prefab.GetComponentsInChildren<tk2dSpriteAnimator>(true);
            for (int i = 0; i < animators.Length; i++)
                if (animators[i].gameObject.name == "PlayerSprite") return animators[i];
            int best = 0;
            tk2dSpriteAnimator bestAnimator = null;
            for (int i = 0; i < animators.Length; i++)
            {
                int n = (animators[i].Library != null && animators[i].Library.clips != null)
                    ? animators[i].Library.clips.Length : 0;
                if (n > best) { best = n; bestAnimator = animators[i]; }
            }
            return bestAnimator;
        }

        private void ApplyRemoteCostume(Peer p, tk2dSpriteAnimator anim)
        {
            GhostCostume costume;
            if (!ghostCostumes.TryGetValue(p.assignedSlot, out costume)) return;
            bool alternate = (p.presClipFlags & FlagPilotPose) != 0
                ? (p.presClipFlags & FlagAltCostume) != 0 : p.remoteAltCostume;
            byte overrideKind = p.remoteOverrideAnimKind;
            tk2dSpriteAnimation overrideLib = ResolveOverrideAnimationLibrary(overrideKind);
            if (overrideKind != OverrideAnimNone && overrideLib == null)
            {
                costumeMissing++;
                return;
            }
            tk2dSpriteAnimation target = overrideLib != null
                ? overrideLib
                : (alternate ? costume.altLibrary : costume.baseLibrary);
            if (overrideLib == null && alternate && costume.altLibrary == null)
            {
                costumeMissing++;
                return;
            }
            if (costume.overrideApplied == overrideKind
                && (overrideLib != null || costume.altApplied == alternate)
                && anim.Library == target)
                return;
            if (target == null || anim.Library == target)
            {
                costume.overrideApplied = overrideKind;
                costume.altApplied = alternate;
                return;
            }
            try
            {
                anim.Library = target;
                anim.StopAndResetFrame();
                if (anim.CurrentClip != null) anim.Play(anim.CurrentClip.name);
                costume.overrideApplied = overrideKind;
                costume.altApplied = alternate;
                costumeSwaps++;
                // The clip index in the pose belongs to the shooter's current library, so the clip
                // is re-resolved from the swapped-in library on the next drive (the current clip
                // is a different object now, which is what forces the resync).
            }
            catch (Exception e)
            {
                costumeMissing++;
                LogBoth("costume swap for slot " + p.assignedSlot + " failed: " + e.Message);
            }
        }

        private void ClearGhosts()
        {
            DrawSmoothing.ClearAll();
            ClearShadowPlayers();
            ClearGhostShots();
            foreach (KeyValuePair<int, GameObject> kv in ghosts)
            {
                // The outline is released while the body it belongs to still exists.
                ReleasePresentation(PeerSlotForKey(kv.Key));
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            }
            ghosts.Clear();
            ghostIdentity.Clear();
            ghostShips.Clear();
            if (shipPalettes.Count > 0)
                LogBoth("SHIP-CLEAR slots=" + shipPalettes.Count + " pastScene=" + (pastSceneActive ? 1 : 0));
            shipPalettes.Clear();
            shipShaders.Clear();
            ghostBodies.Clear();
            ghostCostumes.Clear();
            DisposeAllRemoteGunVisuals("ghosts cleared");
            ReleaseMinimapMarkers();
            ClearGhostMinimapIcons();
            ClearGhostCorpses();
            if (remotePresentations.Count > 0)
            {
                foreach (int slot in new List<int>(remotePresentations.Keys))
                    ReleasePresentation(slot);
            }
            remotePresentations.Clear();
            lastFlashDamage.Clear();
            peerFloorMismatchSince.Clear();
            metalSkinOriginalShader.Clear();
            metalSkinLast.Clear();
            // #643：围巾的表现副本与逐槽位 seq 记忆随身体一起退役。
            ReleaseAllScarfMesh();
            ClearPlayerCheeseGhosts();
            ClearPlayerCardboardGhosts();
        }

        private void EnforceWindowArrangement()
        {
            if (!wantWindow) return;
            float t = Time.realtimeSinceStartup;
            if (t > WindowForceSeconds && (!wantWindowPosition || windowPlacedLogged)) return;

            try
            {
                if (Screen.fullScreen || Screen.width != winW || Screen.height != winH)
                {
                    Screen.SetResolution(winW, winH, false);
                }
                if (wantWindowPosition && (Time.frameCount & 15) == 0)
                {
                    IntPtr hwnd = FindOwnWindowHandle();
                    if (hwnd != IntPtr.Zero)
                    {
                        // HWND_BOTTOM + SWP_NOACTIVATE: move the window without
                        // activating it and keep it at the bottom of the Z
                        // order.  The previous HWND_TOP placement made every
                        // test instance jump in front of the user's fullscreen
                        // applications; a test window must never cover them.
                        uint flags = SWP_NOSIZE | SWP_NOACTIVATE;
                        if (!IsWindowVisible(hwnd)) flags |= SWP_SHOWWINDOW;
                        SetWindowPos(hwnd, HWND_BOTTOM, winX, winY, 0, 0, flags);
                        if (!windowPlacedLogged)
                        {
                            windowPlacedLogged = true;
                            LogBoth("window placed at " + winX + "," + winY + " size " + winW + "x" + winH
                                + " (kept behind other windows)");
                        }
                    }
                    else if (!windowPlaceFailLogged)
                    {
                        windowPlaceFailLogged = true;
                        Log.LogWarning("window arrangement: no top-level window found for this process");
                    }
                }
            }
            catch (Exception) { }
        }

        // Whole-array reflection and source contract. See ModProtocolIngress for dispatch.
        private static bool IsCompletePacket(byte[] data)
        {
            if (data == null || data.Length < 8 || BitConverter.ToUInt32(data, 0) != Magic) return false;
            switch (data[4])
            {
                case StateFrameCoalesceWire.Message: return StateFrameCoalesceWire.IsValidPacket(data, 0, data.Length);
                case CoopSignalWire.Message: return CoopSignalWire.ValidPayload(data);
                case ProjectileDestroyAudioWire.Message: return ProjectileDestroyAudioWire.Valid(data, ProtocolRevision);
                case NpcOxSourceWire.Message:
                    return NpcOxSourceWire.IsValid(data, ProtocolRevision);
                case MsgSuperhotReport:
                case MsgSuperhotState:
                    return IsCompleteSuperhotPacket(data, 0, data.Length, data[4]);
                case MsgHuntProgress:
                case MsgHuntProgressAck:
                    return HuntProgressPacketValid(data);
                case MsgEnemyKillProgress:
                case MsgEnemyKillProgressAck:
                    return EnemyKillProgressPacketValid(data);
                case MsgBossFlagProgress:
                case MsgBossFlagProgressAck:
                    return BossFlagProgressPacketValid(data);
                case MsgEnemySnap:
                    return EnemySnapWire.IsCompletePacket(data, ProtocolRevision);
                case MsgEnemyRemove:
                    // Exact length: a legacy 2B-per-entry reply must be
                    // rejected outright instead of being half-decoded.
                    return CompanionAdmission.IsRemovalPacket(data);
                case MsgEnemyRequest:
                    return data.Length >= 8 + 2 * data[6];
                case MsgEnemyDeath:
                    // Revision 65（W-1）：判长真源迁到 `DeathStreamWire` —— `8 + 14×count + 4`
                    // （包尾 streamSeq），仍**精确**匹配：截断的描述符绝不会被半解码成方向、
                    // 原因、变体或颜色；升版后旧的 `8 + 14×count` 形状一律拒收（方向安全）。
                    return DeathStreamWire.IsDeathPacket(data);
                case DeathStreamWire.MsgDeathAck:
                    // W-1：客户端回报的本层 terminal 水位（12 字节定长，带 revision 校验）。
                    return DeathStreamWire.IsAck(data, ProtocolRevision);
                case MsgEnemySpawn:
                    return IsCompleteEnemySpawn(data, 0, data.Length);
                case ProjectileDescriptorWire.MsgEnemyTerminalDefinition:
                    // R5: the descriptor carries its own revision and an exact
                    // length, so a truncated or foreign descriptor can never be
                    // half-decoded into the terminal slot.
                    return ProjectileDescriptorWire.ValidateShape(data, ProtocolRevision);
                case ProjectileDescriptorCatalog.MsgTemplateCatalogRequest:
                    {
                        ushort floor;
                        uint fingerprint;
                        ProjectileDescriptorCatalog.CatalogError error;
                        return ProjectileDescriptorCatalog.ValidateCatalogRequest(data, ProtocolRevision,
                            out floor, out fingerprint, out error);
                    }
                case ProjectileDescriptorCatalog.MsgTemplateCatalog:
                    return ProjectileDescriptorCatalog.ValidateCatalogShape(data, 0, data.Length, ProtocolRevision);
                case MsgPlayerState:
                    // F3: exact length - the pose sequence is part of the
                    // identity of a valid state packet under protocol 17.
                    // R8.2: the footer carries the revision, so a packet from a build with a
                    // different pose layout is refused instead of being misread.
                    return data.Length == PlayerStatePacketSize && WeaponFooterValid(data)
                        && RoomFootprintWire.ValidPacket(data);
                case WireProtocol.MsgPlayerPoseBatch:
                    return ValidatePlayerPoseBatchPacket(data);
                case WireProtocol.MsgEnemyHitBatch:
                    return ValidateEnemyHitBatchPacket(data);
                case WireProtocol.MsgEnemyHitBatchAck:
                    return ValidateEnemyHitBatchAckPacket(data);
                case MsgIdentity:
                    return IsCompleteIdentityPacket(data);
                case MsgSessionStart:
                case MsgFloorSync:
                    return false;
                case MsgHeartbeat:
                // V-1②：心跳判的是 `>= PacketSize` 而不是 `==`（尾部 [24..27] 是本端累计发送数，
                // 旧格式的 24 字节心跳仍然合法）。**禁止**收紧成 `==`：那会让新旧心跳互相拒收，
                // `lastRx` 不刷新 ⇒ 广播跳过该 peer，对端被判离线。
                case MsgRoomSeal:
                case MsgEnemyHitAck:
                case MsgFloorReady:
                case MsgProjectileContact:
                case MsgProjectileContactAck:
                    return data.Length >= PacketSize;
                case MsgReject:
                    return data[6] == RejectReasonRemoved
                        ? data.Length == 40 && data[7] == ProtocolRevision && data[5] == 0
                            && ReadParticipantId(data, 24) != Guid.Empty
                        : data.Length == PacketSize;
                case MsgSlotAssign:
                    return TeamEntryWire.Valid(data, ProtocolRevision);
                case MsgRoster:
                    return data.Length == PacketSize + 16 && data[5] == 0 && data[7] == ProtocolRevision
                        && (data[6] & 1) != 0 && (data[6] & 0xF0) == 0 && data[16] <= MaxPeers
                        && ReadParticipantId(data, 24) != Guid.Empty;
                case MsgLobbyReady:
                case MsgLobbyState:
                case MsgLobbyAck:
                case MsgLobbyName:
                case MsgLobbyFoyerReady:
                case MsgLobbyGameplayBegin:
                case MsgLobbyKick:
                    return FoyerLobbyRules.ValidateShape(data, ProtocolRevision);
                case MsgVitalsReport:
                    return IsCompleteVitals0x34Packet(data.Length);
                case MsgSpiceState:
                    return data.Length == 12 && data[5] <= MaxPeers && data[6] <= 4
                        && data[7] == ProtocolRevision && BitConverter.ToUInt32(data, 8) != 0;
                case MsgCloverReport:
                    return data.Length == 12 && data[5] > 0 && data[5] <= MaxPeers && (data[6] & ~RewardPassiveHoldingMask) == 0
                        && data[7] == ProtocolRevision && BitConverter.ToUInt32(data, 8) != 0;
                case MsgVitalsSnapshot:
                    return IsCompleteVitals0x35Packet(data.Length, data[6]);
                case MsgEnemyHit:
                    if (data.Length >= 32 && (data[6] & 0xFC) == EnemyHitInstantSingle)
                        return data.Length == 36 && IsFinite(BitConverter.ToSingle(data, 32));
                    if (data.Length >= 32 && (data[6] & 0xFC) == EnemyHitBlackHoleNova)
                        return data.Length == 32;
                    if (data.Length >= 32 && (data[6] & 0xFC) == EnemyHitNativeBlueGuon)
                        return data.Length == 32;
                    if (data.Length >= 32 && (data[6] & 0xFC) == EnemyHitWolf)
                        return data.Length == 32 || (data.Length == 52 && data[32] == 8
                            && data[33] == 0 && data[34] == 0 && data[35] == 0);
                    if (data.Length >= 32 && (data[6] & 0xFC) == EnemyHitNativePlayerExplosion)
                        return data.Length == 32 || (data.Length == 52 && data[32] == 1 && FreezeHitPacketValid(data));
                    if (data.Length >= 32 && (data[6] & 0xFC) == EnemyHitFreeze)
                        return FreezeHitPacketValid(data);
                    if (data.Length >= 32 && (data[6] & 0xFC) == EnemyHitDevolver)
                        return DevolverHitPacketValid(data);
                    return data.Length >= 32
                        && ((data[6] & EnemyHitNativePlayerSword) == 0 || data.Length >= 36);
                case MsgRunStats:
                    // 变化的统计记录每条 268 字节，每包最多 4 条；装备分页也走此格式。
                    return IsCompleteRunStatsPacket(data.Length, data[6], data[7]);
                case MsgProjectileSnapshot:
                    return ShotRecordLayout.IsCompleteProjectileAt(data, 0, data.Length);
                case MsgProjectileRemove:
                    return IsCompleteProjectileRemoveRange(data, 0, data.Length);
                case MsgPlayerShots:
                    return IsCompletePlayerShotPacket(data, false);
                case MsgPlayerShotEnds:
                    return IsCompletePlayerShotPacket(data, true);
                case BigShotgunWire.Message:
                    return BigShotgunWire.Valid(data, ProtocolRevision);
                case InstantSlowWire.Message:
                    return InstantSlowWire.Valid(data, ProtocolRevision);
                case CoopPastDuelWire.Message:
                    return CoopPastDuelWire.IsComplete(data, ProtocolRevision);
                case MsgPlayerMeshEnds:
                    return data.Length >= 8 && data[6] > 0 && data[6] <= 240 && data[7] == ProtocolRevision
                        && data.Length == 8 + data[6] * 4;
                case MsgPlayerMesh:
                    return IsCompletePlayerMesh(data);
                case MsgPlayerViewport:
                    return IsCompletePlayerViewport(data);
                case MsgBossState:
                    return IsCompleteBossState(data.Length, data[6], data[7]);
                case BossDialogueWire.Message:
                    return BossDialogueWire.Valid(data, ProtocolRevision);
                case BossPartsWire.MsgBossParts:
                    return BossPartsWire.Valid(data, ProtocolRevision);
                case BossChildrenWire.MsgBossChildren:
                    return BossChildrenWire.Valid(data, ProtocolRevision);
                case MsgMinigameAuthority:
                    return MinigameAuthorityWire.Valid(data, ProtocolRevision);
                case MeduziPresentationWire.StateMessage:
                    return MeduziPresentationWire.ValidState(data, ProtocolRevision);
                case MeduziPresentationWire.ProjectileMessage:
                    return MeduziPresentationWire.ValidProjectile(data, ProtocolRevision);
                case MeduziPresentationWire.AnimationMessage:
                    return MeduziPresentationWire.ValidAnimation(data, ProtocolRevision);
                case MeduziPresentationWire.EventMessage:
                    return MeduziPresentationWire.ValidEvent(data, ProtocolRevision);
                case BossDeathViewWire.MsgBossDeathView:
                    return BossDeathViewWire.Valid(data, ProtocolRevision);
                case PastSceneWire.Message:
                case PastSceneWire.MsgPastSceneControl:
                    return PastSceneWire.ValidPacket(data, ProtocolRevision);
                case BossMusicWire.Message:
                    return BossMusicWire.Valid(data, ProtocolRevision);
                case BossActorVisualWire.Message:
                    return BossActorVisualWire.Valid(data, ProtocolRevision);
                case LichCosmicWire.Message:
                    return LichCosmicWire.Valid(data, ProtocolRevision);
                case EnemyVfxWire.Message:
                    return EnemyVfxWire.Valid(data, ProtocolRevision);
                case FuselierTrapWire.Message:
                    return FuselierTrapWire.Valid(data, ProtocolRevision);
                case ReinforcementVfxWire.Message:
                    return ReinforcementVfxWire.Valid(data, ProtocolRevision);
                case EnemyChildAnimatorWire.Message:
                    return EnemyChildAnimatorWire.Valid(data, ProtocolRevision);
                case EnemyLaserWire.MsgEnemyLaser:
                    return EnemyLaserWire.Valid(data, ProtocolRevision);
                case DaggerReticleWire.Message:
                    return DaggerReticleWire.Valid(data, ProtocolRevision);
                case StatueEyeWire.Message:
                    return StatueEyeWire.Valid(data, ProtocolRevision);
                case GullOutroWire.Message:
                    return GullOutroWire.Valid(data, ProtocolRevision);
                case RoomLightingWire.Message:
                    return RoomLightingWire.Valid(data, ProtocolRevision);
                case BashelliskDeathWire.Message:
                    return BashelliskDeathWire.Valid(data, ProtocolRevision);
                case MimicBeamWire.Message:
                    return MimicBeamWire.Valid(data, ProtocolRevision);
                case DragunIntroWire.Message:
                    return DragunIntroWire.Valid(data, ProtocolRevision);
                case MineFlayerTrailWire.Message:
                    return MineFlayerTrailWire.Validate(data, ProtocolRevision);
                case CannonbalrogSmokeWire.Message:
                    return CannonbalrogSmokeWire.Validate(data, ProtocolRevision);
                case DemonWallDeathWire.Message:
                    return DemonWallDeathWire.Validate(data, ProtocolRevision);
                case HelicopterDeathWire.Message:
                    return HelicopterDeathWire.Valid(data, ProtocolRevision);
                case EnemyExplosionWire.Message:
                    return EnemyExplosionWire.Valid(data, ProtocolRevision);
                case CompatExploderVfxWire.Message:
                    return CompatExploderVfxWire.Valid(data, ProtocolRevision);
                case AuthoredAudioDeliveryWire.Message:
                case AuthoredAudioDeliveryWire.AckMessage:
                    return AuthoredAudioDeliveryWire.Validate(data, ProtocolRevision);
                case PlayerImpactAudioWire.Message:
                    return PlayerImpactAudioWire.Validate(data, ProtocolRevision);
                case ConsumablePickupVfxWire.Message:
                    return ConsumablePickupVfxWire.Valid(data, ProtocolRevision);
                case PlayerBurnBurstWire.Message:
                    return PlayerBurnBurstWire.Validate(data, ProtocolRevision);
                case PlayerItemPoofWire.Message:
                    return PlayerItemPoofWire.Validate(data, ProtocolRevision);
                case CompatAttachedVfxWire.Message:
                    return CompatAttachedVfxWire.Validate(data, ProtocolRevision);
                case CompatWorldPointVfxWire.Message:
                    return CompatWorldPointVfxWire.Validate(data, ProtocolRevision);
                case MovingHazardWire.Message:
                    return MovingHazardWire.Valid(data, ProtocolRevision);
                case PlayerDustWire.Message:
                    return PlayerDustWire.Valid(data, ProtocolRevision);
                case KickableKickAudioWire.Message:
                    return KickableKickAudioWire.Validate(data, ProtocolRevision);
                case ScarfMeshWire.Message:
                    return ScarfMeshWire.Validate(data, ProtocolRevision);
                case PlayerCheeseWire.Message:
                    return PlayerCheeseWire.Valid(data, ProtocolRevision);
                case PlayerCardboardWire.Message:
                    return PlayerCardboardWire.Valid(data, ProtocolRevision);
                case MsgPlayerCigaretteState:
                case MsgPlayerCigaretteEvent:
                    return PlayerCigaretteWire.Valid(data, ProtocolRevision);
                case MsgPlayerDownwellAfterImageState:
                case MsgPlayerDownwellAfterImageEvent:
                    return PlayerDownwellAfterImageWire.Valid(data, ProtocolRevision);
                case MsgPlayerCosmic:
                    return PlayerCosmicWire.Valid(data, ProtocolRevision);
                case MsgCompatPersistentVisual:
                    return CompatPersistentVisualWire.Valid(data, ProtocolRevision);
                case MsgPlayerBattleStandardState:
                    return PlayerBattleStandardWire.Valid(data, ProtocolRevision);
                case MsgPlayerRageFaceState:
                case MsgPlayerRageFaceEvent:
                    return PlayerRageFaceWire.Valid(data, ProtocolRevision);
                case MsgPlayerJetpackState:
                    return PlayerJetpackWire.Valid(data, ProtocolRevision);
                case MsgGunLightState:
                    return GunLightWire.Valid(data, ProtocolRevision);
                case MsgTalkingGunState:
                    return TalkingGunWire.Valid(data, ProtocolRevision);
                case MsgBlackHoleState:
                case MsgBlackHoleEnd:
                    return BlackHolePresentationWire.Valid(data, ProtocolRevision);
                case MsgInstantSingleVisual:
                    return InstantSingleVisualWire.Valid(data, ProtocolRevision);
                case MsgCompatProjectileImpactVfx:
                    return CompatProjectileImpactVfxWire.Valid(data, ProtocolRevision);
                case MeduziCorpseWire.Message:
                    return MeduziCorpseWire.Valid(data, ProtocolRevision);
                case MsgPlayerArmorDrop:
                    return PlayerArmorDropWire.Valid(data, ProtocolRevision);
                case ProjectileReflectionTransportWire.Message:
                    return ProjectileReflectionTransportWire.Validate(data);
                case TreadnaughtPresentationWire.Message:
                    return TreadnaughtPresentationWire.Valid(data, ProtocolRevision);
                case BeholsterChargeWire.Message:
                    return BeholsterChargeWire.Valid(data, ProtocolRevision);
                case BabyDragunWire.Message:
                case BabyDragunWire.MsgBabyDragunPose:
                    return BabyDragunWire.Valid(data, ProtocolRevision);
                case MsgRocketState:
                case MsgRocketEnd:
                    return IsCompleteRocketPacket(data);
                case MsgRocketAck:
                    return data.Length == PacketSize;
                case MsgRoomState:
                    return IsCompleteRoomStatePacket(data.Length, data[6], data[7]);
                case DrillRoomWire.Message:
                    return DrillRoomWire.Valid(data, ProtocolRevision);
                case MsgCoinSpawn:
                    return IsCompleteCoinPacket(data, CoinSpawnPacketSize);
                case MsgCoinClaim:
                    return IsCompleteCoinPacket(data, CoinClaimPacketSize);
                case MsgCoinGrant:
                    return IsCompleteCoinPacket(data, CoinGrantPacketSize);
                case MsgCoinRemove:
                    return IsCompleteCoinPacket(data, CoinRemovePacketSize);
                case MsgCoinGrantAck:
                    return IsCompleteCoinPacket(data, CoinGrantAckPacketSize);
                case MsgCoinLedger:
                    return IsCompleteCoinPacket(data, CoinLedgerPacketSize);
                case MsgCoinAnnounce:
                    return IsCompleteCoinPacket(data, CoinAnnouncePacketSize);
                case MsgCoinAdopt:
                    return IsCompleteCoinPacket(data, CoinAdoptPacketSize);
                case MsgCoinResult:
                    // R3 claim answer: an exact record, never a partial one.
                    return IsCompleteCoinPacket(data, CoinResultPacketSize);
                case MsgCoinBaseline:
                    return CoinBaselineWire.Validate(data);
                case PersonalCoinRules.MsgCoinPersonalCredit:
                    return PersonalCoinRules.IsValidSlice(data, 0, data.Length, ProtocolRevision);
                case MsgGoopOps:
                case MsgGoopRequest:
                case MsgGoopDefinitions:
                case MsgGoopBaselineBegin:
                case MsgGoopChunk:
                case MsgGoopBaselineEnd:
                case MsgGoopBaselineApplied:
                    // R4: one contract, in GoopWire, shared with the offline
                    // suite.  The pre-R4 case both required the key length to end
                    // the datagram and required a positive op count, which no
                    // real packet could satisfy; and the 6-byte request was cut
                    // off by the generic length floor above.
                    return GoopWire.ValidateShape(data, ProtocolRevision);
                case MsgCorpseRemove:
                    return data.Length >= 8 && data[6] <= CorpseRemovalMaxPerPacket && data[7] == ProtocolRevision
                        && data.Length == 8 + data[6] * 2;
                case MsgCorpseState:
                    return data.Length >= 8 && data[6] <= CorpseMaxRecordsPerPacket && data[7] == ProtocolRevision
                        && data.Length == 8 + data[6] * CorpseRecordSize;
                case MsgCorpseKick:
                    return data.Length >= 8 && data[6] <= 30 && data[7] == ProtocolRevision
                        && data.Length == 8 + data[6] * CorpseKickRecordSize;
                case MsgEnemyStatus:
                    return ValidEnemyStatusPacket(data);
                // #240：敌人血量镜像。形状的真源在 `EnemyHealthWire`（Unity-free）：
                // magic/type/mode/count/revision + 严格长度（截断的包绝不半解码成"某几个敌人的血量"）。
                case EnemyHealthWire.Message:
                    return EnemyHealthWire.Validate(data, ProtocolRevision);
                // #207：SnakeGuy vfx 子物体相位。形状的真源是 `EnemyChildAnimWire`（Unity-free）：
                // magic/type/count/revision/保留位 + 严格长度（截断的包绝不半解码成"某几个子相位"）。
                case EnemyChildAnimWire.Message:
                    return EnemyChildAnimWire.Validate(data, ProtocolRevision);
                // #203：独立子物体相位包。形状的真源是 `EnemySubPartsWire`（Unity-free）：
                // magic/type/保留位/count/revision + 严格长度（截断的包绝不半解码成"某几个子相位"）。
                case EnemySubPartsWire.Message:
                    return EnemySubPartsWire.Validate(data, ProtocolRevision);
                // #77：侍从一次性事件包。形状的真源是 BulletKingToadieWire（Unity-free）：
                // magic/type/保留位/count/revision + 严格长度（8 + 12*count）+ kind 白名单 + flags 子集 +
                // seq 非零 + 权杖落地的方向必须为空。截断的包绝不半解码成「权杖落在某个方向上」。
                case BulletKingToadieWire.Message:
                    return BulletKingToadieWire.Valid(data, ProtocolRevision);
                // #193：DynamiteGuy vfx/spark 子物体相位包。形状的真源是 EnemyChildPoseWire（Unity-free）：
                // magic/type/保留位/count/revision + 严格长度（截断的包绝不半解码成"某几个子相位"）。
                case EnemyChildPoseWire.Message:
                    return EnemyChildPoseWire.Validate(data, ProtocolRevision);
                // #196：CoalGuy eyes 子物体相位包。形状的真源是 EnemyChildAnimationWire（Unity-free）：
                // magic/type/保留位/count/revision + 严格长度（截断的包绝不半解码成"某几个子相位"）。
                case EnemyChildAnimationWire.Message:
                    return EnemyChildAnimationWire.Validate(data, ProtocolRevision);
                // #205：Mouser 死亡碎片簇事实包。形状真源是 EtgMultiplayerEnemyShardFx.cs 的
                // ValidateEnemyShardBurst：magic/type/保留位/count/revision + 严格长度 + 保留字 0。
                case MsgEnemyShardBurst:
                    return ValidateEnemyShardBurst(data, ProtocolRevision);
                // #1459：敌人变形一次性可靠事件（精确长度门 = 25 + guidLen + vfxLen）。
                case EnemyTransmogrifyWire.Message:
                    return EnemyTransmogrifyWire.Validate(data, ProtocolRevision);
                // #370：死亡附属物事实包。形状真源 EnemyDeathDropWire.Valid：magic/type/保留 0/count/revision
                // + 严格长度 + kind 白名单；截断包绝不半解码。
                case EnemyDeathDropWire.Message:
                    return EnemyDeathDropWire.Valid(data, ProtocolRevision);
                // #371：形态状态包。形状真源 EnemyFormWire.Valid：magic/type/保留 0/count/revision
                // + 严格长度 + adapter/flags/seq 白名单。
                case EnemyFormWire.Message:
                    return EnemyFormWire.Valid(data, ProtocolRevision);
                case StatusCrystalsWire.Message:
                    return StatusCrystalsWire.Validate(data, ProtocolRevision);
                case ChallengeRoomWire.Message:
                    return data[5] == ChallengePlaceableWire.Kind ? ChallengePlaceableWire.Valid(data, ProtocolRevision)
                        : ChallengeRoomWire.IsValid(data);
                case AdrenalineWire.Message:
                    return AdrenalineWire.Valid(data, ProtocolRevision);
                case ChallengeCircleWire.Message:
                    return ChallengeCircleWire.IsShapeValid(data, ProtocolRevision);
                case ChallengeFriendlyFireWire.Message:
                    return ChallengeFriendlyFireWire.IsComplete(data, Magic, ProtocolRevision);
                case ForgeHammerWire.Message:
                    return data.Length >= ForgeHammerWire.Size && data[37] <= ForgeHammerWire.MaxImpactProjectiles
                        && data.Length == ForgeHammerWire.Size + data[37] * 4;
                case GripMasterBanishWire.Message:
                    return data.Length == GripMasterBanishWire.Size;
                case BelloReactionWire.Message:
                    return data.Length >= BelloReactionWire.FiringSize && data.Length <= BelloReactionWire.MaxPacketSize;
                case NpcDoctorWire.Message:
                    return NpcDoctorWire.Valid(data, ProtocolRevision);
                case NpcTutorialWire.Message:
                    {
                        NpcTutorialKill value;
                        return NpcTutorialWire.TryRead(data, ProtocolRevision, out value);
                    }
                case GhostShotWire.MsgGhostShotIntent:
                case GhostShotWire.MsgGhostShotState:
                case GhostShotWire.MsgGhostShotEnd:
                    return GhostShotWire.ValidateShape(data, ProtocolRevision);
                // P5-10：两个固定形状的加法型包（状态整份 / 累计量上报），长度与版本都按常量判。
                case MsgMagnificenceState:
                    return data.Length == MagnificenceStateSize && data[7] == ProtocolRevision
                        && data[5] != 0;
                case MsgMagnificencePickup:
                    return data.Length == MagnificencePickupSize && data[7] == ProtocolRevision
                        && data[5] != 0;
                // P5-26：Jam 判定（定长 32）与整层集合（14 + 4×count）——形状校验的真源在
                // `JammedRules`（同文件、Unity-free），离线夹具断言的正是这两个函数。
                case MsgJammedAssign:
                    return JammedRules.IsAssignShape(data, ProtocolRevision);
                case MsgJammedState:
                    return JammedRules.IsStateShape(data, ProtocolRevision);
                // P5-5：LotJ 的状态包（定长 24）与触发上报（定长 16）——形状校验的真源在
                // `LordOfTheJammedRules`（同批新增的 Unity-free 类），离线夹具断言的正是它们。
                case MsgLotJState:
                    return LordOfTheJammedRules.IsStateShape(data, ProtocolRevision);
                case MsgLotJPulse:
                    return LordOfTheJammedRules.IsPulseShape(data, ProtocolRevision);
                // P5-6：两条加法型定长消息（逐槽位上报表 / 主机镜像快照）。形状校验的真源在
                // `PlayerStatsWire`（Unity-free，离线夹具断言的就是这两个函数）。
                case PlayerStatsWire.MsgPlayerStats:
                    return PlayerStatsWire.Validate(data, ProtocolRevision);
                case PlayerStatsWire.MsgPlayerStatsSnapshot:
                    return PlayerStatsWire.ValidateSnapshot(data, ProtocolRevision);
                // P5-19：宝箱传送器的三条加法型消息（上行缓存宣告 / 主机回执 / 主机权威移除）。
                // 形状校验的真源在 `ChestCarryWire`（Unity-free，离线夹具断言的正是这三个函数）。
                // 记录尺寸与设计包 §6.2 的偏差（`Chest` 不是 `PickupObject`，落点必须由主机裁决）
                // 记在 `ChestCarryWire.cs` 的文件头与 `EtgMultiplayerProtocol.cs` 的汇总注释里。
                case ChestCarryWire.MsgChestCarry:
                    return ChestCarryWire.ValidateCarry(data);
                case ChestCarryWire.MsgChestCarryAck:
                    return ChestCarryWire.ValidateCarryAck(data);
                case ChestCarryWire.MsgChestCarryRemove:
                    return ChestCarryWire.ValidateCarryRemove(data);
                // P5-19①（Revision 65）：地图点选传送的请求与裁决（形状真源在 `MapTeleportWire`）。
                case MapTeleportWire.MsgMapTeleportRequest:
                    return MapTeleportWire.IsRequest(data, ProtocolRevision);
                case MapTeleportWire.MsgMapTeleportVerdict:
                    return MapTeleportWire.IsVerdict(data, ProtocolRevision);
                // P5-12/P5-13：同伴与 Guon（run 作用域）。形状校验的真源在 `CompanionsWire`
                // （Unity-free，离线夹具断言的正是这两个函数）。
                case CompanionsWire.MsgState:
                    return CompanionsWire.IsStateShape(data, ProtocolRevision);
                case CompanionsWire.MsgEnds:
                    return CompanionsWire.IsEndsShape(data, ProtocolRevision);
                case CompanionPetWire.Message:
                    return CompanionPetWire.Valid(data, ProtocolRevision);
                // A0/A1: shared-key frames and native door frames have disjoint lengths.
                case DoorLockWire.MsgDoorLockRequest:
                    return data.Length == SharedKeyWire.Size
                        ? SharedKeyWire.IsSharedKeyPacket(data, 0, data.Length) : DoorLockWire.ValidateRequest(data);
                case DoorLockWire.MsgDoorLockState:
                    return data.Length == SharedKeyWire.Size
                        ? SharedKeyWire.IsSharedKeyPacket(data, 0, data.Length) : DoorLockWire.ValidateState(data);
                // P5-7（路线 B，从而零升版）：神龛使用请求 28 字节 / 权威状态 18 字节（兼作 ACK）。
                // 形状校验的真源在 `ShrineRules`（Unity-free，离线夹具断言的正是这两个函数）。
                case ShrineRules.MsgUse:
                    return ShrineRules.IsUseShape(data, ProtocolRevision);
                case ShrineRules.MsgState:
                    return ShrineRules.IsStateShape(data, ProtocolRevision);
                // P5-11：生命分配器的三条加法型消息（权威全量表 / 存入 / 取出）。形状校验的真源
                // 在 `EtgMultiplayerHeartStorageWire`（Unity-free，无 revision 参数——它按 `[4]`
                // 分派三种形状并各自比对 `ProtocolRevision`）。
                case EtgMultiplayerHeartStorageWire.MsgStorage:
                case EtgMultiplayerHeartStorageWire.MsgDeposit:
                case EtgMultiplayerHeartStorageWire.MsgWithdraw:
                    return EtgMultiplayerHeartStorageWire.IsCompletePacket(data, ProtocolRevision);
                case MsgCorpseBlastFx:
                    // 每点 12 字节（位置 + 补射方向 + 协同标志，见 `CorpseBlastFxPointSize`）。
                    // 这里曾按旧的 4 字节算长度，于是**每一份** 0x8A 都在信封闸门被静默拒掉：
                    // 实测 `r1-20260918-004943-866`，主机 `fx=2`、三个客户端 `fx=0`
                    // 且 `presentedBullets=presentedShields=0`，没有任何一端报错。
                    return data.Length >= CorpseBlastFxHeader && data[6] <= CorpseBlastFxMaxPoints
                        && data[7] == ProtocolRevision
                        && data.Length == CorpseBlastFxHeader + data[6] * CorpseBlastFxPointSize;
                case MsgTableFlip:
                    return IsCompleteTableFlipSlice(new PacketSlice(data));
                case MsgEnvironmentState:
                    return IsCompleteEnvironmentStateSlice(new PacketSlice(data));
                case CrestOfferingWire.Message:
                    return data.Length >= CrestOfferingWire.Header && data.Length <= CrestOfferingWire.Header + 128;
                case MsgGenAuthority:
                    return IsCompleteGenAuthorityPacket(data);
                case MsgLeaveSession:
                    return data.Length >= PacketSize;
                case MsgRestartFoyer:
                    return data.Length >= PacketSize;
                case MsgBlankBossCap:
                    return data.Length == WireProtocol.BlankBossCapPacketSize && data[7] == ProtocolRevision
                        && data[5] == 0 && data[6] == 0;
                case MsgBlankUsed:
                    // Capability count determines the complete datagram length beyond the original minimum.
                    return data.Length >= BlankDatagramSize && data[7] == ProtocolRevision
                        && data.Length == Math.Max(BlankDatagramSize, BlankCapabilityIdsOffset + data[BlankCapabilityCountOffset] * 4);
                case MsgBlankAck:
                    return data.Length == 16 && data[7] == ProtocolRevision
                        && data[6] <= 2;
                case MsgEnvironmentAck:
                    return data.Length == 40 && data[7] == ProtocolRevision
                        && data[6] <= EnvironmentAckBusy;
                case MsgMineCartRequest:
                    // 上/下车/位姿三种请求共用一份 40 字节包体，只有 [6] 的动作字节不同。
                    return data.Length == MineCartPacketSize && data[7] == ProtocolRevision
                        && data[6] >= MineCartOpBoard && data[6] <= MineCartOpPose;
                case MsgMineCartState:
                    return data.Length == MineCartPacketSize && data[7] == ProtocolRevision
                        && data[6] == MineCartKindState
                        && data[MineCartRiderCountOffset] <= MineCartCapacity
                        && (data[MineCartDriverOffset] == MineCartNoDriver
                            || data[MineCartDriverOffset] <= MaxPeers);
                case MsgSpectrePhase:
                    return IsCompleteSpectrePhasePacket(data.Length, data[7]);
                case MsgPlayerName:
                    return Instance != null && Instance.IsCompletePlayerNamePacket(data);
                case MsgBossAssembly:
                    return data.Length == BossAssemblyPacketSize && data[7] == ProtocolRevision;
                case MsgBossAssemblyAck:
                case MsgPickupShare:
                case MsgPickupShareResult:
                    return data.Length == PacketSize;
                case DoorLordSceneWire.Message:
                    DoorLordSceneWire.Frame doorLordFrame;
                    return DoorLordSceneWire.TryRead(data, ProtocolRevision, out doorLordFrame);
                case MsgWorldEnvelope:
                    return IsCompleteWorldEnvelope(data);
                case MsgFloorDescriptor:
                    return IsFloorDescriptorPacket(data);
                case MsgPickupSpawn:
                case MsgPickupDrop:
                case MsgPickupRemove:
                    return IsCompletePickupStatePacket(data);
                case MsgSellPickup:
                    return IsCompleteSellPickupPacket(data);
                case MsgSellControl:
                    return IsCompleteSellControlPacket(data);
                case RatTheftVisualWire.Message:
                    return RatTheftVisualWire.IsCompletePacket(data, ProtocolRevision);
                case MsgSettlement:
                    // R11（计划 14.3.3）：[7] 是结束原因，所以协议号在 [13]。
                    // R12：表头从 20 长到 68（freezeTick/commitCut/membership/settlementId/branch/
                    // 完整性标志），记录仍然一条一个 `StatsRecordSize`。
                    return data[6] == 4 && data.Length == SettlementHeaderSize + 4 * SettlementRecordSize
                        && data[SettlementProtocolOffset] == ProtocolRevision;
                case MsgCoopLife:
                    return data[6] == 4 && data.Length == 16 + 4 * CoopLifeRecordSize;
                case GunSoulResetWire.Message:
                    return GunSoulResetWire.IsCompletePacket(data, ProtocolRevision);
                case GunSoulResetWire.AckMessage:
                    return data.Length == 12 && data[7] == ProtocolRevision && data[5] >= 1 && data[5] <= 4;
                case GunSoulResetWire.BonfireMessage:
                    return data.Length == 16 && data[7] == ProtocolRevision;
                case MsgRescuePulse:
                case MsgFinalStatsReady:
                    return data.Length == PacketSize;
                case MsgSettlementAck:
                    // 版本 + 校验和 + 这一次结算的身份（id/branch/cut）都在这一包里；
                    // R12 起它比通用包宽（`SettlementAckSize`），所以长度按那个常量判。
                    return data.Length == SettlementAckSize && data[7] == ProtocolRevision;
                case MsgNpcTradeRequest:
                case MsgNpcTradeReply: return NpcTradeWire.Complete(data);
                // Pickup claims use the ordinary control packet, NOT the NPC
                // durable trade format. Falling through that validator discarded
                // every real client claim before host arbitration could run.
                case MsgPickupClaim:
                case MsgPickupAck:
                case MsgPickupDropAck:
                case MsgPickupReject:
                case MsgPickupRetract:
                    return data.Length == PacketSize;
                case MsgActiveItemUse:
                case MsgActiveItemUsed:
                case MsgDamageCredit:
                    // R9.2: self-contained 24-byte datagrams; without this case the widened
                    // dispatch would accept them and this gate would still drop every one.
                    // R9.13: the damage credit is the third of that family - and it measured the same
                    // trap a second time (delivered to every peer by the proxy, refused here with
                    // `default: return false`, no peer logging anything).
                    return data.Length == ActiveItemUseDatagramSize && data[7] == ProtocolRevision;
                case MsgHello:
                    // Older layouts reach only the explicit version rejection;
                    // they can never allocate a slot under this protocol.
                    return data.Length == 40 || data.Length == 44 || data.Length == 60
                        || data.Length == ContentManifest.HelloSize || data.Length == ContentManifest.HelloSize + 16;
                case MsgWeaponDescriptor:
                    return data.Length == WeaponDescriptorSize && data[6] == ProtocolRevision
                        && (data[7] == WeaponDescriptorKindGun || data[7] == WeaponDescriptorKindEmpty);
                case MsgWeaponDescriptorRequest:
                    return data.Length == 12 && data[6] == ProtocolRevision && data[7] == 1;
                case MsgRecoveryHandshake:
                    return data.Length == RecoveryHandshakeSize && data[7] == ProtocolRevision
                        && (data[6] == 1 || data[6] == 2);
                case MsgCheckpoint:
                    return IsCompleteCheckpointPacket(data);
                case MsgFoyerShortcutSync:
                    return IsCompleteFoyerShortcutPacket(data, 0, data.Length);
                default:
                    return false;
            }
        }

        private static byte[] BuildPacket(byte type, byte slot, Vector3 pos, byte identity = 0, byte anim = 0, ushort floor = 0)
        {
            byte[] pkt = new byte[PacketSize];
            WritePacketHeader(pkt, type, slot, pos, identity, anim, floor);
            return pkt;
        }

        // The 24-byte control/pose header, written into a caller-owned buffer so a
        // message that grows a tail (protocol 48's spawn position, V-1②'s heartbeat
        // count) can allocate its own wire size instead of copying a second buffer.
        private static void WritePacketHeader(byte[] pkt, byte type, byte slot, Vector3 pos,
            byte identity, byte anim, ushort floor)
        {
            ProjectileWire.WriteUInt32(pkt, 0, Magic);
            pkt[4] = type;
            pkt[5] = slot;
            pkt[6] = identity;   // flags on PLAYER_STATE (bit0 = FlipX)
            pkt[7] = anim;       // anim clip index on PLAYER_STATE
            ProjectileWire.WriteSingle(pkt, 8, pos.x);
            ProjectileWire.WriteSingle(pkt, 12, pos.y);
            ProjectileWire.WriteSingle(pkt, 16, pos.z);
            pkt[20] = 0;         // anim frame index (PLAYER_STATE sets it after)
            ProjectileWire.WriteUInt16(pkt, 22, floor);
        }

        // V-1②：尾部只在"够长"时才读。旧格式（24 字节）的心跳照样收下，但**不碰**已记录的值——
        // 这正是"不升版加宽"的读侧纪律：`false` 时读侧一个字节都不动。
        // **短包兼容路径有计数**：每一次"缺计数尾"的心跳都记一笔（`heartbeatCountAbsent`）。没有这个
        // 读数时，"对端是旧端（永远不报数）"与"这条连接零丢包"在日志上长得一模一样，`lost=0` 会被读成
        // 后者的假阳性。只增不减的计数器（有界，周期 `[diag]` 行读 `hbNoCount=`）。
        private bool HasHeartbeatDatagramCount(byte[] data)
        {
            if (data != null && data.Length >= PacketSize + HeartbeatDatagramCountSize) return true;
            heartbeatCountAbsent++;
            return false;
        }

        // 用户需求（2026-09-21）：ping 尾（[28..35]）只在"够长"时才读 —— 与计数尾同一条纪律，
        // 旧端/旧格式心跳照收，读侧一个字节都不动。
        private static bool HasHeartbeatPing(byte[] data)
        {
            return data != null && data.Length >= PacketSize + HeartbeatDatagramCountSize + HeartbeatPingSize;
        }

        // ---------- UI ----------

        private void OnGUI()
        {
            DrawSystemClock();
            bool suppressCombatHud = (seqPastOverlayPhase == SeqPastOverlayPhase.Opaque) && !settlementVisible;
            if (!suppressCombatHud)
            {
                if (!IsBlockingOverlayUiOpen())
                {
                    DrawShooterContactCue();
                    DrawTeamVitals();
                    DrawDropInfoPanel();   // 左侧掉落物信息卡（用户需求 2026-09-20 第②项）；实现见 src/EtgMultiplayerDropInfoPanel.cs
                    DrawExitGateHint();
                    DrawFoyerGateHint();
                    DrawBossAssemblyHint();
                    DrawCoopLife();
                    DrawRescueHints();
                }
                else
                {
                    teamVitalsBottom = 0f;
                    pingVisibleMask = 0;
                    DrawDropInfoPanel();
                }
                coopCommsHud.Draw(this); // World and expanded-map HUD; pause and menus are gated separately.
                DrawMinimapDockTooltip();
            }
            DrawSequentialPastTransition();
            if (!reconnectWait.Draw(this)) DrawNotices();
            DrawSteamNotice();
            DrawLobbyLoadNotice();
            DrawClientFloorWaitNotice();   // #243：客机等待主机加载楼层的提示（实现见 src/EtgMultiplayerFloors.cs）
            DrawLayoutNotice();
            if (seqPastOverlayPhase != SeqPastOverlayPhase.Hidden) DrawSystemClockAboveSeqPast();
            DrawSettlement();
            DrawRecoveryNotice();
            DrawHostCheckpointNotice();
            DrawPitGuardAndSweepHud();
            DrawKeyConflictNotice();
            DrawDropInfoToggleNotice();
            if (panelOpen)
            {
                // 联机面板用统一主题皮肤（src/EtgMultiplayerUiTheme.cs）；窗口函数沿用调用 GUI.Window 时的皮肤。
                GUISkin skin = GUI.skin;
                GUI.skin = UiTheme.PanelSkin();
                try
                {
                    // 2026-10-28：左下角现在是版本角标的位置（见 EtgMultiplayerVersionBadge.cs），面板宽度
                    // 收到 418 留出整条竖带；再高也不低于角标上沿，避免盖住它。
                    // #365（2026-10-29 实机 960x540）：原上限 `Screen.height - 24` 让面板下沿落在 528，盖住角标
                    // （516..534）上半截——GUI.Window 总画在普通 OnGUI 之上，所以上限按角标上沿算。
                    Rect win = new Rect(12, 12, Mathf.Min(ScreenshotPanelMaxWidth, Screen.width - 24f),
                        Mathf.Min(520f, PanelMaxHeightAboveBadge(Screen.height)));
                    GUI.Window(WindowId, win, DrawPanel, MenuText("Co-op Panel  v", "联机面板  v") + PluginVersion +
                               (tag.Length > 0 ? "  [" + tag + "]" : ""));
                }
                finally { GUI.skin = skin; }
            }
            // 版本角标最后画：同一个 OnGUI 里按调用顺序叠放，结算页这类整屏底色不能把它盖住。
            DrawVersionBadge();
        }

        private void SyncNetworkPanelInputLock()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController want = panelOpen && gm != null && !gm.IsLoadingLevel ? gm.PrimaryPlayer : null;
            if (panelInputLockedPlayer != null && panelInputLockedPlayer != want)
            {
                ReleaseNetworkPanelInputLock();
            }
            if (want != null && panelInputLockedPlayer != want)
            {
                want.SetInputOverride(NetworkPanelInputSource);
                panelInputLockedPlayer = want;
            }
        }

        private static bool TryGetBraveInput(int playerIdx, out BraveInput input)
        {
            if (playerIdx < 0 || !BraveInput.HasInstanceForPlayer(playerIdx))
            {
                input = null;
                return false;
            }
            input = BraveInput.GetInstanceForPlayer(playerIdx);
            return input != null;
        }

        private static bool TryGetBraveInput(PlayerController player, out BraveInput input)
        {
            if (player == null)
            {
                input = null;
                return false;
            }
            return TryGetBraveInput(player.PlayerIDX, out input);
        }

        private void ReleaseNetworkPanelInputLock()
        {
            PlayerController locked = panelInputLockedPlayer;
            panelInputLockedPlayer = null;
            if (locked != null)
            {
                BraveInput input;
                if (TryGetBraveInput(locked, out input)) input.Flush();
                locked.ClearInputOverride(NetworkPanelInputSource);
            }
        }

        private bool TryConsumeNetworkPanelEscape()
        {
            if (panelEscapeConsumedFrame == Time.frameCount) return true;
            if (!panelOpen || nativeRebindTarget >= 0) return false;
            bool escPressed = Input.GetKeyDown(KeyCode.Escape)
                || (BraveInput.PlayerlessInstance != null
                    && BraveInput.PlayerlessInstance.ActiveActions != null
                    && BraveInput.PlayerlessInstance.ActiveActions.CancelAction.WasPressed);
            if (!escPressed) return false;
            panelOpen = false;
            panelEscapeConsumedFrame = Time.frameCount;
            SyncNetworkPanelInputLock();
            LogBoth("network panel closed by escape");
            return true;
        }

        // Applies a key rebinding and persists it.  Split out of the OnGUI
        // handler so tests can drive it without synthetic input.
        private void CommitRebindKey(int target, KeyCode pressed)
        {
            if (pressed == KeyCode.None || pressed == KeyCode.Escape) return;
            if (target == 0) cfgToggleKey.Value = pressed;
            else if (target == 1) cfgShareKey.Value = pressed;
            else if (target == 2) cfgInviteKey.Value = pressed;
            else if (target == 3) cfgPickupCycleKey.Value = pressed;
            else if (target == 4) cfgDropInfoToggleKey.Value = pressed;
            else return;
            try { Config.Save(); }
            catch (Exception e) { LogBoth("保存按键设置失败: " + e.Message); }
            LogBoth("按键已更新: " + MultiplayerKeyLabel(target) + " = " + pressed);
            RefreshKeyConflicts();
            ShowKeyConflict(target);
        }

        private void DrawPanel(int id)
        {
            GUILayout.BeginVertical();
            networkPanelScroll = GUILayout.BeginScrollView(networkPanelScroll,
                GUILayout.Height(Mathf.Max(120f, Mathf.Min(458f, Screen.height - 66f))));
            if (DebugModeEnabled)
            {
                bool godMode = GUILayout.Toggle(DebugGodModeSelected, MenuText("God Mode", "\u89d2\u8272\u65e0\u654c"));
                if (godMode != DebugGodModeSelected) SetDebugGodMode(godMode);
            }
            bool dropInfoOn = DropInfoEnabled;
            bool nextDropInfoOn = GUILayout.Toggle(dropInfoOn,
                MenuText("Left Info Panel (" + DropInfoToggleKey + ")", "左侧图鉴面板 (" + DropInfoToggleKey + ")"));
            if (nextDropInfoOn != dropInfoOn) SetDropInfoPanelEnabled(nextDropInfoOn);

            // ---- session header ----
            bool isClient = HasManualPeer;
            string role = isClient ? MenuText("Client", "客户端") : MenuText("Host", "主机");
            string stateText;
            switch (link)
            {
                case LinkState.Listening:
                    stateText = hosting ? MenuText("Hosting, waiting for players", "会话已开启,等待玩家")
                        : MenuText("Listening 0.0.0.0:", "监听 0.0.0.0:") + boundPort;
                    break;
                case LinkState.Connecting: stateText = MenuText("Waiting for host...", "等待主机开启..."); break;
                case LinkState.Connected: stateText = MenuText("Session active", "会话进行中"); break;
                default: stateText = listenFailed ? MenuText("Port unavailable", "端口不可用") : MenuText("Idle", "空闲"); break;
            }
            int playerCount = (IsClient ? remotePlayers.Count : CountAssigned()) + 1;
            GUILayout.Label(MenuText("Role: ", "角色: ") + role
                + MenuText("   Slot: ", "   槽位: ") + mySlot
                + MenuText("   Players: ", "   人数: ") + playerCount + "/4");
            GUILayout.Label(MenuText("State: ", "状态: ") + stateText);
            // R13.2：房间/邀请的状态与入口也要在面板里看得见——房主进了前厅之后，
            // 原生菜单已经不在屏幕上了，面板是他确认"房间里现在有谁"的地方。
            if (SteamHasLobby)
            {
                GUILayout.Label(MenuText("Steam Room: ", "Steam 房间: ") + SteamRoomSummary());
                string roster = SteamRosterText();
                if (!string.IsNullOrEmpty(roster)) GUILayout.Label(roster);
                if (GUILayout.Button(MenuText("Invite Steam Friends (", "邀请 Steam 好友 (") + cfgInviteKey.Value + ")", GUILayout.Height(26)))
                {
                    SteamInviteFromGame();
                }
            }
            if (!string.IsNullOrEmpty(linkError)) GUILayout.Label(MenuText("Error: ", "错误: ") + linkError);
            if ((hosting || IsClient) && !sessionStarted && LocalFoyerReady())
            {
                bool ownReady = (lobbyReady & (1 << (IsClient ? mySlot : 0))) != 0;
                GUILayout.Label(ownReady
                    ? MenuText("Assembled at the start gate", "已在出发入口集结")
                    : MenuText("Move to the start gate to ready up", "请到出发入口集结"));
                if (IsClient && lobbyStage != 0)
                {
                    GUI.enabled = !lobbyReadyPending && lobbyEpoch != 0
                        && (ownReady || LobbyCharactersKnown())
                        && (!IsClient || mySlot > 0);
                    if (GUILayout.Button(lobbyReadyPending
                        ? MenuText("Confirming cancel...", "正在确认取消...")
                        : MenuText("Cancel Launch", "取消本次出发"),
                        GUILayout.Height(26)))
                        SetOwnLobbyReady(false);
                    GUI.enabled = true;
                }
            }

            // ---- host controls ----
            if (!isClient)
            {
                GUILayout.Space(4);
                if (!hosting)
                {
                    if (GUILayout.Button(MenuText("Start Host (Wait for Players)", "开启主机 (等待玩家加入)"), GUILayout.Height(30)))
                    {
                        BeginUnifiedHostSession("imgui-unified");
                    }
                }
                else
                {
                    if (GUILayout.Button(MenuText("Stop Host (Disconnect All)", "停止主机 (踢出所有玩家)"),
                            UiTheme.PanelDangerButton ?? GUI.skin.button, GUILayout.Height(30)))
                    {
                        LeaveNetworkSession("panel-stop", true);
                        LogBoth("Host session STOPPED; peers notified and local session retired.");
                    }

                    GUILayout.Space(4);
                    if (!sessionStarted)
                    {
                        GUI.enabled = lobbyStage != 0 || FoyerLobbyRules.CanStart(hosting && !IsClient,
                            sessionStarted, LocalFoyerReady()
                                && LobbyAdmissionsClear() && LobbyCharactersKnown()
                                && (lobbyFoyerMask & lobbyMembers) == lobbyMembers && !lobbyReturning,
                            lobbyStage, lobbyMembers, lobbyReady);
                        if (GUILayout.Button(lobbyStage != 0
                            ? MenuText("Cancel Launch", "取消出发")
                            : MenuText("Launch When All Ready", "全员集结后出发"), GUILayout.Height(30)))
                        {
                            if (lobbyStage != 0) CancelLobbyStart(); else OnSessionStartPressed();
                        }
                        GUI.enabled = true;
                        if (!Foyer.DoMainMenu && LocalFoyerReady() && !lobbyReturning && !hostContinuationPending
                            && GUILayout.Button(MenuText("Return to team to edit rules", "返回组队修改"), GUILayout.Height(30)))
                            ReturnTeamToLobbyForRuleEdit();
                        GUILayout.Label(MenuText(
                            "Host and teammates must gather at the start gate; host confirms departure.",
                            "房主与队员须到出发入口集结；出发由房主统一裁决。"));
                    }
                    else
                    {
                        GUILayout.Label(MenuText("Current Floor: ", "当前楼层: ") + (HasManualPeer ? myFloor : hostFloorCounter));
                        if (HostResumeRosterPending) DrawDepartedSeatReleaseControls();
                    }
                }
            }

            // ---- player info list ----
            GUILayout.Space(6);
            GUILayout.Label(MenuText("Players", "玩家信息"), UiTheme.PanelHeader ?? GUI.skin.label);
            Vector3 lp;
            string localDesc = TryGetLocalPlayerPosition(out lp)
                ? MenuText("In-game (", "游戏中 (") + lp.x.ToString("F1") + ", " + lp.y.ToString("F1") + ")"
                : MenuText("Foyer / Menu", "大厅/主菜单");
            GUILayout.Label("slot" + mySlot + "  " + MenuText("Local (", "本机 (") + role + ")  " + localDesc);

            if (remotePlayers.Count == 0)
            {
                GUILayout.Label(isClient
                    ? MenuText("(No host data received yet)", "(尚未收到主机数据)")
                    : MenuText("(No players connected yet)", "(尚无玩家 ping 本机)"));
            }
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                Peer p = kv.Value;
                string posText = p.hasPos ? "(" + p.lastPos.x.ToString("F1") + ", " + p.lastPos.y.ToString("F1") + ")"
                    : MenuText("Foyer", "大厅");
                string slotText = "slot" + kv.Key;
                string fresh = p.lastRx < 3f ? "" : MenuText(" [Stale ", " [丢线") + p.lastRx.ToString("F0") + "s]";
                GUILayout.Label(slotText + "  " + (IsClient ? MenuText("via Host", "经主机") : p.handle.ToString()) + "  " + posText + fresh);
            }

            // ---- client connect controls ----
            if (isClient || true)
            {
                GUILayout.Space(6);
                GUILayout.Label(MenuText("Host IP or IP:Port (Public or LAN):", "对方 IP 或 IP:端口 (公网或局域网):"));
                ipField = GUILayout.TextField(ipField, 64);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(MenuText("Connect", "连接")) && !listenFailed)
                {
                    BeginClientConnection(ipField);
                }
                if (GUILayout.Button(MenuText("Clear Session", "清空会话")))
                {
                    ClearPeerState();
                    ClearEnemies();
                    mySlot = 0;
                    LogBoth("Peer table cleared.");
                }
                if (GUILayout.Button(MenuText("Loopback Test", "自测回环")) && !listenFailed)
                {
                    byte[] probe = BuildPlayerStatePacket(9, new Vector3(111f, 222f, 333f), 0, 0, 0, 128, 0, 1,
                        (uint)(Time.unscaledTime * 1000f));
                    // 自测回环是 UDP 专属诊断：它需要 socket 自己的 endpoint，Steam 会话里没有这种地址。
                    if (udpTransport != null)
                        SendTo(WrapPosePacket(probe, 1),
                            udpTransport.HandleFor(new IPEndPoint(IPAddress.Loopback, boundPort)));
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(4);
            GUILayout.Label(MenuText(
                "Host must allow UDP " + boundPort + " (clients need no port forwarding). Press " + cfgToggleKey.Value + " to toggle panel.",
                "主机需放行 UDP " + boundPort + "(玩家无需公网)。按 " + cfgToggleKey.Value + " 开关面板。"));
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        // Stage 1.5 traces both Unity callbacks here. Logging and shutdown state live in ModLoggingShutdown.
        private void OnApplicationQuit()
        {
            FlushFileLog();
            applicationQuitting = true;
            ShutdownRecoveryWriter();
            try { AllocRecorderFlush("quit"); } catch (Exception e) { LogBoth("alloc recorder flush failed: " + e.Message); }
            FlushFileLog();
        }

        private void OnDestroy()
        {
            Application.onBeforeRender -= AllocBeforeRenderProbe;
            ClearDeferredDatagrams();
            FlushFileLog();
            if (!applicationQuitting) ShutdownRecoveryWriter();
            OwnedAudioEmitter.DestroyPools(playerImpactEmitters, kickableKickAudioEmitters);
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= RecoveryChallengeSceneLoaded;
            try { AllocRecorderFlush("destroy"); } catch (Exception e) { LogBoth("alloc recorder flush failed: " + e.Message); }
            Application.logMessageReceived -= CaptureNativeFloorError;
            ReleaseNetworkPanelInputLock();
            CloseCrestConversation(crestConversation);
            TickNpcResponses(true);
            TickNpcConversationLocks(true);
            ClearGoopBaselineSender();
            try { SteamSessionTeardown("plugin-destroy"); UninstallSteamBridge(); } catch { }
            DisposeFoyerLobbyUi();
            ClearMinimapDockTooltipCache();
            ClearSettlementIconCache();
            ClearNativeNetworkMenu();
            ClearGhosts();
            ClearEnemies();
            ClearShadowPlayers();
            stateCoalescer.Clear();
            DrawSmoothing.ClearAll();
            // R12：关闭走 adapter（它负责释放 socket 与句柄映射）。
            try { if (udpTransport != null) udpTransport.Dispose(); } catch { }
            udpTransport = null;
            // V-1 遗留①：卸载前把全帧序列落盘（开关关闭时是空操作）。
            DumpFrameSeries();
            CloseFileLog("transport closed. rx=" + packetsIn + ", tx=" + packetsOut);
            Log.LogInfo("UDP transport closed. rx=" + packetsIn + ", tx=" + packetsOut);
        }
    }

}
#endif

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // A restored epoch may be ahead of this boot's tick counter. Use the
        // receiver's serial-number ordering; zero is never a session.
        internal static uint NextSessionEpoch(uint sessionEpoch, uint candidate)
        {
            if (sessionEpoch != 0 && unchecked((int)(candidate - sessionEpoch)) <= 0)
                candidate = unchecked(sessionEpoch + 1u);
            return candidate == 0 ? 1u : candidate;
        }
    }
}
