# Enter the Gungeon Boss 详细资料库

> 整理日期：2026-09-23
> 数据重点来自用户指定的官方 Enter the Gungeon Wiki：Bosses 入口及各 Boss 独立详情页。下文以 **Enter the Gungeon 本体** 为主，并将秘密 Boss、Past Boss、Advanced Dragun 等作为独立条目/阶段记录。

## 0. 楼层 / 区域总览

| 游戏层级 | 官方区域名 | Boss | 说明 |
|---|---|---|---|
| 第1层 | Keep of the Lead Lord | Bullet King / Gatling Gull / Trigger Twins | 普通 Boss 池 |
| 第2层 | Gungeon Proper | Ammoconda / Beholster / The Gorgun | 普通 Boss 池 |
| 第3层 | Black Powder Mine | Cannonbalrog / Mine Flayer / Treadnaught | 普通 Boss 池 |
| 第4层 | Hollow | High Priest / Kill Pillars / Wallmonger | 普通 Boss 池 |
| 第5层 | Forge | High Dragun | 该层唯一普通 Boss |
| 第6层 | Bullet Hell | Lich | 该层唯一 Boss |
| 秘密层 | Oubliette | Blobulord | Oubliette 唯一 Boss |
| 秘密层 | Abbey of the True Gun | Old King | 秘密 Boss |
| 秘密层 | Resourceful Rat's Lair | Resourceful Rat | Oubliette 下方迷宫终点 |
| 秘密层 | R&G Dept. | Agunim | Hollow 后进入的秘密层 |
| 秘密/替换 Boss | 第2/3/4层 Boss 房 | Door Lord | 随机替换对应普通 Boss |
| 秘密 Boss | Black Powder Mine | Blockner | 满足条件后出现 |
| Past | Nightclub 'Confession' | Black Stache | Convict's Past |
| Past | Blacksword Manor | Dr. Wolf's Monster | Hunter's Past |
| Past | Primerdyne R&D | Interdimensional Horror | Marine's Past |
| Past | Hegemony Space / Derelict Hulk | HS Absolution | Pilot's Past |
| Past | Emperor's Arena | The Last Human | Robot's Past |
| Past | Gungeon Proper（过去） | Agunim / Cannon | Bullet's Past，连续两场 |

## 1. 全局 Boss 规则

- 普通 Boss 出现在每个主线楼层的末端；击败后允许进入下一主线楼层。
- 普通 Boss 击败后会掉落武器或物品、Hegemony Credits，以及若干拾取物。
- 如果主线 Boss 无伤击败，可获得对应楼层的 Master Round；无伤也会使 Hegemony Credits 翻倍。
- Boss 存在 DPS Cap，用于限制短时间爆发伤害；官方 Wiki 记录多人合作时 DPS Cap 会提高 70%。
- Boss Rush 不使用普通 Boss DPS Cap。
- 本资料库中的 HP 以官方 Wiki 的基础/页面值记录，实际房间 HP 会受到楼层倍率、模式及特殊机制影响。

## 2. 视觉 / 联机同步分类

| 分类 | 典型 Boss | 关键同步对象 |
|---|---|---|
| 单体 Boss | Bullet King / Cannonbalrog | 本体位置、Sprite、Shadow、Light、动画 |
| 双/多实体 | Trigger Twins / Kill Pillars | 每个实体独立状态 + 群体状态 |
| 多部件 | Ammoconda / Beholster / Treadnaught | 身体节、炮塔、枪械、辅助部件 |
| 召唤物 | Beholster / Treadnaught / Last Human | 召唤数量、位置、Active、死亡状态 |
| 全局场景 | High Priest / Wallmonger / High Dragun | 亮度、火焰、场地破坏、Camera |
| 多阶段 | High Dragun / Lich / Resourceful Rat | 阶段切换、场景、Actor/Camera 状态 |
| Past | Black Stache / HS Absolution 等 | NPC、特殊场景、Boss 流程 |

## Bullet King

**类型：** 主线 Boss
**位置：** 第1层；Keep of the Lead Lord（城堡/Leadfort）Boss 房
**Wiki 基础生命值：** 950

### 核心概述
坐在 Lead Throne 上的子弹国王，战斗中通常骑王座缓慢靠近玩家，并通过连续组合弹幕制造压力。

### 攻击与行为
- 旋转射击：连续交替释放多波子弹，最后形成一个更紧密的径向子弹圈；攻击结束后会短暂眩晕。
- 向上发射大型子弹；大型子弹会裂成 8 枚，再继续裂成更多子弹。
- 向外发射螺旋/加速子弹环，子弹会轻微弯曲。
- 快速向玩家发射两组三发子弹。
- 向四周发射径向线状子弹。
- 投掷酒杯，在落点形成会快速点燃的酒液区域，留下持续火焰危险。

### 特殊机制 / 阶段
- 伴随 Chancellor。Chancellor 受伤后会冲向玩家；若不击杀他，后续楼层 Boss 也可能继续携带 Chancellor。
- Chancellor 也可能成为 Jammed。
- Bullet King 对 goop 免疫且不能被点燃。
- 死亡时王座可能留在场地并挡住掉落物，可被射击摧毁。

### 视觉表现重点
王座是实体结构；Chancellor 是独立随从；酒液火焰属于独立场景危险；多种径向/环形弹幕同时存在。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
需要重点验证 Boss 本体、王座、Chancellor、火焰 goop、Boss Intro/Shadow，以及本体与王座的绘制层序。

## Gatling Gull

**类型：** 主线 Boss
**位置：** 第1层；Keep of the Lead Lord Boss 房
**Wiki 基础生命值：** 700

### 核心概述
使用 Gatling Gun 的巨型鸟 Boss，会持续追逐玩家并依赖大范围散射、跳跃和导弹攻击。

### 攻击与行为
- 朝玩家所在八方向之一快速进行随机散射。
- 朝玩家方向进行更宽的固定左右扫射式散射。
- 蓄力发射大型子弹，命中后裂成大量小子弹。
- 蓄力后发射两轮宽散射。
- 跳出屏幕后落到玩家附近。
- 跳出屏幕后随机落点并进入导弹阶段，地面先出现红色十字瞄准标记。
- 玩家过近时使用枪械进行近战挥击。

