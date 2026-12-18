#requires -Version 7.0
[CmdletBinding()]
param([switch]$Check, [switch]$InitializeLegacySnapshot)

$ErrorActionPreference = 'Stop'
if ($InitializeLegacySnapshot) {
    throw '旧计划已经退役；禁止重新生成根 GOAL 或 83 项当前任务。'
}
$root = Split-Path $PSScriptRoot -Parent
$history = Join-Path $root 'docs/history'
$catalog = Get-Content -LiteralPath (Join-Path $history 'catalog.json') -Raw | ConvertFrom-Json
if ($catalog.schemaVersion -ne 2 -or $catalog.archiveCommit -notmatch '^[0-9a-f]{40}$') {
    throw '需要 schemaVersion=2 的不可变 Git 历史恢复映射。'
}
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$fixtureCount = 0
foreach ($record in $catalog.records) {
    $relative = [string]$record.path
    if ([IO.Path]::IsPathRooted($relative) -or $relative.Contains('\') -or
        $relative.Split('/') -contains '..' -or -not $seen.Add($relative) -or
        $record.gitBlob -notmatch '^[0-9a-f]{40}$') {
        throw "非法或重复的历史路径：$relative"
    }
    $blob = & git -C $root rev-parse "$($catalog.archiveCommit):$relative"
    if ($LASTEXITCODE -ne 0 -or $blob -cne $record.gitBlob) {
        throw "历史 Git 原件不匹配：$relative"
    }
    if (Test-Path -LiteralPath (Join-Path $root $relative)) {
        throw "退役文件又出现在当前树：$relative"
    }
    if ($record.action -eq 'fixture') {
        $fixture = [string]$record.fixturePath
        if (-not $fixture.StartsWith('tests/fixtures/legacy-goal-20261008/',
                [StringComparison]::Ordinal) -or $fixture.Contains('\') -or
            $fixture.Split('/') -contains '..') {
            throw "非法 fixture 路径：$fixture"
        }
        # The immutable catalog records the historical identity; resolve its current copy only after validation.
        $fixture = 'etg-test-lab/' + $fixture.Substring('tests/'.Length)
        if (-not (Test-Path -LiteralPath (Join-Path $root $fixture) -PathType Leaf)) {
            throw "缺少兼容测试输入：$fixture"
        }
        $fixtureCount++
    } elseif ($record.action -ne 'git-history-only' -or $record.fixturePath) {
        throw "未知的退役处理类型：$relative"
    }
}
foreach ($relative in $catalog.retainedRawEvidence) {
    if (-not (Test-Path -LiteralPath (Join-Path $root $relative) -PathType Leaf)) {
        throw "缺少保留的测试输入：$relative"
    }
}
$indexPath = Join-Path $history 'INDEX.md'
& {
    $web = 'http://192.168.5.4:51873/admin/etg-multiplayer-mod'
    $review = "$web/src/commit/175326b6d40d255ad5cea6e037b2db7a182a98ab/docs/current"
    $lines = @(
        '# Git 历史入口',
        '',
        '当前开发从[当前 Goal](../current/NEXT_GOAL.md)指定的最新合法检查点继续。',
        '九月和十月初旧计划已退役，不恢复其待办，不在当前目录再存一套旧文档。',
        '',
        "历史迁移已删除 $($catalog.records.Count) 份旧计划、重复进度和专题文档。",
        "其中 $fixtureCount 份机器测试依赖仅保留为固定 fixture，不是当前任务。",
        '',
        '- [逐文件原路径与 Git 历史映射](catalog.json)；历史 SHA256 与字节数字段仅作记录，不参与当前判定；保留 Git 历史出处核对。',
        '- [父目录及 local 另 14 份旧文的 Git 历史映射](parent-retirement.json)。',
        ('- [删除前不可变提交](' + $web + '/src/commit/' + $catalog.archiveCommit + ')。'),
        '- [必要旧审核输入](../../etg-test-lab/fixtures/legacy-goal-20261008/README.md)。',
        '- [数周已有能力与当前缺口](../current/PROJECT_STATUS.md)。',
        "- [全项目审查前十六轮台账（175326b6）]($review/project-review-20261125.md)与[原验证记录]($review/evidence-project-review-20261125/verification.md)；当前摘要继续维护原路径，历史失败/验收/清理阻断不改写。",
        '- [V47 历史检查点](../../local/sync-implementation-20261009-084000/checkpoint-v47.md)，不是当前项目起点。',
        '',
        '只读查看旧文可用 `git show <archiveCommit>:<原路径>`，不检出覆盖当前工作区。',
        '源码注释中的旧文路径按该提交解释；旧“未完成”不等于今天仍未实现。',
        '父游戏目录旧文的历史去向和大型测试输出退役结果见',
        '[迁移记录](../current/MIGRATION_REPORT.md)。',
        '',
        '历史结论不改写；已退役的大型测试产物不保证原样重放。'
    )
    $expected = ($lines -join "`n") + "`n"
    if ($Check) {
        if (-not (Test-Path -LiteralPath $indexPath -PathType Leaf) -or
            [IO.File]::ReadAllText($indexPath) -cne $expected) {
            throw '历史导航内容过时；请运行 tools/update_document_index.ps1 后再次检查。'
        }
    } else {
        [IO.File]::WriteAllText($indexPath, $expected, [Text.UTF8Encoding]::new($false))
    }
}
Write-Output "PASS: $($catalog.records.Count) 份退役文档，$fixtureCount 份固定测试输入；恢复映射未改写。"
