$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$ledger = [IO.Path]::GetFullPath($PSScriptRoot)
$project = [IO.Directory]::GetParent([IO.Directory]::GetParent($ledger).FullName).FullName
$live = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -match '^(python|py|csc|dotnet|EtG)\.exe$' })
if ($live.Count) { throw 'A relevant compiler, test, audit or game process is still live.' }
$evidence = @(
    "$ledger\before.json", "$ledger\matrix-v44.json",
    "$project\local\sync-audit-20261010-182559-409\inputs.json",
    "$ledger\authored-audio-lifecycle-review-final-20261010-1825\result.json"
)
foreach ($path in $evidence) {
    if (Select-String -LiteralPath $path -SimpleMatch '__pycache__' -Quiet) {
        throw "Cache evidence dependency requires review: $path"
    }
}
$roots = @('tools\sync_audit\__pycache__','tests\sync_audit\__pycache__','tests\__pycache__')
$files = @()
$resolvedRoots = @()
foreach ($relative in $roots) {
    $root = [IO.Path]::GetFullPath((Join-Path $project $relative))
    if (-not $root.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Path escaped project.' }
    if (-not (Test-Path -LiteralPath $root)) { continue }
    for ($parent = Get-Item -LiteralPath $root; $null -ne $parent; $parent = $parent.Parent) {
        if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse ancestry: $($parent.FullName)" }
    }
    $resolvedRoots += $root
    foreach ($file in Get-ChildItem -LiteralPath $root -Force) {
        if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $file.Name -notmatch '^(?<module>.+)\.cpython-\d+(?:\.opt-\d+)?\.pyc$') { throw 'Unexpected cache entry.' }
        $source = Join-Path ([IO.Directory]::GetParent($root).FullName) ($Matches.module + '.py')
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Missing regeneration source: $source" }
        $files += [ordered]@{ path=$file.FullName; bytes=$file.Length;
            sha256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash;
            source=$source; sourceSha256=(Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash }
    }
}
$out = Join-Path $ledger ('cache-cleanup-v44-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
[ordered]@{ roots=$resolvedRoots; files=$files; evidence=$evidence;
    reason='Regenerable CPython bytecode only; source, results, raw logs and native resources retained.';
    liveProcesses=0 } | ConvertTo-Json -Depth 8 |
    Set-Content -LiteralPath (Join-Path $out 'plan.json') -Encoding utf8NoBOM
$removed = @()
try {
    foreach ($file in $files) {
        if ((Get-FileHash -LiteralPath $file.path -Algorithm SHA256).Hash -ne $file.sha256 -or
            (Get-FileHash -LiteralPath $file.source -Algorithm SHA256).Hash -ne $file.sourceSha256) {
            throw "Input changed during cache cleanup: $($file.path)"
        }
        $stream = [IO.File]::Open($file.path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
        $stream.Dispose()
        Remove-Item -LiteralPath $file.path -Force
        $removed += $file.path
    }
    foreach ($root in $resolvedRoots) {
        if (@(Get-ChildItem -LiteralPath $root -Force).Count) { throw "Cache directory changed: $root" }
        Remove-Item -LiteralPath $root -Force
    }
    foreach ($file in $files) {
        if ((Get-FileHash -LiteralPath $file.source -Algorithm SHA256).Hash -ne $file.sourceSha256) {
            throw "Regeneration source changed: $($file.source)"
        }
    }
    $status = 'PASS'
} finally {
    [ordered]@{ status=$(if ($status) { $status } else { 'FAIL' }); removed=$removed;
        removedBytes=($files | Where-Object { $_.path -in $removed } | Measure-Object bytes -Sum).Sum;
        planSha256=(Get-FileHash -LiteralPath (Join-Path $out 'plan.json') -Algorithm SHA256).Hash;
        scriptSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    Get-Content -LiteralPath (Join-Path $out 'result.json') -Raw
}