### 特殊机制 / 阶段
- 共有 5 种 Boss 房布局：角柱、大量小柱、大竖坑、吊灯与桌子、灌木与爆炸桶等。
- 所有 Gatling Gull Boss 房中央都有巢。
- 受到足够伤害后会获得速度提升。
- 首次运行时固定为第1层 Boss，并使用特定的吊灯+桌子房。
- 如果是 Jammed，死亡时不执行普通的鸟群死亡表现。

### 视觉表现重点
这是原版第一个制作完成 Boss Intro 的 Boss；入场演出时间和表现层较复杂。不同 Boss 房布局会改变场景遮挡。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
重点检查 Intro、巢、阴影、导弹地面红色十字、不同场景遮挡，以及 Boss 本体跳屏前后的状态同步。

## Trigger Twins（Smiley / Shades）

**类型：** 主线 Boss；双实体
**位置：** 第1层；Keep of the Lead Lord Boss 房
**Wiki 基础生命值：** 400 + 400

### 核心概述
Smiley 与 Shades 两具独立 Boss 身体共同作战，各自拥有生命值与独立攻击，任意一方死亡都会改变另一方的战斗状态。

### 攻击与行为
- 共同攻击：冲锋；受到伤害会打断冲锋。
- 共同攻击：快速连续发射 6 发子弹。
- 共同攻击：原地跳跃并向四周发射子弹。
- 共同攻击：吹口哨/打响指，召唤 2 只 Bullet Kin。
- Smiley 专属：快速连续向玩家喷射子弹流。
- Shades 专属：向玩家发射三连发。
- 一名 Twin 死亡后，剩余 Twin 进入 Rage；保留专属攻击，并增加两波全向弹幕和三组散射。

### 特殊机制 / 阶段
- 如果最后存活的 Twin 在另一方死亡时低于 50% HP，会自动恢复到 50%。
- 理论上同时击杀两人可以跳过 Rage 阶段。
- 高 Curse 时两人的 Jammed 状态可以独立。
- 两人都是独立实体，不能把整个 Boss 只当成单一 Actor。

### 视觉表现重点
两个独立身体、独立血条、独立 Jam 状态，以及死亡后的外观变化；召唤出的 Bullet Kin 也属于额外实体。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
四端应分别核对 Smiley/Shades 两个 Actor 的位置、Sprite、Shadow、颜色、死亡状态、Rage 转换和召唤物。

## Ammoconda

**类型：** 主线 Boss；分节结构
**位置：** 第2层；Gungeon Proper Boss 房
**Wiki 基础生命值：** 899.6（基础；会因吞噬炮台恢复并可继续增长）

### 核心概述
由多个可独立攻击的蛇身节组成，会持续绕场运动，并通过吞食房间内炮台成长、回血和增加身体长度。

### 攻击与行为
- 各节向外发射子弹。
- 各节向四周进行爆发式散射。
- 发射波浪状弹幕线。
- 沿四个基本方向发射可进行 90° 转向的弹幕线。
- 短暂停止移动后，每个身体节同时发射一枚波浪状子弹。

### 特殊机制 / 阶段
- 身体节受到足够伤害后会失去攻击能力。
- 场地会周期性生成小型炮台；炮台会发射三角形子弹并可被玩家摧毁。
- Ammoconda 吃掉炮台后恢复生命并短暂提高移动速度，同时在头部后方增加新的身体节。
- 炮台即使没有被摧毁，受到伤害也会减少 Boss 从吞噬中得到的恢复量。
- 存在极低概率生成金色身体节。

### 视觉表现重点
Ammoconda 不是单一简单 Sprite：身体由多个节组成，每节可能独立开火；炮台是独立实体；成长过程中实体数量和形态都会变化。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
非常适合作为多部件 Boss 压力测试：逐节位置/当前动画/可攻击状态、炮台生成、炮台死亡、吞噬、Boss 长度变化和 HP 恢复都要同步。

## Beholster

**类型：** 主线 Boss；多武器/召唤物
**位置：** 第2层；Gungeon Proper Boss 房
**Wiki 基础生命值：** 1072.5

### 核心概述
巨眼 Boss，同时使用六把不同枪械进行组合攻击，并可以从眼睛生成 Beadie。

### 攻击与行为
- Machine Pistol：向玩家发射眼球形子弹，先两组 7 发散射，再两圈各 18 发。
- Void Marshal：向玩家发射 3 条高速小激光；有时由 M1911 的 3 发慢速子弹替代。
- Com4nd0：发射 2 枚高速追踪导弹；Jammed 时为 4 枚。
- Eye of the Beholster：蓄力后发射连续眼部激光并旋转追踪玩家。
- Eye of the Beholster：向地面射出蓝色子弹并生长出 Beadie。
- Boss 经过若干次攻击后会略微向玩家移动。

### 特殊机制 / 阶段
- 激光会伤害场上的其他敌人，经常会误伤 Boss 自己的 Beadies。
- 导弹可被连续射击摧毁，也会在一定时间后自行消失。
- 存在 Glitched Beholsters：一次面对两个 Beholster；行为基本相同，只是数量和视觉状态不同。
- 击败 Beholster 后，当前楼层所有 Beadies 会失去枪并进入哭泣状态；之后生成的 Beadie 也受对应状态影响。

### 视觉表现重点
六把独立可见枪械、眼部激光、Beadie 召唤以及导弹，属于明显的复合视觉实体。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
必须把 Boss 本体与 6 枪、导弹、激光、Beadie 分开检查；尤其注意多个独立子 Sprite/Component 的客户端复制。

## The Gorgun

**类型：** 主线 Boss
**位置：** 第2层；Gungeon Proper Boss 房
**Wiki 基础生命值：** 975

### 核心概述
Gunwitch / Meduzi，以石化、潜水冲撞和毒液轨迹为核心机制。

### 攻击与行为
- 释放半透明波浪；玩家正面朝向她并被该波击中时会被石化，并暂时无法开火。
- 潜入水中后向玩家冲刺，移动路径留下毒液。
- 其它弹幕/叫声攻击会与石化机制组合使用。

