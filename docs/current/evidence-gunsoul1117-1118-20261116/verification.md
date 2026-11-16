# 枪魂恢复集成验证

refs #1117 refs #1118，集成 PR #1133。仅源码、离线 CLR、明确原生端点替身及编译证据；没有执行游戏、Unity、Steam、发布或正式部署。两票保持 `当前进度：已勾 0/4（本轮 +0）`，未使用 WINDOW，N/T 不适用。

## 基线、范围与判据

本轮从集成分支 `bb66e1c8` 继续。`4e3ee06f` 修复在线与 journal 等待/收尾并加入第一批证据；`84d99a9f` 正常合并 main `0bdd6c6c`，保教程、链电与 LifeOrb。`9ce6071b` 加世界夹具，`6469e12a` 加私人夹具；`528a6fe5` 修live接续和原实例回收，`87124b93` 合并main `fe17b23f` 的390范围伤害。主线已占312，候选统一兼容号313、插件0.313.0、wire255、CJ16/HCP15；不以最新提交替代产品接受判定。

验收范围为真实方法的可执行控制流：未选中的枪魂等待者能完成同步；选中者在原生复活与落地结束前不提交；同tick较晚队友结果决定最终位置；管理态和保护在匹配回执后正确交接；真实历史writer可读；世界分片/拓扑/回放门槛成立；私人魂堆/篝火恢复不重复且可被原生取回。它们不能代替整票实机验收。

工作树四个原有未提交文件属于 #1135，未纳入本轮提交：Lifecycle、TeamSettlement、RevivalReceiptTests 及对应 runner。最终候选编译须使用明确提交的源码导出；工作树组合编译另列。

## 已修问题

1. 无本人复活结果的 waiting 玩家原会永远等结果；主机只选一个等待者，其他等待者应保倒地/枪魂资格并完成世界同步。online 改由未消费的本人结果决定是否执行复活；journal 去除无本人结果早退，保世界历史与拓扑门槛。
2. 本人完成后原先仍 `localDowned`、倒地保护归属和死亡 vitals，可能被其他结果重新变鬼或普通救援移回死亡锚点。现在交接真实原生生命/甲与存活 flags、清倒地资格及尸体、递增报告序号；保护保存值来自原归属玩家，匹配 phase3 才解除。没有增加第二次 heal 或普通救援入口。
3. 本人seq5完成同tick又有队友seq6时，原 `ownRevivalHandled` 抑制了最新落点；现排除的仅为已由本人helper应用的那个结果。
4. 独立私人测试复现：实际 `UnregisterPickup` 留下已领取489实例的退役标记，原生掉魂堆保留同实例，取回时 `FilterEquipmentPickup` 拒绝它，但魂堆仍返币并消耗。成功掉入私人堆后移除该实例旧退役标记；没有绕过通用拾取过滤。
5. 阶段中断接续：旧 prepared 字段只写不读，helper 会再次调用已由live phase1执行过的 Continue/FullHeal；phase2已有落地时亦可能重复启动。现在复用同一复活/落地包装器，独立结果准备与落地启动，保正常live完成顺序。真实入口与Hello专项通过。
6. 独核发现phase1/2断线仍保旧plan，主Tick提前返回跳过Hello，清slot后又无法继续live，导致重连停滞。手动/Sockets共用reset与超时DropConnection在清slot前交给现有Begin，保个人tracker、解除旧plan/暂停。真实reset/drop入口与Hello四场景通过；删交接行负控均命中。
7. live复用绕过普通RestoreCoopPlayerNative后，原生Resurrect先清ghost shader flag再置IsGhost=false的第一次清零被网络幽灵prefix改回1，恢复者会残留灰色幽灵外观。已在resurrection完成、结果首次安装时直接清flag0；真实prefix/IsNetworkGhost抽取测试与删除负控通过，不代像素。

## 已执行结果

下表目录均在 `%TEMP%`。检查数是夹具断言，不是功能完成率。负控列的失败是预期目标失败；所有有效负控均编译成功且无基础设施异常。

