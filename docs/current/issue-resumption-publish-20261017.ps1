#requires -Version 7.0
[CmdletBinding()]
param([ValidateSet('Validate', 'Preflight', 'Publish', 'Verify')][string]$Mode = 'Validate')

$ErrorActionPreference = 'Stop'
$project = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$api = Join-Path $project 'tools/gitea_api.ps1'
$source = Join-Path $PSScriptRoot 'issue-resumption-plans-20261017.psd1'
$receiptPath = Join-Path $PSScriptRoot 'issue-resumption-publication-20261017.json'
$plan = Import-PowerShellDataFile -Path $source
$expected = @(4..15) + @(23, 25, 30, 33, 34) + @(37..48)
$prefix = 'repos/admin/etg-multiplayer-mod'
$webRoot = 'http://192.168.5.4:51873/admin/etg-multiplayer-mod'
$records = [Collections.Generic.List[object]]::new()

function Get-BodyHash([string]$Body) {
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Body)))
}

function Get-PlanBody($Entry) {
    $marker = "<!-- issue-resumption-plan:$($plan.PlanId):$($Entry.Number) -->"
    $parts = @(
        $marker
        "## 恢复执行明细方案（2026-10-17，待执行）：$($Entry.Title)"
        $plan.CommonBefore
        "本票依据：[$($Entry.Number)号票评论$($Entry.ExpectedCommentId)]($webRoot/issues/$($Entry.Number)#issuecomment-$($Entry.ExpectedCommentId))。此后如有新交付，以实时证据接续，不覆盖旧结果。"
        $Entry.Body
        $plan.CommonAfter
    )
    return (($parts | ForEach-Object { $_.Replace("`r`n", "`n").Trim() }) -join "`n`n")
}

function Get-RemoteState([int]$Number) {
    $issue = & $api -ApiPath "$prefix/issues/$Number"
    # This server returns all comments regardless of pagination; fetch once and sort.
    $response = & $api -ApiPath "$prefix/issues/$Number/comments"
    $comments = @($response | ForEach-Object { $_ } | Sort-Object created_at, id)
    return [pscustomobject]@{ Issue = $issue; Comments = $comments }
}

function Get-ExistingPlan($Remote, [int]$Number) {
    $marker = "<!-- issue-resumption-plan:$($plan.PlanId):$Number -->"
    return @($Remote.Comments | Where-Object { $_.body.Contains($marker) })
}

function Assert-RemotePlan($Remote, $Entry, [string]$Body, [switch]$RequirePublished) {
    $existing = @(Get-ExistingPlan $Remote $Entry.Number)
    if ($existing.Count -gt 1) { throw "Duplicate plan markers on #$($Entry.Number)." }
    if ($existing.Count -eq 1) {
        if (-not [string]::Equals($existing[0].body, $Body, [StringComparison]::Ordinal)) {
            throw "Published plan differs on #$($Entry.Number); do not overwrite or repost."
        }
        return
    }
    if ($RequirePublished) { throw "No published plan found on #$($Entry.Number)." }
    if ($Remote.Issue.state -cne 'open') { throw "#$($Entry.Number) is no longer open; review before publishing." }
    $last = $Remote.Comments | Select-Object -Last 1
    if ($last.id -ne $Entry.ExpectedCommentId) {
        throw "#$($Entry.Number) has a new comment $($last.id); review it and update the plan before publishing."
    }
}