### 特殊机制 / 阶段
- 石化是特殊状态，不只是普通伤害。
- 潜水期间 Boss 的 Sprite/碰撞/可见状态会发生变化。
- 毒液轨迹是独立场景效果。

### 视觉表现重点
需要特别关注石化波的透明度、Boss 潜水/出水动画、毒液轨迹以及相关光照/阴影。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
石化状态、潜水状态和毒液落点都应作为独立视觉/状态项测试。

## Cannonbalrog

**类型：** 主线 Boss
**位置：** 第3层；Black Powder Mine Boss 房
**Wiki 基础生命值：** 1520

### 核心概述
巨型骷髅 Boss，以滚动、房间变暗、随机传送和多组旋转弹幕为核心。

### 攻击与行为
- 在房间中滚动；撞墙时释放大型环形子弹。
- 使房间变暗并随机传送，然后发射五发一组、会反弹一次的弹幕线。
- 从两只眼睛分别发射独立旋转弹幕流，两边轨迹会重叠。
- 快速向玩家随机射击。
- 绕圈跳跃并持续释放环形弹幕。

### 特殊机制 / 阶段
- 传送阶段并非完全不可受击：部分攻击或特殊武器仍能命中其消失位置。
- 滚动期间可能出现路径卡住等特殊场景行为。
- 冻结后滚动会留下冰痕。

### 视觉表现重点
房间整体变暗属于全局环境表现；Boss 本体具有双眼独立弹幕源；滚动姿态和传送属于明显状态转换。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
重点验证全局亮度、Boss 传送/隐现、双眼弹幕源和滚动路径。

## Mine Flayer

**类型：** 主线 Boss；多实体/谜题式阶段
**位置：** 第3层；Black Powder Mine Boss 房
**Wiki 基础生命值：** 1760

### 核心概述
Killithid Boss，主要停留在房间中央，通过环形弹幕、旋转弹幕、地雷和“铃铛藏身”阶段制造多层视觉对象。

### 攻击与行为
- 释放向外扩张并向两侧漂移的大型环形子弹。
- 释放两股持续旋转的全向弹幕流。
- 旋转投掷 Claymore 地雷；地雷可能追踪玩家或绕房间中央运动并在接触时爆炸。
- 从各方向释放反弹子弹。
- 消失并留下大量铃铛；玩家击中正确铃铛后 Boss 重新出现，错误铃铛会爆成一圈子弹。

### 特殊机制 / 阶段
- Claymore 地雷本身是独立实体，并具有自己的生命周期。
- 铃铛是独立实体；正确/错误铃铛有不同结果。
- 高 Curse 下地雷或铃铛可能 Jammed。
- Wiki 特别说明 Boss 自身对脚下 goop 的作用使其基本不受普通火/毒 goop 影响，但直接状态仍可能作用于它。

### 视觉表现重点
地雷、铃铛、Boss 消失/重新出现、房间中央的表现和多组旋转弹幕都属于高风险同步内容。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
建议按 Boss、每个铃铛、每颗地雷分别记录生成、位置、Sprite、Active、死亡/爆炸状态。

## Treadnaught

**类型：** 主线 Boss；多炮塔/召唤物
**位置：** 第3层；Black Powder Mine Boss 房
**Wiki 基础生命值：** 1520

### 核心概述
大型坦克 Boss，沿水平/垂直方向行驶，四角炮塔独立工作，并通过坦克炮、火箭、脉冲炸弹和 Tanker 产生复杂复合攻击。

### 攻击与行为
- 四角炮塔独立向玩家方向发射 6 发子弹，与主坦克行为无关。
- 主炮发射巨型 Bullet Kin 形炮弹；撞墙/障碍后生成 Tanker。
- 发射高速爆炸炮弹，爆炸会逐渐摧毁 Boss 房特殊柱子。
- 发射会分裂成散射的炮弹。
- 发射高速追踪火箭；结束/撞障碍后形成环形弹幕。
- 发射会粘在墙/障碍上的 Pulse Bomb；持续喷射三组旋转散射，最终爆成大环形弹幕。
- Tank Man 从顶部舱盖露出并持续机枪扫射。
- 突然向玩家冲锋，直到撞玩家或墙。

### 特殊机制 / 阶段
- Boss 本体与四个角炮塔属于独立火力源。
- Tanker 是独立召唤物，并且可能不断累积。
- Boss 房特殊柱子会被自己的攻击逐渐破坏，改变遮挡结构。
- Wiki 明确说明其移动严格遵循基本方向。

### 视觉表现重点
这是非常典型的“主体 + 多炮塔 + 召唤物 + 可破坏场景”Boss。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
建议作为你当前联机 Mod 的最高优先级多部件回归对象之一：四炮塔、Tanker、Pulse Bomb、火箭、可破坏柱子、Boss 路径和镜头都要分别检查。

## High Priest

**类型：** 主线 Boss
**位置：** 第4层；Hollow Boss 房
**Wiki 基础生命值：** 1757.5

### 核心概述
True Gun 教团的高阶牧师，会漂浮/冲刺并利用全场变暗、墙壁波浪弹、环形弹幕和隐身状态制造高密度弹幕。

### 攻击与行为
- 围绕自身生成大型子弹环并发射追踪头骨；头骨被击毁后各自裂成 6 发子弹，结束后外圈大型子弹向外发射。
- 使整个房间变暗并从视野中淡出；随机位置不断生成沿波浪轨迹运动的子弹。
- 双臂展开并释放旋转弹幕流。
- 双臂展开并向四周随机喷射子弹。
- 发射宽幅三角形散射。
- 发射一枚高速追踪子弹。

### 特殊机制 / 阶段
- 淡出期间对大多数普通伤害免疫，但某些持续状态或特殊攻击仍可以继续造成伤害。
- Wiki 说明其 Boss 房入口总是从下方进入。
- Challenge Mode 还会有额外 Candle Man 等表现。

### 视觉表现重点
全局房间变暗、Boss 淡出、墙壁生成弹幕、头骨裂变等均明显依赖视觉状态。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
重点检查全屏亮度、Boss 可见/不可见状态、头骨生命周期、墙壁生成弹幕和描边/光照。

## Kill Pillars

**类型：** 主线 Boss；四实体群体
**位置：** 第4层；Hollow Boss 房
**Wiki 基础生命值：** 555 × 4 = 2220