| 范围 | 结果 | 输出目录尾名 |
|---|---|---|
| online第一轮修正 | 6场景11检查0失败 | etgm-gunsoul-online-r2-none-637940cdc5f6439fa1ead9b5807c7ec9 |
| 同tick较晚结果旧逻辑负控 | 11检查1目标失败 | etgm-gunsoul-online-r2-old-result-def6189ca7204c75afb876ce852f2871 |
| 无本人结果永等负控 | 11检查2目标失败 | etgm-gunsoul-online-r2-unselected-wait-e1215a3018d54da0b1030d9542f53ceb |
| 保留倒地状态负控 | 11检查2目标失败 | etgm-gunsoul-online-r2-downed-retained-6746cb2481d74ef3bacaf055f2a46582 |
| 死亡vitals负控 | 12检查2目标失败 | etgm-gunsoul-online-r3-stale-vitals-4174df2bb42a4c39b3c522a3a70913d8 |
| waiting错误决定本人恢复负控 | 13检查1目标失败 | etgm-gunsoul-online-r4-waiting-gated-551e4ef43395403e8ed17f9b0f91142b |
| online含真实保护/ACK方法 | 8场景18检查0失败 | etgm-gunsoul-online-ack-684cd28016a34999a5cea8b56030c72d |
| 丢失保护基线负控 | 18检查2目标失败 | etgm-gunsoul-online-protection-2ee954aff5744b7499de100f0b6f36d6 |
| 复活helper与真实迭代包装器 | 11场景69检查0失败 | etgm-gunsoul-revival-none-e7bafa74cd2d4efc8021c6cddc842bed |
| 删除落地完成门负控 | 45检查5目标失败 | etgm-gunsoul-revival-revival-early-6e9d9df7465145449f95bbe051ee5274 |
| 世界接收/回放 | 8场景86检查0失败 | etgm-gunsoul-world-none-df9a52f4a2974bad84559ea85f7fd10b |
| 回放yield提前提交负控 | 71检查4目标失败 | etgm-gunsoul-world-replay-early-4dcb24b02c674dea974c5e7624ed1f70 |
| live→history重复重置负控 | 83检查1目标失败 | etgm-gunsoul-world-live-reapply-5f7666875e7b4d0daec93c1f09c8d933 |
| 绕拓扑cut负控 | 79检查2目标失败 | etgm-gunsoul-world-topology-bypass-2e3c294ee4524ff4a53cf620d725e3a5 |
| 退役伪造个人结果负控 | 81检查1目标失败 | etgm-gunsoul-world-retirement-result-37c5e4e0cc9e48b8b9e19ea98b650ccd |
| CJ16/真实CJ12/13/14 writer | 10场景171检查0失败 | etgm-npc-gunsling-task-run-7704428683be4bfcb22f7415c5b10891 |
| GunSoul tail丢失负控 | 154检查9目标失败 | etgm-npc-gunsling-task-run-070aa7885e79450d850399345bece88c |
| 旧writer EOF兼容丢失负控 | 126检查4目标失败 | etgm-npc-gunsling-task-run-91d75ac04d054a8190938c81dcc491f8 |
| CJ13拒绝负控 | 156检查2目标失败 | etgm-npc-gunsling-task-run-35d11ab8bf8a4602b6bed1005828ee8a |
| CJ14拒绝负控 | 144检查4目标失败 | etgm-npc-gunsling-task-run-89d8acbd8174467db29032d761cd879b |
| 空GSK段省略负控 | 139检查6目标失败 | etgm-npc-gunsling-task-run-ce10d1d5cc03422cbf8acee7927712b0 |
| Ox段丢失负控最终 | 88检查12目标失败 | etgm-npc-gunsling-task-run-059560a77e024ad59ae98e9aefed9eeb |
| Clone位丢失负控 | 166检查7目标失败 | etgm-npc-gunsling-task-run-ea27efde0ced4e2e844f741e5e8199c0 |
| 存档槽（并行重核） | 44检查0失败 | etgm-saveslot-main-3fd5b0e73e45484faa02214079599de2 |
| 商店All含枪魂codec/握手 | 31场景182检查0失败 | etgm-npc-shop-recovery-2882d0b046bf4ac1866470aea8ed6150 |
| Bello首帧事件负控 | 30检查6目标失败 | etgm-npc-shop-recovery-ebdae088da7f44f285c881b00bc6f459 |
| 普通店主SetFrame事件负控 | 30检查4目标失败 | etgm-npc-shop-recovery-0b6b8dba08a8461cb441272b915bd92e |
| journal无本人结果永等负控 | 33检查3目标失败 | etgm-npc-shop-recovery-10cb2ac68fc2495eac1fcb571674cf14 |
| 私人原实例取回修前 | 1场景5检查1真实失败 | etgm-gunsoul-personal-world-retired-before-bc044e4fbd9a4c2d93e89740e942c562 |
| 私人修后初轮组合 | 6场景38检查1失败，销毁绑定待定因 | etgm-gunsoul-personal-world-final-31bf025b570e4a27b82d11106495f63d |
| live接续与原helper组合 | 17场景136检查0失败（含原69） | etgm-gunsoul-revival-live-none-00a1a9ac859b458f88d5c6eb2cc41229 |
| live组合取消落地等待负控 | 84检查10目标失败 | etgm-gunsoul-revival-live-revival-early-2c97ed3f1d154d1ca80fb09e30b63580 |
| live参数误判新attempt负控 | 93检查6目标失败 | etgm-gunsoul-revival-live-live-saved-mismatch-25131e7312d346e595fc2338f6f707d3 |
| live落地包装丢失负控 | 113检查3目标失败 | etgm-gunsoul-revival-live-live-wrapper-lost-d9dcd564e2f744cfb0c1ab2f165998e6 |
| live已有落地跳过结果准备负控 | 116检查3目标失败 | etgm-gunsoul-revival-live-live-result-skipped-df8d4865cd4e45b2955ca989caaa0229 |
| 重复结果准备负控 | 116检查4目标失败 | etgm-gunsoul-revival-live-result-repeated-62f8fdc65a97490bb9b852ff382d2806 |
| 私人物件修订组合 | 6场景41检查0失败 | etgm-gunsoul-personal-world-r2-5e8a9f868daf4199bbdaed47894c82b3 |
| 私人误用网络slot负控修订 | 13检查3目标失败 | etgm-gunsoul-personal-world-r2-player-index-21d4e4743038460194628e29f4a99fba |
| 私人拾取后漏持久化负控 | 13检查2目标失败 | etgm-gunsoul-personal-world-r2-pickup-persist-c463e0ebe2384e519485f475d20bacfc |
| 延迟魂堆漏保存负控 | 8检查1目标失败 | etgm-gunsoul-personal-world-pending-capture-83f32c851ec747c28e23433a3839d335 |
| 旧篝火覆盖LATEST负控 | 9检查1目标失败 | etgm-gunsoul-personal-world-latest-overwrite-91ddbbb423054aeab2c6a653640e6395 |
| 最终helper/live/断线/ghost组合 | 23场景216检查0失败 | etgm-gunsoul-revival-final-none-94028aa50aad4d75b7acc9528bbb60b9 |
| 最终取消落地完成门负控 | 206检查2目标失败 | etgm-gunsoul-revival-final-ghost-68fa617c3e4741bcbc393ecc257c11d9 |
| 最终reset旧plan负控 | 192检查2目标失败 | etgm-gunsoul-final-reset-plan-retained-0c30ec58962d4eed87c59ada83e24e3c |
| 最终超时旧plan负控 | 192检查2目标失败 | etgm-gunsoul-final-drop-plan-retained-026f01cdcc0e4e7ca9f7f76df4f919e5 |
| 邻接广播流回归 | 19检查0失败 | etgm-gunsoul-neighbor-streams-db08bc252a5f48ae92da6665b4b21231 |
| 合并后真实schema重核 | 10场景171检查0失败 | etgm-npc-gunsling-task-run-6ffaf095c33c4cf79be8b36b9d611b5d |
| 合并后商店重核 | 31场景182检查0失败 | etgm-npc-shop-recovery-8f77300aa7f74215b9578c8ecc527fe9 |

