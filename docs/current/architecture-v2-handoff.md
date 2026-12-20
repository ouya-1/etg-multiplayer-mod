# Architecture V2：维护场景与交接（2026-12-21）

## #3270：整轮合入后的隔离双开（接 PR #3269，`7f062e76e`）

**部分通过，不作整体放行。** 独立树 `etgm-v2-live` 从主线重建 0.410.0，wire255/compat410。双端各用独立 BepInEx、预加载存档重定向和私有桌面，固定种子 892748981、同机 UDP 127.0.0.1:28101/28102，按对串行。未部署、未用 WINDOW；不等同于验证 Awake 前所有 I/O、Steam 联机、异地四端或自然全流程。只修测试编译输入、观测点和夹具，不改产品、比较器或阈值。实测不替代 #3242 的三项新业务写集。

- **原 #2474 范围 headless 按场景 11/12 通过**：大厅通过，滚桶失败；六组烟测与重构四专项通过。另测 #68 金币主客入账各一次。23 对实际启动（含补测与失败，22 headless、1 desktop）均握手、双端退出 0、零残留。按场景与原始报告分列于[覆盖台账](../../etg-test-lab/COVERAGE_LEDGER.md)，不覆盖原始失败。
- **重构专项 4/4 PASS**：主客插件挂点 1626/1624、六类迁移类型；倒地→救援→复活一次，主客生命分别 1、3；传送双方同格 (126,46) 停留 1005/1002 ms；0x83 返厅序号 1，epoch、楼层归零，输入未锁，稳定 1003/1005 ms。地图与返厅首轮旧成员读取失败另存，适配后新运行通过。不把传送当作隐藏入口自然触发。
- **#3271 保持开放**：两种模式均同步大厅、进入首层并完成同一网络桶 859399114 的注销、位移和破碎。headless 客机 seq124 破碎、126 完成、127 仍报 rolling，后两条同帧 2494；原判 `kickable restarted after termination`。desktop 双端 D3D11，主机完成后下一帧也有 rolling；比较器先因错误记录判 FAIL（主 38、客 32，双日志可重复，不等于 70 个独立缺陷）。不套 headless 豁免。下一步按实例逐帧区分破碎、位移、动画残留与真实重启，并用同条件对照归因桌面日志；不据此断言 V2 回归或误报。
- **#3272 保持开放**：受控枪械 Goop 整组 RED。修正主机发布观测点后，384 干控、132、333 各双端 GREEN；608 主机电击场景等待客机稳定超时，608 客机及 196 双端未启动，合计 4 YELLOW。客机有两次快照应用记录，但缺终态，不能推断安装完全正确。保留 5 秒上限，下一步记录静默条件、恢复与双方操作截点。

**本轮离线复核**：BuildOnly、Harmony 2608 对（与 `callgraph-c3bcecbdb` 逐项一致，0 错、30 既有 AUDITED）、2096 669/669、比较器自测 18/18、Core 11/11 通过。10 路径 Affected 710 PASS / 0 FAIL / 52 BLOCKED（均未获离线准入，退出 1），无超时、缺项或提前停止，762 项逐 ID 同 #3269。已清独占运行临时目录、构建中间产物和静审请求，保留原始证据与同一候选供 #3271、#3272 对照。

## 上批离线：#3242 P 复核与 #3265、#3266、#3268（接 PR #3267，`79a7041f7`）

**范围结论**：#3232 的 H3-R、L1、N、O 完成约定离线范围；#3238 L2/L3、#3239 M1–3/M5 只完成子项。P 有两个真实写集和一项综合复核，不是五个场景全过，更不表示整个协议层已能脱离插件独立编译。当前没有找到下一项同时具备明确问题、离线可验和独立维护收益的改造；不把继续拆宿主当作验收替代品。

### 原审计第七节：按真实改动算成本

| 场景 | 依据和边界 |
| --- | --- |
| 新网络消息 | 未发生。#3239 目录请求、#3265 同伴抚摸、#3227 空响均为既有消息。M4 随首条真需求核 Wire、校验、分发注册和业务写集，不能靠现有全字节对照补勾。 |
| 新共享资源 | 未发生。#3247 个人币返还、#3266 拾取与已有共享钥匙均非新经济资源。L4 等实际资源的经济、协议、接入写集，核无直接写 Session 内部字段。 |
| 大厅布局 | #3228 `f255113e6` 调整底栏，只动 LobbyMetrics（+8/−5）、LobbyPanel（+4/−2）、LobbyPresentation（+4/−3）。同 PR 两个空响文件属于独立 #3227。#3256 看板和 #3259 浏览亦无需改传输、玩家生命周期或幽灵装备；#3260 配置写权限不算布局改动。未验像素。 |
| Goop 安装 | #3211 `f0875d3b8` 对应 GoopBaseline（+74/−105）及 GoopBaselineReceiptCore（+1/−3），安装和报告成功后才推进，不改主机采集。该 PR 的 Session、大厅不归此项。#3262 跨层退役与 #3263 主机编码各有独立原因；物理上仍有同文件代码，不称全拆。 |
| 新 Boss 特殊表现 | 未发生。#3224 Meduzi 电弧 0xCC、#3230 夺心魔拖尾 0xBC 为既有通道。#332/#916/#924 的原生、视觉和现场缺证不是新表现需求。实际新增时核是否只改对应业务、原生接入和表现，无通用插件状态。 |

### 复核带来的三个实际改动

- **Q1 #3265**：0x25 的上行、路由、下行与应用原来各判一次方向。由帧按当前 Kind 得出收发席位和绑定，避免 Request/Stop 与 Started/Ended 原地切换时读旧值。R14A 725 项覆盖本机、转发、错席、旧绑定、错误封套和即时反转，真实编码及封套，查席、应用终端和网络为替身。B02 47/47、86464 对照无差异。六个内存变体均被检出。
- **Q2 #3266**：地面领取与直接授予共用结果登记和广播，保座身份不是在线收件人，匿名在线席可收包；直接赢家另外纳入受益集合。地面先登记再注销、响铃后发，直接先登记再 BossRush 记账后发；不合并准入、信用、退役 255 或彩虹选择。真实双入口投影核成功、拒绝、超时、单次信用及副作用顺序，另过 W7-06 和鼠王清扫。六个变体均被检出，其中提前发送补显式登记断言后复核。两项 Dot 静审仅对可见代码 GO，非真实 ACK 或网络送达。
- **R1 #3268**：复查三方法环发现真实同步重入。旧版单人按键探测 8 次；三人时一次 D 切换探测 12 次，写 L3、R3、L3、R3。现由同一份名单先定默认席再处理输入，最后写各可用页一次，四个候选席只探测 4 次。保留按键优先级、禁输、页异常与缺统计报告。Cecil 核只有 Tick 调用刷新，轮询不反调。真实选页、刷新、输入分支、选席规则和统计源，键盘、连接和页面写入终端为替身，不证明 Unity 效果或帧耗。
- **R1 测试**：F6 单跑因历史字段数失败，退役四组迁移算术及旧位置约束，不改默认值、私有实例所有权、隔离、重复清理和漏清包负控。Dot 产品静审无阻塞；测试审阅输入截断，对换页与冻结提出疑问。核实 `Select` 以右页为主，刷新发现页面对象变化才重置选择，换页回本席 2；冻结时名单为 0、3，原席 2 不在，回首席 0。未恢复按五个旧字段名禁用的迁移约束。内存变体先遇类型重名、未用字段编译错误，不计检出；隔离命名空间并反转默认席后，重复写、重扫、漏禁输、忽略换页、错默认席、反方向、错误统计源、非活动页切换、漏左页九项均因行为差异失败。

### 同口径复算与止损

用 `callgraph-c3bcecbdb/task_a/CallGraph.cs` 原分析器和各独立树编译引用复算，`c3bcecbdb` → `d4b8e7c3f` 均 977 文件、0 错。产品 24 路径 +318/−458，无接口声明增删；实验室 35 路径 +1835/−304，含行为用例、投影适配及历史布局退役。静态反向位置 2659→2653（直达 395→393、嵌套 2264→2260），World 入/出/互调 179/114/86 不变。Goop 字段 239→238，跨用仍 29。未见静态赋值的 setter 仍 66，两个多写字段为原审计保留的动画/姿态诊断。不从静态数量推断运行频次或全局解耦。

方法环 10 组 51 成员→9 组 48 成员，最大仍 14；对比环成员只少结算重入。大厅布局与建房含委托边，关闭清理用 `restore=false`；嵌套包回校验入口有层级限制。同伴收发双方异席，彩虹替代物以 255 退役；英雄牺牲提交先清 downed，奖励退出续跑跳过等待，连续过去推进先出队再启动协程。这些不是需要统一拆散的同步递归。静态图不能穷尽委托、反射和虚分派。

保留 #3054 现有传输所有者及 0x0E 形状、来源、协商与组装边界；普通入站已给完整数组，单改薄桥不解决存档与屏障验收。#3060/#3090 的原生证据、#710 的现场定因和 #3238 L5 的真实弹体生命周期反例仍缺；未见 #3081/#3082/#3083 或 #3132–3157 整文件抽取的新收益。不重开已完成切片。下次按新增需求或可复现反例另定窄票，记录本次写集、未涉及模块和负控。

### 集成门禁

Q 两提交首次 Affected 709/1/52，唯一差异 WF-5 `idle pending n=200 frame=600: idle work or allocation`；原脚本独立进程通过，不知道是分配还是其他指标，未放宽断言。R1 独立树快进两提交后集成。BuildOnly 未部署，wire255/compat410 不变，Harmony 按角色、原方法和补丁与 `callgraph-c3bcecbdb` 的 2608 对逐项一致（0 错、30 既有 AUDITED）；2096 669/669，Core 11/11。证据 `C:\workbase\etg-v2-q-results`、`C:\workbase\etg-v2-r1-results`。仅离线，未实机、未部署、未用 WINDOW。

最终 `v2-r1-{core,affected}.json`：12 路径 Affected 710 PASS / 0 FAIL / 52 BLOCKED（全部未准入，退出 1），无超时、漏项或提前终止，762 项逐 ID 与 #3267 同状态，含 WF-5。已清本轮 Q、R1 独立树构建副本、重复请求和多余日志，保留失败及复核证据，不重试 N、O 被拒清理。

## #3241 O / #3261、#3262、#3263（接 PR #3264，`7ad3d630f`）

- **O1/O2 两个离线反例**：Begin 只容一块一格，首个键解码两格被拒后仍占唯一名额，另一个键的合法片无法入账；缺第二块时每秒重复第一块并收到 End，旧版把排队刷新当有效进度，三秒仍不重请求。两例为注入输入，不证明正常主机超额编码或线上复现。先核已有键的版本和重复，再核块数、总格数，最后才建键。以非空分片槽同时判重、判完整及报告诊断，去掉独立 received 数组。End 入队不刷新进度；有效新片仍更新时间。保留聚合冲突重开计时、早到 End 触发修复、缺片补齐后仍需匹配 End 的语义。
- **时序和边界**：Cecil 核 `TickFrameTail` 中 Repair→Drain→Install。待组装阶段仍可按时重请求；提交和安装期间不发重复快照请求，报告 WouldBlock 不发布 cut、不记回执、不重复写入。原生清理阻断包括排队片或待处理 End，单独等 End 不阻断；不合并成通用忙碌判断。沿用 #3211 及原有节流、计时、恢复和回执核心。
- **O3**：真实分片、End、安装 Tick 共享 `RetireGoopBaselineIfFloorChanged`。前两者仍先校验报文与当前 ID，后者仍先处理加载与阶段。换层一次计数→放弃队列、待处理 End、分片和安装声明→更新楼层→请求重放。旧 ID 不触发退役。不改全局换层、线会话或主机发送窗口。
- **O4 独立收益**：原主机分组按键另存客机组装块，编码只需房间和坐标。改在编码时从已有有序键取值，删除第三张字典、无读者的数组与 `CellsOfPart`；保留采样、快照 pin、排序、游标、发送预算和 ACK。Cecil 核分组、编码、栅格构造不再访问客机块。未量化游戏中分配或帧耗。
- **验证**：R12C 旧版扩展测试六处失败来自前述两例及后继断言。最终 163 项，含满键、冲突、逆序、迟到、看门狗和诊断；单管理器手填 2 万格，逐步检查每次至多 128 格，157 步，112 块，真实编码后解码核房间/有符号坐标、分片、槽和寿命，倒序入队，每次至多六片，排空后处理 End 到 Committing，不等于已安装。R8A 229 项含阻塞报告、原生清理投影与各阶段清层；另跑 I6、CellCapture、R29A、R34A、R36C、W4-10。11 个内存行为变体均检出。Dot 首次主机输入缺产品差异，只算测试审查；补充产品编码及退役片段两项独立静审均无阻塞。未执行真实原生、网络或 WINDOW。
- **门禁**：BuildOnly 未部署，wire255/compat410 不变，Harmony 2608 对与 `callgraph-c3bcecbdb` 逐项相同，0 错、30 既有 AUDITED；2096 669/669、Core 11/11；9 路径 Affected 710 PASS / 0 FAIL / 52 BLOCKED（均未准入，退出 1），762 项逐 ID 同 PR #3264，无超时、缺项或提前终止。R9A 与 #255 仅适配投影，不算通过。证据 `C:\workbase\etg-v2-o-results` 和本轮 `v2-o-*.json`。N 和 O 独立树清理命令分别被策略拒绝，构建副本、O 的 CellCapture 临时副本及冗余记录原位保留，未绕过。
- **下一步**：用 `callgraph-c3bcecbdb` 的原 `CallGraph.cs` 已复算该节点、#3264 和 O 候选；977 文件、编译零错误，方法环均 10 组 51 成员。抽查五方法同伴抚摸环、四方法彩虹选择环，发现重复的收发方向及拾取结果受益人规则。先按 #3265、#3266 收回，随后 #3242 P 复算，不把两个旧业务改动冒充新功能。

## #3240 N3 / #3259、N4 / #3260（接 PR #3258，`595705831`）