### 核心概述
由四根独立石柱组成，四个目标各自有生命值，但整体保持群体移动和联动攻击。

### 攻击与行为
- 旋转式大范围弹幕；四柱跳跃并持续生成需要翻滚越过的环形子弹。
- 四柱整体向玩家方向跳跃，每次落地都向四周发射子弹。
- 在房间中央连续快速跳跃，快速填满场地。
- 四柱纵向排成一列并横向跳跃穿过房间，每次落地释放弹幕。

### 特殊机制 / 阶段
- 击败 1 根后，剩余柱子的眼睛开始发光。
- 击败 2 根后，剩余柱子增加第三只眼睛且发光更明显。
- 只剩最后 1 根时，它会变形、回复到满血并进入最终阶段。
- 最终阶段持续跳跃试图压碎玩家，落地释放大型环形弹幕。
- 若最后两根能同时击杀，可以跳过最后阶段。

### 视觉表现重点
四根实体 + 眼睛数量/发光状态随存活数量动态改变，是明显的视觉状态树。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
必须四根分别建立 Actor 级测试，不能只检测一个代表；尤其验证击杀数量变化后的发光/第三眼/最终形态。

## Wallmonger

**类型：** 主线 Boss；特殊场景型 Boss
**位置：** 第4层；Hollow Boss 房；仅适合从左/右进入的长通道式 Boss 房
**Wiki 基础生命值：** 1757.5

### 核心概述
覆盖整个房间宽度的移动墙体 Boss，会持续向下推进，把玩家压向下方。

### 攻击与行为
- 交替发射会逐渐变宽的子弹散射。
- 发射扩张的矩形子弹阵列。
- 发射横跨整个房间宽度、沿上下振荡运动的密集弹幕线。
- 场地中央存在持续火焰危险。

### 特殊机制 / 阶段
- Boss 会持续向下爬行，因此房间位置本身就是机制的一部分。
- 可被 Slow 等效果减慢；减速会改变组成其攻击的子弹间距。
- Challenge Mode 的 Night's Watch 会额外生成两只无敌 Sniper Shell。
- Wiki 明确指出该 Boss 房必须使 Boss 从左或右进入，因为它只能向前移动。

### 视觉表现重点
巨大墙面覆盖整个水平面；Boss 本身、内部嵌入的 Gundead、火焰区域以及特殊狙击手均可能产生遮挡/层序问题。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
重点核对整墙位置、移动速度、房间火焰、特殊 Sniper、Boss 后方安全区域和摄影机范围。

## High Dragun

**类型：** 主线最终 Boss；多阶段
**位置：** 第5层；Forge；High Dragun Foyer → 巨型 Boss 房
**Wiki 基础生命值：** 2767.8（Phase 1）；500（Phase 2）；若触发 Advanced 则第三阶段恢复为 5200

### 核心概述
Forge 唯一主线 Boss，也是普通流程的最终 Boss。具有两个普通阶段，携带 Serpent 时会转为 Advanced Dragun 第三阶段。

### 攻击与行为
- Phase 1：喷吐火焰子弹，可扫射或直接瞄准玩家。
- Phase 1：拔出双枪进行前方散射或前侧/两侧环形射击。
- Phase 1：拔出双 Uzi，从房间边缘向中央形成两股子弹流。
- Phase 1：发射火箭，撞墙后产生大型环形弹幕。
- Phase 1：发射多组反弹子弹。
- Phase 1：发射 5 枚追踪头骨。
- Phase 1：从场地两侧召唤穿过中央的火焰子弹。
- Phase 1：向左右墙面投掷大型刀具；刀具可被摧毁并持续向玩家散射。
- Phase 2：低血量后进入无敌阶段，整个房间充满移动弹幕，玩家必须在圆形安全区之间移动；每轮之间心脏短暂暴露可受伤。
- Advanced Dragun：更密集火焰、双手枪、双榴弹发射器、Uzi 弧形扫射、火球禁射区、地面大眼睛、停止并发射的头骨、火箭、两侧刀具，以及强化的全场安全区弹幕。

### 特殊机制 / 阶段
- High Dragun 的 foyer 是特殊的大型房间，有巨大双开门、雕饰机关和传送点。
- 第二阶段本质上是 Boss + 全场弹幕安全区机制。
- 持有 Serpent 时，进入 Boss 战后 Serpent 会离队并加入 Dragun；第二阶段第一轮后被 Dragun 吞噬并转化为 Advanced Dragun。
- Advanced Dragun 会恢复满血到 5200，并作为独立 Boss 阶段存在。
- 击败普通 High Dragun 后会留下可互动的骷髅与脊柱桥。

### 视觉表现重点
入场走廊会主动拉远镜头；巨大身体、心脏暴露、刀具、Serpent、第三阶段金色变身和全场弹幕都是核心表现。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
这是必须重点测试镜头同步、Boss Intro、心脏阶段、刀具独立实体、Serpent、金色变身和全场弹幕安全区的 Boss。

## Lich

**类型：** 最终 Boss；三阶段/三场景
**位置：** 第6层；Bullet Hell；最终 Boss
**Wiki 基础生命值：** 1995（Phase 1）；2100（Phase 2）；2100（Phase 3）

### 核心概述
Bullet Hell 唯一 Boss，也是 Gunslinger 死后的形态。三阶段分别使用完全不同的身体形态与战斗场景。

### 攻击与行为
- Phase 1：大型径向环 + 随机散弹。
- Phase 1：六股旋转螺旋弹幕，并周期改变旋转方向。
- Phase 1：普通子弹环 + 反弹子弹环。
- Phase 1：四组五发散射。
- Phase 1：高速追踪单发。
- Phase 1：召唤 4 个 Tombstoner。
- Phase 2：单手重击，释放随机弹幕与横向子弹波，并让小子弹横穿场地。
- Phase 2：打开胸腔释放环形弹幕，其中部分子弹会转向玩家。
- Phase 2：打开胸腔释放多条波浪线。
- Phase 2：双手重击，从两侧向中间连续推送子弹。
- Phase 2：玩家若试图飞到 Boss 后方，会触发覆盖峡谷的子弹墙。
- Phase 3：子弹火箭先向侧面移动再转向玩家，路径留下子弹。
- Phase 3：沿房间边缘生成线状弹幕并以不同速度旋转。
- Phase 3：全场线状弹幕中会断开链接追向玩家。
- Phase 3：生成枪形子弹阵并向玩家发射。
- Phase 3：回旋镖式子弹，去程追踪玩家、回程返回 Boss。
- Phase 3：沿中央上下高速移动并向两侧连续射击。
- Phase 3：用子弹填满房间，只留下一个持续旋转的安全锥。
- Phase 3：上下喷射并同时左右发送波浪弹幕。

