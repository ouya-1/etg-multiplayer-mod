#requires -Version 7.0
[CmdletBinding()]
param([switch]$Publish)

$ErrorActionPreference = 'Stop'
if (-not $Publish) { throw '这是 V47 首次迁移脚本。确认范围后用 -Publish 执行，不用于日常同步。' }
$project = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (Test-Path -LiteralPath (Join-Path $project 'docs/current/gitea-tracking-import.json')) {
    throw 'V47 首次导入已经完成。旧计划已退役，禁止重跑导入；请修改现有 Issue。'
}
$api = Join-Path $project 'tools/gitea_api.ps1'
$prefix = 'repos/admin/etg-multiplayer-mod'
$web = 'http://192.168.5.4:51873/admin/etg-multiplayer-mod'
$source = "$web/src/branch/main"
$repo = & $api -ApiPath $prefix
if (-not $repo.private -or $repo.full_name -ne 'admin/etg-multiplayer-mod') {
    throw '不是预期的私有项目仓库。'
}
$labels = @(& $api -ApiPath "$prefix/labels?limit=100")
$labelIds = @{}
foreach ($entry in @(
    @('历史记录', '6E7781'), @('完整目标', 'B42318'), @('未合入候选', 'BF8700'),
    @('部分覆盖', 'D97706'), @('待验收', '0969DA'), @('证据与范围', '0E8A6F'),
    @('原生与四端', '8250DF')
)) {
    $item = $labels | Where-Object name -eq $entry[0] | Select-Object -First 1
    if (-not $item) {
        $item = & $api -Method POST -ApiPath "$prefix/labels" -Body @{name=$entry[0]; color=$entry[1]}
    }
    $labelIds[$entry[0]] = [long]$item.id
}
$milestones = @(& $api -ApiPath "$prefix/milestones?state=all&limit=100")
$milestoneIds = @{}
$newMilestones = @{}
foreach ($entry in @(
    @('历史进展归档（至 2026-10-11）', '关闭仅表示进度记录迁移完成，不表示历史记录中的所有需求已经验收。'),
    @('V47 已接受增量（protocol 131）', '冻结的有界增量已经接受、部署并打包；不等于全同步目标完成，也不补造发布 DLL 的实机验收。'),
    @('全部同步机制终验（持续）', '继承数周全部原要求；八组、单次修复或阶段发布不能缩减范围。')
)) {
    $item = $milestones | Where-Object title -eq $entry[0] | Select-Object -First 1
    if (-not $item) {
        $item = & $api -Method POST -ApiPath "$prefix/milestones" -Body @{title=$entry[0]; description=$entry[1]}
        $newMilestones[$entry[0]] = $true
    }
    $milestoneIds[$entry[0]] = [long]$item.id
}
$historical = '历史进展归档（至 2026-10-11）'
$accepted = 'V47 已接受增量（protocol 131）'
$active = '全部同步机制终验（持续）'
$specs = @(
    @{
        title='历史记录：数周基础实现与阶段交付已归档'
        labels=@('历史记录'); milestone=$historical; closed=$true
        body=@"
## 记录范围
保留 V1 以前已经实施的四人会话、UDP/Steam、大厅和原生前厅、独立探索、玩家/敌人战斗、
Boss 部件与生命周期、个人奖励/共享收入、环境/Goop、神龛/NPC/特殊路线、倒地救援、
重连/主机检查点、HUD/统计/结算以及多轮本机测试和真实 Steam 反馈。

入口：[全部历史目录]($source/docs/history/INDEX.md)、[整体分析]($source/docs/current/PROJECT_STATUS.md)、
[旧版根文档与哈希]($source/docs/history/root-status/archive-manifest.json)。

9 月旧清单 59/59 只对应当时的范围；旧测试和用户接受保留，不伪装为当前构建全项终验。
关闭这个记录 Issue 仅表示已完成归档，不关闭记录内的剩余机制要求。
"@
    },
    @{
        title='历史记录：83 项原要求、16 项接受与停止研究边界'
        labels=@('历史记录','证据与范围'); milestone=$historical; closed=$true
        body=@"
完整保留 2026-10-08 / protocol 115 的 83 个原编号和细则。
当时为 16 已接受、16 已实现待回归、36 部分覆盖、14 证据缺口、1 停止研究。
67 开放不是当前有 67 个未实现功能；后续 V1-V47 增量需逐项交叉映射。

[逐条中文表]($source/docs/history/requirements-20261008.md)、
[机器记录]($source/tests/goal-audit.json)、
[原完整细则]($source/GOAL_HISTORY_2026-10-06_before_priority_cleanup.md)。

历史用户已接受项目不得无故重开；SAFE-01 停止隔离研究，不作为测试前置，
也不表示隔离已经证明。关闭本 Issue 只代表快照入库。
"@
    },
    @{
        title='验收记录：V1-V47 增量与 V47 部署发行边界'
        labels=@('历史记录','证据与范围'); milestone=$accepted; closed=$true
        body=@"
V1-V47 是最近的增量，不是整个项目。当前接受基线 V47 的前驱是 V45，
V46 只有候选/失败记录；没有已合入 V48。287 个当前 C# 源码与 V47 manifest 全部匹配。

[V47 检查点]($source/local/sync-implementation-20261009-084000/checkpoint-v47.md)、
[发布收口]($source/local/sync-implementation-20261009-084000/v47-release-closeout-20261011-2130.md)。
v0.9.6 / protocol 131；发布包保持原字节，不重新编译。
审计 DLL 与发布 DLL 只在 63 个已有 PNG 资源及允许的元数据上有区别，
但发布 DLL 没有新增独立实机验收。当前审计 DLL 的三层 HostRestartWorld 有有界证据。

八组仍开放、全量语义分母未定、terminal acceptance=0，不能据此说此前功能为零，
也不能把大量断言换算为整体完成率。
"@
    },
    @{
        title='完整目标：实现并验收全部玩家可见机制与效果同步'
        labels=@('完整目标','证据与范围'); milestone=$active; closed=$false
        body=@"
继承数周全部原需求，不缩减为重启、八组首轮、所有权修复、Boss Rush 或一个 Release。
[新接续目标]($source/docs/current/NEXT_GOAL.md)、
[当前进度]($source/docs/current/PROJECT_STATUS.md)、
[原 83 项]($source/docs/history/requirements-20261008.md)。

验收必须区分源码存在、离线契约、同机多进程、真实 Steam、真实异地四端；
对普通/隐藏/特殊路线、战斗/NPC/经济、独立探索、恢复/门禁、统计/结局、音频/视觉和性能
逐项维护当前身份的证据与未覆盖范围。仅所有要求满足或用户明确修订范围后才关闭本 Issue。
"@
    },
    @{
        title='优先候选：原生弹丸所有权转移后退休旧玩家生产租约'
        labels=@('未合入候选','待验收'); milestone=$active; closed=$false
        body=@"
尚未合入。原生 Owner/Shooter 改变但弹丸仍活着时，旧玩家生产租约可能继续存在。
[完整提案、前后对照和限制]($source/local/sync-implementation-20261009-084000/pi-shot-next-20261011-190935-083/REPORT.md)。

同一套 95 检查：现行 15 失败，提案 0；8 个编译变异被杀死。
这只证明离线候选范围，旧 87/8 是更早规模。必须先在最新源身份上复核，
做最小实现、回归和匹配原生测试，再更新协议/构建/部署判断，不直接套用旧 DLL。
原生池化、采样间离开又返回、敌人通道衔接、换层/恢复/网络仍待验证。
"@
    },
    @{
        title='同步组：权威事件与终端闭环（authority-events）'
        labels=@('部分覆盖','待验收'); milestone=$active; closed=$false
        body='当前为 partial-regression。保留已实现的主机世界/敌人裁决和各通道闭环；继续按真实机制核对投递、去重、作用域、原生副作用和终端回执，不用通用 ACK 或结构断言代替全部权威语义。'
    },
    @{
        title='同步组：恢复命名空间与生命周期（recovery-namespace）'
        labels=@('待验收'); milestone=$active; closed=$false
        body='当前为 implemented-representative-regression。恢复代次、旧包拒收、断线回收、客户端恢复和主机楼层检查点已有实现；继续验证真实楼层世界恢复、跨代迟到、席位/实体租约与组合故障。V47 三层 HostRestartWorld 不是所有恢复流程验收。'
    },
    @{
        title='同步组：时钟、预算与默认后端性能（clock-and-budget）'
        labels=@('待验收'); milestone=$active; closed=$false
        body='当前为 implemented-representative-regression。FrameWorkGovernor、收发/创建预算、消息年龄和可靠积压治理已有实现。完成最新候选默认图形后端、真实负载与冻结 ABBA 比较；旧协议、glcore、裁剪视野或仅编译结果不能替代当前性能验收。'
    },
    @{
        title='同步组：Goop 全量原生语义（goop-authority）'
        labels=@('部分覆盖','待验收'); milestone=$active; closed=$false
        body='当前为 partial-implementation。已有 Goop 基线、分片、补发和原生适配，保留原水桶/灭火等用户接受。继续建立类型/操作/所有者/电火交互/清理/恢复及迟到组合的全量机制映射，不把 33 个控制断言当成全部 Goop 已关闭。'
    },
    @{
        title='同步组：NPC、奖励与事务结果（transaction-result）'
        labels=@('待验收'); milestone=$active; closed=$false
        body='当前为 implemented-representative-regression。个人奖励/分享、货币、环境、神龛/NPC 与幂等账本已有大量实现。继续验证服务模式、失败/拒绝/重复/迟到、库存和原生奖励副作用，覆盖旧 NPC-01..13 和所有特殊分支；不把结果已接收当成机制已完成。'
    },
    @{
        title='同步组：展示租约与迟到清理（lease-aware-visual）'
        labels=@('待验收'); milestone=$active; closed=$false
        body='当前为 implemented-representative-regression。继续覆盖对象池复用、重绑定、所有权转移、墓碑与旧包对玩家弹幕/光束/拖尾及其他副本的生命周期。优先所有权候选只是其中一个子问题，不能代替本组完整关闭。'
    },
    @{
        title='同步组：合法就绪与真实换层（floor-readiness）'
        labels=@('待验收','原生与四端'); milestone=$active; closed=$false
        body='当前为 implemented-coordinator-reviewed-offline。原生前厅集合、Boss/电梯门禁和换层屏障已有实现。继续验证合法 readiness、真实原生操作、断流/重启/重连/丢包组合；不得强制 readiness、强开门或用测试注入伪造接受。'
    },
    @{
        title='同步组：独立拥有者、同伴与复合表现（owned-presentation）'
        labels=@('部分覆盖','待验收'); milestone=$active; closed=$false
        body='当前为 partial-regression。同伴、orbital、Phantom、音频、粒子/复合特效与特殊拥有者需要完整覆盖。已有展示实现与代表性控制保留；SourceItem 为空研究、全音频机制和独立所有者清单仍不能宣称终验。'
    },
    @{
        title='范围清单：全量语义分母与旧要求逐项映射'
        labels=@('完整目标','证据与范围'); milestone=$active; closed=$false
        body=@"
全量语义分母仍未知。644550、379556、1353035、86358、168862 是不同观察/关系/覆盖/未决计数，
可能重叠，不是机制总数或完成率。旧 59/59、83 项和最新八组也不是同一分母。
需要把原要求、可见机制/效果、具体代码通道、离线/原生/真实网络证据和剩余缺口逐项连通。
未分类项与保守剩余项不能靠样本断言、一个 Release 或文件计数消失。
"@
    },
    @{
        title='终验矩阵：完整原生路线、真实四端、Steam 与性能'
        labels=@('待验收','原生与四端'); milestone=$active; closed=$false
        body=@"
覆盖 Mainline、Abbey、Boss Rush 及原要求中的隐藏/特殊路线、Boss、NPC、复活/共享、
客户端致死、Boss 出口、统计/结局、恢复故障和当前默认后端性能。
保留旧本机四开/弱网成功与真实 Steam 用户反馈；不能说 Steam 从未使用过。
实验 Sockets 的 App480 双账号桥测试不等于当前默认 LegacyP2P 的四人游戏终验。

protocol115 的 Boss Rush 在 Dragun 处因战斗机器人倒地失败，属于旧构建失败证据，
不冒充 p131 新复现；当前三层 HostRestartWorld 也不是全流程胜利。
需要源绑定、真实动作/存活、默认 D3D11、冻结 ABBA 及完整网络拓扑证据。
按既有存档豁免授权测试，不恢复隔离研究，识图交给 OMP；不能制造通过。
"@
    }
)
$existing = @(& $api -ApiPath "$prefix/issues?state=all&type=issues&limit=100")
$records = @()
foreach ($spec in $specs) {
    $item = $existing | Where-Object title -eq $spec.title | Select-Object -First 1
    if (-not $item) {
        $body = $spec.body + "`n`n共同依据：[V47 当前状态]($source/docs/current/PROJECT_STATUS.md)；" +
            "[协作规则]($source/docs/current/GITEA_WORKFLOW.md)。后续更新须记录提交、源绑定测试、失败与未覆盖范围。"
        $item = & $api -Method POST -ApiPath "$prefix/issues" -Body @{
            title=$spec.title; body=$body
            labels=@($spec.labels | ForEach-Object { $labelIds[$_] })
            milestone=$milestoneIds[$spec.milestone]
        }
        if ($spec.closed) {
            $item = & $api -Method PATCH -ApiPath "$prefix/issues/$($item.number)" -Body @{state='closed'}
        }
    }
    $records += [pscustomobject]@{
        number=$item.number; title=$item.title; url=$item.html_url
        state=$item.state; milestone=$spec.milestone
    }
}
foreach ($name in @($historical, $accepted)) {
    if ($newMilestones[$name]) {
        $null = & $api -Method PATCH -ApiPath "$prefix/milestones/$($milestoneIds[$name])" -Body @{state='closed'}
    }
}
$receipt = [ordered]@{
    schemaVersion=1; imported=(Get-Date).ToString('o'); repository=$web
    note='首次导入的追踪快照；当前状态以 Gitea 实时 Issue 为准，不反写历史验收。'
    issues=$records; milestones=$milestoneIds
}
[IO.File]::WriteAllText((Join-Path $project 'docs/current/gitea-tracking-import.json'),
    (($receipt | ConvertTo-Json -Depth 8) + "`n"), [Text.UTF8Encoding]::new($false))
$records | Select-Object number,state,title