- **N3 反例与边界**：目录开始刷新、按钮未重绘，旧浏览回调仍用缓存房间发起验证。展示与点击共用 `CanVerifyRoom`，复查 Joinable、修复、忙碌与验证中状态；不取代目录的 ID 检查、新鲜元数据复核、超时与进入连接。W17-09 旧版失败、新版 87 项，含未重绘、超时、有效回包、重复响应、原生控件重建和真实 Back。W1-07 87 项含在途目标不被覆盖。
- **建房不是加入**：表单限制编辑、模式及提交，实际创建独立查可见性、清洗后名称、占用、传输和内容。Sockets 策略投影核未选、空名、重复提交及原回调成功；未测真实 SDK。两种来源 × Idle/Creating 时同帧两次 Back 只回一次，只有创建中先发 `create-cancel`，不走连接拆除；切页和取消终端为替身。W9-03 另核模态消费顺序。旧未准入 `test_replace_stop_session.ps1` 单跑缺 `networkMenuJoinView` 等依赖（CS0103），不算通过，未借此认定取消后的迟到回调或原生行为。
- **N4 所有权**：改键提交从插件→网络表现→配置的往返收回 KeyOptions；`NetworkUiHost` 不再提供 ConfigFile 或 ConfigEntry，文案和播放参数仍读原值，高亮按需提交给已有高亮所有者。未改调试发包、幽灵生命周期、装备或播放规则。布局局部性另见 #3228、#3256，不将既有混合文件称为完全解耦。
- **行为与测试调整**：W9-03 真实按键轮询及提交 95 项，含五键逐项写、禁键、武装间隔、鼠标、保存异常、冲突刷新与关窗；初版夹具误写只读地址，改用现有编辑入口。M6 2745 项，含两开关各自变化、同时变化与重复绘制的写入和保存次数，热循环零分配仅限夹具。W7-07 退役无关 KeyOptions 整文件成员数和历史顺序差分，保留模态读取与冲突行为；Stage6.13/14 33 项。Dot 两项仅审可见片段未见阻塞，不代实跑、反射、写盘或像素验收。
- **首轮集成**：Affected 708/2/52。W18-03 旧投影按新增成员数量截取，误纳保存逻辑缺 Config；改选真实姓名和轮廓依赖，退役原宿主成员布局和导入差分，新旧各 1032 项。R15B 替身改为三个标量，保留完整 TickGhosts 和每组 8192 次分配检查，黑洞 29 项、奶酪 32 项。Cecil 核候选 DLL 仅一个插件私有实例 `void CommitRebindKey(int, KeyCode)`，提交→刷行→关窗及七个只读值映射不变，端口无配置对象。未动产品适配测试。
- **门禁**：最终 BuildOnly 未部署、wire255/compat410 不变，Harmony 2608 对与 `callgraph-c3bcecbdb` 逐对一致，0 错、30 既有 AUDITED；2096 669/669、Core 11/11；16 路径 Affected 710 PASS / 0 FAIL / 52 BLOCKED（均未准入，退出 1），762 项逐 ID 同 PR #3258，无超时、缺项或提前终止。证据 `C:\workbase\etg-v2-n3-results` 及本轮 `v2-n3-*-final.json`。未用 WINDOW。接 #3241：#3261 分片拒绝不占名额，重复 End 不推迟重请求；#3262 三处跨层退役；#3263 主机编码去掉冗余接收块。不重做 #3211。

## #3240 N1 / #3256、N2 / #3257（接 PR #3255，`main@e49dccde0`）

- **离线反例**：原版看板先取名单写状态栏，再处理 F7/F8 调试预览，布局时再次取名单绘制卡片。单人主机按 F7，第二张卡已是 PLAYER，状态仍为 1/4，取值两次。预览仅改展示，不是实际玩家入房失败。Steam 和 LAN 两条生产路径原本每次取值都要构建数组。
- **改动**：`TickSteamBoardPage` 保留预览输入，先准备 LAN 地址再判断网卡切换和主操作可用性，实际扫描仍由原有标志控制。`LayoutSteamBoard` 只取一次 `TeamRoomEntries()`，把同一数组给状态栏与卡片，不跨布局缓存。两处消费改为看板私有，移除两处无调用的菜单转发及扫描标志读取端口。保留规则预览人数的独立语义，不动 #3228、会话名单生产、传输和生命周期。
- **入口与证据边界**：Cecil 核候选 DLL 的切页与常规刷新均先 Tick 再布局，开规则弹窗可单独布局；只按每次看板布局计，不承诺一帧只布局一次。W4-02 投影真实看板 Tick、布局、状态、卡片、缓存和 Steam 预览，260 项通过，含增减、关闭预览、首轮网卡、空名单、保座及独立布局换名单。名单入口计数用替身，混合行按输入注入；W16-04 另测真实 `TeamRoomEntryFlow` 组装，65 项通过；W9-03 输入链 54 项通过。12 个内存变体均触发行为失败。未执行真实菜单循环、Unity、网卡枚举或 Steam，不算像素和实机验收。
- **N2 只补联测**：Phase E 已将规则提交与界面刷新分开，不改产品。2367 以真实打开、应用、取消委托，经 `LobbyBoardPort` 接入 `TryCommitHostLobbyDifficulty` 和弹窗。打开时压栈→布局→首个标签获焦；更改后先重置投票、以新修订和新规则调用快照发送，再按需触发 Steam 发布、保存、弹栈、清草稿并交还焦点。无变化只保存后关闭；失权时拒绝提交并留在弹窗，访客刷新取权威值；取消不写。原预设切换、非 Steam 路径仍测。
- **N2 证据边界**：2367 209/209，另 12 个内存变体均触发行为失败，含错接按钮、提前焦点、漏保存和拒绝时误关。构造控件、模态、焦点、布局、发送、发布和保存为替身，检查调用次序及发送点状态，不证明实际打包送达、Steam 发布成功、配置写盘或原生输入。W22-04 另核候选源码编译及旧弹窗投影。
- **静审与门禁**：Dot 仅审 N1 产品和测试片段，均无阻塞；测试审查未看到完整 F7/F8 断言，旧版失败与新版通过按本轮实跑记录。N2 由本轮核源码、DLL 委托目标和调用次序，不计独立审查。最终 BuildOnly 未部署，wire255/compat410 不变，Harmony 2608 对按角色、原方法和补丁逐对一致，0 错、30 既有 AUDITED；2096 669/669，Core 11/11。8 路径 Affected 710 PASS / 0 FAIL / 52 BLOCKED（均未准入，含 `test_foyer_lobby_diagnostics.ps1`，退出 1），762 项逐 ID 与上批相同，无超时、缺项或提前终止。证据 `C:\workbase\etg-v2-n1-results` 与本轮 `etg-test-lab/runs/offline/v2-n1-*-final.json`。已清本轮构建副本、临时目录及冗余日志。未用 WINDOW。
- **下一步**：#3240 N3 核浏览与建房，区分按钮可用性与实际提交资格，不合并模态和连接流程。#3239 M4 仍等真实新消息。

## #3239 M3、M5（接 PR #3252，`main@80d601729`）

- **M3 #3253 反例**：主机接受同句柄的新接入尝试时，`ParticipantIdentityFlow` 可先摘旧连接、调用 `DiscardConnectionWork` 再为同一席位分配新绑定。旧版仅凭句柄和席位让迟到的 0x16 请求刷新 `lastRx` 并开始回包；另在保座超时及主动离席后，按句柄的目录游标和按席位的 Bulk 等待仍在。三项均为离线注入反例，非现场复现。
- **各层准入**：Session 先隔离待恢复传输、校验报文与来源句柄，解码统计不是业务接纳。`EnvelopeCodec` 校验作用域，`AdmitWorldEnvelope` 检查会话、epoch、wire ID 及封套楼层。0x16 走 Control 可靠传输但用 Floor 封套，不进合包；请求的 `packet[5]` 为协议号，不是席位。`TryGetClientWorldSender` 验主机、来源与已分席后，将目录请求纳入非零完整绑定比较，先于 `lastRx` 刷新。保留 E2 等各自身份规则、安装回执的前置处理、连接和全局恢复门；不另用内包楼层或目录指纹判定准入，持旧表仍可请求当前表。
- **所有权**：正常发完与主机退连接共用 `RetireCatalogTransfer`，由 World 解除该句柄的游标和该席的等待，只有正常发完才计完成。Cecil 核候选 DLL 的两处直接调用：`HandleTemplateCatalogRequest`、`DiscardConnectionWork`。Session 不直接操作两份状态。目录更新、换层仍走 M2 全目录失效点；保留其他连接、正常重试与独立的 Goop 工作类。
- **离线范围**：R15A 投影真实封套、0x16 形状与路由分支、E2 对照、恢复条件、目录构片和发送。Stage5.5/5.6 投影超时、退席与同句柄再用，另跑重连流、目录调度。握手换绑为替换绑定输入，未执行完整握手、外层 Session 泵、真实网络或 Unity。13 个准入与分片变体、6 个退役变体均触发失败。
- **M5 #3254 同口径复算**：沿用 `callgraph-c3bcecbdb/task_a/CallGraph.cs`，只在内存额外输出 World 跨文件调用的来源、目标和方法名。三棵产品树均 977 文件，Roslyn 编译 0 错。下表按解析到源码声明的调用表达式计，同文件不计。三次入、出向文件集合相同。

| 产品树 | 入向文件 | 出向文件 | 互调文件 | 入向位置 | 出向位置 |
| --- | ---: | ---: | ---: | ---: | ---: |
| `c3bcecbdb` | 179 | 114 | 86 | 619 | 267 |
| `80d601729` | 179 | 114 | 86 | 618 | 268 |
| M3 候选 | 179 | 114 | 86 | 619 | 268 |

旧图至 M2 少一处 Currency → `SendRunPacket`、多一处 World → `ClearStreamWaiting`，不等于少一次业务发送。本批只新增 Session → World 的目录退役调用，两文件原已互调。`BroadcastWorldPacket`、`SendWorldPacket`、`TrySendWorldPacketToPeer` 分别有 122/83/23 个外部调用文件（184/170/30 个位置）。原审计的 171/113/86 并未整体下降；静态图不计字段读写、委托取址或反射，接口目标不等于最终执行者，也不代表频次。真实收益是避免旧代干扰及集中退役规则，不造统一网络服务。

- **门禁**：BuildOnly 未部署，wire255/compat410 不变。Harmony 按角色、原方法和补丁逐对核 2608 对一致，含 `HandleWorldPacket` 的两个 Hit ACK 前缀，0 错、30 既有 AUDITED；2096 669/669，Core 11/11。首次 Affected 709/1/52，仅诊断清理投影缺退役调用（CS0103）；补上主客机清理轨迹后，按 10 路径重跑 710 PASS / 0 FAIL / 52 BLOCKED（未准入，退出 1），762 项逐 ID 与 M2 相同，无超时、缺项或提前终止。
- **静审与证据**：Dot 自动切换后，归属和行为两项初稿片段静审均无阻塞，不覆盖最终共享退役。按初审提示复核源码和 IL：仅共用撤销游标与等待，不以游标命中为前提，首请求发完也能清等待；断连不计完成。反例及实跑结果来自本轮，不是静审验收。`C:\workbase\etg-v2-m3-results`、本轮 `etg-test-lab/runs/offline/v2-m3-*.json` 保留静审、反例、首轮失败与重跑结果。已清本轮构建副本、临时目录和冗余日志。未启动游戏、部署或用 WINDOW。
- **下一步**：M4 未发生真实新消息，保留未勾；#3239、#3232 仍开放。接 #3240 N1：`BoardSubtitle` 和 `UpdateSteamBoardSlots` 各调 `TeamRoomEntries()`；先核同次刷新能否共享名单，区分独立布局、保座与 Steam/LAN 混合席位，不把规则预览人数等同于展示人数。保留 #3228 与委托注册，不预设必须拆分。

## #3239 M2，模板目录续传调度（接 PR #3251，`main@ee07accbd`）

- **#3250 反例**：`BuildEnemyDefinition` 或 `HandleEnemyRequest` 遇到新资源会增长目录并广播。`HandleTemplateCatalogRequest` 的补发进度按连接保存，调度器按工作类和席位记等待。旧实现发布新目录或清层时只撤游标，旧请求虽无续片仍能抢占优先级。离线投影中 17 项分两片，席 1 首片阻塞 100 ms 后刷新目录，席 2 首片能发、第二片被延期；只撤旧等待则两片都能发。时钟和网络是替身，未认定玩家现场触发。
- **归属**：在共用失效点 `ClearCatalogSendCursors` 同步退役 1–3 席的 `WorkClassBulk` 等待。按现役调用，该类分席等待只由目录登记，Goop 用 `WorkClassBaseline`。不重置整个调度器、信用或统计，不删除仍有效的老请求优先级。广播和按请求发送已共享构片，但预算、反馈和重试不同，保留两条路径。不改客户端安装核心和节流，不处理单独换绑。
- **离线行为**：原准入目录夹具投影实际发送、构片、调度和清层片段，保留安装、指纹和重试断言。旧实现刷新及清层均失败；修复后两条路径通过。对照席 3 的有效等待仍优先于席 1，目录作废后旧等待归零、同席 Goop 等待仍在；另用席 2 验证。覆盖无开放帧时广播延期而补发首片可尝试、`BufferConsumed` 推进、`WouldBlock` 后从同片续传。10 项内存变体均被检出；另仅移除新增清理时两条原失败重现。产品与测试独立静审 GO。不等于完整网络、150 ms 紧急调度或重绑实机验证。
- **门禁**：独立树快进到 #3251 后重跑，BuildOnly 未部署，wire255/compat410 不变。Harmony 角色、原方法、补丁逐对核 2608 对一致，0 错、30 既有 AUDITED；2096 669/669、Core 11/11。5 路径 Affected 710 PASS / 0 FAIL / 52 BLOCKED（未准入，退出 1），762 项逐 ID 与 #3251 一致，无缺项、超时或提前终止。目录夹具运行时 71 项。证据 `C:\workbase\etg-v2-m2-results`、本轮 `etg-test-lab/runs/offline/v2-m2-*.json`，最初对照见 `C:\workbase\etg-v2-m1-results\catalog-projection.log`。未启动游戏、部署或用 WINDOW。
- **下一步**：M3 从目录请求（0x16）与带身份消息对照外层封套、来源、会话、楼层、恢复和业务资格。`TryGetClientWorldSender` 对不同消息分判席位和绑定；目录请求不按命中消息的所有权处理，先核重绑是否有真实反例，不一律加闸。M4 无真实新增不造包，M5 另核依赖；#3239 和 #3232 不因本票关闭。

## #3239 M1，World 发送契约（接 PR #3248，`main@cc9130f48`）

**#3249 路径选择**。只补测试和维护依据，不动产品，不把 `SendResult`、广播布尔值或业务 ACK 相互替换。以下为本轮 BuildOnly DLL 对插件方法的 `call/callvirt` 位置数，不是文件数、运行频率或送达率。

