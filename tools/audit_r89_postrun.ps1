param([switch]$ApplyDuplicates)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = (Resolve-Path -LiteralPath (Join-Path $project 'build/real-play-20261008-065232-350')).Path
$out = Join-Path $run 'review/postrun-audit'
$cleanup = Join-Path $out 'duplicate-cleanup.json'
if (Test-Path -LiteralPath $cleanup) { throw 'R89 duplicate cleanup already attempted' }
$null = New-Item -ItemType Directory -Path $out -Force

function Safe-File([string]$Relative) {
    $path = [IO.Path]::GetFullPath((Join-Path $run $Relative))
    if (!$path.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Outside run: $path" }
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
function Hash([string]$Relative) { (Get-FileHash -LiteralPath (Safe-File $Relative).FullName).Hash }
function Read-Json([string]$Relative) {
    Get-Content -LiteralPath (Safe-File $Relative).FullName -Raw | ConvertFrom-Json -DateKind String
}
function Verify-File($Entry) {
    if ((Safe-File $Entry.path).Length -ne $Entry.bytes -or (Hash $Entry.path) -ne $Entry.sha256) {
        throw "Changed file: $($Entry.path)"
    }
}
$result = Read-Json 'result.json'
$finalization = Read-Json 'process-finalization.json'
if ($result.status -ne 'FAIL' -or $result.failure -notlike '*Combat requires native damage enabled*' -or
    $finalization.processes.Count -ne 4 -or $finalization.failures.Count -ne 0 -or
    @($finalization.processes | Where-Object { !$_.result.disposed -or $_.result.failures.Count }).Count) {
    throw 'Unexpected R89 terminal or finalization state'
}
$live = @(Get-CimInstance Win32_Process | Where-Object {
    $_.ProcessId -ne $PID -and $_.CommandLine -and
    ($_.Name -eq 'EtG.exe' -or $_.Name -eq 'ProbeDesktopCapture.exe') -and
    $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0
})
if ($live.Count) { throw 'An R89-owned game/capture process is live' }
$captures = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::OrdinalIgnoreCase)
$copyCandidates = @{}
$copies = [Collections.Generic.List[object]]::new()
foreach ($role in 'A','B') {
    $expected = if ($role -eq 'A') { 1394 } else { 1371 }
    $expectedPid = if ($role -eq 'A') { 25528 } else { 14996 }
    $receipts = @(Get-ChildItem -LiteralPath (Join-Path $run "$role/captures") -File -Filter '*.json')
    if ($receipts.Count -ne $expected) { throw "Unexpected $role receipt count" }
    foreach ($file in $receipts) {
        if ($file.BaseName -notmatch '^[0-9]{6}$') { throw "Unexpected receipt: $file" }
        $stem = $file.BaseName
        $receipt = Read-Json "$role/captures/$stem.json"
        $request = Read-Json "$role/capture-requests/$stem.json"
        if ($receipt.sequence -ne [int]$stem -or $request.sequence -ne $receipt.sequence -or
            $receipt.pid -ne $expectedPid -or $receipt.method -ne 'window-wgc-client' -or
            $request.name -notmatch '^[^/\\]+\.png$' -or $receipt.image -cne "$stem-$($request.name)" -or
            $receipt.requestSha256 -ne (Hash "$role/capture-requests/$stem.json")) {
            throw "Capture/request identity mismatch: $file"
        }
        $relative = "$role/captures/$($receipt.image)"
        $sha = Hash $relative
        if ($sha -ne $receipt.sha256) { throw "Capture hash mismatch: $relative" }
        $entry = [pscustomobject]@{
            path=$relative; bytes=(Safe-File $relative).Length; sha256=$sha
            receipt="$role/captures/$stem.json"; capturedUtc=$receipt.capturedUtc
            utc=[DateTimeOffset]::Parse($receipt.capturedUtc, [Globalization.CultureInfo]::InvariantCulture)
        }
        if (!$captures.TryAdd($relative, $entry)) { throw "Repeated capture: $relative" }
        $copyName = "$role/$($request.name)"
        if (!$copyCandidates.ContainsKey($copyName)) {
            $copyCandidates[$copyName] = [Collections.Generic.List[object]]::new()
        }
        $copyCandidates[$copyName].Add($entry)
    }
    if (@(Get-ChildItem -LiteralPath (Join-Path $run "$role/captures") -File -Filter '*.png').Count -ne $expected) {
        throw "Unaccounted $role source PNG"
    }
    # Repeated request names can replace a top-level copy; match actual bytes, not the first receipt.
    foreach ($copy in Get-ChildItem -LiteralPath (Join-Path $run $role) -File -Filter '*.png') {
        $relative = "$role/$($copy.Name)"
        if (!$copyCandidates.ContainsKey($relative)) { throw "Unaccounted copy: $relative" }
        $sha = Hash $relative
        $matches = @($copyCandidates[$relative] | Where-Object { $_.sha256 -eq $sha -and $_.bytes -eq $copy.Length })
        if (!$matches.Count) { throw "No identical retained original: $relative" }
        $copies.Add([pscustomobject]@{ path=$relative; bytes=$copy.Length; sha256=$sha; source=$matches[0].path })
    }
}
$issues = [Collections.Generic.List[object]]::new()
$pairs = [Collections.Generic.List[object]]::new()
$viewed = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
function Audit-Claim([string]$Manifest, [string]$Relative, $Claim) {
    if (!$captures.ContainsKey($Relative)) { throw "Unknown claimed image: $Relative" }
    $actual = $captures[$Relative]
    $null = $viewed.Add($Relative)
    foreach ($field in 'sha256','capturedUtc') {
        if ($Claim.$field -ne $actual.$field) {
            $issues.Add([pscustomobject]@{ manifest=$Manifest; path=$Relative; field=$field
                claimed=$Claim.$field; actual=$actual.$field })
        }
    }
}
function Audit-Pair([string]$Manifest, [string]$Id, [string]$A, [string]$B, [double]$ClaimedDelta, [double]$Tolerance, [bool]$Absolute = $false) {
    if (!$captures.ContainsKey($A) -or !$captures.ContainsKey($B)) { throw 'Unknown pair member' }
    $delta = ($captures[$B].utc - $captures[$A].utc).TotalMilliseconds
    $pairs.Add([pscustomobject]@{ manifest=$Manifest; id=$Id; A=$A; B=$B
        actualDeltaMs=$delta; tight=([Math]::Abs($delta) -le 250); visuallyVerifiedByCoordinator=$false })
    $compared = if ($Absolute) { [Math]::Abs($delta) } else { $delta }
    if ([Math]::Abs($compared - $ClaimedDelta) -gt $Tolerance) {
        $issues.Add([pscustomobject]@{ manifest=$Manifest; path=$B; field='pairDeltaMs'; claimed=$ClaimedDelta; actual=$delta })
    }
}
$early = Read-Json 'review/r89-early/inspected.json'
foreach ($pair in $early.pairs) {
    Audit-Claim 'r89-early' $pair.a.path $pair.a
    Audit-Claim 'r89-early' $pair.b.path $pair.b
    Audit-Pair 'r89-early' $pair.id $pair.a.path $pair.b.path $pair.deltaMs 0.051 $true
}
$late = Read-Json 'review/r89-late/inspected.json'
$byId = @{}
foreach ($frame in $late.viewedFrames) {
    if (!$frame.viewed) { throw 'Manifest frame not marked viewed' }
    Audit-Claim 'r89-late' $frame.imagePath $frame
    if ($frame.receiptPath -cne $captures[$frame.imagePath].receipt) { throw "Wrong receipt: $($frame.id)" }
    if ($byId.ContainsKey($frame.id)) { throw "Duplicate frame ID: $($frame.id)" }
    $byId[$frame.id] = $frame.imagePath
}
foreach ($frame in $late.viewedFrames) {
    if ($frame.PSObject.Properties['pairWithA'] -and $frame.pairWithA) {
        Audit-Pair 'r89-late' $frame.id $byId[$frame.pairWithA] $frame.imagePath $frame.deltaMs_B_minus_A 0.0001
    } elseif ($frame.PSObject.Properties['pairedWith'] -and $frame.pairedWith) {
        Audit-Pair 'r89-late-unpaired' $frame.id $frame.imagePath $frame.pairedWith $frame.deltaMs_B_minus_A 0.0001
    }
}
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
$auditPath = Join-Path $out 'capture-audit.json'
[ordered]@{
    run=$run; generatedUtc=[DateTimeOffset]::UtcNow.ToString('o'); status=$result.status
    captureCount=$captures.Count; copyCount=$copies.Count; copyBytes=($copies | Measure-Object bytes -Sum).Sum
    uniqueClaimedViewedFrames=$viewed.Count; manifestIssues=@($issues); originalReceiptPairs=@($pairs)
    copies=@($copies); retainedFiles=$retained; sourceCaptureDeletionAuthorized=$false; imageViewingPerformed=$false
    limits='Metadata/hash audit only. Early prose names additional viewed images not enumerated in its manifest. No animation acceptance.'
} | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $auditPath -Encoding utf8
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
    [ordered]@{
        completedUtc=[DateTimeOffset]::UtcNow.ToString('o'); removed=@($removed); removedCount=$removed.Count
        retainedVerified=$retained.Count; sourceCapturesRetained=$captures.Count
        bytesPlanned=($copies | Measure-Object bytes -Sum).Sum; failure=$failure
        auditSha256=(Get-FileHash -LiteralPath $auditPath).Hash
        sourceCaptureDeletionAuthorized=$false; imageViewingPerformed=$false
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $cleanup -Encoding utf8
}
if ($failure) { throw $failure }
[pscustomobject]@{ cleanup=$cleanup; removed=$removed.Count; capturesRetained=$captures.Count }
