# #1051 主机本地活弹后续接纳夹具

产品提交 `2994f575`；隔离树已正常合入 `77b7ffde`，真实修前对照固定为 `cc9011c7`。本轮只实现和静态阅读，未编译、未执行测试、未调用 API、未推送；票面验收仍由 lead 维护，不能把下列预期当结果。compat 保持 290，wire 保持 255，不使用 WINDOW 判定。

现役入口复用 `tests/test_player_shot_production_temp.ps1`，只新增 `-Admission` 模式，不调用带旧 SHA 断言及安装相对路径的 `test_player_shot_production.ps1` / `test_player_shot_model.ps1`。默认仍保留 #988 模式。

供 executor 后续运行，当前未执行：

```powershell
pwsh -NoProfile -File tests/test_player_shot_production_temp.ps1 -Admission
```

输出默认新建 direct TEMP 子目录，也可用 `-Out` 指定尚不存在的 direct TEMP 子目录。依赖显式 `-GameDirectory` 下的 BepInEx/core，默认是实际游戏安装路径。沿用 runner 的进程超时、所有权和重解析点检查及生成物清理；保留 stdout/stderr、result.json 和方法来源行号，清掉本轮复制的源码、fixture、依赖 DLL、提取源码和 exe。不调用 local/prune，不补 SHA 断言，不改历史结果。

原 production 136 项和 model 16 项逻辑全部保留；新增 23 项编入 production，同一次 Main 在原用例后调用。当前和真实修前均使用同一组 fixture，分别读取各自完整产品文件及实际接纳/断开方法，不在修前注入新产品行为。预期当前 production 159/0、model 16/0；修前 production 仅以下六项失败，其他新增反控、旧 production 和 model 均应保持原合同。数量为源码设计预期，执行结果待 executor。

- `admission1051-late-join-fresh-birth`
- `admission1051-reconnect-new-binding`
- `admission1051-independent-entry-targets`
- `admission1051-model-none-fresh-birth`
- `admission1051-model-none-wouldblock-retry`
- `admission1051-steam-accepted-birth`

仅 Admission 模式强制 current/baseline 的 production 各 159 项、model 各 16 项，并核汇总与逐项输出一致。六个指定失败必须是 `InvalidOperationException` 且精确匹配消息：late-join/reconnect/steam 为 `Accepted recipient missed the live shot birth.`；independent 为 `Live entries did not receive independent target receipts.`；两项 model-none 为 `No independent accepted-recipient target.`。其他异常或同名不同消息不得算有效负控。原 `Require` 和 `Case` 已输出这些类型/消息，业务夹具不变；旧输入执行结果照实保留，完成后可只读核原 stdout 的数量、汇总、退出码及六条完整失败行，不为判据补强重跑已完成行为，也不覆盖原 result.json。

`extract_player_shot_admission.ps1` 从各自源码用 Roslyn 原样提取 Hello、BuildSlotAssignment、Bind/ReleasePeerOrigin、ReadParticipantId、ParticipantSlotReserved、NextFreeSlot、DropConnection、DiscardConnectionWork、BuildPacket/WritePacketHeader 及必要常量。完整 producer、lease、encoder/receiver、model、协议和 OriginBindingTable 进入编译；测试从真实 Hello/DropConnection 进入，再调用真实 Capture/Step/Flush，检查封包、源时刻、位置、binding、独立 target 和送达记账。

Unity 时间/对象/资源、Peer DTO、物理发送、内容指纹和 Steam 名册查询是显式桩；无关队列/大厅/视觉清理由桩承接，RemoveRemotePlayer 桩保留实际 RetirePlayerShotPeer 调用。Steam 分支只证明给定名册查询结果后的业务接纳/拒绝，不证明真实 Steam 入网。没有执行外层网络 dispatcher 或原生游戏。

正控覆盖首次接纳早于 production context、旧活弹 late join、真实断连释放 binding 后重连、重复重连同槽替换不堆积、不同 entry 的独立回执和周期同 tuple Hello。None 两例均先消耗正常预热，再跨新 sample/version 接纳；WouldBlock 不记成功，等待实际 250ms 目标节流，原 recipient 先按自身时钟发 keepalive，新 recipient 随后以新的 None 样本补 birth。补 birth 前后比较共享 model 锚点、sent version、lastSent、warmup 和旧 recipient 回执。

反控覆盖接纳后但下一活采样前结束、失活、非法帧和换 owner；未经 Hello 的 binding/generation/Peer/handle/participant/slot 改动即使经过新 Step 也不得补目标；内容/协议/Steam 拒绝及直接 BuildSlotAssignment/Bind 不构成授权。relay 用真实新 record 及 terminal 证明旧行为保留，不新增 relay recipient，不加 terminal wire 位或 snapshot 系统。