| 入口 | 使用条件与结果 | 生产消费方和例外 |
| --- | --- | --- |
| `BroadcastWorldPacket`（188） | `true` 仅指路径接手。主机枪魂已开启世界且阶段 <3 时先复制缓存，重置和回执除外。其余未开会话、零 epoch 或空 wire ID 计拒绝并返回 `false`。合包可在零目标时返回 `true`。 | `DrainEnemyRemovalResends` 先更新重试时间，接手才扣剩余次数；不能推断 SDK 已收。 |
| `SendWorldPacket`（179，另有售卖委托取址） | 普通单播无结果。先过会话门，合包接手则等刷新，不接手则同步封套直发。 | `SendGhostShotIntent` 是不可合包的 E2；`RequestTemplateCatalog` 由业务侧按 0.25 秒节流。 |
| `TrySendWorldPacketToPeer`（31） | 不合包，也不处理 Blank ACK。无会话计拒绝并返回 `NotConnected`；否则返回传输结果。 | Goop 基线和目录有片时按 `Sent/BufferConsumed` 推进，非所有调用者都消费结果。Goop 尝试后结算工作量，探测另记；`WouldBlock` 保留当前片，本帧不忙重试。 |
| 专用来源与租期 | 普通单播内的 Blank ACK 仅在目标存在且席位相符时用请求方完整 binding 和当前层，不符不回落。`SendWrappedPoseForOrigin`（6）和 `RelayWrappedPoseForOrigin`（16）同步租借、`finally` 归还。 | `SendLocalPose`（1）跨目标共租；RageFace 重试用 `WrapPoseForOrigin`（1）自有封套，已封装则直接重发。Pose 缺 wire ID、Run 会话未就绪可走内包，不是 World 的降级路径。 |

- **证据**：对照 `callgraph-c3bcecbdb/task_b/il-edges.tsv` 与本轮 Cecil 只读结果，表内入口位置总数分别未变；编译器生成的协程编号变化不算调用增减。售卖 `ldftn` 不当一次实际发送，同名端口、动态目标与反射不计。此非 M5 全部依赖复算，不能据此宣称 World 入向减少。
- **行为**：准入 R15A 将普通单播替身换为实际发送分支，复用生产封套和合包器。E3 同一缓冲区依次广播 16、单播 17，源再写 18，刷新仍各一份；结果单播立即返回阻塞或接受。另核无目标、三种会话拒绝、枪魂缓存副本与阶段、重置/回执排除、ACK 错席与缺席。E3 用于对比分路，不声称线上 E3 走全部入口。独立静审语义 GO，测试首审要求保留意外直发失败和区分两份序号，修正后复核 GO；20 个内存变体均触发行为失败。未就绪时直发不等于队列满；传输、Unity 为替身，未测 SDK、送达或实机时序。
- **门禁**：BuildOnly 未部署，wire255/compat410 未改；Harmony 按角色、原方法、补丁与基线逐对核 2608 对一致，含 `HandleWorldPacket` 上的 LifeOrb/Punchout 两个前缀，0 错误、30 既有 AUDITED。2096 669/669；Core 11/11。4 路径 Affected 710 PASS / 0 FAIL / 52 BLOCKED（未准入，退出 1），762 项逐 ID 与 #3248 一致，未缺项、超时或提前终止。R15A 1020 项，另核回退漏发及重复入队均被检出。证据 `C:\workbase\etg-v2-m1-results` 和本轮 `etg-test-lab/runs/offline/v2-m1-*.json`。未启动游戏、部署或用 WINDOW。
- **下一步 M2 #3250**：`PublishDescriptorCatalog` → `ServiceCatalogBroadcast` 按全局游标逐片预留预算，未消费广播布尔值；`HandleTemplateCatalogRequest` 按 handle 续传、按席位计公平性，首片直接尝试，后续预留，空片跳过不计实发。离线投影发现重发、清层只清游标，旧等待可使新请求延期。两者已共享构片，不能仅因计时代码相似就合并，也不预判现场缺陷。M3 保留不同层的来源、会话、楼层和业务资格；M4 未发生真实新增，M5 另核。总表 #3232 仍开放。

## #3238 L3，个人金币返还（接 PR #3246，`main@a9075b114`）

- **#3247 入口与反例**：`CurrencyPickupPrefix` 和 `HandleCoinClaim` 进入返还，`TickCurrency` 驱动补发。主机接纳客机声明时记录 `announcedBy` 与原席位；主动退席允许复用席位。旧版领取投影中，先换人、原主换席、补发时旧席换人均会错找收款人；答复、撤币广播、首发返还三个抛错点都会留下已退币但未挂账的状态。换分支清账对照正常。以上为注入条件，不是现场复现。
- **改动**：`CurrencyClaimCoordinator` 负责个人币首发、补发和 ACK，复用现有待确认表。已知原身份就只找该玩家的有效连接；无身份来源才按席位首次解析，仍未知不入账。同分支断连保留，重绑定按本人当前席位重建 35 B 包，席位未变复用；保持 0.35 s 间隔，超过 120 次用 3 s，换分支退役。主机本地、延后或远端挂账先于领取答复、撤币广播和信用发送；修正 #3219 时保留的先发送后登记顺序，不重写扫层报告。登记不是送达，原生飞行、团队账本与协议未改。
- **证据**：两份生产源码与实际 Tick 分支离线投影，覆盖首发及重试换人、旧席 ACK、同币号换分支、发布失败、重复领取和客机去重、团队拒绝与持久 ACK。静审产品、测试分项 GO；按建议补旧席及旧分支负控，W21 共 108 项（51 项负控）。内存变体 16 项触发行为失败，另 1 项仅删除待确认表的分支比较未被检出，因入口仍拒旧分支；两处同时取消 ACK 分支检查时旧 ACK 误销账被检出。Unity、换席时序和传输使用替身，非完整重连、实机或网络送达。#710 的 18 项离线回归通过，不关现场票。
- **门禁**：独立树 BuildOnly 未部署，wire255/compat410 不变；Harmony 与 `callgraph-c3bcecbdb` 按角色、原方法与补丁逐对核 2608 对一致，0 错误、30 既有 AUDITED；2096 669/669、Core 11/11。8 路径 Affected 710 PASS / 0 FAIL / 52 BLOCKED（未准入，退出 1），762 项逐 ID 与 #3246 一致，无缺项、超时或提前终止。证据 `C:\workbase\etg-v2-l3-results`、本轮 `etg-test-lab/runs/offline/v2-l3-*.json`。清理本轮构建副本、临时目录及冗余日志。未启动游戏、部署或用 WINDOW。
- **下一步**：现有金币修复不算 L4 新增共享资源。L5 有真实弹体销毁、重绑、清层或退休证据才开，不凭体量拆分。接 #3239 M1，从广播、普通单播、带结果单播与专用消息的实际调用分类开始，保留各自的来源、预算、缓冲、ACK 与重试，不造统一转发层。再接 #3240–#3242；#3232 不勾整组。

## #3238 L2，老鼠 Boss 同层地面物重投（接 PR #3243，`main@5a8b35e74`）

- **调度纠偏，#3244 取消**：`96d268f99` 和 [v0.396.1](RELEASE-v0.396.1.md) 明确移除了换层自动清扫。`callgraph-c3bcecbdb` IL 边与当前源码一致，私有 `TryCommitPitSweepOnce` 没有生产调用者；有补发 Tick 不代表有挂账来源。直接调用旧入口投影出的拒绝误记、快照丢失及报告/发送抛错后重发，不是现役现场证据。撤下尝试修改，不恢复跨层玩法，不以旧夹具或 v0.401.0 发行描述认定跨层结转可达。#2359 原验收不变。
- **#3245 真实入口**：`HostRatBossRoomPitfallPostfix`、`HostMechRoomRewardPitfallPostfix` 分别接同层 1→2 和 2→3。旧版先退场再建新物，编码拒绝仍可能双登；建物失败或结果表无法腾位却已撤源。新物按原状态副本和归属准备成功才走原 `CommitHostPickup(...,255)`，退场拒绝销毁未登记的候选；只按新 ID 在表中计重投。512 地物满时替换沿用原名额，1024 总量仍需容纳退场结果。发布抛错不重投第二份，既有快照泵负责后续发布。保留每源房一次、拳赛逐槽掩码和失败重试。建物失败保留源，不保证塌陷后玩家能返回拾取。
- **离线边界**：夹具投影两处 Postfix、清扫、容量、创建、移除编码及提交；房间、过滤资格、原生生成/销毁、登记表操作、联网与 Harmony 调用环境为替身。旧版 10 项对照中两阶段正常与满地物表替换通过，拒绝、建物、总量、发送与登记后异常等 7 项未过；未认定玩家现场触发。现役路径产品和测试 Dot 静审分项 GO，按建议补满额时零生成、两阶段实际传入坐标；覆盖连续换房，10 个内存负控均触发行为失败。未验证 Unity 物理、客户端可见性或网络送达。
- **门禁**：独立树 BuildOnly 未部署、wire255/compat410 不变；Harmony 与基线逐角色、原方法和补丁核 2608 对无差异，0 错误、30 既有 AUDITED；2096 669/669，Core 11/11。8 路径 Affected 710 PASS / 0 FAIL / 52 BLOCKED（未准入，退出 1），与 #3243 的 762 项逐 ID 状态一致，无缺项、超时或提前终止。证据 `C:\workbase\etg-v2-l2-results` 的 `live-*`、本轮 `etg-test-lab/runs/offline/v2-l2-*.json`。清理本轮构建副本、临时目录和冗余日志。未启动游戏、部署或用 WINDOW。
- **下一步**：#3238 L3 从真实领取到经济入账和拒绝、退役，先核个人返还退币、发送与待确认登记的顺序及收款人身份，不预判缺陷，不重做 #3219，不凭离线关 #710。L4、L5 有真实需求或证据才做，再接 #3239–#3242。总表 #3232 不因单一子项完成而勾整组。

## H3-R 与 L1（接 PR #3231，`main@c3bcecbdb`）

**总表 #3232**：以 `callgraph-c3bcecbdb` 定位，按真实维护收益取舍。首批 #3233–#3237 共用一条生产路径和门禁；下一步 #3238 L2 清扫发奖、L3 共享经济、L4 新资源与 L5 弹体条件项，再接 #3239 M 消息、#3240 N 大厅、#3241 O Goop、#3242 P 五场景。M 是本轮新定义，不重开 A–K。调用图不等于执行证据，不凭闭票宣称原审计达标。

- **#3233 复现**：生产组包、主机准入、调度、实际奶酪 Prefix、租约、吞敌、ACK 编码及环境账本离线串跑。旧版同席同敌第二笔 102 未转入延期表，却被标为已转交，账本留 4（Busy），只有 101 重发的 Busy 回包。正常预测会阻止对已预测目标的再次碰撞，本例是主机可接收的条件注入，不是现场复现。旧版保座换柄、沿用事务号也未撤回原请求。
- **#3234、#3235、#3237**：同事务由连接账本去重，同敌异事务按各自事务号拒绝为 Unknown。租约到达先摘表正序，Tick 逆序先摘项，统一期限、epoch、来源席位与结算；保留每席 8 项、150 ms 含等号、结束水位及原生归属恢复。消费只回状态，延期所有者向原来源发 ACK 并更新其账本，不按当前席位扫描；去掉无消费者刷新桥和跨域回写。`DiscardConnectionWork` 退环境队列时撤回该席延期项，不退席位租约；换座及换层沿原清理。夹具投影连接和 `ClearEnemies` 相关语句，未执行完整重连、换层或 Unity。Harmony 调度、场景与发包为替身，不证明原生奖励或网络送达。
- **#3236**：#3082 的两项描述与主机常量不同。当前每次主机调度最多 3 项，普通重放每帧最多 2 项，专用重放另计。实跑双席轮转、crestOnly 过滤、注入满限 Busy 不登记及重试、撤销与过层；另在既有宝箱会话夹具内存投影实跑 3 项普通重放分两次 2+1、普通未决耗尽、终态延后出现与重复。未改调度、安装或重组，#3082 留开。
- **检查演进**：首轮 708 PASS / 2 FAIL / 52 BLOCKED，K4 与 Q3 冻结了整个 Goop 和主动道具世界文件。仅剥离对应迁移差分和数量，不将退役算通过。保留实例隔离、清层、准入与异常负控；补装填权限和四种组件、音效节流、钻机宝箱及归属行为。Dot 静审产品 GO，初审指出换柄会掩盖漏清、装填分支覆盖不全；补换柄前邻席、150 ms 两侧、死活目标和装填对照后分项复审 GO。W20 187 项；另在内存回放两条旧版反例，撤销、身份、期限、资格、账本、顺序、清层、容量、音频和选中宝箱共 11 个变体触发对应行为失败。
- **证据**：`C:\workbase\etg-v2-h3r-results`、本轮工作树 `etg-test-lab/runs/offline/v2-h3r-*-final.json`。BuildOnly 未部署，wire255/compat410 不变；Harmony 与基线清单按角色、原方法、补丁核 2608 对无差异（含 65 个陷阱 Prefix），0 错误、30 既有 AUDITED；2096 669/669，Core 11/11。14 路径 Affected 710 PASS / 0 FAIL / 52 BLOCKED（未准入，退出 1），与 #3231 的 762 项逐 ID 状态一致，无缺项、超时、提前终止。未启动游戏或用 WINDOW。

## K 夺心魔主机拖尾（接 PR #3229，`main@b53bf109b`）

**#3230 只收回现有 0xBC 发送链**。未发现需要新增消息或共享资源的已定增量。沿 #3090 核实，主机待发表原直挂插件，发布入口在武器特效，容量策略在客机网络接收模块，绑定、退役和清表在 Boss 子体。现在这些规则与独立发送泵同在 `EtgMultiplayerMineFlayerTrailHost.cs`，私有宿主接入保留在业务文件，不向邻居寄存或加转发。待发表随既有 `mineFlayerTrailHostState` 盘点和清理；反射根不变，叶名变为 `mineFlayerTrailHostState.Pending`。未动采集循环、接收行为、调度、发送器、预算泵、wire255/compat410 和 Harmony 接线。

- 发布和 Tick 共用主机可采集、世界载入与会话有效性判断，按地牢引用、楼层、epoch 和会话 ID 匹配。无效域清理，换域且时钟回退则先等时钟恢复；满 256 项拒新 ID、允许原 ID 的终帧替换。预算拒绝不提前构造几何。保留 #87 历史及铃铛缺证，#3090 原整票仍开放。
- W14 不再锁私有字段顺序、邻居写集或重复编译迁移前宿主；保留真实发布、编码和回执路径，I6 保留两次清理，F4 不要求主机发布寄存武器特效，O1 按现有集合验证盘点。静审对作用域有条件 GO，对原测试完整性 NO-GO，补单包终帧阻塞重试、单端点超时离队重入及跨层迟到终帧，复审限所见子范围 GO。初次删掉离队 Used 清零的内存变体漏检，再补同 ID 同序重入、仅一个端点阻塞与过期，最终 14 个变体均被捕获。
- 新旧宿主在同一组离线投影各过 115 项，另有 4 项泵投影；16384 次预热预算拒绝为 0 B。发包回调、预算和 Unity 为替身，不代表送达或像素通过。BuildOnly 未部署，Harmony 2608 对按角色、原方法和补丁一致，0 新错误、30 既有 AUDITED，2096 669/669、Core 11/11。11 路径 Affected 710 PASS / 0 FAIL / 52 BLOCKED（未准入，退出 1），无超时、缺项或提前终止，与 #3229 的 762 项 ID 和状态一致。证据：本轮工作树 `etg-test-lab/runs/offline/v2-trail-*.json`、`C:\workbase\etg-v2-trail-results`。未启动游戏、部署或用 WINDOW。

