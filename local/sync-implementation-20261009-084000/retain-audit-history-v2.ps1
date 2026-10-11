param([switch]$Execute, [int]$Limit = 0)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$ledger = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$local = Split-Path -Parent $ledger
$project = Split-Path -Parent $local
if ((Split-Path -Leaf $ledger) -ne 'sync-implementation-20261009-084000' -or
    (Split-Path -Leaf $local) -ne 'local') { throw 'Unexpected workspace' }
function Read-Json($path) { Get-Content -LiteralPath $path -Raw | ConvertFrom-Json -AsHashtable }
function Hash($path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
function Write-Fresh($path, $value) {
    $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew)
    $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
    try { $writer.WriteLine(($value | ConvertTo-Json -Depth 20)) } finally { $writer.Dispose() }
}
function Assert-Idle {
    $busy = @(Get-CimInstance Win32_Process | Where-Object {
        $_.Name -match '^(python.*|py|dotnet|EtG|Enter the Gungeon|compact)\.exe$'
    })
    if ($busy.Count) { throw "Runtime active: $($busy.ProcessId -join ',')" }
}
function Checked-File($path) {
    $item = Get-Item -LiteralPath (Resolve-Path -LiteralPath $path).Path
    if ($item.PSIsContainer -or $item.Directory.Parent.FullName -ne $local -or
        $item.Directory.Name -notlike 'sync-audit-*' -or
        $item.Extension -notin @('.json', '.jsonl')) { throw "Outside audit text boundary: $path" }
    $parent = $item
    while ($null -ne $parent) {
        if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Reparse point: $($parent.FullName)"
        }
        $parent = if ($parent -is [IO.FileInfo]) { $parent.Directory } else { $parent.Parent }
    }
    return $item
}
Assert-Idle
$progressPath = Join-Path $project 'tools\sync_implementation_progress.json'
$audit = (Read-Json $progressPath).phaseZero.currentFullAudit
. (Join-Path $ledger 'audit-storage-policy.ps1')
$keep = @(Get-AuditStorageKeep -Ledger $ledger -Local $local -Audit $audit)
$pinned = @{}
foreach ($prior in Get-ChildItem -LiteralPath $ledger -Directory -Filter 'audit-duplicate-cleanup-*') {
    $path = Join-Path $prior.FullName 'plan.json'
    if (Test-Path -LiteralPath $path) {
        foreach ($row in (Read-Json $path).retained) { $pinned[$row.path] = $row.sha256 }
    }
}
$rows = [Collections.Generic.List[object]]::new()
$metadata = @{}
foreach ($directory in Get-ChildItem -LiteralPath $local -Directory -Filter 'sync-audit-*') {
    if ($directory.Name -in $keep) { continue }
    $vp = Join-Path $directory.FullName 'audit-validation.json'
    $ep = Join-Path $directory.FullName 'pipeline-execution.json'
    $mp = Join-Path $directory.FullName 'pipeline-manifest.json'
    if (-not ((Test-Path -LiteralPath $vp) -and (Test-Path -LiteralPath $ep) -and
        (Test-Path -LiteralPath $mp))) { continue }
    $v = Read-Json $vp
    $e = Read-Json $ep
    if ($v.status -ne 'PASS' -or @($v.checks.Values | Where-Object { $_ -ne $true }).Count -or
        -not $e.finished -or @($e.commands | Where-Object { $_.exitCode -ne 0 }).Count) { continue }
    $seen = @{}
    foreach ($stage in (Read-Json $mp).stages.Values) {
        foreach ($entry in $stage.outputs.GetEnumerator()) {
            $path = Join-Path $directory.FullName $entry.Key
            if ($seen.ContainsKey($path) -or $pinned.ContainsKey($path) -or
                -not (Test-Path -LiteralPath $path)) { continue }
            $seen[$path] = $true
            $file = Get-Item -LiteralPath $path
            if ($file.Length -lt 1MB -or $file.Extension -notin @('.json', '.jsonl')) { continue }
            $file = Checked-File $path
            $rows.Add(@{path=$file.FullName; size=$file.Length; sha256=$entry.Value
                manifest=$mp; manifestSha256=(Hash $mp)})
        }
    }
    $ip = Join-Path $directory.FullName 'index.json'
    if (Test-Path -LiteralPath $ip) {
        foreach ($entry in (Read-Json $ip).artifacts) {
            $path = $entry.path
            if ((Split-Path -Leaf $path) -notin @('inventory.jsonl','relations.jsonl',
                'coverage.jsonl','dispositions.jsonl','unresolved.jsonl') -or
                $seen.ContainsKey($path) -or $pinned.ContainsKey($path) -or
                -not (Test-Path -LiteralPath $path)) { continue }
            $file = Checked-File $path
            if ($file.Directory.FullName -ne $directory.FullName) { throw 'Index path escaped audit' }
            $seen[$path] = $true
            $rows.Add(@{path=$file.FullName; size=$file.Length; sha256=$entry.sha256
                manifest=$ip; manifestSha256=(Hash $ip)})
        }
    }
    foreach ($file in Get-ChildItem -LiteralPath $directory.FullName -File -Filter '*.json') {
        if ($file.Length -lt 1MB) { $metadata[$file.FullName] = Hash $file.FullName }
    }
}
$candidates = @($rows | Sort-Object { Split-Path -Leaf $_.path },path)
if ($Limit -gt 0) { $candidates = @($candidates | Select-Object -First $Limit) }
if (-not $candidates.Count) {
    @{status='NOTHING_TO_REMOVE'; files=0} | ConvertTo-Json
    return
}
$logical = 0L
foreach ($row in $candidates) { $logical += $row.size }
if (-not $Execute) {
    @{status='PLANNED'; files=$candidates.Count; logicalGiB=[math]::Round($logical/1GB,3)
        keepAudits=$keep; pinnedOriginals=$pinned.Count} | ConvertTo-Json
    return
}
$protected = @(foreach ($path in @($progressPath) +
    @((Get-ChildItem -LiteralPath $ledger -File -Filter 'matrix-v*.json').FullName) +
    @((Get-ChildItem -LiteralPath (Join-Path $project 'src') -File -Filter '*.cs').FullName) +
    @($metadata.Keys) + @($pinned.Keys)) { @{path=$path; sha256=(Hash $path)} })
