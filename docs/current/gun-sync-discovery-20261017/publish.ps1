#requires -Version 7.0
[CmdletBinding()]
param(
    [switch]$Publish,
    [string]$ApprovePlanSha256
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$api = Join-Path $root 'tools/gitea_api.ps1'
$prefix = 'repos/admin/etg-multiplayer-mod'
$planPath = Join-Path $PSScriptRoot 'issue-plans.json'
$receiptPath = Join-Path $PSScriptRoot 'publish-receipt.json'
$plans = Get-Content -LiteralPath $planPath -Raw | ConvertFrom-Json -Depth 100
$planHash = (Get-FileHash -LiteralPath $planPath -Algorithm SHA256).Hash.ToLowerInvariant()

function Get-TextHash([string]$Text) {
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData(
        [Text.Encoding]::UTF8.GetBytes($Text))).ToLowerInvariant()
}
function Save-Json([string]$Name, $Value) {
    $text = ConvertTo-Json -InputObject $Value -Depth 100
    [IO.File]::WriteAllText((Join-Path $PSScriptRoot $Name), $text + "`n", [Text.UTF8Encoding]::new($false))
}
function Read-Issues {
    $all = [Collections.Generic.List[object]]::new()
    for ($pageNumber = 1; $pageNumber -le 30; $pageNumber++) {
        $page = & $api -ApiPath "$prefix/issues?state=all&type=issues&limit=50&page=$pageNumber"
        $count = 0
        foreach ($item in $page) {
            if ($null -eq $item.number) { throw 'Issue response lacks a number.' }
            $all.Add($item)
            $count++
        }
        if ($count -lt 50) { return $all.ToArray() }
    }
    throw 'Bounded issue pagination did not finish.'
}

$latest = Read-Issues
$latestMetadata = foreach ($item in $latest) {
    [ordered]@{
        number = $item.number
        title = $item.title
        state = $item.state
        updatedAt = $item.updated_at
        comments = $item.comments
        bodySha256 = Get-TextHash $item.body
        gunMarker = if ($item.body -match '<!-- gun-sync:([^ ]+) -->') { $Matches[1] } else { $null }
    }
}
$before = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'issues-before.json') -Raw |
    ConvertFrom-Json -Depth 100).issues
$changes = foreach ($item in $latest) {
    $old = $before | Where-Object number -eq $item.number | Select-Object -First 1
    if ($null -eq $old -or (Get-TextHash $old.body) -ne (Get-TextHash $item.body) -or $old.updated_at -ne $item.updated_at) {
        [ordered]@{ number = $item.number; title = $item.title; updatedAt = $item.updated_at; newIssue = ($null -eq $old) }
    }
}
$commentMetadata = [Collections.Generic.List[object]]::new()
$commentInputs = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'comments-before.json') -Raw |
    ConvertFrom-Json -Depth 100
