# 601吸入权威与真实表现

refs #1144 / PR1145已合入e420d3ca，基线fe17b23f，首版玩法9fe92bfd。当前进度：已勾3/4（本轮+0），源码已合入、Issue已关闭、实机未验，不部署/发行。源码compat313/plugin0.313.0/wire255，正式271/发行284不动。

## 来源和旧证据

先读实际CodeGraph索引，再以当前源码、原生反编译和Cecil IL核对。主控及独立工作者只读安装资源，现有UnityPy依赖不下载；PowerShell7禁profile。游戏父目录AGENTS不存在，沿用用户提供和仓库规则。

601 Gun pathID 618869836464422989，reload2.2秒；BigShotgunController pathID -1256940677902461321，enabled1、SuckRadius8、TargetEnemies11项。11目标为AshBulletShotgunMan、Bullat_Shotgun、BulletShotgrubMan、BulletShotgunExecutionerMan、BulletShotgunMan、BulletShotgunMan_Blue、BulletShotgunMan_Mutant、BulletShotgunMan_SawedOff、ShotgunCreecher、BulletShotgunMan_West、BulletShotgunMan_Pirate；不含普通Bullet Kin。此前口头将01972…列为例子是错误，不能用于正常吞入正控。

独立资源核查发现每类根sprite和动画帧只用自身同一collection；optionalPalette为null或atlas0_palette/atlas0_palette blue，两种palette pathID分别7172382691672654291和-8389185319126702993。实际游戏IL未找到写AIActor.optionalPalette指令，本次11类组件/动画绑定未发现动态换collection。因此当前原版可由目标GUID模板解析collection/palette，实际spriteId、wrapper姿态和子sprite偏移仍必须捕获；不概括第三方资源修改。

#230已关闭的旧原生结果保留：Owner A default/target-0有吸入copy、一次GainAmmo、接收身份/寿命/无残留；Owner B、途中进入范围、其他10目标逐项原生、接收轨迹/终点及palette仍缺证。那次观察侧接受不等于本次完整玩法已有。旧文档含哈希/清理容量仅作历史，本轮不恢复该口径或旧隔离研究。

## 确证和正常语义

原BigShotgunController.LateUpdate每个reload帧以真实CurrentOwner.CenterPosition/CurrentRoom查询私有activeEnemies，严格距离小于半径，ProcessEnemy只按TargetEnemies。它不要求engaged、IsGone、碰撞或视线；Ash入场有合法IsGone状态，不能添加这些碰撞条件。客机副本未注册私有房间列表；GunPresentation只让client观察slot0、每reload-op推测一次，用枪根且无逐目标房层筛选，既不擦除也不补弹，无法承接客机玩法。

原ProcessEnemy先Dungeon.StartCoroutine(HandleEnemySuck(target))，再EraseFromExistence(true)。后者置StealthDeath、中断AI、静音、Erasure/Unstoppable/10000000伤害，最后无条件Destroy；不能替换为普通EnemyHit（上限1000000、不同源名）或EraseFromExistenceWithRewards。已有EnemyErasePrefix和CorpseNone终态仍复用，不用客机手动删复制体造一致。

原吸入wrapper以WorldCenter为原点，子sprite保持实际偏移。0.5秒按BraveTime.DeltaTime旋转/缩放并追原Gun.PrimaryHandAttachPoint，尾程由Dungeon承载：reload结束/切枪禁用Gun不取消，末尾仅原Gun仍存在才GainAmmo(1)，保原最大弹量/InfiniteAmmo/CanGainAmmo/通知语义。原生未设同帧认领，Destroy帧末生效时多人可能重复发起；同步实现让宿主入口及客机请求共用目标消费记录，避免一目标多份回弹药。

## 首版接线

只替LateUpdate范围查询，复用LifeOrb已有本人/房间/楼层副本适配器；ProcessEnemy prefix先匹配名单，客机发送环境kind18请求，宿主本地原生仍执行。请求绑定实际原controller和目标ID，并在请求前用原CreateEmptySprite保存隐藏snapshot，含原palette/偏移；本轮不提前销毁客机敌人。

复用环境40B请求、pacer、队列、5秒超时、连接ledger和精确ACK。kind18用enemy ID空间，普通环境对象按同整数ID清pending时明确排除kind18。宿主重查当前层/实际GUID/原房间/源坐标及半径，记一次消费后真实Erase；原终态同步处理敌人退役。

