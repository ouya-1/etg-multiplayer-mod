#requires -Version 7.0
[CmdletBinding()]
param([switch]$InitializeLegacySnapshot)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$history = Join-Path $root 'docs/history'
$archive = Join-Path $history 'root-status'
$ledger = 'local/sync-implementation-20261009-084000'
$utf8 = [Text.UTF8Encoding]::new($false)

function Write-GeneratedDocument([string]$Path, [string[]]$Lines) {
    [IO.File]::WriteAllText($Path, (($Lines -join "`n") + "`n"), $utf8)
}

function Get-DocumentGroup([string]$Path) {
    switch -Regex ($Path) {
        'root-status/' { return '根目录旧进度原件' }
        'steam|network|transport|r1[0-3]-' { return '网络与 Steam' }
        'npc|shrine|shop|pickup|sharing|reward|currency|transaction|pedestal' {
            return 'NPC、奖励与事务'
        }
        'boss|gull|dragun|lich|meduzi|bashellisk|demon|wall-|priest|beam|trail|projectile|visual|death|corpse|vfx' {
            return '战斗、Boss 与可见效果'
        }
        'lobby|foyer|hud|menu|scoreboard|portrait|ui-|promo' { return '大厅、界面与宣传资料' }
        'fullrun|abbey|fireplace|floor|rescue|revival|room|environment|goop|water|barrel|goal-handoff|native-batch|r\d+-batch' {
            return '原生流程、世界与故障回归'
        }
        'perf|stutter|clock|budget|latency|scheduler' { return '性能、时钟与预算' }
        'audit|sync-|protocol|r\d+-candidate|source|freeze|storage|cleanup' {
            return '同步审计、候选与发布'
        }
        'feature|execution|goal|status|progress|readme' { return '早期总览、需求与阶段进度' }
        default { return '专题研究与操作参考' }
    }
}

