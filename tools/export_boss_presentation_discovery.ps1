#requires -Version 7.0
[CmdletBinding()]
param(
    [switch]$WriteArtifacts,
    [switch]$Publish
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$stem = 'docs/current/boss-presentation-discovery-20261016'
$specPath = Join-Path $root ($stem + '.json')
$markdownPath = Join-Path $root ($stem + '.md')
$identityPath = Join-Path $root ($stem + '-identity.json')
$issuesPath = Join-Path $root ($stem + '-issues.json')
$repoApi = 'repos/admin/etg-multiplayer-mod'
$repoUrl = 'http://192.168.5.4:51873/admin/etg-multiplayer-mod'
$api = Join-Path $root 'tools/gitea_api.ps1'
$spec = Get-Content -LiteralPath $specPath -Raw | ConvertFrom-Json -AsHashtable
$specSha = (Get-FileHash -LiteralPath $specPath -Algorithm SHA256).Hash
$exporterSha = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash
$utf8 = [Text.UTF8Encoding]::new($false)

function Copy-Data($Value) {
    return ConvertFrom-Json -InputObject (ConvertTo-Json -InputObject $Value -Depth 40) -AsHashtable
}

function Get-TextSha([string]$Text) {
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($utf8.GetBytes($Text)))
}

function Merge-Phases($Base, $Overrides) {
    $result = Copy-Data $Base
    if ($null -eq $Overrides) { return $result }
    foreach ($phase in $Overrides.Keys) {
        if ($phase -cnotin $spec.phase_order) { throw "Unknown phase: $phase" }
        foreach ($key in $Overrides[$phase].Keys) {
            if ($key -ceq 'sources') {
                $result[$phase].sources = @($result[$phase].sources + $Overrides[$phase].sources |
                    Select-Object -Unique)
            }
            elseif ($key -cin $spec.facet_order) {
                $result[$phase][$key] = Copy-Data $Overrides[$phase][$key]
            }
            else { throw "Unknown facet: $phase/$key" }
        }
    }
    return $result
}

$caseMatrices = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
$variantIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$sourceRefs = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$testPaths = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$resolved = [Collections.Generic.List[object]]::new()
$counts = [ordered]@{ A = 0; C = 0; U = 0; N = 0 }

foreach ($channel in $spec.channels.Values) {
    foreach ($reference in $channel.refs) { [void]$sourceRefs.Add($reference) }
    foreach ($path in $channel.tests) { [void]$testPaths.Add($path) }
}
foreach ($case in $spec.cases) {
    if ($caseMatrices.ContainsKey($case.id)) { throw "Duplicate case: $($case.id)" }
    $base = $spec.defaults.actor
    if ($case.Contains('base_case')) {
        if (!$caseMatrices.ContainsKey($case.base_case)) { throw "Unresolved base: $($case.base_case)" }
        $base = $caseMatrices[$case.base_case]
    }
    $matrix = Merge-Phases $base $case.phases
    $caseMatrices.Add($case.id, $matrix)
    $variants = [Collections.Generic.List[object]]::new()
    foreach ($variant in $case.variants) {
        if (!$variantIds.Add($variant.id)) { throw "Duplicate variant: $($variant.id)" }
        $variantMatrix = Copy-Data $matrix
        if ($variant.Contains('matrix_base')) {
            if (!$spec.defaults.Contains($variant.matrix_base)) { throw 'Unknown variant matrix_base' }
            $variantMatrix = Copy-Data $spec.defaults[$variant.matrix_base]
        }
        if ($variant.Contains('entry_from')) {
            if ($variant.entry_from -cnotin $spec.phase_order) { throw 'Invalid entry_from' }
            $variantMatrix.entry = Copy-Data $variantMatrix[$variant.entry_from]
            $variantMatrix.entry.body[3] = '进入该形态，承接转阶段：' + $variantMatrix.entry.body[3]
        }
        $variantMatrix = Merge-Phases $variantMatrix $variant.phases
        if ($variantMatrix.Count -ne 5) { throw 'Matrix requires five phases' }
        foreach ($phase in $spec.phase_order) {
            $row = $variantMatrix[$phase]
            if ($row.Count -ne 7) { throw "Matrix requires six facets and sources: $($variant.id)/$phase" }
            foreach ($reference in $row.sources) { [void]$sourceRefs.Add($reference) }
            foreach ($facet in $spec.facet_order) {
                $cell = $row[$facet]
                if ($cell.Count -ne 4 -or !$spec.applicability.Contains($cell[0]) -or
                    !$spec.implementation.Contains($cell[2]) -or [string]::IsNullOrWhiteSpace($cell[3])) {
                    throw "Invalid cell: $($variant.id)/$phase/$facet"
                }
                foreach ($channelId in $cell[1]) {
                    if (!$spec.channels.Contains($channelId)) { throw "Unknown channel: $channelId" }
                }
                if ($cell[0] -ceq 'A' -and $row.sources.Count -eq 0) {
                    throw "Applicable cell has no native reference: $($variant.id)/$phase/$facet"
                }
                $counts[$cell[0]]++
            }
        }
        $variants.Add([ordered]@{ id = $variant.id; name = $variant.name; matrix = $variantMatrix })
    }
    $resolved.Add([ordered]@{ definition = $case; variants = $variants.ToArray() })
}