实际历史writer：CJ12=`6560220d`，监牢CJ13=`8eb412c9`，Gunsling CJ14=`67600025`（含其独立旧空task writer），CJ15=`77204643`用于明确拒绝。当前不是任意同号候选的通配兼容；旧Ox分支CJ13将Ox紧接监牢，不能据上述三版结果声称可读。HCP15 framing接受、真实HCP14 framing拒绝；商店套件另执行非空HCP15个人枪魂与shop/trade共存。存档槽改头检查只证明framing，历史payload证据来自schema夹具。

## 证据边界与纠错

- online抽取真实Tick、Complete、Protect、Release与ACK handler。helper/world Tick仍是窄桩，发送只收字节，Persist只计调用，health/输入锁为端点数据。独立helper执行真实Prepare/Postfix/Current/Clear/Commit、两种包装器，原生Continue与FallSpawn每次yield由明确端点产生；不声称真实动画或FullHeal内部行为已执行。两套局部夹具不是联合原生运行。
- 世界夹具使用真实完整wire codec、接收、房间就绪、Tick、Replay及retirement。native房间reset仅计调用，不代房间实际生成、AI过滤、宝箱终态、host receipt或Steam收发。
- 私人夹具抽取真实Capture/Queue/Tick/拾取过滤和实际反编译DropPile/DropPassive/Acquire/Pile/ExtraLife/Passive方法，经真实Harmony执行。Unity存储/场景/Instantiate/Destroy/房间/物理/渲染是替身；Persist只实际Capture枪魂，不代完整inventory/wallet落盘。
- 私人初轮销毁FAIL来自错误替身判等：任意两个destroyed对象被当成相等，使旧记录误命中Contains。按实际Unity程序集的引用判等修订，并添加对象身份断言；直接Pickup后检查仍注册，再执行真实OnDestroy清除，避免Interact提前注销掩盖路径。旧38/1保留，修订41/0另记；未以修改产品掩盖此测试缺陷。
- 商店runner本来已提取真实tk2d六成员，早先“方法不存在”的判断错误。Bello保存路径本就重启idle；旧frame1断言错误，改为idle/frame0/time0并在第一帧放真实事件，检恢复不触发。普通店主另测clipTime1.5/frame1与playing true/false。产品原 `clipTime / clip.fps` 正确，误加fps/Max修改已撤回，未列产品修复。
- schema首版166/0；Ox负控直接从已错位偏移读取导致3个异常，下一版仍有1个短payload异常。现先检查Ox tag与字段存在，再进入尾段观测，真实decoder仍执行并失败；原ERROR保留，不计为有效负控。
- 旧personal runner引用不存在的HostCheckpointCodec，`etgm-gunsoul-personal-final-084187f32d084cf5ab6a8f7395052c3f` 为NOT_RUN，已清scratch。旧reset夹具缺新增模块依赖仍BLOCKED，不用新局部套件改写旧结果。早期save-slot缺依赖/跨层缺FloorDescriptor失败保留。