$relatedNumbers = @($commentInputs.issue | Sort-Object -Unique)
foreach ($number in $relatedNumbers) {
    # This server returns all comments in one response; do not paginate this endpoint.
    $comments = & $api -ApiPath "$prefix/issues/$number/comments"
    foreach ($comment in $comments) {
        $commentMetadata.Add([ordered]@{
            issue = $number; id = $comment.id; createdAt = $comment.created_at
            updatedAt = $comment.updated_at; bodySha256 = Get-TextHash $comment.body
        })
    }
}
$review = [ordered]@{
    capturedAt = [DateTime]::UtcNow.ToString('o')
    planSha256 = $planHash
    issues = @($latestMetadata)
    changesSinceInitial = @($changes)
    relatedComments = $commentMetadata.ToArray()
    candidateCollisions = @(
        foreach ($p in $plans.issues) {
            foreach ($item in $latest) {
                if ($item.title -eq $p.title -or $item.body.Contains("<!-- gun-sync:$($p.key) -->")) {
                    [ordered]@{ key = $p.key; number = $item.number; title = $item.title }
                }
            }
        }
    )
}
Save-Json 'publication-review.json' $review
if (-not $Publish) {
    [pscustomobject]@{
        mode = 'READ_ONLY_REVIEW'
        issueCount = $latest.Count
        changes = @($changes).Count
        comments = $commentMetadata.Count
        candidateCollisions = $review.candidateCollisions.Count
        planSha256 = $planHash
    } | ConvertTo-Json -Depth 4
    return
}
if ($ApprovePlanSha256 -cne $planHash) { throw 'Exact reviewed plan SHA256 is required.' }
if (@($plans.issues).Count -ne 21) { throw 'Unexpected issue plan count.' }
foreach ($p in $plans.issues) {
    if ((Get-TextHash $p.body) -cne $p.bodySha256 -or -not $p.body.Contains('# 关闭条件') -or
        -not $p.body.Contains('planned_not_implemented') -or $p.nativeSamples -ne 0) {
        throw "Unreviewed or incomplete issue plan: $($p.key)"
    }
}
$receipt = [ordered]@{
    schema = 1
    discoveryId = $plans.discoveryId
    approvedPlanSha256 = $planHash
    startedAt = [DateTime]::UtcNow.ToString('o')
    issues = @()
    existingBodiesModified = @()
    indexComment = $null
    nativeSamples = 0
    commitOrPush = $false
}
if (Test-Path -LiteralPath $receiptPath) {
    $previous = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json -Depth 100
    if ($previous.approvedPlanSha256 -cne $planHash) { throw 'Existing receipt belongs to a different approved plan.' }
    $receipt.issues = @($previous.issues)
    $receipt.indexComment = $previous.indexComment
}
foreach ($p in $plans.issues) {
    $marker = "<!-- gun-sync:$($p.key) -->"
    $existing = @($latest | Where-Object { $_.body.Contains($marker) -or $_.title -eq $p.title })
    $entry = $receipt.issues | Where-Object key -eq $p.key | Select-Object -First 1
    if ($existing.Count -gt 1) { throw "Ambiguous existing issue: $($p.key)" }
    if ($existing.Count -eq 1) {
        $created = $existing[0]
        if (-not $created.body.Contains($marker) -or ($entry -and $entry.number -ne $created.number)) {
            throw "Issue collision requires review: $($p.key)"
        }
        if (-not $entry -and (Get-TextHash $created.body) -cne $p.bodySha256) {
            throw "Existing marker is not the approved content: $($p.key)"
        }
    } else {
        $created = & $api -Method POST -ApiPath "$prefix/issues" -Body @{
            title = $p.title; body = $p.body; milestone = [int]$p.milestone
        }
    }
    if ($null -eq $created.number) { throw "Create response lacks issue number: $($p.key)" }
    if (-not $entry) {
        $receipt.issues += [ordered]@{
            key = $p.key; number = $created.number; title = $created.title
            url = $created.html_url; createdAt = $created.created_at
            approvedBodySha256 = $p.bodySha256; readBack = $false
        }
    }
    Save-Json 'publish-receipt.json' $receipt
    Write-Output ("CREATED_OR_MATCHED {0} #{1}" -f $p.key, $created.number)
}

