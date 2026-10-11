#requires -Version 7.0
param([switch]$Execute)
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$game = Split-Path $project -Parent
$output = Join-Path $project 'local/gitea-migration-20261011'
$planPath = Join-Path $output 'workspace-scratch-retirement-plan.json'
$resultPath = Join-Path $output 'workspace-scratch-retirement-result.json'
$report = Get-Content -LiteralPath (Join-Path $output 'pi-parent-classification.json') -Raw | ConvertFrom-Json
$parentNames = @(
    '$env', 'start_four_player.bat.tmp', 'System.Collections.Specialized.OrderedDictionary',
    'issue2733.json', 'pull2767.json', 'count_etg.py', 'inspect_etg.ps1',
    'statue_eye_all.json', 'statue_eye_assets.json', 'statue_eye_enemies.json',
    'statue_eye_level0.json', 'statue_trails_dump.json', 'statue_trails_summary.json'
)
$modNames = @(
    'inbox.json', 'inbox2.json', 'pre_tail_out.txt', 'preamble.json',
    'preamble_full.txt', 'preamble_utf8.txt', 'review_body.txt', 'review_body_plain.txt',
    'review_body_full.txt', '_review_full.txt', 'runcur.json', 'runcur_full.txt',
    'stopbody.txt', 'workerlist.txt', 'builddungeon-first-run.log',
    'refactor_v2.py', 'refactor_v3.py', '_r13check_out/EtgMultiplayerMod.check.dll'
)
$allowed = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($name in $parentNames) { [void]$allowed.Add([IO.Path]::GetFullPath((Join-Path $game $name))) }
foreach ($name in $modNames) { [void]$allowed.Add([IO.Path]::GetFullPath((Join-Path $project $name))) }

function Assert-SafeFile([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    if (-not $allowed.Contains($full) -or -not (Test-Path -LiteralPath $full -PathType Leaf)) {
        throw "Unapproved or missing scratch file: $full"
    }
    $part = $full
    while ($true) {
        if (([IO.File]::GetAttributes($part) -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Reparse point in scratch path: $part"
        }
        if ($part -eq $game) { break }
        $part = Split-Path $part -Parent
        if (-not $part -or -not ($part -eq $game -or $part.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase))) {
            throw "Scratch path escaped workspace: $full"
        }
    }
}

function Write-NewJson([string]$Path, $Value) {
    $bytes = [Text.Encoding]::UTF8.GetBytes(($Value | ConvertTo-Json -Depth 10) + "`n")
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
}

if (-not $Execute) {
    $records = @()
    $historyCommit = (& git -C $project rev-parse HEAD).Trim()
    if ($LASTEXITCODE) { throw 'Cannot resolve current Git history.' }
    foreach ($path in ($allowed | Sort-Object)) {
        Assert-SafeFile $path
        $review = @($report.groups.files | Where-Object { $_.path -eq $path })
        $file = Get-Item -LiteralPath $path -Force
        $sha = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        if ($review.Count -ne 1 -or $file.Length -ne $review[0].size -or $sha -ne $review[0].sha256) {
            throw "Scratch review identity changed: $path"
        }
        $gitPath = $null
        $gitBlob = $null
        if ($path.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) {
            $relative = [IO.Path]::GetRelativePath($project, $path).Replace('\', '/')
            $tracked = @(& git -C $project --literal-pathspecs ls-files -- $relative)
            if ($LASTEXITCODE) { throw "Cannot check scratch tracking: $relative" }
            if ($tracked.Count) {
                $gitPath = $relative
                $gitBlob = (& git -C $project rev-parse "${historyCommit}:$relative").Trim()
                $actual = (& git -C $project hash-object --no-filters -- $relative).Trim()
                if ($LASTEXITCODE -or $gitBlob -ne $actual) { throw "Unarchived tracked change: $relative" }
            }
        }
        $records += [ordered]@{ path=$path; bytes=$file.Length; sha256=$sha; gitPath=$gitPath; gitBlob=$gitBlob }
    }
    Write-NewJson $planPath ([ordered]@{
        schemaVersion=1; created=(Get-Date).ToString('o'); project=$project; game=$game
        historyCommit=$historyCommit; files=$records
    })
    Write-Output "PREPARED: $($records.Count) reviewed scratch files."
    return
}

$plan = Get-Content -LiteralPath $planPath -Raw | ConvertFrom-Json
if ($plan.project -ne $project -or $plan.game -ne $game -or $plan.files.Count -ne $allowed.Count) {
    throw 'Scratch plan scope changed.'
}
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($record in $plan.files) {
    Assert-SafeFile $record.path
    if (-not $seen.Add($record.path) -or
        (Get-Item -LiteralPath $record.path -Force).Length -ne $record.bytes -or
        (Get-FileHash -LiteralPath $record.path -Algorithm SHA256).Hash -ne $record.sha256) {
        throw "Scratch file changed: $($record.path)"
    }
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Game is running; scratch retirement refused.' }
if (Test-Path -LiteralPath $resultPath) { throw 'Scratch retirement already has a result.' }
$result = [ordered]@{
    schemaVersion=1; status='INCOMPLETE'; created=(Get-Date).ToString('o')
    planSha256=(Get-FileHash -LiteralPath $planPath -Algorithm SHA256).Hash
    deleted=@(); bytes=0L; error=$null
}
try {
    foreach ($record in $plan.files) {
        Assert-SafeFile $record.path
        if ((Get-FileHash -LiteralPath $record.path -Algorithm SHA256).Hash -ne $record.sha256) {
            throw "Scratch file changed during execution: $($record.path)"
        }
        Remove-Item -LiteralPath $record.path -Force
        $result.deleted += $record.path
        $result.bytes += $record.bytes
    }
    $result.status = 'PASS'
} catch {
    $result.error = $_.Exception.Message
    throw
} finally {
    Write-NewJson $resultPath $result
}
[pscustomobject]$result | Select-Object status,@{n='files';e={$_.deleted.Count}},bytes