### 特殊机制 / 阶段
- Phase 1 结束后地面会出现一只手，把玩家拖入第二阶段场景。
- Phase 2 结束后玩家转移到新的第三阶段场景。
- Phase 2 内部名称为 Megalich，Phase 3 内部名称为 Infinilich。
- 第三阶段结束后必须使用 Gun That Can Kill The Past 完成流程。
- Gunslinger's Past 会出现 Double Lich：同时面对两只 Lich，但只需结束第一阶段。

### 视觉表现重点
这是本体状态/场景切换最复杂的 Boss 之一：三种身体形态、手部转场、场景切换、全场摄影机和大量独立弹幕。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
对于四人联机尤其要验证 Phase 切换、转场手、三套 Actor 表现、房间布局/摄影机，以及 Boss 与场景同步。

## Blobulord

**类型：** 秘密 Boss
**位置：** 秘密层；Oubliette；唯一 Boss
**Wiki 基础生命值：** 1333.3

### 核心概述
Blobulonian Army 的四星将军，也是 Oubliette 的唯一 Boss。

### 攻击与行为
- 向外发射环形子弹。
- 向玩家方向释放密集、波浪状子弹流。
- 快速随机射击。
- 生成由 Blobulon 脸部轮廓组成的反弹子弹。
- 分裂成多枚会弹跳的 Blobulon 形子弹；此阶段 Boss 不可选中，随后所有子弹汇聚回炉栅并重新生成 Boss。

### 特殊机制 / 阶段
- 击败后 Blobulord 会缩小并爬向玩家；通常无害，但 Jammed 时仍可造成接触伤害。
- 小型 Blobulord 的 Jam 概率与大型形态独立。
- 即使所有分裂出来的 Blobulon 子弹都被消除，Blobulord 仍会重新生成。
- 不是主线楼层 Boss，因此无 Master Round 奖励。

### 视觉表现重点
分裂、Boss 隐藏、重新聚合以及死亡后缩小体都属于独立状态。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
重点测试 Boss 隐身/不可选中、分裂子弹群和死亡后 Tiny Blobulord 的生命周期。

## Old King

**类型：** 秘密 Boss
**位置：** 秘密层；Abbey of the True Gun；Old King Boss 房/王座区域
**Wiki 基础生命值：** 3333.2

### 核心概述
古老的 Dead King，持续追随玩家，整体攻击风格类似 Bullet King，但复杂度更高。

### 攻击与行为
- 持续旋转并交替射击多波子弹，最后跟随一个高速紧密子弹圈。
- 发射 6 股向外再返回自身的螺旋子弹。
- 向两侧进行 4 组三发散射。
- 向四周发射后再变得混乱的子弹线。
- 向上发射大型裂变子弹。
- 投掷药瓶，在房间中形成 X 形火焰。
- 发射大量追踪头骨，头骨还会继续裂成更多追踪头骨。
- 向外发射 Jammed 子弹环，造成整颗心伤害。
- 生成会追逐玩家的 Jammed 子弹环，同样造成整颗心伤害。

### 特殊机制 / 阶段
- 拥有自己的 Chancellor，受击后也会冲撞玩家。
- Chancellor 被 Casey 特定距离击中时，其身体反弹伤害可能直接杀死 Old King。
- Old King 自身免疫火焰状态并免疫 goop。
- 首次击败解锁 Bloodied Scarf。
- After A Farewell to Arms，击败后会给锁定 Synergy Chest。

### 视觉表现重点
火焰 X、Chancellor、复杂多层环形弹幕，以及王座/墓室环境都是重要视觉对象。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
重点检查 Boss、Chancellor、火焰 X、Jam 状态、房间环境与绘制层序。

## Resourceful Rat

**类型：** 秘密 Boss；三阶段
**位置：** 秘密层；Resourceful Rat's Lair；位于 Oubliette 下方的迷宫终点
**Wiki 基础生命值：** 1480（Phase 1）；3515（Phase 2）；Phase 3 为 Punch-Out 式三回合

### 核心概述
Resourceful Rat 是位于 Oubliette 下方秘密迷宫终点的三阶段 Boss，最后阶段转入独立的 Punch-Out 式近战系统。

### 攻击与行为
- Phase 1：在房间散布固定捕鼠夹。
- Phase 1：顺时针向外快速发射两圈奶酪。
- Phase 1：从场地外围生成多波奶酪切片向中心移动，再向外爆发。
- Phase 1：向玩家发射多轮间隙很窄的高速苦无。
- Phase 1：生成贯穿房间的子弹鞭并旋转。
- Phase 1：房间角落会间歇流出毒液。
- Phase 2：驾驶静止的机械 RAT；肩部武器可分别被摧毁，并对应改变攻击池。
- Phase 2：多种激光、火焰轨迹、老鼠形子弹、环形弹幕、跳跃散射、追踪火箭、瞄准器攻击、脚扫等。
- Phase 3：转为 Punch-Out 式格斗，拥有三轮逐渐增加生命值的战斗。

### 特殊机制 / 阶段
- Phase 1 结束后场地中央出现洞，进入第二阶段。
- Phase 2 的两个肩部武器是独立可破坏部件。
- Phase 3 与普通 Gungeon 弹幕战斗完全不同，包含格挡、闪避、超级攻击和星星机制。
- 合作模式下，Phase 3 只有主角色直接与 Rat 对战，队友以附加状态形式存在。
- 完整击败三阶段后，Rat 在剩余本局不再偷取物品。

### 视觉表现重点
这是典型的“多阶段 + 多部件 + 独立玩法模式 + 大量状态转换”的 Boss。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
建议作为协议级压力测试：第一阶段陷阱，第二阶段机甲本体/两肩炮，第三阶段完全不同的动画状态机都应分别验证。

