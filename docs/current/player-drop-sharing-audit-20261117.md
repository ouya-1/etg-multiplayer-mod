# 玩家丢武器、丢道具与共享审查

起始基线 main `7339027c`，wire255 / compat316。任务是通读项目相关入口、原生机制、网络、恢复与展示，找出确定的错误、不一致、浪费和退役内容；两处修复不代表整项审查完成。不做实机，不部署或发行，正式安装271、发行315保持。

父游戏目录 `AGENTS.md` 当前缺失；使用 PowerShell 7 / 禁profile，现有CodeGraph优先导航，旧索引以当前源码复核。已fetch并安全快进到最新main；原未提交codegraph.json、历史证据、OFFLINE_FAST文件保留。两份与新main同名的原untracked测试移至 `%TEMP%/etg-drop-share-20261117-preserved`，保原件供人工比较，不覆盖或暂存。

Gitea已分页读完52张开放Issue、全状态功能票15页、0开放PR、3里程碑、最新10提交；读取#973/#22/#758/#1178正文及全部评论，并核当前奖励审查与现有修复，不重复开票。新票必须附实际修复PR。

## 当前确定修复

| Issue | 根因及修法 | 当前证据与边界 |
|---|---|---|
| #1186 / PR1188 已合关 | Tick先按2件Drain，又扫全部outcomes直接Finish，批量终态绕预算，倒地等待重复入队。统一由Drain调度，等待与失败保单个位置，未来楼层钥匙保重试；finally保原有异常出口后重试，异常仍传播 | 2/3，R1实机未勾。最终316/0、修前7339027c同夹具316/63；包含7件突发、128tick等待、领取false/异常、未来钥匙、ACK、混合赢家、Clear/Reset。调用预算不证明帧耗时封顶 |
| #1187 / PR1189 已合关 | Rainbow及普通原state回退的两份远端地面奖励共用PickupState引用；共享后主机领取第二件会命中第一件收据。地面物化沿基座既有Encode/Decode分离每份状态 | 2/3，R1实机未勾。真实物化/分享/领取及原生Passive.Pickup/AcquirePassiveItem组合62/0，修前同夹具62/28；普通回退/Rainbow、在线/迟到两份均分别领取，同份重试仅一次。相邻Rainbow448/0（含个人77/0、owner89/0、token42/0） |

首轮1186正控316/1：Reset测试仍误要求已完成项继续排队等待自主ACK，违背既有主机重发终态触发补ACK合同。仅更正夹具队列5→3及文字，产品未因此改变；保留该FAILED。修前负控两轮均316/63，无编译错误或测试异常，不把预期失败写成产品通过。原组合编译读未提交工作树，只证明当时源码；合入后另从干净main `e273d49f`完整编译526源、63资源、18引用，0错误103警告，独占临时编译输出已清。[轻量回执](evidence-drop-sharing-20261117/main-final-build.json)。

独立静核确认两条产品修复和投影调用链：1186只有Drain执行客户端Finish，主机未ACK终态重发循环仍保留；1187组合确实接入真实物化/分享/收据与原生被动入包方法。未覆盖部分补弹后异常、异常生成后的物化owner退回等路径，不凭罕见假设扩guard。两个PR均由Gitea正常合入；票面正文和短评论已更新并关闭，保2/3与实机未验。最初合并1188误用PUT得到405、改POST成功；1189首次POST暂拒，回读open后重试成功，不改失败为通过。

## 已读调用范围与后续

| 范围 | 已核事实 / 尚需处理 |
|---|---|
| 原生丢枪、投枪、主动/被动丢弃 | 对照Gun.DropGun/ThrowGun/HandleThrownGunGrounded、PlayerController.ForceDropGun/DropActiveItem/DropPassiveItem、GunInventory.RemoveGunFromInventory及PlayerItem/PassiveItem。正常CeaseAttack先出库存；测试ForceThrowGun直调可仍持有，不拿夹具回收现象当正常复制漏洞 |
| 地面登记、托管、ACK、撤回与售卖 | ObserveLocalDrop→GroundedLocalDrop→HandlePickupDrop/Ack/Retract，原生OnGrounded和SellCell顺序；#973销售坑/主机出售已修。撤回时seenDropKeys删除及CJ只存原drop包的恢复交互还在独立查证，尚未证明正常触发，不新建无修复票 |
| F共享、owner、重放 | 核Sharing、WorldLoot、Rainbow、Pedestal和Identity/World路由。公开定义先到、旧私有定义迟到不回退owner；终态先到不重建。选中基座/商店手动F不共享是现有专题明确边界，暂不当缺陷改变 |
| 领取与状态 | PickupState/Acquisition及NPC交易/枪魂接线；保1178新物原生弹药与生命处理。#1187补此前物化与领取分离夹具遗漏的组合路径 |
| 延迟终态与恢复 | #1186统一预算，保false失败/未来钥匙重试、Clear同局保留及Reset新局清空。领取完成后持久化失败沿既有主机重发终态→completed分支补ACK，不新增自主ACK队列 |
| 展示与键位 | 已读PickupHighlight/Sources/DropInfo相关方法；V/F与原生丢枪拦截一致性仍在查，不按相似命名删函数 |
| 无效分配 / 退役 | #1192：PublishPickupDefinition先编码再筛接收者，私人主机份额和无人在线份额周期构包却零发送，已建票修惰性构包。TickPendingDropRetracts仍每tick复制空表，后续窄核。反射夹具仍调用RegisterHostPickup，CaptureCore仍用于恢复，均不删除 |
| 传送器库存/丢弃状态 | #1190普通缓存两阶段恢复重复反序列化后按引用登记两次；#1191离局未清host carry登记可跨新局消费，已建票隔离修复中。不能仅跳过反序列化而漏正常地面领取/持有者接管。个人缓存已有来源分流不等于普通缓存正确 |
| 恢复退役候选 | RestoreFallbackGun无产品调用，测试脚本尚有提取名/桩；需同时核测试消费与原说明再删除，不凭无调用搜索直接移除 |

实现、命令执行、独立静态核验分开。所有静态/离线结果仅对应具名路径，不代表Unity、Steam、异地四人、整局或性能实测；未用WINDOW，N/T不适用。未修改local、正式插件、游戏资源、存档配置或.codegraph。