## 编译、独核、清理

`84d99a9f` 的 `git archive HEAD src` 导出到全新TEMP后完整编译：517源、18引用、63PNG、0错103警告。输出 `etgm-gunsoul-final-build-fb650922fc7948d8a4481ef1576715c3`；工具对无Git导出目录报告sourceHead=null，因此提交关联来自明确导出命令，不声称工具另行确认提交身份。此前515源0错103警告是P1修前组合，不能代最终候选。新增live修复的工作树组合编译 `etgm-gunsoul-review-live-28ca3778112e46f2ba5f04c52864a6a6` 为517源0错103警告，包含未提交他人改动，只记组合编译。

纯候选 `577ead58`（含断线调度与ghost表现修复）经明确Git导出后完整编译518源、0错103警告，输出 `etgm-gunsoul-final313-build-7f1c4b3bacd740bc96744ba2b71e3b39`；夹具最终提交 `3726faa9` 用同一产品源码再编译 `etgm-gunsoul-final313b-build-c9767aff98a34a95bd864c80721f9e37`，同为518源、0错103警告。两次均不含他人未提交四文件。

协议同步10/0、版本牌42/0；313版本牌目录 `build/version-badge-20261116-141303-664`。独立审者确认online两个P1、live接续、原实例retired、断线调度与ghost表现修复成立；真实ACK保护交接成立、正常live Finish未改。

PR1133已合main `576edd89`，后置文档提交 `1d666788` 已同步main；合并时本地HEAD与origin/main一致。两票已按约定关闭、不补勾，关闭不等于实机通过。`git merge-tree origin/main HEAD` 无冲突；Gitea曾因WIP标题拒绝合并，去掉WIP后正常合入，不是手工绕过。

runner自清生成源码/EXE/复制依赖，保轻量日志；不触正式安装、游戏资源、存档或local。save-slot precheck/final生成物、四个已用完源码导出目录的集中清理及其路径/重解析点/所有权/活跃消费者核验命令被自动审批策略拒绝，原因为`blocked by policy`，没有更具体解释；没有绕过，保留为清理BLOCKED。只读盘点已核实目标都在TEMP、属`BUILTIN\Administrators`、无重解析点或活跃消费者，但未执行删除。`%TEMP%\etgm-gunsoul-old-22f652ba2ae54eeda532f10086bf59e3` 条件克隆仍在，用途已结束；同样待按所有者/祖先/解析点/消费者核验后删除，本轮不声称已完成清理或满足逐轮清理。