**止损**：不为移走私有采集端口或消除 partial 继续扩大改动。原五场景仍缺真实新增消息、共享资源和 Boss 表现；下一步以真实增量核写集，条件同 J，不凭既有通道的改造勾新增验收。

## J1/J2 消息与大厅写集（接 PR #3226，`main@de48815aa`）

**原审计五场景未整体达标。** #3211 有 Goop 安装纵切，#3228 有大厅底栏几何规则修改的局部证据。#3227 是既有消息、#3219 是既有金币、#3224 是既有表现，不算新增消息、共享资源或 Boss 表现。调用图的 14 方法大厅环和 206 处看板反向调用来自 `e315c03a9`，只辅助选点，本批不声称消环或全仓指标变化。

- **#3227 历史与现行边界**：`199e2b53a` 混合引入共享钥匙和 Boss 普通空响，不能把全部文件算给 0xFF。当时 Mod 同时处理校验和分发；今天 `WireProtocol` 定义 60 B，`PacketCombat` 筛包长、版本和保留位，`TransportPolicy` 登记 Control/ReliableNoNagle，`IngressAdapter` 筛当前主机和长度。Mod 仍配置 opcode、安装钩子，未动。真实收发只改武器域 `BlankBossCap` 和 `BlankBossCapCore`，不引入协议宿主编译依赖。
- **#3227 验证**：Wire 直接向带 8 B 前缀的最终缓冲写 BBC1，按有界切片读 GUID 和字段；保留独立 52 B API，值校验、局/层/玩家、上限、旧遭遇与次数判据不变。新增 `test_blank_boss_cap_wire.ps1` 编译真实组包、收包、重置和状态，楼层上限与游戏对象为替身。旧版黄金字节和行为通过、预热分配负控失败；同环境 8192 次组包 2031616→1376256 B（仍有 GUID 数组），同遭遇重复收包 1310720→0 B，不外推到整链。K1 不再冻结该单元全方法文本与顺序，保留状态隔离、清理、opcode 和条件编译检查。W22-01 来源/长度及 Stage6.9–12 通过。
- **#3228**：`LobbyMetrics`、`LobbyPresentation`、`LobbyPanel` 共享底栏尺寸；左侧取单按钮与双复制按钮组较宽者再留 12，右侧距主按钮 16，设计坐标再转屏幕像素。未改网络、玩家生命周期、幽灵装备、角标发布、交互和时钟。离线投影五处真实放置参数与 `LobbyPlace`，9 个尺寸（含窄屏）×3 个虚拟高与旧版一致；内存分别加宽复制、单辅助和主按钮，角标跟随。未执行端口转发或视图切换；不重验 #365/#389 像素或关闭 #3152。Dot 两项独立静审 GO，按建议增 1280×720 固定位置例。
- **门禁**：BuildOnly 未部署，Harmony 2608 对按角色、原方法、补丁与清单一致，0 新错误、30 既有 AUDITED；2096 669/669，Core 11/11。12 路径 Affected 710 PASS / 0 FAIL / 52 BLOCKED（未准入，退出 1），无超时、缺项或提前终止。对照上批 761 项 ID 与状态均不变，仅新增 BBC1 通过。大厅几何 470 项；另在内存对照基线与新版 BBC1 的 119817 例，含合法和非法输入、偏移 0–16、尾留 7 B，77747 接受、42070 拒绝，判定、值与合法重编码一致。wire255/compat410 不变，未启动游戏、部署或用 WINDOW。证据：本轮工作树 `etg-test-lab/runs/offline/v2-locality-*.json` 和 `C:\workbase\etg-v2-locality-results`。

**止损与后续**：无已批准的新消息或版式需求，不虚构 opcode、拆纯路由或改画面。随下一条真实增量核准入、注册、业务和兼容负控，按实际写集验收；若是新经济资源则检查是否侵入 Session 内部字段，新 Boss 表现则检查是否新增通用插件状态。旧失败与阻塞保留。

## I1/I2 Meduzi 弹体纵切（接 PR #3223，`main@81ece9ef9`）

**原审计五场景仍未整体达标。** 本次实际修改只涉及 `EtgMultiplayerMeduziProjectileVisuals` 和 `MeduziPresentationWire` 两个产品单元。未增加通用插件字段、跨域端口或补丁，不改采集调度、通用弹体、Beholster 宿主、传输与清层调用方。证明的是修改既有 Boss 表现和消费既有消息，不能算新增 Boss 效果或新增消息已验收。保留 #84 的历史结论及 #332、#916 票面。

- **#3224 主机**：原 `meduziProjectileLatest` 的唯一生产读取只看上一包种类和半径，不是补发源。现在仅在 `meduziVisualsState` 记每个 ID 最近的 Arc 半径；小于 0.125 抑制、等于则发，UV 使其失效。广播前已登记，重入和发送抛错不回退。真实 UV Trigger/Reset 和 Arc Initialize 仍为三处 postfix，共享事件序号，发号不随清层重置。
- **#3224 客机**：原半径、对象和只累加不消费的年龄三表变成每 ID 一条对象/半径记录。线上 age@44 仍发送、校验。禁用伤害 Update，只按 DeltaTime×速度绘制；初始化异常、孤儿、单 ID 遗忘和整组清层共用退休点，调用原生退场前摘记录。`Forget` 按记录的弹体退休，清待用值、序号、去重和电弧日志。原有外部 StopPresentation、清弹体仍传对应对象，不假设换绑时序已经实机证明。
- **#3225**：`PacketActors` 范围校验和 `IngressAdapter` 客机入口不变。0xCC 仍为 56 B；Wire 沿用校验器读取重放需要的值。先判新并记序号，再按 512 笔待用上限决定入队；满时原 ID 允许替换，新 ID 未入队仍保留序号。缺弹体、滚动组件或渲染器时保留值。旧版切片在待用期间改写原数组会读错 UV 偏移，新版 UV 与 Arc 均按接收时的值重放。该负控不证明线上缓冲区曾被改写。
- **测试**：新增离线 `test_meduzi_projectile_replay.ps1`，编译真实表现单元、Wire、序号与判新逻辑，Unity、Harmony、传输为替身。含坏包后同序好包、回绕、满队列、单 ID、绘制失败恢复、退场异常后其余 ID 仍清理、延迟重放；预热后 8192 次 Tick 为 0 B（非整链）。I9 只退役该单元的旧布局比对，W13-08 移除源码哈希，保留发号及七个负控；编码对照用实际广播。O1 初测锁定旧 `meduziArcAge` 失败，改按现行 Meduzi 集合生成运行时盘点投影，保留根身份、错类型与禁用零分配门禁，复测通过。
- Dot 对 I1 有条件 GO、I2 限定 GO。未验原生组件时序、跨 ID 同步回调和发布前编码异常，不为未证实的罕见情况添加防护。wire255/compat410 不变，未启动游戏、部署或使用 WINDOW。
- **最终核验**：旧版不改数组时对照通过，改写后 UV 偏移和 Arc 半径分别复现差异；`CanBorrowEnvelopeInner` 不含 0xCC，本轮未扩大借用。移除 UV 失效或原生退场的内存变体均被捕获。BuildOnly 未部署，Harmony 2608 对按角色、原方法、补丁同清单，0 新错误、30 既有 AUDITED。2096 669/669，Core 11/11；11 路径 Affected 709 PASS / 0 FAIL / 52 BLOCKED（退出 1，未准入），无超时或缺项。相对 #3223 的 760 项 ID 和状态均未变，只新增 Meduzi 一项通过。证据：本轮工作树 `etg-test-lab/runs/offline/v2-meduzi-*.json`、`C:\workbase\etg-v2-meduzi-results`。

**止损**：本条链已有独立维护收益，继续搬通用宿主只会扩大写集。下一步优先跟随一条真实新消息检查 Wire、校验、注册和业务是否局部，或以一次实际大厅布局变化核无关写集；无需求时不虚构消息或效果。以下为此前检查点。

## G1/G2 与 H1/H2（接 PR #3218，`main@fd4eea469`）

**原审计第七节的五种改动尚未全部验证。** #3211 有 Goop 安装单纵切证据；#3213 是既有消息入站、#3219 是既有金币回收，不是新增消息或共享资源。大厅布局、Boss 新表现仍缺真实改动验证。报告和两个 JSON 是 `e315c03a9` 的选点依据，不作新基线或通过证明。C2 未发现独立重复策略，D/E/F 见 #3212，入站、Marine 与 2096 见 #3218，不重开。

### G：解决上批留下的两个行为差异

- **#3219** `CurrencyClaimCoordinator` 的两个发放点输出可空金额，扫层消费，不再把调用当入账。团队在账本提交时计新金额，已付同源完成退役记 0；个人按限额后的钱包写入、延期或待付登记计，拒绝、无收款人或零额不计并记跳过。普通拾取和 claim 不消费报告，保留答复、发送和退役顺序；个人先发送再登记的异常窗口仍在，登记不证明收到。没有改钥匙或发奖标记，也不代表现场追币已解决。
- Dot 初审指出返回时才取金额会漏报，广播抛错复现期望金额/跳过 5/0、实际 0/1，改为在生效点写出；复审指出已付退役中断，飞行抛错复现期望 0/1、实际 0/0，移到退役完成后记 0。两负控及容量、去重、钱包、延期、在线发送待确认和离线已知/未知收款人均过；#2359、#2361、C6 为离线投影，不外推原票。Dot 最终仅对上述异常和正常去重三例静审 GO。
- **#3220** `HandleParticipantHello` 复用新席判据；局中新增席由 `NoteMidRunJoinAdmitted` → `PrepareActiveEffectsForNewMidRunSeat` 退休，重绑路径不再重复。保留原席换代退休、宝箱与射击清理。旧版 R22A 新席负控失败，修后 R22A 168、R26A 144，覆盖拒绝、重复、同端点保席重连、换代及大厅；前者跑 Hello 并计数，后者直测新席退休与 305/5 伤害切点，不当全链或跨端点证据。Dot 限定静审 GO。误单跑未准入 R28A：session 111 项后因既有 `Missing Identity.ProtocolRevision` 投影失败，单列不计通过，不改准入。

### H：环境陷阱入口，保留真实 Harmony

- **#3221** 从 145 条插件自补丁定位 `ApplyEnvironmentTrapRequest`，逐项核 11 文件、65 个 bool Prefix：`InstallMasteryTrapAndReplayHooks` 62、`InstallMasteryCaptureAndStunHooks` 2、`InstallMasteryStatusAndCollisionHooks` 1。13 个四参单动作、2 个分类器（蛋/宝箱）、4 个直接分支（双状态、双桌技、空投、镜子）、46 个另带参数或业务策略。均有主机/会话门与放行、截断分支，未见显式优先级和 `__state` 配对。61 个前缀直接检查倒地、57 个直接读主机楼层，不是统一后置条件；不推断运行时顺序。
- 64 个前缀直接发 ACK；奶酪吞敌经 `TryExecuteHostCheeseEat`，无租约可延期，外队列接管后由刷新/过期路径补 ACK 与账本。未拦截时原方法仍查陷阱与机关、距离及索引缺失。外层 `TryApplyQueuedEnvironmentTrapRequest` 设归属，`finally` 恢复正在处理的请求；保留外队列分支、Busy 重试、超时 Unknown 及 ledger 更新。未将该链改成通用路由。
- **#3222** 只收敛四宿主 13 处等价判定；环境入口取实例和角色，纯规则只判主机、会话、动作，既有 public 签名继续可调用，不新增公开别名。Roslyn 对照 65 处签名及首句后逻辑均未变，52 处整方法不变。旧/新实际首句投影对独立动作表各跑 13×8×256 组与 13 个空实例；只验放行，不把进入业务算作成功。另跑支架钥匙 37 例、R24B、M6、V8-C1。Dot 限定静审 GO。
- 与 `fd4eea469` 的公开方法逐一对照 13×4×256×256 组无差异；内存变体错绑动作、漏判客机、漏判会话均被抓到。首轮 BuildOnly、Harmony（2608 对，30 项既有 AUDITED，按角色/原方法/补丁与清单逐项同）、2096 669/669、Core 11/11 通过。19 路径 Affected 706 PASS / 2 FAIL / 52 BLOCKED。失败是 W20-04 锁旧 Hello 全体 token、M2 回填历史差分比对非镜子整文件。退役迁移部分，不更新历史基线，不把退役算通过。W20-04 保留实际写包、计时、重置，实测 Blank ACK 布局；#3164 Steam 绑定拒绝一次计数和拒因改由 R22A 验（169 项）。M2 保留回放、原生字段及协议检查，执行四个真实镜子钩子，补错动作、客机、清层与实例隔离，33 项通过。

### 集成复核与止损

- Dot 认可两夹具的业务投影，但附件不足以签完整退役。这里仅退役旧 token、字段计数、名称和整文件还原，不退役套件。W4-09 另核 #3164 字段及先计后拒，R12B、CompatWireMap、M6 admission、R23A 核布局及新旧握手；三组布局输出另按 0x8401 独立算术对照。M2 保留实例私有状态、清层调用、桌子时钟/回放、宝箱模式、悬挂反射和陷阱缓存检查，四个钩子仍由 DLL 契约核绑定。内存去掉拒绝计数、错改布局、清层空操作和取消镜子异常回滚均被捕获。不据此宣称全部选槽组合、清理相对顺序、协程和原生执行已验证。
- **21 路径最终门禁**：BuildOnly 未部署；Harmony 2608 对逐项同清单（含 65 陷阱），0 新错误、30 既有 AUDITED。2096 为 669/669；Core 11/11；Affected 708 PASS / 0 FAIL / 52 BLOCKED，超时、缺项均 0，与前批 760 个 ID 和状态逐项一致，未准入使退出码为 1。证据在本轮工作树 `etg-test-lab/runs/offline/v2-gate-integrated-*.json` 和 `C:\workbase\etg-v2-gate-results`。未实机、部署或使用 WINDOW。
- **下一步**：不因调用图热度继续 H3，也不为搬状态建桥。下次有真实需求时先选一条新消息核 Wire→校验→注册→业务写集，或沿 Meduzi 单 ID 退役→清层→重放找真实多写。无独立收益就停。保留原整文件票及历史失败，以下为此前检查点。

