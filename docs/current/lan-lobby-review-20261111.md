# 局域网大厅审查

## #3910 联机首页与返回路径

默认进入首页，焦点在「局域网加入 / 房间号」。快速建房默认好友与局域网，自定义建房可选 Steam 可见性。右栏按当前槽分别启用房主继续与队员重连，预读期间显示加载状态。公开和好友列表按需查询，地址和建房表单返回原入口。快速建房等待期间的返回限制沿用现有实现。

基线 e28684393。BuildOnly、Harmony、Core 11/11 通过。定向 9/10 通过，含双语表单控件替身的三种宽高比、四种存档组合、离线 Steam、目录切换、热键、焦点链与取消返回。浏览器 test_t3_p3_w17_09.ps1 在基线和候选均缺 LobbyBoardPort、ModEntry 等夹具依赖，编译失败。实机探针仅更新入口，未实机、未用 WINDOW。

## #3858、#3873 建房失败后的状态行

Steam 建房回调失败后，两页将残留的建房进度改为失败重试提示。请求超时或房间发布失败时，直连页显示 Steam 桥接层记录的具体原因。重试和后续存档提示优先。离线表单回归执行生产 Steam 状态机与布局，按入口填入进度和桥接错误，控件为替身。实机未验，未用 WINDOW。

## #3853 直连页等待 Steam 建房

直连页发起 Steam 建房后，原按钮仍可点击。再次点击会走到 LAN 入口，在 UDP 可用时提示先离开会话。现在等待期间按钮显示“创建中...”并禁用，回到空闲后可重试。离线表单回归覆盖直连和独立创建页，使用控件与 Steam 状态替身。二次点击后的传输路径仅静态核对，实机未验，未用 WINDOW。

## #3743 退出确认截止帧

首次点击后的三秒包含截止时刻。原先在该帧按钮已恢复普通文字，点击仍会退出。看板现与退队操作同步，房主和客机在截止时刻都显示“确认退出”，超过期限才恢复“解散队伍”或“离开队伍”。离线验证使用非缩放时间输入，实机未验，未用 WINDOW。

## #3739 大厅重开后的复制提示

解散队伍会重置网卡选择。两秒内重开时，旧看板曾在地址已变的情况下沿用上个房间的复制成功提示。现在隐藏看板时清空主按钮和双通道 LAN 按钮的提示计时，只有主动复制才写剪贴板。离线复现并验证了双通道网卡复位、纯 LAN 首地址变化和再次复制。建房时序、地址枚举和剪贴板使用替身，实机未验，未用 WINDOW。

## #3733 席位长昵称

窄卡省略昵称时，非交互标签无法触发 dfGUI 悬停提示。大厅现在按名字的屏幕区域在小队标题显示清洗后的全名，离开、离席或打开规则弹窗即恢复标题。看板离线回归在旧代码复现标题仍为 `SQUAD`，修复后覆盖重连、改名、超宽和移开。屏幕矩形与字体用替身，实机未验，未用 WINDOW。

## #754 传输拒绝后的入口行为

基线 main `458b5d9a`。IP 加入/建房现在消费 `UseUdpTransport` 的成功结果；拒绝时在分配目标、准备恢复、清表和改角色之前返回并提示先离房。保留当前 UDP 的原加入/建房/重连分支，缺 adapter 明确失败；不自动离开 Steam、不回退传输、不改协议。

### 独立验证

执行者与编辑者分离；独立 Opus 核验入口控制流及切片/负控、完整编译原始结果，结论 **confirmed（本票范围）**。

| 检查 | 实际结果 |
|---|---|
| 五个真实产品方法切片 | 250 项、0 失败，exit 0 |
| 删除加入/建房检查负控 | 各 250 项；40 / 64 失败，均 exit 1 |
| 修前 `458b5d9a` 同测试 | 250 项、104 失败，exit 1；编译成功后真实断言失败 |
| 完整产品编译 | 440 源、63 PNG、18 引用；exit 0、73 warning、0 error |
| 现有大厅规则 / 入场 wire / 导航 | 60 / 62 / 14 项通过，接线检查通过 |
| 完整 UDP 源码 CLR 环回 | 5 项、0 失败，exit 0 |

切片执行 `tests/test_lan_connection_entry.ps1 -BaselineSourceRoot <修前树>`，真实抽取选择器、加入、建房、解析与重连入口；依赖为记录调用的 stub。只能证明仍选择原重连分支，不由 stub 推断真实重连内部不清表。负控只修改临时切片，不改候选源。

编译使用 `tools/build_review_candidate.ps1 -SourceDirectory <候选>/src -RetainCandidate`；实际工具提交 `d960feb3`、源码基线 `458b5d9a` 加本票补丁。工具在排期后前进，但相对原核对的 `8b993eb2`，编译工具、入口与资源无变化。

