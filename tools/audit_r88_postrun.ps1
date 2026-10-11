param([switch]$ApplyDuplicates)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = (Resolve-Path -LiteralPath (Join-Path $project 'build/real-play-20261008-054821-285')).Path
$out = Join-Path $run 'review/postrun-audit'
$cleanup = Join-Path $out 'duplicate-cleanup.json'
if (Test-Path -LiteralPath $cleanup) { throw 'R88 duplicate cleanup already attempted' }
$null = New-Item -ItemType Directory -Path $out -Force

function Safe-File([string]$Relative) {
    $path = [IO.Path]::GetFullPath((Join-Path $run $Relative))
    if (!$path.StartsWith($run + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Outside R88 run: $path"
    }
    $item = Get-Item -LiteralPath $path
    if ($item -isnot [IO.FileInfo]) { throw "Not a file: $path" }
    $node = $item
    while ($null -ne $node) {
        if ($node.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse path: $path" }
        if ($node.FullName -eq $run) { return $item }
        if ($node -is [IO.FileInfo]) { $node = $node.Directory } else { $node = $node.Parent }
    }
    throw "Missing run ancestor: $path"
}
function Read-Json([string]$Relative) {
    Get-Content -LiteralPath (Safe-File $Relative).FullName -Raw | ConvertFrom-Json -DateKind String
}
function Hash([string]$Relative) { (Get-FileHash -LiteralPath (Safe-File $Relative).FullName).Hash }
function Verify-File($entry) {
    if ((Safe-File $entry.path).Length -ne $entry.bytes -or (Hash $entry.path) -ne $entry.sha256) {
        throw "Changed file: $($entry.path)"
    }
}

$result = Read-Json 'result.json'
$finalization = Read-Json 'process-finalization.json'
if ($result.status -ne 'FAIL' -or $result.failure -notlike '*Combat native room walk Exit_Room_Basic*' `
    -or $finalization.processes.Count -ne 4 -or $finalization.failures.Count -ne 0 `
    -or @($finalization.processes | Where-Object { !$_.result.disposed -or $_.result.failures.Count }).Count) {
    throw 'Unexpected R88 terminal or cleanup state'
}
$live = @(Get-CimInstance Win32_Process | Where-Object {
    $_.ProcessId -ne $PID -and (
        ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) `
        -or ($_.Name -eq 'EtG.exe' -and $_.CommandLine -and $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0))
})
if ($live.Count) { throw 'An R88-owned process is still live' }
$captures = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::OrdinalIgnoreCase)
$copies = [Collections.Generic.List[object]]::new()
foreach ($role in 'A','B') {
    $expected = if ($role -eq 'A') { 354 } else { 283 }
    $expectedPid = if ($role -eq 'A') { 3672 } else { 35228 }
    $receipts = @(Get-ChildItem -LiteralPath (Join-Path $run "$role/captures") -File -Filter '*.json')
    if ($receipts.Count -ne $expected) { throw "Unexpected $role receipt count" }
    foreach ($file in $receipts) {
        if ($file.BaseName -notmatch '^[0-9]{6}$') { throw "Unexpected receipt: $file" }
        $stem = $file.BaseName
        $receipt = Read-Json "$role/captures/$stem.json"
        $request = Read-Json "$role/capture-requests/$stem.json"
        if ($receipt.sequence -ne [int]$stem -or $request.sequence -ne $receipt.sequence `
            -or $receipt.pid -ne $expectedPid -or $receipt.method -ne 'window-wgc-client' `
            -or $receipt.image -cne "$stem-$($request.name)" `
            -or $request.name -notmatch '^[^/\\]+\.png$' `
            -or $receipt.requestSha256 -ne (Hash "$role/capture-requests/$stem.json")) {
            throw "Capture/request identity mismatch: $file"
        }
        $relative = "$role/captures/$($receipt.image)"
        $sha = Hash $relative
        if ($sha -ne $receipt.sha256) { throw "Capture hash mismatch: $relative" }
        $entry = [pscustomobject]@{ path=$relative; bytes=(Safe-File $relative).Length; sha256=$sha
            receipt="$role/captures/$stem.json"; capturedUtc=$receipt.capturedUtc
            utc=[DateTimeOffset]::Parse($receipt.capturedUtc, [Globalization.CultureInfo]::InvariantCulture) }
        if (!$captures.TryAdd($relative, $entry)) { throw "Repeated capture: $relative" }
        $copy = [pscustomobject]@{ path="$role/$($request.name)"; bytes=$entry.bytes; sha256=$sha; source=$relative }
        Verify-File $copy
        $copies.Add($copy)
    }
    if (@(Get-ChildItem -LiteralPath (Join-Path $run "$role/captures") -File -Filter '*.png').Count -ne $expected `
        -or @(Get-ChildItem -LiteralPath (Join-Path $run $role) -File -Filter '*.png').Count -ne $expected) {
        throw "Unaccounted $role PNG"
    }
}

$issues = [Collections.Generic.List[object]]::new()
$pairs = [Collections.Generic.List[object]]::new()
$viewed = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($name in 'r88-early/inspected-frames.json','r88-late/inspected.json') {
    $manifest = Read-Json "review/$name"
    $early = $name.StartsWith('r88-early/')
    $byId = @{}
    foreach ($frame in $manifest.viewedFrames) {
        $relative = if ($early) { $frame.image } else {
            [IO.Path]::GetRelativePath($run, [IO.Path]::GetFullPath($frame.imagePath)).Replace('\','/')
        }
        if (!$captures.ContainsKey($relative) -or !$frame.viewed) { throw "Unknown viewed frame: $relative" }
        $actual = $captures[$relative]
        $null = $viewed.Add($relative)
        $receiptRelative = if ($early) { $frame.receipt } else {
            [IO.Path]::GetRelativePath($run, [IO.Path]::GetFullPath($frame.receiptPath)).Replace('\','/')
        }
        foreach ($field in 'sha256','capturedUtc') {
            if ($frame.$field -ne $actual.$field) {
                $issues.Add([pscustomobject]@{ manifest=$name; image=$relative; field=$field
                    claimed=$frame.$field; actual=$actual.$field })
            }
        }
        if ($receiptRelative -cne $actual.receipt) { throw "Wrong viewed-frame receipt: $relative" }
        if (!$early) { $byId[$frame.id] = $relative }
    }
    if ($early) {
        for ($i=0; $i -lt $manifest.viewedFrames.Count; $i+=2) {
            $a = $manifest.viewedFrames[$i].image
            $b = $manifest.viewedFrames[$i+1].image
            $delta = ($captures[$b].utc - $captures[$a].utc).TotalMilliseconds
            $pairs.Add([pscustomobject]@{ manifest=$name; A=$a; B=$b; actualDeltaMs=$delta
                tight=([Math]::Abs($delta) -le 250); visuallyVerifiedByCoordinator=$false })
        }
    } else {
        foreach ($frame in $manifest.viewedFrames) {
            if (!$frame.PSObject.Properties['pairWithA']) { continue }
            $a = $byId[$frame.pairWithA]; $b = $byId[$frame.id]
            $delta = ($captures[$b].utc - $captures[$a].utc).TotalMilliseconds
            $pairs.Add([pscustomobject]@{ manifest=$name; A=$a; B=$b; actualDeltaMs=$delta
                tight=([Math]::Abs($delta) -le 250); visuallyVerifiedByCoordinator=$false })
            if ([Math]::Abs($delta - $frame.deltaMs_B_minus_A) -gt 0.0001) {
                $issues.Add([pscustomobject]@{ manifest=$name; image=$b; field='deltaMs_B_minus_A'
                    claimed=$frame.deltaMs_B_minus_A; actual=$delta })
            }
        }
    }
}
# Preserve every original and worker thumbnail; only verified top-level copies are eligible.
$copyPaths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($copy in $copies) { $null = $copyPaths.Add($copy.path) }
$retained = @(Get-ChildItem -LiteralPath $run -Recurse -File | Where-Object {
    !$_.FullName.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)
} | ForEach-Object {
    $relative = [IO.Path]::GetRelativePath($run, $_.FullName).Replace('\','/')
    if (!$copyPaths.Contains($relative)) {
        [pscustomobject]@{ path=$relative; bytes=$_.Length; sha256=(Hash $relative) }
    }
})
$audit = [ordered]@{ run=$run; generatedUtc=[DateTime]::UtcNow.ToString('o'); status=$result.status
    captureCount=$captures.Count; copyCount=$copies.Count; copyBytes=($copies | Measure-Object bytes -Sum).Sum
    uniqueClaimedViewedFrames=$viewed.Count; manifestIssues=@($issues); originalReceiptPairs=@($pairs)
    copies=@($copies); retainedFiles=$retained; sourceCaptureDeletionAuthorized=$false; imageViewingPerformed=$false }
$auditPath = Join-Path $out 'capture-audit.json'
$audit | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $auditPath -Encoding utf8
if (!$ApplyDuplicates) {
    [pscustomobject]@{ audit=$auditPath; captures=$captures.Count; duplicates=$copies.Count; issues=$issues.Count }
    return
}
$removed = [Collections.Generic.List[string]]::new()
$failure = $null
try {
    foreach ($copy in $copies) {
        if ($copy.path -notmatch '^[AB]/[^/\\]+\.png$') { throw 'Non-copy deletion refused' }
        Verify-File $copy
        Verify-File $captures[$copy.source]
        Remove-Item -LiteralPath (Safe-File $copy.path).FullName
        $removed.Add($copy.path)
    }
    foreach ($entry in $retained) { Verify-File $entry }
    $remaining = @(Get-ChildItem -LiteralPath $run -Recurse -File | Where-Object {
        !$_.FullName.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)
    })
    if ($remaining.Count -ne $retained.Count) { throw 'Post-cleanup inventory mismatch' }
} catch { $failure = $_.Exception.Message }
finally {
    [ordered]@{ completedUtc=[DateTime]::UtcNow.ToString('o'); removed=@($removed); removedCount=$removed.Count
        retainedVerified=$retained.Count; sourceCapturesRetained=$captures.Count; bytesPlanned=$audit.copyBytes
        failure=$failure; auditSha256=(Get-FileHash -LiteralPath $auditPath).Hash
        sourceCaptureDeletionAuthorized=$false; imageViewingPerformed=$false
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $cleanup -Encoding utf8
}
if ($failure) { throw $failure }
[pscustomobject]@{ cleanup=$cleanup; removed=$removed.Count; capturesRetained=$captures.Count }