## 原审计结论与剩余顺序（接 PR #3212，`main@e315c03a9`）

**没有整体达到原审计要求。** `某次codex会话的审计结果.txt` 第七节看的是业务变更是否局部；`最新main调用关系报告.md` 只用于选点。Goop 安装单纵切已有 #3211 的独立证据，不能外推为新增消息、共享经济、大厅布局、Boss 表现也已经局部化。以下按实际收益滚动，先确认生产调用和旧负控，再建窄票，不重开 A+B 或 C1。

1. **新增消息**：本批先解除下行分发与敌人障碍物、道具反馈的寄存关系。后续用一条真实消息核 Wire→校验→注册→业务的改动面；其他消息族仍有历史宿主，不为每个消息增加接口方法。
2. **大厅布局**：核过 `LobbyBoardPresentation`、`LobbyChromePresentation`、`SetNetworkMenuView` 的 14 方法环。导航和 `EnsureRuleCard` 是注册点击委托，并非布局时同步执行；`OpenRuleDialog` 在压入模态后、焦点前布局，简单删除会改变时序。本轮不拆，后续以布局改动不触及传输、生命周期、幽灵装备为判据，保留建房流程和真实布局补丁。
3. **World 与共享经济**：广播有枪魂缓冲，普通单播有 BlankAck 绑定和合包，带结果单播按真实投递推进游标，不能整批替换为同一个转发接口。`PacketValidationDispatcher`→`WorldPacketShapePolicy`→`WorldEnvelopeReceiver`→内包范围校验是分层读取，不能为消环放开嵌套。`SharedKeyLedger` 已持有领取、预留、消费及恢复；`SharedKeys` 接入读取连接身份/楼层，不直写连接字段。保留这一范式，不另造通用事务。#3216 是独立小业务，不是共享资源交易。
4. **Boss 与复核**：抽查 Meduzi 弹体，已有专用 `MeduziProjectileVisualsState`，但 `meduziProjectileLatest` 仍单挂插件，Tick 经 Beholster 宿主端口，清理同时有弹体与整组表现入口。下次实际改动先核单 ID 退役、清层及重放消费，不为移一个字典增加端口。报告中 145 条插件自补丁只能作线索；DLL 中 `ApplyEnvironmentTrapRequest` 的 65 处绑定需逐项核优先级、短路、状态配对和 ABI，不据数量取消。

**本批止损**：上述是现有路径抽查，不是实际新增共享资源或 Boss 效果的验收。无新增需求时暂停进一步拆分。下次从一条真实消费链的修改前后写集和负控入手；只有能删重复规则、跨域寄存或改变状态所有权才切。不要重跑全仓审计、重拆正常回调或把未准入当作已验证。

### 本批 #3213–3215：入站与写权限

- **#3213** `ProtocolIngressRoutes` 只调结构体约束的能力端口，负责顺序、合包校验、借用和分派；`EtgMultiplayerIngressAdapter` 保存真实插件入口和八族原生处理，删除原逐消息子端口。不改实例、两处 World 调用、ACK 前缀前捕获或 `finally` 恢复。不是消灭游戏回调，也没有取消合包重入。
- **#3214** 下行直接消费现有 Wire，移除 `ActiveEffectFeedback` 的 Actor/Economy 常量桥；主动道具应答使用 `ActiveItemWire`，卖坑整包与切片共用 `PacketEconomy.IsSellControl`。**#3215** 收回 `NetworkUiHost` 27 个与 `AuthoredAudioTransportPort` 1 个无使用 setter。保留会话初始化端口同名真写入和两项子动画/姿态诊断多写。
- **调用图复算**：用报告 `callgraph-latest/task_a` 原分析器比较基线和候选产品树，976→977 个源码文件，编译错误均 0。静态反向位置 2864→2659（直达 395 不变），入向类型 108→106，互调 100→98。方法成环 61→51，但原 10 方法环跨接口后不再可见，适配移入嵌套类型也改变计数，不能解读为删掉 205 次实际调用。最大方法环仍 14，最大文件环仍 433，World 入向 177→178、互调仍 86。多写字段 30→2；无静态赋值 setter 94→66，余项不能直接删。
- **专项**：W22-01 与冻结旧版 5×256 路由、两边各 27 场景一致，核 185 个回调签名、两处 World 调用及两处 Harmony 选择器；退役字段布局、宿主 using 和失活桥存在性断言，不计作通过。B04/B06 独立旧规则对照 48293/3003 项；Stage6.9–12 热合包 10 万批、20 万次投递 0 B，M7 六负控、热路 0 B。Dot 仅静核所附入口/合包及卖坑/应答片段，不代替八族运行对照。
- **证据目录** `C:\workbase\etg-v2-ingress-results`。BuildOnly、Harmony 通过（30 项既有 AUDITED）。2096 原入口首轮报区间分配断言失败，未放宽门限，预编译夹具三次及最终重建后原入口均 669/669，首轮原因未定。wire255/compat410 不变。未实机、部署或用 WINDOW。
- **入站候选**：首轮 Core 10/11，Affected 704 PASS / 4 FAIL / 52 BLOCKED。修复 opcode 仅追同文件、卖坑编码夹具缺 Wire、离开清理缺计数投影、W22-01 旧宿主假设后，36 路径 Core 11/11，Affected 708 PASS / 0 FAIL / 52 BLOCKED（未准入，退出 1），与 #3212 全部 760 项状态一致。未准入 R22B、R2 主动道具压力夹具只改投影，未执行。门禁静审提醒只计数也可能被当成处理，补 `+= 1` 负控；矩阵静审确认行为对照保留，建议恢复字段布局比较，按长期测试规则不恢复该迁移约束。

### #3216：Marine 掉盔纵切与集成门禁

- 插件原始收发序号移入业务 `ArmorDropSequenceGateCore`；原生本地事件与主机转播共用原有发号流，回绕跳过 0。`Peer` 每连接持有独立接收游标，与客机下行共用有符号差判定。错席先拒，主机先广播再回放，下行先登记再排除本席。`ResetVitalsSession` 只清下行已见标志，保留旧值和发送序号。未改原生 IL 入口、Wire 或经济收益。
- W10 改为编译生产触发体、编码/读取、两向处理与重置片段。退役原始字段计数和嵌套布局比对，保留私有存储、连接/实例隔离、半区/回绕与异常负控。Dot 业务静审 GO；测试初审指出未直接核历史值及上行抛错后重发，补齐后 30 项通过。W804 真实 Vitals 重置顺序和删除重置负控通过。替身不代表游戏触发，#628 旧结论不变。
- 最终产品树同口径复算，前述调用图指标未变。BuildOnly 及 Harmony DLL 通过，2608 对、30 项既有 AUDITED，`OnLostArmor` 仍指向 `PlayerArmorDropTranspiler`。40 路径 Core 11/11、Affected 707 PASS / 1 FAIL / 52 BLOCKED。唯一失败是 Stage6.7/8/15 编译真实 `Peer` 时缺业务游标，补入真实类型后 1526 项通过。误清历史和异常后重开上行的内存变体都被 W10 捕获。Dot 复核这两处、opcode 计数、心跳和 W804 投影均在所附范围 GO。

### #3217：2096 编译顺序

- 最终 DLL 原入口三次区间分配断言失败，包括全域后单跑。额外诊断一次读到 6432 B，逐次采样未复现；预编译夹具三个独立进程均 669/669。对同一产品另做四组新进程对照，先加载依赖和插件再编译夹具四次失败，反序四次通过。只证顺序相关，不推断运行时内部原因。
- 正式入口只前移纯 BCL 夹具的 `Add-Type`；产品路径、依赖、C# 体、两万次预热、十万次测量、零分配断言、复制负控均不变，无重试。改后新进程三次各 669/669，两条热路均 0 B、两组复制均非零（`final-2096-1..3.log`）。Dot 限定静审 GO，不代替运行。
- **最终集成**：`v2-ingress-complete-{core,affected}.json`，Core 11/11，Affected 实际 42 路径与选测输入一致，708 PASS / 0 FAIL / 52 BLOCKED（全为未准入，退出 1），无超时、漏项或提前跳过。与 #3212 的 760 个 ID 和状态逐项相同。未实机、部署或用 WINDOW。

## 第二阶段收口：基线 `main@1b0a2b93a`（#3208）

- **C2 不建票**：`TryGetClientWorldSender` 已统管主机普通包/合包的来源、席位和绑定；客机 host 链、姿态中继、业务附加条件语义不同。ACK 前缀前捕获及嵌套恢复、Boss 临时槽归还各有一个所有者，不能把不同租约合并成通用池。保留 C1 与真实 Harmony 目标。
- **D #3209**：`Awake` 原绑定的 `SessionCleanupRoute` 替换五个直接片段：断连仅在保留幽灵等待后清客机表现，随后 `SessionAuthorityCore` 退席；Sockets 验主、换绑及丢旧包后择一重置；主客两处换层先清敌再取消传送，之后发布描述符；销毁在菜单与平滑清理之间按 ghosts→enemies→shadows→coalescer 执行。原生卸载、断连故障隔离、重绑 journal 与会话重置仍各归原主。同句柄重连不换绑，保留刷盘后直接进入局内恢复，避免再选一次分支。
- **E #3210**：难度提交本身不回调布局。预设、勾选从当前权威值计算，草稿和直接切换共用 `WithLobbyPreset`，只在提交点归一化；主机门、无变化时仅按需保存、变更后重置投票→发快照→按需发布 Steam→按需持久化不变。面板按刷新读取只读值；实际反向边是 `EnsureMidRunJoinButton` 点击→`MidRunJoinFlow.ToggleAllowMidRunJoin`→布局，已删尾端回调和端口；选择/创建/大厅继续由 `TickNativeNetworkMenu` 正常刷新。未重算或宣称消除所有历史 19 方法环。保留 `LayoutRuleCard(float,float,float)` 和挑战后缀。
- **F #3211**：组装转安装时建立单快照 `GoopBaselineInstallation`；旧 seen/written 同增，统一为实际写入数；短写、缺管理器、同 ID、覆盖、过期和移除上限仍参与判定。旧 `void` 首报不能辨发送结果，改用已有结果路径。`WouldBlock` 留在 Report，不重装、不消耗缓冲；其他非接受结果放弃并走既有补请求；仅 `Sent/BufferConsumed` 后登记 `GoopBaselineReceiptCore`、发布 cut、写入 verified。沿用重复 End、修复水位、换层屏障及 bounded history；只证本地接受，不代表 SDK 对端收到。未改主机采集、发送窗口或 wire。
- **独立静审与专项**：`C:\workbase\etg-v2-def-results`。D/E 初审指出同句柄重判风险和拒绝态缺证；收窄同句柄并补拒绝时规则、投票不变的负控。Dot D/E 复审、F 产品静审在所附范围 GO，不替代运行。D 测试初审指出 Mod 额外调用和重绑丢旧包后插入写入的缺口；按允许入口和相邻顺序修复，复审 GO，P3B-03/07/15 通过。大厅 200/200，W22-04 真实 DLL 通过。F 测试复核指出 `BufferConsumed` 后重发缺证；R8A 补两次背压→接受→到期匹配 End 重发，核包字段、报告数、安装次数与水位，228/228；R12C 136/136。W4-10 覆盖拒绝、补请求和重发不重复发布。暖路 R8A、R12C 和 R36C 实测 0 B。
- **失败与退役**：阶段投影曾缺路由/误用嵌套类型名，修复后复跑。首轮 Affected 702 PASS / 6 FAIL / 52 BLOCKED。Stage1.5 直调预期、Stage5.5/6 和跨会话金币清理投影、M7 旧回执签名、R12C 共用夹具文本提取均已适配；I6 仅退役迁移计数及重复回执布局，保留预热、隔离、清理及独立回执负控。六项专项复跑通过，退役本身不计通过。#255 变换计时器未准入，缺独立树外部输入，不当已验。
- **集成门禁**：BuildOnly 未部署，Harmony 通过（30 项既有 AUDITED，`HandleWorldPacket` 两前缀与 `LayoutRuleCard` 后缀仍指向真实入口）。2096 首跑通过，重建后原入口两次报区间分配断言失败，保留 `2096-final.log`、`2096-final-r2.log`，原因未定。未改用例或门限；预编译夹具三次独立进程和全域结束后原入口单跑 `2096-quiet.log` 均 669/669，两条区间热路均 0 B，复制负控非零。Core 11/11；Affected 覆盖全部 48 路径，708 PASS / 0 FAIL / 52 BLOCKED（均未准入，退出 1），无超时、缺项或跳过，与 C1 全部 760 个 ID 和状态一致。仅离线，未用 WINDOW。
- 12 个产品路径净减 43 行，改动投影已多于产品路径。真正收益是去重所有权、删除业务→布局反调、修复未接受即推进；进一步搬运现有调度只会增加投影和宿主成本，至此停止，不开启 ArmorDrop 或机械 Wave4。旧整文件票、历史失败和缺证保持原状；不代表整个 V2 或实机完成。

## 第二阶段原规划与边界

1. **C1 世界封套收发**（`main@b4835751d`）：同一内包的两种发送缓冲共用作用域；Networking 统一 `0x0F` 纯校验与接收准备，消除 PacketWorld → EnvironmentRequests → World → 玩法校验桥。实测基线 256 个值中，已注册、非控制且非单姿态恰为 231 个 World 载荷；基于注册与作用域判定，新增消息无需再改 World 长名单。**C2** 仅在有重复策略时继续收敛来源准入或租约；不改写业务路由表。
2. **D 会话**：先核实断连/重绑的实际清理点与 `SessionCleanupRoute`，再处理换层/销毁。复用 `SessionAuthorityCore`，每个清理动作仅一个生产所有者，保留各路径顺序、保留态与身份退休，不做通用 Reset。
3. **E 大厅**：从 `LobbyBoardPresentation` 难度提交链切入，按现行调用复核原 19 方法环；动作交 Session，正常刷新读展示态，布局改动不牵动传输、业务不回调重建控件。
4. **F 单纵切**：优先 Goop 组装→安装→报告，与采集/发送窗口隔离，沿用现有回执和水位规则；收齐不等于安装，成功报告后才推进。若边界成本过高，改选 ArmorDrop 单闭环，不并铺。

