# 2026-10-06 新会话接续

本文件记录交接时的事实，不是验收通过报告。用户要求提供新会话Goal提示词后暂停来源会话。
来源会话：`01a10c6d-6ab3-7b01-a7f2-620d44371d02`。
更早来源`01a10755-7496-7b92-96a6-6580971ee009`也已暂停，不恢复这两个旧Goal。

## 交接时用户最新纠正

用户再次指出水桶已验收，不应继续测试水桶。此前Mainline仍带WaterFixture且会执行
天然桶/壁炉检查，已完成项目再次阻断换层验证，是测试范围未及时调整。
**水桶/灭火任务保持关闭，不安排水桶专项复测。此要求覆盖下面历史批次参数与待跑计划。**
新会话不要直接启动旧冻结剩余的Mainline/Direct：
先从Mainline移除受控水桶专项及天然桶/壁炉检查绕路，避免它们阻断换层/救援；
依已有结构做最小必要的夹具调整和离线验证，再为调整后的批次重新冻结。
不能只去掉WaterFixture参数就假定天然桶分支也消失，须核对实际调用。
Abbey必需的原生入口前置仍不可伪造，但不是重开或反复专项验收水桶的理由。
保持换层优先、Boss同步随后，不因本次水桶失败继续扩展水桶调查。

## 目标与权威

