# 局域网大厅审查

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

## 后续审查

- 核心 LAN/IP 入口、UDP、队伍页、前厅准备/出发/保留席位已完成首轮静态扫描；原生大门对照 `decompiled/FoyerGungeonDoor.cs`。
- 主菜单地址未扫描的怀疑已被 `BoardSubtitle` 和复制按钮调用反证，丢弃。
- IPv6 输入与 IPv4-only 传输、退役前厅浮层为后续候选，须逐项独立核验，不据首轮扫描直接删改。
- 现有 #709 前厅门口静默卡住另按原票处理；当前身份绑定分配单调，不能机械套用旧票中的复用推断。#365 UI 与 #330 首层锁已有历史修复，不重做。
- 尚未穷尽原生选角、所有恢复分支与 Unity UI 行为；不宣称已找到全部问题。
