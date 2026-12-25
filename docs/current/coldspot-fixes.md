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

首次集成 `780b9f868`：构建、Harmony 2691 对（0 错 0 警告）、Core 11/11、安装边 485、路径 982 无差。Affected 726 PASS / 15 FAIL / 60 未准入。两项新增失败：跨会话金币夹具未建 originBinding，补投影后单跑通过；R12-C 首次暖路径分配 1816 字节且活动债务断言失败，原样在三个独占临时目录单跑均 186 项、零分配，首败原因未定。

第一波合入 `886ff21d5`：上述五道门重新通过。129 个变更路径串行 Affected 728 PASS / 13 FAIL / 60 未准入，退出 1。基线 723 个通过项和新增 5 个入口全过，含 R12-B、R12-C 和跨会话金币。未改旧失败脚本；R27A 先停在 414 断言，未走到原编译错误，R34A 在原失败外另报 revision。#3480–82 按离线范围关闭，#2260、#1134、#1158 不补勾，#710 仍开放。

## 第二波：矿车、地图与敌人快照

基线 `886ff21d5`，初次补登记 `bca24e7b2`，合入架构一波 `091b56828` 后的代码候选 `94aa02ed7`。保持 0.415.0 / compat415 / wire255。以下均为离线 E4，未启动游戏、部署或使用 WINDOW；01-A/B、03-D、04-D 不改。矿车和地图投影用 `ETGM_DECOMPILED_ROOT`，拖拽双序另需 `ETGM_BEPINEX_CORE`，临时输出各自独占。

|编号及关联|修前反例 → 修后正负控|离线入口（`etg-test-lab/offline/` 下）|
|---|---|---|
|06-B #3487|客机报位 24 次，幽灵房主回发 0→24；3.01 秒司机仍在。短倒复活、乘客倒地、真断流 3.00/3.01 秒和结算另测。|Session/test_minecart_session_prefix.ps1|
|06-F #3487/#2283|末车停泊 1→3 次，首包丢失后 0.16/0.37 秒同序同位补发；另车晚启、重复离车、1.5 秒前后、基线重放与同车重上取消。|同上、Networking/restored/test_minecart_wire_alloc.ps1|
|06-A #3487|NoMovement 进不了通用交互。真实默认绑定和输入沿投影：房主 E 本地移除、客机 Action1 单发 0x8C；司机留座，免坑和双向碰撞归还。长按、菜单、地图、接任驾驶不误离车。|同上矿车入口|
|06-C #3487|菜单导航与确认曾令直轨速度 2→2.3、6→6.3 并下车；个人暂停只截本地骑手，修后与零输入同为 1.92、6。保留 UI 动作，其他骑手、未暂停及真暂停对照。|同上矿车入口|
|06-E #3488/#2359|房主副座原放行原生点传。主客共用乘员表，驾驶/副座都不放行，步行及移除席位后放行；不否决其他人。|World/test_plan_2359_f3_map_teleport.ps1、Session/test_stage2_3_map_teleport_admission.ps1|
|06-D #3488/#2359|30 帧持按、应答延后两帧：30 请求、28 过期→1 请求、第 2 帧执行、无过期。0.5 秒重试、六发、松手末包、换目标、换层和到达另测。|同上 F3、World/test_map_teleport_request.ps1、World/test_map_teleport_arrival_rules.ps1|
|06-G #3488|底栏直松或原地按住再跨区松手，原先不丢弃且房主进原生或客机发 0xA2。松手也按原阈值采样；可丢一次、不可丢零次，均不传送。普通三帧拖动、底栏点击、后续地图点击、首命中身份及否决对照。|Presentation/test_minimap_dock_drag_selection.ps1（独立）|
|04-C #3489|同一慢席，4 怪直连 1/30 秒、双栈 1/120→1/30。四档边界 6/7/14/15、压力解除、超时及未分配席、纯 UDP 和丢失保持期另测。只证选频。|Networking/test_enemy_snapshot_delivery.ps1（Rate）|
|04-A #3489/#412|三席小包由 1A→11→10 改为 1A→10→11。按提交顺序投递，无补位时首次特效 X=1→3；大包直发和同槽合帧均为 3。补位提前为 4、迟到只改后续位置；拒发席不记受理，另两席正常。重复移除与迟到快照不重开碰撞。|同上（Terminal）、Networking/test_t3_p3_w16_09.ps1、Gameplay/test_state_frame_coalesce.ps1|

边界：矿车用模拟设备、原版骑手输入片段及物理替身；地图用原生释放条件和 Harmony 挂钩，不是 Unity 协程或实体设备。死亡用已采样记录、生产编码/世界广播/合帧/墓碑与首次特效入参，模拟传输、补位位置和表现调度；不保证跨通道网络到达顺序，拒发席无补位仍为旧位置。

独立拖拽：原 #3479 基线 `drag-first`、`select-first` 均过；扩展松手反例两序各失败 6 例，修后两序均过。不将独立结果抵扣统一套件的未准入。Steam 假桥 Adapter 基线与候选均 70 过、A44/A69 两败（旧未知操作码断言），A45 拥塞通过；Fixture 自检 14 过不代替产品。

首次集成 `9cb04ac06`：Core 10/11，Stage1.6 新挂点未登记导致缺 10、多 11。补登记后 BuildOnly 通过，Harmony 2692 对（0 错 0 警告），Core 11/11，Stage1.6 有序 2505 行、安装边 485，Stage6.16 路径 982，缺/多均 0/0。矿车 125、F3 363、发送 219、合帧 535 及新增快照入口两组单跑通过。

合并后相对 `091b56828` 共 19 个文件：矿车、地图与敌人快照 6 个产品文件，9 个专项脚本及夹具、Stage1.6 挂点和离线清单，另含本台账与当前状态。保留双方登记；`World/test_track_k5_state.ps1` 仅退役 MapTeleport 旧方法全文比对，保留状态归属、运行时和负控，单跑 96 项通过。BuildOnly、Core 11/11、Harmony 2692 对（0 错 0 警告）、Stage1.6 有序 2505 行及 485 条安装边、Stage6.16 路径 981（缺/多 0/0）通过。独立 Adapter 仍为 70 过、A44/A69 两败。

Affected 按 19 路径选出 805 项。原运行中断前 678 过、60 未准入，无尾部汇总。仅补跑缺少的 67 项：58 过，另 9 项在 GBK 子进程中解析或计数失败（C4、C1、I4、K5、K7、M4、M6、V8-R4、W1），原脚本在 UTF-8 下复核均通过。按唯一入口合计 745 PASS / 60 BLOCKED / 0 FAIL / 0 TIMEOUT，无漏项；不是一次完整运行或全部通过。#2283、#412、#2359 不补勾。
