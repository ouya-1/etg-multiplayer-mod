# 玩家事件退休独立复核

2026-11-20。验证者未参与 `32726790` 实现。本轮只读集成树 `C:\Users\admin\AppData\Local\Temp\etg-open-fixes-20261119`，开工 HEAD `41674455b863478ccd60b6de9cdb2bb06c125252`、分支 `fix/open-issue-review-20261119`、PowerShell 7.6.5/禁 profile。集成树原有文档和其它测试未提交修改未触碰；未修改产品、测试、仓库文档或原主树。

## 结论

静态 **ACCEPTED（限定本次 poof/kick 来源退休改动）**。未发现阻碍此次 Session 改动的缺陷。离线执行与静态判断分开记录；不代表游戏、Harmony、Wwise、Steam、完整握手/封套、像素或声音验收。

- `src/EtgMultiplayerSession.cs:398`：本机 `slot-assignment` 保留其它来源的 poof/kick 水位，但清本地旧 poof 待发；新 wire/epoch 清两类水位。穷举调用者为 SlotAssign 分支、AcceptSessionControl 新 epoch、AcceptFloorDescriptor 新 epoch；普通同 epoch 换层不走该清水位分支。
- `src/EtgMultiplayerSession.cs:912`：RemoveRemotePlayer 仅退休指定槽的两类水位。现役身份 attach、名册移除、主机断线等路径继续调用此入口，不改其其它清理责任。
- `src/EtgMultiplayerSession.cs:943`、`:968`、`:984`：全退与客机掉线经 ClearRemotePlayers 清全表、水位、poof队列、kick队列及未获 SDK 接受的 pending；原接收表的直接 Clear 已归到此入口。没有重置发送序号。
- `src/EtgMultiplayerMod.cs:6407` 的 ClearGhosts 原样保留视觉清理，不清 poof/kick 水位。消费者仍按 ownerSlot/eventSeq 判重复，实际测试证明清 ghost/普通换层后旧事件不重播、新序号仍接受。
- `src/EtgMultiplayerKickableKickAudio.cs:102` 原有 wire/epoch/floor 待发退休继续执行；本次全退额外清 pending。`PlayerItemPoofReplay:342` 与 `PlayKickableKickAudio:198` 仍执行原资源查找、SpawnVFX/PostEvent 边界，不改表现来源。

普通换层时尚未发送的 poof 的既有行为不在此次扩修范围；此次接受的是来源退休和已播事件去重，不推定所有跨层待发行为均已覆盖。

## 实际执行

四个 runner 已逐个阅读，无文件哈希门。均在新独占 TEMP 子目录输出，未使用默认 build 目录。

| 命令对应套件 | 结果 | 证据 |
| --- | --- | --- |
| player_event_retirement | 当前 compile0/run0，41项0失败；b36e61bd compile0/run1，41项20失败；runner0 | retirement/result.json、两侧 compile.log/run.log |
| player_item_poof_wiring | 42项0失败，runner0 | poof-wiring/result.json |
| player_item_poof_wire | 52项通过，编译/执行成功，runner0 | poof-wire.log |
| kickable_kick_audio_wire | 45项通过，编译/执行成功，runner0 | kick-wire.log |

退休 runner 自身只要求基线命中八个关键反例；独立者另检查两侧完整汇总确为41/0和41/20、基线20条FAIL、编译/执行退出码对应。编译失败或崩溃未当负控通过。三个已知旧切片未运行、未扩修；完整产品编译由 Nash 负责，本轮未运行。

新测试编译两份完整 poof/kick 产品与 wire，从对应版本原样提取五个 Session/Mod 生命周期方法，候选再提取 ClearRemotePlayers；消费者为实际源码，Unity/Wwise/transport、其它会话域为模型。wire 两套使用现役协议预算，Revision 是夹具参数，不能用这两套单独证明实际握手兼容。新退休套使用提取的当前/基线协议 Revision。

实际命令（在集成树 cwd；全部 pwsh -NoProfile）：

```powershell
$candidate = 'C:\Users\admin\AppData\Local\Temp\etg-open-fixes-20261119'
$output = 'C:\Users\admin\AppData\Local\Temp\etg-player-events-independent-20261120-codex'
pwsh -NoProfile -File "$candidate\tests\test_player_event_retirement.ps1" -CandidateRoot $candidate -BaselineRef b36e61bd -OutputDirectory "$output\retirement"
pwsh -NoProfile -File "$candidate\tests\test_player_item_poof_wiring.ps1" -OutputDirectory "$output\poof-wiring"
pwsh -NoProfile -File "$candidate\tests\test_player_item_poof_wire.ps1" -OutputDirectory "$output\poof-wire"
pwsh -NoProfile -File "$candidate\tests\test_kickable_kick_audio_wire.ps1" -OutputDirectory "$output\kick-wire"
```

该输出目录已用过；再次执行需另选新的目录。

## 清理

完成后核绝对路径在本轮 TEMP 根内、祖先/文件无重解析点、所有权一致、无活跃消费者。仅逐文件删除两侧生成产品副本、SessionProduct.cs、MagicStub.cs 与测试 EXE，没有递归删除。保留两侧编译/运行日志、两份 result.json、poof/kick wire 日志及本报告；删除后未重跑测试，不声称清理后再验通过。

此前实施者目录的 BLOCKED_BY_POLICY 清理未重试，三个旧切片失败记录未触碰。未操作 local、.codegraph、游戏资源、正式插件、存档或配置。未启动游戏，未部署、API、推送或提交。未用 WINDOW，N/T 不适用。
