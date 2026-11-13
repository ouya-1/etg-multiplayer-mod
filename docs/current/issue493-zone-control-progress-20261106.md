# #493：占区进度不按主机/席位顺序截断

refs #493、#457、#14。基线为实际开放PR461的`764e6413`，分支`fix/493-zone-control-contribution`，实际产品提交`e1d88fe7`已推并建立[PR497](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/497)，base为`fix/457-challenge-room-semantics`，open/unmerged；不带入#488的另一几何修改，不合并PR、不推main。协议保持父173/插件0.173.0，无新包或字段。

## 原版行为与具体反例

[Challenge Mode](https://enterthegungeon.wiki.gg/wiki/Challenge_Mode?action=raw)只作Zone Control覆盖索引，本轮Reader返回200，明确提到单人重叠圈加速。事实以`decompiled/ZoneControlChallengeModifier.cs:96`为准：每个框内逐个本地玩家，圈内加dt，圈外减dt×DecayScale，每项立即Clamp到`[0,WinTimer+1]`。全部框完成后才检查WinTimer/Pop，个人锁枪只由本人是否在任一圈内决定。

单人每框只有一份贡献，不存在成员排列问题。本地双人有固定AllPlayers顺序；原生没有定义四端应优先主机、slot或连接到达顺序。#457已经实现四席参与，但`src/EtgMultiplayerChallengeRooms.cs:469`先收主机真实玩家、`:477`再收remotePlayers，`src/EtgMultiplayerChallengeConsumers.cs:286`沿此顺序逐人截断。共享进度因而在上下界依赖席位身份，而非同一帧的占区集合。不是缺包，更不是四端各算一次。

只读资产确认普通/Mega的PossibleChallenges同指`Challenge_ZoneControl`，实际AuraRadius **6**、WinTimer **5.5**、DecayScale **0.1**（float32为0.10000000149）、MinBoxes **2**、ExtraBoxAboveArea **300**、ExtraBoxEveryArea **500**；源码默认5/10/.1875/2/60/30不能当实配置。BoxPlaceable为`KingOfTheHillBox`，2×2、一个variant。轻量结果位于`%TEMP%/etgm488-assets-7fb8e53696ad4df4b03ec2b9d0da2df4/result.json`，原生方法和随机选点未执行。

用实际Decay近似值、进度0、dt=.02，一框一人圈内三人圈外：圈内先处理为`.014`，圈内最后为`.02`。这些是算术反例，不是原生帧采样；不宣称所有正常局都会有明显延迟。交换主机或成员列表，同一集合本应给同一份该框贡献，需新同时合成规则。

实际通常有两框，可取中心`(0,0)/(6,0)`，圈内成员`(3,0)`、另三人远离两框；框距6满足原生生成排除`<5`的条件，两圈可合法重叠。旧圈内先为`.028`、圈内最后为`.034`，新式两种均为`.028`。单框是隔离算法输入，不冒称原生只有一框；等位置框也不当合法生成例。

## 候选与自主判定

- A 每框同时合成每人的原贡献，在该框尾Clamp一次，跨框仍原顺序。
- A 固定slot逐人截断：保持旧形状，却把边界优待永久绑给特定席位，不选。
- B 个人进度：要新状态/演出，不选；每房每tick一次会删除单人重叠贡献，不作为合法替换。

采用A：`insideCount×dt - outsideCount×dt×DecayScale`，随后该框一次Clamp。既不按人数平均，也不把所有框总和之后才截断。**框顺序仍是原生顺序**，本票不要求框排列无关；单人包括多框、重叠框及上下界行为保持。成员圈OR用于动画，个人开枪仍各自检查，主机唯一推进、客机只镜像现有ZoneProgress。参数、箱数/位置、锁枪、动画、WinTimer/Pop、清房/退场与存档均不变。

| 候选 | 协议 | 表现/UI | 存档 | 旧版兼容 |
|---|---|---|---|---|
| A 每框同时合成（采用） | 沿父173，无新字段 | 原共享进度条/锁枪，去席位边界优待 | 无新持久字段 | 不与151混连，173混实现玩法未原生验 |
| A 固定slot逐人（不选） | 原布局可用，需固定成员排序 | 原进度条，仍有特定席位优待 | 无新持久字段 | 新规则未实现，混版行为未验 |
| B 个人进度（不选） | 需逐人状态及另升revision | 需个人进度/释放显示，改变共用框玩法 | 临时状态无需永久落盘 | 新布局不能沿用173，未实现 |

## 实际实现与验收

实际产品只改`src/EtgMultiplayerChallengeConsumers.cs:286`的既有host分支：整数圈内计数，框尾原Clamp，圈OR改为`insideCount > 0`。**6行加入、8行删除，净减2行**；无helper、try/catch、fallback、去重guard、新字段或额外校验。

- [x] S1 每框成员顺序无关，保每人贡献、单人多框/重叠框、原Clamp/WinTimer及个人锁枪/圈OR。[STATIC＋fake]
- [x] S2 完整实际prefix fake旧红新绿、client镜像/Pop边界，PR417先PlanOnly后全源编译、独立静审。[STATIC＋fake]
- [ ] R1 四端正常占区、交换主机/站位，严格同tick核进度、锁枪、Pop及两房进出/退场。

当前进度：已勾 2/3（本轮 +2，仅STATIC＋fake）。实际产品/回归已交同一开放PR497；父#457仅1/3 STATIC＋fake、#458原2/3保留，不由本票重新勾验收。未游戏/Steam/Unity/Wwise方法、部署、发行、合并或推main；**未用WINDOW**，N/T不适用，原生/像素仍未验。

唯一PR417入口已先PlanOnly、再独立执行403源/63PNG/18引用全编译：0错误/74警告，compiler `ran=true/exit=0/EXITED/drained=true`，无RetainCandidate，scratch/DLL自清。结果为`%TEMP%/etgm493-plan-01104140db9841b483ccdcad352bc744/result.json`及`%TEMP%/etgm493-build-df7f695bc29242e09ad15fae3c21119a/result.json`。编译只为资格；主审在执行前发现fixture的圈OR、单人/两框加减期望及缺GetComponent假类型，已返工，不把尚未执行的错误断言计作产品失败或红例。

`tests/test_challenge_zone_progress.ps1:1`从真实选定revision或SourceDirectory完整提取`RoomChallengeZoneUpdatePrefix`，没有将predicate或旧算法复制进fixture；SourceDirectory是包含src的仓库根，不是src本身。独立执行者跑同一最终`tests/ChallengeZoneProgressTests.cs:252`：旧基线764e6413为 **14场景/191检查/38失败**、compile0/run1，结果`%TEMP%/etgm493-380ae2b7f2854ea488da00415dc682fe/result.json`；当前e1d88fe7为 **14/191/0**、compile0/run0，结果`%TEMP%/etgm493-446836dd7bb343a1a6187674c1056734/result.json`。

旧38失败是同一排序缺陷的重复判例：正常两框inside-last `.034/.028`一项、24个单框排列中18项数值差及其18项重复输入检查、upper inside-first `6.494/6.5`一项，不是38个产品bug，更不是24个两框排列。原有首6排列就吻合新式，仍保旧同fixture红例，不要求所有排列都失败。

覆盖同一几何集合24排列、下限/上限、实际6/5.5/.1与源码默认5/10/.1875分组、正常两框inside先/后、单人合法重叠圈`.04`、单人跨框正序`.018`/逆序`.02`、双人分占两框`.036`、个人锁枪/圈OR、client镜像不推进、达到阈值Pop/下一无框tick解锁、null槽与已跳过原生body。单人跨框逆序保原截断，直接反驳“所有框总和才Clamp”的错误替换；双人双框已覆盖，独立复审提出的同例不再复制。

fake只记录传给动画/Pop的结果，`zone_active/zone_idle`是记录器标签，不是原生clip名；不执行原Pop动画、音频、实际对象寿命、生成或通信。Pop当帧原锁枪时机保持，下一无框tick才解除圈外锁。两名只读审者分开核产品规则/单人UI镜像scope和实际红绿，支持S1/S2有限静态，无新增产品阻断；实现、测试编写、命令执行、静审分开。

## 本轮反驳与清理范围

独立核实死亡广播来自本进程真实AllPlayers；#457的host-only/Started和enemy.ParentRoom隔离已经覆盖远端/环境致死，Haunted的BestActive.CurrentRoom已导向本房。未发现“一尸一次”新问题，不加理论去重，不把EnemyDeathBurst重复设置说成重复发射。

NPC Gunsling完整完成器/选枪/目标房/供枪及#10全部评论已读。普通NPC仍是本端服务；没有成立的新四人共用规则反例。远端实际受害、翻滚/指定枪失败、临时manager及flags/奖励保持既有#10/#6同步范围，已在[#10评论](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/10#issuecomment-12282)移交，不新建一个空方案票。

本轮两个新worktree均在checkout前设置稀疏范围，没有materialize历史local/assets；不是搬移或删除被拒旧树。旧拒/local SHA门、主树他人Rat测试/专题、正式资源/插件/存档配置不动。两次fake结果的提取源码/EXE已在owner/独占consumer核验后自清，仅留轻量result/小日志；资产probe已清、PR417 scratch/DLL已清。API payload和自有稀疏测试树在最终回读后核路径、重解析、owner和依赖再清；未清部分如实登记。

最终清理请求在CreateProcess前被策略拒绝，**未执行、BLOCKED_BY_POLICY，不换方法重试**。只读盘点已确认API目录六份非秘密payload、稀疏测试树仅两份已提交测试副本；worker也确认没有在途编辑/消费者。待清目标为`%TEMP%/etgm-zone-audit-api-5917f7ec06f344f3bec9586035afb84e`与`../etgm-493-tests`，仍保留，不能声称已删。当前`../etgm-493-audit`是开放PR候选，轻量红绿/编译/资产结果继续留作证据；清理阻断不降低或伪造功能验收，也不重试任何旧拒绝。