**C1 写集与护栏**：`Networking` 的协议作用域、封套读取与 PacketWorld；`World` 的封装/准备及 EnvironmentRequests 旧桥，按实际消费者处理验证入口；仅联动实验室投影、2096 和三份当前文档。发送保持无会话拒发、单播/广播/结果语义及归还；准入保持 epoch→wire→楼层（含 0x20）、来源/席位、姿态与 origin 顺序；接收区别 Whole/Slice/Shape、packed、合包、0x39 独占和 0x3A 借用。上下行不绕过真实入口，尤其 `HandleWorldPacket(byte[], PeerHandle)` 两个 Harmony 前缀前捕获 ACK，嵌套/抛错 `finally` 恢复上下文和缓冲。wire255/compat410 不变。

**止损**：比较同类改动涉及的无关宿主、重复规则、测试投影与 ABI 成本；净收益不足就停，连续两批仅转发必停。保留旧失败和未准入，不以文件数、静审或合并代替验收。

### C1 #3207：World 0x0F（基线 #3206）

- `WireProtocol.WorldEnvelopeScope` 集中同步/保留包与调用者缓冲的作用域。`WorldEnvelopeReceiver` 复用 `EnvelopeCodec` 的作用域核验与传输注册表，区分拒绝、直接完整、需独占内包；仅准备阶段为后者复制并校验 Whole。单姿态可封装但不归裸 World；0x00 在复制前拒绝。既有 `AdmitWorldEnvelope`、上下行调度、合包回投和 ACK 租约不动。
- `PacketWorld` 宿主方法调用 2→1（Goop 限流诊断）；删除环境请求及主动道具宿主上的死桥。产品 6 路径 +57/−282，未新增接口。五份 Stage3 不再按语法折叠白名单，共用真实接收器；B03 旧对照仍独立。投影改动面仍大，不为搬出已有正确入口继续扩切。
- `C:\workbase\etg-v2-pc-envelope`：基线/候选 DLL 的 256 个操作码在裸包、内包归属和发送作用域上无差异。BuildOnly、Harmony（30 项既有例外，`LifeOrbHitAckPrefix`、`PunchoutHitAckPrefix` 均指向原入口）、Core 11/11 通过。独立产品静审 GO；测试初审指出作用域期望同源及未覆盖无归属码，改为固定 33 个 run 值并补短包、0x00 负控，复审 GO。
- 2096 增补后一次同进程编译报区间分配断言失败，保留 `2096-r2.log`；预编译后 3 个干净进程及原入口复跑均 669 项通过，实测热路 0 B，未放宽门限。W17 旧调用名比对失败已适配复跑；#539 旧名单解析与缺 ACK Wire 的编译失败已补真实投影，`-NormalSourceCompileOnly` 通过且独立静审 GO，缺外部输入的完整运行仍阻塞。上述两个 support 专项独立于离线清单。
- `pc-affected.json`：37 路径扩大到全域，**708 PASS / 0 FAIL / 52 BLOCKED**（exit 1，超时、缺项、提前跳过均 0）；与 `pb-batch8-affected.json` 逐 ID 状态无差异，52 项均未准入、未执行，含改动的 R29C/R34B/R36B。后补第 38 路径 #539 属独立编译专项，不改变选集。ACK 前缀抛错、三层嵌套、借用恢复及 W22 上下行对照通过。仅离线，未实机、部署或用 WINDOW。

## Phase B 已收口（非整个 V2 完成）

此前两份 `CONDITIONAL_GO` 仅作 Wave1–3+D10 的阶段评估，不替代原始 V2 单向依赖和业务局部化目标。以下协议改动均仅离线，未实机、部署或用 WINDOW；wire255、compat410 不变。

### `PacketCombat` S4：`FreezeHitWire` 与 Phase B 收口（基线 `main@d502ee0f3`，#3203）

- **#3203**：新增纯 BCL/C# 5 `src/Networking/FreezeHitWire.cs`（`32+20n, n>=1, <=WireProtocol.MaxInnerPayload, kind 0..7/9`，保留各 kind 保留位与 `IsNaN/IsInfinity`），`FreezeHits.FreezeHitPacketValid` 薄委托、`DirectGunStatus=9` 反向别名；`PacketCombat:220,222` 改调 `FreezeHitWire`（直接宿主调用 **`2→0`**，保留 `Wolf kind 8`、`Explosion kind 1`、`0x39` Shape/prepare、`0x3A` 借用、8 个 hit flag 与 `Port.MaxDamageCategory=(int)DamageCategory.Unstoppable`）；删除 `ActiveEffectFeedback` 失活 `FreezeHit` 方法桥。同步 `PacketDomainProjection.ps1`、`R36A`、`WF6`、`B03`（5,403 例独立对照）、`W15-06`（独立冻结 `bab24654`）。独立 Framework64 C# 5 编译仅引用 `mscorlib`/`System` `exit 0`。
- **独立静审与门禁（`C:\workbase\etg-v2-phaseb-batch8`）**：`pb_combat4_review` 结论 `GO`。`BuildOnly`/`Harmony`/`2096`/`Core 11/11` 全 0；`Affected`（9 条变更路径）**708 PASS / 0 FAIL / 0 TIMEOUT / 0 MISSING / 52 BLOCKED / 0 NOT_RUN_FAILFAST**，较 `pb-batch6-affected.json` 逐 ID **0 差异**。
- **Phase B 收口边界（保留合理宿主边界，不再为常量清零硬拆）**：`PacketValidation`/`PacketActors`/`PacketEconomy` 全 `0/0/0/0`（无插件编译已过）；`PacketCombat` 调用 `0`（余 `Unstoppable` 等 44 处常量读取）；`PacketSession` 余 `1` 调用（`0x0E Checkpoint` 政策传输）；`PacketWorld` 余 `2` 调用（`0x0F WorldEnvelope` 跨域递归、`0x48 Goop` 限流诊断日志）；`PacketPlayer` 余 `3` 调用（`0x82 Name` 在线门、`0xE7/E8 Kill` 与 `0xE9/EA Boss` 动态白名单）。

### `PacketEconomy` S3 零插件收口与 28 文件纯 BCL 编译（基线 `main@bbcaac7cc`，#3199）

- **#3199**：原样迁出 `src/Networking/PacketEntry.cs`（从 `EtgMultiplayerPacketValidation.cs:6` 移除原声明）；在 `WireProtocol` 新增唯一 `internal const int MaxPeers = 3`（`Mod.cs:282` 反向别名，未改 `wire255`/`compat410`）；新增 6 份纯 BCL/C# 5 Wire（`ActiveItemWire`、`CloverWire`、`SellWire`、`EnvironmentWire`、`MagnificenceWire`、`SpiceWire`），6 个宿主保留同名/类型/可见性反向别名，未碰 `ActiveEffectFeedback`/`ModProtocolIngress`/`ActiveEffectProtocol`/`SellDelivery`/`ItemSustainedTxns`。`EtgMultiplayerPacketEconomy.cs` 达成 **`EtgMultiplayerPlugin`/`Port`/宿主调用/宿主常量 = `0/0/0/0`**。
- **独立 28 文件无插件实编（`pb_econ3_recheck_28dll`）**：Framework64 `csc /noconfig /nostdlib+ /langversion:5` 编译 28 份完整生产 `.cs` `exit 0`（`PacketEconomy.S3.dll`, 102,912 B）；`Mono.Cecil` PE 核验 `AssemblyRef=3`（仅 `mscorlib`/`System`/`System.Core`）、`TypeDef=114`、`TypeRef=64`、`EtgMultiplayer.PacketEconomy=1 TypeDef`，`EtgMultiplayerPlugin`/`EconomyPacketAccess`/`Port`/`UnityEngine` 全 **`0 TypeDef / 0 TypeRef`**。
- **独立静审与门禁（`C:\workbase\etg-v2-phaseb-batch7`）**：`pb_econ3_review` 产品静态通过、`pb_b7_union_review`（6 处集成并集）`GO`。`BuildOnly`/`Harmony`/`2096`/`Core 11/11` 全 0；`Affected`（760 项）为 `707 PASS / 1 FAIL / 52 BLOCKED`，唯一失败为 `offline/World/test_sync_2403_chest_fuse_time.ps1` 缺 `EnvironmentWire`（`CS0103`），补入真实 `EnvironmentWire.cs` 后与 `R40B`/`M6`/`R26A` 复跑均 `exit 0`；未登记的 `Q8`/`R22B`/`R26B` 在 `8a63be1b2` 基线已同错。

### `PacketCombat` S3：`PlayerShotShapeWire` 与原位直引 `CompatBeamMeshWire`（基线 `main@61aa006fb`，#3200）

- **#3200**：新增纯 BCL/C# 5 `src/Networking/PlayerShotShapeWire.cs`（`0x77/0x78` 普通包谓词与头/记录常量，由宿主显式传 `Port.MaxPeers`，高位 packed `0x77` 仍仅外封套放行），`PlayerShotLease` 与 `PacketCombat` 共用（`BigShotgun:509` 与 `PlayerShots` 业务不动）；在既有 `CompatBeamMeshWire`（`EtgMultiplayerCompatBeamRelay.cs:89-101`）原位新增纯通用形状谓词，`PlayerMeshes` 与 `PacketCombat` 共用（未搬整文件、未改 `:142+`、不套严光束解码）；删除 `ActiveEffectFeedback` 失活的 `PlayerShots`/`PlayerMesh` 两个方法桥（`PacketCombat` 直接调用 `4→2`，仅余 `FreezeHit×2`；因显式传 `Port.MaxPeers`，非调用 `Port` 读取口径 `43→44`）。
- 同步 13 处当前侧投影（含 `B03` 新增无插件 C# 5 对照、`W15-06`、`R33B`、`W1-G5`/`W2-G2`、`R37/39/40B`、`W20-12`、`2365`/`W3-G5`、`W19-03`、`M6`），未新增未准入 `.ps1`。
- **独立静审与门禁（`C:\workbase\etg-v2-phaseb-batch6`）**：`pb_combat3_review` 结论 `GO`。`BuildOnly`/`Harmony`/`2096`/`Core 11/11` 全 0；`Affected`（19 条变更路径）**708 PASS / 0 FAIL / 0 TIMEOUT / 0 MISSING / 52 BLOCKED / 0 NOT_RUN_FAILFAST**，较 `pb-batch5-affected.json` 逐 ID **0 差异**。

### `PacketSession` S2：`FoyerShortcutShapeWire` 与 `IdentityAnnouncementWire`（基线 `main@98a8d1040`，#3197）

- **#3197**：新增纯 BCL/C# 5 `src/Networking/FoyerShortcutShapeWire.cs`（C5 request=24/dir 1..2、state=max(24,12+targetLen)、targetLen≤64）与 `src/Networking/IdentityAnnouncementWire.cs`（56B 单一所有者，复用 Magic/Revision/`EnvelopeCodec.ReadGuid`，显式传 `maxPeers`/`maxCharacter` 3/254）。`FoyerShortcutWire`、`IdentityAnnouncements`（`Size` 改反向别名）、`SessionAuthorityAccess`（保留文件头 `using` 与 `ParticipantIdentityFlow` 原方法体）及 `PacketSession` 共用；删除 `GhostEquipment` 失活 `Identity` 包装（调用 `3→1`，仅余 `Checkpoint`）。
- 同步 11 处当前侧投影：`test_t3_p3_w14_03.ps1`（0x06 Before 独立加载 `af12e686` 冻结 reader）、`test_protocol_revision_sync.ps1`（严格绑定转发目标及 `IdentityAnnouncementWire.cs:14`）、`test_t3_p2_w12_08.ps1`（锁定 4 形参顺序 + 5 原哈希）、`test_r28_a_reconnect.ps1`（全路径直传，保留防链接检查；`Missing Identity.ProtocolRevision` 为 `d0cca20e` 既有故障）、`R26A` 等。两个新叶片独立 Framework64 C# 5 编译仅引用 `mscorlib`/`System`。
- **独立静审与门禁（`C:\workbase\etg-v2-phaseb-batch5`）**：`pb_sess2_re_review` 结论 `GO`（4/4 审查阻断全闭）。`BuildOnly`/`Harmony`/`2096`/`Core 11/11` 全 0；`Affected`（18 条变更路径）**708 PASS / 0 FAIL / 0 TIMEOUT / 0 MISSING / 52 BLOCKED / 0 NOT_RUN_FAILFAST**，较 `pb-batch3-affected.json` 逐 ID **0 差异**。

### `PacketWorld` S2 与 `PacketPlayer` S2（基线 `main@8a63be1b2`，#3195/#3196）

- **#3195（`PacketWorld` S2）**：`EtgMultiplayerBigShotgunWire.cs` 新增纯 BCL/C# 5 `ValidRequestSlice`（`0x7D/kind18`，与 `0x6E/88B` 演出帧严格分离），`BigShotgun` 原入口共用，删除 `EnvironmentRequests` 失活 `ValidBigShotgunRequestSlice` 包装（调用 `3→2`）；`PacketWorld` 7 处 Goop opcode 直引 `GoopWire` 既有常量（宿主常量 `48→41`，保留 `ModProtocolIngress` 活别名）。`test_packet_world.ps1` 内嵌 52 例字节对照（65,536×`0 B`）。
- **#3196（`PacketPlayer` S2）**：`EtgMultiplayerPlayerPacketRules.cs` 新增纯 BCL/C# 5 `Viewport`（`0x7B/44B`）与 `HuntProgress`（`0xE5/E6`）谓词，`EnemyViews`、`HuntProgress` 原入口共用；删除 `ActiveEffectFeedback` 两个失活方法桥（调用 `5→3`），保留 `Name` 在线门、`Kill`/`Boss` 动态白名单与 `:833` 注释。`test_packet_player.ps1` 内嵌 8,248 项无插件 C# 5 对照（30,000 对 `0 B`），同步 `test_track_i9_state.ps1`。
- **独立静审与门禁（`C:\workbase\etg-v2-phaseb-batch4`）**：`pb_world2_review`（`#3195`）与 `pb_play2_review`（`#3196`）均 `GO`。`BuildOnly`/`Harmony`/`2096`/`Core 11/11` 全 0；`Affected`（17 变更路径，684 项未触及 `Diagnostics`）为 `630 PASS / 2 FAIL / 52 BLOCKED`，两处失败均属同进程 `Add-Type` 分配抖动（`#3171`/`#3181` 同类：`test_packet_player.ps1` `5752 B`、`test_track_v8_w1_mimicbeam_wire.ps1` `16711680 -> 16713160 B`），同工作树独立复跑均 `exit 0`（`0 B` / `16711680==16711680 B`）。

### `CoinWire`/`PickupWire` 与 `RocketPacketWire`（基线 `main@d0cca20e7`，#3192/#3193）

