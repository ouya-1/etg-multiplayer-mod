# SteamNetworkingSockets 迁移进度记录

- 日期：2026-09-27 起
- 实施方案：`multiplayer_mod/docs/SteamNetworkingSockets迁移实施方案_2026-09-27.md`
- 本文件按"小任务"粒度记录：完成内容 / 修改文件 / 验证结果 / 遇到的问题 / 下一步计划
- 状态标记：⬜ 未开始 ｜ 🔄 进行中 ｜ ✅ 完成 ｜ ⛔ 阻塞

---

## 当前状态（每批任务后回填）

### 2026-10-01 07:09 隔离证据补强，追加目标未完成

- 旧正式 Slot 哈希和插件哈希不覆盖 Steam 统计/成就/云写入，旧早期重定向字段也不足以证明首次读取隔离。不能将下文历史安全结论扩大至这些范围。
- 已实现仅测试进程的预加载阻断及实际 IL 自检，39 个写入口受控，首次存档路径有独立凭据；离线及两次双进程主菜单验证通过，详见 `docs/隔离测试安全补强_2026-10-01.md`。
- 带新隔离措施的五层复测已经开始，完整通关和当前构建的新响应对照仍未完成。没有部署正式插件，也没有重置账号状态。

### 2026-10-01 输入与呈现补测完成，生成队列优化完成本轮验收

- 新同版 ABBA 四轮真实 480 双账号、两层 R2 及完整输入/呈现观测通过，见 `docs/输入与远端呈现对照_2026-10-01.md`；报告 `build/next-round/response-ab-comparison-20261001.json`、`response-queue-comparison-20261001.json`。
- A 生成分片两基线均 1968、两候选均 300；可靠待发峰值基线 113964/105137 字节，候选 11158/11670。重复确认发送量和排队压力收益，不解释为网络毫秒降幅。
- 全部 512 个本地效果：瞄准同采样帧，移动/开火/翻滚下一帧，模式间不变。翻滚单轮毫秒尾值变差等波动保留。远端八组拟合均 75ms，误差/帧时无持续改善，未改插值，不宣称远端更顺。
- 可靠 lane 逐字节/顺序、无绕行、布局对账及重复结算检查均 PASS。调度 27/0、codec 10/0、准入 18/0、心跳 92/0 加两 mutation 负控、Python 81/0。准入脚本 PowerShell 7 加载器递归失败已保留并修复，产品规则不变。
- 当前安全复核 `build/next-round/response-final-safety-20261001.json`：正式存档集合及哈希、正式插件哈希未变；测试退出，用户 Steam/沙盒保留。未部署正式插件，不覆盖原生 311690、公网弱网、四账号或完整战斗通关。
- 原目标“至少一项真实收益及一致性、安全性证据”已达成；下列未完成记录均为历史停点，不代表全面多人验收完成。

### 2026-09-30 23:56 同版ABBA四轮真实对照通过，队列收益已重复

- 用户授权恢复沙盒并手动登录；沿用原映射，另建PowerShell7恢复配置，不改旧结果。沙盒ID `50afdec6-394e-4d10-9948-bf699d8e19e5` 保持登录。
- 同DLL、seed892748981、夹具源hash、存档源与窗口：legacy/bounded/bounded/legacy均通过两层R2及四lane真实投递审计。详见 `docs/生成调度真实对照_2026-09-30.md`，汇总 `build/next-round/latency-ab-comparison-20260930.json`。
- A可靠待发观测峰值：基线151076/139459字节，候选10479/18320；生成片数2136/2112降至324/300。明确重复队列占用收益，不换算为网络延迟。
- 帧时和层2等待并非全面改善；本地输入时延、远端呈现仍未直接验证，目标未完成。正式插件未部署，用户Steam/沙盒保留。

### 2026-09-30 23:16 生成发送候选：逐 Peer 游标与冷却，离线通过

- 实现 `Network/BoundedGenerationBroadcast`（默认 true），false 保留原算法用于回退/同版 A/B；真实接纳才推进，24片/0.1秒总预算分配，整轮冷却1秒，逐peer拥塞等待，snapshot/incarnation变更重置。协议、lane、布局/伤害/存档权威和本地输入路径不变。
- BuildOnly 成功，未部署；候选 SHA256 `F81C941B56FA19AE301E93B0F33FC6C0C56A3CF29A8F65AC65BFD51A0A1DFFC0`。基线源码已保存于 `build/next-round/generation-scheduler-baseline-20260930/src/`。
- 实际调度方法提取27/0（`build/genauthority-scheduler-20260930-231617-857/`），编解码10/0，候选DLL准入18/0，均非真实游戏验收。详情见 `docs/联机延迟证据分析_2026-09-30.md`。
- 未启动新游戏。下一步补对照runner模式记录与必要诊断，再重复同seed真实A/B；没有以离线通过宣称优化完成。

### 2026-09-30 联机响应目标接续：离线量化，尚未产品优化

- 完整读取当前交接/核验/评估与顶部进度，CodeGraph 优先核查心跳、generation 和布局屏障。详细结果见 `docs/联机延迟证据分析_2026-09-30.md`。
- 心跳为帧时钟应用回显、最近 stamp 匹配采样、0.3 平滑；150ms 回复限速，没有注释声称的新 stamp 判断。未调整 ping 数字。
- 策略轮原始捕获验证：两层 2184 片中唯一 75、重复 2109，重复完整报文 2493968 字节，A 输入与 B 输出均验证重组 SHA256。确认流量重复，尚未证明延迟因果或收益。
- 最大帧 2154.470/2271.932ms 均是启动第 2 帧；分组结果保留全部数据，不把 loading=False 误称战斗。
- 新增只读 `analyze_latency_capture.py` 和测试，原始证据不覆盖；当前产品实现与受控真实 A/B 尚未完成。不启动游戏、不部署插件、不触碰正式存档及用户 Steam/沙盒。

### 2026-09-30 21:23 接续 Claude 会话：策略模式配置漏传已修，真实双账号四 lane R2 PASS

- 接续会话 `0cbcd861-156f-4b5b-8733-5534b52e9b08`，读取交接及最新进度，并收取中断前后台结果。旧轮 `relay-20260930-204706-524764` 保留 **FAIL**：两层游戏 runner 退出0、两个 helper PASS，但协调器等待 `drained` 超时。根因是 `--preserve-policy` 只控制协调器，未写入 `host.json/join.json`，helper 实际仍在旧全可靠模式，两个结果均无 `policyTransport`。不把旧轮算作策略模式通过。
- `run_game_relay.py` 现在显式生成两端 `preservePolicy` 配置、按模式填写报告，并在游戏启动前检查双方策略账本是否与请求模式一致，防止再到收尾才发现模式不符。默认全可靠基线仍保留。增加配置序列化和 PowerShell 命令边界测试，Python 工具 **45 tests / 0 failures**；这是离线补充，不替代实跑。
- 遵守当前 PowerShell 7 约束：测试协调器不再硬编码 Windows PowerShell 5.1；主机使用已验证绝对路径，客体通过 `--guest-pwsh` 指定并先验证 major>=7，启动脚本也有版本拒绝检查，后台 helper 隐藏窗口。沙盒 PATH 未找到 pwsh，首次环境检查在启动游戏前失败；将主机已有便携 runtime 复制到原有只读 input 下的唯一目录 `pwsh7-20260930-212108`，未安装软件或扩大映射。客体运行 `C:\EtgmInput\pwsh7-20260930-212108\pwsh.exe` 版本检查退出0。复制的 pwsh.exe SHA256 为 `362A356CE7F0940EC74F73A8FC2C990A2CC24A38A11C90BBD8ECA947110AD139`；脚本通过 PowerShell 7 语法检查。
- **新轮完整 PASS**：`build/next-round/sandbox480-20260930-0915/output/relay-20260930-212151-854776/relay-run.json`；真实游戏 `build/real-play-20260930-212203-448/result.json`。两个隔离 EtG、两层、不同角色、R2、Steam gate 暂停/恢复、双端旁路违规0、Windows退出异常检查及资源清理通过。已读取双方 realplay 日志最终 PASS 和 B 的 `round2-floor2.png`，画面正常。
- 独立 capture audit：双方实际使用 lane `[0,1,2,3]`，可靠 lane 的计数/字节/hash和逐报顺序跨端完全一致，全部 FIN/ACK/drained 成立。剔除固定预检后，A 输入游戏6409报、Steam投递6048报/3103651字节；B 输入1947报、投递1929报/137583字节。差额361/18报是游戏 gate 主动暂停丢弃（helper pausedDrops362/19各含一个固定负对照）；本轮 SDK NoDelay 丢弃和已提交不可靠包未投递均0。因此验证了不可靠发送路径，但不是弱网丢包恢复验收。
- `productPolicyDeliveryVerified=true`、`realGameOverSteamVerified=true`；**`gameNativeSnsVerified=false`、`productVerified=false`** 保留。该轮是 R2 专项，不是自然战斗/Boss通关；也不覆盖311690原生大厅邀请、第二账号零售启动、公网SDR或四Steam账号。
- 时序观察：A/B SDK RTT 最大读数均0ms（160/158样本）；游戏 LINK RTT 中位数258/44ms、最大291/165ms（11/10样本）；最大帧2154.470/2271.932ms。A pendingReliable 峰184028字节，IPC backlog 峰479字节；B分别0/152字节。相对旧可靠模式不是受控同seed性能对照，**不宣称延迟优化完成**。大量生成权威消息仍走Control，本轮A可靠Control共2606649字节；下一步应拆分生成传输排队和主线程停顿的贡献，再评估分类/调度，不能直接改Bulk而忽视启动依赖。
- 未修改或部署正式插件，其 SHA256 仍为 `0ED782E6A7FD6B8946FA6A0B341E2A5555A52FEDFBA8124EE1F7CA47CBCFFE05`。本轮完成收尾，保留用户 Steam/沙盒和全部历史失败证据。

复跑同一测试包（自动生成新 runId，不覆盖旧结果）：

```powershell
py -3.13 multiplayer_mod/native/steamnet_bridge/tools/run_game_relay.py --sandbox-root multiplayer_mod/build/next-round/sandbox480-20260930-0915 --sandbox-id ad181fcf-c8e3-46cb-bc41-cd3c889a2fc6 --package multiplayer_mod/build/next-round/game-relay-20260930-204119-436896/package --live --game --preserve-policy --guest-pwsh C:\EtgmInput\pwsh7-20260930-212108\pwsh.exe
```


### 2026-09-30 用户转向先优化：评估已完成，暂停新测试；真实战斗已进入但未通关

- 用户要求参考`steam-roguelike-multiplayer.md`的以撒联机经验，并明确“先看看怎么优化，然后再测试”。已完整读取对比文档、核对现有产品策略/平滑/接收预算及Steam官方接口，写入 **`docs/联机手感优化评估_2026-09-30.md`**。这里只完成分析，尚未实施网络性能改动，未启动新A/B测试。
- 关键结论：产品发送边界已经按opcode审计表分四lane/可靠性并对Bulk背压，而测试`SteamGameRelay`全部使用单一Event/ReliableNoNagle。优先增加保留真实策略的测试relay，并同时处理分lane重组/drain/合法State丢失；不能只把一个flag换成不可靠后放宽旧验证器。随后才是IPC有界批处理、战斗主线程长帧、远端历史插值与换房同步点。不建议因2D/seed就把现有Unity Mod改全局锁步。
- 文档中的30Hz“减少延迟帧数”不等于减少毫秒延迟；`InitAuthentication`属于ISteamNetworkingSockets而非Utils（官方文档与本项目native bridge均核对）；关于以撒未公开细节保持推断边界，不当作已知实现照搬。
- 此前第三轮`relay-20260930-201433-713059` / `real-play-20260930-201446-855`仍在大厅FAIL；OnCollision已确认`A Hero Of Time`雕像，短侧步被原格子路径反复拉回。用户截图也明确左侧顶在雕像前。改为把实际碰撞框交给原生Pathfinder的cell validator，不删除物件、不传送。
- **最后一轮真实战斗** `relay-20260930-201801-077164` / `real-play-20260930-201811-829`：已正常步行绕开雕像、入地牢，双方实际清除两个原生战斗房间。主机64次射击、32次接触、10次换弹、12次翻滚、73次敌方发弹、8次原生死亡事件、移动283.12单位；游戏Steam gate通过且旁路违规0。`A/combat-live-6.png`已读取，确有原生敌人与弹幕，不是静态靶场。
- **整体仍FAIL**：第三房主机倒地，战斗统计floors=0/bossRooms=0/nativeTransitions=0；不称两层战斗通过。后续机器人需区分投射物与静态障碍，改善视线/避弹；倒地不等于已证实Steam断链。最后一轮已经收尾，无EtG/SteamGameRelay/SteamPairHost遗留进程，用户沙盒仍在运行。按用户新优先级不再启动游戏测试。



### 2026-09-30 战斗夹具实跑：大厅步行失败保留，正在修复真实避障

- `relay-20260930-200832-471520` / `real-play-20260930-200843-133`：整体FAIL，主机步行到大厅入口60秒超时；客机走到入口，但主机未进入第一层。combat-result明确floors/shots/contacts均0，不把开窗口或连通当作战斗通过。
- 增加原生寻路最后一个子格步行段，并新增每2秒当前位置/目标/路径/forcedInput日志后，`relay-20260930-201126-739823` / `real-play-20260930-201138-176`仍FAIL。新证据显示并非此次终点小数误差：A长期停在(37.5,28.7)，下一路点(37.5,29.5)，目标(38.0,57.4)，输入向上、override=false；B走相邻x=38.5路线成功到入口。
- 保留这两个失败，未回退为大厅传送。现增加基于实际移动停滞的局部侧步避障、原生OnCollision物体日志和前8次避障截图；不关闭碰撞、不改速度、不跳过步行断言。当前正在第三轮同480链路实跑，结果另记。



### 2026-09-30 20:00 真实双账号480游戏R2完整PASS；窗口修正、延迟分层与战斗模式

- **首个完整Steam游戏数据隧道R2 PASS**：`build/next-round/sandbox480-20260930-0915/output/relay-20260930-193525-125956/relay-run.json`，对应 `build/real-play-20260930-193536-562/result.json`。两个真实EtG、两层、Hunter/Convict、R2、真实Steam gate暂停/恢复、旁路违规0、Windows退出检查完成、正式存档/插件保护、helper跨端计数/hash及资源清理全部通过。
- 独立逐报复核 `inspect_game_relay_frames.py` 及该轮 `game-frame-audit.json`：排除每方向5个固定预检投递包后，**A→B实际游戏6192报/3224803字节，B→A 1853报/131077字节**。捕获内容全部符合ETGM外层形状，含楼层1/2 envelope及玩家、敌人、环境、同伴、布局等消息。输出是来源实际游戏输入的逐字节有序子序列，差额恰好是测试暂停丢弃125/65报；游戏发送尝试数与IPC输入游戏报数一致。不用固定480包冒充游戏数据。
- 新增字段 `realGameOverSteamVerified=true` 只表示此可靠隧道真实游戏范围。**productVerified=false、gameNativeSnsVerified=false**：仍非311690原生SNS工厂/大厅邀请/票据/第二账号零售启动，也非Unreliable、公网SDR/弱网/四Steam账号或自然战斗通关验收。
- 用户指出窗口过大影响桌面，复用现有`-etgm-window/-etgm-pos`并新增`ProbeWindowLayout.ps1`按真实DPI检查外窗/客户区与PID。最初848×477为了含边框严格塞入1920×1080，但用户截图指出触发像素缩放，**用户已要求稍大**；现保持每个游戏客户区960×540，边框单独计入间距，本机DPI144，单格982×596，2×2共1964×1192，左上角起排，不抢焦点、不置顶。当前Steam用例仅两个游戏，占上排，不冒充四账号。
- 窗口失败留证：`relay-20260930-194340-809059` / `real-play-20260930-194351-843` 为窗口越格FAIL，发生换层期间；旧产品窗口强制仅前20秒。测试增加原生DoSetResolution参数钳制，防止隔离游戏选项重新放大，不改正式产品。`relay-20260930-195018-187718` 中960×540两层R2与窗口均PASS，但客体映射目录result.json短暂PermissionError导致整体FAIL；修为在原有有界等待内读取并缓存完整结果，仅重试不存在/共享访问竞争，不忽略坏JSON或真正FAIL。
- **修后完整重跑PASS**：`relay-20260930-195959-664596` / `real-play-20260930-200010-688`。A外窗(0,0)-(982,596)，B(982,0)-(1964,596)，客户区均960×540，两层结束仍fits=true。结果读取竞争次数0，本轮仍完成完整R2及资源/退出检查。
- 用户问两端高延迟，新增helper `timing.tsv` 和游戏 `frame-times.tsv`。本轮SDK有效RTT读数双端158样本均0ms；游戏LINK读数A中位272/max385ms、B中位40/max167ms；A pendingReliable峰185504字节，IPC积压峰28768字节。帧时中位A8.457/B8.585ms、p95约12–13ms，但最大A2190.617/B2268.861ms。**可排除“截图几百ms就是本轮SDK链路RTT”的直接推断，可靠单lane排队及主线程停顿存在；各段精确贡献尚未量化**。连接级queueTimeUsec返回Int64.MaxValue未知哨兵，不算时间；后续采样改用有效lane值。未据此声称公网延迟0ms或问题已全部修复。
- 新独立`-Combat`/`--game --combat`模式已编写并成功编译：真实寻路/步行/输入开火/自然换弹/翻滚/原生敌人攻击死亡、房间解封、自然Boss与步行进电梯；与R2分支互斥，不生成靶子、不改血量/伤害/冷却、不清场、不传送或直接LoadNextLevel。编译时isTopWall所属对象错误已修，失败目录`real-play-20260930-200717-233`保留，随后`real-play-20260930-200752-682`编译通过。**首次真实Steam战斗运行已启动，尚未验收，不预判通关**。结束/死亡/超时均留combat.tsv与combat-result.json。
- Python工具离线42/0，Windows规则58/0；与上述真实结果分开。没有部署正式DLL、改零售AppID、扩大沙盒共享、关Steam或关沙盒。311690独立初始化诊断仍未做，优先级低于当前真实战斗链路。



### 2026-09-30 首轮真实游戏经双账号480：R2通过，整体FAIL保留并修复检查器

- 继续完整读取交接文档及主进度后，沿19:13的新实现推进，不重复固定480或UDP基线冒充游戏验收。修正 `run_real_play_probe.ps1` 新RelayRoot检查中被错误转义的换行/回车路径（`build
ext-round`、`relay-owned.json`、`A/B
eady`），改用明确的Join-Path。
- `build_and_run.ps1 -BuildOnly` 成功，编译器有既有警告，**未部署正式插件**。
- **首轮整体FAIL必须保留**：`build/next-round/sandbox480-20260930-0915/output/relay-20260930-192516-004320/relay-run.json`；游戏 `build/real-play-20260930-192528-022/result.json` 为 FAIL，唯一failure=`FAULT_CHECK_FAILED`。
- 本轮已真实启动两个隔离EtG（A PID94200/B PID11880），两层、不同角色、R2；各端done为PASS。实际游戏Steam gate暂停时 A收包753→753/发包2896→2969，B收包2833→2833/发包780→819，恢复后收包恢复，两端旁路违规0。同伴/装备卡/活Major/Trap/Minor及Major终态检查实际执行；有原生截图，已检查B第二层截图不是空白。
- 两helper均PASS、cleanupOk=true，A→B 6266报/3329717字节、B→A 1877报/204297字节，各方向跨端SHA256一致；pausedDrops137/67（各含1个预检负对照）。以上流量含启动前5个正对照包，不把全部流量误写成游戏净流量。
- 真正失败根因：实际Windows事件带 `<EventID Qualifiers="0">`，PowerShell返回XmlElement，旧检查器直接强转int异常。并非已证实游戏崩溃，也不是可以跳过的检查。`ProbeRunRules.ps1`改为选取节点InnerText，补四项带属性/异PID/信息事件/缺ID断言。离线规则回归58/0；同批实际Windows事件重放各端ownedFault=false，**不回写旧FAIL为PASS**。
- runner新增源文件冻结/hash、productHash、faultCheckCompleted和错误详情；relay协调器保留失败gameEvidence/result，容忍混合编码日志、检查客体CLI实际ExitCode，核验双端gate/角色/端口/两层R2及产品hash。保持完整Steam产品验收false，新增独立realGameOverSteamVerified字段，仅整轮通过才置true。
- 已发起新唯一目录重跑，最终结果另记。双账号工具离线回归35/0（其中7项relay文件分帧/固定端点拒收），不计作真实Steam游戏验收。沙盒/Steam不关闭，不扩展映射、不动零售AppID。


### 2026-09-30 19:13 同PC独立480游戏数据隧道首个真实实测 PASS

- 用户继续任务，转入真实游戏经480 helper转发路线。新增测试专用 `SteamGameRelay.cs`、`build_game_relay.py`、`run_game_relay.py`、`SandboxGameRelay.ps1`；不改产品DLL、零售AppID、原固定PairHost测试，也不新增沙盒映射或网络防火墙规则。
- 拓扑：本机A/B各有loopback UDP入口19177/19178；仅接收指定本机游戏端点18177/18178。通过原有专用output目录里的双向有界文件IPC连接主机/沙盒helper，helper之间是真实Steam480双账号。首版单Event lane ReliableNoNagle，最大65507字节数据报按1024字节分片；**不是原生SNS工厂/大厅/Unreliable验证**。
- 初次命令在Python路径字符串语法检查失败，未启动Steam；另有独立入口编译类型名/私有方法访问问题，修后新包 `build/next-round/game-relay-20260930-191004-229561/package/` 构建成功。没有把这些编译/语法失败当作Steam连接失败。
- **真实证据 `build/next-round/sandbox480-20260930-0915/output/relay-20260930-191315-878167/relay-run.json` PASS**。双向数据报长度[1,1199,1200,4096,65507]全部相同内容抵达，双端各sent=received=5、72003字节，跨端流SHA256相同；输入6个中的1个是暂停负对照，pausedDrops=1，未穿透Steam gate。双方runtimeApp480、身份匹配、主机311690订阅true/沙盒false，cleanupOk=true且live资源/doubleFree/foreignFree全0。
- 新增 `tests/RealPlaySteamRelay.cs`，在真实游戏测试中限定UDP收发端点并以实际游戏adapter计数做Steam gate暂停/恢复检查；runner新增显式-RelayRoot，默认UDP模式不变。**此处尚未实跑游戏，不预判R2/游戏gate通过**。接下来以同一隧道接入两层真实R2回归。


### 2026-09-30 交接停点与用户最新方向

- 用户要求整理交接给另一agent，已生成 **`docs/任务交接_2026-09-30_同PC480实测与游戏转发.md`**，涵盖已修/已验/未验、真实证据目录、复跑命令、隔离边界和下一步。
- 用户已明确同意在现有沙盒增加**独立311690初始化诊断**，不复制/启动游戏、不改零售AppID；**诊断尚未实现或运行**。
- 随后用户提出让真实游戏进程借用独立480连接做游戏测试。已说明独立helper+IPC/转发的可行方向：两个真实游戏可继续在主机隔离运行，分别通过主机/沙盒不同账号的480 helper交换游戏数据，避免先在沙盒部署游戏。**目前只讨论方案并部分核对接口，转发层尚未实现/验证**。
- 接续重点：必须确认游戏数据实际经过Steam链路，并做断链负对照排除本机UDP旁路；隧道游戏测试不等于311690原生大厅/邀请/许可，也不自动证明游戏内SNS adapter接入。现有runner仍把客机连接硬编码到127.0.0.1:18177，需要显式测试入口而非只启动固定网络宿主。
- 交接前只读检查未列出EtG/SteamPairHost进程；官方wsb列表仍有沙盒 `ad181fcf-c8e3-46cb-bc41-cd3c889a2fc6`，WindowsSandboxServer PID89492。没有关闭Steam/沙盒、扩大共享目录或部署正式插件。为交接暂停新增实验，所有已启动实验结果均已收取。

### 2026-09-30 同物理 PC 双账号独立 480：5轮重连与回执门控 PASS

- **`build/next-round/sandbox480-20260930-0915/runs/sandbox-live-20260930-c5/pair-run.json` PASS**；实际 --live / --cycles 5 / --bulk-datagrams 48 / --timeout 180，协调器退出0、两端宿主退出0/cleanupOk=true。同一物理PC的主机与既有Windows Sandbox，不扩展共享范围。
- 两端每轮均完成四可靠lane的 sent/received/remoteApplied **[8,8,8,384]**。connectionToken/generation 依次1..5；第2–5轮每端各探测一次旧轮回执并拒收一次，未推进新轮账本。每轮均有本端新采样得到的队列排空证据，不用“对方断开”替代。
- 每轮48KiB bulk，共240KiB：客机收到的字节数/checksum与主机相符；主机收到 remoteReceipt 之前 trackerActive=1、snapshotBytes=49152、unconfirmed=true，收到对应轮次回执后才appliedAccepted=true并清到0；客机记录receiptSent=true、peerClosedAfterReceipt=true。
- **每轮** connectionsAfterClose/eventsQueuedAfterClose=0、listenerClosed=true，liveConnections/livePollGroups/liveListenSockets/liveBuffers均0。最终主机分配4310/交runtime4310、接收3926/释放3926；客机分配3926/交runtime3926、接收4310/释放4310；doubleFree/foreignFree=0、关闭后context/sinks/queue/droppedEvents=0。
- 仍是独立480可靠适配器/产品tracker验证，**productVerified=false**；route unknown。两端许可观察与a2一致：主机311690=true，第二账号311690=false。未新增311690初始化实验或启动EtG，完整Steam游戏/Unreliable/公网SDR/弱网/四Steam账号仍待验证。
- 下一步涉及沙盒实验范围决策：当前只获独立480授权；若补充独立311690 SteamAPI初始化负对照，须先说明并确认，它不复制/运行零售游戏、不改零售AppID、不绕过订阅检查。完整双账号EtG游戏另需第二账号具备可用许可及隔离游戏部署授权。

### 2026-09-30 同物理 PC 双账号独立 480：a2 完整实测 PASS

- **`build/next-round/sandbox480-20260930-0915/runs/sandbox-live-20260930-a2/pair-run.json` PASS**，live=true、samePhysicalPc=true。主机与本机 Windows Sandbox 两个不同 Steam 身份；不是此前 NAS VM 拓扑。主机进程退出0，客体 `output/sandbox-live-20260930-a2/worker-result.json` 为 EXITED_OK/exitCode=0，双方宿主 status=PASS/cleanupOk=true。a1 的整体失败证据保留。
- 四可靠 lane 双向 sent/received/remoteApplied 均 **[8,8,8,384]**；1 个连接周期，48KiB bulk 完整回执后才允许 tracker NoteApplied。严格验证器 adapterBaselineVerified/cyclesVerified/receiptGatedTrackerVerified 全为 true。
- 资源账本：host 分配866/交给runtime866、接收789/释放789；join 分配789/交给runtime789、接收866/释放866。双方 liveBuffers/liveConnections/livePollGroups/liveListenSockets/doubleFree/foreignFree 均0，关闭后 context/sinks/queue 均0、droppedEvents=0。
- 同一次运行的只读许可观察：两端 contextAppId=480、app480=true；主机 app311690=true，第二账号 app311690=false。这证实**第二账号当前无311690订阅仍可参与独立480网络测试**；不是购买证明，不授予EtG许可，也未进行311690游戏启动。官方 SteamAPI_Init 要求对应App许可及与Steam相同OS用户上下文；不能由480成功推导未订阅账号能运行311690。
- 包指纹：bridge SHA256 `49faecf3f741b07862e2326b80e0a2281ee477b42211b925a5e954d58fa924b2`；SteamPairHost SHA256 `3d8c373cf3f447948d970ddc2b9322fc1cb5a30233f45a8d905de579c2e8d465`。本轮冻结了协调器/启动器/就绪脚本版本。全部 Python 双端工具离线回归 **28/0**，与真实网络证据分开记账。
- 验收边界保持 **productVerified=false**：未验证完整EtG/311690玩法、四Steam账号、Unreliable、公网NAT/SDR或弱网；route仍unknown。没有部署正式插件、扩展沙盒共享目录、修改零售AppID、切换主机账号或关闭用户沙盒。接下来在相同范围运行5轮重连/批量传输，另记结果，不预判通过。

### 2026-09-30 同 PC 实验 a1：双方宿主 PASS，但执行器退出码缺失导致整轮失败

- `sandbox480-20260930-0915/runs/sandbox-live-20260930-a1/pair-run.json` **BLOCKED_OR_FAILED**，原因是 guest worker `exitCode=null / EXITED_ERROR`，CLI 返回1；保留该结果，不把执行器失败涂成整体通过。
- 分别读取原始 `runs/...a1/host/result.json` 与 `output/...a1/join/result.json`：双方实际宿主 **status=PASS / exitCode=0 / cleanupOk=true / runtimeAppId=480**，sent/received/remoteApplied 均 `[8,8,8,384]`。只读许可观察主机 `480=true / 311690=true`，沙盒第二账号 `480=true / 311690=false`。这证明已进入真实双方宿主运行，但严格整轮结论仍受执行器退出证据缺失影响。
- Windows PowerShell 5.1 的 Start-Process/WaitForExit 路径未保留进程 handle 时可读到 null 退出码；`Sandbox480Pair.ps1` 现先缓存 `$child.Handle` 再等待。沙盒内额外运行实际 exit0 / exit7 子进程，`output/process-exit-regression.json` 实测两种退出码均正确读取，未把非零退出放宽成成功。
- 已用新 runId `sandbox-live-20260930-a2` 启动完整真实复跑，结果待读取；该轮新增冻结协调器/客体启动器/就绪脚本及各自 SHA256，以免后续修改抹掉使用版本。未改底层游戏产品或独立宿主网络断言，未停止 Steam/沙盒。

### 2026-09-30 同 PC 第二账号就绪，真实 480 实验已启动（结果另记）

- 用户明确告知“sandbox里面steam我登录了”。通过官方 `wsb exec --run-as ExistingLogin` 重新运行只读就绪脚本：**READY_FOR_PAIR / sameSession=true / distinctAccounts=true / 两端 runningApps=[]**。账号标识仅用于宿主绑定，控制台只输出布尔值，未读取密码/票据。
- 官方 Windows Sandbox CLI 在本机可用，当前环境 ID `ad181fcf-c8e3-46cb-bc41-cd3c889a2fc6`。命令语法依据 <https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-cli>；使用 ExistingLogin 而非 System；共享目录保持原范围，未新增共享用户/游戏目录。
- 更正先前启动阶段判断：Bootstrap 最初仅证实 SteamSetup 完成并启动 steam.exe，不能证明完整 Steam 已更新或登录界面可用。后续实际 bootstrap_log 确认仍在更新（一次采样 169272/230213 KB，约74%）；中文日志需要显式 UTF-8，英文过滤未覆盖并不表示没进展。没有重启/杀死 Steam 来中断下载。源码状态已改为 `STEAM_STARTED_WAITING_FOR_UPDATE_OR_MANUAL_LOGIN`，旧原始 bootstrap.json 保留其当时输出。
- 新增 `run_sandbox_pair.py`、`Sandbox480Pair.ps1` 和 `tests/steam-pair/test_sandbox_pair.py`：复用既有参数验证和严格双方结果校验；沙盒映射 marker 校验、同账号拒绝、有其他游戏运行时拒绝、默认 preflight、显式 --live 才发送；宿主和客体各有超时保护，只可终止自身测试子进程，不关闭 Steam 或沙盒。新命令/保护边界单测 **10/0**，不是网络验收。
- 当前默认 `python` 实际是 **Python 3.7-32**，会在既有 guest_lab 的 walrus 语法处失败；已改用本机已安装的 **`py -3.13`**，没有安装/升级系统 Python。此前对旧解释器版本的3.8推测不准确，以 `py -0p` 实测为准。
- 已启动 `sandbox-live-20260930-a1`：双账号同物理PC、独立480、四可靠lane、1cycle/48KiB bulk、90秒宿主超时。后台任务 `bbanch1e1`，证据在 `build/next-round/sandbox480-20260930-0915/runs/sandbox-live-20260930-a1/`；**尚未读取最终结果，不预先计 PASS**。完整 EtG/311690 游戏、四Steam账号、Unreliable/公网SDR 不在本实验验收范围。

### 2026-09-30 同物理 PC Windows Sandbox 已启动（等待第二账号人工登录）

- 用户在明确选项中选择“尝试临时沙盒”，授权仅共享独立480测试包/专用输出目录，第二账号人工登录；需要启用组件、提权或重启时须另行确认。没有将后台任务通知当授权。
- 新增 `native/steamnet_bridge/tools/prepare_sandbox480.py`、`Sandbox480Bootstrap.ps1`、`Sandbox480Status.ps1`。准备脚本只生成新配置/六文件哈希冻结包，不自动启动、不改系统功能；修正本机 Python 3.8 不支持 `Path.is_relative_to` 的兼容问题后运行成功。PowerShell 脚本语法检查通过（不是运行验收）。
- 证据根 **`build/next-round/sandbox480-20260930-0915/`**。配置仅将其 `input/` 只读映射到客体 C:\EtgmInput、`output/` 可写映射到 C:\EtgmOutput；内存6GB、网络/vGPU开启，剪贴板/音视频输入/打印机关闭。未映射 Steam 主机目录、游戏零售目录、用户目录或任何登录数据。
- 显式启动 WindowsSandbox.exe 返回启动 PID84040；后续 WindowsSandboxServer PID89492。**客体实际运行的 `output/bootstrap.json`** 报告 `WAITING_FOR_MANUAL_SECOND_ACCOUNT_LOGIN`、sandboxUser=true、appId480、productVerified=false，UTC `2026-09-30T03:23:16.4015343Z`。已完成独立包哈希核对、复制到客体 C:\EtgmPair，以及客体内官方 Steam 安装；不是仅凭宿主启动进程推断沙盒可用。
- 安装器来自 Valve 官方 CDN，客体校验 Authenticode `Valid / Valve Corp.`，SHA256 `7D3654531C32D941B8CAE81C4137FC542172BFA9635F169CB392F245A0A12BCB`。未启用 Windows 组件、未提权、未重启主机、未切换主机 Steam 账号。
- **当前停在必要的人工作业**：请用户在沙盒 Steam 登录第二账号，双击客体桌面 `CheckSteam480.cmd` 后告知。该脚本只读当前 Steam ActiveProcess/运行App状态并写专用就绪报告，不读取密码、票据或复制登录状态。随后才可核对两个不同身份并启动有界480双端实验。当前不能宣称同PC双账号网络通过，更不能宣称无311690订阅账号运行了EtG。沙盒关闭会丢弃客体安装与登录状态；完成实验前保留窗口。

### 2026-09-30 08:25–08:57 陷阱修复四端复跑与准入边界回归

- **`build/real-play-20260930-082501-160/result.json` PASS**，四个真实游戏进程 A/B/C/D、两层。四端均观测活 Major **HP=38 / revision=2 / nativeDamageEvents=2**，陷阱 **revision=2 / nativeTriggers=2**；B 是两个动作的请求发起端，C/D 验证中继后的真实原生应用，不冒充四个并发请求源。
- 同轮既有 R2 定向检查和退出扫描通过；正式插件 hash 不变、存档保护通过。仍为 UDP 四进程而非 Steam 四账号，也不是完整玩法验收。
- `tests/audit_live_20260929_round2.ps1` 扩展抽取真实 `HandleEnvironmentRequest`、trap/flip packet builder、准入分类/队列、方向检查，并编译原产品 `TransactionLedger`；没有以手写 guard 代替被测代码。`build/next-round/live-audit2-20260930-085751-655/`：**58 checks / 0 mismatches**，相比 42 项新增 16 项。覆盖无 damage 的 trap/flip 正常入队、重复事务不重排、下一事务可入、代次保留，以及错 kind/位置非有限/零 txn/未知 action/无效伤害/错误翻桌方向拒收。Unity/Steam 仍为桩，明确是离线补充。
- 同 PC 准備新增只读发现：`WindowsSandbox.exe` **存在**；当前会话不是管理员，四项 Windows OptionalFeature 查询被拒（COMException），不能推断组件已启用。此前没有 Get-VM/VBox/QEMU CLI 不等于没有 Windows 自带隔离环境。尚未启动沙盒、启用组件、安装软件、重启或切账号；启动临时沙盒及第二账号人工登录需要用户决定。
- 微软官方说明：Windows Sandbox 是独立内核的临时 Windows，支持网络与 vGPU；主机软件不自动进入，关闭会丢弃沙盒内软件/状态，不能冒充持久 VM。文档：<https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/>。Steam 在此具体环境能否运行仍待实测。

### 2026-09-30 08:01 活 Major / 原生陷阱对照与准入修复 PASS（UDP 两端）

- **`build/real-play-20260930-080147-928/result.json` PASS**，A/B 两个真实游戏进程、两层、不同角色；BuildOnly 成功（既有警告），正式 DLL 未部署，hash 仍 `0ED782E6A7FD6B8946FA6A0B341E2A5555A52FEDFBA8124EE1F7CA47CBCFFE05`，runner 存档保护和退出异常扫描通过。
- 新增原生对照揭出非 R2 终态抑制的独立缺陷：陷阱请求 status=6/kind=6 没有 damage 字段值（为 0），却被 `HandleEnvironmentRequest` 的正伤害校验直接丢弃。`src/EtgMultiplayerEnvironment.cs` 现只对 EnvironmentDamaged 检查正有限伤害；保留陷阱 kind、位置、事务及距离检查。
- 修前 **`real-play-20260930-074007-884` 整体 FAIL**：B 原生 Triggered=1，主机=0，无权威 revision，txn3 五次重试后过期。更早 **`071612-289` 整体 FAIL**：活 Major 对照已过，但 seed 第二层没有符合条件的场景陷阱，不能计整体通过。
- 新增 `RealPlayRound2Environment.cs` 对照：B 对真实 Chest_Synergy Major 两次普通 1 点伤害，双方 HP **40→39→38**、revision **1→2**、未毁、原生 OnDamaged=2；每次已发送/排队请求清零。证明活 Major 多次有效动作未被终态保护误挡。
- 陷阱采用已加载原生 `trap_spike_gungeon_2x2` prefab，在测试房间同位置实例化（当前 seed 无合适场景对象）；未覆写原生状态/计时。B 发起两次 Trigger，中间实际经过 0.5/1/0.5 秒原生周期，双方最终 **revision=2 / nativeTriggers=2**，ACK/队列正常。测试仅观察状态 setter；临时玩家无敌和附近传送已明确标记，**不等同陷阱伤害验收**，也未覆盖派生 Projectile/Pit 陷阱。
- 同轮原生 R2 终态丢状态恢复、同版清队列且不重放、伴随物/摘要/同伴与敌人隔离均继续通过。该批是双端 UDP；四端上一轮已验但尚未带入本次陷阱对照，真实双账号 Steam 游戏、同 PC 双账号仍待验证。

### 2026-09-30 06:48 四真实游戏进程定向回归 PASS（UDP）

- `build/real-play-20260930-064838-824/result.json`：**PASS / launched=4 / floorCount=2 / differentCharacters=true / round2=true**。A/B/C/D 均原生游戏进程，角色分别 Hunter/Convict/Rogue/Marine；不是四个 Steam 账号或 SNS 验收。
- 四端两层均 `companionEnemies=0`；最后层通过原生重生/物品拾取生成本端狗，各端狗主人及活动组件正常、无 quarantine，普通敌人表各 43 条。B 额外执行 Minor/Major 终态丢包恢复与重复回执：revision=1、真实 Break/重放一次、sent/queued 清零。C/D 参与场景和同步，不冒充另外两个请求发起端。
- 四端 realplay.log 均 PASS；runner 退出异常扫描与正式存档保护通过。正式 DLL hash 仍为 `0ED782E6A7FD6B8946FA6A0B341E2A5555A52FEDFBA8124EE1F7CA47CBCFFE05`，未部署。
- 尚需活 Major 连续受伤、陷阱重复触发原生对照；真实双账号 Steam 游戏与同物理 PC 双账号仍未完成。

### 2026-09-30 06:36 额外修复：同伴出生窗口误入敌人通道（原生两端已验）

- 旧日志狗 GUID 疑点已通过新增严格断言复现：**`build/real-play-20260930-061621-209/` 整体 FAIL**；A/realplay.log:51–54 记录真实 `Dog(Clone)`、id61、owner=true、active=true 被登记在 `enemyStates`，并非仅凭统计猜测。之前 R2 表现测试没有检查此表，不能把此前 PASS 当作此项已验。
- 原生 `CompanionItem.CreateCompanion` 先 Instantiate，再 `CompanionController.Initialize` 写主人。`OnEnemyEnabled` 只看 `CompanionOwner` 会漏掉出生时序窗口；现同时排除已带 `CompanionController` 的 actor，不更改普通敌人登记路径，不禁用同伴。
- **`build/real-play-20260930-063647-235/` PASS**，真实两端两层 UDP，重新通过伴随物/卡片/环境终态及退出扫描。两端两层 `companionEnemies=0`。追加主机原生重生狗、客机用原生物品拾取获得狗：实际 OnEnable 观察到 `ownerless=True / companionController=True`；随后本端狗主人正确、AI/控制器/刚体均启用、无 NativeEnemyQuarantine；两端普通敌人表各 43 条，排除同伴未屏蔽普通敌人。
- 改动：`src/EtgMultiplayerMod.cs` 准入判定；`tests/RealPlayRound2.cs` 敌人表/原生创建时序/本端狗活动与普通敌人对照；`tests/RealPlayProbe.cs` 接入。全量 BuildOnly 成功，存在既有编译警告；正式 DLL 未部署、hash 未变，存档保护通过。
- 边界：这项针对 prefab 已有 CompanionController 及已赋主人的原生同伴；未声称覆盖第三方在 OnEnable 之后才动态追加 controller 的任意生成路径。仍不是双账号 Steam 游戏。四真实游戏进程 UDP 扩展正在运行，结果另记。

### 2026-09-30 05:54 旧日志后续证据：入账与领取确认分离

- 扩充 `tests/analyze_live_20260929.ps1`，单独为指定 H262760/C93648 两份日志生成 `host-followups.json` / `client-followups.json`，保存源 hash、金币事件、钱包采样及生成快照缺键窗口。证据：`build/next-round/live-log-analysis-20260930-055404-307/`，不是新游戏运行。
- 客机原日志 **1015 行 18:57:53.853** 已显示 `wallet=1/1 durable=1/1 persist=0 claims=1`；**1079 行 18:58:02.290** 才收到 claim16777218 / coin3 / Accepted / commit1 的最终领取回执（attempts27）。同一客机时钟相减为 **8.437 秒**：至少这么早收入已落账落盘，延迟的是领取确认。不能把主机 9.219 秒重复答复跨度误述为“9 秒没有发钱”。实际 grant 到达时刻与回执延迟根因仍缺日志。
- 产品路径与此一致：`HandleCoinResult` 结束领取事务，不发钱；`HandleCoinGrant → ApplyIncomeCommit` 才应用收入，重复 commit 不重复加钱。此轮未改金币行为。
- 客机 424–439 行在 GENAUTH 应用后出现 14 次 MISS，仅 3 个键（Mimic encounter、High Dragunfire flag、RUNS_PLAYED_POST_FTA）；随后 443 行才执行 floor1 布局回放（22 rooms、localBuilder=skipped）。缺键发生在回放之前，但没有调用栈或逐实体证据，不归因为空房/宝箱不到账，也不盲目填零掩盖。
- 1027 行敌人副本诊断出现狗 GUID `c07ef60ae32b404f99e294a6f9acba75`，同时伴随物通道存在代理；正在核对原生 `Instantiate → OnEnable → CompanionController.Initialize` 时序和真实实例数。**疑点尚未确认为产品缺陷**，不能仅凭 GUID 宣称重复渲染。

### 2026-09-30 05:02 双账号 480 实跑与 311690 订阅状态采样

- 新增独立 `SteamPairHost` 的只读 `ISteamApps.BIsSubscribedApp` 观察，使用 SDK 1.65 的 `SteamAPI_SteamApps_v009`；没有修改游戏产品、零售 AppID、账号或所有权校验。宿主构建前离线 **22/0**。
- 证据 **`build/next-round/pair-license-20260930-0500/pair-run.json`**（含完整 host/join 原始报告），配套包 `steam-pair-20260930-045851-098-3ad82410/package/`。本机 A 和 NAS VM B 均在实际 AppID480 下 Init 成功；A 的订阅观察为 `480=true / 311690=true`，B 为 `480=true / 311690=false`。这是运行时许可观察，**不是购买记录，也不是 B 的 311690 启动实验**。
- **PAIR_RESULT PASS**，双方四个可靠 lane 的发送/接收/远端应用均 `[8,8,8,384]`；单轮 49152 字节 bulk 有匹配回执后才结算，双方 `cleanupOk=true`，关闭后连接/缓冲归零。桥 SHA256 `49faecf3f741b07862e2326b80e0a2281ee477b42211b925a5e954d58fa924b2`；宿主 SHA256 `3d8c373cf3f447948d970ddc2b9322fc1cb5a30233f45a8d905de579c2e8d465`。
- **结论边界**：即使 B 当前没有 311690 订阅，仍可参与独立 480 SNS 测试；不能据此声称 B 已运行 EtG 或可用改 AppID 获得许可。拓扑仍为本机 + NAS VM，**同一物理 Windows PC 双账号尚未完成**。`productVerified=false`、route unknown，未验四人/Unreliable/完整玩法。
- 同批当前产品离线第二轮回归 `build/next-round/live-audit2-20260930-050526-717/`：**42/0**，真实 Steam/Unity 均 false；不代替上面的真实实验或 04:31 的原生 UDP 实验。

### 2026-09-30 04:31 R2-01/04 原生定向实验 PASS（两端 UDP）

- 新增测试专用 `RealPlayRound2Environment.cs`，编入隔离 probe，不进入游戏产品 DLL。探针在真实请求进入主机时调用原生 Break，仅针对该对象阻止首次 PublishBreakable 并移除台账，制造“真实索引已碎、台账缺失”的前提；之后产品原始 admission、synthesized-terminal、真实 UDP、ACK 与客户端原生重放全部正常执行。
- **`build/real-play-20260930-043122-113/`** runner exit 0、A/B PASS。Minor 使用实际 Curse Pot（id=14969312），Major 使用实际 Chest_Synergy 的 MajorBreakable（id=377815007）。两种均：一次真实客户端回调已发送、四次回调在 pacer 队列；故意丢掉终态只接 ACK 时，本端仍未碎且队列仍有 4 条（不冒充收敛）；显式重发原 UDP 请求后，收到 revision=1，真实 OnBreak=1、产品原生重放调用=1、sent/queued 全清。
- 再注入已延迟的一个 sent + 一个 queued 请求，通过真实 UDP 得到同版终态；台账 revision 仍 1、OnBreak/重放调用仍各 1、全部工作清空。终态后新 dispatch 不会复活请求。主机两种对象也各只原生 Break 一次。该运行同时重跑并通过两层伴随物可见/动画/丢定义恢复、摘要、换层与退出异常扫描。
- 前两次 `real-play-20260930-041201-773` / `041937-256`：Minor 场景通过，但 Major 候选未找到，**整体 FAIL**，不得抹掉。原因是探针局限于启用的桌子组件；现改扫描原生登记列表并选择非秘密门、实际活动且启用的 Major，不放宽终态/次数/网络断言。此次测的是宝箱被破坏的 Major 路径，**不是宝箱打开后的奖励到账验收**。
- 已获得四项 R2 的定向原生 UDP 证据，但仍欠真实双账号 Steam 游戏、四端游戏、活 Major 连续伤害和陷阱原生对照、同 PC 双账号隔离与最新一轮完整玩法日志。离线 42/0 与独立480网络成功不能替代这些剩余项。

### 2026-09-30 03:45 R2 原生伴随物 / 装备摘要 / 退出回归 PASS（UDP 两端两层）

- 全量 `BuildOnly` 成功，未部署正式插件。运行 `tests/run_real_play_probe.ps1 -LaunchGame -RoleCount 2 -FloorCount 2 -DifferentCharacters -Round2 -TimeoutSeconds 300`，证据 **`build/real-play-20260930-034541-832/`**，runner exit 0，`result.json status=PASS`、A/B 均 PASS。正式插件 hash 校验保持 `0ED782E6A7FD6B8946FA6A0B341E2A5555A52FEDFBA8124EE1F7CA47CBCFFE05`，正式存档保护检查通过。
- B/realplay.log 逐组件实测：floor1、compact-rebuilt、floor2 仅 Transform/MeshFilter/MeshRenderer/tk2dSprite/tk2dSpriteAnimator，无 AIActor/HealthHaver/SpeculativeRigidbody/Collider/Rigidbody；可见渲染与动画计数分别 46/14/46 帧。`B/round2-floor1.png` 已人工图像检查，可见主人及远端狗。
- 主动丢全部伴随物状态 2.2 秒后，旧 GameObject 被真实销毁，身份对象与定义仍保留；屏蔽后续周期定义、只放精简 UDP 状态，约本端 0.12 秒后新表现出现；再观察 2.3 秒仅构建一次且动画/画面正常。楼层 2 key 由 2→3，旧实例 Unity-null、新实例可见，floor1/2 两端布局与静态对象一致。
- 两端两层均做 100 次 `RefreshCardData`，主机摘要按参与者数保持有界、远端库存缓存不变。退出原生日志异常扫描通过，之前 `ClearBossAssemblies` 的退出 NRE 未再出现。
- **边界**：这是真实 Unity/原生游戏/UDP 两进程，不是反射桩，但不是双 Steam 账号游戏、四人、弱网 SDR；R2-01/04 的失账终态和发送队列尚未做原生定向实验，不能据此宣称四项全部完成。

### 2026-09-30 03:30 原生运行发现两项额外问题（修复后复跑中）

- 隔离双 EtG/UDP 基线 `build/real-play-20260930-024410-871/`：两层布局与静态对象一致，但 **整体 FAIL**。B 退出时 `ClearBossAssemblies → DoUnseal → MoveTransformSmoothly → BraveUtility.QuantizeVector` 两次 NRE，不能以两端过程 PASS 覆盖 runner 失败。
- 产品 `EtgMultiplayerMod.cs` 记录 `OnApplicationQuit`；`ClearBossAssemblies` 在应用退出或无 GameManager 时只清台账，不再触发原生开门动画。正常插件卸载仍恢复门。抽取式回归新增正常卸载/退出/重复清理，`build/next-round/live-audit2-20260930-025840-006/` **42 checks / 0 mismatches**；该结果不是 Unity 验收。
- 新增测试专用 `tests/RealPlayRound2.cs` 与 runner `-Round2`，真实原生 Hunter 狗、真实 UDP、渲染和动画帧观察；测试控制丢掉 2.2 秒伴随物包，再只让精简状态通过，检查缓存重建、每层清理及装备摘要。没有把 Unity 实例化改成桩。仍不是双账号 Steam 游戏。
- 首次 `real-play-20260930-030218-246` FAIL 来自探针错误预期：runStats 含空参与者占位且 RefreshCardData 仅主机执行；已修测试预期，并纠正计数器 long 类型。未改产品迎合测试。
- `real-play-20260930-031250-237`、`real-play-20260930-032253-928` 在严格无 AI/血量/物理检查上 **FAIL**。后者组件清单确认残留 `SpeculativeRigidbody`；B/player.log:601,898 明确报 **Can't remove SpeculativeRigidbody (Script) because AIActor (Script) depends on it**。原先静态日志 `colliders=0` 不是真实检查，不能作为无碰撞证据。
- 本轮产品 `BuildCompanionProxy` 改为先同步禁用玩法/刚体并从 PhysicsEngine 注销，销毁其他脚本，下一帧再移除被依赖的 SpeculativeRigidbody；保留真实原生视觉与手动动画。构建日志改 `physics=disabled`，副本日志读取真实 physicsBodies/colliders 数量，不再写死 0。正在完整编译和同一原生断言复跑，**尚不宣称通过或已部署**。

### 2026-09-30 02:35 当前源码双账号 Steam 实跑（AppID 480，不是完整游戏验收）

- 使用当前桥源码重新编译 `build/next-round/native-live-20260930-0218/etgm_steamnet_bridge.dll`（ABI 4，buildId 2026092801，27 exports，SHA256 `49faecf3f741b07862e2326b80e0a2281ee477b42211b925a5e954d58fa924b2`），不是旧 v05 桥。配套包 `build/next-round/steam-pair-20260930-022534-044-cc32fe75/package/`，托管宿主离线 22/0。
- 运行 `run_guest_pair.py --cycles 3 --bulk-datagrams 256 --deploy --live`；证据 `build/next-round/pair-live-20260930-0235/pair-run.json` 及双方 reports/events。**PAIR_RESULT PASS**，双端 exitCode=0、cleanupOk=true，账号不同；`adapterBaselineVerified/cyclesVerified/receiptGatedTrackerVerified=true`，`productVerified=false`。
- 三轮双方四 lane 每方向均发送、接收、应用 `[8,8,8,384]`。每轮另有主机→客机 256×1024=262144 字节 bulk，checksum 匹配；收到应用回执前 tracker 保持活动，之后 active/snapshot/remaining 归零；bulk/peer pending 峰值 65536 字节、窗口违规 0，第二/三轮旧回执各拒绝 1 次。
- 拓扑是本机 Windows Steam A + **NAS 上的 QEMU Windows VM Steam B**，不是同一 Windows 主机内的虚拟机。此前 VM 成功证据继续有效，但不能用来宣称“同一物理 PC 双账号”已完成。直连/SDR 路由仍 unknown；未验 Unreliable State、四人、弱网及完整 EtG 游戏。
- 官方依据：[Spacewar 示例](https://partner.steamgames.com/doc/sdk/api/example) 的 AppID 480 可用于独立测试宿主，exe 邻接 `steam_appid.txt` 确定 AppID；[SteamAPI_Init](https://partner.steamgames.com/doc/api/steam_api) 要求 Steam 运行、同 OS 用户上下文、可确定 AppID 且有对应许可。**480 成功不授予 EtG/311690 许可**，不能将改 AppID 当成未购账号可运行零售游戏的结论。本次未改零售 AppID 或绕过 DRM，也未输出账号凭据。
- 本机只读侦察：HypervisorPresent=true、约 32 GiB RAM、vmcompute 运行；vmms/Get-VM/常见 VM CLI 不可用。未启用系统组件、安装虚拟化软件或重启。本 Windows 双账号方案仍待准备隔离运行环境，不能把 hypervisor 已存在时的 SLAT=false 当作硬件不支持。
- 全量游戏 DLL `build_and_run.ps1 -BuildOnly` 成功（未部署）；第一轮 `test_live_20260929.ps1` **33/0**，证据 `build/next-round/live-regression-20260930-021054-182/`。第二轮新增后 **39/0**。这些离线结果不替代真实游戏验收。
- 重扫旧日志 `build/next-round/live-log-analysis-20260930-023235-379/`（38 文件，只有指定 p80 主客机属本局）。继续核查 14 次 GENAUTH-MISS 的调用窗口，尚无证据把缺键认定为空房/宝箱不到账根因。正在运行隔离双 EtG/UDP 两层原生场景回归，结果另记。

### 2026-09-30 02:00 R2 生命周期补充回归（本次续作，非真实游戏验收）

- 先同步 CodeGraph（首次 3 个变更文件），确认四项产品修复已在工作树，未覆盖现有实现。复跑基线 `live-audit2-20260930-014917-307`：29 checks / 0 mismatches。
- 扩充 `tests/audit_live_20260929_round2.ps1` 与 `Live20260929Round2Audit.cs`，直接抽取真实 `HandleCompanionState/Ends`、`SendCompanionEnds/Channel`、`TickCompanions`、`ClearCompanionProxies`、`ReleaseLocalCompanions`。新增四槽同 key 隔离、明确 Ends/重复 Ends、换层/会话关闭 tick、200 key 容量压力、空占位销毁计数、预制体失败限频/精简状态恢复、kind 切换共 10 项。
- `build/next-round/live-audit2-20260930-020030-032/`：**39 checks / 0 mismatches**。四节点每端 3 个远端副本；200 条身份限制在 40，加载中 builds=0；10 包解析失败只尝试 1 次。快照、源 hash、compile、witnesses 和旧日志提取在该目录。
- 边界：四槽是产品方法级模拟，不是四 Steam 账号；Unity 实例化/姿态仍为边界桩，`realSteam=false realUnity=false productFixed=false`。尚未部署或改 AppID，真实游戏验收未完成。

### 2026-09-30 00:13 R2-03 当前装备摘要修复（离线已验）

- `RefreshCardData` 每次进入先清空摘要；远端来源写 `report/cache`，不再用主机原生玩家推断远端来源。`ResetCombatSession` 清空诊断，避免结束后保留历史摘要。
- `build/next-round/live-audit2-20260930-001304-877/`：29 checks / 0 mismatches，现有断言全部已转为正确性回归。两个 slot 连续 10,000 次刷新，摘要从首次到末次均为 26 字符/2 个条目，更新次数 1；远端 `3,4,5` 内容保持不变。
- **边界**：产品方法抽取式执行，不是真实 Unity/Steam；R2-02 的 Ends/换层/四槽补充检查及全量构建仍待执行，整体保持 `productFixed=false`，未部署。

### 2026-09-29 23:52 R2-04 终态队列修复（离线已验，真实运行待验）

- `IsTerminalEnvironmentRequest` 只拦截 Minor/Major/Object 的已知非零版本 Broken 伤害请求；dispatch 与 dequeue 两次检查，忽略终态动作不消耗令牌。重复触发陷阱/翻桌不在拦截范围。
- 处理终态时同时清理已发送事务及未发送队列；可信同 kind/同 revision Broken 补发可再次清理，不二次调用原生 Break。不同 kind 和零 revision 不确认请求。楼层台账与发送队列既有统一清理保持不变。
- `build/next-round/live-audit2-20260929-235247-688/`：29 checks / 0 mismatches；含 9 项环境排队/发送控制检查。活体 Major 两次攻击保留 2 个事务，不相关 id 不被清理。装备卡部分仍是未修缺陷见证；未进行真实网络/Unity 实验，未部署 DLL。

### 2026-09-29 23:18 R2-02 第一批恢复修复（未完成验收）

- `src/EtgMultiplayerCompanions.cs`：每 key 保存 guid/itemId；位置不可用时不解析/构建；1.6 秒静默或失去锚点只回收表现，身份保留最长 15 秒无状态窗口，每槽上限 `MaxRecords*2`，容量满淘汰最旧记录。精简状态可恢复已缓存身份；首两秒外每两秒补定义，覆盖初始定义全丢和迟加入。构建失败至少间隔 1 秒重试。
- 同 key 改 kind 现在不再把仍使用的 proxy 从 map 摘除；回收清理 clips/clip，销毁计数只记录有 GameObject 的回收，不再把空占位算为实体销毁。
- `build/next-round/live-audit2-20260929-231802-099/`：24 checks / 0 mismatches。R2-02 离线观测：加载期 10 包 `builds=0 removed=0`；关闭周期定义的 30 精简包 `builds=1 resolves=1`；静默 3 秒恢复 `builds=2 destroyed=1`；无定义等待/周期定义恢复/15 秒身份过期通过。
- **未完成**：明确 Ends、换层、离开会话与四端的补充回归，真实 Unity/Steam 运行；R2-03/04 仍是原缺陷见证。整体 `productFixed=false`，未部署，不能把这批计为完整验收。

### 2026-09-29 22:47 R2-01 补建终态修复（离线已验，真实运行待验）

- `src/EtgMultiplayerEnvironment.cs` 补建台账分支设置 `revision=1`，重复请求复用原版本；保留接收端非零版本校验。新增限频 `synthesized-terminal` 诊断，包含 id/kind/txn/revision。
- `tests/Live20260929Round2Audit.cs` 的 R2-01 改为正确性断言，覆盖 Minor/Major、状态与 ACK 两种到达顺序、重复请求不增长版本/不二次重放、丢首状态后补发恢复、已有有效台账对照。
- 首次修后运行 `live-audit2-20260929-224456-121` 有 2 条测试预期不匹配：有效状态先到已清理事务，所以后续 ACK 不再计数。修正顺序断言并新增 ACK 先到独立用例，未改产品计数去迎合测试。
- 最终 `build/next-round/live-audit2-20260929-224709-490/`：`checks=21 mismatches=0`，其中 R2-01 正确性检查 11 项；其余仍是未修缺陷见证，**不是全部问题通过**。`realSteam=false realUnity=false productFixed=false`，未构建/部署游戏 DLL。

### 2026-09-29 22:32 第二轮修复前复核（本会话）

- `codegraph sync multiplayer_mod`：Already up to date。根游戏目录不是 Git/CodeGraph 仓库，未创建或重建索引。
- 重新运行 `tests/audit_live_20260929_round2.ps1`：`AUDIT checks=17 mismatches=0 realSteam=false realUnity=false productFixed=false`。这是缺陷见证通过，不是修复通过；R2-01/02/03/04 均仍可复现。
- 新冻结证据：`build/next-round/live-audit2-20260929-223240-385/`（源码快照、哈希、抽取方法、编译记录、witnesses.log 和真实日志行号证据）。主机日志 1757 行、客机 3403 行；金币重复答复 26 次、主机本端跨度 9.219 秒。
- 历史进度已记载 09:35–09:43 的 AppID480 双账号 VM 成功测试；本会话尚未核对其原始产物或复跑，不能称为本次验证。后续优先复用现有设施，不从零假设 VM 不可用。
- 当前没有部署 DLL、启动游戏、修改账号或存档；真实游戏验收仍待完成。


第四轮快速修复（2026-09-29）：根据用户“无需长时间测试的直接改掉”，已修本轮 S4-01～S4-07 核心实现：Goop 零入队结算/空光栅清理、安装中同 ID 幂等、缓存确认哈希保留；native 未验证归属写操作拒绝、CloseContext 失败保留 token 可重试且 managed 有界重试/失败保留模块；ChestCarry 累计多批 ordinal 重放；managed 宿主改为远端回执后 NoteApplied 并加入逐帧工作准入和新证据校验。快速回归 S3 **22/0**、S2 **15/0**、native **105/0**、V04 **48/0**、V02 **21/0**、Adapter **62/0**、loader **10/0**、宿主离线 **22/0**、Python **18/18**。同一正确性断言修前 Goop 4 项失败、native 8 条检查失败，修后通过。候选 **`r8-79ef364b5309-p79-efde9d`（inputs=444，79/6，ABI4不变）**，**BUILD-OK NOT-DEPLOYED**。R12/R13仍拒绝PS7，本轮未跑且未绕过；无live、游戏或长测。细节、hash和剩余范围见 `docs/SteamNetworkingSockets第四轮快速修复记录_2026-09-29.md`。下面旧“当前”段落均为历史批次记录。

测试发行包（2026-09-29 16:50–17:05）：按用户“帮我打包一份dist吧”生成 `dist/EtG-Multiplayer-v0.9.2-p79-sns-20260929.zip`（2,027,393 B、21 条目，ZIP-SHA256 `0C4CA0279C00F7C3E3F5C0982A22A630EF6BD1064F9062AB268AD5C4BBB85024`，stage `dist/pkg-v0.9.2-p79-sns-20260929/`，打包脚本 `dist/package-p79-sns-20260929.ps1`）。包内插件 DLL `E7084C61F566E9B6B2EDE7BC4FC355129AB13F052ADBE0A8B0F7D66EA878DD7F`（候选 `r8-e7084c61f566-p79-c5fa3e`，inputs=444 逐条核对 changed=0）、native 桥 `2DB9C0E7E76D67D899F75A2C6CDB56F7968074F1FE981D8CDE7D9ACB4DCE63F7`（buildId 2026092801 / ABI 4 / 260096 B）。出包前在**当前树**重跑全部离线套件（证据目录 `build/next-round/dist-verify-20260929`）：V01 144/0、V02 21/0、V03 35/0、V04 50/0（findings=3）、V04 重传 48/0、V05 55/0、S3 修后 22/0、S2 15/0、发送边界 6/0、绑定 6/0、准入 4/0、检查点 5/0、Adapter 62/0、Native loader 10/0、native 夹具 105/0、宿主离线 22/0、核对器套件 18 项 OK、策略门 `reachable=130 unreachable=0`/`rows=129 audited=129 planned=0`、R12/R13 `infra=PASS protocol=79 recovery=6 failures=0`。**本包包含另一会话在 12:39–12:47 做的第四轮修复（其候选 `r8-79ef364b5309-p79-efde9d`，inputs=444），这些修复只有离线证据**；包内引用的真实双账号 live 运行（`pair-live-20260929-0935/0940/0941-c5`）发生在其之前。默认后端仍是 Legacy P2P，Sockets 需 `-etgm-steam-backend sockets` 显式开启。**未部署、未启动游戏、未替换已安装插件**（`INSTALLED-UNCHANGED 4886AC719AB236D7E44DA8BDE52F8907771E05C35A5F60F75214F10321251E21`）。发行说明：`docs/STEAMNET_SOCKETS_2026-09-29.md`。

测试发行包 v0.9.4 / 协议 80（2026-09-29 17:05–17:25）：按用户「0.9.4 p80吧？每次更新dist，协议号都更新一下比较好」，上一包改为 0.9.4/80 重出：`WireProtocol.Revision` 79→80、`PluginVersion` 0.9.2→0.9.4（**无线上格式改动**，只为让混用发行版的对端在握手期直接拒绝），重编后 `build/EtgMultiplayerMod.dll` = `0ED782E6A7FD6B8946FA6A0B341E2A5555A52FEDFBA8124EE1F7CA47CBCFFE05`（Mono.Cecil 读回 Revision=80 / PluginVersion=0.9.4 / Resources=63）、候选 `r8-0ed782e6a7fd-p80-103324`（inputs=444，80/6）。出包前在当前树重跑 21 步离线电池（`build/next-round/dist-verify-p80-20260929`，`BATTERY steps=21 failed=0`）：V01 144/0、V02 21/0、V03 35/0、V04 50/0（findings=3）、V04 重传 48/0、V05 55/0、S3 修后 22/0（harnessMismatches=0）、S2 15/0、发送边界 6/0、绑定 6/0、准入 4/0、检查点 5/0、策略门 `reachable=130 unreachable=0` + `rows=129 audited=129 planned=0 deltas=52`、native 夹具 105/0、DTO up to date、Native loader 10/0、Adapter 62/0、宿主离线 22/0、核对器套件 18 项 OK、R12/R13 `infra=PASS protocol=80 recovery=6 failures=0`（5.1）。产物 `dist/EtG-Multiplayer-v0.9.4-p80-sns-20260929.zip`（2,028,094 B、21 条目、ZIP-SHA256 `72E1717F750A6F6825F7D52DE54208E4E002592B45F73D2AC3D49E709E0BC4CD`），打包脚本 `dist/package-p80-sns-20260929.ps1`，stage `dist/pkg-v0.9.4-p80-sns-20260929/`；zip 回读 20 条目逐条哈希一致、`.zip.sha256` 与实算一致、`INSTALLED-UNCHANGED 4886AC71…`。上一包（0.9.2/p79，ZIP-SHA256 `0C4CA0279C00F7C3E3F5C0982A22A630EF6BD1064F9062AB268AD5C4BBB85024`、DLL `E7084C61…`）**已按替代关系从 `dist/` 移除**（zip、`.zip.sha256`、stage、`package-p79-…ps1`），其记录保留在文末 p79 章。

第三轮审查（2026-09-28）：按用户“再审查一轮”仅审查、不改产品代码。新增 **4 项未修复发现：1 项 P1、3 项 P2**，见 `docs/SteamNetworkingSockets第三轮审查_2026-09-28.md`：部分安装仍确认完整 Applied、native context 清理绕过失效归属、活跃快照哈希被全局 8 条历史淘汰、看门狗漏判三类未完成组装。安装、哈希及看门狗已有真实方法离线反例，原生清理为静态完整调用链。S2 本轮复跑仍 **15/15**，Adapter **60/60**；候选 430 项前后 hash 均零改动，上一轮冻结树 413 项也无变化。历史 PASS 不代表这 4 项已修复。

第三轮 S3 修复（2026-09-28 23:00–2026-09-29）：S3-01～S3-04 的 4 项发现**全部修复**，全部走"冻结树反例 → 修后转正"双跑：S3 抽取式夹具 `s3-baseline-prefix-20260928-233003`（3 正对照 PASS + 6 缺陷 contract FAIL，`harnessMismatches=0`）→ `s3-baseline-postfix-20260928-234639`（**18/18**）；S3-02 native 夹具 34/8 → 56/0、managed A65 60/1 → 61/0。受影响套件复跑：Adapter 61/61、Native loader 10/10、S2 组合 15/15、发送边界 6/6、绑定 6/6、准入 4/4、检查点 5/5、策略门 `unreachable=0 rows=129 audited=129 planned=0 deltas=52`。候选 `r8-92ce94603495-p79-3000eb`（inputs=432），`BUILD-OK NOT-DEPLOYED`，R12/R13 通过。**审批口径：这是离线修复完成，运行时门（真实 SDK、双账号、四端、弱网、VM）仍未过**；R4 contracts 在 BuildOnly 下不可跑（要求 build 与已部署 DLL 同 hash），R12/R13 需 5.1（与"一律 PS7"冲突，已知阻塞）。完整记录见文末「第三轮 S3-01～S3-04 修复」。

V01 离线组合（2026-09-29 01:00–01:20）：清单 §5 的 V01「真实接收积压 → 恢复全链」以抽取式组合夹具结案（`tests/test_v01_recovery.ps1` + `tests/V01RecoveryTests.cs`，C01–C10），`V01 checks=144 failures=0`（`v01-recovery-20260929-010337-076-4fd6ece6`），**产品源码零改动**（只加测试/夹具）。实测发现：接收积压溢出分支（`pumpOverflow` / `"receive-backlog-overflow"`）在当前预算结构下**结构上不可达**（排空段与原生读段共享 `attempts` 预算 ⇒ 队列一深原生读段整段被跳过），故接收路径不会产生 untolerated 丢失记账；升级→恢复链由发送侧闸门在 C07 覆盖（31/32、去重、主机与客户端两条分支）。**无 Steam/无网络/无 Unity**，边界见文末「V01」章。

V04 / V05 离线收口（2026-09-29 02:00–02:45）：V04 生产者处置矩阵（`tests/test_v04_producers.ps1` + `tests/V04ProducerTests.cs`，P01–P05，**50/0**，findings=3）确认全仓只有 `TrySendWorldPacketToPeer`（`src/EtgMultiplayerGoopBaseline.cs:827`）与 checkpoint 分片（`src/EtgMultiplayerCheckpointTransfer.cs:161-192`）真正消费 `SendResult`，其余 void 包装靠业务后置状态兜底；逐条核实 9 条审计「修复路径 unknown」行后，**实修两条无兜底 opcode**：0x9D（主机保留 128 份移除包 + 判重分支定向补发 + 客户端 3s 重发宣告 + 30s 窗口停止）与 0x5A（撤回改待发队列 + 3 次总尝试预算 + 移除广播落地即收工），并修正 `src/EtgMultiplayerTransportPolicy.cs:134-135` 的「SDK 不补发」注释矛盾；见证 `tests/test_v04_retransmit.ps1` **42/0**，并在机械逆向还原的修前树上跑出 **5 条 pin FAIL** 证明断言非恒真（该树是还原树、不是历史快照）。V05 native 写路径归属收紧：`EgmNet_CloseConnection`(:2715-2736)/`EgmNet_SendMessages`(:2993-3073) 新增 token 归属闸门（MISMATCH 不碰对象、GONE 只摘登记、UNVERIFIED 保留历史行为并计数），头文件补单所有者/串行契约注释（ABI 4 未变、buildId 2026092801）；native 夹具 `-PostFix` **102/0** vs `-PreFix` **71/19**。全量受影响套件复跑全绿（V01 144/0、V02 21/0、V03 35/0、V05 55/0、S2 15/0、Adapter 62/0、Native 10/10、发送边界 6/0、绑定 6/0、准入 4/0、检查点 5/0、策略门 exit 0），候选 `r8-2f5cf218bd71-p79-47054c`（inputs=444），R12/R13 `infra=PASS failures=0`。**离线修复完成，运行时门未过**（无 Steam/双账号/Unity/四端；D6 安装队列有界性记未解释项，边界见文末「V04/V05」章）。

VM 实跑：AppID 480 双账号 managed 宿主（2026-09-29 08:44–09:35，真实 Steam + 真实 VM）：首次在真实 Steam runtime、两个真实账号（A `76561198983401411` 本机 / B `76561198634611182` VM）上取得**双方 PASS**。`pair-live-20260929-0935`：`PAIR_RESULT PASS`、两端 `status=PASS exitCode=0`、四 lane 账 `sent=received=remoteApplied=[8,8,8,384]`、drain 均为自身新鲜零队列读数（join `peerGoneAt=6.2812434 > evidenceAt=5.3493928`、host `peerGone=false`）、资源全零（`liveConnections/livePollGroups/liveListenSockets/liveBuffers/doubleFreeDetected/foreignFreeCallbacks=0`、`bytesTruncated=0`）、context 关闭后 `depth=0 dropped=0 abandoned=0 stale=0`。前两轮失败暴露两个真实缺陷并已修：① guest 宿主 EXE 自检自己目录的 `package.json` ⇒ 投递必须是**六个**文件（`pair-live-20260929-0850`，guest 0.6 s 内 FileNotFoundException、主机有界超时 exit 4）；② 联合核对器 `validate_drain` 的 `peerGone` 比较方向写反（`0 < peerGoneAt <= evidenceAt`），把合法的“先取证、后丢对端”判失败 ⇒ 改为 `peerGoneAt >= evidenceAt`，并补合成用例（该套件此前因缺 `finishDrain` 块直接报错）⇒ `py -3.13 -m unittest discover -s tests/steam-pair` **11/11 OK**、H01 见证探针重跑 `DRAIN_GUARD failures=0`（`pair-live-20260929-0921` 即由此暴露）。**边界**：`productVerified=false`、`route=unknown`（QEMU user-mode NAT）、一主一客单轮、无重连/换楼/四端/弱网/公网 SDR、无游戏内验收；产品源码零改动 ⇒ 候选 `r8-2f5cf218bd71-p79-47054c`（inputs=444）不变。

VM 实跑第二轮：H01 重连轮次 + 产品 tracker/governor bulk 阶段（2026-09-29 09:14–09:43，真实 Steam + 真实 VM）：`--cycles 3`（每轮新 generation/新 token、退休回执探针必须被拒）与 `--bulk-datagrams 48`（每轮真 `BaselineTransferTracker` + `FrameWorkGovernor` 单向 48 KiB）已落地。第一次带 bulk 的实跑 `pair-live-20260929-0928` **失败并定位到真实缺陷**：每轮 bulk 的第三方排空窗口是结构性竞态（host 自证排空即关连接，对端 `PeerStatsPolls` 在对端消失后不再前进 ⇒ join 永远拿不到自身新鲜读数，cycle2 以 0.2 s 之差判 `PEER_LOST`）。改为**确定性回执握手**：新增 `BulkReceipt`（lane 1，载荷 `<bytes>:<checksum16>`），host 必须读到对端回执（轮次/字节/校验和逐项相等）才关闭并记 `remoteReceipt`，join 发完回执等对端关闭并记 `receiptSent/peerClosedAfterReceipt`；对端先消失立即显式失败。重跑 `pair-live-20260929-0940` **PASS**（57.8 s，两端 exit 0）：3 轮 token `[1,2,3]`、每轮 host `remoteReceipt` 校验和与本轮一致（`27fce6f28aa48b25` / `c6984b7b9e708b25` / `e4305e486e38eb25`，均 49152 B）、host 账本全零（`trackerActiveAfter/trackerSnapshotBytesAfter/bulkPendingBytesAfter/peerPendingBytesAfter/bulkWindowViolations=0`、`started==done==48`）、join `peerClosedAfterReceipt=true` 且 `peerGoneAt>=receiptSentAt`、`verification.status=PASS cyclesVerified=true`。产品源码未改 ⇒ 候选不变。另补两条自检：`--cycles 3 --bulk-datagrams 0`（`pair-live-20260929-0939-nobulk`）PASS 且核对器把 bulk 缺口如实写进 `notVerified`；`--cycles 5 --bulk-datagrams 48`（`pair-live-20260929-0941-c5`）PASS，5/5 轮回执握手（`peerClosedAfterReceipt`）与退休回执探针 `1/1/0` 判据成立。

第二轮修复（2026-09-28 19:25–19:50）：S2-01～S2-04 的已复现缺陷已修复，组合离线测试 **15/15**；同一组 R201–R205 正确性断言在修前源码上 **0/5**、修后 **5/5**。当前候选 `r8-11f5db335cc0-p79-24d207`（inputs=430），R12/R13 均通过，`BUILD-OK NOT-DEPLOYED`。这不是整份验收细则或真实联机验收完成；剩余缺口见文末“第二轮 S2 修复”。修前备份 `build/next-round/s2-fix-backup-20260928-192553` 与原审查冻结快照均保留。

| 任务 | 状态 | 证据 / 备注 |
| --- | --- | --- |
| S3-01 部分安装仍发送完整 Applied | ✅ 已修复（离线，P1） | 加入安装 claim 台账（Expected/Seen/Written/Dropped/Wanted/Covered）与覆盖发布门，只有本次快照实际装齐才发 Applied 并记 verified；R301 修前复现（`s3-baseline-prefix-20260928-233003`：3 正对照 PASS + 6 缺陷 contract FAIL）→ 修后 18/18（`s3-baseline-postfix-20260928-234639`、`harnessMismatches=0`）；**真实 SDK/双账号未过** |
| S3-02 native context 兜底清理的归属 | ✅ 已修复（离线，P2） | native 登记带 token（`EgmTrackedConnection`）+ 清理分类器（gone/mismatched/unverified/close-failed/closed），失配只按所有权退休；native 夹具（真实接口 + 桩对象）34/8 → 56/0（`s3-02-native-pre-verify-234831` / `s3-02-native-post-verify-234829`），managed A65 60/1 → 61/0（`s3-02-managed-pre-verify-234843` / `…-post-verify-234842`）；**未在真实 SDK 上做误关闭实验**，导出契约未变（27 exports / ABI 4） |
| S3-03 活跃快照的确认哈希寿命 | ✅ 已修复（离线，P2） | 哈希寿命绑定 transfer 引用（新增 `PruneSentBaselineAggregates`/`ReleaseSentBaselineAggregate`，受保护时不淘汰、最后引用结束才回收），硬上限保留且未改大 8；R302 修前 8 份改判 FAIL、7 份对照 PASS，修后 AGGREGATE_SHARED 用例覆盖共享快照与释放（同 `s3-baseline-postfix-20260928-234639`） |
| S3-04 未完成组装的看门狗 | ✅ 已修复（离线，P2） | 新增显式阶段 `GoopBaselinePhase`（AwaitingParts/AwaitingEnd/Installing），看门狗按阶段与分片/End 完整性判定、有效新分片才推进计时；R303 三类停滞（零分片/每块缺分片/缺 End）修前不重拉、修后均重拉，缺整块正对照保留；**慢而持续进展的长跑未测** |
| V01 真实接收积压 → 恢复全链（清单 §5） | ✅（离线） | 抽取式组合夹具 `tests/test_v01_recovery.ps1` + `tests/V01RecoveryTests.cs`（C01–C10：真 `PumpReceive` + 真 adapter + staging/deferred + 真 `NoteUntoleratedDrop`/`ProcessTransportRecovery`）`V01 checks=144 failures=0`（`v01-recovery-20260929-010337-076-4fd6ece6`）。**实测结论：接收积压溢出分支结构上不可达**（判溢出的代码位置不会执行 ⇒ 接收路径不产生 untolerated 丢失记账；升级→恢复链由发送侧闸门在 C07 覆盖 31/32、去重与两条分支）。**无 Steam/无网络/无 Unity**，边界见文末「V01」章 |
| V02 安装与全部清理出口（清单 §5） | ✅（离线） | 抽取式组合夹具 `tests/test_v02_teardown.ps1` + `tests/V02TeardownTests.cs`，**21/21**（`v02-teardown-20260929-013454-300-fc749624`）：A01–A09 安装失败矩阵与对称清理（方法体逐字取自 `src/EtgMultiplayerSteamBridge.cs:204-329`）、B01–B04 传输清理出口（真 `BeginListen`/`CloseAll`/`CloseRecord`/`Dispose`，poll group 半成功由 `CloseAll` 兜底）、C01–C05 三类 transfer（Send/Suspended/Complete）与退房漏斗（真 `ClearGoopBaselineSender`→`AbandonAll`）、D01–D03 迟到回调/一次性终态（真 `HandleEvent` 守卫 + `ReconcileOwnedRecords`）。**无 Steam/无 Unity/无真实 DLL**；缺口：真实 SDK 误关闭实验、双账号、四端 |
| V03 关键事件溢出（清单 §5） | ✅（离线：managed 全绿 + native 上限补覆盖；native 事件队列溢出**不可达**已写清范围） | managed 夹具 `tests/test_v03_events.ps1` + `tests/V03EventTests.cs`，**35/35**（`v03-events-20260929-014220-895-1ac999fc`）：E01 溢出丢最旧（300 事件 → `EventsPumped=300`/`EventsDropped=44`、存活 256 全为最新、`BridgeErrors=0`）、E02 容量边界 257→丢 1、E03 一次性 reported 标志 ⇒ 不重报但 `GetStats().EventsQueued/EventsDropped` 可见（`:sockEv=` 读数）且 `Connections=300` 权威状态不受影响、E04 终态通知只保住队列容量（`EventsDropped=344`，被丢通知的 peer 仍 `IsPeerConnected=false`）、E05 排空恒为单槽（`MaxEventsSeen=1`）+ 范围声明。native 侧 128 连接上限由 `native/steamnet_bridge/tests/registry_fixture.cpp` 新增 `Case08` 覆盖（第 128 条接受、第 129 条 `EGMT_ERR_INTERNAL` + `EGMT_STAGE_CONNECT` + detail "registry is full" + `CloseConnection("registry-full")` + 无句柄外泄）：post `checks=69 failures=0`（`v03-native-post-20260929-019`）、pre `checks=47 failures=8`（`v03-native-pre-20260929-019`，8 条为既有 S3-02 反例，Case08 两模式全过 ⇒ 与 S3-02 修复无关） |
| V04 生产者处置矩阵 + 关键失败注入 + 三 peer 公平性（清单 §5） | ✅（离线：矩阵 + 两个无兜底 opcode 实修 + 见证与反向检测） | 矩阵夹具 `tests/test_v04_producers.ps1` + `tests/V04ProducerTests.cs`（P01–P05）**50/0 findings=3**（`v04-producers-20260929-023633-461`）：全仓只有 `TrySendWorldPacketToPeer`（`src/EtgMultiplayerGoopBaseline.cs:827`）与 checkpoint 分片（`src/EtgMultiplayerCheckpointTransfer.cs:161-192`）消费 `SendResult`；P02 Failed ⇒ `outboxDropped=1`/`trackerAbandoned=1`、P03 NotConnected ⇒ `Suspended` + `superseded=1` 字节守恒、P04 `FAIRNESS peer0=6 peer1=21 peer2=21 deferred=6 dropped=0 stuckCursor=0 healthyActive=3`。9 条审计 unknown 行核实后**实修两条无兜底**：0x9D（`src/EtgMultiplayerChestCarry.cs`：主机留 128 份 + 判重定向补发 + 客户端 3s 重发宣告 + 30s 窗口停止）与 0x5A（`src/EtgMultiplayerPickups.cs`：撤回待发队列 + 3 次总尝试预算 + 移除广播落地即收工）。见证 `tests/test_v04_retransmit.ps1` **42/0**（`v04-retransmit-20260929-023339-672`）；同一 runner 在机械逆向还原的修前树上 **5 条 pin FAIL**（`v04-revert-check-20260929`）。**无 Steam/无网络**；P05（超过 `WorkStreamPeers=8` 的 stream 槽位打不开、只有 `MalformedOpens` 可见）只记录、未改产品 |
| V05 native 写路径 token 归属 + 契约差异清单（清单 §5） | ✅（离线：D1/D2 已修、D3/D9 写成契约、D4 探针改路径、D5 核对通过、D6 证伪记未解释项） | `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp` 新增 `EgmLookupConnectionToken`/`EgmVerifyConnectionOwnership` + `EgmNet_CloseConnection`(:2715-2736)/`EgmNet_SendMessages`(:2993-3073) 归属闸门（MISMATCH 不碰对象、GONE 只摘登记、UNVERIFIED 保留历史行为并计数），导出契约/ABI 未变（`diff -u` 只有两处注释 hunk）；夹具 `-PostFix` **102/0** vs `-PreFix` **71/19**（`s3-02-native-post-20260929-022224` / `s3-02-native-pre-20260929-022227`）。P0.4 探针改为只问 `STEAMUTILS_INTERFACE_VERSION`（`SteamUtils011`）；`gen_managed_dto.py --check` ⇒ up to date（重生成后）。**未解释项：整快照信用不约束接收/安装队列，`goopBaselineInstall` 无硬上限**（清单明确本轮不扩大协议）。**无真实 SDK/双账号** |
| VM 实跑：AppID 480 双账号 managed 宿主（清单 §6 H01 / §7.9 L01 的目标验证） | ✅（真实 Steam + 真实 VM；适配器基线 + 重连轮次 + 产品 tracker/governor bulk 阶段 PASS） | 最近：`pair-live-20260929-0940`（3 轮，每轮含 bulk 回执握手）`PAIR_RESULT PASS`，`verification.status=PASS cyclesVerified=true`、`scope` 含 `product tracker/governor bulk phase`、`notVerified=[gameplay, unreliable delivery, four players, public NAT/SDR, weak network]`；此前 `pair-live-20260929-0935`（无 bulk）`PASS`；两轮失败暴露的真实缺陷均已修：投递缺 `package.json`、核对器 drain 比较方向反转、**每轮 bulk 排空窗口的时序竞态**（改为 `BulkReceipt` 确定性握手，见文末章）；**未验证**：公网/弱网/SDR、四端、换楼、游戏内 |
| S2-01 基线大快照与本地高水位自锁 | 已修复，组合离线通过 | 64 KiB 待提交滑窗与共享 snapshot 分账；63/64/65、127/128/129、255/256/257、1024 KiB 均排空，含信封 pending 峰值 64660B；S201/S202/S209、R201/R202 |
| S2-02 per-peer 入口、公平调度、旧连接/楼层回收 | 已修复，组合离线通过 | 按目标准入、轮转发送、挂起立即释放 pending、30s 超时、按旧 handle 清理；S203/S206/S208、R203；完整游戏生成/安装链尚未实测 |
| S2-03 可靠丢失达到阈值后的故障升级 | 已修复，局部组合通过 | 先隔离再排队，安全位置核对对象后摘表并 close；真实广播入口、大厅保位、客户端真实 lobby 退避状态机通过；完整 Receive backlog → 恢复握手链仍待补 |
| S2-04 当前归属不匹配后的记录失效 | 已修复，局部组合通过 | 当前 mismatch 退休旧映射，不 raw-close 新归属；send/accept 前复核；S204/S207/R204；native 查询与操作之间原子校验未新增 |
| R01 事件泵 ABI：单槽合法调用 + 失败上报与安装闩锁 | ✅ | Adapter 27/27（`steam-sockets-20260928-121754-174-20d69c62`）、Native 10/10（`steam-sockets-20260928-121828-163-15c07bed`）、反例转正 A/B（`r01-reverse-witness-20260928041932`） |
| R02 准入查询排除自身（`HasLivePeerForSteamId` + `AdmitSteamIncoming`） | ✅ | Adapter 28/28（`steam-sockets-20260928-122345-612-eb86af5f`）、**产品准入入口离线套件 A53–A56 4/4**（`steam-admission-20260928-170503-014`；改前同一套件 1/4 = `steam-admission-witness-prefix-20260928-1705`）、R12/R13 `infra=PASS failures=0`（候选 `r8-1846bf588336-p79-6805ec` inputs=422）、`build_and_run.ps1 -BuildOnly` = BUILD-OK |
| R03/R04 连接 token 与资源归属（native 四导出、ABI 3→4、checked close、条件删除、staging 清理） | ✅ | Adapter 33/33（`steam-sockets-20260928-125406-365-910935e9`）、Native 10/10（`steam-sockets-20260928-125416-129-02f4e5a9`，N01 `buildId=2026092801 exports=27 abiVersion=4`）、`build_and_run.ps1 -BuildOnly` = BUILD-OK |
| R05 重连与断开范围（稳定 host、显式换 peer、主机复用超时清理、客户端退避） | ✅ | `build_and_run.ps1 -BuildOnly` = BUILD-OK；Adapter 回归 33/33（`steam-sockets-20260928-130354-096-95761e94`）；冻结快照 diff 仅本批 hunk |
| R06/R07 发送契约（SDK 结果映射、cursor 不推进、UDP 非零 offset） | ✅ | Adapter 35/35（`steam-sockets-20260928-131737-256-200931aa`，33→35 = A34/A35）、R12 契约 `infra=PASS failures=0`（`r12-contracts-20260928-131834-955`，U-06 环回实测）、`build_and_run.ps1 -BuildOnly` = BUILD-OK |
| R08/R09 收包校验与时钟对钟（lane/token/长度/准入、双预算、deferred 再授权、SDK 时钟接入） | ✅ | Adapter 38/38（`steam-sockets-20260928-134625-608-145ef8b7`，35→38 = A36/A37/A38）、Native 10/10（`steam-sockets-20260928-134443-006-7c351c7a`）、R12 契约 `infra=PASS failures=0`（`r12-contracts-20260928-134441-709`，候选 `r8-634cf1d0c345-p79-0a6d98`）、`build_and_run.ps1 -BuildOnly` = BUILD-OK |
| P2.4 收包复制与释放（方案 §6.6/§8.2/§8.3） | ✅ | 收包预算 / 逐槽校验 / 释放核对由 R08 覆盖（Adapter 38/38 `steam-sockets-20260928-134625-608-145ef8b7`）；native 侧「每条消息拷贝后立即 `Release`」见 `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp:2829` |
| P2.5 连接尝试记录、回调间隔顺延与关闭顺序（方案 §6.4/§6.5/§6.6/§7.1/§7.3/§7.4） | ✅（离线） | Adapter 43/43（`steam-sockets-20260928-142534-180-cf13952f`，38→43 = A39–A43）、Native 10/10（`steam-sockets-20260928-142606-050-7207043a`）、R12 `infra=PASS protocol=79 recovery=6 failures=0`（`r12-contracts-20260928-142622-733`，候选 `r8-6cf53f287b7d-p79-8a3c46` inputs=419）、`build_and_run.ps1 -BuildOnly` = BUILD-OK；**运行时双账号门未过**（见文末 P2.5 章「诚实边界」） |
| P3 全 opcode 策略定版 + 表驱动发送边界 + §8.4 收包宽容度/per-peer 背压（方案 §8.4/§9.3/§9.5/§9.6） | ✅（离线） | 策略门 `rows=129 audited=129 planned=0 deltas=52 reasons=0`（`GATE_EXIT=0`）、Adapter **46/46**（`steam-sockets-20260928-152403-244-4a662663`，44→46 = A45/A46）、Native 10/10（`steam-sockets-20260928-152445-684-ed87c711`）、R12 `infra=PASS protocol=79 recovery=6 failures=0`（`r12-contracts-20260928-152505-964`，候选 `r8-1a678f67242b-p79-eec65b` inputs=419）、`build_and_run.ps1 -BuildOnly` = BUILD-OK；**运行时四端门未过**（见文末 P3（二）「诚实边界」） |
| P4 per-peer 基线传输、接收信用与重复运输重试（方案 §10） | ✅（离线） | Adapter **52/52**（`steam-sockets-20260928-162758-094-e9dbbba1`，分批 48→49→51→52 = A47–A52）、Native 10/10（`steam-sockets-20260928-162810-750-6d6bd221`）、策略门 `GATE_EXIT=0`、R12 `infra=PASS protocol=79 recovery=6 failures=0`（件三 `r12-contracts-20260928-162145-075` / 件四 `r12-contracts-20260928-162833-647`，候选 `r8-a23d611c4c2b-p79-fffce1` inputs=420）、`build_and_run.ps1 -BuildOnly` = BUILD-OK；**运行时四端门未过**（见文末 P4 章「诚实边界」） |
| P5 Legacy 清理与完整真实四端回归（方案 §15.1/§14.4） | ⛔ 阻塞 | 本机可达部分已完成：穷尽触点清单、显式选择/不降级守卫核实、Sockets 模式下跳过 Legacy 自环探针（见文末 P5 章）；**删除 Legacy 与真实四端回归需双账号环境**（副号无 EtG 许可证），届时一并补 P2/P3/P4 的运行时门 |
| P4 后回归：方案 §14.2 既有套件复跑（R13 / Steam 可用性 / 成员 / 目录 / 门厅 / 退出闸） | ✅（离线） | R13 `infra=PASS failures=0`（`r13-contracts-20260928-164411-864`）、可用性 `17 checks / 0 failures`（`steam-availability-20260928-164742-724`，夹具迁移期修复见文末）、成员 `checks=364`、目录 `checks=46`、门厅基线 `failures=0`（两个变异均被捕获）、退出闸 `infra=PASS failures=0`（`exit-gate-contracts-20260928-164415-226`）；原始日志 `build/next-round/regression-20260928/` |
| T01–T28 离线覆盖追踪审计（方案 §14.1）+ 新增用例 A57–A63 与重复元数据键 | ✅（离线，24/28 有证据，4 项留有缺口） | Adapter **59/59**（`steam-sockets-20260928-173620-441-0103f610`，52→59 = A57–A63）、目录套件 `checks=52`（`steam-directory-20260928-173727-816`，46→52 = 重复键 3 断言 × 2 变体）、Native 10/10（`steam-sockets-20260928-173750-250-1b2dc253`）、R12/R13 `infra=PASS protocol=79 recovery=6 failures=0`（`r12-contracts-20260928-173800-147` / `r13-contracts-20260928-173801-570`，候选 `r8-7229bf0cc658-p79-506f7b` inputs=422）、`build_and_run.ps1 -BuildOnly` = BUILD-OK；**遗留 4 项的阻塞类型见文末章「仍未闭合的 T 项」** |
| T01/T02 产品绑定控制流离线证据（抽取式夹具 `test_steam_binding.ps1` + 用例 B01–B06） | ✅（离线，T01/T02 的桥侧缺口已闭合） | 夹具 `BINDING_RESULT pass=6 fail=0`（`steam-binding-20260928-175450-969`）、改前冻结快照抽取失败（`steam-binding-witness-prefix-20260928`：`NoteSteamBoundPeerDisconnected` defs=0，当前 11/11）、候选 `r8-f9cd286d1f4e-p79-2150fc` inputs=424、R12/R13 `infra=PASS protocol=79 recovery=6 failures=0`（`r12-contracts-20260928-175750-720` / `r13-contracts-20260928-175752-325`）、`build_and_run.ps1 -BuildOnly` = BUILD-OK；**只改测试，产品源码未动** |
| §14.3 原生 POC N04–N13 在 ABI 4 桥上实跑（AppID 480 宿主） | ✅（离线） | 重建 `13 headers verified` / `27 exports verified (dumpbin)` / `buildId=2026092801 abiVersion=4`；探针 `== summary: 246 checks, 0 failed`（exit 0，证据 `native/steamnet_bridge/build/evidence/p5-abi4-testhost480-probe.txt`）；托管 Native 10/10（`steam-sockets-20260928-180452-408-0705ffc0`，N01 `exports=27 dtos=29 abiVersion=4`）；**产品源码零改动**；运行时四端门仍未过 |
| T17/T21 检查点发送游标：产品哨兵修复（`passCompletedAt` 默认 `-1f`）+ 抽取式夹具（`test_checkpoint_sender.ps1` + C01–C05）+ R12 夹具改绑回环（Windows 防火墙弹窗） | ✅（离线） | 游标夹具 `CHECKPOINT_RESULT pass=5 fail=0`（`checkpoint-sender-20260928-182513-978`；改前对照 `pass=4 fail=1`，`checkpoint-sender-witness-prefix-20260928`）、Adapter 59/59（`steam-sockets-20260928-182543-113-a2df3e8d`）、Native 10/10（`steam-sockets-20260928-183421-295-c5ade5be`）、策略门 `GATE_EXIT=0`、R12 `infra=PASS failures=0`（`r12-contracts-20260928-183343-550`，run.log 新增「binds loopback only」PASS 行）、R13 `infra=PASS failures=0`（`r13-contracts-20260928-183420-539`）、`BUILD-OK NOT-DEPLOYED`；候选 `r8-a29cf6bcf26c-p79-8899e5` inputs=426 |
| T10/T20 信封解码与上行发送边界的离线证据（用例 A64 + 抽取式夹具 `test_send_boundary.ps1` + D01–D06） | ✅（离线，T10/T20 已闭合，只改测试） | Adapter **60/60**（`steam-sockets-20260928-185136-848-78b82944`，59→60 = A64）、发送边界夹具 `SEND_BOUNDARY_RESULT pass=6 fail=0`（`send-boundary-20260928-185028-166`）、Native 10/10（`steam-sockets-20260928-185145-925-348a676f`）、策略门 `GATE_EXIT=0`（`rows=129 audited=129 planned=0 deltas=52 reasons=0`）、候选 `r8-22e60a58fc48-p79-53e4b4` inputs=428、R12/R13 `infra=PASS protocol=79 recovery=6 failures=0`（`r12-contracts-20260928-185214-939` / `r13-contracts-20260928-185216-269`）、`build_and_run.ps1 -BuildOnly` = BUILD-OK |

**全局边界（2026-09-28 口径）**：**原生层**（bridge 的 socket pair、4 lane、poll group、发送归属、错误路径、churn、fake lag/loss、真 P2P 自会合、卸载重载——N04–N13）已在真 Steam 运行时上实测（AppID 480 独立宿主，最近一次 ABI 4 = 246 checks / 0 failed，见文末「§14.3 原生 POC」章）。**托管与游戏会话流程**（adapter 在真实 listener/connect/accept 上的行为、双账号握手与恢复）仍未在运行时触发过：本机证据止于 DTO 级假件、方法抽取式夹具（准入/绑定套件）与真 bridge 的装载/探针，这些缺口属于 P2/P3/P4 的运行时门与 P5。Legacy 仍保留，未达门槛前不切默认后端。

---

## P0.0 环境与既有资产侦察 ✅

### 完成内容

在动任何代码之前，先把"能不能做"的硬前提测清楚，避免按文档假设施工。

1. **C++ 编译器可用**：Visual Studio 生成工具 2022（BuildTools），MSVC `14.44.35207`，
   `C:/Program Files (x86)/Microsoft Visual Studio/2022/BuildTools/VC/Auxiliary/Build/vcvars64.bat` 存在，
   Windows SDK `10.0.19041.0` / `10.0.26100.0` 可用。⇒ native bridge 可以本地编译。
2. **Steamworks 官方 SDK 未随游戏分发**：全盘 `steam_api.h` / `steam_api_common.h` 搜索为空；
   `https://partner.steamgames.com/downloads/steamworks_sdk.zip` 与
   `https://steamcdn-a.akamaihd.net/client/installer/steamworks_sdk*.zip` 都需要 Steamworks 开发者登录，
   匿名下载返回 HTML 登录页（HTTP 200 但内容是网页，不是 zip）。
3. **改用 Valve 公开仓库固定版本**：`ValveSoftware/GameNetworkingSockets`，
   commit `a424b7db649438acafb60c99cae6667587c42732`（2026-08-26），
   取 `include/steam/*.h` 共 10 个头文件，SHA256 记录在
   `multiplayer_mod/native/steamnet_bridge/SDK_HEADERS.sha256`。
   该头文件集声明的接口版本：`SteamNetworkingSockets012`、`SteamNetworkingUtils004`、
   `SteamNetworkingMessages002`。
4. **游戏自带 `steam_api64.dll` 的导出表**（PE 导出表直接解析，690 个导出名）：
   - **没有** `SteamAPI_ISteamNetworkingSockets_*` 任何导出；
   - **没有** `SteamInternal_FindOrCreateUserInterface`；
   - **有** `SteamAPI_ISteamClient_GetISteamGenericInterface`、`SteamClient`、
     `SteamAPI_GetHSteamUser`、`SteamAPI_GetHSteamPipe`；
   - 旧接口仍在：`SteamAPI_ISteamNetworking_SendP2PPacket` 等。
   - 文件版本信息：`InternalName = Steam Client API (buildbot_steam-rel-win64-builder...)`，
     日期 2024-12-18 → 官方构建，非第三方模拟（无 Goldberg/SSE 痕迹）。
5. **Steam 客户端本体支持新版接口**：解析 `C:/Program Files (x86)/Steam/steamclient64.dll` 字符串池，
   发现 `SteamNetworkingSockets001`…`SteamNetworkingSockets013`、
   `SteamNetworkingUtils001`…`004`、`SteamNetworkingMessages002`。
   ⇒ **结论按方案 §4.2 第 4 条处理**：不能因旧 DLL 缺静态导出就断言"接口不存在"，
   必须走 `ISteamClient::GetISteamGenericInterface` 运行时探针实测。
6. **游戏自带的 Steamworks.NET 绑定没有 Sockets 类型**：
   `EtG_Data/Managed/Assembly-CSharp-firstpass.dll` 中 `NetworkingSockets` / `NetworkingUtils` /
   `NetworkingMessages` 命中数均为 **0**；接口版本字符串只有
   `SteamClient017 / SteamFriends015 / SteamGameServer012 / SteamMatchMakingServers002 / SteamUser018 / SteamUtils007`。
   ⇒ 这印证了方案 §4.1 选窄 bridge 的判断：C# 侧没有现成的 Sockets 类型可用，
   只能经 Mod 自有 native 库。
7. **游戏原生绑定 `EtG_Data/Plugins/CSteamworks.dll`** 从 `steam_api64.dll` 导入 29 个符号，
   其中已含 `SteamClient` 与 `SteamAPI_GetHSteamUser` / `GetHSteamPipe`，
   全部走 `LoadLibrary` + `GetProcAddress` 的动态路径（导入表里只有 `KERNEL32` 的 `LoadLibraryW/GetProcAddress`；
   对 `steam_api64.dll` 是静态导入）。
8. **既有测试设施可用**：`multiplayer_mod/tests/steam-sockets/` 已存在实施方案第 14 章配套夹具
   （`Contracts.cs` / `FakeNativeBridge.cs` / `FixtureTests.cs` / `CandidateTests.cs` /
   `TestSupport.cs` / `RunnerControlCandidates.cs` / `README.md`）与两个入口脚本。
   实测 `-Mode Fixture`：`PASS F01`–`PASS F14`，`SUMMARY scope=fixture-self-test pass=14 fail=0 blocked=0 productVerified=false`，
   `STEAM_SOCKETS_EXIT 0`。

### 修改文件

- 新增 `multiplayer_mod/native/_sdk_probe/`（临时侦察用头文件，后并入 `native/steamnet_bridge/include/steam/`）
- 新增 `multiplayer_mod/native/steamnet_bridge/include/steam/`（10 个固定版本头文件）
- 新增 `multiplayer_mod/native/steamnet_bridge/SDK_HEADERS.sha256`

### 验证结果

| 项 | 命令/方式 | 结果 |
| --- | --- | --- |
| MSVC 工具链 | `vswhere -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64` | `C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools` |
| 旧 DLL 无 Sockets 静态导出 | PE 导出表解析 | 690 导出，`SteamAPI_ISteamNetworkingSockets_*` = 0 |
| 客户端支持新版接口 | `steamclient64.dll` 字符串池 | `SteamNetworkingSockets001..013`、`SteamNetworkingUtils001..004` |
| 托管绑定无 Sockets 类型 | `Assembly-CSharp-firstpass.dll` 字符串池 | `NetworkingSockets` = 0 |
| 夹具设施 | `tests/test_steam_sockets.ps1 -Mode Fixture` | 14/14 PASS，退出码 0 |

### 遇到的问题

- **拿不到 Steamworks 官方 SDK**：下载需开发者登录。处理：P0 用 Valve 公开仓库固定 commit 的头文件做
  语义与接口版本对照；接口版本号以**运行时实际回报**为准（见 P0.2），不以头文件假设为准。
  方案 §14.3 明确"公共开源头文件只能帮助校对语义"，因此这一步不把公开头文件当成兼容性证明。
- **Steam 客户端当前未运行**（`tasklist` 无 `steam.exe`）：任何真实 runtime 探针（含 `SteamAPI_Init`）
  都需要 Steam 在跑，P0.2 起需要先启动 Steam 并用真实账号登录。

### 下一步计划

- P0.1：落地 bridge 骨架（C ABI 头文件 + `EgmNet_ProbeCapabilities` 最小实现）并编译通过。
- P0.2：在真实 Steam runtime 上取接口（`GetISteamGenericInterface` 探针），输出方案 §4.2 要求的全部字段。

---

## P0.0b 修改前代码备份 ✅

### 完成内容

按要求在动代码前先做备份（用户要求"只需要备份实际代码"）。

### 修改文件

- 新增 `挺进地牢联机mod代码备份/multiplayer_mod-code-20260927-215407.7z`

### 验证结果

打包范围＝`src/` `tests/` `tools/` `native/` + `build_and_run.ps1` + `refactor_v2.py` + `refactor_v3.py`；
排除可再生产物（`.codegraph` 222 MB、`decompiled/`、`build/`、`docs/`、`tests/assets`、`tools/BepInEx_x64.zip`、`__pycache__`）。
`7z t` 完整性检查：`Folders: 12  Files: 437  Size: 12977448  Compressed: 3009694`，`Everything is Ok`。

### 遇到的问题

无。

### 下一步计划

进入 P0.1。

---

## P0.1 bridge 骨架 + EgmNet_ProbeCapabilities 最小实现，编译通过 ✅

### 完成内容

按方案 §4.2 的"先证明能加载、能自检 ABI、能取接口"三关，落地了一个**独立可加载的 native bridge**，
它不链接 `steam_api64.lib`、不拥有 Steam 生命周期、不猜任何接口版本字符串。

1. **C ABI 契约**（`include/etgm_steamnet_bridge.h`）：固定 `EGMT_CALL = __cdecl`、`#pragma pack(push,8)`、
   固定宽度整数、布尔走 `int32_t`、禁止 C++ 异常跨 ABI；导出只有两个：
   - `int32_t EGMT_CALL EgmNet_GetAbiLayout(EgmNetAbiLayout *outLayout)`
   - `int32_t EGMT_CALL EgmNet_ProbeCapabilities(const EgmNetProbeInput *inProbe, EgmNetProbeResult *outResult)`
   错误码 `EGMT_ERR_*`（OK=0、INVALID_ARGUMENT=-1、ABI_MISMATCH=-2、STEAM_RUNTIME_MODULE_MISSING=-3、
   STEAM_RUNTIME_NOT_INITIALIZED=-4、STEAM_EXPORT_MISSING=-5、INTERFACE_UNAVAILABLE=-6、INTERNAL=-7、
   NOT_IMPLEMENTED=-8、UNSUPPORTED_ARCHITECTURE=-9、BUFFER_TOO_SMALL=-10）；
   失败阶段 `EGMT_STAGE_*`（NONE/ARGUMENTS/RUNTIME_MODULE/RUNTIME_EXPORTS/RUNTIME_INITIALIZED/
   SOCKETS_INTERFACE/UTILS_INTERFACE/LOCAL_IDENTITY/INTERNAL）。
2. **运行时加载器**（`src/etgm_steam_api_loader.h`）：只动游戏已拥有的 runtime，
   **从不 `SteamAPI_Init`/`SteamAPI_Shutdown`**，全部符号走 `GetProcAddress`，模块**永不 FreeLibrary**。
   加载顺序：`GetModuleHandleW(L"steam_api64.dll")` 优先（进程内已加载的永远优先），
   否则 `LoadLibraryExW(游戏目录\steam_api64.dll, NULL, LOAD_WITH_ALTERED_SEARCH_PATH)`；
   校验映射镜像头的机器类型与宿主一致；记录模块路径/文件版本/sizeOfImage/TimeDateStamp。
3. **接口获取方式**（关键决策）：**不使用** `SteamAPI_ISteamNetworkingSockets_*` 静态导出
   （P0.0 已证零售 DLL 里没有），也**不猜 vtable**，而是走
   `SteamClient()` → `SteamAPI_ISteamClient_GetISteamGenericInterface(hUser, hPipe, version)`，
   只请求**编译期版本**（`SteamNetworkingSockets012` / `SteamNetworkingUtils004`），**绝不回退老版本**。
4. **本地身份由 C# 侧传入**：`EgmNetProbeInput{uint32_t structSize; uint32_t abiVersion; uint64_t gameSteamId;}`
   里的 SteamID 由调用方给（mod 已有 `src/EtgMultiplayerSteamBridge.cs:120` 的 `SteamUser.GetSteamID()`）。
   原先 native 侧那段循环猜 `"SteamUser023".."SteamUser018"` 的代码**已删除** —— 方案禁止猜版本串，两侧都不猜。
5. **SDK 头文件固定**：`include/steam/` 10 个头文件 + `SDK_HEADERS.sha256`（每次构建前强制校验，不符即失败）。
6. **构建脚本 `build_bridge.ps1`**：校验头文件 hash → vswhere 定位 MSVC → `cl.exe` → `link.exe` →
   编译诊断宿主 → 导出表校验（dumpbin 优先，失败回退 `tools/pe_exports.py`；两者都没有则**抛错，绝不报成功**）。
7. **诊断宿主 `probe/etgm_bridge_probe.cpp`**：自带**独立**的 41 项字段表（name/size/offsetof），
   与 bridge 回报的 `EgmNet_GetAbiLayout` 逐项比对 —— 消费者侧独立视角，能抓出两边编译选项不同导致的 packing 漂移。

### 修改文件

- 新增 `multiplayer_mod/native/steamnet_bridge/include/etgm_steamnet_bridge.h`
- 新增 `multiplayer_mod/native/steamnet_bridge/include/steam/`（10 个 Valve 头文件）
- 新增 `multiplayer_mod/native/steamnet_bridge/SDK_HEADERS.sha256`
- 新增 `multiplayer_mod/native/steamnet_bridge/src/etgm_steam_api_loader.h`
- 新增 `multiplayer_mod/native/steamnet_bridge/src/etgm_steamnet_bridge.cpp`
- 新增 `multiplayer_mod/native/steamnet_bridge/probe/etgm_bridge_probe.cpp`
- 新增 `multiplayer_mod/native/steamnet_bridge/build_bridge.ps1`
- 新增 `multiplayer_mod/native/steamnet_bridge/tools/pe_exports.py`
- 产物 `multiplayer_mod/native/steamnet_bridge/build/x64/Release/etgm_steamnet_bridge.dll`（154,624 字节）
- 产物 `multiplayer_mod/native/steamnet_bridge/build/x64/Release/etgm_bridge_probe.exe`（156,672 字节）

### 验证结果

| 项 | 命令/方式 | 结果 |
| --- | --- | --- |
| 固定头文件 hash | `build_bridge.ps1` 第一步 | 10 个头文件校验通过 |
| MSVC 定位 | `vcvars64.bat` | `C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools`，toolset 14.44.35207 |
| 编译 | `build_bridge.ps1` | 成功；仅 2 条 C4819 警告，来自 Valve 头文件版权行的 U+FFFD，与本工程无关 |
| 导出表 | dumpbin `/exports` + `tools/pe_exports.py` 双通道 | `EgmNet_GetAbiLayout` ord 0 rva 0x1F90 `.text`；`EgmNet_ProbeCapabilities` ord 1 rva 0x2330 `.text` |
| ABI 版本 | 宿主 `EgmNet_GetAbiLayout` | `abiVersion=1`、`buildId=2026092701` |
| ABI 尺寸 | 宿主独立字段表 vs bridge 回报 | `sizeof(EgmNetProbeResult)=1472`、`sizeof(EgmNetAbiLayout)=3624`、`sizeof(EgmNetProbeInput)=16`、pointer=8 |
| ABI 字段表 | 逐项 name/size/offset | `compared=41 mismatched=0` |
| 全量自检 | `etgm_bridge_probe.exe` | 16 项检查 **0 failed** |

### 遇到的问题

- **缺陷（已修）：`EgmNet_GetAbiLayout` 把 `abiVersion` 当成输入前置条件。**
  首次自检 6 项 FAIL（`native=ABI_MISMATCH(-2)`、`ABI version agrees (native=0 exe=1)`、
  `size agrees (native=0 exe=1472)`…）。根因：该导出要求调用方预先填对 `abiVersion`，
  但**回报版本正是这个调用的目的**，调用方不可能预先知道。宿主只设 `structSize`（符合约定）→ 必然被拒。
  **判定：宿主是对的，bridge 是错的。** 修复：只把 `structSize` 当输入（不符则返回
  `EGMT_ERR_ABI_MISMATCH`，避免按不同布局越界写），其余成员全部改为输出并在返回前显式清零保留槽位。
  重新编译后 41 项字段与上述全部检查通过。
- **构建脚本踩坑（避免复发）**：把 `cl.exe`/`link.exe` 塞进 `cmd /c "call vcvars64.bat && ..."` 会因路径含空格
  破坏引号（症状：`'"' 不是内部或外部命令`、`'C:\Program' 不是内部或外部命令`）。最终做法是
  **生成临时 `.bat` 后用 `& $batPath` 直接调用**，参数仅在含空格时加引号且不得以反斜杠结尾。
  PowerShell 5.1 的数组字面量**末尾不允许逗号**。
- **`.ps1` 规约**：`build_bridge.ps1` 必须 CRLF + BOM，改完用 `Parser::ParseFile` 验证 `PARSE OK`。
- **警告 C4819 不修**：`include/steam/steamclientpublic.h(1)` 与 `steamuniverse.h(1)` 的版权行含 U+FFFD，
  是 Valve 头文件自带，与本工程代码无关。

### 下一步计划

- P0.2：在**真实 Steam runtime** 上取接口，输出方案 §4.2 要求的全部字段。

---

## P0.2 在真实 Steam runtime 上取得 Sockets/Utils 接口 ✅

### 完成内容

用独立诊断宿主在**零售 `steam_api64.dll`** 上实跑，验证方案 §4.2 第 4 条关卡：
"旧 DLL 静态导出表里没有 `SteamAPI_ISteamNetworkingSockets_*`，但运行时能否取到新接口"。

宿主的加载顺序（与将来游戏内路径分离，互不影响）：
`SetCurrentDirectoryW(游戏目录)` → `LoadLibraryExW(steam_api64.dll, LOAD_WITH_ALTERED_SEARCH_PATH)`
→ `SteamAPI_Init()`（**只有这个独立宿主会 Init**）→ 调用 bridge 的 `EgmNet_ProbeCapabilities`
→ `SteamAPI_Shutdown()` + `FreeLibrary`（诊断进程里桥可卸载；**游戏内永不卸载**）。

### 修改文件

- 无代码变更（本阶段为验证）。证据留档：
  - `multiplayer_mod/native/steamnet_bridge/build/x64/Release/probe-run.txt`（不带账号比对）
  - `multiplayer_mod/native/steamnet_bridge/build/x64/Release/probe-run-account.txt`（带账号比对）

### 验证结果

| 项 | 实测值 |
| --- | --- |
| 宿主 `SteamAPI_Init()` | `1`（成功），handle `user=1 pipe=1` |
| runtime 模块 | `steam_api64.dll`，版本 `2.89.45.4`，sizeOfImage `225280`，TimeDateStamp `1437785760` |
| runtime 路径 | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\steam_api64.dll` |
| `nativeResult` / `failureStage` | `OK (0)` / `none` |
| **Sockets 接口** | `requested=SteamNetworkingSockets012` → `acquired=1 (SteamNetworkingSockets012)` |
| **Utils 接口** | `requested=SteamNetworkingUtils004` → `acquired=1 (SteamNetworkingUtils004)` |
| 本地身份 | `available=1`、`isSteamId=1`、`socketsSteamId=76561198983401411` |
| 账号交叉核对 | 传入 expected `76561198983401411` → `matchesGame=1`（不传则为 `-1`，语义已文档化） |
| relay 状态（只读查询） | `statusQueried=1`、`availability=0`（`Unknown`，因未 InitRelayNetworkAccess，本轮刻意不做） |
| 认证状态（只读查询） | `authentication.availability=1`（`NeverTried`） |
| 回调派发模式 | `callback.deliveryMode=1 (NOT_REGISTERED)` —— P0.1 未接回调，符合预期 |
| lane 支持 | `lanes.supported=0 (UNKNOWN)` —— 待 P0.3 用 CreateSocketPair 实测 |
| 宿主自检 | 17 项检查 **0 failed** |
| SDK 头文件标识 | `sdkHeaderId=GameNetworkingSockets@a424b7db:012/004` |

### 遇到的问题

- **结论性事实**：零售 `steam_api64.dll` 的静态导出表里**确实没有** `SteamAPI_ISteamNetworkingSockets_*`
  （P0.0 已确认 690 个导出中该前缀为 0），但通过 `SteamAPI_ISteamClient_GetISteamGenericInterface`
  在运行时**确实取到了** `SteamNetworkingSockets012` 与 `SteamNetworkingUtils004`。
  ⇒ **后续 bridge 不需要猜任何版本串，也不需要回退旧 API**；方案 §4.2 的接口可用性关卡**通过**。
- 独立宿主是从 `build/x64/Release/` 运行的，因此 `runtime.moduleInGameDir=0`（"模块是否位于游戏目录"这一项
  报的是宿主所在目录与游戏目录的关系，宿主本身不在游戏目录）。游戏内路径下该值应为 1，留待 P0.4 验证。
- 本阶段**刻意不调用** `InitRelayNetworkAccess()` / `InitAuthentication()`：它们会改变全局网络状态，
  属于后续 `EgmNet_InitRelay` 的职责，不应在只读探查阶段触发。

### 下一步计划

- P0.3：验证 callback 派发可达（`SetConfigValue` 注册 `SteamNetConnectionStatusChanged` 等）且**不影响游戏自身**的
  Steam / Lobby 回调；随后用 `CreateSocketPair` 在单 lane / 4 lane 下验证消息 ownership 与 stats。

---

## P0.3（前半）callback 派发可达 + 反复安装/清理 ✅

### 完成内容

方案 §14.3 第 3 关要求"callback 派发确实可达、未破坏游戏/Lobby 回调、反复安装失败能清理"。
为此把 bridge 从"只读 probe"扩成**带状态上下文的常驻接入点**，并在独立宿主上取得实测证据。

1. **ABI 升版 1 → 2**（`EGMT_ABI_VERSION 2u`）。既有 DTO 布局**一个字节都没动**，
   只新增：`EgmNetDtoLayout`、`EgmNetContextConfig`、`EgmNetContextInfo`、`EgmNetEvent`、
   `EgmNetContextStatus`、`EgmNetSocketPairRequest`、`EgmNetSocketPairResult`、`EgmNetConnectionState`，
   以及结果码 `CONTEXT_ALREADY_OPEN(-11)` / `CONTEXT_NOT_OPEN(-12)` / `IDENTITY_MISMATCH(-13)`、
   失败阶段 `CALLBACK_REGISTRATION(9)` / `CONNECTION(10)`。
2. **回调接入方式（关键决策）**：走 **Steam 全局回调注册表** ——
   `SteamAPI_RegisterCallback(sink, SteamNetConnectionStatusChangedCallback_t::k_iCallback /*=1221*/)`，
   **不是** `SetConfigValue(k_ESteamNetworkingConfig_Callback_ConnectionStatusChanged)`。
   理由：该配置值是 **connection 作用域**、且事件可能在创建调用返回前触发，必须逐连接安装；
   而本关要证的是"派发链路可达"这件事本身。全局注册走的是**游戏自己的 pump**
   （`SteamManager.Update` → `SteamAPI_RunCallbacks`），与游戏 Lobby 回调**同一条派发路径**，
   因此它证明的正是游戏内会发生的事；bridge 侧**永不自己 pump**（不新增第二个 `RunCallbacks` 循环）。
   后续实现逐连接 callbacks 时会再回来加 config-value 路径。
3. **`EgmConnectionStatusSink : public CCallbackBase`** —— 自己实现 vtable，**刻意不继承 `CCallbackImpl`**
   （后者的析构函数会调 dllimport 的 `SteamAPI_UnregisterCallback`，而 bridge 不链 import lib）。
   对象是**进程生命周期静态对象**：Steam 注册表持有其指针，context 关闭后仍可能被投递，
   所以绝不销毁；`Run()` 内**双重校验** `m_context == &g_context && g_context.open && m_token == g_context.token`，
   不匹配则计入 `staleCallbackInvocations` 直接丢弃。
4. **回调体只做有界复制**：固定容量 256 的环形队列（`EGMT_EVENT_QUEUE_CAPACITY`），
   满则 `droppedEvents++` 丢弃；**回调线程内不做任何分配、不碰 Unity、不写日志、不进地图像逻辑**。
5. **`EgmNet_OpenContext` 的顺序即安全边界**：参数校验 → 占位 `opening` → 加载并校验 runtime →
   取 Sockets → 取 Utils → **`GetIdentity()` + 账号交叉核对** → 发布 context →
   **最后一步才 `RegisterCallback`**。任何一步失败都在"还没有改过进程全局状态"时返回，
   并把 `failureStage` 报给调用方；成功后才分配 token，失败则 `failedOpens++` 且释放占位。
6. **`EgmNet_CloseContext` 先置 `open=0` 再 `UnregisterCallback`**：令竞争投递被计成 stale，
   而不是被追加进没人再 drain 的队列。第二次用过期 token 调用返回 `CONTEXT_NOT_OPEN` 且**不改动任何状态**。
7. **`EgmNet_CreateSocketPair`**：`laneCount` 0 = 保持默认单 lane，1..8 才调 `ConfigureConnectionLanes`；
   权重全 0 时传 `NULL` 表示等分；`useNetworkLoopback` 在请求里传入、结果里回显（避免日志丢失这个区分）。
8. **宿主侧扩展（`probe/etgm_bridge_probe.cpp`）**：
   - 新增**11 个 DTO 的独立镜像字段表**（共 147 项），逐项 name/size/offset 与 bridge 回报比对；
     另加"字段表末项必须正好落在结构体末尾"的独立校验（bridge 侧也有同样语义的编译期断言）。
   - 新增 context 证据段：注册**宿主自己的 `ProbeSink`**（同样是 1221 号回调），
     用来证明 bridge 的注册**没有挤掉别的 sink**；宿主自己 pump `SteamAPI_RunCallbacks`
     （用 `SwitchToThread()` 让出时间片，不靠 sleep 假设投递时机）。

### 修改文件

- `multiplayer_mod/native/steamnet_bridge/include/etgm_steamnet_bridge.h`
  （ABI v2；新增 8 个 DTO / 3 个结果码 / 2 个失败阶段 / 8 个导出声明）
- `multiplayer_mod/native/steamnet_bridge/src/etgm_steam_api_loader.h`
  （`RegisterCallback` / `UnregisterCallback` 列为**必需**绑定：回调注册属核心运行时 ABI，
  异常的 runtime 应在加载期被拒，而不是在第一个连接事件时才炸）
- `multiplayer_mod/native/steamnet_bridge/src/etgm_steamnet_bridge.cpp`
  （context 段 + sink + 事件队列 + 8 个新导出；`EGMT_BUILD_ID 2026092702u → 2026092703u`）
- `multiplayer_mod/native/steamnet_bridge/build_bridge.ps1`（`$requiredExports` 2 → 10）
- `multiplayer_mod/native/steamnet_bridge/probe/etgm_bridge_probe.cpp`（DTO 镜像核对 + context 证据段）
- 证据留档 `multiplayer_mod/native/steamnet_bridge/build/evidence/p03-context-dispatch-probe.txt`
- 产物 `multiplayer_mod/native/steamnet_bridge/build/x64/Release/etgm_steamnet_bridge.dll`（226,816 字节）
- 产物 `multiplayer_mod/native/steamnet_bridge/build/x64/Release/etgm_bridge_probe.exe`（176,640 字节）

### 验证结果

命令（诊断宿主必须经 64 位解释器启动，裸 `python` 是 32 位 Python37，加载不了 `steam_api64.dll`）：

```
py -3.13 -c "subprocess.run([r'build\x64\Release\etgm_bridge_probe.exe',
  r'build\x64\Release\etgm_steamnet_bridge.dll',
  r'G:\SteamLibrary\steamapps\common\Enter the Gungeon\steam_api64.dll',
  '76561198983401411'])"
```

| 项 | 实测值 |
| --- | --- |
| 全量自检 | **67 项检查，0 failed，退出码 0** |
| ABI 版本 / buildId | `2` / `2026092703` |
| 导出表 | `10 exports verified (dumpbin)` |
| DTO 布局交叉核对 | `dtos=11 fields=147 mismatched=0`（bridge 与宿主各自编译同一头文件，逐字段一致） |
| DTO 负向契约 | dto id 0 被拒、未知 dto id 99 被拒、调用方 `structSize` 不对返回 `ABI_MISMATCH` |
| 接口 | `SteamNetworkingSockets013`、`SteamNetworkingUtils004`，均 `acquired=1` |
| 身份交叉核对 | context 内 `steamid=76561198983401411` = 传入期望值 |
| **派发可达（核心证据）** | 关掉 socket pair 一端 → 存活端收到 `new=ClosedByPeer`：<br>`event seq=2 conn=3904926191 listen=0 old=Connected new=ClosedByPeer end=1000 remoteSteamId=0 dbg=etgm-bridge` |
| 事件字段 | 关闭端收到 `old=Connected new=None`；存活端收到 `old=Connected new=ClosedByPeer`；<br>两条事件的 `contextToken` 都等于当前 token |
| **未挤掉其它 sink** | 宿主自注册的 `ProbeSink` 同样收到 2 次投递，末次 `lastConn=3904926191 lastState=ClosedByPeer` |
| socket pair 初态 | 两端 `exists=1 state=Connected(3)`，**无 Connected 回调**（文档明确，不能等） |
| user data 往返 | 写入 `0x4554474d314e`（=76228275810638），`GetConnectionInfo` 读回一致 |
| 句柄释放 | 两端都 Close 后 `exists=0 state=None`，不报错 |
| 关闭后状态 | `open=0 token=0 sinks=0 depth=0 dropped=0 enq=6 drained=6 stale=0 abandoned=0` |
| 过期 token | 二次 CloseContext 返回 `CONTEXT_NOT_OPEN` 且状态不变 |
| **反复安装/清理** | 关→再开→拿到新 token(2)→再建 pair→**派发仍然可达**→再关，全绿 |
| 并发开二次 | 第二次 `EgmNet_OpenContext` 返回 `CONTEXT_ALREADY_OPEN`，且未干扰已开 context |

### 遇到的问题

- **缺陷（宿主侧，已修）：我自己写的断言"关闭上下文后队列为空"在第二轮循环里判成了 FAIL。**
  现象：`final context status: ... enq=6 drained=5 abandoned=1`。
  根因：第二轮循环关闭 pair 第二端后产生了第 3 条事件，我却在**没 drain 的情况下**直接关 context。
  **判定：bridge 是对的，探针是错的** —— bridge 的行为正是设计意图（关闭时把仍在队列里的事件计入
  `eventsAbandoned` 并丢弃，不静默泄漏，也不留给下一个 context）。
  修复：在关 context 前把第二轮的事件也 drain 掉，让 `abandoned==0` 成为一条**有牙齿的断言**
  而不是一个被测试自己解释掉的数字。修后 `enq=6 drained=6 abandoned=0`，67/67 通过。
- **编译警告（已修）**：`EgmBridgeContext` 前向声明写成 `class` 而定义是 `struct` → C4099。
  前向声明改为 `struct` 后消失。剩下 2 条 C4819 来自 Valve 头文件版权行，**刻意不修**（与本工程无关）。
- **本轮验证范围的诚实边界**：以上是**独立宿主**证据。"bridge 的注册没有挤掉别的 sink"已在注册表层面证实
  （同 id 的两个 sink 都收到相同投递），但**游戏内** Lobby/游戏回调不受影响的端到端确认，
  属于 P0.4（游戏内安装 bridge + 游戏级回归）的范围，本阶段不据此下结论。

### 下一步计划

- P0.3 后半：`CreateSocketPair` 在**单 lane 与 4 lane** 下验证消息 ownership（发送/接收/flags/Release）与 stats，
  并按方案 §13.1 用 `useNetworkLoopback=1` 覆盖本机网络路径与弱网模拟。
- 之后进入 P2P listener + 真实双账号 Connect/Accept/Close，再做 100 轮建立/关闭资源归零压力测试。

---

## P0.3（后半）SocketPair 单 lane/4 lane 消息 ownership 与 stats ✅

### 完成内容

按 `multiplayer_mod/tests/steam-sockets/README.md` §7 的 **N04–N09** 逐条落地为**真机实跑**证据
（不是 C# 假件），并把 bridge 从「只有 context + 事件队列」扩到「可发、可收、可看 lane/连接实时状态、可对账资源」的证据面。

新增的 bridge 证据面（ABI 仍为 v2，既有 DTO 布局一字未动）：

- **消息发送** `EgmNet_SendMessages`：整批一次 `SendMessages`，逐条回报 `messageNumberOrResult`、
  是否被尝试、是否入队、是否被桥收回。`deleteFailedMessages` 的两种语义都实现（0 = 失败的留在数组里由桥释放并记账；
  1 = 全批交给运行时、调用方指针不动）。
- **两套分配模式**（`EgmNetSendRequest::allocateMode`）：
  - `0` = `AllocateMessage(size)`，payload 由运行时分配；
  - `1` = `AllocateMessage(0)` + **桥自持缓冲区 + 桥自持 `m_pfnFreeData`**。这是把「每条消息恰好释放一次」
    从「相信 SDK」变成**可观测事实**的关键：桥的 free 回调能数出被调次数，并能识别重复释放与外来指针。
- **消息接收** `EgmNet_ReceiveMessages`：`ReceiveMessagesOnConnection` 与 `ReceiveMessagesOnPollGroup` 两条路径
  （`connection` 与 `pollGroup` 二选一），**每条消息在填结果结构之前就 Release**，调用方永远拿不到可二次释放的指针。
  槽位容量不足时报 `truncated=1` 且不部分复制，并累计 `bytesTruncated`。
- **poll group**：`EgmNet_CreatePollGroup` / `DestroyPollGroup` / `SetConnectionPollGroup`
  （pollGroup 传 0 = 移出而不加入新组，按 SDK 文档语义）。
- **连接与 lane 统计** `EgmNet_GetConnectionStats`：连接级 ping/质量/收发速率/待发字节/`usecQueueTime`/`usecMaxJitter`，
  加**每 lane 的 pendingUnreliable/pendingReliable/sentUnackedReliable/queueTime**。
- **模块级对账** `EgmNet_GetMessageCounters`：allocated / handedToRuntime / keptBack / releasedByBridge /
  notAttempted / freeCallbacksObserved / **doubleFreeDetected** / **foreignFreeCallbacks** /
  pollGroupsCreated/Destroyed / liveConnections / livePollGroups / **liveBuffers**。
  它是**模块级而非 per-context**，因为 free 回调可能在 context 关闭之后才跑；无 context 时也可读。
- **句柄登记表**：连接与 poll group 各自登记（上限 128 / 32）。`EgmNet_CloseContext` 现在会**先快照、
  再在 context 锁之外**逐条关闭残留连接与 poll group —— 释放 context 锁是必须的，因为关闭连接会排队状态回调，
  而回调 sink 需要那把锁才能看出 context 已经走了。

### 修改文件

- `multiplayer_mod/native/steamnet_bridge/include/etgm_steamnet_bridge.h`
  新增 10 个 DTO（`EgmNetSendEntry` / `SendRequest` / `SendResultEntry` / `SendResult` /
  `ReceivedMessage` / `ReceiveRequest` / `ReceiveResult` / `LaneStats` / `ConnectionStats` / `MessageCounters`）
  与 7 个导出声明；`EgmNetDtoId` 扩到 21 项。
- `multiplayer_mod/native/steamnet_bridge/src/etgm_steamnet_bridge.cpp`
  （1820 → 2885 行）新增上述 7 个导出实现、消息簿记（活缓冲/最近释放环形表/16 个计数器）、
  句柄登记与快照、桥自持 free 回调 `EgmFreeOwnedBuffer`、11 个新编译期断言。
- `multiplayer_mod/native/steamnet_bridge/probe/etgm_bridge_probe.cpp`
  新增 N04–N09 六个实跑段、10 张独立镜像字段表（`kDtoExpectations` 扩到 21 项）、
  `PROBE_SEND_BATCH` 容量宏、`setvbuf(stdout, NULL, _IONBF, 0)`。
- `multiplayer_mod/native/steamnet_bridge/build_bridge.ps1`
  `$requiredExports` 由 10 项扩到 **17 项**。
- 证据留档：`multiplayer_mod/native/steamnet_bridge/build/evidence/p03-message-steps-probe.txt`。

### 验证结果

命令（**必须经 `py -3.13`**，裸 `python` 是 32 位 Python37）：

```
build/x64/Release/etgm_bridge_probe.exe build/x64/Release/etgm_steamnet_bridge.dll ^
  "G:\SteamLibrary\steamapps\common\Enter the Gungeon\steam_api64.dll" 76561198983401411
```

| 项 | 读数 |
| 全量自检 | **151 项检查，0 failed，退出码 0** |
| 导出表 | `17 exports verified (dumpbin)`；`etgm_steamnet_bridge.dll 242,688 bytes` |
| 构建告警 | 仅 2 条 C4819（Valve 头文件版权行，**刻意不修**） |
| **N04 单 lane 80/1200 B** | 两端返回即 `Connected`（读状态、不等回调）；逐字节一致；`bytes=1280`；reliable 同 lane 保序；reliable 位保留；`lane==0`；两端关后 `exists=0` |
| **N05 4 lane + poll group** | `lanes: requested=4 configured=1 ConfigureConnectionLanes=1`；6 条 reliable 分 lane2/lane0 各 3 条、**lane 内保序**；3 条 unreliable on lane1 被接受；poll group 批量收且 `m_conn` 可辨来源；移出组、销毁组均 OK |
| **N06 混合目标 ownership** | `batch=4 queued=1 failed=2 notAttempted=1 runtimeOwned=1 keptBack=3 released=3`；entry0 `result=1`；entry1 `result=-8`（非法 lane）；entry2 `result=0 attempted=0`（**同连接失败后不再尝试**）；entry3 `result=-8 attempted=1`（**失败记账是 per-connection 而非 per-batch**）；`deleteFailedMessages=1` 批次 `runtimeOwned=2 releasedByBridge=0` |
| **N07 错误路径** | 容量不足 → `truncated=1 copied=0 bytesTruncated=400` 且仍 `released==received`、不重排；`capacity=0` 同样截断；空批 OK；`entryCount=65` 被拒；`size=-1` 被拒；connection/pollGroup 双 0 被拒；bogus handle 收包被拒、取 stats 返回 OK 且 `exists=0`（陈旧句柄是**合法读数**不是错误） |
| **N08 压力** | 100 轮建立/收发/关闭全完成；bulk **100000 条** reliable `sent=100000 received=100000 batches=1562 in 16 ms`；`badOrder=0 badSize=0`；末态 `liveBuffers=0 liveConnections=0 livePollGroups=0`、`doubleFree=0 foreignFree=0` |
| **N09 网络 loopback 弱网** | 50 ms lag + 1% loss 下 `received=20/20 after 109 ms`（**配置的单向延迟在往返里可见**）；`realtimeOk=1`；四个 knob 已复位为 0 |
| **资源对账（全局）** | `alloc=100442 handed=100442 kept=3 releasedByBridge=3 frees=100400 doubleFree=0 foreignFree=0 liveBuffers=0`；**`freeCallbacks=100400` 证明运行时的确回调了桥的 free 函数** —— 这才让「恰好释放一次」成为测量而不是假设 |
| 诚实边界 | N09 只证明**本机网络 loopback 上 fake lag/loss 生效**，**不当作 SDR/真实链路证明**（README §7 N09 原文要求） |

### 遇到的问题

- **`0xC0000409`（`__fastfail`，GS 栈 cookie 命中）——宿主侧缺陷，已修。**
  现象：N05 全绿之后进程立刻以 `0xC0000409` 终止。
  根因：**是我自己刚加的 `memset(slots, 0, sizeof(EgmNetSendResultEntry) * count)`**。
  负向用例 `entryCount = EGMT_MAX_SEND_ENTRIES + 1`（65）配的是**1 元素**的 `sendSlots` 数组，
  memset 按 `count` 清了 65 槽 = 3120 字节 → 探针自己的栈被砸穿，**在 bridge 还没看这一批之前**。
  **判定：bridge 是对的，探针是错的。**
  修复：改成 `PROBE_SEND_BATCH(...)` 宏，两个容量都从**调用处的数组声明**推导
  （`sizeof(arr)/sizeof(arr[0])`）；当 `count > entryCapacity && count <= EGMT_MAX_SEND_ENTRIES`
  时打印 `[host bug]` 并返回 `PROBE_HOST_ARRAY_TOO_SMALL (-9001)`，**让误报数组容量变成一条被报出的错误而不是一次崩溃**。
  教训：探针里「传 count + 传数组」必须由同一处声明推导容量，否则负向用例本身会越界。
- **N08 顺序断言 FAIL（`badOrder=98437 badSize=0 firstBad expected=0 got=63`）——宿主侧缺陷，已修。**
  现象：尺寸全对（`badSize=0`）但内容错位，且**首批第一条就给 63**。
  根因：bulk 循环只声明**一块** `uint8_t payload[64]`，每批 64 条 entry 全部指向它；
  bridge 在分配时逐条 copy，于是整批 64 条都带上最后写入的 counter（63）。
  **判定：不是乱序，是探针的 payload 别名（aliasing），bridge 无责。**
  修复：改为 `uint8_t payloads[64][64]`，每条 entry 指向自己的缓冲。修后 `badOrder=0 badSize=0`。
  教训：**同一块缓冲喂给一批异步消费的 API** 会让顺序断言测的是别名而不是顺序。
- **C2039（`bytesTruncated` 不是 `EgmNetReceiveResult` 的成员）**：先把字段加进 DTO 字段表却忘了改头文件里的
  `reserved0`。教训：**改 DTO 字段表与改头文件结构体必须同一步做完**。
- **C4505**：删掉 memcpy 版快照后留下的未引用静态函数 `EgmMessagesLiveBufferCount`，已整段删除。
- **`EgmNetReceiveMessages` 槽位校验放宽**：`structSize != 0 && != 本 build 值` 才报 `ABI_MISMATCH`
  （0 = 调用方未初始化），与发送路径统一约定。
- **诊断输出可见性**：重定向的 stdout 默认块缓冲，硬失败会把日志截在 4096 字节边界、掩盖真正的行。
  main 开头加 `setvbuf(stdout, NULL, _IONBF, 0)` 后才拿到精确的崩溃行。

### 下一步计划

- P2P listener + **真实双账号** `CreateListenSocketP2P` / `ConnectP2P`（README §7 N10–N12）。
  副号 `ouya_3` 无 EtG 许可证，故真实双账号只能在传输层验证 —— 按用户 m00933/m00934 裁定，
  先实现 **AppID 双模式（480 SpaceWar 测试宿主）** 让副号能登录到独立宿主，游戏级回归仍只在主账号名下多实例/夹具。
- 之后做 100 轮建立/关闭的资源归零与消息泄漏压力测试（已在 N08 覆盖内存 pair，P2P 路径待补）。

---

---

## P0.3（P2P 面）listener + Connect/Accept/Close + bridge 卸载重装 ✅

### 完成内容

- **bridge ABI 2 → 3**：新增 P2P 证据面（8 个 DTO、5 个导出），既有 DTO 布局一个字节未动。
- 新增 DTO：`EgmNetListenRequest/Result`、`EgmNetConnectRequest/Result`、`EgmNetAcceptRequest/Result`、`EgmNetConnectionInfo`、`EgmNetLaneConfigRequest`；
  `EgmNetMessageCounters` 追加 4 个 listener 计数器（`listenSocketsCreated/Destroyed/liveListenSockets/ClosedByContext`）。
- 新增导出：`EgmNet_CreateListenSocketP2P`、`EgmNet_CloseListenSocket`、`EgmNet_ConnectP2P`、
  `EgmNet_AcceptConnection`、`EgmNet_GetConnectionInfo`（导出表 **22 项**）。
- `EgmNet_CloseContext` 的清理顺序补上 listener：**listener 最后关**（关掉它会连带关掉正在被 accept 的连接），
  在 poll group 与 connection 之后释放，并计入 `listenSocketsClosedByContext`。
- 连接配置做成共用路径 `EgmConfigureConnection`：`ConfigureConnectionLanes` + `SetConnectionPollGroup`，
  **任一未达标即关连接 + 取消登记**，绝不把半配置的句柄交出去（方案 §6.2/§6.4）。
- 探针新增 N10–N12 三段实跑（README §7），并加了一个关键防误判机制：
  **每次 P2P 尝试前先清空事件队列**——已关闭连接的终态通知仍带着它当初到达的 listen socket，
  上一段的残留事件会被误当成这一次的到达通知（下面「遇到的问题」第 1 条就是这个）。

### 修改文件

- `multiplayer_mod/native/steamnet_bridge/include/etgm_steamnet_bridge.h` —— `EGMT_ABI_VERSION 3u`；
  8 个新 DTO、8 个新 DTO id（22..29）、3 个新失败阶段（`LISTEN_SOCKET=11`/`CONNECT=12`/`ACCEPT=13`）、
  `EgmNetMessageCounters` 4 个 listener 计数字段、5 个新导出声明。
- `multiplayer_mod/native/steamnet_bridge/src/etgm_steamnet_bridge.cpp` —— listener 登记表（16 槽）+
  快照/登记/取消登记；`EgmTextTruncated`/`EgmFormatAddress`/`EgmConfigureConnection` 三个 helper；
  5 个新导出实现；10 张 DTO 字段表；编译期断言改用 `EGMT_DTO_TAIL_GUARD`（见下）。
- `multiplayer_mod/native/steamnet_bridge/probe/etgm_bridge_probe.cpp` —— `ResolveBridgeApi` 集中 20 个
  GetProcAddress（N12 要重载模块，解析不能是一次性的）；`DrainAllEvents`/`RunP2PAttempt`/`PumpUntilConnected`/
  `StepN10`/`StepN11`/`DoP2PChecks`/`DoReloadChecks`；bridge 路径在改工作目录**之前**解析成绝对路径。
- `multiplayer_mod/native/steamnet_bridge/build_bridge.ps1` —— `$requiredExports` 17 → **22 项**。
- 证据留档：`multiplayer_mod/native/steamnet_bridge/build/evidence/p03-p2p-steps-probe.txt`。

### 验证结果

| 项 | 读数 |
| 全量自检 | **213 项检查，0 failed，退出码 0** |
| 构建 | `etgm_steamnet_bridge.dll 256,512 bytes`；`etgm_bridge_probe.exe 240,128 bytes`；`22 exports verified (dumpbin)` |
| 构建告警 | 仅 2 条 C4819（Valve 头文件版权行，**刻意不修**） |
| **N10 真实 P2P rendezvous** | `CreateListenSocketP2P(virtualPort=17)` 成功且回显 virtual port 与连接 user data；`ConnectP2P` 返回句柄；入站连接**落在自己的 listener 上**、携带 listener 的 user data、远端 SteamID 正确、identity 类型 = `SteamID(16)`（**不是字符串拼出来的身份**）；入站起始状态 `Connecting`（SDK 要求应用必须应答） |
| **N10 accept 与配置** | `AcceptConnection` 返回 OK，且 `lanes=4/4`（`ConfigureConnectionLanes` 返回值记录在案）、已加入 poll group；两端经 pump 到达 `Connected` |
| **N10 远端信息与关闭语义** | 两端 `GetConnectionInfo` 都可读（远端 SteamID、route、入站端记得 listen socket）；发 1 条 64 B reliable 跨连接送达且 `message.connection == 入站句柄`；关掉发起端后**存活端收到 close**，且 `endReason=1000`、`endDebug=etgm-bridge` —— 关闭原因是应用可处理的，不是「句柄不见了」 |
| **N11 未应答即断开 ×3 + 复用** | 3 次「收进来到 `Connecting` 就直接关掉、不 accept」，每次入站句柄都不同、userData 都归属当前 listener、**每次都起始于 `Connecting`**；关掉发起端后发起端句柄消失、入站端报 `ClosedByPeer`（**不会停在 Connecting**）；随后同一个 listener **仍能正常 accept 并到达 Connected** |
| **N12 bridge 卸载重装** | `FreeLibrary` 成功 → **卸载后再 pump 800 次**（若残留任何注册的 sink，回调会打进已卸载镜像）→ 重新加载成功 → 全部导出重新解析、ABI 与 29 个 DTO 布局逐项复核一致 → 新 context 可开、socket pair 可用、close 派发仍可达 → context 干净关闭 → **探针自己独立的 sink 仍持续收到派发**（证明游戏侧 Steam 回调没被扰动）→ 末态 `open=0 sinks=0` |
| **资源对账** | `listeners=1/1 live=0 liveConnections=0 livePollGroups=0`；`alloc=100443 handed=100443 kept=3 releasedByBridge=3 frees=100400 doubleFree=0 foreignFree=0 liveBuffers=0` |
| 诚实边界（必读） | 本轮**只有主账号一个身份**（副号 `ouya_3` 无 EtG 许可证）。读数里连接自我描述为 `desc=#… pipe`、`addr=(no address)` ⇒ **同账号自连被 SDK 退化成了进程内 pipe**。因此 N10/N11 证明的是**这套 API 面本身**（listener 归属、user data 继承、accept 流程、lane/poll group 配置、身份类型、关闭原因、事件归属与队列纪律），**不构成真实远端路由/relay 证明**。真实双账号要走 480 测试宿主（见下一步）。 |

### 遇到的问题

- **N11 repeat 1 误判为「入站没有起始于 Connecting」——探针缺陷，已修。**
  现象：第 1 次循环读到 `new=None`，第 2、3 次正常读到 `Connecting`。
  根因：`RunP2PAttempt` 只按「事件里的 listen socket 等于本 listener」筛选，
  于是把 **N10 遗留的终态事件**（同一 listener 上那条已关连接的 `new=None`，句柄 `821692755` 就是 N10 的入站句柄）当成了本次的到达通知。
  **判定：bridge 的事件内容是对的，是探针的筛选条件太宽。**
  修复：新增 `DrainAllEvents`，在**发起连接之前**清空队列（而不是之后——之后清会与要观察的到达通知竞争）。
  修后三次循环都读到 `Connecting`。
  教训：**「某个字段相等」不等于「这条事件属于本次尝试」**；带历史状态的队列必须先划清时间边界。
- **N12 重装失败（`the bridge module loaded again` FAIL）——探针缺陷，已修。**
  根因：探针为了 `SteamAPI_Init` 能读到 `steam_appid.txt` 而 `SetCurrentDirectoryW` 切到了游戏目录，
  而 `bridgePath` 是命令行传来的**相对路径**，切目录后就解析不到了。
  修复：在切目录**之前**用 `GetFullPathNameW` 把 bridge 路径解析成绝对路径；并给该检查补上 `error=<码> path=<路径>` 的诊断输出。
  教训：进程级状态（当前工作目录）会被后续步骤悄悄改变，**凡是之后还要用的路径都必须在改之前定格**。
- **3 个 DTO 布局检查 FAIL（`field table ends at 556 but the struct is 560 bytes`）——检查规则不一致，已统一。**
  根因：bridge 侧的编译期断言 `EGMT_DTO_TAIL_GUARD` 允许**尾随对齐填充**（以 `char[]` 结尾的 DTO 会补到 8 字节边界），
  而探针侧仍在用「末字段必须精确贴住结构体末尾」的旧规则 —— 两个检查对「什么算合法」不一致。
  修复：探针改用与 bridge 相同的规则（`tailEnd <= size` 且 `size - tailEnd < alignof(uint64_t)`），
  仍然能抓到「末字段之后又加了字段」（那会让结构体涨满一个 uint64 槽）。修后 29 个 DTO / 360 个字段全绿。
  教训：**同一个不变量在两处实现时，必须写成同一条规则**，否则检查本身会变成噪声源。
- **编译期断言换写法**：原 `offsetof(末字段)+sizeof(末字段) == sizeof(struct)` 对以 `char[]` 结尾、
  被对齐到 8 字节的 P2P DTO 不成立，出现 `error C2118: 负下标` / `error C2148: 数组的总大小不得超过 0x7fffffff 字节`。
  改用 `EGMT_DTO_TAIL_GUARD` 宏（允许尾随填充，同时抓到末字段之后新增字段）。
- **类型名**：listen socket 句柄是 `HSteamListenSocket`，不是 `HSteamNetListenSocket`（写错会报未定义类型）。
- `EgmSnapshotListenSockets` 一度因未被引用报 C4505 —— 接进 `EgmNet_CloseContext` 后消失（也由此补上了 listener 的关闭责任）。

### 下一步计划

- **100 轮建立/关闭资源归零与消息泄漏压力测试**（P2P 路径；内存 pair 已在 N08 覆盖）。
- **实现 AppID 双模式**：AppID 311690 走现有 EtG 联机逻辑不变；AppID 480 进入 Steam 测试模式，
  用 SpaceWar 环境验证 Sockets/Lobby/P2P，**让副号 `ouya_3` 能以独立身份参与**（用户 m00933/m00934 裁定）。
  这是「真实双账号」被副号许可证卡住之后的既定解法，也是上面那条诚实边界的收口手段。
- 之后在 480 宿主上补真实双账号的 `ConnectP2P` / relay / 弱网证据，并留档。

---

## P0.3（压力关）100 轮建立/关闭 + 逐轮资源对账 + p50/p95 ✅

### 完成内容

- 对应实施方案 §14.3 **第 7 关**「至少 100 轮建立/关闭，owned resources 归零；压力下 native message 无泄漏」，
  以及 §14.4「小样本建连测试每场景至少 20 次，报告成功率及 p50/p95，不只写『能连』」。
- 探针新增 **N13**：100 轮「建立 → 收进 → accept → 双方 Connected → 往返一条消息 → 双方关闭」，
  **偶数轮走常驻 listener（热），奇数轮自建 listener 再销毁（冷）**，冷轮各自用不同 virtual port。
- 关键设计：**每轮结束都读一次计数器**并与**开跑前的基线**比对（不是与绝对 0 比，见「遇到的问题」），
  这样后段才出现的泄漏不会被整轮平均掩盖。
- 报告**成功率 + connect p50/p95 + 整轮 p50/p95/max**（最近秩百分位，整数运算，不依赖浮点格式化）。

### 修改文件

- `multiplayer_mod/native/steamnet_bridge/probe/etgm_bridge_probe.cpp` —— 新增 `ProbePercentile`、
  `StepN13`（含 `PROBE_STRESS_ROUNDS 100`）；`DoP2PChecks` 在 N11 之后、关闭常驻 listener 之前调用 N13
  （后半点是刻意的：N13 有一半轮次就是要骑这个 listener）。
- 证据留档：`multiplayer_mod/native/steamnet_bridge/build/evidence/p03-stress-probe.txt`。
- bridge 本体（`src/`、`include/`）**本次零改动** —— 这是好事：压力关暴露的是探针的口径问题，不是 bridge 的行为问题。

### 验证结果

| 项 | 读数 |
| 全量自检 | **220 项检查，0 failed，退出码 0** |
| 构建 | `etgm_steamnet_bridge.dll 256,512 bytes`；`etgm_bridge_probe.exe 245,248 bytes`；`22 exports verified (dumpbin)` |
| 构建告警 | 仅 2 条 C4819（Valve 头文件版权行，**刻意不修**） |
| **N13 100 轮完整性** | `rounds=100/100 warm=50 cold=50 inbound=100 accepted=100 connected=100 exchanged=100` —— 100 轮**全部**走完完整闭环，**没有一轮被截断** |
| **N13 归属正确性** | 每轮的入站连接都归属于**该轮实际的 listener 与 tag**（冷轮各用各的端口/tag），没有把上一轮的通知误认成本轮 |
| **N13 逐轮资源对账** | `failures=0 first=-1` —— 100 轮中**没有任何一轮**在结束时留下连接、消息缓冲、poll group 或 double free |
| **N13 成功率与延迟** | **100/100（100%）**；connect **p50=0 ms、p95=0 ms**；整轮 **p50=0 ms、p95=16 ms、max=16 ms** —— 与即时值区间一致 |
| **N13 冷 listener 对账** | `cold listeners built=50 destroyed=50`（增量口径），冷轮自建的 listener 全部销毁 |
| **N13 末态** | 本步结束时 `liveConnections=0`、`liveBuffers=0`；仍活着的 `liveListeners=1`/`livePollGroups=1` 是调用方（DoP2PChecks）**刻意保有**的常驻 listener 与 poll group |
| **收尾全局对账** | 整轮跑完 `listeners=51/51 live=0 liveConnections=0 livePollGroups=0`；`alloc=100543 handed=100543 kept=3 releasedByBridge=3 frees=100400 doubleFree=0 foreignFree=0 liveBuffers=0` |
| 既有各关 | N04–N12 与 ABI/DTO 复检全部保持通过（DTO `dtos=29 fields=360 mismatched=0`；N12 卸载重装后 ABI 与 DTO 逐项一致） |
| 诚实边界（与上节同） | 本轮仍是**主账号自连**（副号无 EtG 许可证），`desc=#… pipe`/`addr=(no address)` ⇒ connect 延迟读数反映的是**进程内 pipe 的即时完成**，**不能当作真实网络建连延迟**。真实双账号的延迟/路由证据要在 480 宿主上取。 |

### 遇到的问题

- **N13 首轮 3 条 FAIL：`failures=100`、`listeners 对账不平`、`仍有 live 资源`——探针口径错，已修。**
  现象：100 轮功能全绿（`inbound/accepted/connected/exchanged` 都是 100），但资源检查报 100 次失败。
  根因：我把「资源归零」写成了**与绝对值 0 比较**，而这一轮测试**故意**在整个过程中保有一个常驻 listener 与其 poll group
  ⇒ 每轮结束都看到 `liveListenSockets=1`/`livePollGroups=1`，于是被判为「泄漏」。
  同理末态检查写了 `created == destroyed`，而常驻 listener **还没关**（后面才关），当然不平。
  **判定：bridge 的资源管理是对的，是我的检查把「调用方刻意保有的状态」当成了「本步泄漏」。**
  修复：开跑前先取一次**基线**（`EgmNetMessageCounters baseline`），此后每轮与末态都用**增量/基线相对口径**比：
  比的是「与开跑前相比多出来的活对象」，而不是「是否有活对象」；冷 listener 用增量 `createdDelta == destroyedDelta == 50` 断言。
  修后全部转为通过，且断言并没有放松 —— 它仍能抓出「多出一个连接/缓冲」这类真正的泄漏。
  教训：**「资源归零」必须先定义归到哪个零**。测试夹具自己持有的长生命周期对象，必须先从被测量的量里减掉，否则测的是夹具而不是被测对象。

### 下一步计划

- **实现 AppID 双模式**（P0 剩余 2 项）：AppID 311690 保持现有 EtG 联机逻辑不变；AppID 480 进入 Steam 测试模式，
  用 SpaceWar 环境验证 Sockets/Lobby/P2P，**让副号 `ouya_3` 能以独立身份参与**（用户 m00933/m00934 裁定）。
- 之后在 480 宿主上补**真实双账号**的 `ConnectP2P` / identity / relay / 弱网（W0–W7）证据并留档，
  收口上面那条「主账号自连退化成 pipe」的诚实边界。
- 然后进入 P1（公共接口与后端工厂）。
## P0.4 AppID 双模式：480 SpaceWar 测试宿主 + N14 Lobby 实证 ✅

本节的来源是用户裁定，**不是**实施方案的要求（方案全文搜 `480|SpaceWar|AppID` 仅命中 :1241 一处，讲的是 SDR 路由与权限必须实测）。
裁定（m00933/m00934）：AppID=311690 时现有 EtG 联机 Mod 照常运行；AppID=480 时进入 Steam 测试模式，
用 SpaceWar 环境验证 SteamNetworkingSockets / Lobby / P2P；**Steam 网络层必须与 EtG 游戏逻辑解耦**，
480 只验证 Steam 网络能力，不模拟 EtG 内容，不能影响现有联机同步逻辑。
动因：副号 `ouya_3` 没有 EtG 许可证（用户 m00939），且用户已否决「家庭共享」与「为副号购买」两条路线（m00895），
又明令不得退出主账号登录（m00850）⇒ 真实双账号在 311690 下无可解路径，必须另开 480 环境。

### 完成内容

- **双模式落点结论：产品 `src/` 无需任何改动。** 全仓（排除 `build/`、`dist/`、`decompiled/`、`assets/`）搜 `311690`：
  产品代码里**一处硬编码也没有**，只有两处动态读取——`src/EtgMultiplayerSteamBridge.cs:156`（`SteamUtils.GetAppID().m_AppId` 打日志）、
  `src/EtgMultiplayerSteamDirectory.cs:349`（`game.m_gameID.AppID() != SteamUtils.GetAppID()` 过滤好友房间，天然兼容双模式）。
  其余命中全在历史快照 `build/backup_*/README.md|PROJECT_STATUS.md` 与测试夹具 `tools/SteamDirectoryProbe.cs:128`（无任何脚本引用它）。
  ⇒ **解耦不需要写代码，因为它本来就是解耦的**；双模式的工作量全在「另起一个可复现的 480 运行时宿主 + 证据工具」上。
- 新增 `native/steamnet_bridge/tools/prepare_testhost480.py`：从**钉住 sha256** 的 SDK zip 物化 480 宿主到 `testhost480/`
  （`steam_api64.dll` + `steam_appid.txt`(内容 `480`) + `HOST.txt` 清单）。zip sha256 或 dll sha256 不符即拒绝并返回非零；
  **绝不触碰游戏目录**。产物：dll 319,128 B / sha256 `e6d9bafb9a41e42fba7b21553db49f8719027af3f0deb23ff86cfc44d60e776d`。
- 新增 `native/steamnet_bridge/tools/run_probe_host.py`：跑探针并把**宿主身份**（steam 目录、`steam_appid.txt` 内容、
  bridge/probe/宿主 dll 三个二进制的 size+sha256、完整命令行、exit code、探针全文）写进**单份**证据文件。
  跑之前先校验 `steam_appid.txt` 与 `--expect-app-id` 一致，不一致直接拒跑 ⇒ **一份证据文件不可能自称是另一种宿主**。
- 重写 `native/steamnet_bridge/tools/enumerate_interfaces.py`：init 链改为 `SteamAPI_Init → SteamAPI_InitFlat → SteamAPI_InitSafe`
  并报告实际用了哪个入口；接口族扩到 8 个（`SteamClient/SteamUser/SteamUtils/SteamMatchMaking/SteamNetworking/
  SteamNetworkingMessages/SteamNetworkingSockets/SteamNetworkingUtils`）；**逐版本打印运行时自报的 AppID**。
- 探针 `probe/etgm_bridge_probe.cpp`：init 入口自适应（游戏 dll 有 `SteamAPI_Init`，SDK165 只导出 `SteamAPI_InitFlat`）；
  新增 `--expect-app-id N`；AppID 读取改为**遍历 `SteamUtils001..015` 并要求「某个被服务的版本报出期望值」**（原因见下）。
- 探针新增 **N14 Lobby 步骤**：两个宿主都查 MatchMaking accessor 可达，**完整生命周期只在运行时自报 AppID=480 时驱动**
  （判据取自**运行时自身**，不取调用方 flag——一份记录不能声称自己跑过它没跑的宿主）。生命周期用模组自己的调用序列：
  `CreateLobby` → `LobbyCreated_t`（call result 注册表）→ `SetLobbyData(etgm, "p=..;r=..;c=..;h=..;s=..")` 并逐字节读回 →
  `GetNumLobbyMembers/GetLobbyMemberByIndex/GetLobbyOwner/GetLobbyDataCount` → `SetLobbyJoinable(false/true)` →
  `JoinLobby` → `LobbyEnter_t` → 过滤目录（`AddRequestLobbyListStringFilter` + `RequestLobbyList`，有界重试并**报告尝试次数**）→ `LeaveLobby`。
  **从 CreateLobby 成功到 LeaveLobby 之间刻意没有 early return**：任何中途退出都会在测试 app 的共享目录里留下一个公开 lobby。

### 修改文件

| 文件 | 改动 |
| --- | --- |
| `native/steamnet_bridge/tools/prepare_testhost480.py` | 新增（480 宿主物化，hash 钉死） |
| `native/steamnet_bridge/tools/run_probe_host.py` | 新增（宿主身份 + 二进制 hash + 全文证据） |
| `native/steamnet_bridge/tools/enumerate_interfaces.py` | init 链扩展、8 个接口族、逐版本 AppID |
| `native/steamnet_bridge/probe/etgm_bridge_probe.cpp` | init 自适应、`--expect-app-id`、AppID 逐版本判据、N14 Lobby、call-result sink/wait |
| `native/steamnet_bridge/build/evidence/p04-testhost480-probe.txt` | 证据（480 宿主，240 checks / 0 failed） |
| `native/steamnet_bridge/build/evidence/p04-gamehost-probe.txt` | 证据（311690 宿主，225 checks / 0 failed） |
| `native/steamnet_bridge/build/evidence/interface-enumeration-480.txt`、`…-gamehost.txt` | 接口枚举证据 |

### 验证结果

| 项目 | 结果 |
| --- | --- |
| 480 宿主探针 | `exit=0`、**240 checks、0 failed**；`SteamAPI_InitFlat() = 0`；`Setting breakpad minidump AppID = 480`；`SteamUtils011 = 480` |
| 311690 宿主探针 | `exit=0`、**225 checks、0 failed**；`SteamAPI_Init()` 可用；`SteamUtils002..010 = 311690`（`matches=9`） |
| 双宿主同构 | 除 AppID 与 init 入口外**逐行相同**（ABI/DTO、N04–N13、N12 卸载重装）⇒ 一套代码在两个宿主上都成立 |
| 480 Lobby 生命周期 | `LobbyCreated_t delivered=1 io=0 result=1`（`k_EResultOK`）；`lobby=109775243132247022`；metadata 写入与读回**逐字节相同**（`p=1;r=0;c=000E67E0;h=76561198983401411;s=probe`）；`members=1`；`member=76561198983401411`；`owner=76561198983401411`；`keys=1`；joinable 关/开均被接受 |
| 480 Lobby 进入与目录 | `LobbyEnter_t delivered=1 io=0 response=1`（`k_EChatRoomEnterResponseSuccess`）；过滤目录命中自己 `attempts=3 lastCount=1` |
| 480 Lobby 离开后 | 二次 `CreateLobby` 成功（`result=1 lobby=109775243132247065`）⇒ leave 之后 lobby 路径**立刻**仍可用 |
| 480 宿主接口供给 | `SteamMatchMaking 001-009`、`SteamNetworkingSockets 002-006,008-013`、`SteamUtils 001-011`、`SteamUser 018-023` ⇒ **Lobby(MatchMaking009) 与 Sockets013 都可用** |
| 构建 | `13 headers verified`；`etgm_steamnet_bridge.dll 256,512 bytes`；`etgm_bridge_probe.exe 254,976 bytes`；`22 exports verified (dumpbin)`；仅 2 条 C4819（Valve 头版权行，**刻意不修**） |
| 产品代码影响 | **零改动**（双模式无需改 EtG 侧代码，见上） |

### 遇到的问题

- **我把 AppID 的读取写成「取第一个被服务的 `SteamUtils` 版本」——在两个宿主上都是错的。**
  实测（`tools/enumerate_interfaces.py` 逐版本打印）：**游戏 dll** `SteamUtils001 => 8725`（每次跑都变的垃圾值）、
  `SteamUtils002..010 => 311690`、`SteamUtils011 => 1892487592`（垃圾）；**SDK165 dll** `SteamUtils001 => 754258`（垃圾）、
  `SteamUtils002..010 => 255`、`SteamUtils011 => 480`。
  根因：flat 包装函数 `SteamAPI_ISteamUtils_GetAppID(void*)` 的 **vtable 槽位来自调用方 dll 编译时所用的头文件**，
  而运行时对**每一个**版本串都会返回一个对象 ⇒ **问错版本不会失败，只会从错误的槽位读到垃圾**。
  修复：判据改成「**要求存在某个被服务的 `SteamUtils` 版本报出期望 AppID**」，并把每个版本的读数逐行打进证据。
  教训：**版本串请求成功 ≠ 拿到的是那个版本**；用一个"能返回"的接口去验证"返回的是不是真东西"，必须至少有一个独立判据。
- **N14 首次编译直接失败**：`LobbyCreated_t`/`LobbyEnter_t`/`LobbyMatchList_t`/`k_ELobbyComparisonEqual` 未声明，
  并级联出一串 `C2662/C2660/C2065/C2672`。根因：探针没有 `#include "steam/isteammatchmaking.h"`。
  修复：补上 include（该头在 `include/steam/` 内已随 SDK165 装好）。补后编译只剩既有的 2 条 C4819。
- **`LobbyCreated_t` 一直不到达（`delivered=0`），一度像是 Lobby 不能用。** 根因是我把等待写成**迭代次数上界**
  （4000 次 `RunCallbacks` + `SwitchToThread` ≈ 几十毫秒），而一次 `CreateLobby` 是**到 Steam 后端的往返**，比这长。
  修复：等待改成**墙钟超时**（`GetTickCount64` 截止时间），泵仍然是 `RunCallbacks`（不在主线程 sleep 等回调）。
  教训：**用迭代次数当超时，隐含了"每次迭代花多久"这个不变量**，而它随机器/负载变；跨网络的等待必须用时间。
- **我自己造了一条假断言：`LeaveLobby` 之后 `GetNumLobbyMembers == 0`。**
  实测该运行时**不成立**：leave 后 2 秒内持续采样（每 200 ms 一次）仍是 `members=1 owner=<本地> keys=2`——
  自有 lobby 的本地视图不因 `LeaveLobby` 立即失效。
  更关键的是：**模组本身从不做这个判断**——`src/EtgMultiplayerSteamBridge.cs:419` 的语义是「走进不去的房间就 leave 掉、把这次操作作废」，
  leave 之后从不读计数。⇒ 这条断言既不符合运行时语义，也不是模组依赖的不变量，**是我自造的验收标准**。
  修复：换成模组**真正**依赖的不变量——**leave 之后立刻还能再建一个 lobby 成功**（`result=1 lobby=109775243132247065`）；
  同时把 leave 后的采样作为 `[info]` **打印进证据**（记录运行时真实行为，而不是用一个单次读数去断言采样时机）。
  教训：**验收标准只能来自被测方的真实契约**；写断言前先问「谁依赖这一点，他读什么」。
- **诚实边界（必须保留）**：480 宿主上的 P2P 仍是**主账号自连**（Steam 客户端登录的是主号，副号未购买 EtG 且不得顶掉主号登录），
  连接自描述为 `desc=#… pipe` ⇒ **P2P 部分仍不构成真实远端路由/relay 证明**。
  但 **Lobby 部分拿到了真实后端证据**：`lobby` 是真实的 SteamID、metadata 真实写入并读回、目录查询真实命中，
  这些是经 Steam 后端的往返，不是进程内行为。

### 下一步计划

- P0 双模式两项到此闭合；**保留**上面那条 P2P 诚实边界（真实双账号建连留待能拿到第二个 EtG 许可证身份时补）。
- 进入 **P1 公共接口与后端工厂**：`TransportState` 增加 `Connecting`、拆分 `ReceiveResult/SendResult`；
  新增 Steam peer 接口与 `EtgMultiplayerSteamSocketsNative.cs`；`EtgMultiplayerTransportPolicy.cs` 的 opcode 策略；
  backend 工厂与 metadata v2 隔离新旧房间；UDP adapter 适配与编译验证。

## P1.1 传输公共契约：Connecting + 四态接收 + 策略化发送 ✅

### 完成内容

- 按实施方案 §5.1/§5.2 改公共契约 `src/EtgMultiplayerTransport.cs`：
  - `TransportState` 追加 `Connecting = 4`，旧值 0/1/2/3 一个不动；注释写死 §5.1 的硬要求：
    Listening = 主机 listener 有效（不代表已有客户端），**主机失去一个客户端后仍应停在 Listening**，
    不得因为一个客户端掉了就把整个 adapter 标 `Failed`、也不得连带重置其他客户端。
    Connecting = 客户端存在当前连接尝试、尚不可发游戏流量；Connected **不等于**业务握手完成。
  - 新增 `ReceiveResult { Empty = 0, Packet = 1, Rejected = 2, Fatal = 3 }`（注释写死：`Rejected` 表示确实消费了一个条目，
    不许原地返回而不前进）、`DeliveryKind { Unreliable, UnreliableNoDelay, Reliable, ReliableNoNagle }`、
    `struct TransportSendPolicy { ChannelId Channel; DeliveryKind Delivery; }`。
  - `SendResult` 追加 `WouldBlock = 4`、`NotConnected = 5`、`InvalidPacket = 6`（旧值 Sent/Dropped/Failed/BufferConsumed 不动）；
    `Dropped` 的含义写成「有意的失效/不可靠丢弃」，不是一般失败。
  - `ITransport`：删掉 `PendingBytes`（按 §5.2 退出控制流契约，只留作实现类诊断读数）；
    `bool TryReceive(out ReceivedPacket)` → `ReceiveResult Receive(out ReceivedPacket)`；
    `TrySend(PeerHandle, ChannelId, …)` → `TrySend(PeerHandle, TransportSendPolicy, …)`；`Close` 不变。
    `TrySend` 头注释写明「返回时不再持有调用方 buffer」。
- 三个实现同步改（方案 §5.2 点名必须一起改）：
  - `src/EtgMultiplayerUdpTransport.cs`：`Receive` 四态 —— 未打开/已关/已释放 ⇒ `Fatal`；`Available <= 0` ⇒ `Empty`；
    `SocketException`（含 `ConnectionReset`）⇒ `Rejected`（Windows 把 ICMP 错误报成下一次 recv 失败并顺手丢掉当时队列里的数据报，
    条目确实被消费，不能与「这一轮没包」混为一谈）；成功 ⇒ `Packet`。
    `TrySend`：参数非法 ⇒ `InvalidPacket`、无对端 ⇒ `NotConnected`、socket 异常 ⇒ `Failed`；
    新增 `SendsNotConnected` / `SendsInvalidPackets` 两个计数（混进 `SendsFailed` 就分不出「对端没连上」和「socket 出错了」）。
  - `src/EtgMultiplayerSteamTransport.cs`（Legacy 过渡实现）：`Receive` 用 `OversizeDrained` 增量判定「确实消费了一个条目」，
    否则报 `Empty`（不许把「没有进展」谎报成 `Rejected`）；坏 sender-id、被 `Authorize` 拒绝 ⇒ `Rejected`；`Closed/Failed` ⇒ `Fatal`。
    `TrySend`：`AcceptChannel`/`AcceptSendSize` 失败 ⇒ `InvalidPacket`、未知 peer ⇒ `NotConnected`，
    并补上 `count < 0` 校验（原实现会走到 `(uint)count`，把负数当成长度）。
    可靠性仍由 `SteamTransportPolicy.ReliabilityFor(policy.Channel)` 决定 —— **行为与迁移前逐字一致**，
    `policy.Delivery` 只有 Sockets adapter 才翻成 send flags（P3 才按 opcode 精化）。
  - `tests/FourPlayerTeamRecoveryScenario.cs` 的 `TeamOutageTransport`：实现新接口，最多排空 256 条后回报 `Rejected`，
    故障注入不再吞掉 `NotConnected` 与 `WouldBlock` 的区别。
- 调用点 `src/EtgMultiplayerMod.cs`：收包泵改四态（`Fatal` ⇒ `receiveFatal++` + `pumpHardStop`；`Rejected` ⇒ `receiveRejected++` + continue；
  `Empty` ⇒ break），循环守卫不再依赖 `PendingBytes`（改用 `State`）；新增 `TransportPolicyFor(pkt)`，把既有通道可靠档 1:1 映射成
  `DeliveryKind`（不预先发明 P3 的 opcode→delivery 映射表，符合「保持现有协议稳定」）；发送结果把
  `NotConnected/WouldBlock/InvalidPacket/Dropped` 从 `sendErrors` 里拆出来单独计数，并接进诊断行与 LINK-EXPIRED 行。
- 探针调用点 `src/EtgMultiplayerSteamBridge.cs` 两处 `TrySend` 改用 `ProbeSendPolicy(channel)`。

### 修改文件

| 文件 | 改动 |
| --- | --- |
| `src/EtgMultiplayerTransport.cs` | 契约：`Connecting`、`ReceiveResult`、`DeliveryKind`、`TransportSendPolicy`、`SendResult` 新值、`ITransport` 新签名 |
| `src/EtgMultiplayerUdpTransport.cs` | 四态 `Receive` + 策略化 `TrySend` + 两个新计数 |
| `src/EtgMultiplayerSteamTransport.cs` | Legacy 实现四态化 + 策略化发送 + `count < 0` 校验 + 诊断读数 |
| `src/EtgMultiplayerMod.cs` | 收包泵四态、发送策略、新计数与诊断行、`TransportPolicyFor` |
| `src/EtgMultiplayerSteamBridge.cs` | 探针两处发送改用 `ProbeSendPolicy` |
| `src/EtgMultiplayerReliableStream.cs` | 同步层 `ReceiveResult` 改名 `TransactionReceiveResult`（消除与公共契约的重名） |
| `src/EtgMultiplayerBlanks.cs`、`src/EtgMultiplayerDeathStream.cs` | 同上改名（消费点） |
| `tests/R2ContractTests.cs` | 同上改名 |
| `tests/R12ContractTests.cs` | 新契约断言（`Receive`/`TransportSendPolicy`/新枚举值/`PendingBytes` 不在接口里） |
| `tests/FourPlayerTeamRecoveryScenario.cs` | 故障注入适配新接口 |
| `tests/test_r13_contracts.ps1` | R13.3 roster 守卫跟真实调用链 + 新变异控制 |
| `tests/SteamDirectoryTests.cs` | 房间夹具的 proto 字段改用 `EtgMultiplayer.WireProtocol.Revision` |
| `tests/test_steam_directory.ps1`、`tests/test_steam_membership.ps1` | manifest 行改用 `Get-FileHash -LiteralPath` |

### 验证结果

| 验证 | 命令 | 结果 |
| --- | --- | --- |
| 插件编译 | `powershell -File build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`（仅既有 warning） |
| 候选 profile | `powershell -File build/make_candidate.ps1 -Note "…"` | `CANDIDATE r8-f660395bf150-p79-243d87 inputs=415` |
| R12 契约 | `tests/test_r12_contracts.ps1 -CandidateManifest …243d87.json` | `infra=PASS … failures=0`；run.log 32 PASS / 0 FAIL |
| R13 契约与守卫 | `tests/test_r13_contracts.ps1 -CandidateManifest …243d87.json` | `R13_STEAM_GUARD control_missed=0 reasons=0`、`R13_TRANSPORT_GUARD control_missed=0 reasons=0`、`infra=PASS failures=0` |
| 目录 | `tests/test_steam_directory.ps1` | `STEAM_DIRECTORY PASS checks=35` |
| 成员 | `tests/test_steam_membership.ps1` | `STEAM_MEMBERSHIP PASS checks=364` |
| 可用性 | `tests/test_steam_availability.ps1` | `STEAM_AVAILABILITY_CHECKS 17 FAILURES 0` |
| UI 契约 | `tests/test_ui_contracts.ps1` | `UI_RESULT infra=PASS failures=0` |
| 心跳姿态 | `tests/test_heartbeat_pose.ps1` | 产品档 0 FAIL；变异档分别 18 / 35 FAIL（都被抓住） |
| 四端夹具编译 | 用 `tests/r1-fixture-sources.txt` 全部 76 源 + `run_four_player.ps1` 同一份引用表编译 | `FIXTURE-COMPILE-OK bytes=2748416` |

R12 新增契约行（逐条 PASS）：`PendingBytes is out of the ITransport control-flow contract (plan 5.2)`、
`Receive returns the four-state ReceiveResult`、`TrySend takes a TransportSendPolicy instead of a bare ChannelId`、
`Connecting is appended at 4 without renumbering the existing states (plan 5.1)`、
`the three new SendResult values are appended after the existing four (plan 5.2)`、
`ReceiveResult declares empty/packet/rejected/fatal in that order`、`DeliveryKind declares the four plan delivery kinds in order`。

### 遇到的问题

1. **CS0101：`ReceiveResult` 重名**。方案 §5.2 定的公共名字与同步层既有 `src/EtgMultiplayerReliableStream.cs:129` 的
   `public struct ReceiveResult`（消费点 `src/EtgMultiplayerBlanks.cs:616`、`src/EtgMultiplayerBlanks.cs:761`、
   `src/EtgMultiplayerDeathStream.cs:105`、`tests/R2ContractTests.cs`）冲突。判定：**方案写定的公共契约名优先**，
   把同步层那个结构体改名 `TransactionReceiveResult`（纯标识符改名、行为零变化、编译器可验）。
   4 个文件替换数 4 / 2 / 1 / 12，`\b` 边界匹配，无残留，BOM 原样保留。
2. **R13.3 roster 守卫盯的是旧名字**。改完契约后守卫报 `steam-datagrams-are-not-gated-by-the-lobby-roster`。
   查证：2026-09-25 的 R13 运行 `transport-wiring-reasons.csv` 为空（绿），而 2026-09-27 19:41 的代码备份里
   调用点已经是 `SteamPacketAuthorized(senderId, data)`（`src/EtgMultiplayerMod.cs:4599`）⇒
   这是 09-25 → 09-27 之间「roster 闸门下沉一层」带来的**既有漂移**，不是本次契约改动引入。
   修法：守卫跟真实调用链（plugin 调 `SteamPacketAuthorized(`，该函数在 `src/EtgMultiplayerSteamDirectory.cs` 内经
   `IsExpectedSteamMember(` → `steamLobby.ExpectedPeer(` 落到 roster），并补一条针对真实调用点的变异控制。
   附带发现旧变异控制本身已失效：它改的是 plugin 里不再存在的名字，文本没变，而「抓到缺陷」的判定其实来自上面那条
   本来就存在的 reason —— 控制失去分辨力正是这条守卫漂移两周没人发现的原因。
3. **本机 `Get-FileHash` 不接受管道输入**（实测 Windows PowerShell 5.1：`'C:\Windows\notepad.exe' | Get-FileHash`
   ⇒ `InputObjectNotBound`）⇒ `tests/test_steam_directory.ps1:41`、`tests/test_steam_membership.ps1:16` 的清单行必然失败
   （编译早就通过、只死在写 manifest）。改成 `Get-FileHash -LiteralPath …`，与 R12/R13 运行器同一种写法。
4. **目录测试把协议版本钉死在 76**：`tests/SteamDirectoryTests.cs` 的房间夹具是 2026-09-26 的真实抓取，写死 `p=76` / `etgm_proto=76`，
   而 `src/EtgMultiplayerProtocol.cs` 的 `Revision` 在 09-26 → 09-27 之间已从 76 升到 79（09-27 19:41 备份实证），
   于是 `room.Compatible` 变 false、`live capture is visible before membership` 失败。
   修法：夹具的 proto 字段改用 `EtgMultiplayer.WireProtocol.Revision`，负例改成 `Revision - 1`（落后一版）、
   `r=5`（recovery 不符）、`c=DEADBEEF`（内容不符）—— 三条负例各自仍覆盖原本要覆盖的拒绝路径。
5. 误触发一次 `build_and_run.ps1`（默认会部署并启动游戏）：两个 `EtG.exe`（PID 77916/93684，03:47:28 / 03:47:32）已立即结束；
   附带确认部署产物与 `build/EtgMultiplayerMod.dll` 同 hash `5a8ed6a6d202b0853b9f6d18279fce0820e469abe4054d5026323d6968c93c01`。
   夹具引用的是**部署后**的产品 DLL，所以「夹具编译」这一步必须在部署之后做。

### 诚实边界

- 本项只到「契约 + 三个实现 + 调用点 + 夹具编译」。`DeliveryKind` 目前是既有通道可靠档的 1:1 映射，
  按 opcode 精化是 **P3** 的工作；`Connecting` / `WouldBlock` / `NotConnected` / `InvalidPacket` 目前还没有 Sockets adapter 这个真实消费方
  （`src/EtgMultiplayerSteamSocketsTransport.cs` 属 P2）。
- 没有跑四端实跑（R1/R3 的随机截图与卡顿读数）——本项**不改变线上协议字节**（信封、opcode、可靠性档全部照旧），
  但四端回归仍按 §14.4 在 P5 统一做。

### 下一步计划

- 进入 P1 第 2 项：**新增 Steam peer 接口与 `EtgMultiplayerSteamSocketsNative.cs`**（bridge 导出的 C# 绑定层，
  按方案 §4.2 固定 `int32_t` 状态码命名与取值，并映射到 `SendResult`）。
- P1 剩余：`EtgMultiplayerTransportPolicy.cs` 的 opcode 策略、backend 工厂与 metadata v2 隔离新旧房间、UDP adapter 适配与编译验证。

## P1.2 Steam peer 接口与 EtgMultiplayerSteamSocketsNative.cs（原生加载层）✅

### 完成内容

1. **方案 §5.3 的 Steam 专用接口**落在 `src/EtgMultiplayerTransport.cs`：`SteamBackendKind`、`SteamPeerEventKind`、
   `SteamPeerEvent`（kind/peer/connectionToken/operationGeneration/attemptGeneration/remoteSteamId/endReason/endDebug）、
   `SteamTransportStats`、`ISteamPeerTransport : ITransport`（签名与方案逐字一致）。注释写死了三条语义：
   `BeginConnect` 成功 ≠ Connected、`TryDequeueEvent` 不做隐式建连、`TryAcceptIncoming` 成功 ≠ Connected，
   且过渡期启用 LegacyP2P 必须显式选择、禁止自动回退。
2. **新增托管加载层** `src/EtgMultiplayerSteamSocketsNative.cs`（约 1480 行，BOM=False，与 `src/` 其余文件一致）：
   22 个导出委托 + 30 个 DTO + 7 个枚举 + 16 个常量的托管声明（生成区），以及手写的
   `SteamSocketsPlatform`（LoadLibraryExW/GetModuleFileNameW/GetModuleHandleW/GetProcAddress/FreeLibrary + PE machine 解析）、
   `SteamSocketsNative.TryLoad`、`VerifyDtoLayouts`、`ProbeCapabilities`、`SteamSocketsBuildStamp`。
   加载纪律：路径必须落在受信根目录内、必须存在 build stamp、stamp 的尺寸/sha256 必须与文件一致、
   PE machine 必须与本进程一致、`GetModuleFileName` 必须等于请求路径、22 个导出缺一不可、
   ABI version/指针宽度/Probe DTO 尺寸必须一致、buildId 必须一致，最后逐字段对照 29 个 DTO 的 name/size/offset。
   任一步失败即在 finally 里 `FreeLibrary`，绝不留下半个绑定，也不静默回退旧 API。
3. **新增生成器** `native/steamnet_bridge/tools/gen_managed_dto.py`：头文件是 ABI 唯一真源，托管声明由它生成，
   只重写 `// <generated:bridge-dto>` 与 `// </generated:bridge-dto>` 之间的内容，手写部分永不触碰；
   `--check` 只报是否过期。生成读数：`constants 16 / enums 7 / structs 30 / exports 22 / dto entries 29`。
4. **build stamp 机制**接进 `native/steamnet_bridge/build_bridge.ps1`：编译完成后写 `<dll 全路径>.build.txt`
   （buildId/abiVersion/moduleBytes/moduleSha256/sdkHeaderId），前两项分别从 `EGMT_BUILD_ID`、
   `EGMT_ABI_VERSION` 正则读取，哈希用 `Get-FileHash`。实测 stamp 240 B，`buildId=2026092703`、
   `abiVersion=3`、`moduleBytes=256512`、`moduleSha256=c832ada6b426d062a2b7359780a89fda9f77c95bd73f7db56fe8b9d855d39b9f`、
   `sdkHeaderId=SteamworksSDK165:013/004`。
5. **夹具**：新增 `tests/steam-sockets/NativeTests.cs`（N01–N10）；`TestSupport.cs` 的 harness 增加 `Native` 模式；
   `tests/test_steam_sockets.ps1` 增加 `-Mode Native`、`-BridgePath`、`-Case N..`，并固定 `-platform:x64`。
   README 增 §3.5（命令形状、覆盖范围、两条硬约束），§1/§2/§7 的交付状态同步更新。

### 修改文件

| 文件 | 改动 |
| --- | --- |
| `src/EtgMultiplayerTransport.cs` | 新增 SteamBackendKind/SteamPeerEventKind/SteamPeerEvent/SteamTransportStats/ISteamPeerTransport（方案 §5.3） |
| `src/EtgMultiplayerSteamSocketsNative.cs` | 新增：生成区（22 导出/30 DTO/7 枚举/16 常量）+ 手写加载器与自检 |
| `native/steamnet_bridge/tools/gen_managed_dto.py` | 新增生成器（`--check` 可校验是否过期） |
| `native/steamnet_bridge/build_bridge.ps1` | 编译后写 build stamp；stamp 与 DLL 同目录 |
| `tests/steam-sockets/NativeTests.cs` | 新增 N01–N10 |
| `tests/steam-sockets/TestSupport.cs` | harness 增 Native 模式分派（反射解析 NativeTests，避免 Fixture/Candidate 模式编译它） |
| `tests/test_steam_sockets.ps1` | 增 `-Mode Native`/`-BridgePath`/`-Case N..`，编译固定 `-platform:x64`，Native 模式追加 NativeTests.cs 与产品源 |
| `tests/steam-sockets/README.md` | 增 §3.5 与交付状态说明 |

### 验证结果

| 验证 | 命令/入口 | 结果 |
| --- | --- | --- |
| native 加载器 | `test_steam_sockets.ps1 -Mode Native -BridgePath …etgm_steamnet_bridge.dll -CandidateSources @(src/EtgMultiplayerTransport.cs, src/EtgMultiplayerSteamSocketsNative.cs)` | `pass=10 fail=0 blocked=0`，`STEAM_SOCKETS_EXIT 0`，证据 `build/next-round/steam-sockets-20260928-041205-002-fe6ffbde` |
| 夹具自测（回归） | `-Mode Fixture` | `pass=14 fail=0`，exit 0，证据 `…steam-sockets-20260928-041149-265-d6d47376` |
| 候选契约（回归） | `-Mode Candidate -CandidateSources @(两个产品文件)` | `blocked=16`，exit 2（未接入 candidate factory，符合预期），证据 `…steam-sockets-20260928-041158-243-3b0aa5d2` |
| 运行器负对照 | `test_steam_sockets_runner.ps1` | 5/5 `PASS`（fixture=0、missing-product=2、assertion-failure=1、unsupported-driver=2、timeout=3），证据 `…steam-sockets-runner-20260928-041210-860-0615da26` |
| 产品编译 | `build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED` |
| 候选重建 | `build/make_candidate.ps1 -Note "P1.2 native loader tests: -Mode Native, x64 harness, bridge stamp"` | `build/candidates/r8-49d4cf2a9a59-p79-34eaa3.json`，inputs=416 |

关键读数（N01）：`path=…\native\steamnet_bridge\build\x64\Release\etgm_steamnet_bridge.dll buildId=2026092703 sdkHeaderId=SteamworksSDK165:013/004 exports=22 dtos=29 abiVersion=3`。
N10（本进程没有 Steam runtime）：`code=-3 stage=2 nativeResult=-3 moduleName=none detail=steam_api64.dll not found in the process or next to the game executable` ——
探针失败时仍填满结果结构，便于报精确原因。

### 遇到的问题

1. **生成器与手写代码的接口漂移**：手写加载器写了不存在的 `EgmtConstants.EGMT_OK`（`EGMT_OK` 是枚举 `EgmNetResult` 的成员，
   不是头文件宏）⇒ 改成 `(int)EgmNetResult.EGMT_OK`；生成器最初漏发 22 个委托声明 ⇒ `error CS0246: 未能找到类型或命名空间名称"EgmNet_GetAbiLayoutDelegate"`。
   另修生成器自身 4 个 bring-up bug：字面数组长度被当宏查表（`KeyError: '4'`）、`char` 未映射（`unsupported type: char`）、
   `PROJECT_ROOT` 少上一层（把输出算到 `native/src/`）、漏发委托。教训：生成器要先跑通再看结果。
2. **AnyCPU 宿主被架构自检判成 x86**：第一轮 Native 跑出 5 PASS / 5 FAIL，全部是
   `ArchitectureMismatch: bridge is x64 but this process is x86`。原因是 `csc` 默认产出 AnyCPU exe，
   它的 PE machine 字段是 `0x14c`（IL），而加载器按 PE machine 判定宿主架构 —— 这个判定对生产路径是**正确**的
   （实测游戏 `EtG.exe` 为 `0x8664` 原生 x64），错的是测试宿主。修法：runner 固定 `-platform:x64`，
   并在 README §3.5 把这条写成硬约束。附带结论：本机 PE machine 实测 `EtG.exe=0x8664`、
   `etgm_steamnet_bridge.dll=0x8664`、AnyCPU 的 `SteamSocketsTests.exe=0x14c`。
3. **Fixture 模式被新用例带崩**：把 `NativeTests.cs` 加进基础源表后，Fixture 模式没有产品源，
   编译报 `error CS0246: 未能找到类型或命名空间名称"SteamSocketsNative"`（共 4 条）。
   修法：`NativeTests.cs` 只在 `-Mode Native` 参与编译，harness 改用反射解析 `NativeTests` 类型（与既有 candidate factory 同一手法）。
4. **无 BOM 的 .ps1 不能写中文注释**：在 `tests/test_steam_sockets.ps1` 里加中文注释后，Windows PowerShell 5.1 报
   `语句块或类型定义中缺少右"}"` / `表达式或语句中包含意外的标记"）"` —— 该脚本是无 BOM 的 ASCII 文件，
   PS 5.1 按 ANSI(GBK) 解码 UTF-8 字节，注释吞掉了换行。修法：注释改 ASCII（与 R2 的 .ps1 编码要求同源）。
5. **`-CandidateSources` 传数组**：`powershell -File … -CandidateSources "a.cs","b.cs"` 会被当成**一个**元素
   （`RUNNER_ERROR 找不到路径"src/A.cs,src/B.cs"`）。改用 `-Command "& 'script.ps1' -CandidateSources @('a.cs','b.cs')"`。

### 诚实边界

- **Native 模式只覆盖加载器一层**：加载、stamp/架构/导出/ABI/DTO 对照与拒绝路径。它不启动 Steam、
  不进入游戏进程、不建立连接、不跑 SDR/relay —— N10 恰恰是「进程里没有 Steam runtime 时的失败路径」，
  不能当成「能拿到接口」的证据。报告一律写 `productVerified=false`。
- 架构自检按 PE machine 判定：对 IL/AnyCPU 宿主会判成 x86。生产路径（`EtG.exe` 原生 x64）成立，
  测试宿主由 runner 固定 x64；这条限制已写进 README。
- DTO 对照只能证明「托管声明与 bridge 自己的布局表一致」；bridge 布局表与 Steam SDK 的一致性是 P0 的 probe 结论，
  两者不是同一层证据，报告中不得互相替代。
- 本轮产品编译新增 6 条 `CS0649`（`SteamTransportStats` 的 MessagesSent/MessagesReceived/BytesSent/BytesReceived/
  DoubleFreeCallbacks/LiveBuffers 暂无写入者），属 P2 待实现字段，不是回归。

### 下一步计划

- 进入 P1 第 3 项：**`EtgMultiplayerTransportPolicy.cs` 的 opcode 策略**（opcode → Channel/Delivery/lane/排队策略，
  用原协议 inner opcode，不重新设计游戏消息）。
- 之后：backend 工厂与 metadata v2 隔离新旧房间、UDP adapter 适配与编译验证。

## P1.3 传输策略表：opcode → channel/delivery/lane ✅

对应实施方案 §3（新增 `src/EtgMultiplayerTransportPolicy.cs` = opcode → Channel/Delivery/lane/排队策略，
用原协议 inner opcode、不重新设计游戏消息）、§9.2（lane 与权重）、§9.3（判据：`ChannelIdOf` 改为统一策略表的薄包装；
未知/非法 opcode 在发送边界显式拒绝并计数；完整清单必须与 opcode 覆盖集合比对，不能靠扫 `Msg*` 常量）。
**本步只建表与门，不改任何运行时行为**：工厂与 adapter 消费这张表是 P2/P3 的事。

### 完成内容
1. 新增 `src/EtgMultiplayerTransportPolicy.cs`：正式目标档策略表（**68 行**，按 opcode 升序）。
   - 四业务 lane：`TransportLane { State = 0, Control = 1, Event = 2, Bulk = 3 }`、`LaneCount = 4`、
     `LaneWeights = { 4, 8, 4, 1 }`（同 priority，避免 strict priority 饿死 Bulk；lane 0 留给高频 State）。
   - `TryGet(byte opcode, out TransportOpcodePolicy)`：命中返回表行，**未命中返回 false（尚未审计），不提供默认行**——
     正式档里没有「猜一个」的兜底路径。
   - `TransportPolicySource { Audited = 0, Planned = 1 }` 区分「已按方案 §9.3 落定」与「方案标为候选、待 P3 逐 opcode 审计」的行；
     P3 的输入就是这 6 条 `Planned` 行 + 下方 15 个通道 delta。
2. `EtgMultiplayerMod.ChannelIdOf(byte[] pkt)` 改成策略表的**薄包装**（方案 §9.3 要求），**兼容档行为逐字不变**：
   长度不足 5 字节或 null → `ChannelId.Control`（沿用既有判定），否则 `EtgMultiplayerTransportPolicy.LiveChannelFor(InnerTypeOf(pkt))`。
   兼容档三集合（与迁移前 `ChannelIdOf` 的 if 链逐值相同）：
   - `State`：0x01 MsgPlayerState、0x10 MsgEnemySnap、0x30 MsgProjectileSnapshot、0x35 MsgVitalsSnapshot、0x79 MsgPlayerMesh；
   - `Bulk`：0x0E MsgCheckpoint、0x4D MsgGoopBaselineBegin、0x4E MsgGoopChunk、0x4F MsgGoopBaselineEnd；
   - `Control`：0x02 MsgHeartbeat、0x03..0x09、0xA5..0xAB（Foyer/Lobby 族），其余落 `Event`。
3. `tests/test_opcode_reachability.ps1` 扩展 POLICY 段：新增 `Invoke-TransportPolicyCheck` / `Write-TransportPolicyReport`，
   把策略表与实际 opcode 声明集**按值**对账，并加一条策略变异控制。新增输出：
   `OPCODE_REACHABILITY_POLICY rows=… audited=… planned=… deltas=… live=… liveRows=… reasons=…`、
   `OPCODE_REACHABILITY_POLICY_COVERAGE declared=… classified=… unclassified=…`、
   `OPCODE_REACHABILITY_POLICY_DELTA 0xNN live=… target=… source=… 名字`（逐条）、`…_PLANNED`（逐条）、`…_FAIL`（逐条）。
   检查项：① 兼容档三集合必须与迁移前集合逐值相等（否则 `policy-live-set`）；
   ② 兼容档行尾消息名必须在 `src` 里有声明且**值等于该行字面量**（`policy-live-drift` —— 这就是「不能把别名误当新消息」的落地）；
   ③ 表行值必须是已声明 opcode（`policy-ghost`）、不得重复、不得给 `MsgWorldEnvelope` 建行；
   ④ delivery 规则（不得用裸 `Unreliable`；Bulk ⇒ `Reliable`；Control 不用裸 `Reliable`；State ⇒ `UnreliableNoDelay`；Event ⇒ `Reliable`/`ReliableNoNagle`）；
   ⑤ lane 映射与 `LaneWeights = {4,8,4,1}`、`LaneCount = 4`；
   ⑥ **15 个通道 delta 逐值钉住**（清单少了或多出都失败），这 15 个值就是目标档与兼容档的全部差异，即 P3 审计清单。
   `-SelfTest` 增加第二条变异控制：把兼容档里的 `innerType == 0x79)` 改成 `0x7A)`，必须被抓到。

### 修改文件
| 文件 | 改动 |
| --- | --- |
| `multiplayer_mod/src/EtgMultiplayerTransportPolicy.cs` | 新增（17449 B，LF，BOM=False）：lane/权重/两档表/TryGet/LaneOf |
| `multiplayer_mod/src/EtgMultiplayerMod.cs` | `ChannelIdOf` 改为薄包装，纯搬家，行为不变；注释写明字面量与 `Msg*` 常量的对应由门核对 |
| `multiplayer_mod/tests/test_opcode_reachability.ps1` | 新增 POLICY 段与策略变异控制（22132 B/443 行 → 40180 B/772 行；LF、BOM=False、全 ASCII） |
| `multiplayer_mod/build/candidates/r8-bbb6aab53cb5-p79-fbca8d.json` | 候选 profile 重建（`tests/**` 是候选输入，inputs=417） |

### 验证结果
| 验证 | 命令 | 读数 |
| --- | --- | --- |
| opcode 覆盖门（基线） | `tests/test_opcode_reachability.ps1` | `DECLARED pairs=150 values=130 aliases=20 domainTokens=166`；`declared=150 values=130 reachable=130 unreachable=0 domains=3`；`POLICY rows=68 audited=62 planned=6 deltas=15 live=Control:15/State:5/Bulk:4/Event:fallback liveRows=24 reasons=0`；`COVERAGE declared=130 classified=68 unclassified=62`；exit 0 |
| opcode 覆盖门（自测） | `tests/test_opcode_reachability.ps1 -SelfTest` | `SELFTEST baseline_unreachable=0 baseline_exit=0 mutated_unreachable=1 mutated_exit=1 caught=True surgical=True`（删 `EtgMultiplayerMod.cs:4773 0x1a "else if (type == MsgEnemyDeath)"` ⇒ `0x1a` 变 unreachable）；`POLICY_MUTATION baseline_reasons=0 mutated_reasons=3 caught=True`；exit 0 |
| 产品编译 | `build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`，0 error；62 条 warning 全为既有类别（其中 25 条是新 DTO 字段的 CS0649，P2 由 adapter 填充），新策略表零 warning |
| R12 契约 | `tests/test_r12_contracts.ps1 -CandidateManifest …fbca8d.json` | `R12_RESUME_GUARD control_missed=0 reasons=0`；`R12_RESULT infra=PASS protocol=79 recovery=6 failures=0` |
| R13 契约 | `tests/test_r13_contracts.ps1 -CandidateManifest …fbca8d.json` | `R13_STEAM_GUARD control_missed=0 reasons=0`；`R13_TRANSPORT_GUARD control_missed=0 reasons=0`；`R13_RESULT infra=PASS failures=0` |
| R1 契约 | `tests/test_r1_contracts.ps1 -CandidateManifest …fbca8d.json` | `TOTAL PASS 222/222`，exit 0 |
| 编码体检 | Python 严格解码 | 策略表 `bom False crlf 0 nonascii 3310`；门脚本 `bom False crlf 0 nonascii 0`（PS 5.1 无 BOM 脚本不能含非 ASCII） |

目标档与兼容档的**全部**差异（15 个值，P3 审计清单）：
`0x0B MsgFloorDescriptor`、`0x0C MsgFloorReady`、`0x0D MsgRecoveryHandshake`、`0x14 MsgEnemyRequest`、
`0x16 MsgTemplateCatalogRequest`、`0x19 MsgWeaponDescriptorRequest`、`0x49 MsgGoopRequest`、`0x7E MsgLeaveSession`、
`0x83 MsgRestartFoyer`、`0x86 MsgGoopBaselineApplied`、`0xAE MsgGenAuthority` → **Control**；
`0x17 MsgTemplateCatalog`、`0x4B MsgCoinBaseline`、`0x4C MsgGoopDefinitions` → **Bulk**；`0x7B MsgPlayerViewport` → **State**。

### 遇到的问题
1. **PowerShell 不接受以 `+` 开头的续行**（运算符必须放上一行末尾）。按 C# 习惯写了 9 处，报 `方法调用中缺少")"`、
   `语句块或类型定义中缺少右"}"`、`表达式或语句中包含意外的标记")"`（首个错误指向 :497）。修法：串联结果提升为具名变量或用行尾 `+`。
   教训：这门脚本是无 BOM 纯 ASCII 的，改它时不要顺手写中文注释（Windows PowerShell 5.1 会按 ANSI 解码，注释会吞掉换行）。
2. **加 `COVERAGE` 行时漏了字段**：`Write-TransportPolicyReport` 新读 `$Result.declaredCount`，但 `Invoke-TransportPolicyCheck`
   的两个返回对象里都没有该字段 ⇒ 在 `Set-StrictMode` 下算术得空。修法：在函数开头算一次 `$declaredCount`
   （从 `$Reachability.declaredValues.Count`，带 null 保护），两条 return 路径都带上。教训：报告层新增的每个字段都要在**所有**返回路径上补齐。
3. **口径差异**：门报 `pairs=150 values=130 aliases=20`，而更早的一次性盘点（`tmp_opcodes.txt`）报「127 字面量 + 23 别名」。
   两者扫描规则不同（门支持别名传递解析并对齐域名），**以门为准**；旧的盘点数字不再作为判据。
4. **策略表里用十六进制字面量而不是 `Msg*` 常量**：opcode 常量分散在 139 个 `src` 文件、且多数是各文件的 `private const`，
   策略表（同命名空间但另一个类）引用不到。因此改成「表里写值 + 行尾写名字」，由门的 `policy-live-drift` 检查做**值级**核对
   （行尾名字必须真实声明且值相等），这样既不需要把常量提升为公共 API，也不会出现名字/数值漂移。

### 诚实边界
- **本步没有运行时验证**：策略表还没有消费者——`EtgMultiplayerSteamSocketsTransport`（P2）尚未创建，
  当前 `SendTo` 仍走 UDP/Legacy 路径的 `TransportPolicyFor` → `SteamTransportPolicy.ReliabilityFor`（全局档）。
  因此本步证明的是「表与 opcode 空间一致、兼容档逐值未变、门能抓到漂移」，不是「线上按 lane 分流了」。
- `PolicySource.Planned` 的 6 行与 15 个通道 delta 是按方案 §9.3 的**审计结论**录入的，尚未在真实流量上验证其正确性（方案本来就要求 P3 逐 opcode 审计）。
- `COVERAGE unclassified=62` 是「已声明但目标档尚未覆盖」的 opcode 数（含只在嵌套 envelope 内出现的类型），是 P3 的剩余工作面，不是缺陷计数。
- 兼容档仍是 P2 的**短期验证基线**：它刻意与迁移前行为一致，不能因为有业务重发就永久把 HELLO/事务/基线留在可丢档（方案 §9.1）。

### 下一步计划
1. **P1.4**：backend 工厂与 metadata v2 —— `TransportKind.Steam` 由 `SteamSocketsTransport` 承接，房间元数据加版本化 transport 字段，
   新旧房间互相隔离（旧客户端不得混入新协议房间），Legacy 只能显式选择、禁止自动回退。
2. **P1.5**：UDP adapter 适配新契约并编译验证。
3. 之后进入 P2：实现 `src/EtgMultiplayerSteamSocketsTransport.cs`，并让 `SendTo` 真正消费本策略表（届时才做运行时实跑与四端回归）。

## P1.4 backend 工厂与 metadata v2/t 隔离旧新房间 ✅

- **状态**：完成（离线门 + 夹具编译全绿；本步不含任何运行时联机验证）
- **完成内容**
  1. `src/EtgMultiplayerTransport.cs` 新增 `SteamTransportCapabilities`（`Sockets = "sns1"`、`LegacyP2P = "p2p1"`、`For(SteamBackendKind)`），成为发布、目录、LobbyEnter 三处**唯一**的传输能力来源；注释写死它是 Mod 自己的传输契约版本，不是 Steam SDK 接口版本。
  2. `src/EtgMultiplayerSteamLobby.cs` 的 `SteamLobbyMetadata` 升为版本化 schema：新常量 `LegacySchemaVersion = 1`、`SchemaVersion = 2`、`MaxTransportCharacters = 16`；新字段 `MetadataVersion`（默认 2）、`TransportCapability`。`Serialize()` 按版本分别输出八键 `v=2;t=…;p=…;r=…;c=…;h=…;s=…;j=…` 或旧六键 `p=…;r=…;c=…;h=…;s=…;j=…`。`TryParse` 新增 `v`/`t` 两条键位：`v` 只接受 1..2（否则 `bad-metadata-version`），`t` 只校验形状 `[0-9a-z]{1,16}`（否则 `bad-transport-capability`），**取值不校验**（未知 t 必须能被解析出来显示"不兼容"，绝不默认成任一种后端）。合法形状恰好两种：`{p,r,c,h,s,j}` 与 `{v,t,p,r,c,h,s,j}`；只有 v 或只有 t ⇒ `half-upgraded-metadata`；键数与版本不自洽 ⇒ `bad-metadata-version` / `incomplete-metadata`。
  3. 判定 API：`MatchesTransport(string expectedTransport)`（先要求 `MetadataVersion == SchemaVersion`，expected 为空即不匹配）与 `MatchesCapabilities(int protocol, int recovery, string contentHash, string expectedTransport)`（先判传输，再判协议/恢复/内容）。`SteamLobbySession.HandleLobbyEnter(...)` 增加 `string expectedTransport` 参数（在 `contentHash` 之后、`recoveringMember` 之前），传输单独不匹配时报 `Reason = "metadata-transport"`，不再混进 `metadata-mismatch`。
  4. 发布流程改为计划 §11.2 的六步：`SetLobbyJoinable(false)` → 写草稿（`j=false`、phase=`publishing`）→ readback 校验 → `BeginSteamHostSession()` 真的建成 listener/poll group → 写回 `j=true`、phase=`lobby` → 再 readback 校验 → 才允许 SDK joinable。新增 `WriteSteamMetadata(lobby, meta, phase)` 与 `VerifySteamMetadataReadback(lobby, expectedJoinable, out parsed)`；草稿不计入 `steamMetadataPublished`；能力串为空直接失败（`metadata-no-transport`）。
  5. 目录与授权同源：`ReadDirectoryRoom` 的 `compatible` 与 `ValidateSteamRoomAuthority` 的内容判定都改用带 `ActiveSteamTransportCapability` 的四参 `MatchesCapabilities`。旧六键房间能被列出，但 `Compatible = false`、`Joinable = false`、授权必失败。
  6. 后端单一来源：`src/EtgMultiplayerMod.cs` 新增 `SelectedSteamBackendKind()`（当前恒 `SteamBackendKind.LegacyP2P`，P2 在这里按能力/显式开关切换，**失败后绝不回头用 Legacy**）与 `ActiveSteamTransportCapability`；`TransportName` 改为按具体后端输出 `steam-sockets` / `steam-p2p`；`InstallSteamTransport()` 日志补 `backend=`/`capability=`。
  7. 夹具：`tests/SteamDirectoryTests.cs` 增 `Capability` 桩字段 + 八键 `Metadata(...)` 工厂 + 传输隔离/半升级/反向隔离三组用例；`tests/R13ContractTests.cs` 的 `GoodMetadata` 支持指定 transport，新增"房间 p2p1、本端 sns1 ⇒ `metadata-transport`"用例，roundTrip 断言补 `MetadataVersion`/`TransportCapability`；`tests/SteamMembershipTests.cs` 四处 `HandleLobbyEnter` 调用补 capability。

- **修改文件**

| 文件 | 改动 |
| --- | --- |
| `src/EtgMultiplayerTransport.cs` | 新增 `SteamTransportCapabilities`（sns1/p2p1 与 `For(...)`） |
| `src/EtgMultiplayerSteamLobby.cs` | metadata v1/v2 schema、`Serialize`/`TryParse` 版本化、`MatchesTransport`、四参 `MatchesCapabilities`、`HandleLobbyEnter` 加 expectedTransport |
| `src/EtgMultiplayerSteamBridge.cs` | 发布六步重写、`WriteSteamMetadata`/`VerifySteamMetadataReadback`、两处 `HandleLobbyEnter` 调用补能力 |
| `src/EtgMultiplayerSteamDirectory.cs` | `ReadDirectoryRoom` / `ValidateSteamRoomAuthority` 改用四参 `MatchesCapabilities` |
| `src/EtgMultiplayerMod.cs` | `SelectedSteamBackendKind()`、`ActiveSteamTransportCapability`、`TransportName` 后端感知 |
| `src/EtgMultiplayerSteamTransport.cs` | 安装日志补 backend/capability |
| `tests/SteamDirectoryTests.cs` | 八键 metadata 工厂、传输隔离/半升级/反向隔离用例 |
| `tests/R13ContractTests.cs` | `GoodMetadata(..., transport)`、`metadata-transport` 隔离用例、roundTrip 断言 |
| `tests/SteamMembershipTests.cs` | 四处调用补 capability |

- **验证结果**

| 项目 | 命令 | 结果 |
| --- | --- | --- |
| 产品编译 | `build_and_run.ps1 -BuildOnly` | exit 0、0 error、`BUILD-OK NOT-DEPLOYED` |
| 目录门 | `tests/test_steam_directory.ps1` | `STEAM_DIRECTORY PASS checks=46`（首跑 FAIL，见问题 1） |
| 成员门 | `tests/test_steam_membership.ps1` | `STEAM_MEMBERSHIP PASS checks=364` |
| R12 契约 | `tests/test_r12_contracts.ps1 -CandidateManifest build/candidates/r8-aef8efaa4a4f-p79-5cca50.json` | `infra=PASS failures=0`（`R12_RESUME_GUARD control_missed=0 reasons=0`） |
| R13 契约 | `tests/test_r13_contracts.ps1 -CandidateManifest …r8-aef8efaa4a4f-p79-5cca50.json` | `infra=PASS failures=0`（`R13_STEAM_GUARD`/`R13_TRANSPORT_GUARD` 均 `control_missed=0 reasons=0`） |
| R1 离线 | `tests/test_r1_contracts.ps1 -CandidateManifest …r8-aef8efaa4a4f-p79-5cca50.json` | `TOTAL PASS 222/222` |
| opcode 门 | `tests/test_opcode_reachability.ps1` | `declared=150 values=130 reachable=130 unreachable=0`；`POLICY rows=68 audited=62 planned=6 deltas=15 reasons=0` |
| opcode 门自测 | `tests/test_opcode_reachability.ps1 -SelfTest` | `caught=True surgical=True`、`POLICY_MUTATION baseline_reasons=0 mutated_reasons=3 caught=True` |
| Steam 可用性 | `tests/test_steam_availability.ps1` | `STEAM_AVAILABILITY_CHECKS 17 FAILURES 0` |
| UI 契约 | `tests/test_ui_contracts.ps1` | `UI_RESULT infra=PASS failures=0` |
| 夹具编译 | `build_and_run.ps1 -DeployOnly` → `build/make_candidate.ps1` → `tests/run_four_player.ps1 -CompileOnly -CandidateProfile build/candidates/r8-6bd372f9172f-p79-67295b.json` | `R1_FIXTURE_COMPILE_OK; INPUTS_VALIDATED; GAME_NOT_LAUNCHED; selected=0`（exit 0，run=`build/four-player/r1-20260928-044501-703`） |

- **遇到的问题**
  1. **旧六键房间被误判成损坏 metadata**：`TryParse` 的旧格式分支写的是 `parsed.MetadataVersion != LegacySchemaVersion`，而该字段默认值是 `SchemaVersion`（2），于是每个六键房间都走 `incomplete-metadata` 被拒；目录门首跑因此 FAIL（`transport mismatch is not joinable: p=79;r=6;c=A8311B8B;h=…;s=fc716dd0;j=1`）。修法：旧格式分支**显式** `parsed.MetadataVersion = LegacySchemaVersion;`，不再拿默认值比较。
  2. **产品构建不可复现**：连续三次 `build_and_run.ps1 -BuildOnly` 得到三个不同的 `build/EtgMultiplayerMod.dll` sha256（`05757CEA…` → `F63EBD2B…` → `0942DB87…`）。因此候选 profile **必须在最后一次构建之后**生成，否则 `-CandidateProfile` 门报 `R1_INVALID INVALID product for candidate <id>`（首次踩到就是先 make_candidate、后 -DeployOnly 重建）。
  3. **候选参数形状**：`tests/run_four_player.ps1 -CandidateProfile` 收的是候选 **JSON 路径**；`-CandidateManifest` 是清单文件（`run_four_player.ps1` 自身按 TSV、`run_r1_dungeon.ps1` 按 CSV 解析），不是 JSON。
  4. **路径里有空格**：用 `file=(\S+)` 正则从 make_candidate 输出里取路径会在 "Enter the Gungeon" 处截断，必须取到行尾。
  5. `tests/FourPlayerMenuScenario.cs` 与 `tests/SteamAvailabilityTests.cs` 虽然出现 `SteamLobbySession`，但只用反射取类型 + 单 bool 构造器 + 字段读写，**不需要改**（已核，未改）。

- **诚实边界**
  - 本步只做**元数据契约与旧新房间隔离**，没有任何运行时联机证据；`SelectedSteamBackendKind()` 当前仍恒返回 `LegacyP2P`，也就是说标着 `sns1` 的房间此刻仍由旧 P2P 适配器承载，真正的 Sockets 适配器在 P2 落地。
  - 所有门都是离线编译 + 假件；`test_*` 系列未启动 Steam、未启动游戏，夹具编译门明确打印 `GAME_NOT_LAUNCHED`。
  - 未知传输串的行为是"能列出、显示不兼容、不可加入"，不是"拒绝显示"；方案 §11.1 的 readback 只证明本地可读，客户端仍需自行完整校验后才 ConnectP2P（P2 实现）。
  - 8 键 schema 的 512 字节上限沿用旧实现（`MaxTextBytes`），本步未重新测量字节数余量。

- **下一步计划**
  1. P1.5：`UDP adapter 适配与编译验证`（在 P1.1/P1.2 的新契约下补齐 UDP 适配与编译验证）。
  2. 随后进 P2：`src/EtgMultiplayerSteamSocketsTransport.cs` 实现，并把 `SelectedSteamBackendKind()` 切成按能力选后端。

## P1.5 UDP adapter 适配与编译验证 ✅

本步口径：UDP adapter 的**适配本体**在 P1.1 落地（四态接收 + 策略化发送 + 计数拆分）；P1.5 是它的**契约核验与编译/运行时取证**。本步**未改动任何 src/tests 文件**。

### 完成内容

1. 核验 UDP adapter 已按方案 §5.2 / §9.1 适配新契约：`Receive` 四态、`TrySend(PeerHandle, TransportSendPolicy, byte[], int, int)`、物理收包与内部排空分开计数（`PhysicalReceives` / `DeferredDrains`）、发送结果分开计数（`SendsSent` / `SendsFailed` / `SendsNotConnected` / `SendsInvalidPackets`）。
2. 逐条读取 `tests/R12ContractTests.cs:75-215`，确认 UDP adapter 的离线契约断言确实存在且指向真实 `UdpTransport` 对象（U-01…U-05 + 契约表），详见验证结果表。
3. 复核控制流：收包循环守卫（`src/EtgMultiplayerMod.cs:4561`）为
   `while (activeTransport != null && activeTransport.State != TransportState.Closed && activeTransport.State != TransportState.Failed && processed < MaxDatagramsPerFrame)`；
   `PendingBytes` 只剩 UDP 专有**诊断**读数（`:4569` profiler 队列深度、`:4729` 泵后残留计数、`:6645` 诊断行），不再参与控制流。
4. 复核四态处理（`src/EtgMultiplayerMod.cs:4584-4601`）：`Fatal` ⇒ `receiveFatal++` + `pumpHardStop++` + `break`；`Rejected` ⇒ `receiveRejected++` + `continue`；`Empty`（或非 `Packet`）⇒ `break`；`Packet` ⇒ 用 transport-neutral `PeerHandle`（`:4607  PeerHandle from = received.peer;`）交给业务层。
5. 编译验证：产品 `build_and_run.ps1` 绿；夹具编译门 `tests/run_four_player.ps1 -CompileOnly -CandidateProfile …` ⇒ `R1_FIXTURE_COMPILE_OK; INPUTS_VALIDATED; GAME_NOT_LAUNCHED; selected=0`。
6. **两实例真实运行时烟测（UDP 路径）**：`build_and_run.ps1`（无开关）= 编译 + 部署 + 启动两个 EtG 实例（tag=A `-etgm-listen 7777 -etgm-autohost`，tag=B `-etgm-listen 7778 -etgm-connect 127.0.0.1:7777`），运行约 110 秒后 `Stop-Process` 收尾（收尾读数 `EtG alive after kill: 0`）。
7. 候选与离线门（重建于最后一次构建之后，DLL 与 profile 同源）：`build/make_candidate.ps1 -Note "P1.5 UDP adapter conforms to the new ITransport contract"` ⇒ `CANDIDATE r8-21689c631913-p79-ac8f17 inputs=417`；同候选下 R12 / R13 / R1 三门全绿。

### 修改文件

| 文件 | 改动 |
| --- | --- |
| （无） | 本步 0 处 `src/`、`tests/` 改动：适配本体在 P1.1，本步只核验与取证 |
| `build/candidates/r8-21689c631913-p79-ac8f17.json` | 新候选 profile（产物，非源码） |
| `build/next-round/r12-contracts-20260928-045130-207/` | R12 证据目录 |
| `build/next-round/r13-contracts-20260928-045131-881/` | R13 证据目录 |
| `build/next-round/r1-offline-20260928-045133-111/` | R1 证据目录 |
| `build/four-player/r1-20260928-045216-560/` | 夹具编译门证据目录 |
| `BepInEx/plugins/etgm_logs/etgm_pid78340.log` `etgm_pid83852.log` | 烟测两端插件日志（259~262 KB，含 `UDP_READY` / `LINK` / `[diag]` 行） |

### 验证结果

| 验证 | 读数 |
| --- | --- |
| R12 UDP 契约（U-01…U-05） | U-01 同一 endpoint 稳定句柄、不同 endpoint 必不同、句柄非零且可打印但不透明；U-02 `PhysicalReceives`/`DeferredDrains` 从 0 起（对照：旧形态把 deferred drain 也算物理收包，读到 3/2）；U-03 未绑定 ⇒ `Receive` 返回 `Fatal` 且 `packet == null`、`ReceivesRefusedClosed > 0`、`State == Closed`，`TrySend(default(PeerHandle), …)` ⇒ `NotConnected` 且只计入 `SendsNotConnected`；U-04 四个 channel 互不相同；U-05 重复 `Dispose` 不抛且保持 `Closed`，关闭后 `Receive` ⇒ `Fatal`、`TrySend` ⇒ `NotConnected` |
| R12 契约表 | `ITransport` 无 `PendingBytes`（计划 5.2）、`Receive` 返回 `ReceiveResult`、`TrySend` 第二参数为 `TransportSendPolicy`、`TransportState.Connecting == 4` 且既有 0..3 未重排、`SendResult` 0..6、`ReceiveResult` 0..3、`DeliveryKind` 0..3、`UdpTransport` 实现 `ITransport`、`ReceivedPacket` 带 sender/receivedAt/count/synthetic |
| `tests/test_r12_contracts.ps1 -CandidateManifest …ac8f17.json` | `R12_RESUME_GUARD control_missed=0 reasons=0`；`R12_RESULT infra=PASS candidate=r8-21689c631913-p79-ac8f17 protocol=79 recovery=6 failures=0`；run=`build/next-round/r12-contracts-20260928-045130-207` |
| `tests/test_r13_contracts.ps1 …` | `R13_STEAM_GUARD control_missed=0 reasons=0`、`R13_TRANSPORT_GUARD control_missed=0 reasons=0`、`infra=PASS failures=0`；run=`build/next-round/r13-contracts-20260928-045131-881` |
| `tests/test_r1_contracts.ps1 …` | `TOTAL PASS 222/222`；run=`build/next-round/r1-offline-20260928-045133-111` |
| 夹具编译门 | `R1_FIXTURE_COMPILE_OK; INPUTS_VALIDATED; GAME_NOT_LAUNCHED; selected=0`；`R1_RESULT infra=COMPILE_OK product=NOT_RUN protected=True`；run=`build/four-player/r1-20260928-045216-560` |
| 烟测：建链（client 端） | `04:50:05.984 Client target set from the command line: 127.0.0.1:7777 (udp).` / `UDP_READY requested=7778 bound=7778 pid=83852`；`04:50:08.679 Connection retry 1 to 127.0.0.1:7777`；`04:50:09.035 LINK tag=B link=Connecting peers=0`；`04:50:10.821 LINK tag=B link=Connected peers=1 peer=127.0.0.1:7777 slot=0 rxMs=278 rtt=290 txMs=0 sent=16 dec=58` |
| 烟测：终帧计数 | host（pid 78340）：`04:51:53.026 LINK tag=A link=Connected peers=1 peer=127.0.0.1:7778 slot=1 rxMs=34 rtt=24 txMs=19 sent=3491 dec=2952 self=2950`；client（pid 83852）：`04:51:52.974 LINK tag=B link=Connected peers=1 peer=127.0.0.1:7777 slot=0 rxMs=32 rtt=42 txMs=15 sent=2949 dec=3487 self=3487` |
| 烟测：四态计数 | 两端日志中 `recvFatal` 出现 0 次（`receiveFatal` 未被触发）；`UDP_READY` 各 1 次，端口与命令行一致（7777/7778） |
| 烟测：异常扫描 | 两端各仅 3 行命中 error-like 正则，且全是周期性 `replica visuals: win=30s …` 计数器汇总行，无异常/堆栈；收尾 `EtG alive after kill: 0` |

### 遇到的问题

1. `build_and_run.ps1` 只有 `-BuildOnly` / `-DeployOnly` 两个开关，没有“只启动不构建”；裸跑必然包含一次重建。而本仓库构建不可复现（P1.4 已记：同一源码连续三次构建得到三个不同的 `build/EtgMultiplayerMod.dll` sha256），因此候选 profile 必须在**最后一次构建之后**重建。本步顺序固定为：裸跑（末次构建 + 部署）→ `make_candidate.ps1` → 离线门。
2. `tests/run_runtime_smoke.ps1` 在 round 12 已判 DEPRECATED（只留 shim，替代品是四端 runner 与离线门套件），因此 UDP 运行时回归不能拿它当工具；本步改用 `build_and_run.ps1` 的两实例双机位路径（UDP host/client，端口 7777/7778）。
3. 该烟测不是四端矩阵：未收集 `-etgm-frame-series` 帧序列（该开关属于 `run_four_player.ps1` runner），所以 R3 的 p95/max 卡顿读数不在本步，留给 P5 真实四端回归。
4. UDP adapter **不产生** `TransportState.Connecting` / `Connected`：实现只赋 `Closed`（`:23` 初值、`:236` 释放）、`Listening`（`:89`）、`Failed`（`:103`）。日志里的 `link=Connecting → Connected` 是 Mod 会话/链路层状态，不是 adapter 状态；两者不可混为一谈，记明以免后续误判。

### 诚实边界

- 两实例烟测证明的是**本机 UDP 路径**在真实 Unity 进程里能建链、双向跑流量、四态计数无 Fatal；**不构成**四端矩阵、弱网档位、≥60 分钟长稳或 Steam Sockets 路径的证明。
- 本步没有改一行 `src/` / `tests/`：UDP 适配本体在 P1.1，本步是契约核验 + 编译/运行时取证；“问题 4”记录的是实现事实，不是本步引入的缺陷。
- 烟测与离线门在同一台机器上并行执行，`rtt` / `rxMs` 只作“链路活着”的证据，**不作性能指标**（真实 p50/p95 属于 P5）。
- 日志异常扫描是文本正则（`Exception|exception|ERROR|Error:|failed|FAIL|Assert|NullReference`），不是完整异常审计；BepInEx 侧 `LogOutput.log` 未单独审阅。

### 下一步计划

P1 阶段验收（方案 §14 P1 行：`UDP/fake 编译通过；旧新房间明确隔离`）已满足 ⇒ 进入 **P2**：`EtgMultiplayerSteamSocketsTransport.cs` 实现（连接表 / poll group / 收发 / Close / 统计），随后 `SteamBridge Install/Open/BeginHost/BeginClient/Reconnect 异步化`、事件代次隔离、`PumpReceive` 收包复制与释放、双账号握手与恢复验证。

## P2.1 Sockets adapter 本体与离线假件用例（A01–A17） ✅

本步口径：按方案 §5.1–§5.4 交付**产品侧 Sockets adapter**本体，并用 **DTO 级假 bridge** 做离线验证。adapter **尚未接进 Mod 控制流**（`SelectedSteamBackendKind()` 仍恒返回 `LegacyP2P`），本步**没有**真 bridge / Steam 运行时 / 真实 P2P 路由证据。

### 完成内容

1. 新增 `src/EtgMultiplayerSteamSocketsTransport.cs`（906 行 / 42061 B，C# 5、不引用 UnityEngine）：`internal sealed class SteamSocketsTransport : ISteamPeerTransport`。构造 `(EgmNetExports exports, ulong contextToken, Func<double> clock)`；连接表 `Dictionary<uint, PeerRecord> byNative` + `Dictionary<int, PeerRecord> byPeerId`；listen / poll group 生命周期（`BeginListen` → `EnsurePollGroup` → `CloseAll` / `Dispose`）；事件泵 `PumpEvents()`；四态 `Receive(out ReceivedPacket)`；策略化 `TrySend(PeerHandle, TransportSendPolicy, byte[], int, int)`；`GetStats()` 汇总 bridge 侧消息计数。
2. 方案 §5.3 / §5.4 纪律逐条落地：
   - `BeginConnect` 成功 ⇒ 只代表**创建尝试**成功，连接状态一律由事件推进（不假装 Connected）；`ConnectP2P` 请求带 `connectionTag = ++tagCounter`（listen 同样占一个号），`operation` / `attempt` 存进记录并由 `OperationGeneration` / `AttemptGeneration` 对外暴露。
   - `PumpEvents()` 有界取事件（批 32、单次上限 256）；事件队列容量 256，溢出丢**最旧**并计入 `EventsDropped`。
   - `TryDequeueEvent` 只出队，不做隐式建连；入站连接先作为事件上报，由上层校验后调 `TryAcceptIncoming`（`AcceptConnection` 成功仍**不**置 Connected）。
   - `Receive` 每次只交付**一条**消息：native 一批多槽时余量进 `pendingPackets`；截断 / 零长槽位被消费但不交付（`ReceiveTruncated++`；有槽无包 ⇒ 该轮返回 `Rejected`）。
   - `MaxDatagramBytes => WireProtocol.DatagramBudget`（1200）——新 API 支持更大消息 ≠ 现在扩大游戏包。
   - 终态事件只上报一次并立刻 `Release(record)`；关闭原因映射 `EndAppGeneric=1000` / `EndAppProtocolError=1001` / `EndMiscTimeout=5003`。
3. 进程级 peer 句柄分配（§5.4「不重置、不绕回、耗尽明确失败」）：`src/EtgMultiplayerTransport.cs` 新增 `internal static class PeerHandleAllocator`（`Next()` = `Interlocked.Increment`；`value <= 0` ⇒ `Interlocked.Decrement` 并抛 `InvalidOperationException("peer handle ids are exhausted; the process must not wrap around (plan 5.4)")`）；`src/EtgMultiplayerUdpTransport.cs` 与 `src/EtgMultiplayerSteamTransport.cs` 的本地 `handleCounter` 改用它（Legacy 保留原 8 槽复用上限）。
4. lane 配置统一来源：`src/EtgMultiplayerTransportPolicy.cs` 新增 `FillLanes(int[] priorities, ushort[] weights)`（null ⇒ `ArgumentNullException`、长度 < 4 ⇒ `ArgumentException`；写出 `TransportLane` 4 条 lane 与权重 4/8/4/1）与 `SteamSocketsSendFlags { Unreliable=0; UnreliableNoDelay=5; Reliable=8; ReliableNoNagle=9; For(DeliveryKind) }`（越界抛 `ArgumentOutOfRangeException`）；adapter 不再自造 lane 表。
5. 新增离线假件 `tests/steam-sockets/FakeBridgeExports.cs`：DTO 级 `FakeBridge` 装齐 22 个导出，其中 11 个「adapter 不该调用」的导出一被调用即 `NotSupportedException`；含所有权注入（`FailedReleased` / `FailedLeaked`）、`Script_ReceiveOwnershipMismatch`、`Script_TruncateNext`、消息账（`MessagesAllocated` / `MessagesKeptBack` / `LiveBuffers` / `DoubleFreeDetected`）与字段级观察点（`LastConnectionTag` / `LastLaneCount` / `LastEntriesCapacity` / `LastAllocateMode` …）。
6. 新增用例 `tests/steam-sockets/AdapterTests.cs`（A01–A17）；`tests/steam-sockets/TestSupport.cs` 增加 `Adapter` 模式分派（反射取 `EtgMultiplayer.SteamSocketsTests.AdapterTests.All`，缺用例时 `blockedReason = "Adapter test cases were not compiled."`）与 scope / verificationLimit 文案；`tests/test_steam_sockets.ps1` 增加 `Adapter` 模式（`[ValidateSet('Fixture','Candidate','Native','Adapter')]`、用例过滤 `^[FCNA]\d{2}$`、`-CandidateSources` 必需守卫、源集合追加 `AdapterTests.cs` + `FakeBridgeExports.cs`）。

### 修改文件

| 文件 | 改动 |
| --- | --- |
| `src/EtgMultiplayerSteamSocketsTransport.cs` | **新增**：Sockets adapter 本体（906 行） |
| `src/EtgMultiplayerTransport.cs` | 新增 `PeerHandleAllocator`（进程级非零句柄、耗尽即失败、不绕回） |
| `src/EtgMultiplayerUdpTransport.cs` | 句柄分配改用 `PeerHandleAllocator`（删本地 `handleCounter`） |
| `src/EtgMultiplayerSteamTransport.cs` | 同上（保留原 8 槽复用上限） |
| `src/EtgMultiplayerTransportPolicy.cs` | 新增 `FillLanes` 与 `SteamSocketsSendFlags` |
| `tests/steam-sockets/FakeBridgeExports.cs` | **新增**：DTO 级假 bridge（22 导出 + 失败/所有权注入） |
| `tests/steam-sockets/AdapterTests.cs` | **新增**：A01–A17 |
| `tests/steam-sockets/TestSupport.cs` | 增加 `Adapter` 模式分派与诚实边界文案 |
| `tests/test_steam_sockets.ps1` | 增加 `Adapter` 模式（源集合 / 守卫；文件已改写为 UTF-8 **BOM + CRLF**） |
| `build/candidates/r8-76a1c78ae754-p79-487e36.json` | 新候选 profile（产物，非源码） |
| `build/next-round/steam-sockets-20260928-053830-089-c8a6530e/` | Adapter 模式证据目录 |
| `build/next-round/r12-contracts-20260928-054001-909/`、`…r13-contracts-20260928-054003-381/`、`build/four-player/r1-20260928-054008-026/` | 各门证据目录（新候选下） |

### 验证结果

| 验证 | 读数 |
| --- | --- |
| Adapter 模式（17 例 A01–A17） | `SUMMARY scope=product-sockets-adapter pass=17 fail=0 blocked=0 productVerified=false`；`STEAM_SOCKETS_EXIT 0`；run=`build/next-round/steam-sockets-20260928-053830-089-c8a6530e` |
| A01–A17 覆盖点 | A01 plan-5.2 接线守卫/后端身份/flags/lane；A02 plan-5.3 listen 只占一个 listener + 一个 poll group；A03 plan-5.3 连接请求字段且不假装连接；A04 plan-5.3 泵事件推进聚合状态且不重复上报；A05 plan-13.1 入站先报告后按需 accept；A06 plan-4.3 别的 listener / 过期 context / 未知事件类型忽略；A07 plan-9 终态只报一次并释放 peer；A08 plan-5.2 发送携带 lane/flags/私有拷贝；A09 plan-5.2 非法发送归类 `InvalidPacket` 且不触达 native；A10 plan-9 一批 native 收包每次只交一个；A11 plan-9 截断/零长被消费但不交付；A12 plan-4.3 无 poll group / 所有权不符 / native 失败显式表达；A13 plan-5.4 `CloseAll`/`Dispose` 恰好释放一次；A14 plan-5.4 已释放/已结束拒绝工作；A15 plan-4.3 事件队列有界丢最旧；A16 plan-5.4 peer id 进程内唯一不复用；A17 plan-4.3 stats 带 bridge 计数且读失败可解释 |
| Fixture 模式回归（harness 改过） | `SUMMARY scope=fixture-self-test pass=14 fail=0 blocked=0 productVerified=false`；exit 0 |
| Native 模式回归（真 bridge `native/steamnet_bridge/build/x64/Release/etgm_steamnet_bridge.dll`） | N01–N10 全 PASS、`SUMMARY scope=native-bridge-loader pass=10 fail=0 blocked=0 productVerified=false`；exit 0 |
| 产品构建 | `build_and_run.ps1 -BuildOnly` ⇒ `BUILD-OK NOT-DEPLOYED`（仅既有 warning）；`-DeployOnly` ⇒ `BUILD-OK DEPLOYED-NOT-STARTED` |
| 候选 | `r8-76a1c78ae754-p79-487e36`（inputs=418） |
| `tests/test_r12_contracts.ps1` | `R12_RESUME_GUARD control_missed=0 reasons=0`；`R12_RESULT infra=PASS candidate=r8-76a1c78ae754-p79-487e36 protocol=79 recovery=6 failures=0`；run=`build/next-round/r12-contracts-20260928-054001-909` |
| `tests/test_r13_contracts.ps1` | `R13_STEAM_GUARD control_missed=0 reasons=0`、`R13_TRANSPORT_GUARD control_missed=0 reasons=0`、`infra=PASS failures=0`；run=`build/next-round/r13-contracts-20260928-054003-381` |
| `tests/test_r1_contracts.ps1` | `TOTAL PASS 222/222` |
| `tests/test_opcode_reachability.ps1`（改过 `src/EtgMultiplayerTransportPolicy.cs`，必跑） | exit 0：`OPCODE_REACHABILITY declared=150 values=130 reachable=130 unreachable=0 domains=3`；`…_POLICY rows=68 audited=62 planned=6 deltas=15 live=Control:15/State:5/Bulk:4/Event:fallback liveRows=24 reasons=0`；`…_POLICY_COVERAGE declared=130 classified=68 unclassified=62` |
| 夹具编译门 | `R1_FIXTURE_COMPILE_OK; INPUTS_VALIDATED; GAME_NOT_LAUNCHED; selected=0`；`R1_RESULT infra=COMPILE_OK product=NOT_RUN protected=True`；run=`build/four-player/r1-20260928-054008-026` |

### 遇到的问题

1. **产品 .NET 边界比夹具更严**：`build_and_run.ps1 -BuildOnly` 首跑报 `src/EtgMultiplayerSteamSocketsTransport.cs(580,46): error CS0117: “System.IntPtr”并不包含“Add”的定义` —— 游戏侧 mscorlib 是 .NET 3.5（Unity 5.6），没有 `IntPtr.Add`（.NET 4.0 才有），而离线夹具用 .NET 4.x mscorlib 因而不报。修法：`new IntPtr(dataAddress.ToInt64() + (long)offset)`；并对全文件复扫 `IntPtr.Add|Array.Empty|IsNullOrWhiteSpace|HasFlag|Marshal.SizeOf<|Task.|ConcurrentQueue|ConcurrentDictionary|Tuple|volatile|Stopwatch` 确认无其它 .NET 4+ API。**教训：任何新 API 先过 `build_and_run.ps1 -BuildOnly`。**
2. **首跑 14/17，三处失败**（判定与修法见下，两处改产品、一处改夹具）：
   1. **A03** `connection tag expected=41 actual=1`：夹具把 `BeginConnect(steamId, virtualPort, operation, attempt, …)` 的第 3 参当成 native tag。产品实际用 `request.connectionTag = ++tagCounter`（listen 也吃一个号），`operation`/`attempt` 是记录字段。判定：夹具期望写错 ⇒ 改夹具为「tag 必须为正且不等于 operation id」。
   2. **A11** `truncated and empty messages must not count as messages expected=0 actual=3`：产品原先把 native 报回的**槽位数**当成交付消息数。判定：与 UDP adapter 同口径（只统计真正越过本层、交付给上层的内容；`SendsSent`/`BytesSent` 同理）⇒ 改产品：`MessagesReceived++` / `BytesReceived += copied` 搬进交付分支，`ReceiveMessagesReceived += slots` 保留为 native 槽位计数，并删掉只写不读的局部 `int delivered = 0;`。
   3. **A17** `state expected=Connected actual=Listening`：`RecomputeState()` 里 listener 判定排在连接判定之前。判定：与 Legacy 同口径（`src/EtgMultiplayerSteamTransport.cs:431` 只在没有 peer 时才从 Connected 退回 Listening），且 listener 是否存在已由 `GetStats().Listening` 单独表达 ⇒ 改产品：先扫连接表，`connected` ⇒ `Connected`；无连接但 `listener != 0` ⇒ `Listening`；否则 `Connecting`/`Closed`。
3. **PowerShell 5.1 对无 BOM 的 UTF-8 `.ps1` 按系统 ANSI(cp936/GBK) 解码**：给 `tests/test_steam_sockets.ps1` 加中文注释后，`Adapter` 分支被解析成**空体**（下一行 `$sources += …` 被吞进注释），脚本却**没有**语法错误——表现为「只编译了 5 个基础夹具源、harness 报 `blocked=1 detail="Unknown case filter."`」。定位手段：`[System.Management.Automation.Language.Parser]::ParseFile($p,[ref]$null,[ref]$null)` + 遍历 `IfStatementAst` 打印各 clause 语句数（`CLAUSE stmts=0 cond=$Mode -eq 'Adapter'` ⇒ 修后 `stmts=1`）。修法：文件统一 UTF-8 **BOM + CRLF**。**教训：判据是 AST 语句数，不是“那行文字还在不在”。**
4. **`-File` 传数组参数不生效**：`powershell.exe -File script.ps1 -CandidateSources a.cs b.cs` 会把后续 token 当位置参数（落到 `-TimeoutSeconds`，报 `无法将值"src/EtgMultiplayerProtocol.cs"转换为类型"System.Int32"`）。可行配方：`-Command "& '<绝对路径>' -CandidateSources 'a','b'"`（编辑器里以 python `subprocess` 驱动，cwd = `multiplayer_mod`）。
5. **夹具编译门首跑 `R1_INVALID INVALID product for candidate r8-b267017f383f-p79-cccd38: …\BepInEx\plugins\EtgMultiplayerMod.dll`**：`-BuildOnly` **不部署**，BepInEx 插件目录里仍是上一次的 DLL，与刚构建产物不同源。修法：固定顺序 = 构建 → `-DeployOnly` → `build/make_candidate.ps1` → 各门。
6. **假件侧编译错两处**：`EgmNetFailureStage` 成员名写错（真名 `EGMT_STAGE_NONE/ARGUMENTS/RUNTIME_MODULE/RUNTIME_EXPORTS/RUNTIME_INITIALIZED/SOCKETS_INTERFACE/UTILS_INTERFACE/LOCAL_IDENTITY/INTERNAL/CALLBACK_REGISTRATION/CONNECTION/LISTEN_SOCKET/CONNECT/ACCEPT`）；`:670 result.bytesCopied = bytes;` CS0266（long→int ⇒ `(int)bytes`）。

### 诚实边界

- Adapter 模式跑的是 **DTO 级假 bridge**：不是真 bridge、不是 Steam 运行时、不是真实 P2P 路由；用例 scope 文案已写死这一点（`productVerified=false`）。真 bridge 只覆盖到加载/绑定（Native 模式 N01–N10）。
- 假件里 `EgmNet_DrainEvents` **每次只交付一条事件**：managed 侧对非 blittable 结构体的 `ref` 参数是 marshaller 拷入/拷出，在没确认 marshaller 给出的是临时缓冲还是数组本体之前，往 `base + i*size` 写第 2..n 条可能写坏堆 ⇒ `count > 1` 的批量路径留给**真 bridge 集成**步骤覆盖。
- adapter **尚未接进 Mod 控制流**：`SelectedSteamBackendKind()` 仍恒 `LegacyP2P`，玩家实际仍走旧 P2P；`ConnectP2P` 的真实身份/路由/relay、弱网（fake lag/loss）、长稳与泄漏统计都不在本步证据内。
- 本步没有任何运行时联机证据：全部为离线编译 + 假件 + 真 bridge 的加载器检查；未启动 Steam、未启动游戏。

### 下一步计划

1. **P2.2**：`SteamBridge Install/Open/BeginHost/BeginClient/Reconnect 异步化`——把 `src/EtgMultiplayerSteamBridge.cs` 的同步 `Install`/Open 流程改成 Install → Open → BeginHost/BeginClient → Reconnect 的异步状态机（`BeginConnect` 只代表尝试；`Connecting` 期间不得阻塞主线程）。
2. 随后 `事件代次与旧事件隔离`、`PumpReceive 收包复制与释放`、`双账号握手与恢复验证`（方案 §13.1 ProbeSelfP2P 与 §14.3 第 4–6 关的落地路径）。
3. 全程保持：改 `src/`/`tests/` 后重跑候选 + R12/R13/R1 + opcode 门 + 夹具编译门。

## P2.2a 原生 relay/authentication 预热导出（`EgmNet_InitRelay`）+ 托管绑定 ✅

### 完成内容

- **为什么做**：方案 §6.1 第 3 步要求 `InstallSteamBridge` 预热 `InitRelayNetworkAccess()` / `InitAuthentication()`，而 bridge 源码 `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp:375-384` 自己写明这两个调用「have side effects and belong to `EgmNet_InitRelay`」。因此把预热做成**第 23 个导出**，而不是把裸接口指针交给 Mod。
- **导出语义**（与探针逐条验证一致）：
  - `int32_t EgmNet_InitRelay(uint64_t contextToken, int32_t *outRelayAvailability, int32_t *outAuthenticationAvailability)`；
  - 两个 out 指针**先写默认值** `k_ESteamNetworkingAvailability_NeverTried`（1）⇒ 指针可以为 `NULL`；
  - `contextToken == 0` ⇒ `EGMT_ERR_INVALID_ARGUMENT`；上下文没开或 token 陈旧 ⇒ `EGMT_ERR_CONTEXT_NOT_OPEN`；
  - 副作用（`utils->InitRelayNetworkAccess()`、`sockets->InitAuthentication()`）用 `InterlockedCompareExchange(&flag, 1, 0) == 0` 保证**进程内只发起一次**，重复调用只重新读数（重启 ping 测量/认证握手会丢掉运行时已完成的进度）；
  - `sockets`/`utils` 指针在 `g_contextLock` 内取出、**锁外**调用（status sink 会取同一把锁，且预热可能同步投递回调）；
  - availability 只上报：`Waiting`/`Attempting` 是「刚开始试」，**不是**失败判据，也不是 relay 就绪证明。
- **托管侧补齐 P2.2 的前置**：`src/EtgMultiplayerSteamSocketsNative.cs` 此前只有 `ProbeCapabilities`，**没有任何 context 包装**；本次加上 `OpenContext(ulong expectedSteamId, out EgmNetContextInfo)`（填 `EgmNetContextConfig{structSize, abiVersion, expectedSteamId}`）、`CloseContext(ulong contextToken)`、`InitRelay(ulong, out int, out int)`。
- **同期落盘（尚未接线）**：`src/EtgMultiplayerSteamConnectFlow.cs`（`SteamConnectFlow` / `AttemptRecord`）—— 按 §6.4/§6.5/§7.1 做「当前 connect attempt 代次」簿记：非当前 attempt、重复完成的 `CompleteOnce` 一律拒绝并计数，attempt id 耗尽抛异常不回绕（§5.4）。它是纯托管逻辑，可离线逐条验证，本步**没有**接进 `EtgMultiplayerSteamBridge.cs`。

### 修改文件

| 文件 | 改动 |
| --- | --- |
| `native/steamnet_bridge/include/etgm_steamnet_bridge.h` | 在 `EgmNet_GetContextStatus` 之后新增 `EgmNet_InitRelay` 声明 + 文档注释（副作用一次、out 可空、返回值集合） |
| `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp` | `EGMT_BUILD_ID 2026092703u → 2026092704u`；在 `EgmNet_CreateSocketPair` 之前新增 `EgmNet_InitRelay` 实现（一次性子效应 + 锁内取接口/锁外调用 + 陈旧 token 拒绝） |
| `native/steamnet_bridge/build_bridge.ps1` | `$requiredExports` 加入 `'EgmNet_InitRelay'` |
| `native/steamnet_bridge/probe/etgm_bridge_probe.cpp` | 新增 `Pfn_InitRelay` typedef、`BridgeApi::InitRelay` 字段、`GetProcAddress` 解析与 `*allResolved` 链、`AvailabilityName`/`IsAvailabilityValue` 辅助函数，以及 6 条检查（见验证表） |
| `src/EtgMultiplayerSteamSocketsNative.cs` | `EgmNet_InitRelayDelegate` 委托、`EgmNetExports` 字段、`AllNames` 名字（22 → 23）、`TryResolve` 解析、`OpenContext`/`CloseContext`/`InitRelay` 包装、注释里的导出数 22 → 23 |
| `tests/steam-sockets/FakeBridgeExports.cs` | 假件的 `EgmNet_InitRelay` 实现（`InitRelayCalls` 计数、`RelayAvailability`/`AuthenticationAvailability` 可脚本化、陈旧 token ⇒ `EGMT_ERR_CONTEXT_NOT_OPEN`） |
| `tests/steam-sockets/NativeTests.cs` | N01 的导出条数断言 22 → 23（`AllNames.Length` 断言自动跟随） |

### 验证结果

| 验证 | 读数 |
| --- | --- |
| bridge 重建（`native/steamnet_bridge/build_bridge.ps1`） | `13 headers verified`；`23 exports verified (dumpbin)`；`buildId=2026092704 abiVersion=3 bytes=256512 sha256=673025b083a6a0cebce318a38860d24f66338f247cbeca465b7defa0c7ef332f`；`etgm_steamnet_bridge.dll 256,512 bytes`；`etgm_bridge_probe.exe 257,536 bytes`；仅 2 条 C4819（`include/steam/steamclientpublic.h(1)`、`include/steam/steamuniverse.h(1)` 的 Valve 版权行，刻意不修） |
| 探针全量（真 bridge + 真 Steam 运行时 + 真游戏 `steam_api64.dll`） | exit 0、`== summary: 230 checks, 0 failed`；证据 `native/steamnet_bridge/build/evidence/p22-relay-probe.txt` |
| 6 条新检查 | `EgmNet_InitRelay accepted the live context token`、`the warm-up reported documented availability values`、`a repeated warm-up is accepted and keeps reporting`、`a zero token is refused as an invalid argument`、`the availability out pointers are optional`、`a warm-up on a closed context is refused` —— 逐条 PASS |
| relay/authentication 实测读数 | `relay availability = 2 (Waiting), authentication availability = 3 (Attempting)`（首次发起后的即时读数；探针只校验「是枚举里记载的取值」，不把它当成功判据） |
| 与 P0.3 压力关证据逐条比对 | 检查集合新增 10 条 = 6 条 relay + 4 条 lobby 导出解析（后者不属于本步改动：旧证据文件 `p03-stress-probe.txt` 早于探针的 lobby 步骤） |
| 产品构建 | `build_and_run.ps1 -BuildOnly` ⇒ `BUILD-OK NOT-DEPLOYED`（仅既有 warning，无 error） |
| Adapter 模式回归（17 例 A01–A17） | `SUMMARY scope=product-sockets-adapter pass=17 fail=0 blocked=0 productVerified=false`；`STEAM_SOCKETS_EXIT 0`；run=`build/next-round/steam-sockets-20260928-060009-842-4a11380f` |
| Native 模式回归（真 bridge） | `SUMMARY scope=native-bridge-loader pass=10 fail=0 blocked=0 productVerified=false`；`STEAM_SOCKETS_EXIT 0`；run=`build/next-round/steam-sockets-20260928-060028-511-bacb32b1` |

### 遇到的问题

1. **`build_bridge.ps1` 的导出名单只做「逐个 `-notmatch`」**：它只保证名单里的名字都在，**不检测多出来的导出** ⇒ 新导出必须手工加进 `$requiredExports`，否则实际是 23 个导出时照样打印「22 exports verified」。本次已加；这个检查的语义（名单式，非计数式）需要记住。
2. **`build_bridge.ps1` 落戳段落打印的是字面量 `$stampPath`**（未展开），属既有文案瑕疵，不影响 stamp 文件内容；无关注释/文案不在迁移范围，本次不改。
3. **探针 `Native` 模式必须带 `-CandidateSources`**：`tests/steam-sockets/NativeTests.cs` 引用产品绑定类型，缺参会直接 throw `Native mode needs -CandidateSources (the product sources under test).`（首跑就是这条，不是桥的问题）。
4. 探针新检查的**顺序约束**：`a warm-up on a closed context is refused` 必须在 `CloseContext(token1)` **之后**执行，否则读到的是 `EGMT_OK`，检查会失去意义（本次插在陈旧 close 检查之后、重开上下文之前）。

### 诚实边界

- relay/authentication 的读数取自**主账号单实例**运行时；`Waiting`/`Attempting` 只说明预热已发起。本步**没有**证明 relay 可用、没有真实远端路由、没有双账号握手。
- 托管包装（`OpenContext`/`CloseContext`/`InitRelay`）尚未被 `src/EtgMultiplayerSteamBridge.cs` 调用：`SelectedSteamBackendKind()` 仍恒 `LegacyP2P`，玩家实际仍走旧 ISteamNetworking 路径。
- `src/EtgMultiplayerSteamConnectFlow.cs` 目前只有单元级可验证性（无调用方），其离线用例随 P2.2 的接线一起补。
- 本子步未重跑 R12/R13/R1/opcode/夹具编译门：改动只落在 `native/` 与 `tests/steam-sockets/` 夹具（不是候选输入里的产品网络路径）；这些门在 P2.2 整体收尾时统一重跑。

### 下一步计划

1. 在 `src/EtgMultiplayerSteamBridge.cs` 的 `InstallSteamBridge()` 里按方案 §6.1 加**新后端分支**：定位并 `SteamSocketsNative.TryLoad` bridge（`SteamSocketsNative.ModuleFileName = "etgm_steamnet_bridge.dll"`，P0 要求放在 Mod 管理的插件依赖目录、校验真实模块路径/架构/build id，见方案 :284）→ `OpenContext(ownSteamId)` → `InitRelay(token, …)` 预热；失败按现有 availability 重试节奏，**删掉**新分支里的 `P2PSessionRequest_t`/`P2PSessionConnectFail_t` 回调与 `AllowP2PPacketRelay`；部分失败要对称清理（不能留 context/callback 再装一次）。
2. 用 `SteamConnectFlow` + `SteamSocketsTransport` 拆开 `OpenSteamTransport`/`BeginSteamClientSession`（§6.4：`StartSteamClientConnect` → 泵到当前代次 `Connected` → `CompleteSteamClientConnect` → `NoteTransportOpened` → 原 HELLO/Slot/Recovery 握手），并把 `BeginSteamHostSession` 的 `Listen()` 换成真实的 `CreatePollGroup` + `CreateListenSocketP2P(virtualPort=17)`（失败则整体回滚、不能既显示可加入又等隐式 listener）。
3. 在本步只走 `if (backend == Sockets)` 分支，`SelectedSteamBackendKind()` 保持 `LegacyP2P` 直到 P2.3–P2.5（事件代次隔离、收包复制与预算、双账号握手与恢复）落地；翻默认时必须同时改 `ActiveSteamTransportCapability` 与房间 metadata 的 `t=` 取值，两端严格同源。

## P2.2b Sockets 后端安装链（方案 §6.1）+ 显式后端开关 + 迁移期护栏 ✅

**范围**：方案 §6.1 五个步骤里，第 1–4 步（只读探测 → bridge context → relay/authentication 预热 →
传输工厂）与第 5 步（对称清理）在 Mod 侧落地；主机 listener（§6.2）、入站准入（§6.3）、客户端异步
连接（§6.4/§6.5）仍按后续步骤实施。**默认后端没有变**：不带开关时仍走迁移前的 `ISteamNetworking` 路径。

### 完成内容

1. **显式后端开关**（方案 §11.4）：`src/EtgMultiplayerMod.cs` 新增字段
   `private static SteamBackendKind requestedSteamBackend`（默认 `LegacyP2P`）与命令行
   `-etgm-steam-backend p2p|sockets`（`sns`/`legacy` 作别名；未知值只 `Log.LogWarning` 并保留原值）。
   `SelectedSteamBackendKind()` 改为返回它。迁移期两种后端同时在世，必须两端**显式**同选；
   房间 metadata 的 `t=` 仍由 `ActiveSteamTransportCapability` 单点取值（`sns1` / `p2p1`），
   日志里对不上就能立刻看出来。
2. **安装链**（`src/EtgMultiplayerSteamBridge.cs`）：Sockets 后端下 `InstallSteamBridge()` **不注册**
   `Callback<P2PSessionRequest_t>` / `Callback<P2PSessionConnectFail_t>`，也**不调**
   `SteamNetworking.AllowP2PPacketRelay`（§6.1），改为调用新增的 `InstallSteamSocketsBackend()`：
   - `SteamSocketsBridgeRoot()` / `SteamSocketsBridgePath()`：受信根 = `BepInEx/plugins/etgm_native`，
     只从 Mod 自己的插件依赖目录加载（§284），不做当前目录/PATH 搜索。
   - `SteamSocketsNative.TryLoad(path, root, …)`：stamp 存在性、文件长度与 sha256、PE 架构、加载后
     真实路径、23 个导出、ABI layout/buildId、DTO 布局逐项校验（既有实现，本步只是接上）。
   - `ProbeCapabilities(本机 SteamID, out probe)`：只读探测，失败即整体失败；成功把读数摘要缓存进
     `steamSocketsProbeSummary`。
   - `OpenContext(本机 SteamID, out info)`：建 bridge context（进程内唯一），`contextToken == 0` 视为失败。
   - `InitRelay(token, out relay, out auth)`：预热；availability 只上报，不当成功判据。
   - 任一步抛异常 ⇒ `catch` 里先 `UninstallSteamSocketsBackend()` 再 rethrow（第 5 步），
     不会留下 context/回调就再装一次。
3. **对称清理**：`UninstallSteamSocketsBackend()` 顺序 = 断开 `activeTransport` 对将要释放实例的引用 →
   `steamSocketsTransport.Dispose()` → `CloseContext(token)` → `steamSocketsNative.Dispose()`（FreeLibrary），
   并把 `steamSocketsFailure` / `steamSocketsDetail` / `steamSocketsProbeSummary` 复位；
   `UninstallSteamBridge()` 在释放 Legacy 传输之前调用它。
4. **传输工厂**（§6.1 第 4 步 + §5.3）：`src/EtgMultiplayerSteamTransport.cs` 的 `InstallSteamTransport()`
   改成分支 —— Sockets 后端只在 `SteamSocketsBackendReady`（模块已加载且 token≠0）时构造
   `new SteamSocketsTransport(native.Exports, token, clock)`，**不假装** Listening/Connected；
   未就绪时只记一条日志并返回，**不退回 Legacy**。新增 `SelectedSteamTransportInstance()` 作为
   "当前后端实例"的唯一映射，`UseSteamTransport()` 改用它（此前直接比较 `steamTransport` 字段）。
5. **迁移期护栏**：`SteamSocketsSessionFlowWired()`（当前恒 false）+ `SteamSocketsSessionFlowBlocked(where)`，
   在 `OpenSteamTransport` / `BeginSteamClientSession` / `BeginSteamHostSession` / `TickSteamReconnect`
   四个入口**明确拒绝**并写明原因（按入口去重，只打一次日志）。理由：Sockets 后端这一步
   `steamTransport`（Legacy 字段）为 null，而会话流程按 §6.2–6.5 单独接管；护栏保证这一窗口内是
   明确拒绝而不是空引用，也**不静默降级**（§4.2/§5.3）。下一次改动用真正的 Sockets 流程替换这四处判断。
6. **部署配方**：`build_and_run.ps1` 在拷贝插件之后把 `native/steamnet_bridge/build/x64/Release/` 的
   `etgm_steamnet_bridge.dll` 与 `.build.txt` stamp 拷进 `BepInEx/plugins/etgm_native`，打印
   `BRIDGE-DEPLOYED …`；bridge 没构建过时打印 `BRIDGE-NOT-BUILT (…)` 而不是让部署失败
   （默认后端 p2p 不需要 bridge）。

### 修改文件

| 文件 | 变化 | 字节 | sha256 |
| --- | --- | --- | --- |
| `src/EtgMultiplayerMod.cs` | 后端开关字段 + `ParseArgs` 分支 + `UseSteamTransport` 改用实例映射 + 帮助行 | 407165 | 5e990029358d26e735f193a0cc3ae5a6a7afbb7da3edae7fc9b5c0c15448323f |
| `src/EtgMultiplayerSteamTransport.cs` | `steamSocketsTransport` 字段 + 工厂分支 + `SelectedSteamTransportInstance()` | 25757 | a8afd2e5bb851ba02f5148b9a3edcbd9b7f1115ec9f233a6b97dd09c2ae8b02e |
| `src/EtgMultiplayerSteamBridge.cs` | `InstallSteamSocketsBackend` / `UninstallSteamSocketsBackend` / 路径助手 / 安装分支 / 日志 / 四处护栏 | 92632 | e1fee3191763206ab43222cbf636a8981bda7e61b02cb9a13bcbf765df3d714b |
| `build_and_run.ps1` | 部署 bridge DLL + stamp 到 `BepInEx/plugins/etgm_native` | 4208 | 00fd0a0979778d6b37ba58f4f5b8be3e138f2135d385a966f87523fca2aca594 |

### 验证结果

| 项 | 命令 / 场景 | 读数 |
| --- | --- | --- |
| 产品编译 | `build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`（仅既有 warning，无 error） |
| 部署 | `build_and_run.ps1 -DeployOnly` | `BRIDGE-DEPLOYED etgm_steamnet_bridge.dll` + `BUILD-OK DEPLOYED-NOT-STARTED` |
| 运行时（Sockets 后端） | `EtG.exe -windowed -etgm-listen 7777 -etgm-tag A -etgm-showui -etgm-autohost -etgm-steam-backend sockets -etgm-window 960x540 -etgm-pos 0,100`（pid 94600，日志 `BepInEx/plugins/etgm_logs/etgm_pid94600.log`） | `06:11:46.681 Steam sockets backend installed: bridge=G:\…\BepInEx\plugins\etgm_native\etgm_steamnet_bridge.dll build=2026092704 sdk=SteamworksSDK165:013/004 context=1 sockets=SteamNetworkingSockets013 utils=SteamNetworkingUtils004 callback=3 queue=256 relay=2 auth=3 probe[stage=0 sockets=SteamNetworkingSockets013 utils=SteamNetworkingUtils004 identity=1 relay=0 auth=1]`；`06:11:46.940 Steam lobby bridge installed: … backend=steam-sockets capability=sns1 callbacks=lobby-created/lobby-enter/join-requested/chat-update+sockets-context`；本实例 UDP 侧照旧 `UDP_READY requested=7777 bound=7777`、`LINK tag=A link=Listening`；全程无异常行 |
| 运行时（默认后端回归） | `build_and_run.ps1`（裸跑：两实例，host pid 96988 / client pid 105796） | 两端均 `Steam lobby bridge installed: … backend=steam-p2p capability=p2p1 callbacks=…/p2p-request/p2p-fail`；client `LINK tag=B link=Connected peers=1 peer=127.0.0.1:7777 slot=0`（`06:15:07` 起连续 ≥100s） |
| 卡顿读数（R3） | 同上两轮日志的 `FRAME-STATS` | Sockets 轮 `avgMs=16.68 p95Ms=18.06 maxMs=39.42`；默认轮 host `avgMs=16.68 p95Ms=18.5~18.57 maxMs=44.75~55.29`、client `avgMs=16.68 p95Ms=18.24~18.25 maxMs=49.11`（各自首个窗口含启动尖峰 1493.65ms / 1751.45ms，与迁移前同形） |
| 候选 | `build/make_candidate.ps1 -Note "P2.2b sockets backend install + context + relay warm-up wiring"` | `CANDIDATE r8-020e3063cb25-p79-b87ae5 inputs=419` |
| R12 契约门 | `tests/test_r12_contracts.ps1 -CandidateManifest build/candidates/r8-020e3063cb25-p79-b87ae5.json` | `R12_RESUME_GUARD control_missed=0 reasons=0`、`R12_RESULT infra=PASS … failures=0` |
| R13 契约门 | `tests/test_r13_contracts.ps1 -CandidateManifest …` | `R13_STEAM_GUARD`/`R13_TRANSPORT_GUARD` 均 `control_missed=0 reasons=0`、`infra=PASS failures=0` |
| R1 契约门 | `tests/test_r1_contracts.ps1 -CandidateManifest …` | `TOTAL PASS 222/222` |
| opcode 门 | `tests/test_opcode_reachability.ps1` | exit 0（`unreachable=0`、`POLICY reasons=0`） |
| 夹具编译门 | `tests/run_four_player.ps1 -CompileOnly -CandidateProfile build/candidates/r8-020e3063cb25-p79-b87ae5.json` | `R1_FIXTURE_COMPILE_OK; INPUTS_VALIDATED; GAME_NOT_LAUNCHED; selected=0`、`R1_RESULT infra=COMPILE_OK product=NOT_RUN protected=True` |
| sockets 套件 | `tests/test_steam_sockets.ps1 -Mode Fixture / Adapter / Native` | 14/14、17/17、10/10，均 `STEAM_SOCKETS_EXIT 0` |

### 遇到的问题

1. `src/EtgMultiplayerSteamBridge.cs(186,42): error CS0103: 当前上下文中不存在名称"Marshal"`：我多写了一次
   `probe.structSize = (uint)Marshal.SizeOf(typeof(EgmNetProbeResult))`，而托管包装 `ProbeCapabilities`
   自己已经填了 `structSize`（`src/EtgMultiplayerSteamSocketsNative.cs:1384`）。删掉重复赋值即可，
   不必为此引入 `System.Runtime.InteropServices`。**教训**：包装层与调用方的"谁填 structSize"必须有
   一条约定，重复填只会在编译期暴露成无关的名字错误。
2. 临时冒烟启动器第一次把多个 token 直接拼给 `Start-Process -ArgumentList`，PowerShell 报
   `找不到接受实际参数"-etgm-listen"的位置形式参数` —— `-ArgumentList` 必须给数组或**单个字符串**。
   最终用单个字符串（与 `build_and_run.ps1` 同法）。
3. 冒烟实例里**没有**观察到护栏日志：`-etgm-autohost` 走的是 **UDP** 会话（`UDP_READY requested=7777 bound=7777`、
   `link=Listening`），而 `BeginSteamHostSession()` 只由 Steam 房间相关入口触发
   （`ConsumeSteamMenuAction()` 的 `host-session`、`StartSteamHostFromRoom()`）。因此本步的护栏只有
   代码路径保证，真正的运行时触发留在 §6.2/§6.4 接线之后的冒烟里。
4. `relay=2 (Waiting) auth=3 (Attempting)` 是**可用性枚举**读数，不是"已就绪"；同一轮里探测（预热之前）
   读到的是 `relay=0 (Unknown) auth=1 (NeverTried)`。两个读数并存才是完整证据，单看后面的 2/3 会高估。

### 下一步计划

1. **§6.2 主机 listener**：`BeginSteamHostSession()` 里 `CreatePollGroup()` + `CreateListenSocketP2P(virtualPort=17, options)`
   （listener generation 用 `< -1` 的负数标记，与连接 token 编码空间区分），失败对称清理；
   连接统一用 `ConfigureConnectionLanes(4, {0,0,0,0}, {4,8,4,1})` + `SetConnectionPollGroup`，两端各自
   配置自己的发送 lanes。
2. **§6.3 入站 Connecting 八步**：归属/成员校验/回落名单/同时 ≤3 条/同一 SteamID 去重/写 `ConnectionUserData`
   token/lanes/poll group/显式 `AcceptConnection` 或显式 `CloseConnection`。
3. **§6.4/§6.5 客户端异步化**：把 `OpenSteamTransport()` / `BeginSteamClientSession()` 拆成
   `StartSteamClientConnect()` + `OnSteamPeerConnected()`，保持 `ReconnectCurrentClient()` /
   `SetManualPeer`（含 `admissionAttemptId`）/`NoteTransportOpened` 的既有语义；**§6.6** 把连接事件泵
   放到 `PumpReceive` 的 `TransportReady` 之前。
4. 然后依序：§7 事件代次与旧事件防护（P2.3）、收包复制/预算（P2.4）、双账号握手与恢复（P2.5），
   随后删除本步的四处护栏。

**诚实边界**：本步验证的是「Sockets 后端能装上（受信根 + stamp + 架构 + 导出 + DTO 校验全过）、
context 能开、预热能读数、装不上/未就绪时**不静默回退**」；**没有**验证任何真实连接
（主/副号都还没走 Steam 房间流程），护栏也**没有**在运行时被触发过。迁移期默认后端仍是 `p2p`，
Sockets 路径是显式开关下的可选路径。

## P2.2c Sockets 会话流程接线（方案 §6.2–§6.6/§7.1）+ 迁移期护栏移除 ✅

本步把 P2.2b 留下的**迁移期护栏**（Sockets 后端下拒绝进入会话流程）整块删除，换成方案 §6.2–§6.6、§7.1
要求的真实 Sockets 流程：主机建 listener、入站 Connecting 八步校验、客户端异步 `BeginConnect` +
`Connected` 完成后绑定、重连走新 attempt/新 token。迁移期**默认后端仍是 `p2p`**（`-etgm-steam-backend sockets`
显式选择），Legacy 路径逐字保留，唯一改动是把它从「只有 Legacy 认识的 API」换成两个后端都认的中立助手。

### 完成内容

1. **adapter 补齐去重查询**（§6.3 第 5 条）：`src/EtgMultiplayerSteamSocketsTransport.cs` 新增
   `internal bool HasLivePeerForSteamId(ulong steamId, out PeerHandle existing)`——`steamId == 0` 恒 false；
   遍历 `byNative`，跳过 `Released` 与既非 `Connected` 也非 `Connecting` 的记录；**`Connecting` 也算占用**
   （只认 `Connected` 会让第二个请求在第一个尚未连上时挤进来）。
2. **身份调用中立化**：`src/EtgMultiplayerSteamTransport.cs` 新增
   `private string SteamIdOfPeer(PeerHandle handle)`（非 Steam / 无效句柄 ⇒ `""`；Sockets ⇒ `TryGetSteamId`
   转文本；Legacy ⇒ `steamTransport.SteamIdOf`）与 `private void ForgetSteamPeerRecord(string steamId)`
   （Sockets ⇒ `HasLivePeerForSteamId` + `Close(peer, LocalClose)`；Legacy ⇒ `steamTransport.ForgetPeer`）。
   `steamSocketsTransport` 字段类型由 `ISteamPeerTransport` 收紧为 `SteamSocketsTransport`（该 internal 方法
   不在接口上；字段唯一赋值处就是 `new SteamSocketsTransport(...)`）。
3. **六个文件的 Legacy-only 调用点改中立**（`steamTransport != null` 条件一并去掉，助手自带空值语义）：
   `src/EtgMultiplayerFoyerLobby.cs`（`SteamIdOfPeer(handle)` 取 SteamID；`IsExpectedSteamMember(SteamIdOfPeer(peer.handle))`）、
   `src/EtgMultiplayerIdentity.cs`（`lobbyRemovedSteamIds.Contains(SteamIdOfPeer(endpoint))`）、
   `src/EtgMultiplayerLobbyRemoval.cs`（`pending.steamId = … ? SteamIdOfPeer(handle) : ""`、
   `ForgetSteamPeerRecord(pending.steamId)`）、`src/EtgMultiplayerSession.cs`
   （`!SteamPacketAuthorized(SteamIdOfPeer(from), data)`）、`src/EtgMultiplayerSteamDirectory.cs`
   （`string sender = SteamIdOfPeer(handle);`、`ForgetSteamPeerRecord(sender)`）、
   `src/EtgMultiplayerMod.cs`（`SteamIdOfPeer(handle)` / `SteamIdOfPeer(from)`）。
4. **事件泵位置**（§6.6）：`src/EtgMultiplayerMod.cs` 的 `Update` 里在 `TickGodMode(dt);` 与
   `workGovernor.Enter(FrameWorkGovernor.PhaseReceive, …)`/`PumpReceive()` **之前**插入 `TickSteamSocketsFlow();`
   ——`TransportReady` 绝不能当作「要不要处理 Connected 回调」的前置条件（注释已写死这条理由）。
5. **bridge 会话流程**（`src/EtgMultiplayerSteamBridge.cs`）：删除 `steamSocketsFlowBlockedLogged`、
   `SteamSocketsSessionFlowWired()`、`SteamSocketsSessionFlowBlocked(string)`、`GuardSteamReconnectFlow()`
   与四处调用点；新增常量 `SteamSocketsVirtualPort = 17`、`SteamSocketsConnectTimeoutSeconds = 20.0`、
   `SteamSocketsPendingInboundLimit = 3`，字段 `steamSocketsOperation/Attempt/AttemptRecovering/AttemptPeer/
   AttemptHasPeer/AttemptDeadline/EventsSeen/IncomingRefused/AttemptsStarted`，方法：
   - `BeginSteamHostListener(out error)`（§6.2）：Sockets ⇒ 已有 listener 早退，否则 `BeginListen(17, op)`；
     Legacy ⇒ 仍是 `steamTransport.Listen()`；
   - `StartSteamClientConnect(ulong host, bool recovering)`（§6.4）：已有未完成 attempt 即拒；`BeginConnect`
     成功只记 attempt（新 token/新 `PeerHandle`），**不报 Connected、不写 `NoteTransportOpened`、不发 HELLO**；
   - `FailSteamConnectAttempt(bool recovering, string reason)`：恢复中 ⇒ `BeginReconnect`（耗尽 ⇒
     `LeaveSteamLobby("reconnect-exhausted")`）；否则 `NoteTransportOpened(false, reason)` + `transport-failed:`;
   - `TickSteamSocketsFlow()` = `PumpEvents()` + 有界 `TryDequeueEvent` 循环 + `TickSteamConnectTimeout()`；
   - `HandleSteamSocketsEvent(SteamPeerEvent)`：只处理与当前 attempt 句柄匹配的事件为「本方」事件；Connected ⇒
     本方走 `CompleteSteamClientBinding`，非本方走 `NoteSteamInboundConnected`；IncomingConnection ⇒ `AdmitSteamIncoming`；
     其余本方事件 ⇒ `FailSteamConnectAttempt`，非本方只记一行日志；
   - `AdmitSteamIncoming(SteamPeerEvent)`（§6.3 八步）：`RemoteSteamId == 0` / 非主机侧 / 自己 / 非
     `IsSteamControlPeer` / `HasLivePeerForSteamId` 已占用 / `IncomingPending > 3` / `TryAcceptIncoming` 失败 ⇒
     一律走 `RefuseSteamIncoming(peer, reason, DisconnectReason.…)` **显式关闭**；成功只记账（等 Connected）；
   - `CompleteSteamClientBinding(SteamPeerEvent)`（§6.5）：身份与 `IsPeerConnected` 校验失败 ⇒ 关闭 + 失败；
     非 `IsExpectedSteamMember` ⇒ 关闭 + `unexpected-peer:`；恢复中 ⇒ `NoteReconnectEstablished()`；否则
     `ReconnectCurrentClient` 优先，随后按原顺序 `PrepareClientRecovery / ClearPeerState / ClearEnemies /
     SetManualPeer / link=Connecting / NoteTransportOpened(true, "sockets-connected")`；
   - `CloseSteamTransportSessions()`、`SteamSocketsDiagnostics()`（`sock=` 段）、`SteamTransportLimitText()`、
     `SteamIdText(ulong)`。
6. **三处入口改造**：`OpenSteamTransport()` 顶部按后端分流（Sockets ⇒ `StartSteamClientConnect(host, false)`，
   失败 `NoteTransportOpened(false, …)`；成功只 `transport-connecting`）；`BeginSteamHostSession()` 改用
   `BeginSteamHostListener`，失败即 `host-listen-failed` 且**不置 `hosting`**；`TickSteamReconnect()` 的 Sockets
   分支用 `StartSteamClientConnect(reconnectHost, true)`（attempt 未超时则本帧不再发起）；`LeaveSteamLobby()`
   统一走 `CloseSteamTransportSessions()`（`CloseAll` 不在 `ITransport` 上，按后端各自调）。
7. **离线用例**：`tests/steam-sockets/AdapterTests.cs` 新增 **A18**（去重查询：零身份恒 false、Connecting 即算占用、
   Connected 仍算、`Close` 后立刻释放、入站未接受即算占用、接受并连上后仍算、不同 SteamID 不误报）。

### 修改文件

| 文件 | 行数 | 编码 | sha256（前 16） |
| --- | --- | --- | --- |
| `src/EtgMultiplayerSteamBridge.cs` | 2121 | BOM | e6b3219db082f5e1 |
| `src/EtgMultiplayerMod.cs` | 6721 | BOM | fe289aab24e55fba |
| `src/EtgMultiplayerSteamSocketsTransport.cs` | 934 | BOM | 9be2ca078302dba8 |
| `src/EtgMultiplayerSteamTransport.cs` | 532 | 无 BOM | 1c9b9dadc3431ffd |
| `src/EtgMultiplayerSteamDirectory.cs` | 488 | 无 BOM | b52dbd4d95aa6752 |
| `src/EtgMultiplayerFoyerLobby.cs` | 1504 | BOM | 013583dd63a66619 |
| `src/EtgMultiplayerIdentity.cs` | 536 | 无 BOM | 7f763592d7e18aae |
| `src/EtgMultiplayerLobbyRemoval.cs` | 157 | 无 BOM | d54bcf07705f684e |
| `src/EtgMultiplayerSession.cs` | 1046 | BOM | cea28a89bc546761 |
| `tests/steam-sockets/AdapterTests.cs` | 943 | 无 BOM | 570607271df3a42f |

### 验证结果

| 项目 | 命令 | 读数 |
| --- | --- | --- |
| 构建 | `build_and_run.ps1 -BuildOnly` / `-DeployOnly` | `BUILD-OK NOT-DEPLOYED` / `BUILD-OK DEPLOYED-NOT-STARTED`，无 `error CS`（仅既有 warning） |
| 离线适配器套件 | `tests/test_steam_sockets.ps1 -Mode Adapter -CandidateSources @(6 个产品源)` | `SUMMARY scope=product-sockets-adapter pass=18 fail=0 blocked=0 productVerified=false`、`STEAM_SOCKETS_EXIT 0`，run=`build/next-round/steam-sockets-20260928-063042-324-91ec5d33` |
| 离线夹具自检 | `… -Mode Fixture` | `pass=14 fail=0`，run=`…steam-sockets-20260928-063051-163-1c828950` |
| 真 bridge 装载 | `… -Mode Native -BridgePath …etgm_steamnet_bridge.dll` | `pass=10 fail=0`，run=`…steam-sockets-20260928-063051-805-98e93201` |
| Sockets 后端单实例冒烟 | `EtG.exe -etgm-listen 7777 -etgm-tag A -etgm-autohost -etgm-steam-backend sockets …`（pid 96284） | `Steam sockets backend installed: … build=2026092704 … context=1 callback=3 queue=256`、`backend=steam-sockets capability=sns1`、`UDP_READY`、`link=Listening`；`FRAME-STATS frames=2579 avgMs=18.04 p95Ms=18.03`；无异常行 |
| 默认后端两实例回归 | 裸 `build_and_run.ps1`（host pid 102556 / client pid 93328） | 两端 `backend=steam-p2p capability=p2p1`（默认未变）；client `Connecting → Connected peers=1 slot=0`、host `Connected peers=1 slot=1`，rtt 18–45ms；`FRAME-STATS p95Ms=33.61/33.97`（host）、`33.64/34.09`（client） |
| 随机时刻双画面核对 | `tests/capture_four_windows.ps1 -Count 2 -MinSeconds 15 -MaxSeconds 45 -Prefix p22c-udp -OutputDirectory build/visual/p22c-udp-regression` | 第 2 轮抓到两窗口（06:33:03）：A=主机 `槽位 0 人数: 2/4`、slot1 显示 `127.0.0.1:7778 大厅`；B=客户端 `槽位 1`、slot0 显示 `经主机 大厅`；两画面背景同为标题画面、HUD 一致，双向槽位映射正确 |
| 候选 | `build/make_candidate.ps1 -Note "P2.2c …"` | `CANDIDATE r8-fc65641708ce-p79-201647 inputs=419` |
| R12 契约 | `tests/test_r12_contracts.ps1 -CandidateManifest …` | `R12_RESUME_GUARD control_missed=0 reasons=0`、`R12_RESULT infra=PASS protocol=79 recovery=6 failures=0` |
| R13 契约 | `tests/test_r13_contracts.ps1 -CandidateManifest …` | `R13_STEAM_GUARD`/`R13_TRANSPORT_GUARD` 均 `control_missed=0 reasons=0`、`infra=PASS failures=0` |
| R1 契约 | `tests/test_r1_contracts.ps1` | `TOTAL PASS 222/222` |
| UI 契约 | `tests/test_ui_contracts.ps1` | `UI_RESULT infra=PASS failures=0` |
| opcode 可达性 | `tests/test_opcode_reachability.ps1`（含 `-SelfTest`） | `declared=150 values=130 reachable=130 unreachable=0`、`_POLICY rows=68 reasons=0`；自检 `caught=True surgical=True`、`_POLICY_MUTATION baseline_reasons=0 mutated_reasons=3 caught=True` |
| 夹具编译门 | `tests/run_four_player.ps1 -CompileOnly -CandidateProfile …` | `R1_FIXTURE_COMPILE_OK; INPUTS_VALIDATED; GAME_NOT_LAUNCHED`、`infra=COMPILE_OK product=NOT_RUN protected=True` |

### 遇到的问题

1. **中立化改造的等价性风险**：`SteamIdOfPeer`/`ForgetSteamPeerRecord` 现在被 6 个产品文件调用，Legacy 分支
   必须逐字等价。做法：助手内部先判 `activeTransportKind == TransportKind.Steam` 与 `handle.IsValid`，
   再按后端分派；Legacy 分支在 `steamTransport == null` 时返回 `""`（原来调用点的 `steamTransport != null`
   条件因此可以安全去掉）。由默认后端两实例回归覆盖（`backend=steam-p2p`、双向 Connected）。
2. **`HasLivePeerForSteamId` 不在 `ISteamPeerTransport` 上**：它是 `SteamSocketsTransport` 的 internal 成员，
   而 `steamSocketsTransport` 字段原本声明为接口类型 ⇒ 收窄为具体类型（唯一赋值处就是 `new SteamSocketsTransport(...)`，
   无其他实现被赋进来）。刻意**不**把它加进接口：Legacy 侧没有等价物（它用 `HandleFor` 的静态映射），
   加进接口会逼着 Legacy 造一个假实现。
3. **单实例 Sockets 冒烟看不到 `sock=` 诊断**：`SteamDiagnosticsLine()` 只在
   `src/EtgMultiplayerSteamBridge.cs:1499` 被调用（面板文案），**不进日志**。所以本步的运行时证据是
   「流程 tick 每帧执行且不抛异常 + 帧统计正常 + 安装行」，`sock=` 的具体数值只能在 UI 面板上看。
   不把「面板上应该有」写成「已验证」。
4. **p95 对比不可直接下结论**：本轮两实例回合 p95 = 33.6–34.1ms，高于 P2.2b 的 ≈18ms；但本轮**同时**在跑
   整屏抓屏（3840×2160 `CopyFromScreen`）与第三个进程 ⇒ 不能当性能回归。按 R3 阈值（p95>50ms 告警、
   >120ms 失败）本轮**未触发**。要看性能结论必须跑一个不带抓屏的干净回合。
5. **Sockets 的 listener/connect 仍无运行时触发点**：`-etgm-autohost` 走的是 UDP 会话，
   `BeginSteamHostSession()` 只由 Steam 房间相关入口触发（`ConsumeSteamMenuAction` 的 `host-session`、
   `StartSteamHostFromRoom`）⇒ 本步的新代码路径在运行时只被「每帧 tick + 无事件」覆盖，
   真实建连仍待房间流程/双账号（P2.5）。

### 下一步计划

1. **P2.3（§7）事件代次与旧事件防护**：把 operation/attempt 代次过滤补齐到事件处理与延迟回调路径
   （`HandleSteamSocketsEvent` 目前只按当前 attempt 句柄匹配），并把「旧事件被丢弃」计数化（计数器优先，
   不用日志行判定）。
2. **P2.4（§6.6 后半 + 收包预算）**：`Receive` 的复制/预算与 `MaxDatagramsPerFrame` 的交互，
   确认 Sockets 路径下 `receiveRejected`/`receiveFatal` 的语义与 UDP 侧一致。
3. **P2.5 双账号握手与恢复**：真实 `ConnectP2P`/Accept/HELLO/Recovery 双端验证（当前副号只能到传输层）。
4. `ProbeSelfP2P` 按 §13.1 迁到 `CreateSocketPair`（复制/flags/Release/poll group/关闭），让
   `-etgm-probe` 成为**不需要第二账号**的 Sockets 运行时证据入口。

**诚实边界**：本步验证的是「Sockets 后端下会话流程的**代码路径**按 §6.2–§6.6/§7.1 接线：
listener 建立、入站八步准入、异步建连与 `Connected` 后绑定、重连沿用退避与 attempt 代次；
Legacy 路径逐字保留且默认后端未变」。**没有**验证任何真实远端连接：单实例冒烟里 `sockLive` 恒为
`listener=1/conn=0`，两实例回归跑的是 `p2p` 后端；Sockets 的 listener/connect/accept 只有离线
假件（A01–A18）与真 bridge 装载（N01–N10）覆盖。`bUseNetworkLoopback`/relay/真实路由
（方案 §14.4 的第 4–6 关）仍未触达。

## P2.3 事件代次与旧事件隔离（方案 §7.2/§7.4 + §6.2 标记空间）✅

本步把"回调说的"和"当前对象真实状态"彻底分开：**回调只当线索，动作一律按当前查询**。同时把 listener
标记与连接 token 分成两个永不回绕的空间，并把插件的"这条事件属不属于当前尝试"从"句柄相同"升级成"代次也相同"。

### 完成内容

1. **adapter：回调快照不再当结论**（`src/EtgMultiplayerSteamSocketsTransport.cs`）
   - `HandleEvent` 重写：未知句柄（= 入站连接的第一条通知）先 `QueryConnectionInfo(handle)` 再决定，
     要求**当前对象**存在、仍在 Connecting/FindingReady（`IsConnectingState`）、`listenSocket == listener`，
     且 `connectionUserData` 非零时必须等于本 listener 的标记（accept 出来的连接带着它，计划 §5.4）。
     任一不符 ⇒ `EventsContradicted++` 且**整条忽略**（不建记录、不关别人的连接）。
   - 快照里的 `remoteSteamId` 与当前对象不一致时**以当前对象为准**并记 `EventsSnapshotDiverged++`
     （两者同源只差时间）；没有 user data 可核对时记 `EventsWithoutUserData++`。
   - 已知记录出现身份矛盾 ⇒ `ReconcileKnownRecord`：查询支持记录才继续，且**结束原因/调试文本都取查询的**；
     查询也不支持 ⇒ `EventsContradicted++` 整条忽略，绝不按历史状态把别的连接的 Connected/终态记上去。
   - 事件比较用 `effectiveSteamId`（认领后的身份来自查询，不再拿过期快照触发第二次判定）。
   - 终态仍"一入队就摘记录"（句柄复用不串号），`EventsStale` 语义不变。
2. **标记空间分离**（计划 §6.2）：`NextListenerTag()` 产生 -2、-3、… （-1 是 SDK 的"没有 listener"默认值，
   绝不使用）；连接 token 仍是正数递增；两者各自到 `MaxTag = long.MaxValue - 1` 时**明确失败**（返回错误，
   不回绕）。新增 `QueryConnectionInfo` / `ReconcileKnownRecord` / `CopyEndDebug` 三个私有助手。
3. **夹具**（`tests/steam-sockets/FakeBridgeExports.cs`）：实现 `EgmNet_GetConnectionInfo`（真实语义：
   句柄不在运行时里报 `exists = 0` 而不是失败；报 state/listenSocket/connectionUserData/remoteSteamId/
   endReason/endDebug）；`ListenerTag` 改 `long`（负数标记必须原样往返，`uint` 会把 -2 截成 4294967294）；
   新增脚本钩子 `SetStateSilently`（只改当前对象、不排队事件）、`OfferIncomingWithUserData`、
   `OfferIncomingStale`（对象是 A、回调快照写 B）。
4. **用例**（`tests/steam-sockets/AdapterTests.cs`）：新增 **A19**（入站首条通知从当前对象认领，事件里
   的旧身份不作数）、**A20**（句柄已消失 / user data 属于别的 listener ⇒ 绝不建记录；真连接照旧能认领）、
   **A21**（记录已存在时按当前查询裁决：查询支持 ⇒ 用查询的状态与结束原因；查询不支持 ⇒ 整条忽略）；
   A06 第三段从"光排队一条回调"改成"运行时里真实存在的入站连接"（认领规则变了，夹具必须跟着变真）。
5. **插件**（`src/EtgMultiplayerSteamBridge.cs`）
   - 代次闸门：`HandleSteamSocketsEvent` 里 `mine` 现在要求 `OperationGeneration == steamSocketsOperation`
     且 `AttemptGeneration == steamSocketsAttempt`；带尝试代次却不匹配的事件只记 `steamSocketsStaleEvents++`，
     绝不当成"我的"。入站事件（`AttemptGeneration == 0`）不受影响。
   - 计划 §7.4 第 1 步：`CloseSteamTransportSessions()` 先 `steamSocketsOperation++` 让在途代次作废，
     再清 attempt 簿记并释放两端连接。
   - `StartSteamClientConnect` 在 `SteamLobbyPhase.Leaving` 期间拒绝新尝试（离场后不由这里抢先重连）。
   - 诊断行补 `:sockStale= :sockOp= :sockRecon= :sockContra= :sockSnapDiverge= :sockNoUd=`。

### 修改文件

| 文件 | 字节 | 行数 | sha256（前 16） |
| --- | --- | --- | --- |
| `src/EtgMultiplayerSteamSocketsTransport.cs` | 51948 | 1071 | c2dd10af95de8566 |
| `src/EtgMultiplayerSteamBridge.cs` | 114502 | 2146 | 17a5005bc7602aad |
| `tests/steam-sockets/FakeBridgeExports.cs` | 41126 | 840 | 2c8096079d0f5772 |
| `tests/steam-sockets/AdapterTests.cs` | 67685 | 1069 | 82a621343282b5d3 |
| `build/candidates/r8-4c865259de7c-p79-167d7f.json` | 98409 | 1687 | 7b5d8b7464682e7b |

### 验证结果

| 项目 | 命令 | 读数 |
| --- | --- | --- |
| 离线适配器套件 | `tests/test_steam_sockets.ps1 -Mode Adapter -CandidateSources @(6 个产品源)` | `pass=21 fail=0 blocked=0 productVerified=false`、`STEAM_SOCKETS_EXIT 0`，run=`build/next-round/steam-sockets-20260928-064430-287-93ec73f0`（A01–A21） |
| 离线夹具自检 | `… -Mode Fixture` | `pass=14 fail=0`，run=`…steam-sockets-20260928-064527-700-a5bbcc8c` |
| 真 bridge 装载 | `… -Mode Native -BridgePath …etgm_steamnet_bridge.dll -CandidateSources @(6 个产品源)` | `pass=10 fail=0`，run=`…steam-sockets-20260928-064542-797-1654f05f` |
| 构建 / 部署 | `build_and_run.ps1 -BuildOnly` / `-DeployOnly` | `BUILD-OK NOT-DEPLOYED`（0 个 `error CS`）/ `BRIDGE-DEPLOYED` + `BUILD-OK DEPLOYED-NOT-STARTED` |
| 部署一致性 | 逐文件 sha256 对比 `build/` 与 `BepInEx/plugins/`、`native/.../Release/` 与 `BepInEx/plugins/etgm_native/` | 三对全 `SAME`：`EtgMultiplayerMod.dll` 2982400B、`etgm_steamnet_bridge.dll` 256512B、`.build.txt` 240B |
| Sockets 后端单实例冒烟 | `EtG.exe … -etgm-autohost -etgm-steam-backend sockets`（pid 88772） | `Steam sockets backend installed: … build=2026092704 …`、`Steam lobby bridge installed: … backend=steam-sockets capability=sns1`；101 行日志，0 条异常；事件泵每帧运行（无事件时为空泵） |
| 默认后端两实例回归 | 裸 `build_and_run.ps1`（host pid 83312 / guest pid 98644） | 两端 `LINK … link=Connected peers=1`（host slot=1 peer=127.0.0.1:7778、guest slot=0 peer=127.0.0.1:7777）；0 条异常；`FRAME-STATS` host `avgMs=17.67→16.77 p95Ms=32.20→18.68→18.65 maxMs=49.63`、guest `avgMs=17.59→16.74 p95Ms=31.91→18.33 maxMs=46.50`（首窗含启动尖峰 50.66/65.78，p95 全部 < 50ms 告警线） |
| 随机时刻双画面核对（R1/R3） | `tests/capture_four_windows.ps1 -Count 3 -MinSeconds 12 -MaxSeconds 45 -Prefix p23-udp -OutputDirectory build/visual/p23-udp-regression` | 3 轮 × 2 窗口：第 1 轮 06:49:47（`…-A-pid83312.png`、`…-B-pid98644.png`）与第 3 轮 06:50:49 逐张判读——两画面标题画面同步、面板一致（host `[A] 主机 槽位 0 人数 2/4`、guest `[B] 客户端 槽位 1`）、槽位映射互为镜像（host 见 `slot1 127.0.0.1:7778`、guest 见 `slot0 经主机`）、无遮挡 |
| 候选 | `build/make_candidate.ps1 -Note "P2.3 …"` | `CANDIDATE r8-4c865259de7c-p79-167d7f inputs=419` |
| R12 契约 | `tests/test_r12_contracts.ps1 -CandidateManifest …` | `R12_RESUME_GUARD control_missed=0 reasons=0`、`R12_RESULT infra=PASS failures=0` |
| R13 契约 | `tests/test_r13_contracts.ps1 -CandidateManifest …` | `R13_STEAM_GUARD`/`R13_TRANSPORT_GUARD` 均 `control_missed=0 reasons=0`、`infra=PASS failures=0` |
| R1 契约 | `tests/test_r1_contracts.ps1` | `TOTAL PASS 222/222` |
| UI 契约 | `tests/test_ui_contracts.ps1` | `UI_RESULT infra=PASS failures=0` |
| opcode 可达性（含自检） | `tests/test_opcode_reachability.ps1 [-SelfTest]` | `declared=150 reachable=130 unreachable=0`、`_POLICY rows=68 reasons=0`；自检 `caught=True surgical=True`、`_POLICY_MUTATION baseline_reasons=0 mutated_reasons=3 caught=True` |
| 夹具编译门 | `tests/run_four_player.ps1 -CompileOnly -CandidateProfile …` | `R1_FIXTURE_COMPILE_OK; INPUTS_VALIDATED; GAME_NOT_LAUNCHED`、`infra=COMPILE_OK product=NOT_RUN protected=True` |

### 遇到的问题

1. **认领规则第一版过严，把真入站连接也拒了**：A19 首跑报 `the inbound request was not reported`。原因是我把
   "回调快照里的身份 ≠ 当前对象身份"也判成矛盾。修法：认领路径**以当前对象为准**，只记
   `EventsSnapshotDiverged++`；矛盾判定留给"句柄已消失 / 状态不符 / listener 不符 / user data 不符"。
   依据是计划 §7.2 的原话"以当前对象校验结果处理"——快照与当前对象同源，只差时间，不是两个独立证据。
2. **同一条回调被算成两次对账**：A19 二跑报 `EventsReconciled expected=1 actual=2`。认领把记录身份写成
   查询结果后，后面那段身份矛盾检查又拿**快照**里的旧身份比了一次。修法：比较改用 `effectiveSteamId`。
3. **编译 CS1061 ×4**：诊断行把对账计数当成 `SteamTransportStats` 的字段用，但那是 UDP/Steam 共用结构、
   不放只有新后端才有的读数。修法：那四个读数直接从 adapter 实例读（`steamSocketsTransport.EventsReconciled` 等），
   并把这个理由写进注释。
4. **补丁脚本的只读断言找错文件**：第一次执行在 bridge 文件里找 adapter 的 `Close`，断言失败导致整个脚本
   以非零码退出（写入在断言之后，文件未被改动）。教训：只读断言必须针对正确的文件与正确签名
   （adapter 的 `Close` 在 `src/EtgMultiplayerSteamSocketsTransport.cs:477`，`CloseAll` 在 `:417`）。
5. **没有命令行入口能触发 Steam 房间流程**：`ReadSteamCommandLine()` 只解析 `+connect_lobby`
   （`SteamCommandLine.FindConnectLobby`），主机会话只由面板的 `host-session` 动作触发
   （`ConsumeSteamMenuAction` / `StartSteamHostFromRoom`）。所以本步的运行时验证只能到"Sockets 后端装上 +
   事件泵每帧跑 + 默认后端两实例回归"，Sockets 的 listener/connect/accept 在**运行时没有被触发过**。
6. **夹具又变真了一处**：A06 第三段原来靠"排队一条回调"就让 adapter 认领，新规则下必须真的在运行时里
   造出连接（`fake.OfferIncoming`）。这类"夹具比产品宽松"的地方以后每改一次认领规则都要复查。

### 下一步计划

1. **P2.4 收包复制与释放**（§6.6 后半 + §8.2/§8.3）：`Receive` 的复制/预算与 `MaxDatagramsPerFrame`、
   `receiveRejected`/`receiveFatal` 的语义对齐，并把批次预算接到 adapter。
2. **P2.5 双账号握手与恢复**（§6.4/§6.5/§7.1/§7.3）：真实双端 `ConnectP2P`/Accept/HELLO/Recovery；
   同时把 §7.3 的断开范围处理接上——主机侧某 client `ClosedByPeer` 现在只记一行日志，还没有
   "清该连接 + 通知 peer-removal/recovery"，客户端到 host 断开也还没有进入 Suspended/backoff。
3. 让 `ProbeSelfP2P` 迁到 Sockets（§13.1），给 Sockets 路径一个**不需要第二账号**的运行时证据入口。

**诚实边界**：A19–A21 跑的是 DTO 级假 bridge（无 Steam、无网络、无真实句柄复用），真 bridge 证据止于
`-Mode Native` 的装载/探针；两个实例跑的是 `p2p` 后端 ⇒ **Sockets 的会话流程（listener/connect/accept）
在运行时没有被触发过**。负数 listener 标记到"入站连接 user data"的往返只在假件与真 bridge 的
`int64 ConnectionUserData` 语义上验证，真实 Steam 运行时下的现场证据仍待双账号。§7.3 的断开范围处理、
§6.6 的收包预算都还没接，本轮不构成"迁移可用"。

---

## R01 事件泵 ABI：单槽合法调用 + 失败上报与安装闩锁（审查 R01 / 细则 §1.1）✅

### 完成内容

1. **缺陷（审查 W01 见证）**：`PumpEvents` 把 `ref eventBuffer[0]`（槽位 `structSize` 从未赋值，恒 0）连同
   `maxEvents = 32` 传给 `EgmNet_DrainEvents`。真 bridge 在 `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp:2065-2105`
   逐槽检查 `outEvents[i].structSize < sizeof(EgmNetEvent)` 就直接返回 `EGMT_ERR_BUFFER_TOO_SMALL (-10)`；
   adapter 侧只做 `BridgeErrors++` + 记 `lastError` 然后退出循环，**既不置失败状态也不上报** ⇒ 事件永久丢弃、
   上层（`EtgMultiplayerSteamBridge`）毫不知情，照常跑。根因还包括 `EgmNetEvent` 带 `[MarshalAs(ByValArray)] byte[128] endDebug`
   ⇒ 非 blittable，本来就不能当作 32 槽连续内存。
2. **最小修复（单槽合法调用）**：`PumpEvents()` 每次 native 调用前写 `eventBuffer[0].structSize = (uint)EventSize`，
   `endDebug` 为空或长度不是 128 时补 `new byte[128]`；调用参数固定为单槽（`maxEvents = 1`）；
   `count < 0 || count > 1` 也按协议错处理；循环外**无条件** `RecomputeState()`；每次 native 调用后（成功或失败）
   都记 `LastCallbackPumpMs = (long)(clock() * 1000.0)`。
3. **失败上报与闩锁**：新增 `transportFatal` 字段、`internal bool HasFatalError`、`SetTransportFatal(string)`；
   `EgmNet_DrainEvents` 返回非 0 ⇒ `BridgeErrors++` + `SetTransportFatal(Describe(...))` + return；
   `RecomputeState()` 在 `disposed` 之后加 `transportFatal ⇒ Failed` 分支；`BeginListen` / `BeginConnect` 直接拒绝
   （`error = "the transport is faulted: " + lastError`）；`Receive` ⇒ `ReceiveRefused++` + `Fatal`；
   `TrySend` ⇒ `SendsNotConnected++` + `NotConnected`。
4. **上层接线（`EtgMultiplayerSteamBridge`）**：新增 `private bool steamSocketsFaulted` 全局闩锁。
   `TickSteamSocketsFlow()` 泵完立刻查 `HasFatalError`，命中就**先置闩锁**（否则同帧 `LeaveSteamLobby`+`Uninstall` 会触发
   自动重装死循环），再 `LeaveSteamLobby("sockets-pump-failed")` → `UninstallSteamBridge()` → `steamError = error` →
   `SetSteamEvent("sockets-pump-failed")` → 日志并 return。`TickSteamBridge` 的两处自动安装入口都加了 `!steamSocketsFaulted`；
   `InstallSteamBridge()` 在闩锁下拒绝安装并 `SetSteamEvent("sockets-faulted")`。
   **决定**：不新增 `RetryFaultedSteamSockets()` 菜单动作（细则允许暂不加、明确要求重启 Mod 才能重试），
   避免死代码；`RetrySteamAvailability()` 是每 5 秒的自动重探方法，**绝不清闩锁**。
5. **夹具同步（`FakeBridgeExports.cs`）**：`DrainEvents` 镜像真 bridge 的槽位闸门
   （`outEvents.structSize < sizeof(EgmNetEvent)` ⇒ `DrainSizeRejections++` 并返回 `EGMT_ERR_BUFFER_TOO_SMALL`），
   并新增读数 `LastDrainMaxEvents` / `LastDrainOfferedStructSize`，供用例断言"产品到底声明了多少"。
6. **测试（新增 `ReviewFixTests.cs`，用例号延续 A25+）**：
   - **A25 [review-R01]**：零初始化槽位裸调 fake `EgmNet_DrainEvents` ⇒ 期望 `-10`、`DrainSizeRejections == 1`、`count == 0`、
     `LastDrainOfferedStructSize == 0`（缺陷见证）。
   - **A26 [review-R01]**：产品泵正常路径 ⇒ `DrainSizeRejections == 0`、`LastDrainOfferedStructSize == fake.EventSizeBytes`、
     `HasFatalError == false`、`BridgeErrors == 0`、入站事件照常交付、`EventsPumped == 1`；第二条事件后 `DrainCalls` 继续增长。
   - **A27 [review-R01]**：`FailExport = "EgmNet_DrainEvents"` ⇒ `HasFatalError == true`、`State == Failed`、`BridgeErrors == 1`、
     `LastCallbackPumpMs == 2000`（时钟先 `Advance(2.0)`）、`LastError` 含 `DrainEvents` 与 `EGMT_ERR_BUFFER_TOO_SMALL`；
     再泵不增 `DrainCalls`（闩锁）；`BeginListen`/`BeginConnect` 被拒且 error 含 `faulted`；`Receive` ⇒ `Fatal`；
     `TrySend` ⇒ `NotConnected` 且 `SendsNotConnected == 1`。
   - **A04 断言更新**：原"批量 32 槽"断言改为单槽契约
     （`MaxEventsSeen == 1` + `DrainCalls == 2`，注释写明批量形式落地时连同假件委托签名一起改回 32）。
   - **接线**：`TestSupport.cs` 的 Adapter 分支用 `GetType(..., false)` 反射追加 `ReviewFixTests.All()`（未编译时不报错）；
     `tests/test_steam_sockets.ps1` 的 Adapter 源清单加入 `ReviewFixTests.cs`。

### 修改文件

| 文件 | 字节 | 行数 | sha256 前 16 |
| --- | --- | --- | --- |
| `src/EtgMultiplayerSteamSocketsTransport.cs` | 57441 | 1159 | `874c7ca0a01eee95` |
| `src/EtgMultiplayerSteamBridge.cs` | 117012 | 2181 | `662d20bbc09e6ca6` |
| `tests/steam-sockets/FakeBridgeExports.cs` | 42724 | 864 | `938869e65588c52f` |
| `tests/steam-sockets/AdapterTests.cs` | 75639 | 1184 | `648ad04a2ee41e92` |
| `tests/steam-sockets/ReviewFixTests.cs`（新增） | 8908 | 153 | `3193b565d95e02b6` |
| `tests/steam-sockets/TestSupport.cs` | 8875 | 170 | `3f67fc97e720638a` |
| `tests/test_steam_sockets.ps1` | 9543 | 163 | `06e110df3355af3b` |

### 验证结果

| 项目 | 命令 | 读数 |
| --- | --- | --- |
| Adapter 套件（含 A25–A27） | `powershell.exe -File tests\test_steam_sockets.ps1 -Mode Adapter -CandidateSources <6 个产品源>` | `pass=27 fail=0 blocked=0`，`STEAM_SOCKETS_EXIT 0`，run=`build/next-round/steam-sockets-20260928-121754-174-20d69c62` |
| Native 套件（真 bridge） | 同 runner `-Mode Native -BridgePath native/steamnet_bridge/build/x64/Release/etgm_steamnet_bridge.dll` | `pass=10 fail=0`，N01 读数 `buildId=2026092704 exports=23 dtos=29 abiVersion=3`，run=`build/next-round/steam-sockets-20260928-121828-163-15c07bed` |
| 插件编译 | `& build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`，0 个 `error CS`（warning 均为既有项），产物 `build/EtgMultiplayerMod.dll` 未部署 |
| 反例转正（pre/post A/B，绕开 runner 手工 csc） | 同一套 A01–A24 源，仅替换 transport：冻结快照 vs 现文件 | **pre-fix**（`E75D1FDE97EC15AD54BE7FF7A6182274CC5F943FA2D31EAD6865A5D4DDE9A9A6`）`pass=4 fail=20`：A04 `pumped events expected=1 actual=0`、A05 `missing the inbound event`、A06/A07/A08/A09/A10/A11 连锁失败；**post-fix**（`874C7CA0A01EEE95C3B94E9CA54D0717E9738839B6B389D0F844A0DAC3AC0FFF`）`pass=24 fail=0`；证据 `build/next-round/r01-reverse-witness-20260928041932/`（`run-pre-fix.log` / `run-post-fix.log`） |
| 构建产物与冻结快照同体 | `native/steamnet_bridge/build/x64/Release/etgm_steamnet_bridge.dll` | sha256 `673025B083A6A0CEBCE318A38860D24F66338F247CBECA465B7DEFA0C7EF332F`，与冻结目录里的 DLL 一致；`.build.txt` 含 `buildId=2026092704 / abiVersion=3` |（该读数是 ABI 3 构建时的产物；ABI 4 起该路径下的 DLL 已被重建，**当前值见文末「§14.3 原生 POC」章**。）

### 遇到的问题

1. **首跑 Adapter 25 PASS / 2 FAIL 全是测试自身期望错**：A04 仍断言 `MaxEventsSeen == 32`（改单槽后应为 1）、
   A27 断言错误文本含 `EgmNet_DrainEvents` 而 `Describe()` 输出的是导出名 `DrainEvents`，两处都已修正。
2. **首次 Native 跑成 3 PASS / 6 FAIL / 1 BLOCKED**：把 `-BridgePath` 指到了冻结证据目录里的 DLL
   （`build/next-round/sns-review-20260928-100437/native-binary/`）——那个目录**没有 `.build.txt` 构建戳**，
   N04/N06/N08/N09/N10 全部因 StampMissing 失败。正确路径是构建产物目录
   `native/steamnet_bridge/build/x64/Release/`（同体 DLL + 构建戳 + 同目录的 `etgm_bridge_probe.exe` 供 N07 用）。
   冻结目录只作取证，**不要**当运行时依赖。
3. **单槽调用每次只取一条事件**：批量形式（细则 §1.2 的 `IntPtr outEvents` + 连续 buffer + 32 槽）本轮未做。
   连接状态事件很稀有，这是吞吐优化而非正确性问题；将来落地时要**同时**改三处：`EgmNet_DrainEvents` 委托签名、
   `FakeBridge.DrainEvents`、A04/A26 的槽位断言。

### 诚实边界

- R01 只保证"泵不再无声丢事件 + 泵坏了会被上报并闩锁"，**没有**验证任何真实 Steam 网络行为（无 Steam 运行时、
  无第二账号、无真实连接句柄复用）。本机 Adapter/Native 证据仍是 DTO 级假件 + 真 bridge 的装载/探针。
- 反例转正的 pre/post A/B 用的是**同一套假件**：它证明的是"同一套用例能区分修前修后"，不是"运行时可用"。
- `LastCallbackPumpMs` 语义没变（仍是"最后一次 native 调用时刻"，只是成败都记），批量落地时需要重新审该字段。
- 闩锁只能靠重启 Mod 清除（本轮不加菜单动作、不加清闩 API）；`RetrySteamAvailability()` 不清闩锁是有意的，注释已写明。
- A25 的"裸缺陷见证"用的是**假件**闸门（现已与真 bridge 同语义）；真 bridge 侧的同一闸门此前已在审查日志里见证过，
  本轮没有重跑真 bridge 的裸见证。

### 下一步计划

1. **R02**：`HasLivePeerForSteamId` 增加 `excludedPeer` 参数，`AdmitSteamIncoming` 传入当前 peer，消除
   "首个入站连接被当成重复/已存在"的判定（细则 §2）。可单独修，不动 native 接口。
2. 之后按细则 §0 顺序做 **R03/R04（必须同批）**：native 四个新导出（`AllocateConnectionToken` / `ClaimIncomingConnection` /
   `CloseConnectionChecked` / `GetLocalTimestamp`）、错误码 `-14`/`-15`、ABI 3→4、`PeerRecord.Listener`、
   `CloseRecord` 改 checked、`Release` 条件删除 + staging 清理、`CloseAll` 顺序与 `closingAll`。

---

## R02 准入查询排除自身（审查 R02 / 细则 §2）✅

### 完成内容

1. **缺陷（审查 R02）**：`AdmitSteamIncoming` 用 `HasLivePeerForSteamId(steamId, out existing)` 做"重复连接"判定，
   而入站请求**本身**已被 `HandleEvent` 建进记录表（状态 Connecting）⇒ 第一个入站请求被自己判成重复，
   直接 `RefuseSteamIncoming(peer, "duplicate-connection:" + id, DisconnectReason.LocalClose)` 关掉。
2. **修复（细则 §2 原文写法）**：保留两参重载（纯查询调用点不动，内部委派给新重载）；
   新增三参重载 `internal bool HasLivePeerForSteamId(ulong steamId, PeerHandle excludedPeer, out PeerHandle existing)`，
   遍历时依次跳过 `Released`、`CloseIssued`、`Peer.Equals(excludedPeer)`、SteamId 不符、非 Connected/Connecting 的记录。
   调用点改为 `HasLivePeerForSteamId(ev.RemoteSteamId, peer, out existing)`（`src/EtgMultiplayerSteamBridge.cs:535-538`）。
3. **细则明确警告的写法已避开**：不能写成 `HasLivePeerForSteamId(...) && existing != excludedPeer`——
   字典若先命中被排除者，就会漏掉后面真正的重复连接；A28 用"双向排除"把这一点钉住。
4. **测试 A28（review-R02）**四段：
   - 首个入站报出后，**旧调用形式**必然把它自己报成"已有活跃连接"（缺陷机制现场见证）；新调用形式（排除自己）报无重复；
   - accept + Connected 后，第二条同 SteamID 入站：排除自己仍能查到第一条（真重复仍被检出，返回 `accepted.id`）；
   - 表里两条同 SteamID 活记录时，双向排除都能找到对方（不能漏判）；
   - bridge 对重复连接的处理=显式关闭：原连接仍 Connected、聚合状态仍 Connected、`Connections == 1`、表里只剩原连接。

### 修改文件

| 文件 | 字节 | 行数 | sha256 前 16 |
| --- | --- | --- | --- |
| `src/EtgMultiplayerSteamSocketsTransport.cs` | 58332 | 1171 | `dd08282a8cd042b1` |
| `src/EtgMultiplayerSteamBridge.cs` | 117240 | 2183 | `7867c1973d87b8e8` |
| `tests/steam-sockets/ReviewFixTests.cs` | 13943 | 222 | `d2bdd30edeca53bc` |

### 验证结果

| 项目 | 命令 | 读数 |
| --- | --- | --- |
| Adapter 套件（含 A25–A28） | `powershell.exe -File tests\test_steam_sockets.ps1 -Mode Adapter -CandidateSources <6 个产品源>` | `pass=28 fail=0 blocked=0`，`STEAM_SOCKETS_EXIT 0`，run=`build/next-round/steam-sockets-20260928-122345-612-eb86af5f` |
| 插件编译 | `& build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`，0 个 `error CS` |

### 遇到的问题

1. **A28 首跑 FAIL，是断言写错不是产品错**：最后一条写成"关掉重复连接后同 SteamID 不应再有活跃连接"，
   但原连接 `accepted` 也是同一个 SteamID ⇒ 查得到它是正确行为。改为"必须查回原连接、且表里只剩它"后
   28/28 通过。失败现场 run=`build/next-round/steam-sockets-20260928-122332-650-d3c1f2d5`。

### 诚实边界

- 本轮**没有在 bridge 层运行 `AdmitSteamIncoming` 本身**：`src/EtgMultiplayerSteamBridge.cs` 依赖
  UnityEngine/BepInEx/Assembly-CSharp，离线夹具（csc + `System.Web.Extensions.dll`）编译不了它。
  A28 钉的是**做判定的产品函数**（两个重载 + 排除语义），调用点那一行属于代码检查，不是运行证据。
- 因此 R02 **没有** pre-fix 二进制的 A/B：冻结快照里没有三参重载，A28 在旧源码上编不过。
  反例见证改为写在用例内部（第一段就是"旧调用形式在同一份产品代码上把自己报成重复"）。
- 仍未验证真实运行时：无 Steam、无第二账号，`duplicate-connection` 的真实触发路径（两个真连接同 SteamID）
  仍待双账号环境。

### 下一步计划

1. **R03/R04 同批**（细则 §3–§5）：native 四个新导出（`EgmNet_AllocateConnectionToken` /
   `EgmNet_ClaimIncomingConnection` / `EgmNet_CloseConnectionChecked` / `EgmNet_GetLocalTimestamp`）、
   错误码 `-14 CONNECTION_MISMATCH` / `-15 TOKEN_EXHAUSTED`、`%EGMT_ABI_VERSION` 3→4、
   `PeerRecord.Listener`、`TryGetOwnedInfo` 统一归属核验、`HandleEvent` 认领顺序、
   `CloseRecord` 改 checked close、`Release` 条件删除 + 清 staging、`CloseAll` 释放顺序与 `closingAll`。

---

## R03/R04 连接 token 与资源归属（审查 R03/R04 / 细则 §3–§5）✅

### 完成内容

1. **native 四个新导出（细则 §3.2/§3.3）**：
   - `EgmNet_AllocateConnectionToken(contextToken, outToken)`：模块级分配器（`g_connectionTokenLock` + `g_nextConnectionToken`），
     正数递增到 `0x7ffffffffffffffe`，耗尽回 `-15` 且**不回退**；**不在** `EgmContextClearOpenState` 清理范围内
     ⇒ 失败的连接尝试也消耗序号、跨 context 重开不重号。
   - `EgmNet_ClaimIncomingConnection(contextToken, connection, listener, expectedListenerTag, expectedSteamId, outToken)`：
     先证明归属（listener、**负数** listenerTag、SteamID、状态 ∈ {Connecting, FindingRoute}）才 `SetConnectionUserData(token)`；
     只有两种情况才关 raw handle：user data 写失败、注册表满（都在归属已证明之后）。
   - `EgmNet_CloseConnectionChecked(contextToken, connection, expectedToken, endReason, enableLinger)`：
     `m_nUserData == expectedToken` 才关，对不上回 `-14`（**绝不**关别人的连接）；对象已不存在 ⇒ 解跟踪 + `OK`。
   - `EgmNet_GetLocalTimestamp(contextToken, outUsec)`：`utils->GetLocalTimestamp()` 的入口（R09 对钟用；本轮只落接口）。
   - `EGMT_ERR_CONNECTION_MISMATCH = -14` / `EGMT_ERR_TOKEN_EXHAUSTED = -15`；`EGMT_ABI_VERSION` 3→4；
     `EGMT_BUILD_ID 2026092704 → 2026092801`；`EgmTrackConnection` **幂等化**（Claim 与旧 Accept 路径都会跟踪同一句柄）。
2. **C# 绑定**（`src/EtgMultiplayerSteamSocketsNative.cs` 的生成区）：四个 `[UnmanagedFunctionPointer(Cdecl)]` delegate、
   `AllNames` 23→27、`TryResolve` 四个新解析、`EgmNetResult` 追加两个值；`build_bridge.ps1` 导出白名单 23→27。
3. **adapter**（`src/EtgMultiplayerSteamSocketsTransport.cs`）：
   - `BeginConnect` 的连接 token 改为 native 发放（失败即 `Describe("AllocateConnectionToken", …)` 拒绝），删掉 managed
     `tagCounter`；`listenerTagCounter` 耗尽判据方向修正（`>= MaxTag`）。
   - `HandleEvent` 重写：未绑定句柄一律走 `ClaimIncoming`（**不信**回调里的 `ev.newState`）；已绑定记录先过 user-data 闸门
     （`ev.userData <= 0 || (ulong)ev.userData != record.Token` ⇒ stale），再用 `TryGetOwnedInfo` 的四分类
     （Owned / Gone / Mismatch / NativeError）裁决：Gone ⇒ 一次业务终止 + checked close；Mismatch ⇒ 只计数，**绝不**碰 raw handle。
   - 新增**有界对账** `ReconcileOwnedRecords()`：每泵最多 `MaxEventsPerPump` 条、轮转游标，同一泵里已被当前查询看过的记录
     不重复查询/计数（`PeerRecord.PumpSerial`）——认领、事件、对账三条路径都不会重复记账。
   - `CloseRecord` 走 checked close（`-14` ⇒ contradicted + 摘记录；其它失败 ⇒ 泵故障闩锁）；`Release` **条件删除**
     （`ReferenceEquals` 才 Remove）+ 清该 peer 的暂存包；`CloseAll` 用 `closingAll` 闩锁 + try/finally，顺序 =
     快照逐条 checked close → listener → poll group，native 拒绝时**保留句柄并计数**（不谎报已归零）；
     `EndReasonFor` 不再把 SDK 的 5003 当应用关闭码回传（应用超时用 1002）。
   - `RecomputeState` 优先级固定：disposed → fatal → listener → connected → connecting → Closed；删掉只写不读的 `started`
     （`CloseAll` 之后真的回到 Closed）。
4. **bridge**（`src/EtgMultiplayerSteamBridge.cs`）：`HandleSteamSocketsEvent` 的代次闸门从"只计数"改成**真的返回**
   （`ev.OperationGeneration != steamSocketsOperation || (ev.AttemptGeneration != 0 && ev.AttemptGeneration != steamSocketsAttempt)`），
   入站 attempt=0 仍必须属于当前 listener operation。
5. **测试**：`FakeBridgeExports.cs` 实现四个导出（token 递增、Claim 校验 listener/tag/identity/state，且**只影响之后的回调**
   ——已排队回调保留入队时的 user data，这正是 SDK 的语义；checked close 校验 user data；可注入时钟），新增
   `VanishConnection`（对象无声消失）钩子与 `EgmNet_CloseListenSocket` 失败注入；`NativeTests.cs` N01 改 27 导出 +
   双向名称集合比较；新增 **A29–A33**。

### 修改文件

| 文件 | 字节 | 行数 | sha256 前 16 |
| --- | --- | --- | --- |
| `src/EtgMultiplayerSteamSocketsTransport.cs` | 70612 | 1361 | `dc509e82a093a945` |
| `src/EtgMultiplayerSteamSocketsNative.cs` | 70272 | 1548 | `293cf13031d6a839` |
| `src/EtgMultiplayerSteamBridge.cs` | 117787 | 2190 | `4f0d67187bbc2e7d` |
| `tests/steam-sockets/FakeBridgeExports.cs` | 50475 | 1000 | `ea7c427ca1d1850e` |
| `tests/steam-sockets/AdapterTests.cs` | 78053 | 1209 | `795fc522a05b17de` |
| `tests/steam-sockets/ReviewFixTests.cs` | 28427 | 448 | `2f82b7a246210154` |
| `tests/steam-sockets/NativeTests.cs` | 15940 | 291 | `c8e65dc29d083dea` |
| `native/steamnet_bridge/include/etgm_steamnet_bridge.h` | 52462 | 1113 | `a8eb56e56d9b003b` |
| `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp` | 172395 | 3820 | `cc022e972841fb31` |
| `native/steamnet_bridge/build_bridge.ps1` | 17093 | 435 | `2d469b193f0bf34c` |
| `native/steamnet_bridge/tools/gen_managed_dto.py` | 14875 | 403 | `dc15808ee7e3ace5` |
| `native/steamnet_bridge/build/x64/Release/etgm_steamnet_bridge.dll` | 258560 | — | `a3da77739adb16ba`（stamp 内 `moduleSha256=a3da77739adb16ba5c1c40a7753f18ac339581ecd586feaf83ea1ac56e0d82e9`）**⇒ 已被 2026-09-28 的重建取代**（同 `buildId=2026092801` / `abiVersion=4` / 27 导出）：当前 sha256 前 16 `326920dddbabbfb4`，见文末「§14.3 原生 POC」章 |

### 验证结果

| 项目 | 命令 | 读数 |
| --- | --- | --- |
| Adapter 套件（含 A25–A33） | `powershell.exe -File tests\test_steam_sockets.ps1 -Mode Adapter -CandidateSources <6 个产品源>` | `pass=33 fail=0 blocked=0`，`STEAM_SOCKETS_EXIT 0`，run=`build/next-round/steam-sockets-20260928-125406-365-910935e9` |
| Native 套件（重建后的真 bridge） | 同上 `-Mode Native -CandidateSources <6 个产品源> -BridgePath native\steamnet_bridge\build\x64\Release\etgm_steamnet_bridge.dll` | `pass=10 fail=0`，N01 `buildId=2026092801 sdkHeaderId=SteamworksSDK165:013/004 exports=27 dtos=29 abiVersion=4`，run=`build/next-round/steam-sockets-20260928-125416-129-02f4e5a9` |
| 插件编译 | `& build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`，0 个 `error CS` |
| native 构建 | `& native\steamnet_bridge\build_bridge.ps1` | `etgm_steamnet_bridge.dll 258,560 bytes`、`27 exports verified (dumpbin)`、stamp `buildId=2026092801 abiVersion=4` |
| 绑定生成器一致性 | `python tools/gen_managed_dto.py --check`（在 `native/steamnet_bridge`） | exit 0（up to date）；与手改产物逐字节比较**只差生成区里的源 sha256 戳** |

### 遇到的问题

1. **生成区过期**：`--check` 报 `managed : STALE` —— 只改了头文件没重跑生成器。根因是生成器
   `tools/gen_managed_dto.py:270` **硬编码**导出条数（`22 个导出`）：改成按 `len(exports)` 生成后重新生成，
   产物与手改版本**只差第 32 行的源 sha256 戳**（说明手改逐字等于生成器输出）。改前备份
   `build/next-round/r03-dto-gen-precheck/EtgMultiplayerSteamSocketsNative.cs.before`。
2. **Adapter 首跑 18/28**：10 条失败**全部是测试的旧期望**与新语义冲突（连接 token 不再等于 context token；
   不可采纳的句柄算 contradicted 而不是 stale；主机聚合状态 listener 优先；同一记录被事件路径与对账重复计数）。
   逐条修正后，A19/A21 暴露出真实设计需求——"同一泵里同一条记录只刷新/计数一次"——于是落了 `PeerRecord.PumpSerial`
   （这是 R03/R04 要求的行为，不是为过测试打的补丁）。
3. `fake.CloseListenSocket` 原本没有失败注入点，A32 需要的"native 拒绝关闭 listener"场景加不上：
   给假件补了与真 bridge 同形的 `MaybeFail` 闸，并新增 `VanishConnection` 钩子（对象无声消失，没有回调）。
4. `started` 在 `RecomputeState` 改成 listener 优先后变成只写不读（`warning CS0414`）⇒ 整段删除（含两处过期注释），
   插件编译警告随之消失。

### 诚实边界

- 仍然**没有**真 Steam 运行时证据：Adapter 是 DTO 级假件（无 Steam、无 relay、无真句柄复用），Native 只证明
  "真 bridge 能装载、导出面/ABI/DTO 布局与 managed 一致、x64 有效"。
- native 的 token 分配器 / Claim / checked close **没有在真实 Sockets 上跑过**（无第二账号、无连接）：
  `EgmTrackConnection` 幂等、`m_nUserData` 校验这些行为目前只有代码检查 + 真件装载证据。
- 句柄复用（A31）在假件里是"改 user data"模拟的，真 SDK 复用句柄的时序仍未观察过。
- 本轮**没有**完成"所有 native 连接/listener 操作改成不透明 64 位 token"（细则 §3.1 明确的未完成收口项）：
  DTO 仍带 raw handle，只允许 adapter/native 层使用。
- `EgmNet_GetLocalTimestamp` 只落了接口，时钟对钟（R09）未接。

### 下一步计划

1. **R05**（细则 §6）：稳定 host / 显式换 `manualPeer` / 主机复用超时清理 / 客户端退避——`steamSocketsAttemptHost`、
   `BoundHost`、`BoundPeer`、`RebindSteamClientForReconnect`、`ResetCurrentClientForReconnect`、
   `DropDeferredPacketsFrom`、`HandleSteamHostPeerDisconnected`。
2. **R06/R07**（细则 §7/§8）：`MapSdkSendResult` 结果映射、`TrySendTo` 传播、checkpoint 失败不推进 cursor、
   UDP 非零 offset 发正确子段。

---

## R05 重连与断开范围（审查 R05 / 细则 §6）✅

### 完成内容

1. **稳定 host 与绑定 peer（§6.1）**：`src/EtgMultiplayerSteamBridge.cs` 新增三字段
   `steamSocketsAttemptHost` / `steamSocketsBoundHost` / `steamSocketsBoundPeer`。
   `StartSteamClientConnect` 在发起连接时记下本次尝试的目标 host；`CompleteSteamClientBinding` 的绑定闸门
   从"任意合法成员"收紧为"必须是本次尝试预期的那个 host"（不满足 ⇒ `Close(LocalClose)` +
   `FailSteamConnectAttempt(recovering, "unexpected-peer:" + id)`），并新增一道房主核验
   （`steamLobby.HostSteamId` 解析后必须等于 `ev.RemoteSteamId`，否则 `"host-changed:" + id` 走原拒绝/恢复流程，
   **不**把绑定换到新房主）。首次成功绑定后记 `BoundHost`/`BoundPeer`；普通断连**保留** `BoundHost`（重连核验要用），
   `CloseSteamTransportSessions`（离场）与 `UninstallSteamBridge`（卸载）把三者一并清零。
2. **恢复重置抽公共尾部（§6.2）**：`src/EtgMultiplayerReconnect.cs` 把 `ReconnectCurrentClient` 的
   `peers.Clear()`→`ProtectForRecovery()` 尾部抽成 `ResetCurrentClientForReconnect()`（含 P2-9 的
   `blankStreams.DropAll()` 与取证日志 `"reliable streams dropped on reconnect: dropped="`）；旧入口退化为
   "守卫 → `PersistClientRecovery()` → `ResetCurrentClientForReconnect()`"（行为等价，diff +50/-0 全是新增）。
   新增 `RebindSteamClientForReconnect(PeerHandle target, ulong host)`：守卫 = IsClient / HasManualPeer / 句柄有效 /
   Steam 通道 / `SelectedSteamBackendKind() == Sockets` / `steamSocketsBoundHost` 非零且等于 `host` /
   传输层 `IsPeerConnected(target)`；再用 `TryGetSteamId(target)` 与 `host` 复核。通过后 `PersistClientRecovery()`
   （有会话且启用恢复时）→ `SetManualPeer(target)`（换新 `admissionAttemptId`）→ `steamSocketsBoundPeer = target`
   → `DropDeferredPacketsFrom(old)` → 恢复分支走公共重置、非恢复分支做等价复位
   （`peers.Clear()` / `mySlot=0` / `hasRosterRevision=false` / `sinceLastRx=PeerTimeout` / `helloTimer=0f` /
   `link=Connecting` / `linkError=""`）。**不调用** `PrepareClientRecovery()`/`ClearPeerState()`——它们会清掉
   participantId / connectionProcessId / session-floor identity / 有效 journal。
3. **deferred 队列按来源清理**：`src/EtgMultiplayerMod.cs` 新增 `DropDeferredPacketsFrom(PeerHandle old)`，
   对 `deferredDatagrams` / `deferredReceivedTicks` / `deferredSources` 三队列 lockstep 出队：来源匹配则丢弃并扣减
   `deferredQueueBytes`，否则原序回队，末尾给 `deferredQueueBytes` 归零保护（`< 0 ⇒ 0`）。
4. **recovering 分支换绑（§6.2）**：`CompleteSteamClientBinding` 的恢复分支从"只 `NoteReconnectEstablished()`"
   改为 `RebindSteamClientForReconnect(target, ev.RemoteSteamId)`；失败 ⇒ `Close(target, ProtocolError)` +
   `FailSteamConnectAttempt(true, "reconnect-rebind-failed")`（退避仍由既有 `TickSteamReconnect` 调度，
   `steamSocketsAttemptHasPeer = false` 在该分支前只设置一次）；成功 ⇒ `NoteReconnectEstablished()`。
5. **终态事件的业务处理（§6.3）**：`HandleSteamSocketsEvent` 的非本次尝试终态分支先记账，再按角色分流：
   主机 ⇒ `HandleSteamHostPeerDisconnected(ev.Peer)` = `peers.TryGetValue` → `peers.Remove` →
   `DropDeferredPacketsFrom(handle)` → `TryHoldLobbySeat(handle, old)` 为真则保留席位、否则
   `DropConnection(handle, old, "expired")`；**不**调 `HandlePeerLeaveRequest`（它会 `ReleaseDepartedSeat`，
   释放本该留给重连的席位），不关 listener、不动其他客户端。客户端 ⇒ 仅当
   `ev.Peer.Equals(steamSocketsBoundPeer)` 时 `NoteSteamBoundPeerDisconnected(ev)`：
   `NoteSessionFailure("sockets-bound-peer-closed")` + 清 `BoundPeer` + `sinceLastRx = PeerTimeout` +
   `link = LinkState.Connecting` + `linkError = ""`，保留稳定 host 与有效 journal；不在回调里递归 Connect。

### 修改文件

| 文件 | 字节 | 行数 | sha256 前 16 |
| --- | --- | --- | --- |
| `src/EtgMultiplayerSteamBridge.cs` | 122739 | 2267 | `9e1b63f66d326ec1` |
| `src/EtgMultiplayerReconnect.cs` | 34581 | 632 | `032d5a8d37b41948` |
| `src/EtgMultiplayerMod.cs` | 410740 | 6771 | `3a4ffe9227f876ba` |

### 验证结果

| 验证项 | 命令 | 读数 |
| --- | --- | --- |
| 插件编译（真 Unity/BepInEx 引用） | `& build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`，exit 0，**0 个 `error CS`**（警告为既有项，如 `EtgMultiplayerSteamBridge.cs:1755` 的 `CS0414 steamHostReadyLogged`） |
| Adapter 回归（本批未动 transport/native） | `tests\test_steam_sockets.ps1 -Mode Adapter -CandidateSources <6 个产品源>` | `pass=33 fail=0 blocked=0`，`STEAM_SOCKETS_EXIT 0`，run=`build/next-round/steam-sockets-20260928-130354-096-95761e94` |
| 编码/结构（Python 严格解码 + 字节扫描） | 三文件 | `utf-8-sig` 严格解码通过；CRLF 计数 0（全 LF）；花括号深度回 0 且无负深度行 |
| BOM 归因实验 | 带 BOM 的临时文件 → `edit` 工具改写 → 字节复检 | `edit` 不剥 BOM（结果仍为 `\xef\xbb\xbf` 开头）⇒ `EtgMultiplayerReconnect.cs` 的无 BOM 是**原本如此**（冻结快照 `build/next-round/sns-review-20260928-100437/src/EtgMultiplayerReconnect.cs` 32103 B `ffe21ca4bdcb3698` 与 10 份历史 profile 拷贝全部无 BOM），非本轮造成 |
| 与冻结快照的差异（人工复核） | `difflib` 对比 `build/next-round/sns-review-20260928-100437/src` 与本轮工作树 | `EtgMultiplayerReconnect.cs` 2 处 hunk（**+50/-0**，全部是本批新增）；`EtgMultiplayerMod.cs` 1 处 hunk（**+22**，只有 `DropDeferredPacketsFrom`）；`EtgMultiplayerSteamBridge.cs` 18 处 hunk（+127/-12，含 R02/R03/R04 已回填改动 + 本批 7 处） |

### 遇到的问题

1. **三处语义风险都不会在编译期暴露**：① 房主核验用 `ulong.TryParse(steamLobby.HostSteamId, …)`，
   房主 SteamId 为空或非十进制会落入 `host-changed` 拒绝路径（比旧 `IsExpectedSteamMember` 的宽松语义更严）；
   ② 主机分流依赖 `SteamIsHostSide()`（即 `steamLobby.HostSteamId` 已填），房主尚未拿到 lobby owner 身份时
   终态事件只记账、不清理；③ `NoteSteamBoundPeerDisconnected` 清掉 `BoundPeer` 是**有意**的
   （避免句柄复用后重复匹配），代价是同一 peer 的第二条终态事件降级为纯日志。三处均在台账留痕，等双账号实跑复核。
2. `RebindSteamClientForReconnect` 要求 `HasManualPeer`：客户端已离开（`manualPeer` 失效）时换绑必然失败并退回退避。
   这是刻意的（没有绑定就谈不上"换绑"），但意味着"离开后又被房主找回"这条路径仍走首次绑定 + 恢复流程。
3. 本批**无法**离线断言：bridge 文件依赖 UnityEngine/BepInEx/Assembly-CSharp，夹具编不进来；
   `ReconnectCurrentClient` 的"行为等价"只能靠 diff 人工复核——hunk 显示旧尾部是**逐行搬进**新方法，旧入口只剩
   守卫 + 两次调用。

### 诚实边界

- **仍然没有真 Steam 运行时证据**：R05 的验收项（W06：换绑后 `manualPeer == newPeer` 且 `BindCalls == 1`；
  重复 Connected 不再次换 admission id；新 HELLO 发向新 peer；一端掉线不摘其他端；重连仍需 baseline/恢复 ACK
  才回 Playing）全部需要**双账号真连接**，本机产不出。
- 目前结论只到"编译通过 + 逻辑复核 + 无回归"这一层。
- 主机侧"保留席位等重连"复用了 `TryHoldLobbySeat` / `DropConnection(…, "expired")` 的既有语义，但 **socket 终态**
  这条入口此前从未走到这两条路径上（旧代码只记账）⇒ 端到端行为未验证。
- `DropDeferredPacketsFrom` 的三队列 lockstep 只在代码层与原声明逐条对应，未运行过（bridge 层，无离线夹具）。

### 下一步计划

1. **R06/R07**（细则 §7/§8）：`MapSdkSendResult` 结果映射 + `SendsDropped` 计数、`TrySendTo` 结果传播、
   checkpoint 提交失败不推进 cursor、`UdpTransport.TrySend` 非零 offset 发正确子段。
2. **R08/R09**（细则 §9/§10）：收包 lane/token/长度/准入校验、`SetReceiveBatchLimit` 允许 0、双预算、
   deferred 再授权、SDK 时钟对钟并接入 `profileClock`。
3. 之后才是原方案 P2.5 与 P3/P4/P5。

## R06 发送结果映射与分账（审查 R06 / 细则 §7）✅

### 完成内容

1. **SDK 结果映射表（§7.1）**：`src/EtgMultiplayerSteamSocketsTransport.cs` 新增
   `internal static SendResult MapSdkSendResult(long value, DeliveryKind delivery)`（:727-749）：
   `> 0 ⇒ Sent`；`0 ⇒ Failed`（`SendMessages` 契约上不可能出现：每条要么是消息号要么是负 EResult）；
   `-25 (LimitExceeded) ⇒ WouldBlock`；`-3 (NoConnection)` / `-11 (InvalidState) ⇒ NotConnected`；
   `-8 (InvalidParam) ⇒ InvalidPacket`；`-41 (Ignored)` 在 `DeliveryKind.UnreliableNoDelay` 下 `⇒ Dropped`，
   其余投递档仍是 `Failed`；其它负值 `⇒ Failed`。常量出处逐条写在注释里：
   `native/steamnet_bridge/include/steam/steamclientpublic.h:19/24/27/41/57`，语义引
   `native/steamnet_bridge/include/steam/isteamnetworkingsockets.h:260-266`（`SendMessageToConnection`
   失败原因表）与 `:296-298`（`SendMessages` 每条返回消息号或负 EResult）。
   新增两个诊断计数 `public long SendsDropped;` / `public long LastSdkSendResult;`（:183-186）。
2. **`TrySend` 分账（§7.1 尾）**：`src/EtgMultiplayerSteamSocketsTransport.cs:827-867` 把原先"只把 `0` 当
   WouldBlock、其余负值一律 Failed"的分类块改为：先记 `LastSdkSendResult = number`，再做所有权检查
   （`queued == 0` ⇒ `OwnershipMismatches++`；`keptBack != 0 && releasedByBridge == 0` ⇒ `OwnershipMismatches++`），
   最后按 `switch (mapped)` 分账——`Dropped` / `WouldBlock` **不**计入 `SendsFailed`。
3. **结果传播到产品层（§7.2）**：`src/EtgMultiplayerMod.cs` 的 `SendTo`（:5799-5802）退化为兼容包装，
   主体搬进 `private SendResult TrySendTo(byte[] pkt, PeerHandle to)`（:5818-5889）。返回点表：
   原生"离开"闸门 ⇒ `NotConnected`（保留 `nativeLeaveSendsBlocked`）；`pkt == null || pkt.Length < 5` ⇒
   `InvalidPacket`（**新增**前移闸门：旧代码只有在发送成功分支里才读 `pkt[4]`，短包会一路走到 adapter 才被判无效，
   现在在收口处留下可见计数；`ChannelIdOf` 对短包本就归 `Control`，所以旧路径不会抛异常）；
   无 transport / 无效 peer ⇒ `NotConnected`（保留 `sendErrors` / `packetsOutDroppedNoTransport`）；
   `Sent` / `BufferConsumed` ⇒ 记账（`packetsOut` / `lastTxAt` / `NotePeerTrace` / `datagramsSentTo` / `ProfileSend`）后原样返回；
   `NotConnected` / `WouldBlock` / `InvalidPacket` / `Dropped` ⇒ 各自分账（`sendNotConnected` / `sendWouldBlock` /
   `sendInvalidPackets` / `sendDropped`）后原样返回；其它 ⇒ `sendErrors++` 后原样返回。
   统计**只有一份**（全在 `TrySendTo` 里），wrapper 不再计 attempts，避免一处发送被记两次。
4. **检查点提交失败不推进 cursor（§7.3）**：`src/EtgMultiplayerCheckpointTransfer.cs` 的分片循环改为
   `SendResult chunkResult = TrySendTo(BuildCheckpointPacket(...)); if (chunkResult != SendResult.Sent && chunkResult != SendResult.BufferConsumed) break;`
   ——只有真正交给 transport 才推进 `sender.cursor`（:156-166）；`sender.nextSend = Time.unscaledTime + 0.1f`
   保留，退避后下一 tick 重试同一片。
5. **夹具补齐可分辨的结果**：`tests/steam-sockets/FakeBridgeExports.cs` 把 `SendOutcome` 扩到 10 个值并让每个值
   发出**真的** EResult 编码：`Queued=0`、`NotAttempted=1`（attempted=0）、`FailedReleased=2 ⇒ -2 k_EResultFail`
   （`keptBack=1 && releasedByBridge=1`）、`FailedLeaked=3 ⇒ -2`（`keptBack=1 && releasedByBridge=0`）、
   `LimitExceeded=4 ⇒ -25`、`Ignored=5 ⇒ -41`、`NoConnection=6 ⇒ -3`、`InvalidState=7 ⇒ -11`、
   `InvalidParam=8 ⇒ -8`、`ZeroResult=9 ⇒ 0`（attempted=0）。旧 `FailedReleased` 发的是 `-6` 并注释成
   "`-k_EResultInvalidState`"——既不是 `-6` 的含义也不是"已释放"的语义，本批修正。
6. **测试**：`tests/steam-sockets/ReviewFixTests.cs` 新增
   A34（映射表逐值断言：`-25`/`-3`/`-11`/`-8`/`-41`×两档投递/`0`/`1`/`-2`×两档投递/`-4`/`-127`）与
   A35（`TrySend` 真分账：`-25` ⇒ `WouldBlock` 且 `SendsWouldBlock == +1`、`SendsFailed` 不变；
   `-41` + `UnreliableNoDelay` ⇒ `Dropped` 且 `SendsDropped == +1`；`-41` + `Reliable` ⇒ `Failed`；
   `-3` / `-11` ⇒ `NotConnected`（两次）；`-8` ⇒ `InvalidPacket`；`0` ⇒ `Failed` 且 **不**增加 `SendsWouldBlock`；
   `Queued` ⇒ `Sent` 且 `MessagesSent == +1`；每一步同时断言 `LastSdkSendResult`），注册在 `:39-42`。

### 修改文件

| 文件 | 字节 | 行数 | sha256 前 16 |
| --- | --- | --- | --- |
| `src/EtgMultiplayerSteamSocketsTransport.cs` | 74340 | 1409 | `5a3a74669a81b8d0` |
| `src/EtgMultiplayerMod.cs` | 412553 | 6797 | `aa09a92c0bdd0a8b` |
| `src/EtgMultiplayerCheckpointTransfer.cs` | 22163 | 428 | `3d909dd61b34f76f` |
| `tests/steam-sockets/FakeBridgeExports.cs` | 54280 | 1017 | `4a815bbf1c12aba5` |
| `tests/steam-sockets/ReviewFixTests.cs` | 36997 | 508 | `588990e03c0fd9b8` |

### 验证结果

| 验证项 | 命令 | 读数 |
| --- | --- | --- |
| 插件编译（真 Unity/BepInEx 引用） | `& build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`，exit 0，**0 个 `error CS`**（警告全为既有 `CS0414`） |
| Adapter 套件（含 A34/A35） | `tests\test_steam_sockets.ps1 -Mode Adapter -CandidateSources <6 个产品源>` | `pass=35 fail=0 blocked=0`，`STEAM_SOCKETS_EXIT 0`，run=`build/next-round/steam-sockets-20260928-131737-256-200931aa` |
| 编码/行尾（字节扫描） | 五文件 | `src/EtgMultiplayerSteamSocketsTransport.cs` 曾**掉过 BOM**（冻结快照有），已按字节补回 ⇒ 现 BOM + 全 LF；`src/EtgMultiplayerMod.cs` BOM + 全 LF；其余三文件无 BOM + 全 LF（与本批前一致） |
| 与冻结快照的差异范围 | 逐文件 diff | 仅上述 5 个文件 + `src/EtgMultiplayerUdpTransport.cs`（R07）有本批 hunk，无其它漂移 |

### 遇到的问题

1. **`src/EtgMultiplayerSteamSocketsTransport.cs` 的 BOM 漂移**：R05 的"`edit` 保留 BOM"实验只能证明"带 BOM 时不剥"，
   不能证明"一定不剥"；本批对全 `src/` 做了一次针对冻结快照的 BOM/CRLF 漂移扫描，发现只有这一个文件掉过 BOM，
   已用字节级写入补回（现 BOM + 全 LF，74340 B / 1409 行）。此后每批都做同样的扫描。
2. **`-41 (k_EResultIgnored)` 不是通用"丢弃"**：它只对不可靠投递意味着"按设计丢掉"；可靠通道收到它说明消息
   根本没进队列，必须仍是 `Failed`。A34 专门钉住这个分档，防止以后把 `Dropped` 放宽到所有投递档。
3. **短包闸门前移会改变可观测行为**：`pkt.Length < 5` 以前由 `ChannelIdOf` 兜底归 `Control` 后照发，现在在
   `TrySendTo` 直接拒绝并计 `sendInvalidPackets`。语义上更严（少发一类本就不合法的包），但**没有**任何调用点
   依赖"短包也能发出去"——这点只能靠代码复核，无运行时证据。

### 诚实边界

- A34/A35 跑的是**假件**：`FakeBridgeExports` 按 `steamclientpublic.h` 的常量发出真实数值，但"真 SDK 在这些
  场景下确实返回这些数值"仍未被运行时验证（需要双账号真连接）。
- 产品级效果只到"返回值能被看见、能被分账"：除检查点分片外，`SendTo` 的调用点仍不消费返回值（"发了就算"），
  `WouldBlock` 的重试责任仍在调用方 ⇒ 本批只保证"不误记为失败、不推进 cursor"，不保证不丢包。
- 无端到端证据：`SendsDropped` / `LastSdkSendResult` 只有夹具读数。

### 下一步计划

1. **R07**（与 R06 同批，见下节）。
2. **R08/R09**（细则 §9/§10）：收包 lane/token/长度/准入校验、`SetReceiveBatchLimit` 允许 0、双预算、
   deferred 再授权、SDK 时钟对钟并接入 `profileClock`。

## R07 UDP 非零 offset 发正确子段（审查 R07 / 细则 §8）✅

### 完成内容

1. **`UdpTransport.TrySend` 的 offset 语义**：`src/EtgMultiplayerUdpTransport.cs:190-199` 在 `client.Send` 前加
   子段提取——`byte[] payload = buffer; if (offset != 0) { payload = new byte[count]; Buffer.BlockCopy(buffer, offset, payload, 0, count); }`
   然后 `client.Send(payload, count, peer.endpoint);`。`UdpClient.Send` 只有"整包"入口，旧代码在 `offset != 0` 时
   会把 `buffer` 的前 `count` 字节发出去（长度对、内容错，且校验全"看起来正常"）；`offset == 0`（当前所有调用点）
   保持原零拷贝路径。
2. **环回实测（真 socket，不是假件）**：`tests/R12ContractTests.cs` 新增 U-06 段（约 :208-272）与四个 helper
   （`LegacyOffsetSend` / `SameBytes` / `WaitForPacket` / `Describe`，插在 `Run` 前 :68-105）：两端 `TryBind(18390, 16)`
   / `TryBind(18370, 16)` 环回，`framed = {10,11,20,21}`，断言
   ① `offset = 2, count = 2` ⇒ 对端收到 `[20,21]`；② `offset = 0` ⇒ 收到整包 `{10,11,20,21}`；
   ③ `offset = 3, count = 1` ⇒ 只收到 `[21]`；④ 发送后立刻改写源数组 ⇒ 到达内容不变（复制语义）；
   ⑤ 负 offset / 越界子段（`offset = 2, count = 5`）/ 负 count ⇒ 三次 `InvalidPacket` 且
   `SendsInvalidPackets == before + 3`、`SendsSent == 4`；⑥ 被拒的三次调用在 150 ms 内没有任何包到达。
   反例见证：`LegacyOffsetSend` 复刻"从数组开头取 `count` 字节"的旧行为，日志里必须打印
   `PASS legacy: the whole-array send entry point ignores the offset and ships [10,11] instead of [20,21]`
   ——证明上面的断言确实有判别力（换成旧实现就会失败）。

### 修改文件

| 文件 | 字节 | 行数 | sha256 前 16 |
| --- | --- | --- | --- |
| `src/EtgMultiplayerUdpTransport.cs` | 13619 | 210 | `7f98913dbf1590e4` |
| `tests/R12ContractTests.cs` | 19197 | 301 | `2c07fc24761c5620` |

### 验证结果

| 验证项 | 命令 | 读数 |
| --- | --- | --- |
| R12 契约套件（U-01..U-06，真 UDP 环回） | `tests\test_r12_contracts.ps1 -CandidateManifest build\candidates\r8-bb5a24bfb226-p79-1df5cc.json` | `R12_RESULT infra=PASS candidate=r8-bb5a24bfb226-p79-1df5cc protocol=79 recovery=6 failures=0`，exit 0，run=`build/next-round/r12-contracts-20260928-131834-955` |
| U-06 断言读数 | 同上 `r12-contract.log` | 13 行全 PASS，含 `(got count=2 bytes=20 21)`、`offset = 0 still ships the whole array in order (got count=4 bytes=10 11 20 21)`、`(got count=1 bytes=21)`、三次 `InvalidPacket`、`nothing arrives for the refused calls` |
| `result.json` 边界读数 | 同上 | `socketBoundaryLeaks=0`、`directSocketCalls=0`、`contractFailures=0`、`productResult=NOT_RUN`、`provenance=profile:r8-bb5a24bfb226-p79-1df5cc.json` |
| 插件编译 | `& build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`，exit 0，**0 个 `error CS`** |

### 遇到的问题

1. **R12 runner 的候选门是硬门**：`tests/test_r12_contracts.ps1` 在 `-CandidateManifest` 缺省时要求
   `build/EtgMultiplayerMod.dll` 的 SHA256 恰为冻结基线 `0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73`
   且 `build/manifests/round-manifest-20260913-002403.csv` 里 kind=product-source 每条相符，否则直接抛
   `Unknown candidate: supply -CandidateManifest for a non-frozen product`。本批源码已改 ⇒ 用既有工具
   `& build/make_candidate.ps1 -Note '<说明>'` 出 profile `build/candidates/r8-bb5a24bfb226-p79-1df5cc.json`
   （419 个输入，protocol/recovery 从产品源码读出：79 / 6），再以 `-CandidateManifest` 传入。**今后跑 R12
   必须先出 profile 或回到基线。**
2. **编译错误 `error CS0246: 未能找到类型或命名空间名称"SocketError"`**：R12 的夹具编译源里没有
   `using System.Net.Sockets;`，`TryBind(int, out int, out SocketError, out string)` 需要全限定名 ⇒
   改成 `System.Net.Sockets.SocketError bindError;`（`tests/R12ContractTests.cs:218`）后编译通过。
3. 改测试源会**作废已出的 profile**（profile 逐条重算 `tests/*.cs` 的 hash）⇒ 每次改完测试都要重新
   `make_candidate.ps1` 再跑 R12。

### 诚实边界

- `LegacyOffsetSend` 是**测试内**复刻的反例实现，不是真产品旧代码；它证明"断言能抓住从下标 0 拷贝的回归"，
  **不**证明产品旧代码曾经发错子段（旧产品根本没有 `offset != 0` 的调用点）。
- 现网所有 UDP 调用点传 `offset = 0` ⇒ 生产路径仍是零拷贝；`offset != 0` 分支只有测试覆盖。
- 仍是单机环回（`127.0.0.1`），不是 Steam 通道；UDP 侧与 Sockets 侧无关。

### 下一步计划

1. **R08/R09**（细则 §9/§10）：`ReceivedPacket` 增 `connectionToken` / `lane`；native 批次逐槽校验
   （token/身份/长度/准入）；`SetReceiveBatchLimit` 允许 0；`PumpReceive` 的 attempts / nativeRemaining / processed
   三预算与 native 消费/attempt/handler 预算分离；deferred 队列出队前再授权；SDK 当前时钟对钟
   （`EgmNet_GetLocalTimestamp`）并接入 `profileClock`。
2. 之后才是原方案 P2.4/P2.5 与 P3/P4/P5。

---

## R08/R09 收包归属校验、接收预算与 SDK 时钟接入（审查 R08/R09 / 细则 §9–§10）✅

### 完成内容

**R08 —— native 批次逐槽归属校验（细则 §9.2）**

- `src/EtgMultiplayerSteamSocketsTransport.cs` 的 `Receive(out ReceivedPacket packet)` 逐槽按下述条件验收，
  全部满足才算可用：`truncated == 0`、`copied > 0`、`copied <= MaxDatagramBytes`、`copied == size`、
  `lane >= 0 && lane < laneCount`、`byNative.TryGetValue(connection)` 命中、`!record.Released`、
  `!record.CloseIssued`、`record.State == StateConnected`、`(record.Outbound || record.Accepted)`、
  `connectionUserData > 0 && (ulong)connectionUserData == record.Token`。
  不合格槽只做 `ReceiveRefused++` 后 `continue`（不误计 `ReceiveTruncated`，它只对 `truncated != 0` 计数）；
  合格槽才写 `item.peer` / `item.connectionToken` / `item.lane` / `item.receivedAt`。旧实现依赖的
  `PeerOf(uint connection)` 已删除（无调用点）。
- `messagesReceived` 从 native 读回后**立即**计入 `ReceiveMessagesReceived`（物理消费与交付分账）；
  `messagesReleased != messagesReceived` 视为传输故障 —— `OwnershipMismatches++` 且 `SetTransportFatal`，
  不再只是计数后继续。
- 暂存包交付前用 `IsCurrentStagedPacket(packet)` 复核当前归属（记录仍在、未 `CloseIssued`、
  `StateConnected`、已准入、`record.Token == packet.connectionToken`），不过 ⇒ `ReceiveRefused++` 并返回
  `Rejected`（消耗本轮 attempt，不能靠它绕过预算）。
- `SetReceiveBatchLimit(int limit)` 改为 `Math.Max(0, Math.Min(ReceiveBatchSlots, limit))`，允许真 0；
  `Receive` 入口顺序固定为：`disposed`/`transportFatal` ⇒ `Fatal`；有暂存 ⇒ 先尝试交付；
  `receiveBatchLimit <= 0` ⇒ `Empty`（不碰 native）；无 pollGroup ⇒ `ReceiveRefused++` + `Fatal`。

**R08 —— mod 侧三预算与 deferred 再授权（细则 §9.5）**

- `src/EtgMultiplayerMod.cs` `PumpReceive()` 现在把三种额度分开：`processed`（已交给处理的报文）、
  `attempts`（每轮 Receive/排出尝试，含 deferred 排出与 Rejected）、`nativeRemaining`（还能从 native
  物理读多少条）。deferred 排出同样消耗 `attempts`（所以无效 deferred 不能绕过条数上限），但**不**扣
  `nativeRemaining`。
- Sockets 分支读前 `SetReceiveBatchLimit(min(nativeRemaining, StagingCapacity - StagedCount))`，记
  `beforeRead = ReceiveMessagesReceived`，读后按 `ReceiveMessagesReceived` 的差量扣 `nativeRemaining`
  （`nativeRemaining -= Math.Min(nativeRemaining, Math.Max(0, consumed))`）；`nativeRemaining <= 0` 且无暂存
  时直接退出循环。
- 新增 `private bool SteamInboundStillAuthorized(PeerHandle from, byte[] data)`：非 Steam 恒真；Sockets 走
  `SteamIdOfPeer` + `SteamPacketAuthorized`，失败计入 `pumpUnattributed` / `steamUnexpectedPeers`。立即处理
  路径与 deferred 排出路径都用它替换原先内联的 Steam 授权块 —— deferred 入队时授权过不代表排出时仍成立
  （peer 可能已离场或被移出名册）。
- 测试假件配套：`tests/steam-sockets/FakeBridgeExports.cs` 的 `ReceiveMessages` 逐槽写
  `slot.connectionUserData = byHandle.TryGetValue(message.Connection, out owner) ? owner.UserData : 0L`
  （原为恒 0，等于让产品侧无法区分连接归属）。

**R09 —— SDK 当前时钟对钟并接入 `profileClock`（细则 §10.3）**

- `src/EtgMultiplayerSteamSocketsTransport.cs` 新增 `TryAnchorReceiveClock()`：用本地 `clock()` 在
  `EgmNet_GetLocalTimestamp` 调用前后夹逼采样，成功时
  `receiveClockOffsetSeconds = (before + after) * 0.5 - sdkNow / 1000000.0`，`receiveClockAnchored = true`，
  `TimestampAnchors++`；失败条件为 native 非 OK、`sdkNow <= 0`、`after < before`，采样跨度超过
  `MaxReceiveClockSampleSeconds`（0.25s）时计 `TimestampWideSamples++` 并判失败。
- `ReceiveTimestamp(long usec)`：`usec <= 0` 或对钟失败 ⇒ `TimestampMissing++` 并回退本地 `clock()`；
  否则 `seconds = usec / 1e6 + offset`，若 `seconds > now + 0.5` 则 `TimestampFuture++` 并夹回本地钟。
  诊断字段扩为 `public long TimestampAnchors, TimestampMissing, TimestampFuture, TimestampWideSamples;`。
- `src/EtgMultiplayerSteamTransport.cs:42-46` 的构造点把注入时钟从 `Time.realtimeSinceStartup` 换成
  `delegate { return profileClock.Elapsed.TotalSeconds; }` —— 麦克风钟与 `ProfileSeconds` 同源。
- `src/EtgMultiplayerMod.cs` 新增 `private long PacketReceivedTicks(ReceivedPacket packet, long fallback)`：
  非 Steam 或 `steamSocketsTransport == null` 或 NaN/Infinity ⇒ `fallback`；否则
  `(long)(Math.Min(value, now) * Stopwatch.Frequency)`，`now = profileClock.Elapsed.TotalSeconds`。
  `PumpReceive` 立即路径对每条合法包算一次 `receivedTicks`，三处接线：
  ① deferred 入队 `deferredReceivedTicks.Enqueue(receivedTicks)`；②
  `pendingDatagramQueueDelay = Math.Max(0.0, ProfileSeconds(profileClock.ElapsedTicks - receivedTicks))`
  （此前恒写 0，等于把原生批次内的排队时间从延迟统计里删掉）；③ `ProfileDatagram(data, handlerStartTicks, receivedTicks)`
  （处理耗时从 `handlerStartTicks` 起算，`receivedAt → appliedAt` 才包含批次排队）。deferred 排出路径同样
  用 `ProfileSeconds(bufferedStart - bufferedReceived)` 与 `ProfileDatagram(buffered, bufferedStart, bufferedReceived)`。
  UDP 路径的 clock 仍是 Unity 实时钟，未做任何未换算的混用。

**测试**

- `tests/steam-sockets/AdapterTests.cs`：A11 末尾改为 `Assert.Equal(3L, transport.ReceiveRefused, ...)`（物理
  消费但不可用的槽都计拒绝，`ReceiveTruncated` 仍为 2）；A12 拆成三个独立假件分别验证「无 pollGroup ⇒ Fatal」、
  「native 失败 ⇒ Fatal + `BridgeErrors` + `LastError`」、「`messagesReleased != messagesReceived` ⇒ Fatal、
  `OwnershipMismatches == 1`、`HasFatalError` 且后续不再调 native」；A22 改为 0 额度契约；A24 按 R09 配对采样
  整段重写。
- `tests/steam-sockets/ReviewFixTests.cs` 新增三个用例并注册进 `All()`：
  - **A36**（`review-R08`）混排批：准入并连上的入站连接 + 仍停在 `Connecting` 的未准入入站 + 一条偷用别人 token 的
    出站连接，同批四条槽。断言只有合法那条被交付、`packet.lane == 1`、
    `packet.connectionToken == (ulong)realToken`、`packet.peer == peer`、`MessagesReceived == 1`、
    `ReceiveRefused == 3`、`ReceiveTruncated == 0`、`ReceiveMessagesReceived == 4`、`OwnershipMismatches == 0`。
  - **A37**（`review-R08`）8 条非法 lane 包整批：`Rejected`、`packet == null`、`ReceiveCalls == 1`、
    `ReceiveMessagesReceived == 8`、`ReceiveRefused == 8`、`MessagesReceived/MessagesDelivered == 0`；
    再 `SetReceiveBatchLimit(2)` 推 8 条坏包，断言 `fake.LastSlotCount == 2`（调用方额度被尊重）且计数到 10/10。
  - **A38**（`review-R08`）暂存包的选择性作废：两条连接推 3 条（A×2、B×1），首次 `Receive` 交付 A 的第一条、
    `StagedCount == 2`；`transport.Close(first, LocalClose)` 后断言 `fake.CloseCheckedCalls == 1`、
    `fake.Find(firstConn.Handle) == null`、`!IsPeerConnected(first)`、`StagedCount == 1`（只作废自己的）、
    `ReceiveRefused == 0`；再 `Receive` 交付 B 的包、`StagedCount == 0`、`MessagesDelivered == 2`、
    `ReceiveMessagesReceived` 仍为 3。
- A24 重写后的验收读数即细则 §10.4 场景：本地 100s + SDK 10s ⇒ 首包 SDK 5s 得 `receivedAt ≈ 95.0`、
  `TimestampAnchors == 1`、`fake.GetLocalTimestampCalls == 1`；本地推进 0.1s、SDK 10.1s、包 usec 10.1s ⇒
  `receivedAt ≈ 100.1`（不是 105.1）且锚点/采样次数仍为 1；`usec = 0` ⇒ 回退本地钟 + `TimestampMissing == 1`；
  SDK 20s 的包 ⇒ `TimestampFuture == 1` 且被夹到本地钟。

### 修改文件

| 文件 | 字节 | 行数 | sha256 前 16 |
| --- | --- | --- | --- |
| `src/EtgMultiplayerSteamSocketsTransport.cs` | 81610 | 1513 | `835ee990905eaf2e` |
| `src/EtgMultiplayerMod.cs` | 417381 | 6858 | `708ced3440a2d98d` |
| `src/EtgMultiplayerSteamTransport.cs` | 27917 | 535 | `0dbe466843c0c58a` |
| `tests/steam-sockets/AdapterTests.cs` | 81281 | 1248 | `5ccdc912570fe19d` |
| `tests/steam-sockets/ReviewFixTests.cs` | 47283 | 719 | `8c91a1f185e0225d` |
| `tests/steam-sockets/FakeBridgeExports.cs` | 54742 | 1079 | `57c051d49095d842` |

### 验证结果

| 验证项 | 命令 | 读数 |
| --- | --- | --- |
| Adapter 套件（最终证据） | `tests\test_steam_sockets.ps1 -Mode Adapter -CandidateSources <6 个产品源>` | `SUMMARY scope=product-sockets-adapter pass=38 fail=0 blocked=0`，`STEAM_SOCKETS_EXIT 0`，run=`build/next-round/steam-sockets-20260928-134625-608-145ef8b7`（35 → 38 = A36/A37/A38） |
| Adapter 套件（BOM 修正前） | 同上 | `pass=38 fail=0`，run=`build/next-round/steam-sockets-20260928-134350-537-542af42d` |
| Native 套件 | `tests\test_steam_sockets.ps1 -Mode Native -CandidateSources <6 个产品源> -BridgePath native\steamnet_bridge\build\x64\Release\etgm_steamnet_bridge.dll` | `pass=10 fail=0 blocked=0`，`STEAM_SOCKETS_EXIT 0`，run=`build/next-round/steam-sockets-20260928-134443-006-7c351c7a`；N01 `buildId=2026092801 exports=27 dtos=29 abiVersion=4`；N10 显式失败 `code=-3 ... steam_api64.dll not found in the process or next to the game executable` |
| R12 契约套件 | `build\make_candidate.ps1 -Note "R08/R09 receive ownership, receive budgets and SDK clock anchoring"` → `tests\test_r12_contracts.ps1 -CandidateManifest build\candidates\r8-634cf1d0c345-p79-0a6d98.json` | `CANDIDATE r8-634cf1d0c345-p79-0a6d98 inputs=419`；`R12_RESUME_GUARD control_missed=0 reasons=0`；`R12_RESULT infra=PASS protocol=79 recovery=6 failures=0`，run=`build/next-round/r12-contracts-20260928-134441-709` |
| 插件编译 | `& build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`，exit 0，**0 个 `error CS`**（仅历史 CS0169/CS0649/CS0414 警告） |

### 遇到的问题

1. **首跑两例失败**（run=`build/next-round/steam-sockets-20260928-134213-240-50b58834`）：
   - `FAIL A36 … expected=3 actual=2`：假件是在 `ReceiveMessages` 取货时才读 `Conn.UserData`，而原用例在
     `PushMessage` 之后立刻把被污染的 `UserData` 还原 ⇒ 那一槽其实合法。改为「另一条连接偷用别人的 token」
     构造非法槽，不再在合法连接上做临时污染。
   - `FAIL A38 … expected=Rejected actual=Empty`：`transport.Close()` ⇒ `CloseRecord` ⇒ checked close 成功后
     **立即 `Release(record)`**，而 `Release` 会重建 `pendingPackets` 只丢弃属于该 peer 的暂存包
     （`src/EtgMultiplayerSteamSocketsTransport.cs:1352-1373`）⇒ 关闭后暂存已空，`IsCurrentStagedPacket` 的
     false 分支在当前公开 API 下不可达（保留为纵深防御）。用例改为验证「选择性作废：只丢自己的暂存包，
     别的 peer 照常交付」。
2. **C# 5 定值分析**：`Receive` 的逐槽块里 `PeerRecord record;` 必须写成 `PeerRecord record = null;`，
   否则 `bool usable = … && byNative.TryGetValue(…, out record) && …` 会因为 bool 变量截断定值保证而报
   `error CS0165: 使用了未赋值的局部变量"record"`（`src/EtgMultiplayerSteamSocketsTransport.cs:709-711`）。
3. **假件/夹具 API 陷阱**：`FakeBridge.Payload(int size, byte seed)` 第二参是 `byte`，传循环变量要 `(byte)i`；
   `ReceivedPacket` 没有 `data` 字段，长度用 `packet.Length`、缓冲用 `packet.buffer`。
4. **编码**：`tests/steam-sockets/*.cs` 的约定是**无 BOM + LF**；本批中途用 Python `utf-8-sig` 写回给
   `ReviewFixTests.cs` 误加了 BOM，已剥离（内容未变、字节数 47286 → 47283），并在剥离后重跑 Adapter 取最终证据。

### 诚实边界

- **mod 侧（`src/EtgMultiplayerMod.cs`）的三预算、deferred 再授权与 `PacketReceivedTicks` 没有离线运行证据**：
  它依赖 UnityEngine/Assembly-CSharp，离线夹具编不进来，本批只有 `build_and_run.ps1 -BuildOnly` 的编译通过
   + 逐条对照细则 §9.5/§10.3 的代码评审。A36/A37/A38 覆盖的是 adapter 侧契约，不是 `PumpReceive` 的帧内行为。
- A37 只证明「调用方额度被尊重、坏包不交付」，未在真实游戏帧里复现「一帧 1000 个超限包」的硬上限场景；
  `MaxDatagramsPerFrame` 的真实 CPU 影响仍未测。
- R09 的对钟只在离线夹具中验证（A24）；真实双机 Sockets 通道下的 `receivedAt` 精度未测。
- 冻结的 159 文件快照与 `native/steamnet_bridge` 的 ABI=4 产物未变（本批没有 native/头文件改动）。

### 下一步计划

1. **P2.4 收包复制与释放**（原方案 §6.6/§8.2/§8.3）：收包预算部分已由本批 R08 覆盖，落地时合并记录；
   余下是 native 消息释放路径与真运行时验证。
2. **P2.5 双账号握手与恢复**（原方案 §6.4/§6.5/§7.1/§7.3）：需要真运行时 / 第二账号，本机只有 480 独立宿主。
3. 之后 P3/P4/P5（正式 opcode / 背压 / 公平调度 / credit / Legacy 清理）。

---

## P2.5 连接尝试记录、回调间隔顺延与关闭顺序（方案 §6.4/§6.5/§6.6/§7.1/§7.3/§7.4）✅（离线）

### 完成内容

1. **§6.4 拆开始/完成 + §6.5 责任迁移**：删掉桥里的全局布尔 `steamSocketsAttemptRecovering` / `…AttemptPeer` /
   `…AttemptHasPeer` / `…AttemptDeadline`，改用 `SteamConnectFlow`（`src/EtgMultiplayerSteamConnectFlow.cs`，
   本批之前就已存在但全仓无人引用）作为唯一事实来源：
   - `StartSteamClientConnect`：`HasActiveAttempt` ⇒ 拒绝（"a Steam connect attempt is already in flight."）；
     `Begin(host, operation, recovering)` 拿尝试号 → `BeginConnect` → 失败 `Fail(attempt,"connect-refused")`；
     成功 `RecordPeer(attempt, pending, Time.realtimeSinceStartup)` 记句柄与 deadline。
   - `HandleSteamSocketsEvent`：事件归属 = 尝试号代次过滤 + `TryGetPeer` 句柄相等；终态分支用
     `IsRecovery(steamSocketsAttempt)` 决定恢复/首连，`FailSteamConnectAttempt` 首行统一 `Fail(attempt, reason)`
     （创建失败、超时、握手前被拒都作废当前尝试）。
   - `CompleteSteamClientBinding`：**完成一次闸门** `CompleteOnce`（迟到的/重复的 Connected 只记日志返回），
     `recovering = completed.Recovering`（不再读全局），其余业务顺序未动。
   - `TickSteamConnectTimeout`：`TryExpire(now)` —— 没有句柄的尝试没有 deadline，不会被判超时。
2. **§7.1 不重复 ConnectP2P**：`TickSteamReconnect` 首行改为「有在途尝试就等它（超时由事件泵处理）」；
   重连计数复位仍只在 `src/EtgMultiplayerSteamLobby.cs:856-865 NoteBaselineInstalled()`（拿到有效句柄**不**复位）。
3. **§6.6 发送前查连接**：新增 `PeerSendable(PeerHandle)`（`src/EtgMultiplayerMod.cs:5989`），
   用在客户端 `BroadcastPacket`（`:6001`）、主机 peers 循环（`:6006`，与既有 `assignedSlot > 0 && lastRx < PeerTimeout`
   合取）、`TickParticipantHello`（`src/EtgMultiplayerIdentity.cs:238`，守卫放在 `helloTimer -= dt` **之前**，
   被跳过的那拍不动计时器）。后端不是 `ISteamPeerTransport` 时返回 true ⇒ UDP/Legacy 行为不变。
4. **§7.3(c) 被踢/被封不再自动加回**：`RemovedMask = 0x8u | 0x10u`（`src/EtgMultiplayerSteamBridge.cs:1363`）；
   自身成员被 Kicked/Banned ⇒ 提示 + `LeaveSteamLobby("removed-from-lobby")`（`:1386`），不进 Suspended 退避；
   普通 Left/Disconnected 仍走 `NoteSessionFailure("own-lobby-membership-lost")` 的既有自动重连。
5. **§7.3(d) 地图加载 ≠ 掉线**：`SteamCallbackStallSeconds = 0.5`（`:101`）+
   `steamLastFlowAt/steamCallbackGaps/steamWorstCallbackGapSeconds/steamTimeoutGraceUntil`（`:121-126`）；
   `TickSteamSocketsFlow` 在 `PumpEvents()` **之前**测回调间隔，`gap > 0.5s` ⇒ 记 gap 数/最坏值并顺延连接超时判定
   （`:467-483`，顺延量钳到 `SteamSocketsConnectTimeoutSeconds`）；`TickSteamConnectTimeout` 里
   `now < steamTimeoutGraceUntil` 直接返回（`:513`）。**只记账 + 顺延超时，绝不据此断开连接。**
6. **§7.4 关闭顺序**：第 2 步——主机离场前 `SetLobbyJoinable(steamLobbyId, false)`（`:1688`）；
   第 7 步——`LeaveSteamLobby` 把 `LeaveLobby`（`:1694`）与 `CloseSteamTransportSessions()`（`:1697`）
   拆成两个独立 `try/catch`，`UninstallSteamBridge` 里 `UninstallSteamSocketsBackend()` 与
   `steamTransport.Dispose()` 也各自隔离（失败只写 `steamError`，不跳过后续清理）。
   `CloseSteamTransportSessions` 与 `UninstallSteamBridge` 都 `steamSocketsFlow.Clear()` + `steamTimeoutGraceUntil = 0d`，
   但**保留**最近的 `steamSocketsAttempt` 编号，让迟到事件继续被代次闸门丢掉。
7. **诊断**：`:sockAtt=` 改成读 flow（`:2116`），新增 `:sockGap=<次数>/<最坏秒>s`（`:2118`）。
8. **新用例文件** `tests/steam-sockets/ConnectFlowTests.cs`（A39–A43）直接断言状态机；接线：
   `tests/test_steam_sockets.ps1` 的 Adapter 清单加 `ConnectFlowTests.cs` + 产品源
   `src\EtgMultiplayerSteamConnectFlow.cs`；`tests/steam-sockets/TestSupport.cs` 的 HarnessProgram Adapter 分支
   反射追加 `ConnectFlowTests`。

### 修改文件（字节 | 行数 | sha256 前 16）

| 文件 | 字节 | 行数 | sha256（前 16） |
| --- | --- | --- | --- |
| `src/EtgMultiplayerSteamBridge.cs` | 130262 | 2366 | `db9afd8f58a8f39c` |
| `src/EtgMultiplayerMod.cs` | 418019 | 6869 | `5393542fe5b750f9` |
| `src/EtgMultiplayerIdentity.cs` | 27552 | 541 | `4d2c490bd2fbb3c2` |
| `src/EtgMultiplayerSteamConnectFlow.cs` | 8519 | 207 | `e3c210e01c837f0e`（既有，本批起被编译与断言） |
| `tests/steam-sockets/ConnectFlowTests.cs` | 16354 | 247 | `1c942a6bcffb7066`（新增） |
| `tests/steam-sockets/TestSupport.cs` | 9527 | 178 | `7997711e2b462036` |
| `tests/test_steam_sockets.ps1` | 9908 | 167 | `9683fc663f23c1aa` |

### 验证结果

| 门 | 结果 | 证据 |
| --- | --- | --- |
| Adapter 套件 | pass=43 fail=0 blocked=0 | `build/next-round/steam-sockets-20260928-142534-180-cf13952f`（38→43 = A39–A43） |
| Native 套件 | pass=10 fail=0 | `build/next-round/steam-sockets-20260928-142606-050-7207043a`（N01 `buildId=2026092801 exports=27 abiVersion=4`） |
| R12 契约 | `infra=PASS candidate=r8-6cf53f287b7d-p79-8a3c46 protocol=79 recovery=6 failures=0` | `build/next-round/r12-contracts-20260928-142622-733` |
| 候选 profile | `CANDIDATE r8-6cf53f287b7d-p79-8a3c46 inputs=419` | `build/candidates/r8-6cf53f287b7d-p79-8a3c46.json` |
| 编译 | BUILD-OK NOT-DEPLOYED | `build_and_run.ps1 -BuildOnly` |

### 遇到的问题

1. **CS0165**：完成闸门里 `string completeError;` 在 `steamSocketsFlow == null || !CompleteOnce(…, out completeError)`
   的短路路径下未赋值 ⇒ 必须是 `string completeError = "";`。
2. **夹具/C# 5 限制**：本夹具的 `Assert` 只有 `True/Equal/Throws`（没有 `False`），且 `out _` 是 C# 7 语法 ⇒
   用例里 26 处 `Assert.False(x, "…")` 改写为 `Assert.True(!x, "…")`，2 处 `out _` 改为具名局部变量。
3. **用例自身断言写错**：A42 曾断言 `RejectedCompletions == 2`，而该用例从不调 `CompleteOnce`（实际 0）⇒
   改为断言 `PeerRecordedCount == 1`（仍然证明 `Clear()` 保留计数）。
4. **`.ps1` 必须字节级改写**（本批踩了两次）：
   - 第一次用「latin1 逐字节 + 插入中文注释」写回，中文被截成单字节 ⇒ PowerShell 报
     `Missing argument in parameter list`（文件其余字节未动，BOM 一直在）。
   - 第二次修回来时锚点覆盖到 `$manifest` 行，把 Adapter 分支的 `}` 一起吃掉了 ⇒ 报
     `Missing closing '}'`。最终用 UTF-8 `TextEncoder` + 显式 `\r\n` 重写该分支，并与最近一次 runner
     快照（`build/next-round/steam-sockets-20260928-121724-310-7b3435ab/runner.ps1`）做**行差分**核对：
     差异只剩 Adapter 清单这一段，括号深度扫描回到 0，`Parser::ParseFile` OK。
   - 教训：`.ps1` 改动后不要只看「有没有报错」，要做「与干净快照的行差分 + 括号深度扫描 + ParseFile」三件套。
5. **`Copy-Item` 保留源文件 mtime** ⇒ runner 快照的修改时间等于源 `.ps1` 的修改时间，「按 mtime 找最新快照」不可靠；
   本批改用行差分定位。

### 诚实边界

- **P2 的运行时退出条件仍未达成**：方案要求「双账号可正常握手与恢复；T01-T14/T20-T22/T26 通过」。
  本机只有一个 Steam 账号 + AppID=480 独立宿主（副号无 EtG 许可证），**本批没有任何真实 Steam P2P 证据**：
  完成的是代码齐备 + 离线夹具断言 + 编译通过。
- `src/EtgMultiplayerSteamBridge.cs` / `src/EtgMultiplayerMod.cs` / `src/EtgMultiplayerIdentity.cs` 的改动依赖
  UnityEngine/Assembly-CSharp，离线夹具编不进来 ⇒ **没有离线运行证据**；A39–A43 只覆盖
  `SteamConnectFlow` 状态机本身（它正是本批从「无人引用的死代码」变成唯一事实来源的那个类型）。
- 未在真机观测的点：§7.4 第 2 步里 `SetLobbyJoinable` 写失败的降级；`TickParticipantHello` 被跳过的拍；
  `:sockGap` 的读数（离线夹具不跑桥）；被踢事件在真 Steam 房间里的 `m_rgfChatMemberStateChange` 位组合。
- 本批未改 native/头文件，ABI 仍为 4（`buildId=2026092801`，exports=27，DLL 与 stamp 未变）。

### 下一步计划

1. **P3/P4**：正式 opcode policy、4 lane、`SendResult` 背压、fair scheduling、per-peer baseline/checkpoint、credit。
2. **P5**：Legacy 清理与最终四端回归（需双账号环境；届时 P2 的运行时门一并补测）。

## P3（一）全 opcode 策略定版与表驱动发送边界（方案 §9.3/§9.5/§9.6）✅

### 完成内容

1. **策略表覆盖全部声明 opcode**：129 行（唯一例外是信封 `MsgWorldEnvelope=0x0F`，它必须在 `InnerTypeOf` 之前被剥掉），`TransportPolicySource.Planned` 归零。
   61 个「迁移前靠 `LiveChannelFor` 的 Event 兜底」的 opcode 逐条审计后定版：**20 → State（`UnreliableNoDelay`）、17 → Control（`ReliableNoNagle`）、24 维持 Event**；
   另有 6 条原 `Planned` 一并定版（`*Request` → Control、模板目录/金币基线 → Bulk）。
2. **判据落文档**：`docs/SteamNetworkingSockets迁移策略审计_2026-09-28.md` 按 §9.3 五问（是否完整快照 / 是否含一次性事件 / 谁拥有重试 / 丢失后靠什么修复 / 依赖哪种应用确认）
   把 61 条分成 State(20)/Control(17)/Event(24) 三张表逐条列出，并给出 6 条原 `Planned` 的定版依据。
   文档里显式记下一次**核对推翻审计稿**：`0x74 MsgRoomState` 曾有「src 内未见周期重发」的结论，实测 `src/EtgMultiplayerRooms.cs:539-553` 主机每 `0.35f` 按 128 房间/块全表重发（`++roomStateSequence`）⇒ 归 State 成立。
3. **差异逐条钉住**：`tests/test_opcode_reachability.ps1` 的 `$expectedDeltas` 由 15 → **52**（新增 Control 17、State 20），gate 双向核对（登记了却没有该 delta、或有 delta 未登记，都判失败）；
   另加 P3 覆盖门：每个声明值都必须有行（信封除外），否则 `policy-coverage` 计入 `reasons`。
4. **发送边界改为表驱动**：`src/EtgMultiplayerMod.cs` 发送前解析一次 `InnerTypeOf` → 查一次表；未命中（未知/非法 opcode）⇒ `sendUnknownOpcodes++` + 限频日志（首条 / 每 500）+ `return SendResult.InvalidPacket`；
   命中 ⇒ `policy.Channel/Delivery` 取自该行。删除旧的 `TransportPolicyFor(byte[])` 兜底推导；`ChannelIdOf` 折到同一张表上（只喂 `NotePeerTrace`/`NotePeerDatagramDecoded` 诊断，不参与发送决策）。
   两个诊断 dump 加 `:unknown`/`sendUnknown=` 读数（`src/EtgMultiplayerMod.cs` 的紧凑 dump 与 LINK-EXPIRED dump）。
5. **测试**：A44 重写 —— ①代表行与审计结论一致（四种通道各一条 + 审计定版的 `0x22/0x9E/0x74/0x50/0xAD`）；②未入表必须失败（含信封 `0x0F`、`0xFF`、`0x00`）；
   ③反射读私有 `Table` 全表扫描（≥129 行、无重复、严格升序、`Lane == LaneOf(Channel)`、逐通道投递合法、`SteamSocketsSendFlags.For` 不抛、**不允许 `Planned` 残留**）；④兼容档 `LiveChannelFor` 的迁移前分类被钉住（`§9.1`：旧后端的 channel 索引不能在这里被"顺手修正"）。

### 修改文件

| 文件 | 字节 | 行数 | sha256 前 16 |
| --- | --- | --- | --- |
| `src/EtgMultiplayerMod.cs` | 419881 | 6893 | `bb44d743d6e88096` |
| `src/EtgMultiplayerTransportPolicy.cs` | 29583 | 357 | `4b9aa42b59c9c6c8` |
| `tests/test_opcode_reachability.ps1` | 44227 | 805 | `cb2dfeab1f45f464` |
| `tests/steam-sockets/ReviewFixTests.cs` | 56089 | 830 | `96b7c0091ce01a64` |
| `docs/SteamNetworkingSockets迁移策略审计_2026-09-28.md` | 27966 | 130 | `7add337ad78f4664` |

> 备份：`build/next-round/p3-policy-rows/EtgMultiplayerTransportPolicy.cs.before`、`build/next-round/p3-opcode-audit/EtgMultiplayerTransportPolicy.cs.before`、`build/next-round/p3-opcode-audit/table-before-planned-flip.txt`。

### 验证结果

| 门 | 结果 | 证据 |
| --- | --- | --- |
| 可达性 + 策略门 | `rows=129 audited=129 planned=0 deltas=52 live=Control:15/State:5/Bulk:4/Event:fallback liveRows=24 reasons=0`；`COVERAGE declared=130 classified=129 unclassified=1`（未分类=信封）；`GATE_EXIT=0` | `tests/test_opcode_reachability.ps1`（本轮 stdout） |
| Adapter 夹具 | **44/44** pass，`STEAM_SOCKETS_EXIT 0` | `build/next-round/steam-sockets-20260928-151107-675-1f6e6c5c` |
| Native 桥 | **10/10** pass | `build/next-round/steam-sockets-20260928-151121-002-a4bb2d80` |
| 插件编译 | `BUILD-OK NOT-DEPLOYED` | `build_and_run.ps1 -BuildOnly` |
| 契约 R12 | `infra=PASS protocol=79 recovery=6 failures=0` | `build/next-round/r12-contracts-20260928-151127-734`，候选 `r8-66a2258a12b7-p79-843acd`（inputs=419） |

### 遇到的问题

1. **gate 的 delta 清单必须与表同步**：改表后不更新 `$expectedDeltas` 会直接失败（本轮 15 → 52，逐条手工核对 lane 归属）。
2. **A44 升序断言的 eager 求值坑**：`Assert.True(i == 0 || entry.Opcode > table[i-1].Opcode, "… follows 0x" + table[i-1].Opcode…)` 在 `i==0` 时**先求值消息** ⇒ `IndexOutOfRangeException: 索引超出了数组界限。`
   （失败证据：`build/next-round/steam-sockets-20260928-151013-842-c5756a07`）。改为 `if (i > 0)` 守卫后 44/44。
3. 行尾注释列原被同步到第 107 列，已归一到第 **105** 列（与既有行一致）。
4. gate 注释里一度写成不存在的文档名 `SteamNetworkingSockets-P3-opcode-policy-audit.md`，已改回真实文件名；`.ps1` 每次改完仍要字节级归一为 **BOM + CRLF** 再 `Parser::ParseFile`（本轮 `PARSE_ERRORS=0`）。

### 诚实边界

- `Planned` 归零**只是记账**：`TransportPolicySource.Planned` 在 `src/` 里没有任何运行时读取点（只被本表写入 + A44 断言 + gate 文本分析），所以这行状态不代表行为变化。
- 表驱动的「未知 opcode ⇒ `InvalidPacket`」没有真机运行证据：`src/EtgMultiplayerMod.cs` 依赖 UnityEngine/Assembly-CSharp，离线只能到编译通过 + A44 对表本身断言。
- 审计结论的依据是**源码读出的周期/变化重发**（逐条记在审计文档里），不是真机丢包实验；周期读数（如 0.35s 房间表、0.12s 部件表）取自现有计时器常量，真机节奏仍待 P5 四端回归核对。
- **P3 未收尾**：方案 §8.4「deferred 与新流量」还差 per-peer 配额/终止升级、被丢弃可靠包的反馈计数、接收 staging 纳入 `FrameWorkGovernor`、bulk 硬上限时停发 —— 见下一步。

### 下一步计划

1. **P3 剩余（§8.4）**：Q6 per-peer 配额与终止升级、Q7 接收溢出/广播闸丢弃可靠包的反馈与计数、接收 staging 纳入 governor、硬上限时停止加 bulk。
2. **P4**：per-peer baseline/checkpoint、credit 窗口、减少重复运输重试。

## P3（二）§8.4 收包宽容度、per-peer 背压与「不得静默丢不可恢复事务」（方案 §8.4）✅（离线）

### 完成内容

1. **可丢判据单一来源**：`src/EtgMultiplayerTransportPolicy.cs:139` 新增 `internal static bool IsLossTolerant(byte opcode)`——`TryGet` 未命中返回 `false`，命中则 `src/EtgMultiplayerTransportPolicy.cs:143 return row.Delivery == DeliveryKind.UnreliableNoDelay;`。即"可丢"= State 快照/心跳这类**有下一份覆盖或周期重发**的消息；`Reliable` 档与**没有策略行**的 opcode 一律不可丢（SDK 不补发，应用层重试才是兜底）。
2. **对端收不下变成可见状态**：`src/EtgMultiplayerSteamSocketsTransport.cs` 新增 `private const double PeerCongestionHoldSeconds = 0.25;`（:67）、`PeerRecord.WouldBlockStreak`/`LastWouldBlockSeconds`（:126-127）与 `internal bool IsPeerCongested(PeerHandle peer)`（:493-499，带 0.25s 滞后恢复）；`TrySend` 的 Sent 分支清零 streak（:985），WouldBlock 分支 `++streak` 并记时刻（:991-992）。
3. **发送边界暂停 Bulk**：`src/EtgMultiplayerMod.cs` 的 `TrySendTo` 在解析出策略行之后、`activeTransport.TrySend` 之前加闸（:5954-5970）：目标连接拥堵且 `policy.Channel == ChannelId.Bulk` ⇒ `sendBulkPaused++` + 限频日志 + `return SendResult.WouldBlock`。**不是丢弃**：调用方（检查点游标、基线 outbox、mesh 队列）稍后重试且游标不推进；Control/State/Event 不受影响。
4. **本地丢「不可丢」数据报 = 可见 + 逐连接升级**：`Peer.untoleratedDrops`（`src/EtgMultiplayerMod.cs:241`）、全局 `untoleratedDrops/untoleratedDropEscalations`（:629）与 `UntoleratedDropLimit = 32`（:632）；`private void NoteUntoleratedDrop(Peer peer, byte opcode, string where)`（:6065-6088）每次丢弃计量（首条/每 16 条日志），同一连接累计到 32 ⇒ **主机**先 `TryHoldLobbySeat`、失败才 `DropConnection(peer.handle, peer, "reliable-overflow")`（复用 R05 超时清理语义，**不**用 `HandlePeerLeaveRequest`）；**客户端** `steamLobby.NoteSessionFailure("reliable-overflow")` 走既有退避重连并重新握手/重开基线；任何一侧都**不切 UDP/Legacy**。两个呼叫点：接收 backlog 溢出（:4807-4816）与广播闸跳过「仍活着但 `!PeerSendable`」的对端（:6110-6116）。
5. **§8.4 其余条款读码核实**：`IsBudgetExemptDatagram`（:4560-4577）把 State/Goop/控制相邻家庭排除在 deferred backlog 之外（超软预算时立即处理，不排在 bulk 后面）；接收 staging **已**在 governor 相位内（:1390 `workGovernor.Enter(FrameWorkGovernor.PhaseReceive, …)` / :1392 `Exit`，相位份额 0.30ms）；同 lane 保序与 State latest-wins 未改；信用窗口归 P4。
6. **测试**：`tests/steam-sockets/ReviewFixTests.cs` 注册 A45/A46（:52-55）——A45 钉拥堵状态机（WouldBlock ⇒ 拥堵、0.25s 内保持、越过后解除、下一次成功发送立刻清零、`default(PeerHandle)` 永不拥堵），A46 钉代表行 + 反射全表断言 `IsLossTolerant(op)` ⇔ `Delivery == UnreliableNoDelay`。
7. **dump**：紧凑行 `:untolDrop…/esc…:bulkPaused…`（:6800-6802），详报 `sendBulkPaused=`/`untolDrop=`/`untolEsc=`（:6948-6949）。

### 修改文件

| 文件 | 字节 | 行 | sha256（前16） |
| --- | --- | --- | --- |
| `src/EtgMultiplayerMod.cs` | 426892 | 6981 | `fe0fdaa2ade98373` |
| `src/EtgMultiplayerTransportPolicy.cs` | 30715 | 372 | `6a80626990fb7f63` |
| `src/EtgMultiplayerSteamSocketsTransport.cs` | 83989 | 1541 | `181b7ed1ccea23ac` |
| `tests/steam-sockets/ReviewFixTests.cs` | 62586 | 927 | `7947751213dfb039` |

> 以上是本批当时的读数；其中三个文件在 P4 批又被改动，最新读数见下方 P4 章。

### 验证结果

| 门 | 结果 | 证据 |
| --- | --- | --- |
| 可达性 + 策略门 | `rows=129 audited=129 planned=0 deltas=52 live=Control:15/State:5/Bulk:4/Event:fallback liveRows=24 reasons=0`；`COVERAGE declared=130 classified=129 unclassified=1`；`GATE_EXIT=0` | `tests/test_opcode_reachability.ps1` |
| Adapter 夹具 | **46/46** pass，`STEAM_SOCKETS_EXIT 0` | `build/next-round/steam-sockets-20260928-152403-244-4a662663`（44→46 = A45/A46） |
| Native 桥 | **10/10** pass | `build/next-round/steam-sockets-20260928-152445-684-ed87c711`（N01 `buildId=2026092801 sdkHeaderId=SteamworksSDK165:013/004 exports=27 dtos=29 abiVersion=4`） |
| 插件编译 | `BUILD-OK NOT-DEPLOYED` | `build_and_run.ps1 -BuildOnly`（0 个 `error CS`） |
| 契约 R12 | `infra=PASS protocol=79 recovery=6 failures=0` | `build/next-round/r12-contracts-20260928-152505-964`，候选 `r8-1a678f67242b-p79-eec65b`（inputs=419） |

### 遇到的问题

1. A44 首跑 `IndexOutOfRangeException`（失败证据 `build/next-round/steam-sockets-20260928-151013-842-c5756a07`）：`Assert.True` 的**消息参数会 eager 求值**，`table[i-1]` 在 `i==0` 时越界。教训：`Assert` 只有 `True`/`Equal`/`Throws`，断言里不要做无守卫的数组访问。
2. `edit` 工具会把 `.ps1` 写成 noBOM+LF ⇒ 每次改完必须字节级归一为 **BOM+CRLF** 再 `Parser::ParseFile`（本轮 44227 B/805 行，`PARSE_ERRORS=0`）。
3. `build/make_candidate.ps1` 的输出在 PowerShell 里经 `Select-String` 会得到 null；直接按打印出的候选 id 拼 `build/candidates/<id>.json` 传给 R12 的 `-CandidateManifest`。

### 诚实边界

- `src/EtgMultiplayerMod.cs` 的三条路径（Bulk 暂停闸、`NoteUntoleratedDrop` 升级分支、两处计数）**没有离线运行证据**：该文件依赖 UnityEngine/Assembly-CSharp，离线只能到「编译通过 + A45/A46 对判据与状态机的断言」。
- `UntoleratedDropLimit = 32` 与 `PeerCongestionHoldSeconds = 0.25s` 是**可调起点，不是测量值**；P5 真实四端要按 `untolDrop/untolEsc/bulkPaused` 读数校准。
- per-peer **字节配额 / 速率限制尚未实现**：目前只做到「拥堵时暂停新 Bulk」与「丢弃累计到阈值后升级」，没有对持续超额的连接限速。
- 接收 staging 只是被 governor **记账**（`PhaseReceive` 相位），deferred FIFO 的字节预算没有交给 governor 统一分配。
- 运行时四端门未过（本机无双账号环境）：`BroadcastPacket` 闸与升级路径从未被真机触发。

### 下一步计划

1. **P4**：per-peer baseline/checkpoint（独立 cursor/credit/inflight）、应用接收信用、减少重复运输重试。
2. **P5**：Legacy 清理与最终四端回归（届时一并补 P2/P3 的运行时门）。

## P4 per-peer 基线传输、接收信用与重复运输重试（方案 §10）✅（离线）

本批对应方案 §10.1–§10.5 与 §15 的 P4 退出条件（"accepted/installed/committed 分层正确，慢端不拖其他端"）。分四件落地：每连接实时读数 → 每 peer 本地待提交字节账 → per-peer 基线传输与接收信用 → 重复运输重试抑制。

### 完成内容

**件一：每连接实时读数（§10.2 约束②，`src/EtgMultiplayerSteamSocketsTransport.cs`）**

- 常量：`PeerStatsIntervalSeconds = 1.0`（稳态 ~1Hz，禁止每包调用）、`PeerQueueTimePauseUsec = 100000`、`PeerQueueTimeResumeUsec = 50000`、`PeerPendingReliablePauseBytes = 131072`、`PeerPendingReliableResumeBytes = 65536`、`StatsLaneCapacity = 8`。
- `statsScratch`（`EgmNetConnectionStats`）复用同一个结构体，`PumpEvents()` 尾部调用 `RefreshPeerQueueStats()` 遍历连接，超过 1s 才 `PollQueueStats`。
- queue time **必须取逐 lane 最大值**：本 vendored SDK 在多 lane 连接上连接级 `m_usecQueueTime` 不可信（`steamnetworkingtypes.h:796-797`、`native/steamnet_bridge/include/etgm_steamnet_bridge.h:630`），bridge 已把逐 lane 值复制到 DTO（`native/steamnet_bridge/src/etgm_steamnet_bridge.cpp:3135`）；`lanesReported == 0` 时退回连接级。
- 拥堵判定带滞后（>100ms 或 pending reliable >128KiB ⇒ 暂停；<50ms 且 <64KiB ⇒ 恢复；中间保持），并与 `WouldBlock` 0.25s 保持窗取并；`PeerStatsPolls/PeerStatsFailures/PeerStatsCongestedSamples` 计数；读不到（`native != OK`、`exists==0`、`realtimeOk==0`）⇒ **保留原状**且不算 bridge 故障（NoConnection 是合法拆除读数）。
- 新增 `internal bool TryGetPeerQueueStats(PeerHandle, out int queueTimeUsec, out long pendingReliableBytes, out long sentUnackedReliableBytes)`。
- 假件 `tests/steam-sockets/FakeBridgeExports.cs` 实现 `EgmNet_GetConnectionStats`（可脚本化逐 lane queue time / pending 字节 / `exists` / `realtimeOk` / `MaybeFail` / 尺寸闸门）。
- 用例 **A47**（1Hz 采样、逐 lane 最大值、滞后带、pending reliable 也算慢端、与 WouldBlock 取并、未知句柄中性）与 **A48**（`realtimeOk=0`/`exists=0` 是合法读数、`BridgeErrors==0`、读不到时保留暂停、暂停只由调用方执行 ⇒ Control 仍 `Sent`、结构体尺寸不足 ⇒ `EGMT_ERR_BUFFER_TOO_SMALL` + `StatsSizeRejections`）。

**件二：每 peer 本地待提交字节账（§10.2 约束①，`src/EtgMultiplayerWorkScheduler.cs`）**

- 常量 `PeerPendingPauseBytes = 131072`、`PeerPendingResumeBytes = 65536`、`PeerPendingHardCapBytes = 262144`。本 vendored SDK **没有** `m_cbSendBufferSize`，所以"还压着多少字节没交给运行时"只能由本地记账。
- 数组按 `WorkStreamPeers`(8) 索引（与 stream 表同源 = 业务侧 `assignedSlot`）：`peerPendingBytes/peerPendingSinceSeconds/peerPendingPaused/peerPendingPeakBytes/peerPendingRefusals/peerPendingReleases` + `peerPendingIndexViolations/peerPendingReleaseViolations`。
- API：`TryNotePeerPendingBytes(int peer, int bytes, double nowSeconds)`（越界 ⇒ indexViolations；超硬上限 ⇒ refusals 且拒绝；首笔记 since）、`ReleasePeerPendingBytes(int peer, int bytes)`（clamp 到 0 并计 releaseViolations）、`PeerPendingBytes/PeerPendingAgeMs/PeerPendingPaused/PeerPendingAtHardCap/PeerPendingPeakBytes/PeerPendingRefusals/PeerPendingReleases(int)`，滞后在 `UpdatePeerPendingLatch`。
- `src/EtgMultiplayerMod.cs` 的 Bulk 闸把"SDK 侧拥堵"与"本地账暂停"合并：`bool pausedBySdk = congestionProbe != null && congestionProbe.IsPeerCongested(to);` + `bool pausedByLocal = PeerLocalBulkPaused(to);` ⇒ 任一为真即 `sendBulkPaused++`（本地一侧另计 `sendBulkPausedLocal`）+ 限频日志 `BULK PAUSED by peer congestion: … sdk=0/1 local=0/1` + `return SendResult.WouldBlock`；新 helper `private bool PeerLocalBulkPaused(PeerHandle to)`（:6066-6075）。
- 用例 **A49**：常量值、空账中性、128KiB 边界、年龄从第一笔起算、滞后带、排空后归零、多还 clamp + violations、250KiB 硬上限（到 262144 收下、再 1 字节拒）、peer 间独立、越界索引中性。

**件三：per-peer 基线传输与接收信用（§10.3/§10.4）**

- **新文件** `src/EtgMultiplayerBaselineTransfer.cs`（Unity-free，`internal sealed class BaselineTransferTracker`）：快照只切一次、**不可变**并由所有 transfer 共享，per peer 的是**游标**；`TryOpen` 先做形态校验（null/空列表/含 null 或空片 ⇒ `MalformedOpens`），已有 transfer 只在 `floorEpoch` 变了或**已挂起/已完成超 30s**时才被替换（`Superseded`，触发 `ExpiredRetires`），否则 `RefusedByCredit` —— 这条拒绝**就是**接收信用（每 peer 同时一份未安装快照）；开账时先 `governor.TryNotePeerPendingBytes`（失败 ⇒ `RefusedByPeerCap`）再 `governor.TryBeginBulkTransfer`（失败 ⇒ 回滚 per-peer 字节 + `RefusedByWindow`）。
- `NoteAccepted` 只推进**该 peer** 游标并释放该片字节（第 1 层）+ 归还全局 bulk 窗口；`NoteWouldBlock` 不推进不删除；`NoteNotConnected` 挂起（保留第 2 层窗口，等恢复重切）；`NoteFailed` 直接放弃；`NoteApplied` 只有 transferId 匹配才退休（不匹配 ⇒ `StaleApplied`）；`Expire` 退休"发完但 30s 未被确认"的 transfer（第 2 层窗口释放）。
- `src/EtgMultiplayerGoopBaseline.cs`：删除全局 `Queue<byte[]> goopBaselineOutbox` 与 `GoopBaselineStreamPeer`，改为 `BaselineTransfers()` 惰性构造 + `OpenBaselineTransfers(Peer requester, uint baselineId, int floorEpoch, List<byte[]> datagrams)`（requester 非空只开该 peer，否则遍历 `peers` 跳过无效/不可发；统一用 `Time.realtimeSinceStartup` 这一个时钟）；`TickGoopBaselineOutbox()` 改为逐 stream peer：`Peek` 非 `Send` ⇒ 清等待并跳过；`floorEpoch != myFloor` ⇒ `goopBaselineFloorBarrier++` + 放弃（§10.4 屏障）；`TryReserveWorkFor` 失败 ⇒ `NoteStreamDeferred`；`TrySendWorldPacketToPeer` 返回 `Sent|BufferConsumed` 才 `NoteAccepted`，`WouldBlock` ⇒ `NoteWouldBlock`，`NotConnected` ⇒ `NoteNotConnected` + `goopBaselineTransfersSuspended++`，其它 ⇒ `NoteFailed` + `goopBaselineOutboxDropped++`；每 peer 预算 8 条共用、慢端只卡自己。
- `HandleGoopBaselineApplied(byte[] packet, PeerHandle from)`：**只有聚合 hash 校验通过**才 `baselineTransfers.NoteApplied(BaselineStreamPeer(reporter), baselineId)` + `goopBaselineRetiredReports++` ⇒ 第 2 层预算按"对端已安装"释放，而不是按"已发出"。`HandleWorldPacket` 因此带上发送者（`src/EtgMultiplayerMod.cs:4913` 签名、:5020 分派、`src/EtgMultiplayerSession.cs:232` 调用点、`src/EtgMultiplayerWorld.cs:609` 信封分支）。
- 新增 `src/EtgMultiplayerWorld.cs` 的 `private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle target)`（wrap 为 null ⇒ `worldPacketsDroppedNoSession++` + `NotConnected`，否则 `TrySendTo`）—— 原来只有 `void SendWorldPacket`，结果被吞掉，无法做 per-peer 游标。
- 接收侧 floor/transfer 屏障（**不改线格式**）：`HandleGoopChunk`/`HandleGoopBaselineEnd` 发现 `clientGoopBaselineFloor != myFloor` ⇒ `goopBaselineFloorBarrier++` + 清 parts/id/chunks/hash + `RequestGoopReplay("baseline-floor")`（该字段此前只写不读）。
- dump 追加 `:tref/:tsus/:tret/:tfb`。
- 用例 **A50**（游标只在接受时推进、慢端不拖别的 peer、两层释放、`StaleApplied`、同楼层二次开账被信用拒、换楼层可替换、30s 退休边界、`AbandonAll` 归零）与 **A51**（四类形态错误、硬上限、窗口拒绝后的回滚、信用拒绝、挂起后可重开且不重复计信用）。

**件四：重复运输重试（§10.5）**

- 新增 Unity-free `CheckpointRetryPolicy`（`src/EtgMultiplayerBaselineTransfer.cs`，`RepeatPassIntervalSeconds = 3.0`）：`!socketsBackend || !connectionHealthy` ⇒ 允许重复整趟；否则只在距上趟完成 ≥ 3s 时放行（兜住丢回执）。
- `src/EtgMultiplayerCheckpointTransfer.cs`：`CheckpointSender` 加 `passes/passCompletedAt`；`SendCheckpointChunks` 在"已完整交出一趟且游标回到 0"时按策略抑制（`checkpointSenderPassSuppressed++`），检查点是 `Bulk/Reliable` ⇒ 同一连接内的丢包由 SDK 重传，整趟重发属于方案允许删除的"被证明重复的同连接运输重传"（接收端还要为每个重复片逐字节复验）。
- 新计数器 `checkpointSenderPasses/checkpointSenderPassSuppressed`，接入紧凑 dump（`:ckptPass…/sup…`）与详报（`ckptPass=` / `ckptPassSuppressed=`）。
- 用例 **A52**：常量、非 Sockets 后端两种情形立刻允许、Sockets + 健康连接在间隔前抑制/到达间隔放行、Sockets + 回压不等待间隔。

### 修改文件

| 文件 | 字节 | 行 | sha256（前16） |
| --- | --- | --- | --- |
| `src/EtgMultiplayerSteamSocketsTransport.cs` | 92541 | 1660 | `4483570e2309409a` |
| `src/EtgMultiplayerWorkScheduler.cs` | 56738 | 1178 | `07cbcc7420c1680e` |
| `src/EtgMultiplayerBaselineTransfer.cs`（新增） | 15869 | 371 | `3cc455b7a24f7537` |
| `src/EtgMultiplayerGoopBaseline.cs` | 85234 | 1441 | `ffb64c0386620a7d` |
| `src/EtgMultiplayerWorld.cs` | 85114 | 1347 | `6507d4c252b18d0d` |
| `src/EtgMultiplayerMod.cs` | 428811 | 7005 | `dcb704635d81668e` |
| `src/EtgMultiplayerCheckpointTransfer.cs` | 24468 | 465 | `989aa61dbd6c73b0` |
| `src/EtgMultiplayerSession.cs` | 54993 | 1046 | `617b1188bf8f4470` |
| `tests/steam-sockets/ReviewFixTests.cs` | 96994 | 1401 | `fc9455c814b527fa` |
| `tests/steam-sockets/FakeBridgeExports.cs` | 58725 | 1147 | `417fd0b3ff5c5c32` |
| `tests/test_opcode_reachability.ps1` | 44251 | 804 | `8ecd7a525fc918c6` |

> Adapter 套件的 `-CandidateSources` 本批扩到 **9 个产品源**（原 6 个 + `src/EtgMultiplayerWorkScheduler.cs` + `src/EtgMultiplayerBaselineTransfer.cs` + `src/EtgMultiplayerTransportPolicy.cs` 已在列）。

### 验证结果

| 门 | 结果 | 证据 |
| --- | --- | --- |
| Adapter 夹具（分批累计） | 48/48 → 49/49 → 51/51 → **52/52**，`STEAM_SOCKETS_EXIT 0` | `steam-sockets-20260928-154806-478-3cd49eae`（件一 = A47/A48）、`steam-sockets-20260928-155304-903-8f770216`（件二 = A49）、`steam-sockets-20260928-161833-112-8191ce31`（件三 = A50/A51）、`steam-sockets-20260928-162758-094-e9dbbba1`（件四 = A52） |
| Native 桥 | **10/10** pass，`STEAM_SOCKETS_EXIT 0` | `steam-sockets-20260928-161943-594-289a0def`、`steam-sockets-20260928-162810-750-6d6bd221`（N01 `buildId=2026092801 sdkHeaderId=SteamworksSDK165:013/004 exports=27 dtos=29 abiVersion=4`） |
| 可达性 + 策略门 | `rows=129 audited=129 planned=0 deltas=52 live=Control:15/State:5/Bulk:4/Event:fallback liveRows=24 reasons=0`；`COVERAGE declared=130 classified=129 unclassified=1`；`GATE_EXIT=0` | `tests/test_opcode_reachability.ps1`（本批 stdout，`build/next-round/p4-transfer/native-gate-a52.log`） |
| 插件编译 | `BUILD-OK NOT-DEPLOYED` | `build_and_run.ps1 -BuildOnly`（`build/next-round/p4-transfer/buildonly-a52.log`） |
| 契约 R12 | `infra=PASS protocol=79 recovery=6 failures=0` | 件三 `build/next-round/r12-contracts-20260928-162145-075`（候选 `r8-ebba595d6e4c-p79-de972c` inputs=420）、件四 `build/next-round/r12-contracts-20260928-162833-647`（候选 `r8-a23d611c4c2b-p79-fffce1` inputs=420） |

### 遇到的问题

1. **编译错（已修）**：
   - `src/EtgMultiplayerGoopBaseline.cs(237,21)/(405,31): error CS1501: OpenBaselineTransfers 方法没有任何重载采用 5 个参数` —— 时钟改在 tracker 内部取，调用点降为 4 参。
   - `src/EtgMultiplayerMod.cs(5020,101): error CS0103: 当前上下文中不存在名称"from"` 与 `src/EtgMultiplayerWorld.cs(609,17): error CS1501: HandleWorldPacket 方法没有任何重载采用 1 个参数` —— `HandleWorldPacket` 原先只有 `byte[] data`，为把发送者带到 `NoteApplied` 而整链带上 `PeerHandle`（Mod 签名 + 分派 + Session 调用点 + World 信封分支）。
   - 件一首跑 `build/next-round/steam-sockets-20260928-154722-466-62e1afae`：`tests/steam-sockets/FakeBridgeExports.cs(737-739): error CS0266: 无法将类型"long"隐式转换为"int"`（DTO 的字节字段是 `int`）+ `src/EtgMultiplayerSteamSocketsTransport.cs(577-580): error CS1648/CS0192`（`readonly` 结构体字段既不能整体 `ref` 也不能改成员）⇒ 去 `readonly`。
   - 件二首跑 `build/next-round/steam-sockets-20260928-155236-554-56ce2b80`：测试里把 `ReleasePeerPendingBytes` 写成 3 参（`error CS1501`）⇒ 该 API 只有 `(int peer, int bytes)`。
2. **`edit` 锚点事故**：用 `public long BulkPendingBytes { … }` + `BulkPendingPeak { … }` 两行当锚点却只写回一行，误删 `BulkPendingPeak` 访问器（`src/EtgMultiplayerWorkScheduler.cs:835` 附近），随后已修回。教训：`old_string` 必须整段照抄，`new_string` 必须包含 old 的全部内容。
3. **行尾漂移（记录，不影响语义）**：`src/EtgMultiplayerWorld.cs` 的冻结快照是 BOM+CRLF 但含 **4 行孤立 LF**（`build/next-round/sns-review-20260928-100437/src/EtgMultiplayerWorld.cs` :330/:331/:335/:336 的 `|| type == …` 白名单续行），当前文件为 1347 CRLF / 0 LF；这 4 行**不在字符串字面量内**，C# 语义无差异。其余 P4 触碰的文件编码与冻结快照一致（`src/EtgMultiplayerGoopBaseline.cs`、`src/EtgMultiplayerCheckpointTransfer.cs` = noBOM+LF；`src/EtgMultiplayerMod.cs`、`src/EtgMultiplayerSteamSocketsTransport.cs`、`src/EtgMultiplayerWorkScheduler.cs`、`src/EtgMultiplayerSession.cs` = BOM+LF；`tests/steam-sockets/*.cs` = noBOM+LF；`.ps1` = BOM+CRLF）。
4. **PowerShell 5.1 坑**：`@( … )` 末项带尾逗号是解析错误（`Missing expression after ','`）；`Tee-Object` 没有 `-Encoding`；门脚本用 `Write-Host` 输出，`| Out-File` 抓不到（需抓进程 stdout）；`-match '^CANDIDATE (\S+) …'` 在含空格的路径上会被截断。

### 诚实边界

- **goop 基线与 mod 发送路径没有离线运行证据**：`src/EtgMultiplayerGoopBaseline.cs` / `src/EtgMultiplayerMod.cs` / `src/EtgMultiplayerWorld.cs` / `src/EtgMultiplayerSession.cs` / `src/EtgMultiplayerCheckpointTransfer.cs` 依赖 UnityEngine/Assembly-CSharp，离线只能到「编译通过」；行为证据来自 Unity-free 的 `BaselineTransferTracker`（A50/A51）与 `CheckpointRetryPolicy`（A52）+ 逐条对照方案条款。
- **接收信用是整份快照级、不是 per-chunk 字节信用**：一个 peer 同时只有一份未安装 transfer，靠 `MsgGoopBaselineApplied` 的安装回执（且必须 hash 校验通过）退休，30s 未被确认才由 `Expire` 释放；要做真正的 per-chunk credit 必须改线格式并按 §11.4 升级 `WireProtocol.Revision=79`，本轮明确不做 —— 真机若显示需要则另批处理。
- **被抑制的重复整趟有一处未测时序**：抑制判据依赖 `IsPeerCongested`（0.25s WouldBlock 保持窗 + 1Hz 逐 lane queue time / pending reliable 读数），这个"健康"是启发式；若回执与连接同时丢失，最坏情况由 3s 安全间隔兜住，端到端时序未离线验证。
- **阈值是起点值**：`PeerPendingPauseBytes=131072`/`ResumeBytes=65536`/`HardCapBytes=262144`、`PeerQueueTimePauseUsec=100000`/`ResumeUsec=50000`、`RepeatPassIntervalSeconds=3.0`、`UnconfirmedRetireSeconds=30.0` 都取自方案给的可调起点，需要 P5 真实四端按 `bulkPaused/bulkPausedLocal/ckptPass/ckptPassSuppressed/tref/tsus/tret/tfb` 读数校准。
- **运行时四端门未过**：本机没有双账号环境（副号无 EtG 许可证，只有 AppID=480 独立宿主），Sockets 会话流程从未在运行时被触发；"慢端不拖其他端"的结论目前只由 A50 在夹具层证明。

### 下一步计划

1. **P5**：Legacy 清理（方案 §15.1 清单：`SendP2PPacket`/`ReadP2PPacket`/`IsP2PPacketAvailable`/`AcceptP2PSessionWithUser`/`CloseP2PSessionWithUser`/`GetP2PSessionState`/`AllowP2PPacketRelay`/`P2PSessionRequest_t`/`P2PSessionConnectFail_t`/`SteamP2PTransport`/`SteamTransportPolicy.ReliableMode`）+ 完整真实四端回归 + 弱网指标，并用真实读数校准 P3/P4 的起点阈值。
2. 最终报告要列明：真正修好的 R 项、证据目录/run 名、台账位置、以及**未通过的集成门**（P2 运行时双账号门、P3/P4 四端门）。

## P5 Legacy 清理与完整真实四端回归（方案 §15.1/§14.4）⛔ 阻塞（本机不可完成）

### 完成内容（本机可达部分）

1. **Legacy 触点穷尽清单**（逐行全扫，不是 `grep` 工具的窗口输出 —— 工具在单文件命中多时会截断，`src/EtgMultiplayerSteamTransport.cs:469` 的真发送点在工具输出里就缺席）：
   - `src/EtgMultiplayerSteamTransport.cs`：`private SteamP2PTransport steamTransport;` :24、`new SteamP2PTransport()` :55、`private sealed class SteamP2PTransport : ITransport` :107、**`SteamNetworking.SendP2PPacket(...)` :469**、`SteamNetworking.IsP2PPacketAvailable(...)` :149/:347、`SteamNetworking.AcceptP2PSessionWithUser(...)` :166、`SteamNetworking.CloseP2PSessionWithUser(...)` :180/:375/:495、`SteamNetworking.GetP2PSessionState(...)` :271（`P2PSessionState_t` :270）、`SteamNetworking.ReadP2PPacket(...)` :373/:386、`EP2PSend` :465-466、`SteamTransportPolicy.ReliableMode` :61/:523、说明注释 :12-14/:21/:262/:305。
   - `src/EtgMultiplayerSteamBridge.cs`：`Callback<P2PSessionRequest_t> steamSessionRequest` :55、`Callback<P2PSessionConnectFail_t> steamSessionFail` :56、两者注册 :820-821（**只在 Legacy 分支**）、`steamProbeTransport` 字段 :82 与 `new SteamP2PTransport()` :2292、`OnSteamP2PSessionRequest` :1955、`OnSteamP2PSessionConnectFail` :1981（内含 `CloseP2PSessionWithUser` :1991 与 `steamTransport.NotePeerFailed` :1992）、`AllowP2PPacketRelay(true)` :824、`SteamTransportPolicy.ReliableMode` 日志 :1235、`ProbeSendPolicy`（读 `SteamTransportPolicy.ReliabilityFor`）:2275-2278。
   - `src/EtgMultiplayerSteamLobby.cs`：`public static bool ReliableMode;` :359、`ReliabilityFor` :374（:376 读开关）、`SteamReliability` :344/:374/:376。
   - `src/EtgMultiplayerMod.cs`：只有注释 :383/:4756/:6023/:6030，无 Legacy 调用。
   - 测试侧（§15.1 允许这些名字继续存在，但删除批次要同步改）：`tests/R13ContractTests.cs:356`（`NoteSessionFailure("P2PSessionConnectFail_t")`）、:484/:488/:491/:493/:494（`SteamTransportPolicy.ReliableMode` 显式可逆切换）；`tests/SteamAvailabilityTests.cs:36-38`（P2P 结构体桩）、:77（`AllowP2PPacketRelay` 桩）、:110-111（回调字段）、:150-152（处理器）；`tests/test_r13_contracts.ps1:130-134`（要求 bridge 注册两个 P2P 回调）、:246-249（要求 steam adapter 发布 `ReadP2PPacket` 的真实 sender）。
2. **守卫核实：Legacy 只能显式选择、失败不静默降级**（全部为读码事实）：
   - 开关只有一处：`src/EtgMultiplayerMod.cs:397 private static SteamBackendKind requestedSteamBackend = SteamBackendKind.LegacyP2P;`；全仓写入点只有 CLI 解析 `:1283`（`sockets`）与 `:1288`（`p2p`/`legacy`），未知值只告警并保持原值（`:1290-1294`）⇒ 运行期没有任何“失败就换后端”的赋值。
   - `src/EtgMultiplayerSteamTransport.cs:29-41` 的 Sockets 分支在 bridge/context 未就绪时只记日志并返回（注释：不假装 Listening/Connected，也不在失败时退回 Legacy（计划 4.2））；`SelectedSteamTransportInstance()` `:66-71` 是唯一“后端 → 实例”映射。
   - Sockets 装载路径不注册 `P2PSessionRequest_t`/`P2PSessionConnectFail_t`，也不调 `AllowP2PPacketRelay`（`src/EtgMultiplayerSteamBridge.cs:811-825`）；`OpenSteamTransport` 的 Sockets 分支在 :1203 提前返回，Legacy 代码（含 :1234-1235 的 `mode=` 日志）都在其后 ⇒ 该日志不会出现在 Sockets 会话里。能力串单点来源 `SteamTransportCapabilities.For(SelectedSteamBackendKind())`（`src/EtgMultiplayerMod.cs:404-409`），`sns1`/`p2p1` 定义在 `src/EtgMultiplayerTransport.cs:138-167`。
   - 既有离线用例已钉双向隔离：`tests/R13ContractTests.cs:229-238`（sns1 客户端把 p2p1 房间拒成单独的 `metadata-transport` 原因）、`tests/SteamDirectoryTests.cs:216-227`（Legacy 客户端看不到 sns1 房间，`Authorize` 也拒绝）。
3. **本批代码改动（P5 预备，未删任何 Legacy 代码、未改默认后端）**：`TickSteamProbe` 的 `p2p` 阶段在 Sockets 后端下跳过 Legacy 自环探针，并显式登记跳过读数（`src/EtgMultiplayerSteamBridge.cs:2216-2229`）：`if (SelectedSteamBackendKind() == SteamBackendKind.Sockets) RegisterSteamProbe("p2p-self", "skipped:sockets-backend"); else ProbeSelfP2P();`。理由：`ProbeSelfP2P()`/`ProbeSendPolicy()`/`steamProbeTransport` 是唯一在 Sockets 模式仍会执行 Legacy P2P 代码的路径（其余 Legacy 触点都在 `SelectedSteamBackendKind()` 分支之内）；跳过时读数不静默缺失（阶段机照常推进到 `join-missing`，报告里能看到“为什么没有 p2p 读数”）。

### 修改文件（字节 | 行 | sha256 前 16）

| 文件 | 字节 | 行 | sha256 前 16 |
| --- | --- | --- | --- |
| `src/EtgMultiplayerSteamBridge.cs` | 130821 | 2371 | `4bb8a70c2b7844a9` |

编码核对（字节级）：BOM=true、CRLF=0、LF=2371（与该文件既有约定一致：BOM + 全 LF）。

### 验证结果（本批五门，全绿）

| 门 | 结果 | 证据 |
| --- | --- | --- |
| `build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED` | 无 `error CS` |
| Adapter | 52/52 `STEAM_SOCKETS_EXIT 0` | `build/next-round/steam-sockets-20260928-163830-401-8753038a` |
| Native | 10/10 `STEAM_SOCKETS_EXIT 0` | `build/next-round/steam-sockets-20260928-163808-321-9c11b200`（N01 `buildId=2026092801 exports=27 dtos=29 abiVersion=4`） |
| 可达性/策略门 | `rows=129 audited=129 planned=0 deltas=52 reasons=0`、`classified=129 unclassified=1`、`GATE_EXIT=0` | 本批复跑 |
| 候选 + R12 契约 | `CANDIDATE r8-1846bf588336-p79-adf40d inputs=420`；`infra=PASS protocol=79 recovery=6 failures=0` | `build/next-round/r12-contracts-20260928-163839-281` |

### 遇到的问题

1. **`grep` 工具的命中列表会截断**：`SteamNetworking.SendP2PPacket` 的唯一真调用点 `src/EtgMultiplayerSteamTransport.cs:469` 没有出现在工具输出里（只列了三处注释），差点让清单漏掉真发送点 ⇒ 穷尽清单改用逐行全扫（或对命中数做复核）。
2. **夹具源清单两个坑**：① `src/EtgMultiplayerCheckpointTransfer.cs` 依赖 `UnityEngine`/`Peer`/`FloorDescriptor`，不能进离线 `-CandidateSources`（`error CS0246` 五条）；② `src/EtgMultiplayerSteamConnectFlow.cs` 已由 runner 自带（`009-*`），再手传一次就会出现两份同名文件（`error CS0101: 命名空间“EtgMultiplayer”已经包含了“SteamConnectFlow”的定义`）。正确清单 = 8 个产品源：Transport / SteamSocketsTransport / TransportPolicy / SteamSocketsNative / Protocol / ReliableStream / WorkScheduler / BaselineTransfer（run 目录内共 18 个编译源 = 9 夹具 + 1 runner 自带 + 8）。
3. **PowerShell 里 `$_` 不要穿双引号外壳**：本轮的 `.Line 不是 cmdlet` 报错就是 shell 先吃掉了 `$_` ⇒ 用 JS eval 传 argv，或改用单引号。

### 诚实边界

- **P5 未完成**：方案 §15.1 的“从产品 src 移除 Legacy”与 §14.4 的完整真实四端回归、弱网指标，都要求双账号真实环境；本机副号无 EtG 许可证（家庭共享/购买已被否决），只有 AppID=480 独立宿主 ⇒ 本机不可执行。硬约束“未达运行时门槛前不删 Legacy、不切默认后端”在跨过该门槛之前一直有效。
- 探针改动只有编译证据（Unity 侧代码，离线不可运行）；“跳过读数”要等真机 Sockets 探针跑一次才会出现在报告里。
- `SteamBackendKind.LegacyP2P` 与 `SteamTransportCapabilities.LegacyP2P`（`p2p1` 房间标签）的存废要在删除批次一并决定：它们既是“显式选择”的守卫，也是旧客户端房间的标识，删早了会让 Legacy 房间变成“可加入但收不到包”。

### 下一步计划（需双账号环境）

1. 先跑 P2/P3/P4 的运行时门（双账号握手/恢复 + 四端 + 弱网），拿到 `backend=steam-sockets` 的实测证据与建连 p50/p95、并用真机读数校准 P3/P4 的起点阈值（`bulkPaused/bulkPausedLocal/ckptPass/ckptPassSuppressed/tref/tsus/tret/tfb`）。
2. 门过后按本节清单机械删除 Legacy，并同步 `tests/R13ContractTests.cs`、`tests/SteamAvailabilityTests.cs`、`tests/test_r13_contracts.ps1` 三处；再加“产品 src 不含 Legacy 符号”的范围限定验收（反编译文件/历史文档/对照测试除外）。
3. 删除后复跑 Adapter/Native/可达性门/R12 + 真实四端回归，并确认 `WireProtocol.Revision` 等元数据是否需随之调整。

## P4 后回归：方案 §14.2 既有套件复跑（含可用性套件迁移期修复）✅（离线）

**任务**：按方案 §14.2「需同步的既有测试」把迁移期改过公共接口后**还没复跑**的套件跑一遍，并修断点。原始日志：`build/next-round/regression-20260928/`（`r13.log` / `avail.log` / `avail2.log` / `membership.log` / `directory.log` / `foyer.log` / `exitgate.log`）。

**过程与修复**：六个套件里五个一次通过；`tests/test_steam_availability.ps1` 编译失败（13 条 `error CS0103`，全部落在它生成的 `build/next-round/steam-availability-20260928-164412-812/SteamAvailabilityProductMethods.cs` 上）：`steamSocketsFaulted`、`steamSocketsFlow`、`steamSocketsAttemptHost`、`steamSocketsBoundHost`、`steamSocketsBoundPeer`、`SelectedSteamBackendKind`、`InstallSteamSocketsBackend`、`UninstallSteamSocketsBackend`、`TransportName`、`TransportKind`、`ActiveSteamTransportCapability`。根因：该套件把产品方法**抽出来**和夹具一起编译，而夹具的 partial class 还停在 Sockets 后端分叉之前（P1/P2 阶段引入的分叉引用没有补进夹具），`src/EtgMultiplayerSteamConnectFlow.cs`（计划 6.4 的 per-attempt 记录，Unity-free）也不在它的源清单里。修复（**未改任何产品源码**）：① `tests/test_steam_availability.ps1` 的 `$sources` 增加 `src/EtgMultiplayerSteamConnectFlow.cs`；② `tests/SteamAvailabilityTests.cs` 的夹具补同形桩 —— 四个字段（`SteamConnectFlow steamSocketsFlow`、`ulong steamSocketsAttemptHost, steamSocketsBoundHost`、`PeerHandle steamSocketsBoundPeer`、`bool steamSocketsFaulted`）、`SelectedSteamBackendKind()` 固定返回 `SteamBackendKind.LegacyP2P`（保证抽出执行的 `InstallSteamBridge` 仍走本套件断言覆盖的六回调注册路径）、`ActiveSteamTransportCapability` 走真实 `SteamTransportCapabilities.For(...)`、`TransportName` 复刻 `src/EtgMultiplayerMod.cs:411` 的分支、两个 Sockets 后端方法留空桩。

**验证结果**：

| 套件 | 结果 | 证据 |
| --- | --- | --- |
| R13 契约 | ✅ | `R13_RESULT infra=PASS candidate=r8-1846bf588336-p79-adf40d protocol=79 recovery=6 failures=0` run=`build/next-round/r13-contracts-20260928-164411-864` |
| Steam 可用性 | ✅（修复前 exit=1 编译失败） | `STEAM_AVAILABILITY_CHECKS 17 FAILURES 0` run=`build/next-round/steam-availability-20260928-164742-724` |
| Steam 成员 | ✅ | `STEAM_MEMBERSHIP PASS checks=364 transport=offline` run=`build/next-round/steam-membership-20260928-164413-180` |
| Steam 目录 | ✅ | `STEAM_DIRECTORY PASS checks=46 product-methods=actual transport=offline` run=`build/next-round/steam-directory-20260928-164413-591` |
| 门厅 / 心跳姿态 | ✅ | 基线 `HEARTBEAT_POSE checks=92 failures=0`；两个变异阶段（`clears-position` 35 失败 / `refreshes-position-age` 18 失败）均 `caught` ⇒ 那 18 条 `FAIL` 是**变异期预期输出**，不是产品缺陷 |
| 退出闸 | ✅ | `EXIT_GATE_RESULT infra=PASS failures=0 guardReasons=0 guardControlsMissed=0 behaviouralFailures=0 mutantControlsMissed=0` run=`build/next-round/exit-gate-contracts-20260928-164415-226` |

**修改文件**（本批只动测试，字节 | 行 | sha256 前 16）：`tests/test_steam_availability.ps1` 3761 | 62 | `e964ae034fae44cb`（noBOM+LF，沿用既有状态；`Parser::ParseFile` 0 错误）；`tests/SteamAvailabilityTests.cs` 12980 | 268 | `2f4c95d1ac7bd721`（noBOM+LF，沿用既有状态）。

**诚实边界**：可用性套件里 Sockets 后端是空桩、`SelectedSteamBackendKind()` 固定 Legacy ⇒ 它验证的仍是 Legacy 注册路径的可用性语义；Sockets 分支的可用性/回调语义只有 adapter/Native 套件与代码审阅证据。成员/目录套件输出的 `CS0649` 警告（`src/EtgMultiplayerTransport.cs:214-223` 的 `SteamTransportStats` 字段）是迁移前既有状态，与本次改动无关。

**下一步**：P4 后回归已完成；剩余唯一的未完成项仍是 P5（需双账号环境）。

## R02 产品准入入口的离线证据（审查 R02 / 交接文档 §3 第 2 行、§4 第 5&6 条）✅（离线）

**任务**：交接文档要求 R02 的回归必须看见「产品准入方法首个 Accept 一次、同 SteamID 第二条拒绝且不伤原连接、字典顺序不影响结果」。此前只有 adapter 级 A28（证到 `HasLivePeerForSteamId` 三参重载本身），这条真实控制流（`src/EtgMultiplayerSteamBridge.cs:581 AdmitSteamIncoming`）因为在 Unity 依赖文件里，离线编不了。

**做法**：新增独立套件，从最新产品源码**抽取** `AdmitSteamIncoming` / `RefuseSteamIncoming` / `SteamIdText` 三个方法本体，与 6 个无 Unity 产品源 + `tests/steam-sockets/FakeBridgeExports.cs` 一起用 csc（`-langversion:5`）编成离线 exe；夹具提供方法所需的角色／自己的 SteamID／允许名单／日志／transport 字段，入站事件走真实链路（`FakeBridge.OfferIncoming` → adapter `PumpEvents` → `TryDequeueEvent` → 产品方法）。抽取法沿用既有 `tests/test_steam_availability.ps1` 的形状校验（每个方法必须**恰好匹配 1 处**，否则抽取阶段直接 throw）。

**修改文件**（本批只新增测试，无产品源码改动；字节 | 行 | sha256 前 16）
| 文件 | 字节 | 行 | sha256 前 16 | 编码 | 说明 |
| --- | --- | --- | --- | --- | --- |
| `tests/test_steam_admission.ps1` | 3494 | 57 | `66cb869a0eebeefe` | BOM+CRLF | 新建：抽取 + 编译 + 运行 + `inputs.csv`（含抽取来源 SHA256）+ `-BridgeSource` 换源 |
| `tests/SteamAdmissionTests.cs` | 16173 | 308 | `ad33a2ae68b9526b` | noBOM+LF | 新建：A53–A56、产品成员桩、harness、场景辅助 |

**验证结果**
| 门 | 结果 |
| --- | --- |
| 产品准入离线套件（改后源码） | `ADMISSION_RESULT pass=4 fail=0` run=`build/next-round/steam-admission-20260928-170503-014`（A53–A56 全 PASS） |
| 反例见证（改前冻结快照） | `ADMISSION_RESULT pass=1 fail=3`（A53/A54/A55 失败、A56 通过）run=`build/next-round/steam-admission-witness-prefix-20260928-1705`，抽取源 `build/next-round/sns-review-20260928-100437/src/EtgMultiplayerSteamBridge.cs` sha256 `7551ae0a91a5fee589ed422d61aa04ead1ca6b98daf3595c5536cf893704f508` |
| R12 契约 | `R12_RESUME_GUARD control_missed=0 reasons=0`、`R12_RESULT infra=PASS candidate=r8-1846bf588336-p79-6805ec protocol=79 recovery=6 failures=0` run=`build/next-round/r12-contracts-20260928-170619-083` |
| R13 契约 | `R13_STEAM_GUARD`/`R13_TRANSPORT_GUARD control_missed=0 reasons=0`、`R13_RESULT infra=PASS candidate=r8-1846bf588336-p79-6805ec protocol=79 recovery=6 failures=0` run=`build/next-round/r13-contracts-20260928-170620-340` |

候选 profile 重新生成（新增两个测试文件后候选 id 变 `r8-1846bf588336-p79-6805ec`，inputs=422；旧 `r8-1846bf588336-p79-adf40d` 因 `make_candidate.ps1` 会把 `tests/*.cs`/`tests/*.ps1` 计入输入而**过期**，不能再引用）。

**反例转正**：同一套件对改前快照 1/4、对改后源码 4/4；失败信息正是审查 R02 的缺陷签名 `the first inbound request must not be judged a duplicate of itself (review R02) (expected 0, got 1)`。套件每次运行都把**抽取来源文件**的 SHA256 写进 `inputs.csv`（交接文档 §4 第 6 条：必须从最新源码抽取并校验来源 hash）。

**用例**
- A53 首个入站恰好 accept 一次：`refusals=0`、假件 `Accepted=true`、`AcceptCalls=1`、`CloseCalls=0`、accept **不等于** Connected、日志含 `inbound accepted`。
- A54 真重复被拒且不伤已准入连接：第二条 `CloseCalls=1`、第一条 `CloseCalls=0` 且仍 `Accepted`、`AcceptCalls` 仍为 1、日志含 `duplicate-connection`。
- A55 结论与遍历顺序无关：两条同 SteamID 都还是 Connecting，先裁决句柄**较低**的那条必须判重复；被拒者离表后幸存者才被准入（`AcceptCalls` 只 +1）；再反向构造一次（被排除者句柄更高），同样必须判重复。
- A56 其余守卫各自显式关闭一次：`no-remote-identity` / `self-connection` / `not-an-expected-peer:` / `client-side-inbound:`。

**遇到的问题**
1. 夹具 partial 类最初落在 `EtgMultiplayer.SteamSocketsTests` 命名空间，抽取文件在 `EtgMultiplayer` ⇒ 两边不是同一个 partial 类，14 条 `CS0103`。修法：产品成员桩放 `namespace EtgMultiplayer`，harness 留在测试命名空间（子命名空间按简单名可见产品类型）。
2. A55 最初断言 `AcceptCalls==2`（误以为被拒者也曾 accept）⇒ 实测只有幸存者会走到 native accept，改为 `==1` 并补反向方向。首次失败运行留存于 `build/next-round/steam-admission-20260928-170406-639`。

**诚实边界**
- 夹具的 `SteamIsHostSide()` / `OwnSteamId()` / `IsSteamControlPeer()` / `LogBoth()` 是**测试提供的输入桩**；本套件证明的是 `AdmitSteamIncoming` 的控制流与拒绝语义，不是角色判定／成员名单查询本身的正确性（后者由成员/目录套件与 `src/EtgMultiplayerSteamDirectory.cs` 的检查覆盖）。
- `RefuseSteamIncoming` 里的 `Close` 走真实 adapter 与假 bridge（记账 `Conn.CloseCalls`、删记录），不模拟 Steam 侧的拆除时序与回调重排。
- 抽取按 `^\s{8}private …` 形状匹配并强制「恰好 1 处」；产品方法若换形状或挪进别的 partial 文件，套件会在抽取阶段 throw（失败可见，不会静默退化成空测）。
- 真实双账号握手/恢复仍未被任何离线证据覆盖（P2 运行时门，本机不可得）。

**下一步**：R02 的产品入口证据补齐；剩余唯一未完成项仍是 P5（需双账号环境）。

---

## T01–T28 离线覆盖追踪审计（方案 §14.1）+ 新增用例 A57–A63 ✅（离线，24/28 有证据）

**任务**：方案 §14.4 首轮验收写的是「T01-T28 全部通过」，而真实联机矩阵（双账号）本机不可达。所以先把 T01–T28 逐条对着**用例体**做一次覆盖审计：只看用例体里真正驱动/断言的产品符号，不看用例名字；把「有离线证据 / 部分有 / 完全没有」分清，再把能在离线夹具里闭合的缺口补上。本批闭合 8 项：T05/T08/T11/T13/T15/T18/T22/T28。

**审计口径（两张"现成覆盖表"都不能当证据）**
- `tests/steam-sockets/CandidateTests.cs` 的 C01–C16 只是设计意图：全仓不存在 `EtgMultiplayer.SteamSocketsTests.ProductCandidateFactory`（`grep` 零命中），实测 `tests/test_steam_sockets.ps1 -Mode Candidate` 16 条全部 `BLOCKED ... Candidate factory missing; no Sockets product implementation was compiled.`（run=`build/next-round/steam-sockets-20260928-171222-280-5addd438`，`STEAM_SOCKETS_EXIT 2`）⇒ 不能算任何 T 项的证据。
- `tests/steam-sockets/README.md` §6 的 T→C 覆盖表写于 A01–A24 时期，未反映 A25–A63；其 N05「lane order」说法与 Native 套件（N01–N10 只是 bridge 装载/探针）不符 ⇒ 同样不作为证据。

### 逐项结论

| T | 结论 | 证据（用例体，2026-09-28 读取） | 缺口 / 说明 |
| --- | --- | --- | --- |
| T01 | ⚠️ 部分 | A03（`tests/steam-sockets/AdapterTests.cs:258-261`）、A39（`tests/steam-sockets/ConnectFlowTests.cs:84`） | 缺 HELLO/`NoteTransportOpened`/`Playing` 的**顺序**断言：这些符号在 `src/EtgMultiplayerMod.cs` / `src/EtgMultiplayerSteamBridge.cs` 的业务层，离线编不了 |
| T02 | ⚠️ 部分 | A04（`AdapterTests.cs:326-329`：同一代次重复 Connected 只交付一次） | 业务侧绑定与 `admissionAttemptId` 只重复换一次的语义在 `src/EtgMultiplayerMod.cs:476`，游戏内路径 |
| T03 | ✅ | A41（`ConnectFlowTests.cs:173-177`，`RejectedCompletions==2`）+ A29 | — |
| T04 | ✅ | A07（`AdapterTests.cs:458-459`）、A16（`:866-898`）、A29、A31（`tests/steam-sockets/ReviewFixTests.cs:384-411`） | — |
| T05 | ✅（本批新补） | **A60** + A19（`AdapterTests.cs:1016-1021`）、A21（`:1077-1122`） | 原来 `EventsWithoutUserData` 分支从没被驱动；A60 用「回调排队时 user data 还没写」的场面把「认领看当前对象」钉住 |
| T06 | ✅ | A54/A56（`tests/SteamAdmissionTests.cs:204-207,:269-304`）、A20（`AdapterTests.cs:1053`）、A18（`:946-997`）、A15（`:835-864`）、`tests/SteamMembershipTests.cs:43,63,66` | — |
| T07 | ✅ | A33（`ReviewFixTests.cs:462-463`）、A38（`:724-730`）、A28（`:202-286`） | — |
| T08 | ✅（本批新补） | **A57** | 原来「创建失败」的 MaybeFail 钩子存在但无用例驱动 |
| T09 | ⚠️ 结构性不适用 | 释放发生在 native 调用内部（`native/steamnet_bridge/src/etgm_steamnet_bridge.cpp:2829` 逐条 `Release()` 后 `messagesReleased++`）；对账闸门由 A12（`AdapterTests.cs:678-723`）覆盖 | adapter 不做任何 managed 释放 ⇒「批处理中途抛异常导致重复释放」在现设计里**无法发生**；`tests/steam-sockets/FixtureTests.cs:102-107` 的释放循环是夹具自己的，不算产品证据 |
| T10 | ✅（本批新补） | **A64**（合法 run 信封往返逐字段、最大内层刚好占满 `DatagramBudget`、`Write` 三个异常、10 类坏包逐条核对确切错误串、反射全表核对 `RunScopedTypes`/`ControlScopedTypes` 的 scope 归属）+ A09/A11/A22/A36/A37/A59（长度/容量/lane/额度面的坏包） | 信封解析器本身已闭合；「拒绝计数 `envelopeRejects` 是否在每帧 2ms 墙钟预算内」（`src/EtgMultiplayerWorld.cs:520`）依赖 Unity，仍无离线证据 |
| T11 | ✅（本批新补） | **A58**（80B 与整额 1200B 都原样交付，长度/偏移/归属/lane/token 全钉） | 原来只有 A10 的尺寸断言，没有「小包→整额包」的队列混排 |
| T12 | ✅ | A10（`AdapterTests.cs:628`）、A23（`:1192-1193`）、A36（`ReviewFixTests.cs:644-645`）、A37（`:674-675,:689`）、A12（`AdapterTests.cs:700-701`）、A27（`:166`） | — |
| T13 | ✅（本批新补） | **A59**（5 批 × 8 条全非法 ⇒ 只记拒收不升级故障；额度 0 不碰 native；额度 2 只消费 2 条） | 原来只有 A37 的单批 8+2 条 |
| T14 | ✅ | A23（`:1179-1190`）、A38、`tests/R12ContractTests.cs:282-285`、`tests/test_r13_contracts.ps1:236-238` | — |
| T15 | ✅（本批新补） | **A61**（`FailedReleased`/`FailedLeaked`/`ZeroResult` 三种负结果的所有权账；0 不算成功也不是背压） | 原来 `src/EtgMultiplayerSteamSocketsTransport.cs:1082-1090` 的 ownership 告警从没被驱动 |
| T16 | ✅ | A01（`AdapterTests.cs:172-178`）、A34（`ReviewFixTests.cs:517-529`）、A44、门 `tests/test_opcode_reachability.ps1:559-571` | 结构上禁止：`src/EtgMultiplayerTransportPolicy.cs:349-380` 只映射 4 个 DeliveryKind |
| T17 | ✅（本批新补） | **C01–C05**（`tests/test_checkpoint_sender.ps1` 抽取 `SendCheckpointChunks` **真实方法体**：`WouldBlock`/`NotConnected`/`Dropped` 原地重发同一片、游标只随 `Sent`/`BufferConsumed` 前进、折回=一趟完成；C03 的 0.1s 节流即「不忙重试」；run=`checkpoint-sender-20260928-182513-978`，改前对照 `pass=4 fail=1`）+ A50（`ReviewFixTests.cs:1188-1193`，`cursor==0`/`wouldBlocks==1`）、A49（`:1130-1135`）、A45（`:873-880`） | 真实 outbox（`src/EtgMultiplayerGoopBaseline.cs`）的其余路径仍无运行时证据；Unity 侧调度由抽取夹具覆盖，无真机证据 |
| T18 | ✅（本批新补） | **A62**（两个活 peer，一个被限流，另一个的 Control/State 照常到 native 且 lane 正确） | 原来只有「别家账本不受影响」的间接断言 |
| T19 | ✅ | A49（`:1130-1135`）、A50（`:1237-1246`）、A51（`:1280-1339`）、A52 | — |
| T20 | ✅（本批新补） | **D01–D06**（`tests/test_send_boundary.ps1` 抽取 `src/EtgMultiplayerMod.cs` 的**真实** `SendTo`/`TrySendTo`/`InnerTypeOf`/`ChannelIdOf`/`PeerLocalBulkPaused`：原生退出闩锁挡住旧队列与新提交且不触达传输、未入表 opcode 在发送边界被拒并计数、Bulk 被 SDK 拥堵或本地账暂停时**不试 native**、八种 `SendResult` 的分账与 Sent 后的 `lastTxAt`/`datagramsSentTo`/trace/profile 记账；run=`send-boundary-20260928-185028-166`）+ A14（`AdapterTests.cs:785-833`）、A27（`ReviewFixTests.cs:181-195`）、A30、A38 | 「native 进程退出」回调本身与 `localSessionLeftNatively` 的**置位来源**（`src/EtgMultiplayerMod.cs` 的 `TickNativeSessionExit`）仍无离线证据 |
| T21 | ⚠️ 部分（本批补强） | **C01–C05**（`tests/test_checkpoint_sender.ps1` 已在夹具里编译 `src/EtgMultiplayerCheckpointTransfer.cs` 的**真实** `SendCheckpointChunks`/`BuildCheckpointPacket`，游标与节流真跑）+ A50（`:1213-1246`，floor 变更 supersede）、R2-T03（`tests/R2ContractTests.cs:373-404`）、R2-T05（`:494-498`）、R2-R01（`:564-567`） | 楼层屏障本身仍由 A50 与 R05/R07 的既有套件覆盖；「重连后挂起/重开 transfer」需运行时 |
| T22 | ✅（本批新补） | **`tests/SteamDirectoryTests.cs:216-235`**（重复键：不列出 + `TryParse` 拒绝 + 错误名指认重复键；两个变体故意给冲突值防 last-wins）+ 原有六键/未知 t/半升级（`:194-214`）、`tests/R13ContractTests.cs:256-258` | 发送侧「产品会不会写出重复键元数据」无法离线证明 |
| T23 | ✅ | 门 `tests/test_opcode_reachability.ps1:549/556/559-571/590-593` + 变异自检 `:790-796`、A44 | — |
| T24 | ✅ | R2-T01（`R2ContractTests.cs:296-304`）、R2-T02（`:336-345`）、R2-T04（`:431-435`）、R4-C07（`tests/R4GoopContractTests.cs:817-838`）、R6-P05a（`:2340-2341`） | — |
| T25 | ⚠️ 部分（运行时门） | R2-T01（`:262-305`，到达 1→3→2 仍按序提交）、`R4GoopContractTests.cs:1955-1956`、R2-R01（`:564-567`）、R2-S03（`:186-211`） | 真 SDK lane 的同 lane 保序 / 跨 lane 重排离线不可观测，需要 native bridge 双端或四端 |
| T26 | ⚠️ 部分 | A13（`AdapterTests.cs:729-783`）、A14（`:785-833`）、F12/F14/F06（`tests/steam-sockets/FixtureTests.cs`）、门 `tests/test_r13_contracts.ps1:120-126`（禁 `SteamAPI.Shutdown(`/`SteamAPI.Init(`） | Sockets 侧「部分安装失败」未断言：可用性套件的 Sockets 安装是空桩（`SelectedSteamBackendKind()` 固定 `LegacyP2P`） |
| T27 | ✅ | U-06（`R12ContractTests.cs:208-269`，`buffer[offset..offset+count)` 环回实测）、U-02（`:141-152`）、U-03（`:174`）、U-05（`:194-197`） | 例外：新接口假件是 DTO 级，Sockets adapter 自身的 offset/count 只在 A09 钉边界 |
| T28 | ✅（本批新补） | **A63**（301 条回调 ⇒ 丢 45 条最旧、计数可见、待接受连接存活并走到 Connected）+ A15（`AdapterTests.cs:835-864`）、F13、A40（`ConnectFlowTests.cs:110-170`） | 原来「不挂死」只是推断 |

**计数**：✅ 19 项（T03/T04/T05/T06/T07/T08/T11/T12/T13/T14/T15/T16/T18/T19/T22/T23/T24/T27/T28）｜⚠️ 9 项（T01/T02/T09/T10/T17/T20/T21/T25/T26）。

### 本批新增用例（全部在用例体里钉住行为，不只是走通）

| 用例 | T | 断言要点 |
| --- | --- | --- |
| A57 | T08 | ① poll group 建不出来 ⇒ `BeginListen` false、`error` 含 `CreatePollGroup`、`ListenCalls==0`、`PollGroupCount==0`、`State==Closed`、`BridgeErrors==1`；② listen socket 被拒 ⇒ 报错含 `CreateListenSocketP2P`、`ListenerCount==0`、poll group **不被销毁**（`DestroyPollGroupCalls==0`）且已建好；③ 重试成功**复用**该 poll group（`CreatePollGroupCalls` 不变）⇒ `State==Listening`；④ Dispose 后 listener/poll group 归零、各关一次 |
| A58 | T11 | 同批 80B + 1200B（= `DatagramBudget`）逐条 `Packet`；`count`/`Length`/`offset==0`/首尾字节/`peer`/`lane`/`connectionToken==LastAllocatedToken` 全对；随后 `Empty`；`BytesReceived==1280`、`ReceiveRefused==0` |
| A59 | T13 | 5 批 × 8 条 lane=9 ⇒ 每批 `Rejected`（非 Fatal）、累计 `ReceiveMessagesReceived==40`、`ReceiveRefused==40`、`MessagesReceived==0`；`SetReceiveBatchLimit(0)` ⇒ `Empty` 且不再读 native；额度 2 ⇒ `LastSlotCount==2` 只消费 2 条，回 8 后吃掉剩 1 条；全程 `!HasFatalError`、`State==Connected` |
| A60 | T05 | 回调快照 userData=0（对象上仍有 listenerTag）⇒ 仍报 `IncomingConnection`、`EventsWithoutUserData==1`、`EventsContradicted==0`、`EventsReconciled==1`、`ClaimCalls==1`；随后带 0 的终止快照 ⇒ 无事件、`EventsStale==1`、`CloseConnectionCalls==0`；accept + `MakeConnected` ⇒ `Connected`、`IsPeerConnected` 真 |
| A61 | T15 | `FailedReleased` ⇒ `Failed`、`SendsFailed==1`、`SendsWouldBlock==0`、`MessagesSent/BytesSent==0`、`OwnershipMismatches==0`、假件 `MessagesReleasedByBridge==1`；`FailedLeaked` ⇒ `OwnershipMismatches==1`、`SendsFailed==2`、`ReleasedByBridge` 不变；`ZeroResult` ⇒ `Failed`、不算背压、`SendsFailed==3`、`SendsAttempted==3` |
| A62 | T18 | second 先发成功（句柄/lane 与 native 条目一致）；first 被限流 ⇒ `WouldBlock` + `IsPeerCongested(first)` 真、`IsPeerCongested(second)` 假；随后 second 的 Control 与 State 都 `Sent`（`SendsWouldBlock==1`、`SendsFailed==0`）、first 仍拥堵、`OwnershipMismatches==0` |
| A63 | T28 | 300 条噪声 + 1 条待接受连接 ⇒ 两次泵 `EventsPumped==301`、`EventsDropped==45`；出队恰好 256 条且待接受连接存活（按 `RemoteSteamId` 识别）⇒ 接受后 `MakeConnected` ⇒ `Connected`、`IsPeerConnected` 真 |
| 目录套件 +6 | T22 | 重复键两种（重复 `j` 值冲突、重复 `t` 值冲突）⇒ 房间不列出 + `SteamLobbyMetadata.TryParse` 返回 false + `error` 以 `duplicate-metadata-key:` 开头 |

### 修改文件（未改产品源码）

| 文件 | 字节 | 行 | sha256 前 16 |
| --- | --- | --- | --- |
| `tests/steam-sockets/ReviewFixTests.cs` | 120362 | 1736（noBOM+LF） | `60b25d54235cedcd` |
| `tests/steam-sockets/FakeBridgeExports.cs` | 59552 | 1164（noBOM+LF） | `6cfdb2a4da6d2a6b` |
| `tests/SteamDirectoryTests.cs` | 13628 | 263（noBOM+LF） | `175f9d09db711ce6` |

### 验证结果

| 门 | 读数 | 运行目录 |
| --- | --- | --- |
| Adapter | `pass=59 fail=0 blocked=0`、`STEAM_SOCKETS_EXIT 0`（52→59 = A57–A63） | `build/next-round/steam-sockets-20260928-173620-441-0103f610` |
| 目录套件 | `STEAM_DIRECTORY PASS checks=52 product-methods=actual transport=offline`（46→52） | `build/next-round/steam-directory-20260928-173727-816` |
| Native | `pass=10 fail=0 blocked=0`（N01 `buildId=2026092801 sdkHeaderId=SteamworksSDK165:013/004 exports=27 dtos=29 abiVersion=4`） | `build/next-round/steam-sockets-20260928-173750-250-1b2dc253` |
| 编译 | `BUILD-OK NOT-DEPLOYED` | `build_and_run.ps1 -BuildOnly` |
| 候选 profile | `CANDIDATE r8-7229bf0cc658-p79-506f7b inputs=422` | `build/candidates/r8-7229bf0cc658-p79-506f7b.json` |
| R12 契约 | `R12_RESUME_GUARD control_missed=0 reasons=0`、`infra=PASS protocol=79 recovery=6 failures=0` | `build/next-round/r12-contracts-20260928-173800-147` |
| R13 契约 | `R13_STEAM_GUARD`/`R13_TRANSPORT_GUARD control_missed=0 reasons=0`、`infra=PASS failures=0` | `build/next-round/r13-contracts-20260928-173801-570` |

### 遇到的问题

1. A63 首跑失败（`build/next-round/steam-sockets-20260928-173558-922-25be79d6`）：用例拿 `ev.Peer.id` 去和**原生连接句柄**比对，而 `PeerHandle.id` 是 `PeerHandleAllocator` 的进程内 id（与 native 句柄无关）⇒ 改为按 `RemoteSteamId` 找待接受连接后 59/59。
2. 审计发现两张"现成覆盖表"都不能当证据（`CandidateTests.cs` 的工厂类型不存在、README §6 已过时）⇒ 写进本文，避免以后拿它们当结论。

### 诚实边界

- 本批**没有改产品源码**：新增的全是用例。这些用例证明「现产品行为符合方案 §14.1 对应要求」，不是「缺陷已修」。
- 计数口径（每批更新）：**24/28 有离线证据**（本批新闭合 T17（C01–C05 抽取式夹具，真实 `SendCheckpointChunks`）；T01/T02 由 B01–B06 闭合；**T10 由 A64 闭合**；**T20 由 `tests/test_send_boundary.ps1` + D01–D06 闭合**）。**4 项未闭合**：T21（楼层屏障残项与「重连后挂起/重开 transfer」）与 T26（Sockets 安装侧残项）需要运行时或更深的抽取夹具；T25 需要真实 SDK lane/多端；T09 在现设计下结构性不适用（native 在 `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp:2829` 内部逐条 `Release()`，对账由 A12 覆盖）。
- 目录套件的重复键断言走真实 `SteamLobbyMetadata.TryParse`，但**发送侧**（产品会不会把重复键写进 lobby metadata）无法离线证明。
- P2/P3/P4 的运行时四端门与 P5 全部仍未过（双账号环境）。

### 下一步计划

1. T01/T02 已由 `tests/test_steam_binding.ps1` + 用例 B01–B06 闭合（抽取 `src/EtgMultiplayerSteamBridge.cs` 的 11 个真实方法体）。
2. T17 已由 `tests/test_checkpoint_sender.ps1` + 用例 C01–C05 闭合。剩余：T10（坏 envelope，可离线补）、T20（`TrySendTo` 闸门，可抽取）、T21/T26 的运行时残项；T25 只能靠真实多端。
3. P5 仍 ⛔（需双账号环境）。

## T01/T02 产品绑定控制流的离线证据（抽取式夹具 `test_steam_binding.ps1` + 用例 B01–B06）✅（离线）

上一章把 T01/T02 列为"桥侧无离线证据"，并在下一步计划里写明补法（仿 `tests/test_steam_admission.ps1` 的抽取式夹具）。本章就是那一条，**只改测试、不改产品源码**。

### 完成内容

1. **本批没有改产品源码**：`src/EtgMultiplayerSteamBridge.cs` 仍是 130821 B | 2371 行 | sha256 前16 `4bb8a70c2b7844a9`（与上一批一致）。计划 6.4/6.5 的控制流（开始/完成拆开、完成只认一次、按记录回答是否恢复、断开只清绑定 peer）**在 R01/P2.5 那两批已经落地**，缺的是可执行证据。
2. 新增 `tests/test_steam_binding.ps1`（BOM+CRLF，3788 B | 58 行 | sha256 前16 `95ef2d853a0bfec1`）：与准入套件同法，用正则 `(?ms)^        private [^\r\n]*\b<名>\([^\r\n]*\).*?^        \}` 从**当前**桥源抽取 11 个方法，逐个校验抽取条数必须为 1，否则报 `Method extraction mismatch`：
   `StartSteamClientConnect` / `FailSteamConnectAttempt` / `TickSteamSocketsFlow` / `TickSteamConnectTimeout` / `HandleSteamSocketsEvent` / `AdmitSteamIncoming` / `RefuseSteamIncoming` / `NoteSteamInboundConnected` / `CompleteSteamClientBinding` / `NoteSteamBoundPeerDisconnected` / `SteamIdText`。
   编译源 = 6 个 Unity-free 产品源 + `src/EtgMultiplayerSteamConnectFlow.cs` + `tests/steam-sockets/FakeBridgeExports.cs` + `tests/SteamBindingTests.cs` + 抽取文件；`-BridgeSource` 可指向冻结快照做改前对照。
3. 新增 `tests/SteamBindingTests.cs`（无 BOM+LF，38790 B | 682 行 | sha256 前16 `c0214c4ef3101713`）：只补那 11 个方法引用的成员——输入桩（后端选择、角色、自己的 SteamID、名单、日志、大厅、恢复入口）与记录桩（谁被调用了几次）。用例 B01–B06：
   - **B01（T01 / 计划 6.4）**：`StartSteamClientConnect` 之后"什么都没打开"——0 次 `NoteTransportOpened`、0 次 `SetManualPeer`、无 `transport-open` 事件、无 bound peer、`link=Connecting`、`IsPeerConnected==false`、`attemptHost` 已记；`Connected` 之后**恰好一次**打开 + 绑定 + `PrepareClientRecovery/ClearPeerState/ClearEnemies` 各 1 次 + `helloTimer==0` + `sessionStarted==false`。
   - **B02（T01）**：创建失败（native 拒绝发 token）⇒ 开始返回 false、尝试当场作废（`HasActiveAttempt==false`）、`attempts` 计数不变、不报打开；超时 ⇒ 显式 `Close` + `NoteTransportOpened(false,"connect-timeout")` + `ExpiredCount==1`；握手前失败 ⇒ `NoteTransportOpened(false)` + `transport-failed:connect-failed`；恢复尝试失败 ⇒ 走 `BeginReconnect` 退避且**不**报打开，退避用尽 ⇒ `LeaveSteamLobby("reconnect-exhausted")`。
   - **B03（T02 / 计划 6.5）**：重复 Connected 不再完成（`CompletedCount` 仍为 1）、不重复打开/换绑/换 peer；迟到代次（AttemptGeneration / OperationGeneration）两条事件都被 `steamSocketsStaleEvents` 丢弃且无副作用。
   - **B04（T01 / 计划 6.4）**：连到非预期 host ⇒ 关闭 + `unexpected-peer:<id>`；房主换人 ⇒ 关闭 + `host-changed:<id>`；无身份（`RemoteSteamId==0`）⇒ 关闭 + `connected-without-identity`；三者都不绑定。
   - **B05（计划 6.4/6.5 + R05）**：恢复尝试 ⇒ 换绑一次、**不**重做全新会话重置、`NoteReconnectEstablished` 一次、不报打开；已绑定连接断开 ⇒ `NoteSessionFailure("sockets-bound-peer-closed")`、清 bound peer、**保留** bound host、不在该回调里发起新连接、`link` 推回 Connecting、`sinceLastRx=PeerTimeout`。
   - **B06（审查 R01）**：泵故障 ⇒ 闩锁置位 + `LeaveSteamLobby("sockets-pump-failed")` + 卸载一次 + 失败事件 + `steamError` 与适配器 `LastError` **逐字相同**；闩锁后再次 tick 不再触碰 native（`DrainCalls` 不变）。

### 修改文件

| 文件 | 字节 | 行 | sha256（前16） |
| --- | --- | --- | --- |
| `tests/test_steam_binding.ps1`（新增） | 3788 | 58 | `95ef2d853a0bfec1` |
| `tests/SteamBindingTests.cs`（新增） | 38790 | 682 | `c0214c4ef3101713` |
| `src/EtgMultiplayerSteamBridge.cs`（**未改动**） | 130821 | 2371 | `4bb8a70c2b7844a9` |

### 验证结果

| 门 | 结果 |
| --- | --- |
| 绑定夹具 B01–B06 | `BINDING_RESULT pass=6 fail=0`，EXIT 0，run=`build/next-round/steam-binding-20260928-175450-969` |
| 改前对照（冻结快照 `sns-review-20260928-100437`） | 抽取失败：`Method extraction mismatch: …\sns-review-20260928-100437\src\EtgMultiplayerSteamBridge.cs NoteSteamBoundPeerDisconnected (0)`；逐名扫描：冻结快照 11 个方法里 10 个有定义，`NoteSteamBoundPeerDisconnected` **defs=0 / mentions=0**；当前源码 11/11（目录 `build/next-round/steam-binding-witness-prefix-20260928`） |
| `build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`（无 `error CS`） |
| 候选 profile | `r8-f9cd286d1f4e-p79-2150fc`（inputs=424；`build/make_candidate.ps1 -Note 'T01/T02 binding fixture: extracted product control flow cases B01-B06'`） |
| R12 契约 | `infra=PASS protocol=79 recovery=6 failures=0`，run=`build/next-round/r12-contracts-20260928-175750-720` |
| R13 契约 | `infra=PASS protocol=79 recovery=6 failures=0`，run=`build/next-round/r13-contracts-20260928-175752-325` |

### 遇到的问题

1. 首跑 3 例失败**全是用例断言写错**，不是产品缺陷：
   - `transport-connecting` 事件由**调用方** `OpenSteamTransport` 发出，不在抽取范围内 ⇒ 改为断言"完成前不得出现 `transport-open`"。
   - `SteamConnectFlow.CompletedCount` 是**累计计数** ⇒ 重复 Connected 的断言从"等于 0"改为"仍等于 1"。
   - `ReconnectCurrentClient` 在**全新会话绑定**时就已被调用一次（`src/EtgMultiplayerSteamBridge.cs:723 if (ReconnectCurrentClient(target)) return;`）⇒ 断开路径改为"与调用前快照相等"，同时暴露了一个事实：该入口在两条绑定路径上都会先被尝试。
   - 失败 run：`build/next-round/steam-binding-20260928-175329-362`（pass=3 fail=3）、`build/next-round/steam-binding-20260928-175425-163`（pass=5 fail=1）。
2. `FakeBridge.MakeProblem` 是 3 参（`Conn, int endReason, string endDebug`），不是 1 参。
3. `.ps1` 用 `write` 落盘后仍是 noBOM+LF ⇒ 已字节级归一为 BOM+CRLF（first3=`EF BB BF`、CRLF=58、bareLF=0）并过 `Parser::ParseFile`（PARSE-OK）。

### 诚实边界

- 角色判定、名单、大厅状态机、日志、恢复入口都是**记录桩**；`RebindSteamClientForReconnect` 的**内部**（`src/EtgMultiplayerReconnect.cs`）不在本夹具编译范围内（其证据是 R05 的 A 套件与冻结 diff）。本夹具证明的是"哪条分支被走到、走了几次、有没有越界动作"。
- "Connected 之前不发 HELLO"只能证到桥这一层：HELLO 的实际发送点在业务 tick（`src/EtgMultiplayerIdentity.cs`），本夹具断言的是"完成前不产生 `NoteTransportOpened`/`SetManualPeer`/会话事件 + `helloTimer==0` + `sessionStarted==false`"。
- 改前对照是**抽取失败**（方法在旧快照里不存在），不是"同一用例在旧代码上失败"：它证明契约在改前不存在，不能当作旧行为差异的逐条见证。
- 运行时双账号门（P2/P3/P4/P5）仍未过。

### 下一步计划

1. T10/T17/T20/T21/T26 的剩余部分仍需运行时环境或更深的抽取夹具；T25 只能靠真实多端。
2. P5 仍 ⛔（需双账号环境）。

---

## §14.3 原生 POC N04–N13 在 ABI 4 桥上的实跑（AppID 480 宿主）✅（离线）

**为什么补这一章**：README §7 的原生步骤（N04–N13）此前只在 **ABI 3** 的桥上跑过一次（证据 `native/steamnet_bridge/build/evidence/p04-testhost480-probe.txt`：240 checks / 0 failed，bridge sha `9daa9499…`）。R03/R04 把 ABI 抬到 4、新增四个导出并改动了 socket pair / 监听 / 发送路径之后，那份证据**不再覆盖当前产物**；本章记录在 ABI 4 上重跑同一套步骤的结果。

### 完成内容

1. 重建桥与探针：`& native\steamnet_bridge\build_bridge.ps1` ⇒ `13 headers verified`、`27 exports verified (dumpbin)`、stamp `buildId=2026092801 abiVersion=4`；`etgm_steamnet_bridge.dll` 258,560 B、`etgm_bridge_probe.exe` 257,536 B。
2. 用官方包装器在 **AppID 480（SpaceWar）独立宿主**上重跑全量探针：`py -3.13 tools/run_probe_host.py --steam-dir native/steamnet_bridge/testhost480 --expect-app-id 480 --expect-steam-id 76561198983401411 --out native/steamnet_bridge/build/evidence/p5-abi4-testhost480-probe.txt`。
3. 归档证据文件（含宿主与各二进制的身份、命令行、退出码、完整 469 行输出）。
4. 对重建后的桥复跑托管 Native 套件（N01–N10），确认装载、stamp 校验与 DTO 布局仍然一致。
5. 刷新 `tests/steam-sockets/README.md` 的三处过时说法：§1 的交付状态计数（14/16/10 ⇒ 当前口径）、§6 的 T→C 覆盖表（加"已过时"横幅并指向本台账的 T01–T28 追踪章，因为 C01–C16 至今没有产品工厂）、§7 的 native POC 状态（"其余步骤仍未运行" ⇒ N04–N13 已全部执行并给出证据路径）。**只改文档，未改测试脚本行为**。

### 修改文件 / 产物

| 文件 | 字节 | 行数 | sha256 前 16 |
| --- | --- | --- | --- |
| `native/steamnet_bridge/build/x64/Release/etgm_steamnet_bridge.dll` | 258560 | — | `326920dddbabbfb4`（stamp 内 `moduleSha256=326920dddbabbfb42704e18ea3f0fe280603d884aa7b4ab5102d1881c3932608`，`buildId=2026092801 abiVersion=4`） |
| `native/steamnet_bridge/build/x64/Release/etgm_bridge_probe.exe` | 257536 | — | `6be7f79e190cd369` |
| `native/steamnet_bridge/build/evidence/p5-abi4-testhost480-probe.txt` | 39942 | 469 | `01318a9d35f2af02` |
| `native/steamnet_bridge/testhost480/steam_api64.dll`（宿主，未改） | 319128 | — | `e6d9bafb9a41e42f`（与游戏安装 311690 分属不同目录） |
| `native/steamnet_bridge/probe/etgm_bridge_probe.cpp`（未改） | 233639 | — | `65e3ae61d717928f` |
| `native/steamnet_bridge/tools/run_probe_host.py`（未改） | 5321 | — | `1759d559d7f29dd0` |
| `tests/steam-sockets/README.md`（文档刷新） | 27002 | 394 | `048010aaaf368141` |

**产品源码零改动**：本批只重建原生产物、跑探针、归档证据，再对重建后的桥复跑托管套件。

### 验证结果

| 检查 | 命令 / 输入 | 结果 |
| --- | --- | --- |
| 探针全量（ABI 4 + 真 Steam 运行时 + AppID 480 宿主） | `run_probe_host.py … --expect-app-id 480` | exit 0、`== summary: 246 checks, 0 failed`（ABI 3 时为 240 项），首行 `etgm bridge probe  (bridge ABI 4)`；证据 `native/steamnet_bridge/build/evidence/p5-abi4-testhost480-probe.txt` |
| app id 隔离 | 同上 | `app id via SteamUtils011 = 480` + `[PASS] a served utils version reports the expected app id`；宿主 `steam_appid.txt: '480'` |
| ABI / DTO 自检 | 同上 | `ABI version agrees native=4 exe=4`、`EgmNetProbeResult size agrees native=1472 exe=1472`、DTO 1/2/3 尺寸逐条一致、`abiVersion / buildId = 4 / 2026092801` |
| N04 单 lane 80 B / 1200 B | 同上 | 两端 `state=3` 返回即 Connected；两条消息逐字节一致、`received=2 released=2 bytes=1280 truncated=0`、`lane==0` 回报 |
| N05 四 lane + poll group | 同上 | `requested=4 configured=1 ConfigureConnectionLanes=1`；6 条 reliable 分 lane2/lane0（lane 内保序）、3 条 unreliable lane1；poll group 批量收且消息带源 connection |
| N06 混合目标逐条归属 | 同上 | `queued=1 failed=2 notAttempted=1 runtimeOwned=1 keptBack=3 released=3`；`deleteFailedMessages=1` 时 `runtimeOwned=2 releasedByBridge=0` |
| N07 错误路径 | 同上 | 欠容量槽 `truncated=1 copied=0` 且恰释放一次（不半拷贝）；超大 batch / 无连接 / 无 poll group / bogus handle 均按契约拒绝且无泄漏 |
| N08 churn 与压力 | 同上 | 100 轮 `alloc=422 handed=422 kept=3 releasedByBridge=3 frees=400 doubleFree=0 foreignFree=0 liveBuffers=0 liveConn=0 liveGroups=0`；另有 100000 条压力 |
| N09 fake lag / loss 环回 | 同上 | lag 50 ms / 1% loss 下 20/20 reliable 存活 |
| N10 / N11 P2P 自会合 | 同上 | `EgmNet_CreateListenSocketP2P` listener=65536 virtualPort=17；消息跨会合完整；对端见关闭 `ClosedByPeer` |
| N12 卸载 / 重载 | 同上 | 释放→重载→全部导出可解析、ABI/DTO 复查再全绿 |
| 托管 Native 套件（重建后的桥） | `tests\test_steam_sockets.ps1 -Mode Native -CandidateSources <6 个产品源> -BridgePath native\steamnet_bridge\build\x64\Release\etgm_steamnet_bridge.dll` | `pass=10 fail=0 blocked=0`、`STEAM_SOCKETS_EXIT 0`，run=`build/next-round/steam-sockets-20260928-180452-408-0705ffc0`；N01 `buildId=2026092801 sdkHeaderId=SteamworksSDK165:013/004 exports=27 dtos=29 abiVersion=4` |

### 遇到的问题

1. 探针必须跑在**真 Steam 运行时**之下：`SteamAPI_InitFlat` 失败时打印 `is the Steam client running and logged in?` 并整体失败；`EgmNet_CreateSocketPair` 还要求已经打开 context（否则 `EGMT_ERR_CONTEXT_NOT_OPEN`，见 `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp:2265-2338`）。
2. MSVC 重建会改变模块 sha：台账 R01 章（`673025b0…`，ABI 3，与冻结快照同体）与 R03/R04 章（`a3da7773…`，ABI 4 首建）记录的都是**当时**的产物，本批重建后同一路径下已是 `326920dd…`（`buildId` / ABI / 导出集不变）——已在这两处标注取代指向。
3. README §7 的两句描述已过时：探针源码实际**已实现 N11**（入站侧上报关闭而不是停在 Connecting），N04–N13 也已全部运行过；本节以 ABI 4 实跑取代旧表，并在本批**刷新了 `tests/steam-sockets/README.md` 的 §1/§6/§7**（§6 的 T→C 表只保留为设计意图，以本台账的 T01–T28 追踪章为准）。

### 诚实边界

- 本批**未改任何产品源码**：桥与探针是重建既有源，托管套件是复跑；因此它不构成任何新功能的证据，只是把§14.3 的七关对齐到当前 ABI 4 产物。
- 探针跑在 **AppID 480 独立宿主**上，用本机主账号身份做本机自会合（loopback 与 P2P 自连）：它证明的是 bridge 与 SDK 的能力，**不是** EtG 双账号联机。
- N09 的弱网是 **SDK 内建 fake lag / loss**（`lag=1/1 loss=1/1`），不是真实弱网链路；真实弱网矩阵仍属 §14.4。
- 候选 profile 不哈希原生产物 ⇒ 本批重建**不影响**既有候选（`r8-f9cd286d1f4e-p79-2150fc`）与 R12/R13 证据的有效性。
- 运行时四端门（P2/P3/P4）与 P5 仍未过。

### 下一步计划

1. P5：仍需双账号环境（§15.1 删除 Legacy + §14.4 真实四端回归与弱网指标）。
2. T 项残留：T10/T17/T20/T21/T26 需要运行时或更深的抽取夹具，T25 需要真实多端。

## T17/T21 检查点发送游标的离线证据（抽取式夹具 `test_checkpoint_sender.ps1` + 用例 C01–C05）+ R12 夹具改绑回环 ✅（离线）

**动机**：T17（WouldBlock 不得推进游标、不忙重试）与 T21（重连后不把旧楼层的 pending 发到新楼层）的真实决策点在 `src/EtgMultiplayerCheckpointTransfer.cs` 的 `SendCheckpointChunks`，该文件依赖 UnityEngine、离线编不了 ⇒ 沿用 T01/T02 的「抽取产品方法体 + partial 桩」手法（先例 `tests/test_steam_binding.ps1`）。

### 完成内容

1. **产品修复（哨兵碰撞）**：`src/EtgMultiplayerCheckpointTransfer.cs` 的 `CheckpointSender.passCompletedAt` 默认值 `0f` 改为 `-1f`（`0f` 是合法时刻，不能当「从未完成过一趟」的哨兵），判定 `sender.passCompletedAt <= 0f` 改为 `< 0f`。
   不修的后患：在 `Time.unscaledTime` 接近 0 的那一帧完成第一趟的会话里，`CheckpointRetryPolicy.AllowRepeatPass`（`src/EtgMultiplayerBaselineTransfer.cs:357-370`，Sockets + 健康连接时的 3.0s 安全间隔）会把「刚完成」永久保持 ⇒ 重复趟永远被抑制、检查点不再重发。
2. **抽取式夹具（新增 2 个文件，只动测试）**：
   - `tests/test_checkpoint_sender.ps1`：抽取 `SendCheckpointChunks` / `BuildCheckpointPacket` / `private sealed class CheckpointSender` / 常量块（`MsgCheckpoint=0x0E`…`CheckpointHeaderSize=104`），并从其它文件抽 `Magic` / `ProtocolRevision` 两个跨 partial 常量；编译源 = 6 个基础产品源 + `src/EtgMultiplayerReliableStream.cs` + `src/EtgMultiplayerWorkScheduler.cs` + `src/EtgMultiplayerBaselineTransfer.cs` + `tests/steam-sockets/FakeBridgeExports.cs` + 夹具 + 抽取文件。
   - `tests/CheckpointSenderTests.cs`：`Time.unscaledTime` 桩、`CheckpointAssert`、脚本化 `TrySendTo` 桩（**空队列默认 `Failed` 并计 `checkpointUnscriptedSends`**，绝不默认 `Sent`）。
3. **用例 C01–C05**：C01 游标只随 `Sent`/`BufferConsumed` 前进（`WouldBlock`/`NotConnected`/`Dropped` 原地重发同一片，折回=一趟完成，9 次尝试、`passCompletedAt==5f`）；C02 末片 2×896+100（budget 3、offset 1792、长度 `CheckpointHeaderSize+100`、尾部 100 字节逐字节相符）；C03 0.1s 节流的三个点（同帧不发、5.05f 仍拒且不把 `nextSend` 推远、5.2f 放行）；C04 Sockets+健康连接：t=0 完成一趟（哨兵用例）后被抑制、3.5s ≥ 3.0s 放行；C05 非 Sockets 立即重发；Sockets+真实回压（`Script_Send=LimitExceeded` ⇒ `WouldBlock` 且 `IsPeerCongested`）同样不抑制。每个用例末尾断言 `checkpointUnscriptedSends == 0`。

### 顺带修复：R12 夹具不再触发 Windows 防火墙弹窗

- 原因链：R12 的 U-06 offset 用例用**真环回 UDP**，走产品 `UdpTransport.TryBind`（`src/EtgMultiplayerUdpTransport.cs:81 client = new UdpClient(port);` ⇒ 绑 `IPAddress.Any`），Windows 于是询问入站权限；而防火墙规则按**程序路径**记，runner 每次都把 `R12Contracts.exe` 编译进新的时间戳目录（`tests/test_r12_contracts.ps1` 拒绝复用已存在的输出目录）⇒ 每次都被当成新程序，于是每次都弹。
- 修法（只动测试；产品的 `IPAddress.Any` 绑定保持不变——游戏要收 LAN 包）：runner 在离线 staging 阶段把该行重写为 `new UdpClient(new IPEndPoint(IPAddress.Loopback, port))`，并加守卫（替换失效即 `throw`，不静默退回绑全网卡）；`tests/R12ContractTests.cs` 增加一条断言把「夹具只绑回环」钉住，并把实际 `LocalEndPoint` 打进 `run.log`。
- 证据：`R12_RESULT infra=PASS … failures=0`（`r12-contracts-20260928-183343-550`），run.log 新行 `PASS adapter: the offline fixture binds loopback only, so Windows Firewall is never asked for network access (channel=127.0.0.1:18370 peer=127.0.0.1:18390)`。
- 既有规则：历史运行留下的规则指向那些时间戳目录里的旧 exe，已不再被触发；要清理可按程序名筛选（需管理员权限）后删除，但不删也不影响。

### 编码教训：无 BOM 的 .ps1 里不能写中文

- `tests/test_r12_contracts.ps1` 原是**无 BOM + LF**：PS 5.1 按 ANSI(GBK) 解码，本轮加入的中文注释里 GBK 前导字节把行尾 0x0A 当后半个字吞掉 ⇒ `$text = $text -replace …` 整行被并进上一行注释、**从未执行**；报错行号 84 而文件里是 89（GBK 解码后 255 行 vs UTF-8 260 行），这才是「守卫误报」的真相。
- 中间尝试 BOM+CRLF 反而弄坏了 runner：该脚本内部有按「字面换行」构造的正则作用在 `-split "\`n"` 得到的文本上，改 CRLF 会让末尾花括号正则失配，实测把 staged 文件编成 `EtgMultiplayerUdpTransport.offline.cs(248,1): error CS1022: 应输入类型、命名空间定义或文件尾`。
- 最终：**补 UTF-8 BOM、保持 LF**。⇒ 本文件是 R2「.ps1 = BOM + CRLF」的**有意例外**（BOM 必须有，行尾必须 LF）。

### 修改文件

| 文件 | 字节 | 行 | 编码 | sha256 前 16 |
| --- | --- | --- | --- | --- |
| `src/EtgMultiplayerCheckpointTransfer.cs` | 24729 | 468 | noBOM + LF | `98229821999bc008` |
| `tests/CheckpointSenderTests.cs` | 22280 | 379 | noBOM + LF | `f4dfc6286dcc5018` |
| `tests/test_checkpoint_sender.ps1` | 5146 | 84 | BOM + CRLF | `dca4820fd0d661ca` |
| `tests/R12ContractTests.cs` | 20130 | 341 | noBOM + LF | `6be78854bb0113d7` |
| `tests/test_r12_contracts.ps1` | 16017 | 260 | BOM + LF（有意例外） | `f685993a99488b51` |

### 验证结果

| 门 | 命令 | 读数 |
| --- | --- | --- |
| 游标夹具 | `tests/test_checkpoint_sender.ps1` | `CHECKPOINT_RESULT pass=5 fail=0`（exit 0），run=`build/next-round/checkpoint-sender-20260928-182513-978` |
| 改前对照（哨兵回退） | 同上 + `-Source build/next-round/checkpoint-witness-prefix-src/EtgMultiplayerCheckpointTransfer.cs` | `CHECKPOINT_RESULT pass=4 fail=1`：`FAIL C04 checkpoint sender assertion failed: past the lost-receipt safety interval the repeat is allowed again (expected 2, got 1)`，run=`build/next-round/checkpoint-sender-witness-prefix-20260928` |
| Adapter 夹具 | `tests/test_steam_sockets.ps1 -Mode Adapter -CandidateSources <8 个产品源>` | `pass=59 fail=0 blocked=0`、`STEAM_SOCKETS_EXIT 0`，run=`build/next-round/steam-sockets-20260928-182543-113-a2df3e8d` |
| Native 桥 | `… -Mode Native -CandidateSources <6 个产品源> -BridgePath native/steamnet_bridge/build/x64/Release/etgm_steamnet_bridge.dll` | `pass=10 fail=0`，N01 `buildId=2026092801 sdkHeaderId=SteamworksSDK165:013/004 exports=27 dtos=29 abiVersion=4`，run=`build/next-round/steam-sockets-20260928-183421-295-c5ade5be` |
| 可达性 + 策略门 | `tests/test_opcode_reachability.ps1` | `rows=129 audited=129 planned=0 deltas=52 reasons=0`；`COVERAGE declared=130 classified=129 unclassified=1`（信封）；`GATE_EXIT=0` |
| R12 契约 | `build/make_candidate.ps1 -Note …` → `tests/test_r12_contracts.ps1 -CandidateManifest build/candidates/r8-a29cf6bcf26c-p79-8899e5.json` | `CANDIDATE r8-a29cf6bcf26c-p79-8899e5 inputs=426`；`R12_RESUME_GUARD control_missed=0 reasons=0`；`R12_RESULT infra=PASS protocol=79 recovery=6 failures=0`，run=`build/next-round/r12-contracts-20260928-183343-550` |
| R13 契约 | 同上 manifest | `R13_RESULT infra=PASS protocol=79 recovery=6 failures=0`，run=`build/next-round/r13-contracts-20260928-183420-539` |
| 插件编译 | `build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`（0 个 `error CS`） |

### 遇到的问题

1. 夹具首版把脚本化发送桩的空队列默认成 `Sent` ⇒ 一次调用就把整份 payload 走完（C01 游标折回 0、C02/C03 断言全错）。改成默认 `Failed` + `checkpointUnscriptedSends++`，用例必须把每次尝试都脚本化。
2. 抽取型夹具的编译依赖链要一次凑齐：`EtgMultiplayerProtocol.cs` 需要 `ReliableTransactionReceiver`（⇒ 加 `src/EtgMultiplayerReliableStream.cs`）、`src/EtgMultiplayerBaselineTransfer.cs` 需要 `FrameWorkGovernor`（⇒ 加 `src/EtgMultiplayerWorkScheduler.cs`）、`BuildCheckpointPacket` 需要跨 partial 的 `Magic`/`ProtocolRevision`（⇒ 从另外两个文件抽常量）。
3. R12 脚本改 CRLF 后编译失败（`error CS1022`），暴露出该脚本对自身行尾的隐性依赖；最终只补 BOM、保持 LF。

### 诚实边界

- C04 的「哨兵在 t=0 完成」是**离线**证明；真实会话里 `Time.unscaledTime` 何时接近 0 取决于加载时序，未在真机复现。
- 检查点发送的其它环节（`Peer.hostResumeSender` 的建立与重连挂起）不在抽取范围内，其证据仍是 R05/R07 的既有套件。
- R12 改绑回环只影响离线夹具；**产品**在游戏内仍绑 `IPAddress.Any`，首次运行时 Windows 仍可能为游戏 exe 询问一次网络权限（这是 LAN 联机的正常语义）。
- 运行时双账号门（P2/P3/P4/P5）与 T25 仍需真实多端环境。

### 下一步计划

1. 剩余可抽取 T 项：T10（坏 envelope：`src/EtgMultiplayerProtocol.cs:775-824` 的 `EnvelopeCodec.TryRead/Write` 已在 Adapter 源集内但零用例）与 T20（`src/EtgMultiplayerMod.cs` 的 `TrySendTo` 首行 `localSessionLeftNatively` 闸门）按同样手法补。
2. P5 仍需双账号环境；T25/T26 残余需要运行时。


---

## T10/T20 信封解码与上行发送边界的离线证据（用例 A64 + 抽取式夹具 `test_send_boundary.ps1` + D01–D06）✅（离线，只改测试）

**任务**：上一章把 T10（世界信封层的坏包）与 T20（native 退出与发送边界）标为 ⚠️ 部分，并写下了两条可离线闭合的路径。本批按那两条路径把缺口补上：T10 用 Adapter 用例打 `src/EtgMultiplayerProtocol.cs` 的**真实** `EnvelopeCodec`；T20 用「抽取产品方法体 + 手写 partial 桩」的夹具（同 `tests/test_steam_binding.ps1` / `tests/test_checkpoint_sender.ps1` 手法）打 `src/EtgMultiplayerMod.cs` 的**真实**发送闸门。**产品源码本批零改动**。

### 完成内容

1. **T10 用例 A64**（`tests/steam-sockets/ReviewFixTests.cs`）：合法 run 信封往返逐字段（EnvelopeType/Scope/Floor/SessionEpoch/WireSessionId/OriginBindingId/InnerOffset/InnerLength）；最大合法内层（`WireProtocol.MaxInnerPayload`）刚好占满 `DatagramBudget`；`Write` 的三个异常（超预算 `ArgumentException`、null `ArgumentNullException`、未知 scope `ArgumentException`）；逐条拒收并核对**确切错误串**：null-datagram / short-datagram(`EnvelopeSize+4`=40) / oversize-datagram(`DatagramBudget+1`) / bad-magic / not-envelope / unknown-scope / reserved-nonzero / inner-length-mismatch（±1 两向）/ scope-mismatch（run 信封里塞 control 类型与反射找到的未注册 floor 类型）；反射读私有 `RunScopedTypes`/`ControlScopedTypes` 断言每个类型只在自己 scope 合法、无重复、总数 ≥40、`ScopeOf(MsgWorldEnvelope)==ScopeUnknown`。
2. **T20 抽取式夹具**（`tests/test_send_boundary.ps1` + `tests/SendBoundaryTests.cs`）：抽取 `src/EtgMultiplayerMod.cs` 的 5 个**真实方法体** `SendTo`/`TrySendTo`/`InnerTypeOf`/`ChannelIdOf`/`PeerLocalBulkPaused`，另按名抽取 `src/EtgMultiplayerWorld.cs` 的两个**别名常量** `MsgWorldEnvelope`/`WorldEnvelopeSize`（不自己抄值）；夹具手写 partial 桩：`localSessionLeftNatively`/`activeTransport`/`workGovernor`/`peers`/内部 `Peer`/`Time.unscaledTime`/12 个发送计数器/3 个记录桩（`LogBoth`/`ProfileSend`/`NotePeerTrace`），外加 `ScriptedTransport : ITransport`（可脚本化返回任意 `SendResult`）与真 `SteamSocketsTransport` 场景。
3. **D01–D06 用例语义**：D01 原生退出闩锁（首行闸门 ⇒ `NotConnected`+`nativeLeaveSendsBlocked`，`sendAttempts` 不增、传输零调用，闩锁后**新**提交同样被挡）；D02 空包与 4 字节包 ⇒ `InvalidPacket`+`sendInvalidPackets`+`SEND REJECTED` 限频日志；D03 表驱动（未入表 `0xFF` ⇒ `InvalidPacket`+`sendUnknownOpcodes` 且不触达传输；`0x01`/`0x0E`/`0x02`/`0x48` 经真表决定 channel/delivery；**世界信封包按内层 opcode 解析**且整包交给传输；真 adapter 上 lane = `LaneOf(State)`）；D04 Bulk 暂停两路（SDK 拥堵锁存 / governor 本地账 `PeerPendingPauseBytes+1024`）⇒ `WouldBlock` 且**不试 native**，同 peer 的 State 照常 Sent，无本地账的 peer 不被拦；D05 九种提交的分账（无传输 ⇒ `sendErrors`+`packetsOutDroppedNoTransport`；七种结果原样返回 + 各自计数）；D06 Sent/BufferConsumed 记账（`packetsOut`、`lastTxAt`、`datagramsSentTo` 及其 `uint.MaxValue` 饱和、`ProfileSend` 长度、trace 的 (peer,type,channel,tx)、offset 0/count 原样）。
4. **门禁**：Adapter **60/60**（59→60 = A64）、夹具 `SEND_BOUNDARY_RESULT pass=6 fail=0`、Native 10/10、策略门 `GATE_EXIT=0`、候选 `r8-22e60a58fc48-p79-53e4b4`（inputs=428）+ R12/R13 `infra=PASS protocol=79 recovery=6 failures=0`、`build_and_run.ps1 -BuildOnly` = `BUILD-OK NOT-DEPLOYED`。

### 修改文件

| 文件 | 字节 | 行数 | sha256 前 16 | 说明 |
| --- | --- | --- | --- | --- |
| `tests/steam-sockets/ReviewFixTests.cs` | 131759 | 1915 | `1f17f6f889a0477f` | 新增 A64 + 6 个 helper（noBOM+LF） |
| `tests/SendBoundaryTests.cs` | 30426 | 526 | `a55746c4a9999f4d` | 新增夹具（noBOM+LF） |
| `tests/test_send_boundary.ps1` | 4440 | 73（CRLF） | `09238e83badf00f5` | 新增 runner（BOM+CRLF，`Parser::ParseFile` = PARSE-OK） |
| `src/EtgMultiplayerMod.cs` | 428811 | 7005 | `dcb704635d81668e` | **未改动**（抽取源，BOM+LF） |
| `src/EtgMultiplayerWorld.cs` | 85114 | 1347 | `6507d4c252b18d0d` | **未改动**（只抽两个别名常量，BOM+CRLF） |
| `src/EtgMultiplayerCheckpointTransfer.cs` | 24729 | 467 | `98229821999bc008` | **未改动**（T17/T21 的哨兵修复已在上一批，noBOM+LF） |

### 验证结果

| 门 | 结果 | 证据 |
| --- | --- | --- |
| 发送边界夹具 | `SEND_BOUNDARY_RESULT pass=6 fail=0` | `build/next-round/send-boundary-20260928-185028-166` |
| Adapter 套件 | `pass=60 fail=0 blocked=0`，`STEAM_SOCKETS_EXIT 0` | `build/next-round/steam-sockets-20260928-185136-848-78b82944` |
| Native 套件 | `pass=10 fail=0`（N01 `buildId=2026092801 sdkHeaderId=SteamworksSDK165:013/004 exports=27 dtos=29 abiVersion=4`） | `build/next-round/steam-sockets-20260928-185145-925-348a676f` |
| 可达性/策略门 | `rows=129 audited=129 planned=0 deltas=52 live=Control:15/State:5/Bulk:4/Event:fallback reasons=0`、`coverage declared=130 classified=129 unclassified=1`、`GATE_EXIT=0` | `tests/test_opcode_reachability.ps1` |
| 插件编译 | `BUILD-OK NOT-DEPLOYED`（无 `error CS`） | `build_and_run.ps1 -BuildOnly` |
| 候选与契约 | 候选 `r8-22e60a58fc48-p79-53e4b4`（inputs=428）；R12/R13 `infra=PASS protocol=79 recovery=6 failures=0` | `build/candidates/r8-22e60a58fc48-p79-53e4b4.json`、`r12-contracts-20260928-185214-939`、`r13-contracts-20260928-185216-269` |

### 遇到的问题

1. Adapter 首跑 `RUNNER_ERROR C# 5 compilation failed`（`build/next-round/steam-sockets-20260928-185119-410-e64c1b37`，34 条 `CS0246/CS0103` 全指 `FrameWorkGovernor`/`BaselineTransferTracker`/`CheckpointRetryPolicy`）：是我漏传了 `-CandidateSources` 的后两个产品源（`src/EtgMultiplayerWorkScheduler.cs`、`src/EtgMultiplayerBaselineTransfer.cs`，A49–A52 依赖它们）⇒ **Adapter 模式的候选源是 8 个产品文件，不是 6 个**；补齐后 60/60。
2. 夹具首跑 `CS0176`（`lastTracePeer` 等静态桩被实例引用访问）⇒ 静态成员必须裸名引用。
3. 两处断言是**我方算术错**，不是产品缺陷：D05 里「每个提交都触达传输」实际是 **7**（`activeTransport==null` 的那次在闸门就被挡下）；D06 第三包忘了把 `Scripted.Next` 复位成 `Sent`（前一段留的是 `BufferConsumed`）。

### 诚实边界

- 本批**只改测试**：`src/` 下所有文件字节未变（见上表 hash）。
- 抽取式夹具证明的是**闸门顺序、结果分账、背压不触达 native、结果原样返回**；传输、peer 台账、日志与 profile 都是夹具桩 ⇒「`PeerSendable`/`IsPeerConnected` 在真机上的取值」「Steam 回调驱动 `localSessionLeftNatively` 置位」（`src/EtgMultiplayerMod.cs` 的 `TickNativeSessionExit`）仍无离线证据。
- A64 覆盖的是解码器本身；「拒绝计数 `envelopeRejects` 是否落在每帧 2ms 墙钟预算内」（`src/EtgMultiplayerWorld.cs:520`）依赖 Unity，仍无离线证据。
- P2/P3/P4 的运行时四端门与 P5 全部仍未过（双账号环境）。

### 下一步计划

1. T10/T20 已闭合 ⇒ 覆盖计数 **24/28**；剩余 4 项：T21（楼层屏障残项与重连重开 transfer）、T25（真实 SDK lane/多端）、T26（Sockets 安装侧残项）需要运行时或更深抽取，T09 结构性不适用。
2. P5（§15.1 机械删除 Legacy + §14.4 真实四端回归/弱网指标）仍需双账号环境；届时一并补 P2/P3/P4 的运行时门与首轮验收。

---

## 第二轮 S2 修复（2026-09-28，已复现缺陷的离线修复）

### 授权与范围

本轮接续第二轮复审，用户要求“先开始修，记到 MD”。只修改 mod 源码、离线测试与本文；没有部署，没有启停游戏，没有切换 Steam 账号，没有更改零售 Steam DLL/AppID，没有安装虚拟机，没有删除 Legacy 或切换默认后端。

- 复审依据：`docs/SteamNetworkingSockets第二轮复审与修改细则_2026-09-28.md`。
- 原复审冻结树：`build/next-round/sns-review2-20260928-190127`；结束前逐项核验其 `inputs.csv`：**413 checked / 0 changed**。本轮反向对照输出在当前工作树，不写回冻结树。
- 修前备份：`build/next-round/s2-fix-backup-20260928-192553`，含原始文件和 `inputs.csv`；后补复制的 `AdapterTests.cs` 修前 SHA256 为 `5CCDC912570FE19D1EC327EF53C31CDDA20A84BFC3C50BE1F2DFDB623A0F69C1`。
- 无 Git 仓库；使用冻结文件逐项比对和 `git diff --no-index` 检查变更，没有回退其它工作。

### 修复内容

1. **S2-01：snapshot 和待提交窗口分账。** `BaselineTransferTracker` 以 transfer ID 共享不可变分片，按引用计数回收；单快照和 tracker 内全部快照各受 4 MiB 上限约束。每 peer 仅预装最多 64 KiB 的网络待提交窗口，长度包含 world envelope。`nextToStage` 与发送 `cursor` 分离，SDK 接受后精确释放当前 wire bytes，再补下一分片；WouldBlock 不推进也不扣账。`TrySendTo` 不再用本地高水位阻塞排空，SDK 拥堵闸门保留。取消、准入失败、断连和完成回收均归还已预装字节。未修改 128/256 KiB 的 governor 阈值。
2. **S2-02：目标独立准入和回收。** 去掉任意 ActiveCount 阻挡所有 requester 的入口条件，`CanOpenBaselineTransfers` 按目标 handle/slot/floor 判断；缓存复用在昂贵生成的 2 秒节流之前，不刷新生成时间。每帧先登记全部流等待，再轮转发包，总发送上限仍是 8。楼层屏障在 Send/Suspended/Complete 分流前运行；挂起立即归还 pending，30 秒无进展的挂起或未确认完成对象可退休。`DiscardConnectionWork` 按旧 handle 放弃基线，门厅保位先清连接工作再清 handle；换楼、ClearPeerState、OnDestroy 均同步清发送端和缓存，不依赖下一帧。Applied 退休校验 handle、floor、transfer ID、Finished，旧 ACK 不删除同槽位新对象。
3. **S2-03：真正结束旧传输，同时保留恢复身份。** 第 32 次可靠本地丢失时，先标记 `transportRecoveryPending` 并以旧 handle 去重排队；发送、PeerSendable 和 HandlePacket 拒绝该对象继续派发。`ProcessTransportRecovery` 在顶层 tick 安全位置执行，重新核对字典映射与对象/handle，摘表、清 deferred、关闭该 peer，再复用门厅保位或既有 DropConnection。客户端清连接工作并通知真实 lobby 状态机进入 Suspended，保留原退避；不在接收/广播枚举内递归重连，也不走主动离开的释放身份路径。
4. **S2-04：当前对象失去归属后立即退休。** 事件核验与轮转对账的 Mismatch 分支统一清 managed 映射和 staging，至多排一条本地 Failed，不能继续 Connected 或进入 native send；不 raw-close 已属其它 token 的对象。send/accept 操作前另做当前归属查询，旧回调 token 过滤保持不变。**未更改 native ABI**，这不是 query+send/accept 的原子校验。
5. **维护测试语义。** A21 将“当前 identity 已变还保留 Connected”的旧期望改为退休且不误关；A50 改为挂起即释放字节、超时退休；D04 改为本地生产暂停不能堵住排空。删除产品中已不用的 `PeerLocalBulkPaused` 与 `sendBulkPausedLocal`；普通发送边界 runner 改为抽取 4 个方法。历史测试日志和旧章节不改写为新行为。

字节口径：`SnapshotBytes` 是 tracker 保留的内层分片存储；`TotalRemainingBytes` 是所有 peer 尚未提交的内层工作量；governor 的 peer/global pending 是已预装的 wire bytes。`goopBaselineLastDatagrams` 的缓存另受单快照 4 MiB 限制，与当前 transfer 通常共享同一数组；缓存指向另一快照时，缓存加 tracker 最多可保留 8 MiB 载荷，另有数组/对象开销。此处不声称进程总内存只有 4 MiB。governor 的 BulkTransfersStarted/Done 现在可能按滑窗分片预约计数，不能把它们解释成完整应用快照数。

### 修改文件

以下路径相对 `multiplayer_mod/`；完整前后 hash 见 `build/next-round/s2-final-20260928-1949/changed-inputs.csv`，新增测试、候选、产物 hash 见同目录 `supplemental-inputs.csv`。

| 文件 | 本轮职责 | 修后 SHA256 前 16 |
| --- | --- | --- |
| `src/EtgMultiplayerBaselineTransfer.cs` | 共享存储、滑窗、精确释放、handle/floor/Applied 校验 | `D09F4939789B0C53` |
| `src/EtgMultiplayerGoopBaseline.cs` | 目标准入、缓存节流、轮转 drain、清理与 ACK 入口 | `06761D84EF0EEE61` |
| `src/EtgMultiplayerGoop.cs` | 换楼同步清发送端 | `3B43FFC8E3BCAB78` |
| `src/EtgMultiplayerMod.cs` | 生产/排空分离、故障队列、安全汇合点、发送隔离、卸载清理 | `C02186804363CD6A` |
| `src/EtgMultiplayerSession.cs` | 收包隔离、连接和全会话清理 | `17DCEA3CBE9E2686` |
| `src/EtgMultiplayerFoyerLobby.cs` | 保位前保留旧 handle 用于清理 | `692C7E1EACA2039A` |
| `src/EtgMultiplayerSteamSocketsTransport.cs` | Mismatch 退休、操作前归属查询 | `820CD2075AEE04A3` |
| `tests/steam-sockets/AdapterTests.cs` | A21 期望更新 | `A9C34A954BFC4146` |
| `tests/steam-sockets/ReviewFixTests.cs` | A50 释放与过期期望更新 | `6E7343384B66F095` |
| `tests/SendBoundaryTests.cs` | D04 与隔离字段；保留旧源码编译所需的测试字段 | `2E80519BF062532A` |
| `tests/test_send_boundary.ps1` | 当前发送边界抽取清单 | `63CFDC1DFE49F9B9` |
| `tests/S2IntegrationTests.cs`（新增） | S201–S210 + R201–R205 | `7626CABAACBF00B3` |
| `tests/test_s2_integration.ps1`（新增） | 原样方法抽取、当前/冻结源码编译、独立证据目录 | `E56D291FEFC0DBB3` |
| 本 MD | 状态与完整实施记录 | 文档单独留 hash，不参与候选产品校验 |

### 验证结果

全部命令从 `multiplayer_mod/` 执行；脚本使用 Windows PowerShell 5.1。表内短目录均位于 `build/next-round/`。

| 项目 | 最终结果 | 证据目录 / 日志 |
| --- | --- | --- |
| 当前 S2 组合套件 | **15 PASS / 0 FAIL**，`productVerified=false` | `s2-integration-20260928-194713-312-ca39048d/run.log` |
| 冻结修前源码，同组 R201–R205 正确期望 | **0 PASS / 5 FAIL**，预期的反向对照退出 1 | `s2-integration-20260928-194713-403-8158bdba/run.log` |
| Adapter | **60/60** | `steam-sockets-20260928-194713-496-982ed42b` |
| Native loader | **10/10**；ABI 4 / 27 exports / 29 DTO | `steam-sockets-20260928-194713-494-ca3059ec` |
| 发送边界 D01–D06 | **6/6** | `send-boundary-20260928-194713-519` |
| 绑定 B01–B06 | **6/6** | `steam-binding-20260928-193739-784` |
| 准入 A53–A56 | **4/4** | `steam-admission-20260928-193739-831` |
| 检查点 C01–C05 | **5/5** | `checkpoint-sender-20260928-193739-900` |
| opcode/策略门 | exit 0；unreachable=0，rows=129 / audited=129 / planned=0 / reasons=0 | `s2-policy-20260928-194737.log` |
| 完整产品编译 | **BUILD-OK NOT-DEPLOYED**；仍有既有 warning，无编译 error | `s2-build-20260928-194712.log` |
| R12 | **infra=PASS / failures=0** | `r12-contracts-20260928-194828-640` |
| R13 | **infra=PASS / failures=0** | `r13-contracts-20260928-194828-799` |

组合测试实际覆盖：

- S201：63/64/65、127/128/129、255/256/257、1024 KiB 合成 GoopChunk 载荷均经真实 tracker/governor/drain/send boundary 排空；每条 1024B 内层包实际发送 1060B；pending 峰值 **64660B**，无双重释放；SDK accepted 后仍等待 Applied。
- S202：真实 adapter + DTO fake 的 WouldBlock 保留游标和 pending，同帧不忙重试，解除后发完。
- S203/S206：第二 peer 准入与共享存储、轮转；Send/Suspended 换楼回收、无后续 tick 的主动清理、同槽位新 handle、迟到清理/旧 ACK/错楼层 ACK/提前 ACK 拒绝、挂起过期。
- S204/S207：当前 token 改变，分别在 Pump 后和 send/accept 前核验，旧 peer 不触达 native send/accept，不误关新归属。
- S205：31 次不升级，真实 BroadcastPacket 内第 32 次触发升级，枚举不中断；去重、隔离、摘表、close 恰一次；运行中稳定参与者与门厅保位保留。
- S208：3 个真实 adapter peer，其中 1 个 SDK 积压；2 个健康 peer 从第一帧均获服务且游标差不超过 1，完成 257 KiB；Control/Event 对慢端仍能发；慢端解除后排空。
- S209：本地生产暂停、global staging 满额拒绝与回滚、其它生产者字节不受误清、4 MiB 共享 snapshot 不重复记账、超存储上限的新 snapshot 拒绝。
- S210：真实 SteamLobbySession 从合法 metadata 进入 Playing 后，可靠丢失升级进入 Suspended；保留 host，遵守 BeginReconnect 的退避，连接重建阶段为 BaselineSync 而非直接 Playing；旧排队动作不误关替换对象。
- R201–R205：使用修前/修后共同 API 的正确期望，分别捕获 129 KiB 自锁、257 KiB 无法打开、挂起跨楼层不退休、已知 mismatch 仍 Connected、可靠丢失升级不摘连接。新版本额外调用真实安全汇合点，旧版本没有该方法，不用替代实现伪造恢复。

可复跑命令：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\test_s2_integration.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\test_s2_integration.ps1 -SourceRoot .\build\next-round\sns-review2-20260928-190127 -RegressionOnly
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\test_r12_contracts.ps1 -CandidateManifest .\build\candidates\r8-11f5db335cc0-p79-24d207.json
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\test_r13_contracts.ps1 -CandidateManifest .\build\candidates\r8-11f5db335cc0-p79-24d207.json
```

第二条命令**应该失败 5 项**，它是修前负对照，不是修后回归。每次生成新证据目录，不覆盖历史日志。

### 失败尝试与修正

1. Adapter 初次 **58/60**（`steam-sockets-20260928-192958-591-ef0de3d5`）：A21/A50 的旧断言要求保留不匹配连接、挂起字节及永久挂起对象，与本次修复目标冲突。按新契约调整断言后 60/60；不删失败证据。
2. 组合脚本首轮常量抽取失败：`PeerTimeout` 实际在 Session 文件，修正来源后首批 7/7（`s2-integration-20260928-193714-331`）。
3. 扩展测试第一次并行运行时，两次毫秒时间戳碰撞，生成源码目录共用导致当前编译缺方法；`s2-integration-20260928-194215-977` **不可作为独立验收证据**。输出目录加入 GUID 后隔离；随后一次 PowerShell 换行语法错误也已修正。
4. S208 首次 **14/15**（`s2-integration-20260928-194334-935-68f8dbfb`）：夹具在同一时刻改 stats 后立即 Pump，误以为会绕过产品 1Hz 采样节流。把 fake 时钟推进到下一采样点后 15/15；产品统计节流未改。

### 候选与边界

- 候选：`build/candidates/r8-11f5db335cc0-p79-24d207.json`，protocol **79** / recovery **6** / inputs **430**。
- 新构建 DLL SHA256：`11F5DB335CC096B6E08CEA232BAF94F91CF23B46684A5D29F5D5477A3CFB6C53`。
- 当前游戏安装目录 DLL SHA256：`4886AC719AB236D7E44DA8BDE52F8907771E05C35A5F60F75214F10321251E21`，**未替换为新构建**。
- native bridge SHA256：`326920DDDBABBFB42704E18EA3F0FE280603D884AA7B4AB5102D1881C3932608`，本轮未改；Native 10/10 是装载/布局/失败路径测试，不是跨账号连通证明。
- 候选生成器不收集 `tests/steam-sockets/` 子目录；本轮 Adapter 证据自身与最终 supplemental/changed 清单记录其输入，不能只凭 candidate 的 430 项冒称覆盖所有测试源。

**未完成的验证，不计为本轮已通过：**

1. 合成 GoopChunk 不是有效完整光栅；World 包装调用真实 EnvelopeCodec，但游戏生成缓存入口、Goop 解码/安装、真实 Applied 和新 handle 完整恢复握手未端到端跑。`CanOpenBaselineTransfers`/`OpenBaselineTransfers` 是真实方法，昂贵的 `SendGoopBaseline` 生成过程只静态核对。
2. Receive backlog 测试直接向真实 `NoteUntoleratedDrop` 注入可靠丢失，没有执行完整 `PumpReceive` 的 hard deadline/拒收/排队组合；HandlePacket 当帧隔离与 ClearPeerState/OnDestroy 生命周期挂接有构建和静态证据，不冒充 Unity 实机覆盖。更多 teardown/Complete 跨楼层组合仍可补。
3. S210 验证真实 lobby 状态机，不代表已经真实拨号和安装完恢复基线。close 失败沿用 adapter fatal 契约，尚无新增“故障升级遇到 checked close 失败”的组合用例。
4. S2-04 修复**已观察到**的归属失效，并增加 send/accept 前查询；若对象在该查询之后、native 操作之前改变归属，本轮 ABI 4 没有 expected-token 字段提供原子保障。逐包查询的真机开销也未测。后续若要封闭该竞态，需要成套升级 native/managed ABI、layout、loader、probe 和错版测试，不能只改 DTO 一端。
5. 未跑真实双账号/四端、跨公网、弱网或 VM；P2/P3/P4 运行时门与 P5 仍未过。第二轮复审中关键事件溢出、所有不可丢生产者结果消费等额外待补证据也不因本轮通过而自动关闭。

下一步优先补完整 Receive backlog → 单连接恢复、Complete/退房生命周期和有效光栅 Applied 的离线组合，再按既有虚拟机双账号方案验证真实 managed adapter；未获授权不部署、不改用户 Steam 环境。

---

## 第三轮审查（2026-09-28，仅审查与留证）

用户最新要求“或者你再审查一轮看看”，因此本批没有继续修改产品。完整发现、定位、复现方法、修复建议和证据边界见 `docs/SteamNetworkingSockets第三轮审查_2026-09-28.md`；S3-01～S3-04 均是待修复，不改变上一轮具体用例的历史结果。

- 新增审查夹具：`build/next-round/sns-review3-20260928-200539/Review3Witnesses.cs` 与 `run_review3.ps1`；只在审查证据目录中，不修改正式测试或产品源。
- 最终反例：`run-20260928-201056-923-c2b01f61/run.log`，9 次检查中 3 个正对照 PASS、6 个缺陷场景 contract FAIL，harnessMismatches=0。退出 0 表示反例符合预期，**不是产品正确性 9/9**。
- 本轮 S2 回归：`build/next-round/s2-integration-20260928-200758-750-2cb41bd0/run.log`，15 PASS / 0 FAIL，productVerified=false。
- 本轮 Adapter 回归：`build/next-round/steam-sockets-20260928-201446-977-ebe53fee/run.log`，60 PASS / 0 FAIL / 0 BLOCKED，productVerified=false。
- 本轮最终 runner 的候选前后核验：430 项 / 0 改动；其 frozen-inputs.csv、fixture-inputs.csv 留下产品抽取源和夹具 hash。原进度文档在修改前另存为审查目录的 `progress-before.md`。
- 文档写入后的最终核验：审查目录 `candidate-final.csv` 为 430 项 / 0 改动，`review2-frozen-final.csv` 为 413 项 / 0 改动；不向上一轮冻结树写入证据。
- 失败尝试保留：第一次夹具编译缺少 ReliableTransactionReceiver 源码依赖；补齐后成功。缺分片用例又收紧为真实分片器生成两片，最终日志覆盖这个版本。
- 没有部署、启停游戏、切换账号、修改 Steam DLL/AppID、安装 VM、删除 Legacy 或切换默认后端；未做真实跨账号联机验收。

建议后续先处理 S3-01 完整安装确认和 S3-02 原生清理归属，再处理 S3-03 活跃哈希寿命与 S3-04 组装超时。事件队列溢出的实际可达性、完整 Receive backlog → 恢复及真实多端指标继续保留为测试缺口，不混写成已复现缺陷。

---

## 第三轮 S3-01～S3-04 修复（2026-09-28 23:00–2026-09-29，离线修复 + 双端宿主前哨）

按 `docs/SteamNetworkingSockets后续任务与验收清单_2026-09-28.md` 与第三轮审查的 4 项发现，本轮实际改产品代码、补正确性回归并保留“修前失败 / 修后通过”双跑证据。**只做 BuildOnly**：没有部署、没有启停游戏、没有切换 Steam 账号、没有删除 Legacy、没有切默认后端、没有操作 NAS/VM。

### 完成内容

**S3-01（P1）部分安装仍发送完整 Applied**（`src/EtgMultiplayerGoopBaseline.cs`）

- 缺陷（旧 `:1014`/`:1019`/`:1252`）：`HandleGoopBaselineEnd` 逐格转换时对无法解析的定义 `continue`，仍保存整份 aggregate 并记 verified ID；安装队列排空即发 Applied 并清 repair ⇒ 2 个非空格子只装 1 个也被确认完整。
- 修法：
  - 新增安装 claim 台账（`ResetGoopBaselineInstallLedger()` 复位 `clientGoopBaselineInstallId/Expected/Seen/Written/Dropped/Wanted/Covered`）。
  - End 逐格：`GoopWireCellToNative` 失败 ⇒ `clientGoopBaselineInstallDropped++`，该格不计入完成，并 `RequestGoopReplay("baseline-definition")`。
  - drain（`TickGoopBaselineInstall`）逐格核对 `queuedBaseline == clientGoopBaselineInstallId` 与目标 manager：manager 缺失 ⇒ `Dropped++` + 一次性有界日志 + 重拉定义；成功 ⇒ `Seen++`、`GoopNativeRestoreBatch` 写入数 `Written += written`。
  - 发布门由“队列空”改为覆盖判据 `claimInstalled = InstallId == clientGoopBaselineId && Dropped == 0 && Seen >= Expected && Written >= Seen && Wanted == Covered`（`Wanted/Covered` 在队列空后对 keep 集逐格 `GoopNativeTryRead` 实测）；不满足 ⇒ `goopBaselineInstallTimeouts++`（每个 claim 一次）+ 有界日志 + `RequestGoopBaseline("baseline-install")`。
  - 只有通过门才发 Applied、`MarkGoopBaselineVerified(id)`、清 claim 并把 phase 归 Idle；**故意不清 `clientGoopBaselineFloor`**（它是 Chunk floor 屏障的比较基准，清 0 会让无公告的杂散 Chunk 触发假重拉）。
- 与清单要求对应：区分“wire/aggregate 校验完成”与“实际安装完成”；未装齐不发完整 Applied；未知定义/安装失败留有界待办（drop 计数 + 一次日志 + 重拉）；未完成不写 verified、不清 repair；成功条件基于本次快照实际覆盖，不用队列空/累计计数代替。

**S3-02（P2）native context 兜底清理的归属**（`native/steamnet_bridge/src/etgm_steamnet_bridge.cpp` + `src/EtgMultiplayerSteamSocketsTransport.cs`）

- 缺陷：native 登记表只存 `uint32_t handle`，`EgmTrackConnection` 按 handle 去重无 token；managed 失配退休映射后 native 登记仍在，`EgmNet_CloseContext` 逐个裸 `CloseConnection` ⇒ 可能关掉复用同 handle 的新连接。
- 修法：登记项升级为 `EgmTrackedConnection { uint32_t handle; uint64_t token; }`（`g_trackedConnections[]`）；新增 `EgmUntrackConnectionIfOwned(handle, token)`、`EgmSnapshotConnections(...)`、`EgmCloseTrackedConnection(...)`（分类 gone / mismatched / unverified / close-failed / closed 并分别计数，4 个新计数在 `:455-458`）；`EgmNet_CloseContext` 循环改走该分类器（`:2152`/`:2197`/`:2204`）；SocketPair(`:2460`)/ConnectP2P(`:3592`)/AcceptConnection(`:3738`)/Claim(`:3848`) 传 token；checked-close 失配分支（`:3900`）只 `EgmUntrackConnectionIfOwned(connection, expectedToken)`，不再无条件保留裸登记。managed 侧新增 `NativeRegistrationIsStale(PeerRecord, EgmNetConnectionInfo)`（`src/EtgMultiplayerSteamSocketsTransport.cs:1468`），`FinishMismatchedRecord(PeerRecord, bool nativeRegistrationIsStale)`（`:1474`）仅在 raw handle 确实已丢 token 时调用 `EgmNet_CloseConnectionChecked(contextToken, record.Native, record.Token, EndReasonFor(DisconnectReason.ProtocolError), 0)`，非 OK 返回值记入 `lastError`；调用点 `:1221`/`:1391`/`:1502` 同步更新。
- 对清单第 6 条的偏离说明：**没有**改成“无条件调用 checked close”。Adapter A21 part B 要求不得关 raw handle（identity-only 矛盾），无条件调用会使该用例变红，故保留“先查询归属、只在失配且确实失去 token 时才退休”的语义。
- ABI：只改内部登记与计数，**未改导出契约**（仍 27 exports / ABI 4），因此 C 头、managed 生成区、loader、probe、错版测试不需要整体改版；但 `tests/steam-sockets/FakeBridgeExports.cs` 已同步忠实实现登记/`CloseContext` 语义，否则 managed 层测试会失去意义。

**S3-03（P2）活跃快照的确认哈希寿命**（`src/EtgMultiplayerGoopBaseline.cs`）

- 缺陷（旧 `:1335`）：`goopBaselineSentAggregates` 全局上限 8（`GoopBaselineSentHistory`），`RememberSentBaselineAggregate` 淘汰最旧时不看该 id 是否仍是活跃 transfer ⇒ B 连续完成 8 份新快照后，A 仍在信用期内的合法 Applied 被判 half-ready。
- 修法：新增 `PruneSentBaselineAggregates(uint keepId)` —— 只淘汰“非 keepId 且 `!BaselineTransfers().HasTransfer(id)`”的最旧项，全部受保护时不淘汰（尺寸上界 = 活 transfer 数 + 1，**内存硬上限保留，没有把 8 改大**）；新增 `ReleaseSentBaselineAggregate(uint id)` —— 在 `HasTransfer(id)` 仍真时直接返回，只有最后一个引用结束时才真正移除；`RememberSentBaselineAggregate` 改为 append 后调 `PruneSentBaselineAggregates(id)`；`HandleGoopBaselineApplied` 在 `NoteApplied` 成功退休后调 `ReleaseSentBaselineAggregate(id)`（多 peer 共享快照时为 no-op，不丢合法重复确认）。
- 回收出口：最后一个引用结束、超时、断连、换楼（`ClearGoopBaselineSender()` 清 last datagrams/outbox/stream 并 `AbandonAll()`）、卸载（`ClearGoopBaselineFloorState()`）均同步回收。

**S3-04（P2）未完成组装的看门狗**（`src/EtgMultiplayerGoopBaseline.cs` + `src/EtgMultiplayerGoop.cs`）

- 缺陷（旧 `:1095`/`:1103`）：`TickGoopBaselineWatchdog` 用 `clientGoopBaselineParts.Count == 0` 与 `Parts.Count >= Chunks` 提前返回 ⇒ 零分片、每块缺分片、缺 End 三类停滞在 TTL(3s) 保护之前返回；块字典条目数 ≠ 组装完整。
- 修法：新增显式阶段 `GoopBaselinePhase { Idle, AwaitingParts, AwaitingEnd, Installing }`（字段 `clientGoopBaselinePhase`）：Begin 置 AwaitingParts；有效分片推进 `goopBaselineProgressAt`（重复/无效分片不延长寿命）；所有块分片齐备置 AwaitingEnd；End 通过哈希校验置 Installing。看门狗按阶段判定“仍在等分片/等 End”并受 TTL 保护；安装阶段豁免（由发布门负责，避免与 claim 的升级路径互相打架）；`AbandonGoopBaselineAssembly()` 统一清理（换楼/取消/floor 变化/卸载）。
- `src/EtgMultiplayerGoop.cs` 的 `ClearGoopBaselineFloorState()` 追加 `clientGoopBaselinePhase = GoopBaselinePhaseIdle; goopBaselineProgressAt = 0f; ResetGoopBaselineInstallLedger();`。

### 修改文件（本批，SHA256 前 16）

| 文件 | 内容 | SHA256 前 16 |
| --- | --- | --- |
| `src/EtgMultiplayerGoopBaseline.cs` | S3-01 安装台账+发布门、S3-03 哈希寿命、S3-04 阶段与看门狗 | `ce4b7002c0fd9db1` |
| `src/EtgMultiplayerGoop.cs` | `ClearGoopBaselineFloorState` 复位 phase/进度/台账 | `d12b986b6b4577ff` |
| `src/EtgMultiplayerSteamSocketsTransport.cs` | S3-02 managed 归属核对与条件退休 | `2629983be6db9269` |
| `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp` | S3-02 登记带 token、清理分类计数 | `145bcb31b36ccab4` |
| `tests/S3BaselineWitnesses.cs`（新增） | S3 反例 9 条 + 正向 9 条（P301–P309） | `892f6ab2076a800d` |
| `tests/test_s3_baseline.ps1`（新增） | 产品方法原样抽取 + 冻结/当前双模式运行器 | `18ff871f9f8936fa` |
| `native/steamnet_bridge/tests/registry_fixture.cpp`（新增） | 7 用例执行真实 native 清理逻辑 | `15e33596e61ba13c` |
| `native/steamnet_bridge/tests/run_registry_fixture.ps1`（新增） | 前后对照编译+运行 | `3b17102e2056894c` |
| `tests/steam-sockets/FakeBridgeExports.cs` | 忠实 native 登记与 `CloseContext` | `8efa59f5c0e9900e` |
| `tests/steam-sockets/ReviewFixTests.cs` | 新增 A65 | `10e79c24678de1e4` |
| `tests/steam-sockets/run_s3_02_managed.ps1`（新增） | PS7 下的 Adapter 运行器（`test_steam_sockets.ps1` 在 Core 主动 throw） | `d65f3aa2cd6ee0d4` |
| 本 MD | 本节记录 | 不参与候选 |

### 验证结果（实际命令与日志）

- **S3 修前（冻结树）**：`pwsh -File tests/test_s3_baseline.ps1 -Prefix` ⇒ 3 正对照 PASS + 6 缺陷 contract FAIL、`harnessMismatches=0`；`build/next-round/s3-baseline-prefix-20260928-233003/run.log`。
- **S3 修后**：同套件 18 检查全 PASS（9 反例转正 + 9 新增正向），`harnessMismatches=0`；`build/next-round/s3-baseline-postfix-20260928-234639/run.log`。
- **S3-02 native**：`run_registry_fixture.ps1 -PreFix` ⇒ `checks=34 failures=8`（`s3-02-native-pre-verify-234831`，含 case02/03 裸关复用句柄与已消失句柄、case04 登记未保留、case05 陈旧登记未退休）；`-PostFix` ⇒ `checks=56 failures=0`（`s3-02-native-post-verify-234829`）。子代理首跑记录：`s3-02-native-pre-20260928-234548` / `s3-02-native-post-20260928-234548`。
- **S3-02 managed**：`run_s3_02_managed.ps1` 修前（旧 transport 源）`pass=60 fail=1`（`s3-02-managed-pre-verify-234843`）→ 修后 `pass=61 fail=0`（`s3-02-managed-post-verify-234842`）。
- **受影响套件复跑（5.1）**：Adapter **61/61**（`steam-sockets-20260928-235246-923-0fa75107`）、Native loader **10/10**（`steam-sockets-20260928-235319-792-7dbcb68f`）、S2 组合 **15/15**（`s2-integration-20260928-235255-316-81a1b5ba`）、发送边界 6/6（`send-boundary-20260928-235309-035`）、绑定 6/6（`steam-binding-20260928-235309-551`）、准入 4/4（`steam-admission-20260928-235310-059`）、检查点 5/5（`checkpoint-sender-20260928-235310-555`）、策略门 exit 0（`declared=150 values=130 reachable=130 unreachable=0`、`rows=129 audited=129 planned=0 deltas=52 reasons=0`，`build/next-round/s3-policy-20260928-235411.log`）。
- **完整产品编译**：`& './build_and_run.ps1' -BuildOnly` = `BUILD-OK NOT-DEPLOYED`；候选 `r8-92ce94603495-p79-3000eb`（inputs=432）；R12 `infra=PASS protocol=79 recovery=6 failures=0`（`r12-contracts-20260928-234903-125`）、R13 同口径（`r13-contracts-20260928-234904-460`）。
- **不能跑的**：`tests/test_r4_contracts.ps1` 在 BuildOnly 下主动报 `build/deployed mismatch`（`tests/test_r4_contracts.ps1:32` 要求 `build/EtgMultiplayerMod.dll` 与已部署 DLL 同 hash）；R12/R13 首行 `if ($PSVersionTable.PSEdition -eq 'Core') { throw ... }` 要求 5.1，与“agent 命令一律 PS7”规则冲突，属已知阻塞。

### 组合测试的实际覆盖（诚实边界）

- S3 抽取式夹具的 `GoopWire`/tracker/governor 是完整产品源；`ReadGoopBaselineId`、`GoopBaselineChunkKey`、`HandleGoopBaselineBegin/Chunk/End`、`GoopBaselineChunkReady`、`GoopWireCellToNative`、`TickGoopBaselineWatchdog`、`TickGoopBaselineInstall`、`HandleGoopBaselineApplied`、`RememberSentBaselineAggregate`、`CompactGoopInstallQueue`、`EnqueueGoopInstall`、`DropSupersededGoopInstall`、`ClearGoopBaselineSender`、`ClearGoopBaselineFloorState`、`RequestGoopReplay`、`RequestGoopBaseline` 等由 `tests/test_s3_baseline.ps1` **逐方法原样抽取**，`Get-One` 命中数 ≠ 1 即 `Extraction mismatch` 失败，不能靠近似实现通过。
- 仍是桩：Unity 时钟（`Time.unscaledTime`）、定义对象与名称解析、goop manager、native 写入（桩把交给它的格子全部写入并独立统计驻留数）、网络发送；模拟器与负载是测试侧构造，**不是真实 SDK 往返**。
- S3-02 native 夹具用实现 47 个虚函数的 `StubSockets` 满足真实 `ISteamNetworkingSockets` 接口，执行的是产品 native 清理逻辑本体，而不是 managed fake 的 `CloseConnectionCalls=0`。
- S3-01 的“安装边界失败”用产品自身的 drop/重拉路径触发（缺定义），不冒充真实网络丢包。
- 修后夹具版本由 `build/next-round/s3-baseline-postfix-20260928-234639/` 下的 `frozen-inputs.csv`/`fixture-inputs.csv` 记录输入 hash；候选生成器不收集 `tests/steam-sockets/` 与本节新增夹具，故候选 inputs（432）不包含它们。

### 遇到的问题与修正（保留教训）

1. 第一版发布门放在 `TickGoopBaselineInstall` 里，但该方法入口是 `if (GoopInstallQueued <= 0) return;` ⇒ 队列空的重入 tick 不会到达门；据此把 INSTALL_HOLD 断言改成“claim 保留 + 本轮同时举起两种升级 + 看门狗豁免”。
2. 第一版拒绝分支只 `RequestGoopReplay("baseline-install")`，而 repair 不会带回被移出队列的格子 ⇒ 改为 `RequestGoopBaseline("baseline-install")`（既走 repair，也重发快照 want）。
3. postfix 模式 CS0102 重复定义（phase/台账字段落在原字段抽取块内又被 `postFixFields` 追加）⇒ `postFixFields` 改为只做存在性断言。
4. 夹具缺 `GoopNativeTryRead` 桩（覆盖判据要用它）⇒ 补桩。
5. 新增的 9 条正向用例一度没注册进 `Main`（postfix 只跑 9 条）⇒ 补齐注册（postfix 应为 18 检查）。
6. `retiredReports == 2` 写死错误（8 份新快照各自退休也计数）⇒ 改为负载断言（id1 两次确认均被接受、最后引用结束后释放、`halfReadyRejects == 0`）。
7. S3-02 子代理最初的“无条件 checked close”与 Adapter A21 part B 冲突（identity-only 不得关 raw handle）⇒ 改为 `NativeRegistrationIsStale` 条件退休，A21 保持通过。
8. 运行器调用坑（可复用）：`-CandidateSources` 只传**产品源**，夹具由 runner 自动加入，且 `src/EtgMultiplayerSteamConnectFlow.cs` 也由 runner 自动前置（`tests/test_steam_sockets.ps1:61`），重复传入会 CS0101/CS0102；`-File` 后接逗号列表会被当成一个路径，必须 `-Command "& 'script.ps1' -CandidateSources 'a','b'"`。

### 候选与边界

- 候选：`build/candidates/r8-92ce94603495-p79-3000eb.json`，protocol **79** / recovery **6** / inputs **432**。
- 新构建 DLL SHA256：`92CE9460349525B34B93244E6711F4756614462FA21915DF41A3E0E802CFEDFB`。
- 当前游戏安装目录 DLL SHA256：`4886AC719AB236D7E44DA8BDE52F8907771E05C35A5F60F75214F10321251E21`，**未替换为新构建**。
- native bridge：本轮改登记/分类逻辑，导出面未变（27 exports / ABI 4）；重建 DLL `build/next-round/s3-02-native-release-20260928-234532/etgm_steamnet_bridge.dll`，SHA256 `0AD4B4AAE2200C78FAB314B23BB33E3EAEAD9B30342A6380A9F5DECE315D785B`。Native 10/10 是装载/布局/失败路径测试，不是跨账号连通证明。
- 上一批候选 `r8-1aefd3ec7bb4-p79-a8ae39`（inputs=432）在 S3-02 改动落地前生成，已被本候选取代。

### 未完成的验证，不计为本轮已通过

1. **无真实 SDK 运行时证据**：S3-02 的清理归属只在 native fixture（真实接口 + 桩对象）与 managed fake 上跑过，没有在真实 Steam 会话上做“误关闭被复用的新句柄”实验。
2. **无双账号/四端/弱网/VM**：S3-01/03/04 是真实方法 + 桩环境的离线回归，真实丢包/乱序/大快照下的安装完成率、哈希寿命与看门狗行为未测。
3. S3-04 的“慢但持续进展的大传输”只做了时间推进断言，未做真实吞吐长跑。
4. `Wanted/Covered` 用 `GoopNativeTryRead` 假设 native 读取与写入同一 map；真实 Unity 侧管理器替换/跨场景重载的生命周期未核对。
5. S3-01 的“重复 End/Applied 不重复应用”“取消/换楼清理准确”由 P302/P304 覆盖，但真实换楼风暴下的组合未测。
6. 清单中的 **V01–V05 与 H01 尚未开始**（本轮只完成 S3-01～S3-04）：真实接收积压→恢复全链、安装与全部清理出口组合、关键事件溢出可达性、不可丢生产者的 WouldBlock/NotConnected/Failed 处置、最终 native/协议契约核对、双端托管宿主。

### 下一步

1. 推进 H01：复用 `native/steamnet_bridge/managed/SteamPairHost.cs`/`SteamPairSession.cs` 与 `build_managed_host.ps1`，用两个已登录账号在 AppID 480 上跑真实 adapter/清理路径（VM 由用户接手，未获指示不操作 NAS/VM）。
2. V01–V05 的离线可推进项：完整 `PumpReceive` → 单连接恢复组合、安装/退订/退房组合清理出口、关键事件溢出可达性、不可丢生产者结果处置、native/协议契约终核。
3. 解决工具链冲突：把 `tests/test_steam_sockets.ps1`（及 R12/R13）适配 PS7，或在规则里明确例外，解除“一律 PS7”与 5.1 契约脚本的阻塞。

---

## H01 双端托管宿主：排空盲点修复 + 离线回归 + precheck（2026-09-29 00:00–00:30）

清单 §7.9「宿主收尾盲点」：主机在**对端已断开**分支把「没有自身排空证据」当成 PASS（VM 上出现过主机失败关闭、VM 单端 PASS 的记录）。本轮只做离线可推进部分，`--live` 与 VM 由用户接手。

### 完成内容

1. 排空判据与关闭时序（`native/steamnet_bridge/managed/SteamPairHost.cs`）
   - 新增 `internal sealed class PairDrainException : Exception`（`internal readonly string Verdict`），catch 映射 `status = e.Verdict`、`exitCode = 5`、`detail`（`PEER_LOST` 文案写明 "peer loss is not drain evidence"）。
   - 新增纯判据 `internal static class PairDrain`：
     - `internal static bool IsOwnEvidence(bool connected, bool statsValid, long pending, long unacked, long polls, long pollsAtStart)` = `connected && statsValid && pending == 0 && unacked == 0 && polls > pollsAtStart`（本端仍连接、统计有效、队列/未确认为 0、读数相对本轮起点前进 —— 未知一律不算 0）。
     - `internal static string Verdict(bool ownEvidence, bool peerGone)` = `PASS` / `PEER_LOST`（对端消失且无自身证据）/ `DRAIN_UNPROVEN`。
   - 排空循环**保持原 break 条件**（`elapsed >= 1.1 && ((!connected) || (statsValid && pending == 0 && unacked == 0))`），改为同时采集 `pollsAtStart/pollsAtEnd`、有效样本数、新鲜样本数、首条自身证据时刻、对端消失时刻、最后 pending/unacked；报告新增 `finishDrain{ ownEvidence, evidenceAt, validSamples, freshSamples, pollsAtStart, pollsAtEnd, statsFailures, peerGone, peerGoneAt, lastPending, lastUnacked, completedAt, endedAt }` 与 `finish-drain-verdict` 日志；随后 `PairDrain.Verdict(...)` ≠ `PASS` 即抛 `PairDrainException`。
   - 编译坑：产品 `src/EtgMultiplayerSteamSocketsTransport.cs:239` 是 `public long PeerStatsPolls, PeerStatsFailures, PeerStatsCongestedSamples;` ⇒ 首版 `int pollsAtStart` 报 `error CS0266: 无法将类型”long“隐式转换为”int“`（+CS1502/CS1503，SteamPairHost.cs(335,359,360)）；已全部改用 `long`。
2. 验证器（`native/steamnet_bridge/tools/verify_pair_results.py`）：新增 `def validate_drain(report, role)`，在 `validate_endpoint` 的 `productVerified` 检查之后调用 —— 要求 `finishDrain` 是 dict、`ownEvidence/peerGone` 为 bool、`ownEvidence is True`、`evidenceAt > 0`、`validSamples/freshSamples >= 1`、`pollsAtStart/pollsAtEnd` 为 int 且 `pollsAtEnd > pollsAtStart`、`lastPending/lastUnacked == 0`、`peerGone` 时 `0 < peerGoneAt <= evidenceAt`（关闭时序断言）。
3. 离线用例（`tests/steam-pair/SteamPairTests.cs`）：`Duo` 夹具的会话部分抽成可复用 `internal void Connect()`（同一对 `SteamSocketsTransport` 上开一轮新会话），新增 4 个用例 —— `finish-drain-requires-own-evidence`、`reconnect-cycle-uses-a-fresh-token`、`retired-cycle-receipts-cannot-settle-the-new-cycle`、`looped-cycles-stay-clean`。后三个按可离线范围覆盖 H01 的「断连重连 / 旧 token 与 transfer 回执注入 / 循环清理」。

### 修改文件（sha256 前 16）

| 文件 | sha256 |
| --- | --- |
| `native/steamnet_bridge/managed/SteamPairHost.cs` | `626f00cf4a239276` |
| `native/steamnet_bridge/managed/SteamPairSession.cs`（未改，随包冻结） | `d721986bddf4a36d` |
| `native/steamnet_bridge/tools/verify_pair_results.py` | `d220a08485ccdbd0` |
| `tests/steam-pair/SteamPairTests.cs` | `9a34be8350856451` |
| `build/next-round/h01-blindspot-20260929/verify_drain_guard.py`（本轮见证脚本） | `958dbdf6eaf402a3` |

### 验证结果（全部离线，无 Steam / 无 VM）

- 宿主离线测试：`pwsh -NoProfile -File native/steamnet_bridge/build_managed_host.ps1 -Test` → exit 0，`STEAM_PAIR_OFFLINE passed=20 failed=0 realSteam=false realNetwork=false`（含 4 个新用例）；日志 `build/next-round/h01-blindspot-20260929/host-build-test5.log`；包 `build/next-round/steam-pair-20260929-002254-149-6a9a3d34/package`。
- 排空门离线见证：`python build/next-round/h01-blindspot-20260929/verify_drain_guard.py`（导入**真** `verify_pair_results.py` 的 `validate_drain`/`validate_endpoint`）→ `DRAIN_GUARD failures=0`，exit 0（日志 `drain-guard.log`）：
  - 修后合法主机记录 `ACCEPTED fixed-host record`；
  - 8 类非证据记录全部 `REJECTED`：对端消失且无自身证据、缺 `finishDrain` 记录、只有过期样本、无有效样本、仍有排队字节、仍有未确认字节、证据晚于对端关闭、`freshSamples` 非法；
  - 历史证据反例：**旧 VM 报告 `build/next-round/pair-diag-live-20260928-2235/join-result.json`（`status PASS / exitCode 0 / live True / cleanupOk True`）→ `REJECTED join: missing finish-drain evidence`**（同一份记录在修前能过 endpoint 门：`joint-verification.json` 只因主机超时判 FAIL）；
  - 冻结修前宿主源 `build/next-round/steam-pair-20260928-223254-646-e49da490/inputs/SteamPairHost.cs` 含旧 break 行且无 `finishDrain`；同一「对端已消失」样本上 `old rule exits-as-PASS=True new verdict=PEER_LOST` ⇒ 反例修前通过、修后拒绝。
- precheck（不传 `--live`，只做身份/构建/ABI/桥哈希预检）：host 与 join 角色各一次，用最新包 ⇒ 均 `STEAM_PAIR READY`、exit 0；`build/next-round/h01-blindspot-20260929/precheck2-host/result.json`、`precheck2-join/result.json` 为 `status=READY exitCode=0 live=false productVerified=false cleanupOk=true`，identity `appId 480 / abi 4 / wireRevision 79 / bridgeBuild 2026092801 / bridgeHash 326920dddbabbfb42704e18ea3f0fe280603d884aa7b4ab5102d1881c3932608 / runtimeHash e6d9bafb9a41e42fba7b21553db49f8719027af3f0deb23ff86cfc44d60e776d / hostHash 365513857c39660b74fbe19a218d9785a89be1b59a8597f89707e2030e02c7e2 / virtualPort 27841`。

### 未验证边界

1. **真实双账号 live 排空未跑**：修后宿主只在离线夹具 + precheck 下验证；`--live` 与 VM 由用户接手（未获指示不操作 NAS/VM）。该门只证明"排空判定不再接受非证据"，不证明真实 SDK 上的排队/对账行为。
2. 「拒收槽位是否表面化为 `Rejected`」依赖批处理：同批还带活数据时 `Receive` 仍返回 `Packet`（`src/EtgMultiplayerSteamSocketsTransport.cs:925` `if (slots > 0) return ReceiveResult.Rejected;`），故用例只钉"被拒且未交付 + 后续轮次仍可完成"，不钉会话是否抛错。
3. `hostHash` 随包变化（`2443cf5f…` → `365513857c…`）：跨包比对必须用**同一包**的 `result.json` 与 `package`（验证器已按包核对）。
4. 产品 tracker/governor 的真机整合仍属 live/VM 范围；离线只覆盖 adapter 基线四 lane。
5. `tests/steam-pair/SteamPairTests.cs` 是夹具（FakeBridge），不是真实 SDK：本轮的"重连/旧回执/循环清理"是**真产品方法 + 假 native** 的组合证据。

### 下一步

1. V01–V05 的离线可推进项。
2. `tests/test_steam_sockets.ps1` PS7 适配（或明确例外）。
3. 全量受影响套件复跑 + BuildOnly 候选（`build/make_candidate.ps1`）+ R12/R13。

---

## V01 真实接收积压 → 恢复全链（2026-09-29）

### 完成内容

1. 新增抽取式组合夹具：`tests/test_v01_recovery.ps1`（runner）+ `tests/V01RecoveryTests.cs`（用例 C01–C10），复用 `tests/SendBoundaryTests.cs` 的场景骨架（runner 复制成 `SendBoundaryFixture.cs` 并打 `partial` 补丁，做法同 `tests/test_s2_integration.ps1`），把**接收链**（真 `PumpReceive` + 真 `SteamSocketsTransport` adapter + staging/deferred 队列 + 出队再授权）与**恢复动作**（真 `NoteUntoleratedDrop` + 真 `ProcessTransportRecovery`）串成一条链。这替代了 S2 章里"直接向 `NoteUntoleratedDrop` 注入 32 次"的做法（`tests/S2IntegrationTests.cs:209`）。
2. 抽取的真产品方法（runner 逐名校验"恰好一条"）：`PumpReceive` / `InnerTypeOf` / `IsBudgetExemptDatagram` / `SteamInboundStillAuthorized` / `PacketReceivedTicks` / `DropDeferredPacketsFrom` / `NoteUntoleratedDrop` / `ProcessTransportRecovery` / `BroadcastPacket` / `SendTo` / `TrySendTo` / `ChannelIdOf` / `PeerSendable`（`src/EtgMultiplayerMod.cs`）+ `InnerMessageType`（`src/EtgMultiplayerProfiler.cs`），常量与 opcode 全部从产品抽取（`MaxDatagramsPerFrame=200`、`ReceiveSoftSeconds=0.002`、`ReceiveHardSeconds=0.003`、`DeferredQueueCapacity=1024`、`DeferredQueueByteCapacity=2MiB`、`UntoleratedDropLimit=32`、`PeerTimeout`、goop/世界/死亡/火箭/弹片 opcode），夹具不再自带任何字面量。
3. 用例覆盖：C01 合法流与 exactly-once（`handled`/`packetsIn`/`MessagesDelivered`/`ReceiveMessagesReceived`/`StagedCount` 对账）；C02 授权门（全非法、正对照、**两次 pump 之间**改授权、未知原生连接）；C03 staging 批量额度与 `Rejected`；C04 延迟队列出队再授权（含正对照）；C05 `DropDeferredPacketsFrom` 只摘该 peer 且他人保序；C06 活动路径积压深度实测；C07 31/32 阈值 + 去重 + 客户端与主机两条恢复分支；C08 checked close 失败 ⇒ 显式故障；C09 回执身份与 floor 对账；C10 溢出分支可达性证明。

### 修改文件（本批产品源码零改动，只加测试/夹具）

| 文件 | sha256 前16 | 说明 |
| --- | --- | --- |
| `tests/test_v01_recovery.ps1` | `805373667B3127EB` | 106 行，CRLF+BOM；抽取方法/常量 → `ProductMethods.cs`，编译产物 `V01RecoveryTests.exe`，打印 `V01_OUTPUT <dir>` |
| `tests/V01RecoveryTests.cs` | `BB12982A11C2CD07` | 夹具本体（12 条补丁/结构 + C01–C10 + 6 条诚实边界在文件头） |
| `build/next-round/v01-recovery-20260929-010337-076-4fd6ece6/` | — | 证据目录：`run.log`、`compile.log`、`inputs.csv`（冻结输入哈希）、`ProductMethods.cs`、`SendBoundaryFixture.cs` |

### 验证结果

命令（cwd = `multiplayer_mod`）：

```
pwsh.exe -NoProfile -File tests/test_v01_recovery.ps1
```

结果：`V01 mode=full` → `V01 checks=144 failures=0` → `V01_OUTPUT …\build\next-round\v01-recovery-20260929-010337-076-4fd6ece6`，exit 0，约 1 s。

关键读数（本套件自带证据行）：

- `V01_C01 warmup handled=1 hardStop=1 delivered=1 staged=0`（冷 JIT 只污染热身场景）
- `V01_C01 handled=6 packetsIn=6 delivered=6 read=6 adapterRefused=0 rejected=0 staged=0 deferred=0 hardStop=0 fatal=0 bridgeErrors=0 batchLimit=8 pumps=1`
- `V01_C06 maxDepth=60 maxBytes=3840 deferredTotal=109800 overflow=0 bytesCap=2097152`
- `V01_C10 drained=200 queue=1100 bytes=1320000 packetsIn=0 wireRead=0 staged=0 overflow=0 hardStop=0 fatal=0 drops=0`

同一套件的修前/修后（本批夹具自身的走正过程，非产品回退）：`v01-recovery-20260929-004853-526-52b96f90` = `checks=121 failures=8`；修正后 `v01-recovery-20260929-005918-979-4dbd76b1` = `checks=135 failures=0`；加入 C10 并改判为可达性证明后 = 当前 **144/0**。

### 发现（需要上报的行为/观察项，本批未改产品代码）

1. **接收积压溢出分支结构上不可达**（`src/EtgMultiplayerMod.cs` 的 `pumpOverflow` 分支与 `"receive-backlog-overflow"` 记账）：C06 实测活动路径 `maxDepth=60 ≤ MaxDatagramsPerFrame=200`，远低于 `DeferredQueueCapacity=1024` 与 `DeferredQueueByteCapacity=2MiB`（1200B 的线上包要 1748 条才会先撞字节上限）；C10 人为把队列顶到 1300 条后实测 `drained=200 queue=1100 … packetsIn=0 wireRead=0 overflow=0 drops=0` ⇒ 判溢出的代码位置不会执行。原因：`attempts` 是排空段与原生读段**共享**的每帧预算，队列一深排空段自己就用满 200、原生读段整段被跳过。**结论：接收路径不会产生 untolerated 丢失记账**，清单 §5 V01 的"接收积压 → 恢复"只能以"证明不可达 + 有界排空"结案，升级→恢复链由发送侧闸门（C07）覆盖。
2. 副作用（设计行为，不在 V01 改）：积压深时**本帧完全不读网卡**，只能靠后续帧每帧 200 条排空（C10 实测 7 帧内清空，之后线上包照常交付 ⇒ 有界、非永久停滞）；Steam 侧可靠流靠流控反压、不可靠流由 SDK 自己丢，**那部分丢失本产品看不见**（记为 V04 的观察项）。是否改预算切分属设计决定，超出 V01 范围。

### 遇到的问题与修正

1. **冷 JIT 污染第一次 pump**：首跑 `V01_C01 handled=1 packetsIn=1 delivered=1 read=6 staged=5 hardStop=1` —— 第一次 pump 的第一轮迭代就跨过 `ReceiveHardSeconds=3ms`，`pumpHardStop` 打断，5 条留在 staging。修正：夹具先用一次"热身场景"触发 JIT，再在**全新场景**上做预算敏感断言；断言改为"多轮 pump（≤3）内完成 + 计数对账"，不再要求"一轮完成"。
2. **`packetsIn` 在授权门之后**：非法包的物理消费证据不能看 `packetsIn`（仍为 0），要看 adapter 的 `MessagesReceived`/`ReceiveMessagesReceived`。
3. **授权判定发生在派发时刻**：C02 的"中间包越权"必须在**两次 pump 之间**改授权状态，否则一次 pump 内三条都按起始授权判定。
4. **adapter 逐条复制**：交付的 `byte[]` 是新数组 ⇒ 顺序断言不能用 `ReferenceEquals`，新增 `SameBytes` 逐字节比对（`tests/V01RecoveryTests.cs:194-202`）。
5. **tracker 合同**：`TryOpen` 只 stage 第一条（`StageWindow` 64KiB 滑窗）⇒ 只调一次 `NoteAccepted` 时 `Finished==false`，`NoteApplied` 必然拒绝（`src/EtgMultiplayerBaselineTransfer.cs:371-392`）；C09 改为两次 `NoteAccepted` 后再做"错 handle 不结算 / 错 floor 不结算 / 正确结算"三步。
6. **C10 首版假设错了**：原设"每轮重建 1300 条积压、烧 soft 预算以驱动溢出分支"，实测 32 轮全 `overflow=0`（`checks=244 failures=105`）。查明共享预算的机制后，把 C10 改判为**可达性证明**（钉住"排空段用满预算 ⇒ 原生读段被跳过 ⇒ 溢出判定不执行"），并补"有界排空后线上包照常交付"。

### 未验证边界（原样保留）

1. 没有 Steam、没有网络、没有 Unity 主线程。2ms/3ms 是**检查阈值**；夹具用真 `Stopwatch` 驱动并用可控自旋跨过它，这不等于真机主线程不会超时。
2. `HandlePacket` 是**派发汇点桩**（按 `data[7]` 标记自旋以消耗预算）；Goop 光栅/安装语义在 S3-01 套件，本套件只证明"包到手"这条链。
3. `SteamIdOfPeer`/`SteamPacketAuthorized` 是桩（真身读 adapter 活记录表与名册）；被门本身是真的 `SteamInboundStillAuthorized`。
4. `DiscardConnectionWork`/`TryHoldLobbySeat`/`DropConnection`/`SteamLobbySession` 是桩（真身由 S2 套件覆盖）。
5. 真实 SDK 的 staging 行为未在运行时验证（`ReceiveBatchSlots=8` 是 DTO 假件下的观测值；SDK 内部队满后的丢/阻塞策略未测）。
6. C10 的积压是夹具**显式入队**（1300 条、字节账同步），不是网络产生的；驱动它的排空、预算判定、跳过与恢复都是真产品代码。
7. 真实双账号 / 四端 / 弱网 / VM 门未过：本套件只覆盖离线组合。

### 下一步

1. V02 安装与全部清理出口组合（缺桥/stamp/ABI/Probe/OpenContext/InitRelay、poll group/listener 半成功、三类 transfer、迟到回调/ACK、重复卸载）。
2. V03 关键事件溢出可达性与有界重报；V04 可靠生产者与公平调度审计；V05 最终 native/协议契约核对。
3. `tests/test_steam_sockets.ps1` PS7 适配（或明确例外）→ 全量受影响套件复跑 + BuildOnly 候选 + R12/R13。

## V02 / V03 / V05 夹具落地 + PS7 适配（2026-09-29 01:00–02:50，离线修复 + 离线回归）

### 完成内容

1. **V02 安装与全部清理出口组合**：`tests/test_v02_teardown.ps1`（runner）+ `tests/V02TeardownTests.cs`（夹具，A01–A09 / B01–B04 / C01–C05 / D01–D03 共 21 用例）。全链路用**真产品**代码：`InstallSteamSocketsBackend` / `UninstallSteamSocketsBackend` / `UninstallSteamBridge` / `SteamSessionTeardown` / `CloseSteamTransportSessions` / `OnDestroy` 的清理顺序，配 DTO 级假桥（`tests/steam-sockets/FakeBridgeExports.cs`）与真 `SteamSocketsTransport`。覆盖：缺桥/stamp/ABI/Probe/OpenContext/InitRelay 六类安装失败后的对称清理、poll group 与 listener 半成功后重装、重复卸载幂等、逐步异常隔离（某步抛异常不得跳过后面的清理）、三类 transfer（Send/Suspended/Complete）× 换楼/断连/退房、不再 tick 也回收、迟到回调/ACK 不删同槽新连接、`ClearPeerState` 与重连替换。
2. **V03 关键事件溢出**：`tests/test_v03_events.ps1` + `tests/V03EventTests.cs`（E01–E05，35 条断言）。钉住 managed 侧 `EventQueueCapacity=256` 的丢**最旧**语义与边界（255/256/257 只丢一条且正好最旧）、被丢的 `Connected` 不重报但计数经 `GetStats().EventsDropped` 可见、权威状态查询不依赖通知（`IsPeerConnected` 仍正确）、终态通知在溢出下只保容量那么多条而连接状态照样立刻变"未连接"、排空只问 1 个槽（R01：`EgmNetEvent` 含托管引用不可整批 pin）。**范围声明（诚实）**：native 256 事件队列的 `droppedEvents` 离线不可达（managed 无 `EgmNet_GetContextStatus` 调用点，假桥也不模拟 native 队列容量），native 128 连接上限由 native 夹具 `Case08` 覆盖；真正不可达的原因写在夹具头部注释里。
3. **V05 最终契约核对（第 1 条：S3-02 兜底裸关 vs 查询后竞态）**：`tests/test_v05_contracts.ps1` + `tests/V05ContractTests.cs`（A01/B01–B04/C01，55 条断言）。A01 句柄被回收后 `Close` 只摘登记、绝不关新对象；B01 `TrySend` 在"查询后连接消失"竞态下返回 `NotConnected`、0 发送且**恰好一条** `Failed` 事件；B02 accept 竞态被拒且不关对象；B03 查询失败 ≠ 断开（记录保留、恢复后仍能发）；B04 句柄消失 ⇒ 一条 `Disconnected` + 走 checked close；C01 `CloseAll`/`Dispose` 全程走 `EgmNet_CloseConnectionChecked`（`UncheckedCloseCalls == 0`、`CloseConnectionCalls == 1`）。
4. **假桥补齐（测试支持，不是产品改动）**：`tests/steam-sockets/FakeBridgeExports.cs` 新增 `UncheckedCloseCalls` 计数（`CloseConnectionCalls` 口径含 checked 路径，无法证明"没有回退裸关"）并在裸 `CloseConnection` 入口自增；`GetConnectionInfo` 顶部接 `MaybeFail("EgmNet_GetConnectionInfo")`（字段先填好，注入失败时调用方仍看到确定读数）；`CloseConnectionChecked` 的句柄消失分支补 `Untrack(connection)`，与真 bridge `cpp:3887-3890` 同口径。
5. **PS7 适配**：`tests/test_steam_sockets.ps1:12-16` 移除"Core 一律 throw"的门（迁移方案要求 agent 侧命令一律 pwsh 7）。踩坑记录：首版写了 `$psEdition = $PSVersionTable.PSEdition`，而 PowerShell 变量名大小写不敏感、PS7 的 `$PSEdition` 是只读自动变量 ⇒ 报 `Cannot overwrite variable PSEdition`；已删除该赋值。两代 PowerShell 现都能跑（唯一差异是 `Out-File -Encoding UTF8` 在 5.1 带 BOM、在 7 不带，本脚本自产日志的消费方两种都能读）。
6. **策略审计文档的矛盾修正**（`docs/SteamNetworkingSockets迁移策略审计_2026-09-28.md`）：0x74 行两格改为「变化即发 + 0.35s 周期全表重发（>128 房间分块）」（修复路径 `src/EtgMultiplayerRooms.cs:537-545`）；0x63 行两格改为「周期重发（0.15s，条件满足期间持续）」（`src/EtgMultiplayerScoreboard.cs:1376-1388`），并在文档头部"被核对推翻"清单追加 0x63 一条（原第 :16-18 行只写了 0x74）。

### 修改文件（本批产品源码零改动）

| 文件 | sha256 前16 | 说明 |
| --- | --- | --- |
| `tests/test_v02_teardown.ps1` | `B13EBD0DDE03C3D4` | 149 行 runner（抽取真方法 → `ProductMethods.cs`，打印 `V02_OUTPUT`） |
| `tests/V02TeardownTests.cs` | `58DAF5868A1CC87D` | 946 行夹具（A01–D03 共 21 用例） |
| `tests/test_v03_events.ps1` | `036542AB86C9D088` | 93 行 runner |
| `tests/V03EventTests.cs` | `7ACB953239C4B809` | E01–E05，35 条断言；头部写明 native 侧不可达范围 |
| `tests/test_v05_contracts.ps1` | `06B79ECC27A91E85` | 95 行 runner（源列表含 FakeBridgeExports + V05ContractTests） |
| `tests/V05ContractTests.cs` | `1EB1F084F374BF6B` | 307 行夹具（A01/B01–B04/C01） |
| `tests/steam-sockets/FakeBridgeExports.cs` | `42AAB296CFB61F48` | 1337 行；三处测试支持改动（见"完成内容"第 4 条） |
| `tests/test_steam_sockets.ps1` | `58FC34D78BAA035E` | 167 行；移除 PSEdition 门 |
| `docs/SteamNetworkingSockets迁移策略审计_2026-09-28.md` | — | 0x74/0x63 行 + 头部 0x63 更正条 |

### 验证结果（全部在 `multiplayer_mod` 下，命令用 pwsh 7 `-NoProfile -File`）

- V02：`V02 mode=full` → `V02 checks=21 failures=0`，证据 `build/next-round/v02-teardown-20260929-020112-604-d1f289b5`。
- V03：`V03 mode=full` → `V03 checks=35 failures=0`，证据 `build/next-round/v03-events-20260929-020113-347-77be87c3`。
- V05：`V05 checks=55 failures=0`，证据 `build/next-round/v05-contracts-20260929-015827-822-721bc006`。
- PS7 下的 sockets 套件：`-Mode Fixture` → `pass=14 fail=0`（`build/next-round/ps7-fixture-20260929-0243`）；`-Mode Adapter -CandidateSources <8 个产品源>` → `pass=62 fail=0 blocked=0 productVerified=false`（`build/next-round/ps7-adapter-20260929-0243`），exit 0。5.1 对照：`steam-sockets-20260929-015853-304-511efb0c` = 62/62。
- 假桥改动后受影响套件复跑：Adapter 62/62、S2 `pass=15 fail=0`（`build/next-round/s2-integration-20260929-015854-125-57f247f7`）、V01 144/0（`v01-recovery-20260929-020111-703-e9fb99b9`）、V02 21/0、V03 35/0。
- S3-02/L01 的业务对照（pwsh）：修后 `pass=62 fail=0`（`build/next-round/s3-02-managed-20260929-020110`）；冻结修前 transport（`build/next-round/s3-baseline-20260928-231211/src/EtgMultiplayerSteamSocketsTransport.cs`）`pass=58 fail=4`（`build/next-round/s3-02-managed-20260929-020138`，失败 = A47/A48/A65/A66）。

### 遇到的问题与修正

1. **`run_s3_02_managed.ps1` 必须用 pwsh 7 跑**：harness 签名是 `if (args.Length < 4) return 3;`（`tests/steam-sockets/TestSupport.cs:58`），而 Windows PowerShell 5.1 会把 runner 摊开的两个空串参数（`@('Adapter', $run, '', '')`）**丢掉** ⇒ `adapter-exit=3` + 空 `run.log`。runner 文件哈希（`D65F3AA2CD6EE0D4`）与历史成功 run 完全一致，排除脚本漂移；用 cmd 直接带非空占位参数（factory 占位 + filter `ALL`）复现 `pass=62`。**结论**：runner 参数一律给非空占位，托管宿主相关 runner 一律 pwsh 7。
2. **`SendResult` 成员名**：夹具里写 `SendResult.Queued` 会 `error CS0117`；真实成员是 `Sent=0, Dropped=1, Failed=2, BufferConsumed=3, WouldBlock=4, NotConnected=5, InvalidPacket=6`。
3. **`CloseRecord` 的 mismatch 分支不设 `lastError`**：首版断言"`LastError` 含 CloseConnectionChecked"不成立；改为在回收句柄前捕获 `ownToken`，断言 `Fake.LastCheckedExpectedToken == ownToken`。
4. **C01 的"未回退裸关"要有独立计数**：`CloseConnectionCalls` 对 checked 路径也会自增，因此新增 `UncheckedCloseCalls` 才能把断言写成"checked 关了一次、裸关零次"。

### 未验证边界（原样保留）

1. 全部为 DTO 级假桥下的离线证据：**没有**真实 SDK、真实网络、Unity 主线程、Steam 双账号；native 队列容量/连接上限只由 native 夹具覆盖（V03 的 native 部分离线不可达，已写明范围）。
2. V05 的并发/原子性只证明到"managed 在竞态窗口内的处置正确"（返回 `NotConnected`、一条 `Failed`、不误关），**不证明** native 导出是线程安全的——那正是清单 V05 第 3 条要求写清的契约（另见 V05-native 批次）。
3. PS7 适配只对 Fixture/Adapter 两模式做了实跑；Candidate/Native 模式未在 pwsh 下复跑（它们需要候选清单/桥 DLL 参数）。
4. 审计文档其余 9 条「修复路径 unknown」（0x31/0x5A/0x61/0x77/0x78/0x7A/0x89/0x8A/0x9D）尚未按代码证据填实（待 V04 生产者矩阵批次）。
5. 真实双账号 / 四端 / 弱网 / VM 门未过。

### 下一步

1. 收口 V04（生产者处置矩阵 + 关键失败注入 + 三 peer 慢端公平性记录）与 V05 第 2/3 条（native 写路径 token 归属收紧 D1/D2 + 串行所有者契约 D3/D9）。
2. 全量受影响套件复跑 → `build_and_run.ps1 -BuildOnly` → `build/make_candidate.ps1` → R12/R13 契约套件。
3. 回填本文件的候选哈希与最终契约差异清单。

## V04 生产者矩阵与重传修复 + V05 native 归属契约（2026-09-29 02:00–02:45，离线修复 + 离线回归）

### 完成内容

1. **V04 生产者处置矩阵**（`tests/test_v04_producers.ps1` + `tests/V04ProducerTests.cs`，P01–P05，**50 检查全绿、findings=3**）：按清单要求「以实际发送调用链审计全部不可丢 producer」逐层核实（`TrySend` 契约注释「重试责任在调用方」→ adapter `MapSdkSendResult`/UDP → `TrySendTo` 四类早退闸门 + 策略查行 → 五个 `void` 业务封装）。结论：全仓**只有两条路径真消费 `SendResult`**——goop 基线每对端 `TrySendWorldPacketToPeer`（`src/EtgMultiplayerGoopBaseline.cs:827`，游标只在 Sent/BufferConsumed 前进）与 checkpoint 分片（`src/EtgMultiplayerCheckpointTransfer.cs:161-192`，非 Sent/BufferConsumed 即 `break`）。`BroadcastPacket`（`src/EtgMultiplayerMod.cs:6135-6166`）逐对端 fan-out **不收集每对端结果**，只记 `broadcastPeerSkips`；对「活着但判不可发」的对端，当 `!IsLossTolerant(innerType)` 时记 `NoteUntoleratedDrop(peer, type, "broadcast-gate")`，累计 32 次触发 `ProcessTransportRecovery`（系统级反应是**踢连接**而非重试）。失败注入读数：P02 Failed ⇒ `outboxDropped=1`/`trackerAbandoned=1` 且 +35s `expiredRetires=0`；P03 NotConnected ⇒ `Suspended`（`suspensions=1`）、重开后 `superseded=1` 且续传字节数守恒；P04 三 peer 慢端公平性 `FAIRNESS ticks=6 cumulative peer0=6 peer1=21 peer2=21 deferred=6 dropped=0 partsSent=42 stuckCursor=0 healthyActive=3`。
2. **V04 逐条核实 9 条审计「修复路径 unknown」行**：7 条确认有业务侧兜底（0x31/0x61/0x77/0x78/0x7A/0x89 + 0x63/0x74 早已核实）、1 条判定为**设计上允许丢失**（0x8A 纯表现爆炸特效，伤害由 0x5E 决定）、**2 条无兜底 ⇒ 本轮实修**：
   - **0x9D `MsgChestCarryRemove`**（`src/EtgMultiplayerChestCarry.cs`）：新增 `ChestCarryRemoveResendInterval=3f`、`ChestCarryRemoveResendWindow=30f`、`ChestCarryResolvedTokenLimit=128`；`PendingChestCarry.resolveGiveUpLogged`；计数 `chestCarryResolveResends/chestCarryResolveResent/chestCarryResolveTimeouts`；主机侧有界记忆 `hostCarryResolvePackets` + `hostCarryResolvePacketOrder`（按上限淘汰最旧）与助手 `RememberHostCarryResolve`（`ProcessHostCarry` 广播后登记）/`ResendHostCarryResolve`（**定向**补发，不广播）；判重分支加 `if (resolvedAlready) ResendHostCarryResolve(connection.handle, token);`；客户端 `TickChestCarryResolve` + `ChestCarryPendingHasUnresolved`（主机已 Ack 但条目未全部落地 ⇒ 每 3s 重问，逾 30s 记超时并停止）；`ChestCarryDiagnostics()` 增 `resolveResends/resolveResent/resolveTimeouts`。
   - **0x5A `MsgPickupRetract`**（`src/EtgMultiplayerPickups.cs`）：新增 `PickupRetractResendCount=3`（**总尝试预算**，Ack 时首发计第 1 次）与 `PickupRetractResendInterval=0.5f`；`PendingDrop.retractNetId/retractAttempts/retractAt`；计数 `pickupRetractResends/pickupRetractConfirmed/pickupRetractTimeouts`；`HandlePickupDropAck` 的 `LocalGameReclaimed` 分支不再立即摘表，而是留表 + 立即首发；新 `TickPendingDropRetracts()` 在主循环前推进有界重发，用尽即记放弃日志并摘表；`RemovePendingRetract(int)` + `HandlePickupRemove` 钩子（`src/EtgMultiplayerPickups.cs:862-863`，主机移除广播落地即收工）；**不重发 0x50**（主机已受理并回 net id）；`DescribeThrowPath()` 增 `/resend:ok:giveup` 读数。
   - **策略注释矛盾**（`src/EtgMultiplayerTransportPolicy.cs:134-135`）：「SDK 不会替我们补发」不成立于 SteamSockets 通道（`ReliableNoNagle` ⇒ flags=9 `Reliable|NoNagle`，线上丢包由 SDK 重传），真正会丢的是 UDP 适配器与断线重连窗口；并补回「未入表 opcode 一律按不可丢处理」的口径行。`IsLossTolerant` 语义未改。
3. **V04 重传离线见证**（`tests/test_v04_retransmit.ps1` + `tests/V04RetransmitWitness.cs`，W01–W05，**42 检查全绿**）：W01 首发 + 4 拍内 3 次发送/2 次重发 + 用尽后恰一次放弃并摘表、永不重发 0x50；W02 移除广播落地即收工、只清匹配条目、netId 0/未知不误确认；W03 0x9D 未落地 ⇒ 接管 tick、定向重发 + 计数 + 日志，越过 30s 窗口只放弃一次；W04 全落地/`slow`/未 Ack 三条都返回 false 且不计数；W05 主机记忆去重与 128 上限、淘汰 token 不补发、已知 token 补发一次。另用 13 条源文本 pin（含 2 条修前反例）做**反向检测**。
4. **审计文档填实**（`docs/SteamNetworkingSockets迁移策略审计_2026-09-28.md`）：9 行「丢了靠什么修复」全部由 `unknown` 改写为带文件行号与阈值的证据文本，头部「结论」区新增 **V04 复核条**（7 行有兜底 / 1 行允许丢失 / 2 行实修 + 见证 runId + 注释矛盾修正）。
5. **V05 native 写路径 token 归属收紧（D1/D2）**：`native/steamnet_bridge/src/etgm_steamnet_bridge.cpp` 新增文件内 `EgmLookupConnectionToken`（:636-661）与 `EgmVerifyConnectionOwnership`（:686-715，OWNED/UNVERIFIED/MISMATCH/GONE 四态，MISMATCH 时只 `EgmUntrackConnectionIfOwned` 绝不碰对象、GONE 时摘登记），并把它接到**写路径**：`EgmNet_CloseConnection`（闸门 :2715-2736；MISMATCH ⇒ 计数 + `EGMT_ERR_CONNECTION_MISMATCH`、GONE ⇒ 计数 + `EGMT_OK`、UNVERIFIED ⇒ 保留历史行为 + 计数）与 `EgmNet_SendMessages`（按去重句柄校验 :2993-3044，MISMATCH 拒绝整批 :3046-3073：桥自有消息 `EgmReleaseOwnedMessage` + `keptBack`/`releasedByBridge`/`messagesNotAttempted` 计数，**SDK 一个字节都不收**）。新增计数 `connectionsMismatchedByCaller/connectionsGoneByCaller/connectionsUnverifiedByCaller`。
6. **V05 契约文本（D3/D9）**：`native/steamnet_bridge/include/etgm_steamnet_bridge.h` 在 `EgmNet_CloseConnection`(:929-947) 与 `EgmNet_SendMessages`(:970-978) 上方补注释，写明「**检查与 SDK 调用不是同一个原子段**」的单所有者/串行契约、MISMATCH/GONE/UNVERIFIED 三种处置与计数可观测性。`diff -u` 证明**只有两个注释 hunk**：未动任何结构体字段、导出签名、宏值或 build id（ABI 仍 4、buildId 2026092801）。
7. **native 夹具补覆盖**（`native/steamnet_bridge/tests/registry_fixture.cpp`）：`StubSockets` 加 `sendCalls`/`sendMessageCount` 且 `SendMessages` 不再空操作（作为「SDK 是否真收到」的证据）；新增 `StubUtils`（真 `AllocateMessage`，`m_pfnRelease` 释放消息）、`OpenFakeContext` 现在写 `g_context.utils`；新增 Case09（close：句柄被回收 ⇒ mismatch、新对象未被碰）、Case10（close：句柄已消失 ⇒ `EGMT_OK` + 登记退休）、Case11（send：句柄被回收 ⇒ mismatch、**SDK 从未被调用**）；`main` 在 Case08 之后无条件调用三者（因此修前也会跑到并失败），并加 `setvbuf(stdout, NULL, _IONBF, 0)` 防止修前崩溃吞掉输出。
8. **V05 第 4 条（P0.4 探针）**：`native/steamnet_bridge/probe/etgm_bridge_probe.cpp` 不再用 `SteamUtils%03d` 遍历 1..15 猜版本，改为只问编译期固定的 `STEAMUTILS_INTERFACE_VERSION`（`native/steamnet_bridge/include/steam/isteamutils.h:292` = `SteamUtils011`），失败即 `Check(... served=0 ...)`；二进制串对照（旧 exe 有 `SteamUtils%03d`、无 `SteamUtils011`；新 exe 反之）留证。
9. **V05 第 5 条（SDK165 SendMessages 所有权 + 接收 Release + DTO 一致性）**：核对 `EgmNet_SendMessages`（`utils->AllocateMessage` 两种 mode、分配失败释放已分配、`deleteFailedMessages` 双分支与 `ownedByRuntime`/`keptBack`/`releasedByBridge` 计数）与接收路径（超容量**不半拷**只记 truncated、返回前 `message->Release()`）；因头文件注释变更重建桥并把 managed DTO 生成区重生成（`gen_managed_dto.py` ⇒ `managed : written`，随后 `--check` ⇒ up to date）。
10. **V05 第 6 条（整快照信用有界性）**：审计结论 = 整快照信用是**发送侧账本**（每 peer 至多一个未 Finished transfer + `snapshotBytes ≤ BulkWindowBytes`），**不约束**接收/安装队列；接收侧各有本地硬预算（staging 8 槽 / deferred 1024 包 2 MiB），但 **安装队列 `goopBaselineInstall` 无硬上限**（只有非请求 Begin 背压 1536 格与「baselineId 更小才丢」的 supersede 规则）。按清单「确需逐 chunk credit 或改 HELLO/包体则单独设计，本轮不为修 S3 扩大协议」⇒ 记为**未解释项**并保留现状。

### 修改文件（sha256 前16）

| 文件 | sha256 前16 | 说明 |
| --- | --- | --- |
| `src/EtgMultiplayerChestCarry.cs` | `3633EBB8153EDBE5` | 0x9D 主机留包 + 定向补发 + 客户端有界重问 |
| `src/EtgMultiplayerPickups.cs` | `1FED79F53D0A1747` | 0x5A 撤回待发队列 + 有界重发 + 收工钩子 |
| `src/EtgMultiplayerTransportPolicy.cs` | `F2E3BA5945F89164` | `IsLossTolerant` 上方注释矛盾修正（语义未改） |
| `src/EtgMultiplayerSteamSocketsNative.cs` | `140E6234F6C052F4` | **仅** DTO 生成区重生成（头注释变更导致头哈希变化） |
| `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp` | `F5C38D30D08F2792` | `EgmLookupConnectionToken`/`EgmVerifyConnectionOwnership` + 两处写路径闸门 + 三计数 |
| `native/steamnet_bridge/include/etgm_steamnet_bridge.h` | `B5D1C74D9658F9CC` | 仅两处注释 hunk（契约文本），未动 ABI |
| `native/steamnet_bridge/tests/registry_fixture.cpp` | `F9C448B8381BA9DD` | Case09/10/11 + `StubUtils` + `sendCalls/sendMessageCount` |
| `native/steamnet_bridge/probe/etgm_bridge_probe.cpp` | `117CA57F57F3400C` | 探针改问固定 `STEAMUTILS_INTERFACE_VERSION` |
| `tests/V04ProducerTests.cs` | `B541F2F9EE545568` | 生产者矩阵夹具（P01–P05，代理交付，同批复核） |
| `tests/test_v04_producers.ps1` | `06D088C614614CC7` | 矩阵 runner |
| `tests/V04RetransmitWitness.cs` | `563694E4175A721C` | W01–W05 见证夹具 |
| `tests/test_v04_retransmit.ps1` | `16E9D504F6FCF51F` | 13 条 pin + 抽取 + csc；支持 `-SourceRoot` 做反向检测 |
| `tests/V05ContractTests.cs` | `1EB1F084F374BF6B` | 本批复跑（未改） |
| `tests/steam-sockets/FakeBridgeExports.cs` | `42AAB296CFB61F48` | 上批改动，本批复跑 |
| `docs/SteamNetworkingSockets迁移策略审计_2026-09-28.md` | `5CCA97C19002C49A` | 9 行填实 + 头部 V04 更正条 |
| `build/next-round/v05-native-20260929/etgm_steamnet_bridge.dll` | `19047D722827751A2C19E9D1047CE4D0C71D948C2FEEB99CC05667D8D824137F` | 重建桥（buildId 2026092801 / ABI 4），只落在 build/ 下，**未替换安装目录** |

### 验证结果（全部在 `multiplayer_mod` 下，pwsh 7 `-NoProfile`，除注明）

- V04 矩阵：`V04 checks=50 failures=0 findings=3`，证据 `build/next-round/v04-producers-20260929-023633-461`。
- V04 见证：`V04_RETRANSMIT mode=full` → `checks=42 failures=0`，证据 `build/next-round/v04-retransmit-20260929-023339-672`。
- **反向检测**：`-SourceRoot build/next-round/v04-prefix-scratch-20260929/src` ⇒ 5 条 pin FAIL（`pickups 撤回条目留在待发队列`、`pickups 首发撤回`、`chest 宣告循环调用撤回重发`、`0x5A Ack 分支把撤回排进待发队列（修前形态已消失）`、`修前反例消失（0x9D 已登记即停手）`）⇒ 证据目录 `build/next-round/v04-revert-check-20260929`。
- native 夹具：`-PostFix` ⇒ `S3-02 native fixture checks=102 failures=0`（`s3-02-native-post-20260929-022224`）；`-PreFix` ⇒ `checks=71 failures=19`（`s3-02-native-pre-20260929-022227`）。
- 桥重建：`build_bridge.ps1 -OutputDirectory build/next-round/v05-native-20260929` ⇒ `13 headers verified` / `27 exports verified (dumpbin)` / `buildId=2026092801 abiVersion=4`。
- 全量受影响套件复跑（本批源码）：V01 **144/0**（`v01-recovery-20260929-023631-150-7337ba00`）、V02 **21/0**（`v02-teardown-20260929-023632-060-e59633a7`）、V03 **35/0**（`v03-events-20260929-023632-798-32a4df77`）、V05 **55/0**（`v05-contracts-20260929-023634-197-4f79fe3f`）、S2 **15/0**（`s2-integration-20260929-023634-866-2d85b162`）、Adapter **62/0**（`steam-sockets-20260929-023710-939-3780b9f2`）、Native loader **10/10**（`steam-sockets-20260929-023711-896-132a0cc7`）、发送边界 **6/0**（`send-boundary-20260929-023720-352`）、绑定 **6/0**（`steam-binding-20260929-023721-049`）、准入 **4/0**（`steam-admission-20260929-023721-743`）、检查点 **5/0**（`checkpoint-sender-20260929-023722-435`）、策略门 exit 0（`declared=150 values=130 reachable=130 unreachable=0 domains=3`、`rows=129 audited=129 planned=0 deltas=52 reasons=0`、`coverage declared=130 classified=129 unclassified=1`）。
- 构建与契约：`build_and_run.ps1 -BuildOnly` ⇒ `BUILD-OK NOT-DEPLOYED`；候选 `r8-2f5cf218bd71-p79-47054c`（inputs=444，`build/candidates/`）；R12/R13 ⇒ `infra=PASS candidate=r8-2f5cf218bd71-p79-47054c protocol=79 recovery=6 failures=0`（`r12-contracts-20260929-023754-850` / `r13-contracts-20260929-023756-439`）。

### 最终契约差异清单（V05 完成门；编号沿用上批 D 序）

| 编号 | 契约差异项 | 本批状态 |
| --- | --- | --- |
| D1 | 写路径裸用 handle（`EgmNet_CloseConnection`/`EgmNet_SendMessages` 不校验归属） | ✅ 已收敛：两处均加 token 归属闸门，MISMATCH 不碰对象、GONE 只摘登记 |
| D2 | 未校验 token 的写操作清单 | ✅ 已收敛：native 写路径只有上述两处；`GetConnectionInfo` 为只读、`ClaimIncomingConnection` 已用 `SetConnectionUserData` 结果判归属 |
| D3 | 「检查与 SDK 调用不在同一原子段」的串行所有者说明 | ✅ 已写成头文件契约注释；单所有者由 managed 侧串行调用保证（未新增锁；见未验证边界） |
| D4 | P0.4 探针用废弃的 flat wrapper 猜版本 | ✅ 已收敛：只问 `STEAMUTILS_INTERFACE_VERSION`（`SteamUtils011`），只在静态二进制层验证 |
| D5 | SDK165 发送失败消息所有权 / 接收侧 Release / 错误码与 DTO 一致性 | ✅ 已核对（`deleteFailedMessages` 双分支 + `keptBack`/`releasedByBridge` + 返回前 `Release`），DTO `--check` up to date |
| D6 | 整快照信用对接收/安装队列的有界性 | ⛔ **未解释项（保留现状）**：信用是发送侧账本；安装队列无硬上限。按清单要求不扩大协议，闭合需另立设计（逐 chunk credit 或改 HELLO/包体） |
| D7 | 合法单槽事件泵 | ✅ 已收敛（R01 修复 + V03 E05 钉住 `MaxEventsSeen=1`）；批量泵属吞吐选择，native 队列溢出范围已在 V03 章写明 |
| D8 | managed 事件队列溢出语义 | ✅ 已收敛（V03 E01/E02：275→丢最旧、257 边界；`EventsDropped` 可见） |
| D9 | ABI/旧版拒绝 | ✅ 未改 ABI（abiVersion 4 / buildId 2026092801）；加载器旧版拒绝由既有 N 系列用例覆盖 |

### 遇到的问题与修正

1. **R12/R13 脚本自身拒绝 PowerShell 7**（`tests/test_r12_contracts.ps1:4` / `tests/test_r13_contracts.ps1:4` throw `Use Windows PowerShell 5.1 for .NET Framework contract validation.`）⇒ 属"脚本必须 5.1"的显式例外，用 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File` 跑并在本表注明；其余命令仍一律 pwsh 7。
2. **pin 字面量必须先 `[regex]::Escape`**：首版 `[regex]::IsMatch($text, $needle)` 把含 `(`/`)`/`.` 的字面量当正则，9 条 pin 全部假 FAIL；只有故意写成正则的修前反例 pin 才保留原文。
3. **反向检测必须按「序列」断言**：`pendingDrops.Remove(operation);` 在修后仍存在于「本地游戏没回收 ⇒ 销毁地面物」的原有分支（`src/EtgMultiplayerPickups.cs:1139-1140`），所以反例 pin 写成 `dropAckKeptLocal++` **紧跟**摘表这个序列消失，而不是断全局字符串不存在。
4. **`PickupRetractResendCount` 的语义**：它是**总尝试预算**（Ack 时首发计第 1 次）⇒ 实际发送 3 次 = 1 首发 + 2 重发、`pickupRetractResends=2`、放弃日志 `attempts=3`；首版夹具按"3 次重发"写导致 W01 误判，已按真代码对齐并在 `src/EtgMultiplayerPickups.cs:34-38` 注释里写明口径。
5. **csc 参数 `'‑out:' + $exe` 必须加括号**：`'-out:' + $exe` 在参数数组里被逗号优先解析成两个元素 ⇒ `fatal error CS2005: "-out:"选项缺少文件规范` + `warning CS2008: 未指定源文件`；同时避开自动变量名 `$args`。
6. **夹具字段可访问性**：`internal` 字段的类型是抽取来的 `private sealed class` ⇒ `error CS0052: 可访问性不一致`；夹具字段一律 `private`。
7. **无 V04 修前整树快照**：`build/next-round/s2-fix-backup-*`、第三轮冻结树与按 mtime 搜索都没有 V04 前的 `EtgMultiplayerChestCarry.cs`/`EtgMultiplayerPickups.cs`（唯一旧快照是 9-16，早于多批修复）⇒ 用**机械逆向还原**造出 `build/next-round/v04-prefix-scratch-20260929/src/`（只回退这两处到修前形态），证据性质在台账中标注为"还原树"而非历史快照。

### 未验证边界（原样保留）

1. 全部为**离线**证据：矩阵/见证跑在抽取的真产品方法 + `void` 发送桩 + DTO 级假桥上，**没有**真实 SDK、真实网络、Unity 主线程、Steam 双账号、四端、VM；`productVerified=false`。
2. V05 探针改动只到**静态二进制串**层（旧 exe 有 `SteamUtils%03d`、新 exe 有 `SteamUtils011`），**未在真实 Steam runtime 上实跑**（属运行时门）。
3. 0x9D/0x5A 的收益（丢包后不再永久少箱子/残留拷贝）只在离线断言层验证；真实网络下"主机留 128 份 + 定向补发"的内存与带宽开销未测。
4. D6 未解释项保持现状：安装队列 `goopBaselineInstall` 无硬上限，只有非请求 Begin 背压与 supersede 规则；真实恶意/异常对端下的内存上界未测。
5. P05 finding（≥8 个 stream slot 打不开、唯一痕迹是 `tracker.MalformedOpens`，outbox 计数全 0）**只记录、未修**：4 人容量下不可达，超出 V04 要求的修复范围。
6. native 归属闸门**未在真实 SDK 上做误关闭/误发送实验**；「检查与 SDK 调用不是同一原子段」的并发窗口只能在真实多线程调用下证伪。
7. 真实双账号 / 四端 / 弱网 / VM 门未过；本批**未部署**（`BUILD-OK NOT-DEPLOYED`，安装目录 DLL 未替换）。

### 下一步

1. 真实门（双账号、四端、弱网、VM 宿主）由用户接手后跑；本批只做 BuildOnly，不部署、不启动游戏、不切账号、不动 NAS/VM。
2. 若需闭合 D6：另立设计（逐 chunk credit 或 HELLO/包体变更），本轮不为修 S3 扩大协议。
3. 若继续离线：把「超过 `WorkStreamPeers` 的 stream 槽位打不开」做成显式失败/有界待办，避免只留 `MalformedOpens` 这一条痕迹。

## VM 实跑：AppID 480 双账号 managed 宿主（2026-09-29 08:44–09:35，真实 Steam + 真实 VM）

**性质**：真实 Steam runtime + 两个真实账号 + 真实虚拟机上的 managed 双端宿主跑通，用于验证 H01（排空证据）与 L01（lane 请求）修复在真机生效。**不是**游戏内验收、四端、弱网或公网 SDR：`productVerified=false`、`route=unknown`。

### 完成内容

1. 宿主包：`pwsh -NoProfile -File native/steamnet_bridge/build_managed_host.ps1 -BridgePath build/next-round/v05-native-20260929/etgm_steamnet_bridge.dll -Test` ⇒ 离线 **20/20**（含 `finish-drain-requires-own-evidence`、`reconnect-cycle-uses-a-fresh-token`、`retired-cycle-receipts-cannot-settle-the-new-cycle`、`looped-cycles-stay-clean`），产物 `build/next-round/steam-pair-20260929-084355-091-369b8466/package`（宿主 EXE `3F1EAC8995AB8970`、桥 DLL `19047d722827751A`、runtime `e6d9bafb…`）。**注意**：`build_managed_host.ps1` 默认 `-BridgePath` 指向 `native/steamnet_bridge/build/x64/Release/etgm_steamnet_bridge.dll`（`c980181b7cdcd62c`），与 `build/next-round/v05-native-20260929/etgm_steamnet_bridge.dll` 不是同一次构建 ⇒ 必须显式指定，避免混用。
2. 投递：一次性脚本 `build/next-round/steam-pair-20260929-084355-091-369b8466/deploy_guest_package.py`（`--lab-directory --package --guest-directory --out`；建目录 → 逐文件 `Lab.put` → 客体重新 `Get-FileHash` 复核 → `DEPLOYED <name> <hash前16>` / `DEPLOY_OK`）；投递集 = 5 个 `PACKAGE_FILES` + `package.json`（六个文件）。
3. 三轮 live：
   - `pair-live-20260929-0850` **FAILED（投递缺陷）**：guest 0.6 s 内 `System.IO.FileNotFoundException`（guest 目录缺 `package.json`）；主机侧无对端、按有界超时退出 `status=TIMEOUT exitCode=4 cleanupOk=true`。
   - `pair-live-20260929-0921`：两端 `status=PASS exitCode=0`、lane 账全齐，但 runner 判 `PAIR_RESULT FAILED join: the peer closed before our own drain evidence`（核对器缺陷，见下）。
   - `pair-live-20260929-0935` **PASS**：`build/next-round/pair-live-20260929-0935/pair-run.json`。
4. `pair-live-20260929-0935` 读数：`live=true hostExitCode=0`、worker `EXITED_OK 0 sessionId=1`；host/join 均 `PASS/0`、`sent=received=remoteApplied=[8,8,8,384]`；drain：host `ownEvidence=true evidenceAt=7.6454707 peerGone=false polls 4→5 pending=0 unacked=0`，join `ownEvidence=true evidenceAt=5.3493928 peerGone=true peerGoneAt=6.2812434 polls 5→6 pending=0 unacked=0`；资源：`messagesAllocated 815/768`、`messagesHandedToRuntime` 与之相等、`messagesKeptBack=0`、`messagesReleasedByBridge=0`、`messagesNotAttempted=0`、`messagesReceived==messagesReleasedAfterReceive`（768/815）、`bytesTruncated=0`、`liveBuffers=0`、`doubleFreeDetected=0`、`foreignFreeCallbacks=0`、`liveConnections/livePollGroups/liveListenSockets=0`、`pollGroupsCreated==pollGroupsDestroyed`、`listenSocketsCreated==listenSocketsDestroyed`；context 关闭后 `contextOpen=0 queueDepth=0 queueHighWater=0 droppedEvents=0 eventsAbandoned=0 staleCallbackInvocations=0 closedContexts=1`。
5. 核对器修正 + 回归：`native/steamnet_bridge/tools/verify_pair_results.py` 的 `validate_drain` 把 `peerGone` 分支由 `0 < closed_at <= evidence_at` 改为 `closed_at >= evidence_at`（我们自己的读数只在记录仍连接时取得 ⇒ 对端只可能在其后消失；先丢对端意味着读数来自死记录）；`tests/steam-pair/test_verify_pair_results.py` 的合成 endpoint 补上 `finishDrain` 块（此前完全缺失），matrix 增 8 条 drain 负例（ownEvidence/freshSamples/validSamples/pollsAtEnd/lastPending/lastUnacked/peerGone/evidenceAt），新增 `test_peer_loss_ordering`（“先取证后丢对端”必须接受；`peerGoneAt < evidenceAt`、`=0`、非数值必须拒绝）。
6. H01 见证探针同步：`build/next-round/h01-blindspot-20260929/verify_drain_guard.py` 的旧期望（`peerGoneAt=99 > evidenceAt=12.5` 应拒绝）本身按错误方向写；改为“对端在取证之后离开 ⇒ 接受；对端先消失 / 无标记 ⇒ 拒绝”，重跑 `DRAIN_GUARD failures=0`（日志 `drain-guard-20260929-0930.log`）。

### 修改文件

| 文件 | sha256 前16 | 说明 |
| --- | --- | --- |
| `native/steamnet_bridge/tools/verify_pair_results.py` | `E54326204EBBA324` | `validate_drain` 的 `peerGone` 比较方向修正 |
| `tests/steam-pair/test_verify_pair_results.py` | `6E9F2BA03639F118` | 补 `finishDrain` 合成块 + 排序用例 + 8 条 drain 负例 |
| `build/next-round/h01-blindspot-20260929/verify_drain_guard.py` | `3DAAB6A280792BE4` | 见证探针期望改正 |
| `native/steamnet_bridge/tools/deploy_guest_package.py` | `9B197753DD158902` | 新工具：把六个包文件投到 guest 并复核 SHA256（本轮从 run 目录提升，原一次性副本已删除） |
| `docs/SteamNetworkingSockets双账号managed测试准备_2026-09-28.md` | `993AEF1C3E3894D4` | 第 6 步写明“六个文件含 `package.json`”与投递工具 |

未改产品源码（`src/**`、`native/steamnet_bridge/src|include/**`）⇒ 候选 `r8-2f5cf218bd71-p79-47054c`（inputs=444）仍有效；候选收集面不含 `native/steamnet_bridge/tools/**` 与 `tests/steam-pair/**`（已核对 inputs 列表）。

### 验证结果

- `STEAM_PAIR_OFFLINE passed=20 failed=0`（`build/next-round/h01-blindspot-20260929/host-build-test.log`）
- `py -3.13 -m unittest discover -s tests/steam-pair -p "test_*.py"` ⇒ `Ran 11 tests … OK`
- `pair-live-20260929-0935`：`PAIR_RESULT PASS`；`verification.status=PASS adapterBaselineVerified=true productVerified=false`；`notVerified=[gameplay,reconnect,unreliable delivery,four players,public NAT/SDR,weak network]`
- 对 `0921` 已收集报告的独立重判：`STEAM_PAIR_VERIFY PASS build/next-round/pair-live-20260929-0921/verification-recheck.json`（EXIT=0）
- `DRAIN_GUARD failures=0`（`build/next-round/h01-blindspot-20260929/drain-guard-20260929-0930.log`）

### 问题与修正

1. `package.json` 必须随包投递（guest 宿主 EXE 自检自己目录的清单），双账号测试准备文档第 6 步“同一个 package 目录复制到两端”要按**六个**文件执行。
2. 核对器 drain 规则方向写反，导致合法的“先取证、后丢对端”被拒；合成用例缺失让这条规则从未被验证（`missing finish-drain evidence` 直接报错）。
3. 教训：给核对器加规则必须同时补合成用例；规则要按**真机时序**钉住（本批 join 的 `peerGoneAt > evidenceAt` 正是合法形态）。

### 未验证边界

1. `route=unknown`（guest 走 QEMU user-mode NAT），未测公网/SDR/真实弱网。
2. 一主一客、单轮；未测重连、换楼、四端、超时/丢失注入。
3. `productVerified=false`：产品 `SteamSocketsTransport` 未进游戏场景，lane 账是适配器基线。
4. 游戏内验收（真实四端、Legacy 对比、游戏启动）未做（BuildOnly 约束）。
5. 本批未重跑 R12/R13：无候选输入变化 ⇒ 与上次同一候选、同一哈希。

### 下一步

1. 是否继续跑真实门（四端 / 弱网 / 公网 / 游戏内）由用户决定；本机侧只提供宿主与核对器。
2. `deploy_guest_package.py` 已收进 `native/steamnet_bridge/tools/`（`9B197753DD158902`，本轮 run 目录的一次性副本已删除），双账号准备文档第 6 步已补“六个文件（含 `package.json`）”；若把 VM 双账号纳入常规回归，下一步是给 `run_guest_pair.py` 加一个“投递前置”开关，避免手
工先跑投递。

---

## VM 实跑第二轮：H01 重连轮次 + 产品 tracker/governor bulk 阶段（2026-09-29 09:14–09:43，真实 Steam + 真实 VM）

本批接着用户“可以的。继续跑”的指示，把 H01 缺的两块补齐并在真实环境验证：**重连轮次**（`--cycles`）与**每轮产品 `BaselineTransferTracker` + `FrameWorkGovernor` 的 live  Bulk 阶段**。第一次带 bulk 的实跑失败并暴露出一个真实设计缺陷（每轮 bulk 的排空窗口是结构性竞态），改为确定性回执握手后重跑 PASS。

### 完成内容

1. **重连轮次（Phase A）**：宿主 `--cycles 1..5`（默认 1）；每轮 `new PairSession(adapter, identity, log, cycle, cycle > 1)` —— 新 generation ⇒ 新 listener/connect attempt，`Tick` 的事件校验按 `Generation` 过滤（`OperationGeneration != Generation` 丢弃、join 侧还要求 `AttemptGeneration == Generation`）；每轮记录 `cycle/generation/connectionToken/账目/rejectedConnections/finishDrain/关闭后归零/endedAt`，顶层字段取最后一轮；跨轮断言 `token != 0 && token != 上一个 token`。
2. **退休回执探针**：第 2 轮起双方各发一次「退休轮次的最终 Applied 帧」（lane 1 承载，声明 lane 3 / sequence 384）。接收侧在 `RemoteApplied` 未推进前拦截并记 `retiredReceiptProbes/retiredReceiptsRejected/retiredReceiptRemoteAppliedAtProbe`（必须为 0）；未武装时同形帧仍按原契约报错（负对照保留）。离线用例 `retired-receipt-probe-is-refused-and-unsettled` 钉住这一点。
3. **产品 tracker/governor bulk 阶段（Phase B）**：每轮会话完成后，host 用真 `BaselineTransferTracker` + `FrameWorkGovernor` 打开 `streamPeer 0`、`floorEpoch = cycle`、`transferId = cycle*100+1`、48 × 1024 B 的 transfer，按 `Peek`/`PrepareCurrent`/`TrySend(lane 3 策略)`/`NoteAccepted`（WouldBlock 计次）驱动到 `Complete` 再 `NoteApplied(handle, streamPeer, transferId, cycle)`；join 收 lane 3 字节并累计 FNV-1a。为复用产品 lane 3 策略，`PairSession` 增加 `LanePolicy(int lane)`（不私拷一份策略）。
4. **确定性回执握手（对缺陷 3 的修复）**：新增会话帧 `BulkReceipt = 7`（lane 1，sequence = 轮次，载荷 6 字节头 + ASCII `<bytes>:<checksum16>`，助手 `BulkReceiptFrame`/`TryReadBulkReceipt`）。host 读到回执（轮次/字节/校验和逐项相等）才进入本轮关闭，并记 `remoteReceipt`；join 收满后回执（WouldBlock 重试）→ 等对端关闭 → 记 `receiptSent/receiptSentAt/peerClosedAfterReceipt/peerGoneAt`。任一端若对端先消失立即显式失败（不再等满 `--timeout-seconds`）。
5. **核对器 `validate_cycles` + `bulk_evidence`**：逐轮要求 token 唯一、账目 `TOTALS`、探针 0/0（第 1 轮）或 1/1 且 `retiredReceiptRemoteAppliedAtProbe == 0`（第 ≥2 轮）、`finishDrain` 证据、关闭后全零；bulk 段要求发送方账本归零 + `remoteReceipt` 与本轮 `bytes/checksum` 一致，接收方 `landed`/字节/包数/`receiptSent`/`peerClosedAfterReceipt`/`peerGoneAt >= receiptSentAt`；跨端比对 `bulk.enabled`/`datagrams`/字节数/校验和，两端轮数必须相同。旧报告（无 `cycles` 键）仍可复判，缺口写进 `notVerified`。
6. **工具链**：`prepare_pair_jobs.prepare(..., cycles=1, bulk_datagrams=48)` 透传 `--cycles`/`--bulk-datagrams`（范围校验 `[A-Za-z0-9_-]{1,64}`、`1..5`、`0..256`），`plan.json` 记录两者；`run_guest_pair.py` 增加 `--cycles`/`--bulk-datagrams`/`--deploy`（`--deploy` 先调 `deploy_guest_package.deploy(lab, package, guest_directory)`，投递六个包文件并逐个复核客体哈希）；新增测试 `tests/steam-pair/test_deploy_guest_package.py`。

### 修改文件

| 文件 | sha256 前16 | 说明 |
| --- | --- | --- |
| `native/steamnet_bridge/managed/SteamPairHost.cs` | `7B574FD373BE78D5` | `--cycles`/`--bulk-datagrams`、`RunCycle`、`RunBulkPhase`、`RunBulkReceive`、`DrainQueue`/`RequireDrain`、`remoteReceipt` 握手 |
| `native/steamnet_bridge/managed/SteamPairSession.cs` | `5008D7D2353C0A6A` | `Generation`、`LanePolicy`、退休回执探针、`BulkReceipt = 7` + `BulkReceiptFrame`/`TryReadBulkReceipt` |
| `native/steamnet_bridge/build_managed_host.ps1` | `D24E591CA1840DAB` | `$sources` 补 `src/EtgMultiplayerWorkScheduler.cs`、`src/EtgMultiplayerBaselineTransfer.cs`（此前缺 ⇒ CS0246） |
| `native/steamnet_bridge/tools/verify_pair_results.py` | `E18F98A0E70F0672` | `drain_evidence`/`validate_cycles`/`bulk_evidence`（回执握手判据）+ `verify()` 跨端 bulk 比对 |
| `native/steamnet_bridge/tools/prepare_pair_jobs.py` | `5EBD928D8F82CEAF` | `cycles`/`bulk_datagrams` 透传与范围校验、`plan.json` 记录 |
| `native/steamnet_bridge/tools/run_guest_pair.py` | `C27155AB1100D2DA` | `--cycles`/`--bulk-datagrams`/`--deploy`（投递前置） |
| `native/steamnet_bridge/tools/deploy_guest_package.py` | `581DAAB96E92E026` | 抽出 `deploy()` 供 runner 复用 |
| `tests/steam-pair/SteamPairTests.cs` | `64B267571D4FFAE1` | `Duo.Connect(generation, probe)`、`options-cycles-range`、`retired-receipt-probe-is-refused-and-unsettled`（22 项） |
| `tests/steam-pair/test_verify_pair_results.py` | `2F11A35D289392B2` | 合成 `cycles[]`/`bulk`/`remoteReceipt` 与 30+ 组突变负例（含轮次矩阵、回执负例） |
| `tests/steam-pair/test_deploy_guest_package.py` | `B1968C589E44057D` | 投递工具用例（清单随包、逐个复核、哈希不符拒绝） |
| `docs/SteamNetworkingSockets双账号managed测试准备_2026-09-28.md` | `D687EE8A7AAD98E8` | 第 10/11 条、live 场景清单、验证表、首选包路径 |

### 验证结果

- 宿主离线套件：`STEAM_PAIR_OFFLINE passed=22 failed=0 realSteam=false realNetwork=false`（`native/steamnet_bridge/build_managed_host.ps1 -Test -BridgePath build/next-round/v05-native-20260929/etgm_steamnet_bridge.dll`，包 `build/next-round/steam-pair-20260929-093643-664-192fe410/package`）。
- Python 套件：`py -3.13 -m unittest discover -s tests/steam-pair -p "test_*.py"` ⇒ `Ran 17 tests … OK`。
- **失败运行（作为缺陷证据保留）**：`pair-live-20260929-0928`（3 轮 + bulk 48）⇒ `PAIR_RESULT FAILED`、host `status=TIMEOUT exit 4 detail "pair baseline timed out in cycle 3"`、join `status=PEER_LOST exit 5 detail "bulk drain in cycle 2: the peer went away before a fresh, valid, zero-queue reading of our own record"`；join cycle2 `bulkDrain ownEvidence=false evidenceAt=0 validSamples=153 freshSamples=0 pollsAtStart=14 pollsAtEnd=14 peerGone=true peerGoneAt=14.173`，host cycle2 `cycle-clean` 16.73（两端时钟差 ≈2.37 s）⇒ 只差约 0.2 s 且对端消失后 `PeerStatsPolls` 不再前进，窗口在结构上不可能赢。
- **修后运行**：`pair-live-20260929-0940`（同参数）⇒ `PAIR_RESULT PASS`（57.77 s，host exit 0 / worker `EXITED_OK 0`）；`verification.status=PASS adapterBaselineVerified=true cyclesVerified=true productVerified=false`，`scope` 含 `product tracker/governor bulk phase on each cycle`，`notVerified=[gameplay, unreliable delivery, four players, public NAT/SDR, weak network]`。
- 逐轮读数（host）：token `[1,2,3]`；`remoteReceipt` 分别 `{cycle 1, bytes 49152, checksum 27fce6f28aa48b25, receivedAt 8.523}`、`{cycle 2, … c6984b7b9e708b25, 14.070}`、`{cycle 3, … e4305e486e38eb25, 19.472}`；账本 `trackerActiveAfter=0 snapshot=0 bulkPending=0 started==done==48 peerPending=0 violations=0 acceptedDatagrams=48 wouldBlocks=0`。
- 逐轮读数（join）：checksum 与 host 每轮一致；`receiptSentAt/peerGoneAt` = `6.642/6.714`、`12.191/12.259`、`17.593/17.661`，`peerClosedAfterReceipt=true`（3/3）；`otherLanePackets=0`、`packets=48`。
- 前序运行 `pair-live-20260929-0925`（`--cycles 3`，无 bulk）`PAIR_RESULT PASS` 保留为“重连轮次本身已通过”的证据。

### 问题与修正

1. **每轮 bulk 的排空窗口是结构性竞态**（本批最重要）：排空证据只由「本端自身的新鲜零队列读数」构成，而关闭方自证后即刻关闭；对端一旦失去连接，`PeerStatsPolls` 不再前进 ⇒ 后关的一方永远拿不到新鲜样本。修法是让两侧都由**对端行为**判定终点：回执证明字节送达，对端关闭证明回执被读。**教训**：跨端握手不能用「各自观察共享统计」当同步原语。
2. 失败运行时 host 结果里**没有 `cycles` 键**（`Main` 只在全部轮次成功后写轮次数组）⇒ 失败场景只能从 `events.jsonl`（键为 `step`）重建时序；诊断时先看 host/join 事件时间戳与 `events.jsonl`，不要只看 `result.json`。
3. C# 5 限制：`Peek(peer, out BaselineTransferTracker.Transfer transfer)` 这种 out 变量声明报 `error CS1026` ⇒ 必须先声明再 `out`。
4. `build_managed_host.ps1` 的 `$sources` 缺 `WorkScheduler`/`BaselineTransfer` 时编译报 `CS0246`（`FrameWorkGovernor`/`BaselineTransferTracker`）⇒ 已补；该脚本是**既存 LF-only 无 BOM**（历史快照亦然），未按大仓 CRLF+BOM 惯例改写（不动既存状态）。
5. `RunBulkReceive` 需要 `session` 才能拿 `Peer`/`ConnectionToken` ⇒ 签名加参并更新调用点（原实现访问 `session` 报 `CS0103`）。
6. 核对器新增规则必须同时补合成用例（上一次 drain 方向错误正是这样漏掉的）；本批新规则一次性补了 10 组 bulk/回执负例。

### 未验证边界

1. 仍未验证：游戏内验收、四端、弱网/公网 NAT/SDR（guest 走 QEMU user-mode NAT，`route=unknown`）、换楼、丢包注入、`productVerified=false`（产品 `SteamSocketsTransport` 未进游戏场景）。
2. bulk 阶段的证据范围：单向、每轮一个 transfer、48 KiB、单 stream peer；不等于完整基线安装或四端调度。
3. 回执握手证明「字节送达 + 两端按序关闭」，不证明产品游戏路径真的这样收发。
4. 本批未重跑 R12/R13、未重新生成候选：改动全在 `managed/**`、`native/steamnet_bridge/tools/**`、`tests/**`、`docs/**`，不在候选收集面内（已核对候选 `r8-2f5cf218bd71-p79-47054c` inputs=444 不含这些路径），产品 `src/**` 与 bridge 源码零改动。

### 后续运行（本批追加，2026-09-29 09:39–09:42）

同上参数各跑一轮对照与稳定性：

- **负对照 `pair-live-20260929-0939-nobulk`**（`--cycles 3 --bulk-datagrams 0`，56.97 s）⇒ `PAIR_RESULT PASS`、两端 `status=PASS exitCode=0`；三轮 `bulk.enabled=false` 且 `datagrams=0`、无 `remoteReceipt`/`receiptSent`；核对器 `verification.status=PASS cyclesVerified=true`，`scope` 仍含 bulk 措辞但 `notVerified` **多出 `tracker/governor bulk phase`**（即缺口被如实标注而非静默通过）。逐轮：token `[1,2,3]` 两端一致；退休回执探针 cycle1 `0/0/atProbe -1`、cycle2–3 各 `1 探针 1 拒 atProbe 0`；`finishDrain` 两端自身证据成立（host polls `4→5/9→10/14→15`、join `5→7/11→12/16→17`，`lastPending=lastUnacked=0`）。
- **五轮稳定性 `pair-live-20260929-0941-c5`**（`--cycles 5 --bulk-datagrams 48`，68.36 s）⇒ `PAIR_RESULT PASS`、两端 `status=PASS exitCode=0`、`verification.status=PASS cyclesVerified=true productVerified=false`、`notVerified=[gameplay, unreliable delivery, four players, public NAT/SDR, weak network]`（**不含** bulk 缺口）。逐轮：token/gen `1..5` 唯一递增；host `remoteReceipt` 校验和 `27fce6f28aa48b25`/`c6984b7b9e708b25`/`e4305e486e38eb25`/`e0852c6113658b25`/`10a58e7761263325`（均 49152 B，`receivedAt` 8.543/13.874/19.343/24.681/30.080），join 逐轮一致且 `receiptSent=true`、`peerClosedAfterReceipt=true`（5/5）、`peerGoneAt > receiptSentAt`（6.756→6.828、12.087→12.157、17.556→17.625、22.895→22.962、28.292→28.363）；退休回执探针 cycle1 `0/0/-1`、cycle2–5 各 `1/1/0`；`finishDrain` 两端各轮自身证据成立（host polls `4→5…24→25`、join `5→7…29→30`）。

### 下一步

1. 真实门继续由用户决定：重复连接/超时故障注入、进程级弱网、四端、游戏内验收。
2. 已补的两条自检（`--bulk-datagrams 0` 负对照、`--cycles 5` 稳定性）可在后续修改后在用户授权下重跑。

## 测试发行包 v0.9.2-p79-sns-20260929（2026-09-29 16:50–17:05，BuildOnly 出包）

> **已被取代（2026-09-29 17:25）**：按用户 m04308 的要求改为 **v0.9.4 / 协议 80** 重出（见下一章）；本章所述 zip、`.zip.sha256`、`dist/pkg-v0.9.2-p79-sns-20260929/` 与 `dist/package-p79-sns-20260929.ps1` 已从 `dist/` 移除，哈希保留在本章与顶部状态段。

### 完成内容

1. 新建发行说明 `docs/STEAMNET_SOCKETS_2026-09-29.md`（`42A98EBBF09B09D4`）：包内容、Sockets 启用方式与“不静默回退”、证据清单、边界、已知未收敛项。
2. 新建 stage `dist/pkg-v0.9.2-p79-sns-20260929/`（`README.md` `E21A008784B45801`、`BUILD-INFO.txt` `37323CC4BCFE6FEF`）。
3. 新建打包脚本 `dist/package-p79-sns-20260929.ps1`（`A6C571CC7EC733BF`，CRLF+BOM）：钉死 DLL/桥哈希；核对候选 profile 的 444 条输入逐条哈希；校验桥 `.build.txt` 戳（`moduleSha256`/`abiVersion=4`/`buildId=2026092801`）；Mono.Cecil 校验协议 79 / 版本 0.9.2 / 内嵌资源 63；运行时文件必须与已部署环境同哈希；stage 白名单与载荷数；zip 回读逐 entry 重算哈希；已安装插件前后不变；写 `.zip.sha256`。
4. 出包：`dist/EtG-Multiplayer-v0.9.2-p79-sns-20260929.zip`（2,027,393 B、21 条目，ZIP-SHA256 `0C4CA0279C00F7C3E3F5C0982A22A630EF6BD1064F9062AB268AD5C4BBB85024`）+ `.zip.sha256`；载荷 20 个文件（14 个运行时 + 插件 DLL + 桥 DLL + 桥 `.build.txt` + `README.md` + `BUILD-INFO.txt` + 发行说明），`SHA256SUMS.txt` 1958 B 覆盖全部 20 项。
5. 出包前在**当前树**重跑全套离线套件，证据目录 `build/next-round/dist-verify-20260929/`。

### 验证结果

- V01 144/0、V02 21/0、V03 35/0、V04 生产者矩阵 50/0（findings=3）、V04 重传见证 48/0、V05 契约 55/0。
- S3 基线（修后）22/0、`harnessMismatches=0`；S2 组合 15/0；发送边界 6/0；绑定 6/0；准入 4/0；检查点 5/0。
- Adapter 62/0；Native loader 10/0；native 夹具（`-PostFix`，当前源码）105/0；`gen_managed_dto.py --check` = `managed : up to date`。
- 托管宿主离线 22/0（当前宿主源 + 本包桥，包 `build/next-round/steam-pair-20260929-165956-917-4dc75314/package`）；核对器 python 套件 `Ran 18 tests … OK`。
- 策略门 `declared=150 values=130 reachable=130 unreachable=0 domains=3`、`rows=129 audited=129 planned=0 deltas=52 reasons=0`、`classified=129 unclassified=1`。
- R12/R13（Windows PowerShell 5.1，`-CandidateManifest` 指向新候选）`infra=PASS candidate=r8-e7084c61f566-p79-c5fa3e protocol=79 recovery=6 failures=0`。

### 构件来源

- 插件 DLL：`build/EtgMultiplayerMod.dll` 重建为 `E7084C61F566E9B6B2EDE7BC4FC355129AB13F052ADBE0A8B0F7D66EA878DD7F`（重建前 `79EF364B530970B9C6761CFB46039BFB425DF112499D8E533A652A160CFF7788`，备份在 `build/next-round/pkg-sns-20260929/EtgMultiplayerMod.pre-rebuild.dll`）；剥离 MVID 后 TYPES 429 / BODIES 3848 / RESOURCES 63 指纹与先前构建逐项相等 ⇒ 只有 MVID 及其派生合成类型名不同。
- native 桥：重建为 `2DB9C0E7E76D67D899F75A2C6CDB56F7968074F1FE981D8CDE7D9ACB4DCE63F7`（`build/next-round/dist-verify-20260929/bridge/`）；与同一份源码在 12:47 的构建逐节比较：`.text`/`.data`/`.pdata`/`.reloc`/`.fptable` 相等，仅 `.rdata` 不同 ⇒ 桥构建字节不可复现，只能按哈希钉死 + 注明等价性。
- 候选：`r8-e7084c61f566-p79-c5fa3e`（`build/candidates/r8-e7084c61f566-p79-c5fa3e.json`，`AE8C57B9E0569ABF`，inputs=444）由 `build/make_candidate.ps1 -Note 'SNS dist 2026-09-29: …'` 在重建后铸造；打包脚本核对 `productSha256` 与全部 444 条输入。

### 问题与修正

1. `tests/test_s3_baseline.ps1 -CandidateManifest` 用 `Join-Path $repo $relative` 解析候选路径，而 `make_candidate.ps1` 写的是相对**游戏根**的路径（`multiplayer_mod/...`）⇒ 直接传原始候选会报 `Candidate input missing: multiplayer_mod/build_and_run.ps1`。修正：候选审计改由打包脚本按游戏根完成；S3 运行不带 manifest（其 `frozen-inputs.csv` 记录本树哈希）。
2. `-Prefix`（修前）运行需要 `-SourceRoot <冻结的修前树>`；仓内残留快照 `build/next-round/s3-baseline-20260928-231211/src`（6 个文件）与 `build/next-round/s4-fix-backup-20260929/src`（4 个文件）都不完整，而冻结清单要 11 个 src 文件 ⇒ 本轮无法从这些目录复跑 pre/post 配对；沿用第三轮与第四轮已记录的配对证据，未伪造新数据。
3. 构建不可复现（managed 只差 MVID、native 只差 `.rdata`）⇒ 发行脚本一律“钉死哈希 + 注明等价性”，不做“重编译再比字节”。
4. 出包前发现另一会话 12:39–12:47 的第四轮改动已在树上（8 个候选输入哈希变化、候选 `r8-79ef364b5309-p79-efde9d`）⇒ 出包前把整套离线证据在本树重跑；未回退其改动。

### 未验证边界

- 未部署、未启动游戏、未切 Steam 账号、未替换已安装插件（`INSTALLED-UNCHANGED 4886AC719AB236D7E44DA8BDE52F8907771E05C35A5F60F75214F10321251E21`）。
- Sockets 后端未在游戏内验证；四端、公网 NAT/SDR、弱网与丢包注入、换楼、游戏内验收均未验证。
- 包内第四轮修复只有离线证据（另一会话记录：无 live、无游戏、无长测）；包内引用的 live 运行发生在其之前。
- 已知未收敛项：整快照信用不约束接收/安装队列上界（D6）。

### 下一步

1. 由用户解压/安装本包并在游戏内验证（BuildOnly 约束下本轮不部署）。
2. 若要收口“第四轮修复无 live”的缺口，可在用户授权下用重编宿主包重跑 `--cycles 5`。

## 测试发行包 v0.9.4-p80-sns-20260929（2026-09-29 17:05–17:25，BuildOnly 出包）

### 完成内容

1. 版本/协议升号（用户 m04308 逐字：「0.9.4 p80吧？每次更新dist，协议号都更新一下比较好」）：`src/EtgMultiplayerProtocol.cs:442-446` 加注释并把 `Revision` 79→80，`src/EtgMultiplayerMod.cs:46` `PluginVersion = "0.9.4"`；测试侧去硬编码：`tests/S2IntegrationTests.cs:358/363` 改用 `WireProtocol.Revision`、`tests/steam-pair/test_verify_pair_results.py:85` 合成报告改 `"wireRevision": 80`。核对“无其它硬编码”：`SchemaFingerprint` 由 `Revision` 在静态构造派生（`src/EtgMultiplayerProtocol.cs:594-618`）、`tests/R2ContractTests.cs:625` 用 `"etgm-wire-v" + WireProtocol.Revision` 动态断言、native 侧无 wire 常量、核对器只要求 `wireRevision` 为整数且两端一致、`src/EtgMultiplayerSteamLobby.cs:231` 只比对自己传入的期望值。**无线上格式改动**，升号只为让混用发行版在握手期直接拒绝。
2. 重建与候选：`build_and_run.ps1 -BuildOnly` ⇒ `BUILD-OK NOT-DEPLOYED`（1.41 s，仅既有告警）；Mono.Cecil 读回 `REVISION 80 / VERSION 0.9.4 / RESOURCES 63`；`build/EtgMultiplayerMod.dll` = `0ED782E6A7FD6B8946FA6A0B341E2A5555A52FEDFBA8124EE1F7CA47CBCFFE05`（3,020,288 B）；候选 `r8-0ed782e6a7fd-p80-103324`（inputs=444，protocol 80 / recovery 6）。
3. 出包前 21 步离线电池（`build/next-round/dist-verify-p80-20260929/run-battery.ps1`）⇒ `BATTERY steps=21 failed=0`（16.77 s），读数见「验证结果」。
4. 发行文档：新增 `dist/pkg-v0.9.4-p80-sns-20260929/{README.md,BUILD-INFO.txt}`；`docs/STEAMNET_SOCKETS_2026-09-29.md` 抬头与证据块改为 0.9.4 / 协议 80。
5. 打包：`dist/package-p80-sns-20260929.ps1`（CRLF+BOM，7,702 B）⇒ `PACKAGE-VERIFIED protocol=80 version=0.9.4`；独立复核脚本 `verify-zip.ps1` 重算 21 条目。
6. 清理被取代件：p79 包的 zip / `.zip.sha256` / stage / 打包脚本从 `dist/` 移除（哈希见上一章），游戏根误写 scratch 目录删除。

### 修改文件（sha256 前 16）

| 文件 | sha256 前 16 |
| --- | --- |
| `src/EtgMultiplayerProtocol.cs` | `5204C94EC24FF855` |
| `src/EtgMultiplayerMod.cs` | `73E7F030F6A56F6E` |
| `tests/S2IntegrationTests.cs` | `E3776022C2F35BE0` |
| `tests/steam-pair/test_verify_pair_results.py` | `64E9671A8B3D5276` |
| `docs/STEAMNET_SOCKETS_2026-09-29.md` | `7700544CBDE796C2` |
| `dist/package-p80-sns-20260929.ps1` | `4D8A93670061AA51` |
| `dist/pkg-v0.9.4-p80-sns-20260929/README.md` | `201F6D90655B8079` |
| `dist/pkg-v0.9.4-p80-sns-20260929/BUILD-INFO.txt` | `F07C1944C0E0104D` |
| `build/candidates/r8-0ed782e6a7fd-p80-103324.json` | `BCA990E53A9302D8` |
| `build/next-round/dist-verify-p80-20260929/run-battery.ps1` | `501E6A4925B04431` |
| `build/next-round/dist-verify-p80-20260929/summarize.ps1` | `0A3F3B474B99D801` |
| `build/next-round/dist-verify-p80-20260929/verify-zip.ps1` | `E56AFAB528799F29` |
| `build/next-round/dist-verify-p80-20260929/normalize.ps1` | `D04CF9606A24C3E9` |

### 验证结果

- 电池（`build/next-round/dist-verify-p80-20260929/<step>.log`，汇总脚本 `summarize.ps1`）：V01 `144/0`、V02 `21/0`、V03 `35/0`（`V03_SCOPE native-event-queue=unreachable-offline`：managed 从不调用 `EgmNet_GetContextStatus`，native `droppedEvents` 无人读，夹具未建模 256 上限）、V04 生产者 `50/0 findings=3`、V04 重传 `48/0`、V05 `55/0`、S3 修后 `22/0`（`WITNESSES mode=postfix harnessMismatches=0`，含 S4_unknown_only / S4_empty_clears_old_cells / S4_install_duplicate / S4_cache_reopen CONTROL_PASS 与 WATCHDOG_FLOOR）、S2 `15/0`、发送边界 `6/0`、绑定 `6/0`、准入 `4/0`、检查点 `5/0`。
- 策略门：`declared=150 values=130 reachable=130 unreachable=0 domains=3`；`rows=129 audited=129 planned=0 deltas=52`、`live=Control:15/State:5/Bulk:4/Event:fallback liveRows=24 reasons=0`；`POLICY_COVERAGE declared=130 classified=129 unclassified=1`。
- native / 宿主：native 夹具 `POST_FIX checks=105 failures=0`；DTO `managed : up to date`；Native loader `pass=10 fail=0`（N10 的 `steam_api64.dll not found` 为预期分支）；Adapter `pass=62 fail=0`；宿主离线 `passed=22 failed=0`；核对器 python 套件 `Ran 18 tests … OK`。
- R12/R13（Windows PowerShell 5.1）：`infra=PASS candidate=r8-0ed782e6a7fd-p80-103324 protocol=80 recovery=6 failures=0`（`build/next-round/r12-contracts-20260929-171413-200`、`build/next-round/r13-contracts-20260929-171414-726`）。
- 出包与独立复核：`PACKAGE-VERIFIED protocol=80 version=0.9.4`；`ZIP-SHA256 72E1717F750A6F6825F7D52DE54208E4E002592B45F73D2AC3D49E709E0BC4CD`、`BYTES 2028094`、`ENTRIES 21`；`verify-zip.ps1` ⇒ `MANIFEST lines=20 verified=20 bad=0`、`.zip.sha256` 与实算一致；`INSTALLED-UNCHANGED 4886AC719AB236D7E44DA8BDE52F8907771E05C35A5F60F75214F10321251E21`。
- 构件来源：`src/**` 为当前树；native 桥沿用既有重建件 `2DB9C0E7E76D67D899F75A2C6CDB56F7968074F1FE981D8CDE7D9ACB4DCE63F7`（buildId 2026092801 / ABI 4 / 260,096 B，本轮未重编）。

### 问题与修正

1. 桥未在本轮重编：沿用既有重建件；此前对多个重建件做过 PE 段级比对（`.text/.data/.pdata/.reloc/.fptable` 相同、仅 `.rdata` 不同），但**不作为等价性证明**，仅作沿用依据。
2. 打包脚本初版是 LF，按仓库规则改写为 CRLF+BOM（`normalize.ps1` ⇒ `BOM=True loneLF=0 bytes=7702`）。
3. `dll-constants.ps1` 被误写到游戏根 `build/...`（助手工具默认 cwd = 游戏根）⇒ 已删除；scratch 一律写 `multiplayer_mod/build/...`。
4. bash 双引号内的 `$` 会被吞（`ParserError: foreach 后缺少变量名称`）⇒ 含 `$` 的命令一律写成 `.ps1` 脚本执行。

### 未验证边界

- 未部署、未启动游戏、未切 Steam 账号、未替换已安装插件（`INSTALLED-UNCHANGED 4886AC71…`）。
- Sockets 后端未在游戏内验证；四端、公网 NAT/SDR、弱网与丢包注入、换楼、游戏内验收均未验证。
- 既有 live 证据（`pair-live-20260929-0935/0940/0941-c5/0939-nobulk`）发生在第四轮修复与本次重建**之前**，不是本字节构建的实机结论；第四轮修复之后只有离线证据。
- 已知未收敛项 D6：整快照信用不约束接收/安装队列上界。

### 下一步

1. 由用户安装本包并在游戏内验证；若要收口「第四轮修复无 live」，需用户授权后重编宿主包重跑 `--cycles 5`。
2. 后续每次更新 dist 同步升协议号（用户要求），沿用 `package-<tag>-<date>.ps1` 门禁模板。

## 2026-09-29 真实联机日志修复（BuildOnly，未部署）

用户提供的本次双机实战实际使用 `steam-p2p/p2p1`，不是 Sockets。详细报告见 [真实Steam联机日志分析与修复](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/真实Steam联机日志分析与修复_2026-09-29.md>)。

- 修复 Legacy 接收通道饥饿、房间重复发布、悬挂物假触发/重复 revision、敌弹无界追赶速度、掉落创建失败丢队列及退出后 magnificence 每帧重置；远端进房保护缩小到封门动作。
- 补齐普通掉落生命周期日志，失败定义按每项 0.35 秒、每 tick 四次、公平轮转重试。未放宽所有权、距离、恢复或 ACK 规则。
- 新回归执行提取的产品方法：冻结修前 33 项中 14 项失败，修后 33 项全部通过。V01、发送边界、S2、S3/S4、V04 重传、生成权威编解码、Sockets Adapter 离线套件也通过。
- 完整 C# 5 BuildOnly 成功；新 DLL SHA256 `71FCD1ED520F82CF2D098BEDBEE32A570AFF74137D0C0A089B3A5DD1B4733062`。已安装 DLL 保持 `0ED782E6A7FD6B8946FA6A0B341E2A5555A52FEDFBA8124EE1F7CA47CBCFFE05`，未启动游戏、未部署、未更新 dist。
- “个别区域无怪”尚未完整定位：本次地图最终指纹相同，而且 Dance_011 有主机进房记录和客机权威敌人数 2。不能把相邻保护逻辑修正视为该症状已收口。所有修复后真实双机效果仍待验收。


