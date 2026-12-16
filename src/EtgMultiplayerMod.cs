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
using System.IO;
using System.Net;
using System.Net.Sockets;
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
        private const ushort PingUnknown = 0xFFFF;
        private const byte PingTableFlag = 1;
        private const float PingReportInterval = 5f;
        private const float PingReportStaleSeconds = 15f;
        // F3: MsgPlayerState adds [24..27] = monotonic pose sequence.
        // R2/protocol 18: [28..31] = sender source tick (ms, wrap-safe).
        private const int PlayerStatePacketSize = PacketSize + 8 + WeaponFooterSize + RoomFootprintWire.Size + DeathPresentationSize;
        private uint playerStateSendSeq;
        private uint playerStateSourceTick;
        // R2 identity/pose diagnostics.  These are counters, not gates: the
        // gates are the envelope decoder and the per-peer pose watermark.
        private long wireSessionRejects;
        private long envelopedPosePacketsOut;
        private long poseNamespaceResets;
        private long runStatsDispatchReached, hwpStatsEntered;
        private long duplicatePlayerSamples;
        private long poseSessionRejects;
        private long poseOriginRejects;
        private long barePoseRejects;
        // #325: pose availability / drop observability. Counters only; no decision reads them.
        private long sameRevAccepted;
        private long poseTx;
        // #327 观测：心跳发送尝试次数（构造时计数，非确认送达）与最近一次位置门原因。
        private long heartbeatAttempts;
        private string poseGate = "ok";
        private readonly long[] poseRxBySlot = new long[MaxPeers + 1];
        private long poseDropSlot, poseDropFootprint, poseDropNonFinite, poseDropEnvelope,
            poseDropClientNotHost, poseDropClientOwnSlot, poseDropClientIdentity,
            poseDropHostLink, poseDropHostBinding, poseDropHostIdentity;
        // Closed set for the [diag] drop group: ExpectedPoseDropTokenCount is an independent
        // literal so deleting a branch must fail the offline gate instead of shrinking it.
        private static readonly string[] PoseDropTokens = new string[]
        { "slot", "foot", "fin", "env", "cHost", "cOwn", "cId", "hLink", "hBind", "hId" };
        private const int ExpectedPoseDropTokenCount = 10;
        private string DescribePoseDrops()
        {
            long[] values = new long[]
            {
                poseDropSlot, poseDropFootprint, poseDropNonFinite, poseDropEnvelope,
                poseDropClientNotHost, poseDropClientOwnSlot, poseDropClientIdentity,
                poseDropHostLink, poseDropHostBinding, poseDropHostIdentity
            };
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < PoseDropTokens.Length; i++)
            {
                if (i > 0) text.Append(':');
                text.Append(PoseDropTokens[i]).Append(values[i]);
            }
            return text.ToString();
        }
        private const float EnemySnapInterval = 1f / 60f; // 60Hz delta enemy snapshots
        private const float EnemyIdleRefreshInterval = 0.4f;
        private const float EnemyChildPoseInterval = 0.1f;
        private const float EnemySnapshotTimeout = 3f;
        private long enemyReplicasHeldInOutage;
        // #366: the downlink gap the replica hold can account for (see ReplicaHeldByOutage).
        private const float EnemyOutageHoldSlack = 0.5f;
        private const float EnemyOutageRecoveryGrace = 1.5f;
        private const float EnemyOutageMinimumGap = 1f;
        private float linkSilenceLastFrame = 999f;
        private float lastDownlinkGap;
        private float lastDownlinkGapEndedAt = -100f;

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

        // Client enemy replicas. Below PeerTimeout the outage has to explain the replica's own silence; from
        // PeerTimeout on the link counts as lost (the reconnect paths also park sinceLastRx there) and every
        // replica waits frozen for the recovery, as under the 2026-10-27 rule.
        private bool EnemyReplicaHeldByOutage(float replicaSilence)
        {
            return IsClient && (sinceLastRx >= PeerTimeout || ReplicaHeldByOutage(replicaSilence, sinceLastRx,
                lastDownlinkGap, Time.unscaledTime - lastDownlinkGapEndedAt));
        }

        // The body object (TickGhosts) and its presentation (TickPresentation) share this freshness rule. A held
        // body never outlives PeerTimeout: from there the teammate counts as disconnected and is hidden as before.
        private bool RemotePoseFresh(Peer p)
        {
            float poseAge = Time.unscaledTime - p.lastPacketTime;
            return poseAge < 3f || IsClient && sinceLastRx < PeerTimeout
                && ReplicaHeldByOutage(poseAge, sinceLastRx, lastDownlinkGap, Time.unscaledTime - lastDownlinkGapEndedAt);
        }

        // Called once per frame from TickSend. A reset of sinceLastRx since the previous frame ended a
        // downlink gap; only a real gap (>= EnemyOutageMinimumGap) is remembered, so the steady stream of
        // packets right after an outage does not overwrite it. A silence of PeerTimeout or more is not an
        // outage the link rode out: the connect and reconnect paths park sinceLastRx at 999 or PeerTimeout.
        private void AdvanceDownlinkSilence(float dt)
        {
            if (sinceLastRx < linkSilenceLastFrame && linkSilenceLastFrame >= EnemyOutageMinimumGap
                && linkSilenceLastFrame < PeerTimeout)
            {
                lastDownlinkGap = linkSilenceLastFrame;
                lastDownlinkGapEndedAt = Time.unscaledTime;
            }
            sinceLastRx += dt;
            linkSilenceLastFrame = sinceLastRx;
        }
        // Compact variable-length 0x10 format: 12B header (with packet-level batchSeq) +
        // 10B base record + optMask optional tail (10..26B/enemy), dynamically packed <= 1164B.
        private const int EnemySnapshotRecordSize = EnemySnapWire.BaseRecordSize;
        private const int EnemySnapshotChunkSize =
            (WireProtocol.MaxInnerPayload - EnemySnapWire.HeaderSize) / EnemySnapWire.BaseRecordSize;
        private const int WindowId = 0x474D;
        private const int MaxPeers = 3; // + host = 4 players
        private const int SeedFloorStride = 7919; // derive(floor) = hostSeed + floor*stride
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

        private enum LinkState { Idle, Listening, Connecting, Connected }

        // 第 16 轮（会话丢失定性，纯读数，不改行为）：每条连接最近 N 条收/发记录。
        // 只有这几个字节的开销（每条连接 8 × 12B，稳态零分配），换来的是"对端突然收不到东西"这类
        // 事故在日志里可归因：`Connection expired` 那一刻直接打印最后一条来自对端的消息（类型+通道）
        // 与最后一条发给它的消息，而不是只留一个倒计时读数。
        private const int LinkTraceSize = 8;
        private struct LinkTraceEntry
        {
            public float at;        // Time.unscaledTime
            public byte type;       // 外层消息类型（包头 [4]）
            public byte channel;    // ChannelIdOf 的映射结果
            public bool tx;         // true = 本端发往该连接
        }

        private sealed class Peer
        {
            public uint playerDustSequence;
            public bool hasPlayerDustSequence;
            public uint consumablePickupVfxSequence;
            public bool hasConsumablePickupVfxSequence;
            public SuperhotSample superhot;
            public uint superhotSequence;
            public int superhotFloor;
            public GenAuthoritySendState genAuthoritySend;
            public int drillRoomReplayCursor;
            public int drillRoomAcknowledgedCursor;
            public float drillRoomRetryAt;
            public uint drillRoomReplayCut;
            public bool drillRoomReplayStarted;
            public Guid drillRoomRecoveryAttempt;
            // R13.3（计划 16.3）：连接身份是 transport-neutral 的句柄，不再是 IP 地址。
            // UDP 会话里它带 endpoint；Steam 会话里它带真实 SteamID 的映射，
            // 业务代码只拿它做键与比较（计划 15.2 第 7 条：地址不是永久身份）。
            public PeerHandle handle;
            public Guid participantId;
            public Guid processIdentity;
            public Guid admissionAttempt;
            // R2 identity: the origin binding is the incarnation anchor.  It is
            // allocated when the connection attaches and released with it, so a
            // late datagram from a replaced connection cannot resolve.
            public Guid incarnationId;
            public uint originBinding;
            public byte spiceStage;
            public uint spiceSequence;
            public bool hasClover;
            public bool hasChestFriendship;
            public bool hasBankBag;
            public uint cloverSequence;
            public bool recoveryRequired;
            public bool hostResumeRequired;
            public bool checkpointDeflate, playerShotShell, stablePoof;
            public CheckpointSender hostResumeSender;
            public int lastDropOperation;
            public uint highestPlayerShotId, highestPlayerMeshId;
            public uint armorDropSequence;
            public bool hasArmorDropSequence;
            public PlayerViewport viewport;
            public byte claimedSlot;     // what the peer sends in its packets
            public int assignedSlot;     // host view: slot granted to this peer
            // R5 (plan 8.2.6): a slot is only granted to a peer whose content
            // manifest was verified by a hello, never to a bare ping.
            public bool contentVerified;
            public float lastRx;
            // 第 16 轮（会话丢失定性，纯读数）：这条连接最近一次**成功发出**的时刻，以及最近
            // `LinkTraceSize` 条收/发记录。`lastRx` 是倒计时（0=刚收到），`lastTxAt` 是绝对时刻，
            // 打印时统一换算成"距现在多少 ms"。要区分"我们一直在发、它一条都没到"和"我们根本没在发"，
            // 这两个读数缺一不可。
            public float lastTxAt = -1f;
            public readonly LinkTraceEntry[] trace = new LinkTraceEntry[LinkTraceSize];
            public int traceWrites;
            // V-1②（`Revision` 不动，同版追加）：**每连接**的数据报记账。对端在自己心跳的尾部
            // [24..27] 自报"我到目前为止成功发了多少个数据报"，本端在 `HandlePacket` 里按连接
            // 累加"我解出了多少个"——两者相减就是线路上真正丢掉的（内核缓冲溢出、网络丢包、
            // 解析前丢弃都算在内，这正是 Windows 用户态读不到 `SO_RCVBUF` 溢出计数的替代口径）。
            // 基线按 (sessionEpoch, origin binding) 记：对端重启或换局后它的自报值从新的小数字
            // 重来，拿旧基线去减会算出负数，所以基线一换两边归零、重新学。
            public uint peerDatagramsSent;
            public uint peerDatagramsDecoded;
            public uint lastPeerStamp;
            public uint lastSentStamp;
            public float rttMs = -1f;
            public float nextPingAt;
            public float lastRttSampleAt;
            // V-1②：这条连接上本端累计**成功发送**的数据报数（心跳尾部报它），
            // 以及心跳自己的复用缓冲（尾部是每连接的，不能共用别的类型那一份）。
            public uint datagramsSentTo;
            public byte[] heartbeatPacket;
            public uint datagramSentBase;
            public uint datagramDecodedBase;
            public bool hasDatagramBaseline;
            public uint datagramBaselineEpoch;
            public uint datagramBaselineBinding;
            // P3 §8.4：这条连接上**不可丢语义**的数据报被本地丢掉的次数（接收 backlog 溢出、
            // 广播闸门跳过等）。SDK 不会补发 ⇒ 累计到 `UntoleratedDropLimit` 就升级
            // （见 `NoteUntoleratedDrop`），而不是继续假装健康。只做计数与升级判定。
            public uint untoleratedDrops;
            public bool transportRecoveryPending;
            public Vector3 lastPos;
            public bool hasPos;
            public RoomFootprint roomFootprint;
            public RoomHandler remoteOccupiedRoom;
            public int remoteOccupiedFloor = -1;
            // Receiver arrival time, excluding our local receive backlog.
            // Source-derived render time may legitimately be ahead of this clock.
            public float poseUpdatedAt = -99f;
        // 诊断计数：心跳回显没对上"我最近一次发出的时刻"的次数（只增不减，有界）。
        public int rttEchoMisses;
            public Vector2 velocity;
            public byte charIdentity;    // PlayableCharacters of the remote player
            public bool hasIdentity;
            public byte clipIndex;       // remote body animation clip index
            public byte clipFrame;       // remote animation frame within the clip
            public bool flipX;           // remote sprite flip
            public float sprLocalX;      // remote sprite anchor-compensation offset
            public ushort floor;
            public int loadedFloor;
            public int floorReplayedFloor;
            // 2026-09-26 布局屏障：该席位在 MsgFloorReady [16..19] 上报的布局指纹（0 = 未上报/旧端）。
            public int layoutFloor;
            public uint layoutHash;
            public int layoutJudgedFloor;
            // F3: per-connection pose watermark.  The player state packet
            // carries a monotonic source sequence; an older or equal one is a
            // delayed/duplicated datagram and must not roll the pose back.
            // Heartbeats and identity packets never touch this watermark.
            public uint poseSeq;
            public bool hasPoseSeq;
            // Blank transactions (review action 2): every connection owns its
            // own ledger, so a reconnect starts a fresh generation and an old
            // transaction id can never suppress a new request.  The generation
            // is stamped for diagnostics and for the ledgers' logs.
            public uint connectionGeneration = ++connectionGenerationCounter;
            public readonly TransactionLedger blankLedger = new TransactionLedger();
            // Environment damage requests are reliable transactions as well:
            // retries must not damage an object twice, and a queue-full
            // rejection must leave the transaction admissible.
            public readonly EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
            // Admitted-but-not-yet-applied environment requests for this
            // connection (the ledger status stays "accepted" as the dedup
            // answer, so it cannot double as a counter).
            public int environmentInFlight;
            // entity interpolation: render sweeps from the previous packet's
            // position to the newest one over one send interval
            public Vector3 prevNetPos;
            public Vector3 netPos;
            public Vector2 smoothVel;
            public float lastPacketTime = -99f; // arrival freshness, never source render time
            public float lastPoseRenderTime = -99f;
            public readonly PositionSampleHistory history = new PositionSampleHistory(1f / 60f);
            // 2026-10-27 播放缓冲（src/EtgMultiplayerPlayout.cs）：按发送端时间轴插值的远端身体，
            // 与它同一时刻的动画/朝向（pres*），由幽灵驱动每帧取出后交给 DriveGhostAnimation。
            public readonly PlayoutClock playoutClock = new PlayoutClock();
            public readonly PlayoutHistory playoutHistory = new PlayoutHistory();
            public byte clipFlags, presClipFlags;
            public byte presClip, presFrame;
            public float ghostFrameNudgeAt = -99f;
            public bool presFlip;
            public float presSprX;
            public bool presGunPlayed;
            public ushort presGunId, presGunAngle;
            public Vector2 presGunOffset;
            // R2 dual watermark: sequence + source clock + position validity are
            // reset together per (WireSession, origin binding).
            public readonly RemotePoseGate poseGate = new RemotePoseGate();
            public bool hasLifeOrbReleasePose;
            public uint lastLifeOrbReleasePose;
            // R8.2: the last weapon footer this peer sent (gun id / visual revision / aim angle /
            // gun state).  Read by the ghost drive to build the sprite-only gun visual.
            public ushort remoteGunId = NoRemoteGun;
            // R8.3: the sprite the shooter's own gun was drawing at this sample.
            public ushort remoteGunSprite;
            public ushort remoteGunAngle;
            public byte remoteGunState;
            // R8.3: the hand the shooter's own game was drawing at (character-root relative), so
            // the receiver never has to guess where a teammate's gun sits.
            public Vector2 remoteGunOffset;
            // R10.3 (protocol 46): the shooter's own `GameActor.CurrentOverrideColor` at the last
            // pose sample - the colour its body material carries while an effect is active.
            public Color remoteOverrideColor = new Color(1f, 1f, 1f, 0f);
            public bool hasRemoteOverrideColor;
            public bool remoteOverrideColorShown;
            public Color remoteOverrideColorShownValue = new Color(1f, 1f, 1f, 0f);
            // R10.3 (protocol 46): the same sample's *flat* colour (`_FlatColor`) - the channel the
            // native player writes fire into, and the override stack carries poison/curse/drain.
            // Both are replicated because either one alone leaves a real status invisible.
            public Color remoteFlatColor = new Color(0f, 0f, 0f, 0f);
            public bool hasRemoteFlatColor;
            public bool remoteFlatColorShown;
            public Color remoteFlatColorShownValue = new Color(0f, 0f, 0f, 0f);
            // R8.3 phase/operation state of that peer's held weapon, and the descriptor gate.
            public byte remotePhase;
            public ushort remoteOperationId;
            public byte remoteOperationFlags;
            public uint remoteMuzzleOverrideAddress;
            public bool remoteGunGated;
            public float lastDescriptorRequestAt;
            // P0-1: the last time the host cut and sent a FRESH goop snapshot to this peer
            // (the "cut is below the journal" answer).  A goop-heavy floor can have a peer
            // ask every repair attempt; without this the host rotates baseline ids every
            // 0.1-0.5s (measured "id 658 -> 671+"), each one re-queueing tens of thousands
            // of cells at the receiver.  One fresh snapshot per window is the answer; the
            // requester keeps asking otherwise (the want bit is not cleared until applied).
            public float goopFreshBaselineAt = -1000f;
            // The first goop op id this peer's next settle band must cover: its reported cut + 1,
            // recomputed from every request (see HandleGoopRequest).  It is what the host settles in
            // the op channel when the journal can no longer replay those ids: without it the peer's cut
            // stays pinned below the journal and every repair costs another full snapshot.
            public ulong goopBandFirst;
            public uint poseSourceTick;
            public bool hasPoseSourceTick;
            // R8.4: presentation inputs that only the shooter's own game knows (its body renderer
            // state and its stealth state).  Both ride the existing pose flags byte.
            public bool remoteBodyHidden;
            public bool remoteStealthed;
            public bool remoteAltCostume;
            // #646：对端身体此刻处在金属皮 shader 下。
            public bool remoteMetalSkin;
            public bool remotePetting;
            public bool remoteHollow;
            public byte remoteOverrideAnimKind;
            public byte remoteCorpseFlags;
            public int remoteCorpseDeaths = -1;
            public int remoteCorpseFloor = -1;
        }

        private ManualLogSource Log;
        private StreamWriter fileLog;
        private const int FileLogBufferSize = 16 * 1024;
        private const float FileLogFlushSeconds = 1f;
        private bool fileLogDirty;
        private float fileLogFlushIn = FileLogFlushSeconds;
        private bool verboseLogs = Environment.GetEnvironmentVariable("ETGM_VERBOSE_LOGS") == "1";
        private string tag = "";
        private static uint connectionGenerationCounter;

        private ConfigEntry<int> cfgListenPort;
        private ConfigEntry<int> cfgRemotePort;
        private ConfigEntry<float> cfgSendRateHz;
        private ConfigEntry<bool> cfgRemotePlayerArrivalExtrapolation;
        private ConfigEntry<bool> cfgRemotePlayout;
        private long playoutInterpolatedFrames, playoutExtrapolatedFrames, playoutLegacyFrames;
        private ConfigEntry<float> cfgLogInterval;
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

        // R12（计划 15.1）：传输边界。IP 实现是 `UdpTransport`；Steam 入口用 `SteamP2PTransport`/`SteamSocketsTransport`。
        // 主机支持 Hybrid 复合传输（Steam + 局域网 UDP 同时开放，按 PeerHandle 路由）。
        private UdpTransport udpTransport;
        private CompositeHostTransport hybridHostTransport;
        private ITransport boundReceiveTransport;
        private ITransport activeTransport
        {
            get { return boundReceiveTransport; }
            set
            {
                if (boundReceiveTransport == value) return;
                ClearDeferredDatagrams();
                boundReceiveTransport = value;
            }
        }
        private TransportKind activeTransportKind = TransportKind.None;

        internal enum TransportKind { None = 0, Udp = 1, Steam = 2, Hybrid = 3 }

        private bool UsesSteamTransport
        {
            get { return activeTransportKind == TransportKind.Steam || activeTransportKind == TransportKind.Hybrid; }
        }

        private bool UsesUdpTransport
        {
            get { return activeTransportKind == TransportKind.Udp || activeTransportKind == TransportKind.Hybrid; }
        }

        private bool IsSteamPeerHandle(PeerHandle handle)
        {
            if (!handle.IsValid) return false;
            if (activeTransportKind == TransportKind.Steam) return true;
            if (activeTransportKind == TransportKind.Hybrid && hybridHostTransport != null)
                return hybridHostTransport.GetPeerOrigin(handle) == PeerTransportOrigin.Steam;
            return false;
        }

        private PeerTransportOrigin PeerOriginOf(PeerHandle handle)
        {
            if (!handle.IsValid) return PeerTransportOrigin.Unknown;
            if (activeTransportKind == TransportKind.Steam) return PeerTransportOrigin.Steam;
            if (activeTransportKind == TransportKind.Udp) return PeerTransportOrigin.Lan;
            if (activeTransportKind == TransportKind.Hybrid && hybridHostTransport != null)
                return hybridHostTransport.GetPeerOrigin(handle);
            return handle.endpoint != null ? PeerTransportOrigin.Lan : PeerTransportOrigin.Unknown;
        }

        // The game uses Sockets unless Legacy is explicitly requested. A failed install does not select a transport.
        private static SteamBackendKind requestedSteamBackend = SteamBackendKind.Sockets;

        internal static SteamBackendKind SelectedSteamBackendKind()
        {
            return requestedSteamBackend;
        }

        // 传输能力串（metadata 的 `t=`）唯一来源：发布、目录过滤、加入后校验三处都取它。
        // 它是 Mod 自己的传输契约版本，不是 Steam SDK 的 interface version（计划 11.1）。
        internal static string ActiveSteamTransportCapability
        {
            get { return SteamTransportCapabilities.For(SelectedSteamBackendKind()); }
        }

        private static string TransportName(TransportKind kind)
        {
            if (kind == TransportKind.Hybrid)
            {
                return SelectedSteamBackendKind() == SteamBackendKind.Sockets
                    ? "hybrid(steam-sockets+udp)" : "hybrid(steam-p2p+udp)";
            }
            if (kind == TransportKind.Steam)
            {
                return SelectedSteamBackendKind() == SteamBackendKind.Sockets ? "steam-sockets" : "steam-p2p";
            }
            return kind == TransportKind.Udp ? "udp" : "none";
        }

        // R13.3（计划 16.3 第 1 条）：一局固定一种 transport。切换只在**开局前**允许，
        // 而且必须显式——没有"发失败就改走 IP"这种静默降级。
        private bool UseUdpTransport()
        {
            if (udpTransport == null) return false;
            if (steamLobby != null && steamLobby.Phase != SteamLobbyPhase.Idle
                && steamLobby.Phase != SteamLobbyPhase.Unavailable) return false;
            if (activeTransportKind == TransportKind.Udp && activeTransport == udpTransport) return true;
            if (sessionStarted || hosting || HasManualPeer)
            {
                LogBoth("Transport switch to udp refused: a session is already bound to "
                    + TransportName(activeTransportKind) + ".");
                return false;
            }
            activeTransport = udpTransport;
            activeTransportKind = TransportKind.Udp;
            return true;
        }

        private bool UseSteamTransport()
        {
            if (activeTransportKind == TransportKind.Steam && activeTransport != null
                && activeTransport == SelectedSteamTransportInstance()) return true;
            if (sessionStarted || hosting || HasManualPeer)
            {
                LogBoth("Transport switch to steam refused: a session is already bound to "
                    + TransportName(activeTransportKind) + ".");
                return false;
            }
            InstallSteamTransport();
            ITransport chosen = SelectedSteamTransportInstance();
            if (chosen == null) return false;
            activeTransport = chosen;
            activeTransportKind = TransportKind.Steam;
            return true;
        }

        // 房主默认双通道：同时开放 Steam 与局域网 UDP；若 UDP 不可用则退回纯 Steam，若 Steam 不可用则退回纯 UDP。
        private bool UseHybridHostTransport()
        {
            if (HasManualPeer) return false;
            InstallSteamTransport();
            ITransport steamBackend = SelectedSteamTransportInstance();
            bool udpReady = udpTransport != null && !listenFailed
                && udpTransport.State != TransportState.Closed
                && udpTransport.State != TransportState.Failed;
            if (steamBackend != null && udpReady)
            {
                if (activeTransportKind == TransportKind.Hybrid && hybridHostTransport != null
                    && hybridHostTransport.HasSteam && hybridHostTransport.HasUdp)
                    return true;
                hybridHostTransport = new CompositeHostTransport(udpTransport, steamBackend);
                activeTransport = hybridHostTransport;
                activeTransportKind = TransportKind.Hybrid;
                return true;
            }
            if (steamBackend != null)
            {
                activeTransport = steamBackend;
                activeTransportKind = TransportKind.Steam;
                return true;
            }
            if (udpReady)
            {
                activeTransport = udpTransport;
                activeTransportKind = TransportKind.Udp;
                return true;
            }
            return false;
        }

        // 传输是否可用。**所有调用点都问这一个**：字段非空与"链路真的能发"是两件事。
        private bool TransportReady
        {
            get
            {
                return activeTransport != null && (activeTransportKind != TransportKind.Udp || !listenFailed)
                    && activeTransport.State != TransportState.Closed
                    && activeTransport.State != TransportState.Failed;
            }
        }
        // 客户端目标对端。UDP 会话里带 endpoint（与旧行为逐字一致），Steam 会话里带真实 SteamID 映射。
        private PeerHandle manualPeer;
        private bool HasManualPeer;

        // 目标对端的设置只此两处：句柄与"有没有"必须一起改，否则 `IsClient` 与发送目标会脱节。
        private void SetManualPeer(PeerHandle handle)
        {
            if (!HasManualPeer || !manualPeer.Equals(handle)) admissionAttemptId = Guid.NewGuid();
            manualPeer = handle;
            HasManualPeer = handle.IsValid;
        }

        private void ClearManualPeer()
        {
            admissionAttemptId = Guid.Empty;
            manualPeer = default(PeerHandle);
            HasManualPeer = false;
        }

        // `-etgm-connect` 的目标：解析发生在 adapter 绑定之前，所以先存 endpoint，
        // 绑定成功后（`StartListen`）再换成句柄。少了这一步客户端会静默不发包。
        private IPEndPoint pendingConnectEndpoint;

        private void ApplyPendingConnectTarget()
        {
            if (pendingConnectEndpoint == null || udpTransport == null) return;
            PeerHandle handle = udpTransport.HandleFor(pendingConnectEndpoint);
            if (!handle.IsValid) return;
            SetManualPeer(handle);
            LogBoth("Client target set from the command line: " + ConnectionText(handle) + " (udp).");
        }

        // 连接身份的可写文本（恢复存档的"同一对端"判据）：UDP 是 ip:port，Steam 是 steam:<id>。
        // 它不是地址簿——只用来回答"这份恢复存档属于这个对端吗"。
        internal string ConnectionText(PeerHandle handle)
        {
            if (!handle.IsValid) return "";
            if (IsSteamPeerHandle(handle))
            {
                string id = SteamIdOfPeer(handle);
                if (id.Length > 0) return SteamJoinTargets.PeerPrefix + id;
            }
            return handle.endpoint == null ? "" : handle.endpoint.ToString();
        }

        internal bool ConnectionMatches(PeerHandle handle, string text)
        {
            if (!handle.IsValid || string.IsNullOrEmpty(text)) return false;
            return string.Equals(ConnectionText(handle), text, StringComparison.Ordinal);
        }

        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private int boundPort = -1;
        private LinkState link = LinkState.Idle;
        private string linkError = "";
        private bool hosting;               // host: session opened
        private byte mySlot;                // 0 = host, or unassigned client

        private bool panelOpen;
        private const string NetworkPanelInputSource = "etgm_network_panel";
        private PlayerController panelInputLockedPlayer;
        private int panelEscapeConsumedFrame = -1;
        // 版本角标在左下角时面板不能压过去（EtgMultiplayerVersionBadge.cs 的角标宽度上限约 400）。
        private const float ScreenshotPanelMaxWidth = 418f;
        private string ipField = "127.0.0.1";
        private float sinceLastRx = 999f;
        private float connectionRetryTimer;
        private int connectionRetryCount;
        private float sendAccumulator;
        private float logAccumulator;
        private LinkState lastLoggedLink;
        private int lastLoggedPeerCount = -1;
        private bool listenFailed;
        private string readyFilePath;
        private long packetsIn;
        private long packetsOut;
        // Reusable per-frame scratch buffers.  Short-lived collections were the
        // plugin's main contribution to gen0 churn, and every collection is a
        // stop-the-world pause on this engine.
        private readonly List<PeerHandle> sendTargets = new List<PeerHandle>();
        // One buffer per pass (not shared) so a future edit cannot alias two
        // live lists onto the same storage.
        private readonly List<int> scratchGoneIds = new List<int>();
        private readonly List<int> scratchDeadIds = new List<int>();
        private readonly List<int> scratchRemoveIds = new List<int>();
        private readonly List<int> scratchBossDeathIds = new List<int>();
        private readonly List<int> scratchDisplacerImageIds = new List<int>();
        // R81：主机把"已经变成同伴的存量登记"静默退役的次数（无死亡描述符/掉落/统计）。
        private long companionReplicaRetired;
        // R81：客户端收到 0x04 静默退役后收掉复制体的次数。
        private long companionReplicaRetiredClient;
        // R81：出生这一拍被创建作用域/同伴判据拒绝登记的次数。
        private long companionAdmissionSuppressed;
        // R12（计划 14.4）：这一局里权威端**原生**判定为首领的身体死掉的次数（结算面板的首领数）。
        private long bossesKilled;
        private readonly List<EnemyDeathDescriptor> scratchDeaths = new List<EnemyDeathDescriptor>();
        private readonly List<KeyValuePair<int, EnemyState>> scratchAliveEnemies =
            new List<KeyValuePair<int, EnemyState>>();
        private readonly List<KeyValuePair<int, EnemyState>> scratchChangedEnemies =
            new List<KeyValuePair<int, EnemyState>>();
        private float enemyChildPoseTimer;
        private long positionPacketsIn;
        // F3: player state packets rejected by the per-connection pose
        // sequence watermark (delayed or duplicated datagrams).
        private long stalePlayerStateRejects;
        // 用户现场"队友一直闪烁"的归因（有界计数器，见 `MsgPlayerState` 的采样处）：
        // 发出过多少条"我的身体被原生藏起来了"的包，其中多少条当时本端处于无敌帧。
        private long bodyHiddenSamples, bodyHiddenInvulnSamples;
        private byte lastSentIdentity = 255;
        private bool loggedPlayerStructure;
        private bool? lastLocalFlip;
        private Vector3 lastLocalPos = Vector3.zero;
        private bool lastLocalValid;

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

        // ----         // ---- enemy sync (v0.6.11): registration via AIActor.OnEnable ----
        private int nextEnemyId;
        // E03: how often the host refused to allocate because the ushort id space was
        // exhausted.  A refusal is an explicit error path (logged), never a wrap.
        private long enemyIdSpaceExhausted;
        private float enemySnapTimer;
        private uint enemySnapBatchSeq;
        private int lastActiveEnemySnapCount;
        private float lastStateBackpressureAt = -100f;
        private uint lastObservedDatagramLoss;
        private int unseenSnapWarnings;
        private bool spawningDummy;
        private bool currentRoomSealed;
        private long snapRxCount;
        // Enemy-snapshot delivery, counted at both ends: how many chunks the host built and
        // how many the client accepted.  Without both numbers "the client shows no enemies"
        // cannot be split into "never sent" and "sent but not accepted", and the per-type
        // PROFILE table only lists its top six types, so its silence proves nothing.
        private long snapChunksSent, snapInvalidCount;
        // Records rejected because their flag byte carried a bit this build does not define,
        // counted apart from `snapInvalidCount` (truncation, missing spawn, non-newer seq):
        // a mixed-version pair and a corrupt datagram need different explanations, and one
        // merged number cannot be split after the fact.
        private long snapUndefinedFlagCount;
        // The receive side of the same question, split the way the goop-baseline loss was
        // split: datagrams whose inner type is MsgEnemySnap that were actually read off the
        // socket, versus snapshots that reached their handler.  Equal numbers mean the wire
        // delivered them; a gap means the receive path lost them after the read.
        private long snapReadFromSocket;
        // A send that throws is a datagram the peer never sees, and the silent catch made
        // exactly that invisible.  Counted and reported once with its real reason, so
        // "the host built it" and "the peer received it" can be reconciled.
        private long sendErrors, sendAttempts;
        // R14（计划 5.2）：`SendResult` 拆开之后，`NotConnected`/`WouldBlock`/`Dropped` 不再算"发送错误"
        // ——它们分别表示"这个对端还没有可用的连接""现在塞不进去、该由调用方稍后重试""按设计丢掉（过期/不可靠）"。
        // 混进 `sendErrors` 就再也分不出"我们连不上对端"和"socket 真的出错了"。
        private long sendNotConnected, sendWouldBlock, sendDropped, sendNotAttempted;
        private readonly SteamSocketSend[] broadcastSends = new SteamSocketSend[MaxPeers];
        // `InvalidPacket`（通道没有映射 / 尺寸超限 / buffer 参数非法）是**缺陷类**读数，单独记并立即报一条。
        private long sendInvalidPackets;
        // 计划 §9.3（P3）：opcode 在策略表里**没有行** = 我们不认识这个包。它和"长度非法"分开记：
        // 长度非法说明构造错了，没有策略行说明有个 opcode 从没进过审计（或包被写歪到读不出 opcode）。
        // 稳态必须是 0 —— 一旦非零，就是"我们把一个不认识的东西交给了传输层"。
        private long sendUnknownOpcodes;
        // 接收侧同理：`Fatal` = adapter 自己不能继续；`Rejected` = 确实消费掉了一个条目但没交给业务层。
        private long receiveFatal, receiveRejected;
        // §8.3：Sockets 的批量读一次可能读走好几条，物理收包按**读出它们的那一帧**记账；
        // staging 里留到下一帧的条数必须可见，否则"读到了但没处理"会被算成丢包。
        private long receivePhys, receiveStagedFrames;
        private int receiveStaged;
        // "传输层还没起来就被要求发送"的次数（会话未开）。与 socket 发送失败分开记。
        private long packetsOutDroppedNoTransport;
        // Builds are not deliveries: BroadcastPacket walks the peer map with a liveness
        // filter, so a snapshot can be constructed, "sent" by every counter, and still reach
        // nobody.  These two numbers say which of the two happened.
        private long broadcastPeerSends, broadcastPeerSkips;
        private bool broadcastSkipLogged;
        // P3 §8.4：本地丢掉的**不可丢**数据报总量，与由此升级（断开/重同步）的次数。
        // 这两条是"有没有静默丢不可恢复事务"的唯一读数来源；稳态允许非零，但必须可见且可归因。
        private long untoleratedDrops, untoleratedDropEscalations;
        // 同一条连接累计多少个不可丢数据报被本地丢掉就升级：一次突发溢出通常就是整批
        // （基线分片/事务），再让这条连接跑下去只会产生更多空洞。
        private const uint UntoleratedDropLimit = 32;
        private readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery =
            new Dictionary<PeerHandle, Peer>();
        // P3 §8.4/§10.2：因目标连接正被 SDK 回压而**暂停加入**的新 Bulk 数量（返回 WouldBlock，
        // 调用方稍后重试；不丢包，只是不再往慢端继续加 bulk）。
        private long sendBulkPaused;
        private long enemyTickLog;
        private readonly HashSet<string> loggedDummyTypes = new HashSet<string>();
        // 已流放的本地生成实体（实例 id）：`AIActor.OnEnable` 会重复触发，位移只能叠加一次。
        private readonly HashSet<int> exiledActors = new HashSet<int>();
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
        // 条目是 `AIActorDummy` 的 guid 在复制体侧换成 `realPrefab` 的次数（原生同一处理，见 `HandleEnemySpawn`）。
        private long replicaDummyPrefabsResolved;
        // 复制体的 prefab 模板是未激活的、被我们显式激活的次数（见 `HandleEnemySpawn` 的 `replica activated`）。
        private long replicaBodiesActivated;
        // 前几只复制体的解析诊断（有界 6 条）：条目 prefab / 是否 dummy / 定义包的 realBody 位 / 包长。
        private long replicaSpawnDiag;
        // #81：`HandleEnemySpawn` 的有界接收回执（见该方法的注释）。只增计数与日志。
        private long spawnReceiveDiag;
        // 描边补建的两条失败路径（原来那只 `catch (Exception) { }` 是**空**的，静默失败 ⇒ 客户端
        // `comps=…nooutline` 时无从判断"没进分支"还是"进了但建不出来"）。
        private long replicaOutlineFailures, replicaOutlineExceptions;

        private sealed class EnemyState
        {
            public bool beamHoldActive;
            public byte wizardSpinPhase;
            public bool wizardSpinCharmed;
            public AIBeamShooter[] hostBeamHoldShooters;
            public bool hasCapturedBeam;
            public AIActor actor;
            public AIActor formActor;
            public byte formAdapter;
            public object formSource;
            public NetworkEnemyReplica replica;
            public object authoredAudioLease = new object();
            public bool deathObserved;
            public bool clientTerminal;
            public bool displacerImage;
            public bool touchDamageNeutralized;
            public bool predictedEaten;
            public Guid deathParticipant;
            public bool roomDeathRecorded;
            public string guid;
            // P6-1：动画器缓存（原来每帧每副本两次 GetComponent）。见 `ApplyEnemyBodyFrame`。
            public tk2dSpriteAnimator animator;
            // #937：每具复制体独立限流，不让同一 Tick 的其他敌人抢走纠偏机会。
            public float replicaFrameNudgeAt = -1000f;
            // P6-1：上一帧施加过的碰撞态与"是否已初置"。`Reinitialize()` 只在**状态真的变化**时调用。
            public bool collideWithOthers;
            public bool collisionPrimed;
            // R11：这一具在线上用的实体 id（尸体运动跟随按它对齐）。
            public ushort wireId;
            public int floor;
            public Vector3 prev;
            public Vector3 net;
            public float createdAt;
            public float lastPacket = -99f;
            public float positionReceivedAt = -99f;
            // P3-2：姿态记录应用到 state 的本地时间；lastPacket 保存该记录的接收时间。
            public float lastPoseAt;
            // P3-2：该复制体**收到过多少次姿态**（用于分辨“主机还在发”与“早已停发”）。
            public long poses;
            public bool flip;
            public byte clipIndex;
            public byte frameIndex;
            public bool bodyFrameRewound;
            // v3（DoD §7-3）：影子的精灵 id。主机上有些敌人的影子由**行为脚本**播动画
            // （`AttackMoveBehavior.shadowInAnim/shadowOutAnim`、`GripMasterBehavior`、
            // `GatlingGullIntroDoer`、`BloodbulonController` …，见 `decompiled/AttackMoveBehavior.cs:231/482`），
            // 复制体不跑行为 ⇒ 只跟着 prefab 的默认贴片（实测 Bullet Shark：主机 `shadow_east` sid=14、
            // 客户端恒 4）⇒ 影子形状不一样。线上带 `ShadowObject.spriteId`，接收端照抄。
            public byte shadowSprite = 255;
            public bool hittable = true;
            public bool visible = true;
            public float bodyHeight;
            public Renderer[] visibilityRenderers;
            public Renderer[] visibilityBodyRenderers;
            public readonly List<Renderer> visibilityScratch = new List<Renderer>();
            public tk2dBaseSprite visibilitySprite;
            public GameObject visibilityShadowObject;
            public Renderer visibilityOutline;
            public Renderer visibilityShadow;
            public int visibilityHierarchyCount;
            public float visibilityRefreshAt;
            public bool visibilityHasShooter;
            public bool visibilityHasGunHandController;
            public bool visibilityPrimed;
            public bool visibilityApplied;
            public Vector3 visibilityDepthPosition;
            public float visibilityDepthOffset;
            public Dictionary<Renderer, bool> visibilityChildren;
            public float clipFps;
            public float rootTimeScale = 1f;
            public bool gone;
            public bool inactive;
            public bool engaged;
            // Authority-side weapon visibility (enemy-pose flag bits 3-4, negative
            // polarity: set = the authority is not drawing it).  False means "no
            // information" as well as "not hidden", which is exactly what the
            // consumer's clip-based rule already assumed.
            public bool gunHidden;
            public bool handHidden;
            public EnemyGunPose gunPose;
            // Full snapshots and position-only corrections use separate receive watermarks.
            public uint sampleSeq;
            public bool hasSampleSeq;
            public bool wasParked;
            public float unparkedAt;
            public uint positionSeq;
            public bool hasPositionSeq;
            public Vector3 publishedPosition;
            public bool hasPublishedPosition;
            // Plan 6.2/6.3: three timestamped render samples per entity, so
            // interpolation uses the real sample spacing instead of a fixed
            // send interval.  F2: enemy snapshots run at 10Hz, so same-frame
            // backlog drains keep 100ms of source spacing between samples.
            public readonly PositionSampleHistory history = new PositionSampleHistory(1f / 60f);
            public bool hostSnapMoved;
            public Vector2 smoothVel;
            public float hostSnapSentAt = -100f;
            public short hostSnapQuantX, hostSnapQuantY;
            public byte hostSnapFlags, hostSnapClip, hostSnapFrame;
            public byte hostSnapShadow = EnemySnapWire.DefaultShadowSprite;
            public byte hostSnapBeamHold;
            public float hostSnapHeight, hostSnapClipFps;
            public float hostSnapTimeScale = EnemySnapWire.DefaultTimeScale;
            public EnemyGunPose hostSnapGunPose;
            // Host hot-path caches (zero GetComponent, zero reflection, zero GC per tick).
            public GameObject hostShadowObject;
            public tk2dBaseSprite hostShadowSprite;
            public tk2dSpriteAnimation hostClipLibrary;
            public tk2dSpriteAnimationClip hostLastClip;
            public byte hostLastClipIdx;
            public Dictionary<tk2dSpriteAnimationClip, byte> hostClipIndexMap;
            public object hostWeaponCache;
            // #207：SnakeGuy vfx 子物体的独立相位（主机 = 最后发出的采样，客机 = 最后施加的采样；
            // seq wrap-safe）。Transform/Animator/Sprite 是两端的解析缓存；x/y/z/rot/scale 是线上
            // 量化后的 last-sent/last-applied 值，也是证据里子相位行的真源。
            public uint childAnimPathHash;
            public string hostChildAnimPath;
            public AIActor childAnimActor;
            public Transform childAnimTransform;
            public tk2dSpriteAnimator childAnimAnimator;
            public tk2dBaseSprite childAnimSprite;
            public tk2dSpriteAnimationClip childAnimLastClip;
            public tk2dSpriteAnimationClip[] childAnimLastClips;
            public string childAnimLastClipName;
            public uint childAnimLastClipHash;
            public byte childAnimLastClipIndex;
            public uint childAnimSeq;
            public uint childAnimHostUtcMs;
            public uint childAnimAppliedUtcMs;
            public uint childAnimClipHash;
            public byte childAnimClipIndex;
            public byte childAnimFrame;
            public bool childAnimVisible;
            public bool childAnimPrimed;
            public int childAnimSentFrame;
            public short childAnimX, childAnimY, childAnimZ, childAnimRot, childAnimScale;
        }

        // Plain-data copy of one enemy record.  The decode phase fills these
        // before any state or Unity object is touched, so a truncated or
        // reordered datagram can never leave a half-applied pose behind.
        private sealed class EnemySample
        {
            public bool beamHoldActive;
            public int id;
            public uint seq;
            public float x;
            public float y;
            public bool flip;
            public bool hittable;
            public bool visible;
            public bool gone;
            public bool inactive;
            public bool engaged;
            // Authority-side weapon visibility (bits 3-4 of the pose flag byte).  False is
            // also what an older sender reports, and the consumer treats false as "no
            // information" - the same value it would have used before this bit existed.
            public bool gunHidden;
            public bool handHidden;
            public EnemyGunPose gunPose;
            public byte clip;
            public byte frame;
            // 影子的精灵（`MsgEnemySnap` 记录里原来那个"保留字节"，revision 67→68 起是
            // `ShadowObject.spriteId`）。255 = 权威端这一刻没有影子对象 ⇒ 接收端不动。
            public byte shadowSprite = 255;
            public float height;
            public float clipFps;
            public float rootTimeScale;
        }

        // Grow-only pool: the decode phase runs at 10Hz per entity and must not
        // allocate per datagram.
        private readonly List<EnemySample> enemySamplePool = new List<EnemySample>();

        // R10.3 (plan 13.4): the deaths the authority's own chain ran this tick, keyed by the actor's
        // instance id - the id the native call handed us - consumed by the removal sweep in the same tick.
        // Bounded and cleared with the cap: a stale entry can only waste a lookup.
        private readonly Dictionary<int, byte> hostDeathAngles = new Dictionary<int, byte>();
        private readonly Dictionary<int, int> hostDeathCauses = new Dictionary<int, int>();
        private const int MaxHostDeathRecords = 512;
        // The receiver's side of the same contract: a descriptor that arrives before its terminal waits
        // here, and one whose terminal never comes is dropped by the TTL.
        private readonly Dictionary<int, EnemyDeathDescriptor> pendingDeathDescriptors =
            new Dictionary<int, EnemyDeathDescriptor>();
        private const int MaxPendingDeathDescriptors = 256;
        private const float DeathDescriptorTtl = 5f;
        private long deathDescriptorsSent, deathDescriptorsReceived, deathDescriptorsDropped;
        // P3-1: a death descriptor is the authority's own choice of clip/direction/corpse, and it
        // used to ride one unreliable datagram with no retry - a single loss under a combat burst
        // degraded the whole death animation to the legacy order ("the animation plays half, plays
        // wrong, or vanishes").  Each descriptor datagram is therefore re-broadcast a bounded number
        // of times over a short window (redundancy, not a new protocol): a receiver that already has
        // it ignores the repeat (the descriptor map is keyed by enemy id), so the repeats only help
        // a receiver that lost the first copy.
        private struct PendingDeathResend
        {
            public byte[] packet;
            public float at;
            public int remaining;
            // W-1：死亡环条目的流序号（移除包半边不使用，恒 0）——水位补发按 `seq > terminal` 过滤。
            public uint seq;
        }
        // E7 fix (2026-09-19): most recent death descriptors. Broadcasts skip peers whose
        // `assignedSlot <= 0` or `lastRx >= PeerTimeout` (see BroadcastPacket); the case's own
        // client-kick/reset stage puts C/D exactly there. Measured under the weak-net profile:
        // B received the poison descriptor (recvTotal=1 applied=1 causePoison=1) while C/D got none.
        // A fixed number of timed repeats cannot outlast that window, so on a peer's recovery
        // handshake completion the recent descriptors are replayed once.
        private readonly List<PendingDeathResend> recentDeathDescriptors = new List<PendingDeathResend>();
        private const int RecentDeathDescriptorCapacity = 24;
        private const float RecentDeathDescriptorSeconds = 15f;
        // P3-2：**移除播报原先是单发的**（`BroadcastWorldPacket(BuildEnemyRemovalPacket(...))` 只发一次）
        // ⇒ UDP 丢一次，客户端就永久留一具活的幽灵复制体。实测 `r1-20260920-093407-080`：
        // 权威端 `enemyStates` 已无该 id（`state=none`）、客户端 `replica=alive` 且墓碑账 `buried=0`。
        // 照 E7 死亡描述符的做法，给移除也加一条**有界**重发环（每次终结最多 3 个小数据报）。
        private const int EnemyRemovalResendCount = 6;
        private const float EnemyRemovalResendInterval = 0.5f;
        private const float RecentEnemyRemovalSeconds = 10f;
        private readonly List<PendingDeathResend> pendingEnemyRemovals = new List<PendingDeathResend>();
        // 最近发过的移除包：对端重连/晚加入时按 E7 的做法补播一次（环内的包都在 TTL 内）。
        private readonly List<PendingDeathResend> recentEnemyRemovals = new List<PendingDeathResend>();
        private const int RecentEnemyRemovalCapacity = 24;
        private long enemyRemovalResendsSent;
        private int enemyRemovalSweepLogs;
        private int enemyRemoveArrivals;
        private int enemyRemovalSendLogs;
        // diag `:res`。W-1（Revision 65）后语义 = **按水位补发的次数**（P3-1 盲重发已退役）。
        private long deathDescriptorResendsSent;
        // #1447：deathDescriptorResendDeferred（:rdef）已退役——W-1 退役盲重发队列后改走 DrainDeathStreamRedelivery 水位补发，已无对应推迟分支。
        // E7: count of recovery-driven replays of recent descriptors.
        private long deathDescriptorRecoveryReplays;
        // 收到的死亡描述里带毒因位的条数：证明毒死的原因位真的到达了对端，
        // 而不是只证明收到了一条死亡。
        private long deathCausePoisonedReceived;
        // R10.3 (plan 13.5, fire row): how many received descriptors carried the corpse colour the
        // authority's own corpse path wrote (the burn death tint is the measured counterexample).
        private long deathCauseTintReceived;
        // R10.3 (plan 13.4.6): what the authority's own chain said about the corpse, per descriptor.
        // Counted on both sides: a receiving end counts what arrived (`HandleEnemyDeath`), and the
        // authority counts what it published - the two together say whether a disagreement is in the
        // decision or on the wire, which is exactly what a four-end run needs to see.
        private long deathDescriptorsCorpseNone, deathDescriptorsCorpseVisual;
        private long deathPolicyCorpseAuthoritative;
        private long deathPolicyCorpseByRegistry, deathPolicyCorpseByPrefab;
        // 尸体登记的扫描半径：尸体就落在死亡位置的原地（原生用 `actor.transform.position`），
        // 半径只用来排除同房里别的旧尸体。
        private const float CorpseScanRadius = 1.5f;
        // R10.3 (plan 13.4.1 / 13.5): what the authority's own chain really ran per death, and the status
        // the victim really carried - the two facts the terminal descriptor now publishes.
        private long deathVariantNormal, deathVariantFreeze, deathVariantShatter, deathVariantQuickShatter;
        private long deathVariantDissolve, deathStatusFrozen, deathStatusBurning, deathStatusPoisoned;
        // R10.3 (plan 13.5, fire row): how many terminals carried the corpse colour the authority's own
        // corpse path wrote (the burn death tint is the one this row's counterexample is about).
        private long deathTintCarried;
        private long deathPublishesErased, deathPublishesCorpse;
        // R10.3 (plan 13.5, explosion row): the explosion half's own accounting on the authority - how
        // many terminals carried the flag, and how many armed exploders had no effect to present (the
        // latter must never be silently claimed as "the explosion was sent").
        private long deathPublishesExplosion, deathExplosionArmedNoEffect;
        // Why a body was or was not published as erased: the assembly path's own outcomes, so a run can
        // tell "the erase hook never fired for this body" from "it fired for a different object".
        // `deathPolicyNoActor` counts the records the assembly could only honour from the record itself,
        // because the game's own erase had already destroyed the actor object by then.
        private long deathPolicyEraseHits, deathPolicyNoActor, deathEraseHookFires;
        private bool eraseHookLogged;
        // The bodies whose native removal was `AIActor.EraseFromExistence` (the dissolving path that
        // registers no corpse), recorded by the entity's own wire id - resolved in the hook, where the
        // actor is in hand.  Two earlier keyings were wrong and four-end runs showed both: Unity instance
        // ids are reused (a lingering entry marked a *fresh* body erased), and matching the actor
        // *reference* in the sweep never hit, because the entry the sweep holds is a different object than
        // the one the erase call arrives on.  Wire ids are assigned once and never reused.
        private struct ErasedEnemy
        {
            public float at;
            public bool displacerImage;
        }
        private readonly Dictionary<int, ErasedEnemy> erasedEntities = new Dictionary<int, ErasedEnemy>();
        // #205/#212：原生 `HealthHaver.FinalizeDeath` 同步跑完的死亡（没有死亡剪辑的敌人：Mouser、
        // Chicken、Snake）。`FinalizeDeath` 先触发 `OnDeath`（原生尸体在这一刻登记），紧接着
        // `Destroy(gameObject)` —— 身体在当帧末就没了，扫描只会看到一个没有 erase 记录的已销毁
        // actor，0x11 于是带不出任何描述符，客户端只能在 1.5s 尸体宽限期里继续画最后一个移动剪辑。
        // 捕获放在那个 postfix 上，由扫描在同一帧（`dead` 分支）或下一帧（空 actor 分支）取走。
        private sealed class FinalizedHostDeath
        {
            public EnemyDeathDescriptor descriptor;
            public bool manual;
            public float at;
        }
        private readonly Dictionary<int, FinalizedHostDeath> finalizedHostDeaths =
            new Dictionary<int, FinalizedHostDeath>();
        private const int MaxFinalizedHostDeaths = 512;
        private long finalizedDeathCaptures, finalizedDeathPublishes;
        private bool finalizedDeathHookLogged;
        private long deathDescriptorsApplied, deathDescriptorMisses;
        // Where the descriptor's own inputs came from: a death whose direction the host never saw (the
        // enemy was already dead when the hooks started, a non-enemy health haver, a floor change between
        // the kill and the sweep) sends AngleUnknown on purpose, and the receiver counts that path.
        private long deathAnglesRecorded, deathAnglesMissing;
        private long deathDescriptorsTombstoned;

        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        // #23 诊断开关：见副本组件循环处的说明。默认关。
        private static readonly bool replicaStrictOff =
            Environment.GetEnvironmentVariable("ETGM_REPLICA_STRICT_OFF") == "1";
        private int replicaStrictOffCount;
        private readonly PendingCreationQueue<int, byte[]> pendingEnemySpawns = new PendingCreationQueue<int, byte[]>();

        private bool IsClient
        {
            get { return HasManualPeer; }
        }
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

        private void OpenFileLog()
        {
            try
            {
                string dir = Path.Combine(Paths.PluginPath, "etgm_logs");
                Directory.CreateDirectory(dir);
                string name = "etgm_pid" + Process.GetCurrentProcess().Id + ".log";
                fileLog = new StreamWriter(Path.Combine(dir, name), false, Encoding.UTF8, FileLogBufferSize);
                Application.logMessageReceived += CaptureNativeFloorError;
            }
            catch (Exception e)
            {
                Log.LogWarning("File log unavailable: " + e.Message);
            }
        }

        private void LogBoth(string msg)
        {
            ProfileLog();
            WriteFileLog(msg, false);
            Log.LogInfo(msg);
        }

        private struct StatusLogSample
        {
            public string Text;
            public float RepeatAt;
        }

        private void LogStatusSample(ref StatusLogSample sample, string message, float now, bool canRepeat)
        {
            if (verboseLogs || !canRepeat) sample = default(StatusLogSample);
            else
            {
                if (sample.Text == message && now < sample.RepeatAt) return;
                sample.Text = message;
                sample.RepeatAt = now + 120f;
            }
            LogBoth(message);
        }

        private void LogCritical(string msg)
        {
            ProfileLog();
            WriteFileLog(msg, true);
            Log.LogError(msg);
        }

        private void WriteFileLog(string msg, bool immediate)
        {
            if (fileLog == null) return;
            try
            {
                fileLog.Write(DateTime.Now.ToString("HH:mm:ss.fff"));
                fileLog.Write(' ');
                fileLog.WriteLine(msg);
                fileLogDirty = true;
            }
            catch (IOException error) { DisableFileLog(error); }
            if (immediate) FlushFileLog();
        }

        private void TickFileLog(float dt)
        {
            if (!fileLogDirty) return;
            fileLogFlushIn -= dt;
            if (fileLogFlushIn <= 0f) FlushFileLog();
        }

        private void FlushFileLog()
        {
            if (!fileLogDirty) return;
            fileLogDirty = false;
            fileLogFlushIn = FileLogFlushSeconds;
            try { fileLog.Flush(); }
            catch (IOException error) { DisableFileLog(error); }
        }

        private void DisableFileLog(IOException error)
        {
            StreamWriter writer = fileLog;
            fileLog = null;
            fileLogDirty = false;
            try { writer.Dispose(); } catch (IOException) { }
            Log.LogWarning("File log disabled: " + error.Message);
        }

        private void CloseFileLog(string message)
        {
            WriteFileLog(message, false);
            if (fileLog == null) return;
            StreamWriter writer = fileLog;
            fileLog = null;
            fileLogDirty = false;
            try { writer.Close(); }
            catch (IOException error) { Log.LogWarning("File log close failed: " + error.Message); }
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

        private void StartListen()
        {
            int basePort = requestedListenPort > 0 ? requestedListenPort : cfgListenPort.Value;
            // An explicit command-line port is a connection contract. Do not
            // silently move it while clients are still targeting the requested
            // endpoint; config-only launches retain the bounded fallback range.
            int attempts = requestedListenPort > 0 ? 1 : 8;
            SocketError lastError = SocketError.SocketError;
            // R12（计划 15.2 第 2 条）：bind 循环搬进 `UdpTransport`，这里只消费它的结果。
            // 端口、auto-avoid 范围、就绪标记、失败语义**一律保持原样**。
            udpTransport = new UdpTransport();
            int boundPortLocal = 0;
            string bindLog = "";
            if (udpTransport.TryBind(basePort, attempts, out boundPortLocal, out lastError, out bindLog))
            {
                receiveBufferBytes = udpTransport.ReceiveBufferBytes;
                sendBufferBytes = udpTransport.SendBufferBytes;
                boundPort = boundPortLocal;
                listenFailed = false;
                // R13.3：默认传输是 UDP。Steam 房间开局时由 bridge 显式换成 Steam transport
                // （`UseSteamTransport`），**只有**在会话还没开始时才允许换。
                if (!UsesSteamTransport)
                {
                    activeTransport = udpTransport;
                    activeTransportKind = TransportKind.Udp;
                }
                ApplyPendingConnectTarget();
                ApplyPortScopedIdentity();
                if (link != LinkState.Connecting) link = LinkState.Listening;
                LogBoth(bindLog);
                try
                {
                    readyFilePath = Path.Combine(Path.Combine(Paths.PluginPath, "etgm_logs"), "udp-ready-"
                        + Process.GetCurrentProcess().Id + ".txt");
                    File.WriteAllText(readyFilePath, bindLog + Environment.NewLine + boundPortLocal);
                }
                catch (Exception e) { LogBoth("UDP ready marker failed: " + e.Message); }
                return;
            }
            if (!string.IsNullOrEmpty(bindLog)) LogBoth(bindLog);
            listenFailed = true;
            link = LinkState.Idle;
            linkError = "UDP bind failed at " + basePort + " (" + lastError + ")";
            LogCritical("UDP listen failed: " + linkError);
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

        // ---------- enemy sync methods ----------

        // static Harmony hooks (patch targets are static methods)
        public static bool FocusSkip()
        {
            return false; // never auto-pause on focus loss
        }

        public static bool ClientHasNoActiveEnemies(Dungeonator.RoomHandler __instance,
            Dungeonator.RoomHandler.ActiveEnemyType __0, ref bool __result)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null) return true;
            if (!inst.IsClient) return true; // host: run original detection
            NetworkRoom room;
            __result = inst.networkRooms.TryGetValue(NetworkRoomKey(__instance.area.basePosition), out room)
                && (__0 == Dungeonator.RoomHandler.ActiveEnemyType.RoomClear ? room.enemies > 0 : (room.flags & 4) != 0);
            return false;
        }

        public static void SealRoomPostfix(Dungeonator.RoomHandler __instance)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst != null) inst.PublishNetworkRoom(__instance);
        }

        public static void UnsealRoomPostfix(Dungeonator.RoomHandler __instance, bool __runOriginal)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (!__runOriginal || inst == null || !inst.hosting || !inst.sessionStarted) return;
            if (!__instance.IsSealed && __instance.npcSealState != RoomHandler.NPCSealState.SealAll)
                inst.SetRemoteEntryDoorSealed(__instance, false);
            inst.PublishNetworkRoom(__instance);
        }

        private void HandleRoomSeal(byte[] data)
        {
            if (IsClient && currentFloorDescriptor != null
                && (clientLoadingFloor != null || followLoadTimer >= 0f || pendingStartSeen))
            {
                hasPendingRoomSeal = true;
                pendingRoomSealed = data[6] == 1;
                return;
            }
            bool sealedNow = data[6] == 1;
            if (currentRoomSealed == sealedNow) return;
            currentRoomSealed = sealedNow;
            try
            {
                GameManager gm = GameManager.Instance;
                Dungeonator.RoomHandler room = (gm != null && gm.PrimaryPlayer != null) ? gm.PrimaryPlayer.CurrentRoom : null;
                if (room != null)
                {
                    applyingNetworkRoom = true;
                    try { if (sealedNow) room.SealRoom(); else room.UnsealRoom(); }
                    finally { applyingNetworkRoom = false; }
                }
                LogBoth("Host " + (sealedNow ? "SEALED" : "UNSEALED") + " the room - following.");
            }
            catch (Exception e) { LogBoth("room seal apply failed: " + e.Message); }
        }

        // F.130 判据（结构信号，不是"某种情况下不会发生"的假设，也不比字符串）：
        // 原生 GameManager 只有两条"我这次要回 Breach（选人界面／主菜单）"的路径，它们各自在
        // 调用 LoadNextLevel() 之前把对应标志置位：
        //   ① LoadCharacterSelect(unloadGameData, doMainMenu)（decompiled/GameManager.cs:1794-1814）
        //      置 IsReturningToBreach = true（同文件 1801/1808），再 SetNextLevelIndex(0)（1811）
        //      并调用 LoadNextLevel()（1813）。层末电梯房保存按钮走的就是这条：
        //      ElevatorDepartureController.cs:252 `DelayedLoadCharacterSelect(delay, true, true)`
        //      （同一个函数里 250 行就是 `GameManager.DoMidgameSave`）；同一入口还有 CrestDoorController.cs:133、
        //      HellDragZoneController.cs:138、SecretFloorInteractableController.cs:185、
        //      暂停菜单的原生退出 PauseMenuController.cs:562。
        //   ② ReturnToFoyer()（decompiled/GameManager.cs:1377-1401）置
        //      IsReturningToFoyerWithPlayer = true（1383）后调用 LoadNextLevel()（1400）；
        //      入口是 ElevatorDepartureController.cs:300-302 的 ReturnToFoyerWithNewInstance 分支
        //      与 FoyerGungeonDoor.cs:110。
        // 这两个标志都只在"本次 LoadNextLevel 就是回 Breach"的窗口内为真：
        //   IsReturningToBreach 只由 LoadCharacterSelect 置位，且只由 IsLoadingLevel=false 清除
        //   （GameManager.cs:423-436），而回 Breach 的装载必然经过 LoadNextLevelAsync_CR 的
        //   IsLoadingLevel = false（2102）或 LoadLevelByIndex 的（1939）；
        //   IsReturningToFoyerWithPlayer 由 Dungeon.PlacePlayerInRoom 在 Breach 里放人时清除
        //   （decompiled/Dungeonator/Dungeon.cs:1777），即同一次装载内。
        // 真正的团队换层（ExitController.cs:45、ElevatorDepartureController.cs:333 的下潜分支、
        // FoyerGungeonDoor.cs:122、Chest.cs:1123 传送、PlayerController.cs:3929 克隆死亡等）走的都是
        // "正常下一层"索引，这两个标志一次都不会为真 ⇒ 判据不会误伤换层。
        // 只读 GameManager 的两个静态标志：hook 挂在 GameManager 的实例方法上，走到这里时
        // GameManager 类型必然已初始化（且没有 GameManager 时两个标志本来就是 false），
        // 因此不需要 HasInstance 守卫；也正因为只读静态标志，这个判据可以离线断言。
        internal static string NativeBreachReturnSignal()
        {
            if (GameManager.IsReturningToBreach) return "IsReturningToBreach";
            if (GameManager.IsReturningToFoyerWithPlayer) return "IsReturningToFoyerWithPlayer";
            return null;
        }

        public static bool LoadNextLevelHook(ref bool __state)
        {
            EtgMultiplayerPlugin inst = Instance;
            // F.130：回 Breach 的那次 LoadNextLevel 不是团队换层，绝不能被接管——主机接管会起
            // 检查点屏障（四端 loading=True 永久卡死），客户端接管会把原生流程整个挡掉。
            string breachReturn = NativeBreachReturnSignal();
            if (breachReturn != null)
            {
                if (inst != null)
                {
                    if (!inst.FlushRecoveryWrites(true, true)) inst.LogBoth("Recovery Breach return flush incomplete; previous durable state retained.");
                    inst.LogBoth("LoadNextLevel passed through: native return to the Breach (" + breachReturn + ").");
                }
                return true;
            }
            if (inst != null && inst.IsClient && inst.sessionStarted && !inst.followingHostLoad) return false;
            if (inst != null && inst.IsClient && inst.coordinatedRestart && inst.clientLoadingFloor != null)
                inst.InitializeSeed(inst.clientLoadingFloor.seed);
            if (inst != null && inst.hosting && !inst.IsClient && inst.sessionStarted && inst.nativeFloorLoadDepth == 0)
            {
                if (inst.hostFloorLoading) return false;
                if (inst.TryBeginHostCheckpoint(inst.DescribeNativeDestination(null, true), true, null)) return false;
                inst.OnBeforeLoadNextLevel();
                inst.nativeFloorLoadDepth++;
                __state = true;
            }
            return true;
        }

        public static void LoadNextLevelPostfix(bool __state)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst != null)
            {
                if (__state || inst.followingHostLoad) inst.OnAfterLoadNextLevel();
            }
        }

        public static bool FoyerProcessPlayerEnteredPrefix(PlayerController p)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst != null && inst.sessionStarted && GameManager.HasInstance && GameManager.Instance != null
                && (!GameManager.Instance.IsFoyer || GameManager.Instance.IsLoadingLevel))
            {
                return false;
            }
            return true;
        }

        internal int UnlockDepartedFoyerGuns(GameManager gm, bool onlyIfLocked = false)
        {
            if (gm == null || gm.AllPlayers == null) return 0;
            int unlocked = 0;
            for (int i = 0; i < gm.AllPlayers.Length; i++)
            {
                PlayerController p = gm.AllPlayers[i];
                if (p == null || p.inventory == null) continue;
                if (onlyIfLocked && !p.inventory.ForceNoGun) continue;
                p.inventory.ForceNoGun = false;
                List<Gun> allGuns = p.inventory.AllGuns;
                Gun current = p.CurrentGun;
                if (current == null && allGuns != null && allGuns.Count > 0)
                {
                    p.inventory.ChangeGun(1, false, true);
                    current = p.CurrentGun;
                }
                if (allGuns != null)
                {
                    for (int g = 0; g < allGuns.Count; g++)
                    {
                        Gun gun = allGuns[g];
                        if (gun == null) continue;
                        bool shouldBeActive = gun == current
                            || (p.inventory.DualWielding && gun == p.CurrentSecondaryGun);
                        gun.gameObject.SetActive(shouldBeActive);
                    }
                }
                else if (current != null)
                {
                    current.gameObject.SetActive(true);
                }
                p.ProcessHandAttachment();
                p.ClearOverrideShader();
                p.AlternateCostumeLibrary = null;
                if (GameUIRoot.HasInstance && GameUIRoot.Instance != null && current != null
                    && p.healthHaver != null && !p.healthHaver.IsDead)
                {
                    GameUIRoot.Instance.UpdateGunData(p.inventory, 0, p);
                }
                unlocked++;
            }
            return unlocked;
        }

        partial void CheckClientPlayerReadyForFloorLoad(PlayerController player, ref bool ready)
        {
            if (player == null || player.inventory == null) ready = false;
        }

        partial void OnClientFloorNativeReady(GameManager gm)
        {
            BeginFadeOutSequentialPastTransitionOverlay(true);
            if (gm == null || gm.IsFoyer || gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.FOYER)
                return;
            int lateUnlocked = UnlockDepartedFoyerGuns(gm, true);
            if (lateUnlocked > 0)
                LogBoth("MIDRUN-GUN-UNLOCK: post-load ForceNoGun cleared for " + lateUnlocked + " player(s).");
        }

        // the normal exit-from-foyer flow (Foyer.OnDepartedFoyer) clears the
        // foyer flag and re-arms every player; calling LoadNextLevel directly
        // skips it, leaving guns force-disabled in the dungeon
        internal void OnAfterLoadNextLevel()
        {
            if (!sessionStarted) return;
            if (IsClient && !followingHostLoad) return;
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm == null) return;
                ClearStalePlayerSupportingPlatforms(gm, null, true);
                if (!gm.IsFoyer) return;
                gm.IsFoyer = false;
                int unlocked = UnlockDepartedFoyerGuns(gm, false);
                LogBoth("Departed foyer - guns unlocked for " + unlocked + " player(s).");
            }
            catch (Exception e) { LogBoth("DepartFoyer failed: " + e.Message); }
        }

        // R10.3 (plan 13.4.6): the erase path is recorded by *object reference* (bounded by the same TTL
        // sweep as the descriptor cache), so a body that is dissolved carries `CorpseNone` on the wire and
        // every end honours it instead of guessing from a flag nothing sets - and a reused Unity instance
        // id can never make a fresh actor look erased.
        public static void EnemyErasePrefix(AIActor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            plugin.deathEraseHookFires++;
            if (plugin.erasedEntities.Count >= 512) return;
            int wireId = plugin.EnemyIdForActor(__instance);
            // Say what the hook really saw, once per process: whether the erased actor is the one the
            // table holds is exactly what a four-end run could not tell from a match count alone.
            if (!plugin.eraseHookLogged)
            {
                plugin.eraseHookLogged = true;
                string guid = null;
                try { guid = __instance.EnemyGuid; } catch (Exception) { }
                plugin.LogBoth("erase hook: actor=" + __instance.name + " guid=" + guid
                    + " table=" + plugin.enemyStates.Count + " wireId=" + wireId
                    + " dead=" + (__instance.healthHaver != null && __instance.healthHaver.IsDead));
            }
            if (wireId < 0) return;
            EnemyState state;
            bool displacerImage = plugin.enemyStates.TryGetValue(wireId, out state)
                && IsDisplacerImage(state, __instance);
            plugin.erasedEntities[wireId] = new ErasedEnemy
            {
                at = Time.unscaledTime,
                displacerImage = displacerImage
            };
        }

        private bool? CorpseExpectedNatively(AIActor actor)
        {
            try
            {
                if (actor == null) return null;
                if (actor.CorpseObject == null || actor.StealthDeath || actor.IsFalling || actor.IsBlackPhantom) return false;
                NativeCorpsePolicy policy = actor.GetComponent<NativeCorpsePolicy>();
                if (policy != null && !policy.allowCorpse) return false;
                if (CorpseRegisteredNear(actor)) deathPolicyCorpseByRegistry++;
                else deathPolicyCorpseByPrefab++;
                return true;
            }
            catch (Exception) { return null; }
        }

        // 权威端自己的"这次死亡真的留了尸体吗"：读原生注册表里、死亡位置附近、带
        // `DebrisObject.IsCorpse` 的条目。只读，不做任何写；读不到就回答 false（调用方回退到旧策略）。
        private bool CorpseRegisteredNear(AIActor actor)
        {
            try
            {
                if (actor == null) return false;
                Vector2 at = actor.transform.position;
                List<GameObject> corpses = StaticReferenceManager.AllCorpses;
                if (corpses == null) return false;
                for (int i = 0; i < corpses.Count; i++)
                {
                    GameObject go = corpses[i];
                    if (go == null) continue;
                    if (((Vector2)go.transform.position - at).sqrMagnitude > CorpseScanRadius * CorpseScanRadius)
                        continue;
                    DebrisObject debris = go.GetComponent<DebrisObject>();
                    if (debris != null && debris.IsCorpse) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        private static byte NativeStatusFlags(AIActor actor)
        {
            byte flags = 0;
            if (actor == null) return flags;
            try { if (actor.IsFrozen) flags |= EnemyDeathProfiles.StatusFrozen; } catch (Exception) { }
            try
            {
                FieldInfo field = typeof(GameActor).GetField("m_activeEffects",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                System.Collections.IList effects = field != null
                    ? field.GetValue(actor) as System.Collections.IList : null;
                if (effects != null)
                    foreach (object entry in effects)
                    {
                        if (entry == null) continue;
                        // 火按类名（本版确有 `GameActorFireEffect`）。
                        if (entry.GetType().Name == "GameActorFireEffect")
                            flags |= EnemyDeathProfiles.StatusBurning;
                    }
            }
            catch (Exception) { }
            // 毒没有专属的 effect 类可读（本版 Effect 家族只有 Bleed / Charm / Cheese / Fire /
            // Freeze / Health / MaxHealth / Speed，毒水的 DOT 是 `GameActorHealthEffect`，抗性 None、
            // 伤害类型 None——两次实测把"按类名"和"按抗性"两个假信号都撤掉了）。可读的真实信号在
            // **角色身上**：`GameActor.CurrentGoop` 是 `HandleGoopChecks` 每帧按
            // `IsPositionInGoop(rigidbody.UnitCenter)`（要求格子 `remainingLifespan > fadePeriod`）
            // 写下的当前所在 goop 定义，而毒这份定义的身份就在它自己的 `damageTypes`
            // （实测 `Poison Goop` 的 damageTypes = Poison，见 §11.60）。死亡当帧仍站在这样的格子里，
            // 才是可归属的毒死——按定义身份读，不按名字、不按抗性猜。
            try
            {
                GoopDefinition goop = actor.CurrentGoop;
                if (goop != null && (goop.damageTypes & CoreDamageTypes.Poison) != 0)
                    flags |= EnemyDeathProfiles.StatusPoisoned;
            }
            catch (Exception) { }
            return flags;
        }

        // R10.3（计划 13.5「火死」行）：原生 `AIActor.ForceDeath` 给尸体上色的那条规则
        // （`decompiled/AIActor.cs:3085-3125`）读的是**死者身上的效果**，而镜像身上没有效果在跑，
        // 所以"这一死有没有死亡色、是什么色"只能由跑过那条链的这一端读出来送上线路。
        //   1. 只有当身体材质的 `_OverrideColor` 透明度 > 0 时才走"带色尸体"这条路（否则是素色尸体）；
        //   2. 颜色先是 `CurrentOverrideColor`；
        //   3. 死者身上任何带 `AppliesDeathTint` 的效果会用**它自己的** `DeathTintColor` 覆盖它
        //      （燃烧的死亡色是灰烬色 0.388，不是火红）。
        private static void NativeDeathTint(AIActor actor, out byte tintFlags, out Color tint)
        {
            tintFlags = 0;
            tint = new Color(1f, 1f, 1f, 0f);
            if (actor == null) return;
            try
            {
                tk2dBaseSprite sprite = actor.sprite;
                if (sprite == null || sprite.renderer == null) return;
                Material shared = sprite.renderer.sharedMaterial;
                if (shared == null || !shared.HasProperty("_OverrideColor")) return;
                if (shared.GetColor("_OverrideColor").a <= 0f) return;
                tint = actor.CurrentOverrideColor;
                tintFlags = EnemyDeathProfiles.TintDeathTint;
                FieldInfo field = typeof(GameActor).GetField("m_activeEffects",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                System.Collections.IList effects = field != null
                    ? field.GetValue(actor) as System.Collections.IList : null;
                if (effects == null) return;
                foreach (object entry in effects)
                {
                    GameActorEffect effect = entry as GameActorEffect;
                    if (effect == null || !effect.AppliesDeathTint) continue;
                    tint = effect.DeathTintColor;
                }
            }
            catch (Exception) { }
        }

        // The variant the authority's own chain ran for this death, in the game's own terms: the body's
        // `FreezeOnDeath` controller reports which branch it took, and the animation it selected says
        // which of the three freeze-family clips is the one playing.
        private static byte NativeDeathVariant(AIActor actor)
        {
            if (actor == null || actor.gameObject == null) return EnemyDeathProfiles.VariantNormal;
            FreezeOnDeath controller = null;
            try
            {
                FreezeOnDeath[] found = actor.gameObject.GetComponentsInChildren<FreezeOnDeath>(true);
                if (found != null && found.Length > 0) controller = found[0];
            }
            catch (Exception) { }
            if (controller == null) return EnemyDeathProfiles.VariantNormal;
            try
            {
                if (controller.IsDeathFrozen) return EnemyDeathProfiles.VariantFreeze;
            }
            catch (Exception) { }
            try
            {
                if (controller.IsDisintegrating) return EnemyDeathProfiles.VariantShatter;
            }
            catch (Exception) { }
            string playing = null;
            try
            {
                tk2dSpriteAnimator animator = actor.sprite != null
                    ? actor.sprite.GetComponent<tk2dSpriteAnimator>() : null;
                if (animator == null) animator = actor.GetComponentInChildren<tk2dSpriteAnimator>();
                if (animator != null && animator.CurrentClip != null) playing = animator.CurrentClip.name;
            }
            catch (Exception) { }
            if (string.IsNullOrEmpty(playing)) return EnemyDeathProfiles.VariantNormal;
            if (playing == controller.deathFreezeAnim) return EnemyDeathProfiles.VariantFreeze;
            if (playing == controller.deathShatterAnim) return EnemyDeathProfiles.VariantShatter;
            if (playing == controller.deathInstantShatterAnim) return EnemyDeathProfiles.VariantQuickShatter;
            return EnemyDeathProfiles.VariantNormal;
        }

        // The entity id this process published for an actor, found through the same table the sweep and
        // the removal path use, so the erase record and the descriptor meet on one key.
        private int EnemyIdForActor(AIActor actor)
        {
            EnemyState state;
            return TryGetEnemyStateByActor(actor, out state) ? (int)state.wireId : -1;
        }

        private void PruneErasedActors()
        {
            if (erasedEntities.Count == 0) return;
            float now = Time.unscaledTime;
            List<int> stale = null;
            foreach (KeyValuePair<int, ErasedEnemy> kv in erasedEntities)
            {
                if (now - kv.Value.at <= DeathDescriptorTtl) continue;
                if (stale == null) stale = new List<int>();
                stale.Add(kv.Key);
            }
            if (stale == null) return;
            for (int i = 0; i < stale.Count; i++) erasedEntities.Remove(stale[i]);
        }

        // #205/#212：与 `erasedEntities` 同一条 TTL 口径 —— 一条没被扫描取走的捕获只会白占一个
        // 位置，过期即丢。TTL 只覆盖同一楼层内扫描始终没再看到那具身体的残条；跨楼层不靠它，
        // 那里 id 会从 0 重新分配，整张表由 `ClearEnemies` 随 `enemyStates` 一起清空（见那处注释）。
        private void PruneFinalizedHostDeaths()
        {
            if (finalizedHostDeaths.Count == 0) return;
            float now = Time.unscaledTime;
            List<int> stale = null;
            foreach (KeyValuePair<int, FinalizedHostDeath> kv in finalizedHostDeaths)
            {
                if (now - kv.Value.at <= DeathDescriptorTtl) continue;
                if (stale == null) stale = new List<int>();
                stale.Add(kv.Key);
            }
            if (stale == null) return;
            for (int i = 0; i < stale.Count; i++) finalizedHostDeaths.Remove(stale[i]);
        }

        // #205/#212：`FinalizeDeath` 的 postfix。到这一刻 `OnDeath` 已经跑过（原生尸体已登记），
        // `Destroy` 已经请求但对象要到帧末才真的消失 —— 身体与它的组件都还在手，描述符可以在这里
        // 按与扫描完全相同的判据装配一次，而不是等扫描看到一个已销毁、又没有 erase 记录的 actor。
        public static void HealthHaverFinalizeDeathPostfix(HealthHaver __instance)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null || !inst.hosting) return;
            try { inst.CaptureFinalizedDeath(__instance); }
            catch (Exception) { }
            try { inst.CaptureNpcTutorialKill(__instance); }
            catch (Exception) { }
        }

        private void CaptureFinalizedDeath(HealthHaver health)
        {
            AIActor actor = null;
            try { actor = health != null ? health.aiActor : null; } catch (Exception) { }
            if (actor == null) return;
            // 身体留下的死亡由扫描的 `dead` 分支按今天的口径处理，不需要这条记录。
            if (health.persistsOnDeath) return;
            int id = EnemyIdForActor(actor);
            if (id < 0) return;
            // erase 路径自己已经有一条空 actor 的溶解描述符，保持原样。
            if (erasedEntities.ContainsKey(id)) return;
            if (finalizedHostDeaths.ContainsKey(id)) return;
            if (finalizedHostDeaths.Count >= MaxFinalizedHostDeaths) return;
            EnemyState state;
            if (!enemyStates.TryGetValue(id, out state) || state == null) return;
            // 同伴由扫描静默退役（那边会 `TryRetireCompanionEnemy`，那份调用带有状态变更，不在这里做）。
            if (silentRetiredEnemyIds.Contains(id) || CompanionAdmission.ActorIsCompanion(actor)) return;
            bool manual;
            EnemyDeathDescriptor descriptor = AssembleHostDeath(id, state, actor, out manual);
            FinalizedHostDeath record = new FinalizedHostDeath();
            record.descriptor = descriptor;
            record.manual = manual;
            record.at = Time.unscaledTime;
            finalizedHostDeaths[id] = record;
            finalizedDeathCaptures++;
            // 每进程说一次钩子真正看到了什么，与 erase 钩子那一行同一形态。
            if (!finalizedDeathHookLogged)
            {
                finalizedDeathHookLogged = true;
                string guid = null;
                try { guid = actor.EnemyGuid; } catch (Exception) { }
                LogBoth("finalize hook: actor=" + actor.name + " guid=" + guid
                    + " wireId=" + id + " corpsePolicy=" + descriptor.corpsePolicy);
            }
        }

        public static void HealthHaverDieHook(HealthHaver __instance, Vector2 finalDamageDirection)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null || !inst.hosting) return;
            inst.RecordDeathDirection(__instance, finalDamageDirection);
        }

        public static void HealthHaverDamageHook(HealthHaver __instance, string sourceName,
            CoreDamageTypes damageTypes, DamageCategory damageCategory)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null || !inst.hosting) return;
            if (inst.IsGhostDamage(__instance, sourceName)) return;
            inst.RecordDamageCause(__instance, damageTypes, damageCategory);
        }

        internal void RecordDeathDirection(HealthHaver health, Vector2 direction)
        {
            AIActor actor = null;
            try { actor = health != null ? health.aiActor : null; } catch { }
            if (actor == null || actor.gameObject == null) return;
            if (hostDeathAngles.Count >= MaxHostDeathRecords)
            {
                hostDeathAngles.Clear();
                hostDeathCauses.Clear();
            }
            // A lethal hit may be applied more than once (a repeat call with health already at zero
            // returns early in the native method); the last direction that reached `Die` is the one the
            // clip was selected with, so recording it again is the correct behaviour, not a conflict.
            hostDeathAngles[actor.gameObject.GetInstanceID()] =
                EnemyDeathProfiles.QuantiseAngle(direction.ToAngle());
        }

        internal void RecordDamageCause(HealthHaver health, CoreDamageTypes damageTypes,
            DamageCategory damageCategory)
        {
            AIActor actor = null;
            try { actor = health != null ? health.aiActor : null; } catch { }
            if (actor == null || actor.gameObject == null) return;
            if (hostDeathCauses.Count >= MaxHostDeathRecords) hostDeathCauses.Clear();
            hostDeathCauses[actor.gameObject.GetInstanceID()] =
                (int)damageTypes | ((int)damageCategory << 8);
        }

        public static void EnemyEnableHook(AIActor __instance)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null) return;
            inst.ObserveOldKingActor(__instance);
            inst.RenewAuthoredAudioEnemyLease(__instance);
            inst.OnEnemyEnabled(__instance);
        }

        internal void OnEnemyEnabled(AIActor actor)
        {
            if (spawningDummy) return;           // our own dummies activating
            try
            {
                // P5-5：Lord of the Jammed 是本 mod 里唯一"每端本地权威"的实体（原生
                // `SuperReaperController`）：他按原版跟随**本端**玩家、锁**本端**商店，因此客户端
                // 不能流放他、主机也不能把他登记进 `enemyStates`（那会给另外三端各造一只复制体）。
                // 这条分支只在原生 prefab 带 `AIActor` 时才会被走到（实测值见 `LOTJ-PROBE:`）；
                // 详见 `EtgMultiplayerLordOfTheJammed.cs` 的模块头。
                if (actor.GetComponent<SuperReaperController>() != null)
                {
                    NoteLordOfTheJammedActor(actor);
                    return;
                }
                // Native companion creation assigns ownership after Instantiate's OnEnable.
                if (DeferCompanionAdmission(actor)) return;
                if (CompanionAdmission.ActorIsCompanion(actor))
                {
                    companionAdmissionSuppressed++;
                    return;
                }
                if (IsClient)
                {
                    // local generation is authoritative for NOTHING on the
                    // client: freeze it, hide it, and move it far away so it
                    // can never be seen or fought. Real enemies arrive via
                    // host SPAWN events keyed by id.
                    //
                    // 只流放**一次**（实测 2026-09-22：`AIActor.OnEnable` 对同一具身体会走两次，
                    // 位移叠加成 +1000,+1000；虽然都在屏外，但按位置反查实体的路径会读到一个更离谱的
                    // 坐标）。按实例 id 记账，换层时随 `ClearEnemies` 清空。
                    int exiledInstance = actor.gameObject.GetInstanceID();
                    bool firstExile = exiledActors.Add(exiledInstance);
                    MonoBehaviour[] comps = actor.GetComponentsInChildren<MonoBehaviour>(true);
                    for (int i = 0; i < comps.Length; i++)
                    {
                        MonoBehaviour mb = comps[i];
                        if (mb is tk2dBaseSprite || mb is tk2dSpriteAnimator || mb is NativeEnemyQuarantine) continue;
                        mb.enabled = false;
                    }
                    Collider[] cols = actor.GetComponentsInChildren<Collider>(true);
                    for (int i = 0; i < cols.Length; i++) cols[i].enabled = false;
                    // Spawn places the actor after OnEnable, so exile alone cannot
                    // hide it. Guns, hands and outlines have their own renderers.
                    Renderer[] renderers = actor.GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = false;
                    NativeEnemyQuarantine quarantine = actor.GetComponent<NativeEnemyQuarantine>();
                    if (quarantine == null) quarantine = actor.gameObject.AddComponent<NativeEnemyQuarantine>();
                    quarantine.enabled = true;
                    quarantine.Suppress();
                    actor.IsGone = true;
                    if (StaticReferenceManager.AllEnemies != null)
                        StaticReferenceManager.AllEnemies.Remove(actor);
                    if (firstExile)
                    {
                        actor.transform.position += NativeEnemyExileOffset;
                        quarantine.ExileOffset += NativeEnemyExileOffset;
                    }
                    return;
                }

                string guid = EnemyResourceIdentity(actor);
                if (string.IsNullOrEmpty(guid)) return;
                // #93：金化换体先 Spawn 高级体再 Destroy 旧体（decompiled/DraGunController.cs:506,510），旧体不是战死。
                if (IsAdvancedDragunActor(actor)) MarkReplacedDragunBodiesSilentRetired(actor);
                EnemyState existing;
                if (TryGetEnemyStateByActor(actor, out existing) && existing.floor == hostFloorCounter)
                {
                    int existingId = existing.wireId;
                    TrackHostBossCandidate(existingId, existing);
                    RegisterMimicBeamOwner(existingId, existing);
                    RegisterChargeCandidate(existingId, existing);
                    RegisterEnemyLaserCandidate(existingId, existing);
                    BroadcastWorldPacket(BuildEnemyDefinition(existingId, existing));
                    return;
                }

                EnemyState st = new EnemyState();
                st.actor = actor;
                st.guid = guid;
                st.floor = hostFloorCounter;
                st.prev = st.net = actor.transform.position;
                // F5: the wire id is a ushort.  Refusing to allocate past
                // 65535 keeps the id space from silently wrapping and reusing
                // ids the clients still hold exact tombstones for.  The decision
                // itself lives in the Unity-free allocator (E03) so the boundary
                // and the no-reuse property are offline-tested.
                ushort wireId;
                if (!EntityIdAllocator.TryAllocate(ref nextEnemyId, out wireId))
                {
                    enemyIdSpaceExhausted++;
                    LogBoth("Enemy id space exhausted on floor " + hostFloorCounter
                        + "; refusing to reuse a buried id for " + guid);
                    return;
                }
                int id = wireId;
                st.wireId = wireId;
                BindEnemyState(id, st);
                TrackHostEnemyChild(id, st);
                TrackHostBossCandidate(id, st);
                RegisterMimicBeamOwner(id, st);
                RegisterChargeCandidate(id, st);
                RegisterEnemyLaserCandidate(id, st);
                NoteTransmogrifySpawnedEnemy(id, guid);
                ObserveEnemyShooter(actor);
                BroadcastWorldPacket(BuildEnemyDefinition(id, st));
            }
            catch (Exception e) { LogBoth("OnEnemyEnabled failed: " + e.Message); }
        }

        private readonly List<MonoBehaviour> enemySpawnBehaviours = new List<MonoBehaviour>();
        private readonly List<Collider> enemySpawnColliders = new List<Collider>();

        private void HandleEnemySpawn(byte[] data)
        {
            int id = BitConverter.ToUInt16(data, 6);
            int guidLen = data[8];
            if (guidLen == 0 || 9 + guidLen > data.Length) return;
            // #81：客机到底有没有收到主机的敌人出生包。主机侧实测 crawler 进了 `enemyStates`
            // （`inEnemyStates=1`），客机却始终没有那个对象；此前只有 dummy 条目会打日志，
            // 普通 guid 一律静默，无法区分「没收到包」与「收到了但被某道闸门挡掉」。
            // 有界 8 条，只读，不改任何分支。
            if (spawnReceiveDiag < 8)
            {
                spawnReceiveDiag++;
                LogBoth("SPAWN-RX id=" + id + " guid=" + EnemyGuidFromSpawnPacket(data) + " len=" + data.Length
                    + " tombstoned=" + (IsEnemyTombstoned(id) ? 1 : 0)
                    + " existing=" + (enemyStates.ContainsKey(id) ? 1 : 0)
                    + " canCreate=" + (CanCreateEnemyDummies() ? 1 : 0));
            }
            int positionOffset = 9 + guidLen;
            uint spawnSampleSequence;
            bool haveSpawnSampleSequence = TryReadEnemyDefinitionSampleSequence(data, positionOffset,
                out spawnSampleSequence);
            if (IsEnemyTombstoned(id))
            {
                pendingEnemySpawns.Remove(id);
                if (pendingEnemySpawnAt.Remove(id)) NoteClientRoomClearTerminal(id, true);
                return;
            }
            byte[] previous;
            if (enemyDefinitionsById.TryGetValue(id, out previous))
            {
                uint sequence;
                if (TryReadEnemyDefinitionSampleSequence(previous, 9 + previous[8], out sequence)
                    && (!haveSpawnSampleSequence || !IsEnemySampleNewer(spawnSampleSequence, sequence)))
                {
                    data = previous;
                    positionOffset = 9 + data[8];
                    haveSpawnSampleSequence = true;
                    spawnSampleSequence = sequence;
                }
                else if (pendingToadieEvents.ContainsKey(id)
                    && EnemyGuidFromSpawnPacket(previous) != EnemyGuidFromSpawnPacket(data)) pendingToadieEvents.Remove(id);
            }
            if (!pendingDeathDescriptors.ContainsKey(id)) enemyDefinitionsById[id] = data;
            missingEnemyIds.Remove(id);
            EnemyState existing;
            if (enemyStates.TryGetValue(id, out existing) && existing.actor != null)
            {
                pendingEnemySpawns.Remove(id);
                pendingEnemySpawnAt.Remove(id);
                pendingClientRoomClearBirths.Remove(id);
                if (haveSpawnSampleSequence)
                {
                    Vector3 spawnPosition = new Vector3(BitConverter.ToSingle(data, positionOffset),
                        BitConverter.ToSingle(data, positionOffset + 4), BitConverter.ToSingle(data, positionOffset + 8));
                    ApplyEnemySpawnDefinitionPosition(existing, spawnPosition, spawnSampleSequence);
                }
                return;
            }
            QueueEnemyDefinition(id, data);
        }

        private void QueueEnemyDefinition(int id, byte[] data)
        {
            if (pendingEnemySpawns.Set(id, data)) pendingEnemySpawnAt[id] = Time.unscaledTime;
            TrimPendingEnemySpawns();
            RegisterRoomEnemyArrival(id, data, 9 + data[8]);
        }

        private bool EnsureEnemySpawnQueued(int id)
        {
            if (pendingEnemySpawns.ContainsKey(id)) return true;
            byte[] data;
            if (!enemyDefinitionsById.TryGetValue(id, out data)) return false;
            QueueEnemyDefinition(id, data);
            return true;
        }

        private void RegisterRoomEnemyArrival(int id, byte[] data, int positionOffset)
        {
            Vector3 position;
            if (!sessionStarted || clientRoomClearEnemyRooms.ContainsKey(id) || pendingClientRoomClearBirths.ContainsKey(id)
                || !TryReadRoomClearSpawnPosition(data, positionOffset, out position)) return;
            ClientRoomClearBirthStamp stamp = CaptureClientRoomClearBirth(position);
            pendingClientRoomClearBirths.Add(id, stamp);
            if (stamp.hasRoom && CanCreateEnemyDummies())
            {
                AIActor prefab = FindLoadedEnemyRoomClearPrefab(EnemyGuidFromSpawnPacket(data));
                AIActorDummy dummy = prefab as AIActorDummy;
                if (dummy != null && data.Length > positionOffset + 12 && (data[positionOffset + 12] & 1) != 0)
                {
                    AIActor realBody = FindEnemyDummyRealBody(dummy);
                    if (realBody != null) prefab = realBody;
                }
                NoteClientRoomClearBirth(id, prefab, position);
            }
        }

        private void DrainPendingEnemySpawns()
        {
            KeyValuePair<int, byte[]> spawn;
            if (pendingClientRoomClearTerminals.Count == 0 && pendingEnemySpawns.Count == 0) return;
            if (!CanCreateEnemyDummies()) return;
            if (pendingClientRoomClearTerminals.Count != 0) DrainPendingClientRoomClearTerminals();
            // Resolve before spending the single create token. Rotate blocked templates
            // without renewing their TTL; never probe the same entry twice per pass.
            AIActor prefab;
            if (!TryPeekReadyEnemySpawn(out spawn, out prefab)) return;
            if (!workGovernor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy))
            {
                workGovernor.NoteCreateDeferred(FrameWorkGovernor.CreateClassEnemy);
                return;
            }
            workGovernor.Enter(FrameWorkGovernor.PhaseCreate, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            bool materialized = false;
            try
            {
                int id = spawn.Key;
                float spawnReceivedAt = pendingEnemySpawnAt[id];
                List<BulletKingToadieWire.Record> toadieEvents;
                if (pendingToadieEvents.TryGetValue(id, out toadieEvents)) pendingToadieEvents.Remove(id);
                pendingEnemySpawns.Remove(id);
                pendingEnemySpawnAt.Remove(id);
                materialized = MaterializeEnemySpawn(id, spawn.Value, spawnReceivedAt, toadieEvents, prefab);
            }
            finally
            {
                if (materialized || enemyStates.ContainsKey(spawn.Key)) pendingClientRoomClearBirths.Remove(spawn.Key);
                else NoteClientRoomClearTerminal(spawn.Key, true);
                workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            }
        }

        private bool TryPeekReadyEnemySpawn(out KeyValuePair<int, byte[]> spawn, out AIActor prefab)
        {
            spawn = default(KeyValuePair<int, byte[]>);
            prefab = null;
            int probes = Math.Min(16, pendingEnemySpawns.Count);
            while (probes-- > 0 && pendingEnemySpawns.TryPeek(out spawn))
            {
                if (IsEnemyTombstoned(spawn.Key))
                {
                    pendingEnemySpawns.Remove(spawn.Key);
                    pendingEnemySpawnAt.Remove(spawn.Key);
                    pendingToadieEvents.Remove(spawn.Key);
                    NoteClientRoomClearTerminal(spawn.Key, true);
                    continue;
                }
                try { prefab = ResolveEnemyResourcePrefab(EnemyGuidFromSpawnPacket(spawn.Value)); }
                catch { prefab = null; }
                byte[] currentPacket;
                if (IsEnemyTombstoned(spawn.Key)
                    || !pendingEnemySpawns.TryGetValue(spawn.Key, out currentPacket)
                    || !ReferenceEquals(currentPacket, spawn.Value))
                    continue;
                if (prefab != null) return true;
                pendingEnemySpawns.Remove(spawn.Key);
                pendingEnemySpawns.Set(spawn.Key, spawn.Value);
            }
            return false;
        }

        private bool MaterializeEnemySpawn(int id, byte[] data, float spawnReceivedAt, List<BulletKingToadieWire.Record> toadieEvents, AIActor prefab)
        {
            int guidLen = data[8];
            string guid = System.Text.Encoding.ASCII.GetString(data, 9, guidLen);
            int positionOffset = 9 + guidLen;
            bool haveSpawnPosition = data.Length >= positionOffset + 12;
            Vector3 spawnPosition = haveSpawnPosition ? new Vector3(BitConverter.ToSingle(data, positionOffset),
                BitConverter.ToSingle(data, positionOffset + 4), BitConverter.ToSingle(data, positionOffset + 8)) : Vector3.zero;
            uint spawnSampleSequence;
            bool haveSpawnSampleSequence = TryReadEnemyDefinitionSampleSequence(data, positionOffset,
                out spawnSampleSequence);


            // Preserve the dummy/body flag for existing database identities. Native four-pillar
            // children instead resolve to their own templates through EnemyResourceIdentity.
            bool hostRealBody = data.Length >= 22 + guidLen && (data[21 + guidLen] & 1) != 0;
            // 只对"条目是 dummy"这一类打（有界 6 条）——普通条目这里没有可判定性，打出来只会淹日志。
            if (prefab is AIActorDummy && replicaSpawnDiag < 6)
            {
                replicaSpawnDiag++;
                LogBoth("replica spawn diag id=" + id + " guid=" + guid
                    + " entry=" + prefab.name + " realBodyFlag=" + (hostRealBody ? 1 : 0)
                    + " len=" + data.Length + " resolved=" + prefab.name);
            }
            if (hostRealBody && prefab is AIActorDummy)
            {
                AIActorDummy dummy = (AIActorDummy)prefab;
                // 本体的 `AIActor` 可能在**子节点**上（夹具生成同一条路径就是这么兜的：先 `GetComponent`
                // 再 `GetComponentInChildren`）。少了这一步：`realActor` 为 null ⇒ 换体失败 ⇒ 客户端仍然
                // 实例化**雕像** ⇒ 雕像没有 `HealthHaver` ⇒ 原生 `GameActor.Awake → RegisterOverrideColor
                // → OnOverrideColorsChanged` 空引用（`healthHaver.bodySprites`）⇒ 复制体半初始化
                // （`active=0 / sprite=-`）⇒ 客户端看不到 Boss。实测 `run=20260923-032219-760` B 端栈：
                // `GameActor.OnOverrideColorsChanged ← GameActor.RegisterOverrideColor ← GameActor.Awake ← AIActor.Awake ← Instantiate`。
                AIActor realActor = FindEnemyDummyRealBody(dummy);
                if (realActor != null)
                {
                    prefab = realActor;
                    replicaDummyPrefabsResolved++;
                    if (replicaDummyPrefabsResolved <= 3)
                        LogBoth("replica dummy resolved guid=" + guid + " -> " + dummy.realPrefab.name);
                }
            }

            spawningDummy = true;
            GameObject go = null;
            try
            {
                go = UnityEngine.Object.Instantiate(prefab.gameObject);
                if (go != null) go.AddComponent<NetworkEnemyReplica>();
                // prefab 模板本身可能是**未激活**的（实测 Kill Pillars 的条目 `BossStatuesDummy`：
                // 客户端 `active=0 / sprite=-`，主机 `active=1 / sprite=77` ⇒ 客户端整具不可见，
                // 用户报的"客户端看不到 Boss"这一族里的一条具体成因）。主机的 AIActor 由原生生成路径
                // 激活，复制体是裸 `Instantiate` ⇒ 这里补上，只翻 GameObject 的激活位（组件与游戏状态
                // 一律不碰；可见性仍由 pose 的 `visible` 通道控制渲染器）。
                // 必须在 `spawningDummy` 窗口内做：激活会触发 `OnEnable` ⇒ 产品的 `OnEnemyEnabled`
                // 靠这个标志区分"我们自己造的复制体"与"本端本地生成的敌人"（`EtgMultiplayerMod.cs:1910`）。
                if (go != null && !go.activeSelf)
                {
                    go.SetActive(true);
                    replicaBodiesActivated++;
                    if (replicaBodiesActivated <= 3)
                        LogBoth("replica activated id=" + id + " name=" + go.name + " guid=" + guid);
                }
            }
            finally { spawningDummy = false; }
            ProfileSpawn();
            PerfEnemyReplicaSpawn();
            if (go == null)
            {
                LogBoth("SPAWN: instantiate failed for '" + guid + "'");
                return false;
            }
            go.name = "EtgmEnemy_" + id;
            // P3-2：D 端残留的最后一处分岔 —— 这具复制体是**何时**被创建的（在移除之后创建 ⇒ id 复用/重建）。
            if (id >= 20 && replicaSpawnLogs < 24)
            {
                replicaSpawnLogs++;
                LogBoth("replica spawn id=" + id + " name=" + go.name + " at=" + Time.unscaledTime.ToString("F1"));
            }
            // Born where the authority has it: a terminal that arrives before the first pose still
            // presents at the right place.  A pose that already arrived wins below - it is newer.
            if (haveSpawnPosition) go.transform.position = spawnPosition;

            // Keep sprite geometry, but never replay native AI or animation events.
            List<MonoBehaviour> comps = enemySpawnBehaviours;
            go.GetComponentsInChildren(true, comps);
            for (int i = 0; i < comps.Count; i++)
            {
                MonoBehaviour mb = comps[i];
                // 诊断开关（#23 分配归因）：ALLOC-ATTR 实测插件 Update 只占客机总分配的 0.1%~5%，
                // 剩下 95% 在插件 Update 之外。副本上唯一**还活着**的原生组件就是下面两个例外项
                // （`PlayParticleSystemDuringBossIntro` 每帧手动推进粒子、`AdditionalBraveLight`
                // 进像素光照列表），它们是客户端比主机多出来的、不受本插件 Update 计时的负载。
                // `ETGM_REPLICA_STRICT_OFF=1` 把它们也一起关掉，用来 A/B 判定"多出来的对象是不是
                // 分配/耗时的源头"。默认关，不改变正式行为。
                if (replicaStrictOff) { mb.enabled = false; replicaStrictOffCount++; continue; }
                if (mb is tk2dBaseSprite) continue;
                // 演出期光效（用户 2026-09-22 报"入场动画开始四个画面就不同步、左上角的 Boss 明显不一样"）：
                // 原生 `PlayParticleSystemDuringBossIntro` 在 `GameManager.IsBossIntro` 期间**手动推进**
                // 粒子系统（时间倍率是 0，粒子不会自己走），演出结束再 `Play()`。把它一起关掉 ⇒ 客户端
                // Boss 复制体上的那套光效永远不模拟 ⇒ 主机 Boss 亮、客户端 Boss 暗（实测量化：
                // 同一屏幕区域主机 avg=46.1/hot=620，客户端 avg=19.5/hot=0）。
                // 它只读 `GameManager.IsBossIntro`（客户端演出期同样为 true）⇒ 打开即四端同效。
                if (mb is PlayParticleSystemDuringBossIntro) continue;
                // 灯光：`AdditionalBraveLight` 在 `Start()` 里把自己注册进
                // `Pixelator.Instance.AdditionalBraveLights`（`decompiled/AdditionalBraveLight.cs:81`）——
                // 关掉它 ⇒ 复制体**不进光照列表** ⇒ 像素光照下就是一具暗剪影（用户 2026-09-22 实测：
                // "主机 Boss 模型周围有微弱的光芒，但是非主机是没有的"，截图里客户端 Boss 全黑）。
                if (mb is AdditionalBraveLight) continue;
                // #368：`tk2dSpriteAttachPoint` 在 OnEnable 订阅 SpriteChanged，按当前精灵帧的 attach point
                // 摆放子变换（decompiled/tk2dSpriteAttachPoint.cs:67-79,120）；具名 VFX 池的 anchorTransform
                // 多半就是这些子变换。关掉它 ⇒ 挂点停在生成那一帧，客机上帧事件与 0xD1 重放的 VFX 全落在
                // 旧挂点上（实测 GunNut slam：主机相对根 3.25,0.81 / 1.63,2.06 / 2.31,3.13，客机恒为 1.69,1.06）。
                // 它只摆变换、开关挂点粒子的发射，不跑 AI，也不发动画事件。
                if (mb is tk2dSpriteAttachPoint) continue;
                // #182：`PowderSkullParticleController.LateUpdate` 把「这一帧的身体位移 × VelocityFraction」
                // 加到已有粒子上（decompiled/PowderSkullParticleController.cs:35-52）。粒子系统是
                // `simulationSpace=World` + `moveWithTransform=1`，在世界空间里它**不会**跟着身体走，
                // 所以这个控制器是那套 vfx_particles 跟随身体的唯一来源；关掉它 ⇒ 客机粒子留在原地。
                // 实测（窗口 goal-20261103-i182move，身体位移 10.46 单位）：主机 pdx p5..p95 = 1.005..1.342，
                // 客机 = -1.274..2.681，抖动幅度是主机的 10 倍。
                // 它只挪粒子位置，不发射、不清除、不跑 AI、不发动画事件（`:35-52` 全文）。
                if (mb is PowderSkullParticleController) continue;
                mb.enabled = false;
            }
            // 放在组件循环**之后**：计数在循环里累加，放在前面永远是 0（本轮踩过一次）。
            if (replicaStrictOff && replicaStrictOffCount > 0 && replicaStrictOffCount <= 3)
                LogBoth("replica strict-off applied count=" + replicaStrictOffCount + " name=" + go.name);
            comps.Clear();
            go.GetComponentsInChildren(true, enemySpawnColliders);
            for (int i = 0; i < enemySpawnColliders.Count; i++) enemySpawnColliders[i].enabled = false;
            enemySpawnColliders.Clear();

            EnemyState st = new EnemyState();
            st.replica = go.GetComponent<NetworkEnemyReplica>();
            st.actor = go.GetComponent<AIActor>();
            if (st.actor == null) st.actor = go.GetComponentInChildren<AIActor>(true);
            // #612：`AIActor.Start()` 在 `forceUsesTrimmedBounds`（默认 true，`AIActor.cs:220`）下把
            // `sprite.depthUsesTrimmedBounds` 置 true（`:976-980`）。复制体关掉了 AIActor，这个副作用不会发生，
            // 于是 `UpdateZDepth` 走非 trimmed 分支：实测挑战墙狙击手两端 `HeightOffGround` 都是 7.000、
            // `IsPerpendicular` 都是 1，但 A 端 `y-z=6.750`（=7−2×0.125 的 bounds.min.y）、B 端 `y-z=7.000`。
            // 补这一位不改任何其它字段：非 trimmed 的 prefab 拿到 true 也只是把 `GetBounds().min.y` 计入，
            // 而这正是主机那一具的算法。
            if (st.actor != null && st.actor.forceUsesTrimmedBounds && st.actor.sprite != null)
                st.actor.sprite.depthUsesTrimmedBounds = true;
            // Hide newly spawned replica sprite until the first authoritative visibility/pose
            // update arrives so reinforcement ground markers appear before the enemy model.
            if (st.actor != null && st.actor.sprite != null && st.actor.sprite.renderer != null)
                st.actor.sprite.renderer.enabled = false;
            st.visible = false;
            st.bodyHeight = st.actor.sprite != null ? st.actor.sprite.HeightOffGround : 0f;
            st.guid = guid;
            st.floor = myFloor;
            st.wireId = (ushort)id;
            st.lastPoseAt = Time.unscaledTime;
            st.sampleSeq = 0;
            st.hasSampleSeq = false;
            st.positionSeq = haveSpawnSampleSequence ? spawnSampleSequence : 0;
            st.hasPositionSeq = haveSpawnSampleSequence;
            st.hittable = !sessionStarted;
            st.prev = st.net = go.transform.position;
            st.createdAt = Time.unscaledTime;
            // One real sample at the authoritative spawn point, so interpolation between it and the
            // first pose ramps from the truth instead of from the prefab origin.
            if (haveSpawnPosition)
            {
                st.positionReceivedAt = Time.unscaledTime;
                st.history.Add(spawnPosition.x, spawnPosition.y, st.positionReceivedAt,
                    st.hasPositionSeq ? st.positionSeq : 0);
            }
            BindEnemyState(id, st);
            if (pendingDeathDescriptors.ContainsKey(id))
            {
                st.replica.wireId = st.wireId;
                ApplyEnemyTerminal(st, 0L);
            }
            NoteClientRoomClearBirth(id, st.actor, haveSpawnPosition ? spawnPosition : go.transform.position);
            if (pendingTransmogrifiedIds.Remove(id) && st.actor != null)
                st.actor.IsTransmogrified = true;
            missingEnemyIds.Remove(id);
            // 状态记录可能比定义先到（新生成实体的定义晚一个往返）：建出镜像的这一刻把它落上去，
            // 否则那条记录在接收端会被丢掉，稳态状态就永远不显示（`EtgMultiplayerEnemyStatus.cs`）。
            ApplyPendingEnemyStatus(id, st.actor);
            // #240：血量读数可能比定义先到（新实体的定义晚一个往返）——建出镜像的这一刻落上去，
            // 否则这一具会一直停在 prefab 的满血值上（实测 B 端 key=33 恒 90/90 的成因之一）。
            ApplyPendingEnemyHealth(id, st.actor);
            // #207：子相位读数可能比定义先到（新实体的定义晚一个往返）——建出镜像的这一刻落上去。
            ApplyPendingEnemyChildAnim(id, st.actor);
            // #196：eyes 子相位读数可能比定义先到——建出镜像的这一刻落上去。
            ApplyPendingEnemyChildAnimation(id, st.actor);
            ApplyPendingLichCosmics();
            bool appliedPendingPose = ApplyPendingEnemyPoseAfterSpawn(id, st, go);
            if (!appliedPendingPose && IsClient && st.actor != null)
            {
                // 2026-09-26 实测：客户端"不会动的小怪贴图"。只有定义、还没收到过任何姿态的复制体
                // `visible` 默认为 true，停在出生点原样画出来；而主机从不给它发姿态（不在发布范围，
                // 原生那边可能根本没显示），它就一直静止可见。现在：没有姿态就不显示，
                // 第一帧姿态到达时由 tick 按主机的 visible 位打开。
                st.visible = false;
                ApplyEnemyVisibility(st);
            }
            if (!st.clientTerminal) ConfigureEnemyHitCollider(st);
            RestoreReplicaNativeVisuals(st);
            RestoreReplicaGlitchBeholsterVisuals(st);
            // #1: Always re-assert visibility after RestoreReplicaNativeVisuals (even when
            // appliedPendingPose == true with visible == false) so BraveOutlineSprite / ShadowObject
            // created during RestoreReplicaNativeVisuals stay hidden until host unhides the actor.
            if (IsClient && st.actor != null)
            {
                if (!appliedPendingPose) st.visible = false;
                ApplyEnemyVisibility(st);
            }
            // 多部件 Boss（Ammoconda 等）：身体节是运行时由头控制器 `Instantiate` 出来的，复制体不跑
            // 原生控制器 ⇒ 客户端只剩头。这里排一次"纯视觉补件"（见 `EtgMultiplayerReplicaParts.cs`）。
            if (IsClient) ScheduleReplicaBodyParts(st.actor);
            if (toadieEvents != null)
                foreach (BulletKingToadieWire.Record record in toadieEvents) ReplayToadieRecord(record);
            // R5 (plan 8.6): spawnReceived -> renderer/colliderReady.  Measured from
            // the spawn packet's arrival to this replica being fully usable, so a
            // long deferred spawn shows up as a long latency instead of hiding.
            enemySpawnToReadyMs = (Time.unscaledTime - spawnReceivedAt) * 1000f;
            if (enemySpawnToReadyMs > enemySpawnToReadyMaxMs) enemySpawnToReadyMaxMs = enemySpawnToReadyMs;
            LogDummyStructure(go, id, guid);
            return true;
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

        private void ApplyEnemyPresence(EnemyState state)
        {
            if (!IsClient || state == null || state.clientTerminal || state.actor == null
                || state.floor != myFloor || state.lastPacket < -50f) return;
            GameObject body = state.actor.gameObject;
            if (body != null && body.activeSelf == state.inactive)
            {
                // Keep the id/sequence while dormant; reactivation is still a replica,
                // not a new local spawn. Native AI components remain disabled.
                bool previousSpawningDummy = spawningDummy;
                spawningDummy = true;
                try { body.SetActive(!state.inactive); }
                finally { spawningDummy = previousSpawningDummy; }
                state.collisionPrimed = false;
                state.visibilityPrimed = false;
            }
            // Frozen replicas cannot run native wake-up/burrow transitions.
            // Collision-disabled is not equivalent to gone (for example, invulnerability).
            state.actor.IsGone = state.gone;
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

        private void LogDummyStructure(GameObject go, int id, string guid)
        {
            if (loggedDummyTypes.Count >= 4 || !loggedDummyTypes.Add(guid)) return;
            StringBuilder tree = new StringBuilder("dummy[" + id + "] tree guid=" + guid + ": ");
            Transform[] nodes = go.GetComponentsInChildren<Transform>(true);
            int count = Math.Min(nodes.Length, 32);
            for (int i = 0; i < count; i++)
            {
                Transform node = nodes[i];
                tree.Append(node.name).Append("<-")
                    .Append(node.parent != null ? node.parent.name : "root");
                tk2dBaseSprite sprite = node.GetComponent<tk2dBaseSprite>();
                if (sprite != null)
                    tree.Append("[sprite=").Append(sprite.spriteId)
                        .Append(",rendered=").Append(sprite.renderer != null && sprite.renderer.enabled).Append("]");
                Gun gun = node.GetComponent<Gun>();
                if (gun != null) tree.Append("[gun=").Append(gun.PickupObjectId).Append("]");
                tree.Append(" ");
            }
            if (nodes.Length > count) tree.Append("...");
            LogBoth(tree.ToString());
        }

        // P3-1: bounded redundant re-broadcast of the death descriptor datagrams sent this tick.
        // The descriptor carries the authority's own clip/direction/corpse choices; a single lost
        // datagram used to degrade the whole death to the legacy order, which is why the wrong
        // animation was "more common the harder the fight".  A receiver that already has the
        // descriptor ignores the repeat (the map is keyed by enemy id).
        private void DrainDeathDescriptorResends()
        {
            // E7: age out the recent-descriptor ring first (independent of the pending queue).
            float pruneNow = Time.unscaledTime;
            while (recentDeathDescriptors.Count > 0
                && pruneNow - recentDeathDescriptors[0].at > RecentDeathDescriptorSeconds)
                recentDeathDescriptors.RemoveAt(0);
            // W-1（Revision 65）：P3-1 的 6 次盲重发队列（`deathDescriptorResends`）已整体退役 ——
            // 死亡描述符改由**水位驱动的定向补发**：环内 seq > 该 peer 已回报 terminal 的包、
            // 最小 seq 优先（先推进前缀）、per-peer 0.5s 节流、每轮 ≤8 条（见 DeathStream.cs）。
            // 补发计数沿用 `deathDescriptorResendsSent`（diag 的 `:res` 语义从"盲发次数"变为
            // "按水位补发次数"，字段名与 diag 行不动）。
            DrainDeathStreamRedelivery(Time.unscaledTime);
        }

        // P3-2：移除环的有界重发。与死亡描述符同形：只有**真的发出**才消耗预算。
        private void DrainEnemyRemovalResends()
        {
            float pruneNow = Time.unscaledTime;
            while (recentEnemyRemovals.Count > 0
                && pruneNow - recentEnemyRemovals[0].at > RecentEnemyRemovalSeconds)
                recentEnemyRemovals.RemoveAt(0);
            if (pendingEnemyRemovals.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = pendingEnemyRemovals.Count - 1; i >= 0; i--)
            {
                PendingDeathResend resend = pendingEnemyRemovals[i];
                if (now < resend.at) continue;
                if (resend.remaining <= 0 || resend.packet == null)
                {
                    pendingEnemyRemovals.RemoveAt(i);
                    continue;
                }
                resend.at = now + EnemyRemovalResendInterval;
                if (!BroadcastWorldPacket(resend.packet))
                {
                    pendingEnemyRemovals[i] = resend;
                    continue;
                }
                enemyRemovalResendsSent++;
                resend.remaining--;
                pendingEnemyRemovals[i] = resend;
            }
        }

        // E7: queue the recent removals once for a peer that just came back.
        // W-1 之后**死亡描述符不再需要这里补播**：重连/晚加入的 peer 其水位被清
        // （`ForgetDeathAckForSlot`），主机的水位补发会把环内
        // 15s 的全部死亡按缺口重新推给它 —— 比"补播一次"更强（按缺口补，不是盲目重放）。
        // 这里只剩移除包的 E7 补播（移除包仍走 P3-2 的有界重发族，本批未迁流）。
        public void ReplayRecentDeathDescriptors()
        {
            if (recentEnemyRemovals.Count == 0) return;
            for (int i = 0; i < recentEnemyRemovals.Count; i++)
            {
                PendingDeathResend replayRemoval = new PendingDeathResend();
                replayRemoval.packet = recentEnemyRemovals[i].packet;
                replayRemoval.at = Time.unscaledTime;
                replayRemoval.remaining = 1;
                pendingEnemyRemovals.Add(replayRemoval);
            }
            deathDescriptorRecoveryReplays++;
        }

        private void ClearDeathDescriptorResends()
        {
            pendingEnemyRemovals.Clear();   // P3-2：换层/重置时与死亡环一起清
            recentEnemyRemovals.Clear();
            // W-1：死亡可靠流是楼层级 —— Death 域 namespace 整域丢弃、发送序号归 0、消费游标
            // 归 1、挂起表/水位表清空、recent 环清（见 DeathStream.cs；`ClearEnemies` 的楼层级
            // 清理路径统一走这里）。
            ClearDeathStreamState();
        }

        private void TickEnemySync(float dt)
        {
            if (hosting)
            {
                // P3-1: re-broadcast queued death descriptors a bounded number of times.
                DrainDeathDescriptorResends();
                // P3-2: 移除播报同样有界重发（否则一次丢包 = 客户端永久幽灵）。
                DrainEnemyRemovalResends();
                enemySnapTimer -= dt;
                if (enemySnapTimer <= 0f)
                {
                    BroadcastEnemySnap();
                    enemySnapTimer = SelectCurrentEnemySnapInterval();
                }
                // #203：独立子物体相位的采样/广播（本票 GUID 的 vfx/shadow 路径/挂点 + clip 名
                // + frame + 局部变换；10 Hz 与 0x10 同节拍，加法型、不改根通道）。
                BroadcastEnemySubParts();
                // #240：血量镜像的采样/快照（只读本端 `HealthHaver`，不改变任何伤害链）。
                TickEnemyHealth(dt);
                // #207：SnakeGuy vfx 子物体相位的采样（变化即发 + 30 帧心跳；不改根 0x10）。
                TickEnemyChildAnim();
                // #196：CoalGuy eyes 子物体相位的采样（10 Hz 与 0x10 同节拍；不改根 0x10）。
                TickEnemyChildAnimation();
                // #369：其余非 Boss 敌人的子动画器（clip/标志变化即发，变换隔 2 帧，15 帧心跳）。
                TickEnemyChildAnimator();
                // #370：本帧捕获的死亡附属物事实按 ≤8 条一包可靠发出。
                FlushDeathDropBatch();
                LogEnemyDeathDrop();
                // #371：形态状态（每个控制器一个适配器）低频采样，状态真正变化才发。
                TickEnemyForm();
                LogEnemyForm();
                // #368：本帧捕获的行为侧具名 VFX 播/停/清空，按 ≤32 条一包可靠发出。
                FlushEnemyVfx();
                LogEnemyVfxSummary();
            }
            else if (IsClient)
            {
                // W-1：水位回报（terminal 变化即发 + 5s 兜底）与空洞超时（超时显式越过前缀）。
                SendDeathAckIfDue();
                TickDeathStreamGap(dt);
                TickEnemyRecovery(dt);
                // #240：等定义时先存下的血量读数按寿命过期（实体一直没来的那种）。
                TickPendingEnemyHealth(dt);
                // #207：等定义时先存下的子相位记录同样按寿命过期（实体/路径一直没来的那种）。
                TickPendingEnemyChildAnim(dt);
                // #196：CoalGuy eyes 子相位的 pending 记录同样按寿命过期。
                TickPendingEnemyChildAnimation(dt);
                // #205：客机碎片事实的 pending（prefab/资源未就绪时暂存）按 6s 寿命过期。
                TickEnemyShardFx();
                // #368：具名 VFX 记录在实体到达前先排队（1.5s 寿命，按敌人保序）。
                TickEnemyVfx();
                // #369：子动画器记录在实体到达前先排队（1.5s 寿命，按 id+槽位只留最新）。
                TickEnemyChildAnimatorClient();
                // #194：炸药族子相位（0xC6）客机侧的 10 s 汇总 + 视图表修剪。
                TickEnemyChildPoseClient();
                // #370：死亡附属物记录在身体到达前先排队（6s 寿命，逐条按到达顺序重放）。
                TickEnemyDeathDrop();
                // #371：客机形态计数器的读出行（变化才打，与夹具同时标）。
                TickEnemyFormClient();
                // #371/#202：钥匙子弹离场时的 alpha 淡出是连续量，按本端帧推进。
                TickKeybulletFades();
                DrainPendingEnemySpawns();
                GameManager gm = GameManager.Instance;
                if (gm != null && !gm.IsLoadingLevel && !pendingStartSeen && followLoadTimer < 0f)
                {
                    if (!corpseShadersPrewarmed && sessionStarted && !gm.IsFoyer
                        && gm.Dungeon != null && !Dungeonator.Dungeon.IsGenerating) PrewarmCorpseShaders();
                    TickEnemyGhosts(dt);
                    TickEnemyDeathPresentations();
                }
            }
        }

        private int enemyDummiesFrame = -1;
        private RoomHandler enemyDummiesRoom;
        private List<RoomHandler> enemyDummiesRooms;
        private bool canCreateEnemyDummiesThisFrame;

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

        private bool CanCreateEnemyDummies()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || Dungeonator.Dungeon.IsGenerating) return false;
            if (gm.IsFoyer && enemyDummiesRooms != null) ClearEnemyDummiesRoomCache();
            if (!sessionStarted) return true;
            if (pendingStartSeen || followLoadTimer >= 0f || gm.IsFoyer || gm.Dungeon == null
                || gm.Dungeon.data == null || gm.PrimaryPlayer == null) return false;
            PlayerController player = gm.PrimaryPlayer;
            RoomHandler room = player.CurrentRoom;
            if (localMidRunGhostWaiting && room != null)
                return true;
            if (player.IsFalling || room == null) return false;
            List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            if (enemyDummiesFrame != Time.frameCount || room != enemyDummiesRoom || rooms != enemyDummiesRooms)
            {
                enemyDummiesFrame = Time.frameCount;
                enemyDummiesRoom = room;
                enemyDummiesRooms = rooms;
                canCreateEnemyDummiesThisFrame = rooms.Contains(room);
            }
            return canCreateEnemyDummiesThisFrame;
        }

        private void InitializeSeed(int seed)
        {
            try { OpenGenerationDiag(); }
            catch (Exception e) { LogBoth("GEN-DIAG open failed: " + e.Message); }
            try { GameManager.Instance.InitializeForRunWithSeed(seed); }
            catch (Exception e) { LogBoth("Seed init failed: " + e.Message); }
        }

        private static int DerivedSeed(int baseSeed, int floor)
        {
            return (baseSeed + floor * SeedFloorStride) & 0x7FFFFFFF;
        }

        // R2 recovery barrier (plan 3.3): the stage machine plus the provider
        // that reports whether this process has really finished installing the
        // current baseline.  R3+ register their own domains (inventory/income,
        // goop, effects, life) on the same object.
        private void BeginRecoveryBarrier(string reason, ushort floor)
        {
            WireSessionKey session = new WireSessionKey(wireSessionId, sessionEpoch);
            if (recoveryReadiness.ProviderCount == 0)
            {
                recoveryReadiness.Register(new RecoveryHandshakeProvider(RecoveryBaselineReady));
                // R3 domains: the income watermark and the live-coin set (with
                // its cut) are installed by one baseline, and each domain reports
                // its own install so "Ready" cannot be a player count or a timer.
                recoveryReadiness.Register(new IncomeDomainProvider(this, "income"));
                recoveryReadiness.Register(new IncomeDomainProvider(this, "live-coins"));
            }
            if (!session.IsValid || floor == 0)
            {
                recoveryReadiness.Suspend("waiting-floor");
                return;
            }
            recoveryReadiness.Bind(session, runId == Guid.Empty ? participantId : runId, IncomeBranch(), floor,
                localOriginBinding);
            LogBoth("Recovery barrier bound (" + reason + "): " + recoveryReadiness.Describe());
        }

        private bool RecoveryNamespaceMatches(RecoveryBaseline baseline)
        {
            return baseline.IsValid && baseline.RunId == (runId == Guid.Empty ? participantId : runId)
                && baseline.WireSessionId == wireSessionId && baseline.SessionEpoch == sessionEpoch
                && baseline.OriginBinding == localOriginBinding && baseline.BranchId == IncomeBranch()
                && baseline.Floor == (IsClient ? myFloor : hostFloorCounter);
        }

        private bool RecoveryBaselineReady(RecoveryBaseline baseline)
        {
            if (!sessionStarted || !RecoveryNamespaceMatches(baseline)) return false;
            if (!hosting) return mySlot > 0 && sinceLastRx <= 2f
                && !clientRecoveryRequired && !clientHostResumeRequired
                && !pendingStartSeen && followLoadTimer < 0f && clientLoadingFloor == null
                && ExplicitFloorRecoveryReady();
            // The host owns the authoritative state: it has no client-side
            // installation to wait for.  R3+ replace this with the per-domain
            // reports (inventory/income, world coins) of the receiving peers.
            return true;
        }

        private void TickRecoveryBarrier()
        {
            if (recoveryReadiness.Stage == RecoveryStage.Disposed) return;
            WireSessionKey session = new WireSessionKey(wireSessionId, sessionEpoch);
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (!sessionStarted || !session.IsValid || floor <= 0 || floor > ushort.MaxValue)
            {
                if (!RecoveryStage.IsFailure(recoveryReadiness.Stage))
                    recoveryReadiness.Suspend("waiting-floor");
                return;
            }
            if (!RecoveryNamespaceMatches(recoveryReadiness.Current)
                || recoveryReadiness.LastReason == "suspended:waiting-floor")
                BeginRecoveryBarrier("tick-namespace", (ushort)floor);
            if (recoveryReadiness.Stage == RecoveryStage.LoadingFloor)
            {
                RecoveryBaseline baseline = recoveryReadiness.Current;
                baseline.InventoryRevision = (uint)incomeLedger.CommitSeq;
                baseline.ContentHash = (uint)hostSeed;
                recoveryReadiness.BeginStaging(baseline);
                if (recoveryReadiness.BeginInstalling())
                    recoveryReadiness.TryPublish(baseline);
            }
            if (recoveryReadiness.Stage == RecoveryStage.CatchingUp) recoveryReadiness.Evaluate();
        }

        // Both observations start at a death in a running host session; neither needs
        // earlier actor Start events. The patches survive leaving or restarting a run.
        private static bool hostDeathHooksAttempted;

        private void EnsureHostDeathHooks()
        {
            if (hostDeathHooksAttempted) return;
            hostDeathHooksAttempted = true;
            Harmony h = new Harmony(PluginGuid);
            try { InstallDemonWallDeathCapture(h); }
            catch (Exception e) { LogBoth("DemonWall death hooks failed: " + e); }
            try { InstallEnemySpawnPositionHooks(h); }
            catch (Exception e) { LogBoth("Enemy spawn position hooks failed: " + e.Message); }
        }

        private void StartSession(bool nativeRestart = false)
        {
            EndHostCheckpoint();
            ClearHostChestCarries();
            byte startingMembers = lobbyMembers;
            GameManager gm = GameManager.Instance;
            int baseSeed = 0;
            try { if (gm != null) baseSeed = gm.CurrentRunSeed; } catch { }
            if (baseSeed == 0) baseSeed = Environment.TickCount & 0x7FFFFFFF;
            if (baseSeed <= 0) baseSeed &= 0x7FFFFFFF;

            hostSeed = baseSeed;
            sessionEpoch = NextSessionEpoch(sessionEpoch, unchecked((uint)Environment.TickCount));
            // R2: a new run is a new branch.  The wire session is ensured (a
            // host that opened its lobby before the run keeps the session it is
            // already advertising, so live peers are not invalidated mid-flight;
            // a new host process mints a new one).
            EnsureWireSession();
            runId = GameplayRunId();
            runBranchId = Guid.Empty;
            BeginRecoveryBarrier("session-start", 1);
            TickRecoveryBarrier();
            hostCommittedRecoveryJournals.Clear();
            ResetParticipantRun();
            ResetCombatSession();
            RunDifficultyRules startingRules = lockedRunDifficultyRules;
            ResetFloorDescriptors();
            if (nativeRestart)
            {
                // ResetParticipantRun rebuilt reservations from the remaining connections.
                startingMembers = LobbySeatReservationMask();
                LockRunDifficultyOnSessionStart(FoyerLobbyRules.Count(startingMembers));
            }
            else lockedRunDifficultyRules = activeFloorDifficultyRules = startingRules;
            LockOrGetFloorDifficulty(sessionEpoch, 1u);
            ClearTimedOutFloorGate();
            lobbyLoadMembers = startingMembers;
            if (FoyerLobbyRules.Count(lobbyLoadMembers) < 2) lobbyLoadMembers = 0;
            lobbyLoadDeadline = Time.unscaledTime + 120f;
            lobbyLoadStartedAt = Time.unscaledTime;
            hostFloorCounter = 0;
            ResetSharedKeysForNewRun();
            ResetBlankBossCapForNewRun();
            EnsureHostDeathHooks();
            sessionStarted = true;
            lobbyStage = 0;
            lobbyAcks = 0;
            lobbyReady = 0;
            lobbySeconds = 0;
            lobbyReadyPending = false;
            myFloor = 0;
            ResetHeartStorageSession();
            // R3: a new run starts a fresh income branch with all four wallets at
            // zero.  Only a checkpoint continuation carries a ledger forward, and
            // it does so as a *new* branch so rolled-back income cannot return.
            ResetIncomeState();
            // The host owns the branch: it starts the run's income namespace at
            // zero.  A client adopts the host's branch from the baseline instead
            // (see AcceptSessionControl), because a per-process branch would be a
            // different namespace and every commit would be refused.
            if (!IsClient) InstallLocalIncomeBaseline(0UL, 0L);
            if (gm != null && !nativeRestart)
            {
                gm.CurrentGameMode = GameManager.GameMode.NORMAL;
                gm.LastShortcutFloorLoaded = 0;
                gm.IsLoadingFirstShortcutFloor = false;
                gm.SetNextLevelIndex(1);
            }
            LogBoth("Session START. hostSeed=" + hostSeed + " - requesting first floor...");

            int seed = DerivedSeed(hostSeed, 1);
            try
            {
                if (gm != null) gm.InitializeForRunWithSeed(seed);
            }
            catch (Exception e) { LogBoth("Seed init failed: " + e.Message); }
            startLoadTimer = nativeRestart || foyerRushFrozen ? -1f : 2f;
        }

        // 2026-09-19（用户实机报"同种子但两侧地图不同"）：每次真正进入一层时，四个端各打一行
        // 布局指纹。项目里早就有 `CheckpointLayoutHash`（房间基点/尺寸/类别/名字的哈希），
        // 但它只用于主机续局校验——**从来没有在正常开局时跨端比对过**，所以这个缺陷躲过了
        // 全部四端回归。这一行让"布局是否一致"变成可 diff 的读数，而不是靠人眼比地图。
        private int floorFingerprintLogged = -1;
        private uint floorFingerprintLastHash;
        private int floorFingerprintLines;
        private int floorFingerprintRoomCount;
        private int floorFingerprintDungeonId;
        private float nextFloorFingerprintCheck;

        private void LogFloorFingerprint()
        {
            if (!sessionStarted) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null
                || gm.Dungeon.data == null || gm.Dungeon.data.rooms == null
                || gm.Dungeon.data.rooms.Count == 0) return;
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (floor <= 0) return;
            DungeonData data = gm.Dungeon.data;
            int dungeonId = gm.Dungeon.GetInstanceID();
            bool newFloor = floor != floorFingerprintLogged || dungeonId != floorFingerprintDungeonId;
            float now = Time.realtimeSinceStartup;
            if (!newFloor && (floorFingerprintLines >= 8 ||
                (data.rooms.Count == floorFingerprintRoomCount && now < nextFloorFingerprintCheck))) return;
            floorFingerprintRoomCount = data.rooms.Count;
            nextFloorFingerprintCheck = now + 2f;
            long hashHeapStart = 0L;
            long hashStart = tickSectionAllocEnabled ? TickSectionBegin(out hashHeapStart) : 0L;
            uint hash = CheckpointLayoutHash();
            if (tickSectionAllocEnabled) TickSectionEnd(TickAllocSlotCheckpointLayoutHash, hashStart, hashHeapStart);
            if (newFloor)
            {
                floorFingerprintDungeonId = dungeonId;
                floorFingerprintLogged = floor;
                floorFingerprintLines = 0;
            }
            else if (hash == floorFingerprintLastHash) return;
            floorFingerprintLastHash = hash;
            floorFingerprintLines++;
            int index = 0;
            try
            {
                FieldInfo field = AccessTools.Field(typeof(GameManager), "nextLevelIndex");
                if (field != null) index = (int)field.GetValue(gm);
            }
            catch (Exception) { }
            LogBoth("FLOOR-FINGERPRINT end=" + (IsClient ? "client" : "host") + " floor=" + floor
                + " scene=" + (currentFloorDescriptor == null ? "?" : currentFloorDescriptor.scene)
                + " seed=" + (currentFloorDescriptor == null ? 0 : currentFloorDescriptor.seed)
                + " index=" + index + " foyer=" + (gm.IsFoyer ? 1 : 0)
                + " loading=" + (IsClient ? (clientLoadingFloor != null ? 1 : 0) : (hostFloorLoading ? 1 : 0))
                + " rooms=" + gm.Dungeon.data.rooms.Count
                + " layout=" + hash.ToString("X8"));
        }

        private void TickSession(float dt)
        {
            LogFloorFingerprint();
            TickGenerationDiag();
            // 主机权威生成输入：本层快照的循环轮发（丢包靠下一圈补）。
            TickGenAuthorityBroadcast();
            // P4-1（D17）调试开关：夹具无法通过存档开 Turbo，显式打开时每帧维持该标志，
            // 让 ebs= diag 能读到带 Turbo 的有效敌人子弹速度倍率。默认关，无副作用。
            if (cfgDebugForceTurbo != null && cfgDebugForceTurbo.Value)
            {
                try
                {
                    GameStatsManager stats = GameStatsManager.Instance;
                    if (stats != null && !stats.isTurboMode)
                    {
                        stats.isTurboMode = true;
                        turboForceApplied++;
                    }
                }
                catch (Exception) { }
            }
            TickExplicitFloor(dt);            if (IsClient && currentFloorDescriptor != null) return;
            if (startLoadTimer >= 0f)
            {
                startLoadTimer = Mathf.Max(0f, startLoadTimer - dt);
                GameManager gm = GameManager.Instance;
                if (startLoadTimer <= 0f && gm != null && gm.PrimaryPlayer != null && !gm.IsLoadingLevel)
                {
                    startLoadTimer = -1f;
                    try { gm.LoadNextLevel(); }
                    catch (Exception e) { LogCritical("Start load failed: " + e); }
                }
            }
            if (followLoadTimer >= 0f)
            {
                followLoadTimer = Mathf.Max(0f, followLoadTimer - dt);
                GameManager gm = GameManager.Instance;
                if (followLoadTimer <= 0f && gm != null && gm.PrimaryPlayer != null && !gm.IsLoadingLevel)
                {
                    followLoadTimer = -1f;
                    followingHostLoad = true;
                    try { gm.LoadNextLevel(); }
                    catch (Exception e) { LogCritical("Follow load failed: " + e); }
                    finally { followingHostLoad = false; }
                }
            }

            // client: session start arrived while we were not in the foyer yet
            if (pendingStartSeen && HasManualPeer && startLoadTimer < 0f && followLoadTimer < 0f)
            {
                GameManager gm = GameManager.Instance;
                if (gm != null && gm.PrimaryPlayer != null && !gm.IsLoadingLevel)
                {
                    pendingStartSeen = false;
                    lastFollowedFloor = myFloor;
                    LogBoth("Entering foyer detected - joining floor " + myFloor + " (seed " + sessionSeedCache + ")");
                    InitializeSeed(sessionSeedCache);
                    followLoadTimer = 1.5f;
                }
            }
        }

        private void InvalidateRemoteFloorPosition()
        {
            Peer host;
            if (IsClient && remotePlayers.TryGetValue(0, out host))
            {
                host.hasPos = false;
                host.lastPacketTime = -99f;
                LogPoseAvailability(host, false, "invalidate-floor",
                    host.poseGate.Watermark.HasPoseSeq ? host.poseGate.Watermark.PoseSeq : 0u);
            }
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

        private static Vector3 InterpEnemyHistory(EnemyState state, float interval)
        {
            // Cadence compensation spaces velocity samples, not receiver age.
            // The player's independently mapped render clock stays unchanged.
            float x, y, vx, vy;
            if (state.history != null && state.history.Count >= 3
                && state.history.TrySampleFromAge(Time.unscaledTime - state.positionReceivedAt,
                    out x, out y, out vx, out vy))
                return new Vector3(x, y, state.net.z);
            return InterpEntityHistory(state.history, state.prev, state.net, state.positionReceivedAt, interval);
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

        private void BroadcastEnemySnap()
        {
            if (!TransportReady || enemyStates.Count == 0) return;

            scratchRemoveIds.Clear();
            List<int> removeIds = scratchRemoveIds;
            scratchAliveEnemies.Clear();
            List<KeyValuePair<int, EnemyState>> alive = scratchAliveEnemies;
            scratchBossDeathIds.Clear();
            List<int> removeBossDeathIds = scratchBossDeathIds;
            scratchDisplacerImageIds.Clear();
            scratchPrunedDeadIds.Clear();
            scratchDeaths.Clear();
            List<EnemyDeathDescriptor> deaths = scratchDeaths;
            int viewportCount = sessionStarted ? CollectEnemyScopeViewports() : 0;
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                if (TryRetireCompanionEnemy(kv.Key, kv.Value))
                {
                    removeIds.Add(kv.Key);
                    continue;
                }
                AIActor a = kv.Value.actor;
                if (a == null)
                {
                    FinalizedHostDeath finalized;
                    // The erase path (`AIActor.EraseFromExistence`, the game's own dissolve entry point)
                    // destroys the body itself, so this sweep usually meets it only as a null actor - and a
                    // removal with no descriptor is exactly what makes a receiver fall back to building a
                    // corpse.  The hook's record is the last evidence on this end, so the terminal
                    // descriptor is assembled here, from that record, as `CorpseNone`.
                    ErasedEnemy erased;
                    if (erasedEntities.TryGetValue(kv.Key, out erased))
                    {
                        erasedEntities.Remove(kv.Key);
                        deathPolicyEraseHits++;
                        deathPolicyNoActor++;
                        deathPublishesErased++;
                        EnemyDeathDescriptor erasedDeath = new EnemyDeathDescriptor();
                        erasedDeath.id = kv.Key;
                        erasedDeath.angle = EnemyDeathProfiles.AngleUnknown;
                        erasedDeath.cause = 0;
                        erasedDeath.category = 0;
                        erasedDeath.flags = erased.displacerImage ? EnemyDeathProfiles.FlagDisplacerImage : (byte)0;
                        erasedDeath.corpsePolicy = EnemyDeathProfiles.CorpseNone;
                        erasedDeath.causeFlags = 0;
                        erasedDeath.variant = EnemyDeathProfiles.VariantDissolve;
                        deathVariantDissolve++;
                        deaths.Add(erasedDeath);
                    }
                    // #205/#212：没有死亡剪辑的同步终局在这里才被扫描看到 —— 身体已在帧末销毁，
                    // 也没有 erase 记录。描述符是 `FinalizeDeath` 的 postfix 在身体还在时装配的，
                    // 这里取走它，这一条移除于是带上权威端自己的死亡事实。
                    else if (finalizedHostDeaths.TryGetValue(kv.Key, out finalized))
                    {
                        finalizedHostDeaths.Remove(kv.Key);
                        deaths.Add(finalized.descriptor);
                        if (finalized.manual) removeBossDeathIds.Add(kv.Key);
                        finalizedDeathPublishes++;
                    }
                    if (kv.Value.displacerImage || (deaths.Count > 0
                        && deaths[deaths.Count - 1].id == kv.Key
                        && (deaths[deaths.Count - 1].flags & EnemyDeathProfiles.FlagDisplacerImage) != 0))
                        scratchDisplacerImageIds.Add(kv.Key);
                    removeIds.Add(kv.Key);
                    continue;
                }
                bool dead = false;
                try
                {
                    HealthHaver health = a.healthHaver;
                    dead = health != null && health.IsDead;
                    if (!dead && health != null && health.HasHealthBar && !hostBossCandidates.ContainsKey(kv.Key))
                        TrackHostBossState(kv.Key, kv.Value);
                }
                catch { dead = true; }
                if (dead)
                {
                    // #205/#212：这一具的同步终局（`HealthHaver.FinalizeDeath`）已经在本帧扫描之前
                    // 跑过，描述符与它的副作用都记在捕获里 —— 这里只取走，不重装配（装配的副作用
                    // 一具只该发生一次）。走到这里说明 `Destroy` 还没到帧末生效。
                    FinalizedHostDeath finalized;
                    if (finalizedHostDeaths.TryGetValue(kv.Key, out finalized))
                    {
                        finalizedHostDeaths.Remove(kv.Key);
                        removeIds.Add(kv.Key);
                        deaths.Add(finalized.descriptor);
                        if (finalized.manual) removeBossDeathIds.Add(kv.Key);
                        finalizedDeathPublishes++;
                    }
                    else
                    {
                        bool manual;
                        EnemyDeathDescriptor death = AssembleHostDeath(kv.Key, kv.Value, a, out manual);
                        removeIds.Add(kv.Key);
                        if (manual) removeBossDeathIds.Add(kv.Key);
                        deaths.Add(death);
                    }
                    if (IsDisplacerImage(kv.Value, a)) scratchDisplacerImageIds.Add(kv.Key);
                    // #94：死亡到移除之间，主机还会让尸体继续移动（`IsDead` 之后
                    // `AIActor` 仍写 `m_knockbackVelocity`，#412 量到 5.3 单位）。
                    // 快照只发 `alive`，所以客机永远收不到那一帧 —— 尸体会停在死亡瞬间。
                    // 快照在移除包之前发（见本函数末尾），这一具于是能带出最后一帧位置。
                    // `a.transform` 在对象已销毁时会抛，快照构建没有保护，所以这里先确认还能读。
                    try { Vector3 last = a.transform.position; kv.Value.hostSnapSentAt = -100f; alive.Add(kv); }
                    catch (Exception) { }
                }
                else
                {
                    AIActor live = kv.Value != null ? kv.Value.actor : null;
                    if (kv.Value == null || live == null || live.gameObject == null)
                    {
                        // P3-2 根因：Unity 对象被销毁后 C# 引用仍非 null，旧判据把它当“活体”
                        // ⇒ 主机一直为该 id 发姿态 ⇒ 客户端永远判不出陈旧（幽灵敌人）。
                        scratchPrunedDeadIds.Add(kv.Key);
                        continue;
                    }
                    if (ShouldSyncEnemy(kv.Value, viewportCount)) alive.Add(kv);
                }
            }
            for (int i = 0; i < scratchPrunedDeadIds.Count; i++)
            {
                int prunedId = scratchPrunedDeadIds[i];
                EnemyState pruned;
                if (enemyStates.TryGetValue(prunedId, out pruned) && pruned != null && pruned.displacerImage)
                    scratchDisplacerImageIds.Add(prunedId);
                if (RemoveEnemyState(prunedId)) hostDeadReplicaPruned++;
                if (!removeIds.Contains(prunedId)) removeIds.Add(prunedId);
                BuryEnemyId(prunedId);
            }
            if (scratchPrunedDeadIds.Count > 0) scratchPrunedDeadIds.Clear();
            for (int i = 0; i < removeIds.Count; i++)
            {
                // R5 (plan 8.2.3): the host captured the guid on the client path
                // but not on its own removal sweep, so it could not answer a
                // directed descriptor request for an owner it had removed
                // itself.  Capture before the state disappears.
                EnemyState removed;
                if (enemyStates.TryGetValue(removeIds[i], out removed) && !string.IsNullOrEmpty(removed.guid))
                    RememberDeadEnemyGuid(removeIds[i], removed.guid);
                RemoveEnemyState(removeIds[i]);
                hostEnemyChildAnimCandidates.Remove(removeIds[i]);
                RemoveHostBossCandidate(removeIds[i]);
            }

            // [6]=count, then 3B/entry: 2B id + 1B flags (bit0 = manual
            // death-show enemy, the client replays its native death show).
            // Built by the one shared constructor so this and the ENEMY
            // request compensation reply can never drift apart again.
            // The descriptors go out first, in the same tick as the terminals they belong to: a receiver
            // that has the descriptor when the terminal arrives presents the authority's own death, and one
            // that does not falls back to the legacy order and counts it.
            // W-7（2026-09-22，本批同一改动面顺手修）：这里原来按 `/ 9` 估记录数 —— 那是 Rev 45
            // 之前 9 字节记录时代的遗留；记录自 Rev 54 起是 14 字节 ⇒ 单包容量被高估 56%，
            // 一波 ≥83 条死亡就会组出超过 `MaxInnerPayload` 的数据报（信封层整包拒 ⇒ 描述符静默丢）。
            // 按真实记录尺寸 + 包尾 4 字节（W-1 起包尾带流序号）算。
            int maxDeathRecords = (WireProtocol.MaxInnerPayload - DeathStreamWire.DeathHeaderSize
                - DeathStreamWire.StreamSeqSize) / EnemyDeathProfiles.WireRecordSize;
            for (int start = 0; start < deaths.Count; start += maxDeathRecords)
            {
                int count = Math.Min(maxDeathRecords, deaths.Count - start);
                uint deathStreamSeqValue = NextDeathStreamSeq();
                byte[] deathDatagram = BuildEnemyDeathPacket(deaths, start, count, deathStreamSeqValue);
                BroadcastWorldPacket(deathDatagram);
                deathDescriptorsSent += count;
                // W-1：入 recent 环（带 seq，供按水位定向补发）。P3-1 的 6 次盲重发队列已退役 ——
                // 送达由"初始广播 + 环内按缺口补发 + 客户端按序消费"共同保证。
                if (deathDatagram != null)
                {
                    PendingDeathResend recent = new PendingDeathResend();
                    recent.packet = deathDatagram;
                    recent.at = Time.unscaledTime;
                    recent.remaining = 1;
                    recent.seq = deathStreamSeqValue;
                    recentDeathDescriptors.Add(recent);
                    if (recentDeathDescriptors.Count > RecentDeathDescriptorCapacity)
                        recentDeathDescriptors.RemoveAt(0);
                }
            }
            // #94：快照必须**先于**描述符与移除包发出。这一帧的 `alive` 里包含刚判死的那几具
            // （见上面 dead 分支），客机要先把它们的最终位置记进 `EnemyState`，才能让尸体停对地方；
            // 一旦移除包先到，客机会为这个 id 建墓碑，之后所有快照都被 `IsEnemyTombstoned` 丢弃。
            lastActiveEnemySnapCount = alive.Count;
            scratchChangedEnemies.Clear();
            SampleAndFilterEnemySnapshots(alive, scratchChangedEnemies);
            int snapStart = 0;
            while (snapStart < scratchChangedEnemies.Count)
            {
                int count = PackEnemySnapshotChunkCount(scratchChangedEnemies, snapStart);
                BroadcastEnemySnapshotChunk(scratchChangedEnemies, snapStart, count);
                snapStart += count;
            }

            for (int start = 0; start < removeIds.Count; start += 255)
            {
                int count = Math.Min(255, removeIds.Count - start);
                byte[] removalPacket = BuildEnemyRemovalPacket(removeIds, start, count, removeBossDeathIds,
                    scratchDisplacerImageIds);

                BroadcastWorldPacket(removalPacket);
                // P3-2：登记一次有界重发（与死亡描述符同一条环的形状）。
                PendingDeathResend removalResend = new PendingDeathResend();
                removalResend.packet = removalPacket;
                removalResend.at = Time.unscaledTime + EnemyRemovalResendInterval;
                removalResend.remaining = EnemyRemovalResendCount;
                pendingEnemyRemovals.Add(removalResend);
                if (pendingEnemyRemovals.Count > RecentEnemyRemovalCapacity)
                    pendingEnemyRemovals.RemoveAt(0);
                PendingDeathResend recentRemoval = new PendingDeathResend();
                recentRemoval.packet = removalPacket;
                recentRemoval.at = Time.unscaledTime;
                recentRemoval.remaining = 0;
                recentEnemyRemovals.Add(recentRemoval);
                if (recentEnemyRemovals.Count > RecentEnemyRemovalCapacity)
                    recentEnemyRemovals.RemoveAt(0);
            }

            if (Time.unscaledTime >= enemyChildPoseTimer)
            {
                enemyChildPoseTimer = Time.unscaledTime + EnemyChildPoseInterval;
                BroadcastEnemyChildPose(alive);
            }
        }

        private uint NextEnemySnapSeq()
        {
            enemySnapBatchSeq++;
            if (enemySnapBatchSeq == 0u) enemySnapBatchSeq = 1u;
            return enemySnapBatchSeq;
        }

        private float SelectCurrentEnemySnapInterval()
        {
            float now = Time.unscaledTime;
            bool peerCongested = false;
            uint totalLoss = 0u;
            SteamSocketsTransport sockets = activeTransport as SteamSocketsTransport;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
            {
                Peer peer = kv.Value;
                if (peer == null || peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout) continue;
                if (sockets != null && sockets.IsPeerCongested(kv.Key)) peerCongested = true;
                if (peer.hasDatagramBaseline) totalLoss += DatagramLossOf(peer);
            }
            if (totalLoss > lastObservedDatagramLoss)
            {
                lastObservedDatagramLoss = totalLoss;
                lastStateBackpressureAt = now;
            }
            else if (totalLoss < lastObservedDatagramLoss)
            {
                lastObservedDatagramLoss = totalLoss;
            }
            return EnemySnapRatePolicy.SelectInterval(lastActiveEnemySnapCount, now, lastStateBackpressureAt, peerCongested);
        }

        private static byte ResolveHostClipIndex(EnemyState state, tk2dSpriteAnimation library, tk2dSpriteAnimationClip currentClip)
        {
            if (ReferenceEquals(library, state.hostClipLibrary) && ReferenceEquals(currentClip, state.hostLastClip))
                return state.hostLastClipIdx;
            if (!ReferenceEquals(library, state.hostClipLibrary))
            {
                state.hostClipLibrary = library;
                state.hostLastClip = null;
                state.hostLastClipIdx = 0;
                if (state.hostClipIndexMap == null)
                    state.hostClipIndexMap = new Dictionary<tk2dSpriteAnimationClip, byte>(32);
                else
                    state.hostClipIndexMap.Clear();
                tk2dSpriteAnimationClip[] clips = library.clips;
                int limit = clips.Length < 256 ? clips.Length : 256;
                for (int k = 0; k < limit; k++)
                {
                    tk2dSpriteAnimationClip c = clips[k];
                    if (c != null && !state.hostClipIndexMap.ContainsKey(c))
                        state.hostClipIndexMap[c] = (byte)k;
                }
            }
            byte idx;
            if (!state.hostClipIndexMap.TryGetValue(currentClip, out idx)) idx = 0;
            state.hostLastClip = currentClip;
            state.hostLastClipIdx = idx;
            return idx;
        }

        private static int PackEnemySnapshotChunkCount(List<KeyValuePair<int, EnemyState>> alive, int start)
        {
            int bytes = EnemySnapWire.HeaderSize;
            int count = 0;
            int maxCount = Math.Min(255, alive.Count - start);
            for (int i = 0; i < maxCount; i++)
            {
                EnemyState state = alive[start + i].Value;
                int recSize = EnemySnapWire.RecordSizeFor(state.hostSnapShadow, state.hostSnapHeight,
                    state.hostSnapGunPose, state.hostSnapBeamHold, state.hostSnapClipFps, state.hostSnapTimeScale);
                if (count > 0 && bytes + recSize > WireProtocol.MaxInnerPayload) break;
                bytes += recSize;
                count++;
            }
            return count;
        }

        private void SampleAndFilterEnemySnapshots(List<KeyValuePair<int, EnemyState>> alive,
            List<KeyValuePair<int, EnemyState>> changed)
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < alive.Count; i++)
            {
                EnemyState state = alive[i].Value;
                AIActor a = state.actor;
                Vector3 p = a.transform.position;
                short qx = (short)Mathf.Clamp(Mathf.Round(p.x * 16f), -32000f, 32000f);
                short qy = (short)Mathf.Clamp(Mathf.Round(p.y * 16f), -32000f, 32000f);
                bool flip = false;
                try { flip = a.sprite != null && a.sprite.FlipX; } catch { }
                byte clipIdx = 0, frameIdx = 255;
                float clipFps = 0f;
                try
                {
                    tk2dSpriteAnimator pa = state.animator;
                    if (pa == null || pa.gameObject != a.gameObject)
                    {
                        pa = a.GetComponent<tk2dSpriteAnimator>();
                        if (pa == null) pa = a.GetComponentInChildren<tk2dSpriteAnimator>();
                        state.animator = pa;
                    }
                    if (pa != null && pa.CurrentClip != null && pa.Library != null && pa.Library.clips != null)
                    {
                        clipIdx = ResolveHostClipIndex(state, pa.Library, pa.CurrentClip);
                        frameIdx = (byte)Mathf.Clamp(pa.CurrentFrame, 0, 255);
                        clipFps = pa.ClipFps;
                    }
                }
                catch { }
                bool inactive = !a.gameObject.activeInHierarchy;
                bool hittable = !inactive && a.specRigidbody != null && a.specRigidbody.enabled
                    && a.specRigidbody.CollideWithOthers && !a.IsGone;
                bool visible = a.sprite != null && a.sprite.renderer != null
                    && a.sprite.renderer.enabled && a.sprite.gameObject.activeInHierarchy;
                bool gunDrawn, handDrawn;
                EnemyGunPose weaponPose = SampleAuthorityWeaponRenderBits(state, a, out gunDrawn, out handDrawn);
                byte snapFlags = (byte)((flip ? 1 : 0) | (hittable ? 2 : 0) | (visible ? 4 : 0)
                    | (gunDrawn ? 0 : EnemySnapFlagGunHidden) | (handDrawn ? 0 : EnemySnapFlagHandHidden)
                    | (a.IsGone ? EnemySnapFlagGone : 0) | (inactive ? EnemySnapFlagInactive : 0)
                    | (a.HasBeenEngaged ? EnemySnapFlagEngaged : 0));
                byte shadowSprite = EnemySnapWire.DefaultShadowSprite;
                try
                {
                    GameObject shadowObj = a.ShadowObject;
                    if (shadowObj != state.hostShadowObject)
                    {
                        state.hostShadowObject = shadowObj;
                        state.hostShadowSprite = shadowObj != null ? shadowObj.GetComponent<tk2dBaseSprite>() : null;
                    }
                    tk2dBaseSprite shadowSpriteObj = state.hostShadowSprite;
                    if (shadowSpriteObj != null) shadowSprite = (byte)Mathf.Clamp(shadowSpriteObj.spriteId, 0, 254);
                }
                catch { }
                float height = a.sprite != null ? a.sprite.HeightOffGround : 0f;
                byte beamHold = SampleEnemyBeamHoldActive(state) ? (byte)1 : (byte)0;
                float timeScale = a.LocalTimeScale;

                bool posMoved = qx != state.hostSnapQuantX || qy != state.hostSnapQuantY;
                bool dirty = EnemySnapWire.ShouldMarkDirty(
                    state.hasPublishedPosition, now, state.hostSnapSentAt, EnemyIdleRefreshInterval,
                    posMoved, state.hostSnapMoved,
                    snapFlags, state.hostSnapFlags,
                    clipIdx, state.hostSnapClip,
                    frameIdx, state.hostSnapFrame,
                    shadowSprite, state.hostSnapShadow,
                    beamHold, state.hostSnapBeamHold,
                    height, state.hostSnapHeight,
                    clipFps, state.hostSnapClipFps,
                    timeScale, state.hostSnapTimeScale,
                    weaponPose, state.hostSnapGunPose);
                if (!dirty) continue;

                state.hostSnapSentAt = now;
                state.hostSnapMoved = posMoved;
                state.hostSnapQuantX = qx;
                state.hostSnapQuantY = qy;
                state.hostSnapFlags = snapFlags;
                state.hostSnapClip = clipIdx;
                state.hostSnapFrame = frameIdx;
                state.hostSnapShadow = shadowSprite;
                state.hostSnapBeamHold = beamHold;
                state.hostSnapHeight = height;
                state.hostSnapClipFps = clipFps;
                state.hostSnapTimeScale = timeScale;
                state.hostSnapGunPose = weaponPose;
                state.publishedPosition = p;
                state.hasPublishedPosition = true;
                changed.Add(alive[i]);
            }
        }

        // #205/#212：扫描 `dead` 分支（以及 `FinalizeDeath` 的 postfix）共用的描述符装配。装配带着
        // 副作用 —— 首领孩子的保留、房间击杀账、碎片/骨屑/VFX 的登记、尸体认领、以及各条计数 —— 所以
        // 一具身体只经过这里一次：同步终局的捕获在身体还在时装配，扫描只取走成品，不重跑。
        private EnemyDeathDescriptor AssembleHostDeath(int id, EnemyState state, AIActor a, out bool manual)
        {
            if (!erasedEntities.ContainsKey(id)) RetainBossChildrenForDeath(id, a, false);
            if (a == null) deathPolicyNoActor++;
            // R12（计划 14.4 的"首领数"）：`HealthHaver.IsBoss` 是原生自己的判据
            // （`bossHealthBar != BossBarType.None`），一具身体只会从这里走一次。
            bool wasBoss = false;
            try { wasBoss = a != null && a.healthHaver != null && a.healthHaver.IsBoss; }
            catch { wasBoss = false; }
            if (wasBoss) bossesKilled++;
            // R11（计划 14.4 的"房间"页签）：这一具身体死在哪个房间，就把那次击杀记在那个
            // 房间的账上（首领另记一笔）。权威端在这里已经握着身体与它的 `ParentRoom`。
            if (a != null) RecordEnemyRoomDeath(state, a.healthHaver, wasBoss);
            if (!IsClient && a != null && a.IsMimicEnemy && a.ParentRoom != null)
                PublishNetworkRoom(a.ParentRoom);
            manual = HasManualDeathShow(a);
            // The death's own descriptor, assembled here where the wire id and the actor meet: the
            // direction and cause were recorded by the two hooks above, on this process, from the
            // game's own parameters.
            EnemyDeathDescriptor death = new EnemyDeathDescriptor();
            death.id = id;
            death.angle = EnemyDeathProfiles.AngleUnknown;
            death.cause = 0;
            death.category = 0;
            death.flags = manual ? EnemyDeathProfiles.FlagManualShow : (byte)0;
            if (IsDisplacerImage(state, a)) death.flags |= EnemyDeathProfiles.FlagDisplacerImage;
            death.corpsePolicy = EnemyDeathProfiles.CorpseVisualOnly;
            int deathInstance = a != null && a.gameObject != null
                ? a.gameObject.GetInstanceID() : 0;
            // #205：把这次死亡的原生 actor 实例→线上 id 交给碎片事实捕获（上限 512，含合法 id 0）。
            if (deathInstance != 0) NoteDeathShardOwner(deathInstance, (ushort)id);
            // #318/dragun-spawnbones-debris：同一次死亡扫描把 实例→线上 id 交给骨屑捕获。
            // 骨屑捕获保有独立的死亡实例记账（含 id 0、30 秒），不与碎片表合并。
            if (deathInstance != 0) NoteDeathDropDeathId(deathInstance, id);
            // #368：同一处登记这具身体（含 id 0），死亡剪辑帧事件与死亡控制器的具名 VFX 继续按它转发。
            NoteEnemyVfxDying(id, a);
            if (a != null) TrackHostEnemyChildAnimator((ushort)id, a.EnemyGuid);
            if (deathInstance != 0)
            {
                byte angle;
                if (hostDeathAngles.TryGetValue(deathInstance, out angle))
                {
                    death.angle = angle;
                    deathAnglesRecorded++;
                }
                else deathAnglesMissing++;
                int cause;
                if (hostDeathCauses.TryGetValue(deathInstance, out cause))
                {
                    death.cause = (byte)(cause & 0xFF);
                    death.category = (byte)((cause >> 8) & 0xFF);
                }
                hostDeathAngles.Remove(deathInstance);
                hostDeathCauses.Remove(deathInstance);
                // R10.3 (plan 13.4.6): the corpse is a *native* fact of this end's own chain.
                // `persistsOnDeath` is not it - no enemy prefab in this build sets that flag
                // (measured over all 257 database entries) - while the game really does register
                // a kickable corpse for an ordinary removal and none for `EraseFromExistence`.
                bool erased = erasedEntities.Remove(id);
                if (erased) deathPolicyEraseHits++;
                // R10.3 (plan 13.4.6 / 13.5 "延迟销毁/交互尸体"): the authority decides from its
                // own world whether this death really left a corpse *the game registers* -
                // `StaticReferenceManager.AllCorpses` is the registry corpse gameplay reads
                // (`CorpseExplodeActiveItem` iterates it), and the native corpse path
                // (`AIActor.ForceDeath`, decompiled 3065-3078) is the only thing that puts an
                // entry there with `DebrisObject.IsCorpse`.  A death that registered one is sent
                // as `CorpseAuthoritative` so every receiver builds the same native corpse
                // instead of a fading clone that can be neither kicked nor eaten.  A scan that
                // cannot answer keeps the previous policy: unknown is never written as the new
                // behaviour.
                bool? nativeCorpse = erased ? false : CorpseExpectedNatively(a);
                bool corpseLeft = nativeCorpse == true;
                if (corpseLeft) deathPolicyCorpseAuthoritative++;
                // R11：这一具的尸体运动会广播出去，所以在这里把实体 id 与死亡位置记成一条认领，
                // 由尸体同步 tick 在自己的注册表里绑到那一具体的对象上（一具只绑一次）。
                if (corpseLeft && a != null)
                    NoteCorpseClaim((ushort)id, a.transform.position);
                death.corpsePolicy = corpseLeft ? EnemyDeathProfiles.CorpseAuthoritative
                    : nativeCorpse == false ? EnemyDeathProfiles.CorpseNone : EnemyDeathProfiles.CorpseVisualOnly;
                // The cause branch's own inputs, read from the game's objects here: the status the
                // victim carried (`GameActor.IsFrozen`, its running effects) and the variant its
                // own `FreezeOnDeath` controller took.  A receiver that has both can present the
                // timeline the authority really ran instead of always the ordinary one.
                death.causeFlags = NativeStatusFlags(a);
                // 尸体颜色：原生尸体路径给这一具上的色（见 `NativeDeathTint`）。
                NativeDeathTint(a, out death.tintFlags, out death.deathTint);
                if (death.tintFlags != 0) deathTintCarried++;
                if (death.causeFlags != 0)
                {
                    if ((death.causeFlags & EnemyDeathProfiles.StatusFrozen) != 0) deathStatusFrozen++;
                    if ((death.causeFlags & EnemyDeathProfiles.StatusBurning) != 0) deathStatusBurning++;
                    if ((death.causeFlags & EnemyDeathProfiles.StatusPoisoned) != 0) deathStatusPoisoned++;
                }
                death.variant = erased ? EnemyDeathProfiles.VariantDissolve : NativeDeathVariant(a);
                HealthHaver deathHealth = a.healthHaver;
                tk2dSpriteAnimator deathAnimator = a.spriteAnimator;
                if (death.variant == EnemyDeathProfiles.VariantNormal && deathHealth != null
                    && deathHealth.spawnBulletScript && !string.IsNullOrEmpty(deathHealth.overrideDeathAnimBulletScript)
                    && deathAnimator != null && deathAnimator.CurrentClip != null
                    && ReferenceEquals(deathAnimator.CurrentClip, deathAnimator.GetClipByName(deathHealth.overrideDeathAnimBulletScript)))
                    death.flags |= EnemyDeathProfiles.FlagBulletScriptDeath;
                if (death.variant == EnemyDeathProfiles.VariantNormal && a.HasOverrideDodgeRollDeath
                    && deathAnimator != null && deathAnimator.CurrentClip != null
                    && ReferenceEquals(deathAnimator.CurrentClip, deathAnimator.GetClipByName(a.OverrideDodgeRollDeath)))
                    death.flags |= EnemyDeathProfiles.FlagDodgeRollDeath;
                CaptureCorpsePresentation(a, ref death);
                if (death.variant == EnemyDeathProfiles.VariantFreeze) deathVariantFreeze++;
                else if (death.variant == EnemyDeathProfiles.VariantShatter) deathVariantShatter++;
                else if (death.variant == EnemyDeathProfiles.VariantQuickShatter)
                    deathVariantQuickShatter++;
                else if (death.variant == EnemyDeathProfiles.VariantDissolve) deathVariantDissolve++;
                else deathVariantNormal++;
                if (erased) deathPublishesErased++;
                else if (corpseLeft) { deathPublishesCorpse++; death.flags |= EnemyDeathProfiles.FlagCorpse; }
                // Explosion visuals are emitted only when native Exploder/chain
                // actually spawns the effect. Component presence/death type here
                // is not evidence: PreDeath, animation and canceled paths differ.
            }
            return death;
        }

        private readonly byte[][] enemySnapshotBuffers = new byte[WireProtocol.MaxInnerPayload + 1][];

        private void BroadcastEnemySnapshotChunk(List<KeyValuePair<int, EnemyState>> alive, int start, int n)
        {
            int totalBytes = EnemySnapWire.HeaderSize;
            for (int i = 0; i < n; i++)
            {
                EnemyState state = alive[start + i].Value;
                totalBytes += EnemySnapWire.RecordSizeFor(state.hostSnapShadow, state.hostSnapHeight,
                    state.hostSnapGunPose, state.hostSnapBeamHold, state.hostSnapClipFps, state.hostSnapTimeScale);
            }
            byte[] pkt = enemySnapshotBuffers[totalBytes];
            if (pkt == null) enemySnapshotBuffers[totalBytes] = pkt = new byte[totalBytes];
            uint batchSeq = NextEnemySnapSeq();
            ProjectileWire.WriteUInt32(pkt, 0, Magic);
            pkt[4] = MsgEnemySnap;
            pkt[5] = 0;
            pkt[6] = (byte)n;
            pkt[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(pkt, 8, batchSeq);
            snapChunksSent++;
            int off = EnemySnapWire.HeaderSize;
            for (int i = 0; i < n; i++)
            {
                EnemyState state = alive[start + i].Value;
                off = EnemySnapWire.WriteRecord(pkt, off,
                    (ushort)alive[start + i].Key, state.hostSnapQuantX, state.hostSnapQuantY,
                    state.hostSnapFlags, state.hostSnapClip, state.hostSnapFrame,
                    state.hostSnapShadow, state.hostSnapHeight, state.hostSnapGunPose,
                    state.hostSnapBeamHold, state.hostSnapClipFps, state.hostSnapTimeScale);
                state.sampleSeq = batchSeq;
            }
            BroadcastWorldPacket(pkt);
        }

        // Sequence comparison for one entity, correct across uint wrap-around:
        // the signed difference of the two unsigned values is positive exactly
        // when `incoming` is logically newer than `previous`.
        private static bool IsEnemySampleNewer(uint incoming, uint previous)
        {
            return unchecked((int)(incoming - previous)) > 0;
        }

        private void ApplyEnemySpawnDefinitionPosition(EnemyState state, Vector3 position, uint sequence)
        {
            if (state.hasPositionSeq && !IsEnemySampleNewer(sequence, state.positionSeq)) return;
            float arrivalTime = SampleArrivalTime();
            state.positionSeq = sequence;
            state.hasPositionSeq = true;
            if (state.lastPacket < -50f) state.prev = state.net = position;
            else
            {
                state.prev = state.net;
                state.net = position;
            }
            state.history.Add(position.x, position.y, arrivalTime, sequence);
            state.positionReceivedAt = arrivalTime;
            state.lastPacket = arrivalTime;
            state.lastPoseAt = Time.unscaledTime;
            state.poses++;
        }

        private bool ApplyEnemySnapSample(EnemyState state, EnemySample sample, float arrivalTime)
        {
            if (state.hasSampleSeq && !IsEnemySampleNewer(sample.seq, state.sampleSeq)) return false;
            state.sampleSeq = sample.seq;
            state.hasSampleSeq = true;
            state.lastPoseAt = Time.unscaledTime;
            state.poses++;
            if (!state.hasPositionSeq || IsEnemySampleNewer(sample.seq, state.positionSeq))
            {
                state.positionSeq = sample.seq;
                state.hasPositionSeq = true;
                state.history.Add(sample.x, sample.y, arrivalTime, sample.seq);
                state.positionReceivedAt = arrivalTime;
                if (state.lastPacket < -50f)
                {
                    state.prev = new Vector3(sample.x, sample.y, sample.y);
                    state.net = state.prev;
                }
                else
                {
                    state.prev = state.net;
                    state.net = new Vector3(sample.x, sample.y, sample.y);
                }
            }
            else
            {
                state.prev = state.net;
            }
            state.lastPacket = arrivalTime;
            state.flip = sample.flip;
            state.bodyFrameRewound = state.clipIndex == sample.clip && state.frameIndex != 255 && sample.frame != 255
                && (state.bodyFrameRewound || sample.frame < state.frameIndex);
            state.clipIndex = sample.clip;
            state.clipFps = sample.clipFps;
            state.rootTimeScale = sample.rootTimeScale;
            state.frameIndex = sample.frame;
            state.shadowSprite = sample.shadowSprite;
            state.bodyHeight = sample.height;
            state.gunPose = sample.gunPose;
            state.beamHoldActive = sample.beamHoldActive;
            state.hittable = !state.clientTerminal && sample.hittable;
            state.visible = sample.visible;
            state.gone = state.clientTerminal || sample.gone;
            state.inactive = sample.inactive;
            state.engaged = !state.clientTerminal && sample.engaged;
            state.replica.engaged = state.engaged;
            state.gunHidden = sample.gunHidden;
            state.handHidden = sample.handHidden;
            return true;
        }

        private bool ApplyPendingEnemyPoseAfterSpawn(int id, EnemyState state, GameObject gameObject)
        {
            PendingEnemyPose pose;
            if (!pendingEnemyPoses.TryGetValue(id, out pose)) return false;
            bool applied = false;
            if (!state.hasSampleSeq || IsEnemySampleNewer(pose.seq, state.sampleSeq))
            {
                state.lastPacket = pose.receivedAt;
                state.flip = pose.flip;
                state.clipIndex = pose.clip;
                state.clipFps = pose.clipFps;
                state.rootTimeScale = pose.rootTimeScale;
                state.frameIndex = pose.frame;
                state.shadowSprite = pose.shadowSprite;
                state.bodyHeight = pose.height;
                state.gunPose = pose.gunPose;
                state.beamHoldActive = pose.beamHoldActive;
                state.gunHidden = pose.gunHidden;
                state.handHidden = pose.handHidden;
                state.hittable = !state.clientTerminal && pose.hittable;
                state.visible = pose.visible;
                state.gone = state.clientTerminal || pose.gone;
                state.inactive = pose.inactive;
                state.engaged = !state.clientTerminal && pose.engaged;
                state.replica.engaged = state.engaged;
                state.sampleSeq = pose.seq;
                state.hasSampleSeq = true;
                if (!state.hasPositionSeq || IsEnemySampleNewer(pose.seq, state.positionSeq))
                {
                    state.positionSeq = pose.seq;
                    state.hasPositionSeq = true;
                    state.positionReceivedAt = pose.receivedAt;
                    state.prev = state.net = pose.position;
                    state.history.Add(pose.position.x, pose.position.y, pose.receivedAt, pose.seq);
                    gameObject.transform.position = pose.position;
                }
                else
                {
                    state.prev = state.net;
                }
                ApplyEnemyPresence(state);
                ApplyEnemyVisibility(state);
                applied = true;
            }
            pendingEnemyPoses.Remove(id);
            return applied;
        }

        private EnemySample GetEnemySample(int index)
        {
            while (enemySamplePool.Count <= index) enemySamplePool.Add(new EnemySample());
            return enemySamplePool[index];
        }

        // B1 (plan 6.1): decode the whole datagram into plain data first, then
        // apply.  The decode phase touches no state and no Unity object, so a
        // truncated, reordered or hostile datagram cannot leave a half-applied
        // pose behind; the apply phase drops any record whose per-entity
        // sequence is not newer than the last one applied for that entity.
        private void HandleEnemySnap(byte[] data)
        {
            if (data == null || data.Length < EnemySnapWire.HeaderSize || data[5] != 0)
            {
                ProfileInvalidPacket(MsgEnemySnap);
                snapInvalidCount++;
                return;
            }
            ProfileEntityRecords(data[6]);
            float arrivalTime = SampleArrivalTime();
            int n = data[6];
            uint batchSeq = BitConverter.ToUInt32(data, 8);
            int missing = 0;
            int invalid = 0;
            int stale = 0;
            snapRxCount++;
            if (verboseLogs && snapRxCount % 50 == 1)
                LogBoth("snap rx #" + snapRxCount + ": n=" + n + ", tracked=" + enemyStates.Count +
                        ", hostAck=" + !listenFailed);
            int decoded = 0;
            int off = EnemySnapWire.HeaderSize;
            for (int i = 0; i < n; i++)
            {
                ushort id;
                short qx, qy;
                byte flags, clip, frame, shadowSprite;
                float height, clipFps, timeScale;
                EnemyGunPose gunPose;
                bool beamHold, recordValid, undefined;
                if (!EnemySnapWire.TryReadRecord(data, data.Length, ref off,
                    out id, out qx, out qy, out flags, out clip, out frame,
                    out shadowSprite, out height, out gunPose, out beamHold,
                    out clipFps, out timeScale, out recordValid, out undefined))
                {
                    if (undefined) snapUndefinedFlagCount++;
                    ProfileInvalidPacket(MsgEnemySnap);
                    snapInvalidCount++;
                    return;
                }
                if (!recordValid)
                {
                    if (undefined) snapUndefinedFlagCount++;
                    invalid++;
                    continue;
                }
                EnemySample s = GetEnemySample(decoded);
                s.id = id;
                s.seq = batchSeq;
                s.x = qx / 16f;
                s.y = qy / 16f;
                s.flip = (flags & EnemySnapFlagFlip) != 0;
                s.hittable = (flags & EnemySnapFlagHittable) != 0;
                s.visible = (flags & EnemySnapFlagVisible) != 0;
                s.gone = (flags & EnemySnapFlagGone) != 0;
                s.inactive = (flags & EnemySnapFlagInactive) != 0;
                s.engaged = (flags & EnemySnapFlagEngaged) != 0;
                s.gunHidden = (flags & EnemySnapFlagGunHidden) != 0;
                s.handHidden = (flags & EnemySnapFlagHandHidden) != 0;
                s.clip = clip;
                s.frame = frame;
                s.shadowSprite = shadowSprite;
                s.height = height;
                s.gunPose = gunPose;
                s.beamHoldActive = beamHold;
                s.clipFps = clipFps;
                s.rootTimeScale = timeScale;
                decoded++;
            }
            if (off != data.Length)
            {
                ProfileInvalidPacket(MsgEnemySnap);
                snapInvalidCount++;
                return;
            }
            if (invalid > 0) { ProfileInvalidPacket(MsgEnemySnap); snapInvalidCount += invalid; }
            for (int i = 0; i < decoded; i++)
            {
                EnemySample s = enemySamplePool[i];
                if (IsEnemyTombstoned(s.id)) continue;
                EnemyState st;
                if (!enemyStates.TryGetValue(s.id, out st) || st.actor == null)
                {
                    PendingEnemyPose pose;
                    bool existed = pendingEnemyPoses.TryGetValue(s.id, out pose);
                    bool stored = true;
                    if (!existed && pendingEnemyPoses.Count >= MaxPendingEnemyPoses)
                    {
                        // Hard bound (plan 7.1): an id that cannot be held is
                        // not queued at all, so the cache never exceeds its cap
                        // between maintenance passes.  The missing ledger below
                        // still carries the request, so a real entity recovers
                        // through the definition reply instead of being lost.
                        enemyPoseRejects++;
                        stored = false;
                    }
                    if (missingEnemyIds.Count >= MaxMissingEnemyIds)
                    {
                        missingEnemyIds.Clear();
                        enemyMissingClears++;
                    }
                    if (stored)
                    {
                        if (existed)
                        {
                            if (!IsEnemySampleNewer(s.seq, pose.seq)) { stale++; continue; }
                        }
                        else pose = new PendingEnemyPose();
                        pose.position = new Vector3(s.x, s.y, s.y);
                        pose.receivedAt = arrivalTime;
                        pose.seq = s.seq;
                        pose.flip = s.flip;
                        pose.clip = s.clip;
                        pose.clipFps = s.clipFps;
                        pose.rootTimeScale = s.rootTimeScale;
                        pose.frame = s.frame;
                        pose.shadowSprite = s.shadowSprite;
                        pose.height = s.height;
                        pose.gunPose = s.gunPose;
                        pose.beamHoldActive = s.beamHoldActive;
                        pose.gunHidden = s.gunHidden;
                        pose.handHidden = s.handHidden;
                        pose.hittable = s.hittable;
                        pose.visible = s.visible;
                        pose.gone = s.gone;
                        pose.inactive = s.inactive;
                        pose.engaged = s.engaged;
                        if (existed) ProfileMergedSample();
                        pendingEnemyPoses[s.id] = pose;
                    }
                    if (!EnsureEnemySpawnQueued(s.id))
                    {
                        missing++;
                        missingEnemyIds.Add(s.id);
                    }
                    continue;
                }
                if (!ApplyEnemySnapSample(st, s, arrivalTime)) { stale++; continue; }
            }
            if (stale > 0)
            {
                ProfileStaleSample(stale);
                enemyStaleRejects += stale;
            }
            if (missing > 0)
            {
                unseenSnapWarnings++;
                if (unseenSnapWarnings == 1 || unseenSnapWarnings % 50 == 0)
                    LogBoth("snap: " + missing + "/" + n + " unknown ids, warnings=" + unseenSnapWarnings);
            }
        }

        private void ApplyEnemyTerminal(EnemyState state, long terminalStarted)
        {
            if (state == null) return;
            bool firstTerminal = !state.clientTerminal;
            state.clientTerminal = true;
            state.hittable = false;
            state.gone = true;
            state.engaged = false;
            if (state.replica != null) state.replica.engaged = false;
            AIActor actor = state.actor;
            if (actor == null) return;
            actor.IsGone = true;
            HideTerminalMuleShadow(state);
            SpeculativeRigidbody body = actor.specRigidbody;
            if (body == null) return;
            body.CollideWithOthers = false;
            body.CollideWithTileMap = false;
            body.Velocity = Vector2.zero;
            body.enabled = false;
            if (!firstTerminal || terminalStarted == 0L) return;
            terminalToCollisionOffMs = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - terminalStarted)
                * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            if (terminalToCollisionOffMs > terminalToCollisionOffMaxMs)
                terminalToCollisionOffMaxMs = terminalToCollisionOffMs;
        }

        private void HandleEnemyRemove(byte[] data)
        {
            long terminalStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            int n = data[6];
            ProfileEntityRecords(n);
            for (int i = 0, terminalOffset = 8; i < n && terminalOffset + 3 <= data.Length; i++, terminalOffset += 3)
            {
                EnemyState state;
                if (enemyStates.TryGetValue(BitConverter.ToUInt16(data, terminalOffset), out state))
                    ApplyEnemyTerminal(state, terminalStarted);
            }
            int off = 8;
            for (int i = 0; i < n && off + 3 <= data.Length; i++, off += 3)
            {
                int id = BitConverter.ToUInt16(data, off);
                byte flags = data[off + 2];
                EnemyState st;
                bool hadState = enemyStates.TryGetValue(id, out st);
                if (hadState && st != null && (flags & CompanionAdmission.DeathFlagsDisplacerImage) != 0)
                    st.displacerImage = true;
                // #94：尸体位置。主机在判死那一帧把这一具也放进快照（见 `BroadcastEnemySnap` 的
                // dead 分支），所以 `st.net` 已经是它的最终位置；但客机的渲染位置是逐帧插值过去的，
                // 而收包与 tick 不同步 —— 移除包一到就把 actor 销毁/交给死亡重放时，
                // actor 很可能还停在插值中途。这里在交出身体之前把最后一个权威位置写进去，
                // 死亡重放读 `st.actor.transform.position` 时拿到的就是主机停下的地方。
                if (hadState && st != null && st.actor != null && st.actor.gameObject != null)
                {
                    DrawSmoothing.Clear(st.actor);
                    if (st.lastPacket > -50f)
                        try { st.actor.transform.position = st.net; }
                        catch (Exception) { }
                }
                // The terminal descriptor is captured before anything is removed: a
                // late projectile for this owner resolves its template from the guid,
                // never from the (now dead) actor.
                string spawnGuid = hadState ? st.guid : null;
                byte[] deferred = null;
                if (string.IsNullOrEmpty(spawnGuid) && (enemyDefinitionsById.TryGetValue(id, out deferred) || pendingEnemySpawns.TryGetValue(id, out deferred)))
                    spawnGuid = EnemyGuidFromSpawnPacket(deferred);
                if (!hadState && deferred != null && (flags & CompanionAdmission.DeathFlagsSilentRetire) == 0)
                    QueuePendingClientRoomClearTerminal(id, deferred, spawnGuid);
                NoteClientRoomClearTerminal(id, (flags & CompanionAdmission.DeathFlagsSilentRetire) != 0);
                RememberDeadEnemyGuid(id, spawnGuid);
                pendingEnemySpawns.Remove(id);
                pendingToadieEvents.Remove(id);
                pendingEnemySpawnAt.Remove(id);
                pendingEnemyPoses.Remove(id);
                if (string.IsNullOrEmpty(spawnGuid) && missingEnemyIds.Contains(id))
                {
                    // No resource identity exists for this owner: stop asking
                    // (plan 8.2.6 - a finite error path, not an endless request
                    // loop).  The pending projectile still ends with its own
                    // explicit drop record.
                    missingOwnerDescriptorDrops++;
                }
                missingEnemyIds.Remove(id);
                BuryEnemyId(id);
                DropEnemyFlash(id, hadState ? st.actor : null);
                DropEnemyStatusVfx(id);
                DropReplicaBodyParts(id);
                DropEnemyLaser(id);
                DropMeduziRoot(id);
                DropBossActorVisual(id);
                RestoreLichCosmic(id);
                DropMimicBeam(id);
                DropDaggerReticles(id);
                DropTreadnaughtPresentation(id);
                DropBeholsterCharge(id);
                if ((flags & CompanionAdmission.DeathFlagsSilentRetire) != 0)
                {
                    SilentRetireCompanionReplica(id, st, hadState);
                    continue;
                }
                bool wallDeath = hadState && TryRetainDemonWallDeath(id, st);
                if (wallDeath) DropBossChildren(id, true);
                bool streamedDeath = wallDeath || (hadState && (TryRetainPastSceneTerminal(id, st.actor) || TryBeginBashelliskDeathView(id, st.actor)
                    || TryRetainStreamedBossTerminal(id, st.actor, flags)));
                if (!streamedDeath && !bossChildrenRetirements.ContainsKey(id)) DropBossChildren(id, true);
                RemoveSpectreView(id);
                if (hadState)
                {
                    // #368：先登记这具正在演死亡的身体，主机按死亡映射发来的具名 VFX 才有落点，
                    // 下面死亡剪辑在本地触发的帧事件也据此让位给主机那一条。
                    NoteEnemyVfxDying(id, st != null ? st.actor : null);
                    // The host already played the authoritative death.  A
                    // manual-death-show enemy (flagged) replays its native
                    // staged death sequence; every other replica replays the
                    // clip the authority's own chain selected - from the
                    // descriptor that carried its direction and cause - and
                    // holds the body for that clip's own length.  The state
                    // goes away immediately so no snapshot ever targets the
                    // dying body again.
                    EnemyDeathDescriptor descriptor;
                    bool haveDescriptor = pendingDeathDescriptors.TryGetValue(id, out descriptor);
                    pendingDeathDescriptors.Remove(id);
                    if (!haveDescriptor) deathDescriptorMisses++;
                    st.wireId = (ushort)id;
                    if (!streamedDeath && (flags & DeathFlagsBoss) != 0) ReplayBossDeathShow(st);
                    else if (!streamedDeath && !haveDescriptor)
                    {
                        // P3-2 kept: a terminal with no descriptor must never leave a live body.
                        // Destroying it *here*, though, is what made a descriptor arriving a frame
                        // later worth nothing: the id is already buried, so `HandleEnemyDeath`
                        // writes the descriptor off as a tombstone hit and the end loses the corpse.
                        // The body is therefore held for a short grace with the gameplay terminal
                        // already applied (state removed, damage credited, id buried): a descriptor
                        // inside the window presents the death from it, otherwise `ExpireCorpseGraces`
                        // destroys the body exactly as before.
                        BeginCorpseGrace(id, st);
                    }
                    else if (!streamedDeath) QueueEnemyDeathVisuals(st, descriptor);
                    // #19: Stop looping boss/enemy movement/idle audio on BOTH the replica, GameManager,
                    // AND all authored-audio synthetic emitter GameObjects (0xBF) when boss dies so
                    // Ammoconda / Treadnaught / Helicopter / Door Lord / Beholster / Kill Pillars audio never leaks.
                    if (st != null && st.actor != null && st.actor.gameObject != null)
                    {
                        string stopEvent = null;
                        string stopEvent2 = null;
                        bool boss = st.actor.healthHaver != null && st.actor.healthHaver.IsBoss;
                        if (boss)
                        {
                            if (st.actor.GetComponent<BashelliskHeadController>() != null)
                            {
                                stopEvent = "Stop_BOSS_bashellisk_move_02";
                                stopEvent2 = "Stop_BOSS_bashellisk_move_01";
                            }
                            else if (st.actor.GetComponent<TankTreaderController>() != null)
                            {
                                stopEvent = "Stop_BOSS_tank_move_01";
                                stopEvent2 = "Stop_BOSS_tank_idle_01";
                            }
                            else if (st.actor.GetComponent<HelicopterIntroDoer>() != null)
                            {
                                stopEvent = "Stop_boss_helicopter_loop_01";
                                stopEvent2 = "Stop_State_Volume_Lower_01";
                            }
                            else if (st.actor.GetComponent<MetalGearRatController>() != null)
                            {
                                stopEvent = "Stop_BOSS_RatMech_Wizard_Spell_01";
                                stopEvent2 = "Stop_BOSS_RatMech_Ambience_01";
                            }
                            else if (st.actor.GetComponent<BeholsterController>() != null)
                                stopEvent = "Stop_ENM_deathray_loop_01";
                            else if (st.actor.GetComponent<BossStatueController>() != null)
                                stopEvent = "Stop_ENM_statue_ring_01";
                        }
                        if (stopEvent == null && st.actor.EnemyGuid == "9189f46c47564ed588b9108965f975c9") // Door Lord
                            stopEvent = "Stop_BOSS_doormimic_turn_01";
                        try
                        {
                            if (stopEvent != null)
                            {
                                AkSoundEngine.PostEvent(stopEvent, st.actor.gameObject);
                                if (stopEvent2 != null) AkSoundEngine.PostEvent(stopEvent2, st.actor.gameObject);
                                if (GameManager.HasInstance && GameManager.Instance.gameObject != null)
                                {
                                    AkSoundEngine.PostEvent(stopEvent, GameManager.Instance.gameObject);
                                    if (stopEvent2 != null) AkSoundEngine.PostEvent(stopEvent2, GameManager.Instance.gameObject);
                                }
                            }
                            if (boss)
                                AkSoundEngine.StopAll(st.actor.gameObject);
                            StopClientAuthoredAudioForEnemy((ushort)id, stopEvent, stopEvent2);
                        }
                        catch (Exception) { }
                    }
                    // Ensure Mimic death cleanup runs even on streamedDeath / corpse-grace paths
                    // so client restores out-of-combat speed and removes any leftover chest replica.
                    if (st != null && st.actor != null && st.actor.IsMimicEnemy)
                        HandleClientMimicDeathCleanup(st);
                    // P3-2：无论走了哪条可视化分支，都登记一次**兜底复核**（3s 后仍在且存活 ⇒ 强制销毁）。
                    if (!streamedDeath && !HasCorpseGrace(id))
                        ScheduleReplicaDiscard(st);
                    DropClientSpecialEnemyReplica(id);
                    RemoveEnemyState(id);
                }
            }
        }

        private void SilentRetireCompanionReplica(int id, EnemyState st, bool hadState)
        {
            DropBossChildren(id, true);
            RemoveSpectreView(id);
            pendingDeathDescriptors.Remove(id);
            AIActor replica = st != null ? st.actor : null;
            if (replica != null && replica.gameObject != null)
            {
                DropReplicaBodyPartsFor(replica);
                try
                {
                    if (!SpawnManager.Despawn(replica.gameObject))
                        UnityEngine.Object.Destroy(replica.gameObject);
                }
                catch (Exception) { UnityEngine.Object.Destroy(replica.gameObject); }
            }
            else
            {
                // 没有活体（已销毁/未落地）：仍执行关卡内其余按 id 记账的清理。
                DropReplicaBodyParts(id);
            }
            DropClientSpecialEnemyReplica(id);
            if (hadState && RemoveEnemyState(id)) companionReplicaRetiredClient++;
        }

        // The spawn packet's guid field, read without decoding the rest: the deferred
        // spawn case needs only the identity, and it must not consume the packet.
        private static string EnemyGuidFromSpawnPacket(byte[] packet)
        {
            if (packet == null || packet.Length < 10) return null;
            int guidLen = packet[8];
            if (guidLen == 0 || 9 + guidLen > packet.Length) return null;
            return System.Text.Encoding.ASCII.GetString(packet, 9, guidLen);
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

        private void TickEnemyGhosts(float dt)
        {
            if (IsClient && corpseGraces.Count > 0) ExpireCorpseGraces();
            TickReplicaDiscards();
            if (enemyStates.Count == 0) { TickReplicaBodyParts(); return; }
            enemyTickLog++;
            if (verboseLogs && enemyTickLog % 300 == 1)
                LogBoth("enemy tick: driving " + enemyStates.Count + " frozen enemies");
            float interval = EnemySnapInterval;
            scratchGoneIds.Clear();
            List<int> gone = scratchGoneIds;
            Rect localViewport;
            bool hasViewport = LocalGameplayViewport(out localViewport);
            float now = Time.unscaledTime;
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                EnemyState st = kv.Value;
                if (st.actor == null || st.actor.gameObject == null) { gone.Add(kv.Key); continue; }
                st.actor.BeamStatusAmount = Mathf.Max(0f, st.actor.BeamStatusAmount - BraveTime.DeltaTime / 2f);
                float lastSeen = st.lastPacket < -50f ? st.createdAt : st.lastPacket;
                bool parked = now - st.lastPoseAt > EnemyReplicaStaleSeconds
                    && EnemyReplicaParked(st, localViewport, hasViewport);
                if (!st.clientTerminal)
                {
                    // 缓存姿态可能早于创建，首姿态也可能尚未到达。两者都只在解除停放时重启宽限，不改收包时间。
                    if (st.wasParked && !parked) st.unparkedAt = now;
                    st.wasParked = parked;
                    lastSeen = Mathf.Max(lastSeen, Mathf.Max(st.createdAt, st.unparkedAt));
                }
                if (now - lastSeen >= EnemySnapshotTimeout)
                {
                    // 规格 A（用户已裁定采纳）：已收敛出"已唤醒房间 ∪ 任一玩家视口"的活体副本停在原地，
                    // 不销毁也不回收——它只是不再收姿态；一有姿态回来（lastPoseAt 刷新）就自动解除停放。
                    if (parked) continue;
                    // 2026-10-27（客机体验）：整条下行都停了说明是断流，不是这只敌人没了 —— 冻在原地等链路恢复，
                    // 不把屏幕里的敌人删掉再靠 0x14 一只只补回来。链路活着却单独收不到它，才按原规则销毁。
                    // 判定见 EnemyReplicaHeldByOutage（#366：按「断流能解释它的静默」判，不与同一时限比；
                    // 下行静默到 PeerTimeout 即视为掉线，全部冻住等恢复）。
                    if (EnemyReplicaHeldByOutage(now - lastSeen)) { enemyReplicasHeldInOutage++; continue; }
                    DrawSmoothing.Clear(st.actor);
                    UnityEngine.Object.Destroy(st.actor.gameObject);
                    gone.Add(kv.Key);
                    continue;
                }
                if (st.lastPacket < -50f) continue; // no snapshot yet
                ApplyEnemyPresence(st);
                Vector3 target = InterpEnemyHistory(st, interval);
                Vector3 cur = st.actor.transform.position;
                float distSq = (cur - target).sqrMagnitude;
                st.actor.transform.position = target;
                if (distSq >= 2.25f)
                {
                    st.smoothVel = Vector2.zero;
                    DrawSmoothing.Clear(st.actor);
                }
                else if (distSq > 0.000004f && dt > 0.0001f)
                {
                    Vector2 expected = (Vector2)cur + st.smoothVel * dt;
                    Vector2 err = expected - (Vector2)target;
                    if (err.sqrMagnitude > 0.0004f)
                        DrawSmoothing.Corrected(st.actor, expected, target);
                    Vector2 stepVel = ((Vector2)target - (Vector2)cur) / dt;
                    st.smoothVel = Vector2.Lerp(st.smoothVel, stepVel, 0.5f);
                }
                else
                {
                    st.smoothVel *= 0.5f;
                }
                if (st.actor.specRigidbody != null && st.actor.specRigidbody.enabled)
                {
                    // P6-1：`Velocity` 每帧归零是廉价的字段写（防止副本自己漂），保留；
                    // 昂贵的是 `Reinitialize()`（重建碰撞体内部状态），它只在**碰撞态真的变化**或
                    // 首次施加时调用。原来每帧每副本都调用，86 个副本就是每帧 86 次纯浪费。
                    //
                    // v4 F.239（P6-1 的回归，"Boss 不同步"的主因）：`Reinitialize()` 同时也是**唯一**把
                    // 刚体内部位置 `m_position` 对齐到 transform 的地方（`decompiled/SpeculativeRigidbody.cs:634`）。
                    // P6-1 之后它只在碰撞态变化时跑 ⇒ 副本的 `m_position` 停在出生点（或上一次碰撞态变化处）：
                    //   ① **42 个 prefab 的刚体带 `ForceAlwaysUpdate=1`**（几乎全部 Boss/小 Boss，资产实测，
                    //      台账 F.239 附清单）——物理引擎对它们**每帧**跑移动步并在收尾写
                    //      `transform.position = m_position`（`decompiled/PhysicsEngine.cs:1263/1706`），
                    //      于是上面插值写好的位置在 `LateUpdate` 又被拽回旧点：客户端的 Boss **钉在出生点**，
                    //      夹具读到的恰是 `出生点 + (1−e^(−16·dt))·(主机位置−出生点)`（run `20260924-084334-184`
                    //      三端按各自帧时逐位吻合）；
                    //   ② 其余副本的**命中盒**（`PixelCollider.Position` 由 `m_position` 推出）停在旧点 ⇒ 本端子弹
                    //      打的是看不见的旧位置。
                    // 修法：副本的位置只归网络插值管 —— 关掉 `ForceAlwaysUpdate`（零速度刚体从此不进移动步、
                    // 不再回写 transform），并在副本**真的移动过**（≥ 半像素）时照原生 `Reinitialize()` 把刚体
                    // 对齐到新位置（静止副本零开销，保住 P6-1 的初衷）。
                    SpeculativeRigidbody body = st.actor.specRigidbody;
                    body.CollideWithOthers = st.hittable;
                    body.Velocity = Vector2.zero;
                    if (body.ForceAlwaysUpdate)
                    {
                        body.ForceAlwaysUpdate = false;
                        replicaForceUpdateCleared++;
                    }
                    bool collisionChanged = !st.collisionPrimed || st.collideWithOthers != st.hittable;
                    Vector2 bodyAt = body.Position.UnitPosition;
                    Vector3 drawnAt = st.actor.transform.position;
                    bool bodyStale = Mathf.Abs(drawnAt.x - bodyAt.x) >= ReplicaBodyResyncEpsilon
                        || Mathf.Abs(drawnAt.y - bodyAt.y) >= ReplicaBodyResyncEpsilon;
                    if (collisionChanged || bodyStale)
                    {
                        st.collisionPrimed = true;
                        st.collideWithOthers = st.hittable;
                        body.Reinitialize();
                        if (collisionChanged) replicaReinitializes++;
                        else replicaBodyResyncs++;
                    }
                }
                tk2dBaseSprite spr = null;
                try { spr = st.actor.sprite; } catch { }
                if (spr != null && spr.FlipX != st.flip) spr.FlipX = st.flip;
                // E2: body animation applied on the frozen sprite (its own
                // animator stays disabled).  The native animator applies the
                // frame's collection and sprite id as a pair
                // (tk2dSpriteAnimator.cs:1128); applying only the id showed a
                // wrong or blank body whenever the clip crossed collections.
                ApplyEnemyBodyFrame(kv.Key, st, spr);
                ApplyEnemyVisibility(st);
                MeasureReplicaPresentation(spr, st);
            }
            // 多部件 Boss 的补件跟随（纯视觉，见 `EtgMultiplayerReplicaParts.cs`）。
            TickReplicaBodyParts();
            for (int i = 0; i < gone.Count; i++)
            {
                DropReplicaBodyParts(gone[i]);
                DropClientSpecialEnemyReplica(gone[i]);
                RemoveEnemyState(gone[i]);
            }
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
        // v4 F.239：因"副本移动过"而对齐刚体的次数 / 清掉 `ForceAlwaysUpdate` 的副本数（有界计数，打在 [diag]）。
        private long replicaBodyResyncs, replicaForceUpdateCleared;
        // 半像素：刚体命中盒按像素取整（`Position.PixelPosition`），小于半像素的偏差对命中与绘制都不可见。
        private const float ReplicaBodyResyncEpsilon = 1f / 32f;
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
        private void ClearEnemyDummiesRoomCache()
        {
            enemyDummiesFrame = -1;
            enemyDummiesRoom = null;
            enemyDummiesRooms = null;
        }

        private void ClearEnemies()
        {
            ClearEnemyDummiesRoomCache();
            localPoseSprite = null;
            localPoseAnimator = null;
            localPoseClip = null;
            localPoseClips = null;
            DrawSmoothing.ClearAll();
            reconnectWait.Clear(this);
            shooterContactCue.Clear();
            ForceCleanupCheeseWheel(null, null);
            ClearCheeseSuckVisualPool();
            cheeseConsumedEnemies.Clear();
            ClearCoopPastDuel();
            playerDustCaptures.Clear();
            playerDustOwner = null;
            hasPlayerDustSeen = false;
            hasConsumablePickupVfxSeen = false;
            ClearCompatAttachedVfx();
            ResetCompatWorldPointVfxState(false);
            ClearSuperhotClock();
            ClearAuthoredAudioCapture();
            ClearAuthoredAudioTransport();
            enemyScriptAudioPerId.Clear();
            exiledActors.Clear();
            ClearExitState();
            ClearMasteryAndHiddenFloorState();
            ClearRemoteTargets();
            ClearProjectileState();
            ClearEnemyLaserSights();
            ClearMimicBeams();
            ClearEnemyBeamHolds();
            ClearDragunIntroCaptures();
            ClearDragunIntroStreams();
            ClearCannonbalrogSmokeCaptures();
            ClearCannonbalrogSmokeStreams();
            ClearCannonbalrogSmokeSender();
            ClearDaggerReticles();
            ClearTreadnaughtPresentation();
            ClearBeholsterCharge();
            ClearBabyDragun();
            ClearEnemyVfx();
            ClearReinforcementVfx();
            ClearEnemyChildAnimator();
            ClearEnemySubPartsState();
            ClearEnemyDeathDrop();
            ClearEnemyShardFx();
            ClearEnemyForm();
            ClearEnemyTransmogrify();
            ClearStatusCrystals();
            ClearKeybulletFades();
            ClearEnemyExplosionVisuals();
            ClearCompatExploderVfx();
            ClearFuselierTraps();
            ClearBashelliskDeathCaptures();
            ClearDemonWallDeathCaptures();
            ClearDemonWallDeathStreams();
            ClearStatueEyeGlow();
            ClearRocketState();
            ClearMinigameAuthority(true);
            ClearBossState();
            ClearBossAssemblies();
            ClearDoorLordScene();
            ClearNetworkRooms();
            ClearEnvironmentState();
            ClearMovingHazards();
            ClearMineCartState();
            ClearSpectreState();
            ClearPlayerNames();
            ClearPickupState();
            ClearBlankTransactions();
            ResetNpcGunActions();
            ClearActiveItemState();
            ClearCheeseWheelLeaseState();
            ClearBigShotgunPresentation();
            ClearInstantSlow();
            HideSettlement();
            // 敌人状态（待定记录 + 上次发过的样本 + 挂在敌人身上的状态 VFX）同样是楼层级，
            // 必须在客户端销毁 enemyStates 里的 AIActor 之前回收，避免池化 stunVfx 随父对象销毁。
            ResetEnemyStatusState();
            if (IsClient)
            {
                foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
                {
                    if (kv.Value.actor != null)
                        try { UnityEngine.Object.Destroy(kv.Value.actor.gameObject); } catch { }
                }
            }
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates) kv.Value.history.Clear();
            DropAllReplicaBodyParts();
            ClearEnemyStates();
            enemyDefinitionsById.Clear();
            ClearReplicaStackViews();
            erasedEntities.Clear();
            // #370：终局捕获候选是楼层/会话作用域的暂存，不是历史。它只在扫描取走之前替一条已经
            // 装配好的描述符占位（同层内没被取走的由 TTL 过期，见 `PruneFinalizedHostDeaths`）；
            // 而 `nextEnemyId` 会在本方法末尾归零、id 在新楼层重新分配，捕获若跨层留下就会落到
            // 新楼层同号的敌人身上。所以这里与 `enemyStates` 一起丢弃，capture/sweep 的取用方式不变。
            finalizedHostDeaths.Clear();
            ClearEnemyChildPoseState();
            pendingEnemySpawns.Clear();
            pendingEnemySpawnAt.Clear();
            pendingClientRoomClearBirths.Clear();
            pendingClientRoomClearTerminals.Clear();
            pendingClientRoomClearKeys.Clear();
            latestClientRoomSequence = clientRoomClearCycle = 0;
            pendingEnemyPoses.Clear();
            missingEnemyIds.Clear();
            removedEnemyIds.Clear();
            ClearReplicaDiscards();
            ClearCorpseGraces();
            // The evicted-tombstone memory is floor/session scoped as well;
            // a new floor's ids start over, so keeping the filter would reject
            // legitimate new spawns.  F5: the exact dead-id ledger is floor
            // scoped the same way.
            evictedEnemyTombstoneCount = 0;
            exactDeadEnemyIds.Clear();
            deadEnemyGuids.Clear();
            silentRetiredEnemyIds.Clear();
            companionAdmissionGeneration++;
            ClearDeathFx();
            ClearPlayerCigarette();
            ClearPlayerDownwellAfterImage();
            ClearPlayerBurnBurst();
            ClearPlayerCosmic();
            ClearCompatPersistentVisuals();
            ClearPlayerBattleStandard();
            ClearPlayerRageFace();
            ClearPlayerJetpack();
            ClearGunLight();
            ClearTalkingGun();
            ClearBlackHolePresentation();
            ClearInstantSingleVisual();
            ClearCompatProjectileImpactVfx();
            // 尸体同步状态（认领/绑定/跟随者/移除墓碑）也是楼层级：换层或重开之后不许跟着进新楼层。
            ResetCorpseState("floor or session reset");
            // #240：血量镜像的逐实体表（上次发过的值/已见的序号/待定读数/日志节流）同样是楼层级。
            ResetEnemyHealthState();
            // #207：子相位通道的待定记录/日志节流也是楼层级（逐实体字段随 EnemyState 一起清）。
            ResetEnemyChildAnimState();
            // #196：eyes 子相位通道的逐实体表/待定读数/限流时间同样是楼层级。
            ResetEnemyChildAnimationState();
            // #77：侍从落杖/掉帽的去重表也按线上 id 记，必须与 `nextEnemyId` 归零同处清空。
            ResetBulletKingToadieState();
            // P5-26：Jammed 的镜像表/判定上下文/重发环也是楼层级（`nextEnemyId` 在同一处归零）。
            ResetJammedState("floor or session reset");
            // P5-5：LotJ 的 present/镜像/上报重发环同样是楼层级（原生 `Dungeon.CurseReaperActive`
            // 也是每个新 `Dungeon` 实例的字段，见 `decompiled/DungeonAutoLoader.cs:7-10`）。
            ResetLordOfTheJammedState("floor or session reset");
            enemyRecoveryTimer = 0f;
            ClearPendingEnemyHits();
            ClearDeferredHostHits();
            nextEnemyId = 0;
            currentRoomSealed = false;
            // Coins are floor-scoped world state: leaving a floor, restarting
            // or leaving the session clears them.  Established income already
            // lives in the ledger and survives (plan 3.6).
            ClearWorldCoins();
            // Goop primitives are floor state as well: the journal, the
            // watermark and any queued resend die with the floor.
            ClearGoopState();
            // P3-1: queued death-descriptor retransmissions name the floor's enemies.
            ClearDeathDescriptorResends();
            playerProjectileTargets.Clear();
            playerMeleeTargets.Clear();
            companionTargets.Clear();
            clientItemReplicaTargets.Clear();
            occDiagRoomBlack.Clear();
            occDiagRoomMapped.Clear();
            occDiagRooms.Clear();
            roomEventsLogged.Clear();
            enemyBodyDiagReported.Clear();
            viewportRejectLogAt.Clear();
            viewportGateLogAt.Clear();
            environmentLogLast.Clear();
            chestCarryLogLast.Clear();
            environmentLogSuppressed = chestCarryLogSuppressed = 0;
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

        // ---------- transport ----------

        // Per-frame budget for the receive pump.  Datagrams keep queueing in
        // the 4 MiB UDP receive buffer while this budget is exhausted; the next frame
        // continues where this one stopped.  Without the cap, a combat burst
        // (hundreds of datagrams per second) would monopolize the main
        // thread - measured as 97% of frame time on a real session's host.
        private const int MaxDatagramsPerFrame = 200;
        // Plan 7.1: a 2ms/帧 target for receive+handle, with a 4ms allowance
        // while critical events are backlogged.  Both are enforced per packet;
        // the old code only looked at the clock every 16 packets, which let a
        // handful of expensive handlers run 20ms+ past the budget.
        private const float ReceiveSoftSeconds = 0.002f;
        // The plan's gate is on the MEASURED cost of the whole receive path,
        // and the deadline is only checked between datagrams, so the handler
        // already in flight when the cap is reached still adds its own time.
        // The headroom covers that in-flight handler: with the cap at 4ms a
        // weak-network run measured 4.25ms, at 3.5ms a busy-machine gameplay run
        // measured 4.50ms, so the cap now leaves a full millisecond.
        private const float ReceiveHardSeconds = 0.003f;

        // #2363: at 13 fps a fixed 3 ms pump gets only 39 ms per second.
        // After a saturated pump, let a slow UDP client spend at most 15% of
        // the last frame (9 ms ceiling) catching up. Never bank time across
        // frames or extend the deadline mid-pump. Keep the 1 ms control tail.
        // Do not discard state by opcode: batches may cover disjoint entities
        // and even projectile snapshots can include births and group seals.
        private bool udpClientReceiveLimited;
        private static double UdpCatchUpSeconds(float frameSeconds)
        {
            if (!(frameSeconds > 0.020f)) return 0.0;
            return Math.Min(0.009, frameSeconds * 0.15) - ReceiveHardSeconds;
        }

        // Bounded backlog for deferred bulk work.  When it is full we stop
        // reading and let the OS socket buffer hold the rest, instead of
        // growing our own queue without limit.
        private const int DeferredQueueCapacity = 1024;
        // Plan 7.1: the raw receive backlog is bounded by both a datagram count
        // and a byte budget ("最多 1024 包或 2MiB，先到者生效").  The review
        // (P2-12) found only the count existed.
        private const long DeferredQueueByteCapacity = 2 * 1024 * 1024;
        private long deferredQueueBytes;
        private long pumpDeferred;
        private long pumpOverflow;
        private long pumpHardStop;
        // P0-2: application-level dropped BYTES (distinct from the kernel pending
        // reading).  pumpOverflow counts datagrams we chose not to accept; this is
        // their byte volume, so "pending bytes in the kernel" and "bytes we dropped
        // ourselves" can never be read as the same number again.
        private long pumpOverflowBytes;
        // R13.3：读到了包但无法归属到任何对端（Steam 侧 sender 为空/非法）的次数。
        // 这类包不许进业务层，但必须留下读数，否则"收到了却不处理"无法从日志分辨。
        private long pumpUnattributed;
        // F8: deferred datagrams are physical receives exactly once, when the
        // socket hands them over.  The drain re-runs the handler but must not
        // re-count the packet or its bytes, so the traffic statistics stay
        // equal to what the wire really delivered.
        private long deferredDrainedPackets;
        private long deferredDrainedBytes;
        private float slowPacketLogAt;
        // Sampled (never logged) inside the pump: the first few datagram
        // handlers that took over 2ms, so the receive tail can be attributed
        // by type without paying for a log flush in the hot path.
        private readonly List<string> slowHandlerSamples = new List<string>();
        // Plan 6.3: the pump records how long a datagram waited in our own
        // backlog, and the handlers that anchor interpolation subtract that
        // wait instead of treating a queued sample as freshly arrived.
        private double pendingDatagramQueueDelay;
        private double currentDatagramQueueDelay;

        private float SampleArrivalTime()
        {
            return Time.unscaledTime - (float)currentDatagramQueueDelay;
        }
        private struct DeferredDatagram
        {
            internal readonly ReceivedPacket Packet;
            internal readonly long ReceivedTicks;

            internal DeferredDatagram(ReceivedPacket packet, long receivedTicks)
            {
                Packet = packet;
                ReceivedTicks = receivedTicks;
            }
        }

        private readonly Queue<DeferredDatagram> deferredDatagrams = new Queue<DeferredDatagram>();
        private bool receivePreferDeferred;

        private bool AuthorizeReceivedDatagram(ReceivedPacket packet)
        {
            return SteamInboundStillAuthorized(packet.peer, packet.buffer, packet.offset, packet.count);
        }

        private void ClearDeferredDatagrams()
        {
            while (deferredDatagrams.Count != 0) deferredDatagrams.Dequeue().Packet.Release();
            deferredQueueBytes = 0;
            receivePreferDeferred = false;
            udpClientReceiveLimited = false;
        }

        // R05（细则 §6.2）：换绑/摘连接时把**属于旧对端**的暂存包一起丢掉。否则重连之后旧连接
        // 排队的数据会在新连接上被重新处理——来源校验只看 handle，而 handle 会复用。
        private void DropDeferredPacketsFrom(PeerHandle old)
        {
            int count = deferredDatagrams.Count;
            for (int i = 0; i < count; i++)
            {
                DeferredDatagram deferred = deferredDatagrams.Dequeue();
                if (deferred.Packet.peer.Equals(old))
                {
                    deferredQueueBytes -= deferred.Packet.count;
                    deferred.Packet.Release();
                }
                else deferredDatagrams.Enqueue(deferred);
            }
            if (deferredQueueBytes < 0) deferredQueueBytes = 0;
        }

        // Datagrams allowed to jump the receive budget once it is exhausted.
        // The outer message type is never enough: MsgWorldEnvelope also carries
        // damage, pickups, ACKs, environment requests and checkpoints, so the
        // INNER message decides.  Two tiers qualify:
        //   - replaceable high-frequency state (player/enemy/projectile pose),
        //     because bullets visibly slow down when their 20Hz state is late;
        //   - lifecycle birth/terminal events, because a delayed spawn or
        //     removal leaves a ghost or a permanently stuck entity.
        // Bulk work (mesh frames, run stats, recovery blocks, environment
        // requests) stays inside the shared budget.
        private long goopChunkBacklogDrops;
        private long goopChunkDispatchSeen;
        // R6-P12 pump-side attribution for the goop baseline transfer: deferred into
        // the backlog, dropped on backlog overflow, and datagrams still sitting in
        // the kernel buffer when the pump stopped.  Those three cover every way a
        // delivered datagram can fail to reach the dispatcher.
        private long goopChunkPumpDeferred;
        // Unwrapped world payloads dropped because the session already started, split
        // by goop family (R6-P12 diagnosis; see HandlePacket).
        private long goopChunkReadFromSocket;
        private long goopChunkHandedToPacket;
        // R6-P12 source-gate counters (HandlePacket and HandleWorldEnvelope) plus the
        // envelope floor gate, all split for the baseline chunk type.
        private long srcMismatch;
        private long srcMismatchChunk;
        // 规格 B：收到过多少次"没有连接记录"的显式离开（诊断用，正常恒 0）。
        private long peerLeaveRequests;
        private long envSrcMismatch;
        private long envSrcMismatchChunk;
        private long envFloorRejectsChunk;
        private long envChunkToDispatch;
        private long hwpChunkEntered;
        // R6-P12: never-reset envelope-gate tallies for the goop baseline transfer
        // (chunk/begin/end), because the session-scoped counters are cleared exactly
        // when the interesting refusals happen.
        private long envChunkEpochRejectsEver;
        private long envBeginEpochRejectsEver;
        private long envEndEpochRejectsEver;
        private long envChunkWireRejectsEver;
        private long envBeginWireRejectsEver;
        private long envEndWireRejectsEver;
        private long envChunkFloorRejectsEver;
        private long envBeginFloorRejectsEver;
        private long envEndFloorRejectsEver;
        private long unwrappedWorldDrops;
        private long unwrappedGoopChunkDrops;
        private long unwrappedGoopBeginDrops;
        private long unwrappedGoopEndDrops;
        // The OS granted sizes of this socket's buffers (a request can be clamped by
        // the system), reported so the number the loss model assumes is visible.
        private int receiveBufferBytes;
        private int sendBufferBytes;
        private long goopChunkPumpLeftover;
        private long pumpFramesWithLeftover;
        private int pumpLeftoverPeak;
        // Same measurement as `pumpLeftoverPeak`, scoped to the current goop epoch: a global max cannot
        // be split per epoch, and `:epl` (see `DescribeGoopCounters`) has to be comparable with `:epg`.
        private int pumpLeftoverEpochPeak;
        private long goopBaselineBacklogDrops;
        // Round 3: goop op-family datagrams dropped by the receive backlog overflow (see
        // IsBudgetExemptDatagram - the family is exempt now, so this must stay 0 and any non-zero value
        // is a regression of that fix).  Surfaced in the goop counter string as `:obd`.
        private long goopOpBacklogDrops;

        // The message type of a datagram, unwrapping the world envelope exactly the
        // way IsBudgetExemptDatagram does (R6-P12 uses it for per-type pump counters).
        private static byte InnerTypeOf(byte[] data)
        {
            return data == null ? (byte)0 : InnerTypeOf(data, 0, data.Length);
        }

        private static byte InnerTypeOf(byte[] data, int offset, int count)
        {
            if (count < 8) return 0;
            byte type = data[offset + 4];
            if (type == MsgWorldEnvelope)
            {
                if (count < WorldEnvelopeSize + 8) return 0;
                return data[offset + WorldEnvelopeSize + 4];
            }
            return type;
        }

        private static bool IsBudgetExemptDatagram(byte[] data, int offset, int count)
        {
            byte type = InnerTypeOf(data, offset, count);
            if (type == 0) return false;
            TransportOpcodePolicy receivePolicy;
            if (type == AuthoredAudioDeliveryWire.Message) return true;
            if (EtgMultiplayerTransportPolicy.ContainsRealtimeState(data, offset, count)) return true;
            if (EtgMultiplayerTransportPolicy.TryGet(type, out receivePolicy)
                && receivePolicy.Channel == ChannelId.Control) return true;
            // R6-P12: the goop cell baseline is floor state with an ordered,
            // bounded transfer contract.  As ordinary deferrable bulk its datagrams
            // were parked in the bounded backlog and DROPPED on overflow - measured
            // on T06: the host sent 576 parts, the proxy delivered 512 chunk
            // datagrams, the receiver accepted 4, and the baseline never installed
            // (the receiver asked for a replay 31 times, which re-sent the whole
            // transfer).  Losing a part in the middle cannot be repaired locally, so
            // the transfer's three message types are delivery-critical; the rate is
            // bounded at the sender by the baseline class's reserved share, which is
            // what makes this safe rather than "bulk pushed the frame out".
            // E7 修复（2026-09-19）：死亡描述符（`MsgEnemyDeath`）此前**不在**豁免清单里，于是它会进有界积压、
            // 在溢出时被丢 —— 而 `MsgEnemySpawn`/`MsgEnemyRemove` 都是豁免的。实测（弱网 80/20/3，
            // `r1-20260920-024007-805`）：主机 `sent2:res4`（初发 + 4 次重播都"发出"了，
            // `rdef0` 说明没有再被会话闸门挡），三个客户端却 `recvTotal=0`（一条都没解析到）、各自 `miss=1`。
            // 描述符是**低频且交付关键**的保真信息（它就是本注释上面那条 goop 基线的同类问题），
            // 因此与 spawn/remove 同等对待、纳入豁免。
            // Round 3 (2026-09-21): the goop *op* channel was still ordinary deferrable bulk, so a
            // datagram carrying op ids entered the bounded backlog and was DROPPED on overflow
            // (`pumpOverflow`).  An op is not replaceable state like a pose sample: losing one leaves the
            // receiver with a hole, and the replay that is supposed to fill it can only answer
            // "expired" once the terrain has aged out (`src/EtgMultiplayerGoop.cs` ApplyGoopOp's
            // sentinel branch), so those cells are never laid there.  Measured on the boss floor
            // (run 20260921-010842-859): host `gp=930` stamps, clients `:ops15543/394` with
            // `dup11627:exp3505` - 536 stamped ops never applied, `applied` frozen for ~10 s while
            // `recv` grew by 13k, and the same three clients differing from the host by the same 192
            // cells.  The op family (ops, the request that drives every repair, and the applied report
            // that ends a transfer) is small (<= 632 B) and delivery-critical, exactly like
            // spawn/remove/death above; the baseline's own three types stay exempt for the same reason
            // they were added in R6-P12.
            return type == MsgPlayerState || type == MsgEnemySnap || type == MsgProjectileSnapshot
                // A pre-fire warning cannot wait behind deferrable bulk until after
                // the shot. Per-sight samples are small and rate-bounded at source.
                || type == EnemyLaserWire.MsgEnemyLaser
                || type == DaggerReticleWire.Message
                || type == TreadnaughtPresentationWire.Message
                || type == BeholsterChargeWire.Message
                || type == BabyDragunWire.Message || type == BabyDragunWire.MsgBabyDragunPose
                || type == EnemyExplosionWire.Message || type == CompatExploderVfxWire.Message || type == StatueEyeWire.Message || type == GullOutroWire.Message
                || type == ReinforcementVfxWire.Message
                || type == ProjectileReflectionTransportWire.Message
                || type == HelicopterDeathWire.Message
                || type == RoomLightingWire.Message
                || type == BashelliskDeathWire.Message
                || type == MimicBeamWire.Message
                || type == DragunIntroWire.Message
                || type == MsgEnemySpawn || type == MsgEnemyRemove || type == MsgEnemyDeath
                // #205：碎片簇事实是低频、一次性、死亡事务的一部分（同 0x1A MsgEnemyDeath），
                // 丢失无法本地重建，因此与死亡描述符同等豁免有界积压。
                || type == MsgEnemyShardBurst
                // #1459：敌人变形一次性事件，丢失无法本地重建。
                || type == EnemyTransmogrifyWire.Message
                // #370：死亡附属物事实是死亡事务的一部分（同 0x1A/0x1B），丢失无法本地重建。
                || type == EnemyDeathDropWire.Message
                || type == EnemyFormWire.Message
                || type == GhostShotWire.MsgGhostShotIntent
                || type == GhostShotWire.MsgGhostShotState
                || type == GhostShotWire.MsgGhostShotEnd
                || type == MsgProjectileRemove
                || type == ProjectileDestroyAudioWire.Message
                || type == MsgRocketEnd || type == MsgPlayerShotEnds || type == MsgPlayerMeshEnds
                || type == MsgGoopBaselineBegin || type == MsgGoopChunk || type == MsgGoopBaselineEnd
                || type == MsgGoopOps || type == MsgGoopRequest || type == MsgGoopBaselineApplied
                || type == EnemyChildPoseWire.Message
                || type == LichCosmicWire.Message;
        }

        // R08（细则 §9.5）：入站授权是**时序**判据——入队时成立不代表排出时仍成立。
        // 主路径与 deferred 排出共用这一个判据；adapter 当前的数值身份记录被释放后不再命中。
        // 返回 false 时把两个既有计数照旧打上：拒收的原因对诊断来说是一样的。
        private bool SteamInboundStillAuthorized(PeerHandle from, byte[] data, int offset, int count)
        {
            if (!IsSteamPeerHandle(from)) return true;
            if (!SteamPeerPacketAuthorized(from, data, offset, count))
            {
                pumpUnattributed++;
                steamUnexpectedPeers++;
                return false;
            }
            return true;
        }

        // R09（细则 §10.3）：`receivedAt` 是 adapter 用 SDK 时钟对钟后换算出的**本机秒**，
        // 与 `profileClock`（`ProfileSeconds` 用的那口钟）同源，所以能直接换成 ticks。
        // 只用于 Sockets 路径：UDP 的 clock 仍是 Unity 实时钟，未经换算不得混用。
        private long PacketReceivedTicks(ReceivedPacket packet, long fallback)
        {
            if (packet == null) return fallback;
            if (!IsSteamPeerHandle(packet.peer) || steamSocketsTransport == null)
                return fallback;
            double value = packet.receivedAt;
            if (double.IsNaN(value) || double.IsInfinity(value)) return fallback;
            double now = profileClock.Elapsed.TotalSeconds;
            return (long)(Math.Min(value, now) * System.Diagnostics.Stopwatch.Frequency);
        }

        private void CountReceiveHardStop()
        {
            IReceiveBacklogProbe probe = activeTransport as IReceiveBacklogProbe;
            if (deferredDatagrams.Count != 0 || (probe != null && probe.HasPendingReceive)) pumpHardStop++;
        }

        private void PumpReceive()
        {
            if (!TransportReady) { ClearDeferredDatagrams(); return; }
            long pumpStartTicks = profileClock.ElapsedTicks;
            // §8.3：Sockets adapter 是批量读的——一次 native 调用可能把好几条拷进 staging，
            // 而本帧只交付其中一部分。物理收包要算在读出它们的那一帧，所以这里按帧快照。
            SteamSocketsTransport socketsForReceive = UsesSteamTransport
                ? steamSocketsTransport : null;
            long socketsReadBefore = socketsForReceive == null ? 0L : socketsForReceive.ReceiveMessagesReceived;
            ILanDrainReceive lanDrainOwner = null;
            bool lanDrained = false;
            double start = ProfileSeconds(pumpStartTicks);
            bool udpClient = activeTransportKind == TransportKind.Udp && IsClient;
            double catchUp = udpClient && udpClientReceiveLimited
                ? UdpCatchUpSeconds(Time.unscaledDeltaTime) : 0.0;
            udpClientReceiveLimited = false;
            double softDeadline = start + ReceiveSoftSeconds + catchUp;
            double hardDeadline = start + ReceiveHardSeconds + catchUp;
            ReceivedPacket received = null;
            try
            {
                // R08（细则 §9.5）：三个互相独立的预算。
                //   attempts        —— 这一帧"试了几次"（native 读 + deferred 排出），
                //                      把**所有**路径都关进同一个条数上限；
                //   nativeRemaining —— 还能从 native 物理读多少条（按 adapter 的消费计数差量扣）；
                //   processed       —— 交给业务层处理了多少条。
                // 旧实现只有 processed：被 native 读掉但拒收/坏身份的包不涨 processed，
                // 一帧就能整批灌进来（审查 R08 的反例）。
                int processed = 0;
                int attempts = 0;
                int nativeRemaining = MaxDatagramsPerFrame;
                bool nativeUnavailable = false;
                // Alternate lanes across frames too: one expensive handler must
                // not permanently prevent either lane from getting a turn.
                while (processed < MaxDatagramsPerFrame && attempts < MaxDatagramsPerFrame)
                {
                    if (received != null)
                    {
                        received.Release();
                        received = null;
                    }
                    if (profileClock.Elapsed.TotalSeconds > hardDeadline) { CountReceiveHardStop(); break; }
                    bool nativeReady = !nativeUnavailable && activeTransport != null
                        && activeTransport.State != TransportState.Closed
                        && activeTransport.State != TransportState.Failed;
                    // Receive consumes the packet even if our backlog cannot fit
                    // it. Reserve one worst-case datagram before asking the adapter.
                    int nativeMaximum = nativeReady ? activeTransport.MaxDatagramBytes : 0;
                    bool nativeRoom = nativeMaximum > 0 && nativeMaximum <= DeferredQueueByteCapacity
                        && deferredDatagrams.Count < DeferredQueueCapacity
                        && deferredQueueBytes <= DeferredQueueByteCapacity - nativeMaximum;
                    if (deferredDatagrams.Count > 0 && (receivePreferDeferred || !nativeReady || !nativeRoom))
                    {
                        receivePreferDeferred = false;
                        attempts++;
                        // R12（计划 15.2 第 4 条）：deferred drain **不算物理收包**——
                        // 它是把上一帧已经读进来的数据报再处理一遍。物理收包的唯一拥有者是 adapter。
                        DeferredDatagram deferred = deferredDatagrams.Dequeue();
                        received = deferred.Packet;
                        PeerHandle bufferedFrom = received.peer;
                        long bufferedReceived = deferred.ReceivedTicks;
                        int bufferedCount = received.count;
                        if (udpTransport != null && UsesUdpTransport && bufferedFrom.endpoint != null)
                            udpTransport.DeferredDrains++;
                        deferredQueueBytes -= bufferedCount;
                        if (deferredQueueBytes < 0) deferredQueueBytes = 0;
                        // F8: this datagram was already counted as one physical
                        // receive (packetsIn/PerfReceiveBytes) when the socket
                        // handed it over; counting it again here inflated the
                        // traffic statistics by every deferred packet.  The drain
                        // is accounted separately.
                        deferredDrainedPackets++;
                        deferredDrainedBytes += bufferedCount;
                        // R08（细则 §9.5）：入队时通过的授权不代表现在仍成立（peer 可能已离场，
                        // 或 lobby 名册已把它移除）。排出前按**当前**状态重新授权；attempts
                        // 已经扣过，所以无效 deferred 不能绕过条数上限。
                        if (received.Owner != null && received.Owner.IsClosed) continue;
                        byte[] buffered = received.buffer;
                        int bufferedOffset = received.offset;
                        if (!AuthorizeReceivedDatagram(received)) continue;
                        if (received.connectionToken != 0UL
                            && (steamSocketsTransport == null || !steamSocketsTransport.IsCurrentReceivedPacket(received))) continue;
                        long bufferedStart = profileClock.ElapsedTicks;
                        pendingDatagramQueueDelay = ProfileSeconds(bufferedStart - bufferedReceived);
                        HandlePacket(buffered, bufferedOffset, bufferedCount, bufferedFrom);
                        double bufferedMs = ProfileSeconds(profileClock.ElapsedTicks - bufferedStart) * 1000.0;
                        if (profileEnabled) ProfileDatagram(buffered, bufferedOffset, bufferedCount, bufferedStart, bufferedReceived);
                        byte bufferedType = InnerTypeOf(buffered, bufferedOffset, bufferedCount);
                        if (bufferedMs > perfWorstHandlerMs)
                        {
                            perfWorstHandlerMs = bufferedMs;
                            perfWorstHandlerType = bufferedType;
                        }
                        PerfFrameItem(bufferedMs);
                        if (bufferedMs > 20.0)
                            LogBoth("SLOW PACKET (deferred) outer=0x"
                                + (bufferedCount > 4 ? buffered[bufferedOffset + 4].ToString("X2") : "??")
                                + " inner=0x" + bufferedType.ToString("X2")
                                + " len=" + bufferedCount + " ms=" + bufferedMs.ToString("0"));
                        processed++;
                        continue;
                    }
                    if (!nativeReady || !nativeRoom)
                    {
                        if (nativeReady) CountReceiveHardStop();
                        break;
                    }
                    receivePreferDeferred = true;
                    // R14（计划 5.2）：`PendingBytes` 退出控制流契约后，这里只剩 UDP 专有的
                    // "内核里还有多少字节可读"这个**诊断**读数（Sockets 侧没有对应概念，用 0 代替）。
                    ILanDrainReceive hybridReceive = activeTransport as ILanDrainReceive;
                    if (hybridReceive == null && UsesUdpTransport && udpTransport != null)
                        ProfileKernelPendingBytes(udpTransport.PendingBytes);
                    double now = profileClock.Elapsed.TotalSeconds;
                    if (now > hardDeadline)
                    {
                        // Budget spent: leave the rest in the OS socket buffer.
                        // Reading on (even just to defer) would keep spending
                        // main-thread time we have already decided not to.
                        CountReceiveHardStop();
                        break;
                    }
                    bool pastSoft = now > softDeadline;
                    // R12（计划 15.2 第 2/4 条）：接收走 adapter，**物理收包计数由 adapter 拥有**。
                    // R13.3：adapter 是**本局选定的那个**（UDP 或 Steam），不是写死的 UDP。
                    // R14（计划 5.2）：四态显式区分"没包"/"有包"/"读掉了但拒收"/"adapter 不能继续"。
                    long beforeRead = 0L;
                    bool trackSocketsBudget = socketsForReceive != null
                        && (activeTransport == socketsForReceive || UsesUdpTransport);
                    if (trackSocketsBudget)
                    {
                        // R08（细则 §9.5）：native 读预算用完、且 staging 里也没货时停泵；
                        // staging 里还有货就继续——那批包已经付过物理读取代价了。
                        // 混联模式下仅把 Sockets 拉取额度置 0，保留 UDP 队列正常抽干。
                        if (nativeRemaining <= 0 && socketsForReceive.StagedCount == 0)
                        {
                            if (activeTransport == socketsForReceive) { nativeUnavailable = true; continue; }
                            socketsForReceive.SetReceiveBatchLimit(0);
                        }
                        else
                        {
                            // §8.3：把"这一帧还能读多少条（native 预算）"与"staging 还剩几个空位"
                            // 一起给 adapter，让一次批量读不超过预算、也不把 staging 挤爆。
                            int free = socketsForReceive.StagingCapacity - socketsForReceive.StagedCount;
                            socketsForReceive.SetReceiveBatchLimit(nativeRemaining < free ? nativeRemaining : free);
                        }
                        beforeRead = socketsForReceive.ReceiveMessagesReceived;
                    }
                    attempts++;
                    if (lanDrainOwner != hybridReceive)
                    {
                        lanDrainOwner = hybridReceive;
                        lanDrained = false;
                    }
                    ReceiveResult receivedResult = hybridReceive == null ? activeTransport.Receive(out received)
                        : hybridReceive.Receive(out received, ref lanDrained);
                    if (trackSocketsBudget)
                    {
                        // 物理收包预算按 adapter 的**消费**计数差量扣减：被流控/校验拒收的槽位
                        // 也确实花掉了一次 native 读取机会，所以这里只加回 attempts 之外的
                        // 空间——attempts/processed 都不加回（细则 §9.5）。
                        long consumed = socketsForReceive.ReceiveMessagesReceived - beforeRead;
                        nativeRemaining -= (int)Math.Min((long)nativeRemaining, Math.Max(0L, consumed));
                    }
                    if (receivedResult == ReceiveResult.Fatal)
                    {
                        // adapter 自己已经不可继续（UDP：句柄已关/已 Dispose；Steam：adapter 已 Failed）。
                        // 这里明确计数后停泵，**不**把"不能继续"静默当成"这一帧没包"。
                        receiveFatal++;
                        CountReceiveHardStop();
                        break;
                    }
                    if (receivedResult == ReceiveResult.Rejected)
                    {
                        // 确实消费掉了一个条目（授权拒绝 / 超限读掉 / sender 无法解析），只是没交给业务层。
                        // 本帧继续排空：不计数成"没有进展"，否则剩下的包要等到下一帧。
                        receiveRejected++;
                        continue;
                    }
                    if (receivedResult != ReceiveResult.Packet || received == null)
                    {
                        // Empty stops this lane, not the remaining buffered work.
                        nativeUnavailable = true;
                        continue;
                    }
                    // R13.3：来源是 transport-neutral 句柄。UDP 实现里它带 endpoint，
                    // Steam 实现里它来自 `ReadP2PPacket` 返回的**真实** SteamID。
                    PeerHandle from = received.peer;
                    byte[] data = received.buffer;
                    int offset = received.offset, count = received.count;
                    if (data == null || offset < 0 || count < 0 || offset > data.Length - count)
                    {
                        receiveRejected++;
                        continue;
                    }
                    if (!from.IsValid)
                    {
                        // 没有可归属来源的包不许进入业务层：身份不明就不是这个会话的包。
                        pumpUnattributed++;
                        continue;
                    }
                    // R13.3（计划 16.2 第 6 条）：Steam 会话里 sender 必须来自 lobby 的预期名册。
                    // 主机不接受名册外的 P2P 会话，客户端只认 host——这条闸门在业务层之前。
                    // R08（细则 §9.5）：与 deferred 排出共用同一个"现在仍授权吗"判据。
                    if (!AuthorizeReceivedDatagram(received)) continue;
                    // R09（细则 §10.3）：adapter 交出来的是用 SDK 时钟换算过的本机秒
                    // （与 profileClock 同源），这里一次性转成 ticks——deferred 与立即处理
                    // 两条路径都用这一个值，不再各自取"现在"。
                    long receivedTicks = PacketReceivedTicks(received, profileClock.ElapsedTicks);
                    packetsIn++;
                    // R6-P12: how many baseline chunk datagrams were actually read from
                    // the socket, so "delivered by the proxy but never handled" can be
                    // split into "never read" (wire/buffer) vs "read then lost in the
                    // receive path" without guessing.
                    byte innerType = InnerTypeOf(data, offset, count);
                    if (innerType == MsgGoopChunk) goopChunkReadFromSocket++;
                    if (innerType == MsgEnemySnap) snapReadFromSocket++;
                    PerfReceiveBytes(count);
                    if ((pastSoft || deferredDatagrams.Count > 0) && !IsBudgetExemptDatagram(data, offset, count))
                    {
                        // Bulk work must not push replaceable state or lifecycle
                        // events out of this frame, so it goes to the bounded
                        // backlog and the critical traffic behind it keeps
                        // flowing up to the hard allowance.
                        if (deferredDatagrams.Count >= DeferredQueueCapacity
                            || deferredQueueBytes + count > DeferredQueueByteCapacity)
                        {
                            pumpOverflow++;
                            pumpOverflowBytes += count;
                            // R6-P12: a dropped datagram that no later retry can
                            // reconstruct is counted by type family; the baseline
                            // belongs to the retry-able family only because it has a
                            // replay path, and that path must stay visible.
                            // R6-P12: this must use the UNWRAPPED type - the goop
                            // baseline rides the world envelope, so a data[4] test
                            // never saw it (the counter was blind to exactly the
                            // datagrams it was added for).
                            if (innerType == MsgGoopChunk) goopChunkBacklogDrops++;
                            if (innerType == MsgGoopBaselineBegin) goopBaselineBacklogDrops++;
                            // Round 3: the op family is now exempt above, so this can only fire for a
                            // build that predates that change - which is exactly why it is counted:
                            // "the receiver never applied these ids" had no per-type number before.
                            byte droppedType = innerType;
                            if (droppedType == MsgGoopOps || droppedType == MsgGoopRequest
                                || droppedType == MsgGoopBaselineApplied) goopOpBacklogDrops++;
                            // P3 §8.4：溢出丢的是**本地排队**，SDK 不会补发 ⇒ 可丢语义（State 快照/
                            // 心跳）按设计丢（下一份快照或周期性重发会覆盖），不可丢语义逐连接计数并在
                            // 超限时升级。`IsBudgetExemptDatagram` 豁免的家庭进不到这里，所以能到这里的
                            // 不可丢家庭说明 backlog 连它们都挤掉了——正是必须可见的那种事故。
                            if (!EtgMultiplayerTransportPolicy.IsLossTolerant(droppedType))
                            {
                                Peer overflowPeer;
                                peers.TryGetValue(from, out overflowPeer);
                                NoteUntoleratedDrop(overflowPeer, droppedType, "receive-backlog-overflow");
                            }
                            CountReceiveHardStop();
                            break;
                        }
                        pumpDeferred++;
                        if (innerType == MsgGoopChunk) goopChunkPumpDeferred++;
                        ProfileDeferred();
                        deferredDatagrams.Enqueue(new DeferredDatagram(received, receivedTicks));
                        deferredQueueBytes += count;
                        received = null;
                        // Plan 7.1: the 200-datagram protection counts every
                        // type together, including datagrams parked in the raw
                        // backlog (review P2-12).
                        processed++;
                        continue;
                    }
                    double handleStart = Time.realtimeSinceStartup;
                    // R09（细则 §10.3）：同帧立即处理**不等于**零排队——这条包可能在本帧的
                    // 批量读取里和别的包一起被读进来，排在前面的包先被处理掉。
                    // 以前这里恒写 0，等于把原生批次里的排队时间从延迟统计里删掉。
                    pendingDatagramQueueDelay = Math.Max(0.0,
                        ProfileSeconds(profileClock.ElapsedTicks - receivedTicks));
                    // R6-P12: a chunk datagram that is handed to HandlePacket here but
                    // never reaches the dispatcher can only be lost inside HandlePacket
                    // (every gate there is counted), so this number splits the
                    // "read 512 / dispatched 128" gap definitively.
                    if (innerType == MsgGoopChunk) goopChunkHandedToPacket++;
                    // R09（细则 §10.3）：处理耗时从"处理开始"算，而 receivedTicks 是这条包真正
                    // 到达（native 收到）的时刻——两者分开传，ProfileDatagram 才能把
                    // 原生批次排队也计入 receivedAt→appliedAt。
                    long handlerStartTicks = profileClock.ElapsedTicks;
                    HandlePacket(data, offset, count, from);
                    double handleMs = (Time.realtimeSinceStartup - handleStart) * 1000.0;
                    // A single datagram handler can be the whole frame's receive
                    // cost (a big snapshot or mesh chunk).  It is a measured
                    // item for the per-frame budget classification, so it has to
                    // be recorded as one instead of showing up as unexplained
                    // over-budget work.
                    PerfFrameItem(handleMs);
                    if (profileEnabled) ProfileDatagram(data, offset, count, handlerStartTicks, receivedTicks);
                    if (handleMs > perfWorstHandlerMs)
                    {
                        perfWorstHandlerMs = handleMs;
                        perfWorstHandlerType = innerType;
                    }
                    if (handleMs > 2.0 && slowHandlerSamples.Count < 8)
                        slowHandlerSamples.Add(handleMs.ToString("0.00") + "@0x"
                            + innerType.ToString("X2") + " len=" + count);
                    if (handleMs > 20.0 && Time.unscaledTime - slowPacketLogAt > 1.0f)
                    {
                        // Pathological handler only.  A low threshold is a
                        // debugging tool, not a shipped one: LogBoth flushes a
                        // file and runs inside the receive pump, so logging at
                        // 1/s measurably inflates the receive p99 it is meant to
                        // explain (a 2ms threshold pushed it to ~5ms).
                        slowPacketLogAt = Time.unscaledTime;
                        LogBoth("SLOW PACKET outer=0x" + (count > 4 ? data[offset + 4].ToString("X2") : "??")
                            + " inner=0x" + innerType.ToString("X2")
                            + " len=" + count + " ms=" + handleMs.ToString("0.00"));
                    }
                    processed++;
                }
                // Empty disarms catch-up. A time/count stop without reaching
                // Empty arms only the next pump; PendingBytes stays diagnostic.
                udpClientReceiveLimited = udpClient && activeTransport == udpTransport
                    && !nativeUnavailable && processed > 0;
            }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
            finally
            {
                if (received != null)
                {
                    received.Release();
                }
            }
            if (socketsForReceive != null)
            {
                // §8.3：这一帧真正从 native 读出来的条数（含还没交付、留在 staging 的那些）。
                long readNow = socketsForReceive.ReceiveMessagesReceived - socketsReadBefore;
                if (readNow > 0) receivePhys += readNow;
                receiveStaged = socketsForReceive.StagedCount;
                if (receiveStaged > 0) receiveStagedFrames++;
            }
            // R6-P12: datagrams that arrived but were left in the kernel buffer when
            // the pump stopped are the receive-side loss that is otherwise invisible
            // (the kernel drops them on overflow without telling anyone).
            {
                // R12：可读字节数也走 adapter。`udp.Available` 是唯一还能读到 socket 的地方，
                // 留着它就等于留了一条绕过边界的路。
                ILanDrainReceive hybrid = activeTransport as ILanDrainReceive;
                int left = udpTransport == null || (hybrid != null && lanDrained && lanDrainOwner == hybrid)
                    ? 0 : udpTransport.PendingBytes;
                if (left > 0)
                {
                    if (hybrid != null) ProfileKernelPendingBytes(left);
                    pumpFramesWithLeftover++;
                    if (left > pumpLeftoverPeak) pumpLeftoverPeak = left;
                    if (left > pumpLeftoverEpochPeak) pumpLeftoverEpochPeak = left;
                    goopChunkPumpLeftover += left;
                }
            }
            // Whole receive path for this frame (read + validate + handle):
            // this is the plan's "主线程收包处理" gate.
            double frameReceiveMs = ProfileSeconds(profileClock.ElapsedTicks - pumpStartTicks) * 1000.0;
            PerfReceive(frameReceiveMs);
            if (frameReceiveMs > 2.5) perfSlowReceiveFrames++;
        }

        private bool CurrentConsumableHost(PeerHandle from)
        {
            Peer host;
            return IsClient && sessionStarted && from.Equals(manualPeer) && currentEnvelopeBinding != 0
                && remotePlayers.TryGetValue(0, out host) && RemoteIdentityAdmitted(0, currentEnvelopeBinding, host);
        }

        private void HandleWorldPacket(byte[] data, PeerHandle from)
        {
            // R6-P12: entry counter for the baseline chunk type - the dispatcher is the
            // first place the type chain runs, so this separates "never entered" from
            // "entered and consumed by an earlier branch".
            if (data[4] == MsgGoopChunk) hwpChunkEntered++;
            // `MsgRunStats` 的两级计数：进没进 dispatch、进没进它自己的 case。
            // 客户端 `app=try0` 时这两级一放就能分出是"包没到"还是"到了被前面吃掉"。
            if (data[4] == MsgRunStats) hwpStatsEntered++;
            byte type = data[4];
            if (type == MsgFloorDescriptor)
            {
                AcceptFloorDescriptor(data);
                return;
            }

            if (type == MsgSessionStart || type == MsgFloorSync)
            {
                // Legacy 0x04/0x05 cannot supply authoritative run rules. Only 0x0B starts a floor.
                return;
            }

            if (type == StateFrameCoalesceWire.Message)
            {
                HandleStateCoalescedBatch(data, from, true);
                return;
            }

            if (TryDownProgressAndActors(type, data, from)) return;
            if (TryDownProjectilesAndEconomy(type, data, from)) return;
            if (TryDownBossEffects(type, data)) return;
            if (TryDownPlayerPresentation(type, data)) return;
            if (TryDownSceneAndRoom(type, data, from)) return;
            if (TryDownActionsAndCorpses(type, data, from)) return;
            if (TryDownEnemyAndChallenge(type, data)) return;
            if (TryDownRunAndEquipment(type, data, from)) return;
        }

        private bool TryDownProgressAndActors(byte type, byte[] data, PeerHandle from)
        {
            if (type == MsgHuntProgress)
            {
                HandleHuntProgress(data);
                return true;
            }
            else if (type == MsgEnemyKillProgress)
            {
                if (IsClient) HandleEnemyKillProgress(data);
                return true;
            }
            else if (type == MsgBossFlagProgress)
            {
                if (IsClient) DispatchBossFlagProgress(data);
                return true;
            }
            else if (type == MsgEnemySnap)
            {
                if (IsClient) HandleEnemySnap(data);
                return true;
            }
            else if (type == MsgEnemyRemove)
            {
                // 前 400 批都计数；前 12 条里有大 ID 才记录整段前缀。
                if (IsClient && enemyRemoveArrivals < 400)
                {
                    enemyRemoveArrivals++;
                    int observed = 0;
                    bool interesting = false;
                    int count = data.Length > 6 ? Math.Min((int)data[6], 12) : 0;
                    for (; observed < count; observed++)
                    {
                        int at = 8 + 3 * observed;
                        if (at + 2 > data.Length) break;
                        if (BitConverter.ToUInt16(data, at) >= 20) interesting = true;
                    }
                    if (interesting)
                    {
                        var line = new StringBuilder("enemy removal arrival #").Append(enemyRemoveArrivals).Append(" ids=");
                        for (int i = 0; i < observed; i++)
                        {
                            if (i != 0) line.Append(',');
                            line.Append((int)BitConverter.ToUInt16(data, 8 + 3 * i));
                        }
                        LogBoth(line.ToString());
                    }
                }
                if (IsClient) HandleEnemyRemove(data);
                return true;
            }
            else if (type == MsgEnemyDeath)
            {
                // R10.3: the descriptor always precedes the terminal for the same entity in the same tick,
                // so a receiver that sees this case has the death's own inputs by the time the replica is
                // retired.  (The first build registered it in the host's client-message chain instead, and
                // the wire showed the packets delivered while no process ever handled one.)
                if (IsClient) HandleEnemyDeath(data);
                return true;
            }
            else if (type == MsgRoomSeal)
            {
                if (IsClient) HandleRoomSeal(data);
                return true;
            }
            else if (type == MsgEnemySpawn)
            {
                if (IsClient) HandleEnemySpawn(data);
                return true;
            }
            else if (type == ProjectileDescriptorWire.MsgEnemyTerminalDefinition)
            {
                // Host -> client only (plan 8.2.3): the reply to a directed
                // template request.  A client never sends it, so the host has no
                // dispatch case and cannot be made to cache a foreign guid.
                if (IsClient) HandleEnemyTerminalDefinition(data);
                return true;
            }
            else if (type == ProjectileDescriptorCatalog.MsgTemplateCatalog)
            {
                // Host -> client only (plan 8.2.1): the negotiated descriptor
                // table.  A client installs a complete, fingerprint-verified table
                // and requests it again when an id or fingerprint is unknown.
                if (IsClient) HandleTemplateCatalogChunk(data);
                return true;
            }
            else if (type == MsgEnemyHitAck)
            {
                HandleEnemyHitAck(data);
                return true;
            }
            else if (type == WireProtocol.MsgEnemyHitBatchAck)
            {
                HandleEnemyHitBatchAck(data);
                return true;
            }
            else if (type == WireProtocol.MsgPlayerPoseBatch)
            {
                HandlePlayerPoseBatch(data, from);
                return true;
            }
            else if (type == MsgRunStats)
            {
                runStatsDispatchReached++;
                HandleRunStats(data);
                return true;
            }
            return false;
        }

        private bool TryDownProjectilesAndEconomy(byte type, byte[] data, PeerHandle from)
        {
            if (type == MsgProjectileSnapshot) { HandleProjectileSnapshot(data); return true; }
            else if (type == MsgProjectileRemove) { HandleProjectileRemove(data); return true; }
            else if (type == ProjectileDestroyAudioWire.Message) { if (IsClient) HandleProjectileDestroyAudio(data); return true; }
            else if (type == MsgProjectileContactAck) { pendingProjectileContacts.Remove(BitConverter.ToUInt32(data, 8)); return true; }
            else if (type == ProjectileReflectionTransportWire.Message) { HandleProjectileReflectionTransport(data, from); return true; }
            else if (type == MsgVitalsSnapshot) { HandleVitalsSnapshot(data); return true; }
            else if (type == MsgSpiceState) { if (IsClient) HandleSpiceState(data); return true; }
            else if (type == MsgPickupSpawn) { if (IsClient) HandlePickupSpawn(data); return true; }
            else if (type == MsgSellPickup) { if (IsClient) HandleSellPickup(data); return true; }
            else if (type == MsgSellControl) { if (IsClient) HandleSellControl(data, from); return true; }
            else if (type == RatTheftVisualWire.Message) { if (IsClient) HandleRatTheftVisual(data); return true; }
            else if (type == MsgGoopOps) { if (IsClient) HandleGoopOps(data); return true; }
            else if (type == MsgGoopRequest) { if (IsClient) HandleGoopWatermark(data); return true; }
            else if (type == MsgGoopDefinitions) { if (IsClient) HandleGoopDefinitions(data); return true; }
            else if (type == MsgGoopBaselineBegin) { if (IsClient) HandleGoopBaselineBegin(data); return true; }
            else if (type == MsgGoopChunk)
            {
                // R6-P12 localization: a chunk datagram that reached the dispatcher is
                // counted here, and one that reached the handler is counted there, so
                // "delivered but neither accepted nor rejected" can be attributed to
                // the layer that dropped it.
                goopChunkDispatchSeen++;
                if (IsClient) HandleGoopChunk(data);
                return true;
            }
            else if (type == MsgGoopBaselineEnd) { if (IsClient) HandleGoopBaselineEnd(data); return true; }
            else if (type == MsgGoopBaselineApplied) { if (hosting) HandleGoopBaselineApplied(data, from); return true; }
            else if (type == MsgCoinSpawn) { if (IsClient) HandleCoinSpawn(data); return true; }
            else if (type == MsgCoinRemove) { if (IsClient) HandleCoinRemove(data); return true; }
            else if (type == MsgCoinGrant) { if (IsClient) HandleCoinGrant(data); return true; }
            else if (type == MsgCoinAdopt) { if (IsClient) HandleCoinAdopt(data); return true; }
            else if (type == MsgCoinLedger) { if (IsClient) HandleCoinLedger(data); return true; }
            else if (type == MsgCoinResult) { if (IsClient) HandleCoinResult(data); return true; }
            else if (type == MsgCoinBaseline) { if (IsClient) HandleCoinBaselineChunk(data); return true; }
            else if (type == PersonalCoinRules.MsgCoinPersonalCredit) { if (IsClient) HandleCoinPersonalCredit(data, null); return true; }
            else if (type == MsgPickupRemove) { if (IsClient) HandlePickupRemove(data); return true; }
            else if (type == MsgPickupDropAck) { if (IsClient) HandlePickupDropAck(data); return true; }
            else if (type == MsgNpcTradeReply) { if (IsClient) HandleNpcTradeReply(data); return true; }
            else if (type == MsgPickupReject) { if (IsClient) HandlePickupReject(data); return true; }
            else if (type == MsgSettlement) { HandleSettlement(data); return true; }
            else if (type == MsgCoopLife) { if (IsClient) HandleCoopLife(data); return true; }
            else if (type == GunSoulResetWire.Message) { if (IsClient) HandleGunSoulReset(data); return true; }
            else if (type == GunSoulResetWire.AckMessage) { if (IsClient) HandleGunSoulAck(data, mySlot); return true; }
            return false;
        }

        private bool TryDownBossEffects(byte type, byte[] data)
        {
            if (type == MsgBossState) { if (IsClient) HandleBossState(data); return true; }
            else if (type == BossDialogueWire.Message) { if (IsClient) HandleBossDialogue(data); return true; }
            else if (type == BossPartsWire.MsgBossParts) { if (IsClient) HandleBossParts(data); return true; }
            else if (type == BossChildrenWire.MsgBossChildren) { if (IsClient) HandleBossChildren(data); return true; }
            else if (type == MsgMinigameAuthority) { if (IsClient) HandleMinigameAuthority(data); return true; }
            else if (type == MsgMeduziVisual) { if (IsClient) HandleMeduziVisual(data); return true; }
            else if (type == MsgMeduziProjectileVisual) { if (IsClient) HandleMeduziProjectileVisual(data); return true; }
            else if (type == MsgMeduziAnimation) { if (IsClient) HandleMeduziAnimation(data); return true; }
            else if (type == MsgMeduziEvent) { if (IsClient) HandleMeduziEvent(data); return true; }
            else if (type == MeduziCorpseWire.Message) { if (IsClient) HandleMeduziCorpseTerminal(BitConverter.ToUInt16(data, 8)); return true; }
            else if (type == EnemyLaserWire.MsgEnemyLaser) { if (IsClient) HandleEnemyLaser(data); return true; }
            else if (type == DaggerReticleWire.Message) { if (IsClient) HandleDaggerReticles(data); return true; }
            else if (type == StatueEyeWire.Message) { if (IsClient) HandleStatueEye(data); return true; }
            else if (type == GullOutroWire.Message) { if (IsClient) HandleGullOutro(data); return true; }
            else if (type == RoomLightingWire.Message) { if (IsClient) HandleRoomLighting(data); return true; }
            else if (type == BashelliskDeathWire.Message) { if (IsClient) HandleBashelliskDeath(data); return true; }
            else if (type == MimicBeamWire.Message) { if (IsClient) HandleMimicBeam(data); return true; }
            else if (type == DragunIntroWire.Message) { if (IsClient) HandleDragunIntro(data); return true; }
            else if (type == MineFlayerTrailWire.Message) { if (IsClient) HandleMineFlayerTrail(data); return true; }
            else if (type == CannonbalrogSmokeWire.Message) { if (IsClient) HandleCannonbalrogSmoke(data); return true; }
            else if (type == DemonWallDeathWire.Message) { if (IsClient) HandleDemonWallDeath(data); return true; }
            else if (type == HelicopterDeathWire.Message) { if (IsClient) ApplyHelicopterDeath(data); return true; }
            else if (type == EnemyExplosionWire.Message) { if (IsClient) HandleEnemyExplosionVisual(data); return true; }
            else if (type == CompatExploderVfxWire.Message) { if (IsClient) HandleCompatExploderVfx(data); return true; }
            else if (type == FuselierTrapWire.Message) { if (IsClient) HandleFuselierTraps(data); return true; }
            else if (type == ReinforcementVfxWire.Message) { if (IsClient) HandleReinforcementVfx(data); return true; }
            return false;
        }

        private bool TryDownPlayerPresentation(byte type, byte[] data)
        {
            if (type == AuthoredAudioDeliveryWire.Message) { if (IsClient) HandleAuthoredAudioDelivery(data); return true; }
            else if (type == PlayerImpactAudioWire.Message) { if (IsClient) HandlePlayerImpactAudio(data); return true; }
            // #639：玩家着火跨阈值红径向爆点（主机 → 全体；客机只调原生同一串粒子调用）。
            else if (type == PlayerBurnBurstWire.Message) { if (IsClient) HandlePlayerBurnBurst(data); return true; }
            else if (type == CoopSignalWire.Message) { if (IsClient) HandleCoopSignal(data); return true; }
            // #640/#647：玩家道具一次性 poof（主机 → 全体；客机按 itemId 取同一份 prefab 重放）。
            else if (type == PlayerItemPoofWire.Message) { if (IsClient) HandlePlayerItemPoof(data); return true; }
            else if (type == CompatAttachedVfxWire.Message) { if (IsClient) HandleCompatAttachedVfx(data); return true; }
            // PR17：固定世界坐标的一次性物品特效（0x3F，纯视觉只播一次）。
            else if (type == CompatWorldPointVfxWire.Message) { if (IsClient) HandleCompatWorldPointVfx(data); return true; }
            else if (type == PlayerDustWire.Message) { if (IsClient) HandlePlayerDust(data); return true; }
            else if (type == ConsumablePickupVfxWire.Message) { if (IsClient) HandleConsumablePickupVfx(data); return true; }
            // #642：可踢物 Interact 的那一声（主机 → 全体；客机在 host primary 的位置重放一次）。
            else if (type == KickableKickAudioWire.Message) { if (IsClient) HandleKickableKickAudio(data); return true; }
            // #643：玩家围巾的持续网格（主机 → 全体；客机按槽位重建自己那份表现）。
            else if (type == ScarfMeshWire.Message) { if (IsClient) HandleScarfMesh(data); return true; }
            else if (type == PlayerCheeseWire.Message) { if (IsClient) AcceptPlayerCheese(PlayerCheeseWire.ReadValidated(data)); return true; }
            else if (type == PlayerCardboardWire.Message) { if (IsClient) AcceptPlayerCardboard(PlayerCardboardWire.ReadValidated(data)); return true; }
            else if (type == MsgPlayerCigaretteState || type == MsgPlayerCigaretteEvent)
            { if (IsClient) ReceivePlayerCigarette(data); return true; }
            else if (type == MsgPlayerDownwellAfterImageState || type == MsgPlayerDownwellAfterImageEvent)
            { if (IsClient) ReceivePlayerDownwellAfterImage(data); return true; }
            else if (type == MsgPlayerCosmic) { if (IsClient) ReceivePlayerCosmic(data); return true; }
            else if (type == MsgCompatPersistentVisual) { if (IsClient) ReceiveCompatPersistentVisual(data); return true; }
            else if (type == MsgPlayerBattleStandardState) { if (IsClient) ReceivePlayerBattleStandard(data); return true; }
            else if (type == MsgPlayerRageFaceState || type == MsgPlayerRageFaceEvent) { if (IsClient) ReceivePlayerRageFace(data); return true; }
            else if (type == MsgPlayerJetpackState) { if (IsClient) ReceivePlayerJetpack(data); return true; }
            else if (type == MsgGunLightState) { if (IsClient) ReceiveGunLight(data); return true; }
            else if (type == MsgTalkingGunState) { if (IsClient) ReceiveTalkingGun(data); return true; }
            else if (type == MsgBlackHoleState || type == MsgBlackHoleEnd) { if (IsClient) ReceiveBlackHole(data); return true; }
            else if (type == MsgInstantSingleVisual) { if (IsClient) ReceiveInstantSingleVisual(data); return true; }
            else if (type == MsgCompatProjectileImpactVfx) { if (IsClient) ReceiveCompatProjectileImpactVfx(data); return true; }
            else if (type == MsgPlayerArmorDrop) { if (IsClient) HandlePlayerArmorDrop(data); return true; }
            else if (type == MovingHazardWire.Message) { if (IsClient) HandleMovingHazards(data); return true; }
            // #220：主机对客机上行帧的接收 ACK（客机只用于停止自己的重发窗口）。
            else if (type == AuthoredAudioDeliveryWire.AckMessage) { if (IsClient) HandleAuthoredAudioUplinkAck(data); return true; }
            return false;
        }

        private bool TryDownSceneAndRoom(byte type, byte[] data, PeerHandle from)
        {
            if (type == TreadnaughtPresentationWire.Message) { if (IsClient) HandleTreadnaughtPresentation(data); return true; }
            else if (type == BeholsterChargeWire.Message) { if (IsClient) HandleBeholsterCharge(data); return true; }
            else if (type == BabyDragunWire.Message || type == BabyDragunWire.MsgBabyDragunPose) { if (IsClient) HandleBabyDragun(data); return true; }
            else if (type == BossDeathViewWire.MsgBossDeathView) { if (IsClient) HandleBossDeathView(data); return true; }
            else if (type == PastSceneWire.Message || type == PastSceneWire.MsgPastSceneControl) { if (IsClient) HandlePastScene(data); return true; }
            else if (type == BossMusicWire.Message) { if (IsClient) HandleBossMusic(data); return true; }
            else if (type == BossActorVisualWire.Message) { if (IsClient) HandleBossActorVisual(data); return true; }
            else if (type == LichCosmicWire.Message) { if (IsClient) HandleLichCosmic(data); return true; }
            else if (type == EnemyVfxWire.Message) { if (IsClient) HandleEnemyVfx(data); return true; }
            else if (type == EnemyChildAnimatorWire.Message) { if (IsClient) HandleEnemyChildAnimator(data); return true; }
            else if (type == MsgSuperhotState) { if (IsClient) HandleSuperhotState(data); return true; }
            else if (type == MsgRocketState) { if (IsClient) HandleRocketState(data); return true; }
            else if (type == MsgRocketEnd) { if (IsClient) HandleRocketEnd(data); return true; }
            else if (type == MsgRoomState) { if (IsClient) HandleRoomState(data); return true; }
            else if (type == DrillRoomWire.Message) { if (IsClient) HandleDrillRoomEvent(data); return true; }
            else if (type == MsgTableFlip) { if (IsClient) HandleTableFlip(data); return true; }
            else if (type == MsgEnvironmentState) { if (IsClient) HandleEnvironmentState(data); return true; }
            else if (type == CrestOfferingWire.Message) { if (IsClient) HandleCrestOfferingPacket(data, from); return true; }
            else if (type == MsgGenAuthority) { if (IsClient) HandleGenAuthorityChunk(data); return true; }
            return false;
        }

        private bool TryDownActionsAndCorpses(byte type, byte[] data, PeerHandle from)
        {
            if (type == MsgBlankBossCap)
            {
                // DispatchWorldEnvelope has already sliced out the inner frame, so its header starts at 0.
                if (CurrentConsumableHost(from) && data.Length == 8 + BlankBossCapWire.WireByteLength)
                    TryHandleBlankBossCapPacketFromHost(data, 8, BlankBossCapWire.WireByteLength);
                return true;
            }
            else if (type == MsgBlankUsed) { if (IsClient) HandleBlankRelay(data); return true; }
            // R9.2: the host's answer to a submitted active-item strike, for every peer (the owner
            // stops retransmitting, everyone plays the item's own effect at the accepted point).
            else if (type == MsgActiveItemUsed) { HandleActiveItemUsed(data); return true; }
            else if (type == MsgDamageCredit) { HandleDamageCredit(data); return true; }
            else if (type == MsgBlankAck) { HandleBlankAck(data); return true; }
            else if (type == MsgEnvironmentAck) { if (IsClient) HandleEnvironmentAck(data); return true; }
            else if (type == MsgMineCartState) { if (IsClient) HandleMineCartState(data); return true; }
            else if (type == MsgSpectrePhase) { if (IsClient) HandleSpectrePhase(data); return true; }
            else if (type == MsgPlayerName) { HandlePlayerNamePacket(data); return true; }
            else if (type == MsgLeaveSession) { if (IsClient) HandleRemoteLeave(); return true; }
            else if (type == MsgBossAssembly) { if (IsClient) HandleBossAssembly(data); return true; }
            else if (type == DoorLordSceneWire.Message) { if (IsClient) HandleDoorLordScene(data); return true; }
            else if (type == MsgPickupShareResult) { if (IsClient) HandlePickupShareResult(data); return true; }
            else if (type == MsgPlayerShots) { if (IsClient) HandlePlayerShots(data); return true; }
            else if (type == MsgPlayerShotEnds) { if (IsClient) HandlePlayerShotEnds(data); return true; }
            else if (type == BigShotgunWire.Message) { if (IsClient) HandleBigShotgunVisual(data); return true; }
            else if (type == InstantSlowWire.Message) { HandleInstantSlow(data, from); return true; }
            else if (type == CoopPastDuelWire.Message) { HandleCoopPastDuel(data); return true; }
            else if (type == MsgCorpseState) { if (IsClient) HandleCorpseState(data); return true; }
            else if (type == MsgCorpseRemove) { if (IsClient) HandleCorpseRemove(data); return true; }
            else if (type == MsgCorpseKick) { if (hosting) HandleCorpseKick(data); return true; }
            else if (type == MsgCorpseBlastFx) { if (IsClient) HandleCorpseBlastFx(data); return true; }
            return false;
        }

        private bool TryDownEnemyAndChallenge(byte type, byte[] data)
        {
            if (type == MsgEnemyStatus) { if (IsClient) HandleEnemyStatus(data); return true; }
            // #240：主机权威的敌人血量（按实例级线上 id；既有的 Boss 帧通道只覆盖带血条的敌人）。
            else if (type == EnemyHealthWire.Message) { if (IsClient) HandleEnemyHealth(data); return true; }
            // #207：主机权威的 SnakeGuy vfx 子物体相位（子路径 + clip 名 + frame + 局部变换，
            // 独立于根 0x10；旧端在两处静默丢弃该 opcode）。
            else if (type == EnemyChildAnimWire.Message) { if (IsClient) HandleEnemyChildAnim(data); return true; }
            // #203：主机权威的 Tarnisher 独立子物体相位（vfx/shadow 路径/挂点 + clip 名 + frame
            // + 局部变换，独立于根 0x10；旧端在两处静默丢弃该 opcode）。
            else if (type == EnemySubPartsWire.Message) { if (IsClient) HandleEnemySubParts(data); return true; }
            // #77：子弹王侍从的一次性事件（权杖落地 / 掉帽子）。主机权威的原生副作用变成可回放事件；
            // 客机只按事件重放，绝不自己发。旧端在 IsCompletePacket 的 default、IsWorldPayload 白名单与
            // TransportPolicy 三处静默丢弃它（行为退回到今天：权杖不落、帽子不飞）。
            else if (type == BulletKingToadieWire.Message) { if (IsClient) HandleBulletKingToadieEvents(data); return true; }
            // #193：DynamiteGuy 的 vfx/spark 独立子物体相位（floor 作用域、加法型）。
            else if (type == EnemyChildPoseWire.Message) { if (IsClient) HandleEnemyChildPose(data); return true; }
            // #196：CoalGuy 的 eyes 独立子物体相位（floor 作用域、加法型；票面唯一具名挂点）。
            else if (type == EnemyChildAnimationWire.Message) { if (IsClient) HandleEnemyChildAnimation(data); return true; }
            // #205：Mouser 死亡碎片簇事实（主机 → 全体，Event/ReliableNoNagle 加法型；只传事实，
            // 客机用本端同 prefab 的原生 SpawnManager.SpawnDebris + DebrisObject.Trigger 重放）。
            else if (type == MsgEnemyShardBurst) { if (IsClient) HandleEnemyShardBurst(data); return true; }
            // #1459：敌人变形一次性可靠事件（主机 → 全体，floor 作用域，加法型）。
            else if (type == EnemyTransmogrifyWire.Message) { if (IsClient) HandleEnemyTransmogrify(data); return true; }
            // #370：死亡附属物（头盔/死亡 debris launcher）事实包。只用 kind+index，预制体取本端同一具。
            else if (type == EnemyDeathDropWire.Message) { if (IsClient) HandleEnemyDeathDrop(data); return true; }
            // #371：形态状态包。接收端只贴「隐藏/无碰撞」这两个原生动画事件本身会造成的结果。
            else if (type == EnemyFormWire.Message) { if (IsClient) HandleEnemyForm(data); return true; }
            else if (type == StatusCrystalsWire.Message) { if (IsClient) HandleStatusCrystals(data); return true; }
            else if (type == ChallengeRoomWire.Message) { if (IsClient) HandleRoomChallengePacket(data); return true; }
            else if (type == NpcOxSourceWire.Message) { if (IsClient) HandleNpcOxSource(data); return true; }
            else if (type == AdrenalineWire.Message) { if (IsClient) HandleAdrenalinePacket(data); return true; }
            else if (type == ChallengeCircleWire.Message) { if (IsClient) HandleCircleBurstChallengePacket(data); return true; }
            else if (type == ChallengeFriendlyFireWire.Message) { if (IsClient) HandleChallengeFriendlyFirePacket(data); return true; }
            else if (type == ForgeHammerWire.Message) { if (IsClient) HandleForgeHammer(data); return true; }
            else if (type == GripMasterBanishWire.Message)
            {
                GripMasterBanishEvent message;
                if (IsClient && GripMasterBanishWire.TryRead(data, ProtocolRevision, out message))
                    HandleGripMasterBanish(message, 0);
                return true;
            }
            else if (type == BelloReactionWire.Message) { if (IsClient) HandleBelloReaction(data); return true; }
            else if (type == NpcDoctorWire.Message) { if (IsClient) HandleDoctorFrame(data); return true; }
            else if (type == NpcTutorialWire.Message) { if (IsClient) HandleNpcTutorialKill(data); return true; }
            else if (type == GhostShotWire.MsgGhostShotState) { if (IsClient) HandleGhostShotState(data); return true; }
            else if (type == GhostShotWire.MsgGhostShotEnd) { if (IsClient) HandleGhostShotEnd(data); return true; }
            return false;
        }

        private bool TryDownRunAndEquipment(byte type, byte[] data, PeerHandle from)
        {
            // P5-10：主机的权威 Magnificence 状态（item + generated + 各槽位回执）。
            if (type == MsgMagnificenceState) { if (IsClient) AcceptMagnificenceState(data); return true; }
            // P5-26：主机的 Jam 判定与整层集合（客户端只重放，绝不自己掷点）。
            else if (type == MsgJammedAssign) { if (IsClient) HandleJammedAssign(data); return true; }
            else if (type == MsgJammedState) { if (IsClient) HandleJammedState(data); return true; }
            // P5-5：主机裁决的"本层有没有 Lord of the Jammed"（客户端据此生成/拆掉**本地**实体；
            // 触发上报 0x92 走主机侧的路由 `HandleClientWorldPacket`，槽位要取连接的分配结果）。
            else if (type == MsgLotJState) { if (IsClient) AcceptLordOfTheJammedState(data); return true; }
            // P5-6：主机下行的每槽位属性镜像（客户端只读，不再自己推断别人的属性）。
            else if (type == PlayerStatsWire.MsgPlayerStatsSnapshot)
            {
                if (IsClient) HandlePlayerStatsSnapshot(data);
                return true;
            }
            // P5-12/P5-13：同伴/Guon 的全量表与显式移除（持有端与主机两向都要处理：
            // 持有端自己也要收主机的全量表，主机既发也收，客户端只收）。
            else if (type == CompanionsWire.MsgState) { if (IsClient || hosting) HandleCompanionState(data); return true; }
            else if (type == CompanionsWire.MsgEnds) { if (IsClient || hosting) HandleCompanionEnds(data); return true; }
            else if (type == CompanionPetWire.Message) { if (IsClient) HandleCompanionPet(data); return true; }
            // 门锁（判定④）：主机权威状态（客户端据此在本地开/关同一扇门）。
            else if (type == DoorLockWire.MsgDoorLockState)
            {
                if (data.Length == SharedKeyWire.Size)
                {
                    if (CurrentConsumableHost(from)) TryHandleSharedKeyPacketFromHost(data, 0, data.Length);
                }
                else if (IsClient && data.Length == DoorLockWire.StateSize) HandleDoorLockState(data);
                return true;
            }
            // P5-19：主机对"我缓存了哪几口箱"的回执与权威移除（客户端据此停下重发 / 撤掉本地副本）。
            else if (type == ChestCarryWire.MsgChestCarryAck) { if (IsClient) HandleChestCarryAck(data); return true; }
            else if (type == ChestCarryWire.MsgChestCarryRemove) { if (IsClient) HandleChestCarryRemove(data); return true; }
            // P5-19①（Revision 65）：主机对地图点选传送请求的裁决（放行才执行原生传送）。
            else if (type == MapTeleportWire.MsgMapTeleportVerdict) { if (IsClient) HandleMapTeleportVerdict(data); return true; }
            // P5-7：神龛的使用请求（主机 → 全体 的**世界物件结果重放**，复用 0x96 那条 28 字节包）
            // 与权威状态（0x97，兼作 ACK）。
            else if (type == ShrineRules.MsgUse) { if (IsClient) HandleShrineUseRelayPacket(data); return true; }
            else if (type == ShrineRules.MsgState) { if (IsClient) HandleShrineStatePacket(data); return true; }
            // P5-11：生命分配器的权威表（主机 → 全体；客户端据此镜像进原生静态）。
            else if (type == EtgMultiplayerHeartStorageWire.MsgStorage)
            {
                if (IsClient) HandleHeartStoragePacket(data);
                return true;
            }
            else if (type == MsgPlayerMesh)
            {
                PlayerShotOwnerLease lease;
                if (IsClient) HandlePlayerMesh(data, out lease);
                return true;
            }
            else if (type == MsgPlayerMeshEnds)
            {
                PlayerShotOwnerLease lease;
                if (IsClient) HandlePlayerMeshEnds(data, out lease);
                return true;
            }
            else if (type == MsgWeaponDescriptor) { if (IsClient) AcceptWeaponDescriptorPacket(data); return true; }
            else if (type == MsgWeaponDescriptorRequest) { if (IsClient) HandleWeaponDescriptorRequestFromHost(data); return true; }
            return false;
        }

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

        private int CountAssigned()
        {
            int n = 0;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
                if (kv.Value.assignedSlot > 0) n++;
            return n;
        }

        private int NextFreeSlot()
        {
            for (int s = 1; s <= MaxPeers; s++)
            {
                bool used = false;
                foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
                    if (kv.Value.assignedSlot == s) { used = true; break; }
                if (!used && !ParticipantSlotReserved(s) && !LobbySeatHeld(s)) return s;
            }
            return 0; // session full
        }

        private readonly byte[] localPoseScratch = new byte[PlayerStatePacketSize];
        private tk2dBaseSprite localPoseSprite;
        private tk2dSpriteAnimator localPoseAnimator;
        private tk2dSpriteAnimationClip localPoseClip;
        private tk2dSpriteAnimationClip[] localPoseClips;
        private bool localPosePilot;
        private int localPoseClipIndex;

        private void TickSend(float dt)
        {
            // 规格 B：本端按原生"保存并退出"离开会话之后**不再发任何东西**（姿态、心跳、身份、包裹）。
            // 这一条就是"主机永不判超时 ⇒ 出口闸门永久阻塞"的正面修复：心跳停下，主机最迟 8s
            // 走 `TickPeerMaintenance` 的超时清理（与收到 `MsgLeaveSession` 时同一条路径）。
            if (localSessionLeftNatively) return;
            if (!TransportReady) return;

            AdvanceDownlinkSilence(dt);
            if (IsClient && mySlot == 0) return;
            if (ClientUplinkMuted)
            {
                // 恢复/续局静默上行期间仍需刷新本地在场状态，否则 TickGhosts 会误判
                // localInGame=false 并在每帧清空队友幽灵（导致看不见主机人物）。
                Vector3 mutedLocalPos;
                lastLocalValid = TryGetLocalPlayerPosition(out mutedLocalPos);
                if (lastLocalValid) lastLocalPos = mutedLocalPos;
                return;
            }
            sendAccumulator += dt;
            identityAnnounceTimer += dt;
            gameplayHeartbeatTimer += dt;

            // Host that has not opened the session stays silent (clients keep
            // seeing "waiting for host to open"). Client always sends.
            if (!hosting && !HasManualPeer) return;

            float interval = 1f / Mathf.Max(cfgSendRateHz.Value, 1f);
            // Player pose is replaceable state: after a long frame only the
            // current pose is sent, never several copies stamped with the same
            // moment.  The accumulator is clamped so a stall cannot bank a
            // burst that keeps firing later.
            if (sendAccumulator >= interval)
            {
                sendAccumulator = Mathf.Min(sendAccumulator - interval, interval);

                // Only build the recipient list when a send is actually due,
                // and reuse the buffer: this ran every frame and allocated.
                sendTargets.Clear();
                if (IsClient) sendTargets.Add(manualPeer);
                else foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
                {
                    Peer p = kv.Value;
                    if (p.assignedSlot > 0 && p.lastRx < PeerTimeout) sendTargets.Add(kv.Key);
                }
                if (sendTargets.Count == 0) return;

                Vector3 pos = Vector3.zero;
                byte type;
                byte flags = 0;
                byte clipIdx = 0;
                byte frameIdx = 0;
                byte ident = byte.MaxValue;
                byte sprX = 128; // encoded sprite localPos.x (x*8+128)
                if (TryGetLocalPlayerPosition(out pos))
                {
                    type = MsgPlayerState;
                    try
                    {
                        PlayerController pc = GameManager.Instance.PrimaryPlayer;
                        int character = (int)pc.characterIdentity;
                        if ((uint)character <= MaxLobbyCharacterIdentity) ident = (byte)character;
                        bool pilotPose = CompatShadowCharacter.IsCustomIdentity(character) && !GhostWantsShip()
                            && ClassifyOverrideAnimationLibrary(pc) == OverrideAnimNone;
                        if (pilotPose)
                        {
                            flags |= FlagPilotPose;
                            clipIdx = byte.MaxValue; // Position may be ready before the first animation.
                        }
                        tk2dBaseSprite ps = pc.sprite;
                        if (ps != null && ps.FlipX) flags |= FlagFlipX;
                        // R8.4: the shooter is the only authority on whether its own game is
                        // drawing its body (teleport, spawn, any native hide) and on its stealth
                        // state.  Both are read here, at the sample, never inferred by the receiver.
                        if (ps != null && ps.renderer != null && !ps.renderer.enabled)
                        {
                            flags |= FlagBodyHidden;
                            // 用户 2026-09-23 现场"角色/队友一直闪烁"的**归因**：实测修前
                            // `hiddenBy[shooter]`≈1079/~2000（约一半时间），即以包速率翻转 ⇒ 不是
                            // "偶发传送隐藏"而是**高频闪烁**。这里把"藏起来时本端是否处于无敌帧"
                            // 分开计数（有界计数器）：无敌帧闪烁是原生对**本端玩家**的表现，
                            // 逐包镜像到队友身上就是相位错开的两份闪烁 = 更难看。
                            bodyHiddenSamples++;
                            if (pc.healthHaver != null && !pc.healthHaver.IsVulnerable) bodyHiddenInvulnSamples++;
                        }
                        if (pc.IsStealthed) flags |= FlagStealthed;
                        // R8.6: an alternate costume is a different animation library (and often a
                        // different atlas), so the receiver cannot infer it from the character id.
                        if (pc.IsUsingAlternateCostume) flags |= FlagAltCostume;
                        // #646：身体此刻是否处在金属皮 shader 下。
                        if (LocalMetalSkinActive(pc)) flags |= FlagMetalSkin;
                        if (pc.IsPetting) flags |= FlagPetting;
                        if (ps != null && (localPoseSprite != ps || localPoseAnimator == null))
                        {
                            localPoseSprite = ps;
                            localPoseAnimator = ps.GetComponent<tk2dSpriteAnimator>();
                        }
                        tk2dSpriteAnimator pa = ps != null ? localPoseAnimator : null;
                        if (pa != null && pa.CurrentClip != null && pa.Library != null && pa.Library.clips != null)
                        {
                            tk2dSpriteAnimation library = pilotPose ? PilotPoseLibrary : pa.Library;
                            tk2dSpriteAnimationClip[] clips = library != null ? library.clips : null;
                            if (localPoseClip != pa.CurrentClip || localPosePilot != pilotPose || localPoseClips != clips)
                            {
                                localPoseClip = pa.CurrentClip;
                                localPoseClips = clips;
                                localPosePilot = pilotPose;
                                localPoseClipIndex = clips == null ? -1 : pilotPose
                                    ? library.GetClipIdByName(localPoseClip.name) : Array.IndexOf(clips, localPoseClip);
                            }
                            int idx = localPoseClipIndex;
                            if ((uint)idx <= (pilotPose ? 254u : 255u)) clipIdx = (byte)idx;
                        }
                        if (!pilotPose || (pa != null && pa.CurrentClip != null))
                            frameIdx = (byte)Mathf.Clamp(pa != null ? pa.CurrentFrame : 0, 0, 255);
                        if (ps != null)
                        {
                            // the game compensates the asymmetric sprite anchor on
                            // turn-around by shifting sprite localPos.x (e.g. +1.375)
                            sprX = (byte)(int)Mathf.Round(Mathf.Clamp(ps.transform.localPosition.x, -15f, 15f) * 8f + 128f);
                        }
                    }
                    catch { }
                    lastLocalPos = pos;
                    lastLocalValid = true;
                }
                else
                {
                    type = MsgHeartbeat; // lobby/foyer keeps sessions warm
                    lastLocalValid = false;
                }
                if (type == MsgPlayerState)
                {
                    // F3: the sequence only moves forward for this process; it
                    // is never reset by a floor change so an in-flight packet
                    // from the previous floor cannot outrank the current one.
                    playerStateSendSeq++;
                    uint nextTick = (uint)(Time.unscaledTime * 1000f);
                    if (playerStateSourceTick != 0u && unchecked((int)(nextTick - playerStateSourceTick)) <= 0)
                        nextTick = unchecked(playerStateSourceTick + 1u);
                    playerStateSourceTick = nextTick;
                    ushort poseFloor = (ushort)(IsClient ? myFloor : hostFloorCounter);
                    poseTx++;
                    byte[] inner = BuildPlayerStatePacket(mySlot, pos, flags, clipIdx, frameIdx, sprX,
                        poseFloor, playerStateSendSeq, playerStateSourceTick, localPoseScratch);
                    // R8.2: the weapon footer is written from the live local gun state at this
                    // same sample, so the receiver never infers a gun from the body pose.
                    WriteWeaponFooter(inner);
                    WriteRoomFootprint(inner);
                    SendLocalPose(inner, poseFloor);
                    if (gameplayHeartbeatTimer >= GameplayHeartbeatInterval)
                        SendHeartbeatBatch(Vector3.zero, 0, 0, 0, 128);
                    envelopedPosePacketsOut++;
                }
                else SendHeartbeatBatch(pos, flags, clipIdx, frameIdx, sprX);

                // announce our character whenever it changes (ghost rebuild hook)
                if (type == MsgPlayerState && ident != byte.MaxValue && (ident != lastSentIdentity || identityAnnounceTimer >= 1f))
                {
                    identityAnnounceTimer = 0f;
                    bool changed = ident != lastSentIdentity;
                    lastSentIdentity = ident;
                    byte[] idPkt = BuildIdentityPacket(mySlot, ident, participantId);
                    for (int i = 0; i < sendTargets.Count; i++) SendTo(idPkt, sendTargets[i]);
                    if (changed) LogBoth("Announced identity " + ident);
                }
            }
        }

        // #360：游戏中心跳节拍（大厅/加载期仍随姿态节拍、在「无位置」分支里发）。
        private const float GameplayHeartbeatInterval = 1f;
        private float gameplayHeartbeatTimer;

        // 一批心跳：本帧的 sendTargets 各一条。用户需求（2026-09-22）：Host 权威 Ping 表**每个 5s 窗口
        // 对每个对端各发一次** —— 窗口翻转时填一次表、本批所有对端共用，批末清标志（异常也清）。
        private void SendHeartbeatBatch(Vector3 pos, byte flags, byte clipIdx, byte frameIdx, byte sprX)
        {
            gameplayHeartbeatTimer = 0f;
            heartbeatAttempts++;
            ushort heartbeatFloor = (ushort)(IsClient ? myFloor : hostFloorCounter);
            if (!IsClient && Time.unscaledTime >= nextPingReportAt)
            {
                nextPingReportAt = Time.unscaledTime + PingReportInterval;
                BuildPingTable();
                // #361：主机自己的显示也读这份**已发布**的四槽表——与本批发给每个客户端的四个值同源，
                // 不再直接读之后还会继续变化的连接 RTT。
                PublishPingSnapshot(heartbeatPingTable, Time.unscaledTime);
                pingTableBroadcastDue = true;
            }
            try
            {
                for (int i = 0; i < sendTargets.Count; i++)
                    SendHeartbeatTo(sendTargets[i], mySlot, pos, flags, clipIdx, frameIdx, sprX, heartbeatFloor);
            }
            finally { pingTableBroadcastDue = false; }
        }

        private byte[] heartbeatFallbackPacket;
        private void SendHeartbeatTo(PeerHandle to, byte slot, Vector3 pos, byte flags, byte anim,
            byte frameIdx, byte sprX, ushort floor, uint echo = 0u)
        {
            Peer peer;
            peers.TryGetValue(to, out peer);
            byte[] pkt = peer != null ? peer.heartbeatPacket : heartbeatFallbackPacket;
            if (pkt == null)
            {
                pkt = new byte[PacketSize + HeartbeatDatagramCountSize + HeartbeatPingSize + HeartbeatPingTableSize];
                if (peer != null) peer.heartbeatPacket = pkt;
                else heartbeatFallbackPacket = pkt;
            }
            uint stamp = 0u;
            if (echo == 0u && peer != null && Time.unscaledTime >= peer.nextPingAt)
            {
                uint now = NowStampMs();
                if (peer.lastSentStamp == 0u || unchecked(now - peer.lastSentStamp) >= RttStaleMs)
                {
                    stamp = now;
                }
            }
            // Host 权威：只有主机填表，且**每个 5s 窗口只发一次**（复用心跳，不新增高频通信）。
            byte tableFlags = pingTableBroadcastDue ? PingTableFlag : (byte)0;
            FillHeartbeatPacket(pkt, slot, pos, flags, anim, frameIdx, sprX, floor,
                peer != null ? peer.datagramsSentTo : 0u, stamp, echo, tableFlags, heartbeatPingTable);
            SendResult result = SendTo(pkt, to);
            if (stamp != 0u && (result == SendResult.Sent || result == SendResult.BufferConsumed))
            {
                peer.lastSentStamp = stamp;
                peer.nextPingAt = Time.unscaledTime + GameplayHeartbeatInterval;
            }
        }

        private const float RttStaleMs = 5000f;
        private const float RttSmoothing = 0.3f;

        private void NoteHeartbeatPing(Peer peer, uint stamp, uint echo, uint now)
        {
            if (peer == null) return;
            peer.lastPeerStamp = stamp;
            if (echo == 0u) return;
            if (peer.lastSentStamp == 0u || echo != peer.lastSentStamp)
            {
                peer.rttEchoMisses++;
                return;
            }
            peer.lastSentStamp = 0u;
            float sample = unchecked(now - echo);
            if (sample > RttStaleMs) return;
            peer.rttMs = peer.rttMs < 0f || Time.unscaledTime - peer.lastRttSampleAt > PingReportStaleSeconds
                ? sample : peer.rttMs + (sample - peer.rttMs) * RttSmoothing;
            peer.lastRttSampleAt = Time.unscaledTime;
        }

        private void PromptHeartbeatReply(PeerHandle to, Peer peer)
        {
            if (peer == null || peer.lastPeerStamp == 0u) return;
            SendHeartbeatTo(to, mySlot, Vector3.zero, 0, 0, 0, 0,
                (ushort)(IsClient ? myFloor : hostFloorCounter), peer.lastPeerStamp);
            peer.lastPeerStamp = 0u;
        }

        // 主机侧填表：槽位 0 = 主机自己（没有"到主机"的链路 ⇒ 未知），其余 = 该客户端 ↔ 主机的平滑 RTT。
        // 已断开的连接不写值 ⇒ 接收端读到 0xFFFF 就会显示 `--`。
        private void BuildPingTable()
        {
            heartbeatPingTable[0] = PingUnknown;
            for (int index = 1; index < 4; index++) heartbeatPingTable[index] = PingUnknown;
            foreach (KeyValuePair<PeerHandle, Peer> entry in peers)
            {
                Peer connection = entry.Value;
                if (connection == null || connection.assignedSlot <= 0 || connection.assignedSlot > 3) continue;
                if (connection.rttMs < 0f || Time.unscaledTime - connection.lastRttSampleAt > PingReportStaleSeconds) continue;
                heartbeatPingTable[connection.assignedSlot] =
                    (ushort)Mathf.Clamp(Mathf.RoundToInt(connection.rttMs), 0, 60000);
            }
        }

        // 诊断（有界：跟 HUD-PING 同一行）：心跳回显链的现场 —— 每个连接一行
        // `slot:rtt/sent/peer/echoMiss`，用来定位"为什么主机侧测不到 RTT"。
        internal string PingChainProbe()
        {
            string text = "chain[";
            foreach (KeyValuePair<PeerHandle, Peer> entry in peers)
            {
                Peer connection = entry.Value;
                if (connection == null) continue;
                text += connection.assignedSlot + ":" + Mathf.RoundToInt(connection.rttMs)
                    + "/" + connection.lastSentStamp + "/" + connection.lastPeerStamp
                    + "/" + connection.rttEchoMisses + " ";
            }
            return text + "]";
        }

        // 诊断用：该槽位连接上**本地测到**的平滑 RTT（没有连接/还没测到 ⇒ -1）。#361 起不再决定玩家看到的延迟列。
        internal float LocalPingMs(int slot)
        {
            if (slot <= 0 || slot > 3) return -1f;
            foreach (KeyValuePair<PeerHandle, Peer> entry in peers)
            {
                Peer connection = entry.Value;
                if (connection == null || connection.assignedSlot != slot) continue;
                return connection.rttMs;
            }
            return -1f;
        }

        // #361：四端**唯一**的延迟显示源——主机最近一次发布的四槽快照（主机在发布时写入，客户端收到主机
        // 权威表时写入）。槽位 0、未连接、无表、主机明确上报未知、超过 `PingReportStaleSeconds` 一律 -1 ⇒ `--`；
        // 不回退到本端独立测得的 RTT，否则同一槽位在不同屏幕上会来自不同的测量。
        internal float DisplayedPingMs(int slot)
        {
            if (slot < 0 || slot > 3) return -1f;
            if (reportedPingMs[slot] < 0f) return -1f;
            if (Time.unscaledTime - reportedPingAt[slot] > PingReportStaleSeconds) return -1f;
            return reportedPingMs[slot];
        }

        private void PublishPingSnapshot(ushort[] table, float now)
        {
            for (int index = 0; index < 4; index++) StorePingSnapshotSlot(index, table[index], now);
            // #362 取证：每个 5s 窗口一行（有界），客户端收到后记 PING-RECV，两端按四槽值对账。
            if (verboseLogs) LogBoth("PING-PUBLISH table=" + PingTableText(table));
        }

        private static string PingTableText(ushort[] table)
        {
            return (table[0] == PingUnknown ? "--" : table[0].ToString()) + "/"
                + (table[1] == PingUnknown ? "--" : table[1].ToString()) + "/"
                + (table[2] == PingUnknown ? "--" : table[2].ToString()) + "/"
                + (table[3] == PingUnknown ? "--" : table[3].ToString());
        }

        private void StorePingSnapshotSlot(int index, ushort value, float now)
        {
            reportedPingMs[index] = value == PingUnknown ? -1f : value;
            reportedPingAt[index] = now;
        }

        // 离会/会话重建：旧表不能冒充新会话；主机下一批心跳立刻重新发布。
        private void ClearPingSnapshot()
        {
            for (int index = 0; index < 4; index++) { reportedPingMs[index] = -1f; reportedPingAt[index] = 0f; }
            nextPingReportAt = 0f;
        }

        // 主机释放座位：该槽位的旧值立即失效，并让下一批心跳（≤1s）重新发布，客户端不必等满 5s 窗口。
        private void InvalidatePingSlot(int slot)
        {
            if (slot < 0 || slot > 3) return;
            reportedPingMs[slot] = -1f;
            reportedPingAt[slot] = 0f;
            nextPingReportAt = 0f;
        }

        private void NotePingReport(byte[] data, int offset)
        {
            // 主机的显示只来自自己发布的那份；客户端心跳从不置表标志，主机也不接受别人写它的权威表。
            if (!IsClient) return;
            if (data == null || data.Length < offset + HeartbeatPingTableSize) return;
            if ((data[offset] & PingTableFlag) == 0) return;
            float now = Time.unscaledTime;
            for (int index = 0; index < 4; index++)
            {
                ushort value = BitConverter.ToUInt16(data, offset + 1 + index * 2);
                pingRecvScratch[index] = value;
                StorePingSnapshotSlot(index, value, now);
            }
            if (verboseLogs) LogBoth("PING-RECV table=" + PingTableText(pingRecvScratch));
        }
        private readonly ushort[] pingRecvScratch = new ushort[4];


        // 离会的**本地**清理（不碰 UI、不碰 Steam runtime、不碰原生流程）：暂停菜单退出、
        // 主机下发 leave（`HandleRemoteLeave`）、以及规格 B 的原生"保存并退出"三条路**共用这一份**——
        // 清理序列只有一处，不会再漂。调用者各自负责：落盘、通知对端、Steam teardown、linkError 文案、UI 去向。
        private void ResetLocalSessionState()
        {
            stateCoalescer.Clear();
            personalGunSelectSources.Clear();
            peerFloorMismatchSince.Clear();
            RetireSessionRecovery();
            ClearHostChestCarries();
            CloseCrestConversation(crestConversation);
            TickNpcResponses(true);
            TickNpcConversationLocks(true);
            ResetNpcContributions();
            ResetNpcGunActions();
            ResetNpcShopRecovery();
            ResetNpcWinchesterGames();
            ResetCombatSession();
            ClearEnemies();
            ResetFloorDescriptors();
            ClearTimedOutFloorGate();
            hostCommittedRecoveryJournals.Clear();
            ResetSequentialPastQueue();
            ClearPeerState();
            ClearManualPeer();
            PastSceneVisual.ClearShaderCache();
            wireSessionId = Guid.Empty;
            ResetGoopWireSession();
            ResetIdentityAnnouncements();
            hosting = false;
            sessionStarted = false;
            sessionEpoch = 0;
            runId = Guid.Empty;
            ResetSharedKeysForNewRun();
            ResetBlankBossCapForNewRun();
            OnCultistSessionLeftInFoyer();
            ResetIncomeState();
            ResetHeartStorageSession();
            RefreshHuntProgressRun();
            RefreshEnemyKillProgressRun();
            RefreshBossFlagProgressRun();
            hostFloorCounter = myFloor = 0;
            pendingStartSeen = false;
            followLoadTimer = startLoadTimer = -1f;
            mySlot = 0;
            sinceLastRx = 999f;
            link = listenFailed ? LinkState.Idle : LinkState.Listening;
            // 规格 B：离开后本端不再属于任何会话 ⇒ 解除"原生保存退出"的停发表决（新会话可以正常收发）。
            localSessionLeftNatively = false;
            nativeSessionExitTeardownPending = false;
            RotateConnectionProcessId("reset-local-session");
        }

        // 规格 B（用户裁定 2026-09-20）：联机中途"保存并退出"= 离开会话。
        // 原生把这次装载标成 `IsReturningToBreach`（`GameManager.LoadCharacterSelect` 置位；
        // 入口含层末电梯房的保存按钮 `DelayedLoadCharacterSelect`、暂停菜单的原生退出、Crest 门等）
        // 就是那条路 ⇒ 本端从此不属于这一局：给对端发一条 `MsgLeaveSession`（客户端 → 主机；
        // 主机 → 每个已分配槽位），并置 `localSessionLeftNatively` ⇒ **停止一切发送**（姿态与心跳）。
        // 为什么"停心跳"才是关键：保存退出的客户端会停在选人界面，而它的心跳仍按 10Hz 发 ⇒
        // 主机**永远**不判超时（`PeerTimeout` 8s）⇒ 依赖"全员在场"的电梯出口闸门**永久阻塞**。
        // 停发之后即使那条 leave 包丢了，最迟 8s 主机也会走同一条清理路径（`TickPeerMaintenance`
        // 的超时分支）——这也正是主机侧收 `MsgLeaveSession` 要复用的那一条路径。
        // `IsReturningToFoyerWithPlayer`（`ReturnToFoyer`：本局结束回大厅）**不是**离开，按裁定不动
        // （否则"本局结束即被踢出会话"，还会污染 `P5-29` 的重连判定）。
        //
        // 第 24 轮（用户裁定 Q1–Q6）：上面这套"发 leave + 停发"只是**离开的一半**，另一半在主机的
        // `HandlePeerLeaveRequest`：显式离开必须把该玩家从**名单/座位**移除并清掉按槽位的权威读数
        // （`ReleaseDepartedSeat`，见 `EtgMultiplayerSession.cs`），否则
        //   ① 本局此后每次换层的检查点都会因"上一名参与者离线"永久失败、
        //   ② 座位永远不被释放、③ 同一玩家回来时被判成"断线恢复"而不是"新加入"。
        // 停发本身也收口到了 `SendTo`（唯一发送出口）：`TickSend` 的闸门只管姿态/心跳那一路，
        // Hello/检查点/名字/血量各自的 tick 都会绕过它，会让主机认为离开者还活着并把它重新挂回名册。
        // 因此本方法的顺序是：**先发 leave（3 连发）→ 再置 `localSessionLeftNatively` → 再延迟清理**。
        internal void TickNativeSessionExit()
        {
            if (localSessionLeftNatively) return;
            if (!GameManager.HasInstance || !GameManager.IsReturningToBreach) return;
            if (!sessionStarted && !hosting && !HasManualPeer) return;   // 本来就没在会话里
            if (!FlushRecoveryWrites(true, true)) LogBoth("Recovery save-and-exit flush incomplete; previous durable state retained.");
            nativeSessionExitTeardownPending = true;
            byte[] leave = BuildPacket(MsgLeaveSession, 0, Vector3.zero);
            if (IsClient)
            {
                // Q7/M4（第 24 轮）：3 连发抵一次丢包；**停发投票在发完之后才置位**，
                // 因为 `SendTo` 现在是全部上行的唯一收口，先置位会把这条 leave 自己挡掉。
                int sent = 0;
                if (HasManualPeer)
                    for (int attempt = 0; attempt < NativeLeaveSendCount; attempt++)
                    {
                        SendTo(leave, manualPeer);
                        sent++;
                    }
                localSessionLeftNatively = true;
                LogBoth("Native save-and-exit (IsReturningToBreach): told the host we left (sends="
                    + sent + "); sends stop here.");
                return;
            }
            int told = 0;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
                if (kv.Value.assignedSlot > 0 && kv.Value.handle.IsValid)
                {
                    for (int send = 0; send < NativeLeaveSendCount; send++) SendTo(leave, kv.Key);
                    told++;
                }
            LogBoth("Native save-and-exit (IsReturningToBreach): session ended, MsgLeaveSession to "
                + told + " peer(s) x" + NativeLeaveSendCount + "; sends stop here.");
            // 第 24 轮（Q7/M4/M1）：停发投票置位放在两个分支的发送之后——`SendTo` 现在是全部上行的
            // 唯一收口（下方 `SendTo` 的首个闸门），先置位会把这条 leave 自己挡掉。这是本次唯一的
            // 行为顺序变化；`TickSend` 的早退闸门（原 `:4741`）保持原样。客户端分支在上面的 `return`
            // 之前已经置位，这里只补主机分支。
            localSessionLeftNatively = true;
        }

        // 规格 B 的**延迟**清理：上面的检测跑在原生装载过程中间，那一刻拆 mod 自己的状态
        // （敌人/尸体/楼层描述符/checkpoint 屏障）会与原生流程打架，所以只置待办标志，
        // 等"不在加载中"的时候再执行一次（同样的守卫写法见 `Update` 的菜单分支）。
        private void TickNativeSessionExitTeardown()
        {
            if (!nativeSessionExitTeardownPending) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && (gm.IsLoadingLevel || Dungeonator.Dungeon.IsGenerating)) return;
            nativeSessionExitTeardownPending = false;
            LogBoth("Native save-and-exit: releasing multiplayer session state.");
            DumpFrameSeries();
            ReleaseRecoveryProtection();
            ResetLocalSessionState();
            SteamSessionTeardown("native-save-exit");
            linkError = "";
        }

        // R06（细则 §7.2）：返回点表 …… 见下面 `TrySendTo` 的注释。
        // §9.6（P3）：`void SendTo` → `SendResult SendTo`：结果必须在每个调用点**可得**（调用方可以忽略，
        // 但需要背压的路径不再被迫绕过包装去直调 `TrySendTo`）。统计**只有一份**，全在 `TrySendTo` 里；
        // wrapper 不再计 attempts，避免一处发送被记两次。
        private SendResult SendTo(byte[] pkt, PeerHandle to)
        {
            return TrySendTo(pkt, to);
        }

        // R06（细则 §7.2）：返回点表
        //   原生"离开"闸门        → NotConnected（保留 nativeLeaveSendsBlocked）
        //   包为空/短于最小信封    → InvalidPacket（**不再**继续访问 pkt[4]）
        //   没有 transport/无效 peer → NotConnected（保留 sendErrors/packetsOutDroppedNoTransport）
        //   Sent/BufferConsumed   → 记账后原样返回
        //   WouldBlock/NotConnected/InvalidPacket/Dropped → 各自分账后原样返回
        //   其它                  → 原错误统计后原样返回
        private SendResult TrySendTo(byte[] pkt, PeerHandle to)
        {
            TransportSendPolicy policy;
            SendResult? rejection = RejectSendTo(pkt, to, out policy);
            if (rejection.HasValue) return rejection.Value;
            if (pkt[4] == MsgHello || pkt[4] == MsgSlotAssign) StampSessionOffer(pkt);
            return CompleteSendTo(pkt, to, policy, activeTransport.TrySend(to, policy, pkt, 0, pkt.Length));
        }

        private SendResult? RejectSendTo(byte[] pkt, PeerHandle to, out TransportSendPolicy policy)
        {
            policy = default(TransportSendPolicy);
            // 规格 B②（第 24 轮，M1 的正确收口）：本端已按原生"保存并退出"离开本局 ⇒ 一切上行立即静默。
            // 原先只有 `TickSend` 一处闸门，而它是**姿态/心跳**那一路的 tick；Hello（`TickParticipantHello`
            // 每 0.5s）、检查点分片、名字、血量、救援、收入等各有自己的 tick，全都绕过它 ⇒ 离开端的
            // Hello 会刷新主机的 `lastRx`（8s 超时兜底失效），而且主机的 `HandleParticipantHello` 会把
            // 刚被摘掉的连接**重新挂回名册**（离开被自己撤销）。所有上行最终都经这里，闸门放在收口处，
            // "停发"就不再取决于逐 tick 的守卫。leave 本身在置位**之前**发出（见 `TickNativeSessionExit`）。
            if (localSessionLeftNatively)
            {
                nativeLeaveSendsBlocked++;
                return SendResult.NotConnected;
            }
            sendAttempts++;
            Peer recoveryPeer;
            if (peers.TryGetValue(to, out recoveryPeer) && recoveryPeer != null
                && recoveryPeer.transportRecoveryPending)
            {
                sendNotConnected++;
                return SendResult.NotConnected;
            }
            // R06：内层信封至少要有一个 opcode 字节（下面记账与 NotePeerTrace 都读 pkt[4]）；
            // 以前长度不足的包会一路走到 adapter 才被判无效，这里直接拒绝并留下可见计数。
            if (pkt == null || pkt.Length < 5)
            {
                sendInvalidPackets++;
                if (sendInvalidPackets == 1 || sendInvalidPackets % 500 == 0)
                    LogBoth("SEND REJECTED type=<none> len=" + (pkt == null ? 0 : pkt.Length)
                        + " result=" + SendResult.InvalidPacket + " rejected=" + sendInvalidPackets);
                return SendResult.InvalidPacket;
            }
            // R12（计划 15.2 第 2 条）：发送走 adapter。socket 类型在 gameplay 代码里彻底消失
            // （`UdpClient`/`SocketError` 只留在 `EtgMultiplayerUdpTransport.cs` 与这里的 bind 结果解析），
            // 端口/拓扑不变，只是拥有者换了。
            // R13.3：目标已经是 transport-neutral 句柄——UDP 与 Steam 共用这一条发送路径。
            if (activeTransport == null || !to.IsValid)
            {
                sendErrors++;
                packetsOutDroppedNoTransport++;
                return SendResult.NotConnected;
            }
            // 计划 §9.3（P3）：发送策略**只**来自统一策略表，不再由通道反推可靠性。没有行 = 我们不认识
            // 这个 opcode：在发送边界显式拒绝并计数，不猜通道、不静默降级（表里没有的东西不该上线路）。
            // 通道与投递一起决定 SDK lane 与 send flags，所以"表里没有"必须在**一次**查表里判掉。
            TransportOpcodePolicy sendRow;
            if (!EtgMultiplayerTransportPolicy.TryGet(InnerTypeOf(pkt), out sendRow))
            {
                sendUnknownOpcodes++;
                if (sendUnknownOpcodes == 1 || sendUnknownOpcodes % 500 == 0)
                    LogBoth("SEND REJECTED type=0x" + pkt[4].ToString("X2") + " len=" + pkt.Length
                        + " result=" + SendResult.InvalidPacket + " unknownOpcodes=" + sendUnknownOpcodes);
                return SendResult.InvalidPacket;
            }
            policy.Channel = sendRow.Channel;
            policy.Delivery = sendRow.Delivery;
            // P3 §8.4/§10.2：慢端不能拖住别的 peer，也不能让 Bulk 把不可丢的东西挤掉。目标连接正被
            // SDK 回压（`LimitExceeded`/`WouldBlock`）时，**新的** Bulk 就地返回 `WouldBlock`：调用方
            // （检查点游标、基线 outbox、mesh 队列）各自按既有纪律稍后重试、不推进游标，而
            // Control/State/Event 照常走 —— 只暂停往慢端继续加 bulk，不停链、不丢包。
            // 这条路径**不**计入"本地丢弃"（没有包被丢掉），只计数，并让调用方看见 WouldBlock。
            if (policy.Channel == ChannelId.Bulk)
            {
                IPeerCongestionProbe congestionProbe = activeTransport as IPeerCongestionProbe;
                bool pausedBySdk = congestionProbe != null && congestionProbe.IsPeerCongested(to);
                // Local admission is enforced by the producer's bounded staging window.
                // Blocking its drain here would keep the local ledger permanently full.
                if (pausedBySdk)
                {
                    sendBulkPaused++;
                    if (sendBulkPaused == 1 || sendBulkPaused % 500 == 0)
                        LogBoth("BULK PAUSED by peer congestion: type=0x" + pkt[4].ToString("X2")
                            + " len=" + pkt.Length + " paused=" + sendBulkPaused + " peer=" + to.id
                            + " sdk=1");
                    return SendResult.WouldBlock;
                }
            }
            return null;
        }

        private SendResult CompleteSendTo(byte[] pkt, PeerHandle to, TransportSendPolicy policy, SendResult result)
        {
            if (result == SendResult.NotAttempted) { sendNotAttempted++; return result; }
            if (result == SendResult.Sent || result == SendResult.BufferConsumed)
            {
                packetsOut++;
                // V-1②：**这一条连接上**累计成功发送的数据报数（心跳尾部报的就是它，
                // 所以这是唯一一处"每连接"的发送计数；`packetsOut` 仍是全局读数）。
                // 第 16 轮：同一步里记下时刻与类型，`Connection expired` 时才能回答"我们还在发吗"。
                Peer sentPeer;
                if (peers.TryGetValue(to, out sentPeer) && sentPeer != null)
                {
                    sentPeer.lastTxAt = Time.unscaledTime;
                    NotePeerTrace(sentPeer, pkt[4], (byte)policy.Channel, true);
                    if (sentPeer.datagramsSentTo != uint.MaxValue)
                        sentPeer.datagramsSentTo++;
                }
                ProfileSend(pkt.Length);
                return result;
            }
            // R14（计划 5.2）：这几种结果**不是**"发送失败"——
            //   `NotConnected`：这个对端现在没有可用连接（重试要看上层什么时候把连接建起来）；
            //   `WouldBlock`：SDK 暂时收不下（调用方稍后重试；adapter 不替我们排队）；
            //   `Dropped`：按设计丢掉（过期/不可靠数据，不是故障）；
            //   `InvalidPacket`：包或策略本身不合法（缺陷，要能一眼看见）。
            // 混进 `sendErrors` 就分不出"连不上"和"socket 出错"，所以各自分账。
            if (result == SendResult.NotConnected || result == SendResult.WouldBlock
                || result == SendResult.InvalidPacket || result == SendResult.Dropped)
            {
                if (result == SendResult.NotConnected) sendNotConnected++;
                else if (result == SendResult.WouldBlock)
                {
                    sendWouldBlock++;
                    if (policy.Channel == ChannelId.State) lastStateBackpressureAt = Time.unscaledTime;
                }
                else if (result == SendResult.InvalidPacket) sendInvalidPackets++;
                else
                {
                    sendDropped++;
                    if (policy.Channel == ChannelId.State) lastStateBackpressureAt = Time.unscaledTime;
                }
                if (result == SendResult.InvalidPacket
                    && (sendInvalidPackets == 1 || sendInvalidPackets % 500 == 0))
                    LogBoth("SEND REJECTED type=0x" + pkt[4].ToString("X2") + " len=" + pkt.Length
                        + " result=" + result + " rejected=" + sendInvalidPackets);
                return result;
            }
            sendErrors++;
            if (sendErrors == 1 || sendErrors % 500 == 0)
                LogBoth("SEND FAILED type=0x" + pkt[4].ToString("X2") + " len=" + pkt.Length
                    + " result=" + result + " errors=" + sendErrors);
            return result;
        }

        // R14 历史兼容 helper（当前发送边界不调用）：由探针档构造请求。
        // 生产 TrySendTo 使用 opcode 策略表；Legacy 与 Sockets 均按本次 Delivery 翻译。
        private TransportSendPolicy TransportPolicyFor(byte[] pkt)
        {
            TransportSendPolicy policy = default(TransportSendPolicy);
            policy.Channel = ChannelIdOf(pkt);
            policy.Delivery = SteamTransportPolicy.ReliabilityFor(policy.Channel) == SteamReliability.Reliable
                ? DeliveryKind.ReliableNoNagle
                : DeliveryKind.UnreliableNoDelay;
            return policy;
        }

        // R12（计划 15.2 第 6 条）：channel 只是把既有 R2/R6 的规则**映射**过去，
        // adapter 不新建一套 ACK 或 ledger。分类按"这条消息本来就是什么优先级"来：
        // 控制/恢复走 Control（不可丢），快照与姿态走 State（可丢、按最新），
        // 事件类（命中/拾取/结算确认）走 Event，批量传输（基线分片）走 Bulk。
        //
        // P1.3（计划 §9.3）：规则本体搬到 `EtgMultiplayerTransportPolicy.LiveChannelFor`，这里只留
        // "拆信封 + 取内层 opcode"这一层薄包装。
        // P3（§9.3）：线上通道改为**先查策略表**（`TryGet`），未入表的包才落回迁移前的分类 ——
        // `ChannelIdOf` 只喂诊断（`NotePeerTrace` 的类型/channel 标签与 `NotePeerDatagramDecoded` 的计数），
        // 发送决策不在这里：`TrySendTo` 对"表里没有"的行是**拒绝**，不会拿兜底通道发出去。
        private ChannelId ChannelIdOf(byte[] pkt)
        {
            // 长度不足的包连内层 opcode 都取不到，按既有行为归 Control（不是新规则）。
            if (pkt == null || pkt.Length < 5) return ChannelId.Control;
            byte opcode = InnerTypeOf(pkt);
            TransportOpcodePolicy row;
            if (EtgMultiplayerTransportPolicy.TryGet(opcode, out row)) return row.Channel;
            return EtgMultiplayerTransportPolicy.LiveChannelFor(opcode);
        }

        // 计划 6.6：主机 Listening 不等于每个 peer 都 Connected。发送前必须查明目标连接状态，
        // 否则会把包写进一个还没握完手（或已经断开）的连接里。通用后端（UDP）没有 per-peer
        // 连接状态，按可发处理；Steam 后端读 ISteamPeerTransport。
        private bool PeerSendable(PeerHandle peer)
        {
            Peer record;
            if (peers.TryGetValue(peer, out record) && record != null
                && record.transportRecoveryPending) return false;
            IPeerConnectionProbe steamPeer = activeTransport as IPeerConnectionProbe;
            if (steamPeer == null) return true;
            return steamPeer.IsPeerConnected(peer);
        }

        // P3 §8.4：本地丢掉的**不可丢**数据报（`IsLossTolerant` 为假）SDK 不会补发，所以每一次
        // 都在 `untoleratedDrops` 里可见，并按连接累计；到阈值就**终止/重同步**，不静默继续：
        //   主机侧：复用超时清理那条路（先按大厅窗口保留席位，等它按既有重连/恢复回来），
        //           而不是调用显式离开的 `HandlePeerLeaveRequest`（那会释放本该保留的席位）。
        //   客户端侧：把会话标为需要恢复（Suspended），由既有退避重连重新握手并重开基线。
        // 这里不切 UDP/Legacy（§7.3e），也不在 `Bulk` 暂停时调用（暂停不是丢弃）。
        private void NoteUntoleratedDrop(Peer peer, byte opcode, string where)
        {
            untoleratedDrops++;
            if (peer == null || peer.transportRecoveryPending) return;
            if (peer.untoleratedDrops != uint.MaxValue) peer.untoleratedDrops++;
            long dropped = peer.untoleratedDrops;
            if (dropped == 1 || dropped % 16 == 0)
                LogBoth("Local drop of a reliable datagram: where=" + where + " type=0x"
                    + opcode.ToString("X2") + " peer=" + peer.handle.id + " dropped=" + dropped
                    + " total=" + untoleratedDrops);
            if (dropped < UntoleratedDropLimit) return;
            peer.untoleratedDrops = 0;
            untoleratedDropEscalations++;
            LogBoth("Local reliable drops exceeded the limit: where=" + where + " peer="
                + peer.handle.id + " limit=" + UntoleratedDropLimit
                + " escalations=" + untoleratedDropEscalations);
            peer.transportRecoveryPending = true;
            pendingTransportRecovery[peer.handle] = peer;
        }

        // Called only between top-level ticks, never while a broadcaster enumerates peers.
        private void ProcessTransportRecovery()
        {
            if (pendingTransportRecovery.Count == 0) return;
            List<KeyValuePair<PeerHandle, Peer>> pending =
                new List<KeyValuePair<PeerHandle, Peer>>(pendingTransportRecovery);
            pendingTransportRecovery.Clear();
            for (int i = 0; i < pending.Count; i++)
            {
                PeerHandle handle = pending[i].Key;
                Peer old = pending[i].Value;
                Peer current;
                if (!peers.TryGetValue(handle, out current) || !ReferenceEquals(current, old)
                    || !old.handle.Equals(handle)) continue;
                RemovePeerAndRetire(handle);
                DropDeferredPacketsFrom(handle);
                if (activeTransport != null) activeTransport.Close(handle, DisconnectReason.ProtocolError);
                if (IsClient)
                {
                    DiscardConnectionWork(old);
                    if (activeTransportKind == TransportKind.Udp)
                        SetManualPeer(udpTransport.HandleFor(handle.endpoint));
                    if (steamLobby != null) steamLobby.NoteSessionFailure("reliable-overflow");
                    sinceLastRx = PeerTimeout;
                    link = LinkState.Connecting;
                    linkError = "";
                }
                else if (!TryHoldLobbySeat(handle, old))
                    DropConnection(handle, old, "reliable-overflow");
            }
        }

        private void BroadcastPacket(byte[] pkt)
        {
            if (!TransportReady) return;
            if (IsClient)
            {
                if (HasManualPeer && PeerSendable(manualPeer)) SendTo(pkt, manualPeer);
                return;
            }
            // The same datagram is already ready for every live target. No deferred queue or
            // frame-end flush: controls stay on SendTo, and a one-target broadcast doesn't wait.
            IReadySendBatch batch = peers.Count > 1 ? activeTransport as IReadySendBatch : null;
            if (batch != null && ChannelIdOf(pkt) == ChannelId.Control) batch = null;
            int ready = 0;
            byte[] legacyPoof = null;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
            {
                if (kv.Value.assignedSlot > 0 && kv.Value.lastRx < PeerTimeout && PeerSendable(kv.Key))
                {
                    broadcastPeerSends++;
                    byte[] outgoing = pkt;
                    if (!kv.Value.stablePoof && pkt[4] == MsgWorldEnvelope && pkt.Length >= WorldEnvelopeSize + EnemyTransmogrifyWire.HeaderSize
                        && pkt[WorldEnvelopeSize + 4] == EnemyTransmogrifyWire.Message
                        && (pkt[WorldEnvelopeSize + EnemyTransmogrifyWire.FlagsOffset] & EnemyTransmogrifyWire.FlagRegisteredVfx) != 0)
                    {
                        if (legacyPoof == null) legacyPoof = EnemyTransmogrifyWire.WithoutRegisteredVfx(pkt);
                        outgoing = legacyPoof;
                    }
                    if (batch == null) SendTo(outgoing, kv.Key);
                    else
                    {
                        TransportSendPolicy policy;
                        if (!RejectSendTo(outgoing, kv.Key, out policy).HasValue)
                            broadcastSends[ready++] = new SteamSocketSend {
                                Peer = kv.Key, Policy = policy, Buffer = outgoing, Count = outgoing.Length };
                    }
                    continue;
                }
                broadcastPeerSkips++;
                // P3 §8.4：这条连接在会话里还算"活着"（有座位、没超时），却是**发送闸门**判它不可发
                // ⇒ 这一批里给它的不可丢包就地没了。超时/未入座的对端走各自的清退路径（不在这里重复
                // 计数），所以只对"仍然活着却发不出去"的那种跳过做不可丢语义的计数与升级。
                if (kv.Value.assignedSlot > 0 && kv.Value.lastRx < PeerTimeout && pkt != null
                    && pkt.Length >= 8)
                {
                    byte skipType = InnerTypeOf(pkt);
                    if (!EtgMultiplayerTransportPolicy.IsLossTolerant(skipType))
                        NoteUntoleratedDrop(kv.Value, skipType, "broadcast-gate");
                }
                if (!broadcastSkipLogged && pkt[4] == MsgEnemySnap)
                {
                    broadcastSkipLogged = true;
                    LogBoth("BROADCAST SKIPPED 0x10 slot=" + kv.Value.assignedSlot
                        + " lastRx=" + kv.Value.lastRx.ToString("0.0") + "s peers=" + peers.Count);
                }
            }
            if (ready > 0) SubmitReadySends(batch, broadcastSends, ready, false);
        }

        private void SubmitReadySends(IReadySendBatch batch, SteamSocketSend[] sends, int count, bool continueSkipped)
        {
            try
            {
                batch.TrySendBatch(sends, count);
                for (int i = 0; i < count; i++)
                {
                    SteamSocketSend item = sends[i];
                    // The mesh sender used to try every chunk independently. SDK zero is the
                    // only definite skip; never replay an accepted, rejected or ambiguous entry.
                    if (continueSkipped && item.Result == SendResult.NotAttempted)
                    {
                        sendNotAttempted++;
                        item.Result = activeTransport.TrySend(item.Peer, item.Policy, item.Buffer, item.Offset, item.Count);
                    }
                    CompleteSendTo(item.Buffer, item.Peer, item.Policy, item.Result);
                }
            }
            finally { Array.Clear(sends, 0, count); }
        }

        private readonly StateFrameCoalescer stateCoalescer = new StateFrameCoalescer();
        private readonly StateFrameCoalesceWire.CoalescedSubPacket[] coalescedUnpackScratch =
            new StateFrameCoalesceWire.CoalescedSubPacket[StateFrameCoalesceWire.MaxSubPackets];
        private readonly byte[][] coalescedRealtimeBuffers = new byte[StateFrameCoalesceWire.MaxSubPacketBytes + 1][];
        private StateFrameCoalescer.SliceSendCallback cachedCoalesceSingleSend;
        private StateFrameCoalescer.BatchCompletionCallback cachedCoalesceBatchComplete;

        private bool TryCoalesceWorldBroadcast(byte[] inner)
        {
            if (localSessionLeftNatively || !TransportReady || inner == null) return false;
            if (!StateFrameCoalesceWire.IsEligible(inner, 0, inner.Length)) return false;

            EnsureCoalesceDelegates();
            ushort floor = (ushort)(IsClient ? myFloor : hostFloorCounter);
            uint originBinding = LocalOriginBinding();

            if (IsClient)
            {
                if (!HasManualPeer || !PeerSendable(manualPeer)) return true;
                return stateCoalescer.TryEnqueue(manualPeer, inner, 0, inner.Length,
                    floor, sessionEpoch, wireSessionId, originBinding, cachedCoalesceSingleSend);
            }

            bool allQueued = true;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
            {
                if (kv.Value.assignedSlot > 0 && kv.Value.lastRx < PeerTimeout && PeerSendable(kv.Key))
                {
                    broadcastPeerSends++;
                    if (!stateCoalescer.TryEnqueue(kv.Key, inner, 0, inner.Length,
                        floor, sessionEpoch, wireSessionId, originBinding, cachedCoalesceSingleSend))
                    {
                        allQueued = false;
                        byte[] fallback = WrapWorldPacket(inner);
                        if (fallback != null) SendTo(fallback, kv.Key);
                    }
                    continue;
                }
                broadcastPeerSkips++;
            }
            return allQueued || peers.Count > 0;
        }

        private bool TryCoalesceWorldSend(byte[] inner, PeerHandle target)
        {
            if (localSessionLeftNatively || !TransportReady || inner == null || !target.IsValid) return false;
            if (!StateFrameCoalesceWire.IsEligible(inner, 0, inner.Length)) return false;
            EnsureCoalesceDelegates();
            ushort floor = (ushort)(IsClient ? myFloor : hostFloorCounter);
            return stateCoalescer.TryEnqueue(target, inner, 0, inner.Length,
                floor, sessionEpoch, wireSessionId, LocalOriginBinding(), cachedCoalesceSingleSend);
        }

        private void FlushStateCoalescer()
        {
            if (localSessionLeftNatively || !TransportReady)
            {
                stateCoalescer.Clear();
                return;
            }
            EnsureCoalesceDelegates();
            IReadySendBatch batch = activeTransport as IReadySendBatch;
            stateCoalescer.FlushFrame(cachedCoalesceSingleSend, batch, cachedCoalesceBatchComplete);
        }

        private void EnsureCoalesceDelegates()
        {
            if (cachedCoalesceSingleSend == null)
                cachedCoalesceSingleSend = SendCoalescedSliceTo;
            if (cachedCoalesceBatchComplete == null)
                cachedCoalesceBatchComplete = CompleteCoalescedBatchItem;
        }

        private SendResult SendCoalescedSliceTo(PeerHandle to, TransportSendPolicy policy,
            byte[] buffer, int offset, int count)
        {
            if (localSessionLeftNatively)
            {
                nativeLeaveSendsBlocked++;
                return SendResult.NotConnected;
            }
            sendAttempts++;
            Peer recoveryPeer;
            if (peers.TryGetValue(to, out recoveryPeer) && recoveryPeer != null
                && recoveryPeer.transportRecoveryPending)
            {
                sendNotConnected++;
                return SendResult.NotConnected;
            }
            if (activeTransport == null || !to.IsValid)
            {
                sendErrors++;
                packetsOutDroppedNoTransport++;
                return SendResult.NotConnected;
            }
            SendResult result = activeTransport.TrySend(to, policy, buffer, offset, count);
            return CompleteCoalescedSliceSend(buffer, offset, count, to, policy, result);
        }

        private void CompleteCoalescedBatchItem(PeerHandle to, TransportSendPolicy policy,
            byte[] buffer, int count, SendResult result)
        {
            sendAttempts++;
            CompleteCoalescedSliceSend(buffer, 0, count, to, policy, result);
        }

        private SendResult CompleteCoalescedSliceSend(byte[] pkt, int offset, int count,
            PeerHandle to, TransportSendPolicy policy, SendResult result)
        {
            if (result == SendResult.NotAttempted) { sendNotAttempted++; return result; }
            if (result == SendResult.Sent || result == SendResult.BufferConsumed)
            {
                packetsOut++;
                Peer sentPeer;
                if (peers.TryGetValue(to, out sentPeer) && sentPeer != null)
                {
                    sentPeer.lastTxAt = Time.unscaledTime;
                    NotePeerTrace(sentPeer, pkt[offset + 4], (byte)policy.Channel, true);
                    if (sentPeer.datagramsSentTo != uint.MaxValue)
                        sentPeer.datagramsSentTo++;
                }
                ProfileSend(count);
                return result;
            }
            if (result == SendResult.NotConnected) { sendNotConnected++; return result; }
            if (result == SendResult.WouldBlock) { sendWouldBlock++; return result; }
            if (result == SendResult.InvalidPacket) { sendInvalidPackets++; return result; }
            if (result == SendResult.Dropped) { sendDropped++; return result; }
            sendErrors++;
            return result;
        }

        private void HandleStateCoalescedBatch(byte[] data, PeerHandle source, bool clientReceiving)
        {
            int count;
            if (!StateFrameCoalesceWire.TryUnpackSlices(data, 0, data.Length, coalescedUnpackScratch, out count))
            {
                envelopeRejects++;
                ProfileInvalidPacket(StateFrameCoalesceWire.Message);
                return;
            }
            DispatchStateCoalescedBatch(data, source, clientReceiving, count);
        }

        private void DispatchStateCoalescedBatch(byte[] data, PeerHandle source, bool clientReceiving, int count)
        {
            bool profileChildren = profileEnabled;
            for (int i = 0; i < count; i++)
            {
                StateFrameCoalesceWire.CoalescedSubPacket slice = coalescedUnpackScratch[i];
                bool valid;
                bool validated = TryValidatePacketShape(data, slice.Offset, slice.Length, slice.Opcode, out valid);
                if (validated && !valid) continue;
                bool borrow = validated && CanBorrowEnvelopeInner(slice.Opcode);
                byte[] sub = borrow ? coalescedRealtimeBuffers[slice.Length] : null;
                if (sub == null)
                {
                    sub = new byte[slice.Length];
                    if (borrow) coalescedRealtimeBuffers[slice.Length] = sub;
                }
                Buffer.BlockCopy(data, slice.Offset, sub, 0, slice.Length);
                if (!validated && !IsCompletePacket(sub)) continue;
                long childStart = profileChildren ? profileClock.ElapsedTicks : 0L;
                if (clientReceiving) DispatchClientWorldPacket(sub, source);
                else HandleClientWorldPacket(sub, source);
                if (profileChildren) ProfileCoalescedChild(slice.Opcode, profileClock.ElapsedTicks - childStart);
            }
        }

        // host-only: every descent derives this floor's seed and syncs clients.
        // Called by the Harmony prefix on GameManager.LoadNextLevel.
        internal void OnBeforeLoadNextLevel()
        {
            if (!hosting || !sessionStarted) return;
            FloorDescriptor destination = DescribeNativeDestination(null, true);
            if (destination != null) BeginHostFloor(destination);
        }

        internal void OnSessionStartPressed()
        {
            RequestLobbyStart();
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

        // V-1②（`Revision` 不动，同版追加）：心跳尾部 [24..27] 是本端**这一条连接上累计成功发送**
        // 的数据报数（u32 小端）——对端拿它减掉自己解出的数量，就是线上丢掉的。
        // 为什么只有心跳能加尾：`MsgPlayerState` 的长度是**精确**判据（`data.Length ==
        // PlayerStatePacketSize`，加长会被整包拒掉，位置同步全灭），`MsgIdentity` 的尾部已被
        // origin binding 用掉（`EtgMultiplayerIdentity.cs:205-207`）。心跳的判据是
        // `data.Length >= PacketSize`，旧端只读 [0..23]、从不看尾部，所以加尾对旧端既可见又不破
        // （同 `MsgIdentity` 的尾字段先例）。
        private static void FillHeartbeatPacket(byte[] pkt, byte slot, Vector3 pos, byte flags, byte anim,
            byte frameIdx, byte sprX, ushort floor, uint datagramsSent, uint stampMs, uint echoStamp,
            byte pingTableFlags, ushort[] pingTable)
        {
            WritePacketHeader(pkt, MsgHeartbeat, slot, pos, flags, anim, floor);
            pkt[20] = frameIdx;
            pkt[21] = sprX;
            ProjectileWire.WriteUInt32(pkt, PacketSize, datagramsSent);
            ProjectileWire.WriteUInt32(pkt, PacketSize + HeartbeatDatagramCountSize, stampMs);
            ProjectileWire.WriteUInt32(pkt, PacketSize + HeartbeatDatagramCountSize + 4, echoStamp);
            // Host 权威 Ping 表（低频）：标志为 0 时读侧一个字节都不碰。
            int tableOffset = PacketSize + HeartbeatDatagramCountSize + HeartbeatPingSize;
            pkt[tableOffset] = pingTableFlags;
            for (int index = 0; index < 4; index++)
                ProjectileWire.WriteUInt16(pkt, tableOffset + 1 + index * 2, pingTable[index]);
        }

        // Host 权威 Ping 表：主机每 5s 填一次并广播；客户端只读（不自己算别人的延迟）。
        private readonly ushort[] heartbeatPingTable = new ushort[4] { PingUnknown, PingUnknown, PingUnknown, PingUnknown };
        private float nextPingReportAt;
        private bool pingTableBroadcastDue;
        private readonly float[] reportedPingMs = new float[4] { -1f, -1f, -1f, -1f };
        private readonly float[] reportedPingAt = new float[4];

        private static uint NowStampMs()
        {
            return (uint)(Time.realtimeSinceStartup * 1000f);
        }

        // V-1②：尾部只在"够长"时才读。旧格式（24 字节）的心跳照样收下，但**不碰**已记录的值——
        // 这正是"不升版加宽"的读侧纪律：`false` 时读侧一个字节都不动。
        // **短包兼容路径有计数**：每一次"缺计数尾"的心跳都记一笔（`heartbeatCountAbsent`）。没有这个
        // 读数时，"对端是旧端（永远不报数）"与"这条连接零丢包"在日志上长得一模一样，`lost=0` 会被读成
        // 后者的假阳性。只增不减的计数器（有界，周期 `[diag]` 行读 `hbNoCount=`）。
        private long heartbeatCountAbsent;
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

        // V-1②：学对端自报的累计发送数。取**最大值**（乱序/重复的心跳不许让它倒退，与姿态序号同一
        // 纪律）。基线是**两个计数器的快照**，不是"把解码数清零"——差值按偏移量算：
        //   lost = (自报 − 自报基线) − (解出 − 解出基线)，钳 0
        // 这样"对端重启后自报值从 20 重来、而本端已解出 25"只会读成 0，绝不出现负数；基线一换
        // （对端重启 = origin binding 变，或换局 = sessionEpoch 变）就重新取快照。
        private void NotePeerDatagramsSent(Peer peer, uint sent, uint epoch)
        {
            if (!peer.hasDatagramBaseline || peer.datagramBaselineEpoch != epoch
                || peer.datagramBaselineBinding != peer.originBinding)
            {
                peer.hasDatagramBaseline = true;
                peer.datagramBaselineEpoch = epoch;
                peer.datagramBaselineBinding = peer.originBinding;
                peer.peerDatagramsSent = sent;
                peer.datagramSentBase = sent;
                peer.datagramDecodedBase = peer.peerDatagramsDecoded;
                return;
            }
            if (sent > peer.peerDatagramsSent) peer.peerDatagramsSent = sent;
        }

        // V-1②：本端为这条连接解出的数据报数（`HandlePacket` 通过完整性闸门的每一条）。
        // 第 16 轮（会话丢失定性）：同一步里记下类型/通道/时刻——"它最后发来的是什么、什么时候"
        // 从此永远可查，而不是只能看到一个倒计时读数。
        private static void NotePeerDatagramDecoded(Peer peer, byte type, byte channel)
        {
            if (peer.peerDatagramsDecoded != uint.MaxValue) peer.peerDatagramsDecoded++;
            NotePeerTrace(peer, type, channel, false);
        }

        // V-1②：诊断读数 = 自报增量 − 解出增量，钳 0。
        private static uint DatagramLossOf(Peer peer)
        {
            uint sent = peer.peerDatagramsSent > peer.datagramSentBase
                ? peer.peerDatagramsSent - peer.datagramSentBase : 0u;
            uint decoded = peer.peerDatagramsDecoded > peer.datagramDecodedBase
                ? peer.peerDatagramsDecoded - peer.datagramDecodedBase : 0u;
            return sent > decoded ? sent - decoded : 0u;
        }

        // V-1②：`slot:lost` 逐连接列（`0:` = 还没有槽位的对端，客户端到主机那一条就是它）。
        // 自带一块复用缓冲：调用点在 `TickLog` 的同一个 `sb` 链上，绝不能借用那一块。
        private readonly StringBuilder datagramLossText = new StringBuilder(48);
        private string DescribeDatagramLoss()
        {
            if (peers.Count == 0) return "-";
            datagramLossText.Length = 0;
            bool first = true;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
            {
                if (!kv.Value.hasDatagramBaseline) continue;
                if (!first) datagramLossText.Append('/');
                first = false;
                datagramLossText.Append(kv.Value.assignedSlot).Append(':').Append(DatagramLossOf(kv.Value));
            }
            return first ? "-" : datagramLossText.ToString();
        }

        // F3: PLAYER_STATE carries a monotonic per-connection sequence in
        // [24..27].  The receiver rejects an older or equal sequence before it
        // touches position, animation or history, so a delayed or duplicated
        // datagram can never roll a player back (protocol 17).
        // R2/protocol 18: [28..31] carries the sender's own millisecond tick, so
        // the render timeline follows the real sampling interval instead of the
        // local arrival frame or a fixed 50ms assumption.
        private static byte[] BuildPlayerStatePacket(byte slot, Vector3 pos, byte flags, byte clipIdx,
            byte frameIdx, byte sprX, ushort floor, uint seq, uint sourceTick, byte[] buffer = null)
        {
            // The buffer is the wire size itself: a hand-typed length here is how the pose packet
            // and its validator drift apart, and the failure lands in the send path as an
            // IndexOutOfRange from the footer writer instead of as a packet.
            byte[] pkt = buffer ?? new byte[PlayerStatePacketSize];
            if (buffer != null) Array.Clear(pkt, 32, PlayerStatePacketSize - 32);
            ProjectileWire.WriteUInt32(pkt, 0, Magic);
            pkt[4] = MsgPlayerState;
            pkt[5] = slot;
            pkt[6] = flags;
            pkt[7] = clipIdx;
            ProjectileWire.WriteSingle(pkt, 8, pos.x);
            ProjectileWire.WriteSingle(pkt, 12, pos.y);
            ProjectileWire.WriteSingle(pkt, 16, pos.z);
            pkt[20] = frameIdx;
            pkt[21] = sprX;
            ProjectileWire.WriteUInt16(pkt, 22, floor);
            ProjectileWire.WriteUInt32(pkt, 24, seq);
            ProjectileWire.WriteUInt32(pkt, 28, sourceTick);
            return pkt;
        }

        private bool TryGetLocalPlayerPosition(out Vector3 pos)
        {
            pos = Vector3.zero;
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.IsLoadingLevel) { poseGate = "loading"; return false; }
                if (IsClient)
                {
                    string gate = FloorWindowState.PoseGate(pendingStartSeen, followLoadTimer >= 0f,
                        pendingStartSeen && ClientFloorEstablished());
                    if (gate != null) { poseGate = gate; return false; }
                }
                PlayerController pc = gm.PrimaryPlayer;
                if (pc == null || pc.gameObject == null) { poseGate = "no-player"; return false; }
                pos = pc.transform.position;
                poseGate = "ok";
                return true;
            }
            catch (Exception error)
            {
                // 与 no-player 区分：有 PlayerController 但读取 position 抛异常。
                poseGate = "exception:" + error.GetType().Name;
                return false;
            }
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

        // Accepts an IPv4 address (default port) or "IPv4:port".
        private static bool ParseConnectTarget(string text, int defaultPort, out IPEndPoint target)
        {
            target = null;
            if (string.IsNullOrEmpty(text)) return false;
            string value = text.Trim();
            if (value.Length == 0) return false;
            int port = defaultPort;
            int colon = value.LastIndexOf(':');
            if (colon > 0)
            {
                string host = value.Substring(0, colon);
                string tail = value.Substring(colon + 1);
                int parsed;
                if (tail.Length > 0 && tail.Length <= 5 && int.TryParse(tail, out parsed)
                    && parsed > 0 && parsed <= 65535)
                {
                    IPAddress probe;
                    if (IPAddress.TryParse(host, out probe)) { value = host; port = parsed; }
                }
            }
            IPAddress address;
            if (!IPAddress.TryParse(value, out address) || address.AddressFamily != AddressFamily.InterNetwork) return false;
            if (port <= 0 || port > 65535) return false;
            target = new IPEndPoint(address, port);
            return true;
        }

        private void TickLog(float dt)
        {
            logAccumulator -= dt;
            bool detailed = verboseLogs || perfReportAlways;
            if (logAccumulator > 0f && (detailed || (lastLoggedLink == link && lastLoggedPeerCount == peers.Count))) return;
            logAccumulator = detailed ? cfgLogInterval.Value : 30f;
            lastLoggedLink = link;
            lastLoggedPeerCount = peers.Count;
            if (detailed) LogDiagnosticSnapshot();
            LogBoth("LINK tag=" + (tag.Length > 0 ? tag : "-") + " link=" + link
                + " peers=" + peers.Count + " " + DescribePeerLinks());
        }

        private void LogDiagnosticSnapshot()
        {
            GameManager gm = null;
            try { gm = GameManager.Instance; } catch { }

            StringBuilder sb = new StringBuilder();
            sb.Append("[diag] tag=" + (tag.Length > 0 ? tag : "-"));
            sb.Append(", link=" + link);
            sb.Append(", listen=" + boundPort);
            sb.Append(", hosting=" + hosting);
            sb.Append(", mySlot=" + mySlot);
            sb.Append(", peers=" + peers.Count);
            sb.Append(", remotes=" + remotePlayers.Count + ", ghosts=" + ghosts.Count);
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                Peer p = kv.Value;
                sb.Append(" [s").Append(kv.Key).Append(" char=").Append(p.charIdentity);
                if (p.hasPos) sb.Append(" ").Append(p.lastPos.ToString("F1"));
                sb.Append(" seq=").Append(p.poseGate.Watermark.HasPoseSeq
                    ? p.poseGate.Watermark.PoseSeq.ToString() : "-");
                sb.Append(" rx=" + poseRxBySlot[kv.Key]
                    + " rev=" + p.poseGate.Watermark.Revisions
                    + " dup=" + p.poseGate.Watermark.DuplicateRejects
                    + " stale=" + p.poseGate.Watermark.StaleRejects
                    + " nsRej=" + p.poseGate.Watermark.NamespaceRejects
                    + " disc=" + p.poseGate.Watermark.Discontinuities
                    + " rst=" + p.poseGate.Watermark.Resets
                    + " lastReject=" + (p.poseGate.Watermark.LastRejectReason.Length > 0
                        ? p.poseGate.Watermark.LastRejectReason : "-"));
                if (p.originBinding != 0u) sb.Append(" ob=").Append(p.originBinding);
                // 2026-10-27 播放缓冲：当前播放延迟 / 迟到量估计（毫秒）。
                if (p.playoutClock.Started)
                    sb.Append(" po=").Append(Mathf.RoundToInt(p.playoutClock.Delay * 1000f))
                        .Append("/").Append(Mathf.RoundToInt(p.playoutClock.Lateness * 1000f));
                PlayerVitals vitals;
                if (playerVitals.TryGetValue(kv.Key, out vitals))
                    sb.Append(" off=").Append(vitals.hitboxOffset.ToString("F2"));
                sb.Append("]");
            }
            sb.Append(", staleSeq=" + stalePlayerStateRejects);
            // 2026-10-27：远端身体渲染路径帧数（插值/缓冲见底外推/旧外推路径）与断流期间保住的敌人副本次数。
            sb.Append(", playout=" + playoutInterpolatedFrames + "/" + playoutExtrapolatedFrames + "/" + playoutLegacyFrames
                + " heldInOutage=" + enemyReplicasHeldInOutage);
            // 现场闪烁归因：`bodyHidden` = 我上报过多少条"身体被藏"的包，`invuln` = 其中处于无敌帧的条数。
            sb.Append(", bodyHidden=" + bodyHiddenSamples + "/invuln:" + bodyHiddenInvulnSamples);
            // P3-2 诊断：回收请求 / 无描述符销毁 / 移除到达 三个计数，定位 D 端幽灵的最后一环。
            { int recent = 0, total = 0; long maxPoses = 0; float now = Time.unscaledTime;
                foreach (KeyValuePair<int, EnemyState> pe in enemyStates)
                { if (pe.Value == null) continue; total++; if (now - pe.Value.lastPoseAt < 1f) recent++;
                  if (pe.Value.poses > maxPoses) maxPoses = pe.Value.poses; }
                sb.Append(", p32=stale:" + staleReplicaRequests + "/discard:" + enemyReplicasDiscarded
                + "/rmArr:" + enemyRemoveArrivals + "/rmSend:" + enemyRemovalResendsSent
                + "/fb:" + replicaDiscardFallbacks + "/rep:" + total + "/recent:" + recent + "/maxPoses:" + maxPoses
                + "/hostPruned:" + hostDeadReplicaPruned); }
            sb.Append(", " + DescribeBossRx());
            sb.Append(", r2=envRej:" + envelopeRejects + "/sess:" + envelopeSessionRejects
                + "/floor:" + envelopeFloorRejects + "/orig:" + envelopeOriginRejects
                + "/wire:" + wireSessionRejects + " barePose:" + barePoseRejects
                // 按家族细分：goop 操作包在会话/楼层门里被丢了几个（`goop=431/431` 这类"自报已应用"
                // 的读数看不出这一层，而丢掉的 id 一旦被主机 journal 修剪就再也回不来了）。
                + "/goRs:" + envSessionGoopOpRejects + "/goRf:" + envFloorGoopOpRejects
                + " dupSample:" + duplicatePlayerSamples + " poseOrig:" + poseOriginRejects
                + " poseSess:" + poseSessionRejects + " nsReset:" + poseNamespaceResets
                + " poseTx=" + poseTx + " heartbeatAttempts=" + heartbeatAttempts
                + " poseGate=" + poseGate + " sendAccumulator="
                + sendAccumulator.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                + " sendTargets=" + sendTargets.Count
                + " sameRev=" + sameRevAccepted
                + " poseDrop=" + DescribePoseDrops()
                + " envPoseIn:" + envelopedPosePacketsIn + "/out:" + envelopedPosePacketsOut);
            sb.Append(", r3=" + DescribeIncomeState());
            sb.Append(", hh=recv" + hostHitRequestsReceived + ":none" + hostHitNoSuchEnemy
                + ":floor" + hostHitWrongFloor + ":gone" + hostHitActorGone + ":dead" + hostHitEnemyDead
                + ":noCol" + hostHitNoCollider + ":unk" + hostHitUnexplained
                + ":nosess" + pendingEnemyHitsDroppedNoSession);
            sb.Append(", is=host" + instantSlowHostApplied + ":client" + instantSlowClientApplied
                + ":relay" + instantSlowRelayed + ":dup" + instantSlowDuplicates
                + ":bad" + instantSlowInvalid + ":exp" + instantSlowRejectedClient
                + ":pend" + pendingInstantSlow.Count);
            if (hostHitUnexplained > 0) sb.Append(" hhLast[").Append(hostHitUnexplainedLast).Append("]");
            // P6-2/P3-1: the death-descriptor counters had no periodic output, so the actual
            // loss rate was invisible (diag only carried dsum=unbound).  They are published
            // here so "the animation played wrong because the descriptor was lost" can be
            // told apart from "the descriptor arrived and was applied".
            sb.Append(" dedx=sent").Append(deathDescriptorsSent)
                // #205：碎片簇事实计数（捕获/发送；接收侧计数见 SHARD-FX 日志行）。
                .Append(":shrd").Append(shardBurstsCaptured)
                // E7 诊断（只读）：`sent` 只在 `BroadcastWorldPacket` 之后无条件累加，
                // 因此它**不能**证明包真的出去了；`ns` 是 `WrapWorldPacket` 因会话闸门返回 null 的次数，
                // `res` 是冗余重播实际发出的次数（F.17 读到 4）。
                .Append(":ns").Append(worldPacketsDroppedNoSession)
                .Append(":res").Append(deathDescriptorResendsSent)
                // E7：被会话/纪元门按类型丢掉的死亡描述符数（永久计数，清会话不清零）。
                .Append(":edr").Append(envDeathEpochRejectsEver)
                .Append(":app").Append(deathDescriptorsApplied)
                .Append(":miss").Append(deathDescriptorMisses)
                .Append(":lgc").Append(deathLegacyPlays)
                .Append(":dir").Append(deathDirectionalPlays)
                .Append(":ang").Append(deathAnglePlays)
                // 第 27 轮续⑭：**无描述符**（死亡包丢了）时按尸体自身朝向解析成功的次数 ——
                // 这些以前一律落进 `lgc`（固定 22.5° 的 legacy 顺序），修好之后应当出现在这里。
                .Append(":fbk").Append(deathFacingPlays)
                .Append(":fbp").Append(deathLastFallbackPath)
                // P3-1 验收的"三类完整度逐类断言"（方向 / 冻结 / 碎裂）：前两类已有 `dir`/`ang`，
                // 冻结/碎裂/快速碎裂原先只有内部计数、周期 diag 读不到 ⇒ 补进这一行（只读、不改变行为）。
                .Append(":frz").Append(deathVariantFreezePlays)
                .Append(":sht").Append(deathVariantShatterPlays)
                .Append(":qsh").Append(deathVariantQuickShatterPlays)
                .Append(":pend").Append(pendingDeathDescriptors.Count)
                // These three only ever grew before this: "the descriptor arrived late and was
                // written off against its own tombstone" and "it never arrived" were one number
                // in a run.  `:grace` is opened/resolved/expired.
                .Append(":tomb").Append(deathDescriptorsTombstoned)
                .Append(":ddrop").Append(deathDescriptorsDropped)
                .Append(":grace").Append(corpseGraceOpened).Append("/").Append(corpseGraceResolved)
                .Append("/").Append(corpseGraceExpired)
                // #205/#212：同步终局的捕获/发布数 —— 两者相等才说明每条捕获都带出了描述符。
                .Append(":fin").Append(finalizedDeathCaptures).Append("/").Append(finalizedDeathPublishes)
                .Append(":disc").Append(enemyReplicasDiscarded)
                .Append(":res").Append(deathDescriptorResendsSent)
                // W-1：死亡可靠流（消费/挂起/去重/拒收/补发/越过 + ACK 三计数），定长无界风险。
                .Append(' ').Append(DescribeDeathStream());
            sb.Append(", card=").Append(cardRefreshDiag)
                .Append(", wipe=").Append(coopWipeReleases).Append("[").Append(coopDeathVerdict).Append("]")
                .Append(", dsum=").Append(deathSummaryReport).Append(" open=").Append(deathSummaryOpenReport)
                .Append(" seen=").Append(deathSummaryPagesSeenMax).Append("/").Append(deathSummaryPagesSeen).Append(" sw=").Append(deathSummarySwitches)
                .Append(" rb=").Append(deathSummaryRebuilds).Append(" slots=").Append(deathSummarySlots);
            sb.Append(" rs=pkt").Append(runStatsPacketsReceived).Append(":after")
                .Append(runStatsPacketsAfterFinal).Append(":hwp").Append(hwpStatsEntered)
                .Append(":disp").Append(runStatsDispatchReached);
            sb.Append(" app=try").Append(statsApplyAttempts).Append(":stale").Append(statsApplyStale)
                .Append(":ok").Append(statsIdentitiesApplied).Append(" last[").Append(statsApplyLast).Append("]");
            sb.Append(" st=bc").Append(statsBroadcasts).Append(":chg").Append(statsChangedRecordsLast)
                .Append("/").Append(statsChangedRecordsMax).Append(":sent").Append(statsRecordsSent);
            sb.Append(" post=calls").Append(damagePostfixCalls).Append(":nost").Append(damagePostfixNoState)
                .Append(":zero").Append(damagePostfixZeroApplied).Append(" last[").Append(damagePostfixLastSeen).Append("]");
            sb.Append(" attr[").Append(hostAttributionLast).Append(" tot=")
                .Append(hostAttributionTotal.ToString("0.##",
                    System.Globalization.CultureInfo.InvariantCulture)).Append("]");
            sb.Append(", r3c=" + DescribeIncomeCounters());
            sb.Append(", g=" + DescribeGoopCounters());
            sb.Append(", cells=" + DescribeGoopCellDigest());
            sb.Append(", " + DescribeEnemyStatus());
            // #240：血量镜像的取证计数（tx 三路 / rx / 落写 / 拒收 / 待定 / 日志行数）。
            sb.Append(", " + DescribeEnemyHealth());
            // #207：子相位通道的取证计数（tx / rx / 落写 / 拒收 / 未知路径·clip / 待定 / 日志行数）。
            sb.Append(", " + DescribeEnemyChildAnim());
            sb.Append(", " + DescribeHelicopterDeath());
            sb.Append(", pkc=" + DescribePickupCounters());
            // #319：销毁路径 parent-room 失效计数。逐次 miss 由 RetirePedestalView 打
            // [diag] pedestal-retire 行；这里进周期收据，值自最近一次 ClearPedestalViews 起算。
            sb.Append(", pdRet=" + pedestalRetireRoomMissing);
            sb.Append(", env=" + DescribeEnvironmentIndex());
            sb.Append(", " + DescribeReplicaPresentation());
            sb.Append(", " + DescribeRemoteGuns());
            sb.Append(", " + DescribePresentation());
            sb.Append(", " + DescribeThrowPath());
            sb.Append(", costume=swaps" + costumeSwaps + ":miss" + costumeMissing);
            sb.Append(", snap=tx" + snapChunksSent + ":rx" + snapRxCount + ":inv" + snapInvalidCount
                + ":unf" + snapUndefinedFlagCount + ":read" + snapReadFromSocket);
            // Sizes of the long-lived containers, so a 20-minute soak's managed growth can be
            // attributed to a map (or ruled out) instead of guessed at.  These are sizes, not
            // cumulative counters - a bounded session shows flat numbers here.
            sb.Append(", maps=es" + enemyStates.Count + ":pp" + pendingEnemyPoses.Count
                + ":ps" + pendingEnemySpawns.Count + ":rp" + remoteProjectiles.Count
                + ":pk" + netPickupsById.Count + ":ts" + teammateShots.Count
                + ":ms" + missingEnemyIds.Count);
            // #282: 客机 DOWN 期间 0x30 记录只进 pending 却不再 materialize（本地玩家倒地 -> 就绪闸）。
            // 有界只读计数：每 5s 的 [diag] 里做一次 <=PendingCapacity(512) 项的扫描，无分配；wire/Rev 不变。
            int pendingStuck = 0, pendingAliveStuck = 0;
            {
                float pendingNow = Time.unscaledTime;
                foreach (KeyValuePair<uint, NetworkProjectile> pendingEntry in pendingProjectiles)
                {
                    NetworkProjectile pendingState = pendingEntry.Value;
                    if (pendingState == null) continue;
                    float pendingAge = pendingNow - pendingState.receivedAt;
                    if (pendingAge <= PendingProjectilePolicy.TemplateDeadlineSeconds) continue;
                    pendingStuck++;
                    if (pendingNow - pendingState.lastPacket <= 0.75f)       // 仍在收包刷新
                        pendingAliveStuck++;
                }
            }
            sb.Append(", t282=down" + (localDowned ? 1 : 0) + ":pst" + (pendingStartSeen ? 1 : 0)
                + ":pend" + pendingProjectiles.Count + ":prep" + preparedProjectiles.Count
                + ":stuck" + pendingStuck + ":alive" + pendingAliveStuck
                + ":cg" + workGovernor.CreateGranted(FrameWorkGovernor.CreateClassProjectile)
                + "/" + workGovernor.CreateDeferredItems(FrameWorkGovernor.CreateClassProjectile)
                + "/" + workGovernor.CreateQuotaFor(FrameWorkGovernor.CreateClassProjectile));
            sb.Append(", shots=tx" + playerShotFramesSent + "/" + playerShotEndsSent
                + ":rx" + playerShotSnapshotsReceived + ":obj" + teammateShotsCreated
                + ":end" + teammateShotsEnded + ":cs" + remoteCasingsSpawned
                // P3-2: why a local projectile did not enter 0x77 (seen-but-not-ready /
                // template-unresolved) and how many tiled sprites are now captured.
                + ":nrdy" + playerShotNotReady + ":unr" + playerShotUnresolved
                + ":tiled" + playerShotTiledCaptured
                // The silently-dropped half: `nospr` is a *player* projectile whose body is not
                // a tk2d sprite at all (no representation in this frame format), `own`/`beam`
                // are the two deliberate skips, `rxpf`/`rxsv` are descriptions that arrived but
                // resolve to no prefab / to a prefab with no sprite on the receiving side.
                + ":nospr" + playerShotNoSprite + ":own" + playerShotForeignOwner
                + ":beam" + playerShotBeamSkipped + ":rxpf" + playerShotNoPrefab
                + ":rxsv" + playerShotNoVisual
                // Frames replayed after a shot ended but before its ending was announced: the
                // recovery a one-snapshot shot (a charged projectile that dies on contact) needs.
                + ":rply" + playerShotReplayFramesSent
                // 第 16 轮：收端三处"能整条丢掉"的闸（此前无计数器 ⇒ "帧没到"与"到了被闸掉"分不开）。
                // 判据（runId 20260921-053137-276 的 `no-replica`/bee 分诊）：任一值在涨 ⇒ 按该闸修；
                // `rx` 在涨而三者恒 0 ⇒ 帧根本没到 ⇒ 走发送/路由。
                + ":frj" + shotFrameRejected + ":latch" + shotEndedLatchDrops + ":cap" + shotCapacityDrops
                // 第 22 轮：收端**剩下的三个静默闸**（头部/乱序/描述变更）——`frj/latch/cap` 全 0 也不再
                // 等于"帧到了"：三者任一在涨就说明帧到了却被闸掉（`:hdr` 还带主机中继的二阶效应）。
                + ":hdr" + shotHeaderRejected + ":seq" + shotStaleSequenceDrops + ":desc" + shotDescriptionDrops);
            // P4-1/P4-2 (D17/D36): the effective global enemy-bullet-speed multiplier and the
            // inputs that decide it.  D17 requires ×1.3 (NOT the ×1.3^4 = ×2.856 the stat
            // product would give if four players carried the modifier in one process) and D36
            // requires the coop 0.9 compensation to be absent.  Reading the game's own
            // effective value (Projectile.EnemyBulletSpeedMultiplier) is what makes this
            // checkable in a live run instead of inferred from the source.
            sb.Append(", ebs=").Append(Projectile.EnemyBulletSpeedMultiplier.ToString("0.###"))
                .Append(":turbo").Append(GameManager.IsTurboMode ? 1 : 0)
                .Append(":type").Append(gm != null ? (int)gm.CurrentGameType : -1)
                .Append(":stat").Append(PlayerStats.GetTotalEnemyProjectileSpeedMultiplier().ToString("0.###"))
                .Append(":coop").Append(gm != null && gm.CurrentGameType == GameManager.GameType.COOP_2_PLAYER
                    ? gm.COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER.ToString("0.###") : "1")
                .Append(":health").Append(gm != null && gm.CurrentGameType == GameManager.GameType.COOP_2_PLAYER
                    ? gm.COOP_ENEMY_HEALTH_MULTIPLIER.ToString("0.###") : "1")
                // `sec` proves the stat product has a single factor in this topology: the mod
                // never leaves a real SecondaryPlayer behind, so GetTotalEnemyProjectileSpeed
                // Multiplier() cannot become a product of four players' modifiers.
                // `p1` is this machine's own player's modifier - the one the vanilla
                // UpdateTurboModeStats writes when Turbo is on.
                .Append(":sec").Append(gm != null && gm.SecondaryPlayer != null ? 1 : 0)
                .Append(":p1").Append(gm != null && gm.PrimaryPlayer != null
                    ? gm.PrimaryPlayer.stats.GetStatValue(PlayerStats.StatType.EnemyProjectileSpeedMultiplier)
                        .ToString("0.###") : "-");
            // P5-1：每槽位的 Curse 与四人均值（`D34` 的 Mimic 输入；`*` = 该槽位当前不在场，
            // 不计入均值）。放在周期 diag 里，才能从一次实跑里读出"各端 Curse 是否真的分开"。
            sb.Append(", curse=").Append(DescribeCurseAuthority());
            sb.Append(", mimic=").Append(DescribeMimicAuthority());
            // P5-10：Magnificence 的两个分量、降级计数与同步计数（四人共享一个计数器的读数）。
            sb.Append(", mag=").Append(DescribeMagnificence());
            // P5-26：Jammed 的掷点/命中/强制/重放读数（四人 Curse 均值只算一次的缓存命中也在里面）。
            sb.Append(", jam=").Append(DescribeJammed());
            // P5-5：LotJ 的 present/探针/计数（探针把清单那条 A 级争点的实测答案带出来）。
            sb.Append(", lotj=").Append(DescribeLordOfTheJammed());
            // 清单条目：`DescribeShrines()` 此前**零调用点**（四端读不到神龛计数）；`DescribeHeartStorage()`
            // 只在事件点打印过（`EtgMultiplayerHeartStorage.cs:321/448/481`），周期行同样读不到。
            // 两者都是定长计数器（`shrine[...]` + 定长 `shrineLedger` / `heart[...]` + 定长槽位表），
            // 进周期 `[diag]` 行不会产生变长输出。
            sb.Append(", ").Append(DescribeShrines());
            sb.Append(", ").Append(DescribeHeartStorage());
            // P5-19①：地图点选传送的八个只读计数（`maptp=executed/granted/rejected/timeouts/
            // visitedRefused/staleVerdicts/requestsSent/retries`）—— 定长计数器，与上面两条同理
            // 进周期行（四端实跑要能从日志读到"已访问拒绝"与"事务放行"的次数）。
            sb.Append(", ").Append(DescribeMapTeleport());
            // P5-4：本机观测到的属性重算次数 / 其中提前触发上报的次数（离散事件 -> 立即上报）。
            sb.Append(", recalc=").Append(statRecalcObserved).Append('/').Append(statRecalcPushes);
            // P6-1：副本动画器查找次数（改前≈每帧×副本数）与 `Reinitialize()` 次数（改前同上）。
            sb.Append(", replicas=anim").Append(replicaAnimatorLookups).Append(":reinit").Append(replicaReinitializes)
                .Append(":animOn").Append(replicaAnimatorEnabled).Append(":nudge").Append(replicaFrameNudges)
                .Append(":resync").Append(replicaBodyResyncs).Append(":fauOff").Append(replicaForceUpdateCleared);
            sb.Append(", send=try" + sendAttempts + ":err" + sendErrors
                + ":notConn" + sendNotConnected + ":wouldBlk" + sendWouldBlock + ":notAttempted" + sendNotAttempted
                + ":badPkt" + sendInvalidPackets + ":drop" + sendDropped
                + ":unknown" + sendUnknownOpcodes + ":bcast" + broadcastPeerSends + "/skip" + broadcastPeerSkips
                // P3 §8.4：`untolDrop` = 本地丢掉的**不可丢**数据报（SDK 不补发），`untolEsc` = 由此
                // 触发的断开/重同步次数，`bulkPaused` = 因目标连接背压而暂停的新 Bulk 数（不是丢弃）。
                + ":untolDrop" + untoleratedDrops + "/esc" + untoleratedDropEscalations
                + ":bulkPaused" + sendBulkPaused
                // P4 §10.5：`ckptPass` = 检查点整趟交出去的次数，`ckptPassSup` = 被"SDK 会自己重传"
                // 规则抑制掉的重复整趟数（不是丢弃：数据仍在同一传输实体里）。
                + ":ckptPass" + checkpointSenderPasses + "/sup" + checkpointSenderPassSuppressed);
            // 第 24 轮（规格 B②，纯读数，一行可 grep）：`seat`=主机侧已释放的座位数（显式离开），
            // `blk`=本端离开后 `SendTo` 挡下的发送次数（证明"一切上行静默"），
            // `ign`=本端离开后丢掉的入站包数（证明不再被会话内消息驱动/拉回）。
            sb.Append(", leave=seat" + peerSeatsReleased + ":blk" + nativeLeaveSendsBlocked
                + ":ign" + nativeLeaveIgnoredPackets);
            sb.Append(", scene=" + (gm != null ? (gm.IsLoadingLevel ? "loading" : "ready") : "menu"));
            sb.Append(", local=" + (gm != null && gm.PrimaryPlayer != null
                ? "(" + lastLocalPos.x.ToString("F1") + "," + lastLocalPos.y.ToString("F1") + ")"
                  + " off=" + (gm.PrimaryPlayer.specRigidbody != null
                      ? (gm.PrimaryPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox)
                          - (Vector2)gm.PrimaryPlayer.transform.position).ToString("F2")
                      : "-")
                : "absent"));
            sb.Append(", tp=phys" + (udpTransport == null ? 0 : udpTransport.PhysicalReceives)
                + ":defer" + (udpTransport == null ? 0 : udpTransport.DeferredDrains)
                + ":refused" + (udpTransport == null ? 0 : udpTransport.ReceivesRefusedClosed)
                // 第 16 轮：`WSAECONNRESET` 那条静默分支（会连队列里的数据报一起丢）现在有读数。
                + ":rset" + (udpTransport == null ? 0 : udpTransport.ReceivesConnectionReset)
                + ":sent" + (udpTransport == null ? 0 : udpTransport.SendsSent)
                + ":sfail" + (udpTransport == null ? 0 : udpTransport.SendsFailed)
                + ":notup" + packetsOutDroppedNoTransport);
            sb.Append(", rx=" + packetsIn + "(" + positionPacketsIn + " pos), tx=" + packetsOut);
            // V-1②：逐连接的"对端自报发送数 − 本端解出数"（钳 0）。这是内核/网络/解析前丢弃的
            // 唯一用户态口径：Windows 读不到 `SO_RCVBUF` 溢出计数，只能让对端自报。
            sb.Append(", lost=").Append(DescribeDatagramLoss());
            // V-1②：缺计数尾（旧格式 24..27 字节心跳）的**接收次数**。与 `lost=` 必须并排读：
            // `lost=0` 且有 `hbNoCount>0` 说明对端根本没在报数（旧端/旧格式），不是"零丢包"。
            sb.Append(", hbNoCount=").Append(heartbeatCountAbsent);
            LogBoth(sb.ToString());
        }

        // 第 16 轮（会话丢失定性，纯读数，不改行为）：一条连接的收发台账。环形缓冲，稳态零分配。
        private static void NotePeerTrace(Peer peer, byte type, byte channel, bool tx)
        {
            if (peer == null) return;
            int slot = peer.traceWrites % LinkTraceSize;
            peer.trace[slot].at = Time.unscaledTime;
            peer.trace[slot].type = type;
            peer.trace[slot].channel = channel;
            peer.trace[slot].tx = tx;
            peer.traceWrites++;
        }

        private static string ChannelLabel(byte channel)
        {
            switch ((ChannelId)channel)
            {
                case ChannelId.Control: return "control";
                case ChannelId.State: return "state";
                case ChannelId.Event: return "event";
                case ChannelId.Bulk: return "bulk";
            }
            return "?";
        }

        // 一条连接的最近收发记录，按时间顺序（`rx0x02/control@-1234ms`；负号 = 已经过去多久）。
        private void AppendPeerTrace(StringBuilder sb, Peer peer)
        {
            if (peer == null || peer.traceWrites == 0) { sb.Append("-"); return; }
            int count = peer.traceWrites < LinkTraceSize ? peer.traceWrites : LinkTraceSize;
            int first = peer.traceWrites - count;
            float now = Time.unscaledTime;
            for (int i = 0; i < count; i++)
            {
                LinkTraceEntry entry = peer.trace[(first + i) % LinkTraceSize];
                if (i > 0) sb.Append(',');
                sb.Append(entry.tx ? "tx" : "rx").Append("0x").Append(entry.type.ToString("X2"))
                    .Append('/').Append(ChannelLabel(entry.channel))
                    .Append('@').Append(((entry.at - now) * 1000f).ToString("0")).Append("ms");
            }
        }

        // 一个连接的存活读数（两条边都要看得见）：
        // rxMs = 距最后一次**解出**它的数据报多少 ms（= `lastRx` 倒计时换算），
        // txMs = 距最后一次**成功发给它**多少 ms，
        // sent = 本端累计发给它的数据报数，dec = 本端累计从它解出的数据报数，
        // self = 它自己心跳里自报的累计发送数（V-1②；没有基线时打 `-`）。
        // "我们一直在发、它一条都没到"（sent 涨、dec 平）与"我们根本没在发"（txMs 一直涨）
        // 在这几个读数上是两种完全不同的形状。
        private void AppendPeerLink(StringBuilder sb, PeerHandle handle, Peer peer, float now)
        {
            sb.Append("peer=").Append(handle);
            sb.Append(" slot=").Append(peer.assignedSlot);
            sb.Append(" rxMs=").Append((peer.lastRx * 1000f).ToString("0"));
            // 用户需求（2026-09-21）：这条连接测到的 RTT（心跳 ping/pong），`-1` = 还没测到。
            sb.Append(" rtt=").Append(peer.rttMs < 0f ? "-" : peer.rttMs.ToString("0"));
            sb.Append(" txMs=").Append(peer.lastTxAt < 0f ? "never"
                : ((now - peer.lastTxAt) * 1000f).ToString("0"));
            sb.Append(" sent=").Append(peer.datagramsSentTo);
            sb.Append(" dec=").Append(peer.peerDatagramsDecoded);
            sb.Append(" self=").Append(peer.hasDatagramBaseline ? peer.peerDatagramsSent.ToString() : "-");
        }

        private readonly StringBuilder peerLinkText = new StringBuilder(256);
        private string DescribePeerLinks()
        {
            if (peers.Count == 0) return "-";
            peerLinkText.Length = 0;
            float now = Time.unscaledTime;
            bool first = true;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
            {
                if (!first) peerLinkText.Append(" | ");
                first = false;
                AppendPeerLink(peerLinkText, kv.Key, kv.Value, now);
            }
            return first ? "-" : peerLinkText.ToString();
        }

        // 第 16 轮：`Connection expired` 那一刻把现场固定下来（**只读**，不改控制流）。
        // 一条日志要答完三个问题：最后一条来自它的消息是什么/什么时候/哪条通道；本端最后一次发给它
        // 是什么时候；这段静默里本端 socket 的真实形状（还在不在收、有没有被拒/reset、内核里还剩多少
        // 字节、有没有源不匹配的包被丢）。第 15 轮 altboss 的线索正是在这一点上断掉的。
        private void DumpLinkLedger(Peer expiring, string reason)
        {
            float now = Time.unscaledTime;
            StringBuilder sb = new StringBuilder(640);
            sb.Append("LINK-EXPIRED reason=").Append(reason)
                .Append(" tag=").Append(tag.Length > 0 ? tag : "-")
                .Append(" link=").Append(link)
                .Append(" nowMs=").Append((now * 1000f).ToString("0"))
                .Append(" frame=").Append(Time.frameCount)
                .Append(" dtMs=").Append((Time.unscaledDeltaTime * 1000f).ToString("0.0"))
                .Append(" sinceLastRxMs=").Append((sinceLastRx * 1000f).ToString("0"));
            if (expiring != null)
            {
                sb.Append(' ');
                AppendPeerLink(sb, expiring.handle, expiring, now);
            }
            LogBoth(sb.ToString());
            sb.Length = 0;
            sb.Append("LINK-EXPIRED   local phys=").Append(udpTransport == null ? 0 : udpTransport.PhysicalReceives)
                .Append(" refused=").Append(udpTransport == null ? 0 : udpTransport.ReceivesRefusedClosed)
                .Append(" rset=").Append(udpTransport == null ? 0 : udpTransport.ReceivesConnectionReset)
                .Append(" deferred=").Append(udpTransport == null ? 0 : udpTransport.DeferredDrains)
                .Append(" sendTry=").Append(sendAttempts).Append(" sendErr=").Append(sendErrors)
                .Append(" sendNotConn=").Append(sendNotConnected).Append(" sendWouldBlk=").Append(sendWouldBlock)
                .Append(" sendNotAttempted=").Append(sendNotAttempted)
                .Append(" sendBadPkt=").Append(sendInvalidPackets).Append(" sendDrop=").Append(sendDropped)
                .Append(" sendUnknown=").Append(sendUnknownOpcodes)
                // P3 §8.4：`sendBulkPaused` = 因目标连接被 SDK 回压而暂停的新 Bulk（返回 WouldBlock，
                // 不是丢弃）；`untolDrop` = 本地丢掉的**不可丢**数据报，`untolEsc` = 由此升级的次数。
                .Append(" sendBulkPaused=").Append(sendBulkPaused)
                .Append(" untolDrop=").Append(untoleratedDrops).Append(" untolEsc=").Append(untoleratedDropEscalations)
                // P4 §10.5：检查点整趟数与被抑制的重复整趟数（Sockets + 连接健康时由 SDK 负责重传）。
                .Append(" ckptPass=").Append(checkpointSenderPasses)
                .Append(" ckptPassSuppressed=").Append(checkpointSenderPassSuppressed)
                .Append(" recvFatal=").Append(receiveFatal).Append(" recvRejected=").Append(receiveRejected)
                // §8.3：批量读的物理收包与 staging 残留分开报，二者相加才是"读进本进程"的总量。
                .Append(" recvPhys=").Append(receivePhys).Append(" recvStaged=").Append(receiveStaged)
                .Append(" recvStagedFrames=").Append(receiveStagedFrames)
                .Append(" broadcastSkip=").Append(broadcastPeerSkips)
                .Append(" notransport=").Append(packetsOutDroppedNoTransport)
                // R14：`PendingBytes` 已退出控制流契约，这里只报 UDP 的"内核还剩多少字节"。
                .Append(" pending=").Append(UsesUdpTransport && udpTransport != null
                    ? udpTransport.PendingBytes : 0)
                .Append(" srcMismatch=").Append(srcMismatch)
                // 第 16 轮：这一窗的积压/丢包形状。"先来一大波、然后彻底失聪"与"一直零丢失、
                // 到某一刻戛然而止"是两种不同的机理，这两个计数就是它们的分界线。
                .Append(" pumpOverflow=").Append(pumpOverflow)
                .Append(" pumpHardStop=").Append(pumpHardStop)
                .Append(" kernelPeak=").Append(profileQueueDepthMax)
                .Append(" deferredPeak=").Append(pumpLeftoverPeak)
                .Append(" peers=").Append(peers.Count);
            LogBoth(sb.ToString());
            sb.Length = 0;
            sb.Append("LINK-EXPIRED   trace ");
            AppendPeerTrace(sb, expiring);
            LogBoth(sb.ToString());
            LogBoth("LINK-EXPIRED   ledger " + DescribePeerLinks());
            FlushFileLog();
        }

        private bool applicationQuitting;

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
