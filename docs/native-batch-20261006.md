# 10-06全量清单后的普通路线批次

## 范围与冻结前状态

全部83项仍按GOAL逐项验收，当前10已关闭、73开放。本批通过已有
`tests/run_real_play_probe.ps1 -FullRun`依次运行Mainline和Abbey，
不是另建玩法运行器，也不把两条路线当作全部83项通过。
产品为C9AA9DCB7B76BD99A137517EC3832D8954947B2A2A0CFFB3386B57C36E14D2A1，
正式插件不部署。

两条路线共用源码、产品、种子892748981及
`build/real-play-20261005-091831-873/real-save-backup`。
RoleCount=2、FloorCount=5、WaterFixture、PrimaryDisplay、GenerationTrace、
PerfCounters、bounded/source、single/glcore、room、window截图、
ClockSource=product、TimeoutSeconds=1800。Abbey预期7个世界，
徽章路线不运行Mainline指定倒地场景；不删掉原生伤害或改变徽章规则。
每局仍独立备份和审计正式存档，按既有UserAuthorizedLive授权执行。

批次快照保存当前源码、测试、文档、构建及存档输入的哈希，
每次调用前核对，运行中不修改这些输入。每局独立保存加载的产品及fixture身份、
参数、各83项报告、体验报告和进程／正式文件／存档审计。
实机失败先收集，不在两局之间热改产品或夹具。

## 新增的取证能力与离线证据

旧FullRun截图由夹具接管时钟，不能据此关闭LOG1003-01。
`ClockSource=product`只关闭夹具接管和绘制，产品自行在OnGUI重绘时采样。
帧日志仍记录夹具独立采样，不能宣称与产品画面时间严格相等。
必须查看实际画面；启用参数不是可见性PASS，多分辨率／菜单仍待补充。

| 检查 | 证据 | 结果 |
| --- | --- | --- |
| 夹具时钟生命周期和模式 | `build/probe-clock-20261006-111303-137` | 32检查、11变异、5接线PASS |
| 产品时钟绘制 | `build/system-clock-20261006-111503-246` | 16检查PASS，仍非Unity像素证明 |
| 日志关闭 | `build/probe-log-lifetime-20261006-111503-432` | FAIL，替身缺useProductClock，未计PASS |
| 修正替身及产品模式关闭 | `build/probe-log-lifetime-20261006-111720-702` | 20检查、10变异PASS |
| 覆盖分析器 | `build/fullrun-coverage-test-20261006-111320-194` | 97检查、6变异PASS |
| 原生引用编译 | `build/real-play-20261006-111400-308` | COMPILE_ONLY，launched=0 |

## 场景与未覆盖边界

Mainline回归四个救援、双向共享、受控水桶、台座与五层终局，
同时收集当前即时死亡收据版本的多世界统计、自然Boss视觉／音乐及产品时钟。
Abbey回归天然桶／壁炉、同事务有界位置等待、两锁钥匙消费、下水道、
原生徽章／祭坛及老国王实际离房；任何前置失败使后续场景未覆盖。

自然出现的Boss和敌人以实测名单为准，不推定包含双胞胎、Jammed或所有具名Boss。
改绑交互键、长姓名、其它分辨率、化石枪合法燃烧、NPC全服务、
特殊路线、四人故障恢复、公网、默认D3D11和性能ABBA仍须独立补足。
`goal-audit.json`的13类场景和19个候选是审查计划，不是自动PASS集合。
Boss Rush仍未实现，未来入口和用法继续维护`test-scripts-guide.md`。

## 实机结果

冻结为`build/combined-live-goal-audit-20261006-111852-354/`，
1203个源码／测试／文档等输入、70个存档输入。`runs.json`记录两局结果；
所属session82437已退出0，该退出码只表示编排收尾完成，两条路线均FAIL。

| 路线 | 目录／身份 | 实测与失败 |
| --- | --- | --- |
| 第58轮Mainline | `build/real-play-20261006-111926-433/`；fixture `F78D9614500202B538A477006CF1DE65E6EBDD0167C2A517B858C932D760D01C` | 双端壁炉四项、首层主机战后救援PASS；客机`FULLRUN authoritative pedestal acquisition net=5`超时，后续楼层未覆盖 |
| 第59轮Abbey | `build/real-play-20261006-112834-388/`；fixture `B7AB59F408A4915972920E74FECFD9C650C5C79A165141B8B878AFAF366006C7` | 双端壁炉四项、net3/item208与net4/item346双向共享PASS；两锁、原生坑洞就绪通过；主机554.50秒`FULLRUN native sewer trigger assigned pitfall destination`断言失败 |

