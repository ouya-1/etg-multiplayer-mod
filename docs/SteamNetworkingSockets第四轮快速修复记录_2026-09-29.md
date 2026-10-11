# 第四轮快速修复记录

日期：2026-09-29。用户在审查中要求“不需要长时间测试的，你就直接改掉”，因此继续修改产品代码并做快速回归，没有开展 live、游戏、VM 或长时间压力测试。

## 已修改

| 项目 | 本批修改 |
| --- | --- |
| S4-01 | Installing 零队列仍运行结算；全未知定义要求重拉而不误确认；空光栅调用原生权威清理并检查已知定义对应的 manager map；Applied 的 cell 数改用本次 claim 而非累计计数 |
| S4-02 | 最后一个 transfer 结束后，仍由当前缓存持有的 aggregate 不立即删除，可复用缓存再次确认 |
| S4-03 | 安装中相同 ID 的 Begin/Chunk/End 幂等忽略；已记录安装失败的同 ID 重试仍接受；重置 keep/coverage；测试 restore 改为模拟位置去重和权威清理 |
| S4-04 | raw Close 对 UNVERIFIED 拒绝；Send 对 UNVERIFIED/Gone 拒绝并释放未提交消息，mismatch 后第二次 close 不再误关 |
| S4-05 | CloseContext 消费 connection/poll/listener 清理失败，失败时保留上下文 token/interfaces；成功才失效；managed 当次最多三次关闭，仍失败则闩锁故障并保留模块，禁止覆盖未完成清理的实例 |
| S4-06 | 同 token Remove 按 ordinal 累计合并成合法 wire 包，最多沿用原 4 项上限；仍登记但已有部分结果时也允许定向重放 |
| S4-07 | 宿主在真正校验 BulkReceipt 后才 NoteApplied；回执前验证信用/快照存活；按短帧驱动 governor，消费 PrepareCurrent 与工作准入结果；报告新增证据版本及回执前后时序，核对器拒绝提前结算 |

没有改 wire/DTO 布局，protocol/recovery=79/6，ABI4、27 exports、29 DTO。C 头契约注释已更新并重新生成 managed 区域（仅 header digest 等生成内容），`gen_managed_dto.py --check` 通过。

主要产品文件：`src/EtgMultiplayerGoopBaseline.cs`、`EtgMultiplayerChestCarry.cs`、`EtgMultiplayerSteamBridge.cs`、`EtgMultiplayerSteamSocketsNative.cs`，以及 `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp`、`include/etgm_steamnet_bridge.h`。宿主/核对器位于同目录 `managed/SteamPairHost.cs` 与 `tools/verify_pair_results.py`。

## 构建与验证

- 候选：`r8-79ef364b5309-p79-efde9d`，444 inputs。
- 构建 DLL：`79EF364B530970B9C6761CFB46039BFB425DF112499D8E533A652A160CFF7788`。
- 安装 DLL 未变：`4886AC719AB236D7E44DA8BDE52F8907771E05C35A5F60F75214F10321251E21`。
- 最终 bridge：`build/next-round/s4-bridge-final-20260929/etgm_steamnet_bridge.dll`，SHA256 `5B3ED8E1A09BAF5B2E300A558CC279F2911FBB2282D3347A6DC9C85FDB1DAD6D`。
- 最终同包宿主：`build/next-round/steam-pair-20260929-124745-644-94f7eaf7/package`。只构建和离线验证，没有执行真实 Steam Init。

| 快速套件 | 结果 | 证据目录（相对 build/next-round） |
| --- | --- | --- |
| S3 + S4 Goop | 22/0 | `s3-baseline-postfix-20260929-124405` |
| S2 组合 | 15/0 | `s2-integration-20260929-124742-289-ad9bfa5d` |
| native | 105/0 | `s4-native-fix-20260929` |
| V04 多批重发 | 48/0 | `v04-retransmit-20260929-124405-422` |
| V02 卸载组合 | 21/0 | `v02-teardown-20260929-124405-692-a436011b` |
| Adapter | 62/0 | `steam-sockets-20260929-124540-477-aa873c0d` |
| 最终 bridge loader | 10/0 | `steam-sockets-20260929-124746-269-8b4163a5` |
| 宿主离线 | 22/0 | `s4-host-final2.log`、最终 package 同级 |
| Python 工具/报告 | 18/18 | `s4-python-final.log` |
| BuildOnly | BUILD-OK NOT-DEPLOYED | `s4-build-final.log` |

反向验证：同一新 Goop 正确性用例在修前源码 4 项失败，native 正确性夹具在修前源码 8 条检查失败。对应 `s4-prefix.log`、`s4-native-prefix.log`。这不是通过反转预期来造修前失败；断言要求的都是修后正确行为。

本批修前文件备份：`build/next-round/s4-fix-backup-20260929`。原第四轮缺陷见证及冻结树保持不变，`docs/review-s4/run_review.ps1` 使用修前 fixture 继续重现历史缺陷，不能用于判定修后通过。

所有命令使用指定 PS7，未使用5.1。产品原编码/BOM/行尾按备份保持；构建仍有既有未使用字段/SDK代码页警告，未为消警告做无关修改。

## 仍未验证

- 本次不宣称完整 A/B/C/D 发布门全部关闭。R12/R13脚本仍显式拒绝Core，未运行，未修改它们绕过限制。
- 真 SDK 下连续失配写操作、持续清理失败，以及修改后的宿主真实双账号循环未重跑；之前 live PASS 属修前证据。
- 真实 Unity 空光栅/晚定义、完整恢复安装、多个 manager 的长时间变化与接收/安装硬容量仍需后续验收。
- 宿主新增准入和回执结算代码编译通过，原宿主离线22项及核对器新负例通过；没有声称22项执行了真实 RunBulkPhase/Steam runtime。
- 失败轮次完整落盘、丢回执后的宿主诊断/abandon、多 peer 调度、弱网/四端属于后续扩展，不在本次短测中关闭。
- 0x5A三次撤回失败后的补偿、重复DropAck组合是报告中的后续观察项，本批没有改变相关业务语义。
- 持续 native 清理失败采取显式故障并保留模块，是防误卸载策略，不是已清理成功；可能保留资源直到后续显式重试或进程退出。

下一步只在用户要求下补这些边界。不要自动启动长测、部署游戏、修改VM或切换Legacy默认。
