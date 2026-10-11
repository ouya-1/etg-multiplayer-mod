# 20261005 / 20261005-2 实机反馈调查

状态：五条追加反馈均未关闭。区分用户观察、归档日志和当前源码；归档日志没有可核验的DLL哈希，不能假定其运行的是当前p99候选。主客时钟未校准，不用跨机时间差推算网络单向延迟。

## 输入身份

根目录：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\真实联机日志输出`。

| 文件（相对根目录） | SHA256 |
| --- | --- |
| `20261005\26-10-5 log (主客机)\etgm_pid4440.log` | `4CB90DE7A804D581A7F4A9FE404FA55C12539034A0B3575829197CC6C636B950` |
| `20261005\26-10-5 log (主客机)\etgm_pid8580.log` | `234941CB875BA2741D433EA9CABEE8697C91472684C87EEE9141A666E2C09307` |
| `20261005\26-10-5 log (主客机)\etgm_pid14176.log` | `176246A6EFF9EB7C028D8E5F82B345F89679E8C34CF76FC190C6127D1D1D52D7` |
| `20261005-2\(主机)etgm_pid8276.log` | `A11FE1572EB484EA3D414F571DDF0E84577BEED5516BCB175F02453CDADFFDB0` |
| `20261005-2\（客机）etgm_pid10220.log` | `4B25EE7E49F6C0A5AC4BA98DE2C7DFF4D6028703D1A129D04CF37DAADEDB356D` |

4440为主机、8580为客机；14176仅启动退出，不混入战斗配对。8276为第二批主机、10220为客机。

## Boss入房与双胞胎血条

- 用户截图显示双胞胎满血条、角色在入口附近，描述进房罚站且未播放Boss动画；另报告先打弟弟时血条不动，弟弟死亡后才快速下降。
- 第一对world1、tt_castle、seed52898200，同22房间布局SHA `F4C9556A06FC8A852F0FF9FA08BB9FDA866D8B1CA7C7646ABDD4429BFA4E436A`。主机4440:1906与客机8580:2569均记录BulletBrosRoom01的原生房间事件表。
- 事件表不证明实际集结、出场或解锁已执行；缺少出场日志也不能独立确定卡在哪一阶段。两名Boss的HP／UI样本尚不足以认定聚合公式根因。
- 当前检查入口：`src/EtgMultiplayerBossAssembly.cs` 的 `StartAssembledBossIntro`、`src/EtgMultiplayerBosses.cs` 的 `TickBossSync` 和原生 `GameUIBossHealthController`。保持普通进房为主验收；Boss Rush只补Boss特效专项。

## Jammed视觉

- 用户报告偶发，不把当前已检索到的curseMean=0／jammed=0日志当作否定用户观察的证据。
- 当前 `ApplyJammedMirror` 原先在材质缺失／失败后仍置applied，同值后续包会提前返回；原生IsBlackPhantom与实际精灵材质并非同一个证据。离线原方法已复现“missing sprite remains pending”断言失败，正在核验重试候选。
- 视觉重试不能重复运行原生属性增幅，也不能据此声称归档这一具体敌人已定位。应实际检查复制体精灵、着色器及参数，并覆盖替换与延迟初始化。
- 用户Wiki参考因Cloudflare挑战未读取到正文；调查不引用其未取得内容。

## Meduzi奖励与Item Pedestal

用户补充明确要求保留物品台，不是只要能在地上看到道具。两个独立缺口必须分别处理。

### 当前台座路径

`src/EtgMultiplayerWorldLoot.cs:708` 的 `BossPedestalContentsPostfix` 在主机生成个人奖励复制体并发布定义；随后在746～749行把原生RewardPedestal标为pickedUp、注销交互、隐藏并销毁。当前没有因此得到一份客机物品台表现或台座交互。这是源码上的明确缺口，不是将所有奖励丢失都归因于未同步模型。

原生 `decompiled/RewardPedestal.cs:147` 的 `SpawnBehavior_CR` 含推力、重叠物破坏、Meduzi碎裂、复活及附加奖励；客机不能为补台座而完整重跑它。`DetermineContents` 的显示精灵生成与 `DoPickup` 的奖励发放必须按权威与表现分离处理，并复用一次性领取协议。

### 归档奖励移除链

主机8276与客机10220的floor2为tt5、seed52906119，同25房间布局SHA `4829F74100C477F957D1FD5671AA069789B38C1BDBF7954D725D10EB1DBAA032`。

| 日志行 | 已观察事实 |
| --- | --- |
| 客机10220:6153、6167 | Meduzi死亡演出启动；随后权威清房／调用解封。 |
| 主机8276:4773～4776 | 创建net26/item530给主机，net27/item132给客机；记录Boss pedestal distributed。 |
| 主机8276:4777～4783 | 创建net28/item471给主机，net29/item471给客机；net29定义发送1、跳过0。 |
| 客机10220:6173～6174 | 收到net27/item132与net29/item471，owner为本客机身份，eligible=True、floor=2。 |
| 主机8276:4784、4787 | `Pickup committed 27 winner=255 item=132 floor=2`；`Pickup committed 29 winner=255 item=471 floor=2`。 |
| 客机10220:6189、6191 | 分别销毁RingOfMiserlyProtection与MasteryToken_Gungeon，原因claim-lost。 |

这证实两件个人奖励并非完全没有收到定义，且之后被主机的移除结果终止。255不是合法玩家槽位，不能解释为主机已领取。当前 `src/EtgMultiplayerPickups.cs:1276` 会在主机实体为空时提交255；`HandlePickupRetract` 也能提交255。归档未直接标记是哪条调用路径，主机实体为何消失尚未证实；不凭时间间隔或日志缺失排除其它路径。

验收必须覆盖台座主体／展示物、原生交互范围与碰撞、各自奖励所有权、一次领取、领取后显示，以及Master Round个人资格。仅停止销毁奖励或增加台座模型都不足以关闭LOG1005-04。

## 二层到三层加载

- 主机8276:5846于01:11:40.448开始world3、tt_mines、seed52914038；5855记录28房间布局，5890于01:11:48.587 ready。
- 客机10220:7275接受world3，7333于01:11:49.629回放同一布局SHA `933E3BA368DF6D64D9779C070DCAA580AB30611D88FD192C0BCE4D334C883A27`；后续连接仍在、ready=0，未得到本地floor3 ready证据。
- 与LOG1004-03同为“已回放布局但原生加载未完成”表现，不预设同一根因。需要实际等待条件／协程错误证据，不允许强行ready、传送或重启代替正常换层验收。
