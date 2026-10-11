#requires -Version 7.0
[CmdletBinding()]
param([switch]$Publish)

$ErrorActionPreference = 'Stop'
$api = Join-Path $PSScriptRoot '../gitea_api.ps1'
$site = 'http://192.168.5.4:51873/admin/etg-multiplayer-mod'
$archive = "$site/src/commit/f57ff66de9e827a2a2ef5c0863ce9c5c8d4667fd"
$current = "$site/src/branch/main/docs/current"
$shared = "`n`n当前入口：[项目状态]($current/PROJECT_STATUS.md)、[通用 Goal]($current/NEXT_GOAL.md)、[协作规则]($current/GITEA_WORKFLOW.md)。"
$shared += "`n每个新会话主动读取 Gitea 最新提交、开放 Issue、相关评论、里程碑与发行记录，列表逐页读完；读取 origin/main 的当前文档并核对本地差异、源码与接受证据，不固定从某个旧版本或候选重新开始。"
$shared += "`n每个小任务更新中文进度、提交号、源绑定测试与未覆盖项；审核明确路径后提交推送并核对远端。已完成的工作不因旧快照重做，NAS 不可用时明确标记读取受阻或 UNSYNCED。"
$shared += "`n每轮测试结束立即按[存储规则]($current/STORAGE_CLEANUP.md)清理，记录前后容量与必要保留项；失败不自动全量保留，受执行策略阻止时如实记录，不绕过限制。"
$issues = @(
    @{
        number = 1; state = 'closed'
        title = '历史记录：数周基础实现与阶段交付'
        body = @"
V1 以前已经建立四人会话、UDP/Steam、大厅与原生前厅、独立探索、战斗/Boss、
个人奖励与共享收入、世界/Goop、神龛/NPC、救援、重连/主机检查点和 HUD/结算。
这些已实现能力和已接受结论继续有效。

九月及十月初旧计划已由用户退役，不从旧文的开放状态重新建立当前待办。
旧 59/59 只表示当时范围；历史测试不冒充后续构建的全项终验。
关闭本记录只代表历史整理完成。

[不可变历史快照]($archive)、[原根文档身份]($archive/docs/history/root-status/archive-manifest.json)、
[当前历史检索入口]($site/src/branch/main/docs/history/INDEX.md)。
旧文从本地和当前分支实际删除，原字节通过 Git 历史检索。
"@
    },
    @{
        number = 2; state = 'closed'
        title = '历史记录：旧 83 项审核快照，非当前待办'
        body = @"
这是 2026-10-08 / protocol 115 的历史审核：83 项中，16 已接受、16 已实现待回归、
36 部分覆盖、14 证据缺口、1 停止研究。当时 67 开放不表示当前仍有 67 项未实现。
2026-10-12 整理时用户明确从 V47 向后继续；以后接续点以最新合法基线为准。
旧审核不再作为开发任务表或完成率分母，也不要求逐项重开。

[历史逐条表]($archive/docs/history/requirements-20261008.md)、
[历史完整细则]($archive/GOAL_HISTORY_2026-10-06_before_priority_cleanup.md)、
[固定兼容测试输入]($site/src/branch/main/tests/fixtures/legacy-goal-20261008/README.md)。
21 份必要输入仅供旧审核和覆盖率测试，原编号、字节和关闭状态仍受验证。

历史用户已接受结论不无故重开；隔离研究已停止，隔离仍未证明。
关闭本 Issue 只代表快照和边界整理完成，不代表产品整体终验。
"@
    },
    @{
        number = 3; state = 'closed'
        title = '历史验收记录：V1-V47 增量与 V47 部署发行边界'
        body = @"
本 Issue 是截至 2026-10-12 整理时的历史验收记录，不随新会话重新定义当前版本。
当时最近接受基线为 V47，前驱是 V45，V46 只有候选/失败记录，尚无已接受 V48。
287 个产品 C# 源码与 V47 manifest 全部匹配；V1-V47 不是整个项目的全部历史。

[不可变 V47 检查点]($archive/local/sync-implementation-20261009-084000/checkpoint-v47.md)、
[不可变发布收口]($archive/local/sync-implementation-20261009-084000/v47-release-closeout-20261011-2130.md)。
v0.9.6 / protocol 131；已发布测试包保持原字节。
审计 DLL 与发布 DLL 的规范化逻辑一致，差异限于 63 个已有 PNG 资源及允许的元数据；
发布 DLL 没有新增独立实机验收。审计 DLL 的三层 HostRestartWorld 只是有界证据。

迁移时八组仍开放、全量语义分母未定、terminal acceptance=0；
这不表示此前功能为零，也不能将断言数量换算成整体完成率。
关闭本 Issue 只保留这次已接受增量与发行边界。后续版本与剩余任务以实时 Gitea 为准。
"@
    },
    @{
        number = 4; state = 'open'
        title = '完整目标：持续实现并验收全部玩家可见同步'
        body = @"
从 Gitea 进度、源绑定证据与本地实际源码共同核实的最新合法基线继续，
实现并验收全部玩家可见机制与效果同步。2026-10-12 整理时基线是 V47，
但本 Issue 和通用 Goal 不固定要求未来会话从 V47 重新开始。
此前已实现能力与已接受结论继续有效。九月和十月初旧计划已退役，不恢复旧待办；
83 项只作为兼容测试输入，不是当前任务表或范围分母。

主线不缩减为一次所有权修复、八组首轮、Boss Rush 或一个 Release。
根据当前源码与机制缺口，覆盖普通/隐藏/特殊路线、战斗/Boss/NPC/经济、
独立探索、恢复/门禁、统计/结局、音频/视觉和性能。
严格区分源码存在、离线契约、同机多进程、真实 Steam 与真实异地四端证据。

每次先阅读本 Issue、相关评论和全部开放任务，确认进行中的工作与实际下一步。
本次整理时 #5 所有权候选尚未合入，可优先复核；以后若已完成或被新证据替代，不重复执行。
#6-13 管理八组当前缺口，#14 建立全量机制清单，#15 管理完整终验。
仅整体范围获得充分当前证据，或用户明确修订范围后，才关闭本 Issue。
已结束的一次性部署授权不能复用；大型旧输出退役不降低产品验收标准。
"@
    },
    @{
        number = 5; state = 'open'
        title = '优先候选：原生弹丸所有权转移后的旧玩家生产租约'
        body = @"
2026-10-12 整理时：候选尚未合入。原生 Owner/Shooter 改变但弹丸仍存活时，
旧玩家生产租约可能继续存在。后续先核对本 Issue 的更新和最新源码，不能直接套用旧 patch 或 DLL。

[提案、前后对照与限制]($site/src/branch/main/local/sync-implementation-20261009-084000/pi-shot-next-20261011-190935-083/REPORT.md)。
报告中的同一套 95 检查：当时现行 15 失败、提案 0 失败，8 个编译变异被杀死。
旧 87/8 是更早的测试规模；上述结果只证明离线候选范围，不是已合入或实机通过。

剩余工作：在最新源身份复核反例，完成最小实现与回归/变异/审查，
并验证原生池化、采样间离开又返回、敌人通道衔接、换层、恢复和网络行为。
根据实际改动判断协议、构建与部署需求，执行当前有效授权，不复用旧授权。
只有相应接受条件成立才关闭；若新基线已经解决，应附当前证据说明，不重复修复。
完成本项仍不能代替 #11 展示租约组或 #4 全量同步终验。
"@
    },
    @{
        number = 6; state = 'open'
        title = '同步组：权威事件与终端闭环（authority-events）'
        body = @"
2026-10-12 整理时状态：部分回归（partial-regression），不是未实现整个权威系统。
保留已有主机世界/敌人裁决和各通道闭环，按最新源码继续补齐真实机制覆盖。

剩余验收：原生生产者/所有权、事件投递与去重、作用域、取消/恢复、
原生副作用和最终结果回执。通用 ACK 或结构断言不能代替每种机制的权威语义。
通过 #14 的当前机制清单说明已覆盖和未覆盖项，并将所需原生/网络场景纳入 #15。
绑定实际提交与输入完成本组接受条件才关闭，不因少量代表性控制通过直接结束。
"@
    },
    @{
        number = 7; state = 'open'
        title = '同步组：恢复命名空间与生命周期（recovery-namespace）'
        body = @"
2026-10-12 整理时状态：已实现并有代表性回归（implemented-representative-regression）。
已有恢复代次、旧包拒收、断线回收、客户端恢复和主机楼层检查点。
主机恢复的既有边界是楼层续局，不宣称任意崩溃房间还原。

剩余验收：实例/世界/连接代次交叉组合、过期身份拒绝、席位与实体租约、
跨代迟到、分区、换层、重入和恢复对账。V47 三层 HostRestartWorld 是历史有界证据，
不替代最新基线的全部恢复流程验证。
结合 #14 的机制清单与 #15 的真实故障组合，记录源绑定结果和剩余边界后判断关闭。
"@
    },
    @{
        number = 8; state = 'open'
        title = '同步组：时钟、预算与默认后端性能（clock-and-budget）'
        body = @"
2026-10-12 整理时状态：已实现并有代表性回归（implemented-representative-regression）。
FrameWorkGovernor、收发/创建预算、消息年龄和可靠积压治理已有实现。

剩余验收：最新合法构建的时钟、预算、弱网、真实负载、长局及四端组合，
使用当前规定的默认图形后端与冻结 ABBA 比较，并与 #15 的网络拓扑对应。
旧协议、glcore、裁剪视野、仅编译或预算代码存在不能替代当前性能验收。
保留比较输入、轻量结果和活跃问题的最小证据，不能以清理为由抹去失败结论。
"@
    },
    @{
        number = 9; state = 'open'
        title = '同步组：Goop 全量原生语义（goop-authority）'
        body = @"
2026-10-12 整理时状态：部分实现（partial-implementation）。
已有 Goop 基线、分片、补发和原生适配，历史水桶/灭火等用户接受继续有效。

剩余验收：类型、操作、来源/所有者、点火/灭火、持续与接触伤害、
电火交互、清理、世界回收、恢复及迟到消息的完整生命周期。
通过 #14 连接具体机制、通道与证据，再验证所需原生与真实网络场景。
有 Goop 通道或 33 个控制断言不代表全组完成，也不把旧报告缺口直接当作当前新复现。
"@
    },
    @{
        number = 10; state = 'open'
        title = '同步组：NPC、奖励与事务结果（transaction-result）'
        body = @"
2026-10-12 整理时状态：已实现并有代表性回归（implemented-representative-regression）。
个人奖励/分享、货币、环境、神龛/NPC 与幂等账本已有大量实现。
经济的共享收入与个人支出边界，以及普通个人装备的既定抽取规则，不因不同结果就判为缺陷。

剩余验收：当前代码涉及的全部 NPC/交互服务模式与特殊分支，
实际付款人、原生结果、唯一授权、失败/拒绝/重复/迟到、库存变化和恢复。
结果包已收到或普通掉落通过，不能替代原生奖励副作用与事务闭环。
以 #14 当前机制清单确定范围，不重新挂起九月或十月初 NPC 旧任务表；
所需原生路线与故障组合纳入 #15，源绑定验收成立后判断关闭。
"@
    },
    @{
        number = 11; state = 'open'
        title = '同步组：展示租约与迟到清理（lease-aware-visual）'
        body = @"
2026-10-12 整理时状态：已实现并有代表性回归（implemented-representative-regression）。
继续核验对象池复用、重绑定、所有权转移、墓碑与旧包对玩家弹幕、
光束、拖尾和其他副本生命周期的影响。

#5 是本次整理时尚未合入的子候选；以后根据其实时状态接续，
不能每个新会话重复执行，也不能用该子候选关闭代替本组完整验收。
将原生生命周期、换层/恢复和网络迟到组合连接 #14/#15，
在最新源身份上验证副本正确创建、续期和终止，保留未覆盖边界。
"@
    },
    @{
        number = 12; state = 'open'
        title = '同步组：合法就绪与真实换层（floor-readiness）'
        body = @"
2026-10-12 整理时状态：协调者已复核离线实现（implemented-coordinator-reviewed-offline）。
原生前厅集合、Boss/电梯门禁和换层屏障已有实现。

剩余验收：合法 readiness、真实原生操作、断流、重启、重连、
丢包和换层的组合时序。不能把离线实现状态写成完整原生终验。
不得强制 readiness、强开门、传送或以测试注入伪造接受；
必须从合法操作与真实结果建立源绑定证据，连接 #14 当前范围与 #15 验收矩阵。
"@
    },
    @{
        number = 13; state = 'open'
        title = '同步组：独立拥有者、同伴与复合表现（owned-presentation）'
        body = @"
2026-10-12 整理时状态：部分回归（partial-regression）。
已有展示实现与代表性控制，不是整个表现系统未实现。

剩余验收：同伴、orbital、Phantom、音频、粒子/复合特效及全部独立拥有者。
SourceItem 为空的研究、全音频机制和独立所有者清单仍未构成完整接受证据。
按 #14 的当前机制与拥有者分类核对原生生命周期、特殊路线、
Boss 附属演出和换层/恢复，相关真实场景进入 #15。
代表性画面、身体快照或旧演示视频不能替代全部可见效果验收。
"@
    },
    @{
        number = 14; state = 'open'
        title = '范围清单：全量可见机制与证据分母'
        body = @"
2026-10-12 整理时，全量可见机制分母仍未知。
从最新合法基线的代码、原生机制、可见效果和真实剩余缺口建立并维护清单，
不是固定重新扫描 V47，也不是恢复旧任务表。
连通具体代码通道、离线/原生/真实网络证据、当前身份及未覆盖范围。
九月和十月初旧计划已经退役，不以恢复旧 83 项为前置条件。

历史计数 644550、379556、1353035、86358、168862 属于不同观察/关系/覆盖/未决口径，
可能重叠，不是机制总数或完成率。旧 59/59、83 项与八组也不是同一分母。
未分类项和保守剩余项不能靠少量样本、一个 Release 或文件计数消失。
旧大审计输出已按用户授权清理；需要新明细时以当前输入重新生成，不改写历史 manifest。
"@
    },
    @{
        number = 15; state = 'open'
        title = '终验矩阵：当前原生路线、真实四端、Steam 与性能'
        body = @"
按最新合法基线和 #14 的全可见同步范围，覆盖 Mainline、Abbey、Boss Rush、隐藏/特殊路线、
Boss/NPC、复活/共享、客户端致死、出口、统计/结局、恢复故障与当前默认后端性能。
不从九月或十月初计划恢复待办；历史成功和用户接受继续有效，但不冒充当前构建终验。

项目已有本机四开、弱网成功和真实 Steam 用户反馈。
Sockets 的 App480 双账号桥实验不等于默认 LegacyP2P 四人游戏终验。
protocol115 Boss Rush 在 Dragun 处因机器人倒地失败是旧结论，不是 p131 新复现；
V47 三层 HostRestartWorld 也不是全流程胜利。

需要源绑定、真实动作/存活、默认 D3D11、冻结 ABBA 和完整网络拓扑证据。
按当前有效授权进行原生测试，识图交给 OMP，不制造通过。
隔离研究已停止，存档豁免不表示隔离成立，V47 一次性部署授权不能复用。
旧原始输出不再永久保存，必要输入重新生成，不能把缺输入的检查记为通过。
"@
    }
)