- **#3192（`PacketEconomy` S2）**：新增纯 BCL/C# 5 `src/Networking/CoinWire.cs`（9 opcode + 9 bodySize，不含 `0x4B`）与 `src/Networking/PickupWire.cs`（10 opcode + 4 布局常量），`PacketEconomy` 复用两者与 `WireProtocol.BasePacketSize`（宿主常量读取 `61→22`）；五个宿主保留同名/类型/可见性反向别名；未碰 `ActiveEffectFeedback`/`ModProtocolIngress`/`Protocol`。独立 C# 5 编译仅引用 `mscorlib`。同步 17 个当前侧投影（含扫 696 manifest 补出的 7 项），41/41 实跑通过。
- **#3193（`PacketCombat` S2）**：新增纯 BCL/C# 5 `src/Networking/RocketPacketWire.cs`（`0x71/0x72` 判形与 4 常量），`PacketCombat`（调用 `5→4`、常量 `46→43`）与 `RocketSync` 共用，保留 `0x73`（24B 不验 rev）/解码/缓存/ACK，删除 `ActiveEffectFeedback` 失活 `Rocket` 桥。同步 `B03`（含 `RocketPacketWireTests.cs` 1,000 例/65,536×`0 B`）、`R11B`、`W15-06`、`B08`、`B07`、`K2`（`RocketSync` 无条件校验双侧接线 + 内存回退负控）。
- **独立静审与门禁（`C:\workbase\etg-v2-phaseb-batch3`）**：`pb_econ2_re_review`（`#3192`）与 `pb_combat2_k2_tighten`（`#3193`）均 `GO`。`BuildOnly`/`Harmony`/`2096`/`Core 11/11` 全 0；`Affected`（35 条变更路径）**708 PASS / 0 FAIL / 0 TIMEOUT / 0 MISSING / 52 BLOCKED / 0 NOT_RUN_FAILFAST**，较 `pb-batch2-r2-affected.json` 逐 ID **0 差异**；K2 收紧后复跑 `exit 0`（66 checks）。

### `PacketSession` / `PacketWorld` / `PacketPlayer` 首片（基线 `main@5fa30e95b`，#3188/#3189/#3190）

- **#3188（`PacketSession` S1）**：4 处 `PacketSize` 改引 `WireProtocol.BasePacketSize`，2 处 `ReadParticipantId` 改引 `EnvelopeCodec.ReadGuid`（保持长度短路与非授权语义），删除 `EtgMultiplayerGhostEquipment` 失活的 `ReadParticipantId` 包装（调用 `5→3`，宿主常量 `34→30`）。同步 `test_reconnect_wait.ps1` 的 `B09` 真实 `BasePacketSize` 与 `ReadGuid` 投影（兼修 `test_steam_packet_membership.ps1`）。
- **#3189（`PacketWorld` S1）**：`FloorDescriptor` 复用 `CompatCustomFloorWire.IsCompletePacket`；新增纯 BCL/C# 5 `NpcPersonalVariantWire.cs` 分离识别与有效性（`40B/kind16` 认领但无效不落入普通分支），`NpcPersonalRewards` 两个 `byte[]` 入口共用；删除 `EnvironmentRequests` 3 个失活方法桥与 `Floors` 死包装（调用 `6→3`）。新增 `test_npc_personal_variant_wire.ps1`（14,419 项对照、131,072 次 `0 B`）并准入 `offline_manifest.json`（`696→697`）。注：后续可收敛 `NpcPersonalVariantWire` 内 4 个 `private const` 与宿主同源。
- **#3190（`PacketPlayer` S1）**：3 处 `PacketSize` 改引 `WireProtocol.BasePacketSize`，`PoseBatch` Whole/Slice 直调 `PlayerPoseBatchWire.Valid`（Slice/Shape 保持 `MaxInnerPayload` 短路与 `BorrowCopy` 借拷语义，调用 `7→5`，常量 `33→31`）；同步 `test_t3_p3_w14_01.ps1`（生产 96B 尺寸、110/212/314/416B 样本、407 checks + 2 负控）与 `test_r23_a_session.ps1`（排除遮蔽真实 `PacketInput.BorrowCopy` 的嵌套子集）。
- **独立静审与门禁（`C:\workbase\etg-v2-phaseb-batch2` / `batch2-r2`）**：`pb_s1_sw_review`（`#3188`/`#3189`）与 `pb_play1_review`（`#3190`）均为 `GO`。`BuildOnly` exit 0、`Harmony` exit 0、`packet_range_2096` exit 0、`Core` 11/11 exit 0；`Affected`（15 条变更路径）**708 PASS / 0 FAIL / 0 TIMEOUT / 0 MISSING / 52 BLOCKED / 0 NOT_RUN_FAILFAST**，较 `pb-batch1-affected.json` 唯一变化为新增 `test_npc_personal_variant_wire.ps1` `None -> PASS`。

### `0x3A EnemyHitBatchAckWire` 与 `PacketEconomy` 三处常量直引（基线 `main@1b9800995`，#3186/#3187）

- **#3186**：新增 `src/Networking/EtgMultiplayerEnemyHitBatchAckWire.cs`（纯 BCL / C# 5 / 真实 `WireProtocol`，无静态可变状态/Unity/插件）；`PacketCombat:60` 与 `Combat:1463` 共用同一谓词，保留 `Combat:1456`/`1461` 入口、`MaxHitAckRecords` 容量别名、`0x39` 纯拒/prepare 独占/借用与 `DamageCategory.Unstoppable` 映射；仅删 `ActiveEffectFeedback` 失活的 `HitBatchAck` 函数桥（`PacketCombat` 直接调用 `6→5`，方法种类 `5→4`）。同步 `test_packet_combat.ps1`（含 `-EnemyHitBatchAckWireOnly` 独立 C# 5 编译与 116 项/65,536 次 `0 B`）、`W15-06`、`P3B04`（改为真协议常量与 `internal struct HitTicket`）等投影。
  - 注：`test_r29_b_playerexplosiondam.ps1` 在未改动 `1b9800995` 基线已复现既有故障 `Missing or ambiguous member: private Guid EnsureLocalIncarnation(`（退出 1）；`test_r36_a_combat.ps1` 当前侧 69 项 `0 B` 通过，冻结旧侧保持不动。
- **#3187**：`EtgMultiplayerPacketEconomy.cs:53,128-129` 原地改用 `CoinBaselineWire.Message`、`NpcTradeWire.Request`、`NpcTradeWire.Reply`（宿主常量读取 `64→61`，保留 `ActiveEffectFeedback` 与 `ModProtocolIngress` 既有消费）。
- **独立静审与门禁（`C:\workbase\etg-v2-phaseb-batch1`）**：未参与编写的 Dot 静审（`pb_batch1_review`）结论 `GO`。`BuildOnly` exit 0、`Harmony` exit 0、`packet_range_2096` exit 0（`132/0`）、`ACK-only` exit 0、`test_packet_economy.ps1` exit 0、`Core` 11/11 exit 0；`Affected`（16 条变更路径，`MaxParallel 4`、`TimeoutSeconds 180`）**707 PASS / 0 FAIL / 0 TIMEOUT / 0 MISSING / 52 BLOCKED / 0 NOT_RUN_FAILFAST**，与 `phaseb-actors-final-affected.json` 逐 ID **0 差异**。

### `Jammed`/`LotJ` 规则外迁与 `PacketActors` 零插件引用（基线 `main@0d5e164c8`，#3182/#3183）

- **前置 #3181（PR #3184 → `0d5e164c8`）**：`test_wave4_w4_wire_alloc.ps1` 改为 Framework `csc` 预编译临时 DLL + 干净子 `pwsh` 加载并补齐 `~v` 第二缓冲/重写断言（显式保留主退出码与异常、逐项非递归清理）。连续 24/24 全过（96/96 `0 B`），注入 `new byte[64]` 正控精准捕获 `8800000 B`；`Affected`（`Diagnostics + Core`）87/0/0。原 `final\affected.log` 与 `final-r2` 失败证据原样保留。
- **#3182（`7a7b4174f`、`b989bdd6c`）**：`JammedRules` 与 `LordOfTheJammedRules` 迁至 `src/Networking/`（零 Unity/Harmony/Gameplay 依赖），宿主顶部 `using` 与 Harmony 签名原样保留；同步 `test_wave1_w2_wire_alloc.ps1`、`test_wave2_w1_wire_alloc.ps1`；无插件 C# 5 编译通过。
- **#3183（`c3c15ee6c`、`5710d94cc`、`a95ebc1cf`、`5567bf134`、`2b2f3b4d6`、`0cc45b6d4`、`406674680`）**：
  - `0x1B` `EnemyShardFxWire` 与 `0x8B` `EnemyStatusWire` 迁入 `Networking/`（保留 `ModProtocolIngress` 别名与 `EnemyStatus` 发送预算/接收上限 60 分离），`R36C -Before` 固定到 `f7635034c`。
  - 新增唯一 `WireProtocol.BasePacketSize = 24`（同步 `Mod:198` 及 22 份投影，含 `w14_03`）；`ActorPacketWire` 承载 `0x11/13/14/70/75/76`、`104/128` 与 `DeathFlags*`，`EnemySnapWire.Message=0x10`（未动 `OptClipFps`），`Bosses`/`BossAssembly`/`CompanionAdmission` 保留同名别名。
  - 删除 `PacketActors` 的 `using Port = ...` 及 `ActiveEffectFeedback` 6 个失活桥字段（保留 `ModProtocolIngress` 在用的 11 项）；`PacketEconomy` 改用本地 C# 5 `IsFinite` 消除 3 处反向方法调用（保留 `ActiveEffectFeedback:827` 供 `SellDelivery`）。
  - `v8_c3_meduzi_intro.ps1` 仅在冻结基线精确匹配旧 `Bosses` 两行声明后替换为别名预期，未归一化当前源码。
- **验证与门禁（`C:\workbase\etg-v2-phaseb-actors`）**：各笔提交均获独立 Dot 静审 `GO`。`d10e282d7`：`BuildOnly` exit 0、`Harmony` exit 0、**59 份真实源码 + 真实 `PacketEntry` + 6 个装机 Managed DLL 无插件 C# 5 编译 exit 0**（PE TypeDef/TypeRef：`PacketActors 1/0`、`PacketEntry 1/0`、`EtgMultiplayerPlugin 0/0`、`ActorPacketAccess 0/0`、`Port 0/0`）。`406674680` `Affected`（61 变更路径，`MaxParallel 4`、`TimeoutSeconds 180`）：**707 PASS / 0 FAIL / 0 TIMEOUT / 0 MISSING / 52 BLOCKED / 0 NOT_RUN_FAILFAST**（exit 1，变更路径 32 PASS / 5 BLOCKED），与基线 `packet-affected.json` 逐 ID **0 差异**。
- **七模块直接插件依赖变化（`0d5e164c8 → d10e282d7`，不换算完成率）**：`PacketValidation` 保持 0/0/0/0；`PacketActors` 显式插件 `1→0`、`using Port=` `1→0`、方法调用 `2→0`、宿主常量 `17→0`；`PacketEconomy` 方法调用 `3→0`（常量仍 64）。合计：显式插件 `14→13`、`using Port=` `6→5`、方法调用 `29→24`、宿主常量 `242→225`。wire255 / compat410 未变。

**下一步**：并行推进 `PacketCombat` 首片 `0x3A EnemyHitBatchAckWire`（仅 4 产品文件、零 Unity）与 `PacketEconomy` 复用 `CoinBaselineWire.Message` / `NpcTradeWire.Request`/`Reply`（无文件重叠）；随后按 Rocket `0x71/72`、PlayerShots `0x77/78`、Mesh `0x79`、Session 纯格式、World 楼层/NPC 推进。保留 `ActiveEffectFeedback:833` 过期注释小修与 `restored/test_track_p3_state.ps1` 既有 `Bosses: 46/47` 计数差记录。

### 分派与命中批次（基线 `main@61732052f`，PR #3180）

- #3178 `5e7d09ade`：Networking 持有 `PacketEntry`，分派器直接调用 World 校验，移除 `PacketWorld` 和无消费者的转发。Boss、EnemySpawn、RoomState、ProjectileRemove 不再通过玩法端口回调分派器。保留六域顺序、按归属短路、Goop 诊断和仍有消费者的协议值。C# 5 无插件编译分别验证输入与玩家规则等 76 项、真实分派器配六域探针；后者不代表六个生产域已能独立运行。
- `46f2e78d7` 与 `5e7d09ade` 实际 DLL 的 9 操作码、139,140 组归属和有效性无差异。其中 0x39/0x3A 只有拒绝或不归属样本。另测 ACK 104 项过；两版合法 0x39 因 `ReadBatchHit` 访问插件线程缓存触发静态初始化而受阻（CoreCLR Harmony；Framework 补齐托管模块后仍遇 Unity ECall）。不据此推断游戏内故障。
- #3179 `605a2fde5`：`CombatPacketRules` 直接读内包区间并复用单击规则，取消校验时逐条复制及递归分派。保留外层 Exact、纯信封推迟、准备阶段独占、ACK 借用和交付时按序读取记录。实际 DLL 混合六种命中，拒绝 53 组损坏；Whole 与偏移 17 的 Slice 预热后共 20 万次分配 0B。
- `30d6202a2` 仅修正测试：实际游戏 `BlackBullet=4`、`Unstoppable=5`，夹具此前误拒类别 5。新增真实 DLL 门禁核 5 接受、6 拒绝。此前投影漏 `IsFinite`、独立夹具误用旧计数及类别错误的调试结果不作通过。退役 W14 仅迁移叠加及 W22 无关源码全文对照，保留行为、归属与分配负控。
- `5748bdbac` 仅微修两份测试（`w14_03` 拒绝已移除的 `-TicketOnly` 等参数防误读 PASS；`w15_06` 删残留未绑定变量死行），产品源码与 `605a2fde5` 逐字节一致。独立 Dot 静审：`pr3180_packet_review` 未发现产品行为回归；`pr3180_microfix_review` 结论 `GO`。
- 独立验证与证据（`C:\workbase\etg-v2-packet-entry`）：`30d6202a2`（`etg-wt-verify-packet-3179-final`）BuildOnly、Harmony（30 项既有例外）、Core 11/11、程序集包范围 132 项及 Framework 真实 DLL 224 项（104 ACK、120 批次）通过；`5748bdbac`（`etg-wt-verify-packet-3180-final`）BuildOnly、Harmony、Core 11/11 通过。
- `Affected`（42 变更路径，`MaxParallel 4`、`TimeoutSeconds 180`）：
  - `605a2fde5` `batch-affected.json`：**707 PASS / 0 FAIL / 0 TIMEOUT / 0 MISSING / 52 BLOCKED**（exit 1），与基线 `packet-affected.json` 逐 ID 0 差异（变更路径 27 PASS / 2 BLOCKED）。
  - `30d6202a2` `final\affected.log` 原中断日志已保留（676 行无 JSON，第 82–92 行 `test_wave4_w4_wire_alloc.ps1` `ConsumablePickupVfxWire` 报 `9600000 -> 4040 B`）。
  - `5748bdbac` `final-r2\affected-run.log` / `final-r2-affected.json`：**706 PASS / 1 FAIL / 0 TIMEOUT / 0 MISSING / 52 BLOCKED**（exit 1，变更路径 27 PASS / 2 BLOCKED），相对基线唯一差异仍为未改动的 `test_wave4_w4_wire_alloc.ps1`（`9600000 -> 4112 B`）。
