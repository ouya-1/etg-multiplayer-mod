#requires -Version 7.0
[CmdletBinding()]
param(
    [switch]$Publish,
    [string]$ApprovedPlanSha256
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..')).Path
$api = Join-Path $root 'tools\gitea_api.ps1'
$prefix = 'repos/admin/etg-multiplayer-mod'
$planPath = Join-Path $PSScriptRoot 'comment-plans.json'
$planHash = (Get-FileHash -LiteralPath $planPath -Algorithm SHA256).Hash
$plan = Get-Content -LiteralPath $planPath -Raw | ConvertFrom-Json -Depth 40
function TextHash([string]$Text) {
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Text))).ToLowerInvariant()
}
function SaveJson([string]$Name, $Value) {
    $Value | ConvertTo-Json -Depth 40 | Set-Content -LiteralPath (Join-Path $PSScriptRoot $Name) -Encoding utf8NoBOM
}
if ($plan.schema -ne 1 -or $plan.comments.Count -ne 21) { throw 'Unexpected publication plan.' }
if ($Publish -and $ApprovedPlanSha256 -ine $planHash) { throw 'Exact reviewed plan SHA256 is required.' }
$review = [Collections.Generic.List[object]]::new()
foreach ($entry in $plan.comments) {
    if ($entry.number -lt 215 -or $entry.number -gt 235 -or (TextHash $entry.body) -cne $entry.sha256) {
        throw 'Plan issue/body identity invalid.'
    }
    $issue = & $api -ApiPath "$prefix/issues/$($entry.number)"
    $comments = @(& $api -ApiPath "$prefix/issues/$($entry.number)/comments" | ForEach-Object { $_ })
    if ($issue.state -cne 'open') { throw "Issue state changed: #$($entry.number)" }
    if ((TextHash $issue.body) -cne $entry.originalBodySha256) { throw "Issue body changed: #$($entry.number); review before publishing." }
    $marker = "<!-- gun-fixture-plan-v1:$($entry.number) -->"
    $existing = @($comments | Where-Object { $_.body -and $_.body.Contains($marker) })
    if ($existing.Count -gt 1) { throw "Duplicate plan comments on #$($entry.number)." }
    if ($existing.Count -eq 1 -and (TextHash $existing[0].body) -cne $entry.sha256) {
        throw "Existing plan differs on #$($entry.number); do not overwrite evidence."
    }
    $review.Add([ordered]@{number=$entry.number; issueUpdated=$issue.updated_at; bodySha256=(TextHash $issue.body);
        comments=@($comments | Select-Object id,body,updated_at); existingCommentId=$(if ($existing.Count) {$existing[0].id} else {$null})})
}
SaveJson 'publication-before.json' ([ordered]@{schema=1; planSha256=$planHash; readAt=(Get-Date).ToString('o'); issues=@($review.ToArray())})
if (-not $Publish) {
    [pscustomobject]@{status='READ_ONLY_REVIEW'; issues=$review.Count; planSha256=$planHash}
    return
}
$receiptPath = Join-Path $PSScriptRoot 'publish-receipt.json'
$receipt = [ordered]@{schema=1; planId=$plan.planId; planSha256=$planHash;
    started=(Get-Date).ToString('o'); comments=@(); issuesClosed=0; originalBodiesUnchanged=$true}
if (Test-Path -LiteralPath $receiptPath) {
    $previous = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json -Depth 30
    if ($previous.planSha256 -ine $planHash) { throw 'Publication receipt belongs to another plan.' }
}
foreach ($entry in $plan.comments | Sort-Object order) {
    $row = @($review | Where-Object number -EQ $entry.number)[0]
    $commentId = $row.existingCommentId
    if (-not $commentId) {
        $posted = & $api -Method POST -ApiPath "$prefix/issues/$($entry.number)/comments" -Body @{body=$entry.body}
        $commentId = $posted.id
        if (-not $commentId) { throw "Comment acknowledgement missing: #$($entry.number); inspect before retrying." }
    }
    $back = & $api -ApiPath "$prefix/issues/comments/$commentId"
    if ((TextHash $back.body) -cne $entry.sha256) { throw "Published comment read-back differs: #$($entry.number)." }
    $receipt.comments += [ordered]@{number=$entry.number; order=$entry.order; id=$commentId;
        url="http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/$($entry.number)#issuecomment-$commentId";
        sha256=$entry.sha256; readBack=$true; at=(Get-Date).ToString('o')}
    SaveJson 'publish-receipt.json' $receipt
}
$receipt.completed = (Get-Date).ToString('o')
SaveJson 'publish-receipt.json' $receipt
[pscustomobject]@{status='PUBLISHED_AND_READ_BACK'; comments=$receipt.comments.Count; issuesClosed=0; planSha256=$planHash}