function Get-HistoryLink([string]$Path) {
    $relative = [IO.Path]::GetRelativePath($history, (Join-Path $root $Path)).Replace('\', '/')
    return (($relative.Split('/') | ForEach-Object { [uri]::EscapeDataString($_) }) -join '/')
}

if ($InitializeLegacySnapshot) {
    $snapshotPath = Join-Path $history 'requirements-20261008.md'
    if (Test-Path -LiteralPath $snapshotPath) {
        throw '历史需求快照已存在；不得覆盖冻结快照。'
    }
    $audit = Get-Content -LiteralPath (Join-Path $root 'tests/goal-audit.json') -Raw | ConvertFrom-Json
    if ($audit.reviewDate -ne '2026-10-08') {
        throw '输入已不是 2026-10-08 审核；拒绝伪造历史快照。'
    }
    $oldGoal = [IO.File]::ReadAllText((Join-Path $archive 'GOAL.md'))
    $rows = @([regex]::Matches($oldGoal,
        '(?m)^- \[([ xX])\] \*\*((?:LOG\d{4}|SAFE|WORLD|VIS|NPC|PERF|NET|END|FINAL)-\d{2})([^\r\n]*)'))
    $ids = @($rows | ForEach-Object { $_.Groups[2].Value })
    if ($rows.Count -ne 83 -or ($ids -join ',') -cne ($audit.tasks.id -join ',')) {
        throw '旧 GOAL 与机器清单的 83 个编号或顺序不匹配。'
    }
    $stateNames = @{
        ACCEPTED = '历史已接受'
        IMPLEMENTED_REGRESSION_PENDING = '当时已实现、待回归'
        PARTIAL = '当时部分覆盖'
        EVIDENCE_GAP = '当时存在证据缺口'
        STOPPED = '已停止研究，不作为测试前置'
    }
    $snapshot = [Collections.Generic.List[string]]::new()
    $snapshot.AddRange([string[]]@(
        '# 旧 83 项需求逐条快照',
        '',
        '审核日期：2026-10-08，绑定 protocol 115。这里只保留原编号、名称与原关闭状态。',
        '这是数周项目中的一份历史审核，不是 V47 / protocol 131 的重新验收。',
        '不得把开放状态直接解释成当前没有实现，也不得把历史接受扩大为整个机制终验。',
        '',
        ('- 原审核 DLL：`' + $audit.reviewedProductHash + '`。'),
        '- 状态：16 已接受、16 已实现待回归、36 部分覆盖、14 证据缺口、1 停止研究。',
        '- [原机器记录、证据路径和下一检查](../../tests/goal-audit.json)。',
        '- [原 GOAL 全文](root-status/GOAL.md)。',
        '- [完整验收细则](root-status/GOAL_HISTORY_2026-10-06_before_priority_cleanup.md)。',
        '- 后续 V1-V47 的增量须交叉核对[当前项目状态](../current/PROJECT_STATUS.md)。',
        '',
        '| 编号 | 原需求名称 | 当时审核状态 |',
        '| --- | --- | --- |'
    ))
    for ($i = 0; $i -lt $rows.Count; $i++) {
        $tail = $rows[$i].Groups[3].Value.Trim()
        $title = if ($tail.StartsWith('**')) {
            $tail.Substring(2).TrimStart(' ', '：', ':')
        } else {
            ($tail -split '\*\*', 2)[0].TrimStart(' ', '：', ':')
        }
        $title = $title.TrimEnd('。').Replace('|', '\|')
        $snapshot.Add('| `' + $ids[$i] + '` | ' + $title + ' | ' +
            $stateNames[$audit.tasks[$i].implementation] + ' |')
    }
    Write-GeneratedDocument $snapshotPath $snapshot.ToArray()
    $goal = @(
        '# 完整目标与兼容任务索引',
        '',
        '当前完整目标见 [后续 Goal](docs/current/NEXT_GOAL.md)，实际基线见',
        '[当前项目状态](docs/current/PROJECT_STATUS.md)。V47 是最近一批增量，不是项目起点。',
        '',
        '## 完整范围',
        '',
        '实现并验收全部玩家可见机制与效果同步，包含此前全部需求、普通/隐藏/特殊路线、',
        'Boss 与特殊敌人、NPC/经济事务、独立探索、复活与门禁、恢复、统计/结局、',
        '音频/视觉、真实四端故障组合及当前构建默认后端性能。八组和任何单次发布都不是缩减范围的依据。',
        '',
        '## 83 项历史审核索引',
        '',
        '以下保留旧机器门禁依赖的编号、顺序及复选框。状态来源是 2026-10-08 / protocol 115，',
        '共 16 已接受、67 开放（含停止研究的 SAFE-01），不是 protocol 131 的全项新验收。',
        '原范围和验收细则继续保留；更新时须按匹配证据同步机器清单和 Gitea，不能仅改哈希过门。',
        '历史明确接受的项目不因缺少扩展回归而重新挂起；停止隔离研究不等于隔离已证明。',
        '',
        '- [原 GOAL 与全部阶段记录](docs/history/root-status/GOAL.md)',
        '- [配套完整细则](GOAL_HISTORY_2026-10-06_before_priority_cleanup.md)',
        '- [逐条中文历史审核表](docs/history/requirements-20261008.md)',
        '- [原机器审核及证据](tests/goal-audit.json)',
        '',
        '### 原编号和关闭状态',
        ''
    ) + @($rows | ForEach-Object { $_.Value.TrimEnd("`r") })
    Write-GeneratedDocument (Join-Path $root 'GOAL.md') $goal
}

$paths = @(Get-ChildItem -LiteralPath (Join-Path $root 'docs') -Recurse -File |
    Where-Object {
        $_.Extension -in '.md', '.txt' -and
        $_.FullName -notlike '*\docs\current\*' -and
        ($_.FullName -notlike '*\docs\history\*' -or $_.FullName -like '*\docs\history\root-status\*') -and
        $_.FullName -ne (Join-Path $root 'docs/README.md')
    }) + @(Get-ChildItem -LiteralPath $root -File -Filter '*.md' |
        Where-Object { $_.Name -notmatch '^(README|AGENTS|GOAL|PROGRESS|PROJECT_STATUS|GOAL_HISTORY.*)\.md$' })
$records = @($paths | Sort-Object FullName | ForEach-Object {
    $relative = [IO.Path]::GetRelativePath($root, $_.FullName).Replace('\', '/')
    $heading = Get-Content -LiteralPath $_.FullName -TotalCount 40 |
        Where-Object { $_ -match '^#\s+\S' } | Select-Object -First 1
    $title = if ($heading) { $heading -replace '^#\s+', '' } else { $_.BaseName }
    $dateMatch = [regex]::Match($_.Name, '20\d{2}[-_]?\d{2}[-_]?\d{2}')
    [pscustomobject]@{
        path = $relative
        title = $title
        group = Get-DocumentGroup $relative
        namedDate = $dateMatch.Value
        sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
        bytes = $_.Length
        authority = '历史或专题原件；必须核对绑定版本及后续记录，不作为当前状态入口'
    }
})
$index = [Collections.Generic.List[string]]::new()
$index.AddRange([string[]]@(
    '# 历史进度与专题目录',
    '',
    '本目录保留数周来的实现、验收、失败和研究记录。文件名日期和旧文中的“当前”不建立今天的权威性。',
    '查最新状态先读 [当前项目状态](../current/PROJECT_STATUS.md)。',
    '历史原件不统一改写，因此其中可能有旧版本号、旧待办或更早的关闭数量。',
    '',
    '## 按阶段进入',
    '',
    '| 阶段 | 入口 |',
    '| --- | --- |',
    '| 9 月早中旬：基础联机与大量玩法 | [旧 README](root-status/README.md)、[旧进度](root-status/PROGRESS.md)、[旧状态](root-status/PROJECT_STATUS.md) |',
    '| 9 月 22 日：旧范围功能交付 | [功能清单](../feature-completion-2026-09-22.md) |',
    '| 9 月 23-26 日：Boss、前厅、菜单与恢复 | [旧阶段总览](../GOAL_PROGRESS_2026-09-25.md) |',
    '| 9 月 27-30 日：Steam 与真实反馈 | [功能分析](../feature-analysis-20260929/挺进地牢联机Mod功能与特色分析.md)、[Sockets](../STEAMNET_SOCKETS_2026-09-29.md) |',
    '| 10 月 1-8 日：原生流程和 83 项审核 | [逐条需求快照](requirements-20261008.md)、[原 GOAL](root-status/GOAL.md) |',
    '| 10 月 9-11 日：V1-V47 增量 | [实现台账](../../local/sync-implementation-20261009-084000/)、[V47](../../local/sync-implementation-20261009-084000/checkpoint-v47.md) |',
    '',
    '## 归档与恢复',
    '',
    '根目录旧版文档的原字节、路径和 SHA256 见 [归档清单](root-status/archive-manifest.json)。',
    '旧文内部相对链接仍以原仓库根目录解释；路径依赖的历史重放须在新 scratch 恢复原件。',
    '五份 GOAL_HISTORY 根目录副本仍是既有测试冻结输入，不删除或改写。',
    '大型 build/local 原始数据仍保存在本机，Git 不是完整工作区备份。',
    '',
    '## 全部历史文档',
    '',
    "共 $($records.Count) 份历史/专题文本。分类是检索辅助，不代表验收状态。",
    '完整哈希目录见 [catalog.json](catalog.json)。'
))
foreach ($group in ($records | Group-Object group | Sort-Object Name)) {
    $index.Add('')
    $index.Add('### ' + $group.Name)
    $index.Add('')
    foreach ($record in $group.Group) {
        $label = ($record.path -replace '^docs/', '').Replace('[', '\[').Replace(']', '\]')
        $title = $record.title.Replace("`r", ' ').Replace("`n", ' ')
        $index.Add('- [' + $label + '](' + (Get-HistoryLink $record.path) + ')：' + $title)
    }
}
$index.AddRange([string[]]@('', '## 增量台账索引', '',
    '候选、失败与未合入提案仍按原标识保留。存在 V46 文件不等于 V46 已接受；',
    '脚本与轻量 JSON 也保存在该目录，完整审计重放还需要本地冻结依赖。', ''))
Get-ChildItem -LiteralPath (Join-Path $root $ledger) -File |
    Where-Object { $_.Name -match '^(checkpoint-v\d+\.md|matrix-v\d+\.json|goal-continuation-.*\.txt|v47-release-closeout-.*\.md)$' } |
    Sort-Object Name | ForEach-Object {
        $index.Add('- [' + $_.Name + '](' + (Get-HistoryLink "$ledger/$($_.Name)") + ')')
    }
Write-GeneratedDocument (Join-Path $history 'INDEX.md') $index.ToArray()
$catalog = [ordered]@{
    schemaVersion = 1
    generated = (Get-Date).ToString('o')
    scope = '历史文本原件检索目录；不赋予当前验收状态'
    documents = $records
}
[IO.File]::WriteAllText((Join-Path $history 'catalog.json'),
    (($catalog | ConvertTo-Json -Depth 6) + "`n"), $utf8)
Write-Output "PASS: 已编入 $($records.Count) 份历史/专题文本；原件未修改。"