## Blockner

**类型：** 秘密 Boss / 后续 Miniboss
**位置：** 首次：Black Powder Mine（第3层）秘密 Boss 房；随后 Ghost 可在其他楼层以小 Boss 形式出现
**Wiki 基础生命值：** 1200（活体 Boss）；Blockner's Ghost 为后续小 Boss

### 核心概述
Ser Manuel 的旧搭档，第一次在 Black Powder Mine 作为真正 Boss 出现，击败后会以鬼魂小 Boss 继续游荡。

### 攻击与行为
- 缓慢向玩家走并快速连续射击。
- 释放类似 Gun Nut 的宽散射，并附带四枚较小的箭状子弹。
- 发射盾牌形全向弹幕，同时向玩家发射旋转十字子弹。

### 特殊机制 / 阶段
- 首次 Boss 战会同时生成两只 Gun Nut。
- 击败后 Ghost 会作为 Miniboss 再次出现，不再携带两只 Gun Nut。
- Ghost 新增五个盾牌形子弹：四个飞向房间角落，一个留在 Boss 身边后消失。
- Living Blockner 被视为真正 Boss，可提供 Master Round 条件。
- Ghost 房间的特殊形状可以在地图中被识别。

### 视觉表现重点
活体与鬼魂两种不同实体形态；盾牌弹幕本身就是特殊 Sprite 结构。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
重点检查首次 Boss 与后续 Ghost 是否被错误当成同一 Entity，以及两只 Gun Nut 的生成/死亡。

## Door Lord

**类型：** 秘密 Boss
**位置：** 第2/3/4层均可能；随机替换该层普通 Boss
**Wiki 基础生命值：** 1430（第2层）；1760（第3层）；2035（第4层）

### 核心概述
巨型 Mimic 门 Boss，以约 1.3333% 的概率替换 Gungeon Proper、Black Powder Mine 或 Hollow 的普通 Boss。

### 攻击与行为
- 发射大型环形子弹，并向随机方向漂移。
- 发射两圈脉动弹幕，同时叠加多条波浪线。
- 向玩家发射多组三角形散射。
- 向玩家喷吐锥形火焰子弹。
- 停下并用激光追踪玩家；激光会点燃地面，Boss 同时高速旋转或左右来回转动。
- 消失并释放一圈子弹，再从其他地点出现并再释放一圈。

### 特殊机制 / 阶段
- Boss 会在 Boss Intro 期间由普通 Boss 门转化而来。
- 入口处生成的小门本体仍可能存在于战斗期间和战斗后。
- 只有这个秘密 Boss 会出现在 Boss Rush。
- 击败它计入 Mimic 狩猎统计。

### 视觉表现重点
门变身、激光+地面火焰、瞬移与小门实体，使它天然包含多个独立表现元素。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
重点测试入口门、Boss 转换动画、瞬移、激光起点、地面火焰和 Boss 房门本体是否四端一致。

## Agunim（R&G Dept. 版本）

**类型：** 秘密 Boss；特殊场景
**位置：** 秘密层 R&G Dept.；办公室屋顶 Boss 房
**Wiki 基础生命值：** 2520

### 核心概述
Agunim 在现代时间线的 R&G Dept. 中驾驶一架 Mil Mi-24 直升机。Boss 战位于屋顶中央平台，平台四周都是深坑。

### 攻击与行为
- 双翼基础攻击：每侧要么发射 8 发径向环，要么向玩家方向发射 4 发散射。
- Lightning Bolts：向玩家发射不规则跳动的闪电形子弹流。
- 导弹齐射：停在空中后从机翼导弹舱发射 12 枚速度略有随机的导弹。
- Fire Strips：在场地形成火焰轨迹并叠加其它攻击。
- Swoop：直升机进行俯冲/位移攻击。
- 多种攻击可以非常快速地连续或叠加执行。

### 特殊机制 / 阶段
- 开场会先在 Agunim 的“囚室”（实际是清洁工储物间）出现，再传送到屋顶。
- 直升机本体会持续在战斗平台上来回飞行。
- 平台四周都是深坑，掉出中央平台会跌落。
- R&G Dept. 没有普通楼层的电梯出口，击败 Agunim 后需从屋顶跳下。

### 视觉表现重点
这是场景绑定型 Boss：直升机本体、屋顶、火焰轨迹、导弹、掉落区域和特殊 foyer 全部参与演出。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
重点验证直升机位置、俯冲、全局/局部火焰、导弹、屋顶摄影机以及掉坑判定相关视觉状态。

## Black Stache

**类型：** Past Boss
**位置：** The Convict's Past；Nightclub 'Confession' 舞池；Past 起始地点为 Nightclub（12 years prior）
**Wiki 基础生命值：** 1200

### 核心概述
The Convict 的过去 Boss。前置剧情发生在 Confession 办公室，Boss 战正式发生在夜总会舞池。

### 攻击与行为
- 投掷 Molotov，落点形成圆形持续火焰区。
- 向前或向后发射 5 发爆炸手雷。
- 旋转并向四周射击。
- 上下跑动并向侧面持续射击。

### 特殊机制 / 阶段
- 战斗期间会不定期召唤 Hegemony Soldiers 协助。
- Hegemony Soldiers 会向玩家走来并同时发射 3 发大型子弹。
- 击败后出现 GO TO CAR，并在夜总会外生成 Hovercar，进入结算逃离流程。
- Wiki 还记录了多个与办公室/舞池切换有关的特殊 bug 与视觉情况。

### 视觉表现重点
人群、办公室→舞池场景转换、Molotov 火焰和召唤的 Hegemony Soldiers 都是独立表现。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
Past 模式下需要确认主 Boss、士兵、火焰、人群和场景转换是否仍进入联机同步路径。

## Dr. Wolf's Monster

**类型：** Past Boss；Boss + 支援 NPC
**位置：** The Hunter's Past；Blacksword Manor（1,147 years prior）；最终实验区
**Wiki 基础生命值：** 1250

### 核心概述
The Hunter 的 Past Boss。Dr. Wolfenclaw 会在旁边持续尝试强化他的 Monster。

