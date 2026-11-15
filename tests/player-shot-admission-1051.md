# #1051 主机本地活弹后续接纳夹具

产品提交 `2994f575`，真实修前对照固定为 `cc9011c7`。独立执行r1绑定 `fb95cec5`：current production159/0、model16/0；真基线production159中精确六项指定失败、153通过，model16/0，全部compiler0。产品不要求兼容升级；组合因并行NPC升至291，wire255。不使用WINDOW判定。

当前入口已由[#1069](player-shot-relay-1069.md)接续：`-Admission`成为`-Relay`别名，默认基线`a25bc9bf`，统一production178/model16；显式`cc9011c7`退休基线在创建输出或编译前报错并提示现役命令。旧relay不变断言及159/六失败配置退休；下文只保留#1051当时的范围和历史执行证据，不作为当前命令的预期。未指定模式仍保留#988默认入口，不调用带旧SHA断言及安装相对路径的旧runner。

历史#1051入口（执行已结束，当前同名参数已映射#1069，不重跑旧结果）：

```powershell
pwsh -NoProfile -File tests/test_player_shot_production_temp.ps1 -Admission
```

输出默认新建 direct TEMP 子目录，也可用 `-Out` 指定尚不存在的 direct TEMP 子目录。依赖显式 `-GameDirectory` 下的 BepInEx/core，默认是实际游戏安装路径。沿用 runner 的进程超时、所有权和重解析点检查及生成物清理；保留 stdout/stderr、result.json 和方法来源行号，清掉本轮复制的源码、fixture、依赖 DLL、提取源码和 exe。不调用 local/prune，不补 SHA 断言，不改历史结果。

当时原 production 136 项和 model 16 项逻辑全部保留；新增 23 项编入 production，同一次 Main 在原用例后调用。历史候选和真实修前使用同一组 fixture，分别读取各自完整产品文件及实际接纳/断开方法，不在修前注入新产品行为。执行得到当时候选 production159/0、model16/0；修前production仅以下六项失败，其他新增反控、旧production和model保持原合同。

- `admission1051-late-join-fresh-birth`
- `admission1051-reconnect-new-binding`
- `admission1051-independent-entry-targets`
- `admission1051-model-none-fresh-birth`
- `admission1051-model-none-wouldblock-retry`
- `admission1051-steam-accepted-birth`

当时 Admission 模式强制 current/baseline 的 production 各 159 项、model 各 16 项，并核汇总与逐项输出一致。六个指定失败必须是 `InvalidOperationException` 且精确匹配消息：late-join/reconnect/steam 为 `Accepted recipient missed the live shot birth.`；independent 为 `Live entries did not receive independent target receipts.`；两项 model-none 为 `No independent accepted-recipient target.`。其他异常或同名不同消息不得算有效负控。原 `Require` 和 `Case` 已输出这些类型/消息，业务夹具不变；旧输入执行结果照实保留，完成后可只读核原 stdout 的数量、汇总、退出码及六条完整失败行，不为判据补强重跑已完成行为，也不覆盖原 result.json。

`6065a715` 在r1之后收紧runner数量及完整失败行判据；executor与独立reviewer只读重核原日志，均满足新判据，没有重跑产品或声称修改后的runner已执行。双侧production各19警告、model各16警告，current test0、baseline production test1/model test0、runner0，stderr空、无超时。`TEMP/etgm-admission1051-current-20261115-r1` 已清本次源码/fixture/依赖/exe副本，保原日志、来源行段及result。独立静核接受产品及该runner差量；完整编译见专题证据，实机和真实Steam接纳未验。

`extract_player_shot_admission.ps1` 从各自源码用 Roslyn 原样提取 Hello、BuildSlotAssignment、Bind/ReleasePeerOrigin、ReadParticipantId、ParticipantSlotReserved、NextFreeSlot、DropConnection、DiscardConnectionWork、BuildPacket/WritePacketHeader 及必要常量。完整 producer、lease、encoder/receiver、model、协议和 OriginBindingTable 进入编译；测试从真实 Hello/DropConnection 进入，再调用真实 Capture/Step/Flush，检查封包、源时刻、位置、binding、独立 target 和送达记账。

Unity 时间/对象/资源、Peer DTO、物理发送、内容指纹和 Steam 名册查询是显式桩；无关队列/大厅/视觉清理由桩承接，RemoveRemotePlayer 桩保留实际 RetirePlayerShotPeer 调用。Steam 分支只证明给定名册查询结果后的业务接纳/拒绝，不证明真实 Steam 入网。没有执行外层网络 dispatcher 或原生游戏。

正控覆盖首次接纳早于 production context、旧活弹 late join、真实断连释放 binding 后重连、重复重连同槽替换不堆积、不同 entry 的独立回执和周期同 tuple Hello。None 两例均先消耗正常预热，再跨新 sample/version 接纳；WouldBlock 不记成功，等待实际 250ms 目标节流，原 recipient 先按自身时钟发 keepalive，新 recipient 随后以新的 None 样本补 birth。补 birth 前后比较共享 model 锚点、sent version、lastSent、warmup 和旧 recipient 回执。

反控覆盖接纳后但下一活采样前结束、失活、非法帧和换 owner；未经 Hello 的 binding/generation/Peer/handle/participant/slot 改动即使经过新 Step 也不得补目标；内容/协议/Steam 拒绝及直接 BuildSlotAssignment/Bind 不构成授权。#1051当时用真实新record及terminal锁定旧relay行为；该单项已由#1069新live接纳及TerminalReplay合同替代，其余136项和22项本地接纳用例保持，旧结果不改写。