- **W4 根因对照（`alloc-diag-20261220\round2`，240 个全新进程固定矩阵）**：四版脚本 Git 对象相同，`ConsumablePickupVfxWire` 与 `WriteRunStatsNetworkRecord` 文本未改。同进程 `Add-Type` + 真实三写：`A1` 4/40 失败（`5816/2176/5272/4920 B`）、`A5`（`DOTNET_TieredCompilation=0`）4/40 失败（`5080/1088/4512/5496 B`），`Before` 偏移 `126/160`；`A2/A6`（空委托/空循环）0/40 但 `Before` 仍偏移 `31/40`、`34/40`。**`A3` 预编译 DLL + 干净子 `pwsh` 与 `A4` 独立控制台 EXE 均 0/40，`Before` 80/80 精确 `9600000 B`（A3 加载 ΔGC 全 0）**。属 `#3171` 同类测量隔离问题，已另立 **#3181** 独立修复（含 `W4:100-101` 第二缓冲断言缺口），不混入本 PR、不放宽阈值。

Roslyn 对基线产品、#3178、#3179 的 954 个源文件编译均无错误。分析性排除插件后，七个校验模块的直接插件类型解析错误 22→14，分派器 3→0。Cecil 对插件及其嵌套端口的直接调用位置 37→31→29（不含常量）；分派器为 0，Actors、Player、Economy、Session、World、Combat 分别为 2、7、3、5、6、6。这些数字不代表完成率。

**下一步**：优先核 `PacketActors` 的 `ShardBurst`、`EnemyStatus` 和 17 个端口常量，区分已有 Wire 规则与真实玩法依赖。以生产域无插件编译和行为对照判定独立，不为减少引用数复制常量。保留玩家名称实例语义、Goop 诊断等业务边界。再按收益处理世界消息、会话生命周期、大厅 UI 和复杂业务，不按 partial 开新波次。

### 输入与玩家规则（基线 `main@3a76ea6b8`，PR #3177）

- #3175 `cf009cb94`：`PacketInput` 统一按需借用与独占复制。Session 的非自有输入、World 的命中批次准备和普通内包交付按原条件取得独占副本。`PlayerPacketRules` 接管 RunStats、Spectre、Vitals 两种格式与 Superhot，长度参数由现有所有者提供，不复制协议常量。快照允许尾字节；报告有符号计数与状态节拍不同。
- #3176 `46f2e78d7`：角色与经济包的 14+6 处取包改为直达 `PacketInput`，移除玩法端口中无消费者的 `Slice/Exact` 及历史 Session 别名。Cecil 对照前一笔，三个 `TryValidate` 只有这 20 处调用目标改变，Session 本来已直达。wire255、compat410 不变。
- 集成树 `C:\workbase\etg-wt-verify-packet-3176`，日志 `C:\workbase\etg-v2-packet-core`。BuildOnly、Harmony（30 项既有例外）、Core 11/11、程序集包范围 123 项通过。C# 5 独立夹具无插件、无分派器运行两个生产单元；玩家 47 操作码 86,464 次历史对照无差异。额外两版实际 DLL 对照 26 操作码、87,048 组，归属与有效性无差异；经济随机组没有合法样本，另用六种合法构造与截短、超长对照两版 108 项通过。独立代理静审服务 503，未取得意见，不把本地静核算独审。
- Roslyn 复算 954 个产品文件，0 错误。对 `3a76ea6b8`，指向插件及其嵌套类型的跨顶层调用位置 2,934→2,913，最大类型调用环 119→118；分析性排除插件后由 5 降至 2，剩余兼容注册与难度目录两对。静态调用图不涵盖全部反射、委托与虚派发，不作完成率。

两次独立 `Affected` 分别传入 32、36 条实际修改路径，均扩大至全部 759 项，均为 **707 PASS / 0 FAIL / 52 BLOCKED**（exit 1），无超时、缺项或提前跳过；与 `01686bb18` 的 Full 逐 ID 状态相同，未另跑 Full。修改的 25 个测试中 23 通过，R13A、R18A 仅适配新入口，仍未准入。开发树首轮 R23A 与五个 Stage3 投影遗漏 `CopyOwned` 的编译失败保留在日志，修正后专项及集成通过。

`C:\workbase\etg-v2-packet-core` 保留日志和验证输出；开发临时目录清理被环境保护拒绝，未绕过。两棵验证树保留原始 JSON、产物与对照输入；没有手动清理 `local/` 或其他会话工作树。

以下为此前 Wave1–3+D10 检查点，门禁不外推到新提交。

## 1. 基线与集成范围

- 此前已合入 `main`：
  - `#3158`（PR #3166，`etg-test-lab/` 唯一正式测试根，旧 `tests/` 移除，4/4 关闭）
  - `#3159`（PR #3168，缓存诊断 3 实例服务 + 生命球字典，关闭）
  - `#3169`（PR #3170，5 条玩家包校验直达 Networking，关闭）
  - Wave 1（PR #3172 -> `09f9cf2ca`）：`#3160`、`#3161`、`#3162` 关闭
  - Wave 2（PR #3173 -> `d8d872e5d`）：`#3163`、`#3164`、`#3167` 关闭；`#3060`/`#3083`/`#3090` 窄化保留 OPEN；`0xC5` `FoyerShortcutWire` 集中；`M7` 瘦身；`Stage5.9-12` 修复；准入 `692 -> 696`
- 本轮收口分支 `integrate/v2-wave3`（代码候选 **`01686bb18`**，基于 `d8d872e5d`，12 笔提交、64 路径、21 个产品 `.cs`）：
  1. `0f6311c2f` D14：大厅保座三条发布路径统一为 `PublishLobbyHoldChange`（保持 +2 修订与顺序）
  2. `dc82c9b73` D17（`#3082` 窄段）：环境终态回执槽与身份判定收归 `EnvironmentState`
  3. `f0fc5a313` D18：中途入席伤害信用写入收归 `ActiveEffectFeedback.PrepareActiveEffectsForNewMidRunSeat`
  4. `2499db4c1` D27：Pit Sweep 硬币选择/复核/发放收归 `CurrencyClaims.SweepFloorCoins`
  5. `98dcb433e` `#3165`：补齐托管存档槽完整执行夹具依赖（仅 2 个夹具文件，未改产品存档）
  6. `9f2924578` D26（`#3082` 窄段）：`0xAE` 生成分片头统一收归 `GenerationAuthorityWire`
  7. `fa54eb91c` D25：主动道具两张退役窗表私有化收归 `ActiveEffectsState`
  8. `c6ffd35cf` `M2`：移除未合入 SHA 依赖，内联 3 处 D17 精确字面量反演 + AST 顺序校验
  9. `2ceb6ec27` `R26A`：共享投影同步 `D18` + `D25` 真实所有权接口
  10. `ccd8f614f` `#3171`（`e22b`）：`R7`/`R15A`/`Trap` 预编译 DLL + 干净子 `pwsh`；`R7` 抽出 `MeasureFrozenR7`（`NoInlining | AggressiveOptimization`）
  11. `f2372e53f` `#3171`（`e21c`）：`Forge`/`W6-01` 预编译 DLL + 干净子 `pwsh` + Win32 句柄身份校验
  12. `01686bb18` `D10`：暂借缓冲所有权收归 `Networking/PacketInput`（`BorrowCopy`），移除 `PacketInputAccess`/`CompletePacketScratch`（3 `.cs` + 14 `.ps1`）

## 2. 最终独立验证结果（`01686bb18`，`tag=3f915859`）

日志目录：`C:\workbase\etg-refactor-plan-v10\v2-final\`；验证树：`C:\workbase\etg-wt-verify-v2-final`。

| 门禁 | 退出码 | 结果摘要 |
|---|---:|---|
| `BuildOnly` / publicized | 0 | 5.5s，产物与 `product-compile.rsp` 同树同 SHA |
| `Harmony` DLL 契约 | 0 | 3.6s |
| 安装程序集 4 项 | 全 0 | `packet_range_2096` / `sewer_perf_latency_fix` / `boss_intro_native_il` / `boss_assembly_behavior` |
| `Cecil ABI` | 0（独立脚本复核） | `steamUnexpectedPeers`: `public instance mutable Int64`；`GunSoul.Service=0`、`GunSoulResetHost.ResetView=1`；`oldPacketInputAccess=0`、`oldCompletePacketScratch=0`、`PacketInput.BorrowCopy=1 (internal)` |
| `game-dll`（17 行） | 2（无 FAIL） | **13 PASS / 0 FAIL / 4 BLOCKED**（较 RC109 `12/1/4` 修复 `#3165`；余 4 项为外部输入/原生 wrapper 边界） |
| `#3165` 三模式 | 全 0 | `FramingOnly` 6/6；`CompileOnly` publicized 元数据一致；`Full` `SAVE_SLOT checks=54 failures=0` |
| `Core`（11 项） | 0 | **11/11 PASS**（含 `Stage1.6`、`Stage6.16`、`simple_packet_range`、`opcode_reachability`） |
| `Full`（759 IDs） | 1（仅未准入） | **707 PASS / 0 FAIL / 0 TIMEOUT / 0 MISSING / 52 BLOCKED / 0 NOT_RUN_FAILFAST**（`v2-final-full-3f915859.json`） |
| `W14-03 -TicketOnly` | 0 | `B01 25/25`，`999` 对照，`59 C5`，`8192/0 B` |
| `#3171` 24 轮串行复验 | 全绿 | `Forge` 24/24、`W6-01` 24/24、`R15A` 24/24、`Trap -CompareBaseline` 24/24、`R7` 24/24（修前 22/24 精确 `49200 B`） |

### 双基线逐 ID 对照（`d54` SHA-256 校验脚本，exit 0）

- 相对 **`RC109`**（`696 PASS / 6 FAIL / 56 BLOCKED`）：`FIXED=6`、`UNBLOCKED_PASS=4`、`ADDED=1`（`test_gunsoul_reset_ownership.ps1`）、`STILL_PASS=696`、`STILL_BLOCKED=52`、**`NEW_FAIL=0`、`NEW_BLOCKED=0`、`REMOVED=0`、`STILL_FAIL=0`**。
- 相对 **`wave2b`**（`706 PASS / 1 FAIL / 52 BLOCKED`）：`FIXED=1`（`test_t3_p3_w20_04.ps1`）、`STILL_PASS=706`、`STILL_BLOCKED=52`、**`NEW_FAIL=0`、`NEW_BLOCKED=0`、`REMOVED=0`、`STILL_FAIL=0`**。

## 3. `#3171` 根因证据（保留历史失败）

1. 同进程 Roslyn `Add-Type` 污染（6-cell 矩阵）：纯 `new byte[1120]` 在源编译组 `A=23/24`、`F=24/24` 出现尖峰，预编译组 `E=0/240k` 与独立 EXE `C/D=0/720k`。
2. `R7` 精确 `49,200 B`（`d42_r7_49200_rca.md`，720 次新进程）：三条产品调用均为 `0 B`，第 `9,899` 次循环回边 `CORINFO_HELP_PATCHPOINT`（Tier-1 OSR）触发 `CastHelpers.s_table` 扩容（`6150 -> 12294` = `49,200 B`）；`DOTNET_OSR_HitLimit=5` 将扩容与峰值同步移至第 `4,899` 次。仅在离线夹具抽为 `MeasureFrozenR7`（`NoInlining | AggressiveOptimization`），内存注错 `byte[64]` 准确拦截 `88 B`。原 `R7` 两次历史失败与更早日志仍保留，不统一归因给所有历史峰。

## 4. 合理保留、已分类遗留与后续建议

- **合理保留**：`EnvironmentRequests.PacketEntry`、薄路由/控制命令、Harmony 安装入口、反射字段 ABI（含 `steamUnexpectedPeers`、`CacheCensus` 反射字段）、`GenerationAuthority.cs:2` 与 `PitSweep.cs:11` 为保 `Stage1.6` 词法上下文保留的 `using`。
- **工单分类**：
  - 已闭：`#3158`–`#3164`、`#3167`、`#3169`、`#3165`、`#3171`。
  - 窄化仍开：`#3060`、`#3082`（D17+D26）、`#3083`、`#3090`。
  - 保持不碰 / 不批量关闭：`#3054`（已有 `CheckpointTransferFlow`）、`#3081`（无拆分收益证据）、`#3132–#3157`（26 张按旧体量提取票）。
- **52 项未准入 `BLOCKED`**：`d56_52_blocked_inventory.md` 全量核对，52/52 均为 `Not reviewed for offline execution`（`exitCode=null`），分布 Gameplay 29 / Networking 12 / Session 9 / Presentation 1 / World 1，0 项被证实可整项删除。`ReplaceStop` 未准入（`e24` 试补丁已 DROP 并存档，留待独立修 108 条既存编译债）。`game-dll` 4 项 `BLOCKED`：`LifeOrb`、`#539`、`Cannonbalrog`、`Raiden`。
- **独立后续产品小债（`d40`，非本轮阻断）**：
  1. **P2**：`CurrencyClaims.SweepFloorCoins` 将 `void` 发放正常返回计入“已自动回收”，容量拒绝或既付去重未新增到账时可能误报；建议后续返回“新增支付/仅退役/拒绝”并补真实发放负控。
  2. **P3**：新席同次 hello 恰逢新尝试时，`ActiveEffectFeedback:82` 与 `Identity` 旧分支可能两次清空本席退休窗并重复记诊断（非双发伤害信用）；后续核实非重入后可收敛。
- **未验边界**：实机游戏、Unity/Mono、公网 Steam 多端、四人长局、正式部署、标准非管理员/跨卷/四进程动态矩阵均未验；本轮未用 WINDOW。

## 5. 现场与恢复

- 调度与原始证据根目录：`C:\workbase\etg-refactor-plan-v10\`（`v2-batch17\reports\`、`v2-3171-verify\`、`v2-wave3-pregate\`、`v2-d10-verify\`、`v2-final\`）。
- 若需复核本候选最终门禁，在干净验证树执行：`pwsh -NoProfile -NonInteractive -File C:\workbase\etg-refactor-plan-v10\v2-final\verify_final_candidate.ps1 -Worktree <path>`。
- 历史约 200 个工作树未盲目清理；`local/` 未手动修改；`.codegraph`、`~/.codex` 与旧会话日志均未触碰。