function Read-Identities {
    $paths = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
    foreach ($reference in $sourceRefs) {
        if ($reference -cnotmatch '^((?:src|decompiled)/[^:]+\.cs):([1-9][0-9]*)$') {
            throw "Invalid source reference: $reference"
        }
        $path = $Matches[1]
        $line = [int]$Matches[2]
        if (!$paths.ContainsKey($path)) {
            $absolute = Join-Path $root $path
            $item = Get-Item -LiteralPath $absolute
            $paths.Add($path, [ordered]@{
                path = $path
                kind = $(if ($path.StartsWith('decompiled/', [StringComparison]::Ordinal)) { 'native_decompiled' } else { 'mod' })
                bytes = $item.Length
                sha256 = (Get-FileHash -LiteralPath $absolute -Algorithm SHA256).Hash
                line_count = [IO.File]::ReadAllLines($absolute).Length
                referenced_lines = [Collections.Generic.List[int]]::new()
            })
        }
        if ($line -gt $paths[$path].line_count) { throw "Reference outside file: $reference" }
        if (!$paths[$path].referenced_lines.Contains($line)) { $paths[$path].referenced_lines.Add($line) }
    }
    foreach ($path in $testPaths) {
        $absolute = Join-Path $root $path
        $item = Get-Item -LiteralPath $absolute
        $paths.Add($path, [ordered]@{
            path = $path; kind = 'existing_test_not_executed'; bytes = $item.Length
            sha256 = (Get-FileHash -LiteralPath $absolute -Algorithm SHA256).Hash
            line_count = [IO.File]::ReadAllLines($absolute).Length
            referenced_lines = @()
        })
    }
    $records = @($paths.Values | Sort-Object -Property path)
    foreach ($record in $records) { $record.referenced_lines = @($record.referenced_lines | Sort-Object) }
    return ,$records
}