两局产品均为本页C9哈希。各`process-finalization.json`记录4个所属进程收尾、
failures空；各`formal-files-after.json`5个正式文件未变。两局存档审计均有
`FORMAL_SAVE_MISSING`、`SAVE_FILE_SET_CHANGED`、
`FORMAL_SAVE_METADATA_CHANGED`，列出的差异位于Unity/Analytics；
changed内容列表为空，但不称存储隔离PASS。收尾后再次查询未见EtG或捕获进程。

### 主线领奖反例

客机11:27:56.424发出net5/item208请求时位置(142.5,174.5625)，
到台座边界的distanceSq=.7890625；主机11:27:56.426检查的位置为
(142.5,174.25)，distanceSq=1.23828125、remoteAge=.03564453，
因此严格`distanceSq < 1`检查拒绝`reach-or-stale`。
双方台座边界同为(140.1875,175.125)..(141.8125,177.0625)。
夹具原本选取目标(142.4625,176.0938)，但原生交互可用时提前停止并立即按键，
未等待位置稳定；拒绝后产品清除pendingClaim，夹具单次输入没有再次提交。
这证明检查用的位置不同，不证明丢包或完整发送顺序；本次没有放宽距离或改产品。
Abbey同产品双向共享通过不能抹掉此反例，后续仍须处理移动边缘。

### 下水道只读断言修正

原生`PlayerController.Fall()`先执行
`m_cachedLevelToLoadOnPitfall = LevelToLoadOnPitfall`，随后清空公开字段，
再启动下落协程；`PitRespawn`使用私有缓存调用`LoadCustomLevel`。
旧夹具在观察IsFalling后检查公开字段，断言不符合原版生命周期。
修正只读缓存并严格匹配入口目标，同时日志记录缓存和公开值；
不写任何目标、位置、速度、坑洞状态，不调用ForceFall或加载入口。
第59轮没有记录缓存值，不能由此推定触发器赋值、后续加载或隐藏路线已成功。

`build/fullrun-navigation-20261006-114333-356/`：
864检查／290变异PASS，新增正确缓存＋清空公开字段的成功例，
错误／空／缺失缓存和公开字段兜底的拒绝例，以及两种对应变异。
`build/sewer-native-il-20261006-114707-011/`：
实际游戏DLL结构8检查（含3项移除变异）PASS，证据保存native DLL哈希和IL。
最初两次IL检查误定位到回坑动画`HandleFallSpawn`而不是加载分支`PitRespawn`，
`build/sewer-native-il-20261006-114457-739/`和
`build/sewer-native-il-20261006-114527-195/`的失败保留。
全部为离线证据；修正后尚未实机。

随后`build/real-play-20261006-114855-958/`Abbey原生引用编译通过，
launched=0，fixture为
`FB9E4CA0CCDD12FF98D4B7789F9E8CBC82EF3EFAFFAC091834D314B2083306E9`，
产品仍为C9。`source-hashes.json`的43个冻结输入逐项匹配；
3个相关PowerShell脚本AST通过，83项清单108检查PASS。
覆盖审查MATCHED、实机UNCOVERED、fullAcceptancePassed=false。
原有CS0649／CS0252编译警告仍保留，没有正式部署或启动第60轮。

### 时钟、性能及覆盖边界

已查看第58轮`A/captures/000030-room-view-f1-101-110.png`和
`B/captures/000032-room-view-f1-101-110.png`：
960×540战斗画面实际产品H11:22:43.735／C11:22:45.012时钟可见。
不外推菜单或多分辨率，LOG1003-01仍开放。

第58轮体验报告`experience-20261006-112819-705/`中，
afterFirstFloorReadyNotLoading：A32103帧，等效74.01FPS，
p95/p99=23.50/37.91ms，>50ms为201帧，其中192帧与GC0重叠；
B30670帧，等效70.73FPS，p95/p99=27.06/76.25ms，
>50ms为386帧，其中377帧与GC0重叠。重叠是相关性，不是因果证明。
本次是本机UDP、glcore/single诊断配置，不满足默认模式性能／真实网络验收。
第59轮体验目录为`experience-20261006-113823-376/`，未以主线数字代替。

两个只读设计审查均在accepted worker_done后释放，最终reclaimable为空。
独立无伤奖励审查23个输入哈希经主助手核验；本次没有实现资格修复。
改键审查未找到允许的进程内物理按键来源，现有合成Action绑定不能证明真实改键。
主助手未采纳旧E仍可交互、primary单槽即完整解绑等未经证明结论。
审查期间违反约定的Bash工具使用和越界build辅助脚本已记录、保留；
改键审查自述删除临时校验文件，不能把该过程写成完全合规。

