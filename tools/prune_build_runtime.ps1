[CmdletBinding()]
param(
    [string]$ProjectRoot = (Split-Path $PSScriptRoot -Parent),
    [datetime]$Before = [datetime]'2026-10-01',
    [string]$ApplyPlan
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = (Resolve-Path -LiteralPath $ProjectRoot).Path
$build = (Resolve-Path -LiteralPath (Join-Path $project 'build')).Path
$game = Split-Path $project -Parent

function Assert-RegularPath([string]$Path, [string]$Root, [bool]$File = $true) {
    $full = [IO.Path]::GetFullPath($Path)
    $prefix = [IO.Path]::GetFullPath($Root).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    if (-not $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Path escaped intended root: $full"
    }
    $item = Get-Item -LiteralPath $full -Force
    if ($File -and $item.PSIsContainer) { throw "Expected file: $full" }
    for ($current = $item; $null -ne $current; $current = $current.Parent) {
        if (($current.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Reparse path refused: $($current.FullName)"
        }
        if ($current -is [IO.FileInfo]) { $current = $current.Directory; if ($null -eq $current) { break } }
        if (($current.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Reparse path refused: $($current.FullName)"
        }
    }
    return $item
}

function Get-RebuildSource([string]$Path, [datetime]$Cutoff) {
    $file = Assert-RegularPath $Path $build
    $relative = [IO.Path]::GetRelativePath($build, $file.FullName)
    # Only known runtime-copy locations, never plugins, patchers, saves or inputs.
    if ($relative -notmatch '^(real-play|generation-probe)-(\d{8})-[^\\]+\\(A|B|C|D|runtime)\\(.+)$') {
        throw "Not an admitted runtime copy: $relative"
    }
    $date = [datetime]::ParseExact($Matches[2], 'yyyyMMdd', [Globalization.CultureInfo]::InvariantCulture)
    $tail = $Matches[4]
    if ($date -ge $Cutoff.Date) { throw "Batch is not before cutoff: $relative" }
    if ($tail -notmatch '^BepInEx\\core\\[^\\]+\.(dll|xml)$' -and
        $tail -notmatch '^(EtG\.exe|UnityPlayer\.dll|winhttp\.dll|steam_api(64)?\.dll)$') {
        throw "Protected runtime content: $relative"
    }
    $source = Assert-RegularPath (Join-Path $game $tail) $game
    if ($source.FullName.StartsWith($build + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Rebuild source is inside build: $($source.FullName)"
    }
    return $source
}

function Assert-NoBuildProcess {
    foreach ($process in Get-CimInstance Win32_Process) {
        if ($process.ExecutablePath -and
            $process.ExecutablePath.StartsWith($build + '\', [StringComparison]::OrdinalIgnoreCase)) {
            throw "Build process is still live: $($process.ProcessId) $($process.ExecutablePath)"
        }
    }
}

function Get-FreeBytes {
    return ([IO.DriveInfo]::new([IO.Path]::GetPathRoot($build))).AvailableFreeSpace
}

$null = Assert-RegularPath $build $project $false
Assert-NoBuildProcess
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
if (-not $ApplyPlan) {
    $candidates = [Collections.Generic.List[object]]::new()
    $skipped = [Collections.Generic.List[object]]::new()
    $batches = @(Get-ChildItem -LiteralPath $build -Directory -Force |
        Where-Object { $_.Name -match '^(real-play|generation-probe)-(\d{8})-' -and
            [datetime]::ParseExact($Matches[2], 'yyyyMMdd', [Globalization.CultureInfo]::InvariantCulture) -lt $Before.Date })
    foreach ($batch in $batches) {
        $null = Assert-RegularPath $batch.FullName $build $false
        foreach ($role in @('A', 'B', 'C', 'D', 'runtime')) {
            $runtime = Join-Path $batch.FullName $role
            if (-not (Test-Path -LiteralPath $runtime)) { continue }
            $null = Assert-RegularPath $runtime $build $false
            $files = [Collections.Generic.List[object]]::new()
            $core = Join-Path $runtime 'BepInEx\core'
            if (Test-Path -LiteralPath $core) {
                $null = Assert-RegularPath $core $build $false
                foreach ($file in Get-ChildItem -LiteralPath $core -File -Force) { $files.Add($file) }
            }
            foreach ($name in @('EtG.exe', 'UnityPlayer.dll', 'winhttp.dll', 'steam_api.dll', 'steam_api64.dll')) {
                $path = Join-Path $runtime $name
                if (Test-Path -LiteralPath $path) { $files.Add((Get-Item -LiteralPath $path -Force)) }
            }
            foreach ($file in $files) {
                try {
                    $source = Get-RebuildSource $file.FullName $Before
                    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
                    $sourceHash = (Get-FileHash -LiteralPath $source.FullName -Algorithm SHA256).Hash
                    if ($file.Length -ne $source.Length -or $hash -ne $sourceHash) {
                        throw 'Copy differs from retained rebuild source.'
                    }
                    $candidates.Add([ordered]@{ path = $file.FullName; bytes = $file.Length; sha256 = $hash
                        source = $source.FullName; reason = 'Byte-identical runtime dependency copy' })
                } catch {
                    $skipped.Add([ordered]@{ path = $file.FullName; reason = $_.Exception.Message })
                }
            }
        }
    }
    $receipt = Join-Path $build "runtime-prune-$stamp"
    $null = New-Item -ItemType Directory -Path $receipt
    $null = Assert-RegularPath $receipt $build $false
    Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $receipt 'prune_build_runtime.ps1')
    $plan = [ordered]@{ schema = 1; createdAt = [datetime]::UtcNow.ToString('o')
        buildRoot = $build; before = $Before.Date.ToString('yyyy-MM-dd'); inspectedBatches = $batches.Count
        count = $candidates.Count; candidateLogicalBytes = [long](($candidates | ForEach-Object { [long]$_.bytes } | Measure-Object -Sum).Sum)
        candidates = @($candidates.ToArray()); skipped = @($skipped.ToArray())
        preservation = 'All noncandidate files retained; no directory, evidence, plugin, patcher, input or save deletion.' }
    $planPath = Join-Path $receipt 'plan.json'
    $plan | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $planPath -Encoding utf8NoBOM
    [ordered]@{ mode = 'PLAN_ONLY'; plan = $planPath; count = $plan.count
        logicalBytes = $plan.candidateLogicalBytes; skipped = $skipped.Count
        inspectedBatches = $batches.Count } | ConvertTo-Json
    return
}

$planFile = Assert-RegularPath $ApplyPlan $build
if ($planFile.Name -ne 'plan.json' -or $planFile.Directory.Name -notmatch '^runtime-prune-\d{8}-\d{6}-\d{3}$') {
    throw 'Apply requires a generated runtime-prune plan.'
}
$plan = Get-Content -LiteralPath $planFile.FullName -Raw | ConvertFrom-Json
if ($plan.schema -ne 1 -or $plan.buildRoot -ne $build) { throw 'Plan root/schema mismatch.' }
$cutoff = [datetime]::ParseExact($plan.before, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
if ($cutoff -gt $Before.Date) { throw 'Plan cutoff exceeds authorized cutoff.' }
if ($plan.count -ne @($plan.candidates).Count) { throw 'Plan count mismatch.' }
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($entry in $plan.candidates) {
    if (-not $seen.Add($entry.path)) { throw "Duplicate target: $($entry.path)" }
    $source = Get-RebuildSource $entry.path $cutoff
    $target = Get-Item -LiteralPath $entry.path -Force
    if ($source.FullName -ne $entry.source -or $target.Length -ne $entry.bytes -or $source.Length -ne $entry.bytes -or
        (Get-FileHash -LiteralPath $target.FullName -Algorithm SHA256).Hash -ne $entry.sha256 -or
        (Get-FileHash -LiteralPath $source.FullName -Algorithm SHA256).Hash -ne $entry.sha256) {
        throw "Preflight identity changed: $($entry.path)"
    }
}
Assert-NoBuildProcess
$freeBefore = Get-FreeBytes
$results = [Collections.Generic.List[object]]::new()
$errorText = $null
try {
    foreach ($entry in $plan.candidates) {
        $source = Get-RebuildSource $entry.path $cutoff
        $target = Assert-RegularPath $entry.path $build
        if ($target.Length -ne $entry.bytes -or $source.Length -ne $entry.bytes -or
            (Get-FileHash -LiteralPath $target.FullName -Algorithm SHA256).Hash -ne $entry.sha256 -or
            (Get-FileHash -LiteralPath $source.FullName -Algorithm SHA256).Hash -ne $entry.sha256) {
            throw "Identity changed before removal: $($entry.path)"
        }
        Remove-Item -LiteralPath $target.FullName -Force
        if (Test-Path -LiteralPath $target.FullName) { throw "Removal did not complete: $($target.FullName)" }
        $results.Add([ordered]@{ path = $entry.path; bytes = $entry.bytes; sha256 = $entry.sha256; source = $entry.source })
    }
} catch { $errorText = $_.Exception.Message }
$result = [ordered]@{ schema = 1; completedAt = [datetime]::UtcNow.ToString('o')
    plan = $planFile.FullName; planSha256 = (Get-FileHash -LiteralPath $planFile.FullName -Algorithm SHA256).Hash
    status = $(if ($errorText) { 'PARTIAL_FAILURE' } else { 'COMPLETE' }); error = $errorText
    deletedCount = $results.Count; deletedLogicalBytes = [long](($results | ForEach-Object { [long]$_.bytes } | Measure-Object -Sum).Sum)
    freeBytesBefore = $freeBefore; freeBytesAfter = Get-FreeBytes
    volumeDeltaCaveat = 'Volume free-space delta includes concurrent unrelated writes and hard-link semantics; logical bytes are not physical reclaimed bytes.'
    deleted = @($results.ToArray()) }
$result['observedVolumeFreeDeltaBytes'] = $result.freeBytesAfter - $result.freeBytesBefore
$resultPath = Join-Path $planFile.Directory.FullName "result-$stamp.json"
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $resultPath -Encoding utf8NoBOM
[ordered]@{ status = $result.status; result = $resultPath; deletedCount = $result.deletedCount
    deletedLogicalBytes = $result.deletedLogicalBytes
    observedVolumeFreeDeltaBytes = $result.observedVolumeFreeDeltaBytes } | ConvertTo-Json
if ($errorText) { throw $errorText }