function Save-Receipt([string]$Status) {
    $receipt = [ordered]@{
        schema = 1
        planId = $plan.PlanId
        source = 'docs/current/issue-resumption-plans-20261017.psd1'
        sourceSha256 = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
        inspectedBaseline = $plan.Baseline
        operation = 'comments-only; no issue state or label mutation'
        status = $Status
        expectedCount = $expected.Count
        verifiedCount = @($records | Where-Object verified -eq $true).Count
        checkedAt = (Get-Date).ToString('o')
        comments = @($records)
    }
    [IO.File]::WriteAllText($receiptPath, ($receipt | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
}

if ($plan.Schema -ne 1 -or $plan.PlanId -cne '20261017-v1') { throw 'Unexpected plan identity.' }
$numbers = @($plan.Plans | ForEach-Object { [int]$_.Number } | Sort-Object)
if ($numbers.Count -ne 29 -or @($numbers | Select-Object -Unique).Count -ne 29 -or
    (Compare-Object $numbers ($expected | Sort-Object))) { throw 'Plan must contain exactly the reviewed 29 issues.' }
foreach ($entry in $plan.Plans) {
    foreach ($heading in @('### 当前情况', '### 具体执行', '### 验证与结算', '### 依赖与后续')) {
        if (-not $entry.Body.Contains($heading)) { throw "Missing $heading in #$($entry.Number)." }
    }
    if ($entry.ExpectedCommentId -lt 1) { throw 'Every issue must identify the reviewed latest comment.' }
    $body = Get-PlanBody $entry
    if ($body.Length -gt 30000) { throw "Unexpectedly large plan #$($entry.Number)." }
}
if ($Mode -eq 'Validate') {
    "VALIDATED: 29 independent plans; no network writes."
    return
}

foreach ($name in @('GIT_CONFIG_KEY_0', 'GIT_CONFIG_VALUE_0', 'GIT_CONFIG_COUNT')) {
    [Environment]::SetEnvironmentVariable($name, $null, 'Process')
}
foreach ($entry in $plan.Plans) {
    $remote = Get-RemoteState $entry.Number
    Assert-RemotePlan $remote $entry (Get-PlanBody $entry) -RequirePublished:($Mode -eq 'Verify')
}
if ($Mode -eq 'Preflight') {
    'PREFLIGHT: all 29 issues match reviewed evidence or an identical published plan; no writes.'
    return
}

foreach ($entry in $plan.Plans) {
    $body = Get-PlanBody $entry
    $remote = Get-RemoteState $entry.Number
    Assert-RemotePlan $remote $entry $body -RequirePublished:($Mode -eq 'Verify')
    $existing = @(Get-ExistingPlan $remote $entry.Number)
    $stateBefore = $remote.Issue.state
    $labelsBefore = @($remote.Issue.labels | ForEach-Object id | Sort-Object)
    $posted = $false
    if ($existing.Count -eq 0) {
        try {
            $created = & $api -Method POST -ApiPath "$prefix/issues/$($entry.Number)/comments" -Body @{ body = $body }
            $posted = $true
        } catch {
            $records.Add([ordered]@{
                issue = $entry.Number; verified = $false
                status = 'POST_OUTCOME_UNCERTAIN; inspect remote marker before any further action'
            })
            Save-Receipt 'INCOMPLETE'
            throw
        }
    }
    $after = Get-RemoteState $entry.Number
    Assert-RemotePlan $after $entry $body -RequirePublished
    $comment = @(Get-ExistingPlan $after $entry.Number)[0]
    if ($posted -and $created.id -ne $comment.id) { throw 'POST identity and readback identity differ.' }
    $labelsAfter = @($after.Issue.labels | ForEach-Object id | Sort-Object)
    if ($after.Issue.state -cne $stateBefore -or ($labelsBefore -join ',') -cne ($labelsAfter -join ',')) {
        throw "Concurrent state/label change on #$($entry.Number); inspect it without reverting."
    }
    $records.Add([ordered]@{
        issue = $entry.Number
        evidenceCommentId = $entry.ExpectedCommentId
        commentId = $comment.id
        url = $comment.html_url
        marker = "<!-- issue-resumption-plan:$($plan.PlanId):$($entry.Number) -->"
        bodySha256 = Get-BodyHash $body
        createdAt = $comment.created_at
        verified = $true
        state = $after.Issue.state
        labels = @($after.Issue.labels | ForEach-Object name)
    })
    Save-Receipt 'IN_PROGRESS'
    "VERIFIED #$($entry.Number) comment=$($comment.id)"
}
Save-Receipt 'ALL_29_VERIFIED'
'ALL_29_VERIFIED: exact body readback; issue states and labels unchanged during each operation.'
