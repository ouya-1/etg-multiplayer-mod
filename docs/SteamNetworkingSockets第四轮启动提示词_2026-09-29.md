# 第四轮实施启动提示词

**本轮已按用户后续指示直接完成快速修复。下方大段是实施前历史提示词，不应再次照做。现在接手续用：**

```text
请先读 docs\SteamNetworkingSockets第四轮快速修复记录_2026-09-29.md，再读第四轮审查的证据和剩余验证计划。S4-01～S4-07的核心修改已经落地，候选 r8-79ef364b5309-p79-efde9d；不要回滚或重做，也不要把修前冻结见证的exit 0当成修后PASS。用户要求避免长时间测试。本地快速回归已完成，接手先核对当前源码/候选hash，仅补必要的短测或实际缺陷；R12/R13受5.1限制未跑，禁止自动回退。未部署，未live；VM、游戏、弱网和长测必须先取得新的明确授权。完整恢复安装、失败轮次报告、多peer预算及四端仍按记录单列，不能宣布迁移完成。
```

## 历史提示词

以下整段可作为新 agent 的首条消息。它授权本地代码、测试和文档工作，不自动授权 VM/live/游戏部署。

```text
请接续 G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod 的 SteamNetworkingSockets 迁移，实际修改代码、补正确性测试并更新原进度，不要只给方案。

先完整阅读：
1. docs\SteamNetworkingSockets第四轮审查与后续计划_2026-09-29.md
2. docs\SteamNetworkingSockets后续任务与验收清单_2026-09-28.md
3. docs\SteamNetworkingSockets迁移进度_2026-09-27.md 顶部及最后两次 VM 实跑章节
4. 本批相关的原实施方案、第三轮审查、双账号 managed 测试准备。

状态纠正：S3 原四项和 L01 已有修复，真实 480 双账号已有三轮/五轮成功，不从“VM 未装”“还无 managed 宿主”“L01 未修”开始。当前第四轮新发现 7 项，不能写成只剩游戏验收。

基线候选为 r8-2f5cf218bd71-p79-47054c，protocol/recovery=79/6；第四轮核对444项输入changed=0。构建DLL 2F5CF218BD71E77C269BAE0004C81D2A44C1D304A8422FFA395F41669D0E8052，安装DLL 4886AC719AB236D7E44DA8BDE52F8907771E05C35A5F60F75214F10321251E21，不要为了hash一致擅自部署。接手时重新核对当前磁盘，不能覆盖期间其他修改。

命令和所有PowerShell子进程统一使用已验证的PS7：
C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe
使用-NoProfile，禁止powershell.exe和自动回退5.1。有.codegraph先查CodeGraph，索引漂移后读磁盘；不擅自重建索引或初始化Git。

从报告Q4-00开始，按以下批次实施：

A. S4-01/02/03 Goop共同修复：
- 零入队的Installing仍能结算/失败；全部未知定义不误确认且有重拉；合法EmptySlot快照清理旧状态后才确认。
- 同ID安装中重传不追加队列、不重置claim；失败后的同ID重试仍可达。
- 最后一个peer完成后，缓存快照仍可被新peer复用并正确确认；缓存与活跃transfer的hash生命周期都覆盖。
- restore夹具按真实native位置字典去重，不能用输入条数假装实际written。

B. S4-04/05 native：
- 第一次mismatch退休后，第二次raw close/send不得变成UNVERIFIED放行；未知handle没有任意写权限。
- CloseContext不能吞掉清理失败并提前宣布成功；设计不依赖下一tick/重建fake context的有界失败与重试。
- managed卸载不能清空引用后就宣称干净；connection/listener/poll/sink/buffer逐项对账。

C. S4-06 producer：
- 同token多批ChestCarryRemove累计保存全部已决ordinal，不能只保首包或末包。
- 用真实4项宣告/两批生成入口验证丢首批、末批、全部、部分生成失败、重复与跨楼。
- 补0x5A真实Ack→待发撤回→主机处理→移除组合；三次失败摘表不等于不可丢已保证。

D. S4-07宿主：
- 只有校验正确远端BulkReceipt后才能NoteApplied；回执之前保留tracker与信用。
- 补延迟/丢失/旧回执、超时abandon、错误回执，以及失败轮次result输出。
- 真正按帧走governor工作准入并消费PrepareCurrent结果；否则把范围明确降为ledgerOnly。
- 不把特设旧回执忽略分支、零账本或对端关闭单独当产品恢复验收。

每批先冻结输入；第四轮见证在 docs\review-s4，最终日志在 build\next-round\s4-witness-20260929-123419-018，基线抽取树在 build\next-round\s4-review-20260929。其exit 0代表观察到缺陷，不是产品PASS。保留冻结树；新回归使用当前源码、正确行为必须PASS，并在修前源码上FAIL。缓存重开见证只执行tracker/Applied组合，carry见证仅缓存helper；要补报告要求的真实上层入口，不能扩大旧证据范围。

既有本轮复跑：S3 18/18、native 102/0、V04 retransmit 42/0、Python工具17/17。修后复跑S2/S3/S4、Adapter、Native loader、准入/绑定/发送边界/checkpoint、V01～V05、策略门及受影响UDP。最后一次产品修改后BuildOnly、生成候选、R12/R13；若脚本只支持5.1，先做受控PS7兼容并测试，不能违反用户限制。

遵守C#5/旧Mono、固定SDK165、1200B上限、精确收包长度、native释放和ABI配套；保留应用ACK/事务幂等/主机权威/稳定身份/恢复/楼层屏障。保持Legacy原默认与独立UDP；不静默fallback，不提前删Legacy或切默认。

本轮先完成本地修复与离线门。VM已存在且Steam B已登录，不重装；真实480测试、部署和游戏启停需另获用户确认。获准后复用guest_lab.py/run_guest_pair.py及现有worker，新包六文件同hash，显式指定本批bridge；先核对当下账号/运行中AppID/Session/worker。不要切账号、退出用户游戏、修改零售Steam DLL/AppID、改防火墙、重启VM/NAS或绕许可证。

按报告Q4-05重新分项标注V门，尤其安装队列界限、完整恢复安装、native关闭失败不能用局部PASS替代。每批更新原迁移进度顶部并追加证据；为09-28旧任务清单补新的后续入口但保留历史。A离线、B真实adapter/tracker、C游戏四端弱网、D退出Legacy四门分别报告。现在开始核对基线并建立修前失败断言，随后实施A批。
```
