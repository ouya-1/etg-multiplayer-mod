param([switch]$ApplyDuplicates)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = (Resolve-Path -LiteralPath (Join-Path $project 'build/real-play-20261007-203248-829')).Path
$review = Join-Path $run 'review/retention-r88'
$manifestPath = Join-Path $review 'manifest.json'
$reportPath = Join-Path $review 'independent-audit.json'
$cleanupPath = Join-Path $review 'duplicate-cleanup.json'
if (Test-Path -LiteralPath $cleanupPath) { throw "Cleanup already attempted: $cleanupPath" }
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json -DateKind String

function Resolve-RunFile([string]$Relative) {
    if ($Relative -notmatch '^[AB]/(?:captures/[0-9]{6}-)?[^/\\]+\.png$') {
        throw "Not an allowed PNG path: $Relative"
    }
    $path = [IO.Path]::GetFullPath((Join-Path $run $Relative))
    if (!$path.StartsWith($run + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Path escapes run: $path"
    }
    $item = Get-Item -LiteralPath $path
    for ($node = $item; $null -ne $node; $node = $node.Parent) {
        if ($node.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse path: $($node.FullName)" }
        if ($node.FullName -eq $run) { break }
        if ($node -is [IO.FileInfo]) { $node = $node.Directory; if ($node.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse parent' } }
    }
    return $path
}
function Verify-Image([object]$Entry) {
    $path = Resolve-RunFile $Entry.relativePath
    if ($path -ne [IO.Path]::GetFullPath($Entry.absPath)) { throw "Absolute path mismatch: $path" }
    $item = Get-Item -LiteralPath $path
    if ($item.Length -ne $Entry.bytes -or (Get-FileHash -LiteralPath $path).Hash -ne $Entry.sha256) {
        throw "PNG hash/size mismatch: $path"
    }
}
function Read-CaptureTime([object]$Entry) {
    $stem = '{0:D6}' -f [int]$Entry.sequence
    $receiptPath = Join-Path $run "$($Entry.role)/captures/$stem.json"
    $requestPath = Join-Path $run "$($Entry.role)/capture-requests/$stem.json"
    $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json -DateKind String
    $request = Get-Content -LiteralPath $requestPath -Raw | ConvertFrom-Json -DateKind String
    if ($receipt.image -cne [IO.Path]::GetFileName($Entry.absPath) -or $receipt.sequence -ne $Entry.sequence `
        -or $request.sequence -ne $Entry.sequence -or $receipt.sha256 -ne $Entry.sha256 `
        -or $receipt.requestSha256 -ne (Get-FileHash -LiteralPath $requestPath).Hash `
        -or $receipt.capturedUtc -cne $Entry.capturedUtc) { throw "Receipt identity mismatch: $receiptPath" }
    return [DateTimeOffset]::Parse($receipt.capturedUtc, [Globalization.CultureInfo]::InvariantCulture)
}

$entries = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::OrdinalIgnoreCase)
$times = [Collections.Generic.Dictionary[string, DateTimeOffset]]::new([StringComparer]::OrdinalIgnoreCase)
$copies = @($manifest.entries | Where-Object type -eq 'top-level-copy')
$captures = @($manifest.entries | Where-Object type -eq 'capture')
if ($manifest.entries.Count -ne 4496 -or $copies.Count -ne 2223 -or $captures.Count -ne 2273) {
    throw 'Unexpected manifest scope'
}
foreach ($entry in $manifest.entries) {
    if (!$entries.TryAdd($entry.relativePath, $entry)) { throw "Repeated path: $($entry.relativePath)" }
    Verify-Image $entry
    if ($entry.type -eq 'capture') {
        if ($entry.relativePath -notmatch '^[AB]/captures/[0-9]{6}-') { throw 'Capture outside capture directory' }
        $times.Add($entry.relativePath, (Read-CaptureTime $entry))
    }
}
$actual = @(Get-ChildItem -LiteralPath $run -Recurse -File -Filter '*.png')
if ($actual.Count -ne $entries.Count) { throw 'Manifest does not partition actual PNG inventory' }
foreach ($item in $actual) {
    if (!$entries.ContainsKey([IO.Path]::GetRelativePath($run, $item.FullName).Replace('\', '/'))) {
        throw "Unlisted PNG: $($item.FullName)"
    }
}
foreach ($copy in $copies) {
    if ($copy.relativePath -notmatch '^[AB]/[^/]+\.png$' -or !$copy.deleteCandidate -or $copy.keep) {
        throw 'Duplicate deletion not authorized by manifest'
    }
    $twinRelative = [IO.Path]::GetRelativePath($run, [IO.Path]::GetFullPath($copy.duplicateOf)).Replace('\', '/')
    if (!$entries.ContainsKey($twinRelative)) { throw 'Duplicate target absent from inventory' }
    $twin = $entries[$twinRelative]
    if ($twin.type -ne 'capture' -or $twin.sha256 -ne $copy.sha256 -or $twin.bytes -ne $copy.bytes) {
        throw 'Duplicate target is not the verified source capture'
    }
}
$pairErrors = [Collections.Generic.List[object]]::new()
foreach ($capture in $captures) {
    foreach ($kind in @('identityPair', 'pairUtc')) {
        $property = $capture.PSObject.Properties[$kind]
        if ($null -eq $property -or $null -eq $property.Value) { continue }
        $pair = $property.Value
        if (!$times.ContainsKey($pair.A) -or !$times.ContainsKey($pair.B)) { throw 'Pair references unknown capture' }
        $delta = [Math]::Abs(($times[$pair.A] - $times[$pair.B]).TotalMilliseconds)
        if ([Math]::Abs($delta - [double]$pair.utcDeltaMs) -gt 0.001 -or ($kind -eq 'pairUtc' -and $delta -gt 250)) {
            $pairErrors.Add([pscustomobject]@{ capture=$capture.relativePath; kind=$kind; A=$pair.A; B=$pair.B
                claimedMs=$pair.utcDeltaMs; actualMs=$delta; outsideTightWindow=($delta -gt 250) })
        }
    }
}
$metadata = @(Get-ChildItem -LiteralPath $run -Recurse -File | Where-Object {
    $_.Extension -ne '.png' -and !$_.FullName.StartsWith($review + [IO.Path]::DirectorySeparatorChar)
} | ForEach-Object { [pscustomobject]@{ path=$_.FullName; sha256=(Get-FileHash -LiteralPath $_.FullName).Hash } })
$report = [ordered]@{
    run=$run; manifestSha256=(Get-FileHash -LiteralPath $manifestPath).Hash; utc=[DateTime]::UtcNow.ToString('o')
    verifiedPNGs=$entries.Count; verifiedCaptureReceipts=$captures.Count; verifiedDuplicates=$copies.Count
    duplicateBytes=($copies | Measure-Object bytes -Sum).Sum; metadataCount=$metadata.Count
    pairErrors=@($pairErrors); sourceCaptureDeletionAuthorized=$false; imageViewingPerformed=$false
}
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $reportPath -Encoding utf8
if (!$ApplyDuplicates) {
    [pscustomobject]@{ report=$reportPath; duplicates=$copies.Count; pairErrors=$pairErrors.Count; applied=$false }
    return
}
$removed = [Collections.Generic.List[string]]::new()
$failure = $null
try {
    foreach ($copy in $copies) {
        Verify-Image $copy
        $twin = $entries[[IO.Path]::GetRelativePath($run, [IO.Path]::GetFullPath($copy.duplicateOf)).Replace('\', '/')]
        Verify-Image $twin
        Remove-Item -LiteralPath (Resolve-RunFile $copy.relativePath)
        $removed.Add($copy.relativePath)
    }
    foreach ($capture in $captures) { Verify-Image $capture }
    foreach ($file in $metadata) {
        if ((Get-FileHash -LiteralPath $file.path).Hash -ne $file.sha256) { throw "Metadata changed: $($file.path)" }
    }
    if (@(Get-ChildItem -LiteralPath $run -Recurse -File -Filter '*.png').Count -ne $captures.Count) {
        throw 'Post-cleanup PNG count mismatch'
    }
}
catch { $failure = $_.Exception.Message }
finally {
    [ordered]@{ run=$run; completedUtc=[DateTime]::UtcNow.ToString('o'); removed=@($removed)
        removedCount=$removed.Count; sourceCapturesRetained=$captures.Count; metadataVerified=$metadata.Count
        bytesPlanned=$report.duplicateBytes; failure=$failure; imageViewingPerformed=$false
        sourceCaptureDeletionAuthorized=$false; auditSha256=(Get-FileHash -LiteralPath $reportPath).Hash
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $cleanupPath -Encoding utf8
}
if ($failure) { throw $failure }
[pscustomobject]@{ report=$cleanupPath; removed=$removed.Count; retained=$captures.Count }