$out = Join-Path $ledger ('audit-history-retention-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$helper = Join-Path $ledger 'audit_content_store.py'
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'executed-script.ps1')
Copy-Item -LiteralPath $helper -Destination (Join-Path $out 'audit_content_store.py')
Copy-Item -LiteralPath (Join-Path $ledger 'audit-storage-policy.ps1') -Destination (Join-Path $out 'audit-storage-policy.ps1')
$scripts = @(foreach ($name in @('executed-script.ps1','audit_content_store.py','audit-storage-policy.ps1')) {
    $path = Join-Path $out $name
    @{path=$path; sha256=(Hash $path)}
})
$freeBefore = (Get-PSDrive G).Free
$store = Join-Path $ledger 'audit-content-store-v2'
Write-Fresh (Join-Path $out 'candidates.json') @{
    candidates=$candidates; protected=$protected; keepAudits=$keep; scripts=$scripts
}
& py -3.13 -B (Join-Path $out 'audit_content_store.py') --prepare (Join-Path $out 'candidates.json') --store $store
if ($LASTEXITCODE -ne 0) { throw "Retention preparation failed; no inputs deleted: $out" }
$planPath = Join-Path $out 'plan.json'
$plan = Read-Json $planPath
$removed = [Collections.Generic.List[object]]::new()
$failure = $null
try {
    Assert-Idle
    foreach ($row in $plan.protected) {
        if ((Hash $row.path) -ne $row.sha256) { throw "Protected input drift: $($row.path)" }
    }
    foreach ($row in $plan.removals) {
        $file = Checked-File $row.path
        if ($file.Directory.Name -in $keep -or $pinned.ContainsKey($file.FullName) -or
            $file.Length -ne $row.size -or (Hash $file.FullName) -ne $row.sha256 -or
            (Hash $row.manifest) -ne $row.manifestSha256 -or
            (Hash $row.recipe) -ne $row.recipeSha256) { throw "Deletion input drift: $($row.path)" }
        & py -3.13 -B (Join-Path $out 'audit_content_store.py') --verify $row.recipe --store $store
        if ($LASTEXITCODE -ne 0) { throw "Persisted reconstruction failed: $($row.path)" }
        $lock = [IO.File]::Open($file.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
        $lock.Dispose()
        Remove-Item -LiteralPath $file.FullName -ErrorAction Stop
        if (Test-Path -LiteralPath $row.path) { throw "Removal failed: $($row.path)" }
        $removed.Add($row)
        Write-Host "Removed retained history $($removed.Count)/$($plan.removals.Count): $($row.path)"
    }
    foreach ($row in $plan.protected) {
        if ((Hash $row.path) -ne $row.sha256) { throw "Protected content changed: $($row.path)" }
    }
} catch { $failure = $_.ToString() } finally {
    $bytes = 0L
    foreach ($row in $removed) { $bytes += $row.size }
    $result = @{status=$(if ($null -eq $failure) {'PASS'} else {'FAIL'}); error=$failure
        removed=$removed.ToArray(); logicalBytesRemoved=$bytes; files=$removed.Count
        newChunkBytes=$plan.addedLogicalBytes; netLogicalBytesReleased=($bytes-$plan.addedLogicalBytes)
        volumeFreeBefore=$freeBefore; volumeFreeAfter=(Get-PSDrive G).Free
        planSha256=(Hash $planPath); productChanged=$false; nativeExecuted=$false}
    Write-Fresh (Join-Path $out 'result.json') $result
    @{status=$result.status; out=$out; files=$result.files
        netLogicalGiB=[math]::Round($result.netLogicalBytesReleased/1GB,3)} | ConvertTo-Json
}
if ($null -ne $failure) { throw $failure }