本批没有新增整项关闭，10关闭73开放不变。全83项、13类场景保持，
`fullAcceptancePassed=false`；五层、隐藏层、老国王、NPC、统计全程、
特殊敌人、HUD真实改键／多分辨率、真实网络及默认性能等继续推进。

## 领奖停稳夹具与下一批候选

`AcquireFullRunPedestal`原来在原生选择刚可用时立即交互。
增加只读停稳观察：连续0.5秒、相对锚点漂移<=0.05；
每帧检查原世界、原台座身份与展示、有限位置及原生最近可交互对象。
失去选择时沿原路径助手重新寻路，至少让出一帧再检查，
沿用原45秒期限；完成、失败与中止均停止夹具输入。
仍允许未到精确采样点时原生合法交互，不修改产品距离或任何位置／速度。
共享领取调用同一入口，因此第58轮失败路径也经过此观察。
这只改善自然行走夹具，不是产品高延迟／移动边缘问题的关闭依据。
本地停稳不等于主机已收到相同位置，尚无完整发送顺序证据。

最终离线证据：
- `build/fullrun-pedestals-20261006-120247-536/`：89检查／35变异PASS。
- `build/fullrun-coop-20261006-115825-509/`：459检查／83变异PASS。
- `build/real-play-20261006-120247-695/`：原生引用COMPILE_ONLY，launched=0，
  fixture `2228CA5C7674552D3A7C5295901090BFF96E52890A488A9C01933EE316FA0CD6`。
  产品C9未变，原CS0649／CS0252警告保留。

失败历史保留：115751轮旧展示变异被新增用例先捕获；
115825轮移除有限值检查后同帧重试无让帧，变异进程经确切路径／父进程核验后停止；
修正让帧并给测试驱动加16步上限。120158轮新增期限用例提前捕获旧期限变异，
更新预期错误标签后全部通过。115850编译对应让帧修正前的夹具，不作为最终候选。
准备与下水道缓存断言修正一起冻结，按同一Mainline／Abbey配置复测。

## 第60／61轮与早期共享候选

以下是后续结果，不撤销上文历史FAIL或当时的未启动状态：

- 第60轮`build/real-play-20261006-120731-038/`：Mainline FAIL，
  `Sharing sender did not settle f1-client-to-host`。正向共享通过，
  反向停稳超时。客机日志反复记录COMBAT-MOVE、path0/0，证明有移动尝试；
  不能由此推断未发移动指令，具体邻格拒绝原因和产品责任仍未证。
- 第61轮`build/real-play-20261006-121723-745/`：Abbey FAIL，
  `FULLRUN sewer lock unlocked on this peer`。未完成下水道加载。
  不把该失败改写成电梯加载的同一根因。
- 两轮均启动2端，PrimaryDisplay、seed892748981、既定备份、
  bounded/source/single/glcore/room/product clock/window配置，产品C9未变；
  但fixture分别为`581D5487D811678EAB41787DE706DE0B1C79B6506FD817CFBC0C7D76E3DCDAF4`和
  `281A636AE770F51B7AE9937E55CCC5314BEDB210D8131856EC285BFD5EFE0CB0`，
  不是同一fixture的配对测试。

当前共享夹具改到普通一层到达电梯附近，生成已授权的原生武器15／38，
仍经原有共享和拾取流程，双向通过后不在Boss奖励处重复该场景。
`build/fullrun-coop-20261006-124922-864/summary.json`：
486检查／98变异PASS，nativeUnityExecution=false。
`build/real-play-20261006-124724-985/`原生引用COMPILE_ONLY，启动0端，
fixture为`98A7B5DED5EA11B308D4922F8FC032EF02AF72344DCBA7E92435B18E1C2CA654`。
这不是早期共享实机通过，候选仍需重新冻结。

2026-10-06用户已直接验收时间显示、客机翻桌方向、Meduzi奖励／Item Pedestal，
无需重测。当前总账13关闭70开放；上文10／73和时间项开放仅为历史。
当前顺序为共享修正收尾、换层、Boss Rush不同步专项。GOAL简表与原始详细
验收快照共同冻结；没有删除83项中的任何一项，也未部署正式插件。

## 第62轮已完成的共享场景

`build/real-play-20261006-130734-905/`仍在进行Mainline普通流程，
此处只记录已经完成的场景，不预写整轮结果。
双端`coop-sharing.tsv`各有两项PASS：武器15从slot0到slot1，
武器38从slot1到slot0，shared／claimed／retired／senderUnchanged均为True。
两端分别在94.52秒和61.64秒到达`arrival-sharing-complete`屏障；
这是各端时钟，不能直接当作同一时基比较。
早期双向共享已收尾，不再于Boss奖励处重复，也不新增83项之外的验收要求。
LOG1005-09原本已关闭，因此总数仍为13关闭／70开放。