# Only this batch's newly created issue bodies may be linked and updated.
foreach ($p in $plans.issues) {
    $entry = $receipt.issues | Where-Object key -eq $p.key | Select-Object -First 1
    $finalBody = $p.body
    foreach ($link in $receipt.issues | Sort-Object { $_.key.Length } -Descending) {
        $finalBody = $finalBody.Replace("待建:$($link.key)", "#$($link.number)")
    }
    $finalHash = Get-TextHash $finalBody
    $current = & $api -ApiPath "$prefix/issues/$($entry.number)"
    $currentHash = Get-TextHash $current.body
    if ($currentHash -cne $p.bodySha256 -and $currentHash -cne $finalHash) {
        throw "Issue was changed outside this publication: #$($entry.number)"
    }
    if ($currentHash -cne $finalHash) {
        $null = & $api -Method PATCH -ApiPath "$prefix/issues/$($entry.number)" -Body @{ body = $finalBody }
    }
    $readBack = & $api -ApiPath "$prefix/issues/$($entry.number)"
    if ($readBack.title -cne $p.title -or (Get-TextHash $readBack.body) -cne $finalHash -or
        $readBack.state -ne 'open' -or $readBack.body.Contains('待建:')) {
        throw "Read-back validation failed: #$($entry.number)"
    }
    if ($entry -is [Collections.IDictionary]) {
        $entry['bodySha256'] = $finalHash
        $entry['readBack'] = $true
        $entry['readBackAt'] = [DateTime]::UtcNow.ToString('o')
    } else {
        $entry | Add-Member -NotePropertyName bodySha256 -NotePropertyValue $finalHash -Force
        $entry.readBack = $true
        $entry | Add-Member -NotePropertyName readBackAt -NotePropertyValue ([DateTime]::UtcNow.ToString('o')) -Force
    }
    Save-Json 'publish-receipt.json' $receipt
    Write-Output ("VERIFIED {0} #{1}" -f $p.key, $entry.number)
}
$indexMarker = "<!-- gun-sync-index:$($plans.discoveryId) -->"
$existingIndexComments = & $api -ApiPath "$prefix/issues/14/comments"
$indexMatches = @($existingIndexComments | Where-Object { $_.body.Contains($indexMarker) })
if ($indexMatches.Count -gt 1) { throw 'Duplicate discovery index comments.' }
if ($indexMatches.Count -eq 0) {
    $links = ($receipt.issues | ForEach-Object { "- #$($_.number)：$($_.title)" }) -join "`n"
    $indexBody = @"
$indexMarker
## 枪械与形态同步只读探索

本轮全库379个Gun、57类绑定控制器；逐枪/模块/控制器参数/形态有完整7×7矩阵。
本轮原生、网络、音画、性能样本均0，没有修复、构建、运行游戏、提交或推送。
源码基线 $($plans.baseline)，建票前核对后续提交只改文档；资源30包字节数/SHA256独立一致。

新票均含生命周期×表现层矩阵、原生/Mod来源、已有通道、具名独立小用例和明确关闭条件：
$links

已有ammo/clip/extra、胶带重建与恢复不报成“只有枪ID”；#22仅引用已有原生字段合同，不追加旧票关闭前置。
普通同伴/PlayerOrbital归#13；双持副枪、悬浮枪和枪侧独立VFX另票。Boss/小怪身体、枪/手挂点只交叉引用，既有正文没有改动。
Projectile/Beam生成后的运动/碰撞/命中特效交#23及具名票；不把新票变成弹幕会话的前置，也不提高#17优先级。

仍未证实：祝福/合法获取、同图集换形、胶水新ID合并、楼层/等级/击杀类型进化、耗尽奖励及部分定制控制器状态。
这些都有独立矩阵行，但没有凭“未广播字段”报成实机缺陷；不是全数已并入#22或已经通过。
N/A逐格注明无蓄力/无灯/无壳/无该阶段资源等理由；未发现枪专属BGM切曲，混音duck不是BGM。

本地覆盖表：docs/current/gun-sync-discovery-20261017/coverage.md；完整格为matrix.json。
本轮按用户要求不提交，以上本地文件不是已存在的远端仓库链接。新票正文已远端逐条回读。
测试运行副本/缓存0B→0B；保留探索输入身份、矩阵与发布回执，不清理其他会话文件。
"@
    $newComment = & $api -Method POST -ApiPath "$prefix/issues/14/comments" -Body @{ body = $indexBody }
    $receipt.indexComment = [ordered]@{ issue = 14; id = $newComment.id; url = $newComment.html_url; bodySha256 = Get-TextHash $indexBody }
} else {
    $receipt.indexComment = [ordered]@{ issue = 14; id = $indexMatches[0].id; url = $indexMatches[0].html_url
        bodySha256 = Get-TextHash $indexMatches[0].body }
}
$indexRead = & $api -ApiPath "$prefix/issues/14/comments"
$verifiedIndex = @($indexRead | Where-Object id -eq $receipt.indexComment.id)
if ($verifiedIndex.Count -ne 1 -or (Get-TextHash $verifiedIndex[0].body) -cne $receipt.indexComment.bodySha256) {
    throw 'Index comment read-back failed.'
}
$receipt['completedAt'] = [DateTime]::UtcNow.ToString('o')
$receipt['allIssuesReadBack'] = (@($receipt.issues | Where-Object { -not $_.readBack }).Count -eq 0)
Save-Json 'publish-receipt.json' $receipt
[pscustomobject]@{ status = 'PUBLISHED_AND_READ_BACK'; count = $receipt.issues.Count
    numbers = @($receipt.issues.number); indexComment = $receipt.indexComment.id } | ConvertTo-Json -Depth 4