大厅回归运行 `test_foyer_lobby.ps1` 中规则/wire/导航/接线；其独立 legacy heartbeat 尾仍生成已取消的 hash 回执，**明确跳过**。UDP 直接编译完整 Transport/UdpTransport 与现有 UdpReceiveTests，不运行旧 hash 包装。旧 checker 因该流程冲突 **blocked、零执行**，保留原记录；上述结果来自另一独立固定命令执行者，不冒充旧 checker 通过。

### 证据与边界

原始检查日志由本轮 `build/lan-review-20261111-f9` 汇总，轻量结果随本专题存于 `evidence-lan754-20261111/`。编辑侧自行测试不充当独立证据。源码按冻结 index 应用到同基线交付树，应用后核对相同内容。

不实机、不部署、不发行、未用 WINDOW。通过不代表真实 Steam、多机 LAN、四人或全流程验收。PR 合入后的行政关闭不补造实机通过。

### 最新主线组合（2026-11-11）

基线`ee0502e2`（PR774），原PR768正常merge后受检`9cc010b5`，保当前251版本，不带#771未交候选。原runner的finally块缺owner/leafreparse/外部consumer已局部静态确认，whole-file无其它覆盖当时缺正文保unverifiable，不把它改写成confirmed误删。main在组合runner仅补目录/祖先/叶reparse、ACLowner和CIM executable/commandline consumer（排自身PID），全名单预检后删除，失败cleanup blocked，业务/负控不改。

独立未编辑Sonnet用指定PS7 `-NoProfile -NonInteractive -File <TEMP>/etgm-triage-20261110/scripts/check_integrated_754.ps1 -ExpectedCommit 9cc010b5cb0a06c11cd288ef4915996ffdb592d7`一次，outer600000ms/exit0。full180000ms compile150s，完整443源/63PNG/18ref、0错误73警告；entry120000ms，四组均compile0/completed/checks250：candidate0/0，missing-join1/40、missing-host1/64、baseline1/104（runexit/fail），负控正常终点，不当current失败。UDP完整Transport/UdpTransport+既有UdpReceiveTests直csc及CLR各120000ms，compile0/run0、5/0真实loopback，不游戏。

本轮raw/results：`%TEMP%/etgm-triage-20261110/integrated-754-r1/{checks.json,product.log,lan-entry.log,udp-compile.log,udp-runtime.log,cleanup.json}`；full `%TEMP%/etgm-integrated-754-build-r1/result.json`与保留DLL；entry `<candidate>/build/lan-connection-entry-integration-r1/{result.json,candidate.log,missing-join-check.log,missing-host-check.log,baseline.log}`。candidate绝对为`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-integ-1110`。三个baseline输入由main实际Git show接受基线export，`%TEMP%/etgm-triage-20261110/baseline-lan754.json`；main后实际no-index全文比较：Mod/Menu各exit1、仅本票selector/入口改动及注释，Reconnect exit0/无差。来源为main命令，非执行者或verifier亲跑，不冒称独立复读。

本轮没跑旧foyer hash尾，不把原60/62/14当新结果；旧checker零执行BLOCKED保留。entry精确生成CS/EXE/PDB、fullscratch及UDP exe/空目录入口已清，cleanup仅runnerreported/未独立盘面；原raw/当前DLL/必要baseline暂留，验收后退役源码需新跑从Git重建。独立Opus12calls/4源限定confirmed：selector真实结果、两入口在副作用前return、保251、新版runner精确owner/reparse/双字段consumer及全名单预检，cleanup失败不出整体PASS；亲核四entry结果/原始summary、full回执和UDP5/0。baseline来源采用main交接、未独立亲核，cleanup未盘点；不夸全LAN或原生正确。保3/3（本轮+0），未实机/Steam/四人/Unity/部署/发行/WINDOW。

## 后续审查

- 核心 LAN/IP 入口、UDP、队伍页、前厅准备/出发/保留席位已完成首轮静态扫描；原生大门对照 `decompiled/FoyerGungeonDoor.cs`。
- 主菜单地址未扫描的怀疑已被 `BoardSubtitle` 和复制按钮调用反证，丢弃。
- IPv4边界#771、CLI共用解析#784、退役前厅浮层#788、F9集结显示#793、门判据#796、房间文本#802、UDP可靠溢出#806及旧私有控件#810已分票合入；旧失败/缺证保，未实机。#815首层UDP新席位准入当前编译/41场景正例与四失败对照及限定独立核验完成，已PR823合入并关#815/原820，保3/3(+0)，实机未验，见[专题](first-load-admission-20261112.md)。
- 现有 #709 前厅门口静默卡住另按原票处理；当前身份绑定分配单调，不能机械套用旧票中的复用推断。#365 UI 与 #330 首层锁已有历史修复，不重做。
- 尚未穷尽原生选角、所有恢复分支与 Unity UI 行为；不宣称已找到全部问题。