foreach ($issue in $issues) {
    $body = @{ title = $issue.title; state = $issue.state; body = $issue.body.Trim() + $shared }
    if ($Publish) {
        $null = & $api -Method PATCH -ApiPath "repos/admin/etg-multiplayer-mod/issues/$($issue.number)" -Body $body
        $result = & $api -ApiPath "repos/admin/etg-multiplayer-mod/issues/$($issue.number)"
        if ($result.number -ne $issue.number -or $result.title -cne $body.title -or
            $result.body -cne $body.body -or $result.state -cne $body.state) {
            throw "Issue #$($issue.number) 回读不一致。"
        }
    }
    [pscustomobject]@{ issue = $issue.number; title = $body.title; published = [bool]$Publish }
}

$milestone = @{
    title = '全部玩家可见同步终验（持续）'
    description = '从每次会话实际核验的最新合法基线继续，主动读取 Gitea 进度与评论，按当前代码和真实缺口完成全可见同步。九月及十月初计划已退役；八组、单项修复和阶段发布不能缩减整体范围。每轮测试结束清理必要保留项以外的产物并记录容量，受阻不绕过。'
    state = 'open'
}
if ($Publish) {
    $null = & $api -Method PATCH -ApiPath 'repos/admin/etg-multiplayer-mod/milestones/3' -Body $milestone
    $result = & $api -ApiPath 'repos/admin/etg-multiplayer-mod/milestones/3'
    if ($result.title -cne $milestone.title -or $result.description -cne $milestone.description -or
        $result.state -cne 'open') { throw '里程碑回读不一致。' }
}
[pscustomobject]@{ milestone = 3; title = $milestone.title; published = [bool]$Publish }
