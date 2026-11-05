# #457 / PR461：分房挑战实际实现候选

refs #457；原文档候选 `6c0a4a0a`，已叠加#459个人揭示实现。当前协议165、插件0.165.0；[PR461](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/461)保持open、不合并、不推main。旧“仅文档”的交付是历史事实，本轮新增真实产品源码，但不能宣称26类全部闭环。

## 1. 原版与单人假设

[wiki索引](https://r.jina.ai/https://enterthegungeon.wiki.gg/wiki/Challenge_Mode?action=raw)列22普通＋4Boss挑战；官方raw直连403。行为以 `decompiled/ChallengeManager.cs:88`、`:111`、`:159`、`:289` 为准：Primary进战抽唯一组、离战清唯一组，教程/Past/suppress/NPC目标房、权重和互斥属于原生资格。延后Start及事件又取Primary，不能只替一处CurrentRoom。

## 2. 多人问题与判定

主机换房不能销毁仍有队友战斗的房组，更不能清另一房的modifier。A房内共享、主机裁决保留独立探索；B主机唯一房会使别房规则脱节；D禁用删除原内容，均不选。首次合格成员进入抽一次；清房、资格结束或最后合格成员撤离时只结束本组，不清敌/开门；再进战产生新generation。全局Adrenaline钟另由#458实现。

## 3. 已落地代码

- `src/EtgMultiplayerChallengeRooms.cs`：复用现役真实房身份和远端目标身体，每房独立ChallengeManager及binding，原生TriggerNewChallenges仍负责资格/权重/互斥。显式绑定Start、协程owner、事件和同步OnDestroy，不搬Primary身体、不给ghost加PlayerController。
- `src/EtgMultiplayerChallengeConsumers.cs`：本房四席PoisonTrail、Boo视锥、SkyRocket目标与本组清理、Zone逐箱逐成员进度；火陷阱改本组列表，诅咒罐避本房实际成员，PotShots按本房真实成员与原3秒入口条件。
- `src/EtgMultiplayerChallengeRoomTransport.cs`：0xE1可靠房组快照、mode、generation及原生catalog；owner真实枪数/入房年龄上行，Overheat/Blob事件按所属房交主机，StoneWave由主机给真实起点。本端只启用所在房个人规则；Zone箱位置/占用/进度显式下行。
- `src/EtgMultiplayerChallengeRoomEffects.cs`：CircleBurst/PotShots真实bank逐弹进入既有0x30，专属kind4不刷新炮塔窗口；敌人伤害事件按ParentRoom过滤。HighPriest只清本房Goop、解绑暗场事件并恢复攻击权重/冷却；Dragun恢复启动前LocalTimeScale；King/BestForLast恢复伤害开关并清本组冠标。
- Mod/Rooms/World/TransportPolicy/Protocol/Projectiles已接安装、tick、已认证分派、边界单次校验与楼层/会话清理。#459保留原个人揭示UI、不写共享慢速；#458在后续堆叠PR接入，不在本票假报已具备共享钟。

## 4. 尚未闭环的实际实现

这些是代码缺口，不是仅缺实机：

- FlameTrap/CursePot动态放置物尚无主机生成集合到客机重建的专线；HammerTime前三层的动态锤尚未接#430（#430只覆盖普通锻造层锤）。
- FriendlyFire本端原组件可生效，但现役队友弹是纯表现副本，跨端反弹后PVP碰撞尚未补齐。
- CircleBurst的弹体已进0x30，链电连线/tell特效尚无新增显式复制。

因此不能仅因枚举26类、源测试通过或全编译通过就勾“逐类完整实现”。纯表现缺口与旧#117–120/#332边界分开，不改写其旧验收。

## 5. 实际验证与限制

- `tests/test_challenge_rooms_offline.ps1`：真实提取并执行TickNetworkChallengeRooms/RemoveRemotePlayer＋真实Wire，104检查通过；native selection与consumer是明示stub，不是26类运行通过。结果 `%TEMP%/etgm457-review-green-6d30a25e413747cb886eb6315bc593e9/result.json`。
- 独立测试工作者补并执行 `tests/test_challenge_boss_lifecycle.ps1`：5场景/41检查通过，实际提取Start/Stop/Crown/清理四个产品方法，原生生命周期为stub。结果 `%TEMP%/etgm-457-challenge-boss-lifecycle-781e7d50d14044f6a8c2c7d13218a892/result.json`；首次夹具静态调用实例方法的编译失败保留。
- 独立静态审查指出槽位复用会继承旧owner水位；在现役RemoveRemotePlayer边界清该槽profile/OwnerEvents。另移除“任一房Suppress就抑制全场”的OR，保根级原抑制；新离线两轮红例退出1，修后104全绿，不为此增加新身份/epoch或全房ForceStop。
- Cecil只读当前游戏IL：原生普通/Boss Instantiate位置2个、3种Start迭代器owner字段匹配；不调用游戏方法体。
- 最终作用域/连接清理修订后重新先PlanOnly、再PR417私有全构建：395源、0错误/73警告，结果 `%TEMP%/etgm457-review-final-build-077fb6792844468cb4d300dd5999acd5/result.json`。工具自清scratch/DLL；首轮Infinilich大小写编译失败保留。
- 静态审查中“Lich仍调用根ForceStop/保留组永不重建”的两点已被真实controller/iterator绑定链反驳，审查者撤回：Lich三个控制器会取本房manager，后续EnteredCombat移除旧组。没有因此增加错误的全房销毁或新防护。
- opcode可达性已通过；旧checker另有既存0xD6 BossDialogue未登记的policy失败，未顺手修改无关条款。

## 6. 协议与恢复边界

0xE1快照12字节头，每房18字节头＋catalog u16列表＋Zone位置；owner/世界事件32字节。完整外部字段在边界验一次，内部typed记录流转。周期快照重建当前generation，不用旧模式枚举冒充完整modifier状态恢复。真实Harmony注入、延迟/跨通道顺序与四人原生仍未验证。

## 7. 验收清单

- [ ] C1 按现役房身份完整实现并编译启动/终止与逐类消费者归属。
- [ ] C2 房组主机裁决传递/恢复，保原资格、权重、互斥及NPC目标房。
- [ ] C3 四人原生不同房/同房生命周期验收。

当前进度：已勾 0/3（本轮 +0）。实际源码已经补入，不再只有方案；整项缺口仍保持partial，不以原生未验一词掩盖实现未完。

## 8. 原生与清理

原生待验同房/两房进出、Primary离战/倒地、最后成员撤离与重新抽组、普通/Mega/Boss/NPC临时资格及迟到恢复；本轮不执行。未用WINDOW，N/T不适用。未实机、部署、发行或修改AGENTS/README规则。

TEMP编译入口自清scratch/DLL，只留轻量结果；新测试副本按真实所有权和消费者清理，旧拒绝不重试。独立Boss夹具两个新TEMP目录的清理被策略拒绝，源码副本/EXE未删，不换方式重试。worktree带历史tracked local/assets，现役local旧SHA门未解除，不用worktree remove绕过，保留BLOCKED。

本轮统一收尾：六票指定TEMP的CLR二进制/生成源码副本已单独核绝对路径、祖先/后代无重解析、所有者和无活跃消费者；后续删除命令在CreateProcess前被策略拒绝，整条未执行。包括本票final-tests/lifecycle-driver/review-red/owner-review-red/review-green，均不重试；result/log与独立审查短结果保留。交付请求目录`%TEMP%/etgm-implementation-delivery-20261105-f025b967`留作本轮票面回读与待续#457输入，不触碰旧拒绝或local。