只有Applied结果启动原HandleEnemySuck，ScopedNativeIterator携带保存snapshot，CreateEmptySprite prefix直接复用它，不读取已销毁target；拒绝/超时/清层清理隐藏snapshot且不补弹，Busy保原重试。原Gun销毁时不补，切枪时仍向原Gun结算。**确认等待后再执行0.5秒**相对单机有网络时序差异，可能改变补弹与装填结束的先后，不能称same tick或原生同帧等价。

表现由另一隔离工作者实现实际copy姿态采样，已替换旧reload推测；专用权威夹具与线协议夹具维护也在隔离树进行。表现层本身仍未被独立夹具运行，不能标表现通过。

## 已执行与未验

合并main后完整构建：521源码/73PNG/18引用，0错误/103警告，compiled/ok。输出TEMP直属`etgm-1144-build-merged-20261116-153151`，未保留或部署DLL。该结果仅构建资格，不代行为、真实Unity、原生HealthHaver/AI/奖励副作用或像素/网络验收。

专用权威夹具（`tests/test_big_shotgun_authority_temp.ps1`）当前44/44通过、0 error，真基线`fe17b23f`精确31失败/13通过、0 error；覆盖原生LateUpdate/范围/Erase、客户端请求/宿主drain/ACK/隐藏快照、拒绝/超时/Busy、原枪切换/销毁、目标退役、epoch/floor/generation重查、环境同id排除、归属slot及嵌套命中优先级。输出`etgm-1144-fixture-current-r11-20261116-151902`与`etgm-1144-fixture-baseline-r10-20261116-152001`。

线协议夹具（`tests/test_big_shotgun_wire_temp.ps1`）实际执行`BigShotgunWire.Build/Valid/ReadValidated`，6/6通过：字段roundtrip、End标志、空GUID、NaN姿态、slot/sequence/layer边界、长度/revision。输出`etgm-1144-wire-20261116-152309`。负控尝试因临时脚本路径漂移未完成，未记通过。

表现层会话清理已接`ClearEnemies`，玩法快照材质在成功/拒绝/超时/会话清理四路径均有释放语句；权威夹具已断言成功/拒绝/超时/清理后材质销毁。表现层远端对象、End帧、空帧防护与材质所有权由#1151专用夹具独立运行，见下节；真实copy姿态、手部终点、Unity和像素仍不能标通过。

环境相邻runner（`test_environment_alive_pending_temp.ps1`、`test_environment_reordered_request_temp.ps1`）因输出目录owner为`S-1-5-32-544`、当前进程为普通用户SID，既有owner校验失败，编译/测试未执行，保持BLOCKED。`test_npc_blockner.ps1` 10/148/0通过。`test_weapon_presentation.ps1` 仍因既有`PastSceneWire`缺失引用在编译前失败，未修改无关代码。

独立只读终审确认上述玩法缺口与资源事实，覆盖归属优先级、材质释放、无重复MoveNext、空帧/材质所有权，无新增BLOCKER/MAJOR；终审未运行测试、未改文件。所有待推提交安全检查后正常推主题、建PR并合并，未强推/rebase。未用WINDOW，无N/T；旧#987/API/LifeOrb输出清理BLOCKED不变。

## #1151 表现层子修复（源码/离线）

`#1144` 第3项此前只做静态审查。独立夹具首次运行时发现：`ApplyBigShotgunVisual` 在模板/collection 未解析时先登记 `RemoteBigShotgunVisual`，失败返回后留下无Root活动占位，重复空帧会累积；非End帧还会在Root创建失败前覆盖`Sequence/Floor`。现改为先处理End、模板/collection失败时删除刚建的占位，且仅在Root成功创建后写`Sequence/Floor`；End先于Root解析仍形成tombstone。

专用夹具`tests/test_big_shotgun_presentation.ps1`实际编译产品`EtgMultiplayerBigShotgunPresentation.cs`（Unity对象、模板库和发送为显式替身），7项全过：未解析首帧/重复帧无活动占位、恢复后创建Root、End先到tombstone、End销毁Root、同一owner迟到帧不复活、Clear清空副本与待发送。`HEAD d8e288ab`旧逻辑负控精确2项失败（两项占位断言）；`tests/test_player_shot_production.ps1` 136/0；完整构建524源/63PNG/18引用、0错误/103警告、compiled/ok。

本票只覆盖远端对象/End/空帧/模板恢复，不代真实copy及实际姿态、任意拥有者/旁观端、目标已退役/中途入范围、手部终点、真实sprite/palette像素、Unity/Steam/LAN/四端。`#1144`仍为3/4，第3项不因本票补勾；实机未验，未用WINDOW，不部署/发行。
