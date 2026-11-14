# NPC 三组修复验证

2026-11-15。refs #989 #991 #992 #994；PR995/996/997已合入，源码组合 `7ed38f6c`，wire255/compat284。实现、命令执行、静态核验分工独立。未实机、部署、发行或使用WINDOW。

## 行为回归

各runner均以 `-SourceRevision 56237532` 跑真实旧产品源码，再省略该参数跑冻结候选，复用同一夹具。两边全部编译成功，没有把编译错误、崩溃或缺summary当作目标红灯。

| 票／候选 | 修前 | 修后 | 核到的变化 |
|---|---|---|---|
| #989/#991，736f0a08 | 285检查/41失败，test与runner退出1 | 285/0，两退出0 | 20条重复发布目标、12条直接落地目标、9条后续领取失败消失；不表示41个独立缺陷。 |
| #992，最终提交ab4103ea的冻结改动 | 85case、176检查/12失败，两退出1 | 85case、320检查/0失败，两退出0 | dead/ghost/downed×empty/cold-file/cached共9case，另3种提交后身体状态变化。旧case前置失败后不继续后续断言，计数增加不是新功能量。 |
| #994，最终提交8f6cacb8的冻结改动 | 71检查/5失败，两退出1 | 71/0，两退出0；16负控全部编译0/运行1 | 自动Normal/强制Locked、真实setter双向关联与原锁、同状态End→Begin；保旧保护回归。 |

运行入口：

```powershell
$game = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'
pwsh -NoProfile -File tests/test_npc_reward_delivery.ps1 -GameDirectory $game
pwsh -NoProfile -File tests/test_npc_host_authority.ps1
pwsh -NoProfile -File tests/test_npc_conversation_locks.ps1 -GameDirectory $game -DecompiledRoot "$game\multiplayer_mod\decompiled"
```

实际分别在 `etgm-npc-reward-route-20261115`、`etgm-npc-host-authority-20261115`、`etgm-npc-scripted-talk-20261115` 工作树执行。原始结果位置：

| 组 | 独占输出（相对各工作树或TEMP） |
|---|---|
| 奖励 before / after | `build/npc-reward-delivery-9f96b3865bad4fd5a03618843fe7fb19` / `build/npc-reward-delivery-18b1782234724bcba4d8eb4afb5328a6` |
| 主机 before / after | `%TEMP%/npc-host-authority-e0cb1ea43461430e96fcfabbe5237f0f` / `%TEMP%/npc-host-authority-4c7586c987bf4b7baf474c4f613fb26e` |
| 对话 before / after | `build/npc-conversation-locks-cc854ebc87bf402299bdad8b20ef7822` / `build/npc-conversation-locks-a3a388ec3a5648dbb181b569c855d06b` |

主机runner的result未存case/check数量，以上直接读其run.log最终汇总。旧红不改写；源码/EXE/Harmony副本及私有测试数据均按runner规则清理，保留报告和日志。

## 完整编译、IL 与静态核验

三候选分别以安装主仓现役 `tools/build_review_candidate.ps1 -SourceDirectory <候选src> -RetainCandidate` 编译：各487源码、63PNG、18引用，0错误/102警告、退出0。目录为 `%TEMP%/etgm-npc-reward-candidate-cc786c6d296e477cb63f4dadc5798c0b`、`etgm-npc-host-candidate-b9eea2cb2c3a4674ade869b3eb18ee49`、`etgm-npc-talk-candidate-ab5c4151bb1b49bc991aca17ea108c7b`。

奖励DLL另用现代 `test_npc_interaction_native_il.ps1` 实际读取：175项/0失败，编译/测试/runner均0。结果在奖励树 `build/npc-native-il-b0d6cc453de84ef59c7bdb61e435bfe9`。新断言检查授权路由、校验、持久化调用，且无普通Track/Publish/重掷/重Spawn；不再要求存在不可达旧尾部。

独立静态核验逐组接受：

- 奖励：published只停止已完成发布的重复工作，领取/恢复由Retry推进；同一原始debris落地补记与Applied但未durable的导出分支分别处理，未删仍有消费者的字段/门禁。
- 主机：冷读、读后、写入、提交后沿现有世界条件复核；实际库存编码允许零血，请求/回包链无另一个主机存活门。操作者本身的CanUseLocalNpc仍在。
- 对话：合法空闲PrimaryPlayer通过原生setter关联后再登记租约，避免setter撤销新租约；不抢其他NPC、远端关联或无效玩家。

## 证据限制

奖励夹具执行实际Route/Validate/receipt/Grounded/retry/claim方法，Unity、主机命令处理、存储、装备字段codec和原生入包为替身。主机夹具执行实际ledger、journal编解码/writer及Process/Ensure/Commit，服务查找、库存/贡献codec和文件外封装为替身。对话执行实际提取的Begin/End/setter/OverridableBool和真实Harmony，准入依赖、FSM调度及UI渲染为替身。所有结果均不代原生发奖、付款、个人存档、铁匠剧情或真实Steam四端流程。

独立编译结果不等于组合后的实机验收；最终合并组合另作完整编译和IL接线检查。主总表#10与完整审查Goal保持开放，剩余配方恢复、Query、个人服务箱/Bello/Daisuke/Sell及未核边界仍见专题。

## 合入后的组合检查

NPC组合 `7ed38f6c` 完整编译487源、0错/102警告，175项IL通过，所有进程已退出。随后远端合入并行武器PR998；主线正常快进、合并双方短文档，再对真实新增源码组合 `d1e08473` 独立检查一次：**488源码、63PNG、18引用，0错误/102警告，编译退出0；175项IL、0失败，夹具编译/测试/runner均0**。未重复已经结束的三组局部套件，旧7ed结果不冒充新主线结果。

最新候选及result位于 `%TEMP%/etgm-npc-d1e08473-candidate-715c2c6913884e8292d80a45577c0a06`；IL结果/日志位于NPC集成树 `build/npc-native-il-3d6ebfdddf4743489fe99af1f47105ab`。本轮新编译scratch和IL生成物清理成功，不部署候选。

此前baseline/reward/host/talk四个已替代DLL的清理命令被自动审批拒绝，仅返回blocked by policy。主线后来仅针对未被先前拒绝的7ed组合DLL单独准备核验/删除，也在CreateProcess前被拒，故该次核验与删除均未执行，文件保留。对已被拒目标不重试、不以重命名或其他入口绕过。资产venv另有同类拒绝，工作树含local的回收受现役prune旧哈希闸阻断；详见专题。没有把清理阻断写成产品失败，也没有声称全部产物已清。