- 项目根：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`。
- 完成`GOAL.md`全部仍适用的开放要求，而不是只完成下一轮测试、五层或Boss Rush。
- 当前83项稳定ID，12关闭、71开放（含按用户要求停止研究的SAFE-01）。
  SAFE-01保持停止研究，授权变化不等于隔离PASS；不要因字面“所有开放项”重新开展隔离研究。
- `GOAL.md`第3节与`GOAL_HISTORY_2026-10-06_before_priority_cleanup.md`第3节配套细则共同定义范围；
  当前用户修订优先，旧快照的状态、顺序和“下一轮”不是现行指令。
- 冰下移动、桶与灭火、时间、翻桌方向、Meduzi奖励等用户明确验收项保持关闭；
  完成一项及时同步总账和`tests/goal-audit.json`，不得无限等待扩展回归。
- 换层优先，其次Boss同步与Boss Rush专项，其余隐藏层、老国王、NPC、特殊敌人、
  统计、性能、真实网络及所有历史反馈不得遗漏。Boss Rush统一入口尚未实现，不能杜撰参数；
  实现后更新`docs/test-scripts-guide.md`。

## 必读

1. `G:\SteamLibrary\steamapps\common\Enter the Gungeon\AGENTS.md`。
2. `C:\Users\17559\AppData\Roaming\orca\codex-runtime-home\home-bili\attachments\8402270c-e9a6-4df1-b1e2-dad975479f5e\pasted-text-1.txt`。
3. `C:\Users\17559\.codex-bili\attachments\a2a631f9-1714-433e-b72d-8625a7185e99\pasted-text-1.txt`。
4. 当前`GOAL.md`、配套细则、`tests/goal-audit.json`和本文件。
5. `docs/fullrun-coop-water-20261005.md`最新补记、
   `docs/pi-floor-loading-review-20261005.md`、`docs/floor-transition-window-20261006.md`、
   `docs/weak-network-revival-20261006.md`、`docs/door-state-preload-20261006.md`、
   `docs/test-scripts-guide.md`。

## 最新实际断点

`GOAL.md`第1.0节仍是第63/64轮及候选待冻结时点，尚未补入下述65/66结果。
本文件只新增交接事实，没有追改本批冻结文件。新会话先核对现存结果与身份，再接续。

- 第63轮`build/real-play-20261006-141359-008`：Weak80第三层客机战后救援恢复控制超时。
  捕获的提交input402887/revision9311/phase4与恢复input402890/revision9312/phase5都已转发，
  恢复先到；当前源码离线回放证明只认瞬时phase4会丢失本地复活。
  LOG1005-08因此重开，不是仅因扩展未测撤销旧结论。
- 第64轮`build/real-play-20261006-143759-586`：同冻结Direct普通五层PASS，
  四次原生换层、四项救援、双端各五次Boss实际离场及终局宝箱直接联机结算。
  不等于加载历史卡死已修复或全部83项通过。
- 第65轮`build/real-play-20261006-153521-733`：当前候选Abbey/Direct FAIL，
  `FULLRUN Abbey route requires actual fireplace passage`。
  A/realplay.log在222.06秒/frame15530记录原桶-106316被原生AIActor弹丸碰撞并Break；
  原生栈为MinorBreakable.OnPreCollision，经PhysicsEngine。未执行两锁、下水道、老国王验收。
  四个所属进程已清理，正式五文件未变。
- **第66轮`build/real-play-20261006-154228-367`已结束FAIL，不在运行。**
  result.json实际为Mainline/Weak80、5层、2角色、seed892748981。
  即便Mainline也实际走到天然桶转向检查，不能把本轮改写成Abbey。
  原错：`PROBE_FAILED A: FAIL combat progression incomplete; FAIL System.InvalidOperationException: FULLRUN original barrel survives turn in current world`，
  栈为`RealPlayProbe+<TurnFullRunFireplaceBarrel>d__114.MoveNext`后`<Start>d__a.MoveNext`。
  B在227.17秒也失败；转向中的确切破坏来源尚未审查，不套用65轮原因。
  尚未覆盖候选修复后的指定救援及隐藏路线；不要关闭LOG1005-08或加载任务。
- 第66轮旧exec session32813已退出1，A31376/B1512均已退出；
  `process-finalization.json`四个GAME/CAPTURE disposed=true、failures=[]。
  交接前查询无EtG/EtgmWindowCapture。不要恢复旧session或重复清理无关PID。
  `network-result.json`：datagram Weak80 delivered53067/drops1029/duplicates499，
  pending0->0、disposed=true、failure空、cleanup.failures=[]。
  `formal-files-after.json`五文件unchanged=true。
  存档审计readOnly=true/error空/changed0/missing8/added8/metadataChanged3，
  保留FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、FORMAL_SAVE_METADATA_CHANGED，不声称隔离PASS。
  体验报告：`experience-20261006-154721-074`。
- 当前三场景批次的Mainline/Direct尚未执行。旧待跑计划被上方最新用户纠正覆盖，
  不照抄带水桶的配置重跑。来源会话按用户要求交接，不再启动下一轮。

## 当前候选与冻结

- build/EtgMultiplayerMod.dll：
  `D4553611AC7230A3F7ED752446494C3A2E55A12110EE4E9B720A9C2BBF127575`。
  tests/goal-audit.json已记录此审查身份；未部署正式插件。
- 正式`G:\SteamLibrary\steamapps\common\Enter the Gungeon\BepInEx\plugins\EtgMultiplayerMod.dll`：
  `83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`，交接前再次核验。
- 冻结：`build/floor-network-batch-20261006-153145-323`，
  source-manifest.json有1245项，save-input-manifest.json有70项；
  第66轮启动前源码及快照全部验证一致。启动后未编辑这些冻结输入。
- batch-config.json保存真实参数及Mainline-Weak80/Mainline-Direct/Abbey-Direct三场景，
  通过已有`tests/run_real_play_probe.ps1`调用，不另建游戏运行器。
  固定Mainline/Abbey、FloorCount5、RoleCount2、WaterFixture、seed/networkSeed892748981，
  PrimaryDisplay、GenerationTrace、PerfCounters、bounded/source/single/glcore/room/productclock/window、
  TimeoutSeconds1800、LaunchGame、UserAuthorizedLive。
  原存档`build/real-play-20261005-091831-873/real-save-backup`。
  以上是历史已执行批次参数，不是新批指令。移除Mainline水桶检查后须新建冻结，
  不能覆盖旧manifest冒充同批。
- 当前修复：Lifecycle接受同一身份/死亡次数/楼层的持久复活提交证据（phase4/5/0），
  保留本地下倒、场景准备、原生成功重试和幂等；45检查/12变异及相邻12检查PASS。
- DoorLock加入结构场景门禁、最新状态有界重放、换层清理；59检查/18变异PASS，
  相邻环境51检查及原生IL116检查PASS。原生引用构建通过，不是原生运行验收。
  门禁不依赖玩家可输入，加载完成但倒地/对话的主机仍可服务门锁。
  门锁反例不是旧加载卡死根因证明。
- Weak80全datagram故障注入默认关闭；80ms延迟、30ms抖动、2%丢包、1%重复。
  不能拿旧maxProtocol64解析器冒充当前revision104覆盖。
  分阶段FLOOR-TRANSITION日志中的dispatch是分发计数，不是原生应用次数。

## 结算审计的新事实

- 第64轮A/B settlement-stats.tsv字节一致，实际截图已查看，显示主客击杀113/63，
  伤害9550.3/5996，Boss伤害5537.6/4063.5，死亡与救援各2；没有可见重叠。
  仍不能代关END02完整库存、事件、房间账及重复交互验收。
- `build/inspect-round64-death-receipts.ps1`已改为保留同一key全部记录，非冻结运行输入。
  旧报告`build/real-play-20261006-143759-586/death-receipt-analysis.json`保留，
  其中覆盖早期记录导致的归属不符是分析器错误，不是已证UI错误。
  新报告`death-receipt-analysis-preserved.json`：187个死亡记录、190个房间死亡记录，
  两者unique key都187；mismatches=[]、unparsed=[]，仍因三条重复记录passed=false。
- 三个重复key：floor4/-674014、-673860、-673816。
  早期有observed=True及主客身份，14:58:28再次写observed=False/空身份。
  176个归属死亡=主113/客63，11个无归属；归属房间击杀与Boss击杀6/2均匹配结算。
  所以已证重复的是聚合房间记账，不是主客UI击杀少3。
- 当前RecordEnemyRoomDeath只靠EnemyState.roomDeathRecorded去重；
  OnEnemyEnabled可为不在字典中的相同actor建新状态，死亡扫尾会移除旧状态。
  原生重新启用尸体导致再登记只是待验证机制，未取得实际OnEnable因果日志，勿写成根因。
  已有tests/test_room_damage_accounting.ps1及RoomDamageAccountingTests.cs可复用，
  本次尚未增补状态重建反例或修改统计产品。继续时不要重做已完成的全83源码盘点。

## 执行纪律

- PowerShell 7且login=false：
  `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`。
  不传sandbox_permissions字段。CodeGraph优先；确实过时/未索引再直接读，不重建索引。
  手工编辑apply_patch，保留用户和其它工作者改动。
- 普通原生游玩主验收；集中修复、离线反例/回归/变异、冻结后批量实机。
  已授权测试所需存档变化并保留备份审计，无需重复询问，不部署正式插件、不恢复隔离研究。
- 显式PrimaryDisplay，不抢焦点/全局键鼠，整房视野和原生过场；
  不传送/强杀/强开门/强制ready/直接换层/伪造结算，不删危险弹幕或关闭原生伤害凑通过。
- 指定倒地前HP>1才降1，由Boss实际击倒；原生救援且控制恢复后可恢复100HP。
  施救盾仅在救援阶段，提交/中止/异常/世界或实例变化清理原HealthHaver；
  不改护甲及产品救援3秒/半径2.5/中断规则。
- 天然桶、徽章、祭坛等隐藏前置不能生成替代。原用户验收桶功能仍保持关闭，
  新失败需区分原生危险、夹具路线与产品缺陷，不能因为路线未覆盖自动撤销验收。
- 只管理本轮有所有权证据的进程；pi由用户管理，不轮询。新OMP按AGENTS实际开工验证，
  先加载orca-cli/orchestration指南，input_accepted不是执行，accepted settlement后回收。
- 更新单一当前断点和分项状态，详证追加专项文件，保留历史失败。
  工具或单次运行失败需查证并推进，不把“记录了问题”“编译通过”“五层通过”当整体完成。
  全部仍适用要求具备匹配范围实证后才完成新Goal；不继承旧token预算。
