#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Run,
    [switch]$Apply,
    [string]$ApprovePlanSha256
)
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$Run = (Resolve-Path -LiteralPath $Run).Path
$build = [IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'
if (-not $Run.StartsWith($build, [StringComparison]::OrdinalIgnoreCase)) { throw 'Only a native build child is eligible.' }
$outer = Split-Path $Run -Parent
$casePath = Join-Path $outer 'case-result.json'
$case = Get-Content -LiteralPath $casePath -Raw | ConvertFrom-Json
$native = Get-Content -LiteralPath (Join-Path $Run 'result.json') -Raw | ConvertFrom-Json
$nativeEntry = $null
$nativeKind = $null
if ($case.instance) {
    if ($case.instance -cne $case.case) { throw 'Instance receipt binds two different identities.' }
    if (-not $native.projectileInstance) { throw 'Instance receipt has no native projectileInstance entry.' }
    $nativeEntry = $native.projectileInstance
    $nativeKind = 'Instance'
} elseif ($case.case) {
    if (-not $native.projectileCase) { throw 'Case receipt has no native projectileCase entry.' }
    $nativeEntry = $native.projectileCase
    $nativeKind = 'Case'
}
if ($case.nativeRun -ine $Run -or $case.mode -cne 'Native' -or $case.remainingGamePids.Count -ne 0 -or
    -not $nativeKind -or $nativeEntry -cne $case.case) {
    throw 'Independent native case ownership or completion is not established.'
}
$planPath = Join-Path $outer 'cleanup-plan.json'
$receiptPath = Join-Path $outer 'cleanup-result.json'
function Get-CheckedFile([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.PSIsContainer -or -not $item.FullName.StartsWith($Run + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Cleanup target escaped the native run.'
    }
    $ancestor = $item
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup path.' }
        $ancestor = if ($ancestor.PSIsContainer) { $ancestor.Parent } else { $ancestor.Directory }
    }
    return $item
}
function Assert-Quiescent {
    if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'A game is running.' }
    $live = @(Get-Process | Where-Object {
        $_.Path -and $_.Path.StartsWith($Run + '\', [StringComparison]::OrdinalIgnoreCase)
    })
    if ($live.Count) { throw 'Native run executables are still active.' }
}
Assert-Quiescent
$entries = @(Get-ChildItem -LiteralPath $Run -Recurse -Force)
if (@($entries | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }).Count) {
    throw 'Native output contains a reparse point.'
}
$files = @($entries | Where-Object { -not $_.PSIsContainer })
if (-not $Apply) {
    if ((Test-Path -LiteralPath $planPath) -or (Test-Path -LiteralPath $receiptPath)) { throw 'Do not replace an existing cleanup plan.' }
    $rows = @(foreach ($file in $files) {
        $null = Get-CheckedFile $file.FullName
        $relative = [IO.Path]::GetRelativePath($Run, $file.FullName)
        $keep = $relative -match '^[^\\]+\.json$|^[AB]-floor1\.tsv$|^[AB]\\save(?:-legacy)?\\|^[AB]\\BepInEx\\config\\|^[AB]\\BepInEx\\LogOutput\.log$|^[AB]\\[^\\]+\.(json|log|tsv|txt|png)$|^[AB]\\projectile-visuals\\|^experience-[^\\]+\\(report\.md|summary\.json|inputs\.csv)$'
        $keep = $keep -or $relative -match '^inputs\\(network-plan\.json|RealPlayProjectileCases\.cs|RealPlayProjectileCaseDiagnostics\.cs|ProjectileCaseWave\.cs|RealPlayProjectilePacketObservation\.cs|RealPlayProjectileInstance\.cs|RealPlayProjectileInstanceArena\.cs|RealPlayProjectileMotion\.cs|RealPlayProbe\.cs|run_real_play_probe\.ps1|projectile-cases\.json|projectile-instance\.json)$'
        $keep = $keep -or ($native.status -cne 'PASS' -and $relative -match '^[AB]\\stall\.dmp$')
        [pscustomobject][ordered]@{path=$file.FullName;relative=$relative;bytes=$file.Length;sha256=(Get-FileHash -LiteralPath $file.FullName).Hash
            action=$(if ($keep) {'keep'} else {'delete'})
            purpose=$(if ($keep) {'Active case evidence, exact changed fixture inputs, role save/config and recovery state'}
                else {'Generated native runtime/input copy or redundant derived output; not consumed by a later run'})}
    })
    [ordered]@{schema=1;run=$Run;case=$case.case;issue=$case.issue;caseReceiptSha256=(Get-FileHash -LiteralPath $casePath).Hash
        beforeFiles=$files.Count;beforeBytes=[long](($files | Measure-Object Length -Sum).Sum);rows=$rows} |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $planPath -Encoding utf8NoBOM
    [pscustomobject]@{plan=$planPath;sha256=(Get-FileHash -LiteralPath $planPath).Hash
        deleteFiles=@($rows | Where-Object action -CEQ delete).Count
        deleteBytes=[long](($rows | Where-Object action -CEQ delete | Measure-Object bytes -Sum).Sum)
        retainedFiles=@($rows | Where-Object action -CEQ keep).Count} | ConvertTo-Json
    return
}
if (Test-Path -LiteralPath $receiptPath) { throw 'Cleanup was already attempted; inspect, do not retry.' }
if (-not $ApprovePlanSha256 -or (Get-FileHash -LiteralPath $planPath).Hash -cne $ApprovePlanSha256) {
    throw 'Review the plan and supply its exact SHA256.'
}
$plan = Get-Content -LiteralPath $planPath -Raw | ConvertFrom-Json
if ($plan.run -ine $Run -or $plan.beforeFiles -ne $files.Count -or
    $plan.caseReceiptSha256 -cne (Get-FileHash -LiteralPath $casePath).Hash) { throw 'Cleanup scope changed.' }