$identities = Read-Identities
$identityText = ConvertTo-Json -InputObject $identities -Depth 8 -Compress
$identityDigest = Get-TextSha $identityText
$head = (& git -C $root rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot read HEAD' }
$srcTree = (& git -C $root rev-parse HEAD:src).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot read product tree' }
$srcChanges = @(& git -C $root status --porcelain -- src)
if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect source worktree' }

function Format-Refs($References) {
    if ($References.Count -eq 0) { return '本条尚未确认原生来源；保持 U，不按 N/A 排除。' }
    return ($References | ForEach-Object { '`' + $_ + '`' }) -join '；'
}

function Format-Case($Entry) {
    $case = $Entry.definition
    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add('## ' + $case.name)
    $lines.Add('')
    $lines.Add('条目：`' + $case.id + '`。路线：' + $case.route + '。')
    $lines.Add('')
    $lines.Add('资源绑定：' + $case.binding)
    $lines.Add('')
    $lines.Add($case.notes)
    $lines.Add('')
    $related = @($spec.parents + $case.related_issues | Select-Object -Unique)
    $lines.Add('关联：' + (($related | ForEach-Object { '#' + $_ }) -join '、') +
        '。这些是引用关系，不是给 #23/#25 新增阻塞依赖。')
    $used = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($variant in $Entry.variants) {
        $lines.Add('')
        $lines.Add('### ' + $variant.id + ' / ' + $variant.name)
        $lines.Add('')
        $lines.Add('独立测试 ID：`boss-presentation/' + $variant.id + '`；`planned_not_implemented`。')
        $lines.Add('')
        $lines.Add('| 阶段 | ' + ($spec.facet_names -join ' | ') + ' |')
        $lines.Add('| --- | --- | --- | --- | --- | --- | --- |')
        for ($index = 0; $index -lt 5; $index++) {
            $phase = $spec.phase_order[$index]
            $row = $variant.matrix[$phase]
            $cells = foreach ($facet in $spec.facet_order) {
                $cell = $row[$facet]
                foreach ($channelId in $cell[1]) { [void]$used.Add($channelId) }
                $route = if ($cell[1].Count -eq 0) { '未确认专属通道' } else { $cell[1] -join '+' }
                ('**{0}/{1}** `{2}` {3}' -f $cell[0], $cell[2], $route, $cell[3]).Replace('|', '\|')
            }
            $lines.Add('| ' + $spec.phase_names[$index] + ' N' + ($index + 1) + ' | ' +
                ($cells -join ' | ') + ' |')
        }
        $lines.Add('')
        $lines.Add('原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。')
        for ($index = 0; $index -lt 5; $index++) {
            $lines.Add('- N' + ($index + 1) + '：' + (Format-Refs $variant.matrix[$spec.phase_order[$index]].sources))
        }
    }
    $lines.Add('')
    $lines.Add('### 相关实现')
    foreach ($channelId in ($used | Sort-Object)) {
        $channel = $spec.channels[$channelId]
        $lines.Add('')
        $lines.Add('- `' + $channelId + '` ' + $channel.name + '：' + $channel.boundary +
            ' 来源：' + (Format-Refs $channel.refs))
        if ($channel.tests.Count -gt 0) {
            $lines.Add('  已有测试线索（未运行）：' +
                (($channel.tests | ForEach-Object { '`' + $_ + '`' }) -join '、') + '。')
        }
    }
    return $lines -join "`n"
}

$legend = @'
单元格 `适用性/实现 通道`：A=所引原生分支适用，C=条件适用/资源待核，U=未确定，N=有理由的不适用；
P=已有相关实现但本格未完整验收，U=尚未确认完整接线，R=仅路线/房间/结算相关，N=无独立实现要求。
通道 ID 见本票“相关实现”。有通道不等于该生产者已经接入；根身体之外的独立对象不能由身体快照代证。
每格继承下面的证据分层，原生来源 N1-N5 与所在形态对应。
'@
$evidence = @'
### 证据分层

| 源码 | 资源装配 | 离线 | 同机原生 | Steam | 异地四端 | 性能 |
| --- | --- | --- | --- | --- | --- | --- |
| 本轮人工核读；U 格仍未定 | 本轮未核运行时 Prefab/FSM/资源 | 本轮未跑；列出已有测试线索 | 本轮未跑，未取得本格完整当前回执 | 未跑 | 未跑 | 未测 |

不撤销旧有界接受，不把旧代表性回归自动提升为本格通过；本票不是已复现的统一缺陷报告。
原生源码是本机反编译文本，未提交其内容；字段默认值不是资源实值，目录不是全游戏穷举。
'@
$acceptance = "### 独立验收`n`n" +
    (($spec.acceptance | ForEach-Object { '- ' + $_ }) -join "`n")

$issueRows = [Collections.Generic.List[object]]::new()
if (Test-Path -LiteralPath $issuesPath) {
    $prior = Get-Content -LiteralPath $issuesPath -Raw | ConvertFrom-Json -AsHashtable
    foreach ($row in $prior.issues) { $issueRows.Add($row) }
}
if ($Publish) {
    $allIssues = [Collections.Generic.List[object]]::new()
    for ($page = 1; ; $page++) {
        $rawBatch = & $api -ApiPath "$repoApi/issues?state=all&limit=50&page=$page"
        $batch = @($rawBatch)
        foreach ($item in $batch) { $allIssues.Add($item) }
        if ($batch.Count -lt 50) { break }
    }
    $issueRows.Clear()
    foreach ($entry in $resolved) {
        $case = $entry.definition
        $marker = '<!-- boss-presentation-discovery:' + $case.id + ' -->'
        $title = '[Boss表现] ' + $case.name
        $body = $marker + "`n" + (Format-Case $entry) + "`n`n" + $legend + "`n`n" +
            $evidence + "`n`n基线：``$($spec.baseline)``；引用集合 SHA256：``$identityDigest``。`n`n" +
            "[矩阵与身份入口]($repoUrl/src/branch/main/$stem.md)。" +
            "只探索/建票，不改产品或测试，不运行游戏、不派工，不调整当前弹幕主线优先级。`n`n" + $acceptance
        $found = @($allIssues | Where-Object { $_.body -and $_.body.Contains($marker) })
        if ($found.Count -gt 1) { throw "Duplicate remote marker: $($case.id)" }
        if ($found.Count -eq 0) {
            $issue = & $api -Method POST -ApiPath "$repoApi/issues" -Body @{
                title = $title; body = $body; milestone = 3; labels = @(5, 6)
            }
        }
        else {
            $issue = $found[0]
            if ($issue.body -cne $body -or $issue.title -cne $title) {
                throw "Existing issue differs; inspect instead of overwriting: #$($issue.number)"
            }
        }
        $readback = & $api -ApiPath "$repoApi/issues/$($issue.number)"
        if ($readback.body -cne $body -or $readback.title -cne $title -or $readback.state -cne 'open' -or
            $readback.milestone.id -ne 3 -or 5 -notin $readback.labels.id -or 6 -notin $readback.labels.id) {
            throw "Remote verification failed: #$($issue.number)"
        }
        $issueRows.Add([ordered]@{
            case_id = $case.id; number = $readback.number; url = $readback.html_url
            title = $readback.title; state = $readback.state
            body_sha256 = Get-TextSha $readback.body
            readback_at = [DateTimeOffset]::Now.ToString('o')
        })
        Write-Host ("Verified #{0}: {1}" -f $readback.number, $case.id)
    }
}

$afterText = ConvertTo-Json -InputObject (Read-Identities) -Depth 8 -Compress
if ($identityText -cne $afterText) { throw 'Referenced inputs changed during export; do not claim a stable snapshot' }
$summary = [ordered]@{
    result = 'METADATA_ONLY'; case_count = $resolved.Count; variant_count = $variantIds.Count
    matrix_cell_count = $variantIds.Count * 30; applicability_cells = $counts
    referenced_files = $identities.Count; unique_source_references = $sourceRefs.Count
    source_identity_digest = $identityDigest; published_issue_count = $issueRows.Count
    product_tests_run = $false; native_run = $false; performance_measured = $false
    close_eligible = $false; coverage_percentage = $null
}

if ($WriteArtifacts -or $Publish) {
    foreach ($output in @($markdownPath, $identityPath, $issuesPath)) {
        if ((Test-Path -LiteralPath $output) -and
            ((Get-Item -LiteralPath $output).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Refuse linked output: $output"
        }
    }
    $identity = [ordered]@{
        schema = 1; discovery_id = $spec.discovery_id
        captured_at = [DateTimeOffset]::Now.ToString('o')
        discovery_baseline = $spec.baseline; head_at_export = $head; head_src_tree = $srcTree
        specification_sha256 = $specSha; exporter_sha256 = $exporterSha
        src_worktree_changes_at_export = $srcChanges
        source_identity_digest = $identityDigest
        digest_definition = 'SHA256 of UTF-8 compact JSON of the sorted referenced_files records; not the full product/DLL digest.'
        input_stable_during_export = $true
        boundary = 'Referenced text identities and line bounds only; no Unity, resources, native methods, build or game execution.'
        referenced_files = $identities; metadata_validation = $summary
        cleanup = [ordered]@{ temporary_test_bytes_before = 0; temporary_test_bytes_after = 0
            deleted_bytes = 0; scope = 'No test outputs/runtime copies/caches created; only these retained exploration artifacts.' }
    }
    [IO.File]::WriteAllText($identityPath, (ConvertTo-Json -InputObject $identity -Depth 12) + "`n", $utf8)
    $receipts = [ordered]@{
        schema = 1; discovery_id = $spec.discovery_id; issues = $issueRows.ToArray()
        note = 'Issue readback is metadata verification, not gameplay acceptance. No assignees or dependency changes.'
    }
    [IO.File]::WriteAllText($issuesPath, (ConvertTo-Json -InputObject $receipts -Depth 8) + "`n", $utf8)
    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add('# Boss 全生命周期表现探索（2026-10-16）')
    $lines.Add('')
    $lines.Add('这是独立探索快照，不是新的实时项目状态入口。只读产品与反编译源码，新增文档/Issue；没有构建、测试、游戏启动、部署或工作者操作。')
    $lines.Add('')
    $lines.Add('开工基线：`' + $spec.baseline + '`；导出时 HEAD：`' + $head + '`。当前产品 g137/protocol132 的候选身份仅引用现有状态文档，本轮未加载或重新验收该 DLL。')
    $lines.Add('')
    $lines.Add(('本批 {0} 个票项、{1} 个形态/路线选择器、{2} 个显式矩阵单元格；数量是探索目录，不是完成率或全游戏分母。' -f
        $summary.case_count, $summary.variant_count, $summary.matrix_cell_count))
    $lines.Add('')
    $lines.Add('[结构化目录](' + (Split-Path -Leaf $specPath) + ')；[引用行号/SHA256及检查回执](' +
        (Split-Path -Leaf $identityPath) + ')；[Issue 回读](' + (Split-Path -Leaf $issuesPath) + ')。')
    $lines.Add('')
    $lines.Add('## 阅读方式')
    $lines.Add('')
    $lines.Add($legend)
    $lines.Add('')
    $lines.Add('JSON 以 actor 默认项、base_case 和显式覆盖减少重复；本文件已展开每一形态的全部 5×6 格。entry_from 表示进入后续形态承接转阶段，不重播首次 Boss 卡。转阶段格记录该形态参与的转换；与入场引用同一事件不代表原生重复运行。matrix_base 用于不继承 Boss 演出的关联对象。')
    $lines.Add('')
    $lines.Add($evidence)
    $lines.Add('')
    $lines.Add('## 关键边界')
    $lines.Add('')
    $lines.Add('- 0x70 是 Boss 状态/入场表现，不是整个 Boss 演出快照；0xAD 是有限白名单，0xAC 仅 Bashellisk 节段。')
    $lines.Add('- 0xAF 流式死亡绑定普通 DraGunDeathController + DragunCracktonMap，不能推广到高级枪龙或全部 Boss。')
    $lines.Add('- 编排音频只捕获四种动画 callsite，不是任意 PostEvent；脚本直发、专曲和循环停止须按来源核对。')
    $lines.Add('- Punchout 与邪教徒决斗不是 AIActor Boss；过去目的地支持与 END_TIMES Ark 团队结算替代要分开记录。')
    $lines.Add('- 旧王、Phantom Blockner、Shadow Magician、Ser Manuel 的部分身份/FSM 尚缺资源证明，明确保留，不拿相似 Boss 代证。')
    $lines.Add('- 不修改另一会话正在维护的 PROJECT_STATUS、NEXT_GOAL、弹幕台账和测试；导航通过本文件及 #13/#14 的探索评论提供。')
    $lines.Add('')
    $lines.Add('## Issue 索引')
    $lines.Add('')
    $lines.Add('| 条目 | 路线 | 选择器数 | Issue |')
    $lines.Add('| --- | --- | --- | --- |')
    foreach ($entry in $resolved) {
        $case = $entry.definition
        $receipt = @($issueRows | Where-Object { $_.case_id -ceq $case.id })
        $link = if ($receipt.Count -eq 1) { '[#' + $receipt[0].number + '](' + $receipt[0].url + ')' } else { '尚未发布' }
        $lines.Add('| `' + $case.id + '` ' + $case.name + ' | ' + $case.route + ' | ' + $entry.variants.Count + ' | ' + $link + ' |')
    }
    $lines.Add('')
    $lines.Add($acceptance)
    foreach ($entry in $resolved) {
        $lines.Add('')
        $lines.Add((Format-Case $entry))
    }
    $lines.Add('')
    $lines.Add('## 未确定分母')
    foreach ($item in $spec.unresolved_roster) { $lines.Add('- ' + $item) }
    $lines.Add('')
    $lines.Add('## 历史与清理')
    foreach ($item in $spec.history) { $lines.Add('- ' + $item) }
    $lines.Add('- 本轮临时测试输出、运行副本、缓存均未生成：0B -> 0B，无删除。保留本目录探索输入、展开矩阵、身份和 Issue 回读供独立选点；不清理另一会话产物或旧 BLOCKED。')
    [IO.File]::WriteAllText($markdownPath, ($lines -join "`n") + "`n", $utf8)
}

$summary | ConvertTo-Json -Depth 5