### 攻击与行为
- 向玩家随机喷射子弹。
- 形成子弹剑并围绕自身挥舞。
- 从屏幕上方生成闪电状子弹阵。
- 生成类似 German Parteiadler 的子弹阵，随后向四周展开。

### 特殊机制 / 阶段
- Dr. Wolfenclaw 会像 Gunsinger 一样站定进行强化，受到攻击或被接近时会中断并逃跑。
- Dr. Wolfenclaw 的护盾在强化期间会暂时消失，因此可以被攻击。
- Doctor 受到固定次数的伤害后死亡，且即使 Monster 尚未死亡也可以先击杀 Doctor。
- Monster 的核心会在受伤、部分攻击和死亡时变红。

### 视觉表现重点
Boss 本体 + 可移动支援 NPC + 核心变色是联机表现的核心。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
必须单独同步 Dr. Wolfenclaw 的位置、护盾、Buff 状态和逃跑状态，不能只同步 Monster。

## Interdimensional Horror

**类型：** Past Boss；Boss + NPC + Minions
**位置：** The Marine's Past；Primerdyne R&D / Science Lab（7 years prior）
**Wiki 基础生命值：** 1150

### 核心概述
Marine 的 Past Boss；由 Primerdyne 实验事故产生的异维恐怖，主要固定在场地中并通过传送和召唤控制空间。

### 攻击与行为
- 向四周大量释放子弹，随后再释放必须翻滚越过的高速子弹环。
- 向玩家发射多条扭动的子弹线。
- 多次传送后召唤大量敌人；这些敌人缓慢移动并周期性预测玩家位置射击。
- 地面部分区域会暂时变成高伤害毒区域。

### 特殊机制 / 阶段
- Boss 大部分时间固定在场地中，但会进行传送。
- 场景四角有 4 名 Marine NPC，躲在掩体后攻击 Boss 和召唤出的敌人。
- 这是少数同时存在 Boss + 多个友方 NPC + 召唤敌人的 Past Boss 战。

### 视觉表现重点
传送、毒区域、4 名 Marine NPC 与大量召唤敌人是最重要的视觉实体。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
如果联机支持 Past，需要特别检查友方 NPC 与召唤物的权威归属以及毒区同步。

## HS Absolution

**类型：** Past Boss；大型舰船
**位置：** The Pilot's Past；Hegemony Space / Derelict Hulk（11 years prior）
**Wiki 基础生命值：** 5200

### 核心概述
Pilot 的 Past Boss，大型 Hegemony 战舰。大部分时间固定在画面中，通过侧翼舰艇、激光、环形弹幕与追踪导弹构成战斗。

### 攻击与行为
- 召唤 22 艘小型舰船；这些舰船会向玩家射击，也可以被摧毁，若不处理会向下飞出场地。
- 双舰炮蓄力并发射两道大型激光，把玩家活动区域压缩到中央，同时穿插小型弹幕。
- 从舰首向前及向玩家发射子弹，部分为旋转子弹或三连发。
- 从舰尾两处发射大型子弹环，先交替、最后同时释放。
- 从舰尾发射 6 枚追踪火箭，可被击落。

### 特殊机制 / 阶段
- Boss 基本不移动；玩家进入上方两个角落时，Boss 会横移尝试碾压。
- 22 艘辅助舰船是独立实体。
- Boss Intro/对话中使用 HM Absolution 名称，而 Ammonomicon 使用 HS Absolution。

### 视觉表现重点
大 Boss 舰体、22 个小舰、双激光、尾部导弹是典型的复合 Sprite/实体结构。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
重点验证 22 艘舰艇的数量一致性、生成位置、激光、导弹和大型 Boss 的整体位置。

## The Last Human

**类型：** Past Boss；Boss + 人类召唤物
**位置：** The Robot's Past；Emperor's Arena（117 years prior）
**Wiki 基础生命值：** 1200

### 核心概述
Robot 的 Past Boss。会在攻击间隙躲闪或传送，并通过毒区、螺旋弹、随机散射、手雷和人类随从形成组合攻击。

### 攻击与行为
- 向外发射多股螺旋子弹。
- 用毒液覆盖大型场地区域。
- 召唤 2 名持霰弹枪的人类；他们交替使用普通霰弹和具有预判能力的 V 型射击。
- 向场地随机位置释放大量子弹。
- 向玩家大致位置投掷 5 枚手雷。

### 特殊机制 / 阶段
- 每次攻击之间，Boss 要么试图躲避玩家子弹，要么直接传送。
- 召唤的人类是独立敌人；死亡后会变成 Critter。
- 场地装饰大量机器人/反乌托邦彩蛋，但不属于核心战斗逻辑。

### 视觉表现重点
Boss 传送/闪避、毒区、两个独立人类、死亡后 Critter 都属于需要额外同步的视觉对象。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
重点确认 Boss 与两个召唤人类的独立状态、毒区域和传送。

## Agunim（The Bullet's Past）

**类型：** Past Boss；特殊反弹机制
**位置：** The Bullet's Past；Gungeon Proper 时间线；Past 流程中第一个 Boss，位于第三个房间
**Wiki 基础生命值：** 3

### 核心概述
The Bullet 的 Past 中的第一个 Boss。战斗的核心不是普通伤害，而是用 Blasphemy 反射 Agunim 发出的紫色魔法球。

### 攻击与行为
- Lightning Bolts：向玩家释放会不规则跳动的子弹流。
- Scattered Bullets：从 Boss 下方释放宽散乱射。
- Magic Orb：发射大型紫色球；只有使用 Blasphemy 砍回去才能造成伤害。
- Bullet Ring：释放小型旋转子弹环，使用与 Magic Orb 类似的预警动作进行欺骗。

### 特殊机制 / 阶段
- Boss 只有 3 HP，但普通方式无法造成伤害。
- 反弹魔法球后，Agunim 会继续将其反弹回来，玩家需要持续反弹直到命中。
- 第一个球必定命中 Boss；之后的球需要更多次往返反弹。
- 击败后 Boss 房中央打开洞，进入 Cannon 战。

### 视觉表现重点
紫色 Magic Orb 是关键独立弹体；每次反弹都改变速度和状态。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
若支持 Past 联机，Magic Orb 的所有权、飞行方向、反弹次数和速度必须作为权威状态同步。