foreach ($row in $plan.rows) {
    $item = Get-CheckedFile $row.path
    if ($item.Length -ne $row.bytes -or (Get-FileHash -LiteralPath $item.FullName).Hash -cne $row.sha256) {
        throw 'Cleanup file identity changed.'
    }
}
Assert-Quiescent
[ordered]@{status='STARTED';run=$Run;planSha256=$ApprovePlanSha256} | ConvertTo-Json |
    Set-Content -LiteralPath $receiptPath -Encoding utf8NoBOM
$removed = [Collections.Generic.List[object]]::new()
$failure = $null
try {
    foreach ($row in $plan.rows | Where-Object action -CEQ delete) {
        $item = Get-CheckedFile $row.path
        if ((Get-FileHash -LiteralPath $item.FullName).Hash -cne $row.sha256) { throw 'Cleanup target changed.' }
        Remove-Item -LiteralPath $item.FullName -Force -ErrorAction Stop
        $removed.Add($row)
    }
} catch { $failure = $_.Exception.ToString() }
$left = @(Get-ChildItem -LiteralPath $Run -Recurse -File -Force)
[ordered]@{status=$(if ($failure) {'BLOCKED'} else {'CLEANED'});run=$Run;planSha256=$ApprovePlanSha256;error=$failure
    beforeFiles=$plan.beforeFiles;beforeBytes=$plan.beforeBytes;afterFiles=$left.Count
    afterBytes=[long](($left | Measure-Object Length -Sum).Sum);deletedFiles=$removed.Count
    deletedBytes=[long](($removed | Measure-Object bytes -Sum).Sum);deleted=$removed.ToArray()
    localTouched=$false;formalFilesTouched=$false;directoriesDeleted=0} |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $receiptPath -Encoding utf8NoBOM
Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json |
    Select-Object status,beforeBytes,afterBytes,deletedFiles,deletedBytes,error | ConvertTo-Json
if ($failure) { throw $failure }
