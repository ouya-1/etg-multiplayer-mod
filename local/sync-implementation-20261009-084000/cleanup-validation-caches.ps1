param([switch]$Execute)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$ledger = (Resolve-Path -LiteralPath $PSScriptRoot).Path
if ((Split-Path -Leaf $ledger) -ne 'sync-implementation-20261009-084000') { throw 'Wrong ledger' }

function Identity($path) {
    $item = Get-Item -LiteralPath (Resolve-Path -LiteralPath $path).Path
    if ($item.PSIsContainer -or -not $item.FullName.StartsWith($ledger + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Outside ledger file boundary: $path"
    }
    $ancestor = $item
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $path" }
        $ancestor = if ($ancestor -is [IO.FileInfo]) { $ancestor.Directory } else { $ancestor.Parent }
    }
    return @{path=$item.FullName; size=$item.Length; sha256=(Get-FileHash -LiteralPath $item.FullName).Hash}
}
function Assert-Idle {
    $busy = @(Get-CimInstance Win32_Process | Where-Object {
        $_.Name -match '^(python.*|py|dotnet|EtG|Enter the Gungeon)\.exe$'
    })
    if ($busy.Count) { throw "Runtime active: $($busy.ProcessId -join ',')" }
}
function Write-Fresh($path, $value) {
    $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew)
    $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
    try { $writer.WriteLine(($value | ConvertTo-Json -Depth 12)) } finally { $writer.Dispose() }
}

Assert-Idle
$candidates = @(
    foreach ($dir in Get-ChildItem -LiteralPath $ledger -Directory -Filter 'inventory-integrity-*') {
        $cache = Join-Path $dir.FullName 'validation-index.sqlite'
        $resultPath = Join-Path $dir.FullName 'result.json'
        if (-not (Test-Path -LiteralPath $cache) -or -not (Test-Path -LiteralPath $resultPath)) { continue }
        $resultIdentity = Identity $resultPath
        $result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json -AsHashtable
        if ($result.exit -ne 0 -or $result.scope -ne 'frozen-artifact-integrity-only' -or
            $result.nativeExecution -ne $false -or $result.duplicateItemIds -ne 0 -or
            $result.duplicateDependencyIds -ne 0 -or -not $result.verifiedArtifacts.Count -or
            '--validate-index' -notin $result.command) { continue }
        $file = Identity $cache
        if ((Split-Path -Parent $file.path) -ne $dir.FullName -or $dir.Parent.FullName -ne $ledger) {
            throw 'Unexpected cache path'
        }
        $dependencies = @($result.index) + @($result.verifiedArtifacts)
        foreach ($record in $dependencies) {
            $actual = Identity $record.path
            if ($actual.path -eq $file.path -or $actual.size -ne $record.size -or $actual.sha256 -ne $record.sha256) {
                throw "Cache reconstruction input mismatch: $($record.path)"
            }
        }
        $file.result = $resultIdentity
        $file.dependencies = $dependencies
        $file.reason = 'Successful validation temporary uniqueness index; frozen inputs and result retained.'
        $file
    }
)
if (-not $candidates.Count) {
    @{status='NOTHING_TO_REMOVE'; files=0} | ConvertTo-Json
    return
}
if (-not $Execute) {
    @{status='PLANNED'; files=$candidates.Count; bytes=($candidates | Measure-Object size -Sum).Sum} | ConvertTo-Json
    return
}
$out = Join-Path $ledger ('validation-cache-cleanup-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'executed-script.ps1')
Write-Fresh (Join-Path $out 'plan.json') @{candidates=$candidates; script=(Identity (Join-Path $out 'executed-script.ps1'))}
$removed = [Collections.Generic.List[object]]::new()
$freeBefore = (Get-PSDrive G).Free
$failure = $null
try {
    foreach ($file in $candidates) {
        Assert-Idle
        foreach ($record in @($file, $file.result)) {
            if ((Identity $record.path).sha256 -ne $record.sha256) { throw "Deletion input drift: $($record.path)" }
        }
        $lock = [IO.File]::Open($file.path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
        $lock.Dispose()
        Remove-Item -LiteralPath $file.path -ErrorAction Stop
        if (Test-Path -LiteralPath $file.path) { throw "Removal failed: $($file.path)" }
        $removed.Add(@{path=$file.path; sha256=$file.sha256; bytes=$file.size})
    }
} catch { $failure = $_.ToString() } finally {
    $report = @{status=$(if ($null -eq $failure) {'PASS'} else {'FAIL'}); error=$failure
        removed=$removed.ToArray(); files=$removed.Count
        removedLogicalBytes=($removed | Measure-Object bytes -Sum).Sum
        freeSpaceDelta=((Get-PSDrive G).Free - $freeBefore); nativeExecuted=$false}
    Write-Fresh (Join-Path $out 'result.json') $report
    $report | ConvertTo-Json -Depth 5
}
if ($null -ne $failure) { throw $failure }