## Cannon

**类型：** Past Boss
**位置：** The Bullet's Past；Gungeon Proper 时间线；Agunim 之后的第二个 Boss
**Wiki 基础生命值：** 700

### 核心概述
The Bullet 的 Past 第二 Boss，Agunim 被击败后从地面洞穴进入 Cannon Boss 战。

### 攻击与行为
- 围绕自身生成 8 发环绕子弹；子弹先向外扩张再缩回，最终转化为飞向玩家的蝙蝠。
- 发射 2 枚直线飞行的蝙蝠子弹，并留下子弹轨迹。
- 发射 1 枚绕自身旋转并逐渐向外飞的蝙蝠子弹，沿途留下子弹。

### 特殊机制 / 阶段
- Cannon 会偶尔漂浮到房间其他位置。
- 随着生命下降，会落地重击场地六块地板；持续重击会让地板破碎成坑。
- Boss 可能长时间停留在同一个角落，这是 Wiki 记录的特殊行为/bug。

### 视觉表现重点
移动位置会改变攻击时序，场地地板的破坏也属于动态场景。

### 联机 Mod 同步关注点（基于上述 Wiki 行为整理）
重点同步 Boss 漂浮/落地、六块地板破坏状态、蝙蝠子弹和子弹轨迹。

## 3. 额外阶段 / 特殊 Boss

### Advanced Dragun

**位置：** 第5层 Forge；High Dragun 的秘密第三阶段。

**触发条件：** 玩家在 High Dragun 战斗中持有 Serpent；第二阶段第一轮攻击循环结束后，High Dragun 会吞噬 Serpent 并进入 Advanced Dragun。

**生命值：** 5200。

**主要攻击：**
- 高密度火焰吐息，并在后方留下持续危险。
- 双枪紧凑射击。
- 双榴弹发射器持续投掷手雷。
- 双 Uzi 形成固定弧形并进一步释放多轮不规则弹幕。
- 咆哮后从天花板落下三枚火球，形成限制玩家开火的区域。
- 地面生成跟随玩家的大眼睛，Boss 同时释放三角形子弹。
- 5 枚停在空中的头骨再向玩家射击。
- 强化火箭，撞墙后形成大型环并叠加波浪弹幕。
- 两侧墙壁投掷大型刀具，刀具持续发射高速苦无。
- 强化版全场移动子弹安全区：部分安全区中心也存在子弹，需要观察正确路径。

**视觉/联机特别重要：**
- Serpent 从玩家一侧转移到 Boss 一侧。
- High Dragun → Advanced Dragun 的形态、颜色与血量恢复。
- 金色变身动画。
- 多组独立刀具、火球、地面大眼睛。
- 第三阶段独立 Camera / Boss 状态机。

### Double Lich

**位置：** The Gunslinger's Past。

**机制：** 同时出现两只 Lich。普通 Lich 不能被 Jam，另一只始终处于 Jammed/Paradox 视觉状态；行为与普通 Lich 第一阶段一致，但双 Boss 的攻击组合会显著增加复杂度。击败第一阶段即可结束该 Past。

## 4. 作为联机 Mod 测试矩阵时的重点 Boss 顺序

推荐优先级不是“难度排名”，而是按视觉同步复杂度排序：

1. **Treadnaught**：四角炮塔 + Tanker + Pulse Bomb + 可破坏柱子 + 主体移动。
2. **Beholster**：六把独立枪械 + 激光 + 导弹 + Beadie。
3. **Ammoconda**：动态分节 + 炮台吞噬 + 身体增长。
4. **Kill Pillars**：四个独立实体 + 动态眼睛/形态变化。
5. **High Dragun / Advanced Dragun**：多阶段 + Camera + 心脏 + 刀具 + Serpent。
6. **Lich**：三阶段 + 三个场景/形态 + 转场手。
7. **Resourceful Rat**：三阶段 + 机甲部件 + 独立 Punch-Out 状态机。
8. **High Priest / Wallmonger / Cannonbalrog**：全局光照、场地与特殊移动。
9. **Past Bosses**：验证 Past 是否进入现有四端同步路径。

## 5. 官方 Wiki 来源

### Boss 总表
https://enterthegungeon.wiki.gg/wiki/Bosses

### 逐 Boss 详情页
https://enterthegungeon.wiki.gg/wiki/Bullet_King
https://enterthegungeon.wiki.gg/wiki/Gatling_Gull
https://enterthegungeon.wiki.gg/wiki/Trigger_Twins
https://enterthegungeon.wiki.gg/wiki/Ammoconda
https://enterthegungeon.wiki.gg/wiki/Beholster
https://enterthegungeon.wiki.gg/wiki/The_Gorgun
https://enterthegungeon.wiki.gg/wiki/Cannonbalrog
https://enterthegungeon.wiki.gg/wiki/Mine_Flayer
https://enterthegungeon.wiki.gg/wiki/Treadnaught
https://enterthegungeon.wiki.gg/wiki/High_Priest
https://enterthegungeon.wiki.gg/wiki/Kill_Pillars
https://enterthegungeon.wiki.gg/wiki/Wallmonger
https://enterthegungeon.wiki.gg/wiki/High_Dragun
https://enterthegungeon.wiki.gg/wiki/Advanced_Dragun
https://enterthegungeon.wiki.gg/wiki/Lich
https://enterthegungeon.wiki.gg/wiki/Blobulord
https://enterthegungeon.wiki.gg/wiki/Old_King
https://enterthegungeon.wiki.gg/wiki/Resourceful_Rat
https://enterthegungeon.wiki.gg/wiki/Blockner
https://enterthegungeon.wiki.gg/wiki/Door_Lord
https://enterthegungeon.wiki.gg/wiki/Agunim
https://enterthegungeon.wiki.gg/wiki/Black_Stache
https://enterthegungeon.wiki.gg/wiki/Dr._Wolf%27s_Monster
https://enterthegungeon.wiki.gg/wiki/Interdimensional_Horror
https://enterthegungeon.wiki.gg/wiki/HS_Absolution
https://enterthegungeon.wiki.gg/wiki/The_Last_Human
https://enterthegungeon.wiki.gg/wiki/Cannon
