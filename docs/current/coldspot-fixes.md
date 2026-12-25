# 冷区盲区修复

第一波基线 `f938c7ca9`。仅离线 E4，未运行游戏、部署、发布或使用 WINDOW。以下是生产入口的受控输入和副作用记录，不代替 Unity、真实双端或现场复验。01-A/B、03-D、04-D 未改。

|编号及关联|反例和修复边界|离线入口（`etg-test-lab/offline/` 下）|
|---|---|---|
|02-A #2260|恢复中活席曾被致死及持续 0.51 秒两路忽略。与统计页共判；全倒、仅保座仍可结束。|Gameplay/test_lifecycle_local_baseline.ps1|
|02-B #1134/#1158|phase1 先到不再堵住客机自绘胜利。六种顺序、修订、去重、指定重放与非胜利分流。|同上、Diagnostics/test_t3_p2_w16_02.ps1|
|02-C #3480|加载宽限内其他人进出不再退休原绑定。7.99/8/29.99/30 秒、矛盾同版、单条及批量姿态。|Session/test_roster_loading.ps1|
|02-D #3480|暂停中可进等待幽灵、更新账本；继续才还身、移位及解倒地键一次。错层、重放、离席与普通救援分测。|Gameplay/test_lifecycle_local_baseline.ps1|
|03-A #3481|销枪或满六发奖后断流不再释放相同缺口。未执行取消可回收；同参与者换绑可核对。永久失联、身份或上下文缺失不能推断已支付，保持未决至明确结算或楼层清理。|World/test_shrine_transactions.ps1|
|03-B #3481|同龛两次消费各抽样，重发不重掷；另测首单先完成、异席与战斗。|同上|
|04-B #3481、#710|保持同一席同一切点序号，15%/20%/30% 缺片可补齐，已收齐未安装可重试。换代、换绑、换层、切点变化不混拼；不据此解释旧 39 秒现场。|World/test_plan_710_currency_baseline_floor.ps1、Gameplay/test_t3_p3_w14_07.ps1、Networking/test_t3_p2_w6_12.ps1|
|03-C #3481|旧整数加百分位无法表示负值或原值精度。`0x34` 从 124 改为 128 字节，末尾独立 float32；握手、0x35、整数黑化和 Mimic 不变。主客交换、邪恶膛室、非有限数及旧包拒绝。|World/test_room_reward_curse.ps1、Networking/contracts/test_stage3_4_vitals_packet.ps1、Session/test_m6_admission.ps1|
|05-C #3482|拒抓后 Closed 不再回写旧输入。专属输入覆盖；模拟竞争写者、取消、清场、协程及普通传送。|Gameplay/test_grip_master_input.ps1|
|05-B #3482|点线、路径刀具、电毒环境伤害以当前有效救援锚为中心，异层、失联、迁锚、换席与复活分测。|World/test_environment_rescue.ps1|
|05-A #3482|1 秒周期墙炮受保护 3.2 秒后不再连帧补射；原版更新路径、非 Timer、挑战和 Beam 对照。|同上|
|05-D #3482|预瞄后进入保护区，击退与伤害分开。主客队列从 1/0 到 1/1；重复、定身、无接触不扩散。未证实际扣血。|同上|

准入 `0.415.0 / compat415 / wire255`，各端同更，414 与 415 双向拒绝。门禁使用 `BuildOnly`、Harmony 元数据、Core、Stage1.6、Stage6.16 和 `Affected -MaxParallel 1`，外部原版投影输入见[实验室说明](../../etg-test-lab/README.md)。

全域基线 723 PASS / 13 FAIL / 60 未准入。旧失败：Diagnostics R33B，Gameplay shot-body、R27A、R39A、Stage1.5、F1、Q2，Networking restored P3B-07、W17-07，Session J3，World restored W2-01、G2 config、R34A。原脚本不改，旧版本断言仍冻结。另有非默认 BossRush 投影两败与 AssocHandoff 的 MotionHistory.Delay 缺失，不记通过。

首次集成 `780b9f868`：构建、Harmony 2691 对（0 错 0 警告）、Core 11/11、安装边 485、路径 982 无差。Affected 726 PASS / 15 FAIL / 60 未准入。两项新增失败：跨会话金币夹具未建 originBinding，补投影后单跑通过；R12-C 首次暖路径分配 1816 字节且活动债务断言失败，原样在三个独占临时目录单跑均 186 项、零分配，首败原因未定。保留旧失败，最终候选另跑门禁并在关联票登记。