GOAL整理校验：115项审计断言通过；覆盖分析回归
`build/fullrun-coverage-test-20261006-130639-561/`为104检查／6变异PASS，
nativeUnityExecution=false。当前简表和完整详细验收快照同时冻结；
历史失败与原始要求保留。下一优先事项是换层，其后为Boss Rush不同步专项。

## 第62轮最终结果与换层空窗

上述运行现已结束：`result.json`为PASS，启动2端，session64561退出0。
产品仍为`C9AA9DCB7B76BD99A137517EC3832D8954947B2A2A0CFFB3386B57C36E14D2A1`，
本轮fixture为`998281927839918781007BE72BB0B020DBEC27018F86BE7065FC89756B294558`。
普通五层、四次原生换层通过；双端`boss-egress.tsv`各五条实际离场PASS，
双向共享已通过，客机`combat-result.json`确认最终宝箱联机结算、
`fixtureWarps=0`、`directFloorLoads=0`。`nativeVictory=false`不被改写成
普通Clockhair终局；此处实际验收的是`chestSettlementVictory=true`。

`process-finalization.json`中两游戏和两截图进程均disposed、failures为空；
`formal-files-after.json`五文件全部unchanged。存档审计仍记录
`FORMAL_SAVE_MISSING`、`SAVE_FILE_SET_CHANGED`、`FORMAL_SAVE_METADATA_CHANGED`，
按已授权存档变化保留原始审计，不据PASS声称隔离已通过。
覆盖报告仍为83项UNCOVERED／complete=false；总账仍13关闭70开放。

用户指出的“主机影像消失至客机开始加载”窗口已在本轮观察到类似样本：
第五层客机13:28:43.870移除主机影像，13:28:50.206启动原生加载，
空窗6.336秒，13:28:55.521就绪。该轮影像消失早于主机就绪，
不能代替用户原始事件的准确顺序。网络层号提前切换、各消息族的场景隔离
仍待核验；未复现旧卡死，不关换层任务。[完整时序与下一验证](floor-transition-window-20261006.md)。

体验报告为`experience-20261006-133433-400/report.md`：
进首层后非加载A/B帧p95为26.98／24.27ms，p99为40.56／41.72ms；
>50ms帧649／980，观测GC0次数577／949。相关性不是GC因果证明。
应用RTT p50/p95为A81/89ms、B11/15ms，客机内核待收峰值100629字节。
这是local UDP、glcore/single、room镜头样本，不是延迟／丢包注入或ABBA验收。

## 第63／64轮弱网与直连最终记录

同冻结`build/floor-network-batch-20261006-141339-251/`包含1239项源码输入、
70项存档；两轮同Mainline5／双端／seed892748981／WaterFixture／
PrimaryDisplay／glcore／single／room。运行后冻结源码均核验一致，
新增离线反例文件未参与原生运行；具体身份与时间见[时序记录](floor-transition-window-20261006.md)。

- 第63轮`build/real-play-20261006-141359-008/`，Weak80，FAIL：
  `System.TimeoutException: Native recovery controls f3-client-postboss`。
  已实际完成两次换层，第三层Boss原生清场，但客机未恢复控制。
  代理实际转发416570、丢包8336、重复4120；清理前队列4、清理后0，
  disposed=true且无代理清理失败。
- 第64轮`build/real-play-20261006-143759-586/`，Direct，PASS：
  普通五层、四次换层、四项救援，两端各五次Boss实际离场；
  最终宝箱交互后联机结算。`fixtureWarps=0`、`directFloorLoads=0`、
  `nativeVictory=false`、`chestSettlementVictory=true`。
  体验输出为`experience-20261006-150349-749/`，不外推为性能ABBA通过。

两轮各四个所属游戏／截图进程均已释放，正式五文件不变。
Weak80存档审计changed=0／missing=8／added=4／metadataChanged=3；
Direct为0／4／8／3，readOnly=true，均保留三项Analytics审计差异，
不声称隔离PASS。全83仍未完成，换层历史卡死未复现。

第63轮原始包证据及真实源码回放确认瞬时复活阶段依赖，LOG1005-08重开；
其余用户验收保持。持续收据候选已45检查／12变异及原生引用构建通过，
尚未实机。当前12关闭71开放，不把第64轮旧构建PASS归给修复。
详见[弱网复活反例与候选](weak-network-revival-20261006.md)。
