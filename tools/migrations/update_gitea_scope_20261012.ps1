#requires -Version 7.0
[CmdletBinding()]
param([switch]$Publish)

$ErrorActionPreference = 'Stop'
$api = Join-Path $PSScriptRoot '../gitea_api.ps1'
$site = 'http://192.168.5.4:51873/admin/etg-multiplayer-mod'
$archive = "$site/src/commit/f57ff66de9e827a2a2ef5c0863ce9c5c8d4667fd"
$current = "$site/src/branch/main/docs/current"
$shared = "`n`n当前入口：[项目状态]($current/PROJECT_STATUS.md)、[接续目标]($current/NEXT_GOAL.md)、[协作规则]($current/GITEA_WORKFLOW.md)。每项更新记录提交、源绑定测试和未覆盖范围。"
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
旧 59/59 只表示当时范围；历史测试不冒充当前 p131 全项终验。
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
用户已明确后续从 V47 继续，旧审核不再作为开发任务表或完成率分母，也不要求逐项重开。

[历史逐条表]($archive/docs/history/requirements-20261008.md)、
[历史完整细则]($archive/GOAL_HISTORY_2026-10-06_before_priority_cleanup.md)、
[固定兼容测试输入]($site/src/branch/main/tests/fixtures/legacy-goal-20261008/README.md)。
21 份必要输入仅供旧审核和覆盖率测试，原编号、字节和关闭状态仍受验证。

历史用户已接受结论不无故重开；隔离研究已停止，隔离仍未证明。
关闭本 Issue 只代表快照和边界整理完成，不代表产品整体终验。
"@
    },
    @{
        number = 4; state = 'open'
        title = '完整目标：从 V47 继续实现并验收全部可见同步'
        body = @"
从 V47 或其后合法已接受增量继续，实现并验收全部玩家可见机制与效果同步。
此前已实现能力与已接受结论继续有效。九月和十月初旧计划已退役，不恢复旧待办；
83 项只作为兼容测试输入，不是当前任务表或范围分母。

主线不缩减为一次所有权修复、八组首轮、Boss Rush 或一个 Release。
根据当前源码与机制缺口，覆盖普通/隐藏/特殊路线、战斗/Boss/NPC/经济、
独立探索、恢复/门禁、统计/结局、音频/视觉和性能。
严格区分源码存在、离线契约、同机多进程、真实 Steam 与真实异地四端证据。

优先复核 #5 未合入所有权候选，再推进 #6-13 当前八组、#14 全量机制清单及 #15 终验。
仅整体范围获得充分当前证据，或用户明确修订范围后，才关闭本 Issue。
V47 已结束的一次性部署授权不能复用；大型旧输出按用户授权退役不降低产品验收标准。
"@
    },
    @{
        number = 14; state = 'open'
        title = '范围清单：V47 后全量可见机制与证据分母'
        body = @"
全量可见机制分母仍未知，需要从当前代码、原生机制、可见效果和 V47 缺口建立清单。
连通具体代码通道、离线/原生/真实网络证据、当前身份及未覆盖范围。
九月和十月初旧计划已经退役，不以恢复旧 83 项为前置条件。

644550、379556、1353035、86358、168862 属于不同观察/关系/覆盖/未决口径，
可能重叠，不是机制总数或完成率。旧 59/59、83 项与八组也不是同一分母。
未分类项和保守剩余项不能靠少量样本、一个 Release 或文件计数消失。
旧大审计输出已按用户授权清理；需要新明细时以当前输入重新生成，不改写历史 manifest。
"@
    },
    @{
        number = 15; state = 'open'
        title = '终验矩阵：当前原生路线、真实四端、Steam 与性能'
        body = @"
按 V47 后当前全可见同步目标，覆盖 Mainline、Abbey、Boss Rush、隐藏/特殊路线、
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
        $result = & $api -Method PATCH -ApiPath "repos/admin/etg-multiplayer-mod/issues/$($issue.number)" -Body $body
        if ($result.number -ne $issue.number -or $result.title -cne $body.title -or
            $result.body -cne $body.body -or $result.state -cne $body.state) {
            throw "Issue #$($issue.number) 回读不一致。"
        }
    }
    [pscustomobject]@{ issue = $issue.number; title = $body.title; published = [bool]$Publish }
}

$milestone = @{
    title = 'V47 后全部可见同步终验（持续）'
    description = '从 V47 或后续合法增量继续，按当前代码和机制缺口完成全可见同步。九月及十月初计划已退役；八组、单项修复和阶段发布不能缩减整体范围。'
    state = 'open'
}
if ($Publish) {
    $result = & $api -Method PATCH -ApiPath 'repos/admin/etg-multiplayer-mod/milestones/3' -Body $milestone
    if ($result.title -cne $milestone.title -or $result.description -cne $milestone.description -or
        $result.state -cne 'open') { throw '里程碑回读不一致。' }
}
[pscustomobject]@{ milestone = 3; title = $milestone.title; published = [bool]$Publish }
